using System;
using System.Collections.Generic;
using System.Linq;
using DataFiles;
using Network;
using RCLibrary.Core.Networking;

namespace Game.Code
{
	public class EquipManager
	{
		private readonly object m_Lock = new object();

		private PhxItemDat _ItemManager;

		private Equip[] equippedItems;

		private byte head;

		private int m_currexp;

		private int m_curhp;

		private int m_cursp;

		private int gold;

		private int m_skillpoint;

		private int m_potential;

		private long m_totalexp = 0L;

		private BodyStyle body;

		private Affinity element;

		private RebornJob job;

		private bool m_reborn;

		protected int SaddleMaxHP;
		protected int SaddleAtk;
		protected int SaddleDef;
		protected int SaddleMatk;
		protected int SaddleMdef;
		protected int SaddleSpd;
		public bool HasComfortSaddle;

		protected void SetSaddleBonuses(int hp, int atk, int def, int matk, int mdef, int spd, bool comfort)
		{
			lock (m_Lock)
			{
				SaddleMaxHP = hp;
				SaddleAtk = atk;
				SaddleDef = def;
				SaddleMatk = matk;
				SaddleMdef = mdef;
				SaddleSpd = spd;
				HasComfortSaddle = comfort;
			}
		}

		private Action<IPacket> Send;

		public Func<byte, Item> onWearEquip;

		public Func<Item, byte, bool, bool> onEquip_Remove;

		protected ushort baseStr;

		protected ushort baseInt;

		protected ushort baseWis;

		protected ushort baseCon;

		protected ushort baseAgi;

		public Equip this[byte index]
		{
			get
			{
				lock (m_Lock)
				{
					return equippedItems[index - 1];
				}
			}
		}

		public ushort SkillPoints
		{
			get
			{
				lock (m_Lock)
				{
					return (ushort)m_skillpoint;
				}
			}
			set
			{
				lock (m_Lock)
				{
					m_skillpoint = value;
				}
			}
		}

		public long TotalExp
		{
			get
			{
				lock (m_Lock)
				{
					return m_totalexp;
				}
			}
			set
			{
				lock (m_Lock)
				{
					m_totalexp = (value < 0L) ? 0L : value;
				}
			}
		}

		public bool Reborn
		{
			get
			{
				lock (m_Lock)
				{
					return m_reborn || Job != RebornJob.none;
				}
			}
			set
			{
				lock (m_Lock)
				{
					m_reborn = value;
				}
			}
		}

		public uint Gold
		{
			get
			{
				lock (m_Lock)
				{
					return (uint)gold;
				}
			}
		}

		public virtual byte Level
		{
			get
			{
				lock (m_Lock)
				{
					byte reb = BitConverter.GetBytes(Reborn)[0];
					int i = 1;
					long num = (m_totalexp > 6L) ? (m_totalexp - 6L) : 0L;
					while (i < 199)
					{
						int req = CalcMaxExp(reb, i);
						if (req <= 0 || num < (long)req)
						{
							break;
						}
						num -= req;
						i++;
					}
					return (byte)i;
				}
			}
		}

		public virtual int CurHP
		{
			get
			{
				lock (m_Lock)
				{
					return m_curhp;
				}
			}
			set
			{
				lock (m_Lock)
				{
					m_curhp = value;
				}
			}
		}

		public virtual int CurSP
		{
			get
			{
				lock (m_Lock)
				{
					return m_cursp;
				}
			}
			set
			{
				lock (m_Lock)
				{
					m_cursp = value;
				}
			}
		}

		private static ushort ClampToUShort(double value)
		{
			if (double.IsNaN(value) || double.IsInfinity(value) || value <= 0.0)
			{
				return 0;
			}
			if (value >= (double)ushort.MaxValue)
			{
				return ushort.MaxValue;
			}
			return (ushort)Math.Round(value);
		}

		private static uint ClampToUInt(double value, uint minVal, uint maxVal)
		{
			if (double.IsNaN(value) || double.IsInfinity(value) || value <= (double)minVal)
			{
				return minVal;
			}
			if (value >= (double)maxVal)
			{
				return maxVal;
			}
			return (uint)Math.Round(value);
		}

		private static int ClampSum(long sum, int minVal)
		{
			if (sum < (long)minVal)
			{
				return minVal;
			}
			if (sum > (long)int.MaxValue)
			{
				return int.MaxValue;
			}
			return (int)sum;
		}

		public static double GetJobAtkMultiplier(RebornJob job)
		{
			switch (job)
			{
				case RebornJob.Killer: return 1.10;
				case RebornJob.Warrior: return 1.05;
				default: return 1.0;
			}
		}

		public static double GetJobDefMultiplier(RebornJob job)
		{
			switch (job)
			{
				case RebornJob.Warrior: return 1.10;
				case RebornJob.Knight: return 1.05;
				default: return 1.0;
			}
		}

		public static double GetJobMatkMultiplier(RebornJob job)
		{
			switch (job)
			{
				case RebornJob.Wit: return 1.10;
				default: return 1.0;
			}
		}

		public static double GetJobMdefMultiplier(RebornJob job)
		{
			switch (job)
			{
				case RebornJob.Priest: return 1.10;
				case RebornJob.Seer: return 1.05;
				default: return 1.0;
			}
		}

		public static double GetJobSpdMultiplier(RebornJob job)
		{
			switch (job)
			{
				case RebornJob.Knight:
				case RebornJob.Seer:
					return 1.10;
				default: return 1.0;
			}
		}

		public static double GetJobMaxHpMultiplier(RebornJob job)
		{
			switch (job)
			{
				case RebornJob.Knight: return 1.08;
				case RebornJob.Warrior: return 1.05;
				default: return 1.0;
			}
		}

		public static double GetJobMaxSpMultiplier(RebornJob job)
		{
			switch (job)
			{
				case RebornJob.Priest: return 1.10;
				case RebornJob.Wit:
				case RebornJob.Seer:
					return 1.05;
				default: return 1.0;
			}
		}

		private uint MaxHp
		{
			get
			{
				lock (m_Lock)
				{
					double raw = Math.Pow((int)Level, 0.35) * (double)(int)Con * 2.0 + (double)(int)Level + (double)(Con * 2) + 180.0;
					raw *= GetJobMaxHpMultiplier(Job);
					return ClampToUInt(raw, 1u, 1000000000u);
				}
			}
		}

		private ushort MaxSp
		{
			get
			{
				lock (m_Lock)
				{
					double raw = Math.Pow((int)Level, 0.3) * (double)(int)Wis * 3.2 + (double)(int)Level + (double)(Wis * 2) + 94.0;
					raw *= GetJobMaxSpMultiplier(Job);
					return ClampToUShort(raw);
				}
			}
		}

