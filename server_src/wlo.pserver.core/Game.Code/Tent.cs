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

		private readonly List<TentItem> _items = new List<TentItem>();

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
				if (HasChildrenUnsafe(idx))
				{
					return false;
				}
				for (int i = 0; i < _items.Count; i++)
				{
					if (_items[i] != null && _items[i].index == idx && _items[i].parentSlot == 0)
					{
						removed = _items[i];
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
				if (HasChildrenUnsafe(idx))
				{
					return false;
				}
				for (int i = 0; i < _items.Count; i++)
				{
					if (_items[i] != null && _items[i].index == idx)
					{
						removed = _items[i];
						_items.RemoveAt(i);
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
