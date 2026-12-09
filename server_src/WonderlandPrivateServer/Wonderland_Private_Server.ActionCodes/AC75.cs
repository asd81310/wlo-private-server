using System;
using System.Collections.Generic;
using System.IO;
using DataFiles;
using Game;
using Network;
using Network.ActionCodes;

namespace Wonderland_Private_Server.ActionCodes
{
	public class AC75 : AC
	{
		private class MallItem
		{
			public ushort ItemID;
			public byte Count;
			public ushort Cost;
			public byte Discount;
			public byte Tag;
			public byte Category;
			public ushort Order;
		}

		// Official permanent catalog from https://wl.chinesegamer.net/mall_p1.asp (cla=1..4, 9, 10) + 遊樂代幣 (34007)
		// Verified against client/data/Item.Dat and aLogin.exe FUN_00631378.
		// Categories: 1=裝備屋, 2=武器屋, 3=道具屋, 5=傢俱屋; Tag: 1=推薦(cla=9), 2=最新(cla=10)
		private static readonly MallItem[] MallItems = new MallItem[46]
		{
			// Cat 1: 裝備屋 (cla=1)
			new MallItem { ItemID = 26018, Count = 1, Cost = 240, Discount = 0, Tag = 0, Category = 1, Order = 101 }, // 功夫裝禮盒
			new MallItem { ItemID = 26017, Count = 1, Cost = 240, Discount = 0, Tag = 0, Category = 1, Order = 102 }, // 紫翼服禮盒

			// Cat 2: 武器屋 (cla=2)
			new MallItem { ItemID = 26016, Count = 1, Cost = 240, Discount = 0, Tag = 0, Category = 2, Order = 201 }, // 黃金雙環禮盒

			// Cat 3: 道具屋 (cla=3, 38 official items + 34007)
			new MallItem { ItemID = 25536, Count = 1,   Cost = 300, Discount = 0, Tag = 0, Category = 3, Order = 301 }, // 睿智馬鞍
			new MallItem { ItemID = 25535, Count = 1,   Cost = 300, Discount = 0, Tag = 0, Category = 3, Order = 302 }, // 猛擊馬鞍
			new MallItem { ItemID = 25229, Count = 1,   Cost = 160, Discount = 0, Tag = 0, Category = 3, Order = 303 }, // 秤錘400t
			new MallItem { ItemID = 25230, Count = 1,   Cost = 200, Discount = 0, Tag = 0, Category = 3, Order = 304 }, // 秤錘600t
			new MallItem { ItemID = 25540, Count = 1,   Cost = 300, Discount = 0, Tag = 0, Category = 3, Order = 305 }, // 降敏馬鞍
			new MallItem { ItemID = 34073, Count = 20,  Cost = 2,   Discount = 0, Tag = 0, Category = 3, Order = 306 }, // 和平拉麵(20個)
			new MallItem { ItemID = 34015, Count = 1,   Cost = 15,  Discount = 0, Tag = 0, Category = 3, Order = 307 }, // 琉璃石袋
			new MallItem { ItemID = 34163, Count = 1,   Cost = 50,  Discount = 0, Tag = 0, Category = 3, Order = 308 }, // 神行卷軸(25次)
			new MallItem { ItemID = 34166, Count = 1,   Cost = 16,  Discount = 0, Tag = 0, Category = 3, Order = 309 }, // 延時鐘
			new MallItem { ItemID = 34167, Count = 1,   Cost = 35,  Discount = 0, Tag = 0, Category = 3, Order = 310 }, // 針線包
			new MallItem { ItemID = 33052, Count = 1,   Cost = 80,  Discount = 0, Tag = 0, Category = 3, Order = 311 }, // 制式手榴彈
			new MallItem { ItemID = 33053, Count = 1,   Cost = 96,  Discount = 0, Tag = 0, Category = 3, Order = 312 }, // 韓國辣年糕
			new MallItem { ItemID = 34164, Count = 1,   Cost = 6,   Discount = 0, Tag = 0, Category = 3, Order = 313 }, // 逃生按鈕(125次)
			new MallItem { ItemID = 34168, Count = 1,   Cost = 24,  Discount = 0, Tag = 0, Category = 3, Order = 314 }, // 時光斗篷(5次)
			new MallItem { ItemID = 34170, Count = 1,   Cost = 80,  Discount = 0, Tag = 0, Category = 3, Order = 315 }, // 武器鑄模
			new MallItem { ItemID = 34193, Count = 1,   Cost = 23,  Discount = 0, Tag = 1, Category = 3, Order = 316 }, // 聖水福袋
			new MallItem { ItemID = 25604, Count = 1,   Cost = 8,   Discount = 0, Tag = 0, Category = 3, Order = 317 }, // 快遞噴射器(250次)
			new MallItem { ItemID = 34169, Count = 1,   Cost = 5,   Discount = 0, Tag = 0, Category = 3, Order = 318 }, // 竹蜻蜓
			new MallItem { ItemID = 34171, Count = 1,   Cost = 26,  Discount = 0, Tag = 1, Category = 3, Order = 319 }, // 禮物福袋
			new MallItem { ItemID = 33054, Count = 1,   Cost = 56,  Discount = 0, Tag = 0, Category = 3, Order = 320 }, // 好孩子棒棒糖
			new MallItem { ItemID = 34172, Count = 1,   Cost = 60,  Discount = 0, Tag = 1, Category = 3, Order = 321 }, // 七彩寵物蛋
			new MallItem { ItemID = 33055, Count = 1,   Cost = 90,  Discount = 0, Tag = 0, Category = 3, Order = 322 }, // 強力保齡球
			new MallItem { ItemID = 34180, Count = 1,   Cost = 24,  Discount = 0, Tag = 0, Category = 3, Order = 323 }, // 經驗碼錶(25次)
			new MallItem { ItemID = 34192, Count = 1,   Cost = 45,  Discount = 0, Tag = 1, Category = 3, Order = 324 }, // 野戰福袋
			new MallItem { ItemID = 37257, Count = 1,   Cost = 70,  Discount = 0, Tag = 0, Category = 3, Order = 325 }, // 記憶晶片
			new MallItem { ItemID = 34181, Count = 1,   Cost = 35,  Discount = 0, Tag = 1, Category = 3, Order = 326 }, // 練功島招待卷
			new MallItem { ItemID = 34179, Count = 1,   Cost = 16,  Discount = 0, Tag = 1, Category = 3, Order = 327 }, // 放大鏡
			new MallItem { ItemID = 34198, Count = 1,   Cost = 22,  Discount = 0, Tag = 1, Category = 3, Order = 328 }, // 還原寶盒
			new MallItem { ItemID = 34194, Count = 1,   Cost = 150, Discount = 0, Tag = 2, Category = 3, Order = 329 }, // 包裝盒
			new MallItem { ItemID = 34196, Count = 1,   Cost = 120, Discount = 0, Tag = 2, Category = 3, Order = 330 }, // 離婚印章
			new MallItem { ItemID = 34199, Count = 1,   Cost = 48,  Discount = 0, Tag = 2, Category = 3, Order = 331 }, // 夥伴強化福袋
			new MallItem { ItemID = 34229, Count = 1,   Cost = 80,  Discount = 0, Tag = 1, Category = 3, Order = 332 }, // 夥伴裝備福袋
			new MallItem { ItemID = 34201, Count = 1,   Cost = 10,  Discount = 0, Tag = 1, Category = 3, Order = 333 }, // 變身福袋
			new MallItem { ItemID = 34233, Count = 5,   Cost = 2,   Discount = 0, Tag = 1, Category = 3, Order = 334 }, // 愛情花束(5個)
			new MallItem { ItemID = 34239, Count = 1,   Cost = 11,  Discount = 0, Tag = 1, Category = 3, Order = 335 }, // 惡魔鍛造卷軸
			new MallItem { ItemID = 35100, Count = 1,   Cost = 80,  Discount = 0, Tag = 1, Category = 3, Order = 336 }, // 練功組合包
			new MallItem { ItemID = 34248, Count = 1,   Cost = 29,  Discount = 0, Tag = 1, Category = 3, Order = 337 }, // 卷軸福袋
			new MallItem { ItemID = 35103, Count = 1,   Cost = 285, Discount = 0, Tag = 1, Category = 3, Order = 338 }, // 女僕組合包
			new MallItem { ItemID = 34007, Count = 10,  Cost = 50,  Discount = 0, Tag = 1, Category = 3, Order = 339 }, // 遊樂代幣(10個)

			// Cat 5: 傢俱屋 (cla=4)
			new MallItem { ItemID = 34175, Count = 1,   Cost = 40,  Discount = 0, Tag = 0, Category = 5, Order = 501 }, // 季節女僕裝
			new MallItem { ItemID = 34176, Count = 1,   Cost = 56,  Discount = 0, Tag = 0, Category = 5, Order = 502 }, // 兔子女僕裝
			new MallItem { ItemID = 34177, Count = 1,   Cost = 56,  Discount = 0, Tag = 0, Category = 5, Order = 503 }, // 小貓女僕裝
			new MallItem { ItemID = 39122, Count = 1,   Cost = 95,  Discount = 0, Tag = 1, Category = 5, Order = 504 }  // 大型瓦斯儲存槽
		};

