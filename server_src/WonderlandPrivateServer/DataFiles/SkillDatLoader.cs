using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Game;

namespace DataFiles
{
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
		public byte TargetCount;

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
	}

	public static class SkillDatLoader
	{
		private const int RecordBytes = 148;
		private static Dictionary<ushort, SkillInfo> _skills = new Dictionary<ushort, SkillInfo>();

		public static bool Loaded { get; private set; }

		public static int Count
		{
			get { return _skills.Count; }
		}

		public static bool Load(string filePath)
		{
			Dictionary<ushort, SkillInfo> dict = new Dictionary<ushort, SkillInfo>();
			try
			{
				if (!File.Exists(filePath))
				{
					return false;
				}
				byte[] data = File.ReadAllBytes(filePath);
				if (data.Length < RecordBytes * 2 || data.Length % RecordBytes != 0)
				{
					return false;
				}

				Encoding big5 = Encoding.GetEncoding(950);
				for (int off = RecordBytes; off < data.Length; off += RecordBytes)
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
					string name = big5.GetString(nb, 0, nlen).TrimEnd('\0');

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
					byte tc = DecodeByte(data[off + 109]);
					info.TargetCount = (tc == 0) ? (byte)1 : tc;

					if (!dict.ContainsKey(skillId))
					{
						dict[skillId] = info;
					}
				}
			}
			catch
			{
				return false;
			}

			_skills = dict;
			Loaded = true;
			return true;
		}

		public static SkillInfo Get(ushort skillId)
		{
			SkillInfo info;
			return _skills.TryGetValue(skillId, out info) ? info : null;
		}

		public static ICollection<SkillInfo> GetAll()
		{
			return _skills.Values;
		}

		public static ushort GetLearnedSlotIdx(ushort skillId)
		{
			SkillInfo info;
			return _skills.TryGetValue(skillId, out info) ? info.LearnedSlotIdx : (ushort)0;
		}

		public static ushort[] GetStarterSkills(Affinity elem)
		{
			switch (elem)
			{
				case Affinity.Earth:
					return new ushort[] { 15085, 12006, 11057 };
				case Affinity.Water:
					return new ushort[] { 15091, 15097, 11042 };
				case Affinity.Fire:
					return new ushort[] { 11016, 11166, 11072 };
				case Affinity.Wind:
					return new ushort[] { 11007, 30002, 11052 };
				default:
					return new ushort[] { 15085, 12006 };
			}
		}

		public static List<ushort> GetAutoUnlockSkillsForLevel(Affinity elem, int level, Func<ushort, bool> hasSkill)
		{
			List<ushort> result = new List<ushort>();
			if (hasSkill == null || level <= 1)
			{
				return result;
			}

			byte elemTarget = 0;
			switch (elem)
			{
				case Affinity.Earth: elemTarget = 1; break;
				case Affinity.Water: elemTarget = 2; break;
				case Affinity.Fire: elemTarget = 3; break;
				case Affinity.Wind: elemTarget = 4; break;
				default: return result;
			}

			int maxTier = Math.Min(6, 1 + (level / 5));
			int maxCost = level * 2;
			foreach (SkillInfo sk in _skills.Values)
			{
				if (sk.ElementRaw != elemTarget || sk.Category != elemTarget || sk.LearnedSlotIdx == 0)
				{
					continue;
				}
				if (sk.EffectType != 1 && sk.EffectType != 2 && sk.EffectType != 6 &&
					sk.EffectType != 7 && sk.EffectType != 19)
				{
					continue;
				}
				if (sk.TierSlot < 1 || sk.TierSlot > maxTier)
				{
					continue;
				}
				if (sk.LearnCost == 0 || sk.LearnCost > maxCost || sk.SpCost > 60)
				{
					continue;
				}
				if (hasSkill(sk.SkillID))
				{
					continue;
				}
				if (sk.PrereqSkillId != 0 && !hasSkill(sk.PrereqSkillId))
				{
					continue;
				}
				result.Add(sk.SkillID);
			}
			return result;
		}

		private static byte DecodeByte(byte raw)
		{
			return (byte)(((raw ^ 0xFD) - 4) & 0xFF);
		}

		private static ushort DecodeWord(byte[] data, int off)
		{
			int v = (U16(data, off) ^ 0x6EA0) - 4;
			return (v <= 0 || v >= 0xFFFF) ? (ushort)0 : (ushort)v;
		}

		private static ushort U16(byte[] data, int off)
		{
			return (ushort)(data[off] | (data[off + 1] << 8));
		}
	}
}
