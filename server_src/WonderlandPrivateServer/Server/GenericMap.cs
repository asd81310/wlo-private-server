using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Game;
using Game.Maps;
using Network;
using RCLibrary.Core.Networking;

namespace Server
{
	public class GenericMap : GameMap, IMap
	{
		private readonly uint _mapID;
		private readonly object _mapSync = new object();
		private DateTime _nextWander = DateTime.MinValue;
		private readonly Random _wanderRng = new Random();
		private List<EvNpc> _battleMobs;
		private readonly Dictionary<ushort, int[]> _mobCurPos = new Dictionary<ushort, int[]>();
		private readonly Dictionary<ushort, DateTime> _mobAggroCooldown = new Dictionary<ushort, DateTime>();
		private static readonly ConcurrentDictionary<ushort, List<EvNpc>> _roamingWildMobCache = new ConcurrentDictionary<ushort, List<EvNpc>>();

		public static List<EvNpc> GetRoamingWildMobs(ushort mapId)
		{
			return _roamingWildMobCache.GetOrAdd(mapId, delegate(ushort mid)
			{
				List<EvNpc> list = new List<EvNpc>();
				EvMap evMap = EveEventLoader.GetMap(mid);
				if (evMap != null && evMap.npcs != null)
				{
					foreach (EvNpc npc in evMap.npcs.Values)
					{
						if (IsRoamingWildMob(mid, npc))
						{
							list.Add(npc);
						}
					}
				}
				return list;
			});
		}

		public static bool HasWildMobs(ushort mapId)
		{
			List<EvNpc> mobs = GetRoamingWildMobs(mapId);
			return mobs != null && mobs.Count > 0;
		}

		public override uint MapID
		{
			get
			{
				return _mapID;
			}
		}

		public override string MapName
		{
			get
			{
				return "Map " + _mapID;
			}
		}

		public GenericMap(ushort mapID)
		{
			_mapID = mapID;
			m_mapid = mapID;
		}

		private static bool IsPlayerOffline(Player p)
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

		private static HashSet<uint> CollectTargetIds(object[] targets)
		{
			if (targets == null || targets.Length == 0)
			{
				return null;
			}
			HashSet<uint> ids = new HashSet<uint>();
			for (int i = 0; i < targets.Length; i++)
			{
				object item = targets[i];
				if (item == null)
				{
					continue;
				}
				Player pl = item as Player;
				if (pl != null)
				{
					ids.Add(pl.CharID);
					continue;
				}
				try
				{
					ids.Add(Convert.ToUInt32(item));
				}
				catch
				{
				}
			}
			return ids;
		}

		public override void Warp_In(TeleportType teletype, Player src, WarpData from = null, byte portalID = 0)
		{
			if (IsPlayerOffline(src))
			{
				return;
			}
			base.Warp_In(teletype, src, from, portalID);
		}

		public override void Warp_Out(byte portalID, Player src, WarpData To, bool toTent = false)
		{
			if (src == null)
			{
				return;
			}
			if (To == null)
			{
				RemovePlayer(src);
				return;
			}
			base.Warp_Out(portalID, src, To, toTent);
		}

		public new void RemovePlayer(Player src)
		{
			if (src == null)
			{
				return;
			}
			base.RemovePlayer(src);
		}

		public override void Broadcast(SendPacket pkt)
		{
			base.Broadcast(pkt, "ALL");
		}

		public override void Broadcast(SendPacket pkt, string parameter, params object[] To)
		{
			if (pkt == null || string.IsNullOrEmpty(parameter))
			{
				return;
			}
			Player[] snapshot = GetPlayersSnapshot();
			if (snapshot == null || snapshot.Length == 0)
			{
				return;
			}
			switch (parameter)
			{
			case "ALL":
				for (int i = 0; i < snapshot.Length; i++)
				{
					Player c = snapshot[i];
					if (IsPlayerOffline(c))
					{
						continue;
					}
					try
					{
						c.Send(pkt);
					}
					catch
					{
					}
				}
				break;
			case "Ex":
			{
				HashSet<uint> excluded = CollectTargetIds(To);
				for (int i = 0; i < snapshot.Length; i++)
				{
					Player c = snapshot[i];
					if (IsPlayerOffline(c))
					{
						continue;
					}
					if (excluded != null && excluded.Contains(c.CharID))
					{
						continue;
					}
					try
					{
						c.Send(pkt);
					}
					catch
					{
					}
				}
				break;
			}
			case "To":
			{
				HashSet<uint> targets = CollectTargetIds(To);
				if (targets == null || targets.Count == 0)
				{
					return;
				}
				for (int i = 0; i < snapshot.Length; i++)
				{
					Player c = snapshot[i];
					if (IsPlayerOffline(c))
					{
						continue;
					}
					if (!targets.Contains(c.CharID))
					{
						continue;
					}
					try
					{
						c.Send(pkt);
					}
					catch
					{
					}
				}
				break;
			}
			}
		}

