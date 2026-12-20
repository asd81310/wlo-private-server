using System;
using System.Collections.Generic;
using DataFiles;
using Network;

namespace Game.Code
{
	public class Equip : Item
	{
		public static int ComputeRawStatBonus(PhxItemInfo d, byte statType)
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

		private static int GetRawStatBonus(PhxItemInfo d, byte statType)
		{
			return ComputeRawStatBonus(d, statType);
		}

		public static int ComputeStatBonus(
			PhxItemInfo d,
			ushort itemId,
			byte forge,
			ushort socketId,
			byte bombId,
			byte damage,
			byte statType,
			int socketMultiplier = 1,
			Func<ushort, PhxItemInfo> itemResolver = null,
			Func<ushort, byte> specialStatusResolver = null)
		{
			if (itemId == 0 || damage >= 100 || d == null)
			{
				return 0;
			}

			int num = ComputeRawStatBonus(d, statType);

			// Forge bonus: aLogin.exe (0x0066bcdf..0x0066bd50) adds +Forge*2 if 1 positive stat, or +Forge*1 per stat if 2+ positive stats
			if (forge > 0 && num > 0)
			{
				int posStatSlots = 0;
				if (d.StatusType != null && d.StatusUp != null)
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
			if (forge > 0)
			{
				byte spStatus = 0;
				if (specialStatusResolver != null) spStatus = specialStatusResolver(itemId);
				if (spStatus == 0 && Item.SpecialStatusResolver != null) spStatus = Item.SpecialStatusResolver(itemId);
				if (spStatus == 182 && statType == 207)
				{
					num += Math.Min(200, (int)forge * 2);
				}
				else if (spStatus == 172 && statType == 214)
				{
					num += Math.Min(50, (int)forge / 2);
				}
				else if (spStatus == 184 && ComputeRawStatBonus(d, statType) != 0)
				{
					num += Math.Min(50, (int)forge / 2);
				}
			}

			// Socketed gem / diamond bonus (optionally doubled by DoubleSocketStats sets)
			int sockMult = (socketMultiplier < 1) ? 1 : socketMultiplier;
			num += ComputeSocketStatBonus(d, socketId, statType, damage, itemResolver) * sockMult;

			// Plan B dual-layer Chaos Crystal / Limit Magic Stone bonus
			// (BombID stores stage 1..16 -> 61063..61078 [+6..+96], 17..32 -> 61084..61099 [+102..+192])
			num += ComputeChaosCrystalBonus(d, bombId, statType, damage);

			return num;
		}

		public static int ComputeChaosCrystalBonus(PhxItemInfo equipData, byte bombId, byte statType, byte damage = 0)
		{
			if (damage >= 100 || bombId == 0)
			{
				return 0;
			}
			int stage = (bombId > 32) ? 32 : (int)bombId;
			int totalPts = stage * 6;
			return DistributeCombatStatBonus(equipData, statType, totalPts);
		}

		public static int ComputeSocketStatBonus(PhxItemInfo equipData, ushort socketId, byte statType, byte damage = 0, Func<ushort, PhxItemInfo> itemResolver = null)
		{
			if (damage >= 100 || socketId == 0)
			{
				return 0;
			}
			Func<ushort, PhxItemInfo> resolver = (itemResolver != null) ? itemResolver : Item.ItemResolver;
			if (resolver == null)
			{
				return 0;
			}
			PhxItemInfo jewel = resolver(socketId);
			if (jewel == null)
			{
				return 0;
			}
			int direct = ComputeRawStatBonus(jewel, statType);
			if (direct > 0)
			{
				return direct;
			}
			if (jewel.ItemType == 52)
			{
				// 彩鑽: total attribute bonus = Rank * 2, distributed across positive combat stats
				int totalPts = Math.Max(1, (int)jewel.rank) * 2;
				return DistributeCombatStatBonus(equipData, statType, totalPts);
			}
			return 0;
		}

		public static int GetWindAccessorySpdBonusPct(ushort itemId, Func<ushort, byte> specialStatusResolver = null)
		{
			if (itemId == 0) return 0;
			if (itemId == 25211) return 25;
			if (itemId == 25210) return 15;
			byte spStatus = 0;
			if (specialStatusResolver != null) spStatus = specialStatusResolver(itemId);
			if (spStatus == 0 && Item.SpecialStatusResolver != null) spStatus = Item.SpecialStatusResolver(itemId);
			return (spStatus == 138) ? 15 : 0;
		}

		public static int ComputeWindSpdBonusPct(Affinity element, ushort[] equipIds, byte[] equipDamages, Func<ushort, byte> specialStatusResolver = null)
		{
			if (element != Affinity.Wind || equipIds == null) return 0;
			int windPct = 0;
			for (int i = 0; i < equipIds.Length; i++)
			{
				ushort iid = equipIds[i];
				if (iid == 0) continue;
				if (equipDamages != null && i < equipDamages.Length && equipDamages[i] >= 100) continue;
				windPct += GetWindAccessorySpdBonusPct(iid, specialStatusResolver);
			}
			return (windPct > 40) ? 40 : windPct;
		}

		public static int ComputeWindSpdBonus(Affinity element, int baseSpd, ushort[] equipIds, byte[] equipDamages, Func<ushort, byte> specialStatusResolver = null)
		{
			int windPct = ComputeWindSpdBonusPct(element, equipIds, equipDamages, specialStatusResolver);
			if (windPct <= 0) return 0;
			return Math.Max(1, (int)Math.Round((double)Math.Max(1, baseSpd) * (double)windPct / 100.0));
		}

		private int GetStatBonus(byte statType)
		{
			return ComputeStatBonus(base.RawData, base.ItemID, base.Forge, base.SocketID, base.BombID, base.Damage, statType, 1, Item.ItemResolver, Item.SpecialStatusResolver);
		}

		public int GetChaosCrystalBonus(byte statType)
		{
			return ComputeChaosCrystalBonus(base.RawData, base.BombID, statType, base.Damage);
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
				if (ComputeRawStatBonus(d, combatStats[i]) > 0)
				{
					if (firstPosIdx < 0) firstPosIdx = i;
					posCount++;
				}
			}
			if (isCombatIdx >= 0)
			{
				if (posCount > 0 && ComputeRawStatBonus(d, statType) > 0)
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
			return ComputeSocketStatBonus(base.RawData, base.SocketID, statType, base.Damage, Item.ItemResolver);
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
