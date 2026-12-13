using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace DataFiles
{
	public class PhxItemDat : IDataManager
	{
		private List<PhxItemInfo> m_List = new List<PhxItemInfo>();

		private Dictionary<ushort, PhxItemInfo> m_ById = new Dictionary<ushort, PhxItemInfo>();

		private Dictionary<ushort, bool> m_Stackable = new Dictionary<ushort, bool>();

		private Dictionary<ushort, byte> m_SpecialStatus = new Dictionary<ushort, byte>();

		private readonly object m_Lock = new object();

		private long m_nSize;

		private const int ItemDatRecordBytes = 451;

		private static readonly int[] ItemDatByteOffsets = new int[23]
		{
			15, 34, 35, 44, 45, 46, 47, 112, 113, 122,
			129, 401, 402, 403, 406, 407, 408, 415, 416, 417,
			418, 419, 420
		};

		private static readonly int[] ItemDatWordOffsets = new int[25]
		{
			16, 18, 20, 22, 24, 26, 28, 30, 32, 123,
			134, 136, 138, 140, 142, 144, 404, 409, 411, 413,
			421, 423, 425, 427, 429
		};

		private static readonly int[] ItemDatDwordOffsets = new int[27]
		{
			36, 40, 48, 52, 56, 60, 64, 68, 72, 76,
			80, 84, 88, 92, 96, 100, 104, 108, 114, 118,
			125, 130, 431, 435, 439, 443, 447
		};

		public int Count
		{
			get
			{
				lock (m_Lock)
				{
					return m_List.Count;
				}
			}
		}

		public Action<int, int, float> onWritePercentChange;

		public Action<object> onDebug;

		public long Size
		{
			get
			{
				return m_nSize;
			}
		}

		public event ProgressChangedEventHandler onLoadProgressChanged;

		private void DecodeItem32(ref uint val)
		{
			val = Convert.ToUInt32((val ^ 0xB80F4B4) - 9);
		}

		private void DecodeItem32(ref int val)
		{
			val = Convert.ToInt32((val ^ 0xB80F4B4) - 9);
		}

		private void DecodeItem16(ref ushort val)
		{
			val = Convert.ToUInt16((val ^ 0xEFC3) - 9);
		}

		private void DecodeItem8(ref byte val)
		{
			val = Convert.ToByte((val ^ 0x9A) - 9);
		}

		public bool bit_set(ushort value, ushort index)
		{
			return (value & (1 << (int)index)) != 0;
		}

		public PhxItemInfo GetItemByID(ushort ItemID)
		{
			PhxItemInfo result = null;
			bool flag = false;
			lock (m_Lock)
			{
				flag = m_ById.TryGetValue(ItemID, out result);
			}
			if (!flag || result == null)
			{
				if (onDebug != null) onDebug(new ItemNotFoundException("Item => " + ItemID + " could not be found."));
				return new PhxItemInfo();
			}
			return result;
		}

		public PhxItemInfo GetItemByName(string Name)
		{
			PhxItemInfo result = new PhxItemInfo();
			if (string.IsNullOrEmpty(Name))
			{
				return result;
			}
			Encoding big5 = Encoding.GetEncoding(950);
			bool flag = false;
			lock (m_Lock)
			{
				foreach (PhxItemInfo item in m_List)
				{
					if (item == null || item.ItemName == null) continue;
					int len = (item.ItemNameLength > 0 && item.ItemNameLength <= item.ItemName.Length)
						? (int)item.ItemNameLength
						: item.ItemName.Length;
					string decoded = big5.GetString(item.ItemName, 0, len).TrimEnd('\0');
					if (string.Compare(Name, decoded, StringComparison.Ordinal) == 0)
					{
						result = item;
						flag = true;
						break;
					}
				}
			}
			if (!flag)
			{
				if (onDebug != null) onDebug(new ItemNotFoundException("Item => \"" + Name + "\" could not be found."));
			}
			return result;
		}

		public object GetObject(object a)
		{
			if (a.GetType().IsValueType)
			{
				return GetItemByID(ushort.Parse(a.ToString()));
			}
			return GetItemByName(a.ToString());
		}

		public List<PhxItemInfo> GetItemList()
		{
			List<PhxItemInfo> result = new List<PhxItemInfo>();
			lock (m_Lock)
			{
				result = m_List;
			}
			return result;
		}

		public Task<bool> Load(string file)
		{
			return Task.Factory.StartNew(delegate
			{
				if (!string.IsNullOrEmpty(file) && file.EndsWith(".dat", StringComparison.OrdinalIgnoreCase))
				{
					return LoadItemDat(file);
				}
				try
				{
					if (onDebug != null)
					{
						onDebug("Beginning to Load Item Dat");
					}
					if (!File.Exists(file))
					{
						if (onDebug != null)
						{
							onDebug(file + " has not been found");
						}
						return false;
					}
					if (onDebug != null)
					{
						onDebug("Loading from " + file);
					}
					using (FileStream fileStream = new FileStream(file, FileMode.Open, FileAccess.Read))
					{
						long num = fileStream.Length;
						m_nSize = fileStream.Length;
						lock (m_Lock)
						{
							m_List.Clear();
							m_ById.Clear();
						}
						while (num >= Marshal.SizeOf(typeof(PhxItemInfo)))
						{
							PhxItemInfo item = Generics.ConvertTo<PhxItemInfo>(fileStream);
							lock (m_Lock)
							{
								m_List.Add(item);
								if (item.ItemID != 0 && !m_ById.ContainsKey(item.ItemID))
								{
									m_ById[item.ItemID] = item;
								}
							}
							num -= Marshal.SizeOf(typeof(PhxItemInfo));
						}
						fileStream.Close();
						fileStream.Dispose();
						if (onDebug != null)
						{
							onDebug("Loaded " + m_List.Count + " Items");
						}
						if (onDebug != null)
						{
							onDebug("Loading of ItemDat has completed");
						}
					}
					return true;
				}
				catch (Exception obj)
				{
					if (onDebug != null)
					{
						onDebug(obj);
					}
					return false;
				}
			});
		}

		public bool LoadItemDat(string itemDatPath)
		{
			try
			{
				if (string.IsNullOrEmpty(itemDatPath) || !File.Exists(itemDatPath))
				{
					if (onDebug != null)
					{
						onDebug((itemDatPath ?? "(null)") + " has not been found");
					}
					return false;
				}
				byte[] raw = File.ReadAllBytes(itemDatPath);
				if (raw.Length < ItemDatRecordBytes * 2 || raw.Length % ItemDatRecordBytes != 0)
				{
					return false;
				}
				List<PhxItemInfo> list = new List<PhxItemInfo>(raw.Length / ItemDatRecordBytes);
				Dictionary<ushort, PhxItemInfo> byId = new Dictionary<ushort, PhxItemInfo>(raw.Length / ItemDatRecordBytes);
				Dictionary<ushort, bool> stackable = new Dictionary<ushort, bool>(raw.Length / ItemDatRecordBytes);
				Dictionary<ushort, byte> specialStatus = new Dictionary<ushort, byte>(raw.Length / ItemDatRecordBytes);
				byte[] rec = new byte[ItemDatRecordBytes];
				for (int off = ItemDatRecordBytes; off < raw.Length; off += ItemDatRecordBytes)
				{
					Array.Copy(raw, off, rec, 0, ItemDatRecordBytes);
					Array.Reverse(rec, 1, 14);
					Array.Reverse(rec, 147, 254);
					for (int i = 0; i < ItemDatByteOffsets.Length; i++)
					{
						int p = ItemDatByteOffsets[i];
						rec[p] = (byte)((rec[p] ^ 0x9A) - 9);
					}
					for (int i = 0; i < ItemDatWordOffsets.Length; i++)
					{
						int p = ItemDatWordOffsets[i];
						ushort v = (ushort)((U16(rec, p) ^ 0xEFC3) - 9);
						rec[p] = (byte)(v & 0xFFu);
						rec[p + 1] = (byte)((v >> 8) & 0xFFu);
					}
					for (int i = 0; i < ItemDatDwordOffsets.Length; i++)
					{
						int p = ItemDatDwordOffsets[i];
						uint v = (U32(rec, p) ^ 0xB80F4B4u) - 9u;
						rec[p] = (byte)(v & 0xFFu);
						rec[p + 1] = (byte)((v >> 8) & 0xFFu);
						rec[p + 2] = (byte)((v >> 16) & 0xFFu);
						rec[p + 3] = (byte)((v >> 24) & 0xFFu);
					}

					byte nlen = rec[0];
					if (nlen > 14) continue;
					ushort itemId = U16(rec, 16);
					if (itemId == 0 || byId.ContainsKey(itemId)) continue;

					PhxItemInfo info = new PhxItemInfo();
					info.ItemNameLength = nlen;
					info.ItemName = new byte[20];
					if (nlen > 0)
					{
						Array.Copy(rec, 1, info.ItemName, 0, nlen);
					}
					info.ItemType = rec[15];
					info.ItemID = itemId;
					info.IconNum = U16(rec, 18);
					info.LargeIconNum = U16(rec, 20);
					info.Equippos = rec[46];
					info.level = (rec.Length > 124) ? (ushort)(rec[123] | (rec[124] << 8)) : (ushort)0;
					info.rank = rec[45];
					info.cellwidth = (rec[406] > 0) ? rec[406] : (byte)1;
					info.cellheight = (rec[407] > 0) ? rec[407] : (byte)1;
					info.StatusType = new ushort[2] { U16(rec, 30), U16(rec, 32) };
					info.StatusUp = new int[2] { (int)U32(rec, 36), (int)U32(rec, 40) };

					list.Add(info);
					byId[itemId] = info;
					specialStatus[itemId] = rec[47];
					stackable[itemId] = ComputeClientStackable(
						itemId,
						rec[15],
						rec[46],
						rec[47],
						info.cellwidth,
						info.cellheight,
						U16(rec, 30),
						U16(rec, 421));
				}

				lock (m_Lock)
				{
					m_nSize = raw.Length;
					m_List = list;
					m_ById = byId;
					m_Stackable = stackable;
					m_SpecialStatus = specialStatus;
				}
				if (onDebug != null)
				{
					onDebug("Loaded " + list.Count + " Items from Item.dat");
				}
				return true;
			}
			catch (Exception ex)
			{
				if (onDebug != null)
				{
					onDebug(ex);
				}
				return false;
			}
		}

		private static ushort U16(byte[] d, int p)
		{
			return (ushort)(d[p] | (d[p + 1] << 8));
		}

		private static uint U32(byte[] d, int p)
		{
			return (uint)(d[p] | (d[p + 1] << 8) | (d[p + 2] << 16) | ((uint)d[p + 3] << 24));
		}

		public bool WriteItems(string file)
		{
			int num = 0;
			try
			{
				using (FileStream fileStream = new FileStream(file, FileMode.Create, FileAccess.Write))
				{
					for (int i = 0; i < m_List.Count; i++)
					{
						fileStream.Write(Generics.ConvertTo(m_List[i]), 0, Marshal.SizeOf((object)m_List[i]));
						num += Marshal.SizeOf((object)m_List[i]);
						if (onWritePercentChange != null)
						{
							onWritePercentChange(i + 1, m_List.Count, (i + 1) / m_List.Count * 100);
						}
					}
					fileStream.Flush();
				}
			}
			catch
			{
				return false;
			}
			return true;
		}

		public static bool ComputeClientStackable(
			ushort itemId,
			byte itemType,
			byte wearAt,
			byte special47,
			byte cellW,
			byte cellH,
			ushort statusType0,
			ushort unknownWord421)
		{
			if (itemId == 0) return false;
			if (wearAt == 10 || (wearAt >= 1 && wearAt <= 6) || wearAt == 9) return false;
			if (itemType == 39) return false;
			if (cellW != 1 || cellH != 1) return false;
			if (itemId == 39074 || itemId == 39097 || itemId == 39548 || itemId == 34106) return false;
			if (wearAt == 7 && unknownWord421 != 0) return false;
			// Patched in aLogin.exe (0x3e4c85: 75->EB, 0x3e4d77: 74->EB) to allow
			// repair tools (special47 == 130) and HP/SP canisters/refills (special47 == 151) to stack up to 50.
			if (itemId == 34152 || itemId == 34155 || itemId == 34022 || itemId == 34017 ||
				itemId == 34160 || itemId == 34163 || itemId == 34164 || itemId == 34168 || itemId == 34180)
			{
				return false;
			}
			return true;
		}

		public bool TryGetStackable(ushort itemId, out bool stackable)
		{
			lock (m_Lock)
			{
				return m_Stackable.TryGetValue(itemId, out stackable);
			}
		}

		public byte GetSpecialStatus(ushort itemId)
		{
			if (itemId == 0) return 0;
			lock (m_Lock)
			{
				byte val;
				return m_SpecialStatus.TryGetValue(itemId, out val) ? val : (byte)0;
			}
		}

		public void UnloadItems()
		{
			lock (m_Lock)
			{
				m_List.Clear();
				m_ById.Clear();
				m_Stackable.Clear();
				m_SpecialStatus.Clear();
			}
		}
	}
}
