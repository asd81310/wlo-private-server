using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net.Sockets;
using System.Threading;
using Game;
using Game.Maps;
using Network;
using Plugin;
using Wonderland_Private_Server.ActionCodes;

namespace Server
{
	public class WorldServer : MapSystem, WorldServerHost, MapHost
	{
		private Thread Mainthrd;

		private Thread Eventthrd;

		private volatile bool killFlag;

		private readonly ManualResetEvent mylock;

		private ConcurrentQueue<Player> QueuedPlayerLogin;

		private new ConcurrentDictionary<ushort, GameMap> MapList;

		public WorldServer(PluginManager src)
			: base(src)
		{
			mylock = new ManualResetEvent(false);
			QueuedPlayerLogin = new ConcurrentQueue<Player>();
			MapList = new ConcurrentDictionary<ushort, GameMap>();
		}

		public void OnLogin(Player client)
		{
			QueuedPlayerLogin.Enqueue(client);
		}

		public void QueueAssistToolClient(Socket client)
		{
		}

		public void Initialize()
		{
			killFlag = false;
			Mainthrd = new Thread(MainLoop);
			Mainthrd.Name = "World Manager Main Thread";
			Mainthrd.Init();
			Eventthrd = new Thread(Eventwrk);
			Eventthrd.Name = "World Manager Event Thread";
			Eventthrd.Init();
		}

		public void Kill()
		{
			killFlag = true;
			mylock.Set();
			while (Mainthrd != null && Mainthrd.IsAlive)
			{
				Thread.Sleep(1);
			}
			Mainthrd = null;
			while (Eventthrd != null && Eventthrd.IsAlive)
			{
				Thread.Sleep(1);
			}
			Eventthrd = null;
		}

