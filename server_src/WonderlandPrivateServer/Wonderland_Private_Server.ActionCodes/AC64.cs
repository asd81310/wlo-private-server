using System;
using System.Collections.Generic;
using System.Text;
using DataFiles;
using Game;
using Game.Code;
using Network;
using Network.ActionCodes;

namespace Wonderland_Private_Server.ActionCodes
{
	public class AC64 : AC
	{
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
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(64);
			pkt.Pack8(11);
			p.Send(pkt);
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

		private static void ConsumeInvItem(Player p, ushort itemId, int qty, List<InvItem> removedOut)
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
						if (removedOut != null) removedOut.Add(removed);
						rem -= removed.Ammt;
					}
					else
					{
						rem -= take;
					}
				}
			}
		}

		public override void ProcessPkt(Player r, RecievePacket p)
		{
			if (r == null || p == null) return;
			try
			{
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
			if (batchQty == 0) batchQty = 1;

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

			Tent tent = (r.CurMap as Tent) ?? r.Tent;
			if (rec.ToolItemID > 0)
			{
				bool hasInTent = (tent != null && tent.HasItem(rec.ToolItemID));
				bool hasInBag = r.Inv.ContainsItem(rec.ToolItemID);
				if (!hasInTent && !hasInBag)
				{
					ItemPriceInfo toolInfo = ItemDatLoader.Get(rec.ToolItemID);
					string tName = (toolInfo != null && !string.IsNullOrEmpty(toolInfo.Name)) ? toolInfo.Name : rec.ToolItemID.ToString();
					SendNotice(r, "[工作台] 缺少工作台/工具: " + tName + " (" + rec.ToolItemID + ")");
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
					if (fIdx == 0 || fIdx == furnSlot || !usedFurn.Add(fIdx)) continue;
					for (int s = 0; s < tentSnap.Count; s++)
					{
						if (tentSnap[s] != null && tentSnap[s].index == fIdx && tentSnap[s].ItemID > 0)
						{
							if (tent.HasChildren(tentSnap[s].index)) break;
							int cur;
							tentCounts.TryGetValue(tentSnap[s].ItemID, out cur);
							tentCounts[tentSnap[s].ItemID] = cur + 1;
							break;
						}
					}
				}
			}

			for (int i = 0; i < rec.Materials.Count; i++)
			{
				CraftMaterialReq req = rec.Materials[i];
				int need = req.Qty * batchQty;
				int inTent = 0;
				tentCounts.TryGetValue(req.ItemID, out inTent);
				int have = CountInvItem(r, req.ItemID) + inTent;
				if (have < need)
				{
					ItemPriceInfo mi = ItemDatLoader.Get(req.ItemID);
					string mName = (mi != null && !string.IsNullOrEmpty(mi.Name)) ? mi.Name : req.ItemID.ToString();
					SendNotice(r, string.Format("[工作台] 材料不足: {0}({1}) 需要 {2}，目前 {3}", mName, req.ItemID, need, have));
					SendUnlock(r);
					return;
				}
			}

			if (r.Inv.unFilledCount <= 0)
			{
				SendNotice(r, "[工作台] 背包空間不足");
				SendUnlock(r);
				return;
			}

			// Consume materials from inventory first, then any remaining from tentFurnSlots
			HashSet<ushort> consumedFurn = new HashSet<ushort>();
			List<InvItem> consumedInv = new List<InvItem>();
			List<TentItem> removedFurn = new List<TentItem>();
			bool consumeShort = false;
			for (int i = 0; i < rec.Materials.Count; i++)
			{
				CraftMaterialReq req = rec.Materials[i];
				int need = req.Qty * batchQty;
				int inInv = CountInvItem(r, req.ItemID);
				int takeInv = Math.Min(need, inInv);
				if (takeInv > 0)
				{
					ConsumeInvItem(r, req.ItemID, takeInv, consumedInv);
					need -= takeInv;
				}
				if (need > 0 && isOwner && tent != null && tentSnap != null)
				{
					for (int j = 0; j < tentFurnSlots.Count && need > 0; j++)
					{
						ushort fIdx = tentFurnSlots[j];
						if (fIdx == 0 || fIdx == furnSlot || fIdx > 255 || consumedFurn.Contains(fIdx)) continue;
						for (int s = 0; s < tentSnap.Count; s++)
						{
							if (tentSnap[s] != null && tentSnap[s].index == fIdx && tentSnap[s].ItemID == req.ItemID)
							{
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

			int expectedOut = rec.OutputQty * batchQty;
			int totalOut = expectedOut;
			int added = 0;
			ushort[] beforeId = new ushort[51];
			byte[] beforeAmt = new byte[51];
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
			if (consumeShort || added < expectedOut)
			{
				if (added > 0)
				{
					for (byte s = 1; s <= 50; s++)
					{
						InvItem cur = r.Inv[s];
						if (cur == null || cur.ItemID != rec.OutputItemID || cur.Ammt == 0) continue;
						if (beforeId[s] == 0)
						{
							r.Inv.RemoveItem(s, cur.Ammt, true);
						}
						else if (beforeId[s] == rec.OutputItemID && cur.Ammt > beforeAmt[s])
						{
							r.Inv.RemoveItem(s, (byte)(cur.Ammt - beforeAmt[s]), true);
						}
					}
				}
				for (int i = 0; i < consumedInv.Count; i++)
				{
					r.Inv.AddItem(consumedInv[i], 0, true);
				}
				if (tent != null)
				{
					for (int i = 0; i < removedFurn.Count; i++)
					{
						TentItem ti = removedFurn[i];
						TentItem readded;
						if (tent.AddFurnitureDirect(ti.ItemID, ti.tentX, ti.tentY, ti.tentZ, ti.rotate, ti.floor, out readded) && readded != null)
						{
							tent.Broadcast(tent.BuildFurnitureAddPacket(readded));
						}
					}
				}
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
		}
	}
}
