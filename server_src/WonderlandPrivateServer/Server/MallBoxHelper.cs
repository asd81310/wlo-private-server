using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Text;
using DataFiles;
using Game;
using Game.Code;
using Game.Maps;
using Network;
using Wonderland_Private_Server.ActionCodes;

namespace Server
{
	public sealed class CustomBoxEntry
	{
		public ushort BoxItemID;
		public string Mode;
		public ushort RewardItemID;
		public byte Qty;
		public int Weight;
	}

	public static class MallBoxHelper
	{
		public sealed class PausedExpBoostState
		{
			public double Multiplier;
			public double RemainingSeconds;
		}

		public sealed class PackagedGiftState
		{
			public ushort ItemID;
			public byte Damage;
			public byte Forge;
			public byte BombID;
			public ushort SocketID;
			public ushort SewID;
			public int Charge;
		}

		public sealed class StoredCapsuleVehicleState
		{
			public ushort ItemID;
			public byte Damage;
		}

		public const ushort MarriageQuestFlagId = 65001;

		public const string StateKeyPackagedGift = "packaged_gift";
		public const string StateKeyCapsuleVehicle = "capsule_vehicle";
		public const string StateKeyMaidCostume = "maid_costume";
		public const string StateKeyDreamGuard = "dream_guard_utc";
		public const string StateKeyCloverDrop = "clover_drop_utc";
		public const string StateKeyPausedExpBoost = "paused_exp_boost";

		private static readonly ConcurrentDictionary<uint, PausedExpBoostState> _pausedExpBoost = new ConcurrentDictionary<uint, PausedExpBoostState>();
		private static readonly ConcurrentDictionary<uint, DateTime> _dreamGuardUntilUtc = new ConcurrentDictionary<uint, DateTime>();
		private static readonly ConcurrentDictionary<uint, DateTime> _cloverDropUntilUtc = new ConcurrentDictionary<uint, DateTime>();
		private static readonly ConcurrentDictionary<uint, StoredCapsuleVehicleState> _storedCapsuleVehicles = new ConcurrentDictionary<uint, StoredCapsuleVehicleState>();
		private static readonly ConcurrentDictionary<uint, ushort> _activeMaidCostumes = new ConcurrentDictionary<uint, ushort>();
		private static readonly ConcurrentDictionary<uint, PackagedGiftState> _packagedGifts = new ConcurrentDictionary<uint, PackagedGiftState>();
		private static readonly ConcurrentDictionary<uint, int> _tentCraftQueueCount = new ConcurrentDictionary<uint, int>();

		private static void PersistCharState(uint charId, string key, string val)
		{
			if (charId == 0 || string.IsNullOrEmpty(key)) return;
			try
			{
				if (global::System.cGlobal.gCharacterDataBase != null)
				{
					global::System.cGlobal.gCharacterDataBase.SaveCharState(charId, key, val ?? string.Empty);
				}
			}
			catch
			{
			}
		}

		private static void RemoveCharState(uint charId, string key)
		{
			if (charId == 0 || string.IsNullOrEmpty(key)) return;
			try
			{
				if (global::System.cGlobal.gCharacterDataBase != null)
				{
					global::System.cGlobal.gCharacterDataBase.DeleteCharState(charId, key);
				}
			}
			catch
			{
			}
		}

		private static string SerializePackagedGift(PackagedGiftState st)
		{
			if (st == null || st.ItemID == 0) return string.Empty;
			return string.Format(global::System.Globalization.CultureInfo.InvariantCulture,
				"{0},{1},{2},{3},{4},{5},{6}",
				st.ItemID, st.Damage, st.Forge, st.BombID, st.SocketID, st.SewID, st.Charge);
		}

		private static PackagedGiftState ParsePackagedGift(string raw)
		{
			if (string.IsNullOrEmpty(raw)) return null;
			string[] parts = raw.Split(',');
			if (parts.Length < 1) return null;
			ushort iid;
			if (!ushort.TryParse(parts[0], out iid) || iid == 0) return null;
			PackagedGiftState st = new PackagedGiftState();
			st.ItemID = iid;
			if (parts.Length > 1) byte.TryParse(parts[1], out st.Damage);
			if (parts.Length > 2) byte.TryParse(parts[2], out st.Forge);
			if (parts.Length > 3) byte.TryParse(parts[3], out st.BombID);
			if (parts.Length > 4) ushort.TryParse(parts[4], out st.SocketID);
			if (parts.Length > 5) ushort.TryParse(parts[5], out st.SewID);
			if (parts.Length > 6) int.TryParse(parts[6], out st.Charge);
			return st;
		}

		private static string SerializeCapsuleVehicle(StoredCapsuleVehicleState st)
		{
			if (st == null || st.ItemID == 0) return string.Empty;
			return string.Format(global::System.Globalization.CultureInfo.InvariantCulture, "{0},{1}", st.ItemID, st.Damage);
		}

		private static StoredCapsuleVehicleState ParseCapsuleVehicle(string raw)
		{
			if (string.IsNullOrEmpty(raw)) return null;
			string[] parts = raw.Split(',');
			if (parts.Length < 1) return null;
			ushort iid;
			if (!ushort.TryParse(parts[0], out iid) || iid == 0) return null;
			StoredCapsuleVehicleState st = new StoredCapsuleVehicleState();
			st.ItemID = iid;
			if (parts.Length > 1) byte.TryParse(parts[1], out st.Damage);
			return st;
		}

		private static InvItem BuildInvItemFromState(ushort itemId, byte damage, byte forge, byte bombId, ushort socketId, ushort sewId, int charge)
		{
			PhxItemInfo info = (Item.ItemResolver != null) ? Item.ItemResolver(itemId) : null;
			if ((info == null || info.ItemID == 0) && global::System.cGlobal.ItemDatManager != null)
			{
				info = global::System.cGlobal.ItemDatManager.GetItemByID(itemId);
			}
			if (info == null || info.ItemID == 0)
			{
				info = new PhxItemInfo();
				info.ItemID = itemId;
			}
			InvItem item = new InvItem();
			item.CopyFrom(info);
			item.Ammt = 1;
			item.Damage = damage;
			item.Forge = forge;
			item.BombID = bombId;
			item.SocketID = socketId;
			item.SewID = sewId;
			item.Charge = charge;
			return item;
		}

		public static void RestoreCharStates(uint charId, Dictionary<string, string> states)
		{
			if (charId == 0 || states == null || states.Count == 0) return;
			DateTime nowUtc = DateTime.UtcNow;
			string raw;
			if (states.TryGetValue(StateKeyPackagedGift, out raw))
			{
				PackagedGiftState gift = ParsePackagedGift(raw);
				if (gift != null && gift.ItemID > 0) _packagedGifts[charId] = gift;
			}
			if (states.TryGetValue(StateKeyCapsuleVehicle, out raw))
			{
				StoredCapsuleVehicleState veh = ParseCapsuleVehicle(raw);
				if (veh != null && veh.ItemID > 0) _storedCapsuleVehicles[charId] = veh;
			}
			if (states.TryGetValue(StateKeyMaidCostume, out raw))
			{
				ushort costumeId;
				if (ushort.TryParse(raw, out costumeId) && costumeId > 0) _activeMaidCostumes[charId] = costumeId;
			}
			if (states.TryGetValue(StateKeyDreamGuard, out raw))
			{
				long ticks;
				if (long.TryParse(raw, out ticks) && ticks > nowUtc.Ticks)
				{
					_dreamGuardUntilUtc[charId] = new DateTime(ticks, DateTimeKind.Utc);
				}
			}
			if (states.TryGetValue(StateKeyCloverDrop, out raw))
			{
				long ticks;
				if (long.TryParse(raw, out ticks) && ticks > nowUtc.Ticks)
				{
					_cloverDropUntilUtc[charId] = new DateTime(ticks, DateTimeKind.Utc);
				}
			}
			if (states.TryGetValue(StateKeyPausedExpBoost, out raw) && !string.IsNullOrEmpty(raw))
			{
				string[] parts = raw.Split('|');
				double mult, remSec;
				if (parts.Length >= 2
					&& double.TryParse(parts[0], global::System.Globalization.NumberStyles.Float, global::System.Globalization.CultureInfo.InvariantCulture, out mult)
					&& double.TryParse(parts[1], global::System.Globalization.NumberStyles.Float, global::System.Globalization.CultureInfo.InvariantCulture, out remSec)
					&& mult > 1.0 && remSec > 0.0)
				{
					PausedExpBoostState st = new PausedExpBoostState();
					st.Multiplier = mult;
					st.RemainingSeconds = remSec;
					_pausedExpBoost[charId] = st;
				}
			}
		}

		public static void ReloadPlayerStateFromDb(uint charId)
		{
			if (charId == 0 || global::System.cGlobal.gCharacterDataBase == null) return;
			try
			{
				Dictionary<string, string> states = global::System.cGlobal.gCharacterDataBase.LoadCharStates(charId);
				RestoreCharStates(charId, states);
			}
			catch
			{
			}
		}

		public static void ClearPlayerState(uint charId)
		{
			if (charId == 0) return;
			PausedExpBoostState pExp;
			_pausedExpBoost.TryRemove(charId, out pExp);
			DateTime dt;
			_dreamGuardUntilUtc.TryRemove(charId, out dt);
			_cloverDropUntilUtc.TryRemove(charId, out dt);
			StoredCapsuleVehicleState veh;
			_storedCapsuleVehicles.TryRemove(charId, out veh);
			ushort u;
			_activeMaidCostumes.TryRemove(charId, out u);
			PackagedGiftState gift;
			_packagedGifts.TryRemove(charId, out gift);
			int q;
			_tentCraftQueueCount.TryRemove(charId, out q);
		}

		public static bool HasPausedExpBoost(uint charId)
		{
			PausedExpBoostState st;
			return charId > 0 && _pausedExpBoost.TryGetValue(charId, out st) && st != null && st.RemainingSeconds > 0.0;
		}

		public static bool HasDreamGuard(uint charId)
		{
			DateTime until;
			return charId > 0 && _dreamGuardUntilUtc.TryGetValue(charId, out until) && until > DateTime.UtcNow;
		}

		public static double GetCloverDropMultiplier(uint charId)
		{
			DateTime until;
			if (charId > 0 && _cloverDropUntilUtc.TryGetValue(charId, out until) && until > DateTime.UtcNow)
			{
				return 2.0;
			}
			return 1.0;
		}

		public static ushort GetStoredCapsuleVehicle(uint charId)
		{
			StoredCapsuleVehicleState veh;
			return (charId > 0 && _storedCapsuleVehicles.TryGetValue(charId, out veh) && veh != null) ? veh.ItemID : (ushort)0;
		}

		public static PackagedGiftState GetPackagedGift(uint charId)
		{
			PackagedGiftState gift;
			return (charId > 0 && _packagedGifts.TryGetValue(charId, out gift)) ? gift : null;
		}

		public static ushort GetActiveMaidCostume(uint charId)
		{
			ushort costumeId;
			return (charId > 0 && _activeMaidCostumes.TryGetValue(charId, out costumeId)) ? costumeId : (ushort)0;
		}

		public static void SetTentCraftingQueue(uint charId, int count)
		{
			if (charId == 0) return;
			if (count <= 0)
			{
				int removed;
				_tentCraftQueueCount.TryRemove(charId, out removed);
			}
			else
			{
				_tentCraftQueueCount[charId] = count;
			}
		}

		public static int GetTentCraftingQueue(uint charId)
		{
			int count;
			return (charId > 0 && _tentCraftQueueCount.TryGetValue(charId, out count)) ? count : 0;
		}

		public struct BoxReward
		{
			public ushort ItemID;
			public byte Qty;

			public BoxReward(ushort itemId, byte qty)
			{
				ItemID = itemId;
				Qty = qty;
			}
		}

		public struct WeightedReward
		{
			public ushort ItemID;
			public byte Qty;
			public int Weight;

			public WeightedReward(ushort itemId, byte qty, int weight)
			{
				ItemID = itemId;
				Qty = qty;
				Weight = weight;
			}
		}

		private static readonly object _rngLock = new object();
		private static readonly Random _rng = new Random();

		private static readonly object _customBoxLock = new object();
		private static Dictionary<ushort, BoxReward[]> _customFixedBoxes = new Dictionary<ushort, BoxReward[]>();
		private static Dictionary<ushort, WeightedReward[]> _customRandomBags = new Dictionary<ushort, WeightedReward[]>();
		private static List<CustomBoxEntry> _customBoxEntries = new List<CustomBoxEntry>();
		private static string _customBoxesCsvPath;
		private static int _customBoxesVersion = 1;

		public static string CustomBoxesCsvPath
		{
			get { return _customBoxesCsvPath; }
		}

		public static byte CustomBoxesVersion
		{
			get
			{
				lock (_customBoxLock)
				{
					return (byte)_customBoxesVersion;
				}
			}
		}

		private static void BumpCustomBoxesVersionLocked()
		{
			_customBoxesVersion++;
			if (_customBoxesVersion > 255)
			{
				_customBoxesVersion = 1;
			}
		}

		public static int LoadCustomBoxes(string csvPath)
		{
			if (!string.IsNullOrEmpty(csvPath))
			{
				_customBoxesCsvPath = csvPath;
			}
			if (string.IsNullOrEmpty(csvPath) || !File.Exists(csvPath))
			{
				lock (_customBoxLock)
				{
					_customFixedBoxes = new Dictionary<ushort, BoxReward[]>();
					_customRandomBags = new Dictionary<ushort, WeightedReward[]>();
					_customBoxEntries = new List<CustomBoxEntry>();
					BumpCustomBoxesVersionLocked();
				}
				return 0;
			}
			List<CustomBoxEntry> parsed = new List<CustomBoxEntry>();
			try
			{
				string[] lines = File.ReadAllLines(csvPath, Encoding.UTF8);
				for (int i = 0; i < lines.Length; i++)
				{
					string line = (lines[i] != null) ? lines[i].Trim() : "";
					if (line.Length == 0 || line.StartsWith("#")) continue;
					string[] parts = line.Split(',');
					if (parts.Length < 4) continue;
					ushort boxId, rewardId;
					byte qty;
					int weight = 100;
					if (!ushort.TryParse(parts[0].Trim(), out boxId) || boxId == 0) continue;
					string mode = parts[1].Trim().ToLowerInvariant();
					if (mode != "fixed" && mode != "random") mode = "fixed";
					if (!ushort.TryParse(parts[2].Trim(), out rewardId) || rewardId == 0) continue;
					if (!byte.TryParse(parts[3].Trim(), out qty) || qty == 0) qty = 1;
					if (parts.Length >= 5)
					{
						int parsedW;
						if (int.TryParse(parts[4].Trim(), out parsedW) && parsedW > 0) weight = parsedW;
					}
					parsed.Add(new CustomBoxEntry
					{
						BoxItemID = boxId,
						Mode = mode,
						RewardItemID = rewardId,
						Qty = qty,
						Weight = (mode == "fixed") ? 0 : weight
					});
				}
			}
			catch
			{
				return 0;
			}
			ApplyCustomBoxEntries(parsed);
			return parsed.Count;
		}

		private static void ApplyCustomBoxEntries(List<CustomBoxEntry> entries)
		{
			Dictionary<ushort, List<BoxReward>> fixedBuild = new Dictionary<ushort, List<BoxReward>>();
			Dictionary<ushort, List<WeightedReward>> randomBuild = new Dictionary<ushort, List<WeightedReward>>();
			List<CustomBoxEntry> clean = new List<CustomBoxEntry>();
			if (entries != null)
			{
				for (int i = 0; i < entries.Count; i++)
				{
					CustomBoxEntry e = entries[i];
					if (e == null || e.BoxItemID == 0 || e.RewardItemID == 0) continue;
					byte qty = (e.Qty == 0) ? (byte)1 : e.Qty;
					string mode = (!string.IsNullOrEmpty(e.Mode) && string.Equals(e.Mode.Trim(), "random", StringComparison.OrdinalIgnoreCase)) ? "random" : "fixed";
					int weight = (mode == "random") ? (e.Weight > 0 ? e.Weight : 100) : 0;
					clean.Add(new CustomBoxEntry
					{
						BoxItemID = e.BoxItemID,
						Mode = mode,
						RewardItemID = e.RewardItemID,
						Qty = qty,
						Weight = weight
					});
					if (mode == "fixed")
					{
						List<BoxReward> fl;
						if (!fixedBuild.TryGetValue(e.BoxItemID, out fl))
						{
							fl = new List<BoxReward>();
							fixedBuild[e.BoxItemID] = fl;
						}
						fl.Add(new BoxReward(e.RewardItemID, qty));
					}
					else
					{
						List<WeightedReward> rl;
						if (!randomBuild.TryGetValue(e.BoxItemID, out rl))
						{
							rl = new List<WeightedReward>();
							randomBuild[e.BoxItemID] = rl;
						}
						rl.Add(new WeightedReward(e.RewardItemID, qty, weight));
					}
				}
			}
			Dictionary<ushort, BoxReward[]> nextFixed = new Dictionary<ushort, BoxReward[]>();
			foreach (KeyValuePair<ushort, List<BoxReward>> kv in fixedBuild)
			{
				nextFixed[kv.Key] = kv.Value.ToArray();
			}
			Dictionary<ushort, WeightedReward[]> nextRandom = new Dictionary<ushort, WeightedReward[]>();
			foreach (KeyValuePair<ushort, List<WeightedReward>> kv in randomBuild)
			{
				nextRandom[kv.Key] = kv.Value.ToArray();
			}
			lock (_customBoxLock)
			{
				_customFixedBoxes = nextFixed;
				_customRandomBags = nextRandom;
				_customBoxEntries = clean;
				BumpCustomBoxesVersionLocked();
			}
		}

		public static List<CustomBoxEntry> GetCustomBoxesSnapshot()
		{
			List<CustomBoxEntry> copy = new List<CustomBoxEntry>();
			lock (_customBoxLock)
			{
				if (_customBoxEntries != null)
				{
					for (int i = 0; i < _customBoxEntries.Count; i++)
					{
						CustomBoxEntry e = _customBoxEntries[i];
						if (e == null) continue;
						copy.Add(new CustomBoxEntry
						{
							BoxItemID = e.BoxItemID,
							Mode = e.Mode,
							RewardItemID = e.RewardItemID,
							Qty = e.Qty,
							Weight = e.Weight
						});
					}
				}
			}
			return copy;
		}

		public static bool SaveAndReloadCustomBoxes(List<CustomBoxEntry> entries, string csvPath)
		{
			StringBuilder sb = new StringBuilder();
			sb.AppendLine("# WLO Custom Gift Box Overrides");
			sb.AppendLine("# Format: BoxItemID,Mode(fixed|random),RewardItemID,Qty,Weight");
			List<CustomBoxEntry> clean = new List<CustomBoxEntry>();
			if (entries != null)
			{
				for (int i = 0; i < entries.Count; i++)
				{
					CustomBoxEntry e = entries[i];
					if (e == null || e.BoxItemID == 0 || e.RewardItemID == 0) continue;
					string mode = (!string.IsNullOrEmpty(e.Mode) && string.Equals(e.Mode.Trim(), "random", StringComparison.OrdinalIgnoreCase)) ? "random" : "fixed";
					byte qty = (e.Qty == 0) ? (byte)1 : e.Qty;
					int weight = (mode == "random") ? (e.Weight > 0 ? e.Weight : 100) : 0;
					clean.Add(new CustomBoxEntry
					{
						BoxItemID = e.BoxItemID,
						Mode = mode,
						RewardItemID = e.RewardItemID,
						Qty = qty,
						Weight = weight
					});
					sb.AppendFormat("{0},{1},{2},{3},{4}\n", e.BoxItemID, mode, e.RewardItemID, qty, weight);
				}
			}
			string targetPath = !string.IsNullOrEmpty(csvPath) ? csvPath : _customBoxesCsvPath;
			if (string.IsNullOrEmpty(targetPath))
			{
				targetPath = Path.Combine(Path.Combine(Environment.CurrentDirectory, "Data"), "custom_boxes.csv");
			}
			try
			{
				string dir = Path.GetDirectoryName(targetPath);
				if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
				{
					Directory.CreateDirectory(dir);
				}
				string tmpPath = targetPath + ".tmp";
				File.WriteAllText(tmpPath, sb.ToString(), new UTF8Encoding(false));
				File.Copy(tmpPath, targetPath, true);
				try { File.Delete(tmpPath); } catch { }
			}
			catch
			{
				return false;
			}
			ApplyCustomBoxEntries(clean);
			return true;
		}

		private static bool TryGetCustomBox(ushort boxId, out BoxReward[] customFixed, out WeightedReward[] customRandom)
		{
			customFixed = null;
			customRandom = null;
			lock (_customBoxLock)
			{
				if (_customFixedBoxes != null && _customFixedBoxes.TryGetValue(boxId, out customFixed) && customFixed != null && customFixed.Length > 0)
				{
					return true;
				}
				if (_customRandomBags != null && _customRandomBags.TryGetValue(boxId, out customRandom) && customRandom != null && customRandom.Length > 0)
				{
					return true;
				}
			}
			return false;
		}

		// Fixed-content Mall gift boxes (type=17) and combo packs (type=26)
		private static readonly Dictionary<ushort, BoxReward[]> _fixedBoxes = new Dictionary<ushort, BoxReward[]>
		{
			{ 26001, new BoxReward[] { new BoxReward(11101, 1) } }, // 天空之刃禮盒 -> 天空之刃
			{ 26002, new BoxReward[] { new BoxReward(11102, 1) } }, // 法王劍禮盒 -> 法王劍
			{ 26003, new BoxReward[] { new BoxReward(12072, 1) } }, // 獸魔叉禮盒 -> 獸魔叉
			{ 26004, new BoxReward[] { new BoxReward(12073, 1) } }, // 靈魔叉禮盒 -> 靈魔叉
			{ 26005, new BoxReward[] { new BoxReward(14076, 1) } }, // 閃耀之杖禮盒 -> 閃耀之杖
			{ 26006, new BoxReward[] { new BoxReward(14078, 1) } }, // 光芒之杖禮盒 -> 光芒之杖
			{ 26007, new BoxReward[] { new BoxReward(18063, 1) } }, // 通浦禮盒 -> 通浦
			{ 26008, new BoxReward[] { new BoxReward(22135, 1) } }, // 能量光環禮盒 -> 能量光環
			{ 26009, new BoxReward[] { new BoxReward(22157, 1) } }, // 黃金貓耳禮盒 -> 黃金貓耳
			{ 26010, new BoxReward[] { new BoxReward(22158, 1) } }, // 黃金立耳禮盒 -> 黃金立耳
			{ 26011, new BoxReward[] { new BoxReward(22159, 1) } }, // 玉兔耳禮盒 -> 玉兔耳
			{ 26012, new BoxReward[] { new BoxReward(25191, 1) } }, // 闇惡魔翅膀禮盒 -> 闇惡魔翅膀
			{ 26013, new BoxReward[] { new BoxReward(25192, 1) } }, // 權天使羽翼禮盒 -> 權天使羽翼
			{ 26014, new BoxReward[] { new BoxReward(25215, 1) } }, // 大天使羽翼禮盒 -> 大天使羽翼
			{ 26015, new BoxReward[] { new BoxReward(13061, 1) } }, // 月牙長弓禮盒 -> 月牙長弓
			{ 26016, new BoxReward[] { new BoxReward(15050, 1) } }, // 黃金雙環禮盒 -> 黃金雙環
			{ 26017, new BoxReward[] { new BoxReward(21174, 1) } }, // 紫翼服禮盒 -> 紫翼服
			{ 26018, new BoxReward[] { new BoxReward(21213, 1) } }, // 功夫裝禮盒 -> 功夫裝
			{ 26019, new BoxReward[] { new BoxReward(12101, 1) } }, // 雷鳴槍禮盒 -> 雷鳴槍
			// 35100 練功組合包 -> 練功島招待卷 + 金菩薩卷 + 聖水福袋
			{ 35100, new BoxReward[] { new BoxReward(34181, 1), new BoxReward(34101, 1), new BoxReward(34193, 1) } },
			// 35103 女僕組合包 -> 機器女僕 + 智慧晶片
			{ 35103, new BoxReward[] { new BoxReward(39066, 1), new BoxReward(37090, 1) } },
			// 35105 寵物組合包 -> 七彩寵物蛋 + 遺忘寵卷
			{ 35105, new BoxReward[] { new BoxReward(34172, 1), new BoxReward(34137, 1) } },
			// 35106 果凍寵物包 -> 點頭果凍 + 遺忘寵卷
			{ 35106, new BoxReward[] { new BoxReward(34119, 1), new BoxReward(34137, 1) } },
			// 35107 女僕衣著包 -> 小貓女僕裝 + 兔子女僕裝 + 季節女僕裝
			{ 35107, new BoxReward[] { new BoxReward(34177, 1), new BoxReward(34176, 1), new BoxReward(34175, 1) } },
			// 35108 傢俱組合包 -> 屏風 + 虎皮地毯
			{ 35108, new BoxReward[] { new BoxReward(39091, 1), new BoxReward(39083, 1) } },
			// 35109 戰力滿滿包 -> 制式手榴彈 + 韓國辣年糕 + 豚骨味噌拉麵
			{ 35109, new BoxReward[] { new BoxReward(33052, 1), new BoxReward(33053, 1), new BoxReward(32174, 1) } },
			// 35110 衛星定位組合包 -> 衛星定位器 + 記憶晶片
			{ 35110, new BoxReward[] { new BoxReward(34006, 1), new BoxReward(37257, 1) } }
		};

