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
					return m_Items.Count((InvItem c) => c.ItemID > 0 || c.Parent > 0);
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
						dictionary.Add(b, new uint[9]
						{
							this[b].ItemID,
							this[b].Damage,
							this[b].Ammt,
							b,
							this[b].SocketID,
							this[b].BombID,
							this[b].SewID,
							this[b].Forge,
							(uint)(this[b].Charge > 0 ? this[b].Charge : 0)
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

		public void RebuildOccupancy()
		{
			lock (mylock)
			{
				for (int i = 0; i < m_Items.Length; i++)
				{
					m_Items[i].Parent = 0;
				}
				for (byte b = 1; b < 51; b++)
				{
					if (this[b].ItemID != 0)
					{
						int h = Math.Max(1, this[b].Height);
						int w = Math.Max(1, this[b].Width);
						byte[] rc = NumbertoMatrix(b);
						for (int i = 0; i < h; i++)
						{
							for (int j = 0; j < w; j++)
							{
								if (i == 0 && j == 0) continue;
								int r = rc[0] + i;
								int c = rc[1] + j;
								if (r >= 1 && r <= 10 && c >= 1 && c <= 5)
								{
									byte key = (byte)MatrixtoNumber(r, c);
									if (this[key].ItemID == 0)
									{
										this[key].Parent = b;
									}
								}
							}
						}
					}
				}
			}
		}

		public Item onWearEquip(byte loc)
		{
			lock (mylock)
			{
				if (loc < 1 || loc > 50 || this[loc].ItemID == 0)
				{
					return null;
				}
				if ((byte)this[loc].Wear_At < 1 || (byte)this[loc].Wear_At > 6)
				{
					return null;
				}
				return RemoveItem(loc, 1, false);
			}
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

		public byte FindFirstEmptySlot()
		{
			lock (mylock)
			{
				for (byte b = 1; b < 51; b++)
				{
					if (this[b].ItemID == 0 && this[b].Parent == 0)
					{
						return b;
					}
				}
				return 0;
			}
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
				if (!force)
				{
					for (byte b = 1; b < 51; b++)
					{
						if (this[b].ItemID == 0 && this[b].Parent != 0)
						{
							this[b].Clear();
						}
					}
				}
			}
		}

		private bool MatchesActiveVehicleSlot(byte slot)
		{
			if (owner == null || owner.ActiveVehicleId == 0 || slot < 1 || slot > 50)
			{
				return false;
			}
			if (owner.MatchesVehicleItem(slot, owner.ActiveVehicleId))
			{
				return true;
			}
			return owner.ActiveVehicleItemId != 0 && owner.MatchesVehicleItem(slot, owner.ActiveVehicleItemId);
		}

		private bool IsMountedVehicleSlot(byte slot)
		{
			if (!MatchesActiveVehicleSlot(slot))
			{
				return false;
			}
			if (owner.ActiveVehicleSlot == slot)
			{
				return true;
			}
			if (owner.ActiveVehicleSlot >= 1 && owner.ActiveVehicleSlot <= 50 && MatchesActiveVehicleSlot(owner.ActiveVehicleSlot))
			{
				return false;
			}
			return true;
		}

		public InvItem RemoveItem(byte at, byte ammt, bool senddata = true)
		{
			return RemoveItemCore(at, ammt, senddata, true);
		}

		private InvItem RemoveItemCore(byte at, byte ammt, bool senddata, bool allowDismount)
		{
			InvItem invItem = null;
			bool dismountAfter = false;
			byte dismountSlot = 0;
			lock (mylock)
			{
				if (at < 1 || at > 50 || ammt == 0)
				{
					return null;
				}
				if (this[at].ItemID == 0 && this[at].Parent >= 1 && this[at].Parent <= 50)
				{
					at = this[at].Parent;
				}
				if (this[at].ItemID == 0 || this[at].Ammt == 0)
				{
					return null;
				}
				byte actual = Math.Min(ammt, this[at].Ammt);
				invItem = new InvItem();
				invItem.CopyFrom(this[at]);
				invItem.Ammt = actual;
				invItem.Parent = 0;
				try
				{
					int remaining = this[at].Ammt - actual;
					if (remaining <= 0)
					{
						if (allowDismount && senddata && IsMountedVehicleSlot(at))
						{
							dismountAfter = true;
							dismountSlot = at;
						}
						int h = Math.Max(1, invItem.Height);
						int w = Math.Max(1, invItem.Width);
						byte[] array = NumbertoMatrix(at);
						this[at].Clear();
						for (int i = 0; i < h; i++)
						{
							for (int j = 0; j < w; j++)
							{
								int r = array[0] + i;
								int c = array[1] + j;
								if (r >= 1 && r <= 10 && c >= 1 && c <= 5)
								{
									byte key = (byte)MatrixtoNumber(r, c);
									if (this[key].Parent == at)
									{
										if (this[key].ItemID == 0)
										{
											this[key].Clear();
										}
										else
										{
											this[key].Parent = 0;
										}
									}
								}
							}
						}
						for (byte k = 1; k < 51; k++)
						{
							if (this[k].Parent == at)
							{
								if (this[k].ItemID == 0)
								{
									this[k].Clear();
								}
								else
								{
									this[k].Parent = 0;
								}
							}
						}
					}
					else
					{
						this[at].Ammt = (byte)remaining;
					}
					if (senddata && owner != null)
					{
						owner.Send(Tools.FromFormat("bbbb", 23, 9, at, actual));
					}
				}
				catch (Exception ex)
				{
					DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "RemoveItem", "d:\\Wonderland-Private-Server-Develop\\wlo.pserver.core\\Game\\Inventory.cs", 169));
					return null;
				}
			}
			if (dismountAfter && owner != null)
			{
				owner.DismountVehicle(true, dismountSlot);
			}
			return invItem;
		}

		private PhxItemInfo ResolveItemInfo(ushort ID)
		{
			if (ID == 0) return null;
			PhxItemInfo info = (ItemDat != null) ? ItemDat.GetItemByID(ID) : null;
			if (info == null || info.ItemID == 0)
			{
				// Fallback for newer Item.dat items absent from itemDat.wpdat (e.g. 34038 Notebook)
				info = new PhxItemInfo();
				info.ItemID = ID;
				info.ItemType = (byte)eItemType.Item;
			}
			return info;
		}

		public int AddItem(ushort ID, byte amt)
		{
			if (ID == 0 || amt == 0)
			{
				return 0;
			}
			PhxItemInfo info = ResolveItemInfo(ID);
			if (info == null || info.ItemID == 0)
			{
				return 0;
			}
			InvItem invItem = new InvItem();
			invItem.CopyFrom(info);
			invItem.Ammt = amt;
			return AddItem(invItem, 0, true);
		}

		public int AddItem(Item item, byte at = 0, bool sendData = true)
		{
			lock (mylock)
			{
				if (item == null || item.ItemID == 0 || item.Ammt == 0)
				{
					return 0;
				}
				if (at != 0 && (at < 1 || at > 50))
				{
					return 0;
				}
				int remaining = item.Ammt;
				int totalPlaced = 0;
				int h = Math.Max(1, item.Height);
				int w = Math.Max(1, item.Width);

				// Two-pass stacking when at == 0 && item.Stackable (matches client FUN_00822b00):
				// Pass 1: stack onto existing matching slots first across 1..50
				if (at == 0 && item.Stackable && item.Charge == 0)
				{
					for (byte b = 1; b < 51 && remaining > 0; b++)
					{
						if (this[b].ItemID == item.ItemID && this[b].Parent == 0 && this[b].Charge == 0 && this[b].SpaceLeft > 0)
						{
							byte add = (byte)Math.Min(remaining, this[b].SpaceLeft);
							this[b].Ammt += add;
							remaining -= add;
							totalPlaced += add;
							if (sendData && owner != null)
							{
								SendAddItemPacket(item, add);
							}
						}
					}
				}

				// Pass 2 (or single-slot placement when at != 0 / non-stackable)
				for (byte b = 1; b < 51 && remaining > 0; b++)
				{
					if (at != 0)
					{
						b = at;
					}
					byte placedHere = 0;
					for (int i = 0; i < remaining; i++)
					{
						if (!CanPlace(b, item))
						{
							break;
						}
						byte[] array = NumbertoMatrix(b);
						if (this[b].ItemID == 0 && this[b].Parent == 0)
						{
							this[b].CopyFrom(item);
							this[b].Ammt = 1;
							this[b].Parent = 0;
							for (int rr = 0; rr < h; rr++)
							{
								for (int cc = 0; cc < w; cc++)
								{
									if (rr == 0 && cc == 0) continue;
									byte key = (byte)MatrixtoNumber(array[0] + rr, array[1] + cc);
									this[key].Clear();
									this[key].Parent = b;
								}
							}
							placedHere++;
							totalPlaced++;
							if (!item.Stackable)
							{
								break;
							}
						}
						else if (item.Stackable && item.Charge == 0 && this[b].ItemID == item.ItemID && this[b].Charge == 0 && this[b].SpaceLeft > 0)
						{
							this[b].Ammt++;
							placedHere++;
							totalPlaced++;
						}
						else
						{
							break;
						}
					}
					remaining -= placedHere;
					if (placedHere > 0 && sendData && owner != null)
					{
						SendAddItemPacket(item, placedHere);
						int placedCanMax;
						if (item.Charge > 0 && item.ItemID != 34298 && item.ItemID != 34299 && TryGetCanisterMaxCharge(item.ItemID, out placedCanMax))
						{
							uint placedUsed = (uint)Math.Max(0, placedCanMax - item.Charge);
							owner.Send(Tools.FromFormat("bbbbd", 23, 208, 3, b, placedUsed));
						}
					}
					if (remaining <= 0 || at != 0)
					{
						break;
					}
				}
				return totalPlaced;
			}
		}

		public static bool TryGetCanisterMaxCharge(ushort itemId, out int maxCharge)
		{
			switch (itemId)
			{
				case 34330: case 34331: maxCharge = 5000; return true;
				case 34281: case 34282: case 34335: case 34336: maxCharge = 10000; return true;
				case 34283: case 34284: case 34337: case 34338: maxCharge = 20000; return true;
				case 34285: case 34286: case 34339: case 34340: maxCharge = 30000; return true;
				case 34298: case 34299: maxCharge = 2000000; return true;
				default: maxCharge = 0; return false;
			}
		}

		public static uint GetCanisterUsedAmount(ushort itemId, int charge)
		{
			if (charge <= 0 || itemId == 34298 || itemId == 34299)
			{
				return 0u;
			}
			int maxCharge;
			if (!TryGetCanisterMaxCharge(itemId, out maxCharge) || maxCharge <= 0)
			{
				return 0u;
			}
			return (uint)Math.Max(0, maxCharge - charge);
		}

		public void SendCanisterSyncOnLogin()
		{
			if (owner == null) return;
			uint hpRefillRem = 0u;
			uint spRefillRem = 0u;
			bool foundHpRefill = false;
			bool foundSpRefill = false;
			List<KeyValuePair<byte, uint>> openedSlots = new List<KeyValuePair<byte, uint>>();
			lock (mylock)
			{
				for (byte b = 1; b < 51; b++)
				{
					InvItem it = this[b];
					if (it == null || it.ItemID == 0 || it.Ammt == 0) continue;
					if (it.ItemID == 34298)
					{
						if (!foundHpRefill)
						{
							foundHpRefill = true;
							hpRefillRem = (uint)(it.Charge > 0 ? it.Charge : 2000000);
						}
					}
					else if (it.ItemID == 34299)
					{
						if (!foundSpRefill)
						{
							foundSpRefill = true;
							spRefillRem = (uint)(it.Charge > 0 ? it.Charge : 2000000);
						}
					}
					else if (it.Charge > 0)
					{
						uint used = GetCanisterUsedAmount(it.ItemID, it.Charge);
						if (used > 0u)
						{
							openedSlots.Add(new KeyValuePair<byte, uint>(b, used));
						}
					}
				}
			}
			for (int i = 0; i < openedSlots.Count; i++)
			{
				owner.Send(Tools.FromFormat("bbbbd", 23, 208, 3, openedSlots[i].Key, openedSlots[i].Value));
			}
			owner.Send(Tools.FromFormat("bbbbd", 23, 208, 2, 3, hpRefillRem));
			owner.Send(Tools.FromFormat("bbbbd", 23, 208, 2, 4, spRefillRem));
		}

		public static bool IsEnhanceableSaddle(ushort itemId)
		{
			return itemId == 25208 || itemId == 25535 || itemId == 25536 ||
				itemId == 25539 || itemId == 25625 || itemId == 25641;
		}

		public static byte[] PackItemTail26(ushort itemId, int charge, ushort socketId, byte forge, byte bombId, ushort sewId)
		{
			byte[] nVal = new byte[26];
			uint canUsed = GetCanisterUsedAmount(itemId, charge);
			if (canUsed > 0u)
			{
				nVal[2] = (byte)(canUsed & 0xFF);
				nVal[3] = (byte)((canUsed >> 8) & 0xFF);
				nVal[4] = (byte)((canUsed >> 16) & 0xFF);
				nVal[5] = (byte)((canUsed >> 24) & 0xFF);
			}
			nVal[8] = (byte)(socketId & 0xFF);
			nVal[9] = (byte)(socketId >> 8);
			bool isSaddle = IsEnhanceableSaddle(itemId);
			nVal[18] = isSaddle ? (byte)0 : forge;
			nVal[19] = bombId;
			nVal[20] = (byte)(sewId & 0xFF);
			nVal[21] = (byte)(sewId >> 8);
			nVal[22] = isSaddle ? forge : (byte)0;
			return nVal;
		}

		private void MarkOwnerDirty()
		{
			if (owner != null && owner.CharID > 0 && Player.OnPlayerDirty != null)
			{
				try { Player.OnPlayerDirty(owner.CharID, owner); } catch { }
			}
		}

		public void SendRemoveItemPacket(byte slot, byte qty)
		{
			if (owner == null || slot < 1 || slot > 50 || qty == 0) return;
			owner.Send(Tools.FromFormat("bbbb", 23, 9, slot, qty));
		}

		public void SendAddItemPacket(Item item, byte qty)
		{
			if (owner == null || item == null || qty == 0) return;
			SendPacket sendPacket = new SendPacket(17652);
			sendPacket.Pack8(23);
			sendPacket.Pack8(6);
			sendPacket.Pack16(item.ItemID);
			sendPacket.Pack8(qty);
			byte[] extra = new byte[26];
			extra[0] = 0;
			extra[1] = item.Damage;
			uint canUsed = GetCanisterUsedAmount(item.ItemID, item.Charge);
			if (canUsed > 0u)
			{
				extra[4] = (byte)(canUsed & 0xFF);
				extra[5] = (byte)((canUsed >> 8) & 0xFF);
				extra[6] = (byte)((canUsed >> 16) & 0xFF);
				extra[7] = (byte)((canUsed >> 24) & 0xFF);
			}
			extra[10] = (byte)(item.SocketID & 0xFF);
			extra[11] = (byte)(item.SocketID >> 8);
			bool isSaddle = IsEnhanceableSaddle(item.ItemID);
			extra[20] = isSaddle ? (byte)0 : item.Forge;
			extra[21] = item.BombID;
			extra[22] = (byte)(item.SewID & 0xFF);
			extra[23] = (byte)(item.SewID >> 8);
			extra[24] = isSaddle ? item.Forge : (byte)0;
			sendPacket.PackArray(extra);
			owner.Send(sendPacket);
			if (item.ItemID == 34298 || item.ItemID == 34299)
			{
				byte refillSub = (item.ItemID == 34298) ? (byte)3 : (byte)4;
				uint refillRem = (uint)(item.Charge > 0 ? item.Charge : 2000000);
				owner.Send(Tools.FromFormat("bbbbd", 23, 208, 2, refillSub, refillRem));
			}
		}

		public bool CanAddBatch(IEnumerable<KeyValuePair<ushort, int>> entries)
		{
			if (entries == null || ItemDat == null)
			{
				return false;
			}
			lock (mylock)
			{
				ushort[] simId = new ushort[51];
				byte[] simAmt = new byte[51];
				byte[] simParent = new byte[51];
				int[] simCharge = new int[51];
				for (byte s = 1; s < 51; s++)
				{
					simId[s] = this[s].ItemID;
					simAmt[s] = this[s].Ammt;
					simParent[s] = this[s].Parent;
					simCharge[s] = this[s].Charge;
				}
				foreach (KeyValuePair<ushort, int> entry in entries)
				{
					if (entry.Value < 0)
					{
						return false;
					}
					if (entry.Value == 0)
					{
						continue;
					}
					PhxItemInfo info = ResolveItemInfo(entry.Key);
					if (info == null || info.ItemID == 0)
					{
						return false;
					}
					Item tmp = new Item(info);
					bool stackable = tmp.Stackable;
					int w = Math.Max(1, tmp.Width);
					int h = Math.Max(1, tmp.Height);
					int remaining = entry.Value;
					// Pass 1: stack onto existing matching partial stacks when stackable
					if (stackable)
					{
						for (byte b = 1; b < 51 && remaining > 0; b++)
						{
							if (simId[b] == entry.Key && simParent[b] == 0 && simCharge[b] == 0 && simAmt[b] < 50)
							{
								int add = Math.Min(remaining, 50 - simAmt[b]);
								simAmt[b] += (byte)add;
								remaining -= add;
							}
						}
					}
					// Pass 2: place remaining into free w x h regions
					for (byte b = 1; b < 51 && remaining > 0; b++)
					{
						if (simId[b] != 0 || simParent[b] != 0)
						{
							continue;
						}
						byte[] rc = NumbertoMatrix(b);
						int sr = rc[0];
						int sc = rc[1];
						if (sr < 1 || sr + h - 1 > 10 || sc < 1 || sc + w - 1 > 5)
						{
							continue;
						}
						bool clear = true;
						for (int rr = 0; rr < h && clear; rr++)
						{
							for (int cc = 0; cc < w; cc++)
							{
								byte k = (byte)MatrixtoNumber(sr + rr, sc + cc);
								if (simId[k] != 0 || simParent[k] != 0)
								{
									clear = false;
									break;
								}
							}
						}
						if (!clear)
						{
							continue;
						}
						simId[b] = entry.Key;
						simCharge[b] = 0;
						int add = stackable ? Math.Min(remaining, 50) : 1;
						simAmt[b] = (byte)add;
						remaining -= add;
						for (int rr = 0; rr < h; rr++)
						{
							for (int cc = 0; cc < w; cc++)
							{
								if (rr == 0 && cc == 0) continue;
								byte k = (byte)MatrixtoNumber(sr + rr, sc + cc);
								simParent[k] = b;
							}
						}
					}
					if (remaining > 0)
					{
						return false;
					}
				}
				return true;
			}
		}

		public bool CanAddItems(IList<InvItem> items)
		{
			if (items == null)
			{
				return false;
			}
			lock (mylock)
			{
				ushort[] simId = new ushort[51];
				byte[] simAmt = new byte[51];
				byte[] simParent = new byte[51];
				int[] simCharge = new int[51];
				for (byte s = 1; s < 51; s++)
				{
					simId[s] = this[s].ItemID;
					simAmt[s] = this[s].Ammt;
					simParent[s] = this[s].Parent;
					simCharge[s] = this[s].Charge;
				}
				for (int idx = 0; idx < items.Count; idx++)
				{
					InvItem item = items[idx];
					if (item == null || item.ItemID == 0 || item.Ammt == 0)
					{
						continue;
					}
					bool stackable = item.Stackable && item.Charge == 0;
					int w = Math.Max(1, item.Width);
					int h = Math.Max(1, item.Height);
					int remaining = item.Ammt;
					if (stackable)
					{
						for (byte b = 1; b < 51 && remaining > 0; b++)
						{
							if (simId[b] == item.ItemID && simParent[b] == 0 && simCharge[b] == 0 && simAmt[b] < 50)
							{
								int add = Math.Min(remaining, 50 - simAmt[b]);
								simAmt[b] += (byte)add;
								remaining -= add;
							}
						}
					}
					for (byte b = 1; b < 51 && remaining > 0; b++)
					{
						if (simId[b] != 0 || simParent[b] != 0)
						{
							continue;
						}
						byte[] rc = NumbertoMatrix(b);
						int sr = rc[0];
						int sc = rc[1];
						if (sr < 1 || sr + h - 1 > 10 || sc < 1 || sc + w - 1 > 5)
						{
							continue;
						}
						bool clear = true;
						for (int rr = 0; rr < h && clear; rr++)
						{
							for (int cc = 0; cc < w; cc++)
							{
								byte k = (byte)MatrixtoNumber(sr + rr, sc + cc);
								if (simId[k] != 0 || simParent[k] != 0)
								{
									clear = false;
									break;
								}
							}
						}
						if (!clear)
						{
							continue;
						}
						simId[b] = item.ItemID;
						simCharge[b] = item.Charge;
						int add = stackable ? Math.Min(remaining, 50) : 1;
						simAmt[b] = (byte)add;
						remaining -= add;
						for (int rr = 0; rr < h; rr++)
						{
							for (int cc = 0; cc < w; cc++)
							{
								if (rr == 0 && cc == 0) continue;
								byte k = (byte)MatrixtoNumber(sr + rr, sc + cc);
								simParent[k] = b;
							}
						}
					}
					if (remaining > 0)
					{
						return false;
					}
				}
				return true;
			}
		}

		public void MoveItem(byte from, byte to, byte ammt)
		{
			lock (mylock)
			{
				if (from < 1 || from > 50 || to < 1 || to > 50 || from == to || ammt == 0)
				{
					return;
				}
				if (this[from].ItemID == 0 && this[from].Parent >= 1 && this[from].Parent <= 50)
				{
					from = this[from].Parent;
					if (from == to)
					{
						return;
					}
				}
				if (this[from].ItemID == 0 || this[from].Ammt == 0)
				{
					return;
				}
				if (this[to].ItemID == 0 && this[to].Parent != 0 && this[to].Parent != from)
				{
					return;
				}
				byte actual = Math.Min(ammt, this[from].Ammt);
				bool canStack = this[from].Stackable && this[from].Charge == 0 &&
					this[to].ItemID == this[from].ItemID && this[to].Parent == 0 &&
					this[to].Charge == 0 && this[to].SpaceLeft > 0;
				if (this[to].ItemID != 0 && !canStack)
				{
					// Swap 1x1 slots when moving a full stack involving an opened canister (Charge > 0)
					// (prevents opened canisters from merging with full stacks or other opened canisters,
					// while keeping normal full-stack merge rejection intact for regular Charge == 0 stacks)
					bool hasOpenedCharge = (this[from].Charge > 0 || this[to].Charge > 0);
					bool canSwap = hasOpenedCharge &&
						this[to].Parent == 0 &&
						actual == this[from].Ammt &&
						Math.Max(1, this[from].Width) == 1 && Math.Max(1, this[from].Height) == 1 &&
						Math.Max(1, this[to].Width) == 1 && Math.Max(1, this[to].Height) == 1;
					if (!canSwap)
					{
						return;
					}
					InvItem tmpFrom = new InvItem();
					tmpFrom.CopyFrom(this[from]);
					tmpFrom.Parent = 0;
					InvItem tmpTo = new InvItem();
					tmpTo.CopyFrom(this[to]);
					tmpTo.Parent = 0;
					this[from].CopyFrom(tmpTo);
					this[from].Parent = 0;
					this[to].CopyFrom(tmpFrom);
					this[to].Parent = 0;
					if (owner != null)
					{
						SendPacket swapPacket = new SendPacket(17652);
						swapPacket.Pack8(23);
						swapPacket.Pack8(10);
						swapPacket.Pack8(from);
						swapPacket.Pack8(actual);
						swapPacket.Pack8(to);
						owner.Send(swapPacket);
					}
					return;
				}
				if (canStack)
				{
					int space = this[to].SpaceLeft;
					if (space <= 0)
					{
						return;
					}
					actual = (byte)Math.Min((int)actual, space);
					if (actual == 0)
					{
						return;
					}
				}
				InvItem removed = RemoveItem(from, actual, false);
				if (removed == null)
				{
					return;
				}
				int placed = CanPlace(to, removed) ? AddItem(removed, to, false) : 0;
				if (placed < actual)
				{
					InvItem rollback = new InvItem();
					rollback.CopyFrom(removed);
					rollback.Ammt = (byte)(actual - placed);
					rollback.Parent = 0;
					AddItem(rollback, from, false);
				}
				if (placed > 0 && owner != null)
				{
					SendPacket sendPacket = new SendPacket(17652);
					sendPacket.Pack8(23);
					sendPacket.Pack8(10);
					sendPacket.Pack8(from);
					sendPacket.Pack8((byte)placed);
					sendPacket.Pack8(to);
					owner.Send(sendPacket);
				}
			}
		}

		private static bool HasBytes(RecievePacket p, int needed)
		{
			if (p == null || p.Buffer == null || needed < 0)
			{
				return false;
			}
			int ptr = p.GetPtr();
			int limit = (p.Count < p.Buffer.Length) ? p.Count : p.Buffer.Length;
			return ptr >= 0 && (ptr + needed) <= limit;
		}

		public void ProcessSocket(RecievePacket p)
		{
			if (p == null || p.Buffer == null)
			{
				return;
			}
			p.SetPtr();
			if (!HasBytes(p, 2))
			{
				return;
			}
			byte b = p.Unpack8();
			byte b2 = p.Unpack8();
			if (b != 23)
			{
				return;
			}
			if (b2 != 3 && b2 != 10 && b2 != 15 && b2 != 124)
			{
				return;
			}
			if (owner != null && (owner.IsInActiveBattle() || owner.IsInActiveTrade()))
			{
				owner.Send(Tools.FromFormat("bb", 23, 15));
				return;
			}
			switch (b2)
			{
			case 10:
			{
				if (!HasBytes(p, 3))
				{
					break;
				}
				byte b6 = p.Unpack8();
				byte b7 = p.Unpack8();
				byte b8 = p.Unpack8();
				if (b6 < 1 || b6 > 50 || b8 < 1 || b8 > 50 || b7 == 0 || b7 > 50)
				{
					break;
				}
				MoveItem(b6, b8, b7);
				MarkOwnerDirty();
				break;
			}
			case 15:
			{
				if (!HasBytes(p, 3))
				{
					if (owner != null) owner.Send(Tools.FromFormat("bb", 23, 15));
					break;
				}
				byte slot = p.Unpack8();
				byte qty = p.Unpack8();
				byte target = p.Unpack8();
				if (slot < 1 || slot > 50)
				{
					if (owner != null) owner.Send(Tools.FromFormat("bb", 23, 15));
					break;
				}
				if (qty == 0) qty = 1;
				bool hasUseItem = false;
				lock (mylock)
				{
					if (this[slot].ItemID == 0 && this[slot].Parent >= 1 && this[slot].Parent <= 50)
					{
						slot = this[slot].Parent;
					}
					if (this[slot].ItemID > 0 && this[slot].Ammt > 0)
					{
						hasUseItem = true;
					}
				}
				if (hasUseItem)
				{
					onItemUsed(slot, target, qty);
				}
				else if (owner != null)
				{
					owner.Send(Tools.FromFormat("bb", 23, 15));
				}
				break;
			}
			case 3:
			case 124:
			{
				if (!HasBytes(p, 3))
				{
					if (owner != null) owner.Send(Tools.FromFormat("bb", 23, 15));
					break;
				}
				byte b3 = p.Unpack8();
				byte b4 = p.Unpack8();
				byte b5 = p.Unpack8();
				if (b3 < 1 || b3 > 50 || b4 == 0)
				{
					if (owner != null) owner.Send(Tools.FromFormat("bb", 23, 15));
					break;
				}
				byte actual = 0;
				ushort iid = 0;
				bool shouldDismount = false;
				bool canDrop = false;
				lock (mylock)
				{
					if (this[b3].ItemID == 0 && this[b3].Parent >= 1 && this[b3].Parent <= 50)
					{
						b3 = this[b3].Parent;
					}
					if (this[b3].ItemID > 0 && this[b3].Ammt > 0)
					{
						actual = Math.Min(b4, this[b3].Ammt);
						if (actual > 0)
						{
							iid = this[b3].ItemID;
							canDrop = true;
							if (actual >= this[b3].Ammt && IsMountedVehicleSlot(b3))
							{
								shouldDismount = true;
							}
						}
					}
				}
				if (canDrop)
				{
					if (shouldDismount && owner != null)
					{
						owner.DismountVehicle(true, b3);
					}
					SendPacket dropAck = new SendPacket(17652);
					dropAck.Pack8(23);
					dropAck.Pack8(26);
					dropAck.Pack16(iid);
					dropAck.Pack8(1);
					if (owner != null) owner.Send(dropAck);
					RemoveItem(b3, actual, true);
					MarkOwnerDirty();
				}
				else if (owner != null)
				{
					owner.Send(Tools.FromFormat("bb", 23, 15));
				}
				break;
			}
			}
		}

		public bool CanPlace(byte cell, Item item)
		{
			lock (mylock)
			{
				if (cell < 1 || cell > 50 || item == null || item.ItemID == 0)
				{
					return false;
				}
				int h = Math.Max(1, item.Height);
				int w = Math.Max(1, item.Width);
				byte[] rc = NumbertoMatrix(cell);
				int startRow = rc[0];
				int startCol = rc[1];
				if (startRow < 1 || startRow + h - 1 > 10 || startCol < 1 || startCol + w - 1 > 5)
				{
					return false;
				}
				InvItem anchor = this[cell];
				if (anchor.ItemID != 0)
				{
					return item.Stackable && item.Charge == 0 && anchor.ItemID == item.ItemID && anchor.Parent == 0 && anchor.Charge == 0 && anchor.SpaceLeft > 0;
				}
				for (int i = 0; i < h; i++)
				{
					for (int j = 0; j < w; j++)
					{
						byte key = (byte)MatrixtoNumber(startRow + i, startCol + j);
						if (this[key].ItemID != 0 || this[key].Parent != 0)
						{
							return false;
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
							byte[] nVal = PackItemTail26(this[b].ItemID, this[b].Charge, this[b].SocketID, this[b].Forge, this[b].BombID, this[b].SewID);
							sendPacket.PackArray(nVal);
						}
					}
				}
				return sendPacket.Buffer;
			}
		}

		public byte SendSlotRefresh(byte slot)
		{
			return SendSlotRefresh(slot, true);
		}

		public byte SendSlotRefresh(byte slot, bool keepOriginalSlot)
		{
			if (slot < 1 || slot > 50) return slot;
			lock (mylock)
			{
				InvItem item = this[slot];
				if (item == null || item.ItemID == 0 || item.Ammt == 0) return slot;
				// Preserve mounted vehicle state during in-place attribute refresh
				InvItem removed = RemoveItemCore(slot, item.Ammt, true, false);
				if (removed == null || removed.ItemID == 0) return slot;
				byte targetSlot = 0;
				if (keepOriginalSlot && CanPlace(slot, removed))
				{
					targetSlot = slot;
				}
				else
				{
					for (byte b = 1; b < 51; b++)
					{
						if (CanPlace(b, removed))
						{
							targetSlot = b;
							break;
						}
					}
				}
				if (targetSlot == 0) targetSlot = slot;
				AddItem(removed, targetSlot, true);
				return targetSlot;
			}
		}

		private sealed class SortEntry
		{
			public InvItem Item;
			public int OriginalOrder;
			public int Category;
		}

		private static bool IsEquipmentWearSlot(DataFiles.eWearSlot wearSlot)
		{
			byte w = (byte)wearSlot;
			return w >= 1 && w <= 6;
		}

		private static bool IsSafeToMergeForSort(InvItem item)
		{
			if (item == null || item.ItemID == 0 || item.Ammt == 0)
			{
				return false;
			}
			if (!item.Stackable)
			{
				return false;
			}
			if (item.Width > 1 || item.Height > 1)
			{
				return false;
			}
			if (IsEquipmentWearSlot(item.Wear_At))
			{
				return false;
			}
			int maxCanisterCharge;
			if (TryGetCanisterMaxCharge(item.ItemID, out maxCanisterCharge) || item.Charge != 0)
			{
				return false;
			}
			if (item.Type == DataFiles.eItemType.Vehicle)
			{
				return false;
			}
			if (item.Damage != 0 || item.Forge != 0 || item.SocketID != 0 || item.BombID != 0 || item.SewID != 0)
			{
				return false;
			}
			return true;
		}

		private static int GetSortCategory(InvItem item)
		{
			if (item == null || item.ItemID == 0)
			{
				return 99;
			}
			// 1. Multi-cell large items first to prevent 5x10 fragmentation
			if (item.Width > 1 || item.Height > 1)
			{
				return 1;
			}
			// 2. Equipment / Weapons / Saddles / Brooches
			if (IsEquipmentWearSlot(item.Wear_At))
			{
				return 2;
			}
			// 3. Consumables / Potions / HP-SP Canisters / Food
			int maxCanisterCharge;
			if (TryGetCanisterMaxCharge(item.ItemID, out maxCanisterCharge) ||
				item.Type == DataFiles.eItemType.Prepared_Food ||
				item.Type == DataFiles.eItemType.Dropped_Food ||
				item.Type == DataFiles.eItemType.Battle_Item ||
				item.Type == DataFiles.eItemType.Pet_Fruit ||
				item.RestoreHP > 0 || item.RestoreSP > 0)
			{
				return 3;
			}
			// 5 (early check): 1x1 Vehicle capsules (48000..48999) or Vehicle type
			if (item.Type == DataFiles.eItemType.Vehicle || (item.ItemID >= 48000 && item.ItemID < 49000))
			{
				return 5;
			}
			// 4. Mall boxes / Gift packs / Forge scrolls / Gems / Functional items
			if (item.Type == DataFiles.eItemType.Boxed_Item ||
				item.Type == DataFiles.eItemType.Pack_Set ||
				item.Type == DataFiles.eItemType.Card ||
				item.Type == DataFiles.eItemType.Event_Pack ||
				item.Type == DataFiles.eItemType.Diamond_Spar ||
				item.Type == DataFiles.eItemType.Bomb_Diamond ||
				item.Type == DataFiles.eItemType.Special_Item ||
				item.Type == DataFiles.eItemType.Item ||
				item.Type == DataFiles.eItemType.Trojan_War_Item)
			{
				return 4;
			}
			// 5. Materials / Furniture / Quest & Other misc
			return 5;
		}

		private static int CompareSortEntries(SortEntry a, SortEntry b)
		{
			if (a == null && b == null) return 0;
			if (a == null) return 1;
			if (b == null) return -1;

			int cmp = a.Category.CompareTo(b.Category);
			if (cmp != 0) return cmp;

			InvItem ia = a.Item;
			InvItem ib = b.Item;
			if (a.Category == 1)
			{
				int wA = Math.Max(1, ia.Width);
				int hA = Math.Max(1, ia.Height);
				int wB = Math.Max(1, ib.Width);
				int hB = Math.Max(1, ib.Height);
				cmp = (wB * hB).CompareTo(wA * hA);
				if (cmp != 0) return cmp;
				cmp = hB.CompareTo(hA);
				if (cmp != 0) return cmp;
				cmp = wB.CompareTo(wA);
				if (cmp != 0) return cmp;
				cmp = ((byte)ia.Type).CompareTo((byte)ib.Type);
				if (cmp != 0) return cmp;
				cmp = ia.ItemID.CompareTo(ib.ItemID);
				if (cmp != 0) return cmp;
			}
			else if (a.Category == 2)
			{
				cmp = ((byte)ia.Wear_At).CompareTo((byte)ib.Wear_At);
				if (cmp != 0) return cmp;
				cmp = ib.Level.CompareTo(ia.Level);
				if (cmp != 0) return cmp;
				cmp = ib.Rank.CompareTo(ia.Rank);
				if (cmp != 0) return cmp;
				cmp = ib.Forge.CompareTo(ia.Forge);
				if (cmp != 0) return cmp;
				cmp = ia.ItemID.CompareTo(ib.ItemID);
				if (cmp != 0) return cmp;
			}
			else
			{
				cmp = ((byte)ia.Type).CompareTo((byte)ib.Type);
				if (cmp != 0) return cmp;
				cmp = ia.ItemID.CompareTo(ib.ItemID);
				if (cmp != 0) return cmp;
			}

			cmp = ib.Ammt.CompareTo(ia.Ammt);
			if (cmp != 0) return cmp;
			cmp = ib.Charge.CompareTo(ia.Charge);
			if (cmp != 0) return cmp;
			return a.OriginalOrder.CompareTo(b.OriginalOrder);
		}

		private bool CanPlaceInGrid(InvItem[] grid, byte cell, InvItem item)
		{
			if (grid == null || cell < 1 || cell > 50 || item == null || item.ItemID == 0)
			{
				return false;
			}
			int h = Math.Max(1, item.Height);
			int w = Math.Max(1, item.Width);
			byte[] rc = NumbertoMatrix(cell);
			int startRow = rc[0];
			int startCol = rc[1];
			if (startRow < 1 || startRow + h - 1 > 10 || startCol < 1 || startCol + w - 1 > 5)
			{
				return false;
			}
			for (int rr = 0; rr < h; rr++)
			{
				for (int cc = 0; cc < w; cc++)
				{
					byte key = (byte)MatrixtoNumber(startRow + rr, startCol + cc);
					if (grid[key - 1].ItemID != 0 || grid[key - 1].Parent != 0)
					{
						return false;
					}
				}
			}
			return true;
		}

		public bool SortAndSync(out int mergedStacks, out int totalItems, out string failReason)
		{
			mergedStacks = 0;
			totalItems = 0;
			failReason = "";

			lock (mylock)
			{
				// Step A: Collect existing primary items and full 50-slot snapshot
				InvItem[] snapshot = new InvItem[50];
				List<KeyValuePair<byte, byte>> oldPrimarySlots = new List<KeyValuePair<byte, byte>>();
				List<InvItem> collected = new List<InvItem>();
				for (byte s = 1; s <= 50; s++)
				{
					InvItem cur = m_Items[s - 1];
					InvItem snap = new InvItem();
					snap.CopyFrom(cur);
					snapshot[s - 1] = snap;

					if (cur != null && cur.ItemID != 0 && cur.Parent == 0 && cur.Ammt > 0)
					{
						oldPrimarySlots.Add(new KeyValuePair<byte, byte>(s, cur.Ammt));
						InvItem copy = new InvItem();
						copy.CopyFrom(cur);
						copy.Parent = 0;
						collected.Add(copy);
					}
				}

				if (collected.Count == 0)
				{
					return true;
				}

				// Step B: Safely merge stackable items without independent state (max 50 per stack)
				int countBeforeMerge = collected.Count;
				Dictionary<ushort, int> mergeTotals = new Dictionary<ushort, int>();
				Dictionary<ushort, InvItem> mergeTemplates = new Dictionary<ushort, InvItem>();
				List<ushort> mergeOrder = new List<ushort>();
				List<InvItem> mergedList = new List<InvItem>();

				for (int i = 0; i < collected.Count; i++)
				{
					InvItem it = collected[i];
					if (IsSafeToMergeForSort(it))
					{
						if (!mergeTotals.ContainsKey(it.ItemID))
						{
							mergeTotals[it.ItemID] = it.Ammt;
							mergeTemplates[it.ItemID] = it;
							mergeOrder.Add(it.ItemID);
						}
						else
						{
							mergeTotals[it.ItemID] += it.Ammt;
						}
					}
					else
					{
						mergedList.Add(it);
					}
				}

				for (int i = 0; i < mergeOrder.Count; i++)
				{
					ushort itemId = mergeOrder[i];
					int rem = mergeTotals[itemId];
					InvItem tpl = mergeTemplates[itemId];
					while (rem > 0)
					{
						byte stackAmt = (byte)(rem > 50 ? 50 : rem);
						InvItem stack = new InvItem();
						stack.CopyFrom(tpl);
						stack.Ammt = stackAmt;
						stack.Parent = 0;
						mergedList.Add(stack);
						rem -= stackAmt;
					}
				}

				int mergedDelta = countBeforeMerge - mergedList.Count;
				if (mergedDelta < 0) mergedDelta = 0;

				// Step C: Categorized stable sort
				List<SortEntry> entries = new List<SortEntry>(mergedList.Count);
				for (int i = 0; i < mergedList.Count; i++)
				{
					SortEntry entry = new SortEntry();
					entry.Item = mergedList[i];
					entry.OriginalOrder = i;
					entry.Category = GetSortCategory(mergedList[i]);
					entries.Add(entry);
				}
				entries.Sort(CompareSortEntries);

				// Step D: Safe 5x10 placement into temporary grid with atomic rollback on failure
				InvItem[] newGrid = new InvItem[50];
				for (int i = 0; i < 50; i++)
				{
					newGrid[i] = new InvItem();
				}

				for (int i = 0; i < entries.Count; i++)
				{
					InvItem it = entries[i].Item;
					byte placedCell = 0;
					for (byte cell = 1; cell <= 50; cell++)
					{
						if (CanPlaceInGrid(newGrid, cell, it))
						{
							placedCell = cell;
							break;
						}
					}
					if (placedCell == 0)
					{
						for (int rIdx = 0; rIdx < 50; rIdx++)
						{
							m_Items[rIdx].CopyFrom(snapshot[rIdx]);
						}
						RebuildOccupancy();
						failReason = "背包內大型物品空間不足，無法自動重排，請先空出幾格再試";
						return false;
					}

					newGrid[placedCell - 1].CopyFrom(it);
					newGrid[placedCell - 1].Parent = 0;
					int h = Math.Max(1, it.Height);
					int w = Math.Max(1, it.Width);
					if (h > 1 || w > 1)
					{
						byte[] rc = NumbertoMatrix(placedCell);
						for (int rr = 0; rr < h; rr++)
						{
							for (int cc = 0; cc < w; cc++)
							{
								if (rr == 0 && cc == 0) continue;
								byte occKey = (byte)MatrixtoNumber(rc[0] + rr, rc[1] + cc);
								newGrid[occKey - 1].Clear();
								newGrid[occKey - 1].Parent = placedCell;
							}
						}
					}
				}

				// Check if any slot actually changed
				bool changed = false;
				for (int i = 0; i < 50; i++)
				{
					InvItem oldIt = snapshot[i];
					InvItem newIt = newGrid[i];
					if (oldIt.ItemID != newIt.ItemID ||
						oldIt.Ammt != newIt.Ammt ||
						oldIt.Parent != newIt.Parent ||
						oldIt.Damage != newIt.Damage ||
						oldIt.SocketID != newIt.SocketID ||
						oldIt.BombID != newIt.BombID ||
						oldIt.SewID != newIt.SewID ||
						oldIt.Forge != newIt.Forge ||
						oldIt.Charge != newIt.Charge)
					{
						changed = true;
						break;
					}
				}

				// Apply sorted layout and rebuild occupancy
				for (int i = 0; i < 50; i++)
				{
					m_Items[i].CopyFrom(newGrid[i]);
				}
				RebuildOccupancy();

				mergedStacks = mergedDelta;
				totalItems = entries.Count;

				// Step E: Instant client sync (clear old primary slots via AC 23,9 then push full AC 23,5)
				if (changed && owner != null)
				{
					for (int i = 0; i < oldPrimarySlots.Count; i++)
					{
						SendPacket clearPkt = new SendPacket(17652);
						clearPkt.Pack8(23);
						clearPkt.Pack8(9);
						clearPkt.Pack8(oldPrimarySlots[i].Key);
						clearPkt.Pack8(oldPrimarySlots[i].Value);
						owner.Send(clearPkt);
					}
					byte[] ac23_5 = GetAC23_5();
					if (ac23_5 != null)
					{
						owner.Send(new SendPacket(ac23_5));
					}
					MarkOwnerDirty();
				}

				return true;
			}
		}

		public void onItemUsed(byte slot, byte tgrt, byte ammt)
		{
			if (owner == null)
			{
				return;
			}
			bool shouldSendUnlock = true;
			try
			{
				if (slot < 1 || slot > 50)
				{
					return;
				}
				if (ammt == 0) ammt = 1;
				InvItem src;
				ushort specialCandidateId = 0;
				bool toggleTent = false;
				lock (mylock)
				{
					if (this[slot].ItemID == 0 && this[slot].Parent >= 1 && this[slot].Parent <= 50)
					{
						slot = this[slot].Parent;
					}
					src = this[slot];
					if (src == null || src.ItemID == 0 || src.Ammt == 0)
					{
						return;
					}
					if (src.Type == eItemType.Tent)
					{
						toggleTent = true;
					}
					if (!toggleTent)
					{
						if (src.Type == eItemType.Vehicle || Player.OnVehicleItemUsed != null)
						{
							if (src.Type == eItemType.Vehicle)
							{
								if (Player.OnVehicleItemUsed != null)
								{
									Player.OnVehicleItemUsed(owner, slot, src.ItemID);
								}
								else
								{
									owner.MountVehicle(src.ItemID, true);
								}
								return;
							}
							if (src.ItemID >= 48000 && src.ItemID < 49000 && Player.OnVehicleItemUsed != null)
							{
								Player.OnVehicleItemUsed(owner, slot, src.ItemID);
								return;
							}
						}
						specialCandidateId = src.ItemID;
					}
				}
				if (toggleTent)
				{
					if (owner.Tent != null)
					{
						if (owner.Tent.IsClosed)
							owner.Tent.Open();
						else
							owner.Tent.Close();
						// Tent Open/Close uses its own protocol flow; suppress AC 23,15 when Tent is present
						shouldSendUnlock = false;
					}
					return;
				}
				if (specialCandidateId != 0)
				{
					if (Player.OnSpecialItemUsedWithTarget != null)
					{
						if (Player.OnSpecialItemUsedWithTarget(owner, slot, tgrt, specialCandidateId))
						{
							// Handled by external delegate (includes unlock policy)
							shouldSendUnlock = false;
							return;
						}
					}
					else if (Player.OnSpecialItemUsed != null)
					{
						if (Player.OnSpecialItemUsed(owner, slot, specialCandidateId))
						{
							// Handled by external delegate (includes unlock policy)
							shouldSendUnlock = false;
							return;
						}
					}
				}
				lock (mylock)
				{
					src = this[slot];
					if (src == null || src.ItemID == 0 || src.Ammt == 0)
					{
						return;
					}
					int hpPer = src.RestoreHP;
					int spPer = src.RestoreSP;
					bool fullHp = src.FullRestoreHP;
					bool fullSp = src.FullRestoreSP;
					bool canHealHp = (hpPer > 0 || fullHp);
					bool canHealSp = (spPer > 0 || fullSp);
					bool isConsumable = (canHealHp || canHealSp) &&
						(src.Type == eItemType.Prepared_Food ||
						 src.Type == eItemType.Dropped_Food ||
						 src.Type == eItemType.Battle_Item ||
						 src.Type == eItemType.Item ||
						 src.Type == eItemType.Pet_Fruit);
					if (!isConsumable)
					{
						return;
					}
					byte useAmt = (fullHp || fullSp) ? (byte)1 : ammt;
					if (tgrt >= 1 && tgrt <= 4)
					{
						PetData pet = owner.GetPet(tgrt);
						if (pet == null)
						{
							return;
						}
						if (pet.CurHP >= pet.FullHP && canHealHp && !canHealSp)
						{
							return;
						}
						if (pet.CurSP >= pet.FullSP && canHealSp && !canHealHp)
						{
							return;
						}
						if (pet.CurHP >= pet.FullHP && pet.CurSP >= pet.FullSP)
						{
							return;
						}
						InvItem usedPet = RemoveItem(slot, useAmt, true);
						if (usedPet == null || usedPet.Ammt == 0)
						{
							return;
						}
						if (fullHp)
						{
							pet.CurHP = pet.FullHP;
						}
						else if (hpPer > 0)
						{
							pet.CurHP = Math.Min(pet.FullHP, pet.CurHP + hpPer * usedPet.Ammt);
						}
						if (fullSp)
						{
							pet.CurSP = pet.FullSP;
						}
						else if (spPer > 0)
						{
							pet.CurSP = Math.Min(pet.FullSP, pet.CurSP + spPer * usedPet.Ammt);
						}
						owner.SendPetStat(pet.Slot, 25, pet.CurHP, 0);
						owner.SendPetStat(pet.Slot, 26, pet.CurSP, 0);
						owner.SavePetsNow();
						return;
					}
					if (tgrt != 0)
					{
						return;
					}
					if (owner.CurHP >= owner.FullHP && canHealHp && !canHealSp)
					{
						return;
					}
					if (owner.CurSP >= owner.FullSP && canHealSp && !canHealHp)
					{
						return;
					}
					if (owner.CurHP >= owner.FullHP && owner.CurSP >= owner.FullSP)
					{
						return;
					}
					InvItem used = RemoveItem(slot, useAmt, true);
					if (used == null || used.Ammt == 0)
					{
						return;
					}
					if (fullHp)
					{
						owner.CurHP = owner.FullHP;
					}
					else if (hpPer > 0)
					{
						owner.CurHP = Math.Min(owner.FullHP, owner.CurHP + hpPer * used.Ammt);
					}
					if (fullSp)
					{
						owner.CurSP = owner.FullSP;
					}
					else if (spPer > 0)
					{
						owner.CurSP = Math.Min(owner.FullSP, owner.CurSP + spPer * used.Ammt);
					}
				}
				owner.Send8_1(false);
				MarkOwnerDirty();
			}
			finally
			{
				if (shouldSendUnlock && owner != null)
				{
					owner.Send(Tools.FromFormat("bb", 23, 15));
				}
			}
		}

		public void onItemCanceled(byte slot)
		{
			if (slot >= 1 && slot <= 50 && m_Items[slot - 1].ItemID > 0)
			{
				eItemType type = m_Items[slot - 1].Type;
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
