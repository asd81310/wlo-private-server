using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Game;
using Game.Maps;
using Network;
using Network.ActionCodes;
using Server;

namespace Wonderland_Private_Server.ActionCodes
{
	public class AC20 : AC
	{
		private static class ShopCatalogID
		{
			public const uint Weapons = 129924u;

			public const uint Armor = 129923u;

			public const uint Props = 129925u;
		}

		internal static ConcurrentDictionary<uint, int> _lastClick = new ConcurrentDictionary<uint, int>();

		internal static ConcurrentDictionary<uint, byte> _lastShopKind = new ConcurrentDictionary<uint, byte>();

		internal static ConcurrentDictionary<uint, ushort> _lastShopGroupId = new ConcurrentDictionary<uint, ushort>();

		internal static ConcurrentDictionary<uint, DateTime> _lastBuyWindow = new ConcurrentDictionary<uint, DateTime>();

		internal static ConcurrentDictionary<uint, DateTime> _lastSellWindow = new ConcurrentDictionary<uint, DateTime>();

		internal static ConcurrentDictionary<string, DateTime> _lastNpcClick = new ConcurrentDictionary<string, DateTime>();

		private static bool HasRemaining(RecievePacket r, int bytes)
		{
			if (r == null || r.Buffer == null || bytes < 0) return false;
			int ptr = r.GetPtr();
			return ptr >= 0 && ptr <= r.Buffer.Length && (r.Buffer.Length - ptr) >= bytes;
		}

		private static void SendUnlock(Player p)
		{
			if (p == null) return;
			try
			{
				p.Send(Tools.FromFormat("bb", 20, 8));
			}
			catch
			{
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
				byte[] bytes;
				try
				{
					bytes = Encoding.GetEncoding(950).GetBytes(msg);
				}
				catch
				{
					bytes = Encoding.UTF8.GetBytes(msg);
				}
				if (bytes != null && bytes.Length > 0)
				{
					sp.PackArray(bytes);
				}
				p.Send(sp);
			}
			catch
			{
			}
		}

