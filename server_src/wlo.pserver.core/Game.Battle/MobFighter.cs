using System;

namespace Game.Battle
{
	public class MobFighter : Fighter
	{
		public uint ID { get; private set; }
		public string Name { get; private set; }
		public BattleRole BattlePosition { get; set; }
		public eFighterType TypeofFighter { get { return eFighterType.Npc_Mob; } }
		public FighterState BattleState { get { return CurHP > 0 ? FighterState.Alive : FighterState.Dead; } }
		public ushort ClickID { get; set; }
		public uint OwnerID { get; set; }
		public byte Level { get; private set; }
		public byte GridX { get; set; }
		public byte GridY { get; set; }
		public bool ActionDone { get; set; }
		public int CurHP { get; set; }
		public int CurSP { get; set; }
		public DateTime RdEndTime { get; set; }
		public int MaxHP { get; private set; }
		public short MaxSP { get; private set; }
		public Affinity Element { get; private set; }
		public RebornJob Job { get { return RebornJob.none; } }
		public bool Reborn { get { return false; } }
		public int FullMatk { get; private set; }
		public int FullAtk { get; private set; }
		public int FullDef { get; private set; }
		public int FullMdef { get; private set; }
		public int FullSpd { get; private set; }
		public ushort[] SkillIDs { get; set; }
		public ushort[] DropItems { get; set; }

		public MobFighter(uint npcId, string name, byte level, int maxHp, int maxSp, ushort str, ushort con, ushort intel, ushort wis, ushort agi, byte elem)
		{
			ID = npcId;
			Name = name ?? "Mob";
			Level = level > 0 ? level : (byte)1;
			MaxHP = maxHp > 0 ? maxHp : (Level * 25 + 20);
			CurHP = MaxHP;
			MaxSP = (short)Math.Min(short.MaxValue, Math.Max(0, maxSp));
			CurSP = MaxSP;
			FullAtk = Math.Max(5, str * 2 + Level * 2);
			FullDef = Math.Max(3, con * 2 + Level);
			FullMatk = Math.Max(5, intel * 2 + Level * 2);
			FullMdef = Math.Max(3, wis * 2 + Level);
			FullSpd = Math.Max(2, agi * 2 + Level);
			Element = (elem >= 1 && elem <= 4) ? (Affinity)elem : Affinity.Normal;
			BattlePosition = BattleRole.Defending;
			SkillIDs = new ushort[0];
			DropItems = new ushort[0];
		}

		public void OnNewBattle(BattleScene battle)
		{
			ActionDone = false;
		}
	}
}