		public override int ID
		{
			get
			{
				return 75;
			}
		}

		public override void ProcessPkt(Player r, RecievePacket p)
		{
			byte b = p.Unpack8();
			try
			{
				File.AppendAllText(System.ServerLog.LogPath("_ac75_debug.log"), string.Format("[{0}] AC75 sub={1}\r\n", DateTime.Now.ToString("HH:mm:ss"), b));
			}
			catch
			{
			}
			switch (b)
			{
			case 1:
			case 5:
				Buy(r, p);
				return;
			case 2:
			case 4:
				SendCatalogAndBalance(r);
				return;
			case 3:
				SendBalance(r);
				return;
			default:
				PacketTrace.Unhandled(r, p, "AC75 switch has no case for this sub");
				break;
			}
			r.Send(Tools.FromFormat("bb", 20, 8));
		}

		internal static SendPacket CatalogPacket()
		{
			SendPacket sendPacket = new SendPacket(17652);
			sendPacket.Pack8(75);
			sendPacket.Pack8(1);
			sendPacket.Pack16((ushort)MallItems.Length);
			MallItem[] mallItems = MallItems;
			foreach (MallItem mallItem in mallItems)
			{
				// FUN_00631378 reads 10-byte record:
				// +0: ItemID(2), +2: Count(1), +3: Cost(2), +5: Discount(1), +6: Tag(1), +7: Category(1), +8: Order(2)
				sendPacket.Pack16(mallItem.ItemID);
				sendPacket.Pack8(mallItem.Count);
				sendPacket.Pack16(mallItem.Cost);
				sendPacket.Pack8(mallItem.Discount);
				sendPacket.Pack8(mallItem.Tag);
				sendPacket.Pack8(mallItem.Category);
				sendPacket.Pack16(mallItem.Order);
			}
			return sendPacket;
		}

