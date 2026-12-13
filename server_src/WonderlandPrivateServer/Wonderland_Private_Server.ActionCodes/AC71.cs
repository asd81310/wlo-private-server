using System;
using System.Collections.Generic;
using System.IO;
using Game;
using Game.Code;
using Network;
using Network.ActionCodes;
using Server;

namespace Wonderland_Private_Server.ActionCodes
{
	public class AC71 : AC
	{
		public const ushort PlaygroundTokenItemId = 34007; // 遊樂代幣

		// Exact 1-based prize tables from aLogin.exe .data (0x8a0c54, 0x8a0c80)
		internal static readonly ushort[] Gacha1Prizes = new ushort[11]
		{
			0,
			32162, // 1: 披薩
			46004, // 2: 鳳凰羽毛
			33044, // 3: 燙手蕃薯
			34089, // 4: 遺忘捲軸
			30553, // 5: 勇士徽章碎片
			22156, // 6: 金質天鵝盔
			30065, // 7: 金龜車兌換卷
			30066, // 8: 機車兌換卷
			30556, // 9: 冒險徽章
			22166  // 10: 雪白貓耳
		};

		internal static readonly ushort[] Gacha2Prizes = new ushort[11]
		{
			0,
			32162, // 1: 披薩
			51142, // 2: 琉璃石兌換卡
			33044, // 3: 燙手蕃薯
			34122, // 4: 遺忘之卷
			33053, // 5: 韓國辣年糕
			22894, // 6: 黑天鵝盔
			21601, // 7: 熊貓裝
			21707, // 8: 企鵝裝
			34155, // 9: 拆卸小鉗子
			22115  // 10: 白兔耳飾
		};

		// Exact 0-based prize table from aLogin.exe .data (0x8a0cac)
		internal static readonly ushort[] Slot1Prizes = new ushort[11]
		{
			30063, // 0: 彩票 (安慰獎)
			61044, // 1: 擎光彩鑽
			61039, // 2: 冥王彩鑽
			61037, // 3: 海藍彩鑽
			61035, // 4: 草綠彩鑽
			61033, // 5: 金色彩鑽
			61032, // 6: 珍珠彩鑽
			61031, // 7: 紫靈彩鑽
			61030, // 8: 發光彩鑽
			61028, // 9: 紫彩鑽
			61026  // 10: 紅彩鑽
		};

		// Official 抓娃娃機 (mall_p3.asp): 60% 1%經驗藥丸, 20%/16%/3%/1% pet tickets
		internal static readonly ushort[] ClawTier20 = new ushort[4] { 30104, 30105, 30106, 30107 };
		internal static readonly ushort[] ClawTier16 = new ushort[3] { 30109, 30110, 30112 };
		internal static readonly ushort[] ClawTier3  = new ushort[4] { 30114, 30115, 30116, 30117 };
		internal static readonly ushort[] ClawTier1  = new ushort[4] { 30119, 30120, 30121, 30122 };

		// Official 拳擊機 / 遊戲機 reward pool (mall_p3.asp)
		internal static readonly ushort[] BoxingPrizes = new ushort[10]
		{
			34029, // 夢守丸
			34169, // 竹蜻蜓
			32173, // 豚骨拉麵
			32162, // 披薩
			34007, // 遊樂代幣
			30135, // 許願幣
			34107, // 1.5倍經驗藥水
			34137, // 遺忘寵卷
			34164, // 逃生按鈕
			25604  // 快遞噴射器
		};

		private static readonly object _rngLock = new object();
		private static readonly Random _rng = new Random();

		public override int ID
		{
			get
			{
				return 71;
			}
		}

		private static bool IsPlayerBusy(Player r)
		{
			if (r == null) return true;
			if (r.MyBattle != null) return true;
			if (r.CharID > 0 && BattleManager.IsInBattle(r.CharID)) return true;
			if (r.CharID > 0 && TradeManager.IsInTrade(r.CharID)) return true;
			return false;
		}

		private static bool IsKnownMachineSub(byte sub)
		{
			return sub == 6 || sub == 7 || sub == 8 || sub == 9 || sub == 22;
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
			byte sub = p.Unpack8();
			if (!IsKnownMachineSub(sub))
			{
				PacketTrace.Unhandled(r, p, "AC71 unhandled sub");
				r.Send(Tools.FromFormat("bb", 20, 8));
				return;
			}
			if (p.GetPtr() >= p.Count)
			{
				r.Send(Tools.FromFormat("bbb", 71, sub, 2));
				return;
			}
			byte payMode = p.Unpack8();
			try
			{
				File.AppendAllText(System.ServerLog.LogPath("_playground_debug.log"),
					string.Format("[{0}] AC71 char={1} sub={2} payMode={3}\r\n", DateTime.Now.ToString("HH:mm:ss"), r.CharID, sub, payMode));
			}
			catch
			{
			}
			if (r.Inv == null || IsPlayerBusy(r) || (payMode != 1 && payMode != 2))
			{
				r.Send(Tools.FromFormat("bbb", 71, sub, 2));
				return;
			}
			switch (sub)
			{
			case 6:
			case 22:
				HandleGacha(r, sub, payMode);
				return;
			case 7:
				HandleClaw(r, payMode);
				return;
			case 8:
				HandleSlot(r, payMode);
				return;
			case 9:
				HandleBoxing(r, payMode);
				return;
			}
		}

