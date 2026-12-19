using System;
using System.Collections.Generic;
using Game;
using Game.Code;

namespace DataFiles
{
	/// <summary>
	/// Pure helper &amp; cache for Item.dat byte[47] (SpecialStatus) and description-based
	/// combat equipment passives (crit, crit-damage armor, crit diamonds, anti-seal,
	/// low-HP damage boost, damage reduction, and friendship brooch).
	/// Strictly C# 5 compatible.
	/// </summary>
	public static class EquipmentPassiveHelper
	{
		public const byte SubDeathProtection = 115;
		public const byte SubEscapeLeggings = 116;
		public const byte SubVacuumCleaner = 117;
		public const byte SubBulletproofVest = 119;
		public const byte SubPetNoFleeThread = 122;
		public const byte SubMudBodhisattva = 126;
		public const byte SubSmilingMudBodhisattva = 127;
		public const byte SubRobberyMask = 133;
		public const byte SubSpDrainWeapon = 134;
		public const byte SubShopDiscountVip = 135;
		public const byte SubFriendshipBrooch = 136;
		public const byte SubCritWeapon = 137;
		public const byte SubWindSpdAccessory = 138;
		public const byte SubCaptureNet = 140;
		public const byte SubAntiSealDefault = 145;
		public const byte SubCounterEquip = 160;
		public const byte SubForgeCritHalf = 161;
		public const byte SubAntiSeal162 = 162;
		public const byte SubCritDamageArmor = 165;
		public const byte SubFireDmgReduceA = 166;
		public const byte SubBowDmgBoost = 167;
		public const byte SubWaterDmgReduceA = 169;
		public const byte SubNormalDmgReduce = 170;
		public const byte SubForgeSpdArmor = 172;
		public const byte SubForgeCrit30To40A = 177;
		public const byte SubSwordGunDmgBoost = 181;
		public const byte SubForgeMaxHpArmor = 182;
		public const byte SubForgeAllStatsArmor = 184;
		public const byte SubHighCritWeapon = 185;
		public const byte SubAntiSeal186 = 186;
		public const byte SubFireDmgReduceB = 188;
		public const byte SubWaterDmgReduceB = 189;
		public const byte SubDamageReduce = 190;
		public const byte SubLowHpDamageBoost = 191;
		public const byte SubTypedDmgReduce = 193;
		public const byte SubAntiSleepBracelet = 202;
		public const byte SubForgeCrit30To40B = 203;

		public const double MaxWeaponCritChance = 0.90;
		public const double CritDamageArmorStep = 0.15;
		public const double MaxAntiSealChance = 0.80;
		public const double MaxLowHpDamageBonus = 0.30;
		public const double MaxDamageReduction = 0.75;
		public const int EscapeLeggingsFleeBonus = 50;
		public const int CaptureNetChanceBonus = 25;
		public const int CaptureNetLevelRangeBonus = 10;
		public const double MudBodhisattvaExpMultiplier = 1.5;
		public const int MudBodhisattvaCounterChancePct = 35;
		public const byte MudBodhisattvaCounterWear = 5;
		public const int VacuumCleanerDropChanceBonus = 25;
		public const int RobberyMaskDropChanceBonus = 20;
		public const double MaxCounterChance = 1.0;
		public const double MaxDrainRatio = 0.50;
		public const double MaxSpDrainWeaponRatio = 0.90;
		public const byte SpDrainWeaponAttackWear = 3;
		public const double MaxWeaponTypeDamageBonus = 0.50;

		private sealed class ParsedPassive
		{
			public ItemPriceInfo SourceInfo;
			public byte SpecialStatus;
			public byte Type;
			public bool HasHighCritMult;
			public int InnateCritPct;
			public bool IsCritDmgArmor;
			public int CritDiamondPct;
			public int AntiSealPct;
			public bool HasLowHpBoost;
			public int LowHpBoostPct;
			public int UniversalDmgReducePct;
			public int PhysicalDmgReducePct;
			public int MagicDmgReducePct;
			public int FireDmgReducePct;
			public int WaterDmgReducePct;
			public int NormalDmgReducePct;
			public int RangedDmgReducePct;
			public int BowDmgBoostPct;
			public int SwordGunDmgBoostPct;
			public double SpDrainRatio;
			public bool IsFriendshipBrooch;
			public int FriendshipBroochBonusPct;
			public bool HasDeathProtection;
			public int FleeChanceBonus;
			public int CaptureChanceBonus;
			public int CaptureLevelRangeBonus;
			public double ExpMultiplier;
			public bool IsMudBodhisattvaCounter;
			public bool IsVacuumCleaner;
			public bool IsShopDiscountVip;
			public bool IsPetNoFleeThread;
			public bool IsRobberyMask;
			public int WindSpdBonusPct;
			public bool IsAntiSleepBracelet;
			public int CounterChancePct;
			public bool IsUncounterable;
			public int LifestealPct;
			public int ManastealPct;
		}

		private static readonly object _cacheLock = new object();
		private static Dictionary<ushort, ParsedPassive> _cache = new Dictionary<ushort, ParsedPassive>();

		public static void ClearCache()
		{
			lock (_cacheLock)
			{
				_cache.Clear();
			}
		}

		private static string NormalizeText(string input)
		{
			if (string.IsNullOrEmpty(input)) return "";
			char[] buf = new char[input.Length];
			for (int i = 0; i < input.Length; i++)
			{
				char ch = input[i];
				if (ch >= '\uFF10' && ch <= '\uFF19')
				{
					buf[i] = (char)('0' + (ch - '\uFF10'));
				}
				else if (ch >= '\uFF21' && ch <= '\uFF3A')
				{
					buf[i] = (char)('A' + (ch - '\uFF21'));
				}
				else if (ch >= '\uFF41' && ch <= '\uFF5A')
				{
					buf[i] = (char)('a' + (ch - '\uFF41'));
				}
				else if (ch == '\uFF05')
				{
					buf[i] = '%';
				}
				else if (ch == '\uFF0B')
				{
					buf[i] = '+';
				}
				else if (ch == '\u3000')
				{
					buf[i] = ' ';
				}
				else
				{
					buf[i] = ch;
				}
			}
			return new string(buf);
		}

		private static bool IsAsciiDigit(char ch)
		{
			return ch >= '0' && ch <= '9';
		}

		private static bool TryExtractPercentBefore(string text, int keywordIdx, out int pct)
		{
			pct = 0;
			if (string.IsNullOrEmpty(text) || keywordIdx <= 0 || keywordIdx > text.Length) return false;
			int p = keywordIdx - 1;
			while (p >= 0 && text[p] == ' ') p--;
			if (p < 0 || text[p] != '%') return false;
			int endDigits = p - 1;
			int startDigits = endDigits;
			while (startDigits >= 0 && IsAsciiDigit(text[startDigits]))
			{
				startDigits--;
			}
			startDigits++;
			if (startDigits > endDigits) return false;
			int val;
			if (int.TryParse(text.Substring(startDigits, endDigits - startDigits + 1), out val) && val > 0)
			{
				pct = val;
				return true;
			}
			return false;
		}

		private static bool TryExtractPercentAfter(string text, int startIdx, int maxWindow, out int pct)
		{
			pct = 0;
			if (string.IsNullOrEmpty(text) || startIdx < 0 || startIdx >= text.Length) return false;
			int limit = Math.Min(text.Length, startIdx + maxWindow);
			for (int i = startIdx; i < limit; i++)
			{
				if (!IsAsciiDigit(text[i])) continue;
				int j = i;
				while (j < limit && IsAsciiDigit(text[j])) j++;
				if (j < text.Length && text[j] == '%')
				{
					int val;
					if (int.TryParse(text.Substring(i, j - i), out val) && val > 0)
					{
						pct = val;
						return true;
					}
				}
				i = j;
			}
			return false;
		}

		private static int ExtractFirstPercent(string text)
		{
			if (string.IsNullOrEmpty(text)) return 0;
			int pct;
			return TryExtractPercentAfter(text, 0, text.Length, out pct) ? pct : 0;
		}

		private static bool TryExtractFirstPercent(string text, out int pct)
		{
			pct = 0;
			if (string.IsNullOrEmpty(text)) return false;
			return TryExtractPercentAfter(text, 0, text.Length, out pct);
		}

