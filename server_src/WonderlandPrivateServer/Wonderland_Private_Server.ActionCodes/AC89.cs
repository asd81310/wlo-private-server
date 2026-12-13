using System;
using Game;
using Network;
using Network.ActionCodes;

namespace Wonderland_Private_Server.ActionCodes
{
	/// <summary>
	/// AC 89 (0x59) - Login/event notification packet.
	/// Client SEND @ 0x006d069c dispatches sub=0 (0x006d06ae, observed at login as 59 00 5f 00 00 00)
	/// and sub=1 (0x006d074a).
	/// Client RECV @ 0x006e305b only handles S-&gt;C sub=1, status=1, value(4) ("bbbD", 89, 1, 1, value),
	/// which posts a chat message (FUN_00876fc0) and overhead bubble (FUN_00816364) with no UI/input lock.
	/// </summary>
	public class AC89 : AC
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
			get { return 89; }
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
				if (sub == 0)
				{
					// C->S 89, 0, param(4) (e.g. 59 00 5f 00 00 00 at login).
					if (HasRemaining(p, 4))
					{
						p.Unpack32();
					}
					return;
				}
				if (sub == 1)
				{
					return;
				}
				PacketTrace.Unhandled(r, p, "AC89 unhandled sub");
			}
			catch (Exception ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "ProcessPkt", "AC89.cs", 0));
			}
		}
	}
}
