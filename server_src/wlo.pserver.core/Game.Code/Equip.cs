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

		public static int ComputeStatBonus(
			PhxItemInfo d,
			ushort itemId,
			byte forge,
			byte bombId,
			ushort socketId,
			int socketMult,
			byte statType,
			Func<ushort, PhxItemInfo> itemResolver,
			Func<ushort, byte> specialStatusResolver)
		{
			int num = GetRawStatBonus(d, statType);

			// Forge bonus: aLogin.exe (0x0066bcdf..0x0066bd50) adds +Forge*2 if 1 positive stat, or +Forge*1 per stat if 2+ positive stats
			if (forge > 0 && num > 0)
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
				num += (posStatSlots <= 1) ? ((int)forge * 2) : (int)forge;
			}

			// Forge passive bonuses:
			// - SpecialStatus == 182: extra MaxHP +2 per forge level (cap +200)
			// - SpecialStatus == 172: extra SPD +1 per +2 forge levels (cap +50)
			// - SpecialStatus == 184: extra +1 per +2 forge levels to each non-zero native stat (cap +50 each)
			if (forge > 0 && itemId != 0 && specialStatusResolver != null)
			{
				byte spStatus = specialStatusResolver(itemId);
				if (spStatus == 182 && statType == 207)
				{
					num += Math.Min(200, (int)forge * 2);
				}
				else if (spStatus == 172 && statType == 214)
				{
					num += Math.Min(50, (int)forge / 2);
				}
				else if (spStatus == 184 && GetRawStatBonus(d, statType) != 0)
				{
					num += Math.Min(50, (int)forge / 2);
				}
			}

			// Socketed gem / diamond bonus
			int sMult = (socketMult > 0) ? socketMult : 1;
			num += ComputeSocketStatBonus(d, socketId, statType, itemResolver) * sMult;

			// Plan B dual-layer Chaos Crystal / Limit Magic Stone bonus
			// (BombID stores stage 1..16 -> 61063..61078 [+6..+96], 17..32 -> 61084..61099 [+102..+192])
			num += ComputeChaosCrystalBonus(d, bombId, statType);

			return num;
		}

		private int GetStatBonus(byte statType)
		{
			return ComputeStatBonus(base.RawData, base.ItemID, base.Forge, base.BombID, base.SocketID, 1, statType, Item.ItemResolver, Item.SpecialStatusResolver);
		}

		public static int ComputeChaosCrystalBonus(PhxItemInfo d, byte bombId, byte statType)
		{
			if (bombId == 0)
			{
				return 0;
			}
			int stage = (bombId > 32) ? 32 : (int)bombId;
			int totalPts = stage * 6;
			return DistributeCombatStatBonus(d, statType, totalPts);
		}

		public int GetChaosCrystalBonus(byte statType)
		{
			return ComputeChaosCrystalBonus(base.RawData, base.BombID, statType);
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

		public static int ComputeSocketStatBonus(PhxItemInfo d, ushort socketId, byte statType, Func<ushort, PhxItemInfo> itemResolver)
		{
			if (socketId == 0 || itemResolver == null)
			{
				return 0;
			}
			PhxItemInfo jewel = itemResolver(socketId);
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
				return DistributeCombatStatBonus(d, statType, totalPts);
			}
			return 0;
		}

		public int GetSocketStatBonus(byte statType)
		{
			return ComputeSocketStatBonus(base.RawData, base.SocketID, statType, Item.ItemResolver);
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