		private static int ParseInnateCritPct(string desc, byte specialStatus)
		{
			if (!string.IsNullOrEmpty(desc))
			{
				int pos = 0;
				while (pos < desc.Length)
				{
					int idx1 = desc.IndexOf("爆擊", pos, StringComparison.Ordinal);
					int idx2 = desc.IndexOf("暴擊", pos, StringComparison.Ordinal);
					int idx;
					if (idx1 >= 0 && idx2 >= 0) idx = Math.Min(idx1, idx2);
					else if (idx1 >= 0) idx = idx1;
					else idx = idx2;
					if (idx < 0) break;

					// Skip references to crit diamonds (e.g. "可鑲嵌爆擊鑽" / "不可鑲嵌爆擊鑽")
					if (idx + 2 < desc.Length && desc[idx + 2] == '鑽')
					{
						pos = idx + 3;
						continue;
					}

					int pct;
					if (TryExtractPercentBefore(desc, idx, out pct))
					{
						return pct;
					}
					if (idx + 2 < desc.Length && desc[idx + 2] == '率')
					{
						if (TryExtractPercentAfter(desc, idx + 3, 10, out pct))
						{
							return pct;
						}
					}
					pos = idx + 2;
				}
			}
			if (specialStatus == SubCritWeapon)
			{
				return 20;
			}
			return 0;
		}

