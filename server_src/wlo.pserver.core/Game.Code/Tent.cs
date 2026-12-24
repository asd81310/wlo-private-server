using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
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

		public const ushort GarageItemId = 39069;

		public const ushort DisplayPlatformItemId = 39001;

		public const byte GarageSlotCount = 4;

		public const byte PetFurnitureMaxGlobalSlots = 6;

		public const int PetFurnitureRecordSize = 329;

		private readonly List<TentItem> _items = new List<TentItem>();

		private readonly Dictionary<byte, InvItem[]> _cabinetStorage = new Dictionary<byte, InvItem[]>();

		private readonly Dictionary<int, byte> _wardrobeGlobalIdx = new Dictionary<int, byte>();

		private readonly Dictionary<byte, byte> _displayPlatformMap = new Dictionary<byte, byte>();

		private readonly Dictionary<int, PetData> _petFurniturePets = new Dictionary<int, PetData>();

		private readonly Dictionary<int, byte> _petFurnitureGlobalIdx = new Dictionary<int, byte>();

		private readonly Dictionary<uint, byte> _playerFloors = new Dictionary<uint, byte>();

		private uint _bgmTrackIndex;

		private string _bgmName = "";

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

		public static bool IsGarageFurniture(ushort itemId)
		{
			return itemId == GarageItemId;
		}

		public static bool IsDisplayPlatformFurniture(ushort itemId)
		{
			return itemId == DisplayPlatformItemId;
		}

		public static byte GetPetFurnitureSlotCount(ushort itemId)
		{
			switch (itemId)
			{
				case 39009:
				case 39271:
				case 39315:
				case 39351:
					return 1;
				case 39012:
				case 39255:
					return 2;
				case 39124:
				case 39279:
				case 39467:
				case 39498:
				case 39601:
				case 39749:
					return 4;
				default:
					return 0;
			}
		}

		public uint BgmTrackIndex
		{
			get { lock (_tentLock) { return _bgmTrackIndex; } }
		}

		public string BgmName
		{
			get { lock (_tentLock) { return _bgmName; } }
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
				_displayPlatformMap.Clear();
				_petFurniturePets.Clear();
				_petFurnitureGlobalIdx.Clear();
				_bgmTrackIndex = 0u;
				_bgmName = "";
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

		public bool ChangeFurnitureItemId(byte idx, ushort newItemId)
		{
			if (idx == 0 || newItemId == 0) return false;
			lock (_tentLock)
			{
				TentItem ti = null;
				for (int i = 0; i < _items.Count; i++)
				{
					if (_items[i] != null && _items[i].index == idx)
					{
						ti = _items[i];
						break;
					}
				}
				if (ti == null) return false;
				byte savedParentSlot = ti.parentSlot;
				DataFiles.PhxItemInfo info = new DataFiles.PhxItemInfo();
				info.ItemID = newItemId;
				ti.CopyFrom(info);
				ti.parentSlot = savedParentSlot;
			}
			MarkDirty();
			return true;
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
			byte prevDisplayGarageSlot = 0;
			bool hadDisplayMapping = false;
			lock (_tentLock)
			{
				if (HasChildrenUnsafe(idx) || HasCabinetItemsUnsafe(idx) || HasPetFurniturePetsUnsafe(idx))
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
						if (_displayPlatformMap.TryGetValue(idx, out prevDisplayGarageSlot))
						{
							hadDisplayMapping = true;
							_displayPlatformMap.Remove(idx);
						}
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
					if (hadDisplayMapping && prevDisplayGarageSlot >= 1 && prevDisplayGarageSlot <= GarageSlotCount)
					{
						_displayPlatformMap[idx] = prevDisplayGarageSlot;
					}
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
				if (HasChildrenUnsafe(idx) || HasCabinetItemsUnsafe(idx) || HasPetFurniturePetsUnsafe(idx))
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
						_displayPlatformMap.Remove(idx);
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
			byte[] nVal = Inventory.PackItemTail26(item.ItemID, item.Charge, item.SocketID, item.Forge, item.BombID, item.SewID);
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
			// Verified against aLogin.exe 0x007d1a50 case 0xb -> FUN_0075e0b8 (32 bytes after [62, 11]):
			// itemId(2), qty(1), dmg(1), zero(8), cabSlot(1), socketId(2), zero(8), forge(1), bombId(1), sewId(2), zero(4), flag(1)
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(62);
			pkt.Pack8(11);
			InvItem safeItem = (item != null) ? item : new InvItem();
			pkt.Pack16(safeItem.ItemID);
			pkt.Pack8(safeItem.Ammt);
			pkt.Pack8(safeItem.Damage);
			byte[] pad1 = new byte[8];
			pkt.PackArray(pad1);
			pkt.Pack8(cabSlot);
			pkt.Pack16(safeItem.SocketID);
			byte[] pad2 = new byte[8];
			pkt.PackArray(pad2);
			pkt.Pack8(safeItem.Forge);
			pkt.Pack8(safeItem.BombID);
			pkt.Pack16(safeItem.SewID);
			byte[] pad3 = new byte[4];
			pkt.PackArray(pad3);
			pkt.Pack8(0); // flag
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

		// --- Garage (39069) & Display Platform (39001) ---

		private TentItem FindGarageFurnitureUnsafe()
		{
			for (int i = 0; i < _items.Count; i++)
			{
				TentItem ti = _items[i];
				if (ti != null && ti.parentSlot == 0 && ti.index >= 1 && ti.index <= 130 && ti.ItemID == GarageItemId)
				{
					return ti;
				}
			}
			return null;
		}

		public TentItem FindGarageFurniture()
		{
			lock (_tentLock)
			{
				return FindGarageFurnitureUnsafe();
			}
		}

		public bool DepositToGarage(Player r, byte furnSlot, byte invSlot, byte subSlot, out byte actualSubSlot, out InvItem stored)
		{
			actualSubSlot = 0;
			stored = null;
			if (r == null || r.Inv == null || _owner == null || r.CharID != _owner.CharID)
			{
				return false;
			}
			if (furnSlot < 1 || furnSlot > 130 || invSlot < 1 || invSlot > 50 || subSlot > GarageSlotCount)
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
			if (r.ActiveVehicleId != 0)
			{
				ushort resolvedVeh = (Player.ResolveVehicleIdFunc != null) ? Player.ResolveVehicleIdFunc(src.ItemID) : (ushort)0;
				if (r.MatchesVehicleItem(invSlot, r.ActiveVehicleId) || src.ItemID == r.ActiveVehicleId || (resolvedVeh != 0 && resolvedVeh == r.ActiveVehicleId))
				{
					return false;
				}
			}
			byte fullQty = src.Ammt;
			byte targetSub = 0;
			lock (_tentLock)
			{
				TentItem furn = FindFurnitureUnsafe(furnSlot);
				if (furn == null || furn.ItemID != GarageItemId) return false;
				InvItem[] slots = GetOrCreateCabinetUnsafe(furnSlot);
				if (subSlot >= 1 && subSlot <= GarageSlotCount)
				{
					if (slots[subSlot] == null || slots[subSlot].ItemID == 0 || slots[subSlot].Ammt == 0)
					{
						targetSub = subSlot;
					}
				}
				else
				{
					for (byte s = 1; s <= GarageSlotCount; s++)
					{
						if (slots[s] == null || slots[s].ItemID == 0 || slots[s].Ammt == 0)
						{
							targetSub = s;
							break;
						}
					}
				}
				if (targetSub == 0) return false;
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
				if (furn != null && furn.ItemID == GarageItemId && targetSub >= 1 && targetSub <= GarageSlotCount)
				{
					InvItem[] slots = GetOrCreateCabinetUnsafe(furnSlot);
					if (slots[targetSub] == null || slots[targetSub].ItemID == 0 || slots[targetSub].Ammt == 0)
					{
						slots[targetSub] = CloneCabinetItem(removed);
						actualSubSlot = targetSub;
						stored = CloneCabinetItem(slots[targetSub]);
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

		public bool WithdrawFromGarage(Player r, byte furnSlot, byte subSlot, out InvItem moved, out List<byte> clearedDisplaySlots)
		{
			moved = null;
			clearedDisplaySlots = new List<byte>();
			if (r == null || r.Inv == null || _owner == null || r.CharID != _owner.CharID)
			{
				return false;
			}
			if (furnSlot < 1 || furnSlot > 130 || subSlot < 1 || subSlot > GarageSlotCount)
			{
				return false;
			}
			InvItem candidate = null;
			lock (_tentLock)
			{
				TentItem furn = FindFurnitureUnsafe(furnSlot);
				if (furn == null || furn.ItemID != GarageItemId) return false;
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
				slots[subSlot] = new InvItem();
			}
			int placed = r.Inv.AddItem(candidate, 0, true);
			if (placed < candidate.Ammt)
			{
				lock (_tentLock)
				{
					InvItem[] slots = GetOrCreateCabinetUnsafe(furnSlot);
					slots[subSlot] = backup;
				}
				return false;
			}
			lock (_tentLock)
			{
				foreach (KeyValuePair<byte, byte> kv in _displayPlatformMap)
				{
					if (kv.Value == subSlot)
					{
						clearedDisplaySlots.Add(kv.Key);
					}
				}
				for (int i = 0; i < clearedDisplaySlots.Count; i++)
				{
					_displayPlatformMap.Remove(clearedDisplaySlots[i]);
				}
			}
			moved = candidate;
			MarkDirty();
			return true;
		}

		public bool SetDisplayPlatform(byte displayFurnSlot, byte garageSlot, out ushort vehicleItemId)
		{
			vehicleItemId = 0;
			if (displayFurnSlot < 1 || displayFurnSlot > 130 || garageSlot > GarageSlotCount)
			{
				return false;
			}
			lock (_tentLock)
			{
				TentItem disp = FindFurnitureUnsafe(displayFurnSlot);
				if (disp == null || disp.ItemID != DisplayPlatformItemId)
				{
					return false;
				}
				if (garageSlot == 0)
				{
					_displayPlatformMap.Remove(displayFurnSlot);
					vehicleItemId = 0;
				}
				else
				{
					TentItem garage = FindGarageFurnitureUnsafe();
					if (garage == null) return false;
					InvItem[] slots;
					if (!_cabinetStorage.TryGetValue(garage.index, out slots) || slots == null) return false;
					InvItem veh = slots[garageSlot];
					if (veh == null || veh.ItemID == 0 || veh.Ammt == 0) return false;
					_displayPlatformMap[displayFurnSlot] = garageSlot;
					vehicleItemId = veh.ItemID;
				}
			}
			MarkDirty();
			return true;
		}

		public List<byte> ClearDisplayByGarageSlot(byte garageSlot)
		{
			List<byte> cleared = new List<byte>();
			if (garageSlot < 1 || garageSlot > GarageSlotCount) return cleared;
			lock (_tentLock)
			{
				foreach (KeyValuePair<byte, byte> kv in _displayPlatformMap)
				{
					if (kv.Value == garageSlot)
					{
						cleared.Add(kv.Key);
					}
				}
				for (int i = 0; i < cleared.Count; i++)
				{
					_displayPlatformMap.Remove(cleared[i]);
				}
			}
			if (cleared.Count > 0) MarkDirty();
			return cleared;
		}

		public byte GetDisplayPlatformGarageSlot(byte displayFurnSlot)
		{
			if (displayFurnSlot < 1 || displayFurnSlot > 130) return 0;
			lock (_tentLock)
			{
				byte gs;
				return _displayPlatformMap.TryGetValue(displayFurnSlot, out gs) ? gs : (byte)0;
			}
		}

		public string SerializeDisplayPlatforms()
		{
			StringBuilder sb = new StringBuilder();
			lock (_tentLock)
			{
				foreach (KeyValuePair<byte, byte> kv in _displayPlatformMap)
				{
					if (kv.Key < 1 || kv.Key > 130 || kv.Value < 1 || kv.Value > GarageSlotCount) continue;
					if (sb.Length > 0) sb.Append(';');
					sb.Append(kv.Key.ToString(CultureInfo.InvariantCulture));
					sb.Append(':');
					sb.Append(kv.Value.ToString(CultureInfo.InvariantCulture));
				}
			}
			return sb.ToString();
		}

		public void DeserializeDisplayPlatforms(string raw)
		{
			lock (_tentLock)
			{
				_displayPlatformMap.Clear();
				if (string.IsNullOrEmpty(raw)) return;
				string[] entries = raw.Split(';');
				for (int i = 0; i < entries.Length; i++)
				{
					if (string.IsNullOrEmpty(entries[i])) continue;
					string[] parts = entries[i].Split(':');
					if (parts.Length != 2) continue;
					byte dispSlot;
					byte garageSlot;
					if (byte.TryParse(parts[0], out dispSlot) && byte.TryParse(parts[1], out garageSlot)
						&& dispSlot >= 1 && dispSlot <= 130 && garageSlot >= 1 && garageSlot <= GarageSlotCount)
					{
						_displayPlatformMap[dispSlot] = garageSlot;
					}
				}
			}
		}

		public SendPacket BuildGarageAddPacket(ushort furnSlot, byte subSlot, byte globalIdx, InvItem item)
		{
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(62);
			pkt.Pack8(47);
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

		public SendPacket BuildGarageRemovePacket(ushort furnSlot, byte subSlot, byte globalIdx)
		{
			return Tools.FromFormat("bbWbb", 62, 48, furnSlot, subSlot, globalIdx);
		}

		public SendPacket BuildDisplayPlatformPacket(uint ownerCharId, uint garageSlot, ushort displayFurnSlot, ushort vehicleItemId)
		{
			return Tools.FromFormat("bbddWW", 62, 55, ownerCharId, garageSlot, displayFurnSlot, vehicleItemId);
		}

		public void SendGarageContents(Player t)
		{
			if (t == null || _owner == null || t.CharID != _owner.CharID) return;
			List<SendPacket> packets = new List<SendPacket>();
			lock (_tentLock)
			{
				for (int i = 0; i < _items.Count; i++)
				{
					TentItem ti = _items[i];
					if (ti == null || ti.parentSlot != 0 || ti.index == 0 || ti.index > 130 || ti.ItemID != GarageItemId) continue;
					InvItem[] slots;
					if (!_cabinetStorage.TryGetValue(ti.index, out slots) || slots == null) continue;
					for (byte s = 1; s <= GarageSlotCount && s < slots.Length; s++)
					{
						InvItem it = slots[s];
						if (it != null && it.ItemID > 0 && it.Ammt > 0)
						{
							packets.Add(BuildGarageAddPacket(ti.index, s, s, it));
						}
					}
				}
			}
			for (int i = 0; i < packets.Count; i++)
			{
				t.Send(packets[i]);
			}
		}

		public void SendDisplayPlatforms(Player t)
		{
			if (t == null || _owner == null) return;
			List<SendPacket> packets = new List<SendPacket>();
			uint ownerCid = _owner.CharID;
			lock (_tentLock)
			{
				if (_displayPlatformMap.Count == 0) return;
				TentItem garage = FindGarageFurnitureUnsafe();
				if (garage == null) return;
				InvItem[] slots;
				if (!_cabinetStorage.TryGetValue(garage.index, out slots) || slots == null) return;
				foreach (KeyValuePair<byte, byte> kv in _displayPlatformMap)
				{
					byte dispSlot = kv.Key;
					byte gSlot = kv.Value;
					if (dispSlot < 1 || dispSlot > 130 || gSlot < 1 || gSlot > GarageSlotCount) continue;
					TentItem disp = FindFurnitureUnsafe(dispSlot);
					if (disp == null || disp.ItemID != DisplayPlatformItemId) continue;
					InvItem veh = slots[gSlot];
					if (veh != null && veh.ItemID > 0 && veh.Ammt > 0)
					{
						packets.Add(BuildDisplayPlatformPacket(ownerCid, (uint)gSlot, (ushort)dispSlot, veh.ItemID));
					}
				}
			}
			for (int i = 0; i < packets.Count; i++)
			{
				t.Send(packets[i]);
			}
		}

		// --- Pet Placement Furniture (AC 62, 43/44, FUN_007e680c 12 furniture IDs, globalIdx 1..6) ---

		private static PetData ClonePetData(PetData src)
		{
			if (src == null) return null;
			src.EnsureArrays();
			PetData copy = new PetData();
			copy.Slot = src.Slot;
			copy.NpcID = src.NpcID;
			copy.Name = src.Name ?? "";
			copy.Level = src.Level;
			copy.TotalExp = src.TotalExp;
			copy.CurHP = src.CurHP;
			copy.CurSP = src.CurSP;
			copy.Str = src.Str;
			copy.Con = src.Con;
			copy.Int = src.Int;
			copy.Wis = src.Wis;
			copy.Agi = src.Agi;
			copy.Element = src.Element;
			copy.Amity = src.Amity;
			copy.Reborn = src.Reborn;
			copy.Job = src.Job;
			copy.Potential = src.Potential;
			copy.SkillPoints = src.SkillPoints;
			copy.IsActive = false;
			copy.EnsureArrays();
			for (int i = 0; i < PetData.SkillSlotCount; i++)
			{
				copy.SkillIDs[i] = src.SkillIDs[i];
				copy.SkillLvs[i] = src.SkillLvs[i];
				copy.SkillExps[i] = src.SkillExps[i];
			}
			for (int i = 0; i < PetData.EquipSlotCount; i++)
			{
				copy.EquipIds[i] = src.EquipIds[i];
				copy.EquipDamages[i] = src.EquipDamages[i];
				copy.EquipForges[i] = src.EquipForges[i];
				copy.EquipBombIds[i] = src.EquipBombIds[i];
				copy.EquipSockets[i] = src.EquipSockets[i];
				copy.EquipSewIds[i] = src.EquipSewIds[i];
			}
			copy.EquipMaxHP = src.EquipMaxHP;
			copy.EquipMaxSP = src.EquipMaxSP;
			copy.EquipAtk = src.EquipAtk;
			copy.EquipDef = src.EquipDef;
			copy.EquipMatk = src.EquipMatk;
			copy.EquipMdef = src.EquipMdef;
			copy.EquipSpd = src.EquipSpd;
			return copy;
		}

		private bool HasPetFurniturePetsUnsafe(byte furnSlot)
		{
			if (furnSlot == 0 || furnSlot > 130) return false;
			foreach (KeyValuePair<int, PetData> kv in _petFurniturePets)
			{
				if ((kv.Key >> 8) == furnSlot && kv.Value != null && kv.Value.NpcID > 0)
				{
					return true;
				}
			}
			return false;
		}

		public bool HasStoredPet(ushort npcId)
		{
			if (npcId == 0) return false;
			lock (_tentLock)
			{
				foreach (KeyValuePair<int, PetData> kv in _petFurniturePets)
				{
					if (kv.Value != null && kv.Value.NpcID == npcId)
					{
						return true;
					}
				}
				return false;
			}
		}

		public bool HasPetFurniturePets(byte furnSlot)
		{
			if (furnSlot == 0 || furnSlot > 130) return false;
			lock (_tentLock)
			{
				return HasPetFurniturePetsUnsafe(furnSlot);
			}
		}

		private byte GetOrAllocPetFurnitureGlobalIdxUnsafe(byte furnSlot, byte subSlot)
		{
			int key = MakeWardrobeKey(furnSlot, subSlot);
			byte existing;
			if (_petFurnitureGlobalIdx.TryGetValue(key, out existing) && existing >= 1 && existing <= PetFurnitureMaxGlobalSlots)
			{
				return existing;
			}
			bool[] used = new bool[PetFurnitureMaxGlobalSlots + 1];
			foreach (KeyValuePair<int, byte> kv in _petFurnitureGlobalIdx)
			{
				if (kv.Value >= 1 && kv.Value <= PetFurnitureMaxGlobalSlots)
				{
					used[kv.Value] = true;
				}
			}
			for (byte idx = 1; idx <= PetFurnitureMaxGlobalSlots; idx++)
			{
				if (!used[idx])
				{
					_petFurnitureGlobalIdx[key] = idx;
					return idx;
				}
			}
			return 0;
		}

		public bool CanDepositPetToFurniture(byte furnSlot)
		{
			if (furnSlot < 1 || furnSlot > 130) return false;
			lock (_tentLock)
			{
				TentItem furn = FindFurnitureUnsafe(furnSlot);
				if (furn == null) return false;
				byte maxSlots = GetPetFurnitureSlotCount(furn.ItemID);
				if (maxSlots == 0) return false;
				byte freeSub = 0;
				for (byte s = 1; s <= maxSlots; s++)
				{
					int key = MakeWardrobeKey(furnSlot, s);
					PetData ex;
					if (!_petFurniturePets.TryGetValue(key, out ex) || ex == null || ex.NpcID == 0)
					{
						freeSub = s;
						break;
					}
				}
				if (freeSub == 0) return false;
				bool[] used = new bool[PetFurnitureMaxGlobalSlots + 1];
				foreach (KeyValuePair<int, byte> kv in _petFurnitureGlobalIdx)
				{
					if (kv.Value >= 1 && kv.Value <= PetFurnitureMaxGlobalSlots) used[kv.Value] = true;
				}
				for (int idx = 1; idx <= PetFurnitureMaxGlobalSlots; idx++)
				{
					if (!used[idx]) return true;
				}
				return false;
			}
		}

		public bool DepositPetToFurniture(byte furnSlot, PetData pet, out byte actualSubSlot, out byte globalIdx)
		{
			actualSubSlot = 0;
			globalIdx = 0;
			if (furnSlot < 1 || furnSlot > 130 || pet == null || pet.NpcID == 0) return false;
			lock (_tentLock)
			{
				TentItem furn = FindFurnitureUnsafe(furnSlot);
				if (furn == null) return false;
				byte maxSlots = GetPetFurnitureSlotCount(furn.ItemID);
				if (maxSlots == 0) return false;
				byte freeSub = 0;
				for (byte s = 1; s <= maxSlots; s++)
				{
					int key = MakeWardrobeKey(furnSlot, s);
					PetData ex;
					if (!_petFurniturePets.TryGetValue(key, out ex) || ex == null || ex.NpcID == 0)
					{
						freeSub = s;
						break;
					}
				}
				if (freeSub == 0) return false;
				byte gIdx = GetOrAllocPetFurnitureGlobalIdxUnsafe(furnSlot, freeSub);
				if (gIdx < 1 || gIdx > PetFurnitureMaxGlobalSlots) return false;
				PetData stored = ClonePetData(pet);
				stored.Slot = 0;
				stored.IsActive = false;
				_petFurniturePets[MakeWardrobeKey(furnSlot, freeSub)] = stored;
				actualSubSlot = freeSub;
				globalIdx = gIdx;
			}
			MarkDirty();
			return true;
		}

		public bool WithdrawPetFromFurniture(byte furnSlot, byte subSlot, out byte globalIdx, out PetData pet)
		{
			globalIdx = 0;
			pet = null;
			if (furnSlot < 1 || furnSlot > 130 || subSlot < 1 || subSlot > 4) return false;
			lock (_tentLock)
			{
				TentItem furn = FindFurnitureUnsafe(furnSlot);
				if (furn == null) return false;
				byte maxSlots = GetPetFurnitureSlotCount(furn.ItemID);
				if (maxSlots == 0 || subSlot > maxSlots) return false;
				int key = MakeWardrobeKey(furnSlot, subSlot);
				PetData stored;
				if (!_petFurniturePets.TryGetValue(key, out stored) || stored == null || stored.NpcID == 0) return false;
				byte gIdx = GetOrAllocPetFurnitureGlobalIdxUnsafe(furnSlot, subSlot);
				_petFurniturePets.Remove(key);
				_petFurnitureGlobalIdx.Remove(key);
				globalIdx = gIdx;
				pet = ClonePetData(stored);
			}
			MarkDirty();
			return true;
		}

		public void RestorePetToFurniture(byte furnSlot, byte subSlot, byte globalIdx, PetData pet)
		{
			if (furnSlot < 1 || furnSlot > 130 || subSlot < 1 || subSlot > 4 || pet == null || pet.NpcID == 0) return;
			lock (_tentLock)
			{
				int key = MakeWardrobeKey(furnSlot, subSlot);
				_petFurniturePets[key] = ClonePetData(pet);
				if (globalIdx >= 1 && globalIdx <= PetFurnitureMaxGlobalSlots)
				{
					_petFurnitureGlobalIdx[key] = globalIdx;
				}
			}
		}

		public PetData GetStoredPet(byte furnSlot, byte subSlot)
		{
			if (furnSlot < 1 || furnSlot > 130 || subSlot < 1 || subSlot > 4) return null;
			lock (_tentLock)
			{
				PetData stored;
				if (_petFurniturePets.TryGetValue(MakeWardrobeKey(furnSlot, subSlot), out stored) && stored != null && stored.NpcID > 0)
				{
					return ClonePetData(stored);
				}
			}
			return null;
		}

		public int GetStoredPetCount()
		{
			lock (_tentLock)
			{
				int count = 0;
				foreach (KeyValuePair<int, PetData> kv in _petFurniturePets)
				{
					if (kv.Value != null && kv.Value.NpcID > 0) count++;
				}
				return count;
			}
		}

		public string SerializePetFurniture()
		{
			StringBuilder sb = new StringBuilder();
			lock (_tentLock)
			{
				foreach (KeyValuePair<int, PetData> kv in _petFurniturePets)
				{
					PetData pet = kv.Value;
					if (pet == null || pet.NpcID == 0) continue;
					byte furnSlot = (byte)(kv.Key >> 8);
					byte subSlot = (byte)(kv.Key & 0xFF);
					if (furnSlot < 1 || furnSlot > 130 || subSlot < 1 || subSlot > 4) continue;
					if (sb.Length > 0) sb.Append(';');
					string nameB64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(pet.Name ?? ""));
					sb.Append(furnSlot.ToString(CultureInfo.InvariantCulture)).Append('|');
					sb.Append(subSlot.ToString(CultureInfo.InvariantCulture)).Append('|');
					sb.Append(pet.NpcID.ToString(CultureInfo.InvariantCulture)).Append('|');
					sb.Append(nameB64).Append('|');
					sb.Append(pet.Level.ToString(CultureInfo.InvariantCulture)).Append('|');
					sb.Append(pet.TotalExp.ToString(CultureInfo.InvariantCulture)).Append('|');
					sb.Append(pet.CurHP.ToString(CultureInfo.InvariantCulture)).Append('|');
					sb.Append(pet.CurSP.ToString(CultureInfo.InvariantCulture)).Append('|');
					sb.Append(pet.Str.ToString(CultureInfo.InvariantCulture)).Append('|');
					sb.Append(pet.Con.ToString(CultureInfo.InvariantCulture)).Append('|');
					sb.Append(pet.Int.ToString(CultureInfo.InvariantCulture)).Append('|');
					sb.Append(pet.Wis.ToString(CultureInfo.InvariantCulture)).Append('|');
					sb.Append(pet.Agi.ToString(CultureInfo.InvariantCulture)).Append('|');
					sb.Append(((byte)pet.Element).ToString(CultureInfo.InvariantCulture)).Append('|');
					sb.Append(pet.Amity.ToString(CultureInfo.InvariantCulture)).Append('|');
					sb.Append(pet.Reborn ? "1" : "0").Append('|');
					sb.Append(pet.Job.ToString(CultureInfo.InvariantCulture)).Append('|');
					sb.Append(pet.Potential.ToString(CultureInfo.InvariantCulture)).Append('|');
					sb.Append(pet.SkillPoints.ToString(CultureInfo.InvariantCulture)).Append('|');
					sb.Append(pet.SerializeSkills() ?? "").Append('|');
					sb.Append(pet.SerializeEquips() ?? "");
				}
			}
			return sb.ToString();
		}

		public void DeserializePetFurniture(string raw)
		{
			lock (_tentLock)
			{
				_petFurniturePets.Clear();
				_petFurnitureGlobalIdx.Clear();
				if (string.IsNullOrEmpty(raw)) return;
				string[] entries = raw.Split(';');
				for (int i = 0; i < entries.Length; i++)
				{
					if (string.IsNullOrEmpty(entries[i])) continue;
					string[] cols = entries[i].Split('|');
					if (cols.Length < 21) continue;
					byte furnSlot;
					byte subSlot;
					ushort npcId;
					if (!byte.TryParse(cols[0], out furnSlot) || furnSlot < 1 || furnSlot > 130) continue;
					if (!byte.TryParse(cols[1], out subSlot) || subSlot < 1 || subSlot > 4) continue;
					if (!ushort.TryParse(cols[2], out npcId) || npcId == 0) continue;
					PetData pet = new PetData();
					pet.NpcID = npcId;
					try
					{
						pet.Name = string.IsNullOrEmpty(cols[3]) ? "" : Encoding.UTF8.GetString(Convert.FromBase64String(cols[3]));
					}
					catch
					{
						pet.Name = "";
					}
					byte lvVal; if (byte.TryParse(cols[4], out lvVal) && lvVal > 0) pet.Level = lvVal;
					long expVal; if (long.TryParse(cols[5], out expVal) && expVal >= 0L) pet.TotalExp = expVal;
					int hpVal; if (int.TryParse(cols[6], out hpVal) && hpVal >= 0) pet.CurHP = hpVal;
					int spVal; if (int.TryParse(cols[7], out spVal) && spVal >= 0) pet.CurSP = spVal;
					ushort.TryParse(cols[8], out pet.Str);
					ushort.TryParse(cols[9], out pet.Con);
					ushort.TryParse(cols[10], out pet.Int);
					ushort.TryParse(cols[11], out pet.Wis);
					ushort.TryParse(cols[12], out pet.Agi);
					byte elemByte; byte.TryParse(cols[13], out elemByte);
					pet.Element = (elemByte >= 1 && elemByte <= 4) ? (Affinity)elemByte : Affinity.Normal;
					byte amityVal; if (byte.TryParse(cols[14], out amityVal)) pet.Amity = amityVal;
					byte rebVal; byte.TryParse(cols[15], out rebVal); pet.Reborn = (rebVal != 0);
					byte.TryParse(cols[16], out pet.Job);
					byte.TryParse(cols[17], out pet.Potential);
					ushort.TryParse(cols[18], out pet.SkillPoints);
					pet.DeserializeSkills(cols[19]);
					pet.DeserializeEquips(cols[20]);
					pet.EnsureArrays();
					byte gIdx = GetOrAllocPetFurnitureGlobalIdxUnsafe(furnSlot, subSlot);
					if (gIdx >= 1 && gIdx <= PetFurnitureMaxGlobalSlots)
					{
						_petFurniturePets[MakeWardrobeKey(furnSlot, subSlot)] = pet;
					}
				}
			}
		}

		private static void WriteUInt16LE(byte[] buf, int offset, ushort val)
		{
			buf[offset] = (byte)(val & 0xFF);
			buf[offset + 1] = (byte)(val >> 8);
		}

		private static void WriteUInt32LE(byte[] buf, int offset, uint val)
		{
			buf[offset] = (byte)(val & 0xFF);
			buf[offset + 1] = (byte)((val >> 8) & 0xFF);
			buf[offset + 2] = (byte)((val >> 16) & 0xFF);
			buf[offset + 3] = (byte)((val >> 24) & 0xFF);
		}

		public SendPacket BuildPetFurnitureAddPacket(ushort furnSlot, byte subSlot, byte globalIdx, PetData pet)
		{
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(62);
			pkt.Pack8(43);
			pkt.Pack16(furnSlot);
			pkt.Pack8(subSlot);
			pkt.Pack8(globalIdx);
			byte[] rec = new byte[PetFurnitureRecordSize];
			if (pet != null && pet.NpcID > 0)
			{
				pet.EnsureArrays();
				WriteUInt16LE(rec, 0x00, pet.NpcID);
				byte[] nameBytes = null;
				try
				{
					nameBytes = Encoding.GetEncoding(950).GetBytes(pet.Name ?? "");
				}
				catch
				{
					nameBytes = Encoding.ASCII.GetBytes(pet.Name ?? "");
				}
				int nameLen = (nameBytes != null) ? Math.Min(10, nameBytes.Length) : 0;
				rec[0x02] = (byte)nameLen;
				if (nameLen > 0)
				{
					Buffer.BlockCopy(nameBytes, 0, rec, 0x03, nameLen);
				}
				ushort curHp = (pet.CurHP <= 0) ? (ushort)0 : ((pet.CurHP > (int)ushort.MaxValue) ? ushort.MaxValue : (ushort)pet.CurHP);
				ushort curSp = (pet.CurSP <= 0) ? (ushort)0 : ((pet.CurSP > (int)ushort.MaxValue) ? ushort.MaxValue : (ushort)pet.CurSP);
				WriteUInt16LE(rec, 0x0d, curHp);
				WriteUInt16LE(rec, 0x0f, curSp);
				WriteUInt16LE(rec, 0x11, pet.Str);
				WriteUInt16LE(rec, 0x13, pet.Con);
				WriteUInt16LE(rec, 0x15, pet.Int);
				WriteUInt16LE(rec, 0x17, pet.Agi);
				WriteUInt16LE(rec, 0x19, pet.Wis);
				rec[0x1b] = pet.Level;
				uint totalExp = (pet.TotalExp <= 0L) ? 0u : ((pet.TotalExp > (long)uint.MaxValue) ? uint.MaxValue : (uint)pet.TotalExp);
				WriteUInt32LE(rec, 0x1c, totalExp);
				WriteUInt16LE(rec, 0x20, pet.SkillPoints);
				rec[0x22] = pet.Amity;
				rec[0x23] = (byte)(pet.Reborn ? 1 : 0);
				for (int i = 0; i < 3; i++)
				{
					ushort sid = pet.GetSkillId(i);
					if (sid > 0)
					{
						int skOff = 0x29 + i * 5;
						WriteUInt16LE(rec, skOff, sid);
						rec[skOff + 4] = pet.GetSkillLevel(i);
					}
				}
				for (int s = 0; s < 6; s++)
				{
					ushort eqId = (pet.EquipIds != null && s < pet.EquipIds.Length) ? pet.EquipIds[s] : (ushort)0;
					if (eqId > 0)
					{
						int eqOff = 0x5a + s * 0x22;
						byte dmg = (pet.EquipDamages != null && s < pet.EquipDamages.Length) ? pet.EquipDamages[s] : (byte)0;
						ushort sock = (pet.EquipSockets != null && s < pet.EquipSockets.Length) ? pet.EquipSockets[s] : (ushort)0;
						byte forge = (pet.EquipForges != null && s < pet.EquipForges.Length) ? pet.EquipForges[s] : (byte)0;
						byte bomb = (pet.EquipBombIds != null && s < pet.EquipBombIds.Length) ? pet.EquipBombIds[s] : (byte)0;
						ushort sew = (pet.EquipSewIds != null && s < pet.EquipSewIds.Length) ? pet.EquipSewIds[s] : (ushort)0;
						WriteUInt16LE(rec, eqOff + 0x00, eqId);
						rec[eqOff + 0x02] = dmg;
						WriteUInt16LE(rec, eqOff + 0x0a, sock);
						rec[eqOff + 0x14] = forge;
						rec[eqOff + 0x15] = bomb;
						WriteUInt16LE(rec, eqOff + 0x16, sew);
					}
				}
				rec[0x126] = 1;
				rec[0x12a] = pet.Potential;
				rec[0x12d] = pet.Job;
				rec[0x12e] = (byte)pet.Element;
			}
			pkt.PackArray(rec);
			return pkt;
		}

		public SendPacket BuildPetFurnitureRemovePacket(ushort furnSlot, byte subSlot, byte globalIdx, byte dstPetSlot)
		{
			return Tools.FromFormat("bbWbbb", 62, 44, furnSlot, subSlot, globalIdx, dstPetSlot);
		}

		// --- Jukebox BGM (C->S 62, 61 <-> S->C 62, 59, 1) ---

		public static bool IsValidBgmName(string bgmName)
		{
			if (bgmName == null) return true;
			if (bgmName.Length > 64) return false;
			if (bgmName.IndexOf("..", StringComparison.Ordinal) >= 0) return false;
			for (int i = 0; i < bgmName.Length; i++)
			{
				char ch = bgmName[i];
				bool ok = (ch >= 'A' && ch <= 'Z')
					|| (ch >= 'a' && ch <= 'z')
					|| (ch >= '0' && ch <= '9')
					|| ch == '_' || ch == '-' || ch == '.';
				if (!ok) return false;
			}
			return true;
		}

		public bool SetBgm(uint trackIndex, string bgmName)
		{
			if (bgmName == null) bgmName = "";
			if (!IsValidBgmName(bgmName)) return false;
			lock (_tentLock)
			{
				if (trackIndex == 0u)
				{
					_bgmTrackIndex = 0u;
					_bgmName = "";
				}
				else
				{
					_bgmTrackIndex = trackIndex;
					_bgmName = bgmName;
				}
			}
			MarkDirty();
			return true;
		}

		public string SerializeBgm()
		{
			lock (_tentLock)
			{
				if (_bgmTrackIndex == 0u || string.IsNullOrEmpty(_bgmName)) return "";
				return _bgmTrackIndex.ToString(CultureInfo.InvariantCulture) + "|" + _bgmName;
			}
		}

		public void DeserializeBgm(string raw)
		{
			lock (_tentLock)
			{
				_bgmTrackIndex = 0u;
				_bgmName = "";
				if (string.IsNullOrEmpty(raw)) return;
				int sep = raw.IndexOf('|');
				if (sep <= 0) return;
				uint idx;
				string name = raw.Substring(sep + 1);
				if (uint.TryParse(raw.Substring(0, sep), out idx) && idx > 0u && !string.IsNullOrEmpty(name) && IsValidBgmName(name))
				{
					_bgmTrackIndex = idx;
					_bgmName = name;
				}
			}
		}

		public SendPacket BuildBgmPacket(uint trackIndex, string bgmName)
		{
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(62);
			pkt.Pack8(59);
			pkt.Pack8(1);
			pkt.Pack32(trackIndex);
			if (!string.IsNullOrEmpty(bgmName))
			{
				byte[] ascii = Encoding.ASCII.GetBytes(bgmName);
				if (ascii.Length > 0) pkt.PackArray(ascii);
			}
			return pkt;
		}

		public void SendBgmIfSet(Player t)
		{
			if (t == null) return;
			uint idx;
			string name;
			lock (_tentLock)
			{
				idx = _bgmTrackIndex;
				name = _bgmName;
			}
			if (idx > 0u && !string.IsNullOrEmpty(name))
			{
				t.Send(BuildBgmPacket(idx, name));
			}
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
				// 3. Garage (39069) -> S->C AC 62, 47 (owner-only)
				for (int i = 0; i < _items.Count; i++)
				{
					TentItem ti = _items[i];
					if (ti == null || ti.parentSlot != 0 || ti.index == 0 || ti.index > 130 || ti.ItemID != GarageItemId) continue;
					InvItem[] slots;
					if (!_cabinetStorage.TryGetValue(ti.index, out slots) || slots == null) continue;
					for (byte s = 1; s <= GarageSlotCount && s < slots.Length; s++)
					{
						InvItem it = slots[s];
						if (it != null && it.ItemID > 0 && it.Ammt > 0)
						{
							packets.Add(BuildGarageAddPacket(ti.index, s, s, it));
						}
					}
				}
				// 4. Pet placement furniture (12 IDs, globalIdx 1..6) -> S->C AC 62, 43 (owner-only)
				for (int i = 0; i < _items.Count; i++)
				{
					TentItem ti = _items[i];
					if (ti == null || ti.parentSlot != 0 || ti.index == 0 || ti.index > 130) continue;
					byte maxSlots = GetPetFurnitureSlotCount(ti.ItemID);
					if (maxSlots == 0) continue;
					for (byte s = 1; s <= maxSlots; s++)
					{
						int key = MakeWardrobeKey(ti.index, s);
						PetData storedPet;
						if (_petFurniturePets.TryGetValue(key, out storedPet) && storedPet != null && storedPet.NpcID > 0)
						{
							byte gIdx = GetOrAllocPetFurnitureGlobalIdxUnsafe(ti.index, s);
							if (gIdx >= 1 && gIdx <= PetFurnitureMaxGlobalSlots)
							{
								packets.Add(BuildPetFurnitureAddPacket(ti.index, s, gIdx, storedPet));
							}
						}
					}
				}
				// 5. Independent storage room (39030 儲藏室) & other independent cabinets -> S->C AC 62, 7 (owner-only)
				for (int i = 0; i < _items.Count; i++)
				{
					TentItem ti = _items[i];
					if (ti == null || ti.parentSlot != 0 || ti.index == 0 || ti.index > 130) continue;
					if (GetWardrobeSlotCount(ti.ItemID) > 0 || ti.ItemID == GarageItemId || GetPetFurnitureSlotCount(ti.ItemID) > 0) continue;
					bool shouldSend = (ti.ItemID == 39030);
					if (!shouldSend)
					{
						InvItem[] slots;
						if (_cabinetStorage.TryGetValue(ti.index, out slots) && slots != null)
						{
							for (byte s = 1; s <= CabinetSlotCount && s < slots.Length; s++)
							{
								if (slots[s] != null && slots[s].ItemID > 0 && slots[s].Ammt > 0)
								{
									shouldSend = true;
									break;
								}
							}
						}
					}
					if (shouldSend)
					{
						packets.Add(BuildCabinetListPacket(ti.index));
					}
				}
			}
			for (int i = 0; i < packets.Count; i++)
			{
				t.Send(packets[i]);
			}
		}

		public SendPacket BuildEnlargedPacket(byte sizeLevel, byte floor)
		{
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(65);
			pkt.Pack8(12);
			pkt.Pack8(sizeLevel);
			pkt.Pack8(floor);
			return pkt;
		}

		public SendPacket BuildEnlargedPacket(bool enlarged)
		{
			return BuildEnlargedPacket((byte)(enlarged ? 3 : 1), (byte)0);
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

		private void BroadcastToOccupantsAndOwner(SendPacket pkt)
		{
			if (pkt == null) return;
			Broadcast(pkt);
			if (_owner != null && _owner.CurMap != this && !_owner.isDisconnected())
			{
				try { _owner.Send(pkt); } catch { }
			}
		}

		public void SetFloorColor(ushort color)
		{
			if (color == 0) return;
			lock (_tentLock)
			{
				_floorcolor = color;
			}
			BroadcastToOccupantsAndOwner(TentPackets.FloorColor(color));
			MarkDirty();
		}

		public void SetWallColor(ushort color)
		{
			if (color == 0) return;
			lock (_tentLock)
			{
				_wallcolor = color;
			}
			BroadcastToOccupantsAndOwner(TentPackets.WallColor(color));
			MarkDirty();
		}

		public byte GetPlayerFloor(Player p)
		{
			if (p == null) return 0;
			lock (_tentLock)
			{
				if (!_enlarged) return 0;
				byte fl;
				return _playerFloors.TryGetValue(p.CharID, out fl) ? fl : (byte)0;
			}
		}

		public void SetPlayerFloor(Player p, byte floor)
		{
			if (p == null) return;
			lock (_tentLock)
			{
				_playerFloors[p.CharID] = (_enlarged && floor == 1) ? (byte)1 : (byte)0;
			}
		}

		public bool SwitchFloor(Player p, byte targetFloor)
		{
			if (p == null || p.CurMap != this) return false;
			byte sizeLevel;
			lock (_tentLock)
			{
				if (targetFloor == 1 && !_enlarged) return false;
				if (targetFloor > 1) return false;
				byte curFloor;
				if (_playerFloors.TryGetValue(p.CharID, out curFloor) && curFloor == targetFloor) return false;
				if (!_playerFloors.ContainsKey(p.CharID) && targetFloor == 0) return false;
				_playerFloors[p.CharID] = targetFloor;
				sizeLevel = (byte)(_enlarged ? 3 : 1);
			}
			p.Flags.Add(PlayerFlag.Warping);
			SendPacket ac12 = new SendPacket(17652);
			ac12.Pack8(12);
			ac12.Pack32(p.CharID);
			ac12.Pack16(63507);
			ac12.Pack16(460);
			ac12.Pack16(700);
			ac12.Pack16(0);
			ac12.Pack8(targetFloor);
			ac12.Pack8(sizeLevel);
			ac12.Pack8(0);
			ac12.Pack8(sizeLevel);
			ac12.Pack8(1);
			p.Send(ac12);
			SendMapInfo(p, false);
			return true;
		}

		public bool SetFloor2Color(ushort color)
		{
			if (color == 0) return false;
			lock (_tentLock)
			{
				if (!_enlarged) return false;
				_floor2color = color;
			}
			Player[] occ = GetPlayersSnapshot();
			SendPacket pkt = TentPackets.FloorColor(color);
			for (int i = 0; i < occ.Length; i++)
			{
				if (occ[i] != null && !occ[i].isDisconnected() && GetPlayerFloor(occ[i]) == 1)
				{
					try { occ[i].Send(pkt); } catch { }
				}
			}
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
			Player[] occ = GetPlayersSnapshot();
			SendPacket pkt = TentPackets.WallColor(color);
			for (int i = 0; i < occ.Length; i++)
			{
				if (occ[i] != null && !occ[i].isDisconnected() && GetPlayerFloor(occ[i]) == 1)
				{
					try { occ[i].Send(pkt); } catch { }
				}
			}
			MarkDirty();
			return true;
		}

		public bool SetEnlarged(bool enlarged)
		{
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
			}
			byte sizeLevel = (byte)(enlarged ? 3 : 1);
			BroadcastToOccupantsAndOwner(BuildEnlargedPacket(sizeLevel, 0));
			BroadcastToOccupantsAndOwner(BuildEnlargedPacket(sizeLevel, 1));
			MarkDirty();
			return true;
		}

		public void SetLocked(bool locked)
		{
			lock (_tentLock)
			{
				_locked = locked;
			}
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(65);
			pkt.Pack8(14);
			pkt.Pack8((byte)(locked ? 1 : 0));
			BroadcastToOccupantsAndOwner(pkt);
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
			lock (_tentLock)
			{
				_playerFloors.Remove(pl.CharID);
			}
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
				_playerFloors.Clear();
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
			byte curFloor;
			lock (_tentLock)
			{
				fc1 = _floorcolor;
				wc1 = _wallcolor;
				fc2 = _floor2color;
				wc2 = _wall2color;
				enlarged = _enlarged;
				byte fl;
				curFloor = (enlarged && t != null && _playerFloors.TryGetValue(t.CharID, out fl)) ? fl : (byte)0;
			}
			if (enlarged)
			{
				t.Send(BuildEnlargedPacket(3, 0));
				t.Send(BuildEnlargedPacket(3, 1));
			}

			// AC 62, 4 (FUN_007d7334) zeroes client FloorColor/WallColor; always send 62, 14/15 AFTER 62, 4.
			t.Send(BuildFurnitureListPacket());
			ushort activeFloorColor = (curFloor == 1 && fc2 > 0) ? fc2 : fc1;
			ushort activeWallColor = (curFloor == 1 && wc2 > 0) ? wc2 : wc1;
			t.Send(TentPackets.FloorColor(activeFloorColor));
			t.Send(TentPackets.WallColor(activeWallColor));
			SendAttachedTools(t);
			SendCabinetContents(t);
			SendDisplayPlatforms(t);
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
			SendBgmIfSet(t);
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