		protected void SyncCurExpFromTotalExp()
		{
			lock (m_Lock)
			{
				byte reb = BitConverter.GetBytes(Reborn)[0];
				int i = 1;
				long num = (m_totalexp > 6L) ? (m_totalexp - 6L) : 0L;
				while (i < 199)
				{
					int req = CalcMaxExp(reb, i);
					if (req <= 0 || num < (long)req)
					{
						break;
					}
					num -= req;
					i++;
				}
				if (i >= 199)
				{
					m_currexp = 0;
				}
				else if (num > int.MaxValue)
				{
					m_currexp = int.MaxValue;
				}
				else
				{
					m_currexp = (int)num;
				}
			}
		}

		public int CurExp
		{
			get
			{
				lock (m_Lock)
				{
					return m_currexp;
				}
			}
			set
			{
				lock (m_Lock)
				{
					long num = value;
					while (num > 0)
					{
						byte curLv = Level;
						if (curLv >= 199)
						{
							m_currexp = 0;
							break;
						}
						int num2 = CalcMaxExp(BitConverter.GetBytes(Reborn)[0], curLv);
						if (num2 <= 0)
						{
							break;
						}
						if (m_currexp < 0)
						{
							m_currexp = 0;
						}
						int num3 = num2 - m_currexp;
						if (num3 <= 0)
						{
							m_currexp = 0;
							num3 = num2;
						}
						if (m_currexp + num >= num2)
						{
							int nextSp = (int)SkillPoints + 5;
							SkillPoints = (nextSp > ushort.MaxValue) ? ushort.MaxValue : (ushort)nextSp;
							m_currexp = 0;
							TotalExp += num3;
							num -= num3;
							Send8_1(true);
						}
						else
						{
							TotalExp += num;
							m_currexp += (int)num;
							num = 0;
							SendExp();
						}
					}
				}
			}
		}

		public ushort Potential
		{
			get
			{
				lock (m_Lock)
				{
					return (ushort)m_potential;
				}
			}
			set
			{
				lock (m_Lock)
				{
					m_potential = value;
				}
			}
		}

		public byte Head
		{
			get
			{
				lock (m_Lock)
				{
					return head;
				}
			}
			set
			{
				lock (m_Lock)
				{
					head = value;
				}
			}
		}

		public BodyStyle Body
		{
			get
			{
				lock (m_Lock)
				{
					return body;
				}
			}
			set
			{
				lock (m_Lock)
				{
					body = value;
				}
			}
		}

		public Affinity Element
		{
			get
			{
				lock (m_Lock)
				{
					return element;
				}
			}
			set
			{
				lock (m_Lock)
				{
					element = value;
				}
			}
		}

		public RebornJob Job
		{
			get
			{
				lock (m_Lock)
				{
					return job;
				}
			}
			set
			{
				lock (m_Lock)
				{
					job = value;
				}
			}
		}

		public ushort Str
		{
			get
			{
				lock (m_Lock)
				{
					int num = 0;
					if (body == BodyStyle.Big_Female && Head == 0)
					{
						num = 1;
					}
					else if (body == BodyStyle.Big_Female && Head == 1)
					{
						num = 2;
					}
					else if (body == BodyStyle.Big_Male && Head == 3)
					{
						num = 1;
					}
					else if (body == BodyStyle.Big_Male && Head == 0)
					{
						num = 1;
					}
					else if (body == BodyStyle.Big_Male && Head == 1)
					{
						num = 2;
					}
					return (ushort)(baseStr + Level * num);
				}
			}
			set
			{
				lock (m_Lock)
				{
					int num = 0;
					if (body == BodyStyle.Big_Female && Head == 0)
					{
						num = 1;
					}
					else if (body == BodyStyle.Big_Female && Head == 1)
					{
						num = 2;
					}
					else if (body == BodyStyle.Big_Male && Head == 3)
					{
						num = 1;
					}
					else if (body == BodyStyle.Big_Male && Head == 0)
					{
						num = 1;
					}
					else if (body == BodyStyle.Big_Male && Head == 1)
					{
						num = 2;
					}
					int diff = value - Level * num;
					baseStr = (ushort)(diff < 0 ? 0 : diff);
				}
			}
		}

		public ushort Int
		{
			get
			{
				lock (m_Lock)
				{
					int num = 0;
					if (body == BodyStyle.Big_Female && Head == 2)
					{
						num = 3;
					}
					else if (body == BodyStyle.Big_Female && Head == 7)
					{
						num = 1;
					}
					else if (body == BodyStyle.Big_Female && Head == 4)
					{
						num = 1;
					}
					else if (body == BodyStyle.Big_Male && Head == 3)
					{
						num = 1;
					}
					else if (body == BodyStyle.Small_Female && Head == 1)
					{
						num = 1;
					}
					else if (body == BodyStyle.Small_Female && Head == 0)
					{
						num = 1;
					}
					else if (body == BodyStyle.Big_Female && Head == 6)
					{
						num = 2;
					}
					else if (body == BodyStyle.Small_Male && Head == 0)
					{
						num = 2;
					}
					else if (body == BodyStyle.Big_Female && Head == 5)
					{
						num = 2;
					}
					return (ushort)(baseInt + Level * num);
				}
			}
			set
			{
				lock (m_Lock)
				{
					int num = 0;
					if (body == BodyStyle.Big_Female && Head == 2)
					{
						num = 3;
					}
					else if (body == BodyStyle.Big_Female && Head == 7)
					{
						num = 1;
					}
					else if (body == BodyStyle.Big_Female && Head == 4)
					{
						num = 1;
					}
					else if (body == BodyStyle.Big_Male && Head == 3)
					{
						num = 1;
					}
					else if (body == BodyStyle.Small_Female && Head == 1)
					{
						num = 1;
					}
					else if (body == BodyStyle.Small_Female && Head == 0)
					{
						num = 1;
					}
					else if (body == BodyStyle.Big_Female && Head == 6)
					{
						num = 2;
					}
					else if (body == BodyStyle.Small_Male && Head == 0)
					{
						num = 2;
					}
					else if (body == BodyStyle.Big_Female && Head == 5)
					{
						num = 2;
					}
					int diff = value - Level * num;
					baseInt = (ushort)(diff < 0 ? 0 : diff);
				}
			}
		}

		public ushort Wis
		{
			get
			{
				lock (m_Lock)
				{
					int num = 0;
					if (body == BodyStyle.Big_Female && Head == 7)
					{
						num = 1;
					}
					else if (body == BodyStyle.Big_Female && Head == 4)
					{
						num = 2;
					}
					else if (body == BodyStyle.Big_Male && Head == 2)
					{
						num = 2;
					}
					else if (body == BodyStyle.Small_Female && Head == 0)
					{
						num = 1;
					}
					else if (body == BodyStyle.Big_Female && Head == 5)
					{
						num = 1;
					}
					return (ushort)(baseWis + Level * num);
				}
			}
			set
			{
				lock (m_Lock)
				{
					int num = 0;
					if (body == BodyStyle.Big_Female && Head == 7)
					{
						num = 1;
					}
					else if (body == BodyStyle.Big_Female && Head == 4)
					{
						num = 2;
					}
					else if (body == BodyStyle.Big_Male && Head == 2)
					{
						num = 2;
					}
					else if (body == BodyStyle.Small_Female && Head == 0)
					{
						num = 1;
					}
					else if (body == BodyStyle.Big_Female && Head == 5)
					{
						num = 1;
					}
					int diff = value - Level * num;
					baseWis = (ushort)(diff < 0 ? 0 : diff);
				}
			}
		}

