using System;
using System.Collections.Generic;
using System.IO;
using DataFiles;
using Game;
using Game.Code;
using Network;
using Network.ActionCodes;
using Server;

namespace Wonderland_Private_Server.ActionCodes
{
	public sealed class MallCatalogEntry
	{
		public ushort ItemID;
		public string Name;
		public byte Count;
		public ushort Cost;
		public byte Discount;
		public byte Tag;
		public byte Category;
		public ushort Order;
	}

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
		private static readonly MallItem[] DefaultMallItems = new MallItem[46]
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

		private const byte MaxBuyQtyPerRow = 50;

		private static readonly object _catalogLock = new object();
		private static MallItem[] _baseCatalog = DefaultMallItems;
		private static MallItem[] _dailyCatalog = new MallItem[0];
		private static MallItem[] _effectiveCatalog = DefaultMallItems;
		private static string _catalogCsvPath;

		private static void RebuildEffectiveCatalogLocked()
		{
			MallItem[] baseItems = _baseCatalog ?? DefaultMallItems;
			MallItem[] dailyItems = _dailyCatalog;
			if (dailyItems == null || dailyItems.Length == 0)
			{
				_effectiveCatalog = baseItems;
				return;
			}
			HashSet<ushort> baseIds = new HashSet<ushort>();
			for (int i = 0; i < baseItems.Length; i++)
			{
				if (baseItems[i] != null && baseItems[i].ItemID > 0)
				{
					baseIds.Add(baseItems[i].ItemID);
				}
			}
			List<MallItem> merged = new List<MallItem>(dailyItems.Length + baseItems.Length);
			HashSet<ushort> dailySeen = new HashSet<ushort>();
			for (int i = 0; i < dailyItems.Length; i++)
			{
				MallItem d = dailyItems[i];
				if (d == null || d.ItemID == 0) continue;
				if (baseIds.Contains(d.ItemID)) continue;
				if (!dailySeen.Add(d.ItemID)) continue;
				merged.Add(d);
			}
			for (int i = 0; i < baseItems.Length; i++)
			{
				if (baseItems[i] != null)
				{
					merged.Add(baseItems[i]);
				}
			}
			_effectiveCatalog = merged.ToArray();
		}

		private static MallItem[] GetEffectiveCatalog()
		{
			return _effectiveCatalog ?? DefaultMallItems;
		}

		public static HashSet<ushort> GetPermanentCatalogItemIds()
		{
			MallItem[] snap;
			lock (_catalogLock)
			{
				snap = _baseCatalog ?? DefaultMallItems;
			}
			HashSet<ushort> ids = new HashSet<ushort>();
			for (int i = 0; i < snap.Length; i++)
			{
				if (snap[i] != null && snap[i].ItemID > 0)
				{
					ids.Add(snap[i].ItemID);
				}
			}
			return ids;
		}

		public static void SetDailyCatalog(List<MallCatalogEntry> entries)
		{
			List<MallItem> nextDaily = new List<MallItem>();
			if (entries != null)
			{
				for (int i = 0; i < entries.Count; i++)
				{
					MallCatalogEntry e = entries[i];
					if (e == null || e.ItemID == 0) continue;
					ushort order = (e.Order > 0) ? e.Order : (ushort)(nextDaily.Count + 1);
					nextDaily.Add(new MallItem
					{
						ItemID = e.ItemID,
						Count = 1,
						Cost = e.Cost,
						Discount = 0,
						Tag = 2,
						Category = 3,
						Order = order
					});
				}
			}
			lock (_catalogLock)
			{
				_dailyCatalog = nextDaily.ToArray();
				RebuildEffectiveCatalogLocked();
			}
		}

		public static string CatalogCsvPath
		{
			get { return _catalogCsvPath; }
		}

		private static bool IsPlayerBusy(Player r)
		{
			if (r == null) return true;
			if (r.MyBattle != null) return true;
			if (r.CharID > 0 && BattleManager.IsInBattle(r.CharID)) return true;
			if (r.CharID > 0 && TradeManager.IsInTrade(r.CharID)) return true;
			return false;
		}

