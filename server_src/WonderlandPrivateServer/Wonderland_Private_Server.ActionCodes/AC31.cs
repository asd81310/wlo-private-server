using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Game;
using Network;
using Network.ActionCodes;
using Server;

namespace Wonderland_Private_Server.ActionCodes
{
	/// <summary>
	/// AC 31 (0x1f) - Pet Storage (寵物倉庫 / 寵物寄放, 10 slots 1..10, stride 0x4f at Player+0x2a28).
	/// Verified from client_re/ac_handlers/AC31.txt (RECV @ 0x006ddd11, SEND @ 0x006c4ba1)
	/// and client_re/ac_handlers/AC31_send_006c4bc1.txt:
	/// - C-&gt;S sub=1 (0x006c4bc1): [31, 1]                                            Query / sync pet storage
	/// - C-&gt;S sub=2 (0x006c4c2b): [31, 2, storageSlot_1, ...]                        Withdraw from storage slots (1..10, from [form+0x150+1..10])
	/// - C-&gt;S sub=3 (0x006c4cd3): [31, 3, petSlot_1, ...]                            Deposit from party pet slots (1..4, from [form+0x15b+1..4])
	/// - C-&gt;S sub=4 (0x006c4d7b): [31, 4, pCnt, pSlot..., sCnt, sSlot...]            Swap party pet(s) with storage pet(s)
	/// - S-&gt;C sub=3 (0x006ddf7e -&gt; FUN_007a75c8): "bbbb", 31, 3, storageSlot, petSlot (copy party pet to storage slot)
	/// - S-&gt;C sub=4 (0x006ddf9b -&gt; FUN_007a7c54): "bbb",  31, 4, storageSlot          (clear storage slot)
	/// - S-&gt;C sub=5 (0x006ddfb2 -&gt; FUN_007a78dc): "bbbb", 31, 5, storageSlot, petSlot (copy storage pet to party slot)
	/// - S-&gt;C sub=6 (0x006ddfcf -&gt; FUN_007a7cbc): batch load pet storage entries (62 + nameLen bytes each)
	/// - S-&gt;C sub=7 (0x006ddfe3): "bb", 31, 7 -&gt; [0x008b4584]-&gt;vtable+0x20           (Open Pet Storage UI)
	/// - S-&gt;C sub=8 (0x006ddff4): "bb", 31, 8 -&gt; [0x008b5220]+0x129 = 0, [0x008b54a8]+0x4 = 0
	/// - S-&gt;C sub=9 (0x006de012): "bb", 31, 9 -&gt; [0x008b5220]+0x12a = 0
	/// - S-&gt;C sub=11 (0x006de05c -&gt; FUN_007a81f4): "bbbb", 31, 11, storageSlot, petSlot
	/// - S-&gt;C sub=12 (0x006de08c): "bb", 31, 12 -&gt; [0x008b54a8]+0x4 = 0, [0x008b4584]+0x174 = 0, FUN_00614204 refresh
	/// - S-&gt;C sub=15 (0x006de0fa -&gt; FUN_007a83ac): "bbbb", 31, 15, petSlot, storageSlot (swap party pet and storage slot)
	/// </summary>
	public class AC31 : AC
	{
		public const int StorageCapacity = 10;

		private static readonly Encoding Big5 = Encoding.GetEncoding(950);
		private static readonly ConcurrentDictionary<uint, PetData[]> _storageCache = new ConcurrentDictionary<uint, PetData[]>();
		private static readonly ConcurrentDictionary<uint, object> _playerLocks = new ConcurrentDictionary<uint, object>();

		public override int ID
		{
			get
			{
				return 31;
			}
		}

		private static object GetPlayerLock(uint charId)
		{
			return _playerLocks.GetOrAdd(charId, delegate(uint k) { return new object(); });
		}

		private static PetData[] GetOrLoadStorageLocked(uint charId)
		{
			PetData[] arr;
			if (_storageCache.TryGetValue(charId, out arr) && arr != null && arr.Length == StorageCapacity)
			{
				return arr;
			}
			arr = null;
			if (charId > 0 && global::System.cGlobal.gCharacterDataBase != null)
			{
				arr = global::System.cGlobal.gCharacterDataBase.LoadPetStorage(charId);
			}
			if (arr == null || arr.Length != StorageCapacity)
			{
				arr = new PetData[StorageCapacity];
			}
			_storageCache[charId] = arr;
			return arr;
		}

