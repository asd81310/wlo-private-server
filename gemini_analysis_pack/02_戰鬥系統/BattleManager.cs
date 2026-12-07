using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DataFiles;
using Game;
using Game.Battle;
using Network;

namespace Server
{
	public static class BattleManager
	{
		private class PendingTurn
		{
			public int ActorIndex; // 0 = player, 1..N = mob index+1
			public byte DstX;
			public byte DstY;
			public ushort SkillId;
		}

		private class BattleSession
		{
			public readonly object Sync = new object();
			public Player Player;
			public List<MobFighter> Mobs = new List<MobFighter>();
			public ushort Background;
			public byte PlayerGridX = 4;
			public byte PlayerGridY = 2;
			public bool WaitingForAction;
			public bool WaitingForAnim;
			public bool PendingEnd;
			public bool PendingWin;
			public bool PendingFlee;
			public DateTime RoundDeadline;
			public DateTime AnimDeadline;
			public DateTime LastActionSentAt;
			public bool PlayerDefending;
			public Queue<PendingTurn> TurnQueue = new Queue<PendingTurn>();
		}

		private static readonly ConcurrentDictionary<uint, BattleSession> _sessions = new ConcurrentDictionary<uint, BattleSession>();
		private static readonly ConcurrentDictionary<uint, int> _stepCounters = new ConcurrentDictionary<uint, int>();
		private static readonly ConcurrentDictionary<uint, int> _stepThresholds = new ConcurrentDictionary<uint, int>();
		private static readonly HashSet<ushort> _safeMaps = new HashSet<ushort>
		{
			10002, // Ship cabin
			12000, // Wellington town
			12001, // Wellington house
			12002, 12003, 12004, 12005, // Town interiors
			63507  // Tent
		};
		private static readonly Random _rng = new Random();
		private static readonly object _rngLock = new object();

		private static int NextRand(int min, int max)
		{
			lock (_rngLock)
			{
				return _rng.Next(min, max);
			}
		}

		private static double NextDouble()
		{
			lock (_rngLock)
			{
				return _rng.NextDouble();
			}
		}

		private static void Log(string msg)
		{
			try
			{
				File.AppendAllText(
					global::System.ServerLog.LogPath("_battle_debug.log"),
					string.Format("[{0}] {1}\r\n", DateTime.Now.ToString("HH:mm:ss"), msg)
				);
			}
			catch
			{
			}
		}

		public static bool IsInBattle(uint charId)
		{
			return _sessions.ContainsKey(charId);
		}

		public static void ForceClear(uint charId)
		{
			BattleSession dummy;
			_sessions.TryRemove(charId, out dummy);
		}

