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
		private static Dictionary<ushort, ushort> _vehicleToCapsule = new Dictionary<ushort, ushort>();

		// Classic 17 base vehicle capsules (Item.dat offset 425 / aLogin.exe FUN_007e5ad8)
		// plus default TrafficSetting.txt capsule -> vehicle pairs.
		private static readonly ushort[,] ClassicAndDefaultCapsulePairs = new ushort[,]
		{
			{ 48019, 48001 }, // 熱氣球膠囊 -> 熱氣球
			{ 48020, 48002 }, // 飛行船膠囊 -> 飛行船
			{ 48022, 48004 }, // 人力飛機膠囊 -> 人力飛機
			{ 48023, 48005 }, // 帆船膠囊 -> 帆船
			{ 48024, 48006 }, // 蒸氣船膠囊 -> 蒸氣船
			{ 48025, 48007 }, // 機車膠囊 -> 機車
			{ 48027, 48009 }, // 金龜車膠囊 -> 金龜車
			{ 48029, 48011 }, // 敞篷車膠囊 -> 敞篷車
			{ 48030, 48012 }, // 遊艇膠囊 -> 遊艇
			{ 48031, 48013 }, // 飛碟膠囊 -> 飛碟
			{ 48032, 48014 }, // 機器人膠囊 -> 機器人
			{ 48033, 48017 }, // 潛水艇膠囊 -> 潛水艇
			{ 48034, 48018 }, // 太空登陸艇膠囊 -> 太空登陸艇
			{ 48036, 48035 }, // 熱氣球SP膠囊 -> 熱氣球SP
			{ 48038, 48037 }, // 少女的夢膠囊 -> 少女的夢
			{ 48040, 48039 }, // 彩虹之城膠囊 -> 彩虹之城
			{ 48042, 48041 }, // 正義超人膠囊 -> 正義超人
			{ 48061, 48044 }, // 黃色小鴨膠囊 -> 黃色小鴨
			{ 48065, 48053 }, // 紙飛機膠囊 -> 紙飛機
			{ 48064, 48063 }, // 羅德號膠囊 -> 羅德號
			{ 48066, 48058 }, // 上弦月膠囊 -> 上弦月
			{ 48067, 48059 }, // 上弦之月膠囊 -> 上弦之月
			{ 48068, 48055 }, // 南瓜車膠囊 -> 南瓜車
			{ 48069, 48056 }, // 狗拉雪橇膠囊 -> 狗拉雪橇
			{ 48070, 48057 }, // 重型機車膠囊 -> 重型機車
			{ 48071, 48048 }, // 魔法掃把膠囊 -> 魔法掃把
			{ 48072, 48049 }, // 魔羽掃把膠囊 -> 魔羽掃把
			{ 48073, 48062 }, // 筋斗雲膠囊 -> 筋斗雲
			{ 48076, 48075 }, // 聖誕雪橇膠囊 -> 聖誕雪橇
			{ 48078, 48077 }, // 虎祥熱氣球膠囊 -> 虎祥熱氣球
			{ 48080, 48079 }, // 萌兔熱氣球膠囊 -> 萌兔熱氣球
			{ 48083, 48082 }, // 聽雨眠膠囊 -> 聽雨眠 (fixes official Item.dat typo 48082->48082 / 48083->48081)
			{ 48095, 48086 }, // 神龍飛船膠囊 -> 神龍飛船
			{ 48088, 48087 }, // 紙船膠囊 -> 紙船
			{ 48090, 48089 }, // 紋銀弦月膠囊 -> 紋銀弦月
			{ 48092, 48091 }, // 七香車膠囊 -> 七香車
			{ 48099, 48097 }, // 鯊魚膠囊 -> 鯊魚
			{ 48106, 48105 }, // 飛劍˙銀膠囊 -> 飛劍˙銀
			{ 48101, 48100 }, // 瑪雅火箭膠囊 -> 瑪雅火箭
			{ 48104, 48052 }, // 機械豹膠囊 -> 機械豹
			{ 48109, 48108 }  // 傘中憩膠囊 -> 傘中憩
		};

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
			Dictionary<ushort, ushort> vehicleToCapsule = new Dictionary<ushort, ushort>();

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

				// Populate capsule <-> vehicle mappings from Item.dat offset 425 first (dynamic),
				// then override with ClassicAndDefaultCapsulePairs and TrafficSetting.txt (authoritative).
				if (ItemDatLoader.Loaded)
				{
					ICollection<ItemPriceInfo> allItems = ItemDatLoader.GetAll();
					if (allItems != null)
					{
						foreach (ItemPriceInfo item in allItems)
						{
							if (item == null || item.Type != 39 || item.ItemID == 0) continue;
							vehicleIds.Add(item.ItemID);
							if (item.CapsulePartnerId == 0 || item.CapsulePartnerId == item.ItemID) continue;
							ItemPriceInfo partner = ItemDatLoader.Get(item.CapsulePartnerId);
							if (partner == null) continue;
							bool isCap = !string.IsNullOrEmpty(item.Name) && item.Name.IndexOf("膠囊", StringComparison.Ordinal) >= 0;
							bool partnerIsCap = !string.IsNullOrEmpty(partner.Name) && partner.Name.IndexOf("膠囊", StringComparison.Ordinal) >= 0;
							if (isCap && !partnerIsCap)
							{
								capsuleToVehicle[item.ItemID] = item.CapsulePartnerId;
								vehicleToCapsule[item.CapsulePartnerId] = item.ItemID;
							}
							else if (!isCap && partnerIsCap)
							{
								vehicleToCapsule[item.ItemID] = item.CapsulePartnerId;
								capsuleToVehicle[item.CapsulePartnerId] = item.ItemID;
							}
						}
					}
				}

				for (int i = 0; i < ClassicAndDefaultCapsulePairs.GetLength(0); i++)
				{
					ushort capId = ClassicAndDefaultCapsulePairs[i, 0];
					ushort vehId = ClassicAndDefaultCapsulePairs[i, 1];
					capsuleToVehicle[capId] = vehId;
					vehicleToCapsule[vehId] = capId;
					vehicleIds.Add(vehId);
					vehicleIds.Add(capId);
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
					vehicleToCapsule[fileVehicles[i]] = fileCapsules[i];
				}
			}
			catch
			{
				return false;
			}

			_vehicleIds = vehicleIds;
			_capsuleToVehicle = capsuleToVehicle;
			_vehicleToCapsule = vehicleToCapsule;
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
			for (int i = 0; i < ClassicAndDefaultCapsulePairs.GetLength(0); i++)
			{
				if (ClassicAndDefaultCapsulePairs[i, 0] == itemId)
				{
					return ClassicAndDefaultCapsulePairs[i, 1];
				}
			}
			HashSet<ushort> vehicleIds = _vehicleIds;
			if (vehicleIds != null && vehicleIds.Contains(itemId))
			{
				return itemId;
			}
			if (ItemDatLoader.Loaded)
			{
				ItemPriceInfo info = ItemDatLoader.Get(itemId);
				if (info != null && info.Type == 39)
				{
					if (info.CapsulePartnerId != 0 && info.CapsulePartnerId != itemId &&
						!string.IsNullOrEmpty(info.Name) && info.Name.IndexOf("膠囊", StringComparison.Ordinal) >= 0)
					{
						return info.CapsulePartnerId;
					}
					return itemId;
				}
			}
			return 0;
		}

		public static bool IsVehicleCapsule(ushort itemId)
		{
			if (itemId == 0) return false;
			Dictionary<ushort, ushort> capMap = _capsuleToVehicle;
			if (capMap != null && capMap.ContainsKey(itemId)) return true;
			for (int i = 0; i < ClassicAndDefaultCapsulePairs.GetLength(0); i++)
			{
				if (ClassicAndDefaultCapsulePairs[i, 0] == itemId) return true;
			}
			if (ItemDatLoader.Loaded)
			{
				ItemPriceInfo info = ItemDatLoader.Get(itemId);
				if (info != null && info.Type == 39 && !string.IsNullOrEmpty(info.Name) &&
					info.Name.IndexOf("膠囊", StringComparison.Ordinal) >= 0)
				{
					return true;
				}
			}
			return false;
		}

		public static ushort GetCapsuleForVehicle(ushort vehicleId)
		{
			if (vehicleId == 0 || IsVehicleCapsule(vehicleId)) return 0;
			Dictionary<ushort, ushort> vehMap = _vehicleToCapsule;
			ushort cap;
			if (vehMap != null && vehMap.TryGetValue(vehicleId, out cap) && cap != 0)
			{
				return cap;
			}
			for (int i = 0; i < ClassicAndDefaultCapsulePairs.GetLength(0); i++)
			{
				if (ClassicAndDefaultCapsulePairs[i, 1] == vehicleId)
				{
					return ClassicAndDefaultCapsulePairs[i, 0];
				}
			}
			if (ItemDatLoader.Loaded)
			{
				ItemPriceInfo info = ItemDatLoader.Get(vehicleId);
				if (info != null && info.Type == 39 && info.CapsulePartnerId != 0 && info.CapsulePartnerId != vehicleId)
				{
					ItemPriceInfo partner = ItemDatLoader.Get(info.CapsulePartnerId);
					if (partner != null && !string.IsNullOrEmpty(partner.Name) &&
						partner.Name.IndexOf("膠囊", StringComparison.Ordinal) >= 0)
					{
						return info.CapsulePartnerId;
					}
				}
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