		private static int NextInt(int minValue, int maxValue)
		{
			lock (_rngLock)
			{
				return _rng.Next(minValue, maxValue);
			}
		}

		private static bool TryPay(Player r, byte payMode, int imCost, byte tokenCost)
		{
			if (r == null || r.Inv == null || imCost < 0)
			{
				return false;
			}
			if (payMode == 2)
			{
				if (tokenCost == 0)
				{
					return true;
				}
				int totalTokens = 0;
				for (byte s = 1; s <= 50; s++)
				{
					InvItem it = r.Inv[s];
					if (it != null && it.ItemID == PlaygroundTokenItemId && it.Ammt > 0)
					{
						totalTokens += it.Ammt;
					}
				}
				if (totalTokens < tokenCost)
				{
					return false;
				}
				int rem = tokenCost;
				int removedTotal = 0;
				for (byte s = 1; s <= 50 && rem > 0; s++)
				{
					InvItem it = r.Inv[s];
					if (it != null && it.ItemID == PlaygroundTokenItemId && it.Ammt > 0)
					{
						byte take = (byte)Math.Min(rem, (int)it.Ammt);
						InvItem removed = r.Inv.RemoveItem(s, take, true);
						if (removed != null && removed.ItemID == PlaygroundTokenItemId && removed.Ammt > 0)
						{
							removedTotal += removed.Ammt;
							rem -= removed.Ammt;
						}
					}
				}
				if (rem > 0)
				{
					if (removedTotal > 0)
					{
						r.Inv.AddItem(PlaygroundTokenItemId, (byte)Math.Min(removedTotal, 255));
					}
					return false;
				}
				return true;
			}
			if (payMode == 1)
			{
				if (r.UserAcc == null) return false;
				return AC75.DeductIM(r, imCost);
			}
			return false;
		}

		private static void RefundPayment(Player r, byte payMode, int imCost, byte tokenCost)
		{
			if (r == null) return;
			if (payMode == 1 && imCost > 0)
			{
				AC75.AddIM(r, imCost);
			}
			else if (payMode == 2 && tokenCost > 0 && r.Inv != null)
			{
				r.Inv.AddItem(PlaygroundTokenItemId, tokenCost);
			}
		}

		private static bool HasSpaceForOne(Player r, ushort itemId)
		{
			if (r == null || r.Inv == null || itemId == 0)
			{
				return false;
			}
			List<KeyValuePair<ushort, int>> batch = new List<KeyValuePair<ushort, int>>(1);
			batch.Add(new KeyValuePair<ushort, int>(itemId, 1));
			return r.Inv.CanAddBatch(batch);
		}

		private static byte PickWeightedGachaIndex()
		{
			// Official mall_p3.asp weights: 35 / 24 / 20 / 12 / 4 / 1 / 1 / 1 / 1 / 1
			int roll = NextInt(0, 100);
			if (roll < 35) return 1;
			if (roll < 59) return 2;
			if (roll < 79) return 3;
			if (roll < 91) return 4;
			if (roll < 95) return 5;
			if (roll == 95) return 6;
			if (roll == 96) return 7;
			if (roll == 97) return 8;
			if (roll == 98) return 9;
			return 10;
		}

		private static byte RollSlotSymbol()
		{
			// Official mall_p3.asp 8-symbol reel weights:
			// 1:小天使(9%), 2:螃蟹(10%), 3:虎斑貓(11%), 4:青蛙(12%), 5:綿羊(13%), 6:松鼠(14%), 7:水母(15%), 8:海星(16%)
			int r = NextInt(0, 100);
			if (r < 9) return 1;
			if (r < 19) return 2;
			if (r < 30) return 3;
			if (r < 42) return 4;
			if (r < 55) return 5;
			if (r < 69) return 6;
			if (r < 84) return 7;
			return 8;
		}