		protected override void SendMapInfo(Player t, bool login = false)
		{
			if (IsPlayerOffline(t))
			{
				return;
			}
			base.SendMapInfo(t, login);
			for (byte b = 1; b <= 10; b++)
			{
				t.Send(Tools.FromFormat("bbbw", 5, 13, b, 1));
			}
			QuestEventEngine.SendInitialPropStates(t, (ushort)_mapID);
			QuestEventEngine.ApplyPreEvents(t, (ushort)_mapID);
		}

		protected override void SendMapObjects(PacketBuilder tmp)
		{
			if (tmp == null)
			{
				return;
			}
			List<EvGroundItem> groundItems = EveEventLoader.GetGroundItems((ushort)_mapID);
			if (groundItems == null || groundItems.Count == 0)
			{
				return;
			}
			SendPacket sendPacket = new SendPacket(17652);
			sendPacket.Pack8(23);
			sendPacket.Pack8(4);
			bool hasVisible = false;
			for (int i = 0; i < groundItems.Count; i++)
			{
				EvGroundItem item = groundItems[i];
				if (item == null)
				{
					continue;
				}
				ushort num = (ushort)((item.clickId < 256) ? item.clickId : 0);
				if (num != 0 && !Wonderland_Private_Server.ActionCodes.AC23.IsGroundItemHidden((ushort)_mapID, item.clickId))
				{
					sendPacket.Pack8(3);
					sendPacket.Pack16(num);
					sendPacket.Pack32(item.itemID);
					sendPacket.Pack16((ushort)item.x);
					sendPacket.Pack16((ushort)item.y);
					sendPacket.Pack32(0u);
					hasVisible = true;
				}
			}
			if (hasVisible)
			{
				tmp.Add(sendPacket);
			}
		}

		public override bool HasPortal(byte portalID)
		{
			if (portalID == 0)
			{
				return false;
			}
			return base.HasPortal(portalID) || EveWarpLoader.GetWarp((ushort)_mapID, portalID) != null;
		}

		public override bool Teleport(TeleportType teletype, Player sender, byte portalID = 0, WarpData warp = null)
		{
			if (IsPlayerOffline(sender))
			{
				return false;
			}
			switch (teletype)
			{
			case TeleportType.Login:
				Warp_In(TeleportType.Login, sender, new WarpData
				{
					DstMap = (ushort)_mapID,
					DstX_Axis = sender.CurX,
					DstY_Axis = sender.CurY
				}, 0);
				return true;
			case TeleportType.Tent:
				return base.Teleport(teletype, sender, portalID, warp);
			default:
				if (teletype != TeleportType.CmD)
				{
					return false;
				}
				break;
			case TeleportType.Regular:
				break;
			}
			WarpData warpData = (teletype == TeleportType.CmD && warp != null)
				? warp
				: EveWarpLoader.GetWarp((ushort)_mapID, portalID);
			if (warpData == null && warp != null)
			{
				warpData = warp;
			}
			if (warpData == null || warpData.DstMap == 0)
			{
				AbortTeleport(sender);
				return false;
			}
			GameMap map = (cGlobal.gWorld != null) ? cGlobal.gWorld.GetMap(warpData.DstMap) : null;
			if (map == null)
			{
				AbortTeleport(sender);
				return false;
			}
			sender.Send(Tools.FromFormat("bb", 20, 7));
			SendTransition(sender, 32);
			SendTransition(sender, 112);
			SendTransition(sender, 132);
			if (sender.Flags != null)
			{
				sender.Flags.Add(PlayerFlag.Warping);
			}
			Warp_Out(portalID, sender, warpData);
			map.Warp_In(TeleportType.Regular, sender, warpData, portalID);
			if (teletype != TeleportType.Login && sender != null && sender.CurMap != null && OnLeaderWarped != null)
			{
				try
				{
					OnLeaderWarped(sender, (ushort)sender.CurMap.MapID, sender.CurX, sender.CurY);
				}
				catch
				{
				}
			}
			return true;
		}