		private static void PersistStorageLocked(uint charId, PetData[] storage)
		{
			if (charId > 0 && global::System.cGlobal.gCharacterDataBase != null)
			{
				global::System.cGlobal.gCharacterDataBase.SavePetStorage(charId, storage);
			}
		}

		private static bool IsPlayerInBattle(Player r)
		{
			if (r == null) return true;
			if (r.IsInActiveBattle() || r.IsInActiveTrade()) return true;
			if (r.CharID > 0 && (BattleManager.IsInBattle(r.CharID) || TradeManager.IsInTrade(r.CharID))) return true;
			return false;
		}

		private static void LogDebug(string msg)
		{
			try
			{
				File.AppendAllText(System.ServerLog.LogPath("_ac31_debug.log"),
					string.Format("[{0}] {1}\r\n", DateTime.Now.ToString("HH:mm:ss"), msg));
			}
			catch
			{
			}
		}

		public static bool HasStoredPet(uint charId, ushort npcId)
		{
			if (charId == 0 || npcId == 0) return false;
			lock (GetPlayerLock(charId))
			{
				PetData[] storage = GetOrLoadStorageLocked(charId);
				if (storage == null) return false;
				for (int i = 0; i < storage.Length; i++)
				{
					if (storage[i] != null && storage[i].NpcID == npcId)
					{
						return true;
					}
				}
				return false;
			}
		}

		/// <summary>
		/// Removes cached pet storage state for a disconnected or reset player.
		/// </summary>
		public static void CleanupPlayer(uint charId)
		{
			PetData[] ignoredStorage;
			_storageCache.TryRemove(charId, out ignoredStorage);
			object ignoredLock;
			_playerLocks.TryRemove(charId, out ignoredLock);
		}

		/// <summary>
		/// Returns a shallow snapshot (length 10) of the player's pet storage slots (index 0..9 = slot 1..10).
		/// </summary>
		public static PetData[] GetStorageSnapshot(uint charId)
		{
			PetData[] snap = new PetData[StorageCapacity];
			if (charId == 0) return snap;
			lock (GetPlayerLock(charId))
			{
				PetData[] src = GetOrLoadStorageLocked(charId);
				for (int i = 0; i < StorageCapacity; i++)
				{
					snap[i] = src[i];
				}
			}
			return snap;
		}

		public override void ProcessPkt(Player r, RecievePacket p)
		{
			if (r == null || p == null)
			{
				return;
			}
			if (IsPlayerInBattle(r))
			{
				SendPetStorageUnlock(r);
				return;
			}
			byte sub = 0;
			if (p.GetPtr() < p.Count)
			{
				sub = p.Unpack8();
			}
			List<byte> payloadList = new List<byte>();
			while (p.GetPtr() < p.Count)
			{
				payloadList.Add(p.Unpack8());
			}
			byte[] payload = payloadList.ToArray();

			switch (sub)
			{
				case 1:
					HandleQuery(r);
					break;
				case 2:
					HandleWithdraw(r, payload);
					break;
				case 3:
					HandleDeposit(r, payload);
					break;
				case 4:
					HandleSwap(r, payload);
					break;
				default:
					LogDebug(string.Format("C->S AC31 unknown sub={0} payload={1}", sub, BitConverter.ToString(payload)));
					PacketTrace.Unhandled(r, p, "AC31 unknown subcode=" + sub);
					SendPetStorageUnlock(r);
					break;
			}
		}

		/// <summary>
		/// C->S 31,1 (0x006c4bc1): Query / refresh pet storage entries.
		/// </summary>
		private static void HandleQuery(Player r)
		{
			lock (GetPlayerLock(r.CharID))
			{
				PetData[] storage = GetOrLoadStorageLocked(r.CharID);
				SendPetStorageBatchLoad(r, storage);
			}
			SendPetStorageUnlock(r);
		}

