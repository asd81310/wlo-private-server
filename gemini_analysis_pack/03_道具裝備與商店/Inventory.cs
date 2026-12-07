using System;
using System.Collections.Generic;
using System.Linq;
using DataFiles;
using Network;

namespace Game.Code
{
	public class Inventory
	{
		private PhxItemDat ItemDat;

		private Player owner;

		private readonly object mylock;

		private InvItem[] m_Items;

		public InvItem this[byte key]
		{
			get
			{
				lock (mylock)
				{
					return m_Items[key - 1];
				}
			}
		}

		public int FilledCount
		{
			get
			{
				lock (mylock)
				{
					return m_Items.Count((InvItem c) => c.ItemID > 0);
				}
			}
		}

		public int unFilledCount
		{
			get
			{
				lock (mylock)
				{
					return 50 - FilledCount;
				}
			}
		}

		public Dictionary<byte, uint[]> InventoryDBData
		{
			get
			{
				lock (mylock)
				{
					Dictionary<byte, uint[]> dictionary = new Dictionary<byte, uint[]>();
					for (byte b = 1; b < 51; b++)
					{
						dictionary.Add(b, new uint[8]
						{
							this[b].ItemID,
							this[b].Damage,
							this[b].Ammt,
							b,
							0u,
							0u,
							0u,
							0u
						});
					}
					return dictionary;
				}
			}
		}

		public Inventory(Player src, PhxItemDat ItemDat)
		{
			owner = src;
			this.ItemDat = ItemDat;
			mylock = new object();
			m_Items = new InvItem[50];
			for (int i = 0; i < 50; i++)
			{
				m_Items[i] = new InvItem();
			}
		}

		public Item onWearEquip(byte loc)
		{
			if (loc > 0 && loc < 51)
			{
				if (this[loc].ItemID > 0)
				{
					InvItem invItem = new InvItem();
					invItem.CopyFrom(this[loc]);
					this[loc].Clear();
					return invItem;
				}
				return null;
			}
			return null;
		}

		public bool onUnEquip(Item src, byte loc, bool senddata)
		{
			if (src == null)
			{
				return false;
			}
			return AddItem(src, loc, senddata) > 0;
		}

		public void onItemDropped_fromMap(byte loc, byte ammt)
		{
			RemoveItem(loc, ammt);
		}

		public bool onItemPickedUp_fromMap(Item item)
		{
			return AddItem(item, 0) > 0;
		}

		public bool ContainsItem(ushort ItemID)
		{
			lock (mylock)
			{
				for (byte b = 1; b < 51; b++)
				{
					if (this[b].ItemID == ItemID)
					{
						return true;
					}
				}
				return false;
			}
		}

		public bool ContainsItem(ushort ItemID, out byte slot)
		{
			lock (mylock)
			{
				for (byte b = 1; b < 51; b++)
				{
					if (this[b].ItemID == ItemID)
					{
						slot = b;
						return true;
					}
				}
				slot = 0;
				return false;
			}
		}

		public void RemoveAll(bool force)
		{
			lock (mylock)
			{
				for (byte b = 1; b < 51; b++)
				{
					if (!force)
					{
						if (this[b].ItemID > 0)
						{
							RemoveItem(b, this[b].Ammt);
						}
					}
					else
					{
						this[b].Clear();
					}
				}
			}
		}

