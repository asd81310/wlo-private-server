using System;
using System.Collections.Generic;
using System.IO;

namespace DataFiles
{
	public static class CompoundDatLoader
	{
		private const int RecordBytes = 8;
		private static Dictionary<int, List<byte>> _twoItemRules = new Dictionary<int, List<byte>>();
		private static Dictionary<int, List<byte>> _threeItemRules = new Dictionary<int, List<byte>>();
		private static int _ruleCount;

		public static bool Loaded { get; private set; }

		public static int Count
		{
			get { return _ruleCount; }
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
			resultItemId = 0;
			if (!Loaded || inputs == null || inputs.Count < 2)
			{
				return false;
			}
			List<ItemPriceInfo> validInputs = new List<ItemPriceInfo>(inputs.Count);
			for (int i = 0; i < inputs.Count; i++)
			{
				if (inputs[i] != null && inputs[i].Type != 0)
				{
					validInputs.Add(inputs[i]);
				}
			}
			if (validInputs.Count < 2)
			{
				return false;
			}
			if (rng == null)
			{
				rng = new Random();
			}

			Dictionary<int, List<byte>> threeRules = _threeItemRules;
			Dictionary<int, List<byte>> twoRules = _twoItemRules;
			List<byte> outTypes = null;
			if (validInputs.Count >= 3 && threeRules != null)
			{
				int k3 = Key3(validInputs[0].Type, validInputs[1].Type, validInputs[2].Type);
				threeRules.TryGetValue(k3, out outTypes);
			}
			if ((outTypes == null || outTypes.Count == 0) && twoRules != null)
			{
				int k2 = Key2(validInputs[0].Type, validInputs[1].Type);
				twoRules.TryGetValue(k2, out outTypes);
			}
			if (outTypes == null || outTypes.Count == 0)
			{
				return false;
			}

			byte chosenType = outTypes[rng.Next(outTypes.Count)];
			int rankSum = 0;
			HashSet<ushort> inputIds = new HashSet<ushort>();
			for (int i = 0; i < validInputs.Count; i++)
			{
				rankSum += Math.Max(1, (int)validInputs[i].Rank);
				inputIds.Add(validInputs[i].ItemID);
			}
			int avgRank = rankSum / validInputs.Count;
			int targetRank = avgRank + rng.Next(-1, 3);
			if (targetRank < 1) targetRank = 1;
			if (targetRank > 40) targetRank = 40;

			List<ItemPriceInfo> candidates = ItemDatLoader.GetByTypeAndRankRange(chosenType, targetRank - 2, targetRank + 2);
			if (candidates == null || candidates.Count == 0)
			{
				candidates = ItemDatLoader.GetByTypeAndRankRange(chosenType, targetRank - 5, targetRank + 5);
			}
			if (candidates == null || candidates.Count == 0)
			{
				candidates = ItemDatLoader.GetByTypeAndRankRange(chosenType, 0, 255);
			}
			if (candidates == null || candidates.Count == 0)
			{
				return false;
			}

			List<ItemPriceInfo> distinct = new List<ItemPriceInfo>();
			for (int i = 0; i < candidates.Count; i++)
			{
				if (candidates[i] != null && !inputIds.Contains(candidates[i].ItemID))
				{
					distinct.Add(candidates[i]);
				}
			}
			List<ItemPriceInfo> pool = (distinct.Count > 0) ? distinct : candidates;
			ItemPriceInfo picked = pool[rng.Next(pool.Count)];
			resultItemId = (picked != null) ? picked.ItemID : (ushort)0;
			return resultItemId > 0;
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
