#pragma warning disable 168
using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using DataBase;
using DataFiles;
using Game;
using Game.Code;
using Network;
using Network.ActionCodes;
using Server;
using Wonderland_Private_Server.ActionCodes;
// Domain: Account (tests run in original order; use dev.ps1 -TestFilter Account)
static partial class Phase4Tests
{
	// Original [Test 3] (migrated from TestPhase4.cs)
	public static void T03_Account_3(Phase4Ctx c)
	{
		Player p1 = c.P1, p2 = c.P2; uint cid1 = c.Cid1, cid2 = c.Cid2;
		CharacterDataBase cdb = c.Cdb; GameDataBase gdb = c.Gdb; PhxItemDat itemDat = c.ItemDat; GameMap sharedMap = c.Map; string msg;
			Console.WriteLine("[Test 3] Friends MariaDB Persistence");
			Assert(p1.AddFriend(cid2), "p1.AddFriend(cid2)");
			Assert(cdb.WritePlayer(cid1, p1), "WritePlayer saved Friends");
			Player p1Reload = CreateTestPlayer(cid1, "TestLeader", itemDat);
			gdb.LoadFinalData(p1Reload);
			Assert(p1Reload.HasFriend(cid2), "LoadFinalData restored friend " + cid2);
	}

	// Original [Test 6] (migrated from TestPhase4.cs)
	public static void T06_Account_6(Phase4Ctx c)
	{
		Player p1 = c.P1, p2 = c.P2; uint cid1 = c.Cid1, cid2 = c.Cid2;
		CharacterDataBase cdb = c.Cdb; GameDataBase gdb = c.Gdb; PhxItemDat itemDat = c.ItemDat; GameMap sharedMap = c.Map; string msg;
			Console.WriteLine("[Test 6] UserDataBase Auto-Register & Cipher=Password");
			UserDataBase udb = new UserDataBase();
			ConfigureDb(udb);
			udb.PassVerification = VerifyPassType.None;
			string testAcc = "__autotest99";
			try { udb.ExecuteNonQuery("DELETE FROM user WHERE username = '" + testAcc + "';"); } catch { }
			try
			{
				uint regUid = 0u;
				string[] regData = null;
				Assert(udb.GetUserData(testAcc, "pass1234", out regUid, out regData), "Auto-register GetUserData succeeded");
				Assert(regUid > 0 && regData != null && regData[0] == testAcc && regData[1] == "pass1234",
					"Auto-registered userID=" + regUid + " with Cipher=pass1234");
				uint badUid = 0u;
				string[] badData = null;
				Assert(!udb.GetUserData(testAcc, "wrongpw1", out badUid, out badData), "Existing account rejected wrong password");
				Assert(!udb.GetUserData(testAcc.ToUpperInvariant(), "wrongpw2", out badUid, out badData), "Uppercase duplicate rejected wrong password");
				DataTable dupCheck = udb.GetDataTable("SELECT COUNT(*) AS cnt FROM user WHERE LOWER(username) = '" + testAcc + "';");
				Assert(dupCheck != null && dupCheck.Rows.Count == 1 && Convert.ToInt32(dupCheck.Rows[0]["cnt"]) == 1,
					"Duplicate account creation blocked (exactly 1 row in user)");
				uint reUid = 0u;
				string[] reData = null;
				Assert(udb.GetUserData(testAcc, "pass1234", out reUid, out reData) && reUid == regUid,
					"Re-login matched original userID=" + reUid);
			}
			finally
			{
				try { udb.ExecuteNonQuery("DELETE FROM user WHERE username = '" + testAcc + "';"); } catch { }
			}
	}

	public static void T45_Account_RebornAndPetFieldsRoundTrip(Phase4Ctx c)
	{
		Player p1 = c.P1; CharacterDataBase cdb = c.Cdb;
		Console.WriteLine("[Test 45] Reborn exp reset / persistence + online=1/0 + pet reborn/job/skills round-trip");
		try
		{
			ushort spBefore = p1.SkillPoints;
			Assert(p1.PerformReborn(RebornJob.Killer), "PerformReborn(Killer) succeeded");
			Assert(p1.Reborn && p1.Job == RebornJob.Killer, "Reborn flag and Job set");
			Assert(p1.TotalExp == 0L && p1.CurExp == 0, "TotalExp/CurExp reset to 0");
			Assert(p1.SkillPoints == spBefore + 50, "SkillPoints +50");
			p1.CurExp = 500000;
			Assert(p1.Level >= 1 && p1.Level <= 199, "Large exp gain terminated (Level=" + p1.Level + ")");

			Assert(cdb.WriteNewPlayer(c.Cid1, p1), "WriteNewPlayer created characters row");
			Assert(cdb.WritePlayer(c.Cid1, p1, false), "WritePlayer(cid, p1, false) saved");
			DataTable dtOnline = cdb.GetDataTable("SELECT online, rebirth, job FROM characters WHERE charID = " + c.Cid1 + ";");
			Assert(dtOnline != null && dtOnline.Rows.Count == 1, "characters row exists after WritePlayer(online)");
			Assert(Convert.ToInt32(dtOnline.Rows[0]["online"]) == 1, "WritePlayer(cid, p1, false) set online=1");
			Assert(Convert.ToInt32(dtOnline.Rows[0]["rebirth"]) == 1 && Convert.ToInt32(dtOnline.Rows[0]["job"]) == (int)RebornJob.Killer,
				"WritePlayer persisted rebirth=1 and job=Killer");

			Assert(cdb.WritePlayer(c.Cid1, p1, true), "WritePlayer(cid, p1, true) saved");
			DataTable dtOffline = cdb.GetDataTable("SELECT online FROM characters WHERE charID = " + c.Cid1 + ";");
			Assert(dtOffline != null && dtOffline.Rows.Count == 1 && Convert.ToInt32(dtOffline.Rows[0]["online"]) == 0,
				"WritePlayer(cid, p1, true) set online=0");

			List<PetData> pets = new List<PetData>();
			PetData pet = new PetData();
			pet.Slot = 1; pet.NpcID = 14162; pet.Name = "T45Pet"; pet.Level = 5; pet.Reborn = true; pet.Job = 2;
			pet.SkillIDs = new ushort[] { 11015, 11042, 0 };
			pet.SkillLvs = new byte[] { 5, 3, 1 };
			pet.SkillExps = new uint[] { 120, 45, 0 };
			pets.Add(pet);
			Assert(cdb.SavePets(c.Cid1, pets), "SavePets succeeded");
			List<PetData> loaded = cdb.LoadPets(c.Cid1);
			Assert(loaded != null && loaded.Count == 1, "LoadPets returned 1 pet");
			PetData lp = loaded[0];
			Assert(lp.Reborn && lp.Job == 2, "Pet Reborn/Job round-trip");
			Assert(lp.SkillIDs[0] == 11015 && lp.SkillIDs[1] == 11042 && lp.SkillIDs[2] == 0, "Pet SkillIDs round-trip");
			Assert(lp.SkillLvs[0] == 5 && lp.SkillLvs[1] == 3, "Pet SkillLvs round-trip");
			Assert(lp.SkillExps[0] == 120u && lp.SkillExps[1] == 45u, "Pet SkillExps round-trip");
		}
		finally
		{
			CleanupAll(cdb, c.Cid1);
		}
	}

	public static void T49_Account_LoginAC89AndAC92Handlers(Phase4Ctx c)
	{
		Player p1 = c.P1;
		Console.WriteLine("[Test 49] AC89 (0x59) & AC92 (0x5c) Login Packet Handlers");

		// 1. Verify reflection auto-registration contract with AC.GetAction
		Type t89 = typeof(AC89);
		Type t92 = typeof(AC92);
		Assert(t89.IsClass && !t89.IsAbstract && t89.IsPublic && t89.IsSubclassOf(typeof(AC)) && t89.Assembly == typeof(AC91).Assembly,
			"AC89 satisfies AC.GetAction reflection discovery contract");
		Assert(t92.IsClass && !t92.IsAbstract && t92.IsPublic && t92.IsSubclassOf(typeof(AC)) && t92.Assembly == typeof(AC91).Assembly,
			"AC92 satisfies AC.GetAction reflection discovery contract");

		AC89 ac89 = new AC89();
		AC92 ac92 = new AC92();
		Assert(ac89.ID == 89, "AC89.ID == 89");
		Assert(ac92.ID == 92, "AC92.ID == 92");

		string unhandledPath = global::System.ServerLog.LogPath("_unhandled.log");
		long unhandledLenBefore = File.Exists(unhandledPath) ? new FileInfo(unhandledPath).Length : 0L;

		// 2. AC=89 sub=0 login packet (59 00 5f 00 00 00), truncated sub=0, and sub=1
		DrainOutgoingPackets(p1);
		RecievePacket p89Login = new RecievePacket(new byte[] { 244, 68, 6, 0, 0x59, 0x00, 0x5f, 0x00, 0x00, 0x00 });
		p89Login.Unpack8();
		ac89.ProcessPkt(p1, p89Login);
		Assert(DrainOutgoingPackets(p1).Count == 0, "AC89 sub=0 (59 00 5f 00 00 00) handled silently with no bogus chat/bubble");

		RecievePacket p89Short = new RecievePacket(new byte[] { 244, 68, 2, 0, 0x59, 0x00 });
		p89Short.Unpack8();
		ac89.ProcessPkt(p1, p89Short);
		Assert(DrainOutgoingPackets(p1).Count == 0, "AC89 sub=0 short payload handled safely");

		RecievePacket p89Sub1 = new RecievePacket(new byte[] { 244, 68, 2, 0, 0x59, 0x01 });
		p89Sub1.Unpack8();
		ac89.ProcessPkt(p1, p89Sub1);
		Assert(DrainOutgoingPackets(p1).Count == 0, "AC89 sub=1 handled silently");

		// 3. AC=92 flag=1 login packet (5c 01) and flag=0 (5c 00)
		RecievePacket p92Login = new RecievePacket(new byte[] { 244, 68, 2, 0, 0x5c, 0x01 });
		p92Login.Unpack8();
		ac92.ProcessPkt(p1, p92Login);
		Assert(DrainOutgoingPackets(p1).Count == 0, "AC92 flag=1 (5c 01) handled silently without unverified S->C reply");

		RecievePacket p92Zero = new RecievePacket(new byte[] { 244, 68, 2, 0, 0x5c, 0x00 });
		p92Zero.Unpack8();
		ac92.ProcessPkt(p1, p92Zero);
		Assert(DrainOutgoingPackets(p1).Count == 0, "AC92 flag=0 (5c 00) handled silently");

		// 4. Null-safety and no _unhandled.log noise for valid login packets
		ac89.ProcessPkt(null, null);
		ac92.ProcessPkt(null, null);
		long unhandledLenAfter = File.Exists(unhandledPath) ? new FileInfo(unhandledPath).Length : 0L;
		Assert(unhandledLenAfter == unhandledLenBefore, "Valid AC89/AC92 login packets produced zero _unhandled.log noise");
	}

