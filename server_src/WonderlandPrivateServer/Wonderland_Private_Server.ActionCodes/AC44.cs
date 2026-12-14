using System;
using System.Collections.Generic;
using System.IO;
using Game;
using Network;
using Network.ActionCodes;
using Server;

namespace Wonderland_Private_Server.ActionCodes
{
	/// <summary>
	/// AC 44 (0x2c) - Partner / Pet Reborn (夥伴／寵物轉生, OpenShop d1 = 27).
	/// Verified from client_re/ac_handlers/AC44.txt (RECV @ 0x006e0625, SEND @ 0x006c72e7):
	/// - S-&gt;C sub=2 (0x006e07ec): "bb", 44, 2 -&gt; [0x008b54fc]-&gt;vtable+0x20 (Open Pet Reborn UI)
	/// - C-&gt;S sub=1 (0x006c72e7): "bbb", 44, 1, petSlot(1..4) from [0x008b54fc]+0x159
	/// - S-&gt;C sub=1 (0x006e063b): "bbb", 44, 1, resultCode (0..8, 255)
	/// </summary>
	public class AC44 : AC
	{
		public const byte ResultSuccess = 0;        // 轉生成功
		public const byte ResultNoToken = 1;        // 沒有所需的轉生信物
		public const byte ResultNoEligiblePet = 2;  // 玩家身上沒有可以轉生的寵物
		public const byte ResultLevelTooLow = 3;    // 欲轉生的寵物等級小於30級
		public const byte ResultDupInStorage = 4;   // 玩家不可重複擁有轉生後的寵物在客棧
		public const byte ResultDupInParty = 5;     // 玩家不可重複擁有轉生後的寵物在身上
		public const byte ResultNotGrowable = 6;    // 所選的為不可成長的寵物
		public const byte ResultAmityTooLow = 7;    // 欲轉生的寵物 友好度小於60
		public const byte ResultEquipsNotEmpty = 8; // 欲轉生的寵物 裝備欄沒有清空
		public const byte ResultError = 255;        // 例外錯誤

		public const byte MinRebornLevel = 30;
		public const byte MinRebornAmity = 60;

		public override int ID
		{
			get
			{
				return 44;
			}
		}

		private static bool HasRemaining(RecievePacket r, int bytes)
		{
			if (r == null || r.Buffer == null || bytes < 0) return false;
			int ptr = r.GetPtr();
			return ptr >= 0 && ptr + bytes <= r.Count;
		}

		private static bool IsInBattleOrTrade(Player p)
		{
			if (p == null) return true;
			if (p.MyBattle != null) return true;
			if (p.CharID > 0 && BattleManager.IsInBattle(p.CharID)) return true;
			if (p.CharID > 0 && TradeManager.IsInTrade(p.CharID)) return true;
			return false;
		}

		private static bool HasAnyEquip(PetData pet)
		{
			if (pet == null || pet.EquipIds == null) return false;
			byte defSlot;
			ushort defItemId;
			bool hasDef = PetHelper.TryGetDefaultEquip(pet.NpcID, out defSlot, out defItemId);
			int len = Math.Min(PetData.EquipSlotCount, pet.EquipIds.Length);
			for (int i = 0; i < len; i++)
			{
				if (pet.EquipIds[i] != 0)
				{
					// Allow the pet's own base exclusive weapon/accessory to remain equipped so RebornPetInPlace upgrades it in-place
					if (hasDef && defSlot >= 1 && (i + 1) == defSlot && pet.EquipIds[i] == defItemId)
					{
						continue;
					}
					return true;
				}
			}
			return false;
		}

		private static bool HasDuplicateRebornPetInParty(Player p, byte targetSlot, ushort baseNpcId, ushort rebornNpcId)
		{
			if (p == null || (baseNpcId == 0 && rebornNpcId == 0)) return false;
			List<PetData> party = p.GetPetsSnapshot();
			if (party == null) return false;
			for (int i = 0; i < party.Count; i++)
			{
				PetData other = party[i];
				if (other == null || other.Slot == targetSlot) continue;
				if (other.Reborn && (other.NpcID == baseNpcId || (rebornNpcId > 0 && other.NpcID == rebornNpcId)))
				{
					return true;
				}
			}
			return false;
		}

		private static void PersistPets(Player p)
		{
			if (p == null || p.CharID == 0) return;
			if (Player.OnPetsSaved != null)
			{
				p.SavePetsNow();
			}
			else if (global::System.cGlobal.gCharacterDataBase != null)
			{
				try
				{
					global::System.cGlobal.gCharacterDataBase.SavePets(p.CharID, p.GetPetsSnapshot());
				}
				catch
				{
				}
			}
			if (Player.OnPlayerDirty != null)
			{
				try
				{
					Player.OnPlayerDirty(p.CharID, p);
				}
				catch
				{
				}
			}
		}

