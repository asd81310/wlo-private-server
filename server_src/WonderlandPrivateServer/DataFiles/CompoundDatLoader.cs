using System;
using System.Collections.Generic;
using System.IO;

namespace DataFiles
{
	public enum CompoundOutcome : byte
	{
		None = 0,
		GreatSuccess = 1,
		Success = 2,
		Downgrade = 3
	}

	public sealed class CompoundContext
	{
		/// <summary>0=未學, 1=初階(15997), 2=中階(15998), 3=高階(15999)</summary>
		public int AlchemyTier;

		/// <summary>對應鍊金技能等級 (0..30)</summary>
		public int AlchemySkillLevel;

		/// <summary>外部指定鍊金百科階級 (0..4)，會與投入格子中的百科取較高者</summary>
		public int BookTier;

		/// <summary>若為 true，投入超過 1 本鍊金百科時直接回傳失敗 (TOO_MANY_BOOKS)</summary>
		public bool RejectMultipleBooks;
	}

	public sealed class CompoundResult
	{
		public ushort ResultItemId;
		public byte ResultType;
		public byte ResultRank;
		public int AverageInputRank;
		public int TargetRank;
		public int MaxAllowedRank;
		public int BookTierUsed;
		public int MaterialCount;
		public CompoundOutcome Outcome;
		public bool MatchedThreeItemRule;
		public string FailureReason;
	}

	public static class CompoundDatLoader
	{
		public const ushort SkillIdBasicAlchemy = 15997;
		public const ushort SkillIdMidAlchemy = 15998;
		public const ushort SkillIdHighAlchemy = 15999;

		public const ushort Book1ItemId = 34009;
		public const ushort Book2ItemId = 34010;
		public const ushort Book3ItemId = 34011;
		public const ushort Book4ItemId = 34012;

		private const int RecordBytes = 8;
		private static Dictionary<int, List<byte>> _twoItemRules = new Dictionary<int, List<byte>>();
		private static Dictionary<int, List<byte>> _threeItemRules = new Dictionary<int, List<byte>>();
		private static int _ruleCount;

		public static bool Loaded { get; private set; }

		public static int Count
		{
			get { return _ruleCount; }
		}

		public static int GetAlchemyBookTier(ushort itemId)
		{
			switch (itemId)
			{
				case Book1ItemId: return 1;
				case Book2ItemId: return 2;
				case Book3ItemId: return 3;
				case Book4ItemId: return 4;
				default: return 0;
			}
		}

		public static bool IsAlchemyBook(ushort itemId)
		{
			return GetAlchemyBookTier(itemId) > 0;
		}

		/// <summary>
		/// 計算本次鍊金允許的最高產出物等 (Rank 上限)：
		/// - 未學鍊金術 (tier=0)：上限 10
		/// - 初階 15997 (tier=1)：14 + skillLv / 3（Lv30 最高 24）
		/// - 中階 15998 (tier=2)：22 + skillLv / 3（Lv30 最高 32）
		/// - 高階 15999 (tier=3)：30 + skillLv / 2（Lv30 最高 45）
		/// - 鍊金百科一~四 (bookTier=1..4)：額外 +bookTier * 4（最高 +16）
		/// </summary>
		public static int ComputeMaxAllowedRank(int alchemyTier, int alchemySkillLevel, int bookTier)
		{
			int tier = Clamp(alchemyTier, 0, 3);
			int lv = Clamp(alchemySkillLevel, 0, 30);
			if (tier > 0 && lv < 1) lv = 1;
			int book = Clamp(bookTier, 0, 4);

			int baseMax;
			switch (tier)
			{
				case 1:
					baseMax = 14 + (lv / 3);
					break;
				case 2:
					baseMax = 22 + (lv / 3);
					break;
				case 3:
					baseMax = 30 + (lv / 2);
					break;
				default:
					baseMax = 10;
					break;
			}
			return baseMax + (book * 4);
		}

