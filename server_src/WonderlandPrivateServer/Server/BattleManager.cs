using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DataFiles;
using Game;
using Game.Battle;
using Game.Code;
using Network;

namespace Server
{
	public static class BattleManager
	{
		public sealed class BattleEffect
		{
			public byte DmgType;
			public uint Amount;
			public byte Sign;

			public BattleEffect(byte dmgType, uint amount, byte sign)
			{
				DmgType = dmgType;
				Amount = amount;
				Sign = sign;
			}
		}

		public sealed class BattleTargetResult
		{
			public byte DstX;
			public byte DstY;
			public byte Hit;
			public byte AtkType;
			public List<BattleEffect> Effects = new List<BattleEffect>();
		}

		private class PendingTurn
		{
			public int ActorIndex; // 0 = player, 1..N = mob index+1
			public byte DstX;
			public byte DstY;
			public ushort SkillId;
			public bool IsItemUse;
			public ushort ItemId;
			public byte InvSlot;
		}

		private class BattleSession
		{
			public readonly object Sync = new object();
			public Player Player;
			public List<MobFighter> Mobs = new List<MobFighter>();
			public ushort Background;
			public byte PlayerGridX = 4;
			public byte PlayerGridY = 2;
			public PetData Pet;
			public byte PetGridX = 3;
			public byte PetGridY = 2;
			public bool WaitingForAction;
			public bool WaitingForAnim;
			public bool PendingEnd;
			public bool PendingWin;
			public bool PendingFlee;
			public DateTime RoundDeadline;
			public DateTime AnimDeadline;
			public DateTime LastActionSentAt;
			public bool PlayerDefending;
			public bool PetDefending;
			public int PlayerShieldTurns;
			public int PlayerAtkBuffTurns;
			public int PlayerSpdBuffTurns;
			public PendingTurn PendingPlayerCmd;
			public PendingTurn PendingPetCmd;
			public Action<Player, bool> OnBattleFinished;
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
			return StartWildBattle(p, mobInfos, background, null);
		}

		public static bool StartWildBattle(Player p, List<NpcInfo> mobInfos, ushort background, Action<Player, bool> onFinished)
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
			session.OnBattleFinished = onFinished;

			PetData activePet = p.GetActivePet();
			if (activePet != null && activePet.CurHP > 0)
			{
				PetHelper.HydrateLoadedPets(p);
				session.Pet = activePet;
			}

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
				mob.SkillIDs = (info.SkillIDs != null) ? info.SkillIDs : new ushort[0];
				mob.DropItems = (info.DropItems != null) ? info.DropItems : new ushort[0];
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

			if (session.Pet != null)
			{
				init.Pack8((byte)eFighterType.Pet);
				init.Pack32(session.Pet.NpcID);
				init.Pack16(0);
				init.Pack32(p.CharID);
				init.Pack8(session.PetGridX);
				init.Pack8(session.PetGridY);
				init.Pack32((uint)Math.Max(1, session.Pet.FullHP));
				init.Pack16((ushort)Math.Min(ushort.MaxValue, Math.Max(0, session.Pet.FullSP)));
				init.Pack32((uint)Math.Max(1, session.Pet.CurHP));
				init.Pack16((ushort)Math.Min(ushort.MaxValue, Math.Max(0, session.Pet.CurSP)));
				init.Pack8(session.Pet.Level);
				init.Pack8((byte)session.Pet.Element);
				init.Pack8((byte)(session.Pet.Reborn ? 1 : 0));
				init.Pack8(session.Pet.Job);
				init.Pack8(0);
				init.Pack8(0);
				init.Pack8(0);
			}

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
				session.PetDefending = false;
				session.PendingPlayerCmd = null;
				session.PendingPetCmd = null;
				if (session.PlayerShieldTurns > 0) session.PlayerShieldTurns--;
				if (session.PlayerAtkBuffTurns > 0) session.PlayerAtkBuffTurns--;
				if (session.PlayerSpdBuffTurns > 0) session.PlayerSpdBuffTurns--;
				session.WaitingForAction = true;
				session.WaitingForAnim = false;
				session.TurnQueue.Clear();
				session.RoundDeadline = DateTime.Now.AddSeconds(21);

				Player p = session.Player;
				SendBattleStat(p, session.PlayerGridX, session.PlayerGridY, 25, Math.Max(0, p.CurHP));
				SendBattleStat(p, session.PlayerGridX, session.PlayerGridY, 26, Math.Max(0, p.CurSP));
				if (session.Pet != null && session.Pet.CurHP > 0)
				{
					SendBattleStat(p, session.PetGridX, session.PetGridY, 25, Math.Max(0, session.Pet.CurHP));
					SendBattleStat(p, session.PetGridX, session.PetGridY, 26, Math.Max(0, session.Pet.CurSP));
				}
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

