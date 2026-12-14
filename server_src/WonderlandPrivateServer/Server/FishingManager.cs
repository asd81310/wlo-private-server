using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using DataFiles;
using Game;
using Game.Code;
using Network;

namespace Server
{
	public sealed class FishingSession
	{
		public uint CharId;
		public byte Param1;
		public byte Param2;
		public ushort RodItemId;
		public int RodTier;
		public DateTime StartedAtUtc;
		public DateTime NextCatchUtc;
		public int CatchCount;
	}

	public static class FishingManager
	{
		public const int DefaultCatchIntervalSec = 10;

		private struct CatchEntry
		{
			public ushort ItemId;
			public int BasicWeight;
			public int AdvancedWeight;
			public int LuxuryWeight;
			public bool IsRare;

			public CatchEntry(ushort itemId, int basicWeight, int advancedWeight, int luxuryWeight, bool isRare)
			{
				ItemId = itemId;
				BasicWeight = basicWeight;
				AdvancedWeight = advancedWeight;
				LuxuryWeight = luxuryWeight;
				IsRare = isRare;
			}
		}

		// Verified Item.dat seafood / coastal drop table (validated at runtime via ItemDatLoader.Get)
		private static readonly CatchEntry[] _catchTable = new CatchEntry[]
		{
			// Common coastal catches
			new CatchEntry(41093, 26, 16, 10, false), // 吻仔魚
			new CatchEntry(41104, 24, 16, 10, false), // 蝦子
			new CatchEntry(41092, 22, 16, 12, false), // 吳郭魚
			new CatchEntry(41091, 18, 16, 12, false), // 黃魚
			new CatchEntry(46113, 16, 10,  6, false), // 貝殼
			// Mid-tier seafood
			new CatchEntry(41094, 14, 18, 14, false), // 沙丁魚
			new CatchEntry(41095, 10, 18, 16, false), // 鱈魚
			new CatchEntry(41100, 10, 16, 16, false), // 章魚
			new CatchEntry(41096,  8, 18, 20, false), // 鮭魚
			new CatchEntry(41101,  6, 16, 18, false), // 墨魚
			new CatchEntry(41105,  6, 16, 18, false), // 蟹肉
			// Rare seafood (boosted by higher rod tier and optional bait)
			new CatchEntry(41097,  4, 14, 20, true),  // 鰻魚
			new CatchEntry(41102,  4, 12, 18, true),  // 烏賊
			new CatchEntry(41103,  3, 12, 20, true),  // 龍蝦
			new CatchEntry(41098,  2, 10, 20, true),  // 鮪魚
			new CatchEntry(41099,  2,  8, 16, true),  // 河豚
			new CatchEntry(41113,  1,  6, 14, true)   // 鮭魚子
		};

		private static readonly ConcurrentDictionary<uint, FishingSession> _sessions = new ConcurrentDictionary<uint, FishingSession>();
		private static readonly Random _rng = new Random();
		private static readonly object _rngLock = new object();

		public static bool IsFishing(uint charId)
		{
			return charId > 0 && _sessions.ContainsKey(charId);
		}

		public static void ClearPlayer(uint charId)
		{
			if (charId == 0)
			{
				return;
			}
			FishingSession removed;
			_sessions.TryRemove(charId, out removed);
		}

		public static bool IsFishingRodItem(ushort itemId)
		{
			if (itemId == 0)
			{
				return false;
			}
			switch (itemId)
			{
				case 37011: // 高級釣具
				case 37081: // 鐵製釣勾
				case 37082: // 豪華釣具
				case 37103: // 釣魚線
				case 37104:
				case 37105: // 簡易釣具
				case 37242:
				case 37243:
				case 37244:
					return true;
			}
			ItemPriceInfo info = ItemDatLoader.Get(itemId);
			if (info != null && !string.IsNullOrEmpty(info.Name))
			{
				if (info.Name.IndexOf("釣竿", StringComparison.Ordinal) >= 0 ||
					info.Name.IndexOf("魚竿", StringComparison.Ordinal) >= 0 ||
					info.Name.IndexOf("釣具", StringComparison.Ordinal) >= 0)
				{
					return true;
				}
			}
			return false;
		}

