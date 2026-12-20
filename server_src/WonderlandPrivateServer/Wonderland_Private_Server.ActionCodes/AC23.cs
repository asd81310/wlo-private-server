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
			FishingManager.ClearPlayer(charId);
			RemoteControlManager.ClearPlayer(charId);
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

		private static bool HasBytes(RecievePacket p, int needed)
		{
			return p != null && p.Buffer != null && needed >= 0 && (p.GetPtr() + needed) <= p.Count;
		}

		private static bool IsPlayerBusy(Player p)
		{
			if (p == null) return true;
			if (p.MyBattle != null) return true;
			if (p.CharID > 0 && BattleManager.IsInBattle(p.CharID)) return true;
			if (p.CharID > 0 && TradeManager.IsInTrade(p.CharID)) return true;
			return false;
		}

		private static byte ResolveAnchorSlot(Inventory inv, byte slot)
		{
			if (inv == null || slot < 1 || slot > 50)
			{
				return 0;
			}
			InvItem raw = inv[slot];
			if (raw == null)
			{
				return 0;
			}
			if (raw.ItemID == 0 && raw.Parent >= 1 && raw.Parent <= 50)
			{
				slot = raw.Parent;
			}
			return slot;
		}

		private static bool MatchesActiveVehicleSlot(Player p, byte slot)
		{
			if (p == null || p.ActiveVehicleId == 0 || slot < 1 || slot > 50)
			{
				return false;
			}
			if (p.MatchesVehicleItem(slot, p.ActiveVehicleId))
			{
				return true;
			}
			return p.ActiveVehicleItemId != 0 && p.MatchesVehicleItem(slot, p.ActiveVehicleItemId);
		}

		private static bool IsMountedVehicleSlot(Player p, byte slot)
		{
			if (!MatchesActiveVehicleSlot(p, slot))
			{
				return false;
			}
			if (p.ActiveVehicleSlot == slot)
			{
				return true;
			}
			if (p.ActiveVehicleSlot >= 1 && p.ActiveVehicleSlot <= 50 && MatchesActiveVehicleSlot(p, p.ActiveVehicleSlot))
			{
				return false;
			}
			return true;
		}

		private static void SuppressDownstream(RecievePacket p)
		{
			if (p != null && p.Buffer != null && p.Buffer.Length > 4)
			{
				p.Buffer[4] = 0;
			}
		}

		private static void SendUnlock15(Player p)
		{
			if (p != null)
			{
				p.Send(Tools.FromFormat("bb", 23, 15));
			}
		}

		private static void SendCompoundReject(Player p, bool alsoUnlock15)
		{
			if (p == null) return;
			p.Send(Tools.FromFormat("bb", 23, 13));
			if (alsoUnlock15)
			{
				p.Send(Tools.FromFormat("bb", 23, 15));
			}
		}

		public override void ProcessPkt(Player r, RecievePacket p)
		{
			if (r == null || p == null || p.Buffer == null)
			{
				return;
			}
			if (!HasBytes(p, 1))
			{
				SuppressDownstream(p);
				SendUnlock15(r);
				return;
			}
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
			case 3:
			case 124:
				GuardDropItem(r, p);
				break;
			case 14:
			case 87:
			case 115:
				RecvCompound(r, p);
				break;
			case 15:
				GuardUseItem(r, p);
				break;
			case 17:
				RecvPetEquip(r, p);
				break;
			case 18:
				RecvPetUnequip(r, p);
				break;
			case 53:
				RecvFishingStart(r, p);
				break;
			case 54:
				RecvFishingStop(r, p);
				break;
			case 71:
				RecvTentFurnitureRest(r, p);
				break;
			case 74:
			case 75:
			case 120:
			case 128:
				RecvOpenLuckyBag(r, p);
				break;
			case 76:
				RecvRemoteItemUse(r, p);
				break;
			case 78:
				RecvRemoteStart(r, p);
				break;
			case 79:
				RecvRemoteStop(r, p);
				break;
			case 82:
				RecvAltUseItem(r, p);
				break;
			case 83:
				RecvStatResetScroll(r, p, false);
				break;
			case 84:
				RecvRepairItemUi(r, p);
				break;
			case 85:
				RecvStatResetScroll(r, p, true);
				break;
			case 86:
				RecvUnsocketGemUi(r, p);
				break;
			case 89:
				RecvTeleportScroll(r, p);
				break;
			case 91:
				RecvDogBone(r, p);
				break;
			case 92:
			case 93:
				RecvTentCustomizeApply(r, p, b);
				break;
			case 94:
				RecvTentCustomizeStart(r, p);
				break;
			case 96:
				RecvUseExchangeTicket(r, p);
				break;
			case 99:
				RecvTentPianoSit(r, p);
				break;
			case 105:
				RecvEquipUiConfirm(r, p);
				break;
			case 107:
				RecvBattleDelayClock(r, p);
				break;
			case 109:
				RecvBambooCopter(r, p);
				break;
			case 111:
				RecvSub111(r, p);
				break;
			case 112:
				RecvGiftPackBox(r, p);
				break;
			case 114:
				RecvTransformRiceball(r, p);
				break;
			case 125:
				RecvCapsuleVehicle(r, p);
				break;
			case 126:
			case 130:
				RecvUsePotentialPill(r, p);
				break;
			case 127:
				RecvChaosCrystal(r, p);
				break;
			case 133:
				RecvChoiceCard(r, p);
				break;
			case 134:
				RecvFuelTank(r, p);
				break;
			case 135:
				RecvCompanionRebirthPill(r, p);
				break;
			case 136:
				RecvEnhancePetSaddle(r, p);
				break;
			case 137:
				RecvCapsuleFurniture(r, p);
				break;
			case 181:
				RecvMiscBagOpen(r, p);
				break;
			}
		}

		private void GuardDropItem(Player r, RecievePacket p)
		{
			if (r == null || p == null) return;
			if (r.Inv == null || IsPlayerBusy(r) || !HasBytes(p, 3))
			{
				SuppressDownstream(p);
				SendUnlock15(r);
				return;
			}
			byte rawSlot = p.Unpack8();
			byte qty = p.Unpack8();
			byte slot = ResolveAnchorSlot(r.Inv, rawSlot);
			if (slot < 1 || slot > 50 || qty == 0 || r.Inv[slot] == null || r.Inv[slot].ItemID == 0 || r.Inv[slot].Ammt == 0)
			{
				SuppressDownstream(p);
				SendUnlock15(r);
				return;
			}
		}

		private void GuardUseItem(Player r, RecievePacket p)
		{
			if (r == null || p == null) return;
			try
			{
				if (r.Inv == null || IsPlayerBusy(r) || !HasBytes(p, 3))
				{
					SuppressDownstream(p);
					SendUnlock15(r);
					return;
				}
				byte rawSlot = p.Unpack8();
				byte slot = ResolveAnchorSlot(r.Inv, rawSlot);
				if (slot < 1 || slot > 50 || r.Inv[slot] == null || r.Inv[slot].ItemID == 0 || r.Inv[slot].Ammt == 0)
				{
					SuppressDownstream(p);
					SendUnlock15(r);
					return;
				}
			}
			catch (Exception ex)
			{
				SuppressDownstream(p);
				SendUnlock15(r);
				Log(string.Format("[{0}] GuardUseItem EX: {1}", DateTime.Now.ToString("HH:mm:ss"), ex.Message));
			}
		}

		private void Recv2(Player p, RecievePacket r)
		{
			try
			{
				if (p == null || p.CurMap == null || p.Inv == null || r == null)
				{
					return;
				}
				if (IsPlayerBusy(p) || !HasBytes(r, 1))
				{
					SendUnlock15(p);
					return;
				}
				byte b = r.Unpack8();
				byte b2 = HasBytes(r, 1) ? r.Unpack8() : (byte)0;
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
					SendUnlock15(p);
					return;
				}
				string gKey = num + ":" + evGroundItem.clickId;
				DateTime readyAt;
				if (_groundRespawn.TryGetValue(gKey, out readyAt) && DateTime.Now < readyAt)
				{
					SendUnlock15(p);
					return;
				}
				int added = p.Inv.AddItem((ushort)evGroundItem.itemID, 1);
				if (added <= 0)
				{
					Log(string.Format("[{0}] Recv2 clickID={1} map={2} -> inv full, reject itemID={3}", DateTime.Now.ToString("HH:mm:ss"), evGroundItem.clickId, num, evGroundItem.itemID));
					SendUnlock15(p);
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

		private void RecvFishingStart(Player r, RecievePacket p)
		{
			try
			{
				if (r == null) return;
				byte param1 = HasBytes(p, 1) ? p.Unpack8() : (byte)0;
				byte param2 = HasBytes(p, 1) ? p.Unpack8() : (byte)0;
				FishingManager.StartFishing(r, param1, param2);
			}
			catch (Exception ex)
			{
				Log(string.Format("[{0}] RecvFishingStart EX: {1}\r\n{2}", DateTime.Now.ToString("HH:mm:ss"), ex.Message, ex.StackTrace));
			}
		}

		private void RecvFishingStop(Player r, RecievePacket p)
		{
			try
			{
				if (r == null) return;
				FishingManager.StopFishing(r, true);
			}
			catch (Exception ex)
			{
				Log(string.Format("[{0}] RecvFishingStop EX: {1}\r\n{2}", DateTime.Now.ToString("HH:mm:ss"), ex.Message, ex.StackTrace));
			}
		}

		private void RecvRemoteStart(Player r, RecievePacket p)
		{
			try
			{
				if (r == null) return;
				byte[] rawConfig = new byte[0];
				if (p != null && p.Buffer != null)
				{
					int ptr = p.GetPtr();
					int rem = p.Count - ptr;
					if (rem > 0 && ptr >= 0 && ptr + rem <= p.Buffer.Length)
					{
						rawConfig = new byte[rem];
						Buffer.BlockCopy(p.Buffer, ptr, rawConfig, 0, rem);
					}
				}
				RemoteControlManager.StartRemote(r, rawConfig);
			}
			catch (Exception ex)
			{
				Log(string.Format("[{0}] RecvRemoteStart EX: {1}\r\n{2}", DateTime.Now.ToString("HH:mm:ss"), ex.Message, ex.StackTrace));
			}
		}

		private void RecvRemoteStop(Player r, RecievePacket p)
		{
			try
			{
				if (r == null) return;
				RemoteControlManager.StopRemote(r, false);
			}
			catch (Exception ex)
			{
				Log(string.Format("[{0}] RecvRemoteStop EX: {1}\r\n{2}", DateTime.Now.ToString("HH:mm:ss"), ex.Message, ex.StackTrace));
			}
		}

		private void RecvCompound(Player p, RecievePacket r)
		{
			try
			{
				if (p == null || p.Inv == null || r == null) return;
				if (IsPlayerBusy(p))
				{
					SendCompoundReject(p, true);
					return;
				}
				if (!HasBytes(r, 1))
				{
					SendCompoundReject(p, true);
					return;
				}
				byte cnt = r.Unpack8();
				if (cnt < 2 || cnt > 50 || !HasBytes(r, cnt))
				{
					SendCompoundReject(p, true);
					return;
				}
				List<byte> slots = new List<byte>(cnt);
				for (int i = 0; i < cnt; i++)
				{
					byte rawSlot = r.Unpack8();
					byte anchor = ResolveAnchorSlot(p.Inv, rawSlot);
					if (anchor < 1 || anchor > 50 || slots.Contains(anchor))
					{
						SendCompoundReject(p, true);
						return;
					}
					slots.Add(anchor);
				}
				ProcessCompound(p, slots);
			}
			catch (Exception ex)
			{
				SendCompoundReject(p, true);
				Log(string.Format("[{0}] RecvCompound EX: {1}", DateTime.Now.ToString("HH:mm:ss"), ex.Message));
			}
		}

		private static readonly string[] _limitStageNames = new string[]
		{
			"晨星魔導石", "逆天魔導石", "橘彩魔導石", "綠森魔導石",
			"蒼紫魔導石", "凝彩魔導石", "黑風魔導石", "紫氣魔導石",
			"白羽魔導石", "青蘭魔導石", "紫光魔導石", "夜影魔導石",
			"綠彩魔導石", "黃彩魔導石", "藍彩魔導石", "恆彩魔導石"
		};

		public static bool IsBaseChaosCrystalEnhancer(ushort itemId)
		{
			return itemId == 61062 || itemId == 61079 || itemId == 61080;
		}

		public static bool IsLimitMagicStoneEnhancer(ushort itemId)
		{
			return itemId == 61081 || itemId == 61082 || itemId == 61083;
		}

		public static bool IsChaosCrystalEnhancer(ushort itemId)
		{
			return IsBaseChaosCrystalEnhancer(itemId) || IsLimitMagicStoneEnhancer(itemId);
		}

		public static bool IsChaosStageCrystal(ushort itemId)
		{
			return (itemId >= 61063 && itemId <= 61078) || (itemId >= 61084 && itemId <= 61099);
		}

		public static int GetChaosSuccessRatePct(byte currentStage, ushort crystalItemId)
		{
			if (crystalItemId == 61080 || crystalItemId == 61083) return 100; // 真混沌結晶 / 真極限魔導石: 100%
			if (IsLimitMagicStoneEnhancer(crystalItemId))
			{
				if (currentStage <= 16) return 100; // 第一顆 (16 -> 17 晨星魔導石): 100%
				if (currentStage <= 21) return 50;  // 17..21 (升至 18..22): 50%
				if (currentStage <= 26) return 35;  // 22..26 (升至 23..27): 35%
				return 20;                          // 27..31 (升至 28..32): 20%
			}
			if (currentStage < 5) return 70;        // 0..4 (升至 1..5): 70%
			if (currentStage < 10) return 50;       // 5..9 (升至 6..10): 50%
			return 30;                              // 10..15 (升至 11..16): 30%
		}

		public static string GetChaosStageName(byte stage)
		{
			if (stage < 1 || stage > 32) return "無";
			if (stage <= 16)
			{
				ushort stageItemId = (ushort)(61062 + stage);
				ItemPriceInfo info = ItemDatLoader.Loaded ? ItemDatLoader.Get(stageItemId) : null;
				if (info != null && !string.IsNullOrEmpty(info.Name) && info.Name.Trim() != "測試用")
				{
					return info.Name;
				}
				return stageItemId.ToString();
			}
			else
			{
				ushort stageItemId = (ushort)(61067 + stage); // 17..32 -> 61084..61099
				ItemPriceInfo info = ItemDatLoader.Loaded ? ItemDatLoader.Get(stageItemId) : null;
				if (info != null && !string.IsNullOrEmpty(info.Name) && info.Name.Trim() != "測試用")
				{
					return info.Name;
				}
				return _limitStageNames[stage - 17];
			}
		}

		public static string GetChaosEnhancerName(ushort itemId, string rawName)
		{
			if (!string.IsNullOrEmpty(rawName) && rawName.Trim().Length > 0 && rawName.Trim() != "測試用")
			{
				return rawName;
			}
			if (ItemDatLoader.Loaded)
			{
				ItemPriceInfo info = ItemDatLoader.Get(itemId);
				if (info != null && !string.IsNullOrEmpty(info.Name) && info.Name.Trim().Length > 0 && info.Name.Trim() != "測試用")
				{
					return info.Name;
				}
			}
			if (itemId == 61081) return "極限魔導石";
			if (itemId == 61082) return "影極限魔導石";
			if (itemId == 61083) return "真極限魔導石";
			if (itemId == 61062) return "混沌結晶";
			if (itemId == 61079) return "影混沌結晶";
			if (itemId == 61080) return "真混沌結晶";
			return itemId.ToString();
		}

		private static bool IsGemOrDiamond(InvItem it)
		{
			if (it == null || it.ItemID == 0) return false;
			if (IsChaosCrystalEnhancer(it.ItemID) || IsChaosStageCrystal(it.ItemID))
			{
				return false;
			}
			byte t = (byte)it.Type;
			if (t == 52 || t == 54) return true;
			return it.ItemID >= 61001 && it.ItemID <= 62999;
		}

		private static bool IsForgeScroll(InvItem it)
		{
			if (it == null || it.ItemID == 0) return false;
			if (it.ItemID == 34238 || it.ItemID == 34239 || it.ItemID == 34246 || it.ItemID == 34247) return true;
			string nm = it.Name ?? "";
			return nm.IndexOf("鍛造卷", StringComparison.Ordinal) >= 0 || nm.IndexOf("鍛造捲", StringComparison.Ordinal) >= 0;
		}

		private static bool TryHandleSpecialCompoundPair(Player p, byte slotA, byte slotB)
		{
			if (p == null || p.Inv == null || slotA == slotB || slotA < 1 || slotA > 50 || slotB < 1 || slotB > 50) return false;
			InvItem a = p.Inv[slotA];
			InvItem b = p.Inv[slotB];
			if (a == null || b == null || a.ItemID == 0 || b.ItemID == 0 || a.Ammt == 0 || b.Ammt == 0) return false;

			// 1. Un-socketing: 34152 (拆卸鉗子) / 34155 (拆卸小鉗子) + Equipment with SocketID != 0
			bool aPlier = (a.ItemID == 34155 || a.ItemID == 34152);
			bool bPlier = (b.ItemID == 34155 || b.ItemID == 34152);
			if (aPlier || bPlier)
			{
				byte plierSlot = aPlier ? slotA : slotB;
				byte eqSlot = aPlier ? slotB : slotA;
				InvItem plier = p.Inv[plierSlot];
				InvItem eq = p.Inv[eqSlot];
				if (plier == null || (plier.ItemID != 34155 && plier.ItemID != 34152) || plier.Ammt == 0 || eq == null || eq.Ammt == 0 || (byte)eq.Wear_At < 1 || (byte)eq.Wear_At > 6 || eq.SocketID == 0)
				{
					SendCompoundReject(p, true);
					SendChatNotice(p, "[煉金] 請放入已鑲嵌寶石的裝備與拆卸鉗子／拆卸小鉗子");
					return true;
				}
				if (IsChaosStageCrystal(eq.SocketID))
				{
					SendCompoundReject(p, true);
					SendChatNotice(p, "[煉金] 混沌結晶／極限魔導石無法使用鉗子拆卸！");
					return true;
				}
				List<KeyValuePair<ushort, int>> gemBatch = new List<KeyValuePair<ushort, int>>(1);
				gemBatch.Add(new KeyValuePair<ushort, int>(eq.SocketID, 1));
				if (!p.Inv.CanAddBatch(gemBatch))
				{
					SendCompoundReject(p, true);
					SendChatNotice(p, "[煉金] 背包空間不足，無法拆下寶石");
					return true;
				}
				ushort removedGem = eq.SocketID;
				ushort eqItemId = eq.ItemID;
				InvItem removedPlier = p.Inv.RemoveItem(plierSlot, 1, true);
				if (removedPlier == null || removedPlier.ItemID == 0)
				{
					SendCompoundReject(p, true);
					return true;
				}
				int gemAdded = p.Inv.AddItem(removedGem, 1);
				if (gemAdded <= 0)
				{
					p.Inv.AddItem(removedPlier, plierSlot, true);
					SendCompoundReject(p, true);
					SendChatNotice(p, "[煉金] 背包空間不足，無法拆下寶石");
					return true;
				}
				eq.SocketID = 0;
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
			// 2a. Chaos Crystal (61062/61079/61080) & Limit Magic Stone (61081/61082/61083): independent BombID layer (coexists with SocketID)
			bool aChaos = IsChaosCrystalEnhancer(a.ItemID);
			bool bChaos = IsChaosCrystalEnhancer(b.ItemID);
			if ((aEq && bChaos) || (bEq && aChaos))
			{
				byte eqSlot = aEq ? slotA : slotB;
				byte crySlot = aEq ? slotB : slotA;
				return TryApplyChaosCrystal(p, eqSlot, crySlot, true);
			}
			// 2a2. Reject stage crystals (61063..61078, 61084..61099) from direct normal socketing
			bool aChaosStage = IsChaosStageCrystal(a.ItemID);
			bool bChaosStage = IsChaosStageCrystal(b.ItemID);
			if ((aEq && bChaosStage) || (bEq && aChaosStage))
			{
				SendCompoundReject(p, true);
				SendChatNotice(p, "[混沌結晶] 階段結晶／魔導石（61063～61078、61084～61099）無法直接鑲嵌，請改用混沌結晶或極限魔導石升階！");
				return true;
			}
			bool aGem = IsGemOrDiamond(a);
			bool bGem = IsGemOrDiamond(b);
			if ((aEq && bGem) || (bEq && aGem))
			{
				byte eqSlot = aEq ? slotA : slotB;
				byte gemSlot = aEq ? slotB : slotA;
				InvItem eq = p.Inv[eqSlot];
				InvItem gem = p.Inv[gemSlot];
				if (eq == null || gem == null || eq.Ammt == 0 || gem.Ammt == 0 || eq.SocketID != 0)
				{
					SendCompoundReject(p, true);
					SendChatNotice(p, "[煉金] 該裝備已鑲嵌寶石，請先使用拆卸小鉗子(34155)拆下");
					return true;
				}
				ushort eqItemId = eq.ItemID;
				ushort gemId = gem.ItemID;
				string gemName = !string.IsNullOrEmpty(gem.Name) ? gem.Name : gemId.ToString();
				string eqName = !string.IsNullOrEmpty(eq.Name) ? eq.Name : eqItemId.ToString();
				InvItem removedGemItem = p.Inv.RemoveItem(gemSlot, 1, true);
				if (removedGemItem == null || removedGemItem.ItemID == 0)
				{
					SendCompoundReject(p, true);
					return true;
				}
				eq.SocketID = gemId;
				byte newEqSlot = p.Inv.SendSlotRefresh(eqSlot);
				p.Send(Tools.FromFormat("bbWbb", 23, 13, eqItemId, (byte)1, newEqSlot));
				PersistPlayer(p);
				SendChatNotice(p, string.Format("[煉金] 成功將 {0} 鑲嵌至 {1}！", gemName, eqName));
				Log(string.Format("[{0}] Socket OK char={1} eq={2} gem={3} slot={4}->{5}", DateTime.Now.ToString("HH:mm:ss"), p.CharID, eqItemId, gemId, eqSlot, newEqSlot));
				return true;
			}
			// 2b. D3-03: Reject gem paired with non-wearable item (avoid socketing gems onto consumables/materials)
			if ((aGem && !bEq && !bGem) || (bGem && !aEq && !aGem))
			{
				SendCompoundReject(p, true);
				SendChatNotice(p, "[煉金] 寶石僅能鑲嵌於可穿戴裝備（頭部／身體／武器／手部／披風／腳部）");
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
				if (eq == null || scroll == null || eq.Ammt == 0 || scroll.Ammt == 0 || eq.Forge >= 200)
				{
					SendCompoundReject(p, true);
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
				else if (scroll.ItemID == 34246 || scrollName.IndexOf("權天使", StringComparison.Ordinal) >= 0)
				{
					successPct = 60; successDelta = 1; failDelta = 0;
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
				InvItem removedScroll = p.Inv.RemoveItem(scrollSlot, 1, true);
				if (removedScroll == null || removedScroll.ItemID == 0)
				{
					SendCompoundReject(p, true);
					return true;
				}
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

			// 4. Magnifier (34179): Equipment + 34179
			if ((aEq && b.ItemID == 34179) || (bEq && a.ItemID == 34179))
			{
				byte eqSlot = aEq ? slotA : slotB;
				byte magSlot = aEq ? slotB : slotA;
				InvItem eq = p.Inv[eqSlot];
				InvItem mag = p.Inv[magSlot];
				if (eq == null || mag == null || eq.Ammt == 0 || mag.Ammt == 0)
				{
					SendCompoundReject(p, true);
					return true;
				}
				ushort eqItemId = eq.ItemID;
				if (p.Inv.RemoveItem(magSlot, 1, true) == null)
				{
					SendCompoundReject(p, true);
					return true;
				}
				byte newEqSlot = p.Inv.SendSlotRefresh(eqSlot);
				p.Send(Tools.FromFormat("bbWbb", 23, 13, eqItemId, (byte)1, newEqSlot));
				PersistPlayer(p);
				SendChatNotice(p, MallBoxHelper.BuildEquipmentInspectMessage(eq, string.Format("背包第{0}格", newEqSlot)));
				return true;
			}

			// 5. Restore Box (34198): Equipment + 34198
			if ((aEq && b.ItemID == 34198) || (bEq && a.ItemID == 34198))
			{
				byte eqSlot = aEq ? slotA : slotB;
				byte boxSlot = aEq ? slotB : slotA;
				InvItem eq = p.Inv[eqSlot];
				InvItem box = p.Inv[boxSlot];
				if (eq == null || box == null || eq.Ammt == 0 || box.Ammt == 0 ||
					(eq.SewID == 0 && eq.Forge == 0 && eq.SocketID == 0 && eq.BombID == 0))
				{
					SendCompoundReject(p, true);
					SendChatNotice(p, "[還原寶盒] 該裝備沒有可還原的外觀縫合或改造狀態！");
					return true;
				}
				ushort eqItemId = eq.ItemID;
				if (p.Inv.RemoveItem(boxSlot, 1, true) == null)
				{
					SendCompoundReject(p, true);
					return true;
				}
				string msg = MallBoxHelper.RestoreEquipmentItem(eq);
				byte newEqSlot = p.Inv.SendSlotRefresh(eqSlot);
				p.Send(Tools.FromFormat("bbWbb", 23, 13, eqItemId, (byte)1, newEqSlot));
				PersistPlayer(p);
				SendChatNotice(p, msg);
				return true;
			}

			return false;
		}

		private static bool TryHandleSpecialCompoundTriple(Player p, byte slotA, byte slotB, byte slotC)
		{
			byte[] slots = new byte[] { slotA, slotB, slotC };
			int kitIndex = -1;
			ushort kitItemId = 0;
			for (int i = 0; i < 3; i++)
			{
				InvItem it = p.Inv[slots[i]];
				if (it != null && (it.ItemID == 34167 || it.ItemID == 34170) && it.Ammt > 0)
				{
					kitIndex = i;
					kitItemId = it.ItemID;
					break;
				}
			}
			if (kitIndex < 0)
			{
				return false;
			}
			bool isWeaponMold = (kitItemId == 34170);
			byte kitSlot = slots[kitIndex];
			byte baseSlot = 0;
			byte lookSlot = 0;
			for (int i = 0; i < 3; i++)
			{
				if (i == kitIndex) continue;
				if (baseSlot == 0) baseSlot = slots[i];
				else lookSlot = slots[i];
			}
			InvItem baseItem = p.Inv[baseSlot];
			InvItem lookItem = p.Inv[lookSlot];
			if (isWeaponMold)
			{
				if (!MallBoxHelper.IsWearableEquipment(baseItem) || !MallBoxHelper.IsWearableEquipment(lookItem) ||
					(byte)baseItem.Wear_At != 3 || (byte)lookItem.Wear_At != 3 || baseItem.Type != lookItem.Type)
				{
					SendCompoundReject(p, true);
					SendChatNotice(p, "[武器鑄模] 武器外觀縫合需要兩把同類型的武器（第1把保留數值、第2把作為外觀素材）！");
					return true;
				}
			}
			else
			{
				if (!MallBoxHelper.IsWearableEquipment(baseItem) || !MallBoxHelper.IsWearableEquipment(lookItem) ||
					baseItem.Wear_At != lookItem.Wear_At)
				{
					SendCompoundReject(p, true);
					SendChatNotice(p, "[針線包] 外觀縫合需要兩件同部位可穿戴裝備（第1件保留數值、第2件作為外觀素材）！");
					return true;
				}
			}
			ushort baseItemId = baseItem.ItemID;
			ushort lookItemId = lookItem.ItemID;
			string baseName = !string.IsNullOrEmpty(baseItem.Name) ? baseItem.Name : baseItemId.ToString();
			string lookName = !string.IsNullOrEmpty(lookItem.Name) ? lookItem.Name : lookItemId.ToString();
			if (p.Inv.RemoveItem(kitSlot, 1, true) == null)
			{
				SendCompoundReject(p, true);
				return true;
			}
			if (p.Inv.RemoveItem(lookSlot, 1, true) == null)
			{
				p.Inv.AddItem(kitItemId, 1);
				SendCompoundReject(p, true);
				return true;
			}
			baseItem.SewID = lookItemId;
			byte newBaseSlot = p.Inv.SendSlotRefresh(baseSlot);
			p.Send(Tools.FromFormat("bbWbb", 23, 13, baseItemId, (byte)1, newBaseSlot));
			PersistPlayer(p);
			string tag = isWeaponMold ? "[武器鑄模]" : "[針線包]";
			SendChatNotice(p, string.Format("{0} 外觀縫合成功！{1} 已套用 {2} 的外觀（保留原數值）。", tag, baseName, lookName));
			return true;
		}

		private const uint AlchemyExpGainSuccess = 5u;
		private const uint AlchemyExpGainGreatSuccess = 8u;

		private static void ResolvePlayerAlchemySkill(Player p, out ushort activeSkillId, out int alchemyTier, out int alchemyLevel)
		{
			activeSkillId = 0;
			alchemyTier = 0;
			alchemyLevel = 0;
			if (p == null) return;

			byte lvHigh = p.GetSkillLevel(CompoundDatLoader.SkillIdHighAlchemy);
			if (lvHigh > 0)
			{
				activeSkillId = CompoundDatLoader.SkillIdHighAlchemy;
				alchemyTier = 3;
				alchemyLevel = lvHigh;
				return;
			}
			byte lvMid = p.GetSkillLevel(CompoundDatLoader.SkillIdMidAlchemy);
			if (lvMid > 0)
			{
				activeSkillId = CompoundDatLoader.SkillIdMidAlchemy;
				alchemyTier = 2;
				alchemyLevel = lvMid;
				return;
			}
			byte lvBasic = p.GetSkillLevel(CompoundDatLoader.SkillIdBasicAlchemy);
			if (lvBasic > 0)
			{
				activeSkillId = CompoundDatLoader.SkillIdBasicAlchemy;
				alchemyTier = 1;
				alchemyLevel = lvBasic;
			}
		}

		private static byte ResolveAlchemySkillMaxLevel(ushort skillId)
		{
			byte maxLv = SkillDatLoader.GetMaxLevel(skillId);
			if (maxLv == 0 && (skillId == CompoundDatLoader.SkillIdBasicAlchemy ||
				skillId == CompoundDatLoader.SkillIdMidAlchemy ||
				skillId == CompoundDatLoader.SkillIdHighAlchemy))
			{
				return 30;
			}
			return maxLv;
		}

		public static bool ProcessCompound(Player p, List<byte> slots)
		{
			return ProcessCompound(p, slots, null);
		}

		public static bool ProcessCompound(Player p, List<byte> slots, Random rngOverride)
		{
			if (p == null || p.Inv == null) return false;
			if (IsPlayerBusy(p))
			{
				SendCompoundReject(p, true);
				return false;
			}
			if (slots == null || slots.Count < 2 || slots.Count > 50)
			{
				SendCompoundReject(p, true);
				return false;
			}
			List<ItemPriceInfo> inputs = new List<ItemPriceInfo>(slots.Count);
			List<byte> validSlots = new List<byte>(slots.Count);
			for (int i = 0; i < slots.Count; i++)
			{
				byte rawSlot = slots[i];
				byte s = ResolveAnchorSlot(p.Inv, rawSlot);
				if (s < 1 || s > 50 || validSlots.Contains(s))
				{
					SendCompoundReject(p, true);
					return false;
				}
				InvItem inv = p.Inv[s];
				if (inv == null || inv.ItemID == 0 || inv.Ammt == 0)
				{
					SendCompoundReject(p, true);
					return false;
				}
				if (IsMountedVehicleSlot(p, s))
				{
					SendCompoundReject(p, true);
					SendChatNotice(p, "[煉金] 騎乘中的載具無法作為煉金材料");
					return false;
				}
				validSlots.Add(s);
				ItemPriceInfo info = ItemDatLoader.Get(inv.ItemID);
				if (info != null)
				{
					inputs.Add(info);
				}
			}
			if (validSlots.Count == 2 && TryHandleSpecialCompoundPair(p, validSlots[0], validSlots[1]))
			{
				return true;
			}
			if (validSlots.Count == 3 && TryHandleSpecialCompoundTriple(p, validSlots[0], validSlots[1], validSlots[2]))
			{
				return true;
			}
			// D3-03: Guard against accidentally destroying modified equipment in general 2~5 item alchemy
			for (int i = 0; i < validSlots.Count; i++)
			{
				InvItem chk = p.Inv[validSlots[i]];
				if (chk != null && chk.ItemID != 0 &&
					(chk.Forge > 0 || chk.SocketID != 0 || chk.BombID != 0 || chk.SewID != 0))
				{
					SendCompoundReject(p, true);
					SendChatNotice(p, "[煉金] 已加工（鍛造／鑲嵌／爆破／縫合）的裝備不可投入一般鍊金，已拒絕以免誤毀裝備");
					return false;
				}
			}
			if (!CompoundDatLoader.Loaded || inputs.Count < 2 || inputs.Count != validSlots.Count)
			{
				SendCompoundReject(p, true);
				return false;
			}

			int bookCount = 0;
			int bookTier = 0;
			int normalMaterialCount = 0;
			for (int i = 0; i < inputs.Count; i++)
			{
				int bt = CompoundDatLoader.GetAlchemyBookTier(inputs[i].ItemID);
				if (bt > 0)
				{
					bookCount++;
					if (bt > bookTier) bookTier = bt;
				}
				else
				{
					normalMaterialCount++;
				}
			}
			if (bookCount >= 2)
			{
				SendCompoundReject(p, true);
				SendChatNotice(p, "[煉金] 每次鍊金最多只能放入 1 本鍊金百科");
				return false;
			}
			if (normalMaterialCount < 2)
			{
				SendCompoundReject(p, true);
				SendChatNotice(p, "[煉金] 鍊金至少需要放入 2 件一般材料（鍊金百科不計入材料件數）");
				return false;
			}

			ushort activeSkillId;
			int alchemyTier;
			int alchemyLevel;
			ResolvePlayerAlchemySkill(p, out activeSkillId, out alchemyTier, out alchemyLevel);

			CompoundContext ctx = new CompoundContext();
			ctx.AlchemyTier = alchemyTier;
			ctx.AlchemySkillLevel = alchemyLevel;
			ctx.BookTier = bookTier;
			ctx.RejectMultipleBooks = true;

			CompoundResult compResult;
			bool compounded;
			if (rngOverride != null)
			{
				compounded = CompoundDatLoader.TryCompound(inputs, ctx, rngOverride, out compResult);
			}
			else
			{
				lock (_rngLock)
				{
					compounded = CompoundDatLoader.TryCompound(inputs, ctx, _rng, out compResult);
				}
			}
			ushort resultId = (compounded && compResult != null) ? compResult.ResultItemId : (ushort)0;
			if (!compounded || resultId == 0)
			{
				SendCompoundReject(p, true);
				SendChatNotice(p, "[煉金] 這組材料無法合成");
				Log(string.Format("[{0}] Compound no-match char={1} inputs={2} reason={3}",
					DateTime.Now.ToString("HH:mm:ss"), p.CharID, inputs.Count,
					(compResult != null && !string.IsNullOrEmpty(compResult.FailureReason)) ? compResult.FailureReason : "NONE"));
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
					SendCompoundReject(p, true);
					SendChatNotice(p, "[煉金] 背包空間不足，無法合成");
					return false;
				}
			}

			List<InvItem> consumed = new List<InvItem>(validSlots.Count);
			for (int i = 0; i < validSlots.Count; i++)
			{
				InvItem remItem = p.Inv.RemoveItem(validSlots[i], 1, true);
				if (remItem == null || remItem.ItemID == 0)
				{
					for (int j = 0; j < consumed.Count; j++)
					{
						p.Inv.AddItem(consumed[j], 0, true);
					}
					SendCompoundReject(p, true);
					return false;
				}
				consumed.Add(remItem);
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
				SendCompoundReject(p, true);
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

			if (activeSkillId != 0 && compResult.Outcome != CompoundOutcome.Downgrade)
			{
				uint expGain = (compResult.Outcome == CompoundOutcome.GreatSuccess) ? AlchemyExpGainGreatSuccess : AlchemyExpGainSuccess;
				ushort unlockedSkillId;
				p.AddSkillExp(activeSkillId, expGain, SkillDatLoader.CumulativeExpForLevel, ResolveAlchemySkillMaxLevel, SkillDatLoader.GetUpgradeSkill, out unlockedSkillId);
			}

			PersistPlayer(p);
			ItemPriceInfo resInfo = ItemDatLoader.Get(resultId);
			string resName = (resInfo != null && !string.IsNullOrEmpty(resInfo.Name)) ? resInfo.Name : resultId.ToString();
			string noSkillHint = (alchemyTier == 0) ? "（尚未學習鍊金術，物等上限受限，建議學習初階鍊金術）" : "";
			if (compResult.Outcome == CompoundOutcome.GreatSuccess)
			{
				SendChatNotice(p, string.Format("[煉金] 大成功（跳階）！合成獲得 {0}({1})（物等 {2}）！{3}", resName, resultId, compResult.ResultRank, noSkillHint));
			}
			else if (compResult.Outcome == CompoundOutcome.Downgrade)
			{
				SendChatNotice(p, string.Format("[煉金] 煉金失敗（降階），獲得 {0}({1})（物等 {2}）{3}", resName, resultId, compResult.ResultRank, noSkillHint));
			}
			else
			{
				SendChatNotice(p, string.Format("[煉金] 成功合成 {0}({1})（物等 {2}）！{3}", resName, resultId, compResult.ResultRank, noSkillHint));
			}
			Log(string.Format("[{0}] Compound {1} char={2} -> item={3}(rank={4},max={5}) slot={6} tier={7} lv={8} book={9}",
				DateTime.Now.ToString("HH:mm:ss"), compResult.Outcome, p.CharID, resultId, compResult.ResultRank,
				compResult.MaxAllowedRank, outSlot, alchemyTier, alchemyLevel, bookTier));
			return true;
		}

		private void RecvPetEquip(Player p, RecievePacket r)
		{
			try
			{
				if (p == null || r == null || !HasBytes(r, 2))
				{
					SendUnlock15(p);
					return;
				}
				byte petSlot = r.Unpack8();
				byte bagSlot = r.Unpack8();
				ProcessPetEquip(p, petSlot, bagSlot);
			}
			catch (Exception ex)
			{
				SendUnlock15(p);
				Log(string.Format("[{0}] RecvPetEquip EX: {1}", DateTime.Now.ToString("HH:mm:ss"), ex.Message));
			}
		}

		public static bool ProcessPetEquip(Player p, byte petSlot, byte bagSlot)
		{
			if (p == null || p.Inv == null) return false;
			if (IsPlayerBusy(p))
			{
				SendUnlock15(p);
				return false;
			}
			if (petSlot < 1 || petSlot > 4 || bagSlot < 1 || bagSlot > 50)
			{
				SendUnlock15(p);
				return false;
			}
			PetData pet = p.GetPet(petSlot);
			if (pet == null || pet.NpcID == 0)
			{
				SendUnlock15(p);
				return false;
			}
			bagSlot = ResolveAnchorSlot(p.Inv, bagSlot);
			if (bagSlot < 1 || bagSlot > 50 || IsMountedVehicleSlot(p, bagSlot))
			{
				SendUnlock15(p);
				return false;
			}
			InvItem bagItem = p.Inv[bagSlot];
			if (bagItem == null || bagItem.ItemID == 0 || bagItem.Ammt == 0)
			{
				SendUnlock15(p);
				return false;
			}
			byte wearAt = (byte)bagItem.Wear_At;
			if (wearAt < 1 || wearAt > 6)
			{
				SendUnlock15(p);
				return false;
			}

			ushort newId = bagItem.ItemID;
			byte newDmg = bagItem.Damage;
			byte newForge = bagItem.Forge;
			byte newBombId = bagItem.BombID;
			ushort newSocketId = bagItem.SocketID;
			ushort newSewId = bagItem.SewID;
			InvItem removed = p.Inv.RemoveItem(bagSlot, 1, false);
			if (removed == null || removed.ItemID == 0)
			{
				SendUnlock15(p);
				return false;
			}

			pet.EnsureArrays();
			ushort oldId = pet.EquipIds[wearAt - 1];
			byte oldDmg = pet.EquipDamages[wearAt - 1];
			byte oldForge = pet.EquipForges[wearAt - 1];
			byte oldBombId = pet.EquipBombIds[wearAt - 1];
			ushort oldSocketId = pet.EquipSockets[wearAt - 1];
			ushort oldSewId = pet.EquipSewIds[wearAt - 1];
			if (oldId > 0)
			{
				InvItem oldInv = CreateInvItem(oldId, oldDmg, oldForge, oldBombId, oldSocketId, oldSewId);
				if (p.Inv.AddItem(oldInv, bagSlot, false) <= 0)
				{
					p.Inv.AddItem(removed, bagSlot, false);
					SendUnlock15(p);
					return false;
				}
			}

			pet.SetEquip(wearAt, newId, newDmg, newForge, newBombId, newSocketId, newSewId);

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
				if (p == null || r == null || !HasBytes(r, 3))
				{
					SendUnlock15(p);
					return;
				}
				byte petSlot = r.Unpack8();
				byte eqSlot = r.Unpack8();
				byte bagSlot = r.Unpack8();
				ProcessPetUnequip(p, petSlot, eqSlot, bagSlot);
			}
			catch (Exception ex)
			{
				SendUnlock15(p);
				Log(string.Format("[{0}] RecvPetUnequip EX: {1}", DateTime.Now.ToString("HH:mm:ss"), ex.Message));
			}
		}

		public static bool ProcessPetUnequip(Player p, byte petSlot, byte eqSlot, byte bagSlot)
		{
			if (p == null || p.Inv == null) return false;
			if (IsPlayerBusy(p))
			{
				SendUnlock15(p);
				return false;
			}
			if (petSlot < 1 || petSlot > 4 || eqSlot < 1 || eqSlot > 6 || bagSlot < 1 || bagSlot > 50)
			{
				SendUnlock15(p);
				Log(string.Format("[{0}] PetUnequip FAIL invalid args char={1} petSlot={2} eqSlot={3} bagSlot={4}",
					DateTime.Now.ToString("HH:mm:ss"), p.CharID, petSlot, eqSlot, bagSlot));
				return false;
			}
			PetData pet = p.GetPet(petSlot);
			if (pet == null || pet.NpcID == 0 || pet.EquipIds == null || pet.EquipIds.Length < eqSlot)
			{
				SendUnlock15(p);
				Log(string.Format("[{0}] PetUnequip FAIL pet null char={1} petSlot={2}",
					DateTime.Now.ToString("HH:mm:ss"), p.CharID, petSlot));
				return false;
			}
			pet.EnsureArrays();
			ushort eqId = pet.EquipIds[eqSlot - 1];
			byte eqDmg = pet.EquipDamages[eqSlot - 1];
			byte eqForge = pet.EquipForges[eqSlot - 1];
			byte eqBombId = pet.EquipBombIds[eqSlot - 1];
			ushort eqSocketId = pet.EquipSockets[eqSlot - 1];
			ushort eqSewId = pet.EquipSewIds[eqSlot - 1];
			if (eqId == 0)
			{
				SendUnlock15(p);
				Log(string.Format("[{0}] PetUnequip FAIL eqId=0 char={1} petSlot={2} eqSlot={3}",
					DateTime.Now.ToString("HH:mm:ss"), p.CharID, petSlot, eqSlot));
				return false;
			}

			InvItem eqInv = CreateInvItem(eqId, eqDmg, eqForge, eqBombId, eqSocketId, eqSewId);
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
				SendUnlock15(p);
				Log(string.Format("[{0}] PetUnequip FAIL bag full char={1} petSlot={2} eqSlot={3} reqSlot={4}",
					DateTime.Now.ToString("HH:mm:ss"), p.CharID, petSlot, eqSlot, bagSlot));
				return false;
			}

			int placed = p.Inv.AddItem(eqInv, dstSlot, false);
			if (placed <= 0)
			{
				SendUnlock15(p);
				Log(string.Format("[{0}] PetUnequip FAIL AddItem placed=0 char={1} dstSlot={2} eqId={3}",
					DateTime.Now.ToString("HH:mm:ss"), p.CharID, dstSlot, eqId));
				return false;
			}

			pet.SetEquip(eqSlot, 0, 0, 0, 0, 0, 0);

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

		private static bool IsEnhanceableSaddle(ushort saddleId)
		{
			switch (saddleId)
			{
			case 25208: // 敏捷馬鞍
			case 25535: // 猛擊馬鞍
			case 25536: // 睿智馬鞍
			case 25539: // 防禦馬鞍
			case 25625: // 魔防馬鞍
			case 25641: // 體力馬鞍
				return true;
			default:
				return false;
			}
		}

		private static string GetSaddleDisplayName(ushort saddleId)
		{
			DataFiles.ItemPriceInfo info = DataFiles.ItemDatLoader.Get(saddleId);
			if (info != null && !string.IsNullOrEmpty(info.Name))
			{
				return info.Name;
			}
			switch (saddleId)
			{
			case 25208: return "敏捷馬鞍";
			case 25535: return "猛擊馬鞍";
			case 25536: return "睿智馬鞍";
			case 25539: return "防禦馬鞍";
			case 25625: return "魔防馬鞍";
			case 25641: return "體力馬鞍";
			default: return "馬鞍";
			}
		}

		private void RecvEnhancePetSaddle(Player p, RecievePacket r)
		{
			try
			{
				if (p == null || r == null || !HasBytes(r, 2))
				{
					SendUnlock15(p);
					return;
				}
				byte bagSlot = r.Unpack8();
				byte petSlot = r.Unpack8();
				ProcessEnhancePetSaddle(p, bagSlot, petSlot);
			}
			catch (Exception ex)
			{
				SendUnlock15(p);
				Log(string.Format("[{0}] RecvEnhancePetSaddle EX: {1}", DateTime.Now.ToString("HH:mm:ss"), ex.Message));
			}
		}

		private static string GetSaddleStatLabel(ushort saddleId)
		{
			switch (saddleId)
			{
				case 25535: return "ATK";
				case 25536: return "MATK";
				case 25208: return "SPD";
				case 25641: return "MaxHP";
				case 25539: return "DEF";
				case 25625: return "MDEF";
				default: return "";
			}
		}

		public static bool ProcessEnhancePetSaddle(Player p, byte bagSlot, byte petSlot)
		{
			const byte MaxSaddleForge = 200;
			if (p == null || p.Inv == null) return false;
			if (IsPlayerBusy(p))
			{
				SendUnlock15(p);
				return false;
			}
			if (bagSlot < 1 || bagSlot > 50 || petSlot < 1 || petSlot > 4)
			{
				SendUnlock15(p);
				return false;
			}
			bagSlot = ResolveAnchorSlot(p.Inv, bagSlot);
			if (bagSlot < 1 || bagSlot > 50)
			{
				SendUnlock15(p);
				return false;
			}
			InvItem pill = p.Inv[bagSlot];
			if (pill == null || pill.ItemID != 34477 || pill.Ammt == 0)
			{
				SendUnlock15(p);
				return false;
			}
			PetData pet = p.GetPet(petSlot);
			if (pet == null || pet.NpcID == 0)
			{
				SendUnlock15(p);
				return false;
			}
			pet.EnsureArrays();
			ushort saddleId = pet.EquipIds[5];
			if (!IsEnhanceableSaddle(saddleId))
			{
				if (saddleId == 0)
				{
					SendChatNotice(p, "[馬鞍強化] 該寵物尚未裝備馬鞍，無法強化！");
				}
				else
				{
					SendChatNotice(p, "[馬鞍強化] 此馬鞍無法進行強化！");
				}
				SendUnlock15(p);
				return false;
			}
			if (pet.EquipForges[5] >= MaxSaddleForge)
			{
				SendChatNotice(p, "[馬鞍強化] 此馬鞍已達強化上限 (+200)！");
				SendUnlock15(p);
				return false;
			}
			InvItem taken = p.Inv.RemoveItem(bagSlot, 1, true);
			if (taken == null || taken.ItemID == 0)
			{
				SendUnlock15(p);
				return false;
			}
			byte newForge = (byte)(pet.EquipForges[5] + 1);
			pet.EquipForges[5] = newForge;
			if (global::System.cGlobal.ItemDatManager != null)
			{
				pet.RecalcEquipBonuses(global::System.cGlobal.ItemDatManager);
			}
			p.SavePetsNow();
			p.SendPetEquipList(pet);
			bool isMounted = (p.MountedPetSlot == pet.Slot);
			if (isMounted)
			{
				p.RecalcMountedSaddleBonuses(true);
			}
			PersistPlayer(p);
			string saddleName = GetSaddleDisplayName(saddleId);
			string statLabel = GetSaddleStatLabel(saddleId);
			int bonusVal = Player.ComputeSaddleBonusValue(pet, saddleId, newForge);
			if (isMounted)
			{
				SendChatNotice(p, string.Format("[馬鞍強化] {0} 強化成功（+{1} / +{2}，騎乘加成 {3} +{4}）！", saddleName, newForge, MaxSaddleForge, statLabel, bonusVal));
			}
			else
			{
				SendChatNotice(p, string.Format("[馬鞍強化] {0} 強化成功（+{1} / +{2}，騎乘該寵物時主角 {3} +{4}）！", saddleName, newForge, MaxSaddleForge, statLabel, bonusVal));
			}
			SendUnlock15(p);
			Log(string.Format("[{0}] EnhancePetSaddle char={1} petSlot={2} saddle={3} forge={4} bagSlot={5}",
				DateTime.Now.ToString("HH:mm:ss"), p.CharID, petSlot, saddleId, newForge, bagSlot));
			return true;
		}

		private static InvItem CreateInvItem(ushort itemId, byte damage)
		{
			return CreateInvItem(itemId, damage, 0, 0, 0, 0);
		}

		private static InvItem CreateInvItem(ushort itemId, byte damage, byte forge, byte bombId, ushort socketId, ushort sewId)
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
			inv.Forge = forge;
			inv.BombID = bombId;
			inv.SocketID = socketId;
			inv.SewID = sewId;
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
			try
			{
				if (r == null || p == null) return;
				if (r.Inv == null || IsPlayerBusy(r) || !HasBytes(p, 1))
				{
					SendUnlock15(r);
					return;
				}
				byte slot = ResolveAnchorSlot(r.Inv, p.Unpack8());
				if (HasBytes(p, 1))
				{
					p.Unpack8();
				}
				if (slot < 1 || slot > 50 || !MallBoxHelper.TryOpenBox(r, slot, 0, false))
				{
					ushort iid = (r.Inv != null && slot >= 1 && slot <= 50 && r.Inv[slot] != null) ? r.Inv[slot].ItemID : (ushort)0;
					byte ammt = (r.Inv != null && slot >= 1 && slot <= 50 && r.Inv[slot] != null) ? r.Inv[slot].Ammt : (byte)0;
					Log(string.Format("[{0}] RecvOpenLuckyBag FAIL char={1} slot={2} item={3} ammt={4}",
						DateTime.Now.ToString("HH:mm:ss"), r.CharID, slot, iid, ammt));
					SendUnlock15(r);
				}
			}
			catch (Exception ex)
			{
				SendUnlock15(r);
				Log(string.Format("[{0}] RecvOpenLuckyBag EX: {1}", DateTime.Now.ToString("HH:mm:ss"), ex.Message));
			}
		}

		private void RecvTeleportScroll(Player r, RecievePacket p)
		{
			if (r == null || p == null) return;
			if (r.Inv == null || IsPlayerBusy(r) || !HasBytes(p, 2))
			{
				SendUnlock15(r);
				return;
			}
			byte slot = ResolveAnchorSlot(r.Inv, p.Unpack8());
			byte destId = p.Unpack8();
			if (slot < 1 || slot > 50 || !MallBoxHelper.TryUseTeleportScroll(r, slot, destId))
			{
				Log(string.Format("[{0}] RecvTeleportScroll FAIL char={1} slot={2} dest={3}",
					DateTime.Now.ToString("HH:mm:ss"), r.CharID, slot, destId));
				SendUnlock15(r);
			}
		}

		private void RecvUseExchangeTicket(Player r, RecievePacket p)
		{
			if (r == null || p == null) return;
			if (r.Inv == null || IsPlayerBusy(r) || !HasBytes(p, 1))
			{
				SendUnlock15(r);
				return;
			}
			byte slot = ResolveAnchorSlot(r.Inv, p.Unpack8());
			if (slot < 1 || slot > 50 || !MallBoxHelper.TryUseExchangeTicket(r, slot, 0))
			{
				ushort iid = (r.Inv != null && slot >= 1 && slot <= 50 && r.Inv[slot] != null) ? r.Inv[slot].ItemID : (ushort)0;
				Log(string.Format("[{0}] RecvUseExchangeTicket FAIL char={1} slot={2} item={3}",
					DateTime.Now.ToString("HH:mm:ss"), r.CharID, slot, iid));
				SendUnlock15(r);
			}
		}

		private void RecvRepairItemUi(Player r, RecievePacket p)
		{
			if (r == null || p == null) return;
			if (r.Inv == null || IsPlayerBusy(r) || !HasBytes(p, 4))
			{
				SendUnlock15(r);
				return;
			}
			ushort expectedItemId = p.Unpack16();
			byte targetSlot = ResolveAnchorSlot(r.Inv, p.Unpack8());
			byte toolSlot = ResolveAnchorSlot(r.Inv, p.Unpack8());
			if (!MallBoxHelper.TryRepairItemByUi(r, expectedItemId, targetSlot, toolSlot))
			{
				Log(string.Format("[{0}] RecvRepairItemUi FAIL char={1} item={2} targetSlot={3} toolSlot={4}",
					DateTime.Now.ToString("HH:mm:ss"), r.CharID, expectedItemId, targetSlot, toolSlot));
				SendUnlock15(r);
			}
		}

		private void RecvUnsocketGemUi(Player r, RecievePacket p)
		{
			if (r == null || p == null) return;
			if (r.Inv == null || IsPlayerBusy(r) || !HasBytes(p, 2))
			{
				SendUnlock15(r);
				return;
			}
			byte eqSlot = ResolveAnchorSlot(r.Inv, p.Unpack8());
			byte plierSlot = ResolveAnchorSlot(r.Inv, p.Unpack8());
			byte mode = HasBytes(p, 1) ? p.Unpack8() : (byte)0;
			if (eqSlot < 1 || eqSlot > 50 || plierSlot < 1 || plierSlot > 50 || eqSlot == plierSlot)
			{
				SendUnlock15(r);
				return;
			}
			InvItem eq = r.Inv[eqSlot];
			InvItem plier = r.Inv[plierSlot];
			if (plier == null || (plier.ItemID != 34152 && plier.ItemID != 34155) || plier.Ammt == 0 ||
				eq == null || eq.ItemID == 0 || eq.Ammt == 0 || (byte)eq.Wear_At < 1 || (byte)eq.Wear_At > 6 || eq.SocketID == 0)
			{
				SendUnlock15(r);
				SendChatNotice(r, "[拆卸] 請放入已鑲嵌寶石的裝備與拆卸鉗子／拆卸小鉗子！");
				return;
			}
			if (IsChaosStageCrystal(eq.SocketID))
			{
				SendUnlock15(r);
				SendChatNotice(r, "[拆卸] 混沌結晶／極限魔導石無法使用鉗子拆卸！");
				return;
			}
			if (plier.ItemID == 34155 || mode == 2)
			{
				ItemPriceInfo gemChk = ItemDatLoader.Loaded ? ItemDatLoader.Get(eq.SocketID) : null;
				if (gemChk != null && gemChk.Rank > 25 && plier.ItemID == 34155)
				{
					SendUnlock15(r);
					SendChatNotice(r, "[拆卸] 拆卸小鉗子僅能拆卸加 50 以內（Rank <= 25）之寶石，請使用拆卸鉗子！");
					return;
				}
			}
			List<KeyValuePair<ushort, int>> gemBatch = new List<KeyValuePair<ushort, int>>(1);
			gemBatch.Add(new KeyValuePair<ushort, int>(eq.SocketID, 1));
			if (!r.Inv.CanAddBatch(gemBatch))
			{
				SendUnlock15(r);
				SendChatNotice(r, "[拆卸] 背包空間不足，無法拆下寶石！");
				return;
			}
			ushort removedGem = eq.SocketID;
			ushort eqItemId = eq.ItemID;
			InvItem removedPlier = r.Inv.RemoveItem(plierSlot, 1, true);
			if (removedPlier == null || removedPlier.ItemID == 0)
			{
				SendUnlock15(r);
				return;
			}
			if (r.Inv.AddItem(removedGem, 1) <= 0)
			{
				r.Inv.AddItem(removedPlier, plierSlot, true);
				SendUnlock15(r);
				SendChatNotice(r, "[拆卸] 背包空間不足，無法拆下寶石！");
				return;
			}
			eq.SocketID = 0;
			// S->C AC 23, 143 (FUN_005e7748 + FUN_007c8600): updates damage in-place, clears client bag SocketID (+0x26=0), shows popup
			r.Send(Tools.FromFormat("bbbbbDb", 23, 143, (byte)1, (byte)1, eqSlot, (uint)eq.Damage, (byte)0));
			SendUnlock15(r);
			PersistPlayer(r);
			ItemPriceInfo gemInfo = ItemDatLoader.Loaded ? ItemDatLoader.Get(removedGem) : null;
			string gemName = (gemInfo != null && !string.IsNullOrEmpty(gemInfo.Name)) ? gemInfo.Name : removedGem.ToString();
			SendChatNotice(r, string.Format("[拆卸] 成功拆下 {0}！", gemName));
			Log(string.Format("[{0}] RecvUnsocketGemUi OK char={1} eq={2} gem={3} eqSlot={4} plier={5}",
				DateTime.Now.ToString("HH:mm:ss"), r.CharID, eqItemId, removedGem, eqSlot, removedPlier.ItemID));
		}

		private void RecvBattleDelayClock(Player r, RecievePacket p)
		{
			if (r == null || p == null) return;
			if (HasBytes(p, 1)) p.Unpack8();
			if (!BattleManager.TryUseBattleDelayClock(r))
			{
				SendChatNotice(r, "[道具] 僅能在戰鬥等待操作階段使用延時鐘！");
			}
			SendUnlock15(r);
		}

		private void RecvTransformRiceball(Player r, RecievePacket p)
		{
			if (r == null || p == null) return;
			if (r.Inv == null || IsPlayerBusy(r) || !HasBytes(p, 2))
			{
				SendUnlock15(r);
				return;
			}
			byte mode = p.Unpack8();
			byte slot = ResolveAnchorSlot(r.Inv, p.Unpack8());
			if (mode != 1 || slot < 1 || slot > 50)
			{
				SendUnlock15(r);
				return;
			}
			InvItem it = r.Inv[slot];
			if (it == null || it.ItemID == 0 || it.Ammt == 0 || !MallBoxHelper.TryUseFunctionalItem(r, slot, it.ItemID, 0))
			{
				SendUnlock15(r);
			}
		}

		private void RecvCompanionRebirthPill(Player r, RecievePacket p)
		{
			if (r == null || p == null) return;
			if (r.Inv == null || IsPlayerBusy(r) || !HasBytes(p, 3))
			{
				// S->C AC 23, 211, 10 (FUN_00601734): clears client 0x1f bag slot lock
				r.Send(Tools.FromFormat("bbb", 23, 211, (byte)10));
				SendUnlock15(r);
				return;
			}
			byte slot = ResolveAnchorSlot(r.Inv, p.Unpack8());
			byte qty = p.Unpack8();
			byte petSlot = p.Unpack8();
			if (HasBytes(p, 1)) p.Unpack8();
			InvItem it = (slot >= 1 && slot <= 50) ? r.Inv[slot] : null;
			bool handled = (it != null && it.ItemID > 0 && it.Ammt > 0 && qty > 0 &&
				MallBoxHelper.TryUseFunctionalItem(r, slot, it.ItemID, petSlot));
			r.Send(Tools.FromFormat("bbb", 23, 211, (byte)10));
			if (!handled)
			{
				SendUnlock15(r);
			}
		}

		private void RecvCapsuleFurniture(Player r, RecievePacket p)
		{
			if (r == null || p == null) return;
			if (r.Inv == null || IsPlayerBusy(r) || !HasBytes(p, 2))
			{
				SendUnlock15(r);
				return;
			}
			byte capsuleSlot = ResolveAnchorSlot(r.Inv, p.Unpack8());
			byte furnSlot = ResolveAnchorSlot(r.Inv, p.Unpack8());
			if (!MallBoxHelper.TryCapsuleFurniture(r, capsuleSlot, furnSlot))
			{
				SendUnlock15(r);
			}
		}

		private void RecvCapsuleVehicle(Player r, RecievePacket p)
		{
			if (r == null || p == null) return;
			if (r.Inv == null || IsPlayerBusy(r) || !HasBytes(p, 2))
			{
				SendUnlock15(r);
				return;
			}
			byte capsuleSlot = ResolveAnchorSlot(r.Inv, p.Unpack8());
			byte vehicleSlot = ResolveAnchorSlot(r.Inv, p.Unpack8());
			if (capsuleSlot < 1 || capsuleSlot > 50 || vehicleSlot < 1 || vehicleSlot > 50 ||
				!MallBoxHelper.TryCapsuleVehicle(r, capsuleSlot, vehicleSlot))
			{
				ushort capId = (r.Inv != null && capsuleSlot >= 1 && capsuleSlot <= 50 && r.Inv[capsuleSlot] != null) ? r.Inv[capsuleSlot].ItemID : (ushort)0;
				ushort vehId = (r.Inv != null && vehicleSlot >= 1 && vehicleSlot <= 50 && r.Inv[vehicleSlot] != null) ? r.Inv[vehicleSlot].ItemID : (ushort)0;
				Log(string.Format("[{0}] RecvCapsuleVehicle FAIL char={1} capSlot={2}({3}) vehSlot={4}({5})",
					DateTime.Now.ToString("HH:mm:ss"), r.CharID, capsuleSlot, capId, vehicleSlot, vehId));
				SendUnlock15(r);
			}
		}

		private void RecvUsePotentialPill(Player r, RecievePacket p)
		{
			if (r == null || p == null) return;
			if (r.Inv == null || IsPlayerBusy(r) || !HasBytes(p, 1))
			{
				SendUnlock15(r);
				return;
			}
			byte slot = ResolveAnchorSlot(r.Inv, p.Unpack8());
			byte target = HasBytes(p, 1) ? p.Unpack8() : (byte)0;
			if (slot < 1 || slot > 50 || !MallBoxHelper.TryUsePotentialPill(r, slot, target))
			{
				ushort iid = (r.Inv != null && slot >= 1 && slot <= 50 && r.Inv[slot] != null) ? r.Inv[slot].ItemID : (ushort)0;
				Log(string.Format("[{0}] RecvUsePotentialPill FAIL char={1} slot={2} target={3} item={4}",
					DateTime.Now.ToString("HH:mm:ss"), r.CharID, slot, target, iid));
				SendUnlock15(r);
			}
		}

		private void RecvChoiceCard(Player r, RecievePacket p)
		{
			if (r == null || p == null) return;
			if (r.Inv == null || IsPlayerBusy(r) || !HasBytes(p, 2))
			{
				SendUnlock15(r);
				return;
			}
			byte mode = p.Unpack8();
			byte slot = ResolveAnchorSlot(r.Inv, p.Unpack8());
			if (mode == 1)
			{
				ushort cardId = HasBytes(p, 2) ? p.Unpack16() : (ushort)0;
				if (HasBytes(p, 1)) p.Unpack8(); // cachedVersion
				if (!MallBoxHelper.HandleChoiceCardPacket(r, 1, slot, 0, 0, cardId))
				{
					SendUnlock15(r);
				}
				return;
			}
			if (mode == 2)
			{
				if (!HasBytes(p, 4))
				{
					SendUnlock15(r);
					return;
				}
				byte useQty = p.Unpack8();
				byte choiceIdx = p.Unpack8();
				ushort rewardId = p.Unpack16();
				if (!MallBoxHelper.HandleChoiceCardPacket(r, 2, slot, useQty, choiceIdx, rewardId))
				{
					SendUnlock15(r);
				}
				return;
			}
			SendUnlock15(r);
		}

		private static void SavePlayerTent(Player p)
		{
			if (p == null || p.CharID == 0 || p.Tent == null) return;
			if (global::System.cGlobal.gCharacterDataBase != null)
			{
				try
				{
					global::System.cGlobal.gCharacterDataBase.SaveTent(p.CharID, p.Tent);
				}
				catch
				{
				}
			}
			PersistPlayer(p);
		}

		private static string ResolveDisplayItemName(ushort itemId)
		{
			ItemPriceInfo info = ItemDatLoader.Loaded ? ItemDatLoader.Get(itemId) : null;
			if (info != null && !string.IsNullOrEmpty(info.Name))
			{
				return info.Name;
			}
			return itemId.ToString();
		}

		// C->S AC 23, 105 (0x69): Equip UI Confirm (mode=1 34167/34170, mode=2 34198, mode=3 34631)
		private void RecvEquipUiConfirm(Player r, RecievePacket p)
		{
			try
			{
				if (r == null || p == null) return;
				if (r.Inv == null || IsPlayerBusy(r) || !HasBytes(p, 1))
				{
					SendUnlock15(r);
					return;
				}
				byte mode = p.Unpack8();
				if (mode == 1)
				{
					if (!HasBytes(p, 3))
					{
						SendUnlock15(r);
						return;
					}
					byte s1 = ResolveAnchorSlot(r.Inv, p.Unpack8());
					byte s2 = ResolveAnchorSlot(r.Inv, p.Unpack8());
					byte s3 = ResolveAnchorSlot(r.Inv, p.Unpack8());
					if (s1 < 1 || s1 > 50 || s2 < 1 || s2 > 50 || s3 < 1 || s3 > 50 ||
						s1 == s2 || s1 == s3 || s2 == s3)
					{
						SendUnlock15(r);
						return;
					}
					TryHandleSpecialCompoundTriple(r, s1, s2, s3);
					SendUnlock15(r);
					return;
				}
				if (mode == 2)
				{
					if (!HasBytes(p, 2))
					{
						SendUnlock15(r);
						return;
					}
					byte slotA = ResolveAnchorSlot(r.Inv, p.Unpack8());
					byte slotB = ResolveAnchorSlot(r.Inv, p.Unpack8());
					if (slotA < 1 || slotA > 50 || slotB < 1 || slotB > 50 || slotA == slotB)
					{
						SendUnlock15(r);
						return;
					}
					InvItem itA = r.Inv[slotA];
					InvItem itB = r.Inv[slotB];
					bool aIsBox = (itA != null && itA.ItemID == 34198 && itA.Ammt > 0);
					bool bIsBox = (itB != null && itB.ItemID == 34198 && itB.Ammt > 0);
					if (!aIsBox && !bIsBox)
					{
						SendChatNotice(r, "[還原寶盒] 找不到還原寶盒，未消耗任何道具！");
						SendUnlock15(r);
						return;
					}
					byte boxSlot = aIsBox ? slotA : slotB;
					byte eqSlot = aIsBox ? slotB : slotA;
					InvItem eq = r.Inv[eqSlot];
					if (eq == null || eq.ItemID == 0 || eq.Ammt == 0 || (byte)eq.Wear_At < 1 || (byte)eq.Wear_At > 6)
					{
						SendChatNotice(r, "[還原寶盒] 請放入可穿戴的裝備！");
						SendUnlock15(r);
						return;
					}
					if (eq.Forge == 0 && eq.SocketID == 0 && eq.BombID == 0 && eq.SewID == 0 && eq.Damage == 0)
					{
						SendChatNotice(r, "[還原寶盒] 該裝備沒有強化、鑲嵌、縫合或損壞狀態，無需還原！");
						SendUnlock15(r);
						return;
					}
					InvItem removedBox = r.Inv.RemoveItem(boxSlot, 1, true);
					if (removedBox == null || removedBox.ItemID == 0)
					{
						SendUnlock15(r);
						return;
					}
					eq.Forge = 0;
					eq.SocketID = 0;
					eq.BombID = 0;
					eq.SewID = 0;
					eq.Damage = 0;
					r.Inv.SendSlotRefresh(eqSlot);
					PersistPlayer(r);
					SendChatNotice(r, string.Format("[還原寶盒] 已將 {0} 的強化／鑲嵌／縫合／損壞狀態完全還原！", ResolveDisplayItemName(eq.ItemID)));
					SendUnlock15(r);
					Log(string.Format("[{0}] RecvEquipUiConfirm mode=2 OK char={1} eq={2} eqSlot={3} boxSlot={4}",
						DateTime.Now.ToString("HH:mm:ss"), r.CharID, eq.ItemID, eqSlot, boxSlot));
					return;
				}
				if (mode == 3)
				{
					byte slotA = HasBytes(p, 1) ? ResolveAnchorSlot(r.Inv, p.Unpack8()) : (byte)0;
					byte slotB = HasBytes(p, 1) ? ResolveAnchorSlot(r.Inv, p.Unpack8()) : (byte)0;
					byte[] checkSlots = new byte[] { slotA, slotB };
					for (int i = 0; i < checkSlots.Length; i++)
					{
						byte cs = checkSlots[i];
						if (cs >= 1 && cs <= 50)
						{
							InvItem cand = r.Inv[cs];
							if (cand != null && cand.ItemID > 0 && cand.Ammt > 0 &&
								MallBoxHelper.IsKnownFunctionalItem(cand.ItemID) &&
								MallBoxHelper.TryUseFunctionalItem(r, cs, cand.ItemID, 0))
							{
								return;
							}
						}
					}
					SendChatNotice(r, "[道具] 目前尚未支援此特殊道具操作，未消耗任何道具。");
					SendUnlock15(r);
					return;
				}
				SendUnlock15(r);
			}
			catch (Exception ex)
			{
				SendUnlock15(r);
				Log(string.Format("[{0}] RecvEquipUiConfirm EX: {1}", DateTime.Now.ToString("HH:mm:ss"), ex.Message));
			}
		}

		// C->S AC 23, 109 (0x6D): 34169 竹蜻蜓 / 34332 神奇竹蜻蜓
		private void RecvBambooCopter(Player r, RecievePacket p)
		{
			try
			{
				if (r == null || p == null) return;
				if (r.Inv == null || IsPlayerBusy(r))
				{
					SendUnlock15(r);
					return;
				}
				byte copterSlot = 0;
				for (byte s = 1; s <= 50; s++)
				{
					InvItem cand = r.Inv[s];
					if (cand != null && (cand.ItemID == 34169 || cand.ItemID == 34332) && cand.Ammt > 0)
					{
						copterSlot = s;
						break;
					}
				}
				if (copterSlot == 0)
				{
					SendChatNotice(r, "[竹蜻蜓] 背包中找不到竹蜻蜓，無法傳送！");
					SendUnlock15(r);
					return;
				}
				int ptr = p.GetPtr();
				int rem = (p.Buffer != null && ptr >= 0 && ptr <= p.Count) ? (p.Count - ptr) : 0;
				string targetText = "";
				if (rem > 0 && ptr + rem <= p.Buffer.Length)
				{
					int strOffset = ptr;
					int strLen = rem;
					if (rem >= 2 && p.Buffer[ptr] == (byte)(rem - 1))
					{
						strOffset = ptr + 1;
						strLen = rem - 1;
					}
					try
					{
						targetText = global::System.Text.Encoding.GetEncoding(950).GetString(p.Buffer, strOffset, strLen);
					}
					catch
					{
						targetText = global::System.Text.Encoding.ASCII.GetString(p.Buffer, strOffset, strLen);
					}
					targetText = (targetText != null) ? targetText.Trim('\0', ' ', '\r', '\n', '\t') : "";
				}
				byte destNum;
				if (!string.IsNullOrEmpty(targetText) && byte.TryParse(targetText, out destNum) && destNum >= 1 && destNum <= 19)
				{
					if (!MallBoxHelper.TryUseTeleportScroll(r, copterSlot, destNum))
					{
						SendUnlock15(r);
					}
					return;
				}
				Player targetPlayer = null;
				if (!string.IsNullOrEmpty(targetText) && global::System.cGlobal.gCharacterDataBase != null)
				{
					List<Player> online = global::System.cGlobal.gCharacterDataBase.GetAllOnlinePlayers();
					if (online != null)
					{
						for (int i = 0; i < online.Count; i++)
						{
							Player cand = online[i];
							if (cand == null || cand.CharID == r.CharID || string.IsNullOrEmpty(cand.CharName)) continue;
							if (string.Equals(cand.CharName.Trim(), targetText, StringComparison.OrdinalIgnoreCase))
							{
								targetPlayer = cand;
								break;
							}
						}
					}
				}
				if (targetPlayer == null)
				{
					SendChatNotice(r, string.Format("[竹蜻蜓] 找不到線上玩家「{0}」，未消耗道具。",
						string.IsNullOrEmpty(targetText) ? "(未指定)" : targetText));
					SendUnlock15(r);
					return;
				}
				GameMap targetMap = targetPlayer.CurMap as GameMap;
				if (targetMap == null || (targetPlayer.CurMap is Tent) || targetMap.MapID == 0 || IsPlayerBusy(targetPlayer))
				{
					SendChatNotice(r, string.Format("[竹蜻蜓] 玩家「{0}」目前所在位置或狀態無法傳送，未消耗道具。", targetPlayer.CharName));
					SendUnlock15(r);
					return;
				}
				InvItem taken = r.Inv.RemoveItem(copterSlot, 1, true);
				if (taken == null || taken.ItemID == 0)
				{
					SendUnlock15(r);
					return;
				}
				if (r.CurMap != null)
				{
					_lastTeleport[r.CharID] = DateTime.Now;
					Game.Maps.WarpData wd = new Game.Maps.WarpData();
					wd.DstMap = (ushort)targetMap.MapID;
					wd.DstX_Axis = targetPlayer.CurX;
					wd.DstY_Axis = targetPlayer.CurY;
					try { r.CurMap.Teleport(TeleportType.CmD, r, 0, wd); } catch { }
				}
				PersistPlayer(r);
				SendChatNotice(r, string.Format("[竹蜻蜓] 已飛往玩家「{0}」身邊（地圖 {1}）！", targetPlayer.CharName, targetMap.MapID));
				SendUnlock15(r);
			}
			catch (Exception ex)
			{
				SendUnlock15(r);
				Log(string.Format("[{0}] RecvBambooCopter EX: {1}", DateTime.Now.ToString("HH:mm:ss"), ex.Message));
			}
		}

		// C->S AC 23, 94 (0x5E): 34022 帳篷調色盤 / 34160 造型黏土 / 34455 海賊忠犬屋
		private void RecvTentCustomizeStart(Player r, RecievePacket p)
		{
			try
			{
				if (r == null || p == null) return;
				if (r.Inv == null || IsPlayerBusy(r) || !HasBytes(p, 1))
				{
					SendUnlock15(r);
					return;
				}
				byte bagSlot = ResolveAnchorSlot(r.Inv, p.Unpack8());
				byte mode = HasBytes(p, 1) ? p.Unpack8() : (byte)0;
				if (bagSlot < 1 || bagSlot > 50)
				{
					SendUnlock15(r);
					return;
				}
				InvItem it = r.Inv[bagSlot];
				if (it == null || it.ItemID == 0 || it.Ammt == 0)
				{
					SendUnlock15(r);
					return;
				}
				ushort iid = it.ItemID;
				bool validMode = (mode == 0) ||
					(mode == 1 && iid == 34022) ||
					(mode == 2 && iid == 34160) ||
					(mode == 3 && iid == 34455);
				if (!validMode || (iid != 34022 && iid != 34160 && iid != 34455))
				{
					SendUnlock15(r);
					return;
				}
				if (iid == 34022 || iid == 34160)
				{
					if (!MallBoxHelper.TryUseFunctionalItem(r, bagSlot, iid, 0))
					{
						SendUnlock15(r);
					}
					else
					{
						SavePlayerTent(r);
					}
					return;
				}
				// 34455 海賊忠犬屋
				if (r.Tent == null)
				{
					SendChatNotice(r, "[小屋] 帳篷尚未就緒，無法套用海賊忠犬屋外觀！");
					SendUnlock15(r);
					return;
				}
				if (r.Inv.RemoveItem(bagSlot, 1, true) == null)
				{
					SendUnlock15(r);
					return;
				}
				r.Tent.TentType = 34455;
				SavePlayerTent(r);
				SendChatNotice(r, "[小屋] 已套用 海賊忠犬屋 帳篷外觀，下次開啟帳篷時生效！");
				SendUnlock15(r);
			}
			catch (Exception ex)
			{
				SendUnlock15(r);
				Log(string.Format("[{0}] RecvTentCustomizeStart EX: {1}", DateTime.Now.ToString("HH:mm:ss"), ex.Message));
			}
		}

		// C->S AC 23, 92 / 93 (0x5C / 0x5D): Tent palette / clay / skin apply
		private void RecvTentCustomizeApply(Player r, RecievePacket p, byte sub)
		{
			try
			{
				if (r == null || p == null) return;
				if (r.Inv == null || IsPlayerBusy(r) || !HasBytes(p, 1))
				{
					SendUnlock15(r);
					return;
				}
				byte rawSlot = p.Unpack8();
				byte param = HasBytes(p, 1) ? p.Unpack8() : (byte)0;
				ushort pktItemId = HasBytes(p, 2) ? p.Unpack16() : (ushort)0;
				if (r.Tent == null)
				{
					SendChatNotice(r, "[小屋] 帳篷尚未就緒，無法變更帳篷外觀或配色！");
					SendUnlock15(r);
					return;
				}
				byte useSlot = 0;
				ushort useItemId = 0;
				byte anchor = ResolveAnchorSlot(r.Inv, rawSlot);
				if (anchor >= 1 && anchor <= 50)
				{
					InvItem cand = r.Inv[anchor];
					if (cand != null && cand.Ammt > 0 &&
						(cand.ItemID == 34022 || cand.ItemID == 34160 || cand.ItemID == 34455))
					{
						useSlot = anchor;
						useItemId = cand.ItemID;
					}
				}
				if (useSlot == 0 && (pktItemId == 34022 || pktItemId == 34160 || pktItemId == 34455))
				{
					for (byte s = 1; s <= 50; s++)
					{
						InvItem cand = r.Inv[s];
						if (cand != null && cand.ItemID == pktItemId && cand.Ammt > 0)
						{
							useSlot = s;
							useItemId = cand.ItemID;
							break;
						}
					}
				}
				if (useSlot == 0 || useItemId == 0)
				{
					SendChatNotice(r, "[小屋] 背包中找不到對應的帳篷改造道具，未進行變更。");
					SendUnlock15(r);
					return;
				}
				if (r.Inv.RemoveItem(useSlot, 1, true) == null)
				{
					SendUnlock15(r);
					return;
				}
				if (useItemId == 34022)
				{
					ushort color = (param >= 1 && param <= 6) ? (ushort)param : (ushort)((r.Tent.FloorColor % 6) + 1);
					r.Tent.SetFloorColor(color);
					r.Tent.SetWallColor(color);
					SavePlayerTent(r);
					SendChatNotice(r, string.Format("[小屋] 使用 帳篷調色盤，帳篷配色已變更為樣式 #{0}！", color));
				}
				else if (useItemId == 34160)
				{
					ushort[] tentTypes = new ushort[] { 36002, 36003, 36004, 36005, 36006 };
					ushort nextType = (param >= 1 && param <= tentTypes.Length)
						? tentTypes[param - 1]
						: (ushort)((r.Tent.TentType == 36002) ? 36003 : 36002);
					r.Tent.TentType = nextType;
					SavePlayerTent(r);
					SendChatNotice(r, string.Format("[小屋] 使用 造型黏土，帳篷外觀已變更為 #{0}，下次開啟帳篷時生效！", nextType));
				}
				else
				{
					r.Tent.TentType = 34455;
					SavePlayerTent(r);
					SendChatNotice(r, "[小屋] 已套用 海賊忠犬屋 帳篷外觀，下次開啟帳篷時生效！");
				}
				SendUnlock15(r);
			}
			catch (Exception ex)
			{
				SendUnlock15(r);
				Log(string.Format("[{0}] RecvTentCustomizeApply sub={1} EX: {2}", DateTime.Now.ToString("HH:mm:ss"), sub, ex.Message));
			}
		}

		// C->S AC 23, 71 (0x47): Tent rest furniture interaction (bed/bathtub/sofa/chair/hot spring/sleeping bag): furnSlot(2 LE), [seatIdx(1)]
		private void RecvTentFurnitureRest(Player r, RecievePacket p)
		{
			try
			{
				if (r == null || p == null) return;
				if (IsPlayerBusy(r))
				{
					SendUnlock15(r);
					return;
				}
				Tent tent = r.CurMap as Tent;
				if (tent == null || !HasBytes(p, 2))
				{
					SendUnlock15(r);
					return;
				}
				ushort furnSlot = p.Unpack16();
				if (HasBytes(p, 1))
				{
					p.Unpack8(); // optional seatIdx
				}
				if (furnSlot == 0 || furnSlot > 130)
				{
					SendUnlock15(r);
					return;
				}
				TentItem furn = tent.GetFurnitureByIndex((byte)furnSlot);
				if (furn == null || furn.ItemID == 0)
				{
					SendUnlock15(r);
					return;
				}
				AC62.HandleFurnitureInteraction(r, tent, furnSlot);
			}
			catch (Exception ex)
			{
				SendUnlock15(r);
				Log(string.Format("[{0}] RecvTentFurnitureRest EX: {1}", DateTime.Now.ToString("HH:mm:ss"), ex.Message));
			}
		}

		// C->S AC 23, 99 (0x63): Tent piano sit: furnSlot(2 LE) — safe consume without lock
		private void RecvTentPianoSit(Player r, RecievePacket p)
		{
			try
			{
				if (r == null || p == null) return;
				if (HasBytes(p, 2))
				{
					p.Unpack16();
				}
				SendUnlock15(r);
				r.Send(Tools.FromFormat("bb", 20, 8));
			}
			catch (Exception ex)
			{
				SendUnlock15(r);
				Log(string.Format("[{0}] RecvTentPianoSit EX: {1}", DateTime.Now.ToString("HH:mm:ss"), ex.Message));
			}
		}

		// C->S AC 23, 76 (0x4C): 34058 遙控器 / 34128 電子遙控器 (SpecialStatus == 105)
		private void RecvRemoteItemUse(Player r, RecievePacket p)
		{
			try
			{
				if (r == null || p == null) return;
				if (r.Inv == null || IsPlayerBusy(r) || !HasBytes(p, 1))
				{
					SendUnlock15(r);
					return;
				}
				byte bagSlot = ResolveAnchorSlot(r.Inv, p.Unpack8());
				if (bagSlot < 1 || bagSlot > 50)
				{
					SendUnlock15(r);
					return;
				}
				InvItem it = r.Inv[bagSlot];
				if (it == null || it.ItemID == 0 || it.Ammt == 0)
				{
					SendUnlock15(r);
					return;
				}
				bool isRemote = (it.ItemID == 34058 || it.ItemID == 34128) ||
					(Item.SpecialStatusResolver != null && Item.SpecialStatusResolver(it.ItemID) == 105);
				if (!isRemote)
				{
					SendUnlock15(r);
					return;
				}
				if (RemoteControlManager.IsRemoteActive(r.CharID))
				{
					int remMins = (int)Math.Ceiling(Math.Max(0, r.RemoteRemainingSec) / 60.0);
					SendChatNotice(r, string.Format("[遙控器] 自動遙控器運作中，剩餘約 {0} 分鐘（{1} 秒）。", remMins, r.RemoteRemainingSec));
				}
				else
				{
					byte[] savedCfg = RemoteControlManager.GetSavedConfig(r.CharID);
					RemoteControlManager.StartRemote(r, savedCfg ?? new byte[0]);
				}
				SendUnlock15(r);
			}
			catch (Exception ex)
			{
				SendUnlock15(r);
				Log(string.Format("[{0}] RecvRemoteItemUse EX: {1}", DateTime.Now.ToString("HH:mm:ss"), ex.Message));
			}
		}

		// C->S AC 23, 82 (0x52): FUN_007cbef8 alternate/hotkey item use
		private void RecvAltUseItem(Player r, RecievePacket p)
		{
			bool unlockHandled = false;
			try
			{
				if (r == null || p == null) return;
				if (r.Inv == null || IsPlayerBusy(r) || !HasBytes(p, 3))
				{
					SendUnlock15(r);
					unlockHandled = true;
					return;
				}
				byte bagSlot = ResolveAnchorSlot(r.Inv, p.Unpack8());
				byte qty = p.Unpack8();
				byte target = p.Unpack8();
				if (HasBytes(p, 1))
				{
					p.Unpack8();
				}
				if (qty == 0) qty = 1;
				if (bagSlot < 1 || bagSlot > 50 || r.Inv[bagSlot] == null || r.Inv[bagSlot].ItemID == 0 || r.Inv[bagSlot].Ammt == 0)
				{
					SendUnlock15(r);
					unlockHandled = true;
					return;
				}
				if (MallBoxHelper.TryOpenBoxWithTarget(r, bagSlot, target, 0))
				{
					unlockHandled = true;
					return;
				}
				// onItemUsed guarantees single AC 23,15 unlock in its own finally block
				unlockHandled = true;
				r.Inv.onItemUsed(bagSlot, target, qty);
			}
			catch (Exception ex)
			{
				if (!unlockHandled)
				{
					SendUnlock15(r);
				}
				Log(string.Format("[{0}] RecvAltUseItem EX: {1}", DateTime.Now.ToString("HH:mm:ss"), ex.Message));
			}
		}

		// C->S AC 23, 83 (0x53): [23, 83, bagSlot, modeOrQty, targetSlot, minusStat]
		// C->S AC 23, 85 (0x55): [23, 85, bagSlot, modeOrQty, targetSlot, minusStat, plusStat]
		private void RecvStatResetScroll(Player r, RecievePacket p, bool hasPlusStat)
		{
			try
			{
				if (r == null || p == null) return;
				int needed = hasPlusStat ? 5 : 4;
				if (r.Inv == null || IsPlayerBusy(r) || !HasBytes(p, needed))
				{
					SendUnlock15(r);
					return;
				}
				byte bagSlot = ResolveAnchorSlot(r.Inv, p.Unpack8());
				byte modeOrQty = p.Unpack8();
				byte targetSlot = p.Unpack8();
				byte minusStat = p.Unpack8();
				byte plusStat = hasPlusStat ? p.Unpack8() : (byte)0;
				Log(string.Format("[{0}] RecvStatResetScroll sub={1} char={2} slot={3} mode={4} target={5} minus={6} plus={7}",
					DateTime.Now.ToString("HH:mm:ss"), hasPlusStat ? 85 : 83, r.CharID, bagSlot, modeOrQty, targetSlot, minusStat, plusStat));
				if (!MallBoxHelper.TryUseStatResetScroll(r, bagSlot, targetSlot, minusStat, plusStat))
				{
					SendUnlock15(r);
				}
			}
			catch (Exception ex)
			{
				SendUnlock15(r);
				Log(string.Format("[{0}] RecvStatResetScroll sub={1} EX: {2}",
					DateTime.Now.ToString("HH:mm:ss"), hasPlusStat ? 85 : 83, ex.Message));
			}
		}

		// C->S AC 23, 112 (0x70): 34194/34200 包裝盒 / 34515/34516 包裝箱
		private void RecvGiftPackBox(Player r, RecievePacket p)
		{
			try
			{
				if (r == null || p == null) return;
				if (r.Inv == null || IsPlayerBusy(r) || !HasBytes(p, 1))
				{
					SendUnlock15(r);
					return;
				}
				byte mode = p.Unpack8();
				byte slotA = HasBytes(p, 1) ? ResolveAnchorSlot(r.Inv, p.Unpack8()) : (byte)0;
				byte slotB = HasBytes(p, 1) ? ResolveAnchorSlot(r.Inv, p.Unpack8()) : (byte)0;
				if (mode == 2)
				{
					SendUnlock15(r);
					return;
				}
				if (mode == 1)
				{
					bool hasPackBox = false;
					byte[] checkSlots = new byte[] { slotA, slotB };
					for (int i = 0; i < checkSlots.Length; i++)
					{
						byte cs = checkSlots[i];
						if (cs >= 1 && cs <= 50)
						{
							InvItem cand = r.Inv[cs];
							if (cand != null && cand.Ammt > 0 &&
								(cand.ItemID == 34194 || cand.ItemID == 34200 || cand.ItemID == 34515 || cand.ItemID == 34516))
							{
								hasPackBox = true;
								break;
							}
						}
					}
					if (hasPackBox)
					{
						SendChatNotice(r, "[包裝盒] 目前單機版本不支援道具打包交易，未消耗包裝盒");
					}
					SendUnlock15(r);
					return;
				}
				SendUnlock15(r);
			}
			catch (Exception ex)
			{
				SendUnlock15(r);
				Log(string.Format("[{0}] RecvGiftPackBox EX: {1}", DateTime.Now.ToString("HH:mm:ss"), ex.Message));
			}
		}

		// C->S AC 23, 91 (0x5B): 34017 狗骨頭 (0B payload)
		private void RecvDogBone(Player r, RecievePacket p)
		{
			try
			{
				if (r == null || p == null) return;
				if (r.Inv == null || IsPlayerBusy(r))
				{
					SendUnlock15(r);
					return;
				}
				byte boneSlot = 0;
				for (byte s = 1; s <= 50; s++)
				{
					InvItem cand = r.Inv[s];
					if (cand != null && cand.ItemID == 34017 && cand.Ammt > 0)
					{
						boneSlot = s;
						break;
					}
				}
				if (boneSlot == 0)
				{
					SendChatNotice(r, "[狗骨頭] 背包中找不到狗骨頭！");
					SendUnlock15(r);
					return;
				}
				PetData pet = r.GetActivePet();
				if (pet == null || pet.NpcID == 0)
				{
					SendChatNotice(r, "[狗骨頭] 目前沒有出戰中的寵物，未消耗狗骨頭！");
					SendUnlock15(r);
					return;
				}
				if (r.Inv.RemoveItem(boneSlot, 1, true) == null)
				{
					SendUnlock15(r);
					return;
				}
				if (pet.CurHP < pet.FullHP)
				{
					pet.CurHP = pet.FullHP;
				}
				pet.AdjustAmity(2);
				r.SavePetsNow();
				r.SendPetAllStats(pet);
				PersistPlayer(r);
				string petName = !string.IsNullOrEmpty(pet.Name) ? pet.Name : ("#" + pet.NpcID);
				SendChatNotice(r, string.Format("[狗骨頭] 餵食出戰寵物 {0}，體力已回復且友好度 +2（目前 {1}）！", petName, pet.Amity));
				SendUnlock15(r);
			}
			catch (Exception ex)
			{
				SendUnlock15(r);
				Log(string.Format("[{0}] RecvDogBone EX: {1}", DateTime.Now.ToString("HH:mm:ss"), ex.Message));
			}
		}

		// C->S AC 23, 134 (0x86): 34399 燃料儲存罐 (mode(1), slot(1))
		private void RecvFuelTank(Player r, RecievePacket p)
		{
			try
			{
				if (r == null || p == null) return;
				if (r.Inv == null || IsPlayerBusy(r))
				{
					SendUnlock15(r);
					return;
				}
				byte mode = HasBytes(p, 1) ? p.Unpack8() : (byte)0;
				byte rawSlot = HasBytes(p, 1) ? ResolveAnchorSlot(r.Inv, p.Unpack8()) : (byte)0;
				bool hasTank = false;
				if (rawSlot >= 1 && rawSlot <= 50 && r.Inv[rawSlot] != null && r.Inv[rawSlot].ItemID == 34399 && r.Inv[rawSlot].Ammt > 0)
				{
					hasTank = true;
				}
				if (!hasTank)
				{
					for (byte s = 1; s <= 50; s++)
					{
						InvItem cand = r.Inv[s];
						if (cand != null && cand.ItemID == 34399 && cand.Ammt > 0)
						{
							hasTank = true;
							break;
						}
					}
				}
				if (hasTank)
				{
					SendChatNotice(r, "[燃料儲存罐] 目前暫無可裝載／抽取燃料的載具，未消耗燃料儲存罐。");
				}
				else
				{
					SendChatNotice(r, "[燃料儲存罐] 背包中找不到燃料儲存罐。");
				}
				Log(string.Format("[{0}] RecvFuelTank char={1} mode={2} slot={3} hasTank={4}",
					DateTime.Now.ToString("HH:mm:ss"), r.CharID, mode, rawSlot, hasTank));
				SendUnlock15(r);
			}
			catch (Exception ex)
			{
				SendUnlock15(r);
				Log(string.Format("[{0}] RecvFuelTank EX: {1}", DateTime.Now.ToString("HH:mm:ss"), ex.Message));
			}
		}

		// C->S AC 23, 181 (0xB5): FUN_00751ab4 misc bag open
		private void RecvMiscBagOpen(Player r, RecievePacket p)
		{
			try
			{
				if (r == null || p == null) return;
				if (r.Inv == null || IsPlayerBusy(r))
				{
					SendUnlock15(r);
					return;
				}
				if (HasBytes(p, 1))
				{
					byte slot = ResolveAnchorSlot(r.Inv, p.Unpack8());
					if (slot >= 1 && slot <= 50 && r.Inv[slot] != null && r.Inv[slot].ItemID > 0 && r.Inv[slot].Ammt > 0)
					{
						if (MallBoxHelper.TryOpenBox(r, slot, 0, false))
						{
							return;
						}
					}
				}
				SendUnlock15(r);
			}
			catch (Exception ex)
			{
				SendUnlock15(r);
				Log(string.Format("[{0}] RecvMiscBagOpen EX: {1}", DateTime.Now.ToString("HH:mm:ss"), ex.Message));
			}
		}

		// C->S AC 23, 127 (0x7f): FUN_00579fb4 -> 0x006c21a0: [23, 127, eqSlot, crystalSlot]
		// Plan B dual-layer Chaos Crystal / Limit Magic Stone: stores stage 1..16 (61063..61078, +6..+96)
		// and 17..32 (61084..61099, +102..+192) in BombID, coexisting independently with SocketID.
		private static void RecvChaosCrystal(Player p, RecievePacket r)
		{
			try
			{
				if (p == null || p.Inv == null || r == null || IsPlayerBusy(p) || !HasBytes(r, 2))
				{
					SendUnlock15(p);
					return;
				}
				byte eqSlot = ResolveAnchorSlot(p.Inv, r.Unpack8());
				byte crySlot = ResolveAnchorSlot(p.Inv, r.Unpack8());
				TryApplyChaosCrystal(p, eqSlot, crySlot, false);
			}
			catch (Exception ex)
			{
				SendUnlock15(p);
				Log(string.Format("[{0}] RecvChaosCrystal EX: {1}", DateTime.Now.ToString("HH:mm:ss"), ex.Message));
			}
		}

		private static bool TryApplyChaosCrystal(Player p, byte eqSlot, byte crySlot, bool fromCompound)
		{
			if (p == null || p.Inv == null || eqSlot == crySlot || eqSlot < 1 || eqSlot > 50 || crySlot < 1 || crySlot > 50)
			{
				if (fromCompound) SendCompoundReject(p, true); else SendUnlock15(p);
				return true;
			}
			InvItem eq = p.Inv[eqSlot];
			InvItem cry = p.Inv[crySlot];
			if (eq == null || cry == null || eq.ItemID == 0 || cry.ItemID == 0 || eq.Ammt == 0 || cry.Ammt == 0 ||
				(byte)eq.Wear_At < 1 || (byte)eq.Wear_At > 6 || !IsChaosCrystalEnhancer(cry.ItemID))
			{
				if (fromCompound) SendCompoundReject(p, true); else SendUnlock15(p);
				Log(string.Format("[{0}] ChaosCrystal REJECT char={1} eqSlot={2} eqId={3} wear={4} crySlot={5} cryId={6}",
					DateTime.Now.ToString("HH:mm:ss"), p.CharID, eqSlot,
					eq != null ? eq.ItemID : (ushort)0, eq != null ? (byte)eq.Wear_At : (byte)0,
					crySlot, cry != null ? cry.ItemID : (ushort)0));
				SendChatNotice(p, "[混沌結晶] 請放入可穿戴裝備與混沌結晶／極限魔導石！");
				return true;
			}
			bool isLimit = IsLimitMagicStoneEnhancer(cry.ItemID);
			if (!isLimit)
			{
				if (eq.BombID >= 16)
				{
					if (fromCompound) SendCompoundReject(p, true); else SendUnlock15(p);
					SendChatNotice(p, "[混沌結晶] 該裝備混沌結晶已達上限（16/16，+96 屬性），請改用極限魔導石繼續強化！");
					return true;
				}
			}
			else
			{
				if (eq.BombID < 16)
				{
					if (fromCompound) SendCompoundReject(p, true); else SendUnlock15(p);
					SendChatNotice(p, "[極限魔導石] 須先將混沌結晶強化至 16/16（+96 屬性）後方可使用極限魔導石！");
					return true;
				}
				if (eq.BombID >= 32)
				{
					if (fromCompound) SendCompoundReject(p, true); else SendUnlock15(p);
					SendChatNotice(p, "[極限魔導石] 該裝備極限魔導石已達最高階（32/32，+192 屬性）！");
					return true;
				}
			}
			byte beforeStage = eq.BombID;
			ushort eqItemId = eq.ItemID;
			ushort cryItemId = cry.ItemID;
			string eqName = !string.IsNullOrEmpty(eq.Name) ? eq.Name : eqItemId.ToString();
			string cryName = GetChaosEnhancerName(cryItemId, cry.Name);
			int ratePct = GetChaosSuccessRatePct(beforeStage, cryItemId);

			InvItem removedCry = p.Inv.RemoveItem(crySlot, 1, true);
			if (removedCry == null || removedCry.ItemID == 0)
			{
				if (fromCompound) SendCompoundReject(p, true); else SendUnlock15(p);
				return true;
			}
			int roll;
			lock (_rngLock)
			{
				roll = _rng.Next(0, 100);
			}
			bool ok = (roll < ratePct);
			byte afterStage = beforeStage;
			if (ok)
			{
				afterStage = (byte)(beforeStage + 1);
			}
			else if (cryItemId == 61062 && beforeStage > 0)
			{
				// 61062 混沌結晶: fail downgrades 1 stage (倒扣, floor 0); 61079 影混沌結晶 keeps stage
				afterStage = (byte)(beforeStage - 1);
			}
			else if (cryItemId == 61081 && beforeStage > 16)
			{
				// 61081 極限魔導石: fail downgrades 1 stage (倒扣, floor 16 = +96); 61082 影極限魔導石 keeps stage
				afterStage = (byte)(beforeStage - 1);
			}
			eq.BombID = afterStage;
			byte newEqSlot = p.Inv.SendSlotRefresh(eqSlot);
			if (fromCompound)
			{
				p.Send(Tools.FromFormat("bbWbb", 23, 13, eqItemId, (byte)1, newEqSlot));
			}
			else
			{
				SendUnlock15(p);
			}
			PersistPlayer(p);
			string tag = isLimit ? "[極限魔導石]" : "[混沌結晶]";
			int maxStage = isLimit ? 32 : 16;
			string tierLabel = isLimit ? "極限階級" : "混沌階級";
			string stageLabel = GetChaosStageName(afterStage);
			if (ok)
			{
				SendChatNotice(p, string.Format("{0} 成功！{1} {2}提升至 {3}/{4}（{5}，總屬性 +{6}）", tag, eqName, tierLabel, afterStage, maxStage, stageLabel, afterStage * 6));
			}
			else if ((cryItemId == 61062 || cryItemId == 61081) && afterStage < beforeStage)
			{
				SendChatNotice(p, string.Format("{0} {1} 失敗倒扣！{2} 降至 {3}/{4}（{5}，總屬性 +{6}）", tag, cryName, eqName, afterStage, maxStage, stageLabel, afterStage * 6));
			}
			else
			{
				SendChatNotice(p, string.Format("{0} {1} 失敗（未降階）！{2} 維持 {3}/{4}（{5}，總屬性 +{6}）", tag, cryName, eqName, afterStage, maxStage, stageLabel, afterStage * 6));
			}
			Log(string.Format("[{0}] ChaosCrystal {1} char={2} eq={3} cry={4} stage={5}->{6} rate={7}%",
				DateTime.Now.ToString("HH:mm:ss"), ok ? "OK" : "FAIL", p.CharID, eqItemId, cryItemId, beforeStage, afterStage, ratePct));
			return true;
		}

		// C->S AC 23, 111 (0x6F, packer 0x006c1075, caller 0x00845886): [23, 111, paramByte]
		// Safe solo/scene guard: consumes paramByte, logs diagnostics, sends friendly notice + AC 23, 15 unlock.
		private void RecvSub111(Player r, RecievePacket p)
		{
			try
			{
				if (r == null || p == null) return;
				byte paramByte = HasBytes(p, 1) ? p.Unpack8() : (byte)0;
				uint mapId = (r.CurMap != null) ? r.CurMap.MapID : 0u;
				Log(string.Format("[{0}] RecvSub111 char={1} param={2} map={3} veh={4}",
					DateTime.Now.ToString("HH:mm:ss"), r.CharID, paramByte, mapId, r.ActiveVehicleId));

				if (IsPlayerBusy(r))
				{
					SendChatNotice(r, "[系統] 戰鬥或交易中，已取消操作。");
				}
				else if (r.ActiveVehicleId != 0)
				{
					SendChatNotice(r, "[系統] 搭乘交通工具中，已取消操作。");
				}
				else
				{
					SendChatNotice(r, "[系統] 所在場景或單機模式暫不支援該功能，已取消操作。");
				}
				SendUnlock15(r);
			}
			catch (Exception ex)
			{
				SendUnlock15(r);
				Log(string.Format("[{0}] RecvSub111 EX: {1}", DateTime.Now.ToString("HH:mm:ss"), ex.Message));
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