	public static void T53_Account_RebornJobFormulasAndPassives(Phase4Ctx c)
	{
		Player p = c.P1;
		Console.WriteLine("[Test 53] 6 RebornJob Stat Formulas (EquipManager) & Battle Passives (BattleManager)");

		// 1. Baseline stats at deterministic level & attributes (no job)
		p.Job = RebornJob.none;
		p.Reborn = true;
		p.Element = Affinity.Normal;
		p.TotalExp = 500000L;
		p.Str = 400;
		p.Int = 400;
		p.Wis = 400;
		p.Con = 400;
		p.Agi = 400;

		byte lv = p.Level;
		Assert(lv > 1 && lv <= 199, "Baseline player level in valid range (" + lv + ")");

		int baseAtk = p.FullAtk;
		int baseDef = p.FullDef;
		int baseMatk = p.FullMatk;
		int baseMdef = p.FullMdef;
		int baseSpd = p.FullSpd;
		int baseHp = p.FullHP;
		int baseSp = p.FullSP;
		Assert(baseAtk > 0 && baseDef > 0 && baseMatk > 0 && baseMdef > 0 && baseSpd > 0 && baseHp > 0 && baseSp > 0,
			"Baseline derived stats are all positive");

		// 2. Verify all 6 RebornJob stat formulas in EquipManager
		p.Job = RebornJob.Killer;
		int killerAtk = p.FullAtk;
		Assert(killerAtk > baseAtk && Math.Abs(killerAtk - (int)Math.Round(baseAtk * 1.10)) <= 2,
			"Killer Atk +10% (" + baseAtk + " -> " + killerAtk + ")");
		Assert(p.FullDef == baseDef && p.FullMatk == baseMatk && p.FullMdef == baseMdef && p.FullSpd == baseSpd,
			"Killer keeps non-Atk stats at 1.0x");

		p.Job = RebornJob.Warrior;
		int warriorAtk = p.FullAtk;
		int warriorDef = p.FullDef;
		int warriorHp = p.FullHP;
		Assert(warriorDef > baseDef && Math.Abs(warriorDef - (int)Math.Round(baseDef * 1.10)) <= 2,
			"Warrior Def +10% (" + baseDef + " -> " + warriorDef + ")");
		Assert(warriorAtk > baseAtk && warriorAtk < killerAtk,
			"Warrior Atk +5% (" + warriorAtk + ") between base (" + baseAtk + ") and Killer (" + killerAtk + ")");
		Assert(warriorHp > baseHp, "Warrior MaxHP +5% (" + baseHp + " -> " + warriorHp + ")");

		p.Job = RebornJob.Knight;
		int knightSpd = p.FullSpd;
		int knightDef = p.FullDef;
		int knightHp = p.FullHP;
		Assert(knightSpd > baseSpd && Math.Abs(knightSpd - (int)Math.Round(baseSpd * 1.10)) <= 2,
			"Knight Spd +10% (" + baseSpd + " -> " + knightSpd + ")");
		Assert(knightDef > baseDef && knightDef < warriorDef,
			"Knight Def +5% (" + knightDef + ") between base (" + baseDef + ") and Warrior (" + warriorDef + ")");
		Assert(knightHp > warriorHp, "Knight MaxHP +8% (" + knightHp + ") > Warrior (" + warriorHp + ")");

		p.Job = RebornJob.Wit;
		int witMatk = p.FullMatk;
		int witSp = p.FullSP;
		Assert(witMatk > baseMatk && Math.Abs(witMatk - (int)Math.Round(baseMatk * 1.10)) <= 2,
			"Wit Matk +10% (" + baseMatk + " -> " + witMatk + ")");
		Assert(witSp > baseSp, "Wit MaxSP +5% (" + baseSp + " -> " + witSp + ")");

		p.Job = RebornJob.Priest;
		int priestMdef = p.FullMdef;
		int priestSp = p.FullSP;
		Assert(priestMdef > baseMdef && Math.Abs(priestMdef - (int)Math.Round(baseMdef * 1.10)) <= 2,
			"Priest Mdef +10% (" + baseMdef + " -> " + priestMdef + ")");
		Assert(priestSp > witSp, "Priest MaxSP +10% (" + priestSp + ") > Wit (" + witSp + ")");

		p.Job = RebornJob.Seer;
		int seerSpd = p.FullSpd;
		int seerMdef = p.FullMdef;
		int seerSp = p.FullSP;
		Assert(seerSpd == knightSpd && seerSpd > baseSpd, "Seer Spd +10% (" + seerSpd + ")");
		Assert(seerMdef > baseMdef && seerMdef < priestMdef,
			"Seer Mdef +5% (" + seerMdef + ") between base (" + baseMdef + ") and Priest (" + priestMdef + ")");
		Assert(seerSp == witSp && seerSp > baseSp, "Seer MaxSP +5% (" + seerSp + ")");

		// 3. Verify Affinity.Water Mdef bonus is preserved
		p.Job = RebornJob.Priest;
		p.Element = Affinity.Normal;
		int priestNormalMdef = p.FullMdef;
		p.Element = Affinity.Water;
		int priestWaterMdef = p.FullMdef;
		Assert(priestWaterMdef > priestNormalMdef,
			"Water affinity Mdef bonus preserved (" + priestNormalMdef + " -> " + priestWaterMdef + ")");

		// 4. Verify Lv 199 cap and stat overflow safety under extreme values
		p.TotalExp = long.MaxValue / 4L;
		Assert(p.Level == 199, "Level capped at 199 under extreme TotalExp (got " + p.Level + ")");
		p.Str = 40000;
		p.Int = 40000;
		p.Wis = 40000;
		p.Con = 40000;
		p.Agi = 40000;
		RebornJob[] allSix = new RebornJob[]
		{
			RebornJob.Killer, RebornJob.Warrior, RebornJob.Knight,
			RebornJob.Wit, RebornJob.Priest, RebornJob.Seer
		};
		for (int i = 0; i < allSix.Length; i++)
		{
			p.Job = allSix[i];
			Assert(p.FullHP > 0 && p.FullSP > 0 && p.FullAtk > 0 && p.FullDef > 0 &&
				p.FullMatk > 0 && p.FullMdef > 0 && p.FullSpd > 0,
				"No ushort/int wrap-around at extreme stats for " + allSix[i]);
		}

		// 5. Verify BattleManager passive multiplier hierarchy across all 6 jobs
		Assert(BattleManager.GetJobPhysicalDamageMultiplier(RebornJob.Killer) > BattleManager.GetJobPhysicalDamageMultiplier(RebornJob.Warrior) &&
			BattleManager.GetJobPhysicalDamageMultiplier(RebornJob.Warrior) > BattleManager.GetJobPhysicalDamageMultiplier(RebornJob.Knight) &&
			BattleManager.GetJobPhysicalDamageMultiplier(RebornJob.Knight) > BattleManager.GetJobPhysicalDamageMultiplier(RebornJob.none),
			"Physical damage passive order: Killer > Warrior > Knight > none");

		Assert(BattleManager.GetJobCritChance(RebornJob.Killer) > BattleManager.GetJobCritChance(RebornJob.Warrior) &&
			BattleManager.GetJobCritChance(RebornJob.Warrior) > BattleManager.GetJobCritChance(RebornJob.Knight) &&
			BattleManager.GetJobCritChance(RebornJob.Knight) > BattleManager.GetJobCritChance(RebornJob.none) &&
			BattleManager.GetJobCritDamageMultiplier(RebornJob.Killer) > BattleManager.GetJobCritDamageMultiplier(RebornJob.Warrior),
			"Physical crit passive order: Killer > Warrior > Knight > none");

		Assert(BattleManager.GetJobMagicDamageMultiplier(RebornJob.Wit) > BattleManager.GetJobMagicDamageMultiplier(RebornJob.Seer) &&
			BattleManager.GetJobMagicDamageMultiplier(RebornJob.Seer) > BattleManager.GetJobMagicDamageMultiplier(RebornJob.Priest) &&
			BattleManager.GetJobMagicDamageMultiplier(RebornJob.Priest) > BattleManager.GetJobMagicDamageMultiplier(RebornJob.none),
			"Magic damage passive order: Wit > Seer > Priest > none");

		Assert(BattleManager.GetJobHealMultiplier(RebornJob.Priest) > BattleManager.GetJobHealMultiplier(RebornJob.Seer) &&
			BattleManager.GetJobHealMultiplier(RebornJob.Seer) > BattleManager.GetJobHealMultiplier(RebornJob.Wit) &&
			BattleManager.GetJobHealMultiplier(RebornJob.Wit) > BattleManager.GetJobHealMultiplier(RebornJob.none),
			"Heal passive order: Priest > Seer > Wit > none");

		Assert(BattleManager.GetJobDamageTakenMultiplier(RebornJob.Knight, false) < BattleManager.GetJobDamageTakenMultiplier(RebornJob.Warrior, false) &&
			BattleManager.GetJobDamageTakenMultiplier(RebornJob.Warrior, false) < BattleManager.GetJobDamageTakenMultiplier(RebornJob.Priest, false) &&
			BattleManager.GetJobDamageTakenMultiplier(RebornJob.Priest, false) < BattleManager.GetJobDamageTakenMultiplier(RebornJob.none, false),
			"Physical damage reduction order: Knight < Warrior < Priest < none");

		Assert(BattleManager.GetJobDamageTakenMultiplier(RebornJob.Priest, true) < BattleManager.GetJobDamageTakenMultiplier(RebornJob.Knight, true) &&
			BattleManager.GetJobDamageTakenMultiplier(RebornJob.Knight, true) < BattleManager.GetJobDamageTakenMultiplier(RebornJob.Seer, true) &&
			BattleManager.GetJobDamageTakenMultiplier(RebornJob.Seer, true) < BattleManager.GetJobDamageTakenMultiplier(RebornJob.none, true),
			"Magic damage reduction order: Priest < Knight < Seer < none");

		// 6. Verify deterministic CalcHealAmount and CalcStatusSuccessChance
		int healNone = BattleManager.CalcHealAmount(300, 4.0, 5, RebornJob.none);
		int healWit = BattleManager.CalcHealAmount(300, 4.0, 5, RebornJob.Wit);
		int healSeer = BattleManager.CalcHealAmount(300, 4.0, 5, RebornJob.Seer);
		int healPriest = BattleManager.CalcHealAmount(300, 4.0, 5, RebornJob.Priest);
		Assert(healPriest > healSeer && healSeer > healWit && healWit > healNone,
			"CalcHealAmount order: Priest(" + healPriest + ") > Seer(" + healSeer + ") > Wit(" + healWit + ") > none(" + healNone + ")");
		Assert(BattleManager.CalcHealAmount(0, -5.0, 0, RebornJob.Priest) >= 20, "CalcHealAmount safe floor >= 20");
		Assert(BattleManager.CalcHealAmount(int.MaxValue, 100.0, 10, RebornJob.Priest) > 0, "CalcHealAmount overflow guard");

		SkillInfo sealSkill = new SkillInfo();
		sealSkill.SkillID = 65053;
		sealSkill.StatusType = BattleStatusType.Seal;
		sealSkill.StatusChance = 60;
		int sealBase = BattleManager.CalcStatusSuccessChance(sealSkill, 100, 100, RebornJob.none, RebornJob.none);
		int sealSeerCast = BattleManager.CalcStatusSuccessChance(sealSkill, 100, 100, RebornJob.Seer, RebornJob.none);
		int sealWitCast = BattleManager.CalcStatusSuccessChance(sealSkill, 100, 100, RebornJob.Wit, RebornJob.none);
		int sealPriestCast = BattleManager.CalcStatusSuccessChance(sealSkill, 100, 100, RebornJob.Priest, RebornJob.none);
		Assert(sealSeerCast > sealWitCast && sealWitCast > sealPriestCast && sealPriestCast > sealBase,
			"Seal infliction rate: Seer(" + sealSeerCast + ") > Wit(" + sealWitCast + ") > Priest(" + sealPriestCast + ") > none(" + sealBase + ")");

		int sealVsSeer = BattleManager.CalcStatusSuccessChance(sealSkill, 100, 100, RebornJob.none, RebornJob.Seer);
		int sealVsPriest = BattleManager.CalcStatusSuccessChance(sealSkill, 100, 100, RebornJob.none, RebornJob.Priest);
		int sealVsKnight = BattleManager.CalcStatusSuccessChance(sealSkill, 100, 100, RebornJob.none, RebornJob.Knight);
		int sealVsWarrior = BattleManager.CalcStatusSuccessChance(sealSkill, 100, 100, RebornJob.none, RebornJob.Warrior);
		Assert(sealVsSeer < sealVsPriest && sealVsPriest < sealVsKnight && sealVsKnight < sealVsWarrior && sealVsWarrior < sealBase,
			"Seal resist order: Seer(" + sealVsSeer + ") < Priest(" + sealVsPriest + ") < Knight(" + sealVsKnight + ") < Warrior(" + sealVsWarrior + ") < none(" + sealBase + ")");

		// 7. Verify CalcSkillDamage with job passives (averaged over samples to smooth RNG roll) and edge guards
		const int samples = 80;
		long sumNonePhys = 0L, sumKillerPhys = 0L, sumWarriorPhys = 0L;
		long sumNoneMag = 0L, sumWitMag = 0L, sumSeerMag = 0L;
		long sumTakenNonePhys = 0L, sumTakenKnightPhys = 0L;
		long sumTakenNoneMag = 0L, sumTakenPriestMag = 0L;
		for (int i = 0; i < samples; i++)
		{
			sumNonePhys += BattleManager.CalcSkillDamage(1000, 100, Affinity.Normal, Affinity.Normal, false, 1.0, false, RebornJob.none, RebornJob.none, false);
			sumKillerPhys += BattleManager.CalcSkillDamage(1000, 100, Affinity.Normal, Affinity.Normal, false, 1.0, false, RebornJob.Killer, RebornJob.none, false);
			sumWarriorPhys += BattleManager.CalcSkillDamage(1000, 100, Affinity.Normal, Affinity.Normal, false, 1.0, false, RebornJob.Warrior, RebornJob.none, false);
			sumNoneMag += BattleManager.CalcSkillDamage(1000, 100, Affinity.Normal, Affinity.Normal, false, 1.0, false, RebornJob.none, RebornJob.none, true);
			sumWitMag += BattleManager.CalcSkillDamage(1000, 100, Affinity.Normal, Affinity.Normal, false, 1.0, false, RebornJob.Wit, RebornJob.none, true);
			sumSeerMag += BattleManager.CalcSkillDamage(1000, 100, Affinity.Normal, Affinity.Normal, false, 1.0, false, RebornJob.Seer, RebornJob.none, true);
			sumTakenNonePhys += BattleManager.CalcSkillDamage(1000, 100, Affinity.Normal, Affinity.Normal, false, 1.0, false, RebornJob.none, RebornJob.none, false);
			sumTakenKnightPhys += BattleManager.CalcSkillDamage(1000, 100, Affinity.Normal, Affinity.Normal, false, 1.0, false, RebornJob.none, RebornJob.Knight, false);
			sumTakenNoneMag += BattleManager.CalcSkillDamage(1000, 100, Affinity.Normal, Affinity.Normal, false, 1.0, false, RebornJob.none, RebornJob.none, true);
			sumTakenPriestMag += BattleManager.CalcSkillDamage(1000, 100, Affinity.Normal, Affinity.Normal, false, 1.0, false, RebornJob.none, RebornJob.Priest, true);
		}
		Assert(sumKillerPhys > sumNonePhys && sumWarriorPhys > sumNonePhys,
			"Killer/Warrior physical damage passive increases average damage");
		Assert(sumWitMag > sumSeerMag && sumSeerMag > sumNoneMag,
			"Wit/Seer magic damage passive increases average damage");
		Assert(sumTakenKnightPhys < sumTakenNonePhys, "Knight physical damage reduction lowers incoming physical damage");
		Assert(sumTakenPriestMag < sumTakenNoneMag, "Priest magic damage reduction lowers incoming magic damage");

		int zeroDmg = BattleManager.CalcSkillDamage(0, 0, Affinity.Normal, Affinity.Normal, false, 0.0, false, RebornJob.Killer, RebornJob.Knight, false);
		int hugeDmg = BattleManager.CalcSkillDamage(int.MaxValue, 0, Affinity.Fire, Affinity.Wind, false, 10.0, false, RebornJob.Killer, RebornJob.none, false);
		Assert(zeroDmg >= 1 && hugeDmg > 0, "CalcSkillDamage boundary/overflow guards hold (zero=" + zeroDmg + ", huge=" + hugeDmg + ")");
	}