		public static int GetRodTier(ushort itemId)
		{
			if (itemId == 0)
			{
				return 0;
			}
			if (itemId == 37082 || itemId == 37244)
			{
				return 3;
			}
			if (itemId == 37011 || itemId == 37242 || itemId == 37243)
			{
				return 2;
			}
			ItemPriceInfo info = ItemDatLoader.Get(itemId);
			if (info != null && !string.IsNullOrEmpty(info.Name))
			{
				if (info.Name.IndexOf("豪華", StringComparison.Ordinal) >= 0 ||
					info.Name.IndexOf("黃金", StringComparison.Ordinal) >= 0 ||
					info.Name.IndexOf("極品", StringComparison.Ordinal) >= 0)
				{
					return 3;
				}
				if (info.Name.IndexOf("高級", StringComparison.Ordinal) >= 0 ||
					info.Name.IndexOf("精緻", StringComparison.Ordinal) >= 0)
				{
					return 2;
				}
			}
			return IsFishingRodItem(itemId) ? 1 : 0;
		}

		public static bool TryFindBestRod(Player p, out ushort rodItemId, out int rodTier)
		{
			rodItemId = 0;
			rodTier = 0;
			if (p == null)
			{
				return false;
			}
			if (p.Eqs != null)
			{
				for (byte eqSlot = 1; eqSlot <= 6; eqSlot++)
				{
					try
					{
						Equip eq = p.Eqs[eqSlot];
						if (eq != null && eq.ItemID != 0 && IsFishingRodItem(eq.ItemID))
						{
							int tier = GetRodTier(eq.ItemID);
							if (tier > rodTier)
							{
								rodTier = tier;
								rodItemId = eq.ItemID;
							}
						}
					}
					catch
					{
					}
				}
			}
			if (p.Inv != null)
			{
				for (byte slot = 1; slot <= 50; slot++)
				{
					InvItem ii = p.Inv[slot];
					if (ii == null || ii.ItemID == 0 || ii.Parent != 0 || ii.Ammt == 0)
					{
						continue;
					}
					if (IsFishingRodItem(ii.ItemID))
					{
						int tier = GetRodTier(ii.ItemID);
						if (tier > rodTier)
						{
							rodTier = tier;
							rodItemId = ii.ItemID;
						}
					}
				}
			}
			return rodItemId != 0 && rodTier > 0;
		}

		private static bool IsPlayerBlockedFromFishing(Player p, out string reason)
		{
			reason = null;
			if (p == null)
			{
				reason = "[釣魚] 無法辨識角色狀態。";
				return true;
			}
			if (p.MyBattle != null || (p.CharID > 0 && BattleManager.IsInBattle(p.CharID)))
			{
				reason = "[釣魚] 戰鬥中無法釣魚！";
				return true;
			}
			if (p.CharID > 0 && TradeManager.IsInTrade(p.CharID))
			{
				reason = "[釣魚] 交易中無法釣魚！";
				return true;
			}
			if (p.ActiveVehicleId != 0)
			{
				reason = "[釣魚] 騎乘載具中無法釣魚，請先下載具！";
				return true;
			}
			return false;
		}

