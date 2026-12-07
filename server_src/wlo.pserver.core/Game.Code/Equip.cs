using System;
using System.Collections.Generic;
using DataFiles;
using Network;

namespace Game.Code
{
	public class Equip : Item
	{
		private int GetStatBonus(byte statType)
		{
			int num = 0;
			PhxItemInfo d = base.RawData;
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
