using System;

namespace Game
{
	public sealed class PetData
	{
		public const byte DefaultDeathAmityPenalty = 1;
		public const byte RebornMinLevel = 100;
		public const ushort RebornBonusSkillPoints = 50;
		public const ushort RebornBaseStatBonus = 5;
		public const byte DefaultMaxSkillLevel = 10;
		public const byte MaxRebornJob = 7;

		public byte Slot;
		public ushort NpcID;
		public string Name;
		public byte Level;
		public long TotalExp;
		public int CurHP;
		public int CurSP;
		public ushort Str;
		public ushort Con;
		public ushort Int;
		public ushort Wis;
		public ushort Agi;
		public Affinity Element;
		public byte Amity;
		public bool Reborn;
		public byte Job;
		public byte Potential;
		public ushort SkillPoints;
		public ushort[] SkillIDs = new ushort[3];
		public byte[] SkillLvs = new byte[3] { 1, 1, 1 };
		public uint[] SkillExps = new uint[3] { 0, 0, 0 };
		public bool IsActive;
		public ushort[] EquipIds = new ushort[6];
		public byte[] EquipDamages = new byte[6];
		public int EquipMaxHP;
		public int EquipMaxSP;
		public int EquipAtk;
		public int EquipDef;
		public int EquipMatk;
		public int EquipMdef;
		public int EquipSpd;

		public PetData()
		{
			Level = 1;
			Amity = 60;
			Name = "";
		}

		public bool IsDead
		{
			get { return CurHP <= 0; }
		}

		private int ApplyRebornBonus(int baseVal)
		{
			if (!Reborn) return baseVal;
			return baseVal + (baseVal / 5);
		}

		private static void AddStatClamped(ref ushort stat, int delta)
		{
			if (delta <= 0) return;
			int next = (int)stat + delta;
			stat = (next > ushort.MaxValue) ? ushort.MaxValue : (ushort)next;
		}

		public int RawHP
		{
			get { return ApplyRebornBonus(Math.Max(20, Con * 12 + Level * 18 + 30)); }
		}

		public int RawSP
		{
			get { return ApplyRebornBonus(Math.Max(10, Wis * 6 + Level * 8 + 20)); }
		}

		public int RawAtk
		{
			get { return ApplyRebornBonus(Math.Max(5, Str * 2 + Level * 2 + 5)); }
		}

		public int RawDef
		{
			get { return ApplyRebornBonus(Math.Max(3, Con * 2 + Level + 3)); }
		}

		public int RawMatk
		{
			get { return ApplyRebornBonus(Math.Max(5, Int * 2 + Level * 2 + 5)); }
		}

		public int RawMdef
		{
			get { return ApplyRebornBonus(Math.Max(3, Wis * 2 + Level + 3)); }
		}

		public int RawSpd
		{
			get { return ApplyRebornBonus(Math.Max(2, Agi * 2 + Level + 2)); }
		}

		public int FullHP
		{
			get { return Math.Max(20, RawHP + EquipMaxHP); }
		}

		public int FullSP
		{
			get { return Math.Max(10, RawSP + EquipMaxSP); }
		}

		public int FullAtk
		{
			get { return Math.Max(5, RawAtk + EquipAtk); }
		}

		public int FullDef
		{
			get { return Math.Max(3, RawDef + EquipDef); }
		}

		public int FullMatk
		{
			get { return Math.Max(5, RawMatk + EquipMatk); }
		}

		public int FullMdef
		{
			get { return Math.Max(3, RawMdef + EquipMdef); }
		}

		public int FullSpd
		{
			get { return Math.Max(2, RawSpd + EquipSpd); }
		}

		public byte ApplyDeathPenalty(byte amityLoss = DefaultDeathAmityPenalty)
		{
			CurHP = 0;
			byte before = Amity;
			int next = (int)Amity - (int)amityLoss;
			Amity = (next < 0) ? (byte)0 : (byte)next;
			return (byte)(before - Amity);
		}

		public bool Revive(int hpRestore = 0, int spRestore = 0)
		{
			int addHp = (hpRestore > 0) ? hpRestore : Math.Max(1, FullHP / 4);
			int baseHp = (CurHP < 0) ? 0 : CurHP;
			long sumHp = (long)baseHp + (long)addHp;
			CurHP = (sumHp > FullHP) ? FullHP : (int)sumHp;
			if (CurHP <= 0) CurHP = 1;

			if (spRestore > 0)
			{
				int baseSp = (CurSP < 0) ? 0 : CurSP;
				long sumSp = (long)baseSp + (long)spRestore;
				CurSP = (sumSp > FullSP) ? FullSP : (int)sumSp;
			}
			else
			{
				if (CurSP < 0) CurSP = 0;
				if (CurSP > FullSP) CurSP = FullSP;
			}
			return CurHP > 0;
		}

		public void FullRestore()
		{
			CurHP = FullHP;
			CurSP = FullSP;
		}

		public bool CanReborn()
		{
			return !Reborn && Level >= RebornMinLevel;
		}

