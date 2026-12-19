using System;
using System.Collections.Generic;
using DataFiles;
using Game;

namespace Server
{
	public static class PetHelper
	{
		public static PetData CreateFromNpc(NpcInfo info, byte overrideLevel = 0)
		{
			if (info == null || info.NpcID == 0)
			{
				return null;
			}
			PetData pet = new PetData();
			pet.NpcID = info.NpcID;
			pet.Name = info.Name ?? "";
			pet.Level = overrideLevel > 0 ? overrideLevel : (info.Level > 0 ? info.Level : (byte)1);
			if (overrideLevel > 0 && info.Level > 0 && overrideLevel != info.Level &&
				(info.STR + info.CON + info.INT + info.WIS + info.AGI) > 0)
			{
				ushort[] scaled = ScaleBaseStatsForLevel(info, pet.Level);
				pet.Str = scaled[0];
				pet.Con = scaled[1];
				pet.Int = scaled[2];
				pet.Wis = scaled[3];
				pet.Agi = scaled[4];
			}
			else
			{
				pet.Str = info.STR > 0 ? info.STR : (ushort)(pet.Level * 2 + 3);
				pet.Con = info.CON > 0 ? info.CON : (ushort)(pet.Level * 2 + 3);
				pet.Int = info.INT > 0 ? info.INT : (ushort)(pet.Level + 2);
				pet.Wis = info.WIS > 0 ? info.WIS : (ushort)(pet.Level + 2);
				pet.Agi = info.AGI > 0 ? info.AGI : (ushort)(pet.Level * 2 + 2);
			}
			pet.Element = (info.Element >= 1 && info.Element <= 4) ? (Affinity)info.Element : Affinity.Normal;
			pet.Amity = 60;
			pet.TotalExp = PetData.ExpForLevel(pet.Level);

			byte defSlot;
			ushort defEquipId;
			if (TryGetDefaultEquip(pet.NpcID, out defSlot, out defEquipId) && defSlot >= 1 && defSlot <= 6 && defEquipId > 0)
			{
				if (pet.EquipIds == null || pet.EquipIds.Length < 6) pet.EquipIds = new ushort[6];
				if (pet.EquipDamages == null || pet.EquipDamages.Length < 6) pet.EquipDamages = new byte[6];
				pet.EquipIds[defSlot - 1] = defEquipId;
				pet.EquipDamages[defSlot - 1] = 0;
				RecalcPetEquipBonuses(pet, global::System.cGlobal.ItemDatManager);
				if (pet.CurHP <= 0) pet.CurHP = Math.Max(1, pet.FullHP / 4);
				if (pet.CurHP > pet.FullHP) pet.CurHP = pet.FullHP;
				if (pet.CurSP < 0) pet.CurSP = 0;
				if (pet.CurSP > pet.FullSP) pet.CurSP = pet.FullSP;
			}

			pet.CurHP = pet.FullHP;
			pet.CurSP = pet.FullSP;

			pet.SkillIDs = new ushort[3];
			pet.SkillLvs = new byte[3] { 1, 1, 1 };
			pet.SkillExps = new uint[3] { 0, 0, 0 };
			if (info.SkillIDs != null)
			{
				int n = Math.Min(3, info.SkillIDs.Length);
				for (int i = 0; i < n; i++)
				{
					pet.SkillIDs[i] = info.SkillIDs[i];
				}
			}
			return pet;
		}

