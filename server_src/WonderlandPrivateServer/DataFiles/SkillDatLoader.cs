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
				case 12: return Affinity.Wind;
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
					ushort skillId = (ushort)(U16(data, off + 22) ^ 0x6EA4);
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
					info.Category = (byte)(data[off + 21] ^ 0xF9);
					info.SpCost = (ushort)(U16(data, off + 24) ^ 0x6EA4);
					info.ElementRaw = (byte)(data[off + 26] ^ 0xF9);
					info.RangeType = (ushort)(U16(data, off + 27) ^ 0x6EA4);
					info.EffectType = (byte)(data[off + 29] ^ 0xF9);
					info.TierSlot = (byte)(data[off + 30] ^ 0xF9);

					double pw = BitConverter.ToDouble(data, off + 32);
					double sc = BitConverter.ToDouble(data, off + 40);
					info.Power = (double.IsNaN(pw) || double.IsInfinity(pw)) ? 0.0 : pw;
					info.Scale = (double.IsNaN(sc) || double.IsInfinity(sc)) ? 0.0 : sc;

					info.LearnCost = (ushort)(U16(data, off + 49) ^ 0x6EA4);
					info.PrereqSkillId = (ushort)(U16(data, off + 54) ^ 0x6EA4);
					info.LearnedSlotIdx = (ushort)(U16(data, off + 97) ^ 0x6EA4);
					info.IsAllyTarget = ((byte)(data[off + 99] ^ 0xF9)) != 0;
					byte tc = (byte)(data[off + 109] ^ 0xF9);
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
					return new ushort[] { 15093, 12014, 11057 };
				case Affinity.Water:
					return new ushort[] { 15091, 15097, 11042 };
				case Affinity.Fire:
					return new ushort[] { 11016, 11174, 11072 };
				case Affinity.Wind:
					return new ushort[] { 11015, 30002, 11060 };
				default:
					return new ushort[] { 15093, 12014 };
			}
		}

		public static List<ushort> GetAutoUnlockSkillsForLevel(Affinity elem, int level, Func<ushort, bool> hasSkill)
		{
			List<ushort> result = new List<ushort>();
			if (hasSkill == null || level <= 1)
			{
				return result;
			}

			byte catTarget = 0;
			switch (elem)
			{
				case Affinity.Earth: catTarget = 1; break;
				case Affinity.Water: catTarget = 2; break;
				case Affinity.Fire: catTarget = 3; break;
				case Affinity.Wind: catTarget = 12; break;
				default: return result;
			}

			int maxCost = level * 4;
			foreach (SkillInfo sk in _skills.Values)
			{
				if (sk.Category != catTarget || sk.LearnedSlotIdx == 0)
				{
					continue;
				}
				if (sk.EffectType != 1 && sk.EffectType != 2 && sk.EffectType != 12 &&
					sk.EffectType != 14 && sk.EffectType != 15 && sk.EffectType != 19)
				{
					continue;
				}
				if (sk.LearnCost == 0 || sk.LearnCost > maxCost)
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

		private static ushort U16(byte[] data, int off)
		{
			return (ushort)(data[off] | (data[off + 1] << 8));
		}
	}
}
