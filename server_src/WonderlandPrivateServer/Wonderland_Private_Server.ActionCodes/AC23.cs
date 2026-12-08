using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using DataFiles;
using Game;
using Game.Code;
using Network;
using Network.ActionCodes;
using Server;

namespace Wonderland_Private_Server.ActionCodes
{
	public class AC23 : AC
	{
		private static readonly Random _rng = new Random();

		private static ConcurrentDictionary<uint, DateTime> _lastWarp = new ConcurrentDictionary<uint, DateTime>();

		internal static ConcurrentDictionary<uint, DateTime> _lastTeleport = new ConcurrentDictionary<uint, DateTime>();

		private static ConcurrentDictionary<string, DateTime> _groundRespawn = new ConcurrentDictionary<string, DateTime>();

		private static ConcurrentDictionary<string, EvGroundItem> _groundRespawnItems = new ConcurrentDictionary<string, EvGroundItem>();

		public static bool IsGroundItemHidden(ushort mapId, ushort clickId)
		{
			string gKey = mapId + ":" + clickId;
			DateTime readyAt;
			if (_groundRespawn.TryGetValue(gKey, out readyAt))
			{
				if (DateTime.Now < readyAt)
				{
					return true;
				}
				DateTime dummyDt;
				EvGroundItem dummyGi;
				_groundRespawn.TryRemove(gKey, out dummyDt);
				_groundRespawnItems.TryRemove(gKey, out dummyGi);
			}
			return false;
		}

		public static void TickGroundRespawns(GameMap map)
		{
			if (map == null || _groundRespawn.Count == 0) return;
			string prefix = map.MapID + ":";
			DateTime now = DateTime.Now;
			foreach (KeyValuePair<string, DateTime> kv in _groundRespawn)
			{
				if (!kv.Key.StartsWith(prefix, StringComparison.Ordinal)) continue;
				if (now < kv.Value) continue;
				DateTime removedDt;
				EvGroundItem gi;
				if (_groundRespawn.TryRemove(kv.Key, out removedDt) && _groundRespawnItems.TryRemove(kv.Key, out gi) && gi != null)
				{
					// Client RECV AC=23 sub=3 (FUN_007ca6b0): clickId(2), x(2), y(2), itemId(4) -> respawns ground item on map!
					SendPacket sp = new SendPacket(17652);
					sp.Pack8(23);
					sp.Pack8(3);
					sp.Pack16(gi.clickId);
					sp.Pack16((ushort)gi.x);
					sp.Pack16((ushort)gi.y);
					sp.Pack32(gi.itemID);
					map.Broadcast(sp);
				}
			}
		}

		private static void Log(string s)
		{
			try
			{
				File.AppendAllText(System.ServerLog.LogPath("_ac23_debug.log"), s + "\r\n");
			}
			catch
			{
			}
		}

		public override int ID
		{
			get
			{
				return 23;
			}
		}

		public override void ProcessPkt(Player r, RecievePacket p)
		{
			byte b = p.Unpack8();
			try
			{
				File.AppendAllText(System.ServerLog.LogPath("_ac23_debug.log"), string.Format("[{0}] ProcessPkt sub={1}\r\n", DateTime.Now.ToString("HH:mm:ss"), b));
			}
			catch
			{
			}
			switch (b)
			{
			case 2:
				Recv2(r, p);
				break;
			case 14:
			case 87:
			case 115:
				RecvCompound(r, p);
				break;
			case 17:
				RecvPetEquip(r, p);
				break;
			case 18:
				RecvPetUnequip(r, p);
				break;
			case 54:
				Recv36(r, p);
				break;
			}
		}

