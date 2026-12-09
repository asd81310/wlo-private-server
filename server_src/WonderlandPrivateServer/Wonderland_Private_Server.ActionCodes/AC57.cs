using System;
using System.IO;
using Game;
using Network;
using Network.ActionCodes;

namespace Wonderland_Private_Server.ActionCodes
{
	public class AC57 : AC
	{
		public override int ID
		{
			get
			{
				return 57;
			}
		}

		public override void ProcessPkt(Player r, RecievePacket p)
		{
			if (r == null)
			{
				return;
			}
			byte sub = (p != null && p.GetPtr() < p.Count) ? p.Unpack8() : (byte)0;
			try
			{
				File.AppendAllText(System.ServerLog.LogPath("_playground_debug.log"),
					string.Format("[{0}] AC57 char={1} sub={2}\r\n", DateTime.Now.ToString("HH:mm:ss"), r.CharID, sub));
			}
			catch
			{
			}
			if (sub == 1 || sub == 2 || sub == 0)
			{
				r.Send(Tools.FromFormat("bb", 57, 2));
				r.Send(Tools.FromFormat("bb", 20, 8));
				return;
			}
			PacketTrace.Unhandled(r, p, "AC57 unhandled sub");
			r.Send(Tools.FromFormat("bb", 20, 8));
		}
	}
}
