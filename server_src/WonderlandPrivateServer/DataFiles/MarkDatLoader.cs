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
			get { return _marks.Count; }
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
				if (data.Length < RecordBytes * 2 || data.Length % RecordBytes != 0)
				{
					return false;
				}
				Encoding big5 = Encoding.GetEncoding(950);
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
			MarkInfo info;
			return _marks.TryGetValue(markId, out info) ? info : null;
		}

		private static ushort U16(byte[] d, int p)
		{
			return (ushort)(d[p] | (d[p + 1] << 8));
		}
	}
}