		// Weighted-random Mall lucky bags / eggs / pouches (type=25), weights in basis points (10000 = 100.00%)
		// Probabilities sourced from https://wl.chinesegamer.net/mall_p2.asp
		private static readonly Dictionary<ushort, WeightedReward[]> _randomBags = new Dictionary<ushort, WeightedReward[]>
		{
			// 34015 琉璃石袋
			{ 34015, new WeightedReward[]
				{
					new WeightedReward(33040, 1, 2500), // 地琉璃
					new WeightedReward(33041, 1, 2500), // 水琉璃
					new WeightedReward(33042, 1, 2500), // 火琉璃
					new WeightedReward(33043, 1, 2500)  // 風琉璃
				}
			},
			// 34078 糖果袋 (AC 23, 74)
			{ 34078, new WeightedReward[]
				{
					new WeightedReward(33054, 1, 3000), // 好孩子棒棒糖
					new WeightedReward(34121, 1, 2500), // 超滿足果凍
					new WeightedReward(34119, 1, 2500), // 點頭果凍
					new WeightedReward(34120, 1, 2000)  // 乖乖果凍
				}
			},
			// 34059 轉蛋 (AC 62, 34)
			{ 34059, new WeightedReward[]
				{
					new WeightedReward(34146, 1, 2500), // 2倍經驗聖水
					new WeightedReward(34101, 1, 2500), // 金菩薩卷
					new WeightedReward(34137, 1, 2000), // 遺忘寵卷
					new WeightedReward(34105, 1, 1500), // 萬用接著劑
					new WeightedReward(34269, 1, 1500)  // 潛能激發丸
				}
			},
			// 34193 聖水福袋
			{ 34193, new WeightedReward[]
				{
					new WeightedReward(34146, 1, 1600), // 2倍經驗聖水
					new WeightedReward(34147, 1, 1300), // 2.5倍經驗聖水
					new WeightedReward(34131, 1, 1100), // 3倍經驗聖水
					new WeightedReward(34185, 1, 1000), // 3.5倍經驗聖水
					new WeightedReward(34143, 1, 850),  // 4倍經驗聖水
					new WeightedReward(34186, 1, 750),  // 4.5倍經驗聖水
					new WeightedReward(34144, 1, 650),  // 5倍經驗聖水
					new WeightedReward(34187, 1, 550),  // 5.5倍經驗聖水
					new WeightedReward(34188, 1, 500),  // 6倍經驗聖水
					new WeightedReward(34189, 1, 400),  // 8倍經驗聖水
					new WeightedReward(34190, 1, 300),  // 10倍經驗聖水
					new WeightedReward(34101, 1, 300),  // 金菩薩卷 x1
					new WeightedReward(34101, 2, 250),  // 金菩薩卷 x2
					new WeightedReward(34101, 3, 200),  // 金菩薩卷 x3
					new WeightedReward(34101, 4, 150),  // 金菩薩卷 x4
					new WeightedReward(34101, 5, 40),   // 金菩薩卷 x5
					new WeightedReward(34136, 1, 30),   // 1%經驗膠囊
					new WeightedReward(34145, 1, 20),   // 2%經驗膠囊
					new WeightedReward(34086, 1, 10)    // 3%經驗膠囊
				}
			},
			// 34199 夥伴強化福袋
			{ 34199, new WeightedReward[]
				{
					new WeightedReward(27000, 1, 1000), // 無敵香蕉船
					new WeightedReward(27007, 1, 1000), // 訓獸丸
					new WeightedReward(27005, 1, 1000), // 大麥精力丸
					new WeightedReward(27008, 1, 800),  // 妖精蜜糖
					new WeightedReward(27001, 1, 800),  // 蘭花糖
					new WeightedReward(27002, 1, 700),  // 絲絲糖漿
					new WeightedReward(27004, 1, 700),  // 海賊釀酒
					new WeightedReward(27017, 1, 500),  // 陳年威斯忌
					new WeightedReward(27006, 1, 400),  // 艾琳牌機油
					new WeightedReward(27003, 1, 400),  // 蘿卡香水
					new WeightedReward(27009, 1, 300),  // 月神仙豆
					new WeightedReward(27019, 1, 300),  // 草莓大福
					new WeightedReward(27010, 1, 300),  // 惡魔禁果
					new WeightedReward(27011, 1, 300),  // 莎莎棉花糖
					new WeightedReward(27018, 1, 300),  // 鯛魚燒
					new WeightedReward(27012, 1, 300),  // 狼族仙豆
					new WeightedReward(27013, 1, 200),  // 山葵飯糰
					new WeightedReward(27014, 1, 200),  // 補中益氣湯
					new WeightedReward(27015, 1, 180),  // 天使羽毛
					new WeightedReward(27016, 1, 180),  // 神力魔豆
					new WeightedReward(27020, 1, 30),   // 愛情之水
					new WeightedReward(27021, 1, 30),   // 智慧之水
					new WeightedReward(27022, 1, 30),   // 法式紅茶
					new WeightedReward(34139, 3, 50)    // 回點寵卷 x3
				}
			},
			// 34171 禮物福袋
			{ 34171, new WeightedReward[]
				{
					new WeightedReward(34105, 1, 1600), // 萬用接著劑
					new WeightedReward(34137, 1, 1300), // 遺忘寵卷
					new WeightedReward(34022, 1, 1100), // 帳篷調色盤
					new WeightedReward(34120, 1, 900),  // 搖擺果凍
					new WeightedReward(34167, 1, 800),  // 針線包
					new WeightedReward(30101, 1, 700),  // 強化卷
					new WeightedReward(34133, 1, 600),  // 空間契約
					new WeightedReward(34121, 1, 400),  // 超滿足果凍
					new WeightedReward(34160, 1, 300),  // 造型黏土
					new WeightedReward(34122, 1, 200),  // 遺忘之卷
					new WeightedReward(34141, 1, 100),  // 大神秘蛋
					new WeightedReward(25144, 1, 100),  // 堅固腰帶
					new WeightedReward(25033, 1, 100),  // 精神勳章
					new WeightedReward(25032, 1, 100),  // 榮譽勳章
					new WeightedReward(25031, 1, 100),  // 攻擊勳章
					new WeightedReward(25030, 1, 100),  // 防禦勳章
					new WeightedReward(25029, 1, 100),  // 反射項鍊
					new WeightedReward(25027, 1, 100),  // 邪靈項鍊
					new WeightedReward(25006, 1, 100),  // 邪鬼戒指
					new WeightedReward(25034, 1, 100),  // 神聖徽章
					new WeightedReward(25026, 1, 100),  // 誘惑項鍊
					new WeightedReward(25019, 1, 100),  // 黑蛇耳環
					new WeightedReward(25010, 1, 100),  // 青魅戒指
					new WeightedReward(25041, 1, 100),  // 黑戒
					new WeightedReward(21093, 1, 100),  // 白金皮甲
					new WeightedReward(24119, 1, 100),  // 俠盜草鞋
					new WeightedReward(21163, 1, 100),  // 天空武鬥服
					new WeightedReward(24142, 1, 90),   // 白鈴腳環
					new WeightedReward(24168, 1, 80),   // 休閒鞋
					new WeightedReward(21198, 1, 60),   // 大日神主服
					new WeightedReward(24167, 1, 50),   // 白皮長靴
					new WeightedReward(21222, 1, 40),   // 軍服
					new WeightedReward(34104, 1, 30),   // 修復扳手
					new WeightedReward(34155, 1, 20),   // 拆卸小鉗子
					new WeightedReward(21238, 1, 30)    // 翠綠羽翼服
				}
			},
			// 34192 野戰福袋
			{ 34192, new WeightedReward[]
				{
					new WeightedReward(30101, 1, 2000), // 強化卷
					new WeightedReward(33054, 1, 1500), // 好孩子棒棒糖
					new WeightedReward(33052, 1, 1300), // 制式手榴彈
					new WeightedReward(33055, 1, 1200), // 強力保齡球
					new WeightedReward(33053, 1, 900),  // 韓國辣年糕
					new WeightedReward(34121, 1, 700),  // 超滿足果凍
					new WeightedReward(33030, 1, 600),  // 燙手山芋
					new WeightedReward(33029, 1, 500),  // 燙手年糕
					new WeightedReward(34163, 1, 400),  // 神行卷軸
					new WeightedReward(25228, 1, 300),  // 秤錘200t
					new WeightedReward(34104, 1, 200),  // 修復扳手
					new WeightedReward(34155, 1, 100),  // 拆卸小鉗子
					new WeightedReward(24175, 1, 140),  // 野戰短靴
					new WeightedReward(25194, 1, 100),  // 固定樁腳
					new WeightedReward(34152, 1, 50),   // 拆卸鉗子
					new WeightedReward(34165, 1, 10)    // 勝利金牌
				}
			},
			// 34172 七彩寵物蛋
			{ 34172, new WeightedReward[]
				{
					new WeightedReward(30240, 1, 40),   // 佐野兌換卷
					new WeightedReward(30241, 1, 50),   // 霧丸兌換卷
					new WeightedReward(30242, 1, 50),   // 后羿兌換卷
					new WeightedReward(30243, 1, 60),   // 楊家將兌換卷
					new WeightedReward(30193, 1, 400),  // 烏龜兌換卷
					new WeightedReward(30194, 1, 400),  // 仙鶴兌換卷
					new WeightedReward(30195, 1, 1000), // 犀牛兌換卷
					new WeightedReward(30196, 1, 400),  // 斑馬兌換卷
					new WeightedReward(30197, 1, 300),  // 藍馬兌換卷
					new WeightedReward(30198, 1, 1200), // 獅子兌換卷
					new WeightedReward(30199, 1, 100),  // 蛇魔女兌換卷
					new WeightedReward(30200, 1, 200),  // 霸王花兌換卷
					new WeightedReward(30201, 1, 200),  // 人參精兌換卷
					new WeightedReward(30202, 1, 1100), // 蝴蝶兌換卷
					new WeightedReward(30203, 1, 1100), // 水牛兌換卷
					new WeightedReward(30204, 1, 100),  // 大腳兌換卷
					new WeightedReward(30232, 1, 1000), // 河豚兌換卷
					new WeightedReward(30233, 1, 1000), // 駱駝兌換卷
					new WeightedReward(30234, 1, 400),  // 翼手龍兌換卷
					new WeightedReward(30235, 1, 400),  // 小章魚兌換卷
					new WeightedReward(30236, 1, 170),  // 海獅兌換卷
					new WeightedReward(30237, 1, 140),  // 骷髏兵兌換卷
					new WeightedReward(30244, 1, 20),   // 水怪兌換卷
					new WeightedReward(30238, 1, 120),  // 金獅鳩兌換卷
					new WeightedReward(30239, 1, 30),   // 獨角馬兌換卷
					new WeightedReward(30296, 1, 20)    // 飛馬兌換卷
				}
			},
			// 34248 卷軸福袋
			{ 34248, new WeightedReward[]
				{
					new WeightedReward(34137, 1, 2500), // 遺忘寵卷
					new WeightedReward(34181, 1, 2500), // 練功島招待卷
					new WeightedReward(30101, 1, 1500), // 強化卷
					new WeightedReward(34122, 1, 1200), // 遺忘之卷
					new WeightedReward(34133, 1, 1200), // 空間契約
					new WeightedReward(34163, 1, 900),  // 神行卷軸
					new WeightedReward(34247, 1, 50),   // 小惡魔鍛造卷
					new WeightedReward(34246, 1, 40),   // 權天使鍛造卷
					new WeightedReward(34245, 1, 40),   // 力天使鍛造卷
					new WeightedReward(34244, 1, 30),   // 座天使鍛造卷
					new WeightedReward(34243, 1, 30),   // 智天使鍛造卷
					new WeightedReward(34238, 1, 10)    // 熾天使鍛造卷
				}
			},
			// 34201 變身福袋
			{ 34201, new WeightedReward[]
				{
					new WeightedReward(34219, 1, 500), // 果凍怪飯糰
					new WeightedReward(34204, 1, 500), // 小雞飯糰
					new WeightedReward(34211, 1, 500), // 柴犬飯糰
					new WeightedReward(34215, 1, 500), // 小猴子飯糰
					new WeightedReward(34205, 1, 500), // 山怪飯糰
					new WeightedReward(34210, 1, 500), // 摩艾飯糰
					new WeightedReward(34203, 1, 500), // 幽靈飯糰
					new WeightedReward(34202, 1, 500), // 聖靈飯糰
					new WeightedReward(34206, 1, 500), // 木乃伊飯糰
					new WeightedReward(34216, 1, 500), // 河童飯糰
					new WeightedReward(34213, 1, 500), // 火星人飯糰
					new WeightedReward(34218, 1, 500), // 幽谷蝶飯糰
					new WeightedReward(34224, 1, 500), // 海獅飯糰
					new WeightedReward(34217, 1, 500), // 南瓜怪飯糰
					new WeightedReward(34226, 1, 400), // 忍者飯糰
					new WeightedReward(34212, 1, 400), // 小青龍飯糰
					new WeightedReward(34220, 1, 400), // 人參精飯糰
					new WeightedReward(34209, 1, 400), // 大梵飯糰
					new WeightedReward(34227, 1, 300), // 魯賓遜飯糰
					new WeightedReward(34225, 1, 300), // 德古拉飯糰
					new WeightedReward(34214, 1, 200), // 妮絲飯糰
					new WeightedReward(34208, 1, 150), // 蘿卡飯糰
					new WeightedReward(34223, 1, 150), // 夏綠蒂飯糰
					new WeightedReward(34221, 1, 100), // 依娃飯糰
					new WeightedReward(34207, 1, 100), // 弗雷德飯糰
					new WeightedReward(34222, 1, 100)  // 安琪拉飯糰
				}
			},
			// 34229 夥伴裝備福袋
			{ 34229, new WeightedReward[]
				{
					new WeightedReward(22232, 1, 1200), // 龍牙護具
					new WeightedReward(22231, 1, 1100), // 旅行者之帽
					new WeightedReward(22234, 1, 1000), // 海賊眼罩
					new WeightedReward(22230, 1, 900),  // 香蕉皮帽
					new WeightedReward(23164, 1, 900),  // 祖母的翡翠手環
					new WeightedReward(22233, 1, 900),  // 雷鳴髮夾
					new WeightedReward(22235, 1, 600),  // 鬥神頭巾
					new WeightedReward(24179, 1, 500),  // 牛仔馬刺靴
					new WeightedReward(23165, 1, 500),  // 等離子穩定器
					new WeightedReward(23166, 1, 400),  // 惡魔鈴鐺
					new WeightedReward(22236, 1, 400),  // 精靈桂冠
					new WeightedReward(21233, 1, 350),  // 月神披肩
					new WeightedReward(21234, 1, 300),  // 日式棉襖
					new WeightedReward(23167, 1, 250),  // 瑪雅鬥球手套
					new WeightedReward(21235, 1, 200),  // 深紅肚兜
					new WeightedReward(24180, 1, 150),  // 強獸人之靴
					new WeightedReward(24181, 1, 100),  // 天使的繩鞋
					new WeightedReward(24182, 1, 50),   // 炎雷法靴
					new WeightedReward(25637, 1, 100),  // 聖女項鍊
					new WeightedReward(22512, 1, 50),   // 戰神法冠
					new WeightedReward(22513, 1, 50)    // 愛神法冠
				}
			},
			// 34141 大神秘蛋 (bonus drop from 禮物福袋)
			{ 34141, new WeightedReward[]
				{
					new WeightedReward(30101, 1, 2000), // 強化卷
					new WeightedReward(34105, 1, 2000), // 萬用接著劑
					new WeightedReward(34137, 1, 1500), // 遺忘寵卷
					new WeightedReward(34122, 1, 1500), // 遺忘之卷
					new WeightedReward(34131, 1, 1500), // 3倍經驗聖水
					new WeightedReward(34101, 1, 1000), // 金菩薩卷
					new WeightedReward(34155, 1, 500)   // 拆卸小鉗子
				}
			},
			// 34367 古錐猴福袋
			{ 34367, new WeightedReward[]
				{
					new WeightedReward(34337, 1, 2500), // 高級補血罐
					new WeightedReward(34338, 1, 2500), // 高級補魔罐
					new WeightedReward(34022, 1, 1000), // 帳篷調色盤
					new WeightedReward(33054, 1, 1000), // 好孩子棒棒糖
					new WeightedReward(34181, 1, 1000), // 練功島招待卷
					new WeightedReward(34143, 1, 700),  // 4倍經驗聖水
					new WeightedReward(34133, 1, 500),  // 空間契約
					new WeightedReward(34163, 1, 400),  // 神行卷軸
					new WeightedReward(30101, 1, 150),  // 強化卷
					new WeightedReward(34351, 1, 130),  // 潛能還原丸
					new WeightedReward(34238, 1, 60),   // 熾天使鍛造卷
					new WeightedReward(30382, 1, 60)    // 古錐猴兌換卷
				}
			},
			// 34346 俏皮海豚福袋
			{ 34346, new WeightedReward[]
				{
					new WeightedReward(34337, 1, 2500), // 高級補血罐
					new WeightedReward(34338, 1, 2500), // 高級補魔罐
					new WeightedReward(34022, 1, 1000), // 帳篷調色盤
					new WeightedReward(34270, 1, 900),  // 空間膠囊
					new WeightedReward(34181, 1, 900),  // 練功島招待卷
					new WeightedReward(34143, 1, 700),  // 4倍經驗聖水
					new WeightedReward(34133, 1, 500),  // 空間契約
					new WeightedReward(34163, 1, 500),  // 神行卷軸
					new WeightedReward(30101, 1, 200),  // 強化卷
					new WeightedReward(34238, 1, 180),  // 熾天使鍛造卷
					new WeightedReward(61062, 1, 60),   // 混沌結晶
					new WeightedReward(30370, 1, 60)    // 俏皮海豚兌換卷
				}
			},
			// 34297 幽冥戰馬福袋
			{ 34297, new WeightedReward[]
				{
					new WeightedReward(34337, 1, 2500), // 高級補血罐
					new WeightedReward(34340, 1, 2500), // 強效補魔罐
					new WeightedReward(34105, 1, 1000), // 萬用接著劑
					new WeightedReward(34270, 1, 1000), // 空間膠囊
					new WeightedReward(34181, 1, 1000), // 練功島招待卷
					new WeightedReward(34143, 1, 800),  // 4倍經驗聖水
					new WeightedReward(34133, 1, 400),  // 空間契約
					new WeightedReward(34163, 1, 400),  // 神行卷軸
					new WeightedReward(34269, 1, 200),  // 潛能激發丸
					new WeightedReward(30101, 1, 80),   // 強化卷
					new WeightedReward(34238, 1, 60),   // 熾天使鍛造卷
					new WeightedReward(30350, 1, 60)    // 幽冥戰馬兌換卷
				}
			},
			// 34296 一元福袋
			{ 34296, new WeightedReward[]
				{
					new WeightedReward(34169, 1, 1500), // 竹蜻蜓
					new WeightedReward(30334, 1, 1300), // 紫金寶箱鑰匙
					new WeightedReward(32051, 50, 800), // 水果蛋糕 x50
					new WeightedReward(32164, 50, 800), // 三色聖代 x50
					new WeightedReward(32173, 10, 800), // 豚骨拉麵 x10
					new WeightedReward(32174, 5, 800),  // 豚骨味噌拉麵 x5
					new WeightedReward(34108, 1, 700),  // 2倍經驗藥水
					new WeightedReward(33031, 2, 700),  // 鳳凰血 x2
					new WeightedReward(33019, 3, 600),  // 痊癒藥水 x3
					new WeightedReward(34335, 1, 500),  // 補血罐
					new WeightedReward(34336, 1, 400),  // 補魔罐
					new WeightedReward(34133, 1, 300),  // 空間契約
					new WeightedReward(34167, 1, 200),  // 針線包
					new WeightedReward(34170, 1, 200),  // 武器鑄模
					new WeightedReward(34122, 1, 150),  // 遺忘之卷
					new WeightedReward(34137, 1, 150),  // 遺忘寵卷
					new WeightedReward(34269, 1, 60),   // 潛能激發丸
					new WeightedReward(30101, 1, 40)    // 強化卷
				}
			},
			// 56479 雪女福袋
			{ 56479, new WeightedReward[]
				{
					new WeightedReward(34337, 1, 2500), // 高級補血罐
					new WeightedReward(34338, 1, 2500), // 高級補魔罐
					new WeightedReward(34143, 1, 1000), // 4倍經驗聖水
					new WeightedReward(34181, 1, 1000), // 練功島招待卷
					new WeightedReward(34133, 1, 1000), // 空間契約
					new WeightedReward(34163, 1, 1000), // 神行卷軸
					new WeightedReward(30101, 1, 300),  // 強化卷
					new WeightedReward(27025, 1, 300),  // 冰雪花
					new WeightedReward(34238, 1, 100),  // 熾天使鍛造卷
					new WeightedReward(34500, 1, 150),  // 雪女轉生丹
					new WeightedReward(30521, 1, 150)   // 雪女兌換卷
				}
			}
		};

		private struct PetRebornPillInfo
		{
			public ushort BaseNpcID;
			public ushort RebornNpcID;
			public byte MinLevel;

			public PetRebornPillInfo(ushort baseNpcId, ushort rebornNpcId, byte minLevel)
			{
				BaseNpcID = baseNpcId;
				RebornNpcID = rebornNpcId;
				MinLevel = minLevel;
			}
		}

		// 20 verified companion rebirth pills: PillItemID -> (BaseNpcID, RebornNpcID, MinLevel)
		private static readonly Dictionary<ushort, PetRebornPillInfo> _petRebornPills = new Dictionary<ushort, PetRebornPillInfo>
		{
			{ 34421, new PetRebornPillInfo(17999, 31082, 0) },   // 帝國蘿卡轉生丹
			{ 34427, new PetRebornPillInfo(12217, 12218, 100) }, // 影弗雷德轉生丹
			{ 34428, new PetRebornPillInfo(12219, 12220, 100) }, // 聖安琪拉轉生丹
			{ 34486, new PetRebornPillInfo(12222, 12223, 100) }, // 闇夜依娃轉生丹
			{ 34487, new PetRebornPillInfo(17355, 34000, 100) }, // 小青龍轉生丹
			{ 34500, new PetRebornPillInfo(31148, 31153, 100) }, // 雪女轉生丹
			{ 34590, new PetRebornPillInfo(31185, 34007, 100) }, // 冰霜龍轉生丹
			{ 34604, new PetRebornPillInfo(31193, 34019, 100) }, // 冰雪麋鹿轉生丹
			{ 34621, new PetRebornPillInfo(31199, 34029, 100) }, // 鎮星轉生丹
			{ 34632, new PetRebornPillInfo(31202, 34030, 100) }, // 海灘螃蟹轉生丹
			{ 34633, new PetRebornPillInfo(31211, 34031, 100) }, // 河谷小蘭轉生丹
			{ 34660, new PetRebornPillInfo(31213, 34032, 100) }, // 絡新婦轉生丹
			{ 34670, new PetRebornPillInfo(31219, 34033, 100) }, // 玫瑰舞者轉生丹
			{ 34678, new PetRebornPillInfo(31222, 34036, 100) }, // 討鬼團轉生丹
			{ 34691, new PetRebornPillInfo(31224, 34049, 100) }, // 戰甲白熊轉生丹
			{ 34704, new PetRebornPillInfo(31229, 34051, 100) }, // 兔女郎轉生丹
			{ 34706, new PetRebornPillInfo(31237, 34055, 100) }, // 新月巫女轉生丹
			{ 34712, new PetRebornPillInfo(31241, 34057, 100) }, // 埃及豔后轉生丹
			{ 34732, new PetRebornPillInfo(31246, 34062, 100) }, // 艾維蘿亞轉生丹
			{ 34744, new PetRebornPillInfo(31251, 34065, 100) }, // 幻羽哈比轉生丹
			{ 34760, new PetRebornPillInfo(31264, 34073, 100) }  // 虎獸戰士轉生丹
		};

		// Special exchange ticket overrides where Item.dat name differs from target item name
		private static readonly Dictionary<ushort, ushort> _specialTicketOverrides = new Dictionary<ushort, ushort>
		{
			{ 30049, 48006 }, // 蒸汽船兌換卷 -> 蒸氣船
			{ 30756, 48077 }, // 虎祥氣球兌換卷 -> 虎祥熱氣球
			{ 30812, 48079 }, // 萌兔氣球兌換卷 -> 萌兔熱氣球
			{ 30437, 55047 }  // 中元兌換卷 -> 中元禮盒
		};

		private const int GoldExchangeTicketAmount = 10000;

		private static readonly ushort[] _genericTicketPool = new ushort[]
		{
			34146, // 2倍經驗聖水
			34101, // 金菩薩卷
			34137, // 遺忘寵卷
			34139, // 回點寵卷
			34105  // 萬用接著劑
		};

		// 75% utility filler pool paired with a 25% jackpot item in dynamic lucky bags
		private static readonly WeightedReward[] _dynUtilityPool = new WeightedReward[]
		{
			new WeightedReward(34146, 1, 1200), // 2倍經驗聖水
			new WeightedReward(34131, 1, 900),  // 3倍經驗聖水
			new WeightedReward(34143, 1, 700),  // 4倍經驗聖水
			new WeightedReward(34101, 1, 900),  // 金菩薩卷
			new WeightedReward(34137, 1, 800),  // 遺忘寵卷
			new WeightedReward(34139, 1, 700),  // 回點寵卷
			new WeightedReward(34105, 1, 600),  // 萬用接著劑
			new WeightedReward(34121, 1, 500),  // 超滿足果凍
			new WeightedReward(30101, 1, 500),  // 強化卷
			new WeightedReward(34269, 1, 400),  // 潛能激發丸
			new WeightedReward(34247, 1, 300)   // 小惡魔鍛造卷
		};

		private static readonly ushort[] _dynForgePool = new ushort[]
		{
			30101, 34247, 34246, 34245, 34244, 34243, 34238
		};

		private static readonly ushort[] _dynExpPool = new ushort[]
		{
			34146, 34147, 34131, 34185, 34143, 34186, 34144, 34101, 34136, 34145
		};

		private static readonly ushort[] _dynPotentialPool = new ushort[]
		{
			34269, 34289, 34350, 34351
		};

		private static readonly ushort[] _dynPetPool = new ushort[]
		{
			34137, 34139, 34119, 34120, 34121, 34172, 27000, 27007, 27005, 27008
		};

		private static readonly ushort[] _dynFurniturePool = new ushort[]
		{
			39091, 39083, 39066, 34022, 34160
		};

		private static readonly ushort[] _dynFestivePool = new ushort[]
		{
			34146, 34131, 34143, 34101, 34137, 34139, 34105, 34121,
			34133, 34163, 34181, 30101, 34269, 34337, 34338
		};

		private static readonly ushort[] _cardWingsPool = new ushort[]
		{
			25191, 25192, 25215, 22135
		};

		private static readonly ushort[] _cardHeadgearPool = new ushort[]
		{
			22157, 22158, 22159, 22166, 22236
		};

		private static readonly ushort[] _cardWeaponPool = new ushort[]
		{
			11101, 11102, 12072, 14076, 13061, 15050, 12101
		};

		private static readonly ushort[] _cardRetroMallPool = new ushort[]
		{
			34146, 34101, 34137, 34139, 34105, 34121, 34133, 34163, 30101, 34269
		};

		private static readonly object _descCacheLock = new object();
		private static readonly Dictionary<ushort, ushort[]> _descJackpotCache = new Dictionary<ushort, ushort[]>();
		private static int _descCacheItemCount = -1;

		public static bool IsDynamicBoxItem(ItemPriceInfo info)
		{
			if (info == null || info.ItemID == 0)
			{
				return false;
			}
			if (IsKnownFunctionalItem(info.ItemID))
			{
				return false;
			}
			if (info.Type == 17 || info.Type == 26 || info.Type == 41)
			{
				return true;
			}
			if (info.Type == 25)
			{
				string name = !string.IsNullOrEmpty(info.Name) ? info.Name.Trim() : "";
				if (name.EndsWith("禮盒", StringComparison.Ordinal) ||
					name.EndsWith("福袋", StringComparison.Ordinal) ||
					name.EndsWith("寶盒", StringComparison.Ordinal) ||
					name.EndsWith("驚喜包", StringComparison.Ordinal) ||
					name.EndsWith("組合包", StringComparison.Ordinal))
				{
					return true;
				}
			}
			return false;
		}

		public static bool IsBoxItem(ushort itemId)
		{
			BoxReward[] cf;
			WeightedReward[] cr;
			if (TryGetCustomBox(itemId, out cf, out cr))
			{
				return true;
			}
			if (_fixedBoxes.ContainsKey(itemId) || _randomBags.ContainsKey(itemId))
			{
				return true;
			}
			return IsDynamicBoxItem(ItemDatLoader.Get(itemId));
		}

		public static bool IsPetRebornPill(ushort itemId)
		{
			return itemId > 0 && _petRebornPills.ContainsKey(itemId);
		}

		public static ushort[] GetResolvedJackpotItemIds(ushort bagItemId)
		{
			if (bagItemId == 0)
			{
				return new ushort[0];
			}
			WeightedReward[] weightedList;
			if (_randomBags.TryGetValue(bagItemId, out weightedList) && weightedList != null && weightedList.Length > 0)
			{
				int minWeight = int.MaxValue;
				for (int i = 0; i < weightedList.Length; i++)
				{
					if (weightedList[i].ItemID > 0 && weightedList[i].Weight > 0 && weightedList[i].Weight < minWeight)
					{
						minWeight = weightedList[i].Weight;
					}
				}
				int threshold = (minWeight < int.MaxValue) ? Math.Max(200, minWeight * 2) : int.MaxValue;
				List<ushort> rare = new List<ushort>();
				List<ushort> all = new List<ushort>();
				for (int i = 0; i < weightedList.Length; i++)
				{
					ushort rid = weightedList[i].ItemID;
					if (rid == 0) continue;
					if (!all.Contains(rid)) all.Add(rid);
					if (weightedList[i].Weight <= threshold && !rare.Contains(rid))
					{
						rare.Add(rid);
					}
				}
				return (rare.Count > 0) ? rare.ToArray() : all.ToArray();
			}
			ItemPriceInfo info = ItemDatLoader.Get(bagItemId);
			if (info == null || info.ItemID == 0)
			{
				return new ushort[0];
			}
			string name = !string.IsNullOrEmpty(info.Name) ? info.Name.Trim() : "";
			string suffix;
			string baseName = StripBoxSuffix(name, out suffix);
			ushort[] descJackpots = FindAllJackpotsFromDescription(info, baseName);
			if (descJackpots == null || descJackpots.Length == 0)
			{
				return new ushort[0];
			}
			return (ushort[])descJackpots.Clone();
		}

		public static List<KeyValuePair<ushort, byte>> GetPreviewRewards(ushort bagItemId)
		{
			List<KeyValuePair<ushort, byte>> list = new List<KeyValuePair<ushort, byte>>();
			BoxReward[] customFixed;
			WeightedReward[] customRandom;
			if (TryGetCustomBox(bagItemId, out customFixed, out customRandom))
			{
				if (customFixed != null)
				{
					for (int i = 0; i < customFixed.Length; i++)
					{
						list.Add(new KeyValuePair<ushort, byte>(customFixed[i].ItemID, customFixed[i].Qty));
					}
				}
				else if (customRandom != null)
				{
					for (int i = 0; i < customRandom.Length; i++)
					{
						list.Add(new KeyValuePair<ushort, byte>(customRandom[i].ItemID, customRandom[i].Qty));
					}
				}
				return list;
			}
			BoxReward[] fixedList;
			WeightedReward[] weightedList;
			if (_fixedBoxes.TryGetValue(bagItemId, out fixedList))
			{
				for (int i = 0; i < fixedList.Length; i++)
				{
					list.Add(new KeyValuePair<ushort, byte>(fixedList[i].ItemID, fixedList[i].Qty));
				}
			}
			else if (_randomBags.TryGetValue(bagItemId, out weightedList))
			{
				for (int i = 0; i < weightedList.Length; i++)
				{
					list.Add(new KeyValuePair<ushort, byte>(weightedList[i].ItemID, weightedList[i].Qty));
				}
			}
			else
			{
				ItemPriceInfo info = ItemDatLoader.Get(bagItemId);
				bool isFixed;
				WeightedReward[] dynPool;
				if (TryResolveDynamicBoxPool(info, out isFixed, out dynPool) && dynPool != null)
				{
					for (int i = 0; i < dynPool.Length; i++)
					{
						list.Add(new KeyValuePair<ushort, byte>(dynPool[i].ItemID, dynPool[i].Qty));
					}
				}
			}
			return list;
		}

		public static IEnumerable<ushort> GetAllRewardItemIds()
		{
			HashSet<ushort> seen = new HashSet<ushort>();
			foreach (KeyValuePair<ushort, BoxReward[]> kv in _fixedBoxes)
			{
				foreach (BoxReward r in kv.Value)
				{
					if (seen.Add(r.ItemID)) yield return r.ItemID;
				}
			}
			foreach (KeyValuePair<ushort, WeightedReward[]> kv in _randomBags)
			{
				foreach (WeightedReward r in kv.Value)
				{
					if (seen.Add(r.ItemID)) yield return r.ItemID;
				}
			}
		}

		private static bool IsPlayerInBattle(Player r)
		{
			if (r == null) return true;
			if (r.MyBattle != null) return true;
			if (r.CharID > 0 && BattleManager.IsInBattle(r.CharID)) return true;
			return false;
		}

		private static bool IsPlayerInTrade(Player r)
		{
			if (r == null) return true;
			if (r.CharID > 0 && TradeManager.IsInTrade(r.CharID)) return true;
			return false;
		}

		private static bool RejectIfBusy(Player r, string tag)
		{
			if (r == null) return true;
			if (IsPlayerInBattle(r))
			{
				SendChatNotice(r, tag + " 戰鬥中無法使用此道具！");
				return true;
			}
			if (IsPlayerInTrade(r))
			{
				SendChatNotice(r, tag + " 交易中無法使用此道具！");
				return true;
			}
			return false;
		}

		private static void RollbackGrantedItems(Inventory inv, List<KeyValuePair<ushort, int>> granted)
		{
			if (inv == null || granted == null) return;
			for (int g = granted.Count - 1; g >= 0; g--)
			{
				ushort itemId = granted[g].Key;
				int remaining = granted[g].Value;
				for (int s = 50; s >= 1 && remaining > 0; s--)
				{
					InvItem cell = inv[(byte)s];
					if (cell != null && cell.ItemID == itemId && cell.Ammt > 0)
					{
						byte take = (remaining > cell.Ammt) ? cell.Ammt : (byte)remaining;
						InvItem rem = inv.RemoveItem((byte)s, take, true);
						if (rem != null && rem.Ammt > 0)
						{
							remaining -= rem.Ammt;
						}
						else
						{
							break;
						}
					}
				}
			}
		}

		private static readonly Dictionary<ushort, ushort> _classicCompanionRebornPairs = new Dictionary<ushort, ushort>
		{
			{ 14162, 31025 }, // 蘿卡
			{ 14081, 31026 }, // 妮絲
			{ 14156, 31027 }, // 小蘭
			{ 14175, 31028 }, // 克里夫
			{ 14242, 31030 }, // 依娃
			{ 14243, 31031 }, // 安琪拉
			{ 14274, 31032 }, // 薩爾斯
			{ 14548, 31033 }, // 加奈子
			{ 14615, 31035 }, // 娜琪拉
			{ 12068, 31037 }, // 麥哲倫
			{ 12095, 31038 }, // 弗雷德
			{ 15657, 31039 }, // 燕玲
			{ 15689, 31040 }, // 疾風
			{ 35253, 35834 }, // 貞德
			{ 12148, 12320 }, // 雅典娜
			{ 12149, 12321 }  // 維納斯
		};