		private void Recv2(Player p, RecievePacket r)
		{
			try
			{
				if (p == null || p.CurMap == null || p.Inv == null)
				{
					return;
				}
				byte b = r.Unpack8();
				byte b2 = r.Unpack8();
				ushort clickU16 = (ushort)(b | (b2 << 8));
				ushort num = (ushort)p.CurMap.MapID;
				EvGroundItem evGroundItem = null;
				List<EvGroundItem> groundItems = EveEventLoader.GetGroundItems(num);
				if (groundItems != null)
				{
					foreach (EvGroundItem item in groundItems)
					{
						if (item.clickId == clickU16)
						{
							evGroundItem = item;
							break;
						}
					}
					if (evGroundItem == null && b2 != 0)
					{
						foreach (EvGroundItem item in groundItems)
						{
							if (item.clickId == b)
							{
								evGroundItem = item;
								break;
							}
						}
					}
				}
				if (evGroundItem == null || evGroundItem.itemID == 0)
				{
					Log(string.Format("[{0}] Recv2 clickID={1} map={2} flag={3} -> no grounditem, ignore", DateTime.Now.ToString("HH:mm:ss"), b, num, b2));
					return;
				}
				string gKey = num + ":" + evGroundItem.clickId;
				DateTime readyAt;
				if (_groundRespawn.TryGetValue(gKey, out readyAt) && DateTime.Now < readyAt)
				{
					return;
				}
				int added = p.Inv.AddItem((ushort)evGroundItem.itemID, 1);
				if (added <= 0)
				{
					Log(string.Format("[{0}] Recv2 clickID={1} map={2} -> inv full, reject itemID={3}", DateTime.Now.ToString("HH:mm:ss"), evGroundItem.clickId, num, evGroundItem.itemID));
					return;
				}
				int respawnSec = Math.Max(30, (int)evGroundItem.respawn);
				_groundRespawn[gKey] = DateTime.Now.AddSeconds(respawnSec);
				_groundRespawnItems[gKey] = evGroundItem;
				// Client RECV AC=23 sub=2 (FUN_007ca9d4): clickId(2), animFlag(1) -> removes ground item from map!
				p.CurMap.Broadcast(Tools.FromFormat("bbWb", 23, 2, evGroundItem.clickId, 1));
				Log(string.Format("[{0}] Recv2 clickID={1} map={2} flag={3} -> grant itemID={4}, hide & respawn in {5}s", DateTime.Now.ToString("HH:mm:ss"), evGroundItem.clickId, num, b2, evGroundItem.itemID, respawnSec));
			}
			catch (Exception ex)
			{
				Log(string.Format("[{0}] Recv2 EX: {1}\r\n{2}", DateTime.Now.ToString("HH:mm:ss"), ex.Message, ex.StackTrace));
			}
		}

		private void Recv36(Player p, RecievePacket r)
		{
			try
			{
				DateTime now = DateTime.Now;
				DateTime value;
				if (!_lastWarp.TryGetValue(p.CharID, out value) || !((now - value).TotalSeconds < 5.0))
				{
					_lastWarp[p.CharID] = now;
					Log(string.Format("[{0}] Recv36 ignore (54=open respawn selector; teleport via AC32)", now.ToString("HH:mm:ss")));
				}
			}
			catch (Exception ex)
			{
				Log(string.Format("[{0}] Recv36 EX: {1}\r\n{2}", DateTime.Now.ToString("HH:mm:ss"), ex.Message, ex.StackTrace));
			}
		}

		private void RecvCompound(Player p, RecievePacket r)
		{
			try
			{
				if (p == null || p.Inv == null) return;
				byte mainCnt = r.Unpack8();
				byte subCnt = r.Unpack8();
				List<byte> slots = new List<byte>();
				int guard = 0;
				while (guard < 16)
				{
					guard++;
					try
					{
						byte s = r.Unpack8();
						if (s >= 1 && s <= 50 && !slots.Contains(s))
						{
							slots.Add(s);
						}
					}
					catch
					{
						break;
					}
				}
				ProcessCompound(p, slots);
			}
			catch (Exception ex)
			{
				if (p != null) p.Send(Tools.FromFormat("bb", 23, 13));
				Log(string.Format("[{0}] RecvCompound EX: {1}", DateTime.Now.ToString("HH:mm:ss"), ex.Message));
			}
		}

