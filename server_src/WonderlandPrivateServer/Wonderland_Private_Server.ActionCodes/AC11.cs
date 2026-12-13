using System;
using System.IO;
using Game;
using Network;
using Network.ActionCodes;
using Server;

namespace Wonderland_Private_Server.ActionCodes
{
	public class AC11 : AC
	{
		private static readonly Random _rng = new Random();
		private static readonly object _rngLock = new object();

		public override int ID
		{
			get { return 11; }
		}

		private static bool HasRemaining(RecievePacket r, int needed)
		{
			if (r == null || r.Buffer == null || needed < 0)
			{
				return false;
			}
			int ptr = r.GetPtr();
			return ptr >= 0 && ptr <= r.Count && (r.Count - ptr) >= needed;
		}

		public override void ProcessPkt(Player p, RecievePacket r)
		{
			if (p == null || r == null || r.Buffer == null || r.GetPtr() < 0 || r.GetPtr() >= r.Count)
			{
				return;
			}
			try
			{
				byte sub = r.Unpack8();
				try
				{
					File.AppendAllText(
						System.ServerLog.LogPath("_battle_debug.log"),
						string.Format("[{0}] RECV AC11 sub={1} pkt={2}\r\n", DateTime.Now.ToString("HH:mm:ss"), sub, r.ToString())
					);
				}
				catch
				{
				}

				if (sub == 1 || sub == 10)
				{
					BattleManager.OnClientAnimDone(p);
				}
				else if (sub == 2)
				{
					// Client attack/PK click on map monster: sub=2, kind(1B), npcId(4B), clickId(2B)
					if (p.CurMap == null || p.MyBattle != null || BattleManager.IsInBattle(p.CharID) || TradeManager.IsInTrade(p.CharID))
					{
						return;
					}
					if (!HasRemaining(r, 7))
					{
						return;
					}
					if (p.CurMap.Type == MapType.Tent)
					{
						return;
					}
					uint rawMapId = p.CurMap.MapID;
					if (rawMapId == 0 || rawMapId > ushort.MaxValue)
					{
						return;
					}
					ushort mapId = (ushort)rawMapId;
					if (BattleManager.IsSafeMap(mapId))
					{
						return;
					}
					byte kind = r.Unpack8();
					uint targetId = r.Unpack32();
					ushort clickId = r.Unpack16();
					if (kind == 3 && targetId > 0 && targetId <= ushort.MaxValue)
					{
						ushort mobNpcId = (ushort)targetId;
						DataFiles.NpcInfo mob = DataFiles.NpcDatLoader.Get(mobNpcId);
						if (mob != null && mob.Type != 6 && mob.Type != 8 && mob.Type != 9 && mob.Type != 10)
						{
							bool mobOnMap = false;
							EvMap evMap = EveEventLoader.GetMap(mapId);
							if (evMap != null)
							{
								if (clickId > 0)
								{
									EvNpc clicked = EveEventLoader.GetNpc(mapId, clickId);
									if (clicked != null && clicked.npcId == mobNpcId)
									{
										mobOnMap = true;
									}
								}
								if (!mobOnMap && evMap.npcs != null)
								{
									foreach (EvNpc npc in evMap.npcs.Values)
									{
										if (npc != null && npc.npcId == mobNpcId)
										{
											mobOnMap = true;
											break;
										}
									}
								}
								if (!mobOnMap && evMap.battleGroups != null)
								{
									foreach (EvBattleGroup bg in evMap.battleGroups.Values)
									{
										if (bg != null && bg.mobNpcIds != null && bg.mobNpcIds.Contains(mobNpcId))
										{
											mobOnMap = true;
											break;
										}
									}
								}
							}
							if (mobOnMap)
							{
								System.Collections.Generic.List<DataFiles.NpcInfo> mobs = new System.Collections.Generic.List<DataFiles.NpcInfo>();
								int cnt;
								lock (_rngLock)
								{
									cnt = _rng.Next(1, 4);
								}
								for (int i = 0; i < cnt; i++) mobs.Add(mob);
								BattleManager.StartWildBattle(p, mobs, 140);
							}
						}
					}
				}
			}
			catch (Exception ex)
			{
				try
				{
					File.AppendAllText(
						System.ServerLog.LogPath("_battle_debug.log"),
						string.Format("[{0}] AC11 EX: {1}\r\n{2}\r\n", DateTime.Now.ToString("HH:mm:ss"), ex.Message, ex.StackTrace)
					);
				}
				catch
				{
				}
			}
		}
	}
}