		private static bool IsCompanionSnackItem(ushort iid, ItemPriceInfo info)
		{
			if ((iid >= 27000 && iid <= 27022) || iid == 27025)
			{
				return true;
			}
			return info != null && info.Type == 20;
		}

		private static bool IsTransformRiceballItem(ushort iid, ItemPriceInfo info)
		{
			if (iid >= 34202 && iid <= 34227)
			{
				return true;
			}
			if (info != null && info.ExclusiveNpcID == 0 && !string.IsNullOrEmpty(info.Name))
			{
				string trimmed = info.Name.Trim();
				if (trimmed.IndexOf("變身飯糰", StringComparison.Ordinal) >= 0)
				{
					return true;
				}
				if (info.Type == 25 && trimmed.IndexOf("變身", StringComparison.Ordinal) >= 0)
				{
					return true;
				}
			}
			return false;
		}

		private static bool IsExclusivePetRiceballItem(ushort iid, ItemPriceInfo info)
		{
			if (IsTransformRiceballItem(iid, info))
			{
				return false;
			}
			if ((iid >= 34202 && iid <= 34227) || iid == 34361 || iid == 34362 || iid == 34364)
			{
				return true;
			}
			if (info != null && info.Type == 25 && info.ExclusiveNpcID > 0 && !string.IsNullOrEmpty(info.Name))
			{
				return info.Name.Trim().EndsWith("飯糰", StringComparison.Ordinal);
			}
			return false;
		}

		private static bool MatchesCompanionNpc(PetData pet, ushort exclusiveNpcId)
		{
			if (pet == null || pet.NpcID == 0 || exclusiveNpcId == 0)
			{
				return false;
			}
			if (pet.NpcID == exclusiveNpcId)
			{
				return true;
			}
			ushort mappedReborn;
			if (_classicCompanionRebornPairs.TryGetValue(exclusiveNpcId, out mappedReborn) && pet.NpcID == mappedReborn)
			{
				return true;
			}
			foreach (KeyValuePair<ushort, ushort> kv in _classicCompanionRebornPairs)
			{
				if (kv.Value == exclusiveNpcId && pet.NpcID == kv.Key)
				{
					return true;
				}
			}
			foreach (KeyValuePair<ushort, PetRebornPillInfo> kv in _petRebornPills)
			{
				PetRebornPillInfo pi = kv.Value;
				if ((pi.BaseNpcID == exclusiveNpcId && pet.NpcID == pi.RebornNpcID) ||
					(pi.RebornNpcID == exclusiveNpcId && pet.NpcID == pi.BaseNpcID))
				{
					return true;
				}
			}
			if (pet.Reborn && !string.IsNullOrEmpty(pet.Name))
			{
				NpcInfo reqInfo = NpcDatLoader.Get(exclusiveNpcId);
				if (reqInfo != null && !string.IsNullOrEmpty(reqInfo.Name) &&
					string.Equals(pet.Name.Trim(), reqInfo.Name.Trim(), StringComparison.Ordinal))
				{
					return true;
				}
			}
			return false;
		}

		private static PetData FindCompanionPetForExclusiveNpc(Player r, ushort exclusiveNpcId)
		{
			if (r == null)
			{
				return null;
			}
			PetData activePet = (r.ActivePetSlot >= 1 && r.ActivePetSlot <= 4) ? r.GetPet(r.ActivePetSlot) : null;
			if (exclusiveNpcId == 0)
			{
				return (activePet != null && activePet.NpcID > 0) ? activePet : null;
			}
			if (activePet != null && MatchesCompanionNpc(activePet, exclusiveNpcId))
			{
				return activePet;
			}
			for (byte ps = 1; ps <= 4; ps++)
			{
				PetData cand = r.GetPet(ps);
				if (cand != null && MatchesCompanionNpc(cand, exclusiveNpcId))
				{
					return cand;
				}
			}
			return null;
		}

		private static int GetPotentialCumulativePoints(int potentialLevel)
		{
			int sum = 0;
			for (int i = 1; i <= potentialLevel && i < _potentialPointDelta.Length; i++)
			{
				sum += _potentialPointDelta[i];
			}
			return sum;
		}

		private static void SafeTeleportTo(Player r, ushort dstMap, ushort dstX, ushort dstY)
		{
			if (r == null || dstMap == 0)
			{
				return;
			}
			AC23._lastTeleport[r.CharID] = DateTime.Now;
			WarpData warpData = new WarpData();
			warpData.DstMap = dstMap;
			warpData.DstX_Axis = dstX;
			warpData.DstY_Axis = dstY;
			if (r.CurMap != null && (r.CurMap is GenericMap || global::System.cGlobal.gWorld != null))
			{
				try
				{
					r.CurMap.Teleport(TeleportType.CmD, r, 0, warpData);
					return;
				}
				catch
				{
				}
			}
			r.Send(Tools.FromFormat("bb", 20, 8));
		}

		public static bool TryGetCanisterSpec(ushort iid, out bool isSp, out int maxCharge)
		{
			isSp = false;
			maxCharge = 0;
			switch (iid)
			{
				// HP canisters (8)
				case 34330: isSp = false; maxCharge = 5000; return true;    // 小補血劑
				case 34281: isSp = false; maxCharge = 10000; return true;   // 補血劑
				case 34335: isSp = false; maxCharge = 10000; return true;   // 補血罐
				case 34283: isSp = false; maxCharge = 20000; return true;   // 高級補血劑
				case 34337: isSp = false; maxCharge = 20000; return true;   // 高級補血罐
				case 34285: isSp = false; maxCharge = 30000; return true;   // 強力補血劑
				case 34339: isSp = false; maxCharge = 30000; return true;   // 強效補血罐
				case 34298: isSp = false; maxCharge = 2000000; return true; // 補血填充瓶
				// SP canisters (8)
				case 34331: isSp = true; maxCharge = 5000; return true;     // 小補魔劑
				case 34282: isSp = true; maxCharge = 10000; return true;    // 補魔劑
				case 34336: isSp = true; maxCharge = 10000; return true;    // 補魔罐
				case 34284: isSp = true; maxCharge = 20000; return true;    // 高級補魔劑
				case 34338: isSp = true; maxCharge = 20000; return true;    // 高級補魔罐
				case 34286: isSp = true; maxCharge = 30000; return true;    // 強力補魔劑
				case 34340: isSp = true; maxCharge = 30000; return true;    // 強效補魔罐
				case 34299: isSp = true; maxCharge = 2000000; return true;  // 補魔填充瓶
				default: return false;
			}
		}

		public static bool IsKnownFunctionalItem(ushort iid)
		{
			if (_petRebornPills.ContainsKey(iid))
			{
				return true;
			}
			bool canIsSp;
			int canMaxCharge;
			if (TryGetCanisterSpec(iid, out canIsSp, out canMaxCharge))
			{
				return true;
			}
			ItemPriceInfo info = ItemDatLoader.Get(iid);
			if (IsCompanionSnackItem(iid, info) || IsTransformRiceballItem(iid, info) || IsExclusivePetRiceballItem(iid, info))
			{
				return true;
			}
			if (info != null && (info.SpecialStatus == 173 || info.SpecialStatus == 153 || info.SpecialStatus == 154 ||
				info.SpecialStatus == 120 || info.SpecialStatus == 143 || info.SpecialStatus == 144))
			{
				return true;
			}
			switch (iid)
			{
				// Stat reset / reallocation scrolls
				case 34089: case 34122: case 34137: case 34139: case 34514:
				// EXP capsules (% and fixed - player)
				case 34136: case 34145: case 34086:
				case 34443: case 34061: case 34062: case 34063: case 34064: case 34065: case 34419:
				case 34436: case 34439: case 34434: case 34444:
				case 34429: case 34430: case 34431: case 34432: case 34433:
				case 34437: case 34503: case 34605: case 34453:
				// Pet EXP pills (% and fixed)
				case 34138: case 34440: case 34090: case 34091: case 34092: case 34093: case 34094: case 34095:
				case 34438: case 34504: case 34606: case 34420: case 34454:
				// EXP potions, holy waters & statues
				case 34099: case 34100: case 34101: case 34124: case 34191:
				case 34107: case 34108: case 34109: case 34110: case 34111: case 34112:
				case 34113: case 34114: case 34115: case 34116: case 34123: case 34173:
				case 34457: case 34458: case 34459: case 34460:
				case 34140: case 34146: case 34147: case 34131: case 34185:
				case 34143: case 34186: case 34144: case 34187: case 34188:
				case 34189: case 34190:
				case 34461: case 34462: case 34463: case 34464:
				// Amity jellies & general riceballs
				case 34119: case 34120: case 34121:
				case 34014: case 34070: case 34096: case 34097: case 34098: case 34126:
				// Equipment repair
				case 34105: case 34104:
				// HP/SP potions, canisters & refills (all 16 handled via TryGetCanisterSpec above)
				case 34335: case 34337: case 34336: case 34338: case 34340:
				case 34330: case 34331: case 34281: case 34282: case 34283: case 34284:
				case 34285: case 34286: case 34339: case 34298: case 34299:
				// Core crafting & equipment processing items (D3-01)
				case 34167: case 34170: case 34198: case 34179:
				// Tent expansion & customization items (D1-05)
				case 34133: case 34148: case 34022: case 34160:
				// Convenience & travel items
				case 34181: case 34073: case 34164: case 34006: case 37257:
				// Battle-only throwables (handled safely outside battle)
				case 33052: case 33053: case 33054: case 33055:
				// Multi-use & official utility items (A-02, A-03, A-04, A-13)
				case 34166: case 34168: case 34180:
				case 34194: case 34196: case 34233: case 25604:
				case 34175: case 34176: case 34177:
				case 34165: case 34270: case 30334: case 34029: case 34026:
				case 34024: case 34258: case 34332: case 34103: case 34125:
				case 34068: case 34069: case 34085: case 34088:
				case 34445: case 34446: case 34447: case 34448: case 34449: case 34450:
				// Newly added functional items: 34487 reborn pill, 34477 saddle forge pill, 30522 rename eraser, 34083/34240 lantern riddle, 34153/34154/34156/34235 fireworks
				case 34487: case 34477: case 30522: case 34083: case 34240:
				case 34153: case 34154: case 34156: case 34235:
					return true;
				default:
					return false;
			}
		}

		private static bool IsFunctionalItemId(ushort iid)
		{
			return IsKnownFunctionalItem(iid);
		}

		private static ushort PickValidItem(ushort[] candidates)
		{
			if (candidates == null || candidates.Length == 0)
			{
				return 0;
			}
			List<ushort> valid = new List<ushort>(candidates.Length);
			for (int i = 0; i < candidates.Length; i++)
			{
				if (candidates[i] > 0 && ItemDatLoader.Get(candidates[i]) != null)
				{
					valid.Add(candidates[i]);
				}
			}
			if (valid.Count == 0)
			{
				return 0;
			}
			int idx;
			lock (_rngLock)
			{
				idx = _rng.Next(valid.Count);
			}
			return valid[idx];
		}

		private static WeightedReward[] BuildValidWeightedPool(ushort[] candidates)
		{
			if (candidates == null || candidates.Length == 0)
			{
				return null;
			}
			List<WeightedReward> list = new List<WeightedReward>(candidates.Length);
			for (int i = 0; i < candidates.Length; i++)
			{
				if (candidates[i] > 0 && ItemDatLoader.Get(candidates[i]) != null)
				{
					list.Add(new WeightedReward(candidates[i], 1, 100));
				}
			}
			return (list.Count > 0) ? list.ToArray() : null;
		}

		private static WeightedReward[] BuildJackpotWeightedPool(ushort jackpotId)
		{
			return BuildJackpotsWeightedPool(new ushort[] { jackpotId });
		}

		private static WeightedReward[] BuildJackpotsWeightedPool(ushort[] jackpotIds)
		{
			List<ushort> validJackpots = new List<ushort>();
			if (jackpotIds != null)
			{
				for (int i = 0; i < jackpotIds.Length; i++)
				{
					ushort jid = jackpotIds[i];
					if (jid > 0 && !validJackpots.Contains(jid) && ItemDatLoader.Get(jid) != null)
					{
						validJackpots.Add(jid);
					}
				}
			}
			List<WeightedReward> list = new List<WeightedReward>(_dynUtilityPool.Length + validJackpots.Count);
			if (validJackpots.Count > 0)
			{
				int totalJackpotWeight = 2500;
				int baseWeight = Math.Max(1, totalJackpotWeight / validJackpots.Count);
				int remainder = totalJackpotWeight % validJackpots.Count;
				for (int i = 0; i < validJackpots.Count; i++)
				{
					int w = baseWeight + ((i < remainder) ? 1 : 0);
					list.Add(new WeightedReward(validJackpots[i], 1, w));
				}
			}
			for (int i = 0; i < _dynUtilityPool.Length; i++)
			{
				WeightedReward wr = _dynUtilityPool[i];
				if (wr.ItemID > 0 && !validJackpots.Contains(wr.ItemID) && ItemDatLoader.Get(wr.ItemID) != null)
				{
					list.Add(wr);
				}
			}
			return (list.Count > 0) ? list.ToArray() : null;
		}

		private static string StripBoxSuffix(string name, out string matchedSuffix)
		{
			matchedSuffix = null;
			if (string.IsNullOrEmpty(name))
			{
				return "";
			}
			string[] suffixes = new string[] { "驚喜包", "組合包", "禮盒", "福袋", "寶盒", "包" };
			for (int i = 0; i < suffixes.Length; i++)
			{
				if (name.EndsWith(suffixes[i], StringComparison.Ordinal) && name.Length > suffixes[i].Length)
				{
					matchedSuffix = suffixes[i];
					return name.Substring(0, name.Length - suffixes[i].Length).Trim();
				}
			}
			return name;
		}

		private static bool IsGenericDescriptionWord(string word)
		{
			if (string.IsNullOrEmpty(word)) return true;
			string[] generics = new string[]
			{
				"道具", "實用道具", "各種道具", "神秘道具", "精美好禮",
				"超優質道具", "優質道具", "隨機道具", "好禮", "物品", "消耗品"
			};
			for (int i = 0; i < generics.Length; i++)
			{
				if (string.Equals(word, generics[i], StringComparison.Ordinal))
				{
					return true;
				}
			}
			return false;
		}

		private static ushort TryMatchCandidateName(string rawSegment, ushort selfId)
		{
			if (string.IsNullOrEmpty(rawSegment))
			{
				return 0;
			}
			string s = rawSegment.Trim();
			string[] leadNoise = new string[]
			{
				"超可愛的", "可愛的", "超稀有的", "稀有的", "限量的", "帥氣的", "華麗的",
				"「", "『", "[", "【", "一個", "一張", "一顆", "一件", "一把", "一隻"
			};
			bool stripped = true;
			while (stripped && s.Length > 0)
			{
				stripped = false;
				for (int i = 0; i < leadNoise.Length; i++)
				{
					if (s.StartsWith(leadNoise[i], StringComparison.Ordinal))
					{
						s = s.Substring(leadNoise[i].Length).Trim();
						stripped = true;
						break;
					}
				}
			}
			char[] stopChars = new char[] { '。', '，', ',', '.', '！', '!', '、', '」', '』', ']', '】', '（', '(', ' ', '\r', '\n', '等', '或', '與', '及', '和', 'x', 'X', '*' };
			int stopIdx = s.IndexOfAny(stopChars);
			if (stopIdx > 0)
			{
				s = s.Substring(0, stopIdx).Trim();
			}
			else if (stopIdx == 0)
			{
				return 0;
			}
			if (s.Length < 2 || IsGenericDescriptionWord(s))
			{
				return 0;
			}
			if (s.Length > 14)
			{
				s = s.Substring(0, 14);
			}
			for (int len = s.Length; len >= 2; len--)
			{
				string sub = s.Substring(0, len);
				if (IsGenericDescriptionWord(sub))
				{
					continue;
				}
				ushort id = ItemDatLoader.FindByName(sub);
				if (id > 0 && id != selfId && ItemDatLoader.Get(id) != null)
				{
					return id;
				}
			}
			return 0;
		}

		private static ushort[] FindAllJackpotsFromDescription(ItemPriceInfo info, string baseName)
		{
			if (info == null || info.ItemID == 0)
			{
				return new ushort[0];
			}
			int curCount = ItemDatLoader.Count;
			lock (_descCacheLock)
			{
				if (_descCacheItemCount != curCount)
				{
					_descJackpotCache.Clear();
					_descCacheItemCount = curCount;
				}
				ushort[] cached;
				if (_descJackpotCache.TryGetValue(info.ItemID, out cached))
				{
					return cached;
				}
			}

			List<ushort> found = new List<ushort>();
			string desc = !string.IsNullOrEmpty(info.Description) ? info.Description.Trim() : "";
			if (desc.Length > 0)
			{
				string[] triggers = new string[] { "獲得", "內含", "開出", "抽中", "得到" };
				char[] sentenceEnds = new char[] { '。', '！', '!', '（', '(', '\r', '\n' };
				string[] candidateSeps = new string[] { "或者", "、", "，", ",", "與", "及", "和", "或" };
				for (int i = 0; i < triggers.Length; i++)
				{
					int pos = desc.IndexOf(triggers[i], StringComparison.Ordinal);
					while (pos >= 0)
					{
						int after = pos + triggers[i].Length;
						if (after < desc.Length)
						{
							string clause = desc.Substring(after);
							int endIdx = clause.IndexOfAny(sentenceEnds);
							if (endIdx >= 0)
							{
								clause = clause.Substring(0, endIdx);
							}
							string[] parts = clause.Split(candidateSeps, StringSplitOptions.RemoveEmptyEntries);
							for (int k = 0; k < parts.Length; k++)
							{
								ushort matched = TryMatchCandidateName(parts[k], info.ItemID);
								if (matched > 0 && !found.Contains(matched))
								{
									found.Add(matched);
								}
							}
						}
						pos = desc.IndexOf(triggers[i], after, StringComparison.Ordinal);
					}
				}
			}

			if (found.Count == 0 && !string.IsNullOrEmpty(baseName))
			{
				string[] relatedSuffixes;
				if (desc.IndexOf("轉生丹", StringComparison.Ordinal) >= 0)
				{
					relatedSuffixes = new string[] { "轉生丹", "兌換卷", "兌換券" };
				}
				else
				{
					relatedSuffixes = new string[] { "兌換卷", "兌換券", "轉生丹" };
				}
				for (int i = 0; i < relatedSuffixes.Length && found.Count == 0; i++)
				{
					ushort relId = ItemDatLoader.FindByName(baseName + relatedSuffixes[i]);
					if (relId > 0 && relId != info.ItemID && ItemDatLoader.Get(relId) != null)
					{
						found.Add(relId);
					}
				}
			}

			ushort[] result = found.ToArray();
			lock (_descCacheLock)
			{
				if (_descCacheItemCount == curCount)
				{
					_descJackpotCache[info.ItemID] = result;
				}
			}
			return result;
		}

		private static ushort FindJackpotFromDescription(ItemPriceInfo info, string baseName)
		{
			ushort[] all = FindAllJackpotsFromDescription(info, baseName);
			return (all != null && all.Length > 0) ? all[0] : (ushort)0;
		}

		private static bool TryResolveDynamicBoxPool(ItemPriceInfo info, out bool isFixed, out WeightedReward[] pool)
		{
			isFixed = false;
			pool = null;
			if (!IsDynamicBoxItem(info))
			{
				return false;
			}

			string name = !string.IsNullOrEmpty(info.Name) ? info.Name.Trim() : "";
			string suffix;
			string baseName = StripBoxSuffix(name, out suffix);

			bool isFixedStyle = (suffix == "禮盒" || suffix == "寶盒" || suffix == "組合包" ||
				(suffix == "包" && (info.Type == 17 || info.Type == 26)));

			// Priority 1a: Fixed-style box exact item name match after stripping suffix
			if (isFixedStyle && !string.IsNullOrEmpty(suffix) && !string.IsNullOrEmpty(baseName))
			{
				ushort matchedId = ItemDatLoader.FindByName(baseName);
				if (matchedId > 0 && matchedId != info.ItemID && ItemDatLoader.Get(matchedId) != null)
				{
					isFixed = true;
					pool = new WeightedReward[] { new WeightedReward(matchedId, 1, 10000) };
					return true;
				}
			}

			// Priority 1b: Description jackpot match (single or multiple jackpots, e.g. 56607 -> 12175 & 12176)
			// Checked before random-bag baseName fallback so generic baseNames (e.g. "長槍" -> 20042) cannot shadow explicit description jackpots.
			ushort[] descJackpots = FindAllJackpotsFromDescription(info, baseName);
			if (descJackpots != null && descJackpots.Length > 0)
			{
				isFixed = false;
				pool = BuildJackpotsWeightedPool(descJackpots);
				return pool != null && pool.Length > 0;
			}

			// Priority 2: Random-bag exact item name fallback when description yields no explicit jackpot
			if (!isFixedStyle && !string.IsNullOrEmpty(suffix) && !string.IsNullOrEmpty(baseName))
			{
				ushort matchedId = ItemDatLoader.FindByName(baseName);
				if (matchedId > 0 && matchedId != info.ItemID && ItemDatLoader.Get(matchedId) != null)
				{
					isFixed = false;
					pool = BuildJackpotWeightedPool(matchedId);
					return pool != null && pool.Length > 0;
				}
			}

			// Priority 3: Category keyword dynamic fallback pool
			ushort[] categoryPool;
			if (name.IndexOf("鍛造", StringComparison.Ordinal) >= 0 || name.IndexOf("強化", StringComparison.Ordinal) >= 0)
			{
				categoryPool = _dynForgePool;
			}
			else if (name.IndexOf("聖水", StringComparison.Ordinal) >= 0 || name.IndexOf("經驗", StringComparison.Ordinal) >= 0)
			{
				categoryPool = _dynExpPool;
			}
			else if (name.IndexOf("潛能", StringComparison.Ordinal) >= 0)
			{
				categoryPool = _dynPotentialPool;
			}
			else if (name.IndexOf("夥伴", StringComparison.Ordinal) >= 0 || name.IndexOf("寵物", StringComparison.Ordinal) >= 0 ||
				name.IndexOf("寵卷", StringComparison.Ordinal) >= 0 || name.IndexOf("果凍", StringComparison.Ordinal) >= 0)
			{
				categoryPool = _dynPetPool;
			}
			else if (name.IndexOf("傢俱", StringComparison.Ordinal) >= 0 || name.IndexOf("家具", StringComparison.Ordinal) >= 0 ||
				name.IndexOf("帳篷", StringComparison.Ordinal) >= 0)
			{
				categoryPool = _dynFurniturePool;
			}
			else
			{
				categoryPool = _dynFestivePool;
			}

			isFixed = false;
			pool = BuildValidWeightedPool(categoryPool);
			if (pool == null || pool.Length == 0)
			{
				pool = BuildValidWeightedPool(_dynFestivePool);
			}
			return pool != null && pool.Length > 0;
		}

		public static bool TryResolveDynamicBoxRewards(ItemPriceInfo info, out BoxReward[] rewards)
		{
			rewards = null;
			bool isFixed;
			WeightedReward[] pool;
			if (!TryResolveDynamicBoxPool(info, out isFixed, out pool) || pool == null || pool.Length == 0)
			{
				return false;
			}
			if (isFixed)
			{
				rewards = new BoxReward[] { new BoxReward(pool[0].ItemID, pool[0].Qty) };
				return true;
			}
			BoxReward rolled = RollWeighted(pool);
			if (rolled.ItemID == 0 || rolled.Qty == 0)
			{
				return false;
			}
			rewards = new BoxReward[] { rolled };
			return true;
		}

		private delegate bool UnlockCoreAction(out bool suppressUnlock);

		private static bool RunWithSingleUnlock(Player r, string contextTag, UnlockCoreAction action)
		{
			bool handled = false;
			bool suppressUnlock = false;
			try
			{
				handled = action(out suppressUnlock);
			}
			catch (Exception ex)
			{
				try
				{
					global::System.IO.File.AppendAllText(
						global::System.ServerLog.LogPath("_ac23_debug.log"),
						string.Format("[{0}] MallBoxHelper.{1} EX: {2}\r\n",
							DateTime.Now.ToString("HH:mm:ss"), contextTag, ex.Message));
				}
				catch
				{
				}
				handled = true;
				suppressUnlock = false;
			}
			finally
			{
				if (handled && !suppressUnlock && r != null)
				{
					r.Send(Tools.FromFormat("bb", 23, 15));
				}
			}
			return handled;
		}

		public static bool TryOpenBox(Player r, byte slot, ushort expectedItemId)
		{
			return TryOpenBox(r, slot, expectedItemId, true, 0);
		}

		public static bool TryOpenBoxWithTarget(Player r, byte slot, byte target, ushort expectedItemId)
		{
			return RunWithSingleUnlock(r, "TryOpenBoxWithTarget", delegate(out bool suppressUnlock)
			{
				return TryOpenBoxWithTargetCore(r, slot, target, expectedItemId, out suppressUnlock);
			});
		}

		public static bool TryOpenBox(Player r, byte slot, ushort expectedItemId, bool allowFallback)
		{
			return TryOpenBox(r, slot, expectedItemId, allowFallback, 0);
		}

		public static bool TryOpenBox(Player r, byte slot, ushort expectedItemId, bool allowFallback, byte target)
		{
			return RunWithSingleUnlock(r, "TryOpenBox", delegate(out bool suppressUnlock)
			{
				return TryOpenBoxWithTargetCore(r, slot, target, expectedItemId, allowFallback, out suppressUnlock);
			});
		}

		private static bool TryOpenBoxWithTargetCore(Player r, byte slot, byte target, ushort expectedItemId, out bool suppressUnlock)
		{
			return TryOpenBoxWithTargetCore(r, slot, target, expectedItemId, true, out suppressUnlock);
		}

		private static bool TryOpenBoxWithTargetCore(Player r, byte slot, byte target, ushort expectedItemId, bool allowFallback, out bool suppressUnlock)
		{
			suppressUnlock = false;
			if (r == null || r.Inv == null || slot < 1 || slot > 50)
			{
				return false;
			}
			InvItem src = r.Inv[slot];
			if (src == null || src.ItemID == 0 || src.Ammt == 0)
			{
				return false;
			}
			if (expectedItemId > 0 && src.ItemID != expectedItemId)
			{
				return false;
			}

			ushort boxId = src.ItemID;
			BoxReward[] rewards;
			BoxReward[] customFixed;
			WeightedReward[] customRandom;
			BoxReward[] fixedList;
			WeightedReward[] weightedList;
			if (TryGetCustomBox(boxId, out customFixed, out customRandom))
			{
				if (RejectIfBusy(r, "[禮包]"))
				{
					return true;
				}
				if (customFixed != null)
				{
					rewards = customFixed;
				}
				else
				{
					BoxReward rolled = RollWeighted(customRandom);
					if (rolled.ItemID == 0 || rolled.Qty == 0)
					{
						SendChatNotice(r, "[禮包] 獎勵設定異常，無法開啟！");
						return true;
					}
					rewards = new BoxReward[] { rolled };
				}
			}
			else if (_fixedBoxes.TryGetValue(boxId, out fixedList))
			{
				if (RejectIfBusy(r, "[禮包]"))
				{
					return true;
				}
				rewards = fixedList;
			}
			else if (_randomBags.TryGetValue(boxId, out weightedList))
			{
				if (RejectIfBusy(r, "[禮包]"))
				{
					return true;
				}
				BoxReward rolled = RollWeighted(weightedList);
				if (rolled.ItemID == 0 || rolled.Qty == 0)
				{
					SendChatNotice(r, "[禮包] 獎勵設定異常，無法開啟！");
					return true;
				}
				rewards = new BoxReward[] { rolled };
			}
			else
			{
				ItemPriceInfo boxInfo = ItemDatLoader.Get(boxId);
				if (IsDynamicBoxItem(boxInfo))
				{
					if (RejectIfBusy(r, "[禮包]"))
					{
						return true;
					}
					if (!TryResolveDynamicBoxRewards(boxInfo, out rewards) || rewards == null || rewards.Length == 0)
					{
						SendChatNotice(r, "[禮包] 獎勵設定異常，無法開啟！");
						return true;
					}
				}
				else
				{
					if (!allowFallback)
					{
						return false;
					}
					if (TryUseExchangeTicketCore(r, slot, expectedItemId, out suppressUnlock))
					{
						return true;
					}
					return TryUseFunctionalItemCore(r, slot, expectedItemId, target, out suppressUnlock);
				}
			}

			if (rewards == null || rewards.Length == 0)
			{
				SendChatNotice(r, "[禮包] 獎勵設定異常，無法開啟！");
				return true;
			}

			List<KeyValuePair<ushort, int>> batch = new List<KeyValuePair<ushort, int>>(rewards.Length);
			for (int i = 0; i < rewards.Length; i++)
			{
				if (rewards[i].ItemID == 0 || rewards[i].Qty == 0)
				{
					SendChatNotice(r, "[禮包] 獎勵設定異常，無法開啟！");
					return true;
				}
				batch.Add(new KeyValuePair<ushort, int>(rewards[i].ItemID, rewards[i].Qty));
			}
			bool canFit = r.Inv.CanAddBatch(batch);
			if (!canFit && src.Ammt == 1 && rewards.Length == 1)
			{
				ItemPriceInfo rewInfo = ItemDatLoader.Get(rewards[0].ItemID);
				if (rewInfo != null)
				{
					byte cw = (rewInfo.CellWidth > 0) ? rewInfo.CellWidth : (byte)1;
					byte ch = (rewInfo.CellHeight > 0) ? rewInfo.CellHeight : (byte)1;
					if (cw == 1 && ch == 1 && rewards[0].Qty <= 50)
					{
						canFit = true;
					}
				}
			}
			if (!canFit)
			{
				SendChatNotice(r, "[禮包] 背包空間不足，無法開啟！");
				return true;
			}

			InvItem removed = r.Inv.RemoveItem(slot, 1, true);
			if (removed == null || removed.Ammt == 0)
			{
				return true;
			}

			List<KeyValuePair<ushort, int>> granted = new List<KeyValuePair<ushort, int>>(rewards.Length);
			StringBuilder sb = new StringBuilder();
			for (int i = 0; i < rewards.Length; i++)
			{
				BoxReward rew = rewards[i];
				int added = r.Inv.AddItem(rew.ItemID, rew.Qty);
				if (added > 0)
				{
					granted.Add(new KeyValuePair<ushort, int>(rew.ItemID, added));
				}
				if (added < rew.Qty)
				{
					RollbackGrantedItems(r.Inv, granted);
					r.Inv.AddItem(boxId, 1);
					SendChatNotice(r, "[禮包] 背包空間不足，無法開啟！");
					return true;
				}
				if (i > 0) sb.Append("、");
				sb.Append(ResolveItemName(rew.ItemID));
				if (rew.Qty > 1)
				{
					sb.Append("x");
					sb.Append(rew.Qty);
				}
			}

			SendChatNotice(r, string.Format("[禮包] 開啟 {0}，獲得 {1}！", ResolveItemName(boxId), sb.ToString()));

			if (Player.OnPlayerDirty != null && r.CharID > 0)
			{
				Player.OnPlayerDirty(r.CharID, r);
			}
			return true;
		}