		public static bool ProcessCompound(Player p, List<byte> slots)
		{
			if (p == null || p.Inv == null) return false;
			if (!CompoundDatLoader.Loaded || slots == null || slots.Count < 2)
			{
				p.Send(Tools.FromFormat("bb", 23, 13));
				return false;
			}
			List<ItemPriceInfo> inputs = new List<ItemPriceInfo>();
			List<byte> validSlots = new List<byte>();
			for (int i = 0; i < slots.Count; i++)
			{
				byte s = slots[i];
				if (s < 1 || s > 50) continue;
				InvItem inv = p.Inv[s];
				if (inv == null || inv.ItemID == 0 || inv.Ammt == 0) continue;
				ItemPriceInfo info = ItemDatLoader.Get(inv.ItemID);
				if (info == null) continue;
				inputs.Add(info);
				validSlots.Add(s);
			}
			ushort resultId;
			if (inputs.Count < 2 || !CompoundDatLoader.TryCompound(inputs, _rng, out resultId) || resultId == 0)
			{
				p.Send(Tools.FromFormat("bb", 23, 13));
				SendChatNotice(p, "[煉金] 這組材料無法合成");
				Log(string.Format("[{0}] Compound no-match char={1} inputs={2}", DateTime.Now.ToString("HH:mm:ss"), p.CharID, inputs.Count));
				return false;
			}

			for (int i = 0; i < validSlots.Count; i++)
			{
				p.Inv.RemoveItem(validSlots[i], 1, true);
			}
			byte[] prevAmmt = new byte[51];
			ushort[] prevIds = new ushort[51];
			for (byte s = 1; s <= 50; s++)
			{
				prevIds[s] = p.Inv[s].ItemID;
				prevAmmt[s] = p.Inv[s].Ammt;
			}
			int added = p.Inv.AddItem(resultId, 1);
			byte outSlot = 0;
			if (added > 0)
			{
				for (byte s = 1; s <= 50; s++)
				{
					if (p.Inv[s].ItemID == resultId && (prevIds[s] != resultId || p.Inv[s].Ammt > prevAmmt[s]))
					{
						outSlot = s;
						break;
					}
				}
			}
			if (outSlot == 0) outSlot = 1;
			p.Send(Tools.FromFormat("bbWbb", 23, 13, resultId, (byte)1, outSlot));
			PersistPlayer(p);
			ItemPriceInfo resInfo = ItemDatLoader.Get(resultId);
			string resName = (resInfo != null && !string.IsNullOrEmpty(resInfo.Name)) ? resInfo.Name : resultId.ToString();
			SendChatNotice(p, string.Format("[煉金] 成功合成 {0}({1})！", resName, resultId));
			Log(string.Format("[{0}] Compound OK char={1} -> item={2} slot={3}", DateTime.Now.ToString("HH:mm:ss"), p.CharID, resultId, outSlot));
			return true;
		}

		private void RecvPetEquip(Player p, RecievePacket r)
		{
			try
			{
				byte petSlot = r.Unpack8();
				byte bagSlot = r.Unpack8();
				ProcessPetEquip(p, petSlot, bagSlot);
			}
			catch (Exception ex)
			{
				Log(string.Format("[{0}] RecvPetEquip EX: {1}", DateTime.Now.ToString("HH:mm:ss"), ex.Message));
			}
		}

		public static bool ProcessPetEquip(Player p, byte petSlot, byte bagSlot)
		{
			if (p == null || p.Inv == null) return false;
			if (petSlot < 1 || petSlot > 4 || bagSlot < 1 || bagSlot > 50) return false;
			PetData pet = p.GetPet(petSlot);
			if (pet == null || pet.NpcID == 0) return false;
			InvItem bagItem = p.Inv[bagSlot];
			if (bagItem == null || bagItem.ItemID == 0 || bagItem.Ammt == 0) return false;
			byte wearAt = (byte)bagItem.Wear_At;
			if (wearAt < 1 || wearAt > 6) return false;

			ushort newId = bagItem.ItemID;
			byte newDmg = bagItem.Damage;
			InvItem removed = p.Inv.RemoveItem(bagSlot, 1, false);
			if (removed == null || removed.ItemID == 0) return false;

			ushort oldId = (pet.EquipIds != null) ? pet.EquipIds[wearAt - 1] : (ushort)0;
			byte oldDmg = (pet.EquipDamages != null) ? pet.EquipDamages[wearAt - 1] : (byte)0;
			if (oldId > 0)
			{
				InvItem oldInv = CreateInvItem(oldId, oldDmg);
				p.Inv.AddItem(oldInv, bagSlot, false);
			}

			if (pet.EquipIds == null || pet.EquipIds.Length < 6) pet.EquipIds = new ushort[6];
			if (pet.EquipDamages == null || pet.EquipDamages.Length < 6) pet.EquipDamages = new byte[6];
			pet.EquipIds[wearAt - 1] = newId;
			pet.EquipDamages[wearAt - 1] = newDmg;

			PetHelper.RecalcPetEquipBonuses(pet, global::System.cGlobal.ItemDatManager);
			p.SavePetsNow();
			p.SendPetEquipAck(petSlot, bagSlot);
			p.SendPetAllStats(pet);
			PersistPlayer(p);
			Log(string.Format("[{0}] PetEquip char={1} petSlot={2} wearAt={3} item={4} bagSlot={5}",
				DateTime.Now.ToString("HH:mm:ss"), p.CharID, petSlot, wearAt, newId, bagSlot));
			return true;
		}