		private static void HandleGacha(Player r, byte sub, byte payMode)
		{
			ushort[] table = (sub == 22) ? Gacha2Prizes : Gacha1Prizes;
			byte prizeIdx = PickWeightedGachaIndex();
			ushort itemId = table[prizeIdx];
			if (!HasSpaceForOne(r, itemId) || !TryPay(r, payMode, 15, 1))
			{
				r.Send(Tools.FromFormat("bbb", 71, sub, 2));
				return;
			}
			int added = 0;
			try
			{
				added = r.Inv.AddItem(itemId, 1);
			}
			catch
			{
				added = 0;
			}
			if (added <= 0)
			{
				RefundPayment(r, payMode, 15, 1);
				r.Send(Tools.FromFormat("bbb", 71, sub, 2));
				return;
			}
			if (Game.Player.OnPlayerDirty != null && r.CharID > 0)
			{
				Game.Player.OnPlayerDirty(r.CharID, r);
			}
			r.Send(Tools.FromFormat("bbbbb", 71, sub, 1, prizeIdx, 0));
		}

		private static void HandleSlot(Player r, byte payMode)
		{
			byte reel1 = RollSlotSymbol();
			byte reel2 = RollSlotSymbol();
			byte reel3 = RollSlotSymbol();
			byte prizeIdx = 0;
			if (reel1 == reel2 && reel2 == reel3)
			{
				prizeIdx = reel1; // 1..8 -> 擎光..發光彩鑽
			}
			else if (reel2 == 8 && reel3 == 8)
			{
				prizeIdx = 9; // 紫彩鑽
			}
			else if (reel3 == 8)
			{
				prizeIdx = 10; // 紅彩鑽
			}
			ushort itemId = Slot1Prizes[prizeIdx];
			if (!HasSpaceForOne(r, itemId) || !TryPay(r, payMode, 10, 1))
			{
				r.Send(Tools.FromFormat("bbb", 71, 8, 2));
				return;
			}
			int added = 0;
			try
			{
				added = r.Inv.AddItem(itemId, 1);
			}
			catch
			{
				added = 0;
			}
			if (added <= 0)
			{
				RefundPayment(r, payMode, 10, 1);
				r.Send(Tools.FromFormat("bbb", 71, 8, 2));
				return;
			}
			if (Game.Player.OnPlayerDirty != null && r.CharID > 0)
			{
				Game.Player.OnPlayerDirty(r.CharID, r);
			}
			r.Send(Tools.FromFormat("bbbbbbbb", 71, 8, 1, prizeIdx, reel1, reel2, reel3, 0));
		}

		private static void HandleClaw(Player r, byte payMode)
		{
			int roll = NextInt(0, 100);
			ushort itemId;
			if (roll < 60)
			{
				itemId = 34138; // 1%經驗藥丸
			}
			else if (roll < 80)
			{
				itemId = ClawTier20[NextInt(0, ClawTier20.Length)];
			}
			else if (roll < 96)
			{
				itemId = ClawTier16[NextInt(0, ClawTier16.Length)];
			}
			else if (roll < 99)
			{
				itemId = ClawTier3[NextInt(0, ClawTier3.Length)];
			}
			else
			{
				itemId = ClawTier1[NextInt(0, ClawTier1.Length)];
			}
			if (!HasSpaceForOne(r, itemId) || !TryPay(r, payMode, 10, 1))
			{
				r.Send(Tools.FromFormat("bbb", 71, 7, 2));
				return;
			}
			int added = 0;
			try
			{
				added = r.Inv.AddItem(itemId, 1);
			}
			catch
			{
				added = 0;
			}
			if (added <= 0)
			{
				RefundPayment(r, payMode, 10, 1);
				r.Send(Tools.FromFormat("bbb", 71, 7, 2));
				return;
			}
			if (Game.Player.OnPlayerDirty != null && r.CharID > 0)
			{
				Game.Player.OnPlayerDirty(r.CharID, r);
			}
			r.Send(Tools.FromFormat("bbb", 71, 7, 1));
			r.Send(Tools.FromFormat("bbbDb", 71, 7, 3, (uint)itemId, (byte)1));
		}

		private static void HandleBoxing(Player r, byte payMode)
		{
			int idx = NextInt(0, BoxingPrizes.Length);
			ushort itemId = BoxingPrizes[idx];
			if (!HasSpaceForOne(r, itemId) || !TryPay(r, payMode, 10, 1))
			{
				r.Send(Tools.FromFormat("bbb", 71, 9, 2));
				return;
			}
			int added = 0;
			try
			{
				added = r.Inv.AddItem(itemId, 1);
			}
			catch
			{
				added = 0;
			}
			if (added <= 0)
			{
				RefundPayment(r, payMode, 10, 1);
				r.Send(Tools.FromFormat("bbb", 71, 9, 2));
				return;
			}
			if (Game.Player.OnPlayerDirty != null && r.CharID > 0)
			{
				Game.Player.OnPlayerDirty(r.CharID, r);
			}
			r.Send(Tools.FromFormat("bbb", 71, 9, 1));
			r.Send(Tools.FromFormat("bbbDb", 71, 9, 4, (uint)itemId, (byte)1));
		}
	}
}
