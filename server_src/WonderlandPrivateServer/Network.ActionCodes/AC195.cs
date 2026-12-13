using System;
using System.Text;
using Game;

namespace Network.ActionCodes
{
	public class AC195 : AC
	{
		private static bool IsValidPacket(RecievePacket p)
		{
			if (p == null || p.Buffer == null)
			{
				return false;
			}
			int len = p.Buffer.Length;
			int ptr = p.GetPtr();
			return len >= 5 && p.Count >= 5 && ptr >= 0 && ptr <= len && ptr <= p.Count;
		}

		private static byte[] EncodeServerName(string name)
		{
			if (string.IsNullOrEmpty(name))
			{
				return new byte[0];
			}
			try
			{
				return Encoding.GetEncoding(936).GetBytes(name);
			}
			catch
			{
				return Encoding.UTF8.GetBytes(name);
			}
		}

		public override int ID
		{
			get
			{
				return 195;
			}
		}

		public override void ProcessPkt(Player c, RecievePacket p)
		{
			if (c == null || !IsValidPacket(p))
			{
				return;
			}
			try
			{
				SendPacket sendPacket = new SendPacket(17652);
				sendPacket.Pack8(186);
				sendPacket.Pack8(16);
				sendPacket.Pack8(0);
				c.Send(sendPacket);
				sendPacket = new SendPacket(17652);
				sendPacket.Pack8(1);
				sendPacket.Pack8(12);
				sendPacket.PackArray(new byte[11]
				{
					1, 76, 68, 1, 0, 0, 0, 127, 150, 152,
					0
				});
				c.Send(sendPacket);
				sendPacket = new SendPacket(17652);
				sendPacket.Pack8(1);
				sendPacket.Pack8(9);
				sendPacket.PackArray(new byte[3] { 245, 1, 1 });
				sendPacket.PackArray(EncodeServerName("月影仙林"));
				sendPacket.PackArray(Encoding.ASCII.GetBytes("01"));
				c.Send(sendPacket);
				sendPacket = new SendPacket(17652);
				sendPacket.Pack8(54);
				sendPacket.Pack8(246);
				sendPacket.PackArray(new byte[41]
				{
					1, 2, 245, 1, 3, 33, 3, 3, 35, 3,
					2, 36, 3, 2, 34, 3, 2, 247, 1, 3,
					37, 3, 2, 94, 2, 2, 91, 2, 2, 92,
					2, 2, 89, 2, 3, 93, 2, 2, 90, 2,
					2
				});
				c.Send(sendPacket);
			}
			catch (Exception ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "ProcessPkt", "AC195.cs", 0));
			}
		}
	}
}
