using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DataFiles;
using Game;
using Game.Code;
using Network;
using Network.ActionCodes;
using Server;

namespace Wonderland_Private_Server.ActionCodes
{
	public class AC27 : AC
	{
		private class CartEntry
		{
			public ushort itemID;

			public byte count;

			public uint unitPrice;
		}

		private class SellEntry
		{
			public byte slot;

			public ushort itemID;

			public byte qty;

			public uint unitPrice;
		}

		private const int BagSize = 50;

		private const int MaxCartEntries = 10;

		private const byte MaxBuyQtyPerEntry = 50;

		private const long MaxPocketGold = 999999L;

		private const uint FallbackPrice = 10u;

		public override int ID
		{
			get
			{
				return 27;
			}
		}

		public override void ProcessPkt(Player r, RecievePacket p)
		{
			if (r == null || p == null || p.Buffer == null)
			{
				return;
			}
			if (p.GetPtr() >= p.Count)
			{
				r.Send(Tools.FromFormat("bb", 20, 8));
				return;
			}
			try
			{
				switch (p.Unpack8())
				{
				case 1:
					Buy(r, p);
					break;
				case 2:
					Sell(r, p);
					break;
				default:
					PacketTrace.Unhandled(r, p, "AC27 switch has no case for this sub");
					r.Send(Tools.FromFormat("bb", 20, 8));
					break;
				}
			}
			catch
			{
				r.Send(Tools.FromFormat("bb", 20, 8));
			}
		}

		private static bool IsPlayerInBattle(Player r)
		{
			if (r == null) return true;
			if (r.IsInActiveBattle() || r.IsInActiveTrade()) return true;
			if (r.CharID > 0 && (BattleManager.IsInBattle(r.CharID) || TradeManager.IsInTrade(r.CharID))) return true;
			return false;
		}

		private static bool MatchesActiveVehicleSlot(Player p, byte slot)
		{
			if (p == null || p.ActiveVehicleId == 0 || slot < 1 || slot > BagSize)
			{
				return false;
			}
			if (p.MatchesVehicleItem(slot, p.ActiveVehicleId))
			{
				return true;
			}
			return p.ActiveVehicleItemId != 0 && p.MatchesVehicleItem(slot, p.ActiveVehicleItemId);
		}

		private static bool IsMountedVehicleSlot(Player p, byte slot)
		{
			if (!MatchesActiveVehicleSlot(p, slot))
			{
				return false;
			}
			if (p.ActiveVehicleSlot == slot)
			{
				return true;
			}
			if (p.ActiveVehicleSlot >= 1 && p.ActiveVehicleSlot <= BagSize && MatchesActiveVehicleSlot(p, p.ActiveVehicleSlot))
			{
				return false;
			}
			return true;
		}

