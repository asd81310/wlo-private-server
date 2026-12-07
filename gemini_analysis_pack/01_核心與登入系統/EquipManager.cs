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
					return Level * 6 + m_totalexp;
				}
			}
			set
			{
				lock (m_Lock)
				{
					m_totalexp = value;
					m_totalexp -= Level * 6;
				}
			}
		}

		public bool Reborn
		{
			get
			{
				lock (m_Lock)
				{
					return Job != RebornJob.none;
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
					int i = 1;
					for (long num = m_totalexp; num >= (uint)CalcMaxExp(BitConverter.GetBytes(Reborn)[0], i) && (Reborn || i + 1 <= 199); i++)
					{
						num -= (uint)CalcMaxExp(BitConverter.GetBytes(Reborn)[0], i);
					}
					if (Reborn)
					{
						return (byte)(i - 100);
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

		private uint MaxHp
		{
			get
			{
				lock (m_Lock)
				{
					return (uint)Math.Round(Math.Pow((int)Level, 0.35) * (double)(int)Con * 2.0 + (double)(int)Level + (double)(Con * 2) + 180.0 + 0.0);
				}
			}
		}

		private ushort MaxSp
		{
			get
			{
				lock (m_Lock)
				{
					return (ushort)Math.Round(Math.Pow((int)Level, 0.3) * (double)(int)Wis * 3.2 + (double)(int)Level + (double)(Wis * 2) + 94.0 + 0.0);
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
						int num2 = CalcMaxExp(BitConverter.GetBytes(Reborn)[0], Level);
						int num3 = num2 - m_currexp;
						if (m_currexp + num >= num2)
						{
							SkillPoints += 5;
							m_currexp = 0;
							TotalExp += num3;
							num -= num3;
							Send8_1(true);
						}
						else
						{
							TotalExp += num;
							m_currexp += (int)num;
							num -= num;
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
				int num = 0;
				Affinity affinity = Element;
				num = ((affinity != Affinity.Fire) ? ((ushort)Math.Round((double)(int)Level * 1.4 + (double)(int)Str * 2.0)) : ((ushort)Math.Round((double)(int)Level * 2.0 + (double)(int)Str * 2.0)));
				if (Job == RebornJob.Killer)
				{
					num = (ushort)Math.Round((double)num * 1.1);
				}
				return (ushort)num;
			}
		}

		private ushort Matk
		{
			get
			{
				int num = 0;
				Affinity affinity = Element;
				num = ((affinity != Affinity.Fire) ? ((ushort)Math.Round((double)(int)Level * 1.4 + (double)(int)Int * 2.0)) : ((ushort)Math.Round((double)(int)Level * 1.6 + (double)(int)Int * 2.0)));
				if (Job == RebornJob.Wit)
				{
					num = (ushort)Math.Round((double)num * 1.1);
				}
				return (ushort)num;
			}
		}

		private ushort Mdef
		{
			get
			{
				int num = 0;
				Affinity affinity = Element;
				num = ((affinity != Affinity.Fire) ? ((ushort)Math.Round((double)(int)Level * 2.0 + (double)(int)Wis * 2.2)) : ((ushort)Math.Round((double)(int)Level * 2.2 + (double)(int)Wis * 2.2)));
				if (Job == RebornJob.Priest)
				{
					num = (ushort)Math.Round((double)num * 1.1);
				}
				return (ushort)num;
			}
		}

		private ushort Def
		{
			get
			{
				int num = 0;
				Affinity affinity = Element;
				num = ((affinity != Affinity.Earth) ? ((ushort)Math.Round((double)(int)Level * 2.0 + (double)(int)Con * 1.75)) : ((ushort)Math.Round((double)(int)Level * 8.0 + (double)(int)Con * 1.75)));
				if (Job == RebornJob.Warrior)
				{
					num = (ushort)Math.Round((double)num * 1.1);
				}
				return (ushort)num;
			}
		}

		private ushort Spd
		{
			get
			{
				int num = 0;
				Affinity affinity = Element;
				num = ((affinity != Affinity.Wind) ? ((ushort)Math.Round((double)(int)Level * 1.6 + (double)(int)Agi * 2.2)) : ((ushort)Math.Round((double)(int)Level * 2.1 + (double)(int)Agi * 2.2)));
				if (Job == RebornJob.Knight || Job == RebornJob.Seer)
				{
					num = (ushort)Math.Round((double)num * 1.1);
				}
				return (ushort)num;
			}
		}

		public int FullHP
		{
			get
			{
				lock (m_Lock)
				{
					return (int)(MaxHp + EquippedMaxHP);
				}
			}
		}

		public int FullSP
		{
			get
			{
				lock (m_Lock)
				{
					return MaxSp + EquippedMaxSP;
				}
			}
		}

		public int FullAtk
		{
			get
			{
				lock (m_Lock)
				{
					return Atk + EquippedATK;
				}
			}
		}

		public int FullDef
		{
			get
			{
				lock (m_Lock)
				{
					return Def + EquippedDEF;
				}
			}
		}

		public int FullMatk
		{
			get
			{
				lock (m_Lock)
				{
					return Matk + EquippedMAT;
				}
			}
		}

		public int FullMdef
		{
			get
			{
				lock (m_Lock)
				{
					return Mdef + EquippedMDF;
				}
			}
		}

		public int FullSpd
		{
			get
			{
				lock (m_Lock)
				{
					return Spd + EquippedSPD;
				}
			}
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
					return num;
				}
			}
		}

		protected ushort EquippedATK
		{
			get
			{
				lock (m_Lock)
				{
					short num = 0;
					for (byte b = 1; b < 7; b++)
					{
						num += (short)this[b].ATK;
					}
					return (ushort)num;
				}
			}
		}

		protected ushort EquippedDEF
		{
			get
			{
				lock (m_Lock)
				{
					short num = 0;
					for (byte b = 1; b < 7; b++)
					{
						num += (short)this[b].DEF;
					}
					return (ushort)num;
				}
			}
		}

		protected ushort EquippedMAT
		{
			get
			{
				lock (m_Lock)
				{
					short num = 0;
					for (byte b = 1; b < 7; b++)
					{
						num += (short)this[b].MAT;
					}
					return (ushort)num;
				}
			}
		}

		protected ushort EquippedMDF
		{
			get
			{
				lock (m_Lock)
				{
					short num = 0;
					for (byte b = 1; b < 7; b++)
					{
						num += (short)this[b].MDF;
					}
					return (ushort)num;
				}
			}
		}

		protected ushort EquippedSPD
		{
			get
			{
				lock (m_Lock)
				{
					short num = 0;
					for (byte b = 1; b < 7; b++)
					{
						num += (short)this[b].SPD;
					}
					return (ushort)num;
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
								packetBuilder.Add(this[b].ItemID);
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
							packetBuilder.Add(this[b].ItemID);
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
								byte[] obj = new byte[16];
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
							0u,
							0u,
							0u,
							0u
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
		}

		public Item unWear(byte clothesSlot)
		{
			lock (m_Lock)
			{
				try
				{
					if (equippedItems[clothesSlot - 1].ItemID > 0)
					{
						Item result = new Item(equippedItems[clothesSlot - 1]);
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
			return Wear((byte)eq.Wear_At, eq);
		}

		public Item Wear(byte clothesSlot, Item eq)
		{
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
			lock (m_Lock)
			{
				foreach (long[] item in src)
				{
					long num = item[0];
					if (num <= 38 && num >= 25)
					{
						switch (num - 25)
						{
						case 0L:
							CurHP = (int)item[1];
							break;
						case 1L:
							CurSP = (ushort)item[1];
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
					Potential = (byte)item[2];
				}
			}
		}

		public void LoadStats(string s)
		{
			string[] array = s.Split(' ');
			CurHP = int.Parse(array[0]);
			CurSP = int.Parse(array[1]);
			job = (RebornJob)int.Parse(array[2]);
			element = (Affinity)int.Parse(array[3]);
			m_skillpoint = int.Parse(array[4]);
			Str = ushort.Parse(array[5]);
			Int = ushort.Parse(array[6]);
			Wis = ushort.Parse(array[7]);
			Con = ushort.Parse(array[8]);
			Agi = ushort.Parse(array[9]);
			TotalExp = long.Parse(array[10]);
			m_potential = int.Parse(array[11]);
		}

		public virtual void ProcessSocket(Player src, RecievePacket p)
		{
			p.SetPtr();
			byte b = p.Unpack8();
			byte b2 = p.Unpack8();
			byte b3 = b;
			if (b3 != 23)
			{
				return;
			}
			switch (b2)
			{
			case 11:
			{
				byte b4 = p.Unpack8();
				Item item2 = onWearEquip(b4);
				if (item2 != null)
				{
					onEquip_Remove(Wear(item2), b4, false);
					Send8_1();
					SendPacket sendPacket = new SendPacket(17652);
					sendPacket.Pack8(5);
					sendPacket.Pack8(2);
					sendPacket.Pack32(src.CharID);
					sendPacket.Pack16(item2.ItemID);
					sendPacket = new SendPacket(17652);
					sendPacket.Pack8(23);
					sendPacket.Pack8(17);
					sendPacket.Pack8(b4);
					sendPacket.Pack8(b4);
					Send(sendPacket);
				}
				break;
			}
			case 12:
			{
				byte b4 = p.Unpack8();
				byte b5 = p.Unpack8();
				if (b4 <= 0 || b4 >= 7 || b5 <= 0 || b5 >= 51)
				{
					break;
				}
				Item item = unWear(b4);
				if (item != null && item.ItemID > 0)
				{
					if (!onEquip_Remove(item, b5, false))
					{
						Wear(item);
						break;
					}
					Send8_1();
					SendPacket sendPacket = new SendPacket(17652);
					sendPacket.Pack8(23);
					sendPacket.Pack8(16);
					sendPacket.Pack8(b4);
					sendPacket.Pack8(b5);
					Send(sendPacket);
					sendPacket = new SendPacket(17652);
					sendPacket.Pack8(5);
					sendPacket.Pack8(1);
					sendPacket.Pack32(src.CharID);
					sendPacket.Pack16(item.ItemID);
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
				if (levelup)
				{
					Send(Tools.FromFormat("bbbbdd", 8, 1, 35, 1, Level, 0));
					Send(Tools.FromFormat("bbbbdd", 8, 1, 37, 1, Math.Max(0, Level - 1), 0));
					Send(Tools.FromFormat("bbbbdd", 8, 1, 38, 1, SkillPoints, 0));
					CurHP = FullHP;
					CurSP = FullSP;
				}
				Send(Tools.FromFormat("bbbbdd", 8, 1, 207, 1, EquippedMaxHP, 0));
				Send(Tools.FromFormat("bbbbdd", 8, 1, 25, 1, (CurHP > FullHP) ? FullHP : CurHP, 0));
				Send(Tools.FromFormat("bbbbdd", 8, 1, 208, 1, EquippedMaxSP, 0));
				Send(Tools.FromFormat("bbbbdd", 8, 1, 26, 1, (CurSP > FullSP) ? FullSP : CurSP, 0));
				Send(Tools.FromFormat("bbbbdd", 8, 1, 210, 1, EquippedATK, 0));
				Send(Tools.FromFormat("bbbbdd", 8, 1, 41, 1, FullAtk, 0));
				Send(Tools.FromFormat("bbbbdd", 8, 1, 28, 1, Str, 0));
				Send(Tools.FromFormat("bbbbdd", 8, 1, 211, 1, EquippedDEF, 0));
				Send(Tools.FromFormat("bbbbdd", 8, 1, 42, 1, FullDef, 0));
				Send(Tools.FromFormat("bbbbdd", 8, 1, 205, 1, FullHP, 0));
				Send(Tools.FromFormat("bbbbdd", 8, 1, 29, 1, Con, 0));
				Send(Tools.FromFormat("bbbbdd", 8, 1, 214, 1, EquippedSPD, 0));
				Send(Tools.FromFormat("bbbbdd", 8, 1, 45, 1, FullSpd, 0));
				Send(Tools.FromFormat("bbbbdd", 8, 1, 30, 1, Agi, 0));
				Send(Tools.FromFormat("bbbbdd", 8, 1, 215, 1, EquippedMAT, 0));
				Send(Tools.FromFormat("bbbbdd", 8, 1, 43, 1, FullMatk, 0));
				Send(Tools.FromFormat("bbbbdd", 8, 1, 27, 1, Int, 0));
				Send(Tools.FromFormat("bbbbdd", 8, 1, 216, 1, EquippedMDF, 0));
				Send(Tools.FromFormat("bbbbdd", 8, 1, 44, 1, FullMdef, 0));
				Send(Tools.FromFormat("bbbbdd", 8, 1, 206, 1, FullSP, 0));
				Send(Tools.FromFormat("bbbbdd", 8, 1, 33, 1, Wis, 0));
			}
		}

		private void SendExp()
		{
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
			Send(new SendPacket(Tools.FromFormat("bbd", 26, 4, Gold)));
		}

		public bool AddGold(int g)
		{
			lock (m_Lock)
			{
				if (gold >= 999999)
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
				if (gold < g)
				{
					return false;
				}
				Send(new SendPacket(Tools.FromFormat("bbd", 26, 2, g)));
				gold -= g;
				return true;
			}
		}

		public void SetGold(int g)
		{
			gold = g;
		}

		private int CalcMaxExp(byte rebirth, int Level)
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
			m_curhp = FullHP;
		}

		public void FillSP()
		{
			m_cursp = FullSP;
		}

		public bool IsEquipped(ushort src)
		{
			return equippedItems.Count((Equip c) => c.ItemID == src) > 0;
		}

		public void SetBaseStat(object stat, object value)
		{
			switch (byte.Parse(stat.ToString()))
			{
			case 28:
				baseStr = ((ushort)value > 30000) ? (ushort)2 : (ushort)value;
				break;
			case 29:
				baseCon = ((ushort)value > 30000) ? (ushort)2 : (ushort)value;
				break;
			case 30:
				baseAgi = ((ushort)value > 30000) ? (ushort)2 : (ushort)value;
				break;
			case 27:
				baseInt = ((ushort)value > 30000) ? (ushort)2 : (ushort)value;
				break;
			case 33:
				baseWis = ((ushort)value > 30000) ? (ushort)2 : (ushort)value;
				break;
			case 31:
			case 32:
				break;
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
