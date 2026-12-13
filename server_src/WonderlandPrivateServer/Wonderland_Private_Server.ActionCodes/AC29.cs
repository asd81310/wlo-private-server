using System;
using System.IO;
using System.Linq;
using Game;
using Network;
using Network.ActionCodes;

namespace Wonderland_Private_Server.ActionCodes
{
	/// <summary>
	/// AC 29 (0x1d) - Gold Bank (錢莊) &amp; Storage UI open trigger.
	/// Verified from client_re/ac_handlers/AC29.txt (RECV @ 0x006dd99b, SEND @ 0x006c45e6):
	/// - S-&gt;C sub=1 (0x006dd9d6): "bbD", 29, 1, amount -&gt; Player-&gt;FUN_00822e9c(amount) (deposit/withdraw direction pending RE)
	/// - S-&gt;C sub=2 (0x006dda6f): "bbD", 29, 2, amount -&gt; Player-&gt;FUN_00822ec8(amount) (opposite direction pending RE)
	/// - S-&gt;C sub=3 (0x006ddb08): "bb", 29, 3 -&gt; toast message @ 0x6e5ad0
	/// - S-&gt;C sub=4 (0x006ddb37): 29, 4, ... -&gt; Player-&gt;FUN_00823100(payload) (balance sync format pending RE)
	/// - S-&gt;C sub=5 (0x006ddb4b): "bb", 29, 5 -&gt; [0x008b5104]-&gt;vtable+0x20 (Open Gold Bank UI)
	/// - S-&gt;C sub=6 (0x006ddb5c): "bb", 29, 6 -&gt; [0x008b4e98]-&gt;vtable+0x20 (Open Item Storage UI, used by AC30.SendStorageOpen)
	/// - S-&gt;C sub=7 (0x006ddb6d): "bb", 29, 7 -&gt; [0x008b5104]+0x11c = 0 (Unlock Bank UI flag 1)
	/// - S-&gt;C sub=8 (0x006ddb80): "bb", 29, 8 -&gt; [0x008b5104]+0x11d = 0 (Unlock Bank UI flag 2)
	/// C-&gt;S SEND dispatch @ 0x006c45e6 has sub=1,2 (0x006c4601), sub=3,4 (0x006c469d), sub=5 (0x006c4739),
	/// whose bodies are not yet dumped; ProcessPkt logs incoming frames and safely unlocks with 29,7 + 29,8.
	/// </summary>
	public class AC29 : AC
	{
		public override int ID
		{
			get
			{
				return 29;
			}
		}

		public override void ProcessPkt(Player r, RecievePacket p)
		{
			if (r == null || p == null)
			{
				return;
			}
			byte sub = 0;
			if (p.GetPtr() < p.Count)
			{
				sub = p.Unpack8();
			}
			try
			{
				byte[] raw = (p.Buffer != null) ? p.Buffer.ToArray() : new byte[0];
				File.AppendAllText(System.ServerLog.LogPath("_ac29_debug.log"),
					string.Format("[{0}] C->S AC29 sub={1} raw={2} (pending SEND body RE -> unlock 29,7/8)\r\n",
						DateTime.Now.ToString("HH:mm:ss"), sub, BitConverter.ToString(raw)));
			}
			catch
			{
			}
			PacketTrace.Unhandled(r, p, "AC29 C->S sub body pending local RE (0x006c4601/0x006c469d/0x006c4739)");
			SendBankUnlock(r);
		}

		/// <summary>
		/// Opens the Gold Bank UI ([0x008b5104]-&gt;vtable+0x20) via verified S-&gt;C 29,5 and unlocks NPC interaction via 20,8.
		/// </summary>
		public static void SendBankOpen(Player p)
		{
			if (p == null)
			{
				return;
			}
			p.Send(Tools.FromFormat("bb", 29, 5));
			p.Send(Tools.FromFormat("bb", 20, 8));
		}

		/// <summary>
		/// Clears Gold Bank UI wait flags ([0x008b5104]+0x11c = 0, +0x11d = 0) via verified S-&gt;C 29,7 and 29,8.
		/// </summary>
		public static void SendBankUnlock(Player p)
		{
			if (p == null)
			{
				return;
			}
			p.Send(Tools.FromFormat("bb", 29, 7));
			p.Send(Tools.FromFormat("bb", 29, 8));
		}
	}
}
