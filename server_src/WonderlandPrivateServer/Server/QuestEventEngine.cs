using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using DataFiles;
using Game;
using Game.Code;
using Game.Maps;
using Network;
using Wonderland_Private_Server.ActionCodes;

namespace Server
{
	public static class QuestEventEngine
	{
		public sealed class EvBranch
		{
			public EvSub Head;
			public List<EvSub> Conditions = new List<EvSub>();
			public List<EvSubSub> Actions;

			public bool IsChoiceBranch
			{
				get
				{
					return Head != null && Head.words != null && Head.words.Length >= 2
						&& Head.words[0] > 0 && Head.words[0] < 1000
						&& Head.words[1] >= 30 && Head.words[1] <= 45;
				}
			}

			public ushort ChoiceGroupId
			{
				get { return (Head != null && Head.words != null && Head.words.Length >= 1) ? Head.words[0] : (ushort)0; }
			}

			public byte ChoiceByte
			{
				get { return (Head != null && Head.words != null && Head.words.Length >= 2) ? (byte)Head.words[1] : (byte)0; }
			}
		}

		public sealed class EventSession
		{
			public ushort MapId;
			public ushort ClickId;
			public EvNpc Npc;
			public EvEvent Event;
			public List<EvBranch> Branches;
			public EvBranch ActiveBranch;
			public int ActionIndex;
			public ushort PendingMenuGroupId;
			public bool WaitingDialog;
			public bool WaitingMenu;
			public bool WaitingBattle;
			public bool WaitingMiniGame;
			public byte MiniGameType;
			public int MiniGameResult = -1;
			public bool IgnoreNextMenuCloseAck;
			public bool ShowedInteraction;
			public bool MutatedState;
			public int ChainDepth;
			public ushort BattleGroupId;
			public uint BattleFlags;
			public List<EvBattleAlly> BattleAllies;
			public bool BattleNoFlee;
			public bool BattleMustLose;
			public bool BattleIsBoss;
			public DateTime UpdatedAt;
		}

		private static readonly ConcurrentDictionary<uint, EventSession> _sessions = new ConcurrentDictionary<uint, EventSession>();
		private static readonly ConcurrentDictionary<string, byte> _propStates = new ConcurrentDictionary<string, byte>();
		private static readonly ConcurrentDictionary<uint, Dictionary<int, int>> _dungeonVars = new ConcurrentDictionary<uint, Dictionary<int, int>>();
		private static readonly ConcurrentDictionary<uint, uint> _lastSceneEffects = new ConcurrentDictionary<uint, uint>();
		public static int MaxGatherCooldownMinutes = 5;
		private static readonly ConcurrentDictionary<string, DateTime> _gatherCooldowns = new ConcurrentDictionary<string, DateTime>();
		private static readonly Random _gatherRng = new Random();

		public static bool IsGatherMarkId(ushort markId)
		{
			return markId >= 11008 && markId <= 11043;
		}

		public static bool IsGatherCooldownActive(uint charId, ushort markId)
		{
			if (charId == 0 || markId == 0 || MaxGatherCooldownMinutes <= 0) return false;
			string key = charId + ":" + markId;
			DateTime expiresUtc;
			if (!_gatherCooldowns.TryGetValue(key, out expiresUtc))
			{
				return false;
			}
			if (DateTime.UtcNow < expiresUtc)
			{
				return true;
			}
			DateTime dummy;
			_gatherCooldowns.TryRemove(key, out dummy);
			return false;
		}

		public static void SetGatherCooldown(uint charId, ushort markId, int rawMinutes)
		{
			if (charId == 0 || markId == 0) return;
			string key = charId + ":" + markId;
			if (MaxGatherCooldownMinutes <= 0)
			{
				DateTime dummy;
				_gatherCooldowns.TryRemove(key, out dummy);
				return;
			}
			if (rawMinutes <= 0) return;
			int mins = Math.Min(rawMinutes, MaxGatherCooldownMinutes);
			_gatherCooldowns[key] = DateTime.UtcNow.AddMinutes(mins);
		}

		public static void ClearGatherCooldowns(uint charId)
		{
			if (charId == 0) return;
			string prefix = charId + ":";
			foreach (string key in _gatherCooldowns.Keys)
			{
				if (key != null && key.StartsWith(prefix, StringComparison.Ordinal))
				{
					DateTime dummy;
					_gatherCooldowns.TryRemove(key, out dummy);
				}
			}
		}

		private static byte ResolveGatherSkillMaxLevel(ushort skillId)
		{
			byte maxLv = SkillDatLoader.GetMaxLevel(skillId);
			return (maxLv > 0) ? maxLv : (byte)10;
		}

		public static ushort[] ResolveGatherPool(ushort resType, int tier, out ushort matchingSkillId)
		{
			switch (resType)
			{
				case 1:
					matchingSkillId = 15983;
					if (tier <= 1) return new ushort[] { 40008, 40012, 40014, 40007, 40011 };
					if (tier == 2) return new ushort[] { 40011, 40012, 40013, 40015, 40009, 40010 };
					return new ushort[] { 40016, 40013, 40015, 40027 };
				case 2:
					matchingSkillId = 15984;
					if (tier <= 1) return new ushort[] { 45005, 45001 };
					if (tier == 2) return new ushort[] { 45007, 45003, 45005 };
					return new ushort[] { 45006, 45002, 45008, 45004 };
				case 3:
					matchingSkillId = 15983;
					if (tier <= 1) return new ushort[] { 44001, 44004, 44005 };
					if (tier == 2) return new ushort[] { 42043, 44005, 42064 };
					if (tier == 3) return new ushort[] { 44002, 44006, 42043 };
					return new ushort[] { 44003, 44007, 42038 };
				case 4:
					matchingSkillId = 15985;
					return new ushort[] { 43001, 43002, 43003, 43004, 42043 };
				case 5:
					matchingSkillId = 15985;
					if (tier <= 1) return new ushort[] { 42008, 42038, 42024, 42028 };
					if (tier == 2) return new ushort[] { 42014, 42033, 42024, 42028 };
					if (tier == 3) return new ushort[] { 42020, 42014, 42058, 42056 };
					if (tier == 4) return new ushort[] { 42001, 42020, 42057 };
					return new ushort[] { 42005, 42054, 42055 };
				case 6:
					matchingSkillId = 15983;
					return new ushort[] { 47001, 47007 };
				case 7:
					matchingSkillId = 15983;
					if (tier <= 1) return new ushort[] { 60002, 60001 };
					return new ushort[] { 60002 };
				case 8:
					matchingSkillId = 15985;
					if (tier <= 1) return new ushort[] { 42050, 42051, 42058 };
					if (tier == 2) return new ushort[] { 42049, 42050, 42051 };
					return new ushort[] { 42049, 42047, 42048 };
				default:
					matchingSkillId = 0;
					return new ushort[0];
			}
		}

		public static bool TryGetLastSceneEffect(uint charId, out ushort effectType, out ushort effectId)
		{
			effectType = 0;
			effectId = 0;
			if (charId == 0) return false;
			uint packed;
			if (!_lastSceneEffects.TryGetValue(charId, out packed))
			{
				return false;
			}
			effectType = (ushort)((packed >> 16) & 0xFFFFu);
			effectId = (ushort)(packed & 0xFFFFu);
			return true;
		}

		public static bool GetActiveBattleContext(uint charId, out ushort groupId, out uint flags, out List<EvBattleAlly> allies)
		{
			groupId = 0;
			flags = 0u;
			allies = null;
			if (charId == 0) return false;
			EventSession session;
			if (!_sessions.TryGetValue(charId, out session) || session == null || !session.WaitingBattle)
			{
				return false;
			}
			groupId = session.BattleGroupId;
			flags = session.BattleFlags;
			allies = (session.BattleAllies != null) ? new List<EvBattleAlly>(session.BattleAllies) : new List<EvBattleAlly>();
			return true;
		}

		private static int MakeDungeonVarKey(ushort mapId, int varId)
		{
			return (((int)mapId) << 16) | (varId & 0xFFFF);
		}

		public static bool TryGetDungeonVar(uint charId, ushort mapId, int varId, out int value)
		{
			value = 0;
			if (charId == 0) return false;
			Dictionary<int, int> vars;
			if (!_dungeonVars.TryGetValue(charId, out vars) || vars == null)
			{
				return false;
			}
			lock (vars)
			{
				return vars.TryGetValue(MakeDungeonVarKey(mapId, varId), out value);
			}
		}

		public static int GetDungeonVar(uint charId, ushort mapId, int varId)
		{
			int val;
			return TryGetDungeonVar(charId, mapId, varId, out val) ? val : 0;
		}

		public static void SetDungeonVar(uint charId, ushort mapId, int varId, int value)
		{
			if (charId == 0) return;
			Dictionary<int, int> vars = _dungeonVars.GetOrAdd(charId, delegate(uint k) { return new Dictionary<int, int>(); });
			lock (vars)
			{
				vars[MakeDungeonVarKey(mapId, varId)] = value;
			}
		}

		public static int IncrementDungeonVar(uint charId, ushort mapId, int varId, int delta = 1)
		{
			if (charId == 0) return 0;
			Dictionary<int, int> vars = _dungeonVars.GetOrAdd(charId, delegate(uint k) { return new Dictionary<int, int>(); });
			lock (vars)
			{
				int key = MakeDungeonVarKey(mapId, varId);
				int cur;
				vars.TryGetValue(key, out cur);
				long sum = (long)cur + (long)delta;
				int next;
				if (sum < 0L) next = 0;
				else if (sum > (long)int.MaxValue) next = int.MaxValue;
				else next = (int)sum;
				vars[key] = next;
				return next;
			}
		}

		public static void ClearDungeonVars(uint charId)
		{
			if (charId == 0) return;
			Dictionary<int, int> removed;
			_dungeonVars.TryRemove(charId, out removed);
		}

		private static readonly Dictionary<ushort, byte> _supplementalStarRewards = new Dictionary<ushort, byte>
		{
			{ 13033, 1 }, // 被搶劫的祖孫倆 (北島 克蘭村 12002 EV#5/7)
			{ 10023, 1 }, // 小紅帽的故事 (北島 60001 EV#9)
			{ 13021, 1 }, // 山豬入夢記 (北島 克蘭村 12000 EV#17)
			{ 50021, 1 }, // 克蘭村玩家被煮湯事件 (北島 克蘭村 12000 EV#28)
			{ 13007, 2 }, // 尋找勇氣之石 (南島 基督村 11004 EV#8)
			{ 13025, 2 }, // 大教堂的異教徒 (南島 基督村 11015 EV#8)
			{ 13087, 2 }, // 小蘭的命運 (司徒華島 11077 EV#7/12)
			{ 14107, 1 }, // 大老鷹抓小貓咪 (南島 11198 EV#2/4)
			{ 12001, 1 }, // 小至的荷包蛋 (中國漁村 12100 EV#15)
			{ 13037, 1 }, // 瑪雅鬥球比賽 (瑪雅部落 12150 EV#14)
			{ 14003, 1 }, // 夏威夷躲避球 (夏威夷大島 60008 EV#16)
			{ 13063, 1 }, // 私奔的公主 (京都 12251 EV#5)
			{ 15083, 1 }, // 被遺忘的公主 (馬丘比丘 12656 EV#2)
			{ 16039, 1 }, // 米希亞的指示 (京都 12866 EV#2..6)
			{ 20021, 1 }, // 火星歷險 (火星 11164 EV#2)
			{ 40027, 1 }  // 拯救藍星人 (30014 EV#1)
		};

		public static byte GetSupplementalStarReward(ushort flagId)
		{
			byte qty;
			return _supplementalStarRewards.TryGetValue(flagId, out qty) ? qty : (byte)0;
		}

		public static int DecodeSigned24(ushort d4, uint dw1)
		{
			int hi16 = (short)(dw1 & 0xFFFFu);
			int lo8 = (d4 >> 8) & 0xFF;
			return (hi16 << 8) | lo8;
		}

		private static bool BranchGrantsItem(List<EvSubSub> actions, ushort itemId)
		{
			if (actions == null || itemId == 0) return false;
			for (int i = 0; i < actions.Count; i++)
			{
				EvSubSub a = actions[i];
				if (a == null) continue;
				if (a.dialogPtr == 1 && a.d1 == 1 && (a.d2 == 1 || a.d2 == 7) && a.d3 == itemId)
				{
					int delta = ((short)a.d4) >> 8;
					if (a.d2 == 1 && delta == 0) delta = 1;
					if (delta > 0) return true;
				}
				else if (a.dialogPtr == 1 && (a.d1 == 10 || a.d1 == 11) && a.d2 == itemId)
				{
					return true;
				}
			}
			return false;
		}

		private static void Log(string msg)
		{
			try
			{
				File.AppendAllText(global::System.ServerLog.LogPath("_quest_debug.log"),
					string.Format("[{0}] {1}\r\n", DateTime.Now.ToString("HH:mm:ss"), msg));
			}
			catch
			{
			}
		}

