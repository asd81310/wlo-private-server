using System;
using System.Collections.Generic;
using Game.Maps;
using Network;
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

		public bool PlaceFurniture(Player p, byte invSlot, ushort x, ushort y, ushort z, byte rotate, byte floor, out TentItem placed)
		{
			placed = null;
			if (p == null || p.Inv == null || _owner == null || p.CharID != _owner.CharID)
			{
				return false;
			}
			InvItem inv = p.Inv[invSlot];
			if (inv == null || inv.ItemID == 0 || inv.Ammt == 0)
			{
				return false;
			}
			lock (_tentLock)
			{
				byte idx = NextFreeSlotIndex();
				if (idx == 0)
				{
					return false;
				}
				InvItem removed = p.Inv.RemoveItem(invSlot, 1, true);
				if (removed == null || removed.ItemID == 0)
				{
					return false;
				}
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
			}
			MarkDirty();
			return true;
		}

		public bool AddFurnitureDirect(ushort itemId, ushort x, ushort y, ushort z, byte rotate, byte floor, out TentItem placed)
		{
			placed = null;
			if (itemId == 0) return false;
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

		public bool HasChildren(byte parentIdx)
		{
			if (parentIdx == 0) return false;
			lock (_tentLock)
			{
				for (int i = 0; i < _items.Count; i++)
				{
					if (_items[i] != null && _items[i].parentSlot == parentIdx)
					{
						return true;
					}
				}
			}
			return false;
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
			if (p == null || p.Inv == null || _owner == null || p.CharID != _owner.CharID || parentIdx == 0)
			{
				return false;
			}
			InvItem inv = p.Inv[invSlot];
			if (inv == null || inv.ItemID == 0 || inv.Ammt == 0)
			{
				return false;
			}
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
				if (parent == null || parent.parentSlot != 0 || childCount >= 10)
				{
					return false;
				}
				byte idx = NextFreeSlotIndex();
				if (idx == 0) return false;
				InvItem removed = p.Inv.RemoveItem(invSlot, 1, true);
				if (removed == null || removed.ItemID == 0)
				{
					return false;
				}
				TentItem c = new TentItem();
				c.CopyFrom(removed);
				c.index = idx;
				c.parentSlot = parentIdx;
				c.tentX = 0;
				c.tentY = 0;
				c.tentZ = 0;
				c.rotate = 0;
				c.floor = 0;
				_items.Add(c);
				child = c;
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
						if (p.Inv.AddItem(ti.ItemID, 1) <= 0)
						{
							return false;
						}
						itemId = ti.ItemID;
						removed = ti;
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

		public bool MoveFurniture(byte idx, ushort x, ushort y, ushort z, byte rotate, byte floor)
		{
			bool found = false;
			lock (_tentLock)
			{
				for (int i = 0; i < _items.Count; i++)
				{
					TentItem ti = _items[i];
					if (ti != null && ti.index == idx)
					{
						ti.tentX = x;
						ti.tentY = y;
						ti.tentZ = z;
						ti.rotate = rotate;
						if (floor != 255) ti.floor = floor;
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
				for (int i = 0; i < _items.Count; i++)
				{
					if (_items[i] != null && _items[i].index == idx)
					{
						if (p.Inv.AddItem(_items[i].ItemID, 1) <= 0)
						{
							return false;
						}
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

		public bool RemoveFurniture(byte idx)
		{
			TentItem removed = null;
			lock (_tentLock)
			{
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

		public void SetFloorColor(ushort color)
		{
			_floorcolor = color;
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(62);
			pkt.Pack8(14);
			pkt.Pack16(color);
			Broadcast(pkt);
			MarkDirty();
		}

		public void SetWallColor(ushort color)
		{
			_wallcolor = color;
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(62);
			pkt.Pack8(15);
			pkt.Pack16(color);
			Broadcast(pkt);
			MarkDirty();
		}

		public void SetLocked(bool locked)
		{
			_locked = locked;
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
			if (_closed)
			{
				if (_owner == null || !(_owner.CurMap is GameMap))
				{
					return;
				}
				_mapx = _owner.CurX;
				_mapy = _owner.CurY;
				_ownerMap = (GameMap)_owner.CurMap;
				_ownerMap.onTentOpened(this);
				_owner.Send(Tools.FromFormat("bbb", 62, 59, 2));
				_closed = false;
			}
		}

		public void Exit(Player pl)
		{
			if (pl == null) return;
			pl.Flags.Remove(PlayerFlag.InTent);
			if (_ownerMap != null)
			{
				WarpData warpData = new WarpData();
				warpData.DstMap = (ushort)_ownerMap.MapID;
				warpData.DstX_Axis = (ushort)_mapx;
				warpData.DstY_Axis = (ushort)_mapy;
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
			if (!_closed)
			{
				if (_ownerMap != null)
				{
					_ownerMap.onTentClosing(this);
					WarpData warpData = new WarpData();
					warpData.DstMap = (ushort)_ownerMap.MapID;
					warpData.DstX_Axis = (ushort)_mapx;
					warpData.DstY_Axis = (ushort)_mapy;
					Player[] occupants = GetPlayersSnapshot();
					foreach (Player pl in occupants)
					{
						if (pl != null)
						{
							pl.Flags.Remove(PlayerFlag.InTent);
							Warp_Out(0, pl, warpData, false);
							_ownerMap.Warp_In(TeleportType.Regular, pl, warpData, 0);
						}
					}
				}
				_closed = true;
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

		private static void Pack57BRecord(SendPacket pkt, TentItem ti)
		{
			// 57-byte (0x39) TentFurnitureRecord matching aLogin.exe FUN_007cf598
			pkt.Pack16(ti.ItemID);
			pkt.Pack32((uint)ti.tentX);
			pkt.Pack32((uint)ti.tentY);
			pkt.Pack32((uint)((ti.parentSlot == 0 && ti.tentZ == 0) ? 1 : ti.tentZ));
			pkt.Pack8(ti.rotate);
			pkt.Pack16((ushort)ti.parentSlot);
			pkt.PackArray(new byte[30]);
			pkt.Pack8(ti.floor);
			pkt.PackArray(new byte[9]);
		}

		public SendPacket BuildFurnitureAddPacket(TentItem ti)
		{
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(62);
			pkt.Pack8(1);
			pkt.Pack16((ushort)ti.index);
			Pack57BRecord(pkt, ti);
			return pkt;
		}

		public SendPacket BuildFurnitureRemovePacket(ushort slotIdx)
		{
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(62);
			pkt.Pack8(2);
			pkt.Pack16(slotIdx);
			return pkt;
		}

		public SendPacket BuildFurnitureMovePacket(TentItem ti)
		{
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(62);
			pkt.Pack8(3);
			pkt.Pack16((ushort)ti.index);
			pkt.Pack32((uint)ti.tentX);
			pkt.Pack32((uint)ti.tentY);
			pkt.Pack32((uint)(ti.tentZ == 0 ? 1 : ti.tentZ));
			pkt.Pack8(ti.rotate);
			return pkt;
		}

		public SendPacket BuildToolAttachPacket(TentItem child)
		{
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(62);
			pkt.Pack8(5);
			pkt.Pack16((ushort)child.index);
			pkt.Pack16(child.ItemID);
			pkt.Pack16((ushort)child.parentSlot);
			return pkt;
		}

		public SendPacket BuildFurnitureListPacket()
		{
			List<TentItem> items = GetItemsSnapshot();
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(62);
			pkt.Pack8(4);
			pkt.Pack32(_owner != null ? _owner.CharID : 0u);
			for (int i = 0; i < items.Count; i++)
			{
				TentItem ti = items[i];
				if (ti == null || ti.ItemID == 0 || ti.index == 0 || ti.index > 130 || ti.parentSlot > 0) continue;
				pkt.Pack16((ushort)ti.index);
				Pack57BRecord(pkt, ti);
			}
			return pkt;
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
			SendPacket fc = new SendPacket(17652);
			fc.Pack8(62);
			fc.Pack8(14);
			fc.Pack16(_floorcolor);
			t.Send(fc);

			SendPacket wc = new SendPacket(17652);
			wc.Pack8(62);
			wc.Pack8(15);
			wc.Pack16(_wallcolor);
			t.Send(wc);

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
