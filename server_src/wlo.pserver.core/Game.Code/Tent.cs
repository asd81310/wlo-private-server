using System;
using System.Collections.Generic;
using Game.Maps;
using Network;
using Network.Packets;
using RCLibrary.Core.Networking;

namespace Game.Code
{
	public class Tent : GameMap
	{
		public static Action<uint, Tent> OnTentDirty;

		private readonly object _tentLock = new object();

		private Player _owner;

		private GameMap _ownerMap;

		private uint _mapx;

		private uint _mapy;

		private bool _locked;

		private bool _enlarged;

		private ushort _tentType = 36002;

		private bool firstime;

		private bool _closed;

		private bool _starterSeeded;

		private ushort _floorcolor = 39062;

		private ushort _wallcolor = 39064;

		private ushort _floor2color = 39062;

		private ushort _wall2color = 39064;

		public const int CabinetSlotCount = 50;

		public const byte SpecialCabinetFurnSlotBase = 200;

		public const byte SpecialCabinetFurnSlotMin = 201;

		public const byte SpecialCabinetFurnSlotMax = 205;

		public const int WardrobeMaxGlobalSlots = 50;

		private readonly List<TentItem> _items = new List<TentItem>();

		private readonly Dictionary<byte, InvItem[]> _cabinetStorage = new Dictionary<byte, InvItem[]>();

		private readonly Dictionary<int, byte> _wardrobeGlobalIdx = new Dictionary<int, byte>();

		public static bool IsValidCabinetStorageKey(byte furnSlot)
		{
			return (furnSlot >= 1 && furnSlot <= 130)
				|| (furnSlot >= SpecialCabinetFurnSlotMin && furnSlot <= SpecialCabinetFurnSlotMax);
		}

		public static byte GetWardrobeSlotCount(ushort itemId)
		{
			if (itemId == 39018) return 5;
			if (itemId == 39019) return 10;
			return 0;
		}

		public static byte GetSpecialCabinetSlotCount(byte specType)
		{
			if (specType == 4) return 25;
			if (specType >= 1 && specType <= 5) return 10;
			return 0;
		}

		public Player Owner
		{
			get { return _owner; }
		}

		public GameMap OwnerMap
		{
			get { return _ownerMap; }
		}

		public bool IsClosed
		{
			get { return _closed; }
		}

		public bool Locked
		{
			get { return _locked; }
			set { _locked = value; }
		}

		public bool Enlarged
		{
			get { return _enlarged; }
			set { _enlarged = value; }
		}

		public ushort TentType
		{
			get { return _tentType; }
			set { _tentType = value == 0 ? (ushort)36002 : value; }
		}

		public ushort FloorColor
		{
			get { return _floorcolor; }
			set { _floorcolor = value; }
		}

		public ushort WallColor
		{
			get { return _wallcolor; }
			set { _wallcolor = value; }
		}

		public ushort Floor2Color
		{
			get { return _floor2color; }
			set { _floor2color = value; }
		}

		public ushort Wall2Color
		{
			get { return _wall2color; }
			set { _wall2color = value; }
		}

		public uint X
		{
			get
			{
				return _mapx;
			}
		}

		public uint Y
		{
			get
			{
				return _mapy;
			}
		}

		public void ResetToDefaults()
		{
			lock (_tentLock)
			{
				_ownerMap = null;
				_mapx = 0u;
				_mapy = 0u;
				_locked = false;
				_enlarged = false;
				_tentType = 36002;
				firstime = true;
				_closed = true;
				_starterSeeded = false;
				_floorcolor = 39062;
				_wallcolor = 39064;
				_floor2color = 39062;
				_wall2color = 39064;
				_items.Clear();
				_cabinetStorage.Clear();
				_wardrobeGlobalIdx.Clear();
			}
		}

		public override uint MapID
		{
			get
			{
				return _owner != null ? _owner.CharID : 0u;
			}
			set
			{
			}
		}

		public override string MapName
		{
			get
			{
				return (_owner != null ? _owner.CharName : "Unknown") + "'s Home";
			}
		}

		public override MapType Type
		{
			get
			{
				return MapType.Tent;
			}
		}

		public Tent(Player src)
		{
			_owner = src;
			firstime = true;
			_closed = true;
		}

		private void MarkDirty()
		{
			if (_owner != null && _owner.CharID > 0 && OnTentDirty != null)
			{
				try
				{
					OnTentDirty(_owner.CharID, this);
				}
				catch
				{
				}
			}
		}

		public List<TentItem> GetItemsSnapshot()
		{
			lock (_tentLock)
			{
				List<TentItem> copy = new List<TentItem>(_items.Count);
				for (int i = 0; i < _items.Count; i++)
				{
					copy.Add(_items[i]);
				}
				return copy;
			}
		}

		public void LoadItems(List<TentItem> items)
		{
			bool migrated = false;
			lock (_tentLock)
			{
				_items.Clear();
				if (items != null)
				{
					for (int i = 0; i < items.Count; i++)
					{
						TentItem ti = items[i];
						if (ti != null && ti.ItemID > 0)
						{
							if (ti.ItemID == 38049 && ti.tentX == 420 && ti.tentY == 420 && ti.tentZ == 0)
							{
								ti.tentX = 32; ti.tentY = 40; ti.tentZ = 1; ti.rotate = 0; ti.floor = 0;
								migrated = true;
							}
							else if (ti.ItemID == 38055 && ti.tentX == 560 && ti.tentY == 420 && ti.tentZ == 0)
							{
								ti.tentX = 38; ti.tentY = 40; ti.tentZ = 1; ti.rotate = 0; ti.floor = 0;
								migrated = true;
							}
							_items.Add(ti);
						}
					}
				}
				for (int i = 0; i < _items.Count; i++)
				{
					TentItem child = _items[i];
					if (child == null || child.parentSlot == 0) continue;
					for (int j = 0; j < _items.Count; j++)
					{
						TentItem parent = _items[j];
						if (parent != null && parent.index == child.parentSlot)
						{
							if (child.floor != parent.floor)
							{
								child.floor = parent.floor;
								migrated = true;
							}
							break;
						}
					}
				}
				if (_items.Count > 0)
				{
					_starterSeeded = true;
				}
			}
			if (migrated) MarkDirty();
		}

		private void EnsureStarterFacilities()
		{
			if (_starterSeeded) return;
			_starterSeeded = true;
			bool empty;
			lock (_tentLock)
			{
				empty = (_items.Count == 0);
			}
			if (empty)
			{
				TentItem dummy;
				AddFurnitureDirect(38049, 32, 40, 1, 0, 0, out dummy); // 工作平台 (2x2x1, 1F)
				AddFurnitureDirect(38055, 38, 40, 1, 0, 0, out dummy); // 資源回收桶 (1x1x1, 1F)
			}
		}

		public bool HasItem(ushort itemId)
		{
			if (itemId == 0) return false;
			lock (_tentLock)
			{
				for (int i = 0; i < _items.Count; i++)
				{
					if (_items[i] != null && _items[i].ItemID == itemId)
					{
						return true;
					}
				}
			}
			return false;
		}

		public bool HasItemOnFloor(ushort itemId, byte floor)
		{
			if (itemId == 0 || floor > 1) return false;
			lock (_tentLock)
			{
				for (int i = 0; i < _items.Count; i++)
				{
					if (_items[i] != null && _items[i].ItemID == itemId && _items[i].floor == floor)
					{
						return true;
					}
				}
			}
			return false;
		}

		public bool HasAttachedTool(byte parentIdx, ushort itemId)
		{
			if (parentIdx == 0 || itemId == 0) return false;
			lock (_tentLock)
			{
				for (int i = 0; i < _items.Count; i++)
				{
					if (_items[i] != null && _items[i].parentSlot == parentIdx && _items[i].ItemID == itemId)
					{
						return true;
					}
				}
			}
			return false;
		}