		/// <summary>
		/// 計算本次鍊金的失敗（降階）機率（0..50%）：
		/// - 未學鍊金術：基礎 25%
		/// - 初階 15997：18% - skillLv / 3（最低 8%）
		/// - 中階 15998：12% - skillLv / 4（最低 4%）
		/// - 高階 15999：6% - skillLv / 5（最低 0%）
		/// - 鍊金百科一：-8%、百科二：-16%、百科三／四：直接歸 0%（防降階）
		/// - 多材加成（4 件：-3%、5 件：-6%）
		/// </summary>
		public static int ComputeDowngradeFailPct(int alchemyTier, int alchemySkillLevel, int bookTier, int materialCount)
		{
			int book = Clamp(bookTier, 0, 4);
			if (book >= 3)
			{
				return 0;
			}
			int tier = Clamp(alchemyTier, 0, 3);
			int lv = Clamp(alchemySkillLevel, 0, 30);
			if (tier > 0 && lv < 1) lv = 1;

			int failPct;
			switch (tier)
			{
				case 1:
					failPct = Math.Max(8, 18 - (lv / 3));
					break;
				case 2:
					failPct = Math.Max(4, 12 - (lv / 4));
					break;
				case 3:
					failPct = Math.Max(0, 6 - (lv / 5));
					break;
				default:
					failPct = 25;
					break;
			}

			if (book == 1) failPct -= 8;
			else if (book == 2) failPct -= 16;

			int extraMats = Clamp(materialCount - 3, 0, 2);
			failPct -= extraMats * 3;
			return Clamp(failPct, 0, 50);
		}

		public static bool Load(string filePath)
		{
			if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
			{
				return false;
			}
			Dictionary<int, List<byte>> twoMap = new Dictionary<int, List<byte>>();
			Dictionary<int, List<byte>> threeMap = new Dictionary<int, List<byte>>();
			int count = 0;
			try
			{
				byte[] data = File.ReadAllBytes(filePath);
				if (data == null || data.Length < RecordBytes * 2 || data.Length % RecordBytes != 0)
				{
					return false;
				}
				for (int off = RecordBytes; off + RecordBytes <= data.Length; off += RecordBytes)
				{
					ushort outTypeRaw = (ushort)((((data[off] | (data[off + 1] << 8)) ^ 0xFBBC) - 3) & 0xFFFF);
					if (outTypeRaw == 0 || outTypeRaw > 255)
					{
						continue;
					}
					byte outType = (byte)outTypeRaw;
					byte t1 = DecodeByte(data[off + 2]);
					byte t2 = DecodeByte(data[off + 3]);
					byte t3 = DecodeByte(data[off + 4]);
					byte mode = DecodeByte(data[off + 7]);

					if (mode == 0 || t3 == 0)
					{
						if (t1 == 0 || t2 == 0) continue;
						int key = Key2(t1, t2);
						List<byte> list;
						if (!twoMap.TryGetValue(key, out list))
						{
							list = new List<byte>();
							twoMap[key] = list;
						}
						if (!list.Contains(outType)) list.Add(outType);
						count++;
					}
					else
					{
						if (t1 == 0 || t2 == 0 || t3 == 0) continue;
						int key = Key3(t1, t2, t3);
						List<byte> list;
						if (!threeMap.TryGetValue(key, out list))
						{
							list = new List<byte>();
							threeMap[key] = list;
						}
						if (!list.Contains(outType)) list.Add(outType);
						count++;
					}
				}
				if (count == 0)
				{
					return false;
				}
			}
			catch
			{
				return false;
			}

			_twoItemRules = twoMap;
			_threeItemRules = threeMap;
			_ruleCount = count;
			Loaded = true;
			return true;
		}

