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

		private static ConcurrentDictionary<string, DateTime> _groundRespawn = new ConcurrentDictionary<string, DateTime>();

		private static void Log(string s)
		{
			try
			{
				File.AppendAllText(System.ServerLog.LogPath("_ac23_debug.log"), s + "\r\n");
			}
			catch
			{
			}
		}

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
				if (p == null || p.CurMap == null || p.Inv == null)
				{
					return;
				}
				byte b = r.Unpack8();
				byte b2 = r.Unpack8();
				ushort clickU16 = (ushort)(b | (b2 << 8));
				ushort num = (ushort)p.CurMap.MapID;
				EvGroundItem evGroundItem = null;
				List<EvGroundItem> groundItems = EveEventLoader.GetGroundItems(num);
				if (groundItems != null)
				{
					foreach (EvGroundItem item in groundItems)
					{
						if (item.clickId == clickU16)
						{
							evGroundItem = item;
							break;
						}
					}
					if (evGroundItem == null && b2 != 0)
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
				}
				if (evGroundItem == null || evGroundItem.itemID == 0)
				{
					Log(string.Format("[{0}] Recv2 clickID={1} map={2} flag={3} -> no grounditem, ignore", DateTime.Now.ToString("HH:mm:ss"), b, num, b2));
					return;
				}
				string gKey = p.CharID + ":" + num + ":" + evGroundItem.clickId;
				DateTime readyAt;
				if (_groundRespawn.TryGetValue(gKey, out readyAt) && DateTime.Now < readyAt)
				{
					return;
				}
				int added = p.Inv.AddItem((ushort)evGroundItem.itemID, 1);
				if (added <= 0)
				{
					Log(string.Format("[{0}] Recv2 clickID={1} map={2} -> inv full, reject itemID={3}", DateTime.Now.ToString("HH:mm:ss"), evGroundItem.clickId, num, evGroundItem.itemID));
					return;
				}
				int respawnSec = Math.Max(30, (int)evGroundItem.respawn);
				_groundRespawn[gKey] = DateTime.Now.AddSeconds(respawnSec);
				p.Send(Tools.FromFormat("bbWb", 23, 2, (ushort)evGroundItem.itemID, 1));
				Log(string.Format("[{0}] Recv2 clickID={1} map={2} flag={3} -> grant itemID={4}", DateTime.Now.ToString("HH:mm:ss"), evGroundItem.clickId, num, b2, evGroundItem.itemID));
			}
			catch (Exception ex)
			{
				Log(string.Format("[{0}] Recv2 EX: {1}\r\n{2}", DateTime.Now.ToString("HH:mm:ss"), ex.Message, ex.StackTrace));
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
					Log(string.Format("[{0}] Recv36 ignore (54=open respawn selector; teleport via AC32)", now.ToString("HH:mm:ss")));
				}
			}
			catch (Exception ex)
			{
				Log(string.Format("[{0}] Recv36 EX: {1}\r\n{2}", DateTime.Now.ToString("HH:mm:ss"), ex.Message, ex.StackTrace));
			}
		}
	}
}
