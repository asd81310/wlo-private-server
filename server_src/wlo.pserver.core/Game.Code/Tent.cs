using System;
using Game.Maps;
using Network;
using RCLibrary.Core.Networking;

namespace Game.Code
{
	public class Tent : GameMap
	{
		private Player _owner;

		private GameMap _ownerMap;

		private uint _mapx;

		private uint _mapy;

		private bool _locked;

		private bool firstime;

		private bool _closed;

		private ushort _floorcolor = 39062;

		private ushort _wallcolor = 39064;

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
				return _owner.CharID;
			}
			set
			{
			}
		}

		public override string MapName
		{
			get
			{
				return _owner.CharName + "'s Home";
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

		protected override void SendMapInfo(Player t, bool login = false)
		{
			t.Send(Tools.FromFormat("bbw", 62, 14, _floorcolor));
			t.Send(Tools.FromFormat("bbw", 62, 15, _wallcolor));
			SendPacket sendPacket = new SendPacket(17652);
			sendPacket.PackArray(new byte[2] { 65, 7 });
			sendPacket.Pack16(0);
			t.Send(sendPacket);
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
