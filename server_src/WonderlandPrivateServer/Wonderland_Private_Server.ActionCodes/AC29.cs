using System;
using System.IO;
using System.Linq;
using Game;
using Network;
using Network.ActionCodes;
using Server;

namespace Wonderland_Private_Server.ActionCodes
{
	/// <summary>
	/// AC 29 (0x1d) - Gold Bank (錢莊) &amp; Storage UI open trigger.
	/// Verified from client_re/ac_handlers/AC29.txt, AC29_send_006c4601.txt,
	/// AC29_recv_00822e9c.txt, AC29_recv_00822ec8.txt, AC29_recv_00823100.txt:
	/// - C-&gt;S sub=1 (0x006c4601): [29, 1, amount(4)] from [0x008b5104]+0x110 -&gt; Deposit gold into bank
	/// - C-&gt;S sub=2 (0x006c4601): [29, 2, amount(4)] from [0x008b5104]+0x110 -&gt; Withdraw gold from bank
	/// - C-&gt;S sub=3/4 (0x006c469d): [29, 3|4, val(4)] from [0x008b4ba8]+0x100 -&gt; secondary UI / balance sync &amp; unlock
	/// - C-&gt;S sub=5 (0x006c4739): [29, 5, str...] from [0x008b471c]+0xfc -&gt; string payload / balance sync &amp; unlock
	/// - S-&gt;C sub=1 (0x006dd9d6): "bbD", 29, 1, amount -&gt; RE_00822e9c adds amount to Player+0x3aa4 (cap 9,999,999) &amp; refreshes [0x008b5104]
	/// - S-&gt;C sub=2 (0x006dda6f): "bbD", 29, 2, amount -&gt; RE_00822ec8 subtracts amount from Player+0x3aa4 &amp; refreshes [0x008b5104]
	/// - S-&gt;C sub=3 (0x006ddb08): "bb", 29, 3 -&gt; toast message @ 0x6e5ad0
	/// - S-&gt;C sub=4 (0x006ddb37): "bbD", 29, 4, bankGold -&gt; RE_00823100 sets Player+0x3aa4 = bankGold &amp; refreshes [0x008b5104]
	/// - S-&gt;C sub=5 (0x006ddb4b): "bb", 29, 5 -&gt; [0x008b5104]-&gt;vtable+0x20 (Open Gold Bank UI)
	/// - S-&gt;C sub=6 (0x006ddb5c): "bb", 29, 6 -&gt; [0x008b4e98]-&gt;vtable+0x20 (Open Item Storage UI, used by AC30.SendStorageOpen)
	/// - S-&gt;C sub=7 (0x006ddb6d): "bb", 29, 7 -&gt; [0x008b5104]+0x11c = 0 (Unlock Bank UI flag 1)
	/// - S-&gt;C sub=8 (0x006ddb80): "bb", 29, 8 -&gt; [0x008b5104]+0x11d = 0 (Unlock Bank UI flag 2)
	/// </summary>
	public class AC29 : AC
	{
		public const uint MaxBankGold = 9999999u;
		public const uint MaxPocketGold = 999999u;

		public override int ID
		{
			get
			{
				return 29;
			}
		}

		private static bool IsPlayerBusy(Player r)
		{
			if (r == null) return true;
			if (r.IsInActiveBattle() || r.IsInActiveTrade()) return true;
			if (r.CharID > 0 && (BattleManager.IsInBattle(r.CharID) || TradeManager.IsInTrade(r.CharID))) return true;
			return false;
		}

		public override void ProcessPkt(Player r, RecievePacket p)
		{
			if (r == null || p == null)
			{
				return;
			}
			if (IsPlayerBusy(r))
			{
				SendBankUnlock(r);
				return;
			}
			if (p.GetPtr() >= p.Count)
			{
				SendBankUnlock(r);
				return;
			}
			byte sub = p.Unpack8();
			switch (sub)
			{
				case 1:
				{
					if (p.GetPtr() + 4 > p.Count)
					{
						LogDebug(string.Format("C->S AC29 sub=1 truncated CharID={0} len={1}", r.CharID, p.Count));
						SendBankUnlock(r);
						return;
					}
					uint amount = p.Unpack32();
					HandleDeposit(r, amount);
					return;
				}
				case 2:
				{
					if (p.GetPtr() + 4 > p.Count)
					{
						LogDebug(string.Format("C->S AC29 sub=2 truncated CharID={0} len={1}", r.CharID, p.Count));
						SendBankUnlock(r);
						return;
					}
					uint amount = p.Unpack32();
					HandleWithdraw(r, amount);
					return;
				}
				case 3:
				case 4:
				{
					uint param = (p.GetPtr() + 4 <= p.Count) ? p.Unpack32() : 0u;
					LogDebug(string.Format("C->S AC29 sub={0} param={1} CharID={2} -> sync 29,4 + unlock 29,7/8", sub, param, r.CharID));
					SendBankBalance(r);
					SendBankUnlock(r);
					return;
				}
				case 5:
				{
					LogDebug(string.Format("C->S AC29 sub=5 CharID={0} len={1} -> sync 29,4 + unlock 29,7/8", r.CharID, p.Count));
					SendBankBalance(r);
					SendBankUnlock(r);
					return;
				}
				default:
				{
					byte[] raw = (p.Buffer != null) ? p.Buffer.ToArray() : new byte[0];
					LogDebug(string.Format("C->S AC29 unknown sub={0} CharID={1} raw={2} -> unlock 29,7/8", sub, r.CharID, BitConverter.ToString(raw)));
					PacketTrace.Unhandled(r, p, "AC29 unknown subcode");
					SendBankUnlock(r);
					return;
				}
			}
		}

