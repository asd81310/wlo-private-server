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
			dirtyCalled = false;
			DrainOutgoingPackets(p1);
			ac29.ProcessPkt(p1, makeBankPkt(1, 100u));
			List<byte[]> depOvfPkts = DrainOutgoingPackets(p1);
			Assert(p1.Gold == 1000u && p1.BankGold == uint.MaxValue - 10u && !dirtyCalled,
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
}