		public InvItem RemoveItem(byte at, byte ammt, bool senddata = true)
		{
			lock (mylock)
			{
				InvItem invItem = new InvItem();
				invItem.CopyFrom(this[at]);
				try
				{
					if (invItem.ItemID > 0)
					{
						byte[] array = NumbertoMatrix(at);
						for (byte b = 0; b < invItem.Height; b++)
						{
							for (byte b2 = 0; b2 < invItem.Width; b2++)
							{
								byte key = (byte)MatrixtoNumber(array[0] + b, array[1] + b2);
								if (b2 == 0 && b == 0)
								{
									if (this[key].Parent == 0 && (this[at].Ammt == 1 || this[at].Ammt - ammt == 0))
									{
										this[key].Clear();
									}
									else
									{
										this[key].Ammt -= ammt;
									}
								}
								else
								{
									this[key].Clear();
								}
							}
						}
						if (senddata)
						{
							owner.Send(Tools.FromFormat("bbbb", 23, 9, at, ammt));
						}
						return invItem;
					}
				}
				catch (Exception ex)
				{
					DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "RemoveItem", "d:\\Wonderland-Private-Server-Develop\\wlo.pserver.core\\Game\\Inventory.cs", 169));
				}
				return null;
			}
		}

		public void AddItem(ushort ID, byte amt)
		{
			InvItem invItem = new InvItem();
			invItem.CopyFrom(ItemDat.GetItemByID(ID));
			invItem.Ammt = amt;
			AddItem(invItem, 0);
		}

		public int AddItem(Item item, byte at = 0, bool sendData = true)
		{
			lock (mylock)
			{
				if (item == null || item.ItemID == 0)
				{
					return 0;
				}
				int num = item.Ammt;
				int num2 = 0;
				for (byte b = 1; b < 51; b++)
				{
					if (at != 0)
					{
						b = at;
					}
					SendPacket sendPacket = new SendPacket(17652);
					sendPacket.Pack8(23);
					sendPacket.Pack8(6);
					sendPacket.Pack16(item.ItemID);
					byte b2 = 0;
					for (int i = 0; i < num; i++)
					{
						if (!CanPlace(b, item))
						{
							break;
						}
						byte[] array = NumbertoMatrix(b);
						for (byte b3 = 0; b3 < item.Height; b3++)
						{
							for (byte b4 = 0; b4 < item.Width; b4++)
							{
								byte key = (byte)MatrixtoNumber(array[0] + b3, array[1] + b4);
								if (b4 == 0 && b3 == 0)
								{
									if (this[key].ItemID == 0 && this[key].Parent == 0)
									{
										this[key].CopyFrom(item);
										this[key].Ammt = 1;
									}
									else
									{
										if (this[key].SpaceLeft == 0)
										{
											goto end_IL_01c8;
										}
										this[key].Ammt++;
									}
									b2++;
									num2++;
								}
								else
								{
									this[key].Parent = b;
								}
							}
						}
						continue;
						end_IL_01c8:
						break;
					}
					if (b2 > 0 && sendData)
					{
						num -= b2;
						sendPacket.Pack8(b2);
						sendPacket.Pack32(0u);
						sendPacket.Pack32(0u);
						sendPacket.Pack32(0u);
						sendPacket.Pack32(0u);
						sendPacket.Pack32(0u);
						sendPacket.Pack32(0u);
						sendPacket.Pack16(0);
						owner.Send(sendPacket);
					}
					if (num2 == item.Ammt || at != 0)
					{
						return b2;
					}
				}
				return 0;
			}
		}

		public void MoveItem(byte from, byte to, byte ammt)
		{
			lock (mylock)
			{
				if (this[from].ItemID == 0 || from == to)
				{
					return;
				}
				SendPacket sendPacket = new SendPacket(17652);
				sendPacket.Pack8(23);
				sendPacket.Pack8(10);
				sendPacket.Pack8(from);
				InvItem invItem = RemoveItem(from, ammt, false);
				if (invItem != null && (this[to].ItemID == 0 || this[to].ItemID == invItem.ItemID))
				{
					byte b = (byte)AddItem(invItem, to, false);
					if (b > 0)
					{
						sendPacket.Pack8(b);
						sendPacket.Pack8(to);
						owner.Send(sendPacket);
					}
				}
			}
		}

		public void ProcessSocket(RecievePacket p)
		{
			p.SetPtr();
			byte b = p.Unpack8();
			byte b2 = p.Unpack8();
			if (b != 23)
			{
				return;
			}
			switch (b2)
			{
			case 10:
			{
				byte b6 = p.Unpack8();
				byte b7 = p.Unpack8();
				byte b8 = p.Unpack8();
				if (b6 > 0 && b6 < 51 && b8 > 0 && b8 < 51 && b7 > 0 && b7 < 51)
				{
					MoveItem(b6, b8, b7);
				}
				break;
			}
			case 15:
			{
				byte b3 = p.Unpack8();
				if (this[b3].ItemID > 0)
				{
					eItemType type = this[b3].Type;
					if (type == eItemType.Tent)
					{
						owner.Tent.Open();
					}
				}
				break;
			}
			case 124:
			{
				byte b3 = p.Unpack8();
				byte b4 = p.Unpack8();
				byte b5 = p.Unpack8();
				if (this[b3].ItemID > 0)
				{
					owner.Send(Tools.FromFormat("bbwb", 23, 26, this[b3].ItemID, b4));
					RemoveItem(b3, b4);
				}
				break;
			}
			}
		}

		private bool CanPlace(byte cell, Item item)
		{
			lock (mylock)
			{
				byte[] array = NumbertoMatrix(cell);
				for (int i = 0; i < item.Height; i++)
				{
					for (int j = 0; j < item.Width; j++)
					{
						byte key = (byte)MatrixtoNumber(array[0] + i, array[1] + j);
						if (this[key].ItemID != 0 || this[key].Parent != 0)
						{
							if (array[0] + (item.Height - 1) > 51 && array[1] + (item.Width - 1) > 6)
							{
								return false;
							}
							if (this[key].ItemID != 0 && this[key].Parent != 0)
							{
								return false;
							}
							if (this[key].ItemID != 0 && this[key].ItemID != item.ItemID)
							{
								return false;
							}
						}
					}
				}
				return true;
			}
		}

		public byte[] GetAC23_5()
		{
			lock (mylock)
			{
				SendPacket sendPacket = new SendPacket(17652);
				sendPacket.Pack8(23);
				sendPacket.Pack8(5);
				if (FilledCount > 0)
				{
					for (byte b = 1; b < 51; b++)
					{
						if (this[b].ItemID != 0)
						{
							sendPacket.Pack8(b);
							sendPacket.Pack16(this[b].ItemID);
							sendPacket.Pack8(this[b].Ammt);
							sendPacket.Pack8(this[b].Damage);
							byte[] nVal = new byte[26];
							sendPacket.PackArray(nVal);
						}
					}
				}
				return sendPacket.Buffer;
			}
		}

		public void onItemUsed(byte slot, byte tgrt, byte ammt)
		{
		}

		public void onItemCanceled(byte slot)
		{
			if (m_Items[slot].ItemID > 0)
			{
				eItemType type = m_Items[slot].Type;
			}
		}

		private int MatrixtoNumber(int a, int b)
		{
			return a * 5 + (b - 5);
		}

		private byte[] NumbertoMatrix(int a)
		{
			int num = 0;
			num = ((a != 5 && a != 10 && a != 15 && a != 20 && a != 25 && a != 30 && a != 35 && a != 40 && a != 45 && a != 50) ? (1 + a / 5) : (a / 5));
			int num2 = 0;
			num2 = ((a == 5 || a == 10 || a == 15 || a == 20 || a == 25 || a == 30 || a == 35 || a == 40 || a == 45 || a == 50) ? 5 : ((a <= 5) ? a : (5 - ((1 + a / 5) * 5 - a))));
			return new byte[2]
			{
				(byte)num,
				(byte)num2
			};
		}
	}
}
