#define DEBUG
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Game.Maps;

namespace Server
{
	public static class EveWarpLoader
	{
		private class MapEntry
		{
			public ushort mapID;

			public uint dataptr;

			public ushort datalen;
		}

		private static Dictionary<ushort, Dictionary<ushort, WarpData>> _warps = new Dictionary<ushort, Dictionary<ushort, WarpData>>();

		private static HashSet<ushort> _mapIDs = new HashSet<ushort>();

		public static bool Loaded { get; private set; }

		public static int MapCount
		{
			get
			{
				return _mapIDs.Count;
			}
		}

		public static int WarpCount { get; private set; }

		public static bool Load(string filename)
		{
			Dictionary<ushort, Dictionary<ushort, WarpData>> dictionary = new Dictionary<ushort, Dictionary<ushort, WarpData>>();
			HashSet<ushort> hashSet = new HashSet<ushort>();
			int num = 0;
			try
			{
				byte[] d = File.ReadAllBytes(filename);
				int num2 = 8;
				uint num3 = U32(d, num2);
				num2 += 4;
				List<MapEntry> list = new List<MapEntry>((int)num3);
				for (int i = 0; i < num3; i++)
				{
					ushort num4 = U16(d, num2);
					num2 += 2;
					ushort num5 = U16(d, num2);
					num2 += 2;
					uint dataptr = U32(d, num2);
					num2 += 4;
					ushort datalen = U16(d, num2);
					num2 += 2;
					list.Add(new MapEntry
					{
						mapID = num4,
						dataptr = dataptr,
						datalen = datalen
					});
					hashSet.Add(num4);
				}
				foreach (MapEntry item in list)
				{
					Dictionary<ushort, WarpData> dictionary2 = new Dictionary<ushort, WarpData>();
					try
					{
						int num6 = (int)(item.dataptr + item.datalen - 44);
						int num7 = (int)U32(d, num6 + 24);
						if (num7 == 0)
						{
							dictionary[item.mapID] = dictionary2;
							continue;
						}
						int num8 = (int)item.dataptr + num7;
						if (num8 < 0 || num8 + 2 > d.Length)
						{
							dictionary[item.mapID] = dictionary2;
							continue;
						}
						ushort num9 = U16(d, num8);
						num8 += 2;
						for (int i = 0; i < num9; i++)
						{
							int num10 = num8 + i * 35;
							ushort key = U16(d, num10);
							ushort dstMap = U16(d, num10 + 22);
							uint v = U32(d, num10 + 24);
							uint v2 = U32(d, num10 + 28);
							dictionary2[key] = new WarpData
							{
								DstMap = dstMap,
								DstX_Axis = ClampAxis(v),
								DstY_Axis = ClampAxis(v2)
							};
						}
					}
					catch
					{
					}
					dictionary[item.mapID] = dictionary2;
					num += dictionary2.Count;
				}
			}
			catch (Exception ex)
			{
				Debug.WriteLine("EveWarpLoader load failed: " + ex.Message);
				return false;
			}
			ApplyKnownWarpFixes(dictionary);
			_warps = dictionary;
			_mapIDs = hashSet;
			WarpCount = num;
			Loaded = true;
			return true;
		}

		private static void ApplyKnownWarpFixes(Dictionary<ushort, Dictionary<ushort, WarpData>> warps)
		{
			if (warps == null) return;
			Dictionary<ushort, WarpData> m12000;
			if (warps.TryGetValue(12000, out m12000) && m12000 != null)
			{
				// Restore authentic Map 12000 sec[6] warp targets matching sec[1] doors & EV#1/3/4/24:
				// door #7 (EV#1 -> wid=2) -> 60001 South Forest
				// door #4 (EV#3 -> wid=3) -> 12001 Loka's House
				// door #2 (EV#4 -> wid=4) -> 12002 Xiao Lan's House
				// door #5 (EV#24 -> wid=7) -> 12005 Loka's Cave 1F
				m12000[2] = new WarpData { DstMap = 60001, DstX_Axis = 2344, DstY_Axis = 269 };
				m12000[3] = new WarpData { DstMap = 12001, DstX_Axis = 400, DstY_Axis = 360 };
				m12000[4] = new WarpData { DstMap = 12002, DstX_Axis = 295, DstY_Axis = 439 };
				m12000[7] = new WarpData { DstMap = 12005, DstX_Axis = 3360, DstY_Axis = 2340 };
			}
			Dictionary<ushort, WarpData> m60000;
			if (warps.TryGetValue(60000, out m60000) && m60000 != null)
			{
				// Restore authentic Map 60000 sec[6] warp targets matching sec[1] doors & EV#2/15/16:
				// door #3/#4 (EV#2/#16 -> wid=2) -> 58001 (60000 top-left sea)
				// door #2 (EV#15 -> wid=4) -> 12000 Kelan Village
				m60000[2] = new WarpData { DstMap = 58001, DstX_Axis = 7453, DstY_Axis = 8461 };
				m60000[4] = new WarpData { DstMap = 12000, DstX_Axis = 892, DstY_Axis = 734 };
			}
		}

		public static WarpData GetWarp(ushort mapID, ushort clickID)
		{
			Dictionary<ushort, WarpData> value;
			WarpData value2;
			if (_warps.TryGetValue(mapID, out value) && value.TryGetValue(clickID, out value2))
			{
				return value2;
			}
			return null;
		}

		public static bool IsKnownMap(ushort mapID)
		{
			return _mapIDs.Contains(mapID);
		}

		private static ushort ClampAxis(uint v)
		{
			if (v > 65535)
			{
				return ushort.MaxValue;
			}
			return (ushort)v;
		}

		private static ushort U16(byte[] d, int p)
		{
			return (ushort)(d[p] | (d[p + 1] << 8));
		}

		private static uint U32(byte[] d, int p)
		{
			return (uint)(d[p] | (d[p + 1] << 8) | (d[p + 2] << 16) | (uint)(d[p + 3] << 24));
		}
	}
}