		public static List<EvBranch> ParseBranches(EvEvent ev)
		{
			List<EvBranch> result = new List<EvBranch>();
			if (ev == null || ev.subs == null || ev.subs.Count == 0)
			{
				return result;
			}
			for (int i = 0; i < ev.subs.Count; i++)
			{
				EvSub sub = ev.subs[i];
				if (sub == null || sub.items == null || sub.items.Count == 0)
				{
					continue;
				}
				EvBranch branch = new EvBranch();
				branch.Head = sub;
				branch.Actions = sub.items;
				branch.Conditions.Add(sub);

				int condCount = (sub.words != null && sub.words.Length >= 6) ? (sub.words[5] >> 8) : 1;
				if (condCount < 1) condCount = 1;
				int extra = 0;
				while (extra < condCount - 1 && i + 1 < ev.subs.Count)
				{
					EvSub next = ev.subs[i + 1];
					if (next == null || (next.items != null && next.items.Count > 0))
					{
						break;
					}
					branch.Conditions.Add(next);
					i++;
					extra++;
				}
				result.Add(branch);
			}
			return result;
		}

		private static bool CompareOp(int actual, int op, int target)
		{
			switch (op)
			{
				case 1: return actual < target;
				case 2: return actual > target;
				case 3: return actual <= target;
				case 4: return actual >= target;
				case 5: return actual == target;
				case 6: return actual != target;
				default: return target == 0 ? (actual != 0) : (actual == target);
			}
		}

		private static int CountInventoryItem(Player p, ushort itemId)
		{
			if (p == null || p.Inv == null || itemId == 0) return 0;
			int total = 0;
			for (byte slot = 1; slot <= 50; slot++)
			{
				InvItem item = p.Inv[slot];
				if (item != null && item.ItemID == itemId && item.Ammt > 0)
				{
					total += item.Ammt;
				}
			}
			return total;
		}

		private static void RemoveInventoryItem(Player p, ushort itemId, int qtyToRemove)
		{
			if (p == null || p.Inv == null || itemId == 0 || qtyToRemove <= 0) return;
			int rem = qtyToRemove;
			for (byte slot = 1; slot <= 50 && rem > 0; slot++)
			{
				InvItem item = p.Inv[slot];
				if (item != null && item.ItemID == itemId && item.Ammt > 0)
				{
					byte take = (byte)Math.Min(rem, (int)item.Ammt);
					p.Inv.RemoveItem(slot, take, true);
					rem -= take;
				}
			}
		}

		private static ushort SafeMapId(Player p)
		{
			if (p == null || p.CurMap == null) return 0;
			uint id = p.CurMap.MapID;
			return (id > 0u && id <= (uint)ushort.MaxValue) ? (ushort)id : (ushort)0;
		}

		public static bool EvaluateCondition(Player p, EvSub cond)
		{
			return EvaluateCondition(p, cond, SafeMapId(p), true);
		}

		public static bool EvaluateCondition(Player p, EvSub cond, ushort mapId, bool evalPropState)
		{
			if (p == null || cond == null || cond.words == null || cond.words.Length < 4)
			{
				return false;
			}
			try
			{
				ushort w0 = cond.words[0];
				ushort w1 = cond.words[1];
				ushort w2 = cond.words[2];
				ushort w3 = cond.words[3];
				int op = w3 & 0xFF;
				int target = (w3 >> 8) & 0xFF;

				if (w0 == 0 || (w0 < 1000 && w1 >= 30 && w1 <= 45))
				{
					return true;
				}

				// Pitfall #4: MUST include w0 == 1 and w0 == 2 for breakable quest props (e.g. map 12002 clickId=1 jar)
				if (w0 < 1000 && w1 == 3)
				{
					if (!evalPropState) return true;
					int propVal = (int)GetPropState(p, mapId, w0);
					return CompareOp(propVal, op, target);
				}

				if (w0 >= 1000)
				{
					// Q-03: Golden 12 Houses (MarkID 50359) solo always-on override
					if (w0 == 50359 && TaskManager.AlwaysAllowScheduledEvents)
					{
						if (w1 == 2)
						{
							return false;
						}
						if (w1 == 1 || w1 == 5)
						{
							int effectiveVal = p.GetQuestFlag(w0);
							if (effectiveVal == 0) effectiveVal = 1;
							return CompareOp(effectiveVal, op, target);
						}
						return true;
					}
					if (IsGatherMarkId(w0) && w2 == 0 && w3 == 0 && (w1 == 1 || w1 == 2))
					{
						bool onCd = IsGatherCooldownActive(p.CharID, w0);
						return (w1 == 1) ? onCd : !onCd;
					}
					if (w1 == 2)
					{
						return !p.HasQuestFlag(w0);
					}
					if (w1 == 1 || w1 == 5)
					{
						int curVal = p.GetQuestFlag(w0);
						// In eve.Emg, w1=1/5 with op=1(<) or op=3(<=) and target>0 tests an ACTIVE quest flag (1..target-1);
						// unset flags (curVal==0) are matched via w1=2 (!HasQuestFlag) or op=5,target=0 (curVal==0).
						if ((op == 1 || op == 3) && target > 0 && curVal == 0)
						{
							return false;
						}
						return CompareOp(curVal, op, target);
					}
					return true;
				}

				// Verified across 30000+ dungeon maps: w0=1..999, w1=1, w2=0, op!=0 checks DungeonVar(w0) (default 0)
				if (mapId >= 30000 && w0 >= 1 && w0 <= 999 && w1 == 1 && w2 == 0 && op != 0)
				{
					int varVal = GetDungeonVar(p.CharID, mapId, (int)w0);
					return CompareOp(varVal, op, target);
				}

				if (w0 == 1)
				{
					if (w1 == 0 && w2 == 0)
					{
						if (op == 0) return true;
						int freeSlots = (p.Inv != null) ? p.Inv.unFilledCount : 0;
						return CompareOp(freeSlots, op, target);
					}
					if (w1 == 1)
					{
						if (w2 >= 10000)
						{
							int count = CountInventoryItem(p, w2);
							return CompareOp(count, op, target);
						}
						// Q-02: explicit player level requirement when w2 < 10000
						if (op != 0 && target > 0)
						{
							return CompareOp((int)p.Level, op, target);
						}
						if (w2 > 0 && w2 <= 255 && op == 0)
						{
							return (int)p.Level >= (int)w2;
						}
						return true;
					}
					if (w1 == 2)
					{
						if (op == 0) return true;
						int goldTarget = target | ((cond.words.Length >= 5 ? (int)cond.words[4] : 0) << 8);
						int curGold = (p.Gold > (uint)int.MaxValue) ? int.MaxValue : (int)p.Gold;
						return CompareOp(curGold, op, goldTarget);
					}
					if (w1 == 4 && w2 >= 10000)
					{
						bool hasVeh = (p.ActiveVehicleId == w2) || (CountInventoryItem(p, w2) > 0);
						if (op == 6) return !hasVeh;
						if (op == 5 || op == 0) return hasVeh;
						return CompareOp(hasVeh ? 1 : 0, op, target);
					}
					if (w1 == 5 && w2 >= 10000)
					{
						// Q-02: equipped specific item check
						bool isEquipped = (p.Eqs != null) && p.Eqs.IsEquipped(w2);
						if (op == 6) return !isEquipped;
						if (op == 5 || op == 0) return isEquipped;
						return CompareOp(isEquipped ? 1 : 0, op, target);
					}
					if (w1 == 6)
					{
						// Q-02: player reborn status check
						int rebornVal = p.Reborn ? 1 : 0;
						if (op == 0)
						{
							return p.Reborn;
						}
						return CompareOp(rebornVal, op, target);
					}
					if (w1 == 7)
					{
						// Q-02: player gold requirement check
						int curGold = (p.Gold > (uint)int.MaxValue) ? int.MaxValue : (int)p.Gold;
						if (w2 > 0)
						{
							if (op == 0) return p.Gold >= (uint)w2;
							return CompareOp(curGold, op, (int)w2);
						}
						if (op != 0 && target > 0)
						{
							return CompareOp(curGold, op, target);
						}
						return true;
					}
					if (w1 == 8)
					{
						// Q-02: player gender check (1=Male, 2=Female)
						int gender = 0;
						if (p.Body == BodyStyle.Small_Male || p.Body == BodyStyle.Big_Male) gender = 1;
						else if (p.Body == BodyStyle.Small_Female || p.Body == BodyStyle.Big_Female) gender = 2;
						if (op == 0)
						{
							return (w2 == 0) ? true : (gender == (int)w2);
						}
						int cmpTarget = (target > 0) ? target : (int)w2;
						return CompareOp(gender, op, cmpTarget);
					}
					if (w1 == 9)
					{
						// Q-02: player element affinity check (1=Earth, 2=Water, 3=Fire, 4=Wind)
						int elem = (int)p.Element;
						if (op == 0)
						{
							return (w2 == 0) ? true : (elem == (int)w2);
						}
						int cmpTarget = (target > 0) ? target : (int)w2;
						return CompareOp(elem, op, cmpTarget);
					}
					if (w1 == 10)
					{
						// Q-02: player reborn job check
						int jobVal = (int)p.Job;
						if (op == 0)
						{
							return (w2 == 0) ? (jobVal > 0) : (jobVal == (int)w2);
						}
						int cmpTarget = (target > 0) ? target : (int)w2;
						return CompareOp(jobVal, op, cmpTarget);
					}
					return true;
				}

				if (w0 == 2)
				{
					if (w1 == 5)
					{
						if (op == 0) return true;
						int freeTeamSlots = p.FreePetSlots;
						return CompareOp(freeTeamSlots, op, target);
					}
					if (w1 == 1)
					{
						if (w2 >= 10000)
						{
							bool hasPet = p.HasPet(w2);
							if (op == 0) return hasPet;
							return CompareOp(hasPet ? 1 : 0, op, target);
						}
						if (op == 0) return true;
						return CompareOp(p.PetCount, op, target);
					}
					if (w1 == 2)
					{
						if (w2 >= 10000)
						{
							bool notHasPet = !p.HasPet(w2);
							if (op == 0) return notHasPet;
							return CompareOp(notHasPet ? 1 : 0, op, target);
						}
						if (op == 0) return true;
						int hasActive = (p.GetActivePet() != null) ? 1 : 0;
						return CompareOp(hasActive, op, target);
					}
					if (w1 == 6)
					{
						if (op == 0) return true;
						if (w2 == 0)
						{
							// eve.Emg (2,6): active pet NpcID comparison (val16 = ((w4 & 0xFF) << 8) | target, op=5 == / op=6 !=)
							int targetNpcId = target | ((cond.words.Length >= 5 ? (int)cond.words[4] : 0) << 8);
							PetData activePet = p.GetActivePet();
							int activeNpcId = (activePet != null) ? (int)activePet.NpcID : 0;
							return CompareOp(activeNpcId, op, targetNpcId);
						}
						PetData targetPet6 = p.GetPetByNpcId(w2);
						int amity6 = (targetPet6 != null) ? (int)targetPet6.Amity : 0;
						return CompareOp(amity6, op, target);
					}
					if (w1 == 7)
					{
						// eve.Emg (2,7): companion amity comparison (e.g. w2=14242 op=2 target=79, w2=12148 op=4 target=90)
						if (op == 0) return true;
						PetData targetPet = (w2 >= 10000) ? p.GetPetByNpcId(w2) : p.GetActivePet();
						int amity = (targetPet != null) ? (int)targetPet.Amity : 0;
						return CompareOp(amity, op, target);
					}
					if (w1 == 9)
					{
						if (w2 >= 10000)
						{
							// Verified across 147 eve.Emg entries (e.g. 12052 ev=9 Nise 14081, 11016 ev=3 Robinson 12178):
							// (2, 9, NpcID) checks that the companion is NOT currently in the party (can recruit/rejoin)
							bool notHasComp = !p.HasPet(w2);
							if (op == 0) return notHasComp;
							return CompareOp(notHasComp ? 1 : 0, op, target);
						}
						if (op == 0) return true;
						int hasActive = (p.GetActivePet() != null) ? 1 : 0;
						return CompareOp(hasActive, op, target);
					}
					return true;
				}

				// Q-01: dungeon counter condition (w0=3..999, w1!=3). Uninitialized falls back to true.
				if (w0 >= 3 && w0 <= 999 && w1 != 3)
				{
					int varVal;
					if (!TryGetDungeonVar(p.CharID, mapId, (int)w0, out varVal))
					{
						return true;
					}
					return CompareOp(varVal, op, target);
				}

				return true;
			}
			catch (Exception ex)
			{
				Log("EvaluateCondition error: " + ex.Message);
				return false;
			}
		}

		public static bool EvaluateBranchConditions(Player p, EvBranch branch)
		{
			return EvaluateBranchConditions(p, branch, SafeMapId(p), true);
		}

		public static bool EvaluateBranchConditions(Player p, EvBranch branch, ushort mapId, bool evalPropState)
		{
			if (p == null || branch == null || branch.Conditions == null) return false;
			for (int i = 0; i < branch.Conditions.Count; i++)
			{
				if (!EvaluateCondition(p, branch.Conditions[i], mapId, evalPropState))
				{
					return false;
				}
			}
			return true;
		}

		public static bool HasBattleSubStep(List<EvBranch> branches)
		{
			if (branches == null) return false;
			for (int i = 0; i < branches.Count; i++)
			{
				EvBranch b = branches[i];
				if (b == null || b.Actions == null) continue;
				for (int j = 0; j < b.Actions.Count; j++)
				{
					if (b.Actions[j] != null && b.Actions[j].dialogPtr == 4)
					{
						return true;
					}
				}
			}
			return false;
		}

