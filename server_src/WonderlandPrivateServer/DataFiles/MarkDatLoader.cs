using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace DataFiles
{
	public class MarkInfo
	{
		public ushort MarkID;
		public ushort BitIndex;
		public byte FlagType;
		public string Title;
	}

	public static class MarkDatLoader
	{
		private const int RecordBytes = 553;
		private static Dictionary<ushort, MarkInfo> _marks = new Dictionary<ushort, MarkInfo>();

		public static bool Loaded { get; private set; }

		public static int Count
		{
			get
			{
				Dictionary<ushort, MarkInfo> marks = _marks;
				return (marks != null) ? marks.Count : 0;
			}
		}

		public static bool Load(string filename)
		{
			if (string.IsNullOrEmpty(filename) || !File.Exists(filename))
			{
				return false;
			}
			Dictionary<ushort, MarkInfo> dict = new Dictionary<ushort, MarkInfo>();
			try
			{
				byte[] data = File.ReadAllBytes(filename);
				if (data == null || data.Length < RecordBytes * 2 || data.Length % RecordBytes != 0)
				{
					return false;
				}
				Encoding big5 = GetBig5Encoding();
				for (int off = RecordBytes; off + RecordBytes <= data.Length; off += RecordBytes)
				{
					ushort markId = (ushort)((U16(data, off + 256) ^ 0x2774) - 7);
					if (markId == 0) continue;

					ushort bitIdx = (ushort)((U16(data, off + 258) ^ 0x2774) - 7);
					byte flagType = (byte)(((data[off + 255] ^ 0x90) - 7) & 0xFF);

					byte tlen = data[off];
					byte[] tbuf = new byte[254];
					Array.Copy(data, off + 1, tbuf, 0, 254);
					Array.Reverse(tbuf);
					int take = Math.Min((int)tlen, 254);
					string title = (take > 0) ? big5.GetString(tbuf, 0, take).TrimEnd('\0') : "";

					MarkInfo info = new MarkInfo();
					info.MarkID = markId;
					info.BitIndex = bitIdx;
					info.FlagType = flagType;
					info.Title = title;

					if (!dict.ContainsKey(markId))
					{
						dict[markId] = info;
					}
				}
				if (dict.Count == 0)
				{
					return false;
				}
			}
			catch
			{
				return false;
			}
			_marks = dict;
			Loaded = true;
			return true;
		}

		public static MarkInfo Get(ushort markId)
		{
			if (markId == 0) return null;
			Dictionary<ushort, MarkInfo> marks = _marks;
			if (marks == null) return null;
			MarkInfo info;
			return marks.TryGetValue(markId, out info) ? info : null;
		}

		private static Encoding GetBig5Encoding()
		{
			try
			{
				return Encoding.GetEncoding(950);
			}
			catch
			{
				return Encoding.ASCII;
			}
		}

		private static ushort U16(byte[] d, int p)
		{
			if (d == null || p < 0 || p + 2 > d.Length) return 0;
			return (ushort)(d[p] | (d[p + 1] << 8));
		}
	}
}
