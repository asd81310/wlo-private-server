#pragma warning disable 168
using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading;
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

	public static void T65_Party_TradeStateMachineConcurrencyAndBounds(Phase4Ctx c)
	{
		Player p1 = c.P1, p2 = c.P2; uint cid1 = c.Cid1, cid2 = c.Cid2;
		CharacterDataBase cdb = c.Cdb; PhxItemDat itemDat = c.ItemDat; string msg;
		Console.WriteLine("[Test 65] Party & Trade State Machine, Concurrency, Bounds & Packet Safety");

		uint cid3 = 9999997u, cid4 = 9999996u, cid5 = 9999995u;
		Player p3 = null, p4 = null, p5 = null;
		try
		{
			p3 = CreateTestPlayer(cid3, "TestMate3", itemDat);
			p4 = CreateTestPlayer(cid4, "TestMate4", itemDat);
			p5 = CreateTestPlayer(cid5, "TestMate5", itemDat);

			GenericMap mapA = new GenericMap(11016);
			GenericMap mapB = new GenericMap(12000);
			p1.CurMap = mapA;
			p2.CurMap = mapA;
			p3.CurMap = mapB;
			p4.CurMap = mapA;
			p5.CurMap = mapA;

			cdb.OnCharacterJoin(p3);
			cdb.OnCharacterJoin(p4);
			// p5 intentionally NOT joined yet -> offline guard check

			// 65a. Party: cross-map & offline invite guards
			Assert(!PartyManager.Invite(p1, p3, out msg), "Cross-map party invite rejected: " + msg);
			Assert(!PartyManager.Invite(p1, p5, out msg), "Offline player party invite rejected: " + msg);

			p3.CurMap = mapA;
			cdb.OnCharacterJoin(p5);

			// 65b. Party: 4-member cap
			Assert(PartyManager.Invite(p1, p2, out msg) && PartyManager.AcceptInvite(p2, cid1, out msg), "Party member #2 joined");
			Assert(PartyManager.Invite(p1, p3, out msg) && PartyManager.AcceptInvite(p3, cid1, out msg), "Party member #3 joined");
			Assert(PartyManager.Invite(p1, p4, out msg) && PartyManager.AcceptInvite(p4, cid1, out msg), "Party member #4 joined");
			Assert(PartyManager.GetPartyMembers(cid1).Count == 4, "Party reached max 4 members");
			Assert(!PartyManager.Invite(p1, p5, out msg), "5th player invite rejected at 4-member cap: " + msg);

			// 65c. Party: in-battle intercept (Kick / Leave / TransferLeader / AcceptInvite)
			NpcInfo mob = new NpcInfo();
			mob.NpcID = 11001; mob.Name = "GuardMob"; mob.Level = 1;
			mob.HP = 500; mob.SP = 10; mob.STR = 1; mob.CON = 1; mob.AGI = 1;
			List<NpcInfo> mobList = new List<NpcInfo>();
			mobList.Add(mob);
			Assert(BattleManager.StartWildBattle(p1, mobList, 140), "Started party battle for in-battle guard check");
			Assert(!PartyManager.Kick(p1, cid2), "Kick rejected during battle");
			Assert(!PartyManager.Leave(p2), "Leave rejected during battle");
			Assert(!PartyManager.TransferLeader(p1, cid2), "TransferLeader rejected during battle");
			BattleManager.ForceClear(cid1);
			BattleManager.ForceClear(cid2);
			BattleManager.ForceClear(cid3);
			BattleManager.ForceClear(cid4);

			// Pending invite cannot be accepted while leader is in battle
			Assert(PartyManager.Leave(p4), "p4 left party after battle");
			Assert(PartyManager.Invite(p1, p4, out msg), "Re-invited p4 outside battle");
			Assert(BattleManager.StartWildBattle(p1, mobList, 140), "Leader entered battle before p4 accepted");
			Assert(!PartyManager.AcceptInvite(p4, cid1, out msg), "AcceptInvite rejected while leader in battle: " + msg);
			BattleManager.ForceClear(cid1);
			BattleManager.ForceClear(cid2);
			BattleManager.ForceClear(cid3);
			PartyManager.DeclineInvite(p4, cid1);

			// 65d. Party: leader disconnect auto-transfers leadership to next online member
			DrainOutgoingPackets(p2);
			PartyManager.OnPlayerDisconnect(cid1);
			Assert(PartyManager.GetPartyMembers(cid1).Count == 0, "Disconnected leader removed from party");
			Assert(PartyManager.GetPartyMembers(cid2).Count == 2 && PartyManager.IsLeader(cid2), "Leadership transferred to p2 on leader disconnect");
			List<byte[]> p2LeadPkts = DrainOutgoingPackets(p2);
			bool gotLead13_12 = false;
			for (int i = 0; i < p2LeadPkts.Count; i++)
			{
				byte[] b = p2LeadPkts[i];
				if (b.Length >= 10 && b[4] == 13 && b[5] == 12 && BitConverter.ToUInt32(b, 6) == cid2) gotLead13_12 = true;
			}
			Assert(gotLead13_12, "New leader p2 received AC 13,12 leadership transfer packet");

			// 65e. AC13 truncated & null packet safety
			Wonderland_Private_Server.ActionCodes.AC13 ac13 = new Wonderland_Private_Server.ActionCodes.AC13();
			ac13.ProcessPkt(null, null);
			ac13.ProcessPkt(p2, null);
			byte[][] badAc13 = new byte[][]
			{
				new byte[] { 244, 68, 1, 0, 13 },
				new byte[] { 244, 68, 3, 0, 13, 1, 0x01 },
				new byte[] { 244, 68, 3, 0, 13, 3, 1 },
				new byte[] { 244, 68, 4, 0, 13, 4, 0x01, 0x02 },
				new byte[] { 244, 68, 3, 0, 13, 5, 0x01 }
			};
			for (int i = 0; i < badAc13.Length; i++)
			{
				RecievePacket rp = new RecievePacket(badAc13[i]);
				rp.Unpack8();
				ac13.ProcessPkt(p2, rp);
			}
			Assert(PartyManager.IsLeader(cid2) && PartyManager.GetPartyMembers(cid2).Count == 2, "Truncated/null AC13 packets safely ignored without corrupting party");
			PartyManager.Leave(p3);

			// 65f. Trade: duplicate slot/pet prevention, mounted vehicle capsule guard, lock tamper prevention
			TrafficDatLoader.Load(Path.Combine(SrvDir, "Data", "TrafficSetting.txt"));
			for (byte s = 1; s <= 50; s++) { p1.Inv[s].Clear(); p2.Inv[s].Clear(); }
			p1.SetGold(500000);
			p2.SetGold(900000);
			Assert(p1.Inv.AddItem(41001, 2) > 0, "Added 41001 x2 to p1");
			byte itemSlot1 = 0;
			Assert(p1.Inv.ContainsItem(41001, out itemSlot1), "Located p1 41001 at slot " + itemSlot1);

			PhxItemInfo capInfo = itemDat.GetItemByID(48061);
			if (capInfo == null) { capInfo = new PhxItemInfo(); capInfo.ItemID = 48061; }
			InvItem capItem = new InvItem();
			capItem.CopyFrom(capInfo);
			capItem.Ammt = 1;
			p1.Inv.AddItem(capItem, 10, false);
			Assert(p1.MountVehicle(48044, false, 10), "Mounted capsule vehicle 48061->48044 at slot 10");

			PetData p1PetActive = PetHelper.CreateByNpcId(14162, 5);
			PetData p1PetIdle = PetHelper.CreateByNpcId(14162, 6);
			Assert(p1.AddPet(p1PetActive, false) && p1.AddPet(p1PetIdle, false), "Added 2 pets to p1");
			p1.SetActivePet(p1PetActive.Slot, false);

			Assert(TradeManager.RequestTrade(p1, p2, out msg), "Opened trade for bounds & tamper checks");
			Assert(TradeManager.SetOfferItem(p1, itemSlot1, 2, out msg), "First SetOfferItem succeeded");
			Assert(!TradeManager.SetOfferItem(p1, itemSlot1, 2, out msg), "Duplicate inventory slot rejected in SetOfferItem: " + msg);
			Assert(!TradeManager.SetOfferItem(p1, 10, 1, out msg), "Mounted vehicle capsule rejected in SetOfferItem: " + msg);
			p1.Inv.MoveItem(10, 36, 1);
			Assert(!TradeManager.SetOfferItem(p1, 36, 1, out msg), "Moved mounted vehicle capsule rejected via MatchesVehicleItem: " + msg);

			Assert(!TradeManager.SetOfferPet(p1, p1PetActive.Slot, out msg), "Active battle pet rejected in SetOfferPet: " + msg);
			Assert(TradeManager.SetOfferPet(p1, p1PetIdle.Slot, out msg), "Idle pet accepted in SetOfferPet");
			Assert(!TradeManager.SetOfferPet(p1, p1PetIdle.Slot, out msg), "Duplicate pet slot rejected in SetOfferPet: " + msg);

			Assert(TradeManager.SetOfferGold(p1, 100, out msg), "SetOfferGold 100 before lock");
			Assert(TradeManager.LockOffer(p1), "Locked p1 offer");
			Assert(!TradeManager.SetOfferGold(p1, 200, out msg), "SetOfferGold rejected after lock: " + msg);
			Assert(!TradeManager.SetOfferItem(p1, itemSlot1, 1, out msg), "SetOfferItem rejected after lock: " + msg);
			Assert(!TradeManager.SetOfferPet(p1, p1PetIdle.Slot, out msg), "SetOfferPet rejected after lock: " + msg);
			Assert(!TradeManager.SubmitOffer(p1, 50, new List<TradeOfferItem>(), out msg), "SubmitOffer rejected after lock: " + msg);
			TradeManager.CancelTrade(p1);

			// Duplicate slot in SubmitOffer & mounted vehicle in SubmitOffer
			Assert(TradeManager.RequestTrade(p1, p2, out msg), "Re-opened trade for SubmitOffer duplicate/vehicle checks");
			List<TradeOfferItem> dupList = new List<TradeOfferItem>();
			TradeOfferItem d1 = new TradeOfferItem(); d1.InvSlot = itemSlot1; d1.Qty = 1;
			TradeOfferItem d2 = new TradeOfferItem(); d2.InvSlot = itemSlot1; d2.Qty = 1;
			dupList.Add(d1); dupList.Add(d2);
			Assert(!TradeManager.SubmitOffer(p1, 0, dupList, out msg), "Duplicate slot rejected in SubmitOffer: " + msg);
			List<TradeOfferItem> vehList = new List<TradeOfferItem>();
			TradeOfferItem v1 = new TradeOfferItem(); v1.InvSlot = 36; v1.Qty = 1;
			vehList.Add(v1);
			Assert(!TradeManager.SubmitOffer(p1, 0, vehList, out msg), "Mounted vehicle rejected in SubmitOffer: " + msg);
			TradeManager.CancelTrade(p1);
			p1.DismountVehicle(false);

			// 65g. Trade: 999,999 gold cap rejection preserves gold
			Assert(TradeManager.RequestTrade(p1, p2, out msg), "Opened trade for 999,999 gold cap test");
			Assert(TradeManager.SubmitOffer(p1, 200000, new List<TradeOfferItem>(), out msg), "p1 offered 200,000 gold");
			Assert(TradeManager.SubmitOffer(p2, 0, new List<TradeOfferItem>(), out msg), "p2 offered 0 gold");
			Assert(TradeManager.ConfirmTrade(p1, out msg), "p1 confirmed gold-cap trade");
			Assert(!TradeManager.ConfirmTrade(p2, out msg), "ConfirmTrade rejected when partner gold would exceed 999,999: " + msg);
			Assert(!TradeManager.IsInTrade(cid1) && !TradeManager.IsInTrade(cid2), "Trade session closed after gold-cap rejection");
			Assert(p1.Gold == 500000 && p2.Gold == 900000, "Both players gold untouched after gold-cap rejection");

			// 65h. Trade: full bag rejection preserves items without duplication or loss
			PhxItemInfo fillerInfo = itemDat.GetItemByID(41002);
			if (fillerInfo == null) { fillerInfo = new PhxItemInfo(); fillerInfo.ItemID = 41002; }
			for (byte s = 1; s <= 50; s++)
			{
				p2.Inv[s].Clear();
				InvItem fill = new InvItem();
				fill.CopyFrom(fillerInfo);
				fill.Ammt = 50;
				p2.Inv.AddItem(fill, s, false);
			}
			Assert(TradeManager.RequestTrade(p1, p2, out msg), "Opened trade for full-bag rejection test");
			List<TradeOfferItem> oneItem = new List<TradeOfferItem>();
			TradeOfferItem oi = new TradeOfferItem(); oi.InvSlot = itemSlot1; oi.Qty = 2;
			oneItem.Add(oi);
			Assert(TradeManager.SubmitOffer(p1, 0, oneItem, out msg), "p1 offered 41001 x2");
			Assert(TradeManager.SubmitOffer(p2, 0, new List<TradeOfferItem>(), out msg), "p2 offered empty");
			Assert(TradeManager.ConfirmTrade(p1, out msg), "p1 confirmed full-bag trade");
			Assert(!TradeManager.ConfirmTrade(p2, out msg), "ConfirmTrade rejected when p2 bag is full: " + msg);
			Assert(p1.Inv.ContainsItem(41001) && !p2.Inv.ContainsItem(41001), "Full-bag rollback kept 41001 on p1 without duplication or loss");

			// 65i. Trade: full pet slots rejection preserves pets
			for (byte s = 1; s <= 50; s++) p2.Inv[s].Clear();
			for (int k = 0; k < 4; k++) p2.AddPet(PetHelper.CreateByNpcId(14162, (byte)(5 + k)), false);
			Assert(p2.PetCount == 4, "p2 has 4 pets (full)");
			Assert(TradeManager.RequestTrade(p1, p2, out msg), "Opened trade for full-pet-slot test");
			Assert(TradeManager.SetOfferPet(p1, p1PetIdle.Slot, out msg), "p1 offered idle pet");
			Assert(TradeManager.LockOffer(p1) && TradeManager.LockOffer(p2), "Locked both sides for pet trade");
			Assert(TradeManager.ConfirmTrade(p1, out msg), "p1 confirmed pet trade");
			Assert(!TradeManager.ConfirmTrade(p2, out msg), "ConfirmTrade rejected when p2 pet slots full: " + msg);
			Assert(p1.PetCount == 2 && p2.PetCount == 4, "Pet counts untouched after full-pet-slot rejection");

			// 65j. Trade: disconnect cleanup & AC25 truncated/null packet safety
			Assert(TradeManager.RequestTrade(p1, p2, out msg), "Opened trade for disconnect cleanup test");
			Assert(TradeManager.SetOfferGold(p1, 1000, out msg), "p1 offered 1000 gold");
			Assert(TradeManager.SetOfferItem(p1, itemSlot1, 2, out msg), "p1 offered 41001 x2");
			DrainOutgoingPackets(p1);
			TradeManager.OnPlayerDisconnect(cid2);
			Assert(!TradeManager.IsInTrade(cid1) && !TradeManager.IsInTrade(cid2), "Disconnect cleared active trade session for both players");
			Assert(p1.Gold == 500000 && p1.Inv.ContainsItem(41001), "Disconnect left p1 gold and items intact");
			List<byte[]> p1DcPkts = DrainOutgoingPackets(p1);
			bool gotTradeCancel25_2_3 = false;
			for (int i = 0; i < p1DcPkts.Count; i++)
			{
				byte[] b = p1DcPkts[i];
				if (b.Length >= 7 && b[4] == 25 && b[5] == 2 && b[6] == 3) gotTradeCancel25_2_3 = true;
			}
			Assert(gotTradeCancel25_2_3, "Partner p1 received AC 25,2,3 cancel packet on p2 disconnect");

			Wonderland_Private_Server.ActionCodes.AC25 ac25 = new Wonderland_Private_Server.ActionCodes.AC25();
			ac25.ProcessPkt(null, null);
			ac25.ProcessPkt(p1, null);
			byte[][] badAc25 = new byte[][]
			{
				new byte[] { 244, 68, 1, 0, 25 },
				new byte[] { 244, 68, 3, 0, 25, 1, 0x01 },
				new byte[] { 244, 68, 3, 0, 25, 2, 0x01 },
				new byte[] { 244, 68, 2, 0, 25, 23 }
			};
			for (int i = 0; i < badAc25.Length; i++)
			{
				RecievePacket rp = new RecievePacket(badAc25[i]);
				rp.Unpack8();
				ac25.ProcessPkt(p1, rp);
			}
			Assert(!TradeManager.IsInTrade(cid1), "Truncated/null AC25 packets safely ignored");
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			BattleManager.ForceClear(cid2);
			BattleManager.ForceClear(cid3);
			BattleManager.ForceClear(cid4);
			BattleManager.ForceClear(cid5);
			PartyManager.OnPlayerDisconnect(cid3);
			PartyManager.OnPlayerDisconnect(cid4);
			PartyManager.OnPlayerDisconnect(cid5);
			TradeManager.OnPlayerDisconnect(cid3);
			TradeManager.OnPlayerDisconnect(cid4);
			TradeManager.OnPlayerDisconnect(cid5);
			if (p3 != null) { try { cdb.OnCharacterLeave(p3); } catch { } }
			if (p4 != null) { try { cdb.OnCharacterLeave(p4); } catch { } }
			if (p5 != null) { try { cdb.OnCharacterLeave(p5); } catch { } }
			CleanupAll(cdb, cid3);
			CleanupAll(cdb, cid4);
			CleanupAll(cdb, cid5);
		}
	}


	public static void T84_Party_MapSystemAndSocketClientSafety(Phase4Ctx c)
	{
		Player p1 = c.P1, p2 = c.P2;
		uint cid1 = c.Cid1, cid2 = c.Cid2;
		Console.WriteLine("[Test 84] MapSystem Cache/Tick, WorldServer Null/Broadcast & SocketClient Safety");

		// 1. MapSystem: mapID==0 returns null, same mapID returns cached instance, concurrent GetMap consistency & TickMobWandering
		MapSystem ms = (MapSystem)FormatterServices.GetUninitializedObject(typeof(MapSystem));
		Assert(ms.GetMap(0) == null, "MapSystem.GetMap(0) returns null");
		GameMap mapA1 = ms.GetMap(12000);
		GameMap mapA2 = ms.GetMap(12000);
		Assert(mapA1 != null && mapA1.MapID == 12000u && object.ReferenceEquals(mapA1, mapA2),
			"MapSystem.GetMap(12000) returns cached same instance with MapID == 12000u");

		const int threadCount = 4;
		GameMap[] concMaps = new GameMap[threadCount];
		Exception[] concErrors = new Exception[threadCount];
		ManualResetEvent startGate = new ManualResetEvent(false);
		Thread[] workers = new Thread[threadCount];
		for (int t = 0; t < threadCount; t++)
		{
			int idx = t;
			workers[idx] = new Thread(delegate()
			{
				try
				{
					startGate.WaitOne(2000);
					concMaps[idx] = ms.GetMap(11016);
				}
				catch (Exception ex)
				{
					concErrors[idx] = ex;
				}
			});
			workers[idx].IsBackground = true;
			workers[idx].Start();
		}
		startGate.Set();
		for (int t = 0; t < threadCount; t++)
		{
			workers[t].Join(5000);
		}
		startGate.Close();

		bool allConcSame = (concMaps[0] != null && concMaps[0].MapID == 11016u);
		for (int t = 0; t < threadCount; t++)
		{
			if (concErrors[t] != null || concMaps[t] == null || !object.ReferenceEquals(concMaps[0], concMaps[t]))
			{
				allConcSame = false;
			}
		}
		Assert(allConcSame, "Concurrent MapSystem.GetMap(11016) across 4 threads returned identical cached instance without error");

		GameMap[] msSnap = ms.GetMapsSnapshot();
		Assert(msSnap != null && msSnap.Length == 2, "MapSystem.GetMapsSnapshot returned 2 cached maps");
		ms.TickMobWandering();
		Assert(true, "MapSystem.TickMobWandering completed safely over map snapshot");

		// 2. WorldServer: null guards, mapID==0, cache consistency, online checks & Broadcast delivery/exclude without throwing
		WorldServer ws = (WorldServer)FormatterServices.GetUninitializedObject(typeof(WorldServer));
		Assert(ws.GetMap(0) == null, "WorldServer.GetMap(0) returns null");
		GameMap wsMap1 = ws.GetMap(12000);
		GameMap wsMap2 = ws.GetMap(12000);
		Assert(wsMap1 != null && wsMap1.MapID == 12000u && object.ReferenceEquals(wsMap1, wsMap2),
			"WorldServer.GetMap(12000) returns cached same instance with MapID == 12000u");

		ws.OnLogin(null);
		ws.CommenceLogin(null);
		WorldServer.CleanupDisconnectedPlayer(null);
		ws.DisconnectPlayer(0u);
		ws.DisconnectPlayer(8888888u);
		Assert(!ws.isOnline(0u) && !ws.isOnline(8888888u), "WorldServer.isOnline returns false for 0 and offline CharID");
		Assert(ws.isOnline(cid1) && ws.isOnline(cid2), "WorldServer.isOnline returns true for online test players");

		ws.Broadcast(null);
		ws.Broadcast(new SendPacket(new byte[0]));
		ws.Broadcast(null, cid1, false);

		DrainOutgoingPackets(p1);
		DrainOutgoingPackets(p2);
		SendPacket noticePkt = Tools.FromFormat("bbb", 20, 60, 1);
		ws.Broadcast(noticePkt, cid1, true);
		List<byte[]> p1Excl = DrainOutgoingPackets(p1);
		List<byte[]> p2Excl = DrainOutgoingPackets(p2);
		bool p2GotNotice = p2Excl.Exists(delegate(byte[] b) { return b.Length >= 7 && b[4] == 20 && b[5] == 60 && b[6] == 1; });
		Assert(p1Excl.Count == 0 && p2GotNotice, "WorldServer.Broadcast(pkt, cid1, exclude=true) delivered to p2 and excluded p1");

		ws.Broadcast(noticePkt, cid1, false);
		List<byte[]> p1Direct = DrainOutgoingPackets(p1);
		List<byte[]> p2Direct = DrainOutgoingPackets(p2);
		bool p1GotNotice = p1Direct.Exists(delegate(byte[] b) { return b.Length >= 7 && b[4] == 20 && b[5] == 60 && b[6] == 1; });
		Assert(p1GotNotice && p2Direct.Count == 0, "WorldServer.Broadcast(pkt, cid1, exclude=false) delivered directly to p1 only");

		ws.TickMobWandering();
		ws.Kill();
		Assert(true, "WorldServer.TickMobWandering and WorldServer.Kill executed safely on uninitialized instance");

		// 3. SocketClient: null/empty SendPacket guard, idempotent Disconnect/Dispose & receive buffer framing bounds
		SocketClient uninitSock = (SocketClient)FormatterServices.GetUninitializedObject(typeof(SocketClient));
		uninitSock.SendPacket(null);
		uninitSock.SendPacket(null, RCLibrary.Core.Networking.PacketFlags.None);
		uninitSock.SendPacket(new SendPacket(new byte[0]));
		uninitSock.Disconnect();
		uninitSock.Disconnect();
		uninitSock.Dispose();
		uninitSock.Dispose();
		Assert(uninitSock.isDisconnected(), "SocketClient uninitialized Disconnect/Dispose is idempotent and reports disconnected");

		SocketClient liveSock = new SocketClient(null);
		liveSock.SendPacket(null);
		liveSock.SendPacket(new SendPacket(new byte[0]));
		liveSock.Disconnect();
		liveSock.Disconnect();
		liveSock.Dispose();
		liveSock.Dispose();
		liveSock.SendPacket(Tools.FromFormat("bb", 20, 8));
		Assert(liveSock.isDisconnected(), "SocketClient live instance handles null packets, repeated Disconnect/Dispose, and post-close Send safely");

		// 4. SocketClient framing parser: magic, max length / OOM guard, zero length, incomplete frame, and residual byte shift
		int parsedPayload, parsedFrame;
		byte[] validHdr = new byte[] { 244, 68, 2, 0, 20, 8 };
		Assert(SocketClient.TryValidateFrameHeader(validHdr, 0, validHdr.Length, out parsedPayload, out parsedFrame)
			&& parsedPayload == 2 && parsedFrame == 6,
			"TryValidateFrameHeader accepts valid 244,68 header");
		Assert(!SocketClient.TryValidateFrameHeader(new byte[] { 0, 68, 2, 0 }, 0, 4, out parsedPayload, out parsedFrame),
			"TryValidateFrameHeader rejects invalid magic");
		Assert(!SocketClient.TryValidateFrameHeader(new byte[] { 244, 68, 0xFF, 0xFF }, 0, 4, out parsedPayload, out parsedFrame),
			"TryValidateFrameHeader rejects oversized 65535 payload length");

		byte[] extracted;
		bool protoErr;

		// Bad magic -> protocolError = true
		byte[] badMagicBuf = new byte[] { 1, 2, 2, 0, 20, 8 };
		int badMagicCount = badMagicBuf.Length;
		Assert(!SocketClient.TryExtractPacket(badMagicBuf, ref badMagicCount, out extracted, out protoErr)
			&& protoErr && extracted == null && badMagicCount == 0,
			"TryExtractPacket rejects bad magic with protocolError=true");

		// Oversized length (65000 > MaxPacketPayloadLength) -> protocolError = true (OOM guard)
		byte[] hugeLenBuf = new byte[] { 244, 68, 0xE8, 0xFD, 20, 8 };
		int hugeLenCount = hugeLenBuf.Length;
		Assert(!SocketClient.TryExtractPacket(hugeLenBuf, ref hugeLenCount, out extracted, out protoErr)
			&& protoErr && extracted == null && hugeLenCount == 0,
			"TryExtractPacket rejects oversized payload length with protocolError=true");

		// Zero payload length -> protocolError = true
		byte[] zeroLenBuf = new byte[] { 244, 68, 0, 0 };
		int zeroLenCount = zeroLenBuf.Length;
		Assert(!SocketClient.TryExtractPacket(zeroLenBuf, ref zeroLenCount, out extracted, out protoErr)
			&& protoErr && extracted == null && zeroLenCount == 0,
			"TryExtractPacket rejects zero payload length with protocolError=true");

		// Negative / out-of-bounds bufferedBytes -> protocolError = true
		int negCount = -5;
		Assert(!SocketClient.TryExtractPacket(validHdr, ref negCount, out extracted, out protoErr)
			&& protoErr && negCount == 0,
			"TryExtractPacket rejects negative bufferedBytes");
		int overCount = validHdr.Length + 10;
		Assert(!SocketClient.TryExtractPacket(validHdr, ref overCount, out extracted, out protoErr)
			&& protoErr && overCount == 0,
			"TryExtractPacket rejects out-of-bounds bufferedBytes");

		// Incomplete body -> waits without error and preserves bufferedBytes
		byte[] partialBuf = new byte[] { 244, 68, 5, 0, 20, 8 };
		int partialCount = partialBuf.Length;
		Assert(!SocketClient.TryExtractPacket(partialBuf, ref partialCount, out extracted, out protoErr)
			&& !protoErr && extracted == null && partialCount == 6,
			"TryExtractPacket preserves partial frame without protocolError");

		// Concatenated two packets -> extracts first, shifts residual bytes cleanly, then extracts second
		byte[] streamBuf = new byte[32];
		byte[] twoPkts = new byte[] { 244, 68, 2, 0, 20, 8, 244, 68, 3, 0, 24, 5, 1 };
		Buffer.BlockCopy(twoPkts, 0, streamBuf, 0, twoPkts.Length);
		int streamCount = twoPkts.Length;

		Assert(SocketClient.TryExtractPacket(streamBuf, ref streamCount, out extracted, out protoErr)
			&& !protoErr && extracted != null && extracted.Length == 6 && extracted[4] == 20 && extracted[5] == 8
			&& streamCount == 7 && streamBuf[0] == 244 && streamBuf[1] == 68,
			"TryExtractPacket extracted first frame and shifted 7 residual bytes to index 0");

		Assert(SocketClient.TryExtractPacket(streamBuf, ref streamCount, out extracted, out protoErr)
			&& !protoErr && extracted != null && extracted.Length == 7 && extracted[4] == 24 && extracted[5] == 5 && extracted[6] == 1
			&& streamCount == 0,
			"TryExtractPacket extracted second frame and drained residual count to 0");
	}


	public static void T252_Party_DisbandClearAndThreeMemberWarpSync(Phase4Ctx c)
	{
		Console.WriteLine("[T252] Party 2-member disband clears both members via AC 13,4 & 3-member OnLeaderWarped syncs all members");
		Player p1 = c.P1;
		Player p2 = c.P2;
		uint cid1 = c.Cid1;
		uint cid2 = c.Cid2;
		uint cid3 = 9999994u;
		Player p3 = null;
		IMap prevMap1 = p1.CurMap;
		IMap prevMap2 = p2.CurMap;
		GenericMap mapA = new GenericMap(11016);
		string msg;
		try
		{
			p3 = CreateTestPlayer(cid3, "TestParty3", c.ItemDat);
			c.Cdb.OnCharacterJoin(p3);
			p1.CurMap = mapA;
			p2.CurMap = mapA;
			p3.CurMap = mapA;

			// 252a. 2-person party disband sends AC 13,4 for BOTH departing and remaining member to both players
			Assert(PartyManager.Invite(p1, p2, out msg) && PartyManager.AcceptInvite(p2, cid1, out msg), "T252a Formed 2-person party");
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);
			Assert(PartyManager.Leave(p2), "T252a p2 left 2-person party (disband)");
			List<byte[]> p1Disband = DrainOutgoingPackets(p1);
			List<byte[]> p2Disband = DrainOutgoingPackets(p2);
			bool p1GotLeave2 = p1Disband.Exists(delegate(byte[] b) { return b.Length >= 10 && b[4] == 13 && b[5] == 4 && BitConverter.ToUInt32(b, 6) == cid2; });
			bool p1GotLeave1 = p1Disband.Exists(delegate(byte[] b) { return b.Length >= 10 && b[4] == 13 && b[5] == 4 && BitConverter.ToUInt32(b, 6) == cid1; });
			bool p2GotLeave2 = p2Disband.Exists(delegate(byte[] b) { return b.Length >= 10 && b[4] == 13 && b[5] == 4 && BitConverter.ToUInt32(b, 6) == cid2; });
			bool p2GotLeave1 = p2Disband.Exists(delegate(byte[] b) { return b.Length >= 10 && b[4] == 13 && b[5] == 4 && BitConverter.ToUInt32(b, 6) == cid1; });
			Assert(p1GotLeave2 && p1GotLeave1 && p2GotLeave2 && p2GotLeave1,
				"T252a Disband sent AC 13,4 for both members to both leader p1 and leaver p2");

			// 252b. 3-person party OnLeaderWarped sends AC 13,5 for ALL warped members to ALL warped members (p2 sees p3, p3 sees p2)
			Assert(PartyManager.Invite(p1, p2, out msg) && PartyManager.AcceptInvite(p2, cid1, out msg), "T252b p2 joined party");
			Assert(PartyManager.Invite(p1, p3, out msg) && PartyManager.AcceptInvite(p3, cid1, out msg), "T252b p3 joined party");
			p1.PrevMap = new Game.Maps.WarpData { DstMap = 11016, DstX_Axis = 500, DstY_Axis = 500 };
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);
			DrainOutgoingPackets(p3);

			PartyManager.OnLeaderWarped(p1, 12000, 600, 600);
			List<byte[]> p2Warp = DrainOutgoingPackets(p2);
			List<byte[]> p3Warp = DrainOutgoingPackets(p3);
			bool p2SawP3 = p2Warp.Exists(delegate(byte[] b) { return b.Length >= 14 && b[4] == 13 && b[5] == 5 && BitConverter.ToUInt32(b, 6) == cid1 && BitConverter.ToUInt32(b, 10) == cid3; });
			bool p3SawP2 = p3Warp.Exists(delegate(byte[] b) { return b.Length >= 14 && b[4] == 13 && b[5] == 5 && BitConverter.ToUInt32(b, 6) == cid1 && BitConverter.ToUInt32(b, 10) == cid2; });
			Assert(p2SawP3 && p3SawP2, "T252b OnLeaderWarped synced member-to-member AC 13,5 between p2 and p3");
		}
		finally
		{
			PartyManager.OnPlayerDisconnect(cid1);
			PartyManager.OnPlayerDisconnect(cid2);
			PartyManager.OnPlayerDisconnect(cid3);
			if (p3 != null) { try { c.Cdb.OnCharacterLeave(p3); } catch { } }
			CleanupAll(c.Cdb, cid3);
			p1.CurMap = prevMap1;
			p2.CurMap = prevMap2;
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);
		}
	}
}
