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
}
