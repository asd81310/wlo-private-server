using System;
using Game;

namespace Network.ActionCodes
{
	public class AC0 : AC
	{
		public override int ID
		{
			get
			{
				return 0;
			}
		}

		public override void ProcessPkt(Player c, RecievePacket p)
		{
			SendPacket sendPacket = new SendPacket(17652);
			sendPacket.Pack8(1);
			sendPacket.Pack8(9);
			sendPacket.PackArray(new byte[3] { 107, 0, 1 });
			sendPacket.PackStringN(cGlobal.SrvVersion);
			c.Send(sendPacket);
			sendPacket = new SendPacket(17652);
			sendPacket.Pack8(54);
			sendPacket.Pack8(29);
			sendPacket.PackArray(new byte[101]
			{
				37, 1, 145, 1, 2, 101, 0, 2, 102, 0,
				2, 103, 0, 2, 106, 0, 2, 202, 0, 2,
				201, 0, 2, 204, 0, 2, 203, 0, 2, 45,
				1, 2, 47, 1, 1, 105, 0, 2, 46, 1,
				1, 146, 1, 1, 104, 0, 2, 107, 0, 2,
				148, 1, 1, 147, 1, 1, 245, 1, 2, 246,
				1, 1, 247, 1, 1, 234, 3, 1, 235, 3,
				1, 78, 4, 1, 79, 4, 1, 35, 3, 1,
				33, 3, 2, 34, 3, 1, 233, 3, 2, 133,
				3, 1, 135, 3, 1, 134, 3, 1, 77, 4,
				2
			});
			c.Send(sendPacket);
		}
	}
}