		public static bool TryUseExchangeTicket(Player r, byte slot, ushort expectedItemId)
		{
			return RunWithSingleUnlock(r, "TryUseExchangeTicket", delegate(out bool suppressUnlock)
			{
				return TryUseExchangeTicketCore(r, slot, expectedItemId, out suppressUnlock);
			});
		}

		private static bool TryUseExchangeTicketCore(Player r, byte slot, ushort expectedItemId, out bool suppressUnlock)
		{
			suppressUnlock = false;
			if (r == null || r.Inv == null || slot < 1 || slot > 50)
			{
				return false;
			}
			InvItem src = r.Inv[slot];
			if (src == null || src.ItemID == 0 || src.Ammt == 0)
			{
				return false;
			}
			if (expectedItemId > 0 && src.ItemID != expectedItemId)
			{
				return false;
			}

			ItemPriceInfo info = ItemDatLoader.Get(src.ItemID);
			if (info == null)
			{
				return false;
			}
			string name = !string.IsNullOrEmpty(info.Name) ? info.Name.Trim() : "";
			bool isCard = (info.Type == 40) || name.EndsWith("兌換卡", StringComparison.Ordinal);
			bool isTicket = (info.Type == 21) || isCard || name.EndsWith("兌換卷", StringComparison.Ordinal) || name.EndsWith("兌換券", StringComparison.Ordinal);
			if (!isTicket)
			{
				return false;
			}
			if (RejectIfBusy(r, "[兌換]"))
			{
				return true;
			}

			// Branch A: Pet Exchange Ticket (ExclusiveNpcID > 0)
			if (info.ExclusiveNpcID > 0)
			{
				ushort npcId = info.ExclusiveNpcID;
				if (r.PetCount >= 4 || r.FreePetSlots <= 0)
				{
					SendChatNotice(r, "[兌換] 寵物欄已滿（最多 4 隻），無法兌換！");
					return true;
				}
				if (r.HasPet(npcId))
				{
					SendChatNotice(r, "[兌換] 你已經擁有這個夥伴了！");
					return true;
				}
				// Official WLO: companions/pets redeemed from exchange tickets always join at Lv. 1
				PetData pet = PetHelper.CreateByNpcId(npcId, 1);
				if (pet == null)
				{
					SendChatNotice(r, "[兌換] 找不到對應的夥伴資料（NPC #" + npcId + "）！");
					return true;
				}
				ushort ticketId = src.ItemID;
				InvItem removed = r.Inv.RemoveItem(slot, 1, true);
				if (removed == null || removed.Ammt == 0)
				{
					return true;
				}
				if (!r.AddPet(pet, true))
				{
					r.Inv.AddItem(ticketId, 1);
					SendChatNotice(r, "[兌換] 無法加入夥伴，請確認寵物欄狀態！");
					return true;
				}
				if (r.ActivePetSlot == 0)
				{
					r.SetActivePet(pet.Slot, true);
				}
				SendChatNotice(r, string.Format("[兌換] 使用 {0}，獲得夥伴 {1}！", ResolveItemName(removed.ItemID), pet.Name));
				if (Player.OnPlayerDirty != null && r.CharID > 0)
				{
					Player.OnPlayerDirty(r.CharID, r);
				}
				return true;
			}

			ushort ticketIdForResolve = src.ItemID;

			// Special case: 34005 飄幣兌換卷 -> +10000 Gold with overflow protection & AC 26,4 sync
			if (ticketIdForResolve == 34005)
			{
				if ((long)r.Gold + (long)GoldExchangeTicketAmount > (long)Player.MaxGold)
				{
					SendChatNotice(r, "[兌換] 金幣已達上限，無法兌換！");
					return true;
				}
				InvItem removedGoldTicket = r.Inv.RemoveItem(slot, 1, true);
				if (removedGoldTicket == null || removedGoldTicket.Ammt == 0)
				{
					return true;
				}
				if (!r.AddGold(GoldExchangeTicketAmount))
				{
					r.Inv.AddItem(ticketIdForResolve, 1);
					SendChatNotice(r, "[兌換] 金幣已達上限，無法兌換！");
					return true;
				}
				r.SendGold();
				SendChatNotice(r, string.Format("[兌換] 使用 {0}，獲得 {1} 金幣！", ResolveItemName(info.ItemID), GoldExchangeTicketAmount));
				if (Player.OnPlayerDirty != null && r.CharID > 0)
				{
					Player.OnPlayerDirty(r.CharID, r);
				}
				return true;
			}

			// Branch B: Item / Vehicle Exchange Ticket (including 7 verified overrides & generic tickets)
			ushort targetId = 0;
			ushort overrideId;
			if (_specialTicketOverrides.TryGetValue(ticketIdForResolve, out overrideId))
			{
				targetId = overrideId;
			}
			else if (ticketIdForResolve == 30002 || ticketIdForResolve == 30029 || ticketIdForResolve == 30030)
			{
				targetId = PickValidItem(_genericTicketPool);
			}

			if (targetId == 0)
			{
				string targetName = null;
				if (name.EndsWith("兌換卷", StringComparison.Ordinal))
				{
					targetName = name.Substring(0, name.Length - 3).Trim();
				}
				else if (name.EndsWith("兌換券", StringComparison.Ordinal))
				{
					targetName = name.Substring(0, name.Length - 3).Trim();
				}
				if (!string.IsNullOrEmpty(targetName))
				{
					targetId = ItemDatLoader.FindByName(targetName);
				}
			}

			// Branch C: Event / Retro Exchange Card (Type == 40 or ends with 兌換卡)
			if ((targetId == 0 || targetId == ticketIdForResolve || ItemDatLoader.Get(targetId) == null) && isCard)
			{
				targetId = 0;
				string cardBase = name.EndsWith("兌換卡", StringComparison.Ordinal)
					? name.Substring(0, name.Length - 3).Trim()
					: name;
				if (!string.IsNullOrEmpty(cardBase))
				{
					ushort cand = ItemDatLoader.FindByName(cardBase);
					if (cand == 0 || cand == ticketIdForResolve || ItemDatLoader.Get(cand) == null)
					{
						cand = ItemDatLoader.FindByName(cardBase + "禮盒");
					}
					if (cand == 0 || cand == ticketIdForResolve || ItemDatLoader.Get(cand) == null)
					{
						cand = ItemDatLoader.FindByName(cardBase + "福袋");
					}
					if (cand > 0 && cand != ticketIdForResolve && ItemDatLoader.Get(cand) != null)
					{
						targetId = cand;
					}
				}
				if (targetId == 0)
				{
					targetId = ResolveExchangeCardFallback(name);
				}
			}

			if (targetId == 0 || targetId == ticketIdForResolve || ItemDatLoader.Get(targetId) == null)
			{
				return false;
			}
			List<KeyValuePair<ushort, int>> batch = new List<KeyValuePair<ushort, int>>(1);
			batch.Add(new KeyValuePair<ushort, int>(targetId, 1));
			bool canFit = r.Inv.CanAddBatch(batch);
			if (!canFit && src.Ammt == 1)
			{
				ItemPriceInfo tgtInfo = ItemDatLoader.Get(targetId);
				if (tgtInfo != null)
				{
					byte cw = (tgtInfo.CellWidth > 0) ? tgtInfo.CellWidth : (byte)1;
					byte ch = (tgtInfo.CellHeight > 0) ? tgtInfo.CellHeight : (byte)1;
					if (cw == 1 && ch == 1)
					{
						canFit = true;
					}
				}
			}
			if (!canFit)
			{
				SendChatNotice(r, "[兌換] 背包空間不足，無法兌換！");
				return true;
			}
			ushort ticketItemId = src.ItemID;
			InvItem removedItem = r.Inv.RemoveItem(slot, 1, true);
			if (removedItem == null || removedItem.Ammt == 0)
			{
				return true;
			}
			if (r.Inv.AddItem(targetId, 1) <= 0)
			{
				r.Inv.AddItem(ticketItemId, 1);
				SendChatNotice(r, "[兌換] 背包空間不足，無法兌換！");
				return true;
			}
			SendChatNotice(r, string.Format("[兌換] 使用 {0}，獲得 {1}！", ResolveItemName(info.ItemID), ResolveItemName(targetId)));
			if (Player.OnPlayerDirty != null && r.CharID > 0)
			{
				Player.OnPlayerDirty(r.CharID, r);
			}
			return true;
		}

		private static readonly Dictionary<ushort, BoxReward[]> _choiceCardMenus = new Dictionary<ushort, BoxReward[]>
		{
			// 51142 琉璃石兌換卡 -> 地/水/火/風 琉璃
			{
				51142,
				new BoxReward[]
				{
					new BoxReward(33040, 1), // 地琉璃
					new BoxReward(33041, 1), // 水琉璃
					new BoxReward(33042, 1), // 火琉璃
					new BoxReward(33043, 1)  // 風琉璃
				}
			}
		};

		public static BoxReward[] ResolveChoiceCardMenu(ushort cardItemId)
		{
			BoxReward[] explicitMenu;
			if (_choiceCardMenus.TryGetValue(cardItemId, out explicitMenu) && explicitMenu != null && explicitMenu.Length > 0)
			{
				return explicitMenu;
			}

			List<BoxReward> list = new List<BoxReward>();
			HashSet<ushort> seen = new HashSet<ushort>();
			ItemPriceInfo info = ItemDatLoader.Get(cardItemId);
			string desc = (info != null && !string.IsNullOrEmpty(info.Description)) ? info.Description : "";
			string name = (info != null && !string.IsNullOrEmpty(info.Name)) ? info.Name.Trim() : "";

			// Parse candidate item names from description (e.g. "雙點後可自行選擇兌換A、B或C等優質物品")
			if (!string.IsNullOrEmpty(desc))
			{
				string clean = desc.Replace("。", "").Replace(".", "");
				int idx = clean.IndexOf("兌換", StringComparison.Ordinal);
				if (idx >= 0) clean = clean.Substring(idx + 2);
				int endIdx = clean.IndexOf("等", StringComparison.Ordinal);
				if (endIdx > 0) clean = clean.Substring(0, endIdx);
				string[] tokens = clean.Split(new char[] { '、', '，', ',', '或', '與', '及', '/', ' ' }, StringSplitOptions.RemoveEmptyEntries);
				for (int i = 0; i < tokens.Length; i++)
				{
					string tok = tokens[i].Trim().TrimEnd('。', '.');
					if (tok.Length < 2) continue;
					ushort found = ItemDatLoader.FindByName(tok);
					if (found == 0 && tok.IndexOf('卷') >= 0) found = ItemDatLoader.FindByName(tok.Replace('卷', '捲'));
					if (found == 0 && tok.IndexOf('捲') >= 0) found = ItemDatLoader.FindByName(tok.Replace('捲', '卷'));
					if (found == 0 && tok.EndsWith("卷軸", StringComparison.Ordinal)) found = ItemDatLoader.FindByName(tok.Substring(0, tok.Length - 1));
					if (found == 0 && tok.EndsWith("捲軸", StringComparison.Ordinal)) found = ItemDatLoader.FindByName(tok.Substring(0, tok.Length - 2) + "卷");
					if (found > 0 && found != cardItemId && seen.Add(found))
					{
						list.Add(new BoxReward(found, 1));
					}
				}
			}

			// Fallback: single-item lookup via cardBase or pool
			if (list.Count == 0 && !string.IsNullOrEmpty(name))
			{
				string cardBase = name.EndsWith("兌換卡", StringComparison.Ordinal)
					? name.Substring(0, name.Length - 3).Trim()
					: name;
				ushort cand = 0;
				if (!string.IsNullOrEmpty(cardBase))
				{
					cand = ItemDatLoader.FindByName(cardBase);
					if (cand == 0 || cand == cardItemId) cand = ItemDatLoader.FindByName(cardBase + "禮盒");
					if (cand == 0 || cand == cardItemId) cand = ItemDatLoader.FindByName(cardBase + "福袋");
				}
				if (cand > 0 && cand != cardItemId && seen.Add(cand))
				{
					list.Add(new BoxReward(cand, 1));
				}
			}
			if (list.Count == 0)
			{
				ushort fb = ResolveExchangeCardFallback(name);
				if (fb > 0 && fb != cardItemId && seen.Add(fb))
				{
					list.Add(new BoxReward(fb, 1));
				}
			}
			return list.ToArray();
		}

		/// <summary>
		/// Handles C->S AC 23, sub=133 (Type-40 Choice Card UI, verified via aLogin.exe FUN_005e1f8c / 0x005e26e1 / FUN_005e2894):
		/// - mode=1: [bagSlot(1), cardItemId(2), cachedVer(1)] -> sends S->C AC 23,108,2 (choices) + S->C AC 23,108,4 (open UI)
		/// - mode=2: [bagSlot(1), useQty(1), choiceIdx(1), rewardItemId(2)] -> swaps cards for chosen item + sends S->C AC 23,108,3 toast
		/// </summary>
		public static bool HandleChoiceCardPacket(Player r, byte mode, byte bagSlot, byte useQty, byte choiceIdx, ushort itemIdArg)
		{
			return RunWithSingleUnlock(r, "HandleChoiceCardPacket", delegate(out bool suppressUnlock)
			{
				return HandleChoiceCardPacketCore(r, mode, bagSlot, useQty, choiceIdx, itemIdArg, out suppressUnlock);
			});
		}

		private static bool HandleChoiceCardPacketCore(Player r, byte mode, byte bagSlot, byte useQty, byte choiceIdx, ushort itemIdArg, out bool suppressUnlock)
		{
			suppressUnlock = false;
			if (r == null || r.Inv == null || bagSlot < 1 || bagSlot > 50)
			{
				return false;
			}
			if (RejectIfBusy(r, "[兌換]"))
			{
				return true;
			}
			InvItem src = r.Inv[bagSlot];
			if (src == null || src.ItemID == 0 || src.Ammt == 0)
			{
				return true;
			}
			ushort cardItemId = src.ItemID;
			BoxReward[] choices = ResolveChoiceCardMenu(cardItemId);
			if (choices == null || choices.Length == 0)
			{
				SendChatNotice(r, "[兌換] 此兌換卡尚未設定可選項目！");
				return true;
			}

			if (mode == 1)
			{
				// S->C AC 23, 108, 2: cardCount(2), cardItemId(2), version(1), choiceCount(1), [rewardId(2), qty(1)]*
				SendPacket defPkt = new SendPacket(17652);
				defPkt.Pack8(23);
				defPkt.Pack8(108);
				defPkt.Pack8(2);
				defPkt.Pack16(1);
				defPkt.Pack16(cardItemId);
				defPkt.Pack8(1);
				byte count = (byte)Math.Min(255, choices.Length);
				defPkt.Pack8(count);
				for (int i = 0; i < count; i++)
				{
					defPkt.Pack16(choices[i].ItemID);
					defPkt.Pack8((choices[i].Qty > 0) ? choices[i].Qty : (byte)1);
				}
				r.Send(defPkt);

				// S->C AC 23, 108, 4: bagSlot(1) -> opens official client choice popup
				r.Send(Tools.FromFormat("bbbb", 23, 108, 4, bagSlot));
				// 開啟官方自選兌換卡視窗（AC 23,108,4），原協定刻意不送 AC 23,15
				suppressUnlock = true;
				return true;
			}

			if (mode == 2)
			{
				if (useQty == 0 || useQty > src.Ammt)
				{
					SendChatNotice(r, "[兌換] 兌換數量不足！");
					return true;
				}
				if (choiceIdx < 1 || choiceIdx > choices.Length)
				{
					SendChatNotice(r, "[兌換] 無效的兌換選項！");
					return true;
				}
				BoxReward picked = choices[choiceIdx - 1];
				ushort rewardId = picked.ItemID;
				byte rewardQtyPerCard = (picked.Qty > 0) ? picked.Qty : (byte)1;
				if (itemIdArg != 0 && itemIdArg != rewardId)
				{
					SendChatNotice(r, "[兌換] 選項資料不符，請重新開啟兌換卡！");
					return true;
				}
				int totalGrant = (int)rewardQtyPerCard * (int)useQty;
				List<KeyValuePair<ushort, int>> batch = new List<KeyValuePair<ushort, int>>(1);
				batch.Add(new KeyValuePair<ushort, int>(rewardId, totalGrant));
				bool canFit = r.Inv.CanAddBatch(batch);
				if (!canFit && useQty == src.Ammt && totalGrant == 1)
				{
					ItemPriceInfo tgtInfo = ItemDatLoader.Get(rewardId);
					if (tgtInfo != null)
					{
						byte cw = (tgtInfo.CellWidth > 0) ? tgtInfo.CellWidth : (byte)1;
						byte ch = (tgtInfo.CellHeight > 0) ? tgtInfo.CellHeight : (byte)1;
						if (cw == 1 && ch == 1) canFit = true;
					}
				}
				if (!canFit)
				{
					SendChatNotice(r, "[兌換] 背包空間不足，無法兌換！");
					return true;
				}
				InvItem removed = r.Inv.RemoveItem(bagSlot, useQty, true);
				if (removed == null || removed.Ammt != useQty)
				{
					return true;
				}
				int rem = totalGrant;
				int totalAdded = 0;
				while (rem > 0)
				{
					byte chunk = (byte)Math.Min(50, rem);
					int added = r.Inv.AddItem(rewardId, chunk);
					if (added <= 0)
					{
						break;
					}
					totalAdded += added;
					rem -= added;
				}
				if (totalAdded <= 0)
				{
					if (r.Inv.AddItem(removed, bagSlot, true) <= 0)
					{
						r.Inv.AddItem(removed, 0, true);
					}
					SendChatNotice(r, "[兌換] 背包空間不足，已退還兌換卡！");
					return true;
				}
				if (rem > 0 && rewardQtyPerCard > 0)
				{
					int cardsRefund = rem / (int)rewardQtyPerCard;
					if (cardsRefund > 0)
					{
						InvItem refundCard = new InvItem();
						refundCard.CopyFrom(removed);
						refundCard.Ammt = (byte)Math.Min((int)useQty, cardsRefund);
						if (r.Inv.AddItem(refundCard, bagSlot, true) <= 0)
						{
							r.Inv.AddItem(refundCard, 0, true);
						}
					}
				}
				// S->C AC 23, 108, 3: cardItemId(2), useQty(1), rewardId(2), rewardQtyPerCard(1)
				SendPacket donePkt = new SendPacket(17652);
				donePkt.Pack8(23);
				donePkt.Pack8(108);
				donePkt.Pack8(3);
				donePkt.Pack16(cardItemId);
				donePkt.Pack8(useQty);
				donePkt.Pack16(rewardId);
				donePkt.Pack8(rewardQtyPerCard);
				r.Send(donePkt);
				if (Player.OnPlayerDirty != null && r.CharID > 0)
				{
					Player.OnPlayerDirty(r.CharID, r);
				}
				// 自選兌換完成改以 AC 23,108,3 結束視窗流程，原協定刻意不送 AC 23,15
				suppressUnlock = true;
				return true;
			}

			return true;
		}

		private static ushort ResolveExchangeCardFallback(string cardName)
		{
			string name = cardName ?? "";
			ushort[] pool;
			if (name.IndexOf("翅膀", StringComparison.Ordinal) >= 0 ||
				name.IndexOf("羽翼", StringComparison.Ordinal) >= 0 ||
				name.IndexOf("背飾", StringComparison.Ordinal) >= 0 ||
				name.IndexOf("披風", StringComparison.Ordinal) >= 0)
			{
				pool = _cardWingsPool;
			}
			else if (name.IndexOf("貓耳", StringComparison.Ordinal) >= 0 ||
				name.IndexOf("兔耳", StringComparison.Ordinal) >= 0 ||
				name.IndexOf("頭飾", StringComparison.Ordinal) >= 0 ||
				name.IndexOf("帽", StringComparison.Ordinal) >= 0 ||
				name.IndexOf("冠", StringComparison.Ordinal) >= 0)
			{
				pool = _cardHeadgearPool;
			}
			else if (name.IndexOf("武器", StringComparison.Ordinal) >= 0 ||
				name.IndexOf("劍", StringComparison.Ordinal) >= 0 ||
				name.IndexOf("刀", StringComparison.Ordinal) >= 0 ||
				name.IndexOf("杖", StringComparison.Ordinal) >= 0 ||
				name.IndexOf("弓", StringComparison.Ordinal) >= 0 ||
				name.IndexOf("槍", StringComparison.Ordinal) >= 0)
			{
				pool = _cardWeaponPool;
			}
			else if (name.IndexOf("寵", StringComparison.Ordinal) >= 0 ||
				name.IndexOf("夥伴", StringComparison.Ordinal) >= 0 ||
				name.IndexOf("蛋", StringComparison.Ordinal) >= 0)
			{
				pool = _dynPetPool;
			}
			else if (name.IndexOf("聖水", StringComparison.Ordinal) >= 0 ||
				name.IndexOf("經驗", StringComparison.Ordinal) >= 0)
			{
				pool = _dynExpPool;
			}
			else if (name.IndexOf("鍛造", StringComparison.Ordinal) >= 0 ||
				name.IndexOf("強化", StringComparison.Ordinal) >= 0)
			{
				pool = _dynForgePool;
			}
			else
			{
				pool = _cardRetroMallPool;
			}
			ushort picked = PickValidItem(pool);
			if (picked == 0)
			{
				picked = PickValidItem(_cardRetroMallPool);
			}
			return picked;
		}

		private struct TownDest
		{
			public ushort MapID;
			public ushort X;
			public ushort Y;
			public string Name;

			public TownDest(ushort mapId, ushort x, ushort y, string name)
			{
				MapID = mapId;
				X = x;
				Y = y;
				Name = name;
			}
		}

		// Verified against aLogin.exe teleport destination table @ 0x8a7c18 (40 entries) + dry-land eve.Emg portal/NPC coordinates.
		private static readonly Dictionary<byte, TownDest> _teleportTowns = new Dictionary<byte, TownDest>
		{
			{ 1,  new TownDest(12100, 1739, 1265, "中國漁村") },
			{ 2,  new TownDest(12300, 610,  855,  "加爾喀達") },
			{ 3,  new TownDest(60006, 5100, 4746, "澳斯利亞") },
			{ 4,  new TownDest(60005, 3728, 4384, "瑪雅叢林") },
			{ 5,  new TownDest(60007, 750,  1524, "聯強國際") },
			{ 6,  new TownDest(60004, 5722, 1957, "復活島") },
			{ 7,  new TownDest(60008, 2300, 3139, "夏威夷大島") },
			{ 8,  new TownDest(12355, 1490, 556,  "南極") },
			{ 9,  new TownDest(60013, 3248, 5286, "朝鮮") },
			{ 10, new TownDest(12356, 1616, 1140, "冰山") },
			{ 11, new TownDest(60011, 547,  2866, "關西") },
			{ 12, new TownDest(60012, 1586, 3996, "台灣") },
			{ 13, new TownDest(60002, 3800, 3179, "南島") },
			{ 14, new TownDest(60000, 1857, 2602, "北島") },
			{ 15, new TownDest(60003, 2105, 5125, "司徒華島") },
			{ 16, new TownDest(12500, 3135, 1860, "埃及") },
			{ 17, new TownDest(11127, 2562, 2232, "馬達加斯加") },
			{ 18, new TownDest(10069, 2241, 1841, "婆羅島") },
			{ 19, new TownDest(10070, 1507, 1243, "雷龍島") },
			{ 20, new TownDest(12367, 3708, 644,  "雪島") },
			{ 21, new TownDest(60015, 4149, 258,  "印加") },
			{ 22, new TownDest(12286, 484,  836,  "鬼島") },
			{ 23, new TownDest(12281, 282,  378,  "蝦夷") },
			{ 24, new TownDest(12105, 2339, 854,  "崖州") },
			{ 25, new TownDest(12600, 2629, 1358, "曼谷") },
			{ 26, new TownDest(11145, 3255, 1718, "獅子島") },
			{ 27, new TownDest(11135, 1834, 582,  "半獸人島") },
			{ 28, new TownDest(11152, 264,  294,  "天空之城") },
			{ 29, new TownDest(12700, 3813, 941,  "非洲村落") },
			{ 30, new TownDest(12850, 738,  457,  "邪馬台") },
			{ 31, new TownDest(12800, 340,  525,  "雅典") },
			{ 32, new TownDest(60009, 1506, 1221, "夏威夷小島") },
			{ 33, new TownDest(13050, 1658, 814,  "練功中央島") },
			{ 34, new TownDest(13200, 2339, 1340, "羅馬") },
			{ 35, new TownDest(13100, 920,  1930, "波斯") },
			{ 36, new TownDest(12950, 880,  657,  "菲律賓") },
			{ 37, new TownDest(13261, 1901, 237,  "洛林之森") },
			{ 38, new TownDest(13164, 1762, 391,  "迷霧之森") },
			{ 39, new TownDest(12110, 1845, 1365, "長安") },
			{ 40, new TownDest(12905, 2697, 247,  "凝視之森") }
		};

		public static bool TryUseTeleportScroll(Player r, byte slot, byte destId)
		{
			return RunWithSingleUnlock(r, "TryUseTeleportScroll", delegate(out bool suppressUnlock)
			{
				return TryUseTeleportScrollCore(r, slot, destId, out suppressUnlock);
			});
		}

		private static bool TryUseTeleportScrollCore(Player r, byte slot, byte destId, out bool suppressUnlock)
		{
			suppressUnlock = false;
			if (r == null || r.Inv == null || slot < 1 || slot > 50)
			{
				return false;
			}
			InvItem src = r.Inv[slot];
			if (src == null || (src.ItemID != 34163 && src.ItemID != 34169 && src.ItemID != 34332) || src.Ammt == 0)
			{
				return false;
			}
			if (RejectIfBusy(r, "[傳送]"))
			{
				return true;
			}
			TownDest town;
			if (!_teleportTowns.TryGetValue(destId, out town))
			{
				SendChatNotice(r, "[傳送] 無效的傳送目的地");
				return true;
			}
			ushort itemId = src.ItemID;
			if (itemId == 34169 || itemId == 34332)
			{
				InvItem remScroll = r.Inv.RemoveItem(slot, 1, true);
				if (remScroll == null || remScroll.Ammt == 0)
				{
					return true;
				}
			}
			else
			{
				// 34163 神行卷軸 (25次)
				if (src.Damage + 1 >= 25)
				{
					InvItem remScroll = r.Inv.RemoveItem(slot, 1, true);
					if (remScroll == null || remScroll.Ammt == 0)
					{
						return true;
					}
				}
				else
				{
					src.Damage++;
					r.Inv.SendSlotRefresh(slot);
				}
			}
			if (r.CurMap != null)
			{
				AC23._lastTeleport[r.CharID] = DateTime.Now;
				WarpData warpData = new WarpData();
				warpData.DstMap = town.MapID;
				warpData.DstX_Axis = town.X;
				warpData.DstY_Axis = town.Y;
				try { r.CurMap.Teleport(TeleportType.CmD, r, 0, warpData); } catch { }
			}
			SendChatNotice(r, "[傳送] 已傳送至 " + town.Name + "！");
			if (Player.OnPlayerDirty != null && r.CharID > 0)
			{
				Player.OnPlayerDirty(r.CharID, r);
			}
			return true;
		}

		public static bool TryUseStatResetScroll(Player r, byte slot, byte targetSlot, byte minusStat, byte plusStat)
		{
			return RunWithSingleUnlock(r, "TryUseStatResetScroll", delegate(out bool suppressUnlock)
			{
				return TryUseStatResetScrollCore(r, slot, targetSlot, minusStat, plusStat, out suppressUnlock);
			});
		}