		public static bool IsBattleResultBranch(EvBranch b, out bool isWin)
		{
			isWin = false;
			if (b == null || b.Head == null || b.Head.words == null || b.Head.words.Length < 4)
			{
				return false;
			}
			ushort w0 = b.Head.words[0];
			ushort w1 = b.Head.words[1];
			ushort w2 = b.Head.words[2];
			ushort w3 = b.Head.words[3];
			if (w0 >= 1 && w0 < 1000 && (w1 == 1 || w1 == 2) && w2 == 0 && w3 == 0)
			{
				isWin = (w1 == 1);
				return true;
			}
			return false;
		}

		public static byte GetMiniGameTypeMask(List<EvBranch> branches)
		{
			byte mask = 0;
			if (branches == null) return mask;
			for (int i = 0; i < branches.Count; i++)
			{
				EvBranch b = branches[i];
				if (b == null || b.Actions == null) continue;
				for (int j = 0; j < b.Actions.Count; j++)
				{
					EvSubSub act = b.Actions[j];
					if (act != null && act.dialogPtr == 9 && act.d1 >= 1 && act.d1 <= 5)
					{
						mask |= (byte)(1 << (act.d1 - 1));
					}
				}
			}
			return mask;
		}

		private static bool IsMiniGameResultCondition(EvBranch b, int condIdx, byte mgMask)
		{
			if (mgMask == 0 || b == null || b.Conditions == null || condIdx < 0 || condIdx >= b.Conditions.Count)
			{
				return false;
			}
			EvSub cond = b.Conditions[condIdx];
			if (cond == null || cond.words == null || cond.words.Length < 4)
			{
				return false;
			}
			ushort w0 = cond.words[0];
			ushort w1 = cond.words[1];
			ushort w2 = cond.words[2];
			if (w0 < 1 || w0 > 5 || w1 != 0 || w2 != 0)
			{
				return false;
			}
			if ((mgMask & (byte)(1 << (w0 - 1))) == 0)
			{
				return false;
			}
			if (w0 == 1 && condIdx != 0)
			{
				return false;
			}
			return true;
		}

		public static bool IsMiniGameResultBranch(EvBranch b, byte mgMask)
		{
			if (mgMask == 0 || b == null || b.Conditions == null)
			{
				return false;
			}
			for (int i = 0; i < b.Conditions.Count; i++)
			{
				if (IsMiniGameResultCondition(b, i, mgMask))
				{
					return true;
				}
			}
			return false;
		}

		private static bool EvaluateMiniGameResultCondition(EvSub cond, int result)
		{
			if (cond == null || cond.words == null || cond.words.Length < 4)
			{
				return false;
			}
			ushort w3 = cond.words[3];
			int op = w3 & 0xFF;
			int target = (w3 >> 8) & 0xFF;
			return (op == 0) ? (result == 0) : CompareOp(result, op, target);
		}

		public static EvBranch FindMatchingMiniGameResultBranch(Player p, List<EvBranch> branches, ushort mapId, byte miniGameType, int result)
		{
			if (p == null || branches == null || miniGameType < 1 || miniGameType > 5)
			{
				return null;
			}
			byte typeBit = (byte)(1 << (miniGameType - 1));
			for (int i = 0; i < branches.Count; i++)
			{
				EvBranch b = branches[i];
				if (b == null || b.IsChoiceBranch || b.Conditions == null || b.Conditions.Count == 0)
				{
					continue;
				}
				if (!IsMiniGameResultBranch(b, typeBit))
				{
					continue;
				}
				bool condOk = true;
				for (int c = 0; c < b.Conditions.Count; c++)
				{
					EvSub cond = b.Conditions[c];
					if (IsMiniGameResultCondition(b, c, typeBit))
					{
						if (!EvaluateMiniGameResultCondition(cond, result))
						{
							condOk = false;
							break;
						}
					}
					else if (!EvaluateCondition(p, cond, mapId, true))
					{
						condOk = false;
						break;
					}
				}
				if (condOk)
				{
					return b;
				}
			}
			return null;
		}

		public static EvBranch FindMatchingClickBranch(Player p, List<EvBranch> branches)
		{
			return FindMatchingClickBranch(p, branches, 0, 0, -1);
		}

		public static EvBranch FindMatchingClickBranch(Player p, List<EvBranch> branches, int startIndex)
		{
			return FindMatchingClickBranch(p, branches, startIndex, 0, -1);
		}

		private static bool IsPureStateSetupBranch(EvBranch b)
		{
			if (b == null || b.Actions == null || b.Actions.Count == 0) return false;
			bool hasMutation = false;
			for (int i = 0; i < b.Actions.Count; i++)
			{
				EvSubSub ss = b.Actions[i];
				if (ss == null) continue;
				// Interactive or terminating actions: dialog, menu, battle, shop, cutscene, minigame, warp
				if (ss.dialogPtr == 4 || ss.dialogPtr == 7 || ss.dialogPtr == 8 || ss.dialogPtr == 9) return false;
				if (ss.dialogPtr == 1 && (ss.d1 == 2 || ss.d1 == 3)) return false;
				if (ss.dialogPtr == 2 && (ss.d2 == 1 || ss.d2 == 6)) return false;
				if (ss.dialogPtr == 5 || ss.dialogPtr == 17 || ss.dialogPtr == 14) hasMutation = true;
			}
			return hasMutation;
		}

		internal static int GetBranchSpecificity(EvBranch b)
		{
			if (b == null || b.Conditions == null || b.Conditions.Count == 0) return 0;
			int score = 0;
			for (int i = 0; i < b.Conditions.Count; i++)
			{
				EvSub cond = b.Conditions[i];
				if (cond == null || cond.words == null || cond.words.Length < 4) continue;
				ushort w0 = cond.words[0];
				ushort w1 = cond.words[1];
				if (w0 == 0 || (w0 < 1000 && w1 >= 30 && w1 <= 45)) continue;
				score++;
			}
			return score;
		}

		internal static EvBranch FindMatchingClickBranch(Player p, List<EvBranch> branches, int startIndex, byte activeMiniGameType, int activeMiniGameResult, ushort mapId = 0)
		{
			if (p == null || branches == null) return null;
			if (startIndex < 0) startIndex = 0;
			bool hasBattle = HasBattleSubStep(branches);
			byte mgMask = GetMiniGameTypeMask(branches);
			if (mapId == 0) mapId = SafeMapId(p);
			EvBranch bestMatch = null;
			int bestScore = -1;
			for (int i = startIndex; i < branches.Count; i++)
			{
				EvBranch b = branches[i];
				if (b == null || b.IsChoiceBranch) continue;
				if (hasBattle)
				{
					bool dummyWin;
					if (IsBattleResultBranch(b, out dummyWin)) continue;
				}
				if (mgMask != 0 && IsMiniGameResultBranch(b, mgMask))
				{
					if (activeMiniGameResult < 0)
					{
						continue;
					}
					bool condOk = true;
					if (b.Conditions == null || b.Conditions.Count == 0)
					{
						condOk = false;
					}
					else
					{
						for (int c = 0; c < b.Conditions.Count; c++)
						{
							EvSub cond = b.Conditions[c];
							if (IsMiniGameResultCondition(b, c, mgMask))
							{
								if (cond.words[0] != activeMiniGameType || !EvaluateMiniGameResultCondition(cond, activeMiniGameResult))
								{
									condOk = false;
									break;
								}
							}
							else if (!EvaluateCondition(p, cond, mapId, true))
							{
								condOk = false;
								break;
							}
						}
					}
					if (condOk)
					{
						int score = GetBranchSpecificity(b);
						if (bestMatch == null || score > bestScore)
						{
							bestMatch = b;
							bestScore = score;
						}
					}
					continue;
				}
				if (EvaluateBranchConditions(p, b, mapId, true))
				{
					// Pure state-setup prefixes (e.g. resetting a stale quiz flag before chaining to the dialog branch)
					// must execute in top-to-bottom order rather than being skipped by a later interactive branch.
					if (bestMatch == null && IsPureStateSetupBranch(b))
					{
						return b;
					}
					int score = GetBranchSpecificity(b);
					if (bestMatch == null || score > bestScore)
					{
						bestMatch = b;
						bestScore = score;
					}
				}
			}
			return bestMatch;
		}

		private static bool HasExplicitEmptyChoiceSub(EvEvent ev, ushort groupId, byte choiceByte)
		{
			if (ev == null || ev.subs == null || groupId == 0) return false;
			for (int i = 0; i < ev.subs.Count; i++)
			{
				EvSub sub = ev.subs[i];
				if (sub == null || sub.words == null || sub.words.Length < 3) continue;
				if (sub.words[0] == groupId && sub.words[1] == (ushort)choiceByte && sub.words[2] == 0)
				{
					if (sub.items == null || sub.items.Count == 0)
					{
						return true;
					}
				}
			}
			return false;
		}

		public static EvBranch FindMatchingBattleResultBranch(Player p, List<EvBranch> branches, bool won)
		{
			if (p == null || branches == null) return null;
			EvBranch bestMatch = null;
			int bestScore = -1;
			for (int i = 0; i < branches.Count; i++)
			{
				EvBranch b = branches[i];
				bool isWin;
				if (!IsBattleResultBranch(b, out isWin) || isWin != won) continue;
				bool condOk = true;
				if (b.Conditions != null)
				{
					for (int c = 1; c < b.Conditions.Count; c++)
					{
						if (!EvaluateCondition(p, b.Conditions[c]))
						{
							condOk = false;
							break;
						}
					}
				}
				if (condOk)
				{
					int score = GetBranchSpecificity(b);
					if (bestMatch == null || score > bestScore)
					{
						bestMatch = b;
						bestScore = score;
					}
				}
			}
			return bestMatch;
		}

		public static EvBranch FindMatchingChoiceBranch(Player p, List<EvBranch> branches, ushort menuGroupId, byte choiceByte)
		{
			if (p == null || branches == null) return null;
			EvBranch exactBest = null;
			int exactBestScore = -1;
			EvBranch fallback = null;
			int fallbackBestScore = -1;
			for (int i = 0; i < branches.Count; i++)
			{
				EvBranch b = branches[i];
				if (b == null || !b.IsChoiceBranch || b.ChoiceByte != choiceByte) continue;
				if (!EvaluateBranchConditions(p, b)) continue;
				int score = GetBranchSpecificity(b);
				if (menuGroupId != 0 && b.ChoiceGroupId == menuGroupId)
				{
					if (exactBest == null || score > exactBestScore)
					{
						exactBest = b;
						exactBestScore = score;
					}
				}
				else if (fallback == null || score > fallbackBestScore)
				{
					fallback = b;
					fallbackBestScore = score;
				}
			}
			return exactBest ?? fallback;
		}

		public static void ClearSession(uint charId)
		{
			EventSession removed;
			_sessions.TryRemove(charId, out removed);
		}

		private static void SafeUnlockDialog(Player p)
		{
			if (p == null) return;
			try
			{
				ClearSession(p.CharID);
				p.Send(Tools.FromFormat("bb", 20, 8));
				AC32._lastDialog[p.CharID] = DateTime.Now;
			}
			catch (Exception ex)
			{
				Log("SafeUnlockDialog error: " + ex.Message);
			}
		}

		private static void SafeUnlockDialogPreservingBattle(Player p)
		{
			if (p == null) return;
			try
			{
				EventSession existing;
				if (_sessions.TryGetValue(p.CharID, out existing) && existing != null && !existing.WaitingBattle)
				{
					ClearSession(p.CharID);
				}
				p.Send(Tools.FromFormat("bb", 20, 8));
				AC32._lastDialog[p.CharID] = DateTime.Now;
			}
			catch (Exception ex)
			{
				Log("SafeUnlockDialogPreservingBattle error: " + ex.Message);
			}
		}

		public static void ClearPlayerState(uint charId)
		{
			ClearSession(charId);
			ClearDungeonVars(charId);
			ClearGatherCooldowns(charId);
			uint dummyFx;
			_lastSceneEffects.TryRemove(charId, out dummyFx);
			string prefix = charId + ":";
			foreach (string key in _propStates.Keys)
			{
				if (key != null && key.StartsWith(prefix, StringComparison.Ordinal))
				{
					byte dummy;
					_propStates.TryRemove(key, out dummy);
				}
			}
			try
			{
				ushort dGroup;
				AC20._lastShopGroupId.TryRemove(charId, out dGroup);
				byte dKind;
				AC20._lastShopKind.TryRemove(charId, out dKind);
				DateTime dDt;
				AC32._lastDialog.TryRemove(charId, out dDt);
				AC57.ClearActiveMiniGame(charId);
				AC71.ClearFlipCardSession(charId);
			}
			catch
			{
			}
		}

		// Matches aLogin.exe FUN_00872bcc (0x00872bcc): Npc.Type 6, 9, 10 use server-controlled +0x11f frame state
		public static bool IsStatefulPropType(byte npcType)
		{
			return npcType == 6 || npcType == 9 || npcType == 10;
		}

		private static string PropStateKey(uint charId, ushort mapId, ushort clickId)
		{
			return charId + ":" + mapId + ":" + clickId;
		}

		public static void SetPropState(Player p, ushort mapId, ushort clickId, byte state)
		{
			if (p == null || p.CharID == 0 || clickId == 0) return;
			_propStates[PropStateKey(p.CharID, mapId, clickId)] = state;
		}

		public static void SendPropState(Player p, ushort clickId, byte state)
		{
			if (p == null || clickId == 0) return;
			// RECV AC=22, sub=1 (0x007fbc60): sets npc[clickId]+0x11f = state and plays smash SFX if 0->1
			p.Send(Tools.FromFormat("bbWb", 22, 1, clickId, state));
		}