		public bool HasUsableItem(ushort itemId, byte preferredFurnSlot, out bool foundBroken)
		{
			foundBroken = false;
			if (itemId == 0) return false;
			lock (_tentLock)
			{
				if (preferredFurnSlot > 0 && preferredFurnSlot <= 130)
				{
					for (int i = 0; i < _items.Count; i++)
					{
						TentItem ti = _items[i];
						if (ti == null || ti.ItemID != itemId) continue;
						if (ti.index != preferredFurnSlot && ti.parentSlot != preferredFurnSlot) continue;
						if (ti.floor == 1 && !_enlarged) continue;
						if (ti.Damage < 100)
						{
							return true;
						}
						foundBroken = true;
					}
				}
				for (int i = 0; i < _items.Count; i++)
				{
					TentItem ti = _items[i];
					if (ti == null || ti.ItemID != itemId) continue;
					if (ti.floor == 1 && !_enlarged) continue;
					if (ti.Damage < 100)
					{
						return true;
					}
					foundBroken = true;
				}
			}
			return false;
		}

		private byte NextFreeSlotIndex()
		{
			for (byte idx = 1; idx <= 130; idx++)
			{
				bool used = false;
				for (int i = 0; i < _items.Count; i++)
				{
					if (_items[i] != null && _items[i].index == idx)
					{
						used = true;
						break;
					}
				}
				if (!used) return idx;
			}
			return 0;
		}

		private static byte ResolveBagSlot(Player p, byte invSlot)
		{
			if (p == null || p.Inv == null || invSlot < 1 || invSlot > 50) return 0;
			InvItem rawSlot = p.Inv[invSlot];
			if (rawSlot != null && rawSlot.ItemID == 0 && rawSlot.Parent >= 1 && rawSlot.Parent <= 50)
			{
				return rawSlot.Parent;
			}
			return invSlot;
		}

		public bool PlaceFurniture(Player p, byte invSlot, ushort x, ushort y, ushort z, byte rotate, byte floor, out TentItem placed)
		{
			placed = null;
			if (p == null || p.Inv == null || _owner == null || p.CharID != _owner.CharID || invSlot < 1 || invSlot > 50 || floor > 1)
			{
				return false;
			}
			invSlot = ResolveBagSlot(p, invSlot);
			if (invSlot < 1 || invSlot > 50)
			{
				return false;
			}
			InvItem inv = p.Inv[invSlot];
			if (inv == null || inv.ItemID == 0 || inv.Ammt == 0)
			{
				return false;
			}
			bool hasSlot;
			lock (_tentLock)
			{
				hasSlot = (NextFreeSlotIndex() != 0);
			}
			if (!hasSlot)
			{
				return false;
			}
			InvItem removed = p.Inv.RemoveItem(invSlot, 1, true);
			if (removed == null || removed.ItemID == 0)
			{
				return false;
			}
			bool added = false;
			lock (_tentLock)
			{
				byte idx = NextFreeSlotIndex();
				if (idx != 0)
				{
					TentItem ti = new TentItem();
					ti.CopyFrom(removed);
					ti.index = idx;
					ti.tentX = x;
					ti.tentY = y;
					ti.tentZ = z;
					ti.rotate = rotate;
					ti.floor = floor;
					_items.Add(ti);
					placed = ti;
					added = true;
				}
			}
			if (!added)
			{
				p.Inv.AddItem(removed, 0, true);
				return false;
			}
			MarkDirty();
			return true;
		}

		public bool AddFurnitureDirect(ushort itemId, ushort x, ushort y, ushort z, byte rotate, byte floor, out TentItem placed)
		{
			placed = null;
			if (itemId == 0 || floor > 1) return false;
			lock (_tentLock)
			{
				byte idx = NextFreeSlotIndex();
				if (idx == 0) return false;
				TentItem ti = new TentItem();
				DataFiles.PhxItemInfo info = new DataFiles.PhxItemInfo();
				info.ItemID = itemId;
				ti.CopyFrom(info);
				ti.index = idx;
				ti.tentX = x;
				ti.tentY = y;
				ti.tentZ = z;
				ti.rotate = rotate;
				ti.floor = floor;
				_items.Add(ti);
				placed = ti;
			}
			MarkDirty();
			return true;
		}

		public bool RestoreFurniture(TentItem original, out TentItem restored)
		{
			restored = null;
			if (original == null || original.ItemID == 0 || original.floor > 1) return false;
			lock (_tentLock)
			{
				byte idx = 0;
				if (original.index >= 1 && original.index <= 130)
				{
					bool occupied = false;
					for (int i = 0; i < _items.Count; i++)
					{
						if (_items[i] != null && _items[i].index == original.index)
						{
							occupied = true;
							break;
						}
					}
					if (!occupied) idx = original.index;
				}
				if (idx == 0) idx = NextFreeSlotIndex();
				if (idx == 0) return false;
				TentItem ti = new TentItem();
				ti.CopyFrom(original);
				ti.index = idx;
				ti.tentX = original.tentX;
				ti.tentY = original.tentY;
				ti.tentZ = original.tentZ;
				ti.rotate = original.rotate;
				ti.floor = original.floor;
				ti.parentSlot = original.parentSlot;
				_items.Add(ti);
				restored = ti;
			}
			MarkDirty();
			return true;
		}

		public TentItem GetFurnitureByIndex(byte idx)
		{
			if (idx == 0) return null;
			lock (_tentLock)
			{
				for (int i = 0; i < _items.Count; i++)
				{
					if (_items[i] != null && _items[i].index == idx)
					{
						return _items[i];
					}
				}
			}
			return null;
		}

		private bool HasChildrenUnsafe(byte parentIdx)
		{
			if (parentIdx == 0) return false;
			for (int i = 0; i < _items.Count; i++)
			{
				if (_items[i] != null && _items[i].parentSlot == parentIdx)
				{
					return true;
				}
			}
			return false;
		}

		public bool HasChildren(byte parentIdx)
		{
			if (parentIdx == 0) return false;
			lock (_tentLock)
			{
				return HasChildrenUnsafe(parentIdx);
			}
		}

		public int CountChildren(byte parentIdx)
		{
			if (parentIdx == 0) return 0;
			int cnt = 0;
			lock (_tentLock)
			{
				for (int i = 0; i < _items.Count; i++)
				{
					if (_items[i] != null && _items[i].parentSlot == parentIdx)
					{
						cnt++;
					}
				}
			}
			return cnt;
		}

		public bool AttachTool(Player p, byte invSlot, byte parentIdx, out TentItem child)
		{
			child = null;
			if (p == null || p.Inv == null || _owner == null || p.CharID != _owner.CharID || parentIdx == 0 || invSlot < 1 || invSlot > 50)
			{
				return false;
			}
			invSlot = ResolveBagSlot(p, invSlot);
			if (invSlot < 1 || invSlot > 50)
			{
				return false;
			}
			InvItem inv = p.Inv[invSlot];
			if (inv == null || inv.ItemID == 0 || inv.Ammt == 0)
			{
				return false;
			}
			bool canAttach = false;
			lock (_tentLock)
			{
				TentItem parent = null;
				int childCount = 0;
				for (int i = 0; i < _items.Count; i++)
				{
					TentItem ti = _items[i];
					if (ti == null) continue;
					if (ti.index == parentIdx) parent = ti;
					if (ti.parentSlot == parentIdx) childCount++;
				}
				if (parent != null && parent.parentSlot == 0 && childCount < 10 && NextFreeSlotIndex() != 0)
				{
					canAttach = true;
				}
			}
			if (!canAttach)
			{
				return false;
			}
			InvItem removed = p.Inv.RemoveItem(invSlot, 1, true);
			if (removed == null || removed.ItemID == 0)
			{
				return false;
			}
			bool attached = false;
			lock (_tentLock)
			{
				TentItem parent = null;
				int childCount = 0;
				for (int i = 0; i < _items.Count; i++)
				{
					TentItem ti = _items[i];
					if (ti == null) continue;
					if (ti.index == parentIdx) parent = ti;
					if (ti.parentSlot == parentIdx) childCount++;
				}
				byte idx = NextFreeSlotIndex();
				if (parent != null && parent.parentSlot == 0 && childCount < 10 && idx != 0)
				{
					TentItem c = new TentItem();
					c.CopyFrom(removed);
					c.index = idx;
					c.parentSlot = parentIdx;
					c.tentX = 0;
					c.tentY = 0;
					c.tentZ = 0;
					c.rotate = 0;
					c.floor = parent.floor;
					_items.Add(c);
					child = c;
					attached = true;
				}
			}
			if (!attached)
			{
				p.Inv.AddItem(removed, 0, true);
				return false;
			}
			MarkDirty();
			return true;
		}

