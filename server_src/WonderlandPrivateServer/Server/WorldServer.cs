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

		private static int _autoSaveRunning = 0;

		private static readonly TimeSpan AutoSaveInterval = TimeSpan.FromMinutes(5);

		public WorldServer(PluginManager src)
			: base(src)
		{
			mylock = new ManualResetEvent(false);
			QueuedPlayerLogin = new ConcurrentQueue<Player>();
			MapList = new ConcurrentDictionary<ushort, GameMap>();
		}

		private ConcurrentQueue<Player> EnsureLoginQueue()
		{
			if (QueuedPlayerLogin == null)
			{
				Interlocked.CompareExchange(ref QueuedPlayerLogin, new ConcurrentQueue<Player>(), null);
			}
			return QueuedPlayerLogin;
		}

		private ConcurrentDictionary<ushort, GameMap> EnsureWorldMapList()
		{
			return EnsureMapDictionary(ref MapList);
		}

		private static bool IsPlayerDisconnectedSafe(Player p)
		{
			if (p == null)
			{
				return true;
			}
			try
			{
				return p.isDisconnected();
			}
			catch
			{
				return true;
			}
		}

		public void OnLogin(Player client)
		{
			if (IsPlayerDisconnectedSafe(client))
			{
				return;
			}
			EnsureLoginQueue().Enqueue(client);
		}

		public void QueueAssistToolClient(Socket client)
		{
		}

		public void Initialize()
		{
			killFlag = false;
			if (Mainthrd == null || !Mainthrd.IsAlive)
			{
				Mainthrd = new Thread(MainLoop);
				Mainthrd.Name = "World Manager Main Thread";
				Mainthrd.IsBackground = true;
				Mainthrd.Init();
			}
			if (Eventthrd == null || !Eventthrd.IsAlive)
			{
				Eventthrd = new Thread(Eventwrk);
				Eventthrd.Name = "World Manager Event Thread";
				Eventthrd.IsBackground = true;
				Eventthrd.Init();
			}
		}

		public static int SaveAllOnlinePlayersNow()
		{
			if (Interlocked.CompareExchange(ref _autoSaveRunning, 1, 0) != 0)
			{
				return 0;
			}
			int savedCount = 0;
			try
			{
				if (cGlobal.gCharacterDataBase == null)
				{
					return 0;
				}
				List<Player> players = null;
				try
				{
					players = cGlobal.gCharacterDataBase.GetAllOnlinePlayers();
				}
				catch (Exception ex)
				{
					DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "SaveAllOnlinePlayersNow.GetAllOnlinePlayers", "WorldServer.cs", 110));
					return 0;
				}
				if (players == null || players.Count == 0)
				{
					return 0;
				}
				for (int i = 0; i < players.Count; i++)
				{
					Player p = players[i];
					if (p == null || p.CharID == 0 || IsPlayerDisconnectedSafe(p))
					{
						continue;
					}
					try
					{
						cGlobal.gCharacterDataBase.WritePlayer(p.CharID, p);
						savedCount++;
					}
					catch (Exception ex)
					{
						DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "SaveAllOnlinePlayersNow.WritePlayer", "WorldServer.cs", 125));
					}
				}
			}
			finally
			{
				Interlocked.Exchange(ref _autoSaveRunning, 0);
			}
			return savedCount;
		}

		private static void TickOnlinePlayersSittingRegen(DateTime utcNow)
		{
			if (cGlobal.gCharacterDataBase == null)
			{
				return;
			}
			List<Player> players = null;
			try
			{
				players = cGlobal.gCharacterDataBase.GetAllOnlinePlayers();
			}
			catch
			{
				return;
			}
			if (players == null || players.Count == 0)
			{
				return;
			}
			for (int i = 0; i < players.Count; i++)
			{
				Player p = players[i];
				if (p == null || p.CharID == 0 || IsPlayerDisconnectedSafe(p))
				{
					continue;
				}
				try
				{
					p.TickSittingRegen(utcNow);
				}
				catch
				{
				}
			}
		}

		public void Kill()
		{
			killFlag = true;
			SaveAllOnlinePlayersNow();
			StopMapThread();
			if (mylock != null)
			{
				try
				{
					mylock.Set();
				}
				catch
				{
				}
			}
			Thread main = Mainthrd;
			if (main != null && main.IsAlive)
			{
				try
				{
					main.Join(2000);
				}
				catch
				{
				}
			}
			Mainthrd = null;
			Thread ev = Eventthrd;
			if (ev != null && ev.IsAlive)
			{
				try
				{
					ev.Join(2000);
				}
				catch
				{
				}
			}
			Eventthrd = null;
		}

		private void MainLoop()
		{
			do
			{
				ConcurrentQueue<Player> loginQueue = EnsureLoginQueue();
				Player src;
				while (loginQueue.TryDequeue(out src))
				{
					if (IsPlayerDisconnectedSafe(src)) continue;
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
				TickMobWandering();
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
			DateTime nextAutoSaveUtc = DateTime.UtcNow.Add(AutoSaveInterval);
			DateTime nextSitTickUtc = DateTime.UtcNow.AddSeconds(1);
			do
			{
				DateTime nowUtc = DateTime.UtcNow;
				if (nowUtc >= nextSitTickUtc)
				{
					nextSitTickUtc = nowUtc.AddSeconds(1);
					TickOnlinePlayersSittingRegen(nowUtc);
					try
					{
						DailyMallManager.Tick(DateTime.Now);
					}
					catch
					{
					}
				}
				if (nowUtc >= nextAutoSaveUtc)
				{
					nextAutoSaveUtc = nowUtc.Add(AutoSaveInterval);
					SaveAllOnlinePlayersNow();
				}
				Thread.Sleep(120);
			}
			while (!killFlag);
		}

		public bool isOnline(uint Databaseid)
		{
			if (Databaseid == 0 || cGlobal.gCharacterDataBase == null)
			{
				return false;
			}
			try
			{
				Player pl = cGlobal.gCharacterDataBase.GetOnlinePlayer(Databaseid);
				return pl != null && !IsPlayerDisconnectedSafe(pl);
			}
			catch
			{
				return false;
			}
		}

		public void DisconnectPlayer(uint Databaseid)
		{
			if (Databaseid == 0 || cGlobal.gCharacterDataBase == null)
			{
				return;
			}
			Player pl = null;
			try
			{
				pl = cGlobal.gCharacterDataBase.GetOnlinePlayer(Databaseid);
			}
			catch
			{
				return;
			}
			if (pl != null)
			{
				try
				{
					pl.Disconnect();
				}
				catch
				{
				}
			}
		}

		public override GameMap GetMap(ushort ID)
		{
			if (ID == 0)
			{
				return null;
			}
			ConcurrentDictionary<ushort, GameMap> maps = EnsureWorldMapList();
			GameMap existing;
			if (maps.TryGetValue(ID, out existing) && existing != null)
			{
				return existing;
			}
			lock (EnsureMapLock())
			{
				if (maps.TryGetValue(ID, out existing) && existing != null)
				{
					return existing;
				}
				GameMap created = ResolvePluginMap(ID);
				if (created == null)
				{
					created = new GenericMap(ID);
					DebugSystem.Write(DebugItemType.Info_Heavy, "Created Generic Map {0}", ID);
				}
				else
				{
					DebugSystem.Write(DebugItemType.Info_Heavy, "Loaded Map {0}", created.MapID);
				}
				maps[ID] = created;
				return created;
			}
		}

		public override GameMap[] GetMapsSnapshot()
		{
			ConcurrentDictionary<ushort, GameMap> maps = EnsureWorldMapList();
			List<GameMap> snapshot = new List<GameMap>();
			foreach (GameMap map in maps.Values)
			{
				if (map != null)
				{
					snapshot.Add(map);
				}
			}
			return snapshot.ToArray();
		}

		public void Broadcast(SendPacket pkt)
		{
			Broadcast(pkt, null, false);
		}

		public void Broadcast(SendPacket pkt, uint? directTo = null, bool exclude = false)
		{
			if (pkt == null || pkt.Buffer == null || pkt.Buffer.Length == 0)
			{
				return;
			}
			if (cGlobal.gCharacterDataBase == null)
			{
				return;
			}
			if (directTo.HasValue && !exclude)
			{
				if (directTo.Value == 0)
				{
					return;
				}
				Player single = null;
				try
				{
					single = cGlobal.gCharacterDataBase.GetOnlinePlayer(directTo.Value);
				}
				catch
				{
					return;
				}
				if (single != null && !IsPlayerDisconnectedSafe(single))
				{
					try
					{
						single.Send(pkt);
					}
					catch (Exception ex)
					{
						DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "WorldServer.Broadcast", "WorldServer.cs", 0));
					}
				}
				return;
			}
			List<Player> snapshot = null;
			try
			{
				snapshot = cGlobal.gCharacterDataBase.GetAllOnlinePlayers();
			}
			catch
			{
				return;
			}
			if (snapshot == null || snapshot.Count == 0)
			{
				return;
			}
			for (int i = 0; i < snapshot.Count; i++)
			{
				Player target = snapshot[i];
				if (target == null)
				{
					continue;
				}
				if (exclude && directTo.HasValue && target.CharID == directTo.Value)
				{
					continue;
				}
				if (IsPlayerDisconnectedSafe(target))
				{
					continue;
				}
				try
				{
					target.Send(pkt);
				}
				catch (Exception ex)
				{
					DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "WorldServer.Broadcast", "WorldServer.cs", 0));
				}
			}
		}

		public void CommenceLogin(Player src)
		{
			if (src == null || IsPlayerDisconnectedSafe(src)) return;
			if (src.Flags != null) src.Flags.Add(PlayerFlag.Logging_into_Map);
			src.Send(Tools.FromFormat("bb", 20, 8));
			src.Send(Tools.FromFormat("bbWb", 24, 5, (ushort)183, (byte)0));
			src.Send(Tools.FromFormat("bbWb", 24, 5, (ushort)53, (byte)0));
			src.Send(Tools.FromFormat("bbWb", 24, 5, (ushort)52, (byte)0));
			src.Send(Tools.FromFormat("bbWb", 24, 5, (ushort)54, (byte)0));
			src.Send(Tools.FromFormat("bbbswb", 70, 1, 23, "Something", 194, 0));
			src.Send(Tools.FromFormat("bbb", 20, 33, 0));
			src.Send(Tools.FromFormat("bbb", 14, 13, 3));
			src.Send(AC75.CatalogPacket());
			src.Send(Tools.FromFormat("bbb", 75, 7, 1));
			int im = (src.UserAcc != null) ? src.UserAcc.IM : 0;
			src.Send(AC75.BalancePacket(3, im));
			src.Send(AC75.BalancePacket(9, im));
			src.Send(Tools.FromFormat("bbw", 75, 8, (ushort)Math.Min((int)ushort.MaxValue, Math.Max(0, im))));
			SendPacket src2 = new SendPacket(new byte[45]
			{
				244, 68, 41, 0, 104, 1, 1, 0, 12, 44,
				137, 1, 45, 137, 1, 25, 134, 1, 24, 134,
				1, 22, 134, 1, 23, 134, 1, 76, 133, 1,
				99, 133, 1, 100, 133, 1, 41, 133, 1, 91,
				133, 1, 88, 133, 1
			});
			src.Send(src2);
			if (cGlobal.gCharacterDataBase != null) cGlobal.gCharacterDataBase.FlushAndReplaceOnline(src, CleanupEvictedPlayer);
			if (cGlobal.gGameDataBase != null) cGlobal.gGameDataBase.LoadFinalData(src);
			if (Player.OnCharStatesLoaded == null && src != null && src.CharID > 0)
			{
				MallBoxHelper.ReloadPlayerStateFromDb(src.CharID);
				AC40.ReloadPlayerStateFromDb(src.CharID);
			}
			if (src.SkillCount == 0 && DataFiles.SkillDatLoader.Loaded)
			{
				ushort[] starters = DataFiles.SkillDatLoader.GetStarterSkills(src.Element);
				if (starters != null)
				{
					for (int si = 0; si < starters.Length; si++)
					{
						src.SetSkill(starters[si], 1, false);
					}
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
			if (src.Inv != null)
			{
				byte[] ac23_5 = src.Inv.GetAC23_5();
				if (ac23_5 != null) src.Send(new SendPacket(ac23_5));
			}
			if (src._23_11Data != null) src.Send(new SendPacket(src._23_11Data));
			src.Send8_1(false);
			src.Send(Tools.FromFormat("bbd", 26, 4, src.Gold));
			try { AC29.SendBankBalance(src); } catch { }
			if (src.Settings != null) src.Send(new SendPacket(src.Settings.ToArray()));
			GameMap gameMap = null;
			if ((gameMap = GetMap(src.LoginMap)) == null)
			{
				Exception ex = new Exception("Map " + src.LoginMap + " not found for player");
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "CommenceLogin", "d:\\Wonderland-Private-Server-Develop\\Src\\Server\\WorldServer.cs", 556));
				try { src.Disconnect(); } catch { }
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
			// AC 5, 13 hotbar states are already sent as enabled (1) by GenericMap.SendMapInfo during Teleport.
			for (byte b = 1; b < 11; b++)
			{
				src.Send(Tools.FromFormat("bbbw", 5, 24, b, 0));
			}
			src.Send(Tools.FromFormat("bbbw", 23, 162, 2, 0));
			src.Send(Tools.FromFormat("bbd", 26, 10, 0));
			src.Send(Tools.FromFormat("bbw", 23, 204, 1));
			if (src.Inv != null)
			{
				src.Inv.SendCanisterSyncOnLogin();
			}
			else
			{
				src.Send(Tools.FromFormat("bbbbd", 23, 208, 2, 3, 0));
				src.Send(Tools.FromFormat("bbbbd", 23, 208, 2, 4, 0));
			}
			src.Send(Tools.FromFormat("bb", 1, 11));
			src.Send(Tools.FromFormat("bbbbbb", 15, 19, 4, 6, 9, 94));
			src.Send(new SendPacket(new byte[23]
			{
				244, 68, 19, 0, 54, 89, 2, 2, 90, 2,
				1, 91, 2, 1, 189, 2, 2, 190, 2, 1,
				191, 2, 1
			}));
			// AC 40,1 hotbar restore MUST be sent after skills (5,3), pets, inventory (23,5), and equipment (23,11).
			try { AC40.SendHotkeysOnLogin(src); } catch { }
			src.Send(Tools.FromFormat("bbdddd", 35, 4, (uint)Math.Max(0, im), 0u, 0u, 0u));
			src.Send(Tools.FromFormat("bbbbbb", 90, 1, 0, 2, 2, 3));
			src.Send(Tools.FromFormat("bb", 5, 4));
			if (src.Flags != null) src.Flags.Add(PlayerFlag.InMap);
			try { AC14.SendFriendListOnLogin(src); } catch { }
			try { AC14.NotifyOnlineStatus(src, true); } catch { }
		}

		private void OnPlayerDisconnected(Player p)
		{
			if (p != null)
			{
				try
				{
					p.Disconnected -= OnPlayerDisconnected;
				}
				catch
				{
				}
			}
			CleanupDisconnectedPlayer(p);
		}

		static WorldServer()
		{
			DataBase.CharacterDataBase.OnSessionEvicted = CleanupEvictedPlayer;
		}

		public static void CleanupEvictedPlayer(Player p)
		{
			CleanupPlayerSession(p, false, false);
		}

		public static void CleanupPlayerSession(Player p, bool notifyOffline, bool callOnCharacterLeave)
		{
			if (p == null) return;
			uint charId = p.CharID;
			try { if (charId > 0) QuestEventEngine.ClearPlayerState(charId); } catch { }
			try { if (charId > 0) BattleManager.ForceClear(charId); } catch { }
			try { if (charId > 0) BattleManager.CleanupPlayer(charId); } catch { }
			try { if (charId > 0) AC20.CleanupPlayer(charId); } catch { }
			try { if (charId > 0) AC23.CleanupPlayer(charId); } catch { }
			try { if (charId > 0) MallBoxHelper.ClearPlayerState(charId); } catch { }
			try { if (charId > 0) FishingManager.ClearPlayer(charId); } catch { }
			try { if (charId > 0) RemoteControlManager.ClearPlayer(charId); } catch { }
			try { if (charId > 0) AC31.CleanupPlayer(charId); } catch { }
			try { if (charId > 0) AC32.CleanupPlayer(charId); } catch { }
			try { if (charId > 0) AC40.CleanupPlayer(charId); } catch { }
			try { if (charId > 0) AC57.ClearActiveMiniGame(charId); } catch { }
			try { if (charId > 0) AC71.ClearFlipCardSession(charId); } catch { }
			try { if (charId > 0) AC80.CleanupPlayer(charId); } catch { }
			try { if (charId > 0) PartyManager.OnPlayerDisconnect(charId); } catch { }
			try { if (charId > 0) TradeManager.OnPlayerDisconnect(charId); } catch { }
			try { if (p.Tent != null) p.Tent.Close(); } catch { }
			if (notifyOffline)
			{
				try { AC14.NotifyOnlineStatus(p, false); } catch { }
			}
			try
			{
				GameMap gm = p.CurMap as GameMap;
				if (gm != null) gm.RemovePlayer(p);
			}
			catch { }
			if (callOnCharacterLeave)
			{
				try { if (cGlobal.gCharacterDataBase != null) cGlobal.gCharacterDataBase.OnCharacterLeave(p); } catch { }
			}
		}

		public static void CleanupDisconnectedPlayer(Player p)
		{
			if (p == null) return;
			uint charId = p.CharID;
			Player currentOnline = (cGlobal.gCharacterDataBase != null && charId > 0)
				? cGlobal.gCharacterDataBase.GetOnlinePlayer(charId)
				: null;
			if (currentOnline != null && !object.ReferenceEquals(currentOnline, p))
			{
				// Evicted old connection: never touch charId-keyed managers or broadcast offline for the new session
				try { if (p.Tent != null) p.Tent.Close(); } catch { }
				try
				{
					GameMap gm = p.CurMap as GameMap;
					if (gm != null) gm.RemovePlayer(p);
				}
				catch { }
				return;
			}
			CleanupPlayerSession(p, true, true);
		}
	}
}