		public static void SendPropVisibility(Player p, ushort clickId, bool show, ushort seconds)
		{
			if (p == null || clickId == 0) return;
			// RECV AC=22, sub=10 (hide: 0x006d94f9) / sub=11 (show: 0x006d957d)
			p.Send(Tools.FromFormat("bbWW", 22, show ? (byte)11 : (byte)10, clickId, seconds));
		}

		public static byte GetPropState(Player p, ushort mapId, ushort clickId)
		{
			if (p == null || mapId == 0 || clickId == 0) return 0;
			byte cached;
			if (p.CharID != 0 && _propStates.TryGetValue(PropStateKey(p.CharID, mapId, clickId), out cached))
			{
				return cached;
			}
			EvNpc npc = EveEventLoader.GetNpc(mapId, clickId);
			if (npc == null || npc.ev == null) return 0;

			for (int i = 0; i < npc.ev.Count; i++)
			{
				EvEvent ev = EveEventLoader.GetEvent(mapId, npc.ev[i]);
				if (ev == null || ev.subs == null) continue;
				List<EvBranch> branches = ParseBranches(ev);
				bool hasExplicitBreakAction = false;
				bool anyExplicitBreakReady = false;
				bool hasPropIntactCond = false;

				for (int bIdx = 0; bIdx < branches.Count; bIdx++)
				{
					EvBranch b = branches[bIdx];
					if (b == null || b.IsChoiceBranch) continue;

					if (BranchHasPropIntactCondition(b, clickId))
					{
						hasPropIntactCond = true;
					}

					bool setsBroken = false;
					if (b.Actions != null)
					{
						for (int aIdx = 0; aIdx < b.Actions.Count; aIdx++)
						{
							EvSubSub act = b.Actions[aIdx];
							if (act != null && act.dialogPtr == 2 && act.d2 == 5
								&& (act.d1 == clickId || act.d1 == 0) && (((short)act.d4) >> 8) == 1)
							{
								setsBroken = true;
								break;
							}
						}
					}
					if (setsBroken)
					{
						hasExplicitBreakAction = true;
						if (EvaluateBranchConditions(p, b, mapId, false))
						{
							anyExplicitBreakReady = true;
						}
					}
				}

				if (hasExplicitBreakAction)
				{
					if (!anyExplicitBreakReady && p.HasUnlock(mapId, ev.clickID))
					{
						return 1;
					}
				}
				else if (hasPropIntactCond && p.HasUnlock(mapId, ev.clickID))
				{
					return 1;
				}
			}
			return 0;
		}

		private static bool BranchHasPropIntactCondition(EvBranch b, ushort clickId)
		{
			if (b == null || b.Conditions == null || clickId == 0) return false;
			for (int c = 0; c < b.Conditions.Count; c++)
			{
				EvSub cond = b.Conditions[c];
				if (cond == null || cond.words == null || cond.words.Length < 4) continue;
				if (cond.words[0] == clickId && cond.words[1] == 3)
				{
					int op = cond.words[3] & 0xFF;
					int target = cond.words[3] >> 8;
					if (op == 5 && target == 0) return true;
				}
			}
			return false;
		}

		public static void SendInitialPropStates(Player p, ushort mapId)
		{
			if (p == null || mapId == 0) return;
			try
			{
				EvMap evMap = EveEventLoader.GetMap(mapId);
				if (evMap == null || evMap.npcs == null) return;
				foreach (EvNpc npc in evMap.npcs.Values)
				{
					if (npc == null || npc.clickId == 0) continue;
					NpcInfo info = NpcDatLoader.Get(npc.npcId);
					if (info == null || !IsStatefulPropType(info.Type)) continue;
					byte state = GetPropState(p, mapId, npc.clickId);
					SendPropState(p, npc.clickId, state);
				}
			}
			catch (Exception ex)
			{
				Log(string.Format("SendInitialPropStates error map={0}: {1}", mapId, ex.Message));
			}
		}

		public static void ApplyPreEvents(Player p, ushort mapId)
		{
			if (p == null || mapId == 0) return;
			try
			{
				List<EvEvent> preEvents = EveEventLoader.GetPreEvents(mapId);
				if (preEvents == null || preEvents.Count == 0) return;

				for (int i = 0; i < preEvents.Count; i++)
				{
					try
					{
						EvEvent ev = preEvents[i];
						if (ev == null || ev.subs == null) continue;
						List<EvBranch> branches = ParseBranches(ev);
						for (int bIdx = 0; bIdx < branches.Count; bIdx++)
						{
							EvBranch b = branches[bIdx];
							if (b == null || b.IsChoiceBranch || b.Actions == null) continue;
							if (!EvaluateBranchConditions(p, b, mapId, true)) continue;

							for (int aIdx = 0; aIdx < b.Actions.Count; aIdx++)
							{
								EvSubSub ss = b.Actions[aIdx];
								if (ss == null) continue;
								if (ss.dialogPtr == 2 && (ss.d2 == 2 || ss.d2 == 3) && ss.d1 > 0)
								{
									bool show = (ss.d2 == 3);
									ushort sec = (((short)ss.d4 >> 8) < 0 || ss.d3 == 0) ? (ushort)0xFFFF : ss.d3;
									SendPropVisibility(p, ss.d1, show, sec);
								}
								else if (ss.dialogPtr == 2 && ss.d2 == 5 && ss.d1 > 0)
								{
									byte propState = (byte)((ss.d4 >> 8) & 0xFF);
									SetPropState(p, mapId, ss.d1, propState);
									SendPropState(p, ss.d1, propState);
								}
							}
						}
					}
					catch (Exception evEx)
					{
						Log(string.Format("ApplyPreEvents item error map={0} idx={1}: {2}", mapId, i, evEx.Message));
					}
				}
			}
			catch (Exception ex)
			{
				Log(string.Format("ApplyPreEvents error map={0}: {1}", mapId, ex.Message));
			}
		}

		public static bool StartDoorInteraction(Player p, ushort mapId, ushort doorId)
		{
			if (p == null) return false;
			try
			{
				if (BattleManager.IsInBattle(p.CharID))
				{
					Log(string.Format("StartDoor blocked (in battle) char={0} map={1} door={2}", p.CharID, mapId, doorId));
					SafeUnlockDialogPreservingBattle(p);
					return false;
				}
				if (mapId == 0 || doorId == 0)
				{
					SafeUnlockDialog(p);
					return false;
				}
				EvNpc door = EveEventLoader.GetDoor(mapId, doorId);
				if (door == null || door.ev == null || door.ev.Count == 0)
				{
					Log(string.Format("StartDoor map={0} door={1} -> door/ev missing -> 20,8", mapId, doorId));
					SafeUnlockDialog(p);
					return false;
				}
				return StartNpcInteraction(p, mapId, doorId, door);
			}
			catch (Exception ex)
			{
				Log(string.Format("StartDoor error char={0} map={1} door={2}: {3}", p.CharID, mapId, doorId, ex.Message));
				SafeUnlockDialog(p);
				return false;
			}
		}

		public static bool StartNpcInteraction(Player p, ushort mapId, ushort clickId, EvNpc npc)
		{
			if (p == null) return false;
			try
			{
				if (BattleManager.IsInBattle(p.CharID))
				{
					Log(string.Format("Start blocked (in battle) char={0} map={1} click={2}", p.CharID, mapId, clickId));
					SafeUnlockDialogPreservingBattle(p);
					return false;
				}
				EventSession prevSession;
				if (_sessions.TryGetValue(p.CharID, out prevSession) && prevSession != null && prevSession.WaitingMiniGame)
				{
					byte prevMiniType;
					if (AC57.HasActiveMiniGame(p.CharID, out prevMiniType))
					{
						AC57.ClearActiveMiniGame(p.CharID);
					}
				}
				if (npc == null || npc.ev == null || npc.ev.Count == 0)
				{
					Log(string.Format("Start map={0} click={1} -> npc/ev missing -> 20,8", mapId, clickId));
					SafeUnlockDialog(p);
					return false;
				}

				EvEvent chosenEvent = null;
				List<EvBranch> chosenBranches = null;
				EvBranch chosenBranch = null;

				for (int i = 0; i < npc.ev.Count; i++)
				{
					EvEvent ev = EveEventLoader.GetEvent(mapId, npc.ev[i]);
					if (ev == null || ev.subs == null || ev.subs.Count == 0)
					{
						continue;
					}
					List<EvBranch> branches = ParseBranches(ev);
					EvBranch match = FindMatchingClickBranch(p, branches, 0, 0, -1, mapId);
					if (match != null)
					{
						chosenEvent = ev;
						chosenBranches = branches;
						chosenBranch = match;
						break;
					}
				}

				if (chosenBranch == null || chosenBranch.Actions == null || chosenBranch.Actions.Count == 0)
				{
					Log(string.Format("Start map={0} click={1} npc={2} -> no matching branch (evCount={3})", mapId, clickId, npc.npcId, npc.ev.Count));
					SafeUnlockDialog(p);
					return true;
				}

				EventSession session = new EventSession();
				session.MapId = mapId;
				session.ClickId = clickId;
				session.Npc = npc;
				session.Event = chosenEvent;
				session.Branches = chosenBranches;
				session.ActiveBranch = chosenBranch;
				session.ActionIndex = 0;
				session.PendingMenuGroupId = 0;
				session.WaitingDialog = false;
				session.WaitingMenu = false;
				session.UpdatedAt = DateTime.Now;
				_sessions[p.CharID] = session;

				Log(string.Format("Start map={0} click={1} ev={2} branchSub=#{3} actions={4}",
					mapId, clickId,
					chosenEvent != null ? chosenEvent.clickID : (ushort)0,
					chosenBranch.Head != null ? chosenBranch.Head.subIndex : 0,
					chosenBranch.Actions.Count));

				AdvanceSession(p, session);
				return true;
			}
			catch (Exception ex)
			{
				Log(string.Format("StartNpcInteraction error char={0} map={1} click={2}: {3}", p.CharID, mapId, clickId, ex.Message));
				SafeUnlockDialog(p);
				return false;
			}
		}

		public static bool OnDialogNext(Player p)
		{
			if (p == null) return false;
			try
			{
				EventSession session;
				if (!_sessions.TryGetValue(p.CharID, out session) || session == null)
				{
					SafeUnlockDialog(p);
					return false;
				}
				if (session.WaitingBattle || session.WaitingMiniGame)
				{
					return false;
				}
				if (!session.WaitingDialog)
				{
					if (session.WaitingMenu && session.IgnoreNextMenuCloseAck)
					{
						session.IgnoreNextMenuCloseAck = false;
						session.UpdatedAt = DateTime.Now;
						Log(string.Format("OnDialogNext ignored menu-transition ACK char={0} map={1} click={2} pendingGroup={3}",
							p.CharID, session.MapId, session.ClickId, session.PendingMenuGroupId));
						return true;
					}
					Log(string.Format("OnDialogNext invalid state char={0} waitingMenu={1} -> 20,8", p.CharID, session.WaitingMenu));
					SafeUnlockDialog(p);
					return false;
				}
				session.WaitingDialog = false;
				session.UpdatedAt = DateTime.Now;
				AdvanceSession(p, session);
				return true;
			}
			catch (Exception ex)
			{
				Log(string.Format("OnDialogNext error char={0}: {1}", p.CharID, ex.Message));
				SafeUnlockDialog(p);
				return false;
			}
		}

		public static bool GetSessionState(uint charId, out bool waitingDialog, out bool waitingMenu, out int actionIndex)
		{
			EventSession session;
			if (_sessions.TryGetValue(charId, out session) && session != null)
			{
				waitingDialog = session.WaitingDialog;
				waitingMenu = session.WaitingMenu;
				actionIndex = session.ActionIndex;
				return true;
			}
			waitingDialog = false;
			waitingMenu = false;
			actionIndex = 0;
			return false;
		}

