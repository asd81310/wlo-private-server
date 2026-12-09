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
using Server;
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

}
