using System;
using Game;
using Network;
using Network.ActionCodes;
using Server;

namespace Wonderland_Private_Server.ActionCodes
{
	public class AC25 : AC
	{
		public override int ID
		{
			get { return 25; }
		}

		public override void ProcessPkt(Player r, RecievePacket p)
		{
			if (r == null || r.CharID == 0 || p == null || p.Buffer == null) return;
			try
			{
				if (p.GetPtr() + 1 > p.Count) return;
				byte sub = p.Unpack8();
				string msg;
				switch (sub)
				{
				case 1:
				{
					if (p.GetPtr() + 4 > p.Count) return;
					uint targetId = p.Unpack32();
					if (targetId == 0) return;
					Player target = (cGlobal.gCharacterDataBase != null) ? cGlobal.gCharacterDataBase.GetOnlinePlayer(targetId) : null;
					TradeManager.RequestTrade(r, target, out msg);
					break;
				}
				case 2:
				{
					// Client SEND AC=25 sub=2 (0x006c3a9a / 0x00759189):
					// [4]=25, [5]=2, [6..9]=gold(4), [10..]=1 byte per offered invSlot (whole slot stack!)
					if (p.GetPtr() + 4 > p.Count) return;
					uint gold = p.Unpack32();
					System.Collections.Generic.List<TradeOfferItem> items = new System.Collections.Generic.List<TradeOfferItem>();
					if (r.Inv != null)
					{
						int startOff = p.GetPtr();
						int limit = Math.Min(p.Buffer.Length, p.Count);
						for (int off = startOff; off < limit; off++)
						{
							byte slot = p.Buffer[off];
							if (slot >= 1 && slot <= 50)
							{
								Game.Code.InvItem inv = r.Inv[slot];
								if (inv != null && inv.ItemID == 0 && inv.Parent > 0 && inv.Parent <= 50)
								{
									slot = inv.Parent;
									inv = r.Inv[slot];
								}
								if (inv != null && inv.ItemID > 0 && inv.Ammt > 0)
								{
									TradeOfferItem oi = new TradeOfferItem();
									oi.InvSlot = slot;
									oi.Qty = inv.Ammt;
									items.Add(oi);
								}
							}
						}
					}
					if (!TradeManager.SubmitOffer(r, gold, items, out msg) && !string.IsNullOrEmpty(msg) && TradeManager.IsInTrade(r.CharID))
					{
						TradeManager.SendNotice(r, "[交易] " + msg);
					}
					break;
				}
				case 3:
				{
					// Client SEND AC=25 sub=3 (0x006c3b59): [6]=flag(1): 1=Confirm trade, 2=Cancel trade
					byte flag = (p.GetPtr() + 1 <= p.Count) ? p.Unpack8() : (byte)2;
					if (flag == 1)
					{
						if (!TradeManager.ConfirmTrade(r, out msg) && !string.IsNullOrEmpty(msg) && TradeManager.IsInTrade(r.CharID))
						{
							TradeManager.SendNotice(r, "[交易] " + msg);
						}
					}
					else
					{
						TradeManager.CancelTrade(r);
					}
					break;
				}
				case 4:
				{
					if (!TradeManager.ConfirmTrade(r, out msg) && !string.IsNullOrEmpty(msg) && TradeManager.IsInTrade(r.CharID))
					{
						TradeManager.SendNotice(r, "[交易] " + msg);
					}
					break;
				}
				case 10:
				{
					TradeManager.LockOffer(r);
					break;
				}
				case 11:
				{
					TradeManager.CancelTrade(r);
					break;
				}
				case 23:
				{
					if (p.GetPtr() + 1 > p.Count) return;
					byte slot = p.Unpack8();
					byte qty = (p.GetPtr() + 1 <= p.Count) ? p.Unpack8() : (byte)1;
					TradeManager.SetOfferItem(r, slot, qty, out msg);
					break;
				}
					default:
						PacketTrace.Unhandled(r, p, "AC25 switch has no case for this sub");
						break;
				}
			}
			catch
			{
			}
		}
	}
}
