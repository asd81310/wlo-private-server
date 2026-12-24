using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Game;

namespace DataFiles
{
	public enum BattleStatusType : byte
	{
		None = 0,
		Freeze = 1,
		Stone = 2,
		Confuse = 3,
		Sleep = 4,
		Poison = 5,
		Paralyze = 6,
		Seal = 7
	}

	public enum BattleDebuffKind : byte
	{
		None = 0,
		Atk = 1,
		Def = 2,
		Spd = 3
	}

	public sealed class SkillInfo
	{
		public ushort SkillID;
		public string Name;
		public byte Category;
		public ushort SpCost;
		public byte ElementRaw;
		public ushort RangeType;
		public byte EffectType;
		public byte TierSlot;
		public double Power;
		public double Scale;
		public ushort LearnCost;
		public ushort PrereqSkillId;
		public ushort LearnedSlotIdx;
		public bool IsAllyTarget;
		public byte MaxLevel;
		public byte TargetCount;
		public byte[] TargetCounts;
		public byte StatusCodeRaw;
		public BattleStatusType StatusType;
		public byte StatusTurns;
		public byte StatusChance;

		public bool IsReviveSkill()
		{
			// 11051 is Ice Freeze (EffectType=3), NOT a revive skill; revive skills are EffectType=8 (11053, 15138)
			if (EffectType == 8 || SkillID == 11053 || SkillID == 15138)
			{
				return true;
			}
			if (Name != null && (Name.IndexOf("\u5fa9\u6d3b", StringComparison.Ordinal) >= 0 || Name.IndexOf("\u5fa9\u751f", StringComparison.Ordinal) >= 0))
			{
				return true;
			}
			return false;
		}

		public bool IsCureSkill()
		{
			// Shield (4), SP restore (6), HP heal (7), and revive (8) skills are never status-cleanse skills
			if (EffectType == 4 || EffectType == 6 || EffectType == 7 || EffectType == 8 || SkillID == 11080)
			{
				return false;
			}
			// EffectType == 5: cleanse/assist skills (12043 Awaken, 12048 Thaw, 15100 Antidote, 12042 Cure Confuse, 11043 Cleanse)
			if (EffectType == 5 || SkillID == 12043 || SkillID == 12048 || SkillID == 15100 || SkillID == 12042 || SkillID == 11043)
			{
				return true;
			}
			if (Name != null && (Name.IndexOf("\u89e3\u6bd2", StringComparison.Ordinal) >= 0 ||
				Name.IndexOf("\u6de8\u5316", StringComparison.Ordinal) >= 0 ||
				Name.IndexOf("\u89e3\u9664", StringComparison.Ordinal) >= 0 ||
				Name.IndexOf("\u559a\u9192", StringComparison.Ordinal) >= 0 ||
				Name.IndexOf("\u89e3\u51cd", StringComparison.Ordinal) >= 0))
			{
				return true;
			}
			return false;
		}

		public bool IsMagicOrSpellSkill()
		{
			if (SkillDatLoader.IsBasicAttackSkill(SkillID))
			{
				return false;
			}
			if (SpCost > 0)
			{
				return true;
			}
			return EffectType == 2 || EffectType == 3 || EffectType == 4 || EffectType == 5 || EffectType == 6 ||
				EffectType == 7 || EffectType == 8 || EffectType == 12 || EffectType == 13 ||
				EffectType == 15 || EffectType == 16 || EffectType == 19 || EffectType == 23;
		}

		public Affinity GetAffinity()
		{
			switch (ElementRaw)
			{
				case 1: return Affinity.Earth;
				case 2: return Affinity.Water;
				case 3: return Affinity.Fire;
				case 4: return Affinity.Wind;
				default: return Affinity.Normal;
			}
		}

		public int GetTargetCountForLevel(int skillLv)
		{
			int safeLv = (skillLv < 1) ? 1 : skillLv;
			if (TargetCounts != null && TargetCounts.Length >= 4)
			{
				int tier = (safeLv - 1) / 3;
				if (tier < 0) tier = 0;
				if (tier > 3) tier = 3;
				byte tc = TargetCounts[tier];
				if (tc > 0) return (int)tc;
			}
			return (TargetCount > 0) ? (int)TargetCount : 1;
		}
	}

	public sealed class SkillTreeEntry
	{
		public readonly ushort SkillID;
		public readonly ushort PrereqSkillId;
		public readonly ushort ReqStr;
		public readonly ushort ReqCon;
		public readonly ushort ReqInt;
		public readonly ushort ReqWis;
		public readonly ushort ReqAgi;

		public SkillTreeEntry(ushort skillId, ushort prereqSkillId, ushort reqStr, ushort reqCon, ushort reqInt, ushort reqWis, ushort reqAgi)
		{
			SkillID = skillId;
			PrereqSkillId = prereqSkillId;
			ReqStr = reqStr;
			ReqCon = reqCon;
			ReqInt = reqInt;
			ReqWis = reqWis;
			ReqAgi = reqAgi;
		}
	}

	public sealed class SkillAnimTiming
	{
		public ushort SkillID;
		public int DurationMs;
		public int LastHitMs;
	}

	public static class SkillDatLoader
	{
		private const int RecordBytes = 148;
		private static Dictionary<ushort, SkillInfo> _skills = new Dictionary<ushort, SkillInfo>();
		private static Dictionary<ushort, ushort> _upgradesByPrereq = new Dictionary<ushort, ushort>();
		private static Dictionary<ushort, SkillAnimTiming> _animTimings = new Dictionary<ushort, SkillAnimTiming>();

		public static bool Loaded { get; private set; }

		public static int AnimTimingCount
		{
			get
			{
				Dictionary<ushort, SkillAnimTiming> timings = _animTimings;
				return (timings != null) ? timings.Count : 0;
			}
		}

		public static int Count
		{
			get
			{
				Dictionary<ushort, SkillInfo> skills = _skills;
				return (skills != null) ? skills.Count : 0;
			}
		}