		public bool DetachTool(Player p, byte childIdx, byte parentIdx, out ushort itemId)
		{
			itemId = 0;
			if (p == null || p.Inv == null || _owner == null || p.CharID != _owner.CharID || childIdx == 0)
			{
				return false;
			}
			TentItem removed = null;
			lock (_tentLock)
			{
				for (int i = 0; i < _items.Count; i++)
				{
					TentItem ti = _items[i];
					if (ti != null && ti.index == childIdx && ti.parentSlot > 0 && (parentIdx == 0 || ti.parentSlot == parentIdx))
					{
						removed = ti;
						_items.RemoveAt(i);
						break;
					}
				}
			}
			if (removed == null)
			{
				return false;
			}
			InvItem backItem = BuildReturnedInvItem(removed);
			if (p.Inv.AddItem(backItem, 0, true) <= 0)
			{
				lock (_tentLock)
				{
					_items.Add(removed);
				}
				return false;
			}
			itemId = removed.ItemID;
			MarkDirty();
			return true;
		}

		public bool MoveFurniture(byte idx, ushort x, ushort y, ushort z, byte rotate, byte floor)
		{
			if (idx == 0 || idx > 130) return false;
			if (floor > 1 && floor != 255) return false;
			bool found = false;
			lock (_tentLock)
			{
				for (int i = 0; i < _items.Count; i++)
				{
					TentItem ti = _items[i];
					if (ti != null && ti.index == idx && ti.parentSlot == 0)
					{
						ti.tentX = x;
						ti.tentY = y;
						ti.tentZ = z;
						ti.rotate = rotate;
						if (floor != 255)
						{
							ti.floor = floor;
							for (int j = 0; j < _items.Count; j++)
							{
								if (_items[j] != null && _items[j].parentSlot == idx)
								{
									_items[j].floor = floor;
								}
							}
						}
						found = true;
						break;
					}
				}
			}
			if (found) MarkDirty();
			return found;
		}

		public bool PickupFurniture(Player p, byte idx)
		{
			if (p == null || p.Inv == null || _owner == null || p.CharID != _owner.CharID)
			{
				return false;
			}
			TentItem removed = null;
			lock (_tentLock)
			{
				if (HasChildrenUnsafe(idx) || HasCabinetItemsUnsafe(idx))
				{
					return false;
				}
				for (int i = 0; i < _items.Count; i++)
				{
					if (_items[i] != null && _items[i].index == idx && _items[i].parentSlot == 0)
					{
						removed = _items[i];
						_items.RemoveAt(i);
						_cabinetStorage.Remove(idx);
						break;
					}
				}
			}
			if (removed == null)
			{
				return false;
			}
			InvItem backItem = BuildReturnedInvItem(removed);
			if (p.Inv.AddItem(backItem, 0, true) <= 0)
			{
				lock (_tentLock)
				{
					_items.Add(removed);
				}
				return false;
			}
			MarkDirty();
			return true;
		}

		private static InvItem BuildReturnedInvItem(TentItem removed)
		{
			InvItem item = new InvItem();
			item.CopyFrom(removed);
			item.Ammt = 1;
			item.Parent = 0;
			item.Damage = removed.Damage;
			item.Forge = removed.Forge;
			item.BombID = removed.BombID;
			item.SocketID = removed.SocketID;
			item.SewID = removed.SewID;
			return item;
		}

		public bool RemoveFurniture(byte idx)
		{
			TentItem removed = null;
			lock (_tentLock)
			{
				if (HasChildrenUnsafe(idx) || HasCabinetItemsUnsafe(idx))
				{
					return false;
				}
				for (int i = 0; i < _items.Count; i++)
				{
					if (_items[i] != null && _items[i].index == idx)
					{
						removed = _items[i];
						_items.RemoveAt(i);
						_cabinetStorage.Remove(idx);
						break;
					}
				}
			}
			if (removed != null)
			{
				MarkDirty();
				return true;
			}
			return false;
		}


		private static InvItem CloneCabinetItem(InvItem src)
		{
			InvItem clone = new InvItem();
			if (src == null || src.ItemID == 0 || src.Ammt == 0)
			{
				return clone;
			}
			clone.CopyFrom(src);
			clone.Ammt = src.Ammt;
			clone.Damage = src.Damage;
			clone.Forge = src.Forge;
			clone.SocketID = src.SocketID;
			clone.BombID = src.BombID;
			clone.SewID = src.SewID;
			clone.Charge = src.Charge;
			clone.Parent = 0;
			return clone;
		}

		private TentItem FindFurnitureUnsafe(byte furnSlot)
		{
			if (furnSlot == 0 || furnSlot > 130) return null;
			for (int i = 0; i < _items.Count; i++)
			{
				if (_items[i] != null && _items[i].index == furnSlot && _items[i].ItemID > 0 && _items[i].parentSlot == 0)
				{
					return _items[i];
				}
			}
			return null;
		}

		private InvItem[] GetOrCreateCabinetUnsafe(byte furnSlot)
		{
			InvItem[] slots;
			if (!_cabinetStorage.TryGetValue(furnSlot, out slots) || slots == null || slots.Length != CabinetSlotCount + 1)
			{
				slots = new InvItem[CabinetSlotCount + 1];
				for (int i = 1; i <= CabinetSlotCount; i++)
				{
					slots[i] = new InvItem();
				}
				_cabinetStorage[furnSlot] = slots;
			}
			return slots;
		}

		private bool HasCabinetItemsUnsafe(byte furnSlot)
		{
			if (furnSlot == 0 || furnSlot > 130) return false;
			InvItem[] slots;
			if (!_cabinetStorage.TryGetValue(furnSlot, out slots) || slots == null)
			{
				return false;
			}
			for (int i = 1; i <= CabinetSlotCount && i < slots.Length; i++)
			{
				if (slots[i] != null && slots[i].ItemID > 0 && slots[i].Ammt > 0)
				{
					return true;
				}
			}
			return false;
		}

		public bool HasCabinetItems(byte furnSlot)
		{
			if (furnSlot == 0 || furnSlot > 130) return false;
			lock (_tentLock)
			{
				return HasCabinetItemsUnsafe(furnSlot);
			}
		}

		public InvItem[] GetCabinetSlots(byte furnSlot)
		{
			InvItem[] result = new InvItem[CabinetSlotCount + 1];
			for (int i = 1; i <= CabinetSlotCount; i++)
			{
				result[i] = new InvItem();
			}
			if (!IsValidCabinetStorageKey(furnSlot))
			{
				return result;
			}
			lock (_tentLock)
			{
				InvItem[] slots;
				if (_cabinetStorage.TryGetValue(furnSlot, out slots) && slots != null)
				{
					for (int i = 1; i <= CabinetSlotCount && i < slots.Length; i++)
					{
						if (slots[i] != null && slots[i].ItemID > 0 && slots[i].Ammt > 0)
						{
							result[i] = CloneCabinetItem(slots[i]);
						}
					}
				}
			}
			return result;
		}

		public InvItem[] GetSpecialCabinetSlots(byte specType)
		{
			if (specType < 1 || specType > 5) return new InvItem[1];
			return GetCabinetSlots((byte)(SpecialCabinetFurnSlotBase + specType));
		}

		public Dictionary<byte, Dictionary<byte, InvItem>> GetCabinetSnapshot()
		{
			Dictionary<byte, Dictionary<byte, InvItem>> snapshot = new Dictionary<byte, Dictionary<byte, InvItem>>();
			lock (_tentLock)
			{
				foreach (KeyValuePair<byte, InvItem[]> entry in _cabinetStorage)
				{
					byte furnSlot = entry.Key;
					InvItem[] slots = entry.Value;
					if (!IsValidCabinetStorageKey(furnSlot) || slots == null) continue;
					Dictionary<byte, InvItem> cabMap = null;
					for (byte s = 1; s <= CabinetSlotCount && s < slots.Length; s++)
					{
						if (slots[s] != null && slots[s].ItemID > 0 && slots[s].Ammt > 0)
						{
							if (cabMap == null)
							{
								cabMap = new Dictionary<byte, InvItem>();
							}
							cabMap[s] = CloneCabinetItem(slots[s]);
						}
					}
					if (cabMap != null && cabMap.Count > 0)
					{
						snapshot[furnSlot] = cabMap;
					}
				}
			}
			return snapshot;
		}

