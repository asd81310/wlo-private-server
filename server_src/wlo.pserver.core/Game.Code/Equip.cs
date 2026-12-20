using System;
using System.Collections.Generic;
using DataFiles;
using Network;

namespace Game.Code
{
	public class Equip : Item
	{
		private static int GetRawStatBonus(PhxItemInfo d, byte statType)
		{
			int num = 0;
			if (d != null && d.StatusType != null && d.StatusUp != null)
			{
				int len = Math.Min(d.StatusType.Length, d.StatusUp.Length);
				for (int i = 0; i < len; i++)
				{
					if (d.StatusType[i] == statType && d.StatusUp[i] > 0)
					{
						num += d.StatusUp[i] - 100;
					}
				}
			}
			return num;
		}

		private int GetStatBonus(byte statType)
		{
			PhxItemInfo d = base.RawData;
			int num = GetRawStatBonus(d, statType);

			// Forge bonus: aLogin.exe (0x0066bcdf..0x0066bd50) adds +Forge*2 if 1 positive stat, or +Forge*1 per stat if 2+ positive stats
			if (base.Forge > 0 && num > 0)
			{
				int posStatSlots = 0;
				if (d != null && d.StatusType != null && d.StatusUp != null)
				{
					int len = Math.Min(d.StatusType.Length, d.StatusUp.Length);
					for (int i = 0; i < len; i++)
					{
						ushort st = d.StatusType[i];
						if ((st == 207 || st == 208 || st == 210 || st == 211 || st == 214 || st == 215 || st == 216) && d.StatusUp[i] > 100)
						{
							posStatSlots++;
						}
					}
				}
				num += (posStatSlots <= 1) ? ((int)base.Forge * 2) : (int)base.Forge;
			}

			// Forge passive bonuses:
			// - SpecialStatus == 182: extra MaxHP +2 per forge level (cap +200)
			// - SpecialStatus == 172: extra SPD +1 per +2 forge levels (cap +50)
			// - SpecialStatus == 184: extra +1 per +2 forge levels to each non-zero native stat (cap +50 each)
			if (base.Forge > 0 && base.ItemID != 0 && Item.SpecialStatusResolver != null)
			{
				byte spStatus = Item.SpecialStatusResolver(base.ItemID);
				if (spStatus == 182 && statType == 207)
				{
					num += Math.Min(200, (int)base.Forge * 2);
				}
				else if (spStatus == 172 && statType == 214)
				{
					num += Math.Min(50, (int)base.Forge / 2);
				}
				else if (spStatus == 184 && GetRawStatBonus(d, statType) != 0)
				{
					num += Math.Min(50, (int)base.Forge / 2);
				}
			}

			// Socketed gem / diamond bonus
			num += GetSocketStatBonus(statType);

			// Plan B dual-layer Chaos Crystal / Limit Magic Stone bonus
			// (BombID stores stage 1..16 -> 61063..61078 [+6..+96], 17..32 -> 61084..61099 [+102..+192])
			num += GetChaosCrystalBonus(statType);

			return num;
		}

		public int GetChaosCrystalBonus(byte statType)
		{
			if (base.BombID == 0)
			{
				return 0;
			}
			int stage = (base.BombID > 32) ? 32 : (int)base.BombID;
			int totalPts = stage * 6;
			return DistributeCombatStatBonus(base.RawData, statType, totalPts);
		}

		private static int DistributeCombatStatBonus(PhxItemInfo d, byte statType, int totalPts)
		{
			if (totalPts <= 0)
			{
				return 0;
			}
			byte[] combatStats = new byte[5] { 210, 211, 214, 215, 216 };
			int isCombatIdx = -1;
			int posCount = 0;
			int firstPosIdx = -1;
			for (int i = 0; i < combatStats.Length; i++)
			{
				if (combatStats[i] == statType) isCombatIdx = i;
				if (GetRawStatBonus(d, combatStats[i]) > 0)
				{
					if (firstPosIdx < 0) firstPosIdx = i;
					posCount++;
				}
			}
			if (isCombatIdx >= 0)
			{
				if (posCount > 0 && GetRawStatBonus(d, statType) > 0)
				{
					int add = totalPts / posCount;
					if (isCombatIdx == firstPosIdx) add += totalPts % posCount;
					return add;
				}
				else if (posCount == 0 && statType == 210)
				{
					return totalPts;
				}
			}
			return 0;
		}

		public int GetSocketStatBonus(byte statType)
		{
			if (base.SocketID == 0 || Item.ItemResolver == null)
			{
				return 0;
			}
			PhxItemInfo jewel = Item.ItemResolver(base.SocketID);
			if (jewel == null)
			{
				return 0;
			}
			int direct = GetRawStatBonus(jewel, statType);
			if (direct > 0)
			{
				return direct;
			}
			if (jewel.ItemType == 52)
			{
				// 彩鑽: total attribute bonus = Rank * 2, distributed across positive combat stats
				int totalPts = Math.Max(1, (int)jewel.rank) * 2;
				return DistributeCombatStatBonus(base.RawData, statType, totalPts);
			}
			return 0;
		}

		public int HP { get { return GetStatBonus(207); } }
		public int SP { get { return GetStatBonus(208); } }
		public int ATK { get { return GetStatBonus(210); } }
		public int DEF { get { return GetStatBonus(211); } }
		public int MAT { get { return GetStatBonus(215); } }
		public int MDF { get { return GetStatBonus(216); } }
		public int SPD { get { return GetStatBonus(214); } }

		public int Resist
		{
			get
			{
				return 0;
			}
		}

		public int Crit
		{
			get
			{
				return 0;
			}
		}

		public IEnumerable<byte> ToArray()
		{
			if (base.ItemID == 0)
			{
				return null;
			}
			byte[] buf = new byte[19];
			BitConverter.GetBytes(base.ItemID).CopyTo(buf, 0);
			buf[2] = base.Damage;
			return buf;
		}
	}
}