		public static bool StartWildBattleVariant(Player p, List<NpcInfo> mobInfos, ushort background, int variant)
		{
			ForceClear(p.CharID);
			if (p == null || p.isDisconnected() || mobInfos == null || mobInfos.Count == 0) return false;

			BattleSession session = new BattleSession();
			session.Player = p;
			session.Background = background;
			byte[] mobYs = new byte[] { 2, 3, 1, 4, 0 };
			for (int i = 0; i < mobInfos.Count && i < mobYs.Length; i++)
			{
				NpcInfo info = mobInfos[i];
				MobFighter mob = new MobFighter(info.NpcID, info.Name, info.Level, (int)info.HP, (int)info.SP, info.STR, info.CON, info.INT, info.WIS, info.AGI, info.Element);
				mob.GridX = 1;
				mob.GridY = mobYs[i];
				session.Mobs.Add(mob);
			}
			_sessions[p.CharID] = session;

			if (p.CurHP <= 0) p.CurHP = Math.Max(1, p.FullHP / 4);

			Log(string.Format("StartWildBattleVariant v={0} char={1} mobs={2}", variant, p.CharID, session.Mobs.Count));

			SendPacket init = new SendPacket();
			init.Pack8(11);
			init.Pack8(250);
			init.Pack16(session.Background);
			init.Pack8(2); // proven working battleType after bg!

			// Probe exact fighter entry stride = 29 + variant (30..35 bytes)
			// Spawn 2 mobs simultaneously: (1,2) with type=7 and (1,3) with type=5
			int pad = Math.Max(0, Math.Min(16, variant));

			// Fighter 1: Player (type=2) at (4,2)
			init.Pack8(2);
			init.Pack32(p.CharID);
			init.Pack16(0);
			init.Pack32(0);
			init.Pack8(session.PlayerGridX);
			init.Pack8(session.PlayerGridY);
			init.Pack32((uint)Math.Max(1, p.FullHP));
			init.Pack16((ushort)Math.Min(ushort.MaxValue, Math.Max(0, p.FullSP)));
			init.Pack32((uint)Math.Max(1, p.CurHP));
			init.Pack16((ushort)Math.Min(ushort.MaxValue, Math.Max(0, p.CurSP)));
			init.Pack8(p.Level);
			init.Pack8((byte)p.Element);
			init.Pack8((byte)(p.Reborn ? 1 : 0));
			init.Pack8((byte)p.Job);
			for (int k = 0; k < pad; k++) init.Pack8(0);

			// Fighter 2: Mob with type=7 at (1,2)
			MobFighter m1 = session.Mobs[0];
			init.Pack8(7);
			init.Pack32(m1.ID);
			init.Pack16(0);
			init.Pack32(0);
			init.Pack8(1);
			init.Pack8(2);
			init.Pack32((uint)m1.MaxHP);
			init.Pack16((ushort)Math.Max(0, (int)m1.MaxSP));
			init.Pack32((uint)m1.CurHP);
			init.Pack16((ushort)Math.Max(0, m1.CurSP));
			init.Pack8(m1.Level);
			init.Pack8((byte)m1.Element);
			init.Pack8(0);
			init.Pack8(0);
			for (int k = 0; k < pad; k++) init.Pack8(0);

			// Fighter 3: Mob with type=5 at (1,3)
			init.Pack8(5);
			init.Pack32(m1.ID);
			init.Pack16(0);
			init.Pack32(0);
			init.Pack8(1);
			init.Pack8(3);
			init.Pack32((uint)m1.MaxHP);
			init.Pack16((ushort)Math.Max(0, (int)m1.MaxSP));
			init.Pack32((uint)m1.CurHP);
			init.Pack16((ushort)Math.Max(0, m1.CurSP));
			init.Pack8(m1.Level);
			init.Pack8((byte)m1.Element);
			init.Pack8(0);
			init.Pack8(0);
			for (int k = 0; k < pad; k++) init.Pack8(0);

			p.Send(init);
			StartRound(session);
			return true;
		}

		public static void OnStep(Player p)
		{
			if (p == null || p.CurMap == null || p.isDisconnected()) return;
			if (IsInBattle(p.CharID)) return;

			ushort mapId = (ushort)p.CurMap.MapID;
			if (_safeMaps.Contains(mapId) || p.CurMap.Type == MapType.Tent)
			{
				return;
			}

			int threshold = _stepThresholds.GetOrAdd(p.CharID, id => NextRand(12, 22));
			int steps = _stepCounters.AddOrUpdate(p.CharID, 1, (id, cur) => cur + 1);
			if (steps >= threshold)
			{
				_stepCounters[p.CharID] = 0;
				_stepThresholds[p.CharID] = NextRand(12, 22);
				List<NpcInfo> mobs;
				lock (_rngLock)
				{
					mobs = NpcDatLoader.PickWildMobs(mapId, p.Level, _rng);
				}
				StartWildBattle(p, mobs, 140);
			}
		}