		public static bool TryCompound(List<ItemPriceInfo> inputs, Random rng, out ushort resultItemId)
		{
			CompoundResult res;
			if (TryCompound(inputs, null, rng, out res) && res != null && res.ResultItemId > 0)
			{
				resultItemId = res.ResultItemId;
				return true;
			}
			resultItemId = 0;
			return false;
		}

		public static bool TryCompound(List<ItemPriceInfo> inputs, CompoundContext ctx, Random rng, out CompoundResult result)
		{
			result = new CompoundResult();
			if (!Loaded || inputs == null || inputs.Count < 2)
			{
				result.FailureReason = "INSUFFICIENT_MATERIALS";
				return false;
			}

			// 1. 分離鍊金百科觸媒 (34009~34012) 與一般材料
			List<ItemPriceInfo> materials = new List<ItemPriceInfo>(inputs.Count);
			int bookCount = 0;
			int detectedBookTier = 0;
			for (int i = 0; i < inputs.Count; i++)
			{
				ItemPriceInfo item = inputs[i];
				if (item == null) continue;
				int bt = GetAlchemyBookTier(item.ItemID);
				if (bt > 0)
				{
					bookCount++;
					if (bt > detectedBookTier) detectedBookTier = bt;
				}
				else if (item.Type != 0)
				{
					materials.Add(item);
				}
			}

			if (ctx != null && ctx.RejectMultipleBooks && bookCount > 1)
			{
				result.FailureReason = "TOO_MANY_BOOKS";
				return false;
			}

			int bookTier = detectedBookTier;
			if (ctx != null && ctx.BookTier > bookTier)
			{
				bookTier = ctx.BookTier;
			}
			bookTier = Clamp(bookTier, 0, 4);

			if (materials.Count < 2)
			{
				result.FailureReason = "INSUFFICIENT_MATERIALS";
				return false;
			}
			if (rng == null)
			{
				rng = new Random();
			}

			result.BookTierUsed = bookTier;
			result.MaterialCount = materials.Count;

			// 2. 規則匹配：3~5 件材料優先嘗試所有不重複 3 物組合，無命中再嘗試所有不重複 2 物組合並聯集去重
			Dictionary<int, List<byte>> threeRules = _threeItemRules;
			Dictionary<int, List<byte>> twoRules = _twoItemRules;
			List<byte> outTypes = new List<byte>();
			HashSet<byte> outTypeSet = new HashSet<byte>();

			if (materials.Count >= 3 && threeRules != null)
			{
				HashSet<int> checked3 = new HashSet<int>();
				for (int i = 0; i < materials.Count - 2; i++)
				{
					for (int j = i + 1; j < materials.Count - 1; j++)
					{
						for (int k = j + 1; k < materials.Count; k++)
						{
							int k3 = Key3(materials[i].Type, materials[j].Type, materials[k].Type);
							if (!checked3.Add(k3)) continue;
							List<byte> matched;
							if (threeRules.TryGetValue(k3, out matched) && matched != null)
							{
								for (int m = 0; m < matched.Count; m++)
								{
									if (outTypeSet.Add(matched[m]))
									{
										outTypes.Add(matched[m]);
									}
								}
							}
						}
					}
				}
				if (outTypes.Count > 0)
				{
					result.MatchedThreeItemRule = true;
				}
			}

			if (outTypes.Count == 0 && twoRules != null)
			{
				HashSet<int> checked2 = new HashSet<int>();
				for (int i = 0; i < materials.Count - 1; i++)
				{
					for (int j = i + 1; j < materials.Count; j++)
					{
						int k2 = Key2(materials[i].Type, materials[j].Type);
						if (!checked2.Add(k2)) continue;
						List<byte> matched;
						if (twoRules.TryGetValue(k2, out matched) && matched != null)
						{
							for (int m = 0; m < matched.Count; m++)
							{
								if (outTypeSet.Add(matched[m]))
								{
									outTypes.Add(matched[m]);
								}
							}
						}
					}
				}
			}

			if (outTypes.Count == 0)
			{
				result.FailureReason = "NO_RULE_MATCH";
				return false;
			}

			// 3. 依鍊金技能階級／等級、百科與多材加成計算物等上限、偏移範圍與降階失敗率
			int alchemyTier = (ctx != null) ? Clamp(ctx.AlchemyTier, 0, 3) : 0;
			int alchemyLv = (ctx != null) ? Clamp(ctx.AlchemySkillLevel, 0, 30) : 0;
			if (alchemyTier > 0 && alchemyLv < 1) alchemyLv = 1;

			int maxAllowedRank = ComputeMaxAllowedRank(alchemyTier, alchemyLv, bookTier);
			int failPct = ComputeDowngradeFailPct(alchemyTier, alchemyLv, bookTier, materials.Count);

			int minOffset;
			int maxOffset;
			switch (alchemyTier)
			{
				case 1:
					minOffset = -1;
					maxOffset = 2;
					break;
				case 2:
					minOffset = -1;
					maxOffset = 3;
					break;
				case 3:
					minOffset = 0;
					maxOffset = 4;
					break;
				default:
					minOffset = -2;
					maxOffset = 1;
					break;
			}

			// 鍊金百科提高跳階期望 (+bookTier)，百科三／四額外防止負偏移
			maxOffset += bookTier;
			minOffset += (bookTier / 2);
			if (bookTier >= 3 && minOffset < 0)
			{
				minOffset = 0;
			}

			int rankSum = 0;
			HashSet<ushort> inputIds = new HashSet<ushort>();
			for (int i = 0; i < materials.Count; i++)
			{
				rankSum += Math.Max(1, (int)materials[i].Rank);
				inputIds.Add(materials[i].ItemID);
			}
			int avgRank = Math.Max(1, rankSum / materials.Count);

			bool isDowngrade = (failPct > 0) && (rng.Next(0, 100) < failPct);
			int targetRank;
			if (isDowngrade)
			{
				int downMin = Math.Max(1, avgRank - 2);
				int downMax = Math.Max(1, avgRank - 1);
				if (downMax > maxAllowedRank) downMax = maxAllowedRank;
				if (downMin > downMax) downMin = downMax;
				targetRank = (downMin == downMax) ? downMin : rng.Next(downMin, downMax + 1);
			}
			else
			{
				int offset = rng.Next(minOffset, maxOffset + 1);
				// 多材加成：4 件 (+15%)、5 件 (+30%) 額外 +1 跳階機率
				int extraMats = Clamp(materials.Count - 3, 0, 2);
				if (extraMats > 0 && rng.Next(0, 100) < extraMats * 15)
				{
					offset++;
				}
				targetRank = Clamp(avgRank + offset, 1, maxAllowedRank);
			}

			result.AverageInputRank = avgRank;
			result.TargetRank = targetRank;
			result.MaxAllowedRank = maxAllowedRank;

			// 4. 嚴格從可鍊金產出池選品（上限絕不超過 maxAllowedRank，找不到時向下放寬 minRank）
			List<byte> shuffledTypes = new List<byte>(outTypes);
			for (int i = shuffledTypes.Count - 1; i > 0; i--)
			{
				int swapIdx = rng.Next(i + 1);
				byte tmp = shuffledTypes[i];
				shuffledTypes[i] = shuffledTypes[swapIdx];
				shuffledTypes[swapIdx] = tmp;
			}

			List<ItemPriceInfo> candidates = null;
			for (int t = 0; t < shuffledTypes.Count; t++)
			{
				byte candidateType = shuffledTypes[t];
				candidates = FindCompoundableCandidates(candidateType, avgRank, targetRank, maxAllowedRank, isDowngrade);
				if (candidates != null && candidates.Count > 0)
				{
					break;
				}
			}

			if (candidates == null || candidates.Count == 0)
			{
				result.FailureReason = "NO_CANDIDATE";
				return false;
			}

			List<ItemPriceInfo> distinct = new List<ItemPriceInfo>(candidates.Count);
			for (int i = 0; i < candidates.Count; i++)
			{
				if (candidates[i] != null && !inputIds.Contains(candidates[i].ItemID))
				{
					distinct.Add(candidates[i]);
				}
			}
			List<ItemPriceInfo> pool = (distinct.Count > 0) ? distinct : candidates;
			ItemPriceInfo picked = pool[rng.Next(pool.Count)];
			if (picked == null || picked.ItemID == 0)
			{
				result.FailureReason = "NO_CANDIDATE";
				return false;
			}

			result.ResultItemId = picked.ItemID;
			result.ResultType = picked.Type;
			result.ResultRank = picked.Rank;
			if (isDowngrade)
			{
				result.Outcome = CompoundOutcome.Downgrade;
			}
			else if (picked.Rank > avgRank)
			{
				result.Outcome = CompoundOutcome.GreatSuccess;
			}
			else
			{
				result.Outcome = CompoundOutcome.Success;
			}
			return true;
		}