		public void ClearCabinetStorage()
		{
			lock (_tentLock)
			{
				_cabinetStorage.Clear();
				_wardrobeGlobalIdx.Clear();
			}
		}

		public void LoadCabinetItems(Dictionary<byte, Dictionary<byte, InvItem>> data)
		{
			lock (_tentLock)
			{
				_cabinetStorage.Clear();
				_wardrobeGlobalIdx.Clear();
				if (data == null) return;
				foreach (KeyValuePair<byte, Dictionary<byte, InvItem>> entry in data)
				{
					byte furnSlot = entry.Key;
					Dictionary<byte, InvItem> cabItems = entry.Value;
					if (!IsValidCabinetStorageKey(furnSlot) || cabItems == null || cabItems.Count == 0) continue;
					InvItem[] slots = GetOrCreateCabinetUnsafe(furnSlot);
					foreach (KeyValuePair<byte, InvItem> slotEntry in cabItems)
					{
						byte cabSlot = slotEntry.Key;
						InvItem it = slotEntry.Value;
						if (cabSlot < 1 || cabSlot > CabinetSlotCount || it == null || it.ItemID == 0 || it.Ammt == 0) continue;
						slots[cabSlot] = CloneCabinetItem(it);
					}
				}
			}
		}

		private byte FindDepositSlotUnsafe(InvItem[] slots, InvItem src, byte requestedCabSlot, byte qty)
		{
			if (requestedCabSlot >= 1 && requestedCabSlot <= CabinetSlotCount)
			{
				InvItem existing = slots[requestedCabSlot];
				if (existing == null || existing.ItemID == 0 || existing.Ammt == 0)
				{
					return requestedCabSlot;
				}
				if (src.Stackable && src.Charge == 0 && existing.Charge == 0 && existing.ItemID == src.ItemID && (int)existing.Ammt + (int)qty <= 50)
				{
					return requestedCabSlot;
				}
				return 0;
			}
			if (src.Stackable && src.Charge == 0)
			{
				for (byte s = 1; s <= CabinetSlotCount; s++)
				{
					InvItem existing = slots[s];
					if (existing != null && existing.ItemID == src.ItemID && existing.Ammt > 0 && existing.Charge == 0 && (int)existing.Ammt + (int)qty <= 50)
					{
						return s;
					}
				}
			}
			for (byte s = 1; s <= CabinetSlotCount; s++)
			{
				InvItem existing = slots[s];
				if (existing == null || existing.ItemID == 0 || existing.Ammt == 0)
				{
					return s;
				}
			}
			return 0;
		}

		public bool DepositToCabinet(Player r, byte furnSlot, byte invSlot, byte cabSlot, byte qty, out byte actualCabSlot, out InvItem stored)
		{
			actualCabSlot = 0;
			stored = null;
			if (r == null || r.Inv == null || _owner == null || r.CharID != _owner.CharID)
			{
				return false;
			}
			if (furnSlot < 1 || furnSlot > 130 || invSlot < 1 || invSlot > 50 || cabSlot > CabinetSlotCount || qty == 0)
			{
				return false;
			}
			invSlot = ResolveBagSlot(r, invSlot);
			if (invSlot < 1 || invSlot > 50)
			{
				return false;
			}
			InvItem src = r.Inv[invSlot];
			if (src == null || src.ItemID == 0 || src.Ammt == 0 || src.isLocked || src.Type == DataFiles.eItemType.Tent)
			{
				return false;
			}
			byte safeQty = (qty > src.Ammt) ? src.Ammt : qty;
			byte preTargetSlot = 0;
			lock (_tentLock)
			{
				if (FindFurnitureUnsafe(furnSlot) == null)
				{
					return false;
				}
				InvItem[] slots = GetOrCreateCabinetUnsafe(furnSlot);
				preTargetSlot = FindDepositSlotUnsafe(slots, src, cabSlot, safeQty);
			}
			if (preTargetSlot == 0)
			{
				return false;
			}
			InvItem removed = r.Inv.RemoveItem(invSlot, safeQty, true);
			if (removed == null || removed.ItemID == 0 || removed.Ammt == 0)
			{
				return false;
			}
			bool ok = false;
			lock (_tentLock)
			{
				if (FindFurnitureUnsafe(furnSlot) != null)
				{
					InvItem[] slots = GetOrCreateCabinetUnsafe(furnSlot);
					byte targetSlot = FindDepositSlotUnsafe(slots, removed, cabSlot, removed.Ammt);
					if (targetSlot >= 1 && targetSlot <= CabinetSlotCount)
					{
						InvItem existing = slots[targetSlot];
						if (existing == null || existing.ItemID == 0 || existing.Ammt == 0)
						{
							slots[targetSlot] = CloneCabinetItem(removed);
						}
						else
						{
							existing.Ammt = (byte)(existing.Ammt + removed.Ammt);
						}
						actualCabSlot = targetSlot;
						stored = CloneCabinetItem(slots[targetSlot]);
						ok = true;
					}
				}
			}
			if (!ok)
			{
				if (r.Inv.AddItem(removed, invSlot, true) <= 0)
				{
					r.Inv.AddItem(removed, 0, true);
				}
				return false;
			}
			MarkDirty();
			return true;
		}

		public bool WithdrawFromCabinet(Player r, byte furnSlot, byte cabSlot, byte invSlot, byte qty, out byte actualInvSlot, out InvItem moved)
		{
			actualInvSlot = 0;
			moved = null;
			if (r == null || r.Inv == null || _owner == null || r.CharID != _owner.CharID)
			{
				return false;
			}
			if (furnSlot < 1 || furnSlot > 130 || cabSlot < 1 || cabSlot > CabinetSlotCount || invSlot > 50 || qty == 0)
			{
				return false;
			}
			InvItem candidate = null;
			byte safeQty = 0;
			lock (_tentLock)
			{
				if (FindFurnitureUnsafe(furnSlot) == null)
				{
					return false;
				}
				InvItem[] slots;
				if (!_cabinetStorage.TryGetValue(furnSlot, out slots) || slots == null)
				{
					return false;
				}
				InvItem slotItem = slots[cabSlot];
				if (slotItem == null || slotItem.ItemID == 0 || slotItem.Ammt == 0)
				{
					return false;
				}
				safeQty = (qty > slotItem.Ammt) ? slotItem.Ammt : qty;
				candidate = CloneCabinetItem(slotItem);
				candidate.Ammt = safeQty;
			}
			if (candidate == null || candidate.ItemID == 0 || safeQty == 0)
			{
				return false;
			}
			List<KeyValuePair<ushort, int>> batch = new List<KeyValuePair<ushort, int>>(1);
			batch.Add(new KeyValuePair<ushort, int>(candidate.ItemID, safeQty));
			if (!r.Inv.CanAddBatch(batch))
			{
				return false;
			}
			if (invSlot >= 1 && invSlot <= 50)
			{
				InvItem dstBag = r.Inv[invSlot];
				if (dstBag != null && (dstBag.ItemID != 0 || dstBag.Parent != 0))
				{
					if (dstBag.Parent != 0 || !candidate.Stackable || candidate.Charge != 0 || dstBag.Charge != 0 || dstBag.ItemID != candidate.ItemID || dstBag.SpaceLeft < safeQty)
					{
						return false;
					}
				}
			}
			InvItem backupSlot = null;
			lock (_tentLock)
			{
				InvItem[] slots;
				if (FindFurnitureUnsafe(furnSlot) == null || !_cabinetStorage.TryGetValue(furnSlot, out slots) || slots == null)
				{
					return false;
				}
				InvItem slotItem = slots[cabSlot];
				if (slotItem == null || slotItem.ItemID != candidate.ItemID || slotItem.Ammt < safeQty)
				{
					return false;
				}
				backupSlot = CloneCabinetItem(slotItem);
				if (safeQty >= slotItem.Ammt)
				{
					slots[cabSlot] = new InvItem();
				}
				else
				{
					slotItem.Ammt = (byte)(slotItem.Ammt - safeQty);
				}
			}
			ushort[] prevIds = new ushort[51];
			byte[] prevAmts = new byte[51];
			for (byte s = 1; s <= 50; s++)
			{
				InvItem it = r.Inv[s];
				if (it != null)
				{
					prevIds[s] = it.ItemID;
					prevAmts[s] = it.Ammt;
				}
			}
			int placed = r.Inv.AddItem(candidate, invSlot, true);
			if (placed < safeQty)
			{
				if (placed > 0 && invSlot >= 1 && invSlot <= 50)
				{
					r.Inv.RemoveItem(invSlot, (byte)placed, true);
				}
				lock (_tentLock)
				{
					InvItem[] slots = GetOrCreateCabinetUnsafe(furnSlot);
					slots[cabSlot] = backupSlot;
				}
				return false;
			}
			if (invSlot >= 1 && invSlot <= 50)
			{
				actualInvSlot = invSlot;
			}
			else
			{
				for (byte s = 1; s <= 50; s++)
				{
					InvItem it = r.Inv[s];
					if (it != null && it.ItemID == candidate.ItemID && (prevIds[s] != candidate.ItemID || it.Ammt > prevAmts[s]))
					{
						actualInvSlot = s;
						break;
					}
				}
			}
			moved = candidate;
			MarkDirty();
			return true;
		}