		/// <summary>
		/// C->S 31,2 (0x006c4c2b): Withdraw pet(s) from storageSlot(s) (1..10) into free party slot(s) (1..4).
		/// </summary>
		private static void HandleWithdraw(Player r, byte[] payload)
		{
			if (IsPlayerInBattle(r))
			{
				LogDebug(string.Format("Withdraw rejected (in battle) charID={0}", r.CharID));
				SendPetStorageUnlock(r);
				return;
			}

			List<byte> storageSlots = new List<byte>();
			for (int i = 0; i < payload.Length; i++)
			{
				byte s = payload[i];
				if (s == 0) break;
				if (s >= 1 && s <= StorageCapacity && !storageSlots.Contains(s))
				{
					storageSlots.Add(s);
				}
			}

			if (storageSlots.Count > 0)
			{
				lock (GetPlayerLock(r.CharID))
				{
					PetData[] storage = GetOrLoadStorageLocked(r.CharID);
					bool changed = false;
					for (int i = 0; i < storageSlots.Count; i++)
					{
						byte storageSlot = storageSlots[i];
						PetData pet = storage[storageSlot - 1];
						if (pet == null || pet.NpcID == 0) continue;
						if (r.FreePetSlots <= 0) break;

						int savedHp = pet.CurHP;
						pet.IsActive = false;
						if (global::System.cGlobal.ItemDatManager != null)
						{
							pet.RecalcEquipBonuses(global::System.cGlobal.ItemDatManager);
						}
						if (!r.AddPet(pet, false))
						{
							break;
						}
						if (savedHp <= 0)
						{
							pet.CurHP = 0;
							r.SavePetsNow();
						}
						storage[storageSlot - 1] = null;
						changed = true;

						// Must emit S->C AC 15,1 before AC 31,5 so client RE_00815228 sets pet+0xb0=1, +0x21bc and player+0x1efe++.
						r.SendPetAdd(pet);
						SendPetWithdrawAck(r, storageSlot, pet.Slot);
						SendPetClearSlot(r, storageSlot);
						r.SendPetAllStats(pet);
						r.SendPetEquipList(pet);
						r.SendPetSkills(pet);
						LogDebug(string.Format("Withdraw charID={0} storageSlot={1} -> petSlot={2} npcId={3}",
							r.CharID, storageSlot, pet.Slot, pet.NpcID));
					}
					if (changed)
					{
						PersistStorageLocked(r.CharID, storage);
					}
				}
			}

			SendPetStorageUnlock(r);
		}

		/// <summary>
		/// C->S 31,3 (0x006c4cd3): Deposit pet(s) from party petSlot(s) (1..4) into free storageSlot(s) (1..10).
		/// Safely dismounts / rests active or mounted pets before removing from party.
		/// </summary>
		private static void HandleDeposit(Player r, byte[] payload)
		{
			if (IsPlayerInBattle(r))
			{
				LogDebug(string.Format("Deposit rejected (in battle) charID={0}", r.CharID));
				SendPetStorageUnlock(r);
				return;
			}

			List<byte> petSlots = new List<byte>();
			for (int i = 0; i < payload.Length; i++)
			{
				byte s = payload[i];
				if (s == 0) break;
				if (s >= 1 && s <= 4 && !petSlots.Contains(s))
				{
					petSlots.Add(s);
				}
			}
			if (petSlots.Count > 0)
			{
				lock (GetPlayerLock(r.CharID))
				{
					PetData[] storage = GetOrLoadStorageLocked(r.CharID);
					bool changed = false;
					for (int i = 0; i < petSlots.Count; i++)
					{
						byte petSlot = petSlots[i];
						PetData pet = r.GetPet(petSlot);
						if (pet == null || pet.NpcID == 0) continue;

						byte freeStorageSlot = 0;
						for (int s = 0; s < StorageCapacity; s++)
						{
							if (storage[s] == null)
							{
								freeStorageSlot = (byte)(s + 1);
								break;
							}
						}
						if (freeStorageSlot == 0) break;

						if (r.MountedPetSlot == petSlot)
						{
							r.DismountPet(true);
						}
						if (r.ActivePetSlot == petSlot)
						{
							r.SetActivePet(0, true);
						}

						// Emit 31,3 before AC 15,2 removal so client FUN_007a75c8 can copy from party[petSlot].
						SendPetDepositAck(r, freeStorageSlot, petSlot);
						if (!r.RemovePet(petSlot, true))
						{
							continue;
						}

						pet.Slot = freeStorageSlot;
						pet.IsActive = false;
						storage[freeStorageSlot - 1] = pet;
						changed = true;
						LogDebug(string.Format("Deposit charID={0} petSlot={1} -> storageSlot={2} npcId={3}",
							r.CharID, petSlot, freeStorageSlot, pet.NpcID));
					}
					if (changed)
					{
						PersistStorageLocked(r.CharID, storage);
					}
				}
			}

			SendPetStorageUnlock(r);
		}