		public static bool StartWildBattle(Player p, List<NpcInfo> mobInfos, ushort background = 140)
		{
			if (p == null || p.isDisconnected() || mobInfos == null || mobInfos.Count == 0)
			{
				return false;
			}
			if (IsInBattle(p.CharID))
			{
				return false;
			}

			BattleSession session = new BattleSession();
			session.Player = p;
			session.Background = background;

			// Place mobs in enemy front column (GridX = 1, GridY = 2, 3, 1, 4, 0)
			byte[] mobYs = new byte[] { 2, 3, 1, 4, 0 };
			for (int i = 0; i < mobInfos.Count && i < mobYs.Length; i++)
			{
				NpcInfo info = mobInfos[i];
				MobFighter mob = new MobFighter(
					info.NpcID,
					info.Name,
					info.Level,
					(int)info.HP,
					(int)info.SP,
					info.STR,
					info.CON,
					info.INT,
					info.WIS,
					info.AGI,
					info.Element
				);
				mob.GridX = 1;
				mob.GridY = mobYs[i];
				session.Mobs.Add(mob);
			}

			if (!_sessions.TryAdd(p.CharID, session))
			{
				return false;
			}

			if (p.CurHP <= 0)
			{
				p.CurHP = Math.Max(1, p.FullHP / 4);
			}

			Log(string.Format("StartWildBattle char={0} map={1} mobs=[{2}]",
				p.CharID,
				p.CurMap != null ? p.CurMap.MapID : 0,
				string.Join(",", session.Mobs.Select(m => m.ID + "(Lv" + m.Level + " HP" + m.MaxHP + ")").ToArray())));

			// 1. Broadcast map battle icon (AC 11,4) to other players
			if (p.CurMap != null)
			{
				SendPacket mapIcon = new SendPacket();
				mapIcon.Pack8(11);
				mapIcon.Pack8(4);
				mapIcon.Pack8(2);
				mapIcon.Pack32(p.CharID);
				mapIcon.Pack16(0);
				mapIcon.Pack8(0);
				p.CurMap.Broadcast(mapIcon, "Ex", p.CharID);
			}

			// 2. Send AC 11,250 (Enter battle + fighter list, exact 32-byte fighter stride)
			SendPacket init = new SendPacket();
			init.Pack8(11);
			init.Pack8(250);
			init.Pack16(session.Background);
			init.Pack8((byte)eBattleType.normal); // 3 = normal wild battle

			// Player fighter entry (32 bytes)
			init.Pack8((byte)eFighterType.player);
			init.Pack32(p.CharID);
			init.Pack16(0);
			init.Pack32(0);
			init.Pack8(session.PlayerGridX);
			init.Pack8(session.PlayerGridY);
			init.Pack32((uint)Math.Max(1, p.FullHP));
			init.Pack16((ushort)Math.Min(ushort.MaxValue, Math.Max(0, p.FullSP)));
			init.Pack32((uint)Math.Max(1, p.CurHP));
			init.Pack16((ushort)Math.Min(ushort.MaxValue, Math.Max(0, p.CurSP)));
			init.Pack8(p.Level);
			init.Pack8((byte)p.Element);
			init.Pack8((byte)(p.Reborn ? 1 : 0));
			init.Pack8((byte)p.Job);
			init.Pack8(0);
			init.Pack8(0);
			init.Pack8(0);

			// Mob fighter entries (32 bytes each, type=7)
			foreach (MobFighter m in session.Mobs)
			{
				init.Pack8((byte)eFighterType.Npc_Mob);
				init.Pack32(m.ID);
				init.Pack16(m.ClickID);
				init.Pack32(0);
				init.Pack8(m.GridX);
				init.Pack8(m.GridY);
				init.Pack32((uint)m.MaxHP);
				init.Pack16((ushort)Math.Max(0, (int)m.MaxSP));
				init.Pack32((uint)m.CurHP);
				init.Pack16((ushort)Math.Max(0, m.CurSP));
				init.Pack8(m.Level);
				init.Pack8((byte)m.Element);
				init.Pack8(0);
				init.Pack8(0);
				init.Pack8(0);
				init.Pack8(0);
				init.Pack8(0);
			}
			p.Send(init);

			// 2.5 Set battle round duration (AC 11,10,1 -> sets client [gBattleObj+0xCE2] = 20 seconds!)
			p.Send(Tools.FromFormat("bbb", 11, 10, 1));

			// 3. Start first round (AC 51,1 + 2-byte AC 52,1)
			StartRound(session, true);
			return true;
		}

