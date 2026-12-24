using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace DataFiles
{
	public static class ItemDatLoader
	{
		public const ushort FlagNonCompoundable = 0x0008;

		private const int RecordBytes = 451;

		private const int HeaderRecords = 1;

		private const byte ByteMask = 154;

		private const ushort WordMask = 61379;

		private const uint DwordMask = 193000628u;

		private const int ValueBias = 9;

		private static Dictionary<ushort, ItemPriceInfo> _items = new Dictionary<ushort, ItemPriceInfo>();

		private static Dictionary<string, ushort> _byName = new Dictionary<string, ushort>();

		private static readonly int[] ByteOffsets = new int[23]
		{
			15, 34, 35, 44, 45, 46, 47, 112, 113, 122,
			129, 401, 402, 403, 406, 407, 408, 415, 416, 417,
			418, 419, 420
		};

		private static readonly int[] WordOffsets = new int[25]
		{
			16, 18, 20, 22, 24, 26, 28, 30, 32, 123,
			134, 136, 138, 140, 142, 144, 404, 409, 411, 413,
			421, 423, 425, 427, 429
		};

		private static readonly int[] DwordOffsets = new int[27]
		{
			36, 40, 48, 52, 56, 60, 64, 68, 72, 76,
			80, 84, 88, 92, 96, 100, 104, 108, 114, 118,
			125, 130, 431, 435, 439, 443, 447
		};

		public static bool Loaded { get; private set; }

		public static int Count
		{
			get
			{
				Dictionary<ushort, ItemPriceInfo> items = _items;
				return (items != null) ? items.Count : 0;
			}
		}

		public static bool Load(string filename)
		{
			if (string.IsNullOrEmpty(filename) || !File.Exists(filename))
			{
				return false;
			}
			Dictionary<ushort, ItemPriceInfo> dictionary = new Dictionary<ushort, ItemPriceInfo>();
			Dictionary<string, ushort> byName = new Dictionary<string, ushort>();
			try
			{
				byte[] array = File.ReadAllBytes(filename);
				if (array == null || array.Length < RecordBytes * (HeaderRecords + 1) || array.Length % RecordBytes != 0)
				{
					return false;
				}
				for (int i = RecordBytes; i + RecordBytes <= array.Length; i += RecordBytes)
				{
					byte[] array2 = Decrypt(array, i);
					if (array2 == null || array2.Length < RecordBytes)
					{
						continue;
					}
					int num = array2[0];
					if (num > 14)
					{
						continue;
					}
					ushort num2 = U16(array2, 16);
					if (num2 != 0)
					{
						ushort itemFlags = U16(array2, 123);
						ItemPriceInfo itemPriceInfo = new ItemPriceInfo();
						itemPriceInfo.ItemID = num2;
						itemPriceInfo.Type = array2[15];
						itemPriceInfo.BuyPrice = U32(array2, 114);
						itemPriceInfo.SellPrice = U32(array2, 118);
						itemPriceInfo.Rank = array2[45];
						itemPriceInfo.WearAt = array2[46];
						itemPriceInfo.SpecialStatus = array2[47];
						itemPriceInfo.Level = itemFlags;
						itemPriceInfo.ItemFlags = itemFlags;
						itemPriceInfo.IsUnreleased = (array2[112] != 0);
						itemPriceInfo.IsNonCompoundable = ((itemFlags & FlagNonCompoundable) != 0);
						itemPriceInfo.ExclusiveNpcID = U16(array2, 413);
						itemPriceInfo.CapsulePartnerId = U16(array2, 425);
						itemPriceInfo.CellWidth = (array2[406] > 0) ? array2[406] : (byte)1;
						itemPriceInfo.CellHeight = (array2[407] > 0) ? array2[407] : (byte)1;
						itemPriceInfo.StatusType0 = U16(array2, 30);
						itemPriceInfo.StatusType1 = U16(array2, 32);
						itemPriceInfo.StatusUp0 = (int)U32(array2, 36);
						itemPriceInfo.StatusUp1 = (int)U32(array2, 40);
						itemPriceInfo.Name = DecodeName(array2, num);
						itemPriceInfo.Description = DecodeDesc(array2);
						if (!dictionary.ContainsKey(num2))
						{
							dictionary[num2] = itemPriceInfo;
						}
						string trimmedName = (itemPriceInfo.Name != null) ? itemPriceInfo.Name.Trim() : "";
						if (trimmedName.Length > 0)
						{
							ushort existingId;
							ItemPriceInfo existingInfo;
							if (!byName.TryGetValue(trimmedName, out existingId) ||
								(itemPriceInfo.WearAt != 0 && dictionary.TryGetValue(existingId, out existingInfo) && existingInfo != null && existingInfo.WearAt == 0))
							{
								byName[trimmedName] = num2;
							}
						}
					}
				}
				if (dictionary.Count == 0)
				{
					return false;
				}
			}
			catch
			{
				return false;
			}
			_items = dictionary;
			_byName = byName;
			EquipmentPassiveHelper.ClearCache();
			Loaded = true;
			return true;
		}

		public static ushort FindByName(string name)
		{
			if (string.IsNullOrEmpty(name)) return 0;
			string trimmed = name.Trim();
			if (trimmed.Length == 0) return 0;
			Dictionary<string, ushort> byName = _byName;
			if (byName == null) return 0;
			ushort id;
			return byName.TryGetValue(trimmed, out id) ? id : (ushort)0;
		}

		private static byte[] Decrypt(byte[] data, int offset)
		{
			if (data == null || offset < 0 || offset + RecordBytes > data.Length)
			{
				return null;
			}
			byte[] array = new byte[RecordBytes];
			Array.Copy(data, offset, array, 0, RecordBytes);
			Array.Reverse(array, 1, 14);
			Array.Reverse(array, 147, 254);
			for (int i = 0; i < ByteOffsets.Length; i++)
			{
				int num = ByteOffsets[i];
				array[num] = (byte)((array[num] ^ 0x9A) - 9);
			}
			for (int i = 0; i < WordOffsets.Length; i++)
			{
				int num = WordOffsets[i];
				ushort num2 = (ushort)((U16(array, num) ^ 0xEFC3) - 9);
				array[num] = (byte)(num2 & 0xFFu);
				array[num + 1] = (byte)((uint)(num2 >> 8) & 0xFFu);
			}
			for (int i = 0; i < DwordOffsets.Length; i++)
			{
				int num = DwordOffsets[i];
				uint num3 = (U32(array, num) ^ 0xB80F4B4) - 9;
				array[num] = (byte)(num3 & 0xFFu);
				array[num + 1] = (byte)((num3 >> 8) & 0xFFu);
				array[num + 2] = (byte)((num3 >> 16) & 0xFFu);
				array[num + 3] = (byte)((num3 >> 24) & 0xFFu);
			}
			return array;
		}

		private static string DecodeName(byte[] rec, int len)
		{
			if (rec == null || len <= 0 || rec.Length <= 1) return "";
			int take = Math.Min(len, Math.Min(14, rec.Length - 1));
			if (take <= 0) return "";
			try
			{
				return Encoding.GetEncoding(950).GetString(rec, 1, take).TrimEnd('\0');
			}
			catch
			{
				return Encoding.ASCII.GetString(rec, 1, take).TrimEnd('\0');
			}
		}

		private static string DecodeDesc(byte[] rec)
		{
			if (rec == null || rec.Length <= 147) return "";
			int dlen = Math.Min((int)rec[146], Math.Min(254, rec.Length - 147));
			if (dlen <= 0) return "";
			try
			{
				return Encoding.GetEncoding(950).GetString(rec, 147, dlen).TrimEnd('\0');
			}
			catch
			{
				return Encoding.ASCII.GetString(rec, 147, dlen).TrimEnd('\0');
			}
		}

		public static ItemPriceInfo Get(ushort id)
		{
			if (id == 0) return null;
			Dictionary<ushort, ItemPriceInfo> items = _items;
			if (items == null) return null;
			ItemPriceInfo value;
			return items.TryGetValue(id, out value) ? value : null;
		}

		public static ICollection<ItemPriceInfo> GetAll()
		{
			Dictionary<ushort, ItemPriceInfo> items = _items;
			if (items == null) return new List<ItemPriceInfo>();
			return items.Values;
		}

		public static List<ItemPriceInfo> GetAllItems()
		{
			Dictionary<ushort, ItemPriceInfo> items = _items;
			if (items == null || items.Count == 0)
			{
				return new List<ItemPriceInfo>();
			}
			List<ItemPriceInfo> copy = new List<ItemPriceInfo>(items.Count);
			foreach (ItemPriceInfo info in items.Values)
			{
				if (info != null && info.ItemID > 0)
				{
					copy.Add(info);
				}
			}
			return copy;
		}

		public static bool IsCompoundableOutput(ItemPriceInfo info)
		{
			if (info == null || info.ItemID == 0 || info.Rank == 0 || string.IsNullOrEmpty(info.Name))
			{
				return false;
			}
			if (info.IsUnreleased || info.IsNonCompoundable || ((info.ItemFlags & FlagNonCompoundable) != 0))
			{
				return false;
			}
			if (info.ExclusiveNpcID != 0)
			{
				return false;
			}
			if (info.Name.IndexOf("未開", StringComparison.Ordinal) >= 0 ||
				info.Name.IndexOf("預備", StringComparison.Ordinal) >= 0)
			{
				return false;
			}
			return true;
		}

		public static List<ItemPriceInfo> GetCompoundableByTypeAndRankRange(byte itemType, int minRank, int maxRank)
		{
			List<ItemPriceInfo> result = new List<ItemPriceInfo>();
			if (minRank > maxRank || maxRank < 1)
			{
				return result;
			}
			Dictionary<ushort, ItemPriceInfo> items = _items;
			if (items == null || items.Count == 0)
			{
				return result;
			}
			foreach (ItemPriceInfo info in items.Values)
			{
				if (info == null || info.Type != itemType)
				{
					continue;
				}
				if (!IsCompoundableOutput(info))
				{
					continue;
				}
				if (info.Rank >= minRank && info.Rank <= maxRank)
				{
					result.Add(info);
				}
			}
			return result;
		}

		public static List<ItemPriceInfo> GetByTypeAndRankRange(byte itemType, int minRank, int maxRank)
		{
			List<ItemPriceInfo> result = new List<ItemPriceInfo>();
			if (minRank > maxRank || maxRank < 0)
			{
				return result;
			}
			Dictionary<ushort, ItemPriceInfo> items = _items;
			if (items == null || items.Count == 0)
			{
				return result;
			}
			foreach (ItemPriceInfo info in items.Values)
			{
				if (info == null || info.Type != itemType || string.IsNullOrEmpty(info.Name))
				{
					continue;
				}
				if (info.Name.IndexOf("未開", StringComparison.Ordinal) >= 0 ||
					info.Name.IndexOf("預備", StringComparison.Ordinal) >= 0)
				{
					continue;
				}
				if (info.Rank >= minRank && info.Rank <= maxRank)
				{
					result.Add(info);
				}
			}
			return result;
		}

		private static ushort U16(byte[] d, int p)
		{
			if (d == null || p < 0 || p + 2 > d.Length) return 0;
			return (ushort)(d[p] | (d[p + 1] << 8));
		}

		private static uint U32(byte[] d, int p)
		{
			if (d == null || p < 0 || p + 4 > d.Length) return 0u;
			return (uint)(d[p] | (d[p + 1] << 8) | (d[p + 2] << 16) | (uint)(d[p + 3] << 24));
		}
	}
}