		/// <summary>
		/// C->S 31,4 (0x006c4d7b): Swap party pet(s) with storage pet(s).
		/// Verified Delphi format: [partyCount, petSlot_1..N, storageCount, storageSlot_1..M].
		/// Also accepts compact 2-byte [petSlot, storageSlot] for direct single-pair calls.
		/// </summary>
		private static void HandleSwap(Player r, byte[] payload)
		{
			if (IsPlayerInBattle(r))
			{
				LogDebug(string.Format("Swap rejected (in battle) charID={0}", r.CharID));
				SendPetStorageUnlock(r);
				return;
			}

			List<byte> partySlots = new List<byte>();
			List<byte> storageSlots = new List<byte>();

			if (payload.Length >= 4)
			{
				int pCnt = payload[0];
				if (pCnt >= 1 && pCnt <= 4 && (1 + pCnt) < payload.Length)
				{
					int sCntIdx = 1 + pCnt;
					int sCnt = payload[sCntIdx];
					if (sCnt >= 1 && sCnt <= StorageCapacity && (sCntIdx + 1 + sCnt) <= payload.Length)
					{
						for (int i = 0; i < pCnt; i++)
						{
							partySlots.Add(payload[1 + i]);
						}
						for (int i = 0; i < sCnt; i++)
						{
							storageSlots.Add(payload[sCntIdx + 1 + i]);
						}
					}
				}
			}
			else if (payload.Length == 2)
			{
				partySlots.Add(payload[0]);
				storageSlots.Add(payload[1]);
			}

			int pairCount = Math.Min(partySlots.Count, storageSlots.Count);
			if (pairCount > 0)
			{
				lock (GetPlayerLock(r.CharID))
				{
					PetData[] storage = GetOrLoadStorageLocked(r.CharID);
					List<byte> usedParty = new List<byte>();
					List<byte> usedStorage = new List<byte>();
					bool changed = false;

					for (int i = 0; i < pairCount; i++)
					{
						byte petSlot = partySlots[i];
						byte storageSlot = storageSlots[i];
						if (petSlot < 1 || petSlot > 4 || storageSlot < 1 || storageSlot > StorageCapacity) continue;
						if (usedParty.Contains(petSlot) || usedStorage.Contains(storageSlot)) continue;

						PetData partyPet = r.GetPet(petSlot);
						PetData storedPet = storage[storageSlot - 1];
						if (partyPet == null || partyPet.NpcID == 0 || storedPet == null || storedPet.NpcID == 0) continue;

						if (r.MountedPetSlot == petSlot)
						{
							r.DismountPet(true);
						}
						if (r.ActivePetSlot == petSlot)
						{
							r.SetActivePet(0, true);
						}

						if (global::System.cGlobal.ItemDatManager != null)
						{
							storedPet.RecalcEquipBonuses(global::System.cGlobal.ItemDatManager);
						}

						if (!r.ReplacePetInSlot(petSlot, storedPet))
						{
							continue;
						}

						partyPet.Slot = storageSlot;
						partyPet.IsActive = false;
						storage[storageSlot - 1] = partyPet;

						usedParty.Add(petSlot);
						usedStorage.Add(storageSlot);
						changed = true;

						SendPetSwapAck(r, petSlot, storageSlot);
						r.SendPetAllStats(storedPet);
						r.SendPetEquipList(storedPet);
						r.SendPetSkills(storedPet);
						LogDebug(string.Format("Swap charID={0} petSlot={1}(npc={2}) <-> storageSlot={3}(npc={4})",
							r.CharID, petSlot, partyPet.NpcID, storageSlot, storedPet.NpcID));
					}

					if (changed)
					{
						PersistStorageLocked(r.CharID, storage);
					}
				}
			}

			SendPetStorageUnlock(r);
		}