		public static int CatalogCount
		{
			get
			{
				return GetEffectiveCatalog().Length;
			}
		}

		public static IEnumerable<ushort> GetCatalogItemIds()
		{
			MallItem[] cur = GetEffectiveCatalog();
			for (int i = 0; i < cur.Length; i++)
			{
				yield return cur[i].ItemID;
			}
		}

		public static int LoadCatalog(string csvPath)
		{
			if (!string.IsNullOrEmpty(csvPath))
			{
				_catalogCsvPath = csvPath;
			}
			if (string.IsNullOrEmpty(csvPath) || !File.Exists(csvPath))
			{
				lock (_catalogLock)
				{
					_baseCatalog = DefaultMallItems;
					RebuildEffectiveCatalogLocked();
					return _baseCatalog.Length;
				}
			}
			try
			{
				string[] lines = File.ReadAllLines(csvPath, global::System.Text.Encoding.UTF8);
				List<MallItem> loaded = new List<MallItem>();
				for (int i = 0; i < lines.Length; i++)
				{
					string line = (lines[i] != null) ? lines[i].Trim() : "";
					if (line.Length == 0 || line.StartsWith("#")) continue;
					string[] parts = line.Split(',');
					if (parts.Length < 7) continue;
					ushort itemId, cost, order;
					byte count, discount, tag, cat;
					if (!ushort.TryParse(parts[0].Trim(), out itemId) || itemId == 0) continue;
					if (!byte.TryParse(parts[1].Trim(), out count) || count == 0) count = 1;
					if (!ushort.TryParse(parts[2].Trim(), out cost)) continue;
					if (!byte.TryParse(parts[3].Trim(), out discount)) discount = 0;
					if (!byte.TryParse(parts[4].Trim(), out tag)) tag = 0;
					if (!byte.TryParse(parts[5].Trim(), out cat)) cat = 3;
					if (!ushort.TryParse(parts[6].Trim(), out order) || order == 0) order = (ushort)(loaded.Count + 1);
					loaded.Add(new MallItem
					{
						ItemID = itemId,
						Count = count,
						Cost = cost,
						Discount = discount,
						Tag = tag,
						Category = cat,
						Order = order
					});
				}
				lock (_catalogLock)
				{
					if (loaded.Count > 0)
					{
						_baseCatalog = loaded.ToArray();
					}
					else
					{
						_baseCatalog = DefaultMallItems;
					}
					RebuildEffectiveCatalogLocked();
				}
			}
			catch
			{
				lock (_catalogLock)
				{
					_baseCatalog = DefaultMallItems;
					RebuildEffectiveCatalogLocked();
				}
			}
			lock (_catalogLock)
			{
				return _baseCatalog.Length;
			}
		}

		public static List<MallCatalogEntry> GetMallCatalogSnapshot()
		{
			MallItem[] snap;
			lock (_catalogLock)
			{
				snap = _baseCatalog ?? DefaultMallItems;
			}
			List<MallCatalogEntry> result = new List<MallCatalogEntry>(snap.Length);
			for (int i = 0; i < snap.Length; i++)
			{
				MallItem m = snap[i];
				if (m == null) continue;
				ItemPriceInfo info = ItemDatLoader.Get(m.ItemID);
				string itemName = (info != null && !string.IsNullOrEmpty(info.Name)) ? info.Name.Trim() : "";
				result.Add(new MallCatalogEntry
				{
					ItemID = m.ItemID,
					Name = itemName,
					Count = m.Count,
					Cost = m.Cost,
					Discount = m.Discount,
					Tag = m.Tag,
					Category = m.Category,
					Order = m.Order
				});
			}
			return result;
		}

