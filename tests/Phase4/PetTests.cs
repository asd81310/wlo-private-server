#pragma warning disable 168
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using DataBase;
using DataFiles;
using Game;
using Game.Battle;
using Game.Code;
using Network;
using Server;
using Wonderland_Private_Server.ActionCodes;

// Domain: Pet (use dev.ps1 -Suite 4 -TestFilter Pet)
static partial class Phase4Tests
{
	private static bool HasPetStatPacket(List<byte[]> pkts, byte slot, byte statId, uint expectedVal, uint expectedParam4)
	{
		if (pkts == null) return false;
		for (int i = 0; i < pkts.Count; i++)
		{
			byte[] b = pkts[i];
			if (b == null || b.Length < 19) continue;
			if (b[4] == 8 && b[5] == 2 && b[6] == 4
				&& BitConverter.ToUInt16(b, 7) == (ushort)slot
				&& b[9] == statId
				&& BitConverter.ToUInt32(b, 11) == expectedVal
				&& BitConverter.ToUInt32(b, 15) == expectedParam4)
			{
				return true;
			}
		}
		return false;
	}

	public static void T52_Pet_DeathAmityPenaltyAndReviveSync(Phase4Ctx c)
	{
		Player p1 = c.P1, p2 = c.P2;
		Console.WriteLine("[Test 52] Pet Death Amity Penalty (Floor 0), Revival (Post-Battle/Item/Inn) & AC 8,2 / AC 19,7 Sync");

		PetData pet1 = PetHelper.CreateByNpcId(14162);
		PetData pet2 = new PetData { NpcID = 12178, Name = "T52Pet2", Level = 10, Con = 10, Wis = 10 };
		pet1.Amity = 2;
		pet1.CurHP = pet1.FullHP;
		pet1.CurSP = pet1.FullSP;
		Assert(p1.AddPet(pet1, false), "Added pet1 to slot 1");
		Assert(p1.AddPet(pet2, false), "Added pet2 to slot 2");
		pet2.CurHP = 0;
		pet2.CurSP = 0;
		Assert(p1.MountPet(1, false) && p1.MountedPetSlot == 1, "Mounted living pet1 in slot 1");

		// 1. Death penalty deducts amity, auto-dismounts mounted pet, sets HP=0, emits AC 8,2
		DrainOutgoingPackets(p1);
		Assert(p1.OnPetDeath(1, 1, true), "OnPetDeath(1, 1) succeeded");
		Assert(pet1.IsDead && pet1.CurHP == 0 && pet1.Amity == 1, "pet1 dead with Amity 2 -> 1");
		Assert(p1.MountedPetSlot == 0, "Mounted pet auto-dismounted on death");
		List<byte[]> deathPkts = DrainOutgoingPackets(p1);
		Assert(HasPetStatPacket(deathPkts, 1, 25, 0u, 0u), "OnPetDeath emitted AC 8,2 statId=25 val=0");

		// 2. Amity floor clamp at 0 (never underflows below 0)
		Assert(p1.OnPetDeath(1, 10, false), "OnPetDeath(1, 10) succeeded");
		Assert(pet1.Amity == 0, "pet1 Amity clamped at 0 without underflow");
		byte lostAtZero = pet1.ApplyDeathPenalty(5);
		Assert(lostAtZero == 0 && pet1.Amity == 0, "ApplyDeathPenalty at Amity=0 lost 0 and stayed 0");

		// 3. Cannot mount a dead pet (direct and via AC 15 sub 11)
		Assert(!p1.MountPet(1, false) && p1.MountedPetSlot == 0, "MountPet rejected dead pet1");
		AC15 ac15 = new AC15();
		RecievePacket mountDeadPkt = new RecievePacket(new byte[] { 244, 68, 3, 0, 15, 11, 1 });
		mountDeadPkt.Unpack8();
		ac15.ProcessPkt(p1, mountDeadPkt);
		Assert(p1.MountedPetSlot == 0, "AC15 sub=11 rejected mounting dead pet1");

		// 4. Revival mode A: post-battle default (hpAmount=0 -> FullHP/4)
		pet1.CurSP = 5;
		DrainOutgoingPackets(p1);
		Assert(p1.RevivePet(1, 0, 0, false, true), "Post-battle RevivePet(1, 0, 0) succeeded");
		int expectedQuarterHp = Math.Max(1, pet1.FullHP / 4);
		Assert(!pet1.IsDead && pet1.CurHP == expectedQuarterHp && pet1.CurSP == 5,
			"Post-battle revive restored CurHP=" + pet1.CurHP + " (expected " + expectedQuarterHp + ") and preserved CurSP=5");
		List<byte[]> postBattlePkts = DrainOutgoingPackets(p1);
		Assert(HasPetStatPacket(postBattlePkts, 1, 25, (uint)pet1.CurHP, 0u)
			&& HasPetStatPacket(postBattlePkts, 1, 26, (uint)pet1.CurSP, 0u),
			"Post-battle RevivePet emitted AC 8,2 HP & SP sync");

		// 5. Revival mode B: item restore (specific HP & SP)
		pet1.CurHP = 0;
		pet1.CurSP = 2;
		DrainOutgoingPackets(p1);
		Assert(p1.RevivePet(1, 30, 15, false, true), "Item RevivePet(1, 30, 15) succeeded");
		int expectedItemHp = Math.Min(pet1.FullHP, 30);
		int expectedItemSp = Math.Min(pet1.FullSP, 17);
		Assert(pet1.CurHP == expectedItemHp && pet1.CurSP == expectedItemSp,
			"Item revive restored CurHP=" + pet1.CurHP + " CurSP=" + pet1.CurSP);
		List<byte[]> itemPkts = DrainOutgoingPackets(p1);
		Assert(HasPetStatPacket(itemPkts, 1, 25, (uint)pet1.CurHP, 0u)
			&& HasPetStatPacket(itemPkts, 1, 26, (uint)pet1.CurSP, 0u),
			"Item RevivePet emitted AC 8,2 HP & SP sync");

		// 6. Revival mode C: inn full restore (all pets)
		DrainOutgoingPackets(p1);
		int restoredCnt = p1.ReviveAllPets(true, true);
		Assert(restoredCnt == 2, "ReviveAllPets restored 2 pets");
		Assert(pet1.CurHP == pet1.FullHP && pet1.CurSP == pet1.FullSP, "pet1 fully restored");
		Assert(pet2.CurHP == pet2.FullHP && pet2.CurSP == pet2.FullSP, "pet2 fully restored from 0/0");
		List<byte[]> innPkts = DrainOutgoingPackets(p1);
		Assert(HasPetStatPacket(innPkts, 1, 25, (uint)pet1.FullHP, 0u)
			&& HasPetStatPacket(innPkts, 2, 25, (uint)pet2.FullHP, 0u)
			&& HasPetStatPacket(innPkts, 2, 26, (uint)pet2.FullSP, 0u),
			"ReviveAllPets emitted AC 8,2 HP/SP sync for all slots");

		// 7. AC19 sub=2 rest broadcasts AC 19,7 (FUN_007fdcd0) to other players on the same map
		GenericMap gm = new GenericMap(12000);
		gm.Warp_In(TeleportType.Login, p1, new Game.Maps.WarpData { DstMap = 12000, DstX_Axis = 500, DstY_Axis = 500 }, 0);
		gm.Warp_In(TeleportType.Login, p2, new Game.Maps.WarpData { DstMap = 12000, DstX_Axis = 520, DstY_Axis = 500 }, 0);
		p1.SetActivePet(1, false);
		DrainOutgoingPackets(p1);
		DrainOutgoingPackets(p2);

		AC19 ac19 = new AC19();
		RecievePacket restPkt = new RecievePacket(new byte[] { 244, 68, 2, 0, 19, 2 });
		restPkt.Unpack8();
		ac19.ProcessPkt(p1, restPkt);
		Assert(p1.ActivePetSlot == 0, "AC19 sub=2 rested active pet");
		List<byte[]> p1RestPkts = DrainOutgoingPackets(p1);
		List<byte[]> p2RestPkts = DrainOutgoingPackets(p2);
		bool p1Got19_2 = p1RestPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 19 && b[5] == 2; });
		bool p2Got19_7 = p2RestPkts.Exists(delegate(byte[] b)
		{
			return b.Length >= 10 && b[4] == 19 && b[5] == 7 && BitConverter.ToUInt32(b, 6) == p1.CharID;
		});
		Assert(p1Got19_2, "Owner received AC 19,2 on pet rest");
		Assert(p2Got19_7, "Other map player p2 received AC 19,7 with p1.CharID");
	}

	public static void T53_Pet_PerformPetRebornAndStatBonuses(Phase4Ctx c)
	{
		Player p1 = c.P1;
		CharacterDataBase cdb = c.Cdb;
		Console.WriteLine("[Test 53] Pet PerformPetReborn Conditions, Stat Bonuses, AC 8,2 Sync, OnPlayerDirty & DB Round-Trip");

		PetData pet = PetHelper.CreateByNpcId(14162);
		pet.Level = 99;
		pet.TotalExp = PetData.ExpForLevel(99);
		pet.Str = 60;
		pet.Con = 60;
		pet.Int = 40;
		pet.Wis = 40;
		pet.Agi = 50;
		pet.SkillPoints = 10;
		Assert(p1.AddPet(pet, false), "Added pet to slot 1");

		// 1. Precondition checks: invalid slot, level below threshold, invalid job
		Assert(!p1.PerformPetReborn(0, (byte)RebornJob.Warrior), "Rejected invalid slot 0");
		Assert(!p1.PerformPetReborn(2, (byte)RebornJob.Warrior), "Rejected empty slot 2");
		Assert(!p1.PerformPetReborn(1, (byte)RebornJob.Warrior), "Rejected pet below RebornMinLevel (Lv.99)");
		Assert(!pet.CanReborn(), "CanReborn() == false at Lv.99");

		pet.Level = 104;
		pet.TotalExp = PetData.ExpForLevel(104);
		Assert(pet.CanReborn(), "CanReborn() == true at Lv.104");
		Assert(!p1.PerformPetReborn(1, 99), "Rejected out-of-range targetJob=99");

		// Snapshot baseline stats before rebirth
		ushort strBefore = pet.Str;
		ushort conBefore = pet.Con;
		ushort spBefore = pet.SkillPoints;

		// Hook OnPlayerDirty temporarily
		bool dirtyCalled = false;
		uint dirtyCid = 0u;
		Action<uint, Player> prevDirty = Player.OnPlayerDirty;
		Player.OnPlayerDirty = delegate(uint cid, Player pl)
		{
			dirtyCalled = true;
			dirtyCid = cid;
			if (prevDirty != null) prevDirty(cid, pl);
		};

		try
		{
			DrainOutgoingPackets(p1);
			Assert(p1.PerformPetReborn(1, (byte)RebornJob.Warrior), "PerformPetReborn(1, Warrior) succeeded");
			Assert(pet.Reborn && pet.Job == (byte)RebornJob.Warrior, "Reborn=true and Job=Warrior(2)");
			Assert(pet.Level == 1 && pet.TotalExp == 0L, "Level reset to 1 and TotalExp reset to 0");
			Assert(pet.SkillPoints == (ushort)(spBefore + PetData.RebornBonusSkillPoints + 2),
				"SkillPoints gained +50 base +2 level bonus (got " + pet.SkillPoints + ")");
			Assert(pet.Str == (ushort)(strBefore + PetData.RebornBaseStatBonus)
				&& pet.Con == (ushort)(conBefore + PetData.RebornBaseStatBonus),
				"Retained base stats with reborn bonus (+5)");
			Assert(pet.CurHP == pet.FullHP && pet.CurSP == pet.FullSP, "Reborn pet restored to FullHP/FullSP");
			Assert(dirtyCalled && dirtyCid == c.Cid1, "OnPlayerDirty triggered for owner CharID");

			// Verify reborn derived stat bonus (+20%) vs identical non-reborn pet
			PetData nonReborn = new PetData();
			nonReborn.Level = pet.Level;
			nonReborn.Str = pet.Str;
			nonReborn.Con = pet.Con;
			nonReborn.Int = pet.Int;
			nonReborn.Wis = pet.Wis;
			nonReborn.Agi = pet.Agi;
			nonReborn.Reborn = false;
			Assert(pet.RawHP > nonReborn.RawHP && pet.RawAtk > nonReborn.RawAtk && pet.RawSpd > nonReborn.RawSpd,
				"Reborn pet derived stats exceed non-reborn baseline (HP " + pet.RawHP + " > " + nonReborn.RawHP + ")");

			// Verify AC 8,2 sync packets emitted
			List<byte[]> rebPkts = DrainOutgoingPackets(p1);
			Assert(HasPetStatPacket(rebPkts, 1, 35, 1u, 0u), "AC 8,2 synced Level=1");
			Assert(HasPetStatPacket(rebPkts, 1, 36, 0u, 0u), "AC 8,2 synced TotalExp=0");
			Assert(HasPetStatPacket(rebPkts, 1, 38, (uint)pet.SkillPoints, 0u), "AC 8,2 synced SkillPoints");
			Assert(HasPetStatPacket(rebPkts, 1, 25, (uint)pet.CurHP, 0u), "AC 8,2 synced CurHP");

			// Reject second rebirth
			pet.Level = 120;
			Assert(!pet.CanReborn() && !p1.PerformPetReborn(1, (byte)RebornJob.Knight), "Rejected second rebirth");

			// Reset to Lv.1 and verify reborn GainExp grants +5 total stats per level (non-reborn +3) with no negative deltas
			pet.Level = 1;
			pet.TotalExp = 0L;
			ushort s0 = pet.Str, c0 = pet.Con, i0 = pet.Int, w0 = pet.Wis, a0 = pet.Agi;
			Assert(pet.GainExp(PetData.ExpForLevel(2, true)) && pet.Level == 2, "Reborn pet leveled 1 -> 2");
			int rebGainSum = (pet.Str - s0) + (pet.Con - c0) + (pet.Int - i0) + (pet.Wis - w0) + (pet.Agi - a0);
			Assert(pet.Str >= s0 && pet.Con >= c0 && pet.Int >= i0 && pet.Wis >= w0 && pet.Agi >= a0 && rebGainSum == PetData.RebornPointsPerLevel,
				"Reborn pet gained exact +5 total stats on level-up with non-negative deltas (got " + rebGainSum + ")");
			PetData baseGrowthPet = new PetData();
			baseGrowthPet.Level = 1;
			baseGrowthPet.TotalExp = 0L;
			baseGrowthPet.Reborn = false;
			ushort bs0 = baseGrowthPet.Str, bc0 = baseGrowthPet.Con, bi0 = baseGrowthPet.Int, bw0 = baseGrowthPet.Wis, ba0 = baseGrowthPet.Agi;
			Assert(baseGrowthPet.GainExp(PetData.ExpForLevel(2, false)) && baseGrowthPet.Level == 2, "Non-reborn pet leveled 1 -> 2");
			int baseGainSum = (baseGrowthPet.Str - bs0) + (baseGrowthPet.Con - bc0) + (baseGrowthPet.Int - bi0) + (baseGrowthPet.Wis - bw0) + (baseGrowthPet.Agi - ba0);
			Assert(baseGrowthPet.Str >= bs0 && baseGrowthPet.Con >= bc0 && baseGrowthPet.Int >= bi0 && baseGrowthPet.Wis >= bw0 && baseGrowthPet.Agi >= ba0 && baseGainSum == PetData.BasePointsPerLevel,
				"Non-reborn pet gained exact +3 total stats on level-up with non-negative deltas (got " + baseGainSum + ")");

			// Verify client-aligned EXP curve (FUN_00762e30) & SyncExpFloor preventing negative -xx% EXP
			Assert(PetData.ExpForLevel(2, false) == 20L && PetData.ExpForLevel(18, false) > 35000L,
				"PetData.ExpForLevel matches aLogin.exe FUN_00762e30 curve");
			PetData legacyPet = new PetData();
			legacyPet.Level = 18;
			legacyPet.TotalExp = 12800L; // Old quadratic formula caused negative -xx% in client
			legacyPet.SyncExpFloor();
			Assert(legacyPet.TotalExp == PetData.ExpForLevel(18, false),
				"SyncExpFloor repaired legacy pet TotalExp to >= client Lv.18 floor");
			Assert(BattleManager.GetAnimWaitMs(15205, true) >= 3500 && BattleManager.GetAnimWaitMs(10001, true) >= 3000,
				"BattleManager.GetAnimWaitMs gives sufficient time for skill/killing-blow animations before battle exit");

			// DB round-trip via SavePets / LoadPets
			Assert(cdb.SavePets(c.Cid1, p1.GetPetsSnapshot()), "SavePets persisted reborn pet");
			List<PetData> loaded = cdb.LoadPets(c.Cid1);
			Assert(loaded != null && loaded.Count == 1, "LoadPets returned 1 reborn pet");
			PetData lp = loaded[0];
			Assert(lp.Reborn && lp.Job == (byte)RebornJob.Warrior && lp.Level == 2 && lp.SkillPoints == pet.SkillPoints,
				"DB round-trip preserved Reborn/Job/Level/SkillPoints");
		}
		finally
		{
			Player.OnPlayerDirty = prevDirty;
		}
	}

	public static void T54_Pet_AddSkillExpOverflowClampAndDbRoundTrip(Phase4Ctx c)
	{
		Player p1 = c.P1;
		CharacterDataBase cdb = c.Cdb;
		Console.WriteLine("[Test 54] Pet AddSkillExp Leveling, ulong Overflow Clamp to uint.MaxValue, AC 8,2 Sync & DB Round-Trip");

		PetData pet = PetHelper.CreateByNpcId(14162);
		pet.SkillIDs = new ushort[] { 11016, 11042, 0 };
		pet.SkillLvs = new byte[] { 1, 1, 1 };
		pet.SkillExps = new uint[] { 0u, 0u, 0u };
		Assert(p1.AddPet(pet, false), "Added pet with skills 11016 & 11042");

		// 1. Invalid inputs rejected
		byte outLv;
		uint outExp;
		bool outUp;
		Assert(!pet.AddSkillExp(9999, 10u, SkillDatLoader.CumulativeExpForLevel, SkillDatLoader.GetMaxLevel, out outLv, out outExp, out outUp),
			"Rejected unknown skillId=9999");
		Assert(!pet.AddSkillExp(11016, 0u, SkillDatLoader.CumulativeExpForLevel, SkillDatLoader.GetMaxLevel, out outLv, out outExp, out outUp),
			"Rejected zero exp gain");

		// 2. Normal leveling with SkillDatLoader + AC 8,2 statId=110 & 111 sync
		byte maxLv11016 = SkillDatLoader.GetMaxLevel(11016);
		if (maxLv11016 == 0) maxLv11016 = PetData.DefaultMaxSkillLevel;
		uint reqLv2 = SkillDatLoader.CumulativeExpForLevel(2);
		Assert(reqLv2 > 0u, "SkillDatLoader.CumulativeExpForLevel(2) == " + reqLv2);

		DrainOutgoingPackets(p1);
		Assert(p1.AddPetSkillExp(1, 11016, reqLv2, SkillDatLoader.CumulativeExpForLevel, SkillDatLoader.GetMaxLevel, true),
			"AddPetSkillExp leveled skill 11016 to Lv.2");
		Assert(pet.SkillLvs[0] == 2 && pet.SkillExps[0] == reqLv2,
			"pet skill 11016 is now Lv.2 with exp=" + pet.SkillExps[0]);
		List<byte[]> skPkts = DrainOutgoingPackets(p1);
		Assert(HasPetStatPacket(skPkts, 1, 110, 2u, 11016u), "AC 8,2 emitted statId=110 (level=2, skill=11016)");
		Assert(HasPetStatPacket(skPkts, 1, 111, reqLv2, 11016u), "AC 8,2 emitted statId=111 (exp, skill=11016)");

		// 3. Level up to maxLv and verify cap + subsequent call returns false
		uint reqMax = SkillDatLoader.CumulativeExpForLevel(maxLv11016);
		Assert(p1.AddPetSkillExp(1, 11016, reqMax + 50000u, SkillDatLoader.CumulativeExpForLevel, SkillDatLoader.GetMaxLevel, false),
			"AddPetSkillExp reached maxLv=" + maxLv11016);
		Assert(pet.SkillLvs[0] == maxLv11016 && pet.SkillExps[0] == reqMax,
			"Skill 11016 capped at maxLv=" + maxLv11016 + " and exp=" + reqMax);
		Assert(!p1.AddPetSkillExp(1, 11016, 100u, SkillDatLoader.CumulativeExpForLevel, SkillDatLoader.GetMaxLevel, false),
			"AddPetSkillExp at maxLv returned false");

		// 4. Safe ulong overflow protection & uint.MaxValue clamping (without cumulative cap overwriting)
		pet.SkillLvs[1] = 1;
		pet.SkillExps[1] = uint.MaxValue - 5u;
		Assert(pet.AddSkillExp(11042, 100u, null, delegate(ushort sid) { return (byte)5; }, out outLv, out outExp, out outUp),
			"AddSkillExp near uint.MaxValue succeeded without overflow");
		Assert(outExp == uint.MaxValue && pet.SkillExps[1] == uint.MaxValue && outLv == 5 && outUp,
			"Skill 11042 exp clamped safely to uint.MaxValue (" + pet.SkillExps[1] + ") and reached maxLv=5");

		// 5. SerializeSkills / DeserializeSkills & DB SavePets / LoadPets round-trip
		string serialized = pet.SerializeSkills();
		PetData clone = new PetData();
		clone.DeserializeSkills(serialized);
		Assert(clone.SkillIDs[0] == 11016 && clone.SkillLvs[0] == maxLv11016 && clone.SkillExps[0] == reqMax,
			"SerializeSkills/DeserializeSkills preserved skill 0");
		Assert(clone.SkillIDs[1] == 11042 && clone.SkillLvs[1] == 5 && clone.SkillExps[1] == uint.MaxValue,
			"SerializeSkills/DeserializeSkills preserved uint.MaxValue on skill 1");

		Assert(cdb.SavePets(c.Cid1, p1.GetPetsSnapshot()), "SavePets persisted pet skills");
		List<PetData> loaded = cdb.LoadPets(c.Cid1);
		Assert(loaded != null && loaded.Count == 1, "LoadPets returned 1 pet");
		PetData lp = loaded[0];
		Assert(lp.SkillIDs[0] == 11016 && lp.SkillLvs[0] == maxLv11016 && lp.SkillExps[0] == reqMax,
			"DB round-trip preserved skill 0 level & exp");
		Assert(lp.SkillIDs[1] == 11042 && lp.SkillLvs[1] == 5 && lp.SkillExps[1] == uint.MaxValue,
			"DB round-trip preserved skill 1 uint.MaxValue exp");
	}

	private static RecievePacket BuildAc31ClientPacket(byte sub, params byte[] payload)
	{
		int bodyLen = 2 + (payload != null ? payload.Length : 0);
		byte[] raw = new byte[4 + bodyLen];
		raw[0] = 244;
		raw[1] = 68;
		raw[2] = (byte)(bodyLen & 0xFF);
		raw[3] = (byte)((bodyLen >> 8) & 0xFF);
		raw[4] = 31;
		raw[5] = sub;
		if (payload != null && payload.Length > 0)
		{
			Buffer.BlockCopy(payload, 0, raw, 6, payload.Length);
		}
		RecievePacket rp = new RecievePacket(raw);
		rp.Unpack8();
		return rp;
	}

	private static bool HasAc31UnlockTriplet(List<byte[]> pkts)
	{
		if (pkts == null) return false;
		bool has8 = pkts.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 31 && b[5] == 8; });
		bool has9 = pkts.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 31 && b[5] == 9; });
		bool has12 = pkts.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 31 && b[5] == 12; });
		return has8 && has9 && has12;
	}

	public static void T58_Pet_StorageDepositWithdrawSwapAndDbRoundTrip(Phase4Ctx c)
	{
		Player p1 = c.P1;
		CharacterDataBase cdb = c.Cdb;
		Console.WriteLine("[Test 58] AC31 Pet Storage (10 slots): Battle Guard, Deposit, Batch Load (31,6), Swap, Withdraw & MariaDB Round-Trip");

		AC31 ac31 = new AC31();
		cdb.EnsurePetStorageTableOnce();
		AC31.CleanupPlayer(c.Cid1);
		cdb.SavePetStorage(c.Cid1, null);

		try
		{
			// Prepare 2 pets: petA with reborn/job/skills/equips, petB normal
			PetData petA = PetHelper.CreateByNpcId(14162);
			petA.Name = "PetAlpha";
			petA.Level = 35;
			petA.TotalExp = 54321L;
			petA.Str = 45;
			petA.Con = 40;
			petA.Int = 30;
			petA.Wis = 25;
			petA.Agi = 38;
			petA.CurHP = 210;
			petA.CurSP = 95;
			petA.Amity = 88;
			petA.Reborn = true;
			petA.Job = (byte)RebornJob.Warrior;
			petA.Potential = 7;
			petA.SkillPoints = 42;
			petA.SkillIDs = new ushort[] { 11016, 11042, 0 };
			petA.SkillLvs = new byte[] { 4, 2, 1 };
			petA.SkillExps = new uint[] { 1234u, 567u, 0u };
			petA.EquipIds = new ushort[] { 21001, 22002, 0, 0, 0, 0 };
			petA.EquipDamages = new byte[] { 3, 5, 0, 0, 0, 0 };

			PetData petB = new PetData
			{
				NpcID = 12178,
				Name = "PetBeta",
				Level = 20,
				TotalExp = 8000L,
				Str = 20,
				Con = 22,
				Int = 18,
				Wis = 15,
				Agi = 19,
				Amity = 70
			};
			petB.EquipIds = new ushort[] { 21001, 0, 0, 0, 0, 0 };
			petB.CurHP = petB.FullHP;
			petB.CurSP = petB.FullSP;

			Assert(p1.AddPet(petA, false), "Added petA to party slot 1");
			Assert(p1.AddPet(petB, false), "Added petB to party slot 2");
			Assert(p1.SetActivePet(1, false) && p1.ActivePetSlot == 1, "Set petA active");
			Assert(p1.MountPet(1, false) && p1.MountedPetSlot == 1, "Mounted petA");

			// 1. Battle guard: reject deposit while in battle and still unlock UI
			NpcInfo dummyMob = new NpcInfo();
			dummyMob.NpcID = 17001;
			dummyMob.Name = "StorageGuardMob";
			dummyMob.Level = 1;
			dummyMob.HP = 500;
			dummyMob.SP = 10;
			dummyMob.STR = 1;
			dummyMob.CON = 1;
			dummyMob.AGI = 1;
			List<NpcInfo> mobList = new List<NpcInfo>();
			mobList.Add(dummyMob);
			Assert(BattleManager.StartWildBattle(p1, mobList, 140), "Started battle for AC31 battle guard check");
			DrainOutgoingPackets(p1);
			ac31.ProcessPkt(p1, BuildAc31ClientPacket(3, 1));
			List<byte[]> battlePkts = DrainOutgoingPackets(p1);
			Assert(HasAc31UnlockTriplet(battlePkts), "Battle-guarded AC31 deposit emitted 31,8/9/12 unlock");
			Assert(p1.PetCount == 2 && AC31.GetStorageSnapshot(c.Cid1)[0] == null, "Battle-guarded deposit did not move pet");
			BattleManager.ForceClear(c.Cid1);
			Assert(!BattleManager.IsInBattle(c.Cid1), "Cleared battle state");

			// 2. Deposit (C->S 31,3 petSlot=1): safely dismounts & rests active/mounted petA, moves to storage slot 1
			DrainOutgoingPackets(p1);
			ac31.ProcessPkt(p1, BuildAc31ClientPacket(3, 1));
			List<byte[]> depPkts = DrainOutgoingPackets(p1);
			Assert(p1.MountedPetSlot == 0 && p1.ActivePetSlot == 0, "Deposit safely dismounted and rested petA");
			Assert(p1.PetCount == 1 && p1.GetPet(1) == null && p1.GetPet(2) != null && p1.GetPet(2).NpcID == 12178,
				"Party slot 1 is now empty and petB remained in slot 2");
			PetData[] snapAfterDep = AC31.GetStorageSnapshot(c.Cid1);
			Assert(snapAfterDep[0] != null && snapAfterDep[0].NpcID == 14162 && snapAfterDep[0].Slot == 1,
				"petA stored in storage slot 1");
			bool hasDepAck = depPkts.Exists(delegate(byte[] b)
			{
				return b != null && b.Length >= 8 && b[4] == 31 && b[5] == 3 && b[6] == 1 && b[7] == 1;
			});
			bool hasPetRemove = depPkts.Exists(delegate(byte[] b)
			{
				return b != null && b.Length >= 11 && b[4] == 15 && b[5] == 2 && b[10] == 1;
			});
			Assert(hasDepAck && hasPetRemove && HasAc31UnlockTriplet(depPkts),
				"Deposit emitted 31,3(1,1) + 15,2(slot 1) + 31,8/9/12 unlock");
			bool hasDepRemoveSlot2 = depPkts.Exists(delegate(byte[] b)
			{
				return b != null && b.Length >= 11 && b[4] == 15 && b[5] == 2 && b[10] == 2;
			});
			bool hasDepReAddAny = depPkts.Exists(delegate(byte[] b)
			{
				return b != null && b.Length >= 6 && b[4] == 15 && b[5] == 1;
			});
			Assert(!hasDepRemoveSlot2 && !hasDepReAddAny,
				"Sparse-slot deposit did NOT remove slot 2 or re-add petB");

			// 3. Open & Query (SendPetStorageOpen + C->S 31,1): emits S->C 31,6 batch load before 31,7
			DrainOutgoingPackets(p1);
			AC31.SendPetStorageOpen(p1);
			List<byte[]> openPkts = DrainOutgoingPackets(p1);
			Assert(openPkts.Count == 4
				&& openPkts[0].Length >= 6 + 62 + 8 && openPkts[0][4] == 31 && openPkts[0][5] == 6
				&& openPkts[1].Length >= 6 && openPkts[1][4] == 31 && openPkts[1][5] == 7
				&& openPkts[2].Length >= 6 && openPkts[2][4] == 31 && openPkts[2][5] == 12
				&& openPkts[3].Length >= 6 && openPkts[3][4] == 20 && openPkts[3][5] == 8,
				"SendPetStorageOpen emitted 31,6 batch + 31,7 + 31,12 + 20,8 when storage non-empty");
			byte[] batch = openPkts[0];
			Assert(batch[6] == 1 && BitConverter.ToUInt16(batch, 7) == 14162 && batch[13] == 35
				&& batch[6 + 24] == 88 && batch[6 + 26] == 1
				&& batch[6 + 29] == 8 && batch[6 + 30 + 8 + 15 + 12] == 1 && batch[6 + 30 + 8 + 15 + 12 + 1] == (byte)RebornJob.Warrior
				&& batch[6 + 30 + 8 + 15 + 12 + 2] == 7,
				"S->C 31,6 batch packet matched FUN_007a7cbc offsets (slot/npcId/level/amity/canDeposit=1/nameLen/reborn/job/potential)");

			DrainOutgoingPackets(p1);
			ac31.ProcessPkt(p1, BuildAc31ClientPacket(1));
			List<byte[]> queryPkts = DrainOutgoingPackets(p1);
			Assert(queryPkts.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 31 && b[5] == 6; })
				&& HasAc31UnlockTriplet(queryPkts),
				"C->S 31,1 query emitted 31,6 batch + 31,8/9/12 unlock");

			// 4. MariaDB round-trip: evict AC31 memory cache and reload from charpetstorage
			AC31.CleanupPlayer(c.Cid1);
			PetData[] loadedFromDb = cdb.LoadPetStorage(c.Cid1);
			Assert(loadedFromDb != null && loadedFromDb.Length == 10 && loadedFromDb[0] != null,
				"LoadPetStorage returned 10-slot array with slot 1 populated");
			PetData dbPet = loadedFromDb[0];
			Assert(dbPet.NpcID == 14162 && dbPet.Name == "PetAlpha" && dbPet.Level == 35 && dbPet.TotalExp == 54321L
				&& dbPet.CurHP == 210 && dbPet.CurSP == 95 && dbPet.Str == 45 && dbPet.Con == 40
				&& dbPet.Int == 30 && dbPet.Wis == 25 && dbPet.Agi == 38 && dbPet.Amity == 88
				&& dbPet.Reborn && dbPet.Job == (byte)RebornJob.Warrior && dbPet.Potential == 7 && dbPet.SkillPoints == 42
				&& dbPet.SkillIDs[0] == 11016 && dbPet.SkillLvs[0] == 4 && dbPet.SkillExps[0] == 1234u
				&& dbPet.SkillIDs[1] == 11042 && dbPet.SkillLvs[1] == 2 && dbPet.SkillExps[1] == 567u
				&& dbPet.EquipIds[0] == 21001 && dbPet.EquipDamages[0] == 3
				&& dbPet.EquipIds[1] == 22002 && dbPet.EquipDamages[1] == 5,
				"charpetstorage DB round-trip preserved all pet fields (stats/reborn/job/skills/equips)");

			// 5. Swap (C->S 31,4: [partyCount=1, petSlot=2, storageCount=1, storageSlot=1]) in-place without compacting slot 1
			DrainOutgoingPackets(p1);
			ac31.ProcessPkt(p1, BuildAc31ClientPacket(4, 1, 2, 1, 1));
			List<byte[]> swapPkts = DrainOutgoingPackets(p1);
			Assert(p1.PetCount == 1 && p1.GetPet(1) == null && p1.GetPet(2) != null && p1.GetPet(2).NpcID == 14162,
				"Swap moved petA in-place to party slot 2 while leaving slot 1 empty");
			PetData[] snapAfterSwap = AC31.GetStorageSnapshot(c.Cid1);
			Assert(snapAfterSwap[0] != null && snapAfterSwap[0].NpcID == 12178,
				"Swap moved petB into storage slot 1");
			bool hasSwapAck = swapPkts.Exists(delegate(byte[] b)
			{
				return b != null && b.Length >= 8 && b[4] == 31 && b[5] == 15 && b[6] == 2 && b[7] == 1;
			});
			Assert(hasSwapAck && HasAc31UnlockTriplet(swapPkts),
				"Swap emitted 31,15(petSlot=2, storageSlot=1) + 31,8/9/12 unlock");
			bool hasSwapEquip = swapPkts.Exists(delegate(byte[] b)
			{
				return b != null && b.Length >= 9 && b[4] == 23 && b[5] == 24 && b[6] == 2 && BitConverter.ToUInt16(b, 7) == 21001;
			});
			bool hasSwapSkill = swapPkts.Exists(delegate(byte[] b)
			{
				return b != null && b.Length >= 19 && b[4] == 8 && b[5] == 2 && BitConverter.ToUInt16(b, 7) == 2 && b[9] == 110 && BitConverter.ToUInt32(b, 15) == 11016u;
			});
			Assert(hasSwapEquip && hasSwapSkill,
				"Swap emitted pet equip (23,24) and skill (8,2 stat 110) sync packets for petA in slot 2");
			PetData[] dbAfterSwap = cdb.LoadPetStorage(c.Cid1);
			Assert(dbAfterSwap[0] != null && dbAfterSwap[0].NpcID == 12178,
				"charpetstorage persisted swapped petB in slot 1");

			// 6. Withdraw (C->S 31,2: storageSlot=1) -> fills first empty party slot (slot 1)
			DrainOutgoingPackets(p1);
			ac31.ProcessPkt(p1, BuildAc31ClientPacket(2, 1));
			List<byte[]> wdPkts = DrainOutgoingPackets(p1);
			Assert(p1.PetCount == 2 && p1.GetPet(1) != null && p1.GetPet(1).NpcID == 12178 && p1.GetPet(2) != null && p1.GetPet(2).NpcID == 14162,
				"Withdraw restored petB to first empty party slot 1 alongside petA in slot 2");
			Assert(AC31.GetStorageSnapshot(c.Cid1)[0] == null, "Storage slot 1 cleared in cache");
			Assert(cdb.LoadPetStorage(c.Cid1)[0] == null, "Storage slot 1 cleared in charpetstorage DB");
			bool hasWdAck = wdPkts.Exists(delegate(byte[] b)
			{
				return b != null && b.Length >= 8 && b[4] == 31 && b[5] == 5 && b[6] == 1 && b[7] == 1;
			});
			bool hasClearAck = wdPkts.Exists(delegate(byte[] b)
			{
				return b != null && b.Length >= 7 && b[4] == 31 && b[5] == 4 && b[6] == 1;
			});
			Assert(hasWdAck && hasClearAck && HasAc31UnlockTriplet(wdPkts),
				"Withdraw emitted 31,5(1,1) + 31,4(1) + 31,8/9/12 unlock");
			int idxWdAdd = wdPkts.FindIndex(delegate(byte[] b)
			{
				return b != null && b.Length >= 14 && b[4] == 15 && b[5] == 1 && BitConverter.ToUInt32(b, 10) == 12178u;
			});
			int idxWdAck = wdPkts.FindIndex(delegate(byte[] b)
			{
				return b != null && b.Length >= 8 && b[4] == 31 && b[5] == 5 && b[6] == 1 && b[7] == 1;
			});
			int idxWdUnlock12 = wdPkts.FindIndex(delegate(byte[] b)
			{
				return b != null && b.Length >= 6 && b[4] == 31 && b[5] == 12;
			});
			bool hasWdEquip = wdPkts.Exists(delegate(byte[] b)
			{
				return b != null && b.Length >= 9 && b[4] == 23 && b[5] == 24 && b[6] == 1 && BitConverter.ToUInt16(b, 7) == 21001;
			});
			Assert(idxWdAdd >= 0 && idxWdAck >= 0 && idxWdUnlock12 >= 0 && idxWdAdd < idxWdAck && idxWdAdd < idxWdUnlock12,
				"Withdraw emitted 15,1 (SendPetAdd) before 31,5(1,1) and 31,12 unlock");
			Assert(hasWdEquip,
				"Withdraw emitted pet equip sync (23,24) for petB in slot 1");

			// 7. Boundary checks: out-of-range slots safely ignored with 31,8/9/12 unlock
			DrainOutgoingPackets(p1);
			ac31.ProcessPkt(p1, BuildAc31ClientPacket(2, 11));
			ac31.ProcessPkt(p1, BuildAc31ClientPacket(3, 5));
			ac31.ProcessPkt(p1, BuildAc31ClientPacket(4, 1, 5, 1, 11));
			List<byte[]> boundPkts = DrainOutgoingPackets(p1);
			Assert(HasAc31UnlockTriplet(boundPkts) && p1.PetCount == 2,
				"Out-of-range AC31 slots safely ignored without corrupting state");
		}
		finally
		{
			BattleManager.ForceClear(c.Cid1);
			AC31.CleanupPlayer(c.Cid1);
			cdb.SavePetStorage(c.Cid1, null);
		}
	}

	private static RecievePacket BuildRawClientPacket(byte ac, params byte[] body)
	{
		int bodyLen = 1 + (body != null ? body.Length : 0);
		byte[] raw = new byte[4 + bodyLen];
		raw[0] = 244;
		raw[1] = 68;
		raw[2] = (byte)(bodyLen & 0xFF);
		raw[3] = (byte)((bodyLen >> 8) & 0xFF);
		raw[4] = ac;
		if (body != null && body.Length > 0)
		{
			Buffer.BlockCopy(body, 0, raw, 5, body.Length);
		}
		RecievePacket rp = new RecievePacket(raw);
		rp.Unpack8();
		return rp;
	}

	private static RecievePacket BuildAc15RenamePacket(byte slot, string name)
	{
		byte[] nameBytes = string.IsNullOrEmpty(name) ? new byte[0] : Encoding.GetEncoding(950).GetBytes(name);
		byte[] body = new byte[2 + nameBytes.Length];
		body[0] = 6;
		body[1] = slot;
		if (nameBytes.Length > 0)
		{
			Buffer.BlockCopy(nameBytes, 0, body, 2, nameBytes.Length);
		}
		return BuildRawClientPacket(15, body);
	}

	public static void T71_Pet_AC15AC19BoundsAndBattleVehicleGuards(Phase4Ctx c)
	{
		Player p1 = c.P1, p2 = c.P2;
		Console.WriteLine("[Test 71] AC15/AC19 Bounds, Battle/Trade Guards, Safe Release Dismount, Rename Big5 Filter & PetHelper/VehicleHelper Fallbacks");

		AC15 ac15 = new AC15();
		AC19 ac19 = new AC19();

		try
		{
			// Prepare 2 pets + vehicle capsule 48061 (-> 48044) in slot 1
			PetData pet1 = PetHelper.CreateByNpcId(14162);
			if (pet1.EquipIds != null)
			{
				for (int i = 0; i < pet1.EquipIds.Length; i++) pet1.EquipIds[i] = 0;
			}
			pet1.Name = "LokaInit";
			pet1.CurHP = pet1.FullHP;
			pet1.CurSP = pet1.FullSP;

			PetData pet2 = new PetData { NpcID = 12178, Name = "BackupPet", Level = 10, Con = 10, Wis = 10 };
			pet2.CurHP = pet2.FullHP;
			pet2.CurSP = pet2.FullSP;

			Assert(p1.AddPet(pet1, false), "Added pet1 (14162) to slot 1");
			Assert(p1.AddPet(pet2, false), "Added pet2 (12178) to slot 2");
			Assert(p1.SetActivePet(1, false) && p1.ActivePetSlot == 1, "Set pet1 active in slot 1");

			InvItem cap = new InvItem();
			PhxItemInfo capInfo = c.ItemDat.GetItemByID(48061);
			if (capInfo == null) { capInfo = new PhxItemInfo(); capInfo.ItemID = 48061; }
			cap.CopyFrom(capInfo);
			cap.Ammt = 1;
			cap.Damage = 0;
			p1.Inv.AddItem(cap, 1, false);

			// 1. Null, truncated, and out-of-bounds packets for AC15 & AC19
			DrainOutgoingPackets(p1);
			ac15.ProcessPkt(null, BuildRawClientPacket(15, 2, 1));
			ac15.ProcessPkt(p1, null);
			ac15.ProcessPkt(p1, BuildRawClientPacket(15));          // missing sub
			ac15.ProcessPkt(p1, BuildRawClientPacket(15, 2));       // truncated release
			ac15.ProcessPkt(p1, BuildRawClientPacket(15, 2, 0));    // slot 0 OOB
			ac15.ProcessPkt(p1, BuildRawClientPacket(15, 2, 5));    // slot 5 OOB
			ac15.ProcessPkt(p1, BuildRawClientPacket(15, 6));       // truncated rename
			ac15.ProcessPkt(p1, BuildRawClientPacket(15, 6, 1));    // missing rename text
			ac15.ProcessPkt(p1, BuildRawClientPacket(15, 9));       // truncated vehicle mount
			ac15.ProcessPkt(p1, BuildRawClientPacket(15, 9, 51));   // invSlot 51 OOB
			ac15.ProcessPkt(p1, BuildRawClientPacket(15, 10, 51));  // dismount invSlot 51 OOB
			ac15.ProcessPkt(p1, BuildRawClientPacket(15, 11));      // truncated mount pet
			ac15.ProcessPkt(p1, BuildRawClientPacket(15, 11, 5));   // petSlot 5 OOB
			ac15.ProcessPkt(p1, BuildRawClientPacket(15, 14, 255)); // dismount invSlot 255 OOB
			ac15.ProcessPkt(p1, BuildRawClientPacket(15, 15, 51));  // sub 15 invSlot 51 OOB

			ac19.ProcessPkt(null, BuildRawClientPacket(19, 2));
			ac19.ProcessPkt(p1, null);
			ac19.ProcessPkt(p1, BuildRawClientPacket(19));              // missing sub
			ac19.ProcessPkt(p1, BuildRawClientPacket(19, 1, 1, 2));     // truncated 2B npcId
			byte[] overflowNpc = BitConverter.GetBytes(0x00013752u);    // > ushort.MaxValue (low16 == 14162)
			ac19.ProcessPkt(p1, BuildRawClientPacket(19, 1, overflowNpc[0], overflowNpc[1], overflowNpc[2], overflowNpc[3]));
			ac19.ProcessPkt(p1, BuildRawClientPacket(19, 4));           // truncated slot
			ac19.ProcessPkt(p1, BuildRawClientPacket(19, 4, 0));        // slot 0 OOB
			ac19.ProcessPkt(p1, BuildRawClientPacket(19, 4, 5));        // slot 5 OOB

			List<byte[]> oobPkts = DrainOutgoingPackets(p1);
			Assert(p1.PetCount == 2 && p1.ActivePetSlot == 1 && p1.MountedPetSlot == 0 && p1.ActiveVehicleId == 0 && oobPkts.Count == 0,
				"Null, truncated & OOB AC15/AC19 packets safely ignored without side effects");

			// 2. BattleManager.IsInBattle guard blocks release, rename, pet mount, vehicle mount/dismount
			NpcInfo guardMob = new NpcInfo { NpcID = 17001, Name = "GuardMob", Level = 1, HP = 500, SP = 10, STR = 1, CON = 1, AGI = 1 };
			List<NpcInfo> mobList = new List<NpcInfo>();
			mobList.Add(guardMob);
			Assert(BattleManager.StartWildBattle(p1, mobList, 140), "Started battle for AC15/VehicleHelper battle guard check");
			DrainOutgoingPackets(p1);

			byte[] veh48044 = BitConverter.GetBytes((ushort)48044);
			ac15.ProcessPkt(p1, BuildRawClientPacket(15, 2, 1));
			ac15.ProcessPkt(p1, BuildAc15RenamePacket(1, "NewName"));
			ac15.ProcessPkt(p1, BuildRawClientPacket(15, 9, 1, veh48044[0], veh48044[1]));
			ac15.ProcessPkt(p1, BuildRawClientPacket(15, 11, 1));
			Assert(!VehicleHelper.UseVehicleItem(p1, 1, 48061), "VehicleHelper.UseVehicleItem blocked during BattleManager battle");
			Assert(p1.PetCount == 2 && pet1.Name == "LokaInit" && p1.MountedPetSlot == 0 && p1.ActiveVehicleId == 0,
				"BattleManager.IsInBattle blocked AC15 release, rename, pet mount & vehicle mount");
			BattleManager.ForceClear(c.Cid1);

			// 3. MyBattle != null guard blocks AC15, AC19 out-of-battle switch, and VehicleHelper
			p1.MyBattle = new BattleScene(BattleRole.Attacking, null);
			ac15.ProcessPkt(p1, BuildRawClientPacket(15, 2, 1));
			ac15.ProcessPkt(p1, BuildRawClientPacket(15, 9, 1, veh48044[0], veh48044[1]));
			ac19.ProcessPkt(p1, BuildRawClientPacket(19, 2));
			ac19.ProcessPkt(p1, BuildRawClientPacket(19, 4, 2));
			Assert(!VehicleHelper.UseVehicleItem(p1, 1, 48061), "VehicleHelper.UseVehicleItem blocked when MyBattle != null");
			Assert(p1.PetCount == 2 && p1.ActivePetSlot == 1 && p1.ActiveVehicleId == 0,
				"MyBattle != null blocked AC15 release/mount and AC19 out-of-battle switching");
			p1.MyBattle = null;

			// 4. TradeManager.IsInTrade guard blocks AC15, AC19, and VehicleHelper
			string tradeMsg;
			Assert(TradeManager.RequestTrade(p1, p2, out tradeMsg) && TradeManager.IsInTrade(c.Cid1),
				"Entered trade session for AC15/AC19/VehicleHelper trade guard check");
			ac15.ProcessPkt(p1, BuildRawClientPacket(15, 2, 1));
			ac15.ProcessPkt(p1, BuildAc15RenamePacket(1, "TradeName"));
			ac15.ProcessPkt(p1, BuildRawClientPacket(15, 9, 1, veh48044[0], veh48044[1]));
			ac15.ProcessPkt(p1, BuildRawClientPacket(15, 11, 1));
			ac19.ProcessPkt(p1, BuildRawClientPacket(19, 2));
			ac19.ProcessPkt(p1, BuildRawClientPacket(19, 4, 2));
			Assert(!VehicleHelper.UseVehicleItem(p1, 1, 48061), "VehicleHelper.UseVehicleItem blocked during trade");
			Assert(p1.PetCount == 2 && pet1.Name == "LokaInit" && p1.ActivePetSlot == 1 && p1.MountedPetSlot == 0 && p1.ActiveVehicleId == 0,
				"TradeManager.IsInTrade blocked AC15/AC19 state changes and vehicle mount");
			TradeManager.CancelTrade(p1);
			Assert(!TradeManager.IsInTrade(c.Cid1), "Exited trade session");

			// 5. Pet rename filter: reject empty/whitespace, control chars, > 10 Big5 bytes; accept <= 10 Big5 bytes
			Assert(!AC15.IsValidPetName(null) && !AC15.IsValidPetName("") && !AC15.IsValidPetName("   "),
				"IsValidPetName rejected null/empty/whitespace");
			Assert(!AC15.IsValidPetName("Ab\0c") && !AC15.IsValidPetName("Ab\nc") && !AC15.IsValidPetName("Ab\tc"),
				"IsValidPetName rejected control characters");
			Assert(!AC15.IsValidPetName("12345678901") && !AC15.IsValidPetName("一二三四五六"),
				"IsValidPetName rejected names exceeding 10 Big5 bytes");
			Assert(AC15.IsValidPetName("一二三四五") && AC15.IsValidPetName("Loka01"),
				"IsValidPetName accepted valid <= 10 Big5 byte names");

			ac15.ProcessPkt(p1, BuildAc15RenamePacket(1, "   "));
			ac15.ProcessPkt(p1, BuildAc15RenamePacket(1, "Bad\nName"));
			ac15.ProcessPkt(p1, BuildAc15RenamePacket(1, "一二三四五六"));
			Assert(pet1.Name == "LokaInit", "AC15 sub=6 rejected invalid pet names");

			ac15.ProcessPkt(p1, BuildAc15RenamePacket(1, "小可愛"));
			Assert(pet1.Name == "小可愛", "AC15 sub=6 updated pet name to valid Big5 string (6 bytes)");

			// 6. Releasing an active + mounted pet safely dismounts & rests before removal
			Assert(p1.MountPet(1, false) && p1.MountedPetSlot == 1 && p1.ActivePetSlot == 1,
				"Mounted active pet1 in slot 1");
			DrainOutgoingPackets(p1);
			ac15.ProcessPkt(p1, BuildRawClientPacket(15, 2, 1));
			List<byte[]> relPkts = DrainOutgoingPackets(p1);
			Assert(p1.MountedPetSlot == 0 && p1.ActivePetSlot == 0 && p1.PetCount == 1 && p1.GetPet(1) == null && p1.GetPet(2) != null && p1.GetPet(2).NpcID == 12178,
				"AC15 sub=2 safely dismounted, rested, and removed mounted+active pet1 while keeping pet2 in slot 2");
			int idxDismount = relPkts.FindIndex(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 15 && b[5] == 17; });
			int idxRest = relPkts.FindIndex(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 19 && b[5] == 2; });
			int idxRemove = relPkts.FindIndex(delegate(byte[] b) { return b != null && b.Length >= 11 && b[4] == 15 && b[5] == 2 && b[10] == 1; });
			Assert(idxDismount >= 0 && idxRest >= 0 && idxRemove >= 0 && idxDismount < idxRemove && idxRest < idxRemove,
				"Release emitted dismount (15,17) and rest (19,2) before remove (15,2)");

			// 7. PetHelper & VehicleHelper unknown ID / null player / capsule resolution safety
			Assert(PetHelper.CreateFromNpc(null) == null && PetHelper.CreateFromNpc(new NpcInfo { NpcID = 0 }) == null,
				"PetHelper.CreateFromNpc returned null on null/zero NpcInfo");
			Assert(PetHelper.CreateByNpcId(0) == null && PetHelper.CreateByNpcId(65534) == null,
				"PetHelper.CreateByNpcId returned null on unknown/zero NpcID");
			PetHelper.HydrateLoadedPets(null);
			PetHelper.RecalcPetEquipBonuses(null, null);

			PetData unknownPet = new PetData { NpcID = 65534, Name = null, SkillIDs = null, SkillLvs = null, SkillExps = null, EquipIds = null, EquipDamages = null };
			unknownPet.CurHP = unknownPet.FullHP + 50;
			Assert(p1.AddPet(unknownPet, false), "Added unknown-NpcID pet to test HydrateLoadedPets");
			PetHelper.HydrateLoadedPets(p1);
			Assert(unknownPet.Name != null && unknownPet.SkillIDs != null && unknownPet.SkillIDs.Length == 3
				&& unknownPet.EquipIds != null && unknownPet.EquipIds.Length == 6 && unknownPet.CurHP == unknownPet.FullHP,
				"PetHelper.HydrateLoadedPets & RecalcPetEquipBonuses safely initialized null arrays and clamped HP for unknown NpcID");

			Assert(VehicleHelper.ResolveVehicleId(0) == 0 && VehicleHelper.ResolveVehicleId(65534) == 0
				&& VehicleHelper.ResolveVehicleId(48061) == 48044,
				"VehicleHelper.ResolveVehicleId resolved capsule 48061 -> 48044 and returned 0 for unknown IDs");
			Assert(VehicleHelper.ResolveMaxFuelTicks(0) == 10800u && VehicleHelper.ResolveMaxFuelTicks(65534) == 10800u
				&& VehicleHelper.ComputeFuelTicks(65534, 150) == 10800u,
				"VehicleHelper fuel helpers safely fell back to Rank 5 default on unknown/zero IDs");
			Assert(!VehicleHelper.UseVehicleItem(null, 1, 48061)
				&& !VehicleHelper.UseVehicleItem(p1, 51, 48061)
				&& !VehicleHelper.UseVehicleItem(p1, 1, 0)
				&& !VehicleHelper.UseVehicleItem(p1, 1, 65534),
				"VehicleHelper.UseVehicleItem rejected null player, OOB slot & unknown itemId");
			VehicleHelper.OnVehicleBroken(null, 1, 48016);

			// Capsule mount & toggle dismount via ResolveVehicleId / MatchesVehicleItem
			Assert(VehicleHelper.UseVehicleItem(p1, 1, 48061) && p1.ActiveVehicleId == 48044 && p1.ActiveVehicleItemId == 48061,
				"VehicleHelper.UseVehicleItem mounted capsule 48061 as vehicle 48044");
			Assert(VehicleHelper.UseVehicleItem(p1, 1, 48061) && p1.ActiveVehicleId == 0,
				"VehicleHelper.UseVehicleItem toggled dismount for capsule 48061 via resolved ID");
		}
		finally
		{
			BattleManager.ForceClear(c.Cid1);
			p1.MyBattle = null;
			TradeManager.OnPlayerDisconnect(c.Cid1);
			TradeManager.OnPlayerDisconnect(c.Cid2);
			p1.DismountVehicle(false);
		}
	}

	public static void T82_Pet_PlayerAndPetDataBoundsAndExpSafety(Phase4Ctx c)
	{
		Player p1 = c.P1;
		Console.WriteLine("[Test 82] PetData & Player Bounds, Overflow/EXP Safety, Amity Clamp, Invalid Pet Slots & SendPetAdd Potential Sync");

		System.Reflection.BindingFlags bf = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
		System.Reflection.FieldInfo userField = typeof(Player).GetField("m_useracc", bf);
		object origUser = (userField != null) ? userField.GetValue(p1) : null;
		byte origSlot = p1.Slot;
		IMap origMap = p1.CurMap;

		try
		{
			// 1. PetData.ExpForLevel (FUN_00762e30), SyncExpFloor & GainExp overflow/negative/cap safety
			Assert(PetData.ExpForLevel(2, false) == 20L && PetData.ExpForLevel(1, false) == 0L,
				"PetData.ExpForLevel preserved aLogin.exe FUN_00762e30 formula");

			PetData expPet = new PetData { NpcID = 14162, Name = "ExpGuard", Level = 1, TotalExp = -500L, Str = 10, Con = 10, Int = 10, Wis = 10, Agi = 10 };
			expPet.SyncExpFloor();
			Assert(expPet.TotalExp == 0L && expPet.Level == 1, "SyncExpFloor clamped negative Lv.1 TotalExp to 0");

			expPet.Level = 20;
			expPet.TotalExp = 100L;
			expPet.SyncExpFloor();
			Assert(expPet.TotalExp == PetData.ExpForLevel(20, false),
				"SyncExpFloor repaired below-floor Lv.20 TotalExp to " + expPet.TotalExp);

			long expBeforeInvalid = expPet.TotalExp;
			Assert(!expPet.GainExp(0L) && !expPet.GainExp(-99999L) && expPet.TotalExp == expBeforeInvalid && expPet.Level == 20,
				"PetData.GainExp rejected 0 and negative amounts without side effects");

			expPet.Str = (ushort)(ushort.MaxValue - 1);
			expPet.Con = (ushort)(ushort.MaxValue - 1);
			expPet.EquipMaxHP = int.MaxValue;
			Assert(expPet.GainExp(long.MaxValue) && expPet.Level == PetData.MaxLevel && expPet.TotalExp > 0L,
				"PetData.GainExp(long.MaxValue) capped safely at Lv.199 without long overflow");
			Assert(expPet.FullHP == int.MaxValue && expPet.CurHP == expPet.FullHP && expPet.Str == ushort.MaxValue && expPet.Con == ushort.MaxValue,
				"PetData level-up HP and base stats clamped cleanly without int/ushort overflow");
			Assert(!expPet.GainExp(1000L) && expPet.Level == PetData.MaxLevel,
				"PetData.GainExp at MaxLevel returned false");

			// 2. PetData Amity 0..100 clamp, null/short array guards & RecalcEquipBonuses consistency
			PetData arrPet = new PetData { NpcID = 14162, Name = null, Level = 5, Con = 10, Wis = 10, Amity = 60 };
			Assert(arrPet.AdjustAmity(int.MaxValue) == 100 && arrPet.Amity == 100, "PetData.AdjustAmity clamped +int.MaxValue to 100");
			Assert(arrPet.AdjustAmity(int.MinValue) == 0 && arrPet.Amity == 0, "PetData.AdjustAmity clamped -int.MinValue to 0");
			arrPet.Amity = 150;
			byte lost = arrPet.ApplyDeathPenalty(1);
			Assert(lost == 1 && arrPet.Amity == 99, "ApplyDeathPenalty clamped out-of-range Amity 150 -> 100 -> 99");

			arrPet.EquipIds = new ushort[] { 10063, 0 };
			arrPet.EquipDamages = null;
			arrPet.SkillIDs = null;
			arrPet.SkillLvs = null;
			arrPet.SkillExps = null;
			Assert(arrPet.SerializeEquips() == "1:10063:0", "SerializeEquips handled short EquipIds & null EquipDamages safely");
			Assert(!arrPet.SetEquip(0, 10063, 0) && !arrPet.SetEquip(7, 10063, 0) && arrPet.GetEquipId(-1) == 0 && arrPet.GetEquipId(6) == 0,
				"PetData equip accessors rejected OOB slots");
			Assert(arrPet.GetSkillId(-1) == 0 && arrPet.GetSkillId(3) == 0 && arrPet.GetSkillLevel(3) == 1 && arrPet.GetSkillExp(3) == 0u,
				"PetData skill accessors handled null/OOB safely");
			arrPet.CurHP = arrPet.FullHP + 500;
			arrPet.RecalcEquipBonuses(c.ItemDat);
			int selfAtk = arrPet.EquipAtk;
			PetHelper.RecalcPetEquipBonuses(arrPet, c.ItemDat);
			Assert(arrPet.EquipAtk == selfAtk && arrPet.CurHP <= arrPet.FullHP && arrPet.EquipIds.Length == 6 && arrPet.SkillIDs.Length == 3,
				"PetData.RecalcEquipBonuses matched PetHelper and ensured arrays & HP bounds");
			arrPet.RecalcEquipBonuses(null);
			Assert(arrPet.EquipAtk == 0 && arrPet.EquipMaxHP == 0, "PetData.RecalcEquipBonuses(null) reset equip bonuses cleanly");

			// 3. Player Gold, BankGold, IM (with m_useracc DataBaseID & Slot=1) & Player.GainExp bounds
			p1.SetGold(-100);
			Assert(p1.Gold == 0u, "Player.SetGold clamped negative to 0");
			p1.SetGold(2000000);
			Assert(p1.Gold == Player.MaxGold, "Player.SetGold clamped > 999999 to 999999");
			Assert(!p1.AddGold(0) && !p1.AddGold(-50) && !p1.AddGold(1) && !p1.AddGold(int.MaxValue),
				"Player.AddGold rejected <= 0 and overflow past 999999");
			Assert(!p1.TakeGold(0) && !p1.TakeGold(-10) && !p1.TakeGold((int)Player.MaxGold + 1),
				"Player.TakeGold rejected <= 0 and insufficient funds");
			Assert(p1.TakeGold(999) && p1.Gold == Player.MaxGold - 999u && p1.AddGold(500) && p1.Gold == Player.MaxGold - 499u,
				"Player.TakeGold & AddGold updated Gold accurately within bounds");

			p1.BankGold = 20000000u;
			Assert(p1.BankGold == Player.MaxBankGold, "Player.BankGold setter clamped to 9999999");
			Assert(!p1.AddBankGold(0) && !p1.AddBankGold(-1) && !p1.AddBankGold(1) && !p1.AddBankGold(int.MaxValue),
				"Player.AddBankGold rejected <= 0 and overflow past 9999999");
			Assert(!p1.TakeBankGold(0) && !p1.TakeBankGold(-1) && p1.TakeBankGold(1000) && p1.BankGold == Player.MaxBankGold - 1000u,
				"Player.TakeBankGold enforced bounds");

			User acc = new User();
			acc.DataBaseID = c.Cid1 - 10000u;
			acc.IM = 500;
			if (userField != null) userField.SetValue(p1, acc);
			p1.Slot = 1;
			Assert(p1.CharID == c.Cid1, "Player.CharID preserved UserAcc.Character1ID when Slot == 1");
			Assert(p1.IM == 500 && !p1.AddIM(0) && !p1.AddIM(-50) && !p1.AddIM(int.MaxValue),
				"Player.AddIM rejected <= 0 and overflow");
			Assert(!p1.TakeIM(0) && !p1.TakeIM(-5) && !p1.TakeIM(501) && p1.TakeIM(100) && p1.IM == 400,
				"Player.TakeIM rejected invalid/insufficient amounts and deducted valid IM");
			Assert(p1.AddIM(250) && p1.IM == 650, "Player.AddIM increased IM 400 -> 650");
			p1.IM = -999;
			Assert(p1.IM == 0, "Player.IM setter clamped negative to 0");
			p1.IM = int.MaxValue;
			Assert(p1.IM == Player.MaxIM, "Player.IM setter clamped to MaxIM");

			long pExpBefore = p1.TotalExp;
			byte pLvBefore = p1.Level;
			Assert(!p1.GainExp(0L) && !p1.GainExp(-500L) && p1.TotalExp == pExpBefore && p1.Level == pLvBefore,
				"Player.GainExp rejected 0 and negative amounts");
			Assert(p1.GainExp(long.MaxValue) && p1.Level == Player.MaxLevel && p1.TotalExp > 0L,
				"Player.GainExp(long.MaxValue) capped safely at Lv.199 without overflow");
			Assert(!p1.GainExp(500L) && p1.Level == Player.MaxLevel,
				"Player.GainExp at MaxLevel returned false");

			// 4. Invalid pet slots (0/5), null pet, null CurMap & SendPetAdd Potential + SyncExpFloor sync
			Assert(!p1.AddPet(null, false) && !p1.AddPet(new PetData { NpcID = 0 }, false),
				"Player.AddPet rejected null and NpcID==0 pets");
			Assert(p1.GetPet(0) == null && p1.GetPet(5) == null, "Player.GetPet returned null for slots 0 and 5");
			Assert(!p1.RemovePet(0, false) && !p1.RemovePet(5, false) && !p1.SetActivePet(5, false)
				&& !p1.MountPet(0, false) && !p1.MountPet(5, false)
				&& !p1.OnPetDeath(0, 1, false) && !p1.OnPetDeath(5, 1, false)
				&& !p1.RevivePet(0) && !p1.RevivePet(5)
				&& !p1.PerformPetReborn(0, 1) && !p1.PerformPetReborn(5, 1)
				&& !p1.AddPetSkillExp(0, 11016, 10u, null, null, false)
				&& !p1.AddPetSkillExp(5, 11016, 10u, null, null, false),
				"All Player pet slot operations safely rejected invalid slots 0 and 5");

			PetData potPet = PetHelper.CreateByNpcId(14162);
			potPet.Level = 15;
			potPet.TotalExp = 100L;
			potPet.Potential = 3;
			Assert(p1.AddPet(potPet, false) && !p1.AddPet(potPet, false),
				"Player.AddPet succeeded once and rejected duplicate pet reference");
			Assert(p1.AdjustPetAmity(14162, int.MaxValue) && potPet.Amity == 100
				&& p1.AdjustPetAmity(14162, int.MinValue) && potPet.Amity == 0,
				"Player.AdjustPetAmity clamped extreme deltas to 0..100 without overflow");

			p1.CurMap = null;
			p1.SendRestPet();
			p1.SendMountPet(potPet.Slot, potPet.NpcID);
			p1.SendDismountPet();
			p1.CurMap = origMap;

			DrainOutgoingPackets(p1);
			p1.SendPetAdd(potPet);
			Assert(potPet.TotalExp == PetData.ExpForLevel(15, false),
				"SendPetAdd invoked SyncExpFloor() and repaired Lv.15 TotalExp");
			List<byte[]> addPkts = DrainOutgoingPackets(p1);
			bool has15_1 = addPkts.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 15 && b[5] == 1; });
			bool has23_213 = addPkts.Exists(delegate(byte[] b)
			{
				return b != null && b.Length >= 9 && b[4] == 23 && b[5] == 213 && b[6] == 1 && b[7] == potPet.Slot && b[8] == 3;
			});
			Assert(has15_1 && has23_213, "SendPetAdd emitted AC 15,1 and AC 23,213 Potential sync");

			// 5. Friends, Skills, PerformReborn & ResolveVehicleIdFunc bounds
			Assert(!p1.AddFriend(0u) && !p1.AddFriend(p1.CharID) && p1.AddFriend(c.Cid2) && !p1.AddFriend(c.Cid2),
				"Player.AddFriend rejected 0, self, and duplicates");
			Assert(!p1.RemoveFriend(0u) && p1.RemoveFriend(c.Cid2) && !p1.HasFriend(c.Cid2),
				"Player.RemoveFriend enforced bounds");
			Assert(!p1.LearnSkill(0, 1, false) && !p1.HasSkill(0) && p1.GetSkillLevel(0) == 0,
				"Player skill methods rejected skillId 0");
			Assert(p1.LearnSkill(11016, 2, false) && p1.HasSkill(11016) && p1.GetSkillLevel(11016) == 2,
				"Player.LearnSkill learned skill 11016 Lv.2");
			Assert(!p1.PerformReborn(RebornJob.none) && !p1.PerformReborn((RebornJob)99),
				"Player.PerformReborn rejected none and out-of-range enum values");
			Assert(p1.PerformReborn(RebornJob.Warrior) && !p1.PerformReborn(RebornJob.Knight),
				"Player.PerformReborn succeeded once and rejected second rebirth");
			Assert(Player.ResolveVehicleIdFunc != null && Player.ResolveVehicleIdFunc(48061) == 48044,
				"Player.ResolveVehicleIdFunc delegate behavior preserved");
		}
		finally
		{
			p1.CurMap = origMap;
			p1.Slot = origSlot;
			if (userField != null) userField.SetValue(p1, origUser);
		}
	}
	private static bool HasAc44Result(List<byte[]> pkts, byte expectedCode)
	{
		if (pkts == null) return false;
		return pkts.Exists(delegate(byte[] b)
		{
			return b != null && b.Length >= 7 && b[4] == 44 && b[5] == 1 && b[6] == expectedCode;
		});
	}

	private static bool HasAc20Unlock(List<byte[]> pkts)
	{
		if (pkts == null) return false;
		return pkts.Exists(delegate(byte[] b)
		{
			return b != null && b.Length >= 6 && b[4] == 20 && b[5] == 8;
		});
	}

	public static void T86_Pet_AC44PetRebornValidationAndFlow(Phase4Ctx c)
	{
		Player p1 = c.P1, p2 = c.P2;
		CharacterDataBase cdb = c.Cdb;
		Console.WriteLine("[Test 86] AC44 Partner/Pet Reborn Validation, Guards, Open/Result Packets, Success Flow & Re-Reborn Rejection");

		AC44 ac44 = new AC44();
		Assert(ac44.ID == 44, "AC44.ID == 44");
		Assert(AC44.ResultSuccess == 0 && AC44.ResultNoToken == 1 && AC44.ResultNoEligiblePet == 2
			&& AC44.ResultLevelTooLow == 3 && AC44.ResultDupInStorage == 4 && AC44.ResultDupInParty == 5
			&& AC44.ResultNotGrowable == 6 && AC44.ResultAmityTooLow == 7 && AC44.ResultEquipsNotEmpty == 8
			&& AC44.ResultError == 255,
			"AC44 result code constants match aLogin.exe 0x006e063b");

		try
		{
			// 1. SendPetRebornOpen (null safety + 44,2 followed by 20,8)
			AC44.SendPetRebornOpen(null);
			AC44.SendPetRebornResult(null, AC44.ResultSuccess);
			DrainOutgoingPackets(p1);
			AC44.SendPetRebornOpen(p1);
			List<byte[]> openPkts = DrainOutgoingPackets(p1);
			Assert(openPkts.Count == 2
				&& openPkts[0].Length >= 6 && openPkts[0][4] == 44 && openPkts[0][5] == 2
				&& openPkts[1].Length >= 6 && openPkts[1][4] == 20 && openPkts[1][5] == 8,
				"SendPetRebornOpen emitted S->C 44,2 followed by 20,8");

			// 2. Null, null-buffer, unknown sub, and truncated packets
			ac44.ProcessPkt(null, BuildRawClientPacket(44, 1, 1));

			DrainOutgoingPackets(p1);
			ac44.ProcessPkt(p1, null);
			List<byte[]> nullPkts = DrainOutgoingPackets(p1);
			Assert(HasAc44Result(nullPkts, AC44.ResultError) && HasAc20Unlock(nullPkts),
				"Null packet safely returned ResultError (255) + 20,8");

			RecievePacket nullBufPkt = new RecievePacket();
			System.Reflection.FieldInfo bufField = typeof(RecievePacket).BaseType.GetField(
				"m_buffer", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
			if (bufField != null) bufField.SetValue(nullBufPkt, null);
			DrainOutgoingPackets(p1);
			ac44.ProcessPkt(p1, nullBufPkt);
			List<byte[]> nullBufPkts = DrainOutgoingPackets(p1);
			Assert(HasAc44Result(nullBufPkts, AC44.ResultError) && HasAc20Unlock(nullBufPkts),
				"Null Buffer packet safely returned ResultError (255) + 20,8");

			DrainOutgoingPackets(p1);
			ac44.ProcessPkt(p1, BuildRawClientPacket(44));
			List<byte[]> noSubPkts = DrainOutgoingPackets(p1);
			Assert(HasAc44Result(noSubPkts, AC44.ResultError) && HasAc20Unlock(noSubPkts),
				"Missing sub packet returned ResultError (255) + 20,8");

			DrainOutgoingPackets(p1);
			ac44.ProcessPkt(p1, BuildRawClientPacket(44, 9));
			List<byte[]> unkSubPkts = DrainOutgoingPackets(p1);
			Assert(HasAc44Result(unkSubPkts, AC44.ResultError) && HasAc20Unlock(unkSubPkts),
				"Unknown sub packet returned ResultError (255) + 20,8");

			DrainOutgoingPackets(p1);
			ac44.ProcessPkt(p1, BuildRawClientPacket(44, 1));
			List<byte[]> truncPkts = DrainOutgoingPackets(p1);
			Assert(HasAc44Result(truncPkts, AC44.ResultError) && HasAc20Unlock(truncPkts),
				"Truncated sub=1 packet (missing petSlot) returned ResultError (255) + 20,8");

			// Prepare eligible test pet in slot 1 (Lv.30, Amity=60, empty equips, not reborn)
			PetData pet1 = PetHelper.CreateByNpcId(14162);
			pet1.EnsureArrays();
			for (int i = 0; i < pet1.EquipIds.Length; i++) pet1.EquipIds[i] = 0;
			pet1.Level = 30;
			pet1.TotalExp = PetData.ExpForLevel(30, false);
			pet1.Amity = 60;
			pet1.Reborn = false;
			pet1.CurHP = pet1.FullHP;
			pet1.CurSP = pet1.FullSP;
			Assert(p1.AddPet(pet1, false), "Added eligible test pet1 (14162) to slot 1");

			// 3. BattleManager.IsInBattle, MyBattle != null & TradeManager.IsInTrade guards
			NpcInfo guardMob = new NpcInfo { NpcID = 17001, Name = "AC44GuardMob", Level = 1, HP = 500, SP = 10, STR = 1, CON = 1, AGI = 1 };
			List<NpcInfo> mobList = new List<NpcInfo>();
			mobList.Add(guardMob);
			Assert(BattleManager.StartWildBattle(p1, mobList, 140), "Started battle for AC44 battle guard");
			DrainOutgoingPackets(p1);
			ac44.ProcessPkt(p1, BuildRawClientPacket(44, 1, 1));
			List<byte[]> battlePkts = DrainOutgoingPackets(p1);
			Assert(HasAc44Result(battlePkts, AC44.ResultError) && HasAc20Unlock(battlePkts) && !pet1.Reborn,
				"BattleManager.IsInBattle blocked AC44 with ResultError (255) + 20,8");
			BattleManager.ForceClear(c.Cid1);

			p1.MyBattle = new BattleScene(BattleRole.Attacking, null);
			DrainOutgoingPackets(p1);
			ac44.ProcessPkt(p1, BuildRawClientPacket(44, 1, 1));
			List<byte[]> myBattlePkts = DrainOutgoingPackets(p1);
			Assert(HasAc44Result(myBattlePkts, AC44.ResultError) && HasAc20Unlock(myBattlePkts) && !pet1.Reborn,
				"MyBattle != null blocked AC44 with ResultError (255) + 20,8");
			p1.MyBattle = null;

			string tradeMsg;
			Assert(TradeManager.RequestTrade(p1, p2, out tradeMsg) && TradeManager.IsInTrade(c.Cid1),
				"Entered trade for AC44 trade guard");
			DrainOutgoingPackets(p1);
			ac44.ProcessPkt(p1, BuildRawClientPacket(44, 1, 1));
			List<byte[]> tradePkts = DrainOutgoingPackets(p1);
			Assert(HasAc44Result(tradePkts, AC44.ResultError) && HasAc20Unlock(tradePkts) && !pet1.Reborn,
				"TradeManager.IsInTrade blocked AC44 with ResultError (255) + 20,8");
			TradeManager.CancelTrade(p1);

			// 4. Empty & out-of-range slots -> ResultNoEligiblePet (2)
			DrainOutgoingPackets(p1);
			ac44.ProcessPkt(p1, BuildRawClientPacket(44, 1, 0));
			List<byte[]> slot0Pkts = DrainOutgoingPackets(p1);
			Assert(HasAc44Result(slot0Pkts, AC44.ResultNoEligiblePet) && HasAc20Unlock(slot0Pkts),
				"Slot 0 returned ResultNoEligiblePet (2)");

			DrainOutgoingPackets(p1);
			ac44.ProcessPkt(p1, BuildRawClientPacket(44, 1, 5));
			List<byte[]> slot5Pkts = DrainOutgoingPackets(p1);
			Assert(HasAc44Result(slot5Pkts, AC44.ResultNoEligiblePet) && HasAc20Unlock(slot5Pkts),
				"Slot 5 returned ResultNoEligiblePet (2)");

			DrainOutgoingPackets(p1);
			ac44.ProcessPkt(p1, BuildRawClientPacket(44, 1, 2));
			List<byte[]> emptySlotPkts = DrainOutgoingPackets(p1);
			Assert(HasAc44Result(emptySlotPkts, AC44.ResultNoEligiblePet) && HasAc20Unlock(emptySlotPkts),
				"Empty slot 2 returned ResultNoEligiblePet (2)");

			// 5. Equips not empty -> ResultEquipsNotEmpty (8)
			pet1.EquipIds[0] = 21001;
			DrainOutgoingPackets(p1);
			ac44.ProcessPkt(p1, BuildRawClientPacket(44, 1, 1));
			List<byte[]> eqPkts = DrainOutgoingPackets(p1);
			Assert(HasAc44Result(eqPkts, AC44.ResultEquipsNotEmpty) && HasAc20Unlock(eqPkts) && !pet1.Reborn,
				"Non-empty pet equip slot returned ResultEquipsNotEmpty (8)");
			pet1.EquipIds[0] = 0;

			// 6. Level < 30 -> ResultLevelTooLow (3)
			pet1.Level = 29;
			DrainOutgoingPackets(p1);
			ac44.ProcessPkt(p1, BuildRawClientPacket(44, 1, 1));
			List<byte[]> lvPkts = DrainOutgoingPackets(p1);
			Assert(HasAc44Result(lvPkts, AC44.ResultLevelTooLow) && HasAc20Unlock(lvPkts) && !pet1.Reborn,
				"Pet Lv.29 returned ResultLevelTooLow (3)");
			pet1.Level = 30;

			// 7. Amity < 60 -> ResultAmityTooLow (7)
			pet1.Amity = 59;
			DrainOutgoingPackets(p1);
			ac44.ProcessPkt(p1, BuildRawClientPacket(44, 1, 1));
			List<byte[]> amityPkts = DrainOutgoingPackets(p1);
			Assert(HasAc44Result(amityPkts, AC44.ResultAmityTooLow) && HasAc20Unlock(amityPkts) && !pet1.Reborn,
				"Pet Amity 59 returned ResultAmityTooLow (7)");
			pet1.Amity = 60;

			// 8. Duplicate reborn pet with same NpcID in party -> ResultDupInParty (5)
			PetData dupPet = new PetData
			{
				NpcID = pet1.NpcID,
				Name = "RebornDup",
				Level = 10,
				Amity = 80,
				Reborn = true
			};
			Assert(p1.AddPet(dupPet, false), "Added duplicate reborn pet to slot 2");
			DrainOutgoingPackets(p1);
			ac44.ProcessPkt(p1, BuildRawClientPacket(44, 1, 1));
			List<byte[]> dupPkts = DrainOutgoingPackets(p1);
			Assert(HasAc44Result(dupPkts, AC44.ResultDupInParty) && HasAc20Unlock(dupPkts) && !pet1.Reborn,
				"Duplicate reborn pet in party returned ResultDupInParty (5)");
			Assert(p1.RemovePet(2, false), "Removed duplicate reborn pet from slot 2");

			// 9. Valid reborn -> ResultSuccess (0), Reborn == true, Level == 1, sync & DB persistence
			ushort strBefore = pet1.Str;
			DrainOutgoingPackets(p1);
			ac44.ProcessPkt(p1, BuildRawClientPacket(44, 1, 1));
			List<byte[]> okPkts = DrainOutgoingPackets(p1);
			Assert(pet1.Reborn && pet1.NpcID == 31025 && pet1.Level == 1 && pet1.TotalExp == 0L
				&& pet1.Str >= (ushort)(strBefore + PetData.RebornBaseStatBonus)
				&& pet1.CurHP == pet1.FullHP && pet1.CurSP == pet1.FullSP,
				"Valid AC44 reborn updated pet1 (Reborn=true, NpcID=31025, Level=1, TotalExp=0, >=+5 base stats, full HP/SP)");
			bool hasPetAdd = okPkts.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 15 && b[5] == 1; });
			Assert(hasPetAdd && HasPetStatPacket(okPkts, 1, 35, 1u, 0u)
				&& HasAc44Result(okPkts, AC44.ResultSuccess) && HasAc20Unlock(okPkts),
				"Valid AC44 reborn emitted 15,1 + 8,2(Lv=1) + 44,1,0 + 20,8");

			List<PetData> dbPets = cdb.LoadPets(c.Cid1);
			Assert(dbPets != null && dbPets.Count == 1 && dbPets[0].Reborn && dbPets[0].Level == 1,
				"AC44 persisted reborn pet state to MariaDB charpets");

			// 10. Second reborn rejected -> ResultNoEligiblePet (2)
			pet1.Level = 50;
			pet1.Amity = 80;
			DrainOutgoingPackets(p1);
			ac44.ProcessPkt(p1, BuildRawClientPacket(44, 1, 1));
			List<byte[]> secondPkts = DrainOutgoingPackets(p1);
			Assert(HasAc44Result(secondPkts, AC44.ResultNoEligiblePet) && HasAc20Unlock(secondPkts) && pet1.Level == 50,
				"Second reborn attempt rejected with ResultNoEligiblePet (2) without resetting level");
		}
		finally
		{
			BattleManager.ForceClear(c.Cid1);
			p1.MyBattle = null;
			TradeManager.OnPlayerDisconnect(c.Cid1);
			TradeManager.OnPlayerDisconnect(c.Cid2);
		}
	}

	public static void T185_Pet_Batch4_PacketsAmityRebornRefreshAndRainbowGem(Phase4Ctx c)
	{
		Console.WriteLine("[Test 185] Batch 4 PetPackets Offset (C-02), Amity Sync (C-03), Reborn Refresh (C-05), Rainbow Gem (B-09), Broken Saddle (B-12), SewID (F-07/C-10) & HP/SP Clamp (B-10)");
		Player p1 = c.P1;
		PhxItemDat itemDat = c.ItemDat;

		try
		{
			// 1. [C-02] PetPackets.EquipLogin 28B layout: [12..13]=SocketID, [22]=Forge, [23]=BombID, [24..25]=SewID, [26]=SaddleEnhance, [27]=0
			SendPacket eqPkt = Network.Packets.PetPackets.EquipLogin(1, 22166, 5, 10, 3, 61044, 22999);
			byte[] raw = eqPkt.Buffer;
			Assert(raw.Length == 28
				&& raw[4] == 23 && raw[5] == 24 && raw[6] == 1
				&& BitConverter.ToUInt16(raw, 7) == 22166 && raw[9] == 5
				&& BitConverter.ToUInt16(raw, 12) == 61044
				&& raw[22] == 10 && raw[23] == 3
				&& BitConverter.ToUInt16(raw, 24) == 22999
				&& raw[26] == 0 && raw[27] == 0,
				"T185 [C-02] PetPackets.EquipLogin 28B offsets verified (SocketID@12, Forge@22, BombID@23, SewID@24, SaddleEnhance@26)");

			// 2. [C-03] SendPetAllStats and AdjustPetAmity both emit AC 8,2 statId=34
			for (byte s = 1; s <= 4; s++) p1.RemovePet(s, false);
			PetData pet = PetHelper.CreateByNpcId(14162);
			pet.Slot = 1;
			pet.Level = 50;
			pet.Amity = 65;
			p1.AddPet(pet, false);

			DrainOutgoingPackets(p1);
			p1.SendPetAllStats(pet);
			List<byte[]> statPkts = DrainOutgoingPackets(p1);
			Assert(HasPetStatPacket(statPkts, 1, 34, 65u, 0u), "T185 [C-03] SendPetAllStats emitted statId=34 (Amity=65)");

			DrainOutgoingPackets(p1);
			Assert(p1.AdjustPetAmity(14162, 5), "T185 [C-03] AdjustPetAmity(+5) succeeded");
			List<byte[]> amityPkts = DrainOutgoingPackets(p1);
			Assert(HasPetStatPacket(amityPkts, 1, 34, 70u, 0u), "T185 [C-03] AdjustPetAmity emitted statId=34 (Amity=70)");

			// 3. [C-05] RefreshRebornPetClient emits 15,2 (remove) BEFORE 15,1 (add) and 8,2 (stats)
			p1.SetActivePet(1, false);
			DrainOutgoingPackets(p1);
			p1.RefreshRebornPetClient(pet);
			List<byte[]> refPkts = DrainOutgoingPackets(p1);
			int idxRem = refPkts.FindIndex(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 15 && b[5] == 2; });
			int idxAdd = refPkts.FindIndex(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 15 && b[5] == 1; });
			int idxStat = refPkts.FindIndex(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 8 && b[5] == 2; });
			Assert(idxRem >= 0 && idxAdd > idxRem && idxStat > idxAdd && p1.ActivePetSlot == 1,
				"T185 [C-05] RefreshRebornPetClient sent 15,2 -> 15,1 -> 8,2 and restored ActivePetSlot");

			// 4. [B-09] Type 52 rainbow gem fallback ATK when equip has no native positive combat stats
			ushort rainbowJewelId = 0;
			ushort neutralEquipId = 0;
			foreach (ItemPriceInfo info in ItemDatLoader.GetAll())
			{
				if (info == null) continue;
				if (rainbowJewelId == 0 && info.Type == 52 && info.Rank > 0)
				{
					rainbowJewelId = info.ItemID;
				}
				if (neutralEquipId == 0 && info.WearAt >= 1 && info.WearAt <= 6)
				{
					PhxItemInfo phx = itemDat.GetItemByID(info.ItemID);
					if (phx != null && phx.StatusType != null && phx.StatusUp != null)
					{
						bool anyPosCombat = false;
						int len = Math.Min(phx.StatusType.Length, phx.StatusUp.Length);
						for (int j = 0; j < len; j++)
						{
							ushort st = phx.StatusType[j];
							if ((st == 210 || st == 211 || st == 214 || st == 215 || st == 216) && phx.StatusUp[j] > 100)
							{
								anyPosCombat = true;
								break;
							}
						}
						if (!anyPosCombat) neutralEquipId = info.ItemID;
					}
				}
				if (rainbowJewelId != 0 && neutralEquipId != 0) break;
			}
			if (rainbowJewelId != 0 && neutralEquipId != 0)
			{
				PetData gemPet = new PetData();
				gemPet.EnsureArrays();
				gemPet.EquipIds[0] = neutralEquipId;
				gemPet.EquipSockets[0] = 0;
				gemPet.RecalcEquipBonuses(itemDat);
				int atkWithoutGem = gemPet.EquipAtk;
				gemPet.EquipSockets[0] = rainbowJewelId;
				gemPet.RecalcEquipBonuses(itemDat);
				Assert(gemPet.EquipAtk > atkWithoutGem,
					"T185 [B-09] Type 52 rainbow gem (" + rainbowJewelId + ") on neutral equip (" + neutralEquipId + ") granted fallback ATK (" + atkWithoutGem + " -> " + gemPet.EquipAtk + ")");
			}

			// 5. [B-12] Broken saddle (EquipDamages[5] == 100) grants zero bonus; intact saddle grants bonus
			pet.EnsureArrays();
			pet.Str = 60;
			pet.EquipIds[5] = 25535; // 猛擊馬鞍 (+33.3% ATK)
			pet.EquipDamages[5] = 0;
			int atkNoMount = p1.FullAtk;
			p1.MountPet(1, false);
			p1.RecalcMountedSaddleBonuses(false);
			int atkIntactSaddle = p1.FullAtk;
			Assert(atkIntactSaddle > atkNoMount, "T185 [B-12] Intact saddle (damage=0) increased FullAtk (" + atkNoMount + " -> " + atkIntactSaddle + ")");
			pet.EquipDamages[5] = 100;
			p1.RecalcMountedSaddleBonuses(false);
			Assert(p1.FullAtk == atkNoMount, "T185 [B-12] Broken saddle (damage=100) granted zero saddle ATK (" + p1.FullAtk + " == " + atkNoMount + ")");

			// 6. [C-10] BuildMountPetPacket (AC 15,16) outputs SewID when present
			pet.EquipIds[0] = 22166;
			pet.EquipSewIds[0] = 22999;
			SendPacket mountPkt = p1.BuildMountPetPacket(1, pet.NpcID);
			byte[] mRaw = mountPkt.Buffer;
			Assert(mRaw.Length >= 19 && mRaw[4] == 15 && mRaw[5] == 16 && BitConverter.ToUInt16(mRaw, 17) == 22999,
				"T185 [C-10] BuildMountPetPacket (AC 15,16) encoded SewID=22999 for slot 0");
			p1.DismountPet(false);

			// 7. [F-07] & [B-10] EquipManager SewID appearance & unequip CurHP/CurSP clamp
			Item sewnEquip = new Item(itemDat.GetItemByID(22166) ?? new PhxItemInfo { ItemID = 22166 });
			sewnEquip.SewID = 22888;
			p1.Wear(1, sewnEquip);
			byte[] wornArr = new List<byte>(p1.Worn_Equips).ToArray();
			Assert(wornArr.Length >= 2 && BitConverter.ToUInt16(wornArr, 0) == 22888,
				"T185 [F-07] Worn_Equips emitted SewID=22888 instead of raw ItemID");
			byte[] fullEqArr = new List<byte>(p1.FullEqData).ToArray();
			Assert(fullEqArr.Length >= 2 && BitConverter.ToUInt16(fullEqArr, 0) == 22888,
				"T185 [F-07] FullEqData emitted SewID=22888 instead of raw ItemID");

			// Unequip via AC 23,12 with artificially elevated CurHP/CurSP and verify clamp
			p1.Inv.RemoveAll(true);
			p1.CurHP = p1.FullHP + 500;
			p1.CurSP = p1.FullSP + 300;
			RecievePacket unwearPkt = BuildRawClientPacket(23, 12, 1, 1);
			p1.ProcessSocket(unwearPkt);
			Assert(p1.CurHP <= p1.FullHP && p1.CurSP <= p1.FullSP,
				"T185 [B-10] Unequipping via AC 23,12 clamped CurHP<=FullHP and CurSP<=FullSP");
		}
		finally
		{
			p1.DismountPet(false);
			p1.SetActivePet(0, false);
			p1.unWear(1);
			p1.Inv.RemoveAll(true);
		}
	}

	public static void T206_Pet_ProportionalNpcGrowthAndFairReborn(Phase4Ctx c)
	{
		Console.WriteLine("[T206] Pet Npc.dat Proportional Growth (+3/+5) & Fair RebornPetInPlace (No Lv.157 Floor)");
		Player p1 = c.P1;
		PetData.PetGrowthWeightsResolver prevResolver = PetData.ResolveGrowthWeightsFunc;
		try
		{
			// 206a. ServerBootstrap wired ResolveGrowthWeightsFunc; TestEnv.WirePetGrowthWeights also binds cleanly
			Assert(PetData.ResolveGrowthWeightsFunc != null, "206a PetData.ResolveGrowthWeightsFunc wired by ServerBootstrap");
			TestEnv.WirePetGrowthWeights();
			Assert(PetData.ResolveGrowthWeightsFunc != null, "206a TestEnv.WirePetGrowthWeights bound cleanly");

			// Per-level monotonicity and exact total (+3 base / +5 reborn) across Lv.2..Lv.100, including fallback npcId=0
			ushort[] checkIds = new ushort[] { 0, 31264, 31246, 17914 };
			for (int k = 0; k < checkIds.Length; k++)
			{
				ushort nid = checkIds[k];
				for (int lv = 2; lv <= 100; lv++)
				{
					int[] dBase = PetData.ComputeLevelUpStatDelta(nid, lv, false);
					int sumBase = dBase[0] + dBase[1] + dBase[2] + dBase[3] + dBase[4];
					Assert(dBase[0] >= 0 && dBase[1] >= 0 && dBase[2] >= 0 && dBase[3] >= 0 && dBase[4] >= 0 && sumBase == 3,
						"206a Non-reborn delta valid for npc=" + nid + " lv=" + lv + " sum=" + sumBase);

					int[] dReb = PetData.ComputeLevelUpStatDelta(nid, lv, true);
					int sumReb = dReb[0] + dReb[1] + dReb[2] + dReb[3] + dReb[4];
					Assert(dReb[0] >= 0 && dReb[1] >= 0 && dReb[2] >= 0 && dReb[3] >= 0 && dReb[4] >= 0 && sumReb == 5,
						"206a Reborn delta valid for npc=" + nid + " lv=" + lv + " sum=" + sumReb);
				}
			}

			// 206b. Proportional growth over 50 levels matches Npc.dat archetypes
			ushort physNpcId = (NpcDatLoader.Get(31264) != null) ? (ushort)31264 : (ushort)14274;
			PetData physPet = PetHelper.CreateByNpcId(physNpcId, 1);
			Assert(physPet != null && physPet.Level == 1, "206b Created Lv.1 physical pet " + physNpcId);
			ushort pStr0 = physPet.Str, pCon0 = physPet.Con, pInt0 = physPet.Int, pWis0 = physPet.Wis, pAgi0 = physPet.Agi;
			Assert(physPet.GainExp(PetData.ExpForLevel(51, false)) && physPet.Level == 51, "206b Physical pet leveled 1 -> 51");
			int pDStr = physPet.Str - pStr0;
			int pDInt = physPet.Int - pInt0;
			int pTotal = pDStr + (physPet.Con - pCon0) + pDInt + (physPet.Wis - pWis0) + (physPet.Agi - pAgi0);
			NpcInfo physInfo = NpcDatLoader.Get(physNpcId);
			double physSum = (double)(physInfo.STR + physInfo.CON + physInfo.INT + physInfo.WIS + physInfo.AGI);
			double expPhysStr = 150.0 * physInfo.STR / physSum;
			Assert(pTotal == 150 && pDStr > pDInt && Math.Abs((double)pDStr - expPhysStr) <= 2.0,
				"206b Physical pet 50-lv growth total=150, dStr (" + pDStr + ") > dInt (" + pDInt + "), matches Npc.dat ratio (exp=" + expPhysStr.ToString("0.0") + ")");

			ushort magNpcId = (NpcDatLoader.Get(31246) != null) ? (ushort)31246 : (ushort)12095;
			PetData magPet = PetHelper.CreateByNpcId(magNpcId, 1);
			Assert(magPet != null && magPet.Level == 1, "206b Created Lv.1 magic pet " + magNpcId);
			ushort mStr0 = magPet.Str, mCon0 = magPet.Con, mInt0 = magPet.Int, mWis0 = magPet.Wis, mAgi0 = magPet.Agi;
			Assert(magPet.GainExp(PetData.ExpForLevel(51, false)) && magPet.Level == 51, "206b Magic pet leveled 1 -> 51");
			int mDStr = magPet.Str - mStr0;
			int mDInt = magPet.Int - mInt0;
			int mTotal = mDStr + (magPet.Con - mCon0) + mDInt + (magPet.Wis - mWis0) + (magPet.Agi - mAgi0);
			NpcInfo magInfo = NpcDatLoader.Get(magNpcId);
			double magSum = (double)(magInfo.STR + magInfo.CON + magInfo.INT + magInfo.WIS + magInfo.AGI);
			double expMagInt = 150.0 * magInfo.INT / magSum;
			Assert(mTotal == 150 && mDInt > mDStr && Math.Abs((double)mDInt - expMagInt) <= 2.0,
				"206b Magic pet 50-lv growth total=150, dInt (" + mDInt + ") > dStr (" + mDStr + "), matches Npc.dat ratio (exp=" + expMagInt.ToString("0.0") + ")");

			ushort agiNpcId = (NpcDatLoader.Get(17914) != null) ? (ushort)17914 : (ushort)31193;
			PetData agiPet = PetHelper.CreateByNpcId(agiNpcId, 1);
			Assert(agiPet != null && agiPet.Level == 1, "206b Created Lv.1 high-AGI pet " + agiNpcId);
			ushort aStr0 = agiPet.Str, aCon0 = agiPet.Con, aInt0 = agiPet.Int, aWis0 = agiPet.Wis, aAgi0 = agiPet.Agi;
			Assert(agiPet.GainExp(PetData.ExpForLevel(51, false)) && agiPet.Level == 51, "206b High-AGI pet leveled 1 -> 51");
			int aDStr = agiPet.Str - aStr0;
			int aDCon = agiPet.Con - aCon0;
			int aDInt = agiPet.Int - aInt0;
			int aDWis = agiPet.Wis - aWis0;
			int aDAgi = agiPet.Agi - aAgi0;
			int aTotal = aDStr + aDCon + aDInt + aDWis + aDAgi;
			Assert(aTotal == 150 && aDAgi >= aDStr && aDAgi >= aDCon && aDAgi >= aDInt && aDAgi >= aDWis && aDAgi > 30,
				"206b High-AGI pet 50-lv growth total=150 and dAgi (" + aDAgi + ") leads all stats");

			// Reborn 50-level growth grants exact +250 total while preserving weights
			physPet.Reborn = true;
			physPet.Level = 1;
			physPet.TotalExp = 0L;
			ushort rStr0 = physPet.Str, rCon0 = physPet.Con, rInt0 = physPet.Int, rWis0 = physPet.Wis, rAgi0 = physPet.Agi;
			Assert(physPet.GainExp(PetData.ExpForLevel(51, true)) && physPet.Level == 51, "206b Reborn physical pet leveled 1 -> 51");
			int rTotal = (physPet.Str - rStr0) + (physPet.Con - rCon0) + (physPet.Int - rInt0) + (physPet.Wis - rWis0) + (physPet.Agi - rAgi0);
			double expRebPhysStr = 250.0 * physInfo.STR / physSum;
			Assert(rTotal == 250 && (physPet.Str - rStr0) > (physPet.Int - rInt0) && Math.Abs((double)(physPet.Str - rStr0) - expRebPhysStr) <= 2.0,
				"206b Reborn physical pet 50-lv growth total=250, dStr > dInt, matches Npc.dat ratio");

			// 206c. RebornPetInPlace removes Lv.157 Npc.dat stat floor & unifies +5 bonus + Lv.1 reset
			PetData tiger = PetHelper.CreateByNpcId(31264, 1);
			Assert(tiger != null && !tiger.Reborn, "206c Created Lv.1 Tiger Warrior (31264)");
			tiger.Level = 100;
			tiger.TotalExp = PetData.ExpForLevel(100, false);
			ushort tStr0 = tiger.Str, tCon0 = tiger.Con, tInt0 = tiger.Int, tWis0 = tiger.Wis, tAgi0 = tiger.Agi;
			NpcInfo rebornTigerInfo = NpcDatLoader.Get(34073);
			Assert(rebornTigerInfo != null && rebornTigerInfo.STR > tStr0 + 50,
				"206c Npc.dat 34073 has high showcase STR (" + (rebornTigerInfo != null ? rebornTigerInfo.STR : 0) + ")");
			Assert(PetHelper.RebornPetInPlace(tiger, 34073), "206c RebornPetInPlace(31264 -> 34073) succeeded");
			Assert(tiger.Reborn && tiger.NpcID == 34073 && tiger.Level == 1 && tiger.TotalExp == 0L,
				"206c Direct RebornPetInPlace unified Reborn=true, Level=1, TotalExp=0");
			Assert(tiger.Str == (ushort)(tStr0 + 5) && tiger.Con == (ushort)(tCon0 + 5)
				&& tiger.Int == (ushort)(tInt0 + 5) && tiger.Wis == (ushort)(tWis0 + 5) && tiger.Agi == (ushort)(tAgi0 + 5),
				"206c RebornPetInPlace granted exact +5 to each stat with no Lv.157 stat floor jump (STR=" + tiger.Str + ", expected=" + (tStr0 + 5) + ")");

			// Same check for magic pet 31246 -> 34062
			PetData avril = PetHelper.CreateByNpcId(31246, 1);
			Assert(avril != null && !avril.Reborn, "206c Created Lv.1 Avril (31246)");
			ushort avStr0 = avril.Str, avCon0 = avril.Con, avInt0 = avril.Int, avWis0 = avril.Wis, avAgi0 = avril.Agi;
			Assert(PetHelper.RebornPetInPlace(avril, 34062), "206c RebornPetInPlace(31246 -> 34062) succeeded");
			Assert(avril.Reborn && avril.NpcID == 34062 && avril.Level == 1 && avril.TotalExp == 0L
				&& avril.Str == (ushort)(avStr0 + 5) && avril.Con == (ushort)(avCon0 + 5)
				&& avril.Int == (ushort)(avInt0 + 5) && avril.Wis == (ushort)(avWis0 + 5) && avril.Agi == (ushort)(avAgi0 + 5),
				"206c Avril RebornPetInPlace granted exact +5 without Lv.157 INT jump (INT=" + avril.Int + ", expected=" + (avInt0 + 5) + ")");

			// 206d. AC44 path (PerformReborn followed by RebornPetInPlace) must NOT double-apply +5 bonus
			PetData loka = PetHelper.CreateByNpcId(14162, 1);
			Assert(loka != null, "206d Created Lv.1 Loka (14162)");
			loka.EnsureArrays();
			for (int i = 0; i < loka.EquipIds.Length; i++) loka.EquipIds[i] = 0;
			loka.Level = 30;
			loka.TotalExp = PetData.ExpForLevel(30, false);
			loka.Amity = 60;
			loka.Reborn = false;
			loka.FullRestore();
			ushort lStr0 = loka.Str, lCon0 = loka.Con, lInt0 = loka.Int, lWis0 = loka.Wis, lAgi0 = loka.Agi;
			Assert(p1.AddPet(loka, false), "206d Added Loka to player");
			Wonderland_Private_Server.ActionCodes.AC44 ac44 = new Wonderland_Private_Server.ActionCodes.AC44();
			DrainOutgoingPackets(p1);
			ac44.ProcessPkt(p1, BuildRawClientPacket(44, 1, loka.Slot));
			DrainOutgoingPackets(p1);
			Assert(loka.Reborn && loka.NpcID == 31025 && loka.Level == 1 && loka.TotalExp == 0L,
				"206d AC44 reborn transformed Loka 14162 -> 31025 at Lv.1");
			Assert(loka.Str == (ushort)(lStr0 + 5) && loka.Con == (ushort)(lCon0 + 5)
				&& loka.Int == (ushort)(lInt0 + 5) && loka.Wis == (ushort)(lWis0 + 5) && loka.Agi == (ushort)(lAgi0 + 5),
				"206d AC44 path applied +5 exactly once (no double +5 and no Npc.dat floor)");
		}
		finally
		{
			PetData.ResolveGrowthWeightsFunc = prevResolver;
			for (byte s = 1; s <= 4; s++) p1.RemovePet(s, false);
			DrainOutgoingPackets(p1);
		}
	}
	public static void T215_ProtocolSaddleAndBroochRegressions(Phase4Ctx c)
	{
		Console.WriteLine("[T215] S->C Protocol Fixes (Trade 25,20/23 & Tent 62,19/20), Saddle Linear Formula (+200 cap) & Brooch Panel/Forge (+30 HP/lv)");
		Player p1 = c.P1;
		Player p2 = c.P2;
		PhxItemDat itemDat = c.ItemDat;

		for (byte s = 1; s <= 4; s++) p1.RemovePet(s, false);
		p1.DismountPet(false);
		p1.Inv.RemoveAll(true);
		p2.Inv.RemoveAll(true);

		try
		{
			// 215a. Saddle linear formula (+0, +20, +100, +200) & MaxSaddleForge == 200
			Assert(Player.MaxSaddleForge == 200,
				"215a MaxSaddleForge unified to 200 in Player");

			PetData saddlePet = new PetData();
			saddlePet.NpcID = 23001;
			saddlePet.Name = "SaddleTestPet";
			saddlePet.Level = 50;
			saddlePet.Str = 100;
			saddlePet.Con = 80;
			saddlePet.Int = 90;
			saddlePet.Wis = 70;
			saddlePet.Agi = 60;
			saddlePet.Amity = 60;
			saddlePet.EnsureArrays();
			saddlePet.FullRestore();

			Assert(Player.ComputeSaddleBonusValue(saddlePet, 25535, 0) == saddlePet.RawAtk / 3,
				"215a 25535 +0 matches exact integer RawAtk/3");
			Assert(Player.ComputeSaddleBonusValue(saddlePet, 25535, 20) == (int)Math.Round((double)saddlePet.RawAtk * (1.0 / 3.0 + 20.0 * 0.005)),
				"215a 25535 +20 matches linear 1/3 + 10% formula");
			Assert(Player.ComputeSaddleBonusValue(saddlePet, 25535, 100) == (int)Math.Round((double)saddlePet.RawAtk * (1.0 / 3.0 + 100.0 * 0.005)),
				"215a 25535 +100 matches linear 1/3 + 50% formula");
			Assert(Player.ComputeSaddleBonusValue(saddlePet, 25535, 200) == (int)Math.Round((double)saddlePet.RawAtk * (1.0 / 3.0 + 200.0 * 0.005)),
				"215a 25535 +200 matches linear 1/3 + 100% formula");
			Assert(Player.ComputeSaddleBonusValue(saddlePet, 25535, 250) == Player.ComputeSaddleBonusValue(saddlePet, 25535, 200),
				"215a 25535 >200 clamps to 200");
			Assert(Player.ComputeSaddleBonusValue(saddlePet, 25536, 20) == (int)Math.Round((double)saddlePet.RawMatk * (1.0 / 3.0 + 20.0 * 0.005)),
				"215a 25536 +20 MATK formula");
			Assert(Player.ComputeSaddleBonusValue(saddlePet, 25208, 20) == (int)Math.Round((double)saddlePet.RawSpd * (1.0 / 3.0 + 20.0 * 0.005)),
				"215a 25208 +20 SPD formula");
			Assert(Player.ComputeSaddleBonusValue(saddlePet, 25641, 20) == (int)Math.Round((double)saddlePet.RawHP * (1.0 / 3.0 + 20.0 * 0.005)),
				"215a 25641 +20 HP formula");
			Assert(Player.ComputeSaddleBonusValue(saddlePet, 25539, 20) == (int)Math.Round((double)saddlePet.RawDef * (1.0 / 5.0 + 20.0 * 0.005)),
				"215a 25539 +20 DEF (1/5 + 10%) formula");
			Assert(Player.ComputeSaddleBonusValue(saddlePet, 25625, 20) == (int)Math.Round((double)saddlePet.RawMdef * (1.0 / 5.0 + 20.0 * 0.005)),
				"215a 25625 +20 MDEF (1/5 + 10%) formula");
			Assert(Player.ComputeSaddleBonusValue(saddlePet, 25540, 20) == -(saddlePet.RawSpd / 3),
				"215a 25540 remains fixed -(RawSpd / 3)");

			int basePlayerAtk = p1.FullAtk;
			saddlePet.EquipIds[5] = 25535;
			saddlePet.EquipForges[5] = 20;
			Assert(p1.AddPet(saddlePet, false), "215a Added saddle pet");
			Assert(p1.MountPet(saddlePet.Slot, false), "215a Mounted saddle pet");
			int expAtk20 = Player.ComputeSaddleBonusValue(saddlePet, 25535, 20);
			Assert(p1.FullAtk == basePlayerAtk + expAtk20,
				"215a Mounted player FullAtk synced to +20 saddle bonus (" + expAtk20 + ")");
			saddlePet.EquipForges[5] = 100;
			p1.RecalcMountedSaddleBonuses(false);
			int expAtk100 = Player.ComputeSaddleBonusValue(saddlePet, 25535, 100);
			Assert(p1.FullAtk == basePlayerAtk + expAtk100,
				"215a Mounted player FullAtk synced to +100 saddle bonus (" + expAtk100 + ")");
			p1.DismountPet(false);

			// 215b. Brooches (25207/25799/25810/25821): Amity <100 vs 100, SendPetAllStats 41/43/210/215,
			// AdjustPetAmity crossing 100 refresh, no combat double-multiply, +6 forge => FullHP +180
			PetData broochPet = new PetData();
			broochPet.NpcID = 14001;
			broochPet.Name = "BroochTestPet";
			broochPet.Level = 40;
			broochPet.Str = 80;
			broochPet.Con = 60;
			broochPet.Int = 75;
			broochPet.Wis = 50;
			broochPet.Agi = 50;
			broochPet.Amity = 99;
			broochPet.EnsureArrays();
			broochPet.RecalcEquipBonuses(itemDat);
			broochPet.FullRestore();
			int baseHp = broochPet.FullHP;
			int baseAtk = broochPet.FullAtk;
			int baseMatk = broochPet.FullMatk;

			broochPet.SetEquip(6, 25207, 0);
			broochPet.EquipForges[5] = 6;
			broochPet.RecalcEquipBonuses(itemDat);
			Assert(broochPet.FullHP == baseHp + 180,
				"215b 25207 +6 forge increased FullHP by +180 (" + baseHp + " -> " + broochPet.FullHP + ")");
			Assert(broochPet.FullAtk == baseAtk && broochPet.FullMatk == baseMatk,
				"215b Amity 99 does not apply 25207 ATK/MATK multiplier");

			// Damaged brooch (Damage=100) disables both +180 HP forge and ATK/MATK multiplier
			broochPet.Amity = 100;
			broochPet.EquipDamages[5] = 100;
			broochPet.RecalcEquipBonuses(itemDat);
			Assert(broochPet.FullHP == baseHp && broochPet.FullAtk == baseAtk && broochPet.FullMatk == baseMatk,
				"215b Damaged brooch (Damage=100) grants zero HP forge and zero ATK/MATK multiplier");

			// Intact brooch at Amity 100: panel stats & SendPetAllStats & no combat double-multiply
			broochPet.EquipDamages[5] = 0;
			broochPet.RecalcEquipBonuses(itemDat);
			Assert(broochPet.FullHP == baseHp + 180,
				"215b Restored intact 25207 +6 gives FullHP +180");
			Assert(broochPet.FullAtk == baseAtk * 2 && broochPet.FullMatk == baseMatk * 2,
				"215b Intact 25207 at Amity 100 doubles FullAtk and FullMatk");
			Assert(BattleManager.GetEffectivePetAttackStat(broochPet, false) == broochPet.FullAtk &&
				BattleManager.GetEffectivePetAttackStat(broochPet, true) == broochPet.FullMatk,
				"215b BattleManager.GetEffectivePetAttackStat matches FullAtk/FullMatk without double-multiply");

			// Tiered brooches (25799 +10%, 25810 +20%, 25821 +30%) +6 forge HP check
			ushort[] tierIds = new ushort[] { 25799, 25810, 25821 };
			int[] tierPcts = new int[] { 10, 20, 30 };
			for (int ti = 0; ti < tierIds.Length; ti++)
			{
				broochPet.SetEquip(6, tierIds[ti], 0);
				broochPet.EquipForges[5] = 6;
				broochPet.RecalcEquipBonuses(itemDat);
				int expAtk = (int)(((long)(broochPet.RawAtk + broochPet.EquipAtk) * (100L + (long)tierPcts[ti]) + 50L) / 100L);
				int expMatk = (int)(((long)(broochPet.RawMatk + broochPet.EquipMatk) * (100L + (long)tierPcts[ti]) + 50L) / 100L);
				Assert(broochPet.FullHP == baseHp + 180 && broochPet.FullAtk == expAtk && broochPet.FullMatk == expMatk,
					"215b Brooch " + tierIds[ti] + " +6 at Amity 100 grants HP+180 and +" + tierPcts[ti] + "% ATK/MATK");
				Assert(BattleManager.GetEffectivePetAttackStat(broochPet, false) == expAtk &&
					BattleManager.GetEffectivePetAttackStat(broochPet, true) == expMatk,
					"215b Brooch " + tierIds[ti] + " does not double-multiply in BattleManager");
			}

			// SendPetAllStats & AdjustPetAmity crossing 100 threshold refresh
			broochPet.SetEquip(6, 25207, 0);
			broochPet.EquipForges[5] = 0;
			broochPet.Amity = 99;
			broochPet.RecalcEquipBonuses(itemDat);
			Assert(p1.AddPet(broochPet, false), "215b Added brooch pet to player");
			DrainOutgoingPackets(p1);
			Assert(p1.AdjustPetAmity(broochPet.NpcID, 1), "215b AdjustPetAmity 99->100 succeeded");
			List<byte[]> upPkts = DrainOutgoingPackets(p1);
			Assert(HasPetStatPacket(upPkts, broochPet.Slot, 41, (uint)broochPet.FullAtk, 0) &&
				HasPetStatPacket(upPkts, broochPet.Slot, 210, (uint)(broochPet.FullAtk - broochPet.RawAtk), 0) &&
				HasPetStatPacket(upPkts, broochPet.Slot, 43, (uint)broochPet.FullMatk, 0) &&
				HasPetStatPacket(upPkts, broochPet.Slot, 215, (uint)(broochPet.FullMatk - broochPet.RawMatk), 0),
				"215b AdjustPetAmity 99->100 refreshed statId 41/210/43/215 with brooch bonus");

			Assert(p1.AdjustPetAmity(broochPet.NpcID, -1), "215b AdjustPetAmity 100->99 succeeded");
			List<byte[]> dnPkts = DrainOutgoingPackets(p1);
			Assert(HasPetStatPacket(dnPkts, broochPet.Slot, 41, (uint)broochPet.FullAtk, 0) &&
				HasPetStatPacket(dnPkts, broochPet.Slot, 210, (uint)(broochPet.FullAtk - broochPet.RawAtk), 0),
				"215b AdjustPetAmity 100->99 refreshed statId 41/210 back to base");

			// 215c. TradeManager.SetOfferItem & SetOfferGold must NOT emit mis-sent AC 25,23 / AC 25,20
			p1.SetGold(500);
			p2.SetGold(100);
			p1.Inv.AddItem(41001, 2);
			byte offerSlot = 0;
			Assert(p1.Inv.ContainsItem(41001, out offerSlot), "215c p1 has 41001");
			string trMsg;
			Assert(TradeManager.RequestTrade(p1, p2, out trMsg), "215c RequestTrade");
			Assert(TradeManager.AcceptTrade(p2, p1.CharID, out trMsg), "215c AcceptTrade");
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);
			Assert(TradeManager.SetOfferItem(p1, offerSlot, 1, out trMsg), "215c SetOfferItem");
			Assert(TradeManager.SetOfferGold(p1, 100, out trMsg), "215c SetOfferGold");
			List<byte[]> trP1 = DrainOutgoingPackets(p1);
			List<byte[]> trP2 = DrainOutgoingPackets(p2);
			Assert(!trP1.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 25 && (b[5] == 20 || b[5] == 23); }) &&
				!trP2.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 25 && (b[5] == 20 || b[5] == 23); }),
				"215c SetOfferItem/SetOfferGold emitted zero mis-sent AC 25,20 or AC 25,23 packets");
			TradeManager.CancelTrade(p1);

			// 215d. Tent SetFloor2Color / SetWall2Color must NOT emit dead AC 62,19 / AC 62,20
			p1.Tent.SetEnlarged(true);
			DrainOutgoingPackets(p1);
			p1.Tent.SetFloor2Color(39120);
			p1.Tent.SetWall2Color(39125);
			List<byte[]> tentPkts = DrainOutgoingPackets(p1);
			Assert(p1.Tent.Floor2Color == 39120 && p1.Tent.Wall2Color == 39125,
				"215d Tent 2F color fields still updated");
			Assert(!tentPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 62 && (b[5] == 19 || b[5] == 20); }),
				"215d Tent emitted zero dead AC 62,19 or AC 62,20 packets");

			// 215e. Pet login LoadPets + HydrateLoadedPets must preserve equipped CurHP (not chop to RawHP)
			PetData hpPet = new PetData();
			hpPet.NpcID = 14162;
			hpPet.Name = "LoginHpPet";
			hpPet.Level = 30;
			hpPet.Str = 60;
			hpPet.Con = 60;
			hpPet.Int = 50;
			hpPet.Wis = 50;
			hpPet.Agi = 50;
			hpPet.EnsureArrays();
			hpPet.SetEquip(6, 25207, 0, 6, 0, 0, 0); // +6 brooch => +180 MaxHP
			int rawHpBefore = hpPet.RawHP;
			hpPet.CurHP = rawHpBefore + 180;
			p1.LoadPets(new PetData[] { hpPet });
			PetHelper.HydrateLoadedPets(p1);
			PetData hydratedHpPet = p1.GetPet(1);
			Assert(hydratedHpPet != null && hydratedHpPet.FullHP == rawHpBefore + 180 && hydratedHpPet.CurHP == rawHpBefore + 180,
				"215e LoadPets + HydrateLoadedPets preserved equipped CurHP (" + (hydratedHpPet != null ? hydratedHpPet.CurHP : -1) + "/" + (rawHpBefore + 180) + ")");

			// 215f. Dismissing non-last pet via AC 15,2 clears only target slot (sparse-slot model, no resync)
			for (byte s = 1; s <= 4; s++) p1.RemovePet(s, false);
			ushort[] fourNpcs = new ushort[] { 14162, 23001, 17162, 14081 };
			for (int k = 0; k < fourNpcs.Length; k++)
			{
				PetData mp = new PetData();
				mp.NpcID = fourNpcs[k];
				mp.Name = "Pet" + (k + 1);
				mp.Level = 20;
				mp.EnsureArrays();
				Assert(p1.AddPet(mp, false), "215f Added party pet " + (k + 1));
			}
			DrainOutgoingPackets(p1);
			AC15 ac15 = new AC15();
			RecievePacket dismissPkt = new RecievePacket(new byte[] { 244, 68, 3, 0, 15, 2, 3 });
			dismissPkt.SetPtr(4);
			dismissPkt.Unpack8(); // consume AC 15
			ac15.ProcessPkt(p1, dismissPkt);
			List<byte[]> dismissOut = DrainOutgoingPackets(p1);
			bool removedSlot3 = dismissOut.Exists(delegate(byte[] b) { return b.Length >= 11 && b[4] == 15 && b[5] == 2 && b[10] == 3; });
			bool removedSlot4 = dismissOut.Exists(delegate(byte[] b) { return b.Length >= 11 && b[4] == 15 && b[5] == 2 && b[10] == 4; });
			bool readdedAny = dismissOut.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 15 && b[5] == 1; });
			Assert(removedSlot3 && !removedSlot4 && !readdedAny
				&& p1.PetCount == 3 && p1.GetPet(3) == null && p1.GetPet(4) != null && p1.GetPet(4).NpcID == 14081,
				"215f AC 15,2 dismiss slot 3 emitted single 15,2(3) and kept slot 4 (14081) untouched");
		}
		finally
		{
			TradeManager.CancelTrade(p1);
			p1.DismountPet(false);
			for (byte s = 1; s <= 4; s++) p1.RemovePet(s, false);
			p1.Inv.RemoveAll(true);
			p2.Inv.RemoveAll(true);
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);
		}
	}

	public static void T220_Pet_SparseSlotModelAndLoginCompaction(Phase4Ctx c)
	{
		Player p1 = c.P1;
		CharacterDataBase cdb = c.Cdb;
		Console.WriteLine("[T220] Fixed 4-Slot Sparse Pet Model (AC31 Deposit / CompanionLeave / Withdraw First-Free / Login Compaction)");

		AC31.CleanupPlayer(c.Cid1);
		cdb.SavePetStorage(c.Cid1, new PetData[10]);
		QuestEventEngine.ClearPlayerState(c.Cid1);
		for (byte s = 1; s <= 4; s++) p1.RemovePet(s, false);

		FieldInfo fiMaps = typeof(EveEventLoader).GetField("_maps", BindingFlags.NonPublic | BindingFlags.Static);
		Dictionary<ushort, EvMap> mapsDict = (Dictionary<ushort, EvMap>)fiMaps.GetValue(null);

		try
		{
			// 1. Seed 4 pets: [1=Loka(14162), 2=Warhorse(17287, mounted), 3=Nise(14081), 4=Snow(31148, active)]
			PetData pLoka = PetHelper.CreateByNpcId(14162);
			PetData pHorse = PetHelper.CreateByNpcId(17287);
			PetData pNise = PetHelper.CreateByNpcId(14081);
			PetData pSnow = PetHelper.CreateByNpcId(31148);
			Assert(pLoka != null && pHorse != null && pNise != null && pSnow != null, "220a Created 4 party pets");
			Assert(p1.AddPet(pLoka, false) && p1.AddPet(pHorse, false) && p1.AddPet(pNise, false) && p1.AddPet(pSnow, false),
				"220a Added 4 pets into slots 1..4");
			Assert(p1.MountPet(2, false) && p1.MountedPetSlot == 2, "220a Mounted Warhorse in slot 2");
			Assert(p1.SetActivePet(4, false) && p1.ActivePetSlot == 4, "220a Activated Snow in slot 4");

			// 1a. Deposit slot 1 (Loka) via AC31 -> emits single AC 15,2(1); does NOT dismount slot 2, rest slot 4, or re-add
			AC31 ac31 = new AC31();
			DrainOutgoingPackets(p1);
			ac31.ProcessPkt(p1, BuildAc31ClientPacket(3, 1));
			List<byte[]> depOut = DrainOutgoingPackets(p1);
			int depRemCount = 0;
			bool depRemSlot1 = false;
			bool depDismount = false;
			bool depRest = false;
			bool depReAdd = false;
			for (int i = 0; i < depOut.Count; i++)
			{
				byte[] b = depOut[i];
				if (b == null || b.Length < 6) continue;
				if (b[4] == 15 && b[5] == 2 && b.Length >= 11)
				{
					depRemCount++;
					if (b[10] == 1) depRemSlot1 = true;
				}
				if (b[4] == 15 && b[5] == 17) depDismount = true;
				if (b[4] == 19 && b[5] == 2) depRest = true;
				if (b[4] == 15 && b[5] == 1) depReAdd = true;
			}
			Assert(depRemCount == 1 && depRemSlot1 && !depDismount && !depRest && !depReAdd,
				"220b AC31 deposit slot 1 emitted only AC 15,2(1) with no dismount/rest/re-add");
			Assert(p1.MountedPetSlot == 2 && p1.ActivePetSlot == 4
				&& p1.GetPet(1) == null
				&& p1.GetPet(2) != null && p1.GetPet(2).NpcID == 17287
				&& p1.GetPet(3) != null && p1.GetPet(3).NpcID == 14081
				&& p1.GetPet(4) != null && p1.GetPet(4).NpcID == 31148,
				"220b After AC31 deposit slot 1: MountedPetSlot=2, ActivePetSlot=4, slot 1=null, slots 2..4 unchanged");

			// 1b. Remove slot 3 (Nise) via QuestEventEngine CompanionLeave (dp=3, d1=2, d2=14081)
			EvMap leaveMap = new EvMap();
			EvEvent leaveEv = new EvEvent { clickID = 1, ubyte1 = 1 };
			EvSub leaveSub = new EvSub { subIndex = 1, words = new ushort[6] { 0, 0, 0, 0, 0, 256 } };
			leaveSub.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 3, d1 = 2, d2 = 14081 });
			leaveEv.subs.Add(leaveSub);
			leaveMap.events[1] = leaveEv;
			mapsDict[65496] = leaveMap;
			try
			{
				EvNpc leaveNpc = new EvNpc { clickId = 1, npcId = 14081 };
				leaveNpc.ev.Add(1);
				DrainOutgoingPackets(p1);
				Assert(QuestEventEngine.StartNpcInteraction(p1, 65496, 1, leaveNpc), "220c CompanionLeave event ran");
				List<byte[]> leaveOut = DrainOutgoingPackets(p1);
				int lvRemCount = 0;
				bool lvRemSlot3 = false;
				bool lvDismount = false;
				bool lvRest = false;
				bool lvReAdd = false;
				for (int i = 0; i < leaveOut.Count; i++)
				{
					byte[] b = leaveOut[i];
					if (b == null || b.Length < 6) continue;
					if (b[4] == 15 && b[5] == 2 && b.Length >= 11)
					{
						lvRemCount++;
						if (b[10] == 3) lvRemSlot3 = true;
					}
					if (b[4] == 15 && b[5] == 17) lvDismount = true;
					if (b[4] == 19 && b[5] == 2) lvRest = true;
					if (b[4] == 15 && b[5] == 1) lvReAdd = true;
				}
				Assert(lvRemCount == 1 && lvRemSlot3 && !lvDismount && !lvRest && !lvReAdd,
					"220c CompanionLeave slot 3 emitted only AC 15,2(3) with no dismount/rest/re-add");
				Assert(p1.MountedPetSlot == 2 && p1.ActivePetSlot == 4
					&& p1.GetPet(1) == null
					&& p1.GetPet(2) != null && p1.GetPet(2).NpcID == 17287
					&& p1.GetPet(3) == null
					&& p1.GetPet(4) != null && p1.GetPet(4).NpcID == 31148,
					"220c After CompanionLeave slot 3: MountedPetSlot=2, ActivePetSlot=4, slots 1 & 3=null, slots 2 & 4 unchanged");
			}
			finally
			{
				mapsDict.Remove(65496);
			}

			// 2. Withdraw Loka from storage slot 1 -> must fill first empty slot (slot 1), matching client RE_00815228
			DrainOutgoingPackets(p1);
			ac31.ProcessPkt(p1, BuildAc31ClientPacket(2, 1));
			List<byte[]> wdOut = DrainOutgoingPackets(p1);
			int idxAdd14162 = wdOut.FindIndex(delegate(byte[] b)
			{
				return b != null && b.Length >= 14 && b[4] == 15 && b[5] == 1 && BitConverter.ToUInt32(b, 10) == 14162u;
			});
			int idxAck31_5 = wdOut.FindIndex(delegate(byte[] b)
			{
				return b != null && b.Length >= 8 && b[4] == 31 && b[5] == 5 && b[6] == 1 && b[7] == 1;
			});
			Assert(idxAdd14162 >= 0 && idxAck31_5 >= 0 && idxAdd14162 < idxAck31_5,
				"220d AC31 withdraw emitted AC 15,1 before AC 31,5(storageSlot=1, petSlot=1)");
			Assert(p1.GetPet(1) != null && p1.GetPet(1).NpcID == 14162 && p1.GetPet(1).Slot == 1
				&& p1.GetPet(2) != null && p1.GetPet(2).NpcID == 17287
				&& p1.GetPet(3) == null
				&& p1.GetPet(4) != null && p1.GetPet(4).NpcID == 31148
				&& p1.MountedPetSlot == 2 && p1.ActivePetSlot == 4,
				"220d Withdraw filled first empty slot 1 without disturbing mounted slot 2 or active slot 4");

			// Next AddPet fills the next first empty slot (slot 3)
			PetData pGryphon = PetHelper.CreateByNpcId(30105);
			Assert(pGryphon != null && p1.AddPet(pGryphon, false) && pGryphon.Slot == 3 && p1.GetPet(3) == pGryphon,
				"220d Subsequent AddPet filled next first empty slot 3");

			// 3. Offline sparse DB round-trip (slots 2 and 4) -> login LoadPets + SendAllPetsOnLogin compacts to 1..2
			Assert(p1.RemovePet(1, false) && p1.RemovePet(3, false), "220e Cleared slots 1 and 3 to create sparse DB state (slots 2 & 4)");
			Assert(cdb.SavePets(c.Cid1, p1.GetPetsSnapshot()), "220e SavePets persisted sparse slots 2 and 4 to DB");
			List<PetData> rawDbPets = cdb.LoadPets(c.Cid1);
			Assert(rawDbPets != null && rawDbPets.Count == 2
				&& rawDbPets[0].Slot == 2 && rawDbPets[0].NpcID == 17287
				&& rawDbPets[1].Slot == 4 && rawDbPets[1].NpcID == 31148 && rawDbPets[1].IsActive,
				"220e DB LoadPets preserved sparse slots 2 (Warhorse) and 4 (Snow, active)");

			// Simulate fresh login into a new Player instance (client memory starts empty)
			Player relogin = CreateTestPlayer(c.Cid1, "T220Relogin", c.ItemDat);
			relogin.LoadPets(rawDbPets);
			PetHelper.HydrateLoadedPets(relogin);
			DrainOutgoingPackets(relogin);
			relogin.SendAllPetsOnLogin();
			List<byte[]> loginOut = DrainOutgoingPackets(relogin);

			Assert(relogin.PetCount == 2
				&& relogin.GetPet(1) != null && relogin.GetPet(1).NpcID == 17287 && relogin.GetPet(1).Slot == 1
				&& relogin.GetPet(2) != null && relogin.GetPet(2).NpcID == 31148 && relogin.GetPet(2).Slot == 2
				&& relogin.GetPet(3) == null && relogin.GetPet(4) == null
				&& relogin.ActivePetSlot == 2 && relogin.MountedPetSlot == 0,
				"220f Login LoadPets compacted sparse DB slots (2,4) -> (1,2) and remapped ActivePetSlot=2");

			List<PetData> compactedDbPets = cdb.LoadPets(c.Cid1);
			Assert(compactedDbPets != null && compactedDbPets.Count == 2
				&& compactedDbPets[0].Slot == 1 && compactedDbPets[0].NpcID == 17287
				&& compactedDbPets[1].Slot == 2 && compactedDbPets[1].NpcID == 31148 && compactedDbPets[1].IsActive,
				"220f Login compaction saved compacted slots (1,2) back to charpets DB");

			List<uint> addedNpcsOnLogin = new List<uint>();
			bool sentActiveSnow = false;
			for (int i = 0; i < loginOut.Count; i++)
			{
				byte[] b = loginOut[i];
				if (b == null || b.Length < 6) continue;
				if (b[4] == 15 && b[5] == 1 && b.Length >= 14)
				{
					addedNpcsOnLogin.Add(BitConverter.ToUInt32(b, 10));
				}
				if (b[4] == 19 && b[5] == 1 && b.Length >= 10 && BitConverter.ToUInt32(b, 6) == 31148u)
				{
					sentActiveSnow = true;
				}
			}
			Assert(addedNpcsOnLogin.Count == 2 && addedNpcsOnLogin[0] == 17287u && addedNpcsOnLogin[1] == 31148u && sentActiveSnow,
				"220f SendAllPetsOnLogin emitted AC 15,1 in compacted order (17287 -> slot 1, 31148 -> slot 2) + AC 19,1 active");
		}
		finally
		{
			p1.DismountPet(false);
			for (byte s = 1; s <= 4; s++) p1.RemovePet(s, false);
			AC31.CleanupPlayer(c.Cid1);
			cdb.SavePetStorage(c.Cid1, new PetData[10]);
			QuestEventEngine.ClearPlayerState(c.Cid1);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T250_Pet_ActivePetSameMapBroadcastDismountGuardAndCapsuleResolve(Phase4Ctx c)
	{
		Console.WriteLine("[T250] Pet SendActivePet same-map broadcast, DismountPet guard, Capsule MountVehicle resolve & RestoreFullHpSpAndSync");
		Player p1 = c.P1;
		Player p2 = c.P2;
		IMap prevMap1 = p1.CurMap;
		IMap prevMap2 = p2.CurMap;
		GenericMap gm12000 = new GenericMap(12000);
		Action<uint, List<PetData>> origPetsSaved = Player.OnPetsSaved;
		Action<uint, Player> origPlayerDirty = Player.OnPlayerDirty;
		Func<ushort, ushort> origResolveVeh = Player.ResolveVehicleIdFunc;
		try
		{
			gm12000.Warp_In(TeleportType.Login, p1, new Game.Maps.WarpData { DstMap = 12000, DstX_Axis = 500, DstY_Axis = 500 }, 0);
			gm12000.Warp_In(TeleportType.Login, p2, new Game.Maps.WarpData { DstMap = 12000, DstX_Axis = 540, DstY_Axis = 500 }, 0);
			for (byte s = 1; s <= 4; s++) p1.RemovePet(s, false);
			p1.DismountPet(false);
			p1.DismountVehicle(false);

			// 250a. SetActivePet broadcasts AC 15,1 to same-map observer p2, symmetric with SetActivePet(0) -> AC 19,7
			PetData pet = PetHelper.CreateByNpcId(14162, 10);
			Assert(p1.AddPet(pet, false), "T250a Added test pet 14162");
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);

			Assert(p1.SetActivePet(pet.Slot, true), "T250a SetActivePet succeeded");
			List<byte[]> p1Act = DrainOutgoingPackets(p1);
			List<byte[]> p2Act = DrainOutgoingPackets(p2);
			bool p1Got19_1 = p1Act.Exists(delegate(byte[] b) { return b.Length >= 10 && b[4] == 19 && b[5] == 1 && BitConverter.ToUInt32(b, 6) == 14162u; });
			bool p2Got15_1 = p2Act.Exists(delegate(byte[] b) { return b.Length >= 10 && b[4] == 15 && b[5] == 1 && BitConverter.ToUInt32(b, 6) == p1.CharID; });
			Assert(p1Got19_1 && p2Got15_1, "T250a SetActivePet sent AC 19,1 to self and broadcast AC 15,1 to same-map observer p2");

			Assert(p1.SetActivePet(0, true), "T250a SetActivePet(0) rest succeeded");
			List<byte[]> p1Rest = DrainOutgoingPackets(p1);
			List<byte[]> p2Rest = DrainOutgoingPackets(p2);
			bool p1Got19_2 = p1Rest.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 19 && b[5] == 2; });
			bool p2Got19_7 = p2Rest.Exists(delegate(byte[] b) { return b.Length >= 10 && b[4] == 19 && b[5] == 7 && BitConverter.ToUInt32(b, 6) == p1.CharID; });
			Assert(p1Got19_2 && p2Got19_7, "T250a SetActivePet(0) sent AC 19,2 to self and broadcast AC 19,7 to same-map observer p2");

			// 250b. DismountPet(true) when NOT mounted emits 0 packets
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);
			p1.DismountPet(true);
			Assert(DrainOutgoingPackets(p1).Count == 0 && DrainOutgoingPackets(p2).Count == 0,
				"T250b DismountPet(true) while not mounted emitted zero redundant packets");

			// 250c. MountVehicle with raw capsule ItemID 48061 resolves ActiveVehicleId to 48044 and broadcasts resolved ID
			TrafficDatLoader.Load(global::System.IO.Path.Combine(SrvDir, "Data", "TrafficSetting.txt"));
			Player.ResolveVehicleIdFunc = TrafficDatLoader.ResolveVehicleId;
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			PhxItemInfo capInfo = c.ItemDat.GetItemByID(48061);
			if (capInfo == null) { capInfo = new PhxItemInfo(); capInfo.ItemID = 48061; }
			InvItem capItem = new InvItem();
			capItem.CopyFrom(capInfo);
			capItem.Ammt = 1;
			p1.Inv.AddItem(capItem, 5, false);
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);

			Assert(p1.MountVehicle(48061, true, 5), "T250c MountVehicle(48061, true, 5) succeeded");
			Assert(p1.ActiveVehicleId == 48044 && p1.ActiveVehicleItemId == 48061,
				"T250c Resolved ActiveVehicleId=48044 while preserving ActiveVehicleItemId=48061");
			List<byte[]> p1Veh = DrainOutgoingPackets(p1);
			List<byte[]> p2Veh = DrainOutgoingPackets(p2);
			bool p1Got15_10 = p1Veh.Exists(delegate(byte[] b) { return b.Length >= 13 && b[4] == 15 && b[5] == 10 && BitConverter.ToUInt16(b, 11) == 48044; });
			bool p2Got15_10 = p2Veh.Exists(delegate(byte[] b) { return b.Length >= 13 && b[4] == 15 && b[5] == 10 && BitConverter.ToUInt16(b, 11) == 48044; });
			Assert(p1Got15_10 && p2Got15_10, "T250c Both self and same-map observer received AC 15,10 with resolved vehicleId=48044");
			p1.DismountVehicle(false);

			// 250d. RestoreFullHpSpAndSync persists pets and marks player dirty
			int petSaveCount = 0;
			int playerDirtyCount = 0;
			Player.OnPetsSaved = delegate(uint cid, List<PetData> list) { if (cid == p1.CharID) petSaveCount++; };
			Player.OnPlayerDirty = delegate(uint cid, Player pl) { if (cid == p1.CharID) playerDirtyCount++; };
			pet.CurHP = 1;
			pet.CurSP = 1;
			DrainOutgoingPackets(p1);
			int healed = p1.RestoreFullHpSpAndSync(true);
			List<byte[]> healPkts = DrainOutgoingPackets(p1);
			bool got8_1 = healPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 8 && b[5] == 1; });
			bool got8_2 = healPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 8 && b[5] == 2; });
			Assert(healed == 1 && pet.CurHP == pet.FullHP && pet.CurSP == pet.FullSP && got8_1 && got8_2 && petSaveCount == 1 && playerDirtyCount == 1,
				"T250d RestoreFullHpSpAndSync restored HP/SP, sent AC 8,1 + AC 8,2, and triggered OnPetsSaved + OnPlayerDirty");
		}
		finally
		{
			Player.OnPetsSaved = origPetsSaved;
			Player.OnPlayerDirty = origPlayerDirty;
			Player.ResolveVehicleIdFunc = origResolveVeh;
			p1.DismountVehicle(false);
			p1.DismountPet(false);
			for (byte s = 1; s <= 4; s++) p1.RemovePet(s, false);
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			gm12000.RemovePlayer(p1);
			gm12000.RemovePlayer(p2);
			p1.CurMap = prevMap1;
			p2.CurMap = prevMap2;
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);
		}
	}

	public static void T254_Pet_EquipStatSymmetryWithPlayer_ChaosAndLimitStone(Phase4Ctx c)
	{
		Console.WriteLine("[T254] Player vs. Pet Equipment Stat Symmetry (Forge +200 + Socket + Chaos/Limit Magic Stone)");
		// Single-stat MAT item (+35), Forge=200 (+400), Socket=61044 (+60), Limit Magic Stone BombID=32 (+192) -> +687 total
		PhxItemInfo bluebird = new PhxItemInfo();
		bluebird.ItemID = 21999;
		bluebird.StatusType = new ushort[] { 215 };
		bluebird.StatusUp = new int[] { 135 }; // +35 MAT

		Equip eqSingle = new Equip();
		eqSingle.CopyFrom(bluebird);
		eqSingle.Forge = 200;
		eqSingle.SocketID = 61044;
		eqSingle.BombID = 32;

		PetData pet = new PetData();
		pet.Level = 57;
		pet.SetEquip(2, 21999, 0, 200, 32, 61044, 0);
		Func<ushort, PhxItemInfo> prevResolver = Item.ItemResolver;
		Func<ushort, byte> prevSpResolver = Item.SpecialStatusResolver;
		try
		{
			PhxItemInfo jewel = c.ItemDat.GetItemByID(61044);
			Assert(jewel != null, "T254a Loaded socket diamond 61044 from Item.dat");
			int jewelBonus = Equip.ComputeSocketStatBonus(bluebird, 61044, 215, 0, delegate(ushort id) { return c.ItemDat.GetItemByID(id); });
			int expectedMat = 35 + 400 + jewelBonus + 192;

			Assert(eqSingle.MAT == expectedMat, "T254a Player Equip.MAT == " + expectedMat + " (got " + eqSingle.MAT + ")");

			// Verify via Equip.ComputeStatBonus directly with PetData-style delegate
			Func<ushort, PhxItemInfo> petRes = delegate(ushort id) { return (id == 21999) ? bluebird : c.ItemDat.GetItemByID(id); };
			Func<ushort, byte> spRes = delegate(ushort id) { return c.ItemDat.GetSpecialStatus(id); };
			int petMat = Equip.ComputeStatBonus(bluebird, 21999, 200, 61044, 32, 0, 215, 1, petRes, spRes);
			Assert(petMat == eqSingle.MAT, "T254a Pet ComputeStatBonus MAT matches Player Equip.MAT (" + petMat + " == " + eqSingle.MAT + ")");

			// Verify real Item.dat equipment with BombID=32 through PetData.RecalcEquipBonuses matches Equip exactly
			PhxItemInfo realBody = c.ItemDat.GetItemByID(21001);
			if (realBody == null || realBody.StatusType == null) realBody = c.ItemDat.GetItemByID(10002);
			Assert(realBody != null, "T254b Loaded real Item.dat equipment for RecalcEquipBonuses check");
			Equip realEq = new Equip();
			realEq.CopyFrom(realBody);
			realEq.Forge = 200;
			realEq.SocketID = 61044;
			realEq.BombID = 32;

			PetData realPet = new PetData();
			realPet.Level = 57;
			realPet.SetEquip(2, realBody.ItemID, 0, 200, 32, 61044, 0);
			realPet.RecalcEquipBonuses(c.ItemDat);
			Assert(realPet.EquipMaxHP == realEq.HP
				&& realPet.EquipMaxSP == realEq.SP
				&& realPet.EquipAtk == realEq.ATK
				&& realPet.EquipDef == realEq.DEF
				&& realPet.EquipMatk == realEq.MAT
				&& realPet.EquipMdef == realEq.MDF
				&& realPet.EquipSpd == realEq.SPD,
				"T254b PetData.RecalcEquipBonuses matches Player Equip across all 7 stats (BombID=32, Forge=200, Socket=61044)");

			// Dual-stat split check: ATK+SPD with BombID=16 (+96 -> +48/+48)
			PhxItemInfo dual = new PhxItemInfo();
			dual.ItemID = 21998;
			dual.StatusType = new ushort[] { 210, 214 };
			dual.StatusUp = new int[] { 120, 110 };
			Equip dualEq = new Equip();
			dualEq.CopyFrom(dual);
			dualEq.BombID = 16;
			int dualPetAtk = Equip.ComputeStatBonus(dual, 21998, 0, 0, 16, 0, 210, 1, petRes, spRes);
			int dualPetSpd = Equip.ComputeStatBonus(dual, 21998, 0, 0, 16, 0, 214, 1, petRes, spRes);
			Assert(dualEq.ATK == 68 && dualEq.SPD == 58 && dualPetAtk == dualEq.ATK && dualPetSpd == dualEq.SPD,
				"T254c Dual-stat BombID=16 (+96 -> +48/+48) identical on Player and Pet (atk=" + dualPetAtk + ", spd=" + dualPetSpd + ")");
		}
		finally
		{
			Item.ItemResolver = prevResolver;
			Item.SpecialStatusResolver = prevSpResolver;
		}
	}

	public static void T255_Symmetry_PlayerVsPet_EquipPassives(Phase4Ctx c)
	{
		Console.WriteLine("[T255] Player vs. Pet Single-Source Equip Stats, BombID, Broken Filter & Passive Symmetry");
		Player p1 = c.P1;
		PhxItemDat itemDat = c.ItemDat;
		Assert(p1 != null && itemDat != null, "T234 Preconditions ready");

		Equip[] savedEquips = new Equip[7];
		for (byte s = 1; s <= 6; s++)
		{
			savedEquips[s] = new Equip();
			if (p1[s].ItemID != 0) savedEquips[s].CopyFrom(p1[s]);
		}
		Affinity prevElem = p1.Element;
		int prevHp = p1.CurHP;

		FieldInfo itemDictFi = typeof(ItemDatLoader).GetField("_items", BindingFlags.NonPublic | BindingFlags.Static);
		Dictionary<ushort, ItemPriceInfo> itemDict = (Dictionary<ushort, ItemPriceInfo>)itemDictFi.GetValue(null);
		ushort[] synthIds = new ushort[] { 65401, 65402, 65403, 65404, 65405, 65406, 65407, 65408, 65409, 65410, 65411, 65412 };
		Dictionary<ushort, ItemPriceInfo> prevSynth = new Dictionary<ushort, ItemPriceInfo>();
		for (int i = 0; i < synthIds.Length; i++)
		{
			ItemPriceInfo oldVal;
			if (itemDict.TryGetValue(synthIds[i], out oldVal)) prevSynth[synthIds[i]] = oldVal;
		}

		try
		{
			for (byte s = 1; s <= 6; s++) p1[s].Clear();
			p1.Element = Affinity.Wind;

			PetData pet = new PetData();
			pet.NpcID = 14162;
			pet.Level = 50;
			pet.Element = Affinity.Wind;
			pet.Str = 40; pet.Con = 40; pet.Int = 40; pet.Wis = 40; pet.Agi = 40;
			pet.Amity = 80;
			pet.EnsureArrays();
			pet.RecalcEquipBonuses(itemDat);
			pet.FullRestore();

			int basePAtk = p1.FullAtk;
			int basePDef = p1.FullDef;
			int basePMatk = p1.FullMatk;
			int basePMdef = p1.FullMdef;
			int basePSpd = p1.FullSpd;
			int basePHp = p1.FullHP;
			int basePSp = p1.FullSP;

			// 234a. Equip identical real weapon with Forge + Socket + Chaos Crystal / Limit Magic Stone (BombID 10 & 20)
			ushort testWeaponId = 0;
			ushort testGemId = 0;
			foreach (PhxItemInfo cand in itemDat.GetItemList())
			{
				if (cand == null || cand.ItemID == 0 || cand.StatusType == null || cand.StatusUp == null) continue;
				if (testWeaponId == 0 && cand.Equippos == 3 && cand.StatusType.Length >= 1 && cand.StatusUp[0] > 100)
				{
					testWeaponId = cand.ItemID;
				}
				if (testGemId == 0 && cand.ItemType == 52 && cand.rank >= 2)
				{
					testGemId = cand.ItemID;
				}
				if (testWeaponId != 0 && testGemId != 0) break;
			}
			Assert(testWeaponId != 0, "234a Found real weapon in ItemDat");
			PhxItemInfo wInfo = itemDat.GetItemByID(testWeaponId);

			byte[] testBombs = new byte[] { 10, 20 };
			for (int bi = 0; bi < testBombs.Length; bi++)
			{
				byte bombStage = testBombs[bi];
				p1[(byte)3].Clear();
				p1[(byte)3].CopyFrom(wInfo);
				p1[(byte)3].Forge = 6;
				p1[(byte)3].SocketID = testGemId;
				p1[(byte)3].BombID = bombStage;
				p1[(byte)3].Damage = 0;

				pet.SetEquip(3, testWeaponId, 0);
				pet.EquipForges[2] = 6;
				pet.EquipSockets[2] = testGemId;
				pet.EquipBombIds[2] = bombStage;
				pet.EquipDamages[2] = 0;
				pet.RecalcEquipBonuses(itemDat);

				Assert((p1.FullAtk - basePAtk) == pet.EquipAtk,
					"234a Bomb=" + bombStage + " ATK delta matches (P=" + (p1.FullAtk - basePAtk) + ", Pet=" + pet.EquipAtk + ")");
				Assert((p1.FullDef - basePDef) == pet.EquipDef,
					"234a Bomb=" + bombStage + " DEF delta matches (P=" + (p1.FullDef - basePDef) + ", Pet=" + pet.EquipDef + ")");
				Assert((p1.FullMatk - basePMatk) == pet.EquipMatk,
					"234a Bomb=" + bombStage + " MATK delta matches (P=" + (p1.FullMatk - basePMatk) + ", Pet=" + pet.EquipMatk + ")");
				Assert((p1.FullMdef - basePMdef) == pet.EquipMdef,
					"234a Bomb=" + bombStage + " MDEF delta matches (P=" + (p1.FullMdef - basePMdef) + ", Pet=" + pet.EquipMdef + ")");
				Assert((p1.FullSpd - basePSpd) == pet.EquipSpd,
					"234a Bomb=" + bombStage + " SPD delta matches (P=" + (p1.FullSpd - basePSpd) + ", Pet=" + pet.EquipSpd + ")");
				Assert((p1.FullHP - basePHp) == pet.EquipMaxHP && (p1.FullSP - basePSp) == pet.EquipMaxSP,
					"234a Bomb=" + bombStage + " HP/SP deltas match");
			}

			// 234b. Broken equipment (Damage == 100) zeroes ALL stat bonuses identically on Player and Pet
			p1[(byte)3].Damage = 100;
			pet.EquipDamages[2] = 100;
			pet.RecalcEquipBonuses(itemDat);
			Assert(p1.FullAtk == basePAtk && p1.FullDef == basePDef && p1.FullMatk == basePMatk && p1.FullMdef == basePMdef && p1.FullSpd == basePSpd,
				"234b Broken weapon (Damage=100) grants zero stats on Player");
			Assert(pet.EquipAtk == 0 && pet.EquipDef == 0 && pet.EquipMatk == 0 && pet.EquipMdef == 0 && pet.EquipSpd == 0 && pet.EquipMaxHP == 0 && pet.EquipMaxSP == 0,
				"234b Broken weapon (Damage=100) grants zero stats on Pet");

			// 234c. Wind SPD accessory symmetry (25210 +15%, 25211 +25%, cap 40%)
			for (byte s = 1; s <= 6; s++) p1[s].Clear();
			for (int i = 0; i < 6; i++) { pet.EquipIds[i] = 0; pet.EquipDamages[i] = 0; pet.EquipForges[i] = 0; pet.EquipSockets[i] = 0; pet.EquipBombIds[i] = 0; pet.EquipSewIds[i] = 0; }
			p1[(byte)6].CopyFrom(new PhxItemInfo { ItemID = 25211 });
			p1[(byte)6].Damage = 0;
			pet.SetEquip(6, 25211, 0);
			Assert(EquipmentPassiveHelper.GetPlayerWindSpdBonusPct(p1) == 25 && EquipmentPassiveHelper.GetPetWindSpdBonusPct(pet) == 25,
				"234c Wind SPD 25211 intact -> 25% on both Player and Pet");
			p1[(byte)6].Damage = 100;
			pet.EquipDamages[5] = 100;
			Assert(EquipmentPassiveHelper.GetPlayerWindSpdBonusPct(p1) == 0 && EquipmentPassiveHelper.GetPetWindSpdBonusPct(pet) == 0,
				"234c Wind SPD 25211 broken -> 0% on both Player and Pet");

			// 234d. Comprehensive EquipmentPassiveHelper symmetry (intact vs broken Damage=100)
			itemDict[65401] = new ItemPriceInfo { ItemID = 65401, Name = "SymCritArmor", SpecialStatus = EquipmentPassiveHelper.SubCritDamageArmor, Description = "爆擊時造成的傷害微幅增加" };
			itemDict[65402] = new ItemPriceInfo { ItemID = 65402, Name = "SymAntiSeal", SpecialStatus = EquipmentPassiveHelper.SubAntiSealDefault, Description = "20%抗封印" };
			itemDict[65403] = new ItemPriceInfo { ItemID = 65403, Name = "SymLowHp", SpecialStatus = EquipmentPassiveHelper.SubLowHpDamageBoost, Description = "HP低於50%時傷害增加10%" };
			itemDict[65404] = new ItemPriceInfo { ItemID = 65404, Name = "SymVest", SpecialStatus = EquipmentPassiveHelper.SubBulletproofVest, Description = "防彈衣" };
			itemDict[65405] = new ItemPriceInfo { ItemID = 65405, Name = "SymDeathProt", SpecialStatus = EquipmentPassiveHelper.SubDeathProtection, Description = "玩具木偶" };
			itemDict[65406] = new ItemPriceInfo { ItemID = 65406, Name = "SymEscape", SpecialStatus = EquipmentPassiveHelper.SubEscapeLeggings, Description = "脫逃綁腿" };
			itemDict[65407] = new ItemPriceInfo { ItemID = 65407, Name = "SymSpDrain", Type = 1, SpecialStatus = EquipmentPassiveHelper.SubSpDrainWeapon, Description = "吸取七成SP" };
			itemDict[65408] = new ItemPriceInfo { ItemID = 65408, Name = "SymBow", Type = 4, Description = "長弓" };
			itemDict[65409] = new ItemPriceInfo { ItemID = 65409, Name = "SymBowBoost", SpecialStatus = EquipmentPassiveHelper.SubBowDmgBoost, Description = "弓類武器傷害增加5%" };
			itemDict[65410] = new ItemPriceInfo { ItemID = 65410, Name = "SymAntiSleep", SpecialStatus = EquipmentPassiveHelper.SubAntiSleepBracelet, Description = "數羊手環" };
			itemDict[65411] = new ItemPriceInfo { ItemID = 65411, Name = "SymExpCharm", SpecialStatus = EquipmentPassiveHelper.SubSmilingMudBodhisattva, Description = "笑臉泥菩薩" };
			itemDict[65412] = new ItemPriceInfo { ItemID = 65412, Name = "SymDrainCounter", SpecialStatus = EquipmentPassiveHelper.SubMudBodhisattva, Description = "15%吸血 12%吸魔" };
			EquipmentPassiveHelper.ClearCache();

			// Set both to <50% HP for low-HP bonus check
			p1.CurHP = Math.Max(1, p1.FullHP / 4);
			pet.CurHP = Math.Max(1, pet.FullHP / 4);

			// Loadout 1: CritArmor + AntiSeal + LowHp + BulletproofVest + DeathProt + EscapeLeggings
			ushort[] load1 = new ushort[] { 65401, 65402, 65403, 65404, 65405, 65406 };
			for (int i = 0; i < 6; i++)
			{
				p1[(byte)(i + 1)].Clear();
				p1[(byte)(i + 1)].CopyFrom(new PhxItemInfo { ItemID = load1[i] });
				p1[(byte)(i + 1)].Damage = 0;
				pet.SetEquip((byte)(i + 1), load1[i], 0);
			}
			Assert(Math.Abs(EquipmentPassiveHelper.GetPlayerCritDamageBonus(p1) - EquipmentPassiveHelper.GetPetCritDamageBonus(pet)) < 0.0001 &&
				EquipmentPassiveHelper.GetPlayerCritDamageBonus(p1) > 0.0, "234d CritDamageBonus intact symmetric");
			Assert(Math.Abs(EquipmentPassiveHelper.GetPlayerAntiSealChance(p1) - EquipmentPassiveHelper.GetPetAntiSealChance(pet)) < 0.0001 &&
				EquipmentPassiveHelper.GetPlayerAntiSealChance(p1) > 0.0, "234d AntiSealChance intact symmetric");
			Assert(Math.Abs(EquipmentPassiveHelper.GetPlayerLowHpDamageBonus(p1) - EquipmentPassiveHelper.GetPetLowHpDamageBonus(pet)) < 0.0001 &&
				EquipmentPassiveHelper.GetPlayerLowHpDamageBonus(p1) > 0.0, "234d LowHpDamageBonus intact symmetric");
			Assert(Math.Abs(EquipmentPassiveHelper.GetPlayerRangedDamageReduction(p1) - EquipmentPassiveHelper.GetPetRangedDamageReduction(pet)) < 0.0001 &&
				EquipmentPassiveHelper.GetPlayerRangedDamageReduction(p1) > 0.0, "234d RangedDamageReduction intact symmetric");
			Assert(EquipmentPassiveHelper.HasDeathProtection(p1) && EquipmentPassiveHelper.HasPetDeathProtection(pet),
				"234d DeathProtection intact symmetric");
			Assert(EquipmentPassiveHelper.GetFleeChanceBonus(p1) == EquipmentPassiveHelper.EscapeLeggingsFleeBonus &&
				EquipmentPassiveHelper.GetPetFleeChanceBonus(pet) == EquipmentPassiveHelper.EscapeLeggingsFleeBonus,
				"234d FleeChanceBonus intact symmetric");

			// Break all 6 slots (Damage=100) -> every passive must drop to 0/false on BOTH
			for (int i = 0; i < 6; i++)
			{
				p1[(byte)(i + 1)].Damage = 100;
				pet.EquipDamages[i] = 100;
			}
			Assert(EquipmentPassiveHelper.GetPlayerCritDamageBonus(p1) == 0.0 && EquipmentPassiveHelper.GetPetCritDamageBonus(pet) == 0.0,
				"234d CritDamageBonus broken == 0 on both");
			Assert(EquipmentPassiveHelper.GetPlayerAntiSealChance(p1) == 0.0 && EquipmentPassiveHelper.GetPetAntiSealChance(pet) == 0.0,
				"234d AntiSealChance broken == 0 on both");
			Assert(EquipmentPassiveHelper.GetPlayerLowHpDamageBonus(p1) == 0.0 && EquipmentPassiveHelper.GetPetLowHpDamageBonus(pet) == 0.0,
				"234d LowHpDamageBonus broken == 0 on both");
			Assert(EquipmentPassiveHelper.GetPlayerRangedDamageReduction(p1) == 0.0 && EquipmentPassiveHelper.GetPetRangedDamageReduction(pet) == 0.0,
				"234d RangedDamageReduction broken == 0 on both");
			Assert(!EquipmentPassiveHelper.HasDeathProtection(p1) && !EquipmentPassiveHelper.HasPetDeathProtection(pet),
				"234d DeathProtection broken == false on both");
			Assert(EquipmentPassiveHelper.GetFleeChanceBonus(p1) == 0 && EquipmentPassiveHelper.GetPetFleeChanceBonus(pet) == 0,
				"234d FleeChanceBonus broken == 0 on both");

			// Loadout 2: Bow + BowBoost + AntiSleep + ExpCharm + DrainCounter
			ushort[] load2 = new ushort[] { 65409, 65410, 65408, 65411, 65412, 0 };
			for (int i = 0; i < 6; i++)
			{
				p1[(byte)(i + 1)].Clear();
				if (load2[i] != 0) p1[(byte)(i + 1)].CopyFrom(new PhxItemInfo { ItemID = load2[i] });
				p1[(byte)(i + 1)].Damage = 0;
				p1[(byte)(i + 1)].SewID = 0;
				pet.SetEquip((byte)(i + 1), load2[i], 0);
				pet.EquipSewIds[i] = 0;
			}
			Assert(Math.Abs(EquipmentPassiveHelper.GetPlayerWeaponTypeDamageBonus(p1) - EquipmentPassiveHelper.GetPetWeaponTypeDamageBonus(pet)) < 0.0001 &&
				EquipmentPassiveHelper.GetPlayerWeaponTypeDamageBonus(p1) > 0.0, "234d Bow WeaponTypeDamageBonus intact symmetric");
			Assert(EquipmentPassiveHelper.HasUncounterableWeapon(p1) && EquipmentPassiveHelper.HasPetUncounterableWeapon(pet),
				"234d UncounterableWeapon (bow) intact symmetric");
			Assert(EquipmentPassiveHelper.HasPlayerAntiSleep(p1) && EquipmentPassiveHelper.HasPetAntiSleep(pet),
				"234d AntiSleep intact symmetric");
			p1[(byte)2].SewID = 23001;
			pet.EquipSewIds[1] = 23001;
			Assert(!EquipmentPassiveHelper.HasPlayerAntiSleep(p1) && !EquipmentPassiveHelper.HasPetAntiSleep(pet),
				"234d AntiSleep disabled when SewID != 0 on both");
			byte pExpSlot; int petExpIdx;
			Assert(Math.Abs(EquipmentPassiveHelper.GetEquipExpMultiplier(p1, out pExpSlot) - EquipmentPassiveHelper.GetPetEquipExpMultiplier(pet, out petExpIdx)) < 0.0001 &&
				pExpSlot == 4 && petExpIdx == 3, "234d EquipExpMultiplier intact symmetric");
			Assert(Math.Abs(EquipmentPassiveHelper.GetPlayerCounterChance(p1) - EquipmentPassiveHelper.GetPetCounterChance(pet)) < 0.0001 &&
				EquipmentPassiveHelper.GetPlayerCounterChance(p1) > 0.0, "234d CounterChance intact symmetric");
			Assert(Math.Abs(EquipmentPassiveHelper.GetPlayerLifestealRatio(p1) - EquipmentPassiveHelper.GetPetLifestealRatio(pet)) < 0.0001 &&
				EquipmentPassiveHelper.GetPlayerLifestealRatio(p1) > 0.0, "234d LifestealRatio intact symmetric");
			Assert(Math.Abs(EquipmentPassiveHelper.GetPlayerManastealRatio(p1) - EquipmentPassiveHelper.GetPetManastealRatio(pet)) < 0.0001 &&
				EquipmentPassiveHelper.GetPlayerManastealRatio(p1) > 0.0, "234d ManastealRatio intact symmetric");

			// SP-drain weapon symmetry
			p1[(byte)3].Clear();
			p1[(byte)3].CopyFrom(new PhxItemInfo { ItemID = 65407 });
			p1[(byte)3].Damage = 0;
			pet.SetEquip(3, 65407, 0);
			Assert(Math.Abs(EquipmentPassiveHelper.GetPlayerSpDrainWeaponRatio(p1) - EquipmentPassiveHelper.GetPetSpDrainWeaponRatio(pet)) < 0.0001 &&
				Math.Abs(EquipmentPassiveHelper.GetPlayerSpDrainWeaponRatio(p1) - 0.70) < 0.0001,
				"234d SpDrainWeaponRatio intact == 0.70 on both");

			// 234e. Single-source 26B item tail encoding (enhanceable saddle vs normal equip)
			byte[] saddleTail = Inventory.PackItemTail26(25208, 0, 0, 15, 0, 0);
			byte[] equipTail = Inventory.PackItemTail26(testWeaponId, 0, testGemId, 15, 20, 23001);
			Assert(saddleTail[18] == 0 && saddleTail[22] == 15, "234e Saddle tail places Forge in [22] and 0 in [18]");
			Assert(equipTail[18] == 15 && equipTail[19] == 20 && equipTail[22] == 0, "234e Regular equip tail places Forge in [18], BombID in [19], 0 in [22]");

			Console.WriteLine("  [PASS] T255_Symmetry_PlayerVsPet_EquipPassives");
		}
		finally
		{
			for (int i = 0; i < synthIds.Length; i++)
			{
				ItemPriceInfo oldVal;
				if (prevSynth.TryGetValue(synthIds[i], out oldVal)) itemDict[synthIds[i]] = oldVal;
				else itemDict.Remove(synthIds[i]);
			}
			EquipmentPassiveHelper.ClearCache();
			for (byte s = 1; s <= 6; s++)
			{
				p1[s].Clear();
				if (savedEquips[s].ItemID != 0) p1[s].CopyFrom(savedEquips[s]);
			}
			p1.Element = prevElem;
			p1.CurHP = prevHp;
			DrainOutgoingPackets(p1);
		}
	}
}
