using System;
using System.Collections.Generic;
using System.Text;

namespace Game.Code
{
	public sealed class EquipSetBonusResult
	{
		// Flat panel stat bonuses
		public int MaxHp;
		public int MaxSp;
		public int Atk;
		public int Def;
		public int Matk;
		public int Mdef;
		public int Spd;

		// Job 5-piece set: double socketed gem / rainbow diamond stats on set pieces
		public bool DoubleSocketStats;

		// Combat bonuses
		public double DamageBonusPct;
		public double DamageReductionPct;
		public double FireDamageReductionPct;
		public double NormalElemDamageReductionPct;
		public double CritChanceBonus;
		public double CritDamageBonus;
		public double AntiSealBonus;
		public double CounterChanceBonus;
		public double LowHpDamageBonus;
		public int BowFlatDamageBonus;
		public double WeaponTypeBonusSwordGun;
		public double WeaponTypeBonusBladeClub;
		public double WeaponTypeBonusSpear;

		// Element 5-piece set affinity (+20% vs countered, x0.50 vs countering)
		public Affinity ElementSetAffinity;

		// Active set summaries for GM panel & diagnostics (e.g. "伏見稻荷 (6/6)")
		public List<string> ActiveSetSummaries;

		private HashSet<ushort> _doubleSocketItems;

		public EquipSetBonusResult()
		{
			ElementSetAffinity = Affinity.Normal;
			ActiveSetSummaries = new List<string>();
		}

		internal void AddDoubleSocketItems(ushort[] itemIds)
		{
			if (itemIds == null || itemIds.Length == 0) return;
			if (_doubleSocketItems == null)
			{
				_doubleSocketItems = new HashSet<ushort>();
			}
			for (int i = 0; i < itemIds.Length; i++)
			{
				_doubleSocketItems.Add(itemIds[i]);
			}
		}

		public bool IsDoubleSocketItem(ushort itemId)
		{
			if (!DoubleSocketStats || itemId == 0 || _doubleSocketItems == null) return false;
			return _doubleSocketItems.Contains(itemId);
		}
	}

	/// <summary>
	/// Full WLO equipment set bonus evaluator (symmetric for both Player and PetData).
	/// Strictly C# 5 compatible (/langversion:5) with zero circular dependencies.
	/// </summary>
	public static class EquipmentSetHelper
	{
		private sealed class TierEffect
		{
			public int RequiredPieces;
			public int MaxHp;
			public int MaxSp;
			public int Atk;
			public int Def;
			public int Matk;
			public int Mdef;
			public int Spd;
			public bool DoubleSocketStats;
			public Affinity ElementAffinity;
			public double DamageBonusPct;
			public double DamageReductionPct;
			public double FireDamageReductionPct;
			public double NormalElemDamageReductionPct;
			public double CritChanceBonus;
			public double CritDamageBonus;
			public double AntiSealBonus;
			public double CounterChanceBonus;
			public double LowHpDamageBonus;
			public int BowFlatDamageBonus;
			public double WeaponTypeBonusSwordGun;
			public double WeaponTypeBonusBladeClub;
			public double WeaponTypeBonusSpear;
			public string Label;
		}

		private sealed class SetDefinition
		{
			public string Name;
			public int MaxPieces;
			public bool CumulativeTiers;
			public ushort[] ItemIds;
			public TierEffect[] Tiers;
			public string CachedSummary;
		}

		private static readonly SetDefinition[] _sets;
		private static readonly Dictionary<ushort, int> _itemToSet;