		public bool PerformReborn(byte targetJob)
		{
			if (Reborn || Level < RebornMinLevel || targetJob > MaxRebornJob)
			{
				return false;
			}

			int extraLv = (int)Level - (int)RebornMinLevel;
			int bonusSp = (int)RebornBonusSkillPoints + (extraLv / 2);
			int nextSp = (int)SkillPoints + bonusSp;
			SkillPoints = (nextSp > ushort.MaxValue) ? ushort.MaxValue : (ushort)nextSp;

			AddStatClamped(ref Str, RebornBaseStatBonus);
			AddStatClamped(ref Con, RebornBaseStatBonus);
			AddStatClamped(ref Int, RebornBaseStatBonus);
			AddStatClamped(ref Wis, RebornBaseStatBonus);
			AddStatClamped(ref Agi, RebornBaseStatBonus);

			Reborn = true;
			Job = targetJob;
			Level = 1;
			TotalExp = 0L;
			CurHP = FullHP;
			CurSP = FullSP;
			return true;
		}

		public bool AddSkillExp(
			ushort skillId,
			uint gain,
			Func<byte, uint> cumulativeExpForLevel,
			Func<ushort, byte> maxLevelResolver,
			out byte newLevel,
			out uint newExp,
			out bool leveledUp)
		{
			newLevel = 0;
			newExp = 0u;
			leveledUp = false;

			if (skillId == 0 || gain == 0u || SkillIDs == null)
			{
				return false;
			}

			int idx = -1;
			for (int i = 0; i < SkillIDs.Length; i++)
			{
				if (SkillIDs[i] == skillId)
				{
					idx = i;
					break;
				}
			}
			if (idx < 0)
			{
				return false;
			}

			if (SkillLvs == null || SkillLvs.Length <= idx)
			{
				byte[] nextLvs = new byte[Math.Max(3, idx + 1)];
				for (int i = 0; i < nextLvs.Length; i++)
				{
					nextLvs[i] = (SkillLvs != null && i < SkillLvs.Length && SkillLvs[i] > 0) ? SkillLvs[i] : (byte)1;
				}
				SkillLvs = nextLvs;
			}
			if (SkillExps == null || SkillExps.Length <= idx)
			{
				uint[] nextExps = new uint[Math.Max(3, idx + 1)];
				if (SkillExps != null)
				{
					for (int i = 0; i < SkillExps.Length && i < nextExps.Length; i++)
					{
						nextExps[i] = SkillExps[i];
					}
				}
				SkillExps = nextExps;
			}

			byte maxLv = (maxLevelResolver != null) ? maxLevelResolver(skillId) : DefaultMaxSkillLevel;
			if (maxLv == 0)
			{
				maxLv = DefaultMaxSkillLevel;
			}

			byte oldLv = (SkillLvs[idx] == 0) ? (byte)1 : SkillLvs[idx];
			uint exp = SkillExps[idx];

			if (oldLv >= maxLv)
			{
				SkillLvs[idx] = maxLv;
				if (cumulativeExpForLevel != null)
				{
					uint capAtMax = cumulativeExpForLevel(maxLv);
					if (exp > capAtMax) exp = capAtMax;
					SkillExps[idx] = exp;
				}
				newLevel = maxLv;
				newExp = exp;
				return false;
			}

			byte curLv = oldLv;
			uint baseFloor = (cumulativeExpForLevel != null) ? cumulativeExpForLevel(curLv) : 0u;
			if (exp < baseFloor)
			{
				exp = baseFloor;
			}

			ulong sumExp = (ulong)exp + (ulong)gain;
			exp = (sumExp > (ulong)uint.MaxValue) ? uint.MaxValue : (uint)sumExp;

			while (curLv < maxLv)
			{
				uint nextReq = (cumulativeExpForLevel != null)
					? cumulativeExpForLevel((byte)(curLv + 1))
					: (uint)((ulong)curLv * 100UL);
				if (nextReq == 0u || exp < nextReq)
				{
					break;
				}
				curLv++;
			}

			if (curLv >= maxLv)
			{
				curLv = maxLv;
				if (cumulativeExpForLevel != null)
				{
					uint capExp = cumulativeExpForLevel(maxLv);
					if (exp > capExp) exp = capExp;
				}
			}

			SkillLvs[idx] = curLv;
			SkillExps[idx] = exp;
			newLevel = curLv;
			newExp = exp;
			leveledUp = (curLv > oldLv);
			return true;
		}

		public string SerializeEquips()
		{
			System.Text.StringBuilder sb = new System.Text.StringBuilder();
			for (int i = 0; i < 6; i++)
			{
				if (EquipIds != null && EquipIds[i] > 0)
				{
					if (sb.Length > 0) sb.Append(',');
					byte dmg = (EquipDamages != null && i < EquipDamages.Length) ? EquipDamages[i] : (byte)0;
					sb.AppendFormat("{0}:{1}:{2}", i + 1, EquipIds[i], dmg);
				}
			}
			return sb.ToString();
		}

