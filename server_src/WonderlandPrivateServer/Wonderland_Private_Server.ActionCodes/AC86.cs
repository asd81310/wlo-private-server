using System;
using System.IO;
using Game;
using Network;
using Network.ActionCodes;
using Server;

namespace Wonderland_Private_Server.ActionCodes
{
	/// <summary>
	/// AC 86 (0x56) - 失物招領員 (OpenShop d1=24, 12062 ev=7).
	/// 單機環境無失物可領取，安全回覆 S->C 86,3,2 (目前沒有失蹤物品可領取) + AC 20,8 解鎖。
	/// </summary>
	public class AC86 : AC
	{
		public override int ID
		{
			get
			{
				return 86;
			}
		}

		public static void SendLostItemEmpty(Player p)
		{
			if (p == null)
			{
				return;
			}
			p.Send(Tools.FromFormat("bbb", 86, 3, (byte)2));
			p.Send(Tools.FromFormat("bb", 20, 8));
			LogDebug(string.Format("S->C AC86,3,2 LostItemEmpty + 20,8 char={0}", p.CharID));
		}

		private static void LogDebug(string message)
		{
			try
			{
				File.AppendAllText(System.ServerLog.LogPath("_ac86_debug.log"),
					string.Format("[{0}] {1}\r\n", DateTime.Now.ToString("HH:mm:ss"), message));
			}
			catch
			{
			}
		}

		public override void ProcessPkt(Player r, RecievePacket p)
		{
			if (r == null)
			{
				return;
			}
			byte sub = 0;
			if (p != null && p.Buffer != null && p.GetPtr() < p.Count && p.GetPtr() < p.Buffer.Length)
			{
				sub = p.Unpack8();
			}
			if (sub == 1 || sub == 2)
			{
				LogDebug(string.Format("C->S AC86 sub={0} char={1} -> 86,3,2 + 20,8", sub, r.CharID));
				SendLostItemEmpty(r);
				return;
			}
			if (sub != 0)
			{
				PacketTrace.Unhandled(r, p, "AC86 unknown subcode=" + sub);
			}
			SendLostItemEmpty(r);
		}
	}
}