		static EquipmentSetHelper()
		{
			List<SetDefinition> list = new List<SetDefinition>(48);

			// =========================================================================
			// A. 6 套轉職職業 5 件套（完整 5 件：DoubleSocketStats = true）
			// =========================================================================
			AddJobSet(list, "殺手套裝", new ushort[] { 10069, 21190, 22198, 23144, 24152 });
			AddJobSet(list, "武士套裝", new ushort[] { 11047, 21191, 22199, 23145, 24153 });
			AddJobSet(list, "騎士套裝", new ushort[] { 12063, 21192, 22200, 23146, 24154 });
			AddJobSet(list, "智者套裝", new ushort[] { 14061, 21193, 22201, 23147, 24155 });
			AddJobSet(list, "牧師套裝", new ushort[] { 14062, 21194, 22202, 23148, 24156 });
			AddJobSet(list, "先知套裝", new ushort[] { 14105, 21195, 22203, 23149, 24157 });

			// =========================================================================
			// B. 4 套元素 5 件套（任選 1 把武器 + 頭身手腳共 5 件：剋屬 +20% / 被剋 x0.50）
			// =========================================================================
			AddElementSet(list, "地系套裝", Affinity.Earth, "剋水+20%／被風剋x0.50", new ushort[] { 12506, 14124, 21225, 22224, 23156, 24169 });
			AddElementSet(list, "水系套裝", Affinity.Water, "剋火+20%／被地剋x0.50", new ushort[] { 11120, 14125, 21226, 22225, 23157, 24170 });
			AddElementSet(list, "火系套裝", Affinity.Fire, "剋風+20%／被水剋x0.50", new ushort[] { 12507, 14126, 21227, 22226, 23158, 24171 });
			AddElementSet(list, "風系套裝", Affinity.Wind, "剋地+20%／被火剋x0.50", new ushort[] { 10074, 14127, 21228, 22227, 23159, 24172 });

			// =========================================================================
			// C. 7 套經典固定件數套裝
			// =========================================================================
			list.Add(MakeSet("抗封印套裝", 5, false, new ushort[] { 14106, 21169, 22206, 23150, 24160 }, new TierEffect[]
			{
				new TierEffect { RequiredPieces = 5, AntiSealBonus = 0.50, Label = "抗封印+50%" }
			}));

			list.Add(MakeSet("聖誕馴鹿套裝", 4, false, new ushort[] { 21599, 21600, 22819, 22820, 23323, 23324, 24358, 24359 }, new TierEffect[]
			{
				new TierEffect { RequiredPieces = 4, MaxHp = 450, Label = "MaxHP+450" }
			}));

			list.Add(MakeSet("涼風套裝", 4, false, new ushort[] { 21376, 22609, 23223, 24273 }, new TierEffect[]
			{
				new TierEffect { RequiredPieces = 4, Spd = 100, Label = "SPD+100" }
			}));

			list.Add(MakeSet("新春萌虎套裝", 4, false, new ushort[] { 21609, 22824, 23327, 24368 }, new TierEffect[]
			{
				new TierEffect { RequiredPieces = 4, CritDamageBonus = 0.05, Label = "爆擊傷害+5%" }
			}));

			list.Add(MakeSet("奇運聖誕套裝", 3, false, new ushort[] { 21424, 22691, 24291 }, new TierEffect[]
			{
				new TierEffect { RequiredPieces = 3, CritDamageBonus = 0.10, Label = "爆擊傷害+10%" }
			}));

			list.Add(MakeSet("光明神使套裝", 2, false, new ushort[] { 21607, 22822 }, new TierEffect[]
			{
				new TierEffect { RequiredPieces = 2, CounterChanceBonus = 0.05, Label = "反擊率+5%" }
			}));

			list.Add(MakeSet("黑闇神使套裝", 2, false, new ushort[] { 21608, 22823 }, new TierEffect[]
			{
				new TierEffect { RequiredPieces = 2, CounterChanceBonus = 0.05, Label = "反擊率+5%" }
			}));

			// =========================================================================
			// D1. 同類數值遞增型（CumulativeTiers = false：依已穿件數取最高達標階梯值，不重複疊加）
			// =========================================================================
			list.Add(MakeSet("兔女郎", 6, false, new ushort[] { 13089, 13090, 21643, 22853, 23338, 24385, 25900 }, new TierEffect[]
			{
				new TierEffect { RequiredPieces = 2, BowFlatDamageBonus = 100, Label = "弓直傷+100" },
				new TierEffect { RequiredPieces = 3, BowFlatDamageBonus = 200, Label = "弓直傷+200" },
				new TierEffect { RequiredPieces = 4, BowFlatDamageBonus = 300, Label = "弓直傷+300" },
				new TierEffect { RequiredPieces = 5, BowFlatDamageBonus = 600, Label = "弓直傷+600" },
				new TierEffect { RequiredPieces = 6, BowFlatDamageBonus = 1000, Label = "弓直傷+1000" }
			}));

			list.Add(MakeSet("不滅", 6, false, new ushort[] { 10133, 10150, 21568, 22718, 23326, 24365, 25880 }, new TierEffect[]
			{
				new TierEffect { RequiredPieces = 2, LowHpDamageBonus = 0.01, Label = "低血增傷+1%" },
				new TierEffect { RequiredPieces = 3, LowHpDamageBonus = 0.02, Label = "低血增傷+2%" },
				new TierEffect { RequiredPieces = 4, LowHpDamageBonus = 0.04, Label = "低血增傷+4%" },
				new TierEffect { RequiredPieces = 5, LowHpDamageBonus = 0.06, Label = "低血增傷+6%" },
				new TierEffect { RequiredPieces = 6, LowHpDamageBonus = 0.10, Label = "低血增傷+10%" }
			}));

			list.Add(MakeSet("大正爛漫", 6, false, new ushort[] { 11238, 18096, 21657, 22862, 23341, 24391, 25912, 25913 }, new TierEffect[]
			{
				new TierEffect { RequiredPieces = 2, FireDamageReductionPct = 0.02, Label = "火減傷+2%" },
				new TierEffect { RequiredPieces = 3, FireDamageReductionPct = 0.04, Label = "火減傷+4%" },
				new TierEffect { RequiredPieces = 4, FireDamageReductionPct = 0.06, Label = "火減傷+6%" },
				new TierEffect { RequiredPieces = 5, FireDamageReductionPct = 0.09, Label = "火減傷+9%" },
				new TierEffect { RequiredPieces = 6, FireDamageReductionPct = 0.12, Label = "火減傷+12%" }
			}));

			list.Add(MakeSet("冥海", 6, false, new ushort[] { 14234, 21623, 22837, 23333, 24376, 25884 }, new TierEffect[]
			{
				new TierEffect { RequiredPieces = 2, DamageReductionPct = 0.01, Label = "減傷+1%" },
				new TierEffect { RequiredPieces = 3, DamageReductionPct = 0.02, Label = "減傷+2%" },
				new TierEffect { RequiredPieces = 4, DamageReductionPct = 0.03, Label = "減傷+3%" },
				new TierEffect { RequiredPieces = 5, DamageReductionPct = 0.05, Label = "減傷+5%" },
				new TierEffect { RequiredPieces = 6, DamageReductionPct = 0.08, Label = "減傷+8%" }
			}));

			list.Add(MakeSet("闇潮", 6, false, new ushort[] { 17080, 21622, 22836, 23332, 24375, 25883 }, new TierEffect[]
			{
				new TierEffect { RequiredPieces = 2, DamageReductionPct = 0.01, Label = "減傷+1%" },
				new TierEffect { RequiredPieces = 3, DamageReductionPct = 0.02, Label = "減傷+2%" },
				new TierEffect { RequiredPieces = 4, DamageReductionPct = 0.03, Label = "減傷+3%" },
				new TierEffect { RequiredPieces = 5, DamageReductionPct = 0.05, Label = "減傷+5%" },
				new TierEffect { RequiredPieces = 6, DamageReductionPct = 0.08, Label = "減傷+8%" }
			}));

			list.Add(MakeSet("武鬥俠侶", 5, false, new ushort[] { 10162, 18100, 21718, 22918, 23377, 24439 }, new TierEffect[]
			{
				new TierEffect { RequiredPieces = 2, WeaponTypeBonusBladeClub = 0.03, Label = "刀／棒槌增傷+3%" },
				new TierEffect { RequiredPieces = 3, WeaponTypeBonusBladeClub = 0.06, Label = "刀／棒槌增傷+6%" },
				new TierEffect { RequiredPieces = 4, WeaponTypeBonusBladeClub = 0.10, Label = "刀／棒槌增傷+10%" },
				new TierEffect { RequiredPieces = 5, WeaponTypeBonusBladeClub = 0.15, Label = "刀／棒槌增傷+15%" }
			}));

			list.Add(MakeSet("胡桃鉗", 4, false, new ushort[] { 10156, 10157, 21712, 22908, 24436 }, new TierEffect[]
			{
				new TierEffect { RequiredPieces = 2, WeaponTypeBonusSwordGun = 0.03, Label = "刀劍／火槍增傷+3%" },
				new TierEffect { RequiredPieces = 3, WeaponTypeBonusSwordGun = 0.07, Label = "刀劍／火槍增傷+7%" },
				new TierEffect { RequiredPieces = 4, WeaponTypeBonusSwordGun = 0.12, Label = "刀劍／火槍增傷+12%" }
			}));

			list.Add(MakeSet("絨雪", 5, false, new ushort[] { 21655, 22858, 23339, 24389, 25901 }, new TierEffect[]
			{
				new TierEffect { RequiredPieces = 2, WeaponTypeBonusSpear = 0.03, Label = "槍戟增傷+3%" },
				new TierEffect { RequiredPieces = 3, WeaponTypeBonusSpear = 0.06, Label = "槍戟增傷+6%" },
				new TierEffect { RequiredPieces = 4, WeaponTypeBonusSpear = 0.10, Label = "槍戟增傷+10%" },
				new TierEffect { RequiredPieces = 5, WeaponTypeBonusSpear = 0.15, Label = "槍戟增傷+15%" }
			}));

			list.Add(MakeSet("白虎", 4, false, new ushort[] { 21694, 22897, 23365, 24427 }, new TierEffect[]
			{
				new TierEffect { RequiredPieces = 2, NormalElemDamageReductionPct = 0.03, Label = "無屬減傷+3%" },
				new TierEffect { RequiredPieces = 3, NormalElemDamageReductionPct = 0.07, Label = "無屬減傷+7%" },
				new TierEffect { RequiredPieces = 4, NormalElemDamageReductionPct = 0.12, Label = "無屬減傷+12%" }
			}));

			// =========================================================================
			// D2. 多維階梯解鎖型（CumulativeTiers = true：達對應件數逐條啟用累加）
			// =========================================================================
			list.Add(MakeSet("伏見稻荷", 6, true, new ushort[] { 12186, 14254, 21690, 22896, 23364, 24425, 25946 }, new TierEffect[]
			{
				new TierEffect { RequiredPieces = 2, Def = 30, Mdef = 30, Label = "DEF+30, MDEF+30" },
				new TierEffect { RequiredPieces = 3, Atk = 20, Matk = 20, Label = "ATK+20, MATK+20" },
				new TierEffect { RequiredPieces = 4, AntiSealBonus = 0.05, Label = "抗封+5%" },
				new TierEffect { RequiredPieces = 5, DamageReductionPct = 0.05, Label = "減傷+5%" },
				new TierEffect { RequiredPieces = 6, DamageBonusPct = 0.05, Label = "增傷+5%" }
			}));

			list.Add(MakeSet("騎皇", 6, true, new ushort[] { 12190, 14261, 21725, 22928, 23388, 24446, 25980 }, new TierEffect[]
			{
				new TierEffect { RequiredPieces = 2, MaxHp = 300, MaxSp = 300, Label = "MaxHP+300, MaxSP+300" },
				new TierEffect { RequiredPieces = 3, DamageReductionPct = 0.05, Label = "減傷+5%" },
				new TierEffect { RequiredPieces = 4, DamageBonusPct = 0.05, Label = "增傷+5%" },
				new TierEffect { RequiredPieces = 5, CritDamageBonus = 0.05, Label = "爆傷+5%" },
				new TierEffect { RequiredPieces = 6, AntiSealBonus = 0.10, Label = "抗封+10%" }
			}));

			list.Add(MakeSet("處刑者", 5, true, new ushort[] { 11281, 12196, 21747, 22951, 23407, 24460 }, new TierEffect[]
			{
				new TierEffect { RequiredPieces = 2, MaxHp = 200, MaxSp = 200, Label = "MaxHP+200, MaxSP+200" },
				new TierEffect { RequiredPieces = 3, AntiSealBonus = 0.05, Label = "抗封+5%" },
				new TierEffect { RequiredPieces = 4, CritChanceBonus = 0.05, Label = "爆率+5%" },
				new TierEffect { RequiredPieces = 5, DamageBonusPct = 0.05, Label = "增傷+5%" }
			}));

			list.Add(MakeSet("白金護衛", 5, true, new ushort[] { 12184, 12185, 21682, 22890, 23360, 24417 }, new TierEffect[]
			{
				new TierEffect { RequiredPieces = 2, AntiSealBonus = 0.05, Label = "抗封+5%" },
				new TierEffect { RequiredPieces = 3, Def = 50, Mdef = 50, Label = "DEF+50, MDEF+50" },
				new TierEffect { RequiredPieces = 4, DamageReductionPct = 0.05, Label = "減傷+5%" },
				new TierEffect { RequiredPieces = 5, DamageBonusPct = 0.05, Label = "增傷+5%" }
			}));

			list.Add(MakeSet("風林火山", 5, true, new ushort[] { 12188, 14258, 21713, 22910, 23371, 24437 }, new TierEffect[]
			{
				new TierEffect { RequiredPieces = 2, MaxHp = 300, MaxSp = 300, Label = "MaxHP+300, MaxSP+300" },
				new TierEffect { RequiredPieces = 3, Atk = 40, Matk = 40, Label = "ATK+40, MATK+40" },
				new TierEffect { RequiredPieces = 4, DamageReductionPct = 0.05, Label = "減傷+5%" },
				new TierEffect { RequiredPieces = 5, DamageBonusPct = 0.05, Label = "增傷+5%" }
			}));

			list.Add(MakeSet("燎原", 5, true, new ushort[] { 12191, 19093, 21730, 22931, 23395, 24449 }, new TierEffect[]
			{
				new TierEffect { RequiredPieces = 2, MaxHp = 200, MaxSp = 200, Label = "MaxHP+200, MaxSP+200" },
				new TierEffect { RequiredPieces = 3, DamageReductionPct = 0.05, Label = "減傷+5%" },
				new TierEffect { RequiredPieces = 4, DamageBonusPct = 0.05, Label = "增傷+5%" },
				new TierEffect { RequiredPieces = 5, CritDamageBonus = 0.05, Label = "爆傷+5%" }
			}));

			list.Add(MakeSet("廚師之夢", 4, true, new ushort[] { 10163, 12189, 21719, 22920, 24441 }, new TierEffect[]
			{
				new TierEffect { RequiredPieces = 2, MaxSp = 200, Label = "MaxSP+200" },
				new TierEffect { RequiredPieces = 3, DamageBonusPct = 0.03, Label = "增傷+3%" },
				new TierEffect { RequiredPieces = 4, CritChanceBonus = 0.10, Label = "爆率+10%" }
			}));

			list.Add(MakeSet("可可", 4, true, new ushort[] { 12193, 14267, 21736, 22940, 24452 }, new TierEffect[]
			{
				new TierEffect { RequiredPieces = 2, Atk = 50, Matk = 50, Label = "ATK+50, MATK+50" },
				new TierEffect { RequiredPieces = 3, AntiSealBonus = 0.10, Label = "抗封+10%" },
				new TierEffect { RequiredPieces = 4, DamageReductionPct = 0.05, Label = "減傷+5%" }
			}));

			list.Add(MakeSet("貓又", 5, true, new ushort[] { 10147, 14247, 21658, 22863, 23342, 24392 }, new TierEffect[]
			{
				new TierEffect { RequiredPieces = 2, MaxHp = 250, Label = "MaxHP+250" },
				new TierEffect { RequiredPieces = 3, Atk = 30, Matk = 30, Label = "ATK+30, MATK+30" },
				new TierEffect { RequiredPieces = 4, AntiSealBonus = 0.10, Label = "抗封+10%" },
				new TierEffect { RequiredPieces = 5, DamageBonusPct = 0.05, Label = "增傷+5%" }
			}));

			list.Add(MakeSet("守魂", 5, true, new ushort[] { 10148, 10149, 21687, 22895, 23361, 24422 }, new TierEffect[]
			{
				new TierEffect { RequiredPieces = 2, MaxSp = 250, Spd = 20, Label = "MaxSP+250, SPD+20" },
				new TierEffect { RequiredPieces = 3, Atk = 30, Matk = 30, Label = "ATK+30, MATK+30" },
				new TierEffect { RequiredPieces = 4, AntiSealBonus = 0.05, Label = "抗封+5%" },
				new TierEffect { RequiredPieces = 5, DamageBonusPct = 0.05, Label = "增傷+5%" }
			}));

			list.Add(MakeSet("龍胤", 5, true, new ushort[] { 10166, 14260, 21723, 22926, 23387, 24445 }, new TierEffect[]
			{
				new TierEffect { RequiredPieces = 2, MaxHp = 250, Label = "MaxHP+250" },
				new TierEffect { RequiredPieces = 3, Def = 30, Mdef = 30, Label = "DEF+30, MDEF+30" },
				new TierEffect { RequiredPieces = 4, CritChanceBonus = 0.05, Label = "爆率+5%" },
				new TierEffect { RequiredPieces = 5, DamageBonusPct = 0.05, Label = "增傷+5%" }
			}));

			list.Add(MakeSet("魔法少女", 5, true, new ushort[] { 11266, 14259, 21722, 22925, 23382, 24444 }, new TierEffect[]
			{
				new TierEffect { RequiredPieces = 2, MaxSp = 250, Label = "MaxSP+250" },
				new TierEffect { RequiredPieces = 3, Atk = 40, Matk = 40, Label = "ATK+40, MATK+40" },
				new TierEffect { RequiredPieces = 4, CritDamageBonus = 0.05, Label = "爆傷+5%" },
				new TierEffect { RequiredPieces = 5, DamageBonusPct = 0.05, Label = "增傷+5%" }
			}));

			list.Add(MakeSet("忍霧", 5, true, new ushort[] { 11272, 14262, 21729, 22929, 23393, 24447 }, new TierEffect[]
			{
				new TierEffect { RequiredPieces = 2, Spd = 30, Label = "SPD+30" },
				new TierEffect { RequiredPieces = 3, Atk = 30, Matk = 30, Label = "ATK+30, MATK+30" },
				new TierEffect { RequiredPieces = 4, AntiSealBonus = 0.05, Label = "抗封+5%" },
				new TierEffect { RequiredPieces = 5, CritChanceBonus = 0.05, Label = "爆率+5%" }
			}));

			list.Add(MakeSet("白無垢", 3, true, new ushort[] { 21714, 21715, 22911, 22912, 24438 }, new TierEffect[]
			{
				new TierEffect { RequiredPieces = 2, AntiSealBonus = 0.05, Label = "抗封+5%" },
				new TierEffect { RequiredPieces = 3, MaxHp = 300, AntiSealBonus = 0.10, Label = "MaxHP+300, 抗封+10%" }
			}));

			list.Add(MakeSet("夏日熱潮", 4, true, new ushort[] { 12183, 17084, 21677, 22881, 24412 }, new TierEffect[]
			{
				new TierEffect { RequiredPieces = 2, Spd = 25, Label = "SPD+25" },
				new TierEffect { RequiredPieces = 3, AntiSealBonus = 0.05, Label = "抗封+5%" },
				new TierEffect { RequiredPieces = 4, CritChanceBonus = 0.05, DamageBonusPct = 0.03, Label = "爆率+5%, 增傷+3%" }
			}));

			list.Add(MakeSet("萬聖遊行", 4, true, new ushort[] { 17085, 19087, 21701, 22901, 24428 }, new TierEffect[]
			{
				new TierEffect { RequiredPieces = 2, MaxHp = 250, Label = "MaxHP+250" },
				new TierEffect { RequiredPieces = 3, Atk = 30, Matk = 30, Label = "ATK+30, MATK+30" },
				new TierEffect { RequiredPieces = 4, CritChanceBonus = 0.05, DamageBonusPct = 0.03, Label = "爆率+5%, 增傷+3%" }
			}));

			list.Add(MakeSet("高僧莫測", 4, true, new ushort[] { 14256, 14257, 21706, 22904, 24434 }, new TierEffect[]
			{
				new TierEffect { RequiredPieces = 2, Def = 30, Mdef = 30, Label = "DEF+30, MDEF+30" },
				new TierEffect { RequiredPieces = 3, AntiSealBonus = 0.10, Label = "抗封+10%" },
				new TierEffect { RequiredPieces = 4, DamageReductionPct = 0.05, DamageBonusPct = 0.03, Label = "減傷+5%, 增傷+3%" }
			}));

			_sets = list.ToArray();
			_itemToSet = new Dictionary<ushort, int>(280);
			for (int s = 0; s < _sets.Length; s++)
			{
				SetDefinition def = _sets[s];
				def.CachedSummary = BuildSetSummary(def);
				for (int i = 0; i < def.ItemIds.Length; i++)
				{
					_itemToSet[def.ItemIds[i]] = s;
				}
			}
		}

