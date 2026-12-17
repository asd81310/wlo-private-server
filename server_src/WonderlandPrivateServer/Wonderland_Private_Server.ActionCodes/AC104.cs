using System;
using System.Text;
using Game;
using Network;
using Network.ActionCodes;

namespace Wonderland_Private_Server.ActionCodes
{
	/// <summary>
	/// AC 104 (0x68) - Activity reward list query &amp; external web top-up redirect.
	/// C-&gt;S 104, 1: Query online activity reward list -> S-&gt;C 104, 1, 1, 0, 0 (empty list per RE_0054a3c8).
	/// C-&gt;S 104, 2: Open external payment webpage -> NEVER send S-&gt;C 104, 2 (triggers ShellExecuteA).
	/// </summary>
	public class AC104 : AC
	{
		public override int ID
		{
			get { return 104; }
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

		private static void SendChatNotice(Player p, string msg)
		{
			if (p == null || string.IsNullOrEmpty(msg))
			{
				return;
			}
			try
			{
				SendPacket sp = new SendPacket(17652);
				sp.Pack8(2);
				sp.Pack8(2);
				sp.Pack32(0);
				byte[] bytes;
				try
				{
					bytes = Encoding.GetEncoding(950).GetBytes(msg);
				}
				catch
				{
					bytes = Encoding.UTF8.GetBytes(msg);
				}
				if (bytes != null && bytes.Length > 0)
				{
					sp.PackArray(bytes);
				}
				p.Send(sp);
			}
			catch
			{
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
				if (sub == 1)
				{
					r.Send(Tools.FromFormat("bbbbb", 104, 1, 1, 0, 0));
					SendChatNotice(r, "[系統] 目前沒有可領取的線上活動獎勵。");
					return;
				}
				if (sub == 2)
				{
					// Do not send S->C 104,2 (would trigger ShellExecuteA external browser).
					SendChatNotice(r, "[系統] 單機版請直接透過 GM 工具調整點數。");
					return;
				}
				PacketTrace.Unhandled(r, p, "AC104 unhandled sub=" + sub);
			}
			catch (Exception ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "ProcessPkt", "AC104.cs", 0));
			}
		}
	}
}