		private static List<ItemPriceInfo> FindCompoundableCandidates(byte itemType, int avgRank, int targetRank, int maxAllowedRank, bool isDowngrade)
		{
			if (maxAllowedRank < 1) return null;

			if (isDowngrade)
			{
				int downMax = Math.Min(maxAllowedRank, Math.Max(1, avgRank - 1));
				int downMin = Math.Min(downMax, Math.Max(1, avgRank - 2));
				List<ItemPriceInfo> list = ItemDatLoader.GetCompoundableByTypeAndRankRange(itemType, downMin, downMax);
				if (list.Count > 0) return list;

				list = ItemDatLoader.GetCompoundableByTypeAndRankRange(itemType, 1, downMax);
				if (list.Count > 0) return list;

				int fallbackMax = Math.Min(maxAllowedRank, Math.Max(1, avgRank));
				list = ItemDatLoader.GetCompoundableByTypeAndRankRange(itemType, 1, fallbackMax);
				if (list.Count > 0) return list;

				return ItemDatLoader.GetCompoundableByTypeAndRankRange(itemType, 1, maxAllowedRank);
			}
			else
			{
				int narrowMin = Math.Max(1, targetRank - 1);
				int narrowMax = Math.Min(maxAllowedRank, targetRank + 1);
				if (narrowMin > narrowMax) narrowMin = narrowMax;
				List<ItemPriceInfo> list = ItemDatLoader.GetCompoundableByTypeAndRankRange(itemType, narrowMin, narrowMax);
				if (list.Count > 0) return list;

				int midMin = Math.Max(1, targetRank - 3);
				int midMax = Math.Min(maxAllowedRank, targetRank + 2);
				if (midMin > midMax) midMin = midMax;
				list = ItemDatLoader.GetCompoundableByTypeAndRankRange(itemType, midMin, midMax);
				if (list.Count > 0) return list;

				// 僅向下放寬 minRank 至 1，絕不突破 maxAllowedRank
				return ItemDatLoader.GetCompoundableByTypeAndRankRange(itemType, 1, maxAllowedRank);
			}
		}

		private static int Clamp(int value, int min, int max)
		{
			if (value < min) return min;
			if (value > max) return max;
			return value;
		}

		private static int Key2(byte a, byte b)
		{
			return (a <= b) ? ((a << 8) | b) : ((b << 8) | a);
		}

		private static int Key3(byte a, byte b, byte c)
		{
			byte x = a, y = b, z = c;
			if (x > y) { byte t = x; x = y; y = t; }
			if (y > z) { byte t = y; y = z; z = t; }
			if (x > y) { byte t = x; x = y; y = t; }
			return (x << 16) | (y << 8) | z;
		}

		private static byte DecodeByte(byte raw)
		{
			return (byte)(((raw ^ 0xD3) - 3) & 0xFF);
		}
	}
}
