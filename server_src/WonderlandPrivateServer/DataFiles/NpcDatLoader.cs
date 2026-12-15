using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace DataFiles
{
	public class NpcInfo
	{
		public ushort NpcID;
		public string Name;
		public byte Type;
		public byte Level;
		public uint HP;
		public uint SP;
		public ushort STR;
		public ushort CON;
		public ushort INT;
		public ushort WIS;
		public ushort AGI;
		public byte Element;
		public ushort[] SkillIDs = new ushort[0];
		public ushort[] DropItems = new ushort[0];
		public byte CatchableRaw;
		public bool Catchable = true;
		public bool IsBoss;
	}

	public static class NpcDatLoader
	{
		private const int RecordBytes = 138;
		private static Dictionary<ushort, NpcInfo> _npcs = new Dictionary<ushort, NpcInfo>();
		private static List<NpcInfo> _mobs = new List<NpcInfo>();

		public static bool Loaded { get; private set; }

		public static int Count
		{
			get
			{
				Dictionary<ushort, NpcInfo> npcs = _npcs;
				return (npcs != null) ? npcs.Count : 0;
			}
		}

		public static bool Load(string filename)
		{
			if (string.IsNullOrEmpty(filename) || !File.Exists(filename))
			{
				return false;
			}
			Dictionary<ushort, NpcInfo> dict = new Dictionary<ushort, NpcInfo>();
			List<NpcInfo> mobs = new List<NpcInfo>();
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
					byte nlen = data[off];
					if (nlen > 10)
					{
						nlen = 10;
					}
					byte[] nb = new byte[10];
					Array.Copy(data, off + 1, nb, 0, 10);
					Array.Reverse(nb);
					string name = (nlen > 0) ? big5.GetString(nb, 0, nlen) : "";

					ushort id = DecodeNpcWord(data, off + 12);
					if (id == 0)
					{
						continue;
					}

					NpcInfo info = new NpcInfo();
					info.NpcID = id;
					info.Name = name;
					info.Type = DecodeByte(data[off + 11]);
					info.CatchableRaw = DecodeByte(data[off + 34]);
					info.Level = DecodeByte(data[off + 37]);
					info.HP = DecodeDword(U32(data, off + 38));
					info.SP = DecodeDword(U32(data, off + 42));
					info.STR = DecodeNpcWord(data, off + 46);
					info.CON = DecodeNpcWord(data, off + 48);
					info.INT = DecodeNpcWord(data, off + 50);
					info.WIS = DecodeNpcWord(data, off + 52);
					info.AGI = DecodeNpcWord(data, off + 54);
					info.Element = DecodeByte(data[off + 57]);

					List<ushort> skList = new List<ushort>(3);
					for (int si = 0; si < 3; si++)
					{
						ushort skId = DecodeNpcWord(data, off + 58 + si * 2);
						if (skId != 0) skList.Add(skId);
					}
					info.SkillIDs = skList.ToArray();

					List<ushort> dropList = new List<ushort>(5);
					for (int di = 0; di < 5; di++)
					{
						ushort dropId = DecodeNpcWord(data, off + 64 + di * 2);
						if (dropId != 0) dropList.Add(dropId);
					}
					info.DropItems = dropList.ToArray();

					byte hpTimes2 = DecodeByte(data[off + 107]);
					if (info.Level == 0) info.Level = 1;
					if (info.HP == 0 || info.HP > 500000) info.HP = (uint)(info.Level * 20 + 25);
					if (info.SP > 50000) info.SP = 50;
					info.IsBoss = (hpTimes2 > 0) || (info.HP >= 10000u) ||
						(info.Name != null && (info.Name.IndexOf("BOSS", StringComparison.OrdinalIgnoreCase) >= 0 || info.Name.IndexOf("\u9996\u9818", StringComparison.Ordinal) >= 0));

					if (!dict.ContainsKey(id))
					{
						dict[id] = info;
						// Collect reasonable wild mobs (IDs 11000..16999 with sane stats)
						if (id >= 11000 && id <= 16999 && info.Level >= 1 && info.Level <= 150 && info.HP >= 15 && info.HP <= 50000)
						{
							mobs.Add(info);
						}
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
			// Calibrate Npc.dat Catchable flag polarity using known catchable mob (17001) vs prop chest (16000)
			bool hasCalibratedFlag = false;
			byte catchableFlagVal = 1;
			NpcInfo refMob;
			NpcInfo refProp;
			if (dict.TryGetValue(17001, out refMob) && dict.TryGetValue(16000, out refProp) && refMob.CatchableRaw != refProp.CatchableRaw)
			{
				hasCalibratedFlag = true;
				catchableFlagVal = refMob.CatchableRaw;
			}
			foreach (NpcInfo entry in dict.Values)
			{
				if (entry.Type == 6 || entry.Type == 8 || entry.Type == 9 || entry.Type == 10 || entry.IsBoss)
				{
					entry.Catchable = false;
				}
				else if (hasCalibratedFlag)
				{
					entry.Catchable = (entry.CatchableRaw == catchableFlagVal);
				}
				else
				{
					entry.Catchable = (entry.CatchableRaw != 0);
				}
			}
			_npcs = dict;
			_mobs = mobs;
			Loaded = true;
			return true;
		}

		public static List<NpcInfo> FindByName(string exactName)
		{
			List<NpcInfo> results = new List<NpcInfo>();
			if (string.IsNullOrEmpty(exactName)) return results;
			Dictionary<ushort, NpcInfo> npcs = _npcs;
			if (npcs == null) return results;
			foreach (NpcInfo info in npcs.Values)
			{
				if (info != null && string.Equals(info.Name, exactName, StringComparison.Ordinal))
				{
					results.Add(info);
				}
			}
			results.Sort(delegate(NpcInfo a, NpcInfo b) { return a.NpcID.CompareTo(b.NpcID); });
			return results;
		}

		public static NpcInfo Get(ushort id)
		{
			if (id == 0) return null;
			Dictionary<ushort, NpcInfo> npcs = _npcs;
			if (npcs == null) return null;
			NpcInfo val;
			return npcs.TryGetValue(id, out val) ? val : null;
		}

		public static ICollection<NpcInfo> GetAll()
		{
			Dictionary<ushort, NpcInfo> npcs = _npcs;
			if (npcs == null) return new List<NpcInfo>();
			return npcs.Values;
		}

		public static bool IsCapturable(NpcInfo info)
		{
			if (info == null) return false;
			if (!info.Catchable || info.IsBoss) return false;
			if (info.Type == 6 || info.Type == 8 || info.Type == 9 || info.Type == 10) return false;
			if (info.HP >= 10000u) return false;
			if (info.Name != null && (info.Name.IndexOf("BOSS", StringComparison.OrdinalIgnoreCase) >= 0 || info.Name.IndexOf("\u9996\u9818", StringComparison.Ordinal) >= 0))
			{
				return false;
			}
			return true;
		}

		public static List<NpcInfo> PickWildMobs(ushort mapId, byte playerLevel, Random rng)
		{
			List<NpcInfo> result = new List<NpcInfo>();
			if (rng == null)
			{
				rng = new Random();
			}
			int count = rng.Next(1, 4); // 1 to 3 mobs

			// Starter island maps: gentle Lv 1-5 mobs (波斯貓, 虎斑貓, 小拉拉, 柴犬 etc.)
			int minLv = Math.Max(1, playerLevel - 2);
			int maxLv = Math.Min(150, playerLevel + 3);
			if (mapId == 10001 || mapId == 10003 || mapId == 10004 || mapId == 11000 || mapId == 11001)
			{
				minLv = 1;
				maxLv = Math.Max(3, Math.Min(8, playerLevel + 2));
			}

			List<NpcInfo> mobs = _mobs;
			List<NpcInfo> pool = new List<NpcInfo>();
			if (mobs != null)
			{
				for (int i = 0; i < mobs.Count; i++)
				{
					NpcInfo m = mobs[i];
					if (m != null && m.Level >= minLv && m.Level <= maxLv)
					{
						pool.Add(m);
					}
				}
				if (pool.Count == 0 && mobs.Count > 0)
				{
					for (int i = 0; i < mobs.Count; i++)
					{
						if (mobs[i] != null) pool.Add(mobs[i]);
					}
				}
			}

			for (int i = 0; i < count; i++)
			{
				if (pool.Count > 0)
				{
					result.Add(pool[rng.Next(pool.Count)]);
				}
				else
				{
					// Fallback slime if Npc.dat wasn't loaded
					NpcInfo fallback = new NpcInfo();
					fallback.NpcID = 11001;
					fallback.Name = "Mob";
					fallback.Level = (byte)Math.Max(1, (int)playerLevel);
					fallback.HP = (uint)(fallback.Level * 25 + 20);
					fallback.SP = 50;
					fallback.STR = (ushort)(fallback.Level * 2 + 2);
					fallback.CON = (ushort)(fallback.Level + 2);
					fallback.INT = 2;
					fallback.WIS = 2;
					fallback.AGI = (ushort)(fallback.Level + 1);
					fallback.Element = 1;
					result.Add(fallback);
				}
			}
			return result;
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

		private static ushort DecodeNpcWord(byte[] d, int p)
		{
			if (d == null || p < 0 || p + 2 > d.Length) return 0;
			int v = (U16(d, p) ^ 0x5209) - 1;
			return (v <= 0 || v >= 0xFFFF) ? (ushort)0 : (ushort)v;
		}

		private static byte DecodeByte(byte raw)
		{
			return (byte)(((raw ^ 0xC8) - 1) & 0xFF);
		}

		private static uint DecodeDword(uint raw)
		{
			uint x = raw ^ 0x0BAEB716u;
			return x > 0u ? (x - 1u) : 0u;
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
