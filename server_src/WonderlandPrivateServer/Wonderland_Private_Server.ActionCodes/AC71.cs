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
	public class AC71 : AC
	{
		public const ushort PlaygroundTokenItemId = 34007; // 遊樂代幣
		public const ushort JoyTokenItemId = 34008;        // 歡樂代幣
		public const ushort ArcadeTokenItemId = 34157;     // 遊樂場代幣
		public const ushort FallbackPrizeItemId = 32162;   // 披薩 (Item.dat 已知合法回退獎品，同時對應 Gacha1/Gacha2 index 1)
		public const ushort ClawConsolationItemId = 34138; // 1%經驗藥丸
		public const int GachaImCost = 15;
		public const int StandardMachineImCost = 10;
		public const byte StandardTokenCost = 1;

		// Exact 1-based prize tables from aLogin.exe .data (0x8b4604 -> 0x8a0c54, 0x8b5578 -> 0x8a0c80)
		public static readonly ushort[] Gacha1Prizes = new ushort[11]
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

		public static readonly ushort[] Gacha2Prizes = new ushort[11]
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

		// Exact 0-based prize table from aLogin.exe .data (0x8b4550 -> 0x8a0cac)
		public static readonly ushort[] Slot1Prizes = new ushort[11]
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

		// Exact 0-based prize table from aLogin.exe .data (0x008a0d04, RE_005689fc, AC 71 sub=10 彩鑽拉霸 2)
		public static readonly ushort[] Slot2Prizes = new ushort[11]
		{
			32095, // 0
			34123, // 1
			34116, // 2
			34115, // 3
			34114, // 4
			34112, // 5
			34111, // 6
			34110, // 7
			34109, // 8
			34108, // 9
			34107  // 10
		};

		// Exact 0-based prize table from aLogin.exe .data (0x008a0cd8, RE_0056ab44, AC 71 sub=19 拉霸機 19)
		public static readonly ushort[] Slot19Prizes = new ushort[11]
		{
			30063, // 0: 彩票 (安慰獎)
			62011, // 1
			62010, // 2
			62007, // 3
			62006, // 4
			62005, // 5
			62004, // 6
			62003, // 7
			62002, // 8
			62001, // 9
			62000  // 10
		};

		// Exact 0-based prize tables from aLogin.exe .data (AC 71 sub=11/12/14, TSportMario / TSportMarioSec / TSportMarioThird)
		public static readonly ushort[] Mario1Prizes = new ushort[11]
		{
			32095, // 0: 河豚火鍋 (安慰獎)
			34123, // 1: 8倍經驗藥水
			34116, // 2: 6倍經驗藥水
			34115, // 3: 5.5倍經驗藥水
			34114, // 4: 5倍經驗藥水
			34112, // 5: 4倍經驗藥水
			34111, // 6: 3.5倍經驗藥水
			34110, // 7: 3倍經驗藥水
			34109, // 8: 2.5倍經驗藥水
			34108, // 9: 2倍經驗藥水
			34107  // 10: 1.5倍經驗藥水
		};

		public static readonly ushort[] Mario2Prizes = new ushort[11]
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

		public static readonly ushort[] Mario3Prizes = new ushort[11]
		{
			30063, // 0: 彩票 (安慰獎)
			62009, // 1: 26%爆擊鑽
			34152, // 2: 拆卸鉗子
			21159, // 3: 黃金戰甲
			24125, // 4: 金質翼靴
			23132, // 5: 金質魔手甲
			34020, // 6: 神秘套裝盒
			34015, // 7: 琉璃石袋
			34016, // 8: 百科叢書
			32162, // 9: 披薩
			33019  // 10: 痊癒藥水
		};

		// 20-slot wheel prize table (1-based index 1..20, AC 71 sub=21 大轉盤 RE_0053e304 / RE_0053e52c)
		public static readonly ushort[] Wheel21Prizes = new ushort[21]
		{
			0,
			32162, // 1: 披薩
			34138, // 2: 1%經驗藥丸
			33044, // 3: 燙手蕃薯
			34029, // 4: 夢守丸
			34169, // 5: 竹蜻蜓
			32173, // 6: 豚骨拉麵
			34007, // 7: 遊樂代幣
			30135, // 8: 許願幣
			34107, // 9: 1.5倍經驗藥水
			34137, // 10: 遺忘寵卷
			34164, // 11: 逃生按鈕
			25604, // 12: 快遞噴射器
			46004, // 13: 鳳凰羽毛
			34089, // 14: 遺忘捲軸
			51142, // 15: 琉璃石兌換卡
			34155, // 16: 拆卸小鉗子
			33040, // 17: 紅琉璃
			33041, // 18: 藍琉璃
			33042, // 19: 黃琉璃
			33043  // 20: 綠琉璃
		};

		// Official 抓娃娃機 (mall_p3.asp): 60% 1%經驗藥丸, 20%/16%/3%/1% pet tickets
		public static readonly ushort[] ClawTier20 = new ushort[4] { 30104, 30105, 30106, 30107 };
		public static readonly ushort[] ClawTier16 = new ushort[3] { 30109, 30110, 30112 };
		public static readonly ushort[] ClawTier3  = new ushort[4] { 30114, 30115, 30116, 30117 };
		public static readonly ushort[] ClawTier1  = new ushort[4] { 30119, 30120, 30121, 30122 };

		// Official 拳擊機 / 遊戲機 reward pool (mall_p3.asp)
		public static readonly ushort[] BoxingPrizes = new ushort[10]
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

		// 翻翻樂 (AC 71 sub=16 + AC 57 sub=9) 依配對數 (0/1/2) 分層獎池，皆為 Item.dat 已驗證道具
		public static readonly ushort[] FlipCardTier0Prizes = new ushort[3]
		{
			32162, // 披薩
			34138, // 1%經驗藥丸
			33044  // 燙手蕃薯
		};

		public static readonly ushort[] FlipCardTier1Prizes = new ushort[4]
		{
			34169, // 竹蜻蜓
			32173, // 豚骨拉麵
			34029, // 夢守丸
			34107  // 1.5倍經驗藥水
		};

		public static readonly ushort[] FlipCardTier2Prizes = new ushort[4]
		{
			46004, // 鳳凰羽毛
			34089, // 遺忘捲軸
			51142, // 琉璃石兌換卡
			34155  // 拆卸小鉗子
		};

		public static readonly ushort[] FlipCardPrizes = new ushort[11]
		{
			32162, 34138, 33044,
			34169, 32173, 34029, 34107,
			46004, 34089, 51142, 34155
		};

		// 戳戳樂 (AC 71 sub=20) 獎池，皆為 Item.dat 已驗證道具
		public static readonly ushort[] PokePrizes = new ushort[10]
		{
			34138, // 1%經驗藥丸
			32162, // 披薩
			34169, // 竹蜻蜓
			46004, // 鳳凰羽毛
			33040, // 紅琉璃
			33041, // 藍琉璃
			33042, // 黃琉璃
			33043, // 綠琉璃
			34029, // 夢守丸
			34107  // 1.5倍經驗藥水
		};

		internal sealed class FlipCardSession
		{
			public readonly object SyncRoot = new object();
			public readonly byte[] Cards = new byte[9];   // 1..8 used (4 pairs of icons 1..4)
			public readonly bool[] Flipped = new bool[9]; // 1..8 used
			public byte FlipCount;
			public byte PairMatches;
			public byte FirstOfPairIcon;
			public byte PayMode;
			public ushort SpentTokenItemId;
		}

		private static readonly ConcurrentDictionary<uint, FlipCardSession> _flipSessions = new ConcurrentDictionary<uint, FlipCardSession>();

		internal static void ClearFlipCardSession(uint charId)
		{
			if (charId == 0)
			{
				return;
			}
			FlipCardSession removed;
			_flipSessions.TryRemove(charId, out removed);
		}

		internal static bool HasActiveFlipCardSession(uint charId)
		{
			if (charId == 0)
			{
				return false;
			}
			return _flipSessions.ContainsKey(charId);
		}

		private static readonly object _rngLock = new object();
		private static readonly Random _rng = new Random();

		public override int ID
		{
			get
			{
				return 71;
			}
		}

		private static bool HasRemaining(RecievePacket p, int bytes)
		{
			if (p == null || p.Buffer == null || bytes < 0)
			{
				return false;
			}
			int len = p.Buffer.Length;
			int ptr = p.GetPtr();
			return ptr >= 0 && ptr <= len && ptr <= p.Count && (len - ptr) >= bytes && (p.Count - ptr) >= bytes;
		}

		private static string FormatRawHex(RecievePacket p)
		{
			if (p == null || p.Buffer == null)
			{
				return "";
			}
			int count = p.Count;
			if (count < 0)
			{
				count = 0;
			}
			if (count > p.Buffer.Length)
			{
				count = p.Buffer.Length;
			}
			if (count == 0)
			{
				return "";
			}
			return BitConverter.ToString(p.Buffer, 0, count);
		}

		private static void LogDebug(string message)
		{
			try
			{
				File.AppendAllText(System.ServerLog.LogPath("_playground_debug.log"),
					string.Format("[{0}] {1}\r\n", DateTime.Now.ToString("HH:mm:ss"), message));
			}
			catch
			{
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

		// Verified active machines with full RECV/SEND protocol & prize tables
		private static bool IsImplementedMachineSub(byte sub)
		{
			return sub == 6 || sub == 7 || sub == 8 || sub == 9
				|| sub == 10 || sub == 11 || sub == 12 || sub == 14
				|| sub == 16 || sub == 19 || sub == 20
				|| sub == 21 || sub == 22;
		}

		// All active AC71 jump-table entries (sub=6..12,14,16,19..22) are now fully implemented;
		// sub=13, 15, 17, 18 jump to default ignore in client (0x006e3362 / 0x006d15cd).
		private static bool IsStubJumpTableSub(byte sub)
		{
			return false;
		}

		public static bool IsValidDatItem(ushort itemId)
		{
			if (itemId == 0)
			{
				return false;
			}
			if (ItemDatLoader.Loaded)
			{
				ItemPriceInfo info = ItemDatLoader.Get(itemId);
				return info != null && info.ItemID == itemId;
			}
			return true;
		}

		public static ushort ResolveSafePrizeItemId(ushort itemId)
		{
			if (IsValidDatItem(itemId))
			{
				return itemId;
			}
			return FallbackPrizeItemId;
		}

		public static ushort[] GetAllConfiguredPrizeItemIds()
		{
			List<ushort> ids = new List<ushort>();
			HashSet<ushort> seen = new HashSet<ushort>();
			AddUniqueNonZero(ids, seen, FallbackPrizeItemId);
			AddUniqueNonZero(ids, seen, ClawConsolationItemId);
			AddUniqueNonZero(ids, seen, Gacha1Prizes);
			AddUniqueNonZero(ids, seen, Gacha2Prizes);
			AddUniqueNonZero(ids, seen, Slot1Prizes);
			AddUniqueNonZero(ids, seen, Slot2Prizes);
			AddUniqueNonZero(ids, seen, Slot19Prizes);
			AddUniqueNonZero(ids, seen, Mario1Prizes);
			AddUniqueNonZero(ids, seen, Mario2Prizes);
			AddUniqueNonZero(ids, seen, Mario3Prizes);
			AddUniqueNonZero(ids, seen, Wheel21Prizes);
			AddUniqueNonZero(ids, seen, ClawTier20);
			AddUniqueNonZero(ids, seen, ClawTier16);
			AddUniqueNonZero(ids, seen, ClawTier3);
			AddUniqueNonZero(ids, seen, ClawTier1);
			AddUniqueNonZero(ids, seen, BoxingPrizes);
			AddUniqueNonZero(ids, seen, FlipCardPrizes);
			AddUniqueNonZero(ids, seen, PokePrizes);
			return ids.ToArray();
		}

		private static void AddUniqueNonZero(List<ushort> list, HashSet<ushort> seen, ushort id)
		{
			if (id != 0 && seen.Add(id))
			{
				list.Add(id);
			}
		}

		private static void AddUniqueNonZero(List<ushort> list, HashSet<ushort> seen, ushort[] table)
		{
			if (table == null) return;
			for (int i = 0; i < table.Length; i++)
			{
				AddUniqueNonZero(list, seen, table[i]);
			}
		}

		public static byte ComputeSlotPrizeIndex(byte reel1, byte reel2, byte reel3)
		{
			if (reel1 == reel2 && reel2 == reel3 && reel1 >= 1 && reel1 <= 8)
			{
				return reel1; // 1..8 -> 擎光..發光彩鑽
			}
			if (reel2 == 8 && reel3 == 8)
			{
				return 9; // 紫彩鑽
			}
			if (reel3 == 8)
			{
				return 10; // 紅彩鑽
			}
			return 0; // 彩票 (安慰獎)
		}

		public override void ProcessPkt(Player r, RecievePacket p)
		{
			if (r == null || p == null || p.Buffer == null)
			{
				return;
			}
			if (!HasRemaining(p, 1))
			{
				r.Send(Tools.FromFormat("bb", 20, 8));
				return;
			}
			string rawHex = FormatRawHex(p);
			byte sub = p.Unpack8();

			if (IsStubJumpTableSub(sub))
			{
				if (r.Inv != null && !HasSpaceForOne(r, ResolveSafePrizeItemId(FallbackPrizeItemId)))
				{
					LogDebug(string.Format("AC71 [STUB-FULLBAG] char={0} sub={1} raw={2} -> 71,{1},5", r.CharID, sub, rawHex));
					r.Send(Tools.FromFormat("bbb", 71, sub, 5));
					return;
				}
				LogDebug(string.Format("AC71 [STUB-UNLOCK] char={0} sub={1} raw={2} -> 71,{1},2", r.CharID, sub, rawHex));
				r.Send(Tools.FromFormat("bbb", 71, sub, 2));
				return;
			}

			if (!IsImplementedMachineSub(sub))
			{
				LogDebug(string.Format("AC71 [UNHANDLED] char={0} sub={1} raw={2} -> 20,8", r.CharID, sub, rawHex));
				PacketTrace.Unhandled(r, p, "AC71 unhandled sub");
				r.Send(Tools.FromFormat("bb", 20, 8));
				return;
			}

			byte payMode = 0;
			if (HasRemaining(p, 1))
			{
				payMode = p.Unpack8();
				if (sub == 19 && HasRemaining(p, 1))
				{
					payMode = p.Unpack8();
				}
			}
			else if (sub != 11 && sub != 12 && sub != 14)
			{
				LogDebug(string.Format("AC71 [TRUNCATED] char={0} sub={1} raw={2} -> 71,{1},2", r.CharID, sub, rawHex));
				r.Send(Tools.FromFormat("bbb", 71, sub, 2));
				return;
			}
			// Machines launched directly from Mall Game Room (AC 75,4) skip the physical
			// playground payment-mode dialog ([0x008b447c]), leaving payMode byte == 0.
			// Treat 0 as IM points (payMode=1).
			if (payMode == 0)
			{
				payMode = 1;
			}
			LogDebug(string.Format("AC71 char={0} sub={1} payMode={2} raw={3}", r.CharID, sub, payMode, rawHex));

			if (r.Inv == null || IsPlayerBusy(r) || (payMode != 1 && payMode != 2))
			{
				if (payMode == 1 && r.UserAcc != null) AC75.SendBalance(r);
				r.Send(Tools.FromFormat("bbb", 71, sub, 2));
				return;
			}

			try
			{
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
					HandleSlotMachine(r, 8, payMode, Slot1Prizes);
					return;
				case 9:
					HandleBoxing(r, payMode);
					return;
				case 10:
					HandleSlotMachine(r, 10, payMode, Slot2Prizes);
					return;
				case 11:
					HandleMarioMachine(r, 11, payMode, Mario1Prizes);
					return;
				case 12:
					HandleMarioMachine(r, 12, payMode, Mario2Prizes);
					return;
				case 14:
					HandleMarioMachine(r, 14, payMode, Mario3Prizes);
					return;
				case 16:
					HandleFlipCardStart(r, payMode);
					return;
				case 19:
					HandleSlotMachine(r, 19, payMode, Slot19Prizes);
					return;
				case 20:
					HandlePoke(r, payMode);
					return;
				case 21:
					HandleWheel21(r, payMode);
					return;
				}
			}
			catch (Exception ex)
			{
				LogDebug(string.Format("AC71 [EX] char={0} sub={1} err={2}", r.CharID, sub, ex.Message));
				r.Send(Tools.FromFormat("bbb", 71, sub, 2));
			}
		}

		private static int NextInt(int minValue, int maxValue)
		{
			lock (_rngLock)
			{
				return _rng.Next(minValue, maxValue);
			}
		}

		public static bool IsPlaygroundTokenItem(ushort itemId)
		{
			return itemId == PlaygroundTokenItemId || itemId == JoyTokenItemId || itemId == ArcadeTokenItemId;
		}

		private static bool TryPay(Player r, byte payMode, int imCost, byte tokenCost)
		{
			ushort spentTokenId;
			return TryPay(r, payMode, imCost, tokenCost, out spentTokenId);
		}

		private static bool TryPay(Player r, byte payMode, int imCost, byte tokenCost, out ushort spentTokenId)
		{
			spentTokenId = PlaygroundTokenItemId;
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
					if (it != null && IsPlaygroundTokenItem(it.ItemID) && it.Ammt > 0)
					{
						totalTokens += it.Ammt;
					}
				}
				if (totalTokens < tokenCost)
				{
					return false;
				}
				int rem = tokenCost;
				List<KeyValuePair<ushort, byte>> removedTokens = new List<KeyValuePair<ushort, byte>>();
				for (byte s = 1; s <= 50 && rem > 0; s++)
				{
					InvItem it = r.Inv[s];
					if (it != null && IsPlaygroundTokenItem(it.ItemID) && it.Ammt > 0)
					{
						ushort tokId = it.ItemID;
						byte take = (byte)Math.Min(rem, (int)it.Ammt);
						InvItem removed = r.Inv.RemoveItem(s, take, true); // Emits S->C AC 23, 9
						if (removed != null && removed.ItemID == tokId && removed.Ammt > 0)
						{
							removedTokens.Add(new KeyValuePair<ushort, byte>(tokId, removed.Ammt));
							rem -= removed.Ammt;
						}
					}
				}
				if (rem > 0)
				{
					for (int ri = 0; ri < removedTokens.Count; ri++)
					{
						r.Inv.AddItem(removedTokens[ri].Key, removedTokens[ri].Value);
					}
					return false;
				}
				if (removedTokens.Count > 0)
				{
					spentTokenId = removedTokens[0].Key;
				}
				return true;
			}
			if (payMode == 1)
			{
				if (r.UserAcc == null) return false;
				return AC75.DeductIM(r, imCost); // Emits S->C AC 75, 3 and 75, 9
			}
			return false;
		}

		public static void RefundPayment(Player r, byte payMode, int imCost, byte tokenCost)
		{
			RefundPayment(r, payMode, imCost, tokenCost, PlaygroundTokenItemId);
		}

		public static void RefundPayment(Player r, byte payMode, int imCost, byte tokenCost, ushort tokenItemId)
		{
			if (r == null) return;
			if (payMode == 1 && imCost > 0)
			{
				AC75.RefundImOrLog(r, imCost, "AC71.RefundPayment"); // Emits S->C AC 75, 3 and 75, 9
			}
			else if (payMode == 2 && tokenCost > 0 && r.Inv != null)
			{
				ushort refundTok = IsPlaygroundTokenItem(tokenItemId) ? tokenItemId : PlaygroundTokenItemId;
				r.Inv.AddItem(refundTok, tokenCost);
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

		private static int TryAddPrizeItem(Player r, ushort itemId)
		{
			if (r == null || r.Inv == null || !IsValidDatItem(itemId))
			{
				return 0;
			}
			try
			{
				return r.Inv.AddItem(itemId, 1);
			}
			catch
			{
				return 0;
			}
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
			if (!IsValidDatItem(itemId))
			{
				LogDebug(string.Format("AC71 [FALLBACK] char={0} sub={1} invalidItem={2} -> idx=1 item={3}", r.CharID, sub, itemId, FallbackPrizeItemId));
				prizeIdx = 1;
				itemId = ResolveSafePrizeItemId(table[1]);
			}
			if (!HasSpaceForOne(r, itemId))
			{
				if (payMode == 1 && r.UserAcc != null) AC75.SendBalance(r);
				r.Send(Tools.FromFormat("bbb", 71, sub, 2));
				return;
			}
			ushort spentTokenId;
			if (!TryPay(r, payMode, GachaImCost, StandardTokenCost, out spentTokenId))
			{
				r.Send(Tools.FromFormat("bbb", 71, sub, 2));
				return;
			}
			int added = TryAddPrizeItem(r, itemId);
			if (added <= 0)
			{
				RefundPayment(r, payMode, GachaImCost, StandardTokenCost, spentTokenId);
				r.Send(Tools.FromFormat("bbb", 71, sub, 2));
				return;
			}
			if (Game.Player.OnPlayerDirty != null && r.CharID > 0)
			{
				Game.Player.OnPlayerDirty(r.CharID, r);
			}
			LogDebug(string.Format("AC71 [AWARD] char={0} sub={1} payMode={2} prizeIdx={3} itemId={4} qty=1", r.CharID, sub, payMode, prizeIdx, itemId));
			// RE_00563a24: byte[1]=1, byte[2]=prizeIdx (1..10), byte[3]->form+0x43
			r.Send(Tools.FromFormat("bbbbb", 71, sub, 1, prizeIdx, 0));
		}

		private static void HandleSlotMachine(Player r, byte sub, byte payMode, ushort[] table)
		{
			byte reel1 = RollSlotSymbol();
			byte reel2 = RollSlotSymbol();
			byte reel3 = RollSlotSymbol();
			byte prizeIdx = ComputeSlotPrizeIndex(reel1, reel2, reel3);
			ushort itemId = table[prizeIdx];
			if (!IsValidDatItem(itemId))
			{
				LogDebug(string.Format("AC71 [FALLBACK] char={0} sub={1} invalidItem={2} -> idx=0", r.CharID, sub, itemId));
				prizeIdx = 0;
				reel1 = 1;
				reel2 = 2;
				reel3 = 3;
				itemId = ResolveSafePrizeItemId(table[0]);
			}
			if (!HasSpaceForOne(r, itemId))
			{
				if (payMode == 1 && r.UserAcc != null) AC75.SendBalance(r);
				r.Send(Tools.FromFormat("bbb", 71, sub, 2));
				return;
			}
			ushort spentTokenId;
			if (!TryPay(r, payMode, StandardMachineImCost, StandardTokenCost, out spentTokenId))
			{
				if (payMode == 1 && r.UserAcc != null) AC75.SendBalance(r);
				r.Send(Tools.FromFormat("bbb", 71, sub, 2));
				return;
			}
			int added = TryAddPrizeItem(r, itemId);
			if (added <= 0)
			{
				RefundPayment(r, payMode, StandardMachineImCost, StandardTokenCost, spentTokenId);
				r.Send(Tools.FromFormat("bbb", 71, sub, 2));
				return;
			}
			if (Game.Player.OnPlayerDirty != null && r.CharID > 0)
			{
				Game.Player.OnPlayerDirty(r.CharID, r);
			}
			LogDebug(string.Format("AC71 [AWARD] char={0} sub={1} payMode={2} prizeIdx={3} reels={4},{5},{6} itemId={7} qty=1",
				r.CharID, sub, payMode, prizeIdx, reel1, reel2, reel3, itemId));
			// RE_00567760 / RE_005689fc / RE_0056ab44: byte[1]=1, byte[2]=prizeIdx (0..10), byte[3..5]=reel1..3, byte[6]->form+0x84
			r.Send(Tools.FromFormat("bbbbbbbb", 71, sub, 1, prizeIdx, reel1, reel2, reel3, 0));
		}

		private static void HandleMarioMachine(Player r, byte sub, byte payMode, ushort[] prizes)
		{
			if (r == null || r.Inv == null || IsPlayerBusy(r) || prizes == null || prizes.Length == 0)
			{
				if (r != null)
				{
					if (payMode == 1 && r.UserAcc != null) AC75.SendBalance(r);
					r.Send(Tools.FromFormat("bbb", 71, sub, (byte)2));
				}
				return;
			}
			byte prizeIdx = (byte)NextInt(0, prizes.Length);
			byte r1 = (byte)NextInt(1, 9);
			byte r2 = (byte)NextInt(1, 9);
			byte r3 = (byte)NextInt(1, 9);
			ushort rawItemId = prizes[prizeIdx];
			ushort itemId = ResolveSafePrizeItemId(rawItemId);
			if (itemId != rawItemId)
			{
				LogDebug(string.Format("AC71 [FALLBACK] char={0} sub={1} invalidItem={2} -> item={3}", r.CharID, sub, rawItemId, itemId));
			}
			if (!HasSpaceForOne(r, itemId))
			{
				if (payMode == 1 && r.UserAcc != null) AC75.SendBalance(r);
				r.Send(Tools.FromFormat("bbb", 71, sub, (byte)5));
				return;
			}
			ushort spentTokenId;
			if (!TryPay(r, payMode, StandardMachineImCost, StandardTokenCost, out spentTokenId))
			{
				if (payMode == 1 && r.UserAcc != null) AC75.SendBalance(r);
				r.Send(Tools.FromFormat("bbb", 71, sub, (byte)2));
				return;
			}
			int added = TryAddPrizeItem(r, itemId);
			if (added <= 0)
			{
				RefundPayment(r, payMode, StandardMachineImCost, StandardTokenCost, spentTokenId);
				r.Send(Tools.FromFormat("bbb", 71, sub, (byte)5));
				return;
			}
			if (Game.Player.OnPlayerDirty != null && r.CharID > 0)
			{
				Game.Player.OnPlayerDirty(r.CharID, r);
			}
			LogDebug(string.Format("AC71 [AWARD-MARIO] char={0} sub={1} payMode={2} prizeIdx={3} reels={4},{5},{6} itemId={7} qty=1",
				r.CharID, sub, payMode, prizeIdx, r1, r2, r3, itemId));
			r.Send(Tools.FromFormat("bbb", 71, sub, (byte)1));
			if (prizeIdx >= 1 && prizeIdx <= 3)
			{
				r.Send(Tools.FromFormat("bbbbbbbbb", 71, sub, (byte)4, prizeIdx, r1, r2, r3, (byte)1, (byte)1));
			}
			else
			{
				r.Send(Tools.FromFormat("bbbbbbbb", 71, sub, (byte)3, prizeIdx, r1, r2, r3, (byte)1));
			}
		}

		private static void HandleWheel21(Player r, byte payMode)
		{
			byte prizeIdx = (byte)NextInt(1, Wheel21Prizes.Length);
			ushort itemId = Wheel21Prizes[prizeIdx];
			ushort safeItemId = ResolveSafePrizeItemId(itemId);
			if (safeItemId != itemId)
			{
				LogDebug(string.Format("AC71 [FALLBACK] char={0} sub=21 invalidItem={1} -> item={2}", r.CharID, itemId, safeItemId));
				itemId = safeItemId;
			}
			if (!HasSpaceForOne(r, itemId))
			{
				if (payMode == 1 && r.UserAcc != null) AC75.SendBalance(r);
				r.Send(Tools.FromFormat("bbb", 71, 21, 2));
				return;
			}
			ushort spentTokenId;
			if (!TryPay(r, payMode, StandardMachineImCost, StandardTokenCost, out spentTokenId))
			{
				if (payMode == 1 && r.UserAcc != null) AC75.SendBalance(r);
				r.Send(Tools.FromFormat("bbb", 71, 21, 2));
				return;
			}
			int added = TryAddPrizeItem(r, itemId);
			if (added <= 0)
			{
				RefundPayment(r, payMode, StandardMachineImCost, StandardTokenCost, spentTokenId);
				r.Send(Tools.FromFormat("bbb", 71, 21, 2));
				return;
			}
			if (Game.Player.OnPlayerDirty != null && r.CharID > 0)
			{
				Game.Player.OnPlayerDirty(r.CharID, r);
			}
			LogDebug(string.Format("AC71 [AWARD] char={0} sub=21 payMode={1} prizeIdx={2} itemId={3} qty=1",
				r.CharID, payMode, prizeIdx, itemId));
			// RE_0053e304 / RE_0053e52c: S->C 71, 21, 3, prizeIdx(1..20), qty(1)
			r.Send(Tools.FromFormat("bbbbb", 71, 21, 3, prizeIdx, (byte)1));
		}

		private static void HandleClaw(Player r, byte payMode)
		{
			int roll = NextInt(0, 100);
			ushort itemId;
			if (roll < 60)
			{
				itemId = ClawConsolationItemId; // 1%經驗藥丸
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
			ushort safeItemId = ResolveSafePrizeItemId(itemId);
			if (safeItemId != itemId)
			{
				LogDebug(string.Format("AC71 [FALLBACK] char={0} sub=7 invalidItem={1} -> item={2}", r.CharID, itemId, safeItemId));
				itemId = safeItemId;
			}
			if (!HasSpaceForOne(r, itemId))
			{
				if (payMode == 1 && r.UserAcc != null) AC75.SendBalance(r);
				r.Send(Tools.FromFormat("bbb", 71, 7, 2));
				return;
			}
			ushort spentTokenId;
			if (!TryPay(r, payMode, StandardMachineImCost, StandardTokenCost, out spentTokenId))
			{
				r.Send(Tools.FromFormat("bbb", 71, 7, 2));
				return;
			}
			int added = TryAddPrizeItem(r, itemId);
			if (added <= 0)
			{
				RefundPayment(r, payMode, StandardMachineImCost, StandardTokenCost, spentTokenId);
				r.Send(Tools.FromFormat("bbb", 71, 7, 2));
				return;
			}
			if (Game.Player.OnPlayerDirty != null && r.CharID > 0)
			{
				Game.Player.OnPlayerDirty(r.CharID, r);
			}
			LogDebug(string.Format("AC71 [AWARD] char={0} sub=7 payMode={1} itemId={2} qty=1", r.CharID, payMode, itemId));
			// RECV [1] (0x006e1c02): sub2=1 start/accept, sub2=2 fail/unlock, sub2=3 (RE_005330d0) itemId(uint32 LE) + qty(byte)
			r.Send(Tools.FromFormat("bbb", 71, 7, 1));
			r.Send(Tools.FromFormat("bbbDb", 71, 7, 3, (uint)itemId, (byte)1));
		}

		private static void HandleBoxing(Player r, byte payMode)
		{
			int idx = NextInt(0, BoxingPrizes.Length);
			ushort itemId = BoxingPrizes[idx];
			ushort safeItemId = ResolveSafePrizeItemId(itemId);
			if (safeItemId != itemId)
			{
				LogDebug(string.Format("AC71 [FALLBACK] char={0} sub=9 invalidItem={1} -> item={2}", r.CharID, itemId, safeItemId));
				itemId = safeItemId;
			}
			if (!HasSpaceForOne(r, itemId))
			{
				if (payMode == 1 && r.UserAcc != null) AC75.SendBalance(r);
				r.Send(Tools.FromFormat("bbb", 71, 9, 2));
				return;
			}
			ushort spentTokenId;
			if (!TryPay(r, payMode, StandardMachineImCost, StandardTokenCost, out spentTokenId))
			{
				r.Send(Tools.FromFormat("bbb", 71, 9, 2));
				return;
			}
			int added = TryAddPrizeItem(r, itemId);
			if (added <= 0)
			{
				RefundPayment(r, payMode, StandardMachineImCost, StandardTokenCost, spentTokenId);
				r.Send(Tools.FromFormat("bbb", 71, 9, 2));
				return;
			}
			if (Game.Player.OnPlayerDirty != null && r.CharID > 0)
			{
				Game.Player.OnPlayerDirty(r.CharID, r);
			}
			LogDebug(string.Format("AC71 [AWARD] char={0} sub=9 payMode={1} itemId={2} qty=1", r.CharID, payMode, itemId));
			// RECV [3] (0x006e1def): sub2=1 start/accept, sub2=2 fail/unlock, sub2=3 state, sub2=4 (0x006e1e54 -> 0x005349f0) itemId(uint32 LE) + qty(byte)
			r.Send(Tools.FromFormat("bbb", 71, 9, 1));
			r.Send(Tools.FromFormat("bbbDb", 71, 9, 4, (uint)itemId, (byte)1));
		}

		private static void HandleFlipCardStart(Player r, byte payMode)
		{
			if (r == null || r.CharID == 0 || IsPlayerBusy(r))
			{
				if (r != null)
				{
					if (payMode == 1 && r.UserAcc != null) AC75.SendBalance(r);
					r.Send(Tools.FromFormat("bbb", 71, 16, 2));
				}
				return;
			}
			if (_flipSessions.ContainsKey(r.CharID))
			{
				LogDebug(string.Format("AC71 [FLIP-DUP-START] char={0} payMode={1} -> reject without charging", r.CharID, payMode));
				if (payMode == 1 && r.UserAcc != null) AC75.SendBalance(r);
				r.Send(Tools.FromFormat("bbb", 71, 16, 2));
				return;
			}
			ushort spaceCheckItem = ResolveSafePrizeItemId(FallbackPrizeItemId);
			if (!HasSpaceForOne(r, spaceCheckItem))
			{
				if (payMode == 1 && r.UserAcc != null) AC75.SendBalance(r);
				r.Send(Tools.FromFormat("bbb", 71, 16, 2));
				return;
			}
			ushort spentTokenId;
			if (!TryPay(r, payMode, StandardMachineImCost, StandardTokenCost, out spentTokenId))
			{
				if (payMode == 1 && r.UserAcc != null) AC75.SendBalance(r);
				r.Send(Tools.FromFormat("bbb", 71, 16, 2));
				return;
			}

			byte[] deck = new byte[8] { 1, 1, 2, 2, 3, 3, 4, 4 };
			for (int i = deck.Length - 1; i > 0; i--)
			{
				int j = NextInt(0, i + 1);
				byte tmp = deck[i];
				deck[i] = deck[j];
				deck[j] = tmp;
			}

			FlipCardSession session = new FlipCardSession();
			for (int i = 0; i < 8; i++)
			{
				session.Cards[i + 1] = deck[i];
			}
			session.FlipCount = 0;
			session.PairMatches = 0;
			session.FirstOfPairIcon = 0;
			session.PayMode = payMode;
			session.SpentTokenItemId = spentTokenId;
			_flipSessions[r.CharID] = session;

			if (Game.Player.OnPlayerDirty != null && r.CharID > 0)
			{
				Game.Player.OnPlayerDirty(r.CharID, r);
			}
			LogDebug(string.Format("AC71 [FLIP-START] char={0} payMode={1} board={2},{3},{4},{5},{6},{7},{8},{9}",
				r.CharID, payMode, deck[0], deck[1], deck[2], deck[3], deck[4], deck[5], deck[6], deck[7]));
			// FUN_00559f6c: S->C 57, 9, 6 resets and starts Flip-Card board
			r.Send(Tools.FromFormat("bbb", 57, 9, 6));
		}

		private static ushort PickFlipCardPrize(byte pairMatches)
		{
			ushort[] pool;
			if (pairMatches >= 2)
			{
				pool = FlipCardTier2Prizes;
			}
			else if (pairMatches == 1)
			{
				pool = FlipCardTier1Prizes;
			}
			else
			{
				pool = FlipCardTier0Prizes;
			}
			return ResolveSafePrizeItemId(pool[NextInt(0, pool.Length)]);
		}

		internal static void HandleFlipCardAction(Player r, byte action, byte cardIdx, bool hasCardIdx)
		{
			if (r == null)
			{
				return;
			}
			if (IsPlayerBusy(r))
			{
				r.Send(Tools.FromFormat("bb", 20, 8));
				return;
			}
			FlipCardSession session = null;
			bool hasSession = (r.CharID > 0) && _flipSessions.TryGetValue(r.CharID, out session) && session != null;

			if (action == 1 || action == 2)
			{
				if (hasSession)
				{
					r.Send(Tools.FromFormat("bbb", 57, 9, 6));
				}
				else
				{
					r.Send(Tools.FromFormat("bb", 20, 8));
				}
				return;
			}

			if (action == 4)
			{
				if (!hasSession)
				{
					r.Send(Tools.FromFormat("bb", 20, 8));
					return;
				}
				byte[] revealBoard = new byte[8];
				lock (session.SyncRoot)
				{
					for (int i = 0; i < 8; i++)
					{
						revealBoard[i] = session.Cards[i + 1];
					}
				}
				ClearFlipCardSession(r.CharID);
				r.Send(Tools.FromFormat("bbbbbbbbbbb", 57, 9, 4,
					revealBoard[0], revealBoard[1], revealBoard[2], revealBoard[3],
					revealBoard[4], revealBoard[5], revealBoard[6], revealBoard[7]));
				return;
			}

			if (action == 3)
			{
				if (!hasSession)
				{
					r.Send(Tools.FromFormat("bb", 20, 8));
					return;
				}
				if (!hasCardIdx || cardIdx < 1 || cardIdx > 8)
				{
					r.Send(Tools.FromFormat("bb", 20, 8));
					return;
				}

				byte iconId = 0;
				byte flipCount = 0;
				byte finalPairs = 0;
				byte payMode = 0;
				ushort spentTokenId = PlaygroundTokenItemId;
				bool finished = false;
				bool rejected = false;
				byte[] boardSnapshot = null;

				lock (session.SyncRoot)
				{
					if (session.FlipCount >= 4 || session.Flipped[cardIdx])
					{
						rejected = true;
					}
					else
					{
					session.Flipped[cardIdx] = true;
					session.FlipCount++;
					iconId = session.Cards[cardIdx];
					flipCount = session.FlipCount;

					if (flipCount == 1 || flipCount == 3)
					{
						session.FirstOfPairIcon = iconId;
					}
					else if (flipCount == 2)
					{
						if (iconId == session.FirstOfPairIcon)
						{
							// Client FUN_00559014 locks board (+0x72=1) and enters win animation on first-pair match;
							// finish immediately with top-tier prize so client never deadlocks waiting for reward.
							session.PairMatches = 2;
							finished = true;
						}
						else
						{
							// Client FUN_0055859c(..., 1) flips all cards face-down after a mismatch;
							// reset Flipped[] so cards 1..8 can be legally re-picked on flips #3 and #4.
							for (int fi = 1; fi <= 8; fi++)
							{
								session.Flipped[fi] = false;
							}
						}
						session.FirstOfPairIcon = 0;
					}
					else if (flipCount == 4)
					{
						if (iconId == session.FirstOfPairIcon)
						{
							session.PairMatches = 1;
						}
						session.FirstOfPairIcon = 0;
						finished = true;
					}

					if (finished)
					{
						finalPairs = session.PairMatches;
						payMode = session.PayMode;
						spentTokenId = session.SpentTokenItemId;
						boardSnapshot = new byte[8];
						for (int i = 0; i < 8; i++)
						{
							boardSnapshot[i] = session.Cards[i + 1];
						}
					}
					}
				}
				if (rejected)
				{
					r.Send(Tools.FromFormat("bb", 20, 8));
					return;
				}

				// S->C 57, 9, 3, cardIdx, iconId, flipCount (6 bytes payload)
				r.Send(Tools.FromFormat("bbbbbb", 57, 9, 3, cardIdx, iconId, flipCount));

				if (finished)
				{
					ClearFlipCardSession(r.CharID);
					// Grant prize BEFORE revealing full board so a full-bag failure refunds cleanly without partial reveal
					ushort itemId = PickFlipCardPrize(finalPairs);
					int added = TryAddPrizeItem(r, itemId);
					if (added <= 0)
					{
						RefundPayment(r, payMode, StandardMachineImCost, StandardTokenCost, spentTokenId);
						r.Send(Tools.FromFormat("bbb", 71, 16, 2));
						return;
					}
					// 1. Reveal full 8-card board: S->C 57, 9, 4, cards[1..8] (11 bytes payload)
					r.Send(Tools.FromFormat("bbbbbbbbbbb", 57, 9, 4,
						boardSnapshot[0], boardSnapshot[1], boardSnapshot[2], boardSnapshot[3],
						boardSnapshot[4], boardSnapshot[5], boardSnapshot[6], boardSnapshot[7]));
					if (Game.Player.OnPlayerDirty != null && r.CharID > 0)
					{
						Game.Player.OnPlayerDirty(r.CharID, r);
					}
					LogDebug(string.Format("AC71 [AWARD] char={0} sub=16 pairs={1} itemId={2} qty=1",
						r.CharID, finalPairs, itemId));
					// 2. Emit RE_00559de4: S->C 71, 16, 4, itemId(uint32 LE), qty(1)
					r.Send(Tools.FromFormat("bbbDb", 71, 16, 4, (uint)itemId, (byte)1));
				}
				return;
			}

			if (!hasSession)
			{
				r.Send(Tools.FromFormat("bb", 20, 8));
			}
		}

		private static void HandlePoke(Player r, byte payMode)
		{
			int idx = NextInt(0, PokePrizes.Length);
			ushort itemId = PokePrizes[idx];
			ushort safeItemId = ResolveSafePrizeItemId(itemId);
			if (safeItemId != itemId)
			{
				LogDebug(string.Format("AC71 [FALLBACK] char={0} sub=20 invalidItem={1} -> item={2}", r.CharID, itemId, safeItemId));
				itemId = safeItemId;
			}
			if (!HasSpaceForOne(r, itemId))
			{
				if (payMode == 1 && r.UserAcc != null) AC75.SendBalance(r);
				r.Send(Tools.FromFormat("bbb", 71, 20, 2));
				return;
			}
			ushort spentTokenId;
			if (!TryPay(r, payMode, StandardMachineImCost, StandardTokenCost, out spentTokenId))
			{
				if (payMode == 1 && r.UserAcc != null) AC75.SendBalance(r);
				r.Send(Tools.FromFormat("bbb", 71, 20, 2));
				return;
			}
			int added = TryAddPrizeItem(r, itemId);
			if (added <= 0)
			{
				RefundPayment(r, payMode, StandardMachineImCost, StandardTokenCost, spentTokenId);
				r.Send(Tools.FromFormat("bbb", 71, 20, 2));
				return;
			}
			if (Game.Player.OnPlayerDirty != null && r.CharID > 0)
			{
				Game.Player.OnPlayerDirty(r.CharID, r);
			}
			LogDebug(string.Format("AC71 [AWARD] char={0} sub=20 payMode={1} itemId={2} qty=1", r.CharID, payMode, itemId));
			// RE_00557840: S->C 71, 20, 3, itemId(uint32 LE), qty(1)
			r.Send(Tools.FromFormat("bbbDb", 71, 20, 3, (uint)itemId, (byte)1));
		}
	}
}
