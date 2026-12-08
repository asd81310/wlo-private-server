using System;
using System.Collections.Generic;
using System.Text;
using Game;
using Game.Code;
using Network;

namespace Server
{
	public sealed class TradeOfferItem
	{
		public byte InvSlot;
		public ushort ItemID;
		public byte Qty;
	}

	public sealed class TradeSide
	{
		public Player Player;
		public uint Gold;
		public readonly List<TradeOfferItem> Items = new List<TradeOfferItem>();
		public bool Locked;
		public bool Confirmed;
	}

	public sealed class TradeSession
	{
		public TradeSide SideA = new TradeSide();
		public TradeSide SideB = new TradeSide();
	}

	public static class TradeManager
	{
		private static readonly object _sync = new object();
		private static readonly Dictionary<uint, TradeSession> _active = new Dictionary<uint, TradeSession>();
		private static readonly Dictionary<uint, uint> _pendingRequests = new Dictionary<uint, uint>(); // targetId -> requesterId

		private static Player GetOnline(uint charId)
		{
			if (charId == 0 || cGlobal.gCharacterDataBase == null) return null;
			return cGlobal.gCharacterDataBase.GetOnlinePlayer(charId);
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

		public static bool IsInTrade(uint charId)
		{
			lock (_sync)
			{
				return _active.ContainsKey(charId);
			}
		}

		public static bool RequestTrade(Player a, Player b, out string msg)
		{
			msg = "";
			if (a == null || b == null || a.CharID == 0 || b.CharID == 0)
			{
				msg = "找不到交易對象";
				return false;
			}
			if (a.CharID == b.CharID)
			{
				msg = "無法與自己交易";
				return false;
			}
			if (BattleManager.IsInBattle(a.CharID) || BattleManager.IsInBattle(b.CharID))
			{
				msg = "戰鬥中無法交易";
				return false;
			}
			lock (_sync)
			{
				if (_active.ContainsKey(a.CharID) || _active.ContainsKey(b.CharID))
				{
					msg = "雙方其中一人正在交易中";
					return false;
				}
				_pendingRequests[b.CharID] = a.CharID;
			}

			SendPacket req = new SendPacket(17652);
			req.Pack8(25);
			req.Pack8(1);
			req.Pack32(a.CharID);
			b.Send(req);
			SendNotice(b, string.Format("[交易] {0} 請求與你交易（輸入 :trade accept 接受）", a.CharName));
			msg = "已向 " + b.CharName + " 發送交易請求";
			return true;
		}

		public static bool AcceptTrade(Player b, uint aId, out string msg)
		{
			msg = "";
			if (b == null || b.CharID == 0)
			{
				msg = "玩家無效";
				return false;
			}
			Player a = null;
			lock (_sync)
			{
				uint reqId = 0;
				if (!_pendingRequests.TryGetValue(b.CharID, out reqId))
				{
					msg = "目前沒有待處理的交易請求";
					return false;
				}
				if (aId == 0) aId = reqId;
				if (aId != reqId)
				{
					msg = "交易請求已過期";
					return false;
				}
				_pendingRequests.Remove(b.CharID);
				if (_active.ContainsKey(b.CharID) || _active.ContainsKey(aId))
				{
					msg = "交易狀態衝突";
					return false;
				}
				a = GetOnline(aId);
				if (a == null || a.isDisconnected())
				{
					msg = "對方已離線";
					return false;
				}
				TradeSession sess = new TradeSession();
				sess.SideA.Player = a;
				sess.SideB.Player = b;
				_active[a.CharID] = sess;
				_active[b.CharID] = sess;
			}

			SendPacket open = new SendPacket(17652);
			open.Pack8(25);
			open.Pack8(2);
			a.Send(open);
			b.Send(open);
			msg = "已開啟與 " + a.CharName + " 的交易";
			return true;
		}

		public static bool CancelTrade(Player p)
		{
			if (p == null || p.CharID == 0) return false;
			TradeSession sess = null;
			lock (_sync)
			{
				_pendingRequests.Remove(p.CharID);
				if (!_active.TryGetValue(p.CharID, out sess) || sess == null)
				{
					return false;
				}
				if (sess.SideA.Player != null) _active.Remove(sess.SideA.Player.CharID);
				if (sess.SideB.Player != null) _active.Remove(sess.SideB.Player.CharID);
			}

			SendPacket cancelPkt = new SendPacket(17652);
			cancelPkt.Pack8(25);
			cancelPkt.Pack8(3);
			if (sess.SideA.Player != null)
			{
				sess.SideA.Player.Send(cancelPkt);
				SendNotice(sess.SideA.Player, "[交易] 交易已取消");
			}
			if (sess.SideB.Player != null)
			{
				sess.SideB.Player.Send(cancelPkt);
				SendNotice(sess.SideB.Player, "[交易] 交易已取消");
			}
			return true;
		}

		public static void OnPlayerDisconnect(uint charId)
		{
			if (charId == 0) return;
			Player p = GetOnline(charId);
			if (p != null)
			{
				CancelTrade(p);
				return;
			}
			lock (_sync)
			{
				_pendingRequests.Remove(charId);
				TradeSession sess;
				if (_active.TryGetValue(charId, out sess) && sess != null)
				{
					if (sess.SideA.Player != null) _active.Remove(sess.SideA.Player.CharID);
					if (sess.SideB.Player != null) _active.Remove(sess.SideB.Player.CharID);
				}
			}
		}

		private static bool TryGetSides(uint charId, out TradeSession sess, out TradeSide mine, out TradeSide other)
		{
			sess = null;
			mine = null;
			other = null;
			if (!_active.TryGetValue(charId, out sess) || sess == null) return false;
			if (sess.SideA.Player != null && sess.SideA.Player.CharID == charId)
			{
				mine = sess.SideA;
				other = sess.SideB;
				return true;
			}
			if (sess.SideB.Player != null && sess.SideB.Player.CharID == charId)
			{
				mine = sess.SideB;
				other = sess.SideA;
				return true;
			}
			return false;
		}

		public static bool SetOfferItem(Player p, byte invSlot, byte qty, out string msg)
		{
			msg = "";
			if (p == null || p.Inv == null || invSlot < 1 || invSlot > 50 || qty == 0)
			{
				msg = "道具參數無效";
				return false;
			}
			InvItem inv = p.Inv[invSlot];
			if (inv == null || inv.ItemID == 0 || inv.Ammt < qty)
			{
				msg = "背包物品數量不足";
				return false;
			}
			Player otherPlayer = null;
			lock (_sync)
			{
				TradeSession sess;
				TradeSide mine, other;
				if (!TryGetSides(p.CharID, out sess, out mine, out other))
				{
					msg = "目前不在交易中";
					return false;
				}
				mine.Locked = false;
				mine.Confirmed = false;
				other.Locked = false;
				other.Confirmed = false;

				TradeOfferItem existing = null;
				for (int i = 0; i < mine.Items.Count; i++)
				{
					if (mine.Items[i].InvSlot == invSlot)
					{
						existing = mine.Items[i];
						break;
					}
				}
				if (existing == null)
				{
					if (mine.Items.Count >= 8)
					{
						msg = "單次交易最多 8 格物品";
						return false;
					}
					existing = new TradeOfferItem();
					existing.InvSlot = invSlot;
					mine.Items.Add(existing);
				}
				existing.ItemID = inv.ItemID;
				existing.Qty = qty;
				otherPlayer = other.Player;
			}

			if (otherPlayer != null)
			{
				SendPacket sync = new SendPacket(17652);
				sync.Pack8(25);
				sync.Pack8(23);
				sync.Pack16(inv.ItemID);
				sync.Pack8(qty);
				otherPlayer.Send(sync);
			}
			msg = "已放入交易物品";
			return true;
		}

		public static bool SetOfferGold(Player p, uint gold, out string msg)
		{
			msg = "";
			if (p == null)
			{
				msg = "玩家無效";
				return false;
			}
			if (p.Gold < gold)
			{
				msg = "金幣不足";
				return false;
			}
			Player otherPlayer = null;
			lock (_sync)
			{
				TradeSession sess;
				TradeSide mine, other;
				if (!TryGetSides(p.CharID, out sess, out mine, out other))
				{
					msg = "目前不在交易中";
					return false;
				}
				mine.Gold = gold;
				mine.Locked = false;
				mine.Confirmed = false;
				other.Locked = false;
				other.Confirmed = false;
				otherPlayer = other.Player;
			}
			if (otherPlayer != null)
			{
				SendPacket sync = new SendPacket(17652);
				sync.Pack8(25);
				sync.Pack8(20);
				sync.Pack32(gold);
				otherPlayer.Send(sync);
			}
			msg = "已設定交易金幣: " + gold;
			return true;
		}

		public static bool LockOffer(Player p)
		{
			if (p == null) return false;
			Player otherPlayer = null;
			lock (_sync)
			{
				TradeSession sess;
				TradeSide mine, other;
				if (!TryGetSides(p.CharID, out sess, out mine, out other)) return false;
				mine.Locked = true;
				otherPlayer = other.Player;
			}
			if (otherPlayer != null)
			{
				SendPacket lockPkt = new SendPacket(17652);
				lockPkt.Pack8(25);
				lockPkt.Pack8(10);
				lockPkt.Pack32(p.CharID);
				otherPlayer.Send(lockPkt);
			}
			return true;
		}

		public static bool ConfirmTrade(Player p, out string msg)
		{
			msg = "";
			if (p == null)
			{
				msg = "玩家無效";
				return false;
			}
			TradeSession sess = null;
			bool bothConfirmed = false;
			lock (_sync)
			{
				TradeSide mine, other;
				if (!TryGetSides(p.CharID, out sess, out mine, out other))
				{
					msg = "目前不在交易中";
					return false;
				}
				mine.Locked = true;
				mine.Confirmed = true;
				bothConfirmed = (mine.Confirmed && other.Confirmed);
			}

			if (!bothConfirmed)
			{
				msg = "已確認交易，等待對方確認";
				return true;
			}

			// Execute atomic swap
			lock (_sync)
			{
				TradeSide a = sess.SideA;
				TradeSide b = sess.SideB;
				if (a.Player == null || b.Player == null || a.Player.Inv == null || b.Player.Inv == null)
				{
					CancelTrade(p);
					msg = "交易失敗：玩家狀態異常";
					return false;
				}
				if (a.Player.Gold < a.Gold || b.Player.Gold < b.Gold)
				{
					CancelTrade(p);
					msg = "交易失敗：金幣不足";
					return false;
				}
				for (int i = 0; i < a.Items.Count; i++)
				{
					InvItem ii = a.Player.Inv[a.Items[i].InvSlot];
					if (ii == null || ii.ItemID != a.Items[i].ItemID || ii.Ammt < a.Items[i].Qty)
					{
						CancelTrade(p);
						msg = "交易失敗：物品已異動";
						return false;
					}
				}
				for (int i = 0; i < b.Items.Count; i++)
				{
					InvItem ii = b.Player.Inv[b.Items[i].InvSlot];
					if (ii == null || ii.ItemID != b.Items[i].ItemID || ii.Ammt < b.Items[i].Qty)
					{
						CancelTrade(p);
						msg = "交易失敗：物品已異動";
						return false;
					}
				}
				if (a.Player.Inv.unFilledCount < b.Items.Count || b.Player.Inv.unFilledCount < a.Items.Count)
				{
					CancelTrade(p);
					msg = "交易失敗：背包空間不足";
					return false;
				}

				_active.Remove(a.Player.CharID);
				_active.Remove(b.Player.CharID);

				// Transfer gold
				if (a.Gold > 0)
				{
					a.Player.SetGold((int)(a.Player.Gold - a.Gold));
					b.Player.AddGold((int)a.Gold);
				}
				if (b.Gold > 0)
				{
					b.Player.SetGold((int)(b.Player.Gold - b.Gold));
					a.Player.AddGold((int)b.Gold);
				}
				a.Player.SendGold();
				b.Player.SendGold();

				// Transfer items
				for (int i = 0; i < a.Items.Count; i++)
				{
					TradeOfferItem it = a.Items[i];
					InvItem rem = a.Player.Inv.RemoveItem(it.InvSlot, it.Qty, true);
					if (rem != null && rem.ItemID > 0)
					{
						b.Player.Inv.AddItem(rem, 0, true);
					}
				}
				for (int i = 0; i < b.Items.Count; i++)
				{
					TradeOfferItem it = b.Items[i];
					InvItem rem = b.Player.Inv.RemoveItem(it.InvSlot, it.Qty, true);
					if (rem != null && rem.ItemID > 0)
					{
						a.Player.Inv.AddItem(rem, 0, true);
					}
				}

				if (cGlobal.gCharacterDataBase != null)
				{
					if (a.Player.CharID > 0) { try { cGlobal.gCharacterDataBase.WritePlayer(a.Player.CharID, a.Player); } catch { } }
					if (b.Player.CharID > 0) { try { cGlobal.gCharacterDataBase.WritePlayer(b.Player.CharID, b.Player); } catch { } }
				}

				SendPacket done = new SendPacket(17652);
				done.Pack8(25);
				done.Pack8(11);
				a.Player.Send(done);
				b.Player.Send(done);
				SendNotice(a.Player, "[交易] 交易完成");
				SendNotice(b.Player, "[交易] 交易完成");
				msg = "交易完成";
				return true;
			}
		}
	}
}
