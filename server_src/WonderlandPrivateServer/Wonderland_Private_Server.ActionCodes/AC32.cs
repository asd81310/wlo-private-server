using System;
using System.Collections.Concurrent;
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
		public static ConcurrentDictionary<uint, DateTime> _lastDialog = new ConcurrentDictionary<uint, DateTime>();

		public static void CleanupPlayer(uint charId)
		{
			if (charId == 0) return;
			DateTime dDt;
			_lastDialog.TryRemove(charId, out dDt);
		}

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
				default:
					PacketTrace.Unhandled(r, p, "AC32 switch has no case for this sub");
					break;
			}
		}

		private void Recv2(Player p, RecievePacket r)
		{
			try
			{
				byte emote = r.Unpack8();
				if (p != null)
				{
					p.Emote = emote;
					if (p.CurMap != null)
					{
						p.CurMap.Broadcast(Tools.FromFormat("bbdb", 32, 2, p.CharID, emote), "Ex", p.CharID);
					}
				}
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac32_debug.log"), string.Format("[{0}] Recv2 emote={1}\r\n", DateTime.Now.ToString("HH:mm:ss"), emote));
				}
				catch
				{
				}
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
			}
			catch (Exception ex)
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac32_debug.log"), string.Format("[{0}] Recv3 EX: {1}\r\n{2}\r\n", DateTime.Now.ToString("HH:mm:ss"), ex.Message, ex.StackTrace));
				}
				catch
				{
				}
			}
		}
	}
}
