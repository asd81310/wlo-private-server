using System;

namespace Game.Battle
{
	public interface Fighter
	{
		uint ID { get; }

		BattleRole BattlePosition { get; set; }

		eFighterType TypeofFighter { get; }

		FighterState BattleState { get; }

		ushort ClickID { get; set; }

		uint OwnerID { get; set; }

		byte Level { get; }

		byte GridX { get; set; }

		byte GridY { get; set; }

		bool ActionDone { get; }

		int CurHP { get; set; }

		int CurSP { get; set; }

		DateTime RdEndTime { set; }

		int MaxHP { get; }

		short MaxSP { get; }

		Affinity Element { get; }

		RebornJob Job { get; }

		bool Reborn { get; }

		int FullMatk { get; }

		int FullAtk { get; }

		int FullDef { get; }

		int FullMdef { get; }

		int FullSpd { get; }

		void OnNewBattle(BattleScene battle);
	}
}