		private void Buy(Player p, RecievePacket r)
		{
			if (p == null)
			{
				return;
			}
			try
			{
				BuyInner(p, r);
			}
			catch (Exception ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "Buy", "d:\\Wonderland-Private-Server-Develop\\Src\\Network\\ActionCodes\\AC27.cs", 49));
				ReplyBuy(p, 1);
			}
		}

		private void BuyInner(Player p, RecievePacket r)
		{
			if (p == null || p.Inv == null)
			{
				if (p != null)
				{
					ReplyBuy(p, 1);
				}
				return;
			}
			if (IsPlayerInBattle(p))
			{
				LogBuy(new byte[0], null, 0L, 1);
				ReplyBuy(p, 1);
				return;
			}
			if (r == null || r.Buffer == null || r.Buffer.Length <= 6)
			{
				LogBuy(new byte[0], null, 0L, 1);
				ReplyBuy(p, 1);
				return;
			}
			byte[] p2 = r.Buffer.Skip(6).ToArray();
			byte result = 1;
			List<CartEntry> list = DecodeCart(p2);
			if (list == null || list.Count == 0)
			{
				LogBuy(p2, list, 0L, result);
				ReplyBuy(p, result);
				return;
			}
			Dictionary<ushort, ushort> dictionary = CurrentShopItems(p);
			if (dictionary.Count == 0)
			{
				LogBuy(p2, list, 0L, result);
				ReplyBuy(p, result);
				return;
			}
			long totalCost = 0L;
			foreach (CartEntry item in list)
			{
				if (item.count == 0 || item.count > MaxBuyQtyPerEntry)
				{
					LogBuy(p2, list, totalCost, result);
					ReplyBuy(p, result);
					return;
				}
				ushort value;
				if (!dictionary.TryGetValue(item.itemID, out value))
				{
					value = 0;
					foreach (KeyValuePair<ushort, ushort> item2 in dictionary)
					{
						if (item2.Value == item.itemID)
						{
							value = item2.Value;
							break;
						}
					}
				}
				if (value == 0)
				{
					LogBuy(p2, list, totalCost, result);
					ReplyBuy(p, result);
					return;
				}
				PhxItemInfo phxItemInfo = null;
				try
				{
					phxItemInfo = cGlobal.ItemDatManager.GetItemByID(value);
				}
				catch
				{
					phxItemInfo = null;
				}
				if (phxItemInfo == null || phxItemInfo.ItemID == 0)
				{
					LogBuy(p2, list, totalCost, result);
					ReplyBuy(p, result);
					return;
				}
				ItemPriceInfo itemPriceInfo = ItemDatLoader.Get(value);
				if (itemPriceInfo == null || itemPriceInfo.BuyPrice == 0)
				{
					LogBuy(p2, list, totalCost, result);
					ReplyBuy(p, result);
					return;
				}
				long unitPrice = (long)itemPriceInfo.BuyPrice;
				long lineCost = unitPrice * (long)item.count;
				if (lineCost <= 0L || totalCost > long.MaxValue - lineCost)
				{
					LogBuy(p2, list, totalCost, 2);
					ReplyBuy(p, 2);
					return;
				}
				totalCost += lineCost;
				item.itemID = value;
				item.unitPrice = itemPriceInfo.BuyPrice;
			}
			if (totalCost <= 0L)
			{
				LogBuy(p2, list, totalCost, 2);
				ReplyBuy(p, 2);
				return;
			}
			bool hasVipDiscount = HasVipDiscountCard(p);
			if (hasVipDiscount)
			{
				totalCost = Math.Max(1L, totalCost / 2L);
			}
			if (totalCost > MaxPocketGold)
			{
				LogBuy(p2, list, totalCost, 2);
				ReplyBuy(p, 2);
				return;
			}
			if ((long)p.Gold < totalCost)
			{
				LogBuy(p2, list, totalCost, 2);
				ReplyBuy(p, 2);
				return;
			}
			if (!HasSpace(p, list))
			{
				LogBuy(p2, list, totalCost, 3);
				ReplyBuy(p, 3);
				return;
			}
			if (!p.TakeGold((int)totalCost))
			{
				LogBuy(p2, list, totalCost, 2);
				ReplyBuy(p, 2);
				return;
			}
			long actualCost = 0L;
			bool anyFailed = false;
			for (int i = 0; i < list.Count; i++)
			{
				CartEntry item3 = list[i];
				int placed = p.Inv.AddItem(item3.itemID, item3.count);
				if (placed < 0)
				{
					placed = 0;
				}
				if (placed > item3.count)
				{
					placed = item3.count;
				}
				actualCost += (long)item3.unitPrice * (long)placed;
				if (placed < item3.count)
				{
					anyFailed = true;
				}
			}
			if (anyFailed)
			{
				long effectiveActual = (hasVipDiscount && actualCost > 0L) ? Math.Max(1L, actualCost / 2L) : actualCost;
				long refund = totalCost - effectiveActual;
				if (refund > 0L && refund <= MaxPocketGold)
				{
					p.AddGold((int)refund);
				}
				p.SendGold();
				if (effectiveActual > 0L && Game.Player.OnPlayerDirty != null && p.CharID > 0)
				{
					Game.Player.OnPlayerDirty(p.CharID, p);
				}
				LogBuy(p2, list, effectiveActual, 3);
				ReplyBuy(p, 3);
				return;
			}
			p.SendGold();
			if (Game.Player.OnPlayerDirty != null && p.CharID > 0)
			{
				Game.Player.OnPlayerDirty(p.CharID, p);
			}
			LogBuy(p2, list, totalCost, 0);
			ReplyBuy(p, 0);
			if (hasVipDiscount)
			{
				SendChatNotice(p, "VIP 折扣卡生效，享半價優惠！");
			}
		}

		private static bool HasVipDiscountCard(Player p)
		{
			if (p == null) return false;
			if (EquipmentPassiveHelper.HasShopDiscountVip(p))
			{
				return true;
			}
			if (p.Inv != null)
			{
				for (byte s = 1; s <= 50; s++)
				{
					InvItem it = p.Inv[s];
					if (it != null && it.Ammt > 0 && it.Damage < 100 && EquipmentPassiveHelper.IsShopDiscountVipItem(it.ItemID))
					{
						return true;
					}
				}
			}
			return false;
		}

		private static void SendChatNotice(Player p, string msg)
		{
			if (p == null || string.IsNullOrEmpty(msg)) return;
			try
			{
				SendPacket sp = new SendPacket(17652);
				sp.Pack8(2);
				sp.Pack8(2);
				sp.Pack32(0);
				byte[] bytes = global::System.Text.Encoding.GetEncoding(950).GetBytes(msg);
				if (bytes.Length > 0) sp.PackArray(bytes);
				p.Send(sp);
			}
			catch
			{
			}
		}

		private static void LogBuy(byte[] raw, List<CartEntry> list, long totalGold, byte res)
		{
			try
			{
				int count = (list != null) ? list.Count : 0;
				string rawHex = (raw != null) ? BitConverter.ToString(raw) : "";
				File.AppendAllText(System.ServerLog.LogPath("_ac27_debug.log"),
					string.Format("[{0}] BuyInner raw=[{1}] count={2} totalGold={3} result={4}\r\n",
						DateTime.Now.ToString("HH:mm:ss"),
						rawHex, count, totalGold, res));
			}
			catch
			{
			}
		}

		private void ReplyBuy(Player p, byte result)
		{
			SendPacket sendPacket = new SendPacket(17652);
			sendPacket.Pack8(27);
			sendPacket.Pack8(1);
			sendPacket.Pack8(result);
			p.Send(sendPacket);
		}

		private void Sell(Player p, RecievePacket r)
		{
			if (p == null)
			{
				return;
			}
			try
			{
				SellInner(p, r);
			}
			catch (Exception ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "Sell", "d:\\Wonderland-Private-Server-Develop\\Src\\Network\\ActionCodes\\AC27.cs", 191));
				ReplySell(p, 4);
			}
		}

		private void SellInner(Player p, RecievePacket r)
		{
			if (p == null || p.Inv == null)
			{
				if (p != null)
				{
					ReplySell(p, 4);
				}
				return;
			}
			if (IsPlayerInBattle(p))
			{
				ReplySell(p, 4);
				return;
			}
			if (r == null || r.Buffer == null || r.Buffer.Length < 8)
			{
				ReplySell(p, 4);
				return;
			}
			byte[] array = r.Buffer.Skip(6).ToArray();
			byte result = 4;
			if (array.Length >= 2 && array[array.Length - 1] <= 1)
			{
				byte[] array2 = new byte[array.Length - 1];
				Array.Copy(array, 0, array2, 0, array.Length - 1);
				result = SellSlots(p, array2);
			}
			ReplySell(p, result);
		}

		private byte SellSlots(Player p, byte[] slots)
		{
			if (p == null || p.Inv == null || slots == null || slots.Length == 0)
			{
				return 4;
			}
			if (slots.Length > BagSize)
			{
				return 3;
			}
			bool[] array = new bool[BagSize + 1];
			List<SellEntry> entries = new List<SellEntry>(slots.Length);
			long totalGain = 0L;
			foreach (byte rawSlot in slots)
			{
				if (rawSlot < 1 || rawSlot > BagSize)
				{
					return 4;
				}
				byte b = rawSlot;
				InvItem rawInv = p.Inv[b];
				if (rawInv != null && rawInv.ItemID == 0 && rawInv.Parent >= 1 && rawInv.Parent <= BagSize)
				{
					b = rawInv.Parent;
				}
				if (array[b])
				{
					return 4;
				}
				array[b] = true;
				InvItem invItem = p.Inv[b];
				if (invItem == null || invItem.ItemID == 0 || invItem.Ammt == 0)
				{
					return 2;
				}
				if (IsMountedVehicleSlot(p, b))
				{
					return 2;
				}
				ItemPriceInfo itemPriceInfo = ItemDatLoader.Get(invItem.ItemID);
				uint sellPrice = ((itemPriceInfo == null) ? 0u : itemPriceInfo.SellPrice);
				if (sellPrice == 0u)
				{
					if (!invItem.Dropable)
					{
						return 2;
					}
					sellPrice = 1u;
				}
				byte qty = invItem.Ammt;
				if (qty == 0 || qty > invItem.Ammt)
				{
					return 2;
				}
				long lineGain = (long)sellPrice * (long)qty;
				if (lineGain <= 0L || totalGain > long.MaxValue - lineGain)
				{
					return 1;
				}
				totalGain += lineGain;
				SellEntry entry = new SellEntry();
				entry.slot = b;
				entry.itemID = invItem.ItemID;
				entry.qty = qty;
				entry.unitPrice = sellPrice;
				entries.Add(entry);
			}
			long curGold = (long)p.Gold;
			if (totalGain <= 0L || totalGain > MaxPocketGold || curGold > MaxPocketGold || curGold + totalGain > MaxPocketGold)
			{
				return 1;
			}
			long actualGain = 0L;
			for (int i = 0; i < entries.Count; i++)
			{
				SellEntry entry = entries[i];
				InvItem toRem = p.Inv[entry.slot];
				if (toRem != null && toRem.ItemID == entry.itemID && toRem.Ammt >= entry.qty && entry.qty > 0)
				{
					InvItem removed = p.Inv.RemoveItem(entry.slot, entry.qty);
					if (removed != null && removed.ItemID == entry.itemID && removed.Ammt > 0)
					{
						actualGain += (long)entry.unitPrice * (long)removed.Ammt;
					}
				}
			}
			if (actualGain <= 0L || actualGain > MaxPocketGold || curGold + actualGain > MaxPocketGold)
			{
				return 1;
			}
			if (!p.AddGold((int)actualGain))
			{
				return 1;
			}
			p.SendGold();
			if (Game.Player.OnPlayerDirty != null && p.CharID > 0)
			{
				Game.Player.OnPlayerDirty(p.CharID, p);
			}
			return 0;
		}

		private void ReplySell(Player p, byte result)
		{
			SendPacket sendPacket = new SendPacket(17652);
			sendPacket.Pack8(27);
			sendPacket.Pack8(2);
			sendPacket.Pack8(result);
			p.Send(sendPacket);
		}

		private static List<CartEntry> DecodeCart(byte[] p)
		{
			if (p == null || p.Length < 2)
			{
				return null;
			}
			int num = 0;
			int num2 = 0;
			if (p.Length >= 3 && (p.Length - 1) % 2 == 0 && p[0] == (p.Length - 1) / 2)
			{
				num = 2;
				num2 = 1;
			}
			else if (p.Length >= 4 && (p.Length - 1) % 3 == 0 && p[0] == (p.Length - 1) / 3)
			{
				num = 3;
				num2 = 1;
			}
			else if (p.Length % 3 == 0)
			{
				num = 3;
			}
			else
			{
				if (p.Length % 2 != 0)
				{
					return null;
				}
				num = 2;
			}
			int entryCount = (p.Length - num2) / num;
			if (entryCount <= 0 || entryCount > MaxCartEntries)
			{
				return null;
			}
			List<CartEntry> list = new List<CartEntry>();
			for (int i = num2; i < p.Length; i += num)
			{
				ushort num3;
				byte b;
				if (num == 3)
				{
					num3 = (ushort)(p[i] | (p[i + 1] << 8));
					b = p[i + 2];
				}
				else
				{
					num3 = p[i];
					b = p[i + 1];
				}
				if (num3 == 0 || b == 0 || b > MaxBuyQtyPerEntry)
				{
					return null;
				}
				CartEntry cartEntry = new CartEntry();
				cartEntry.itemID = num3;
				cartEntry.count = b;
				list.Add(cartEntry);
			}
			return list;
		}

		private static Dictionary<ushort, ushort> CurrentShopItems(Player p)
		{
			Dictionary<ushort, ushort> dictionary = new Dictionary<ushort, ushort>();
			if (p == null || p.CurMap == null)
			{
				return dictionary;
			}
			List<EvShopGroup> shops = EveEventLoader.GetShops((ushort)p.CurMap.MapID);
			if (shops == null || shops.Count == 0)
			{
				return dictionary;
			}
			ushort shopGroupId = 0;
			if (AC20._lastShopGroupId.TryGetValue(p.CharID, out shopGroupId) && shopGroupId > 0)
			{
				foreach (EvShopGroup item in shops)
				{
					if (item.clickId != shopGroupId || item.kind < 2) continue;
					foreach (KeyValuePair<byte, ushort> item2 in item.items)
					{
						if (!dictionary.ContainsKey(item2.Key))
						{
							dictionary[item2.Key] = item2.Value;
						}
					}
				}
			}
			byte shopKind = 0;
			if (dictionary.Count == 0 && AC20._lastShopKind.TryGetValue(p.CharID, out shopKind) && shopKind >= 2)
			{
				foreach (EvShopGroup item in shops)
				{
					if (item.kind != shopKind || item.kind < 2) continue;
					foreach (KeyValuePair<byte, ushort> item2 in item.items)
					{
						if (!dictionary.ContainsKey(item2.Key))
						{
							dictionary[item2.Key] = item2.Value;
						}
					}
				}
			}
			int lastClick = 0;
			if (dictionary.Count == 0 && AC20._lastClick.TryGetValue(p.CharID, out lastClick) && lastClick > 0)
			{
				foreach (EvShopGroup item in shops)
				{
					if (item.clickId != lastClick || item.kind < 2) continue;
					foreach (KeyValuePair<byte, ushort> item2 in item.items)
					{
						if (!dictionary.ContainsKey(item2.Key))
						{
							dictionary[item2.Key] = item2.Value;
						}
					}
				}
			}
			return dictionary;
		}

		private static bool HasSpace(Player p, List<CartEntry> entries)
		{
			if (p == null || p.Inv == null || entries == null)
			{
				return false;
			}
			List<KeyValuePair<ushort, int>> batch = new List<KeyValuePair<ushort, int>>(entries.Count);
			foreach (CartEntry entry in entries)
			{
				batch.Add(new KeyValuePair<ushort, int>(entry.itemID, entry.count));
			}
			return p.Inv.CanAddBatch(batch);
		}
	}
}