		public static int RegisteredSetCount
		{
			get { return _sets.Length; }
		}

		public static int RegisteredItemCount
		{
			get { return _itemToSet.Count; }
		}

		private static void AddJobSet(List<SetDefinition> list, string name, ushort[] itemIds)
		{
			list.Add(MakeSet(name, 5, false, itemIds, new TierEffect[]
			{
				new TierEffect { RequiredPieces = 5, DoubleSocketStats = true, Label = "鑲嵌寶石／彩鑽五圍加成翻倍" }
			}));
		}

		private static void AddElementSet(List<SetDefinition> list, string name, Affinity elem, string label, ushort[] itemIds)
		{
			list.Add(MakeSet(name, 5, false, itemIds, new TierEffect[]
			{
				new TierEffect { RequiredPieces = 5, ElementAffinity = elem, Label = label }
			}));
		}

		private static SetDefinition MakeSet(string name, int maxPieces, bool cumulativeTiers, ushort[] itemIds, TierEffect[] tiers)
		{
			SetDefinition def = new SetDefinition();
			def.Name = name;
			def.MaxPieces = maxPieces;
			def.CumulativeTiers = cumulativeTiers;
			def.ItemIds = itemIds;
			def.Tiers = tiers;
			return def;
		}

		private static string BuildSetSummary(SetDefinition def)
		{
			if (def == null) return "";
			StringBuilder sb = new StringBuilder();
			sb.Append("【套裝：");
			sb.Append(def.Name);
			sb.Append("】");
			if (def.Tiers != null)
			{
				for (int i = 0; i < def.Tiers.Length; i++)
				{
					if (i > 0) sb.Append("；");
					sb.Append(def.Tiers[i].RequiredPieces);
					sb.Append("件 ");
					sb.Append(def.Tiers[i].Label);
				}
			}
			return sb.ToString();
		}

