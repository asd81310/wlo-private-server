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
	public class AC64 : AC
	{
		private struct ConsumedInvEntry
		{
			public byte Slot;
			public InvItem Item;
		}

		public override int ID
		{
			get { return 64; }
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
				SendPacket pkt = new SendPacket(17652);
				pkt.Pack8(64);
				pkt.Pack8(11);
				p.Send(pkt);
			}
			catch
			{
			}
		}

		private static bool HasUsableInvItem(Player p, ushort itemId, out bool foundBroken)
		{
			foundBroken = false;
			if (p == null || p.Inv == null || itemId == 0) return false;
			for (byte slot = 1; slot <= 50; slot++)
			{
				InvItem item = p.Inv[slot];
				if (item != null && item.ItemID == itemId && item.Ammt > 0)
				{
					if (item.Damage < 100)
					{
						return true;
					}
					foundBroken = true;
				}
			}
			return false;
		}

		private static int CountInvItem(Player p, ushort itemId)
		{
			if (p == null || p.Inv == null || itemId == 0) return 0;
			int total = 0;
			for (byte slot = 1; slot <= 50; slot++)
			{
				InvItem item = p.Inv[slot];
				if (item != null && item.ItemID == itemId && item.Ammt > 0)
				{
					total += item.Ammt;
				}
			}
			return total;
		}

		private static void ConsumeInvItem(Player p, ushort itemId, int qty, List<ConsumedInvEntry> removedOut)
		{
			if (p == null || p.Inv == null || itemId == 0 || qty <= 0) return;
			int rem = qty;
			for (byte slot = 1; slot <= 50 && rem > 0; slot++)
			{
				InvItem item = p.Inv[slot];
				if (item != null && item.ItemID == itemId && item.Ammt > 0)
				{
					byte take = (byte)Math.Min(rem, (int)item.Ammt);
					InvItem removed = p.Inv.RemoveItem(slot, take, true);
					if (removed != null && removed.ItemID > 0)
					{
						if (removedOut != null)
						{
							ConsumedInvEntry entry;
							entry.Slot = slot;
							entry.Item = removed;
							removedOut.Add(entry);
						}
						rem -= removed.Ammt;
					}
					else
					{
						rem -= take;
					}
				}
			}
		}

		private static void RollbackCraft(Player r, Tent tent, ushort outputItemId, int added, ushort[] beforeId, byte[] beforeAmt, List<ConsumedInvEntry> consumedInv, List<TentItem> removedFurn)
		{
			if (r != null && r.Inv != null)
			{
				if (added > 0 && beforeId != null && beforeAmt != null)
				{
					int toRemove = added;
					for (byte s = 1; s <= 50 && toRemove > 0; s++)
					{
						InvItem cur = r.Inv[s];
						if (cur == null || cur.ItemID != outputItemId || cur.Ammt == 0) continue;
						if (beforeId[s] == 0)
						{
							if (cur.Forge > 0 || cur.SocketID > 0 || cur.SewID > 0 || cur.BombID > 0) continue;
							byte del = (byte)Math.Min(toRemove, (int)cur.Ammt);
							if (del > 0)
							{
								r.Inv.RemoveItem(s, del, true);
								toRemove -= del;
							}
						}
						else if (beforeId[s] == outputItemId && cur.Ammt > beforeAmt[s])
						{
							byte delta = (byte)(cur.Ammt - beforeAmt[s]);
							byte del = (byte)Math.Min(toRemove, (int)delta);
							if (del > 0)
							{
								r.Inv.RemoveItem(s, del, true);
								toRemove -= del;
							}
						}
					}
				}
				if (consumedInv != null)
				{
					for (int i = consumedInv.Count - 1; i >= 0; i--)
					{
						ConsumedInvEntry entry = consumedInv[i];
						if (entry.Item == null || entry.Item.ItemID == 0 || entry.Item.Ammt == 0) continue;
						int restored = r.Inv.AddItem(entry.Item, entry.Slot, true);
						if (restored < entry.Item.Ammt)
						{
							entry.Item.Ammt = (byte)(entry.Item.Ammt - restored);
							r.Inv.AddItem(entry.Item, 0, true);
						}
					}
				}
			}
			if (tent != null && removedFurn != null)
			{
				for (int i = 0; i < removedFurn.Count; i++)
				{
					TentItem ti = removedFurn[i];
					TentItem readded;
					if (tent.RestoreFurniture(ti, out readded) && readded != null)
					{
						tent.Broadcast(tent.BuildFurnitureAddPacket(readded));
					}
				}
			}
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
				switch (sub)
				{
				case 1:
					HandleStartCraft(r, p);
					break;
				case 2:
					SendUnlock(r);
					break;
				case 3:
				{
					byte slot = (p.GetPtr() < p.Count) ? p.Unpack8() : (byte)1;
					if (slot == 0) slot = 1;
					SendPacket pauseAck = new SendPacket(17652);
					pauseAck.Pack8(64);
					pauseAck.Pack8(3);
					pauseAck.Pack8(slot);
					r.Send(pauseAck);
					SendUnlock(r);
					break;
				}
				case 4:
				{
					byte slot = (p.GetPtr() < p.Count) ? p.Unpack8() : (byte)1;
					if (slot == 0) slot = 1;
					SendPacket cancelAck = new SendPacket(17652);
					cancelAck.Pack8(64);
					cancelAck.Pack8(5);
					cancelAck.Pack8(slot);
					r.Send(cancelAck);
					SendUnlock(r);
					break;
				}
				default:
					PacketTrace.Unhandled(r, p, "AC64 switch has no case for this sub");
					SendUnlock(r);
					break;
				}
			}
			catch
			{
				SendUnlock(r);
			}
		}

		private static void HandleStartCraft(Player r, RecievePacket p)
		{
			if (r.Inv == null || p.GetPtr() + 5 > p.Count)
			{
				SendUnlock(r);
				return;
			}

			ushort furnSlot = p.Unpack16();
			ushort recipeIdx = p.Unpack16();
			byte batchQty = p.Unpack8();
			if (furnSlot > 130)
			{
				SendNotice(r, "[工作台] 無效的工作台槽位");
				SendUnlock(r);
				return;
			}
			if (batchQty == 0)
			{
				SendNotice(r, "[工作台] 製作數量無效（需為 1~255）");
				SendUnlock(r);
				return;
			}

			// Optional water(3) + oil(3)
			if (p.GetPtr() + 3 <= p.Count)
			{
				p.Unpack8();
				p.Unpack16();
			}
			if (p.GetPtr() + 3 <= p.Count)
			{
				p.Unpack8();
				p.Unpack16();
			}

			// Optional invMatCount * (invSlot(1), qty(1))
			if (p.GetPtr() + 1 <= p.Count)
			{
				byte invMatCount = p.Unpack8();
				for (int i = 0; i < invMatCount && p.GetPtr() + 2 <= p.Count; i++)
				{
					p.Unpack8();
					p.Unpack8();
				}
			}

			// Optional tentFurnMatCount * furnSlot(2)
			List<ushort> tentFurnSlots = new List<ushort>();
			if (p.GetPtr() + 1 <= p.Count)
			{
				byte tentMatCount = p.Unpack8();
				for (int i = 0; i < tentMatCount && p.GetPtr() + 2 <= p.Count; i++)
				{
					tentFurnSlots.Add(p.Unpack16());
				}
			}

			Compound2Recipe rec = Compound2DatLoader.GetByIndex(recipeIdx);
			if (rec == null)
			{
				SendNotice(r, "[工作台] 找不到配方 (" + recipeIdx + ")");
				SendUnlock(r);
				return;
			}

			long expectedOutLong = (long)rec.OutputQty * (long)batchQty;
			if (expectedOutLong <= 0L || expectedOutLong > 2500L)
			{
				SendNotice(r, "[工作台] 製作數量超出上限");
				SendUnlock(r);
				return;
			}
			int expectedOut = (int)expectedOutLong;

			Tent tent = (r.CurMap as Tent) ?? r.Tent;
			if (furnSlot > 0 && tent != null)
			{
				TentItem workbench = tent.GetFurnitureByIndex((byte)furnSlot);
				if (workbench != null)
				{
					if (workbench.floor == 1 && !tent.Enlarged)
					{
						SendNotice(r, "[工作台] 尚未擴建二樓，無法使用二樓工作台");
						SendUnlock(r);
						return;
					}
					if (workbench.Damage >= 100)
					{
						SendNotice(r, "[工作台] 工作台耐久度已耗盡，無法使用");
						SendUnlock(r);
						return;
					}
				}
			}

			if (rec.ToolItemID > 0)
			{
				bool tentBroken = false;
				bool hasInTent = (tent != null && tent.HasUsableItem(rec.ToolItemID, (byte)furnSlot, out tentBroken));
				bool bagBroken = false;
				bool hasInBag = !hasInTent && HasUsableInvItem(r, rec.ToolItemID, out bagBroken);
				if (!hasInTent && !hasInBag)
				{
					ItemPriceInfo toolInfo = ItemDatLoader.Get(rec.ToolItemID);
					string tName = (toolInfo != null && !string.IsNullOrEmpty(toolInfo.Name)) ? toolInfo.Name : rec.ToolItemID.ToString();
					if (tentBroken || bagBroken)
					{
						SendNotice(r, "[工作台] 工具耐久度已耗盡: " + tName + " (" + rec.ToolItemID + ")");
					}
					else
					{
						SendNotice(r, "[工作台] 缺少工作台/工具: " + tName + " (" + rec.ToolItemID + ")");
					}
					SendUnlock(r);
					return;
				}
			}

			bool isOwner = (tent != null && tent.Owner == r);
			List<TentItem> tentSnap = (isOwner && tentFurnSlots.Count > 0) ? tent.GetItemsSnapshot() : null;
			Dictionary<ushort, int> tentCounts = new Dictionary<ushort, int>();
			if (isOwner && tentSnap != null)
			{
				HashSet<ushort> usedFurn = new HashSet<ushort>();
				for (int i = 0; i < tentFurnSlots.Count; i++)
				{
					ushort fIdx = tentFurnSlots[i];
					if (fIdx == 0 || fIdx == furnSlot || fIdx > 130 || !usedFurn.Add(fIdx)) continue;
					for (int s = 0; s < tentSnap.Count; s++)
					{
						if (tentSnap[s] != null && tentSnap[s].index == fIdx && tentSnap[s].ItemID > 0)
						{
							if (tentSnap[s].floor == 1 && !tent.Enlarged) break;
							if (tent.HasChildren(tentSnap[s].index)) break;
							int cur;
							tentCounts.TryGetValue(tentSnap[s].ItemID, out cur);
							tentCounts[tentSnap[s].ItemID] = cur + 1;
							break;
						}
					}
				}
			}

			Dictionary<ushort, int> aggregatedMaterials = new Dictionary<ushort, int>();
			for (int i = 0; i < rec.Materials.Count; i++)
			{
				CraftMaterialReq req = rec.Materials[i];
				long addNeed = (long)req.Qty * (long)batchQty;
				int curNeed;
				aggregatedMaterials.TryGetValue(req.ItemID, out curNeed);
				long totalNeed = (long)curNeed + addNeed;
				if (addNeed < 0L || totalNeed > int.MaxValue)
				{
					SendNotice(r, "[工作台] 材料需求數量溢出");
					SendUnlock(r);
					return;
				}
				aggregatedMaterials[req.ItemID] = (int)totalNeed;
			}

			foreach (KeyValuePair<ushort, int> kv in aggregatedMaterials)
			{
				int inTent = 0;
				tentCounts.TryGetValue(kv.Key, out inTent);
				int have = CountInvItem(r, kv.Key) + inTent;
				if (have < kv.Value)
				{
					ItemPriceInfo mi = ItemDatLoader.Get(kv.Key);
					string mName = (mi != null && !string.IsNullOrEmpty(mi.Name)) ? mi.Name : kv.Key.ToString();
					SendNotice(r, string.Format("[工作台] 材料不足: {0}({1}) 需要 {2}，目前 {3}", mName, kv.Key, kv.Value, have));
					SendUnlock(r);
					return;
				}
			}

			// Consume materials from inventory first, then any remaining from tentFurnSlots
			HashSet<ushort> consumedFurn = new HashSet<ushort>();
			List<ConsumedInvEntry> consumedInv = new List<ConsumedInvEntry>();
			List<TentItem> removedFurn = new List<TentItem>();
			bool consumeShort = false;
			int added = 0;
			ushort[] beforeId = new ushort[51];
			byte[] beforeAmt = new byte[51];
			try
			{
				foreach (KeyValuePair<ushort, int> kv in aggregatedMaterials)
				{
					int need = kv.Value;
					int inInv = CountInvItem(r, kv.Key);
					int takeInv = Math.Min(need, inInv);
					if (takeInv > 0)
					{
						ConsumeInvItem(r, kv.Key, takeInv, consumedInv);
						need -= takeInv;
					}
					if (need > 0 && isOwner && tent != null && tentSnap != null)
					{
						for (int j = 0; j < tentFurnSlots.Count && need > 0; j++)
						{
							ushort fIdx = tentFurnSlots[j];
							if (fIdx == 0 || fIdx == furnSlot || fIdx > 130 || consumedFurn.Contains(fIdx)) continue;
							for (int s = 0; s < tentSnap.Count; s++)
							{
								if (tentSnap[s] != null && tentSnap[s].index == fIdx && tentSnap[s].ItemID == kv.Key)
								{
									if (tentSnap[s].floor == 1 && !tent.Enlarged) break;
									if (tent.HasChildren(tentSnap[s].index)) break;
									if (tent.RemoveFurniture((byte)fIdx))
									{
										consumedFurn.Add(fIdx);
										removedFurn.Add(tentSnap[s]);
										need--;
										SendPacket remPkt = new SendPacket(17652);
										remPkt.Pack8(62);
										remPkt.Pack8(2);
										remPkt.Pack16(fIdx);
										tent.Broadcast(remPkt);
									}
									break;
								}
							}
						}
					}
					if (need > 0)
					{
						consumeShort = true;
						break;
					}
				}

				int totalOut = expectedOut;
				if (!consumeShort)
				{
					for (byte s = 1; s <= 50; s++)
					{
						InvItem cur = r.Inv[s];
						if (cur != null)
						{
							beforeId[s] = cur.ItemID;
							beforeAmt[s] = cur.Ammt;
						}
					}
					List<KeyValuePair<ushort, int>> outBatch = new List<KeyValuePair<ushort, int>>(1);
					outBatch.Add(new KeyValuePair<ushort, int>(rec.OutputItemID, expectedOut));
					if (r.Inv.CanAddBatch(outBatch))
					{
						while (totalOut > 0)
						{
							byte chunk = (byte)Math.Min(255, totalOut);
							int a = r.Inv.AddItem(rec.OutputItemID, chunk);
							if (a <= 0) break;
							added += a;
							totalOut -= a;
						}
					}
				}
			}
			catch
			{
				RollbackCraft(r, tent, rec.OutputItemID, added, beforeId, beforeAmt, consumedInv, removedFurn);
				SendUnlock(r);
				return;
			}

			if (consumeShort || added < expectedOut)
			{
				RollbackCraft(r, tent, rec.OutputItemID, added, beforeId, beforeAmt, consumedInv, removedFurn);
				SendNotice(r, consumeShort ? "[工作台] 材料不足，製作已取消" : "[工作台] 背包空間不足，無法放入成品");
				SendUnlock(r);
				return;
			}

			if (Player.OnPlayerDirty != null && r.CharID > 0)
			{
				try { Player.OnPlayerDirty(r.CharID, r); } catch { }
			}

			byte qSlot = 1;
			SendPacket p1 = new SendPacket(17652);
			p1.Pack8(64);
			p1.Pack8(1);
			p1.Pack8(qSlot);
			p1.Pack16(rec.OutputItemID);
			p1.Pack32(0);
			p1.Pack8(batchQty);
			r.Send(p1);

			SendPacket p2 = new SendPacket(17652);
			p2.Pack8(64);
			p2.Pack8(2);
			p2.Pack8(qSlot);
			r.Send(p2);

			SendPacket p4 = new SendPacket(17652);
			p4.Pack8(64);
			p4.Pack8(4);
			p4.Pack8(qSlot);
			r.Send(p4);

			ItemPriceInfo outInfo = ItemDatLoader.Get(rec.OutputItemID);
			string outName = (outInfo != null && !string.IsNullOrEmpty(outInfo.Name)) ? outInfo.Name : rec.OutputItemID.ToString();
			SendNotice(r, string.Format("[工作台] 製作完成: {0}({1}) x{2}", outName, rec.OutputItemID, added));
			SendUnlock(r);
		}
	}
}
