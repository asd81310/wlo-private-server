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

		public static void CleanupPlayer(uint charId)
		{
			if (charId == 0) return;
			int dClick;
			_lastClick.TryRemove(charId, out dClick);
			byte dKind;
			_lastShopKind.TryRemove(charId, out dKind);
			ushort dGroup;
			_lastShopGroupId.TryRemove(charId, out dGroup);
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
			if (p.CurMap is Game.Code.Tent)
			{
				((Game.Code.Tent)p.CurMap).Exit(p);
				AC23._lastTeleport[p.CharID] = DateTime.Now;
				return;
			}
			ushort curMapId = (ushort)p.CurMap.MapID;
			EvNpc door = EveEventLoader.GetDoor(curMapId, num);
			if (door != null && door.ev != null && door.ev.Count > 0)
			{
				if (!QuestEventEngine.StartNpcInteraction(p, curMapId, num, door))
				{
					p.Send(Tools.FromFormat("bb", 20, 8));
				}
			}
			else if (num <= 255 && p.CurMap is GameMap && ((GameMap)p.CurMap).HasPortal((byte)num))
			{
				if (p.CurMap.Teleport(TeleportType.Regular, p, (byte)num))
				{
					AC23._lastTeleport[p.CharID] = DateTime.Now;
				}
			}
			else
			{
				p.Send(Tools.FromFormat("bb", 20, 8));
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
				p.Send(Tools.FromFormat("bb", 20, 8));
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
			if (npc == null || npc.ev.Count == 0)
			{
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
			QuestEventEngine.StartNpcInteraction(p, num2, num, npc);
		}

		internal static void StartEventBattle(Player p, ushort mapId, EvNpc npc, Action<Player, bool> onFinished = null)
		{
			StartEventBattle(p, mapId, npc, 0, onFinished);
		}

		internal static void StartEventBattle(Player p, ushort mapId, EvNpc npc, ushort battleGroupId, Action<Player, bool> onFinished = null)
		{
			p.Send(Tools.FromFormat("bb", 20, 8));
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
			SendPacket sendPacket = new SendPacket(17652);
			sendPacket.Pack8(20);
			sendPacket.Pack32(1u);
			sendPacket.Pack8(ss.subsubIndex);
			switch (ss.dialogPtr)
			{
			case 1:
				sendPacket.Pack8((ss.d1 == 4 && ss.d2 > 0) ? (byte)6 : (byte)ss.d3);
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
			if (QuestEventEngine.OnDialogNext(p))
			{
				return;
			}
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
				p.Flags.Remove(PlayerFlag.Warping);
				p.Flags.Add(PlayerFlag.InMap);
				p.Send(Tools.FromFormat("bb", 5, 4));
			}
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
			case 6:
				// Confirmed via eve.Emg (12062 ev=4 sub=2 d1=4 item storage, sub=3 d1=6 pet storage)
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] OpenShop d1=6 keeper -> pet storage open (AC31.SendPetStorageOpen)\r\n", DateTime.Now.ToString("HH:mm:ss")));
				}
				catch
				{
				}
				AC31.SendPetStorageOpen(p);
				return;
			case 7:
			{
				// Inn rest / full HP & SP recovery using verified packets (AC 8,1 + AC 8,2 + AC 20,8)
				p.FillHP();
				p.FillSP();
				p.Send8_1(false);
				List<PetData> pets = p.GetPetsSnapshot();
				for (int i = 0; i < pets.Count; i++)
				{
					PetData pet = pets[i];
					if (pet != null)
					{
						pet.CurHP = pet.FullHP;
						pet.CurSP = pet.FullSP;
						p.SendPetAllStats(pet);
					}
				}
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] OpenShop d1=7 inn rest -> full HP/SP restore (pets={1}) + 20,8\r\n", DateTime.Now.ToString("HH:mm:ss"), pets.Count));
				}
				catch
				{
				}
				p.Send(Tools.FromFormat("bb", 20, 8));
				return;
			}
			case 9:
				// Confirmed via eve.Emg (12000 ev=55 / 12062 ev=5 / 11072 ev=8 -> Gold Bank)
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] OpenShop d1=9 banker -> gold bank open (AC29.SendBankOpen)\r\n", DateTime.Now.ToString("HH:mm:ss")));
				}
				catch
				{
				}
				AC29.SendBankOpen(p);
				return;
			case 5:
			case 10:
			case 27:
			{
				// Unconfirmed windows stay safely unlocked with AC 20,8:
				// - d1=5: paired with d1=7 inn rest (12000 ev=30 sub=4) / 12062 ev=3 / 11072 ev=7; exact UI unconfirmed.
				// - d1=10: job rebirth window (AC31 ruled out as pet storage; AC20 RECV / AC43..45 pending).
				// - d1=27: pet rebirth window (AC19,7 and AC15 sub 25..28 ruled out as UI openers; AC20 RECV pending).
				string pendingDesc;
				switch (ss.d1)
				{
				case 5: pendingDesc = "inn/utility paired window (eve text & UI packet pending)"; break;
				case 10: pendingDesc = "job rebirth window (AC31 ruled out; AC20 RECV / AC43..45 pending)"; break;
				case 27: pendingDesc = "pet rebirth window (AC19,7 & AC15 sub 25..28 ruled out; AC20 RECV pending)"; break;
				default: pendingDesc = "unknown"; break;
				}
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] OpenShop d1={1} ({2}) -> 20,8\r\n", DateTime.Now.ToString("HH:mm:ss"), ss.d1, pendingDesc));
				}
				catch
				{
				}
				p.Send(Tools.FromFormat("bb", 20, 8));
				return;
			}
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
			if (p.CurMap is Game.Code.Tent)
			{
				((Game.Code.Tent)p.CurMap).Exit(p);
				AC23._lastTeleport[p.CharID] = DateTime.Now;
				return;
			}
			if (!QuestEventEngine.OnMenuChoice(p, b))
			{
				p.Send(Tools.FromFormat("bb", 20, 8));
				AC32._lastDialog[p.CharID] = DateTime.Now;
			}
		}
	}
}