		private static ParsedPassive Parse(ItemPriceInfo info)
		{
			ParsedPassive p = new ParsedPassive();
			p.SourceInfo = info;
			p.SpecialStatus = info.SpecialStatus;
			p.Type = info.Type;

			string name = NormalizeText(info.Name);
			string desc = NormalizeText(info.Description);

			// 1. High crit multiplier (3.0x)
			if (info.SpecialStatus == SubHighCritWeapon ||
				desc.IndexOf("爆擊時造成的傷害大幅增加", StringComparison.Ordinal) >= 0 ||
				desc.IndexOf("暴擊時造成的傷害大幅增加", StringComparison.Ordinal) >= 0)
			{
				p.HasHighCritMult = true;
			}

			// 2. Innate crit percentage (for non-forge-scaling weapons)
			if (info.SpecialStatus != SubForgeCritHalf &&
				info.SpecialStatus != SubForgeCrit30To40A &&
				info.SpecialStatus != SubForgeCrit30To40B &&
				info.Type != 54)
			{
				p.InnateCritPct = ParseInnateCritPct(desc, info.SpecialStatus);
			}

			// 3. Crit diamond (Type == 54)
			if (info.Type == 54)
			{
				int diamondPct = ExtractFirstPercent(name);
				if (diamondPct <= 0) diamondPct = ExtractFirstPercent(desc);
				p.CritDiamondPct = diamondPct;
			}

			// 4. Crit damage armor (+0.15 per piece)
			if (info.SpecialStatus == SubCritDamageArmor ||
				desc.IndexOf("爆擊時造成的傷害微幅增加", StringComparison.Ordinal) >= 0 ||
				desc.IndexOf("爆擊時造成的傷害略微增加", StringComparison.Ordinal) >= 0 ||
				desc.IndexOf("暴擊時造成的傷害微幅增加", StringComparison.Ordinal) >= 0 ||
				desc.IndexOf("暴擊時造成的傷害略微增加", StringComparison.Ordinal) >= 0)
			{
				p.IsCritDmgArmor = true;
			}

			// 5. Anti-seal (sub=145/162/186 or desc contains "抗封印")
			int sealIdx = desc.IndexOf("抗封印", StringComparison.Ordinal);
			if (info.SpecialStatus == SubAntiSealDefault ||
				info.SpecialStatus == SubAntiSeal162 ||
				info.SpecialStatus == SubAntiSeal186 ||
				sealIdx >= 0)
			{
				int sealPct = 0;
				if (sealIdx >= 0)
				{
					if (!TryExtractPercentBefore(desc, sealIdx, out sealPct))
					{
						TryExtractPercentAfter(desc, sealIdx + 3, 10, out sealPct);
					}
				}
				if (sealPct <= 0 && info.SpecialStatus == SubAntiSealDefault)
				{
					sealPct = 15;
				}
				p.AntiSealPct = sealPct;
			}

			// 6. Low-HP damage boost (sub=191 or desc contains "HP低於50%")
			int lowHpIdx = desc.IndexOf("HP低於50%", StringComparison.Ordinal);
			if (info.SpecialStatus == SubLowHpDamageBoost || lowHpIdx >= 0)
			{
				p.HasLowHpBoost = true;
				int boostPct = 0;
				if (lowHpIdx >= 0)
				{
					TryExtractPercentAfter(desc, lowHpIdx + 7, 24, out boostPct);
				}
				if (boostPct <= 0)
				{
					boostPct = 3;
				}
				p.LowHpBoostPct = boostPct;
			}

			// 7. Damage reduction: elemental (166/188 fire, 169/189 water, 170 normal), physical/magic (193), universal (190), ranged (119)
			bool matchedSpecificDmgReduce = false;
			if (info.SpecialStatus == SubFireDmgReduceA || info.SpecialStatus == SubFireDmgReduceB)
			{
				int firePct = 0;
				int redPos = desc.IndexOf("傷害減少", StringComparison.Ordinal);
				if (redPos >= 0) TryExtractPercentAfter(desc, redPos + 4, 10, out firePct);
				if (firePct <= 0) TryExtractFirstPercent(desc, out firePct);
				if (firePct <= 0) firePct = (info.SpecialStatus == SubFireDmgReduceB) ? 3 : 2;
				p.FireDmgReducePct = firePct;
				matchedSpecificDmgReduce = true;
			}
			else if (info.SpecialStatus == SubWaterDmgReduceA || info.SpecialStatus == SubWaterDmgReduceB)
			{
				int waterPct = 0;
				int redPos = desc.IndexOf("傷害減少", StringComparison.Ordinal);
				if (redPos >= 0) TryExtractPercentAfter(desc, redPos + 4, 10, out waterPct);
				if (waterPct <= 0) TryExtractFirstPercent(desc, out waterPct);
				if (waterPct <= 0) waterPct = (info.SpecialStatus == SubWaterDmgReduceB) ? 3 : 2;
				p.WaterDmgReducePct = waterPct;
				matchedSpecificDmgReduce = true;
			}
			else if (info.SpecialStatus == SubNormalDmgReduce)
			{
				int normPct = 0;
				int redPos = desc.IndexOf("傷害減少", StringComparison.Ordinal);
				if (redPos >= 0) TryExtractPercentAfter(desc, redPos + 4, 10, out normPct);
				if (normPct <= 0) TryExtractFirstPercent(desc, out normPct);
				if (normPct <= 0) normPct = 2;
				p.NormalDmgReducePct = normPct;
				matchedSpecificDmgReduce = true;
			}

			int physRedIdx = desc.IndexOf("物理傷害減少", StringComparison.Ordinal);
			if (physRedIdx >= 0)
			{
				int physPct = 0;
				if (!TryExtractPercentAfter(desc, physRedIdx + 6, 10, out physPct))
				{
					TryExtractPercentBefore(desc, physRedIdx, out physPct);
				}
				if (physPct <= 0) physPct = 5;
				p.PhysicalDmgReducePct = physPct;
				matchedSpecificDmgReduce = true;
			}

			int magRedIdx = desc.IndexOf("魔法傷害減少", StringComparison.Ordinal);
			if (magRedIdx >= 0)
			{
				int magPct = 0;
				if (!TryExtractPercentAfter(desc, magRedIdx + 6, 10, out magPct))
				{
					TryExtractPercentBefore(desc, magRedIdx, out magPct);
				}
				if (magPct <= 0) magPct = 5;
				p.MagicDmgReducePct = magPct;
				matchedSpecificDmgReduce = true;
			}

			if (!matchedSpecificDmgReduce)
			{
				int redIdx1 = desc.IndexOf("降低所受傷害", StringComparison.Ordinal);
				int redIdx2 = desc.IndexOf("傷害減少", StringComparison.Ordinal);
				if (info.SpecialStatus == SubDamageReduce || redIdx1 >= 0 || redIdx2 >= 0)
				{
					int redPct = 0;
					if (redIdx1 >= 0)
					{
						TryExtractPercentAfter(desc, redIdx1 + 6, 10, out redPct);
					}
					else if (redIdx2 >= 0)
					{
						TryExtractPercentAfter(desc, redIdx2 + 4, 10, out redPct);
					}
					if (redPct <= 0 && info.SpecialStatus == SubDamageReduce)
					{
						redPct = 1;
					}
					p.UniversalDmgReducePct = redPct;
				}
			}

			// 7b. Bulletproof vests (sub=119: 25148/25151/25220/25617/25618) - ranged damage reduction
			if (info.SpecialStatus == SubBulletproofVest ||
				info.ItemID == 25148 || info.ItemID == 25151 || info.ItemID == 25220 ||
				info.ItemID == 25617 || info.ItemID == 25618)
			{
				bool isStrong = (info.ItemID == 25151 || info.ItemID == 25618 ||
					name.IndexOf("強力", StringComparison.Ordinal) >= 0);
				p.RangedDmgReducePct = isStrong ? 40 : 25;
			}

			// 7c. Weapon-type damage boost (sub=167 bow +3%, sub=181 blade/sword/gun +3%)
			if (info.SpecialStatus == SubBowDmgBoost)
			{
				int bowPct = 0;
				TryExtractFirstPercent(desc, out bowPct);
				p.BowDmgBoostPct = (bowPct > 0) ? bowPct : 3;
			}
			if (info.SpecialStatus == SubSwordGunDmgBoost)
			{
				int sgPct = 0;
				TryExtractFirstPercent(desc, out sgPct);
				p.SwordGunDmgBoostPct = (sgPct > 0) ? sgPct : 3;
			}

			// 8. Friendship brooch (sub=136: 友達胸針 +100% / 善良 +30% / 頑皮 +20% / 可愛 +10%)
			if (info.SpecialStatus == SubFriendshipBrooch ||
				name.IndexOf("友達胸針", StringComparison.Ordinal) >= 0)
			{
				p.IsFriendshipBrooch = true;
				int broochPct = 0;
				if (desc.IndexOf("加倍", StringComparison.Ordinal) >= 0 ||
					name.IndexOf("友達胸針", StringComparison.Ordinal) >= 0)
				{
					broochPct = 100;
				}
				else if (!TryExtractFirstPercent(desc, out broochPct) || broochPct <= 0)
				{
					broochPct = 100;
				}
				p.FriendshipBroochBonusPct = broochPct;
			}

			// 9. Death protection (sub=115: 玩具木偶 / 玩具人偶)
			if (info.SpecialStatus == SubDeathProtection)
			{
				p.HasDeathProtection = true;
			}

			// 10. Escape leggings (sub=116: 脫逃綁腿)
			if (info.SpecialStatus == SubEscapeLeggings)
			{
				p.FleeChanceBonus = EscapeLeggingsFleeBonus;
			}

			// 11. Capture net (sub=140: 捕捉網 / 捕寵網: +25% catch chance & +10 catch level range)
			if (info.SpecialStatus == SubCaptureNet || info.ItemID == 25218 || info.ItemID == 25225)
			{
				p.CaptureChanceBonus = CaptureNetChanceBonus;
				p.CaptureLevelRangeBonus = CaptureNetLevelRangeBonus;
			}

			// 12. Smiling Mud Bodhisattva ONLY (sub=127: 1.5x EXP, consumes 1 durability per win)
			// Note: sub=126 (34087 泥菩薩) is a counter-attack charm, NOT an EXP multiplier!
			if (info.SpecialStatus == SubSmilingMudBodhisattva)
			{
				p.ExpMultiplier = MudBodhisattvaExpMultiplier;
			}

			// 12b. Mud Bodhisattva (sub=126: 34087 泥菩薩) counter-attack charm
			if (info.SpecialStatus == SubMudBodhisattva || info.ItemID == 34087)
			{
				p.IsMudBodhisattvaCounter = true;
				if (p.CounterChancePct < MudBodhisattvaCounterChancePct)
				{
					p.CounterChancePct = MudBodhisattvaCounterChancePct;
				}
			}

			// 12c. Shop discount VIP card (sub=135: 25196 / 25202)
			if (info.SpecialStatus == SubShopDiscountVip || info.ItemID == 25196 || info.ItemID == 25202)
			{
				p.IsShopDiscountVip = true;
			}

			// 12d. Pet no-flee red thread (sub=122: 34084 月老的紅絲線)
			if (info.SpecialStatus == SubPetNoFleeThread || info.ItemID == 34084)
			{
				p.IsPetNoFleeThread = true;
			}

			// 12e. Robbery mask (sub=133: 25195 / 25201)
			if (info.SpecialStatus == SubRobberyMask || info.ItemID == 25195 || info.ItemID == 25201)
			{
				p.IsRobberyMask = true;
			}

			// 12f. SP-drain weapon (sub=134: 18063 通浦 / 18066..18069 通浦+1..+4)
			if (info.SpecialStatus == SubSpDrainWeapon ||
				info.ItemID == 18063 || (info.ItemID >= 18066 && info.ItemID <= 18069))
			{
				double ratio = 0.0;
				int pctVal = 0;
				if (desc.IndexOf("九成", StringComparison.Ordinal) >= 0) ratio = 0.90;
				else if (desc.IndexOf("八成", StringComparison.Ordinal) >= 0) ratio = 0.80;
				else if (desc.IndexOf("七成", StringComparison.Ordinal) >= 0) ratio = 0.70;
				else if (desc.IndexOf("六成", StringComparison.Ordinal) >= 0) ratio = 0.60;
				else if (desc.IndexOf("一半", StringComparison.Ordinal) >= 0 || desc.IndexOf("五成", StringComparison.Ordinal) >= 0) ratio = 0.50;
				else if (TryExtractFirstPercent(desc, out pctVal) && pctVal > 0) ratio = (double)pctVal / 100.0;
				if (ratio <= 0.0)
				{
					switch (info.ItemID)
					{
						case 18066: ratio = 0.70; break;
						case 18067: ratio = 0.75; break;
						case 18068: ratio = 0.80; break;
						case 18069: ratio = 0.90; break;
						default: ratio = 0.50; break;
					}
				}
				if (ratio > MaxSpDrainWeaponRatio) ratio = MaxSpDrainWeaponRatio;
				p.SpDrainRatio = ratio;
			}

			// 12g. Wind SPD accessory (sub=138: 25210 風敏項鍊 / 25211 極風之戒)
			if (info.SpecialStatus == SubWindSpdAccessory || info.ItemID == 25210 || info.ItemID == 25211)
			{
				p.WindSpdBonusPct = (info.ItemID == 25211) ? 25 : 15;
			}

			// 12h. Anti-sleep bracelet (sub=202: 23315 數羊手環 / 23343 雨天手環 / 23400 可可協奏曲)
			if (info.SpecialStatus == SubAntiSleepBracelet ||
				info.ItemID == 23315 || info.ItemID == 23343 || info.ItemID == 23400)
			{
				p.IsAntiSleepBracelet = true;
			}

			// 13. Vacuum cleaner (sub=117 or name contains "吸塵器")
			if (info.SpecialStatus == SubVacuumCleaner ||
				name.IndexOf("吸塵器", StringComparison.Ordinal) >= 0)
			{
				p.IsVacuumCleaner = true;
			}

			// 14. Uncounterable weapon/equip passive & counter chance (sub=160, sub=126, or keyword)
			if (desc.IndexOf("不被反擊", StringComparison.Ordinal) >= 0 ||
				desc.IndexOf("不可反擊", StringComparison.Ordinal) >= 0 ||
				desc.IndexOf("無法反擊", StringComparison.Ordinal) >= 0 ||
				desc.IndexOf("不會被反擊", StringComparison.Ordinal) >= 0)
			{
				p.IsUncounterable = true;
			}
			else
			{
				int counterIdx = desc.IndexOf("反擊", StringComparison.Ordinal);
				if (counterIdx >= 0)
				{
					int counterPct = 0;
					if (!TryExtractPercentBefore(desc, counterIdx, out counterPct))
					{
						TryExtractPercentAfter(desc, counterIdx + 2, 10, out counterPct);
					}
					if (counterPct <= 0) counterPct = (info.SpecialStatus == SubMudBodhisattva) ? MudBodhisattvaCounterChancePct : 25;
					if (counterPct > p.CounterChancePct) p.CounterChancePct = counterPct;
				}
				if (info.SpecialStatus == SubCounterEquip && p.CounterChancePct <= 0)
				{
					int cPct = 0;
					TryExtractFirstPercent(desc, out cPct);
					p.CounterChancePct = (cPct > 0) ? cPct : 15;
				}
			}

			// 15. Lifesteal / Manasteal equipment passive
			int lsIdx = desc.IndexOf("吸血", StringComparison.Ordinal);
			if (lsIdx < 0) lsIdx = desc.IndexOf("吸收HP", StringComparison.Ordinal);
			if (lsIdx >= 0)
			{
				int lsPct = 0;
				if (!TryExtractPercentBefore(desc, lsIdx, out lsPct))
				{
					TryExtractPercentAfter(desc, lsIdx + 2, 10, out lsPct);
				}
				if (lsPct <= 0) lsPct = 10;
				p.LifestealPct = lsPct;
			}
			int msIdx = desc.IndexOf("吸魔", StringComparison.Ordinal);
			if (msIdx < 0) msIdx = desc.IndexOf("吸收SP", StringComparison.Ordinal);
			if (msIdx >= 0)
			{
				int msPct = 0;
				if (!TryExtractPercentBefore(desc, msIdx, out msPct))
				{
					TryExtractPercentAfter(desc, msIdx + 2, 10, out msPct);
				}
				if (msPct <= 0) msPct = 10;
				p.ManastealPct = msPct;
			}

			return p;
		}

