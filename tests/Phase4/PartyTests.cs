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
// Domain: Party (tests run in original order; use dev.ps1 -TestFilter Party)
static partial class Phase4Tests
{
	// Original [Test 1] (migrated from TestPhase4.cs)
	public static void T01_Party_1(Phase4Ctx c)
	{
		Player p1 = c.P1, p2 = c.P2; uint cid1 = c.Cid1, cid2 = c.Cid2;
		CharacterDataBase cdb = c.Cdb; GameDataBase gdb = c.Gdb; PhxItemDat itemDat = c.ItemDat; GameMap sharedMap = c.Map; string msg;
			Console.WriteLine("[Test 1] PartyManager & Co-op Party Battle");
			Assert(PartyManager.Invite(p1, p2, out msg), "PartyManager.Invite succeeded: " + msg);
			Assert(PartyManager.AcceptInvite(p2, cid1, out msg), "PartyManager.AcceptInvite succeeded: " + msg);
			Assert(PartyManager.GetPartyMembers(cid1).Count == 2 && PartyManager.IsLeader(cid1), "2-member party formed with p1 as leader");

			NpcInfo mobInfo = new NpcInfo();
			mobInfo.NpcID = 11001;
			mobInfo.Name = "WeakMob";
			mobInfo.Level = 1;
			mobInfo.HP = 5;
			mobInfo.SP = 10;
			mobInfo.STR = 1;
			mobInfo.CON = 1;
			mobInfo.AGI = 1;
			List<NpcInfo> mobList = new List<NpcInfo>();
			mobList.Add(mobInfo);

			p1.SetBaseStat((byte)28, (ushort)80); // high STR to 1-hit mob
			long exp1Before = p1.TotalExp;
			long exp2Before = p2.TotalExp;
			Assert(BattleManager.StartWildBattle(p1, mobList, 140), "Co-op StartWildBattle succeeded");
			Assert(BattleManager.IsInBattle(cid1) && BattleManager.IsInBattle(cid2), "Both party members entered battle");

			BattleManager.OnPlayerAction(p1, 4, 2, 1, 2, 10001);
			BattleManager.OnPlayerAction(p2, 4, 3, 1, 2, 10001);
			for (int tick = 0; tick < 5 && (BattleManager.IsInBattle(cid1) || BattleManager.IsInBattle(cid2)); tick++)
			{
				System.Threading.Thread.Sleep(1400);
				BattleManager.TickAll();
			}
			Assert(!BattleManager.IsInBattle(cid1) && !BattleManager.IsInBattle(cid2), "Both players exited battle after mob defeated");
			Assert(p1.TotalExp > exp1Before && p2.TotalExp > exp2Before, "Both party members received EXP");

			Assert(PartyManager.TransferLeader(p1, cid2), "TransferLeader p1 -> p2");
			Assert(PartyManager.IsLeader(cid2), "p2 is now leader");
			Assert(PartyManager.Kick(p2, cid1), "Kick p1 from party");
			Assert(PartyManager.GetPartyMembers(cid2).Count == 0, "Party disbanded cleanly when 1 left");
	}

	// Original [Test 13] (migrated from TestPhase4.cs)
	public static void T13_Party_13(Phase4Ctx c)
	{
		Player p1 = c.P1, p2 = c.P2; uint cid1 = c.Cid1, cid2 = c.Cid2;
		CharacterDataBase cdb = c.Cdb; GameDataBase gdb = c.Gdb; PhxItemDat itemDat = c.ItemDat; GameMap sharedMap = c.Map; string msg;
			Console.WriteLine("[Test 13] Map Warp_In Bidirectional AC 3 Visibility & Party Invite");
			GenericMap gm11016 = new GenericMap(11016);
			Game.Maps.WarpData wdP1 = new Game.Maps.WarpData { DstMap = 11016, DstX_Axis = 900, DstY_Axis = 700 };
			Game.Maps.WarpData wdP2 = new Game.Maps.WarpData { DstMap = 11016, DstX_Axis = 1000, DstY_Axis = 650 };
			gm11016.Warp_In(TeleportType.Login, p1, wdP1, 0);
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);
			gm11016.Warp_In(TeleportType.CmD, p2, wdP2, 0);
			List<byte[]> p1AfterWarp = DrainOutgoingPackets(p1);
			List<byte[]> p2AfterWarp = DrainOutgoingPackets(p2);
			bool p1GotP2Ac3 = false, p1GotP2Show = false, p2GotP1Ac3 = false, p2GotP1Show = false;
			for (int i = 0; i < p1AfterWarp.Count; i++)
			{
				byte[] b = p1AfterWarp[i];
				if (b.Length >= 9 && b[4] == 3 && BitConverter.ToUInt32(b, 5) == p2.CharID) p1GotP2Ac3 = true;
				if (b.Length >= 10 && b[4] == 5 && b[5] == 8 && BitConverter.ToUInt32(b, 6) == p2.CharID) p1GotP2Show = true;
			}
			for (int i = 0; i < p2AfterWarp.Count; i++)
			{
				byte[] b = p2AfterWarp[i];
				if (b.Length >= 9 && b[4] == 3 && BitConverter.ToUInt32(b, 5) == p1.CharID) p2GotP1Ac3 = true;
				if (b.Length >= 10 && b[4] == 5 && b[5] == 8 && BitConverter.ToUInt32(b, 6) == p1.CharID) p2GotP1Show = true;
			}
			Assert(p1GotP2Ac3 && p1GotP2Show, "Existing player p1 received AC 3 and AC 5,8 when p2 warped in via CmD");
			Assert(p2GotP1Ac3 && p2GotP1Show, "Arriving player p2 received AC 3 and AC 5,8 for existing player p1");
			string invMsg;
			Assert(PartyManager.Invite(p2, p1, out invMsg), "PartyManager.Invite succeeded: " + invMsg);
			List<byte[]> p1InvPkts = DrainOutgoingPackets(p1);
			bool p1GotPartyInv = false;
			for (int i = 0; i < p1InvPkts.Count; i++)
			{
				byte[] b = p1InvPkts[i];
				if (b.Length >= 10 && b[4] == 13 && b[5] == 1 && BitConverter.ToUInt32(b, 6) == p2.CharID) p1GotPartyInv = true;
			}
			Assert(p1GotPartyInv, "Invited player p1 received RECV AC 13, 1 with leader CharID");
	}

}