		private static bool TryUseStatResetScrollCore(Player r, byte slot, byte targetSlot, byte minusStat, byte plusStat, out bool suppressUnlock)
		{
			suppressUnlock = false;
			if (r == null || r.Inv == null || slot < 1 || slot > 50)
			{
				return false;
			}
			InvItem src = r.Inv[slot];
			if (src == null || src.ItemID == 0 || src.Ammt == 0)
			{
				return false;
			}
			ushort iid = src.ItemID;
			bool isPlayerScroll = (iid == 34089 || iid == 34122);
			bool isPetScroll = (iid == 34137 || iid == 34139 || iid == 34514);
			if (!isPlayerScroll && !isPetScroll)
			{
				return false;
			}
			if (RejectIfBusy(r, "[道具]"))
			{
				return true;
			}
			if (minusStat > 5 || plusStat > 5)
			{
				SendChatNotice(r, "[洗點] 指定屬性無效，未消耗捲軸！");
				return true;
			}

			// Client stat index 1..5 -> STR(28), CON(29), INT(27), WIS(33), AGI(30)
			byte[] statIds = new byte[5] { 28, 29, 27, 33, 30 };
			string[] statNames = new string[5] { "STR", "CON", "INT", "WIS", "AGI" };

			if (isPlayerScroll)
			{
				if (targetSlot >= 1 && targetSlot <= 4)
				{
					SendChatNotice(r, "[洗點] 該捲軸僅能對主角使用！");
					return true;
				}
				ushort[] baseVals = new ushort[5];
				List<long[]> stats = r.Stat_toSave;
				for (int i = 0; i < stats.Count; i++)
				{
					long sid = stats[i][0];
					long val = stats[i][1];
					ushort uval = (val < 0L) ? (ushort)0 : ((val > 65535L) ? (ushort)65535 : (ushort)val);
					for (int j = 0; j < statIds.Length; j++)
					{
						if (sid == statIds[j])
						{
							baseVals[j] = uval;
							break;
						}
					}
				}
				int minBase = 1 + GetPotentialCumulativePoints(r.Potential);
				int srcIdx = -1;
				if (minusStat >= 1 && minusStat <= 5)
				{
					srcIdx = (int)minusStat - 1;
					if ((int)baseVals[srcIdx] <= minBase)
					{
						SendChatNotice(r, string.Format("[洗點] 主角的 {0} 已達屬性下限（{1}），無法再扣減！", statNames[srcIdx], minBase));
						return true;
					}
				}
				else
				{
					int bestVal = minBase;
					for (int i = 0; i < baseVals.Length; i++)
					{
						if ((int)baseVals[i] > bestVal)
						{
							bestVal = (int)baseVals[i];
							srcIdx = i;
						}
					}
					if (srcIdx < 0)
					{
						SendChatNotice(r, "[洗點] 主角目前沒有可回收的屬性點數！");
						return true;
					}
				}

				int dstIdx = -1;
				if (plusStat >= 1 && plusStat <= 5)
				{
					dstIdx = (int)plusStat - 1;
					if (dstIdx == srcIdx)
					{
						SendChatNotice(r, "[洗點] 扣減與增加的屬性不可相同！");
						return true;
					}
					if (baseVals[dstIdx] >= 30000)
					{
						SendChatNotice(r, string.Format("[洗點] 主角的 {0} 已達上限！", statNames[dstIdx]));
						return true;
					}
				}

				if (r.Inv.RemoveItem(slot, 1, true) == null) { return true; }
				r.SetBaseStat(statIds[srcIdx], (ushort)(baseVals[srcIdx] - 1));
				if (dstIdx >= 0)
				{
					r.SetBaseStat(statIds[dstIdx], (ushort)(baseVals[dstIdx] + 1));
				}
				else
				{
					int nextSp = (int)r.SkillPoints + 1;
					r.SkillPoints = (nextSp > (int)ushort.MaxValue) ? ushort.MaxValue : (ushort)nextSp;
				}
				if (r.CurHP > r.FullHP) r.CurHP = r.FullHP;
				if (r.CurSP > r.FullSP) r.CurSP = r.FullSP;
				r.Send8_1(false);
				if (dstIdx >= 0)
				{
					SendChatNotice(r, string.Format("[洗點] 使用 {0}，主角的 {1} -1、{2} +1！",
						ResolveItemName(iid), statNames[srcIdx], statNames[dstIdx]));
				}
				else
				{
					SendChatNotice(r, string.Format("[洗點] 使用 {0}，從 {1} 回收 1 點轉為可用配點（目前可用配點：{2}）！",
						ResolveItemName(iid), statNames[srcIdx], r.SkillPoints));
				}
				if (Player.OnPlayerDirty != null && r.CharID > 0) Player.OnPlayerDirty(r.CharID, r);
				return true;
			}

			// Pet scrolls: 34137 遺忘寵卷, 34139 回點寵卷, 34514 重置寵卷
			PetData pet = (targetSlot >= 1 && targetSlot <= 4)
				? r.GetPet(targetSlot)
				: ((r.ActivePetSlot >= 1 && r.ActivePetSlot <= 4) ? r.GetPet(r.ActivePetSlot) : null);
			if (pet == null || pet.NpcID == 0)
			{
				SendChatNotice(r, (targetSlot >= 1 && targetSlot <= 4) ? "[洗點] 找不到指定的夥伴！" : "[洗點] 請先設定出戰夥伴！");
				return true;
			}
			if (pet.Level < 20)
			{
				SendChatNotice(r, string.Format("[洗點] {0} 等級須達 Lv.20（含）以上才能使用 {1}！", pet.Name, ResolveItemName(iid)));
				return true;
			}
			ushort[] vals = new ushort[5] { pet.Str, pet.Con, pet.Int, pet.Wis, pet.Agi };
			int petMinBase = 1 + GetPotentialCumulativePoints(pet.Potential);
			int petSrcIdx = -1;
			int petDstIdx = -1;
			if (minusStat >= 1 && minusStat <= 5)
			{
				petSrcIdx = (int)minusStat - 1;
				if ((int)vals[petSrcIdx] <= petMinBase)
				{
					SendChatNotice(r, string.Format("[洗點] {0} 的 {1} 已達屬性下限（{2}），無法再扣減！", pet.Name, statNames[petSrcIdx], petMinBase));
					return true;
				}
				if (plusStat >= 1 && plusStat <= 5)
				{
					petDstIdx = (int)plusStat - 1;
					if (petDstIdx == petSrcIdx)
					{
						SendChatNotice(r, "[洗點] 扣減與增加的屬性不可相同！");
						return true;
					}
					if (vals[petDstIdx] >= 30000)
					{
						SendChatNotice(r, string.Format("[洗點] {0} 的 {1} 已達上限！", pet.Name, statNames[petDstIdx]));
						return true;
					}
				}
				else if (iid == 34139)
				{
					int mainIdx = (pet.Int > pet.Str) ? 2 : 0;
					if (mainIdx != petSrcIdx && vals[mainIdx] < 30000)
					{
						petDstIdx = mainIdx;
					}
					else
					{
						for (int i = 0; i < vals.Length; i++)
						{
							if (i != petSrcIdx && vals[i] < 30000) { petDstIdx = i; break; }
						}
					}
					if (petDstIdx < 0)
					{
						SendChatNotice(r, "[洗點] 夥伴沒有可分配的目標屬性！");
						return true;
					}
				}
				else
				{
					List<int> weaker = new List<int>(4);
					List<int> other = new List<int>(4);
					for (int i = 0; i < vals.Length; i++)
					{
						if (i == petSrcIdx || vals[i] >= 30000) continue;
						other.Add(i);
						if (vals[i] < vals[petSrcIdx]) weaker.Add(i);
					}
					List<int> pool = (weaker.Count > 0) ? weaker : other;
					if (pool.Count == 0)
					{
						SendChatNotice(r, "[洗點] 夥伴沒有可分配的目標屬性！");
						return true;
					}
					lock (_rngLock)
					{
						petDstIdx = pool[_rng.Next(pool.Count)];
					}
				}
			}
			else
			{
				// Auto-pick fallback (minusStat == 0, compatible with AC 23, 15 / 82)
				if (iid == 34137 || iid == 34514)
				{
					int maxVal = petMinBase;
					for (int i = 0; i < vals.Length; i++)
					{
						if ((int)vals[i] > maxVal)
						{
							maxVal = (int)vals[i];
							petSrcIdx = i;
						}
					}
					if (petSrcIdx < 0)
					{
						SendChatNotice(r, "[洗點] 出戰夥伴目前沒有可回收的屬性點數！");
						return true;
					}
					List<int> weaker = new List<int>(4);
					List<int> other = new List<int>(4);
					for (int i = 0; i < vals.Length; i++)
					{
						if (i == petSrcIdx || vals[i] >= 30000) continue;
						other.Add(i);
						if (vals[i] < vals[petSrcIdx]) weaker.Add(i);
					}
					List<int> pool = (weaker.Count > 0) ? weaker : other;
					if (pool.Count == 0)
					{
						SendChatNotice(r, "[洗點] 出戰夥伴沒有可分配的目標屬性！");
						return true;
					}
					lock (_rngLock)
					{
						petDstIdx = pool[_rng.Next(pool.Count)];
					}
				}
				else
				{
					// 34139 回點寵卷: transfer 1 point from lowest non-main stat (> minBase) to main stat (STR or INT)
					petDstIdx = (pet.Int > pet.Str) ? 2 : 0;
					if (vals[petDstIdx] >= 30000)
					{
						SendChatNotice(r, "[洗點] 出戰夥伴主屬性已達上限！");
						return true;
					}
					int minNonMain = int.MaxValue;
					for (int i = 0; i < vals.Length; i++)
					{
						if (i == petDstIdx) continue;
						if ((int)vals[i] > petMinBase && (int)vals[i] < minNonMain)
						{
							minNonMain = (int)vals[i];
							petSrcIdx = i;
						}
					}
					if (petSrcIdx < 0)
					{
						SendChatNotice(r, "[洗點] 出戰夥伴沒有可轉移的非主屬性點數！");
						return true;
					}
				}
			}

			int maxDec = (int)vals[petSrcIdx] - petMinBase;
			int maxInc = 30000 - (int)vals[petDstIdx];
			int delta = (iid == 34137) ? 5 : 1;
			if (delta > maxDec) delta = maxDec;
			if (delta > maxInc) delta = maxInc;
			if (delta <= 0)
			{
				return true;
			}
			if (r.Inv.RemoveItem(slot, 1, true) == null) { return true; }
			vals[petSrcIdx] = (ushort)(vals[petSrcIdx] - delta);
			vals[petDstIdx] = (ushort)(vals[petDstIdx] + delta);
			pet.Str = vals[0];
			pet.Con = vals[1];
			pet.Int = vals[2];
			pet.Wis = vals[3];
			pet.Agi = vals[4];
			PetHelper.RecalcPetEquipBonuses(pet, global::System.cGlobal.ItemDatManager);
			if (pet.CurHP > pet.FullHP) pet.CurHP = pet.FullHP;
			if (pet.CurSP > pet.FullSP) pet.CurSP = pet.FullSP;
			if (r.MountedPetSlot == pet.Slot) r.RecalcMountedSaddleBonuses(true);
			r.SendPetAllStats(pet);
			r.SavePetsNow();
			SendChatNotice(r, string.Format("[洗點] 使用 {0}，{1} 的 {2} -{4}、{3} +{4}！",
				ResolveItemName(iid), pet.Name, statNames[petSrcIdx], statNames[petDstIdx], delta));
			if (Player.OnPlayerDirty != null && r.CharID > 0) Player.OnPlayerDirty(r.CharID, r);
			return true;
		}

		public static bool TryUseFunctionalItem(Player r, byte slot, ushort expectedItemId)
		{
			return TryUseFunctionalItem(r, slot, expectedItemId, 0);
		}

		public static bool TryUseFunctionalItem(Player r, byte slot, ushort expectedItemId, byte useTarget)
		{
			return RunWithSingleUnlock(r, "TryUseFunctionalItem", delegate(out bool suppressUnlock)
			{
				return TryUseFunctionalItemCore(r, slot, expectedItemId, useTarget, out suppressUnlock);
			});
		}