		public static bool OnMenuChoice(Player p, byte choiceByte)
		{
			if (p == null) return false;
			try
			{
				EventSession session;
				if (!_sessions.TryGetValue(p.CharID, out session) || session == null)
				{
					SafeUnlockDialog(p);
					return false;
				}
				if (session.WaitingBattle || session.WaitingMiniGame)
				{
					return false;
				}
				if (session.WaitingDialog && !session.WaitingMenu && choiceByte == 40)
				{
					return OnDialogNext(p);
				}
				if (!session.WaitingMenu)
				{
					Log(string.Format("OnMenuChoice invalid state char={0} choice={1} waitingDialog={2} -> 20,8",
						p.CharID, choiceByte, session.WaitingDialog));
					SafeUnlockDialog(p);
					return false;
				}

				ushort groupId = session.PendingMenuGroupId;
				if (groupId == 0)
				{
					AC20._lastShopGroupId.TryGetValue(p.CharID, out groupId);
				}

				EvBranch nextBranch = FindMatchingChoiceBranch(p, session.Branches, groupId, choiceByte);
				if (nextBranch == null || nextBranch.Actions == null || nextBranch.Actions.Count == 0)
				{
					// Quiz / partial-choice menus (e.g. map 12000 ev 16 group 11) only declare a SUB for the
					// correct option; unlisted options (30..39, excluding 40=Close/Cancel) fall through to the
					// first matching flag-gated branch after this menu group (unless an explicit 0-action SUB exists).
					if (choiceByte >= 30 && choiceByte <= 39 && !HasExplicitEmptyChoiceSub(session.Event, groupId, choiceByte) && session.Branches != null)
					{
						int lastChoiceIdx = -1;
						for (int bi = 0; bi < session.Branches.Count; bi++)
						{
							EvBranch cb = session.Branches[bi];
							if (cb != null && cb.IsChoiceBranch && cb.ChoiceGroupId == groupId)
							{
								lastChoiceIdx = bi;
							}
						}
						if (lastChoiceIdx >= 0)
						{
							EvBranch fallthrough = FindMatchingClickBranch(p, session.Branches, lastChoiceIdx + 1);
							if (fallthrough != null && fallthrough.Actions != null && fallthrough.Actions.Count > 0 &&
								fallthrough.Head != null && fallthrough.Head.words != null && fallthrough.Head.words.Length >= 1 &&
								fallthrough.Head.words[0] >= 1000)
							{
								nextBranch = fallthrough;
							}
						}
					}
				}
				if (nextBranch == null || nextBranch.Actions == null || nextBranch.Actions.Count == 0)
				{
					Log(string.Format("Choice map={0} click={1} group={2} choice={3} -> no branch match -> 20,8",
						session.MapId, session.ClickId, groupId, choiceByte));
					SafeUnlockDialog(p);
					return true;
				}

				session.ActiveBranch = nextBranch;
				session.ActionIndex = 0;
				session.PendingMenuGroupId = 0;
				session.WaitingDialog = false;
				session.WaitingMenu = false;
				session.IgnoreNextMenuCloseAck = false;
				session.ShowedInteraction = false;
				session.MutatedState = false;
				session.ChainDepth = 0;
				session.UpdatedAt = DateTime.Now;

				Log(string.Format("Choice map={0} click={1} group={2} choice={3} -> branchSub=#{4} actions={5}",
					session.MapId, session.ClickId, groupId, choiceByte,
					nextBranch.Head != null ? nextBranch.Head.subIndex : 0,
					nextBranch.Actions.Count));

				AdvanceSession(p, session);
				if (session.WaitingMenu && !session.WaitingDialog)
				{
					session.IgnoreNextMenuCloseAck = true;
				}
				return true;
			}
			catch (Exception ex)
			{
				Log(string.Format("OnMenuChoice error char={0} choice={1}: {2}", p.CharID, choiceByte, ex.Message));
				SafeUnlockDialog(p);
				return false;
			}
		}

		private static bool IsBuyStoreGroup(ushort mapId, ushort groupId)
		{
			if (groupId == 0) return false;
			List<EvShopGroup> mapShops = EveEventLoader.GetShops(mapId);
			if (mapShops == null) return false;
			for (int i = 0; i < mapShops.Count; i++)
			{
				EvShopGroup sg = mapShops[i];
				if (sg != null && sg.clickId == groupId && sg.kind >= 2)
				{
					return true;
				}
			}
			return false;
		}

		private static void UpdateShopTracking(Player p, ushort mapId, ushort groupId)
		{
			if (p == null) return;
			AC20._lastShopGroupId[p.CharID] = groupId;
			List<EvShopGroup> mapShops = EveEventLoader.GetShops(mapId);
			if (mapShops != null)
			{
				for (int i = 0; i < mapShops.Count; i++)
				{
					EvShopGroup sg = mapShops[i];
					if (sg != null && sg.clickId == groupId && sg.kind >= 2)
					{
						AC20._lastShopKind[p.CharID] = sg.kind;
						break;
					}
				}
			}
		}

		private static void RecordUnlockIfNeeded(Player p, EventSession session)
		{
			if (p == null || session == null || session.Event == null || p.CharID == 0) return;
			ushort evId = session.Event.clickID;
			if (!p.HasUnlock(session.MapId, evId))
			{
				p.AddUnlock(session.MapId, evId);
				if (cGlobal.gCharacterDataBase != null)
				{
					try { cGlobal.gCharacterDataBase.SaveUnlock(p.CharID, session.MapId, evId); }
					catch (Exception ex) { Log("SaveUnlock error: " + ex.Message); }
				}
			}
		}

		private static void SendQuestChatNotice(Player p, string msg)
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

		private static Dictionary<ushort, int> CollectPendingRewardItems(Player p, List<EvSubSub> actions, int startIndex)
		{
			Dictionary<ushort, int> rewards = new Dictionary<ushort, int>();
			if (p == null || actions == null) return rewards;
			bool hasExplicitStar = BranchGrantsItem(actions, 30025);
			for (int i = startIndex; i < actions.Count; i++)
			{
				EvSubSub a = actions[i];
				if (a == null) continue;
				if (a.dialogPtr == 4 || a.dialogPtr == 7) break;
				if (a.dialogPtr == 1 && a.d1 == 3) break;
				if (a.dialogPtr == 1 && a.d1 == 4 && a.d2 > 0) break;
				if (a.dialogPtr == 2 && a.d2 == 6 && a.d3 > 0) break;
				if (a.dialogPtr == 1 && a.d1 == 1)
				{
					if (a.d2 == 1 || a.d2 == 7)
					{
						int delta = ((short)a.d4) >> 8;
						if (a.d2 == 1 && delta == 0) delta = 1;
						if (delta > 0 && a.d3 > 0)
						{
							int qty = Math.Min(255, delta);
							int cur;
							rewards[a.d3] = rewards.TryGetValue(a.d3, out cur) ? (cur + qty) : qty;
						}
					}
				}
				else if (a.dialogPtr == 1 && (a.d1 == 10 || a.d1 == 11) && a.d2 > 0)
				{
					int qty = ((short)a.d4) >> 8;
					if (qty <= 0) qty = 1;
					qty = Math.Min(255, qty);
					int cur;
					rewards[a.d2] = rewards.TryGetValue(a.d2, out cur) ? (cur + qty) : qty;
				}
				else if (a.dialogPtr == 5 && !hasExplicitStar)
				{
					int newVal = 0;
					if (a.d2 == 2) newVal = 0;
					else if (a.d2 == 1)
					{
						int step = ((short)a.d4) >> 8;
						if (step == 0) step = 1;
						long sum = (long)p.GetQuestFlag(a.d1) + (long)step;
						newVal = (sum < 0) ? 0 : ((sum > int.MaxValue) ? int.MaxValue : (int)sum);
					}
					else if (a.d2 == 3)
					{
						int curVal = p.GetQuestFlag(a.d1);
						if (a.d3 >= 1 && a.d3 <= 30)
						{
							int mask = 1 << (a.d3 - 1);
							int bitVal = ((short)a.d4) >> 8;
							newVal = (bitVal != 0) ? (curVal | mask) : (curVal & ~mask);
						}
						else
						{
							newVal = curVal;
						}
					}
					else newVal = (a.d3 > 0) ? a.d3 : 1;
					if (p.GetQuestFlag(a.d1) == 0 && newVal > 0)
					{
						byte bonusStars = GetSupplementalStarReward(a.d1);
						if (bonusStars > 0)
						{
							int cur;
							rewards[30025] = rewards.TryGetValue(30025, out cur) ? (cur + bonusStars) : (int)bonusStars;
						}
					}
				}
			}
			return rewards;
		}

		private static bool HasRandomPoolRewardInSegment(List<EvSubSub> actions, int startIndex)
		{
			if (actions == null) return false;
			for (int i = startIndex; i < actions.Count; i++)
			{
				EvSubSub a = actions[i];
				if (a == null) continue;
				if (a.dialogPtr == 4 || a.dialogPtr == 7) break;
				if (a.dialogPtr == 1 && a.d1 == 3) break;
				if (a.dialogPtr == 1 && a.d1 == 4 && a.d2 > 0) break;
				if (a.dialogPtr == 2 && a.d2 == 6 && a.d3 > 0) break;
				if (a.dialogPtr == 1 && a.d1 == 1 && a.d2 == 6) return true;
				if (a.dialogPtr == 1 && a.d1 == 8 && a.d2 == 1 && a.d3 > 0) return true;
			}
			return false;
		}

