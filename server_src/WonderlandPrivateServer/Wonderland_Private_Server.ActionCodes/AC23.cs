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

		private static readonly object _rngLock = new object();

		private static ConcurrentDictionary<uint, DateTime> _lastWarp = new ConcurrentDictionary<uint, DateTime>();

		internal static ConcurrentDictionary<uint, DateTime> _lastTeleport = new ConcurrentDictionary<uint, DateTime>();

		public static void CleanupPlayer(uint charId)
		{
			if (charId == 0) return;
			DateTime dDt;
			_lastWarp.TryRemove(charId, out dDt);
			_lastTeleport.TryRemove(charId, out dDt);
		}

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
			case 75:
			case 128:
				RecvOpenLuckyBag(r, p);
				break;
			case 89:
				RecvTeleportScroll(r, p);
				break;
			case 96:
				RecvUseExchangeTicket(r, p);
				break;
			case 126:
				RecvUsePotentialPill(r, p);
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
				byte cnt = r.Unpack8();
				List<byte> slots = new List<byte>();
				for (int i = 0; i < cnt && r.GetPtr() < r.Count; i++)
				{
					byte s = r.Unpack8();
					if (s >= 1 && s <= 50 && !slots.Contains(s))
					{
						slots.Add(s);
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

		private static bool IsGemOrDiamond(InvItem it)
		{
			if (it == null || it.ItemID == 0) return false;
			byte t = (byte)it.Type;
			if (t == 52 || t == 54) return true;
			return it.ItemID >= 61001 && it.ItemID <= 62999;
		}

		private static bool IsForgeScroll(InvItem it)
		{
			if (it == null || it.ItemID == 0) return false;
			if (it.ItemID == 34238 || it.ItemID == 34239 || it.ItemID == 34247) return true;
			string nm = it.Name ?? "";
			return nm.IndexOf("鍛造卷", StringComparison.Ordinal) >= 0 || nm.IndexOf("鍛造捲", StringComparison.Ordinal) >= 0;
		}

		private static bool TryHandleSpecialCompoundPair(Player p, byte slotA, byte slotB)
		{
			InvItem a = p.Inv[slotA];
			InvItem b = p.Inv[slotB];
			if (a == null || b == null || a.ItemID == 0 || b.ItemID == 0) return false;

			// 1. Un-socketing: 34155 (拆卸小鉗子) + Equipment with SocketID != 0
			if (a.ItemID == 34155 || b.ItemID == 34155)
			{
				byte plierSlot = (a.ItemID == 34155) ? slotA : slotB;
				byte eqSlot = (a.ItemID == 34155) ? slotB : slotA;
				InvItem eq = p.Inv[eqSlot];
				if (eq == null || (byte)eq.Wear_At < 1 || (byte)eq.Wear_At > 6 || eq.SocketID == 0)
				{
					p.Send(Tools.FromFormat("bb", 23, 13));
					SendChatNotice(p, "[煉金] 請放入已鑲嵌寶石的裝備與拆卸小鉗子");
					return true;
				}
				List<KeyValuePair<ushort, int>> gemBatch = new List<KeyValuePair<ushort, int>>(1);
				gemBatch.Add(new KeyValuePair<ushort, int>(eq.SocketID, 1));
				if (!p.Inv.CanAddBatch(gemBatch))
				{
					p.Send(Tools.FromFormat("bb", 23, 13));
					SendChatNotice(p, "[煉金] 背包空間不足，無法拆下寶石");
					return true;
				}
				ushort removedGem = eq.SocketID;
				ushort eqItemId = eq.ItemID;
				eq.SocketID = 0;
				p.Inv.RemoveItem(plierSlot, 1, true);
				p.Inv.AddItem(removedGem, 1);
				byte newEqSlot = p.Inv.SendSlotRefresh(eqSlot);
				p.Send(Tools.FromFormat("bbWbb", 23, 13, eqItemId, (byte)1, newEqSlot));
				PersistPlayer(p);
				ItemPriceInfo gemInfo = ItemDatLoader.Get(removedGem);
				string gemName = (gemInfo != null && !string.IsNullOrEmpty(gemInfo.Name)) ? gemInfo.Name : removedGem.ToString();
				SendChatNotice(p, string.Format("[煉金] 成功拆下 {0}！", gemName));
				Log(string.Format("[{0}] Unsocket OK char={1} eq={2} gem={3} slot={4}->{5}", DateTime.Now.ToString("HH:mm:ss"), p.CharID, eqItemId, removedGem, eqSlot, newEqSlot));
				return true;
			}

			// 2. Diamond / Jewel Socketing: Equipment (Wear_At != 0) + Gem (Type 52/54)
			bool aEq = ((byte)a.Wear_At >= 1 && (byte)a.Wear_At <= 6);
			bool bEq = ((byte)b.Wear_At >= 1 && (byte)b.Wear_At <= 6);
			bool aGem = IsGemOrDiamond(a);
			bool bGem = IsGemOrDiamond(b);
			if ((aEq && bGem) || (bEq && aGem))
			{
				byte eqSlot = aEq ? slotA : slotB;
				byte gemSlot = aEq ? slotB : slotA;
				InvItem eq = p.Inv[eqSlot];
				InvItem gem = p.Inv[gemSlot];
				if (eq.SocketID != 0)
				{
					p.Send(Tools.FromFormat("bb", 23, 13));
					SendChatNotice(p, "[煉金] 該裝備已鑲嵌寶石，請先使用拆卸小鉗子拆下");
					return true;
				}
				ushort eqItemId = eq.ItemID;
				ushort gemId = gem.ItemID;
				string gemName = !string.IsNullOrEmpty(gem.Name) ? gem.Name : gemId.ToString();
				string eqName = !string.IsNullOrEmpty(eq.Name) ? eq.Name : eqItemId.ToString();
				p.Inv.RemoveItem(gemSlot, 1, true);
				eq.SocketID = gemId;
				byte newEqSlot = p.Inv.SendSlotRefresh(eqSlot);
				p.Send(Tools.FromFormat("bbWbb", 23, 13, eqItemId, (byte)1, newEqSlot));
				PersistPlayer(p);
				SendChatNotice(p, string.Format("[煉金] 成功將 {0} 鑲嵌至 {1}！", gemName, eqName));
				Log(string.Format("[{0}] Socket OK char={1} eq={2} gem={3} slot={4}->{5}", DateTime.Now.ToString("HH:mm:ss"), p.CharID, eqItemId, gemId, eqSlot, newEqSlot));
				return true;
			}

			// 3. Equipment Forging: Equipment (Wear_At != 0) + Forge Scroll
			bool aScroll = IsForgeScroll(a);
			bool bScroll = IsForgeScroll(b);
			if ((aEq && bScroll) || (bEq && aScroll))
			{
				byte eqSlot = aEq ? slotA : slotB;
				byte scrollSlot = aEq ? slotB : slotA;
				InvItem eq = p.Inv[eqSlot];
				InvItem scroll = p.Inv[scrollSlot];
				if (eq.Forge >= 200)
				{
					p.Send(Tools.FromFormat("bb", 23, 13));
					SendChatNotice(p, "[鍛造] 該裝備已達最高鍛造等級 (+200)");
					return true;
				}
				string scrollName = scroll.Name ?? "";
				int successPct = 75;
				int successDelta = 1;
				int failDelta = 0;
				if (scroll.ItemID == 34238 || scrollName.IndexOf("熾天使", StringComparison.Ordinal) >= 0)
				{
					successPct = 100; successDelta = 1; failDelta = 0;
				}
				else if (scrollName.IndexOf("智天使", StringComparison.Ordinal) >= 0)
				{
					successPct = 90; successDelta = 1; failDelta = 0;
				}
				else if (scrollName.IndexOf("座天使", StringComparison.Ordinal) >= 0)
				{
					successPct = 80; successDelta = 1; failDelta = 0;
				}
				else if (scrollName.IndexOf("力天使", StringComparison.Ordinal) >= 0)
				{
					successPct = 70; successDelta = 1; failDelta = 0;
				}
				else if (scroll.ItemID == 34247 || scrollName.IndexOf("小惡魔", StringComparison.Ordinal) >= 0)
				{
					successPct = 50; successDelta = 2; failDelta = -1;
				}
				else if (scroll.ItemID == 34239 || scrollName.IndexOf("惡魔", StringComparison.Ordinal) >= 0)
				{
					successPct = 50; successDelta = 1; failDelta = -1;
				}

				ushort eqItemId = eq.ItemID;
				string eqName = !string.IsNullOrEmpty(eq.Name) ? eq.Name : eqItemId.ToString();
				p.Inv.RemoveItem(scrollSlot, 1, true);
				int roll;
				lock (_rngLock)
				{
					roll = _rng.Next(0, 100);
				}
				bool ok = (roll < successPct);
				int nextForge = (int)eq.Forge + (ok ? successDelta : failDelta);
				if (nextForge < 0) nextForge = 0;
				if (nextForge > 200) nextForge = 200;
				byte newForge = (byte)nextForge;
				eq.Forge = newForge;
				byte newEqSlot = p.Inv.SendSlotRefresh(eqSlot);
				p.Send(Tools.FromFormat("bbWbb", 23, 13, eqItemId, (byte)1, newEqSlot));
				PersistPlayer(p);
				if (ok)
				{
					SendChatNotice(p, string.Format("[鍛造] 成功！{0} 強化至 +{1}", eqName, newForge));
				}
				else
				{
					SendChatNotice(p, string.Format("[鍛造] 失敗！{0} 目前 +{1}", eqName, newForge));
				}
				Log(string.Format("[{0}] Forge {1} char={2} eq={3} +{4}", DateTime.Now.ToString("HH:mm:ss"), ok ? "OK" : "FAIL", p.CharID, eq.ItemID, eq.Forge));
				return true;
			}

			return false;
		}

		public static bool ProcessCompound(Player p, List<byte> slots)
		{
			if (p == null || p.Inv == null) return false;
			if (slots == null || slots.Count < 2)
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
			if (validSlots.Count == 2 && TryHandleSpecialCompoundPair(p, validSlots[0], validSlots[1]))
			{
				return true;
			}
			if (!CompoundDatLoader.Loaded || inputs.Count < 2)
			{
				p.Send(Tools.FromFormat("bb", 23, 13));
				return false;
			}
			ushort resultId;
			bool compounded;
			lock (_rngLock)
			{
				compounded = CompoundDatLoader.TryCompound(inputs, _rng, out resultId);
			}
			if (!compounded || resultId == 0)
			{
				p.Send(Tools.FromFormat("bb", 23, 13));
				SendChatNotice(p, "[煉金] 這組材料無法合成");
				Log(string.Format("[{0}] Compound no-match char={1} inputs={2}", DateTime.Now.ToString("HH:mm:ss"), p.CharID, inputs.Count));
				return false;
			}

			bool willFreeSlot = false;
			for (int i = 0; i < validSlots.Count; i++)
			{
				if (p.Inv[validSlots[i]].Ammt <= 1)
				{
					willFreeSlot = true;
					break;
				}
			}
			if (!willFreeSlot)
			{
				List<KeyValuePair<ushort, int>> outBatch = new List<KeyValuePair<ushort, int>>(1);
				outBatch.Add(new KeyValuePair<ushort, int>(resultId, 1));
				if (!p.Inv.CanAddBatch(outBatch))
				{
					p.Send(Tools.FromFormat("bb", 23, 13));
					SendChatNotice(p, "[煉金] 背包空間不足，無法合成");
					return false;
				}
			}

			List<InvItem> consumed = new List<InvItem>(validSlots.Count);
			for (int i = 0; i < validSlots.Count; i++)
			{
				InvItem remItem = p.Inv.RemoveItem(validSlots[i], 1, true);
				if (remItem != null && remItem.ItemID != 0)
				{
					consumed.Add(remItem);
				}
			}
			byte[] prevAmmt = new byte[51];
			ushort[] prevIds = new ushort[51];
			for (byte s = 1; s <= 50; s++)
			{
				prevIds[s] = p.Inv[s].ItemID;
				prevAmmt[s] = p.Inv[s].Ammt;
			}
			int added = p.Inv.AddItem(resultId, 1);
			if (added <= 0)
			{
				for (int i = 0; i < consumed.Count; i++)
				{
					p.Inv.AddItem(consumed[i], 0, true);
				}
				p.Send(Tools.FromFormat("bb", 23, 13));
				SendChatNotice(p, "[煉金] 背包空間不足，無法合成");
				return false;
			}
			byte outSlot = 0;
			for (byte s = 1; s <= 50; s++)
			{
				if (p.Inv[s].ItemID == resultId && (prevIds[s] != resultId || p.Inv[s].Ammt > prevAmmt[s]))
				{
					outSlot = s;
					break;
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
			if (p.Inv[bagSlot].ItemID == 0 && p.Inv[bagSlot].Parent >= 1 && p.Inv[bagSlot].Parent <= 50)
			{
				bagSlot = p.Inv[bagSlot].Parent;
			}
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
				if (p.Inv.AddItem(oldInv, bagSlot, false) <= 0)
				{
					p.Inv.AddItem(removed, bagSlot, false);
					return false;
				}
			}

			if (pet.EquipIds == null || pet.EquipIds.Length < 6) pet.EquipIds = new ushort[6];
			if (pet.EquipDamages == null || pet.EquipDamages.Length < 6) pet.EquipDamages = new byte[6];
			pet.EquipIds[wearAt - 1] = newId;
			pet.EquipDamages[wearAt - 1] = newDmg;

			PetHelper.RecalcPetEquipBonuses(pet, global::System.cGlobal.ItemDatManager);
			p.SavePetsNow();
			p.SendPetEquipAck(petSlot, bagSlot);
			p.SendPetAllStats(pet);
			if (p.MountedPetSlot == petSlot)
			{
				p.RecalcMountedSaddleBonuses(true);
			}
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
			if (petSlot < 1 || petSlot > 4 || eqSlot < 1 || eqSlot > 6 || bagSlot < 1 || bagSlot > 50)
			{
				Log(string.Format("[{0}] PetUnequip FAIL invalid args char={1} petSlot={2} eqSlot={3} bagSlot={4}",
					DateTime.Now.ToString("HH:mm:ss"), p.CharID, petSlot, eqSlot, bagSlot));
				return false;
			}
			PetData pet = p.GetPet(petSlot);
			if (pet == null || pet.NpcID == 0 || pet.EquipIds == null)
			{
				Log(string.Format("[{0}] PetUnequip FAIL pet null char={1} petSlot={2}",
					DateTime.Now.ToString("HH:mm:ss"), p.CharID, petSlot));
				return false;
			}
			ushort eqId = pet.EquipIds[eqSlot - 1];
			byte eqDmg = (pet.EquipDamages != null) ? pet.EquipDamages[eqSlot - 1] : (byte)0;
			if (eqId == 0)
			{
				Log(string.Format("[{0}] PetUnequip FAIL eqId=0 char={1} petSlot={2} eqSlot={3}",
					DateTime.Now.ToString("HH:mm:ss"), p.CharID, petSlot, eqSlot));
				return false;
			}

			InvItem eqInv = CreateInvItem(eqId, eqDmg);
			byte dstSlot = 0;
			if (p.Inv[bagSlot].ItemID == 0 && p.Inv[bagSlot].Parent == 0 && p.Inv.CanPlace(bagSlot, eqInv))
			{
				dstSlot = bagSlot;
			}
			else
			{
				for (byte s = 1; s <= 50; s++)
				{
					if (p.Inv[s].ItemID == 0 && p.Inv[s].Parent == 0 && p.Inv.CanPlace(s, eqInv))
					{
						dstSlot = s;
						break;
					}
				}
			}
			if (dstSlot == 0)
			{
				SendChatNotice(p, "[寵物] 背包空間不足，無法卸下裝備");
				Log(string.Format("[{0}] PetUnequip FAIL bag full char={1} petSlot={2} eqSlot={3} reqSlot={4}",
					DateTime.Now.ToString("HH:mm:ss"), p.CharID, petSlot, eqSlot, bagSlot));
				return false;
			}

			int placed = p.Inv.AddItem(eqInv, dstSlot, false);
			if (placed <= 0)
			{
				Log(string.Format("[{0}] PetUnequip FAIL AddItem placed=0 char={1} dstSlot={2} eqId={3}",
					DateTime.Now.ToString("HH:mm:ss"), p.CharID, dstSlot, eqId));
				return false;
			}

			pet.EquipIds[eqSlot - 1] = 0;
			if (pet.EquipDamages != null) pet.EquipDamages[eqSlot - 1] = 0;

			PetHelper.RecalcPetEquipBonuses(pet, global::System.cGlobal.ItemDatManager);
			p.SavePetsNow();
			p.SendPetUnequipAck(petSlot, eqSlot, dstSlot);
			p.SendPetAllStats(pet);
			if (p.MountedPetSlot == petSlot)
			{
				p.RecalcMountedSaddleBonuses(true);
			}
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

		private void RecvOpenLuckyBag(Player r, RecievePacket p)
		{
			if (r == null || p == null) return;
			byte slot = p.Unpack8();
			if (!MallBoxHelper.TryOpenBox(r, slot, 0, false))
			{
				ushort iid = (r.Inv != null && slot >= 1 && slot <= 50 && r.Inv[slot] != null) ? r.Inv[slot].ItemID : (ushort)0;
				byte ammt = (r.Inv != null && slot >= 1 && slot <= 50 && r.Inv[slot] != null) ? r.Inv[slot].Ammt : (byte)0;
				Log(string.Format("[{0}] RecvOpenLuckyBag FAIL char={1} slot={2} item={3} ammt={4}",
					DateTime.Now.ToString("HH:mm:ss"), r.CharID, slot, iid, ammt));
				r.Send(Tools.FromFormat("bb", 23, 15));
			}
		}

		private void RecvTeleportScroll(Player r, RecievePacket p)
		{
			if (r == null || p == null) return;
			byte slot = p.Unpack8();
			byte destId = (p.GetPtr() < p.Count) ? p.Unpack8() : (byte)0;
			if (!MallBoxHelper.TryUseTeleportScroll(r, slot, destId))
			{
				Log(string.Format("[{0}] RecvTeleportScroll FAIL char={1} slot={2} dest={3}",
					DateTime.Now.ToString("HH:mm:ss"), r.CharID, slot, destId));
				r.Send(Tools.FromFormat("bb", 23, 15));
			}
		}

		private void RecvUseExchangeTicket(Player r, RecievePacket p)
		{
			if (r == null || p == null) return;
			byte slot = p.Unpack8();
			if (!MallBoxHelper.TryUseExchangeTicket(r, slot, 0))
			{
				ushort iid = (r.Inv != null && slot >= 1 && slot <= 50 && r.Inv[slot] != null) ? r.Inv[slot].ItemID : (ushort)0;
				Log(string.Format("[{0}] RecvUseExchangeTicket FAIL char={1} slot={2} item={3}",
					DateTime.Now.ToString("HH:mm:ss"), r.CharID, slot, iid));
				r.Send(Tools.FromFormat("bb", 23, 15));
			}
		}

		private void RecvUsePotentialPill(Player r, RecievePacket p)
		{
			if (r == null || p == null) return;
			byte slot = p.Unpack8();
			byte target = (p.GetPtr() < p.Count) ? p.Unpack8() : (byte)0;
			if (!MallBoxHelper.TryUsePotentialPill(r, slot, target))
			{
				ushort iid = (r.Inv != null && slot >= 1 && slot <= 50 && r.Inv[slot] != null) ? r.Inv[slot].ItemID : (ushort)0;
				Log(string.Format("[{0}] RecvUsePotentialPill FAIL char={1} slot={2} target={3} item={4}",
					DateTime.Now.ToString("HH:mm:ss"), r.CharID, slot, target, iid));
				r.Send(Tools.FromFormat("bb", 23, 15));
			}
		}

		private static void SendChatNotice(Player p, string msg)
		{
			if (p == null || string.IsNullOrEmpty(msg)) return;
			try
			{
				SendPacket sp = new SendPacket(17652);
				sp.Pack8(2);
				sp.Pack8(2);
				sp.Pack32(0);
				byte[] bytes = global::System.Text.Encoding.GetEncoding(950).GetBytes(msg);
				if (bytes.Length > 0) sp.PackArray(bytes);
				p.Send(sp);
			}
			catch
			{
			}
		}
	}
}
