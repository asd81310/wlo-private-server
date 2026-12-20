using System;
using System.Collections.Concurrent;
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
	/// <summary>
	/// AC 80 (0x50) - 便利商店點數貨架 (d1=13) 與人物/出戰寵升級服務 (d1=21/23).
	/// </summary>
	public class AC80 : AC
	{
		public const int PlayerUpgradeCost = 50;
		public const int PetUpgradeCost = 30;
		public const byte PlayerMinLevel = 10;
		public const byte PlayerMaxLevel = 99;
		public const byte PetMinLevel = 10;
		public const byte PetMaxLevel = 49;

		public sealed class PointShopItem
		{
			public ushort ItemID;
			public uint Price;
			public byte Param;

			public PointShopItem(ushort itemId, uint price, byte param)
			{
				ItemID = itemId;
				Price = price;
				Param = param;
			}
		}

		private sealed class UpgradeConfirmSession
		{
			public bool IsPet;
			public int Cost;
			public ushort TargetLevel;
			public DateTime CreatedUtc;
		}

		private sealed class BuyLine
		{
			public PointShopItem Item;
			public byte Qty;
			public uint LineCost;
		}

		private static readonly ConcurrentDictionary<uint, List<PointShopItem>> _pointShopSessions =
			new ConcurrentDictionary<uint, List<PointShopItem>>();

		private static readonly ConcurrentDictionary<uint, List<PointShopItem>> _pendingPointShopItems =
			new ConcurrentDictionary<uint, List<PointShopItem>>();

		private static readonly ConcurrentDictionary<uint, UpgradeConfirmSession> _upgradeSessions =
			new ConcurrentDictionary<uint, UpgradeConfirmSession>();

		public override int ID
		{
			get
			{
				return 80;
			}
		}

		public static void CleanupPlayer(uint charId)
		{
			if (charId == 0)
			{
				return;
			}
			List<PointShopItem> dShop;
			_pointShopSessions.TryRemove(charId, out dShop);
			List<PointShopItem> dPending;
			_pendingPointShopItems.TryRemove(charId, out dPending);
			UpgradeConfirmSession dUpgrade;
			_upgradeSessions.TryRemove(charId, out dUpgrade);
		}

		public static void AddPendingPointShopItem(uint charId, ushort itemId, uint price, byte param)
		{
			if (charId == 0 || itemId == 0)
			{
				return;
			}
			List<PointShopItem> list = _pendingPointShopItems.GetOrAdd(charId, delegate(uint k)
			{
				return new List<PointShopItem>();
			});
			lock (list)
			{
				if (list.Count < 255)
				{
					list.Add(new PointShopItem(itemId, price, param));
				}
			}
		}

		public static List<PointShopItem> TakePendingPointShopItems(uint charId)
		{
			if (charId == 0)
			{
				return new List<PointShopItem>();
			}
			List<PointShopItem> list;
			if (_pendingPointShopItems.TryRemove(charId, out list) && list != null)
			{
				lock (list)
				{
					return new List<PointShopItem>(list);
				}
			}
			return new List<PointShopItem>();
		}

		public static void SendPointShopOpen(Player p, IList<PointShopItem> items)
		{
			if (p == null)
			{
				return;
			}
			List<PointShopItem> list = new List<PointShopItem>();
			if (items != null)
			{
				for (int i = 0; i < items.Count && list.Count < 255; i++)
				{
					PointShopItem it = items[i];
					if (it != null && it.ItemID != 0)
					{
						list.Add(new PointShopItem(it.ItemID, it.Price, it.Param));
					}
				}
			}
			if (p.CharID > 0)
			{
				List<PointShopItem> dPending;
				_pendingPointShopItems.TryRemove(p.CharID, out dPending);
				_pointShopSessions[p.CharID] = list;
			}
			SendPacket sp = new SendPacket(17652);
			sp.Pack8(80);
			sp.Pack8(1);
			sp.Pack8((byte)list.Count);
			for (int i = 0; i < list.Count; i++)
			{
				PointShopItem it = list[i];
				sp.Pack16(it.ItemID);
				sp.Pack32(it.Price);
				sp.Pack8(it.Param);
			}
			p.Send(sp);
			p.Send(Tools.FromFormat("bb", 20, 8));
			LogDebug(string.Format("S->C AC80,1 PointShopOpen char={0} count={1}", p.CharID, list.Count));
		}

		public static void SendUpgradeConfirm(Player p, bool isPet)
		{
			if (p == null)
			{
				return;
			}
			int cost = isPet ? PetUpgradeCost : PlayerUpgradeCost;
			ushort targetLevel = 0;
			byte param = isPet ? (byte)1 : (byte)0;
			if (!isPet)
			{
				targetLevel = (ushort)(p.Level + 1);
			}
			else
			{
				PetData activePet = p.GetActivePet();
				targetLevel = (ushort)((activePet != null) ? (activePet.Level + 1) : 0);
			}
			if (p.CharID > 0)
			{
				_upgradeSessions[p.CharID] = new UpgradeConfirmSession
				{
					IsPet = isPet,
					Cost = cost,
					TargetLevel = targetLevel,
					CreatedUtc = DateTime.UtcNow
				};
			}
			p.Send(Tools.FromFormat("bbWDb", 80, 4, targetLevel, (uint)cost, param));
			p.Send(Tools.FromFormat("bb", 20, 8));
			LogDebug(string.Format("S->C AC80,4 UpgradeConfirm char={0} isPet={1} targetLv={2} cost={3}",
				p.CharID, isPet, targetLevel, cost));
		}

		private static bool HasRemaining(RecievePacket p, int bytes)
		{
			if (p == null || p.Buffer == null || bytes < 0)
			{
				return false;
			}
			int ptr = p.GetPtr();
			return ptr >= 0 && ptr <= p.Buffer.Length && ptr <= p.Count && (p.Buffer.Length - ptr) >= bytes && (p.Count - ptr) >= bytes;
		}

		private static bool IsPlayerBusy(Player r)
		{
			if (r == null) return true;
			if (r.MyBattle != null) return true;
			if (r.CharID > 0 && BattleManager.IsInBattle(r.CharID)) return true;
			if (r.CharID > 0 && TradeManager.IsInTrade(r.CharID)) return true;
			return false;
		}

		private static void LogDebug(string message)
		{
			try
			{
				File.AppendAllText(System.ServerLog.LogPath("_ac80_debug.log"),
					string.Format("[{0}] {1}\r\n", DateTime.Now.ToString("HH:mm:ss"), message));
			}
			catch
			{
			}
		}

		public override void ProcessPkt(Player r, RecievePacket p)
		{
			if (r == null)
			{
				return;
			}
			if (p == null || p.Buffer == null || !HasRemaining(p, 1))
			{
				r.Send(Tools.FromFormat("bb", 80, 8));
				r.Send(Tools.FromFormat("bb", 20, 8));
				return;
			}
			byte sub = p.Unpack8();
			try
			{
				switch (sub)
				{
				case 1:
					HandlePointShopBuy(r, p);
					return;
				case 2:
					HandleUpgradeConfirm(r, false);
					return;
				case 3:
					HandleUpgradeConfirm(r, true);
					return;
				default:
					PacketTrace.Unhandled(r, p, "AC80 unknown subcode=" + sub);
					r.Send(Tools.FromFormat("bb", 80, 8));
					r.Send(Tools.FromFormat("bb", 20, 8));
					return;
				}
			}
			catch (Exception ex)
			{
				LogDebug(string.Format("AC80 [EX] char={0} sub={1} err={2}", r.CharID, sub, ex.Message));
				if (sub == 1)
				{
					r.Send(Tools.FromFormat("bb", 80, 8));
				}
				else
				{
					r.Send(Tools.FromFormat("bb", 80, 7));
					r.Send(Tools.FromFormat("bb", 20, 8));
				}
			}
		}

		private static void HandlePointShopBuy(Player r, RecievePacket p)
		{
			if (r == null || r.Inv == null || r.UserAcc == null || IsPlayerBusy(r))
			{
				if (r != null) r.Send(Tools.FromFormat("bb", 80, 8));
				return;
			}
			List<PointShopItem> items = null;
			if (r.CharID == 0 || !_pointShopSessions.TryGetValue(r.CharID, out items) || items == null || items.Count == 0)
			{
				r.Send(Tools.FromFormat("bb", 80, 8));
				return;
			}

			List<BuyLine> lines = new List<BuyLine>();
			Dictionary<ushort, int> batch = new Dictionary<ushort, int>();
			long totalCost = 0L;

			while (HasRemaining(p, 2))
			{
				byte qty = p.Unpack8();
				byte itemIdx = p.Unpack8();
				if (qty == 0)
				{
					continue;
				}
				if (itemIdx >= items.Count)
				{
					r.Send(Tools.FromFormat("bb", 80, 8));
					return;
				}
				PointShopItem entry = items[itemIdx];
				if (entry == null || entry.ItemID == 0)
				{
					r.Send(Tools.FromFormat("bb", 80, 8));
					return;
				}
				if (ItemDatLoader.Loaded)
				{
					ItemPriceInfo info = ItemDatLoader.Get(entry.ItemID);
					if (info == null || info.ItemID != entry.ItemID)
					{
						r.Send(Tools.FromFormat("bb", 80, 8));
						return;
					}
				}
				long lineCost = (long)entry.Price * (long)qty;
				if (lineCost < 0L || lineCost > uint.MaxValue || totalCost + lineCost > int.MaxValue)
				{
					r.Send(Tools.FromFormat("bb", 80, 8));
					return;
				}
				totalCost += lineCost;
				BuyLine line = new BuyLine();
				line.Item = entry;
				line.Qty = qty;
				line.LineCost = (uint)lineCost;
				lines.Add(line);

				int prevQty = 0;
				batch.TryGetValue(entry.ItemID, out prevQty);
				batch[entry.ItemID] = prevQty + qty;
			}

			if (lines.Count == 0)
			{
				r.Send(Tools.FromFormat("bb", 80, 8));
				return;
			}
			if (r.UserAcc.IM < totalCost)
			{
				AC75.SendBalance(r);
				r.Send(Tools.FromFormat("bb", 80, 2));
				return;
			}
			if (!r.Inv.CanAddBatch(batch))
			{
				r.Send(Tools.FromFormat("bb", 80, 8));
				return;
			}
			if (!AC75.DeductIM(r, (int)totalCost))
			{
				r.Send(Tools.FromFormat("bb", 80, 2));
				return;
			}

			List<KeyValuePair<ushort, byte>> granted = new List<KeyValuePair<ushort, byte>>();
			bool addOk = true;
			for (int i = 0; i < lines.Count; i++)
			{
				BuyLine line = lines[i];
				int added = r.Inv.AddItem(line.Item.ItemID, line.Qty);
				if (added > 0)
				{
					granted.Add(new KeyValuePair<ushort, byte>(line.Item.ItemID, (byte)added));
				}
				if (added < line.Qty)
				{
					addOk = false;
					break;
				}
			}

			if (!addOk)
			{
				for (int gi = 0; gi < granted.Count; gi++)
				{
					RemoveAddedRollback(r, granted[gi].Key, granted[gi].Value);
				}
				AC75.RefundImOrLog(r, (int)totalCost, "AC80.PointShopBuy");
				r.Send(Tools.FromFormat("bb", 80, 8));
				return;
			}

			if (Player.OnPlayerDirty != null && r.CharID > 0)
			{
				Player.OnPlayerDirty(r.CharID, r);
			}
			if (totalCost <= 0L)
			{
				AC75.SendBalance(r);
			}
			for (int i = 0; i < lines.Count; i++)
			{
				BuyLine line = lines[i];
				r.Send(Tools.FromFormat("bbWDb", 80, 3, line.Item.ItemID, line.LineCost, line.Qty));
			}
			LogDebug(string.Format("AC80,1 PointShopBuy OK char={0} lines={1} totalCost={2}", r.CharID, lines.Count, totalCost));
		}

		private static void RemoveAddedRollback(Player r, ushort itemId, byte qty)
		{
			if (r == null || r.Inv == null || itemId == 0 || qty == 0)
			{
				return;
			}
			int rem = qty;
			for (byte s = 1; s <= 50 && rem > 0; s++)
			{
				InvItem it = r.Inv[s];
				if (it != null && it.ItemID == itemId && it.Ammt > 0)
				{
					byte take = (byte)Math.Min(rem, (int)it.Ammt);
					InvItem removed = r.Inv.RemoveItem(s, take, true);
					if (removed != null && removed.Ammt > 0)
					{
						rem -= removed.Ammt;
					}
				}
			}
		}

		private static void HandleUpgradeConfirm(Player r, bool isPet)
		{
			if (r == null)
			{
				return;
			}
			UpgradeConfirmSession session = null;
			if (r.CharID > 0)
			{
				_upgradeSessions.TryRemove(r.CharID, out session);
			}
			if (r.UserAcc == null || IsPlayerBusy(r))
			{
				r.Send(Tools.FromFormat("bb", 80, 7));
				r.Send(Tools.FromFormat("bb", 20, 8));
				return;
			}

			int cost = (session != null && session.IsPet == isPet && session.Cost > 0)
				? session.Cost
				: (isPet ? PetUpgradeCost : PlayerUpgradeCost);

			if (!isPet)
			{
				if (r.Level < PlayerMinLevel || r.Level > PlayerMaxLevel)
				{
					r.Send(Tools.FromFormat("bb", 80, 7));
					r.Send(Tools.FromFormat("bb", 20, 8));
					return;
				}
				if (r.UserAcc.IM < cost || !AC75.DeductIM(r, cost))
				{
					r.Send(Tools.FromFormat("bb", 80, 7));
					r.Send(Tools.FromFormat("bb", 20, 8));
					return;
				}

				byte reb = BitConverter.GetBytes(r.Reborn)[0];
				int maxExp = r.CalcMaxExp(reb, r.Level);
				long totalFloor = 6L;
				for (int lv = 1; lv < r.Level; lv++)
				{
					int req = r.CalcMaxExp(reb, lv);
					if (req > 0)
					{
						totalFloor += req;
					}
				}
				long curInLevel = (r.TotalExp > totalFloor) ? (r.TotalExp - totalFloor) : 0L;
				long expNeeded = (long)maxExp - curInLevel;
				if (expNeeded <= 0L)
				{
					expNeeded = 1L;
				}
				r.GainExpAndSync(expNeeded);
				if (Player.OnPlayerDirty != null && r.CharID > 0)
				{
					Player.OnPlayerDirty(r.CharID, r);
				}
				r.Send(Tools.FromFormat("bb", 80, 5));
				r.Send(Tools.FromFormat("bbD", 80, 6, (uint)cost));
				r.Send(Tools.FromFormat("bb", 20, 8));
				LogDebug(string.Format("AC80,2 PlayerUpgrade OK char={0} newLv={1} cost={2}", r.CharID, r.Level, cost));
				return;
			}

			PetData pet = r.GetActivePet();
			if (pet == null || pet.Level < PetMinLevel || pet.Level > PetMaxLevel || pet.Level >= r.Level)
			{
				r.Send(Tools.FromFormat("bb", 80, 7));
				r.Send(Tools.FromFormat("bb", 20, 8));
				return;
			}
			if (r.UserAcc.IM < cost || !AC75.DeductIM(r, cost))
			{
				r.Send(Tools.FromFormat("bb", 80, 7));
				r.Send(Tools.FromFormat("bb", 20, 8));
				return;
			}

			pet.SyncExpFloor();
			long nextFloor = PetData.ExpForLevel(pet.Level + 1, pet.Reborn);
			long petExpNeeded = nextFloor - pet.TotalExp;
			if (petExpNeeded <= 0L)
			{
				petExpNeeded = 1L;
			}
			bool leveled = pet.GainExp(petExpNeeded);
			r.SendPetAllStats(pet);
			if (leveled && r.MountedPetSlot == pet.Slot)
			{
				r.RecalcMountedSaddleBonuses(true);
			}
			if (Player.OnPlayerDirty != null && r.CharID > 0)
			{
				Player.OnPlayerDirty(r.CharID, r);
			}
			r.Send(Tools.FromFormat("bb", 80, 5));
			r.Send(Tools.FromFormat("bbD", 80, 6, (uint)cost));
			r.Send(Tools.FromFormat("bb", 20, 8));
			LogDebug(string.Format("AC80,3 PetUpgrade OK char={0} petSlot={1} newLv={2} cost={3}", r.CharID, pet.Slot, pet.Level, cost));
		}
	}
}