		private static void ApplyTier(EquipSetBonusResult res, SetDefinition def, TierEffect tier)
		{
			res.MaxHp += tier.MaxHp;
			res.MaxSp += tier.MaxSp;
			res.Atk += tier.Atk;
			res.Def += tier.Def;
			res.Matk += tier.Matk;
			res.Mdef += tier.Mdef;
			res.Spd += tier.Spd;
			if (tier.DoubleSocketStats)
			{
				res.DoubleSocketStats = true;
				res.AddDoubleSocketItems(def.ItemIds);
			}
			if (tier.ElementAffinity != Affinity.Normal)
			{
				res.ElementSetAffinity = tier.ElementAffinity;
			}
			res.DamageBonusPct += tier.DamageBonusPct;
			res.DamageReductionPct += tier.DamageReductionPct;
			res.FireDamageReductionPct += tier.FireDamageReductionPct;
			res.NormalElemDamageReductionPct += tier.NormalElemDamageReductionPct;
			res.CritChanceBonus += tier.CritChanceBonus;
			res.CritDamageBonus += tier.CritDamageBonus;
			res.AntiSealBonus += tier.AntiSealBonus;
			res.CounterChanceBonus += tier.CounterChanceBonus;
			res.LowHpDamageBonus += tier.LowHpDamageBonus;
			res.BowFlatDamageBonus += tier.BowFlatDamageBonus;
			res.WeaponTypeBonusSwordGun += tier.WeaponTypeBonusSwordGun;
			res.WeaponTypeBonusBladeClub += tier.WeaponTypeBonusBladeClub;
			res.WeaponTypeBonusSpear += tier.WeaponTypeBonusSpear;
		}