		public void DeserializeEquips(string raw)
		{
			EquipIds = new ushort[6];
			EquipDamages = new byte[6];
			if (string.IsNullOrEmpty(raw)) return;
			string[] parts = raw.Split(',');
			for (int i = 0; i < parts.Length; i++)
			{
				string[] cols = parts[i].Split(':');
				if (cols.Length < 2) continue;
				byte slot;
				ushort iid;
				byte dmg = 0;
				if (!byte.TryParse(cols[0], out slot) || slot < 1 || slot > 6) continue;
				if (!ushort.TryParse(cols[1], out iid) || iid == 0) continue;
				if (cols.Length >= 3) byte.TryParse(cols[2], out dmg);
				EquipIds[slot - 1] = iid;
				EquipDamages[slot - 1] = dmg;
			}
		}

		public string SerializeSkills()
		{
			System.Text.StringBuilder sb = new System.Text.StringBuilder();
			for (int i = 0; i < 3; i++)
			{
				ushort sid = (SkillIDs != null && i < SkillIDs.Length) ? SkillIDs[i] : (ushort)0;
				byte lv = (SkillLvs != null && i < SkillLvs.Length) ? SkillLvs[i] : (byte)1;
				uint exp = (SkillExps != null && i < SkillExps.Length) ? SkillExps[i] : 0u;
				if (sid > 0)
				{
					if (sb.Length > 0) sb.Append(',');
					sb.AppendFormat("{0}:{1}:{2}:{3}", i, sid, lv, exp);
				}
			}
			return sb.ToString();
		}

		public void DeserializeSkills(string raw)
		{
			SkillIDs = new ushort[3];
			SkillLvs = new byte[3] { 1, 1, 1 };
			SkillExps = new uint[3] { 0, 0, 0 };
			if (string.IsNullOrEmpty(raw)) return;
			string[] parts = raw.Split(',');
			for (int i = 0; i < parts.Length; i++)
			{
				string[] cols = parts[i].Split(':');
				if (cols.Length < 2) continue;
				int idx;
				ushort sid;
				byte lv = 1;
				uint exp = 0u;
				if (!int.TryParse(cols[0], out idx) || idx < 0 || idx >= 3) continue;
				if (!ushort.TryParse(cols[1], out sid) || sid == 0) continue;
				if (cols.Length >= 3) byte.TryParse(cols[2], out lv);
				if (cols.Length >= 4) uint.TryParse(cols[3], out exp);
				if (lv == 0) lv = 1;
				SkillIDs[idx] = sid;
				SkillLvs[idx] = lv;
				SkillExps[idx] = exp;
			}
		}

		public static long ExpForSingleLevel(int lv, bool reborn)
		{
			if (lv < 1) return 0L;
			if (!reborn)
			{
				return (long)Math.Round(Math.Pow(lv, 3.1) + 5.0);
			}
			if (lv <= 150)
			{
				return (long)Math.Round(Math.Pow(lv, 3.3) + 50.0);
			}
			return (long)Math.Round(Math.Pow(lv, 3.3)) + (long)Math.Round(Math.Pow(lv - 150, 4.9));
		}

		public static long ExpForLevel(int lv, bool reborn)
		{
			if (lv <= 1) return 0L;
			long total = 0L;
			for (int i = 1; i <= lv; i++)
			{
				total += ExpForSingleLevel(i, reborn);
			}
			return total;
		}

		public static long ExpForLevel(int lv)
		{
			return ExpForLevel(lv, false);
		}

		public void SyncExpFloor()
		{
			if (Level > 1)
			{
				long floor = ExpForLevel(Level, Reborn);
				if (TotalExp < floor)
				{
					TotalExp = floor;
				}
			}
		}

		public bool GainExp(long amount)
		{
			SyncExpFloor();
			if (amount > 0)
			{
				TotalExp += amount;
			}
			bool leveled = false;
			int conStep = Reborn ? 2 : 1;
			int primaryStep = Reborn ? 3 : 2;
			while (Level < 199 && TotalExp >= ExpForLevel(Level + 1, Reborn))
			{
				Level++;
				leveled = true;
				AddStatClamped(ref Con, conStep);
				switch (Level % 4)
				{
					case 0:
						AddStatClamped(ref Str, primaryStep);
						AddStatClamped(ref Agi, 1);
						break;
					case 1:
						AddStatClamped(ref Int, primaryStep);
						AddStatClamped(ref Wis, 1);
						break;
					case 2:
						AddStatClamped(ref Str, 1);
						AddStatClamped(ref Agi, primaryStep);
						break;
					default:
						AddStatClamped(ref Int, 1);
						AddStatClamped(ref Wis, primaryStep);
						break;
				}
				CurHP = FullHP;
				CurSP = FullSP;
			}
			if (CurHP > FullHP) CurHP = FullHP;
			if (CurSP > FullSP) CurSP = FullSP;
			return leveled;
		}
	}
}