		private static void StartRound(BattleSession session, bool send52 = true)
		{
			lock (session.Sync)
			{
				session.PlayerDefending = false;
				session.WaitingForAction = true;
				session.WaitingForAnim = false;
				session.TurnQueue.Clear();
				session.RoundDeadline = DateTime.Now.AddSeconds(21);

				Player p = session.Player;
				SendBattleStat(p, session.PlayerGridX, session.PlayerGridY, 25, Math.Max(0, p.CurHP));
				SendBattleStat(p, session.PlayerGridX, session.PlayerGridY, 26, Math.Max(0, p.CurSP));
				foreach (MobFighter m in session.Mobs)
				{
					if (m.CurHP > 0)
					{
						SendBattleStat(p, m.GridX, m.GridY, 25, Math.Max(0, m.CurHP));
					}
				}
				if (send52)
				{
					p.Send(Tools.FromFormat("bbb", 11, 10, 1));
					p.Send(Tools.FromFormat("bb", 52, 1));
				}
			}
		}

		public static void TestRoundMode(Player p, int mode)
		{
			ForceClear(p.CharID);
			List<NpcInfo> mobs = new List<NpcInfo>();
			NpcInfo jelly = NpcDatLoader.Get(17002) ?? NpcDatLoader.Get(17001) ?? NpcDatLoader.Get(11001);
			if (jelly != null) mobs.Add(jelly);
			if (mobs.Count == 0) return;

			BattleSession session = new BattleSession();
			session.Player = p;
			session.Background = 140;
			NpcInfo info = mobs[0];
			MobFighter mob = new MobFighter(info.NpcID, info.Name, info.Level, (int)info.HP, (int)info.SP, info.STR, info.CON, info.INT, info.WIS, info.AGI, info.Element);
			mob.GridX = 1;
			mob.GridY = 2;
			session.Mobs.Add(mob);
			_sessions[p.CharID] = session;

			if (p.CurHP <= 0) p.CurHP = Math.Max(1, p.FullHP / 4);

			Log(string.Format("TestRoundMode mode={0} char={1}", mode, p.CharID));

			// Proven 32-byte AC 11,250
			SendPacket init = new SendPacket();
			init.Pack8(11);
			init.Pack8(250);
			init.Pack16(session.Background);
			init.Pack8((byte)eBattleType.normal);

			init.Pack8((byte)eFighterType.player);
			init.Pack32(p.CharID);
			init.Pack16(0);
			init.Pack32(0);
			init.Pack8(session.PlayerGridX);
			init.Pack8(session.PlayerGridY);
			init.Pack32((uint)Math.Max(1, p.FullHP));
			init.Pack16((ushort)Math.Min(ushort.MaxValue, Math.Max(0, p.FullSP)));
			init.Pack32((uint)Math.Max(1, p.CurHP));
			init.Pack16((ushort)Math.Min(ushort.MaxValue, Math.Max(0, p.CurSP)));
			init.Pack8(p.Level);
			init.Pack8((byte)p.Element);
			init.Pack8((byte)(p.Reborn ? 1 : 0));
			init.Pack8((byte)p.Job);
			init.Pack8(0); init.Pack8(0); init.Pack8(0);

			init.Pack8((byte)eFighterType.Npc_Mob);
			init.Pack32(mob.ID);
			init.Pack16(0);
			init.Pack32(0);
			init.Pack8(mob.GridX);
			init.Pack8(mob.GridY);
			init.Pack32((uint)mob.MaxHP);
			init.Pack16((ushort)Math.Max(0, (int)mob.MaxSP));
			init.Pack32((uint)mob.CurHP);
			init.Pack16((ushort)Math.Max(0, mob.CurSP));
			init.Pack8(mob.Level);
			init.Pack8((byte)mob.Element);
			init.Pack8(0); init.Pack8(0); init.Pack8(0); init.Pack8(0); init.Pack8(0);

			p.Send(init);

			// HP/SP sync
			SendBattleStat(p, session.PlayerGridX, session.PlayerGridY, 25, Math.Max(0, p.CurHP));
			SendBattleStat(p, session.PlayerGridX, session.PlayerGridY, 26, Math.Max(0, p.CurSP));
			SendBattleStat(p, mob.GridX, mob.GridY, 25, Math.Max(0, mob.CurHP));

			session.WaitingForAction = true;
			session.RoundDeadline = DateTime.Now.AddSeconds(21);

			SendPacket rp = new SendPacket();
			if (mode == 1) { rp.Pack8(52); rp.Pack8(2); }
			else if (mode == 2) { rp.Pack8(52); rp.Pack8(2); rp.Pack8(20); }
			else if (mode == 3) { rp.Pack8(52); rp.Pack8(1); rp.Pack8(20); }
			else if (mode == 4) { rp.Pack8(52); rp.Pack8(1); rp.Pack32(20000); }
			else if (mode == 5) { rp.Pack8(52); rp.Pack8(0); }
			else { rp.Pack8(53); rp.Pack8(1); }
			p.Send(rp);
		}