		public static bool StartFishing(Player p, byte param1, byte param2)
		{
			if (p == null || p.CharID == 0)
			{
				return false;
			}
			string blockReason;
			if (IsPlayerBlockedFromFishing(p, out blockReason))
			{
				SendChatNotice(p, blockReason);
				p.Send(Tools.FromFormat("bb", 20, 8));
				return false;
			}
			ushort rodItemId;
			int rodTier;
			if (!TryFindBestRod(p, out rodItemId, out rodTier))
			{
				SendChatNotice(p, "[釣魚] 請先裝備或於背包攜帶釣竿／釣具再開始釣魚！");
				p.Send(Tools.FromFormat("bb", 20, 8));
				return false;
			}
			DateTime nowUtc = DateTime.UtcNow;
			FishingSession session = new FishingSession();
			session.CharId = p.CharID;
			session.Param1 = param1;
			session.Param2 = param2;
			session.RodItemId = rodItemId;
			session.RodTier = rodTier;
			session.StartedAtUtc = nowUtc;
			session.NextCatchUtc = nowUtc.AddSeconds(DefaultCatchIntervalSec);
			session.CatchCount = 0;

			_sessions[p.CharID] = session;
			p.IsFishing = true;

			SendChatNotice(p, string.Format("[釣魚] 已使用 {0} 拋竿開始釣魚，請靜候魚兒上鉤！", ResolveItemName(rodItemId)));
			return true;
		}

		public static void StopFishing(Player p, bool notifyClient)
		{
			if (p == null)
			{
				return;
			}
			FishingSession removed;
			bool wasActive = (p.CharID > 0) && _sessions.TryRemove(p.CharID, out removed);
			bool wasFlag = p.IsFishing;
			p.IsFishing = false;

			if (notifyClient && (wasActive || wasFlag))
			{
				SendChatNotice(p, "[釣魚] 已收竿停止釣魚。");
			}
		}

		public static bool TickPlayer(Player p, DateTime now)
		{
			if (p == null || p.CharID == 0)
			{
				return false;
			}
			FishingSession session;
			if (!_sessions.TryGetValue(p.CharID, out session) || session == null)
			{
				p.IsFishing = false;
				return false;
			}
			string blockReason;
			if (IsPlayerBlockedFromFishing(p, out blockReason))
			{
				StopFishing(p, false);
				return false;
			}
			DateTime checkUtc = (now.Kind == DateTimeKind.Utc) ? now : now.ToUniversalTime();
			if (checkUtc < session.NextCatchUtc)
			{
				return false;
			}
			ushort caught = ResolveCatch(p);
			if (caught > 0 && _sessions.TryGetValue(p.CharID, out session) && session != null)
			{
				session.NextCatchUtc = checkUtc.AddSeconds(DefaultCatchIntervalSec);
				return true;
			}
			return false;
		}

		public static ushort ResolveCatch(Player p)
		{
			if (p == null || p.CharID == 0 || p.Inv == null)
			{
				return 0;
			}
			FishingSession session;
			if (!_sessions.TryGetValue(p.CharID, out session) || session == null)
			{
				p.IsFishing = false;
				return 0;
			}
			string blockReason;
			if (IsPlayerBlockedFromFishing(p, out blockReason))
			{
				StopFishing(p, false);
				return 0;
			}
			ushort rodItemId;
			int rodTier;
			if (!TryFindBestRod(p, out rodItemId, out rodTier))
			{
				StopFishing(p, false);
				SendChatNotice(p, "[釣魚] 身上已無可用釣具，自動停止釣魚。");
				return 0;
			}
			session.RodItemId = rodItemId;
			session.RodTier = rodTier;

			byte baitSlot = FindBaitSlot(p.Inv);
			bool hasBait = (baitSlot >= 1 && baitSlot <= 50);

			ushort fishId = RollValidCatch(rodTier, hasBait);
			if (fishId == 0)
			{
				StopFishing(p, false);
				SendChatNotice(p, "[釣魚] 目前沒有可用的海產掉落資料，已停止釣魚。");
				return 0;
			}

			KeyValuePair<ushort, int>[] req = new KeyValuePair<ushort, int>[]
			{
				new KeyValuePair<ushort, int>(fishId, 1)
			};
			if (!p.Inv.CanAddBatch(req))
			{
				StopFishing(p, false);
				SendChatNotice(p, "[釣魚] 背包空間已滿，自動停止釣魚！");
				return 0;
			}

			int added = p.Inv.AddItem(fishId, 1);
			if (added <= 0)
			{
				StopFishing(p, false);
				SendChatNotice(p, "[釣魚] 背包空間已滿，自動停止釣魚！");
				return 0;
			}

			bool usedBait = false;
			if (hasBait)
			{
				if (p.Inv.RemoveItem(baitSlot, 1, true) != null)
				{
					usedBait = true;
				}
			}

			session.CatchCount++;
			if (Player.OnPlayerDirty != null && p.CharID > 0)
			{
				try { Player.OnPlayerDirty(p.CharID, p); } catch { }
			}

			string fishName = ResolveItemName(fishId);
			if (usedBait)
			{
				SendChatNotice(p, string.Format("[釣魚] 消耗魚餌並釣到了 {0} x1！", fishName));
			}
			else
			{
				SendChatNotice(p, string.Format("[釣魚] 釣到了 {0} x1！", fishName));
			}
			return fishId;
		}

