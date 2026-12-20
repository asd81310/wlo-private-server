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

	public sealed class TradeOfferPet
	{
		public byte PetSlot;
		public ushort NpcID;
	}

	public sealed class TradeSide
	{
		public Player Player;
		public uint Gold;
		public readonly List<TradeOfferItem> Items = new List<TradeOfferItem>();
		public readonly List<TradeOfferPet> Pets = new List<TradeOfferPet>();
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
		public const uint MaxGold = 999999u;
		public const int MaxOfferItems = 20;
		public const int MaxPetSlots = 4;

		private static readonly object _sync = new object();
		private static readonly Dictionary<uint, TradeSession> _active = new Dictionary<uint, TradeSession>();
		private static readonly Dictionary<uint, uint> _pendingRequests = new Dictionary<uint, uint>(); // targetId -> requesterId

		private static Player GetOnline(uint charId)
		{
			if (charId == 0 || cGlobal.gCharacterDataBase == null) return null;
			return cGlobal.gCharacterDataBase.GetOnlinePlayer(charId);
		}

		private static bool IsOnlineAndConnected(Player p)
		{
			if (p == null || p.CharID == 0 || p.isDisconnected()) return false;
			if (cGlobal.gCharacterDataBase != null && GetOnline(p.CharID) == null) return false;
			return true;
		}

		private static bool IsSameMap(Player a, Player b)
		{
			if (a == null || b == null || a.CurMap == null || b.CurMap == null) return false;
			if (object.ReferenceEquals(a.CurMap, b.CurMap)) return true;
			return a.CurMap.MapID > 0 && a.CurMap.MapID == b.CurMap.MapID;
		}

		private static bool MatchesActiveVehicleSlot(Player p, byte slot)
		{
			if (p == null || p.ActiveVehicleId == 0 || slot < 1 || slot > 50) return false;
			if (p.MatchesVehicleItem(slot, p.ActiveVehicleId)) return true;
			return p.ActiveVehicleItemId != 0 && p.MatchesVehicleItem(slot, p.ActiveVehicleItemId);
		}

		private static bool IsMountedVehicleSlot(Player p, byte slot)
		{
			if (!MatchesActiveVehicleSlot(p, slot)) return false;
			if (p.ActiveVehicleSlot == slot) return true;
			if (p.ActiveVehicleSlot >= 1 && p.ActiveVehicleSlot <= 50 && MatchesActiveVehicleSlot(p, p.ActiveVehicleSlot))
			{
				return false;
			}
			return true;
		}

		private static void ClearPendingRequestsForLocked(uint charId)
		{
			if (charId == 0 || _pendingRequests.Count == 0) return;
			_pendingRequests.Remove(charId);
			List<uint> staleTargets = new List<uint>();
			foreach (KeyValuePair<uint, uint> kv in _pendingRequests)
			{
				if (kv.Value == charId)
				{
					staleTargets.Add(kv.Key);
				}
			}
			for (int i = 0; i < staleTargets.Count; i++)
			{
				_pendingRequests.Remove(staleTargets[i]);
			}
		}

		internal static void SendNotice(Player p, string msg)
		{
			if (p == null || p.isDisconnected() || string.IsNullOrEmpty(msg)) return;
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
			if (a == null || b == null || a.CharID == 0 || b.CharID == 0 || a.Inv == null || b.Inv == null)
			{
				msg = "找不到交易對象";
				return false;
			}
			if (a.CharID == b.CharID)
			{
				msg = "無法與自己交易";
				return false;
			}
			if (!IsOnlineAndConnected(a) || !IsOnlineAndConnected(b))
			{
				msg = "交易對象已離線";
				return false;
			}
			if (!IsSameMap(a, b))
			{
				msg = "必須在同一地圖才能交易";
				return false;
			}
			lock (_sync)
			{
				if (BattleManager.IsInBattle(a.CharID) || BattleManager.IsInBattle(b.CharID))
				{
					msg = "戰鬥中無法交易";
					return false;
				}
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
				ClearPendingRequestsForLocked(a.CharID);
				ClearPendingRequestsForLocked(b.CharID);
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
			if (b == null || b.CharID == 0 || b.isDisconnected())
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
				ClearPendingRequestsForLocked(p.CharID);
				if (!_active.TryGetValue(p.CharID, out sess) || sess == null)
				{
					return false;
				}
				if (sess.SideA.Player != null) _active.Remove(sess.SideA.Player.CharID);
				if (sess.SideB.Player != null) _active.Remove(sess.SideB.Player.CharID);
			}

			SendCancelPackets(sess.SideA.Player, sess.SideB.Player, 3);
			return true;
		}

		public static bool SubmitOffer(Player p, uint gold, List<TradeOfferItem> items, out string msg)
		{
			msg = "";
			if (p == null || p.CharID == 0 || p.Inv == null || p.isDisconnected())
			{
				msg = "玩家無效";
				return false;
			}
			List<TradeOfferItem> validated = new List<TradeOfferItem>();
			List<byte> damages = new List<byte>();
			List<int> charges = new List<int>();
			List<ushort> socketIds = new List<ushort>();
			List<byte> forges = new List<byte>();
			List<byte> bombIds = new List<byte>();
			List<ushort> sewIds = new List<ushort>();
			Player otherPlayer = null;
			Player cancelA = null;
			Player cancelB = null;
			bool cancelByBattle = false;
			lock (_sync)
			{
				TradeSession sess;
				TradeSide mine, other;
				if (!TryGetSides(p.CharID, out sess, out mine, out other))
				{
					msg = "目前不在交易中";
					return false;
				}
				if (mine.Locked || mine.Confirmed)
				{
					msg = "交易內容已鎖定，無法重複提交";
					return false;
				}
				if (BattleManager.IsInBattle(p.CharID) || (other.Player != null && BattleManager.IsInBattle(other.Player.CharID)))
				{
					cancelA = sess.SideA.Player;
					cancelB = sess.SideB.Player;
					if (cancelA != null) _active.Remove(cancelA.CharID);
					if (cancelB != null) _active.Remove(cancelB.CharID);
					cancelByBattle = true;
					msg = "戰鬥中無法交易";
				}
				if (!cancelByBattle)
				{
				if (gold > MaxGold)
				{
					msg = "交易金幣超出上限";
					return false;
				}
				if (p.Gold < gold)
				{
					msg = "金幣不足";
					return false;
				}
				if (items != null)
				{
					HashSet<byte> seenSlots = new HashSet<byte>();
					for (int i = 0; i < items.Count; i++)
					{
						if (items[i] == null) continue;
						byte slot = items[i].InvSlot;
						byte qty = items[i].Qty;
						if (slot < 1 || slot > 50 || qty == 0) continue;
						InvItem rawInv = p.Inv[slot];
						if (rawInv != null && rawInv.ItemID == 0 && rawInv.Parent >= 1 && rawInv.Parent <= 50)
						{
							slot = rawInv.Parent;
						}
						if (!seenSlots.Add(slot))
						{
							msg = "不可重複上架同一背包格";
							return false;
						}
						if (validated.Count >= MaxOfferItems)
						{
							msg = "單次交易最多 20 格物品";
							return false;
						}
						if (IsMountedVehicleSlot(p, slot))
						{
							msg = "騎乘中的載具無法交易";
							return false;
						}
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
						charges.Add(inv.Charge);
						socketIds.Add(inv.SocketID);
						forges.Add(inv.Forge);
						bombIds.Add(inv.BombID);
						sewIds.Add(inv.SewID);
					}
				}
				mine.Gold = gold;
				mine.Items.Clear();
				mine.Items.AddRange(validated);
				mine.Locked = true;
				mine.Confirmed = false;
				other.Confirmed = false;
				otherPlayer = other.Player;
				}
			}
			if (cancelByBattle)
			{
				SendCancelPackets(cancelA, cancelB, 8);
				return false;
			}
			if (otherPlayer != null && !otherPlayer.isDisconnected())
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
					byte[] tail = Game.Code.Inventory.PackItemTail26(validated[i].ItemID, charges[i], socketIds[i], forges[i], bombIds[i], sewIds[i]);
					offerPkt.PackArray(tail);
				}
				otherPlayer.Send(offerPkt);
			}
			msg = "已鎖定交易內容";
			return true;
		}

		public static void OnPlayerDisconnect(uint charId)
		{
			if (charId == 0) return;
			Player partner = null;
			lock (_sync)
			{
				ClearPendingRequestsForLocked(charId);
				TradeSession sess;
				if (_active.TryGetValue(charId, out sess) && sess != null)
				{
					if (sess.SideA.Player != null)
					{
						_active.Remove(sess.SideA.Player.CharID);
						if (sess.SideA.Player.CharID != charId) partner = sess.SideA.Player;
					}
					if (sess.SideB.Player != null)
					{
						_active.Remove(sess.SideB.Player.CharID);
						if (sess.SideB.Player.CharID != charId) partner = sess.SideB.Player;
					}
				}
			}
			if (partner != null && !partner.isDisconnected())
			{
				SendPacket cancelPkt = new SendPacket(17652);
				cancelPkt.Pack8(25);
				cancelPkt.Pack8(2);
				cancelPkt.Pack8(3);
				partner.Send(cancelPkt);
				SendNotice(partner, "[交易] 對方已離線，交易已取消");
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
			if (p == null || p.CharID == 0 || p.Inv == null || p.isDisconnected() || invSlot < 1 || invSlot > 50 || qty == 0)
			{
				msg = "道具參數無效";
				return false;
			}
			lock (_sync)
			{
				TradeSession sess;
				TradeSide mine, other;
				if (!TryGetSides(p.CharID, out sess, out mine, out other))
				{
					msg = "目前不在交易中";
					return false;
				}
				if (mine.Locked || mine.Confirmed)
				{
					msg = "交易內容已鎖定，無法修改";
					return false;
				}
				if (BattleManager.IsInBattle(p.CharID))
				{
					msg = "戰鬥中無法交易";
					return false;
				}
				InvItem rawInv = p.Inv[invSlot];
				if (rawInv != null && rawInv.ItemID == 0 && rawInv.Parent >= 1 && rawInv.Parent <= 50)
				{
					invSlot = rawInv.Parent;
				}
				if (IsMountedVehicleSlot(p, invSlot))
				{
					msg = "騎乘中的載具無法交易";
					return false;
				}
				InvItem inv = p.Inv[invSlot];
				if (inv == null || inv.ItemID == 0 || inv.Ammt < qty)
				{
					msg = "背包物品數量不足";
					return false;
				}
				for (int i = 0; i < mine.Items.Count; i++)
				{
					if (mine.Items[i].InvSlot == invSlot)
					{
						msg = "該背包格已上架，不可重複上架";
						return false;
					}
				}
				if (mine.Items.Count >= MaxOfferItems)
				{
					msg = "單次交易最多 20 格物品";
					return false;
				}
				TradeOfferItem entry = new TradeOfferItem();
				entry.InvSlot = invSlot;
				entry.ItemID = inv.ItemID;
				entry.Qty = qty;
				mine.Items.Add(entry);
			}
			msg = "已放入交易物品";
			return true;
		}

		public static bool SetOfferPet(Player p, byte petSlot, out string msg)
		{
			msg = "";
			if (p == null || p.CharID == 0 || p.isDisconnected() || petSlot < 1 || petSlot > MaxPetSlots)
			{
				msg = "寵物參數無效";
				return false;
			}
			lock (_sync)
			{
				TradeSession sess;
				TradeSide mine, other;
				if (!TryGetSides(p.CharID, out sess, out mine, out other))
				{
					msg = "目前不在交易中";
					return false;
				}
				if (mine.Locked || mine.Confirmed)
				{
					msg = "交易內容已鎖定，無法修改";
					return false;
				}
				if (BattleManager.IsInBattle(p.CharID))
				{
					msg = "戰鬥中無法交易";
					return false;
				}
				PetData pet = p.GetPet(petSlot);
				if (pet == null || pet.NpcID == 0)
				{
					msg = "找不到指定寵物";
					return false;
				}
				if (p.ActivePetSlot == petSlot || p.MountedPetSlot == petSlot)
				{
					msg = "出戰中或騎乘中的寵物無法交易";
					return false;
				}
				for (int i = 0; i < mine.Pets.Count; i++)
				{
					if (mine.Pets[i].PetSlot == petSlot)
					{
						msg = "該寵物已上架，不可重複上架";
						return false;
					}
				}
				TradeOfferPet entry = new TradeOfferPet();
				entry.PetSlot = petSlot;
				entry.NpcID = pet.NpcID;
				mine.Pets.Add(entry);
			}
			msg = "已放入交易寵物";
			return true;
		}

		public static bool SetOfferGold(Player p, uint gold, out string msg)
		{
			msg = "";
			if (p == null || p.CharID == 0 || p.isDisconnected())
			{
				msg = "玩家無效";
				return false;
			}
			lock (_sync)
			{
				TradeSession sess;
				TradeSide mine, other;
				if (!TryGetSides(p.CharID, out sess, out mine, out other))
				{
					msg = "目前不在交易中";
					return false;
				}
				if (mine.Locked || mine.Confirmed)
				{
					msg = "交易內容已鎖定，無法修改";
					return false;
				}
				if (BattleManager.IsInBattle(p.CharID))
				{
					msg = "戰鬥中無法交易";
					return false;
				}
				if (gold > MaxGold)
				{
					msg = "交易金幣超出上限";
					return false;
				}
				if (p.Gold < gold)
				{
					msg = "金幣不足";
					return false;
				}
				mine.Gold = gold;
			}
			msg = "已設定交易金幣: " + gold;
			return true;
		}

		public static bool LockOffer(Player p)
		{
			if (p == null || p.CharID == 0 || p.isDisconnected()) return false;
			Player otherPlayer = null;
			bool newlyLocked = false;
			lock (_sync)
			{
				TradeSession sess;
				TradeSide mine, other;
				if (!TryGetSides(p.CharID, out sess, out mine, out other)) return false;
				if (BattleManager.IsInBattle(p.CharID)) return false;
				if (mine.Locked) return true;
				mine.Locked = true;
				newlyLocked = true;
				otherPlayer = other.Player;
			}
			if (newlyLocked && otherPlayer != null && !otherPlayer.isDisconnected())
			{
				SendPacket lockPkt = new SendPacket(17652);
				lockPkt.Pack8(25);
				lockPkt.Pack8(10);
				lockPkt.Pack32(p.CharID);
				otherPlayer.Send(lockPkt);
			}
			return true;
		}

		private static void SnapshotInventory(Inventory inv, out ushort[] ids, out byte[] amts)
		{
			ids = new ushort[51];
			amts = new byte[51];
			if (inv == null) return;
			for (byte slot = 1; slot <= 50; slot++)
			{
				InvItem ii = inv[slot];
				if (ii != null)
				{
					ids[slot] = ii.ItemID;
					amts[slot] = ii.Ammt;
				}
			}
		}

		private static void RollbackAddedSlots(Inventory inv, ushort[] beforeIds, byte[] beforeAmts, bool sendData)
		{
			if (inv == null || beforeIds == null || beforeAmts == null) return;
			for (byte slot = 1; slot <= 50; slot++)
			{
				InvItem ii = inv[slot];
				if (ii == null || ii.ItemID == 0 || ii.Ammt == 0) continue;
				if (beforeIds[slot] == 0)
				{
					inv.RemoveItem(slot, ii.Ammt, sendData);
				}
				else if (beforeIds[slot] == ii.ItemID && ii.Ammt > beforeAmts[slot])
				{
					inv.RemoveItem(slot, (byte)(ii.Ammt - beforeAmts[slot]), sendData);
				}
			}
		}

		private static bool ValidateSideItemsLocked(TradeSide side)
		{
			HashSet<byte> seen = new HashSet<byte>();
			for (int i = 0; i < side.Items.Count; i++)
			{
				TradeOfferItem it = side.Items[i];
				if (it == null || it.InvSlot < 1 || it.InvSlot > 50 || it.Qty == 0) return false;
				if (!seen.Add(it.InvSlot)) return false;
				if (IsMountedVehicleSlot(side.Player, it.InvSlot)) return false;
				InvItem ii = side.Player.Inv[it.InvSlot];
				if (ii == null || ii.ItemID != it.ItemID || ii.Ammt < it.Qty) return false;
			}
			return true;
		}

		private static bool ValidateSidePetsLocked(TradeSide side)
		{
			HashSet<byte> seen = new HashSet<byte>();
			for (int i = 0; i < side.Pets.Count; i++)
			{
				TradeOfferPet tp = side.Pets[i];
				if (tp == null || tp.PetSlot < 1 || tp.PetSlot > MaxPetSlots) return false;
				if (!seen.Add(tp.PetSlot)) return false;
				if (side.Player.ActivePetSlot == tp.PetSlot || side.Player.MountedPetSlot == tp.PetSlot) return false;
				PetData pd = side.Player.GetPet(tp.PetSlot);
				if (pd == null || pd.NpcID != tp.NpcID) return false;
			}
			return true;
		}

		private static void RemovePetByRef(Player p, PetData target, bool notifyClient)
		{
			if (p == null || target == null) return;
			for (byte s = 4; s >= 1; s--)
			{
				if (object.ReferenceEquals(p.GetPet(s), target))
				{
					p.RemovePet(s, notifyClient);
					return;
				}
			}
		}

		private static void CommitTradeSideSync(Player p, List<KeyValuePair<byte, byte>> removedItems, List<InvItem> addedItems, List<byte> removedPetSlots, List<PetData> addedPets)
		{
			if (p == null || p.isDisconnected()) return;
			if (p.Inv != null)
			{
				if (removedItems != null)
				{
					for (int i = 0; i < removedItems.Count; i++)
					{
						p.Inv.SendRemoveItemPacket(removedItems[i].Key, removedItems[i].Value);
					}
				}
				if (addedItems != null)
				{
					for (int i = 0; i < addedItems.Count; i++)
					{
						InvItem it = addedItems[i];
						if (it != null && it.ItemID > 0 && it.Ammt > 0)
						{
							p.Inv.SendAddItemPacket(it, it.Ammt);
						}
					}
				}
			}
			if (removedPetSlots != null)
			{
				for (int i = 0; i < removedPetSlots.Count; i++)
				{
					p.SendPetRemove(removedPetSlots[i]);
				}
			}
			if (addedPets != null)
			{
				for (int i = 0; i < addedPets.Count; i++)
				{
					PetData pd = addedPets[i];
					if (pd != null)
					{
						p.SendPetAdd(pd);
						p.SendPetAllStats(pd);
						p.SendPetEquipList(pd);
						p.SendPetSkills(pd);
					}
				}
			}
			p.SendGold();
		}

		private static void SendCancelPackets(Player a, Player b, byte statusCode)
		{
			SendPacket cancelPkt = new SendPacket(17652);
			cancelPkt.Pack8(25);
			cancelPkt.Pack8(2);
			cancelPkt.Pack8(statusCode);
			if (a != null && !a.isDisconnected())
			{
				a.Send(cancelPkt);
				SendNotice(a, "[交易] 交易已取消");
			}
			if (b != null && !b.isDisconnected())
			{
				b.Send(cancelPkt);
				SendNotice(b, "[交易] 交易已取消");
			}
		}

		public static bool ConfirmTrade(Player p, out string msg)
		{
			msg = "";
			if (p == null || p.CharID == 0 || p.isDisconnected())
			{
				msg = "玩家無效";
				return false;
			}
			Player cancelA = null;
			Player cancelB = null;
			byte cancelStatus = 3;
			bool needCancel = false;
			Player doneA = null;
			Player doneB = null;
			bool tradeDone = false;
			List<KeyValuePair<byte, byte>> commitRemovedA = null;
			List<KeyValuePair<byte, byte>> commitRemovedB = null;
			List<InvItem> commitAddedToA = null;
			List<InvItem> commitAddedToB = null;
			List<byte> commitRemovedPetSlotsA = null;
			List<byte> commitRemovedPetSlotsB = null;
			List<PetData> commitAddedPetsToA = null;
			List<PetData> commitAddedPetsToB = null;
			lock (_sync)
			{
				TradeSession sess;
				TradeSide mine, other;
				if (!TryGetSides(p.CharID, out sess, out mine, out other))
				{
					msg = "目前不在交易中";
					return false;
				}
				if (!mine.Locked || !other.Locked)
				{
					msg = "雙方必須先鎖定交易內容";
					return false;
				}
				mine.Confirmed = true;
				if (!other.Confirmed)
				{
					msg = "已確認交易，等待對方確認";
					return true;
				}

				// Execute atomic swap under the same lock
				TradeSide a = sess.SideA;
				TradeSide b = sess.SideB;
				cancelA = a.Player;
				cancelB = b.Player;
				if (a.Player == null || b.Player == null || a.Player.Inv == null || b.Player.Inv == null
					|| !IsOnlineAndConnected(a.Player) || !IsOnlineAndConnected(b.Player))
				{
					if (a.Player != null) _active.Remove(a.Player.CharID);
					if (b.Player != null) _active.Remove(b.Player.CharID);
					needCancel = true;
					cancelStatus = 3;
					msg = "交易失敗：玩家狀態異常";
				}
				else if (BattleManager.IsInBattle(a.Player.CharID) || BattleManager.IsInBattle(b.Player.CharID))
				{
					_active.Remove(a.Player.CharID);
					_active.Remove(b.Player.CharID);
					needCancel = true;
					cancelStatus = 8;
					msg = "交易失敗：戰鬥中無法交易";
				}
				else if (a.Player.Gold < a.Gold || b.Player.Gold < b.Gold)
				{
					_active.Remove(a.Player.CharID);
					_active.Remove(b.Player.CharID);
					needCancel = true;
					cancelStatus = 6;
					msg = "交易失敗：金幣不足";
				}
				else
				{
					long aFinalGold = (long)a.Player.Gold - (long)a.Gold + (long)b.Gold;
					long bFinalGold = (long)b.Player.Gold - (long)b.Gold + (long)a.Gold;
					if (aFinalGold < 0L || aFinalGold > (long)MaxGold || bFinalGold < 0L || bFinalGold > (long)MaxGold)
					{
						_active.Remove(a.Player.CharID);
						_active.Remove(b.Player.CharID);
						needCancel = true;
						cancelStatus = 6;
						msg = "交易失敗：金幣超出上限";
					}
					else if (!ValidateSideItemsLocked(a) || !ValidateSideItemsLocked(b))
					{
						_active.Remove(a.Player.CharID);
						_active.Remove(b.Player.CharID);
						needCancel = true;
						cancelStatus = 3;
						msg = "交易失敗：物品已異動或騎乘中載具無法交易";
					}
					else if (!ValidateSidePetsLocked(a) || !ValidateSidePetsLocked(b))
					{
						_active.Remove(a.Player.CharID);
						_active.Remove(b.Player.CharID);
						needCancel = true;
						cancelStatus = 3;
						msg = "交易失敗：寵物狀態已異動";
					}
					else if (a.Player.PetCount - a.Pets.Count + b.Pets.Count > MaxPetSlots
						|| b.Player.PetCount - b.Pets.Count + a.Pets.Count > MaxPetSlots)
					{
						_active.Remove(a.Player.CharID);
						_active.Remove(b.Player.CharID);
						needCancel = true;
						cancelStatus = 7;
						msg = "交易失敗：寵物欄位不足";
					}
					else
					{
						_active.Remove(a.Player.CharID);
						_active.Remove(b.Player.CharID);

						uint origAGold = a.Player.Gold;
						uint origBGold = b.Player.Gold;
						List<InvItem> removedFromA = new List<InvItem>();
						List<byte> removedFromASlots = new List<byte>();
						List<KeyValuePair<byte, byte>> removedSpecsA = new List<KeyValuePair<byte, byte>>();
						List<InvItem> removedFromB = new List<InvItem>();
						List<byte> removedFromBSlots = new List<byte>();
						List<KeyValuePair<byte, byte>> removedSpecsB = new List<KeyValuePair<byte, byte>>();
						bool removeFailed = false;

						for (int i = 0; i < a.Items.Count; i++)
						{
							TradeOfferItem it = a.Items[i];
							InvItem rem = a.Player.Inv.RemoveItem(it.InvSlot, it.Qty, false);
							if (rem == null || rem.ItemID != it.ItemID || rem.Ammt < it.Qty)
							{
								if (rem != null && rem.ItemID > 0)
								{
									removedFromA.Add(rem);
									removedFromASlots.Add(it.InvSlot);
								}
								removeFailed = true;
								break;
							}
							removedFromA.Add(rem);
							removedFromASlots.Add(it.InvSlot);
							removedSpecsA.Add(new KeyValuePair<byte, byte>(it.InvSlot, rem.Ammt));
						}
						if (!removeFailed)
						{
							for (int i = 0; i < b.Items.Count; i++)
							{
								TradeOfferItem it = b.Items[i];
								InvItem rem = b.Player.Inv.RemoveItem(it.InvSlot, it.Qty, false);
								if (rem == null || rem.ItemID != it.ItemID || rem.Ammt < it.Qty)
								{
									if (rem != null && rem.ItemID > 0)
									{
										removedFromB.Add(rem);
										removedFromBSlots.Add(it.InvSlot);
									}
									removeFailed = true;
									break;
								}
								removedFromB.Add(rem);
								removedFromBSlots.Add(it.InvSlot);
								removedSpecsB.Add(new KeyValuePair<byte, byte>(it.InvSlot, rem.Ammt));
							}
						}

						if (removeFailed)
						{
							for (int i = 0; i < removedFromA.Count; i++)
							{
								if (a.Player.Inv.AddItem(removedFromA[i], removedFromASlots[i], false) < removedFromA[i].Ammt)
								{
									a.Player.Inv.AddItem(removedFromA[i], 0, false);
								}
							}
							for (int i = 0; i < removedFromB.Count; i++)
							{
								if (b.Player.Inv.AddItem(removedFromB[i], removedFromBSlots[i], false) < removedFromB[i].Ammt)
								{
									b.Player.Inv.AddItem(removedFromB[i], 0, false);
								}
							}
							needCancel = true;
							cancelStatus = 3;
							msg = "交易失敗：物品已異動";
						}
						else
						{
							// 2D bag placement check after freed slots are cleared (Charge-aware: opened canisters require own slot)
							bool spaceOk = true;
							if (removedFromA.Count > 0 && !b.Player.Inv.CanAddItems(removedFromA)) spaceOk = false;
							if (spaceOk && removedFromB.Count > 0 && !a.Player.Inv.CanAddItems(removedFromB)) spaceOk = false;

							ushort[] beforeBIds, beforeAIds;
							byte[] beforeBAmts, beforeAAmts;
							SnapshotInventory(b.Player.Inv, out beforeBIds, out beforeBAmts);
							SnapshotInventory(a.Player.Inv, out beforeAIds, out beforeAAmts);

							bool addFailed = !spaceOk;
							if (!addFailed)
							{
								for (int i = 0; i < removedFromA.Count; i++)
								{
									InvItem rem = removedFromA[i];
									int added = b.Player.Inv.AddItem(rem, 0, false);
									if (added < rem.Ammt)
									{
										addFailed = true;
										break;
									}
								}
							}
							if (!addFailed)
							{
								for (int i = 0; i < removedFromB.Count; i++)
								{
									InvItem rem = removedFromB[i];
									int added = a.Player.Inv.AddItem(rem, 0, false);
									if (added < rem.Ammt)
									{
										addFailed = true;
										break;
									}
								}
							}

							// Atomic pet swap (fixed 4-slot sparse model: RemovePet clears only the target slot)
							List<PetData> removedPetsFromA = new List<PetData>();
							List<byte> removedPetSlotsA = new List<byte>();
							List<PetData> removedPetsFromB = new List<PetData>();
							List<byte> removedPetSlotsB = new List<byte>();
							List<PetData> addedPetsToB = new List<PetData>();
							List<PetData> addedPetsToA = new List<PetData>();
							bool petFailed = false;
							if (!addFailed && (a.Pets.Count > 0 || b.Pets.Count > 0))
							{
								List<byte> aPetSlots = new List<byte>(a.Pets.Count);
								for (int i = 0; i < a.Pets.Count; i++) aPetSlots.Add(a.Pets[i].PetSlot);
								aPetSlots.Sort();
								aPetSlots.Reverse();

								List<byte> bPetSlots = new List<byte>(b.Pets.Count);
								for (int i = 0; i < b.Pets.Count; i++) bPetSlots.Add(b.Pets[i].PetSlot);
								bPetSlots.Sort();
								bPetSlots.Reverse();

								for (int i = 0; i < aPetSlots.Count; i++)
								{
									PetData pd = a.Player.GetPet(aPetSlots[i]);
									if (pd == null || !a.Player.RemovePet(aPetSlots[i], false))
									{
										petFailed = true;
										break;
									}
									removedPetsFromA.Add(pd);
									removedPetSlotsA.Add(aPetSlots[i]);
								}
								if (!petFailed)
								{
									for (int i = 0; i < bPetSlots.Count; i++)
									{
										PetData pd = b.Player.GetPet(bPetSlots[i]);
										if (pd == null || !b.Player.RemovePet(bPetSlots[i], false))
										{
											petFailed = true;
											break;
										}
										removedPetsFromB.Add(pd);
										removedPetSlotsB.Add(bPetSlots[i]);
									}
								}
								if (!petFailed)
								{
									for (int i = 0; i < removedPetsFromA.Count; i++)
									{
										if (!b.Player.AddPet(removedPetsFromA[i], false))
										{
											petFailed = true;
											break;
										}
										addedPetsToB.Add(removedPetsFromA[i]);
									}
								}
								if (!petFailed)
								{
									for (int i = 0; i < removedPetsFromB.Count; i++)
									{
										if (!a.Player.AddPet(removedPetsFromB[i], false))
										{
											petFailed = true;
											break;
										}
										addedPetsToA.Add(removedPetsFromB[i]);
									}
								}
							}

							if (addFailed || petFailed)
							{
								for (int i = 0; i < addedPetsToB.Count; i++) RemovePetByRef(b.Player, addedPetsToB[i], false);
								for (int i = 0; i < addedPetsToA.Count; i++) RemovePetByRef(a.Player, addedPetsToA[i], false);
								for (int i = 0; i < removedPetsFromA.Count; i++) a.Player.AddPet(removedPetsFromA[i], false);
								for (int i = 0; i < removedPetsFromB.Count; i++) b.Player.AddPet(removedPetsFromB[i], false);

								RollbackAddedSlots(b.Player.Inv, beforeBIds, beforeBAmts, false);
								RollbackAddedSlots(a.Player.Inv, beforeAIds, beforeAAmts, false);
								for (int i = 0; i < removedFromA.Count; i++)
								{
									if (a.Player.Inv.AddItem(removedFromA[i], removedFromASlots[i], false) < removedFromA[i].Ammt)
									{
										a.Player.Inv.AddItem(removedFromA[i], 0, false);
									}
								}
								for (int i = 0; i < removedFromB.Count; i++)
								{
									if (b.Player.Inv.AddItem(removedFromB[i], removedFromBSlots[i], false) < removedFromB[i].Ammt)
									{
										b.Player.Inv.AddItem(removedFromB[i], 0, false);
									}
								}
								a.Player.SetGold((int)origAGold);
								b.Player.SetGold((int)origBGold);
								needCancel = true;
								cancelStatus = 7;
								msg = petFailed ? "交易失敗：寵物欄位不足" : "交易失敗：背包空間不足";
							}
							else
							{
								a.Player.SetGold((int)aFinalGold);
								b.Player.SetGold((int)bFinalGold);
								doneA = a.Player;
								doneB = b.Player;
								commitRemovedA = removedSpecsA;
								commitRemovedB = removedSpecsB;
								commitAddedToA = removedFromB;
								commitAddedToB = removedFromA;
								commitRemovedPetSlotsA = removedPetSlotsA;
								commitRemovedPetSlotsB = removedPetSlotsB;
								commitAddedPetsToA = addedPetsToA;
								commitAddedPetsToB = addedPetsToB;
								tradeDone = true;
								msg = "交易完成";
							}
						}
					}
				}
			}

			if (needCancel)
			{
				SendCancelPackets(cancelA, cancelB, cancelStatus);
				return false;
			}
			if (tradeDone)
			{
				CommitTradeSideSync(doneA, commitRemovedA, commitAddedToA, commitRemovedPetSlotsA, commitAddedPetsToA);
				CommitTradeSideSync(doneB, commitRemovedB, commitAddedToB, commitRemovedPetSlotsB, commitAddedPetsToB);
				if (cGlobal.gCharacterDataBase != null)
				{
					if (doneA != null && doneA.CharID > 0) { try { cGlobal.gCharacterDataBase.WritePlayer(doneA.CharID, doneA); } catch { } }
					if (doneB != null && doneB.CharID > 0) { try { cGlobal.gCharacterDataBase.WritePlayer(doneB.CharID, doneB); } catch { } }
				}
				// Client RECV AC=25 sub=2 (FUN_007ba848): status=4 ("雙方交易完成") + closes Trade UI
				SendPacket done = new SendPacket(17652);
				done.Pack8(25);
				done.Pack8(2);
				done.Pack8(4);
				if (doneA != null && !doneA.isDisconnected()) { doneA.Send(done); SendNotice(doneA, "[交易] 交易完成"); }
				if (doneB != null && !doneB.isDisconnected()) { doneB.Send(done); SendNotice(doneB, "[交易] 交易完成"); }
				return true;
			}
			return false;
		}
	}
}
