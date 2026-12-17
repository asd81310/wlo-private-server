using System;
using Game;
using Network;
using Network.ActionCodes;

namespace Wonderland_Private_Server.ActionCodes
{
	/// <summary>
	/// AC 183 (0xB7) - Cross-server / PVP matchmaking safe solo guard.
	/// C-&gt;S 183, 7/8/9: Background query/refresh -> silently consumed.
	/// C-&gt;S 183, 1/2/11/12/17: Queue/cancel/match actions -> reply S-&gt;C 183, 29 (0x1d)
	///   so Client RE_00548048 clears matchmaking locks (0x00547794/774/784) without freezing UI.
	/// </summary>
	public class AC183 : AC
	{
		public override int ID
		{
			get { return 183; }
		}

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

		public override void ProcessPkt(Player r, RecievePacket p)
		{
			if (r == null || !HasRemaining(p, 1))
			{
				return;
			}
			try
			{
				byte sub = p.Unpack8();
				if (sub == 7 || sub == 8 || sub == 9)
				{
					// Silent consume for background polling/refresh.
					return;
				}
				if (sub == 1 || sub == 2 || sub == 11 || sub == 12 || sub == 17)
				{
					r.Send(Tools.FromFormat("bb", 183, 29));
					return;
				}
				PacketTrace.Unhandled(r, p, "AC183 unhandled sub=" + sub);
			}
			catch (Exception ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "ProcessPkt", "AC183.cs", 0));
			}
		}
	}
}
