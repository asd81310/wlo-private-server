using System.Collections.Generic;
using Network;

namespace Game.Code
{
	public class Equip : Item
	{
		private int GetStatBonus(byte statType)
		{
			int num = 0;
			if (base.Data != null && base.Data.StatusType != null && base.Data.StatusUp != null)
			{
				if (base.Data.StatusType.Length > 0 && base.Data.StatusType[0] == statType && base.Data.StatusUp[0] > 0)
				{
					num += (base.Data.StatusUp[0] >= 100 ? base.Data.StatusUp[0] - 100 : base.Data.StatusUp[0]);
				}
				if (base.Data.StatusType.Length > 1 && base.Data.StatusType[1] == statType && base.Data.StatusUp[1] > 0)
				{
					num += (base.Data.StatusUp[1] >= 100 ? base.Data.StatusUp[1] - 100 : base.Data.StatusUp[1]);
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
			SendPacket sendPacket = new SendPacket(17652);
			sendPacket.Pack16(base.ItemID);
			sendPacket.Pack8(base.Damage);
			byte[] nVal = new byte[16];
			sendPacket.PackArray(nVal);
			return sendPacket.Buffer;
		}
	}
}