		public bool MoveInCabinet(byte furnSlot, byte fromCabSlot, byte toCabSlot, byte qty)
		{
			if (furnSlot < 1 || furnSlot > 130 || fromCabSlot < 1 || fromCabSlot > CabinetSlotCount || toCabSlot < 1 || toCabSlot > CabinetSlotCount || fromCabSlot == toCabSlot || qty == 0)
			{
				return false;
			}
			bool changed = false;
			lock (_tentLock)
			{
				if (FindFurnitureUnsafe(furnSlot) == null)
				{
					return false;
				}
				InvItem[] slots;
				if (!_cabinetStorage.TryGetValue(furnSlot, out slots) || slots == null)
				{
					return false;
				}
				InvItem src = slots[fromCabSlot];
				if (src == null || src.ItemID == 0 || src.Ammt == 0)
				{
					return false;
				}
				byte safeQty = (qty > src.Ammt) ? src.Ammt : qty;
				InvItem dst = slots[toCabSlot];
				if (dst == null || dst.ItemID == 0 || dst.Ammt == 0)
				{
					InvItem movedItem = CloneCabinetItem(src);
					movedItem.Ammt = safeQty;
					slots[toCabSlot] = movedItem;
					if (safeQty >= src.Ammt)
					{
						slots[fromCabSlot] = new InvItem();
					}
					else
					{
						src.Ammt = (byte)(src.Ammt - safeQty);
					}
					changed = true;
				}
				else if (src.Stackable && src.Charge == 0 && dst.Charge == 0 && dst.ItemID == src.ItemID && dst.Ammt < 50)
				{
					int space = 50 - dst.Ammt;
					byte transfer = (byte)Math.Min((int)safeQty, space);
					if (transfer > 0)
					{
						dst.Ammt = (byte)(dst.Ammt + transfer);
						if (transfer >= src.Ammt)
						{
							slots[fromCabSlot] = new InvItem();
						}
						else
						{
							src.Ammt = (byte)(src.Ammt - transfer);
						}
						changed = true;
					}
				}
				else if (safeQty >= src.Ammt)
				{
					slots[toCabSlot] = src;
					slots[fromCabSlot] = dst;
					changed = true;
				}
			}
			if (changed)
			{
				MarkDirty();
			}
			return changed;
		}

		private static void PackCabinetItemBlock(SendPacket pkt, byte cabSlot, InvItem item)
		{
			pkt.Pack8(cabSlot);
			pkt.Pack16(item.ItemID);
			pkt.Pack8(item.Ammt);
			pkt.Pack8(item.Damage);
			byte[] nVal = new byte[26];
			nVal[8] = (byte)(item.SocketID & 0xFF);
			nVal[9] = (byte)(item.SocketID >> 8);
			nVal[18] = item.Forge;
			nVal[19] = item.BombID;
			nVal[20] = (byte)(item.SewID & 0xFF);
			nVal[21] = (byte)(item.SewID >> 8);
			pkt.PackArray(nVal);
		}

		public SendPacket BuildCabinetListPacket(byte furnSlot)
		{
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(62);
			pkt.Pack8(7);
			InvItem[] slots = GetCabinetSlots(furnSlot);
			for (byte s = 1; s <= CabinetSlotCount; s++)
			{
				InvItem it = slots[s];
				if (it != null && it.ItemID > 0 && it.Ammt > 0)
				{
					PackCabinetItemBlock(pkt, s, it);
				}
			}
			pkt.Pack16((ushort)furnSlot);
			return pkt;
		}

		public SendPacket BuildCabinetSetSlotPacket(byte cabSlot, InvItem item)
		{
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(62);
			pkt.Pack8(11);
			InvItem safeItem = (item != null) ? item : new InvItem();
			PackCabinetItemBlock(pkt, cabSlot, safeItem);
			return pkt;
		}

		public SendPacket BuildCabinetRemoveSlotPacket(byte cabSlot, byte qty)
		{
			return Tools.FromFormat("bbbb", 62, 13, cabSlot, qty);
		}

		private static int MakeWardrobeKey(byte furnSlot, byte subSlot)
		{
			return ((int)furnSlot << 8) | (int)subSlot;
		}

		private byte GetOrAllocWardrobeGlobalIdxUnsafe(byte furnSlot, byte subSlot)
		{
			int key = MakeWardrobeKey(furnSlot, subSlot);
			byte existing;
			if (_wardrobeGlobalIdx.TryGetValue(key, out existing) && existing >= 1 && existing <= WardrobeMaxGlobalSlots)
			{
				return existing;
			}
			bool[] used = new bool[WardrobeMaxGlobalSlots + 1];
			foreach (KeyValuePair<int, byte> kv in _wardrobeGlobalIdx)
			{
				if (kv.Value >= 1 && kv.Value <= WardrobeMaxGlobalSlots)
				{
					used[kv.Value] = true;
				}
			}
			for (byte idx = 1; idx <= WardrobeMaxGlobalSlots; idx++)
			{
				if (!used[idx])
				{
					_wardrobeGlobalIdx[key] = idx;
					return idx;
				}
			}
			return 0;
		}