		private static bool TryUseFunctionalItemCore(Player r, byte slot, ushort expectedItemId, byte useTarget, out bool suppressUnlock)
		{
			suppressUnlock = false;
			if (r == null || r.Inv == null || slot < 1 || slot > 50)
			{
				return false;
			}
			InvItem src = r.Inv[slot];
			if (src == null || src.ItemID == 0 || src.Ammt == 0)
			{
				return false;
			}
			if (expectedItemId > 0 && src.ItemID != expectedItemId)
			{
				return false;
			}
			ushort iid = src.ItemID;
			if (IsFunctionalItemId(iid) && RejectIfBusy(r, "[道具]"))
			{
				return true;
			}

			// 0. Stat Reset / Reallocation Scrolls (34089 遺忘捲軸, 34122 遺忘之卷, 34137 遺忘寵卷, 34139 回點寵卷, 34514 重置寵卷)
			if (iid == 34089 || iid == 34122 || iid == 34137 || iid == 34139 || iid == 34514)
			{
				return TryUseStatResetScrollCore(r, slot, useTarget, 0, 0, out suppressUnlock);
			}

			// 0b. Companion Enhancement Snacks (Type == 20: 27000..27022, 27025)
			ItemPriceInfo itemInfo = ItemDatLoader.Get(iid);
			if (IsCompanionSnackItem(iid, itemInfo))
			{
				ushort exNpcId = (itemInfo != null) ? itemInfo.ExclusiveNpcID : (ushort)0;
				PetData targetPet = FindCompanionPetForExclusiveNpc(r, exNpcId);
				if (targetPet == null)
				{
					if (exNpcId > 0)
					{
						NpcInfo reqNpc = NpcDatLoader.Get(exNpcId);
						string reqName = (reqNpc != null && !string.IsNullOrEmpty(reqNpc.Name)) ? reqNpc.Name : ("NPC #" + exNpcId);
						SendChatNotice(r, string.Format("[道具] 身上沒有對應的夥伴（需攜帶 {0}），無法使用 {1}！", reqName, ResolveItemName(iid)));
					}
					else
					{
						SendChatNotice(r, "[道具] 請先設定出戰夥伴！");
					}
					return true;
				}
				if (targetPet.SnackCount >= PetData.MaxCompanionSnackCount)
				{
					SendChatNotice(r, string.Format("[道具] {0} 已達專屬強化道具食用上限（{1}/{1}），無法再使用 {2}！",
						targetPet.Name, PetData.MaxCompanionSnackCount, ResolveItemName(iid)));
					return true;
				}
				if (r.Inv.RemoveItem(slot, 1, true) == null) { return true; }
				targetPet.SnackCount++;
				targetPet.Amity = (byte)Math.Min(100, (int)targetPet.Amity + 5);
				string mainStatName;
				if (targetPet.Int > targetPet.Str)
				{
					targetPet.Int = AddClampedUShort(targetPet.Int, 1);
					mainStatName = "INT";
				}
				else
				{
					targetPet.Str = AddClampedUShort(targetPet.Str, 1);
					mainStatName = "STR";
				}
				PetHelper.RecalcPetEquipBonuses(targetPet, global::System.cGlobal.ItemDatManager);
				targetPet.CurHP = targetPet.FullHP;
				targetPet.CurSP = targetPet.FullSP;
				if (r.MountedPetSlot == targetPet.Slot) r.RecalcMountedSaddleBonuses(true);
				r.SendPetAllStats(targetPet);
				r.SavePetsNow();
				SendChatNotice(r, string.Format("[道具] 餵食 {0}，{1} 好感度 +5（目前 {2}）且 {3} 永久 +1（已食用 {4}/{5}）！",
					ResolveItemName(iid), targetPet.Name, targetPet.Amity, mainStatName, targetPet.SnackCount, PetData.MaxCompanionSnackCount));
				if (Player.OnPlayerDirty != null && r.CharID > 0) Player.OnPlayerDirty(r.CharID, r);
				return true;
			}

			// 0b2. Tent Expansion & Customization Items (D1-05: 34133/34148 空間契約, 34022 帳篷調色盤, 34160 造型黏土)
			if (iid == 34133 || iid == 34148)
			{
				if (r.Tent == null)
				{
					SendChatNotice(r, "[小屋] 帳篷尚未就緒，無法使用空間契約！");
					return true;
				}
				if (r.Tent.Enlarged)
				{
					SendChatNotice(r, "[小屋] 帳篷二樓空間已擴建完成，無需重複使用空間契約！");
					return true;
				}
				if (r.Inv.RemoveItem(slot, 1, true) == null)
				{
					return true;
				}
				r.Tent.SetEnlarged(true);
				SendChatNotice(r, "[小屋] 使用 空間契約，成功開啟帳篷二樓擴建空間！");
				if (Player.OnPlayerDirty != null && r.CharID > 0) Player.OnPlayerDirty(r.CharID, r);
				return true;
			}
			if (iid == 34022)
			{
				if (r.Tent == null)
				{
					SendChatNotice(r, "[小屋] 帳篷尚未就緒，無法使用帳篷調色盤！");
					return true;
				}
				ushort[] floorPresets = new ushort[] { 1, 2, 3, 4, 5, 6 };
				ushort[] wallPresets = new ushort[] { 1, 2, 3, 4, 5, 6 };
				string[] paletteNames = new string[] { "原木清新", "海洋蔚藍", "櫻花粉紅", "森林翠綠", "星空靛紫", "暖陽金黃" };
				int curIdx = -1;
				for (int pi = 0; pi < floorPresets.Length; pi++)
				{
					if (r.Tent.FloorColor == floorPresets[pi] && r.Tent.WallColor == wallPresets[pi])
					{
						curIdx = pi;
						break;
					}
				}
				int nextIdx = (curIdx >= 0) ? ((curIdx + 1) % floorPresets.Length) : 1;
				if (r.Inv.RemoveItem(slot, 1, true) == null)
				{
					return true;
				}
				ushort nextFloor = floorPresets[nextIdx];
				ushort nextWall = wallPresets[nextIdx];
				r.Tent.SetFloorColor(nextFloor);
				r.Tent.SetWallColor(nextWall);
				SendChatNotice(r, string.Format("[小屋] 使用 帳篷調色盤，帳篷配色已切換為「{0}」（地板 #{1}／牆壁 #{2}）！",
					paletteNames[nextIdx], nextFloor, nextWall));
				if (Player.OnPlayerDirty != null && r.CharID > 0) Player.OnPlayerDirty(r.CharID, r);
				return true;
			}
			if (iid == 34160)
			{
				if (r.Tent == null)
				{
					SendChatNotice(r, "[小屋] 帳篷尚未就緒，無法使用造型黏土！");
					return true;
				}
				ushort[] tentTypes = new ushort[] { 36002, 36003, 36004, 36005, 36006 };
				string[] tentNames = new string[] { "經典帳篷", "豪華帳篷", "歐式小屋", "日式小屋", "魔幻小屋" };
				int curIdx = -1;
				for (int ti = 0; ti < tentTypes.Length; ti++)
				{
					if (r.Tent.TentType == tentTypes[ti])
					{
						curIdx = ti;
						break;
					}
				}
				int nextIdx = (curIdx >= 0) ? ((curIdx + 1) % tentTypes.Length) : 1;
				if (r.Inv.RemoveItem(slot, 1, true) == null)
				{
					return true;
				}
				ushort nextType = tentTypes[nextIdx];
				r.Tent.TentType = nextType;
				if (Tent.OnTentDirty != null && r.CharID > 0) { try { Tent.OnTentDirty(r.CharID, r.Tent); } catch { } }
				SendChatNotice(r, string.Format("[小屋] 使用 造型黏土，帳篷外觀已變更為「{0}」(#{1})，下次開啟帳篷時生效！",
					tentNames[nextIdx], nextType));
				if (Player.OnPlayerDirty != null && r.CharID > 0) Player.OnPlayerDirty(r.CharID, r);
				return true;
			}

			// 0b3. Transform Riceballs (D6-01: non-companion transform riceballs from 34201 變身福袋 & 變身飯糰)
			if (IsTransformRiceballItem(iid, itemInfo))
			{
				if (r.Inv.RemoveItem(slot, 1, true) == null)
				{
					return true;
				}
				int hpHeal = Math.Max(50, r.FullHP / 10);
				int spHeal = Math.Max(30, r.FullSP / 10);
				int prevHp = r.CurHP;
				int prevSp = r.CurSP;
				if (r.CurHP < r.FullHP)
				{
					r.CurHP = Math.Min(r.FullHP, r.CurHP + hpHeal);
				}
				if (r.CurSP < r.FullSP)
				{
					r.CurSP = Math.Min(r.FullSP, r.CurSP + spHeal);
				}
				if (r.CurHP != prevHp || r.CurSP != prevSp)
				{
					r.Send8_1(false);
				}
				ushort exNpcId = (itemInfo != null) ? itemInfo.ExclusiveNpcID : (ushort)0;
				if (exNpcId > 0)
				{
					r.SetTransformNpc(exNpcId, true);
				}
				SendChatNotice(r, (exNpcId > 0)
					? string.Format("[變身] 吃下 {0}，角色進入變身外觀狀態（回復少量 HP/SP，輸入 :解除變身 可隨時還原）！", ResolveItemName(iid))
					: string.Format("[變身] 吃下 {0}，角色進入變身外觀狀態（回復少量 HP/SP）！", ResolveItemName(iid)));
				if (Player.OnPlayerDirty != null && r.CharID > 0) Player.OnPlayerDirty(r.CharID, r);
				return true;
			}

			// 0c. Exclusive Companion Riceballs (34202..34227 with ExclusiveNpcID > 0, 34361, 34362, 34364)
			if (IsExclusivePetRiceballItem(iid, itemInfo))
			{
				ushort exNpcId = (itemInfo != null) ? itemInfo.ExclusiveNpcID : (ushort)0;
				PetData targetPet = FindCompanionPetForExclusiveNpc(r, exNpcId);
				if (targetPet == null)
				{
					if (exNpcId > 0)
					{
						NpcInfo reqNpc = NpcDatLoader.Get(exNpcId);
						string reqName = (reqNpc != null && !string.IsNullOrEmpty(reqNpc.Name)) ? reqNpc.Name : ("NPC #" + exNpcId);
						SendChatNotice(r, string.Format("[道具] 身上沒有對應的夥伴（需攜帶 {0}），無法使用 {1}！", reqName, ResolveItemName(iid)));
					}
					else
					{
						SendChatNotice(r, "[道具] 請先設定出戰夥伴！");
					}
					return true;
				}
				if (targetPet.Amity >= 100)
				{
					SendChatNotice(r, string.Format("[道具] {0} 的好感度已達上限 100！", targetPet.Name));
					return true;
				}
				if (r.Inv.RemoveItem(slot, 1, true) == null) { return true; }
				targetPet.Amity = (byte)Math.Min(100, (int)targetPet.Amity + 10);
				r.SendPetAllStats(targetPet);
				r.SavePetsNow();
				SendChatNotice(r, string.Format("[道具] 餵食 {0}，{1} 好感度提升至 {2}！", ResolveItemName(iid), targetPet.Name, targetPet.Amity));
				if (Player.OnPlayerDirty != null && r.CharID > 0) Player.OnPlayerDirty(r.CharID, r);
				return true;
			}

			// 1. EXP Capsules (% and fixed - player)
			int expPct = 0;
			switch (iid)
			{
				case 34136: case 34436: expPct = 1; break;
				case 34145: case 34439: expPct = 2; break;
				case 34086: case 34434: expPct = 3; break;
				case 34443: case 34444: expPct = 4; break;
				case 34061: case 34429: expPct = 5; break;
				case 34062: case 34430: expPct = 10; break;
				case 34063: case 34431: expPct = 15; break;
				case 34064: case 34432: expPct = 20; break;
				case 34065: case 34433: expPct = 25; break;
			}
			long fixedExp = 0L;
			bool playerCapLv99Unreborn = false;
			switch (iid)
			{
				case 34437: fixedExp = 50000L; playerCapLv99Unreborn = true; break;
				case 34503: fixedExp = 100000L; break;
				case 34605: fixedExp = 120000L; break;
				case 34419: fixedExp = 2600000L; playerCapLv99Unreborn = true; break;
				case 34453: fixedExp = 5000000L; break;
			}
			if (expPct > 0 || fixedExp > 0L)
			{
				if (r.Level >= Player.MaxLevel)
				{
					SendChatNotice(r, "[道具] 等級已達上限，無法使用經驗膠囊！");
					return true;
				}
				if (playerCapLv99Unreborn && (r.Reborn || r.Level > 99))
				{
					SendChatNotice(r, string.Format("[道具] {0} 限 99 等（含）以下未轉職角色使用！", ResolveItemName(iid)));
					return true;
				}
				if (r.Inv.RemoveItem(slot, 1, true) == null) { return true; }
				long gain;
				if (expPct > 0)
				{
					int maxExp = r.CalcMaxExp(BitConverter.GetBytes(r.Reborn)[0], r.Level);
					gain = Math.Max(1L, (long)maxExp * (long)expPct / 100L);
				}
				else
				{
					gain = fixedExp;
				}
				r.GainExpAndSync(gain);
				SendChatNotice(r, string.Format("[道具] 使用 {0}，獲得 {1} 經驗值！", ResolveItemName(iid), gain));
				if (Player.OnPlayerDirty != null && r.CharID > 0) Player.OnPlayerDirty(r.CharID, r);
				return true;
			}

			// 1b. Pet EXP Pills (% and fixed - 經驗藥丸)
			int petExpPct = 0;
			switch (iid)
			{
				case 34138: petExpPct = 1; break;  // 1%經驗藥丸
				case 34440: petExpPct = 2; break;  // 2%經驗藥丸
				case 34090: petExpPct = 3; break;  // 3%經驗藥丸
				case 34091: petExpPct = 5; break;  // 5%經驗藥丸
				case 34092: petExpPct = 10; break; // 10%經驗藥丸
				case 34093: petExpPct = 15; break; // 15%經驗藥丸
				case 34094: petExpPct = 20; break; // 20%經驗藥丸
				case 34095: petExpPct = 25; break; // 25%經驗藥丸
			}
			long petFixedExp = 0L;
			bool petCapLv99 = false;
			switch (iid)
			{
				case 34438: petFixedExp = 50000L; petCapLv99 = true; break;   // 5萬經驗藥丸 (限99等含以下)
				case 34504: petFixedExp = 100000L; break;                     // 10萬經驗藥丸
				case 34606: petFixedExp = 120000L; break;                     // 12萬經驗藥丸
				case 34420: petFixedExp = 2600000L; petCapLv99 = true; break; // 大經驗藥丸 (260萬, 限99等含以下)
				case 34454: petFixedExp = 5000000L; break;                    // 500萬經驗藥丸
			}
			if (petExpPct > 0 || petFixedExp > 0L)
			{
				PetData targetPet = (useTarget >= 1 && useTarget <= 4)
					? r.GetPet(useTarget)
					: ((r.ActivePetSlot >= 1 && r.ActivePetSlot <= 4) ? r.GetPet(r.ActivePetSlot) : null);
				if (targetPet == null || targetPet.NpcID == 0)
				{
					SendChatNotice(r, "[道具] 請對目標夥伴使用經驗藥丸，或先設定出戰夥伴！");
					return true;
				}
				if (targetPet.Level >= PetData.MaxLevel)
				{
					SendChatNotice(r, string.Format("[道具] {0} 等級已達上限，無法使用經驗藥丸！", targetPet.Name));
					return true;
				}
				if (petCapLv99 && targetPet.Level > 99)
				{
					SendChatNotice(r, string.Format("[道具] {0} 限 99 等（含）以下寵物使用！", ResolveItemName(iid)));
					return true;
				}
				if (r.Inv.RemoveItem(slot, 1, true) == null) { return true; }
				long petGain;
				if (petExpPct > 0)
				{
					long levelSpan = PetData.ExpForLevel(targetPet.Level + 1, targetPet.Reborn) - PetData.ExpForLevel(targetPet.Level, targetPet.Reborn);
					if (levelSpan < 1L) levelSpan = 1L;
					petGain = Math.Max(1L, levelSpan * (long)petExpPct / 100L);
				}
				else
				{
					petGain = petFixedExp;
				}
				byte prevPetLv = targetPet.Level;
				bool petLeveled = targetPet.GainExp(petGain);
				if (petLeveled && r.MountedPetSlot == targetPet.Slot) r.RecalcMountedSaddleBonuses(true);
				r.SendPetAllStats(targetPet);
				r.SavePetsNow();
				if (petLeveled && targetPet.Level > prevPetLv)
				{
					SendChatNotice(r, string.Format("[道具] 使用 {0}，{1} 獲得 {2} 經驗值並升至 Lv.{3}！",
						ResolveItemName(iid), targetPet.Name, petGain, targetPet.Level));
				}
				else
				{
					SendChatNotice(r, string.Format("[道具] 使用 {0}，{1} 獲得 {2} 經驗值！",
						ResolveItemName(iid), targetPet.Name, petGain));
				}
				if (Player.OnPlayerDirty != null && r.CharID > 0) Player.OnPlayerDirty(r.CharID, r);
				return true;
			}

			// 2. EXP Potions, Holy Waters & 菩薩卷/像
			double expMult = 0.0;
			int hours = 2;
			switch (iid)
			{
				case 34099: case 34124: expMult = 2.0; hours = 2; break; // 銅菩薩卷 / 銅菩薩像
				case 34100: expMult = 2.0; hours = 4; break; // 銀菩薩卷
				case 34101: expMult = 2.0; hours = 8; break; // 金菩薩卷
				case 34191: expMult = 2.0; hours = 8; break; // 金菩薩像
				case 34107: case 34140: expMult = 1.5; break; // 1.5倍經驗藥水 / 聖水
				case 34108: case 34146: expMult = 2.0; break; // 2倍經驗藥水 / 聖水
				case 34109: case 34147: expMult = 2.5; break; // 2.5倍經驗藥水 / 聖水
				case 34110: case 34131: expMult = 3.0; break; // 3倍經驗藥水 / 聖水
				case 34111: case 34185: expMult = 3.5; break; // 3.5倍經驗藥水 / 聖水
				case 34112: case 34143: expMult = 4.0; break; // 4倍經驗藥水 / 聖水
				case 34113: case 34186: expMult = 4.5; break; // 4.5倍經驗藥水 / 聖水
				case 34114: case 34144: expMult = 5.0; break; // 5倍經驗藥水 / 聖水
				case 34115: case 34187: expMult = 5.5; break; // 5.5倍經驗藥水 / 聖水
				case 34116: case 34188: expMult = 6.0; break; // 6倍經驗藥水 / 聖水
				case 34123: case 34189: expMult = 8.0; break; // 8倍經驗藥水 / 聖水
				case 34173: case 34190: expMult = 10.0; break; // 10倍經驗藥水 / 聖水
				case 34457: case 34461: expMult = 12.0; break; // 12倍經驗藥水 / 聖水
				case 34458: case 34462: expMult = 13.0; break; // 13倍經驗藥水 / 聖水
				case 34459: case 34463: expMult = 14.0; break; // 14倍經驗藥水 / 聖水
				case 34460: case 34464: expMult = 15.0; break; // 15倍經驗藥水 / 聖水
			}
			if (expMult > 1.0)
			{
				if (r.Inv.RemoveItem(slot, 1, true) == null) { return true; }
				r.ExpBoostMultiplier = expMult;
				r.ExpBoostUntil = DateTime.Now.AddHours(hours);
				SendChatNotice(r, string.Format("[道具] 使用 {0}，{1} 小時內戰鬥經驗值 {2} 倍！", ResolveItemName(iid), hours, expMult));
				if (Player.OnPlayerDirty != null && r.CharID > 0) Player.OnPlayerDirty(r.CharID, r);
				return true;
			}

			// 3. General Pet Amity Jellies & Riceballs
			int amityDelta = 0;
			switch (iid)
			{
				case 34096: case 34085: amityDelta = 2; break; // 微笑果凍 / 黑巧克力
				case 34014: case 34068: case 34069: case 34088: case 34097: case 34119: case 34126: amityDelta = 5; break; // 桃太郎飯糰/愛心便當/愛的花束/小小愛心花束/滿足果凍/點頭果凍/粉嫩果凍
				case 34070: case 34098: case 34120: amityDelta = 10; break; // 主人御飯糰/大滿足果凍/進階果凍
				case 34121: amityDelta = 20; break; // 超滿足果凍
			}
			if (amityDelta > 0)
			{
				PetData pet = (useTarget >= 1 && useTarget <= 4) ? r.GetPet(useTarget) : ((r.ActivePetSlot > 0) ? r.GetPet(r.ActivePetSlot) : null);
				if (pet == null || pet.NpcID == 0)
				{
					SendChatNotice(r, "[道具] 請先設定出戰夥伴！");
					return true;
				}
				if (pet.Amity >= 100)
				{
					SendChatNotice(r, string.Format("[道具] {0} 的好感度已達上限 100！", pet.Name));
					return true;
				}
				if (r.Inv.RemoveItem(slot, 1, true) == null) { return true; }
				pet.Amity = (byte)Math.Min(100, (int)pet.Amity + amityDelta);
				r.SendPetAllStats(pet);
				r.SavePetsNow();
				SendChatNotice(r, string.Format("[道具] 餵食 {0}，{1} 好感度提升至 {2}！", ResolveItemName(iid), pet.Name, pet.Amity));
				if (Player.OnPlayerDirty != null && r.CharID > 0) Player.OnPlayerDirty(r.CharID, r);
				return true;
			}

			// 4. Equipment, Pet Equipment & Vehicle Repair (34105 萬用接著劑, 34104 修復扳手)
			if (iid == 34105 || iid == 34104)
			{
				// Pre-scan targets before consuming item so failed RemoveItem cannot repair for free
				int needEquip = 0;
				int needPetEquip = 0;
				int needVehicle = 0;
				byte psStart = (useTarget >= 1 && useTarget <= 4) ? useTarget : (byte)1;
				byte psEnd = (useTarget >= 1 && useTarget <= 4) ? useTarget : (byte)4;
				if (useTarget < 1 || useTarget > 4)
				{
					for (byte e = 1; e <= 6; e++)
					{
						Equip eq = r[e];
						if (eq != null && eq.ItemID > 0 && eq.Damage > 0) needEquip++;
					}
					bool hasActiveFuelNeed = (r.ActiveVehicleId != 0 && r.VehicleFuelTicks > 0);
					bool matchedActiveSlot = false;
					for (byte s = 1; s <= 50; s++)
					{
						InvItem it = r.Inv[s];
						if (it == null || it.ItemID == 0) continue;
						bool isVehicle = (it.Type == eItemType.Vehicle ||
							(it.ItemID >= 48000 && it.ItemID <= 48999) ||
							VehicleHelper.ResolveVehicleId(it.ItemID) != 0);
						if (!isVehicle) continue;
						bool isActiveSlot = (r.ActiveVehicleId != 0 && r.ActiveVehicleSlot == s);
						if (it.Damage > 0 || (isActiveSlot && r.VehicleFuelTicks > 0))
						{
							needVehicle++;
							if (isActiveSlot) matchedActiveSlot = true;
						}
					}
					if (hasActiveFuelNeed && !matchedActiveSlot) needVehicle++;
				}
				for (byte ps = psStart; ps <= psEnd; ps++)
				{
					PetData pet = r.GetPet(ps);
					if (pet == null || pet.NpcID == 0 || pet.EquipIds == null || pet.EquipDamages == null) continue;
					int eqLen = Math.Min(PetData.EquipSlotCount, Math.Min(pet.EquipIds.Length, pet.EquipDamages.Length));
					for (int pe = 0; pe < eqLen; pe++)
					{
						if (pet.EquipIds[pe] > 0 && pet.EquipDamages[pe] > 0) needPetEquip++;
					}
				}
				if (needEquip == 0 && needPetEquip == 0 && needVehicle == 0)
				{
					SendChatNotice(r, "[道具] 目前身上與夥伴沒有損壞的裝備或載具需要修復！");
					return true;
				}
				if (r.Inv.RemoveItem(slot, 1, true) == null) { return true; }
				int repairedEquip = 0;
				int repairedPetEquip = 0;
				int repairedVehicle = 0;
				bool repairedActiveFuel = false;
				List<PetData> repairedPets = new List<PetData>();
				if (useTarget < 1 || useTarget > 4)
				{
					for (byte e = 1; e <= 6; e++)
					{
						Equip eq = r[e];
						if (eq != null && eq.ItemID > 0 && eq.Damage > 0)
						{
							eq.Damage = 0;
							repairedEquip++;
						}
					}
					for (byte s = 1; s <= 50; s++)
					{
						InvItem it = r.Inv[s];
						if (it == null || it.ItemID == 0) continue;
						bool isVehicle = (it.Type == eItemType.Vehicle ||
							(it.ItemID >= 48000 && it.ItemID <= 48999) ||
							VehicleHelper.ResolveVehicleId(it.ItemID) != 0);
						if (!isVehicle) continue;
						bool isActiveSlot = (r.ActiveVehicleId != 0 && r.ActiveVehicleSlot == s);
						if (it.Damage > 0 || (isActiveSlot && r.VehicleFuelTicks > 0))
						{
							it.Damage = 0;
							if (isActiveSlot)
							{
								r.ResetVehicleFuel();
								repairedActiveFuel = true;
							}
							r.SendVehicleDurabilityUpdate(s, 0u, 0);
							repairedVehicle++;
						}
					}
					if (!repairedActiveFuel && r.ActiveVehicleId != 0 && r.VehicleFuelTicks > 0)
					{
						r.ResetVehicleFuel();
						if (r.ActiveVehicleSlot >= 1 && r.ActiveVehicleSlot <= 50)
						{
							r.SendVehicleDurabilityUpdate(r.ActiveVehicleSlot, 0u, 0);
						}
						repairedVehicle++;
					}
				}
				for (byte ps = psStart; ps <= psEnd; ps++)
				{
					PetData pet = r.GetPet(ps);
					if (pet == null || pet.NpcID == 0 || pet.EquipIds == null || pet.EquipDamages == null) continue;
					bool petRepaired = false;
					int eqLen = Math.Min(PetData.EquipSlotCount, Math.Min(pet.EquipIds.Length, pet.EquipDamages.Length));
					for (int pe = 0; pe < eqLen; pe++)
					{
						if (pet.EquipIds[pe] > 0 && pet.EquipDamages[pe] > 0)
						{
							pet.EquipDamages[pe] = 0;
							repairedPetEquip++;
							petRepaired = true;
						}
					}
					if (petRepaired)
					{
						repairedPets.Add(pet);
					}
				}
				for (int pi = 0; pi < repairedPets.Count; pi++)
				{
					PetData pet = repairedPets[pi];
					PetHelper.RecalcPetEquipBonuses(pet, global::System.cGlobal.ItemDatManager);
					if (r.MountedPetSlot == pet.Slot) r.RecalcMountedSaddleBonuses(true);
					int eqLen = Math.Min(PetData.EquipSlotCount, pet.EquipIds.Length);
					for (int pe = 0; pe < eqLen; pe++)
					{
						if (pet.EquipIds[pe] > 0)
						{
							byte dmg = (pet.EquipDamages != null && pe < pet.EquipDamages.Length) ? pet.EquipDamages[pe] : (byte)0;
							byte forge = (pet.EquipForges != null && pe < pet.EquipForges.Length) ? pet.EquipForges[pe] : (byte)0;
							byte bombId = (pet.EquipBombIds != null && pe < pet.EquipBombIds.Length) ? pet.EquipBombIds[pe] : (byte)0;
							ushort socketId = (pet.EquipSockets != null && pe < pet.EquipSockets.Length) ? pet.EquipSockets[pe] : (ushort)0;
							ushort sewId = (pet.EquipSewIds != null && pe < pet.EquipSewIds.Length) ? pet.EquipSewIds[pe] : (ushort)0;
							r.SendPetEquipLogin(pet.Slot, pet.EquipIds[pe], dmg, forge, bombId, socketId, sewId);
						}
					}
					r.SendPetAllStats(pet);
				}
				if (repairedPets.Count > 0) r.SavePetsNow();
				if (repairedEquip > 0) SyncPlayerEquipState(r);
				r.Send8_1(false);
				SendChatNotice(r, string.Format("[道具] 使用 {0}，已修復主角裝備 {1} 件、夥伴裝備 {2} 件、載具 {3} 台！",
					ResolveItemName(iid), repairedEquip, repairedPetEquip, repairedVehicle));
				if (Player.OnPlayerDirty != null && r.CharID > 0) Player.OnPlayerDirty(r.CharID, r);
				return true;
			}

			// 5. HP/SP Potions, Canisters & Refills (16 items: 34330/34331, 34281..34286, 34335..34340, 34298/34299)
			// Scheme B: Full bottles (Charge == 0) stack up to 50; opening splits 1 bottle into an empty slot with Charge > 0.
			bool canIsSp;
			int canMaxCharge;
			if (TryGetCanisterSpec(iid, out canIsSp, out canMaxCharge))
			{
				PetData targetPet = null;
				int curVal = 0;
				int fullVal = 0;
				if (useTarget >= 1 && useTarget <= 4)
				{
					targetPet = r.GetPet(useTarget);
					if (targetPet == null || targetPet.NpcID == 0)
					{
						SendChatNotice(r, "[道具] 找不到指定的夥伴！");
						return true;
					}
					curVal = canIsSp ? targetPet.CurSP : targetPet.CurHP;
					fullVal = canIsSp ? targetPet.FullSP : targetPet.FullHP;
					if (curVal >= fullVal)
					{
						SendChatNotice(r, string.Format("[道具] {0} 的{1}已滿！", targetPet.Name, canIsSp ? "魔力值" : "生命值"));
						return true;
					}
				}
				else
				{
					curVal = canIsSp ? r.CurSP : r.CurHP;
					fullVal = canIsSp ? r.FullSP : r.FullHP;
					if (curVal >= fullVal)
					{
						SendChatNotice(r, string.Format("[道具] {0}已滿！", canIsSp ? "魔力值" : "生命值"));
						return true;
					}
				}

				InvItem srcCan = (r.Inv != null && slot >= 1 && slot <= 50) ? r.Inv[slot] : null;
				if (srcCan == null || srcCan.ItemID != iid || srcCan.Ammt == 0)
				{
					return true;
				}

				// If targeted slot is an unopened bottle/stack, reuse an existing opened canister
				// with the lowest positive remaining charge instead of opening a new one.
				if (srcCan.Charge == 0 && r.Inv != null)
				{
					byte bestOpenedSlot = 0;
					int bestOpenedCharge = int.MaxValue;
					for (byte s = 1; s <= 50; s++)
					{
						InvItem cand = r.Inv[s];
						if (cand != null && cand.ItemID == iid && cand.Ammt == 1 && cand.Charge > 0 && cand.Charge < bestOpenedCharge)
						{
							bestOpenedCharge = cand.Charge;
							bestOpenedSlot = s;
						}
					}
					if (bestOpenedSlot != 0)
					{
						slot = bestOpenedSlot;
						srcCan = r.Inv[bestOpenedSlot];
					}
				}

				int needed = fullVal - curVal;
				bool isOpened = srcCan.Charge > 0;
				int availableCharge = isOpened ? srcCan.Charge : canMaxCharge;
				int actualUsed = Math.Min(needed, availableCharge);
				int remainingCharge = availableCharge - actualUsed;
				byte activeCanSlot = slot;

				if (isOpened)
				{
					if (remainingCharge <= 0)
					{
						if (r.Inv.RemoveItem(slot, 1, true) == null)
						{
							return true;
						}
					}
					else
					{
						srcCan.Charge = remainingCharge;
					}
				}
				else
				{
					if (remainingCharge <= 0)
					{
						if (r.Inv.RemoveItem(slot, 1, true) == null)
						{
							return true;
						}
					}
					else if (srcCan.Ammt == 1)
					{
						srcCan.Charge = remainingCharge;
					}
					else
					{
						byte freeSlot = r.Inv.FindFirstEmptySlot();
						if (freeSlot == 0)
						{
							SendChatNotice(r, "[道具] 背包已滿，無法開封新藥水瓶，請先騰出一格空間！");
							return true;
						}
						InvItem splitBottle = r.Inv.RemoveItem(slot, 1, false);
						if (splitBottle == null)
						{
							return true;
						}
						splitBottle.Ammt = 1;
						splitBottle.Charge = remainingCharge;
						if (r.Inv.AddItem(splitBottle, freeSlot, false) <= 0)
						{
							splitBottle.Charge = 0;
							r.Inv.AddItem(splitBottle, slot, false);
							SendChatNotice(r, "[道具] 背包已滿，無法開封新藥水瓶，請先騰出一格空間！");
							return true;
						}
						// Emit native AC 23,10 (split/move 1 from stack slot to freeSlot) so client immediately shows 2 distinct slots
						SendPacket splitMovePkt = new SendPacket(17652);
						splitMovePkt.Pack8(23);
						splitMovePkt.Pack8(10);
						splitMovePkt.Pack8(slot);
						splitMovePkt.Pack8(1);
						splitMovePkt.Pack8(freeSlot);
						r.Send(splitMovePkt);
						activeCanSlot = freeSlot;
					}
				}

				if (targetPet != null)
				{
					if (canIsSp)
					{
						targetPet.CurSP = Math.Min(targetPet.FullSP, targetPet.CurSP + actualUsed);
						r.SendPetStat(targetPet.Slot, 26, targetPet.CurSP, 0);
					}
					else
					{
						targetPet.CurHP = Math.Min(targetPet.FullHP, targetPet.CurHP + actualUsed);
						r.SendPetStat(targetPet.Slot, 25, targetPet.CurHP, 0);
					}
					r.SavePetsNow();
				}
				else
				{
					if (canIsSp)
					{
						r.CurSP = Math.Min(r.FullSP, r.CurSP + actualUsed);
					}
					else
					{
						r.CurHP = Math.Min(r.FullHP, r.CurHP + actualUsed);
					}
					r.Send8_1(false);
				}

				if (iid == 34298 || iid == 34299)
				{
					byte refillSub = (iid == 34298) ? (byte)3 : (byte)4;
					uint refillSyncVal = (uint)Math.Max(0, remainingCharge);
					if (remainingCharge <= 0 && r.Inv != null)
					{
						for (byte bs = 1; bs <= 50; bs++)
						{
							InvItem otherRefill = r.Inv[bs];
							if (otherRefill != null && otherRefill.ItemID == iid && otherRefill.Ammt > 0)
							{
								refillSyncVal = (uint)(otherRefill.Charge > 0 ? otherRefill.Charge : canMaxCharge);
								break;
							}
						}
					}
					r.Send(Tools.FromFormat("bbbbd", 23, 208, 2, refillSub, refillSyncVal));
				}
				else if (remainingCharge > 0)
				{
					uint usedAmount = (uint)Math.Max(0, canMaxCharge - remainingCharge);
					r.Send(Tools.FromFormat("bbbbd", 23, 208, 3, activeCanSlot, usedAmount));
				}

				string statLabel = canIsSp ? "SP" : "HP";
				string itemName = ResolveItemName(iid);
				if (remainingCharge > 0)
				{
					if (targetPet != null)
					{
						SendChatNotice(r, string.Format(global::System.Globalization.CultureInfo.InvariantCulture,
							"[道具] 使用 {0} 為 {1} 回復 {2:N0} {3}（剩餘容量：{4:N0} / {5:N0}）",
							itemName, targetPet.Name, actualUsed, statLabel, remainingCharge, canMaxCharge));
					}
					else
					{
						SendChatNotice(r, string.Format(global::System.Globalization.CultureInfo.InvariantCulture,
							"[道具] 使用 {0} 回復 {1:N0} {2}（剩餘容量：{3:N0} / {4:N0}）",
							itemName, actualUsed, statLabel, remainingCharge, canMaxCharge));
					}
				}
				else
				{
					if (targetPet != null)
					{
						SendChatNotice(r, string.Format(global::System.Globalization.CultureInfo.InvariantCulture,
							"[道具] 使用 {0} 為 {1} 回復 {2:N0} {3}（藥水瓶已用盡）",
							itemName, targetPet.Name, actualUsed, statLabel));
					}
					else
					{
						SendChatNotice(r, string.Format(global::System.Globalization.CultureInfo.InvariantCulture,
							"[道具] 使用 {0} 回復 {1:N0} {2}（藥水瓶已用盡）",
							itemName, actualUsed, statLabel));
					}
				}
				if (Player.OnPlayerDirty != null && r.CharID > 0) Player.OnPlayerDirty(r.CharID, r);
				return true;
			}

			// 6. 練功島招待卷 (34181) & 練功島試用卷 (34258)
			if (iid == 34181 || iid == 34258)
			{
				if (r.Inv.RemoveItem(slot, 1, true) == null) { return true; }
				if (r.CurMap != null)
				{
					AC23._lastTeleport[r.CharID] = DateTime.Now;
					WarpData warpData = new WarpData();
					warpData.DstMap = 13050;
					warpData.DstX_Axis = 1945;
					warpData.DstY_Axis = 958;
					try { r.CurMap.Teleport(TeleportType.CmD, r, 0, warpData); } catch { }
				}
				SendChatNotice(r, string.Format("[傳送] 使用 {0}，已傳送至 練功中央島！", ResolveItemName(iid)));
				if (Player.OnPlayerDirty != null && r.CharID > 0) Player.OnPlayerDirty(r.CharID, r);
				return true;
			}

			// 6a2. 神奇竹蜻蜓 (34332) — 1-use teleport back to town (12000)
			if (iid == 34332)
			{
				if (r.Inv.RemoveItem(slot, 1, true) == null) { return true; }
				SafeTeleportTo(r, 12000, 1634, 1526);
				SendChatNotice(r, "[傳送] 使用 神奇竹蜻蜓，已返回主城！");
				if (Player.OnPlayerDirty != null && r.CharID > 0) Player.OnPlayerDirty(r.CharID, r);
				return true;
			}

			// 6b. 和平拉麵 (34073) & 海鮮和平拉麵 (34024) — 1 min no-random-encounter buff (official parity)
			if (iid == 34073 || iid == 34024)
			{
				if (r.Inv.RemoveItem(slot, 1, true) == null) { return true; }
				DateTime nowUtc = DateTime.UtcNow;
				DateTime baseUtc = (r.PeaceRamenUntilUtc > nowUtc) ? r.PeaceRamenUntilUtc : nowUtc;
				r.PeaceRamenUntilUtc = baseUtc.AddMinutes(1);
				int remMins = (int)Math.Ceiling((r.PeaceRamenUntilUtc - nowUtc).TotalMinutes);
				SendChatNotice(r, string.Format("[道具] 使用 {0}，{1} 分鐘內不會隨機遇怪！", ResolveItemName(iid), remMins));
				if (Player.OnPlayerDirty != null && r.CharID > 0) Player.OnPlayerDirty(r.CharID, r);
				return true;
			}

			// 6c. 逃生按鈕 (34164) — 125 uses via src.Damage, non-battle safe teleport back to town (12000)
			if (iid == 34164)
			{
				if (src.Damage + 1 >= 125)
				{
					if (r.Inv.RemoveItem(slot, 1, true) == null) { return true; }
				}
				else
				{
					src.Damage++;
					r.Inv.SendSlotRefresh(slot);
				}
				SafeTeleportTo(r, 12000, 1634, 1526);
				SendChatNotice(r, "[傳送] 使用 逃生按鈕，已安全返回主城！");
				if (Player.OnPlayerDirty != null && r.CharID > 0) Player.OnPlayerDirty(r.CharID, r);
				return true;
			}

			// 6d. 記憶晶片 (37257) & 衛星定位器 (34006)
			if (iid == 37257)
			{
				if (r.CurMap == null || r.CurMap.Type == MapType.Tent || r.CurMap.MapID == 0 || r.CurMap.MapID > ushort.MaxValue)
				{
					SendChatNotice(r, "[定位] 無法在此地點使用記憶晶片紀錄座標！");
					return true;
				}
				if (r.Inv.RemoveItem(slot, 1, true) == null) { return true; }
				r.SavedWarpMapId = (ushort)r.CurMap.MapID;
				r.SavedWarpX = r.CurX;
				r.SavedWarpY = r.CurY;
				SendChatNotice(r, string.Format("[定位] 已使用 記憶晶片 紀錄座標（地圖 {0}，{1}, {2}）！",
					r.SavedWarpMapId, r.SavedWarpX, r.SavedWarpY));
				if (Player.OnPlayerDirty != null && r.CharID > 0) Player.OnPlayerDirty(r.CharID, r);
				return true;
			}
			if (iid == 34006)
			{
				if (r.SavedWarpMapId == 0)
				{
					SendChatNotice(r, "[定位] 請先使用記憶晶片紀錄座標！");
					return true;
				}
				if (r.Inv.RemoveItem(slot, 1, true) == null) { return true; }
				SafeTeleportTo(r, r.SavedWarpMapId, r.SavedWarpX, r.SavedWarpY);
				SendChatNotice(r, string.Format("[定位] 使用 衛星定位器，已傳送至紀錄點（地圖 {0}，{1}, {2}）！",
					r.SavedWarpMapId, r.SavedWarpX, r.SavedWarpY));
				if (Player.OnPlayerDirty != null && r.CharID > 0) Player.OnPlayerDirty(r.CharID, r);
				return true;
			}

			// 6e. Battle-only throwable items (33052/33053/33054/33055) — do not consume outside battle
			if (iid == 33052 || iid == 33053 || iid == 33054 || iid == 33055)
			{
				SendChatNotice(r, string.Format("[道具] {0} 僅限於戰鬥中使用！", ResolveItemName(iid)));
				return true;
			}

			// 6f. 延時鐘 (34166) — battle-only round time extension (do not consume outside battle)
			if (iid == 34166)
			{
				SendChatNotice(r, "[道具] 請在戰鬥中使用延時鐘！");
				return true;
			}

			// 6f2. 勝利金牌 (34165) — battle-only instant victory (do not consume outside battle)
			if (iid == 34165)
			{
				SendChatNotice(r, "[道具] 勝利金牌 僅限於戰鬥中使用！");
				return true;
			}

			// 6g. 時光斗篷 (34168) — 5 uses via src.Damage; completes active tent crafting queue
			if (iid == 34168)
			{
				int queueCount = GetTentCraftingQueue(r.CharID);
				if (queueCount <= 0)
				{
					SendChatNotice(r, "[帳篷] 目前沒有進行中的帳篷製作！");
					return true;
				}
				int usedCount = src.Damage + 1;
				if (usedCount >= 5)
				{
					if (r.Inv.RemoveItem(slot, 1, true) == null) { return true; }
				}
				else
				{
					src.Damage++;
					r.Inv.SendSlotRefresh(slot);
				}
				SetTentCraftingQueue(r.CharID, 0);
				SendChatNotice(r, string.Format("[帳篷] 使用 {0}，已立即完成 {1} 項進行中的帳篷製作（已使用 {2}/5 次）！",
					ResolveItemName(iid), queueCount, usedCount));
				if (Player.OnPlayerDirty != null && r.CharID > 0) Player.OnPlayerDirty(r.CharID, r);
				return true;
			}

			// 6h. 經驗碼錶 (34180) — 25 uses via src.Damage; pause/resume EXP boost countdown
			if (iid == 34180)
			{
				PausedExpBoostState paused;
				if (r.CharID > 0 && _pausedExpBoost.TryGetValue(r.CharID, out paused) && paused != null && paused.RemainingSeconds > 0.0)
				{
					int usedCount = src.Damage + 1;
					if (usedCount >= 25)
					{
						if (r.Inv.RemoveItem(slot, 1, true) == null) { return true; }
					}
					else
					{
						src.Damage++;
						r.Inv.SendSlotRefresh(slot);
					}
					PausedExpBoostState removedState;
					_pausedExpBoost.TryRemove(r.CharID, out removedState);
					RemoveCharState(r.CharID, StateKeyPausedExpBoost);
					r.ExpBoostMultiplier = paused.Multiplier;
					r.ExpBoostUntil = DateTime.Now.AddSeconds(paused.RemainingSeconds);
					SendChatNotice(r, string.Format("[經驗碼錶] 已恢復 {0} 倍經驗加倍計時（剩餘約 {1} 分鐘，已使用 {2}/25 次）！",
						paused.Multiplier, (int)Math.Ceiling(paused.RemainingSeconds / 60.0), usedCount));
					if (Player.OnPlayerDirty != null && r.CharID > 0) Player.OnPlayerDirty(r.CharID, r);
					return true;
				}
				if (r.ExpBoostMultiplier > 1.0 && r.ExpBoostUntil > DateTime.Now)
				{
					double remSec = (r.ExpBoostUntil - DateTime.Now).TotalSeconds;
					PausedExpBoostState st = new PausedExpBoostState();
					st.Multiplier = r.ExpBoostMultiplier;
					st.RemainingSeconds = remSec;
					if (r.CharID > 0)
					{
						_pausedExpBoost[r.CharID] = st;
						PersistCharState(r.CharID, StateKeyPausedExpBoost,
							string.Format(global::System.Globalization.CultureInfo.InvariantCulture, "{0:R}|{1:R}", st.Multiplier, st.RemainingSeconds));
					}
					r.ExpBoostMultiplier = 1.0;
					r.ExpBoostUntil = DateTime.MinValue;
					SendChatNotice(r, string.Format("[經驗碼錶] 已暫停 {0} 倍經驗加倍計時（保留 {1} 秒），再次使用即可恢復計時！",
						st.Multiplier, (int)Math.Ceiling(remSec)));
					if (Player.OnPlayerDirty != null && r.CharID > 0) Player.OnPlayerDirty(r.CharID, r);
					return true;
				}
				SendChatNotice(r, "[經驗碼錶] 目前沒有生效或暫停中的經驗加倍效果！");
				return true;
			}

			// 6i. A-02 商城 7 項補齊: 34194 包裝盒, 34196 離婚印章, 34233 愛情花束, 25604 快遞噴射器, 34175..34177 女僕裝
			if (iid == 34194)
			{
				// Unpack existing sealed gift first so a second use never silently overwrites sealed equipment
				PackagedGiftState storedGift;
				if (r.CharID > 0 && _packagedGifts.TryGetValue(r.CharID, out storedGift) && storedGift != null && storedGift.ItemID > 0)
				{
					InvItem unpacked = BuildInvItemFromState(storedGift.ItemID, storedGift.Damage, storedGift.Forge,
						storedGift.BombID, storedGift.SocketID, storedGift.SewID, storedGift.Charge);
					List<InvItem> unpackCheck = new List<InvItem>(1);
					unpackCheck.Add(unpacked);
					if (!r.Inv.CanAddItems(unpackCheck))
					{
						SendChatNotice(r, "[包裝盒] 背包空間不足，無法拆開已封裝的禮物！");
						return true;
					}
					PackagedGiftState removedGift;
					_packagedGifts.TryRemove(r.CharID, out removedGift);
					if (r.Inv.AddItem(unpacked, 0, true) <= 0)
					{
						_packagedGifts[r.CharID] = storedGift;
						SendChatNotice(r, "[包裝盒] 背包空間不足，無法拆開已封裝的禮物！");
						return true;
					}
					RemoveCharState(r.CharID, StateKeyPackagedGift);
					SendChatNotice(r, string.Format("[包裝盒] 已拆開包裝並取回 {0}！", ResolveItemName(storedGift.ItemID)));
					if (Player.OnPlayerDirty != null && r.CharID > 0) Player.OnPlayerDirty(r.CharID, r);
					return true;
				}
				byte packSlot = 0;
				for (byte s = 1; s <= 50; s++)
				{
					if (s == slot) continue;
					InvItem cand = r.Inv[s];
					if (IsWearableEquipment(cand))
					{
						packSlot = s;
						break;
					}
				}
				if (packSlot == 0)
				{
					SendChatNotice(r, "[包裝盒] 背包中沒有可包裝的裝備道具！");
					return true;
				}
				InvItem removedEquip = r.Inv.RemoveItem(packSlot, 1, true);
				if (removedEquip == null || removedEquip.ItemID == 0) { return true; }
				if (r.Inv.RemoveItem(slot, 1, true) == null)
				{
					r.Inv.AddItem(removedEquip, packSlot, true);
					return true;
				}
				PackagedGiftState giftState = new PackagedGiftState();
				giftState.ItemID = removedEquip.ItemID;
				giftState.Damage = removedEquip.Damage;
				giftState.Forge = removedEquip.Forge;
				giftState.BombID = removedEquip.BombID;
				giftState.SocketID = removedEquip.SocketID;
				giftState.SewID = removedEquip.SewID;
				giftState.Charge = removedEquip.Charge;
				if (r.CharID > 0)
				{
					_packagedGifts[r.CharID] = giftState;
					PersistCharState(r.CharID, StateKeyPackagedGift, SerializePackagedGift(giftState));
				}
				SendChatNotice(r, string.Format("[包裝盒] 已將 {0} 封裝為精美禮盒！", ResolveItemName(giftState.ItemID)));
				if (Player.OnPlayerDirty != null && r.CharID > 0) Player.OnPlayerDirty(r.CharID, r);
				return true;
			}
			if (iid == 34196)
			{
				if (r.GetQuestFlag(MarriageQuestFlagId) == 0)
				{
					SendChatNotice(r, "[婚姻] 您目前尚未結婚，無法使用離婚印章！");
					return true;
				}
				if (r.Inv.RemoveItem(slot, 1, true) == null) { return true; }
				r.SetQuestFlag(MarriageQuestFlagId, 0);
				SendChatNotice(r, "[婚姻] 已使用 離婚印章 解除婚姻狀態！");
				if (Player.OnPlayerDirty != null && r.CharID > 0) Player.OnPlayerDirty(r.CharID, r);
				return true;
			}
			if (iid == 34233)
			{
				if (r.Inv.RemoveItem(slot, 1, true) == null) { return true; }
				PetData activePet = (r.ActivePetSlot >= 1 && r.ActivePetSlot <= 4) ? r.GetPet(r.ActivePetSlot) : null;
				if (activePet != null && activePet.NpcID > 0)
				{
					activePet.Amity = (byte)Math.Min(100, (int)activePet.Amity + 5);
					r.SendPetAllStats(activePet);
					r.SavePetsNow();
					SendChatNotice(r, string.Format("[愛情花束] 浪漫花語傳遞！出戰夥伴 {0} 好感度 +5（目前 {1}）！", activePet.Name, activePet.Amity));
				}
				else
				{
					SendChatNotice(r, "[愛情花束] 獻上浪漫祝福，願愛與好運常伴左右！");
				}
				if (Player.OnPlayerDirty != null && r.CharID > 0) Player.OnPlayerDirty(r.CharID, r);
				return true;
			}
			if (iid == 25604)
			{
				if (r.Inv.RemoveItem(slot, 1, true) == null) { return true; }
				if (r.SavedWarpMapId > 0)
				{
					SafeTeleportTo(r, r.SavedWarpMapId, r.SavedWarpX, r.SavedWarpY);
					SendChatNotice(r, string.Format("[快遞噴射器] 已高速傳送至紀錄點（地圖 {0}）！", r.SavedWarpMapId));
				}
				else
				{
					SafeTeleportTo(r, 12000, 1634, 1526);
					SendChatNotice(r, "[快遞噴射器] 已啟動高速噴射返回主城！");
				}
				if (Player.OnPlayerDirty != null && r.CharID > 0) Player.OnPlayerDirty(r.CharID, r);
				return true;
			}
			if (iid == 34175 || iid == 34176 || iid == 34177)
			{
				if (r.Inv.RemoveItem(slot, 1, true) == null) { return true; }
				if (r.CharID > 0)
				{
					_activeMaidCostumes[r.CharID] = iid;
					PersistCharState(r.CharID, StateKeyMaidCostume, iid.ToString(global::System.Globalization.CultureInfo.InvariantCulture));
				}
				SendChatNotice(r, string.Format("[女僕換裝] 已套用 {0} 造型！", ResolveItemName(iid)));
				if (Player.OnPlayerDirty != null && r.CharID > 0) Player.OnPlayerDirty(r.CharID, r);
				return true;
			}

			// 6j. A-04 獎池道具補齊: 34270 空間膠囊, 30334 紫金寶箱鑰匙, 34029 夢守丸, 34026 夢守丹
			if (iid == 34270)
			{
				StoredCapsuleVehicleState storedVeh;
				if (r.CharID > 0 && _storedCapsuleVehicles.TryGetValue(r.CharID, out storedVeh) && storedVeh != null && storedVeh.ItemID > 0)
				{
					InvItem relVeh = BuildInvItemFromState(storedVeh.ItemID, storedVeh.Damage, 0, 0, 0, 0, 0);
					List<InvItem> relCheck = new List<InvItem>(1);
					relCheck.Add(relVeh);
					if (!r.Inv.CanAddItems(relCheck))
					{
						SendChatNotice(r, "[空間膠囊] 背包空間不足，無法釋放已收納的載具！");
						return true;
					}
					StoredCapsuleVehicleState removedVeh;
					_storedCapsuleVehicles.TryRemove(r.CharID, out removedVeh);
					if (r.Inv.AddItem(relVeh, 0, true) <= 0)
					{
						_storedCapsuleVehicles[r.CharID] = storedVeh;
						SendChatNotice(r, "[空間膠囊] 背包空間不足，無法釋放已收納的載具！");
						return true;
					}
					RemoveCharState(r.CharID, StateKeyCapsuleVehicle);
					SendChatNotice(r, string.Format("[空間膠囊] 已從空間膠囊釋放載具 {0}！", ResolveItemName(storedVeh.ItemID)));
					if (Player.OnPlayerDirty != null && r.CharID > 0) Player.OnPlayerDirty(r.CharID, r);
					return true;
				}
				byte vehSlot = 0;
				for (byte s = 1; s <= 50; s++)
				{
					if (s == slot) continue;
					InvItem cand = r.Inv[s];
					if (cand == null || cand.ItemID == 0 || cand.Ammt == 0) continue;
					bool isVehicle = (cand.Type == eItemType.Vehicle ||
						(cand.ItemID >= 48000 && cand.ItemID <= 48999) ||
						VehicleHelper.ResolveVehicleId(cand.ItemID) != 0);
					if (!isVehicle) continue;
					if (r.ActiveVehicleId != 0 && r.ActiveVehicleSlot == s) continue;
					vehSlot = s;
					break;
				}
				if (vehSlot == 0)
				{
					SendChatNotice(r, "[空間膠囊] 背包中沒有可收納的閒置載具！");
					return true;
				}
				if (r.Inv.RemoveItem(slot, 1, true) == null) { return true; }
				InvItem removedVehItem = r.Inv.RemoveItem(vehSlot, 1, true);
				if (removedVehItem == null || removedVehItem.ItemID == 0)
				{
					r.Inv.AddItem(34270, 1);
					return true;
				}
				StoredCapsuleVehicleState vehState = new StoredCapsuleVehicleState();
				vehState.ItemID = removedVehItem.ItemID;
				vehState.Damage = removedVehItem.Damage;
				if (r.CharID > 0)
				{
					_storedCapsuleVehicles[r.CharID] = vehState;
					PersistCharState(r.CharID, StateKeyCapsuleVehicle, SerializeCapsuleVehicle(vehState));
				}
				SendChatNotice(r, string.Format("[空間膠囊] 已將載具 {0} 收納至空間膠囊！", ResolveItemName(vehState.ItemID)));
				if (Player.OnPlayerDirty != null && r.CharID > 0) Player.OnPlayerDirty(r.CharID, r);
				return true;
			}
			if (iid == 30334)
			{
				ushort[] vaultPool = new ushort[] { 30101, 34146, 34101, 34269, 33040, 33041, 33042, 33043 };
				ushort prizeId = PickValidItem(vaultPool);
				if (prizeId == 0) prizeId = 34146;
				List<KeyValuePair<ushort, int>> keyBatch = new List<KeyValuePair<ushort, int>>(1);
				keyBatch.Add(new KeyValuePair<ushort, int>(prizeId, 1));
				if (!r.Inv.CanAddBatch(keyBatch))
				{
					SendChatNotice(r, "[紫金寶箱] 背包空間不足，無法開啟紫金寶箱！");
					return true;
				}
				if (r.Inv.RemoveItem(slot, 1, true) == null) { return true; }
				if (r.Inv.AddItem(prizeId, 1) <= 0)
				{
					r.Inv.AddItem(30334, 1);
					SendChatNotice(r, "[紫金寶箱] 背包空間不足，無法開啟紫金寶箱！");
					return true;
				}
				SendChatNotice(r, string.Format("[紫金寶箱] 使用 紫金寶箱鑰匙，獲得 {0}！", ResolveItemName(prizeId)));
				if (Player.OnPlayerDirty != null && r.CharID > 0) Player.OnPlayerDirty(r.CharID, r);
				return true;
			}
			if (iid == 34029 || iid == 34026)
			{
				if (r.Inv.RemoveItem(slot, 1, true) == null) { return true; }
				DateTime nowUtc = DateTime.UtcNow;
				DateTime curUntil;
				DateTime baseUtc = (r.CharID > 0 && _dreamGuardUntilUtc.TryGetValue(r.CharID, out curUntil) && curUntil > nowUtc) ? curUntil : nowUtc;
				DateTime nextUntil = baseUtc.AddHours(3);
				if (r.CharID > 0)
				{
					_dreamGuardUntilUtc[r.CharID] = nextUntil;
					PersistCharState(r.CharID, StateKeyDreamGuard, nextUntil.Ticks.ToString(global::System.Globalization.CultureInfo.InvariantCulture));
				}
				SendChatNotice(r, string.Format("[守護] 使用 {0}，3 小時內戰鬥死亡免扣經驗與夥伴好感度！", ResolveItemName(iid)));
				if (Player.OnPlayerDirty != null && r.CharID > 0) Player.OnPlayerDirty(r.CharID, r);
				return true;
			}

			// 6k. A-13 幸運草 (34103 五葉 6h / 34125 翠綠 2h) & 能力提升丸 (34445..34450)
			if (iid == 34103 || iid == 34125)
			{
				if (r.Inv.RemoveItem(slot, 1, true) == null) { return true; }
				int cloverHours = (iid == 34103) ? 6 : 2;
				DateTime nowUtc = DateTime.UtcNow;
				DateTime curUntil;
				DateTime baseUtc = (r.CharID > 0 && _cloverDropUntilUtc.TryGetValue(r.CharID, out curUntil) && curUntil > nowUtc) ? curUntil : nowUtc;
				DateTime nextUntil = baseUtc.AddHours(cloverHours);
				if (r.CharID > 0)
				{
					_cloverDropUntilUtc[r.CharID] = nextUntil;
					PersistCharState(r.CharID, StateKeyCloverDrop, nextUntil.Ticks.ToString(global::System.Globalization.CultureInfo.InvariantCulture));
				}
				SendChatNotice(r, string.Format("[幸運草] 使用 {0}，{1} 小時內戰鬥掉寶率提升為 2 倍！", ResolveItemName(iid), cloverHours));
				if (Player.OnPlayerDirty != null && r.CharID > 0) Player.OnPlayerDirty(r.CharID, r);
				return true;
			}
			if (iid >= 34445 && iid <= 34450)
			{
				byte[] statIds = new byte[5] { 28, 29, 27, 33, 30 };
				string[] statLabels = new string[5] { "STR(ATK)", "CON(DEF)", "INT(MAT)", "WIS(MDF)", "AGI(SPD)" };
				ushort[] baseVals = new ushort[5];
				List<long[]> stats = r.Stat_toSave;
				for (int i = 0; i < stats.Count; i++)
				{
					long sid = stats[i][0];
					long val = stats[i][1];
					ushort uval = (val < 0L) ? (ushort)0 : ((val > 65535L) ? (ushort)65535 : (ushort)val);
					for (int j = 0; j < statIds.Length; j++)
					{
						if (sid == statIds[j]) { baseVals[j] = uval; break; }
					}
				}
				int targetIdx = -1;
				if (iid == 34450)
				{
					List<int> eligible = new List<int>(5);
					for (int i = 0; i < 5; i++)
					{
						if (baseVals[i] < 200) eligible.Add(i);
					}
					if (eligible.Count > 0)
					{
						lock (_rngLock) { targetIdx = eligible[_rng.Next(eligible.Count)]; }
					}
				}
				else
				{
					int fixedIdx = (int)(iid - 34445);
					if (fixedIdx >= 0 && fixedIdx < 5 && baseVals[fixedIdx] < 200)
					{
						targetIdx = fixedIdx;
					}
				}
				if (targetIdx < 0)
				{
					SendChatNotice(r, "[能力提升] 對應基礎屬性已達 200 上限，無法再提升！");
					return true;
				}
				if (r.Inv.RemoveItem(slot, 1, true) == null) { return true; }
				ushort nextVal = (ushort)(baseVals[targetIdx] + 1);
				r.SetBaseStat(statIds[targetIdx], nextVal);
				r.Send8_1(false);
				SendChatNotice(r, string.Format("[能力提升] 使用 {0}，{1} 永久 +1（目前基礎 {2}）！",
					ResolveItemName(iid), statLabels[targetIdx], nextVal));
				if (Player.OnPlayerDirty != null && r.CharID > 0) Player.OnPlayerDirty(r.CharID, r);
				return true;
			}

			// 6f. Core crafting & equipment processing items (D3-01: 34179, 34198, 34167, 34170)
			if (iid == 34179)
			{
				Item target = null;
				string locLabel = null;
				// Priority 1: equipped item with forge/socket/sew/bomb/damage
				for (byte e = 1; e <= 6; e++)
				{
					Equip eq = r[e];
					if (IsWearableEquipment(eq) && HasEquipModification(eq))
					{
						target = eq;
						locLabel = "裝備欄(" + FormatWearSlotName(eq.Wear_At) + ")";
						break;
					}
				}
				// Priority 2: bag equipment with forge/socket/sew/bomb/damage
				if (target == null)
				{
					for (byte s = 1; s <= 50; s++)
					{
						if (s == slot) continue;
						InvItem cand = r.Inv[s];
						if (IsWearableEquipment(cand) && HasEquipModification(cand))
						{
							target = cand;
							locLabel = string.Format("背包第{0}格", s);
							break;
						}
					}
				}
				// Fallback 1: first equipped item
				if (target == null)
				{
					for (byte e = 1; e <= 6; e++)
					{
						Equip eq = r[e];
						if (IsWearableEquipment(eq))
						{
							target = eq;
							locLabel = "裝備欄(" + FormatWearSlotName(eq.Wear_At) + ")";
							break;
						}
					}
				}
				// Fallback 2: first bag wearable equipment
				if (target == null)
				{
					for (byte s = 1; s <= 50; s++)
					{
						if (s == slot) continue;
						InvItem cand = r.Inv[s];
						if (IsWearableEquipment(cand))
						{
							target = cand;
							locLabel = string.Format("背包第{0}格", s);
							break;
						}
					}
				}
				if (target == null)
				{
					SendChatNotice(r, "[放大鏡] 身上與背包中沒有可鑑定的裝備！");
					return true;
				}
				if (r.Inv.RemoveItem(slot, 1, true) == null) { return true; }
				string report = BuildEquipmentInspectMessage(target, locLabel);
				SendChatNotice(r, report);
				if (Player.OnPlayerDirty != null && r.CharID > 0) Player.OnPlayerDirty(r.CharID, r);
				return true;
			}

			if (iid == 34198)
			{
				Item target = null;
				bool isEquipped = false;
				byte targetBagSlot = 0;
				// Priority 1: SewID != 0 (equip 1..6 then bag 1..50)
				for (byte e = 1; e <= 6; e++)
				{
					Equip eq = r[e];
					if (IsWearableEquipment(eq) && eq.SewID != 0)
					{
						target = eq;
						isEquipped = true;
						break;
					}
				}
				if (target == null)
				{
					for (byte s = 1; s <= 50; s++)
					{
						if (s == slot) continue;
						InvItem cand = r.Inv[s];
						if (IsWearableEquipment(cand) && cand.SewID != 0)
						{
							target = cand;
							targetBagSlot = s;
							break;
						}
					}
				}
				// Priority 2: Forge / Socket / Bomb modification (equip 1..6 then bag 1..50)
				if (target == null)
				{
					for (byte e = 1; e <= 6; e++)
					{
						Equip eq = r[e];
						if (IsWearableEquipment(eq) && (eq.Forge > 0 || eq.SocketID != 0 || eq.BombID != 0))
						{
							target = eq;
							isEquipped = true;
							break;
						}
					}
				}
				if (target == null)
				{
					for (byte s = 1; s <= 50; s++)
					{
						if (s == slot) continue;
						InvItem cand = r.Inv[s];
						if (IsWearableEquipment(cand) && (cand.Forge > 0 || cand.SocketID != 0 || cand.BombID != 0))
						{
							target = cand;
							targetBagSlot = s;
							break;
						}
					}
				}
				if (target == null)
				{
					SendChatNotice(r, "[還原寶盒] 身上與背包中沒有可還原外觀或改造的裝備！");
					return true;
				}
				if (r.Inv.RemoveItem(slot, 1, true) == null) { return true; }
				string restoreNotice = RestoreEquipmentItem(target);
				if (isEquipped)
				{
					SyncPlayerEquipState(r);
				}
				else if (targetBagSlot >= 1 && targetBagSlot <= 50)
				{
					r.Inv.SendSlotRefresh(targetBagSlot);
				}
				SendChatNotice(r, restoreNotice);
				if (Player.OnPlayerDirty != null && r.CharID > 0) Player.OnPlayerDirty(r.CharID, r);
				return true;
			}

			if (iid == 34167)
			{
				byte baseSlot = 0;
				byte lookSlot = 0;
				for (byte s1 = 1; s1 <= 50 && baseSlot == 0; s1++)
				{
					if (s1 == slot) continue;
					InvItem cand1 = r.Inv[s1];
					if (!IsWearableEquipment(cand1)) continue;
					for (byte s2 = (byte)(s1 + 1); s2 <= 50; s2++)
					{
						if (s2 == slot) continue;
						InvItem cand2 = r.Inv[s2];
						if (!IsWearableEquipment(cand2)) continue;
						if (cand1.Wear_At == cand2.Wear_At)
						{
							baseSlot = s1;
							lookSlot = s2;
							break;
						}
					}
				}
				if (baseSlot == 0 || lookSlot == 0)
				{
					SendChatNotice(r, "[針線包] 請在背包放入兩件同部位可穿戴裝備（第1件保留數值、第2件作為外觀素材並消耗），再使用針線包！");
					return true;
				}
				InvItem baseItem = r.Inv[baseSlot];
				InvItem lookItem = r.Inv[lookSlot];
				ushort lookItemId = lookItem.ItemID;
				string baseName = ResolveItemName(baseItem.ItemID);
				string lookName = ResolveItemName(lookItemId);
				if (r.Inv.RemoveItem(slot, 1, true) == null) { return true; }
				if (r.Inv.RemoveItem(lookSlot, 1, true) == null)
				{
					r.Inv.AddItem(34167, 1);
					return true;
				}
				baseItem.SewID = lookItemId;
				r.Inv.SendSlotRefresh(baseSlot);
				SendChatNotice(r, string.Format("[針線包] 外觀縫合成功！{0} 已套用 {1} 的外觀（保留原數值）。", baseName, lookName));
				if (Player.OnPlayerDirty != null && r.CharID > 0) Player.OnPlayerDirty(r.CharID, r);
				return true;
			}

			if (iid == 34170)
			{
				byte baseSlot = 0;
				byte lookSlot = 0;
				for (byte s1 = 1; s1 <= 50 && baseSlot == 0; s1++)
				{
					if (s1 == slot) continue;
					InvItem cand1 = r.Inv[s1];
					if (!IsWearableEquipment(cand1) || (byte)cand1.Wear_At != 3) continue;
					for (byte s2 = (byte)(s1 + 1); s2 <= 50; s2++)
					{
						if (s2 == slot) continue;
						InvItem cand2 = r.Inv[s2];
						if (!IsWearableEquipment(cand2) || (byte)cand2.Wear_At != 3) continue;
						if (cand1.Type == cand2.Type)
						{
							baseSlot = s1;
							lookSlot = s2;
							break;
						}
					}
				}
				if (baseSlot == 0 || lookSlot == 0)
				{
					SendChatNotice(r, "[武器鑄模] 請在煉金或背包中放入兩把同類型武器（第1把保留數值、第2把作為外觀素材並消耗），再使用武器鑄模！");
					return true;
				}
				InvItem baseItem = r.Inv[baseSlot];
				InvItem lookItem = r.Inv[lookSlot];
				ushort lookItemId = lookItem.ItemID;
				string baseName = ResolveItemName(baseItem.ItemID);
				string lookName = ResolveItemName(lookItemId);
				if (r.Inv.RemoveItem(slot, 1, true) == null) { return true; }
				if (r.Inv.RemoveItem(lookSlot, 1, true) == null)
				{
					r.Inv.AddItem(34170, 1);
					return true;
				}
				baseItem.SewID = lookItemId;
				r.Inv.SendSlotRefresh(baseSlot);
				SendChatNotice(r, string.Format("[武器鑄模] 武器外觀縫合成功！{0} 已套用 {1} 的外觀（保留原數值）。", baseName, lookName));
				if (Player.OnPlayerDirty != null && r.CharID > 0) Player.OnPlayerDirty(r.CharID, r);
				return true;
			}

			// 7. Companion Rebirth Pills (20 verified pills)
			PetRebornPillInfo pillInfo;
			if (_petRebornPills.TryGetValue(iid, out pillInfo))
			{
				PetData targetPet = null;
				bool alreadyRebornMatch = false;
				if (useTarget >= 1 && useTarget <= 4)
				{
					PetData explicitPet = r.GetPet(useTarget);
					if (explicitPet != null)
					{
						if (explicitPet.NpcID == pillInfo.BaseNpcID)
						{
							targetPet = explicitPet;
						}
						else if (explicitPet.NpcID == pillInfo.RebornNpcID && explicitPet.Reborn)
						{
							alreadyRebornMatch = true;
						}
					}
				}
				if (targetPet == null && r.ActivePetSlot >= 1 && r.ActivePetSlot <= 4)
				{
					PetData activePet = r.GetPet(r.ActivePetSlot);
					if (activePet != null)
					{
						if (activePet.NpcID == pillInfo.BaseNpcID)
						{
							targetPet = activePet;
						}
						else if (activePet.NpcID == pillInfo.RebornNpcID && activePet.Reborn)
						{
							alreadyRebornMatch = true;
						}
					}
				}
				if (targetPet == null)
				{
					for (byte ps = 1; ps <= 4; ps++)
					{
						PetData candPet = r.GetPet(ps);
						if (candPet == null) continue;
						if (candPet.NpcID == pillInfo.BaseNpcID)
						{
							targetPet = candPet;
							break;
						}
						if (candPet.NpcID == pillInfo.RebornNpcID && candPet.Reborn)
						{
							alreadyRebornMatch = true;
						}
					}
				}
				if (targetPet == null)
				{
					if (alreadyRebornMatch)
					{
						SendChatNotice(r, "[轉生] 該夥伴已經轉生過了！");
					}
					else
					{
						NpcInfo baseNpcInfo = NpcDatLoader.Get(pillInfo.BaseNpcID);
						string baseName = (baseNpcInfo != null && !string.IsNullOrEmpty(baseNpcInfo.Name)) ? baseNpcInfo.Name : ("NPC #" + pillInfo.BaseNpcID);
						SendChatNotice(r, string.Format("[轉生] 身上沒有對應的夥伴（需攜帶 {0}），無法使用轉生丹！", baseName));
					}
					return true;
				}
				if (targetPet.Reborn)
				{
					SendChatNotice(r, "[轉生] 該夥伴已經轉生過了！");
					return true;
				}
				if (pillInfo.MinLevel > 0 && targetPet.Level < pillInfo.MinLevel)
				{
					SendChatNotice(r, string.Format("[轉生] {0} 等級須達 Lv.{1}（含）以上才能使用 {2}！", targetPet.Name, pillInfo.MinLevel, ResolveItemName(iid)));
					return true;
				}
				if (NpcDatLoader.Get(pillInfo.RebornNpcID) == null)
				{
					SendChatNotice(r, "[轉生] 找不到轉生後的夥伴資料（NPC #" + pillInfo.RebornNpcID + "）！");
					return true;
				}
				if (r.Inv.RemoveItem(slot, 1, true) == null)
				{
					return true;
				}
				if (!PetHelper.RebornPetInPlace(targetPet, pillInfo.RebornNpcID))
				{
					r.Inv.AddItem(iid, 1);
					SendChatNotice(r, "[轉生] 夥伴轉生失敗，請稍後再試！");
					return true;
				}
				r.RefreshRebornPetClient(targetPet);
				if (r.MountedPetSlot == targetPet.Slot) r.RecalcMountedSaddleBonuses(true);
				r.SavePetsNow();
				if (Player.OnPlayerDirty != null && r.CharID > 0)
				{
					Player.OnPlayerDirty(r.CharID, r);
				}
				SendChatNotice(r, string.Format("[轉生] 使用 {0}，夥伴 {1} 成功轉生！", ResolveItemName(iid), targetPet.Name));
				return true;
			}

			// 7b. Dynamic sub=173 Rebirth Pills not yet in static table (e.g. 34487 小青龍轉生丹)
			ItemPriceInfo dynFuncInfo = ItemDatLoader.Get(iid);
			byte dynSpecial = (dynFuncInfo != null) ? dynFuncInfo.SpecialStatus : (byte)0;
			if (iid == 34487 || dynSpecial == 173)
			{
				string itemName = (dynFuncInfo != null && !string.IsNullOrEmpty(dynFuncInfo.Name))
					? dynFuncInfo.Name
					: (iid == 34487 ? "小青龍轉生丹" : "");
				string petBaseName = itemName;
				int pillIdx = petBaseName.IndexOf("轉生丹", StringComparison.Ordinal);
				if (pillIdx > 0) petBaseName = petBaseName.Substring(0, pillIdx).Trim();

				ushort dynBaseNpcId = 0;
				ushort dynRebornNpcId = 0;
				if (!string.IsNullOrEmpty(petBaseName))
				{
					List<NpcInfo> nameMatches = NpcDatLoader.FindByName(petBaseName);
					if (nameMatches.Count >= 2)
					{
						dynBaseNpcId = nameMatches[0].NpcID;
						dynRebornNpcId = nameMatches[nameMatches.Count - 1].NpcID;
					}
					else if (nameMatches.Count == 1)
					{
						dynBaseNpcId = nameMatches[0].NpcID;
						ushort classicReborn;
						if (PetHelper.TryGetClassicRebornNpcId(dynBaseNpcId, out classicReborn))
						{
							dynRebornNpcId = classicReborn;
						}
					}
				}

				PetData dynPet = null;
				bool dynAlreadyReborn = false;
				if (dynBaseNpcId != 0 && dynRebornNpcId != 0 && dynRebornNpcId != dynBaseNpcId)
				{
					if (useTarget >= 1 && useTarget <= 4)
					{
						PetData tp = r.GetPet(useTarget);
						if (tp != null)
						{
							if (tp.NpcID == dynBaseNpcId) dynPet = tp;
							else if (tp.NpcID == dynRebornNpcId && tp.Reborn) dynAlreadyReborn = true;
						}
					}
					if (dynPet == null && r.ActivePetSlot >= 1 && r.ActivePetSlot <= 4)
					{
						PetData ap = r.GetPet(r.ActivePetSlot);
						if (ap != null)
						{
							if (ap.NpcID == dynBaseNpcId) dynPet = ap;
							else if (ap.NpcID == dynRebornNpcId && ap.Reborn) dynAlreadyReborn = true;
						}
					}
					if (dynPet == null)
					{
						for (byte ps = 1; ps <= 4; ps++)
						{
							PetData cp = r.GetPet(ps);
							if (cp == null) continue;
							if (cp.NpcID == dynBaseNpcId) { dynPet = cp; break; }
							if (cp.NpcID == dynRebornNpcId && cp.Reborn) dynAlreadyReborn = true;
						}
					}
				}

				if (dynBaseNpcId == 0 || dynRebornNpcId == 0 || dynRebornNpcId == dynBaseNpcId || NpcDatLoader.Get(dynRebornNpcId) == null)
				{
					SendChatNotice(r, string.Format("[轉生] 目前 Npc.dat 中尚未對應 {0} 的轉生目標資料，道具未消耗。", ResolveItemName(iid)));
					return true;
				}
				if (dynPet == null)
				{
					SendChatNotice(r, dynAlreadyReborn
						? "[轉生] 該夥伴已經轉生過了！"
						: string.Format("[轉生] 身上沒有對應的夥伴（需攜帶 {0}），無法使用轉生丹！", petBaseName));
					return true;
				}
				if (dynPet.Reborn)
				{
					SendChatNotice(r, "[轉生] 該夥伴已經轉生過了！");
					return true;
				}
				if (dynPet.Level < 100)
				{
					SendChatNotice(r, string.Format("[轉生] {0} 等級須達 Lv.100（含）以上才能使用 {1}！", dynPet.Name, ResolveItemName(iid)));
					return true;
				}
				if (r.Inv.RemoveItem(slot, 1, true) == null)
				{
					return true;
				}
				if (!PetHelper.RebornPetInPlace(dynPet, dynRebornNpcId))
				{
					r.Inv.AddItem(iid, 1);
					SendChatNotice(r, "[轉生] 夥伴轉生失敗，請稍後再試！");
					return true;
				}
				r.RefreshRebornPetClient(dynPet);
				if (r.MountedPetSlot == dynPet.Slot) r.RecalcMountedSaddleBonuses(true);
				r.SavePetsNow();
				if (Player.OnPlayerDirty != null && r.CharID > 0) Player.OnPlayerDirty(r.CharID, r);
				SendChatNotice(r, string.Format("[轉生] 使用 {0}，夥伴 {1} 成功轉生！", ResolveItemName(iid), dynPet.Name));
				return true;
			}

			// 7c. Saddle Enhancement Pill (sub=153: 34477 馬鞍強化丸, cap 200)
			if (iid == 34477 || dynSpecial == 153)
			{
				PetData saddlePet = null;
				if (useTarget >= 1 && useTarget <= 4)
				{
					saddlePet = r.GetPet(useTarget);
				}
				if (saddlePet == null && r.MountedPetSlot >= 1 && r.MountedPetSlot <= 4)
				{
					saddlePet = r.GetPet(r.MountedPetSlot);
				}
				if (saddlePet == null && r.ActivePetSlot >= 1 && r.ActivePetSlot <= 4)
				{
					saddlePet = r.GetPet(r.ActivePetSlot);
				}
				if (saddlePet == null)
				{
					SendChatNotice(r, "[馬鞍強化] 請先騎乘、出戰或指定一隻寵物！");
					return true;
				}
				saddlePet.EnsureArrays();
				ushort saddleId = (saddlePet.EquipIds != null && saddlePet.EquipIds.Length > 5) ? saddlePet.EquipIds[5] : (ushort)0;
				if (saddleId == 0)
				{
					SendChatNotice(r, string.Format("[馬鞍強化] {0} 尚未裝備馬鞍，無法強化！", saddlePet.Name));
					return true;
				}
				if (!Inventory.IsEnhanceableSaddle(saddleId))
				{
					SendChatNotice(r, "[馬鞍強化] 此馬鞍無法進行強化！");
					return true;
				}
				byte curForge = (saddlePet.EquipForges != null && saddlePet.EquipForges.Length > 5) ? saddlePet.EquipForges[5] : (byte)0;
				if (curForge >= 200)
				{
					SendChatNotice(r, string.Format("[馬鞍強化] {0} 的馬鞍已達強化上限（+200）！", saddlePet.Name));
					return true;
				}
				if (r.Inv.RemoveItem(slot, 1, true) == null)
				{
					return true;
				}
				saddlePet.EquipForges[5] = (byte)(curForge + 1);
				saddlePet.RecalcEquipBonuses(global::System.cGlobal.ItemDatManager);
				byte sDmg = saddlePet.GetEquipDamage(5);
				byte sBomb = (saddlePet.EquipBombIds != null && saddlePet.EquipBombIds.Length > 5) ? saddlePet.EquipBombIds[5] : (byte)0;
				ushort sSock = (saddlePet.EquipSockets != null && saddlePet.EquipSockets.Length > 5) ? saddlePet.EquipSockets[5] : (ushort)0;
				ushort sSew = (saddlePet.EquipSewIds != null && saddlePet.EquipSewIds.Length > 5) ? saddlePet.EquipSewIds[5] : (ushort)0;
				r.SendPetEquipLogin(saddlePet.Slot, saddleId, sDmg, saddlePet.EquipForges[5], sBomb, sSock, sSew);
				r.SendPetAllStats(saddlePet);
				if (r.MountedPetSlot == saddlePet.Slot)
				{
					r.RecalcMountedSaddleBonuses(true);
				}
				r.SavePetsNow();
				if (Player.OnPlayerDirty != null && r.CharID > 0) Player.OnPlayerDirty(r.CharID, r);
				SendChatNotice(r, string.Format("[馬鞍強化] {0} 的馬鞍強化成功（+{1}/200）！", saddlePet.Name, saddlePet.EquipForges[5]));
				return true;
			}

			// 7d. Rename Eraser (sub=154: 30522 更名橡皮擦) - safe notice & unlock without consuming
			if (iid == 30522 || dynSpecial == 154)
			{
				SendChatNotice(r, "[更名] 更名橡皮擦請使用 GM Web 工具進行角色更名，本次未消耗道具。");
				return true;
			}

			// 7e. Lantern Riddle Slip (sub=120: 34083 燈謎籤 / 34240 元宵燈謎籤)
			if (iid == 34083 || iid == 34240 || dynSpecial == 120)
			{
				ushort[] festivalPool = new ushort[] { 34014, 34070, 34096, 34105, 34119, 34120, 34146 };
				ushort prizeId = PickValidItem(festivalPool);
				if (prizeId == 0) prizeId = 34014;
				List<KeyValuePair<ushort, int>> riddleBatch = new List<KeyValuePair<ushort, int>>(1);
				riddleBatch.Add(new KeyValuePair<ushort, int>(prizeId, 1));
				if (!r.Inv.CanAddBatch(riddleBatch))
				{
					SendChatNotice(r, "[燈謎] 背包空間不足，無法領取燈謎獎品！");
					return true;
				}
				InvItem removedRiddle = r.Inv.RemoveItem(slot, 1, true);
				if (removedRiddle == null)
				{
					return true;
				}
				if (r.Inv.AddItem(prizeId, 1) <= 0)
				{
					if (r.Inv.AddItem(removedRiddle, slot, true) <= 0)
					{
						r.Inv.AddItem(removedRiddle, 0, true);
					}
					SendChatNotice(r, "[燈謎] 背包空間不足，已退還燈謎籤！");
					return true;
				}
				if (Player.OnPlayerDirty != null && r.CharID > 0) Player.OnPlayerDirty(r.CharID, r);
				SendChatNotice(r, string.Format("[燈謎] 答對元宵燈謎！獲得節慶獎品：{0}！", ResolveItemName(prizeId)));
				return true;
			}

			// 7f. Fireworks (sub=143 / 144: 34153 沖天炮 / 34154 大龍炮 / 紀念煙火等)
			if (iid == 34153 || iid == 34154 || iid == 34156 || iid == 34235 || dynSpecial == 143 || dynSpecial == 144)
			{
				if (r.Inv.RemoveItem(slot, 1, true) == null)
				{
					return true;
				}
				if (Player.OnPlayerDirty != null && r.CharID > 0) Player.OnPlayerDirty(r.CharID, r);
				SendChatNotice(r, string.Format("[煙火] 施放了 {0}，夜空綻放絢麗的煙火！", ResolveItemName(iid)));
				return true;
			}

			// 8. Potential Pills fallback
			if (TryUsePotentialPillCore(r, slot, useTarget, out suppressUnlock))
			{
				return true;
			}

			return false;
		}

