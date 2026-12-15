using System;
using System.Text;
using DataFiles;
using Game;
using Game.Code;
using Network;
using Network.ActionCodes;
using Server;

namespace Wonderland_Private_Server.ActionCodes
{
	public class AC62 : AC
	{
		private static readonly Random _recycleRng = new Random();
		private static readonly object _recycleRngLock = new object();
		private static readonly ushort[] RecycleBonusMaterials = new ushort[] { 45007, 43001, 40008 }; // 柳安木、普通石塊、麻草

		public override int ID
		{
			get { return 62; }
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

		private static void MarkPlayerDirty(Player r)
		{
			if (r != null && Player.OnPlayerDirty != null && r.CharID > 0)
			{
				try { Player.OnPlayerDirty(r.CharID, r); } catch { }
			}
		}

		private static byte ResolveBagSlot(Player r, byte invSlot)
		{
			if (r == null || r.Inv == null || invSlot < 1 || invSlot > 50) return 0;
			InvItem rawSlot = r.Inv[invSlot];
			if (rawSlot != null && rawSlot.ItemID == 0 && rawSlot.Parent >= 1 && rawSlot.Parent <= 50)
			{
				return rawSlot.Parent;
			}
			return invSlot;
		}

		private static bool IsRecycleBinFurniture(ushort itemId)
		{
			if (itemId == 38055) return true;
			ItemPriceInfo info = ItemDatLoader.Get(itemId);
			if (info != null && !string.IsNullOrEmpty(info.Name))
			{
				if (info.Name.IndexOf("回收桶", StringComparison.Ordinal) >= 0)
				{
					return true;
				}
			}
			return false;
		}

		private static bool IsRestFurniture(ushort itemId)
		{
			if (itemId == 39022 || itemId == 39025 || itemId == 39046) return true;
			ItemPriceInfo info = ItemDatLoader.Get(itemId);
			if (info != null && !string.IsNullOrEmpty(info.Name))
			{
				string name = info.Name;
				if (name.IndexOf("地板", StringComparison.Ordinal) >= 0 || name.IndexOf("壁紙", StringComparison.Ordinal) >= 0)
				{
					return false;
				}
				if (name.IndexOf("床", StringComparison.Ordinal) >= 0
					|| name.IndexOf("浴", StringComparison.Ordinal) >= 0
					|| name.IndexOf("淋浴", StringComparison.Ordinal) >= 0
					|| name.IndexOf("沙發", StringComparison.Ordinal) >= 0
					|| name.IndexOf("躺椅", StringComparison.Ordinal) >= 0
					|| name.IndexOf("坐墊", StringComparison.Ordinal) >= 0
					|| name.IndexOf("溫泉", StringComparison.Ordinal) >= 0
					|| name.IndexOf("睡袋", StringComparison.Ordinal) >= 0)
				{
					return true;
				}
			}
			return false;
		}

		private static bool IsStorageFurniture(ushort itemId)
		{
			if (itemId == 39018 || itemId == 39019 || itemId == 39023 || itemId == 39030) return true;
			ItemPriceInfo info = ItemDatLoader.Get(itemId);
			if (info != null && !string.IsNullOrEmpty(info.Name))
			{
				string name = info.Name;
				if (name.IndexOf("回收", StringComparison.Ordinal) >= 0
					|| name.IndexOf("工具箱", StringComparison.Ordinal) >= 0
					|| name.IndexOf("寶箱", StringComparison.Ordinal) >= 0
					|| name.IndexOf("地板", StringComparison.Ordinal) >= 0
					|| name.IndexOf("壁紙", StringComparison.Ordinal) >= 0)
				{
					return false;
				}
				if (name.IndexOf("儲物", StringComparison.Ordinal) >= 0
					|| name.IndexOf("儲藏", StringComparison.Ordinal) >= 0
					|| name.IndexOf("櫃", StringComparison.Ordinal) >= 0
					|| name.IndexOf("箱", StringComparison.Ordinal) >= 0
					|| name.IndexOf("冰箱", StringComparison.Ordinal) >= 0
					|| name.IndexOf("倉庫", StringComparison.Ordinal) >= 0)
				{
					return true;
				}
			}
			return false;
		}

		private static void HandleFurnitureInteraction(Player r, Tent tent, ushort furnSlot)
		{
			if (r == null || tent == null || furnSlot == 0 || furnSlot > 130)
			{
				SendUnlock(r);
				return;
			}
			if (r.CurMap != tent && tent.Owner != r)
			{
				SendUnlock(r);
				return;
			}
			TentItem furn = tent.GetFurnitureByIndex((byte)furnSlot);
			if (furn == null || furn.ItemID == 0)
			{
				SendUnlock(r);
				return;
			}
			if (furn.floor == 1 && !tent.Enlarged)
			{
				SendNotice(r, "[小屋] 尚未擴建二樓，無法使用二樓家具");
				SendUnlock(r);
				return;
			}
			if (IsRestFurniture(furn.ItemID))
			{
				r.FillHP();
				r.FillSP();
				r.Send8_1(false);
				PetData act = r.GetActivePet();
				if (act != null)
				{
					act.CurHP = act.FullHP;
					act.CurSP = act.FullSP;
					r.SendPetAllStats(act);
				}
				SendNotice(r, "[小屋] 休息完畢，體力與魔力已完全恢復");
				MarkPlayerDirty(r);
				SendUnlock(r);
				return;
			}
			if (IsStorageFurniture(furn.ItemID))
			{
				if (r.Storage != null)
				{
					AC30.SendStorageOpen(r);
				}
				else
				{
					SendUnlock(r);
				}
				return;
			}
			if (IsRecycleBinFurniture(furn.ItemID))
			{
				SendNotice(r, "[資源回收桶] 請將欲回收的物品拖曳至回收桶");
				SendUnlock(r);
				return;
			}
			SendUnlock(r);
		}

		public override void ProcessPkt(Player r, RecievePacket p)
		{
			if (r == null || p == null) return;
			try
			{
				if (r.IsInActiveBattle() || r.IsInActiveTrade() || (r.CharID > 0 && (BattleManager.IsInBattle(r.CharID) || TradeManager.IsInTrade(r.CharID))))
				{
					SendUnlock(r);
					return;
				}
				if (p.GetPtr() + 1 > p.Count)
				{
					SendUnlock(r);
					return;
				}
				byte sub = p.Unpack8();
				Tent tent = (r.CurMap as Tent) ?? r.Tent;
				if (tent == null)
				{
					SendUnlock(r);
					return;
				}

				switch (sub)
				{
				case 1:
				{
					// C->S 62, 1: Place floor furniture from bag: invSlot(1), X(4), Y(4), Z(4), rot(1), [floor(1)]
					if (tent.Owner != r || p.GetPtr() + 1 > p.Count)
					{
						SendUnlock(r);
						return;
					}
					byte invSlot = ResolveBagSlot(r, p.Unpack8());
					uint x = (p.GetPtr() + 4 <= p.Count) ? p.Unpack32() : 35u;
					uint y = (p.GetPtr() + 4 <= p.Count) ? p.Unpack32() : 42u;
					uint z = (p.GetPtr() + 4 <= p.Count) ? p.Unpack32() : 1u;
					byte rot = (p.GetPtr() + 1 <= p.Count) ? p.Unpack8() : (byte)0;
					byte floor = (p.GetPtr() + 1 <= p.Count) ? p.Unpack8() : (byte)0;
					if (invSlot < 1 || invSlot > 50 || x > ushort.MaxValue || y > ushort.MaxValue || z > ushort.MaxValue || floor > 1)
					{
						SendUnlock(r);
						return;
					}
					if (floor == 1 && !tent.Enlarged)
					{
						SendNotice(r, "[小屋] 尚未擴建二樓，無法擺放二樓家具");
						SendUnlock(r);
						return;
					}
					TentItem placed;
					if (tent.PlaceFurniture(r, invSlot, (ushort)x, (ushort)y, (ushort)z, rot, floor, out placed))
					{
						tent.Broadcast(tent.BuildFurnitureAddPacket(placed));
						MarkPlayerDirty(r);
					}
					else
					{
						SendUnlock(r);
					}
					break;
				}
				case 2:
				{
					// C->S 62, 2: Pick up floor furniture: slotIdx(2)
					if (tent.Owner != r || p.GetPtr() + 2 > p.Count)
					{
						SendUnlock(r);
						return;
					}
					ushort slotIdx = p.Unpack16();
					if (slotIdx == 0 || slotIdx > 130)
					{
						SendUnlock(r);
						return;
					}
					if (tent.HasChildren((byte)slotIdx))
					{
						SendNotice(r, "[小屋] 請先取下工作台上的工具再收納");
						SendUnlock(r);
						return;
					}
					if (tent.HasCabinetItems((byte)slotIdx))
					{
						SendNotice(r, "[小屋] 儲藏櫃內仍有物品，請先取出再收納");
						SendUnlock(r);
						return;
					}
					if (tent.PickupFurniture(r, (byte)slotIdx))
					{
						tent.Broadcast(tent.BuildFurnitureRemovePacket(slotIdx));
						MarkPlayerDirty(r);
					}
					else
					{
						SendUnlock(r);
					}
					break;
				}
				case 3:
				{
					// C->S 62, 3: Move/rotate floor furniture: slotIdx(2), X(4), Y(4), Z(4), rot(1), [floor(1)]
					if (tent.Owner != r || p.GetPtr() + 2 > p.Count)
					{
						SendUnlock(r);
						return;
					}
					ushort slotIdx = p.Unpack16();
					if (slotIdx == 0 || slotIdx > 130)
					{
						SendUnlock(r);
						return;
					}
					uint x = (p.GetPtr() + 4 <= p.Count) ? p.Unpack32() : 35u;
					uint y = (p.GetPtr() + 4 <= p.Count) ? p.Unpack32() : 42u;
					uint z = (p.GetPtr() + 4 <= p.Count) ? p.Unpack32() : 1u;
					byte rot = (p.GetPtr() + 1 <= p.Count) ? p.Unpack8() : (byte)0;
					byte floor = (p.GetPtr() + 1 <= p.Count) ? p.Unpack8() : (byte)255;
					if (x > ushort.MaxValue || y > ushort.MaxValue || z > ushort.MaxValue || (floor > 1 && floor != 255))
					{
						SendUnlock(r);
						return;
					}
					if (floor == 1 && !tent.Enlarged)
					{
						SendNotice(r, "[小屋] 尚未擴建二樓，無法移動家具至二樓");
						SendUnlock(r);
						return;
					}
					if (tent.MoveFurniture((byte)slotIdx, (ushort)x, (ushort)y, (ushort)z, rot, floor))
					{
						TentItem ti = tent.GetFurnitureByIndex((byte)slotIdx);
						if (ti != null)
						{
							tent.Broadcast(tent.BuildFurnitureMovePacket(ti));
						}
					}
					else
					{
						SendUnlock(r);
					}
					break;
				}
				case 4:
				{
					// C->S 62, 4: Mount tool from bag onto parent furniture: invSlot(1), parentSlot(2)
					if (tent.Owner != r || p.GetPtr() + 3 > p.Count)
					{
						SendUnlock(r);
						return;
					}
					byte invSlot = ResolveBagSlot(r, p.Unpack8());
					ushort parentSlot = p.Unpack16();
					if (invSlot < 1 || invSlot > 50 || parentSlot == 0 || parentSlot > 130)
					{
						SendUnlock(r);
						return;
					}
					TentItem parent = tent.GetFurnitureByIndex((byte)parentSlot);
					if (parent != null && parent.floor == 1 && !tent.Enlarged)
					{
						SendNotice(r, "[小屋] 尚未擴建二樓，無法於二樓工作台掛載工具");
						SendUnlock(r);
						return;
					}
					TentItem child;
					if (tent.AttachTool(r, invSlot, (byte)parentSlot, out child))
					{
						tent.Broadcast(tent.BuildToolAttachPacket(child));
						MarkPlayerDirty(r);
					}
					else
					{
						SendNotice(r, "[工作台] 無法放置此工具（工作台空間已滿或無效）");
						SendUnlock(r);
					}
					break;
				}
				case 5:
				{
					// C->S 62, 5: Recycle/trash item into recycling bin: invSlot(1), qty(1), furnSlot(2)
					if (tent.Owner != r || p.GetPtr() + 4 > p.Count)
					{
						SendUnlock(r);
						return;
					}
					byte invSlot = p.Unpack8();
					byte qty = p.Unpack8();
					ushort furnSlot = p.Unpack16();
					if (furnSlot == 0 || furnSlot > 130 || invSlot < 1 || invSlot > 50 || qty == 0 || r.Inv == null)
					{
						SendUnlock(r);
						return;
					}
					TentItem target = tent.GetFurnitureByIndex((byte)furnSlot);
					if (target == null || !IsRecycleBinFurniture(target.ItemID))
					{
						SendUnlock(r);
						return;
					}
					if (target.floor == 1 && !tent.Enlarged)
					{
						SendNotice(r, "[小屋] 尚未擴建二樓，無法使用二樓資源回收桶");
						SendUnlock(r);
						return;
					}
					invSlot = ResolveBagSlot(r, invSlot);
					if (invSlot < 1 || invSlot > 50)
					{
						SendUnlock(r);
						return;
					}
					InvItem item = r.Inv[invSlot];
					if (item == null || item.ItemID == 0 || item.Ammt == 0)
					{
						SendUnlock(r);
						return;
					}
					if (item.isLocked || item.Type == eItemType.Tent)
					{
						SendNotice(r, "[資源回收桶] 此物品無法回收");
						SendUnlock(r);
						return;
					}
					byte safeQty = (qty > item.Ammt) ? item.Ammt : qty;
					ushort recycledId = item.ItemID;
					ItemPriceInfo recycledInfo = ItemDatLoader.Get(recycledId);
					int itemRank = (recycledInfo != null && recycledInfo.Rank > 0) ? (int)recycledInfo.Rank : 1;
					string recycledName = (recycledInfo != null && !string.IsNullOrEmpty(recycledInfo.Name))
						? recycledInfo.Name
						: (!string.IsNullOrEmpty(item.Name) ? item.Name : ("#" + recycledId));
					InvItem removed = r.Inv.RemoveItem(invSlot, safeQty, true);
					if (removed != null && removed.ItemID > 0)
					{
						long rawGold = (long)itemRank * (long)safeQty * 5L;
						int goldReward = (rawGold < 1L) ? 1 : ((rawGold > 50000L) ? 50000 : (int)rawGold);
						bool goldAdded = r.AddGold(goldReward);
						if (goldAdded)
						{
							r.SendGold();
						}
						ushort bonusMatId = 0;
						string bonusMatName = "";
						int roll;
						lock (_recycleRngLock)
						{
							roll = _recycleRng.Next(100);
						}
						if (roll < 30 && RecycleBonusMaterials.Length > 0)
						{
							int matIdx;
							lock (_recycleRngLock)
							{
								matIdx = _recycleRng.Next(RecycleBonusMaterials.Length);
							}
							ushort candidateMat = RecycleBonusMaterials[matIdx];
							try
							{
								if (r.Inv.AddItem(candidateMat, 1) > 0)
								{
									bonusMatId = candidateMat;
									ItemPriceInfo matInfo = ItemDatLoader.Get(candidateMat);
									bonusMatName = (matInfo != null && !string.IsNullOrEmpty(matInfo.Name))
										? matInfo.Name
										: ("#" + candidateMat);
								}
							}
							catch
							{
							}
						}
						if (bonusMatId != 0)
						{
							SendNotice(r, string.Format("[資源回收桶] 已回收 {0} x{1}，獲得 {2} 金幣並額外回收素材「{3}」x1！",
								recycledName, safeQty, goldAdded ? goldReward : 0, bonusMatName));
						}
						else
						{
							SendNotice(r, string.Format("[資源回收桶] 已回收 {0} x{1}，獲得 {2} 金幣！",
								recycledName, safeQty, goldAdded ? goldReward : 0));
						}
						MarkPlayerDirty(r);
						SendUnlock(r);
					}
					else
					{
						SendUnlock(r);
					}
					break;
				}
				case 6:
				{
					// C->S 62, 6: Detach child tool from parent furniture: childSlot(2), parentSlot(2)
					if (tent.Owner != r || p.GetPtr() + 4 > p.Count)
					{
						SendUnlock(r);
						return;
					}
					ushort childSlot = p.Unpack16();
					ushort parentSlot = p.Unpack16();
					if (childSlot == 0 || childSlot > 130 || parentSlot > 130)
					{
						SendUnlock(r);
						return;
					}
					ushort detachedId;
					if (tent.DetachTool(r, (byte)childSlot, (byte)parentSlot, out detachedId))
					{
						tent.Broadcast(tent.BuildFurnitureRemovePacket(childSlot));
						tent.Broadcast(tent.BuildFurnitureListPacket());
						tent.BroadcastAttachedTools();
						MarkPlayerDirty(r);
					}
					else
					{
						SendUnlock(r);
					}
					break;
				}
				case 7:
				{
					if (p.GetPtr() + 5 <= p.Count)
					{
						// C->S 62, 7: Deposit item from bag into independent storage cabinet: invSlot(1), cabSlot(1), qty(1), furnSlot(2)
						if (tent.Owner != r || r.Inv == null)
						{
							SendUnlock(r);
							return;
						}
						byte invSlot = p.Unpack8();
						byte cabSlot = p.Unpack8();
						byte qty = p.Unpack8();
						ushort furnSlot = p.Unpack16();
						if (furnSlot == 0 || furnSlot > 130 || invSlot < 1 || invSlot > 50 || cabSlot > Tent.CabinetSlotCount || qty == 0)
						{
							SendUnlock(r);
							return;
						}
						TentItem target = tent.GetFurnitureByIndex((byte)furnSlot);
						if (target == null || target.ItemID == 0 || !IsStorageFurniture(target.ItemID))
						{
							SendUnlock(r);
							return;
						}
						if (target.floor == 1 && !tent.Enlarged)
						{
							SendNotice(r, "[小屋] 尚未擴建二樓，無法使用二樓儲藏櫃");
							SendUnlock(r);
							return;
						}
						invSlot = ResolveBagSlot(r, invSlot);
						if (invSlot < 1 || invSlot > 50)
						{
							SendUnlock(r);
							return;
						}
						InvItem bagItem = r.Inv[invSlot];
						if (bagItem == null || bagItem.ItemID == 0 || bagItem.Ammt == 0 || bagItem.isLocked || bagItem.Type == eItemType.Tent)
						{
							SendUnlock(r);
							return;
						}
						byte actualCabSlot;
						InvItem stored;
						if (tent.DepositToCabinet(r, (byte)furnSlot, invSlot, cabSlot, qty, out actualCabSlot, out stored))
						{
							r.Send(tent.BuildCabinetSetSlotPacket(actualCabSlot, stored));
							MarkPlayerDirty(r);
						}
						else
						{
							SendUnlock(r);
						}
						break;
					}
					// Legacy short C->S 62, 7: Functional furniture interaction (bed rest / storage open / recycle prompt)
					ushort legacyFurnSlot = 0;
					if (p.GetPtr() + 2 <= p.Count)
					{
						legacyFurnSlot = p.Unpack16();
					}
					else if (p.GetPtr() + 1 <= p.Count)
					{
						legacyFurnSlot = p.Unpack8();
					}
					HandleFurnitureInteraction(r, tent, legacyFurnSlot);
					break;
				}
				case 8:
				{
					if (p.GetPtr() + 5 <= p.Count)
					{
						// C->S 62, 8: Move/swap item within independent storage cabinet: fromCabSlot(1), toCabSlot(1), qty(1), furnSlot(2)
						if (tent.Owner != r)
						{
							SendUnlock(r);
							return;
						}
						byte fromCabSlot = p.Unpack8();
						byte toCabSlot = p.Unpack8();
						byte qty = p.Unpack8();
						ushort furnSlot = p.Unpack16();
						if (furnSlot == 0 || furnSlot > 130 || fromCabSlot < 1 || fromCabSlot > Tent.CabinetSlotCount || toCabSlot < 1 || toCabSlot > Tent.CabinetSlotCount || qty == 0)
						{
							SendUnlock(r);
							return;
						}
						TentItem target = tent.GetFurnitureByIndex((byte)furnSlot);
						if (target == null || target.ItemID == 0 || !IsStorageFurniture(target.ItemID))
						{
							SendUnlock(r);
							return;
						}
						if (target.floor == 1 && !tent.Enlarged)
						{
							SendNotice(r, "[小屋] 尚未擴建二樓，無法使用二樓儲藏櫃");
							SendUnlock(r);
							return;
						}
						if (tent.MoveInCabinet((byte)furnSlot, fromCabSlot, toCabSlot, qty))
						{
							r.Send(tent.BuildCabinetListPacket((byte)furnSlot));
							MarkPlayerDirty(r);
						}
						else
						{
							SendUnlock(r);
						}
						break;
					}
					// Legacy short C->S 62, 8: End furniture interaction / stand up from rest furniture
					if (p.GetPtr() + 2 <= p.Count)
					{
						ushort furnSlot = p.Unpack16();
						if (furnSlot > 0 && furnSlot <= 130)
						{
							TentItem furn = tent.GetFurnitureByIndex((byte)furnSlot);
							if (furn != null && (furn.floor == 0 || tent.Enlarged) && IsRestFurniture(furn.ItemID))
							{
								PetData act = r.GetActivePet();
								bool playerNeedsHeal = (r.CurHP < r.FullHP || r.CurSP < r.FullSP);
								bool petNeedsHeal = (act != null && (act.CurHP < act.FullHP || act.CurSP < act.FullSP));
								if (playerNeedsHeal || petNeedsHeal)
								{
									r.FillHP();
									r.FillSP();
									r.Send8_1(false);
									if (act != null)
									{
										act.CurHP = act.FullHP;
										act.CurSP = act.FullSP;
										r.SendPetAllStats(act);
									}
									SendNotice(r, "[小屋] 休息完畢，體力與魔力已完全恢復");
									MarkPlayerDirty(r);
								}
							}
						}
					}
					SendUnlock(r);
					break;
				}
				case 9:
				{
					if (p.GetPtr() + 5 <= p.Count)
					{
						// C->S 62, 9: Withdraw item from independent storage cabinet to bag: cabSlot(1), invSlot(1), qty(1), furnSlot(2)
						if (tent.Owner != r || r.Inv == null)
						{
							SendUnlock(r);
							return;
						}
						byte cabSlot = p.Unpack8();
						byte invSlot = p.Unpack8();
						byte qty = p.Unpack8();
						ushort furnSlot = p.Unpack16();
						if (furnSlot == 0 || furnSlot > 130 || cabSlot < 1 || cabSlot > Tent.CabinetSlotCount || invSlot > 50 || qty == 0)
						{
							SendUnlock(r);
							return;
						}
						TentItem target = tent.GetFurnitureByIndex((byte)furnSlot);
						if (target == null || target.ItemID == 0 || !IsStorageFurniture(target.ItemID))
						{
							SendUnlock(r);
							return;
						}
						if (target.floor == 1 && !tent.Enlarged)
						{
							SendNotice(r, "[小屋] 尚未擴建二樓，無法使用二樓儲藏櫃");
							SendUnlock(r);
							return;
						}
						byte actualInvSlot;
						InvItem moved;
						if (tent.WithdrawFromCabinet(r, (byte)furnSlot, cabSlot, invSlot, qty, out actualInvSlot, out moved))
						{
							r.Send(tent.BuildCabinetRemoveSlotPacket(cabSlot, moved.Ammt));
							MarkPlayerDirty(r);
						}
						else
						{
							SendUnlock(r);
						}
						break;
					}
					// Legacy short C->S 62, 9: Functional furniture interaction (bed rest / shared storage open / recycle prompt)
					ushort legacyFurnSlot = 0;
					if (p.GetPtr() + 2 <= p.Count)
					{
						legacyFurnSlot = p.Unpack16();
					}
					else if (p.GetPtr() + 1 <= p.Count)
					{
						legacyFurnSlot = p.Unpack8();
					}
					HandleFurnitureInteraction(r, tent, legacyFurnSlot);
					break;
				}
				case 12:
				{
					// C->S 62, 12: Open/list independent storage cabinet -> S->C 62, 7
					if (tent.Owner != r)
					{
						SendUnlock(r);
						return;
					}
					ushort furnSlot = 0;
					if (p.GetPtr() + 6 <= p.Count)
					{
						p.Unpack32();
						furnSlot = p.Unpack16();
					}
					else if (p.GetPtr() + 2 <= p.Count)
					{
						furnSlot = p.Unpack16();
					}
					else if (p.GetPtr() + 1 <= p.Count)
					{
						furnSlot = p.Unpack8();
					}
					if (furnSlot == 0 || furnSlot > 130)
					{
						SendUnlock(r);
						return;
					}
					TentItem target = tent.GetFurnitureByIndex((byte)furnSlot);
					if (target == null || target.ItemID == 0 || !IsStorageFurniture(target.ItemID))
					{
						SendUnlock(r);
						return;
					}
					if (target.floor == 1 && !tent.Enlarged)
					{
						SendNotice(r, "[小屋] 尚未擴建二樓，無法使用二樓儲藏櫃");
						SendUnlock(r);
						return;
					}
					r.Send(tent.BuildCabinetListPacket((byte)furnSlot));
					if (target.ItemID == 39030)
					{
						r.Send(Tools.FromFormat("bb", 62, 50));
					}
					break;
				}
				case 14:
				{
					if (tent.Owner != r || p.GetPtr() + 2 > p.Count)
					{
						SendUnlock(r);
						return;
					}
					ushort color = p.Unpack16();
					if (color == 0)
					{
						SendUnlock(r);
						return;
					}
					tent.SetFloorColor(color);
					break;
				}
				case 15:
				{
					if (tent.Owner != r || p.GetPtr() + 2 > p.Count)
					{
						SendUnlock(r);
						return;
					}
					ushort color = p.Unpack16();
					if (color == 0)
					{
						SendUnlock(r);
						return;
					}
					tent.SetWallColor(color);
					break;
				}
				case 19:
				{
					// C->S 62, 19: Set 2F floor color (requires Enlarged)
					if (tent.Owner != r || p.GetPtr() + 2 > p.Count)
					{
						SendUnlock(r);
						return;
					}
					ushort color = p.Unpack16();
					if (!tent.SetFloor2Color(color))
					{
						if (!tent.Enlarged)
						{
							SendNotice(r, "[小屋] 尚未擴建二樓，無法更換二樓地板");
						}
						SendUnlock(r);
					}
					break;
				}
				case 20:
				{
					// C->S 62, 20: Set 2F wall color (requires Enlarged)
					if (tent.Owner != r || p.GetPtr() + 2 > p.Count)
					{
						SendUnlock(r);
						return;
					}
					ushort color = p.Unpack16();
					if (!tent.SetWall2Color(color))
					{
						if (!tent.Enlarged)
						{
							SendNotice(r, "[小屋] 尚未擴建二樓，無法更換二樓壁紙");
						}
						SendUnlock(r);
					}
					break;
				}
				case 41:
				{
					// C->S 62, 41 (0x29): Deposit item into 小櫥櫃(39018)/大櫥櫃(39019): furnSlot(2 LE), invSlot(1), subSlot(1)
					if (tent.Owner != r || r.Inv == null || p.GetPtr() + 4 > p.Count)
					{
						SendUnlock(r);
						return;
					}
					ushort furnSlot = p.Unpack16();
					byte invSlot = p.Unpack8();
					byte subSlot = p.Unpack8();
					if (furnSlot == 0 || furnSlot > 130 || invSlot < 1 || invSlot > 50)
					{
						SendUnlock(r);
						return;
					}
					TentItem target = tent.GetFurnitureByIndex((byte)furnSlot);
					byte maxSlots = (target != null) ? Tent.GetWardrobeSlotCount(target.ItemID) : (byte)0;
					if (target == null || maxSlots == 0 || subSlot > maxSlots)
					{
						SendUnlock(r);
						return;
					}
					if (target.floor == 1 && !tent.Enlarged)
					{
						SendNotice(r, "[小屋] 尚未擴建二樓，無法使用二樓櫥櫃");
						SendUnlock(r);
						return;
					}
					byte actualSub;
					byte globalIdx;
					InvItem stored;
					if (tent.DepositToWardrobe(r, (byte)furnSlot, invSlot, subSlot, out actualSub, out globalIdx, out stored))
					{
						r.Send(tent.BuildWardrobeAddPacket(furnSlot, actualSub, globalIdx, stored));
						MarkPlayerDirty(r);
					}
					else
					{
						SendUnlock(r);
					}
					break;
				}
				case 42:
				{
					// C->S 62, 42 (0x2A): Withdraw item from 小櫥櫃(39018)/大櫥櫃(39019): furnSlot(2 LE), subSlot(1)
					if (tent.Owner != r || r.Inv == null || p.GetPtr() + 3 > p.Count)
					{
						SendUnlock(r);
						return;
					}
					ushort furnSlot = p.Unpack16();
					byte subSlot = p.Unpack8();
					if (furnSlot == 0 || furnSlot > 130 || subSlot < 1)
					{
						SendUnlock(r);
						return;
					}
					TentItem target = tent.GetFurnitureByIndex((byte)furnSlot);
					byte maxSlots = (target != null) ? Tent.GetWardrobeSlotCount(target.ItemID) : (byte)0;
					if (target == null || maxSlots == 0 || subSlot > maxSlots)
					{
						SendUnlock(r);
						return;
					}
					if (target.floor == 1 && !tent.Enlarged)
					{
						SendNotice(r, "[小屋] 尚未擴建二樓，無法使用二樓櫥櫃");
						SendUnlock(r);
						return;
					}
					byte globalIdx;
					InvItem moved;
					if (tent.WithdrawFromWardrobe(r, (byte)furnSlot, subSlot, out globalIdx, out moved))
					{
						r.Send(tent.BuildWardrobeRemovePacket(furnSlot, subSlot, globalIdx));
						MarkPlayerDirty(r);
					}
					else
					{
						SendNotice(r, "[小屋] 背包空間不足或櫥櫃格位為空，無法取出物品");
						SendUnlock(r);
					}
					break;
				}
				case 52:
				{
					// C->S 62, 52 (0x34): Specialized typed cabinets (藥水收納櫃/材料櫃/醫藥箱/書櫃/Type5)
					// Deposit (sub2=1,3,5,7,9): sub2(1), furnSlot(1), cabSlot(1), invSlot(1) -> S->C 62,57,sub2,cabSlot,itemId(2),qty(1)
					// Withdraw (sub2=2,4,6,8,10): sub2(1), furnSlot(1), cabSlot(1) -> S->C 62,57,sub2,cabSlot
					if (tent.Owner != r || r.Inv == null || p.GetPtr() + 3 > p.Count)
					{
						SendUnlock(r);
						return;
					}
					byte sub2 = p.Unpack8();
					if (sub2 < 1 || sub2 > 10)
					{
						SendUnlock(r);
						return;
					}
					byte specType = (byte)((sub2 + 1) / 2);
					bool isDeposit = ((sub2 % 2) == 1);
					byte maxSlots = Tent.GetSpecialCabinetSlotCount(specType);
					byte furnSlot = p.Unpack8();
					byte cabSlot = p.Unpack8();
					if (furnSlot == 0 || furnSlot > 130 || cabSlot < 1 || cabSlot > maxSlots)
					{
						SendUnlock(r);
						return;
					}
					TentItem target = tent.GetFurnitureByIndex(furnSlot);
					if (target == null || target.ItemID == 0)
					{
						SendUnlock(r);
						return;
					}
					if (target.floor == 1 && !tent.Enlarged)
					{
						SendNotice(r, "[小屋] 尚未擴建二樓，無法使用二樓置物櫃");
						SendUnlock(r);
						return;
					}
					if (isDeposit)
					{
						if (p.GetPtr() + 1 > p.Count)
						{
							SendUnlock(r);
							return;
						}
						byte invSlot = p.Unpack8();
						if (invSlot < 1 || invSlot > 50)
						{
							SendUnlock(r);
							return;
						}
						InvItem stored;
						if (tent.DepositToSpecialCabinet(r, specType, cabSlot, invSlot, out stored))
						{
							r.Send(tent.BuildSpecialCabinetAddPacket(sub2, cabSlot, stored.ItemID, stored.Ammt));
							MarkPlayerDirty(r);
						}
						else
						{
							SendUnlock(r);
						}
					}
					else
					{
						InvItem moved;
						if (tent.WithdrawFromSpecialCabinet(r, specType, cabSlot, out moved))
						{
							r.Send(tent.BuildSpecialCabinetRemovePacket(sub2, cabSlot));
							MarkPlayerDirty(r);
						}
						else
						{
							SendNotice(r, "[小屋] 背包空間不足或櫃位為空，無法取出物品");
							SendUnlock(r);
						}
					}
					break;
				}
				default:
				{
					PacketTrace.Unhandled(r, p, "AC62 switch has no case for this sub");
					SendUnlock(r);
					break;
				}
				}
			}
			catch
			{
				SendUnlock(r);
			}
		}
	}
}