		public static EquipSetBonusResult Evaluate(ushort[] equipIds, byte[] equipDamages)
		{
			EquipSetBonusResult res = new EquipSetBonusResult();
			if (equipIds == null || equipIds.Length == 0)
			{
				return res;
			}

			Dictionary<int, int> setCounts = null;
			HashSet<ushort> seenItems = null;

			for (int i = 0; i < equipIds.Length; i++)
			{
				ushort iid = equipIds[i];
				if (iid == 0) continue;
				if (equipDamages != null && i < equipDamages.Length && equipDamages[i] >= 100) continue;

				int setIdx;
				if (!_itemToSet.TryGetValue(iid, out setIdx)) continue;

				if (seenItems == null) seenItems = new HashSet<ushort>();
				if (!seenItems.Add(iid)) continue;

				if (setCounts == null) setCounts = new Dictionary<int, int>(4);
				int cur;
				if (setCounts.TryGetValue(setIdx, out cur))
				{
					setCounts[setIdx] = cur + 1;
				}
				else
				{
					setCounts[setIdx] = 1;
				}
			}

			if (setCounts == null || setCounts.Count == 0)
			{
				return res;
			}

			foreach (KeyValuePair<int, int> kv in setCounts)
			{
				SetDefinition def = _sets[kv.Key];
				int count = kv.Value;
				if (count > def.MaxPieces) count = def.MaxPieces;
				if (def.Tiers == null || def.Tiers.Length == 0) continue;

				bool activated = false;
				if (def.CumulativeTiers)
				{
					for (int t = 0; t < def.Tiers.Length; t++)
					{
						if (count >= def.Tiers[t].RequiredPieces)
						{
							ApplyTier(res, def, def.Tiers[t]);
							activated = true;
						}
					}
				}
				else
				{
					TierEffect best = null;
					for (int t = 0; t < def.Tiers.Length; t++)
					{
						if (count >= def.Tiers[t].RequiredPieces)
						{
							if (best == null || def.Tiers[t].RequiredPieces > best.RequiredPieces)
							{
								best = def.Tiers[t];
							}
						}
					}
					if (best != null)
					{
						ApplyTier(res, def, best);
						activated = true;
					}
				}

				if (activated)
				{
					res.ActiveSetSummaries.Add(string.Format("{0} ({1}/{2})", def.Name, count, def.MaxPieces));
				}
			}

			return res;
		}