		private void MainLoop()
		{
			do
			{
				Player src;
				while (QueuedPlayerLogin.TryDequeue(out src))
				{
					if (src == null || src.isDisconnected()) continue;
					try
					{
						CommenceLogin(src);
					}
					catch (Exception ex)
					{
						DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "CommenceLogin", "WorldServer.cs", 80));
					}
				}
				try
				{
					BattleManager.TickAll();
				}
				catch (Exception ex)
				{
					DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "BattleManager.TickAll", "WorldServer.cs", 88));
				}
				foreach (KeyValuePair<ushort, GameMap> kv in MapList)
				{
					GenericMap gen = kv.Value as GenericMap;
					if (gen != null)
					{
						try
						{
							gen.TickMobWandering();
						}
						catch (Exception ex)
						{
							DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "TickMobWandering", "WorldServer.cs", 98));
						}
					}
				}
				Thread.Sleep(2);
			}
			while (!killFlag);
		}

		private void Mapwrk()
		{
			do
			{
				Thread.Sleep(2);
			}
			while (!killFlag);
		}

		private void Eventwrk()
		{
			do
			{
				Thread.Sleep(120);
			}
			while (!killFlag);
		}

		public bool isOnline(uint Databaseid)
		{
			return cGlobal.gCharacterDataBase != null && cGlobal.gCharacterDataBase.GetOnlinePlayer(Databaseid) != null;
		}

		public void DisconnectPlayer(uint Databaseid)
		{
			Player pl = cGlobal.gCharacterDataBase != null ? cGlobal.gCharacterDataBase.GetOnlinePlayer(Databaseid) : null;
			if (pl != null) pl.Disconnect();
		}

		public new GameMap GetMap(ushort ID)
		{
			GameMap existing;
			if (MapList.TryGetValue(ID, out existing))
			{
				return existing;
			}
			GameMap created = base.GetMap(ID);
			if (created == null)
			{
				created = new GenericMap(ID);
				DebugSystem.Write(DebugItemType.Info_Heavy, "Created Generic Map {0}", ID);
			}
			else
			{
				DebugSystem.Write(DebugItemType.Info_Heavy, "Loaded Map {0}", created.MapID);
			}
			return MapList.GetOrAdd(ID, created);
		}

		public void Broadcast(SendPacket pkt)
		{
		}

		public void Broadcast(SendPacket pkt, uint? directTo = null, bool exclude = false)
		{
		}

		public void CommenceLogin(Player src)
		{
			if (src == null) return;
			src.Flags.Add(PlayerFlag.Logging_into_Map);
			src.Send(Tools.FromFormat("bb", 20, 8));
			src.Send(Tools.FromFormat("bbWb", 24, 5, (ushort)183, (byte)0));
			src.Send(Tools.FromFormat("bbWb", 24, 5, (ushort)53, (byte)0));
			src.Send(Tools.FromFormat("bbWb", 24, 5, (ushort)52, (byte)0));
			src.Send(Tools.FromFormat("bbWb", 24, 5, (ushort)54, (byte)0));
			src.Send(Tools.FromFormat("bbbswb", 70, 1, 23, "Something", 194, 0));
			src.Send(Tools.FromFormat("bbb", 20, 33, 0));
			src.Send8_1();
			src.Send(Tools.FromFormat("bbb", 14, 13, 3));
			src.Send(AC75.CatalogPacket());
			src.Send(Tools.FromFormat("bbb", 75, 7, 1));
			int im = (src.UserAcc != null) ? src.UserAcc.IM : 0;
			src.Send(AC75.BalancePacket(3, im));
			src.Send(AC75.BalancePacket(9, im));
			src.Send(Tools.FromFormat("bbw", 75, 8, 0));
			SendPacket src2 = new SendPacket(new byte[45]
			{
				244, 68, 41, 0, 104, 1, 1, 0, 12, 44,
				137, 1, 45, 137, 1, 25, 134, 1, 24, 134,
				1, 22, 134, 1, 23, 134, 1, 76, 133, 1,
				99, 133, 1, 100, 133, 1, 41, 133, 1, 91,
				133, 1, 88, 133, 1
			});
			src.Send(src2);
			if (cGlobal.gCharacterDataBase != null) cGlobal.gCharacterDataBase.FlushAndReplaceOnline(src);
			if (cGlobal.gGameDataBase != null) cGlobal.gGameDataBase.LoadFinalData(src);
			if (src.SkillCount == 0 && DataFiles.SkillDatLoader.Loaded)
			{
				ushort[] starters = DataFiles.SkillDatLoader.GetStarterSkills(src.Element);
				for (int si = 0; si < starters.Length; si++)
				{
					src.SetSkill(starters[si], 1, false);
				}
			}
			src.SendCharacterData();
			if (cGlobal.gCharacterDataBase != null)
			{
				cGlobal.gCharacterDataBase.SendOnlineCharacters(src);
				cGlobal.gCharacterDataBase.OnCharacterJoin(src);
			}
			src.Disconnected -= OnPlayerDisconnected;
			src.Disconnected += OnPlayerDisconnected;
			src.Send_5_3();
			PetHelper.HydrateLoadedPets(src);
			src.SendAllPetsOnLogin();
			MissionHelper.SendAllMissionsOnLogin(src);
			src.Send(new SendPacket(src.Inv.GetAC23_5()));
			src.Send(new SendPacket(src._23_11Data));
			src.Send(Tools.FromFormat("bbd", 26, 4, src.Gold));
			try { AC29.SendBankBalance(src); } catch { }
			if (src.Settings != null) src.Send(new SendPacket(src.Settings.ToArray()));
			GameMap gameMap = null;
			if ((gameMap = GetMap(src.LoginMap)) == null)
			{
				Exception ex = new Exception("Map " + src.LoginMap + " not found for player");
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "CommenceLogin", "d:\\Wonderland-Private-Server-Develop\\Src\\Server\\WorldServer.cs", 556));
				src.Disconnect();
				throw ex;
			}
			gameMap.Teleport(TeleportType.Login, src, 0, new WarpData
			{
				DstMap = src.LoginMap,
				DstX_Axis = src.CurX,
				DstY_Axis = src.CurY
			});
			src.Send(Tools.FromFormat("bbb", 5, 15, 0));
			src.Send(Tools.FromFormat("bbw", 62, 53, 2));
			src.Send(Tools.FromFormat("bbb", 5, 21, src.Slot));
			src.Send(Tools.FromFormat("bbb", 5, 14, 2));
			src.Send(Tools.FromFormat("bbb", 5, 16, 0));
			SendPacket t23 = new SendPacket(17652);
			t23.Pack8(23); t23.Pack8(140); t23.Pack8(3); t23.PackDouble(DateTime.Now.ToOADate());
			src.Send(t23);
			SendPacket t25 = new SendPacket(17652);
			t25.Pack8(25); t25.Pack8(44); t25.Pack8(2); t25.PackDouble(DateTime.Now.ToOADate());
			src.Send(t25);
			src.Send(Tools.FromFormat("bbb", 23, 160, 3));
			src.Send(Tools.FromFormat("bbb", 75, 7, 1));
			src.Send(Tools.FromFormat("bbb", 69, 1, 71));
			src.Send(Tools.FromFormat("bbb", 20, 60, 1));
			src.Send(new SendPacket(new byte[17]
			{
				244, 68, 13, 0, 66, 1, 1, 12, 43, 0,
				0, 0, 0, 0, 0, 0, 0
			}));
			for (byte b = 1; b < 11; b++)
			{
				src.Send(Tools.FromFormat("bbbw", 5, 13, b, 0));
			}
			for (byte b = 1; b < 11; b++)
			{
				src.Send(Tools.FromFormat("bbbw", 5, 24, b, 0));
			}
			src.Send(Tools.FromFormat("bbbw", 23, 162, 2, 0));
			src.Send(Tools.FromFormat("bbd", 26, 10, 0));
			src.Send(Tools.FromFormat("bbw", 23, 204, 1));
			src.Send(Tools.FromFormat("bbbbd", 23, 208, 2, 3, 0));
			src.Send(Tools.FromFormat("bbbbd", 23, 208, 2, 4, 0));
			src.Send(Tools.FromFormat("bb", 1, 11));
			src.Send(Tools.FromFormat("bbbbbb", 15, 19, 4, 6, 9, 94));
			src.Send(new SendPacket(new byte[23]
			{
				244, 68, 19, 0, 54, 89, 2, 2, 90, 2,
				1, 91, 2, 1, 189, 2, 2, 190, 2, 1,
				191, 2, 1
			}));
			src.Send(Tools.FromFormat("bbdddd", 35, 4, 0, 0, 0, 0));
			src.Send(Tools.FromFormat("bbbbbb", 90, 1, 0, 2, 2, 3));
			src.Send(Tools.FromFormat("bb", 5, 4));
			src.Flags.Add(PlayerFlag.InMap);
			try { AC14.SendFriendListOnLogin(src); } catch { }
			try { AC14.NotifyOnlineStatus(src, true); } catch { }
		}

		private void OnPlayerDisconnected(Player p)
		{
			CleanupDisconnectedPlayer(p);
		}

		public static void CleanupDisconnectedPlayer(Player p)
		{
			if (p == null) return;
			uint charId = p.CharID;
			try { if (charId > 0) QuestEventEngine.ClearPlayerState(charId); } catch { }
			try { if (charId > 0) BattleManager.ForceClear(charId); } catch { }
			try { if (charId > 0) BattleManager.CleanupPlayer(charId); } catch { }
			try { if (charId > 0) AC20.CleanupPlayer(charId); } catch { }
			try { if (charId > 0) AC23.CleanupPlayer(charId); } catch { }
			try { if (charId > 0) AC31.CleanupPlayer(charId); } catch { }
			try { if (charId > 0) AC32.CleanupPlayer(charId); } catch { }
			try { if (charId > 0) PartyManager.OnPlayerDisconnect(charId); } catch { }
			try { if (charId > 0) TradeManager.OnPlayerDisconnect(charId); } catch { }
			try { if (p.Tent != null) p.Tent.Close(); } catch { }
			try { AC14.NotifyOnlineStatus(p, false); } catch { }
			try
			{
				GameMap gm = p.CurMap as GameMap;
				if (gm != null) gm.RemovePlayer(p);
			}
			catch { }
			try { if (cGlobal.gCharacterDataBase != null) cGlobal.gCharacterDataBase.OnCharacterLeave(p); } catch { }
		}
	}
}