		public ushort Con
		{
			get
			{
				lock (m_Lock)
				{
					int num = 0;
					if (body == BodyStyle.Big_Female && Head == 0)
					{
						num = 2;
					}
					else if (body == BodyStyle.Big_Male && Head == 0)
					{
						num = 2;
					}
					else if (body == BodyStyle.Big_Male && Head == 3)
					{
						num = 1;
					}
					else if (body == BodyStyle.Big_Male && Head == 1)
					{
						num = 1;
					}
					return (ushort)(baseCon + Level * num);
				}
			}
			set
			{
				lock (m_Lock)
				{
					int num = 0;
					if (body == BodyStyle.Big_Female && Head == 0)
					{
						num = 2;
					}
					else if (body == BodyStyle.Big_Male && Head == 0)
					{
						num = 2;
					}
					else if (body == BodyStyle.Big_Male && Head == 3)
					{
						num = 1;
					}
					else if (body == BodyStyle.Big_Male && Head == 1)
					{
						num = 1;
					}
					int diff = value - Level * num;
					baseCon = (ushort)(diff < 0 ? 0 : diff);
				}
			}
		}

		public ushort Agi
		{
			get
			{
				lock (m_Lock)
				{
					int num = 0;
					if (body == BodyStyle.Big_Female && Head == 7)
					{
						num = 1;
					}
					else if (body == BodyStyle.Big_Female && Head == 1)
					{
						num = 1;
					}
					else if (body == BodyStyle.Small_Female && Head == 1)
					{
						num = 2;
					}
					else if (body == BodyStyle.Small_Female && Head == 0)
					{
						num = 1;
					}
					else if (body == BodyStyle.Big_Female && Head == 6)
					{
						num = 1;
					}
					else if (body == BodyStyle.Small_Male && Head == 0)
					{
						num = 1;
					}
					else if (body == BodyStyle.Big_Male && Head == 2)
					{
						num = 1;
					}
					return (ushort)(baseAgi + Level * num);
				}
			}
			set
			{
				lock (m_Lock)
				{
					int num = 0;
					if (body == BodyStyle.Big_Female && Head == 7)
					{
						num = 1;
					}
					else if (body == BodyStyle.Big_Female && Head == 1)
					{
						num = 1;
					}
					else if (body == BodyStyle.Small_Female && Head == 1)
					{
						num = 2;
					}
					else if (body == BodyStyle.Small_Female && Head == 0)
					{
						num = 1;
					}
					else if (body == BodyStyle.Big_Female && Head == 6)
					{
						num = 1;
					}
					else if (body == BodyStyle.Small_Male && Head == 0)
					{
						num = 1;
					}
					else if (body == BodyStyle.Big_Male && Head == 2)
					{
						num = 1;
					}
					int diff = value - Level * num;
					baseAgi = (ushort)(diff < 0 ? 0 : diff);
				}
			}
		}

		private ushort Atk
		{
			get
			{
				Affinity affinity = Element;
				double raw = (affinity != Affinity.Fire)
					? ((double)(int)Level * 1.4 + (double)(int)Str * 2.0)
					: ((double)(int)Level * 2.0 + (double)(int)Str * 2.0);
				raw *= GetJobAtkMultiplier(Job);
				return ClampToUShort(raw);
			}
		}

		private ushort Matk
		{
			get
			{
				Affinity affinity = Element;
				double raw = (affinity != Affinity.Fire)
					? ((double)(int)Level * 1.4 + (double)(int)Int * 2.0)
					: ((double)(int)Level * 1.6 + (double)(int)Int * 2.0);
				raw *= GetJobMatkMultiplier(Job);
				return ClampToUShort(raw);
			}
		}

		private ushort Mdef
		{
			get
			{
				Affinity affinity = Element;
				double raw = (affinity != Affinity.Water)
					? ((double)(int)Level * 2.0 + (double)(int)Wis * 2.2)
					: ((double)(int)Level * 2.2 + (double)(int)Wis * 2.2);
				raw *= GetJobMdefMultiplier(Job);
				return ClampToUShort(raw);
			}
		}

		private ushort Def
		{
			get
			{
				Affinity affinity = Element;
				double raw = (affinity != Affinity.Earth)
					? ((double)(int)Level * 2.0 + (double)(int)Con * 1.75)
					: ((double)(int)Level * 8.0 + (double)(int)Con * 1.75);
				raw *= GetJobDefMultiplier(Job);
				return ClampToUShort(raw);
			}
		}

		private ushort Spd
		{
			get
			{
				Affinity affinity = Element;
				double raw = (affinity != Affinity.Wind)
					? ((double)(int)Level * 1.6 + (double)(int)Agi * 2.2)
					: ((double)(int)Level * 2.1 + (double)(int)Agi * 2.2);
				raw *= GetJobSpdMultiplier(Job);
				return ClampToUShort(raw);
			}
		}

		public int FullHP
		{
			get
			{
				lock (m_Lock)
				{
					return ClampSum((long)MaxHp + (long)EquippedMaxHP + (long)SaddleMaxHP, 1);
				}
			}
		}

		public int FullSP
		{
			get
			{
				lock (m_Lock)
				{
					return ClampSum((long)MaxSp + (long)EquippedMaxSP, 0);
				}
			}
		}

		public int FullAtk
		{
			get
			{
				lock (m_Lock)
				{
					return ClampSum((long)Atk + (long)EquippedATK + (long)SaddleAtk, 0);
				}
			}
		}

		public int FullDef
		{
			get
			{
				lock (m_Lock)
				{
					return ClampSum((long)Def + (long)EquippedDEF + (long)SaddleDef, 0);
				}
			}
		}

		public int FullMatk
		{
			get
			{
				lock (m_Lock)
				{
					return ClampSum((long)Matk + (long)EquippedMAT + (long)SaddleMatk, 0);
				}
			}
		}

		public int FullMdef
		{
			get
			{
				lock (m_Lock)
				{
					return ClampSum((long)Mdef + (long)EquippedMDF + (long)SaddleMdef, 0);
				}
			}
		}

		public int FullSpd
		{
			get
			{
				lock (m_Lock)
				{
					int windSpdBonus = 0;
					if (Element == Affinity.Wind)
					{
						int windPct = 0;
						for (byte b = 1; b < 7; b++)
						{
							Equip eq = this[b];
							if (eq == null || eq.ItemID == 0 || eq.Damage >= 100) continue;
							ushort iid = eq.ItemID;
							bool isWindAccessory = (iid == 25210 || iid == 25211 ||
								(Item.SpecialStatusResolver != null && Item.SpecialStatusResolver(iid) == 138));
							if (isWindAccessory)
							{
								windPct += (iid == 25211) ? 25 : 15;
							}
						}
						if (windPct > 40) windPct = 40;
						if (windPct > 0)
						{
							windSpdBonus = Math.Max(1, (int)Math.Round((double)Math.Max(1, (int)Spd) * (double)windPct / 100.0));
						}
					}
					return ClampSum((long)Spd + (long)EquippedSPD + (long)SaddleSpd + (long)windSpdBonus, 1);
				}
			}
		}