		private static void HandleDeposit(Player r, uint amount)
		{
			uint curGold = r.Gold;
			uint curBank = r.BankGold;
			if (amount == 0u || curGold < amount || amount > (uint)int.MaxValue
				|| curBank > MaxBankGold || amount > uint.MaxValue - curBank || amount > MaxBankGold - curBank)
			{
				LogDebug(string.Format("Deposit REJECTED CharID={0} amount={1} gold={2} bankGold={3}",
					r.CharID, amount, curGold, curBank));
				SendBankUnlock(r);
				return;
			}
			if (!r.TakeGold((int)amount))
			{
				LogDebug(string.Format("Deposit TakeGold FAILED CharID={0} amount={1} gold={2}",
					r.CharID, amount, r.Gold));
				SendBankUnlock(r);
				return;
			}
			if (!r.AddBankGold((int)amount))
			{
				r.AddGold((int)amount);
				LogDebug(string.Format("Deposit AddBankGold FAILED (rolled back) CharID={0} amount={1} bankGold={2}",
					r.CharID, amount, r.BankGold));
				SendBankUnlock(r);
				return;
			}
			r.SendGold();
			SendBankDepositAck(r, amount);
			SendBankUnlock(r);
			NotifyDirty(r);
			LogDebug(string.Format("Deposit OK CharID={0} amount={1} gold={2} bankGold={3}",
				r.CharID, amount, r.Gold, r.BankGold));
		}

		private static void HandleWithdraw(Player r, uint amount)
		{
			uint curGold = r.Gold;
			uint curBank = r.BankGold;
			if (amount == 0u || curBank < amount || amount > (uint)int.MaxValue
				|| curGold > MaxPocketGold || amount > uint.MaxValue - curGold || amount > MaxPocketGold - curGold)
			{
				LogDebug(string.Format("Withdraw REJECTED CharID={0} amount={1} gold={2} bankGold={3}",
					r.CharID, amount, curGold, curBank));
				SendBankUnlock(r);
				return;
			}
			if (!r.TakeBankGold((int)amount))
			{
				LogDebug(string.Format("Withdraw TakeBankGold FAILED CharID={0} amount={1} bankGold={2}",
					r.CharID, amount, r.BankGold));
				SendBankUnlock(r);
				return;
			}
			if (!r.AddGold((int)amount))
			{
				r.AddBankGold((int)amount);
				LogDebug(string.Format("Withdraw AddGold FAILED (rolled back) CharID={0} amount={1} gold={2}",
					r.CharID, amount, r.Gold));
				SendBankUnlock(r);
				return;
			}
			r.SendGold();
			SendBankWithdrawAck(r, amount);
			SendBankUnlock(r);
			NotifyDirty(r);
			LogDebug(string.Format("Withdraw OK CharID={0} amount={1} gold={2} bankGold={3}",
				r.CharID, amount, r.Gold, r.BankGold));
		}

		private static void NotifyDirty(Player r)
		{
			if (r != null && Player.OnPlayerDirty != null && r.CharID > 0)
			{
				try
				{
					Player.OnPlayerDirty(r.CharID, r);
				}
				catch
				{
				}
			}
		}

		private static void LogDebug(string msg)
		{
			try
			{
				File.AppendAllText(System.ServerLog.LogPath("_ac29_debug.log"),
					string.Format("[{0}] {1}\r\n", DateTime.Now.ToString("HH:mm:ss"), msg));
			}
			catch
			{
			}
		}

		/// <summary>
		/// Acknowledges gold deposit (RE_00822e9c: Player+0x3aa4 += amount and refreshes [0x008b5104]).
		/// </summary>
		public static void SendBankDepositAck(Player p, uint amount)
		{
			if (p == null)
			{
				return;
			}
			p.Send(Tools.FromFormat("bbD", 29, 1, amount));
		}

		/// <summary>
		/// Acknowledges gold withdrawal (RE_00822ec8: Player+0x3aa4 -= amount and refreshes [0x008b5104]).
		/// </summary>
		public static void SendBankWithdrawAck(Player p, uint amount)
		{
			if (p == null)
			{
				return;
			}
			p.Send(Tools.FromFormat("bbD", 29, 2, amount));
		}

		/// <summary>
		/// Syncs the player's current BankGold balance (RE_00823100: Player+0x3aa4 = bankGold and refreshes [0x008b5104]).
		/// </summary>
		public static void SendBankBalance(Player p)
		{
			if (p == null)
			{
				return;
			}
			SendBankBalance(p, p.BankGold);
		}

		/// <summary>
		/// Syncs an explicit BankGold balance via verified S-&gt;C 29,4.
		/// </summary>
		public static void SendBankBalance(Player p, uint bankGold)
		{
			if (p == null)
			{
				return;
			}
			p.Send(Tools.FromFormat("bbD", 29, 4, bankGold));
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
			SendBankBalance(p);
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