		private static bool SafeTeleportTo(Player p, ushort dstMap, ushort dstX, ushort dstY)
		{
			if (p == null || dstMap == 0 || cGlobal.gWorld == null)
			{
				return false;
			}
			try
			{
				AC23._lastTeleport[p.CharID] = DateTime.Now;
				WarpData warpData = new WarpData();
				warpData.DstMap = dstMap;
				warpData.DstX_Axis = dstX;
				warpData.DstY_Axis = dstY;

				GameMap curGm = p.CurMap as GameMap;
				if (curGm != null)
				{
					return curGm.Teleport(TeleportType.CmD, p, 0, warpData);
				}
				GameMap dstGm = cGlobal.gWorld.GetMap(dstMap);
				if (dstGm != null)
				{
					return dstGm.Teleport(TeleportType.CmD, p, 0, warpData);
				}
			}
			catch (Exception ex)
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] SafeTeleportTo dst={1} EX: {2}\r\n", DateTime.Now.ToString("HH:mm:ss"), dstMap, ex.Message));
				}
				catch
				{
				}
			}
			return false;
		}

		public static void CleanupPlayer(uint charId)
		{
			if (charId == 0) return;
			int dClick;
			_lastClick.TryRemove(charId, out dClick);
			byte dKind;
			_lastShopKind.TryRemove(charId, out dKind);
			ushort dGroup;
			_lastShopGroupId.TryRemove(charId, out dGroup);
			AC80.CleanupPlayer(charId);
			DateTime dDt;
			_lastBuyWindow.TryRemove(charId, out dDt);
			_lastSellWindow.TryRemove(charId, out dDt);
			string prefix = charId.ToString() + ":";
			foreach (KeyValuePair<string, DateTime> kv in _lastNpcClick)
			{
				if (kv.Key != null && kv.Key.StartsWith(prefix, StringComparison.Ordinal))
				{
					DateTime removed;
					_lastNpcClick.TryRemove(kv.Key, out removed);
				}
			}
		}

		public override int ID
		{
			get
			{
				return 20;
			}
		}

		public override void ProcessPkt(Player r, RecievePacket p)
		{
			if (r == null) return;
			if (p == null || p.Buffer == null || !HasRemaining(p, 1))
			{
				SendUnlock(r);
				return;
			}
			try
			{
				switch (p.Unpack8())
				{
				case 1:
					Recv1(r, p);
					break;
				case 6:
					Recv6(r, p);
					break;
				case 9:
					Recv9(r, p);
					break;
				case 8:
					Recv8(r, p);
					break;
				default:
					PacketTrace.Unhandled(r, p, "AC20 switch has no case for this sub");
					SendUnlock(r);
					break;
				}
			}
			catch (Exception ex)
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] ProcessPkt EX: {1}\r\n{2}\r\n", DateTime.Now.ToString("HH:mm:ss"), ex.Message, ex.StackTrace));
				}
				catch
				{
				}
				SendUnlock(r);
			}
		}

		private void Recv8(Player p, RecievePacket r)
		{
			if (p == null) return;
			if (!HasRemaining(r, 2))
			{
				SendUnlock(p);
				return;
			}
			ushort num = r.Unpack16();
			try
			{
				string arg = ((p.CurMap == null) ? "-1" : p.CurMap.MapID.ToString());
				File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] Recv8 door map={1} portal={2}\r\n", DateTime.Now.ToString("HH:mm:ss"), arg, num));
			}
			catch
			{
			}
			if (p.CurMap == null)
			{
				SendUnlock(p);
				return;
			}
			if (QuestEventEngine.HasActiveSession(p.CharID) || QuestEventEngine.HasPendingPostWarpWork(p.CharID))
			{
				return;
			}
			if (p.CurMap is Game.Code.Tent)
			{
				((Game.Code.Tent)p.CurMap).Exit(p);
				AC23._lastTeleport[p.CharID] = DateTime.Now;
				return;
			}
			if (p.CurMap.MapID > ushort.MaxValue)
			{
				SendUnlock(p);
				return;
			}
			ushort curMapId = (ushort)p.CurMap.MapID;
			EvNpc door = EveEventLoader.GetDoor(curMapId, num);
			if (door != null && door.ev != null && door.ev.Count > 0)
			{
				if (!QuestEventEngine.StartNpcInteraction(p, curMapId, num, door))
				{
					SendUnlock(p);
				}
			}
			else if (num <= 255 && p.CurMap is GameMap && ((GameMap)p.CurMap).HasPortal((byte)num))
			{
				if (p.CurMap.Teleport(TeleportType.Regular, p, (byte)num))
				{
					AC23._lastTeleport[p.CharID] = DateTime.Now;
				}
				else
				{
					SendUnlock(p);
				}
			}
			else
			{
				SendUnlock(p);
			}
		}

		private void Recv1(Player p, RecievePacket r)
		{
			if (p == null) return;
			if (!HasRemaining(r, 2))
			{
				SendUnlock(p);
				return;
			}
			ushort num = r.Unpack16();
			try
			{
				string text = ((p.CurMap == null) ? "NULL" : p.CurMap.MapID.ToString());
				File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] Recv1 click={1} CurMap={2} eveLoaded={3} maps={4}\r\n", DateTime.Now.ToString("HH:mm:ss"), num, text, EveEventLoader.Loaded, EveEventLoader.MapCount));
			}
			catch
			{
			}
			if (p.CurMap == null || p.CurMap.MapID > ushort.MaxValue)
			{
				SendUnlock(p);
				return;
			}
			if (QuestEventEngine.HasPendingPostWarpWork(p.CharID))
			{
				return;
			}
			ushort num2 = (ushort)p.CurMap.MapID;
			EvNpc npc = EveEventLoader.GetNpc(num2, num);
			if (npc != null)
			{
				_lastClick[p.CharID] = num;
			}
			string key = p.CharID + ":" + num2 + ":" + num;
			DateTime value;
			if (_lastNpcClick.TryGetValue(key, out value) && (DateTime.Now - value).TotalSeconds < 1.5)
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] Recv1 dup click={1} cooldown -> skip\r\n", DateTime.Now.ToString("HH:mm:ss"), num));
				}
				catch
				{
				}
				SendUnlock(p);
				return;
			}
			_lastNpcClick[key] = DateTime.Now;
			if (npc == null || npc.ev == null || npc.ev.Count == 0)
			{
				EvGroundItem evGroundItem = null;
				try
				{
					List<EvGroundItem> groundItems = EveEventLoader.GetGroundItems(num2);
					if (groundItems != null)
					{
						foreach (EvGroundItem item3 in groundItems)
						{
							if (item3 != null && item3.clickId == num)
							{
								evGroundItem = item3;
								break;
							}
						}
					}
				}
				catch
				{
				}
				if (evGroundItem == null)
				{
					SendUnlock(p);
					return;
				}
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] grounditem click={1} itemID={2}\r\n", DateTime.Now.ToString("HH:mm:ss"), num, evGroundItem.itemID));
				}
				catch
				{
				}
				SendUnlock(p);
				return;
			}
			QuestEventEngine.StartNpcInteraction(p, num2, num, npc);
		}

		internal static void StartEventBattle(Player p, ushort mapId, EvNpc npc, Action<Player, bool> onFinished = null)
		{
			StartEventBattle(p, mapId, npc, 0, onFinished);
		}

		internal static void StartEventBattle(Player p, ushort mapId, EvNpc npc, ushort battleGroupId, Action<Player, bool> onFinished = null)
		{
			if (p == null) return;
			SendUnlock(p);
			List<DataFiles.NpcInfo> mobs = new List<DataFiles.NpcInfo>();

			EvBattleGroup bg = (battleGroupId > 0) ? EveEventLoader.GetBattleGroup(mapId, battleGroupId) : null;
			if (bg != null && bg.mobNpcIds != null && bg.mobNpcIds.Count > 0)
			{
				for (int i = 0; i < bg.mobNpcIds.Count && mobs.Count < 5; i++)
				{
					DataFiles.NpcInfo gm = DataFiles.NpcDatLoader.Get(bg.mobNpcIds[i]);
					if (gm != null && !QuestEventEngine.IsStatefulPropType(gm.Type))
					{
						mobs.Add(gm);
					}
				}
			}

			if (mobs.Count == 0 && npc != null)
			{
				DataFiles.NpcInfo mob = DataFiles.NpcDatLoader.Get(npc.npcId);
				if (mob == null)
				{
					mob = DataFiles.NpcDatLoader.Get((ushort)(npc.npcId + 1));
				}
				if (mob != null && !QuestEventEngine.IsStatefulPropType(mob.Type))
				{
					int cnt = new Random().Next(1, 4);
					for (int i = 0; i < cnt; i++) mobs.Add(mob);
				}
			}

			if (mobs.Count == 0)
			{
				mobs = DataFiles.NpcDatLoader.PickWildMobs(mapId, p.Level, new Random());
			}
			Server.BattleManager.ForceClear(p.CharID);
			Server.BattleManager.StartWildBattle(p, mobs, 140, onFinished, eBattleType.quest);
		}

		internal static SendPacket BuildDialog(EvEvent ev, EvSubSub ss)
		{
			if (ev == null || ss == null) return null;
			SendPacket sendPacket = new SendPacket(17652);
			sendPacket.Pack8(20);
			sendPacket.Pack32(1u);
			sendPacket.Pack8(ss.subsubIndex);
			switch (ss.dialogPtr)
			{
			case 1:
				// Verified via aLogin.exe FUN_006f9558: MODE=1 is dialog, MODE=6 is menu.
				// For dp=1 d1=2 (player dialog), d3=1/2/3 is dialog style/variant, NOT MODE:
				// passing d3=2 triggers case 2 (auto-skip without showing), d3=3 triggers case 3 (AC 11,1 soft-lock).
				sendPacket.Pack8((ss.d1 == 4 && ss.d2 > 0) ? (byte)6 : (ss.d1 == 2 ? (byte)1 : (byte)ss.d3));
				sendPacket.Pack8(7);
				sendPacket.Pack16(0);
				sendPacket.Pack32(ss.dw2);
				sendPacket.Pack8(0);
				sendPacket.Pack16(ss.d2);
				sendPacket.Pack8(ev.ubyte1);
				break;
			case 2:
				if (ss.d2 == 9)
				{
					sendPacket.Pack8(4);
					sendPacket.Pack8(3);
					sendPacket.Pack16(ss.d1);
					sendPacket.Pack8((byte)ss.d3);
					sendPacket.Pack32((uint)((ss.d4 >> 8) & 0xFF));
					sendPacket.Pack16(0);
					sendPacket.Pack8(ev.ubyte1);
					break;
				}
				if (ss.d2 == 10)
				{
					// Verified via aLogin.exe FUN_006f9558 case 0xb (MODE=11):
					// +0x7114(u8)=clickId, +0x7117(u8)=sub(1=face player, 2=face NPC, 3=face dir 1..8), +0x7118(u32)=param(targetClickId or dir)
					sendPacket.Pack8(11);
					sendPacket.Pack8((byte)ss.d1);
					sendPacket.Pack16(0);
					sendPacket.Pack8((byte)ss.d3);
					sendPacket.Pack32(ss.dw2);
					sendPacket.Pack16(0);
					sendPacket.Pack8(ev.ubyte1);
					break;
				}
				sendPacket.Pack8((byte)ss.d2);
				sendPacket.Pack8(3);
				sendPacket.Pack16(ss.d1);
				sendPacket.Pack32(ss.dw2);
				sendPacket.Pack8(0);
				sendPacket.Pack16(ss.d3);
				sendPacket.Pack8(ev.ubyte1);
				break;
			case 8:
				sendPacket.Pack8(5);
				sendPacket.Pack8(0);
				sendPacket.Pack16(0);
				sendPacket.Pack8((byte)ss.d1);
				sendPacket.Pack8((byte)(ss.d4 >> 8));
				sendPacket.Pack32(ss.dw1);
				sendPacket.Pack16(0);
				break;
			case 5:
				sendPacket.Pack8((byte)ss.d2);
				sendPacket.Pack8(3);
				sendPacket.Pack16(ss.d1);
				sendPacket.Pack32(ss.dw2);
				sendPacket.Pack8(0);
				sendPacket.Pack16(ss.d3);
				sendPacket.Pack8(ev.ubyte1);
				break;
			case 7:
				return null;
			default:
				return null;
			}
			return sendPacket;
		}

		private void Recv6(Player p, RecievePacket r)
		{
			if (p == null) return;
			if (QuestEventEngine.OnDialogNext(p))
			{
				return;
			}
			try
			{
				if (p.CurMap != null && cGlobal.gCharacterDataBase != null)
				{
					ushort mapID = ((p.CurMap.Type == MapType.RegularMap) ? ((ushort)p.CurMap.MapID) : (p.PrevMap != null ? p.PrevMap.DstMap : p.LoginMap));
					ushort x = ((p.CurMap.Type == MapType.RegularMap) ? p.CurX : (p.PrevMap != null ? p.PrevMap.DstX_Axis : p.CurX));
					ushort y = ((p.CurMap.Type == MapType.RegularMap) ? p.CurY : (p.PrevMap != null ? p.PrevMap.DstY_Axis : p.CurY));
					cGlobal.gCharacterDataBase.UpdatePosition(p.CharID, mapID, x, y);
				}
			}
			catch
			{
			}
			if (QuestEventEngine.HasPendingPostWarpWork(p.CharID))
			{
				return;
			}
			if (p.Flags != null && p.Flags.HasFlag(PlayerFlag.Warping))
			{
				p.Flags.Remove(PlayerFlag.Warping);
				p.Flags.Add(PlayerFlag.InMap);
				p.Send(Tools.FromFormat("bb", 5, 4));
			}
			SendUnlock(p);
			p.ContinueInteraction();
		}

		internal static void OpenShop(Player p, EvSubSub ss)
		{
			if (p == null || ss == null)
			{
				return;
			}
			switch (ss.d1)
			{
			case 1:
				p.Send(ShopWindow(4));
				return;
			case 2:
				p.Send(ShopWindow(3));
				return;
			case 4:
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] OpenShop d1=4 keeper -> storage open\r\n", DateTime.Now.ToString("HH:mm:ss")));
				}
				catch
				{
				}
				AC30.SendStorageOpen(p);
				return;
			case 5:
				// Confirmed via eve.Emg (12062 ev=3 / 11072 ev=7 pet keeper, 12000 ev=30 sub=4 witch doctor -> Pet Storage)
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] OpenShop d1=5 pet keeper -> pet storage open (AC31.SendPetStorageOpen)\r\n", DateTime.Now.ToString("HH:mm:ss")));
				}
				catch
				{
				}
				AC31.SendPetStorageOpen(p);
				return;
			case 6:
				// Confirmed via eve.Emg (12062 ev=4 sub=3 / 11072 ev=3 sub=3 item keeper 2nd option -> Gold Bank)
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] OpenShop d1=6 banker -> gold bank open (AC29.SendBankOpen)\r\n", DateTime.Now.ToString("HH:mm:ss")));
				}
				catch
				{
				}
				AC29.SendBankOpen(p);
				return;
			case 7:
			{
				// Inn rest / full HP & SP recovery using verified packets (AC 8,1 + AC 8,2 + AC 20,8)
				int petCount = p.RestoreFullHpSpAndSync(true);
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] OpenShop d1=7 inn rest -> full HP/SP restore (pets={1}) + 20,8\r\n", DateTime.Now.ToString("HH:mm:ss"), petCount));
				}
				catch
				{
				}
				SendUnlock(p);
				return;
			}
			case 9:
				// Confirmed via eve.Emg (12000 ev=55 / 12062 ev=5 / 11072 ev=8 warehouse keeper npc=14181 -> Item Storage)
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] OpenShop d1=9 warehouse keeper -> storage open (AC30.SendStorageOpen)\r\n", DateTime.Now.ToString("HH:mm:ss")));
				}
				catch
				{
				}
				AC30.SendStorageOpen(p);
				return;
			case 10:
				// Confirmed via aLogin.exe AC79 RE (12625 ev=3/4 -> Player Reborn Job UI: S->C 79,1 + 20,8)
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] OpenShop d1=10 job rebirth -> AC 79,1 + 20,8\r\n", DateTime.Now.ToString("HH:mm:ss")));
				}
				catch
				{
				}
				p.Send(Tools.FromFormat("bb", 79, 1));
				p.Send(Tools.FromFormat("bb", 20, 8));
				return;
			case 13:
			{
				// Confirmed via aLogin.exe AC80 RE (map 10080 ev=6 貨架2: d2=1 item, d2=2 open)
				if (ss.d2 == 1 && ss.d3 > 0)
				{
					AC80.AddPendingPointShopItem(p.CharID, ss.d3, (uint)(ss.d4 >> 8), 0);
					return;
				}
				List<AC80.PointShopItem> pendingItems = AC80.TakePendingPointShopItems(p.CharID);
				AC80.SendPointShopOpen(p, pendingItems);
				return;
			}
			case 21:
				// Confirmed via aLogin.exe AC80 RE (12062 ev=6: player level-up Lv.10..99)
				AC80.SendUpgradeConfirm(p, false);
				return;
			case 23:
				// Confirmed via aLogin.exe AC80 RE (12062 ev=6: active pet level-up Lv.10..49)
				AC80.SendUpgradeConfirm(p, true);
				return;
			case 24:
				// Confirmed via aLogin.exe AC86 RE (12062 ev=7: Lost & Found NPC -> S->C 86,3,2 + 20,8)
				AC86.SendLostItemEmpty(p);
				return;
			case 25:
			{
				// Q-03: Solo 20-Stage Challenge (勇闖 20 關, Map 12065 NpcID:14183) & 基督村結婚禮堂 (11003 ev=55, 單機略過並維持安全 AC 20,8 解鎖)
				if (BattleManager.IsInBattle(p.CharID) || TradeManager.IsInTrade(p.CharID))
				{
					SendChatNotice(p, "[活動] 戰鬥或交易中無法報名勇闖 20 關！");
					SendUnlock(p);
					return;
				}
				QuestEventEngine.ClearDungeonVars(p.CharID);
				SendChatNotice(p, "[活動] 勇闖 20 關報名成功，已傳送至第一關！");
				try
				{
					string curMapText = (p.CurMap == null) ? "NULL" : p.CurMap.MapID.ToString();
					File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] OpenShop d1=25 solo 20-stage entry char={1} curMap={2} gWorld={3} -> 10180 (500,500)\r\n", DateTime.Now.ToString("HH:mm:ss"), p.CharID, curMapText, cGlobal.gWorld != null));
				}
				catch
				{
				}
				SendUnlock(p);
				if (cGlobal.gWorld != null)
				{
					SafeTeleportTo(p, 10180, 500, 500);
				}
				return;
			}
			case 19:
				SendChatNotice(p, "[系統] 留言板／排行系統於單機模式未開放。");
				SendUnlock(p);
				return;
			case 26:
				SendChatNotice(p, "[系統] 無界擂台多人報名於單機模式未開放。");
				SendUnlock(p);
				return;
			case 27:
				// Confirmed via aLogin.exe AC44 RE (12766 ev=1 -> Pet Reborn UI: S->C 44,2 + 20,8)
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] OpenShop d1=27 pet rebirth -> AC 44,2 + 20,8\r\n", DateTime.Now.ToString("HH:mm:ss")));
				}
				catch
				{
				}
				p.Send(Tools.FromFormat("bb", 44, 2));
				p.Send(Tools.FromFormat("bb", 20, 8));
				return;
			}
			try
			{
				File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] OpenShop d1={1} not implemented -> 20,8\r\n", DateTime.Now.ToString("HH:mm:ss"), ss.d1));
			}
			catch
			{
			}
			SendUnlock(p);
		}

		private static SendPacket ShopWindow(byte sub)
		{
			SendPacket sendPacket = new SendPacket(17652);
			sendPacket.Pack8(27);
			sendPacket.Pack8(sub);
			return sendPacket;
		}

		private static SendPacket ShopCatalog(uint catalog)
		{
			SendPacket sendPacket = new SendPacket(17652);
			sendPacket.Pack8(35);
			sendPacket.Pack8(12);
			sendPacket.Pack32(catalog);
			return sendPacket;
		}

		private void Recv9(Player p, RecievePacket r)
		{
			if (p == null) return;
			if (!HasRemaining(r, 1))
			{
				SendUnlock(p);
				return;
			}
			byte b = r.Unpack8();
			if (p.CurMap == null)
			{
				SendUnlock(p);
				return;
			}
			if (QuestEventEngine.HasActiveSession(p.CharID) || QuestEventEngine.HasPendingPostWarpWork(p.CharID))
			{
				return;
			}
			if (p.CurMap is Game.Code.Tent)
			{
				((Game.Code.Tent)p.CurMap).Exit(p);
				AC23._lastTeleport[p.CharID] = DateTime.Now;
				return;
			}
			if (!QuestEventEngine.OnMenuChoice(p, b))
			{
				SendUnlock(p);
				AC32._lastDialog[p.CharID] = DateTime.Now;
			}
		}
	}
}