		private static void AdvanceSession(Player p, EventSession session)
		{
			if (p == null) return;
			if (session == null || session.ActiveBranch == null || session.ActiveBranch.Actions == null)
			{
				SafeUnlockDialog(p);
				return;
			}

			try
			{
			if (session.ActionIndex < 0) session.ActionIndex = 0;
			List<EvSubSub> actions = session.ActiveBranch.Actions;
			if (p.Inv != null && session.ActionIndex < actions.Count)
			{
				Dictionary<ushort, int> pendingRewards = CollectPendingRewardItems(p, actions, session.ActionIndex);
				if (pendingRewards.Count > 0 && !p.Inv.CanAddBatch(pendingRewards))
				{
					Log(string.Format("[WARN] RewardBagFull char={0} map={1} click={2} rewardTypes={3} -> abort before side effects",
						p.CharID, session.MapId, session.ClickId, pendingRewards.Count));
					SendQuestChatNotice(p, "[任務] 背包空間不足，請先清理背包後再領取任務獎勵！");
					SafeUnlockDialog(p);
					return;
				}
				if (HasRandomPoolRewardInSegment(actions, session.ActionIndex) && p.Inv.FindFirstEmptySlot() == 0)
				{
					Log(string.Format("[WARN] RandomPoolBagFull char={0} map={1} click={2} -> abort before side effects",
						p.CharID, session.MapId, session.ClickId));
					SendQuestChatNotice(p, "[任務] 背包空間不足，請先清出至少 1 格後再試！");
					SafeUnlockDialog(p);
					return;
				}
			}
			while (session.ActionIndex < actions.Count)
			{
				EvSubSub ss = actions[session.ActionIndex];
				session.ActionIndex++;
				if (ss == null) continue;

				if (ss.dialogPtr == 5)
				{
					int newVal = 0;
					if (ss.d2 == 2)
					{
						newVal = 0;
					}
					else if (ss.d2 == 1)
					{
						int step = ((short)ss.d4) >> 8;
						if (step == 0) step = 1;
						long sum = (long)p.GetQuestFlag(ss.d1) + (long)step;
						if (sum < 0) newVal = 0;
						else if (sum > int.MaxValue) newVal = int.MaxValue;
						else newVal = (int)sum;
					}
					else if (ss.d2 == 3)
					{
						int curVal = p.GetQuestFlag(ss.d1);
						if (ss.d3 >= 1 && ss.d3 <= 30)
						{
							int mask = 1 << (ss.d3 - 1);
							int bitVal = ((short)ss.d4) >> 8;
							newVal = (bitVal != 0) ? (curVal | mask) : (curVal & ~mask);
						}
						else
						{
							newVal = curVal;
						}
					}
					else
					{
						newVal = (ss.d3 > 0) ? ss.d3 : 1;
					}
					int prevVal = p.GetQuestFlag(ss.d1);
					p.SetQuestFlag(ss.d1, newVal);
					session.MutatedState = true;
					if (cGlobal.gCharacterDataBase != null && p.CharID > 0)
					{
						try { cGlobal.gCharacterDataBase.SaveQuestFlag(p.CharID, ss.d1, newVal); }
						catch (Exception dbEx) { Log("SaveQuestFlag error: " + dbEx.Message); }
					}
					RecordUnlockIfNeeded(p, session);
					if (prevVal == 0 && newVal > 0 && p.Inv != null)
					{
						byte bonusStars = GetSupplementalStarReward(ss.d1);
						if (bonusStars > 0 && !BranchGrantsItem(actions, 30025))
						{
							int addedStars = p.Inv.AddItem(30025, bonusStars);
							if (addedStars < bonusStars)
							{
								Log(string.Format("[WARN] BonusStar partial/failed char={0} flag={1} qty={2} added={3}", p.CharID, ss.d1, bonusStars, addedStars));
							}
							Log(string.Format("BonusStar char={0} flag={1} qty={2} added={3}", p.CharID, ss.d1, bonusStars, addedStars));
						}
					}
					Log(string.Format("Flag char={0} flag={1} d2={2} d4={3} -> val={4}", p.CharID, ss.d1, ss.d2, ss.d4, newVal));
					continue;
				}

				if (ss.dialogPtr == 1 && ss.d1 == 1)
				{
					if (ss.d2 == 1 || ss.d2 == 7)
					{
						int delta = ((short)ss.d4) >> 8;
						if (ss.d2 == 1 && delta == 0) delta = 1;
						if (delta > 0 && ss.d3 > 0 && p.Inv != null)
						{
							byte qty = (byte)Math.Min(255, delta);
							int added = p.Inv.AddItem(ss.d3, qty);
							if (added < qty)
							{
								Log(string.Format("[WARN] GiveItem partial/failed char={0} d2={1} item={2} qty={3} added={4}", p.CharID, ss.d2, ss.d3, qty, added));
							}
							RecordUnlockIfNeeded(p, session);
							Log(string.Format("GiveItem char={0} d2={1} item={2} qty={3} added={4}", p.CharID, ss.d2, ss.d3, qty, added));
						}
						else if (delta < 0 && ss.d3 > 0 && p.Inv != null)
						{
							int take = -delta;
							RemoveInventoryItem(p, ss.d3, take);
							Log(string.Format("TakeItem char={0} d2={1} item={2} qty={3}", p.CharID, ss.d2, ss.d3, take));
						}
					}
					else if (ss.d2 == 2)
					{
						int val = DecodeSigned24(ss.d4, ss.dw1);
						if (val > 0)
						{
							p.AddGold(val);
							p.SendGold();
							session.MutatedState = true;
						}
						else if (val < 0)
						{
							long take = -(long)val;
							if ((long)p.Gold <= take)
							{
								p.SetGold(0);
							}
							else
							{
								p.TakeGold((int)take);
							}
							p.SendGold();
							session.MutatedState = true;
						}
						Log(string.Format("QuestGold char={0} map={1} click={2} delta={3} gold={4}",
							p.CharID, session.MapId, session.ClickId, val, p.Gold));
					}
					else if (ss.d2 == 5)
					{
						int exp = DecodeSigned24(ss.d4, ss.dw1);
						if (exp > 0)
						{
							byte beforeLv = p.Level;
							long beforeExp = p.TotalExp;
							p.GainExpAndSync((long)exp);
							if (p.Level > beforeLv || p.TotalExp > beforeExp)
							{
								session.MutatedState = true;
								RecordUnlockIfNeeded(p, session);
								SendQuestChatNotice(p, string.Format("[任務] 獲得經驗值 {0}！", exp));
								if (Player.OnPlayerDirty != null && p.CharID > 0)
								{
									try { Player.OnPlayerDirty(p.CharID, p); } catch { }
								}
							}
						}
						Log(string.Format("QuestExp char={0} map={1} click={2} exp={3} lv={4}",
							p.CharID, session.MapId, session.ClickId, exp, p.Level));
					}
					else if (ss.d2 == 6)
					{
						int tier = Math.Max(1, ((short)ss.d4) >> 8);
						ushort matchingSkillId;
						ushort[] pool = ResolveGatherPool(ss.d3, tier, out matchingSkillId);
						if (pool == null || pool.Length == 0)
						{
							Log(string.Format("GatherNodeGrantSkip char={0} map={1} click={2} resType={3} tier={4}",
								p.CharID, session.MapId, session.ClickId, ss.d3, tier));
							continue;
						}
						ushort itemId;
						int baseQty;
						lock (_gatherRng)
						{
							itemId = pool[_gatherRng.Next(pool.Length)];
							baseQty = _gatherRng.Next(1, 3);
						}
						int qty = baseQty;
						bool hasLifeSkill = (matchingSkillId > 0 && p.HasSkill(matchingSkillId));
						if (hasLifeSkill)
						{
							int skillLv = p.GetSkillLevel(matchingSkillId);
							int bonus = Math.Min(3, 1 + skillLv / 4);
							qty = Math.Min(5, qty + bonus);
						}
						Dictionary<ushort, int> checkReq = new Dictionary<ushort, int>();
						checkReq[itemId] = qty;
						if (p.Inv == null || !p.Inv.CanAddBatch(checkReq))
						{
							SendQuestChatNotice(p, "[採集] 背包空間不足！");
							Log(string.Format("GatherBagFull char={0} map={1} click={2} item={3} qty={4}",
								p.CharID, session.MapId, session.ClickId, itemId, qty));
							SafeUnlockDialog(p);
							return;
						}
						int added = p.Inv.AddItem(itemId, (byte)qty);
						if (added > 0)
						{
							session.MutatedState = true;
							RecordUnlockIfNeeded(p, session);
							if (hasLifeSkill)
							{
								ushort unlockedSkillId;
								p.AddSkillExp(matchingSkillId, (uint)(10 * added), SkillDatLoader.CumulativeExpForLevel, ResolveGatherSkillMaxLevel, SkillDatLoader.GetUpgradeSkill, out unlockedSkillId);
							}
							ItemPriceInfo gInfo = ItemDatLoader.Get(itemId);
							string gName = (gInfo != null && !string.IsNullOrEmpty(gInfo.Name)) ? gInfo.Name : itemId.ToString();
							SendQuestChatNotice(p, string.Format("[採集] 獲得 {0} x{1}！", gName, added));
							if (Player.OnPlayerDirty != null && p.CharID > 0)
							{
								try { Player.OnPlayerDirty(p.CharID, p); } catch { }
							}
						}
						Log(string.Format("GatherNodeGrant char={0} map={1} click={2} resType={3} tier={4} item={5} qty={6} added={7}",
							p.CharID, session.MapId, session.ClickId, ss.d3, tier, itemId, qty, added));
					}
					else
					{
						Log(string.Format("QuestActionDp1D1Skip char={0} map={1} click={2} d2={3} d3={4} d4={5} dw1={6}",
							p.CharID, session.MapId, session.ClickId, ss.d2, ss.d3, ss.d4, ss.dw1));
					}
					continue;
				}

				if (ss.dialogPtr == 1 && ss.d1 == 4)
				{
					if (ss.d2 > 0)
					{
						SendPacket menuPkt = (session.Event != null) ? AC20.BuildDialog(session.Event, ss) : null;
						if (menuPkt == null)
						{
							Log(string.Format("PlayerMenuSkip (null pkt/event) map={0} click={1} group={2}", session.MapId, session.ClickId, ss.d2));
							continue;
						}
						UpdateShopTracking(p, session.MapId, ss.d2);
						p.Send(menuPkt);
						AC32._lastDialog[p.CharID] = DateTime.Now;
						if (IsBuyStoreGroup(session.MapId, ss.d2))
						{
							ClearSession(p.CharID);
						}
						else
						{
							session.PendingMenuGroupId = ss.d2;
							session.WaitingMenu = true;
							session.WaitingDialog = false;
						}
						session.ShowedInteraction = true;
						Log(string.Format("PlayerMenu map={0} click={1} group={2}", session.MapId, session.ClickId, ss.d2));
						return;
					}
					p.FillHP();
					p.FillSP();
					p.Send8_1(false);
					PetData act = p.GetActivePet();
					if (act != null)
					{
						act.CurHP = act.FullHP;
						act.CurSP = act.FullSP;
						p.SendPetAllStats(act);
					}
					Log(string.Format("FullHeal char={0}", p.CharID));
					continue;
				}

				if (ss.dialogPtr == 1 && ss.d1 == 5)
				{
					ushort recMap = (p.CurMap != null && !(p.CurMap is Tent) && p.CurMap.MapID > 0 && p.CurMap.MapID <= ushort.MaxValue)
						? (ushort)p.CurMap.MapID
						: session.MapId;
					if (recMap > 0)
					{
						p.SetRecordPoint(recMap, p.CurX, p.CurY);
						session.MutatedState = true;
						if (cGlobal.gCharacterDataBase != null && p.CharID > 0)
						{
							try { cGlobal.gCharacterDataBase.UpdateRecordPoint(p.CharID, recMap, p.CurX, p.CurY); }
							catch (Exception dbEx) { Log("UpdateRecordPoint error: " + dbEx.Message); }
						}
						if (Player.OnPlayerDirty != null && p.CharID > 0)
						{
							try { Player.OnPlayerDirty(p.CharID, p); } catch { }
						}
						Log(string.Format("SetRecordPoint char={0} map={1} x={2} y={3}", p.CharID, recMap, p.CurX, p.CurY));
					}
					else
					{
						Log(string.Format("SetRecordPointSkip char={0} map=0", p.CharID));
					}
					continue;
				}

				if (ss.dialogPtr == 1 && ss.d1 == 8)
				{
					if (ss.d2 == 1 && ss.d3 > 0)
					{
						List<ushort> lotteryPool = new List<ushort>();
						lotteryPool.Add(ss.d3);
						while (session.ActionIndex < actions.Count)
						{
							EvSubSub next = actions[session.ActionIndex];
							if (next == null)
							{
								session.ActionIndex++;
								continue;
							}
							if (next.dialogPtr == 1 && next.d1 == 8 && next.d2 == 1 && next.d3 > 0)
							{
								lotteryPool.Add(next.d3);
								session.ActionIndex++;
							}
							else
							{
								break;
							}
						}
						ushort chosenId;
						lock (_gatherRng)
						{
							chosenId = lotteryPool[_gatherRng.Next(lotteryPool.Count)];
						}
						Dictionary<ushort, int> checkLot = new Dictionary<ushort, int>();
						checkLot[chosenId] = 1;
						if (p.Inv == null || !p.Inv.CanAddBatch(checkLot))
						{
							SendQuestChatNotice(p, "[摸彩] 背包空間不足，請先清出至少 1 格再抽獎！");
							Log(string.Format("ShrineLotteryBagFull char={0} map={1} click={2} poolCount={3} chosen={4}",
								p.CharID, session.MapId, session.ClickId, lotteryPool.Count, chosenId));
							SafeUnlockDialog(p);
							return;
						}
						int added = p.Inv.AddItem(chosenId, 1);
						if (added > 0)
						{
							session.MutatedState = true;
							RecordUnlockIfNeeded(p, session);
							ItemPriceInfo lotInfo = ItemDatLoader.Get(chosenId);
							string lotName = (lotInfo != null && !string.IsNullOrEmpty(lotInfo.Name)) ? lotInfo.Name : chosenId.ToString();
							SendQuestChatNotice(p, string.Format("[摸彩] 恭喜抽中：{0}！", lotName));
							if (Player.OnPlayerDirty != null && p.CharID > 0)
							{
								try { Player.OnPlayerDirty(p.CharID, p); } catch { }
							}
						}
						Log(string.Format("ShrineLottery char={0} map={1} click={2} poolCount={3} chosen={4} added={5}",
							p.CharID, session.MapId, session.ClickId, lotteryPool.Count, chosenId, added));
					}
					else
					{
						Log(string.Format("QuestActionDp1D8Skip char={0} map={1} click={2} d2={3} d3={4} d4={5}",
							p.CharID, session.MapId, session.ClickId, ss.d2, ss.d3, ss.d4));
					}
					continue;
				}

				if (ss.dialogPtr == 1 && (ss.d1 == 10 || ss.d1 == 11) && ss.d2 > 0 && p.Inv != null)
				{
					int qty = ((short)ss.d4) >> 8;
					if (qty <= 0) qty = 1;
					qty = Math.Min(255, qty);
					int added = p.Inv.AddItem(ss.d2, (byte)qty);
					if (added < qty)
					{
						Log(string.Format("[WARN] GiveEquip partial/failed char={0} d1={1} item={2} qty={3} added={4}", p.CharID, ss.d1, ss.d2, qty, added));
					}
					RecordUnlockIfNeeded(p, session);
					Log(string.Format("GiveEquip char={0} d1={1} item={2} qty={3} added={4}", p.CharID, ss.d1, ss.d2, qty, added));
					continue;
				}

				if (ss.dialogPtr == 1 && ss.d1 == 3)
				{
					GameMap gm = p.CurMap as GameMap;
					WarpData eveWarp = EveWarpLoader.GetWarp(session.MapId, ss.d2);
					bool hasDirectPortal = (gm != null && ss.d2 <= 255 && gm.HasPortal((byte)ss.d2));
					if (gm != null && (eveWarp != null || hasDirectPortal))
					{
						p.Send(Tools.FromFormat("bb", 20, 8));
						AC32._lastDialog[p.CharID] = DateTime.Now;
						byte pid = (ss.d2 <= 255) ? (byte)ss.d2 : (byte)0;
						bool warped = (eveWarp != null)
							? gm.Teleport(TeleportType.CmD, p, pid, eveWarp)
							: gm.Teleport(TeleportType.Regular, p, pid, null);
						if (warped)
						{
							AC23._lastTeleport[p.CharID] = DateTime.Now;
						}
						Log(string.Format("QuestWarp map={0} portal={1} dst={2} ok={3}",
							session.MapId, ss.d2, eveWarp != null ? eveWarp.DstMap : (ushort)0, warped));
						session.ShowedInteraction = true;
						ClearSession(p.CharID);
						return;
					}
					Log(string.Format("WarpSkip map={0} portal={1}", session.MapId, ss.d2));
					continue;
				}

				if (ss.dialogPtr == 4)
				{
					session.WaitingDialog = false;
					session.WaitingMenu = false;
					session.WaitingBattle = true;
					session.ShowedInteraction = true;
					session.BattleGroupId = ss.d2;
					session.BattleFlags = 0u;
					session.BattleAllies = null;
					session.BattleNoFlee = false;
					session.BattleMustLose = false;
					session.BattleIsBoss = false;
					EvBattleGroupEx bgEx = (ss.d2 > 0) ? EveEventLoader.GetBattleGroupEx(session.MapId, ss.d2) : null;
					if (bgEx != null)
					{
						session.BattleFlags = bgEx.Flags;
						session.BattleNoFlee = bgEx.NoFlee;
						session.BattleMustLose = bgEx.MustLose;
						session.BattleIsBoss = bgEx.IsBossFlag;
						if (bgEx.Allies != null && bgEx.Allies.Count > 0)
						{
							session.BattleAllies = new List<EvBattleAlly>(bgEx.Allies);
						}
					}
					session.UpdatedAt = DateTime.Now;
					int allyCount = (session.BattleAllies != null) ? session.BattleAllies.Count : 0;
					Log(string.Format("StartBattle map={0} click={1} npc={2} grp={3} flags=0x{4:X8} allies={5} noFlee={6} mustLose={7} boss={8}",
						session.MapId, session.ClickId, session.Npc != null ? session.Npc.npcId : (ushort)0,
						ss.d2, session.BattleFlags, allyCount, session.BattleNoFlee, session.BattleMustLose, session.BattleIsBoss));
					AC20.StartEventBattle(p, session.MapId, session.Npc, ss.d2, OnBattleResult);
					if (!BattleManager.IsInBattle(p.CharID))
					{
						Log(string.Format("StartBattle failed to enter battle char={0} map={1} click={2} -> 20,8", p.CharID, session.MapId, session.ClickId));
						SafeUnlockDialog(p);
					}
					return;
				}

				if (ss.dialogPtr == 7)
				{
					if (ss.d1 == 13)
					{
						List<Wonderland_Private_Server.ActionCodes.AC80.PointShopItem> pointItems =
							new List<Wonderland_Private_Server.ActionCodes.AC80.PointShopItem>();
						if (ss.d2 == 1 && ss.d3 > 0)
						{
							pointItems.Add(new Wonderland_Private_Server.ActionCodes.AC80.PointShopItem(ss.d3, (uint)(ss.d4 >> 8), 0));
						}
						bool foundOpen = (ss.d2 == 2);
						while (!foundOpen && session.ActionIndex < actions.Count)
						{
							EvSubSub next = actions[session.ActionIndex];
							if (next == null)
							{
								session.ActionIndex++;
								continue;
							}
							if (next.dialogPtr == 7 && next.d1 == 13)
							{
								session.ActionIndex++;
								if (next.d2 == 1 && next.d3 > 0)
								{
									pointItems.Add(new Wonderland_Private_Server.ActionCodes.AC80.PointShopItem(next.d3, (uint)(next.d4 >> 8), 0));
								}
								else if (next.d2 == 2)
								{
									foundOpen = true;
									break;
								}
							}
							else
							{
								break;
							}
						}
						session.ShowedInteraction = true;
						ClearSession(p.CharID);
						Wonderland_Private_Server.ActionCodes.AC80.SendPointShopOpen(p, pointItems);
						AC32._lastDialog[p.CharID] = DateTime.Now;
						return;
					}
					session.ShowedInteraction = true;
					ClearSession(p.CharID);
					AC20.OpenShop(p, ss);
					AC32._lastDialog[p.CharID] = DateTime.Now;
					return;
				}

				if (ss.dialogPtr == 2 && ss.d2 == 6 && ss.d3 > 0)
				{
					SendPacket menuPkt = (session.Event != null) ? AC20.BuildDialog(session.Event, ss) : null;
					if (menuPkt == null)
					{
						Log(string.Format("NpcMenuSkip (null pkt/event) map={0} click={1} group={2}", session.MapId, session.ClickId, ss.d3));
						continue;
					}
					UpdateShopTracking(p, session.MapId, ss.d3);
					p.Send(menuPkt);
					AC32._lastDialog[p.CharID] = DateTime.Now;
					if (IsBuyStoreGroup(session.MapId, ss.d3))
					{
						ClearSession(p.CharID);
					}
					else
					{
						session.PendingMenuGroupId = ss.d3;
						session.WaitingMenu = true;
						session.WaitingDialog = false;
					}
					session.ShowedInteraction = true;
					return;
				}

				if (ss.dialogPtr == 3)
				{
					if ((ss.d1 == 1 || ss.d1 == 3) && ss.d2 > 0)
					{
						if (!p.HasPet(ss.d2) && p.FreePetSlots > 0)
						{
							// Official WLO: story/quest companions join at their Npc.dat starting level (e.g. Loka Lv.12, Niss Lv.10, Fred Lv.79)
							PetData pet = PetHelper.CreateByNpcId(ss.d2);
							if (pet != null && p.AddPet(pet, true))
							{
								session.MutatedState = true;
								if (p.ActivePetSlot == 0)
								{
									p.SetActivePet(pet.Slot, true);
								}
								Log(string.Format("CompanionJoin map={0} d1={1} npc={2} slot={3}", session.MapId, ss.d1, ss.d2, pet.Slot));
							}
						}
					}
					else if ((ss.d1 == 2 || ss.d1 == 4) && ss.d2 > 0)
					{
						PetData leavingPet = p.GetPetByNpcId(ss.d2);
						byte leavingSlot = (leavingPet != null) ? leavingPet.Slot : (byte)0;
						bool removed = p.RemovePetByNpcId(ss.d2, true);
						if (removed)
						{
							session.MutatedState = true;
						}
						Log(string.Format("CompanionLeave map={0} d1={1} npc={2} slot={3} ok={4}", session.MapId, ss.d1, ss.d2, leavingSlot, removed));
					}
					else if (ss.d1 == 5 && ss.d2 > 0)
					{
						int delta = ((short)ss.d4) >> 8;
						if (delta == 0) delta = 1;
						p.AdjustPetAmity(ss.d2, delta);
						Log(string.Format("CompanionAmity map={0} npc={1} delta={2}", session.MapId, ss.d2, delta));
					}
					else
					{
						Log(string.Format("CompanionOther dp=3 d1={0} d2={1} d3={2} d4={3}", ss.d1, ss.d2, ss.d3, ss.d4));
					}
					continue;
				}

				if (ss.dialogPtr == 10)
				{
					if (ss.d1 == 1)
					{
						// Verified across all 67 eve.Emg occurrences (100% followed by cutscene/flag/warp actions, e.g. 12052 ev=6 SUB#12):
						// cutscene/event transition cue (NOT warehouse open; warehouse uses OpenShop d1=9). Continue to following actions.
						Log(string.Format("CutsceneCue dp=10 d1=1 char={0} map={1} click={2} d2={3}",
							p.CharID, session.MapId, session.ClickId, ss.d2));
						continue;
					}
					if (ss.d1 == 6)
					{
						Log(string.Format("DungeonExit dp=10 d1=6 char={0} map={1} click={2} d2={3}",
							p.CharID, session.MapId, session.ClickId, ss.d2));
						if (session.MapId >= 30000)
						{
							ClearDungeonVars(p.CharID);
						}
						GameMap exitGm = p.CurMap as GameMap;
						if (cGlobal.gWorld != null && exitGm != null)
						{
							WarpData wd = new WarpData();
							if (p.RecordMap != null && p.RecordMap.DstMap > 0)
							{
								wd.DstMap = p.RecordMap.DstMap;
								wd.DstX_Axis = (p.RecordMap.DstX_Axis > 0) ? p.RecordMap.DstX_Axis : (ushort)1000;
								wd.DstY_Axis = (p.RecordMap.DstY_Axis > 0) ? p.RecordMap.DstY_Axis : (ushort)1000;
							}
							else
							{
								wd.DstMap = 12000;
								wd.DstX_Axis = 1000;
								wd.DstY_Axis = 1000;
							}
							p.Send(Tools.FromFormat("bb", 20, 8));
							AC32._lastDialog[p.CharID] = DateTime.Now;
							bool warped = exitGm.Teleport(TeleportType.CmD, p, 0, wd);
							if (warped)
							{
								AC23._lastTeleport[p.CharID] = DateTime.Now;
							}
							session.ShowedInteraction = true;
							ClearSession(p.CharID);
							return;
						}
						continue;
					}
					Log(string.Format("QuestAction dp=10 d1={0} d2={1}", ss.d1, ss.d2));
					continue;
				}

				if (ss.dialogPtr == 14)
				{
					// Verified across 1,107 eve.Emg maps (60/60 = 100% Mark.dat): gather cooldown timer mark (NOT a skill)
					// High byte of d4 is an unsigned byte (e.g. 180 = 0xB4 -> 0xB400); do NOT sign-extend via (short).
					int rawMins = (ss.d4 >> 8) & 0xFF;
					if (ss.d1 > 0)
					{
						SetGatherCooldown(p.CharID, ss.d1, rawMins);
					}
					Log(string.Format("GatherCooldownMark char={0} map={1} click={2} mark={3} d2={4} mins={5}",
						p.CharID, session.MapId, session.ClickId, ss.d1, ss.d2, rawMins));
					continue;
				}

				if (ss.dialogPtr == 9)
				{
					if (ss.d1 >= 1 && ss.d1 <= 5)
					{
						byte machineType = (byte)ss.d1;
						byte prevMachine = 0;
						bool closedPrev = false;
						if (p.CharID > 0 && AC57.HasActiveMiniGame(p.CharID, out prevMachine))
						{
							AC71.ClearFlipCardSession(p.CharID);
							p.Send(Tools.FromFormat("bb", 57, 2));
							closedPrev = true;
						}
						if (machineType == 1)
						{
							p.Send(Tools.FromFormat("bbbWbb", 57, 1, machineType, ss.d2, (byte)ss.d3, (byte)ss.d4));
						}
						else
						{
							p.Send(Tools.FromFormat("bbbWb", 57, 1, machineType, ss.d2, (byte)ss.d3));
						}
						if (p.CharID > 0)
						{
							AC57.TrackMiniGameOpen(p.CharID, machineType);
						}
						session.WaitingMiniGame = true;
						session.WaitingDialog = false;
						session.WaitingMenu = false;
						session.MiniGameType = machineType;
						session.MiniGameResult = -1;
						session.ShowedInteraction = true;
						session.UpdatedAt = DateTime.Now;
						AC32._lastDialog[p.CharID] = DateTime.Now;
						ushort evId = (session.Event != null) ? session.Event.clickID : (ushort)0;
						Log(string.Format(
							"OpenQuestMiniGame char={0} map={1} click={2} ev={3} type={4} param={5} flag={6} d4={7} closedPrev={8}",
							p.CharID, session.MapId, session.ClickId, evId, machineType, ss.d2, ss.d3, ss.d4,
							closedPrev ? prevMachine.ToString() : "0"));
						return;
					}
					if (ss.d1 >= 6 && ss.d1 <= 22)
					{
						byte machineType = (byte)ss.d1;
						if (session.MapId == 11094 && session.ClickId == 9 && ss.d1 == 12)
						{
							// Old eve.Emg on Map 11094 click=9 (ev=30) encodes d1=12 (slot machine)
							// instead of 16 (Flip-Card [0x008b4f9c]); redirect only this machine.
							machineType = 16;
						}
						else if (session.MapId == 11094 && session.ClickId == 11 && ss.d1 == 15)
						{
							// Old eve.Emg on Map 11094 click=11 (ev=8, 3rd machine from left: Diamond Slot 2)
							// encodes d1=15 (number-memory minigame in this client) instead of 10 (Slot2 [0x008b4768]).
							machineType = 10;
						}
						byte prevMachine = 0;
						bool closedPrev = false;
						if (p.CharID > 0 && AC57.HasActiveMiniGame(p.CharID, out prevMachine))
						{
							// FUN_007b07b0 checks singleton PTR_DAT_008bXXXX == 0 (e.g. case 6/22 share 0x008b4be0,
							// and switching machines without prior close leaves stale UI alive). Emit S->C 57,2
							// (FUN_007af538) first so the client releases the active mini-game singleton cleanly.
							AC71.ClearFlipCardSession(p.CharID);
							p.Send(Tools.FromFormat("bb", 57, 2));
							closedPrev = true;
						}
						session.ShowedInteraction = true;
						p.Send(Tools.FromFormat("bbbWb", 57, 1, machineType, ss.d2, (byte)ss.d3));
						if (p.CharID > 0)
						{
							AC57.TrackMiniGameOpen(p.CharID, machineType);
						}
						ushort evId = (session.Event != null) ? session.Event.clickID : (ushort)0;
						string openMsg = string.Format(
							"OpenMiniGame char={0} map={1} click={2} ev={3} type={4} param={5} flag={6} d4={7} closedPrev={8}",
							p.CharID, session.MapId, session.ClickId, evId, machineType, ss.d2, ss.d3, ss.d4,
							closedPrev ? prevMachine.ToString() : "0");
						Log(openMsg);
						AC57.LogPlayground(openMsg);
						ClearSession(p.CharID);
						AC32._lastDialog[p.CharID] = DateTime.Now;
						return;
					}
					Log(string.Format("Skip dp=9 d1={0} d2={1} d3={2} d4={3} map={4} click={5}",
						ss.d1, ss.d2, ss.d3, ss.d4, session.MapId, session.ClickId));
					continue;
				}

				if (ss.dialogPtr == 2 && ss.d2 == 5)
				{
					byte propState = (byte)((ss.d4 >> 8) & 0xFF);
					ushort targetClick = (ss.d1 > 0) ? ss.d1 : session.ClickId;
					SetPropState(p, session.MapId, targetClick, propState);
					SendPropState(p, targetClick, propState);
					if (propState != 0)
					{
						RecordUnlockIfNeeded(p, session);
					}
					Log(string.Format("PropState map={0} click={1} state={2}", session.MapId, targetClick, propState));
					continue;
				}

				if (ss.dialogPtr == 2 && (ss.d2 == 2 || ss.d2 == 3) && ss.d1 > 0)
				{
					bool show = (ss.d2 == 3);
					ushort sec = (((short)ss.d4 >> 8) < 0 || ss.d3 == 0) ? (ushort)0xFFFF : ss.d3;
					SendPropVisibility(p, ss.d1, show, sec);
					Log(string.Format("PropVis map={0} click={1} show={2} sec={3}", session.MapId, ss.d1, show, sec));
					continue;
				}

				if (ss.dialogPtr == 2 && (ss.d3 < 100 || ss.d4 != 0))
				{
					continue;
				}

				if (ss.dialogPtr == 8)
				{
					uint styId = ((uint)(ss.d4 >> 8)) | (ss.dw1 << 8);
					if (ss.d1 < 1 || ss.d1 > 4 || styId == 0)
					{
						continue;
					}
					SendPacket styPkt = AC20.BuildDialog(session.Event, ss);
					if (styPkt != null)
					{
						p.Send(styPkt);
						session.WaitingDialog = true;
						session.WaitingMenu = false;
						session.ShowedInteraction = true;
						AC32._lastDialog[p.CharID] = DateTime.Now;
						Log(string.Format("StoryCutscene map={0} click={1} mode={2} sty={3}", session.MapId, session.ClickId, ss.d1, styId));
						return;
					}
					continue;
				}

				if (ss.dialogPtr == 1 && ss.d1 == 6)
				{
					// Verified across 1,107 eve.Emg maps (65 entries): cutscene move/facing NPC (safe visual no-op)
					Log(string.Format("CutsceneMoveSkip dp=1,d1=6 char={0} map={1} click={2} d2={3} d3={4} d4={5} dw1={6}",
						p.CharID, session.MapId, session.ClickId, ss.d2, ss.d3, ss.d4, ss.dw1));
					continue;
				}

				if (ss.dialogPtr == 1 && ss.d1 == 7)
				{
					// Verified across 1,107 eve.Emg maps (372 entries): protagonist emote/pose cue (safe visual no-op)
					Log(string.Format("CutsceneEmoteSkip dp=1,d1=7 char={0} map={1} click={2} d2={3} d3={4} d4={5}",
						p.CharID, session.MapId, session.ClickId, ss.d2, ss.d3, ss.d4));
					continue;
				}

				if (ss.dialogPtr == 17)
				{
					// Verified across 1,107 eve.Emg maps (935 entries): d1=varId, d2=1(inc)/2(reset)/3(set), d4=step<<8
					int varId = (int)ss.d1;
					if (ss.d2 == 1)
					{
						int step = ((short)ss.d4) >> 8;
						if (step == 0) step = 1;
						int nextVal = IncrementDungeonVar(p.CharID, session.MapId, varId, step);
						session.MutatedState = true;
						Log(string.Format("DungeonVar inc char={0} map={1} var={2} step={3} -> {4}", p.CharID, session.MapId, varId, step, nextVal));
					}
					else if (ss.d2 == 2)
					{
						SetDungeonVar(p.CharID, session.MapId, varId, 0);
						session.MutatedState = true;
						Log(string.Format("DungeonVar reset char={0} map={1} var={2} -> 0", p.CharID, session.MapId, varId));
					}
					else if (ss.d2 == 3)
					{
						int d4Val = ((short)ss.d4) >> 8;
						int setVal = (ss.d3 > 0) ? (int)ss.d3 : (d4Val != 0 ? d4Val : 1);
						SetDungeonVar(p.CharID, session.MapId, varId, setVal);
						session.MutatedState = true;
						Log(string.Format("DungeonVar set char={0} map={1} var={2} val={3}", p.CharID, session.MapId, varId, setVal));
					}
					else
					{
						Log(string.Format("DungeonVar unknown sub dp=17 d1={0} map={1} click={2} d2={3} d3={4} d4={5} dw1={6}",
							ss.d1, session.MapId, session.ClickId, ss.d2, ss.d3, ss.d4, ss.dw1));
					}
					continue;
				}

				if (ss.dialogPtr == 18)
				{
					// Verified across 30000+ dungeon PRE events (214 entries): d1=1, d2=varId(1..8), d3=target NpcID/MarkID, d4>>8=goalCount
					Log(string.Format("DungeonObjectiveMeta char={0} map={1} click={2} d1={3} var={4} target={5} goal={6}",
						p.CharID, session.MapId, session.ClickId, ss.d1, ss.d2, ss.d3, ((short)ss.d4) >> 8));
					continue;
				}

				if (ss.dialogPtr == 11)
				{
					// Verified across 1,107 eve.Emg maps (40/40 = 100% Skill.dat): GiveSkill (d1=SkillID, d2=1, d4=256)
					if (ss.d1 > 0)
					{
						p.SetSkill(ss.d1, 1, true);
						session.MutatedState = true;
						RecordUnlockIfNeeded(p, session);
						SkillInfo sk = SkillDatLoader.Get(ss.d1);
						if (sk != null && !string.IsNullOrEmpty(sk.Name))
						{
							SendQuestChatNotice(p, string.Format("[任務] 習得技能：{0}！", sk.Name));
						}
						Log(string.Format("GiveSkill char={0} map={1} skill={2}", p.CharID, session.MapId, ss.d1));
					}
					else
					{
						Log(string.Format("GiveSkillSkip char={0} map={1} d1=0 d2={2}", p.CharID, session.MapId, ss.d2));
					}
					continue;
				}

				if (ss.dialogPtr == 12)
				{
					// Verified across 1,107 eve.Emg maps (37 entries): appearance disguise/transform (d1=2,d2=NpcID; d1=3 clear; d1=1,d2=13 hide)
					if (ss.d1 == 2 && ss.d2 > 0)
					{
						p.SetTransformNpc(ss.d2, true);
						session.MutatedState = true;
						NpcInfo disqNpc = NpcDatLoader.Get(ss.d2);
						string disqName = (disqNpc != null && !string.IsNullOrEmpty(disqNpc.Name)) ? disqNpc.Name : ss.d2.ToString();
						SendQuestChatNotice(p, string.Format("[任務] 外觀變身為：{0}（輸入 :解除變身 可隨時還原）", disqName));
					}
					else if (ss.d1 == 3)
					{
						p.SetTransformNpc(0, true);
						session.MutatedState = true;
						SendQuestChatNotice(p, "[任務] 已解除外觀變身。");
					}
					Log(string.Format("AppearanceDisguise dp=12 char={0} map={1} click={2} d1={3} d2={4} d3={5} d4={6}",
						p.CharID, session.MapId, session.ClickId, ss.d1, ss.d2, ss.d3, ss.d4));
					continue;
				}

				if (ss.dialogPtr == 13)
				{
					// Verified across 1,107 eve.Emg maps (857 entries): preload/cutscene trigger (safe visual no-op)
					Log(string.Format("CutsceneTriggerSkip dp=13 char={0} map={1} click={2} d1={3} d2={4} d3={5} d4={6} dw1={7}",
						p.CharID, session.MapId, session.ClickId, ss.d1, ss.d2, ss.d3, ss.d4, ss.dw1));
					continue;
				}

				if (ss.dialogPtr == 15)
				{
					// Verified across 1,107 eve.Emg maps (48 entries): cutscene SFX/VFX cue (recorded safely without unverified client opcode)
					if (p.CharID > 0)
					{
						uint packedFx = (((uint)ss.d1) << 16) | (uint)ss.d2;
						_lastSceneEffects[p.CharID] = packedFx;
					}
					Log(string.Format("ActionDp15SceneEffect char={0} map={1} click={2} type={3} fxId={4} d3={5}",
						p.CharID, session.MapId, session.ClickId, ss.d1, ss.d2, ss.d3));
					continue;
				}

				if (ss.dialogPtr == 16)
				{
					// Verified across 1,107 eve.Emg maps (38 entries, siege maps 10065/10066/10068): siege control code (safe no-op)
					Log(string.Format("SiegeControlSkip dp=16 char={0} map={1} click={2} d1={3} d2={4} d3={5} d4={6}",
						p.CharID, session.MapId, session.ClickId, ss.d1, ss.d2, ss.d3, ss.d4));
					continue;
				}

				if (ss.dialogPtr == 1 && (ss.d1 != 2 || ss.d2 < 100))
				{
					continue;
				}

				if ((ss.dialogPtr == 1 || ss.dialogPtr == 2) && session.Event != null)
				{
					SendPacket dlgPkt = AC20.BuildDialog(session.Event, ss);
					if (dlgPkt != null)
					{
						p.Send(dlgPkt);
						session.WaitingDialog = true;
						session.WaitingMenu = false;
						session.ShowedInteraction = true;
						AC32._lastDialog[p.CharID] = DateTime.Now;
						return;
					}
				}
			}

			if (!session.ShowedInteraction && session.MutatedState && session.ChainDepth < 5)
			{
				int curIdx = (session.Branches != null && session.ActiveBranch != null)
					? session.Branches.IndexOf(session.ActiveBranch)
					: -1;
				EvBranch chained = (curIdx >= 0)
					? FindMatchingClickBranch(p, session.Branches, curIdx + 1, session.MiniGameType, session.MiniGameResult, session.MapId)
					: null;
				if (chained != null && chained != session.ActiveBranch && chained.Actions != null && chained.Actions.Count > 0)
				{
					session.ActiveBranch = chained;
					session.ActionIndex = 0;
					session.MutatedState = false;
					session.ChainDepth++;
					Log(string.Format("ChainBranch map={0} click={1} ev={2} -> sub=#{3}",
						session.MapId, session.ClickId,
						session.Event != null ? session.Event.clickID : (ushort)0,
						chained.Head != null ? chained.Head.subIndex : 0));
					AdvanceSession(p, session);
					return;
				}
			}

			if (session.Npc != null && BranchHasPropIntactCondition(session.ActiveBranch, session.ClickId))
			{
				NpcInfo npcInfo = NpcDatLoader.Get(session.Npc.npcId);
				if (npcInfo != null && IsStatefulPropType(npcInfo.Type))
				{
					bool explicitSet = false;
					for (int i = 0; i < actions.Count; i++)
					{
						EvSubSub act = actions[i];
						if (act != null && act.dialogPtr == 2 && act.d2 == 5 && (act.d1 == session.ClickId || act.d1 == 0))
						{
							explicitSet = true;
							break;
						}
					}
					if (!explicitSet)
					{
						SetPropState(p, session.MapId, session.ClickId, 1);
						SendPropState(p, session.ClickId, 1);
						RecordUnlockIfNeeded(p, session);
						Log(string.Format("AutoPropBreak map={0} click={1} state=1", session.MapId, session.ClickId));
					}
				}
			}

			SafeUnlockDialog(p);
			}
			catch (Exception ex)
			{
				Log(string.Format("AdvanceSession error char={0} map={1} click={2}: {3}",
					p.CharID, session.MapId, session.ClickId, ex.Message));
				SafeUnlockDialog(p);
			}
		}

