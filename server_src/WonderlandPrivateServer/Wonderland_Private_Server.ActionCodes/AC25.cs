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
			if (r == null || p == null) return;
			try
			{
				byte sub = p.Unpack8();
				string msg;
				switch (sub)
				{
				case 1:
				{
					uint targetId = p.Unpack32();
					Player target = (cGlobal.gCharacterDataBase != null) ? cGlobal.gCharacterDataBase.GetOnlinePlayer(targetId) : null;
					TradeManager.RequestTrade(r, target, out msg);
					break;
				}
				case 2:
				{
					// Client SEND AC=25 sub=2 (0x006c3a9a): [4]=25, [5]=2, [6..9]=gold(4), [10..]=N*(invSlot(1), qty(1))
					uint gold = p.Unpack32();
					System.Collections.Generic.List<TradeOfferItem> items = new System.Collections.Generic.List<TradeOfferItem>();
					if (p.Buffer != null)
					{
						for (int off = 10; off + 1 < p.Buffer.Length; off += 2)
						{
							byte slot = p.Buffer[off];
							byte qty = p.Buffer[off + 1];
							if (slot >= 1 && slot <= 50 && qty > 0)
							{
								TradeOfferItem oi = new TradeOfferItem();
								oi.InvSlot = slot;
								oi.Qty = qty;
								items.Add(oi);
							}
						}
					}
					TradeManager.SubmitOffer(r, gold, items, out msg);
					break;
				}
				case 3:
				{
					// Client SEND AC=25 sub=3 (0x006c3b59): [6]=flag(1): 1=Confirm trade, 2=Cancel trade
					byte flag = (p.Buffer != null && p.Buffer.Length >= 7) ? p.Unpack8() : (byte)2;
					if (flag == 1)
					{
						TradeManager.ConfirmTrade(r, out msg);
					}
					else
					{
						TradeManager.CancelTrade(r);
					}
					break;
				}
				case 4:
				{
					TradeManager.ConfirmTrade(r, out msg);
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
					if (p.Count >= 4)
					{
						byte slot = p.Unpack8();
						byte qty = (p.Count >= 5) ? p.Unpack8() : (byte)1;
						TradeManager.SetOfferItem(r, slot, qty, out msg);
					}
					break;
				}
				}
			}
			catch
			{
			}
		}
	}
}