		private static readonly int[] _potentialRates = new int[] { 100, 100, 100, 70, 60, 55, 55, 50, 35, 20, 18, 15 };
		private static readonly int[] _potentialPointDelta = new int[] { 0, 1, 1, 1, 1, 2, 3, 4, 5, 6, 7, 8, 9 };

		private static ushort AddClampedUShort(ushort cur, int delta)
		{
			int next = (int)cur + delta;
			if (next < 0) return 0;
			if (next > 30000) return 30000;
			return (ushort)next;
		}

		private static void ApplyPotentialStatDelta(Player r, PetData pet, int delta)
		{
			if (delta == 0) return;
			if (pet != null)
			{
				pet.Str = AddClampedUShort(pet.Str, delta);
				pet.Con = AddClampedUShort(pet.Con, delta);
				pet.Int = AddClampedUShort(pet.Int, delta);
				pet.Wis = AddClampedUShort(pet.Wis, delta);
				pet.Agi = AddClampedUShort(pet.Agi, delta);
				if (pet.CurHP > pet.FullHP) pet.CurHP = pet.FullHP;
				if (pet.CurSP > pet.FullSP) pet.CurSP = pet.FullSP;
				return;
			}
			if (r == null) return;
			r.Str = AddClampedUShort(r.Str, delta);
			r.Con = AddClampedUShort(r.Con, delta);
			r.Int = AddClampedUShort(r.Int, delta);
			r.Wis = AddClampedUShort(r.Wis, delta);
			r.Agi = AddClampedUShort(r.Agi, delta);
			if (r.CurHP > r.FullHP) r.CurHP = r.FullHP;
			if (r.CurSP > r.FullSP) r.CurSP = r.FullSP;
		}

