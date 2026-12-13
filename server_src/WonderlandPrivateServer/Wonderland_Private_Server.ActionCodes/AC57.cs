using System;
using System.IO;
using Game;
using Network;
using Network.ActionCodes;

namespace Wonderland_Private_Server.ActionCodes
{
	public class AC57 : AC
	{
		private static bool HasRemaining(RecievePacket p, int bytes)
		{
			if (p == null || p.Buffer == null || bytes < 0)
			{
				return false;
			}
			int len = p.Buffer.Length;
			int ptr = p.GetPtr();
			return ptr >= 0 && ptr <= len && ptr <= p.Count && (len - ptr) >= bytes;
		}

		public override int ID
		{
			get
			{
				return 57;
			}
		}

		public override void ProcessPkt(Player r, RecievePacket p)
		{
			if (r == null || !HasRemaining(p, 1))
			{
				return;
			}
			try
			{
				byte sub = p.Unpack8();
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
					if (sub == 1 && HasRemaining(p, 1))
					{
						p.Unpack8();
					}
					r.Send(Tools.FromFormat("bb", 57, 2));
					r.Send(Tools.FromFormat("bb", 20, 8));
					return;
				}
				PacketTrace.Unhandled(r, p, "AC57 unhandled sub");
				r.Send(Tools.FromFormat("bb", 20, 8));
			}
			catch (Exception ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "ProcessPkt", "AC57.cs", 0));
			}
		}
	}
}
