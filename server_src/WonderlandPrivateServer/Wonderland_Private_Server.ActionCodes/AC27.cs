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
		}

		private const int BagSize = 50;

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
					break;
			}
		}

		private void Buy(Player p, RecievePacket r)
		{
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
			byte[] p2 = r.Buffer.Skip(6).ToArray();
			byte result = 1;
			List<CartEntry> list = DecodeCart(p2);
			if (list == null)
			{
				LogBuy(p2, list, 0uL, result);
				ReplyBuy(p, result);
				return;
			}
			Dictionary<ushort, ushort> dictionary = CurrentShopItems(p);
			if (dictionary.Count == 0)
			{
				LogBuy(p2, list, 0uL, result);
				ReplyBuy(p, result);
				return;
			}
			ulong num = 0uL;
			foreach (CartEntry item in list)
			{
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
					LogBuy(p2, list, num, result);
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
					LogBuy(p2, list, num, result);
					ReplyBuy(p, result);
					return;
				}
				ItemPriceInfo itemPriceInfo = ItemDatLoader.Get(value);
				if (itemPriceInfo == null || itemPriceInfo.BuyPrice == 0)
				{
					LogBuy(p2, list, num, result);
					ReplyBuy(p, result);
					return;
				}
				uint num2 = itemPriceInfo.BuyPrice;
				num += (ulong)((long)num2 * (long)item.count);
				item.itemID = value;
			}
			if (num > 999999)
			{
				LogBuy(p2, list, num, 2);
				ReplyBuy(p, 2);
				return;
			}
			if (p.Gold < num)
			{
				LogBuy(p2, list, num, 2);
				ReplyBuy(p, 2);
				return;
			}
			if (!HasSpace(p, list))
			{
				LogBuy(p2, list, num, 3);
				ReplyBuy(p, 3);
				return;
			}
			if (!p.TakeGold((int)num))
			{
				LogBuy(p2, list, num, 2);
				ReplyBuy(p, 2);
				return;
			}
			p.SendGold();
			foreach (CartEntry item3 in list)
			{
				p.Inv.AddItem(item3.itemID, item3.count);
			}
			if (Game.Player.OnPlayerDirty != null && p.CharID > 0)
			{
				Game.Player.OnPlayerDirty(p.CharID, p);
			}
			LogBuy(p2, list, num, 0);
			ReplyBuy(p, 0);
		}

		private static void LogBuy(byte[] raw, List<CartEntry> list, ulong totalGold, byte res)
		{
			try
			{
				int count = (list != null) ? list.Count : 0;
				File.AppendAllText(System.ServerLog.LogPath("_ac27_debug.log"),
					string.Format("[{0}] BuyInner raw=[{1}] count={2} totalGold={3} result={4}\r\n",
						DateTime.Now.ToString("HH:mm:ss"),
						BitConverter.ToString(raw), count, totalGold, res));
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
			if (p == null || p.Inv == null || slots == null)
			{
				return 4;
			}
			if (slots.Length > 50)
			{
				return 3;
			}
			bool[] array = new bool[51];
			List<byte> resolvedSlots = new List<byte>(slots.Length);
			ulong num = 0uL;
			foreach (byte rawSlot in slots)
			{
				if (rawSlot < 1 || rawSlot > 50)
				{
					return 4;
				}
				byte b = rawSlot;
				InvItem rawInv = p.Inv[b];
				if (rawInv != null && rawInv.ItemID == 0 && rawInv.Parent >= 1 && rawInv.Parent <= 50)
				{
					b = rawInv.Parent;
				}
				if (array[b])
				{
					return 4;
				}
				array[b] = true;
				resolvedSlots.Add(b);
				InvItem invItem = p.Inv[b];
				if (invItem == null || invItem.ItemID == 0 || invItem.Ammt == 0)
				{
					return 2;
				}
				ItemPriceInfo itemPriceInfo = ItemDatLoader.Get(invItem.ItemID);
				uint num2 = ((itemPriceInfo == null) ? 0u : itemPriceInfo.SellPrice);
				if (num2 == 0)
				{
					if (!invItem.Dropable)
					{
						return 2;
					}
					num2 = 1u;
				}
				num += (ulong)((long)num2 * (long)invItem.Ammt);
			}
			if (num > 999999 || p.Gold + num > 999999)
			{
				return 1;
			}
			if (!p.AddGold((int)num))
			{
				return 1;
			}
			p.SendGold();
			for (int i = 0; i < resolvedSlots.Count; i++)
			{
				byte rs = resolvedSlots[i];
				InvItem toRem = p.Inv[rs];
				if (toRem != null && toRem.Ammt > 0)
				{
					p.Inv.RemoveItem(rs, toRem.Ammt);
				}
			}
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
			if (p.Length == 0)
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
			if ((p.Length - num2) / num > 10)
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
				if (num3 == 0 || b == 0)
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