		public static bool IsRoamingWildMob(ushort mapId, EvNpc npc)
		{
			if (npc == null || npc.ev == null || npc.ev.Count == 0) return false;
			if (npc.bType != 5) return false;
			if (npc.moveType != 4 && npc.moveType != 5) return false;
			if (npc.walkRangeX == 0 && npc.walkRangeY == 0) return false;
			foreach (byte evId in npc.ev)
			{
				EvEvent ev = EveEventLoader.GetEvent(mapId, evId);
				if (ev == null || ev.subs == null) continue;
				foreach (EvSub sub in ev.subs)
				{
					if (sub.items == null) continue;
					foreach (EvSubSub ss in sub.items)
					{
						if (ss.dialogPtr == 4) return true;
					}
				}
			}
			return false;
		}

		public void TickMobWandering()
		{
			Wonderland_Private_Server.ActionCodes.AC23.TickGroundRespawns(this);
			List<SendPacket> movePackets = null;
			List<KeyValuePair<Player, EvNpc>> aggroTriggers = null;
			DateTime nowUtc = DateTime.UtcNow;
			lock (_mapSync)
			{
				if (DateTime.Now < _nextWander) return;
				_nextWander = DateTime.Now.AddMilliseconds(_wanderRng.Next(1800, 2600));

				Player[] players = GetPlayersSnapshot();
				if (players == null || players.Length == 0) return;

				if (_battleMobs == null)
				{
					_battleMobs = GetRoamingWildMobs((ushort)_mapID);
				}

				if (_battleMobs.Count == 0) return;

				// Prefer mobs near active non-battle players on this map (within 700px)
				List<EvNpc> candidates = new List<EvNpc>();
				for (int i = 0; i < _battleMobs.Count; i++)
				{
					EvNpc m = _battleMobs[i];
					for (int j = 0; j < players.Length; j++)
					{
						Player pl = players[j];
						if (IsPlayerOffline(pl) || BattleManager.IsInBattle(pl.CharID)) continue;
						if (Math.Abs((int)m.x - (int)pl.CurX) <= 700 && Math.Abs((int)m.y - (int)pl.CurY) <= 700)
						{
							candidates.Add(m);
							break;
						}
					}
				}
				if (candidates.Count == 0) return;

				HashSet<ushort> moved = new HashSet<ushort>();
				HashSet<uint> aggroedPlayers = new HashSet<uint>();
				movePackets = new List<SendPacket>();

				// Phase 1: Aggressive chase & contact aggro toward nearby eligible players
				for (int i = 0; i < candidates.Count; i++)
				{
					EvNpc mob = candidates[i];
					DateTime cdUntil;
					if (_mobAggroCooldown.TryGetValue(mob.clickId, out cdUntil) && nowUtc < cdUntil)
					{
						continue;
					}
					int[] curPos;
					if (!_mobCurPos.TryGetValue(mob.clickId, out curPos) || curPos == null || curPos.Length < 2)
					{
						curPos = new int[] { (int)mob.x, (int)mob.y };
						_mobCurPos[mob.clickId] = curPos;
					}
					int curX = curPos[0];
					int curY = curPos[1];

					Player targetPl = null;
					int bestDistSq = int.MaxValue;
					for (int j = 0; j < players.Length; j++)
					{
						Player pl = players[j];
						if (IsPlayerOffline(pl) || aggroedPlayers.Contains(pl.CharID)) continue;
						if (!BattleManager.CanTriggerWildEncounter(pl)) continue;
						int dxToPl = (int)pl.CurX - curX;
						int dyToPl = (int)pl.CurY - curY;
						if (Math.Abs(dxToPl) <= 240 && Math.Abs(dyToPl) <= 240)
						{
							int distSq = dxToPl * dxToPl + dyToPl * dyToPl;
							if (distSq < bestDistSq)
							{
								bestDistSq = distSq;
								targetPl = pl;
							}
						}
					}
					if (targetPl == null) continue;

					int dx = (int)targetPl.CurX - curX;
					int dy = (int)targetPl.CurY - curY;
					int stepX = Math.Max(-75, Math.Min(75, dx));
					int stepY = Math.Max(-75, Math.Min(75, dy));
					int nx = Math.Min(ushort.MaxValue, Math.Max(40, curX + stepX));
					int ny = Math.Min(ushort.MaxValue, Math.Max(40, curY + stepY));

					int leashX = Math.Max(140, (int)mob.walkRangeX) + 140;
					int leashY = Math.Max(140, (int)mob.walkRangeY) + 140;
					if (Math.Abs(nx - (int)mob.x) > leashX || Math.Abs(ny - (int)mob.y) > leashY)
					{
						continue;
					}

					curPos[0] = nx;
					curPos[1] = ny;
					moved.Add(mob.clickId);

					byte dir = (dx >= 0) ? ((dy >= 0) ? (byte)5 : (byte)7) : ((dy >= 0) ? (byte)3 : (byte)1);
					SendPacket chasePkt = new SendPacket(17652);
					chasePkt.Pack8(22);
					chasePkt.Pack8(2);
					chasePkt.Pack16(mob.clickId);
					chasePkt.Pack16((ushort)nx);
					chasePkt.Pack16((ushort)ny);
					chasePkt.Pack8(dir);
					movePackets.Add(chasePkt);

					if (Math.Abs(nx - (int)targetPl.CurX) <= 65 && Math.Abs(ny - (int)targetPl.CurY) <= 65)
					{
						aggroedPlayers.Add(targetPl.CharID);
						_mobAggroCooldown[mob.clickId] = nowUtc.AddSeconds(8);
						curPos[0] = (int)mob.x;
						curPos[1] = (int)mob.y;
						if (aggroTriggers == null) aggroTriggers = new List<KeyValuePair<Player, EvNpc>>();
						aggroTriggers.Add(new KeyValuePair<Player, EvNpc>(targetPl, mob));
					}
				}

				// Phase 2: Random wandering for mobs that did not chase this tick
				int picks = Math.Min(candidates.Count, _wanderRng.Next(3, 6));
				for (int i = 0; i < picks; i++)
				{
					EvNpc mob = candidates[_wanderRng.Next(candidates.Count)];
					if (!moved.Add(mob.clickId)) continue;
					int rx = (mob.walkRangeX > 0) ? Math.Min(90, (int)mob.walkRangeX) : 0;
					int ry = (mob.walkRangeY > 0) ? Math.Min(90, (int)mob.walkRangeY) : 0;
					int dx = (rx > 0) ? _wanderRng.Next(-rx, rx + 1) : 0;
					int dy = (ry > 0) ? _wanderRng.Next(-ry, ry + 1) : 0;
					if (Math.Abs(dx) < 20 && Math.Abs(dy) < 20)
					{
						if (rx >= 20) dx = (dx >= 0) ? Math.Min(45, rx) : -Math.Min(45, rx);
						else if (ry >= 20) dy = (dy >= 0) ? Math.Min(45, ry) : -Math.Min(45, ry);
					}
					int nx = Math.Min(ushort.MaxValue, Math.Max(40, (int)mob.x + dx));
					int ny = Math.Min(ushort.MaxValue, Math.Max(40, (int)mob.y + dy));
					_mobCurPos[mob.clickId] = new int[] { nx, ny };
					byte dir = (dx >= 0) ? ((dy >= 0) ? (byte)5 : (byte)7) : ((dy >= 0) ? (byte)3 : (byte)1);
					// Exact client format from aLogin.exe 0x006D91FF: AC 22, 2, clickId(2B), X(2B), Y(2B), dir(1B)
					SendPacket movePkt = new SendPacket(17652);
					movePkt.Pack8(22);
					movePkt.Pack8(2);
					movePkt.Pack16(mob.clickId);
					movePkt.Pack16((ushort)nx);
					movePkt.Pack16((ushort)ny);
					movePkt.Pack8(dir);
					movePackets.Add(movePkt);
				}
			}
			if (movePackets != null)
			{
				for (int i = 0; i < movePackets.Count; i++)
				{
					Broadcast(movePackets[i]);
				}
			}
			if (aggroTriggers != null)
			{
				for (int i = 0; i < aggroTriggers.Count; i++)
				{
					Player pl = aggroTriggers[i].Key;
					EvNpc mob = aggroTriggers[i].Value;
					if (!BattleManager.CanTriggerWildEncounter(pl)) continue;
					List<DataFiles.NpcInfo> mobs = BattleManager.BuildRoamingMobGroup((ushort)_mapID, mob);
					if (mobs != null && mobs.Count > 0)
					{
						BattleManager.StartWildBattle(pl, mobs, 140);
					}
				}
			}
		}

		private static void SendTransition(Player sender, byte sub)
		{
			if (IsPlayerOffline(sender))
			{
				return;
			}
			SendPacket sendPacket = new SendPacket(17652);
			sendPacket.Pack8(23);
			sendPacket.Pack8(sub);
			sendPacket.Pack32(sender.CharID);
			sender.Send(sendPacket);
		}
	}
}
