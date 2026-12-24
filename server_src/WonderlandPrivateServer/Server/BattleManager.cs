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

		public const byte EffectCodeHp = 25;
		public const byte EffectCodeSp = 26;
		public const byte EffectCodeFreeze = 201;
		public const byte EffectCodeStone = 202;
		public const byte EffectCodeConfuse = 203;
		public const byte EffectCodeSleep = 204;
		public const byte EffectCodePoison = 205;
		public const byte EffectCodeParalyze = 206;
		public const byte EffectCodeSeal = 207;

		public static byte GetStatusEffectCode(BattleStatusType status)
		{
			switch (status)
			{
				case BattleStatusType.Freeze: return EffectCodeFreeze;
				case BattleStatusType.Stone: return EffectCodeStone;
				case BattleStatusType.Confuse: return EffectCodeConfuse;
				case BattleStatusType.Sleep: return EffectCodeSleep;
				case BattleStatusType.Poison: return EffectCodePoison;
				case BattleStatusType.Paralyze: return EffectCodeParalyze;
				case BattleStatusType.Seal: return EffectCodeSeal;
				default: return 0;
			}
		}

		public static byte GetStatusVisualSlotType(BattleStatusType status)
		{
			switch (status)
			{
				case BattleStatusType.Freeze:
				case BattleStatusType.Stone:
				case BattleStatusType.Sleep:
				case BattleStatusType.Paralyze:
				case BattleStatusType.Seal:
					return 1;
				case BattleStatusType.Confuse:
					return 2;
				case BattleStatusType.Poison:
					return 3;
				default:
					return 0;
			}
		}

		public static ushort GetDefaultStatusVisualSkillId(BattleStatusType status)
		{
			switch (status)
			{
				case BattleStatusType.Freeze: return 11051;
				case BattleStatusType.Stone: return 15035;
				case BattleStatusType.Confuse: return 11003;
				case BattleStatusType.Sleep: return 12041;
				case BattleStatusType.Poison: return 11002;
				case BattleStatusType.Paralyze: return 11026;
				case BattleStatusType.Seal: return 15032;
				default: return 0;
			}
		}

		private sealed class BattleStatusState
		{
			private readonly Dictionary<BattleStatusType, int> _turns = new Dictionary<BattleStatusType, int>();
			private readonly Dictionary<BattleStatusType, ushort> _visualSkills = new Dictionary<BattleStatusType, ushort>();
			public int AtkDebuffTurns;
			public int DefDebuffTurns;
			public int SpdDebuffTurns;
			public int InvisibleTurns;
			public int CounterTurns;
			public double CounterChance;
			public int DamageToOneTurns;
			public int MagicReflectTurns;
			public int StatusImmuneTurns;
			public int CurseTurns;
			public int NoReviveTurns;
			public int ProphecyTurns;
			public int DustSealTurns;
			public int ShrinkTurns;
			public int StealthTurns;
			public int GaiaGuardTurns;
			public int ZephyrTurns;
			public int GiantGuardTurns;
			public int WarCryTurns;

			public bool IsStatusImmune() { return StatusImmuneTurns > 0; }
			public bool HasMagicReflect() { return MagicReflectTurns > 0; }
			public bool IsCursed() { return CurseTurns > 0; }
			public bool IsNoRevive() { return NoReviveTurns > 0; }
			public bool HasProphecy() { return ProphecyTurns > 0; }
			public bool IsDustSealed() { return DustSealTurns > 0; }
			public bool IsShrunk() { return ShrinkTurns > 0; }
			public bool HasStealth() { return StealthTurns > 0; }
			public bool HasGaiaGuard() { return GaiaGuardTurns > 0; }
			public bool HasZephyr() { return ZephyrTurns > 0; }
			public bool HasGiantGuard() { return GiantGuardTurns > 0; }
			public bool HasWarCry() { return WarCryTurns > 0; }

			public bool ApplyCurse(int turns)
			{
				if (IsStatusImmune() || turns <= 0) return false;
				CurseTurns = turns;
				return true;
			}

			public bool ApplyNoRevive(int turns)
			{
				if (IsStatusImmune() || turns <= 0) return false;
				NoReviveTurns = turns;
				return true;
			}

			public bool ApplyDustSeal(int turns)
			{
				if (IsStatusImmune() || turns <= 0) return false;
				DustSealTurns = turns;
				return true;
			}

			public bool ApplyShrink(int turns)
			{
				if (IsStatusImmune() || turns <= 0) return false;
				ShrinkTurns = turns;
				return true;
			}

			public void ApplyDebuff(BattleDebuffKind kind, int turns)
			{
				if (IsStatusImmune() || kind == BattleDebuffKind.None || turns <= 0) return;
				switch (kind)
				{
					case BattleDebuffKind.Atk: AtkDebuffTurns = turns; break;
					case BattleDebuffKind.Def: DefDebuffTurns = turns; break;
					case BattleDebuffKind.Spd: SpdDebuffTurns = turns; break;
				}
			}

			public bool HasAtkDebuff() { return AtkDebuffTurns > 0; }
			public bool HasDefDebuff() { return DefDebuffTurns > 0; }
			public bool HasSpdDebuff() { return SpdDebuffTurns > 0; }

			public double GetAtkDebuffMultiplier() { return AtkDebuffTurns > 0 ? 0.75 : 1.0; }
			public double GetDefDebuffDamageTakenMultiplier() { return DefDebuffTurns > 0 ? 1.25 : 1.0; }
			public double GetSpdDebuffMultiplier() { return SpdDebuffTurns > 0 ? 0.70 : 1.0; }

			public void ClearDebuffs()
			{
				AtkDebuffTurns = 0;
				DefDebuffTurns = 0;
				SpdDebuffTurns = 0;
			}

			public void ClearNegativeStatuses()
			{
				_turns.Clear();
				_visualSkills.Clear();
				ClearDebuffs();
				CurseTurns = 0;
				DustSealTurns = 0;
				ShrinkTurns = 0;
			}

			public bool HasAnyNegativeStatus()
			{
				return HasAny() || AtkDebuffTurns > 0 || DefDebuffTurns > 0 || SpdDebuffTurns > 0 ||
					DamageToOneTurns > 0 || CurseTurns > 0 || DustSealTurns > 0 || ShrinkTurns > 0;
			}

			public bool IsInvisible() { return InvisibleTurns > 0 || StealthTurns > 0; }
			public void ApplyInvisible(int turns) { if (turns > 0) InvisibleTurns = turns; }
			public void ApplyStealth(int turns) { if (turns > 0) { StealthTurns = turns; InvisibleTurns = turns; } }
			public void ClearInvisible() { InvisibleTurns = 0; StealthTurns = 0; }
			public bool HasCounter() { return CounterTurns > 0; }
			public void ApplyCounter(int turns, double chance) { if (turns > 0) { CounterTurns = turns; CounterChance = chance; } }
			public bool HasDamageToOne() { return DamageToOneTurns > 0; }
			public void ApplyDamageToOne(int turns) { if (turns > 0) DamageToOneTurns = turns; }

			public void ClearAll()
			{
				_turns.Clear();
				_visualSkills.Clear();
				ClearDebuffs();
				InvisibleTurns = 0;
				CounterTurns = 0;
				CounterChance = 0.0;
				DamageToOneTurns = 0;
				MagicReflectTurns = 0;
				StatusImmuneTurns = 0;
				CurseTurns = 0;
				NoReviveTurns = 0;
				ProphecyTurns = 0;
				DustSealTurns = 0;
				ShrinkTurns = 0;
				StealthTurns = 0;
				GaiaGuardTurns = 0;
				ZephyrTurns = 0;
				GiantGuardTurns = 0;
				WarCryTurns = 0;
			}

			public void ClearAllPreserveNoRevive()
			{
				int savedNoRevive = NoReviveTurns;
				ClearAll();
				NoReviveTurns = savedNoRevive;
			}

			public void Apply(BattleStatusType status, int turns)
			{
				if (IsStatusImmune() || status == BattleStatusType.None || turns <= 0) return;
				_turns[status] = turns;
			}

			public bool Has(BattleStatusType status)
			{
				int rem;
				return _turns.TryGetValue(status, out rem) && rem > 0;
			}

			public int GetTurns(BattleStatusType status)
			{
				int rem;
				return _turns.TryGetValue(status, out rem) ? Math.Max(0, rem) : 0;
			}

			public bool Remove(BattleStatusType status)
			{
				_visualSkills.Remove(status);
				return _turns.Remove(status);
			}

			public void Clear()
			{
				_turns.Clear();
				_visualSkills.Clear();
			}

			public void SetVisualSkill(BattleStatusType status, ushort skillId)
			{
				if (status == BattleStatusType.None) return;
				if (skillId != 0) _visualSkills[status] = skillId;
				else _visualSkills.Remove(status);
			}

			public ushort GetVisualSkill(BattleStatusType status)
			{
				ushort sid;
				if (_visualSkills.TryGetValue(status, out sid) && sid != 0) return sid;
				return GetDefaultStatusVisualSkillId(status);
			}

			public List<BattleStatusType> GetActiveStatuses()
			{
				List<BattleStatusType> active = new List<BattleStatusType>();
				foreach (KeyValuePair<BattleStatusType, int> kv in _turns)
				{
					if (kv.Value > 0) active.Add(kv.Key);
				}
				return active;
			}

			public BattleStatusType FindActiveStatusInSlot(byte slotType)
			{
				if (slotType == 1)
				{
					if (Has(BattleStatusType.Freeze)) return BattleStatusType.Freeze;
					if (Has(BattleStatusType.Stone)) return BattleStatusType.Stone;
					if (Has(BattleStatusType.Sleep)) return BattleStatusType.Sleep;
					if (Has(BattleStatusType.Paralyze)) return BattleStatusType.Paralyze;
					if (Has(BattleStatusType.Seal)) return BattleStatusType.Seal;
					return BattleStatusType.None;
				}
				if (slotType == 2)
				{
					return Has(BattleStatusType.Confuse) ? BattleStatusType.Confuse : BattleStatusType.None;
				}
				if (slotType == 3)
				{
					return Has(BattleStatusType.Poison) ? BattleStatusType.Poison : BattleStatusType.None;
				}
				return BattleStatusType.None;
			}

			public bool HasAny()
			{
				foreach (KeyValuePair<BattleStatusType, int> kv in _turns)
				{
					if (kv.Value > 0) return true;
				}
				return false;
			}

			public BattleStatusType GetBlockingStatus()
			{
				if (Has(BattleStatusType.Freeze)) return BattleStatusType.Freeze;
				if (Has(BattleStatusType.Stone)) return BattleStatusType.Stone;
				if (Has(BattleStatusType.Sleep)) return BattleStatusType.Sleep;
				if (Has(BattleStatusType.Paralyze)) return BattleStatusType.Paralyze;
				return BattleStatusType.None;
			}

			public bool IsTurnSkipped()
			{
				return GetBlockingStatus() != BattleStatusType.None;
			}

			public bool IsConfused()
			{
				return Has(BattleStatusType.Confuse);
			}

			public bool IsSealed()
			{
				return Has(BattleStatusType.Seal);
			}

			public bool IsPoisoned()
			{
				return Has(BattleStatusType.Poison);
			}

			public void TickRound()
			{
				DecrementAll();
			}

			public List<BattleStatusType> DecrementAll()
			{
				List<BattleStatusType> expired = new List<BattleStatusType>();
				if (ProphecyTurns > 0)
				{
					foreach (KeyValuePair<BattleStatusType, int> kv in _turns)
					{
						if (kv.Value > 0) expired.Add(kv.Key);
					}
					ClearNegativeStatuses();
					ProphecyTurns--;
				}
				if (AtkDebuffTurns > 0) AtkDebuffTurns--;
				if (DefDebuffTurns > 0) DefDebuffTurns--;
				if (SpdDebuffTurns > 0) SpdDebuffTurns--;
				if (InvisibleTurns > 0) InvisibleTurns--;
				if (CounterTurns > 0)
				{
					CounterTurns--;
					if (CounterTurns <= 0) CounterChance = 0.0;
				}
				if (DamageToOneTurns > 0) DamageToOneTurns--;
				if (MagicReflectTurns > 0) MagicReflectTurns--;
				if (StatusImmuneTurns > 0) StatusImmuneTurns--;
				if (CurseTurns > 0) CurseTurns--;
				if (NoReviveTurns > 0) NoReviveTurns--;
				if (DustSealTurns > 0) DustSealTurns--;
				if (ShrinkTurns > 0) ShrinkTurns--;
				if (StealthTurns > 0) StealthTurns--;
				if (GaiaGuardTurns > 0) GaiaGuardTurns--;
				if (ZephyrTurns > 0) ZephyrTurns--;
				if (GiantGuardTurns > 0) GiantGuardTurns--;
				if (WarCryTurns > 0) WarCryTurns--;
				if (_turns.Count == 0) return expired;
				List<BattleStatusType> keys = new List<BattleStatusType>(_turns.Keys);
				for (int i = 0; i < keys.Count; i++)
				{
					BattleStatusType k = keys[i];
					int next = _turns[k] - 1;
					if (next <= 0)
					{
						_turns.Remove(k);
						_visualSkills.Remove(k);
						expired.Add(k);
					}
					else
					{
						_turns[k] = next;
					}
				}
				return expired;
			}
		}

		public sealed class ComboActionBlock
		{
			public byte SrcX;
			public byte SrcY;
			public ushort SkillId;
			public List<BattleTargetResult> Targets = new List<BattleTargetResult>();
		}

		private sealed class TurnGroup
		{
			public List<PendingTurn> Turns = new List<PendingTurn>();
		}

		private class PendingTurn
		{
			public int ActorIndex; // 0 = player, -1 = pet, 1..N = mob index+1
			public int ParticipantIndex; // 0..3
			public byte DstX;
			public byte DstY;
			public ushort SkillId;
			public bool IsItemUse;
			public bool IsSkipTurn;
			public ushort ItemId;
			public byte InvSlot;
		}

		private class BattleParticipant
		{
			public int Index;
			public Player Player;
			public byte GridX = 4;
			public byte GridY = 2;
			public PetData Pet;
			public byte PetGridX = 3;
			public byte PetGridY = 2;
			public bool Defending;
			public bool PetDefending;
			public bool Guarding;
			public byte GuardTargetGridX;
			public byte GuardTargetGridY;
			public bool PetGuarding;
			public byte PetGuardTargetGridX;
			public byte PetGuardTargetGridY;
			public bool PetDeathProcessed;
			public int ShieldTurns;
			public int AtkBuffTurns;
			public int HotFireBuffTurns;
			public int FireCondenseBuffTurns;
			public int SpdBuffTurns;
			public int PetShieldTurns;
			public int PetAtkBuffTurns;
			public int PetHotFireBuffTurns;
			public int PetFireCondenseBuffTurns;
			public int PetSpdBuffTurns;
			public PendingTurn PendingPlayerCmd;
			public PendingTurn PendingPetCmd;
			public bool Fled;
			public BattleStatusState PlayerStatus = new BattleStatusState();
			public BattleStatusState PetStatus = new BattleStatusState();
		}

		private class BattleSession
		{
			public readonly object Sync = new object();
			public Player Player;
			public List<BattleParticipant> Participants = new List<BattleParticipant>();
			public List<MobFighter> Mobs = new List<MobFighter>();
			public ushort Background;
			public byte PlayerGridX = 4;
			public byte PlayerGridY = 2;
			public PetData Pet;
			public byte PetGridX = 3;
			public byte PetGridY = 2;
			public bool WaitingForAction;
			public bool WaitingForAnim;
			public bool Ended;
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
			public int PlayerHotFireBuffTurns;
			public int PlayerFireCondenseBuffTurns;
			public int PlayerSpdBuffTurns;
			public PendingTurn PendingPlayerCmd;
			public PendingTurn PendingPetCmd;
			public Action<Player, bool> OnBattleFinished;
			public Action<Player, bool> PendingFinishCallback;
			public Player PendingFinishPlayer;
			public bool PendingFinishWon;
			public eBattleType BattleType = eBattleType.normal;
			public bool NoFlee;
			public bool BattleIsBoss;
			public bool BattleMustLose;
			public ushort QuestBattleGroupId;
			public List<MobFighter> QuestAllies = new List<MobFighter>();
			public Dictionary<MobFighter, BattleStatusState> MobStatuses = new Dictionary<MobFighter, BattleStatusState>();
			public Dictionary<MobFighter, int> MobShieldTurns = new Dictionary<MobFighter, int>();
			public Dictionary<MobFighter, NpcInfo> MobNpcInfos = new Dictionary<MobFighter, NpcInfo>();
			public Queue<TurnGroup> TurnQueue = new Queue<TurnGroup>();
		}

		private static readonly ConcurrentDictionary<uint, BattleSession> _sessions = new ConcurrentDictionary<uint, BattleSession>();
		private static readonly ConcurrentDictionary<uint, int> _stepCounters = new ConcurrentDictionary<uint, int>();
		private static readonly ConcurrentDictionary<uint, int> _stepThresholds = new ConcurrentDictionary<uint, int>();
		private static readonly ConcurrentDictionary<uint, DateTime> _postBattleGraceUntil = new ConcurrentDictionary<uint, DateTime>();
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
		private static readonly object _startLock = new object();

		public static bool IsSafeMap(ushort mapId)
		{
			return _safeMaps.Contains(mapId);
		}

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

		public static bool IsInPostBattleGrace(uint charId)
		{
			DateTime until;
			if (!_postBattleGraceUntil.TryGetValue(charId, out until)) return false;
			if (DateTime.UtcNow < until) return true;
			DateTime dummy;
			_postBattleGraceUntil.TryRemove(charId, out dummy);
			return false;
		}

		public static void ForceClear(uint charId)
		{
			DateTime dummyGrace;
			int dummySteps;
			_postBattleGraceUntil.TryRemove(charId, out dummyGrace);
			_stepCounters.TryRemove(charId, out dummySteps);
			BattleSession session;
			if (_sessions.TryRemove(charId, out session) && session != null)
			{
				lock (session.Sync)
				{
					if (!session.Ended)
					{
						BattleParticipant part = FindParticipant(session, charId);
						if (part != null && !part.Fled)
						{
							part.Fled = true;
							part.PlayerStatus.ClearAll();
							part.PetStatus.ClearAll();
							BroadcastSession(session, Tools.FromFormat("bbbb", 11, 1, part.GridX, part.GridY));
							if (part.Pet != null)
							{
								BroadcastSession(session, Tools.FromFormat("bbbb", 11, 1, part.PetGridX, part.PetGridY));
							}
						}
						if (!AnyParticipantAlive(session))
						{
							FinishBattle(session, false, true);
						}
						else if (session.WaitingForAction && AllParticipantsReady(session))
						{
							session.WaitingForAction = false;
							ResolveRoundFromPending(session);
						}
					}
				}
				InvokePendingFinishCallback(session);
			}
		}

		public static void CleanupPlayer(uint charId)
		{
			if (charId == 0) return;
			int dummyCounter;
			_stepCounters.TryRemove(charId, out dummyCounter);
			int dummyThreshold;
			_stepThresholds.TryRemove(charId, out dummyThreshold);
		}

		private static void InvokePendingFinishCallback(BattleSession session)
		{
			if (session == null) return;
			Action<Player, bool> cb = null;
			Player cbPlayer = null;
			bool cbWon = false;
			lock (session.Sync)
			{
				if (session.PendingFinishCallback != null)
				{
					cb = session.PendingFinishCallback;
					cbPlayer = session.PendingFinishPlayer;
					cbWon = session.PendingFinishWon;
					session.PendingFinishCallback = null;
					session.PendingFinishPlayer = null;
				}
			}
			if (cb != null && cbPlayer != null && !cbPlayer.isDisconnected())
			{
				try
				{
					cb(cbPlayer, cbWon);
				}
				catch (Exception cbEx)
				{
					Log("OnBattleFinished EX: " + cbEx.Message);
				}
			}
		}

		private static BattleParticipant FindParticipant(BattleSession session, uint charId)
		{
			if (session == null || session.Participants == null) return null;
			for (int i = 0; i < session.Participants.Count; i++)
			{
				BattleParticipant part = session.Participants[i];
				if (part != null && part.Player != null && part.Player.CharID == charId)
				{
					return part;
				}
			}
			return null;
		}

		private static void BroadcastSession(BattleSession session, SendPacket pkt)
		{
			if (session == null || pkt == null) return;
			if (session.Participants != null && session.Participants.Count > 0)
			{
				for (int i = 0; i < session.Participants.Count; i++)
				{
					BattleParticipant part = session.Participants[i];
					if (part != null && !part.Fled && part.Player != null && !part.Player.isDisconnected())
					{
						part.Player.Send(pkt);
					}
				}
			}
			else if (session.Player != null && !session.Player.isDisconnected())
			{
				session.Player.Send(pkt);
			}
		}

		private static bool AnyParticipantAlive(BattleSession session)
		{
			if (session == null) return false;
			if (session.Participants != null && session.Participants.Count > 0)
			{
				for (int i = 0; i < session.Participants.Count; i++)
				{
					BattleParticipant part = session.Participants[i];
					if (part != null && !part.Fled && part.Player != null && !part.Player.isDisconnected() &&
						(part.Player.CurHP > 0 || (part.Pet != null && part.Pet.CurHP > 0)))
					{
						return true;
					}
				}
				return false;
			}
			return (session.Player != null && session.Player.CurHP > 0) || (session.Pet != null && session.Pet.CurHP > 0);
		}

		private static bool AllParticipantsReady(BattleSession session)
		{
			if (session == null || session.Participants == null) return false;
			bool hasActive = false;
			for (int i = 0; i < session.Participants.Count; i++)
			{
				BattleParticipant part = session.Participants[i];
				if (part == null || part.Fled || part.Player == null || part.Player.isDisconnected())
				{
					continue;
				}
				bool playerAlive = part.Player.CurHP > 0;
				bool petAlive = (part.Pet != null && part.Pet.CurHP > 0);
				if (!playerAlive && !petAlive)
				{
					continue;
				}
				hasActive = true;
				bool playerNeedsCmd = playerAlive && (part.PlayerStatus == null || !part.PlayerStatus.IsTurnSkipped());
				bool petNeedsCmd = petAlive && (part.PetStatus == null || !part.PetStatus.IsTurnSkipped());
				if (playerNeedsCmd && part.PendingPlayerCmd == null) return false;
				if (petNeedsCmd && part.PendingPetCmd == null) return false;
			}
			return hasActive;
		}

		private static BattleStatusState GetMobStatus(BattleSession session, MobFighter mob)
		{
			if (session == null || mob == null) return new BattleStatusState();
			BattleStatusState state;
			if (!session.MobStatuses.TryGetValue(mob, out state) || state == null)
			{
				state = new BattleStatusState();
				session.MobStatuses[mob] = state;
			}
			return state;
		}

		private static BattleStatusState GetTurnStatus(BattleSession session, PendingTurn turn)
		{
			if (session == null || turn == null) return null;
			if (turn.ActorIndex == 0 || turn.ActorIndex == -1)
			{
				if (turn.ParticipantIndex < 0 || turn.ParticipantIndex >= session.Participants.Count) return null;
				BattleParticipant part = session.Participants[turn.ParticipantIndex];
				if (part == null) return null;
				return (turn.ActorIndex == 0) ? part.PlayerStatus : part.PetStatus;
			}
			int mobIdx = turn.ActorIndex - 1;
			if (mobIdx >= 0 && mobIdx < session.Mobs.Count)
			{
				return GetMobStatus(session, session.Mobs[mobIdx]);
			}
			return null;
		}

		private static void ClearAllSessionStatuses(BattleSession session)
		{
			if (session == null) return;
			session.PlayerShieldTurns = 0;
			if (session.MobShieldTurns != null) session.MobShieldTurns.Clear();
			session.PlayerAtkBuffTurns = 0;
			session.PlayerHotFireBuffTurns = 0;
			session.PlayerFireCondenseBuffTurns = 0;
			session.PlayerSpdBuffTurns = 0;
			if (session.Participants != null)
			{
				for (int i = 0; i < session.Participants.Count; i++)
				{
					BattleParticipant part = session.Participants[i];
					if (part == null) continue;
					part.ShieldTurns = 0;
					part.AtkBuffTurns = 0;
					part.HotFireBuffTurns = 0;
					part.FireCondenseBuffTurns = 0;
					part.SpdBuffTurns = 0;
					part.PetShieldTurns = 0;
					part.PetAtkBuffTurns = 0;
					part.PetHotFireBuffTurns = 0;
					part.PetFireCondenseBuffTurns = 0;
					part.PetSpdBuffTurns = 0;
					part.PlayerStatus.ClearAll();
					part.PetStatus.ClearAll();
					part.PetDeathProcessed = false;
				}
			}
			if (session.MobStatuses != null)
			{
				foreach (BattleStatusState ms in session.MobStatuses.Values)
				{
					if (ms != null) ms.ClearAll();
				}
				session.MobStatuses.Clear();
			}
		}

		public static double GetJobPhysicalDamageMultiplier(RebornJob job)
		{
			switch (job)
			{
				case RebornJob.Killer: return 1.12;
				case RebornJob.Warrior: return 1.08;
				case RebornJob.Knight: return 1.03;
				default: return 1.0;
			}
		}

		public static double GetJobCritChance(RebornJob job)
		{
			switch (job)
			{
				case RebornJob.Killer: return 0.15;
				case RebornJob.Warrior: return 0.08;
				case RebornJob.Knight: return 0.05;
				default: return 0.0;
			}
		}

		public static double GetJobCritDamageMultiplier(RebornJob job)
		{
			switch (job)
			{
				case RebornJob.Killer: return 1.50;
				case RebornJob.Warrior: return 1.35;
				case RebornJob.Knight: return 1.30;
				default: return 1.0;
			}
		}

		public static double GetJobMagicDamageMultiplier(RebornJob job)
		{
			switch (job)
			{
				case RebornJob.Wit: return 1.15;
				case RebornJob.Seer: return 1.06;
				case RebornJob.Priest: return 1.03;
				default: return 1.0;
			}
		}

		public static double GetJobHealMultiplier(RebornJob job)
		{
			switch (job)
			{
				case RebornJob.Priest: return 1.25;
				case RebornJob.Seer: return 1.10;
				case RebornJob.Wit: return 1.05;
				default: return 1.0;
			}
		}

		public static double GetJobDamageTakenMultiplier(RebornJob job, bool isMagic)
		{
			switch (job)
			{
				case RebornJob.Knight: return isMagic ? 0.90 : 0.85;
				case RebornJob.Warrior: return isMagic ? 0.95 : 0.92;
				case RebornJob.Priest: return isMagic ? 0.85 : 0.95;
				case RebornJob.Seer: return isMagic ? 0.92 : 0.97;
				default: return 1.0;
			}
		}

		public static int GetJobStatusInflictBonus(RebornJob job)
		{
			switch (job)
			{
				case RebornJob.Seer: return 15;
				case RebornJob.Wit: return 8;
				case RebornJob.Priest: return 5;
				default: return 0;
			}
		}

		public static int GetJobStatusResistBonus(RebornJob job)
		{
			switch (job)
			{
				case RebornJob.Seer: return 15;
				case RebornJob.Priest: return 12;
				case RebornJob.Knight: return 8;
				case RebornJob.Warrior: return 5;
				default: return 0;
			}
		}

		public static int CalcHealAmount(int matk, double skillPower, int skillLv, RebornJob casterJob)
		{
			int safeMatk = Math.Max(0, matk);
			double safePower = (double.IsNaN(skillPower) || double.IsInfinity(skillPower) || skillPower < 0.0) ? 0.0 : skillPower;
			int safeLv = Math.Max(1, skillLv);
			double raw = (safeMatk * 0.8 + safePower * 25.0 + safeLv * 15.0) * GetJobHealMultiplier(casterJob);
			if (double.IsNaN(raw) || double.IsInfinity(raw) || raw >= (double)int.MaxValue)
			{
				return int.MaxValue;
			}
			return Math.Max(20, (int)Math.Round(raw));
		}

		/// <summary>
		/// Determines whether a mob is a BOSS (MaxHP >= 10000 or name contains BOSS/首領/宙斯/雅典娜/十二宮 etc.),
		/// consistent with IsTargetCapturable.
		/// </summary>
		public static bool IsBossMob(MobFighter mob)
		{
			if (mob == null) return false;
			if (mob.MaxHP >= 10000) return true;
			if (!string.IsNullOrEmpty(mob.Name))
			{
				string n = mob.Name;
				if (n.IndexOf("BOSS", StringComparison.OrdinalIgnoreCase) >= 0 ||
					n.IndexOf("\u9996\u9818", StringComparison.Ordinal) >= 0 ||
					n.IndexOf("\u5B99\u65AF", StringComparison.Ordinal) >= 0 ||
					n.IndexOf("\u96C5\u5178\u5A1C", StringComparison.Ordinal) >= 0 ||
					n.IndexOf("\u5341\u4E8C\u5BAE", StringComparison.Ordinal) >= 0 ||
					n.IndexOf("\u9B54\u738B", StringComparison.Ordinal) >= 0 ||
					n.IndexOf("\u9B54\u795E", StringComparison.Ordinal) >= 0)
				{
					return true;
				}
			}
			return false;
		}

		public const int BossHardCcResistPenalty = 25;
		public const int BossHardCcMaxChance = 65;

		/// <summary>
		/// Hard crowd-control statuses that BOSS mobs have elevated resistance against
		/// (-25% penalty, final hit chance clamped to 10%..65%) instead of 0% immunity.
		/// </summary>
		public static bool IsBossImmuneStatus(BattleStatusType status)
		{
			return status == BattleStatusType.Freeze ||
				status == BattleStatusType.Stone ||
				status == BattleStatusType.Paralyze ||
				status == BattleStatusType.Sleep ||
				status == BattleStatusType.Confuse;
		}

		private static bool HasMobShield(BattleSession session, MobFighter mob)
		{
			if (session == null || mob == null || session.MobShieldTurns == null) return false;
			int rem;
			return session.MobShieldTurns.TryGetValue(mob, out rem) && rem > 0;
		}

		private static void SetMobShield(BattleSession session, MobFighter mob, int turns)
		{
			if (session == null || mob == null || session.MobShieldTurns == null || turns <= 0) return;
			session.MobShieldTurns[mob] = turns;
		}

		private static void ClearMobShield(BattleSession session, MobFighter mob)
		{
			if (session == null || mob == null || session.MobShieldTurns == null) return;
			session.MobShieldTurns.Remove(mob);
		}

		private static void DecrementMobShields(BattleSession session)
		{
			if (session == null || session.MobShieldTurns == null || session.MobShieldTurns.Count == 0) return;
			List<MobFighter> keys = new List<MobFighter>(session.MobShieldTurns.Keys);
			for (int i = 0; i < keys.Count; i++)
			{
				MobFighter m = keys[i];
				int next = session.MobShieldTurns[m] - 1;
				if (next <= 0)
				{
					session.MobShieldTurns.Remove(m);
				}
				else
				{
					session.MobShieldTurns[m] = next;
				}
			}
		}

		public static int CalcStatusSuccessChance(SkillInfo sk, int casterWis, int targetWis, RebornJob casterJob, RebornJob targetJob)
		{
			return CalcStatusSuccessChance(sk, casterWis, targetWis, casterJob, targetJob, false);
		}

		public static int CalcStatusSuccessChance(SkillInfo sk, int casterWis, int targetWis, RebornJob casterJob, MobFighter targetMob)
		{
			return CalcStatusSuccessChance(sk, casterWis, targetWis, casterJob, RebornJob.none, IsBossMob(targetMob));
		}

		public static int CalcStatusSuccessChance(SkillInfo sk, int casterWis, int targetWis, RebornJob casterJob, RebornJob targetJob, bool targetIsBoss)
		{
			if (sk == null || sk.StatusType == BattleStatusType.None) return 0;
			bool bossHardCcResist = targetIsBoss && IsBossImmuneStatus(sk.StatusType);
			int baseChance = (sk.StatusChance > 0) ? (int)sk.StatusChance : 75;
			int resistBonus = GetJobStatusResistBonus(targetJob) + (bossHardCcResist ? BossHardCcResistPenalty : 0);
			if (baseChance >= 100 && resistBonus <= 0) return 100;
			int inflictBonus = GetJobStatusInflictBonus(casterJob);
			long adj = (long)baseChance + ((long)casterWis - (long)targetWis) / 5L + (long)inflictBonus - (long)resistBonus;
			int minClamp = (resistBonus > 0) ? 10 : 15;
			int maxClamp = bossHardCcResist ? BossHardCcMaxChance : 95;
			if (adj < minClamp) return minClamp;
			if (adj > maxClamp) return maxClamp;
			return (int)adj;
		}

		private static bool RollStatusSuccess(SkillInfo sk, int casterWis, int targetWis)
		{
			return RollStatusSuccess(sk, casterWis, targetWis, RebornJob.none, RebornJob.none, false);
		}

		private static bool RollStatusSuccess(SkillInfo sk, int casterWis, int targetWis, RebornJob casterJob, RebornJob targetJob)
		{
			return RollStatusSuccess(sk, casterWis, targetWis, casterJob, targetJob, false);
		}

		private static bool RollStatusSuccess(SkillInfo sk, int casterWis, int targetWis, RebornJob casterJob, RebornJob targetJob, bool targetIsBoss)
		{
			int chance = CalcStatusSuccessChance(sk, casterWis, targetWis, casterJob, targetJob, targetIsBoss);
			if (chance <= 0) return false;
			if (chance >= 100) return true;
			return NextRand(0, 100) < chance;
		}

		private static void BroadcastStatusSkipAction(BattleSession session, byte gx, byte gy, BattleStatusType status, int remTurns)
		{
			byte code = GetStatusEffectCode(status);
			BroadcastSingleAction(session, gx, gy, gx, gy, 0, 1, 4, code, (uint)Math.Max(1, remTurns), 0);
		}

		private static void BroadcastPoisonTick(BattleSession session, byte gx, byte gy, int dmg, int remTurns)
		{
			BattleTargetResult tr = new BattleTargetResult();
			tr.DstX = gx;
			tr.DstY = gy;
			tr.Hit = 1;
			tr.AtkType = 4;
			tr.Effects.Add(new BattleEffect(EffectCodeHp, (uint)Math.Max(0, dmg), 1));
			tr.Effects.Add(new BattleEffect(EffectCodePoison, (uint)Math.Max(1, remTurns), 0));
			List<BattleTargetResult> list = new List<BattleTargetResult>(1);
			list.Add(tr);
			BroadcastMultiAction(session, gx, gy, 0, list);
		}

		private static void HandlePetDeathInBattle(BattleSession session, BattleParticipant part, bool wasAlive)
		{
			if (part == null || part.Pet == null) return;
			ClearStatusesAndSyncVisual(session, part.PetStatus, part.PetGridX, part.PetGridY, true, false);
			part.PetDefending = false;
			part.PetGuarding = false;
			part.PetGuardTargetGridX = 0;
			part.PetGuardTargetGridY = 0;
			part.PendingPetCmd = null;
			if (part.Index == 0 && session != null)
			{
				session.PendingPetCmd = null;
				session.PetDefending = false;
			}
			if (!wasAlive || part.PetDeathProcessed)
			{
				return;
			}
			part.PetDeathProcessed = true;
			bool dreamGuard = (part.Player != null && MallBoxHelper.HasDreamGuard(part.Player.CharID));
			bool deathProtected = EquipmentPassiveHelper.HasPetDeathProtection(part.Pet) ||
				EquipmentPassiveHelper.HasDeathProtection(part.Player) ||
				dreamGuard;
			if (deathProtected)
			{
				if (part.Player != null)
				{
					part.Player.SendPetStat(part.Pet.Slot, EffectCodeHp, 0, 0);
				}
				Log(string.Format("PetDeath PROTECTED(equip 115) char={0} pet={1} slot={2} amity={3} (amity loss exempted)",
					part.Player != null ? part.Player.CharID : 0u,
					part.Pet.NpcID,
					part.Pet.Slot,
					part.Pet.Amity));
				return;
			}
			if (part.Player != null)
			{
				if (!part.Player.OnPetDeath(part.Pet.Slot, PetData.DefaultDeathAmityPenalty, true))
				{
					part.Pet.ApplyDeathPenalty(PetData.DefaultDeathAmityPenalty);
					part.Player.SendPetStat(part.Pet.Slot, EffectCodeHp, 0, 0);
				}
			}
			else
			{
				part.Pet.ApplyDeathPenalty(PetData.DefaultDeathAmityPenalty);
			}
			Log(string.Format("PetDeath char={0} pet={1} slot={2} amity={3}",
				part.Player != null ? part.Player.CharID : 0u,
				part.Pet.NpcID,
				part.Pet.Slot,
				part.Pet.Amity));
		}

		private static void ProcessRoundStartStatuses(BattleSession session)
		{
			if (session == null) return;
			if (session.Participants != null)
			{
				for (int i = 0; i < session.Participants.Count; i++)
				{
					BattleParticipant part = session.Participants[i];
					if (part == null || part.Fled || part.Player == null || part.Player.isDisconnected()) continue;
					if (part.Player.CurHP > 0 && part.PlayerStatus.IsPoisoned())
					{
						int rem = part.PlayerStatus.GetTurns(BattleStatusType.Poison);
						int dmg = Math.Max(1, (int)Math.Round(Math.Max(1, part.Player.FullHP) * 0.08));
						part.Player.CurHP = Math.Max(0, part.Player.CurHP - dmg);
						if (dmg > 0) RemoveStatusAndSyncVisual(session, part.PlayerStatus, part.GridX, part.GridY, BattleStatusType.Sleep);
						BroadcastPoisonTick(session, part.GridX, part.GridY, dmg, rem);
						SyncBattleActorHp(session, part, false);
						Log(string.Format("PoisonTick player={0} dmg={1} hp={2}/{3}", part.Player.CharID, dmg, part.Player.CurHP, part.Player.FullHP));
						if (part.Player.CurHP <= 0)
						{
							ClearStatusesAndSyncVisual(session, part.PlayerStatus, part.GridX, part.GridY, true, false);
						}
					}
					List<BattleStatusType> pExpired = part.PlayerStatus.DecrementAll();
					if (pExpired.Count > 0) SyncRemovedStatusesVisual(session, part.PlayerStatus, part.GridX, part.GridY, pExpired);

					if (part.Pet != null)
					{
						if (part.Pet.CurHP > 0 && part.PetStatus.IsPoisoned())
						{
							int rem = part.PetStatus.GetTurns(BattleStatusType.Poison);
							int dmg = Math.Max(1, (int)Math.Round(Math.Max(1, part.Pet.FullHP) * 0.08));
							bool petWasAlive = part.Pet.CurHP > 0;
							part.Pet.CurHP = Math.Max(0, part.Pet.CurHP - dmg);
							if (dmg > 0) RemoveStatusAndSyncVisual(session, part.PetStatus, part.PetGridX, part.PetGridY, BattleStatusType.Sleep);
							BroadcastPoisonTick(session, part.PetGridX, part.PetGridY, dmg, rem);
							SyncBattleActorHp(session, part, true);
							Log(string.Format("PoisonTick pet={0} dmg={1} hp={2}/{3}", part.Pet.NpcID, dmg, part.Pet.CurHP, part.Pet.FullHP));
							if (part.Pet.CurHP <= 0)
							{
								HandlePetDeathInBattle(session, part, petWasAlive);
							}
						}
						List<BattleStatusType> petExpired = part.PetStatus.DecrementAll();
						if (petExpired.Count > 0) SyncRemovedStatusesVisual(session, part.PetStatus, part.PetGridX, part.PetGridY, petExpired);
					}
				}
			}
			if (session.Mobs != null)
			{
				for (int i = 0; i < session.Mobs.Count; i++)
				{
					MobFighter mob = session.Mobs[i];
					if (mob == null) continue;
					BattleStatusState ms = GetMobStatus(session, mob);
					if (mob.CurHP > 0 && ms.IsPoisoned())
					{
						int rem = ms.GetTurns(BattleStatusType.Poison);
						int dmg = Math.Max(1, (int)Math.Round(Math.Max(1, mob.MaxHP) * 0.08));
						mob.CurHP = Math.Max(0, mob.CurHP - dmg);
						if (dmg > 0) RemoveStatusAndSyncVisual(session, ms, mob.GridX, mob.GridY, BattleStatusType.Sleep);
						BroadcastPoisonTick(session, mob.GridX, mob.GridY, dmg, rem);
						SyncMobHp(session, mob);
						Log(string.Format("PoisonTick mob={0} dmg={1} hp={2}/{3}", mob.ID, dmg, mob.CurHP, mob.MaxHP));
						if (mob.CurHP <= 0)
						{
							ClearStatusesAndSyncVisual(session, ms, mob.GridX, mob.GridY, true, false);
						}
					}
					List<BattleStatusType> mExpired = ms.DecrementAll();
					if (mExpired.Count > 0) SyncRemovedStatusesVisual(session, ms, mob.GridX, mob.GridY, mExpired);
				}
			}
		}

		// aLogin.exe battle grid coordinates are strictly 1-based:
		// Enemy columns X in {1, 2}, Ally columns X in {3, 4}, rows Y in {1..4} (8 slots per side).
		// Y == 0 is unmapped and renders at screen pixel (0, 0) behind the player portrait.
		private static readonly byte[,] EnemyGridSlots = new byte[,]
		{
			{ 1, 2 }, { 1, 3 }, { 1, 1 }, { 1, 4 },
			{ 2, 2 }, { 2, 3 }, { 2, 1 }, { 2, 4 }
		};

		private static readonly byte[,] QuestAllyCandidateTiles = new byte[,]
		{
			{ 3, 4 }, { 3, 1 }, { 3, 3 }, { 3, 2 },
			{ 4, 4 }, { 4, 1 }, { 4, 3 }, { 4, 2 }
		};

		public static bool StartWildBattleVariant(Player p, List<NpcInfo> mobInfos, ushort background, int variant)
		{
			ForceClear(p.CharID);
			if (p == null || p.isDisconnected() || mobInfos == null || mobInfos.Count == 0) return false;

			BattleSession session = new BattleSession();
			session.Player = p;
			session.Background = background;
			int maxMobs = EnemyGridSlots.GetLength(0);
			for (int i = 0; i < mobInfos.Count && i < maxMobs; i++)
			{
				NpcInfo info = mobInfos[i];
				MobFighter mob = new MobFighter(info.NpcID, info.Name, info.Level, (int)info.HP, (int)info.SP, info.STR, info.CON, info.INT, info.WIS, info.AGI, info.Element);
				mob.GridX = EnemyGridSlots[i, 0];
				mob.GridY = EnemyGridSlots[i, 1];
				session.Mobs.Add(mob);
			}
			_sessions[p.CharID] = session;
			FishingManager.ClearPlayer(p.CharID);
			p.IsFishing = false;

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

		public static bool CanTriggerWildEncounter(Player p)
		{
			if (p == null || p.CurMap == null || p.isDisconnected()) return false;
			if (IsInBattle(p.CharID) || p.MyBattle != null) return false;
			if (IsInPostBattleGrace(p.CharID)) return false;
			if (p.IsPeaceRamenActive()) return false;
			if (p.RemoteCloakRemSec > 0) return false;
			if (p.IsFishing) return false;
			if (p.Flags.HasFlag(PlayerFlag.Warping)) return false;
			if (TradeManager.IsInTrade(p.CharID)) return false;
			if (QuestEventEngine.HasActiveSession(p.CharID)) return false;
			if (p.CurMap.Type == MapType.Tent) return false;
			ushort mapId = (ushort)p.CurMap.MapID;
			if (_safeMaps.Contains(mapId)) return false;
			List<uint> party = PartyManager.GetPartyMembers(p.CharID);
			if (party != null && party.Count > 1 && !PartyManager.IsLeader(p.CharID))
			{
				return false;
			}
			return true;
		}

		public static List<NpcInfo> BuildRoamingMobGroup(ushort mapId, EvNpc mob)
		{
			List<NpcInfo> result = new List<NpcInfo>();
			if (mob == null) return result;
			ushort bgId = 0;
			if (mob.ev != null)
			{
				for (int i = 0; i < mob.ev.Count && bgId == 0; i++)
				{
					EvEvent ev = EveEventLoader.GetEvent(mapId, mob.ev[i]);
					if (ev == null || ev.subs == null) continue;
					for (int si = 0; si < ev.subs.Count && bgId == 0; si++)
					{
						EvSub sub = ev.subs[si];
						if (sub == null || sub.items == null) continue;
						for (int ii = 0; ii < sub.items.Count; ii++)
						{
							EvSubSub ss = sub.items[ii];
							if (ss != null && ss.dialogPtr == 4 && ss.d2 > 0)
							{
								bgId = ss.d2;
								break;
							}
						}
					}
				}
			}
			EvBattleGroup bg = (bgId > 0) ? EveEventLoader.GetBattleGroup(mapId, bgId) : null;
			if (bg != null && bg.mobNpcIds != null && bg.mobNpcIds.Count > 0)
			{
				int maxMobs = EnemyGridSlots.GetLength(0);
				for (int i = 0; i < bg.mobNpcIds.Count && result.Count < maxMobs; i++)
				{
					NpcInfo gm = NpcDatLoader.Get(bg.mobNpcIds[i]);
					if (gm != null && !QuestEventEngine.IsStatefulPropType(gm.Type))
					{
						result.Add(gm);
					}
				}
			}
			if (result.Count == 0)
			{
				NpcInfo fallback = NpcDatLoader.Get(mob.npcId);
				if (fallback != null && !QuestEventEngine.IsStatefulPropType(fallback.Type))
				{
					int cnt = NextRand(1, 4);
					for (int i = 0; i < cnt; i++) result.Add(fallback);
				}
			}
			return result;
		}

		public static void OnStep(Player p)
		{
			if (!CanTriggerWildEncounter(p)) return;

			ushort mapId = (ushort)p.CurMap.MapID;
			if (!GenericMap.HasWildMobs(mapId)) return;

			int threshold = _stepThresholds.GetOrAdd(p.CharID, id => NextRand(14, 26));
			int steps = _stepCounters.AddOrUpdate(p.CharID, 1, (id, cur) => cur + 1);
			if (steps >= threshold)
			{
				_stepCounters[p.CharID] = 0;
				_stepThresholds[p.CharID] = NextRand(14, 26);
				List<NpcInfo> mobs = null;
				List<EvNpc> roaming = GenericMap.GetRoamingWildMobs(mapId);
				if (roaming != null && roaming.Count > 0)
				{
					EvNpc chosen = roaming[NextRand(0, roaming.Count)];
					mobs = BuildRoamingMobGroup(mapId, chosen);
				}
				if (mobs == null || mobs.Count == 0)
				{
					lock (_rngLock)
					{
						mobs = NpcDatLoader.PickWildMobs(mapId, p.Level, _rng);
					}
				}
				if (mobs != null && mobs.Count > 0)
				{
					StartWildBattle(p, mobs, 140);
				}
			}
		}

		public static bool StartWildBattle(Player p, List<NpcInfo> mobInfos, ushort background = 140)
		{
			return StartWildBattle(p, mobInfos, background, null);
		}

		private static void AppendParticipantInit(SendPacket init, BattleParticipant part)
		{
			if (init == null || part == null || part.Player == null) return;
			Player ally = part.Player;
			init.Pack8((byte)eBattleType.normal); // 3 = normal wild battle (sets client +0x1f16 for THIS player!)
			init.Pack8((byte)eFighterType.player);
			init.Pack32(ally.CharID);
			init.Pack16(0);
			init.Pack32(0);
			init.Pack8(part.GridX);
			init.Pack8(part.GridY);
			init.Pack32((uint)Math.Max(1, ally.FullHP));
			init.Pack16((ushort)Math.Min(ushort.MaxValue, Math.Max(0, ally.FullSP)));
			init.Pack32((uint)Math.Max(1, ally.CurHP));
			init.Pack16((ushort)Math.Min(ushort.MaxValue, Math.Max(0, ally.CurSP)));
			init.Pack8(ally.Level);
			init.Pack8((byte)ally.Element);
			init.Pack8((byte)(ally.Reborn ? 1 : 0));
			init.Pack8((byte)ally.Job);
			init.Pack8(0);
			init.Pack8(0);

			if (part.Pet != null)
			{
				init.Pack8((byte)eBattleType.normal);
				init.Pack8((byte)eFighterType.Pet);
				init.Pack32(part.Pet.NpcID);
				init.Pack16(0);
				init.Pack32(ally.CharID);
				init.Pack8(part.PetGridX);
				init.Pack8(part.PetGridY);
				init.Pack32((uint)Math.Max(1, part.Pet.FullHP));
				init.Pack16((ushort)Math.Min(ushort.MaxValue, Math.Max(0, part.Pet.FullSP)));
				init.Pack32((uint)Math.Max(1, part.Pet.CurHP));
				init.Pack16((ushort)Math.Min(ushort.MaxValue, Math.Max(0, part.Pet.CurSP)));
				init.Pack8(part.Pet.Level);
				init.Pack8((byte)part.Pet.Element);
				init.Pack8((byte)(part.Pet.Reborn ? 1 : 0));
				init.Pack8(part.Pet.Job);
				init.Pack8(0);
				init.Pack8(0);
			}
		}

		public static bool StartWildBattle(Player p, List<NpcInfo> mobInfos, ushort background, Action<Player, bool> onFinished)
		{
			return StartWildBattle(p, mobInfos, background, onFinished, (onFinished != null) ? eBattleType.quest : eBattleType.normal);
		}

		public static bool StartWildBattle(Player p, List<NpcInfo> mobInfos, ushort background, Action<Player, bool> onFinished, eBattleType battleType)
		{
			if (p == null || p.isDisconnected() || mobInfos == null || mobInfos.Count == 0)
			{
				return false;
			}
			BattleSession session;
			lock (_startLock)
			{
				if (IsInBattle(p.CharID))
				{
					return false;
				}

				session = new BattleSession();
				session.Player = p;
				session.Background = background;
				session.OnBattleFinished = onFinished;
				session.BattleType = battleType;

				ushort ctxGroupId;
				uint ctxFlags;
				List<EvBattleAlly> ctxAllies;
				if (QuestEventEngine.GetActiveBattleContext(p.CharID, out ctxGroupId, out ctxFlags, out ctxAllies))
				{
					session.QuestBattleGroupId = ctxGroupId;
					session.NoFlee = EvBattleGroupEx.IsNoFleeFlags(ctxFlags);
					session.BattleMustLose = EvBattleGroupEx.IsMustLoseFlags(ctxFlags);
					session.BattleIsBoss = EvBattleGroupEx.IsBossFlags(ctxFlags);
					if (ctxAllies != null && ctxAllies.Count > 0)
					{
						byte[] qaYs = new byte[] { 4, 1, 3, 2 };
						for (int ai = 0; ai < ctxAllies.Count && session.QuestAllies.Count < 4; ai++)
						{
							EvBattleAlly allyDef = ctxAllies[ai];
							if (allyDef == null || allyDef.NpcID == 0) continue;
							NpcInfo allyInfo = NpcDatLoader.Get(allyDef.NpcID);
							if (allyInfo == null) continue;
							MobFighter qa = new MobFighter(
								allyInfo.NpcID,
								allyInfo.Name,
								allyInfo.Level,
								(int)Math.Max(1u, allyInfo.HP),
								(int)allyInfo.SP,
								allyInfo.STR,
								allyInfo.CON,
								allyInfo.INT,
								allyInfo.WIS,
								allyInfo.AGI,
								allyInfo.Element
							);
							qa.SkillIDs = (allyInfo.SkillIDs != null) ? allyInfo.SkillIDs : new ushort[0];
							qa.GridX = 3;
							qa.GridY = qaYs[session.QuestAllies.Count % qaYs.Length];
							session.QuestAllies.Add(qa);
						}
					}
				}

				// Gather party members on the same map (max 4 participants)
				List<Player> partyPlayers = new List<Player>();
				partyPlayers.Add(p);
				List<uint> partyIds = PartyManager.GetPartyMembers(p.CharID);
				if (partyIds != null && partyIds.Count > 1 && cGlobal.gCharacterDataBase != null)
				{
					for (int i = 0; i < partyIds.Count && partyPlayers.Count < 4; i++)
					{
						uint mId = partyIds[i];
						if (mId == p.CharID) continue;
						Player mate = cGlobal.gCharacterDataBase.GetOnlinePlayer(mId);
						if (mate == null || mate.isDisconnected() || IsInBattle(mate.CharID)) continue;
						if (p.CurMap != null && mate.CurMap != null && p.CurMap.MapID != mate.CurMap.MapID) continue;
						partyPlayers.Add(mate);
					}
				}

				byte[] allyYs = new byte[] { 2, 3, 1, 4 };
				for (int i = 0; i < partyPlayers.Count; i++)
				{
					Player ally = partyPlayers[i];
					if (ally.CurHP <= 0)
					{
						ally.CurHP = Math.Max(1, ally.FullHP / 4);
					}
					BattleParticipant part = new BattleParticipant();
					part.Index = i;
					part.Player = ally;
					part.GridX = 4;
					part.GridY = allyYs[i];
					PetData activePet = ally.GetActivePet();
					if (activePet != null && activePet.CurHP > 0)
					{
						PetHelper.HydrateLoadedPets(ally);
						part.Pet = activePet;
						part.PetGridX = 3;
						part.PetGridY = allyYs[i];
					}
					session.Participants.Add(part);
				}
				session.Pet = session.Participants[0].Pet;
				session.PlayerGridX = session.Participants[0].GridX;
				session.PlayerGridY = session.Participants[0].GridY;
				session.PetGridX = session.Participants[0].PetGridX;
				session.PetGridY = session.Participants[0].PetGridY;

				// Place mobs on valid 1-based enemy grid (X in {1,2}, Y in {1..4}; front col first, then back col)
				int maxMobs = EnemyGridSlots.GetLength(0);
				for (int i = 0; i < mobInfos.Count && i < maxMobs; i++)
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
					mob.GridX = EnemyGridSlots[i, 0];
					mob.GridY = EnemyGridSlots[i, 1];
					session.Mobs.Add(mob);
					session.MobNpcInfos[mob] = info;
				}

				// Ensure QuestAllies do not overlap any participant/pet grid tiles
				if (session.QuestAllies.Count > 0)
				{
					HashSet<int> usedAllyTiles = new HashSet<int>();
					for (int i = 0; i < session.Participants.Count; i++)
					{
						BattleParticipant pt = session.Participants[i];
						usedAllyTiles.Add(((int)pt.GridX << 8) | pt.GridY);
						if (pt.Pet != null) usedAllyTiles.Add(((int)pt.PetGridX << 8) | pt.PetGridY);
					}
					for (int ai = 0; ai < session.QuestAllies.Count; ai++)
					{
						MobFighter qa = session.QuestAllies[ai];
						for (int ci = 0; ci < QuestAllyCandidateTiles.GetLength(0); ci++)
						{
							int key = ((int)QuestAllyCandidateTiles[ci, 0] << 8) | QuestAllyCandidateTiles[ci, 1];
							if (usedAllyTiles.Add(key))
							{
								qa.GridX = QuestAllyCandidateTiles[ci, 0];
								qa.GridY = QuestAllyCandidateTiles[ci, 1];
								break;
							}
						}
					}
				}

				for (int i = 0; i < session.Participants.Count; i++)
				{
					BattleParticipant part = session.Participants[i];
					_sessions[part.Player.CharID] = session;
					FishingManager.ClearPlayer(part.Player.CharID);
					part.Player.IsFishing = false;
					part.Player.SetSitting(false);
				}
			}

			Log(string.Format("StartWildBattle char={0} party={1} map={2} mobs=[{3}]",
				p.CharID,
				session.Participants.Count,
				p.CurMap != null ? p.CurMap.MapID : 0,
				string.Join(",", session.Mobs.Select(m => m.ID + "(Lv" + m.Level + " HP" + m.MaxHP + ")").ToArray())));

			// 1. Broadcast map battle icon (AC 11,4) to other players
			for (int i = 0; i < session.Participants.Count; i++)
			{
				Player ally = session.Participants[i].Player;
				if (ally.CurMap != null)
				{
					SendPacket mapIcon = new SendPacket();
					mapIcon.Pack8(11);
					mapIcon.Pack8(4);
					mapIcon.Pack8(2);
					mapIcon.Pack32(ally.CharID);
					mapIcon.Pack16(0);
					mapIcon.Pack8((byte)eBattleType.normal);
					ally.CurMap.Broadcast(mapIcon, "Ex", ally.CharID);
				}
			}

			// 2. Send AC 11,250 (Enter battle + fighter list, exact 32-byte fighter stride)
			// Pack each recipient FIRST in their own AC 11,250 packet so client FUN_007853e0
			// allocates slot 1 (fighter+0x48 == 1), which FUN_0078fc30 requires to exit battle cleanly!
			for (int r = 0; r < session.Participants.Count; r++)
			{
				BattleParticipant recipient = session.Participants[r];
				if (recipient == null || recipient.Player == null || recipient.Player.isDisconnected()) continue;

				SendPacket init = new SendPacket();
				init.Pack8(11);
				init.Pack8(250);
				init.Pack16(session.Background);

				AppendParticipantInit(init, recipient);
				for (int i = 0; i < session.Participants.Count; i++)
				{
					BattleParticipant other = session.Participants[i];
					if (other != recipient)
					{
						AppendParticipantInit(init, other);
					}
				}

				// Quest ally NPC fighter entries (32 bytes each)
				for (int ai = 0; ai < session.QuestAllies.Count; ai++)
				{
					MobFighter qa = session.QuestAllies[ai];
					init.Pack8((byte)eBattleType.normal);
					init.Pack8((byte)eFighterType.Npc_Mob);
					init.Pack32(qa.ID);
					init.Pack16(0);
					init.Pack32(0);
					init.Pack8(qa.GridX);
					init.Pack8(qa.GridY);
					init.Pack32((uint)qa.MaxHP);
					init.Pack16((ushort)Math.Max(0, (int)qa.MaxSP));
					init.Pack32((uint)qa.CurHP);
					init.Pack16((ushort)Math.Max(0, qa.CurSP));
					init.Pack8(qa.Level);
					init.Pack8((byte)qa.Element);
					init.Pack8(0);
					init.Pack8(0);
					init.Pack8(0);
					init.Pack8(0);
				}

				// Mob fighter entries (32 bytes each, battleType=3, fighterType=7)
				foreach (MobFighter m in session.Mobs)
				{
					init.Pack8((byte)eBattleType.normal);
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
				}
				recipient.Player.Send(init);
			}

			// 2.5 Set battle round duration (AC 11,10,1 -> sets client [gBattleObj+0xCE2] = 20 seconds!)
			BroadcastSession(session, Tools.FromFormat("bbb", 11, 10, 1));

			// 3. Start first round (AC 51,1 + 2-byte AC 52,1)
			StartRound(session, true);
			InvokePendingFinishCallback(session);
			return true;
		}

		private static void StartRound(BattleSession session, bool send52 = true)
		{
			if (session == null) return;
			lock (session.Sync)
			{
				if (session.Ended) return;
				session.PlayerDefending = false;
				session.PetDefending = false;
				session.PendingPlayerCmd = null;
				session.PendingPetCmd = null;
				if (session.PlayerShieldTurns > 0) session.PlayerShieldTurns--;
				if (session.PlayerAtkBuffTurns > 0) session.PlayerAtkBuffTurns--;
				if (session.PlayerHotFireBuffTurns > 0) session.PlayerHotFireBuffTurns--;
				if (session.PlayerFireCondenseBuffTurns > 0) session.PlayerFireCondenseBuffTurns--;
				if (session.PlayerSpdBuffTurns > 0) session.PlayerSpdBuffTurns--;
				DecrementMobShields(session);

				for (int i = 0; i < session.Participants.Count; i++)
				{
					BattleParticipant part = session.Participants[i];
					part.Defending = false;
					part.PetDefending = false;
					part.Guarding = false;
					part.GuardTargetGridX = 0;
					part.GuardTargetGridY = 0;
					part.PetGuarding = false;
					part.PetGuardTargetGridX = 0;
					part.PetGuardTargetGridY = 0;
					part.PendingPlayerCmd = null;
					part.PendingPetCmd = null;
					if (part.ShieldTurns > 0) part.ShieldTurns--;
					if (part.AtkBuffTurns > 0) part.AtkBuffTurns--;
					if (part.HotFireBuffTurns > 0) part.HotFireBuffTurns--;
					if (part.FireCondenseBuffTurns > 0) part.FireCondenseBuffTurns--;
					if (part.SpdBuffTurns > 0) part.SpdBuffTurns--;
					if (part.PetShieldTurns > 0) part.PetShieldTurns--;
					if (part.PetAtkBuffTurns > 0) part.PetAtkBuffTurns--;
					if (part.PetHotFireBuffTurns > 0) part.PetHotFireBuffTurns--;
					if (part.PetFireCondenseBuffTurns > 0) part.PetFireCondenseBuffTurns--;
					if (part.PetSpdBuffTurns > 0) part.PetSpdBuffTurns--;
				}

				ProcessRoundStartStatuses(session);
				if (session.Mobs.Count > 0 && session.Mobs.All(m => m.CurHP <= 0))
				{
					FinishBattle(session, true, false);
					return;
				}
				if (!AnyParticipantAlive(session))
				{
					FinishBattle(session, false, false);
					return;
				}

				session.WaitingForAction = true;
				session.WaitingForAnim = false;
				session.TurnQueue.Clear();
				session.RoundDeadline = DateTime.Now.AddSeconds(21);

				for (int i = 0; i < session.Participants.Count; i++)
				{
					BattleParticipant part = session.Participants[i];
					if (part.Fled || part.Player == null || part.Player.isDisconnected()) continue;
					BroadcastBattleStat(session, part.GridX, part.GridY, 25, Math.Max(0, part.Player.CurHP));
					BroadcastBattleStat(session, part.GridX, part.GridY, 26, Math.Max(0, part.Player.CurSP));
					if (part.Pet != null && part.Pet.CurHP > 0)
					{
						BroadcastBattleStat(session, part.PetGridX, part.PetGridY, 25, Math.Max(0, part.Pet.CurHP));
						BroadcastBattleStat(session, part.PetGridX, part.PetGridY, 26, Math.Max(0, part.Pet.CurSP));
					}
				}
				for (int ai = 0; ai < session.QuestAllies.Count; ai++)
				{
					MobFighter qa = session.QuestAllies[ai];
					if (qa != null && qa.CurHP > 0)
					{
						BroadcastBattleStat(session, qa.GridX, qa.GridY, 25, Math.Max(0, qa.CurHP));
					}
				}
				foreach (MobFighter m in session.Mobs)
				{
					if (m.CurHP > 0)
					{
						BroadcastBattleStat(session, m.GridX, m.GridY, 25, Math.Max(0, m.CurHP));
					}
				}
				if (send52)
				{
					BroadcastSession(session, Tools.FromFormat("bbb", 11, 10, 1));
					BroadcastSession(session, Tools.FromFormat("bb", 52, 1));
				}
			}
		}

		private static void BroadcastBattleStat(BattleSession session, byte gx, byte gy, byte statType, int val)
		{
			SendPacket pkt = new SendPacket();
			pkt.Pack8(51);
			pkt.Pack8(1);
			pkt.Pack8(gx);
			pkt.Pack8(gy);
			pkt.Pack8(statType);
			pkt.Pack32((uint)Math.Max(0, val));
			pkt.Pack32(0);
			BroadcastSession(session, pkt);
		}

		private static void SyncBattleActorHp(BattleSession session, BattleParticipant part, bool isPet)
		{
			if (session == null || part == null) return;
			if (isPet)
			{
				if (part.Pet == null) return;
				int hp = Math.Max(0, part.Pet.CurHP);
				BroadcastBattleStat(session, part.PetGridX, part.PetGridY, EffectCodeHp, hp);
				if (part.Player != null) part.Player.SendPetStat(part.Pet.Slot, EffectCodeHp, hp, 0);
			}
			else
			{
				if (part.Player == null) return;
				BroadcastBattleStat(session, part.GridX, part.GridY, EffectCodeHp, Math.Max(0, part.Player.CurHP));
			}
		}

		private static void SyncBattleActorSp(BattleSession session, BattleParticipant part, bool isPet)
		{
			if (session == null || part == null) return;
			if (isPet)
			{
				if (part.Pet == null) return;
				int sp = Math.Max(0, part.Pet.CurSP);
				BroadcastBattleStat(session, part.PetGridX, part.PetGridY, EffectCodeSp, sp);
				if (part.Player != null) part.Player.SendPetStat(part.Pet.Slot, EffectCodeSp, sp, 0);
			}
			else
			{
				if (part.Player == null) return;
				BroadcastBattleStat(session, part.GridX, part.GridY, EffectCodeSp, Math.Max(0, part.Player.CurSP));
			}
		}

		private static void SyncMobHp(BattleSession session, MobFighter mob)
		{
			if (session == null || mob == null) return;
			BroadcastBattleStat(session, mob.GridX, mob.GridY, EffectCodeHp, Math.Max(0, mob.CurHP));
		}

		private static void SyncAttackBlockMobStats(BattleSession session, ComboActionBlock block)
		{
			if (session == null || block == null || block.Targets == null || session.Mobs == null) return;
			for (int i = 0; i < block.Targets.Count; i++)
			{
				BattleTargetResult tr = block.Targets[i];
				if (tr == null || tr.Hit == 0) continue;
				MobFighter mob = null;
				for (int mi = 0; mi < session.Mobs.Count; mi++)
				{
					MobFighter cand = session.Mobs[mi];
					if (cand != null && cand.GridX == tr.DstX && cand.GridY == tr.DstY)
					{
						mob = cand;
						break;
					}
				}
				if (mob == null) continue;
				SyncMobHp(session, mob);
				if (tr.Effects != null)
				{
					for (int ei = 0; ei < tr.Effects.Count; ei++)
					{
						BattleEffect ef = tr.Effects[ei];
						if (ef != null && ef.DmgType == EffectCodeSp && ef.Amount > 0)
						{
							BroadcastBattleStat(session, mob.GridX, mob.GridY, EffectCodeSp, Math.Max(0, mob.CurSP));
							break;
						}
					}
				}
			}
		}

		private static void BroadcastBattleStatusVisualSlot(BattleSession session, byte gx, byte gy, byte slotType, ushort skillId)
		{
			if (session == null || slotType == 0) return;
			SendPacket pkt = new SendPacket();
			pkt.Pack8(53);
			pkt.Pack8(1);
			pkt.Pack8(gx);
			pkt.Pack8(gy);
			pkt.Pack8(slotType);
			pkt.Pack16(skillId);
			BroadcastSession(session, pkt);
		}

		private static void BroadcastBattleStatusVisual(BattleSession session, byte gx, byte gy, BattleStatusType status, ushort skillId)
		{
			if (session == null) return;
			byte slotType = GetStatusVisualSlotType(status);
			if (slotType == 0) return;
			BroadcastBattleStatusVisualSlot(session, gx, gy, slotType, skillId);
		}

		private static void ApplyStatusAndBroadcastVisual(BattleSession session, BattleStatusState st, byte gx, byte gy, BattleStatusType status, int turns, ushort skillId)
		{
			if (st == null || status == BattleStatusType.None || turns <= 0) return;
			if (st.IsStatusImmune()) return;
			st.Apply(status, turns);
			if (st.Has(status))
			{
				ushort visualSkill = (skillId != 0) ? skillId : GetDefaultStatusVisualSkillId(status);
				st.SetVisualSkill(status, visualSkill);
				BroadcastBattleStatusVisual(session, gx, gy, status, visualSkill);
			}
		}

		private static void SyncRemovedStatusesVisual(BattleSession session, BattleStatusState st, byte gx, byte gy, List<BattleStatusType> removedStatuses)
		{
			if (session == null || removedStatuses == null || removedStatuses.Count == 0) return;
			bool[] handledSlot = new bool[4];
			for (int i = 0; i < removedStatuses.Count; i++)
			{
				byte slotType = GetStatusVisualSlotType(removedStatuses[i]);
				if (slotType == 0 || slotType >= handledSlot.Length || handledSlot[slotType]) continue;
				handledSlot[slotType] = true;
				BattleStatusType remaining = (st != null) ? st.FindActiveStatusInSlot(slotType) : BattleStatusType.None;
				if (remaining != BattleStatusType.None)
				{
					BroadcastBattleStatusVisual(session, gx, gy, remaining, st.GetVisualSkill(remaining));
				}
				else
				{
					BroadcastBattleStatusVisualSlot(session, gx, gy, slotType, 0);
				}
			}
		}

		private static void RemoveStatusAndSyncVisual(BattleSession session, BattleStatusState st, byte gx, byte gy, BattleStatusType status)
		{
			if (st == null || status == BattleStatusType.None) return;
			if (!st.Remove(status)) return;
			byte slotType = GetStatusVisualSlotType(status);
			if (slotType == 0) return;
			BattleStatusType remaining = st.FindActiveStatusInSlot(slotType);
			if (remaining != BattleStatusType.None)
			{
				BroadcastBattleStatusVisual(session, gx, gy, remaining, st.GetVisualSkill(remaining));
			}
			else
			{
				BroadcastBattleStatusVisualSlot(session, gx, gy, slotType, 0);
			}
		}

		private static void ClearStatusesAndSyncVisual(BattleSession session, BattleStatusState st, byte gx, byte gy, bool preserveNoRevive, bool negativeOnly)
		{
			if (st == null) return;
			List<BattleStatusType> active = st.GetActiveStatuses();
			if (negativeOnly) st.ClearNegativeStatuses();
			else if (preserveNoRevive) st.ClearAllPreserveNoRevive();
			else st.ClearAll();
			if (active.Count > 0)
			{
				SyncRemovedStatusesVisual(session, st, gx, gy, active);
			}
		}

		private static void ClearTurnStatusesAndSyncVisual(BattleSession session, BattleStatusState st, byte gx, byte gy)
		{
			if (st == null) return;
			List<BattleStatusType> active = st.GetActiveStatuses();
			st.Clear();
			if (active.Count > 0)
			{
				SyncRemovedStatusesVisual(session, st, gx, gy, active);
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

		public static bool IsBasicAttackSkill(ushort skillId)
		{
			return SkillDatLoader.IsBasicAttackSkill(skillId);
		}

		private static ushort ResolveWeaponBasicAttackSkillByTypeAndName(byte itemType, string itemName)
		{
			if (!string.IsNullOrEmpty(itemName) && itemName.IndexOf("\u706b\u7bad\u7b52", StringComparison.Ordinal) >= 0)
			{
				return 10026;
			}
			switch (itemType)
			{
				case 1: // Katana / Blade
				case 2: // Sword
					return 10002;
				case 3: // Spear / Lance
					return 10005;
				case 4: // Bow
					return 10006;
				case 5: // Wand / Staff
				case 10: // Fan / Magic implement
					return 10004;
				case 6: // Claw
					return 10001;
				case 8: // Axe
				case 9: // Club / Hammer
					return 10003;
				case 11: // Gun / Rifle
					return 10007;
				default:
					return 10001;
			}
		}

		public static ushort ResolveWeaponBasicAttackSkill(Player p)
		{
			if (p == null)
			{
				return 10001;
			}
			Equip weapon = p[(byte)3];
			if (weapon == null || weapon.ItemID == 0)
			{
				return 10001;
			}
			byte itemType = (byte)weapon.Type;
			string itemName = weapon.Name;
			ItemPriceInfo info = ItemDatLoader.Get(weapon.ItemID);
			if (info != null)
			{
				if (itemType == 0)
				{
					itemType = info.Type;
				}
				if (string.IsNullOrEmpty(itemName))
				{
					itemName = info.Name;
				}
			}
			return ResolveWeaponBasicAttackSkillByTypeAndName(itemType, itemName);
		}

		public static ushort ResolvePetBasicAttackSkill(PetData pet)
		{
			if (pet == null || pet.EquipIds == null || pet.EquipIds.Length < 3)
			{
				return 10001;
			}
			ushort weaponId = pet.EquipIds[2];
			if (weaponId == 0)
			{
				return 10001;
			}
			ItemPriceInfo info = ItemDatLoader.Get(weaponId);
			if (info != null)
			{
				return ResolveWeaponBasicAttackSkillByTypeAndName(info.Type, info.Name);
			}
			return 10001;
		}

		public static bool IsBuiltInBattleSkill(ushort skillId)
		{
			return IsBasicAttackSkill(skillId) ||
				skillId == 10008 || skillId == 10009 || skillId == 10024 || skillId == 10025 ||
				skillId == 18001 || skillId == 60041 ||
				skillId == 60021 || skillId == 60029 || skillId == 60031 || skillId == 17001 || skillId == 17003;
		}

		private static bool PetHasSkill(PetData pet, ushort skillId)
		{
			if (pet == null || pet.SkillIDs == null || skillId == 0) return false;
			for (int i = 0; i < pet.SkillIDs.Length; i++)
			{
				if (pet.SkillIDs[i] == skillId) return true;
			}
			return false;
		}

		private static int GetPetSkillLevel(PetData pet, ushort skillId)
		{
			if (pet == null || pet.SkillIDs == null || pet.SkillLvs == null || skillId == 0) return 1;
			for (int i = 0; i < pet.SkillIDs.Length && i < pet.SkillLvs.Length; i++)
			{
				if (pet.SkillIDs[i] == skillId)
				{
					return Math.Max(1, (int)pet.SkillLvs[i]);
				}
			}
			return 1;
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
				BattleParticipant part = FindParticipant(session, p.CharID);
				if (part == null || part.Fled || part.Player == null || part.Player.isDisconnected())
				{
					return;
				}

				bool isPlayerCmd = (srcX == part.GridX && srcY == part.GridY);
				bool isPetCmd = (part.Pet != null && srcX == part.PetGridX && srcY == part.PetGridY);
				if (!isPlayerCmd && !isPetCmd)
				{
					ApplySafeFallbackActionLocked(session, part, srcX, srcY, "OnPlayerAction desynced grid");
					if (AllParticipantsReady(session))
					{
						session.WaitingForAction = false;
						ResolveRoundFromPending(session);
					}
					return;
				}
				if (isPetCmd)
				{
					if (part.Pet == null || part.Pet.CurHP <= 0)
					{
						return;
					}
					if (skillId == 0 || (!IsBuiltInBattleSkill(skillId) && !PetHasSkill(part.Pet, skillId)))
					{
						skillId = ResolvePetBasicAttackSkill(part.Pet);
					}
				}
				else
				{
					if (part.Player == null || part.Player.CurHP <= 0)
					{
						return;
					}
					if (skillId == 0 || (!IsBuiltInBattleSkill(skillId) && !part.Player.HasSkill(skillId)))
					{
						skillId = ResolveWeaponBasicAttackSkill(part.Player);
					}
				}
				Log(string.Format("Action char={0} pet={1} src=({2},{3}) dst=({4},{5}) skill={6}",
					p.CharID, isPetCmd, srcX, srcY, dstX, dstY, skillId));

				PendingTurn cmd = new PendingTurn();
				cmd.ActorIndex = isPetCmd ? -1 : 0;
				cmd.ParticipantIndex = part.Index;
				cmd.DstX = dstX;
				cmd.DstY = dstY;
				cmd.SkillId = skillId;

				if (isPetCmd)
				{
					part.PendingPetCmd = cmd;
					if (part.Index == 0) session.PendingPetCmd = cmd;
					BroadcastSession(session, Tools.FromFormat("bbbb", 53, 5, part.PetGridX, part.PetGridY));
				}
				else
				{
					part.PendingPlayerCmd = cmd;
					if (part.Index == 0) session.PendingPlayerCmd = cmd;
					BroadcastSession(session, Tools.FromFormat("bbbb", 53, 5, part.GridX, part.GridY));
				}

				if (AllParticipantsReady(session))
				{
					session.WaitingForAction = false;
					ResolveRoundFromPending(session);
				}
			}
			InvokePendingFinishCallback(session);
		}

		public static bool TryUseBattleDelayClock(Player p)
		{
			BattleSession session;
			if (p == null || p.CurHP <= 0 || p.Inv == null || !_sessions.TryGetValue(p.CharID, out session) || session == null)
			{
				return false;
			}
			lock (session.Sync)
			{
				if (!session.WaitingForAction)
				{
					return false;
				}
				BattleParticipant part = FindParticipant(session, p.CharID);
				if (part == null || part.Fled || part.Player == null || part.Player.isDisconnected())
				{
					return false;
				}
				byte clkSlot = 0;
				for (byte s = 1; s <= 50; s++)
				{
					InvItem cand = p.Inv[s];
					if (cand != null && cand.ItemID == 34166 && cand.Ammt > 0)
					{
						clkSlot = s;
						break;
					}
				}
				if (clkSlot == 0 || p.Inv.RemoveItem(clkSlot, 1, true) == null)
				{
					return false;
				}
				DateTime nowClk = DateTime.Now;
				DateTime baseDeadline = (session.RoundDeadline > nowClk) ? session.RoundDeadline : nowClk;
				session.RoundDeadline = baseDeadline.AddSeconds(20);
				SendBattleChatNotice(p, "[戰鬥] 使用 延時鐘，本回合思考時間延長 20 秒！");
				if (Player.OnPlayerDirty != null && p.CharID > 0) Player.OnPlayerDirty(p.CharID, p);
				Log(string.Format("AC 23,107 34166 extended RoundDeadline +20s char={0} slot={1}", p.CharID, clkSlot));
				return true;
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
				BattleParticipant part = FindParticipant(session, p.CharID);
				if (part == null || part.Fled || part.Player == null || part.Player.isDisconnected())
				{
					return;
				}

				// 34166 延時鐘: immediately extend round think deadline by +20s without consuming the player's action slot
				if (itemId == 34166 && part.Player != null && part.Player.CurHP > 0 && part.Player.Inv != null)
				{
					byte clkSlot = 0;
					if (invSlot >= 1 && invSlot <= 50 && part.Player.Inv[invSlot] != null && part.Player.Inv[invSlot].ItemID == 34166 && part.Player.Inv[invSlot].Ammt > 0)
					{
						clkSlot = invSlot;
					}
					else
					{
						for (byte s = 1; s <= 50; s++)
						{
							InvItem cand = part.Player.Inv[s];
							if (cand != null && cand.ItemID == 34166 && cand.Ammt > 0) { clkSlot = s; break; }
						}
					}
					if (clkSlot > 0 && part.Player.Inv.RemoveItem(clkSlot, 1, true) != null)
					{
						DateTime nowClk = DateTime.Now;
						DateTime baseDeadline = (session.RoundDeadline > nowClk) ? session.RoundDeadline : nowClk;
						session.RoundDeadline = baseDeadline.AddSeconds(20);
						SendBattleChatNotice(p, "[戰鬥] 使用 延時鐘，本回合思考時間延長 20 秒！");
						if (Player.OnPlayerDirty != null && p.CharID > 0) Player.OnPlayerDirty(p.CharID, p);
						Log(string.Format("Battle item 34166 extended RoundDeadline +20s char={0} slot={1}", p.CharID, clkSlot));
						return;
					}
				}

				bool isPlayerCmd = (srcX == part.GridX && srcY == part.GridY);
				bool isPetCmd = (part.Pet != null && srcX == part.PetGridX && srcY == part.PetGridY);
				if (!isPlayerCmd && !isPetCmd)
				{
					ApplySafeFallbackActionLocked(session, part, srcX, srcY, "OnPlayerUseItem desynced grid");
					if (AllParticipantsReady(session))
					{
						session.WaitingForAction = false;
						ResolveRoundFromPending(session);
					}
					return;
				}
				if (isPetCmd)
				{
					if (part.Pet == null || part.Pet.CurHP <= 0)
					{
						return;
					}
				}
				else
				{
					if (part.Player == null || part.Player.CurHP <= 0)
					{
						return;
					}
				}
				Log(string.Format("UseItem char={0} pet={1} src=({2},{3}) dst=({4},{5}) item={6} slot={7}",
					p.CharID, isPetCmd, srcX, srcY, dstX, dstY, itemId, invSlot));

				PendingTurn cmd = new PendingTurn();
				cmd.ActorIndex = isPetCmd ? -1 : 0;
				cmd.ParticipantIndex = part.Index;
				cmd.DstX = dstX;
				cmd.DstY = dstY;
				cmd.SkillId = 10024;
				cmd.IsItemUse = true;
				cmd.ItemId = itemId;
				cmd.InvSlot = invSlot;

				if (isPetCmd)
				{
					part.PendingPetCmd = cmd;
					if (part.Index == 0) session.PendingPetCmd = cmd;
					BroadcastSession(session, Tools.FromFormat("bbbb", 53, 5, part.PetGridX, part.PetGridY));
				}
				else
				{
					part.PendingPlayerCmd = cmd;
					if (part.Index == 0) session.PendingPlayerCmd = cmd;
					BroadcastSession(session, Tools.FromFormat("bbbb", 53, 5, part.GridX, part.GridY));
				}

				if (AllParticipantsReady(session))
				{
					session.WaitingForAction = false;
					ResolveRoundFromPending(session);
				}
			}
			InvokePendingFinishCallback(session);
		}

		public static void OnPlayerInvalidActionFallback(Player p, byte srcX, byte srcY, string reason)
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
				BattleParticipant part = FindParticipant(session, p.CharID);
				if (part == null || part.Fled || part.Player == null || part.Player.isDisconnected())
				{
					return;
				}
				ApplySafeFallbackActionLocked(session, part, srcX, srcY, reason);
				if (AllParticipantsReady(session))
				{
					session.WaitingForAction = false;
					ResolveRoundFromPending(session);
				}
			}
			InvokePendingFinishCallback(session);
		}

		private static void ApplySafeFallbackActionLocked(BattleSession session, BattleParticipant part, byte srcX, byte srcY, string reason)
		{
			if (session == null || part == null || part.Player == null) return;
			Log(string.Format("WARN InvalidActionFallback char={0} src=({1},{2}) reason={3}", part.Player.CharID, srcX, srcY, reason ?? "unknown"));
			MobFighter targetMob = null;
			for (int mi = 0; mi < session.Mobs.Count; mi++)
			{
				if (session.Mobs[mi] != null && session.Mobs[mi].CurHP > 0)
				{
					targetMob = session.Mobs[mi];
					break;
				}
			}
			if (part.Player.CurHP > 0 && part.PendingPlayerCmd == null)
			{
				PendingTurn cmd = new PendingTurn();
				cmd.ActorIndex = 0;
				cmd.ParticipantIndex = part.Index;
				cmd.DstX = (targetMob != null) ? targetMob.GridX : part.GridX;
				cmd.DstY = (targetMob != null) ? targetMob.GridY : part.GridY;
				cmd.SkillId = (targetMob != null) ? ResolveWeaponBasicAttackSkill(part.Player) : (ushort)18002;
				part.PendingPlayerCmd = cmd;
				if (part.Index == 0) session.PendingPlayerCmd = cmd;
				BroadcastSession(session, Tools.FromFormat("bbbb", 53, 5, part.GridX, part.GridY));
			}
			else if (part.Pet != null && part.Pet.CurHP > 0 && part.PendingPetCmd == null)
			{
				PendingTurn cmd = new PendingTurn();
				cmd.ActorIndex = -1;
				cmd.ParticipantIndex = part.Index;
				cmd.DstX = (targetMob != null) ? targetMob.GridX : part.PetGridX;
				cmd.DstY = (targetMob != null) ? targetMob.GridY : part.PetGridY;
				cmd.SkillId = (targetMob != null) ? ResolvePetBasicAttackSkill(part.Pet) : (ushort)18002;
				part.PendingPetCmd = cmd;
				if (part.Index == 0) session.PendingPetCmd = cmd;
				BroadcastSession(session, Tools.FromFormat("bbbb", 53, 5, part.PetGridX, part.PetGridY));
			}
		}

		public static bool OnPlayerPetSwitch(Player p, PetData newPet)
		{
			BattleSession session;
			if (p == null || !_sessions.TryGetValue(p.CharID, out session))
			{
				return false;
			}

			bool handled = false;
			lock (session.Sync)
			{
				BattleParticipant part = FindParticipant(session, p.CharID);
				if (part == null || part.Fled)
				{
					return false;
				}
				if (!session.WaitingForAction || part.Player == null || part.Player.CurHP <= 0 || (newPet != null && part.Pet == newPet))
				{
					return false;
				}

				if (newPet == null)
				{
					// Rest / recall pet in battle
					if (part.Pet != null)
					{
						BroadcastSession(session, Tools.FromFormat("bbbb", 11, 1, part.PetGridX, part.PetGridY));
						Log(string.Format("BattlePetRest char={0} oldPet={1} grid=({2},{3})",
							p.CharID, part.Pet.NpcID, part.PetGridX, part.PetGridY));
						part.Pet = null;
						part.PendingPetCmd = null;
						part.PetDefending = false;
						part.PetDeathProcessed = false;
						part.PetStatus.ClearAll();
						if (part.Index == 0)
						{
							session.Pet = null;
							session.PendingPetCmd = null;
							session.PetDefending = false;
						}
					}

					if (session.WaitingForAction)
					{
						if (part.PendingPlayerCmd == null)
						{
							PendingTurn skipPlayer = new PendingTurn();
							skipPlayer.ActorIndex = 0;
							skipPlayer.ParticipantIndex = part.Index;
							skipPlayer.IsSkipTurn = true;
							part.PendingPlayerCmd = skipPlayer;
							if (part.Index == 0) session.PendingPlayerCmd = skipPlayer;
							BroadcastSession(session, Tools.FromFormat("bbbb", 53, 5, part.GridX, part.GridY));
						}
						if (AllParticipantsReady(session))
						{
							session.WaitingForAction = false;
							ResolveRoundFromPending(session);
						}
					}
					handled = true;
				}
				else
				{
					// Deploy / switch pet in battle
					if (newPet.CurHP <= 0)
					{
						return false;
					}
					PetHelper.HydrateLoadedPets(p);

					if (part.Pet != null)
					{
						BroadcastSession(session, Tools.FromFormat("bbbb", 11, 1, part.PetGridX, part.PetGridY));
					}

					part.Pet = newPet;
					part.PetGridX = 3;
					part.PetGridY = part.GridY;
					part.PetDefending = false;
					part.PetDeathProcessed = false;
					part.PetStatus.ClearAll();
					if (part.Index == 0)
					{
						session.Pet = newPet;
						session.PetGridX = part.PetGridX;
						session.PetGridY = part.PetGridY;
						session.PetDefending = false;
					}

					// Spawn pet into active battle via RECV AC=11 sub=5 (FUN_00783a14: battleType + 31-byte fighter block)
					SendPacket spawn = new SendPacket();
					spawn.Pack8(11);
					spawn.Pack8(5);
					spawn.Pack8((byte)eBattleType.normal);
					spawn.Pack8((byte)eFighterType.Pet);
					spawn.Pack32(newPet.NpcID);
					spawn.Pack16(0);
					spawn.Pack32(p.CharID);
					spawn.Pack8(part.PetGridX);
					spawn.Pack8(part.PetGridY);
					spawn.Pack32((uint)Math.Max(1, newPet.FullHP));
					spawn.Pack16((ushort)Math.Min(ushort.MaxValue, Math.Max(0, newPet.FullSP)));
					spawn.Pack32((uint)Math.Max(1, newPet.CurHP));
					spawn.Pack16((ushort)Math.Min(ushort.MaxValue, Math.Max(0, newPet.CurSP)));
					spawn.Pack8(newPet.Level);
					spawn.Pack8((byte)newPet.Element);
					spawn.Pack8((byte)(newPet.Reborn ? 1 : 0));
					spawn.Pack8(newPet.Job);
					spawn.Pack16(0);
					BroadcastSession(session, spawn);

					Log(string.Format("BattlePetDeploy char={0} pet={1} grid=({2},{3}) hp={4}/{5}",
						p.CharID, newPet.NpcID, part.PetGridX, part.PetGridY, newPet.CurHP, newPet.FullHP));

					if (session.WaitingForAction)
					{
						if (part.PendingPlayerCmd == null)
						{
							PendingTurn skipPlayer = new PendingTurn();
							skipPlayer.ActorIndex = 0;
							skipPlayer.ParticipantIndex = part.Index;
							skipPlayer.IsSkipTurn = true;
							part.PendingPlayerCmd = skipPlayer;
							if (part.Index == 0) session.PendingPlayerCmd = skipPlayer;
							BroadcastSession(session, Tools.FromFormat("bbbb", 53, 5, part.GridX, part.GridY));
						}
						PendingTurn skipPet = new PendingTurn();
						skipPet.ActorIndex = -1;
						skipPet.ParticipantIndex = part.Index;
						skipPet.IsSkipTurn = true;
						part.PendingPetCmd = skipPet;
						if (part.Index == 0) session.PendingPetCmd = skipPet;
						BroadcastSession(session, Tools.FromFormat("bbbb", 53, 5, part.PetGridX, part.PetGridY));

						if (AllParticipantsReady(session))
						{
							session.WaitingForAction = false;
							ResolveRoundFromPending(session);
						}
					}
					handled = true;
				}
			}
			if (handled)
			{
				InvokePendingFinishCallback(session);
			}
			return handled;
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
			InvokePendingFinishCallback(session);
		}

		private static bool IsComboEligible(BattleSession session, PendingTurn turn)
		{
			if (turn == null || turn.ActorIndex > 0 || turn.IsItemUse)
			{
				return false;
			}
			BattleStatusState actorStatus = GetTurnStatus(session, turn);
			if (actorStatus != null && (actorStatus.IsTurnSkipped() || actorStatus.IsConfused()))
			{
				return false;
			}
			if (turn.SkillId == 18001 || turn.SkillId == 60041 ||
				turn.SkillId == 60021 || turn.SkillId == 60029 || turn.SkillId == 60031 ||
				turn.SkillId == 17001 || turn.SkillId == 17003 ||
				turn.SkillId == 10008 ||
				turn.SkillId == 15240 || turn.SkillId == 15242 || turn.SkillId == 25244 || turn.SkillId == 15243 ||
				turn.SkillId == 15244 || turn.SkillId == 15245 || turn.SkillId == 15239 ||
				turn.SkillId == 15188 || turn.SkillId == 15189 ||
				turn.SkillId == 15190 || turn.SkillId == 17018 || turn.SkillId == 17011 ||
				turn.SkillId == 17019 || turn.SkillId == 17013 || turn.SkillId == 15226 ||
				turn.SkillId == 25059 || turn.SkillId == 25316 || turn.SkillId == 25344 ||
				SkillDatLoader.IsDustSealSkill(turn.SkillId, null))
			{
				return false;
			}
			if (IsBasicAttackSkill(turn.SkillId))
			{
				return true;
			}
			SkillInfo sk = SkillDatLoader.Get(turn.SkillId);
			if (sk == null)
			{
				return true;
			}
			int turnSkillLv = 1;
			if (session != null && session.Participants != null &&
				turn.ParticipantIndex >= 0 && turn.ParticipantIndex < session.Participants.Count)
			{
				BattleParticipant part = session.Participants[turn.ParticipantIndex];
				if (part != null)
				{
					if (turn.ActorIndex == 0 && part.Player != null)
					{
						turnSkillLv = Math.Max(1, (int)part.Player.GetSkillLevel(turn.SkillId));
					}
					else if (turn.ActorIndex == -1 && part.Pet != null)
					{
						turnSkillLv = GetPetSkillLevel(part.Pet, turn.SkillId);
					}
				}
			}
			bool isDirectDamageSkill = ((sk.EffectType == 1 || sk.EffectType == 2) && sk.Power > 1.0) ||
				SkillDatLoader.IsDamageWithStunSkill(turn.SkillId);
			if (sk.IsAllyTarget || sk.IsReviveSkill() || sk.IsCureSkill() ||
				SkillDatLoader.IsDispelWallSkill(sk) || SkillDatLoader.IsDustSealSkill(turn.SkillId, sk) ||
				sk.EffectType == 3 || sk.EffectType == 4 || sk.EffectType == 5 || sk.EffectType == 6 || sk.EffectType == 7 || sk.EffectType == 8 ||
				sk.EffectType == 12 || sk.EffectType == 13 || sk.EffectType == 15 || sk.EffectType == 16 || sk.EffectType == 19 ||
				sk.GetTargetCountForLevel(turnSkillLv) > 1 ||
				(sk.StatusType != BattleStatusType.None && !isDirectDamageSkill))
			{
				return false;
			}
			return true;
		}

		private static bool IsActorAliveForTurn(BattleSession session, PendingTurn turn)
		{
			if (turn == null || turn.ActorIndex > 0 || turn.ActorIndex <= -2) return false;
			if (turn.ParticipantIndex < 0 || turn.ParticipantIndex >= session.Participants.Count) return false;
			BattleParticipant part = session.Participants[turn.ParticipantIndex];
			if (part == null || part.Fled || part.Player == null || part.Player.isDisconnected()) return false;
			if (turn.ActorIndex == 0) return part.Player.CurHP > 0;
			return part.Pet != null && part.Pet.CurHP > 0;
		}

		private static void ResolveRoundFromPending(BattleSession session)
		{
			session.TurnQueue.Clear();
			session.PendingEnd = false;
			session.PendingWin = false;
			session.PendingFlee = false;

			MobFighter firstMob = session.Mobs.FirstOrDefault(m => m.CurHP > 0);
			byte defDstX = firstMob != null ? firstMob.GridX : (byte)1;
			byte defDstY = firstMob != null ? firstMob.GridY : (byte)2;

			List<PendingTurn> allTurns = new List<PendingTurn>();
			for (int i = 0; i < session.Participants.Count; i++)
			{
				BattleParticipant part = session.Participants[i];
				if (part == null || part.Fled || part.Player == null || part.Player.isDisconnected())
				{
					continue;
				}
				bool playerAlive = part.Player.CurHP > 0;
				bool petAlive = (part.Pet != null && part.Pet.CurHP > 0);
				if (!playerAlive && !petAlive)
				{
					continue;
				}
				if (playerAlive)
				{
					PendingTurn pCmd = part.PendingPlayerCmd;
					if (pCmd == null)
					{
						pCmd = new PendingTurn();
						pCmd.ActorIndex = 0;
						pCmd.ParticipantIndex = part.Index;
						pCmd.DstX = defDstX;
						pCmd.DstY = defDstY;
						pCmd.SkillId = ResolveWeaponBasicAttackSkill(part.Player);
					}
					pCmd.ActorIndex = 0;
					pCmd.ParticipantIndex = part.Index;
					part.Defending = (!pCmd.IsItemUse && !pCmd.IsSkipTurn) && (pCmd.SkillId == 60021 || pCmd.SkillId == 60029 || pCmd.SkillId == 17001 || pCmd.SkillId == 17003);
					part.Guarding = (!pCmd.IsItemUse && !pCmd.IsSkipTurn && pCmd.SkillId == 60031);
					part.GuardTargetGridX = part.Guarding ? pCmd.DstX : (byte)0;
					part.GuardTargetGridY = part.Guarding ? pCmd.DstY : (byte)0;
					if (!pCmd.IsSkipTurn)
					{
						allTurns.Add(pCmd);
					}
				}

				if (petAlive)
				{
					PendingTurn petCmd = part.PendingPetCmd;
					if (petCmd == null)
					{
						petCmd = BuildAutoPetTurn(part, defDstX, defDstY);
					}
					petCmd.ActorIndex = -1;
					petCmd.ParticipantIndex = part.Index;
					part.PetDefending = (!petCmd.IsItemUse && !petCmd.IsSkipTurn) && (petCmd.SkillId == 60021 || petCmd.SkillId == 60029 || petCmd.SkillId == 17001 || petCmd.SkillId == 17003);
					part.PetGuarding = (!petCmd.IsItemUse && !petCmd.IsSkipTurn && petCmd.SkillId == 60031);
					part.PetGuardTargetGridX = part.PetGuarding ? petCmd.DstX : (byte)0;
					part.PetGuardTargetGridY = part.PetGuarding ? petCmd.DstY : (byte)0;
					if (!petCmd.IsSkipTurn)
					{
						allTurns.Add(petCmd);
					}
				}
			}

			for (int ai = 0; ai < session.QuestAllies.Count; ai++)
			{
				if (session.QuestAllies[ai] != null && session.QuestAllies[ai].CurHP > 0)
				{
					PendingTurn qaTurn = new PendingTurn();
					qaTurn.ActorIndex = -(ai + 2);
					qaTurn.ParticipantIndex = 0;
					qaTurn.SkillId = 10001;
					allTurns.Add(qaTurn);
				}
			}

			for (int i = 0; i < session.Mobs.Count; i++)
			{
				if (session.Mobs[i].CurHP > 0)
				{
					PendingTurn pt = new PendingTurn();
					pt.ActorIndex = i + 1;
					pt.ParticipantIndex = 0;
					pt.SkillId = 10001;
					allTurns.Add(pt);
				}
			}

			allTurns.Sort((a, b) =>
			{
				int spdA = GetTurnSpeed(session, a);
				int spdB = GetTurnSpeed(session, b);
				return spdB.CompareTo(spdA);
			});

			bool[] used = new bool[allTurns.Count];
			for (int i = 0; i < allTurns.Count; i++)
			{
				if (used[i]) continue;
				used[i] = true;
				PendingTurn lead = allTurns[i];
				TurnGroup group = new TurnGroup();
				group.Turns.Add(lead);

				if (IsComboEligible(session, lead))
				{
					for (int j = i + 1; j < allTurns.Count; j++)
					{
						if (used[j]) continue;
						PendingTurn cand = allTurns[j];
						if (!IsComboEligible(session, cand)) continue;
						if (cand.DstX != lead.DstX || cand.DstY != lead.DstY) continue;
						used[j] = true;
						group.Turns.Add(cand);
					}
				}
				session.TurnQueue.Enqueue(group);
			}

			DispatchNextTurn(session);
		}

		private static int GetTurnSpeed(BattleSession session, PendingTurn turn)
		{
			if (turn.ActorIndex == 0)
			{
				if (turn.ParticipantIndex >= 0 && turn.ParticipantIndex < session.Participants.Count)
				{
					BattleParticipant part = session.Participants[turn.ParticipantIndex];
					if (part != null && part.Player != null)
					{
						bool hasSpdUp = part.SpdBuffTurns > 0 || (part.PlayerStatus != null && part.PlayerStatus.HasZephyr());
						double mult = (hasSpdUp ? 1.3 : 1.0) * (part.PlayerStatus != null ? part.PlayerStatus.GetSpdDebuffMultiplier() : 1.0);
						return Math.Max(1, (int)Math.Round(part.Player.FullSpd * mult));
					}
				}
				return 0;
			}
			if (turn.ActorIndex == -1)
			{
				if (turn.ParticipantIndex >= 0 && turn.ParticipantIndex < session.Participants.Count)
				{
					BattleParticipant part = session.Participants[turn.ParticipantIndex];
					if (part != null && part.Pet != null)
					{
						bool hasPetSpdUp = part.PetSpdBuffTurns > 0 || (part.PetStatus != null && part.PetStatus.HasZephyr());
						double mult = (hasPetSpdUp ? 1.3 : 1.0) * (part.PetStatus != null ? part.PetStatus.GetSpdDebuffMultiplier() : 1.0);
						return Math.Max(1, (int)Math.Round(part.Pet.FullSpd * mult));
					}
				}
				return 0;
			}
			if (turn.ActorIndex <= -2)
			{
				int qaIdx = -(turn.ActorIndex + 2);
				if (qaIdx >= 0 && qaIdx < session.QuestAllies.Count && session.QuestAllies[qaIdx] != null)
				{
					return Math.Max(1, session.QuestAllies[qaIdx].FullSpd);
				}
				return 1;
			}
			MobFighter mob = session.Mobs[turn.ActorIndex - 1];
			BattleStatusState mobStatus = GetMobStatus(session, mob);
			double mobMult = (mobStatus != null) ? mobStatus.GetSpdDebuffMultiplier() : 1.0;
			return Math.Max(1, (int)Math.Round(mob.FullSpd * mobMult));
		}

		private static int GetActorSpeed(BattleSession session, Player p, int actor)
		{
			if (actor == 0)
			{
				BattleParticipant p0 = (session.Participants != null && session.Participants.Count > 0) ? session.Participants[0] : null;
				bool hasSpdUp = session.PlayerSpdBuffTurns > 0 || (p0 != null && p0.PlayerStatus != null && p0.PlayerStatus.HasZephyr());
				double mult = (hasSpdUp ? 1.3 : 1.0) * ((p0 != null && p0.PlayerStatus != null) ? p0.PlayerStatus.GetSpdDebuffMultiplier() : 1.0);
				return Math.Max(1, (int)Math.Round(p.FullSpd * mult));
			}
			if (actor == -1)
			{
				if (session.Pet == null) return 0;
				BattleParticipant p0 = (session.Participants != null && session.Participants.Count > 0) ? session.Participants[0] : null;
				bool hasPetSpdUp = (p0 != null && (p0.PetSpdBuffTurns > 0 || (p0.PetStatus != null && p0.PetStatus.HasZephyr())));
				double mult = (hasPetSpdUp ? 1.3 : 1.0) * ((p0 != null && p0.PetStatus != null) ? p0.PetStatus.GetSpdDebuffMultiplier() : 1.0);
				return Math.Max(1, (int)Math.Round(session.Pet.FullSpd * mult));
			}
			MobFighter mob = session.Mobs[actor - 1];
			BattleStatusState mobStatus = GetMobStatus(session, mob);
			double mobMult = (mobStatus != null) ? mobStatus.GetSpdDebuffMultiplier() : 1.0;
			return Math.Max(1, (int)Math.Round(mob.FullSpd * mobMult));
		}

		private static void DispatchNextTurn(BattleSession session)
		{
			while (session.TurnQueue.Count > 0)
			{
				// Stop immediately if battle is already decided
				if (session.PendingEnd || !AnyParticipantAlive(session) || session.Mobs.All(m => m.CurHP <= 0))
				{
					session.TurnQueue.Clear();
					break;
				}

				TurnGroup group = session.TurnQueue.Dequeue();
				if (group == null || group.Turns == null || group.Turns.Count == 0)
				{
					continue;
				}
				if (group.Turns.Count > 1)
				{
					int dispatched = ExecuteComboGroup(session, group.Turns);
					if (dispatched <= 0)
					{
						continue;
					}
					if (session.Mobs.All(m => m.CurHP <= 0))
					{
						session.TurnQueue.Clear();
						session.PendingEnd = true;
						session.PendingWin = true;
						session.PendingFlee = false;
					}
					else if (!AnyParticipantAlive(session))
					{
						session.TurnQueue.Clear();
						session.PendingEnd = true;
						session.PendingWin = false;
						session.PendingFlee = false;
					}
					ScheduleAnimWait(session, 1300 + (dispatched > 1 ? dispatched * 250 : 0));
					return;
				}

				PendingTurn turn = group.Turns[0];

				if (turn.ActorIndex == 0)
				{
					BattleParticipant part = (turn.ParticipantIndex >= 0 && turn.ParticipantIndex < session.Participants.Count)
						? session.Participants[turn.ParticipantIndex]
						: null;
					if (part == null || part.Fled || part.Player == null || part.Player.isDisconnected() || part.Player.CurHP <= 0)
					{
						continue;
					}
					Player p = part.Player;

					// Player's turn: check turn-skipping status (Freeze/Stone/Sleep/Paralyze) and Confuse
					BattleStatusType playerBlock = part.PlayerStatus.GetBlockingStatus();
					if (playerBlock != BattleStatusType.None)
					{
						BroadcastStatusSkipAction(session, part.GridX, part.GridY, playerBlock, part.PlayerStatus.GetTurns(playerBlock));
						Log(string.Format("Player skip char={0} status={1}", p.CharID, playerBlock));
						ScheduleAnimWait(session, 900);
						return;
					}
					if (part.PlayerStatus.IsConfused())
					{
						ushort confBasicSkill = ResolveWeaponBasicAttackSkill(p);
						int confAtkStat = (confBasicSkill == 10004) ? p.FullMatk : p.FullAtk;
						ExecuteConfusedTurn(session, part.GridX, part.GridY, confAtkStat, p.Element, part.PlayerStatus.GetTurns(BattleStatusType.Confuse), "Player " + p.CharID, confBasicSkill);
						if (session.Mobs.All(m => m.CurHP <= 0))
						{
							session.TurnQueue.Clear();
							session.PendingEnd = true;
							session.PendingWin = true;
							session.PendingFlee = false;
						}
						else if (!AnyParticipantAlive(session))
						{
							session.TurnQueue.Clear();
							session.PendingEnd = true;
							session.PendingWin = false;
							session.PendingFlee = false;
						}
						ScheduleAnimWait(session, 1100);
						return;
					}

					if (turn.IsItemUse)
					{
						ExecuteParticipantItemTurn(session, part, turn);
						if (!session.PendingEnd && session.Mobs.All(m => m.CurHP <= 0))
						{
							session.TurnQueue.Clear();
							session.PendingEnd = true;
							session.PendingWin = true;
							session.PendingFlee = false;
						}
						ScheduleAnimWait(session, session.PendingEnd ? 1200 : 1000);
						return;
					}

					bool isFlee = (turn.SkillId == 18001 || turn.SkillId == 60041);
					bool isDefend = (turn.SkillId == 60021 || turn.SkillId == 60029 || turn.SkillId == 17001 || turn.SkillId == 17003);

					if (isFlee)
					{
						TryExecuteParticipantFlee(session, part, false, turn.SkillId);
						ScheduleAnimWait(session, session.NoFlee ? 900 : 1200);
						return;
					}
					else if (isDefend)
					{
						BroadcastSingleAction(session, part.GridX, part.GridY, part.GridX, part.GridY, turn.SkillId, 1, 1, 25, 0, 0);
						Log(string.Format("Player defend char={0} skill={1}", p.CharID, turn.SkillId));
						ScheduleAnimWait(session, 800);
						return;
					}
					else if (turn.SkillId == 60031)
					{
						part.Guarding = true;
						part.GuardTargetGridX = turn.DstX;
						part.GuardTargetGridY = turn.DstY;
						BroadcastSingleAction(session, part.GridX, part.GridY, turn.DstX, turn.DstY, 60031, 1, 2, EffectCodeHp, 0, 0);
						Log(string.Format("Player guard char={0} target=({1},{2})", p.CharID, turn.DstX, turn.DstY));
						ScheduleAnimWait(session, 800);
						return;
					}
					else if (turn.SkillId == 10008)
					{
						ExecutePlayerCaptureTurn(session, part, turn);
						if (session.Mobs.All(m => m.CurHP <= 0))
						{
							session.TurnQueue.Clear();
							session.PendingEnd = true;
							session.PendingWin = true;
							session.PendingFlee = false;
						}
						ScheduleAnimWait(session, GetAnimWaitMs(10008, session.PendingEnd));
						return;
					}
					else
					{
						ExecuteParticipantSkillTurn(session, part, turn);
						if (session.Mobs.All(m => m.CurHP <= 0))
						{
							session.TurnQueue.Clear();
							session.PendingEnd = true;
							session.PendingWin = true;
							session.PendingFlee = false;
						}
						else if (!AnyParticipantAlive(session))
						{
							session.TurnQueue.Clear();
							session.PendingEnd = true;
							session.PendingWin = false;
							session.PendingFlee = false;
						}
						ScheduleAnimWait(session, GetAnimWaitMs(turn.SkillId, session.PendingEnd));
						return;
					}
				}
				else if (turn.ActorIndex == -1)
				{
					BattleParticipant part = (turn.ParticipantIndex >= 0 && turn.ParticipantIndex < session.Participants.Count)
						? session.Participants[turn.ParticipantIndex]
						: null;
					if (part == null || part.Fled || part.Player == null || part.Player.isDisconnected() || part.Pet == null || part.Pet.CurHP <= 0)
					{
						continue;
					}
					BattleStatusType petBlock = part.PetStatus.GetBlockingStatus();
					if (petBlock != BattleStatusType.None)
					{
						BroadcastStatusSkipAction(session, part.PetGridX, part.PetGridY, petBlock, part.PetStatus.GetTurns(petBlock));
						Log(string.Format("Pet skip char={0} pet={1} status={2}", part.Player.CharID, part.Pet.NpcID, petBlock));
						ScheduleAnimWait(session, 900);
						return;
					}
					if (part.PetStatus.IsConfused())
					{
						ushort petConfSkill = ResolvePetBasicAttackSkill(part.Pet);
						int petConfAtk = GetEffectivePetAttackStat(part.Pet, petConfSkill == 10004);
						ExecuteConfusedTurn(session, part.PetGridX, part.PetGridY, petConfAtk, part.Pet.Element, part.PetStatus.GetTurns(BattleStatusType.Confuse), "Pet " + part.Pet.NpcID, petConfSkill);
						if (session.Mobs.All(m => m.CurHP <= 0))
						{
							session.TurnQueue.Clear();
							session.PendingEnd = true;
							session.PendingWin = true;
							session.PendingFlee = false;
						}
						else if (!AnyParticipantAlive(session))
						{
							session.TurnQueue.Clear();
							session.PendingEnd = true;
							session.PendingWin = false;
							session.PendingFlee = false;
						}
						ScheduleAnimWait(session, 1100);
						return;
					}
					bool petIsFlee = (!turn.IsItemUse && (turn.SkillId == 18001 || turn.SkillId == 60041));
					ExecuteParticipantPetTurn(session, part, part.Pet, turn);
					if (!session.PendingEnd && session.Mobs.All(m => m.CurHP <= 0))
					{
						session.TurnQueue.Clear();
						session.PendingEnd = true;
						session.PendingWin = true;
						session.PendingFlee = false;
					}
					else if (!session.PendingEnd && !AnyParticipantAlive(session))
					{
						session.TurnQueue.Clear();
						session.PendingEnd = true;
						session.PendingWin = false;
						session.PendingFlee = false;
					}
					ScheduleAnimWait(session, petIsFlee ? (session.NoFlee ? 900 : 1200) : GetAnimWaitMs(turn.SkillId, session.PendingEnd));
					return;
				}
				else if (turn.ActorIndex <= -2)
				{
					int qaIdx = -(turn.ActorIndex + 2);
					if (qaIdx < 0 || qaIdx >= session.QuestAllies.Count) continue;
					MobFighter qa = session.QuestAllies[qaIdx];
					if (qa == null || qa.CurHP <= 0) continue;
					MobFighter targetMob = session.Mobs.FirstOrDefault(m => m != null && m.CurHP > 0);
					if (targetMob == null) continue;
					bool qaCrit;
					BattleStatusState tMs = GetMobStatus(session, targetMob);
					int dmg = CalcOfficialDamageInternal(qa.FullAtk, targetMob.FullDef, targetMob.FullMdef, true, qa.Element, targetMob.Element, false, 0.0, 1.0, 1, 10001, HasMobShield(session, targetMob), RebornJob.none, RebornJob.none, false, 0.0, 1.0, 0.0, 0.0, false, tMs.HasDefDebuff(), 0, out qaCrit);
					targetMob.CurHP = Math.Max(0, targetMob.CurHP - dmg);
					if (dmg > 0) RemoveStatusAndSyncVisual(session, tMs, targetMob.GridX, targetMob.GridY, BattleStatusType.Sleep);
					if (targetMob.CurHP <= 0) ClearStatusesAndSyncVisual(session, tMs, targetMob.GridX, targetMob.GridY, false, false);
					BroadcastSingleAction(session, qa.GridX, qa.GridY, targetMob.GridX, targetMob.GridY, 10001, 1, 0, EffectCodeHp, (uint)dmg, 1);
					SyncMobHp(session, targetMob);
					Log(string.Format("QuestAlly {0} hit mob {1} dmg={2} mobHP={3}/{4}", qa.ID, targetMob.ID, dmg, targetMob.CurHP, targetMob.MaxHP));
					if (session.Mobs.All(m => m.CurHP <= 0))
					{
						session.TurnQueue.Clear();
						session.PendingEnd = true;
						session.PendingWin = true;
						session.PendingFlee = false;
					}
					ScheduleAnimWait(session, GetAnimWaitMs(10001, session.PendingEnd));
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

					BattleStatusState mobStatus = GetMobStatus(session, mob);
					BattleStatusType mobBlock = mobStatus.GetBlockingStatus();
					if (mobBlock != BattleStatusType.None)
					{
						BroadcastStatusSkipAction(session, mob.GridX, mob.GridY, mobBlock, mobStatus.GetTurns(mobBlock));
						Log(string.Format("Mob skip mob={0} status={1}", mob.ID, mobBlock));
						ScheduleAnimWait(session, 900);
						return;
					}
					if (mobStatus.IsConfused())
					{
						ExecuteConfusedTurn(session, mob.GridX, mob.GridY, mob.FullAtk, mob.Element, mobStatus.GetTurns(BattleStatusType.Confuse), "Mob " + mob.ID, 10001);
						if (session.Mobs.All(m => m.CurHP <= 0))
						{
							session.TurnQueue.Clear();
							session.PendingEnd = true;
							session.PendingWin = true;
							session.PendingFlee = false;
						}
						else if (!AnyParticipantAlive(session))
						{
							session.TurnQueue.Clear();
							session.PendingEnd = true;
							session.PendingWin = false;
							session.PendingFlee = false;
						}
						ScheduleAnimWait(session, 1100);
						return;
					}
					ushort mobAnimSkill = ExecuteMobTurn(session, mob);
					if (session.Mobs.All(m => m.CurHP <= 0))
					{
						session.TurnQueue.Clear();
						session.PendingEnd = true;
						session.PendingWin = true;
						session.PendingFlee = false;
					}
					else if (!AnyParticipantAlive(session))
					{
						session.TurnQueue.Clear();
						session.PendingEnd = true;
						session.PendingWin = false;
						session.PendingFlee = false;
					}
					ScheduleAnimWait(session, GetAnimWaitMs(mobAnimSkill, session.PendingEnd));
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
			else if (!AnyParticipantAlive(session))
			{
				FinishBattle(session, false, false);
			}
			else
			{
				StartRound(session);
			}
		}

		private struct AttackEquipPassives
		{
			public double CritChance;
			public double CritMult;
			public double LowHpBonus;
			public int FriendshipBroochBonusPct;
			public double WeaponTypeBonus;
			public double SetDamageBonus;
			public int BowFlatDamageBonus;
			public Affinity ElementSetAffinity;
			public double SpDrainWeaponRatio;
		}

		public static bool IsControlStatus(BattleStatusType st)
		{
			return st == BattleStatusType.Freeze ||
				st == BattleStatusType.Stone ||
				st == BattleStatusType.Confuse ||
				st == BattleStatusType.Sleep ||
				st == BattleStatusType.Paralyze ||
				st == BattleStatusType.Seal;
		}

		private static double GetStatusComboDamageMultiplier(ushort skillId, BattleStatusState targetStatus)
		{
			if (targetStatus == null) return 1.0;
			switch (skillId)
			{
				case 25275: return targetStatus.Has(BattleStatusType.Freeze) ? 1.80 : 1.0;
				case 25290: return targetStatus.Has(BattleStatusType.Freeze) ? 3.00 : 1.0;
				case 25291: return targetStatus.Has(BattleStatusType.Confuse) ? 3.00 : 1.0;
				case 25292: return targetStatus.Has(BattleStatusType.Paralyze) ? 3.00 : 1.0;
				case 25293: return targetStatus.Has(BattleStatusType.Stone) ? 3.00 : 1.0;
				case 25294: return targetStatus.Has(BattleStatusType.Freeze) ? 1.80 : 1.0;
				case 25295: return targetStatus.Has(BattleStatusType.Confuse) ? 1.80 : 1.0;
				case 25296: return targetStatus.Has(BattleStatusType.Paralyze) ? 1.80 : 1.0;
				case 25297: return targetStatus.Has(BattleStatusType.Stone) ? 1.80 : 1.0;
				default: return 1.0;
			}
		}

		public static bool IgnoresRangedDamageReduction(ushort skillId)
		{
			return skillId == 25181 || skillId == 30101;
		}

		public static bool IsSureHitSkill(ushort skillId)
		{
			return skillId == 25319;
		}

		public static bool IsDragonSoulImmuneTarget(ushort skillId, Affinity targetElement)
		{
			if (skillId == 15222 && targetElement == Affinity.Wind) return true;
			if (skillId == 15225 && targetElement == Affinity.Earth) return true;
			if (skillId == 25067 && targetElement == Affinity.Water) return true;
			if (skillId == 15166 && targetElement == Affinity.Fire) return true;
			return false;
		}

		private static int ApplyFatalStrikeExecute(
			BattleSession session,
			ushort skillId,
			int targetCurHp,
			int targetMaxHp,
			bool isBossTarget,
			int dmg)
		{
			if (skillId != 25147 || targetCurHp <= 0 || targetMaxHp <= 0)
			{
				return dmg;
			}
			if ((long)targetCurHp * 2L < (long)targetMaxHp)
			{
				bool bossFlag = isBossTarget || (session != null && session.BattleIsBoss);
				if (!bossFlag)
				{
					return Math.Max(dmg, targetCurHp);
				}
				return Math.Max(1, (int)Math.Round((double)dmg * 2.0));
			}
			return dmg;
		}

		private static bool TryGetOnHitStunParams(ushort skillId, out int stunChancePct, out int stunTurns)
		{
			if (skillId == 15006 || skillId == 18030)
			{
				stunChancePct = 20;
				stunTurns = 1;
				return true;
			}
			if (skillId == 15041 || skillId == 30009)
			{
				stunChancePct = 35;
				stunTurns = 1;
				return true;
			}
			stunChancePct = 0;
			stunTurns = 0;
			return false;
		}

		private static bool TryApplyOnHitStun(
			BattleSession session,
			ushort skillId,
			BattleStatusState targetStatus,
			byte targetX,
			byte targetY,
			bool targetIsBoss,
			double targetAntiSealChance,
			List<BattleEffect> targetEffects)
		{
			int stunChancePct;
			int stunTurns;
			if (!TryGetOnHitStunParams(skillId, out stunChancePct, out stunTurns))
			{
				return false;
			}
			if (targetStatus == null || targetStatus.IsStatusImmune())
			{
				return false;
			}
			if (targetStatus.IsTurnSkipped() || targetStatus.IsConfused())
			{
				return false;
			}
			if (targetIsBoss && IsBossImmuneStatus(BattleStatusType.Paralyze))
			{
				return false;
			}
			if (NextRand(0, 100) >= stunChancePct)
			{
				return false;
			}
			if (targetAntiSealChance > 0.0 && NextDouble() < targetAntiSealChance)
			{
				return false;
			}
			ApplyStatusAndBroadcastVisual(session, targetStatus, targetX, targetY, BattleStatusType.Paralyze, stunTurns, skillId);
			if (targetEffects != null)
			{
				targetEffects.Add(new BattleEffect(GetStatusEffectCode(BattleStatusType.Paralyze), (uint)stunTurns, 0));
			}
			return true;
		}

		public static int GetEffectivePetAttackStat(PetData pet, bool isMagic)
		{
			if (pet == null) return 0;
			// PetData.FullAtk / FullMatk already include the active Friendship Brooch multiplier (Amity >= 100);
			// do NOT multiply a second time here.
			return isMagic ? pet.FullMatk : pet.FullAtk;
		}

		private static AttackEquipPassives ResolveAttackPassivesCore(
			ushort weaponId,
			byte weaponForge,
			ushort weaponSocket,
			byte weaponDamage,
			EquipSetBonusResult setBonus,
			double critDamageBonus,
			double lowHpBonus,
			double weaponTypeBonus,
			int bowFlatDamageBonus,
			double spDrainWeaponRatio,
			int friendshipBroochBonusPct)
		{
			AttackEquipPassives ep = new AttackEquipPassives();
			ep.CritMult = 1.0;
			ep.ElementSetAffinity = Affinity.Normal;
			if (weaponId != 0 && weaponDamage < 100)
			{
				EquipmentPassiveHelper.ResolveWeaponCrit(weaponId, weaponForge, weaponSocket, out ep.CritChance, out ep.CritMult);
			}
			if (setBonus != null)
			{
				if (setBonus.CritChanceBonus > 0.0)
				{
					ep.CritChance = Math.Min(0.95, ep.CritChance + setBonus.CritChanceBonus);
					if (ep.CritMult < 2.0) ep.CritMult = 2.0;
				}
				ep.SetDamageBonus = setBonus.DamageBonusPct;
				ep.ElementSetAffinity = setBonus.ElementSetAffinity;
			}
			ep.CritMult += critDamageBonus;
			ep.LowHpBonus = lowHpBonus;
			ep.FriendshipBroochBonusPct = friendshipBroochBonusPct;
			ep.WeaponTypeBonus = weaponTypeBonus;
			ep.BowFlatDamageBonus = bowFlatDamageBonus;
			ep.SpDrainWeaponRatio = spDrainWeaponRatio;
			return ep;
		}

		private static AttackEquipPassives ResolvePlayerAttackPassives(Player p)
		{
			if (p == null)
			{
				return ResolveAttackPassivesCore(0, 0, 0, 0, null, 0.0, 0.0, 0.0, 0, 0.0, 0);
			}
			Equip weapon = p[(byte)3];
			ushort weaponId = (weapon != null) ? weapon.ItemID : (ushort)0;
			byte weaponForge = (weapon != null) ? weapon.Forge : (byte)0;
			ushort weaponSocket = (weapon != null) ? weapon.SocketID : (ushort)0;
			byte weaponDamage = (weapon != null) ? weapon.Damage : (byte)0;
			return ResolveAttackPassivesCore(
				weaponId, weaponForge, weaponSocket, weaponDamage,
				EquipmentSetHelper.EvaluatePlayer(p),
				EquipmentPassiveHelper.GetPlayerCritDamageBonus(p),
				EquipmentPassiveHelper.GetPlayerLowHpDamageBonus(p),
				EquipmentPassiveHelper.GetPlayerWeaponTypeDamageBonus(p),
				EquipmentPassiveHelper.GetPlayerBowFlatDamageBonus(p),
				EquipmentPassiveHelper.GetPlayerSpDrainWeaponRatio(p),
				0);
		}

		private static AttackEquipPassives ResolvePetAttackPassives(PetData pet)
		{
			if (pet == null)
			{
				return ResolveAttackPassivesCore(0, 0, 0, 0, null, 0.0, 0.0, 0.0, 0, 0.0, 0);
			}
			ushort weaponId = pet.GetEquipId(2);
			byte weaponForge = (pet.EquipForges != null && pet.EquipForges.Length > 2) ? pet.EquipForges[2] : (byte)0;
			ushort weaponSocket = (pet.EquipSockets != null && pet.EquipSockets.Length > 2) ? pet.EquipSockets[2] : (ushort)0;
			byte weaponDamage = pet.GetEquipDamage(2);
			return ResolveAttackPassivesCore(
				weaponId, weaponForge, weaponSocket, weaponDamage,
				EquipmentSetHelper.EvaluatePet(pet),
				EquipmentPassiveHelper.GetPetCritDamageBonus(pet),
				EquipmentPassiveHelper.GetPetLowHpDamageBonus(pet),
				EquipmentPassiveHelper.GetPetWeaponTypeDamageBonus(pet),
				EquipmentPassiveHelper.GetPetBowFlatDamageBonus(pet),
				EquipmentPassiveHelper.GetPetSpDrainWeaponRatio(pet),
				EquipmentPassiveHelper.GetPetFriendshipBroochBonusPct(pet));
		}

		private static void ResolveActorCombatModifiers(
			BattleParticipant part,
			bool isPet,
			SkillInfo sk,
			ushort animSkill,
			double comboMult,
			out AttackEquipPassives ep,
			out ushort weaponId,
			out double atkMult,
			out int flatBowDmg,
			out bool weaponUndamaged)
		{
			if (isPet)
			{
				PetData pet = (part != null) ? part.Pet : null;
				ep = ResolvePetAttackPassives(pet);
				weaponId = GetPetWeaponItemId(pet);
				weaponUndamaged = IsPetWeaponUndamaged(pet);
			}
			else
			{
				Player pl = (part != null) ? part.Player : null;
				ep = ResolvePlayerAttackPassives(pl);
				weaponId = GetPlayerWeaponItemId(pl);
				weaponUndamaged = IsPlayerWeaponUndamaged(pl);
			}
			atkMult = GetParticipantAtkBuffMultiplierCore(part, isPet, sk, animSkill, weaponId) * comboMult * (1.0 + ep.WeaponTypeBonus) * (1.0 + ep.SetDamageBonus);
			flatBowDmg = (ep.BowFlatDamageBonus > 0 && (animSkill == 10006 || animSkill == 11041 || IsBasicAttackSkill(animSkill))) ? ep.BowFlatDamageBonus : 0;
		}

		public static double GetElementSetMultiplier(Affinity setAffinity, Affinity targetElement)
		{
			if (setAffinity == Affinity.Fire)
			{
				if (targetElement == Affinity.Wind) return 1.20;
				if (targetElement == Affinity.Water) return 0.50;
			}
			else if (setAffinity == Affinity.Water)
			{
				if (targetElement == Affinity.Fire) return 1.20;
				if (targetElement == Affinity.Earth) return 0.50;
			}
			else if (setAffinity == Affinity.Earth)
			{
				if (targetElement == Affinity.Water) return 1.20;
				if (targetElement == Affinity.Wind) return 0.50;
			}
			else if (setAffinity == Affinity.Wind)
			{
				if (targetElement == Affinity.Earth) return 1.20;
				if (targetElement == Affinity.Fire) return 0.50;
			}
			return 1.0;
		}

		private static int ResolveMobWis(BattleSession session, MobFighter mob)
		{
			if (mob == null) return 0;
			NpcInfo info;
			if (session != null && session.MobNpcInfos != null && session.MobNpcInfos.TryGetValue(mob, out info) && info != null && info.WIS > 0)
			{
				return (int)info.WIS;
			}
			return mob.FullMdef / 2;
		}

		private static bool IsMagicOffensiveSkill(SkillInfo sk)
		{
			if (sk == null) return false;
			if (sk.SkillID == 15241) return false;
			if (sk.SkillID == 17011 || sk.SkillID == 17019) return true;
			return sk.SkillID == 10004 || sk.EffectType == 2 || sk.EffectType == 3 || sk.EffectType == 14 || sk.EffectType == 23;
		}

		private static bool IsMagicOffensiveAttack(ushort animSkill, SkillInfo sk)
		{
			if (animSkill == 15241) return false;
			if (animSkill == 10004 || animSkill == 17011 || animSkill == 17019) return true;
			return IsMagicOffensiveSkill(sk);
		}

		private static double GetParticipantAtkBuffMultiplier(BattleParticipant part, bool isPet, SkillInfo sk)
		{
			ushort weaponId = (part != null) ? (isPet ? GetPetWeaponItemId(part.Pet) : GetPlayerWeaponItemId(part.Player)) : (ushort)0;
			ushort animSkill = (sk != null) ? sk.SkillID : (ushort)0;
			return GetParticipantAtkBuffMultiplierCore(part, isPet, sk, animSkill, weaponId);
		}

		private static double GetParticipantAtkBuffMultiplierCore(BattleParticipant part, bool isPet, SkillInfo sk, ushort animSkill, ushort weaponItemId)
		{
			if (part == null) return 1.0;
			ushort effectiveSkillId = (animSkill != 0) ? animSkill : ((sk != null) ? sk.SkillID : (ushort)0);
			bool excludeHotFireAndCondense = IsRangedWeaponBasicOrArrowRainSkill(effectiveSkillId)
				|| (effectiveSkillId == 0 && IsRangedWeaponItem(weaponItemId));
			int hotFireTurns = isPet ? part.PetHotFireBuffTurns : part.HotFireBuffTurns;
			int fireCondenseTurns = isPet ? part.PetFireCondenseBuffTurns : part.FireCondenseBuffTurns;
			int atkTurns = isPet ? part.PetAtkBuffTurns : part.AtkBuffTurns;
			double mult = 1.0;
			if (!excludeHotFireAndCondense)
			{
				if (hotFireTurns > 0 && 3.0 > mult) mult = 3.0;
				if (fireCondenseTurns > 0 && 2.0 > mult) mult = 2.0;
			}
			if (atkTurns > 0 && 1.30 > mult) mult = 1.30;
			BattleStatusState st = isPet ? part.PetStatus : part.PlayerStatus;
			if (st != null && st.HasZephyr())
			{
				mult *= 1.20;
			}
			return mult;
		}

		private static ComboActionBlock BuildOffensiveAttackBlock(
			BattleSession session,
			byte srcX,
			byte srcY,
			byte dstX,
			byte dstY,
			ushort animSkill,
			int atkStat,
			int matkStat,
			Affinity actorElem,
			SkillInfo sk,
			int skillLv,
			double extraMult,
			MobFighter lockedPrimary,
			string logPrefix,
			RebornJob casterJob = RebornJob.none,
			double weaponCritChance = 0.0,
			double weaponCritMult = 1.0,
			double lowHpBonus = 0.0,
			int casterWis = 0,
			bool attackerAtkDebuffed = false,
			bool attackerDamageToOne = false,
			double spDrainWeaponRatio = 0.0)
		{
			return BuildOffensiveAttackBlockCore(
				session, srcX, srcY, dstX, dstY, animSkill,
				atkStat, matkStat, actorElem, sk, skillLv, extraMult,
				lockedPrimary, logPrefix, casterJob, weaponCritChance,
				weaponCritMult, lowHpBonus, casterWis, attackerAtkDebuffed,
				attackerDamageToOne, spDrainWeaponRatio, 0, 0, Affinity.Normal);
		}

		private static ComboActionBlock BuildOffensiveAttackBlockCore(
			BattleSession session,
			byte srcX,
			byte srcY,
			byte dstX,
			byte dstY,
			ushort animSkill,
			int atkStat,
			int matkStat,
			Affinity actorElem,
			SkillInfo sk,
			int skillLv,
			double extraMult,
			MobFighter lockedPrimary,
			string logPrefix,
			RebornJob casterJob,
			double weaponCritChance,
			double weaponCritMult,
			double lowHpBonus,
			int casterWis,
			bool attackerAtkDebuffed,
			bool attackerDamageToOne,
			double spDrainWeaponRatio,
			ushort weaponItemId,
			int flatDamageBonus,
			Affinity elementSetAffinity)
		{
			return BuildOffensiveAttackBlockExtended(
				session, srcX, srcY, dstX, dstY, animSkill,
				atkStat, matkStat, actorElem, sk, skillLv, extraMult,
				lockedPrimary, logPrefix, casterJob, weaponCritChance,
				weaponCritMult, lowHpBonus, casterWis, attackerAtkDebuffed,
				attackerDamageToOne, spDrainWeaponRatio, weaponItemId, flatDamageBonus,
				elementSetAffinity, false, true);
		}

		private static ComboActionBlock BuildOffensiveAttackBlockExtended(
			BattleSession session,
			byte srcX,
			byte srcY,
			byte dstX,
			byte dstY,
			ushort animSkill,
			int atkStat,
			int matkStat,
			Affinity actorElem,
			SkillInfo sk,
			int skillLv,
			double extraMult,
			MobFighter lockedPrimary,
			string logPrefix,
			RebornJob casterJob,
			double weaponCritChance,
			double weaponCritMult,
			double lowHpBonus,
			int casterWis,
			bool attackerAtkDebuffed,
			bool attackerDamageToOne,
			double spDrainWeaponRatio,
			ushort weaponItemId,
			int flatDamageBonus,
			Affinity elementSetAffinity,
			bool attackerShrunk,
			bool weaponUndamaged)
		{
			MobFighter primary = lockedPrimary;
			if (primary == null)
			{
				primary = session.Mobs.FirstOrDefault(m => m.CurHP > 0 && m.GridX == dstX && m.GridY == dstY);
				if (primary == null)
				{
					primary = session.Mobs.FirstOrDefault(m => m.CurHP > 0);
				}
			}
			if (primary == null)
			{
				return null;
			}

			ushort effectiveSkillId = (animSkill != 0) ? animSkill : ((sk != null) ? sk.SkillID : (ushort)0);
			int maxTargets;
			int areaTargetCount;
			if (lockedPrimary != null || effectiveSkillId == 15241 || effectiveSkillId == 25147 || SkillDatLoader.IsDragonSoulSkill(effectiveSkillId))
			{
				maxTargets = 1;
				areaTargetCount = 1;
			}
			else if (effectiveSkillId == 17011 || effectiveSkillId == 17019)
			{
				maxTargets = Math.Max(1, session.Mobs.Count);
				areaTargetCount = 8;
			}
			else
			{
				int skTargets = (sk != null) ? sk.GetTargetCountForLevel(skillLv) : 1;
				maxTargets = (skTargets >= 8) ? session.Mobs.Count : Math.Max(1, skTargets);
				areaTargetCount = Math.Max(1, skTargets);
			}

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

			bool isMagic = IsMagicOffensiveAttack(animSkill, sk);
			int stat = isMagic ? matkStat : atkStat;
			if (SkillDatLoader.IsDragonSoulSkill(effectiveSkillId) || effectiveSkillId == 25147)
			{
				stat = Math.Max(atkStat, matkStat);
			}
			Affinity atkElem = (sk != null && sk.GetAffinity() != Affinity.Normal) ? sk.GetAffinity() : actorElem;
			if (effectiveSkillId == 17011 || effectiveSkillId == 15225) atkElem = Affinity.Water;
			else if (effectiveSkillId == 17019 || effectiveSkillId == 25067) atkElem = Affinity.Fire;
			else if (effectiveSkillId == 15222) atkElem = Affinity.Earth;
			else if (effectiveSkillId == 15166) atkElem = Affinity.Wind;

			double skillPower = CalcOfficialSkillPower(sk, skillLv);
			double skillTierDmgMult = CalcSkillTierDamageMultiplier(sk);
			double skillLvDmgMult = CalcSkillLevelDamageMultiplier(sk, skillLv);
			int rangedFixedDmg = ResolveRangedFixedDamageForAttack(weaponItemId, animSkill, sk);

			ComboActionBlock block = new ComboActionBlock();
			block.SrcX = srcX;
			block.SrcY = srcY;
			block.SkillId = animSkill;
			for (int i = 0; i < targets.Count; i++)
			{
				MobFighter target = targets[i];
				BattleStatusState targetStatus = GetMobStatus(session, target);
				if (targetStatus.IsInvisible() && effectiveSkillId != 25067 && !IsSureHitSkill(effectiveSkillId))
				{
					BattleTargetResult missTr = new BattleTargetResult();
					missTr.DstX = target.GridX;
					missTr.DstY = target.GridY;
					missTr.Hit = 0;
					missTr.AtkType = 0;
					missTr.Effects.Add(new BattleEffect(EffectCodeHp, 0, 0));
					block.Targets.Add(missTr);
					continue;
				}

				if (IsDragonSoulImmuneTarget(effectiveSkillId, target.Element))
				{
					BattleTargetResult immuneTr = new BattleTargetResult();
					immuneTr.DstX = target.GridX;
					immuneTr.DstY = target.GridY;
					immuneTr.Hit = 1;
					immuneTr.AtkType = 0;
					immuneTr.Effects.Add(new BattleEffect(EffectCodeHp, 0, 1));
					block.Targets.Add(immuneTr);
					Log(string.Format("{0} skill={1} dragon-soul immune vs mob {2} elem={3}", logPrefix, effectiveSkillId, target.ID, target.Element));
					continue;
				}

				bool ignoreShield = (effectiveSkillId == 15166);
				bool targetGaia = !ignoreShield && targetStatus.HasGaiaGuard();
				bool targetGiantGuard = !ignoreShield && targetStatus.HasGiantGuard();
				bool mobShielded = !ignoreShield && !targetGaia && HasMobShield(session, target);
				int effTargetDef = target.FullDef;
				int effTargetMdef = target.FullMdef;
				double perTargetExtraMult = extraMult * skillTierDmgMult * skillLvDmgMult * GetStatusComboDamageMultiplier(effectiveSkillId, targetStatus);

				if (effectiveSkillId == 15241)
				{
					bool targetControlled = targetStatus.Has(BattleStatusType.Freeze) ||
						targetStatus.Has(BattleStatusType.Stone) ||
						targetStatus.Has(BattleStatusType.Confuse) ||
						targetStatus.Has(BattleStatusType.Sleep) ||
						targetStatus.Has(BattleStatusType.Paralyze) ||
						targetStatus.Has(BattleStatusType.Seal);
					if (targetControlled)
					{
						effTargetDef = effTargetDef / 2;
						effTargetMdef = effTargetMdef / 2;
						perTargetExtraMult *= (3.2 + (double)skillLv * 0.08);
					}
					else
					{
						perTargetExtraMult *= (1.8 + (double)skillLv * 0.05);
					}
				}
				else if (effectiveSkillId == 15222)
				{
					effTargetDef = (int)Math.Round((double)effTargetDef * 0.70);
					effTargetMdef = (int)Math.Round((double)effTargetMdef * 0.70);
				}
				else if (effectiveSkillId == 25147)
				{
					effTargetDef = (int)Math.Round((double)effTargetDef * 0.60);
					effTargetMdef = (int)Math.Round((double)effTargetMdef * 0.60);
				}

				bool targetCursed = targetStatus.IsCursed();
				bool hasCurseStaff = targetCursed && weaponUndamaged && weaponItemId == 14274;
				double effCritChance = hasCurseStaff ? 0.0 : weaponCritChance;
				bool isCrit;
				int dmg = CalcOfficialDamageCore(stat, effTargetDef, effTargetMdef, true, atkElem, target.Element, false, skillPower, perTargetExtraMult, areaTargetCount, effectiveSkillId, mobShielded, casterJob, RebornJob.none, isMagic, effCritChance, weaponCritMult, lowHpBonus, 0.0, attackerAtkDebuffed, targetStatus.HasDefDebuff(), rangedFixedDmg, hasCurseStaff, out isCrit);
				double elemSetMult = GetElementSetMultiplier(elementSetAffinity, target.Element);
				if (elemSetMult != 1.0)
				{
					dmg = Math.Max(1, (int)Math.Round((double)dmg * elemSetMult));
				}
				if (effectiveSkillId == 15241 && weaponUndamaged && weaponItemId == 10170)
				{
					dmg = Math.Max(1, (int)Math.Round((double)dmg * 1.30));
				}
				if (hasCurseStaff)
				{
					dmg = Math.Max(1, (int)Math.Round((double)dmg * 2.50));
				}
				else if (targetCursed)
				{
					dmg = Math.Max(1, (int)Math.Round((double)dmg * 1.50));
				}
				if (attackerShrunk)
				{
					dmg = Math.Max(1, (int)Math.Round((double)dmg * 0.70));
				}
				if (targetStatus.IsShrunk())
				{
					dmg = Math.Max(1, (int)Math.Round((double)dmg * 1.30));
				}
				if (targetGaia)
				{
					dmg = Math.Max(1, (int)Math.Round((double)dmg * 0.50));
				}
				if (targetGiantGuard)
				{
					dmg = Math.Max(1, (int)Math.Round((double)dmg * 0.70));
				}
				if (flatDamageBonus > 0)
				{
					long boosted = (long)dmg + (long)flatDamageBonus;
					dmg = (boosted > (long)int.MaxValue) ? int.MaxValue : (int)boosted;
				}
				dmg = ApplyFatalStrikeExecute(session, effectiveSkillId, target.CurHP, target.MaxHP, IsBossMob(target), dmg);
				if (attackerDamageToOne) dmg = 1;
				int spDrained = 0;
				if (spDrainWeaponRatio > 0.0)
				{
					dmg = Math.Max(1, dmg / 2);
					if (target.CurSP > 0)
					{
						spDrained = Math.Max(1, (int)Math.Round((double)target.CurSP * spDrainWeaponRatio));
						target.CurSP = Math.Max(0, target.CurSP - spDrained); // [NO-BATTLE-SYNC] synced post-broadcast via SyncAttackBlockMobStats
					}
				}
				target.CurHP = Math.Max(0, target.CurHP - dmg); // [NO-BATTLE-SYNC] synced post-broadcast via SyncAttackBlockMobStats
				if (dmg > 0)
				{
					RemoveStatusAndSyncVisual(session, targetStatus, target.GridX, target.GridY, BattleStatusType.Sleep);
				}
				BattleTargetResult tr = new BattleTargetResult();
				tr.DstX = target.GridX;
				tr.DstY = target.GridY;
				tr.Hit = 1;
				tr.AtkType = 0;
				tr.Effects.Add(new BattleEffect(EffectCodeHp, (uint)dmg, 1));
				if (spDrained > 0)
				{
					tr.Effects.Add(new BattleEffect(EffectCodeSp, (uint)spDrained, 1));
				}
				if (target.CurHP <= 0)
				{
					ClearStatusesAndSyncVisual(session, targetStatus, target.GridX, target.GridY, true, false);
				}
				else if (SkillDatLoader.IsDragonSoulSkill(effectiveSkillId))
				{
					BattleStatusType dsStatus = BattleStatusType.None;
					if (effectiveSkillId == 15222) dsStatus = BattleStatusType.Stone;
					else if (effectiveSkillId == 15225) dsStatus = BattleStatusType.Freeze;
					else if (effectiveSkillId == 25067) dsStatus = BattleStatusType.Confuse;
					else if (effectiveSkillId == 15166) dsStatus = BattleStatusType.Paralyze;
					if (dsStatus != BattleStatusType.None && !targetStatus.IsStatusImmune() && !(IsBossMob(target) && IsBossImmuneStatus(dsStatus)))
					{
						int dsChance = Math.Min(95, 65 + skillLv * 2 + GetJobStatusInflictBonus(casterJob));
						if (NextRand(0, 100) < dsChance)
						{
							ApplyStatusAndBroadcastVisual(session, targetStatus, target.GridX, target.GridY, dsStatus, 2, effectiveSkillId);
							tr.Effects.Add(new BattleEffect(GetStatusEffectCode(dsStatus), 2, 0));
						}
					}
				}
				else if (SkillDatLoader.IsDamageWithStunSkill(effectiveSkillId))
				{
					TryApplyOnHitStun(session, effectiveSkillId, targetStatus, target.GridX, target.GridY, IsBossMob(target), 0.0, tr.Effects);
				}
				else if (sk != null && sk.StatusType != BattleStatusType.None && !targetStatus.IsStatusImmune() && RollStatusSuccess(sk, casterWis, ResolveMobWis(session, target), casterJob, RebornJob.none, IsBossMob(target)))
				{
					int stTurns = (sk.StatusTurns > 0) ? (int)sk.StatusTurns : 2;
					ApplyStatusAndBroadcastVisual(session, targetStatus, target.GridX, target.GridY, sk.StatusType, stTurns, animSkill);
					tr.Effects.Add(new BattleEffect(GetStatusEffectCode(sk.StatusType), (uint)stTurns, 0));
				}
				block.Targets.Add(tr);
				Log(string.Format("{0} skill={1} magic={2} crit={3} wCrit={4:0.##}x{5:0.##} lowHp={6:0.##} hit mob {7}({8},{9}) dmg={10} mobHP={11}/{12}",
					logPrefix, animSkill, isMagic, isCrit, effCritChance, weaponCritMult, lowHpBonus, target.ID, target.GridX, target.GridY, dmg, target.CurHP, target.MaxHP));
			}

			// 17011 納亞茲的回憶: heal all living allies for 20% of total damage dealt
			if (effectiveSkillId == 17011 && session != null && session.Participants != null)
			{
				int totalDmg = SumBlockHpDamage(block);
				if (totalDmg > 0)
				{
					int healAmt = Math.Max(20, (int)Math.Round((double)totalDmg * 0.20));
					for (int pi = 0; pi < session.Participants.Count; pi++)
					{
						BattleParticipant allyPt = session.Participants[pi];
						if (allyPt == null || allyPt.Fled || allyPt.Player == null || allyPt.Player.isDisconnected()) continue;
						if (allyPt.Player.CurHP > 0)
						{
							allyPt.Player.CurHP = Math.Min(allyPt.Player.FullHP, allyPt.Player.CurHP + healAmt);
							SyncBattleActorHp(session, allyPt, false);
							allyPt.Player.Send8_1(false);
						}
						if (allyPt.Pet != null && allyPt.Pet.CurHP > 0)
						{
							allyPt.Pet.CurHP = Math.Min(allyPt.Pet.FullHP, allyPt.Pet.CurHP + healAmt);
							SyncBattleActorHp(session, allyPt, true);
						}
					}
					Log(string.Format("{0} 17011 party heal +={1} (20% of {2})", logPrefix, healAmt, totalDmg));
				}
			}

			return block;
		}

		private static ComboActionBlock PrepareSingleAttackBlock(
			BattleSession session,
			PendingTurn turn,
			double comboMult,
			MobFighter lockedPrimary)
		{
			return PrepareSingleAttackBlockCore(session, turn, comboMult, lockedPrimary, null);
		}

		private static ComboActionBlock PrepareSingleAttackBlockCore(
			BattleSession session,
			PendingTurn turn,
			double comboMult,
			MobFighter lockedPrimary,
			List<Action> deferredCounters)
		{
			if (turn == null || turn.ParticipantIndex < 0 || turn.ParticipantIndex >= session.Participants.Count)
			{
				return null;
			}
			BattleParticipant part = session.Participants[turn.ParticipantIndex];
			if (part == null || part.Fled || part.Player == null || part.Player.isDisconnected())
			{
				return null;
			}
			Player p = part.Player;

			MobFighter effectiveTarget = lockedPrimary;
			if (effectiveTarget == null)
			{
				effectiveTarget = session.Mobs.FirstOrDefault(m => m.CurHP > 0 && m.GridX == turn.DstX && m.GridY == turn.DstY);
				if (effectiveTarget == null)
				{
					effectiveTarget = session.Mobs.FirstOrDefault(m => m.CurHP > 0);
				}
			}
			if (effectiveTarget == null)
			{
				return null;
			}
			MobFighter nextLocked = (lockedPrimary != null) ? effectiveTarget : null;

			if (turn.ActorIndex == 0)
			{
				if (p.CurHP <= 0) return null;
				ushort skillId = turn.SkillId;
				SkillInfo sk = SkillDatLoader.Get(skillId);
				if ((part.PlayerStatus.IsSealed() && sk != null && sk.IsMagicOrSpellSkill()) ||
					(part.PlayerStatus.IsDustSealed() && SkillDatLoader.IsDustSealBlockedSkill(skillId, sk)))
				{
					skillId = ResolveWeaponBasicAttackSkill(p);
					sk = SkillDatLoader.Get(skillId);
				}
				if (sk != null && sk.SpCost > 0)
				{
					if (p.CurSP < sk.SpCost)
					{
						skillId = ResolveWeaponBasicAttackSkill(p);
						sk = SkillDatLoader.Get(skillId);
					}
					else
					{
						p.CurSP -= sk.SpCost;
						SyncBattleActorSp(session, part, false);
					}
				}
				AwardPlayerSkillExp(p, skillId);
				ushort animSkill = (skillId == 0) ? ResolveWeaponBasicAttackSkill(p) : skillId;
				int skillLv = Math.Max(1, (int)p.GetSkillLevel(skillId));
				part.PlayerStatus.ClearInvisible();
				AttackEquipPassives pEp;
				ushort pWeaponId;
				double extraMult;
				int pFlatBowDmg;
				bool pWeaponUndamaged;
				ResolveActorCombatModifiers(part, false, sk, animSkill, comboMult, out pEp, out pWeaponId, out extraMult, out pFlatBowDmg, out pWeaponUndamaged);
				ComboActionBlock pBlock = BuildOffensiveAttackBlockExtended(
					session, part.GridX, part.GridY, turn.DstX, turn.DstY, animSkill,
					p.FullAtk, p.FullMatk, p.Element, sk, skillLv, extraMult, nextLocked, "Player", p.Job,
					pEp.CritChance, pEp.CritMult, pEp.LowHpBonus, p.Wis, part.PlayerStatus.HasAtkDebuff(), part.PlayerStatus.HasDamageToOne(), pEp.SpDrainWeaponRatio,
					pWeaponId, pFlatBowDmg, pEp.ElementSetAffinity, part.PlayerStatus.IsShrunk(), pWeaponUndamaged);
				if (pBlock != null)
				{
					if (pEp.SpDrainWeaponRatio > 0.0)
					{
						EquipmentPassiveHelper.ConsumePlayerSpDrainWeaponDurability(p, EquipmentPassiveHelper.SpDrainWeaponAttackWear);
					}
					ApplyLifestealAndManasteal(session, part, false, sk, pBlock);
					if (deferredCounters != null)
					{
						BattleParticipant capPart = part;
						ushort capAnim = animSkill;
						SkillInfo capSk = sk;
						ComboActionBlock capBlock = pBlock;
						deferredCounters.Add(delegate() { TryTriggerMobCounter(session, capPart, false, capAnim, capSk, capBlock); });
					}
					else
					{
						TryTriggerMobCounter(session, part, false, animSkill, sk, pBlock);
					}
				}
				return pBlock;
			}

			if (turn.ActorIndex == -1 && part.Pet != null && part.Pet.CurHP > 0)
			{
				PetData pet = part.Pet;
				ushort skillId = turn.SkillId;
				SkillInfo sk = SkillDatLoader.Get(skillId);
				if ((part.PetStatus.IsSealed() && sk != null && sk.IsMagicOrSpellSkill()) ||
					(part.PetStatus.IsDustSealed() && SkillDatLoader.IsDustSealBlockedSkill(skillId, sk)))
				{
					skillId = ResolvePetBasicAttackSkill(pet);
					sk = SkillDatLoader.Get(skillId);
				}
				if (sk != null && sk.SpCost > 0)
				{
					if (pet.CurSP < sk.SpCost)
					{
						skillId = ResolvePetBasicAttackSkill(pet);
						sk = SkillDatLoader.Get(skillId);
					}
					else
					{
						pet.CurSP -= sk.SpCost;
						SyncBattleActorSp(session, part, true);
					}
				}
				AwardPetSkillExp(p, pet, skillId);
				ushort animSkill = (skillId == 0) ? ResolvePetBasicAttackSkill(pet) : skillId;
				int petSkillLv = GetPetSkillLevel(pet, skillId);
				part.PetStatus.ClearInvisible();
				AttackEquipPassives petEp;
				ushort petWeaponId;
				double petExtraMult;
				int petFlatBowDmg;
				bool petWeaponUndamaged;
				ResolveActorCombatModifiers(part, true, sk, animSkill, comboMult, out petEp, out petWeaponId, out petExtraMult, out petFlatBowDmg, out petWeaponUndamaged);
				// PetData.FullAtk / FullMatk already include Friendship Brooch bonus; avoid double-multiplying.
				int effPetAtk = pet.FullAtk;
				int effPetMatk = pet.FullMatk;
				string petLogTag = (petEp.FriendshipBroochBonusPct > 0) ? ("Pet " + pet.NpcID + "[Brooch+" + petEp.FriendshipBroochBonusPct + "%]") : ("Pet " + pet.NpcID);
				ComboActionBlock petBlock = BuildOffensiveAttackBlockExtended(
					session, part.PetGridX, part.PetGridY, turn.DstX, turn.DstY, animSkill,
					effPetAtk, effPetMatk, pet.Element, sk, petSkillLv, petExtraMult, nextLocked, petLogTag, RebornJob.none,
					petEp.CritChance, petEp.CritMult, petEp.LowHpBonus, pet.Wis, part.PetStatus.HasAtkDebuff(), part.PetStatus.HasDamageToOne(), petEp.SpDrainWeaponRatio,
					petWeaponId, petFlatBowDmg, petEp.ElementSetAffinity, part.PetStatus.IsShrunk(), petWeaponUndamaged);
				if (petBlock != null)
				{
					if (petEp.SpDrainWeaponRatio > 0.0 && EquipmentPassiveHelper.ConsumePetSpDrainWeaponDurability(pet, EquipmentPassiveHelper.SpDrainWeaponAttackWear) && p != null)
					{
						p.SavePetsNow();
					}
					ApplyLifestealAndManasteal(session, part, true, sk, petBlock);
					if (deferredCounters != null)
					{
						BattleParticipant capPart = part;
						ushort capAnim = animSkill;
						SkillInfo capSk = sk;
						ComboActionBlock capBlock = petBlock;
						deferredCounters.Add(delegate() { TryTriggerMobCounter(session, capPart, true, capAnim, capSk, capBlock); });
					}
					else
					{
						TryTriggerMobCounter(session, part, true, animSkill, sk, petBlock);
					}
				}
				return petBlock;
			}
			return null;
		}

		private static int ExecuteComboGroup(BattleSession session, List<PendingTurn> groupTurns)
		{
			List<PendingTurn> aliveTurns = new List<PendingTurn>(groupTurns.Count);
			for (int i = 0; i < groupTurns.Count; i++)
			{
				if (IsActorAliveForTurn(session, groupTurns[i]))
				{
					aliveTurns.Add(groupTurns[i]);
				}
			}
			if (aliveTurns.Count == 0)
			{
				return 0;
			}

			PendingTurn lead = aliveTurns[0];
			MobFighter lockedPrimary = session.Mobs.FirstOrDefault(m => m.CurHP > 0 && m.GridX == lead.DstX && m.GridY == lead.DstY);
			if (lockedPrimary == null)
			{
				lockedPrimary = session.Mobs.FirstOrDefault(m => m.CurHP > 0);
			}
			if (lockedPrimary == null)
			{
				return 0;
			}

			double comboMult = (aliveTurns.Count >= 2) ? (1.25 + 0.15 * (aliveTurns.Count - 2)) : 1.0;
			List<ComboActionBlock> blocks = new List<ComboActionBlock>(aliveTurns.Count);
			List<Action> deferredCounters = new List<Action>();
			MobFighter lastTarget = lockedPrimary;
			bool isMultiCombo = (aliveTurns.Count >= 2);
			for (int i = 0; i < aliveTurns.Count; i++)
			{
				// Simultaneous combo: lockedPrimary was verified alive before the combo started,
				// so all combo members strike the same lockedPrimary together even if hit #1 overkills it.
				if (!isMultiCombo && (lockedPrimary == null || lockedPrimary.CurHP <= 0))
				{
					lockedPrimary = session.Mobs.FirstOrDefault(m => m.CurHP > 0);
					if (lockedPrimary == null)
					{
						break;
					}
					lastTarget = lockedPrimary;
				}
				ComboActionBlock block = PrepareSingleAttackBlockCore(
					session, aliveTurns[i], comboMult, isMultiCombo ? lockedPrimary : null, deferredCounters);
				if (block != null)
				{
					blocks.Add(block);
				}
			}
			if (blocks.Count == 0)
			{
				return 0;
			}
			if (blocks.Count == 1)
			{
				BroadcastMultiAction(session, blocks[0].SrcX, blocks[0].SrcY, blocks[0].SkillId, blocks[0].Targets);
				SyncAttackBlockMobStats(session, blocks[0]);
			}
			else
			{
				SendPacket comboPkt = BuildComboActionPacket(blocks);
				if (comboPkt != null)
				{
					for (int bi = 0; bi < blocks.Count; bi++)
					{
						ComboActionBlock b = blocks[bi];
						if (b != null)
						{
							BroadcastAoePattern(session, b.SrcX, b.SrcY, ResolveClientAoePattern(b.Targets));
						}
					}
					BroadcastSession(session, comboPkt);
				}
				List<MobFighter> syncedMobs = new List<MobFighter>();
				for (int bi = 0; bi < blocks.Count; bi++)
				{
					ComboActionBlock cb = blocks[bi];
					if (cb == null || cb.Targets == null || session.Mobs == null) continue;
					for (int ti = 0; ti < cb.Targets.Count; ti++)
					{
						BattleTargetResult tr = cb.Targets[ti];
						if (tr == null || tr.Hit == 0) continue;
						for (int mi = 0; mi < session.Mobs.Count; mi++)
						{
							MobFighter cand = session.Mobs[mi];
							if (cand != null && cand.GridX == tr.DstX && cand.GridY == tr.DstY && !syncedMobs.Contains(cand))
							{
								syncedMobs.Add(cand);
								SyncMobHp(session, cand);
							}
						}
					}
				}
				if (lastTarget != null)
				{
					Log(string.Format("[COMBO x{0}] mult={1:F2} target=({2},{3}) mob={4} remHP={5}",
						blocks.Count, comboMult, lastTarget.GridX, lastTarget.GridY, lastTarget.ID, lastTarget.CurHP));
				}
			}
			for (int ci = 0; ci < deferredCounters.Count; ci++)
			{
				deferredCounters[ci]();
			}
			return blocks.Count;
		}

		// Verified against aLogin.exe RE_0078b4f8 (AC 50,6) and FUN_00772424 (actor+0x2784 switch 0..7).
		public static byte ResolveClientAoePattern(List<BattleTargetResult> targets)
		{
			if (targets == null || targets.Count <= 1)
			{
				return 0;
			}
			byte px = targets[0].DstX;
			byte py = targets[0].DstY;
			byte sideMinX = (px <= 2) ? (byte)1 : (byte)3;
			byte sideMaxX = (px <= 2) ? (byte)2 : (byte)4;
			byte otherX = (px == sideMinX) ? sideMaxX : sideMinX;
			for (byte pattern = 1; pattern <= 6; pattern++)
			{
				if (IsCoveredByPattern(pattern, px, py, otherX, sideMinX, sideMaxX, targets))
				{
					return pattern;
				}
			}
			return 7;
		}

		private static bool IsCoveredByPattern(byte pattern, byte px, byte py, byte otherX, byte sideMinX, byte sideMaxX, List<BattleTargetResult> targets)
		{
			if (pattern == 5 && px != 2 && px != 3)
			{
				return false;
			}
			for (int i = 0; i < targets.Count; i++)
			{
				byte x = targets[i].DstX;
				byte y = targets[i].DstY;
				bool ok = false;
				switch (pattern)
				{
					case 1: // front + back pair
						ok = (y == py && (x == px || x == otherX));
						break;
					case 2: // same-row 3-neighbor
						ok = (x == px && y >= 1 && y <= 4 && Math.Abs((int)y - (int)py) <= 1);
						break;
					case 3: // cross (4 tiles)
						ok = (x == px && y >= 1 && y <= 4 && Math.Abs((int)y - (int)py) <= 1) || (x == otherX && y == py);
						break;
					case 4: // entire row (4 tiles)
						ok = (x == px && y >= 1 && y <= 4);
						break;
					case 5: // front + 3 behind (px == 2 or 3)
						ok = (x == px && y == py) || (x == otherX && y >= 1 && y <= 4 && Math.Abs((int)y - (int)py) <= 1);
						break;
					case 6: // 2x3 block (6 tiles)
						ok = (x == sideMinX || x == sideMaxX) && y >= 1 && y <= 4 && Math.Abs((int)y - (int)py) <= 1;
						break;
				}
				if (!ok)
				{
					return false;
				}
			}
			return true;
		}

		private static SendPacket BuildAoePatternPacket(byte srcX, byte srcY, byte pattern)
		{
			SendPacket pkt = new SendPacket();
			pkt.Pack8(50);
			pkt.Pack8(6);
			pkt.Pack8(srcX);
			pkt.Pack8(srcY);
			pkt.Pack8(pattern);
			return pkt;
		}

		private static void BroadcastAoePattern(BattleSession session, byte srcX, byte srcY, byte pattern)
		{
			BroadcastSession(session, BuildAoePatternPacket(srcX, srcY, pattern));
		}

		private static void BroadcastSingleAction(BattleSession session, byte srcX, byte srcY, byte dstX, byte dstY, ushort skillId, byte hit, byte atkType, byte dmgType, uint dmg, byte sign)
		{
			BroadcastAoePattern(session, srcX, srcY, 0);
			SendPacket pkt = new SendPacket();
			pkt.Pack8(50);
			pkt.Pack8(1);
			AppendBattleAction(pkt, srcX, srcY, dstX, dstY, skillId, hit, atkType, dmgType, dmg, sign);
			BroadcastSession(session, pkt);
		}

		private static void BroadcastMultiAction(BattleSession session, byte srcX, byte srcY, ushort skillId, List<BattleTargetResult> targets)
		{
			SendPacket pkt = BuildMultiActionPacket(srcX, srcY, skillId, targets);
			if (pkt != null)
			{
				BroadcastAoePattern(session, srcX, srcY, ResolveClientAoePattern(targets));
				BroadcastSession(session, pkt);
			}
		}

		private static void SendParticipantExit(BattleSession session, BattleParticipant part, bool questNotify, bool broadcastMap)
		{
			if (part == null || part.Player == null || part.Player.isDisconnected()) return;
			Player p = part.Player;
			if (part.Pet != null)
			{
				SendPacket petLeave = new SendPacket();
				petLeave.Pack8(11);
				petLeave.Pack8(1);
				petLeave.Pack8(part.PetGridX);
				petLeave.Pack8(part.PetGridY);
				p.Send(petLeave);
			}
			SendPacket pLeave = new SendPacket();
			pLeave.Pack8(11);
			pLeave.Pack8(1);
			pLeave.Pack8(part.GridX);
			pLeave.Pack8(part.GridY);
			p.Send(pLeave);

			SendPacket pEnd = new SendPacket();
			pEnd.Pack8(11);
			pEnd.Pack8(0);
			pEnd.Pack32(p.CharID);
			pEnd.Pack16(0);
			p.Send(pEnd);
			if (broadcastMap && p.CurMap != null)
			{
				p.CurMap.Broadcast(pEnd, "Ex", p.CharID);
			}
		}

		private static void SendParticipantExit(BattleSession session, BattleParticipant part, bool questNotify)
		{
			SendParticipantExit(session, part, questNotify, true);
		}

		public static int GetAnimWaitMs(ushort skillId, bool isPendingEnd)
		{
			bool isBasicAttack = IsBasicAttackSkill(skillId);
			int ms = isBasicAttack ? 2200 : 3200;
			int animDurMs;
			int lastHitMs;
			if (SkillDatLoader.TryGetAnimTiming(skillId, out animDurMs, out lastHitMs))
			{
				if (lastHitMs > 0)
				{
					int hitNeed = lastHitMs + (isPendingEnd ? 1200 : 900);
					if (hitNeed > ms)
					{
						ms = hitNeed;
					}
				}
				else if (animDurMs > 4800)
				{
					int durNeed = Math.Min(animDurMs, 10000);
					if (durNeed > ms)
					{
						ms = durNeed;
					}
				}
			}
			if (isPendingEnd)
			{
				ms = Math.Max(ms, isBasicAttack ? 3000 : 3800);
			}
			if (ms > 14000)
			{
				ms = 14000;
			}
			return ms;
		}

		private static void ScheduleAnimWait(BattleSession session, int ms)
		{
			session.WaitingForAnim = true;
			session.LastActionSentAt = DateTime.Now;
			session.AnimDeadline = session.LastActionSentAt.AddMilliseconds(ms);
		}

		private static void SendSingleAction(Player p, byte srcX, byte srcY, byte dstX, byte dstY, ushort skillId, byte hit, byte atkType, byte dmgType, uint dmg, byte sign)
		{
			p.Send(BuildAoePatternPacket(srcX, srcY, 0));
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

		public static long CalcMobBaseExp(int mobLevel)
		{
			int lv = Math.Max(1, mobLevel);
			long linear = (long)lv * 25L + 15L;
			long scaled = (long)lv * (long)lv * 2L + (long)lv * 20L + 15L;
			return Math.Max(linear, scaled);
		}

		public static long CalcPetMobBaseExp(int mobLevel)
		{
			return CalcMobBaseExp(mobLevel);
		}

		private static void FinishBattle(BattleSession session, bool won, bool fled)
		{
			if (session == null || session.Ended) return;
			session.Ended = true;
			session.WaitingForAction = false;
			session.WaitingForAnim = false;
			session.PendingEnd = false;
			session.TurnQueue.Clear();
			ClearAllSessionStatuses(session);
			DateTime graceUntil = DateTime.UtcNow.AddSeconds(3);
			for (int i = 0; i < session.Participants.Count; i++)
			{
				BattleParticipant part = session.Participants[i];
				if (part != null && part.Player != null)
				{
					BattleSession removed;
					_sessions.TryRemove(part.Player.CharID, out removed);
					_postBattleGraceUntil[part.Player.CharID] = graceUntil;
					_stepCounters[part.Player.CharID] = 0;
				}
			}
			if (session.Player != null)
			{
				BattleSession removed2;
				_sessions.TryRemove(session.Player.CharID, out removed2);
				_postBattleGraceUntil[session.Player.CharID] = graceUntil;
				_stepCounters[session.Player.CharID] = 0;
			}

			long expGain = 0;
			long petBaseExp = 0;
			int goldGain = 0;
			foreach (MobFighter m in session.Mobs)
			{
				long mobExp = CalcMobBaseExp(m.Level);
				expGain += mobExp;
				petBaseExp += mobExp;
				goldGain += m.Level * 5 + 3;
			}

			bool dropsAwarded = false;
			for (int i = 0; i < session.Participants.Count; i++)
			{
				BattleParticipant part = session.Participants[i];
				if (part == null || part.Fled || part.Player == null || part.Player.isDisconnected()) continue;
				Player p = part.Player;

				if (won)
				{
					byte oldLv = p.Level;
					byte expEquipSlot;
					double equipExpMult = EquipmentPassiveHelper.GetEquipExpMultiplier(p, out expEquipSlot);
					double playerExpMult = p.GetActiveExpMultiplier() * equipExpMult;
					long pExpGain = (long)Math.Round((double)expGain * playerExpMult);
					p.GainExp(pExpGain);
					RemoteControlManager.RecordExpGain(p, pExpGain);
					byte newLv = p.Level;
					bool leveledUp = newLv > oldLv;
					if (leveledUp)
					{
						int nextSp = (int)p.SkillPoints + (int)(newLv - oldLv) * 3;
						p.SkillPoints = (nextSp > (int)ushort.MaxValue) ? ushort.MaxValue : (ushort)nextSp;
						p.FillHP();
						p.FillSP();
					}
					if (p.CurHP <= 0) p.CurHP = Math.Max(1, p.FullHP / 4);
					if (p.CurHP > p.FullHP) p.CurHP = p.FullHP;
					p.AddGold(goldGain);
					p.SendGold();

					int dropCount = 0;
					if (!dropsAwarded)
					{
						dropsAwarded = true;
						Player vacuumOwner = null;
						for (int vi = 0; vi < session.Participants.Count; vi++)
						{
							BattleParticipant vp = session.Participants[vi];
							if (vp != null && !vp.Fled && vp.Player != null && !vp.Player.isDisconnected() &&
								EquipmentPassiveHelper.HasVacuumCleaner(vp.Player))
							{
								vacuumOwner = vp.Player;
								break;
							}
						}
						bool hasVacuum = (vacuumOwner != null);
						Player dropRecipient = hasVacuum ? vacuumOwner : p;
						int dropChancePct = GetMobDropChancePct(dropRecipient);
						bool vacuumFullNotified = false;
						foreach (MobFighter m in session.Mobs)
						{
							if (m.DropItems != null && m.DropItems.Length > 0 && NextRand(0, 100) < dropChancePct)
							{
								if (GrantMobDrop(dropRecipient, m) > 0)
								{
									dropCount++;
								}
								else if (hasVacuum && !vacuumFullNotified)
								{
									vacuumFullNotified = true;
									SendPacket vacWarn = new SendPacket(17652);
									vacWarn.Pack8(2);
									vacWarn.Pack8(2);
									vacWarn.Pack32(0);
									vacWarn.PackString("[吸塵器] 背包已滿，無法自動拾取戰利品！");
									dropRecipient.Send(vacWarn);
								}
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
							try { global::System.cGlobal.gCharacterDataBase.WritePlayer(p.CharID, p); } catch { }
						}
					}

					p.Send8_1(leveledUp);
					if (part.Pet != null)
					{
						if (part.Pet.CurHP > 0)
						{
							int petExpEquipIdx;
							double petEquipExpMult = EquipmentPassiveHelper.GetPetEquipExpMultiplier(part.Pet, out petExpEquipIdx);
							double expMult = p.GetActiveExpMultiplier() * petEquipExpMult;
							long petExpGain = (long)Math.Round((double)petBaseExp * expMult);
							if (petExpGain < pExpGain) petExpGain = pExpGain;
							bool petLeveled = part.Pet.GainExp(petExpGain);
							if (petLeveled && p.MountedPetSlot == part.Pet.Slot)
							{
								p.RecalcMountedSaddleBonuses(true);
							}
							if (petExpEquipIdx >= 0 && petExpEquipIdx < 6 && petEquipExpMult > 1.0 &&
								part.Pet.EquipDamages != null && petExpEquipIdx < part.Pet.EquipDamages.Length &&
								part.Pet.EquipDamages[petExpEquipIdx] < 100)
							{
								part.Pet.EquipDamages[petExpEquipIdx] = (byte)Math.Min(100, (int)part.Pet.EquipDamages[petExpEquipIdx] + 1);
								Log(string.Format("PetEquipExpBonus(127/126) char={0} pet={1} idx={2} item={3} mult={4:0.##}x damage={5}/100",
									p.CharID, part.Pet.NpcID, petExpEquipIdx, part.Pet.GetEquipId(petExpEquipIdx), petEquipExpMult, part.Pet.EquipDamages[petExpEquipIdx]));
							}
							Log(string.Format("PetVictory char={0} pet={1} exp=+{2} (base={3} mult={4:0.##}) lv={5} leveled={6}",
								p.CharID, part.Pet.NpcID, petExpGain, petBaseExp, expMult, part.Pet.Level, petLeveled));
						}
						if (part.Pet.Amity <= 0 && EquipmentPassiveHelper.HasPetNoFleeThread(part.Pet))
						{
							Log(string.Format("PetNoFleeThread PROTECTED(equip 122) char={0} pet={1} slot={2} amity=0 (betrayal prevented)", p.CharID, part.Pet.NpcID, part.Pet.Slot));
						}
						p.SendPetAllStats(part.Pet);
						p.SavePetsNow();
					}
					if (expEquipSlot >= 1 && expEquipSlot <= 6 && equipExpMult > 1.0)
					{
						Equip expEq = p[expEquipSlot];
						if (expEq != null && expEq.ItemID != 0 && expEq.Damage < 100)
						{
							expEq.Damage = (byte)Math.Min(100, (int)expEq.Damage + 1);
							Action<uint, Player> dirtyCb = Player.OnPlayerDirty;
							if (dirtyCb != null && p.CharID > 0)
							{
								try { dirtyCb(p.CharID, p); } catch { }
							}
							Log(string.Format("EquipExpBonus(127/126) char={0} slot={1} item={2} mult={3:0.##}x damage={4}/100",
								p.CharID, expEquipSlot, expEq.ItemID, equipExpMult, expEq.Damage));
						}
					}
					Log(string.Format("Victory char={0} exp=+{1} (base={2} mult={3:0.##}x) gold=+{4} drops={5} lv={6}->{7}", p.CharID, pExpGain, expGain, playerExpMult, goldGain, dropCount, oldLv, newLv));
				}
				else if (!fled)
				{
					p.CurHP = Math.Max(1, p.FullHP / 4);
					p.Send8_1(false);
					if (part.Pet != null)
					{
						if (part.Pet.CurHP <= 0)
						{
							if (!p.RevivePet(part.Pet.Slot, 0, 0, false, true))
							{
								part.Pet.CurHP = Math.Max(1, part.Pet.FullHP / 4);
								p.SendPetStat(part.Pet.Slot, 25, part.Pet.CurHP, 0);
								p.SendPetStat(part.Pet.Slot, 26, Math.Max(0, part.Pet.CurSP), 0);
								p.SavePetsNow();
							}
						}
						else
						{
							p.SendPetStat(part.Pet.Slot, 25, part.Pet.CurHP, 0);
							p.SendPetStat(part.Pet.Slot, 26, Math.Max(0, part.Pet.CurSP), 0);
							p.SavePetsNow();
						}
					}
					bool playerDeathProtected = EquipmentPassiveHelper.HasDeathProtection(p) || MallBoxHelper.HasDreamGuard(p.CharID);
					if (playerDeathProtected)
					{
						Log(string.Format("Defeat PROTECTED(equip 115) char={0} expPenaltyExempt=true restoredHP={1}", p.CharID, p.CurHP));
					}
					else
					{
						Log(string.Format("Defeat char={0} restoredHP={1}", p.CharID, p.CurHP));
					}
				}
				else
				{
					if (p.CurHP <= 0) p.CurHP = 1;
					if (p.CurHP > p.FullHP) p.CurHP = p.FullHP;
					p.Send8_1(false);
					if (part.Pet != null)
					{
						p.SendPetStat(part.Pet.Slot, 25, Math.Max(0, part.Pet.CurHP), 0);
						p.SendPetStat(part.Pet.Slot, 26, Math.Max(0, part.Pet.CurSP), 0);
						p.SavePetsNow();
					}
					Log(string.Format("Fled char={0}", p.CharID));
				}

				ApplyPostBattleEquipDurabilityWear(p, 20);
				SendParticipantExit(session, part, true, false);
			}

			for (int i = 0; i < session.Participants.Count; i++)
			{
				BattleParticipant part = session.Participants[i];
				if (part == null || part.Fled || part.Player == null || part.Player.isDisconnected()) continue;
				Player p = part.Player;
				if (p.CurMap != null)
				{
					SendPacket pEnd = new SendPacket();
					pEnd.Pack8(11);
					pEnd.Pack8(0);
					pEnd.Pack32(p.CharID);
					pEnd.Pack16(0);
					p.CurMap.Broadcast(pEnd, "Ex", p.CharID);
				}
			}

			if (session.OnBattleFinished != null && session.Player != null && !session.Player.isDisconnected())
			{
				BattleParticipant initiator = FindParticipant(session, session.Player.CharID);
				bool initiatorWon = won && !fled && (initiator == null || !initiator.Fled);
				session.PendingFinishCallback = session.OnBattleFinished;
				session.PendingFinishPlayer = session.Player;
				session.PendingFinishWon = initiatorWon;
				session.OnBattleFinished = null;
			}
		}

		private static BattleParticipant EnsureParticipantForLegacy(BattleSession session, Player p)
		{
			BattleParticipant part = FindParticipant(session, p.CharID);
			if (part == null)
			{
				part = new BattleParticipant();
				part.Player = p;
				part.GridX = session.PlayerGridX;
				part.GridY = session.PlayerGridY;
				part.Pet = session.Pet;
				part.PetGridX = session.PetGridX;
				part.PetGridY = session.PetGridY;
			}
			return part;
		}

		private static void ExecutePlayerItemTurn(BattleSession session, Player p, PendingTurn turn)
		{
			ExecuteParticipantItemTurn(session, EnsureParticipantForLegacy(session, p), turn);
		}

		private static bool TryExecuteParticipantFlee(BattleSession session, BattleParticipant part, bool isPet, ushort skillId)
		{
			if (session == null || part == null || part.Player == null)
			{
				return false;
			}
			if (part.Fled || session.PendingEnd)
			{
				return false;
			}
			Player p = part.Player;
			PetData pet = isPet ? part.Pet : null;
			if (isPet && pet == null)
			{
				return false;
			}
			byte actorX = isPet ? part.PetGridX : part.GridX;
			byte actorY = isPet ? part.PetGridY : part.GridY;
			if (session.NoFlee)
			{
				BroadcastSingleAction(session, actorX, actorY, actorX, actorY, skillId, 0, 17, 25, 0, 0);
				SendBattleChatNotice(p, "[戰鬥] 此戰鬥禁止逃跑！");
				Log(string.Format("Flee blocked (NoFlee) char={0} isPet={1}", p.CharID, isPet));
				return false;
			}
			int maxMobLv = 1;
			int maxMobSpd = 1;
			for (int mi = 0; mi < session.Mobs.Count; mi++)
			{
				MobFighter mf = session.Mobs[mi];
				if (mf != null && mf.CurHP > 0)
				{
					if (mf.Level > maxMobLv) maxMobLv = mf.Level;
					if (mf.FullSpd > maxMobSpd) maxMobSpd = mf.FullSpd;
				}
			}
			int actorLevel = isPet ? (int)pet.Level : (int)p.Level;
			int actorSpd = isPet ? pet.FullSpd : p.FullSpd;
			int fleeBonus = isPet ? EquipmentPassiveHelper.GetPetFleeChanceBonus(pet) : EquipmentPassiveHelper.GetFleeChanceBonus(p);
			int fleeChance = CalcFleeChance(actorLevel, actorSpd, maxMobLv, maxMobSpd, fleeBonus);
			bool ok = NextRand(0, 100) < fleeChance;
			BroadcastSingleAction(session, actorX, actorY, actorX, actorY, skillId, ok ? (byte)1 : (byte)0, 17, 25, 0, 0);
			Log(string.Format("Flee char={0} isPet={1} chance={2} ok={3}", p.CharID, isPet, fleeChance, ok));
			if (ok)
			{
				ApplyParticipantFleeSuccess(session, part);
			}
			return ok;
		}

		private static void ApplyParticipantFleeSuccess(BattleSession session, BattleParticipant part)
		{
			if (session == null || part == null || part.Player == null) return;
			Player p = part.Player;
			int activeCount = session.Participants.Count(pt => pt != null && !pt.Fled && pt.Player != null && !pt.Player.isDisconnected());
			if (activeCount <= 1)
			{
				session.TurnQueue.Clear();
				session.PendingEnd = true;
				session.PendingFlee = true;
				session.PendingWin = false;
			}
			else
			{
				part.Fled = true;
				part.Guarding = false;
				part.PetGuarding = false;
				part.PlayerStatus.ClearAll();
				part.PetStatus.ClearAll();
				BattleSession dummy;
				_sessions.TryRemove(p.CharID, out dummy);
				BroadcastSession(session, Tools.FromFormat("bbbb", 11, 1, part.GridX, part.GridY));
				if (part.Pet != null)
				{
					BroadcastSession(session, Tools.FromFormat("bbbb", 11, 1, part.PetGridX, part.PetGridY));
					p.SendPetStat(part.Pet.Slot, 25, Math.Max(0, part.Pet.CurHP), 0);
					p.SendPetStat(part.Pet.Slot, 26, Math.Max(0, part.Pet.CurSP), 0);
					p.SavePetsNow();
				}
				if (p.CurHP <= 0) p.CurHP = 1;
				p.Send8_1(false);
				SendParticipantExit(session, part, false);
				if (!AnyParticipantAlive(session))
				{
					session.TurnQueue.Clear();
					session.PendingEnd = true;
					session.PendingWin = false;
					session.PendingFlee = false;
				}
			}
		}

		private static MobFighter FindLivingMobAtOrFirst(BattleSession session, byte dstX, byte dstY)
		{
			if (session == null || session.Mobs == null) return null;
			MobFighter target = session.Mobs.FirstOrDefault(m => m != null && m.CurHP > 0 && m.GridX == dstX && m.GridY == dstY);
			if (target == null)
			{
				target = session.Mobs.FirstOrDefault(m => m != null && m.CurHP > 0);
			}
			return target;
		}

		private static void SendBattleChatNotice(Player p, string msg)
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

		private static bool IsConsumableBattleItem(ItemPriceInfo info)
		{
			if (info == null) return false;
			if (info.WearAt >= 1 && info.WearAt <= 6) return false;
			return info.Type == 24 || info.Type == 25 || info.Type == 26 || info.WearAt == 8;
		}

		private static bool TryResolveGenericBattleThrowable(
			ItemPriceInfo info,
			string itemName,
			out int fixedDmg,
			out BattleDebuffKind debuffKind,
			out int debuffTurns)
		{
			fixedDmg = 0;
			debuffKind = BattleDebuffKind.None;
			debuffTurns = 0;
			if (!IsConsumableBattleItem(info) || string.IsNullOrEmpty(itemName))
			{
				return false;
			}
			if (itemName.IndexOf("手榴彈", StringComparison.Ordinal) >= 0)
			{
				fixedDmg = 800;
				return true;
			}
			if (itemName.IndexOf("煙霧彈", StringComparison.Ordinal) >= 0)
			{
				fixedDmg = 100;
				debuffKind = BattleDebuffKind.Atk;
				debuffTurns = 2;
				return true;
			}
			if (itemName.IndexOf("炸彈", StringComparison.Ordinal) >= 0)
			{
				fixedDmg = 400;
				return true;
			}
			if (itemName.IndexOf("香蕉皮", StringComparison.Ordinal) >= 0 ||
				itemName.IndexOf("芭蕉皮", StringComparison.Ordinal) >= 0)
			{
				fixedDmg = 150;
				debuffKind = BattleDebuffKind.Spd;
				debuffTurns = 2;
				return true;
			}
			if (itemName.IndexOf("保齡球", StringComparison.Ordinal) >= 0)
			{
				fixedDmg = 500;
				return true;
			}
			return false;
		}

		private static bool IsAnyAllyTile(BattleSession session, byte dstX, byte dstY)
		{
			if (session == null) return false;
			if (session.Participants != null)
			{
				for (int i = 0; i < session.Participants.Count; i++)
				{
					BattleParticipant pt = session.Participants[i];
					if (pt == null || pt.Fled || pt.Player == null || pt.Player.isDisconnected()) continue;
					if (pt.GridX == dstX && pt.GridY == dstY) return true;
					if (pt.Pet != null && pt.PetGridX == dstX && pt.PetGridY == dstY) return true;
				}
			}
			if (session.QuestAllies != null)
			{
				for (int i = 0; i < session.QuestAllies.Count; i++)
				{
					MobFighter qa = session.QuestAllies[i];
					if (qa != null && qa.GridX == dstX && qa.GridY == dstY) return true;
				}
			}
			return false;
		}

		private static bool ResolveDeadAllyTarget(
			BattleSession session,
			byte dstX,
			byte dstY,
			out BattleParticipant targetPart,
			out bool targetIsPet)
		{
			targetPart = null;
			targetIsPet = false;
			if (session == null || session.Participants == null) return false;

			// 1. Exact grid match on a dead party player or active pet
			for (int i = 0; i < session.Participants.Count; i++)
			{
				BattleParticipant pt = session.Participants[i];
				if (pt == null || pt.Fled || pt.Player == null || pt.Player.isDisconnected()) continue;
				if (pt.Player.CurHP <= 0 && pt.GridX == dstX && pt.GridY == dstY)
				{
					if (pt.PlayerStatus != null && pt.PlayerStatus.IsNoRevive()) return false;
					targetPart = pt;
					targetIsPet = false;
					return true;
				}
				if (pt.Pet != null && pt.Pet.CurHP <= 0 && pt.PetGridX == dstX && pt.PetGridY == dstY)
				{
					if (pt.PetStatus != null && pt.PetStatus.IsNoRevive()) return false;
					targetPart = pt;
					targetIsPet = true;
					return true;
				}
			}

			// 2. Fallback: first dead player, then first dead pet (skipping NoRevive targets)
			for (int i = 0; i < session.Participants.Count; i++)
			{
				BattleParticipant pt = session.Participants[i];
				if (pt == null || pt.Fled || pt.Player == null || pt.Player.isDisconnected()) continue;
				if (pt.Player.CurHP <= 0 && (pt.PlayerStatus == null || !pt.PlayerStatus.IsNoRevive()))
				{
					targetPart = pt;
					targetIsPet = false;
					return true;
				}
			}
			for (int i = 0; i < session.Participants.Count; i++)
			{
				BattleParticipant pt = session.Participants[i];
				if (pt == null || pt.Fled || pt.Player == null || pt.Player.isDisconnected()) continue;
				if (pt.Pet != null && pt.Pet.CurHP <= 0 && (pt.PetStatus == null || !pt.PetStatus.IsNoRevive()))
				{
					targetPart = pt;
					targetIsPet = true;
					return true;
				}
			}
			return false;
		}

		private static void SyncAllyBattleStats(BattleSession session, BattleParticipant tgtPart, bool tgtIsPet)
		{
			if (session == null || tgtPart == null) return;
			if (tgtIsPet && tgtPart.Pet != null)
			{
				SyncBattleActorHp(session, tgtPart, true);
				SyncBattleActorSp(session, tgtPart, true);
				if (tgtPart.Player != null)
				{
					tgtPart.Player.SavePetsNow();
				}
			}
			else if (tgtPart.Player != null)
			{
				SyncBattleActorHp(session, tgtPart, false);
				SyncBattleActorSp(session, tgtPart, false);
				tgtPart.Player.Send8_1(false);
			}
		}

		private static bool TryResolveGlazeElementItem(ushort itemId, out Affinity element, out int baseDamage)
		{
			element = Affinity.Normal;
			baseDamage = 0;
			switch (itemId)
			{
				case 33040: element = Affinity.Earth; baseDamage = 450; return true;
				case 33041: element = Affinity.Water; baseDamage = 450; return true;
				case 33042: element = Affinity.Fire; baseDamage = 450; return true;
				case 33043: element = Affinity.Wind; baseDamage = 450; return true;
				case 33047: element = Affinity.Earth; baseDamage = 800; return true;
				case 33048: element = Affinity.Water; baseDamage = 800; return true;
				case 33049: element = Affinity.Fire; baseDamage = 800; return true;
				case 33050: element = Affinity.Wind; baseDamage = 800; return true;
				case 33057: element = Affinity.Earth; baseDamage = 1200; return true;
				case 33058: element = Affinity.Water; baseDamage = 1200; return true;
				case 33059: element = Affinity.Fire; baseDamage = 1200; return true;
				case 33060: element = Affinity.Wind; baseDamage = 1200; return true;
				default: return false;
			}
		}

		private static void CheckAndFlagAllMobsDefeated(BattleSession session)
		{
			if (!session.PendingEnd && session.Mobs.Count > 0 && session.Mobs.All(m => m.CurHP <= 0))
			{
				session.TurnQueue.Clear();
				session.PendingEnd = true;
				session.PendingWin = true;
				session.PendingFlee = false;
			}
		}

		private static void ExecuteParticipantItemTurn(BattleSession session, BattleParticipant part, PendingTurn turn)
		{
			Player p = part.Player;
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
			}

			byte actorX = (turn.ActorIndex == -1) ? part.PetGridX : part.GridX;
			byte actorY = (turn.ActorIndex == -1) ? part.PetGridY : part.GridY;

			// 1. Escape Button: 34164 逃生按鈕 (125 uses via Damage; blocked in quest/NoFlee battle)
			if (turn.ItemId == 34164)
			{
				if (foundSlot == 0 || p.Inv == null)
				{
					BroadcastSingleAction(session, actorX, actorY, actorX, actorY, 10024, 0, 4, EffectCodeHp, 0, 0);
					return;
				}
				if (session.BattleType == eBattleType.quest || session.OnBattleFinished != null || session.NoFlee)
				{
					BroadcastSingleAction(session, actorX, actorY, actorX, actorY, 18001, 0, 17, EffectCodeHp, 0, 0);
					SendBattleChatNotice(p, "[戰鬥] 此戰鬥中無法使用逃生按鈕逃跑！");
					Log(string.Format("Battle item 34164 blocked char={0} noFlee={1}", p.CharID, session.NoFlee));
					return;
				}
				InvItem escItem = p.Inv[foundSlot];
				if (escItem == null || escItem.ItemID != 34164 || escItem.Ammt == 0)
				{
					BroadcastSingleAction(session, actorX, actorY, actorX, actorY, 18001, 0, 17, EffectCodeHp, 0, 0);
					return;
				}
				int usedCount = escItem.Damage + 1;
				if (usedCount >= 125)
				{
					InvItem remEsc = p.Inv.RemoveItem(foundSlot, 1, true);
					if (remEsc == null || remEsc.Ammt == 0)
					{
						BroadcastSingleAction(session, actorX, actorY, actorX, actorY, 18001, 0, 17, EffectCodeHp, 0, 0);
						return;
					}
				}
				else
				{
					escItem.Damage++;
					p.Inv.SendSlotRefresh(foundSlot);
				}
				BroadcastSingleAction(session, part.GridX, part.GridY, part.GridX, part.GridY, 18001, 1, 17, EffectCodeHp, 0, 0);
				ApplyParticipantFleeSuccess(session, part);
				if (Player.OnPlayerDirty != null && p.CharID > 0) Player.OnPlayerDirty(p.CharID, p);
				Log(string.Format("Battle item 34164 escaped char={0} slot={1} uses={2}/125", p.CharID, foundSlot, usedCount));
				return;
			}

			// 1b. Victory Medal: 34165 勝利金牌 (instant win in non-Boss / non-quest / non-PK battle)
			if (turn.ItemId == 34165)
			{
				if (foundSlot == 0 || p.Inv == null)
				{
					BroadcastSingleAction(session, actorX, actorY, actorX, actorY, 10024, 0, 4, EffectCodeHp, 0, 0);
					return;
				}
				bool hasBossMob = false;
				for (int mi = 0; mi < session.Mobs.Count; mi++)
				{
					if (IsBossMob(session.Mobs[mi]))
					{
						hasBossMob = true;
						break;
					}
				}
				if (session.BattleIsBoss || hasBossMob || session.BattleMustLose ||
					session.BattleType == eBattleType.pk || session.BattleType == eBattleType.quest || session.OnBattleFinished != null)
				{
					BroadcastSingleAction(session, actorX, actorY, actorX, actorY, 10024, 0, 4, EffectCodeHp, 0, 0);
					SendBattleChatNotice(p, "[戰鬥] Boss 戰、任務戰或 PK 戰無法使用勝利金牌！");
					Log(string.Format("Battle item 34165 blocked char={0} boss={1} type={2}", p.CharID, session.BattleIsBoss || hasBossMob, session.BattleType));
					return;
				}
				InvItem remMedal = p.Inv.RemoveItem(foundSlot, 1, true);
				if (remMedal == null || remMedal.Ammt == 0)
				{
					BroadcastSingleAction(session, actorX, actorY, actorX, actorY, 10024, 0, 4, EffectCodeHp, 0, 0);
					return;
				}
				for (int mi = 0; mi < session.Mobs.Count; mi++)
				{
					MobFighter m = session.Mobs[mi];
					if (m != null && m.CurHP > 0)
					{
						int dealt = m.CurHP;
						m.CurHP = 0;
						BroadcastSingleAction(session, actorX, actorY, m.GridX, m.GridY, 10024, 1, 0, EffectCodeHp, (uint)dealt, 1);
						SyncMobHp(session, m);
					}
				}
				session.TurnQueue.Clear();
				session.PendingEnd = true;
				session.PendingWin = true;
				session.PendingFlee = false;
				SendBattleChatNotice(p, "[戰鬥] 使用 勝利金牌，直接獲得本場戰鬥勝利！");
				if (Player.OnPlayerDirty != null && p.CharID > 0) Player.OnPlayerDirty(p.CharID, p);
				Log(string.Format("Battle item 34165 instant victory char={0} slot={1}", p.CharID, foundSlot));
				return;
			}

			// 2. Revive items: Feathers (46004/25043/33020/33056 -> ~50% HP or RestoreHP) & Bloods (33031/33033/33062 -> 100% HP/SP)
			bool isReviveFeather = (turn.ItemId == 46004 || turn.ItemId == 25043 || turn.ItemId == 33020 || turn.ItemId == 33056);
			bool isReviveBlood = (turn.ItemId == 33031 || turn.ItemId == 33033 || turn.ItemId == 33062);
			if (isReviveFeather || isReviveBlood)
			{
				if (foundSlot == 0 || p.Inv == null)
				{
					BroadcastSingleAction(session, actorX, actorY, actorX, actorY, 10024, 0, 4, EffectCodeHp, 0, 0);
					return;
				}
				BattleParticipant deadPart;
				bool deadIsPet;
				if (!ResolveDeadAllyTarget(session, turn.DstX, turn.DstY, out deadPart, out deadIsPet))
				{
					// No dead ally: do NOT consume revive item
					BroadcastSingleAction(session, actorX, actorY, actorX, actorY, 10024, 0, 4, EffectCodeHp, 0, 0);
					SendBattleChatNotice(p, "[戰鬥] 沒有陣亡的友方目標，未消耗復活道具。");
					return;
				}
				InvItem srcRev = p.Inv[foundSlot];
				int itemRestoreHp = (srcRev != null && srcRev.RestoreHP > 0) ? srcRev.RestoreHP : 0;
				InvItem remRev = p.Inv.RemoveItem(foundSlot, 1, true);
				if (remRev == null || remRev.Ammt == 0)
				{
					BroadcastSingleAction(session, actorX, actorY, actorX, actorY, 10024, 0, 4, EffectCodeHp, 0, 0);
					return;
				}
				int revivedHp = 0;
				int revivedSp = 0;
				byte revX = deadIsPet ? deadPart.PetGridX : deadPart.GridX;
				byte revY = deadIsPet ? deadPart.PetGridY : deadPart.GridY;
				List<BattleEffect> revEffects = new List<BattleEffect>();
				if (deadIsPet && deadPart.Pet != null)
				{
					deadPart.PetStatus.ClearAll();
					int fullHp = Math.Max(1, deadPart.Pet.FullHP);
					int fullSp = Math.Max(0, deadPart.Pet.FullSP);
					if (isReviveBlood)
					{
						revivedHp = fullHp;
						revivedSp = Math.Max(0, fullSp - Math.Max(0, deadPart.Pet.CurSP));
						deadPart.Pet.CurHP = fullHp;
						deadPart.Pet.CurSP = fullSp;
					}
					else
					{
						revivedHp = (itemRestoreHp > 0) ? Math.Min(fullHp, itemRestoreHp) : Math.Max(1, fullHp / 2);
						deadPart.Pet.CurHP = revivedHp;
					}
				}
				else if (deadPart.Player != null)
				{
					deadPart.PlayerStatus.ClearAll();
					int fullHp = Math.Max(1, deadPart.Player.FullHP);
					int fullSp = Math.Max(0, deadPart.Player.FullSP);
					if (isReviveBlood)
					{
						revivedHp = fullHp;
						revivedSp = Math.Max(0, fullSp - Math.Max(0, deadPart.Player.CurSP));
						deadPart.Player.CurHP = fullHp;
						deadPart.Player.CurSP = fullSp;
					}
					else
					{
						revivedHp = (itemRestoreHp > 0) ? Math.Min(fullHp, itemRestoreHp) : Math.Max(1, fullHp / 2);
						deadPart.Player.CurHP = revivedHp;
					}
				}
				revEffects.Add(new BattleEffect(EffectCodeHp, (uint)Math.Max(1, revivedHp), 0));
				if (isReviveBlood && revivedSp > 0)
				{
					revEffects.Add(new BattleEffect(EffectCodeSp, (uint)revivedSp, 0));
				}
				BattleTargetResult revRes = new BattleTargetResult();
				revRes.DstX = revX;
				revRes.DstY = revY;
				revRes.Hit = 1;
				revRes.AtkType = 4;
				revRes.Effects = revEffects;
				List<BattleTargetResult> revList = new List<BattleTargetResult>(1);
				revList.Add(revRes);
				BroadcastMultiAction(session, actorX, actorY, 10024, revList);
				SyncAllyBattleStats(session, deadPart, deadIsPet);
				if (Player.OnPlayerDirty != null && p.CharID > 0) Player.OnPlayerDirty(p.CharID, p);
				Log(string.Format("Battle revive item {0} char={1} targetChar={2} targetPet={3} hp={4} sp+={5}",
					turn.ItemId, p.CharID, deadPart.Player != null ? deadPart.Player.CharID : 0u, deadIsPet, revivedHp, revivedSp));
				return;
			}

			// 3. Cure status items: 33018 解毒藥水, 33004 氨水, 33019 痊癒藥水, 32310 痊癒聖水 (SpecialStatus == 25)
			InvItem preCureItem = (foundSlot > 0 && p.Inv != null) ? p.Inv[foundSlot] : null;
			bool isCureFullHpItem = (turn.ItemId == 33019 || turn.ItemId == 32310 || (preCureItem != null && preCureItem.FullRestoreHP && !preCureItem.FullRestoreSP));
			if (turn.ItemId == 33018 || turn.ItemId == 33004 || isCureFullHpItem)
			{
				if (foundSlot == 0 || p.Inv == null)
				{
					BroadcastSingleAction(session, actorX, actorY, actorX, actorY, 10024, 0, 4, EffectCodeHp, 0, 0);
					return;
				}
				List<AllyTarget> cureTargets = ResolveAllyTargets(session, part, (turn.ActorIndex == -1), turn.DstX, turn.DstY, 1, false, false);
				if (cureTargets.Count == 0 || cureTargets[0].Participant == null)
				{
					BroadcastSingleAction(session, actorX, actorY, actorX, actorY, 10024, 0, 4, EffectCodeHp, 0, 0);
					return;
				}
				BattleParticipant tgtPart = cureTargets[0].Participant;
				bool tgtIsPet = cureTargets[0].IsPet;
				BattleStatusState st = tgtIsPet ? tgtPart.PetStatus : tgtPart.PlayerStatus;
				if (isCureFullHpItem)
				{
					int tgtCurHp = (tgtIsPet && tgtPart.Pet != null) ? tgtPart.Pet.CurHP : ((tgtPart.Player != null) ? tgtPart.Player.CurHP : 0);
					int tgtFullHp = (tgtIsPet && tgtPart.Pet != null) ? tgtPart.Pet.FullHP : ((tgtPart.Player != null) ? tgtPart.Player.FullHP : 0);
					bool needsHp = (tgtCurHp > 0 && tgtCurHp < tgtFullHp);
					bool hasNeg = st.HasAnyNegativeStatus();
					if (!needsHp && !hasNeg)
					{
						BroadcastSingleAction(session, actorX, actorY, actorX, actorY, 10024, 0, 4, EffectCodeHp, 0, 0);
						return;
					}
				}
				InvItem srcCure = p.Inv[foundSlot];
				int cureHealSp = (isCureFullHpItem && srcCure != null && srcCure.RestoreSP > 0) ? srcCure.RestoreSP : 0;
				InvItem remCure = p.Inv.RemoveItem(foundSlot, 1, true);
				if (remCure == null || remCure.Ammt == 0)
				{
					BroadcastSingleAction(session, actorX, actorY, actorX, actorY, 10024, 0, 4, EffectCodeHp, 0, 0);
					return;
				}
				byte cureTgtX = tgtIsPet ? tgtPart.PetGridX : tgtPart.GridX;
				byte cureTgtY = tgtIsPet ? tgtPart.PetGridY : tgtPart.GridY;
				int cureHealHp = 0;
				if (turn.ItemId == 33018)
				{
					RemoveStatusAndSyncVisual(session, st, cureTgtX, cureTgtY, BattleStatusType.Poison);
				}
				else if (turn.ItemId == 33004)
				{
					List<BattleStatusType> removed33004 = new List<BattleStatusType>();
					if (st.Remove(BattleStatusType.Confuse)) removed33004.Add(BattleStatusType.Confuse);
					if (st.Remove(BattleStatusType.Sleep)) removed33004.Add(BattleStatusType.Sleep);
					if (st.Remove(BattleStatusType.Paralyze)) removed33004.Add(BattleStatusType.Paralyze);
					if (st.Remove(BattleStatusType.Seal)) removed33004.Add(BattleStatusType.Seal);
					if (removed33004.Count > 0) SyncRemovedStatusesVisual(session, st, cureTgtX, cureTgtY, removed33004);
				}
				else // 33019 痊癒藥水 / 32310 痊癒聖水 (SpecialStatus == 25)
				{
					ClearTurnStatusesAndSyncVisual(session, st, cureTgtX, cureTgtY);
					st.ClearDebuffs();
					st.DamageToOneTurns = 0;
					st.CurseTurns = 0;
					st.DustSealTurns = 0;
					st.ShrinkTurns = 0;
					if (tgtIsPet && tgtPart.Pet != null)
					{
						cureHealHp = Math.Max(0, tgtPart.Pet.FullHP - tgtPart.Pet.CurHP);
					}
					else if (tgtPart.Player != null)
					{
						cureHealHp = Math.Max(0, tgtPart.Player.FullHP - tgtPart.Player.CurHP);
					}
				}
				List<BattleEffect> cureEffects = new List<BattleEffect>();
				if (cureHealHp > 0)
				{
					if (tgtIsPet && tgtPart.Pet != null)
					{
						tgtPart.Pet.CurHP = Math.Min(tgtPart.Pet.FullHP, tgtPart.Pet.CurHP + cureHealHp);
					}
					else if (tgtPart.Player != null)
					{
						tgtPart.Player.CurHP = Math.Min(tgtPart.Player.FullHP, tgtPart.Player.CurHP + cureHealHp);
					}
					cureEffects.Add(new BattleEffect(EffectCodeHp, (uint)cureHealHp, 0));
				}
				if (cureHealSp > 0)
				{
					if (tgtIsPet && tgtPart.Pet != null)
					{
						tgtPart.Pet.CurSP = Math.Min(tgtPart.Pet.FullSP, tgtPart.Pet.CurSP + cureHealSp);
					}
					else if (tgtPart.Player != null)
					{
						tgtPart.Player.CurSP = Math.Min(tgtPart.Player.FullSP, tgtPart.Player.CurSP + cureHealSp);
					}
					cureEffects.Add(new BattleEffect(EffectCodeSp, (uint)cureHealSp, 0));
				}
				if (cureEffects.Count == 0)
				{
					cureEffects.Add(new BattleEffect(EffectCodeHp, 0u, 0));
				}
				BattleTargetResult cureRes = new BattleTargetResult();
				cureRes.DstX = tgtIsPet ? tgtPart.PetGridX : tgtPart.GridX;
				cureRes.DstY = tgtIsPet ? tgtPart.PetGridY : tgtPart.GridY;
				cureRes.Hit = 1;
				cureRes.AtkType = 4;
				cureRes.Effects = cureEffects;
				List<BattleTargetResult> cureList = new List<BattleTargetResult>(1);
				cureList.Add(cureRes);
				BroadcastMultiAction(session, actorX, actorY, 10024, cureList);
				SyncAllyBattleStats(session, tgtPart, tgtIsPet);
				if (Player.OnPlayerDirty != null && p.CharID > 0) Player.OnPlayerDirty(p.CharID, p);
				Log(string.Format("Battle cure item {0} char={1} targetPet={2} hp+={3} sp+={4}",
					turn.ItemId, p.CharID, tgtIsPet, cureHealHp, cureHealSp));
				return;
			}

			// 4. Glaze / Liuli elemental magic damage items: 33040..33043, 33047..33050, 33057..33060
			Affinity glazeElem;
			int glazeBaseDmg;
			if (TryResolveGlazeElementItem(turn.ItemId, out glazeElem, out glazeBaseDmg))
			{
				MobFighter targetMob = FindLivingMobAtOrFirst(session, turn.DstX, turn.DstY);
				if (foundSlot == 0 || targetMob == null)
				{
					BroadcastSingleAction(session, actorX, actorY, actorX, actorY, 10024, 0, 4, EffectCodeHp, 0, 0);
					return;
				}
				InvItem remGlaze = p.Inv.RemoveItem(foundSlot, 1, true);
				if (remGlaze == null || remGlaze.Ammt == 0)
				{
					BroadcastSingleAction(session, actorX, actorY, actorX, actorY, 10024, 0, 4, EffectCodeHp, 0, 0);
					return;
				}
				BattleStatusState ms = GetMobStatus(session, targetMob);
				double elemMult = GetElementMultiplier(glazeElem, targetMob.Element);
				int rawDmg = Math.Max(1, (int)Math.Round(glazeBaseDmg * elemMult));
				int dmg = Math.Min(targetMob.CurHP, rawDmg);
				targetMob.CurHP = Math.Max(0, targetMob.CurHP - dmg);
				if (dmg > 0) RemoveStatusAndSyncVisual(session, ms, targetMob.GridX, targetMob.GridY, BattleStatusType.Sleep);
				if (targetMob.CurHP <= 0) ClearStatusesAndSyncVisual(session, ms, targetMob.GridX, targetMob.GridY, false, false);

				BattleTargetResult glRes = new BattleTargetResult();
				glRes.DstX = targetMob.GridX;
				glRes.DstY = targetMob.GridY;
				glRes.Hit = 1;
				glRes.AtkType = 0;
				glRes.Effects.Add(new BattleEffect(EffectCodeHp, (uint)dmg, 1));
				List<BattleTargetResult> glList = new List<BattleTargetResult>(1);
				glList.Add(glRes);
				BroadcastMultiAction(session, actorX, actorY, 10024, glList);
				SyncMobHp(session, targetMob);
				if (Player.OnPlayerDirty != null && p.CharID > 0) Player.OnPlayerDirty(p.CharID, p);
				Log(string.Format("Battle glaze item {0} elem={1} char={2} mob={3} mult={4:F2} dmg={5} mobHP={6}/{7}",
					turn.ItemId, glazeElem, p.CharID, targetMob.ID, elemMult, dmg, targetMob.CurHP, targetMob.MaxHP));
				CheckAndFlagAllMobsDefeated(session);
				return;
			}

			// 5. Scalding HP/SP drain items: 33029 燙手年糕, 33044 燙手蕃薯, 33030 燙手山芋, 25200 滾燙山芋
			if (turn.ItemId == 33029 || turn.ItemId == 33044 || turn.ItemId == 33030 || turn.ItemId == 25200)
			{
				MobFighter targetMob = FindLivingMobAtOrFirst(session, turn.DstX, turn.DstY);
				if (foundSlot == 0 || targetMob == null)
				{
					BroadcastSingleAction(session, actorX, actorY, actorX, actorY, 10024, 0, 4, EffectCodeHp, 0, 0);
					return;
				}
				InvItem remScald = p.Inv.RemoveItem(foundSlot, 1, true);
				if (remScald == null || remScald.Ammt == 0)
				{
					BroadcastSingleAction(session, actorX, actorY, actorX, actorY, 10024, 0, 4, EffectCodeHp, 0, 0);
					return;
				}
				BattleStatusState ms = GetMobStatus(session, targetMob);
				BattleTargetResult scRes = new BattleTargetResult();
				scRes.DstX = targetMob.GridX;
				scRes.DstY = targetMob.GridY;
				scRes.Hit = 1;
				if (turn.ItemId == 33029 || turn.ItemId == 33044)
				{
					int rawDmg = (turn.ItemId == 33029)
						? Math.Max(1, targetMob.CurHP / 2)
						: Math.Max(1, (int)Math.Round(targetMob.CurHP * 0.70));
					int dmg = Math.Min(targetMob.CurHP, rawDmg);
					targetMob.CurHP = Math.Max(0, targetMob.CurHP - dmg);
					if (dmg > 0) RemoveStatusAndSyncVisual(session, ms, targetMob.GridX, targetMob.GridY, BattleStatusType.Sleep);
					if (targetMob.CurHP <= 0) ClearStatusesAndSyncVisual(session, ms, targetMob.GridX, targetMob.GridY, false, false);
					scRes.AtkType = 0;
					scRes.Effects.Add(new BattleEffect(EffectCodeHp, (uint)dmg, 1));
					List<BattleTargetResult> scList = new List<BattleTargetResult>(1);
					scList.Add(scRes);
					BroadcastMultiAction(session, actorX, actorY, 10024, scList);
					SyncMobHp(session, targetMob);
					CheckAndFlagAllMobsDefeated(session);
				}
				else
				{
					// 33030 燙手山芋 / 25200 滾燙山芋: drain enemy SP
					int spDrain = Math.Max(0, targetMob.CurSP);
					targetMob.CurSP = 0;
					scRes.AtkType = 4;
					scRes.Effects.Add(new BattleEffect(EffectCodeSp, (uint)spDrain, 1));
					List<BattleTargetResult> scList = new List<BattleTargetResult>(1);
					scList.Add(scRes);
					BroadcastMultiAction(session, actorX, actorY, 10024, scList);
					BroadcastBattleStat(session, targetMob.GridX, targetMob.GridY, EffectCodeSp, 0);
				}
				if (Player.OnPlayerDirty != null && p.CharID > 0) Player.OnPlayerDirty(p.CharID, p);
				Log(string.Format("Battle scalding item {0} char={1} mob={2} mobHP={3}/{4} mobSP={5}",
					turn.ItemId, p.CharID, targetMob.ID, targetMob.CurHP, targetMob.MaxHP, targetMob.CurSP));
				return;
			}

			// 6. Other combat items: 33015/33051 Shuriken, 33026 Bio Battery, 33006 Poison Potion, 33017 ATK Potion, 33022 Shield Potion, 33034 Banana Peel
			if (turn.ItemId == 33015 || turn.ItemId == 33051)
			{
				MobFighter targetMob = FindLivingMobAtOrFirst(session, turn.DstX, turn.DstY);
				if (foundSlot == 0 || targetMob == null)
				{
					BroadcastSingleAction(session, actorX, actorY, actorX, actorY, 10024, 0, 4, EffectCodeHp, 0, 0);
					return;
				}
				InvItem remShur = p.Inv.RemoveItem(foundSlot, 1, true);
				if (remShur == null || remShur.Ammt == 0)
				{
					BroadcastSingleAction(session, actorX, actorY, actorX, actorY, 10024, 0, 4, EffectCodeHp, 0, 0);
					return;
				}
				BattleStatusState ms = GetMobStatus(session, targetMob);
				int shurDmg = (turn.ItemId == 33051) ? 700 : 350;
				int dmg = Math.Min(targetMob.CurHP, shurDmg);
				targetMob.CurHP = Math.Max(0, targetMob.CurHP - dmg);
				if (dmg > 0) RemoveStatusAndSyncVisual(session, ms, targetMob.GridX, targetMob.GridY, BattleStatusType.Sleep);
				if (targetMob.CurHP <= 0) ClearStatusesAndSyncVisual(session, ms, targetMob.GridX, targetMob.GridY, false, false);
				BattleTargetResult shRes = new BattleTargetResult();
				shRes.DstX = targetMob.GridX;
				shRes.DstY = targetMob.GridY;
				shRes.Hit = 1;
				shRes.AtkType = 0;
				shRes.Effects.Add(new BattleEffect(EffectCodeHp, (uint)dmg, 1));
				List<BattleTargetResult> shList = new List<BattleTargetResult>(1);
				shList.Add(shRes);
				BroadcastMultiAction(session, actorX, actorY, 10024, shList);
				SyncMobHp(session, targetMob);
				if (Player.OnPlayerDirty != null && p.CharID > 0) Player.OnPlayerDirty(p.CharID, p);
				CheckAndFlagAllMobsDefeated(session);
				return;
			}
			if (turn.ItemId == 33026)
			{
				// 生化電池: high SP restore to ally
				if (foundSlot == 0 || p.Inv == null)
				{
					BroadcastSingleAction(session, actorX, actorY, actorX, actorY, 10024, 0, 4, EffectCodeHp, 0, 0);
					return;
				}
				List<AllyTarget> batTargets = ResolveAllyTargets(session, part, (turn.ActorIndex == -1), turn.DstX, turn.DstY, 1, true, true);
				if (batTargets.Count == 0 || batTargets[0].Participant == null)
				{
					BroadcastSingleAction(session, actorX, actorY, actorX, actorY, 10024, 0, 4, EffectCodeHp, 0, 0);
					return;
				}
				BattleParticipant tgtPart = batTargets[0].Participant;
				bool tgtIsPet = batTargets[0].IsPet;
				bool needsSp = (tgtIsPet && tgtPart.Pet != null)
					? (tgtPart.Pet.CurSP < tgtPart.Pet.FullSP)
					: (tgtPart.Player != null && tgtPart.Player.CurSP < tgtPart.Player.FullSP);
				if (!needsSp)
				{
					BroadcastSingleAction(session, actorX, actorY, actorX, actorY, 10024, 0, 4, EffectCodeHp, 0, 0);
					return;
				}
				InvItem srcBat = p.Inv[foundSlot];
				int spGain = (srcBat != null && srcBat.RestoreSP > 0) ? srcBat.RestoreSP : 500;
				InvItem remBat = p.Inv.RemoveItem(foundSlot, 1, true);
				if (remBat == null || remBat.Ammt == 0)
				{
					BroadcastSingleAction(session, actorX, actorY, actorX, actorY, 10024, 0, 4, EffectCodeHp, 0, 0);
					return;
				}
				if (tgtIsPet && tgtPart.Pet != null)
				{
					tgtPart.Pet.CurSP = Math.Min(tgtPart.Pet.FullSP, tgtPart.Pet.CurSP + spGain);
				}
				else if (tgtPart.Player != null)
				{
					tgtPart.Player.CurSP = Math.Min(tgtPart.Player.FullSP, tgtPart.Player.CurSP + spGain);
				}
				BattleTargetResult bRes = new BattleTargetResult();
				bRes.DstX = tgtIsPet ? tgtPart.PetGridX : tgtPart.GridX;
				bRes.DstY = tgtIsPet ? tgtPart.PetGridY : tgtPart.GridY;
				bRes.Hit = 1;
				bRes.AtkType = 4;
				bRes.Effects.Add(new BattleEffect(EffectCodeSp, (uint)spGain, 0));
				List<BattleTargetResult> bList = new List<BattleTargetResult>(1);
				bList.Add(bRes);
				BroadcastMultiAction(session, actorX, actorY, 10024, bList);
				SyncAllyBattleStats(session, tgtPart, tgtIsPet);
				if (Player.OnPlayerDirty != null && p.CharID > 0) Player.OnPlayerDirty(p.CharID, p);
				return;
			}
			if (turn.ItemId == 33006)
			{
				// 中毒藥水: apply Poison 3 turns to enemy
				MobFighter targetMob = FindLivingMobAtOrFirst(session, turn.DstX, turn.DstY);
				if (foundSlot == 0 || targetMob == null)
				{
					BroadcastSingleAction(session, actorX, actorY, actorX, actorY, 10024, 0, 4, EffectCodeHp, 0, 0);
					return;
				}
				InvItem remPois = p.Inv.RemoveItem(foundSlot, 1, true);
				if (remPois == null || remPois.Ammt == 0)
				{
					BroadcastSingleAction(session, actorX, actorY, actorX, actorY, 10024, 0, 4, EffectCodeHp, 0, 0);
					return;
				}
				BattleStatusState ms = GetMobStatus(session, targetMob);
				ApplyStatusAndBroadcastVisual(session, ms, targetMob.GridX, targetMob.GridY, BattleStatusType.Poison, 3, 0);
				BattleTargetResult pRes = new BattleTargetResult();
				pRes.DstX = targetMob.GridX;
				pRes.DstY = targetMob.GridY;
				pRes.Hit = 1;
				pRes.AtkType = 4;
				pRes.Effects.Add(new BattleEffect(EffectCodePoison, 3u, 0));
				List<BattleTargetResult> pList = new List<BattleTargetResult>(1);
				pList.Add(pRes);
				BroadcastMultiAction(session, actorX, actorY, 10024, pList);
				if (Player.OnPlayerDirty != null && p.CharID > 0) Player.OnPlayerDirty(p.CharID, p);
				return;
			}
			if (turn.ItemId == 33017 || turn.ItemId == 33022)
			{
				// 33017 增力藥水 (ATK Buff 3 turns), 33022 護盾藥水 (Shield Buff 3 turns)
				if (foundSlot == 0 || p.Inv == null)
				{
					BroadcastSingleAction(session, actorX, actorY, actorX, actorY, 10024, 0, 4, EffectCodeHp, 0, 0);
					return;
				}
				List<AllyTarget> buffTargets = ResolveAllyTargets(session, part, (turn.ActorIndex == -1), turn.DstX, turn.DstY, 1, false, false);
				if (buffTargets.Count == 0 || buffTargets[0].Participant == null)
				{
					BroadcastSingleAction(session, actorX, actorY, actorX, actorY, 10024, 0, 4, EffectCodeHp, 0, 0);
					return;
				}
				InvItem remBuff = p.Inv.RemoveItem(foundSlot, 1, true);
				if (remBuff == null || remBuff.Ammt == 0)
				{
					BroadcastSingleAction(session, actorX, actorY, actorX, actorY, 10024, 0, 4, EffectCodeHp, 0, 0);
					return;
				}
				BattleParticipant tgtPart = buffTargets[0].Participant;
				bool tgtIsPet = buffTargets[0].IsPet;
				if (turn.ItemId == 33017)
				{
					if (tgtIsPet) tgtPart.PetAtkBuffTurns = Math.Max(tgtPart.PetAtkBuffTurns, 3);
					else
					{
						tgtPart.AtkBuffTurns = Math.Max(tgtPart.AtkBuffTurns, 3);
						if (tgtPart.Index == 0) session.PlayerAtkBuffTurns = Math.Max(session.PlayerAtkBuffTurns, 3);
					}
				}
				else
				{
					if (tgtIsPet) tgtPart.PetShieldTurns = Math.Max(tgtPart.PetShieldTurns, 3);
					else
					{
						tgtPart.ShieldTurns = Math.Max(tgtPart.ShieldTurns, 3);
						if (tgtPart.Index == 0) session.PlayerShieldTurns = Math.Max(session.PlayerShieldTurns, 3);
					}
				}
				BattleTargetResult bfRes = new BattleTargetResult();
				bfRes.DstX = tgtIsPet ? tgtPart.PetGridX : tgtPart.GridX;
				bfRes.DstY = tgtIsPet ? tgtPart.PetGridY : tgtPart.GridY;
				bfRes.Hit = 1;
				bfRes.AtkType = 4;
				bfRes.Effects.Add(new BattleEffect(EffectCodeHp, 0u, 0));
				List<BattleTargetResult> bfList = new List<BattleTargetResult>(1);
				bfList.Add(bfRes);
				BroadcastMultiAction(session, actorX, actorY, 10024, bfList);
				if (Player.OnPlayerDirty != null && p.CharID > 0) Player.OnPlayerDirty(p.CharID, p);
				return;
			}
			if (turn.ItemId == 33034)
			{
				// 33034 芭蕉皮: banana peel confuse (2 turns) + SPD debuff (2 turns) + 150 dmg
				MobFighter targetMob = FindLivingMobAtOrFirst(session, turn.DstX, turn.DstY);
				if (foundSlot == 0 || targetMob == null)
				{
					BroadcastSingleAction(session, actorX, actorY, actorX, actorY, 10024, 0, 4, EffectCodeHp, 0, 0);
					return;
				}
				InvItem remPeel = p.Inv.RemoveItem(foundSlot, 1, true);
				if (remPeel == null || remPeel.Ammt == 0)
				{
					BroadcastSingleAction(session, actorX, actorY, actorX, actorY, 10024, 0, 4, EffectCodeHp, 0, 0);
					return;
				}
				BattleStatusState ms = GetMobStatus(session, targetMob);
				int dmg = Math.Min(targetMob.CurHP, 150);
				targetMob.CurHP = Math.Max(0, targetMob.CurHP - dmg);
				if (dmg > 0) RemoveStatusAndSyncVisual(session, ms, targetMob.GridX, targetMob.GridY, BattleStatusType.Sleep);
				BattleTargetResult peelRes = new BattleTargetResult();
				peelRes.DstX = targetMob.GridX;
				peelRes.DstY = targetMob.GridY;
				peelRes.Hit = 1;
				peelRes.AtkType = 0;
				peelRes.Effects.Add(new BattleEffect(EffectCodeHp, (uint)dmg, 1));
				if (targetMob.CurHP <= 0)
				{
					ClearStatusesAndSyncVisual(session, ms, targetMob.GridX, targetMob.GridY, false, false);
				}
				else
				{
					ApplyStatusAndBroadcastVisual(session, ms, targetMob.GridX, targetMob.GridY, BattleStatusType.Confuse, 2, 0);
					ms.ApplyDebuff(BattleDebuffKind.Spd, 2);
					peelRes.Effects.Add(new BattleEffect(EffectCodeConfuse, 2u, 0));
				}
				List<BattleTargetResult> peelList = new List<BattleTargetResult>(1);
				peelList.Add(peelRes);
				BroadcastMultiAction(session, actorX, actorY, 10024, peelList);
				SyncMobHp(session, targetMob);
				if (Player.OnPlayerDirty != null && p.CharID > 0) Player.OnPlayerDirty(p.CharID, p);
				CheckAndFlagAllMobsDefeated(session);
				return;
			}

			// 7. Special mall throwables [A-06]: 33052 制式手榴彈, 33053 韓國辣年糕, 33054 好孩子棒棒糖, 33055 強力保齡球
			if (turn.ItemId == 33052 || turn.ItemId == 33055 || turn.ItemId == 33053 || turn.ItemId == 33054)
			{
				if (turn.ItemId == 33053 || turn.ItemId == 33054)
				{
					if (IsAnyAllyTile(session, turn.DstX, turn.DstY))
					{
						BroadcastSingleAction(session, actorX, actorY, actorX, actorY, 10024, 0, 4, EffectCodeHp, 0, 0);
						SendBattleChatNotice(p, "[戰鬥] 此道具不可對友方使用！");
						return;
					}
				}

				if (turn.ItemId == 33055)
				{
					// 強力保齡球: AoE 3000 dmg to ALL living mobs in session.Mobs
					List<MobFighter> livingMobs = new List<MobFighter>();
					if (session.Mobs != null)
					{
						for (int mi = 0; mi < session.Mobs.Count; mi++)
						{
							if (session.Mobs[mi] != null && session.Mobs[mi].CurHP > 0)
							{
								livingMobs.Add(session.Mobs[mi]);
							}
						}
					}
					if (foundSlot == 0 || livingMobs.Count == 0)
					{
						BroadcastSingleAction(session, actorX, actorY, actorX, actorY, 10024, 0, 4, EffectCodeHp, 0, 0);
						return;
					}
					InvItem remBowl = p.Inv.RemoveItem(foundSlot, 1, true);
					if (remBowl == null || remBowl.Ammt == 0)
					{
						BroadcastSingleAction(session, actorX, actorY, actorX, actorY, 10024, 0, 4, EffectCodeHp, 0, 0);
						return;
					}
					List<BattleTargetResult> aoeTargets = new List<BattleTargetResult>(livingMobs.Count);
					for (int mi = 0; mi < livingMobs.Count; mi++)
					{
						MobFighter m = livingMobs[mi];
						BattleStatusState mStat = GetMobStatus(session, m);
						int dmg = Math.Min(m.CurHP, 3000);
						m.CurHP = Math.Max(0, m.CurHP - dmg);
						if (dmg > 0) RemoveStatusAndSyncVisual(session, mStat, m.GridX, m.GridY, BattleStatusType.Sleep);
						if (m.CurHP <= 0) ClearStatusesAndSyncVisual(session, mStat, m.GridX, m.GridY, false, false);
						BattleTargetResult tr = new BattleTargetResult();
						tr.DstX = m.GridX;
						tr.DstY = m.GridY;
						tr.Hit = 1;
						tr.AtkType = 0;
						tr.Effects.Add(new BattleEffect(EffectCodeHp, (uint)dmg, 1));
						aoeTargets.Add(tr);
					}
					BroadcastMultiAction(session, actorX, actorY, 10024, aoeTargets);
					for (int mi = 0; mi < livingMobs.Count; mi++)
					{
						SyncMobHp(session, livingMobs[mi]);
					}
					if (Player.OnPlayerDirty != null && p.CharID > 0) Player.OnPlayerDirty(p.CharID, p);
					Log(string.Format("Battle item 33055 AoE char={0} hitCount={1}", p.CharID, livingMobs.Count));
					CheckAndFlagAllMobsDefeated(session);
					return;
				}

				MobFighter targetMob = FindLivingMobAtOrFirst(session, turn.DstX, turn.DstY);
				if (foundSlot == 0 || targetMob == null)
				{
					BroadcastSingleAction(session, actorX, actorY, actorX, actorY, 10024, 0, 4, EffectCodeHp, 0, 0);
					return;
				}
				InvItem remOff = p.Inv.RemoveItem(foundSlot, 1, true);
				if (remOff == null || remOff.Ammt == 0)
				{
					BroadcastSingleAction(session, actorX, actorY, actorX, actorY, 10024, 0, 4, EffectCodeHp, 0, 0);
					return;
				}

				BattleStatusState ms = GetMobStatus(session, targetMob);
				BattleTargetResult offRes = new BattleTargetResult();
				offRes.DstX = targetMob.GridX;
				offRes.DstY = targetMob.GridY;
				offRes.Hit = 1;

				if (turn.ItemId == 33054)
				{
					// 好孩子棒棒糖: 5 turns DamageToOne debuff (all attacks deal 1 damage)
					ms.ApplyDamageToOne(5);
					offRes.AtkType = 4;
					offRes.Effects.Add(new BattleEffect(EffectCodeHp, 0u, 0));
					List<BattleTargetResult> lolliTargets = new List<BattleTargetResult>(1);
					lolliTargets.Add(offRes);
					BroadcastMultiAction(session, actorX, actorY, 10024, lolliTargets);
					if (Player.OnPlayerDirty != null && p.CharID > 0) Player.OnPlayerDirty(p.CharID, p);
					Log(string.Format("Battle item 33054 damageToOne char={0} mob={1}({2},{3}) turns=5",
						p.CharID, targetMob.ID, targetMob.GridX, targetMob.GridY));
					return;
				}

				int fixedCap = (turn.ItemId == 33052)
					? 9999
					: Math.Max(1, targetMob.CurHP / 2); // 33053 韓國辣年糕: half current HP
				int dmgSingle = Math.Min(targetMob.CurHP, fixedCap);
				targetMob.CurHP = Math.Max(0, targetMob.CurHP - dmgSingle);
				if (dmgSingle > 0)
				{
					RemoveStatusAndSyncVisual(session, ms, targetMob.GridX, targetMob.GridY, BattleStatusType.Sleep);
				}
				offRes.AtkType = 0;
				offRes.Effects.Add(new BattleEffect(EffectCodeHp, (uint)dmgSingle, 1));
				if (targetMob.CurHP <= 0)
				{
					ClearStatusesAndSyncVisual(session, ms, targetMob.GridX, targetMob.GridY, false, false);
				}
				List<BattleTargetResult> offTargets = new List<BattleTargetResult>(1);
				offTargets.Add(offRes);
				BroadcastMultiAction(session, actorX, actorY, 10024, offTargets);
				SyncMobHp(session, targetMob);
				if (Player.OnPlayerDirty != null && p.CharID > 0) Player.OnPlayerDirty(p.CharID, p);
				Log(string.Format("Battle item {0} char={1} hit mob={2}({3},{4}) dmg={5} mobHP={6}/{7}",
					turn.ItemId, p.CharID, targetMob.ID, targetMob.GridX, targetMob.GridY, dmgSingle, targetMob.CurHP, targetMob.MaxHP));
				CheckAndFlagAllMobsDefeated(session);
				return;
			}

			ItemPriceInfo itemDatInfo = ItemDatLoader.Get(turn.ItemId);
			string itemDatName = (itemDatInfo != null && itemDatInfo.Name != null) ? itemDatInfo.Name : string.Empty;

			// 8. Special battle support items: 10073/33035 黑咖啡, 10074/33036 活力飲料
			bool isBlackCoffee = (turn.ItemId == 10073 || turn.ItemId == 33035 ||
				itemDatName.IndexOf("黑咖啡", StringComparison.Ordinal) >= 0);
			bool isEnergyDrink = (turn.ItemId == 10074 || turn.ItemId == 33036 ||
				itemDatName.IndexOf("活力飲料", StringComparison.Ordinal) >= 0);
			if (isBlackCoffee || isEnergyDrink)
			{
				if (foundSlot == 0 || p.Inv == null)
				{
					BroadcastSingleAction(session, actorX, actorY, actorX, actorY, 10024, 0, 4, EffectCodeHp, 0, 0);
					return;
				}
				InvItem srcItem = p.Inv[foundSlot];
				int itemHp = (srcItem != null && srcItem.RestoreHP > 0) ? srcItem.RestoreHP : (isEnergyDrink ? 300 : 0);
				int itemSp = (srcItem != null && srcItem.RestoreSP > 0) ? srcItem.RestoreSP : 200;
				InvItem remDrink = p.Inv.RemoveItem(foundSlot, 1, true);
				if (remDrink == null || remDrink.Ammt == 0)
				{
					BroadcastSingleAction(session, actorX, actorY, actorX, actorY, 10024, 0, 4, EffectCodeHp, 0, 0);
					return;
				}
				List<AllyTarget> drinkTargets = ResolveAllyTargets(session, part, (turn.ActorIndex == -1), turn.DstX, turn.DstY, 1, false, false);
				BattleParticipant tgtPart = (drinkTargets.Count > 0 && drinkTargets[0].Participant != null) ? drinkTargets[0].Participant : part;
				bool tgtIsPet = (drinkTargets.Count > 0) ? drinkTargets[0].IsPet : false;
				byte dTgtX = tgtIsPet ? tgtPart.PetGridX : tgtPart.GridX;
				byte dTgtY = tgtIsPet ? tgtPart.PetGridY : tgtPart.GridY;
				List<BattleEffect> drinkEffects = new List<BattleEffect>();
				if (tgtIsPet && tgtPart.Pet != null)
				{
					if (itemHp > 0)
					{
						tgtPart.Pet.CurHP = Math.Min(tgtPart.Pet.FullHP, tgtPart.Pet.CurHP + itemHp);
						drinkEffects.Add(new BattleEffect(EffectCodeHp, (uint)itemHp, 0));
					}
					if (itemSp > 0)
					{
						tgtPart.Pet.CurSP = Math.Min(tgtPart.Pet.FullSP, tgtPart.Pet.CurSP + itemSp);
						drinkEffects.Add(new BattleEffect(EffectCodeSp, (uint)itemSp, 0));
					}
					if (isBlackCoffee)
					{
						RemoveStatusAndSyncVisual(session, tgtPart.PetStatus, tgtPart.PetGridX, tgtPart.PetGridY, BattleStatusType.Sleep);
					}
				}
				else if (tgtPart.Player != null)
				{
					if (itemHp > 0)
					{
						tgtPart.Player.CurHP = Math.Min(tgtPart.Player.FullHP, tgtPart.Player.CurHP + itemHp);
						drinkEffects.Add(new BattleEffect(EffectCodeHp, (uint)itemHp, 0));
					}
					if (itemSp > 0)
					{
						tgtPart.Player.CurSP = Math.Min(tgtPart.Player.FullSP, tgtPart.Player.CurSP + itemSp);
						drinkEffects.Add(new BattleEffect(EffectCodeSp, (uint)itemSp, 0));
					}
					if (isBlackCoffee)
					{
						RemoveStatusAndSyncVisual(session, tgtPart.PlayerStatus, tgtPart.GridX, tgtPart.GridY, BattleStatusType.Sleep);
					}
				}
				if (drinkEffects.Count == 0)
				{
					drinkEffects.Add(new BattleEffect(EffectCodeSp, 0, 0));
				}
				BattleTargetResult dRes = new BattleTargetResult();
				dRes.DstX = dTgtX;
				dRes.DstY = dTgtY;
				dRes.Hit = 1;
				dRes.AtkType = 4;
				dRes.Effects = drinkEffects;
				List<BattleTargetResult> dList = new List<BattleTargetResult>(1);
				dList.Add(dRes);
				BroadcastMultiAction(session, actorX, actorY, 10024, dList);
				SyncAllyBattleStats(session, tgtPart, tgtIsPet);
				if (Player.OnPlayerDirty != null && p.CharID > 0) Player.OnPlayerDirty(p.CharID, p);
				Log(string.Format("Battle support item {0} char={1} targetPet={2} hp+={3} sp+={4} cureSleep={5}",
					turn.ItemId, p.CharID, tgtIsPet, itemHp, itemSp, isBlackCoffee));
				return;
			}

			// 9. Generic consumable throwables matched by ItemDatLoader name & consumable category
			int throwFixedDmg;
			BattleDebuffKind throwDebuff;
			int throwDebuffTurns;
			if (TryResolveGenericBattleThrowable(itemDatInfo, itemDatName, out throwFixedDmg, out throwDebuff, out throwDebuffTurns))
			{
				MobFighter targetMob = FindLivingMobAtOrFirst(session, turn.DstX, turn.DstY);
				if (foundSlot == 0 || targetMob == null)
				{
					BroadcastSingleAction(session, actorX, actorY, actorX, actorY, 10024, 0, 4, EffectCodeHp, 0, 0);
					return;
				}
				InvItem remThrow = p.Inv.RemoveItem(foundSlot, 1, true);
				if (remThrow == null || remThrow.Ammt == 0)
				{
					BroadcastSingleAction(session, actorX, actorY, actorX, actorY, 10024, 0, 4, EffectCodeHp, 0, 0);
					return;
				}
				BattleStatusState ms = GetMobStatus(session, targetMob);
				int dmg = Math.Min(targetMob.CurHP, Math.Max(1, throwFixedDmg));
				targetMob.CurHP = Math.Max(0, targetMob.CurHP - dmg);
				if (dmg > 0)
				{
					RemoveStatusAndSyncVisual(session, ms, targetMob.GridX, targetMob.GridY, BattleStatusType.Sleep);
				}
				bool isBananaPeel = (itemDatName.IndexOf("香蕉皮", StringComparison.Ordinal) >= 0 ||
					itemDatName.IndexOf("芭蕉皮", StringComparison.Ordinal) >= 0);
				BattleTargetResult thrRes = new BattleTargetResult();
				thrRes.DstX = targetMob.GridX;
				thrRes.DstY = targetMob.GridY;
				thrRes.Hit = 1;
				thrRes.AtkType = 0;
				thrRes.Effects.Add(new BattleEffect(EffectCodeHp, (uint)dmg, 1));
				if (targetMob.CurHP <= 0)
				{
					ClearStatusesAndSyncVisual(session, ms, targetMob.GridX, targetMob.GridY, false, false);
				}
				else
				{
					if (throwDebuff != BattleDebuffKind.None && throwDebuffTurns > 0)
					{
						ms.ApplyDebuff(throwDebuff, throwDebuffTurns);
					}
					if (isBananaPeel)
					{
						ApplyStatusAndBroadcastVisual(session, ms, targetMob.GridX, targetMob.GridY, BattleStatusType.Confuse, 2, 0);
						thrRes.Effects.Add(new BattleEffect(EffectCodeConfuse, 2u, 0));
					}
				}
				List<BattleTargetResult> thrTargets = new List<BattleTargetResult>(1);
				thrTargets.Add(thrRes);
				BroadcastMultiAction(session, actorX, actorY, 10024, thrTargets);
				SyncMobHp(session, targetMob);
				if (Player.OnPlayerDirty != null && p.CharID > 0) Player.OnPlayerDirty(p.CharID, p);
				Log(string.Format("Battle throwable item {0}({1}) char={2} hit mob={3}({4},{5}) dmg={6} debuff={7} mobHP={8}/{9}",
					turn.ItemId, itemDatName, p.CharID, targetMob.ID, targetMob.GridX, targetMob.GridY, dmg, throwDebuff, targetMob.CurHP, targetMob.MaxHP));
				CheckAndFlagAllMobsDefeated(session);
				return;
			}

			// 10. Standard HP/SP restore items: unified ResolveAllyTargets (supports party teammates & pets) + pre-consume fullness check
			if (foundSlot == 0 || p.Inv == null)
			{
				BroadcastSingleAction(session, actorX, actorY, actorX, actorY, 10024, 0, 4, EffectCodeHp, 0, 0);
				return;
			}
			InvItem srcStd = p.Inv[foundSlot];
			hpPer = (srcStd != null) ? srcStd.RestoreHP : 0;
			spPer = (srcStd != null) ? srcStd.RestoreSP : 0;
			bool stdFullHp = (srcStd != null && srcStd.FullRestoreHP);
			bool stdFullSp = (srcStd != null && srcStd.FullRestoreSP);
			if (hpPer <= 0 && spPer <= 0 && !stdFullHp && !stdFullSp)
			{
				BroadcastSingleAction(session, actorX, actorY, actorX, actorY, 10024, 0, 4, EffectCodeHp, 0, 0);
				return;
			}

			List<AllyTarget> stdTargets = ResolveAllyTargets(session, part, (turn.ActorIndex == -1), turn.DstX, turn.DstY, 1, false, (hpPer == 0 && !stdFullHp && (spPer > 0 || stdFullSp)));
			if (stdTargets.Count == 0 || stdTargets[0].Participant == null)
			{
				BroadcastSingleAction(session, actorX, actorY, actorX, actorY, 10024, 0, 4, EffectCodeHp, 0, 0);
				return;
			}
			BattleParticipant stdPart = stdTargets[0].Participant;
			bool targetIsPet = stdTargets[0].IsPet;
			bool stdNeedsHp = false;
			bool stdNeedsSp = false;
			if (targetIsPet && stdPart.Pet != null)
			{
				stdNeedsHp = ((hpPer > 0 || stdFullHp) && stdPart.Pet.CurHP > 0 && stdPart.Pet.CurHP < stdPart.Pet.FullHP);
				stdNeedsSp = ((spPer > 0 || stdFullSp) && stdPart.Pet.CurHP > 0 && stdPart.Pet.CurSP < stdPart.Pet.FullSP);
			}
			else if (!targetIsPet && stdPart.Player != null)
			{
				stdNeedsHp = ((hpPer > 0 || stdFullHp) && stdPart.Player.CurHP > 0 && stdPart.Player.CurHP < stdPart.Player.FullHP);
				stdNeedsSp = ((spPer > 0 || stdFullSp) && stdPart.Player.CurHP > 0 && stdPart.Player.CurSP < stdPart.Player.FullSP);
			}

			if (!stdNeedsHp && !stdNeedsSp)
			{
				// Target is already full HP/SP (or invalid): do NOT consume item
				BroadcastSingleAction(session, actorX, actorY, actorX, actorY, 10024, 0, 4, EffectCodeHp, 0, 0);
				return;
			}

			InvItem removed = p.Inv.RemoveItem(foundSlot, 1, true);
			if (removed == null || removed.Ammt == 0)
			{
				BroadcastSingleAction(session, actorX, actorY, actorX, actorY, 10024, 0, 4, EffectCodeHp, 0, 0);
				return;
			}

			byte tgtX = targetIsPet ? stdPart.PetGridX : stdPart.GridX;
			byte tgtY = targetIsPet ? stdPart.PetGridY : stdPart.GridY;
			List<BattleEffect> effects = new List<BattleEffect>();
			int actualHpGain = 0;
			int actualSpGain = 0;
			if (targetIsPet && stdPart.Pet != null)
			{
				if (stdFullHp)
				{
					actualHpGain = Math.Max(0, stdPart.Pet.FullHP - stdPart.Pet.CurHP);
					stdPart.Pet.CurHP = stdPart.Pet.FullHP;
				}
				else if (hpPer > 0)
				{
					actualHpGain = hpPer;
					stdPart.Pet.CurHP = Math.Min(stdPart.Pet.FullHP, stdPart.Pet.CurHP + hpPer);
				}
				if (actualHpGain > 0)
				{
					effects.Add(new BattleEffect(EffectCodeHp, (uint)actualHpGain, 0));
				}
				if (stdFullSp)
				{
					actualSpGain = Math.Max(0, stdPart.Pet.FullSP - stdPart.Pet.CurSP);
					stdPart.Pet.CurSP = stdPart.Pet.FullSP;
				}
				else if (spPer > 0)
				{
					actualSpGain = spPer;
					stdPart.Pet.CurSP = Math.Min(stdPart.Pet.FullSP, stdPart.Pet.CurSP + spPer);
				}
				if (actualSpGain > 0)
				{
					effects.Add(new BattleEffect(EffectCodeSp, (uint)actualSpGain, 0));
				}
			}
			else if (stdPart.Player != null)
			{
				if (stdFullHp)
				{
					actualHpGain = Math.Max(0, stdPart.Player.FullHP - stdPart.Player.CurHP);
					stdPart.Player.CurHP = stdPart.Player.FullHP;
				}
				else if (hpPer > 0)
				{
					actualHpGain = hpPer;
					stdPart.Player.CurHP = Math.Min(stdPart.Player.FullHP, stdPart.Player.CurHP + hpPer);
				}
				if (actualHpGain > 0)
				{
					effects.Add(new BattleEffect(EffectCodeHp, (uint)actualHpGain, 0));
				}
				if (stdFullSp)
				{
					actualSpGain = Math.Max(0, stdPart.Player.FullSP - stdPart.Player.CurSP);
					stdPart.Player.CurSP = stdPart.Player.FullSP;
				}
				else if (spPer > 0)
				{
					actualSpGain = spPer;
					stdPart.Player.CurSP = Math.Min(stdPart.Player.FullSP, stdPart.Player.CurSP + spPer);
				}
				if (actualSpGain > 0)
				{
					effects.Add(new BattleEffect(EffectCodeSp, (uint)actualSpGain, 0));
				}
			}
			if (effects.Count == 0)
			{
				effects.Add(new BattleEffect(EffectCodeHp, 0, 0));
			}

			BattleTargetResult res = new BattleTargetResult();
			res.DstX = tgtX;
			res.DstY = tgtY;
			res.Hit = 1;
			res.AtkType = 4; // Non-melee direct heal/restore effect (verified aLogin.exe dispatch_0078d4c0.c)
			res.Effects = effects;

			List<BattleTargetResult> targets = new List<BattleTargetResult>(1);
			targets.Add(res);
			BroadcastMultiAction(session, actorX, actorY, 10024, targets);
			SyncAllyBattleStats(session, stdPart, targetIsPet);
			if (Player.OnPlayerDirty != null && p.CharID > 0) Player.OnPlayerDirty(p.CharID, p);
			Log(string.Format("Battle item char={0} targetChar={1} targetPet={2} item={3} slot={4} hp+={5} sp+={6}",
				p.CharID, stdPart.Player != null ? stdPart.Player.CharID : 0u, targetIsPet, turn.ItemId, foundSlot, actualHpGain, actualSpGain));
		}

		private static void ExecutePlayerSkillTurn(BattleSession session, Player p, PendingTurn turn)
		{
			ExecuteParticipantSkillTurn(session, EnsureParticipantForLegacy(session, p), turn);
		}

		private static void ExecuteConfusedTurn(BattleSession session, byte srcX, byte srcY, int atkStat, Affinity actorElem, int confuseTurns, string logPrefix, ushort basicSkill = 10001)
		{
			// Collect all living targets on the battlefield (players, pets, mobs), preferring non-self if available
			List<object> candidates = new List<object>();
			List<object> nonSelf = new List<object>();
			if (session.Participants != null)
			{
				for (int i = 0; i < session.Participants.Count; i++)
				{
					BattleParticipant pt = session.Participants[i];
					if (pt == null || pt.Fled || pt.Player == null || pt.Player.isDisconnected()) continue;
					if (pt.Player.CurHP > 0)
					{
						candidates.Add(pt);
						if (!(pt.GridX == srcX && pt.GridY == srcY)) nonSelf.Add(pt);
					}
					if (pt.Pet != null && pt.Pet.CurHP > 0)
					{
						candidates.Add(pt.Pet);
						if (!(pt.PetGridX == srcX && pt.PetGridY == srcY)) nonSelf.Add(pt.Pet);
					}
				}
			}
			if (session.Mobs != null)
			{
				for (int i = 0; i < session.Mobs.Count; i++)
				{
					MobFighter mf = session.Mobs[i];
					if (mf != null && mf.CurHP > 0)
					{
						candidates.Add(mf);
						if (!(mf.GridX == srcX && mf.GridY == srcY)) nonSelf.Add(mf);
					}
				}
			}
			List<object> pool = (nonSelf.Count > 0) ? nonSelf : candidates;
			if (pool.Count == 0) return;
			object picked = pool[NextRand(0, pool.Count)];
			byte dstX = srcX;
			byte dstY = srcY;
			int dmg = 0;
			BattleParticipant hitPlayerPart = null;
			BattleParticipant hitPetPart = null;
			BattleParticipant deadPetPart = null;
			bool deadPetWasAlive = false;

			bool srcDamageToOne = false;
			if (session.Mobs != null)
			{
				for (int i = 0; i < session.Mobs.Count; i++)
				{
					MobFighter sm = session.Mobs[i];
					if (sm != null && sm.GridX == srcX && sm.GridY == srcY && GetMobStatus(session, sm).HasDamageToOne())
					{
						srcDamageToOne = true;
						break;
					}
				}
			}
			if (!srcDamageToOne && session.Participants != null)
			{
				for (int i = 0; i < session.Participants.Count; i++)
				{
					BattleParticipant sp = session.Participants[i];
					if (sp == null) continue;
					if (sp.GridX == srcX && sp.GridY == srcY && sp.PlayerStatus.HasDamageToOne()) { srcDamageToOne = true; break; }
					if (sp.Pet != null && sp.PetGridX == srcX && sp.PetGridY == srcY && sp.PetStatus.HasDamageToOne()) { srcDamageToOne = true; break; }
				}
			}

			bool confMagic = (basicSkill == 10004);
			ushort confWeaponId = 0;
			if (session.Participants != null)
			{
				for (int i = 0; i < session.Participants.Count; i++)
				{
					BattleParticipant sp = session.Participants[i];
					if (sp == null) continue;
					if (sp.GridX == srcX && sp.GridY == srcY) { confWeaponId = GetPlayerWeaponItemId(sp.Player); break; }
					if (sp.Pet != null && sp.PetGridX == srcX && sp.PetGridY == srcY) { confWeaponId = GetPetWeaponItemId(sp.Pet); break; }
				}
			}
			int confRangedFixed = ResolveRangedFixedDamageForAttack(confWeaponId, basicSkill, null);
			bool confRanged = IsRangedBasicAttackSkill(basicSkill);

			MobFighter mobTarget = picked as MobFighter;
			if (mobTarget != null)
			{
				bool confCritMob;
				BattleStatusState ms = GetMobStatus(session, mobTarget);
				dmg = CalcOfficialDamageInternal(atkStat, mobTarget.FullDef, mobTarget.FullMdef, true, actorElem, mobTarget.Element, false, 0.0, 1.0, 1, basicSkill, HasMobShield(session, mobTarget), RebornJob.none, RebornJob.none, confMagic, 0.0, 1.0, 0.0, 0.0, false, ms.HasDefDebuff(), confRangedFixed, out confCritMob);
				if (srcDamageToOne) dmg = 1;
				mobTarget.CurHP = Math.Max(0, mobTarget.CurHP - dmg);
				if (dmg > 0) RemoveStatusAndSyncVisual(session, ms, mobTarget.GridX, mobTarget.GridY, BattleStatusType.Sleep);
				if (mobTarget.CurHP <= 0) ClearStatusesAndSyncVisual(session, ms, mobTarget.GridX, mobTarget.GridY, false, false);
				dstX = mobTarget.GridX;
				dstY = mobTarget.GridY;
			}
			else
			{
				BattleParticipant partTarget = picked as BattleParticipant;
				if (partTarget != null)
				{
					Player tp = partTarget.Player;
					double tpDmgRed = EquipmentPassiveHelper.GetPlayerDamageReduction(tp, confMagic, actorElem, confRanged);
					bool confCritP;
					dmg = CalcOfficialDamageInternal(atkStat, tp.FullDef, tp.FullMdef, true, actorElem, tp.Element, partTarget.Defending, 0.0, 1.0, 1, basicSkill, partTarget.ShieldTurns > 0, RebornJob.none, tp.Job, confMagic, 0.0, 1.0, 0.0, tpDmgRed, false, partTarget.PlayerStatus.HasDefDebuff(), confRangedFixed, out confCritP);
					if (srcDamageToOne) dmg = 1;
					tp.CurHP = Math.Max(0, tp.CurHP - dmg);
					if (dmg > 0) RemoveStatusAndSyncVisual(session, partTarget.PlayerStatus, partTarget.GridX, partTarget.GridY, BattleStatusType.Sleep);
					if (tp.CurHP <= 0) ClearStatusesAndSyncVisual(session, partTarget.PlayerStatus, partTarget.GridX, partTarget.GridY, false, false);
					hitPlayerPart = partTarget;
					dstX = partTarget.GridX;
					dstY = partTarget.GridY;
				}
				else
				{
					PetData petTarget = picked as PetData;
					if (petTarget != null)
					{
						BattleParticipant ownerPart = null;
						for (int i = 0; i < session.Participants.Count; i++)
						{
							BattleParticipant candOwner = session.Participants[i];
							if (candOwner != null && !candOwner.Fled && candOwner.Player != null && !candOwner.Player.isDisconnected() && candOwner.Pet == petTarget)
							{
								ownerPart = candOwner;
								break;
							}
						}
						bool petDef = (ownerPart != null && ownerPart.PetDefending);
						bool petWasAlive = petTarget.CurHP > 0;
						double petDmgRed = EquipmentPassiveHelper.GetPetDamageReduction(petTarget, confMagic, actorElem, confRanged);
						bool confCritPet;
						bool petShield = (ownerPart != null && ownerPart.PetShieldTurns > 0);
						bool petDefDebuffed = (ownerPart != null && ownerPart.PetStatus.HasDefDebuff());
						dmg = CalcOfficialDamageInternal(atkStat, petTarget.FullDef, petTarget.FullMdef, true, actorElem, petTarget.Element, petDef, 0.0, 1.0, 1, basicSkill, petShield, RebornJob.none, RebornJob.none, confMagic, 0.0, 1.0, 0.0, petDmgRed, false, petDefDebuffed, confRangedFixed, out confCritPet);
						if (srcDamageToOne) dmg = 1;
						petTarget.CurHP = Math.Max(0, petTarget.CurHP - dmg);
						if (ownerPart != null)
						{
							hitPetPart = ownerPart;
							if (dmg > 0) RemoveStatusAndSyncVisual(session, ownerPart.PetStatus, ownerPart.PetGridX, ownerPart.PetGridY, BattleStatusType.Sleep);
							if (petTarget.CurHP <= 0)
							{
								deadPetPart = ownerPart;
								deadPetWasAlive = petWasAlive;
							}
							dstX = ownerPart.PetGridX;
							dstY = ownerPart.PetGridY;
						}
					}
				}
			}

			BattleTargetResult tr = new BattleTargetResult();
			tr.DstX = dstX;
			tr.DstY = dstY;
			tr.Hit = 1;
			tr.AtkType = 0;
			tr.Effects.Add(new BattleEffect(EffectCodeHp, (uint)dmg, 1));
			List<BattleTargetResult> list = new List<BattleTargetResult>(1);
			list.Add(tr);
			BroadcastMultiAction(session, srcX, srcY, (basicSkill == 0) ? (ushort)10001 : basicSkill, list);
			if (mobTarget != null)
			{
				SyncMobHp(session, mobTarget);
			}
			else if (hitPlayerPart != null)
			{
				SyncBattleActorHp(session, hitPlayerPart, false);
			}
			else if (hitPetPart != null)
			{
				SyncBattleActorHp(session, hitPetPart, true);
			}
			if (deadPetPart != null)
			{
				HandlePetDeathInBattle(session, deadPetPart, deadPetWasAlive);
			}
			Log(string.Format("{0} confused attack ({1},{2})->({3},{4}) dmg={5}", logPrefix, srcX, srcY, dstX, dstY, dmg));
		}

		private static void ExecuteReviveSkill(BattleSession session, byte srcX, byte srcY, byte dstX, byte dstY, ushort animSkill, SkillInfo sk, int skillLv, string logPrefix, RebornJob casterJob = RebornJob.none)
		{
			int skTargets = (sk != null) ? sk.GetTargetCountForLevel(skillLv) : 1;
			int maxTargets = (skTargets > 1) ? skTargets : 1;
			List<BattleTargetResult> results = new List<BattleTargetResult>();
			List<BattleParticipant> revivedPlayers = new List<BattleParticipant>();
			List<BattleParticipant> revivedPets = new List<BattleParticipant>();

			// 1. Exact grid match first
			if (session.Participants != null)
			{
				for (int i = 0; i < session.Participants.Count && results.Count < maxTargets; i++)
				{
					BattleParticipant pt = session.Participants[i];
					if (pt == null || pt.Fled || pt.Player == null || pt.Player.isDisconnected()) continue;
					if (pt.Player.CurHP <= 0 && pt.GridX == dstX && pt.GridY == dstY && !pt.PlayerStatus.IsNoRevive())
					{
						int fullHp = Math.Max(1, pt.Player.FullHP);
						double ratio = Math.Min(1.0, (0.30 + skillLv * 0.05 + (sk != null ? sk.Power * 0.01 : 0.0)) * GetJobHealMultiplier(casterJob));
						int revHp = Math.Max(1, Math.Min(fullHp, (int)Math.Round(fullHp * ratio)));
						pt.Player.CurHP = revHp;
						pt.PlayerStatus.ClearAll();
						revivedPlayers.Add(pt);
						BattleTargetResult tr = new BattleTargetResult();
						tr.DstX = pt.GridX;
						tr.DstY = pt.GridY;
						tr.Hit = 1;
						tr.AtkType = 4;
						tr.Effects.Add(new BattleEffect(EffectCodeHp, (uint)revHp, 0));
						results.Add(tr);
					}
					else if (pt.Pet != null && pt.Pet.CurHP <= 0 && pt.PetGridX == dstX && pt.PetGridY == dstY && !pt.PetStatus.IsNoRevive())
					{
						int fullHp = Math.Max(1, pt.Pet.FullHP);
						double ratio = Math.Min(1.0, (0.30 + skillLv * 0.05 + (sk != null ? sk.Power * 0.01 : 0.0)) * GetJobHealMultiplier(casterJob));
						int revHp = Math.Max(1, Math.Min(fullHp, (int)Math.Round(fullHp * ratio)));
						if (!pt.Player.RevivePet(pt.Pet.Slot, revHp, 0, false, false))
						{
							pt.Pet.CurHP = revHp;
						}
						pt.PetStatus.ClearAll();
						pt.PetDeathProcessed = false;
						revivedPets.Add(pt);
						BattleTargetResult tr = new BattleTargetResult();
						tr.DstX = pt.PetGridX;
						tr.DstY = pt.PetGridY;
						tr.Hit = 1;
						tr.AtkType = 4;
						tr.Effects.Add(new BattleEffect(EffectCodeHp, (uint)pt.Pet.CurHP, 0));
						results.Add(tr);
					}
				}

				// 2. Fallback / AoE fill for remaining dead teammates or pets
				for (int i = 0; i < session.Participants.Count && results.Count < maxTargets; i++)
				{
					BattleParticipant pt = session.Participants[i];
					if (pt == null || pt.Fled || pt.Player == null || pt.Player.isDisconnected()) continue;
					if (pt.Player.CurHP <= 0 && !revivedPlayers.Contains(pt) && !pt.PlayerStatus.IsNoRevive())
					{
						int fullHp = Math.Max(1, pt.Player.FullHP);
						double ratio = Math.Min(1.0, (0.30 + skillLv * 0.05 + (sk != null ? sk.Power * 0.01 : 0.0)) * GetJobHealMultiplier(casterJob));
						int revHp = Math.Max(1, Math.Min(fullHp, (int)Math.Round(fullHp * ratio)));
						pt.Player.CurHP = revHp;
						pt.PlayerStatus.ClearAll();
						revivedPlayers.Add(pt);
						BattleTargetResult tr = new BattleTargetResult();
						tr.DstX = pt.GridX;
						tr.DstY = pt.GridY;
						tr.Hit = 1;
						tr.AtkType = 4;
						tr.Effects.Add(new BattleEffect(EffectCodeHp, (uint)revHp, 0));
						results.Add(tr);
					}
					if (results.Count < maxTargets && pt.Pet != null && pt.Pet.CurHP <= 0 && !revivedPets.Contains(pt) && !pt.PetStatus.IsNoRevive())
					{
						int fullHp = Math.Max(1, pt.Pet.FullHP);
						double ratio = Math.Min(1.0, (0.30 + skillLv * 0.05 + (sk != null ? sk.Power * 0.01 : 0.0)) * GetJobHealMultiplier(casterJob));
						int revHp = Math.Max(1, Math.Min(fullHp, (int)Math.Round(fullHp * ratio)));
						if (!pt.Player.RevivePet(pt.Pet.Slot, revHp, 0, false, false))
						{
							pt.Pet.CurHP = revHp;
						}
						pt.PetStatus.ClearAll();
						pt.PetDeathProcessed = false;
						revivedPets.Add(pt);
						BattleTargetResult tr = new BattleTargetResult();
						tr.DstX = pt.PetGridX;
						tr.DstY = pt.PetGridY;
						tr.Hit = 1;
						tr.AtkType = 4;
						tr.Effects.Add(new BattleEffect(EffectCodeHp, (uint)pt.Pet.CurHP, 0));
						results.Add(tr);
					}
				}
			}

			if (results.Count == 0)
			{
				BattleTargetResult miss = new BattleTargetResult();
				miss.DstX = dstX;
				miss.DstY = dstY;
				miss.Hit = 0;
				miss.AtkType = 4;
				miss.Effects.Add(new BattleEffect(EffectCodeHp, 0, 0));
				results.Add(miss);
			}

			BroadcastMultiAction(session, srcX, srcY, animSkill, results);

			for (int i = 0; i < revivedPlayers.Count; i++)
			{
				BattleParticipant rp = revivedPlayers[i];
				SyncBattleActorHp(session, rp, false);
				SyncBattleActorSp(session, rp, false);
				rp.Player.Send8_1(false);
				Log(string.Format("{0} revived player={1} hp={2}/{3}", logPrefix, rp.Player.CharID, rp.Player.CurHP, rp.Player.FullHP));
			}
			for (int i = 0; i < revivedPets.Count; i++)
			{
				BattleParticipant rp = revivedPets[i];
				SyncBattleActorHp(session, rp, true);
				SyncBattleActorSp(session, rp, true);
				Log(string.Format("{0} revived pet={1} hp={2}/{3}", logPrefix, rp.Pet.NpcID, rp.Pet.CurHP, rp.Pet.FullHP));
			}
		}

		private static void ExecutePureStatusSkillOnMobs(BattleSession session, byte srcX, byte srcY, byte dstX, byte dstY, ushort animSkill, SkillInfo sk, int casterWis, string logPrefix, RebornJob casterJob = RebornJob.none)
		{
			ExecutePureStatusSkillOnMobsCore(session, srcX, srcY, dstX, dstY, animSkill, sk, 1, casterWis, logPrefix, casterJob);
		}

		private static void ExecutePureStatusSkillOnMobsCore(BattleSession session, byte srcX, byte srcY, byte dstX, byte dstY, ushort animSkill, SkillInfo sk, int skillLv, int casterWis, string logPrefix, RebornJob casterJob = RebornJob.none)
		{
			MobFighter primary = session.Mobs.FirstOrDefault(m => m.CurHP > 0 && m.GridX == dstX && m.GridY == dstY);
			if (primary == null)
			{
				primary = session.Mobs.FirstOrDefault(m => m.CurHP > 0);
			}
			if (primary == null) return;

			int skTargets = sk.GetTargetCountForLevel(skillLv);
			int maxTargets = (skTargets >= 8) ? session.Mobs.Count : Math.Max(1, skTargets);
			List<MobFighter> targets = new List<MobFighter>(maxTargets);
			targets.Add(primary);
			if (maxTargets > 1)
			{
				for (int i = 0; i < session.Mobs.Count && targets.Count < maxTargets; i++)
				{
					MobFighter m = session.Mobs[i];
					if (m != primary && m.CurHP > 0) targets.Add(m);
				}
			}

			int turns = (sk.StatusTurns > 0) ? (int)sk.StatusTurns : 2;
			byte code = GetStatusEffectCode(sk.StatusType);
			List<BattleTargetResult> results = new List<BattleTargetResult>(targets.Count);
			List<MobFighter> appliedMobs = new List<MobFighter>();
			for (int i = 0; i < targets.Count; i++)
			{
				MobFighter t = targets[i];
				bool targetIsBoss = IsBossMob(t);
				BattleStatusState tSt = GetMobStatus(session, t);
				bool applied = (tSt == null || !tSt.IsStatusImmune()) &&
					RollStatusSuccess(sk, casterWis, ResolveMobWis(session, t), casterJob, RebornJob.none, targetIsBoss);
				BattleTargetResult tr = new BattleTargetResult();
				tr.DstX = t.GridX;
				tr.DstY = t.GridY;
				tr.AtkType = 4;
				if (applied)
				{
					tSt.Apply(sk.StatusType, turns);
					if (tSt.Has(sk.StatusType))
					{
						ushort visualSkill = (animSkill != 0) ? animSkill : GetDefaultStatusVisualSkillId(sk.StatusType);
						tSt.SetVisualSkill(sk.StatusType, visualSkill);
						appliedMobs.Add(t);
					}
					tr.Hit = 1;
					tr.Effects.Add(new BattleEffect(code, (uint)turns, 0));
				}
				else
				{
					tr.Hit = 0;
					tr.Effects.Add(new BattleEffect(EffectCodeHp, 0, 0));
				}
				results.Add(tr);
				Log(string.Format("{0} status skill={1} type={2} target={3} applied={4} turns={5}", logPrefix, animSkill, sk.StatusType, t.ID, applied, turns));
			}
			BroadcastMultiAction(session, srcX, srcY, animSkill, results);
			for (int i = 0; i < appliedMobs.Count; i++)
			{
				MobFighter am = appliedMobs[i];
				ushort visualSkill = (animSkill != 0) ? animSkill : GetDefaultStatusVisualSkillId(sk.StatusType);
				BroadcastBattleStatusVisual(session, am.GridX, am.GridY, sk.StatusType, visualSkill);
			}
		}

		private struct AllyTarget
		{
			public BattleParticipant Participant;
			public bool IsPet;
			public byte GridX;
			public byte GridY;
		}

		private static bool ContainsAllyTarget(List<AllyTarget> list, BattleParticipant pt, bool isPet)
		{
			for (int i = 0; i < list.Count; i++)
			{
				if (list[i].Participant == pt && list[i].IsPet == isPet)
				{
					return true;
				}
			}
			return false;
		}

		private static List<AllyTarget> ResolveAllyTargets(
			BattleSession session,
			BattleParticipant casterPart,
			bool casterIsPet,
			byte dstX,
			byte dstY,
			int maxTargets,
			bool preferInjuredFallback,
			bool checkSpRatio)
		{
			int limit = Math.Max(1, maxTargets);
			List<AllyTarget> targets = new List<AllyTarget>(limit);

			// 1. Exact grid match among alive party players and active pets
			if (session != null && session.Participants != null)
			{
				for (int i = 0; i < session.Participants.Count && targets.Count == 0; i++)
				{
					BattleParticipant pt = session.Participants[i];
					if (pt == null || pt.Fled || pt.Player == null || pt.Player.isDisconnected()) continue;
					if (pt.Player.CurHP > 0 && pt.GridX == dstX && pt.GridY == dstY)
					{
						AllyTarget at = new AllyTarget();
						at.Participant = pt;
						at.IsPet = false;
						at.GridX = pt.GridX;
						at.GridY = pt.GridY;
						targets.Add(at);
					}
					else if (pt.Pet != null && pt.Pet.CurHP > 0 && pt.PetGridX == dstX && pt.PetGridY == dstY)
					{
						AllyTarget at = new AllyTarget();
						at.Participant = pt;
						at.IsPet = true;
						at.GridX = pt.PetGridX;
						at.GridY = pt.PetGridY;
						targets.Add(at);
					}
				}
			}

			// 2. Fallback when target tile did not point to a valid alive ally
			if (targets.Count == 0)
			{
				if (preferInjuredFallback && session != null && session.Participants != null)
				{
					bool foundInjured = false;
					double lowestRatio = 1.0;
					AllyTarget best = new AllyTarget();
					for (int i = 0; i < session.Participants.Count; i++)
					{
						BattleParticipant pt = session.Participants[i];
						if (pt == null || pt.Fled || pt.Player == null || pt.Player.isDisconnected()) continue;
						if (pt.Player.CurHP > 0)
						{
							double ratio = checkSpRatio
								? ((double)Math.Max(0, pt.Player.CurSP) / (double)Math.Max(1, pt.Player.FullSP))
								: ((double)Math.Max(0, pt.Player.CurHP) / (double)Math.Max(1, pt.Player.FullHP));
							if (ratio < lowestRatio)
							{
								lowestRatio = ratio;
								best.Participant = pt;
								best.IsPet = false;
								best.GridX = pt.GridX;
								best.GridY = pt.GridY;
								foundInjured = true;
							}
						}
						if (pt.Pet != null && pt.Pet.CurHP > 0)
						{
							double ratio = checkSpRatio
								? ((double)Math.Max(0, pt.Pet.CurSP) / (double)Math.Max(1, pt.Pet.FullSP))
								: ((double)Math.Max(0, pt.Pet.CurHP) / (double)Math.Max(1, pt.Pet.FullHP));
							if (ratio < lowestRatio)
							{
								lowestRatio = ratio;
								best.Participant = pt;
								best.IsPet = true;
								best.GridX = pt.PetGridX;
								best.GridY = pt.PetGridY;
								foundInjured = true;
							}
						}
					}
					if (foundInjured)
					{
						targets.Add(best);
					}
				}
				if (targets.Count == 0 && casterPart != null)
				{
					if (casterIsPet && casterPart.Pet != null && casterPart.Pet.CurHP > 0)
					{
						AllyTarget selfPet = new AllyTarget();
						selfPet.Participant = casterPart;
						selfPet.IsPet = true;
						selfPet.GridX = casterPart.PetGridX;
						selfPet.GridY = casterPart.PetGridY;
						targets.Add(selfPet);
					}
					else if (casterPart.Player != null && casterPart.Player.CurHP > 0)
					{
						AllyTarget selfP = new AllyTarget();
						selfP.Participant = casterPart;
						selfP.IsPet = false;
						selfP.GridX = casterPart.GridX;
						selfP.GridY = casterPart.GridY;
						targets.Add(selfP);
					}
				}
			}

			// 3. Multi-target fill (e.g. sk.TargetCount > 1)
			if (targets.Count < limit && session != null && session.Participants != null)
			{
				for (int i = 0; i < session.Participants.Count && targets.Count < limit; i++)
				{
					BattleParticipant pt = session.Participants[i];
					if (pt == null || pt.Fled || pt.Player == null || pt.Player.isDisconnected()) continue;
					if (pt.Player.CurHP > 0 && !ContainsAllyTarget(targets, pt, false))
					{
						AllyTarget at = new AllyTarget();
						at.Participant = pt;
						at.IsPet = false;
						at.GridX = pt.GridX;
						at.GridY = pt.GridY;
						targets.Add(at);
					}
					if (targets.Count < limit && pt.Pet != null && pt.Pet.CurHP > 0 && !ContainsAllyTarget(targets, pt, true))
					{
						AllyTarget at = new AllyTarget();
						at.Participant = pt;
						at.IsPet = true;
						at.GridX = pt.PetGridX;
						at.GridY = pt.PetGridY;
						targets.Add(at);
					}
				}
			}

			return targets;
		}

		private static void ExecuteAllyCureSkill(
			BattleSession session,
			BattleParticipant casterPart,
			bool casterIsPet,
			byte dstX,
			byte dstY,
			ushort animSkill,
			SkillInfo sk,
			string logPrefix)
		{
			ExecuteAllyCureSkillCore(session, casterPart, casterIsPet, dstX, dstY, animSkill, sk, 1, logPrefix);
		}

		private static void ExecuteAllyCureSkillCore(
			BattleSession session,
			BattleParticipant casterPart,
			bool casterIsPet,
			byte dstX,
			byte dstY,
			ushort animSkill,
			SkillInfo sk,
			int skillLv,
			string logPrefix)
		{
			int skTargets = (sk != null) ? sk.GetTargetCountForLevel(skillLv) : 1;
			int maxTargets = (skTargets >= 8) ? 8 : Math.Max(1, skTargets);
			List<AllyTarget> targets = ResolveAllyTargets(session, casterPart, casterIsPet, dstX, dstY, maxTargets, false, false);
			byte srcX = casterIsPet ? casterPart.PetGridX : casterPart.GridX;
			byte srcY = casterIsPet ? casterPart.PetGridY : casterPart.GridY;
			BattleStatusType targetStatus = SkillDatLoader.GetCureTargetStatus(sk);
			List<BattleTargetResult> results = new List<BattleTargetResult>(Math.Max(1, targets.Count));
			for (int i = 0; i < targets.Count; i++)
			{
				AllyTarget at = targets[i];
				BattleStatusState st = at.IsPet ? at.Participant.PetStatus : at.Participant.PlayerStatus;
				if (st != null)
				{
					if (targetStatus != BattleStatusType.None)
					{
						RemoveStatusAndSyncVisual(session, st, at.GridX, at.GridY, targetStatus);
					}
					else
					{
						ClearTurnStatusesAndSyncVisual(session, st, at.GridX, at.GridY);
					}
				}
				BattleTargetResult tr = new BattleTargetResult();
				tr.DstX = at.GridX;
				tr.DstY = at.GridY;
				tr.Hit = 1;
				tr.AtkType = 4;
				tr.Effects.Add(new BattleEffect(EffectCodeHp, 0, 0));
				results.Add(tr);
			}
			BroadcastMultiAction(session, srcX, srcY, animSkill, results);
			Log(string.Format("{0} cure skill={1} targetStatus={2} targets={3}", logPrefix, animSkill, targetStatus, results.Count));
		}

		private static void ExecuteAllyShieldSkill(
			BattleSession session,
			BattleParticipant casterPart,
			bool casterIsPet,
			byte dstX,
			byte dstY,
			ushort animSkill,
			SkillInfo sk,
			string logPrefix)
		{
			ExecuteAllyShieldSkillCore(session, casterPart, casterIsPet, dstX, dstY, animSkill, sk, 1, logPrefix);
		}

		private static void ExecuteAllyShieldSkillCore(
			BattleSession session,
			BattleParticipant casterPart,
			bool casterIsPet,
			byte dstX,
			byte dstY,
			ushort animSkill,
			SkillInfo sk,
			int skillLv,
			string logPrefix)
		{
			int skTargets = (sk != null) ? sk.GetTargetCountForLevel(skillLv) : 1;
			int maxTargets = (skTargets >= 8) ? 8 : Math.Max(1, skTargets);
			List<AllyTarget> targets = ResolveAllyTargets(session, casterPart, casterIsPet, dstX, dstY, maxTargets, false, false);
			byte srcX = casterIsPet ? casterPart.PetGridX : casterPart.GridX;
			byte srcY = casterIsPet ? casterPart.PetGridY : casterPart.GridY;
			List<BattleTargetResult> results = new List<BattleTargetResult>(Math.Max(1, targets.Count));
			for (int i = 0; i < targets.Count; i++)
			{
				AllyTarget at = targets[i];
				if (at.IsPet)
				{
					at.Participant.PetShieldTurns = 3;
				}
				else
				{
					at.Participant.ShieldTurns = 3;
					if (at.Participant.Index == 0) session.PlayerShieldTurns = 3;
				}
				BattleTargetResult tr = new BattleTargetResult();
				tr.DstX = at.GridX;
				tr.DstY = at.GridY;
				tr.Hit = 1;
				tr.AtkType = 4;
				tr.Effects.Add(new BattleEffect(EffectCodeHp, 0, 0));
				results.Add(tr);
			}
			BroadcastMultiAction(session, srcX, srcY, animSkill, results);
			Log(string.Format("{0} shield(EffectType=4) skill={1} targets={2}", logPrefix, animSkill, results.Count));
		}

		private static void ExecuteAllyHealSkill(
			BattleSession session,
			BattleParticipant casterPart,
			bool casterIsPet,
			byte dstX,
			byte dstY,
			ushort animSkill,
			SkillInfo sk,
			int casterMatk,
			int skillLv,
			RebornJob casterJob,
			string logPrefix)
		{
			bool isSp = (animSkill == 15239) || (sk != null && sk.EffectType == 6);
			byte statType = isSp ? EffectCodeSp : EffectCodeHp;
			int amount = CalcHealAmount(casterMatk, sk != null ? sk.Power : 0.0, skillLv, casterJob);
			int skTargets = (sk != null) ? sk.GetTargetCountForLevel(skillLv) : 1;
			int maxTargets = (skTargets >= 8) ? 8 : Math.Max(1, skTargets);
			if (animSkill == 15239 && maxTargets < 6) maxTargets = 6;
			if (animSkill == 15226 && maxTargets < 8) maxTargets = 8;
			List<AllyTarget> targets = ResolveAllyTargets(session, casterPart, casterIsPet, dstX, dstY, maxTargets, true, isSp);
			byte srcX = casterIsPet ? casterPart.PetGridX : casterPart.GridX;
			byte srcY = casterIsPet ? casterPart.PetGridY : casterPart.GridY;
			List<BattleTargetResult> results = new List<BattleTargetResult>(Math.Max(1, targets.Count));
			for (int i = 0; i < targets.Count; i++)
			{
				AllyTarget at = targets[i];
				if (at.IsPet && at.Participant.Pet != null)
				{
					if (isSp) at.Participant.Pet.CurSP = Math.Min(at.Participant.Pet.FullSP, at.Participant.Pet.CurSP + amount);
					else at.Participant.Pet.CurHP = Math.Min(at.Participant.Pet.FullHP, at.Participant.Pet.CurHP + amount);
				}
				else if (!at.IsPet && at.Participant.Player != null)
				{
					if (isSp) at.Participant.Player.CurSP = Math.Min(at.Participant.Player.FullSP, at.Participant.Player.CurSP + amount);
					else at.Participant.Player.CurHP = Math.Min(at.Participant.Player.FullHP, at.Participant.Player.CurHP + amount);
				}
				BattleTargetResult tr = new BattleTargetResult();
				tr.DstX = at.GridX;
				tr.DstY = at.GridY;
				tr.Hit = 1;
				tr.AtkType = 4;
				tr.Effects.Add(new BattleEffect(statType, (uint)amount, 0));
				results.Add(tr);
			}
			BroadcastMultiAction(session, srcX, srcY, animSkill, results);
			for (int i = 0; i < targets.Count; i++)
			{
				AllyTarget at = targets[i];
				if (at.IsPet && at.Participant.Pet != null)
				{
					if (isSp) SyncBattleActorSp(session, at.Participant, true);
					else SyncBattleActorHp(session, at.Participant, true);
				}
				else if (!at.IsPet && at.Participant.Player != null)
				{
					if (isSp) SyncBattleActorSp(session, at.Participant, false);
					else SyncBattleActorHp(session, at.Participant, false);
					at.Participant.Player.Send8_1(false);
				}
			}
			Log(string.Format("{0} heal skill={1} stat={2} +={3} targets={4}", logPrefix, animSkill, statType, amount, results.Count));
		}

		private static void ExecuteAllyBuffSkill(
			BattleSession session,
			BattleParticipant casterPart,
			bool casterIsPet,
			byte dstX,
			byte dstY,
			ushort animSkill,
			SkillInfo sk,
			string logPrefix)
		{
			ExecuteAllyBuffSkillCore(session, casterPart, casterIsPet, dstX, dstY, animSkill, sk, 1, logPrefix);
		}

		private static void ExecuteAllyBuffSkillCore(
			BattleSession session,
			BattleParticipant casterPart,
			bool casterIsPet,
			byte dstX,
			byte dstY,
			ushort animSkill,
			SkillInfo sk,
			int skillLv,
			string logPrefix)
		{
			bool isGaiaGuard = (animSkill == 17018 || (sk != null && sk.SkillID == 17018));
			bool isZephyr = (animSkill == 17013 || (sk != null && sk.SkillID == 17013));
			bool isGiantGuard = (animSkill == 25316 || (sk != null && sk.SkillID == 25316));
			bool isWarCry = (animSkill == 25344 || (sk != null && sk.SkillID == 25344));
			int skTargets = (sk != null) ? sk.GetTargetCountForLevel(skillLv) : 1;
			int maxTargets = (isGaiaGuard || isZephyr) ? 8 : ((skTargets >= 8) ? 8 : Math.Max(1, skTargets));
			List<AllyTarget> targets = ResolveAllyTargets(session, casterPart, casterIsPet, dstX, dstY, maxTargets, false, false);
			byte srcX = casterIsPet ? casterPart.PetGridX : casterPart.GridX;
			byte srcY = casterIsPet ? casterPart.PetGridY : casterPart.GridY;
			bool isHotFireBuff = SkillDatLoader.IsHotFireBuffSkill(sk) || isWarCry;
			bool isFireCondenseBuff = !isHotFireBuff && SkillDatLoader.IsFireCondenseBuffSkill(sk);
			bool isAtkBuff = (sk != null && sk.SkillID == 11072);
			bool isSpdBuff = (sk != null && sk.SkillID == 11052);
			bool isInvisibleBuff = (animSkill == 15190) || (sk != null && (sk.SkillID == 15190 || (!string.IsNullOrEmpty(sk.Name) &&
				(sk.Name.IndexOf("隱身", StringComparison.Ordinal) >= 0 || sk.Name.IndexOf("隱形", StringComparison.Ordinal) >= 0))));
			List<BattleTargetResult> results = new List<BattleTargetResult>(Math.Max(1, targets.Count));
			for (int i = 0; i < targets.Count; i++)
			{
				AllyTarget at = targets[i];
				if (isGaiaGuard)
				{
					if (at.IsPet)
					{
						at.Participant.PetStatus.GaiaGuardTurns = 3;
						at.Participant.PetShieldTurns = 3;
					}
					else
					{
						at.Participant.PlayerStatus.GaiaGuardTurns = 3;
						at.Participant.ShieldTurns = 3;
						if (at.Participant.Index == 0) session.PlayerShieldTurns = 3;
					}
				}
				else if (isZephyr)
				{
					BattleStatusState zSt = at.IsPet ? at.Participant.PetStatus : at.Participant.PlayerStatus;
					if (zSt != null)
					{
						ClearStatusesAndSyncVisual(session, zSt, at.GridX, at.GridY, false, true);
						zSt.ZephyrTurns = 3;
					}
				}
				else if (isGiantGuard)
				{
					if (at.IsPet) at.Participant.PetStatus.GiantGuardTurns = 3;
					else at.Participant.PlayerStatus.GiantGuardTurns = 3;
				}
				else if (isInvisibleBuff)
				{
					if (at.IsPet) at.Participant.PetStatus.ApplyStealth(3);
					else at.Participant.PlayerStatus.ApplyStealth(3);
				}
				else if (isHotFireBuff)
				{
					if (at.IsPet)
					{
						at.Participant.PetHotFireBuffTurns = 3;
					}
					else
					{
						at.Participant.HotFireBuffTurns = 3;
						if (at.Participant.Index == 0)
						{
							session.PlayerHotFireBuffTurns = 3;
						}
					}
				}
				else if (isFireCondenseBuff)
				{
					if (at.IsPet)
					{
						at.Participant.PetFireCondenseBuffTurns = 3;
					}
					else
					{
						at.Participant.FireCondenseBuffTurns = 3;
						if (at.Participant.Index == 0)
						{
							session.PlayerFireCondenseBuffTurns = 3;
						}
					}
				}
				else if (isAtkBuff)
				{
					if (at.IsPet) at.Participant.PetAtkBuffTurns = 3;
					else
					{
						at.Participant.AtkBuffTurns = 3;
						if (at.Participant.Index == 0) session.PlayerAtkBuffTurns = 3;
					}
				}
				else if (isSpdBuff)
				{
					if (at.IsPet) at.Participant.PetSpdBuffTurns = 3;
					else
					{
						at.Participant.SpdBuffTurns = 3;
						if (at.Participant.Index == 0) session.PlayerSpdBuffTurns = 3;
					}
				}
				else
				{
					if (at.IsPet) at.Participant.PetShieldTurns = 3;
					else
					{
						at.Participant.ShieldTurns = 3;
						if (at.Participant.Index == 0) session.PlayerShieldTurns = 3;
					}
				}
				BattleTargetResult tr = new BattleTargetResult();
				tr.DstX = at.GridX;
				tr.DstY = at.GridY;
				tr.Hit = 1;
				tr.AtkType = 4;
				tr.Effects.Add(new BattleEffect(EffectCodeHp, 0, 0));
				results.Add(tr);
			}
			BroadcastMultiAction(session, srcX, srcY, animSkill, results);
			Log(string.Format("{0} buff skill={1} targets={2}", logPrefix, animSkill, results.Count));
		}

		private static void ExecuteDispelWallSkill(
			BattleSession session,
			BattleParticipant casterPart,
			bool casterIsPet,
			byte dstX,
			byte dstY,
			ushort animSkill,
			SkillInfo sk,
			string logPrefix)
		{
			ExecuteDispelWallSkillCore(session, casterPart, casterIsPet, dstX, dstY, animSkill, sk, 1, logPrefix);
		}

		private static void ExecuteDispelWallSkillCore(
			BattleSession session,
			BattleParticipant casterPart,
			bool casterIsPet,
			byte dstX,
			byte dstY,
			ushort animSkill,
			SkillInfo sk,
			int skillLv,
			string logPrefix)
		{
			byte srcX = casterIsPet ? casterPart.PetGridX : casterPart.GridX;
			byte srcY = casterIsPet ? casterPart.PetGridY : casterPart.GridY;
			bool isRemoveStealth = (animSkill == 25059 || (sk != null && sk.SkillID == 25059));
			int skTargets = (sk != null) ? sk.GetTargetCountForLevel(skillLv) : 1;
			int maxTargets = (skTargets >= 8) ? Math.Max(1, session.Mobs.Count) : Math.Max(1, skTargets);
			List<BattleTargetResult> results = new List<BattleTargetResult>(maxTargets);

			// Check if explicitly targeting a player or pet tile (e.g. PK or ally tile)
			MobFighter exactMob = session.Mobs.FirstOrDefault(m => m.CurHP > 0 && m.GridX == dstX && m.GridY == dstY);
			if (exactMob == null && session.Participants != null)
			{
				for (int i = 0; i < session.Participants.Count; i++)
				{
					BattleParticipant pt = session.Participants[i];
					if (pt == null || pt.Fled || pt.Player == null || pt.Player.isDisconnected()) continue;
					if (pt.Player.CurHP > 0 && pt.GridX == dstX && pt.GridY == dstY)
					{
						bool clearedVisual = false;
						if (isRemoveStealth)
						{
							bool wasInv = pt.PlayerStatus.IsInvisible();
							pt.PlayerStatus.ClearInvisible();
							clearedVisual = wasInv && pt.PlayerStatus.FindActiveStatusInSlot(1) == BattleStatusType.None;
						}
						else
						{
							pt.ShieldTurns = 0;
							if (pt.Index == 0) session.PlayerShieldTurns = 0;
						}
						BattleTargetResult tr = new BattleTargetResult();
						tr.DstX = pt.GridX;
						tr.DstY = pt.GridY;
						tr.Hit = 1;
						tr.AtkType = 4;
						tr.Effects.Add(new BattleEffect(EffectCodeHp, 0, 0));
						results.Add(tr);
						BroadcastMultiAction(session, srcX, srcY, animSkill, results);
						if (clearedVisual) BroadcastBattleStatusVisualSlot(session, pt.GridX, pt.GridY, 1, 0);
						Log(string.Format("{0} dispel(EffectType=16) skill={1} removeStealth={2} cleared player={3}", logPrefix, animSkill, isRemoveStealth, pt.Player.CharID));
						return;
					}
					if (pt.Pet != null && pt.Pet.CurHP > 0 && pt.PetGridX == dstX && pt.PetGridY == dstY)
					{
						bool clearedVisual = false;
						if (isRemoveStealth)
						{
							bool wasInv = pt.PetStatus.IsInvisible();
							pt.PetStatus.ClearInvisible();
							clearedVisual = wasInv && pt.PetStatus.FindActiveStatusInSlot(1) == BattleStatusType.None;
						}
						else
						{
							pt.PetShieldTurns = 0;
						}
						BattleTargetResult tr = new BattleTargetResult();
						tr.DstX = pt.PetGridX;
						tr.DstY = pt.PetGridY;
						tr.Hit = 1;
						tr.AtkType = 4;
						tr.Effects.Add(new BattleEffect(EffectCodeHp, 0, 0));
						results.Add(tr);
						BroadcastMultiAction(session, srcX, srcY, animSkill, results);
						if (clearedVisual) BroadcastBattleStatusVisualSlot(session, pt.PetGridX, pt.PetGridY, 1, 0);
						Log(string.Format("{0} dispel(EffectType=16) skill={1} removeStealth={2} cleared pet={3}", logPrefix, animSkill, isRemoveStealth, pt.Pet.NpcID));
						return;
					}
				}
			}

			MobFighter primary = exactMob ?? session.Mobs.FirstOrDefault(m => m.CurHP > 0);
			if (primary == null)
			{
				BroadcastSingleAction(session, srcX, srcY, srcX, srcY, animSkill, 0, 4, EffectCodeHp, 0, 0);
				return;
			}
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
			List<MobFighter> visualClearedMobs = null;
			for (int i = 0; i < targets.Count; i++)
			{
				MobFighter m = targets[i];
				if (isRemoveStealth)
				{
					BattleStatusState ms = GetMobStatus(session, m);
					bool wasInv = ms.IsInvisible();
					ms.ClearInvisible();
					if (wasInv && ms.FindActiveStatusInSlot(1) == BattleStatusType.None)
					{
						if (visualClearedMobs == null) visualClearedMobs = new List<MobFighter>();
						visualClearedMobs.Add(m);
					}
				}
				else
				{
					ClearMobShield(session, m);
				}
				BattleTargetResult tr = new BattleTargetResult();
				tr.DstX = m.GridX;
				tr.DstY = m.GridY;
				tr.Hit = 1;
				tr.AtkType = 4;
				tr.Effects.Add(new BattleEffect(EffectCodeHp, 0, 0));
				results.Add(tr);
			}
			BroadcastMultiAction(session, srcX, srcY, animSkill, results);
			if (visualClearedMobs != null)
			{
				for (int i = 0; i < visualClearedMobs.Count; i++)
				{
					MobFighter cm = visualClearedMobs[i];
					BroadcastBattleStatusVisualSlot(session, cm.GridX, cm.GridY, 1, 0);
				}
			}
			Log(string.Format("{0} dispel(EffectType=16) skill={1} removeStealth={2} targets={3}", logPrefix, animSkill, isRemoveStealth, results.Count));
		}

		private static void ExecuteDebuffSkillOnMobs(
			BattleSession session,
			byte srcX,
			byte srcY,
			byte dstX,
			byte dstY,
			ushort animSkill,
			SkillInfo sk,
			BattleDebuffKind debuffKind,
			string logPrefix)
		{
			ExecuteDebuffSkillOnMobsCore(session, srcX, srcY, dstX, dstY, animSkill, sk, 1, debuffKind, logPrefix);
		}

		private static void ExecuteDebuffSkillOnMobsCore(
			BattleSession session,
			byte srcX,
			byte srcY,
			byte dstX,
			byte dstY,
			ushort animSkill,
			SkillInfo sk,
			int skillLv,
			BattleDebuffKind debuffKind,
			string logPrefix)
		{
			MobFighter primary = session.Mobs.FirstOrDefault(m => m.CurHP > 0 && m.GridX == dstX && m.GridY == dstY);
			if (primary == null)
			{
				primary = session.Mobs.FirstOrDefault(m => m.CurHP > 0);
			}
			if (primary == null)
			{
				BroadcastSingleAction(session, srcX, srcY, srcX, srcY, animSkill, 0, 4, EffectCodeHp, 0, 0);
				return;
			}
			int skTargets = (sk != null) ? sk.GetTargetCountForLevel(skillLv) : 1;
			int maxTargets = (skTargets >= 8) ? Math.Max(1, session.Mobs.Count) : Math.Max(1, skTargets);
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
			const int debuffTurns = 3;
			List<BattleTargetResult> results = new List<BattleTargetResult>(targets.Count);
			for (int i = 0; i < targets.Count; i++)
			{
				MobFighter m = targets[i];
				BattleStatusState ms = GetMobStatus(session, m);
				ms.ApplyDebuff(debuffKind, debuffTurns);
				BattleTargetResult tr = new BattleTargetResult();
				tr.DstX = m.GridX;
				tr.DstY = m.GridY;
				tr.Hit = 1;
				tr.AtkType = 4;
				tr.Effects.Add(new BattleEffect(EffectCodeHp, 0, 0));
				results.Add(tr);
			}
			BroadcastMultiAction(session, srcX, srcY, animSkill, results);
			Log(string.Format("{0} debuff(EffectType=15) skill={1} kind={2} turns={3} targets={4}", logPrefix, animSkill, debuffKind, debuffTurns, results.Count));
		}

		private static bool TryExecuteSpecialRebornOrGoddessSkill(
			BattleSession session,
			BattleParticipant casterPart,
			bool casterIsPet,
			byte dstX,
			byte dstY,
			ushort animSkill,
			SkillInfo sk,
			int casterMatk,
			int skillLv,
			RebornJob casterJob,
			string logPrefix)
		{
			byte srcX = casterIsPet ? casterPart.PetGridX : casterPart.GridX;
			byte srcY = casterIsPet ? casterPart.PetGridY : casterPart.GridY;

			// 15240 聖殿之盾: single ally (default self), 3 turns MagicReflectTurns
			if (animSkill == 15240)
			{
				List<AllyTarget> targets = ResolveAllyTargets(session, casterPart, casterIsPet, dstX, dstY, 1, false, false);
				List<BattleTargetResult> results = new List<BattleTargetResult>(Math.Max(1, targets.Count));
				for (int i = 0; i < targets.Count; i++)
				{
					AllyTarget at = targets[i];
					BattleStatusState st = at.IsPet ? at.Participant.PetStatus : at.Participant.PlayerStatus;
					if (st != null) st.MagicReflectTurns = 3;
					BattleTargetResult tr = new BattleTargetResult();
					tr.DstX = at.GridX;
					tr.DstY = at.GridY;
					tr.Hit = 1;
					tr.AtkType = 4;
					tr.Effects.Add(new BattleEffect(EffectCodeHp, 0, 0));
					results.Add(tr);
				}
				BroadcastMultiAction(session, srcX, srcY, animSkill, results);
				Log(string.Format("{0} 15240 MagicReflect turns=3 targets={1}", logPrefix, results.Count));
				return true;
			}

			// 15242 騎士精神 / 25244 魔界護盾: up to 3 allies (caster + pet + teammates), 2 turns StatusImmuneTurns
			if (animSkill == 15242 || animSkill == 25244)
			{
				List<AllyTarget> targets = ResolveAllyTargets(session, casterPart, casterIsPet, dstX, dstY, 3, false, false);
				List<BattleTargetResult> results = new List<BattleTargetResult>(Math.Max(1, targets.Count));
				for (int i = 0; i < targets.Count; i++)
				{
					AllyTarget at = targets[i];
					BattleStatusState st = at.IsPet ? at.Participant.PetStatus : at.Participant.PlayerStatus;
					if (st != null) st.StatusImmuneTurns = 2;
					BattleTargetResult tr = new BattleTargetResult();
					tr.DstX = at.GridX;
					tr.DstY = at.GridY;
					tr.Hit = 1;
					tr.AtkType = 4;
					tr.Effects.Add(new BattleEffect(EffectCodeHp, 0, 0));
					results.Add(tr);
				}
				BroadcastMultiAction(session, srcX, srcY, animSkill, results);
				Log(string.Format("{0} 15242 StatusImmune turns=2 targets={1}", logPrefix, results.Count));
				return true;
			}

			// 15245 預言: single ally (default self), 3 turns ProphecyTurns (auto-cleanse each round)
			if (animSkill == 15245)
			{
				List<AllyTarget> targets = ResolveAllyTargets(session, casterPart, casterIsPet, dstX, dstY, 1, false, false);
				List<BattleTargetResult> results = new List<BattleTargetResult>(Math.Max(1, targets.Count));
				for (int i = 0; i < targets.Count; i++)
				{
					AllyTarget at = targets[i];
					BattleStatusState st = at.IsPet ? at.Participant.PetStatus : at.Participant.PlayerStatus;
					if (st != null) st.ProphecyTurns = 3;
					BattleTargetResult tr = new BattleTargetResult();
					tr.DstX = at.GridX;
					tr.DstY = at.GridY;
					tr.Hit = 1;
					tr.AtkType = 4;
					tr.Effects.Add(new BattleEffect(EffectCodeHp, 0, 0));
					results.Add(tr);
				}
				BroadcastMultiAction(session, srcX, srcY, animSkill, results);
				Log(string.Format("{0} 15245 Prophecy turns=3 targets={1}", logPrefix, results.Count));
				return true;
			}

			// 15190 隱形術: self stealth for 3 turns (dodges normal attacks; 25067 ignores stealth)
			if (animSkill == 15190)
			{
				BattleStatusState selfSt = casterIsPet ? casterPart.PetStatus : casterPart.PlayerStatus;
				if (selfSt != null) selfSt.ApplyStealth(3);
				BroadcastSingleAction(session, srcX, srcY, srcX, srcY, animSkill, 1, 4, EffectCodeHp, 0, 0);
				Log(string.Format("{0} 15190 Stealth turns=3", logPrefix));
				return true;
			}

			// 15243 詛咒 / 15187/25134/25202/25215 塵封術 / 15188 縮水術: single enemy target (or exact participant tile)
			bool isDustSealSkill = SkillDatLoader.IsDustSealSkill(animSkill, sk);
			if (animSkill == 15243 || isDustSealSkill || animSkill == 15188)
			{
				MobFighter targetMob = session.Mobs.FirstOrDefault(m => m.CurHP > 0 && m.GridX == dstX && m.GridY == dstY);
				BattleStatusState targetSt = null;
				byte effDstX = dstX;
				byte effDstY = dstY;
				if (targetMob != null)
				{
					targetSt = GetMobStatus(session, targetMob);
					effDstX = targetMob.GridX;
					effDstY = targetMob.GridY;
				}
				else
				{
					// Check exact participant/pet tile (supports PvP/test targeting)
					if (session.Participants != null)
					{
						for (int pi = 0; pi < session.Participants.Count; pi++)
						{
							BattleParticipant pt = session.Participants[pi];
							if (pt == null || pt.Fled || pt.Player == null || pt.Player.isDisconnected()) continue;
							if (pt.Player.CurHP > 0 && pt.GridX == dstX && pt.GridY == dstY)
							{
								targetSt = pt.PlayerStatus;
								effDstX = pt.GridX;
								effDstY = pt.GridY;
								break;
							}
							if (pt.Pet != null && pt.Pet.CurHP > 0 && pt.PetGridX == dstX && pt.PetGridY == dstY)
							{
								targetSt = pt.PetStatus;
								effDstX = pt.PetGridX;
								effDstY = pt.PetGridY;
								break;
							}
						}
					}
					if (targetSt == null)
					{
						targetMob = session.Mobs.FirstOrDefault(m => m.CurHP > 0);
						if (targetMob != null)
						{
							targetSt = GetMobStatus(session, targetMob);
							effDstX = targetMob.GridX;
							effDstY = targetMob.GridY;
						}
					}
				}
				bool applied = false;
				if (targetSt != null)
				{
					if (animSkill == 15243) applied = targetSt.ApplyCurse(3);
					else if (isDustSealSkill) applied = targetSt.ApplyDustSeal(3);
					else if (animSkill == 15188) applied = targetSt.ApplyShrink(3);
				}
				BroadcastSingleAction(session, srcX, srcY, effDstX, effDstY, animSkill, applied ? (byte)1 : (byte)0, 4, EffectCodeHp, 0, 0);
				Log(string.Format("{0} special debuff skill={1} applied={2} dst=({3},{4})", logPrefix, animSkill, applied, effDstX, effDstY));
				return true;
			}

			// 15244 安息: dead or living target -> NoReviveTurns = 3; if living, also deals light holy magic damage
			if (animSkill == 15244)
			{
				MobFighter targetMob = session.Mobs.FirstOrDefault(m => m.GridX == dstX && m.GridY == dstY);
				BattleParticipant targetPart = null;
				bool targetIsPet = false;
				if (targetMob == null && session.Participants != null)
				{
					for (int pi = 0; pi < session.Participants.Count; pi++)
					{
						BattleParticipant pt = session.Participants[pi];
						if (pt == null || pt.Fled || pt.Player == null || pt.Player.isDisconnected()) continue;
						if (pt.GridX == dstX && pt.GridY == dstY)
						{
							targetPart = pt;
							targetIsPet = false;
							break;
						}
						if (pt.Pet != null && pt.PetGridX == dstX && pt.PetGridY == dstY)
						{
							targetPart = pt;
							targetIsPet = true;
							break;
						}
					}
				}
				if (targetMob == null && targetPart == null)
				{
					targetMob = session.Mobs.FirstOrDefault(m => m.CurHP <= 0) ?? session.Mobs.FirstOrDefault(m => m.CurHP > 0);
				}
				if (targetMob != null)
				{
					BattleStatusState ms = GetMobStatus(session, targetMob);
					bool applied = ms.ApplyNoRevive(3);
					int holyDmg = 0;
					if (targetMob.CurHP > 0)
					{
						bool dummyCrit;
						holyDmg = CalcOfficialDamageCore(casterMatk, targetMob.FullDef, targetMob.FullMdef, true, Affinity.Normal, targetMob.Element, false, 40.0 + (double)Math.Max(0, skillLv - 1) * 5.0, 0.70, 1, animSkill, HasMobShield(session, targetMob), casterJob, RebornJob.none, true, 0.0, 1.0, 0.0, 0.0, false, ms.HasDefDebuff(), 0, true, out dummyCrit);
						targetMob.CurHP = Math.Max(0, targetMob.CurHP - holyDmg);
						if (targetMob.CurHP <= 0)
						{
							ClearStatusesAndSyncVisual(session, ms, targetMob.GridX, targetMob.GridY, true, false);
						}
					}
					BroadcastSingleAction(session, srcX, srcY, targetMob.GridX, targetMob.GridY, animSkill, (applied || holyDmg > 0) ? (byte)1 : (byte)0, (holyDmg > 0) ? (byte)0 : (byte)4, EffectCodeHp, (uint)holyDmg, (holyDmg > 0) ? (byte)1 : (byte)0);
					if (holyDmg > 0) SyncMobHp(session, targetMob);
					Log(string.Format("{0} 15244 NoRevive mob={1} applied={2} holyDmg={3}", logPrefix, targetMob.ID, applied, holyDmg));
					return true;
				}
				if (targetPart != null)
				{
					BattleStatusState pst = targetIsPet ? targetPart.PetStatus : targetPart.PlayerStatus;
					bool applied = (pst != null) && pst.ApplyNoRevive(3);
					byte tX = targetIsPet ? targetPart.PetGridX : targetPart.GridX;
					byte tY = targetIsPet ? targetPart.PetGridY : targetPart.GridY;
					BroadcastSingleAction(session, srcX, srcY, tX, tY, animSkill, applied ? (byte)1 : (byte)0, 4, EffectCodeHp, 0, 0);
					Log(string.Format("{0} 15244 NoRevive participant pet={1} applied={2}", logPrefix, targetIsPet, applied));
					return true;
				}
				BroadcastSingleAction(session, srcX, srcY, srcX, srcY, animSkill, 0, 4, EffectCodeHp, 0, 0);
				return true;
			}

			return false;
		}

		private static void ExecuteParticipantSkillTurn(BattleSession session, BattleParticipant part, PendingTurn turn)
		{
			Player p = part.Player;
			ushort skillId = turn.SkillId;
			SkillInfo sk = SkillDatLoader.Get(skillId);
			if (part.PlayerStatus.IsSealed() && sk != null && sk.IsMagicOrSpellSkill())
			{
				ushort fallbackSkill = ResolveWeaponBasicAttackSkill(p);
				Log(string.Format("Player sealed char={0} blockedSkill={1} -> {2}", p.CharID, skillId, fallbackSkill));
				skillId = fallbackSkill;
				sk = SkillDatLoader.Get(skillId);
			}
			else if (part.PlayerStatus.IsDustSealed() && SkillDatLoader.IsDustSealBlockedSkill(skillId, sk))
			{
				ushort fallbackSkill = ResolveWeaponBasicAttackSkill(p);
				Log(string.Format("Player dust-sealed char={0} blockedSkill={1} -> {2}", p.CharID, skillId, fallbackSkill));
				skillId = fallbackSkill;
				sk = SkillDatLoader.Get(skillId);
			}
			if (sk != null && sk.SpCost > 0)
			{
				if (p.CurSP < sk.SpCost)
				{
					skillId = ResolveWeaponBasicAttackSkill(p);
					sk = SkillDatLoader.Get(skillId);
				}
				else
				{
					p.CurSP -= sk.SpCost;
					SyncBattleActorSp(session, part, false);
				}
			}

			AwardPlayerSkillExp(p, skillId);
			ushort animSkill = (skillId == 0) ? ResolveWeaponBasicAttackSkill(p) : skillId;
			int skillLv = Math.Max(1, (int)p.GetSkillLevel(skillId));

			if (TryExecuteSpecialRebornOrGoddessSkill(session, part, false, turn.DstX, turn.DstY, animSkill, sk, p.FullMatk, skillLv, p.Job, "Player " + p.CharID))
			{
				return;
			}

			// Revive skills (EffectType == 8 / 11053 / 15138)
			if (sk != null && sk.IsReviveSkill())
			{
				ExecuteReviveSkill(session, part.GridX, part.GridY, turn.DstX, turn.DstY, animSkill, sk, skillLv, "Player " + p.CharID, p.Job);
				return;
			}

			// Protective / Reflect shield skills (EffectType == 4)
			if (sk != null && sk.EffectType == 4)
			{
				ExecuteAllyShieldSkillCore(session, part, false, turn.DstX, turn.DstY, animSkill, sk, skillLv, "Player " + p.CharID);
				return;
			}

			// Cure / Cleanse skills (EffectType == 5)
			if (sk != null && sk.IsCureSkill())
			{
				ExecuteAllyCureSkillCore(session, part, false, turn.DstX, turn.DstY, animSkill, sk, skillLv, "Player " + p.CharID);
				return;
			}

			// Dispel / Wall removal / Remove stealth skills (EffectType == 16 / 12046 / 25059)
			if (animSkill == 25059 || (sk != null && SkillDatLoader.IsDispelWallSkill(sk)))
			{
				ExecuteDispelWallSkillCore(session, part, false, turn.DstX, turn.DstY, animSkill, sk, skillLv, "Player " + p.CharID);
				return;
			}

			// Stat debuff skills (EffectType == 15 / 11056 Slow, Shrink, etc.)
			BattleDebuffKind debuffKind = (sk != null) ? SkillDatLoader.GetDebuffKind(sk) : BattleDebuffKind.None;
			if (debuffKind != BattleDebuffKind.None)
			{
				ExecuteDebuffSkillOnMobsCore(session, part.GridX, part.GridY, turn.DstX, turn.DstY, animSkill, sk, skillLv, debuffKind, "Player " + p.CharID);
				return;
			}

			// Pure status / seal / debuff skills
			if (!SkillDatLoader.IsDamageWithStunSkill(animSkill) && sk != null && sk.StatusType != BattleStatusType.None &&
				(sk.EffectType == 3 || sk.EffectType == 5 || sk.EffectType == 13 || sk.EffectType == 15 || sk.Power <= 1.0))
			{
				ExecutePureStatusSkillOnMobsCore(session, part.GridX, part.GridY, turn.DstX, turn.DstY, animSkill, sk, skillLv, p.Wis, "Player " + p.CharID, p.Job);
				return;
			}

			// Healing skills (7 = HP heal, 6 = SP restore, 15239 = 6-target SP, 15226 = AoE Holy Heal)
			if (animSkill == 15239 || animSkill == 15226 || (sk != null && (sk.EffectType == 7 || sk.EffectType == 6)))
			{
				ExecuteAllyHealSkill(session, part, false, turn.DstX, turn.DstY, animSkill, sk, p.FullMatk, skillLv, p.Job, "Player " + p.CharID);
				return;
			}

			// Buff / Wall skills (EffectType == 19 / 12 / 13 / 25316 / 25344) - supports self, pet, teammates, and multi-target
			if (animSkill == 25316 || animSkill == 25344 || (sk != null && (sk.EffectType == 19 || sk.EffectType == 12 || sk.EffectType == 13)))
			{
				ExecuteAllyBuffSkillCore(session, part, false, turn.DstX, turn.DstY, animSkill, sk, skillLv, "Player " + p.CharID);
				return;
			}

			// Offensive skill / attack (single or multi-target AoE)
			part.PlayerStatus.ClearInvisible();
			AttackEquipPassives pEp;
			ushort pWeaponId;
			double pAtkMult;
			int pFlatBowDmg;
			bool pWeaponUndamaged;
			ResolveActorCombatModifiers(part, false, sk, animSkill, 1.0, out pEp, out pWeaponId, out pAtkMult, out pFlatBowDmg, out pWeaponUndamaged);
			ComboActionBlock block = BuildOffensiveAttackBlockExtended(
				session, part.GridX, part.GridY, turn.DstX, turn.DstY, animSkill,
				p.FullAtk, p.FullMatk, p.Element, sk, skillLv,
				pAtkMult, null, "Player", p.Job,
				pEp.CritChance, pEp.CritMult, pEp.LowHpBonus, p.Wis, part.PlayerStatus.HasAtkDebuff(), part.PlayerStatus.HasDamageToOne(), pEp.SpDrainWeaponRatio,
				pWeaponId, pFlatBowDmg, pEp.ElementSetAffinity, part.PlayerStatus.IsShrunk(), pWeaponUndamaged);
			if (block != null)
			{
				if (pEp.SpDrainWeaponRatio > 0.0)
				{
					EquipmentPassiveHelper.ConsumePlayerSpDrainWeaponDurability(p, EquipmentPassiveHelper.SpDrainWeaponAttackWear);
				}
				BroadcastMultiAction(session, block.SrcX, block.SrcY, block.SkillId, block.Targets);
				SyncAttackBlockMobStats(session, block);
				ApplyLifestealAndManasteal(session, part, false, sk, block);
				TryTriggerMobCounter(session, part, false, animSkill, sk, block);
			}
		}

		private static ushort ExecuteMobTurn(BattleSession session, MobFighter mob)
		{
			// Keep 10001 (verified safe across all mob/NPC sprites; AC50.txt has not decompiled 0x007864b4 to verify 10010 safety).
			ushort animSkill = 10001;
			bool isMagic = false;
			Affinity atkElem = mob.Element;
			double mult = 1.0;
			SkillInfo chosenAttackSkill = null;
			SkillInfo chosenStatusSkill = null;
			BattleStatusState mobStatus = GetMobStatus(session, mob);
			bool mobSealed = mobStatus.IsSealed();
			bool mobDustSealed = mobStatus.IsDustSealed();
			bool mobShrunk = mobStatus.IsShrunk();
			bool mobAtkDebuffed = mobStatus.HasAtkDebuff();
			bool mobDamageToOne = mobStatus.HasDamageToOne();

			// Collect alive player-side participants up front (player OR active pet alive)
			List<BattleParticipant> aliveParts = new List<BattleParticipant>();
			for (int i = 0; i < session.Participants.Count; i++)
			{
				BattleParticipant pt = session.Participants[i];
				if (pt != null && !pt.Fled && pt.Player != null && !pt.Player.isDisconnected() &&
					(pt.Player.CurHP > 0 || (pt.Pet != null && pt.Pet.CurHP > 0)))
				{
					aliveParts.Add(pt);
				}
			}
			if (aliveParts.Count == 0) return animSkill;

			// Advanced Mob AI: evaluate heal (<40% HP), shield/buff, and multi-target AoE skills from mob.SkillIDs
			if (!mobSealed && mob.SkillIDs != null && mob.SkillIDs.Length > 0)
			{
				SkillInfo healSkill = null;
				SkillInfo shieldSkill = null;
				SkillInfo aoeSkill = null;
				for (int si = 0; si < mob.SkillIDs.Length; si++)
				{
					SkillInfo candSk = SkillDatLoader.Get(mob.SkillIDs[si]);
					if (candSk == null) continue;
					if (healSkill == null && candSk.EffectType == 7)
					{
						healSkill = candSk;
					}
					else if (shieldSkill == null && (candSk.EffectType == 4 || candSk.EffectType == 12 || candSk.SkillID == 25244 || candSk.SkillID == 15242 || candSk.SkillID == 25316 || candSk.SkillID == 25344 || (candSk.EffectType == 13 && candSk.StatusType == BattleStatusType.None)))
					{
						shieldSkill = candSk;
					}
					else if (aoeSkill == null && candSk.GetTargetCountForLevel(1) > 1 && (candSk.EffectType == 1 || candSk.EffectType == 2 || candSk.EffectType == 3))
					{
						aoeSkill = candSk;
					}
				}

				// Priority 1: Heal self or living ally mob when HP < 40%
				if (!mobDustSealed && healSkill != null && session.Mobs != null)
				{
					MobFighter wounded = null;
					double lowestRatio = 0.40;
					for (int mi = 0; mi < session.Mobs.Count; mi++)
					{
						MobFighter ally = session.Mobs[mi];
						if (ally == null || ally.CurHP <= 0 || ally.MaxHP <= 0) continue;
						double ratio = (double)ally.CurHP / (double)ally.MaxHP;
						if (ratio < lowestRatio)
						{
							lowestRatio = ratio;
							wounded = ally;
						}
					}
					if (wounded != null)
					{
						bool isSpHeal = (healSkill.EffectType == 6);
						byte statType = isSpHeal ? EffectCodeSp : EffectCodeHp;
						int healAmt = CalcHealAmount(mob.FullMatk, healSkill.Power, 1, RebornJob.none);
						int healSkTargets = healSkill.GetTargetCountForLevel(1);
						int maxHealTargets = (healSkTargets >= 8) ? session.Mobs.Count : Math.Max(1, healSkTargets);
						List<MobFighter> healTargets = new List<MobFighter>(maxHealTargets);
						healTargets.Add(wounded);
						if (maxHealTargets > 1)
						{
							for (int mi = 0; mi < session.Mobs.Count && healTargets.Count < maxHealTargets; mi++)
							{
								MobFighter ally = session.Mobs[mi];
								if (ally != null && ally != wounded && ally.CurHP > 0)
								{
									healTargets.Add(ally);
								}
							}
						}
						List<BattleTargetResult> healResults = new List<BattleTargetResult>(healTargets.Count);
						for (int ti = 0; ti < healTargets.Count; ti++)
						{
							MobFighter ht = healTargets[ti];
							if (isSpHeal)
							{
								ht.CurSP = Math.Min((int)ht.MaxSP, ht.CurSP + healAmt);
							}
							else
							{
								ht.CurHP = Math.Min(ht.MaxHP, ht.CurHP + healAmt);
							}
							BattleTargetResult tr = new BattleTargetResult();
							tr.DstX = ht.GridX;
							tr.DstY = ht.GridY;
							tr.Hit = 1;
							tr.AtkType = 4;
							tr.Effects.Add(new BattleEffect(statType, (uint)healAmt, 0));
							healResults.Add(tr);
						}
						BroadcastMultiAction(session, mob.GridX, mob.GridY, healSkill.SkillID, healResults);
						for (int ti = 0; ti < healTargets.Count; ti++)
						{
							MobFighter ht = healTargets[ti];
							if (isSpHeal) BroadcastBattleStat(session, ht.GridX, ht.GridY, EffectCodeSp, Math.Max(0, ht.CurSP));
							else SyncMobHp(session, ht);
						}
						Log(string.Format("Mob {0} AI heal skill={1} stat={2} +={3} targets={4}", mob.ID, healSkill.SkillID, statType, healAmt, healResults.Count));
						return healSkill.SkillID;
					}
				}

				// Priority 2: Shield / Buff self or unshielded living ally mob
				if (!mobDustSealed && shieldSkill != null && session.Mobs != null && (mob.SkillIDs.Length == 1 || NextRand(0, 100) < 60))
				{
					MobFighter unshielded = !HasMobShield(session, mob) ? mob : null;
					if (unshielded == null)
					{
						for (int mi = 0; mi < session.Mobs.Count; mi++)
						{
							MobFighter ally = session.Mobs[mi];
							if (ally != null && ally.CurHP > 0 && !HasMobShield(session, ally))
							{
								unshielded = ally;
								break;
							}
						}
					}
					if (unshielded != null)
					{
						int shieldSkTargets = shieldSkill.GetTargetCountForLevel(1);
						int maxShieldTargets = (shieldSkTargets >= 8) ? session.Mobs.Count : Math.Max(1, shieldSkTargets);
						List<MobFighter> shieldTargets = new List<MobFighter>(maxShieldTargets);
						shieldTargets.Add(unshielded);
						if (maxShieldTargets > 1)
						{
							for (int mi = 0; mi < session.Mobs.Count && shieldTargets.Count < maxShieldTargets; mi++)
							{
								MobFighter ally = session.Mobs[mi];
								if (ally != null && ally != unshielded && ally.CurHP > 0)
								{
									shieldTargets.Add(ally);
								}
							}
						}
						List<BattleTargetResult> shieldResults = new List<BattleTargetResult>(shieldTargets.Count);
						for (int ti = 0; ti < shieldTargets.Count; ti++)
						{
							MobFighter st = shieldTargets[ti];
							if (shieldSkill.SkillID == 15242 || shieldSkill.SkillID == 25244)
							{
								GetMobStatus(session, st).StatusImmuneTurns = 2;
							}
							else if (shieldSkill.SkillID == 25316)
							{
								GetMobStatus(session, st).GiantGuardTurns = 3;
							}
							else if (shieldSkill.SkillID == 25344)
							{
								GetMobStatus(session, st).WarCryTurns = 3;
							}
							else
							{
								SetMobShield(session, st, 3);
							}
							BattleTargetResult tr = new BattleTargetResult();
							tr.DstX = st.GridX;
							tr.DstY = st.GridY;
							tr.Hit = 1;
							tr.AtkType = 4;
							tr.Effects.Add(new BattleEffect(EffectCodeHp, 0, 0));
							shieldResults.Add(tr);
						}
						BroadcastMultiAction(session, mob.GridX, mob.GridY, shieldSkill.SkillID, shieldResults);
						Log(string.Format("Mob {0} AI shield/buff skill={1} targets={2}", mob.ID, shieldSkill.SkillID, shieldResults.Count));
						return shieldSkill.SkillID;
					}
				}

				// Priority 3: AoE offensive skill hitting multiple player-side targets (players + active pets)
				if (aoeSkill != null)
				{
					List<AllyTarget> playerTargets = new List<AllyTarget>();
					for (int i = 0; i < aliveParts.Count; i++)
					{
						BattleParticipant pt = aliveParts[i];
						if (pt.Player.CurHP > 0)
						{
							AllyTarget pAt = new AllyTarget();
							pAt.Participant = pt;
							pAt.IsPet = false;
							pAt.GridX = pt.GridX;
							pAt.GridY = pt.GridY;
							playerTargets.Add(pAt);
						}
						if (pt.Pet != null && pt.Pet.CurHP > 0)
						{
							AllyTarget petAt = new AllyTarget();
							petAt.Participant = pt;
							petAt.IsPet = true;
							petAt.GridX = pt.PetGridX;
							petAt.GridY = pt.PetGridY;
							playerTargets.Add(petAt);
						}
					}
					if (playerTargets.Count > 1 && (mob.SkillIDs.Length == 1 || NextRand(0, 100) < 70))
					{
						bool aoeMagic = IsMagicOffensiveAttack(aoeSkill.SkillID, aoeSkill);
						bool aoeRanged = IsRangedAttack(aoeSkill.SkillID, aoeSkill) && !IgnoresRangedDamageReduction(aoeSkill.SkillID);
						double mobAoeWarCryMult = mobStatus.HasWarCry() ? 3.0 : 1.0;
						Affinity aoeElem = (aoeSkill.GetAffinity() != Affinity.Normal) ? aoeSkill.GetAffinity() : mob.Element;
						int aoeSkTargets = aoeSkill.GetTargetCountForLevel(1);
						int aoeAreaTargetCount = Math.Max(1, aoeSkTargets);
						int maxAoeTargets = (aoeSkTargets >= 8) ? playerTargets.Count : Math.Min(playerTargets.Count, Math.Max(1, aoeSkTargets));
						double aoeSkillPower = CalcOfficialSkillPower(aoeSkill, 1);
						List<BattleTargetResult> aoeResults = new List<BattleTargetResult>(maxAoeTargets);
						List<BattleParticipant> aoeDeadPets = null;
						for (int ti = 0; ti < maxAoeTargets; ti++)
						{
							AllyTarget at = playerTargets[ti];
							int atkStat = aoeMagic ? mob.FullMatk : mob.FullAtk;
							if (at.IsPet && at.Participant.Pet != null)
							{
								if (at.Participant.PetStatus.HasStealth() && aoeSkill.SkillID != 25067 && !IsSureHitSkill(aoeSkill.SkillID))
								{
									BattleTargetResult missTr = new BattleTargetResult();
									missTr.DstX = at.GridX;
									missTr.DstY = at.GridY;
									missTr.Hit = 0;
									missTr.AtkType = 0;
									missTr.Effects.Add(new BattleEffect(EffectCodeHp, 0, 0));
									aoeResults.Add(missTr);
									continue;
								}
								if (IsDragonSoulImmuneTarget(aoeSkill.SkillID, at.Participant.Pet.Element))
								{
									BattleTargetResult immuneTr = new BattleTargetResult();
									immuneTr.DstX = at.GridX;
									immuneTr.DstY = at.GridY;
									immuneTr.Hit = 1;
									immuneTr.AtkType = 0;
									immuneTr.Effects.Add(new BattleEffect(EffectCodeHp, 0, 1));
									aoeResults.Add(immuneTr);
									continue;
								}
								bool petWasAlive = at.Participant.Pet.CurHP > 0;
								double petDmgRed = EquipmentPassiveHelper.GetPetDamageReduction(at.Participant.Pet, aoeMagic, aoeElem, aoeRanged);
								bool ignoreAoeShield = (aoeSkill.SkillID == 15166);
								bool petGaia = !ignoreAoeShield && at.Participant.PetStatus.HasGaiaGuard();
								bool petGiant = !ignoreAoeShield && at.Participant.PetStatus.HasGiantGuard();
								bool petShield = !ignoreAoeShield && !petGaia && at.Participant.PetShieldTurns > 0;
								double petComboMult = mobAoeWarCryMult * GetStatusComboDamageMultiplier(aoeSkill.SkillID, at.Participant.PetStatus);
								bool aoeCritPet;
								int dmg = CalcOfficialDamageInternal(atkStat, at.Participant.Pet.FullDef, at.Participant.Pet.FullMdef, true, aoeElem, at.Participant.Pet.Element, at.Participant.PetDefending, aoeSkillPower, petComboMult, aoeAreaTargetCount, aoeSkill.SkillID, petShield, RebornJob.none, RebornJob.none, aoeMagic, 0.0, 1.0, 0.0, petDmgRed, mobAtkDebuffed, at.Participant.PetStatus.HasDefDebuff(), 0, out aoeCritPet);
								if (mobShrunk) dmg = Math.Max(1, (int)Math.Round((double)dmg * 0.70));
								if (at.Participant.PetStatus.IsShrunk()) dmg = Math.Max(1, (int)Math.Round((double)dmg * 1.30));
								if (at.Participant.PetStatus.IsCursed()) dmg = Math.Max(1, (int)Math.Round((double)dmg * 1.50));
								if (petGaia) dmg = Math.Max(1, (int)Math.Round((double)dmg * 0.50));
								if (petGiant) dmg = Math.Max(1, (int)Math.Round((double)dmg * 0.70));
								dmg = ApplyFatalStrikeExecute(session, aoeSkill.SkillID, at.Participant.Pet.CurHP, at.Participant.Pet.FullHP, false, dmg);
								if (mobDamageToOne) dmg = 1;
								at.Participant.Pet.CurHP = Math.Max(0, at.Participant.Pet.CurHP - dmg);
								if (dmg > 0)
								{
									RemoveStatusAndSyncVisual(session, at.Participant.PetStatus, at.GridX, at.GridY, BattleStatusType.Sleep);
									at.Participant.PetStatus.ClearInvisible();
								}
								BattleTargetResult tr = new BattleTargetResult();
								tr.DstX = at.GridX;
								tr.DstY = at.GridY;
								tr.Hit = 1;
								tr.AtkType = 0;
								tr.Effects.Add(new BattleEffect(EffectCodeHp, (uint)dmg, 1));
								if (at.Participant.Pet.CurHP > 0 && SkillDatLoader.IsDamageWithStunSkill(aoeSkill.SkillID))
								{
									double petAntiSeal = EquipmentPassiveHelper.GetPetAntiSealChance(at.Participant.Pet);
									TryApplyOnHitStun(session, aoeSkill.SkillID, at.Participant.PetStatus, at.GridX, at.GridY, false, petAntiSeal, tr.Effects);
								}
								aoeResults.Add(tr);
								if (at.Participant.Pet.CurHP <= 0 && petWasAlive)
								{
									if (aoeDeadPets == null) aoeDeadPets = new List<BattleParticipant>();
									aoeDeadPets.Add(at.Participant);
								}
							}
							else if (!at.IsPet && at.Participant.Player != null)
							{
								if (at.Participant.PlayerStatus.HasStealth() && aoeSkill.SkillID != 25067 && !IsSureHitSkill(aoeSkill.SkillID))
								{
									BattleTargetResult missTr = new BattleTargetResult();
									missTr.DstX = at.GridX;
									missTr.DstY = at.GridY;
									missTr.Hit = 0;
									missTr.AtkType = 0;
									missTr.Effects.Add(new BattleEffect(EffectCodeHp, 0, 0));
									aoeResults.Add(missTr);
									continue;
								}
								Player tp = at.Participant.Player;
								if (IsDragonSoulImmuneTarget(aoeSkill.SkillID, tp.Element))
								{
									BattleTargetResult immuneTr = new BattleTargetResult();
									immuneTr.DstX = at.GridX;
									immuneTr.DstY = at.GridY;
									immuneTr.Hit = 1;
									immuneTr.AtkType = 0;
									immuneTr.Effects.Add(new BattleEffect(EffectCodeHp, 0, 1));
									aoeResults.Add(immuneTr);
									continue;
								}
								double pDmgRed = EquipmentPassiveHelper.GetPlayerDamageReduction(tp, aoeMagic, aoeElem, aoeRanged);
								bool ignoreAoeShield = (aoeSkill.SkillID == 15166);
								bool pGaia = !ignoreAoeShield && at.Participant.PlayerStatus.HasGaiaGuard();
								bool pGiant = !ignoreAoeShield && at.Participant.PlayerStatus.HasGiantGuard();
								bool pShield = !ignoreAoeShield && !pGaia && at.Participant.ShieldTurns > 0;
								double pComboMult = mobAoeWarCryMult * GetStatusComboDamageMultiplier(aoeSkill.SkillID, at.Participant.PlayerStatus);
								bool aoeCritP;
								int dmg = CalcOfficialDamageInternal(atkStat, tp.FullDef, tp.FullMdef, true, aoeElem, tp.Element, at.Participant.Defending, aoeSkillPower, pComboMult, aoeAreaTargetCount, aoeSkill.SkillID, pShield, RebornJob.none, tp.Job, aoeMagic, 0.0, 1.0, 0.0, pDmgRed, mobAtkDebuffed, at.Participant.PlayerStatus.HasDefDebuff(), 0, out aoeCritP);
								if (mobShrunk) dmg = Math.Max(1, (int)Math.Round((double)dmg * 0.70));
								if (at.Participant.PlayerStatus.IsShrunk()) dmg = Math.Max(1, (int)Math.Round((double)dmg * 1.30));
								if (at.Participant.PlayerStatus.IsCursed()) dmg = Math.Max(1, (int)Math.Round((double)dmg * 1.50));
								if (pGaia) dmg = Math.Max(1, (int)Math.Round((double)dmg * 0.50));
								if (pGiant) dmg = Math.Max(1, (int)Math.Round((double)dmg * 0.70));
								dmg = ApplyFatalStrikeExecute(session, aoeSkill.SkillID, tp.CurHP, tp.FullHP, false, dmg);
								if (mobDamageToOne) dmg = 1;
								tp.CurHP = Math.Max(0, tp.CurHP - dmg);
								if (dmg > 0)
								{
									RemoveStatusAndSyncVisual(session, at.Participant.PlayerStatus, at.GridX, at.GridY, BattleStatusType.Sleep);
									at.Participant.PlayerStatus.ClearInvisible();
								}
								if (tp.CurHP <= 0) ClearStatusesAndSyncVisual(session, at.Participant.PlayerStatus, at.GridX, at.GridY, true, false);
								BattleTargetResult tr = new BattleTargetResult();
								tr.DstX = at.GridX;
								tr.DstY = at.GridY;
								tr.Hit = 1;
								tr.AtkType = 0;
								tr.Effects.Add(new BattleEffect(EffectCodeHp, (uint)dmg, 1));
								if (tp.CurHP > 0 && SkillDatLoader.IsDamageWithStunSkill(aoeSkill.SkillID))
								{
									double pAntiSeal = EquipmentPassiveHelper.GetPlayerAntiSealChance(tp);
									TryApplyOnHitStun(session, aoeSkill.SkillID, at.Participant.PlayerStatus, at.GridX, at.GridY, false, pAntiSeal, tr.Effects);
								}
								aoeResults.Add(tr);
							}
						}
						BroadcastMultiAction(session, mob.GridX, mob.GridY, aoeSkill.SkillID, aoeResults);
						for (int ti = 0; ti < maxAoeTargets; ti++)
						{
							AllyTarget at = playerTargets[ti];
							if (at.IsPet && at.Participant != null && at.Participant.Pet != null)
							{
								SyncBattleActorHp(session, at.Participant, true);
							}
							else if (!at.IsPet && at.Participant != null && at.Participant.Player != null)
							{
								SyncBattleActorHp(session, at.Participant, false);
							}
						}
						if (aoeDeadPets != null)
						{
							for (int di = 0; di < aoeDeadPets.Count; di++)
							{
								HandlePetDeathInBattle(session, aoeDeadPets[di], true);
							}
						}
						Log(string.Format("Mob {0} AI AoE skill={1} targets={2}", mob.ID, aoeSkill.SkillID, aoeResults.Count));
						return aoeSkill.SkillID;
					}
				}

				// Priority 4: Existing single-target status / attack skill roll
				if (NextRand(0, 100) < 35)
				{
					ushort cand = mob.SkillIDs[NextRand(0, mob.SkillIDs.Length)];
					SkillInfo msk = SkillDatLoader.Get(cand);
					if (!mobDustSealed && (cand == 25059 || SkillDatLoader.IsDustSealSkill(cand, msk)))
					{
						animSkill = cand;
						chosenStatusSkill = msk;
					}
					else if (!mobDustSealed && !SkillDatLoader.IsDamageWithStunSkill(cand) && msk != null && msk.StatusType != BattleStatusType.None &&
						(msk.EffectType == 3 || msk.EffectType == 5 || msk.EffectType == 13 || msk.EffectType == 15 || msk.Power <= 1.0))
					{
						animSkill = cand;
						chosenStatusSkill = msk;
					}
					else if (msk != null && (msk.EffectType == 1 || msk.EffectType == 2 || msk.EffectType == 3 || SkillDatLoader.IsDamageWithStunSkill(cand)))
					{
						animSkill = cand;
						chosenAttackSkill = msk;
						isMagic = IsMagicOffensiveAttack(cand, msk);
						if (msk.GetAffinity() != Affinity.Normal)
						{
							atkElem = msk.GetAffinity();
						}
						mult = 1.0;
					}
				}
			}

			// Filter visible single-target candidates (skip invisible units)
			List<AllyTarget> visibleTargets = new List<AllyTarget>();
			for (int i = 0; i < aliveParts.Count; i++)
			{
				BattleParticipant pt = aliveParts[i];
				if (pt.Player.CurHP > 0 && (!pt.PlayerStatus.IsInvisible() || animSkill == 25067 || animSkill == 25059 || IsSureHitSkill(animSkill)))
				{
					AllyTarget pAt = new AllyTarget();
					pAt.Participant = pt;
					pAt.IsPet = false;
					pAt.GridX = pt.GridX;
					pAt.GridY = pt.GridY;
					visibleTargets.Add(pAt);
				}
				if (pt.Pet != null && pt.Pet.CurHP > 0 && (!pt.PetStatus.IsInvisible() || animSkill == 25067 || animSkill == 25059 || IsSureHitSkill(animSkill)))
				{
					AllyTarget petAt = new AllyTarget();
					petAt.Participant = pt;
					petAt.IsPet = true;
					petAt.GridX = pt.PetGridX;
					petAt.GridY = pt.PetGridY;
					visibleTargets.Add(petAt);
				}
			}
			if (visibleTargets.Count == 0)
			{
				BroadcastSingleAction(session, mob.GridX, mob.GridY, mob.GridX, mob.GridY, animSkill, 0, 4, EffectCodeHp, 0, 0);
				Log(string.Format("Mob {0} skill={1} skipped single-target attack (all player-side targets invisible)", mob.ID, animSkill));
				return animSkill;
			}
			AllyTarget chosenTarget = visibleTargets[NextRand(0, visibleTargets.Count)];
			BattleParticipant targetPart = chosenTarget.Participant;
			bool hitPet = chosenTarget.IsPet;
			if (animSkill == 25059 || SkillDatLoader.IsDustSealSkill(animSkill, chosenStatusSkill))
			{
				BattleStatusState dstSt = hitPet ? targetPart.PetStatus : targetPart.PlayerStatus;
				byte dstX = hitPet ? targetPart.PetGridX : targetPart.GridX;
				byte dstY = hitPet ? targetPart.PetGridY : targetPart.GridY;
				if (animSkill == 25059)
				{
					bool wasInv = (dstSt != null) && dstSt.IsInvisible();
					if (dstSt != null) dstSt.ClearInvisible();
					BroadcastSingleAction(session, mob.GridX, mob.GridY, dstX, dstY, animSkill, 1, 4, EffectCodeHp, 0, 0);
					if (wasInv && dstSt != null && dstSt.FindActiveStatusInSlot(1) == BattleStatusType.None)
					{
						BroadcastBattleStatusVisualSlot(session, dstX, dstY, 1, 0);
					}
					return animSkill;
				}
				bool appliedDust = (dstSt != null) && dstSt.ApplyDustSeal(3);
				BroadcastSingleAction(session, mob.GridX, mob.GridY, dstX, dstY, animSkill, appliedDust ? (byte)1 : (byte)0, 4, EffectCodeHp, 0, 0);
				return animSkill;
			}
			if (chosenStatusSkill != null)
			{
				int turns = (chosenStatusSkill.StatusTurns > 0) ? (int)chosenStatusSkill.StatusTurns : 2;
				int targetWis = hitPet ? targetPart.Pet.Wis : targetPart.Player.Wis;
				RebornJob targetJob = hitPet ? RebornJob.none : targetPart.Player.Job;
				BattleStatusState targetStForStatus = hitPet ? targetPart.PetStatus : targetPart.PlayerStatus;
				bool applied = (targetStForStatus == null || !targetStForStatus.IsStatusImmune()) &&
					RollStatusSuccess(chosenStatusSkill, ResolveMobWis(session, mob), targetWis, RebornJob.none, targetJob);
				double antiSeal = hitPet
					? EquipmentPassiveHelper.GetPetAntiSealChance(targetPart.Pet)
					: EquipmentPassiveHelper.GetPlayerAntiSealChance(targetPart.Player);
				bool resistedByEquip = false;
				if (applied && chosenStatusSkill.StatusType == BattleStatusType.Sleep)
				{
					bool antiSleep = hitPet
						? EquipmentPassiveHelper.HasPetAntiSleep(targetPart.Pet)
						: EquipmentPassiveHelper.HasPlayerAntiSleep(targetPart.Player);
					if (antiSleep)
					{
						applied = false;
						resistedByEquip = true;
					}
				}
				if (applied && IsControlStatus(chosenStatusSkill.StatusType) && antiSeal > 0.0 && NextDouble() < antiSeal)
				{
					applied = false;
					resistedByEquip = true;
				}
				byte dstX = hitPet ? targetPart.PetGridX : targetPart.GridX;
				byte dstY = hitPet ? targetPart.PetGridY : targetPart.GridY;
				if (applied)
				{
					BattleStatusState appliedSt = hitPet ? targetPart.PetStatus : targetPart.PlayerStatus;
					appliedSt.Apply(chosenStatusSkill.StatusType, turns);
					ushort visualSkill = (animSkill != 0) ? animSkill : GetDefaultStatusVisualSkillId(chosenStatusSkill.StatusType);
					if (appliedSt.Has(chosenStatusSkill.StatusType)) appliedSt.SetVisualSkill(chosenStatusSkill.StatusType, visualSkill);
					BroadcastSingleAction(session, mob.GridX, mob.GridY, dstX, dstY, animSkill, 1, 4, GetStatusEffectCode(chosenStatusSkill.StatusType), (uint)turns, 0);
					if (appliedSt.Has(chosenStatusSkill.StatusType)) BroadcastBattleStatusVisual(session, dstX, dstY, chosenStatusSkill.StatusType, visualSkill);
				}
				else
				{
					BroadcastSingleAction(session, mob.GridX, mob.GridY, dstX, dstY, animSkill, 0, 4, EffectCodeHp, 0, 0);
				}
				Log(string.Format("Mob {0} status skill={1} type={2} hitPet={3} applied={4} antiSeal={5:0.##} resisted={6}", mob.ID, animSkill, chosenStatusSkill.StatusType, hitPet, applied, antiSeal, resistedByEquip));
				return animSkill;
			}

			// Check Guard (60031) interception for single-target attack
			byte origDstX = hitPet ? targetPart.PetGridX : targetPart.GridX;
			byte origDstY = hitPet ? targetPart.PetGridY : targetPart.GridY;
			BattleParticipant guardPart;
			bool guardIsPet;
			bool interceptedByGuard = FindGuarderForTile(session, origDstX, origDstY, out guardPart, out guardIsPet);
			if (interceptedByGuard && guardPart != null)
			{
				byte guardX = guardIsPet ? guardPart.PetGridX : guardPart.GridX;
				byte guardY = guardIsPet ? guardPart.PetGridY : guardPart.GridY;
				BroadcastSingleAction(session, guardX, guardY, origDstX, origDstY, 60031, 1, 2, EffectCodeHp, 0, 0);
				targetPart = guardPart;
				hitPet = guardIsPet;
			}

			double guardDamageMult = interceptedByGuard ? 0.70 : 1.0;
			double mobWarCryMult = mobStatus.HasWarCry() ? 3.0 : 1.0;
			double singleSkillPower = (chosenAttackSkill != null) ? CalcOfficialSkillPower(chosenAttackSkill, 1) : 0.0;
			bool singleRanged = IsRangedAttack(animSkill, SkillDatLoader.Get(animSkill)) && !IgnoresRangedDamageReduction(animSkill);
			bool ignoreSingleShield = (animSkill == 15166);
			if (hitPet)
			{
				if (IsDragonSoulImmuneTarget(animSkill, targetPart.Pet.Element))
				{
					BroadcastSingleAction(session, mob.GridX, mob.GridY, targetPart.PetGridX, targetPart.PetGridY, animSkill, 1, 0, 25, 0, 1);
					Log(string.Format("Mob {0} skill={1} dragon-soul immune vs pet elem={2}", mob.ID, animSkill, targetPart.Pet.Element));
					return animSkill;
				}
				int atkStat = (SkillDatLoader.IsDragonSoulSkill(animSkill) || animSkill == 25147) ? Math.Max(mob.FullAtk, mob.FullMatk) : (isMagic ? mob.FullMatk : mob.FullAtk);
				bool petWasAlive = targetPart.Pet.CurHP > 0;
				double petDmgRed = EquipmentPassiveHelper.GetPetDamageReduction(targetPart.Pet, isMagic, atkElem, singleRanged);
				bool petGaia = !ignoreSingleShield && targetPart.PetStatus.HasGaiaGuard();
				bool petGiant = !ignoreSingleShield && targetPart.PetStatus.HasGiantGuard();
				bool petShield = !ignoreSingleShield && !petGaia && targetPart.PetShieldTurns > 0;
				int effPetDef = (animSkill == 25147) ? (int)Math.Round((double)targetPart.Pet.FullDef * 0.60) : ((animSkill == 15222) ? (int)Math.Round((double)targetPart.Pet.FullDef * 0.70) : targetPart.Pet.FullDef);
				int effPetMdef = (animSkill == 25147) ? (int)Math.Round((double)targetPart.Pet.FullMdef * 0.60) : ((animSkill == 15222) ? (int)Math.Round((double)targetPart.Pet.FullMdef * 0.70) : targetPart.Pet.FullMdef);
				double petComboMult = mult * guardDamageMult * mobWarCryMult * GetStatusComboDamageMultiplier(animSkill, targetPart.PetStatus);
				bool mobCritPet;
				int dmg = CalcOfficialDamageInternal(atkStat, effPetDef, effPetMdef, true, atkElem, targetPart.Pet.Element, targetPart.PetDefending, singleSkillPower, petComboMult, 1, animSkill, petShield, RebornJob.none, RebornJob.none, isMagic, 0.0, 1.0, 0.0, petDmgRed, mobAtkDebuffed, targetPart.PetStatus.HasDefDebuff(), 0, out mobCritPet);
				if (mobShrunk) dmg = Math.Max(1, (int)Math.Round((double)dmg * 0.70));
				if (targetPart.PetStatus.IsShrunk()) dmg = Math.Max(1, (int)Math.Round((double)dmg * 1.30));
				if (targetPart.PetStatus.IsCursed()) dmg = Math.Max(1, (int)Math.Round((double)dmg * 1.50));
				if (petGaia) dmg = Math.Max(1, (int)Math.Round((double)dmg * 0.50));
				if (petGiant) dmg = Math.Max(1, (int)Math.Round((double)dmg * 0.70));
				dmg = ApplyFatalStrikeExecute(session, animSkill, targetPart.Pet.CurHP, targetPart.Pet.FullHP, false, dmg);
				if (mobDamageToOne) dmg = 1;
				if (isMagic && targetPart.PetStatus.HasMagicReflect())
				{
					int reflectCap = Math.Max(50, Math.Max(targetPart.Pet.FullAtk, targetPart.Pet.FullMatk) * 3 + (int)targetPart.Pet.Level * 20);
					int reflectDmg = Math.Max(1, Math.Min(dmg, reflectCap));
					mob.CurHP = Math.Max(0, mob.CurHP - reflectDmg);
					if (mob.CurHP <= 0) ClearStatusesAndSyncVisual(session, mobStatus, mob.GridX, mob.GridY, true, false);
					BroadcastSingleAction(session, mob.GridX, mob.GridY, targetPart.PetGridX, targetPart.PetGridY, animSkill, 0, 0, EffectCodeHp, 0, 0);
					BroadcastSingleAction(session, targetPart.PetGridX, targetPart.PetGridY, mob.GridX, mob.GridY, 15240, 1, 4, EffectCodeHp, (uint)reflectDmg, 1);
					SyncMobHp(session, mob);
					Log(string.Format("Mob {0} magic skill={1} reflected by pet -> reflectDmg={2} mobHP={3}/{4}", mob.ID, animSkill, reflectDmg, mob.CurHP, mob.MaxHP));
					return animSkill;
				}
				targetPart.Pet.CurHP = Math.Max(0, targetPart.Pet.CurHP - dmg);
				if (dmg > 0) RemoveStatusAndSyncVisual(session, targetPart.PetStatus, targetPart.PetGridX, targetPart.PetGridY, BattleStatusType.Sleep);
				BroadcastSingleAction(session, mob.GridX, mob.GridY, targetPart.PetGridX, targetPart.PetGridY, animSkill, 1, 0, 25, (uint)dmg, 1);
				SyncBattleActorHp(session, targetPart, true);
				if (targetPart.Pet.CurHP <= 0)
				{
					HandlePetDeathInBattle(session, targetPart, petWasAlive);
				}
				else
				{
					if (SkillDatLoader.IsDamageWithStunSkill(animSkill))
					{
						double petAntiSeal = EquipmentPassiveHelper.GetPetAntiSealChance(targetPart.Pet);
						TryApplyOnHitStun(session, animSkill, targetPart.PetStatus, targetPart.PetGridX, targetPart.PetGridY, false, petAntiSeal, null);
					}
					if (!isMagic)
					{
						TryTriggerDefenderCounter(session, mob, targetPart, true);
					}
				}
				Log(string.Format("Mob {0} skill={1} hit pet dmg={2} guarded={3} dmgRed={4:0.##} petHP={5}/{6}", mob.ID, animSkill, dmg, interceptedByGuard, petDmgRed, targetPart.Pet.CurHP, targetPart.Pet.FullHP));
			}
			else
			{
				Player tp = targetPart.Player;
				if (IsDragonSoulImmuneTarget(animSkill, tp.Element))
				{
					BroadcastSingleAction(session, mob.GridX, mob.GridY, targetPart.GridX, targetPart.GridY, animSkill, 1, 0, 25, 0, 1);
					Log(string.Format("Mob {0} skill={1} dragon-soul immune vs player {2} elem={3}", mob.ID, animSkill, tp.CharID, tp.Element));
					return animSkill;
				}
				int atkStat = (SkillDatLoader.IsDragonSoulSkill(animSkill) || animSkill == 25147) ? Math.Max(mob.FullAtk, mob.FullMatk) : (isMagic ? mob.FullMatk : mob.FullAtk);
				double pDmgRed = EquipmentPassiveHelper.GetPlayerDamageReduction(tp, isMagic, atkElem, singleRanged);
				bool pGaia = !ignoreSingleShield && targetPart.PlayerStatus.HasGaiaGuard();
				bool pGiant = !ignoreSingleShield && targetPart.PlayerStatus.HasGiantGuard();
				bool pShield = !ignoreSingleShield && !pGaia && targetPart.ShieldTurns > 0;
				int effPDef = (animSkill == 25147) ? (int)Math.Round((double)tp.FullDef * 0.60) : ((animSkill == 15222) ? (int)Math.Round((double)tp.FullDef * 0.70) : tp.FullDef);
				int effPMdef = (animSkill == 25147) ? (int)Math.Round((double)tp.FullMdef * 0.60) : ((animSkill == 15222) ? (int)Math.Round((double)tp.FullMdef * 0.70) : tp.FullMdef);
				double pComboMult = mult * guardDamageMult * mobWarCryMult * GetStatusComboDamageMultiplier(animSkill, targetPart.PlayerStatus);
				bool mobCritP;
				int dmg = CalcOfficialDamageInternal(atkStat, effPDef, effPMdef, true, atkElem, tp.Element, targetPart.Defending, singleSkillPower, pComboMult, 1, animSkill, pShield, RebornJob.none, tp.Job, isMagic, 0.0, 1.0, 0.0, pDmgRed, mobAtkDebuffed, targetPart.PlayerStatus.HasDefDebuff(), 0, out mobCritP);
				if (mobShrunk) dmg = Math.Max(1, (int)Math.Round((double)dmg * 0.70));
				if (targetPart.PlayerStatus.IsShrunk()) dmg = Math.Max(1, (int)Math.Round((double)dmg * 1.30));
				if (targetPart.PlayerStatus.IsCursed()) dmg = Math.Max(1, (int)Math.Round((double)dmg * 1.50));
				if (pGaia) dmg = Math.Max(1, (int)Math.Round((double)dmg * 0.50));
				if (pGiant) dmg = Math.Max(1, (int)Math.Round((double)dmg * 0.70));
				dmg = ApplyFatalStrikeExecute(session, animSkill, tp.CurHP, tp.FullHP, false, dmg);
				if (mobDamageToOne) dmg = 1;
				if (isMagic && targetPart.PlayerStatus.HasMagicReflect())
				{
					int reflectCap = Math.Max(50, Math.Max(tp.FullAtk, tp.FullMatk) * 3 + (int)tp.Level * 20);
					int reflectDmg = Math.Max(1, Math.Min(dmg, reflectCap));
					mob.CurHP = Math.Max(0, mob.CurHP - reflectDmg);
					if (mob.CurHP <= 0) ClearStatusesAndSyncVisual(session, mobStatus, mob.GridX, mob.GridY, true, false);
					BroadcastSingleAction(session, mob.GridX, mob.GridY, targetPart.GridX, targetPart.GridY, animSkill, 0, 0, EffectCodeHp, 0, 0);
					BroadcastSingleAction(session, targetPart.GridX, targetPart.GridY, mob.GridX, mob.GridY, 15240, 1, 4, EffectCodeHp, (uint)reflectDmg, 1);
					SyncMobHp(session, mob);
					Log(string.Format("Mob {0} magic skill={1} reflected by player {2} -> reflectDmg={3} mobHP={4}/{5}", mob.ID, animSkill, tp.CharID, reflectDmg, mob.CurHP, mob.MaxHP));
					return animSkill;
				}
				tp.CurHP = Math.Max(0, tp.CurHP - dmg);
				if (dmg > 0) RemoveStatusAndSyncVisual(session, targetPart.PlayerStatus, targetPart.GridX, targetPart.GridY, BattleStatusType.Sleep);
				if (tp.CurHP <= 0) ClearStatusesAndSyncVisual(session, targetPart.PlayerStatus, targetPart.GridX, targetPart.GridY, true, false);
				BroadcastSingleAction(session, mob.GridX, mob.GridY, targetPart.GridX, targetPart.GridY, animSkill, 1, 0, 25, (uint)dmg, 1);
				SyncBattleActorHp(session, targetPart, false);
				if (tp.CurHP > 0)
				{
					if (SkillDatLoader.IsDamageWithStunSkill(animSkill))
					{
						double pAntiSeal = EquipmentPassiveHelper.GetPlayerAntiSealChance(tp);
						TryApplyOnHitStun(session, animSkill, targetPart.PlayerStatus, targetPart.GridX, targetPart.GridY, false, pAntiSeal, null);
					}
					if (!isMagic)
					{
						TryTriggerDefenderCounter(session, mob, targetPart, false);
					}
				}
				Log(string.Format("Mob {0} skill={1} hit player {2} dmg={3} guarded={4} dmgRed={5:0.##} playerHP={6}/{7}", mob.ID, animSkill, tp.CharID, dmg, interceptedByGuard, pDmgRed, tp.CurHP, tp.FullHP));
			}
			return animSkill;
		}

		public static int CalcCaptureChance(int playerLevel, int targetLevel, int curHp, int maxHp, bool hasStatus)
		{
			return CalcCaptureChance(playerLevel, targetLevel, curHp, maxHp, hasStatus, 0);
		}

		public static int CalcCaptureChance(int playerLevel, int targetLevel, int curHp, int maxHp, bool hasStatus, int equipBonus)
		{
			return CalcCaptureChance(playerLevel, targetLevel, curHp, maxHp, hasStatus, equipBonus, 0);
		}

		public static int CalcCaptureChance(int playerLevel, int targetLevel, int curHp, int maxHp, bool hasStatus, int equipBonus, int levelRangeBonus)
		{
			int extraRange = (levelRangeBonus > 0) ? levelRangeBonus : 0;
			if (targetLevel > playerLevel + 5 + extraRange) return 0;
			int safeMaxHp = Math.Max(1, maxHp);
			double hpRatio = (double)curHp / (double)safeMaxHp;
			if (hpRatio < 0.0) hpRatio = 0.0;
			if (hpRatio > 1.0) hpRatio = 1.0;
			int lvDiff = Math.Max(-5, Math.Min(10, playerLevel - targetLevel));
			int chance = 30 + (int)Math.Round(55.0 * (1.0 - hpRatio)) + lvDiff * 2 + (hasStatus ? 15 : 0);
			int maxCap = (equipBonus > 0) ? 95 : 90;
			if (equipBonus > 0) chance += equipBonus;
			if (chance < 5) chance = 5;
			if (chance > maxCap) chance = maxCap;
			return chance;
		}

		public static int CalcFleeChance(int playerLevel, int playerSpd, int maxMobLevel, int maxMobSpd)
		{
			return CalcFleeChance(playerLevel, playerSpd, maxMobLevel, maxMobSpd, 0);
		}

		public static int CalcFleeChance(int playerLevel, int playerSpd, int maxMobLevel, int maxMobSpd, int equipBonus)
		{
			int safePlayerSpd = Math.Max(1, playerSpd);
			int safeMobSpd = Math.Max(1, maxMobSpd);
			int clampedLvDiff = Math.Max(-30, Math.Min(30, playerLevel - maxMobLevel));
			double spdRatio = (double)safePlayerSpd / (double)(safePlayerSpd + safeMobSpd);
			int chance = 60 + (int)Math.Round(clampedLvDiff * 0.5) + (int)Math.Round((spdRatio - 0.5) * 50.0);
			if (chance < 40) chance = 40;
			if (chance > 95) chance = 95;
			if (equipBonus > 0)
			{
				chance += equipBonus;
				if (chance > 100) chance = 100;
			}
			return chance;
		}

		public static bool IsTargetCapturable(object sessionObj, MobFighter target)
		{
			return IsTargetCapturable(sessionObj as BattleSession, target);
		}

		private static bool IsTargetCapturable(BattleSession session, MobFighter target)
		{
			if (session == null || target == null) return false;
			if (session.BattleType == eBattleType.quest || session.BattleType == eBattleType.pk || session.OnBattleFinished != null || session.BattleIsBoss)
			{
				return false;
			}
			if (IsBossMob(target)) return false;
			NpcInfo sessionInfo = null;
			if (session.MobNpcInfos != null)
			{
				session.MobNpcInfos.TryGetValue(target, out sessionInfo);
			}
			if (sessionInfo != null && !NpcDatLoader.IsCapturable(sessionInfo))
			{
				return false;
			}
			NpcInfo datInfo = NpcDatLoader.Get((ushort)target.ID);
			if (datInfo != null && !NpcDatLoader.IsCapturable(datInfo))
			{
				return false;
			}
			return true;
		}

		public static bool ExecutePlayerCaptureTurn(object sessionObj, Player p, object turnObj)
		{
			BattleSession session = sessionObj as BattleSession;
			PendingTurn turn = turnObj as PendingTurn;
			if (session == null || p == null || turn == null) return false;
			BattleParticipant part = FindParticipant(session, p.CharID);
			if (part == null)
			{
				part = new BattleParticipant();
				part.Player = p;
				part.GridX = session.PlayerGridX;
				part.GridY = session.PlayerGridY;
			}
			return ExecutePlayerCaptureTurn(session, part, turn);
		}

		private static bool ExecutePlayerCaptureTurn(BattleSession session, BattleParticipant part, PendingTurn turn)
		{
			Player p = part.Player;
			MobFighter target = session.Mobs.FirstOrDefault(m => m.CurHP > 0 && m.GridX == turn.DstX && m.GridY == turn.DstY);
			if (target == null)
			{
				target = session.Mobs.FirstOrDefault(m => m.CurHP > 0);
			}
			if (target == null)
			{
				BroadcastSingleAction(session, part.GridX, part.GridY, part.GridX, part.GridY, 10009, 0, 0, 25, 0, 0);
				return false;
			}

			bool capturable = IsTargetCapturable(session, target);
			int captureLvBonus = EquipmentPassiveHelper.GetCaptureLevelRangeBonus(p);
			bool canCatch = capturable && (p.FreePetSlots > 0) && (target.Level <= p.Level + 5 + captureLvBonus);
			bool hasStatus = GetMobStatus(session, target).HasAny();
			int captureBonus = EquipmentPassiveHelper.GetCaptureChanceBonus(p);
			int catchChance = canCatch ? CalcCaptureChance(p.Level, target.Level, target.CurHP, target.MaxHP, hasStatus, captureBonus, captureLvBonus) : 0;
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
					caught.CurHP = caught.FullHP; // [NO-BATTLE-SYNC] newly captured pet init before AddPet
					caught.CurSP = caught.FullSP; // [NO-BATTLE-SYNC] newly captured pet init before AddPet
				}
				if (p.AddPet(caught, true))
				{
					target.CurHP = 0;
					BroadcastSingleAction(session, part.GridX, part.GridY, target.GridX, target.GridY, 10008, 1, 0, 25, 0, 0);
					SyncMobHp(session, target);
					Log(string.Format("Capture OK char={0} mob={1} slot={2}", p.CharID, target.ID, caught.Slot));
					return true;
				}
			}

			BroadcastSingleAction(session, part.GridX, part.GridY, target.GridX, target.GridY, 10009, 0, 0, 25, 0, 0);
			Log(string.Format("Capture FAIL char={0} mob={1} free={2} chance={3}", p.CharID, target.ID, p.FreePetSlots, catchChance));
			return false;
		}

		private static void ExecutePetTurn(BattleSession session, Player p, PetData pet, PendingTurn turn)
		{
			ExecuteParticipantPetTurn(session, EnsureParticipantForLegacy(session, p), pet, turn);
		}

		private const uint SkillExpGainPerCast = 50u;

		private static void AwardPlayerSkillExp(Player p, ushort skillId)
		{
			if (p == null || IsBuiltInBattleSkill(skillId))
			{
				return;
			}
			ushort unlocked;
			p.AddSkillExp(skillId, SkillExpGainPerCast, SkillDatLoader.CumulativeExpForLevel, SkillDatLoader.GetMaxLevel, SkillDatLoader.GetUpgradeSkill, out unlocked);
		}

		private static void AwardPetSkillExp(Player owner, PetData pet, ushort skillId)
		{
			if (owner == null || pet == null || IsBuiltInBattleSkill(skillId))
			{
				return;
			}
			owner.AddPetSkillExp(
				pet.Slot,
				skillId,
				SkillExpGainPerCast,
				SkillDatLoader.CumulativeExpForLevel,
				SkillDatLoader.GetMaxLevel,
				true);
		}

		private static void ExecuteParticipantPetTurn(BattleSession session, BattleParticipant part, PetData pet, PendingTurn turn)
		{
			Player p = part.Player;
			if (turn.IsItemUse)
			{
				ExecuteParticipantItemTurn(session, part, turn);
				return;
			}

			bool isFlee = (turn.SkillId == 18001 || turn.SkillId == 60041);
			if (isFlee)
			{
				TryExecuteParticipantFlee(session, part, true, turn.SkillId);
				return;
			}

			bool isDefend = (turn.SkillId == 60021 || turn.SkillId == 60029 || turn.SkillId == 17001 || turn.SkillId == 17003);
			if (isDefend)
			{
				BroadcastSingleAction(session, part.PetGridX, part.PetGridY, part.PetGridX, part.PetGridY, turn.SkillId, 1, 1, 25, 0, 0);
				return;
			}
			if (turn.SkillId == 60031)
			{
				part.PetGuarding = true;
				part.PetGuardTargetGridX = turn.DstX;
				part.PetGuardTargetGridY = turn.DstY;
				BroadcastSingleAction(session, part.PetGridX, part.PetGridY, turn.DstX, turn.DstY, 60031, 1, 2, EffectCodeHp, 0, 0);
				Log(string.Format("Pet guard char={0} pet={1} target=({2},{3})", p.CharID, pet.NpcID, turn.DstX, turn.DstY));
				return;
			}

			ushort skillId = turn.SkillId;
			SkillInfo sk = SkillDatLoader.Get(skillId);
			if (part.PetStatus.IsSealed() && sk != null && sk.IsMagicOrSpellSkill())
			{
				ushort petFallbackSkill = ResolvePetBasicAttackSkill(pet);
				Log(string.Format("Pet sealed char={0} pet={1} blockedSkill={2} -> {3}", p.CharID, pet.NpcID, skillId, petFallbackSkill));
				skillId = petFallbackSkill;
				sk = SkillDatLoader.Get(skillId);
			}
			else if (part.PetStatus.IsDustSealed() && SkillDatLoader.IsDustSealBlockedSkill(skillId, sk))
			{
				ushort petFallbackSkill = ResolvePetBasicAttackSkill(pet);
				Log(string.Format("Pet dust-sealed char={0} pet={1} blockedSkill={2} -> {3}", p.CharID, pet.NpcID, skillId, petFallbackSkill));
				skillId = petFallbackSkill;
				sk = SkillDatLoader.Get(skillId);
			}
			if (sk != null && sk.SpCost > 0)
			{
				if (pet.CurSP < sk.SpCost)
				{
					skillId = ResolvePetBasicAttackSkill(pet);
					sk = SkillDatLoader.Get(skillId);
				}
				else
				{
					pet.CurSP -= sk.SpCost;
					SyncBattleActorSp(session, part, true);
				}
			}

			AwardPetSkillExp(p, pet, skillId);
			ushort animSkill = (skillId == 0) ? ResolvePetBasicAttackSkill(pet) : skillId;
			int petSkillLv = GetPetSkillLevel(pet, skillId);
			if (TryExecuteSpecialRebornOrGoddessSkill(session, part, true, turn.DstX, turn.DstY, animSkill, sk, pet.FullMatk, petSkillLv, RebornJob.none, "Pet " + pet.NpcID))
			{
				return;
			}
			if (sk != null && sk.IsReviveSkill())
			{
				ExecuteReviveSkill(session, part.PetGridX, part.PetGridY, turn.DstX, turn.DstY, animSkill, sk, petSkillLv, "Pet " + pet.NpcID);
				return;
			}
			if (sk != null && sk.EffectType == 4)
			{
				ExecuteAllyShieldSkillCore(session, part, true, turn.DstX, turn.DstY, animSkill, sk, petSkillLv, "Pet " + pet.NpcID);
				return;
			}
			if (sk != null && sk.IsCureSkill())
			{
				ExecuteAllyCureSkillCore(session, part, true, turn.DstX, turn.DstY, animSkill, sk, petSkillLv, "Pet " + pet.NpcID);
				return;
			}
			if (animSkill == 25059 || (sk != null && SkillDatLoader.IsDispelWallSkill(sk)))
			{
				ExecuteDispelWallSkillCore(session, part, true, turn.DstX, turn.DstY, animSkill, sk, petSkillLv, "Pet " + pet.NpcID);
				return;
			}
			BattleDebuffKind petDebuffKind = (sk != null) ? SkillDatLoader.GetDebuffKind(sk) : BattleDebuffKind.None;
			if (petDebuffKind != BattleDebuffKind.None)
			{
				ExecuteDebuffSkillOnMobsCore(session, part.PetGridX, part.PetGridY, turn.DstX, turn.DstY, animSkill, sk, petSkillLv, petDebuffKind, "Pet " + pet.NpcID);
				return;
			}
			if (!SkillDatLoader.IsDamageWithStunSkill(animSkill) && sk != null && sk.StatusType != BattleStatusType.None &&
				(sk.EffectType == 3 || sk.EffectType == 5 || sk.EffectType == 13 || sk.EffectType == 15 || sk.Power <= 1.0))
			{
				ExecutePureStatusSkillOnMobsCore(session, part.PetGridX, part.PetGridY, turn.DstX, turn.DstY, animSkill, sk, petSkillLv, pet.Wis, "Pet " + pet.NpcID);
				return;
			}
			if (animSkill == 15239 || animSkill == 15226 || (sk != null && (sk.EffectType == 7 || sk.EffectType == 6)))
			{
				ExecuteAllyHealSkill(session, part, true, turn.DstX, turn.DstY, animSkill, sk, pet.FullMatk, petSkillLv, RebornJob.none, "Pet " + pet.NpcID);
				return;
			}
			if (animSkill == 25316 || animSkill == 25344 || (sk != null && (sk.EffectType == 19 || sk.EffectType == 12 || sk.EffectType == 13)))
			{
				ExecuteAllyBuffSkillCore(session, part, true, turn.DstX, turn.DstY, animSkill, sk, petSkillLv, "Pet " + pet.NpcID);
				return;
			}
			part.PetStatus.ClearInvisible();
			AttackEquipPassives petEp;
			ushort petWeaponId;
			double petAtkMult;
			int petFlatBowDmg;
			bool petWeaponUndamaged;
			ResolveActorCombatModifiers(part, true, sk, animSkill, 1.0, out petEp, out petWeaponId, out petAtkMult, out petFlatBowDmg, out petWeaponUndamaged);
			// PetData.FullAtk / FullMatk already include Friendship Brooch bonus; avoid double-multiplying.
			int effPetAtk = pet.FullAtk;
			int effPetMatk = pet.FullMatk;
			string petLogTag = (petEp.FriendshipBroochBonusPct > 0) ? ("Pet " + pet.NpcID + "[Brooch+" + petEp.FriendshipBroochBonusPct + "%]") : ("Pet " + pet.NpcID);
			ComboActionBlock block = BuildOffensiveAttackBlockExtended(
				session, part.PetGridX, part.PetGridY, turn.DstX, turn.DstY, animSkill,
				effPetAtk, effPetMatk, pet.Element, sk, petSkillLv, petAtkMult, null, petLogTag, RebornJob.none,
				petEp.CritChance, petEp.CritMult, petEp.LowHpBonus, pet.Wis, part.PetStatus.HasAtkDebuff(), part.PetStatus.HasDamageToOne(), petEp.SpDrainWeaponRatio,
				petWeaponId, petFlatBowDmg, petEp.ElementSetAffinity, part.PetStatus.IsShrunk(), petWeaponUndamaged);
			if (block != null)
			{
				if (petEp.SpDrainWeaponRatio > 0.0 && EquipmentPassiveHelper.ConsumePetSpDrainWeaponDurability(pet, EquipmentPassiveHelper.SpDrainWeaponAttackWear) && p != null)
				{
					p.SavePetsNow();
				}
				BroadcastMultiAction(session, block.SrcX, block.SrcY, block.SkillId, block.Targets);
				SyncAttackBlockMobStats(session, block);
				ApplyLifestealAndManasteal(session, part, true, sk, block);
				TryTriggerMobCounter(session, part, true, animSkill, sk, block);
			}
		}

		public static bool IsRangedBasicAttackSkill(ushort skillId)
		{
			return skillId == 10006 || skillId == 10007 || skillId == 10026 ||
				skillId == 10018 || skillId == 10019 || skillId == 10020 || skillId == 10027;
		}

		public static bool IsRangedWeaponBasicOrArrowRainSkill(ushort skillId)
		{
			return IsRangedBasicAttackSkill(skillId) || skillId == 11041;
		}

		private static bool IsRangedFixedDamageStatType(ushort statusType)
		{
			return statusType == 210 || statusType == 211 || statusType == 214 || statusType == 215 || statusType == 216;
		}

		public static bool IsRangedWeaponItem(ushort weaponItemId)
		{
			if (weaponItemId == 0) return false;
			ItemPriceInfo info = ItemDatLoader.Get(weaponItemId);
			return info != null && (info.Type == 4 || info.Type == 11);
		}

		public static int CalcRangedWeaponFixedDamage(ushort weaponItemId)
		{
			if (weaponItemId == 0) return 0;
			ItemPriceInfo info = ItemDatLoader.Get(weaponItemId);
			if (info == null || (info.Type != 4 && info.Type != 11))
			{
				return 0;
			}
			int maxRawStat = 0;
			if (IsRangedFixedDamageStatType(info.StatusType0) && info.StatusUp0 > 100)
			{
				int v0 = info.StatusUp0 - 100;
				if (v0 > maxRawStat) maxRawStat = v0;
			}
			if (IsRangedFixedDamageStatType(info.StatusType1) && info.StatusUp1 > 100)
			{
				int v1 = info.StatusUp1 - 100;
				if (v1 > maxRawStat) maxRawStat = v1;
			}
			return maxRawStat * 10;
		}

		private static ushort GetPlayerWeaponItemId(Player p)
		{
			if (p == null) return 0;
			Equip weapon = p[(byte)3];
			return (weapon != null) ? weapon.ItemID : (ushort)0;
		}

		private static ushort GetPetWeaponItemId(PetData pet)
		{
			if (pet == null || pet.EquipIds == null || pet.EquipIds.Length < 3) return 0;
			return pet.EquipIds[2];
		}

		private static bool IsPlayerWeaponUndamaged(Player p)
		{
			if (p == null) return false;
			Equip weapon = p[(byte)3];
			return weapon != null && weapon.ItemID != 0 && weapon.Damage < 100;
		}

		private static bool IsPetWeaponUndamaged(PetData pet)
		{
			if (pet == null || pet.EquipIds == null || pet.EquipIds.Length < 3 || pet.EquipIds[2] == 0) return false;
			if (pet.EquipDamages != null && pet.EquipDamages.Length >= 3 && pet.EquipDamages[2] >= 100) return false;
			return true;
		}

		private static int ResolveRangedFixedDamageForAttack(ushort weaponItemId, ushort animSkill, SkillInfo sk)
		{
			if (weaponItemId == 0) return 0;
			ushort effectiveSkill = (animSkill != 0) ? animSkill : ((sk != null) ? sk.SkillID : (ushort)0);
			if (!IsRangedWeaponBasicOrArrowRainSkill(effectiveSkill))
			{
				return 0;
			}
			return CalcRangedWeaponFixedDamage(weaponItemId);
		}

		public static bool IsRangedAttack(ushort skillId, SkillInfo sk)
		{
			if (IgnoresRangedDamageReduction(skillId) || (sk != null && IgnoresRangedDamageReduction(sk.SkillID))) return false;
			if (IsRangedBasicAttackSkill(skillId)) return true;
			if (sk != null && !string.IsNullOrEmpty(sk.Name))
			{
				string n = sk.Name;
				if (n.IndexOf("箭", StringComparison.Ordinal) >= 0 ||
					n.IndexOf("射擊", StringComparison.Ordinal) >= 0 ||
					n.IndexOf("狙擊", StringComparison.Ordinal) >= 0 ||
					n.IndexOf("弓", StringComparison.Ordinal) >= 0 ||
					n.IndexOf("槍", StringComparison.Ordinal) >= 0 ||
					n.IndexOf("彈", StringComparison.Ordinal) >= 0 ||
					n.IndexOf("炮", StringComparison.Ordinal) >= 0 ||
					n.IndexOf("砲", StringComparison.Ordinal) >= 0 ||
					n.IndexOf("飛鏢", StringComparison.Ordinal) >= 0)
				{
					return true;
				}
			}
			return false;
		}

		public static bool ShouldPetFleeOnLowAmity(PetData pet)
		{
			if (pet == null) return false;
			if (EquipmentPassiveHelper.HasPetNoFleeThread(pet)) return false;
			return pet.Amity <= 0;
		}

		public static void ResolveSkillDrainRatios(SkillInfo sk, out double hpDrainRatio, out double spDrainRatio)
		{
			hpDrainRatio = 0.0;
			spDrainRatio = 0.0;
			if (sk == null || string.IsNullOrEmpty(sk.Name)) return;
			string name = sk.Name;
			if (name.IndexOf("吸血", StringComparison.Ordinal) >= 0 ||
				name.IndexOf("嗜血", StringComparison.Ordinal) >= 0 ||
				name.IndexOf("吸魂", StringComparison.Ordinal) >= 0 ||
				name.IndexOf("生命汲取", StringComparison.Ordinal) >= 0)
			{
				hpDrainRatio = 0.30;
			}
			if (name.IndexOf("吸魔", StringComparison.Ordinal) >= 0 ||
				name.IndexOf("魔力汲取", StringComparison.Ordinal) >= 0 ||
				name.IndexOf("靈力吸取", StringComparison.Ordinal) >= 0 ||
				name.IndexOf("吸星", StringComparison.Ordinal) >= 0)
			{
				spDrainRatio = 0.20;
			}
		}

		private static int SumBlockHpDamage(ComboActionBlock block)
		{
			if (block == null || block.Targets == null) return 0;
			long total = 0L;
			for (int i = 0; i < block.Targets.Count; i++)
			{
				BattleTargetResult tr = block.Targets[i];
				if (tr == null || tr.Effects == null) continue;
				for (int j = 0; j < tr.Effects.Count; j++)
				{
					BattleEffect ef = tr.Effects[j];
					if (ef != null && ef.DmgType == EffectCodeHp && ef.Sign == 1)
					{
						total += (long)ef.Amount;
					}
				}
			}
			if (total > (long)int.MaxValue) return int.MaxValue;
			return (int)total;
		}

		private static void ApplyLifestealAndManasteal(BattleSession session, BattleParticipant part, bool isPet, SkillInfo sk, ComboActionBlock block)
		{
			if (session == null || part == null || block == null) return;
			int totalDmg = SumBlockHpDamage(block);
			if (totalDmg <= 0) return;
			double skHpRatio, skSpRatio;
			ResolveSkillDrainRatios(sk, out skHpRatio, out skSpRatio);
			double eqHpRatio = isPet
				? EquipmentPassiveHelper.GetPetLifestealRatio(part.Pet)
				: EquipmentPassiveHelper.GetPlayerLifestealRatio(part.Player);
			double eqSpRatio = isPet
				? EquipmentPassiveHelper.GetPetManastealRatio(part.Pet)
				: EquipmentPassiveHelper.GetPlayerManastealRatio(part.Player);
			double hpRatio = Math.Min(0.80, skHpRatio + eqHpRatio);
			double spRatio = Math.Min(0.80, skSpRatio + eqSpRatio);
			if (hpRatio <= 0.0 && spRatio <= 0.0) return;

			if (isPet)
			{
				PetData pet = part.Pet;
				if (pet == null || pet.CurHP <= 0) return;
				if (hpRatio > 0.0 && pet.CurHP < pet.FullHP)
				{
					int healHp = Math.Max(1, (int)Math.Round((double)totalDmg * hpRatio));
					pet.CurHP = Math.Min(pet.FullHP, pet.CurHP + healHp);
					SyncBattleActorHp(session, part, true);
				}
				if (spRatio > 0.0 && pet.CurSP < pet.FullSP)
				{
					int healSp = Math.Max(1, (int)Math.Round((double)totalDmg * spRatio));
					pet.CurSP = Math.Min(pet.FullSP, pet.CurSP + healSp);
					SyncBattleActorSp(session, part, true);
				}
			}
			else
			{
				Player p = part.Player;
				if (p == null || p.CurHP <= 0) return;
				if (hpRatio > 0.0 && p.CurHP < p.FullHP)
				{
					int healHp = Math.Max(1, (int)Math.Round((double)totalDmg * hpRatio));
					p.CurHP = Math.Min(p.FullHP, p.CurHP + healHp);
					SyncBattleActorHp(session, part, false);
				}
				if (spRatio > 0.0 && p.CurSP < p.FullSP)
				{
					int healSp = Math.Max(1, (int)Math.Round((double)totalDmg * spRatio));
					p.CurSP = Math.Min(p.FullSP, p.CurSP + healSp);
					SyncBattleActorSp(session, part, false);
				}
			}
		}

		private static bool FindGuarderForTile(BattleSession session, byte targetX, byte targetY, out BattleParticipant guardPart, out bool guardIsPet)
		{
			guardPart = null;
			guardIsPet = false;
			if (session == null || session.Participants == null) return false;
			for (int i = 0; i < session.Participants.Count; i++)
			{
				BattleParticipant pt = session.Participants[i];
				if (pt == null || pt.Fled || pt.Player == null || pt.Player.isDisconnected()) continue;
				if (pt.Guarding && pt.Player.CurHP > 0 && !pt.PlayerStatus.IsTurnSkipped() &&
					pt.GuardTargetGridX == targetX && pt.GuardTargetGridY == targetY &&
					!(pt.GridX == targetX && pt.GridY == targetY))
				{
					guardPart = pt;
					guardIsPet = false;
					return true;
				}
				if (pt.PetGuarding && pt.Pet != null && pt.Pet.CurHP > 0 && !pt.PetStatus.IsTurnSkipped() &&
					pt.PetGuardTargetGridX == targetX && pt.PetGuardTargetGridY == targetY &&
					!(pt.PetGridX == targetX && pt.PetGridY == targetY))
				{
					guardPart = pt;
					guardIsPet = true;
					return true;
				}
			}
			return false;
		}

		private static void TryTriggerDefenderCounter(BattleSession session, MobFighter attackerMob, BattleParticipant defenderPart, bool defenderIsPet)
		{
			if (session == null || attackerMob == null || attackerMob.CurHP <= 0 || defenderPart == null) return;
			BattleStatusState defStatus = defenderIsPet ? defenderPart.PetStatus : defenderPart.PlayerStatus;
			if (defStatus != null && defStatus.IsTurnSkipped()) return;
			double equipChance = defenderIsPet
				? EquipmentPassiveHelper.GetPetCounterChance(defenderPart.Pet)
				: EquipmentPassiveHelper.GetPlayerCounterChance(defenderPart.Player);
			double statusChance = (defStatus != null && defStatus.HasCounter())
				? (defStatus.CounterChance > 0.0 ? defStatus.CounterChance : 0.50)
				: 0.0;
			double chance = Math.Max(equipChance, statusChance);
			if (chance <= 0.0) return;
			if (chance < 1.0 && NextDouble() >= chance) return;

			byte srcX = defenderIsPet ? defenderPart.PetGridX : defenderPart.GridX;
			byte srcY = defenderIsPet ? defenderPart.PetGridY : defenderPart.GridY;
			ushort counterSkill = defenderIsPet
				? ResolvePetBasicAttackSkill(defenderPart.Pet)
				: ResolveWeaponBasicAttackSkill(defenderPart.Player);
			bool counterMagic = (counterSkill == 10004);
			int atkStat = defenderIsPet
				? GetEffectivePetAttackStat(defenderPart.Pet, counterMagic)
				: (counterMagic ? defenderPart.Player.FullMatk : defenderPart.Player.FullAtk);
			Affinity atkElem = defenderIsPet ? defenderPart.Pet.Element : defenderPart.Player.Element;
			RebornJob atkJob = defenderIsPet ? RebornJob.none : defenderPart.Player.Job;
			ushort counterWeaponId = defenderIsPet ? GetPetWeaponItemId(defenderPart.Pet) : GetPlayerWeaponItemId(defenderPart.Player);
			int counterRangedFixed = ResolveRangedFixedDamageForAttack(counterWeaponId, counterSkill, null);
			BattleStatusState mobStatus = GetMobStatus(session, attackerMob);
			bool isCrit;
			int dmg = CalcOfficialDamageInternal(
				atkStat, attackerMob.FullDef, attackerMob.FullMdef, true, atkElem, attackerMob.Element,
				false, 0.0, 1.0, 1, counterSkill, HasMobShield(session, attackerMob), atkJob, RebornJob.none, counterMagic,
				0.0, 1.0, 0.0, 0.0, defStatus != null && defStatus.HasAtkDebuff(), mobStatus.HasDefDebuff(), counterRangedFixed, out isCrit);
			attackerMob.CurHP = Math.Max(0, attackerMob.CurHP - dmg);
			if (dmg > 0) RemoveStatusAndSyncVisual(session, mobStatus, attackerMob.GridX, attackerMob.GridY, BattleStatusType.Sleep);
			if (attackerMob.CurHP <= 0) ClearStatusesAndSyncVisual(session, mobStatus, attackerMob.GridX, attackerMob.GridY, false, false);
			if (defenderIsPet)
			{
				if (EquipmentPassiveHelper.ConsumePetMudBodhisattvaOnCounter(defenderPart.Pet, EquipmentPassiveHelper.MudBodhisattvaCounterWear) && defenderPart.Player != null)
				{
					defenderPart.Player.SavePetsNow();
				}
			}
			else
			{
				EquipmentPassiveHelper.ConsumePlayerMudBodhisattvaOnCounter(defenderPart.Player, EquipmentPassiveHelper.MudBodhisattvaCounterWear);
			}
			BroadcastSingleAction(session, srcX, srcY, attackerMob.GridX, attackerMob.GridY, counterSkill, 1, 0, EffectCodeHp, (uint)dmg, 1);
			SyncMobHp(session, attackerMob);
			Log(string.Format("Counter defenderPet={0} skill={1} hit mob {2} dmg={3} mobHP={4}/{5}",
				defenderIsPet, counterSkill, attackerMob.ID, dmg, attackerMob.CurHP, attackerMob.MaxHP));
		}

		private static void TryTriggerMobCounter(BattleSession session, BattleParticipant attackerPart, bool attackerIsPet, ushort animSkill, SkillInfo sk, ComboActionBlock block)
		{
			if (session == null || attackerPart == null || block == null || block.Targets == null || block.Targets.Count != 1) return;
			if (IsMagicOffensiveSkill(sk) || IsRangedBasicAttackSkill(animSkill)) return;
			bool uncounterable = attackerIsPet
				? EquipmentPassiveHelper.HasPetUncounterableWeapon(attackerPart.Pet)
				: EquipmentPassiveHelper.HasUncounterableWeapon(attackerPart.Player);
			if (uncounterable) return;

			BattleTargetResult tr = block.Targets[0];
			if (tr == null) return;
			MobFighter targetMob = session.Mobs.FirstOrDefault(m => m.CurHP > 0 && m.GridX == tr.DstX && m.GridY == tr.DstY);
			if (targetMob == null) return;
			BattleStatusState mobStatus = GetMobStatus(session, targetMob);
			if (mobStatus == null || mobStatus.IsTurnSkipped() || !mobStatus.HasCounter()) return;
			double chance = (mobStatus.CounterChance > 0.0) ? mobStatus.CounterChance : 0.50;
			if (chance < 1.0 && NextDouble() >= chance) return;

			bool mobCrit;
			if (attackerIsPet)
			{
				if (attackerPart.Pet == null || attackerPart.Pet.CurHP <= 0) return;
				bool petWasAlive = attackerPart.Pet.CurHP > 0;
				double petDmgRed = EquipmentPassiveHelper.GetPetDamageReduction(attackerPart.Pet, false, targetMob.Element, false);
				int dmg = CalcOfficialDamageInternal(targetMob.FullAtk, attackerPart.Pet.FullDef, attackerPart.Pet.FullMdef, true, targetMob.Element, attackerPart.Pet.Element, attackerPart.PetDefending, 0.0, 1.0, 1, 10001, attackerPart.PetShieldTurns > 0, RebornJob.none, RebornJob.none, false, 0.0, 1.0, 0.0, petDmgRed, mobStatus.HasAtkDebuff(), attackerPart.PetStatus.HasDefDebuff(), 0, out mobCrit);
				if (mobStatus.HasDamageToOne()) dmg = 1;
				attackerPart.Pet.CurHP = Math.Max(0, attackerPart.Pet.CurHP - dmg);
				if (dmg > 0) RemoveStatusAndSyncVisual(session, attackerPart.PetStatus, attackerPart.PetGridX, attackerPart.PetGridY, BattleStatusType.Sleep);
				BroadcastSingleAction(session, targetMob.GridX, targetMob.GridY, attackerPart.PetGridX, attackerPart.PetGridY, 10001, 1, 0, EffectCodeHp, (uint)dmg, 1);
				SyncBattleActorHp(session, attackerPart, true);
				if (attackerPart.Pet.CurHP <= 0) HandlePetDeathInBattle(session, attackerPart, petWasAlive);
			}
			else
			{
				Player tp = attackerPart.Player;
				if (tp == null || tp.CurHP <= 0) return;
				double pDmgRed = EquipmentPassiveHelper.GetPlayerDamageReduction(tp, false, targetMob.Element, false);
				int dmg = CalcOfficialDamageInternal(targetMob.FullAtk, tp.FullDef, tp.FullMdef, true, targetMob.Element, tp.Element, attackerPart.Defending, 0.0, 1.0, 1, 10001, attackerPart.ShieldTurns > 0, RebornJob.none, tp.Job, false, 0.0, 1.0, 0.0, pDmgRed, mobStatus.HasAtkDebuff(), attackerPart.PlayerStatus.HasDefDebuff(), 0, out mobCrit);
				if (mobStatus.HasDamageToOne()) dmg = 1;
				tp.CurHP = Math.Max(0, tp.CurHP - dmg);
				if (dmg > 0) RemoveStatusAndSyncVisual(session, attackerPart.PlayerStatus, attackerPart.GridX, attackerPart.GridY, BattleStatusType.Sleep);
				if (tp.CurHP <= 0) ClearStatusesAndSyncVisual(session, attackerPart.PlayerStatus, attackerPart.GridX, attackerPart.GridY, false, false);
				BroadcastSingleAction(session, targetMob.GridX, targetMob.GridY, attackerPart.GridX, attackerPart.GridY, 10001, 1, 0, EffectCodeHp, (uint)dmg, 1);
				SyncBattleActorHp(session, attackerPart, false);
			}
		}

		public static int GetMobDropChancePct(Player p)
		{
			int baseChance = 45;
			if (EquipmentPassiveHelper.HasVacuumCleaner(p))
			{
				baseChance += EquipmentPassiveHelper.VacuumCleanerDropChanceBonus;
			}
			int robberyBonus = EquipmentPassiveHelper.GetRobberyMaskDropBonusPct(p);
			if (robberyBonus > 0)
			{
				baseChance += robberyBonus;
			}
			if (p != null && p.CharID > 0)
			{
				double cloverMult = MallBoxHelper.GetCloverDropMultiplier(p.CharID);
				if (cloverMult > 1.0)
				{
					baseChance = (int)Math.Round((double)baseChance * cloverMult);
				}
			}
			return (baseChance > 100) ? 100 : baseChance;
		}

		public static byte ApplyPostBattleEquipDurabilityWear(Player p, int chancePct = 20)
		{
			if (p == null || chancePct <= 0) return 0;
			if (chancePct < 100 && NextRand(0, 100) >= chancePct) return 0;
			List<byte> candidates = new List<byte>(6);
			for (byte slot = 1; slot <= 6; slot++)
			{
				Equip eq = p[slot];
				if (eq == null || eq.ItemID == 0 || eq.Damage >= 100) continue;
				if (EquipmentPassiveHelper.IsDurabilityExemptEquip(eq.ItemID)) continue;
				candidates.Add(slot);
			}
			if (candidates.Count == 0) return 0;
			byte chosenSlot = candidates[NextRand(0, candidates.Count)];
			Equip chosen = p[chosenSlot];
			byte prevDmg = chosen.Damage;
			byte nextDmg = (byte)Math.Min(100, (int)prevDmg + 1);
			if (nextDmg != prevDmg)
			{
				chosen.Damage = nextDmg;
				Action<uint, Player> dirtyCb = Player.OnPlayerDirty;
				if (dirtyCb != null && p.CharID > 0)
				{
					try { dirtyCb(p.CharID, p); } catch { }
				}
				Log(string.Format("PostBattleEquipWear char={0} slot={1} item={2} damage={3}->{4}",
					p.CharID, chosenSlot, chosen.ItemID, prevDmg, nextDmg));
				return chosenSlot;
			}
			return 0;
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

		private static void AppendMultiActionBlock(SendPacket pkt, byte srcX, byte srcY, ushort skillId, List<BattleTargetResult> targets)
		{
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
		}

		public static SendPacket BuildMultiActionPacket(byte srcX, byte srcY, ushort skillId, List<BattleTargetResult> targets)
		{
			SendPacket pkt = new SendPacket();
			pkt.Pack8(50);
			pkt.Pack8(1);
			AppendMultiActionBlock(pkt, srcX, srcY, skillId, targets);
			return pkt;
		}

		public static SendPacket BuildComboActionPacket(List<ComboActionBlock> blocks)
		{
			if (blocks == null || blocks.Count == 0)
			{
				return null;
			}
			SendPacket pkt = new SendPacket();
			pkt.Pack8(50);
			pkt.Pack8(1);
			for (int i = 0; i < blocks.Count; i++)
			{
				ComboActionBlock b = blocks[i];
				if (b != null)
				{
					AppendMultiActionBlock(pkt, b.SrcX, b.SrcY, b.SkillId, b.Targets);
				}
			}
			return pkt;
		}

		private static void SendMultiAction(Player p, byte srcX, byte srcY, ushort skillId, List<BattleTargetResult> targets)
		{
			if (p == null) return;
			p.Send(BuildAoePatternPacket(srcX, srcY, ResolveClientAoePattern(targets)));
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

		public static double GetOfficialAreaCoeff(int targetCount, ushort skillId)
		{
			if (skillId == 11041)
			{
				return 0.515;
			}
			if (targetCount <= 1) return 1.40;
			if (targetCount == 2) return 0.85;
			if (targetCount == 3 || targetCount == 4) return 0.60;
			if (targetCount == 5) return 0.50;
			return 0.45;
		}

		public const double SkillTierDamageBonusPerEffPower = 0.04;

		public static double CalcOfficialEffectiveSkillPower(SkillInfo sk)
		{
			if (sk == null || SkillDatLoader.IsBasicAttackSkill(sk.SkillID) || sk.SpCost == 0)
			{
				return 0.0;
			}
			if (SkillDatLoader.IsDragonSoulSkill(sk.SkillID))
			{
				return 13.5;
			}
			if (sk.SkillID == 25147)
			{
				return 15.0;
			}
			double scale = (sk.Scale > 0.0 && !double.IsNaN(sk.Scale) && !double.IsInfinity(sk.Scale)) ? sk.Scale : 1.0;
			double power = (sk.Power > 0.0 && !double.IsNaN(sk.Power) && !double.IsInfinity(sk.Power)) ? sk.Power : 0.0;
			double effPower = power * scale;
			if (sk.SkillID == 17011 && effPower < 12.55) effPower = 12.55;
			else if (sk.SkillID == 17019 && effPower < 14.90) effPower = 14.90;
			return effPower;
		}

		public static double CalcSkillTierDamageMultiplier(SkillInfo sk)
		{
			if (sk == null || SkillDatLoader.IsBasicAttackSkill(sk.SkillID) || sk.SpCost == 0 || sk.SkillID == 11041 || sk.SkillID == 15241)
			{
				return 1.0;
			}
			double effPower = CalcOfficialEffectiveSkillPower(sk);
			return (effPower <= 0.0) ? 1.0 : (1.0 + effPower * SkillTierDamageBonusPerEffPower);
		}

		public static double CalcOfficialSkillPower(SkillInfo sk, int skillLv)
		{
			if (sk == null || SkillDatLoader.IsBasicAttackSkill(sk.SkillID) || sk.SpCost == 0)
			{
				return 0.0;
			}
			int lvOffset = Math.Max(0, skillLv - 1);
			if (sk.SkillID == 11041)
			{
				return 24.0 + (double)lvOffset * 4.0;
			}
			double effPower = CalcOfficialEffectiveSkillPower(sk);
			return effPower * 18.0 * (1.0 + (double)lvOffset * 0.05);
		}

		public const double SkillLevelTotalDamageBonusPerLevel = 0.025;

		public static double CalcSkillLevelDamageMultiplier(SkillInfo sk, int skillLv)
		{
			if (sk == null || SkillDatLoader.IsBasicAttackSkill(sk.SkillID) || sk.SpCost == 0 || skillLv <= 1)
			{
				return 1.0;
			}
			return 1.0 + (double)(skillLv - 1) * SkillLevelTotalDamageBonusPerLevel;
		}

		public static double CalcSkillDamageMultiplier(SkillInfo sk, int skillLv)
		{
			return CalcSkillDamageMultiplier(sk, skillLv, 1);
		}

		public static double CalcSkillDamageMultiplier(SkillInfo sk, int skillLv, int actualTargetCount)
		{
			if (sk == null || sk.SpCost == 0)
			{
				return 1.0;
			}
			double scale = (sk.Scale > 0.0 && !double.IsNaN(sk.Scale) && !double.IsInfinity(sk.Scale)) ? sk.Scale : 1.0;
			double power = (sk.Power > 0.0 && !double.IsNaN(sk.Power) && !double.IsInfinity(sk.Power)) ? sk.Power : 0.0;
			double effPower = power * scale;
			double powerBonus = Math.Min(2.50, Math.Max(0.15, effPower * 0.11));
			double lvBonus = Math.Max(0, skillLv - 1) * 0.05;
			double mult = 1.0 + powerBonus + lvBonus;
			double areaRatio = GetOfficialAreaCoeff(actualTargetCount, sk.SkillID) / 1.40;
			return mult * areaRatio;
		}

		public static int CalcSkillDamage(int atk, int def, Affinity hitter, Affinity target, bool targetDefending, double skillMult, bool shieldActive)
		{
			return CalcSkillDamage(atk, def, hitter, target, targetDefending, skillMult, shieldActive, RebornJob.none, RebornJob.none, false);
		}

		public static int CalcSkillDamage(
			int atk,
			int def,
			Affinity hitter,
			Affinity target,
			bool targetDefending,
			double skillMult,
			bool shieldActive,
			RebornJob attackerJob,
			RebornJob targetJob,
			bool isMagic)
		{
			bool dummyCrit;
			return CalcSkillDamage(atk, def, hitter, target, targetDefending, skillMult, shieldActive, attackerJob, targetJob, isMagic, out dummyCrit);
		}

		public static int CalcSkillDamage(
			int atk,
			int def,
			Affinity hitter,
			Affinity target,
			bool targetDefending,
			double skillMult,
			bool shieldActive,
			RebornJob attackerJob,
			RebornJob targetJob,
			bool isMagic,
			out bool isCrit)
		{
			return CalcSkillDamage(
				atk, def, hitter, target, targetDefending, skillMult, shieldActive,
				attackerJob, targetJob, isMagic, 0.0, 1.0, 0.0, 0.0, out isCrit);
		}

		public static int CalcSkillDamage(
			int atk,
			int def,
			Affinity hitter,
			Affinity target,
			bool targetDefending,
			double skillMult,
			bool shieldActive,
			RebornJob attackerJob,
			RebornJob targetJob,
			bool isMagic,
			double weaponCritChance,
			double weaponCritMult,
			double lowHpBonus,
			double targetDmgReduce,
			out bool isCrit)
		{
			return CalcSkillDamageInternal(
				atk, def, hitter, target, targetDefending, skillMult, shieldActive,
				attackerJob, targetJob, isMagic, weaponCritChance, weaponCritMult,
				lowHpBonus, targetDmgReduce, false, false, out isCrit);
		}

		public static int CalcOfficialDamage(
			int atk,
			int targetDef,
			int targetMdef,
			Affinity hitter,
			Affinity target,
			bool targetDefending,
			double skillPower,
			double buffMult,
			int targetCount,
			ushort skillId,
			bool shieldActive,
			RebornJob attackerJob,
			RebornJob targetJob,
			bool isMagic,
			double weaponCritChance,
			double weaponCritMult,
			double lowHpBonus,
			double targetDmgReduce,
			bool attackerAtkDebuffed,
			bool targetDefDebuffed,
			int rangedFixedDamage,
			out bool isCrit)
		{
			return CalcOfficialDamageInternal(
				atk, targetDef, targetMdef, true, hitter, target, targetDefending,
				skillPower, buffMult, targetCount, skillId, shieldActive,
				attackerJob, targetJob, isMagic, weaponCritChance, weaponCritMult,
				lowHpBonus, targetDmgReduce, attackerAtkDebuffed, targetDefDebuffed,
				rangedFixedDamage, out isCrit);
		}

		private static int CalcSkillDamageInternal(
			int atk,
			int def,
			Affinity hitter,
			Affinity target,
			bool targetDefending,
			double skillMult,
			bool shieldActive,
			RebornJob attackerJob,
			RebornJob targetJob,
			bool isMagic,
			double weaponCritChance,
			double weaponCritMult,
			double lowHpBonus,
			double targetDmgReduce,
			bool attackerAtkDebuffed,
			bool targetDefDebuffed,
			out bool isCrit)
		{
			return CalcOfficialDamageInternal(
				atk, def, def, false, hitter, target, targetDefending,
				0.0, skillMult, 1, 0, shieldActive,
				attackerJob, targetJob, isMagic, weaponCritChance, weaponCritMult,
				lowHpBonus, targetDmgReduce, attackerAtkDebuffed, targetDefDebuffed,
				0, out isCrit);
		}

		private static int CalcOfficialDamageInternal(
			int atk,
			int targetDef,
			int targetMdef,
			bool hasSeparateMdef,
			Affinity hitter,
			Affinity target,
			bool targetDefending,
			double skillPower,
			double buffMult,
			int targetCount,
			ushort skillId,
			bool shieldActive,
			RebornJob attackerJob,
			RebornJob targetJob,
			bool isMagic,
			double weaponCritChance,
			double weaponCritMult,
			double lowHpBonus,
			double targetDmgReduce,
			bool attackerAtkDebuffed,
			bool targetDefDebuffed,
			int rangedFixedDamage,
			out bool isCrit)
		{
			return CalcOfficialDamageCore(
				atk, targetDef, targetMdef, hasSeparateMdef, hitter, target, targetDefending,
				skillPower, buffMult, targetCount, skillId, shieldActive, attackerJob, targetJob,
				isMagic, weaponCritChance, weaponCritMult, lowHpBonus, targetDmgReduce,
				attackerAtkDebuffed, targetDefDebuffed, rangedFixedDamage, false, out isCrit);
		}

		private static int CalcOfficialDamageCore(
			int atk,
			int targetDef,
			int targetMdef,
			bool hasSeparateMdef,
			Affinity hitter,
			Affinity target,
			bool targetDefending,
			double skillPower,
			double buffMult,
			int targetCount,
			ushort skillId,
			bool shieldActive,
			RebornJob attackerJob,
			RebornJob targetJob,
			bool isMagic,
			double weaponCritChance,
			double weaponCritMult,
			double lowHpBonus,
			double targetDmgReduce,
			bool attackerAtkDebuffed,
			bool targetDefDebuffed,
			int rangedFixedDamage,
			bool forceNoCrit,
			out bool isCrit)
		{
			isCrit = false;
			int safeAtk = Math.Max(0, atk);
			int safeDef = Math.Max(0, targetDef);
			int safeMdef = hasSeparateMdef ? Math.Max(0, targetMdef) : safeDef;
			int safeTargets = Math.Max(1, targetCount);
			double safeSkillPower = (double.IsNaN(skillPower) || double.IsInfinity(skillPower) || skillPower < 0.0) ? 0.0 : skillPower;
			double safeBuffMult = (double.IsNaN(buffMult) || double.IsInfinity(buffMult) || buffMult < 0.0) ? 0.0 : buffMult;
			double safeWeaponCrit = (double.IsNaN(weaponCritChance) || double.IsInfinity(weaponCritChance) || weaponCritChance < 0.0) ? 0.0 : weaponCritChance;
			double safeWeaponMult = (double.IsNaN(weaponCritMult) || double.IsInfinity(weaponCritMult) || weaponCritMult < 1.0) ? 1.0 : weaponCritMult;
			int safeRangedFixed = Math.Max(0, rangedFixedDamage);

			double areaCoeff = GetOfficialAreaCoeff(safeTargets, skillId);

			int effPhysDef = (hasSeparateMdef && targetJob == RebornJob.Priest)
				? (safeDef + (safeMdef / 2))
				: safeDef;
			int effDef;
			if (!isMagic)
			{
				effDef = effPhysDef;
			}
			else if (!hasSeparateMdef)
			{
				effDef = safeDef;
			}
			else if (safeTargets <= 1)
			{
				effDef = Math.Max(effPhysDef, safeMdef);
			}
			else
			{
				effDef = (effPhysDef + safeMdef) / 2;
			}
			if (targetDefDebuffed)
			{
				effDef = (int)Math.Round((double)effDef * 0.80);
			}

			double defReduction;
			if (skillId == 11041)
			{
				double arrowScaledAtk = (double)safeAtk * 0.515;
				double arrowDefCut = (double)effDef * 0.36;
				if (arrowScaledAtk >= arrowDefCut)
				{
					defReduction = arrowDefCut;
				}
				else
				{
					defReduction = arrowScaledAtk * 0.98 + (arrowDefCut - arrowScaledAtk) * 0.179;
				}
			}
			else if (safeTargets <= 1)
			{
				if (safeAtk >= effDef)
				{
					defReduction = (double)effDef * 0.98;
				}
				else
				{
					defReduction = (double)safeAtk * 0.98 + (double)(effDef - safeAtk) * 0.179;
				}
			}
			else
			{
				double defScale = areaCoeff / 1.40;
				double scaledAtk = (double)safeAtk * areaCoeff;
				double scaledDef = (double)effDef * defScale;
				if (scaledAtk >= scaledDef)
				{
					defReduction = scaledDef * 0.98;
				}
				else
				{
					defReduction = scaledAtk * 0.98 + (scaledDef - scaledAtk) * 0.179;
				}
			}

			double jobAtkMult = isMagic ? GetJobMagicDamageMultiplier(attackerJob) : GetJobPhysicalDamageMultiplier(attackerJob);
			if (attackerAtkDebuffed)
			{
				jobAtkMult *= 0.75;
			}
			double appliedCritMult = 1.0;
			if (!forceNoCrit && !isMagic)
			{
				double jobCrit = GetJobCritChance(attackerJob);
				double totalCrit = Math.Min(0.95, safeWeaponCrit + jobCrit);
				if (totalCrit > 0.0 && NextDouble() < totalCrit)
				{
					isCrit = true;
					appliedCritMult = (safeWeaponCrit > 0.0) ? safeWeaponMult : (GetJobCritDamageMultiplier(attackerJob) + Math.Max(0.0, safeWeaponMult - 1.0));
				}
			}
			else if (!forceNoCrit && safeWeaponCrit > 0.0)
			{
				double totalCrit = Math.Min(0.95, safeWeaponCrit);
				if (NextDouble() < totalCrit)
				{
					isCrit = true;
					appliedCritMult = safeWeaponMult;
				}
			}

			double elem = GetElementMultiplier(hitter, target);
			double defendMult = targetDefending ? 0.30 : 1.0;
			double coreBase = (double)safeAtk * areaCoeff + safeSkillPower - defReduction;
			if (coreBase < 0.0) coreBase = 0.0;
			double raw = coreBase * elem * defendMult * safeBuffMult * jobAtkMult + (double)safeRangedFixed;
			if (isCrit && appliedCritMult > 1.0)
			{
				raw *= appliedCritMult;
			}
			if (shieldActive)
			{
				raw *= 0.65;
			}
			double jobDefMult = GetJobDamageTakenMultiplier(targetJob, isMagic);
			raw *= jobDefMult;
			if (!double.IsNaN(lowHpBonus) && !double.IsInfinity(lowHpBonus) && lowHpBonus > 0.0)
			{
				raw *= (1.0 + Math.Min(EquipmentPassiveHelper.MaxLowHpDamageBonus, lowHpBonus));
			}
			if (!double.IsNaN(targetDmgReduce) && !double.IsInfinity(targetDmgReduce) && targetDmgReduce > 0.0)
			{
				raw *= (1.0 - Math.Min(EquipmentPassiveHelper.MaxDamageReduction, targetDmgReduce));
			}
			if (double.IsNaN(raw) || double.IsInfinity(raw))
			{
				return 1;
			}
			if (raw >= (double)int.MaxValue - 10.0)
			{
				return int.MaxValue;
			}
			int dmg = (int)Math.Round(raw) + NextRand(-5, 6);
			if (dmg < 1) dmg = 1;
			return dmg;
		}

		private static int CalcDamage(int atk, int def, Affinity hitter, Affinity target, bool targetDefending)
		{
			return CalcSkillDamage(atk, def, hitter, target, targetDefending, 1.0, false);
		}

		private static double GetElementMultiplier(Affinity h, Affinity t)
		{
			if (h == Affinity.Fire && t == Affinity.Wind) return 1.3;
			if (h == Affinity.Fire && t == Affinity.Water) return 0.7;
			if (h == Affinity.Water && t == Affinity.Fire) return 1.3;
			if (h == Affinity.Water && t == Affinity.Earth) return 0.7;
			if (h == Affinity.Earth && t == Affinity.Water) return 1.3;
			if (h == Affinity.Earth && t == Affinity.Wind) return 0.7;
			if (h == Affinity.Wind && t == Affinity.Earth) return 1.3;
			if (h == Affinity.Wind && t == Affinity.Fire) return 0.7;
			return 1.0;
		}

		private static PendingTurn BuildAutoPetTurn(BattleParticipant part, byte defaultMobX, byte defaultMobY)
		{
			PendingTurn autoPet = new PendingTurn();
			autoPet.ActorIndex = -1;
			autoPet.ParticipantIndex = part.Index;
			autoPet.DstX = defaultMobX;
			autoPet.DstY = defaultMobY;
			autoPet.SkillId = ResolvePetBasicAttackSkill(part.Pet);

			if (part.Pet != null && !part.PetStatus.IsSealed() && part.Pet.SkillIDs != null)
			{
				bool ownerLow = (part.Player != null && part.Player.CurHP > 0 && part.Player.CurHP * 2 < part.Player.FullHP);
				bool petLow = (part.Pet.CurHP > 0 && part.Pet.CurHP * 2 < part.Pet.FullHP);
				if (ownerLow || petLow)
				{
					for (int si = 0; si < part.Pet.SkillIDs.Length; si++)
					{
						ushort sid = part.Pet.SkillIDs[si];
						if (sid == 0) continue;
						SkillInfo psk = SkillDatLoader.Get(sid);
						if (psk != null && psk.EffectType == 7 && part.Pet.CurSP >= psk.SpCost)
						{
							autoPet.SkillId = sid;
							autoPet.DstX = ownerLow ? part.GridX : part.PetGridX;
							autoPet.DstY = ownerLow ? part.GridY : part.PetGridY;
							break;
						}
					}
				}
			}
			return autoPet;
		}

		public static void TickAll()
		{
			if (_sessions.IsEmpty) return;

			HashSet<BattleSession> seen = new HashSet<BattleSession>();
			DateTime now = DateTime.Now;
			foreach (KeyValuePair<uint, BattleSession> kv in _sessions.ToArray())
			{
				BattleSession session = kv.Value;
				if (!seen.Add(session)) continue;
				lock (session.Sync)
				{
					if (session.Ended)
					{
						continue;
					}
					if (!AnyParticipantAlive(session) && !session.PendingEnd && !session.WaitingForAnim)
					{
						FinishBattle(session, false, false);
					}
					else if (session.Mobs.Count > 0 && session.Mobs.All(m => m.CurHP <= 0) && !session.PendingEnd && !session.WaitingForAnim)
					{
						FinishBattle(session, true, false);
					}
					else if (session.WaitingForAnim && now >= session.AnimDeadline)
					{
						AdvanceAfterAnim(session);
					}
					else if (session.WaitingForAction && AllParticipantsReady(session))
					{
						session.WaitingForAction = false;
						ResolveRoundFromPending(session);
					}
					else if (session.WaitingForAction && now >= session.RoundDeadline)
					{
						// Auto-attack on turn timeout
						session.WaitingForAction = false;
						MobFighter first = session.Mobs.FirstOrDefault(m => m.CurHP > 0);
						byte tx = first != null ? first.GridX : (byte)1;
						byte ty = first != null ? first.GridY : (byte)2;
						for (int i = 0; i < session.Participants.Count; i++)
						{
							BattleParticipant part = session.Participants[i];
							if (part == null || part.Fled || part.Player == null || part.Player.isDisconnected()) continue;
							bool playerAlive = part.Player.CurHP > 0;
							bool petAlive = (part.Pet != null && part.Pet.CurHP > 0);
							if (!playerAlive && !petAlive) continue;
							if (playerAlive && part.PendingPlayerCmd == null)
							{
								PendingTurn autoP = new PendingTurn();
								autoP.ActorIndex = 0;
								autoP.ParticipantIndex = part.Index;
								autoP.DstX = tx;
								autoP.DstY = ty;
								autoP.SkillId = ResolveWeaponBasicAttackSkill(part.Player);
								part.PendingPlayerCmd = autoP;
							}
							if (petAlive && part.PendingPetCmd == null)
							{
								PendingTurn autoPet = BuildAutoPetTurn(part, tx, ty);
								part.PendingPetCmd = autoPet;
							}
						}
						ResolveRoundFromPending(session);
					}
				}
				InvokePendingFinishCallback(session);
			}
		}
	}
}