		/// <summary>
		/// Scales an NPC's 5-stat archetype proportionally when instantiated at a different level
		/// than Npc.dat's showcase/enemy level (e.g. Lv.1 for recruited companions and exchange tickets).
		/// Guarantees at least 1 in each stat; Lv.1 starts at 8 total points (5 base + 3 weighted),
		/// higher levels scale to Max(8, level * 3) matching Npc.dat's 3-pts/level curve.
		/// </summary>
		private static ushort[] ScaleBaseStatsForLevel(NpcInfo info, byte targetLevel)
		{
			int[] weights = new int[5]
			{
				(int)info.STR,
				(int)info.CON,
				(int)info.INT,
				(int)info.WIS,
				(int)info.AGI
			};
			int weightSum = weights[0] + weights[1] + weights[2] + weights[3] + weights[4];
			int targetSum = (targetLevel <= 1) ? 8 : Math.Max(8, (int)targetLevel * 3);
			int extra = Math.Max(0, targetSum - 5);

			ushort[] result = new ushort[5] { 1, 1, 1, 1, 1 };
			if (weightSum <= 0 || extra <= 0)
			{
				return result;
			}

			double[] remainders = new double[5];
			int assigned = 0;
			for (int i = 0; i < 5; i++)
			{
				double exact = (double)extra * (double)weights[i] / (double)weightSum;
				int whole = (int)Math.Floor(exact);
				result[i] = (ushort)(result[i] + whole);
				remainders[i] = exact - (double)whole;
				assigned += whole;
			}

			int left = extra - assigned;
			while (left > 0)
			{
				int best = 0;
				for (int i = 1; i < 5; i++)
				{
					if (remainders[i] > remainders[best] ||
						(remainders[i] == remainders[best] && weights[i] > weights[best]))
					{
						best = i;
					}
				}
				result[best] = (ushort)(result[best] + 1);
				remainders[best] = -1.0;
				left--;
			}
			return result;
		}

		public static PetData CreateByNpcId(ushort npcId, byte overrideLevel = 0)
		{
			if (!NpcDatLoader.Loaded || NpcDatLoader.Count <= 0 || npcId == 0)
			{
				return null;
			}
			NpcInfo info = NpcDatLoader.Get(npcId);
			if (info == null || info.NpcID == 0)
			{
				return null;
			}
			return CreateFromNpc(info, overrideLevel);
		}

		private static readonly Dictionary<ushort, ushort> _classicRebornNpcMap = new Dictionary<ushort, ushort>
		{
			// Classic human companions
			{ 14162, 31025 }, // 蘿卡
			{ 14081, 31026 }, // 妮絲
			{ 14156, 31027 }, // 小蘭
			{ 14175, 31028 }, // 克里夫
			{ 14230, 31029 }, // 艾琳
			{ 14242, 31030 }, // 依娃
			{ 14243, 31031 }, // 安琪拉
			{ 14274, 31032 }, // 薩爾斯
			{ 14548, 31033 }, // 加奈子
			{ 14609, 31034 }, // 莎莎
			{ 14615, 31035 }, // 娜琪拉
			{ 17914, 31036 }, // 夏綠蒂
			{ 12068, 31037 }, // 麥哲倫
			{ 12095, 31038 }, // 弗雷德
			{ 15657, 31039 }, // 燕玲
			{ 15689, 31040 }, // 疾風
			{ 12147, 31041 }, // 路易斯
			{ 35253, 35834 }, // 貞德
			{ 12148, 12320 }, // 雅典娜
			{ 12149, 12321 }, // 維納斯
			// Variant & special rebirth companions
			{ 17999, 31082 }, // 帝國蘿卡
			{ 12217, 12218 }, // 影弗雷德
			{ 12219, 12220 }, // 聖安琪拉
			{ 12222, 12223 }, // 闇夜依娃
			{ 31148, 31153 }, // 雪女
			{ 31185, 34007 }, // 冰霜龍
			{ 31193, 34019 }, // 冰雪麋鹿
			{ 31199, 34029 }, // 鎮星
			{ 31202, 34030 }, // 海灘螃蟹
			{ 31211, 34031 }, // 河谷小蘭
			{ 31213, 34032 }, // 絡新婦
			{ 31219, 34033 }, // 玫瑰舞者
			{ 31222, 34036 }, // 討鬼團
			{ 31224, 34049 }, // 戰甲白熊
			{ 31229, 34051 }, // 兔女郎
			{ 31237, 34055 }, // 新月巫女
			{ 31241, 34057 }, // 埃及豔后
			{ 31246, 34062 }, // 艾維蘿亞
			{ 31251, 34065 }, // 幻羽哈比
			{ 31264, 34073 }  // 虎獸戰士
		};

		public static bool TryGetClassicRebornNpcId(ushort baseNpcId, out ushort rebornNpcId)
		{
			if (baseNpcId == 0)
			{
				rebornNpcId = 0;
				return false;
			}
			return _classicRebornNpcMap.TryGetValue(baseNpcId, out rebornNpcId);
		}