		private static ParsedPassive GetParsed(ushort itemId)
		{
			if (itemId == 0) return null;
			ItemPriceInfo info = ItemDatLoader.Get(itemId);
			if (info == null) return null;
			lock (_cacheLock)
			{
				ParsedPassive cached;
				if (_cache.TryGetValue(itemId, out cached) && cached != null && object.ReferenceEquals(cached.SourceInfo, info))
				{
					return cached;
				}
				ParsedPassive parsed = Parse(info);
				_cache[itemId] = parsed;
				return parsed;
			}
		}

		public static void ResolveWeaponCrit(ushort weaponId, byte forge, ushort socketId, out double critChance, out double critMult)
		{
			critChance = 0.0;
			critMult = 1.0;

			int basePct = 0;
			bool hasHighCritMult = false;

			if (weaponId != 0)
			{
				ParsedPassive wp = GetParsed(weaponId);
				if (wp != null)
				{
					hasHighCritMult = wp.HasHighCritMult;
					if (wp.SpecialStatus == SubForgeCritHalf)
					{
						basePct = Math.Min(50, (int)forge / 2);
					}
					else if (wp.SpecialStatus == SubForgeCrit30To40A || wp.SpecialStatus == SubForgeCrit30To40B)
					{
						basePct = Math.Min(40, 30 + (int)forge / 10);
					}
					else
					{
						basePct = wp.InnateCritPct;
					}
				}
			}

			if (socketId != 0)
			{
				ParsedPassive jewel = GetParsed(socketId);
				if (jewel != null && jewel.Type == 54 && jewel.CritDiamondPct > 0)
				{
					basePct += jewel.CritDiamondPct;
				}
			}

			if (basePct > 90) basePct = 90;
			if (basePct > 0)
			{
				critChance = (double)basePct / 100.0;
				if (critChance > MaxWeaponCritChance) critChance = MaxWeaponCritChance;
				critMult = hasHighCritMult ? 3.0 : 2.0;
			}
		}

		private static ushort[] CollectPlayerEquipIds(Player p)
		{
			ushort[] ids = new ushort[6];
			if (p == null) return ids;
			for (byte slot = 1; slot <= 6; slot++)
			{
				Equip eq = p[slot];
				if (eq != null && eq.ItemID != 0)
				{
					ids[slot - 1] = eq.ItemID;
				}
			}
			return ids;
		}

		private static ushort[] CollectPetEquipIds(PetData pet)
		{
			ushort[] ids = new ushort[6];
			if (pet == null) return ids;
			for (int i = 0; i < 6; i++)
			{
				ids[i] = pet.GetEquipId(i);
			}
			return ids;
		}

		public static double GetCritDamageBonus(ushort[] equipIds)
		{
			if (equipIds == null) return 0.0;
			double bonus = 0.0;
			for (int i = 0; i < equipIds.Length; i++)
			{
				ParsedPassive p = GetParsed(equipIds[i]);
				if (p != null && p.IsCritDmgArmor)
				{
					bonus += CritDamageArmorStep;
				}
			}
			return bonus;
		}

		public static double GetPlayerCritDamageBonus(Player p)
		{
			if (p == null) return 0.0;
			return GetCritDamageBonus(CollectPlayerEquipIds(p)) + EquipmentSetHelper.EvaluatePlayer(p).CritDamageBonus;
		}

		public static double GetPetCritDamageBonus(PetData pet)
		{
			if (pet == null) return 0.0;
			return GetCritDamageBonus(CollectPetEquipIds(pet)) + EquipmentSetHelper.EvaluatePet(pet).CritDamageBonus;
		}

		public static double GetAntiSealChance(ushort[] equipIds)
		{
			if (equipIds == null) return 0.0;
			int totalPct = 0;
			for (int i = 0; i < equipIds.Length; i++)
			{
				ParsedPassive p = GetParsed(equipIds[i]);
				if (p != null && p.AntiSealPct > 0)
				{
					totalPct += p.AntiSealPct;
				}
			}
			if (totalPct <= 0) return 0.0;
			double chance = (double)totalPct / 100.0;
			return (chance > MaxAntiSealChance) ? MaxAntiSealChance : chance;
		}

		public static double GetPlayerAntiSealChance(Player p)
		{
			if (p == null) return 0.0;
			double total = GetAntiSealChance(CollectPlayerEquipIds(p)) + EquipmentSetHelper.EvaluatePlayer(p).AntiSealBonus;
			return (total > MaxAntiSealChance) ? MaxAntiSealChance : total;
		}

		public static double GetPetAntiSealChance(PetData pet)
		{
			if (pet == null) return 0.0;
			double total = GetAntiSealChance(CollectPetEquipIds(pet)) + EquipmentSetHelper.EvaluatePet(pet).AntiSealBonus;
			return (total > MaxAntiSealChance) ? MaxAntiSealChance : total;
		}

		public static double GetLowHpDamageBonus(ushort[] equipIds, int curHp, int fullHp)
		{
			if (equipIds == null || curHp <= 0 || fullHp <= 0) return 0.0;
			if ((long)curHp * 2L >= (long)fullHp) return 0.0;
			int totalPct = 0;
			for (int i = 0; i < equipIds.Length; i++)
			{
				ParsedPassive p = GetParsed(equipIds[i]);
				if (p != null && p.HasLowHpBoost && p.LowHpBoostPct > 0)
				{
					totalPct += p.LowHpBoostPct;
				}
			}
			if (totalPct <= 0) return 0.0;
			double bonus = (double)totalPct / 100.0;
			return (bonus > MaxLowHpDamageBonus) ? MaxLowHpDamageBonus : bonus;
		}

		public static double GetPlayerLowHpDamageBonus(Player p)
		{
			if (p == null || p.CurHP <= 0 || p.FullHP <= 0 || (long)p.CurHP * 2L >= (long)p.FullHP) return 0.0;
			double total = GetLowHpDamageBonus(CollectPlayerEquipIds(p), p.CurHP, p.FullHP) + EquipmentSetHelper.EvaluatePlayer(p).LowHpDamageBonus;
			return (total > MaxLowHpDamageBonus) ? MaxLowHpDamageBonus : total;
		}

		public static double GetPetLowHpDamageBonus(PetData pet)
		{
			if (pet == null || pet.CurHP <= 0 || pet.FullHP <= 0 || (long)pet.CurHP * 2L >= (long)pet.FullHP) return 0.0;
			double total = GetLowHpDamageBonus(CollectPetEquipIds(pet), pet.CurHP, pet.FullHP) + EquipmentSetHelper.EvaluatePet(pet).LowHpDamageBonus;
			return (total > MaxLowHpDamageBonus) ? MaxLowHpDamageBonus : total;
		}

		private static ushort[] CollectPlayerUndamagedEquipIds(Player p)
		{
			ushort[] ids = new ushort[6];
			if (p == null) return ids;
			for (byte slot = 1; slot <= 6; slot++)
			{
				Equip eq = p[slot];
				if (eq != null && eq.ItemID != 0 && eq.Damage < 100)
				{
					ids[slot - 1] = eq.ItemID;
				}
			}
			return ids;
		}

		private static ushort[] CollectPetUndamagedEquipIds(PetData pet)
		{
			ushort[] ids = new ushort[6];
			if (pet == null) return ids;
			for (int i = 0; i < 6; i++)
			{
				ushort iid = pet.GetEquipId(i);
				if (iid == 0) continue;
				if (pet.GetEquipDamage(i) >= 100) continue;
				ids[i] = iid;
			}
			return ids;
		}

		public static double GetDamageReduction(ushort[] equipIds, bool isMagic)
		{
			return GetDamageReductionInternal(equipIds, isMagic, Affinity.Normal, false, false);
		}