		public bool DepositToWardrobe(Player r, byte furnSlot, byte invSlot, byte subSlot, out byte actualSubSlot, out byte globalIdx, out InvItem stored)
		{
			actualSubSlot = 0;
			globalIdx = 0;
			stored = null;
			if (r == null || r.Inv == null || _owner == null || r.CharID != _owner.CharID)
			{
				return false;
			}
			if (furnSlot < 1 || furnSlot > 130 || invSlot < 1 || invSlot > 50)
			{
				return false;
			}
			invSlot = ResolveBagSlot(r, invSlot);
			if (invSlot < 1 || invSlot > 50)
			{
				return false;
			}
			InvItem src = r.Inv[invSlot];
			if (src == null || src.ItemID == 0 || src.Ammt == 0 || src.isLocked || src.Type == DataFiles.eItemType.Tent)
			{
				return false;
			}
			byte fullQty = src.Ammt;
			byte targetSub = 0;
			lock (_tentLock)
			{
				TentItem furn = FindFurnitureUnsafe(furnSlot);
				if (furn == null) return false;
				byte maxSlots = GetWardrobeSlotCount(furn.ItemID);
				if (maxSlots == 0) return false;
				if (subSlot > maxSlots) return false;
				InvItem[] slots = GetOrCreateCabinetUnsafe(furnSlot);
				if (subSlot >= 1)
				{
					if (slots[subSlot] == null || slots[subSlot].ItemID == 0 || slots[subSlot].Ammt == 0)
					{
						targetSub = subSlot;
					}
				}
				else
				{
					for (byte s = 1; s <= maxSlots; s++)
					{
						if (slots[s] == null || slots[s].ItemID == 0 || slots[s].Ammt == 0)
						{
							targetSub = s;
							break;
						}
					}
				}
				if (targetSub == 0) return false;
				int key = MakeWardrobeKey(furnSlot, targetSub);
				byte existingIdx;
				if (!_wardrobeGlobalIdx.TryGetValue(key, out existingIdx) || existingIdx == 0)
				{
					bool hasFree = false;
					bool[] used = new bool[WardrobeMaxGlobalSlots + 1];
					foreach (KeyValuePair<int, byte> kv in _wardrobeGlobalIdx)
					{
						if (kv.Value >= 1 && kv.Value <= WardrobeMaxGlobalSlots) used[kv.Value] = true;
					}
					for (int idx = 1; idx <= WardrobeMaxGlobalSlots; idx++)
					{
						if (!used[idx]) { hasFree = true; break; }
					}
					if (!hasFree) return false;
				}
			}
			InvItem removed = r.Inv.RemoveItem(invSlot, fullQty, true);
			if (removed == null || removed.ItemID == 0 || removed.Ammt == 0)
			{
				return false;
			}
			bool ok = false;
			lock (_tentLock)
			{
				TentItem furn = FindFurnitureUnsafe(furnSlot);
				byte maxSlots = (furn != null) ? GetWardrobeSlotCount(furn.ItemID) : (byte)0;
				if (furn != null && maxSlots > 0 && targetSub >= 1 && targetSub <= maxSlots)
				{
					InvItem[] slots = GetOrCreateCabinetUnsafe(furnSlot);
					if (slots[targetSub] == null || slots[targetSub].ItemID == 0 || slots[targetSub].Ammt == 0)
					{
						byte gIdx = GetOrAllocWardrobeGlobalIdxUnsafe(furnSlot, targetSub);
						if (gIdx >= 1 && gIdx <= WardrobeMaxGlobalSlots)
						{
							slots[targetSub] = CloneCabinetItem(removed);
							actualSubSlot = targetSub;
							globalIdx = gIdx;
							stored = CloneCabinetItem(slots[targetSub]);
							ok = true;
						}
					}
				}
			}
			if (!ok)
			{
				if (r.Inv.AddItem(removed, invSlot, true) <= 0)
				{
					r.Inv.AddItem(removed, 0, true);
				}
				return false;
			}
			MarkDirty();
			return true;
		}

		public bool WithdrawFromWardrobe(Player r, byte furnSlot, byte subSlot, out byte globalIdx, out InvItem moved)
		{
			globalIdx = 0;
			moved = null;
			if (r == null || r.Inv == null || _owner == null || r.CharID != _owner.CharID)
			{
				return false;
			}
			if (furnSlot < 1 || furnSlot > 130 || subSlot < 1)
			{
				return false;
			}
			InvItem candidate = null;
			lock (_tentLock)
			{
				TentItem furn = FindFurnitureUnsafe(furnSlot);
				if (furn == null) return false;
				byte maxSlots = GetWardrobeSlotCount(furn.ItemID);
				if (maxSlots == 0 || subSlot > maxSlots) return false;
				InvItem[] slots;
				if (!_cabinetStorage.TryGetValue(furnSlot, out slots) || slots == null) return false;
				InvItem slotItem = slots[subSlot];
				if (slotItem == null || slotItem.ItemID == 0 || slotItem.Ammt == 0) return false;
				candidate = CloneCabinetItem(slotItem);
			}
			if (candidate == null || candidate.ItemID == 0 || candidate.Ammt == 0) return false;
			List<KeyValuePair<ushort, int>> batch = new List<KeyValuePair<ushort, int>>(1);
			batch.Add(new KeyValuePair<ushort, int>(candidate.ItemID, candidate.Ammt));
			if (!r.Inv.CanAddBatch(batch))
			{
				return false;
			}
			InvItem backup = null;
			byte prevGlobalIdx = 0;
			int key = MakeWardrobeKey(furnSlot, subSlot);
			lock (_tentLock)
			{
				InvItem[] slots;
				if (FindFurnitureUnsafe(furnSlot) == null || !_cabinetStorage.TryGetValue(furnSlot, out slots) || slots == null)
				{
					return false;
				}
				InvItem slotItem = slots[subSlot];
				if (slotItem == null || slotItem.ItemID != candidate.ItemID || slotItem.Ammt != candidate.Ammt)
				{
					return false;
				}
				backup = CloneCabinetItem(slotItem);
				prevGlobalIdx = GetOrAllocWardrobeGlobalIdxUnsafe(furnSlot, subSlot);
				slots[subSlot] = new InvItem();
				_wardrobeGlobalIdx.Remove(key);
			}
			int placed = r.Inv.AddItem(candidate, 0, true);
			if (placed < candidate.Ammt)
			{
				lock (_tentLock)
				{
					InvItem[] slots = GetOrCreateCabinetUnsafe(furnSlot);
					slots[subSlot] = backup;
					if (prevGlobalIdx >= 1 && prevGlobalIdx <= WardrobeMaxGlobalSlots)
					{
						_wardrobeGlobalIdx[key] = prevGlobalIdx;
					}
				}
				return false;
			}
			globalIdx = prevGlobalIdx;
			moved = candidate;
			MarkDirty();
			return true;
		}

		public bool DepositToSpecialCabinet(Player r, byte specType, byte cabSlot, byte invSlot, out InvItem stored)
		{
			stored = null;
			if (r == null || r.Inv == null || _owner == null || r.CharID != _owner.CharID)
			{
				return false;
			}
			byte maxSlots = GetSpecialCabinetSlotCount(specType);
			if (maxSlots == 0 || cabSlot < 1 || cabSlot > maxSlots || invSlot < 1 || invSlot > 50)
			{
				return false;
			}
			invSlot = ResolveBagSlot(r, invSlot);
			if (invSlot < 1 || invSlot > 50)
			{
				return false;
			}
			InvItem src = r.Inv[invSlot];
			if (src == null || src.ItemID == 0 || src.Ammt == 0 || src.isLocked || src.Type == DataFiles.eItemType.Tent)
			{
				return false;
			}
			byte virtualFurnSlot = (byte)(SpecialCabinetFurnSlotBase + specType);
			byte fullQty = src.Ammt;
			lock (_tentLock)
			{
				InvItem[] slots = GetOrCreateCabinetUnsafe(virtualFurnSlot);
				InvItem existing = slots[cabSlot];
				bool isEmpty = (existing == null || existing.ItemID == 0 || existing.Ammt == 0);
				bool canMerge = (!isEmpty && src.Stackable && src.Charge == 0 && existing.Charge == 0
					&& existing.ItemID == src.ItemID && (int)existing.Ammt + (int)fullQty <= 50);
				if (!isEmpty && !canMerge)
				{
					return false;
				}
			}
			InvItem removed = r.Inv.RemoveItem(invSlot, fullQty, true);
			if (removed == null || removed.ItemID == 0 || removed.Ammt == 0)
			{
				return false;
			}
			bool ok = false;
			lock (_tentLock)
			{
				InvItem[] slots = GetOrCreateCabinetUnsafe(virtualFurnSlot);
				InvItem existing = slots[cabSlot];
				bool isEmpty = (existing == null || existing.ItemID == 0 || existing.Ammt == 0);
				if (isEmpty)
				{
					slots[cabSlot] = CloneCabinetItem(removed);
					stored = CloneCabinetItem(slots[cabSlot]);
					ok = true;
				}
				else if (removed.Stackable && removed.Charge == 0 && existing.Charge == 0
					&& existing.ItemID == removed.ItemID && (int)existing.Ammt + (int)removed.Ammt <= 50)
				{
					existing.Ammt = (byte)(existing.Ammt + removed.Ammt);
					stored = CloneCabinetItem(existing);
					ok = true;
				}
			}
			if (!ok)
			{
				if (r.Inv.AddItem(removed, invSlot, true) <= 0)
				{
					r.Inv.AddItem(removed, 0, true);
				}
				return false;
			}
			MarkDirty();
			return true;
		}

