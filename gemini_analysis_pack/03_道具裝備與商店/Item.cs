using System.Text;
using DataFiles;
using Phoenix.Core.Controls;

namespace Game.Code
{
	public class Item : IUpdatableControl
	{
		private PhxItemInfo data;

		private byte ammt;

		private byte damage;

		private byte parentSlot;

		private bool locked;

		public byte Ammt
		{
			get
			{
				return ammt;
			}
			set
			{
				SetField(ref ammt, value, "Ammt");
			}
		}

		public byte Damage
		{
			get
			{
				return damage;
			}
			set
			{
				SetField(ref damage, value, "Damage");
			}
		}

		public byte Parent
		{
			get
			{
				return parentSlot;
			}
			set
			{
				SetField(ref parentSlot, value, "Parent");
			}
		}

		public bool isLocked
		{
			get
			{
				return locked;
			}
			set
			{
				SetField(ref locked, value, "isLocked");
			}
		}

		public eItemType Type
		{
			get
			{
				return (eItemType)Data.ItemType;
			}
		}

		protected PhxItemInfo Data
		{
			get
			{
				return data ?? new PhxItemInfo();
			}
		}

		public string Name
		{
			get
			{
				return Encoding.ASCII.GetString(Data.ItemName);
			}
		}

		public ushort ItemID
		{
			get
			{
				return (ushort)((Data != null) ? Data.ItemID : 0);
			}
		}

		public int Height
		{
			get
			{
				return (Data != null) ? Data.cellheight : 0;
			}
		}

		public int Width
		{
			get
			{
				return (Data != null) ? Data.cellwidth : 0;
			}
		}

		public eWearSlot Wear_At
		{
			get
			{
				return (eWearSlot)Data.Equippos;
			}
		}

		public byte Level
		{
			get
			{
				return (byte)Data.level;
			}
		}

		public bool Dropable
		{
			get
			{
				switch ((byte)Type)
				{
				case 1:
				case 2:
				case 3:
				case 4:
				case 5:
				case 6:
				case 8:
				case 9:
				case 10:
				case 12:
				case 13:
				case 14:
				case 15:
				case 23:
				case 31:
				case 32:
				case 33:
				case 34:
				case 35:
				case 36:
				case 37:
					return true;
				default:
					return false;
				}
			}
		}

		public bool Stackable
		{
			get
			{
				switch ((byte)Type)
				{
				case 10:
				case 17:
				case 20:
				case 21:
				case 23:
				case 24:
				case 25:
				case 26:
				case 28:
				case 30:
				case 31:
				case 32:
				case 33:
				case 34:
				case 35:
				case 36:
				case 37:
				case 38:
				case 40:
				case 41:
				case 51:
				case 52:
				case 54:
					return true;
				default:
					return false;
				}
			}
		}

		public bool Tradeable
		{
			get
			{
				switch ((byte)Type)
				{
				case 29:
					return false;
				case 28:
					return true;
				default:
					return false;
				}
			}
		}

		public bool Repairable
		{
			get
			{
				return false;
			}
		}

		public Item()
		{
			Clear();
		}

		public Item(PhxItemInfo i)
		{
			Clear();
			CopyFrom(i);
		}

		public Item(Item i)
		{
			Clear();
			CopyFrom(i);
		}

		public void Clear()
		{
			data = null;
			ammt = 0;
			damage = 0;
			parentSlot = 0;
			locked = false;
		}

		public void CopyFrom(Item i)
		{
			if (i != null)
			{
				data = i.Data;
				ammt = i.Ammt;
				damage = i.Damage;
				parentSlot = i.Parent;
				locked = i.isLocked;
			}
		}

		public void CopyFrom(PhxItemInfo i)
		{
			if (i != null)
			{
				data = i;
				ammt = 1;
				damage = 0;
				parentSlot = 0;
				locked = false;
			}
		}
	}
}
