using System;
using System.Collections.Generic;
using System.Linq;

namespace Game.Battle
{
	public class Battle
	{
		private readonly object mylock = new object();

		private bool blockupdt;

		private DateTime roundend_time;

		public Dictionary<byte, BattleScene> Side;

		public eBattleType TypeofBattle;

		public eBattleState BattleState;

		public eBattleRoundState RoundState;

		public ushort Background;

		public ushort battleID;

		public Fighter startedby;

		public ushort BattleID
		{
			get
			{
				return battleID;
			}
		}

		public BattleScene this[BattleRole key]
		{
			get
			{
				return Side[(byte)key];
			}
		}

		public int FighterCnt
		{
			get
			{
				return 0;
			}
		}

		public IEnumerable<IReadOnlyList<Fighter>> AllFighters
		{
			get
			{
				return from cell in Side.Values
					select cell.FighterList into list
					select (list);
			}
		}

		private bool AllReady
		{
			get
			{
				return Side[2].EveryoneReady && Side[5].EveryoneReady;
			}
		}

		public Battle(ushort BG, int BattleID)
		{
			Background = BG;
			Side = new Dictionary<byte, BattleScene>();
			Side.Add(2, new BattleScene(BattleRole.Defending, this));
			Side.Add(4, new BattleScene(BattleRole.Watching, this));
			Side.Add(5, new BattleScene(BattleRole.Attacking, this));
		}

		public void Process()
		{
			if (blockupdt)
			{
				return;
			}
			blockupdt = true;
			if (BattleState == eBattleState.Active)
			{
				if ((Side[2].Total_Fighters_Alive <= 0 || Side[5].Total_Fighters_Alive <= 0) && RoundState != eBattleRoundState.CalculatingState)
				{
					BattleState = eBattleState.Ended;
					EndBattle(eBattleLeaveType.BattleFinished);
					return;
				}
				if (AllReady && RoundState == eBattleRoundState.ReadyState)
				{
					RoundState = eBattleRoundState.EndedState;
				}
				else if (RoundState == eBattleRoundState.EndedState)
				{
					RoundState = eBattleRoundState.ReadyState;
				}
				else if (RoundState == eBattleRoundState.EndedState)
				{
					StartRound();
				}
				else if ((roundend_time < DateTime.Now && RoundState == eBattleRoundState.PrepState) || (AllReady && RoundState == eBattleRoundState.PrepState))
				{
					RoundState = eBattleRoundState.ReadyState;
				}
			}
			blockupdt = false;
		}

		public void StartRound()
		{
			RoundState = eBattleRoundState.PrepState;
			Side[2].OnNewRound();
			Side[5].OnNewRound();
		}

		public void PLayer_BattleAction(BattleAction data)
		{
		}

		public void StartBattle()
		{
			foreach (Player item in Side[2].FighterList.Where((Fighter c) => c is Player))
			{
			}
			foreach (Player item2 in Side[5].FighterList.Where((Fighter c) => c is Player))
			{
			}
			BattleState = eBattleState.Active;
		}

		public void EndBattle(eBattleLeaveType t)
		{
			BattleState = eBattleState.Ended;
		}

		public void onJoinBattle(Fighter f)
		{
		}

		public void onWatchBattle(Fighter f)
		{
		}

		public void RemFighter(eBattleLeaveType o, Fighter src)
		{
		}

		public void RemFighter(eBattleLeaveType o, uint ID)
		{
			RemFighter(o, FindFighter(ID));
		}

		public Fighter FindFighter(uint ID)
		{
			return null;
		}

		public Fighter FindFighter(byte x, byte y)
		{
			foreach (BattleScene item in Side.Values.ToList())
			{
				foreach (Fighter fighter in item.FighterList)
				{
					if (fighter.GridX == x && fighter.GridY == y)
					{
						return fighter;
					}
				}
			}
			return null;
		}

		private double GetAtkDamage(ushort atk_matk, ushort SkillPower, ushort Def_mdef, float elementCorr)
		{
			double num = 0.0;
			if (atk_matk >= Def_mdef)
			{
				num = Math.Round(((double)(int)atk_matk * (0.5 + new Random().NextDouble()) + (double)(int)SkillPower - (double)(int)Def_mdef * 0.98) * (double)elementCorr);
			}
			else if (atk_matk <= Def_mdef)
			{
				num = ((double)(int)atk_matk * (0.5 + new Random().NextDouble()) + (double)(int)SkillPower - (double)(int)Def_mdef * 0.98) * (double)elementCorr;
				if (num < 0.0)
				{
					num = 1.0;
				}
			}
			if (num < 0.0)
			{
				return Def_mdef / 3;
			}
			return num;
		}