		private int GetDoubleSocketBonusLocked(EquipSetBonusResult setBonus, byte statType)
		{
			if (setBonus == null || !setBonus.DoubleSocketStats)
			{
				return 0;
			}
			int extra = 0;
			for (byte b = 1; b < 7; b++)
			{
				Equip eq = this[b];
				if (eq != null && eq.ItemID != 0 && eq.Damage < 100 && setBonus.IsDoubleSocketItem(eq.ItemID))
				{
					extra += eq.GetSocketStatBonus(statType);
				}
			}
			return extra;
		}

		protected int EquippedMaxHP
		{
			get
			{
				lock (m_Lock)
				{
					int num = 0;
					for (byte b = 1; b < 7; b++)
					{
						num += this[b].HP;
					}
					EquipSetBonusResult sb = EquipmentSetHelper.EvaluateEquipManager(this);
					num += sb.MaxHp + GetDoubleSocketBonusLocked(sb, 207);
					return num;
				}
			}
		}

		protected int EquippedMaxSP
		{
			get
			{
				lock (m_Lock)
				{
					int num = 0;
					for (byte b = 1; b < 7; b++)
					{
						num += this[b].SP;
					}
					EquipSetBonusResult sb = EquipmentSetHelper.EvaluateEquipManager(this);
					num += sb.MaxSp + GetDoubleSocketBonusLocked(sb, 208);
					return num;
				}
			}
		}

		protected int EquippedATK
		{
			get
			{
				lock (m_Lock)
				{
					int num = 0;
					for (byte b = 1; b < 7; b++)
					{
						num += this[b].ATK;
					}
					EquipSetBonusResult sb = EquipmentSetHelper.EvaluateEquipManager(this);
					num += sb.Atk + GetDoubleSocketBonusLocked(sb, 210);
					return num;
				}
			}
		}

		protected int EquippedDEF
		{
			get
			{
				lock (m_Lock)
				{
					int num = 0;
					for (byte b = 1; b < 7; b++)
					{
						num += this[b].DEF;
					}
					EquipSetBonusResult sb = EquipmentSetHelper.EvaluateEquipManager(this);
					num += sb.Def + GetDoubleSocketBonusLocked(sb, 211);
					return num;
				}
			}
		}

		protected int EquippedMAT
		{
			get
			{
				lock (m_Lock)
				{
					int num = 0;
					for (byte b = 1; b < 7; b++)
					{
						num += this[b].MAT;
					}
					EquipSetBonusResult sb = EquipmentSetHelper.EvaluateEquipManager(this);
					num += sb.Matk + GetDoubleSocketBonusLocked(sb, 215);
					return num;
				}
			}
		}

		protected int EquippedMDF
		{
			get
			{
				lock (m_Lock)
				{
					int num = 0;
					for (byte b = 1; b < 7; b++)
					{
						num += this[b].MDF;
					}
					EquipSetBonusResult sb = EquipmentSetHelper.EvaluateEquipManager(this);
					num += sb.Mdef + GetDoubleSocketBonusLocked(sb, 216);
					return num;
				}
			}
		}

		protected int EquippedSPD
		{
			get
			{
				lock (m_Lock)
				{
					int num = 0;
					for (byte b = 1; b < 7; b++)
					{
						num += this[b].SPD;
					}
					EquipSetBonusResult sb = EquipmentSetHelper.EvaluateEquipManager(this);
					num += sb.Spd + GetDoubleSocketBonusLocked(sb, 214);
					return num;
				}
			}
		}

		public IEnumerable<byte> Worn_Equips
		{
			get
			{
				lock (m_Lock)
				{
					PacketBuilder packetBuilder = new PacketBuilder();
					packetBuilder.Begin(null);
					if (WornCount > 0)
					{
						for (byte b = 1; b < 7; b++)
						{
							if (this[b].ItemID > 0)
							{
								ushort displayId = (this[b].SewID != 0) ? this[b].SewID : this[b].ItemID;
								packetBuilder.Add(displayId);
							}
						}
					}
					return packetBuilder.End();
				}
			}
		}

		public IEnumerable<byte> FullEqData
		{
			get
			{
				lock (m_Lock)
				{
					PacketBuilder packetBuilder = new PacketBuilder();
					packetBuilder.Begin(null);
					for (byte b = 1; b < 7; b++)
					{
						if (this[b].ItemID != 0)
						{
							ushort displayId = (this[b].SewID != 0) ? this[b].SewID : this[b].ItemID;
							packetBuilder.Add(displayId);
						}
						else
						{
							packetBuilder.Add((ushort)0);
						}
					}
					return packetBuilder.End();
				}
			}
		}

		public byte[] _23_11Data
		{
			get
			{
				lock (m_Lock)
				{
					PacketBuilder packetBuilder = new PacketBuilder();
					packetBuilder.Begin(17652);
					packetBuilder.Add((byte)23);
					packetBuilder.Add((byte)11);
					if (WornCount > 0)
					{
						for (byte b = 1; b < 7; b++)
						{
							if (this[b].ItemID != 0)
							{
								packetBuilder.Add(this[b].ItemID);
								packetBuilder.Add(this[b].Damage);
								byte[] obj = new byte[18];
								obj[2] = (byte)(this[b].SocketID & 0xFF);
								obj[3] = (byte)(this[b].SocketID >> 8);
								obj[12] = this[b].Forge;
								obj[13] = this[b].BombID;
								obj[14] = (byte)(this[b].SewID & 0xFF);
								obj[15] = (byte)(this[b].SewID >> 8);
								// obj[16] = +0x1c (saddleEnhance, 0 for player equip), obj[17] = +0x1d (0); FUN_007f659c reads 11 fields = 21B/item
								packetBuilder.Add(obj);
							}
						}
					}
					return packetBuilder.End();
				}
			}
		}

		public byte WornCount
		{
			get
			{
				return (byte)equippedItems.Count((Equip c) => c.ItemID > 0);
			}
		}

		public List<long[]> Stat_toSave
		{
			get
			{
				lock (m_Lock)
				{
					List<long[]> list = new List<long[]>();
					list.Add(new long[3] { 36L, TotalExp, 0L });
					list.Add(new long[3] { 38L, SkillPoints, 0L });
					list.Add(new long[3] { 25L, CurHP, 0L });
					list.Add(new long[3] { 26L, CurSP, 0L });
					list.Add(new long[3] { 28L, baseStr, Potential });
					list.Add(new long[3] { 29L, baseCon, Potential });
					list.Add(new long[3] { 30L, baseAgi, Potential });
					list.Add(new long[3] { 27L, baseInt, Potential });
					list.Add(new long[3] { 33L, baseWis, Potential });
					return list;
				}
			}
		}

