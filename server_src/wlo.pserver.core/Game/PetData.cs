using System;
using DataFiles;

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
		public const byte MaxLevel = 199;
		public const byte MaxAmity = 100;
		public const int EquipSlotCount = 6;
		public const int SkillSlotCount = 3;
		public const int BasePointsPerLevel = 3;
		public const int RebornPointsPerLevel = 5;

		public delegate bool PetGrowthWeightsResolver(ushort npcId, out int wStr, out int wCon, out int wInt, out int wWis, out int wAgi);
		public static PetGrowthWeightsResolver ResolveGrowthWeightsFunc;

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
		public byte[] EquipForges = new byte[6];
		public byte[] EquipBombIds = new byte[6];
		public ushort[] EquipSockets = new ushort[6];
		public ushort[] EquipSewIds = new ushort[6];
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

		private static int ClampStatInt(long val, int minVal)
		{
			if (val < (long)minVal) return minVal;
			if (val > (long)int.MaxValue) return int.MaxValue;
			return (int)val;
		}

		private int ApplyRebornBonus(long baseVal)
		{
			if (Reborn && baseVal > 0L)
			{
				long bonus = baseVal / 5L;
				baseVal = (baseVal > (long)int.MaxValue - bonus) ? (long)int.MaxValue : (baseVal + bonus);
			}
			if (baseVal > (long)int.MaxValue) return int.MaxValue;
			if (baseVal < (long)int.MinValue) return int.MinValue;
			return (int)baseVal;
		}

		private static void AddStatClamped(ref ushort stat, int delta)
		{
			if (delta <= 0) return;
			long next = (long)stat + (long)delta;
			stat = (next > (long)ushort.MaxValue) ? ushort.MaxValue : (ushort)next;
		}

		public byte ClampAmity()
		{
			if (Amity > MaxAmity) Amity = MaxAmity;
			return Amity;
		}

		public byte AdjustAmity(int delta)
		{
			long cur = (Amity > MaxAmity) ? (long)MaxAmity : (long)Amity;
			long next = cur + (long)delta;
			if (next < 0L) next = 0L;
			else if (next > (long)MaxAmity) next = (long)MaxAmity;
			Amity = (byte)next;
			return Amity;
		}

		public void EnsureArrays()
		{
			if (Name == null) Name = "";
			if (EquipIds == null || EquipIds.Length < EquipSlotCount)
			{
				ushort[] next = new ushort[EquipSlotCount];
				if (EquipIds != null)
				{
					int n = Math.Min(EquipIds.Length, EquipSlotCount);
					for (int i = 0; i < n; i++) next[i] = EquipIds[i];
				}
				EquipIds = next;
			}
			if (EquipDamages == null || EquipDamages.Length < EquipSlotCount)
			{
				byte[] next = new byte[EquipSlotCount];
				if (EquipDamages != null)
				{
					int n = Math.Min(EquipDamages.Length, EquipSlotCount);
					for (int i = 0; i < n; i++) next[i] = EquipDamages[i];
				}
				EquipDamages = next;
			}
			if (EquipForges == null || EquipForges.Length < EquipSlotCount)
			{
				byte[] next = new byte[EquipSlotCount];
				if (EquipForges != null)
				{
					int n = Math.Min(EquipForges.Length, EquipSlotCount);
					for (int i = 0; i < n; i++) next[i] = EquipForges[i];
				}
				EquipForges = next;
			}
			if (EquipBombIds == null || EquipBombIds.Length < EquipSlotCount)
			{
				byte[] next = new byte[EquipSlotCount];
				if (EquipBombIds != null)
				{
					int n = Math.Min(EquipBombIds.Length, EquipSlotCount);
					for (int i = 0; i < n; i++) next[i] = EquipBombIds[i];
				}
				EquipBombIds = next;
			}
			if (EquipSockets == null || EquipSockets.Length < EquipSlotCount)
			{
				ushort[] next = new ushort[EquipSlotCount];
				if (EquipSockets != null)
				{
					int n = Math.Min(EquipSockets.Length, EquipSlotCount);
					for (int i = 0; i < n; i++) next[i] = EquipSockets[i];
				}
				EquipSockets = next;
			}
			if (EquipSewIds == null || EquipSewIds.Length < EquipSlotCount)
			{
				ushort[] next = new ushort[EquipSlotCount];
				if (EquipSewIds != null)
				{
					int n = Math.Min(EquipSewIds.Length, EquipSlotCount);
					for (int i = 0; i < n; i++) next[i] = EquipSewIds[i];
				}
				EquipSewIds = next;
			}
			if (SkillIDs == null || SkillIDs.Length < SkillSlotCount)
			{
				ushort[] next = new ushort[SkillSlotCount];
				if (SkillIDs != null)
				{
					int n = Math.Min(SkillIDs.Length, SkillSlotCount);
					for (int i = 0; i < n; i++) next[i] = SkillIDs[i];
				}
				SkillIDs = next;
			}
			if (SkillLvs == null || SkillLvs.Length < SkillSlotCount)
			{
				byte[] next = new byte[SkillSlotCount];
				for (int i = 0; i < SkillSlotCount; i++)
				{
					next[i] = (SkillLvs != null && i < SkillLvs.Length && SkillLvs[i] > 0) ? SkillLvs[i] : (byte)1;
				}
				SkillLvs = next;
			}
			if (SkillExps == null || SkillExps.Length < SkillSlotCount)
			{
				uint[] next = new uint[SkillSlotCount];
				if (SkillExps != null)
				{
					int n = Math.Min(SkillExps.Length, SkillSlotCount);
					for (int i = 0; i < n; i++) next[i] = SkillExps[i];
				}
				SkillExps = next;
			}
		}

		public ushort GetEquipId(int slotIndex)
		{
			if (EquipIds == null || slotIndex < 0 || slotIndex >= EquipIds.Length || slotIndex >= EquipSlotCount) return 0;
			return EquipIds[slotIndex];
		}

		public byte GetEquipDamage(int slotIndex)
		{
			if (EquipDamages == null || slotIndex < 0 || slotIndex >= EquipDamages.Length || slotIndex >= EquipSlotCount) return 0;
			return EquipDamages[slotIndex];
		}

		public bool SetEquip(byte equipSlot, ushort itemId, byte damage)
		{
			return SetEquip(equipSlot, itemId, damage, 0, 0, 0, 0);
		}

		public bool SetEquip(byte equipSlot, ushort itemId, byte damage, byte forge, byte bombId, ushort socketId, ushort sewId)
		{
			if (equipSlot < 1 || equipSlot > EquipSlotCount) return false;
			EnsureArrays();
			int idx = equipSlot - 1;
			EquipIds[idx] = itemId;
			EquipDamages[idx] = (itemId == 0) ? (byte)0 : damage;
			EquipForges[idx] = (itemId == 0) ? (byte)0 : forge;
			EquipBombIds[idx] = (itemId == 0) ? (byte)0 : bombId;
			EquipSockets[idx] = (itemId == 0) ? (ushort)0 : socketId;
			EquipSewIds[idx] = (itemId == 0) ? (ushort)0 : sewId;
			return true;
		}

		public ushort GetSkillId(int idx)
		{
			if (SkillIDs == null || idx < 0 || idx >= SkillIDs.Length || idx >= SkillSlotCount) return 0;
			return SkillIDs[idx];
		}

		public byte GetSkillLevel(int idx)
		{
			if (SkillLvs == null || idx < 0 || idx >= SkillLvs.Length || idx >= SkillSlotCount) return 1;
			return (SkillLvs[idx] == 0) ? (byte)1 : SkillLvs[idx];
		}

		public uint GetSkillExp(int idx)
		{
			if (SkillExps == null || idx < 0 || idx >= SkillExps.Length || idx >= SkillSlotCount) return 0u;
			return SkillExps[idx];
		}

		public void RecalcEquipBonuses(PhxItemDat itemDat)
		{
			EnsureArrays();
			long hp = 0L;
			long sp = 0L;
			long atk = 0L;
			long def = 0L;
			long matk = 0L;
			long mdef = 0L;
			long spd = 0L;
			Game.Code.EquipSetBonusResult setBonus = Game.Code.EquipmentSetHelper.EvaluatePet(this);

			if (itemDat != null && itemDat.Count > 0 && EquipIds != null)
			{
				int equipCount = Math.Min(EquipSlotCount, EquipIds.Length);
				for (int i = 0; i < equipCount; i++)
				{
					ushort iid = EquipIds[i];
					if (iid == 0) continue;
					PhxItemInfo info = itemDat.GetItemByID(iid);
					if (info == null || info.ItemID == 0 || info.StatusType == null || info.StatusUp == null) continue;

					byte forge = (EquipForges != null && i < EquipForges.Length) ? EquipForges[i] : (byte)0;
					ushort socketId = (EquipSockets != null && i < EquipSockets.Length) ? EquipSockets[i] : (ushort)0;

					int posStatSlots = 0;
					int stLen = Math.Min(info.StatusType.Length, info.StatusUp.Length);
					for (int j = 0; j < stLen; j++)
					{
						ushort st = info.StatusType[j];
						if ((st == 207 || st == 208 || st == 210 || st == 211 || st == 214 || st == 215 || st == 216) && info.StatusUp[j] > 100)
						{
							posStatSlots++;
						}
					}
					int forgePerStat = (forge > 0) ? ((posStatSlots <= 1) ? ((int)forge * 2) : (int)forge) : 0;

					for (int j = 0; j < 2 && j < stLen; j++)
					{
						if (info.StatusUp[j] <= 0) continue;
						long bonus = (long)info.StatusUp[j] - 100L;
						if (forgePerStat > 0 && bonus > 0L)
						{
							bonus += (long)forgePerStat;
						}
						switch (info.StatusType[j])
						{
							case 207: hp += bonus; break;
							case 208: sp += bonus; break;
							case 210: atk += bonus; break;
							case 211: def += bonus; break;
							case 214: spd += bonus; break;
							case 215: matk += bonus; break;
							case 216: mdef += bonus; break;
						}
					}

					// Forge passive bonuses (136: Friendship/Cute/Naughty/Kind Brooch MaxHP +30/forge when undamaged;
					// 182: MaxHP +2/forge cap 200; 172: SPD +1/2forge cap 50; 184: non-zero native stats +1/2forge cap 50)
					if (forge > 0)
					{
						byte spStatus = itemDat.GetSpecialStatus(iid);
						if (spStatus == 0 && Game.Code.Item.SpecialStatusResolver != null)
						{
							spStatus = Game.Code.Item.SpecialStatusResolver(iid);
						}
						if (GetEquipDamage(i) < 100 && GetFriendshipBroochItemBonusPct(iid, spStatus) > 0)
						{
							hp += (long)forge * 30L;
						}
						if (spStatus == 182)
						{
							hp += Math.Min(200, (int)forge * 2);
						}
						else if (spStatus == 172)
						{
							spd += Math.Min(50, (int)forge / 2);
						}
						else if (spStatus == 184)
						{
							int extra = Math.Min(50, (int)forge / 2);
							if (extra > 0)
							{
								bool addHp = false, addSp = false, addAtk = false, addDef = false, addSpd = false, addMatk = false, addMdef = false;
								for (int j = 0; j < stLen; j++)
								{
									if (info.StatusUp[j] == 0 || info.StatusUp[j] == 100) continue;
									switch (info.StatusType[j])
									{
										case 207: addHp = true; break;
										case 208: addSp = true; break;
										case 210: addAtk = true; break;
										case 211: addDef = true; break;
										case 214: addSpd = true; break;
										case 215: addMatk = true; break;
										case 216: addMdef = true; break;
									}
								}
								if (addHp) hp += extra;
								if (addSp) sp += extra;
								if (addAtk) atk += extra;
								if (addDef) def += extra;
								if (addSpd) spd += extra;
								if (addMatk) matk += extra;
								if (addMdef) mdef += extra;
							}
						}
					}

					if (socketId != 0)
					{
						PhxItemInfo jewel = itemDat.GetItemByID(socketId);
						if (jewel != null && jewel.StatusType != null && jewel.StatusUp != null)
						{
							int socketMult = (setBonus.DoubleSocketStats && GetEquipDamage(i) < 100 && setBonus.IsDoubleSocketItem(iid)) ? 2 : 1;
							bool appliedDirect = false;
							int jLen = Math.Min(jewel.StatusType.Length, jewel.StatusUp.Length);
							for (int j = 0; j < jLen; j++)
							{
								if (jewel.StatusUp[j] > 100)
								{
									long jBonus = ((long)jewel.StatusUp[j] - 100L) * (long)socketMult;
									switch (jewel.StatusType[j])
									{
										case 207: hp += jBonus; appliedDirect = true; break;
										case 208: sp += jBonus; appliedDirect = true; break;
										case 210: atk += jBonus; appliedDirect = true; break;
										case 211: def += jBonus; appliedDirect = true; break;
										case 214: spd += jBonus; appliedDirect = true; break;
										case 215: matk += jBonus; appliedDirect = true; break;
										case 216: mdef += jBonus; appliedDirect = true; break;
									}
								}
							}
							if (!appliedDirect && jewel.ItemType == 52)
							{
								byte[] combatStats = new byte[5] { 210, 211, 214, 215, 216 };
								int posCount = 0;
								int firstPosIdx = -1;
								bool[] hasPos = new bool[5];
								for (int ci = 0; ci < combatStats.Length; ci++)
								{
									for (int j = 0; j < stLen; j++)
									{
										if (info.StatusType[j] == combatStats[ci] && info.StatusUp[j] > 100)
										{
											hasPos[ci] = true;
											if (firstPosIdx < 0) firstPosIdx = ci;
											posCount++;
											break;
										}
									}
								}
								int totalPts = Math.Max(1, (int)jewel.rank) * 2 * socketMult;
								if (posCount > 0)
								{
									int per = totalPts / posCount;
									int rem = totalPts % posCount;
									for (int ci = 0; ci < combatStats.Length; ci++)
									{
										if (!hasPos[ci]) continue;
										int add = per + ((ci == firstPosIdx) ? rem : 0);
										switch (combatStats[ci])
										{
											case 210: atk += add; break;
											case 211: def += add; break;
											case 214: spd += add; break;
											case 215: matk += add; break;
											case 216: mdef += add; break;
										}
									}
								}
								else
								{
									atk += totalPts;
								}
							}
						}
					}
				}
			}

			hp += (long)setBonus.MaxHp;
			sp += (long)setBonus.MaxSp;
			atk += (long)setBonus.Atk;
			def += (long)setBonus.Def;
			matk += (long)setBonus.Matk;
			mdef += (long)setBonus.Mdef;
			spd += (long)setBonus.Spd;

			EquipMaxHP = ClampStatInt(hp, int.MinValue);
			EquipMaxSP = ClampStatInt(sp, int.MinValue);
			EquipAtk = ClampStatInt(atk, int.MinValue);
			EquipDef = ClampStatInt(def, int.MinValue);
			EquipMatk = ClampStatInt(matk, int.MinValue);
			EquipMdef = ClampStatInt(mdef, int.MinValue);
			EquipSpd = ClampStatInt(spd, int.MinValue);

			if (CurHP < 0) CurHP = 0;
			if (CurHP > FullHP) CurHP = FullHP;
			if (CurSP < 0) CurSP = 0;
			if (CurSP > FullSP) CurSP = FullSP;
		}

		public int RawHP
		{
			get
			{
				int effLv = (int)Level + (Reborn ? 100 : 0);
				double raw = Math.Pow(effLv, 0.35) * (double)Con * 2.0 + (double)effLv + (double)Con * 2.0;
				long total = (long)Math.Round(raw) + 180L;
				return ClampStatInt(total, 20);
			}
		}

		public int RawSP
		{
			get
			{
				int effLv = (int)Level + (Reborn ? 100 : 0);
				double raw = Math.Pow(effLv, 0.30) * (double)Wis * 3.2 + (double)effLv + (double)Wis * 2.0;
				long total = (long)Math.Round(raw) + 94L;
				return ClampStatInt(total, 10);
			}
		}

		public int RawAtk
		{
			get { return ApplyRebornBonus(Math.Max(5L, (long)Str * 2L + (long)Level * 2L + 5L)); }
		}

		public int RawDef
		{
			get { return ApplyRebornBonus(Math.Max(3L, (long)Con * 2L + (long)Level + 3L)); }
		}

		public int RawMatk
		{
			get { return ApplyRebornBonus(Math.Max(5L, (long)Int * 2L + (long)Level * 2L + 5L)); }
		}

		public int RawMdef
		{
			get { return ApplyRebornBonus(Math.Max(3L, (long)Wis * 2L + (long)Level + 3L)); }
		}

		public int RawSpd
		{
			get { return ApplyRebornBonus(Math.Max(2L, (long)Agi * 2L + (long)Level + 2L)); }
		}

		public int FullHP
		{
			get { return ClampStatInt((long)RawHP + (long)EquipMaxHP, 20); }
		}

		public int FullSP
		{
			get { return ClampStatInt((long)RawSP + (long)EquipMaxSP, 10); }
		}

		public static int GetFriendshipBroochItemBonusPct(ushort itemId, byte specialStatus)
		{
			if (itemId == 0) return 0;
			if (itemId >= 25821 && itemId <= 25831) return 30;
			if (itemId >= 25810 && itemId <= 25820) return 20;
			if (itemId >= 25799 && itemId <= 25809) return 10;
			if (itemId == 25207 || itemId == 25635) return 100;
			if (specialStatus == 136) return 100;
			return 0;
		}

		public int GetFriendshipBroochBonusPct()
		{
			if (Amity < 100 || EquipIds == null) return 0;
			int bestPct = 0;
			int len = Math.Min(EquipSlotCount, EquipIds.Length);
			for (int i = 0; i < len; i++)
			{
				ushort iid = EquipIds[i];
				if (iid == 0 || GetEquipDamage(i) >= 100) continue;
				byte spStatus = (Game.Code.Item.SpecialStatusResolver != null)
					? Game.Code.Item.SpecialStatusResolver(iid)
					: (byte)0;
				int pct = GetFriendshipBroochItemBonusPct(iid, spStatus);
				if (pct > bestPct) bestPct = pct;
			}
			return bestPct;
		}

		public int FullAtk
		{
			get
			{
				int baseFull = ClampStatInt((long)RawAtk + (long)EquipAtk, 5);
				int broochPct = GetFriendshipBroochBonusPct();
				if (broochPct > 0)
				{
					return ClampStatInt(((long)baseFull * (100L + (long)broochPct) + 50L) / 100L, 5);
				}
				return baseFull;
			}
		}

		public int FullDef
		{
			get { return ClampStatInt((long)RawDef + (long)EquipDef, 3); }
		}

		public int FullMatk
		{
			get
			{
				int baseFull = ClampStatInt((long)RawMatk + (long)EquipMatk, 5);
				int broochPct = GetFriendshipBroochBonusPct();
				if (broochPct > 0)
				{
					return ClampStatInt(((long)baseFull * (100L + (long)broochPct) + 50L) / 100L, 5);
				}
				return baseFull;
			}
		}

		public int FullMdef
		{
			get { return ClampStatInt((long)RawMdef + (long)EquipMdef, 3); }
		}

		public int FullSpd
		{
			get
			{
				int windSpdBonus = 0;
				if (Element == Affinity.Wind && EquipIds != null)
				{
					int windPct = 0;
					int len = Math.Min(EquipSlotCount, EquipIds.Length);
					for (int i = 0; i < len; i++)
					{
						ushort iid = EquipIds[i];
						if (iid == 0 || GetEquipDamage(i) >= 100) continue;
						bool isWindAccessory = (iid == 25210 || iid == 25211 ||
							(Game.Code.Item.SpecialStatusResolver != null && Game.Code.Item.SpecialStatusResolver(iid) == 138));
						if (isWindAccessory)
						{
							windPct += (iid == 25211) ? 25 : 15;
						}
					}
					if (windPct > 40) windPct = 40;
					if (windPct > 0)
					{
						windSpdBonus = Math.Max(1, (int)Math.Round((double)Math.Max(1, RawSpd) * (double)windPct / 100.0));
					}
				}
				return ClampStatInt((long)RawSpd + (long)EquipSpd + (long)windSpdBonus, 2);
			}
		}

		public byte ApplyDeathPenalty(byte amityLoss = DefaultDeathAmityPenalty)
		{
			CurHP = 0;
			byte before = ClampAmity();
			int next = (int)before - (int)amityLoss;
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
			long nextSp = (long)SkillPoints + (long)bonusSp;
			SkillPoints = (nextSp > (long)ushort.MaxValue) ? ushort.MaxValue : (ushort)nextSp;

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
			for (int i = 0; i < EquipSlotCount; i++)
			{
				if (EquipIds != null && i < EquipIds.Length && EquipIds[i] > 0)
				{
					if (sb.Length > 0) sb.Append(',');
					byte dmg = (EquipDamages != null && i < EquipDamages.Length) ? EquipDamages[i] : (byte)0;
					byte forge = (EquipForges != null && i < EquipForges.Length) ? EquipForges[i] : (byte)0;
					ushort socket = (EquipSockets != null && i < EquipSockets.Length) ? EquipSockets[i] : (ushort)0;
					byte bomb = (EquipBombIds != null && i < EquipBombIds.Length) ? EquipBombIds[i] : (byte)0;
					ushort sew = (EquipSewIds != null && i < EquipSewIds.Length) ? EquipSewIds[i] : (ushort)0;
					if (forge > 0 || socket > 0 || bomb > 0 || sew > 0)
					{
						sb.AppendFormat("{0}:{1}:{2}:{3}:{4}:{5}:{6}", i + 1, EquipIds[i], dmg, forge, socket, bomb, sew);
					}
					else
					{
						sb.AppendFormat("{0}:{1}:{2}", i + 1, EquipIds[i], dmg);
					}
				}
			}
			return sb.ToString();
		}

		public void DeserializeEquips(string raw)
		{
			EquipIds = new ushort[6];
			EquipDamages = new byte[6];
			EquipForges = new byte[6];
			EquipBombIds = new byte[6];
			EquipSockets = new ushort[6];
			EquipSewIds = new ushort[6];
			if (string.IsNullOrEmpty(raw)) return;
			string[] parts = raw.Split(',');
			for (int i = 0; i < parts.Length; i++)
			{
				string[] cols = parts[i].Split(':');
				if (cols.Length < 2) continue;
				byte slot;
				ushort iid;
				byte dmg = 0;
				byte forge = 0;
				ushort socket = 0;
				byte bomb = 0;
				ushort sew = 0;
				if (!byte.TryParse(cols[0], out slot) || slot < 1 || slot > 6) continue;
				if (!ushort.TryParse(cols[1], out iid) || iid == 0) continue;
				if (cols.Length >= 3) byte.TryParse(cols[2], out dmg);
				if (cols.Length >= 4) byte.TryParse(cols[3], out forge);
				if (cols.Length >= 5) ushort.TryParse(cols[4], out socket);
				if (cols.Length >= 6) byte.TryParse(cols[5], out bomb);
				if (cols.Length >= 7) ushort.TryParse(cols[6], out sew);
				int idx = slot - 1;
				EquipIds[idx] = iid;
				EquipDamages[idx] = dmg;
				EquipForges[idx] = forge;
				EquipSockets[idx] = socket;
				EquipBombIds[idx] = bomb;
				EquipSewIds[idx] = sew;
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
			if (Level < 1) Level = 1;
			if (Level > MaxLevel) Level = MaxLevel;
			if (TotalExp < 0L) TotalExp = 0L;
			if (Level > 1)
			{
				long floor = ExpForLevel(Level, Reborn);
				if (TotalExp < floor)
				{
					TotalExp = floor;
				}
			}
		}

		/// <summary>
		/// Deterministic Sainte-Lague (Webster) apportionment for pet level-up stat deltas.
		/// Guarantees every stat delta >= 0, exact per-level total (3 base / 5 reborn),
		/// zero DB schema changes, and convergence within <= 1 point of Npc.dat proportions.
		/// </summary>
		public static int[] ComputeLevelUpStatDelta(ushort npcId, int newLevel, bool reborn)
		{
			int[] delta = new int[5];
			if (newLevel <= 1)
			{
				return delta;
			}
			int ptsPerLevel = reborn ? RebornPointsPerLevel : BasePointsPerLevel;
			int[] weights = new int[] { 1, 1, 1, 1, 1 };
			PetGrowthWeightsResolver resolver = ResolveGrowthWeightsFunc;
			if (resolver != null && npcId > 0)
			{
				int rStr, rCon, rInt, rWis, rAgi;
				if (resolver(npcId, out rStr, out rCon, out rInt, out rWis, out rAgi))
				{
					int wStr = Math.Max(0, rStr);
					int wCon = Math.Max(0, rCon);
					int wInt = Math.Max(0, rInt);
					int wWis = Math.Max(0, rWis);
					int wAgi = Math.Max(0, rAgi);
					long sumW = (long)wStr + (long)wCon + (long)wInt + (long)wWis + (long)wAgi;
					if (sumW > 0L)
					{
						weights[0] = wStr;
						weights[1] = wCon;
						weights[2] = wInt;
						weights[3] = wWis;
						weights[4] = wAgi;
					}
				}
			}
			int startSeat = (newLevel - 2) * ptsPerLevel;
			int endSeat = (newLevel - 1) * ptsPerLevel;
			int[] assigned = new int[5];
			for (int seat = 1; seat <= endSeat; seat++)
			{
				int best = 0;
				for (int i = 1; i < 5; i++)
				{
					long lhs = (long)weights[i] * (2L * (long)assigned[best] + 1L);
					long rhs = (long)weights[best] * (2L * (long)assigned[i] + 1L);
					if (lhs > rhs || (lhs == rhs && weights[i] > weights[best]))
					{
						best = i;
					}
				}
				assigned[best]++;
				if (seat > startSeat)
				{
					delta[best]++;
				}
			}
			return delta;
		}

		public bool GainExp(long amount)
		{
			if (amount <= 0L)
			{
				return false;
			}
			SyncExpFloor();
			if (Level >= MaxLevel)
			{
				if (CurHP < 0) CurHP = 0;
				if (CurHP > FullHP) CurHP = FullHP;
				if (CurSP < 0) CurSP = 0;
				if (CurSP > FullSP) CurSP = FullSP;
				return false;
			}
			if (TotalExp > long.MaxValue - amount)
			{
				TotalExp = long.MaxValue;
			}
			else
			{
				TotalExp += amount;
			}
			bool leveled = false;
			while (Level < MaxLevel && TotalExp >= ExpForLevel(Level + 1, Reborn))
			{
				Level++;
				leveled = true;
				int[] delta = ComputeLevelUpStatDelta(NpcID, (int)Level, Reborn);
				AddStatClamped(ref Str, delta[0]);
				AddStatClamped(ref Con, delta[1]);
				AddStatClamped(ref Int, delta[2]);
				AddStatClamped(ref Wis, delta[3]);
				AddStatClamped(ref Agi, delta[4]);
				CurHP = FullHP;
				CurSP = FullSP;
			}
			if (CurHP < 0) CurHP = 0;
			if (CurHP > FullHP) CurHP = FullHP;
			if (CurSP < 0) CurSP = 0;
			if (CurSP > FullSP) CurSP = FullSP;
			return leveled;
		}
	}
}
