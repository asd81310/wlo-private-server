using System;
using System.IO;
using System.Linq;
using Game;
using Network;
using Network.ActionCodes;

namespace Wonderland_Private_Server.ActionCodes
{
	/// <summary>
	/// AC 31 (0x1f) - Pet Storage (寵物倉庫 / 寵物寄放, 10 slots 1..10, stride 0x4f at Player+0x2a28).
	/// Verified from client_re/ac_handlers/AC31.txt (RECV @ 0x006ddd11, SEND @ 0x006c4ba1):
	/// - S-&gt;C sub=3  (0x006ddf7e -&gt; FUN_007a75c8): "bbbb", 31, 3, storageSlot, petSlot (copy party pet to storage slot)
	/// - S-&gt;C sub=4  (0x006ddf9b -&gt; FUN_007a7c54): "bbb",  31, 4, storageSlot (clear storage slot)
	/// - S-&gt;C sub=5  (0x006ddfb2 -&gt; FUN_007a78dc): "bbbb", 31, 5, storageSlot, petSlot (copy storage pet to party slot)
	/// - S-&gt;C sub=6  (0x006ddfcf -&gt; FUN_007a7cbc): batch load pet storage entries
	/// - S-&gt;C sub=7  (0x006ddfe3): "bb", 31, 7 -&gt; [0x008b4584]-&gt;vtable+0x20 (Open Pet Storage UI)
	/// - S-&gt;C sub=8  (0x006ddff4): "bb", 31, 8 -&gt; [0x008b5220]+0x129 = 0, [0x008b54a8]+0x4 = 0 (Unlock flag 1)
	/// - S-&gt;C sub=9  (0x006de012): "bb", 31, 9 -&gt; [0x008b5220]+0x12a = 0 (Unlock flag 2)
	/// - S-&gt;C sub=11 (0x006de05c -&gt; FUN_007a81f4): "bbbb", 31, 11, storageSlot, petSlot (copy from [0x008b54a8] to party slot)
	/// - S-&gt;C sub=12 (0x006de08c): "bb", 31, 12 -&gt; [0x008b54a8]+0x4 = 0, [0x008b4584]+0x174 = 0, FUN_00614204 refresh
	/// - S-&gt;C sub=15 (0x006de0fa -&gt; FUN_007a83ac): "bbbb", 31, 15, petSlot, storageSlot (swap party pet and storage slot)
	/// C-&gt;S SEND dispatch @ 0x006c4ba1 has sub=1..4 (0x006c4bc1/0x006c4c2b/0x006c4cd3/0x006c4d7b),
	/// whose bodies are not yet dumped; ProcessPkt logs incoming frames and safely unlocks with 31,8 + 31,9 + 31,12.
	/// </summary>
	public class AC31 : AC
	{
		public override int ID
		{
			get
			{
				return 31;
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
				File.AppendAllText(System.ServerLog.LogPath("_ac31_debug.log"),
					string.Format("[{0}] C->S AC31 sub={1} raw={2} (pending SEND body RE -> unlock 31,8/9/12)\r\n",
						DateTime.Now.ToString("HH:mm:ss"), sub, BitConverter.ToString(raw)));
			}
			catch
			{
			}
			PacketTrace.Unhandled(r, p, "AC31 C->S sub body pending local RE (0x006c4bc1/0x006c4c2b/0x006c4cd3/0x006c4d7b)");
			SendPetStorageUnlock(r);
		}

		/// <summary>
		/// Opens the Pet Storage UI ([0x008b4584]-&gt;vtable+0x20) via verified S-&gt;C 31,7, refreshes/unlocks via 31,12,
		/// and unlocks NPC interaction via 20,8.
		/// </summary>
		public static void SendPetStorageOpen(Player p)
		{
			if (p == null)
			{
				return;
			}
			p.Send(Tools.FromFormat("bb", 31, 7));
			p.Send(Tools.FromFormat("bb", 31, 12));
			p.Send(Tools.FromFormat("bb", 20, 8));
		}

		/// <summary>
		/// Clears Pet Storage UI wait flags and refreshes the UI via verified S-&gt;C 31,8 + 31,9 + 31,12.
		/// </summary>
		public static void SendPetStorageUnlock(Player p)
		{
			if (p == null)
			{
				return;
			}
			p.Send(Tools.FromFormat("bb", 31, 8));
			p.Send(Tools.FromFormat("bb", 31, 9));
			p.Send(Tools.FromFormat("bb", 31, 12));
		}

		/// <summary>
		/// Verified S-&gt;C 31,3 (FUN_007a75c8): copy party petSlot (1..4) into pet storageSlot (1..10).
		/// </summary>
		public static void SendPetDepositAck(Player p, byte storageSlot, byte petSlot)
		{
			if (p == null)
			{
				return;
			}
			p.Send(Tools.FromFormat("bbbb", 31, 3, storageSlot, petSlot));
		}

		/// <summary>
		/// Verified S-&gt;C 31,4 (FUN_007a7c54): clear pet storageSlot (1..10).
		/// </summary>
		public static void SendPetClearSlot(Player p, byte storageSlot)
		{
			if (p == null)
			{
				return;
			}
			p.Send(Tools.FromFormat("bbb", 31, 4, storageSlot));
		}

		/// <summary>
		/// Verified S-&gt;C 31,5 (FUN_007a78dc): copy pet from storageSlot (1..10) into party petSlot (1..4).
		/// </summary>
		public static void SendPetWithdrawAck(Player p, byte storageSlot, byte petSlot)
		{
			if (p == null)
			{
				return;
			}
			p.Send(Tools.FromFormat("bbbb", 31, 5, storageSlot, petSlot));
		}

		/// <summary>
		/// Verified S-&gt;C 31,15 (FUN_007a83ac): swap party petSlot (1..4) with pet storageSlot (1..10).
		/// Note parameter order: (petSlot, storageSlot), opposite of sub 3 and sub 5.
		/// </summary>
		public static void SendPetSwapAck(Player p, byte petSlot, byte storageSlot)
		{
			if (p == null)
			{
				return;
			}
			p.Send(Tools.FromFormat("bbbb", 31, 15, petSlot, storageSlot));
		}
	}
}