		public bool WithdrawFromSpecialCabinet(Player r, byte specType, byte cabSlot, out InvItem moved)
		{
			moved = null;
			if (r == null || r.Inv == null || _owner == null || r.CharID != _owner.CharID)
			{
				return false;
			}
			byte maxSlots = GetSpecialCabinetSlotCount(specType);
			if (maxSlots == 0 || cabSlot < 1 || cabSlot > maxSlots)
			{
				return false;
			}
			byte virtualFurnSlot = (byte)(SpecialCabinetFurnSlotBase + specType);
			InvItem candidate = null;
			lock (_tentLock)
			{
				InvItem[] slots;
				if (!_cabinetStorage.TryGetValue(virtualFurnSlot, out slots) || slots == null)
				{
					return false;
				}
				InvItem slotItem = slots[cabSlot];
				if (slotItem == null || slotItem.ItemID == 0 || slotItem.Ammt == 0)
				{
					return false;
				}
				candidate = CloneCabinetItem(slotItem);
			}
			if (candidate == null || candidate.ItemID == 0 || candidate.Ammt == 0)
			{
				return false;
			}
			List<KeyValuePair<ushort, int>> batch = new List<KeyValuePair<ushort, int>>(1);
			batch.Add(new KeyValuePair<ushort, int>(candidate.ItemID, candidate.Ammt));
			if (!r.Inv.CanAddBatch(batch))
			{
				return false;
			}
			InvItem backup = null;
			lock (_tentLock)
			{
				InvItem[] slots;
				if (!_cabinetStorage.TryGetValue(virtualFurnSlot, out slots) || slots == null)
				{
					return false;
				}
				InvItem slotItem = slots[cabSlot];
				if (slotItem == null || slotItem.ItemID != candidate.ItemID || slotItem.Ammt != candidate.Ammt)
				{
					return false;
				}
				backup = CloneCabinetItem(slotItem);
				slots[cabSlot] = new InvItem();
			}
			int placed = r.Inv.AddItem(candidate, 0, true);
			if (placed < candidate.Ammt)
			{
				lock (_tentLock)
				{
					InvItem[] slots = GetOrCreateCabinetUnsafe(virtualFurnSlot);
					slots[cabSlot] = backup;
				}
				return false;
			}
			moved = candidate;
			MarkDirty();
			return true;
		}

		public SendPacket BuildWardrobeAddPacket(ushort furnSlot, byte subSlot, byte globalIdx, InvItem item)
		{
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(62);
			pkt.Pack8(41);
			pkt.Pack16(furnSlot);
			pkt.Pack8(subSlot);
			pkt.Pack8(globalIdx);
			byte[] raw = new byte[50];
			if (item != null && item.ItemID > 0 && item.Ammt > 0)
			{
				raw[1] = (byte)(item.ItemID & 0xFF);
				raw[2] = (byte)(item.ItemID >> 8);
				raw[3] = item.Ammt;
				raw[4] = item.Damage;
				raw[26] = (byte)(item.SocketID & 0xFF);
				raw[27] = (byte)(item.SocketID >> 8);
				raw[36] = item.Forge;
				raw[37] = item.BombID;
				raw[38] = (byte)(item.SewID & 0xFF);
				raw[39] = (byte)(item.SewID >> 8);
			}
			pkt.PackArray(raw);
			return pkt;
		}

		public SendPacket BuildWardrobeRemovePacket(ushort furnSlot, byte subSlot, byte globalIdx)
		{
			return Tools.FromFormat("bbWbb", 62, 42, furnSlot, subSlot, globalIdx);
		}

		public SendPacket BuildSpecialCabinetAddPacket(byte sub2, byte cabSlot, ushort itemId, byte qty)
		{
			return Tools.FromFormat("bbbbWb", 62, 57, sub2, cabSlot, itemId, qty);
		}

		public SendPacket BuildSpecialCabinetRemovePacket(byte sub2, byte cabSlot)
		{
			return Tools.FromFormat("bbbb", 62, 57, sub2, cabSlot);
		}

		public void SendCabinetContents(Player t)
		{
			if (t == null || _owner == null || t.CharID != _owner.CharID) return;
			List<SendPacket> packets = new List<SendPacket>();
			lock (_tentLock)
			{
				// 1. Wardrobe furniture (39018 小櫥櫃 / 39019 大櫥櫃) -> S->C AC 62, 41
				for (int i = 0; i < _items.Count; i++)
				{
					TentItem ti = _items[i];
					if (ti == null || ti.parentSlot != 0 || ti.index == 0 || ti.index > 130) continue;
					byte maxSlots = GetWardrobeSlotCount(ti.ItemID);
					if (maxSlots == 0) continue;
					InvItem[] slots;
					if (!_cabinetStorage.TryGetValue(ti.index, out slots) || slots == null) continue;
					for (byte s = 1; s <= maxSlots && s < slots.Length; s++)
					{
						InvItem it = slots[s];
						if (it != null && it.ItemID > 0 && it.Ammt > 0)
						{
							byte gIdx = GetOrAllocWardrobeGlobalIdxUnsafe(ti.index, s);
							if (gIdx >= 1 && gIdx <= WardrobeMaxGlobalSlots)
							{
								packets.Add(BuildWardrobeAddPacket(ti.index, s, gIdx, it));
							}
						}
					}
				}
				// 2. Specialized typed cabinets (Type 1..5 -> sub2 = 1, 3, 5, 7, 9) -> S->C AC 62, 57
				for (byte specType = 1; specType <= 5; specType++)
				{
					byte virtualFurnSlot = (byte)(SpecialCabinetFurnSlotBase + specType);
					byte maxSlots = GetSpecialCabinetSlotCount(specType);
					byte addSub2 = (byte)(specType * 2 - 1);
					InvItem[] slots;
					if (!_cabinetStorage.TryGetValue(virtualFurnSlot, out slots) || slots == null) continue;
					for (byte s = 1; s <= maxSlots && s < slots.Length; s++)
					{
						InvItem it = slots[s];
						if (it != null && it.ItemID > 0 && it.Ammt > 0)
						{
							packets.Add(BuildSpecialCabinetAddPacket(addSub2, s, it.ItemID, it.Ammt));
						}
					}
				}
			}
			for (int i = 0; i < packets.Count; i++)
			{
				t.Send(packets[i]);
			}
		}

		public SendPacket BuildFloor2ColorPacket(ushort color)
		{
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(62);
			pkt.Pack8(19);
			pkt.Pack16(color);
			return pkt;
		}

		public SendPacket BuildWall2ColorPacket(ushort color)
		{
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(62);
			pkt.Pack8(20);
			pkt.Pack16(color);
			return pkt;
		}

		public SendPacket BuildEnlargedPacket(bool enlarged)
		{
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(65);
			pkt.Pack8(12);
			pkt.Pack8((byte)(enlarged ? 1 : 0));
			return pkt;
		}

		public bool HasFloorItems(byte floor)
		{
			lock (_tentLock)
			{
				for (int i = 0; i < _items.Count; i++)
				{
					if (_items[i] != null && _items[i].ItemID > 0 && _items[i].floor == floor)
					{
						return true;
					}
				}
			}
			return false;
		}

		public void SetFloorColor(ushort color)
		{
			if (color == 0) return;
			lock (_tentLock)
			{
				_floorcolor = color;
			}
			Broadcast(TentPackets.FloorColor(color));
			MarkDirty();
		}

		public void SetWallColor(ushort color)
		{
			if (color == 0) return;
			lock (_tentLock)
			{
				_wallcolor = color;
			}
			Broadcast(TentPackets.WallColor(color));
			MarkDirty();
		}

		public bool SetFloor2Color(ushort color)
		{
			if (color == 0) return false;
			lock (_tentLock)
			{
				if (!_enlarged) return false;
				_floor2color = color;
			}
			Broadcast(BuildFloor2ColorPacket(color));
			MarkDirty();
			return true;
		}

		public bool SetWall2Color(ushort color)
		{
			if (color == 0) return false;
			lock (_tentLock)
			{
				if (!_enlarged) return false;
				_wall2color = color;
			}
			Broadcast(BuildWall2ColorPacket(color));
			MarkDirty();
			return true;
		}