		public static void OnBattleResult(Player p, bool won)
		{
			if (p == null) return;
			try
			{
				EventSession session;
				if (!_sessions.TryGetValue(p.CharID, out session) || session == null)
				{
					return;
				}
				if (!session.WaitingBattle)
				{
					return;
				}
				session.WaitingBattle = false;
				session.WaitingDialog = false;
				session.WaitingMenu = false;
				session.UpdatedAt = DateTime.Now;

				EvBranch resultBranch = FindMatchingBattleResultBranch(p, session.Branches, won);
				if (resultBranch == null && session.BattleMustLose && won)
				{
					// MustLose scripted battle: if solo player wins and no win branch exists, route cleanly to defeat branch
					resultBranch = FindMatchingBattleResultBranch(p, session.Branches, false);
				}
				if (resultBranch == null || resultBranch.Actions == null || resultBranch.Actions.Count == 0)
				{
					Log(string.Format("BattleResult map={0} click={1} grp={2} flags=0x{3:X8} won={4} -> no matching branch",
						session.MapId, session.ClickId, session.BattleGroupId, session.BattleFlags, won));
					ClearSession(p.CharID);
					return;
				}

				session.ActiveBranch = resultBranch;
				session.ActionIndex = 0;
				Log(string.Format("BattleResult map={0} click={1} grp={2} flags=0x{3:X8} mustLose={4} won={5} -> branchSub=#{6} actions={7}",
					session.MapId, session.ClickId, session.BattleGroupId, session.BattleFlags, session.BattleMustLose, won,
					resultBranch.Head != null ? resultBranch.Head.subIndex : 0,
					resultBranch.Actions.Count));

				AdvanceSession(p, session);
			}
			catch (Exception ex)
			{
				Log(string.Format("OnBattleResult error char={0}: {1}", p.CharID, ex.Message));
				SafeUnlockDialog(p);
			}
		}