		private static void AddStatClamped(ref ushort stat, int delta)
		{
			if (delta <= 0) return;
			long next = (long)stat + (long)delta;
			stat = (next > (long)ushort.MaxValue) ? ushort.MaxValue : (ushort)next;
		}

		public static bool RebornPetInPlace(PetData pet, ushort rebornNpcId)
		{
			if (pet == null || rebornNpcId == 0 || !NpcDatLoader.Loaded || NpcDatLoader.Count <= 0)
			{
				return false;
			}
			NpcInfo rebornInfo = NpcDatLoader.Get(rebornNpcId);
			if (rebornInfo == null || rebornInfo.NpcID == 0)
			{
				return false;
			}

			bool wasAlreadyReborn = pet.Reborn;
			ushort oldNpcId = pet.NpcID;
			pet.EnsureArrays();
			pet.NpcID = rebornNpcId;
			if (!wasAlreadyReborn)
			{
				AddStatClamped(ref pet.Str, (int)PetData.RebornBaseStatBonus);
				AddStatClamped(ref pet.Con, (int)PetData.RebornBaseStatBonus);
				AddStatClamped(ref pet.Int, (int)PetData.RebornBaseStatBonus);
				AddStatClamped(ref pet.Wis, (int)PetData.RebornBaseStatBonus);
				AddStatClamped(ref pet.Agi, (int)PetData.RebornBaseStatBonus);
				pet.Reborn = true;
				pet.Level = 1;
				pet.TotalExp = 0L;
			}
			if (!string.IsNullOrEmpty(rebornInfo.Name))
			{
				pet.Name = rebornInfo.Name;
			}
			if (rebornInfo.Element >= 1 && rebornInfo.Element <= 4)
			{
				pet.Element = (Affinity)rebornInfo.Element;
			}

			if (rebornInfo.SkillIDs != null)
			{
				int n = Math.Min(3, rebornInfo.SkillIDs.Length);
				for (int i = 0; i < n; i++)
				{
					if (rebornInfo.SkillIDs[i] > 0 && pet.SkillIDs[i] != rebornInfo.SkillIDs[i])
					{
						pet.SkillIDs[i] = rebornInfo.SkillIDs[i];
						pet.SkillLvs[i] = 1;
						pet.SkillExps[i] = 0u;
					}
				}
			}

			byte oldDefSlot;
			ushort oldDefItem;
			bool hasOldDef = TryGetDefaultEquip(oldNpcId, out oldDefSlot, out oldDefItem);
			byte newDefSlot;
			ushort newDefItem;
			if (TryGetDefaultEquip(rebornNpcId, out newDefSlot, out newDefItem) &&
				newDefSlot >= 1 && newDefSlot <= 6 && newDefItem > 0)
			{
				ushort curEq = pet.EquipIds[newDefSlot - 1];
				if (curEq == 0 || (hasOldDef && oldDefSlot == newDefSlot && curEq == oldDefItem))
				{
					pet.EquipIds[newDefSlot - 1] = newDefItem;
					pet.EquipDamages[newDefSlot - 1] = 0;
				}
			}

			RecalcPetEquipBonuses(pet, global::System.cGlobal.ItemDatManager);
			pet.CurHP = pet.FullHP;
			pet.CurSP = pet.FullSP;
			return true;
		}