		public string StatString
		{
			get
			{
				return CurHP + " " + CurSP + " " + (byte)Job + " " + (byte)Element + " " + SkillPoints + " " + Str + " " + Int + " " + Wis + " " + Con + " " + Agi + " " + TotalExp + " " + Potential;
			}
		}

		public Dictionary<byte, uint[]> EqData
		{
			get
			{
				lock (m_Lock)
				{
					Dictionary<byte, uint[]> dictionary = new Dictionary<byte, uint[]>();
					for (byte b = 1; b < 7; b++)
					{
						dictionary.Add(b, new uint[8]
						{
							this[b].ItemID,
							this[b].Damage,
							this[b].Ammt,
							(uint)this[b].Wear_At,
							this[b].SocketID,
							this[b].BombID,
							this[b].SewID,
							this[b].Forge
						});
					}
					return dictionary;
				}
			}
		}

		public EquipManager(Action<IPacket> src, PhxItemDat itemsrc)
		{
			_ItemManager = itemsrc;
			Send = src;
			equippedItems = new Equip[6];
			for (int i = 0; i < 6; i++)
			{
				equippedItems[i] = new Equip();
			}
		}

		public virtual void Clear()
		{
			lock (m_Lock)
			{
				for (int i = 0; i < equippedItems.Length; i++)
				{
					equippedItems[i].Clear();
				}
				head = 0;
				m_currexp = 0;
				m_curhp = 0;
				m_cursp = 0;
				gold = 0;
				m_skillpoint = 0;
				m_potential = 0;
				m_totalexp = 0L;
				body = (BodyStyle)0;
				element = (Affinity)0;
				job = RebornJob.none;
				m_reborn = false;
				baseStr = 0;
				baseInt = 0;
				baseWis = 0;
				baseCon = 0;
				baseAgi = 0;
				SaddleMaxHP = 0;
				SaddleAtk = 0;
				SaddleDef = 0;
				SaddleMatk = 0;
				SaddleMdef = 0;
				SaddleSpd = 0;
				HasComfortSaddle = false;
			}
		}

