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
	}

	public static class NpcDatLoader
	{
		private const int RecordBytes = 138;
		private static Dictionary<ushort, NpcInfo> _npcs = new Dictionary<ushort, NpcInfo>();
		private static List<NpcInfo> _mobs = new List<NpcInfo>();

		public static bool Loaded { get; private set; }

		public static int Count
		{
			get { return _npcs.Count; }
		}

		public static bool Load(string filename)
		{
			Dictionary<ushort, NpcInfo> dict = new Dictionary<ushort, NpcInfo>();
			List<NpcInfo> mobs = new List<NpcInfo>();
			try
			{
				if (!File.Exists(filename))
				{
					return false;
				}
				byte[] data = File.ReadAllBytes(filename);
				if (data.Length < RecordBytes * 2 || data.Length % RecordBytes != 0)
				{
					return false;
				}
				Encoding big5 = Encoding.GetEncoding(950);
				for (int off = RecordBytes; off < data.Length; off += RecordBytes)
				{
					byte nlen = data[off];
					if (nlen > 10)
					{
						nlen = 10;
					}
					byte[] nb = new byte[10];
					Array.Copy(data, off + 1, nb, 0, 10);
					Array.Reverse(nb);
					string name = big5.GetString(nb, 0, nlen);

					ushort id = (ushort)(U16(data, off + 12) ^ 0x5209);
					if (id == 0)
					{
						continue;
					}

					NpcInfo info = new NpcInfo();
					info.NpcID = id;
					info.Name = name;
					info.Type = DecodeByte(data[off + 11]);
					info.Level = DecodeByte(data[off + 37]);
					info.HP = DecodeDword(U32(data, off + 38));
					info.SP = DecodeDword(U32(data, off + 42));
					info.STR = (ushort)(U16(data, off + 46) ^ 0x5209);
					info.CON = (ushort)(U16(data, off + 48) ^ 0x5209);
					info.INT = (ushort)(U16(data, off + 50) ^ 0x5209);
					info.WIS = (ushort)(U16(data, off + 52) ^ 0x5209);
					info.AGI = (ushort)(U16(data, off + 54) ^ 0x5209);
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

					if (info.Level == 0) info.Level = 1;
					if (info.HP == 0 || info.HP > 500000) info.HP = (uint)(info.Level * 20 + 25);
					if (info.SP > 50000) info.SP = 50;

					if (!dict.ContainsKey(id))
					{
						dict[id] = info;
						// Collect reasonable wild mobs (IDs 11001..16999 with sane stats)
						if (id >= 11001 && id <= 16999 && info.Level >= 1 && info.Level <= 150 && info.HP >= 15 && info.HP <= 50000)
						{
							mobs.Add(info);
						}
					}
				}
			}
			catch
			{
				return false;
			}
			_npcs = dict;
			_mobs = mobs;
			Loaded = true;
			return true;
		}

		public static NpcInfo Get(ushort id)
		{
			NpcInfo val;
			return _npcs.TryGetValue(id, out val) ? val : null;
		}

		public static List<NpcInfo> PickWildMobs(ushort mapId, byte playerLevel, Random rng)
		{
			List<NpcInfo> result = new List<NpcInfo>();
			int count = rng.Next(1, 4); // 1 to 3 mobs

			// Starter island maps: gentle Lv 1-5 mobs (波斯貓, 虎斑貓, 小拉拉, 柴犬 etc.)
			int minLv = Math.Max(1, playerLevel - 2);
			int maxLv = Math.Min(150, playerLevel + 3);
			if (mapId == 10001 || mapId == 10003 || mapId == 10004 || mapId == 11000 || mapId == 11001)
			{
				minLv = 1;
				maxLv = Math.Max(3, Math.Min(8, playerLevel + 2));
			}

			List<NpcInfo> pool = new List<NpcInfo>();
			for (int i = 0; i < _mobs.Count; i++)
			{
				NpcInfo m = _mobs[i];
				if (m.Level >= minLv && m.Level <= maxLv)
				{
					pool.Add(m);
				}
			}
			if (pool.Count == 0 && _mobs.Count > 0)
			{
				pool = _mobs;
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

		private static ushort DecodeNpcWord(byte[] d, int p)
		{
			ushort raw = U16(d, p);
			if (raw == 0x5208) return 0;
			return (ushort)((raw ^ 0x5209) - 1);
		}

		private static byte DecodeByte(byte raw)
		{
			return (byte)(((raw - 9) & 0xFF) ^ 0xC0);
		}

		private static uint DecodeDword(uint raw)
		{
			return (raw ^ 0x0BAEB716u) - 9u;
		}

		private static ushort U16(byte[] d, int p)
		{
			return (ushort)(d[p] | (d[p + 1] << 8));
		}

		private static uint U32(byte[] d, int p)
		{
			return (uint)(d[p] | (d[p + 1] << 8) | (d[p + 2] << 16) | (d[p + 3] << 24));
		}
	}
}