		public static bool SaveAndReloadCatalog(List<MallCatalogEntry> entries, string csvPath)
		{
			if (entries == null || entries.Count == 0)
			{
				return false;
			}
			List<MallItem> nextList = new List<MallItem>(entries.Count);
			global::System.Text.StringBuilder sb = new global::System.Text.StringBuilder();
			sb.AppendLine("# WLO Item Mall Catalog Configuration");
			sb.AppendLine("# Format: ItemID,Count,Cost,Discount,Tag,Category,Order,Comment");
			sb.AppendLine("# Category: 1=裝備屋, 2=武器屋, 3=道具屋, 5=傢俱屋");
			sb.AppendLine("# Tag: 0=一般, 1=推薦, 2=最新");
			sb.AppendLine();
			for (int i = 0; i < entries.Count; i++)
			{
				MallCatalogEntry e = entries[i];
				if (e == null || e.ItemID == 0) continue;
				byte count = (e.Count == 0) ? (byte)1 : e.Count;
				byte cat = (e.Category == 0) ? (byte)3 : e.Category;
				ushort order = (e.Order == 0) ? (ushort)(nextList.Count + 1) : e.Order;
				MallItem mi = new MallItem
				{
					ItemID = e.ItemID,
					Count = count,
					Cost = e.Cost,
					Discount = e.Discount,
					Tag = e.Tag,
					Category = cat,
					Order = order
				};
				nextList.Add(mi);
				string comment = e.Name;
				if (string.IsNullOrEmpty(comment))
				{
					ItemPriceInfo info = ItemDatLoader.Get(e.ItemID);
					comment = (info != null && !string.IsNullOrEmpty(info.Name)) ? info.Name.Trim() : "";
				}
				comment = comment.Replace(",", " ").Replace("\r", "").Replace("\n", "");
				sb.AppendFormat("{0},{1},{2},{3},{4},{5},{6},{7}\n",
					mi.ItemID, mi.Count, mi.Cost, mi.Discount, mi.Tag, mi.Category, mi.Order, comment);
			}
			if (nextList.Count == 0)
			{
				return false;
			}
			string targetPath = !string.IsNullOrEmpty(csvPath) ? csvPath : _catalogCsvPath;
			if (string.IsNullOrEmpty(targetPath))
			{
				targetPath = Path.Combine(Path.Combine(Environment.CurrentDirectory, "Data"), "mall.csv");
			}
			try
			{
				string dir = Path.GetDirectoryName(targetPath);
				if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
				{
					Directory.CreateDirectory(dir);
				}
				string tmpPath = targetPath + ".tmp";
				File.WriteAllText(tmpPath, sb.ToString(), new global::System.Text.UTF8Encoding(false));
				File.Copy(tmpPath, targetPath, true);
				try { File.Delete(tmpPath); } catch { }
			}
			catch
			{
				return false;
			}
			lock (_catalogLock)
			{
				_baseCatalog = nextList.ToArray();
				RebuildEffectiveCatalogLocked();
			}
			try { DailyMallManager.OnPermanentCatalogChanged(); } catch { }
			return true;
		}

		public override int ID
		{
			get
			{
				return 75;
			}
		}

		public override void ProcessPkt(Player r, RecievePacket p)
		{
			if (r == null || p == null || p.Buffer == null || p.GetPtr() >= p.Count)
			{
				return;
			}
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
				SendCatalogAndBalance(r);
				return;
			case 4:
				OpenGameRoomMachine(r, p);
				return;
			case 3:
				MallUpgrade(r, p);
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
			MallItem[] mallItems = GetEffectiveCatalog();
			sendPacket.Pack16((ushort)mallItems.Length);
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
			if (r == null) return;
			r.Send(CatalogPacket());
			r.Send(Tools.FromFormat("bbb", 75, 7, 1));
			SendBalance(r);
		}