		public static bool TryRepairItemByUi(Player r, ushort expectedItemId, byte targetSlot, byte toolSlot)
		{
			return RunWithSingleUnlock(r, "TryRepairItemByUi", delegate(out bool suppressUnlock)
			{
				return TryRepairItemByUiCore(r, expectedItemId, targetSlot, toolSlot, out suppressUnlock);
			});
		}

		private static bool TryRepairItemByUiCore(Player r, ushort expectedItemId, byte targetSlot, byte toolSlot, out bool suppressUnlock)
		{
			suppressUnlock = false;
			if (r == null || r.Inv == null) return false;
			if (targetSlot < 1 || targetSlot > 50 || toolSlot < 1 || toolSlot > 50 || targetSlot == toolSlot)
			{
				return false;
			}
			if (r.MyBattle != null || (r.CharID > 0 && (BattleManager.IsInBattle(r.CharID) || TradeManager.IsInTrade(r.CharID))))
			{
				return false;
			}

			InvItem tool = r.Inv[toolSlot];
			if (tool != null && tool.ItemID == 0 && tool.Parent >= 1 && tool.Parent <= 50)
			{
				toolSlot = tool.Parent;
				tool = r.Inv[toolSlot];
			}
			InvItem target = r.Inv[targetSlot];
			if (target != null && target.ItemID == 0 && target.Parent >= 1 && target.Parent <= 50)
			{
				targetSlot = target.Parent;
				target = r.Inv[targetSlot];
			}

			if (tool == null || (tool.ItemID != 34104 && tool.ItemID != 34105) || tool.Ammt == 0)
			{
				return false;
			}
			if (target == null || target.ItemID == 0 || target.Ammt == 0)
			{
				return false;
			}
			if (expectedItemId != 0 && target.ItemID != expectedItemId)
			{
				return false;
			}

			bool isVehicle = (target.Type == eItemType.Vehicle ||
				(target.ItemID >= 48000 && target.ItemID <= 48999) ||
				VehicleHelper.ResolveVehicleId(target.ItemID) != 0);
			bool isActiveVehicleSlot = isVehicle && r.ActiveVehicleId != 0 && r.ActiveVehicleSlot == targetSlot;
			bool needsRepair = (target.Damage > 0) || (isActiveVehicleSlot && r.VehicleFuelTicks > 0);
			if (!needsRepair)
			{
				SendChatNotice(r, "[修復] 該物品耐久已滿，無需修復！");
				return true;
			}

			if (r.Inv.RemoveItem(toolSlot, 1, true) == null)
			{
				return true;
			}

			ushort repairedItemId = target.ItemID;
			target.Damage = 0;
			if (isVehicle)
			{
				if (isActiveVehicleSlot)
				{
					r.ResetVehicleFuel();
				}
				r.SendVehicleDurabilityUpdate(targetSlot, 0u, 0);
			}
			else
			{
				r.Inv.SendSlotRefresh(targetSlot);
			}

			SendChatNotice(r, string.Format("[修復] 已成功修復 {0}！", ResolveItemName(repairedItemId)));
			if (Player.OnPlayerDirty != null && r.CharID > 0) Player.OnPlayerDirty(r.CharID, r);
			return true;
		}

		public static bool TryCapsuleFurniture(Player r, byte capsuleSlot, byte furnSlot)
		{
			return RunWithSingleUnlock(r, "TryCapsuleFurniture", delegate(out bool suppressUnlock)
			{
				return TryCapsuleFurnitureCore(r, capsuleSlot, furnSlot, out suppressUnlock);
			});
		}

		private static bool TryCapsuleFurnitureCore(Player r, byte capsuleSlot, byte furnSlot, out bool suppressUnlock)
		{
			suppressUnlock = false;
			if (r == null || r.Inv == null) return false;
			if (capsuleSlot < 1 || capsuleSlot > 50 || furnSlot < 1 || furnSlot > 50 || capsuleSlot == furnSlot)
			{
				return false;
			}
			if (r.MyBattle != null || (r.CharID > 0 && (BattleManager.IsInBattle(r.CharID) || TradeManager.IsInTrade(r.CharID))))
			{
				return false;
			}

			InvItem capItem = r.Inv[capsuleSlot];
			if (capItem != null && capItem.ItemID == 0 && capItem.Parent >= 1 && capItem.Parent <= 50)
			{
				capsuleSlot = capItem.Parent;
				capItem = r.Inv[capsuleSlot];
			}
			InvItem furnItem = r.Inv[furnSlot];
			if (furnItem != null && furnItem.ItemID == 0 && furnItem.Parent >= 1 && furnItem.Parent <= 50)
			{
				furnSlot = furnItem.Parent;
				furnItem = r.Inv[furnSlot];
			}

			if (capItem == null || capItem.ItemID != 34556 || capItem.Ammt == 0)
			{
				return false;
			}
			if (furnItem == null || furnItem.ItemID == 0 || furnItem.Ammt == 0)
			{
				return false;
			}

			ItemPriceInfo info = ItemDatLoader.Loaded ? ItemDatLoader.Get(furnItem.ItemID) : null;
			ushort partnerId = (info != null && info.Type != 39) ? info.CapsulePartnerId : (ushort)0;
			ItemPriceInfo partnerInfo = (partnerId != 0 && ItemDatLoader.Loaded) ? ItemDatLoader.Get(partnerId) : null;
			if (partnerId == 0 || partnerId == furnItem.ItemID || partnerInfo == null)
			{
				SendChatNotice(r, "[輕便膠囊] 該家具無法收納至輕便膠囊！");
				return true;
			}

			ushort origFurnId = furnItem.ItemID;
			byte savedDamage = furnItem.Damage;
			if (r.Inv.RemoveItem(capsuleSlot, 1, true) == null)
			{
				return true;
			}
			InvItem removedFurn = r.Inv.RemoveItem(furnSlot, 1, true);
			if (removedFurn == null || removedFurn.ItemID == 0)
			{
				r.Inv.AddItem((ushort)34556, 1);
				return true;
			}
			InvItem newCap = BuildInvItemFromState(partnerId, savedDamage, 0, 0, 0, 0, 0);
			if (r.Inv.AddItem(newCap, 0, true) <= 0)
			{
				r.Inv.AddItem(BuildInvItemFromState(origFurnId, savedDamage, 0, 0, 0, 0, 0), 0, true);
				r.Inv.AddItem((ushort)34556, 1);
				SendChatNotice(r, "[輕便膠囊] 背包空間不足，收納失敗！");
				return true;
			}
			SendChatNotice(r, string.Format("[輕便膠囊] 已將 {0} 收納為 {1}！",
				ResolveItemName(origFurnId), ResolveItemName(partnerId)));
			if (Player.OnPlayerDirty != null && r.CharID > 0) Player.OnPlayerDirty(r.CharID, r);
			return true;
		}

		public static bool TryCapsuleVehicle(Player r, byte capsuleSlot, byte vehicleSlot)
		{
			return RunWithSingleUnlock(r, "TryCapsuleVehicle", delegate(out bool suppressUnlock)
			{
				return TryCapsuleVehicleCore(r, capsuleSlot, vehicleSlot, out suppressUnlock);
			});
		}

		private static bool TryCapsuleVehicleCore(Player r, byte capsuleSlot, byte vehicleSlot, out bool suppressUnlock)
		{
			suppressUnlock = false;
			if (r == null || r.Inv == null) return false;
			if (capsuleSlot < 1 || capsuleSlot > 50 || vehicleSlot < 1 || vehicleSlot > 50 || capsuleSlot == vehicleSlot)
			{
				return false;
			}
			if (r.MyBattle != null || (r.CharID > 0 && (BattleManager.IsInBattle(r.CharID) || TradeManager.IsInTrade(r.CharID))))
			{
				return false;
			}

			InvItem capItem = r.Inv[capsuleSlot];
			if (capItem != null && capItem.ItemID == 0 && capItem.Parent >= 1 && capItem.Parent <= 50)
			{
				capsuleSlot = capItem.Parent;
				capItem = r.Inv[capsuleSlot];
			}
			InvItem vehItem = r.Inv[vehicleSlot];
			if (vehItem != null && vehItem.ItemID == 0 && vehItem.Parent >= 1 && vehItem.Parent <= 50)
			{
				vehicleSlot = vehItem.Parent;
				vehItem = r.Inv[vehicleSlot];
			}

			if (capItem == null || capItem.ItemID != 34270 || capItem.Ammt == 0)
			{
				return false;
			}
			if (vehItem == null || vehItem.ItemID == 0 || vehItem.Ammt == 0)
			{
				return false;
			}

			if (r.ActiveVehicleId != 0 && r.ActiveVehicleSlot == vehicleSlot)
			{
				SendChatNotice(r, "[空間膠囊] 請先卸下使用中的交通工具再進行收納！");
				return true;
			}

			ushort vehItemId = vehItem.ItemID;
			if (TrafficDatLoader.IsVehicleCapsule(vehItemId))
			{
				SendChatNotice(r, "[空間膠囊] 該交通工具已經是膠囊狀態！");
				return true;
			}

			ushort capsuleItemId = TrafficDatLoader.GetCapsuleForVehicle(vehItemId);
			if (capsuleItemId == 0)
			{
				SendChatNotice(r, "[空間膠囊] 該交通工具無法收納至空間膠囊！");
				return true;
			}

			byte savedDamage = vehItem.Damage;
			if (r.Inv.RemoveItem(capsuleSlot, 1, true) == null)
			{
				return true;
			}
			InvItem removedVeh = r.Inv.RemoveItem(vehicleSlot, 1, true);
			if (removedVeh == null || removedVeh.ItemID == 0)
			{
				r.Inv.AddItem((ushort)34270, 1);
				return true;
			}

			InvItem newCapsule = BuildInvItemFromState(capsuleItemId, savedDamage, 0, 0, 0, 0, 0);
			if (r.Inv.AddItem(newCapsule, 0, true) <= 0)
			{
				InvItem restoreVeh = BuildInvItemFromState(vehItemId, savedDamage, 0, 0, 0, 0, 0);
				r.Inv.AddItem(restoreVeh, 0, true);
				r.Inv.AddItem((ushort)34270, 1);
				SendChatNotice(r, "[空間膠囊] 背包空間不足，收納失敗！");
				return true;
			}

			SendChatNotice(r, string.Format("[空間膠囊] 已將 {0} 收納為 {1}！",
				ResolveItemName(vehItemId), ResolveItemName(capsuleItemId)));
			if (Player.OnPlayerDirty != null && r.CharID > 0) Player.OnPlayerDirty(r.CharID, r);
			return true;
		}

		public static bool TryUsePotentialPill(Player r, byte slot, byte target)
		{
			return RunWithSingleUnlock(r, "TryUsePotentialPill", delegate(out bool suppressUnlock)
			{
				return TryUsePotentialPillCore(r, slot, target, out suppressUnlock);
			});
		}

		private static bool TryUsePotentialPillCore(Player r, byte slot, byte target, out bool suppressUnlock)
		{
			suppressUnlock = false;
			if (r == null || r.Inv == null || slot < 1 || slot > 50) return false;
			InvItem src = r.Inv[slot];
			if (src == null || src.ItemID == 0 || src.Ammt == 0) return false;
			ushort iid = src.ItemID;
			if (iid != 34269 && iid != 34289 && iid != 34350 && iid != 34351) return false;
			if (RejectIfBusy(r, "[潛能]")) return true;

			PetData pet = null;
			if (target >= 1 && target <= 4)
			{
				pet = r.GetPet(target);
				if (pet == null || pet.NpcID == 0)
				{
					SendChatNotice(r, "[潛能] 找不到指定的夥伴！");
					return true;
				}
			}
			else if (target != 0)
			{
				return true;
			}

			const ushort MaxPotential = 12;
			ushort cur = (pet != null) ? (ushort)pet.Potential : r.Potential;
			string targetLabel = (pet != null) ? pet.Name : "主角";
			ushort next = cur;
			int statDelta = 0;

			if (iid == 34351) // 潛能還原丸
			{
				if (cur == 0)
				{
					SendChatNotice(r, string.Format("[潛能] {0}目前潛能已為 0，無需還原！", targetLabel));
					return true;
				}
				int sumPts = 0;
				for (int i = 1; i <= cur && i < _potentialPointDelta.Length; i++) sumPts += _potentialPointDelta[i];
				int minBase;
				int baseSum;
				if (pet != null)
				{
					minBase = Math.Min((int)pet.Str, Math.Min((int)pet.Con, Math.Min((int)pet.Int, Math.Min((int)pet.Wis, (int)pet.Agi))));
					baseSum = (int)pet.Str + (int)pet.Con + (int)pet.Int + (int)pet.Wis + (int)pet.Agi;
				}
				else
				{
					minBase = Math.Min((int)r.Str, Math.Min((int)r.Con, Math.Min((int)r.Int, Math.Min((int)r.Wis, (int)r.Agi))));
					baseSum = (int)r.Str + (int)r.Con + (int)r.Int + (int)r.Wis + (int)r.Agi;
				}
				int actualDeduct = sumPts;
				if (minBase < sumPts)
				{
					if (pet != null)
					{
						int estNormalPetSum = 15 + Math.Max(0, (int)pet.Level - 1) * (pet.Reborn ? 5 : 3);
						int extraPerStat = Math.Max(0, (baseSum - estNormalPetSum) / 5);
						actualDeduct = Math.Min(sumPts, Math.Min(Math.Max(0, minBase - 1), extraPerStat));
					}
					else
					{
						int estNormalPlayerSum = 10 + Math.Max(0, (int)r.Level - 1) * (r.Reborn ? 5 : 3);
						int extraPerStat = Math.Max(0, (baseSum - estNormalPlayerSum) / 5);
						int safeCap = Math.Max(0, minBase - 5);
						actualDeduct = Math.Min(sumPts, Math.Min(safeCap, extraPerStat));
					}
				}
				if (r.Inv.RemoveItem(slot, 1, true) == null)
				{
					return true;
				}
				next = 0;
				statDelta = -actualDeduct;
				SendChatNotice(r, string.Format("[潛能] 對 {0} 使用潛能還原丸，潛能已重置為 0（全屬性 -{1}）！", targetLabel, actualDeduct));
			}
			else if (iid == 34289) // 潛能祝福丸
			{
				if (cur < 10)
				{
					SendChatNotice(r, "[潛能] 潛能祝福丸需潛能 10 以上才可使用！");
					return true;
				}
				if (cur >= MaxPotential)
				{
					SendChatNotice(r, string.Format("[潛能] {0}潛能已達上限 12！", targetLabel));
					return true;
				}
				if (r.Inv.RemoveItem(slot, 1, true) == null)
				{
					return true;
				}
				int rate = (cur < _potentialRates.Length) ? _potentialRates[cur] : 15;
				int roll;
				lock (_rngLock) { roll = _rng.Next(100); }
				if (roll < rate)
				{
					next = (ushort)(cur + 1);
					int addPts = (next < _potentialPointDelta.Length) ? _potentialPointDelta[next] : 0;
					statDelta = addPts;
					SendChatNotice(r, string.Format("[潛能] {0}潛能激發成功！目前潛能：{1}（全屬性 +{2}）", targetLabel, next, addPts));
				}
				else
				{
					SendChatNotice(r, string.Format("[潛能] {0}潛能激發失敗（祝福丸保護未倒扣），目前潛能：{1}", targetLabel, next));
				}
			}
			else if (iid == 34350) // 潛能絕對丸
			{
				if (cur >= MaxPotential)
				{
					SendChatNotice(r, string.Format("[潛能] {0}潛能已達上限 12！", targetLabel));
					return true;
				}
				if (r.Inv.RemoveItem(slot, 1, true) == null)
				{
					return true;
				}
				next = (ushort)(cur + 1);
				int addPts = (next < _potentialPointDelta.Length) ? _potentialPointDelta[next] : 0;
				statDelta = addPts;
				SendChatNotice(r, string.Format("[潛能] {0}潛能絕對激發成功！目前潛能：{1}（全屬性 +{2}）", targetLabel, next, addPts));
			}
			else // 34269 潛能激發丸
			{
				if (cur >= MaxPotential)
				{
					SendChatNotice(r, string.Format("[潛能] {0}潛能已達上限 12！", targetLabel));
					return true;
				}
				if (r.Inv.RemoveItem(slot, 1, true) == null)
				{
					return true;
				}
				int rate = (cur < _potentialRates.Length) ? _potentialRates[cur] : 15;
				int roll;
				lock (_rngLock) { roll = _rng.Next(100); }
				if (roll < rate)
				{
					next = (ushort)(cur + 1);
					int addPts = (next < _potentialPointDelta.Length) ? _potentialPointDelta[next] : 0;
					statDelta = addPts;
					SendChatNotice(r, string.Format("[潛能] {0}潛能激發成功！目前潛能：{1}（全屬性 +{2}）", targetLabel, next, addPts));
				}
				else
				{
					if (cur > 0)
					{
						int subPts = (cur < _potentialPointDelta.Length) ? _potentialPointDelta[cur] : 0;
						next = (ushort)(cur - 1);
						statDelta = -subPts;
					}
					SendChatNotice(r, string.Format("[潛能] {0}潛能激發失敗，倒扣至潛能 {1}！", targetLabel, next));
				}
			}

			ApplyPotentialStatDelta(r, pet, statDelta);

			try
			{
				global::System.IO.File.AppendAllText(global::System.ServerLog.LogPath("_ac23_debug.log"),
					string.Format("[{0}] PotentialPill char={1} item={2} target={3} potential {4}->{5} statDelta={6}\r\n",
						DateTime.Now.ToString("HH:mm:ss"), r.CharID, iid, target, cur, next, statDelta));
			}
			catch
			{
			}

			if (pet != null)
			{
				pet.Potential = (byte)next;
				if (r.MountedPetSlot == pet.Slot) r.RecalcMountedSaddleBonuses(true);
				r.SendPetAllStats(pet);
				r.Send(Tools.FromFormat("bbbbb", 23, 213, 1, target, (byte)next));
				r.SavePetsNow();
			}
			else
			{
				r.Potential = next;
				r.Send8_1(false);
				r.Send(Tools.FromFormat("bbbbb", 23, 213, 1, (byte)0, (byte)next));
			}
			if (Player.OnPlayerDirty != null && r.CharID > 0)
			{
				Player.OnPlayerDirty(r.CharID, r);
			}
			return true;
		}

		private static void ReclaimStatPoints(Player r, PetData pet, int shortfall)
		{
			if (shortfall <= 0) return;
			if (pet != null)
			{
				ushort[] vals = new ushort[5] { pet.Str, pet.Con, pet.Agi, pet.Int, pet.Wis };
				while (shortfall > 0)
				{
					int bestIdx = -1;
					ushort bestVal = 1;
					for (int i = 0; i < vals.Length; i++)
					{
						if (vals[i] > bestVal)
						{
							bestVal = vals[i];
							bestIdx = i;
						}
					}
					if (bestIdx < 0) break;
					vals[bestIdx]--;
					shortfall--;
				}
				pet.Str = vals[0];
				pet.Con = vals[1];
				pet.Agi = vals[2];
				pet.Int = vals[3];
				pet.Wis = vals[4];
				if (pet.CurHP > pet.FullHP) pet.CurHP = pet.FullHP;
				if (pet.CurSP > pet.FullSP) pet.CurSP = pet.FullSP;
				return;
			}
			if (r == null) return;
			byte[] statIds = new byte[5] { 28, 29, 30, 27, 33 };
			ushort[] baseVals = new ushort[5];
			List<long[]> stats = r.Stat_toSave;
			for (int i = 0; i < stats.Count; i++)
			{
				long sid = stats[i][0];
				long val = stats[i][1];
				ushort uval = (val < 0L) ? (ushort)0 : ((val > 65535L) ? (ushort)65535 : (ushort)val);
				for (int j = 0; j < statIds.Length; j++)
				{
					if (sid == statIds[j])
					{
						baseVals[j] = uval;
						break;
					}
				}
			}
			bool[] changed = new bool[5];
			while (shortfall > 0)
			{
				int bestIdx = -1;
				ushort bestVal = 1;
				for (int i = 0; i < baseVals.Length; i++)
				{
					if (baseVals[i] > bestVal)
					{
						bestVal = baseVals[i];
						bestIdx = i;
					}
				}
				if (bestIdx < 0) break;
				baseVals[bestIdx]--;
				changed[bestIdx] = true;
				shortfall--;
			}
			for (int i = 0; i < statIds.Length; i++)
			{
				if (changed[i])
				{
					r.SetBaseStat(statIds[i], baseVals[i]);
				}
			}
			if (r.CurHP > r.FullHP) r.CurHP = r.FullHP;
			if (r.CurSP > r.FullSP) r.CurSP = r.FullSP;
		}

		private static BoxReward RollWeighted(WeightedReward[] pool)
		{
			if (pool == null || pool.Length == 0)
			{
				return new BoxReward(0, 0);
			}
			int total = 0;
			for (int i = 0; i < pool.Length; i++)
			{
				if (pool[i].Weight > 0) total += pool[i].Weight;
			}
			if (total <= 0)
			{
				return new BoxReward(0, 0);
			}
			int roll;
			lock (_rngLock)
			{
				roll = _rng.Next(total);
			}
			int acc = 0;
			for (int i = 0; i < pool.Length; i++)
			{
				acc += pool[i].Weight;
				if (roll < acc)
				{
					return new BoxReward(pool[i].ItemID, pool[i].Qty);
				}
			}
			WeightedReward last = pool[pool.Length - 1];
			return new BoxReward(last.ItemID, last.Qty);
		}

		private static string ResolveItemName(ushort itemId)
		{
			try
			{
				ItemPriceInfo info = ItemDatLoader.Get(itemId);
				if (info != null && !string.IsNullOrEmpty(info.Name))
				{
					return info.Name;
				}
			}
			catch
			{
			}
			return "#" + itemId;
		}

		private static void SendChatNotice(Player p, string msg)
		{
			if (p == null || string.IsNullOrEmpty(msg)) return;
			try
			{
				SendPacket sp = new SendPacket(17652);
				sp.Pack8(2);
				sp.Pack8(2);
				sp.Pack32(0);
				byte[] bytes = global::System.Text.Encoding.GetEncoding(950).GetBytes(msg);
				if (bytes.Length > 0) sp.PackArray(bytes);
				p.Send(sp);
			}
			catch
			{
			}
		}

		public const byte WeaponMoldMaxForge = 10;

		public static bool IsWearableEquipment(Item item)
		{
			return item != null && item.ItemID != 0 && (byte)item.Wear_At >= 1 && (byte)item.Wear_At <= 6;
		}

		private static bool HasEquipModification(Item item)
		{
			return item != null && (item.Forge > 0 || item.SocketID != 0 || item.SewID != 0 || item.BombID != 0 || item.Damage > 0);
		}

		private static string FormatWearSlotName(eWearSlot slot)
		{
			switch ((byte)slot)
			{
				case 1: return "頭部";
				case 2: return "身體";
				case 3: return "武器";
				case 4: return "手部";
				case 5: return "披風";
				case 6: return "腳部";
				default: return "裝備";
			}
		}

		private static void SyncPlayerEquipState(Player r)
		{
			if (r == null) return;
			if (r._23_11Data != null)
			{
				r.Send(new SendPacket(r._23_11Data));
			}
			r.Send8_1(false);
		}

		public static string BuildEquipmentInspectMessage(Item target, string locLabel)
		{
			if (target == null || target.ItemID == 0)
			{
				return "[放大鏡] 找不到可鑑定的裝備。";
			}
			Equip eqView = target as Equip;
			if (eqView == null)
			{
				eqView = new Equip();
				eqView.CopyFrom(target);
			}
			string itemName = ResolveItemName(target.ItemID);
			string socketText = (target.SocketID != 0)
				? string.Format("{0}(#{1})", ResolveItemName(target.SocketID), target.SocketID)
				: "無";
			string sewText = (target.SewID != 0)
				? string.Format("{0}(#{1})", ResolveItemName(target.SewID), target.SewID)
				: "原始外觀";
			string durText = (target.Damage == 0)
				? "耐久良好(損壞0)"
				: string.Format("損壞度 {0}", target.Damage);
			byte specialStatus = (Item.SpecialStatusResolver != null) ? Item.SpecialStatusResolver(target.ItemID) : (byte)0;
			string passiveText;
			if (specialStatus == 182)
			{
				passiveText = "鍛造生命加成(狀態182)";
			}
			else if (specialStatus > 0)
			{
				passiveText = "特殊狀態#" + specialStatus;
			}
			else if (target.BombID != 0)
			{
				passiveText = "爆破強化#" + target.BombID;
			}
			else
			{
				passiveText = "無";
			}
			string prefix = string.IsNullOrEmpty(locLabel) ? "" : (locLabel + " ");
			return string.Format(
				"[放大鏡] {0}{1}｜鍛造:+{2}｜鑲嵌:{3}｜縫合外觀:{4}｜{5}｜爆擊:{6}｜抗封印:{7}｜被動:{8}",
				prefix, itemName, target.Forge, socketText, sewText, durText, eqView.Crit, eqView.Resist, passiveText);
		}

		public static string RestoreEquipmentItem(Item target)
		{
			if (target == null || target.ItemID == 0)
			{
				return "[還原寶盒] 找不到可還原的裝備。";
			}
			string itemName = ResolveItemName(target.ItemID);
			if (target.SewID != 0)
			{
				ushort oldSew = target.SewID;
				target.SewID = 0;
				return string.Format("[還原寶盒] 已將 {0} 的縫合外觀(#{1})還原為原始外觀！", itemName, oldSew);
			}
			target.Forge = 0;
			target.SocketID = 0;
			target.BombID = 0;
			return string.Format("[還原寶盒] 已清除 {0} 的鍛造／鑲嵌改造並恢復原始狀態！", itemName);
		}
	}
}