		public static bool IsWaitingMiniGame(uint charId)
		{
			EventSession session;
			return _sessions.TryGetValue(charId, out session) && session != null && session.WaitingMiniGame;
		}

		public static void OnMiniGameResult(Player p, byte result)
		{
			if (p == null) return;
			try
			{
				EventSession session;
				if (!_sessions.TryGetValue(p.CharID, out session) || session == null || !session.WaitingMiniGame)
				{
					SafeUnlockDialog(p);
					return;
				}
				session.WaitingMiniGame = false;
				session.WaitingDialog = false;
				session.WaitingMenu = false;
				session.MiniGameResult = (int)result;
				session.ShowedInteraction = false;
				session.MutatedState = false;
				session.ChainDepth = 0;
				session.UpdatedAt = DateTime.Now;

				EvBranch resultBranch = FindMatchingMiniGameResultBranch(p, session.Branches, session.MapId, session.MiniGameType, (int)result);
				if (resultBranch == null || resultBranch.Actions == null || resultBranch.Actions.Count == 0)
				{
					Log(string.Format("MiniGameResult map={0} click={1} type={2} result={3} -> no matching branch -> 20,8",
						session.MapId, session.ClickId, session.MiniGameType, result));
					SafeUnlockDialog(p);
					return;
				}

				session.ActiveBranch = resultBranch;
				session.ActionIndex = 0;
				Log(string.Format("MiniGameResult map={0} click={1} type={2} result={3} -> branchSub=#{4} actions={5}",
					session.MapId, session.ClickId, session.MiniGameType, result,
					resultBranch.Head != null ? resultBranch.Head.subIndex : 0,
					resultBranch.Actions.Count));

				AdvanceSession(p, session);
			}
			catch (Exception ex)
			{
				Log(string.Format("OnMiniGameResult error char={0}: {1}", p.CharID, ex.Message));
				SafeUnlockDialog(p);
			}
		}
	}
}
