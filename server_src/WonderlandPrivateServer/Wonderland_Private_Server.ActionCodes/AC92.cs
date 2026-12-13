using System;
using Game;
using Network;
using Network.ActionCodes;

namespace Wonderland_Private_Server.ActionCodes
{
	/// <summary>
	/// AC 92 (0x5c) - Client boolean state flag sync (Player+0x2164).
	/// Client SEND @ 0x006d095e always emits 2 bytes: [0x5c, flag(0|1)] via FUN_00504934(Player+0x2164 != 0),
	/// observed at login as 5c 01 without setting any client wait lock.
	/// Client RECV @ 0x006e3167 delegates to [0x008b45bc]-&gt;FUN_008406e4(payload) (undumped),
	/// so no unverified S-&gt;C response is emitted.
	/// </summary>
	public class AC92 : AC
	{
		public override int ID
		{
			get { return 92; }
		}

		public override void ProcessPkt(Player r, RecievePacket p)
		{
			if (r == null || p == null) return;
			if (p.GetPtr() >= p.Count) return;

			byte flag = p.Unpack8();
			if (flag == 0 || flag == 1)
			{
				return;
			}
			PacketTrace.Unhandled(r, p, "AC92 unhandled flag");
		}
	}
}