		public static void TestRoundPacket(Player p, int mode)
		{
			if (mode == 1)
			{
				// 52, 1 (2 bytes)
				p.Send(Tools.FromFormat("bb", 52, 1));
			}
			else if (mode == 2)
			{
				// 52, 1 + OADate(now + 20s)
				SendPacket sp = new SendPacket();
				sp.Pack8(52); sp.Pack8(1); sp.PackDouble(DateTime.Now.AddSeconds(20).ToOADate());
				p.Send(sp);
			}
			else if (mode == 3)
			{
				// 53, 1 + 52, 1
				p.Send(Tools.FromFormat("bb", 53, 1));
				p.Send(Tools.FromFormat("bb", 52, 1));
			}
			else if (mode == 4)
			{
				// 52, 2, 20 + 52, 1
				p.Send(Tools.FromFormat("bbb", 52, 2, 20));
				p.Send(Tools.FromFormat("bb", 52, 1));
			}
		}

		private static void SendBattleStat(Player p, byte gx, byte gy, byte statType, int val)
		{
			SendPacket pkt = new SendPacket();
			pkt.Pack8(51);
			pkt.Pack8(1);
			pkt.Pack8(gx);
			pkt.Pack8(gy);
			pkt.Pack8(statType);
			pkt.Pack16((ushort)Math.Min(ushort.MaxValue, Math.Max(0, val)));
			pkt.Pack32(0);
			p.Send(pkt);
		}

		public static void OnPlayerAction(Player p, byte srcX, byte srcY, byte dstX, byte dstY, ushort skillId)
		{
			BattleSession session;
			if (p == null || !_sessions.TryGetValue(p.CharID, out session))
			{
				return;
			}

			lock (session.Sync)
			{
				if (!session.WaitingForAction)
				{
					return;
				}
				session.WaitingForAction = false;

				Log(string.Format("Action char={0} src=({1},{2}) dst=({3},{4}) skill={5}", p.CharID, srcX, srcY, dstX, dstY, skillId));

				// Acknowledge command (AC 53,5)
				p.Send(Tools.FromFormat("bbbb", 53, 5, session.PlayerGridX, session.PlayerGridY));

				ResolveRound(session, dstX, dstY, skillId);
			}
		}

		public static void OnClientAnimDone(Player p)
		{
			BattleSession session;
			if (p == null || !_sessions.TryGetValue(p.CharID, out session))
			{
				return;
			}

			lock (session.Sync)
			{
				if (!session.WaitingForAnim)
				{
					return;
				}
				// Avoid cutting off an animation if a stale anim-done packet arrives too early
				if ((DateTime.Now - session.LastActionSentAt).TotalMilliseconds < 700)
				{
					return;
				}
				AdvanceAfterAnim(session);
			}
		}

		private static void ResolveRound(BattleSession session, byte dstX, byte dstY, ushort skillId)
		{
			Player p = session.Player;
			bool isDefend = (skillId == 60021 || skillId == 17001 || skillId == 17003);
			session.PlayerDefending = isDefend;
			session.TurnQueue.Clear();
			session.PendingEnd = false;
			session.PendingWin = false;
			session.PendingFlee = false;

			// Build speed-ordered turn queue: 0 = player, 1..N = alive mobs
			List<int> order = new List<int>();
			order.Add(0);
			for (int i = 0; i < session.Mobs.Count; i++)
			{
				if (session.Mobs[i].CurHP > 0)
				{
					order.Add(i + 1);
				}
			}
			order.Sort((a, b) =>
			{
				int spdA = (a == 0) ? p.FullSpd : session.Mobs[a - 1].FullSpd;
				int spdB = (b == 0) ? p.FullSpd : session.Mobs[b - 1].FullSpd;
				return spdB.CompareTo(spdA);
			});

			foreach (int actor in order)
			{
				PendingTurn pt = new PendingTurn();
				pt.ActorIndex = actor;
				pt.DstX = dstX;
				pt.DstY = dstY;
				pt.SkillId = skillId;
				session.TurnQueue.Enqueue(pt);
			}

			DispatchNextTurn(session);
		}

