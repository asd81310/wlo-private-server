using System;
using System.IO;
using Game;
using Network;
using Network.ActionCodes;

namespace Wonderland_Private_Server.ActionCodes
{
	public class AC34 : AC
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
				return 34;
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
				byte b = p.Unpack8();
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac75_debug.log"), string.Format("[{0}] AC34 sub={1}\r\n", DateTime.Now.ToString("HH:mm:ss"), b));
				}
				catch
				{
				}
				if (b != 1)
				{
					PacketTrace.Unhandled(r, p, "AC34 unhandled sub");
					r.Send(Tools.FromFormat("bb", 20, 8));
					return;
				}
				if (HasRemaining(p, 1))
				{
					p.Unpack8();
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
				int safePoints = Math.Max(0, num);
				sendPacket.Pack32((uint)safePoints);
				sendPacket.Pack32(0u);
				sendPacket.PackArray(new byte[8]);
				r.Send(sendPacket);
				r.Send(AC75.CatalogPacket());
				r.Send(AC75.BalancePacket(3, safePoints));
				r.Send(AC75.BalancePacket(9, safePoints));
			}
			catch (Exception ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "ProcessPkt", "AC34.cs", 0));
			}
		}
	}
}
