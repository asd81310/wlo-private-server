using System;
using System.IO;
using Game;
using Network;
using Network.ActionCodes;

namespace Wonderland_Private_Server.ActionCodes
{
	public class AC34 : AC
	{
		public override int ID
		{
			get
			{
				return 34;
			}
		}

		public override void ProcessPkt(Player r, RecievePacket p)
		{
			byte b = 0;
			try
			{
				b = p.Unpack8();
			}
			catch
			{
			}
			try
			{
				File.AppendAllText(System.ServerLog.LogPath("_ac75_debug.log"), string.Format("[{0}] AC34 sub={1}\r\n", DateTime.Now.ToString("HH:mm:ss"), b));
			}
			catch
			{
			}
			if (b != 1)
			{
				r.Send(Tools.FromFormat("bb", 20, 8));
				return;
			}
			try
			{
				p.Unpack8();
			}
			catch
			{
			}
			SendPacket sendPacket = new SendPacket(17652);
			sendPacket.Pack8(35);
			sendPacket.Pack8(4);
			int num = 0;
			try
			{
				num = ((r.UserAcc != null) ? r.UserAcc.IM : 0);
			}
			catch
			{
				num = 0;
			}
			sendPacket.Pack32((uint)Math.Max(0, num));
			sendPacket.Pack32(0u);
			sendPacket.PackArray(new byte[8]);
			r.Send(sendPacket);
			r.Send(AC75.CatalogPacket());
			r.Send(AC75.BalancePacket(3, num));
			r.Send(AC75.BalancePacket(9, num));
		}
	}
}