		private static void DispatchNextTurn(BattleSession session)
		{
			Player p = session.Player;

			while (session.TurnQueue.Count > 0)
			{
				// Stop immediately if battle is already decided
				if (session.PendingEnd || p.CurHP <= 0 || session.Mobs.All(m => m.CurHP <= 0))
				{
					session.TurnQueue.Clear();
					break;
				}

				PendingTurn turn = session.TurnQueue.Dequeue();

				if (turn.ActorIndex == 0)
				{
					// Player's turn
					bool isFlee = (turn.SkillId == 18001 || turn.SkillId == 60041);
					bool isDefend = (turn.SkillId == 60021 || turn.SkillId == 17001 || turn.SkillId == 17003);

					if (isFlee)
					{
						int maxMobLv = session.Mobs.Where(m => m.CurHP > 0).Max(m => (int)m.Level);
						bool ok = (p.Level >= maxMobLv) || (NextRand(0, 100) < 75);
						SendSingleAction(p, session.PlayerGridX, session.PlayerGridY, session.PlayerGridX, session.PlayerGridY, turn.SkillId, ok ? (byte)1 : (byte)0, 17, 25, 0, 0);
						Log(string.Format("Flee char={0} ok={1}", p.CharID, ok));
						if (ok)
						{
							session.TurnQueue.Clear();
							session.PendingEnd = true;
							session.PendingFlee = true;
							session.PendingWin = false;
						}
						ScheduleAnimWait(session, 1200);
						return;
					}
					else if (isDefend)
					{
						SendSingleAction(p, session.PlayerGridX, session.PlayerGridY, session.PlayerGridX, session.PlayerGridY, turn.SkillId, 1, 1, 25, 0, 0);
						Log(string.Format("Player defend char={0} skill={1}", p.CharID, turn.SkillId));
						ScheduleAnimWait(session, 800);
						return;
					}
					else
					{
						MobFighter target = session.Mobs.FirstOrDefault(m => m.CurHP > 0 && m.GridX == turn.DstX && m.GridY == turn.DstY);
						if (target == null)
						{
							target = session.Mobs.FirstOrDefault(m => m.CurHP > 0);
						}
						if (target == null)
						{
							continue;
						}
						int dmg = CalcDamage(p.FullAtk, target.FullDef, p.Element, target.Element, false);
						target.CurHP = Math.Max(0, target.CurHP - dmg);
						ushort animSkill = (turn.SkillId == 0) ? (ushort)10001 : turn.SkillId;
						// atkType = 0 -> sets [target+0x2230]=1 (0x0078D524) so HitFrame 0x0076DF88->0x00776F1C deducts HP on exact weapon impact!
						// sign = 1 -> client negates dmg (subtracts HP) at aLogin.exe 0x0078E53B & 0x0078F979
						SendSingleAction(p, session.PlayerGridX, session.PlayerGridY, target.GridX, target.GridY, animSkill, 1, 0, 25, (uint)dmg, 1);
						Log(string.Format("Player hit mob {0}({1},{2}) dmg={3} mobHP={4}/{5}", target.ID, target.GridX, target.GridY, dmg, target.CurHP, target.MaxHP));

						if (session.Mobs.All(m => m.CurHP <= 0))
						{
							session.TurnQueue.Clear();
							session.PendingEnd = true;
							session.PendingWin = true;
							session.PendingFlee = false;
						}
						ScheduleAnimWait(session, 1300);
						return;
					}
				}
				else
				{
					// Mob's turn (skip if killed earlier this round!)
					MobFighter mob = session.Mobs[turn.ActorIndex - 1];
					if (mob.CurHP <= 0)
					{
						continue;
					}

					int dmg = CalcDamage(mob.FullAtk, p.FullDef, mob.Element, p.Element, session.PlayerDefending);
					p.CurHP = Math.Max(0, p.CurHP - dmg);
					// atkType = 0 (exact impact-frame HP drop + number), sign = 1 (subtract HP)
					SendSingleAction(p, mob.GridX, mob.GridY, session.PlayerGridX, session.PlayerGridY, 10001, 1, 0, 25, (uint)dmg, 1);
					Log(string.Format("Mob {0} hit player dmg={1} playerHP={2}/{3}", mob.ID, dmg, p.CurHP, p.FullHP));

					if (p.CurHP <= 0)
					{
						session.TurnQueue.Clear();
						session.PendingEnd = true;
						session.PendingWin = false;
						session.PendingFlee = false;
					}
					ScheduleAnimWait(session, 1300);
					return;
				}
			}

			// All queued turns completed
			session.WaitingForAnim = false;
			if (session.PendingEnd)
			{
				FinishBattle(session, session.PendingWin, session.PendingFlee);
			}
			else if (session.Mobs.All(m => m.CurHP <= 0))
			{
				FinishBattle(session, true, false);
			}
			else if (p.CurHP <= 0)
			{
				FinishBattle(session, false, false);
			}
			else
			{
				StartRound(session);
			}
		}

