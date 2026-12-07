using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using Game;
using Network;
using Network.ActionCodes;
using Server;

namespace Wonderland_Private_Server.ActionCodes
{
	public class AC23 : AC
	{
		private static ConcurrentDictionary<uint, DateTime> _lastWarp = new ConcurrentDictionary<uint, DateTime>();

		internal static ConcurrentDictionary<uint, DateTime> _lastTeleport = new ConcurrentDictionary<uint, DateTime>();

		public override int ID
		{
			get
			{
				return 23;
			}
		}

		public override void ProcessPkt(Player r, RecievePacket p)
		{
			byte b = p.Unpack8();
			try
			{
				File.AppendAllText(System.ServerLog.LogPath("_ac23_debug.log"), string.Format("[{0}] ProcessPkt sub={1}\r\n", DateTime.Now.ToString("HH:mm:ss"), b));
			}
			catch
			{
			}
			switch (b)
			{
			case 2:
				Recv2(r, p);
				break;
			case 54:
				Recv36(r, p);
				break;
			}
		}

		private void Recv2(Player p, RecievePacket r)
		{
			try
			{
				byte b = r.Unpack8();
				byte b2 = r.Unpack8();
				ushort num = (ushort)p.CurMap.MapID;
				EvGroundItem evGroundItem = null;
				List<EvGroundItem> groundItems = EveEventLoader.GetGroundItems(num);
				if (groundItems != null)
				{
					foreach (EvGroundItem item in groundItems)
					{
						if (item.clickId == b)
						{
							evGroundItem = item;
							break;
						}
					}
				}
				if (evGroundItem == null)
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac23_debug.log"), string.Format("[{0}] Recv2 clickID={1} map={2} flag={3} -> no grounditem, ignore\r\n", DateTime.Now.ToString("HH:mm:ss"), b, num, b2));
					return;
				}
				p.Inv.AddItem((ushort)evGroundItem.itemID, 1);
				p.Send(Tools.FromFormat("bbWb", 23, 2, (ushort)evGroundItem.itemID, 1));
				File.AppendAllText(System.ServerLog.LogPath("_ac23_debug.log"), string.Format("[{0}] Recv2 clickID={1} map={2} flag={3} -> grant itemID={4}\r\n", DateTime.Now.ToString("HH:mm:ss"), b, num, b2, evGroundItem.itemID));
			}
			catch (Exception ex)
			{
				File.AppendAllText(System.ServerLog.LogPath("_ac23_debug.log"), string.Format("[{0}] Recv2 EX: {1}\r\n{2}\r\n", DateTime.Now.ToString("HH:mm:ss"), ex.Message, ex.StackTrace));
			}
		}

		private void Recv36(Player p, RecievePacket r)
		{
			try
			{
				DateTime now = DateTime.Now;
				DateTime value;
				if (!_lastWarp.TryGetValue(p.CharID, out value) || !((now - value).TotalSeconds < 5.0))
				{
					_lastWarp[p.CharID] = now;
					File.AppendAllText(System.ServerLog.LogPath("_ac23_debug.log"), string.Format("[{0}] Recv36 ignore (54=open respawn selector; teleport via AC32)\r\n", now.ToString("HH:mm:ss")));
				}
			}
			catch (Exception ex)
			{
				File.AppendAllText(System.ServerLog.LogPath("_ac23_debug.log"), string.Format("[{0}] Recv36 EX: {1}\r\n{2}\r\n", DateTime.Now.ToString("HH:mm:ss"), ex.Message, ex.StackTrace));
			}
		}
	}
}