		private double GetMatkDamage(int atk_matk, int SkillPower, int Def_mdef, float elementCorr)
		{
			double num = 0.0;
			if (atk_matk >= Def_mdef)
			{
				num = ((double)atk_matk * (1.0 + new Random().NextDouble()) + (double)SkillPower - (double)Def_mdef * 0.98) * (double)elementCorr;
			}
			else if (atk_matk <= Def_mdef)
			{
				num = ((double)atk_matk * (1.1 + new Random().NextDouble()) + (double)SkillPower - (double)Def_mdef * 1.3) * (double)elementCorr;
			}
			if (num < 0.0)
			{
				return Def_mdef / 3;
			}
			return num;
		}

		private double GetElementCorrection(Affinity hitter, Affinity target)
		{
			switch (hitter)
			{
			case Affinity.Fire:
				switch (target)
				{
				case Affinity.Normal:
					return 1.0;
				case Affinity.Fire:
					return 1.0;
				case Affinity.Earth:
					return 1.0;
				case Affinity.Water:
					return 0.6;
				case Affinity.Wind:
					return 1.5;
				}
				break;
			case Affinity.Earth:
				switch (target)
				{
				case Affinity.Normal:
					return 1.0;
				case Affinity.Fire:
					return 1.0;
				case Affinity.Earth:
					return 1.0;
				case Affinity.Water:
					return 1.7;
				case Affinity.Wind:
					return 0.6;
				}
				break;
			case Affinity.Water:
				switch (target)
				{
				case Affinity.Normal:
					return 1.0;
				case Affinity.Fire:
					return 1.7;
				case Affinity.Earth:
					return 0.6;
				case Affinity.Water:
					return 1.0;
				case Affinity.Wind:
					return 1.0;
				}
				break;
			case Affinity.Wind:
				switch (target)
				{
				case Affinity.Normal:
					return 1.0;
				case Affinity.Fire:
					return 0.4;
				case Affinity.Earth:
					return 1.7;
				case Affinity.Water:
					return 1.0;
				case Affinity.Wind:
					return 1.0;
				}
				break;
			case Affinity.Normal:
				switch (target)
				{
				case Affinity.Normal:
					return 1.0;
				case Affinity.Fire:
					return 1.3;
				case Affinity.Earth:
					return 1.3;
				case Affinity.Water:
					return 1.3;
				case Affinity.Wind:
					return 1.3;
				}
				break;
			}
			return 0.0;
		}

		private bool CanFlee(byte srclvel, byte dstlevl)
		{
			if (srclvel < dstlevl)
			{
				int num = dstlevl / 6;
				return Succuss_miss(75 - num, 100, 0.0);
			}
			return true;
		}

		private bool Apply_Crit(byte crit_perc)
		{
			return true;
		}

		private bool Succuss_miss(double pert, int outof, double bonus)
		{
			if ((double)new Random().Next(0, outof) + new Random().NextDouble() + bonus >= (double)outof - pert * 100.0 / (double)outof)
			{
				return true;
			}
			return false;
		}

		private void Send_11_5(Player target)
		{
			List<Fighter> list = new List<Fighter>();
		}

		public void Send_11_250(ushort background, List<Fighter> flist, Player target)
		{
		}

		private List<Fighter> AttackableTargets(List<byte[]> kl, BattleRole loc)
		{
			List<Fighter> list = new List<Fighter>();
			foreach (byte[] item in kl)
			{
				Fighter fighter = FindFighter(item[0], item[1]);
				if (fighter != null && fighter.BattlePosition == loc && fighter.BattleState != FighterState.Dead)
				{
					list.Add(fighter);
				}
			}
			if (list.Count == 0)
			{
			}
			return list;
		}

		private byte Atktype(EffectLayer q)
		{
			switch (q)
			{
			case EffectLayer.Physical:
			case EffectLayer.Magical:
			case EffectLayer.Seals1:
			case EffectLayer.Buffs1:
			case EffectLayer.Healing1:
			case EffectLayer.Defend:
			case EffectLayer.Flee:
				return 17;
			case EffectLayer.Mana:
				return 28;
			case EffectLayer.None:
				return 23;
			default:
				return 0;
			}
		}

		private byte DmgType(EffectLayer q)
		{
			switch (q)
			{
			case EffectLayer.Physical:
			case EffectLayer.Magical:
			case EffectLayer.Defend:
			case EffectLayer.Flee:
				return 25;
			default:
				return 0;
			}
		}

		private bool SucessRate(BattleAction t)
		{
			return false;
		}

		private bool inSpdRange(Fighter chk, List<Fighter> agst)
		{
			bool result = false;
			foreach (Fighter item in agst.Where((Fighter c) => c != chk))
			{
				if (item.FullSpd.CompareTo((ushort)(chk.FullSpd - 100)) >= 0 && chk.FullSpd.CompareTo((ushort)(item.FullSpd - 100)) >= 0)
				{
					result = true;
				}
			}
			return result;
		}
	}
}