		public static EquipSetBonusResult EvaluateEquipManager(EquipManager eqMgr)
		{
			if (eqMgr == null)
			{
				return new EquipSetBonusResult();
			}
			ushort[] ids = new ushort[6];
			byte[] dmgs = new byte[6];
			for (byte slot = 1; slot <= 6; slot++)
			{
				Equip eq = eqMgr[slot];
				if (eq != null && eq.ItemID != 0)
				{
					ids[slot - 1] = eq.ItemID;
					dmgs[slot - 1] = eq.Damage;
				}
			}
			return Evaluate(ids, dmgs);
		}

		public static EquipSetBonusResult EvaluatePlayer(Player p)
		{
			return EvaluateEquipManager(p);
		}

		public static EquipSetBonusResult EvaluatePet(PetData pet)
		{
			if (pet == null || pet.EquipIds == null)
			{
				return new EquipSetBonusResult();
			}
			int len = Math.Min(6, pet.EquipIds.Length);
			ushort[] ids = new ushort[len];
			byte[] dmgs = new byte[len];
			for (int i = 0; i < len; i++)
			{
				ids[i] = pet.EquipIds[i];
				dmgs[i] = pet.GetEquipDamage(i);
			}
			return Evaluate(ids, dmgs);
		}

		public static string GetSetSummaryForItem(ushort itemId)
		{
			if (itemId == 0) return "";
			int setIdx;
			if (!_itemToSet.TryGetValue(itemId, out setIdx))
			{
				return "";
			}
			return _sets[setIdx].CachedSummary ?? "";
		}
	}
}