		public static double GetDamageReduction(ushort[] equipIds, bool isMagic, Affinity attackElement, bool isRanged)
		{
			return GetDamageReductionInternal(equipIds, isMagic, attackElement, isRanged, true);
		}

		private static double GetDamageReductionInternal(ushort[] equipIds, bool isMagic, Affinity attackElement, bool isRanged, bool includeElemental)
		{
			if (equipIds == null) return 0.0;
			int totalPct = 0;
			for (int i = 0; i < equipIds.Length; i++)
			{
				ParsedPassive p = GetParsed(equipIds[i]);
				if (p == null) continue;
				if (p.UniversalDmgReducePct > 0)
				{
					totalPct += p.UniversalDmgReducePct;
				}
				if (!isMagic && p.PhysicalDmgReducePct > 0)
				{
					totalPct += p.PhysicalDmgReducePct;
				}
				if (isMagic && p.MagicDmgReducePct > 0)
				{
					totalPct += p.MagicDmgReducePct;
				}
				if (includeElemental)
				{
					if (attackElement == Affinity.Fire && p.FireDmgReducePct > 0) totalPct += p.FireDmgReducePct;
					else if (attackElement == Affinity.Water && p.WaterDmgReducePct > 0) totalPct += p.WaterDmgReducePct;
					else if (attackElement == Affinity.Normal && p.NormalDmgReducePct > 0) totalPct += p.NormalDmgReducePct;
				}
				if (isRanged && p.RangedDmgReducePct > 0)
				{
					totalPct += p.RangedDmgReducePct;
				}
			}
			if (totalPct <= 0) return 0.0;
			double reduce = (double)totalPct / 100.0;
			return (reduce > MaxDamageReduction) ? MaxDamageReduction : reduce;
		}

		private static double AddSetDamageReduction(double baseReduce, EquipSetBonusResult setBonus, Affinity attackElement, bool includeElemental)
		{
			if (setBonus == null) return baseReduce;
			double total = baseReduce + setBonus.DamageReductionPct;
			if (includeElemental)
			{
				if (attackElement == Affinity.Fire) total += setBonus.FireDamageReductionPct;
				else if (attackElement == Affinity.Normal) total += setBonus.NormalElemDamageReductionPct;
			}
			return (total > MaxDamageReduction) ? MaxDamageReduction : total;
		}

		public static double GetPlayerDamageReduction(Player p, bool isMagic)
		{
			double r = GetDamageReductionInternal(CollectPlayerUndamagedEquipIds(p), isMagic, Affinity.Normal, false, false);
			return AddSetDamageReduction(r, EquipmentSetHelper.EvaluatePlayer(p), Affinity.Normal, false);
		}

		public static double GetPlayerDamageReduction(Player p, bool isMagic, Affinity attackElement, bool isRanged)
		{
			double r = GetDamageReductionInternal(CollectPlayerUndamagedEquipIds(p), isMagic, attackElement, isRanged, true);
			return AddSetDamageReduction(r, EquipmentSetHelper.EvaluatePlayer(p), attackElement, true);
		}

		public static double GetPetDamageReduction(PetData pet, bool isMagic)
		{
			double r = GetDamageReductionInternal(CollectPetUndamagedEquipIds(pet), isMagic, Affinity.Normal, false, false);
			return AddSetDamageReduction(r, EquipmentSetHelper.EvaluatePet(pet), Affinity.Normal, false);
		}

		public static double GetPetDamageReduction(PetData pet, bool isMagic, Affinity attackElement, bool isRanged)
		{
			double r = GetDamageReductionInternal(CollectPetUndamagedEquipIds(pet), isMagic, attackElement, isRanged, true);
			return AddSetDamageReduction(r, EquipmentSetHelper.EvaluatePet(pet), attackElement, true);
		}

		public static double GetPlayerRangedDamageReduction(Player p)
		{
			if (p == null) return 0.0;
			int totalPct = 0;
			for (byte slot = 1; slot <= 6; slot++)
			{
				Equip eq = p[slot];
				if (eq == null || eq.ItemID == 0 || eq.Damage >= 100) continue;
				ParsedPassive pp = GetParsed(eq.ItemID);
				if (pp != null && pp.RangedDmgReducePct > 0) totalPct += pp.RangedDmgReducePct;
			}
			if (totalPct <= 0) return 0.0;
			double red = (double)totalPct / 100.0;
			return (red > MaxDamageReduction) ? MaxDamageReduction : red;
		}

		public static double GetPetRangedDamageReduction(PetData pet)
		{
			if (pet == null) return 0.0;
			int totalPct = 0;
			for (int i = 0; i < 6; i++)
			{
				ushort iid = pet.GetEquipId(i);
				if (iid == 0 || pet.GetEquipDamage(i) >= 100) continue;
				ParsedPassive pp = GetParsed(iid);
				if (pp != null && pp.RangedDmgReducePct > 0) totalPct += pp.RangedDmgReducePct;
			}
			if (totalPct <= 0) return 0.0;
			double red = (double)totalPct / 100.0;
			return (red > MaxDamageReduction) ? MaxDamageReduction : red;
		}

		public static int GetFriendshipBroochBonusPct(ushort[] equipIds)
		{
			if (equipIds == null) return 0;
			int bestPct = 0;
			for (int i = 0; i < equipIds.Length; i++)
			{
				ParsedPassive p = GetParsed(equipIds[i]);
				if (p != null && p.IsFriendshipBrooch && p.FriendshipBroochBonusPct > bestPct)
				{
					bestPct = p.FriendshipBroochBonusPct;
				}
			}
			return bestPct;
		}

		public static int GetPetFriendshipBroochBonusPct(PetData pet)
		{
			if (pet == null || pet.Amity < 100) return 0;
			int bestPct = pet.GetFriendshipBroochBonusPct();
			for (int i = 0; i < 6; i++)
			{
				ushort iid = pet.GetEquipId(i);
				if (iid == 0 || pet.GetEquipDamage(i) >= 100) continue;
				ParsedPassive p = GetParsed(iid);
				if (p != null && p.IsFriendshipBrooch && p.FriendshipBroochBonusPct > bestPct)
				{
					bestPct = p.FriendshipBroochBonusPct;
				}
			}
			return bestPct;
		}

		public static bool HasFriendshipBrooch(ushort[] equipIds)
		{
			return GetFriendshipBroochBonusPct(equipIds) > 0;
		}

		public static bool IsFriendshipBroochActive(PetData pet)
		{
			return GetPetFriendshipBroochBonusPct(pet) > 0;
		}

		/// <summary>
		/// Checks player equip slots 1..6 for SpecialStatus == 115 (玩具木偶 / 玩具人偶) with Damage &lt; 100.
		/// </summary>
		public static bool HasDeathProtection(Player p)
		{
			if (p == null) return false;
			for (byte slot = 1; slot <= 6; slot++)
			{
				Equip eq = p[slot];
				if (eq == null || eq.ItemID == 0 || eq.Damage >= 100) continue;
				ParsedPassive pp = GetParsed(eq.ItemID);
				if (pp != null && pp.HasDeathProtection)
				{
					return true;
				}
			}
			return false;
		}

		/// <summary>
		/// Checks pet equip slots 0..5 for SpecialStatus == 115 (玩具木偶 / 玩具人偶) with Damage &lt; 100.
		/// </summary>
		public static bool HasPetDeathProtection(PetData pet)
		{
			if (pet == null) return false;
			for (int slot = 0; slot < 6; slot++)
			{
				ushort itemId = pet.GetEquipId(slot);
				if (itemId == 0) continue;
				if (pet.EquipDamages != null && slot < pet.EquipDamages.Length && pet.EquipDamages[slot] >= 100)
				{
					continue;
				}
				ParsedPassive pp = GetParsed(itemId);
				if (pp != null && pp.HasDeathProtection)
				{
					return true;
				}
			}
			return false;
		}

		/// <summary>
		/// Returns flee chance bonus (%) from equipped SpecialStatus == 116 (脫逃綁腿) in slots 1..6.
		/// </summary>
		public static int GetFleeChanceBonus(Player p)
		{
			if (p == null) return 0;
			int bonus = 0;
			for (byte slot = 1; slot <= 6; slot++)
			{
				Equip eq = p[slot];
				if (eq == null || eq.ItemID == 0 || eq.Damage >= 100) continue;
				ParsedPassive pp = GetParsed(eq.ItemID);
				if (pp != null && pp.FleeChanceBonus > 0)
				{
					bonus += pp.FleeChanceBonus;
				}
			}
			return (bonus > EscapeLeggingsFleeBonus) ? EscapeLeggingsFleeBonus : bonus;
		}