		internal static SendPacket BalancePacket(byte sub, int points)
		{
			SendPacket sendPacket = new SendPacket(17652);
			sendPacket.Pack8(75);
			sendPacket.Pack8(sub);
			sendPacket.Pack32((uint)Math.Max(0, points));
			sendPacket.Pack32(0u);
			sendPacket.Pack16(0);
			sendPacket.Pack8(0);
			return sendPacket;
		}

		internal static void SendCatalogAndBalance(Player r)
		{
			r.Send(CatalogPacket());
			r.Send(Tools.FromFormat("bbb", 75, 7, 1));
			SendBalance(r);
		}

		internal static void SendBalance(Player r)
		{
			int num = 0;
			try
			{
				num = ((r.UserAcc != null) ? r.UserAcc.IM : 0);
			}
			catch
			{
				num = 0;
			}
			r.Send(BalancePacket(3, num));
			r.Send(BalancePacket(9, num));
		}

		internal static bool DeductIM(Player r, int cost)
		{
			if (r == null || r.UserAcc == null || cost < 0)
			{
				return false;
			}
			int cur = r.UserAcc.IM;
			if (cur < cost)
			{
				SendBalance(r);
				return false;
			}
			if (cost == 0)
			{
				return true;
			}
			int newIm = cur - cost;
			bool dbOk = false;
			try
			{
				dbOk = (cGlobal.gUserDataBase != null) && cGlobal.gUserDataBase.UpdateUser(r.UserAcc.DataBaseID, null, newIm);
			}
			catch (Exception ex)
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac75_debug.log"), string.Format("[{0}] DeductIM DB EX {1}\r\n", DateTime.Now.ToString("HH:mm:ss"), ex.Message));
				}
				catch
				{
				}
				dbOk = false;
			}
			if (!dbOk)
			{
				SendBalance(r);
				return false;
			}
			r.UserAcc.IM = newIm;
			SendBalance(r);
			return true;
		}

		internal static bool AddIM(Player r, int delta)
		{
			if (r == null || r.UserAcc == null)
			{
				return false;
			}
			long sum = (long)r.UserAcc.IM + (long)delta;
			if (sum < 0L) sum = 0L;
			if (sum > 2000000000L) sum = 2000000000L;
			int newIm = (int)sum;
			bool dbOk = false;
			try
			{
				dbOk = (cGlobal.gUserDataBase != null) && cGlobal.gUserDataBase.UpdateUser(r.UserAcc.DataBaseID, null, newIm);
			}
			catch
			{
				dbOk = false;
			}
			if (!dbOk)
			{
				SendBalance(r);
				return false;
			}
			r.UserAcc.IM = newIm;
			SendBalance(r);
			return true;
		}

		private void Buy(Player r, RecievePacket p)
		{
			if (r == null || r.UserAcc == null || r.Inv == null)
			{
				return;
			}
			byte b = 0;
			try
			{
				b = p.Unpack8();
			}
			catch
			{
			}
			if (b < 1 || b > 7 || p.GetPtr() + b * 6 > p.Count)
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac75_debug.log"), string.Format("[{0}] buy bad rows={1}\r\n", DateTime.Now.ToString("HH:mm:ss"), b));
				}
				catch
				{
				}
				r.Send(Tools.FromFormat("bb", 20, 8));
				return;
			}
			List<Tuple<MallItem, byte>> list = new List<Tuple<MallItem, byte>>();
			long num = 0L;
			for (int i = 0; i < b; i++)
			{
				ushort num2 = p.Unpack16();
				byte b2 = p.Unpack8();
				byte b3 = p.Unpack8();
				ushort num3 = p.Unpack16();
				MallItem mallItem = null;
				MallItem[] mallItems = MallItems;
				foreach (MallItem mallItem2 in mallItems)
				{
					if (mallItem2.ItemID == num2)
					{
						mallItem = mallItem2;
						break;
					}
				}
				if (mallItem == null || b3 == 0)
				{
					try
					{
						File.AppendAllText(System.ServerLog.LogPath("_ac75_debug.log"), string.Format("[{0}] buy reject unknown item={1} cat={2} qty={3} order={4}\r\n", DateTime.Now.ToString("HH:mm:ss"), num2, b2, b3, num3));
					}
					catch
					{
					}
					Receipt(r, list, false);
					return;
				}
				num += (long)mallItem.Cost * (long)b3;
				list.Add(Tuple.Create(mallItem, b3));
			}
			int num4 = 0;
			try
			{
				num4 = r.UserAcc.IM;
			}
			catch
			{
				num4 = 0;
			}
			if (num4 < num || num > int.MaxValue)
			{
				Receipt(r, list, false);
				SendBalance(r);
				return;
			}
			List<KeyValuePair<ushort, int>> batch = new List<KeyValuePair<ushort, int>>(list.Count);
			foreach (Tuple<MallItem, byte> item in list)
			{
				PhxItemInfo phxItemInfo = null;
				try
				{
					phxItemInfo = cGlobal.ItemDatManager.GetItemByID(item.Item1.ItemID);
				}
				catch
				{
					phxItemInfo = null;
				}
				if (phxItemInfo == null || phxItemInfo.ItemID == 0)
				{
					try
					{
						File.AppendAllText(System.ServerLog.LogPath("_ac75_debug.log"), string.Format("[{0}] buy reject missing itemid={1}\r\n", DateTime.Now.ToString("HH:mm:ss"), item.Item1.ItemID));
					}
					catch
					{
					}
					Receipt(r, list, false);
					return;
				}
				int grantCount = Math.Max(1, (int)item.Item1.Count) * (int)item.Item2;
				batch.Add(new KeyValuePair<ushort, int>(item.Item1.ItemID, grantCount));
			}
			if (!r.Inv.CanAddBatch(batch))
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac75_debug.log"), string.Format("[{0}] buy reject insufficient bag space\r\n", DateTime.Now.ToString("HH:mm:ss")));
				}
				catch
				{
				}
				Receipt(r, list, false);
				SendBalance(r);
				return;
			}
			if (!DeductIM(r, (int)num))
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac75_debug.log"), string.Format("[{0}] buy DB update FAIL -> abort without deducting\r\n", DateTime.Now.ToString("HH:mm:ss")));
				}
				catch
				{
				}
				Receipt(r, list, false);
				return;
			}
			try
			{
				File.AppendAllText(System.ServerLog.LogPath("_ac75_debug.log"), string.Format("[{0}] buy deduct im={1} total={2}\r\n", DateTime.Now.ToString("HH:mm:ss"), r.UserAcc.IM, num));
			}
			catch
			{
			}
			foreach (KeyValuePair<ushort, int> grant in batch)
			{
				int rem = grant.Value;
				while (rem > 0)
				{
					byte chunk = (byte)Math.Min(rem, 255);
					r.Inv.AddItem(grant.Key, chunk);
					rem -= chunk;
				}
			}
			Receipt(r, list, true);
			SendBalance(r);
		}

		private void Receipt(Player r, List<Tuple<MallItem, byte>> cart, bool success)
		{
			byte nVal = (byte)(success ? 1u : 0u);
			foreach (Tuple<MallItem, byte> item in cart)
			{
				SendPacket sendPacket = new SendPacket(17652);
				sendPacket.Pack8(75);
				sendPacket.Pack8(4);
				sendPacket.Pack16(item.Item1.ItemID);
				sendPacket.Pack8(item.Item1.Category);
				sendPacket.Pack8(item.Item2);
				sendPacket.Pack16(item.Item1.Order);
				sendPacket.Pack8(nVal);
				r.Send(sendPacket);
			}
		}
	}
}