		private static void SendFailAndUnlock(Player p, byte resultCode)
		{
			SendPetRebornResult(p, resultCode);
			p.Send(Tools.FromFormat("bb", 20, 8));
		}

		private static void LogDebug(string msg)
		{
			try
			{
				File.AppendAllText(System.ServerLog.LogPath("_ac44_debug.log"),
					string.Format("[{0}] {1}\r\n", DateTime.Now.ToString("HH:mm:ss"), msg));
			}
			catch
			{
			}
		}

		/// <summary>
		/// Opens the Partner / Pet Reborn UI ([0x008b54fc]-&gt;vtable+0x20) via verified S-&gt;C 44,2 and unlocks NPC interaction via 20,8.
		/// </summary>
		public static void SendPetRebornOpen(Player p)
		{
			if (p == null)
			{
				return;
			}
			p.Send(Tools.FromFormat("bb", 44, 2));
			p.Send(Tools.FromFormat("bb", 20, 8));
		}

		/// <summary>
		/// Sends Partner / Pet Reborn result toast (aLogin.exe 0x006e063b) via verified S-&gt;C 44,1,resultCode.
		/// </summary>
		private static bool HasDuplicateRebornPetInStorage(Player p, ushort origNpcId, ushort rebornNpcId)
		{
			if (p == null || p.CharID == 0 || rebornNpcId == 0)
			{
				return false;
			}
			try
			{
				DataBase.CharacterDataBase db = global::System.cGlobal.gCharacterDataBase;
				if (db == null)
				{
					return false;
				}
				PetData[] stored = db.LoadPetStorage(p.CharID);
				if (stored == null)
				{
					return false;
				}
				for (int i = 0; i < stored.Length; i++)
				{
					PetData sp = stored[i];
					if (sp == null || sp.NpcID == 0)
					{
						continue;
					}
					if (sp.NpcID == rebornNpcId || (sp.Reborn && sp.NpcID == origNpcId))
					{
						return true;
					}
				}
			}
			catch
			{
			}
			return false;
		}

		public static void SendPetRebornResult(Player p, byte resultCode)
		{
			if (p == null)
			{
				return;
			}
			p.Send(Tools.FromFormat("bbb", 44, 1, resultCode));
		}

		public override void ProcessPkt(Player p, RecievePacket r)
		{
			if (p == null)
			{
				return;
			}
			if (r == null || r.Buffer == null || !HasRemaining(r, 1))
			{
				LogDebug(string.Format("C->S AC44 null/truncated packet CharID={0}", p.CharID));
				SendFailAndUnlock(p, ResultError);
				return;
			}
			byte sub = r.Unpack8();
			if (sub != 1)
			{
				LogDebug(string.Format("C->S AC44 unknown sub={0} CharID={1}", sub, p.CharID));
				PacketTrace.Unhandled(p, r, "AC44 unknown subcode=" + sub);
				SendFailAndUnlock(p, ResultError);
				return;
			}
			if (!HasRemaining(r, 1))
			{
				LogDebug(string.Format("C->S AC44 sub=1 missing petSlot CharID={0}", p.CharID));
				SendFailAndUnlock(p, ResultError);
				return;
			}
			byte petSlot = r.Unpack8();
			if (IsInBattleOrTrade(p))
			{
				LogDebug(string.Format("C->S AC44 sub=1 rejected (in battle/trade) CharID={0} slot={1}", p.CharID, petSlot));
				SendFailAndUnlock(p, ResultError);
				return;
			}

			HandlePetReborn(p, petSlot);
		}