		/// <summary>
		/// Returns capture chance bonus (%) from equipped SpecialStatus == 140 (捕捉網 / 捕寵網) in slots 1..6.
		/// </summary>
		public static int GetCaptureChanceBonus(Player p)
		{
			if (p == null) return 0;
			int bonus = 0;
			for (byte slot = 1; slot <= 6; slot++)
			{
				Equip eq = p[slot];
				if (eq == null || eq.ItemID == 0 || eq.Damage >= 100) continue;
				ParsedPassive pp = GetParsed(eq.ItemID);
				if (pp != null && pp.CaptureChanceBonus > 0)
				{
					bonus += pp.CaptureChanceBonus;
				}
			}
			return (bonus > CaptureNetChanceBonus) ? CaptureNetChanceBonus : bonus;
		}

		/// <summary>
		/// Returns capture level-range bonus (+10 levels) from equipped SpecialStatus == 140 (捕捉網 / 捕寵網) with Damage &lt; 100.
		/// </summary>
		public static int GetCaptureLevelRangeBonus(Player p)
		{
			if (p == null) return 0;
			for (byte slot = 1; slot <= 6; slot++)
			{
				Equip eq = p[slot];
				if (eq == null || eq.ItemID == 0 || eq.Damage >= 100) continue;
				ParsedPassive pp = GetParsed(eq.ItemID);
				if (pp != null && pp.CaptureLevelRangeBonus > 0)
				{
					return pp.CaptureLevelRangeBonus;
				}
			}
			return 0;
		}

		public static bool IsShopDiscountVipItem(ushort itemId)
		{
			if (itemId == 0) return false;
			if (itemId == 25196 || itemId == 25202) return true;
			ParsedPassive pp = GetParsed(itemId);
			return (pp != null && pp.IsShopDiscountVip);
		}

		/// <summary>
		/// Checks equipped slots 1..6 for undamaged (Damage &lt; 100) VIP discount card (sub=135: 25196 / 25202).
		/// </summary>
		public static bool HasShopDiscountVip(Player p)
		{
			if (p == null) return false;
			for (byte slot = 1; slot <= 6; slot++)
			{
				Equip eq = p[slot];
				if (eq == null || eq.ItemID == 0 || eq.Damage >= 100) continue;
				if (IsShopDiscountVipItem(eq.ItemID)) return true;
			}
			return false;
		}

		/// <summary>
		/// Checks pet equip slots 0..5 for undamaged (Damage &lt; 100) Red Thread of Fate (sub=122: 34084 月老的紅絲線).
		/// </summary>
		public static bool HasPetNoFleeThread(PetData pet)
		{
			if (pet == null) return false;
			for (int i = 0; i < 6; i++)
			{
				ushort iid = pet.GetEquipId(i);
				if (iid == 0 || pet.GetEquipDamage(i) >= 100) continue;
				if (iid == 34084) return true;
				ParsedPassive pp = GetParsed(iid);
				if (pp != null && pp.IsPetNoFleeThread) return true;
			}
			return false;
		}

		/// <summary>
		/// Returns extra mob drop chance bonus (%) from undamaged Robbery Mask (sub=133: 25195 / 25201).
		/// </summary>
		public static int GetRobberyMaskDropBonusPct(Player p)
		{
			if (p == null) return 0;
			for (byte slot = 1; slot <= 6; slot++)
			{
				Equip eq = p[slot];
				if (eq == null || eq.ItemID == 0 || eq.Damage >= 100) continue;
				ParsedPassive pp = GetParsed(eq.ItemID);
				if (pp != null && pp.IsRobberyMask) return RobberyMaskDropChanceBonus;
			}
			return 0;
		}

		/// <summary>
		/// Returns SP-drain ratio (0.50..0.90) when wielding undamaged Tongpu weapon (sub=134: 18063 / 18066..18069).
		/// </summary>
		public static double GetPlayerSpDrainWeaponRatio(Player p)
		{
			if (p == null) return 0.0;
			Equip weapon = p[(byte)3];
			if (weapon == null || weapon.ItemID == 0 || weapon.Damage >= 100) return 0.0;
			ParsedPassive pp = GetParsed(weapon.ItemID);
			return (pp != null && pp.SpDrainRatio > 0.0) ? pp.SpDrainRatio : 0.0;
		}

		public static double GetPetSpDrainWeaponRatio(PetData pet)
		{
			if (pet == null) return 0.0;
			ushort iid = pet.GetEquipId(2);
			if (iid == 0 || pet.GetEquipDamage(2) >= 100) return 0.0;
			ParsedPassive pp = GetParsed(iid);
			return (pp != null && pp.SpDrainRatio > 0.0) ? pp.SpDrainRatio : 0.0;
		}

		public static bool ConsumePlayerSpDrainWeaponDurability(Player p, byte wear)
		{
			if (p == null || wear == 0) return false;
			Equip weapon = p[(byte)3];
			if (weapon == null || weapon.ItemID == 0 || weapon.Damage >= 100) return false;
			ParsedPassive pp = GetParsed(weapon.ItemID);
			if (pp == null || pp.SpDrainRatio <= 0.0) return false;
			byte next = (byte)Math.Min(100, (int)weapon.Damage + (int)wear);
			if (next == weapon.Damage) return false;
			weapon.Damage = next;
			Action<uint, Player> dirtyCb = Player.OnPlayerDirty;
			if (dirtyCb != null && p.CharID > 0)
			{
				try { dirtyCb(p.CharID, p); } catch { }
			}
			return true;
		}

		public static bool ConsumePetSpDrainWeaponDurability(PetData pet, byte wear)
		{
			if (pet == null || wear == 0 || pet.EquipDamages == null || pet.EquipDamages.Length <= 2) return false;
			ushort iid = pet.GetEquipId(2);
			if (iid == 0 || pet.EquipDamages[2] >= 100) return false;
			ParsedPassive pp = GetParsed(iid);
			if (pp == null || pp.SpDrainRatio <= 0.0) return false;
			byte next = (byte)Math.Min(100, (int)pet.EquipDamages[2] + (int)wear);
			if (next == pet.EquipDamages[2]) return false;
			pet.EquipDamages[2] = next;
			return true;
		}

		public static bool ConsumePlayerMudBodhisattvaOnCounter(Player p, byte wear)
		{
			if (p == null || wear == 0) return false;
			for (byte slot = 1; slot <= 6; slot++)
			{
				Equip eq = p[slot];
				if (eq == null || eq.ItemID == 0 || eq.Damage >= 100) continue;
				ParsedPassive pp = GetParsed(eq.ItemID);
				if (pp != null && pp.IsMudBodhisattvaCounter)
				{
					eq.Damage = (byte)Math.Min(100, (int)eq.Damage + (int)wear);
					Action<uint, Player> dirtyCb = Player.OnPlayerDirty;
					if (dirtyCb != null && p.CharID > 0)
					{
						try { dirtyCb(p.CharID, p); } catch { }
					}
					return true;
				}
			}
			return false;
		}

		public static bool ConsumePetMudBodhisattvaOnCounter(PetData pet, byte wear)
		{
			if (pet == null || wear == 0 || pet.EquipDamages == null) return false;
			int len = Math.Min(6, pet.EquipDamages.Length);
			for (int i = 0; i < len; i++)
			{
				ushort iid = pet.GetEquipId(i);
				if (iid == 0 || pet.EquipDamages[i] >= 100) continue;
				ParsedPassive pp = GetParsed(iid);
				if (pp != null && pp.IsMudBodhisattvaCounter)
				{
					pet.EquipDamages[i] = (byte)Math.Min(100, (int)pet.EquipDamages[i] + (int)wear);
					return true;
				}
			}
			return false;
		}

		public static int GetPlayerWindSpdBonusPct(Player p)
		{
			if (p == null || p.Element != Affinity.Wind) return 0;
			int pct = 0;
			for (byte slot = 1; slot <= 6; slot++)
			{
				Equip eq = p[slot];
				if (eq == null || eq.ItemID == 0 || eq.Damage >= 100) continue;
				ParsedPassive pp = GetParsed(eq.ItemID);
				if (pp != null && pp.WindSpdBonusPct > 0) pct += pp.WindSpdBonusPct;
			}
			return (pct > 40) ? 40 : pct;
		}

