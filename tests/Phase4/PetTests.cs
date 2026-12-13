#pragma warning disable 168
using System;
using System.Collections.Generic;
using DataBase;
using DataFiles;
using Game;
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

			// Reset to Lv.1 and verify reborn GainExp grants enhanced growth (+2 Con per level)
			pet.Level = 1;
			pet.TotalExp = 0L;
			ushort conLv1 = pet.Con;
			Assert(pet.GainExp(PetData.ExpForLevel(2, true)) && pet.Level == 2, "Reborn pet leveled 1 -> 2");
			Assert(pet.Con == (ushort)(conLv1 + 2), "Reborn pet gained +2 Con on level-up");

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
}
