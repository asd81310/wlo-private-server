using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace DataFiles
{
	public static class SceneDataLoader
	{
		private const int RecordBytes = 131;

		private static Dictionary<ushort, string> _scenes = new Dictionary<ushort, string>();

		public static bool Loaded { get; private set; }

		public static int Count
		{
			get
			{
				Dictionary<ushort, string> scenes = _scenes;
				return (scenes != null) ? scenes.Count : 0;
			}
		}

		public static bool Load(string filename)
		{
			if (string.IsNullOrEmpty(filename) || !File.Exists(filename))
			{
				return false;
			}
			Dictionary<ushort, string> dict = new Dictionary<ushort, string>();
			try
			{
				byte[] data = File.ReadAllBytes(filename);
				if (data == null || data.Length < RecordBytes * 2)
				{
					return false;
				}
				Encoding big5 = GetBig5Encoding();
				int recCount = data.Length / RecordBytes;
				for (int i = 1; i < recCount; i++)
				{
					int off = i * RecordBytes;
					ushort rawId = (ushort)(data[off] | (data[off + 1] << 8));
					ushort mapId = (ushort)(((rawId ^ 0xEA6C) - 9) & 0xFFFF);
					int nlen = (int)Math.Min(data[off + 2], (byte)20);
					if (mapId == 0 || nlen <= 0)
					{
						continue;
					}
					byte[] nb = new byte[20];
					Array.Copy(data, off + 3, nb, 0, 20);
					Array.Reverse(nb);
					string name = big5.GetString(nb, 0, nlen).TrimEnd('\0').Trim();
					if (name.Length > 0 && !dict.ContainsKey(mapId))
					{
						dict[mapId] = name;
					}
				}
			}
			catch
			{
				return false;
			}
			_scenes = dict;
			Loaded = (dict.Count > 0);
			return Loaded;
		}

		public static string GetName(ushort mapId)
		{
			string name = GetNameOrNull(mapId);
			return !string.IsNullOrEmpty(name) ? name : ("Map " + mapId);
		}

		public static string GetNameOrNull(ushort mapId)
		{
			if (mapId == 0) return null;
			Dictionary<ushort, string> scenes = _scenes;
			if (scenes == null) return null;
			string val;
			return scenes.TryGetValue(mapId, out val) ? val : null;
		}

		public static List<KeyValuePair<ushort, string>> GetAll()
		{
			List<KeyValuePair<ushort, string>> list = new List<KeyValuePair<ushort, string>>();
			Dictionary<ushort, string> scenes = _scenes;
			if (scenes == null) return list;
			foreach (KeyValuePair<ushort, string> kv in scenes)
			{
				list.Add(kv);
			}
			list.Sort(delegate(KeyValuePair<ushort, string> a, KeyValuePair<ushort, string> b)
			{
				return a.Key.CompareTo(b.Key);
			});
			return list;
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
	}
}
