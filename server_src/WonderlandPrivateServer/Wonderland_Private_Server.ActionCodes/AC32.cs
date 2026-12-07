using System;
using System.Collections.Generic;
using System.IO;
using Game;
using Game.Maps;
using Network;
using Network.ActionCodes;

namespace Wonderland_Private_Server.ActionCodes
{
	public class AC32 : AC
	{
		public static Dictionary<uint, DateTime> _lastDialog = new Dictionary<uint, DateTime>();

		public override int ID
		{
			get
			{
				return 32;
			}
		}

		public override void ProcessPkt(Player r, RecievePacket p)
		{
			switch (p.Unpack8())
			{
			case 2:
				Recv2(r, p);
				break;
			case 3:
				Recv3(r, p);
				break;
			}
		}

		private void Recv2(Player p, RecievePacket r)
		{
			try
			{
				p.Send(Tools.FromFormat("bb", 20, 8));
				_lastDialog[p.CharID] = DateTime.Now;
				File.AppendAllText(System.ServerLog.LogPath("_ac32_debug.log"), string.Format("[{0}] Recv2 dialog advance ack\r\n", DateTime.Now.ToString("HH:mm:ss")));
			}
			catch
			{
			}
		}

		private void Recv3(Player p, RecievePacket r)
		{
			try
			{
				p.Send(Tools.FromFormat("bb", 32, 3));
				DateTime value;
				if (_lastDialog.TryGetValue(p.CharID, out value) && (DateTime.Now - value).TotalSeconds < 90.0)
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac32_debug.log"), string.Format("[{0}] Recv3 dialog-close ack (lastDialog={1})\r\n", DateTime.Now.ToString("HH:mm:ss"), value.ToString("HH:mm:ss")));
					return;
				}
				if (AC23._lastTeleport.TryGetValue(p.CharID, out value) && (DateTime.Now - value).TotalSeconds < 10.0)
				{
					WarpData warpData = new WarpData();
					warpData.DstMap = (ushort)p.CurMap.MapID;
					warpData.DstX_Axis = p.CurX;
					warpData.DstY_Axis = p.CurY;
					bool flag = p.CurMap.Teleport(TeleportType.CmD, p, 0, warpData);
					AC23._lastTeleport[p.CharID] = DateTime.Now;
					File.AppendAllText(System.ServerLog.LogPath("_ac32_debug.log"), string.Format("[{0}] Recv3 cooldown in-place warp map={1} x={2} y={3} ret={4} (last={5})\r\n", DateTime.Now.ToString("HH:mm:ss"), warpData.DstMap, warpData.DstX_Axis, warpData.DstY_Axis, flag, value.ToString("HH:mm:ss")));
					if (p.Flags.HasFlag(PlayerFlag.Warping))
					{
						p.Flags.Add(PlayerFlag.InMap);
						p.Send(Tools.FromFormat("bb", 5, 4));
					}
					p.Send(Tools.FromFormat("bb", 20, 8));
					try
					{
						p.CurHP = p.FullHP;
						p.CurSP = p.FullSP;
					}
					catch
					{
					}
					try
					{
						p.Send8_1();
					}
					catch
					{
					}
					try
					{
						p.Send_5_3();
					}
					catch
					{
					}
					try
					{
						p.Send(Tools.FromFormat("bbbw", 24, 5, 183, 0));
					}
					catch
					{
					}
					try
					{
						p.Send(Tools.FromFormat("bbbw", 24, 5, 53, 0));
					}
					catch
					{
					}
					try
					{
						p.Send(Tools.FromFormat("bbbw", 24, 5, 52, 0));
					}
					catch
					{
					}
					try
					{
						p.Send(Tools.FromFormat("bbbw", 24, 5, 54, 0));
					}
					catch
					{
					}
					try
					{
						p.Send(Tools.FromFormat("bbbswb", 70, 1, 23, "Something", 194, 0));
					}
					catch
					{
					}
					try
					{
						p.Send(Tools.FromFormat("bbb", 20, 33, 0));
					}
					catch
					{
					}
					try
					{
						p.Send(Tools.FromFormat("bbb", 14, 13, 3));
					}
					catch
					{
					}
					try
					{
						p.Send(Tools.FromFormat("bbw", 75, 8, 0));
						return;
					}
					catch
					{
						return;
					}
				}
				WarpData warpData2 = new WarpData();
				warpData2.DstMap = 11016;
				warpData2.DstX_Axis = 582;
				warpData2.DstY_Axis = 975;
				bool flag2 = p.CurMap.Teleport(TeleportType.CmD, p, 0, warpData2);
				AC23._lastTeleport[p.CharID] = DateTime.Now;
				File.AppendAllText(System.ServerLog.LogPath("_ac32_debug.log"), string.Format("[{0}] Recv3 warp map={1} x={2} y={3} ret={4}\r\n", DateTime.Now.ToString("HH:mm:ss"), warpData2.DstMap, warpData2.DstX_Axis, warpData2.DstY_Axis, flag2));
				if (p.Flags.HasFlag(PlayerFlag.Warping))
				{
					p.Flags.Add(PlayerFlag.InMap);
					p.Send(Tools.FromFormat("bb", 5, 4));
				}
				p.Send(Tools.FromFormat("bb", 20, 8));
				try
				{
					p.CurHP = p.FullHP;
					p.CurSP = p.FullSP;
				}
				catch
				{
				}
				try
				{
					p.Send8_1();
				}
				catch
				{
				}
				try
				{
					p.Send_5_3();
				}
				catch
				{
				}
				try
				{
					p.Send(Tools.FromFormat("bbbw", 24, 5, 183, 0));
				}
				catch
				{
				}
				try
				{
					p.Send(Tools.FromFormat("bbbw", 24, 5, 53, 0));
				}
				catch
				{
				}
				try
				{
					p.Send(Tools.FromFormat("bbbw", 24, 5, 52, 0));
				}
				catch
				{
				}
				try
				{
					p.Send(Tools.FromFormat("bbbw", 24, 5, 54, 0));
				}
				catch
				{
				}
				try
				{
					p.Send(Tools.FromFormat("bbbswb", 70, 1, 23, "Something", 194, 0));
				}
				catch
				{
				}
				try
				{
					p.Send(Tools.FromFormat("bbb", 20, 33, 0));
				}
				catch
				{
				}
				try
				{
					p.Send(Tools.FromFormat("bbb", 14, 13, 3));
				}
				catch
				{
				}
				try
				{
					p.Send(Tools.FromFormat("bbw", 75, 8, 0));
				}
				catch
				{
				}
			}
			catch (Exception ex)
			{
				File.AppendAllText(System.ServerLog.LogPath("_ac32_debug.log"), string.Format("[{0}] Recv3 EX: {1}\r\n{2}\r\n", DateTime.Now.ToString("HH:mm:ss"), ex.Message, ex.StackTrace));
			}
		}
	}
}