		internal static void SendBalance(Player r)
		{
			if (r == null) return;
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
			lock (r.UserAcc)
			{
				int cur = r.UserAcc.IM;
				if (cur < 0 || cur < cost)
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
		}

		internal static bool AddIM(Player r, int delta)
		{
			if (r == null || r.UserAcc == null)
			{
				return false;
			}
			lock (r.UserAcc)
			{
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
		}

		internal static bool RefundImOrLog(Player r, int amount, string context)
		{
			if (amount <= 0)
			{
				return true;
			}
			bool ok = AddIM(r, amount);
			if (!ok)
			{
				try
				{
					uint cid = (r != null) ? r.CharID : 0u;
					File.AppendAllText(System.ServerLog.LogPath("_ac75_debug.log"),
						string.Format("[{0}] [CRITICAL] RefundImOrLog FAILED ctx={1} char={2} amount={3}\r\n",
							DateTime.Now.ToString("HH:mm:ss"), context ?? "", cid, amount));
				}
				catch
				{
				}
			}
			return ok;
		}

		public static bool TryParsePlusUpgradeName(string name, out string baseName, out int curTier, out bool usedFullWidthPlus, out bool usedFullWidthDigits)
		{
			baseName = "";
			curTier = 0;
			usedFullWidthPlus = false;
			usedFullWidthDigits = false;
			if (string.IsNullOrEmpty(name))
			{
				return false;
			}
			string trimmed = name.Trim();
			if (trimmed.Length == 0)
			{
				return false;
			}
			baseName = trimmed;
			int halfIdx = trimmed.LastIndexOf('+');
			int fullIdx = trimmed.LastIndexOf('＋'); // 全形 ＋
			int plusIdx = (halfIdx > fullIdx) ? halfIdx : fullIdx;
			if (plusIdx <= 0 || plusIdx >= trimmed.Length - 1)
			{
				return true;
			}
			string suffix = trimmed.Substring(plusIdx + 1).Trim();
			if (suffix.Length == 0)
			{
				return true;
			}
			int val = 0;
			bool anyFullDigit = false;
			for (int i = 0; i < suffix.Length; i++)
			{
				char ch = suffix[i];
				int digit;
				if (ch >= '0' && ch <= '9')
				{
					digit = ch - '0';
				}
				else if (ch >= '０' && ch <= '９')
				{
					digit = ch - '０';
					anyFullDigit = true;
				}
				else
				{
					return true;
				}
				if (val > 10000)
				{
					return true;
				}
				val = val * 10 + digit;
			}
			if (val > 0)
			{
				curTier = val;
				baseName = trimmed.Substring(0, plusIdx).TrimEnd();
				usedFullWidthPlus = (trimmed[plusIdx] == '＋');
				usedFullWidthDigits = anyFullDigit;
			}
			return true;
		}

		private static string ToFullWidthDigits(int number)
		{
			string s = number.ToString();
			char[] chars = new char[s.Length];
			for (int i = 0; i < s.Length; i++)
			{
				char ch = s[i];
				chars[i] = (ch >= '0' && ch <= '9') ? (char)('０' + (ch - '0')) : ch;
			}
			return new string(chars);
		}

		public static ushort ResolveNextPlusUpgradeItemId(string name)
		{
			string baseName;
			int curTier;
			bool usedFullPlus;
			bool usedFullDigits;
			if (!TryParsePlusUpgradeName(name, out baseName, out curTier, out usedFullPlus, out usedFullDigits) ||
				string.IsNullOrEmpty(baseName))
			{
				return 0;
			}
			int nextTier = curTier + 1;
			string halfDigits = nextTier.ToString();
			string fullDigits = ToFullWidthDigits(nextTier);

			string preferredPlus = usedFullPlus ? "＋" : "+";
			string preferredDigits = usedFullDigits ? fullDigits : halfDigits;
			string[] candidates = new string[]
			{
				baseName + preferredPlus + preferredDigits,
				baseName + "+" + halfDigits,
				baseName + "＋" + fullDigits,
				baseName + "＋" + halfDigits,
				baseName + "+" + fullDigits
			};
			for (int i = 0; i < candidates.Length; i++)
			{
				ushort found = ItemDatLoader.FindByName(candidates[i]);
				if (found != 0)
				{
					return found;
				}
			}
			return 0;
		}

		private void MallUpgrade(Player r, RecievePacket p)
		{
			if (r == null || r.Inv == null)
			{
				return;
			}
			if (p == null || p.Buffer == null || p.GetPtr() >= p.Count)
			{
				SendBalance(r);
				return;
			}
			if (IsPlayerBusy(r))
			{
				r.Send(Tools.FromFormat("bbb", 75, 6, 7));
				return;
			}
			try
			{
			byte slot = p.Unpack8();
			if (slot < 1 || slot > 50)
			{
				r.Send(Tools.FromFormat("bbb", 75, 6, 7));
				return;
			}
			InvItem rawSlot = r.Inv[slot];
			if (rawSlot != null && rawSlot.ItemID == 0 && rawSlot.Parent >= 1 && rawSlot.Parent <= 50)
			{
				slot = rawSlot.Parent;
			}
			InvItem eq = r.Inv[slot];
			if (eq == null || eq.ItemID == 0 || eq.Ammt == 0 || (byte)eq.Wear_At < 1 || (byte)eq.Wear_At > 6)
			{
				r.Send(Tools.FromFormat("bbb", 75, 6, 7));
				return;
			}

			ItemPriceInfo info = ItemDatLoader.Get(eq.ItemID);
			string name = (info != null && !string.IsNullOrEmpty(info.Name)) ? info.Name.Trim() : "";
			string parsedBaseName;
			int curTier;
			bool parsedFullPlus;
			bool parsedFullDigits;
			TryParsePlusUpgradeName(name, out parsedBaseName, out curTier, out parsedFullPlus, out parsedFullDigits);
			ushort nextId = ResolveNextPlusUpgradeItemId(name);

			// Case A: Mall +N upgrade chain using 30101 (強化卷)
			if (nextId != 0)
			{
				byte scrollSlot = 0;
				for (byte s = 1; s <= 50; s++)
				{
					if (r.Inv[s] != null && r.Inv[s].ItemID == 30101 && r.Inv[s].Ammt > 0)
					{
						scrollSlot = s;
						break;
					}
				}
				if (scrollSlot == 0)
				{
					r.Send(Tools.FromFormat("bbb", 75, 6, 5)); // 擁有強化卷不足,無法進行強化
					return;
				}
				byte savedForge = eq.Forge;
				ushort savedSocket = eq.SocketID;
				byte savedBomb = eq.BombID;
				ushort savedSew = eq.SewID;
				InvItem removedScroll = r.Inv.RemoveItem(scrollSlot, 1, true);
				if (removedScroll == null || removedScroll.ItemID == 0)
				{
					r.Send(Tools.FromFormat("bbb", 75, 6, 5));
					return;
				}
				InvItem removedEq = r.Inv.RemoveItem(slot, 1, true);
				if (removedEq == null || removedEq.ItemID == 0)
				{
					if (r.Inv.AddItem(removedScroll, scrollSlot, true) <= 0)
					{
						r.Inv.AddItem(removedScroll, 0, true);
					}
					r.Send(Tools.FromFormat("bbb", 75, 6, 7));
					return;
				}
				int added = 0;
				PhxItemInfo nextInfo = (cGlobal.ItemDatManager != null) ? cGlobal.ItemDatManager.GetItemByID(nextId) : null;
				if (nextInfo != null && nextInfo.ItemID != 0)
				{
					InvItem upgraded = new InvItem();
					upgraded.CopyFrom(nextInfo);
					upgraded.Ammt = 1;
					upgraded.Forge = savedForge;
					upgraded.SocketID = savedSocket;
					upgraded.BombID = savedBomb;
					upgraded.SewID = savedSew;
					added = r.Inv.AddItem(upgraded, 0, true);
				}
				else
				{
					InvItem upgraded = new InvItem();
					upgraded.CopyFrom(new PhxItemInfo { ItemID = nextId });
					upgraded.Ammt = 1;
					upgraded.Forge = savedForge;
					upgraded.SocketID = savedSocket;
					upgraded.BombID = savedBomb;
					upgraded.SewID = savedSew;
					added = r.Inv.AddItem(upgraded, 0, true);
				}
				if (added <= 0)
				{
					removedEq.Forge = savedForge;
					removedEq.SocketID = savedSocket;
					removedEq.BombID = savedBomb;
					removedEq.SewID = savedSew;
					if (r.Inv.AddItem(removedEq, slot, true) <= 0)
					{
						r.Inv.AddItem(removedEq, 0, true);
					}
					if (r.Inv.AddItem(removedScroll, scrollSlot, true) <= 0)
					{
						r.Inv.AddItem(removedScroll, 0, true);
					}
					r.Send(Tools.FromFormat("bbb", 75, 6, 7)); // 強化失敗
					return;
				}
				r.Send(Tools.FromFormat("bbb", 75, 6, 6)); // 強化成功
				if (Player.OnPlayerDirty != null && r.CharID > 0)
				{
					Player.OnPlayerDirty(r.CharID, r);
				}
				return;
			}

			// Case B: Already at max Mall +N tier
			if (curTier > 0)
			{
				r.Send(Tools.FromFormat("bbb", 75, 6, 7)); // 強化失敗
				return;
			}

			// Case C: Normal equipment Mall Forge with IM points (10 IM)
			const int ForgeCostIM = 10;
			const byte MaxForge = 200;
			if (eq.Forge >= MaxForge)
			{
				SendMallNotice(r, "[鍛造] 該裝備已達最高鍛造等級 (+200)");
				r.Send(Tools.FromFormat("bbb", 75, 6, 2)); // 鍛造失敗
				return;
			}
			if (r.UserAcc == null || r.UserAcc.IM < ForgeCostIM || !DeductIM(r, ForgeCostIM))
			{
				r.Send(Tools.FromFormat("bbb", 75, 6, 4)); // 擁有點數不足,鍛造失敗
				return;
			}
			eq.Forge++;
			r.Send(Tools.FromFormat("bbbbbb", 75, 6, 1, slot, eq.Forge, eq.BombID)); // 鍛造成功
			if (Player.OnPlayerDirty != null && r.CharID > 0)
			{
				Player.OnPlayerDirty(r.CharID, r);
			}
			}
			catch (Exception ex)
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac75_debug.log"),
						string.Format("[{0}] MallUpgrade EX char={1} {2}\r\n", DateTime.Now.ToString("HH:mm:ss"), r.CharID, ex.Message));
				}
				catch
				{
				}
				r.Send(Tools.FromFormat("bbb", 75, 6, 7));
			}
		}

		private void OpenGameRoomMachine(Player r, RecievePacket p)
		{
			if (r == null)
			{
				return;
			}
			if (p == null || p.Buffer == null || p.GetPtr() >= p.Count)
			{
				SendCatalogAndBalance(r);
				return;
			}
			byte machineType = p.Unpack8();
			if (machineType < 6 || machineType > 22)
			{
				SendCatalogAndBalance(r);
				return;
			}
			if (IsPlayerBusy(r))
			{
				SendMallNotice(r, "[遊戲屋] 戰鬥中或交易中無法開啟小遊戲！");
				r.Send(Tools.FromFormat("bb", 20, 8));
				return;
			}
			byte prevMachine = 0;
			if (r.CharID > 0 && AC57.HasActiveMiniGame(r.CharID, out prevMachine))
			{
				AC71.ClearFlipCardSession(r.CharID);
				r.Send(Tools.FromFormat("bb", 57, 2));
			}
			r.Send(Tools.FromFormat("bbbWb", 57, 1, machineType, (ushort)10000, (byte)1));
			if (r.CharID > 0)
			{
				AC57.TrackMiniGameOpen(r.CharID, machineType);
			}
			AC57.LogPlayground(string.Format("MallGameRoomOpen char={0} type={1} prev={2}", r.CharID, machineType, prevMachine));
		}

		private void Buy(Player r, RecievePacket p)
		{
			if (r == null || p == null || p.Buffer == null)
			{
				return;
			}
			if (r.UserAcc == null || r.Inv == null)
			{
				r.Send(Tools.FromFormat("bb", 20, 8));
				SendBalance(r);
				return;
			}
			if (p.GetPtr() >= p.Count)
			{
				r.Send(Tools.FromFormat("bb", 20, 8));
				return;
			}
			byte b = p.Unpack8();
			if (b < 1 || b > 7 || (long)p.GetPtr() + (long)b * 6L > (long)p.Count)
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
			List<RawCartRow> rawRows = new List<RawCartRow>(b);
			for (int i = 0; i < b; i++)
			{
				RawCartRow row = new RawCartRow();
				row.ItemID = p.Unpack16();
				row.Category = p.Unpack8();
				row.Qty = p.Unpack8();
				row.Order = p.Unpack16();
				rawRows.Add(row);
			}
			if (IsPlayerBusy(r))
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac75_debug.log"), string.Format("[{0}] buy reject busy char={1}\r\n", DateTime.Now.ToString("HH:mm:ss"), r.CharID));
				}
				catch
				{
				}
				SendRawFailReceipts(r, rawRows);
				SendMallNotice(r, "[商城] 戰鬥或交易中無法購買商城商品！");
				SendBalance(r);
				r.Send(Tools.FromFormat("bb", 20, 8));
				return;
			}
			List<Tuple<MallItem, byte>> list = new List<Tuple<MallItem, byte>>();
			long num = 0L;
			MallItem[] mallItems = GetEffectiveCatalog();
			for (int i = 0; i < rawRows.Count; i++)
			{
				RawCartRow row = rawRows[i];
				ushort num2 = row.ItemID;
				byte b2 = row.Category;
				byte b3 = row.Qty;
				ushort num3 = row.Order;
				MallItem mallItem = null;
				foreach (MallItem mallItem2 in mallItems)
				{
					if (mallItem2.ItemID == num2)
					{
						mallItem = mallItem2;
						break;
					}
				}
				if (mallItem == null || b3 == 0 || b3 > MaxBuyQtyPerRow)
				{
					try
					{
						File.AppendAllText(System.ServerLog.LogPath("_ac75_debug.log"), string.Format("[{0}] buy reject invalid item={1} cat={2} qty={3} order={4}\r\n", DateTime.Now.ToString("HH:mm:ss"), num2, b2, b3, num3));
					}
					catch
					{
					}
					SendRawFailReceipts(r, rawRows);
					SendBalance(r);
					return;
				}
				long unitCost = (long)mallItem.Cost;
				if (mallItem.Discount > 0 && mallItem.Discount < 100 && unitCost > 0L)
				{
					unitCost = (unitCost * (long)mallItem.Discount) / 100L;
					if (unitCost < 1L) unitCost = 1L;
				}
				long lineCost = unitCost * (long)b3;
				if (unitCost < 0L || lineCost < 0L || num > long.MaxValue - lineCost)
				{
					SendMallNotice(r, "[商城] 商品總價異常，無法購買！");
					SendRawFailReceipts(r, rawRows);
					SendBalance(r);
					return;
				}
				num += lineCost;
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
			if (num4 < 0 || num < 0L || num > (long)int.MaxValue || (long)num4 < num)
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac75_debug.log"), string.Format("[{0}] buy reject insufficient im={1} need={2}\r\n", DateTime.Now.ToString("HH:mm:ss"), num4, num));
				}
				catch
				{
				}
				SendMallNotice(r, string.Format("[商城] 點數不足（需要 {0} 點，目前 {1} 點）！", num, num4));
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
					phxItemInfo = (cGlobal.ItemDatManager != null) ? cGlobal.ItemDatManager.GetItemByID(item.Item1.ItemID) : null;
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
					SendBalance(r);
					return;
				}
				long grantCountLong = (long)Math.Max(1, (int)item.Item1.Count) * (long)item.Item2;
				if (grantCountLong <= 0L || grantCountLong > 2500L)
				{
					SendMallNotice(r, "[商城] 購買數量超過背包容量上限！");
					Receipt(r, list, false);
					SendBalance(r);
					return;
				}
				batch.Add(new KeyValuePair<ushort, int>(item.Item1.ItemID, (int)grantCountLong));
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
				SendMallNotice(r, "[商城] 背包空間不足，無法購買！");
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
				SendRawFailReceipts(r, rawRows);
				return;
			}
			try
			{
				File.AppendAllText(System.ServerLog.LogPath("_ac75_debug.log"), string.Format("[{0}] buy deduct im={1} total={2}\r\n", DateTime.Now.ToString("HH:mm:ss"), r.UserAcc.IM, num));
			}
			catch
			{
			}
			ushort[] beforeId = new ushort[51];
			byte[] beforeAmt = new byte[51];
			for (byte s = 1; s <= 50; s++)
			{
				InvItem cur = r.Inv[s];
				if (cur != null)
				{
					beforeId[s] = cur.ItemID;
					beforeAmt[s] = cur.Ammt;
				}
			}
			bool addFailed = false;
			try
			{
				foreach (KeyValuePair<ushort, int> grant in batch)
				{
					int rem = grant.Value;
					while (rem > 0)
					{
						byte chunk = (byte)Math.Min(rem, 255);
						int placed = r.Inv.AddItem(grant.Key, chunk);
						if (placed <= 0 || placed < chunk)
						{
							addFailed = true;
							break;
						}
						rem -= placed;
					}
					if (addFailed) break;
				}
			}
			catch
			{
				addFailed = true;
			}
			if (addFailed)
			{
				for (byte s = 1; s <= 50; s++)
				{
					InvItem cur = r.Inv[s];
					if (cur == null || cur.ItemID == 0 || cur.Ammt == 0) continue;
					if (beforeId[s] == 0)
					{
						r.Inv.RemoveItem(s, cur.Ammt, true);
					}
					else if (beforeId[s] == cur.ItemID && cur.Ammt > beforeAmt[s])
					{
						r.Inv.RemoveItem(s, (byte)(cur.Ammt - beforeAmt[s]), true);
					}
				}
				if (num > 0L)
				{
					RefundImOrLog(r, (int)num, "AC75.Buy");
				}
				else
				{
					SendBalance(r);
				}
				SendMallNotice(r, "[商城] 背包空間不足，購買已取消並退還點數！");
				Receipt(r, list, false);
				return;
			}
			if (Game.Player.OnPlayerDirty != null && r.CharID > 0)
			{
				Game.Player.OnPlayerDirty(r.CharID, r);
			}
			Receipt(r, list, true);
			if (num <= 0L)
			{
				SendBalance(r);
			}
		}

		private struct RawCartRow
		{
			public ushort ItemID;
			public byte Category;
			public byte Qty;
			public ushort Order;
		}

		private static void SendRawFailReceipts(Player r, List<RawCartRow> rawRows)
		{
			if (r == null || rawRows == null) return;
			for (int i = 0; i < rawRows.Count; i++)
			{
				RawCartRow row = rawRows[i];
				SendPacket failPkt = new SendPacket(17652);
				failPkt.Pack8(75);
				failPkt.Pack8(4);
				failPkt.Pack16(row.ItemID);
				failPkt.Pack8(row.Category);
				failPkt.Pack8(row.Qty);
				failPkt.Pack16(row.Order);
				failPkt.Pack8(0);
				r.Send(failPkt);
			}
		}

		private void Receipt(Player r, List<Tuple<MallItem, byte>> cart, bool success)
		{
			if (r == null || cart == null) return;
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

		private static void SendMallNotice(Player p, string msg)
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
	}
}