	public static void T57_Account_BankGoldDepositWithdrawAndPersistence(Phase4Ctx c)
	{
		Player p1 = c.P1;
		CharacterDataBase cdb = c.Cdb;
		Console.WriteLine("[Test 57] AC29 Gold Bank Deposit/Withdraw, Overflow & Insufficient Guards, Balance Sync & MariaDB Round-Trip");

		AC29 ac29 = new AC29();
		Assert(ac29.ID == 29, "AC29.ID == 29");

		bool dirtyCalled = false;
		uint dirtyCid = 0u;
		Action<uint, Player> prevDirty = Player.OnPlayerDirty;
		Player.OnPlayerDirty = delegate(uint cid, Player pl)
		{
			dirtyCalled = true;
			dirtyCid = cid;
		};

		try
		{
			// Helper: build C->S AC29 [29, sub, amount(4)] packet
			Func<byte, uint, RecievePacket> makeBankPkt = delegate(byte subCode, uint amt)
			{
				byte[] raw = new byte[10];
				raw[0] = 244; raw[1] = 68; raw[2] = 6; raw[3] = 0;
				raw[4] = 29; raw[5] = subCode;
				byte[] amtBytes = BitConverter.GetBytes(amt);
				raw[6] = amtBytes[0]; raw[7] = amtBytes[1]; raw[8] = amtBytes[2]; raw[9] = amtBytes[3];
				RecievePacket rp = new RecievePacket(raw);
				rp.Unpack8();
				return rp;
			};

			// 1. Deposit success (29,1)
			p1.SetGold(5000);
			p1.BankGold = 0u;
			dirtyCalled = false; dirtyCid = 0u;
			DrainOutgoingPackets(p1);
			ac29.ProcessPkt(p1, makeBankPkt(1, 2000u));
			List<byte[]> depPkts = DrainOutgoingPackets(p1);
			Assert(p1.Gold == 3000u && p1.BankGold == 2000u, "Deposit 2000 updated Gold=3000, BankGold=2000");
			Assert(dirtyCalled && dirtyCid == c.Cid1, "Deposit triggered Player.OnPlayerDirty");
			Assert(depPkts.Exists(delegate(byte[] b) { return b.Length >= 10 && b[4] == 26 && b[5] == 4 && BitConverter.ToUInt32(b, 6) == 3000u; }),
				"Deposit emitted SendGold (26,4,3000)");
			Assert(depPkts.Exists(delegate(byte[] b) { return b.Length >= 10 && b[4] == 29 && b[5] == 1 && BitConverter.ToUInt32(b, 6) == 2000u; }),
				"Deposit emitted AC 29,1 deposit ack (2000)");
			Assert(depPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 29 && b[5] == 7; })
				&& depPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 29 && b[5] == 8; }),
				"Deposit emitted unlock 29,7 + 29,8");

			// 2. Deposit insufficient pocket gold & zero-amount guards
			dirtyCalled = false;
			DrainOutgoingPackets(p1);
			ac29.ProcessPkt(p1, makeBankPkt(1, 9999u));
			List<byte[]> depFailPkts = DrainOutgoingPackets(p1);
			Assert(p1.Gold == 3000u && p1.BankGold == 2000u && !dirtyCalled, "Deposit rejected when Gold < amount");
			Assert(!depFailPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 29 && b[5] == 1; }),
				"Rejected deposit did not emit 29,1 ack");
			Assert(depFailPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 29 && b[5] == 7; })
				&& depFailPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 29 && b[5] == 8; }),
				"Rejected deposit still unlocked UI with 29,7 + 29,8");

			dirtyCalled = false;
			DrainOutgoingPackets(p1);
			ac29.ProcessPkt(p1, makeBankPkt(1, 0u));
			List<byte[]> depZeroPkts = DrainOutgoingPackets(p1);
			Assert(p1.Gold == 3000u && p1.BankGold == 2000u && !dirtyCalled, "Zero-amount deposit ignored safely");
			Assert(depZeroPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 29 && b[5] == 7; })
				&& depZeroPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 29 && b[5] == 8; }),
				"Zero-amount deposit still unlocked UI with 29,7 + 29,8");

			// 3. Deposit BankGold cap (9,999,999) & uint overflow guard
			p1.SetGold(1000);
			p1.BankGold = AC29.MaxBankGold - 50u;
			dirtyCalled = false;
			DrainOutgoingPackets(p1);
			ac29.ProcessPkt(p1, makeBankPkt(1, 100u));
			List<byte[]> depCapPkts = DrainOutgoingPackets(p1);
			Assert(p1.Gold == 1000u && p1.BankGold == AC29.MaxBankGold - 50u && !dirtyCalled,
				"Deposit rejected when BankGold + amount exceeds client cap 9,999,999");
			Assert(depCapPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 29 && b[5] == 7; })
				&& depCapPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 29 && b[5] == 8; }),
				"Cap-rejected deposit unlocked UI with 29,7 + 29,8");

			p1.BankGold = uint.MaxValue - 10u;
			uint bankBeforeOvf = p1.BankGold; // Clamped to MaxBankGold by Player.BankGold setter
			dirtyCalled = false;
			DrainOutgoingPackets(p1);
			ac29.ProcessPkt(p1, makeBankPkt(1, 100u));
			List<byte[]> depOvfPkts = DrainOutgoingPackets(p1);
			Assert(p1.Gold == 1000u && p1.BankGold == bankBeforeOvf && bankBeforeOvf <= Player.MaxBankGold && !dirtyCalled,
				"Deposit prevented BankGold uint wrap-around overflow");
			Assert(depOvfPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 29 && b[5] == 7; })
				&& depOvfPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 29 && b[5] == 8; }),
				"Overflow-rejected deposit unlocked UI with 29,7 + 29,8");

			// 4. Withdraw success (29,2)
			p1.SetGold(1000);
			p1.BankGold = 5000u;
			dirtyCalled = false; dirtyCid = 0u;
			DrainOutgoingPackets(p1);
			ac29.ProcessPkt(p1, makeBankPkt(2, 1500u));
			List<byte[]> wdPkts = DrainOutgoingPackets(p1);
			Assert(p1.Gold == 2500u && p1.BankGold == 3500u, "Withdraw 1500 updated Gold=2500, BankGold=3500");
			Assert(dirtyCalled && dirtyCid == c.Cid1, "Withdraw triggered Player.OnPlayerDirty");
			Assert(wdPkts.Exists(delegate(byte[] b) { return b.Length >= 10 && b[4] == 26 && b[5] == 4 && BitConverter.ToUInt32(b, 6) == 2500u; }),
				"Withdraw emitted SendGold (26,4,2500)");
			Assert(wdPkts.Exists(delegate(byte[] b) { return b.Length >= 10 && b[4] == 29 && b[5] == 2 && BitConverter.ToUInt32(b, 6) == 1500u; }),
				"Withdraw emitted AC 29,2 withdraw ack (1500)");
			Assert(wdPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 29 && b[5] == 7; })
				&& wdPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 29 && b[5] == 8; }),
				"Withdraw emitted unlock 29,7 + 29,8");

			// 5. Withdraw insufficient BankGold guard
			dirtyCalled = false;
			DrainOutgoingPackets(p1);
			ac29.ProcessPkt(p1, makeBankPkt(2, 4000u));
			List<byte[]> wdFailPkts = DrainOutgoingPackets(p1);
			Assert(p1.Gold == 2500u && p1.BankGold == 3500u && !dirtyCalled, "Withdraw rejected when BankGold < amount");
			Assert(!wdFailPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 29 && b[5] == 2; }),
				"Rejected withdraw did not emit 29,2 ack");
			Assert(wdFailPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 29 && b[5] == 7; })
				&& wdFailPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 29 && b[5] == 8; }),
				"Rejected withdraw still unlocked UI with 29,7 + 29,8");

			// 6. Withdraw pocket Gold cap (999,999) / overflow guard
			p1.SetGold(999950);
			p1.BankGold = 5000u;
			dirtyCalled = false;
			DrainOutgoingPackets(p1);
			ac29.ProcessPkt(p1, makeBankPkt(2, 100u));
			List<byte[]> wdOvfPkts = DrainOutgoingPackets(p1);
			Assert(p1.Gold == 999950u && p1.BankGold == 5000u && !dirtyCalled,
				"Withdraw rejected when Gold + amount exceeds pocket cap 999,999");
			Assert(wdOvfPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 29 && b[5] == 7; })
				&& wdOvfPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 29 && b[5] == 8; }),
				"Cap-rejected withdraw unlocked UI with 29,7 + 29,8");

			// 7. C->S sub=4 balance query / sync (S->C 29,4) + Clear() reset
			DrainOutgoingPackets(p1);
			ac29.ProcessPkt(p1, makeBankPkt(4, 0u));
			List<byte[]> syncPkts = DrainOutgoingPackets(p1);
			Assert(syncPkts.Exists(delegate(byte[] b) { return b.Length >= 10 && b[4] == 29 && b[5] == 4 && BitConverter.ToUInt32(b, 6) == 5000u; }),
				"AC 29,4 balance sync emitted exact BankGold (5000)");
			Assert(syncPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 29 && b[5] == 7; })
				&& syncPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 29 && b[5] == 8; }),
				"AC 29 sub=4 emitted unlock 29,7 + 29,8");

			Player pClear = CreateTestPlayer(9999997u, "ClearBankTest", c.ItemDat);
			pClear.BankGold = 12345u;
			pClear.Clear();
			Assert(pClear.BankGold == 0u, "Player.Clear() reset BankGold to 0");

			// 8. MariaDB idempotent migration & round-trip persistence
			cdb.EnsureBankGoldColumn();
			cdb.EnsureBankGoldColumn();
			p1.SetGold(4321);
			p1.BankGold = 7654321u;
			Assert(cdb.WriteNewPlayer(c.Cid1, p1), "WriteNewPlayer created characters row with bankGold");
			Assert(cdb.WritePlayer(c.Cid1, p1), "WritePlayer persisted Gold=4321 and BankGold=7654321");

			Player pReload = CreateTestPlayer(c.Cid1, "ReloadBank1", c.ItemDat);
			Assert(cdb.GetCharacterData(c.Cid1, ref pReload), "GetCharacterData loaded character");
			Assert(pReload.Gold == 4321u && pReload.BankGold == 7654321u,
				"MariaDB round-trip restored Gold=4321 and BankGold=7654321");

			cdb.UpdateBankGold(c.Cid1, 8888888u);
			Player pReload2 = CreateTestPlayer(c.Cid1, "ReloadBank2", c.ItemDat);
			Assert(cdb.GetCharacterData(c.Cid1, ref pReload2) && pReload2.BankGold == 8888888u,
				"UpdateBankGold persisted and GetCharacterData restored BankGold=8888888");
		}
		finally
		{
			Player.OnPlayerDirty = prevDirty;
			CleanupAll(cdb, c.Cid1);
		}
	}
	public static void T63_Account_ItemStorageBoundsAndEquipMetaPreservation(Phase4Ctx c)
	{
		Player p1 = c.P1;
		Player p2 = c.P2;
		CharacterDataBase cdb = c.Cdb;
		GameDataBase gdb = c.Gdb;
		PhxItemDat itemDat = c.ItemDat;
		Console.WriteLine("[Test 63] AC30 Item Storage Bounds, Battle/Trade Guards, Equip Meta, Vehicle Dismount, Anti-Evaporation & DB Round-Trip");

		AC30 ac30 = new AC30();
		Assert(ac30.ID == 30, "AC30.ID == 30");

		Func<byte, byte[], RecievePacket> makeAc30Pkt = delegate(byte subCode, byte[] payload)
		{
			int dataLen = (payload != null) ? payload.Length : 0;
			ushort bodyLen = (ushort)(2 + dataLen);
			byte[] raw = new byte[4 + bodyLen];
			raw[0] = 244;
			raw[1] = 68;
			raw[2] = (byte)(bodyLen & 0xFF);
			raw[3] = (byte)(bodyLen >> 8);
			raw[4] = 30;
			raw[5] = subCode;
			for (int i = 0; i < dataLen; i++)
			{
				raw[6 + i] = payload[i];
			}
			RecievePacket rp = new RecievePacket(raw);
			rp.Unpack8();
			return rp;
		};

		Func<List<byte[]>, bool> hasUnlockPair = delegate(List<byte[]> pkts)
		{
			bool has6 = pkts.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 30 && b[5] == 6; });
			bool has7 = pkts.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 30 && b[5] == 7; });
			return has6 && has7;
		};

		try
		{
			p1.Inv.RemoveAll(true);
			p1.Storage.RemoveAll(true);

			PhxItemInfo eqInfo = itemDat.GetItemByID(10002);
			Assert(eqInfo != null && eqInfo.ItemID == 10002, "Item.dat has equip 10002");
			PhxItemInfo appleInfo = itemDat.GetItemByID(41001);
			Assert(appleInfo != null && appleInfo.ItemID == 41001, "Item.dat has stackable 41001");

			// 1. Equip deposit (sub=4), move inside storage (sub=3), DB round-trip, and withdraw (sub=1) with full metadata
			InvItem eq = new InvItem();
			eq.CopyFrom(eqInfo);
			eq.Ammt = 1;
			eq.Damage = 14;
			eq.Forge = 7;
			eq.BombID = 3;
			eq.SocketID = 61044;
			eq.SewID = 22166;
			Assert(p1.Inv.AddItem(eq, 1, false) == 1, "Placed forged/socketed equip 10002 in bag slot 1");

			DrainOutgoingPackets(p1);
			ac30.ProcessPkt(p1, makeAc30Pkt(4, new byte[] { 5, 1 }));
			List<byte[]> depEqPkts = DrainOutgoingPackets(p1);
			Assert(hasUnlockPair(depEqPkts), "AC30 sub=4 deposit emitted 30,6 + 30,7 unlock");
			Assert(p1.Inv[1].ItemID == 0, "Bag slot 1 cleared after deposit");
			Assert(p1.Storage[5].ItemID == 10002 && p1.Storage[5].Ammt == 1
				&& p1.Storage[5].Damage == 14 && p1.Storage[5].Forge == 7 && p1.Storage[5].BombID == 3
				&& p1.Storage[5].SocketID == 61044 && p1.Storage[5].SewID == 22166,
				"Storage slot 5 preserved Damage/Forge/BombID/SocketID/SewID on deposit");

			// Verify S->C 30,1 wire snapshot encodes metadata at exact offsets
			bool sawEqWire = depEqPkts.Exists(delegate(byte[] b)
			{
				if (b == null || b.Length < 6 + 31 || b[4] != 30 || b[5] != 1) return false;
				byte slot = b[6];
				ushort iid = BitConverter.ToUInt16(b, 7);
				byte amt = b[9];
				byte dmg = b[10];
				ushort sock = BitConverter.ToUInt16(b, 11 + 8);
				byte forge = b[11 + 18];
				byte bomb = b[11 + 19];
				ushort sew = BitConverter.ToUInt16(b, 11 + 20);
				return slot == 5 && iid == 10002 && amt == 1 && dmg == 14
					&& sock == 61044 && forge == 7 && bomb == 3 && sew == 22166;
			});
			Assert(sawEqWire, "S->C 30,1 wire packet encoded equip Damage/Forge/BombID/SocketID/SewID");

			// Move inside storage (sub=3: slot 5 -> slot 12) preserves metadata
			DrainOutgoingPackets(p1);
			ac30.ProcessPkt(p1, makeAc30Pkt(3, new byte[] { 5, 12 }));
			Assert(hasUnlockPair(DrainOutgoingPackets(p1)), "AC30 sub=3 move emitted unlock");
			Assert(p1.Storage[5].ItemID == 0 && p1.Storage[12].ItemID == 10002
				&& p1.Storage[12].Damage == 14 && p1.Storage[12].Forge == 7 && p1.Storage[12].BombID == 3
				&& p1.Storage[12].SocketID == 61044 && p1.Storage[12].SewID == 22166,
				"MoveInStorage preserved all equip metadata");

			// MariaDB round-trip for Storage[12] with full equip metadata
			Assert(cdb.WriteNewPlayer(c.Cid1, p1), "WriteNewPlayer succeeded for AC30 DB round-trip");
			Assert(cdb.WritePlayer(c.Cid1, p1), "WritePlayer persisted Storage[12]");
			Player pReload = CreateTestPlayer(c.Cid1, "ReloadAc30", itemDat);
			gdb.LoadFinalData(pReload);
			Assert(pReload.Storage[12].ItemID == 10002 && pReload.Storage[12].Ammt == 1
				&& pReload.Storage[12].Damage == 14 && pReload.Storage[12].Forge == 7 && pReload.Storage[12].BombID == 3
				&& pReload.Storage[12].SocketID == 61044 && pReload.Storage[12].SewID == 22166,
				"MariaDB round-trip restored Storage[12] with full equip metadata");

			// Withdraw equip (sub=1: storage slot 12 -> bag) preserves metadata
			DrainOutgoingPackets(p1);
			ac30.ProcessPkt(p1, makeAc30Pkt(1, new byte[] { 12 }));
			Assert(hasUnlockPair(DrainOutgoingPackets(p1)), "AC30 sub=1 withdraw emitted unlock");
			byte eqBagSlot = 0;
			Assert(p1.Storage[12].ItemID == 0 && p1.Inv.ContainsItem(10002, out eqBagSlot),
				"Equip 10002 withdrawn from storage slot 12 to bag slot " + eqBagSlot);
			Assert(p1.Inv[eqBagSlot].Damage == 14 && p1.Inv[eqBagSlot].Forge == 7 && p1.Inv[eqBagSlot].BombID == 3
				&& p1.Inv[eqBagSlot].SocketID == 61044 && p1.Inv[eqBagSlot].SewID == 22166,
				"Withdrawn equip in bag preserved Damage/Forge/BombID/SocketID/SewID");

			// 2. Stack cap (<= 50) & Parent anchor resolution (both bag and storage)
			p1.Inv.RemoveAll(true);
			p1.Storage.RemoveAll(true);
			InvItem bagApples = new InvItem();
			bagApples.CopyFrom(appleInfo);
			bagApples.Ammt = 40;
			Assert(p1.Inv.AddItem(bagApples, 2, false) == 40, "Added 41001 x40 to bag slot 2");
			InvItem storApples = new InvItem();
			storApples.CopyFrom(appleInfo);
			storApples.Ammt = 30;
			p1.Storage[3].CopyFrom(storApples);

			DrainOutgoingPackets(p1);
			ac30.ProcessPkt(p1, makeAc30Pkt(4, new byte[] { 3, 2 }));
			Assert(hasUnlockPair(DrainOutgoingPackets(p1)), "Stack-capped sub=4 emitted unlock");
			Assert(p1.Storage[3].Ammt == 50 && p1.Inv[2].Ammt == 20,
				"Deposit into stackable slot capped at 50 and left 20 in bag (no evaporation)");

			// Depositing again into full 50-stack slot must be safely rejected
			DrainOutgoingPackets(p1);
			ac30.ProcessPkt(p1, makeAc30Pkt(4, new byte[] { 3, 2 }));
			Assert(hasUnlockPair(DrainOutgoingPackets(p1)), "Full-stack sub=4 emitted unlock");
			Assert(p1.Storage[3].Ammt == 50 && p1.Inv[2].Ammt == 20,
				"Full-stack storage slot rejected extra deposit without loss");

			// Multi-cell Parent resolution in bag (sub=2 using child slot 7 -> parent slot 2)
			p1.Inv[7].Clear();
			p1.Inv[7].Parent = 2;
			DrainOutgoingPackets(p1);
			ac30.ProcessPkt(p1, makeAc30Pkt(2, new byte[] { 7 }));
			Assert(hasUnlockPair(DrainOutgoingPackets(p1)), "Parent-resolved sub=2 emitted unlock");
			Assert(p1.Inv[2].ItemID == 0 && p1.Storage[1].ItemID == 41001 && p1.Storage[1].Ammt == 20,
				"Bag child slot Parent=2 resolved to anchor and deposited 41001 x20 into Storage[1]");

			// Multi-cell Parent resolution in storage (sub=1 using child slot 22 -> parent slot 1)
			p1.Storage[22].Clear();
			p1.Storage[22].Parent = 1;
			DrainOutgoingPackets(p1);
			ac30.ProcessPkt(p1, makeAc30Pkt(1, new byte[] { 22 }));
			Assert(hasUnlockPair(DrainOutgoingPackets(p1)), "Storage Parent-resolved sub=1 emitted unlock");
			Assert(p1.Storage[1].ItemID == 0 && p1.Inv.ContainsItem(41001),
				"Storage child slot Parent=1 resolved to anchor and withdrew 41001 x20");

			// 3. Battle guard & Trade guard reject storage access and emit unlock
			p1.Inv.RemoveAll(true);
			p1.Storage.RemoveAll(true);
			Assert(p1.Inv.AddItem(41001, 5) == 5, "Added 41001 x5 to bag for battle/trade guard test");
			p1.Storage[4].CopyFrom(storApples);
			p1.Storage[4].Ammt = 10;

			NpcInfo guardMob = new NpcInfo();
			guardMob.NpcID = 17001;
			guardMob.Name = "AC30GuardMob";
			guardMob.Level = 1;
			guardMob.HP = 500;
			guardMob.SP = 10;
			guardMob.STR = 1;
			guardMob.CON = 1;
			guardMob.AGI = 1;
			List<NpcInfo> mobList = new List<NpcInfo>();
			mobList.Add(guardMob);
			Assert(BattleManager.StartWildBattle(p1, mobList, 140), "Started battle for AC30 battle guard");

			DrainOutgoingPackets(p1);
			ac30.ProcessPkt(p1, makeAc30Pkt(2, new byte[] { 1 }));
			Assert(hasUnlockPair(DrainOutgoingPackets(p1)), "Battle-guarded AC30 deposit emitted 30,6 + 30,7 unlock");
			Assert(p1.Inv[1].ItemID == 41001 && p1.Inv[1].Ammt == 5 && p1.Storage[1].ItemID == 0,
				"Battle-guarded deposit did not move item");

			DrainOutgoingPackets(p1);
			ac30.ProcessPkt(p1, makeAc30Pkt(1, new byte[] { 4 }));
			Assert(hasUnlockPair(DrainOutgoingPackets(p1)), "Battle-guarded AC30 withdraw emitted 30,6 + 30,7 unlock");
			Assert(p1.Storage[4].ItemID == 41001 && p1.Storage[4].Ammt == 10,
				"Battle-guarded withdraw did not move item");

			BattleManager.ForceClear(c.Cid1);
			Assert(!BattleManager.IsInBattle(c.Cid1), "Cleared battle state");

			string tradeMsg;
			Assert(TradeManager.RequestTrade(p1, p2, out tradeMsg) && TradeManager.IsInTrade(c.Cid1),
				"Started trade for AC30 trade guard");
			DrainOutgoingPackets(p1);
			ac30.ProcessPkt(p1, makeAc30Pkt(2, new byte[] { 1 }));
			Assert(hasUnlockPair(DrainOutgoingPackets(p1)), "Trade-guarded AC30 deposit emitted 30,6 + 30,7 unlock");
			Assert(p1.Inv[1].ItemID == 41001 && p1.Inv[1].Ammt == 5 && p1.Storage[1].ItemID == 0,
				"Trade-guarded deposit did not move item");
			TradeManager.CancelTrade(p1);
			Assert(!TradeManager.IsInTrade(c.Cid1), "Cleared trade state");

			// 4. Truncated packets, invalid bounds, unknown subcode, and null safety
			ac30.ProcessPkt(null, null);
			ac30.ProcessPkt(p1, null);

			DrainOutgoingPackets(p1);
			RecievePacket truncHdr = new RecievePacket(new byte[] { 244, 68, 1, 0, 30 });
			truncHdr.Unpack8();
			ac30.ProcessPkt(p1, truncHdr);
			Assert(hasUnlockPair(DrainOutgoingPackets(p1)), "Truncated AC30 header (<6B) safely unlocked");

			DrainOutgoingPackets(p1);
			ac30.ProcessPkt(p1, makeAc30Pkt(1, new byte[0]));
			Assert(hasUnlockPair(DrainOutgoingPackets(p1)), "Empty sub=1 payload safely unlocked");

			DrainOutgoingPackets(p1);
			ac30.ProcessPkt(p1, makeAc30Pkt(2, new byte[0]));
			Assert(hasUnlockPair(DrainOutgoingPackets(p1)), "Empty sub=2 payload safely unlocked");

			DrainOutgoingPackets(p1);
			ac30.ProcessPkt(p1, makeAc30Pkt(3, new byte[] { 1 }));
			Assert(hasUnlockPair(DrainOutgoingPackets(p1)), "Truncated sub=3 (1B) safely unlocked");

			DrainOutgoingPackets(p1);
			ac30.ProcessPkt(p1, makeAc30Pkt(3, new byte[] { 4, 4 }));
			Assert(hasUnlockPair(DrainOutgoingPackets(p1)), "sub=3 same-slot (4->4) safely unlocked");

			DrainOutgoingPackets(p1);
			ac30.ProcessPkt(p1, makeAc30Pkt(4, new byte[] { 0, 51 }));
			Assert(hasUnlockPair(DrainOutgoingPackets(p1)), "sub=4 out-of-range slots (0, 51) safely unlocked");

			DrainOutgoingPackets(p1);
			ac30.ProcessPkt(p1, makeAc30Pkt(5, new byte[] { 51, 255 }));
			Assert(hasUnlockPair(DrainOutgoingPackets(p1)), "sub=5 out-of-range slots (51, 255) safely unlocked");

			DrainOutgoingPackets(p1);
			ac30.ProcessPkt(p1, makeAc30Pkt(99, new byte[] { 1, 2 }));
			Assert(hasUnlockPair(DrainOutgoingPackets(p1)), "Unknown sub=99 safely unlocked");

			Assert(p1.Inv[1].ItemID == 41001 && p1.Inv[1].Ammt == 5
				&& p1.Storage[4].ItemID == 41001 && p1.Storage[4].Ammt == 10,
				"All malformed/out-of-bounds packets left bag and storage intact");

			// 5. Full-bag withdraw anti-evaporation (equip with metadata & stackable with bag full at 50/slot)
			p1.Inv.RemoveAll(true);
			p1.Storage.RemoveAll(true);
			for (byte s = 1; s <= 50; s++)
			{
				InvItem fill = new InvItem();
				fill.CopyFrom(appleInfo);
				fill.Ammt = 50;
				p1.Inv[s].CopyFrom(fill);
			}
			InvItem storedEq = new InvItem();
			storedEq.CopyFrom(eqInfo);
			storedEq.Ammt = 1;
			storedEq.Damage = 9;
			storedEq.Forge = 4;
			storedEq.BombID = 2;
			storedEq.SocketID = 61026;
			storedEq.SewID = 22166;
			p1.Storage[10].CopyFrom(storedEq);

			InvItem storedStack = new InvItem();
			storedStack.CopyFrom(appleInfo);
			storedStack.Ammt = 12;
			p1.Storage[11].CopyFrom(storedStack);

			DrainOutgoingPackets(p1);
			ac30.ProcessPkt(p1, makeAc30Pkt(1, new byte[] { 10 }));
			Assert(hasUnlockPair(DrainOutgoingPackets(p1)), "Full-bag sub=1 withdraw emitted unlock");
			Assert(p1.Storage[10].ItemID == 10002 && p1.Storage[10].Ammt == 1
				&& p1.Storage[10].Damage == 9 && p1.Storage[10].Forge == 4 && p1.Storage[10].BombID == 2
				&& p1.Storage[10].SocketID == 61026 && p1.Storage[10].SewID == 22166,
				"Full-bag sub=1 withdraw did not evaporate equip or lose metadata");

			DrainOutgoingPackets(p1);
			ac30.ProcessPkt(p1, makeAc30Pkt(5, new byte[] { 1, 10 }));
			Assert(hasUnlockPair(DrainOutgoingPackets(p1)), "Full-bag sub=5 withdraw emitted unlock");
			Assert(p1.Storage[10].ItemID == 10002 && p1.Storage[10].Forge == 4 && p1.Storage[10].SocketID == 61026,
				"Full-bag sub=5 withdraw did not evaporate equip");

			DrainOutgoingPackets(p1);
			ac30.ProcessPkt(p1, makeAc30Pkt(1, new byte[] { 11 }));
			Assert(hasUnlockPair(DrainOutgoingPackets(p1)), "Full-bag stackable withdraw emitted unlock");
			Assert(p1.Storage[11].ItemID == 41001 && p1.Storage[11].Ammt == 12 && p1.Inv[1].Ammt == 50,
				"Full-bag stackable withdraw did not overflow >50 or evaporate");

			// 6. Mounted vehicle capsule deposit (48061 -> ActiveVehicleId 48044) safely dismounts without ghost riding
			if (Player.ResolveVehicleIdFunc == null || Player.ResolveVehicleIdFunc(48061) != 48044)
			{
				TrafficDatLoader.Load(Path.Combine(SrvDir, "Data", "TrafficSetting.txt"));
				Player.ResolveVehicleIdFunc = TrafficDatLoader.ResolveVehicleId;
			}
			Assert(Player.ResolveVehicleIdFunc != null && Player.ResolveVehicleIdFunc(48061) == 48044,
				"Capsule 48061 resolves to vehicle 48044 via ResolveVehicleIdFunc");

			p1.Inv.RemoveAll(true);
			p1.Storage.RemoveAll(true);
			PhxItemInfo capInfo = itemDat.GetItemByID(48061);
			if (capInfo == null) { capInfo = new PhxItemInfo(); capInfo.ItemID = 48061; }
			InvItem capMounted = new InvItem();
			capMounted.CopyFrom(capInfo);
			capMounted.Ammt = 1;
			Assert(p1.Inv.AddItem(capMounted, 1, false) == 1, "Placed capsule 48061 in bag slot 1");

			InvItem capSpare = new InvItem();
			capSpare.CopyFrom(capInfo);
			capSpare.Ammt = 1;
			Assert(p1.Inv.AddItem(capSpare, 26, false) == 1, "Placed spare capsule 48061 in bag slot 26");

			Assert(p1.MountVehicle(48044, true, 1), "Mounted vehicle 48044 from capsule 48061 at slot 1");
			Assert(p1.ActiveVehicleId == 48044 && p1.ActiveVehicleItemId == 48061 && p1.ActiveVehicleSlot == 1,
				"ActiveVehicleId=48044, ActiveVehicleItemId=48061, ActiveVehicleSlot=1");

			// Depositing spare capsule at slot 26 must NOT dismount active slot 1
			DrainOutgoingPackets(p1);
			ac30.ProcessPkt(p1, makeAc30Pkt(2, new byte[] { 26 }));
			Assert(p1.Inv[26].ItemID == 0 && p1.Storage[1].ItemID == 48061 && p1.ActiveVehicleId == 48044 && p1.ActiveVehicleSlot == 1,
				"Depositing spare capsule in slot 26 kept mounted vehicle active");

			// Move mounted capsule 1 -> 36 (stale ActiveVehicleSlot=1), then deposit slot 36 via sub=4
			p1.Inv.MoveItem(1, 36, 1);
			Assert(p1.Inv[1].ItemID == 0 && p1.Inv[36].ItemID == 48061 && p1.ActiveVehicleId == 48044,
				"Moved mounted capsule to slot 36 with stale ActiveVehicleSlot=1");
			DrainOutgoingPackets(p1);
			ac30.ProcessPkt(p1, makeAc30Pkt(4, new byte[] { 20, 36 }));
			List<byte[]> capDepPkts = DrainOutgoingPackets(p1);
			Assert(p1.ActiveVehicleId == 0 && p1.ActiveVehicleSlot == 0 && p1.Inv[36].ItemID == 0 && p1.Storage[20].ItemID == 48061,
				"Depositing moved mounted capsule safely dismounted via MatchesVehicleItem/ResolveVehicleIdFunc");
			bool sawDismountPkt = capDepPkts.Exists(delegate(byte[] b)
			{
				return b != null && b.Length >= 11 && b[4] == 15 && b[5] == 11 && BitConverter.ToUInt32(b, 7) == c.Cid1;
			});
			Assert(sawDismountPkt && hasUnlockPair(capDepPkts),
				"Mounted capsule deposit emitted RECV AC 15,11 dismount + AC 30,6/7 unlock");
		}
		finally
		{
			BattleManager.ForceClear(c.Cid1);
			TradeManager.CancelTrade(p1);
			CleanupAll(cdb, c.Cid1);
		}
	}

	public static void T70_Account_EquipManagerAndAC08StatBoundsSafety(Phase4Ctx c)
	{
		Player p1 = c.P1;
		CharacterDataBase cdb = c.Cdb;
		PhxItemDat itemDat = c.ItemDat;
		Console.WriteLine("[Test 70] EquipManager ProcessSocket/AllocateStatPoints/LoadStats & AC08 Stat Bounds Safety");

		Action<uint, Player> prevDirty = Player.OnPlayerDirty;
		Action<uint, List<PetData>> prevPetsSaved = Player.OnPetsSaved;
		bool dirtyCalled = false;
		uint dirtyCid = 0u;
		bool petsSavedCalled = false;
		uint petsSavedCid = 0u;

		Player.OnPlayerDirty = delegate(uint cid, Player pl)
		{
			dirtyCalled = true;
			dirtyCid = cid;
		};
		Player.OnPetsSaved = delegate(uint cid, List<PetData> list)
		{
			petsSavedCalled = true;
			petsSavedCid = cid;
		};

		Func<byte, byte[], RecievePacket> makeAc23Pkt = delegate(byte subCode, byte[] payload)
		{
			int dataLen = (payload != null) ? payload.Length : 0;
			ushort bodyLen = (ushort)(2 + dataLen);
			byte[] raw = new byte[4 + bodyLen];
			raw[0] = 244;
			raw[1] = 68;
			raw[2] = (byte)(bodyLen & 0xFF);
			raw[3] = (byte)(bodyLen >> 8);
			raw[4] = 23;
			raw[5] = subCode;
			for (int i = 0; i < dataLen; i++)
			{
				raw[6 + i] = payload[i];
			}
			return new RecievePacket(raw);
		};

		Func<byte, byte[], RecievePacket> makeAc08Pkt = delegate(byte subCode, byte[] payload)
		{
			int dataLen = (payload != null) ? payload.Length : 0;
			ushort bodyLen = (ushort)(2 + dataLen);
			byte[] raw = new byte[4 + bodyLen];
			raw[0] = 244;
			raw[1] = 68;
			raw[2] = (byte)(bodyLen & 0xFF);
			raw[3] = (byte)(bodyLen >> 8);
			raw[4] = 8;
			raw[5] = subCode;
			for (int i = 0; i < dataLen; i++)
			{
				raw[6 + i] = payload[i];
			}
			RecievePacket rp = new RecievePacket(raw);
			rp.Unpack8();
			return rp;
		};

		Func<byte, byte, KeyValuePair<byte, uint>[], RecievePacket> makeAc08Alloc = delegate(byte target, byte count, KeyValuePair<byte, uint>[] entries)
		{
			int entryCount = (entries != null) ? entries.Length : 0;
			byte[] payload = new byte[2 + entryCount * 5];
			payload[0] = target;
			payload[1] = count;
			for (int i = 0; i < entryCount; i++)
			{
				int off = 2 + i * 5;
				payload[off] = entries[i].Key;
				byte[] valBytes = BitConverter.GetBytes(entries[i].Value);
				payload[off + 1] = valBytes[0];
				payload[off + 2] = valBytes[1];
				payload[off + 3] = valBytes[2];
				payload[off + 4] = valBytes[3];
			}
			return makeAc08Pkt(1, payload);
		};

		try
		{
			p1.Inv.RemoveAll(true);
			for (byte eqSlot = 1; eqSlot <= 6; eqSlot++)
			{
				p1.unWear(eqSlot);
			}

			// 1. EquipManager.ProcessSocket: null, truncated packets, out-of-range slots, battle guard
			PhxItemInfo bigEqInfo = new PhxItemInfo();
			bigEqInfo.ItemID = 10002;
			bigEqInfo.ItemType = (byte)eItemType.Sword;
			bigEqInfo.Equippos = 1;
			bigEqInfo.cellwidth = 2;
			bigEqInfo.cellheight = 2;

			PhxItemInfo smallEqInfo = new PhxItemInfo();
			smallEqInfo.ItemID = 10003;
			smallEqInfo.ItemType = (byte)eItemType.Sword;
			smallEqInfo.Equippos = 1;
			smallEqInfo.cellwidth = 1;
			smallEqInfo.cellheight = 1;

			PhxItemInfo appleInfo = itemDat.GetItemByID(41001);
			if (appleInfo == null)
			{
				appleInfo = new PhxItemInfo();
				appleInfo.ItemID = 41001;
				appleInfo.ItemType = (byte)eItemType.Item;
				appleInfo.cellwidth = 1;
				appleInfo.cellheight = 1;
			}

			Item bigEq = new Item(bigEqInfo);
			bigEq.Ammt = 1;
			bigEq.Damage = 11;
			bigEq.Forge = 5;
			bigEq.BombID = 2;
			bigEq.SocketID = 61026;
			bigEq.SewID = 22166;
			p1.Wear(1, bigEq);

			InvItem smallEq = new InvItem();
			smallEq.CopyFrom(smallEqInfo);
			smallEq.Ammt = 1;
			smallEq.Damage = 3;
			smallEq.Forge = 2;
			smallEq.SocketID = 61044;
			Assert(p1.Inv.AddItem(smallEq, 1, false) == 1, "Placed 1x1 equip 10003 in bag slot 1");

			// Fill remaining bag slots 2..50 so bag is 50/50 full
			for (byte s = 2; s <= 50; s++)
			{
				InvItem filler = new InvItem();
				filler.CopyFrom(appleInfo);
				filler.Ammt = 50;
				p1.Inv[s].CopyFrom(filler);
			}

			// Null & truncated packets must not throw or mutate state
			DrainOutgoingPackets(p1);
			p1.ProcessSocket(null, makeAc23Pkt(11, new byte[] { 1 }));
			p1.ProcessSocket(p1, null);
			p1.ProcessSocket(p1, new RecievePacket(new byte[] { 244, 68, 1, 0, 23 }));
			p1.ProcessSocket(p1, makeAc23Pkt(11, new byte[0]));
			p1.ProcessSocket(p1, makeAc23Pkt(12, new byte[0]));
			p1.ProcessSocket(p1, makeAc23Pkt(12, new byte[] { 1 }));
			p1.ProcessSocket(p1, makeAc23Pkt(11, new byte[] { 0 }));
			p1.ProcessSocket(p1, makeAc23Pkt(11, new byte[] { 51 }));
			p1.ProcessSocket(p1, makeAc23Pkt(12, new byte[] { 0, 1 }));
			p1.ProcessSocket(p1, makeAc23Pkt(12, new byte[] { 7, 1 }));
			p1.ProcessSocket(p1, makeAc23Pkt(12, new byte[] { 1, 0 }));
			p1.ProcessSocket(p1, makeAc23Pkt(12, new byte[] { 1, 51 }));
			List<byte[]> oobPkts70 = DrainOutgoingPackets(p1);
			bool allUnlock70 = true;
			for (int i = 0; i < oobPkts70.Count; i++)
			{
				byte[] b = oobPkts70[i];
				if (b == null || b.Length < 6 || b[4] != 23 || b[5] != 15) { allUnlock70 = false; break; }
			}
			Assert(allUnlock70, "Null/truncated/OOB AC 23,11/12 only emitted AC 23,15 unlock packets");
			Assert(p1[1].ItemID == 10002 && p1.Inv[1].ItemID == 10003,
				"Null/truncated/OOB AC 23,11/12 preserved worn and bag equips");

			// 2. Full-bag unequip (AC 23,12) atomic rollback: worn 2x2 equip must stay equipped with full metadata
			dirtyCalled = false;
			DrainOutgoingPackets(p1);
			p1.ProcessSocket(p1, makeAc23Pkt(12, new byte[] { 1, 1 }));
			List<byte[]> unwearFullPkts = DrainOutgoingPackets(p1);
			Assert(unwearFullPkts.Count == 1 && unwearFullPkts[0].Length >= 6 && unwearFullPkts[0][4] == 23 && unwearFullPkts[0][5] == 15 && !dirtyCalled,
				"Full-bag unequip emitted AC 23,15 unlock only and did not mark dirty");
			Assert(p1[1].ItemID == 10002 && p1[1].Damage == 11 && p1[1].Forge == 5
				&& p1[1].BombID == 2 && p1[1].SocketID == 61026 && p1[1].SewID == 22166,
				"Full-bag unequip atomically restored worn 10002 with all metadata");
			Assert(p1.Inv[1].ItemID == 10003 && p1.Inv[1].Forge == 2 && p1.Inv[1].SocketID == 61044,
				"Full-bag unequip left bag slot 1 equip 10003 intact");

			// 3. Full-bag swap (AC 23,11: 1x1 bag equip vs 2x2 worn equip) atomic rollback: zero item loss
			dirtyCalled = false;
			DrainOutgoingPackets(p1);
			p1.ProcessSocket(p1, makeAc23Pkt(11, new byte[] { 1 }));
			List<byte[]> swapFullPkts = DrainOutgoingPackets(p1);
			Assert(swapFullPkts.Count == 1 && swapFullPkts[0].Length >= 6 && swapFullPkts[0][4] == 23 && swapFullPkts[0][5] == 15 && !dirtyCalled,
				"Full-bag 1x1/2x2 swap rollback emitted AC 23,15 unlock only and did not mark dirty");
			Assert(p1[1].ItemID == 10002 && p1[1].Damage == 11 && p1[1].Forge == 5
				&& p1[1].BombID == 2 && p1[1].SocketID == 61026 && p1[1].SewID == 22166,
				"Full-bag swap rollback restored worn 2x2 equip 10002 with all metadata");
			Assert(p1.Inv[1].ItemID == 10003 && p1.Inv[1].Ammt == 1 && p1.Inv[1].Damage == 3
				&& p1.Inv[1].Forge == 2 && p1.Inv[1].SocketID == 61044,
				"Full-bag swap rollback restored bag 1x1 equip 10003 with all metadata");

			// 4. Battle guard (MyBattle != null) blocks wear/unwear even when bag has plenty of space
			p1.Inv.RemoveAll(true);
			Assert(p1.Inv.AddItem(smallEq, 1, false) == 1, "Re-placed 10003 in slot 1 with empty bag");
			p1.MyBattle = new Game.Battle.BattleScene(BattleRole.Defending, null);
			DrainOutgoingPackets(p1);
			p1.ProcessSocket(p1, makeAc23Pkt(12, new byte[] { 1, 2 }));
			p1.ProcessSocket(p1, makeAc23Pkt(11, new byte[] { 1 }));
			List<byte[]> battleBlockPkts = DrainOutgoingPackets(p1);
			Assert(battleBlockPkts.Count == 2
				&& battleBlockPkts[0].Length >= 6 && battleBlockPkts[0][4] == 23 && battleBlockPkts[0][5] == 15
				&& battleBlockPkts[1].Length >= 6 && battleBlockPkts[1][4] == 23 && battleBlockPkts[1][5] == 15
				&& p1[1].ItemID == 10002 && p1.Inv[1].ItemID == 10003,
				"MyBattle != null blocked AC 23,11 and AC 23,12 with AC 23,15 unlock without mutating equips");
			p1.MyBattle = null;

			// 5. AllocateStatPoints: null/empty, delta==0, unknown stat, >30000 cap, >SkillPoints, and CurHP/CurSP clamp
			p1.TotalExp = 0L;
			p1.Str = 20;
			p1.Con = 20;
			p1.Int = 20;
			p1.Wis = 20;
			p1.Agi = 20;
			p1.SkillPoints = 10;

			Assert(!p1.AllocateStatPoints(null), "AllocateStatPoints(null) rejected");
			Assert(!p1.AllocateStatPoints(new Dictionary<byte, ushort>()), "AllocateStatPoints(empty) rejected");

			Dictionary<byte, ushort> badZero = new Dictionary<byte, ushort>();
			badZero.Add(28, 0);
			Assert(!p1.AllocateStatPoints(badZero), "AllocateStatPoints(delta=0) rejected");

			Dictionary<byte, ushort> badStat = new Dictionary<byte, ushort>();
			badStat.Add(99, 1);
			Assert(!p1.AllocateStatPoints(badStat), "AllocateStatPoints(unknown statId=99) rejected");

			Dictionary<byte, ushort> overSingle = new Dictionary<byte, ushort>();
			overSingle.Add(28, 30001);
			p1.SkillPoints = 40000;
			Assert(!p1.AllocateStatPoints(overSingle) && p1.SkillPoints == 40000,
				"AllocateStatPoints(delta=30001 > 30000) rejected without deducting SkillPoints");

			p1.Str = 29995;
			Dictionary<byte, ushort> overCap = new Dictionary<byte, ushort>();
			overCap.Add(28, 10);
			Assert(!p1.AllocateStatPoints(overCap) && p1.SkillPoints == 40000,
				"AllocateStatPoints(baseStr+delta > 30000) rejected");

			p1.Str = 20;
			p1.SkillPoints = 10;
			Dictionary<byte, ushort> overPool = new Dictionary<byte, ushort>();
			overPool.Add(28, 6);
			overPool.Add(29, 5);
			Assert(!p1.AllocateStatPoints(overPool) && p1.SkillPoints == 10 && p1.Str == 20 && p1.Con == 20,
				"AllocateStatPoints(total 11 > SkillPoints 10) rejected atomically");

			p1.CurHP = p1.FullHP + 500;
			p1.CurSP = p1.FullSP + 500;
			Dictionary<byte, ushort> goodAlloc = new Dictionary<byte, ushort>();
			goodAlloc.Add(28, 3);
			goodAlloc.Add(33, 2);
			Assert(p1.AllocateStatPoints(goodAlloc), "Valid AllocateStatPoints(Str+3, Wis+2) succeeded");
			Assert(p1.SkillPoints == 5 && p1.Str == 23 && p1.Wis == 22,
				"AllocateStatPoints updated SkillPoints and stats accurately");
			Assert(p1.CurHP <= p1.FullHP && p1.CurSP <= p1.FullSP,
				"AllocateStatPoints clamped both CurHP <= FullHP and CurSP <= FullSP");

			// 6. AC08 player & pet allocation bounds, Send8_1/SendPetAllStats sync, OnPlayerDirty/SavePetsNow hooks
			AC08 ac08 = new AC08();
			Assert(ac08.ID == 8, "AC08.ID == 8");

			for (int slotIdx = 1; slotIdx <= 4; slotIdx++)
			{
				PetData existing = p1.GetPet((byte)slotIdx);
				if (existing != null) p1.RemovePetByNpcId(existing.NpcID, false);
			}
			PetData pet = PetHelper.CreateByNpcId(17216);
			Assert(pet != null, "PetHelper.CreateByNpcId(17216) created test pet");
			p1.AddPet(pet, false);
			pet.SkillPoints = 10;
			ushort petStr0 = pet.Str;
			ushort petAgi0 = pet.Agi;

			// Null, truncated header/body, illegal target, empty pet slot, unknown statId, delta==0, >SkillPoints
			dirtyCalled = false;
			petsSavedCalled = false;
			DrainOutgoingPackets(p1);
			ac08.ProcessPkt(null, null);
			ac08.ProcessPkt(p1, null);
			RecievePacket ac08TruncHdr = new RecievePacket(new byte[] { 244, 68, 1, 0, 8 });
			ac08TruncHdr.Unpack8();
			ac08.ProcessPkt(p1, ac08TruncHdr);
			ac08.ProcessPkt(p1, makeAc08Pkt(1, new byte[0]));
			ac08.ProcessPkt(p1, makeAc08Pkt(1, new byte[] { 0 }));
			ac08.ProcessPkt(p1, makeAc08Pkt(1, new byte[] { 0, 1, 28, 1, 0 }));
			ac08.ProcessPkt(p1, makeAc08Alloc(5, 1, new KeyValuePair<byte, uint>[] { new KeyValuePair<byte, uint>(28, 1u) }));
			ac08.ProcessPkt(p1, makeAc08Alloc(255, 1, new KeyValuePair<byte, uint>[] { new KeyValuePair<byte, uint>(28, 1u) }));
			ac08.ProcessPkt(p1, makeAc08Alloc(2, 1, new KeyValuePair<byte, uint>[] { new KeyValuePair<byte, uint>(28, 1u) }));
			ac08.ProcessPkt(p1, makeAc08Alloc(0, 1, new KeyValuePair<byte, uint>[] { new KeyValuePair<byte, uint>(99, 1u) }));
			ac08.ProcessPkt(p1, makeAc08Alloc(0, 1, new KeyValuePair<byte, uint>[] { new KeyValuePair<byte, uint>(28, 0u) }));
			ac08.ProcessPkt(p1, makeAc08Alloc(0, 1, new KeyValuePair<byte, uint>[] { new KeyValuePair<byte, uint>(28, 99u) }));
			ac08.ProcessPkt(p1, makeAc08Alloc(pet.Slot, 1, new KeyValuePair<byte, uint>[] { new KeyValuePair<byte, uint>(28, 11u) }));
			ac08.ProcessPkt(p1, makeAc08Alloc(pet.Slot, 1, new KeyValuePair<byte, uint>[] { new KeyValuePair<byte, uint>(28, 0u) }));
			Assert(DrainOutgoingPackets(p1).Count == 0 && !dirtyCalled && !petsSavedCalled,
				"All malformed/OOB/over-budget AC08 packets rejected with zero packets and no dirty/save");
			Assert(p1.SkillPoints == 5 && pet.SkillPoints == 10 && pet.Str == petStr0,
				"Rejected AC08 packets left player and pet SkillPoints/stats untouched");

			// Valid AC08 player allocation (target=0): syncs Send8_1 and triggers OnPlayerDirty
			dirtyCalled = false;
			dirtyCid = 0u;
			DrainOutgoingPackets(p1);
			ac08.ProcessPkt(p1, makeAc08Alloc(0, 2, new KeyValuePair<byte, uint>[] {
				new KeyValuePair<byte, uint>(28, 2u),
				new KeyValuePair<byte, uint>(30, 1u)
			}));
			List<byte[]> playerAllocPkts = DrainOutgoingPackets(p1);
			Assert(p1.SkillPoints == 2 && p1.Str == 25 && p1.Agi == 21,
				"AC08 player allocation updated Str(+2), Agi(+1), SkillPoints(5->2)");
			Assert(playerAllocPkts.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 8 && b[5] == 1; }),
				"AC08 player allocation emitted Send8_1 (8,1)");
			Assert(dirtyCalled && dirtyCid == c.Cid1,
				"AC08 player allocation triggered Player.OnPlayerDirty");

			// Pet allocation blocked while MyBattle != null
			p1.MyBattle = new Game.Battle.BattleScene(BattleRole.Defending, null);
			petsSavedCalled = false;
			DrainOutgoingPackets(p1);
			ac08.ProcessPkt(p1, makeAc08Alloc(pet.Slot, 1, new KeyValuePair<byte, uint>[] { new KeyValuePair<byte, uint>(28, 1u) }));
			Assert(DrainOutgoingPackets(p1).Count == 0 && !petsSavedCalled && pet.SkillPoints == 10,
				"AC08 pet allocation blocked when MyBattle != null");
			p1.MyBattle = null;

			// Valid AC08 pet allocation (target=pet.Slot): syncs SendPetAllStats and triggers SavePetsNow
			petsSavedCalled = false;
			petsSavedCid = 0u;
			DrainOutgoingPackets(p1);
			ac08.ProcessPkt(p1, makeAc08Alloc(pet.Slot, 2, new KeyValuePair<byte, uint>[] {
				new KeyValuePair<byte, uint>(28, 2u),
				new KeyValuePair<byte, uint>(30, 1u)
			}));
			List<byte[]> petAllocPkts = DrainOutgoingPackets(p1);
			Assert(pet.SkillPoints == 7 && pet.Str == (ushort)(petStr0 + 2) && pet.Agi == (ushort)(petAgi0 + 1),
				"AC08 pet allocation updated pet Str(+2), Agi(+1), SkillPoints(10->7)");
			Assert(petAllocPkts.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 8 && b[5] == 2; }),
				"AC08 pet allocation emitted SendPetAllStats (8,2)");
			Assert(petsSavedCalled && petsSavedCid == c.Cid1,
				"AC08 pet allocation triggered SavePetsNow / OnPetsSaved");

			// 7. LoadStats(string) bad-data resilience & valid round-trip
			p1.CurHP = 321;
			p1.CurSP = 123;
			p1.SkillPoints = 7;
			p1.TotalExp = 1000L;
			p1.Str = 25;
			p1.Int = 15;
			p1.Wis = 14;
			p1.Con = 18;
			p1.Agi = 16;
			p1.Potential = 3;
			string goodSnap = p1.StatString;

			p1.LoadStats((string)null);
			p1.LoadStats("");
			p1.LoadStats("   ");
			p1.LoadStats("100 50 0 1 2");
			p1.LoadStats("notanint 50 0 1 2 10 10 10 10 10 100 0");
			p1.LoadStats("100 50 0 1 2 -5 10 10 10 10 100 0");
			p1.LoadStats((List<long[]>)null);
			Assert(p1.CurHP == 321 && p1.CurSP == 123 && p1.SkillPoints == 7 && p1.Str == 25 && p1.TotalExp == 1000L,
				"Malformed LoadStats inputs ignored safely without throwing or corrupting stats");

			p1.CurHP = 1;
			p1.CurSP = 1;
			p1.SkillPoints = 0;
			p1.Str = 1;
			p1.LoadStats(goodSnap);
			Assert(p1.CurHP == 321 && p1.CurSP == 123 && p1.SkillPoints == 7 && p1.Str == 25
				&& p1.Int == 15 && p1.Wis == 14 && p1.Con == 18 && p1.Agi == 16
				&& p1.TotalExp == 1000L && p1.Potential == 3,
				"Valid StatString -> LoadStats round-trip restored all 12 fields accurately");
		}
		finally
		{
			p1.MyBattle = null;
			BattleManager.ForceClear(c.Cid1);
			Player.OnPlayerDirty = prevDirty;
			Player.OnPetsSaved = prevPetsSaved;
			CleanupAll(cdb, c.Cid1);
		}
	}

	public static void T74_Account_InventoryMultiCellMoveStackAndBoundsSafety(Phase4Ctx c)
	{
		Player p1 = c.P1;
		CharacterDataBase cdb = c.Cdb;
		PhxItemDat itemDat = c.ItemDat;
		Console.WriteLine("[Test 74] Inventory ProcessSocket Truncation/Bounds, Multi-Cell Parent Consistency, Stack Cap 50 & CanAddBatch Consistency");

		Func<byte, byte[], RecievePacket> makeAc23Pkt = delegate(byte subCode, byte[] payload)
		{
			int dataLen = (payload != null) ? payload.Length : 0;
			ushort bodyLen = (ushort)(2 + dataLen);
			byte[] raw = new byte[4 + bodyLen];
			raw[0] = 244;
			raw[1] = 68;
			raw[2] = (byte)(bodyLen & 0xFF);
			raw[3] = (byte)(bodyLen >> 8);
			raw[4] = 23;
			raw[5] = subCode;
			for (int i = 0; i < dataLen; i++)
			{
				raw[6 + i] = payload[i];
			}
			return new RecievePacket(raw);
		};

		Action<Inventory, string> assertParentInvariants = delegate(Inventory inv, string context)
		{
			for (byte s = 1; s <= 50; s++)
			{
				InvItem cell = inv[s];
				if (cell.ItemID != 0)
				{
					Assert(cell.Parent == 0, context + ": anchor slot " + s + " must have Parent==0 (got " + cell.Parent + ")");
					int sr = (s - 1) / 5 + 1;
					int sc = (s - 1) % 5 + 1;
					int h = Math.Max(1, cell.Height);
					int w = Math.Max(1, cell.Width);
					Assert(sr + h - 1 <= 10 && sc + w - 1 <= 5,
						context + ": anchor slot " + s + " (" + w + "x" + h + ") stays within 5x10 grid");
					for (int rr = 0; rr < h; rr++)
					{
						for (int cc = 0; cc < w; cc++)
						{
							if (rr == 0 && cc == 0) continue;
							byte child = (byte)((sr + rr - 1) * 5 + (sc + cc));
							Assert(inv[child].ItemID == 0 && inv[child].Parent == s,
								context + ": child slot " + child + " must point to Parent=" + s + " (got ItemID=" + inv[child].ItemID + ", Parent=" + inv[child].Parent + ")");
						}
					}
				}
				else if (cell.Parent != 0)
				{
					Assert(cell.Parent >= 1 && cell.Parent <= 50,
						context + ": slot " + s + " has valid Parent range (" + cell.Parent + ")");
					InvItem anchor = inv[cell.Parent];
					Assert(anchor.ItemID != 0,
						context + ": orphan Parent=" + cell.Parent + " detected at slot " + s);
					int ar = (cell.Parent - 1) / 5 + 1;
					int ac = (cell.Parent - 1) % 5 + 1;
					int cr = (s - 1) / 5 + 1;
					int cc = (s - 1) % 5 + 1;
					int ah = Math.Max(1, anchor.Height);
					int aw = Math.Max(1, anchor.Width);
					Assert(cr >= ar && cr < ar + ah && cc >= ac && cc < ac + aw,
						context + ": slot " + s + " lies outside anchor " + cell.Parent + " (" + aw + "x" + ah + ") footprint");
				}
			}
		};

		try
		{
			p1.Inv.RemoveAll(true);

			PhxItemInfo appleInfo = itemDat.GetItemByID(41001);
			if (appleInfo == null)
			{
				appleInfo = new PhxItemInfo();
				appleInfo.ItemID = 41001;
				appleInfo.ItemType = (byte)eItemType.Item;
				appleInfo.cellwidth = 1;
				appleInfo.cellheight = 1;
			}

			// 1. Null, truncated, and out-of-bounds AC 23, 3/10/15/124 packets
			InvItem seedApple = new InvItem();
			seedApple.CopyFrom(appleInfo);
			seedApple.Ammt = 10;
			Assert(p1.Inv.AddItem(seedApple, 1, false) == 10, "Seeded slot 1 with 41001 x10");

			DrainOutgoingPackets(p1);
			p1.Inv.ProcessSocket(null);
			p1.Inv.ProcessSocket(new RecievePacket());
			p1.Inv.ProcessSocket(new RecievePacket(new byte[0]));
			p1.Inv.ProcessSocket(new RecievePacket(new byte[] { 244, 68, 1, 0, 23 }));

			// Truncated AC 23,3 / 23,124 / 23,10 / 23,15
			p1.Inv.ProcessSocket(makeAc23Pkt(3, new byte[0]));
			p1.Inv.ProcessSocket(makeAc23Pkt(3, new byte[] { 1 }));
			p1.Inv.ProcessSocket(makeAc23Pkt(3, new byte[] { 1, 1 }));
			p1.Inv.ProcessSocket(makeAc23Pkt(124, new byte[] { 1, 1 }));
			p1.Inv.ProcessSocket(makeAc23Pkt(10, new byte[0]));
			p1.Inv.ProcessSocket(makeAc23Pkt(10, new byte[] { 1 }));
			p1.Inv.ProcessSocket(makeAc23Pkt(10, new byte[] { 1, 1 }));
			p1.Inv.ProcessSocket(makeAc23Pkt(15, new byte[0]));
			p1.Inv.ProcessSocket(makeAc23Pkt(15, new byte[] { 1 }));
			p1.Inv.ProcessSocket(makeAc23Pkt(15, new byte[] { 1, 1 }));

			// Out-of-bounds slots / zero qty for AC 23,3 / 23,10 / 23,15
			p1.Inv.ProcessSocket(makeAc23Pkt(3, new byte[] { 0, 1, 1 }));
			p1.Inv.ProcessSocket(makeAc23Pkt(3, new byte[] { 51, 1, 1 }));
			p1.Inv.ProcessSocket(makeAc23Pkt(3, new byte[] { 255, 1, 1 }));
			p1.Inv.ProcessSocket(makeAc23Pkt(3, new byte[] { 1, 0, 1 }));
			p1.Inv.ProcessSocket(makeAc23Pkt(10, new byte[] { 0, 1, 2 }));
			p1.Inv.ProcessSocket(makeAc23Pkt(10, new byte[] { 51, 1, 2 }));
			p1.Inv.ProcessSocket(makeAc23Pkt(10, new byte[] { 1, 1, 0 }));
			p1.Inv.ProcessSocket(makeAc23Pkt(10, new byte[] { 1, 1, 51 }));
			p1.Inv.ProcessSocket(makeAc23Pkt(10, new byte[] { 1, 0, 2 }));
			p1.Inv.ProcessSocket(makeAc23Pkt(10, new byte[] { 1, 51, 2 }));
			p1.Inv.ProcessSocket(makeAc23Pkt(10, new byte[] { 1, 1, 1 }));
			p1.Inv.ProcessSocket(makeAc23Pkt(15, new byte[] { 0, 1, 0 }));
			p1.Inv.ProcessSocket(makeAc23Pkt(15, new byte[] { 51, 1, 0 }));
			p1.Inv.ProcessSocket(makeAc23Pkt(15, new byte[] { 255, 1, 0 }));

			List<byte[]> oobPkts74 = DrainOutgoingPackets(p1);
			bool allUnlock74 = true;
			for (int i = 0; i < oobPkts74.Count; i++)
			{
				byte[] b = oobPkts74[i];
				if (b == null || b.Length < 6 || b[4] != 23 || b[5] != 15) { allUnlock74 = false; break; }
			}
			Assert(allUnlock74,
				"All null/truncated/OOB AC 23,3/10/15 packets only emitted AC 23,15 unlock packets");
			Assert(p1.Inv[1].ItemID == 41001 && p1.Inv[1].Ammt == 10,
				"All null/truncated/OOB AC 23,3/10/15 packets left slot 1 intact");

			// 2. Multi-cell items (1x2, 2x2, 2x3): move, overlapping move, edge rollback, child-slot drag & remove/drop
			p1.Inv.RemoveAll(true);

			PhxItemInfo info1x2 = new PhxItemInfo();
			info1x2.ItemID = 19901;
			info1x2.ItemType = (byte)eItemType.Sword;
			info1x2.cellwidth = 1;
			info1x2.cellheight = 2;

			PhxItemInfo info2x2 = new PhxItemInfo();
			info2x2.ItemID = 19902;
			info2x2.ItemType = (byte)eItemType.Body_Item;
			info2x2.cellwidth = 2;
			info2x2.cellheight = 2;

			PhxItemInfo info2x3 = new PhxItemInfo();
			info2x3.ItemID = 19903;
			info2x3.ItemType = (byte)eItemType.Body_Item;
			info2x3.cellwidth = 2;
			info2x3.cellheight = 3;

			InvItem item2x2 = new InvItem();
			item2x2.CopyFrom(info2x2);
			item2x2.Ammt = 1;
			item2x2.Forge = 5;
			item2x2.SocketID = 61044;
			Assert(p1.Inv.AddItem(item2x2, 1, false) == 1, "Placed 2x2 item at slot 1 ({1,2,6,7})");
			assertParentInvariants(p1.Inv, "after 2x2 add at 1");

			// Overlapping move: 2x2 from slot 1 ({1,2,6,7}) -> slot 2 ({2,3,7,8})
			DrainOutgoingPackets(p1);
			p1.Inv.ProcessSocket(makeAc23Pkt(10, new byte[] { 1, 1, 2 }));
			List<byte[]> overlapPkts = DrainOutgoingPackets(p1);
			Assert(overlapPkts.Exists(delegate(byte[] b) { return b != null && b.Length >= 9 && b[4] == 23 && b[5] == 10 && b[6] == 1 && b[7] == 1 && b[8] == 2; }),
				"Overlapping 2x2 move 1->2 emitted AC 23,10 (1,1,2)");
			Assert(p1.Inv[1].ItemID == 0 && p1.Inv[1].Parent == 0 && p1.Inv[6].ItemID == 0 && p1.Inv[6].Parent == 0,
				"Overlapping 2x2 move 1->2 cleared old cells 1 and 6");
			Assert(p1.Inv[2].ItemID == 19902 && p1.Inv[2].Forge == 5 && p1.Inv[2].SocketID == 61044,
				"Overlapping 2x2 move preserved metadata at anchor 2");
			assertParentInvariants(p1.Inv, "after overlapping 2x2 move 1->2");

			// Drag via child cell (slot 7 -> Parent=2) to slot 11 ({11,12,16,17})
			DrainOutgoingPackets(p1);
			p1.Inv.ProcessSocket(makeAc23Pkt(10, new byte[] { 7, 1, 11 }));
			List<byte[]> childDragPkts = DrainOutgoingPackets(p1);
			Assert(childDragPkts.Exists(delegate(byte[] b) { return b != null && b.Length >= 9 && b[4] == 23 && b[5] == 10 && b[6] == 2 && b[7] == 1 && b[8] == 11; }),
				"Child-slot drag resolved Parent=2 and emitted AC 23,10 (2,1,11)");
			Assert(p1.Inv[11].ItemID == 19902 && p1.Inv[2].ItemID == 0 && p1.Inv[3].Parent == 0 && p1.Inv[7].Parent == 0 && p1.Inv[8].Parent == 0,
				"Child-slot drag moved 2x2 cleanly to 11 with zero orphan Parent cells");
			assertParentInvariants(p1.Inv, "after child-slot drag 7->11");

			// Edge-reject rollback: 2x2 cannot move to right edge (slot 5) or bottom edge (slot 46)
			DrainOutgoingPackets(p1);
			p1.Inv.ProcessSocket(makeAc23Pkt(10, new byte[] { 11, 1, 5 }));
			p1.Inv.ProcessSocket(makeAc23Pkt(10, new byte[] { 11, 1, 46 }));
			Assert(DrainOutgoingPackets(p1).Count == 0 && p1.Inv[11].ItemID == 19902 && p1.Inv[12].Parent == 11 && p1.Inv[16].Parent == 11 && p1.Inv[17].Parent == 11,
				"Out-of-grid 2x2 moves rolled back cleanly at slot 11 with zero packets");
			assertParentInvariants(p1.Inv, "after 2x2 edge-reject rollback");

			// Coexist 1x2 at slot 1 ({1,6}) and 2x3 at slot 3 ({3,4,8,9,13,14})
			InvItem item1x2 = new InvItem();
			item1x2.CopyFrom(info1x2);
			item1x2.Ammt = 1;
			InvItem item2x3 = new InvItem();
			item2x3.CopyFrom(info2x3);
			item2x3.Ammt = 1;
			Assert(p1.Inv.AddItem(item1x2, 1, false) == 1, "Placed 1x2 at slot 1 ({1,6})");
			Assert(p1.Inv.AddItem(item2x3, 3, false) == 1, "Placed 2x3 at slot 3 ({3,4,8,9,13,14})");
			assertParentInvariants(p1.Inv, "after placing 1x2, 2x2, 2x3");

			// Reject moving 1x2 onto occupied anchor (3) or another item's child cell (8, 12)
			DrainOutgoingPackets(p1);
			p1.Inv.ProcessSocket(makeAc23Pkt(10, new byte[] { 1, 1, 3 }));
			p1.Inv.ProcessSocket(makeAc23Pkt(10, new byte[] { 1, 1, 8 }));
			p1.Inv.ProcessSocket(makeAc23Pkt(10, new byte[] { 1, 1, 12 }));
			Assert(DrainOutgoingPackets(p1).Count == 0 && p1.Inv[1].ItemID == 19901 && p1.Inv[3].ItemID == 19903 && p1.Inv[11].ItemID == 19902,
				"Moving onto occupied anchor or child cell rejected cleanly");
			assertParentInvariants(p1.Inv, "after rejected occupied moves");

			// Remove 2x3 via child slot 8 (RemoveItem resolves Parent=3)
			InvItem rem2x3 = p1.Inv.RemoveItem(8, 1, false);
			Assert(rem2x3 != null && rem2x3.ItemID == 19903 && rem2x3.Parent == 0,
				"RemoveItem on child slot 8 removed 2x3 anchor at slot 3");
			Assert(p1.Inv[3].ItemID == 0 && p1.Inv[4].Parent == 0 && p1.Inv[8].Parent == 0 && p1.Inv[9].Parent == 0 && p1.Inv[13].Parent == 0 && p1.Inv[14].Parent == 0,
				"All 6 cells of removed 2x3 cleared with zero orphan Parent");
			assertParentInvariants(p1.Inv, "after removing 2x3 via child slot");

			// Drop 2x2 via AC 23,3 on child slot 17 (resolves Parent=11)
			DrainOutgoingPackets(p1);
			p1.Inv.ProcessSocket(makeAc23Pkt(3, new byte[] { 17, 1, 1 }));
			List<byte[]> drop2x2Pkts = DrainOutgoingPackets(p1);
			Assert(drop2x2Pkts.Exists(delegate(byte[] b) { return b != null && b.Length >= 8 && b[4] == 23 && b[5] == 9 && b[6] == 11 && b[7] == 1; }),
				"AC 23,3 on child slot 17 emitted AC 23,9 for anchor slot 11");
			Assert(p1.Inv[11].ItemID == 0 && p1.Inv[12].Parent == 0 && p1.Inv[16].Parent == 0 && p1.Inv[17].Parent == 0,
				"All 4 cells of dropped 2x2 cleared with zero orphan Parent");
			assertParentInvariants(p1.Inv, "after dropping 2x2 via child slot");

			// Remove remaining 1x2 -> bag completely empty
			InvItem rem1x2 = p1.Inv.RemoveItem(1, 1, false);
			Assert(rem1x2 != null && rem1x2.ItemID == 19901 && p1.Inv.FilledCount == 0,
				"Removing 1x2 cleared all cells and restored FilledCount==0");
			assertParentInvariants(p1.Inv, "after clearing all multi-cell items");

			// 3. Stackable merge cap 50 without creating or losing quantity
			p1.Inv.RemoveAll(true);
			InvItem stA = new InvItem();
			stA.CopyFrom(appleInfo);
			stA.Ammt = 35;
			InvItem stB = new InvItem();
			stB.CopyFrom(appleInfo);
			stB.Ammt = 30;
			Assert(p1.Inv.AddItem(stA, 1, false) == 35 && p1.Inv.AddItem(stB, 2, false) == 30,
				"Placed stackable 41001 x35 at slot 1 and x30 at slot 2");

			DrainOutgoingPackets(p1);
			p1.Inv.ProcessSocket(makeAc23Pkt(10, new byte[] { 1, 35, 2 }));
			List<byte[]> mergePkts = DrainOutgoingPackets(p1);
			Assert(p1.Inv[1].ItemID == 41001 && p1.Inv[1].Ammt == 15 && p1.Inv[2].ItemID == 41001 && p1.Inv[2].Ammt == 50,
				"Stack merge 35+30 capped slot 2 at 50 and kept 15 in slot 1 (total 65 preserved)");
			Assert(mergePkts.Exists(delegate(byte[] b) { return b != null && b.Length >= 9 && b[4] == 23 && b[5] == 10 && b[6] == 1 && b[7] == 20 && b[8] == 2; }),
				"Stack merge emitted AC 23,10 (from=1, moved=20, to=2)");

			// Merging into already-full 50-stack must be rejected without loss
			DrainOutgoingPackets(p1);
			p1.Inv.ProcessSocket(makeAc23Pkt(10, new byte[] { 1, 15, 2 }));
			Assert(DrainOutgoingPackets(p1).Count == 0 && p1.Inv[1].Ammt == 15 && p1.Inv[2].Ammt == 50,
				"Merge into full 50-stack rejected with zero packets and zero loss");

			// Partial split to empty slot 3 preserves exact total
			DrainOutgoingPackets(p1);
			p1.Inv.ProcessSocket(makeAc23Pkt(10, new byte[] { 1, 5, 3 }));
			Assert(p1.Inv[1].Ammt == 10 && p1.Inv[2].Ammt == 50 && p1.Inv[3].Ammt == 5,
				"Partial split 15->(10,5) preserved total 65");

			// 4. CanAddBatch vs actual AddItem consistency (stackable + multi-cell geometry)
			p1.Inv.RemoveAll(true);
			ushort multiId = 39074; // 1x2 item used in T40
			PhxItemInfo multiInfo = itemDat.GetItemByID(multiId);
			Assert(multiInfo != null && multiInfo.ItemID == multiId && (multiInfo.cellwidth > 1 || multiInfo.cellheight > 1),
				"Item.dat has real multi-cell item " + multiId);

			// Invalid inputs rejected by CanAddBatch
			Assert(!p1.Inv.CanAddBatch(null), "CanAddBatch(null) returned false");
			List<KeyValuePair<ushort, int>> negBatch = new List<KeyValuePair<ushort, int>>();
			negBatch.Add(new KeyValuePair<ushort, int>(41001, -1));
			Assert(!p1.Inv.CanAddBatch(negBatch), "CanAddBatch with negative qty returned false");
			List<KeyValuePair<ushort, int>> zeroIdBatch = new List<KeyValuePair<ushort, int>>();
			zeroIdBatch.Add(new KeyValuePair<ushort, int>(0, 1));
			Assert(!p1.Inv.CanAddBatch(zeroIdBatch), "CanAddBatch with ItemID=0 returned false");

			// Fill all slots EXCEPT slot 1 (41001 x45, 5 space left), slot 2 (1x1 free), and slots {44, 49} (1x2 vertical hole)
			InvItem partialApple = new InvItem();
			partialApple.CopyFrom(appleInfo);
			partialApple.Ammt = 45;
			Assert(p1.Inv.AddItem(partialApple, 1, false) == 45, "Placed 41001 x45 in slot 1");
			for (byte s = 2; s <= 50; s++)
			{
				if (s == 2 || s == 44 || s == 49) continue;
				InvItem blk = new InvItem();
				blk.CopyFrom(appleInfo);
				blk.Ammt = 50;
				p1.Inv[s].CopyFrom(blk);
			}

			// Batch requiring 55 stackable (5 into slot 1 + 50 into slot 2) + 1x2 item (into {44, 49}): fits!
			List<KeyValuePair<ushort, int>> fitBatch = new List<KeyValuePair<ushort, int>>();
			fitBatch.Add(new KeyValuePair<ushort, int>(41001, 55));
			fitBatch.Add(new KeyValuePair<ushort, int>(multiId, 1));
			Assert(p1.Inv.CanAddBatch(fitBatch), "CanAddBatch returned true for exact-fit 55 stackable + 1x2 batch");

			// Exceeding stackable by 1 (56 + 1x2) must return false
			List<KeyValuePair<ushort, int>> overBatch = new List<KeyValuePair<ushort, int>>();
			overBatch.Add(new KeyValuePair<ushort, int>(41001, 56));
			overBatch.Add(new KeyValuePair<ushort, int>(multiId, 1));
			Assert(!p1.Inv.CanAddBatch(overBatch), "CanAddBatch returned false for 56 stackable + 1x2 overflow");

			// Execute actual AddItem matching fitBatch and verify 100% placement & Parent consistency
			Assert(p1.Inv.AddItem((ushort)41001, 55) == 55, "Actual AddItem(41001, 55) placed all 55");
			Assert(p1.Inv.AddItem(multiId, 1) == 1 && p1.Inv[44].ItemID == multiId && p1.Inv[49].Parent == 44,
				"Actual AddItem(multiId, 1) placed 1x2 item into remaining {44,49}");
			Assert(p1.Inv.FilledCount == 50, "Bag is now 50/50 full after exact-fit batch");
			assertParentInvariants(p1.Inv, "after exact-fit CanAddBatch + AddItem");

			// Disjoint 1x1 holes (2 free cells at slots 2 and 4) cannot fit 1x2 item -> both CanAddBatch and AddItem agree
			p1.Inv[2].Clear();
			p1.Inv[4].Clear();
			List<KeyValuePair<ushort, int>> disjointMulti = new List<KeyValuePair<ushort, int>>();
			disjointMulti.Add(new KeyValuePair<ushort, int>(multiId, 1));
			Assert(p1.Inv.unFilledCount == 2 && !p1.Inv.CanAddBatch(disjointMulti),
				"CanAddBatch rejected 1x2 item when only 2 disjoint 1x1 holes exist");
			Assert(p1.Inv.AddItem(multiId, 1) == 0,
				"Actual AddItem also rejected 1x2 item in 2 disjoint 1x1 holes");

			// 5. Preserve MatchesVehicleItem / ResolveVehicleIdFunc mounted capsule drop auto-dismount (T55)
			if (Player.ResolveVehicleIdFunc == null || Player.ResolveVehicleIdFunc(48061) != 48044)
			{
				TrafficDatLoader.Load(Path.Combine(SrvDir, "Data", "TrafficSetting.txt"));
				Player.ResolveVehicleIdFunc = TrafficDatLoader.ResolveVehicleId;
			}
			p1.Inv.RemoveAll(true);
			PhxItemInfo capInfo = itemDat.GetItemByID(48061);
			if (capInfo == null) { capInfo = new PhxItemInfo(); capInfo.ItemID = 48061; }
			InvItem cap = new InvItem();
			cap.CopyFrom(capInfo);
			cap.Ammt = 1;
			Assert(p1.Inv.AddItem(cap, 1, false) == 1, "Placed vehicle capsule 48061 at slot 1");
			Assert(p1.MountVehicle(48044, true, 1), "Mounted vehicle 48044 from capsule 48061 at slot 1");
			p1.Inv.MoveItem(1, 25, 1);
			DrainOutgoingPackets(p1);
			p1.Inv.ProcessSocket(makeAc23Pkt(3, new byte[] { 25, 1, 1 }));
			List<byte[]> capDropPkts = DrainOutgoingPackets(p1);
			Assert(p1.ActiveVehicleId == 0 && p1.ActiveVehicleSlot == 0 && p1.Inv[25].ItemID == 0,
				"Dropping moved mounted capsule via AC 23,3 auto-dismounted via MatchesVehicleItem");
			Assert(capDropPkts.Exists(delegate(byte[] b) { return b != null && b.Length >= 11 && b[4] == 15 && b[5] == 11 && BitConverter.ToUInt32(b, 7) == c.Cid1; }),
				"Mounted capsule drop emitted AC 15,11 dismount packet");
		}
		finally
		{
			if (p1.ActiveVehicleId != 0)
			{
				p1.DismountVehicle(false, 0);
			}
			p1.Inv.RemoveAll(true);
			CleanupAll(cdb, c.Cid1);
		}
	}

	public static void T83_Account_CharacterDataBasePersistenceEdgeCases(Phase4Ctx c)
	{
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		uint cid2 = c.Cid2;
		CharacterDataBase cdb = c.Cdb;
		GameDataBase gdb = c.Gdb;
		PhxItemDat itemDat = c.ItemDat;
		Console.WriteLine("[Test 83] CharacterDataBase Submodules Edge Cases, Corrupt Data Tolerance & Full Round-Trip");

		try
		{
			// 1. Null and charID == 0 call safety across all CharacterDataBase persistence APIs
			Assert(!cdb.WritePlayer(0u, p1), "WritePlayer(0, p1) returned false");
			Assert(!cdb.WritePlayer(cid1, null), "WritePlayer(cid1, null) returned false");
			Assert(!cdb.WriteNewPlayer(0u, p1), "WriteNewPlayer(0, p1) returned false");
			Assert(cdb.GetCharacterData(0u) == null, "GetCharacterData(0) returned null");
			Player nullTarget = null;
			Assert(!cdb.GetCharacterData(0u, ref nullTarget), "GetCharacterData(0, ref null) returned false");
			Assert(!cdb.GetCharacterData(cid1, ref nullTarget), "GetCharacterData(cid1, ref null) returned false");

			Assert(!cdb.SavePets(0u, new List<PetData>()), "SavePets(0, ...) returned false");
			List<PetData> zeroPets = cdb.LoadPets(0u);
			Assert(zeroPets != null && zeroPets.Count == 0, "LoadPets(0) returned empty list");

			Assert(!cdb.SavePetStorage(0u, new PetData[CharacterDataBase.PetStorageMaxSlots]), "SavePetStorage(0, ...) returned false");
			PetData[] zeroPetStor = cdb.LoadPetStorage(0u);
			Assert(zeroPetStor != null && zeroPetStor.Length == CharacterDataBase.PetStorageMaxSlots, "LoadPetStorage(0) returned empty 10-slot array");

			Assert(!cdb.SaveSkill(0u, 11015, 3, 50u), "SaveSkill(0, ...) returned false");
			Assert(!cdb.SaveSkill(cid1, 0, 3, 50u), "SaveSkill(cid1, 0, ...) returned false");
			Assert(!cdb.DeleteCharacterSkills(0u), "DeleteCharacterSkills(0) returned false");
			Dictionary<ushort, byte> zeroSkills = cdb.LoadSkills(0u);
			Dictionary<ushort, uint> zeroSkillExps = cdb.LoadSkillExps(0u);
			Assert(zeroSkills != null && zeroSkills.Count == 0 && zeroSkillExps != null && zeroSkillExps.Count == 0,
				"LoadSkills(0) and LoadSkillExps(0) returned empty dictionaries");

			Assert(!cdb.SaveTent(0u, p1.Tent), "SaveTent(0, tent) returned false");
			Assert(!cdb.SaveTent(cid1, null), "SaveTent(cid1, null) returned false");

			cdb.SaveQuestFlag(0u, 13044, 1);
			cdb.SaveQuestFlag(cid1, 0, 1);
			cdb.SaveUnlock(0u, 12001, 1);
			cdb.SaveUnlock(cid1, 0, 1);
			cdb.UpdateRecordPoint(0u, 12001, 100, 100);
			cdb.UpdateBankGold(0u, 500u);
			gdb.LoadFinalData(null);
			Assert(true, "Void persistence helpers and LoadFinalData(null) handled zero/null safely");

			// 2. Bounds and duplicate-slot filtering on SavePets, SavePetStorage, and SaveTent
			List<PetData> mixedPets = new List<PetData>();
			mixedPets.Add(null);
			PetData badSlot0 = new PetData(); badSlot0.Slot = 0; badSlot0.NpcID = 14162; badSlot0.Name = "BadSlot0";
			PetData badSlot5 = new PetData(); badSlot5.Slot = 5; badSlot5.NpcID = 14162; badSlot5.Name = "BadSlot5";
			PetData badNpc0 = new PetData(); badNpc0.Slot = 2; badNpc0.NpcID = 0; badNpc0.Name = "BadNpc0";
			PetData okPet1 = new PetData(); okPet1.Slot = 1; okPet1.NpcID = 14162; okPet1.Name = "OkPet1"; okPet1.Level = 10;
			PetData dupPet1 = new PetData(); dupPet1.Slot = 1; dupPet1.NpcID = 14163; dupPet1.Name = "DupPet1";
			PetData okPet4 = new PetData(); okPet4.Slot = 4; okPet4.NpcID = 14163; okPet4.Name = "OkPet4"; okPet4.Level = 8;
			mixedPets.Add(badSlot0);
			mixedPets.Add(badSlot5);
			mixedPets.Add(badNpc0);
			mixedPets.Add(okPet1);
			mixedPets.Add(dupPet1);
			mixedPets.Add(okPet4);

			Assert(cdb.SavePets(cid1, mixedPets), "SavePets filtered invalid/duplicate slots without failing transaction");
			List<PetData> filteredPets = cdb.LoadPets(cid1);
			Assert(filteredPets != null && filteredPets.Count == 2
				&& filteredPets[0].Slot == 1 && filteredPets[0].NpcID == 14162
				&& filteredPets[1].Slot == 4 && filteredPets[1].NpcID == 14163,
				"LoadPets returned only unique in-range slots 1 and 4");

			PetData[] oversizedStor = new PetData[12];
			oversizedStor[0] = okPet1;
			oversizedStor[9] = okPet4;
			PetData extraStor = new PetData(); extraStor.Slot = 11; extraStor.NpcID = 14162; extraStor.Name = "Extra11";
			oversizedStor[10] = extraStor;
			Assert(cdb.SavePetStorage(cid1, oversizedStor), "SavePetStorage clamped array beyond 10 slots safely");
			PetData[] loadedStor = cdb.LoadPetStorage(cid1);
			Assert(loadedStor != null && loadedStor.Length == CharacterDataBase.PetStorageMaxSlots
				&& loadedStor[0] != null && loadedStor[0].NpcID == 14162
				&& loadedStor[9] != null && loadedStor[9].NpcID == 14163
				&& loadedStor[1] == null,
				"LoadPetStorage restored valid slots 1 and 10 cleanly");

			// Tent floor bounds (0..1): floor == 2 item must be ignored by SaveTent
			List<TentItem> tentBoundsItems = new List<TentItem>();
			TentItem ti1F = new TentItem(); ti1F.CopyFrom(new PhxItemInfo { ItemID = 38007 }); ti1F.index = 1; ti1F.tentX = 32; ti1F.tentY = 40; ti1F.tentZ = 1; ti1F.floor = 0;
			TentItem ti2F = new TentItem(); ti2F.CopyFrom(new PhxItemInfo { ItemID = 38058 }); ti2F.index = 2; ti2F.tentX = 34; ti2F.tentY = 40; ti2F.tentZ = 1; ti2F.floor = 1;
			TentItem tiBadFloor = new TentItem(); tiBadFloor.CopyFrom(new PhxItemInfo { ItemID = 39019 }); tiBadFloor.index = 3; tiBadFloor.tentX = 36; tiBadFloor.tentY = 40; tiBadFloor.tentZ = 1; tiBadFloor.floor = 2;
			tentBoundsItems.Add(ti1F);
			tentBoundsItems.Add(ti2F);
			tentBoundsItems.Add(tiBadFloor);
			p1.Tent.Enlarged = true;
			p1.Tent.LoadItems(tentBoundsItems);
			Assert(cdb.SaveTent(cid1, p1.Tent), "SaveTent persisted tent with valid 1F/2F items and ignored floor=2");
			DataTable badFloorDt = cdb.GetDataTable("SELECT itemID, floor FROM chartentitems WHERE charID = @cid;",
				new RCLibrary.Core.DbParam("@cid", cid1));
			Assert(badFloorDt != null && badFloorDt.Rows.Count == 2,
				"chartentitems stored only 2 in-range floor items (floor=2 skipped)");

			// 3. Corrupt serialized tokens and out-of-range DB rows fault tolerance
			cdb.ExecuteNonQuery(
				"UPDATE charpets SET equips = @eq, skills = @sk WHERE charID = @cid AND slot = 1;",
				new RCLibrary.Core.DbParam("@eq", "badtoken,9:99999:x,1:10002:7,abc:def"),
				new RCLibrary.Core.DbParam("@sk", "bad,9:11015:3:10,0:11015:5:120,1:notnum:2:0"),
				new RCLibrary.Core.DbParam("@cid", cid1));
			cdb.ExecuteNonQuery(
				"INSERT INTO charpets (charID, slot, npcID, name, level) VALUES(@cid, 99, 14162, 'OutOfBoundsSlot', 5);",
				new RCLibrary.Core.DbParam("@cid", cid1));
			List<PetData> corruptLoadedPets = cdb.LoadPets(cid1);
			Assert(corruptLoadedPets != null && corruptLoadedPets.Count == 2,
				"LoadPets skipped out-of-range slot 99 without aborting valid pets");
			PetData cPet1 = corruptLoadedPets[0];
			Assert(cPet1.Slot == 1 && cPet1.EquipIds[0] == 10002 && cPet1.EquipDamages[0] == 7
				&& cPet1.SkillIDs[0] == 11015 && cPet1.SkillLvs[0] == 5 && cPet1.SkillExps[0] == 120u,
				"LoadPets preserved valid equip/skill tokens despite adjacent corrupt tokens");

			cdb.ExecuteNonQuery(
				"UPDATE charpetstorage SET equips = @eq, skills = @sk WHERE charID = @cid AND slot = 1;",
				new RCLibrary.Core.DbParam("@eq", "corrupt,2:10002:9,7:10002:1"),
				new RCLibrary.Core.DbParam("@sk", "corrupt,2:11042:4:88,5:11042:1:0"),
				new RCLibrary.Core.DbParam("@cid", cid1));
			cdb.ExecuteNonQuery(
				"INSERT INTO charpetstorage (charID, slot, npcID, name, level) VALUES(@cid, 15, 14162, 'BadStorSlot', 3);",
				new RCLibrary.Core.DbParam("@cid", cid1));
			PetData[] corruptStor = cdb.LoadPetStorage(cid1);
			Assert(corruptStor != null && corruptStor[0] != null
				&& corruptStor[0].EquipIds[1] == 10002 && corruptStor[0].EquipDamages[1] == 9
				&& corruptStor[0].SkillIDs[2] == 11042 && corruptStor[0].SkillLvs[2] == 4 && corruptStor[0].SkillExps[2] == 88u,
				"LoadPetStorage tolerated corrupt equips/skills tokens and skipped slot 15");

			// 4. Full WritePlayer -> GetCharacterData + LoadFinalData round-trip (BankGold, Bag, Storage, Equip, Pets, Skills, Quest/Unlocks, Friends, Tent)
			CleanupAll(cdb, cid1);
			cdb.SavePetStorage(cid1, null);

			p1.Inv.RemoveAll(true);
			p1.Storage.RemoveAll(true);
			p1.SetGold(12345);
			p1.BankGold = 654321u;
			p1.SetRecordPoint(12062, 310, 420);
			p1.Potential = 7;
			p1.SkillPoints = 25;
			p1.TotalExp = 123456L;

			PhxItemInfo appleInfo = itemDat.GetItemByID(41001);
			PhxItemInfo eqInfo = itemDat.GetItemByID(10002);
			Assert(appleInfo != null && appleInfo.ItemID == 41001 && eqInfo != null && eqInfo.ItemID == 10002,
				"Item.dat has items 41001 and 10002");

			InvItem bagApples = new InvItem();
			bagApples.CopyFrom(appleInfo);
			bagApples.Ammt = 12;
			Assert(p1.Inv.AddItem(bagApples, 1, false) == 12, "Placed 41001 x12 in bag slot 1");

			InvItem bagEq = new InvItem();
			bagEq.CopyFrom(eqInfo);
			bagEq.Ammt = 1;
			bagEq.Damage = 5;
			bagEq.Forge = 4;
			bagEq.BombID = 2;
			bagEq.SocketID = 61044;
			bagEq.SewID = 22166;
			Assert(p1.Inv.AddItem(bagEq, 2, false) == 1, "Placed forged equip 10002 in bag slot 2");

			InvItem storApples = new InvItem();
			storApples.CopyFrom(appleInfo);
			storApples.Ammt = 25;
			p1.Storage[3].CopyFrom(storApples);

			byte wearSlot = (byte)bagEq.Wear_At;
			if (wearSlot >= 1 && wearSlot <= 6)
			{
				p1[wearSlot].CopyFrom(eqInfo);
				p1[wearSlot].Ammt = 1;
				p1[wearSlot].Forge = 3;
			}

			PetData rtPet = new PetData();
			rtPet.Slot = 1;
			rtPet.NpcID = 14162;
			rtPet.Name = "T83Pet";
			rtPet.Level = 12;
			rtPet.Amity = 88;
			rtPet.Reborn = true;
			rtPet.Job = 3;
			rtPet.IsActive = true;
			rtPet.EquipIds[0] = 10002;
			rtPet.EquipDamages[0] = 4;
			rtPet.SkillIDs = new ushort[] { 11015, 0, 0 };
			rtPet.SkillLvs = new byte[] { 6, 1, 1 };
			rtPet.SkillExps = new uint[] { 333u, 0u, 0u };
			p1.LoadPets(new PetData[] { rtPet });

			Dictionary<ushort, byte> rtSkills = new Dictionary<ushort, byte>();
			rtSkills[11015] = 5;
			Dictionary<ushort, uint> rtSkillExps = new Dictionary<ushort, uint>();
			rtSkillExps[11015] = 200u;
			p1.LoadSkills(rtSkills);
			p1.LoadSkillExps(rtSkillExps);
			p1.SetQuestFlag(13044, 2);
			p1.AddUnlock(12001, 7);
			p1.AddFriend(cid2);

			p1.Tent.Locked = true;
			p1.Tent.Enlarged = true;
			p1.Tent.FloorColor = 39063;
			p1.Tent.WallColor = 39065;
			List<TentItem> rtTentItems = new List<TentItem>();
			rtTentItems.Add(ti1F);
			rtTentItems.Add(ti2F);
			p1.Tent.LoadItems(rtTentItems);

			Assert(cdb.WriteNewPlayer(cid1, p1), "WriteNewPlayer created base rows for T83 round-trip");
			Assert(cdb.WritePlayer(cid1, p1, true), "WritePlayer persisted full character snapshot");

			// Inject corrupt non-fatal rows into stats, inventory, and Friends before reload
			cdb.ExecuteNonQuery(
				"INSERT INTO stats (statIdx, charID, statID, StatusUp, potential) VALUES(0, @cid, 999, 123, 0);",
				new RCLibrary.Core.DbParam("@cid", cid1));
			cdb.ExecuteNonQuery(
				"INSERT INTO inventory (invIdx, charID, storID, itemID, dmg, qty, pos, socketID, bombID, sewID, forge) VALUES(99, @cid, 0, 41001, 0, 1, 99, 0, 0, 0, 0);",
				new RCLibrary.Core.DbParam("@cid", cid1));
			cdb.ExecuteNonQuery(
				"INSERT INTO inventory (invIdx, charID, storID, itemID, dmg, qty, pos, socketID, bombID, sewID, forge) VALUES(9, @cid, 1, 10002, 0, 1, 9, 0, 0, 0, 0);",
				new RCLibrary.Core.DbParam("@cid", cid1));
			cdb.ExecuteNonQuery(
				"UPDATE charactersextdata SET Friends = @fr WHERE charID = @cid;",
				new RCLibrary.Core.DbParam("@fr", "bad_id,0," + cid2 + ",xyz"),
				new RCLibrary.Core.DbParam("@cid", cid1));

			Player pReload = CreateTestPlayer(cid1, "T83Reload", itemDat);
			Assert(cdb.GetCharacterData(cid1, ref pReload), "GetCharacterData succeeded despite corrupt stats/equip rows");
			gdb.LoadFinalData(pReload);

			Assert(pReload.Gold == 12345u && pReload.BankGold == 654321u,
				"Round-trip restored Gold=12345 and BankGold=654321");
			Assert(pReload.RecordMap != null && pReload.RecordMap.DstMap == 12062 && pReload.RecordMap.DstX_Axis == 310 && pReload.RecordMap.DstY_Axis == 420,
				"Round-trip restored RecordPoint (12062, 310, 420)");
			Assert(pReload.Potential == 7 && pReload.SkillPoints == 25 && pReload.TotalExp == 123456L,
				"Round-trip restored Potential=7, SkillPoints=25, TotalExp=123456");
			Assert(pReload.Inv[1].ItemID == 41001 && pReload.Inv[1].Ammt == 12,
				"Round-trip restored bag slot 1 (41001 x12)");
			Assert(pReload.Inv[2].ItemID == 10002 && pReload.Inv[2].Damage == 5 && pReload.Inv[2].Forge == 4
				&& pReload.Inv[2].BombID == 2 && pReload.Inv[2].SocketID == 61044 && pReload.Inv[2].SewID == 22166,
				"Round-trip restored bag slot 2 equip metadata");
			Assert(pReload.Storage[3].ItemID == 41001 && pReload.Storage[3].Ammt == 25,
				"Round-trip restored storage slot 3 (41001 x25)");
			if (wearSlot >= 1 && wearSlot <= 6)
			{
				Assert(pReload[wearSlot].ItemID == 10002 && pReload[wearSlot].Forge == 3,
					"Round-trip restored worn equipment slot " + wearSlot + " with Forge=3");
			}

			PetData relPet = pReload.GetPet(1);
			Assert(relPet != null && relPet.NpcID == 14162 && relPet.Name == "T83Pet" && relPet.Level == 12
				&& relPet.Amity == 88 && relPet.Reborn && relPet.Job == 3
				&& relPet.EquipIds[0] == 10002 && relPet.EquipDamages[0] == 4
				&& relPet.SkillIDs[0] == 11015 && relPet.SkillLvs[0] == 6 && relPet.SkillExps[0] == 333u,
				"Round-trip restored full pet stats, equips, and skills");

			Assert(pReload.GetSkillLevel(11015) == 5 && pReload.GetSkillExp(11015) == 200u,
				"Round-trip restored player skill 11015 (lv=5, exp=200)");
			Assert(pReload.GetQuestFlag(13044) == 2 && pReload.HasUnlock(12001, 7),
				"Round-trip restored quest flag 13044=2 and unlock (12001,7)");
			Assert(pReload.HasFriend(cid2), "Round-trip restored valid friend despite corrupt Friends tokens");
			Assert(pReload.Tent.Locked && pReload.Tent.Enlarged && pReload.Tent.FloorColor == 39063 && pReload.Tent.WallColor == 39065
				&& pReload.Tent.HasItemOnFloor(38007, 0) && pReload.Tent.HasItemOnFloor(38058, 1),
				"Round-trip restored Tent flags, colors, and 1F/2F furniture");
		}
		finally
		{
			p1.Inv.RemoveAll(true);
			p1.Storage.RemoveAll(true);
			cdb.SavePetStorage(cid1, null);
			CleanupAll(cdb, cid1);
		}
	}

	public static void T85_Account_AC79PlayerRebornAndJobChange(Phase4Ctx c)
	{
		Player p1 = c.P1;
		Player p2 = c.P2;
		CharacterDataBase cdb = c.Cdb;
		PhxItemDat itemDat = c.ItemDat;
		Console.WriteLine("[Test 85] AC79 (0x4f) Player Reborn Job Selection, Mirror Job Change & MariaDB Round-Trip");

		// 1. Verify reflection auto-registration contract with AC.GetAction
		Type t79 = typeof(AC79);
		Assert(t79.IsClass && !t79.IsAbstract && t79.IsPublic && t79.IsSubclassOf(typeof(AC)) && t79.Assembly == typeof(AC29).Assembly,
			"AC79 satisfies AC.GetAction reflection discovery contract");
		AC79 ac79 = new AC79();
		Assert(ac79.ID == 79, "AC79.ID == 79");

		Func<byte, byte[], RecievePacket> makeAc79Pkt = delegate(byte subCode, byte[] payload)
		{
			int dataLen = (payload != null) ? payload.Length : 0;
			ushort bodyLen = (ushort)(2 + dataLen);
			byte[] raw = new byte[4 + bodyLen];
			raw[0] = 244;
			raw[1] = 68;
			raw[2] = (byte)(bodyLen & 0xFF);
			raw[3] = (byte)(bodyLen >> 8);
			raw[4] = 79;
			raw[5] = subCode;
			for (int i = 0; i < dataLen; i++)
			{
				raw[6 + i] = payload[i];
			}
			RecievePacket rp = new RecievePacket(raw);
			rp.Unpack8();
			return rp;
		};

		Func<List<byte[]>, byte, byte, bool> hasAcSub = delegate(List<byte[]> pkts, byte ac, byte sub)
		{
			return pkts.Exists(delegate(byte[] b)
			{
				return b != null && b.Length >= 6 && b[4] == ac && b[5] == sub;
			});
		};

		Func<List<byte[]>, bool> hasUnlock208 = delegate(List<byte[]> pkts)
		{
			return hasAcSub(pkts, 20, 8);
		};

		Action<uint, Player> prevDirty = Player.OnPlayerDirty;
		int dirtyCount = 0;
		Player.OnPlayerDirty = delegate(uint cid, Player pl)
		{
			dirtyCount++;
			if (prevDirty != null)
			{
				prevDirty(cid, pl);
			}
		};

		try
		{
			p1.Inv.RemoveAll(true);
			p1.Reborn = false;
			p1.Job = RebornJob.none;
			p1.TotalExp = 50000L;

			// 2. SendJobChangeOpen (79,1 + 20,8) & SendJobChangeFail (79,2,code) + null safety
			AC79.SendJobChangeOpen(null);
			AC79.SendJobChangeFail(null, 1);

			DrainOutgoingPackets(p1);
			AC79.SendJobChangeOpen(p1);
			List<byte[]> openPkts = DrainOutgoingPackets(p1);
			Assert(hasAcSub(openPkts, 79, 1) && hasUnlock208(openPkts),
				"SendJobChangeOpen emitted S->C 79,1 and 20,8");

			DrainOutgoingPackets(p1);
			AC79.SendJobChangeFail(p1, 1);
			List<byte[]> failPkts = DrainOutgoingPackets(p1);
			bool sawFail1 = failPkts.Exists(delegate(byte[] b)
			{
				return b != null && b.Length >= 7 && b[4] == 79 && b[5] == 2 && b[6] == 1;
			});
			Assert(sawFail1, "SendJobChangeFail(p1, 1) emitted S->C 79,2,1");

			// 3. Null and truncated packets safety
			ac79.ProcessPkt(null, null);
			ac79.ProcessPkt(p1, null);
			ac79.ProcessPkt(p1, new RecievePacket((byte[])null));

			DrainOutgoingPackets(p1);
			RecievePacket truncHdr = new RecievePacket(new byte[] { 244, 68, 1, 0, 79 });
			truncHdr.Unpack8();
			ac79.ProcessPkt(p1, truncHdr);
			Assert(hasUnlock208(DrainOutgoingPackets(p1)) && !p1.Reborn,
				"Truncated AC79 header emitted 20,8 without mutating state");

			DrainOutgoingPackets(p1);
			ac79.ProcessPkt(p1, makeAc79Pkt(1, new byte[0]));
			Assert(hasUnlock208(DrainOutgoingPackets(p1)) && !p1.Reborn,
				"Truncated AC79 sub=1 emitted 20,8 without mutating state");

			DrainOutgoingPackets(p1);
			ac79.ProcessPkt(p1, makeAc79Pkt(2, new byte[] { 2, 5 }));
			Assert(hasUnlock208(DrainOutgoingPackets(p1)) && !p1.Reborn,
				"Truncated AC79 sub=2 (<3B payload) emitted 20,8 without mutating state");

			DrainOutgoingPackets(p1);
			ac79.ProcessPkt(p1, makeAc79Pkt(99, new byte[] { 1 }));
			Assert(hasUnlock208(DrainOutgoingPackets(p1)) && !p1.Reborn,
				"Unknown AC79 subcode emitted 20,8 without mutating state");

			// 4. Battle and Trade guards block AC79
			p1.MyBattle = new Game.Battle.BattleScene(BattleRole.Defending, null);
			DrainOutgoingPackets(p1);
			ac79.ProcessPkt(p1, makeAc79Pkt(1, new byte[] { (byte)RebornJob.Killer }));
			Assert(hasUnlock208(DrainOutgoingPackets(p1)) && !p1.Reborn && p1.Job == RebornJob.none,
				"MyBattle != null blocked AC79 sub=1 and emitted 20,8");
			p1.MyBattle = null;

			NpcInfo guardMob = new NpcInfo();
			guardMob.NpcID = 14162;
			guardMob.Name = "T85GuardMob";
			guardMob.Level = 1;
			guardMob.HP = 100;
			guardMob.SP = 10;
			guardMob.STR = 1;
			guardMob.CON = 1;
			guardMob.AGI = 1;
			List<NpcInfo> mobList = new List<NpcInfo>();
			mobList.Add(guardMob);
			Assert(BattleManager.StartWildBattle(p1, mobList, 140), "Started wild battle for AC79 battle guard");
			DrainOutgoingPackets(p1);
			ac79.ProcessPkt(p1, makeAc79Pkt(1, new byte[] { (byte)RebornJob.Killer }));
			Assert(hasUnlock208(DrainOutgoingPackets(p1)) && !p1.Reborn && p1.Job == RebornJob.none,
				"BattleManager.IsInBattle blocked AC79 sub=1 and emitted 20,8");
			BattleManager.ForceClear(c.Cid1);
			Assert(!BattleManager.IsInBattle(c.Cid1), "Cleared battle state");

			string tradeMsg;
			Assert(TradeManager.RequestTrade(p1, p2, out tradeMsg) && TradeManager.IsInTrade(c.Cid1),
				"Started trade for AC79 trade guard");
			DrainOutgoingPackets(p1);
			ac79.ProcessPkt(p1, makeAc79Pkt(1, new byte[] { (byte)RebornJob.Killer }));
			Assert(hasUnlock208(DrainOutgoingPackets(p1)) && !p1.Reborn && p1.Job == RebornJob.none,
				"TradeManager.IsInTrade blocked AC79 sub=1 and emitted 20,8");
			TradeManager.CancelTrade(p1);
			Assert(!TradeManager.IsInTrade(c.Cid1), "Cleared trade state");

			// 5. Invalid jobId (0, 7/NissRB, 99) rejected on sub=1
			byte[] badJobs = new byte[] { 0, 7, 99 };
			for (int i = 0; i < badJobs.Length; i++)
			{
				DrainOutgoingPackets(p1);
				ac79.ProcessPkt(p1, makeAc79Pkt(1, new byte[] { badJobs[i] }));
				Assert(hasUnlock208(DrainOutgoingPackets(p1)) && !p1.Reborn && p1.Job == RebornJob.none,
					"Invalid jobId=" + badJobs[i] + " rejected on AC79 sub=1");
			}

			// Prepare mirror item in slot 5 (qty=2) to also verify sub=2 before reborn does not consume it
			PhxItemInfo mirrorInfo = itemDat.GetItemByID(41001);
			if (mirrorInfo == null)
			{
				mirrorInfo = new PhxItemInfo();
				mirrorInfo.ItemID = 41001;
			}
			InvItem mirrorItem = new InvItem();
			mirrorItem.CopyFrom(mirrorInfo);
			mirrorItem.Ammt = 2;
			Assert(p1.Inv.AddItem(mirrorItem, 5, false) == 2, "Placed mirror item (qty=2) in bag slot 5");

			DrainOutgoingPackets(p1);
			ac79.ProcessPkt(p1, makeAc79Pkt(2, new byte[] { (byte)RebornJob.Warrior, 5, 0 }));
			Assert(hasUnlock208(DrainOutgoingPackets(p1)) && !p1.Reborn && p1.Inv[5].Ammt == 2,
				"AC79 sub=2 before reborn rejected without consuming mirror item");

			// 6. C->S 79,1 initial reborn to Killer + persistence + reject second reborn
			Assert(cdb.WriteNewPlayer(c.Cid1, p1), "WriteNewPlayer created base characters row for T85");
			ushort spBefore = p1.SkillPoints;
			int dirtyBeforeReborn = dirtyCount;
			DrainOutgoingPackets(p1);
			ac79.ProcessPkt(p1, makeAc79Pkt(1, new byte[] { (byte)RebornJob.Killer }));
			List<byte[]> rebornPkts = DrainOutgoingPackets(p1);
			Assert(p1.Reborn && p1.Job == RebornJob.Killer, "AC79 sub=1 performed reborn to Killer");
			Assert(p1.SkillPoints == spBefore + 50, "AC79 sub=1 granted +50 SkillPoints");
			Assert(p1.TotalExp == 0L && p1.CurExp == 0, "AC79 sub=1 reset TotalExp/CurExp to 0");
			Assert(dirtyCount > dirtyBeforeReborn, "AC79 sub=1 triggered OnPlayerDirty persistence");
			int idx53 = rebornPkts.FindIndex(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 5 && b[5] == 3; });
			int idx81 = rebornPkts.FindIndex(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 8 && b[5] == 1; });
			Assert(idx53 >= 0 && idx81 > idx53 && hasAcSub(rebornPkts, 2, 2) && hasUnlock208(rebornPkts),
				"AC79 sub=1 emitted 5,3 before 8,1 + chat notice + 20,8");

			// Reject duplicate sub=1 reborn
			ushort spAfterReborn = p1.SkillPoints;
			DrainOutgoingPackets(p1);
			ac79.ProcessPkt(p1, makeAc79Pkt(1, new byte[] { (byte)RebornJob.Warrior }));
			Assert(hasUnlock208(DrainOutgoingPackets(p1)) && p1.Job == RebornJob.Killer && p1.SkillPoints == spAfterReborn,
				"Second AC79 sub=1 rejected without changing job or SkillPoints");

			// 7. C->S 79,2 mirror job change validation & success (Killer -> Warrior)
			DrainOutgoingPackets(p1);
			ac79.ProcessPkt(p1, makeAc79Pkt(2, new byte[] { (byte)RebornJob.Killer, 5, 0 }));
			Assert(hasUnlock208(DrainOutgoingPackets(p1)) && p1.Job == RebornJob.Killer && p1.Inv[5].Ammt == 2,
				"AC79 sub=2 same job rejected without consuming mirror");

			DrainOutgoingPackets(p1);
			ac79.ProcessPkt(p1, makeAc79Pkt(2, new byte[] { 99, 5, 0 }));
			Assert(hasUnlock208(DrainOutgoingPackets(p1)) && p1.Job == RebornJob.Killer && p1.Inv[5].Ammt == 2,
				"AC79 sub=2 invalid jobId=99 rejected without consuming mirror");

			DrainOutgoingPackets(p1);
			ac79.ProcessPkt(p1, makeAc79Pkt(2, new byte[] { (byte)RebornJob.Warrior, 10, 0 }));
			Assert(hasUnlock208(DrainOutgoingPackets(p1)) && p1.Job == RebornJob.Killer && p1.Inv[5].Ammt == 2,
				"AC79 sub=2 empty mirrorSlot=10 rejected");

			DrainOutgoingPackets(p1);
			ac79.ProcessPkt(p1, makeAc79Pkt(2, new byte[] { (byte)RebornJob.Warrior, 0, 0 }));
			Assert(hasUnlock208(DrainOutgoingPackets(p1)) && p1.Job == RebornJob.Killer,
				"AC79 sub=2 out-of-range mirrorSlot=0 rejected");

			int dirtyBeforeMirror = dirtyCount;
			DrainOutgoingPackets(p1);
			ac79.ProcessPkt(p1, makeAc79Pkt(2, new byte[] { (byte)RebornJob.Warrior, 5, 0 }));
			List<byte[]> mirrorPkts = DrainOutgoingPackets(p1);
			Assert(p1.Reborn && p1.Job == RebornJob.Warrior, "AC79 sub=2 changed job to Warrior");
			Assert(p1.Inv[5].ItemID == 41001 && p1.Inv[5].Ammt == 1, "AC79 sub=2 consumed 1 item from mirrorSlot=5");
			Assert(dirtyCount > dirtyBeforeMirror, "AC79 sub=2 triggered OnPlayerDirty persistence");
			int mIdx53 = mirrorPkts.FindIndex(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 5 && b[5] == 3; });
			int mIdx81 = mirrorPkts.FindIndex(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 8 && b[5] == 1; });
			Assert(hasAcSub(mirrorPkts, 23, 9) && mIdx53 >= 0 && mIdx81 > mIdx53 && hasAcSub(mirrorPkts, 2, 2) && hasUnlock208(mirrorPkts),
				"AC79 sub=2 emitted 23,9 + 5,3 before 8,1 + chat notice + 20,8");

			// Battle guard also blocks sub=2 without consuming remaining mirror item
			p1.MyBattle = new Game.Battle.BattleScene(BattleRole.Defending, null);
			DrainOutgoingPackets(p1);
			ac79.ProcessPkt(p1, makeAc79Pkt(2, new byte[] { (byte)RebornJob.Knight, 5, 0 }));
			Assert(hasUnlock208(DrainOutgoingPackets(p1)) && p1.Job == RebornJob.Warrior && p1.Inv[5].Ammt == 1,
				"MyBattle != null blocked AC79 sub=2 without consuming mirror or changing job");
			p1.MyBattle = null;

			// 8. MariaDB persistence round-trip verification
			DataTable dt = cdb.GetDataTable("SELECT rebirth, job FROM characters WHERE charID = " + c.Cid1 + ";");
			Assert(dt != null && dt.Rows.Count == 1
				&& Convert.ToInt32(dt.Rows[0]["rebirth"]) == 1
				&& Convert.ToInt32(dt.Rows[0]["job"]) == (int)RebornJob.Warrior,
				"MariaDB characters row persisted rebirth=1 and job=Warrior");

			Player pReload = CreateTestPlayer(c.Cid1, "T85Reload", itemDat);
			Assert(cdb.GetCharacterData(c.Cid1, ref pReload), "GetCharacterData reloaded T85 character");
			Assert(pReload.Reborn && pReload.Job == RebornJob.Warrior,
				"MariaDB round-trip restored Reborn=true and Job=Warrior");
		}
		finally
		{
			Player.OnPlayerDirty = prevDirty;
			p1.MyBattle = null;
			BattleManager.ForceClear(c.Cid1);
			TradeManager.CancelTrade(p1);
			p1.Inv.RemoveAll(true);
			CleanupAll(cdb, c.Cid1);
		}
	}

	public static void T184_Account_Batch4_DbSchemaCapsAndCleanupSafety(Phase4Ctx c)
	{
		Console.WriteLine("[Test 184] Batch 4 DB Schema Caps (E-01/E-02/E-03), Tent Reset (E-04), DeleteCharacter (E-07) & Eviction Safety (E-08)");
		CharacterDataBase cdb = c.Cdb;
		PhxItemDat itemDat = c.ItemDat;
		Player p1 = c.P1;
		Player p2 = c.P2;
		uint testCid = 998184u;

		object prevCdb = null;
		Type globalType = typeof(AC63).Assembly.GetType("System.cGlobal");
		FieldInfo fiCdb = (globalType != null) ? globalType.GetField("gCharacterDataBase", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic) : null;
		if (fiCdb != null)
		{
			prevCdb = fiCdb.GetValue(null);
			fiCdb.SetValue(null, cdb);
		}

		try
		{
			CleanupAll(cdb, testCid);
			cdb.VerifySetup();

			// 1. [E-01] Reborn Lv.192+ TotalExp (3,491,147,439 > Int32.MaxValue) round-trip via stats.StatusUp BIGINT
			Player pHigh = CreateTestPlayer(testCid, "T184BigExp", itemDat);
			pHigh.Reborn = true;
			pHigh.Job = RebornJob.Warrior;
			pHigh.TotalExp = 3491147439L;
			Assert(cdb.WriteNewPlayer(testCid, pHigh), "T184 WriteNewPlayer created base row");
			Assert(cdb.WritePlayer(testCid, pHigh, true), "T184 WritePlayer persisted TotalExp=3491147439L without INT overflow");
			Player pReload = CreateTestPlayer(testCid, "T184Reload", itemDat);
			Assert(cdb.GetCharacterData(testCid, ref pReload), "T184 GetCharacterData reloaded high-exp character");
			Assert(pReload.TotalExp == 3491147439L, "T184 [E-01] stats.StatusUp BIGINT preserved TotalExp=3491147439L (got " + pReload.TotalExp + ")");

			// 2. [E-02] chartentitems.slotIdx = 130 & parentSlot = 128 round-trip (SMALLINT)
			TentItem ti = new TentItem();
			ti.CopyFrom(new PhxItemInfo { ItemID = 39022 });
			ti.index = 130;
			ti.tentX = 120;
			ti.tentY = 240;
			ti.tentZ = 10;
			ti.rotate = 1;
			ti.floor = 0;
			ti.parentSlot = 128;
			ti.Damage = 5;
			List<TentItem> items = new List<TentItem>();
			items.Add(ti);
			pHigh.Tent.Locked = true;
			pHigh.Tent.Enlarged = true;
			pHigh.Tent.FloorColor = 39070;
			pHigh.Tent.LoadItems(items);
			Dictionary<byte, Dictionary<byte, InvItem>> cabMap = new Dictionary<byte, Dictionary<byte, InvItem>>();
			Dictionary<byte, InvItem> cabSlots = new Dictionary<byte, InvItem>();
			InvItem cabItem = new InvItem();
			cabItem.CopyFrom(new PhxItemInfo { ItemID = 31001 });
			cabItem.Ammt = 3;
			cabSlots[1] = cabItem;
			cabMap[130] = cabSlots;
			pHigh.Tent.LoadCabinetItems(cabMap);
			Assert(cdb.SaveTent(testCid, pHigh.Tent), "T184 [E-02] SaveTent persisted slotIdx=130 & parentSlot=128 without TINYINT overflow");

			Tent reloadedTent = new Tent(pReload);
			Assert(cdb.LoadTent(testCid, reloadedTent), "T184 LoadTent reloaded tent");
			List<TentItem> loadedItems = reloadedTent.GetItemsSnapshot();
			Assert(loadedItems.Count == 1 && loadedItems[0].index == 130 && loadedItems[0].parentSlot == 128,
				"T184 [E-02] chartentitems round-trip preserved slotIdx=130 & parentSlot=128");

			// 3. [E-03] 6 fully forged/bombed/socketed/sewn pet equips (> 128 chars) in charpets & charpetstorage
			PetData fullPet = new PetData();
			fullPet.Slot = 1;
			fullPet.NpcID = 14162;
			fullPet.Name = "T184Pet";
			fullPet.Level = 50;
			fullPet.EnsureArrays();
			for (int eq = 0; eq < 6; eq++)
			{
				fullPet.EquipIds[eq] = (ushort)(22160 + eq);
				fullPet.EquipDamages[eq] = (byte)(10 + eq);
				fullPet.EquipForges[eq] = (byte)(12 + eq);
				fullPet.EquipBombIds[eq] = (byte)(1 + eq);
				fullPet.EquipSockets[eq] = (ushort)(61040 + eq);
				fullPet.EquipSewIds[eq] = (ushort)(22990 + eq);
			}
			string serEq = fullPet.SerializeEquips();
			Assert(serEq.Length > 128, "T184 [E-03] serialized 6 full pet equips exceeds legacy VARCHAR(128) (len=" + serEq.Length + ")");
			List<PetData> petList = new List<PetData>();
			petList.Add(fullPet);
			Assert(cdb.SavePets(testCid, petList), "T184 [E-03] SavePets persisted >128 char equips");
			List<PetData> loadedPets = cdb.LoadPets(testCid);
			Assert(loadedPets != null && loadedPets.Count == 1
				&& loadedPets[0].EquipIds[5] == 22165
				&& loadedPets[0].EquipForges[5] == 17
				&& loadedPets[0].EquipBombIds[5] == 6
				&& loadedPets[0].EquipSockets[5] == 61045
				&& loadedPets[0].EquipSewIds[5] == 22995,
				"T184 [E-03] charpets.equips VARCHAR(512) preserved all 6 slots without truncation");

			PetData[] storArr = new PetData[CharacterDataBase.PetStorageMaxSlots];
			storArr[0] = fullPet;
			Assert(cdb.SavePetStorage(testCid, storArr), "T184 [E-03] SavePetStorage persisted >128 char equips");
			PetData[] loadedStor = cdb.LoadPetStorage(testCid);
			Assert(loadedStor != null && loadedStor[0] != null && loadedStor[0].EquipSewIds[5] == 22995,
				"T184 [E-03] charpetstorage.equips VARCHAR(512) preserved all 6 slots without truncation");

			// 4. [E-04] Tent.ResetToDefaults() prevents cross-character pollution
			reloadedTent.ResetToDefaults();
			Assert(!reloadedTent.Locked && !reloadedTent.Enlarged && reloadedTent.FloorColor == 39062
				&& reloadedTent.GetItemsSnapshot().Count == 0 && reloadedTent.GetCabinetSnapshot().Count == 0,
				"T184 [E-04] Tent.ResetToDefaults() reset flags, colors, items, and cabinets");

			// 5. [E-07] DeleteCharacter cleans chartentstorage and charpetstorage
			cdb.DeleteCharacter(testCid);
			DataTable dtTentStor = cdb.GetDataTable("SELECT * FROM chartentstorage WHERE charID = " + testCid + ";");
			DataTable dtPetStor = cdb.GetDataTable("SELECT * FROM charpetstorage WHERE charID = " + testCid + ";");
			Assert((dtTentStor == null || dtTentStor.Rows.Count == 0) && (dtPetStor == null || dtPetStor.Rows.Count == 0),
				"T184 [E-07] DeleteCharacter removed chartentstorage and charpetstorage rows");

			// 6. [E-08] CleanupDisconnectedPlayer on evicted old instance does NOT kill new online instance or broadcast offline
			Player oldSess = CreateTestPlayer(testCid, "T184Old", itemDat);
			Player newSess = CreateTestPlayer(testCid, "T184New", itemDat);
			cdb.OnCharacterJoin(newSess);
			p2.AddFriend(testCid);
			DrainOutgoingPackets(p2);
			AC31.GetStorageSnapshot(testCid);

			WorldServer.CleanupDisconnectedPlayer(oldSess);
			Assert(object.ReferenceEquals(cdb.GetOnlinePlayer(testCid), newSess),
				"T184 [E-08] CleanupDisconnectedPlayer(oldSess) preserved newSess in Characters_Online");
			List<byte[]> p2Pkts = DrainOutgoingPackets(p2);
			bool sawSpuriousOffline = p2Pkts.Exists(delegate(byte[] b)
			{
				return b != null && b.Length >= 11 && b[4] == 14 && b[5] == 8
					&& BitConverter.ToUInt32(b, 6) == testCid && b[10] == 0;
			});
			Assert(!sawSpuriousOffline, "T184 [E-08] CleanupDisconnectedPlayer(oldSess) did NOT broadcast offline AC 14,8 to friend");
			cdb.OnCharacterLeave(newSess);
			AC31.CleanupPlayer(testCid);
			p2.RemoveFriend(testCid);
		}
		finally
		{
			if (fiCdb != null) fiCdb.SetValue(null, prevCdb);
			CleanupAll(cdb, testCid);
		}
	}
}