		/// <summary>
		/// Builds S-&gt;C 31,6 (FUN_007a7cbc) batch load packet for all occupied pet storage slots.
		/// Wire layout per entry (62 + nameLen bytes, decoded from FUN_007a7cbc @ 0x007a7cbc):
		/// [1B slot][2B npcId][4B totalExp][1B level][4B curHP][2B curSP]
		/// [2B int][2B str][2B con][2B agi][2B wis][1B amity][1B 0][1B 0][2B skillPoints]
		/// [1B nameLen][nameLen B Big5 name (max 10B)]
		/// [3x (1B skillLv + 4B skillExp)][6x (2B equipItemId)]
		/// [1B reborn][1B job][1B potential][2B visualNpcId(0)]
		/// Returns null when storage has no stored pets.
		/// </summary>
		public static SendPacket BuildPetStorageBatchPacket(PetData[] storage)
		{
			if (storage == null) return null;
			int count = 0;
			int maxLen = Math.Min(storage.Length, StorageCapacity);
			for (int i = 0; i < maxLen; i++)
			{
				if (storage[i] != null && storage[i].NpcID > 0) count++;
			}
			if (count == 0) return null;

			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(31);
			pkt.Pack8(6);

			for (int i = 0; i < maxLen; i++)
			{
				PetData pet = storage[i];
				if (pet == null || pet.NpcID == 0) continue;

				byte storageSlot = (byte)(i + 1);
				uint exp32 = (uint)Math.Min((long)uint.MaxValue, Math.Max(0L, pet.TotalExp));
				uint hp32 = (uint)Math.Max(0, pet.CurHP);
				ushort sp16 = (ushort)Math.Min((int)ushort.MaxValue, Math.Max(0, pet.CurSP));

				pkt.Pack8(storageSlot);
				pkt.Pack16(pet.NpcID);
				pkt.Pack32(exp32);
				pkt.Pack8(pet.Level);
				pkt.Pack32(hp32);
				pkt.Pack16(sp16);
				pkt.Pack16(pet.Int);
				pkt.Pack16(pet.Str);
				pkt.Pack16(pet.Con);
				pkt.Pack16(pet.Agi);
				pkt.Pack16(pet.Wis);
				pkt.Pack8(pet.Amity);
				pkt.Pack8(0);
				pkt.Pack8(1); // 1 = normal depositable companion (0x2a70 -> pet+0x21c6); 0 triggers "該Npc不得寄放"
				pkt.Pack16(pet.SkillPoints);

				byte[] nameBytes = string.IsNullOrEmpty(pet.Name) ? new byte[0] : Big5.GetBytes(pet.Name);
				int nameLen = Math.Min(10, nameBytes.Length);
				pkt.Pack8((byte)nameLen);
				if (nameLen > 0)
				{
					if (nameLen == nameBytes.Length)
					{
						pkt.PackArray(nameBytes);
					}
					else
					{
						byte[] trimmed = new byte[nameLen];
						Buffer.BlockCopy(nameBytes, 0, trimmed, 0, nameLen);
						pkt.PackArray(trimmed);
					}
				}

				for (int s = 0; s < 3; s++)
				{
					byte skLv = (pet.SkillLvs != null && s < pet.SkillLvs.Length) ? pet.SkillLvs[s] : (byte)1;
					uint skExp = (pet.SkillExps != null && s < pet.SkillExps.Length) ? pet.SkillExps[s] : 0u;
					pkt.Pack8(skLv);
					pkt.Pack32(skExp);
				}

				for (int e = 0; e < 6; e++)
				{
					ushort eqId = (pet.EquipIds != null && e < pet.EquipIds.Length) ? pet.EquipIds[e] : (ushort)0;
					pkt.Pack16(eqId);
				}

				pkt.Pack8((byte)(pet.Reborn ? 1 : 0));
				pkt.Pack8(pet.Job);
				pkt.Pack8(pet.Potential);
				pkt.Pack16(0);
			}

			return pkt;
		}