		public static void HydrateLoadedPets(Player p)
		{
			if (p == null)
			{
				return;
			}
			List<PetData> snap = p.GetPetsSnapshot();
			if (snap == null || snap.Count == 0)
			{
				return;
			}
			bool hasNpcTable = NpcDatLoader.Loaded && NpcDatLoader.Count > 0;
			for (int i = 0; i < snap.Count; i++)
			{
				PetData pet = snap[i];
				if (pet == null || pet.NpcID == 0) continue;
				if (pet.Name == null) pet.Name = "";
				if (pet.SkillIDs == null || pet.SkillIDs.Length < 3)
				{
					pet.SkillIDs = new ushort[3];
				}
				if (pet.SkillLvs == null || pet.SkillLvs.Length < 3)
				{
					pet.SkillLvs = new byte[3] { 1, 1, 1 };
				}
				if (pet.SkillExps == null || pet.SkillExps.Length < 3)
				{
					pet.SkillExps = new uint[3] { 0, 0, 0 };
				}
				if (pet.EquipIds == null || pet.EquipIds.Length < 6)
				{
					pet.EquipIds = new ushort[6];
				}
				if (pet.EquipDamages == null || pet.EquipDamages.Length < 6)
				{
					pet.EquipDamages = new byte[6];
				}
				NpcInfo info = hasNpcTable ? NpcDatLoader.Get(pet.NpcID) : null;
				if (info != null)
				{
					if (string.IsNullOrEmpty(pet.Name) && !string.IsNullOrEmpty(info.Name))
					{
						pet.Name = info.Name;
					}
					bool allZero = (pet.SkillIDs[0] == 0 && pet.SkillIDs[1] == 0 && pet.SkillIDs[2] == 0);
					if (allZero && info.SkillIDs != null)
					{
						int n = Math.Min(3, info.SkillIDs.Length);
						for (int j = 0; j < n; j++)
						{
							pet.SkillIDs[j] = info.SkillIDs[j];
						}
					}
				}
				RecalcPetEquipBonuses(pet, global::System.cGlobal.ItemDatManager);
				if (pet.CurHP <= 0) pet.CurHP = Math.Max(1, pet.FullHP / 4);
				if (pet.CurHP > pet.FullHP) pet.CurHP = pet.FullHP;
				if (pet.CurSP < 0) pet.CurSP = 0;
				if (pet.CurSP > pet.FullSP) pet.CurSP = pet.FullSP;
			}
		}

		public static void RecalcPetEquipBonuses(PetData pet, PhxItemDat itemDat)
		{
			if (pet == null) return;
			pet.RecalcEquipBonuses(itemDat);
		}