		private static void HandlePetReborn(Player p, byte petSlot)
		{
			if (petSlot < 1 || petSlot > 4)
			{
				LogDebug(string.Format("PetReborn REJECTED (invalid slot) CharID={0} slot={1}", p.CharID, petSlot));
				SendFailAndUnlock(p, ResultNoEligiblePet);
				return;
			}

			PetData pet = p.GetPet(petSlot);
			if (pet == null || pet.NpcID == 0)
			{
				LogDebug(string.Format("PetReborn REJECTED (empty slot) CharID={0} slot={1}", p.CharID, petSlot));
				SendFailAndUnlock(p, ResultNoEligiblePet);
				return;
			}

			// 1. Already reborn
			if (pet.Reborn)
			{
				LogDebug(string.Format("PetReborn REJECTED (already reborn) CharID={0} slot={1} npcId={2}", p.CharID, petSlot, pet.NpcID));
				SendFailAndUnlock(p, ResultNoEligiblePet);
				return;
			}

			// 1b. Must be an eligible human/variant companion in the reborn mapping table (blocks wild monsters)
			ushort origNpcId = pet.NpcID;
			ushort rebornNpcId;
			if (!PetHelper.TryGetClassicRebornNpcId(origNpcId, out rebornNpcId) || rebornNpcId == 0)
			{
				LogDebug(string.Format("PetReborn REJECTED (not in rebornable companion table) CharID={0} slot={1} npcId={2}", p.CharID, petSlot, origNpcId));
				SendFailAndUnlock(p, ResultNotGrowable);
				return;
			}

			// 2. Equipment slots must be empty (except the companion's own base exclusive default equip)
			if (HasAnyEquip(pet))
			{
				LogDebug(string.Format("PetReborn REJECTED (equips not empty) CharID={0} slot={1} npcId={2}", p.CharID, petSlot, origNpcId));
				SendFailAndUnlock(p, ResultEquipsNotEmpty);
				return;
			}

			// 3. Level must be >= 30
			if (pet.Level < MinRebornLevel)
			{
				LogDebug(string.Format("PetReborn REJECTED (level too low) CharID={0} slot={1} npcId={2} lv={3}", p.CharID, petSlot, origNpcId, pet.Level));
				SendFailAndUnlock(p, ResultLevelTooLow);
				return;
			}

			// 4. Amity must be >= 60
			if (pet.Amity < MinRebornAmity)
			{
				LogDebug(string.Format("PetReborn REJECTED (amity too low) CharID={0} slot={1} npcId={2} amity={3}", p.CharID, petSlot, origNpcId, pet.Amity));
				SendFailAndUnlock(p, ResultAmityTooLow);
				return;
			}

			// 5. No duplicate reborn pet with same base or reborn NpcID in party
			if (HasDuplicateRebornPetInParty(p, petSlot, origNpcId, rebornNpcId))
			{
				LogDebug(string.Format("PetReborn REJECTED (dup in party) CharID={0} slot={1} npcId={2} rebornNpcId={3}", p.CharID, petSlot, origNpcId, rebornNpcId));
				SendFailAndUnlock(p, ResultDupInParty);
				return;
			}

			// 5b. D7-04: No duplicate reborn pet in inn / pet storage (charpetstorage)
			if (HasDuplicateRebornPetInStorage(p, origNpcId, rebornNpcId))
			{
				LogDebug(string.Format("PetReborn REJECTED (dup in storage) CharID={0} slot={1} npcId={2} rebornNpcId={3}", p.CharID, petSlot, origNpcId, rebornNpcId));
				SendFailAndUnlock(p, ResultDupInStorage);
				return;
			}

			// Verify target reborn NpcInfo exists before mutating pet state
			if (!DataFiles.NpcDatLoader.Loaded || DataFiles.NpcDatLoader.Get(rebornNpcId) == null)
			{
				LogDebug(string.Format("PetReborn FAILED (missing reborn NpcInfo) CharID={0} slot={1} npcId={2} rebornNpcId={3}", p.CharID, petSlot, origNpcId, rebornNpcId));
				SendFailAndUnlock(p, ResultError);
				return;
			}

			// Solo/private-server friendly mode: skip unverified external reborn-token table (ResultNoToken reserved).
			// Bridge AC 44 client threshold (Lv.30) to PetData.PerformReborn(0) (whose RebornMinLevel is 100),
			// then apply PetHelper.RebornPetInPlace to switch NpcID, appearance, reborn skills, and upgrade exclusive gear.
			byte origLevel = pet.Level;
			if (pet.Level < PetData.RebornMinLevel)
			{
				pet.Level = PetData.RebornMinLevel;
			}
			bool ok = pet.PerformReborn(0);
			if (!ok)
			{
				pet.Level = origLevel;
				LogDebug(string.Format("PetReborn FAILED (PerformReborn returned false) CharID={0} slot={1} npcId={2}", p.CharID, petSlot, origNpcId));
				SendFailAndUnlock(p, ResultError);
				return;
			}

			PetHelper.RebornPetInPlace(pet, rebornNpcId);

			p.SendPetAdd(pet);
			p.SendPetAllStats(pet);
			PersistPets(p);

			SendPetRebornResult(p, ResultSuccess);
			p.Send(Tools.FromFormat("bb", 20, 8));
			LogDebug(string.Format("PetReborn OK CharID={0} slot={1} npcId={2}->{3} origLv={4} -> Lv=1 Reborn=true",
				p.CharID, petSlot, origNpcId, pet.NpcID, origLevel));
		}
	}
}