		private static byte FindBaitSlot(Inventory inv)
		{
			if (inv == null)
			{
				return 0;
			}
			for (byte slot = 1; slot <= 50; slot++)
			{
				InvItem ii = inv[slot];
				if (ii == null || ii.ItemID == 0 || ii.Parent != 0 || ii.Ammt == 0)
				{
					continue;
				}
				ItemPriceInfo info = ItemDatLoader.Get(ii.ItemID);
				if (info != null && !string.IsNullOrEmpty(info.Name))
				{
					if (info.Name.IndexOf("魚餌", StringComparison.Ordinal) >= 0 ||
						info.Name.IndexOf("釣餌", StringComparison.Ordinal) >= 0)
					{
						return slot;
					}
				}
			}
			return 0;
		}

		private static ushort RollValidCatch(int rodTier, bool hasBait)
		{
			List<ushort> ids = new List<ushort>(_catchTable.Length);
			List<int> weights = new List<int>(_catchTable.Length);
			int totalWeight = 0;

			for (int i = 0; i < _catchTable.Length; i++)
			{
				CatchEntry entry = _catchTable[i];
				if (ItemDatLoader.Get(entry.ItemId) == null)
				{
					continue;
				}
				int w;
				if (rodTier >= 3)
				{
					w = entry.LuxuryWeight;
				}
				else if (rodTier == 2)
				{
					w = entry.AdvancedWeight;
				}
				else
				{
					w = entry.BasicWeight;
				}
				if (hasBait && entry.IsRare)
				{
					w = w * 2;
				}
				if (w <= 0)
				{
					continue;
				}
				ids.Add(entry.ItemId);
				weights.Add(w);
				totalWeight += w;
			}

			if (ids.Count == 0 || totalWeight <= 0)
			{
				return 0;
			}

			int roll;
			lock (_rngLock)
			{
				roll = _rng.Next(totalWeight);
			}
			int acc = 0;
			for (int i = 0; i < ids.Count; i++)
			{
				acc += weights[i];
				if (roll < acc)
				{
					return ids[i];
				}
			}
			return ids[ids.Count - 1];
		}

		private static string ResolveItemName(ushort itemId)
		{
			ItemPriceInfo info = ItemDatLoader.Get(itemId);
			if (info != null && !string.IsNullOrEmpty(info.Name))
			{
				return info.Name.Trim();
			}
			return "道具#" + itemId;
		}

		private static void SendChatNotice(Player p, string msg)
		{
			if (p == null || string.IsNullOrEmpty(msg))
			{
				return;
			}
			try
			{
				SendPacket sp = new SendPacket(17652);
				sp.Pack8(2);
				sp.Pack8(2);
				sp.Pack32(0);
				byte[] bytes = global::System.Text.Encoding.GetEncoding(950).GetBytes(msg);
				if (bytes.Length > 0)
				{
					sp.PackArray(bytes);
				}
				p.Send(sp);
			}
			catch
			{
			}
		}
	}
}