		private static void ScheduleAnimWait(BattleSession session, int ms)
		{
			session.WaitingForAnim = true;
			session.LastActionSentAt = DateTime.Now;
			session.AnimDeadline = session.LastActionSentAt.AddMilliseconds(ms);
		}

		private static void SendSingleAction(Player p, byte srcX, byte srcY, byte dstX, byte dstY, ushort skillId, byte hit, byte atkType, byte dmgType, uint dmg, byte sign)
		{
			SendPacket pkt = new SendPacket();
			pkt.Pack8(50);
			pkt.Pack8(1);
			AppendBattleAction(pkt, srcX, srcY, dstX, dstY, skillId, hit, atkType, dmgType, dmg, sign);
			p.Send(pkt);
		}

		private static void AdvanceAfterAnim(BattleSession session)
		{
			session.WaitingForAnim = false;
			if (session.TurnQueue.Count > 0 && !session.PendingEnd)
			{
				DispatchNextTurn(session);
				return;
			}
			if (session.PendingEnd)
			{
				FinishBattle(session, session.PendingWin, session.PendingFlee);
			}
			else
			{
				StartRound(session);
			}
		}

		private static void FinishBattle(BattleSession session, bool won, bool fled)
		{
			BattleSession removed;
			_sessions.TryRemove(session.Player.CharID, out removed);

			Player p = session.Player;
			if (p.isDisconnected()) return;

			if (won)
			{
				long expGain = 0;
				int goldGain = 0;
				foreach (MobFighter m in session.Mobs)
				{
					expGain += (long)m.Level * 25L + 15L;
					goldGain += m.Level * 5 + 3;
				}
				byte oldLv = p.Level;
				p.TotalExp += expGain;
				byte newLv = p.Level;
				bool leveledUp = newLv > oldLv;
				if (leveledUp)
				{
					p.SkillPoints = (ushort)(p.SkillPoints + (newLv - oldLv) * 3);
					p.FillHP();
					p.FillSP();
				}
				if (p.CurHP > p.FullHP) p.CurHP = p.FullHP;
				p.AddGold(goldGain);
				p.SendGold();
				p.Send8_1(leveledUp);
				Log(string.Format("Victory char={0} exp=+{1} gold=+{2} lv={3}->{4}", p.CharID, expGain, goldGain, oldLv, newLv));
			}
			else if (!fled)
			{
				// Defeated: recover 25% HP so player can continue locally
				p.CurHP = Math.Max(1, p.FullHP / 4);
				p.Send8_1(false);
				Log(string.Format("Defeat char={0} restoredHP={1}", p.CharID, p.CurHP));
			}
			else
			{
				if (p.CurHP > p.FullHP) p.CurHP = p.FullHP;
				p.Send8_1(false);
				Log(string.Format("Fled char={0}", p.CharID));
			}

			// Exact fighter exit battle packet verified at aLogin.exe 0x00786FC8 (AC 11,1):
			// Triggers exit action 0x27 -> 0x0078F9A0 -> 0x0078FC30 -> fadeout -> ExitBattle (0x00784310)
			SendPacket pLeave = new SendPacket();
			pLeave.Pack8(11);
			pLeave.Pack8(1);
			pLeave.Pack8(session.PlayerGridX);
			pLeave.Pack8(session.PlayerGridY);
			p.Send(pLeave);

			// Clear map battle icon & restore BGM (AC 11,0)
			SendPacket pEnd = new SendPacket();
			pEnd.Pack8(11);
			pEnd.Pack8(0);
			pEnd.Pack32(p.CharID);
			pEnd.Pack16(0);
			p.Send(pEnd);
			if (p.CurMap != null)
			{
				p.CurMap.Broadcast(pEnd, "Ex", p.CharID);
			}
		}

