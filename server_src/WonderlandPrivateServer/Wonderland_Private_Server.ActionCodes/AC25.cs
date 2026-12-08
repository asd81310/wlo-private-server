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
					uint requesterId = p.Unpack32();
					TradeManager.AcceptTrade(r, requesterId, out msg);
					break;
				}
				case 3:
				{
					if (p.Count >= 6)
					{
						uint gold = p.Unpack32();
						TradeManager.SetOfferGold(r, gold, out msg);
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