		public bool SetEnlarged(bool enlarged)
		{
			ushort fc2;
			ushort wc2;
			lock (_tentLock)
			{
				if (!enlarged)
				{
					for (int i = 0; i < _items.Count; i++)
					{
						if (_items[i] != null && _items[i].ItemID > 0 && _items[i].floor == 1)
						{
							return false;
						}
					}
				}
				_enlarged = enlarged;
				fc2 = _floor2color;
				wc2 = _wall2color;
			}
			Broadcast(BuildEnlargedPacket(enlarged));
			if (_owner != null && _owner.CurMap != this)
			{
				_owner.Send(BuildEnlargedPacket(enlarged));
			}
			if (enlarged)
			{
				Broadcast(BuildFloor2ColorPacket(fc2));
				Broadcast(BuildWall2ColorPacket(wc2));
				if (_owner != null && _owner.CurMap != this)
				{
					_owner.Send(BuildFloor2ColorPacket(fc2));
					_owner.Send(BuildWall2ColorPacket(wc2));
				}
			}
			MarkDirty();
			return true;
		}

		public void SetLocked(bool locked)
		{
			lock (_tentLock)
			{
				_locked = locked;
			}
			if (_owner != null)
			{
				SendPacket pkt = new SendPacket(17652);
				pkt.Pack8(65);
				pkt.Pack8(14);
				pkt.Pack8((byte)(locked ? 1 : 0));
				_owner.Send(pkt);
			}
			MarkDirty();
		}

		public void Open()
		{
			GameMap targetMap = null;
			lock (_tentLock)
			{
				if (!_closed)
				{
					return;
				}
				if (_owner == null || !(_owner.CurMap is GameMap) || _owner.CurMap is Tent)
				{
					return;
				}
				_mapx = _owner.CurX;
				_mapy = _owner.CurY;
				_ownerMap = (GameMap)_owner.CurMap;
				targetMap = _ownerMap;
				_closed = false;
			}
			targetMap.onTentOpened(this);
			_owner.Send(Tools.FromFormat("bbb", 62, 59, 2));
		}

		public void Exit(Player pl)
		{
			if (pl == null || pl.CurMap != this) return;
			pl.Flags.Remove(PlayerFlag.InTent);
			if (_ownerMap != null)
			{
				WarpData warpData = new WarpData();
				warpData.DstMap = (ushort)_ownerMap.MapID;
				warpData.DstX_Axis = (ushort)_mapx;
				warpData.DstY_Axis = (ushort)_mapy;
				pl.Flags.Add(PlayerFlag.Warping);
				Warp_Out(0, pl, warpData, false);
				_ownerMap.Warp_In(TeleportType.Regular, pl, warpData, 0);
			}
			else
			{
				pl.Send(Tools.FromFormat("bb", 20, 8));
			}
		}

		public void Close()
		{
			GameMap ownerMap = null;
			uint mapx = 0;
			uint mapy = 0;
			lock (_tentLock)
			{
				if (_closed)
				{
					return;
				}
				_closed = true;
				ownerMap = _ownerMap;
				mapx = _mapx;
				mapy = _mapy;
			}
			if (ownerMap != null)
			{
				bool ownerOnMap = (_owner != null && _owner.CurMap == ownerMap);
				ownerMap.onTentClosing(this);
				WarpData warpData = new WarpData();
				warpData.DstMap = (ushort)ownerMap.MapID;
				warpData.DstX_Axis = (ushort)mapx;
				warpData.DstY_Axis = (ushort)mapy;
				Player[] occupants = GetPlayersSnapshot();
				foreach (Player pl in occupants)
				{
					if (pl != null)
					{
						pl.Flags.Remove(PlayerFlag.InTent);
						if (pl.isDisconnected())
						{
							RemovePlayer(pl);
						}
						else
						{
							pl.Flags.Add(PlayerFlag.Warping);
							Warp_Out(0, pl, warpData, false);
							ownerMap.Warp_In(TeleportType.Regular, pl, warpData, 0);
						}
					}
				}
				if (!ownerOnMap && _owner != null && !_owner.isDisconnected())
				{
					_owner.Send(Tools.FromFormat("bbd", 65, 4, MapID));
				}
			}
		}

		protected override void LoadData()
		{
			base.LoadData();
		}

		public override void Warp_In(TeleportType teletype, Player src, WarpData from = null, byte portalID = 0)
		{
			base.Warp_In(teletype, src, from, portalID);
		}

		public override void Warp_Out(byte portalID, Player src, WarpData To, bool toTent)
		{
			base.Warp_Out(portalID, src, To, toTent);
		}

		public SendPacket BuildFurnitureAddPacket(TentItem ti)
		{
			return TentPackets.FurnitureAdd(ti);
		}

		public SendPacket BuildFurnitureRemovePacket(ushort slotIdx)
		{
			return TentPackets.FurnitureRemove(slotIdx);
		}

		public SendPacket BuildFurnitureMovePacket(TentItem ti)
		{
			return TentPackets.FurnitureMove(ti);
		}

		public SendPacket BuildToolAttachPacket(TentItem child)
		{
			return TentPackets.ToolAttach(child);
		}

		public SendPacket BuildFurnitureListPacket()
		{
			return TentPackets.FurnitureList(_owner != null ? _owner.CharID : 0u, GetItemsSnapshot());
		}

		public void SendAttachedTools(Player t)
		{
			if (t == null) return;
			List<TentItem> items = GetItemsSnapshot();
			for (int i = 0; i < items.Count; i++)
			{
				TentItem ti = items[i];
				if (ti != null && ti.ItemID > 0 && ti.index > 0 && ti.index <= 130 && ti.parentSlot > 0)
				{
					t.Send(BuildToolAttachPacket(ti));
				}
			}
		}

		public void BroadcastAttachedTools()
		{
			List<TentItem> items = GetItemsSnapshot();
			for (int i = 0; i < items.Count; i++)
			{
				TentItem ti = items[i];
				if (ti != null && ti.ItemID > 0 && ti.index > 0 && ti.index <= 130 && ti.parentSlot > 0)
				{
					Broadcast(BuildToolAttachPacket(ti));
				}
			}
		}

		protected override void SendMapInfo(Player t, bool login = false)
		{
			if (_owner != null && t == _owner)
			{
				EnsureStarterFacilities();
			}
			ushort fc1;
			ushort wc1;
			ushort fc2;
			ushort wc2;
			bool enlarged;
			lock (_tentLock)
			{
				fc1 = _floorcolor;
				wc1 = _wallcolor;
				fc2 = _floor2color;
				wc2 = _wall2color;
				enlarged = _enlarged;
			}
			t.Send(TentPackets.FloorColor(fc1));
			t.Send(TentPackets.WallColor(wc1));
			if (enlarged)
			{
				t.Send(BuildEnlargedPacket(true));
				t.Send(BuildFloor2ColorPacket(fc2));
				t.Send(BuildWall2ColorPacket(wc2));
			}

			t.Send(BuildFurnitureListPacket());
			SendAttachedTools(t);
			SendCabinetContents(t);
			t.Send(Tools.FromFormat("bb", 23, 138));
			Player[] snapshot = GetPlayersSnapshot();
			foreach (Player item in snapshot)
			{
				if (item == null) continue;
				t.Send(Tools.FromFormat("bbd", 23, 122, item.CharID));
				t.Send(Tools.FromFormat("bbdb", 10, 3, item.CharID, 255));
				if (item.CharID != t.CharID)
				{
					item.Send(Tools.FromFormat("bbd", 23, 122, t.CharID));
					item.Send(Tools.FromFormat("bbdb", 10, 3, t.CharID, 255));
					if (item.Emote != 0)
					{
						t.Send(Tools.FromFormat("bbdb", 32, 2, item.CharID, item.Emote));
					}
				}
				t.Send(Tools.FromFormat("bbd", 23, 76, item.CharID));
			}
			t.Send(Tools.FromFormat("bb", 23, 102));
			t.Send(Tools.FromFormat("bb", 20, 8));
			t.Flags.Add(PlayerFlag.InTent);
		}

		private void onPlayerLeaving(Player src)
		{
		}

		public override void Process(Player src, RecievePacket data)
		{
			data.SetPtr();
			base.Process(src, data);
		}
	}
}
