using System;
using System.Collections.Generic;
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

		private static void SendBagUnlock(Player p)
		{
			if (p == null) return;
			try
			{
				p.Send(Tools.FromFormat("bb", 23, 15));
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

		private static bool IsFloorTileItem(ushort itemId)
		{
			if (itemId < 39000 || itemId > 39999) return false;
			if (itemId == 39062) return true;
			ItemPriceInfo info = ItemDatLoader.Get(itemId);
			if (info != null && !string.IsNullOrEmpty(info.Name))
			{
				return info.Name.IndexOf("地磚", StringComparison.Ordinal) >= 0
					|| info.Name.IndexOf("地板", StringComparison.Ordinal) >= 0;
			}
			return false;
		}

		private static bool IsWallpaperItem(ushort itemId)
		{
			if (itemId < 39000 || itemId > 39999) return false;
			if (itemId == 39064) return true;
			ItemPriceInfo info = ItemDatLoader.Get(itemId);
			if (info != null && !string.IsNullOrEmpty(info.Name))
			{
				return info.Name.IndexOf("壁紙", StringComparison.Ordinal) >= 0;
			}
			return false;
		}

		private static bool IsElevatorOrStairsFurniture(ushort itemId)
		{
			if (itemId == 39014 || itemId == 39031 || itemId == 39482 || itemId == 39631 || itemId == 39762)
			{
				return true;
			}
			ItemPriceInfo info = ItemDatLoader.Get(itemId);
			if (info != null && !string.IsNullOrEmpty(info.Name))
			{
				return info.Name.IndexOf("電梯", StringComparison.Ordinal) >= 0
					|| info.Name.IndexOf("樓梯", StringComparison.Ordinal) >= 0;
			}
			return false;
		}

		private static bool IsScenicDoorFurniture(ushort itemId)
		{
			return itemId == 39107 || itemId == 39108 || itemId == 39111;
		}

		internal static void HandleFurnitureInteraction(Player r, Tent tent, ushort furnSlot)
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
			bool isBagSub = false;
			try
			{
				if (p.GetPtr() + 1 > p.Count)
				{
					SendUnlock(r);
					return;
				}
				byte sub = p.Unpack8();
				isBagSub = (sub == 34 || sub == 50);
				if (r.IsInActiveBattle() || r.IsInActiveTrade() || (r.CharID > 0 && (BattleManager.IsInBattle(r.CharID) || TradeManager.IsInTrade(r.CharID))))
				{
					if (isBagSub)
					{
						SendBagUnlock(r);
					}
					SendUnlock(r);
					return;
				}
				Tent tent = (r.CurMap as Tent) ?? r.Tent;
				if (tent == null && !isBagSub)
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
					if (tent.HasPetFurniturePets((byte)slotIdx))
					{
						SendNotice(r, "[小屋] 家具內仍有夥伴，請先領出再收納");
						SendUnlock(r);
						return;
					}
					bool hadDisplay = (tent.GetDisplayPlatformGarageSlot((byte)slotIdx) > 0);
					if (tent.PickupFurniture(r, (byte)slotIdx))
					{
						if (hadDisplay)
						{
							tent.Broadcast(tent.BuildDisplayPlatformPacket(r.CharID, 0u, slotIdx, 0));
						}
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
				case 10:
				{
					// C->S 62, 10: Drag floor tile / wooden floor from bag to apply in tent: bagSlot(1)
					if (tent.Owner != r || r.Inv == null || p.GetPtr() + 1 > p.Count)
					{
						SendUnlock(r);
						return;
					}
					byte bagSlot = ResolveBagSlot(r, p.Unpack8());
					if (bagSlot < 1 || bagSlot > 50)
					{
						SendUnlock(r);
						return;
					}
					InvItem bagItem = r.Inv[bagSlot];
					if (bagItem == null || bagItem.ItemID == 0 || bagItem.Ammt == 0 || !IsFloorTileItem(bagItem.ItemID))
					{
						SendNotice(r, "[小屋] 請拖曳有效的地磚或地板道具來更換地板樣式");
						SendUnlock(r);
						return;
					}
					ushort itemId = bagItem.ItemID;
					InvItem removed = r.Inv.RemoveItem(bagSlot, 1, true);
					if (removed == null || removed.ItemID == 0)
					{
						SendUnlock(r);
						return;
					}
					if (tent.Enlarged && tent.GetPlayerFloor(r) == 1)
					{
						tent.SetFloor2Color(itemId);
					}
					else
					{
						tent.SetFloorColor(itemId);
					}
					MarkPlayerDirty(r);
					ItemPriceInfo tileInfo = ItemDatLoader.Get(itemId);
					string tileName = (tileInfo != null && !string.IsNullOrEmpty(tileInfo.Name)) ? tileInfo.Name : ("#" + itemId);
					SendNotice(r, string.Format("[小屋] 已更換地板為「{0}」", tileName));
					SendUnlock(r);
					break;
				}
				case 11:
				{
					// C->S 62, 11: Drag wallpaper from bag to apply in tent: bagSlot(1)
					if (tent.Owner != r || r.Inv == null || p.GetPtr() + 1 > p.Count)
					{
						SendUnlock(r);
						return;
					}
					byte bagSlot = ResolveBagSlot(r, p.Unpack8());
					if (bagSlot < 1 || bagSlot > 50)
					{
						SendUnlock(r);
						return;
					}
					InvItem bagItem = r.Inv[bagSlot];
					if (bagItem == null || bagItem.ItemID == 0 || bagItem.Ammt == 0 || !IsWallpaperItem(bagItem.ItemID))
					{
						SendNotice(r, "[小屋] 請拖曳有效的壁紙道具來更換牆壁樣式");
						SendUnlock(r);
						return;
					}
					ushort itemId = bagItem.ItemID;
					InvItem removed = r.Inv.RemoveItem(bagSlot, 1, true);
					if (removed == null || removed.ItemID == 0)
					{
						SendUnlock(r);
						return;
					}
					if (tent.Enlarged && tent.GetPlayerFloor(r) == 1)
					{
						tent.SetWall2Color(itemId);
					}
					else
					{
						tent.SetWallColor(itemId);
					}
					MarkPlayerDirty(r);
					ItemPriceInfo wallInfo = ItemDatLoader.Get(itemId);
					string wallName = (wallInfo != null && !string.IsNullOrEmpty(wallInfo.Name)) ? wallInfo.Name : ("#" + itemId);
					SendNotice(r, string.Format("[小屋] 已更換壁紙為「{0}」", wallName));
					SendUnlock(r);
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
					// C->S 62, 14: Click elevator/stairs/scenic door furnSlot(2 LE, 1..130); legacy >= 39000 sets FloorColor
					if (p.GetPtr() + 2 > p.Count)
					{
						SendUnlock(r);
						return;
					}
					ushort val = p.Unpack16();
					if (val >= 1 && val <= 130)
					{
						if (r.CurMap != tent && tent.Owner != r)
						{
							SendUnlock(r);
							return;
						}
						TentItem furn = tent.GetFurnitureByIndex((byte)val);
						if (furn == null || furn.ItemID == 0)
						{
							SendUnlock(r);
							return;
						}
						if (IsElevatorOrStairsFurniture(furn.ItemID))
						{
							if (!tent.Enlarged)
							{
								SendNotice(r, "[小屋] 尚未擴建二樓，請先使用「空間契約」擴充帳篷空間");
								SendUnlock(r);
							}
							else
							{
								byte curFloor = tent.GetPlayerFloor(r);
								if (furn.floor != curFloor)
								{
									// Stale/duplicate AC 62,14 click from previous floor (client double-fires before AC 12 reload completes)
									SendUnlock(r);
									break;
								}
								byte nextFloor = (furn.floor == 0) ? (byte)1 : (byte)0;
								if (tent.SwitchFloor(r, nextFloor))
								{
									SendNotice(r, nextFloor == 1 ? "[小屋] 已移動至二樓空間" : "[小屋] 已返回一樓空間");
								}
								else
								{
									SendUnlock(r);
								}
							}
							break;
						}
						else if (IsScenicDoorFurniture(furn.ItemID))
						{
							if (furn.floor != tent.GetPlayerFloor(r))
							{
								SendUnlock(r);
								break;
							}
							ItemPriceInfo doorInfo = ItemDatLoader.Get(furn.ItemID);
							string doorName = (doorInfo != null && !string.IsNullOrEmpty(doorInfo.Name)) ? doorInfo.Name : "風景門";
							SendNotice(r, string.Format("[小屋] 正在欣賞「{0}」的景緻", doorName));
						}
						SendUnlock(r);
						break;
					}
					if (val >= 39000)
					{
						if (tent.Owner != r)
						{
							SendUnlock(r);
							return;
						}
						tent.SetFloorColor(val);
						break;
					}
					SendUnlock(r);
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
					else
					{
						MarkPlayerDirty(r);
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
					else
					{
						MarkPlayerDirty(r);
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
				case 43:
				{
					// C->S 62, 43 (0x2B): Deposit companion into pet furniture: furnSlot(2 LE), petSlot(1, 1..4)
					if (tent.Owner != r || p.GetPtr() + 3 > p.Count)
					{
						SendUnlock(r);
						return;
					}
					ushort furnSlot = p.Unpack16();
					byte petSlot = p.Unpack8();
					if (furnSlot == 0 || furnSlot > 130 || petSlot < 1 || petSlot > 4)
					{
						SendUnlock(r);
						return;
					}
					TentItem target = tent.GetFurnitureByIndex((byte)furnSlot);
					byte maxSlots = (target != null) ? Tent.GetPetFurnitureSlotCount(target.ItemID) : (byte)0;
					if (target == null || maxSlots == 0)
					{
						SendUnlock(r);
						return;
					}
					if (target.floor == 1 && !tent.Enlarged)
					{
						SendNotice(r, "[小屋] 尚未擴建二樓，無法使用二樓寵物家具");
						SendUnlock(r);
						return;
					}
					PetData pet = r.GetPet(petSlot);
					if (pet == null || pet.NpcID == 0)
					{
						SendUnlock(r);
						return;
					}
					if (!tent.CanDepositPetToFurniture((byte)furnSlot))
					{
						SendNotice(r, "[小屋] 寵物家具或小屋夥伴欄位已滿，無法放入夥伴");
						SendUnlock(r);
						return;
					}
					if (r.MountedPetSlot == petSlot)
					{
						r.DismountPet(true);
					}
					if (r.ActivePetSlot == petSlot)
					{
						r.SetActivePet(0, true);
					}
					if (!r.RemovePet(petSlot, true))
					{
						SendUnlock(r);
						return;
					}
					byte actualSub;
					byte globalIdx;
					if (tent.DepositPetToFurniture((byte)furnSlot, pet, out actualSub, out globalIdx))
					{
						r.Send(tent.BuildPetFurnitureAddPacket(furnSlot, actualSub, globalIdx, pet));
						MarkPlayerDirty(r);
					}
					else
					{
						r.AddPet(pet, true);
						r.SendPetAllStats(pet);
						r.SendPetEquipList(pet);
						r.SendPetSkills(pet);
						SendNotice(r, "[小屋] 寵物家具或小屋夥伴欄位已滿，無法放入夥伴");
						SendUnlock(r);
					}
					break;
				}
				case 44:
				{
					// C->S 62, 44 (0x2C): Withdraw companion from pet furniture: furnSlot(2 LE), subSlot(1)
					if (tent.Owner != r || p.GetPtr() + 3 > p.Count)
					{
						SendUnlock(r);
						return;
					}
					ushort furnSlot = p.Unpack16();
					byte subSlot = p.Unpack8();
					if (furnSlot == 0 || furnSlot > 130 || subSlot < 1 || subSlot > 4)
					{
						SendUnlock(r);
						return;
					}
					TentItem target = tent.GetFurnitureByIndex((byte)furnSlot);
					byte maxSlots = (target != null) ? Tent.GetPetFurnitureSlotCount(target.ItemID) : (byte)0;
					if (target == null || maxSlots == 0 || subSlot > maxSlots)
					{
						SendUnlock(r);
						return;
					}
					if (target.floor == 1 && !tent.Enlarged)
					{
						SendNotice(r, "[小屋] 尚未擴建二樓，無法使用二樓寵物家具");
						SendUnlock(r);
						return;
					}
					if (r.FreePetSlots <= 0)
					{
						SendNotice(r, "[小屋] 身上夥伴欄位已滿，無法領出夥伴");
						SendUnlock(r);
						return;
					}
					byte globalIdx;
					PetData pet;
					if (!tent.WithdrawPetFromFurniture((byte)furnSlot, subSlot, out globalIdx, out pet) || pet == null)
					{
						SendUnlock(r);
						return;
					}
					int savedHp = pet.CurHP;
					pet.IsActive = false;
					if (global::System.cGlobal.ItemDatManager != null)
					{
						pet.RecalcEquipBonuses(global::System.cGlobal.ItemDatManager);
					}
					if (!r.AddPet(pet, false))
					{
						tent.RestorePetToFurniture((byte)furnSlot, subSlot, globalIdx, pet);
						SendNotice(r, "[小屋] 身上夥伴欄位已滿，無法領出夥伴");
						SendUnlock(r);
						return;
					}
					if (savedHp <= 0)
					{
						pet.CurHP = 0;
						r.SavePetsNow();
					}
					// Must emit S->C AC 15,1 before AC 62,44 so client RE_00815228 sets pet+0xb0=1, +0x21bc and player+0x1efe++.
					r.SendPetAdd(pet);
					r.Send(tent.BuildPetFurnitureRemovePacket(furnSlot, subSlot, globalIdx, pet.Slot));
					r.SendPetAllStats(pet);
					r.SendPetEquipList(pet);
					r.SendPetSkills(pet);
					MarkPlayerDirty(r);
					break;
				}
				case 47:
				{
					// C->S 62, 47 (0x2F): Deposit vehicle into Garage (39069): furnSlot(2 LE), invSlot(1), subSlot(1)
					if (tent.Owner != r || r.Inv == null || p.GetPtr() + 4 > p.Count)
					{
						SendUnlock(r);
						return;
					}
					ushort furnSlot = p.Unpack16();
					byte invSlot = p.Unpack8();
					byte subSlot = p.Unpack8();
					if (furnSlot == 0 || furnSlot > 130 || invSlot < 1 || invSlot > 50 || subSlot > Tent.GarageSlotCount)
					{
						SendUnlock(r);
						return;
					}
					TentItem target = tent.GetFurnitureByIndex((byte)furnSlot);
					if (target == null || target.ItemID != Tent.GarageItemId)
					{
						SendUnlock(r);
						return;
					}
					if (target.floor == 1 && !tent.Enlarged)
					{
						SendNotice(r, "[小屋] 尚未擴建二樓，無法使用二樓車庫");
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
					if (r.ActiveVehicleId != 0)
					{
						ushort resolvedVeh = (Player.ResolveVehicleIdFunc != null) ? Player.ResolveVehicleIdFunc(bagItem.ItemID) : (ushort)0;
						if (resolvedVeh == 0)
						{
							resolvedVeh = TrafficDatLoader.ResolveVehicleId(bagItem.ItemID);
						}
						if (r.MatchesVehicleItem(invSlot, r.ActiveVehicleId) || bagItem.ItemID == r.ActiveVehicleId || (resolvedVeh != 0 && resolvedVeh == r.ActiveVehicleId))
						{
							SendNotice(r, "[車庫] 無法存入目前正在騎乘中的交通工具");
							SendUnlock(r);
							return;
						}
					}
					byte actualSub;
					InvItem stored;
					if (tent.DepositToGarage(r, (byte)furnSlot, invSlot, subSlot, out actualSub, out stored))
					{
						r.Send(tent.BuildGarageAddPacket(furnSlot, actualSub, actualSub, stored));
						MarkPlayerDirty(r);
					}
					else
					{
						SendUnlock(r);
					}
					break;
				}
				case 48:
				{
					// C->S 62, 48 (0x30): Withdraw vehicle from Garage (39069): furnSlot(2 LE), subSlot(1)
					if (tent.Owner != r || r.Inv == null || p.GetPtr() + 3 > p.Count)
					{
						SendUnlock(r);
						return;
					}
					ushort furnSlot = p.Unpack16();
					byte subSlot = p.Unpack8();
					if (furnSlot == 0 || furnSlot > 130 || subSlot < 1 || subSlot > Tent.GarageSlotCount)
					{
						SendUnlock(r);
						return;
					}
					TentItem target = tent.GetFurnitureByIndex((byte)furnSlot);
					if (target == null || target.ItemID != Tent.GarageItemId)
					{
						SendUnlock(r);
						return;
					}
					if (target.floor == 1 && !tent.Enlarged)
					{
						SendNotice(r, "[小屋] 尚未擴建二樓，無法使用二樓車庫");
						SendUnlock(r);
						return;
					}
					InvItem moved;
					List<byte> clearedDisplays;
					if (tent.WithdrawFromGarage(r, (byte)furnSlot, subSlot, out moved, out clearedDisplays))
					{
						for (int ci = 0; ci < clearedDisplays.Count; ci++)
						{
							tent.Broadcast(tent.BuildDisplayPlatformPacket(r.CharID, 0u, (ushort)clearedDisplays[ci], 0));
						}
						r.Send(tent.BuildGarageRemovePacket(furnSlot, subSlot, subSlot));
						MarkPlayerDirty(r);
					}
					else
					{
						SendNotice(r, "[車庫] 背包空間不足或車位為空，無法取出交通工具");
						SendUnlock(r);
					}
					break;
				}
				case 49:
				{
					// C->S 62, 49 (0x31): Set/clear display platform vehicle
					// 6B: displayFurnSlot(2 LE), garageSlot(4 LE) (1..4 or 0 to clear)
					// 10B: garageSlot(2 LE), 0(4 LE), 0(4 LE) (client auto-cancel on garage withdraw)
					if (tent.Owner != r)
					{
						SendUnlock(r);
						return;
					}
					int rem = p.Count - p.GetPtr();
					if (rem >= 10)
					{
						ushort gSlot = p.Unpack16();
						uint zero1 = p.Unpack32();
						uint zero2 = p.Unpack32();
						if (zero1 == 0u && zero2 == 0u && gSlot >= 1 && gSlot <= Tent.GarageSlotCount)
						{
							List<byte> cleared = tent.ClearDisplayByGarageSlot((byte)gSlot);
							for (int ci = 0; ci < cleared.Count; ci++)
							{
								tent.Broadcast(tent.BuildDisplayPlatformPacket(r.CharID, 0u, (ushort)cleared[ci], 0));
							}
							if (cleared.Count > 0)
							{
								MarkPlayerDirty(r);
							}
						}
						else
						{
							SendUnlock(r);
						}
					}
					else if (rem >= 6)
					{
						ushort displayFurnSlot = p.Unpack16();
						uint garageSlot = p.Unpack32();
						if (displayFurnSlot == 0 || displayFurnSlot > 130 || garageSlot > Tent.GarageSlotCount)
						{
							SendUnlock(r);
							return;
						}
						TentItem target = tent.GetFurnitureByIndex((byte)displayFurnSlot);
						if (target == null || target.ItemID != Tent.DisplayPlatformItemId)
						{
							SendUnlock(r);
							return;
						}
						if (target.floor == 1 && !tent.Enlarged)
						{
							SendNotice(r, "[小屋] 尚未擴建二樓，無法使用二樓展示平台");
							SendUnlock(r);
							return;
						}
						ushort vehicleItemId;
						if (tent.SetDisplayPlatform((byte)displayFurnSlot, (byte)garageSlot, out vehicleItemId))
						{
							tent.Broadcast(tent.BuildDisplayPlatformPacket(r.CharID, garageSlot, displayFurnSlot, vehicleItemId));
							MarkPlayerDirty(r);
						}
						else
						{
							SendUnlock(r);
						}
					}
					else
					{
						SendUnlock(r);
					}
					break;
				}
				case 34:
				{
					// C->S 62, 34 (0x22): 34059 轉蛋 / 34194/34200/34515/34516 包裝盒／包裝箱: bagSlot(1)
					if (r.Inv == null || p.GetPtr() + 1 > p.Count)
					{
						SendBagUnlock(r);
						SendUnlock(r);
						return;
					}
					byte bagSlot = ResolveBagSlot(r, p.Unpack8());
					InvItem it = (bagSlot >= 1 && bagSlot <= 50) ? r.Inv[bagSlot] : null;
					if (it != null && it.ItemID == 34059 && it.Ammt > 0)
					{
						if (!MallBoxHelper.TryOpenBox(r, bagSlot, 34059, false))
						{
							SendBagUnlock(r);
						}
						SendUnlock(r);
						return;
					}
					if (it != null && it.Ammt > 0 &&
						(it.ItemID == 34194 || it.ItemID == 34200 || it.ItemID == 34515 || it.ItemID == 34516))
					{
						SendNotice(r, "[包裝盒] 目前單機版本不支援道具打包交易，未消耗包裝盒");
						SendBagUnlock(r);
						SendUnlock(r);
						return;
					}
					SendBagUnlock(r);
					SendUnlock(r);
					break;
				}
				case 50:
				{
					// C->S 62, 50 (0x32): 34106 超級手提包 — safe bag unlock
					SendBagUnlock(r);
					SendUnlock(r);
					break;
				}
				case 51:
				{
					// C->S 62, 51 (0x33): Open Garage (39069) UI: furnSlot(2 LE) -> S->C 62, 51, 2 (unlock all 4 slots)
					if (tent.Owner != r || p.GetPtr() + 2 > p.Count)
					{
						SendUnlock(r);
						return;
					}
					ushort furnSlot = p.Unpack16();
					if (furnSlot == 0 || furnSlot > 130)
					{
						SendUnlock(r);
						return;
					}
					TentItem target = tent.GetFurnitureByIndex((byte)furnSlot);
					if (target == null || target.ItemID != Tent.GarageItemId)
					{
						SendUnlock(r);
						return;
					}
					if (target.floor == 1 && !tent.Enlarged)
					{
						SendNotice(r, "[小屋] 尚未擴建二樓，無法使用二樓車庫");
						SendUnlock(r);
						return;
					}
					r.Send(Tools.FromFormat("bbb", 62, 51, 2));
					break;
				}
				case 55:
				{
					// C->S 62, 55 (0x37): Open Display Platform (39001) UI: displayFurnSlot(2 LE) -> S->C 62, 54, 1
					if (tent.Owner != r || p.GetPtr() + 2 > p.Count)
					{
						SendUnlock(r);
						return;
					}
					ushort displayFurnSlot = p.Unpack16();
					if (displayFurnSlot == 0 || displayFurnSlot > 130)
					{
						SendUnlock(r);
						return;
					}
					TentItem target = tent.GetFurnitureByIndex((byte)displayFurnSlot);
					if (target == null || target.ItemID != Tent.DisplayPlatformItemId)
					{
						SendUnlock(r);
						return;
					}
					if (target.floor == 1 && !tent.Enlarged)
					{
						SendNotice(r, "[小屋] 尚未擴建二樓，無法使用二樓展示平台");
						SendUnlock(r);
						return;
					}
					if (tent.FindGarageFurniture() != null)
					{
						tent.SendGarageContents(r);
					}
					r.Send(Tools.FromFormat("bbb", 62, 54, 1));
					break;
				}
				case 57:
				{
					// C->S 62, 57: Tent piano note event — safe consume without lock
					SendUnlock(r);
					break;
				}
				case 60:
				{
					// C->S 62, 60: 39114 提款機 (ATM)
					SendNotice(r, "[小屋] 提款機僅供裝飾，請前往城鎮錢莊或倉庫進行金幣存取");
					SendUnlock(r);
					break;
				}
				case 61:
				{
					// C->S 62, 61 (0x3D): Jukebox BGM: trackIdx(4 LE), bgmName(ASCII bytes to end) -> broadcast S->C 62, 59, 1
					if (tent.Owner != r || p.GetPtr() + 4 > p.Count)
					{
						SendUnlock(r);
						return;
					}
					uint trackIdx = p.Unpack32();
					int nameByteLen = p.Count - p.GetPtr();
					if (nameByteLen < 0 || nameByteLen > 32)
					{
						SendUnlock(r);
						return;
					}
					byte[] nameBytes = new byte[nameByteLen];
					for (int bi = 0; bi < nameByteLen; bi++)
					{
						nameBytes[bi] = p.Unpack8();
					}
					int trimLen = nameByteLen;
					while (trimLen > 0 && nameBytes[trimLen - 1] == 0)
					{
						trimLen--;
					}
					string bgmName = (trimLen > 0) ? Encoding.ASCII.GetString(nameBytes, 0, trimLen) : "";
					if (!Tent.IsValidBgmName(bgmName))
					{
						SendUnlock(r);
						return;
					}
					if (tent.SetBgm(trackIdx, bgmName))
					{
						tent.Broadcast(tent.BuildBgmPacket(tent.BgmTrackIndex, tent.BgmName));
						MarkPlayerDirty(r);
					}
					else
					{
						SendUnlock(r);
					}
					break;
				}
				case 64:
				{
					// C->S 62, 64: 39149 新年爆竹
					SendNotice(r, "[小屋] 噼里啪啦！新年爆竹響起了熱鬧的慶祝聲！");
					SendUnlock(r);
					break;
				}
				case 65:
				{
					// C->S 62, 65: 39152 咕咕鐘
					SendNotice(r, "[小屋] 咕咕！咕咕鐘正準時報時中。");
					SendUnlock(r);
					break;
				}
				case 66:
				{
					// C->S 62, 66: 39153/39154 相框
					SendNotice(r, "[小屋] 相框展示著溫馨的冒險回憶。");
					SendUnlock(r);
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
				if (isBagSub)
				{
					SendBagUnlock(r);
				}
				SendUnlock(r);
			}
		}
	}
}