		public static int GetPetWindSpdBonusPct(PetData pet)
		{
			if (pet == null || pet.Element != Affinity.Wind) return 0;
			int pct = 0;
			for (int i = 0; i < 6; i++)
			{
				ushort iid = pet.GetEquipId(i);
				if (iid == 0 || pet.GetEquipDamage(i) >= 100) continue;
				ParsedPassive pp = GetParsed(iid);
				if (pp != null && pp.WindSpdBonusPct > 0) pct += pp.WindSpdBonusPct;
			}
			return (pct > 40) ? 40 : pct;
		}

		private static byte ResolveWeaponItemType(ushort weaponId, byte fallbackType)
		{
			if (weaponId != 0)
			{
				ItemPriceInfo info = ItemDatLoader.Get(weaponId);
				if (info != null && info.Type != 0) return info.Type;
			}
			return fallbackType;
		}

		/// <summary>
		/// Returns weapon-type damage boost ratio (0.0..0.30) from sub=167 (bow) and sub=181 (blade/sword/gun).
		/// </summary>
		public static double GetPlayerWeaponTypeDamageBonus(Player p)
		{
			if (p == null) return 0.0;
			Equip weapon = p[(byte)3];
			if (weapon == null || weapon.ItemID == 0 || weapon.Damage >= 100) return 0.0;
			byte wType = ResolveWeaponItemType(weapon.ItemID, (byte)weapon.Type);
			bool isBow = (wType == 4);
			bool isSwordGun = (wType == 1 || wType == 2 || wType == 11);
			bool isBladeClub = (wType == 1 || wType == 9);
			bool isSpear = (wType == 3);
			if (!isBow && !isSwordGun && !isBladeClub && !isSpear) return 0.0;
			int totalPct = 0;
			for (byte slot = 1; slot <= 6; slot++)
			{
				Equip eq = p[slot];
				if (eq == null || eq.ItemID == 0 || eq.Damage >= 100) continue;
				ParsedPassive pp = GetParsed(eq.ItemID);
				if (pp == null) continue;
				if (isBow && pp.BowDmgBoostPct > 0) totalPct += pp.BowDmgBoostPct;
				if (isSwordGun && pp.SwordGunDmgBoostPct > 0) totalPct += pp.SwordGunDmgBoostPct;
			}
			double bonus = (double)totalPct / 100.0;
			EquipSetBonusResult setBonus = EquipmentSetHelper.EvaluatePlayer(p);
			if (isSwordGun) bonus += setBonus.WeaponTypeBonusSwordGun;
			if (isBladeClub) bonus += setBonus.WeaponTypeBonusBladeClub;
			if (isSpear) bonus += setBonus.WeaponTypeBonusSpear;
			if (bonus <= 0.0) return 0.0;
			return (bonus > MaxWeaponTypeDamageBonus) ? MaxWeaponTypeDamageBonus : bonus;
		}

		public static double GetPetWeaponTypeDamageBonus(PetData pet)
		{
			if (pet == null) return 0.0;
			ushort weaponId = pet.GetEquipId(2);
			if (weaponId == 0 || pet.GetEquipDamage(2) >= 100) return 0.0;
			byte wType = ResolveWeaponItemType(weaponId, 0);
			bool isBow = (wType == 4);
			bool isSwordGun = (wType == 1 || wType == 2 || wType == 11);
			bool isBladeClub = (wType == 1 || wType == 9);
			bool isSpear = (wType == 3);
			if (!isBow && !isSwordGun && !isBladeClub && !isSpear) return 0.0;
			int totalPct = 0;
			for (int i = 0; i < 6; i++)
			{
				ushort iid = pet.GetEquipId(i);
				if (iid == 0 || pet.GetEquipDamage(i) >= 100) continue;
				ParsedPassive pp = GetParsed(iid);
				if (pp == null) continue;
				if (isBow && pp.BowDmgBoostPct > 0) totalPct += pp.BowDmgBoostPct;
				if (isSwordGun && pp.SwordGunDmgBoostPct > 0) totalPct += pp.SwordGunDmgBoostPct;
			}
			double bonus = (double)totalPct / 100.0;
			EquipSetBonusResult setBonus = EquipmentSetHelper.EvaluatePet(pet);
			if (isSwordGun) bonus += setBonus.WeaponTypeBonusSwordGun;
			if (isBladeClub) bonus += setBonus.WeaponTypeBonusBladeClub;
			if (isSpear) bonus += setBonus.WeaponTypeBonusSpear;
			if (bonus <= 0.0) return 0.0;
			return (bonus > MaxWeaponTypeDamageBonus) ? MaxWeaponTypeDamageBonus : bonus;
		}

		public static int GetPlayerBowFlatDamageBonus(Player p)
		{
			if (p == null) return 0;
			Equip weapon = p[(byte)3];
			if (weapon == null || weapon.ItemID == 0 || weapon.Damage >= 100) return 0;
			byte wType = ResolveWeaponItemType(weapon.ItemID, (byte)weapon.Type);
			if (wType != 4) return 0;
			return EquipmentSetHelper.EvaluatePlayer(p).BowFlatDamageBonus;
		}

		public static int GetPetBowFlatDamageBonus(PetData pet)
		{
			if (pet == null) return 0;
			ushort weaponId = pet.GetEquipId(2);
			if (weaponId == 0 || pet.GetEquipDamage(2) >= 100) return 0;
			byte wType = ResolveWeaponItemType(weaponId, 0);
			if (wType != 4) return 0;
			return EquipmentSetHelper.EvaluatePet(pet).BowFlatDamageBonus;
		}

		/// <summary>
		/// Checks player equip slots 1..6 for undamaged anti-sleep bracelet (sub=202: 23315/23343/23400)
		/// with SewID == 0 (changing bracelet appearance disables the effect per official description).
		/// </summary>
		public static bool HasPlayerAntiSleep(Player p)
		{
			if (p == null) return false;
			for (byte slot = 1; slot <= 6; slot++)
			{
				Equip eq = p[slot];
				if (eq == null || eq.ItemID == 0 || eq.Damage >= 100 || eq.SewID != 0) continue;
				ParsedPassive pp = GetParsed(eq.ItemID);
				if (pp != null && pp.IsAntiSleepBracelet) return true;
			}
			return false;
		}

		/// <summary>
		/// Checks pet equip slots 0..5 for undamaged anti-sleep bracelet (sub=202) with EquipSewIds[i] == 0.
		/// </summary>
		public static bool HasPetAntiSleep(PetData pet)
		{
			if (pet == null) return false;
			for (int i = 0; i < 6; i++)
			{
				ushort iid = pet.GetEquipId(i);
				if (iid == 0 || pet.GetEquipDamage(i) >= 100) continue;
				if (pet.EquipSewIds != null && i < pet.EquipSewIds.Length && pet.EquipSewIds[i] != 0) continue;
				ParsedPassive pp = GetParsed(iid);
				if (pp != null && pp.IsAntiSleepBracelet) return true;
			}
			return false;
		}

		/// <summary>
		/// Returns EXP multiplier (1.5x) and equip slot (1..6) for SpecialStatus == 127/126 (笑臉泥菩薩 / 泥菩薩)
		/// when Damage &lt; 100. Returns 1.0 and wearSlot = 0 if not equipped or broken (Damage &gt;= 100).
		/// </summary>
		public static double GetEquipExpMultiplier(Player p, out byte wearSlot)
		{
			wearSlot = 0;
			if (p == null) return 1.0;
			for (byte slot = 1; slot <= 6; slot++)
			{
				Equip eq = p[slot];
				if (eq == null || eq.ItemID == 0 || eq.Damage >= 100) continue;
				ParsedPassive pp = GetParsed(eq.ItemID);
				if (pp != null && pp.ExpMultiplier > 1.0)
				{
					wearSlot = slot;
					return pp.ExpMultiplier;
				}
			}
			return 1.0;
		}

		/// <summary>
		/// Returns EXP multiplier (1.5x) and 0-based equip index (0..5) for pet equips with SpecialStatus == 127/126
		/// (笑臉泥菩薩 / 泥菩薩) when Damage &lt; 100. Returns 1.0 and equipIdx = -1 if not equipped or broken.
		/// </summary>
		public static double GetPetEquipExpMultiplier(PetData pet, out int equipIdx)
		{
			equipIdx = -1;
			if (pet == null || pet.EquipIds == null) return 1.0;
			int len = Math.Min(6, pet.EquipIds.Length);
			for (int i = 0; i < len; i++)
			{
				ushort iid = pet.EquipIds[i];
				if (iid == 0) continue;
				byte dmg = pet.GetEquipDamage(i);
				if (dmg >= 100) continue;
				ParsedPassive pp = GetParsed(iid);
				if (pp != null && pp.ExpMultiplier > 1.0)
				{
					equipIdx = i;
					return pp.ExpMultiplier;
				}
			}
			return 1.0;
		}

