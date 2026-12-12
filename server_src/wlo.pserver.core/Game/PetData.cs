using System;

namespace Game
{
	public sealed class PetData
	{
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

		public int RawHP
		{
			get { return Math.Max(20, Con * 12 + Level * 18 + 30); }
		}

		public int RawSP
		{
			get { return Math.Max(10, Wis * 6 + Level * 8 + 20); }
		}

		public int RawAtk
		{
			get { return Math.Max(5, Str * 2 + Level * 2 + 5); }
		}

		public int RawDef
		{
			get { return Math.Max(3, Con * 2 + Level + 3); }
		}

		public int RawMatk
		{
			get { return Math.Max(5, Int * 2 + Level * 2 + 5); }
		}

		public int RawMdef
		{
			get { return Math.Max(3, Wis * 2 + Level + 3); }
		}

		public int RawSpd
		{
			get { return Math.Max(2, Agi * 2 + Level + 2); }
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

		public static long ExpForLevel(int lv)
		{
			if (lv <= 1) return 0;
			long n = lv - 1;
			return n * n * 40L + n * 60L;
		}

		public bool GainExp(long amount)
		{
			if (amount > 0)
			{
				TotalExp += amount;
			}
			bool leveled = false;
			while (Level < 199 && TotalExp >= ExpForLevel(Level + 1))
			{
				Level++;
				leveled = true;
				Con++;
				switch (Level % 4)
				{
					case 0:
						Str += 2;
						Agi++;
						break;
					case 1:
						Int += 2;
						Wis++;
						break;
					case 2:
						Str++;
						Agi += 2;
						break;
					default:
						Int++;
						Wis += 2;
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