		public static bool TryGetDefaultEquip(ushort npcId, out byte wearSlot, out ushort itemId)
		{
			switch (npcId)
			{
				// Base human companions (Item.dat offset 413 ExclusiveNpcID)
				case 14162: wearSlot = 3; itemId = 10063; return true; // 蘿卡 -> 蘿卡的彎刀
				case 14156: wearSlot = 6; itemId = 25028; return true; // 小蘭 -> 小蘭的玉珮
				case 14175: wearSlot = 3; itemId = 18065; return true; // 克里夫 -> 克里夫的木棒
				case 12068: wearSlot = 3; itemId = 11100; return true; // 麥哲倫 -> 麥哲倫的劍
				case 14615: wearSlot = 3; itemId = 14074; return true; // 娜琪拉 -> 娜琪拉之杖
				case 12147: wearSlot = 3; itemId = 20046; return true; // 路易斯 -> 路易斯火繩槍
				case 14242: wearSlot = 3; itemId = 12085; return true; // 依娃 -> 惡魔叉
				case 14637: wearSlot = 3; itemId = 15059; return true; // 鈴音 -> 迅雷風爪
				case 15689: wearSlot = 3; itemId = 10075; return true; // 疾風 -> 春雨
				case 14274: wearSlot = 3; itemId = 11119; return true; // 薩爾斯 -> 狼之魂
				case 14548: wearSlot = 3; itemId = 13067; return true; // 加奈子 -> 月影弓
				case 15657: wearSlot = 3; itemId = 11124; return true; // 燕玲 -> 燕玲雙劍
				case 35253: wearSlot = 3; itemId = 11143; return true; // 貞德 -> 聖女之劍
				case 14243: wearSlot = 6; itemId = 25537; return true; // 安琪拉 -> 天使臂環
				case 12095: wearSlot = 3; itemId = 11109; return true; // 弗雷德 -> 基加爾劍
				case 12149: wearSlot = 6; itemId = 25630; return true; // 維納斯 -> 維納斯臂環
				case 12148: wearSlot = 3; itemId = 12095; return true; // 雅典娜 -> 雅典娜戰矛
				case 17999: wearSlot = 3; itemId = 10093; return true; // 帝國蘿卡 -> 帝國銀彎刀
				case 12217: wearSlot = 3; itemId = 11159; return true; // 影弗雷德 -> 黯影魔劍
				case 12219: wearSlot = 6; itemId = 25692; return true; // 聖安琪拉 -> 聖天使臂環
				case 14259: wearSlot = 3; itemId = 11112; return true; // 卡爾(Lv80) -> 卡爾護衛劍
				case 14265: wearSlot = 3; itemId = 11113; return true; // 卡爾(Lv160) -> 卡爾護衛劍
				case 14260: wearSlot = 3; itemId = 14107; return true; // 修蓮(Lv80) -> 修蓮權杖
				case 14266: wearSlot = 3; itemId = 14112; return true; // 修蓮(Lv160) -> 修蓮權杖
				case 14261: wearSlot = 3; itemId = 14108; return true; // 米蘭達(Lv80) -> 米蘭達法杖
				case 14267: wearSlot = 3; itemId = 14113; return true; // 米蘭達(Lv160) -> 米蘭達法杖

				// Reborn human companions
				case 31025: wearSlot = 3; itemId = 10077; return true; // 蘿卡(轉生) -> 裂斬彎刀
				case 31026: wearSlot = 3; itemId = 14139; return true; // 妮絲(轉生) -> 冰雪法杖
				case 31027: wearSlot = 3; itemId = 14142; return true; // 小蘭(轉生) -> 獄蝕魔杖
				case 31028: wearSlot = 3; itemId = 18072; return true; // 克里夫(轉生) -> 暴風狼牙棒
				case 31029: wearSlot = 3; itemId = 20048; return true; // 艾琳(轉生) -> 等離子光束晶片
				case 31030: wearSlot = 3; itemId = 12126; return true; // 依娃(轉生) -> 深淵惡魔叉
				case 31031: wearSlot = 3; itemId = 14179; return true; // 安琪拉(轉生) -> 潔羽之星
				case 31032: wearSlot = 3; itemId = 11155; return true; // 薩爾斯(轉生) -> 狂狼之怒
				case 31033: wearSlot = 3; itemId = 13070; return true; // 加奈子(轉生) -> 水月弓
				case 31034: wearSlot = 3; itemId = 14141; return true; // 莎莎(轉生) -> 凍球魔杖
				case 31035: wearSlot = 3; itemId = 14140; return true; // 娜琪拉(轉生) -> 凝氣法杖
				case 31037: wearSlot = 3; itemId = 11137; return true; // 麥哲倫(轉生) -> 鋼岩西洋劍
				case 31038: wearSlot = 3; itemId = 11142; return true; // 弗雷德(轉生) -> 魔域之劍
				case 31039: wearSlot = 3; itemId = 11153; return true; // 燕玲(轉生) -> 紅炎雙龍刃
				case 31040: wearSlot = 3; itemId = 10081; return true; // 疾風(轉生) -> 村正
				case 31082: wearSlot = 3; itemId = 10094; return true; // 帝國蘿卡(轉生) -> 帝國秘銀彎刀
				case 12218: wearSlot = 3; itemId = 11160; return true; // 影弗雷德(轉生) -> 煉獄之刃
				case 35834: wearSlot = 3; itemId = 11182; return true; // 貞德(轉生) -> 暮光聖劍
				case 12320: wearSlot = 3; itemId = 12171; return true; // 雅典娜(轉生) -> 勝利戰矛
				case 12321: wearSlot = 6; itemId = 25873; return true; // 維納斯(轉生) -> 美神臂環

				// Base companions that intentionally start with no starter equipment
				case 14081: // 妮絲
				case 17162: // 猴子
					wearSlot = 0;
					itemId = 0;
					return false;

				default:
					if (npcId > 0 && ItemDatLoader.Count > 0)
					{
						ICollection<ItemPriceInfo> allItems = ItemDatLoader.GetAll();
						if (allItems != null)
						{
							foreach (ItemPriceInfo item in allItems)
							{
								if (item != null &&
									item.ItemID > 0 &&
									item.ExclusiveNpcID == npcId &&
									item.WearAt >= 1 &&
									item.WearAt <= 6 &&
									!item.IsUnreleased)
								{
									wearSlot = item.WearAt;
									itemId = item.ItemID;
									return true;
								}
							}
						}
					}
					wearSlot = 0;
					itemId = 0;
					return false;
			}
		}
	}
}