		private static void AppendBattleAction(SendPacket pkt, byte srcX, byte srcY, byte dstX, byte dstY, ushort skillId, byte hit, byte atkType, byte dmgType, uint dmg, byte sign)
		{
			// Exact WLO AC 50,1 action record verified at aLogin.exe 0x00786580 & 0x0078D1C0
			pkt.Pack16(17); // body length: 6 + 11
			pkt.Pack8(srcX);
			pkt.Pack8(srcY);
			pkt.Pack16(skillId);
			pkt.Pack8(0);
			pkt.Pack8(1); // target count
			pkt.Pack8(dstX);
			pkt.Pack8(dstY);
			pkt.Pack8(hit);
			pkt.Pack8(atkType);
			pkt.Pack8(1); // effect count
			pkt.Pack8(dmgType);
			pkt.Pack32(dmg);
			pkt.Pack8(sign); // 1 = subtract HP (damage), 0 = add HP (heal) -- verified at 0x0078E53B & 0x0078F979
		}

		private static int CalcDamage(int atk, int def, Affinity hitter, Affinity target, bool targetDefending)
		{
			double elem = GetElementMultiplier(hitter, target);
			double raw = (atk * (0.85 + NextDouble() * 0.35) - def * 0.65) * elem;
			if (targetDefending)
			{
				raw *= 0.5;
			}
			int dmg = (int)Math.Round(raw);
			if (dmg < 1) dmg = NextRand(1, 5);
			return dmg;
		}

		private static double GetElementMultiplier(Affinity h, Affinity t)
		{
			if (h == Affinity.Fire && t == Affinity.Wind) return 1.5;
			if (h == Affinity.Fire && t == Affinity.Water) return 0.6;
			if (h == Affinity.Water && t == Affinity.Fire) return 1.5;
			if (h == Affinity.Water && t == Affinity.Earth) return 0.6;
			if (h == Affinity.Earth && t == Affinity.Water) return 1.5;
			if (h == Affinity.Earth && t == Affinity.Wind) return 0.6;
			if (h == Affinity.Wind && t == Affinity.Earth) return 1.5;
			if (h == Affinity.Wind && t == Affinity.Fire) return 0.6;
			return 1.0;
		}

		public static void TickAll()
		{
			if (_sessions.IsEmpty) return;

			DateTime now = DateTime.Now;
			foreach (KeyValuePair<uint, BattleSession> kv in _sessions.ToArray())
			{
				BattleSession session = kv.Value;
				if (session.Player == null || session.Player.isDisconnected())
				{
					BattleSession dummy;
					_sessions.TryRemove(kv.Key, out dummy);
					continue;
				}
				lock (session.Sync)
				{
					if (session.WaitingForAnim && now >= session.AnimDeadline)
					{
						AdvanceAfterAnim(session);
					}
					else if (session.WaitingForAction && now >= session.RoundDeadline)
					{
						// Auto-attack on turn timeout
						session.WaitingForAction = false;
						MobFighter first = session.Mobs.FirstOrDefault(m => m.CurHP > 0);
						byte tx = first != null ? first.GridX : (byte)1;
						byte ty = first != null ? first.GridY : (byte)2;
						ResolveRound(session, tx, ty, 10001);
					}
				}
			}
		}
	}
}