		private void RecvPetUnequip(Player p, RecievePacket r)
		{
			try
			{
				byte petSlot = r.Unpack8();
				byte eqSlot = r.Unpack8();
				byte bagSlot = r.Unpack8();
				ProcessPetUnequip(p, petSlot, eqSlot, bagSlot);
			}
			catch (Exception ex)
			{
				Log(string.Format("[{0}] RecvPetUnequip EX: {1}", DateTime.Now.ToString("HH:mm:ss"), ex.Message));
			}
		}

		public static bool ProcessPetUnequip(Player p, byte petSlot, byte eqSlot, byte bagSlot)
		{
			if (p == null || p.Inv == null) return false;
			if (petSlot < 1 || petSlot > 4 || eqSlot < 1 || eqSlot > 6 || bagSlot < 1 || bagSlot > 50) return false;
			PetData pet = p.GetPet(petSlot);
			if (pet == null || pet.NpcID == 0 || pet.EquipIds == null) return false;
			ushort eqId = pet.EquipIds[eqSlot - 1];
			byte eqDmg = (pet.EquipDamages != null) ? pet.EquipDamages[eqSlot - 1] : (byte)0;
			if (eqId == 0) return false;

			byte dstSlot = 0;
			if (p.Inv[bagSlot].ItemID == 0)
			{
				dstSlot = bagSlot;
			}
			else
			{
				for (byte s = 1; s <= 50; s++)
				{
					if (p.Inv[s].ItemID == 0)
					{
						dstSlot = s;
						break;
					}
				}
			}
			if (dstSlot == 0) return false;

			InvItem eqInv = CreateInvItem(eqId, eqDmg);
			int placed = p.Inv.AddItem(eqInv, dstSlot, false);
			if (placed <= 0) return false;

			pet.EquipIds[eqSlot - 1] = 0;
			if (pet.EquipDamages != null) pet.EquipDamages[eqSlot - 1] = 0;

			PetHelper.RecalcPetEquipBonuses(pet, global::System.cGlobal.ItemDatManager);
			p.SavePetsNow();
			p.SendPetUnequipAck(petSlot, eqSlot, dstSlot);
			p.SendPetAllStats(pet);
			PersistPlayer(p);
			Log(string.Format("[{0}] PetUnequip char={1} petSlot={2} eqSlot={3} item={4} dstSlot={5}",
				DateTime.Now.ToString("HH:mm:ss"), p.CharID, petSlot, eqSlot, eqId, dstSlot));
			return true;
		}

		private static InvItem CreateInvItem(ushort itemId, byte damage)
		{
			InvItem inv = new InvItem();
			PhxItemInfo info = (global::System.cGlobal.ItemDatManager != null) ? global::System.cGlobal.ItemDatManager.GetItemByID(itemId) : null;
			if (info == null)
			{
				info = new PhxItemInfo();
				info.ItemID = itemId;
			}
			inv.CopyFrom(info);
			inv.Ammt = 1;
			inv.Damage = damage;
			return inv;
		}

		private static void PersistPlayer(Player p)
		{
			if (global::System.cGlobal.gCharacterDataBase != null && p != null && p.CharID > 0)
			{
				try
				{
					global::System.cGlobal.gCharacterDataBase.WritePlayer(p.CharID, p);
				}
				catch
				{
				}
			}
		}

		private static void SendChatNotice(Player p, string msg)
		{
			if (p == null || string.IsNullOrEmpty(msg)) return;
			try
			{
				SendPacket sp = new SendPacket();
				sp.Pack8(2);
				sp.Pack8(2);
				sp.Pack32(0);
				sp.PackString(msg);
				p.Send(sp);
			}
			catch
			{
			}
		}
	}
}
