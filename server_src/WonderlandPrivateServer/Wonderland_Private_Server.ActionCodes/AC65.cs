using System;
using System.Text;
using Game;
using Game.Code;
using Network;
using Network.ActionCodes;
using Server;

namespace Wonderland_Private_Server.ActionCodes
{
	public class AC65 : AC
	{
		public override int ID
		{
			get { return 65; }
		}

		private static bool HasRemaining(RecievePacket r, int bytes)
		{
			if (r == null || r.Buffer == null || bytes < 0) return false;
			int ptr = r.GetPtr();
			return ptr >= 0 && ptr <= r.Buffer.Length && (r.Buffer.Length - ptr) >= bytes;
		}

		private static void SendUnlock(Player p)
		{
			if (p == null) return;
			try
			{
				p.Send(Tools.FromFormat("bb", 20, 8));
			}
			catch
			{
			}
		}

		private static void SendNotice(Player p, string msg)
		{
			if (p == null || string.IsNullOrEmpty(msg)) return;
			try
			{
				SendPacket pkt = new SendPacket(17652);
				pkt.Pack8(2);
				pkt.Pack8(2);
				pkt.Pack32(p.CharID);
				byte[] bytes = Encoding.GetEncoding(950).GetBytes(msg);
				if (bytes.Length > 0) pkt.PackArray(bytes);
				p.Send(pkt);
			}
			catch
			{
			}
		}

		public override void ProcessPkt(Player r, RecievePacket p)
		{
			if (r == null) return;
			if (r.IsInActiveBattle() || r.IsInActiveTrade() || (r.CharID > 0 && (BattleManager.IsInBattle(r.CharID) || TradeManager.IsInTrade(r.CharID))))
			{
				SendUnlock(r);
				return;
			}
			if (p == null || p.Buffer == null || !HasRemaining(p, 1))
			{
				SendUnlock(r);
				return;
			}
			try
			{
				byte sub = p.Unpack8();
				switch (sub)
				{
				case 1:
				{
					if (!HasRemaining(p, 4))
					{
						SendUnlock(r);
						return;
					}
					uint ownerId = p.Unpack32();
					if (ownerId == 0u)
					{
						SendUnlock(r);
						return;
					}
					GameMap gm = r.CurMap as GameMap;
					if (gm != null && !(gm is Tent))
					{
						gm.onEnterTent(ownerId, r);
					}
					else
					{
						SendUnlock(r);
					}
					break;
				}
				case 3:
				{
					if (r.Tent != null && r.Tent.IsClosed && r.CurMap is GameMap && !(r.CurMap is Tent))
					{
						r.Tent.Open();
					}
					else
					{
						SendUnlock(r);
					}
					break;
				}
				case 2:
				case 4:
				{
					if (r.CurMap is Tent)
					{
						Tent curTent = (Tent)r.CurMap;
						if (curTent.Owner == r)
						{
							curTent.Close();
						}
						else
						{
							curTent.Exit(r);
						}
					}
					else if (r.Tent != null && !r.Tent.IsClosed)
					{
						r.Tent.Close();
					}
					else
					{
						SendUnlock(r);
					}
					break;
				}
				case 5:
				{
					if (r.CurMap is Tent)
					{
						((Tent)r.CurMap).Exit(r);
					}
					else
					{
						SendUnlock(r);
					}
					break;
				}
				case 11:
				{
					// C->S 65, 11: Sync tent enlargement / lock status
					Tent targetTent = (r.CurMap as Tent) ?? r.Tent;
					if (targetTent != null)
					{
						r.Send(targetTent.BuildEnlargedPacket(targetTent.Enlarged));
						if (targetTent.Enlarged)
						{
							r.Send(targetTent.BuildFloor2ColorPacket(targetTent.Floor2Color));
							r.Send(targetTent.BuildWall2ColorPacket(targetTent.Wall2Color));
						}
					}
					SendUnlock(r);
					break;
				}
				case 12:
				{
					// C->S 65, 12: Enlarge tent (2F expansion) sync: [flag(1)] (default 1 = enlarge)
					Tent targetTent = (r.CurMap as Tent) ?? r.Tent;
					if (targetTent == null || targetTent.Owner != r)
					{
						SendUnlock(r);
						return;
					}
					bool enlarge = HasRemaining(p, 1) ? (p.Unpack8() != 0) : true;
					bool consumedContract = false;
					ushort consumedItemId = 0;
					if (enlarge && !targetTent.Enlarged)
					{
						if (r.Inv != null)
						{
							for (byte s = 1; s <= 50; s++)
							{
								InvItem inv = r.Inv[s];
								if (inv != null && (inv.ItemID == 34133 || inv.ItemID == 34148) && inv.Ammt > 0)
								{
									ushort candidateId = inv.ItemID;
									if (r.Inv.RemoveItem(s, 1, true) != null)
									{
										consumedContract = true;
										consumedItemId = candidateId;
									}
									break;
								}
							}
						}
						if (!consumedContract)
						{
							SendNotice(r, "[帳篷] 需要「空間契約」才能擴建二樓！");
							SendUnlock(r);
							return;
						}
					}
					if (!targetTent.SetEnlarged(enlarge))
					{
						if (consumedContract && consumedItemId > 0 && r.Inv != null)
						{
							r.Inv.AddItem(consumedItemId, 1);
						}
						SendNotice(r, "[小屋] 二樓仍有家具，無法取消二樓擴建");
						SendUnlock(r);
					}
					else if (consumedContract)
					{
						SendNotice(r, "[小屋] 消耗 空間契約，已開啟帳篷二樓擴建空間！");
						if (Player.OnPlayerDirty != null && r.CharID > 0)
						{
							Player.OnPlayerDirty(r.CharID, r);
						}
					}
					break;
				}
				case 14:
				{
					if (r.Tent != null)
					{
						bool locked = HasRemaining(p, 1) ? (p.Unpack8() != 0) : !r.Tent.Locked;
						r.Tent.SetLocked(locked);
					}
					else
					{
						SendUnlock(r);
					}
					break;
				}
				default:
					PacketTrace.Unhandled(r, p, "AC65 switch has no case for this sub");
					SendUnlock(r);
					break;
				}
			}
			catch
			{
				SendUnlock(r);
			}
		}
	}
}
