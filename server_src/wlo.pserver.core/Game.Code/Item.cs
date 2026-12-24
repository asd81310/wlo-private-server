using System;
using System.Text;
using DataFiles;
using Phoenix.Core.Controls;

namespace Game.Code
{
	public class Item : IUpdatableControl
	{
		private static readonly Encoding Big5 = Encoding.GetEncoding(950);

		private PhxItemInfo data;

		private byte ammt;

		private byte damage;

		private byte parentSlot;

		private bool locked;

		private ushort socketId;

		private byte bombId;

		private ushort sewId;

		private byte forge;

		private int charge;

		public static Func<ushort, PhxItemInfo> ItemResolver;

		public static Func<ushort, bool?> StackableResolver;

		public static Func<ushort, byte> SpecialStatusResolver;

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

		public ushort SocketID
		{
			get { return socketId; }
			set { SetField(ref socketId, value, "SocketID"); }
		}

		public byte BombID
		{
			get { return bombId; }
			set { SetField(ref bombId, value, "BombID"); }
		}

		public ushort SewID
		{
			get { return sewId; }
			set { SetField(ref sewId, value, "SewID"); }
		}

		public byte Forge
		{
			get { return forge; }
			set { SetField(ref forge, value, "Forge"); }
		}

		public int Charge
		{
			get { return charge; }
			set { SetField(ref charge, value, "Charge"); }
		}

		public eItemType Type
		{
			get
			{
				return (data != null) ? (eItemType)data.ItemType : (eItemType)0;
			}
		}

		protected PhxItemInfo RawData
		{
			get
			{
				return data;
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
				if (data == null || data.ItemName == null || data.ItemName.Length == 0)
				{
					return "";
				}
				int len = (data.ItemNameLength > 0 && data.ItemNameLength <= data.ItemName.Length)
					? data.ItemNameLength
					: data.ItemName.Length;
				return Big5.GetString(data.ItemName, 0, len).TrimEnd('\0');
			}
		}

		public ushort ItemID
		{
			get
			{
				return (ushort)((data != null) ? data.ItemID : 0);
			}
		}

		public int Height
		{
			get
			{
				return (data != null && data.ItemID != 0) ? ((data.cellheight > 0) ? (int)data.cellheight : 1) : 0;
			}
		}

		public int Width
		{
			get
			{
				return (data != null && data.ItemID != 0) ? ((data.cellwidth > 0) ? (int)data.cellwidth : 1) : 0;
			}
		}

		public eWearSlot Wear_At
		{
			get
			{
				return (data != null) ? (eWearSlot)data.Equippos : (eWearSlot)0;
			}
		}

		public byte Level
		{
			get
			{
				return (data != null) ? (byte)data.level : (byte)0;
			}
		}

		public byte Rank
		{
			get
			{
				return (data != null) ? data.rank : (byte)0;
			}
		}

		private int GetConsumeBonus(byte statType)
		{
			int num = 0;
			if (data != null && data.StatusType != null && data.StatusUp != null)
			{
				int len = Math.Min(data.StatusType.Length, data.StatusUp.Length);
				for (int i = 0; i < len; i++)
				{
					if (data.StatusType[i] == statType && data.StatusUp[i] > 100)
					{
						num += data.StatusUp[i] - 100;
					}
				}
			}
			return num;
		}

		public int RestoreHP
		{
			get
			{
				return GetConsumeBonus(25);
			}
		}

		public int RestoreSP
		{
			get
			{
				return GetConsumeBonus(26);
			}
		}

		public byte SpecialStatus
		{
			get
			{
				if (data == null || data.ItemID == 0 || SpecialStatusResolver == null)
				{
					return 0;
				}
				return SpecialStatusResolver(data.ItemID);
			}
		}

		public bool FullRestoreHP
		{
			get
			{
				eItemType t = Type;
				if (t != eItemType.Prepared_Food && t != eItemType.Dropped_Food && t != eItemType.Battle_Item)
				{
					return false;
				}
				byte sp = SpecialStatus;
				return sp == 25 || sp == 123;
			}
		}

		public bool FullRestoreSP
		{
			get
			{
				eItemType t = Type;
				if (t != eItemType.Prepared_Food && t != eItemType.Dropped_Food && t != eItemType.Battle_Item)
				{
					return false;
				}
				return SpecialStatus == 123;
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
				if (data == null || data.ItemID == 0)
				{
					return false;
				}
				if (charge > 0)
				{
					return false;
				}
				if (StackableResolver != null)
				{
					bool? resolved = StackableResolver(data.ItemID);
					if (resolved.HasValue)
					{
						return resolved.Value;
					}
				}
				ushort st0 = (data.StatusType != null && data.StatusType.Length > 0) ? data.StatusType[0] : (ushort)0;
				return PhxItemDat.ComputeClientStackable(
					data.ItemID,
					data.ItemType,
					(byte)data.Equippos,
					0,
					data.cellwidth,
					data.cellheight,
					st0,
					0);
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
			socketId = 0;
			bombId = 0;
			sewId = 0;
			forge = 0;
			charge = 0;
		}

		public void CopyFrom(Item i)
		{
			if (i != null)
			{
				data = i.data;
				ammt = i.Ammt;
				damage = i.Damage;
				parentSlot = i.Parent;
				locked = i.isLocked;
				socketId = i.SocketID;
				bombId = i.BombID;
				sewId = i.SewID;
				forge = i.Forge;
				charge = i.Charge;
			}
			else
			{
				Clear();
			}
		}

		public void CopyFrom(PhxItemInfo i)
		{
			if (i == null || i.ItemID == 0)
			{
				Clear();
				return;
			}
			data = i;
			ammt = 1;
			damage = 0;
			parentSlot = 0;
			locked = false;
			socketId = 0;
			bombId = 0;
			sewId = 0;
			forge = 0;
			charge = 0;
		}
	}
}
