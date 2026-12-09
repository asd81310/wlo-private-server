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
				TradeSession sess = new TradeSession();
				sess.SideA.Player = a;
				sess.SideB.Player = b;
				_active[a.CharID] = sess;
				_active[b.CharID] = sess;
				_pendingRequests.Remove(a.CharID);
				_pendingRequests.Remove(b.CharID);
			}

			// Client RECV AC=25 sub=1 (FUN_007ba790): partnerCharId(4) -> opens Trade UI on BOTH clients
			SendPacket openA = new SendPacket(17652);
			openA.Pack8(25);
			openA.Pack8(1);
			openA.Pack32(b.CharID);
			a.Send(openA);

			SendPacket openB = new SendPacket(17652);
			openB.Pack8(25);
			openB.Pack8(1);
			openB.Pack32(a.CharID);
			b.Send(openB);

			msg = "已開啟與 " + b.CharName + " 的交易";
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
			lock (_sync)
			{
				TradeSession existingSess;
				TradeSide mine, other;
				if (TryGetSides(b.CharID, out existingSess, out mine, out other) &&
					other != null && other.Player != null && (aId == 0 || other.Player.CharID == aId))
				{
					msg = "已開啟與 " + other.Player.CharName + " 的交易";
					return true;
				}
			}
			msg = "目前沒有待處理的交易請求";
			return false;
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

			// Client RECV AC=25 sub=2 (FUN_007ba848): status=3 ("取消交易"/"對方取消交易") + closes Trade UI
			SendPacket cancelPkt = new SendPacket(17652);
			cancelPkt.Pack8(25);
			cancelPkt.Pack8(2);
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

		public static bool SubmitOffer(Player p, uint gold, List<TradeOfferItem> items, out string msg)
		{
			msg = "";
			if (p == null || p.Inv == null)
			{
				msg = "玩家無效";
				return false;
			}
			if (p.Gold < gold)
			{
				msg = "金幣不足";
				return false;
			}
			List<TradeOfferItem> validated = new List<TradeOfferItem>();
			List<byte> damages = new List<byte>();
			if (items != null)
			{
				HashSet<byte> seenSlots = new HashSet<byte>();
				for (int i = 0; i < items.Count && validated.Count < 20; i++)
				{
					byte slot = items[i].InvSlot;
					byte qty = items[i].Qty;
					if (slot < 1 || slot > 50 || qty == 0) continue;
					if (!seenSlots.Add(slot)) continue;
					InvItem inv = p.Inv[slot];
					if (inv == null || inv.ItemID == 0 || inv.Ammt < qty)
					{
						msg = "背包物品數量不足";
						return false;
					}
					TradeOfferItem oi = new TradeOfferItem();
					oi.InvSlot = slot;
					oi.ItemID = inv.ItemID;
					oi.Qty = qty;
					validated.Add(oi);
					damages.Add(inv.Damage);
				}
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
				mine.Items.Clear();
				mine.Items.AddRange(validated);
				mine.Locked = true;
				mine.Confirmed = false;
				otherPlayer = other.Player;
			}
			if (otherPlayer != null)
			{
				// Client RECV AC=25 sub=3 (FUN_007bacc4): gold(4) + N * 30B item blocks
				// Note: client checks (len - 5) / 29 (IDIV 0x1d) but reads 15 fields = 30B per iteration!
				SendPacket offerPkt = new SendPacket(17652);
				offerPkt.Pack8(25);
				offerPkt.Pack8(3);
				offerPkt.Pack32(gold);
				for (int i = 0; i < validated.Count; i++)
				{
					offerPkt.Pack16(validated[i].ItemID);
					offerPkt.Pack8(validated[i].Qty);
					offerPkt.Pack8(damages[i]);
					for (int z = 0; z < 26; z++) offerPkt.Pack8(0);
				}
				otherPlayer.Send(offerPkt);
			}
			msg = "已鎖定交易內容";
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
					if (mine.Items.Count >= 20)
					{
						msg = "單次交易最多 20 格物品";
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

				// Client RECV AC=25 sub=2 (FUN_007ba848): status=4 ("雙方交易完成") + closes Trade UI
				SendPacket done = new SendPacket(17652);
				done.Pack8(25);
				done.Pack8(2);
				done.Pack8(4);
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