				bool isPetCmd = (session.Pet != null && session.Pet.CurHP > 0 && srcX == session.PetGridX && srcY == session.PetGridY);
				Log(string.Format("Action char={0} pet={1} src=({2},{3}) dst=({4},{5}) skill={6}",
					p.CharID, isPetCmd, srcX, srcY, dstX, dstY, skillId));

				PendingTurn cmd = new PendingTurn();
				cmd.ActorIndex = isPetCmd ? -1 : 0;
				cmd.DstX = dstX;
				cmd.DstY = dstY;
				cmd.SkillId = skillId;

				if (isPetCmd)
				{
					session.PendingPetCmd = cmd;
					p.Send(Tools.FromFormat("bbbb", 53, 5, session.PetGridX, session.PetGridY));
				}
				else
				{
					session.PendingPlayerCmd = cmd;
					p.Send(Tools.FromFormat("bbbb", 53, 5, session.PlayerGridX, session.PlayerGridY));
				}

				bool needPet = (session.Pet != null && session.Pet.CurHP > 0);
				if (session.PendingPlayerCmd != null && (!needPet || session.PendingPetCmd != null))
				{
					session.WaitingForAction = false;
					ResolveRoundFromPending(session);
				}
			}
		}

		public static void OnPlayerUseItem(Player p, byte srcX, byte srcY, byte dstX, byte dstY, ushort itemId, byte invSlot)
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

				bool isPetCmd = (session.Pet != null && session.Pet.CurHP > 0 && srcX == session.PetGridX && srcY == session.PetGridY);
				Log(string.Format("UseItem char={0} pet={1} src=({2},{3}) dst=({4},{5}) item={6} slot={7}",
					p.CharID, isPetCmd, srcX, srcY, dstX, dstY, itemId, invSlot));

				PendingTurn cmd = new PendingTurn();
				cmd.ActorIndex = isPetCmd ? -1 : 0;
				cmd.DstX = dstX;
				cmd.DstY = dstY;
				cmd.SkillId = 10024;
				cmd.IsItemUse = true;
				cmd.ItemId = itemId;
				cmd.InvSlot = invSlot;

				if (isPetCmd)
				{
					session.PendingPetCmd = cmd;
					p.Send(Tools.FromFormat("bbbb", 53, 5, session.PetGridX, session.PetGridY));
				}
				else
				{
					session.PendingPlayerCmd = cmd;
					p.Send(Tools.FromFormat("bbbb", 53, 5, session.PlayerGridX, session.PlayerGridY));
				}

				bool needPet = (session.Pet != null && session.Pet.CurHP > 0);
				if (session.PendingPlayerCmd != null && (!needPet || session.PendingPetCmd != null))
				{
					session.WaitingForAction = false;
					ResolveRoundFromPending(session);
				}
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

		private static void ResolveRoundFromPending(BattleSession session)
		{
			Player p = session.Player;
			PendingTurn pCmd = session.PendingPlayerCmd;
			if (pCmd == null)
			{
				MobFighter first = session.Mobs.FirstOrDefault(m => m.CurHP > 0);
				pCmd = new PendingTurn();
				pCmd.ActorIndex = 0;
				pCmd.DstX = first != null ? first.GridX : (byte)1;
				pCmd.DstY = first != null ? first.GridY : (byte)2;
				pCmd.SkillId = 10001;
			}
			pCmd.ActorIndex = 0;
			session.PlayerDefending = (!pCmd.IsItemUse) && (pCmd.SkillId == 60021 || pCmd.SkillId == 60029 || pCmd.SkillId == 17001 || pCmd.SkillId == 17003);

			PendingTurn petCmd = null;
			if (session.Pet != null && session.Pet.CurHP > 0)
			{
				petCmd = session.PendingPetCmd;
				if (petCmd == null)
				{
					MobFighter first = session.Mobs.FirstOrDefault(m => m.CurHP > 0);
					petCmd = new PendingTurn();
					petCmd.DstX = first != null ? first.GridX : (byte)1;
					petCmd.DstY = first != null ? first.GridY : (byte)2;
					petCmd.SkillId = 10001;
				}
				petCmd.ActorIndex = -1;
				session.PetDefending = (!petCmd.IsItemUse) && (petCmd.SkillId == 60021 || petCmd.SkillId == 60029 || petCmd.SkillId == 17001 || petCmd.SkillId == 17003);
			}

			session.TurnQueue.Clear();
			session.PendingEnd = false;
			session.PendingWin = false;
			session.PendingFlee = false;

			// Build speed-ordered turn queue: 0 = player, -1 = pet, 1..N = alive mobs
			List<int> order = new List<int>();
			order.Add(0);
			if (petCmd != null)
			{
				order.Add(-1);
			}
			for (int i = 0; i < session.Mobs.Count; i++)
			{
				if (session.Mobs[i].CurHP > 0)
				{
					order.Add(i + 1);
				}
			}
			order.Sort((a, b) =>
			{
				int spdA = GetActorSpeed(session, p, a);
				int spdB = GetActorSpeed(session, p, b);
				return spdB.CompareTo(spdA);
			});

			foreach (int actor in order)
			{
				if (actor == 0)
				{
					session.TurnQueue.Enqueue(pCmd);
				}
				else if (actor == -1)
				{
					session.TurnQueue.Enqueue(petCmd);
				}
				else
				{
					PendingTurn pt = new PendingTurn();
					pt.ActorIndex = actor;
					pt.SkillId = 10001;
					session.TurnQueue.Enqueue(pt);
				}
			}

			DispatchNextTurn(session);
		}

		private static int GetActorSpeed(BattleSession session, Player p, int actor)
		{
			if (actor == 0)
			{
				return session.PlayerSpdBuffTurns > 0 ? (int)(p.FullSpd * 1.3) : p.FullSpd;
			}
			if (actor == -1)
			{
				return session.Pet != null ? session.Pet.FullSpd : 0;
			}
			return session.Mobs[actor - 1].FullSpd;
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
					if (turn.IsItemUse)
					{
						ExecutePlayerItemTurn(session, p, turn);
						ScheduleAnimWait(session, 1000);
						return;
					}

					bool isFlee = (turn.SkillId == 18001 || turn.SkillId == 60041);
					bool isDefend = (turn.SkillId == 60021 || turn.SkillId == 60029 || turn.SkillId == 17001 || turn.SkillId == 17003);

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
					else if (turn.SkillId == 10008)
					{
						ExecutePlayerCaptureTurn(session, p, turn);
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
					else
					{
						ExecutePlayerSkillTurn(session, p, turn);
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
				else if (turn.ActorIndex == -1)
				{
					if (session.Pet == null || session.Pet.CurHP <= 0)
					{
						continue;
					}
					ExecutePetTurn(session, p, session.Pet, turn);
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
				else
				{
					// Mob's turn (skip if killed earlier this round!)
					MobFighter mob = session.Mobs[turn.ActorIndex - 1];
					if (mob.CurHP <= 0)
					{
						continue;
					}

					ExecuteMobTurn(session, p, mob);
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

				int dropCount = 0;
				foreach (MobFighter m in session.Mobs)
				{
					if (m.DropItems != null && m.DropItems.Length > 0 && NextRand(0, 100) < 45)
					{
						if (GrantMobDrop(p, m) > 0)
						{
							dropCount++;
						}
					}
				}

				if (leveledUp)
				{
					if (SkillDatLoader.Loaded)
					{
						List<ushort> newSkills = SkillDatLoader.GetUnlockableSkillsByStats(
							p.Element, p.Str, p.Con, p.Int, p.Wis, p.Agi, p.HasSkill);
						for (int si = 0; si < newSkills.Count; si++)
						{
							p.SetSkill(newSkills[si], 1, true);
						}
					}
					if (global::System.cGlobal.gCharacterDataBase != null && p.CharID > 0)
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

				p.Send8_1(leveledUp);
				if (session.Pet != null)
				{
					bool petLeveled = session.Pet.GainExp(expGain);
					p.SendPetAllStats(session.Pet);
					p.SavePetsNow();
					Log(string.Format("PetVictory char={0} pet={1} exp=+{2} lv={3} leveled={4}",
						p.CharID, session.Pet.NpcID, expGain, session.Pet.Level, petLeveled));
				}
				Log(string.Format("Victory char={0} exp=+{1} gold=+{2} drops={3} lv={4}->{5}", p.CharID, expGain, goldGain, dropCount, oldLv, newLv));
			}
			else if (!fled)
			{
				// Defeated: recover 25% HP so player can continue locally
				p.CurHP = Math.Max(1, p.FullHP / 4);
				p.Send8_1(false);
				if (session.Pet != null)
				{
					if (session.Pet.CurHP <= 0)
					{
						session.Pet.CurHP = Math.Max(1, session.Pet.FullHP / 4);
					}
					p.SendPetStat(session.Pet.Slot, 25, session.Pet.CurHP, 0);
					p.SendPetStat(session.Pet.Slot, 26, session.Pet.CurSP, 0);
					p.SavePetsNow();
				}
				Log(string.Format("Defeat char={0} restoredHP={1}", p.CharID, p.CurHP));
			}
			else
			{
				if (p.CurHP > p.FullHP) p.CurHP = p.FullHP;
				p.Send8_1(false);
				if (session.Pet != null)
				{
					p.SendPetStat(session.Pet.Slot, 25, Math.Max(0, session.Pet.CurHP), 0);
					p.SendPetStat(session.Pet.Slot, 26, Math.Max(0, session.Pet.CurSP), 0);
					p.SavePetsNow();
				}
				Log(string.Format("Fled char={0}", p.CharID));
			}

			// Exit battle packet (AC 11,1) for pet (if present) and player
			if (session.Pet != null)
			{
				SendPacket petLeave = new SendPacket();
				petLeave.Pack8(11);
				petLeave.Pack8(1);
				petLeave.Pack8(session.PetGridX);
				petLeave.Pack8(session.PetGridY);
				p.Send(petLeave);
			}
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

			if (session.OnBattleFinished != null)
			{
				try
				{
					session.OnBattleFinished(p, won && !fled);
				}
				catch (Exception cbEx)
				{
					Log("OnBattleFinished EX: " + cbEx.Message);
				}
			}
		}

		private static void ExecutePlayerItemTurn(BattleSession session, Player p, PendingTurn turn)
		{
			byte foundSlot = 0;
			int hpPer = 0;
			int spPer = 0;
			if (p.Inv != null && turn.ItemId > 0)
			{
				if (turn.InvSlot >= 1 && turn.InvSlot <= 50)
				{
					InvItem candidate = p.Inv[turn.InvSlot];
					if (candidate != null && candidate.ItemID == turn.ItemId && candidate.Ammt > 0)
					{
						foundSlot = turn.InvSlot;
					}
				}
				if (foundSlot == 0)
				{
					for (byte s = 1; s <= 50; s++)
					{
						InvItem candidate = p.Inv[s];
						if (candidate != null && candidate.ItemID == turn.ItemId && candidate.Ammt > 0)
						{
							foundSlot = s;
							break;
						}
					}
				}
				if (foundSlot > 0)
				{
					InvItem src = p.Inv[foundSlot];
					hpPer = src.RestoreHP;
					spPer = src.RestoreSP;
					if (hpPer > 0 || spPer > 0)
					{
						InvItem removed = p.Inv.RemoveItem(foundSlot, 1, true);
						if (removed == null || removed.Ammt == 0)
						{
							hpPer = 0;
							spPer = 0;
						}
					}
				}
			}

			bool targetIsPet = (session.Pet != null && session.Pet.CurHP > 0 && turn.DstX == session.PetGridX && turn.DstY == session.PetGridY);
			byte srcX = (turn.ActorIndex == -1) ? session.PetGridX : session.PlayerGridX;
			byte srcY = (turn.ActorIndex == -1) ? session.PetGridY : session.PlayerGridY;
			byte tgtX = targetIsPet ? session.PetGridX : session.PlayerGridX;
			byte tgtY = targetIsPet ? session.PetGridY : session.PlayerGridY;

			List<BattleEffect> effects = new List<BattleEffect>();
			if (targetIsPet)
			{
				if (hpPer > 0)
				{
					session.Pet.CurHP = Math.Min(session.Pet.FullHP, session.Pet.CurHP + hpPer);
					effects.Add(new BattleEffect(25, (uint)hpPer, 0));
				}
				if (spPer > 0)
				{
					session.Pet.CurSP = Math.Min(session.Pet.FullSP, session.Pet.CurSP + spPer);
					effects.Add(new BattleEffect(26, (uint)spPer, 0));
				}
			}
			else
			{
				if (hpPer > 0)
				{
					p.CurHP = Math.Min(p.FullHP, p.CurHP + hpPer);
					effects.Add(new BattleEffect(25, (uint)hpPer, 0));
				}
				if (spPer > 0)
				{
					p.CurSP = Math.Min(p.FullSP, p.CurSP + spPer);
					effects.Add(new BattleEffect(26, (uint)spPer, 0));
				}
			}
			if (effects.Count == 0)
			{
				effects.Add(new BattleEffect(25, 0, 0));
			}

			BattleTargetResult res = new BattleTargetResult();
			res.DstX = tgtX;
			res.DstY = tgtY;
			res.Hit = 1;
			res.AtkType = 4; // Non-melee direct heal/restore effect (verified aLogin.exe dispatch_0078d4c0.c)
			res.Effects = effects;

			List<BattleTargetResult> targets = new List<BattleTargetResult>(1);
			targets.Add(res);
			SendMultiAction(p, srcX, srcY, 10024, targets);
			if (targetIsPet)
			{
				SendBattleStat(p, session.PetGridX, session.PetGridY, 25, Math.Max(0, session.Pet.CurHP));
				SendBattleStat(p, session.PetGridX, session.PetGridY, 26, Math.Max(0, session.Pet.CurSP));
				p.SendPetStat(session.Pet.Slot, 25, Math.Max(0, session.Pet.CurHP), 0);
				p.SendPetStat(session.Pet.Slot, 26, Math.Max(0, session.Pet.CurSP), 0);
				p.SavePetsNow();
			}
			else
			{
				SendBattleStat(p, session.PlayerGridX, session.PlayerGridY, 25, Math.Max(0, p.CurHP));
				SendBattleStat(p, session.PlayerGridX, session.PlayerGridY, 26, Math.Max(0, p.CurSP));
				p.Send8_1(false);
			}
			Log(string.Format("Battle item char={0} targetPet={1} item={2} slot={3} hp+={4} sp+={5}", p.CharID, targetIsPet, turn.ItemId, foundSlot, hpPer, spPer));
		}

		private static void ExecutePlayerSkillTurn(BattleSession session, Player p, PendingTurn turn)
		{
			ushort skillId = turn.SkillId;
			SkillInfo sk = SkillDatLoader.Get(skillId);
			if (sk != null && sk.SpCost > 0)
			{
				if (p.CurSP < sk.SpCost)
				{
					skillId = 10001;
					sk = null;
				}
				else
				{
					p.CurSP -= sk.SpCost;
					SendBattleStat(p, session.PlayerGridX, session.PlayerGridY, 26, Math.Max(0, p.CurSP));
				}
			}

			ushort animSkill = (skillId == 0) ? (ushort)10001 : skillId;
			int skillLv = Math.Max(1, (int)p.GetSkillLevel(skillId));

			// Healing skills (7 = HP heal, 6 = SP restore)
			if (sk != null && (sk.EffectType == 7 || sk.EffectType == 6))
			{
				int amount = Math.Max(20, (int)Math.Round(p.FullMatk * 0.8 + sk.Power * 25.0 + skillLv * 15.0));
				byte statType = (sk.EffectType == 6) ? (byte)26 : (byte)25;
				if (statType == 26)
				{
					p.CurSP = Math.Min(p.FullSP, p.CurSP + amount);
				}
				else
				{
					p.CurHP = Math.Min(p.FullHP, p.CurHP + amount);
				}
				BattleTargetResult healRes = new BattleTargetResult();
				healRes.DstX = session.PlayerGridX;
				healRes.DstY = session.PlayerGridY;
				healRes.Hit = 1;
				healRes.AtkType = 4;
				healRes.Effects.Add(new BattleEffect(statType, (uint)amount, 0));
				List<BattleTargetResult> healList = new List<BattleTargetResult>(1);
				healList.Add(healRes);
				SendMultiAction(p, session.PlayerGridX, session.PlayerGridY, animSkill, healList);
				SendBattleStat(p, session.PlayerGridX, session.PlayerGridY, statType, statType == 26 ? Math.Max(0, p.CurSP) : Math.Max(0, p.CurHP));
				Log(string.Format("Player heal char={0} skill={1} stat={2} +={3}", p.CharID, animSkill, statType, amount));
				return;
			}

			// Buff / Shield / Wall / Cure skills
			if (sk != null && (sk.EffectType == 19 || sk.EffectType == 12 || sk.EffectType == 13))
			{
				if (sk.SkillID == 11072 || sk.SkillID == 15171 || sk.SkillID == 15189)
				{
					session.PlayerAtkBuffTurns = 3;
				}
				else if (sk.SkillID == 11052)
				{
					session.PlayerSpdBuffTurns = 3;
				}
				else
				{
					session.PlayerShieldTurns = 3;
				}
				BattleTargetResult buffRes = new BattleTargetResult();
				buffRes.DstX = session.PlayerGridX;
				buffRes.DstY = session.PlayerGridY;
				buffRes.Hit = 1;
				buffRes.AtkType = 4;
				buffRes.Effects.Add(new BattleEffect(25, 0, 0));
				List<BattleTargetResult> buffList = new List<BattleTargetResult>(1);
				buffList.Add(buffRes);
				SendMultiAction(p, session.PlayerGridX, session.PlayerGridY, animSkill, buffList);
				Log(string.Format("Player buff char={0} skill={1}", p.CharID, animSkill));
				return;
			}

			// Offensive skill / attack (single or multi-target AoE)
			MobFighter primary = session.Mobs.FirstOrDefault(m => m.CurHP > 0 && m.GridX == turn.DstX && m.GridY == turn.DstY);
			if (primary == null)
			{
				primary = session.Mobs.FirstOrDefault(m => m.CurHP > 0);
			}
			if (primary == null)
			{
				return;
			}

			int maxTargets = (sk != null) ? (sk.TargetCount >= 8 ? session.Mobs.Count : Math.Max(1, (int)sk.TargetCount)) : 1;
			List<MobFighter> targets = new List<MobFighter>(maxTargets);
			targets.Add(primary);
			if (maxTargets > 1)
			{
				for (int i = 0; i < session.Mobs.Count && targets.Count < maxTargets; i++)
				{
					MobFighter m = session.Mobs[i];
					if (m != primary && m.CurHP > 0)
					{
						targets.Add(m);
					}
				}
			}

			bool isMagic = (sk != null && (sk.EffectType == 2 || sk.EffectType == 3 || sk.EffectType == 23));
			int atkStat = isMagic ? p.FullMatk : p.FullAtk;
			Affinity atkElem = (sk != null && sk.GetAffinity() != Affinity.Normal) ? sk.GetAffinity() : p.Element;
			double mult = 1.0;
			if (sk != null && sk.SpCost > 0)
			{
				mult = 1.0 + Math.Min(1.5, Math.Max(0.15, sk.Power * 0.08)) + (skillLv - 1) * 0.05;
			}
			if (session.PlayerAtkBuffTurns > 0)
			{
				mult *= 1.30;
			}

			List<BattleTargetResult> results = new List<BattleTargetResult>(targets.Count);
			for (int i = 0; i < targets.Count; i++)
			{
				MobFighter target = targets[i];
				int defStat = isMagic ? target.FullMdef : target.FullDef;
				int dmg = CalcSkillDamage(atkStat, defStat, atkElem, target.Element, false, mult, false);
				target.CurHP = Math.Max(0, target.CurHP - dmg);
				BattleTargetResult tr = new BattleTargetResult();
				tr.DstX = target.GridX;
				tr.DstY = target.GridY;
				tr.Hit = 1;
				tr.AtkType = 0;
				tr.Effects.Add(new BattleEffect(25, (uint)dmg, 1));
				results.Add(tr);
				Log(string.Format("Player skill={0} magic={1} hit mob {2}({3},{4}) dmg={5} mobHP={6}/{7}",
					animSkill, isMagic, target.ID, target.GridX, target.GridY, dmg, target.CurHP, target.MaxHP));
			}

			SendMultiAction(p, session.PlayerGridX, session.PlayerGridY, animSkill, results);
		}

		private static void ExecuteMobTurn(BattleSession session, Player p, MobFighter mob)
		{
			ushort animSkill = 10001;
			bool isMagic = false;
			Affinity atkElem = mob.Element;
			double mult = 1.0;

			if (mob.SkillIDs != null && mob.SkillIDs.Length > 0 && NextRand(0, 100) < 35)
			{
				ushort cand = mob.SkillIDs[NextRand(0, mob.SkillIDs.Length)];
				SkillInfo msk = SkillDatLoader.Get(cand);
				if (msk != null && (msk.EffectType == 1 || msk.EffectType == 2 || msk.EffectType == 3))
				{
					animSkill = cand;
					isMagic = (msk.EffectType == 2 || msk.EffectType == 3);
					if (msk.GetAffinity() != Affinity.Normal)
					{
						atkElem = msk.GetAffinity();
					}
					mult = 1.15;
				}
			}

			bool hitPet = (session.Pet != null && session.Pet.CurHP > 0 && NextRand(0, 100) < 45);
			if (hitPet)
			{
				int atkStat = isMagic ? mob.FullMatk : mob.FullAtk;
				int defStat = isMagic ? session.Pet.FullMdef : session.Pet.FullDef;
				int dmg = CalcSkillDamage(atkStat, defStat, atkElem, session.Pet.Element, session.PetDefending, mult, false);
				session.Pet.CurHP = Math.Max(0, session.Pet.CurHP - dmg);
				SendSingleAction(p, mob.GridX, mob.GridY, session.PetGridX, session.PetGridY, animSkill, 1, 0, 25, (uint)dmg, 1);
				Log(string.Format("Mob {0} skill={1} hit pet dmg={2} petHP={3}/{4}", mob.ID, animSkill, dmg, session.Pet.CurHP, session.Pet.FullHP));
			}
			else
			{
				int atkStat = isMagic ? mob.FullMatk : mob.FullAtk;
				int defStat = isMagic ? p.FullMdef : p.FullDef;
				int dmg = CalcSkillDamage(atkStat, defStat, atkElem, p.Element, session.PlayerDefending, mult, session.PlayerShieldTurns > 0);
				p.CurHP = Math.Max(0, p.CurHP - dmg);
				SendSingleAction(p, mob.GridX, mob.GridY, session.PlayerGridX, session.PlayerGridY, animSkill, 1, 0, 25, (uint)dmg, 1);
				Log(string.Format("Mob {0} skill={1} hit player dmg={2} playerHP={3}/{4}", mob.ID, animSkill, dmg, p.CurHP, p.FullHP));
			}
		}

		public static bool ExecutePlayerCaptureTurn(object sessionObj, Player p, object turnObj)
		{
			BattleSession session = sessionObj as BattleSession;
			PendingTurn turn = turnObj as PendingTurn;
			if (session == null || p == null || turn == null) return false;
			return ExecutePlayerCaptureTurn(session, p, turn);
		}

		private static bool ExecutePlayerCaptureTurn(BattleSession session, Player p, PendingTurn turn)
		{
			MobFighter target = session.Mobs.FirstOrDefault(m => m.CurHP > 0 && m.GridX == turn.DstX && m.GridY == turn.DstY);
			if (target == null)
			{
				target = session.Mobs.FirstOrDefault(m => m.CurHP > 0);
			}
			if (target == null)
			{
				SendSingleAction(p, session.PlayerGridX, session.PlayerGridY, session.PlayerGridX, session.PlayerGridY, 10009, 0, 0, 25, 0, 0);
				return false;
			}

			bool canCatch = (p.FreePetSlots > 0) && (target.Level <= p.Level + 5);
			double hpRatio = (double)target.CurHP / Math.Max(1, target.MaxHP);
			int catchChance = canCatch ? Math.Min(90, 35 + (int)(50.0 * (1.0 - hpRatio))) : 0;
			bool success = canCatch && (NextRand(0, 100) < catchChance);

			if (success)
			{
				PetData caught = PetHelper.CreateByNpcId((ushort)target.ID, target.Level);
				if (caught == null)
				{
					caught = new PetData();
					caught.NpcID = (ushort)target.ID;
					caught.Name = target.Name ?? "Pet";
					caught.Level = target.Level;
					caught.Element = target.Element;
					caught.Str = (ushort)(target.Level * 2 + 3);
					caught.Con = (ushort)(target.Level * 2 + 3);
					caught.Int = (ushort)(target.Level + 2);
					caught.Wis = (ushort)(target.Level + 2);
					caught.Agi = (ushort)(target.Level * 2 + 2);
					caught.TotalExp = PetData.ExpForLevel(caught.Level);
					caught.CurHP = caught.FullHP;
					caught.CurSP = caught.FullSP;
				}
				if (p.AddPet(caught, true))
				{
					target.CurHP = 0;
					SendSingleAction(p, session.PlayerGridX, session.PlayerGridY, target.GridX, target.GridY, 10008, 1, 0, 25, 0, 0);
					Log(string.Format("Capture OK char={0} mob={1} slot={2}", p.CharID, target.ID, caught.Slot));
					return true;
				}
			}

			SendSingleAction(p, session.PlayerGridX, session.PlayerGridY, target.GridX, target.GridY, 10009, 0, 0, 25, 0, 0);
			Log(string.Format("Capture FAIL char={0} mob={1} free={2} chance={3}", p.CharID, target.ID, p.FreePetSlots, catchChance));
			return false;
		}

		private static void ExecutePetTurn(BattleSession session, Player p, PetData pet, PendingTurn turn)
		{
			if (turn.IsItemUse)
			{
				ExecutePlayerItemTurn(session, p, turn);
				return;
			}

			bool isDefend = (turn.SkillId == 60021 || turn.SkillId == 60029 || turn.SkillId == 17001 || turn.SkillId == 17003);
			if (isDefend)
			{
				SendSingleAction(p, session.PetGridX, session.PetGridY, session.PetGridX, session.PetGridY, turn.SkillId, 1, 1, 25, 0, 0);
				return;
			}

			ushort skillId = turn.SkillId;
			SkillInfo sk = SkillDatLoader.Get(skillId);
			if (sk != null && sk.SpCost > 0)
			{
				if (pet.CurSP < sk.SpCost)
				{
					skillId = 10001;
					sk = null;
				}
				else
				{
					pet.CurSP -= sk.SpCost;
					SendBattleStat(p, session.PetGridX, session.PetGridY, 26, Math.Max(0, pet.CurSP));
					p.SendPetStat(pet.Slot, 26, Math.Max(0, pet.CurSP), 0);
				}
			}

			ushort animSkill = (skillId == 0) ? (ushort)10001 : skillId;
			MobFighter primary = session.Mobs.FirstOrDefault(m => m.CurHP > 0 && m.GridX == turn.DstX && m.GridY == turn.DstY);
			if (primary == null)
			{
				primary = session.Mobs.FirstOrDefault(m => m.CurHP > 0);
			}
			if (primary == null)
			{
				return;
			}

			int maxTargets = (sk != null) ? (sk.TargetCount >= 8 ? session.Mobs.Count : Math.Max(1, (int)sk.TargetCount)) : 1;
			List<MobFighter> targets = new List<MobFighter>(maxTargets);
			targets.Add(primary);
			if (maxTargets > 1)
			{
				for (int i = 0; i < session.Mobs.Count && targets.Count < maxTargets; i++)
				{
					MobFighter m = session.Mobs[i];
					if (m != primary && m.CurHP > 0)
					{
						targets.Add(m);
					}
				}
			}

			bool isMagic = (sk != null && (sk.EffectType == 2 || sk.EffectType == 3 || sk.EffectType == 23));
			int atkStat = isMagic ? pet.FullMatk : pet.FullAtk;
			Affinity atkElem = (sk != null && sk.GetAffinity() != Affinity.Normal) ? sk.GetAffinity() : pet.Element;
			double mult = (sk != null && sk.SpCost > 0) ? (1.0 + Math.Min(1.5, Math.Max(0.15, sk.Power * 0.08))) : 1.0;

			List<BattleTargetResult> results = new List<BattleTargetResult>(targets.Count);
			for (int i = 0; i < targets.Count; i++)
			{
				MobFighter target = targets[i];
				int defStat = isMagic ? target.FullMdef : target.FullDef;
				int dmg = CalcSkillDamage(atkStat, defStat, atkElem, target.Element, false, mult, false);
				target.CurHP = Math.Max(0, target.CurHP - dmg);
				BattleTargetResult tr = new BattleTargetResult();
				tr.DstX = target.GridX;
				tr.DstY = target.GridY;
				tr.Hit = 1;
				tr.AtkType = 0;
				tr.Effects.Add(new BattleEffect(25, (uint)dmg, 1));
				results.Add(tr);
				Log(string.Format("Pet {0} skill={1} hit mob {2} dmg={3} mobHP={4}/{5}",
					pet.NpcID, animSkill, target.ID, dmg, target.CurHP, target.MaxHP));
			}

			SendMultiAction(p, session.PetGridX, session.PetGridY, animSkill, results);
		}

		public static ushort GrantMobDrop(Player p, MobFighter mob)
		{
			if (p == null || p.Inv == null || mob == null || mob.DropItems == null || mob.DropItems.Length == 0)
			{
				return 0;
			}
			ushort dropId = mob.DropItems[NextRand(0, mob.DropItems.Length)];
			if (dropId == 0)
			{
				return 0;
			}
			int added = p.Inv.AddItem(dropId, 1);
			if (added > 0)
			{
				Log(string.Format("Drop char={0} mob={1} item={2} qty={3}", p.CharID, mob.ID, dropId, added));
				return dropId;
			}
			return 0;
		}

		public static SendPacket BuildMultiActionPacket(byte srcX, byte srcY, ushort skillId, List<BattleTargetResult> targets)
		{
			SendPacket pkt = new SendPacket();
			pkt.Pack8(50);
			pkt.Pack8(1);

			ushort bodyLen = 6;
			if (targets != null)
			{
				for (int i = 0; i < targets.Count; i++)
				{
					int effCount = (targets[i].Effects != null) ? targets[i].Effects.Count : 0;
					bodyLen += (ushort)(5 + effCount * 6);
				}
			}

			pkt.Pack16(bodyLen);
			pkt.Pack8(srcX);
			pkt.Pack8(srcY);
			pkt.Pack16(skillId);
			pkt.Pack8(0);
			pkt.Pack8((byte)(targets != null ? targets.Count : 0));

			if (targets != null)
			{
				for (int i = 0; i < targets.Count; i++)
				{
					BattleTargetResult tr = targets[i];
					int effCount = (tr.Effects != null) ? tr.Effects.Count : 0;
					pkt.Pack8(tr.DstX);
					pkt.Pack8(tr.DstY);
					pkt.Pack8(tr.Hit);
					pkt.Pack8(tr.AtkType);
					pkt.Pack8((byte)effCount);
					for (int j = 0; j < effCount; j++)
					{
						BattleEffect ef = tr.Effects[j];
						pkt.Pack8(ef.DmgType);
						pkt.Pack32(ef.Amount);
						pkt.Pack8(ef.Sign);
					}
				}
			}
			return pkt;
		}

		private static void SendMultiAction(Player p, byte srcX, byte srcY, ushort skillId, List<BattleTargetResult> targets)
		{
			if (p == null) return;
			p.Send(BuildMultiActionPacket(srcX, srcY, skillId, targets));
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

		public static int CalcSkillDamage(int atk, int def, Affinity hitter, Affinity target, bool targetDefending, double skillMult, bool shieldActive)
		{
			double elem = GetElementMultiplier(hitter, target);
			double raw = (atk * (0.85 + NextDouble() * 0.35) * skillMult - def * 0.65) * elem;
			if (targetDefending)
			{
				raw *= 0.5;
			}
			if (shieldActive)
			{
				raw *= 0.65;
			}
			int dmg = (int)Math.Round(raw);
			if (dmg < 1) dmg = NextRand(1, 5);
			return dmg;
		}

		private static int CalcDamage(int atk, int def, Affinity hitter, Affinity target, bool targetDefending)
		{
			return CalcSkillDamage(atk, def, hitter, target, targetDefending, 1.0, false);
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
						if (session.PendingPlayerCmd == null)
						{
							PendingTurn autoP = new PendingTurn();
							autoP.ActorIndex = 0;
							autoP.DstX = tx;
							autoP.DstY = ty;
							autoP.SkillId = 10001;
							session.PendingPlayerCmd = autoP;
						}
						if (session.Pet != null && session.Pet.CurHP > 0 && session.PendingPetCmd == null)
						{
							PendingTurn autoPet = new PendingTurn();
							autoPet.ActorIndex = -1;
							autoPet.DstX = tx;
							autoPet.DstY = ty;
							autoPet.SkillId = 10001;
							session.PendingPetCmd = autoPet;
						}
						ResolveRoundFromPending(session);
					}
				}
			}
		}
	}
}
