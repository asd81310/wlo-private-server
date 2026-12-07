using System;
using System.Collections.Generic;
using System.Linq;
using Network;

namespace Game.Battle
{
	public class BattleScene
	{
		private readonly Battle _battleref;

		private readonly BattleRole role;

		private int round;

		private List<Fighter> fighterlist;

		public IReadOnlyList<Fighter> FighterList
		{
			get
			{
				return fighterlist;
			}
		}

		public int Total_Fighters
		{
			get
			{
				return fighterlist.Count;
			}
		}

		public int Total_Fighters_Alive
		{
			get
			{
				return fighterlist.Count((Fighter c) => c.CurHP > 0);
			}
		}

		public bool EveryoneReady
		{
			get
			{
				if (fighterlist.Count((Fighter c) => c.ActionDone) == fighterlist.Count)
				{
					return true;
				}
				return false;
			}
		}

		public event BattleRoundInfo onRoundStart;

		public event EventHandler onBattleOver;

		public BattleScene(BattleRole sideRole, Battle owner)
		{
			_battleref = owner;
			role = sideRole;
			round = 0;
			fighterlist = new List<Fighter>();
		}

		private bool AvailableSlot(bool IsPlayer, bool IsPet, bool IsMob, out byte[] location)
		{
			if (IsPlayer)
			{
				byte b = 0;
				byte b2 = 2;
				switch (role)
				{
				case BattleRole.Defending:
					b = 1;
					break;
				case BattleRole.Attacking:
					b = 4;
					break;
				}
				switch (fighterlist.Count)
				{
				case 1:
					b2++;
					break;
				case 2:
					b2--;
					break;
				case 3:
					b2 += 2;
					break;
				}
				location = new byte[2] { b, b2 };
				return HasFighter(location);
			}
			location = new byte[0];
			return false;
		}

		private bool HasFighter(byte[] location)
		{
			return false;
		}

		private bool HasFighter(byte[] location, out bool IsAlive)
		{
			IsAlive = false;
			return false;
		}

		public void OnNewRound()
		{
			if (this.onRoundStart != null)
			{
				BattleRole key = ((role == BattleRole.Attacking) ? BattleRole.Defending : BattleRole.Attacking);
				this.onRoundStart(fighterlist, _battleref[key].fighterlist);
			}
		}

		private bool OnNewFighter(Fighter src)
		{
			src.OnNewBattle(this);
			byte[] location;
			if (src.TypeofFighter == eFighterType.player && AvailableSlot(true, false, false, out location))
			{
				src.GridX = location[0];
				src.GridY = location[1];
				fighterlist.Add(src);
			}
			else if (src.TypeofFighter == eFighterType.Npc_Mob && AvailableSlot(false, false, true, out location))
			{
				src.GridX = location[0];
				src.GridY = location[1];
				fighterlist.Add(src);
			}
			return false;
		}

		private void FighterLeft(eBattleLeaveType exit, Fighter fighter)
		{
		}

		public void ProcessSocket(RecievePacket g)
		{
		}
	}
}