		public static bool Load(string filePath)
		{
			if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
			{
				return false;
			}
			Dictionary<ushort, SkillInfo> dict = new Dictionary<ushort, SkillInfo>();
			Dictionary<ushort, ushort> upgrades = new Dictionary<ushort, ushort>();
			try
			{
				byte[] data = File.ReadAllBytes(filePath);
				if (data == null || data.Length < RecordBytes * 2 || data.Length % RecordBytes != 0)
				{
					return false;
				}

				Encoding big5 = GetBig5Encoding();
				for (int off = RecordBytes; off + RecordBytes <= data.Length; off += RecordBytes)
				{
					ushort skillId = DecodeWord(data, off + 22);
					if (skillId == 0)
					{
						continue;
					}

					byte nlen = data[off];
					if (nlen > 20)
					{
						nlen = 20;
					}
					byte[] nb = new byte[20];
					Array.Copy(data, off + 1, nb, 0, 20);
					Array.Reverse(nb);
					string name = (nlen > 0) ? big5.GetString(nb, 0, nlen).TrimEnd('\0') : "";

					SkillInfo info = new SkillInfo();
					info.SkillID = skillId;
					info.Name = name;
					info.Category = DecodeByte(data[off + 21]);
					info.SpCost = DecodeWord(data, off + 24);
					info.ElementRaw = DecodeByte(data[off + 26]);
					info.RangeType = DecodeWord(data, off + 27);
					info.EffectType = DecodeByte(data[off + 29]);
					info.TierSlot = DecodeByte(data[off + 30]);

					double pw = BitConverter.ToDouble(data, off + 32);
					double sc = BitConverter.ToDouble(data, off + 40);
					info.Power = (double.IsNaN(pw) || double.IsInfinity(pw)) ? 0.0 : pw;
					info.Scale = (double.IsNaN(sc) || double.IsInfinity(sc)) ? 0.0 : sc;

					info.LearnCost = DecodeWord(data, off + 49);
					info.PrereqSkillId = DecodeWord(data, off + 54);
					info.LearnedSlotIdx = DecodeWord(data, off + 97);
					info.IsAllyTarget = DecodeByte(data[off + 99]) != 0;
					info.StatusCodeRaw = DecodeByte(data[off + 102]);
					info.MaxLevel = DecodeByte(data[off + 105]);
					info.TargetCounts = new byte[4];
					byte prevTc = 1;
					for (int ti = 0; ti < 4; ti++)
					{
						byte rawTc = DecodeByte(data[off + 109 + ti]);
						if (rawTc == 0)
						{
							rawTc = prevTc;
						}
						info.TargetCounts[ti] = rawTc;
						prevTc = rawTc;
					}
					info.TargetCount = info.TargetCounts[0];
					PopulateStatusMetadata(info);

					if (!dict.ContainsKey(skillId))
					{
						dict[skillId] = info;
						if (info.PrereqSkillId > 0 && info.LearnedSlotIdx > 0 && !upgrades.ContainsKey(info.PrereqSkillId))
						{
							upgrades[info.PrereqSkillId] = skillId;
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

			if (!upgrades.ContainsKey(11007) && dict.ContainsKey(11014))
			{
				upgrades[11007] = 11014;
			}

			_skills = dict;
			_upgradesByPrereq = upgrades;
			Loaded = true;
			string dir = Path.GetDirectoryName(filePath);
			if (!string.IsNullOrEmpty(dir))
			{
				string mbtmPath = Path.Combine(dir, "SkillData.MBTM");
				if (File.Exists(mbtmPath))
				{
					LoadAnimData(mbtmPath);
				}
			}
			return true;
		}

		public static bool LoadAnimData(string filePath)
		{
			if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
			{
				return false;
			}
			Dictionary<ushort, SkillAnimTiming> dict = new Dictionary<ushort, SkillAnimTiming>();
			try
			{
				byte[] data = File.ReadAllBytes(filePath);
				if (data == null || data.Length < 12)
				{
					return false;
				}
				ushort count = BitConverter.ToUInt16(data, data.Length - 2);
				int idxStart = data.Length - 2 - (int)count * 10;
				if (count == 0 || idxStart < 0)
				{
					return false;
				}
				for (int i = 0; i < count; i++)
				{
					int pos = idxStart + i * 10;
					ushort sid = BitConverter.ToUInt16(data, pos);
					uint off = BitConverter.ToUInt32(data, pos + 2);
					if ((long)off + 26 > idxStart)
					{
						continue;
					}
					uint rawDur = BitConverter.ToUInt32(data, (int)off + 5);
					int durMs = (rawDur > 15000u) ? 15000 : (int)rawDur;
					byte nhits = data[(int)off + 25];
					int hitLoop = Math.Min((int)nhits, 16);
					int maxHitMs = 0;
					for (int h = 0; h < hitLoop; h++)
					{
						long hOff = (long)off + 26 + h * 5;
						if (hOff + 5 > idxStart)
						{
							break;
						}
						uint t = BitConverter.ToUInt32(data, (int)hOff);
						if (t > 50u && t <= 15000u && (int)t > maxHitMs)
						{
							maxHitMs = (int)t;
						}
					}
					SkillAnimTiming timing = new SkillAnimTiming();
					timing.SkillID = sid;
					timing.DurationMs = durMs;
					timing.LastHitMs = maxHitMs;
					dict[sid] = timing;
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
			_animTimings = dict;
			return true;
		}

		public static bool TryGetAnimTiming(ushort skillId, out int durationMs, out int lastHitMs)
		{
			durationMs = 0;
			lastHitMs = 0;
			if (skillId == 0)
			{
				return false;
			}
			Dictionary<ushort, SkillAnimTiming> timings = _animTimings;
			if (timings == null)
			{
				return false;
			}
			SkillAnimTiming timing;
			if (!timings.TryGetValue(skillId, out timing) || timing == null)
			{
				return false;
			}
			durationMs = timing.DurationMs;
			lastHitMs = timing.LastHitMs;
			return true;
		}

		public static bool IsBasicAttackSkill(ushort skillId)
		{
			return skillId == 0 ||
				(skillId >= 10001 && skillId <= 10007) ||
				(skillId >= 10010 && skillId <= 10012) ||
				(skillId >= 10015 && skillId <= 10020) ||
				skillId == 10023 ||
				skillId == 10026 ||
				skillId == 10027;
		}

		public static SkillInfo Get(ushort skillId)
		{
			if (skillId == 0) return null;
			Dictionary<ushort, SkillInfo> skills = _skills;
			if (skills == null) return null;
			SkillInfo info;
			return skills.TryGetValue(skillId, out info) ? info : null;
		}

		public static void PopulateStatusMetadata(SkillInfo info)
		{
			if (info == null || info.StatusType != BattleStatusType.None)
			{
				return;
			}
			if (info.IsAllyTarget || info.EffectType == 4 || info.EffectType == 5 || info.EffectType == 6 ||
				info.EffectType == 7 || info.EffectType == 8 || info.EffectType == 16 || info.EffectType == 19 ||
				info.IsCureSkill() ||
				IsDustSealSkill(info.SkillID, info) || info.SkillID == 15188 || info.SkillID == 15190 ||
				info.SkillID == 11056 || info.SkillID == 11073 ||
				info.SkillID == 15240 || info.SkillID == 15241 || info.SkillID == 15242 || info.SkillID == 25244 ||
				info.SkillID == 15243 || info.SkillID == 15244 || info.SkillID == 15245 ||
				info.SkillID == 15222 || info.SkillID == 15225 || info.SkillID == 25067 || info.SkillID == 15166 ||
				info.SkillID == 25147)
			{
				return;
			}

			// Damage skills with on-hit stun (Paralyze, 1 turn): 15006/18030 (20%), 15041/30009 (35%)
			if (info.SkillID == 15006 || info.SkillID == 18030)
			{
				info.StatusType = BattleStatusType.Paralyze;
				if (info.StatusTurns == 0) info.StatusTurns = 1;
				if (info.StatusChance == 0) info.StatusChance = 20;
				return;
			}
			if (info.SkillID == 15041 || info.SkillID == 30009)
			{
				info.StatusType = BattleStatusType.Paralyze;
				if (info.StatusTurns == 0) info.StatusTurns = 1;
				if (info.StatusChance == 0) info.StatusChance = 35;
				return;
			}

			BattleStatusType st = BattleStatusType.None;
			if (info.EffectType == 15)
			{
				// EffectType == 15 only permits Confuse (210/170) and Poison (214, plus 15209 毒花粉)
				if (info.StatusCodeRaw == 210 || info.StatusCodeRaw == 170)
				{
					st = BattleStatusType.Confuse;
				}
				else if (info.StatusCodeRaw == 214 || info.SkillID == 15209)
				{
					st = BattleStatusType.Poison;
				}
				else
				{
					return;
				}
			}
			else
			{
				// Official Skill.dat record offset +102 (DecodeByte) status code
				switch (info.StatusCodeRaw)
				{
					case 58:
					case 88: // 15033 冰球術
						st = BattleStatusType.Freeze;
						break;
					case 115:
						st = BattleStatusType.Stone;
						break;
					case 55:
						st = BattleStatusType.Sleep;
						break;
					case 77:
						st = BattleStatusType.Seal;
						break;
					case 254:
					case 50: // 丟香蕉
					case 67: // 藤之纏繞
						st = BattleStatusType.Paralyze;
						break;
					case 210:
					case 170: // 25348 魅惑
						st = BattleStatusType.Confuse;
						break;
					case 214:
						st = BattleStatusType.Poison;
						break;
				}

				if (st == BattleStatusType.None && info.SkillID == 15209)
				{
					st = BattleStatusType.Poison;
				}

				if (st == BattleStatusType.None && info.StatusCodeRaw == 0)
				{
					// Fallback when StatusCodeRaw is absent (e.g. synthetic SkillInfo in tests)
					string name = info.Name ?? string.Empty;
					if (info.SkillID == 11051 || name.IndexOf("\u51b0\u51cd", StringComparison.Ordinal) >= 0 || name.IndexOf("\u51cd\u7d50", StringComparison.Ordinal) >= 0 || name.IndexOf("\u51b0\u5c01", StringComparison.Ordinal) >= 0)
					{
						st = BattleStatusType.Freeze;
					}
					else if (info.SkillID == 15035 || name.IndexOf("\u77f3\u5316", StringComparison.Ordinal) >= 0)
					{
						st = BattleStatusType.Stone;
					}
					else if (info.SkillID == 11003 || info.SkillID == 15036 || (name.IndexOf("\u6df7\u4e82", StringComparison.Ordinal) >= 0 && name.IndexOf("\u89e3\u9664", StringComparison.Ordinal) < 0))
					{
						st = BattleStatusType.Confuse;
					}
					else if (info.SkillID == 12041 || name.IndexOf("\u50ac\u7720", StringComparison.Ordinal) >= 0 || name.IndexOf("\u660f\u7761", StringComparison.Ordinal) >= 0 || name.IndexOf("\u5165\u5922", StringComparison.Ordinal) >= 0 || name.IndexOf("\u7761\u7720", StringComparison.Ordinal) >= 0)
					{
						st = BattleStatusType.Sleep;
					}
					else if (info.SkillID == 11002 || (name.IndexOf("\u6bd2", StringComparison.Ordinal) >= 0 && name.IndexOf("\u89e3\u6bd2", StringComparison.Ordinal) < 0))
					{
						st = BattleStatusType.Poison;
					}
					else if (info.SkillID == 11026 || name.IndexOf("\u9ebb\u75fa", StringComparison.Ordinal) >= 0 || name.IndexOf("\u9ebb\u75f9", StringComparison.Ordinal) >= 0 || name.IndexOf("\u9ebb\u9189", StringComparison.Ordinal) >= 0)
					{
						st = BattleStatusType.Paralyze;
					}
					else if (info.SkillID == 15032 || name.IndexOf("\u5c01\u9b54", StringComparison.Ordinal) >= 0 || name.IndexOf("\u5492\u7e1b", StringComparison.Ordinal) >= 0)
					{
						st = BattleStatusType.Seal;
					}
					else if (info.EffectType == 3 || info.EffectType == 13)
					{
						switch (info.ElementRaw)
						{
							case 1: st = BattleStatusType.Stone; break;
							case 2: st = BattleStatusType.Freeze; break;
							case 3: st = BattleStatusType.Confuse; break;
							case 4: st = BattleStatusType.Paralyze; break;
							default: st = BattleStatusType.Seal; break;
						}
					}
				}
			}

			if (st != BattleStatusType.None)
			{
				info.StatusType = st;
				if (info.StatusTurns == 0)
				{
					info.StatusTurns = (st == BattleStatusType.Poison) ? (byte)3 : (info.TierSlot >= 2 ? (byte)3 : (byte)2);
				}
				if (info.StatusChance == 0)
				{
					if (info.SkillID == 15209)
					{
						info.StatusChance = 65;
					}
					else
					{
						bool isPureStatus = (info.EffectType == 3 || info.EffectType == 5 || info.EffectType == 13 || info.EffectType == 15 || info.Power <= 1.0);
						info.StatusChance = isPureStatus ? (byte)75 : (byte)35;
					}
				}
			}
		}

		public static bool IsDispelWallSkill(SkillInfo sk)
		{
			if (sk == null) return false;
			if (sk.EffectType == 16 || sk.SkillID == 12046 || sk.SkillID == 25059)
			{
				return true;
			}
			string name = sk.Name ?? string.Empty;
			return name.IndexOf("卸牆", StringComparison.Ordinal) >= 0 ||
				name.IndexOf("破牆", StringComparison.Ordinal) >= 0 ||
				name.IndexOf("驅散", StringComparison.Ordinal) >= 0 ||
				name.IndexOf("破盾", StringComparison.Ordinal) >= 0 ||
				name.IndexOf("卸除", StringComparison.Ordinal) >= 0;
		}

		public static BattleDebuffKind GetDebuffKind(SkillInfo sk)
		{
			if (sk == null || sk.StatusType != BattleStatusType.None || IsDispelWallSkill(sk) ||
				sk.SkillID == 15188 || IsDustSealSkill(sk.SkillID, sk) || sk.SkillID == 15243 || sk.SkillID == 15244)
			{
				return BattleDebuffKind.None;
			}
			if (sk.SkillID == 11056)
			{
				return BattleDebuffKind.Spd;
			}
			if (sk.EffectType != 15)
			{
				return BattleDebuffKind.None;
			}
			string name = sk.Name ?? string.Empty;
			if (name.IndexOf("降敏", StringComparison.Ordinal) >= 0 ||
				name.IndexOf("緩速", StringComparison.Ordinal) >= 0 ||
				name.IndexOf("減速", StringComparison.Ordinal) >= 0 ||
				name.IndexOf("遲緩", StringComparison.Ordinal) >= 0 ||
				name.IndexOf("慢", StringComparison.Ordinal) >= 0)
			{
				return BattleDebuffKind.Spd;
			}
			if (name.IndexOf("降防", StringComparison.Ordinal) >= 0 ||
				name.IndexOf("破防", StringComparison.Ordinal) >= 0 ||
				name.IndexOf("破甲", StringComparison.Ordinal) >= 0 ||
				name.IndexOf("脆化", StringComparison.Ordinal) >= 0 ||
				name.IndexOf("脆弱", StringComparison.Ordinal) >= 0)
			{
				return BattleDebuffKind.Def;
			}
			if (name.IndexOf("降攻", StringComparison.Ordinal) >= 0 ||
				name.IndexOf("縮水", StringComparison.Ordinal) >= 0 ||
				name.IndexOf("虛弱", StringComparison.Ordinal) >= 0 ||
				name.IndexOf("弱化", StringComparison.Ordinal) >= 0 ||
				name.IndexOf("衰弱", StringComparison.Ordinal) >= 0 ||
				name.IndexOf("萎縮", StringComparison.Ordinal) >= 0)
			{
				return BattleDebuffKind.Atk;
			}
			return BattleDebuffKind.Atk;
		}

		public static BattleStatusType GetCureTargetStatus(SkillInfo sk)
		{
			if (sk == null || !sk.IsCureSkill())
			{
				return BattleStatusType.None;
			}
			if (sk.SkillID == 11043)
			{
				return BattleStatusType.None;
			}
			string name = sk.Name ?? string.Empty;
			if (name.IndexOf("淨化", StringComparison.Ordinal) >= 0 ||
				name.IndexOf("異常解除", StringComparison.Ordinal) >= 0 ||
				name.IndexOf("全體", StringComparison.Ordinal) >= 0 ||
				name.IndexOf("全部", StringComparison.Ordinal) >= 0 ||
				name.IndexOf("萬能", StringComparison.Ordinal) >= 0)
			{
				return BattleStatusType.None;
			}
			if (sk.SkillID == 15100 || name.IndexOf("解毒", StringComparison.Ordinal) >= 0)
			{
				return BattleStatusType.Poison;
			}
			if (sk.SkillID == 12048 || name.IndexOf("解凍", StringComparison.Ordinal) >= 0 || name.IndexOf("融冰", StringComparison.Ordinal) >= 0)
			{
				return BattleStatusType.Freeze;
			}
			if (sk.SkillID == 12043 || name.IndexOf("喚醒", StringComparison.Ordinal) >= 0 || name.IndexOf("清醒", StringComparison.Ordinal) >= 0 || name.IndexOf("解眠", StringComparison.Ordinal) >= 0)
			{
				return BattleStatusType.Sleep;
			}
			if (sk.SkillID == 12042 || name.IndexOf("混亂", StringComparison.Ordinal) >= 0)
			{
				return BattleStatusType.Confuse;
			}
			if (name.IndexOf("石化", StringComparison.Ordinal) >= 0)
			{
				return BattleStatusType.Stone;
			}
			if (name.IndexOf("麻痺", StringComparison.Ordinal) >= 0 || name.IndexOf("麻痹", StringComparison.Ordinal) >= 0)
			{
				return BattleStatusType.Paralyze;
			}
			if (name.IndexOf("封魔", StringComparison.Ordinal) >= 0 || name.IndexOf("解封", StringComparison.Ordinal) >= 0)
			{
				return BattleStatusType.Seal;
			}
			return BattleStatusType.None;
		}

		public static bool IsHotFireBuffSkill(SkillInfo sk)
		{
			if (sk == null) return false;
			if (sk.SkillID == 15189)
			{
				return true;
			}
			if (sk.SkillID == 11072 || sk.SkillID == 15171)
			{
				return false;
			}
			if (sk.EffectType == 19 && sk.Name != null)
			{
				if (sk.Name.IndexOf("熱火", StringComparison.Ordinal) >= 0)
				{
					return true;
				}
			}
			return false;
		}

		public static bool IsFireCondenseBuffSkill(SkillInfo sk)
		{
			if (sk == null) return false;
			if (sk.SkillID == 15171)
			{
				return true;
			}
			if (sk.SkillID == 11072 || sk.SkillID == 15189)
			{
				return false;
			}
			if (sk.EffectType == 19 && sk.Name != null)
			{
				if (sk.Name.IndexOf("火凝", StringComparison.Ordinal) >= 0)
				{
					return true;
				}
			}
			return false;
		}

		public static bool IsDragonSoulSkill(ushort skillId)
		{
			return skillId == 15222 || skillId == 15225 || skillId == 25067 || skillId == 15166;
		}

		public static bool IsFatalStrikeSkill(ushort skillId)
		{
			return skillId == 25147;
		}

		public static bool IsDustSealSkill(ushort skillId, SkillInfo sk)
		{
			if (skillId == 15187 || skillId == 25134 || skillId == 25202 || skillId == 25215)
			{
				return true;
			}
			if (sk != null)
			{
				if (sk.SkillID == 15187 || sk.SkillID == 25134 || sk.SkillID == 25202 || sk.SkillID == 25215)
				{
					return true;
				}
				if (sk.EffectType == 15 && sk.StatusCodeRaw == 24)
				{
					return true;
				}
			}
			return false;
		}

		public static bool IsDamageWithStunSkill(ushort skillId)
		{
			return skillId == 15006 || skillId == 18030 || skillId == 15041 || skillId == 30009;
		}

		public static bool IsDustSealBlockedSkill(ushort skillId, SkillInfo sk)
		{
			if (IsDragonSoulSkill(skillId) || IsDustSealSkill(skillId, sk))
			{
				return true;
			}
			if (skillId == 15240 || skillId == 15242 || skillId == 25244 || skillId == 15243 || skillId == 15244 || skillId == 15245 ||
				skillId == 15239 || skillId == 15188 || skillId == 15189 || skillId == 15190 ||
				skillId == 17018 || skillId == 17013 || skillId == 15226 ||
				skillId == 25059 || skillId == 25316 || skillId == 25344)
			{
				return true;
			}
			if (sk == null || IsBasicAttackSkill(skillId) || IsDamageWithStunSkill(skillId) || skillId == 15241 || skillId == 17011 || skillId == 17019 || skillId == 25147)
			{
				return false;
			}
			if (sk.IsAllyTarget || sk.IsReviveSkill() || sk.IsCureSkill() || IsDispelWallSkill(sk))
			{
				return true;
			}
			return sk.EffectType == 4 || sk.EffectType == 5 || sk.EffectType == 6 || sk.EffectType == 7 ||
				sk.EffectType == 8 || sk.EffectType == 12 || sk.EffectType == 13 || sk.EffectType == 15 ||
				sk.EffectType == 16 || sk.EffectType == 19;
		}

		public static ICollection<SkillInfo> GetAll()
		{
			Dictionary<ushort, SkillInfo> skills = _skills;
			if (skills == null) return new List<SkillInfo>();
			return skills.Values;
		}

		public static ushort GetLearnedSlotIdx(ushort skillId)
		{
			if (skillId == 0) return 0;
			Dictionary<ushort, SkillInfo> skills = _skills;
			if (skills == null) return 0;
			SkillInfo info;
			return (skills.TryGetValue(skillId, out info) && info != null) ? info.LearnedSlotIdx : (ushort)0;
		}

		public static byte GetMaxLevel(ushort skillId)
		{
			if (skillId == 0) return 0;
			Dictionary<ushort, SkillInfo> skills = _skills;
			if (skills == null) return 0;
			SkillInfo info;
			return (skills.TryGetValue(skillId, out info) && info != null) ? info.MaxLevel : (byte)0;
		}

		public static ushort GetUpgradeSkill(ushort skillId)
		{
			if (skillId == 0) return 0;
			Dictionary<ushort, ushort> upgrades = _upgradesByPrereq;
			if (upgrades == null) return 0;
			ushort nextId;
			return upgrades.TryGetValue(skillId, out nextId) ? nextId : (ushort)0;
		}

		public static uint ExpDeltaForLevel(byte targetLevel)
		{
			if (targetLevel <= 1) return 0u;
			return (uint)Math.Round(Math.Pow((double)targetLevel, 3.1)) + 5u;
		}

		public static uint CumulativeExpForLevel(byte level)
		{
			if (level <= 1) return 0u;
			uint total = 0u;
			for (int lv = 2; lv <= level; lv++)
			{
				total += ExpDeltaForLevel((byte)lv);
			}
			return total;
		}

		private static readonly Dictionary<Affinity, SkillTreeEntry[]> _skillTrees = BuildSkillTrees();

		private static Dictionary<Affinity, SkillTreeEntry[]> BuildSkillTrees()
		{
			Dictionary<Affinity, SkillTreeEntry[]> map = new Dictionary<Affinity, SkillTreeEntry[]>();
			map[Affinity.Earth] = new SkillTreeEntry[]
			{
				// Physical branch
				new SkillTreeEntry(15085, 0,     0, 0, 0, 0, 0),
				new SkillTreeEntry(11017, 15085, 16, 0, 0, 0, 0),
				new SkillTreeEntry(11087, 11017, 28, 0, 0, 0, 0),
				new SkillTreeEntry(15083, 11087, 44, 0, 0, 2, 0),
				new SkillTreeEntry(15049, 15083, 60, 5, 0, 0, 0),
				new SkillTreeEntry(15146, 15049, 80, 0, 0, 0, 4),
				// Magic branch
				new SkillTreeEntry(12006, 0,     0, 0, 0, 0, 0),
				new SkillTreeEntry(15056, 12006, 0, 0, 16, 0, 0),
				new SkillTreeEntry(11019, 15056, 0, 0, 28, 0, 0),
				new SkillTreeEntry(11031, 11019, 0, 0, 46, 0, 0),
				new SkillTreeEntry(15086, 11031, 0, 0, 67, 0, 0),
				new SkillTreeEntry(11107, 15086, 0, 0, 90, 3, 0),
				// Assist branch
				new SkillTreeEntry(11057, 0,     0, 0, 0, 0, 0),
				new SkillTreeEntry(12043, 11057, 0, 0, 0, 11, 0),
				new SkillTreeEntry(12048, 12043, 0, 0, 0, 18, 0),
				new SkillTreeEntry(11055, 12048, 0, 0, 0, 29, 0),
				new SkillTreeEntry(15070, 11055, 0, 4, 0, 38, 0),
				new SkillTreeEntry(15035, 15070, 0, 0, 4, 48, 0)
			};
			map[Affinity.Water] = new SkillTreeEntry[]
			{
				// Physical branch
				new SkillTreeEntry(15091, 0,     0, 0, 0, 0, 0),
				new SkillTreeEntry(11001, 15091, 13, 0, 0, 0, 0),
				new SkillTreeEntry(11044, 11001, 19, 0, 1, 0, 0),
				new SkillTreeEntry(15019, 11044, 27, 0, 2, 0, 0),
				new SkillTreeEntry(12007, 15019, 35, 0, 3, 0, 0),
				new SkillTreeEntry(15156, 12007, 58, 0, 4, 0, 0),
				// Magic branch
				new SkillTreeEntry(15097, 0,     0, 0, 0, 0, 0),
				new SkillTreeEntry(11040, 15097, 0, 0, 16, 0, 0),
				new SkillTreeEntry(11110, 11040, 0, 0, 28, 0, 0),
				new SkillTreeEntry(11113, 11110, 0, 0, 46, 0, 0),
				new SkillTreeEntry(11024, 11113, 0, 0, 65, 2, 0),
				new SkillTreeEntry(15158, 11024, 0, 0, 85, 6, 0),
				// Assist branch
				new SkillTreeEntry(15100, 0,     0, 0, 0, 0, 0),
				new SkillTreeEntry(11042, 15100, 0, 0, 0, 13, 0),
				new SkillTreeEntry(15075, 11042, 0, 0, 0, 19, 0),
				new SkillTreeEntry(11080, 15075, 0, 0, 0, 25, 0),
				new SkillTreeEntry(11051, 11080, 0, 0, 1, 30, 0),
				new SkillTreeEntry(11043, 11051, 0, 0, 0, 36, 0)
			};
			map[Affinity.Fire] = new SkillTreeEntry[]
			{
				// Physical branch
				new SkillTreeEntry(11016, 0,     0, 0, 0, 0, 0),
				new SkillTreeEntry(15101, 11016, 16, 0, 0, 0, 0),
				new SkillTreeEntry(11114, 15101, 28, 0, 0, 0, 0),
				new SkillTreeEntry(12039, 11114, 46, 0, 0, 0, 0),
				new SkillTreeEntry(15102, 12039, 65, 0, 0, 2, 0),
				new SkillTreeEntry(15044, 15102, 85, 0, 0, 0, 4),
				// Magic branch
				new SkillTreeEntry(11166, 0,     0, 0, 0, 0, 0),
				new SkillTreeEntry(11005, 11166, 0, 0, 15, 2, 0),
				new SkillTreeEntry(11034, 11005, 0, 0, 27, 0, 0),
				new SkillTreeEntry(15109, 11034, 0, 0, 45, 0, 0),
				new SkillTreeEntry(15111, 15109, 0, 0, 66, 0, 0),
				new SkillTreeEntry(11035, 15111, 0, 0, 86, 6, 0),
				// Assist branch
				new SkillTreeEntry(11056, 0,     0, 0, 0, 0, 0),
				new SkillTreeEntry(11002, 11056, 0, 0, 0, 11, 0),
				new SkillTreeEntry(11072, 11002, 0, 0, 0, 18, 0),
				new SkillTreeEntry(12045, 11072, 0, 0, 0, 29, 0),
				new SkillTreeEntry(11003, 12045, 0, 0, 0, 42, 0),
				new SkillTreeEntry(15171, 11003, 0, 0, 1, 55, 0)
			};
			map[Affinity.Wind] = new SkillTreeEntry[]
			{
				// Physical branch
				new SkillTreeEntry(11007, 0,     0, 0, 0, 0, 0),
				new SkillTreeEntry(15079, 11007, 5, 0, 0, 0, 10),
				new SkillTreeEntry(15117, 15079, 10, 0, 0, 0, 17),
				new SkillTreeEntry(15002, 15117, 0, 0, 0, 0, 35),
				new SkillTreeEntry(11046, 15002, 20, 0, 0, 0, 46),
				new SkillTreeEntry(15114, 11046, 35, 0, 0, 0, 55),
				// Magic branch
				new SkillTreeEntry(30002, 0,     0, 0, 0, 0, 0),
				new SkillTreeEntry(11015, 30002, 0, 0, 15, 0, 0),
				new SkillTreeEntry(15123, 11015, 0, 0, 23, 5, 0),
				new SkillTreeEntry(15125, 15123, 0, 0, 41, 0, 0),
				new SkillTreeEntry(15048, 15125, 0, 0, 62, 0, 0),
				new SkillTreeEntry(15161, 15048, 0, 0, 86, 0, 0),
				// Assist branch
				new SkillTreeEntry(11052, 0,     0, 0, 0, 0, 0),
				new SkillTreeEntry(11073, 11052, 0, 0, 0, 11, 0),
				new SkillTreeEntry(12046, 11073, 0, 0, 0, 18, 0),
				new SkillTreeEntry(15032, 12046, 0, 0, 4, 25, 0),
				new SkillTreeEntry(15036, 15032, 0, 0, 0, 38, 0),
				new SkillTreeEntry(11026, 15036, 0, 0, 7, 49, 0)
			};
			return map;
		}

		public static ushort[] GetStarterSkills(Affinity elem)
		{
			switch (elem)
			{
				case Affinity.Earth:
					return new ushort[] { 15085, 12006, 11057 };
				case Affinity.Water:
					return new ushort[] { 15091, 15097, 15100 };
				case Affinity.Fire:
					return new ushort[] { 11016, 11166, 11056 };
				case Affinity.Wind:
					return new ushort[] { 11007, 30002, 11052 };
				default:
					return new ushort[] { 15085, 12006 };
			}
		}

		public static List<ushort> GetUnlockableSkillsByStats(Affinity elem, int str, int con, int intel, int wis, int agi, Func<ushort, bool> hasSkill)
		{
			List<ushort> result = new List<ushort>();
			if (hasSkill == null)
			{
				return result;
			}
			SkillTreeEntry[] tree;
			if (!_skillTrees.TryGetValue(elem, out tree) || tree == null)
			{
				return result;
			}
			HashSet<ushort> added = new HashSet<ushort>();
			bool progress = true;
			while (progress)
			{
				progress = false;
				for (int i = 0; i < tree.Length; i++)
				{
					SkillTreeEntry node = tree[i];
					if (node == null)
					{
						continue;
					}
					if (hasSkill(node.SkillID) || added.Contains(node.SkillID))
					{
						continue;
					}
					if (node.PrereqSkillId != 0 && !hasSkill(node.PrereqSkillId) && !added.Contains(node.PrereqSkillId))
					{
						continue;
					}
					if (str >= node.ReqStr && con >= node.ReqCon && intel >= node.ReqInt &&
						wis >= node.ReqWis && agi >= node.ReqAgi)
					{
						added.Add(node.SkillID);
						result.Add(node.SkillID);
						progress = true;
					}
				}
			}
			return result;
		}

		public static List<ushort> GetAutoUnlockSkillsForLevel(Affinity elem, int level, Func<ushort, bool> hasSkill)
		{
			return new List<ushort>();
		}

		/// <summary>
		/// Returns valid Skill.dat IDs for the given reborn job (Killer/Warrior/Knight/Wit/Priest/Seer).
		/// Every returned skill ID is guaranteed to satisfy SkillDatLoader.Get(id) != null.
		/// Uses verified IDs first, then Skill.dat name matching, then a deterministic role-matched fallback.
		/// </summary>
		public static ushort[] GetRebornJobSkills(RebornJob job)
		{
			if (job == RebornJob.none || job == RebornJob.NissRB)
			{
				return new ushort[0];
			}
			Dictionary<ushort, SkillInfo> skills = _skills;
			if (skills == null || skills.Count == 0)
			{
				return new ushort[0];
			}

			List<ushort> result = new List<ushort>();
			HashSet<ushort> seen = new HashSet<ushort>();

			ushort[] verifiedIds = GetVerifiedRebornJobSkillIds(job);
			for (int i = 0; i < verifiedIds.Length; i++)
			{
				ushort sid = verifiedIds[i];
				if (sid != 0 && Get(sid) != null && seen.Add(sid))
				{
					result.Add(sid);
				}
			}

			string[] nameKeywords = GetRebornJobNameKeywords(job);
			if (nameKeywords.Length > 0 && result.Count == 0)
			{
				List<SkillInfo> sorted = GetSortedSkills(skills);
				for (int i = 0; i < sorted.Count && result.Count < 2; i++)
				{
					SkillInfo sk = sorted[i];
					if (sk == null || sk.SkillID == 0 || string.IsNullOrEmpty(sk.Name)) continue;
					if (seen.Contains(sk.SkillID)) continue;
					for (int k = 0; k < nameKeywords.Length; k++)
					{
						if (sk.Name.IndexOf(nameKeywords[k], StringComparison.Ordinal) >= 0)
						{
							if (seen.Add(sk.SkillID))
							{
								result.Add(sk.SkillID);
							}
							break;
						}
					}
				}
			}

			// Deterministic fallback from loaded Skill.dat if verified IDs + name scan yielded empty
			if (result.Count == 0)
			{
				ushort fallback = FindFallbackRebornJobSkill(job, skills);
				if (fallback != 0 && Get(fallback) != null && seen.Add(fallback))
				{
					result.Add(fallback);
				}
			}

			return result.ToArray();
		}

		private static ushort[] GetVerifiedGoddessSkillIds(Affinity element)
		{
			switch (element)
			{
				case Affinity.Earth:
					return new ushort[] { 15187, 17018 }; // 塵封術, 蓋亞的守護
				case Affinity.Water:
					return new ushort[] { 15188, 17011 }; // 縮水術, 納亞茲的回憶
				case Affinity.Fire:
					return new ushort[] { 15189, 17019 }; // 熱火咒, 薩薇爾的振翅
				case Affinity.Wind:
					return new ushort[] { 15190, 17013 }; // 隱形術, 齊菲兒的呢喃
				default:
					return new ushort[] { 15187, 17018 };
			}
		}

		/// <summary>
		/// Returns both Tier-1 and Tier-2 elemental Goddess Skills ([tier1, tier2]) for Earth/Water/Fire/Wind.
		/// </summary>
		public static ushort[] GetGoddessSkills(Affinity element)
		{
			Dictionary<ushort, SkillInfo> skills = _skills;
			if (skills == null || skills.Count == 0)
			{
				return new ushort[0];
			}
			Affinity resolvedElem = (element == Affinity.Earth || element == Affinity.Water || element == Affinity.Fire || element == Affinity.Wind)
				? element
				: Affinity.Earth;
			ushort[] verified = GetVerifiedGoddessSkillIds(resolvedElem);
			List<ushort> result = new List<ushort>(verified.Length);
			for (int i = 0; i < verified.Length; i++)
			{
				if (verified[i] != 0 && Get(verified[i]) != null)
				{
					result.Add(verified[i]);
				}
			}
			if (result.Count == 0)
			{
				ushort fallback = GetGoddessSkill(resolvedElem);
				if (fallback != 0) result.Add(fallback);
			}
			return result.ToArray();
		}

		/// <summary>
		/// Returns the verified Dragon Soul Skill ID for the given element (Earth=15222, Water=15225, Fire=25067, Wind=15166).
		/// </summary>
		public static ushort GetDragonSoulSkill(Affinity element)
		{
			Dictionary<ushort, SkillInfo> skills = _skills;
			if (skills == null || skills.Count == 0)
			{
				return 0;
			}
			ushort sid;
			switch (element)
			{
				case Affinity.Earth: sid = 15222; break; // 崩
				case Affinity.Water: sid = 15225; break; // 凝
				case Affinity.Fire:  sid = 25067; break; // 熾
				case Affinity.Wind:  sid = 15166; break; // 極
				default:             sid = 15222; break;
			}
			return (Get(sid) != null) ? sid : (ushort)0;
		}

		/// <summary>
		/// Returns the valid Skill.dat ID for the elemental Goddess Skill (Earth/Water/Fire/Wind),
		/// or 0 if no matching skill exists in SkillDatLoader.
		/// </summary>
		public static ushort GetGoddessSkill(Affinity element)
		{
			Dictionary<ushort, SkillInfo> skills = _skills;
			if (skills == null || skills.Count == 0)
			{
				return 0;
			}
			Affinity resolvedElem = (element == Affinity.Earth || element == Affinity.Water || element == Affinity.Fire || element == Affinity.Wind)
				? element
				: Affinity.Earth;

			ushort[] verified = GetVerifiedGoddessSkillIds(resolvedElem);
			for (int i = 0; i < verified.Length; i++)
			{
				if (verified[i] != 0 && Get(verified[i]) != null)
				{
					return verified[i];
				}
			}

			string[] keywords = GetGoddessSkillNameKeywords(resolvedElem);
			List<SkillInfo> sorted = GetSortedSkills(skills);
			// Pass 1: exact/keyword goddess skill name match (prefer matching element)
			ushort anyElemMatch = 0;
			for (int i = 0; i < sorted.Count; i++)
			{
				SkillInfo sk = sorted[i];
				if (sk == null || sk.SkillID == 0 || string.IsNullOrEmpty(sk.Name)) continue;
				for (int k = 0; k < keywords.Length; k++)
				{
					if (sk.Name.IndexOf(keywords[k], StringComparison.Ordinal) >= 0)
					{
						if (sk.GetAffinity() == resolvedElem)
						{
							return sk.SkillID;
						}
						if (anyElemMatch == 0)
						{
							anyElemMatch = sk.SkillID;
						}
						break;
					}
				}
			}
			if (anyElemMatch != 0 && Get(anyElemMatch) != null)
			{
				return anyElemMatch;
			}

			// Pass 2: high-tier skill from the element's skill tree that exists in Skill.dat
			SkillTreeEntry[] tree;
			if (_skillTrees != null && _skillTrees.TryGetValue(resolvedElem, out tree) && tree != null)
			{
				for (int i = tree.Length - 1; i >= 0; i--)
				{
					if (tree[i] != null && tree[i].SkillID != 0 && Get(tree[i].SkillID) != null)
					{
						return tree[i].SkillID;
					}
				}
			}

			// Pass 3: highest-power skill matching ElementRaw in Skill.dat
			SkillInfo best = null;
			for (int i = 0; i < sorted.Count; i++)
			{
				SkillInfo sk = sorted[i];
				if (sk == null || sk.SkillID == 0) continue;
				if (sk.GetAffinity() != resolvedElem) continue;
				if (best == null || sk.Power > best.Power)
				{
					best = sk;
				}
			}
			if (best != null) return best.SkillID;

			// Final fallback: first valid skill in Skill.dat
			return (sorted.Count > 0 && sorted[0] != null) ? sorted[0].SkillID : (ushort)0;
		}

		private static ushort[] GetVerifiedRebornJobSkillIds(RebornJob job)
		{
			switch (job)
			{
				case RebornJob.Killer:
					return new ushort[] { 15241 }; // 暗殺
				case RebornJob.Warrior:
					return new ushort[] { 15240 }; // 聖殿之盾
				case RebornJob.Knight:
					return new ushort[] { 15242 }; // 騎士精神
				case RebornJob.Wit:
					return new ushort[] { 15243, 15239 }; // 詛咒, 六體回魔
				case RebornJob.Priest:
					return new ushort[] { 15244, 11053 }; // 安息, 復活術
				case RebornJob.Seer:
					return new ushort[] { 15245 }; // 預言
				default:
					return new ushort[0];
			}
		}

		private static string[] GetRebornJobNameKeywords(RebornJob job)
		{
			switch (job)
			{
				case RebornJob.Killer:
					return new string[] { "暗殺", "咒殺", "瞬殺", "影襲", "殺手" };
				case RebornJob.Warrior:
					return new string[] { "狂暴", "戰意", "霸王", "無雙", "武士" };
				case RebornJob.Knight:
					return new string[] { "騎士精神", "聖殿之盾", "神聖守護", "騎士" };
				case RebornJob.Wit:
					return new string[] { "六體回魔", "元素爆發", "魔力增幅", "智者" };
				case RebornJob.Priest:
					return new string[] { "安息", "神聖祈禱", "聖光治癒", "復活術", "牧師" };
				case RebornJob.Seer:
					return new string[] { "預言", "天啟", "先知", "命運", "淨化" };
				default:
					return new string[0];
			}
		}

		private static string[] GetGoddessSkillNameKeywords(Affinity element)
		{
			switch (element)
			{
				case Affinity.Earth:
					return new string[] { "大地女神", "地之女神", "大地之怒", "泰坦", "蓋亞", "女神" };
				case Affinity.Water:
					return new string[] { "水之女神", "水女神", "海神", "波塞頓", "女神之淚", "女神" };
				case Affinity.Fire:
					return new string[] { "火之女神", "烈焰女神", "火鳳凰", "熾天使", "阿波羅", "女神" };
				case Affinity.Wind:
					return new string[] { "風之女神", "風女神", "風神", "颶風女神", "宙斯", "女神" };
				default:
					return new string[] { "女神" };
			}
		}

		private static List<SkillInfo> GetSortedSkills(Dictionary<ushort, SkillInfo> skills)
		{
			List<SkillInfo> list = new List<SkillInfo>(skills.Values);
			list.Sort(delegate(SkillInfo a, SkillInfo b)
			{
				if (a == null && b == null) return 0;
				if (a == null) return -1;
				if (b == null) return 1;
				return a.SkillID.CompareTo(b.SkillID);
			});
			return list;
		}

		private static ushort FindFallbackRebornJobSkill(RebornJob job, Dictionary<ushort, SkillInfo> skills)
		{
			List<SkillInfo> sorted = GetSortedSkills(skills);
			SkillInfo best = null;
			for (int i = 0; i < sorted.Count; i++)
			{
				SkillInfo sk = sorted[i];
				if (sk == null || sk.SkillID < 11000) continue;
				bool match = false;
				switch (job)
				{
					case RebornJob.Killer:
					case RebornJob.Warrior:
						match = (sk.EffectType == 1);
						break;
					case RebornJob.Knight:
						match = (sk.EffectType == 4 || sk.EffectType == 12);
						break;
					case RebornJob.Wit:
						match = (sk.EffectType == 2 || sk.EffectType == 6);
						break;
					case RebornJob.Priest:
						match = (sk.EffectType == 7 || sk.EffectType == 8);
						break;
					case RebornJob.Seer:
						match = (sk.EffectType == 3 || sk.EffectType == 5 || sk.EffectType == 13);
						break;
				}
				if (match && (best == null || sk.Power > best.Power))
				{
					best = sk;
				}
			}
			if (best != null) return best.SkillID;
			return (sorted.Count > 0 && sorted[0] != null) ? sorted[0].SkillID : (ushort)0;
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

		private static byte DecodeByte(byte raw)
		{
			return (byte)(((raw ^ 0xFD) - 4) & 0xFF);
		}

		private static ushort DecodeWord(byte[] data, int off)
		{
			if (data == null || off < 0 || off + 2 > data.Length) return 0;
			int v = (U16(data, off) ^ 0x6EA0) - 4;
			return (v <= 0 || v >= 0xFFFF) ? (ushort)0 : (ushort)v;
		}

		private static ushort U16(byte[] data, int off)
		{
			if (data == null || off < 0 || off + 2 > data.Length) return 0;
			return (ushort)(data[off] | (data[off + 1] << 8));
		}
	}
}
