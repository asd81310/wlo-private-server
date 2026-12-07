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

		internal static ConcurrentDictionary<uint, DateTime> _lastBuyWindow = new ConcurrentDictionary<uint, DateTime>();

		internal static ConcurrentDictionary<uint, DateTime> _lastSellWindow = new ConcurrentDictionary<uint, DateTime>();

		internal static ConcurrentDictionary<string, DateTime> _lastNpcClick = new ConcurrentDictionary<string, DateTime>();

		public override int ID
		{
			get
			{
				return 20;
			}
		}

		public override void ProcessPkt(Player r, RecievePacket p)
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
			}
		}

		private void Recv8(Player p, RecievePacket r)
		{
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
				p.Send(Tools.FromFormat("bb", 20, 8));
				return;
			}
			if (p.CurMap.MapID == 10001 && num == 1)
			{
				WarpData warpData = new WarpData();
				warpData.DstMap = 10002;
				warpData.DstX_Axis = 674;
				warpData.DstY_Axis = 1067;
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] Recv8 ship door -> cabin 10002\r\n", DateTime.Now.ToString("HH:mm:ss")));
				}
				catch
				{
				}
				p.CurMap.Teleport(TeleportType.CmD, p, 0, warpData);
				AC23._lastTeleport[p.CharID] = DateTime.Now;
			}
			else if (p.CurMap != null && p.CurMap.MapID == 12001)
			{
				WarpData warpData = new WarpData();
				warpData.DstMap = 12000;
				warpData.DstX_Axis = 1634;
				warpData.DstY_Axis = 1526;
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] Recv8 house 12001 -> 12000 (portal={1})\r\n", DateTime.Now.ToString("HH:mm:ss"), num));
				}
				catch
				{
				}
				p.CurMap.Teleport(TeleportType.CmD, p, 0, warpData);
				AC23._lastTeleport[p.CharID] = DateTime.Now;
			}
			else if (!p.CurMap.Teleport(TeleportType.Regular, p, (byte)num))
			{
				p.Send(Tools.FromFormat("bb", 20, 8));
			}
			else
			{
				AC23._lastTeleport[p.CharID] = DateTime.Now;
			}
		}

		private void Recv1(Player p, RecievePacket r)
		{
			ushort num = r.Unpack16();
			try
			{
				string text = ((p.CurMap == null) ? "NULL" : p.CurMap.MapID.ToString());
				File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] Recv1 click={1} CurMap={2} eveLoaded={3} maps={4}\r\n", DateTime.Now.ToString("HH:mm:ss"), num, text, EveEventLoader.Loaded, EveEventLoader.MapCount));
			}
			catch
			{
			}
			if (p.CurMap == null)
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
				p.Send(Tools.FromFormat("bb", 20, 8));
				return;
			}
			_lastNpcClick[key] = DateTime.Now;
			if (num2 == 10003 && npc != null && npc.npcId == 12032)
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] Robinson click -> beach warp\r\n", DateTime.Now.ToString("HH:mm:ss")));
				}
				catch
				{
				}
				WarpData warpData = new WarpData();
				warpData.DstMap = 11016;
				warpData.DstX_Axis = 582;
				warpData.DstY_Axis = 975;
				p.CurMap.Teleport(TeleportType.CmD, p, 0, warpData);
				AC23._lastTeleport[p.CharID] = DateTime.Now;
				return;
			}
			if (num2 == 10001 && npc != null && npc.npcId == 14003)
			{
				WarpData warpData = new WarpData();
				warpData.DstMap = 10003;
				warpData.DstX_Axis = 1038;
				warpData.DstY_Axis = 2235;
				bool flag = p.CurMap.Teleport(TeleportType.CmD, p, 0, warpData);
				if (flag)
				{
					AC23._lastTeleport[p.CharID] = DateTime.Now;
				}
				p.Send(Tools.FromFormat("bb", 20, 8));
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] Captain pre-questwarp -> 10003 ok={1}\r\n", DateTime.Now.ToString("HH:mm:ss"), flag));
					return;
				}
				catch
				{
					return;
				}
			}
			if (num2 == 12001 && npc != null && npc.npcId == 14162)
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] Loka special -> text 30365\r\n", DateTime.Now.ToString("HH:mm:ss")));
				}
				catch
				{
				}
				SendPacket sendPacket = new SendPacket(17652);
				sendPacket.Pack8(20);
				sendPacket.Pack32(1u);
				sendPacket.Pack8(1);
				sendPacket.Pack8(1);
				sendPacket.Pack8(3);
				sendPacket.Pack16(1);
				sendPacket.Pack32(1u);
				sendPacket.Pack8(0);
				sendPacket.Pack16(30365);
				sendPacket.Pack8(1);
				p.Send(sendPacket);
				AC32._lastDialog[p.CharID] = DateTime.Now;
				p.Send(Tools.FromFormat("bb", 20, 8));
				return;
			}
			if (npc != null && npc.npcId == 10000 && (num2 == 10002 || (num2 >= 10021 && num2 <= 10026)))
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] Buleiya special -> text 50030\r\n", DateTime.Now.ToString("HH:mm:ss")));
				}
				catch
				{
				}
				SendPacket sendPacket2 = new SendPacket(17652);
				sendPacket2.Pack8(20);
				sendPacket2.Pack32(1u);
				sendPacket2.Pack8(1);
				sendPacket2.Pack8(1);
				sendPacket2.Pack8(3);
				sendPacket2.Pack16(1);
				sendPacket2.Pack32(0u);
				sendPacket2.Pack8(0);
				sendPacket2.Pack16(50030);
				sendPacket2.Pack8(1);
				p.Send(sendPacket2);
				AC32._lastDialog[p.CharID] = DateTime.Now;
				p.Send(Tools.FromFormat("bb", 20, 8));
				return;
			}
			try
			{
				File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] npc={1} evCount={2}\r\n", DateTime.Now.ToString("HH:mm:ss"), (npc == null) ? "NULL" : npc.npcId.ToString(), (npc != null) ? npc.ev.Count : 0));
			}
			catch
			{
			}
			if (npc == null || npc.ev.Count == 0)
			{
				try
				{
					StringBuilder stringBuilder = new StringBuilder();
					stringBuilder.AppendLine(string.Format("[{0}] NPCDUMP map={1} click={2} no-entry", DateTime.Now.ToString("HH:mm:ss"), num2, num));
					EvMap map = EveEventLoader.GetMap(num2);
					if (map != null && map.npcs != null)
					{
						foreach (KeyValuePair<ushort, EvNpc> npc2 in map.npcs)
						{
							stringBuilder.AppendLine(string.Format("  npc click={0} npcId={1} ev=[{2}]", npc2.Key, npc2.Value.npcId, string.Join(",", npc2.Value.ev)));
						}
					}
					File.AppendAllText(System.ServerLog.LogPath("_ac20_evdump.log"), stringBuilder.ToString());
					if (num2 == 12001 && npc != null && npc.npcId == 14162)
					{
						foreach (byte item in npc.ev)
						{
							EvEvent @event = EveEventLoader.GetEvent(num2, item);
							if (@event == null)
							{
								continue;
							}
							StringBuilder stringBuilder2 = new StringBuilder();
							stringBuilder2.AppendLine(string.Format("[{0}] EVDUMP-ALL map={1} evclick={2} subs={3}", DateTime.Now.ToString("HH:mm:ss"), num2, item, @event.subs.Count));
							foreach (EvSub sub in @event.subs)
							{
								stringBuilder2.AppendLine(string.Format("  SUB idx={0} w=[{1},{2},{3},{4},{5},{6}] dw=[{7},{8}] items={9}", sub.subIndex, sub.words[0], sub.words[1], sub.words[2], sub.words[3], sub.words[4], sub.words[5], sub.dwords[0], sub.dwords[1], sub.items.Count));
								foreach (EvSubSub item2 in sub.items)
								{
									stringBuilder2.AppendLine(string.Format("    ITEM i={0} dp={1} d1={2} d2={3} d3={4} d4={5} dw1={6} dw2={7} dw3={8}", item2.subsubIndex, item2.dialogPtr, item2.d1, item2.d2, item2.d3, item2.d4, item2.dw1, item2.dw2, item2.dw3));
								}
							}
							File.AppendAllText(System.ServerLog.LogPath("_ac20_evdump.log"), stringBuilder2.ToString());
						}
					}
				}
				catch
				{
				}
				EvGroundItem evGroundItem = null;
				try
				{
					List<EvGroundItem> groundItems = EveEventLoader.GetGroundItems(num2);
					if (groundItems != null)
					{
						foreach (EvGroundItem item3 in groundItems)
						{
							if (item3.clickId == num)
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
					try
					{
						File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] npc null or empty ev -> 20,8\r\n", DateTime.Now.ToString("HH:mm:ss")));
					}
					catch
					{
					}
					p.Send(Tools.FromFormat("bb", 20, 8));
					return;
				}
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] grounditem click={1} itemID={2}\r\n", DateTime.Now.ToString("HH:mm:ss"), num, evGroundItem.itemID));
				}
				catch
				{
				}
				p.Send(Tools.FromFormat("bb", 20, 8));
				return;
			}
			ushort num3 = 0;
			List<EvEvent> list = new List<EvEvent>();
			foreach (byte item4 in npc.ev)
			{
				EvEvent event2 = EveEventLoader.GetEvent(num2, item4);
				if (event2 == null || event2.subs.Count == 0)
				{
					continue;
				}
				list.Add(event2);
				bool flag2 = false;
				EvSub evSub = event2.subs[0];
				if (evSub != null)
				{
					foreach (EvSubSub item5 in evSub.items)
					{
						if (item5.dialogPtr != 1 || item5.d1 != 3)
						{
							flag2 = true;
							break;
						}
					}
				}
				if (event2.subs.Count <= 0)
				{
					continue;
				}
				num3 = item4;
				break;
			}
			try
			{
				StringBuilder stringBuilder = new StringBuilder();
				stringBuilder.AppendLine(string.Format("[{0}] EVCANDS map={1} click={2} evList=[{3}] chosen={4}", DateTime.Now.ToString("HH:mm:ss"), num2, num, string.Join(",", npc.ev), num3));
				foreach (EvEvent item6 in list)
				{
					string text2 = "";
					if (item6.subs.Count > 0 && item6.subs[0].items != null)
					{
						foreach (EvSubSub item7 in item6.subs[0].items)
						{
							text2 += string.Format("(dp={0},d1={1},d2={2})", item7.dialogPtr, item7.d1, item7.d2);
						}
					}
					stringBuilder.AppendLine(string.Format("  ev={0} subs={1} first=[{2}]", item6.clickID, item6.subs.Count, text2));
				}
				File.AppendAllText(System.ServerLog.LogPath("_ac20_evdump.log"), stringBuilder.ToString());
				if (num2 == 12001 && npc != null && npc.npcId == 14162)
				{
					foreach (byte item8 in npc.ev)
					{
						EvEvent @event = EveEventLoader.GetEvent(num2, item8);
						if (@event == null)
						{
							continue;
						}
						StringBuilder stringBuilder2 = new StringBuilder();
						stringBuilder2.AppendLine(string.Format("[{0}] EVDUMP-ALL map={1} evclick={2} subs={3}", DateTime.Now.ToString("HH:mm:ss"), num2, item8, @event.subs.Count));
						foreach (EvSub sub2 in @event.subs)
						{
							stringBuilder2.AppendLine(string.Format("  SUB idx={0} w=[{1},{2},{3},{4},{5},{6}] dw=[{7},{8}] items={9}", sub2.subIndex, sub2.words[0], sub2.words[1], sub2.words[2], sub2.words[3], sub2.words[4], sub2.words[5], sub2.dwords[0], sub2.dwords[1], sub2.items.Count));
							foreach (EvSubSub item9 in sub2.items)
							{
								stringBuilder2.AppendLine(string.Format("    ITEM i={0} dp={1} d1={2} d2={3} d3={4} d4={5} dw1={6} dw2={7} dw3={8}", item9.subsubIndex, item9.dialogPtr, item9.d1, item9.d2, item9.d3, item9.d4, item9.dw1, item9.dw2, item9.dw3));
							}
						}
						File.AppendAllText(System.ServerLog.LogPath("_ac20_evdump.log"), stringBuilder2.ToString());
					}
				}
			}
			catch
			{
			}
			if (num3 == 0)
			{
				num3 = npc.ev[0];
			}
			EvEvent event3 = EveEventLoader.GetEvent(num2, num3);
			try
			{
				File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] ev click={1} subs={2}\r\n", DateTime.Now.ToString("HH:mm:ss"), num3, (event3 != null) ? event3.subs.Count : 0));
			}
			catch
			{
			}
			if (event3 != null && event3.subs.Count > 0)
			{
				try
				{
					StringBuilder stringBuilder = new StringBuilder();
					stringBuilder.AppendLine(string.Format("[{0}] EVDUMP map={1} evclick={2} subs={3}", DateTime.Now.ToString("HH:mm:ss"), num2, num3, event3.subs.Count));
					foreach (EvSub sub3 in event3.subs)
					{
						stringBuilder.AppendLine(string.Format("  SUB idx={0} w=[{1},{2},{3},{4},{5},{6}] dw=[{7},{8}] items={9}", sub3.subIndex, sub3.words[0], sub3.words[1], sub3.words[2], sub3.words[3], sub3.words[4], sub3.words[5], sub3.dwords[0], sub3.dwords[1], sub3.items.Count));
						foreach (EvSubSub item10 in sub3.items)
						{
							stringBuilder.AppendLine(string.Format("    ITEM i={0} dp={1} d1={2} d2={3} d3={4} d4={5} dw1={6} dw2={7} dw3={8}", item10.subsubIndex, item10.dialogPtr, item10.d1, item10.d2, item10.d3, item10.d4, item10.dw1, item10.dw2, item10.dw3));
						}
					}
					File.AppendAllText(System.ServerLog.LogPath("_ac20_evdump.log"), stringBuilder.ToString());
					if (num2 == 12001 && npc != null && npc.npcId == 14162)
					{
						foreach (byte item11 in npc.ev)
						{
							EvEvent @event = EveEventLoader.GetEvent(num2, item11);
							if (@event == null)
							{
								continue;
							}
							StringBuilder stringBuilder2 = new StringBuilder();
							stringBuilder2.AppendLine(string.Format("[{0}] EVDUMP-ALL map={1} evclick={2} subs={3}", DateTime.Now.ToString("HH:mm:ss"), num2, item11, @event.subs.Count));
							foreach (EvSub sub4 in @event.subs)
							{
								stringBuilder2.AppendLine(string.Format("  SUB idx={0} w=[{1},{2},{3},{4},{5},{6}] dw=[{7},{8}] items={9}", sub4.subIndex, sub4.words[0], sub4.words[1], sub4.words[2], sub4.words[3], sub4.words[4], sub4.words[5], sub4.dwords[0], sub4.dwords[1], sub4.items.Count));
								foreach (EvSubSub item12 in sub4.items)
								{
									stringBuilder2.AppendLine(string.Format("    ITEM i={0} dp={1} d1={2} d2={3} d3={4} d4={5} dw1={6} dw2={7} dw3={8}", item12.subsubIndex, item12.dialogPtr, item12.d1, item12.d2, item12.d3, item12.d4, item12.dw1, item12.dw2, item12.dw3));
								}
							}
							File.AppendAllText(System.ServerLog.LogPath("_ac20_evdump.log"), stringBuilder2.ToString());
						}
					}
				}
				catch
				{
				}
			}
			if (event3 == null || event3.subs.Count == 0)
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] event {1} null or no subs -> 20,8\r\n", DateTime.Now.ToString("HH:mm:ss"), num3));
				}
				catch
				{
				}
				p.Send(Tools.FromFormat("bb", 20, 8));
				return;
			}
			EvSub evSub2 = event3.subs[0];
			bool flag3 = false;
			bool flag4 = false;
			foreach (EvSubSub item13 in evSub2.items)
			{
				if ((item13.dialogPtr == 2 || item13.dialogPtr == 8) && (item13.d3 < 100 || item13.d4 != 0))
				{
					try
					{
						File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] skip param item dp={1} d3={2} d4={3} (not text)\r\n", DateTime.Now.ToString("HH:mm:ss"), item13.dialogPtr, item13.d3, item13.d4));
					}
					catch
					{
					}
					continue;
				}
				if ((item13.dialogPtr == 2 || item13.dialogPtr == 8) && flag4)
				{
					try
					{
						File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] skip dup text dp={1} d3={2} (text already sent)\r\n", DateTime.Now.ToString("HH:mm:ss"), item13.dialogPtr, item13.d3));
					}
					catch
					{
					}
					continue;
				}
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] ss idx={1} dp={2} d1={3} d2={4} d3={5} d4={6}\r\n", DateTime.Now.ToString("HH:mm:ss"), item13.subsubIndex, item13.dialogPtr, item13.d1, item13.d2, item13.d3, item13.d4));
				}
				catch
				{
				}
				if (item13.dialogPtr == 4 && npc != null)
				{
					DataFiles.NpcInfo mob = DataFiles.NpcDatLoader.Get(npc.npcId);
					if (mob == null)
					{
						mob = DataFiles.NpcDatLoader.Get((ushort)(npc.npcId + 1));
					}
					p.Send(Tools.FromFormat("bb", 20, 8));
					System.Collections.Generic.List<DataFiles.NpcInfo> mobs = new System.Collections.Generic.List<DataFiles.NpcInfo>();
					if (mob != null)
					{
						int cnt = new Random().Next(1, 4);
						for (int i = 0; i < cnt; i++) mobs.Add(mob);
					}
					else
					{
						mobs = DataFiles.NpcDatLoader.PickWildMobs((ushort)num2, p.Level, new Random());
					}
					Server.BattleManager.ForceClear(p.CharID);
					Server.BattleManager.StartWildBattle(p, mobs, 140);
					return;
				}
				if (item13.dialogPtr == 5)
				{
					try
					{
						File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] skip dp=5 (empty)\r\n", DateTime.Now.ToString("HH:mm:ss")));
					}
					catch
					{
					}
					continue;
				}
				if (item13.dialogPtr == 1 && item13.d1 != 3)
				{
					try
					{
						File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] skip dp=1 d1={1} (non-text func)\r\n", DateTime.Now.ToString("HH:mm:ss"), item13.d1));
					}
					catch
					{
					}
					continue;
				}
				if (item13.dialogPtr == 7)
				{
					OpenShop(p, item13);
					flag3 = true;
					AC32._lastDialog[p.CharID] = DateTime.Now;
					continue;
				}
				if (item13.dialogPtr == 1 && item13.d1 == 3)
				{
					bool flag;
					if (num2 == 10001 && npc != null && npc.npcId == 14003 && item13.d2 == 1)
					{
						WarpData warpData = new WarpData();
						warpData.DstMap = 10003;
						warpData.DstX_Axis = 1038;
						warpData.DstY_Axis = 2235;
						flag = p.CurMap.Teleport(TeleportType.CmD, p, 0, warpData);
					}
					else
					{
						flag = false;
						AC32._lastDialog[p.CharID] = DateTime.Now;
						try
						{
							File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] questwarp skip portal={1} (non-captain)\r\n", DateTime.Now.ToString("HH:mm:ss"), item13.d2));
						}
						catch
						{
						}
					}
					if (flag)
					{
						AC23._lastTeleport[p.CharID] = DateTime.Now;
					}
					try
					{
						File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] questwarp portal={1} ok={2}\r\n", DateTime.Now.ToString("HH:mm:ss"), item13.d2, flag));
					}
					catch
					{
					}
					if (flag)
					{
						flag3 = true;
					}
					continue;
				}
				SendPacket sendPacket3 = BuildDialog(event3, item13);
				if (sendPacket3 != null)
				{
					p.Send(sendPacket3);
					flag3 = true;
					AC32._lastDialog[p.CharID] = DateTime.Now;
					if (item13.dialogPtr == 2 || item13.dialogPtr == 8)
					{
						flag4 = true;
					}
				}
			}
			if (flag3)
			{
				return;
			}
			bool flag5 = false;
			EvSubSub evSubSub = null;
			int num4 = -1;
			for (int i = 1; i < event3.subs.Count; i++)
			{
				if (evSubSub != null)
				{
					break;
				}
				EvSub current8 = event3.subs[i];
				if (current8 == null || current8.items == null)
				{
					continue;
				}
				foreach (EvSubSub item14 in current8.items)
				{
					if (item14.dialogPtr == 7)
					{
						evSubSub = item14;
						num4 = i;
						break;
					}
				}
			}
			if (evSubSub != null)
			{
				if (num == 23 || num == 24)
				{
					p.Send(Tools.FromFormat("bb", 20, 8));
					p.Send(ShopWindow((byte)((num == 23) ? 3u : 4u)));
					try
					{
						File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] fallback shop click={1} -> 20,8 + sell window 27,{2}\r\n", DateTime.Now.ToString("HH:mm:ss"), num, (num == 23) ? 3 : 4));
					}
					catch
					{
					}
					try
					{
						File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] fallback shop click={1} -> sell window 27,{2} (cn client safe)\r\n", DateTime.Now.ToString("HH:mm:ss"), num, (num == 23) ? 3 : 4));
					}
					catch
					{
					}
				}
				else
				{
					OpenShop(p, evSubSub);
				}
				flag5 = true;
				AC32._lastDialog[p.CharID] = DateTime.Now;
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] fallback shop sub={1} dp=7 d1={2} (open shop)\r\n", DateTime.Now.ToString("HH:mm:ss"), num4, evSubSub.d1));
				}
				catch
				{
				}
			}
			if (flag5)
			{
				return;
			}
			bool flag6 = false;
			EvSubSub evSubSub2 = null;
			int num5 = -1;
			int num6 = -1;
			for (int i = 1; i < event3.subs.Count; i++)
			{
				if (flag6)
				{
					break;
				}
				EvSub current8 = event3.subs[i];
				if (current8 == null || current8.items == null)
				{
					continue;
				}
				foreach (EvSubSub item15 in current8.items)
				{
					if ((item15.dialogPtr == 2 || item15.dialogPtr == 8) && item15.d3 >= 30000 && item15.d3 != 30964 && item15.d3 != 60047 && item15.d3 != 30663 && item15.d3 > num6)
					{
						evSubSub2 = item15;
						num5 = i;
						num6 = item15.d3;
					}
				}
			}
			if (evSubSub2 != null)
			{
				SendPacket sendPacket4 = BuildDialog(event3, evSubSub2);
				if (sendPacket4 != null)
				{
					p.Send(sendPacket4);
					flag6 = true;
					AC32._lastDialog[p.CharID] = DateTime.Now;
					try
					{
						File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] fallback text sub={1} dp={2} d1={3} d2={4} d3={5}\r\n", DateTime.Now.ToString("HH:mm:ss"), num5, evSubSub2.dialogPtr, evSubSub2.d1, evSubSub2.d2, evSubSub2.d3));
					}
					catch
					{
					}
				}
			}
			if (!flag6)
			{
				p.Send(Tools.FromFormat("bb", 20, 8));
			}
		}

		private static SendPacket BuildDialog(EvEvent ev, EvSubSub ss)
		{
			SendPacket sendPacket = new SendPacket(17652);
			sendPacket.Pack8(20);
			sendPacket.Pack32(1u);
			sendPacket.Pack8(ss.subsubIndex);
			switch (ss.dialogPtr)
			{
			case 1:
				sendPacket.Pack8((byte)ss.d3);
				sendPacket.Pack8(7);
				sendPacket.Pack16(0);
				sendPacket.Pack32(ss.dw2);
				sendPacket.Pack8(0);
				sendPacket.Pack16(ss.d2);
				sendPacket.Pack8(ev.ubyte1);
				break;
			case 2:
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
			try
			{
				if (p.CurMap != null)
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
			p.Send(Tools.FromFormat("bb", 20, 8));
			if (p.Flags.HasFlag(PlayerFlag.Warping))
			{
				p.Flags.Add(PlayerFlag.InMap);
				p.Send(Tools.FromFormat("bb", 5, 4));
			}
			p.ContinueInteraction();
		}

		private static void OpenShop(Player p, EvSubSub ss)
		{
			switch (ss.d1)
			{
			case 1:
				_lastShopKind[p.CharID] = 2;
				p.Send(ShopCatalog(129924u));
				return;
			case 2:
				_lastShopKind[p.CharID] = 3;
				p.Send(ShopCatalog(129925u));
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
			}
			try
			{
				File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] OpenShop d1={1} not implemented -> 20,8\r\n", DateTime.Now.ToString("HH:mm:ss"), ss.d1));
			}
			catch
			{
			}
			p.Send(Tools.FromFormat("bb", 20, 8));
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
			byte b = r.Unpack8();
			if (p.CurMap == null)
			{
				p.Send(Tools.FromFormat("bb", 20, 8));
				return;
			}
			ushort mapID = (ushort)p.CurMap.MapID;
			int value;
			if (!_lastClick.TryGetValue(p.CharID, out value))
			{
				value = 0;
			}
			EvNpc evNpc = ((value > 0) ? EveEventLoader.GetNpc(mapID, (ushort)value) : null);
			EvEvent evEvent = null;
			EvSubSub evSubSub = null;
			if (evNpc != null && evNpc.ev.Count > 0)
			{
				evEvent = EveEventLoader.GetEvent(mapID, evNpc.ev[0]);
				if (evEvent != null)
				{
					foreach (EvSub sub in evEvent.subs)
					{
						if (sub.items.Count > 0 && sub.words.Length >= 2 && sub.words[1] == b)
						{
							evSubSub = sub.items[0];
							break;
						}
					}
					if (evSubSub == null && (value == 23 || value == 24) && evEvent.subs.Count >= 3)
					{
						evSubSub = evEvent.subs[2].items[0];
					}
				}
			}
			DateTime value2;
			if ((value == 23 || value == 24) && b == 40)
			{
				bool flag = _lastBuyWindow.TryGetValue(p.CharID, out value2) && (DateTime.Now - value2).TotalSeconds < 5.0;
				_lastBuyWindow[p.CharID] = DateTime.Now;
				if (flag)
				{
					try
					{
						File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] Recv9 param=40 click={1} shop-cooldown -> 20,8\r\n", DateTime.Now.ToString("HH:mm:ss"), value));
					}
					catch
					{
					}
					p.Send(Tools.FromFormat("bb", 20, 8));
					AC32._lastDialog[p.CharID] = DateTime.Now;
				}
				else
				{
					try
					{
						File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] Recv9 param=40 click={1} -> buy window catalog\r\n", DateTime.Now.ToString("HH:mm:ss"), value));
					}
					catch
					{
					}
					_lastShopKind[p.CharID] = (byte)((value == 23) ? 3 : 2);
					p.Send(ShopCatalog((value == 23) ? 129925u : 129924u));
					AC32._lastDialog[p.CharID] = DateTime.Now;
				}
			}
			else if (evSubSub != null)
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] Recv9 param={1} click={2} -> dp={3} d1={4}\r\n", DateTime.Now.ToString("HH:mm:ss"), b, value, evSubSub.dialogPtr, evSubSub.d1));
				}
				catch
				{
				}
				if (evSubSub.dialogPtr == 7)
				{
					if (value == 23 || value == 24)
					{
						bool flag = _lastSellWindow.TryGetValue(p.CharID, out value2) && (DateTime.Now - value2).TotalSeconds < 5.0;
						_lastSellWindow[p.CharID] = DateTime.Now;
						if (!flag)
						{
							p.Send(ShopWindow((byte)((value == 23) ? 3u : 4u)));
						}
						else
						{
							try
							{
								File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] Recv9 param={1} click={2} sell-cooldown -> 20,8\r\n", DateTime.Now.ToString("HH:mm:ss"), b, value));
							}
							catch
							{
							}
							p.Send(Tools.FromFormat("bb", 20, 8));
						}
					}
					else
					{
						OpenShop(p, evSubSub);
					}
				}
				else
				{
					SendPacket sendPacket = BuildDialog(evEvent, evSubSub);
					if (sendPacket != null)
					{
						p.Send(sendPacket);
					}
					else
					{
						p.Send(Tools.FromFormat("bb", 20, 8));
					}
				}
				AC32._lastDialog[p.CharID] = DateTime.Now;
			}
			else
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] Recv9 param={1} no eve match -> 20,8\r\n", DateTime.Now.ToString("HH:mm:ss"), b));
				}
				catch
				{
				}
				p.Send(Tools.FromFormat("bb", 20, 8));
				AC32._lastDialog[p.CharID] = DateTime.Now;
			}
		}
	}
}
