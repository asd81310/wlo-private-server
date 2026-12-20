using System;
using Game;
using Game.Code;
using Network;
using Network.ActionCodes;
using Server;

namespace Wonderland_Private_Server.ActionCodes
{
	/// <summary>
	/// AC 184 (0xB8) - Stat Boost Pills (34445..34450, aLogin.exe FUN_007e9d34 -> UI 0x00548a58).
	/// C-&gt;S 184, 1, bagSlot(1) [3 bytes, bagSlot 1..50]
	/// Delegates to MallBoxHelper.TryUseFunctionalItem so battle/trade guards,
	/// stat cap (200), AC 8,1 sync, persistence, and single AC 23,15 unlock stay unified.
	/// </summary>
	public class AC184 : AC
	{
		public override int ID
		{
			get { return 184; }
		}

		private static bool HasBytes(RecievePacket p, int needed)
		{
			return p != null && p.Buffer != null && needed >= 0 && (p.GetPtr() + needed) <= p.Count && (p.GetPtr() + needed) <= p.Buffer.Length;
		}

		private static byte ResolveAnchorSlot(Inventory inv, byte slot)
		{
			if (inv == null || slot < 1 || slot > 50)
			{
				return 0;
			}
			InvItem raw = inv[slot];
			if (raw == null)
			{
				return 0;
			}
			if (raw.ItemID == 0 && raw.Parent >= 1 && raw.Parent <= 50)
			{
				slot = raw.Parent;
			}
			return slot;
		}

		private static void SendUnlock15(Player r)
		{
			if (r != null)
			{
				r.Send(Tools.FromFormat("bb", 23, 15));
			}
		}

		public override void ProcessPkt(Player r, RecievePacket p)
		{
			if (r == null)
			{
				return;
			}
			if (!HasBytes(p, 1))
			{
				SendUnlock15(r);
				return;
			}
			try
			{
				byte sub = p.Unpack8();
				switch (sub)
				{
					case 1:
						RecvUseStatBoostPill(r, p);
						break;
					default:
						PacketTrace.Unhandled(r, p, "AC184 unhandled sub=" + sub);
						SendUnlock15(r);
						break;
				}
			}
			catch (Exception ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "ProcessPkt", "AC184.cs", 0));
				SendUnlock15(r);
			}
		}

		private static void RecvUseStatBoostPill(Player r, RecievePacket p)
		{
			if (r.Inv == null || !HasBytes(p, 1))
			{
				SendUnlock15(r);
				return;
			}
			byte rawSlot = p.Unpack8();
			byte slot = ResolveAnchorSlot(r.Inv, rawSlot);
			if (slot < 1 || slot > 50)
			{
				SendUnlock15(r);
				return;
			}
			InvItem item = r.Inv[slot];
			if (item == null || item.Ammt == 0 || item.ItemID < 34445 || item.ItemID > 34450)
			{
				SendUnlock15(r);
				return;
			}
			if (!MallBoxHelper.TryUseFunctionalItem(r, slot, item.ItemID))
			{
				SendUnlock15(r);
			}
		}
	}
}