		/// <summary>
		/// Checks player equip slots 1..6 for Vacuum Cleaner (byte[47] == 117 or name containing "吸塵器") with Damage &lt; 100.
		/// </summary>
		public static bool HasVacuumCleaner(Player p)
		{
			if (p == null) return false;
			for (byte slot = 1; slot <= 6; slot++)
			{
				Equip eq = p[slot];
				if (eq == null || eq.ItemID == 0 || eq.Damage >= 100) continue;
				ParsedPassive pp = GetParsed(eq.ItemID);
				if (pp != null && pp.IsVacuumCleaner)
				{
					return true;
				}
				if (!string.IsNullOrEmpty(eq.Name) && eq.Name.IndexOf("吸塵器", StringComparison.Ordinal) >= 0)
				{
					return true;
				}
			}
			return false;
		}

		/// <summary>
		/// Returns true for special charms/accessories exempt from random post-battle durability wear
		/// (e.g. Mud Bodhisattva 127/126 which has its own per-win wear, Vacuum Cleaner, Capture Net, etc.).
		/// </summary>
		public static bool IsDurabilityExemptEquip(ushort itemId)
		{
			if (itemId == 0) return true;
			ParsedPassive pp = GetParsed(itemId);
			if (pp == null) return false;
			byte st = pp.SpecialStatus;
			return st == SubDeathProtection ||
				st == SubEscapeLeggings ||
				st == SubVacuumCleaner ||
				st == SubPetNoFleeThread ||
				st == SubMudBodhisattva ||
				st == SubSmilingMudBodhisattva ||
				st == SubShopDiscountVip ||
				st == SubFriendshipBrooch ||
				st == SubCaptureNet ||
				pp.IsVacuumCleaner;
		}

		public static double GetCounterChance(ushort[] equipIds)
		{
			if (equipIds == null) return 0.0;
			int totalPct = 0;
			for (int i = 0; i < equipIds.Length; i++)
			{
				ParsedPassive pp = GetParsed(equipIds[i]);
				if (pp != null && pp.CounterChancePct > 0)
				{
					totalPct += pp.CounterChancePct;
				}
			}
			if (totalPct <= 0) return 0.0;
			double chance = (double)totalPct / 100.0;
			return (chance > MaxCounterChance) ? MaxCounterChance : chance;
		}

		public static double GetPlayerCounterChance(Player p)
		{
			if (p == null) return 0.0;
			ushort[] ids = new ushort[6];
			for (byte slot = 1; slot <= 6; slot++)
			{
				Equip eq = p[slot];
				if (eq != null && eq.ItemID != 0 && eq.Damage < 100)
				{
					ids[slot - 1] = eq.ItemID;
				}
			}
			double total = GetCounterChance(ids) + EquipmentSetHelper.EvaluatePlayer(p).CounterChanceBonus;
			return (total > MaxCounterChance) ? MaxCounterChance : total;
		}

		public static double GetPetCounterChance(PetData pet)
		{
			if (pet == null) return 0.0;
			ushort[] ids = new ushort[6];
			for (int i = 0; i < 6; i++)
			{
				ushort itemId = pet.GetEquipId(i);
				if (itemId == 0) continue;
				if (pet.EquipDamages != null && i < pet.EquipDamages.Length && pet.EquipDamages[i] >= 100) continue;
				ids[i] = itemId;
			}
			double total = GetCounterChance(ids) + EquipmentSetHelper.EvaluatePet(pet).CounterChanceBonus;
			return (total > MaxCounterChance) ? MaxCounterChance : total;
		}

		private static bool IsRangedWeaponItem(ushort itemId)
		{
			if (itemId == 0) return false;
			ItemPriceInfo info = ItemDatLoader.Get(itemId);
			if (info == null) return false;
			if (info.Type == 4 || info.Type == 11) return true;
			if (!string.IsNullOrEmpty(info.Name) && info.Name.IndexOf("火箭筒", StringComparison.Ordinal) >= 0) return true;
			return false;
		}

		public static bool HasUncounterableWeapon(Player p)
		{
			if (p == null) return false;
			Equip weapon = p[(byte)3];
			if (weapon != null && weapon.ItemID != 0 && weapon.Damage < 100)
			{
				if (IsRangedWeaponItem(weapon.ItemID)) return true;
				if ((byte)weapon.Type == 4 || (byte)weapon.Type == 11) return true;
			}
			for (byte slot = 1; slot <= 6; slot++)
			{
				Equip eq = p[slot];
				if (eq == null || eq.ItemID == 0 || eq.Damage >= 100) continue;
				ParsedPassive pp = GetParsed(eq.ItemID);
				if (pp != null && pp.IsUncounterable) return true;
			}
			return false;
		}

		public static bool HasPetUncounterableWeapon(PetData pet)
		{
			if (pet == null) return false;
			ushort weaponId = pet.GetEquipId(2);
			if (weaponId != 0 && (pet.EquipDamages == null || pet.EquipDamages.Length <= 2 || pet.EquipDamages[2] < 100))
			{
				if (IsRangedWeaponItem(weaponId)) return true;
			}
			for (int i = 0; i < 6; i++)
			{
				ushort itemId = pet.GetEquipId(i);
				if (itemId == 0) continue;
				if (pet.EquipDamages != null && i < pet.EquipDamages.Length && pet.EquipDamages[i] >= 100) continue;
				ParsedPassive pp = GetParsed(itemId);
				if (pp != null && pp.IsUncounterable) return true;
			}
			return false;
		}

		public static double GetLifestealRatio(ushort[] equipIds)
		{
			if (equipIds == null) return 0.0;
			int totalPct = 0;
			for (int i = 0; i < equipIds.Length; i++)
			{
				ParsedPassive pp = GetParsed(equipIds[i]);
				if (pp != null && pp.LifestealPct > 0)
				{
					totalPct += pp.LifestealPct;
				}
			}
			if (totalPct <= 0) return 0.0;
			double ratio = (double)totalPct / 100.0;
			return (ratio > MaxDrainRatio) ? MaxDrainRatio : ratio;
		}

		public static double GetPlayerLifestealRatio(Player p)
		{
			if (p == null) return 0.0;
			ushort[] ids = new ushort[6];
			for (byte slot = 1; slot <= 6; slot++)
			{
				Equip eq = p[slot];
				if (eq != null && eq.ItemID != 0 && eq.Damage < 100) ids[slot - 1] = eq.ItemID;
			}
			return GetLifestealRatio(ids);
		}

		public static double GetPetLifestealRatio(PetData pet)
		{
			if (pet == null) return 0.0;
			ushort[] ids = new ushort[6];
			for (int i = 0; i < 6; i++)
			{
				ushort itemId = pet.GetEquipId(i);
				if (itemId == 0) continue;
				if (pet.EquipDamages != null && i < pet.EquipDamages.Length && pet.EquipDamages[i] >= 100) continue;
				ids[i] = itemId;
			}
			return GetLifestealRatio(ids);
		}

		public static double GetManastealRatio(ushort[] equipIds)
		{
			if (equipIds == null) return 0.0;
			int totalPct = 0;
			for (int i = 0; i < equipIds.Length; i++)
			{
				ParsedPassive pp = GetParsed(equipIds[i]);
				if (pp != null && pp.ManastealPct > 0)
				{
					totalPct += pp.ManastealPct;
				}
			}
			if (totalPct <= 0) return 0.0;
			double ratio = (double)totalPct / 100.0;
			return (ratio > MaxDrainRatio) ? MaxDrainRatio : ratio;
		}

		public static double GetPlayerManastealRatio(Player p)
		{
			if (p == null) return 0.0;
			ushort[] ids = new ushort[6];
			for (byte slot = 1; slot <= 6; slot++)
			{
				Equip eq = p[slot];
				if (eq != null && eq.ItemID != 0 && eq.Damage < 100) ids[slot - 1] = eq.ItemID;
			}
			return GetManastealRatio(ids);
		}

		public static double GetPetManastealRatio(PetData pet)
		{
			if (pet == null) return 0.0;
			ushort[] ids = new ushort[6];
			for (int i = 0; i < 6; i++)
			{
				ushort itemId = pet.GetEquipId(i);
				if (itemId == 0) continue;
				if (pet.EquipDamages != null && i < pet.EquipDamages.Length && pet.EquipDamages[i] >= 100) continue;
				ids[i] = itemId;
			}
			return GetManastealRatio(ids);
		}
	}
}