		public Item unWear(byte clothesSlot)
		{
			if (clothesSlot < 1 || clothesSlot > 6)
			{
				return null;
			}
			lock (m_Lock)
			{
				try
				{
					if (equippedItems[clothesSlot - 1].ItemID > 0)
					{
						Item result = new Item(equippedItems[clothesSlot - 1]);
						if (result.Ammt == 0) result.Ammt = 1;
						equippedItems[clothesSlot - 1].Clear();
						return result;
					}
				}
				catch (Exception ex)
				{
					DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "unWear", "d:\\Wonderland-Private-Server-Develop\\wlo.pserver.core\\Game\\PlayerRelated\\Equip.cs", 939));
				}
				return null;
			}
		}

		public Item Wear(Item eq)
		{
			if (eq == null) return null;
			return Wear((byte)eq.Wear_At, eq);
		}

		public Item Wear(byte clothesSlot, Item eq)
		{
			if (clothesSlot < 1 || clothesSlot > 6 || eq == null || eq.ItemID == 0)
			{
				return null;
			}
			lock (m_Lock)
			{
				Item result = null;
				try
				{
					if (equippedItems[clothesSlot - 1].ItemID != 0)
					{
						result = unWear(clothesSlot);
					}
					equippedItems[clothesSlot - 1].CopyFrom(eq);
				}
				catch (Exception ex)
				{
					DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "Wear", "d:\\Wonderland-Private-Server-Develop\\wlo.pserver.core\\Game\\PlayerRelated\\Equip.cs", 970));
					result = null;
				}
				return result;
			}
		}

		public void LoadStats(List<long[]> src)
		{
			if (src == null)
			{
				return;
			}
			lock (m_Lock)
			{
				foreach (long[] item in src)
				{
					if (item == null || item.Length < 2)
					{
						continue;
					}
					long num = item[0];
					if (num <= 38 && num >= 25)
					{
						switch (num - 25)
						{
						case 0L:
							CurHP = (int)item[1];
							break;
						case 1L:
							CurSP = (item[1] < 0L) ? 0 : ((item[1] > (long)int.MaxValue) ? int.MaxValue : (int)item[1]);
							break;
						case 13L:
							SkillPoints = (ushort)item[1];
							break;
						case 11L:
							TotalExp = item[1];
							break;
						case 3L:
							baseStr = (item[1] < 0 || item[1] > 30000) ? (ushort)2 : (ushort)item[1];
							break;
						case 4L:
							baseCon = (item[1] < 0 || item[1] > 30000) ? (ushort)2 : (ushort)item[1];
							break;
						case 5L:
							baseAgi = (item[1] < 0 || item[1] > 30000) ? (ushort)2 : (ushort)item[1];
							break;
						case 2L:
							baseInt = (item[1] < 0 || item[1] > 30000) ? (ushort)2 : (ushort)item[1];
							break;
						case 8L:
							baseWis = (item[1] < 0 || item[1] > 30000) ? (ushort)2 : (ushort)item[1];
							break;
						}
					}
					if (num != 25L && num != 26L && num != 36L && num != 38L && item.Length > 2)
					{
						Potential = (byte)item[2];
					}
				}
				SyncCurExpFromTotalExp();
			}
		}

		public void LoadStats(string s)
		{
			if (string.IsNullOrEmpty(s))
			{
				return;
			}
			string[] array = s.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
			if (array.Length < 12)
			{
				return;
			}
			int curHp;
			int curSp;
			int jobVal;
			int elemVal;
			int skillPts;
			ushort strVal;
			ushort intVal;
			ushort wisVal;
			ushort conVal;
			ushort agiVal;
			long totalExp;
			int potVal;
			if (!int.TryParse(array[0], out curHp)
				|| !int.TryParse(array[1], out curSp)
				|| !int.TryParse(array[2], out jobVal)
				|| !int.TryParse(array[3], out elemVal)
				|| !int.TryParse(array[4], out skillPts)
				|| !ushort.TryParse(array[5], out strVal)
				|| !ushort.TryParse(array[6], out intVal)
				|| !ushort.TryParse(array[7], out wisVal)
				|| !ushort.TryParse(array[8], out conVal)
				|| !ushort.TryParse(array[9], out agiVal)
				|| !long.TryParse(array[10], out totalExp)
				|| !int.TryParse(array[11], out potVal))
			{
				return;
			}
			if (curHp < 0) curHp = 0;
			if (curSp < 0) curSp = 0;
			if (skillPts < 0) skillPts = 0;
			else if (skillPts > ushort.MaxValue) skillPts = ushort.MaxValue;
			if (potVal < 0) potVal = 0;
			else if (potVal > ushort.MaxValue) potVal = ushort.MaxValue;
			if (totalExp < 0L) totalExp = 0L;
			lock (m_Lock)
			{
				CurHP = curHp;
				CurSP = curSp;
				job = (RebornJob)jobVal;
				element = (Affinity)elemVal;
				m_skillpoint = skillPts;
				TotalExp = totalExp;
				SyncCurExpFromTotalExp();
				Str = strVal;
				Int = intVal;
				Wis = wisVal;
				Con = conVal;
				Agi = agiVal;
				m_potential = potVal;
			}
		}

		private bool RestoreItemToBag(Player src, Item item, byte preferredSlot)
		{
			if (item == null || item.ItemID == 0 || onEquip_Remove == null)
			{
				return false;
			}
			if (item.Ammt == 0)
			{
				item.Ammt = 1;
			}
			if (preferredSlot >= 1 && preferredSlot <= 50 && onEquip_Remove(item, preferredSlot, false))
			{
				return true;
			}
			if (src != null && src.Inv != null)
			{
				for (byte cand = 1; cand <= 50; cand++)
				{
					if (src.Inv[cand] != null && src.Inv[cand].ItemID == 0 && src.Inv[cand].Parent == 0
						&& onEquip_Remove(item, cand, false))
					{
						return true;
					}
				}
			}
			return false;
		}

		private void SendUnlock15()
		{
			if (Send != null)
			{
				Send(Tools.FromFormat("bb", 23, 15));
			}
		}

		public virtual void ProcessSocket(Player src, RecievePacket p)
		{
			if (src == null || p == null)
			{
				return;
			}
			p.SetPtr();
			if (p.GetPtr() + 2 > p.Count)
			{
				return;
			}
			byte b = p.Unpack8();
			byte b2 = p.Unpack8();
			byte b3 = b;
			if (b3 != 23)
			{
				return;
			}
			if (b2 != 11 && b2 != 12)
			{
				return;
			}
			if (src.IsInActiveBattle() || src.IsInActiveTrade())
			{
				SendUnlock15();
				return;
			}
			switch (b2)
			{
			case 11:
			{
				if (p.GetPtr() + 1 > p.Count)
				{
					SendUnlock15();
					break;
				}
				byte b4 = p.Unpack8();
				if (b4 < 1 || b4 > 50)
				{
					SendUnlock15();
					break;
				}
				if (onWearEquip == null || onEquip_Remove == null)
				{
					SendUnlock15();
					break;
				}
				if (src.Inv != null && src.Inv[b4] != null && src.Inv[b4].ItemID == 0 && src.Inv[b4].Parent >= 1 && src.Inv[b4].Parent <= 50)
				{
					b4 = src.Inv[b4].Parent;
				}
				Item item2 = onWearEquip(b4);
				if (item2 == null || item2.ItemID == 0)
				{
					SendUnlock15();
					break;
				}
				if (item2.Ammt == 0)
				{
					item2.Ammt = 1;
				}
				byte wearAt = (byte)item2.Wear_At;
				if (wearAt < 1 || wearAt > 6)
				{
					RestoreItemToBag(src, item2, b4);
					SendUnlock15();
					break;
				}
				Item oldEq = Wear(wearAt, item2);
				byte dstSlot = b4;
				if (oldEq != null && oldEq.ItemID > 0)
				{
					if (oldEq.Ammt == 0)
					{
						oldEq.Ammt = 1;
					}
					byte s = 0;
					if (onEquip_Remove(oldEq, b4, false))
					{
						s = b4;
					}
					else if (src.Inv != null)
					{
						for (byte cand = 1; cand <= 50; cand++)
						{
							if (src.Inv[cand] != null && src.Inv[cand].ItemID == 0 && src.Inv[cand].Parent == 0 && onEquip_Remove(oldEq, cand, false))
							{
								s = cand;
								break;
							}
						}
					}
					if (s == 0)
					{
						Wear(wearAt, oldEq);
						RestoreItemToBag(src, item2, b4);
						SendUnlock15();
						break;
					}
					dstSlot = s;
				}
				if (CurHP > FullHP) CurHP = FullHP;
				if (CurSP > FullSP) CurSP = FullSP;
				Send8_1();
				SendPacket ackPkt = new SendPacket(17652);
				ackPkt.Pack8(23);
				ackPkt.Pack8(17);
				ackPkt.Pack8(b4);
				ackPkt.Pack8(dstSlot);
				if (Send != null) Send(ackPkt);
				if (src.CurMap != null)
				{
					SendPacket eqPkt = new SendPacket(17652);
					eqPkt.Pack8(5);
					eqPkt.Pack8(2);
					eqPkt.Pack32(src.CharID);
					eqPkt.Pack16((item2.SewID != 0) ? item2.SewID : item2.ItemID);
					src.CurMap.Broadcast(eqPkt, "Ex", src.CharID);
				}
				if (Player.OnPlayerDirty != null)
				{
					try { Player.OnPlayerDirty(src.CharID, src); } catch { }
				}
				break;
			}
			case 12:
			{
				if (p.GetPtr() + 2 > p.Count)
				{
					SendUnlock15();
					break;
				}
				byte b4 = p.Unpack8();
				byte b5 = p.Unpack8();
				if (b4 < 1 || b4 > 6 || b5 < 1 || b5 > 50)
				{
					SendUnlock15();
					break;
				}
				if (onEquip_Remove == null)
				{
					SendUnlock15();
					break;
				}
				Item item = unWear(b4);
				if (item == null || item.ItemID == 0)
				{
					SendUnlock15();
					break;
				}
				if (item.Ammt == 0)
				{
					item.Ammt = 1;
				}
				byte dstSlot = b5;
				bool placed = onEquip_Remove(item, dstSlot, false);
				if (!placed && src.Inv != null)
				{
					for (byte s = 1; s <= 50; s++)
					{
						if (src.Inv[s] != null && src.Inv[s].ItemID == 0 && src.Inv[s].Parent == 0)
						{
							placed = onEquip_Remove(item, s, false);
							if (placed)
							{
								dstSlot = s;
								break;
							}
						}
					}
				}
				if (!placed)
				{
					Wear(b4, item);
					SendUnlock15();
					break;
				}
				if (CurHP > FullHP) CurHP = FullHP;
				if (CurSP > FullSP) CurSP = FullSP;
				Send8_1();
				SendPacket ackPkt = new SendPacket(17652);
				ackPkt.Pack8(23);
				ackPkt.Pack8(16);
				ackPkt.Pack8(b4);
				ackPkt.Pack8(dstSlot);
				if (Send != null) Send(ackPkt);
				if (src.CurMap != null)
				{
					SendPacket eqPkt = new SendPacket(17652);
					eqPkt.Pack8(5);
					eqPkt.Pack8(1);
					eqPkt.Pack32(src.CharID);
					eqPkt.Pack16(item.ItemID);
					src.CurMap.Broadcast(eqPkt, "Ex", src.CharID);
				}
				if (Player.OnPlayerDirty != null)
				{
					try { Player.OnPlayerDirty(src.CharID, src); } catch { }
				}
				break;
			}
			}
		}

		public void Send8_1(bool levelup = false)
		{
			lock (m_Lock)
			{
				if (Send == null) return;
				Send(Tools.FromFormat("bbbbl", 8, 1, 36, 1, TotalExp));
				Send(Tools.FromFormat("bbbbdd", 8, 1, 38, 1, SkillPoints, 0));
				Send(Tools.FromFormat("bbbbdd", 8, 1, 62, 1, (uint)Potential, 0));
				if (levelup)
				{
					Send(Tools.FromFormat("bbbbdd", 8, 1, 35, 1, Level, 0));
					Send(Tools.FromFormat("bbbbdd", 8, 1, 37, 1, Math.Max(0, Level - 1), 0));
					CurHP = FullHP;
					CurSP = FullSP;
				}
				Send(Tools.FromFormat("bbbbdd", 8, 1, 28, 1, Str, 0));
				Send(Tools.FromFormat("bbbbdd", 8, 1, 29, 1, Con, 0));
				Send(Tools.FromFormat("bbbbdd", 8, 1, 30, 1, Agi, 0));
				Send(Tools.FromFormat("bbbbdd", 8, 1, 27, 1, Int, 0));
				Send(Tools.FromFormat("bbbbdd", 8, 1, 33, 1, Wis, 0));
				Send(Tools.FromFormat("bbbbdd", 8, 1, 207, 1, EquippedMaxHP + SaddleMaxHP, 0));
				Send(Tools.FromFormat("bbbbdd", 8, 1, 205, 1, FullHP, 0));
				Send(Tools.FromFormat("bbbbdd", 8, 1, 25, 1, (CurHP > FullHP) ? FullHP : CurHP, 0));
				Send(Tools.FromFormat("bbbbdd", 8, 1, 208, 1, EquippedMaxSP, 0));
				Send(Tools.FromFormat("bbbbdd", 8, 1, 206, 1, FullSP, 0));
				Send(Tools.FromFormat("bbbbdd", 8, 1, 26, 1, (CurSP > FullSP) ? FullSP : CurSP, 0));
				Send(Tools.FromFormat("bbbbdd", 8, 1, 210, 1, EquippedATK + SaddleAtk, 0));
				Send(Tools.FromFormat("bbbbdd", 8, 1, 41, 1, FullAtk, 0));
				Send(Tools.FromFormat("bbbbdd", 8, 1, 211, 1, EquippedDEF + SaddleDef, 0));
				Send(Tools.FromFormat("bbbbdd", 8, 1, 42, 1, FullDef, 0));
				Send(Tools.FromFormat("bbbbdd", 8, 1, 214, 1, EquippedSPD + SaddleSpd, 0));
				Send(Tools.FromFormat("bbbbdd", 8, 1, 45, 1, FullSpd, 0));
				Send(Tools.FromFormat("bbbbdd", 8, 1, 215, 1, EquippedMAT + SaddleMatk, 0));
				Send(Tools.FromFormat("bbbbdd", 8, 1, 43, 1, FullMatk, 0));
				Send(Tools.FromFormat("bbbbdd", 8, 1, 216, 1, EquippedMDF + SaddleMdef, 0));
				Send(Tools.FromFormat("bbbbdd", 8, 1, 44, 1, FullMdef, 0));
			}
		}

		private void SendExp()
		{
			if (Send == null) return;
			SendPacket sendPacket = new SendPacket(17652);
			sendPacket.PackArray(new byte[2] { 8, 1 });
			sendPacket.Pack8(36);
			sendPacket.Pack8(1);
			sendPacket.Pack64((ulong)TotalExp);
			Send(sendPacket);
		}

		public void SetBeginnerOutfit()
		{
			switch (Body)
			{
			case BodyStyle.Big_Female:
			{
				HairStyle_BigF hairStyle_BigF = HairStyle_BigF.Iris;
				switch (Enum.GetName(hairStyle_BigF.GetType(), (HairStyle_BigF)Head))
				{
				case "Iris":
					Wear(new Item((PhxItemInfo)_ItemManager.GetObject(22005)));
					Wear(new Item((PhxItemInfo)_ItemManager.GetObject(21006)));
					Wear(new Item((PhxItemInfo)_ItemManager.GetObject(23001)));
					Wear(new Item((PhxItemInfo)_ItemManager.GetObject(24006)));
					break;
				case "Lique":
					Wear(new Item((PhxItemInfo)_ItemManager.GetObject(21007)));
					Wear(new Item((PhxItemInfo)_ItemManager.GetObject(23002)));
					Wear(new Item((PhxItemInfo)_ItemManager.GetObject(24007)));
					break;
				case "Maria":
					Wear(new Item((PhxItemInfo)_ItemManager.GetObject(22006)));
					Wear(new Item((PhxItemInfo)_ItemManager.GetObject(21011)));
					Wear(new Item((PhxItemInfo)_ItemManager.GetObject(10004)));
					Wear(new Item((PhxItemInfo)_ItemManager.GetObject(24011)));
					break;
				case "Vanessa":
					Wear(new Item((PhxItemInfo)_ItemManager.GetObject(21008)));
					Wear(new Item((PhxItemInfo)_ItemManager.GetObject(24008)));
					break;
				case "Breillat":
					Wear(new Item((PhxItemInfo)_ItemManager.GetObject(22007)));
					Wear(new Item((PhxItemInfo)_ItemManager.GetObject(21009)));
					Wear(new Item((PhxItemInfo)_ItemManager.GetObject(10002)));
					Wear(new Item((PhxItemInfo)_ItemManager.GetObject(24009)));
					break;
				case "Karin":
					Wear(new Item((PhxItemInfo)_ItemManager.GetObject(21015)));
					Wear(new Item((PhxItemInfo)_ItemManager.GetObject(22008)));
					Wear(new Item((PhxItemInfo)_ItemManager.GetObject(24015)));
					break;
				case "Konnotsuroko":
					Wear(new Item((PhxItemInfo)_ItemManager.GetObject(24013)));
					Wear(new Item((PhxItemInfo)_ItemManager.GetObject(21013)));
					break;
				case "Jessica":
					Wear(new Item((PhxItemInfo)_ItemManager.GetObject(22002)));
					Wear(new Item((PhxItemInfo)_ItemManager.GetObject(21010)));
					Wear(new Item((PhxItemInfo)_ItemManager.GetObject(10003)));
					Wear(new Item((PhxItemInfo)_ItemManager.GetObject(24010)));
					break;
				}
				break;
			}
			case BodyStyle.Big_Male:
			{
				HairStyle_BigM hairStyle_BigM = HairStyle_BigM.Daniel;
				switch (Enum.GetName(hairStyle_BigM.GetType(), (HairStyle_BigM)Head))
				{
				case "Daniel":
					Wear(new Item((PhxItemInfo)_ItemManager.GetObject(21004)));
					Wear(new Item((PhxItemInfo)_ItemManager.GetObject(24004)));
					break;
				case "Sid":
					Wear(new Item((PhxItemInfo)_ItemManager.GetObject(21005)));
					Wear(new Item((PhxItemInfo)_ItemManager.GetObject(24005)));
					break;
				case "More":
					Wear(new Item((PhxItemInfo)_ItemManager.GetObject(21012)));
					Wear(new Item((PhxItemInfo)_ItemManager.GetObject(24012)));
					break;
				case "Kurogane":
					Wear(new Item((PhxItemInfo)_ItemManager.GetObject(22009)));
					Wear(new Item((PhxItemInfo)_ItemManager.GetObject(21014)));
					Wear(new Item((PhxItemInfo)_ItemManager.GetObject(18002)));
					Wear(new Item((PhxItemInfo)_ItemManager.GetObject(24014)));
					break;
				}
				break;
			}
			case BodyStyle.Small_Female:
			{
				HairStyle_SmallF hairStyle_SmallF = HairStyle_SmallF.Nina;
				switch (Enum.GetName(hairStyle_SmallF.GetType(), (HairStyle_SmallF)Head))
				{
				case "Nina":
					Wear(new Item((PhxItemInfo)_ItemManager.GetObject(22003)));
					Wear(new Item((PhxItemInfo)_ItemManager.GetObject(21002)));
					Wear(new Item((PhxItemInfo)_ItemManager.GetObject(24002)));
					break;
				case "Betty":
					Wear(new Item((PhxItemInfo)_ItemManager.GetObject(22001)));
					Wear(new Item((PhxItemInfo)_ItemManager.GetObject(21003)));
					Wear(new Item((PhxItemInfo)_ItemManager.GetObject(24003)));
					break;
				}
				break;
			}
			case BodyStyle.Small_Male:
			{
				HairStyle_SmallM hairStyle_SmallM = HairStyle_SmallM.Rocco;
				string name = Enum.GetName(hairStyle_SmallM.GetType(), (HairStyle_SmallM)Head);
				if (name != null && name == "Rocco")
				{
					Wear(new Item((PhxItemInfo)_ItemManager.GetObject(21001)));
					Wear(new Item((PhxItemInfo)_ItemManager.GetObject(24001)));
				}
				break;
			}
			}
		}

		public void SendGold()
		{
			if (Send != null)
			{
				Send(new SendPacket(Tools.FromFormat("bbd", 26, 4, Gold)));
			}
		}

		public bool AddGold(int g)
		{
			lock (m_Lock)
			{
				if (g <= 0 || (long)gold + (long)g > 999999L)
				{
					return false;
				}
				gold += g;
				return true;
			}
		}

		public bool TakeGold(int g)
		{
			lock (m_Lock)
			{
				if (g < 0 || gold < g)
				{
					return false;
				}
				gold -= g;
				if (Send != null)
				{
					Send(new SendPacket(Tools.FromFormat("bbd", 26, 2, g)));
				}
				return true;
			}
		}

		public void SetGold(int g)
		{
			lock (m_Lock)
			{
				if (g < 0)
				{
					gold = 0;
				}
				else if (g > 999999)
				{
					gold = 999999;
				}
				else
				{
					gold = g;
				}
			}
		}

		public int CalcMaxExp(byte rebirth, int Level)
		{
			if (rebirth == 0)
			{
				return (int)Math.Round(Math.Pow(Level + 1, 3.1) + 5.0);
			}
			if (Level < 150)
			{
				return (int)Math.Pow(Level + 1, 3.3) + 50;
			}
			return (int)Math.Pow(Level + 1, 3.3) + (int)Math.Pow(Level + 1 - 150, 4.9);
		}

		public void FillHP()
		{
			lock (m_Lock)
			{
				m_curhp = FullHP;
			}
		}

		public void FillSP()
		{
			lock (m_Lock)
			{
				m_cursp = FullSP;
			}
		}

		public bool IsEquipped(ushort src)
		{
			return equippedItems.Count((Equip c) => c.ItemID == src) > 0;
		}

		public void SetBaseStat(object stat, object value)
		{
			lock (m_Lock)
			{
				switch (byte.Parse(stat.ToString()))
				{
				case 28:
					baseStr = ((ushort)value > 30000) ? (ushort)2 : (ushort)value;
					break;
				case 29:
					baseCon = ((ushort)value > 30000) ? (ushort)2 : (ushort)value;
					if (m_curhp > FullHP) m_curhp = FullHP;
					break;
				case 30:
					baseAgi = ((ushort)value > 30000) ? (ushort)2 : (ushort)value;
					break;
				case 27:
					baseInt = ((ushort)value > 30000) ? (ushort)2 : (ushort)value;
					break;
				case 33:
					baseWis = ((ushort)value > 30000) ? (ushort)2 : (ushort)value;
					if (m_cursp > FullSP) m_cursp = FullSP;
					break;
				case 31:
				case 32:
					break;
				}
			}
		}

		public bool AllocateStatPoints(Dictionary<byte, ushort> deltas)
		{
			if (deltas == null || deltas.Count == 0)
			{
				return false;
			}
			lock (m_Lock)
			{
				long total = 0L;
				foreach (KeyValuePair<byte, ushort> kv in deltas)
				{
					if (kv.Value == 0 || kv.Value > 30000)
					{
						return false;
					}
					switch (kv.Key)
					{
					case 27:
						if ((long)baseInt + (long)kv.Value > 30000L) return false;
						break;
					case 28:
						if ((long)baseStr + (long)kv.Value > 30000L) return false;
						break;
					case 29:
						if ((long)baseCon + (long)kv.Value > 30000L) return false;
						break;
					case 30:
						if ((long)baseAgi + (long)kv.Value > 30000L) return false;
						break;
					case 33:
						if ((long)baseWis + (long)kv.Value > 30000L) return false;
						break;
					default:
						return false;
					}
					total += (long)kv.Value;
				}
				if (total <= 0L || total > (long)m_skillpoint)
				{
					return false;
				}
				foreach (KeyValuePair<byte, ushort> kv in deltas)
				{
					switch (kv.Key)
					{
					case 27:
						baseInt += kv.Value;
						break;
					case 28:
						baseStr += kv.Value;
						break;
					case 29:
						baseCon += kv.Value;
						break;
					case 30:
						baseAgi += kv.Value;
						break;
					case 33:
						baseWis += kv.Value;
						break;
					}
				}
				m_skillpoint -= (int)total;
				if (m_curhp > FullHP)
				{
					m_curhp = FullHP;
				}
				if (m_cursp > FullSP)
				{
					m_cursp = FullSP;
				}
				return true;
			}
		}

		public IEnumerable<object[]> GetStatArray()
		{
			List<object[]> list = new List<object[]>();
			list.Add(new object[2] { 36, TotalExp });
			list.Add(new object[2] { 38, SkillPoints });
			list.Add(new object[2] { 25, CurHP });
			list.Add(new object[2] { 26, CurSP });
			list.Add(new object[2] { 28, baseStr });
			list.Add(new object[2] { 29, baseCon });
			list.Add(new object[2] { 30, baseAgi });
			list.Add(new object[2] { 27, baseInt });
			list.Add(new object[2] { 33, baseWis });
			return list;
		}
	}
}