		/// <summary>
		/// Sends S-&gt;C 31,6 batch load packet if the player has at least one stored pet.
		/// </summary>
		public static bool SendPetStorageBatchLoad(Player p, PetData[] storage)
		{
			if (p == null) return false;
			SendPacket batch = BuildPetStorageBatchPacket(storage);
			if (batch == null) return false;
			p.Send(batch);
			return true;
		}

		/// <summary>
		/// Opens the Pet Storage UI ([0x008b4584]-&gt;vtable+0x20):
		/// sends S-&gt;C 31,6 batch load when stored pets exist, then S-&gt;C 31,7 (open), 31,12 (refresh/unlock), and 20,8 (NPC unlock).
		/// </summary>
		public static void SendPetStorageOpen(Player p)
		{
			if (p == null)
			{
				return;
			}
			lock (GetPlayerLock(p.CharID))
			{
				PetData[] storage = GetOrLoadStorageLocked(p.CharID);
				SendPetStorageBatchLoad(p, storage);
			}
			p.Send(Tools.FromFormat("bb", 31, 7));
			p.Send(Tools.FromFormat("bb", 31, 12));
			p.Send(Tools.FromFormat("bb", 20, 8));
		}

		/// <summary>
		/// Syncs stored pets and clears Pet Storage UI wait flags without sending S-&gt;C 31,7 or 20,8
		/// (used by AC 76,2 Maid/Butler flow where S-&gt;C 76,2 opens the Pet Storage UI).
		/// </summary>
		public static void SendPetStorageSync(Player p)
		{
			if (p == null)
			{
				return;
			}
			lock (GetPlayerLock(p.CharID))
			{
				PetData[] storage = GetOrLoadStorageLocked(p.CharID);
				SendPetStorageBatchLoad(p, storage);
			}
			SendPetStorageUnlock(p);
		}

		/// <summary>
		/// Clears Pet Storage UI wait flags and refreshes the UI via verified S-&gt;C 31,8 + 31,9 + 31,12.
		/// </summary>
		public static void SendPetStorageUnlock(Player p)
		{
			if (p == null)
			{
				return;
			}
			p.Send(Tools.FromFormat("bb", 31, 8));
			p.Send(Tools.FromFormat("bb", 31, 9));
			p.Send(Tools.FromFormat("bb", 31, 12));
		}

		/// <summary>
		/// Verified S-&gt;C 31,3 (FUN_007a75c8): copy party petSlot (1..4) into pet storageSlot (1..10).
		/// </summary>
		public static void SendPetDepositAck(Player p, byte storageSlot, byte petSlot)
		{
			if (p == null)
			{
				return;
			}
			p.Send(Tools.FromFormat("bbbb", 31, 3, storageSlot, petSlot));
		}

		/// <summary>
		/// Verified S-&gt;C 31,4 (FUN_007a7c54): clear pet storageSlot (1..10).
		/// </summary>
		public static void SendPetClearSlot(Player p, byte storageSlot)
		{
			if (p == null)
			{
				return;
			}
			p.Send(Tools.FromFormat("bbb", 31, 4, storageSlot));
		}

		/// <summary>
		/// Verified S-&gt;C 31,5 (FUN_007a78dc): copy pet from storageSlot (1..10) into party petSlot (1..4).
		/// </summary>
		public static void SendPetWithdrawAck(Player p, byte storageSlot, byte petSlot)
		{
			if (p == null)
			{
				return;
			}
			p.Send(Tools.FromFormat("bbbb", 31, 5, storageSlot, petSlot));
		}

		/// <summary>
		/// Verified S-&gt;C 31,15 (FUN_007a83ac): swap party petSlot (1..4) with pet storageSlot (1..10).
		/// Note parameter order: (petSlot, storageSlot), opposite of sub 3 and sub 5.
		/// </summary>
		public static void SendPetSwapAck(Player p, byte petSlot, byte storageSlot)
		{
			if (p == null)
			{
				return;
			}
			p.Send(Tools.FromFormat("bbbb", 31, 15, petSlot, storageSlot));
		}
	}
}
