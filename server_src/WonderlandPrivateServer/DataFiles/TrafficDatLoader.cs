using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace DataFiles
{
	public static class TrafficDatLoader
	{
		private static HashSet<ushort> _vehicleIds = new HashSet<ushort>();
		private static Dictionary<ushort, ushort> _capsuleToVehicle = new Dictionary<ushort, ushort>();

		public static bool Loaded { get; private set; }

		public static int Count
		{
			get
			{
				HashSet<ushort> vehicleIds = _vehicleIds;
				return (vehicleIds != null) ? vehicleIds.Count : 0;
			}
		}

		public static bool Load(string filePath)
		{
			if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
			{
				return false;
			}

			HashSet<ushort> vehicleIds = new HashSet<ushort>();
			Dictionary<ushort, ushort> capsuleToVehicle = new Dictionary<ushort, ushort>();

			try
			{
				byte[] raw = File.ReadAllBytes(filePath);
				if (raw == null || raw.Length == 0)
				{
					return false;
				}

				Encoding enc = GetBig5Encoding();
				string text = enc.GetString(raw);
				if (string.IsNullOrEmpty(text))
				{
					return false;
				}

				string[] lines = text.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
				if (lines.Length == 0)
				{
					return false;
				}

				// Standard base vehicles from Item.Dat (Type 39)
				ushort[] baseVehicles = new ushort[]
				{
					48001, 48002, 48003, 48004, 48005, 48006, 48007, 48008,
					48009, 48010, 48011, 48012, 48013, 48014, 48015, 48016,
					48017, 48018, 48019, 48020, 48021, 48022, 48023, 48024,
					48044, 48048, 48049, 48052, 48053, 48055, 48056, 48057,
					48058, 48059, 48062, 48063, 48075, 48077, 48079, 48082,
					48086, 48087, 48089, 48091, 48097, 48100, 48105, 48108
				};
				for (int i = 0; i < baseVehicles.Length; i++)
				{
					vehicleIds.Add(baseVehicles[i]);
				}

				// Default capsule -> vehicle mappings from TrafficSetting.txt
				ushort[,] capPairs = new ushort[,]
				{
					{ 48061, 48044 },
					{ 48065, 48053 },
					{ 48064, 48063 },
					{ 48066, 48058 },
					{ 48067, 48059 },
					{ 48068, 48055 },
					{ 48069, 48056 }
				};
				for (int i = 0; i < capPairs.GetLength(0); i++)
				{
					capsuleToVehicle[capPairs[i, 0]] = capPairs[i, 1];
				}

				if (ItemDatLoader.Loaded)
				{
					ICollection<ItemPriceInfo> allItems = ItemDatLoader.GetAll();
					if (allItems != null)
					{
						foreach (ItemPriceInfo item in allItems)
						{
							if (item != null && item.Type == 39 && item.ItemID > 0)
							{
								vehicleIds.Add(item.ItemID);
							}
						}
					}
				}

				int mode = 0; // 1 = TrafficID, 2 = TrafficCapsuleID
				List<ushort> fileVehicles = new List<ushort>();
				List<ushort> fileCapsules = new List<ushort>();
				for (int i = 0; i < lines.Length; i++)
				{
					string line = lines[i].Trim();
					int cmt = line.IndexOf("//");
					if (cmt >= 0) line = line.Substring(0, cmt).Trim();
					if (line.Length == 0) continue;
					if (line.StartsWith("TrafficID", StringComparison.OrdinalIgnoreCase))
					{
						mode = 1;
						continue;
					}
					if (line.StartsWith("TrafficCapsuleID", StringComparison.OrdinalIgnoreCase))
					{
						mode = 2;
						continue;
					}
					if (line.StartsWith("MaxTrafficTool", StringComparison.OrdinalIgnoreCase))
					{
						mode = 0;
						continue;
					}
					ushort idVal = 0;
					if (ushort.TryParse(line, out idVal) && idVal > 0)
					{
						if (mode == 1)
						{
							vehicleIds.Add(idVal);
							fileVehicles.Add(idVal);
						}
						else if (mode == 2)
						{
							fileCapsules.Add(idVal);
						}
					}
				}

				if (fileVehicles.Count == 0 && fileCapsules.Count == 0)
				{
					return false;
				}

				int pairCount = Math.Min(fileVehicles.Count, fileCapsules.Count);
				for (int i = 0; i < pairCount; i++)
				{
					capsuleToVehicle[fileCapsules[i]] = fileVehicles[i];
				}
			}
			catch
			{
				return false;
			}

			_vehicleIds = vehicleIds;
			_capsuleToVehicle = capsuleToVehicle;
			Loaded = true;
			return true;
		}

		public static bool IsVehicleOrCapsule(ushort itemId)
		{
			if (itemId == 0) return false;
			HashSet<ushort> vehicleIds = _vehicleIds;
			Dictionary<ushort, ushort> capMap = _capsuleToVehicle;
			return (vehicleIds != null && vehicleIds.Contains(itemId)) || (capMap != null && capMap.ContainsKey(itemId));
		}

		public static ushort ResolveVehicleId(ushort itemId)
		{
			if (itemId == 0) return 0;
			Dictionary<ushort, ushort> capMap = _capsuleToVehicle;
			ushort v;
			if (capMap != null && capMap.TryGetValue(itemId, out v))
			{
				return v;
			}
			HashSet<ushort> vehicleIds = _vehicleIds;
			if (vehicleIds != null && vehicleIds.Contains(itemId))
			{
				return itemId;
			}
			return 0;
		}

		public static List<ushort> GetAllVehicleIds()
		{
			HashSet<ushort> vehicleIds = _vehicleIds;
			if (vehicleIds == null || vehicleIds.Count == 0)
			{
				return new List<ushort>();
			}
			List<ushort> list = new List<ushort>(vehicleIds);
			list.Sort();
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
