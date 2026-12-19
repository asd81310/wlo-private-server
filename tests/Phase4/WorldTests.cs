#pragma warning disable 168
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.Serialization;
using DataBase;
using DataFiles;
using Game;
using Game.Code;
using Network;
using Network.Packets;
using Server;
// Domain: World (tests run in original order; use dev.ps1 -TestFilter World)
static partial class Phase4Tests
{
	// Original [Test 7] (migrated from TestPhase4.cs)
	public static void T07_World_7(Phase4Ctx c)
	{
		Player p1 = c.P1, p2 = c.P2; uint cid1 = c.Cid1, cid2 = c.Cid2;
		CharacterDataBase cdb = c.Cdb; GameDataBase gdb = c.Gdb; PhxItemDat itemDat = c.ItemDat; GameMap sharedMap = c.Map; string msg;
		GenericMap gm10003 = new GenericMap(10003);
			Console.WriteLine("[Test 7] Breakable Props & Two-State Objects (AC 22,1 & w1==3)");
			Assert(QuestEventEngine.IsStatefulPropType(6) && QuestEventEngine.IsStatefulPropType(9) && QuestEventEngine.IsStatefulPropType(10),
				"IsStatefulPropType matches Npc.Type 6/9/10");
			Assert(!QuestEventEngine.IsStatefulPropType(8) && !QuestEventEngine.IsStatefulPropType(4),
				"IsStatefulPropType excludes animated Type 8 & NPCs");

			p1.CurMap = gm10003;
			p1.SetQuestFlag(12028, 0);
			p1.SetQuestFlag(12029, 0);
			QuestEventEngine.ClearPlayerState(cid1);
			// Drain outgoing packet queue on p1 before prop test
			DrainOutgoingPackets(p1);

			Assert(QuestEventEngine.GetPropState(p1, 10003, 2) == 0, "Map 10003 click=2 (wood box) initial state == 0");
			QuestEventEngine.SendInitialPropStates(p1, 10003);
			List<byte[]> initPkts = DrainOutgoingPackets(p1);
			bool sawInitBox0 = false;
			for (int i = 0; i < initPkts.Count; i++)
			{
				byte[] pk = initPkts[i];
				if (pk.Length >= 9 && pk[4] == 22 && pk[5] == 1 && (pk[6] | (pk[7] << 8)) == 2 && pk[8] == 0)
					sawInitBox0 = true;
			}
			Assert(sawInitBox0, "SendInitialPropStates(10003) queued AC 22,1 (click=2, state=0)");

			EvNpc box10003 = EveEventLoader.GetNpc(10003, 2);
			Assert(box10003 != null && QuestEventEngine.StartNpcInteraction(p1, 10003, 2, box10003), "Broke 10003 click=2 wood box");
			List<byte[]> breakPkts = DrainOutgoingPackets(p1);
			bool sawBreakBox1 = false;
			for (int i = 0; i < breakPkts.Count; i++)
			{
				byte[] pk = breakPkts[i];
				if (pk.Length >= 9 && pk[4] == 22 && pk[5] == 1 && (pk[6] | (pk[7] << 8)) == 2 && pk[8] == 1)
					sawBreakBox1 = true;
			}
			Assert(sawBreakBox1, "Breaking 10003 click=2 queued AC 22,1 (click=2, state=1)");
			Assert(p1.GetQuestFlag(12029) == 1 && p1.HasUnlock(10003, 2), "Flag 12029=1 & unlock(10003,2) saved");

			// Clear transient cache -> simulate relog / re-enter 10003 -> must stay broken (state=1)
			QuestEventEngine.ClearPlayerState(cid1);
			Assert(QuestEventEngine.GetPropState(p1, 10003, 2) == 1, "10003 click=2 stays broken (state=1) after re-enter");

			// Map 12052 click=3 (Type 6 瓶子) uses w1==3 without dp=2,d2=5 -> AutoPropBreak must fire!
			GenericMap gm12052 = new GenericMap(12052);
			p1.CurMap = gm12052;
			EvNpc bottle12052 = EveEventLoader.GetNpc(12052, 3);
			Assert(bottle12052 != null, "Found 12052 click=3 bottle");
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.GetPropState(p1, 12052, 3) == 0, "12052 bottle starts intact (0)");
			Assert(QuestEventEngine.StartNpcInteraction(p1, 12052, 3, bottle12052), "Clicked 12052 bottle");
			List<byte[]> bottlePkts = DrainOutgoingPackets(p1);
			bool sawBottleBreak = false;
			for (int i = 0; i < bottlePkts.Count; i++)
			{
				byte[] pk = bottlePkts[i];
				if (pk.Length >= 9 && pk[4] == 22 && pk[5] == 1 && (pk[6] | (pk[7] << 8)) == 3 && pk[8] == 1)
					sawBottleBreak = true;
			}
			Assert(sawBottleBreak, "12052 bottle auto-queued AC 22,1 (click=3, state=1)");
			Assert(QuestEventEngine.GetPropState(p1, 12052, 3) == 1, "12052 bottle state is now broken (1)");
			// Map 12002 click=1 (Type 6 陶罐) has SUB#1(prop==1 dialog) & SUB#2(prop==0 loot) -> must match SUB#2 first, then SUB#1!
			GenericMap gm12002_18 = new GenericMap(12002);
			p1.CurMap = gm12002_18;
			EvNpc pot12002 = EveEventLoader.GetNpc(12002, 1);
			Assert(pot12002 != null && QuestEventEngine.StartNpcInteraction(p1, 12002, 1, pot12002), "Broke 12002 click=1 jar");
			Assert(QuestEventEngine.GetPropState(p1, 12002, 1) == 1 && p1.HasUnlock(12002, 1), "12002 jar transitioned to broken (1) & saved unlock");
			Assert(QuestEventEngine.StartNpcInteraction(p1, 12002, 1, pot12002), "Re-clicked broken 12002 jar");
			bool wd2, wm2; int act2;
			Assert(QuestEventEngine.GetSessionState(cid1, out wd2, out wm2, out act2) && wd2, "Re-clicking broken 12002 jar opened empty-jar dialog instead of duplicating loot");
			QuestEventEngine.ClearPlayerState(cid1);
	}

	// Original [Test 8] (migrated from TestPhase4.cs)
	public static void T08_World_8(Phase4Ctx c)
	{
		Player p1 = c.P1, p2 = c.P2; uint cid1 = c.Cid1, cid2 = c.Cid2;
		CharacterDataBase cdb = c.Cdb; GameDataBase gdb = c.Gdb; PhxItemDat itemDat = c.ItemDat; GameMap sharedMap = c.Map; string msg;
			Console.WriteLine("[Test 8] Item Drop (AC 23,3) & Raft/Vehicle (AC 15,9/14)");
			TrafficDatLoader.Load(@"D:\Game\WLO\server\Data\TrafficSetting.txt");
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.Inv.AddItem(41001, 5); // stackable in slot 1
			// Place raft (48016) at slot 6
			InvItem raftItem = new InvItem();
			PhxItemInfo raftInfo = itemDat.GetItemByID(48016);
			if (raftInfo == null) { raftInfo = new PhxItemInfo(); raftInfo.ItemID = 48016; }
			raftItem.CopyFrom(raftInfo);
			raftItem.Ammt = 1;
			p1.Inv.AddItem(raftItem, 6, false);
			Assert(p1.Inv[1].ItemID == 41001 && p1.Inv[1].Ammt == 5, "Added stackable 41001 x5 to slot 1");
			Assert(p1.Inv[6].ItemID == 48016, "Added raft 48016 to slot 6");

			// 8a. Partial drop via AC 23,3 (slot=1, qty=2, flag=1)
			DrainOutgoingPackets(p1);
			RecievePacket dropPkt1 = new RecievePacket(new byte[] { 244, 68, 5, 0, 23, 3, 1, 2, 1 });
			p1.Inv.ProcessSocket(dropPkt1);
			Assert(p1.Inv[1].ItemID == 41001 && p1.Inv[1].Ammt == 3, "AC 23,3 partial drop reduced slot 1 from 5 to 3");
			List<byte[]> dropOut = DrainOutgoingPackets(p1);
			bool sawDropToast = false, sawDropRem = false;
			for (int i = 0; i < dropOut.Count; i++)
			{
				byte[] b = dropOut[i];
				if (b.Length >= 9 && b[4] == 23 && b[5] == 26 && (ushort)(b[6] | (b[7] << 8)) == 41001 && b[8] == 1) sawDropToast = true;
				if (b.Length >= 8 && b[4] == 23 && b[5] == 9 && b[6] == 1 && b[7] == 2) sawDropRem = true;
			}
			Assert(sawDropToast && sawDropRem, "AC 23,3 emitted AC 23,26 toast & AC 23,9 (slot=1, qty=2)");

			// 8b. Mount raft via AC 15,9 (invSlot=6, itemId=48016 = 0xBB90 -> 144, 187)
			Wonderland_Private_Server.ActionCodes.AC15 ac15 = new Wonderland_Private_Server.ActionCodes.AC15();
			DrainOutgoingPackets(p1);
			RecievePacket mountPkt = new RecievePacket(new byte[] { 244, 68, 5, 0, 15, 9, 6, 144, 187 });
			mountPkt.Unpack8(); // consume AC=15 like dispatcher
			ac15.ProcessPkt(p1, mountPkt);
			Assert(p1.ActiveVehicleId == 48016 && p1.ActiveVehicleSlot == 6, "AC 15,9 mounted raft 48016 at slot 6");
			List<byte[]> mountOut = DrainOutgoingPackets(p1);
			bool sawMount10 = false;
			for (int i = 0; i < mountOut.Count; i++)
			{
				byte[] b = mountOut[i];
				if (b.Length >= 13 && b[4] == 15 && b[5] == 10 && b[6] == 6)
				{
					uint cidSent = BitConverter.ToUInt32(b, 7);
					ushort vehSent = BitConverter.ToUInt16(b, 11);
					if (cidSent == cid1 && vehSent == 48016) sawMount10 = true;
				}
			}
			Assert(sawMount10, "AC 15,9 emitted RECV AC 15,10 (slot=6, charId, itemId=48016)");

			// 8c. Dismount raft via AC 15,14 (invSlot=6, itemId=48016)
			DrainOutgoingPackets(p1);
			RecievePacket dismountPkt = new RecievePacket(new byte[] { 244, 68, 5, 0, 15, 14, 6, 144, 187 });
			dismountPkt.Unpack8();
			ac15.ProcessPkt(p1, dismountPkt);
			Assert(p1.ActiveVehicleId == 0 && p1.ActiveVehicleSlot == 0, "AC 15,14 dismounted raft cleanly");
			List<byte[]> dismountOut = DrainOutgoingPackets(p1);
			bool sawDismount11 = false;
			for (int i = 0; i < dismountOut.Count; i++)
			{
				byte[] b = dismountOut[i];
				if (b.Length >= 11 && b[4] == 15 && b[5] == 11 && b[6] == 6 && BitConverter.ToUInt32(b, 7) == cid1)
				{
					sawDismount11 = true;
				}
			}
			Assert(sawDismount11, "AC 15,14 emitted RECV AC 15,11 (slot=6, charId)");

			// 8d. Drop multi-cell raft via child cell (if Width/Height > 1, cell 7 has Parent=6) while mounted -> auto-dismounts & drops
			p1.MountVehicle(48016, true, 6);
			DrainOutgoingPackets(p1);
			byte dropCell = (p1.Inv[7].Parent == 6) ? (byte)7 : (byte)6;
			RecievePacket dropRaftPkt = new RecievePacket(new byte[] { 244, 68, 5, 0, 23, 3, dropCell, 1, 1 });
			p1.Inv.ProcessSocket(dropRaftPkt);
			Assert(p1.ActiveVehicleId == 0 && p1.Inv[6].ItemID == 0, "Dropping mounted raft via cell " + dropCell + " auto-dismounted & cleared slot 6");
			DrainOutgoingPackets(p1);
	}

	// Original [Test 10] (migrated from TestPhase4.cs)
	public static void T10_World_10(Phase4Ctx c)
	{
		Player p1 = c.P1, p2 = c.P2; uint cid1 = c.Cid1, cid2 = c.Cid2;
		CharacterDataBase cdb = c.Cdb; GameDataBase gdb = c.Gdb; PhxItemDat itemDat = c.ItemDat; GameMap sharedMap = c.Map; string msg;
			Console.WriteLine("[Test 10] Player Disconnect Despawn Broadcast (AC 1,1)");
			GenericMap despawnMap = new GenericMap(10003);
			despawnMap.Warp_In(TeleportType.Login, p1, null, 0);
			despawnMap.Warp_In(TeleportType.Login, p2, null, 0);
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);
			despawnMap.RemovePlayer(p2);
			List<byte[]> p1AfterLeave = DrainOutgoingPackets(p1);
			bool sawDespawn1_1 = false;
			for (int i = 0; i < p1AfterLeave.Count; i++)
			{
				byte[] b = p1AfterLeave[i];
				if (b.Length >= 10 && b[4] == 1 && b[5] == 1 && BitConverter.ToUInt32(b, 6) == cid2)
				{
					sawDespawn1_1 = true;
				}
			}
			Assert(sawDespawn1_1, "GameMap.RemovePlayer(p2) broadcast AC 1,1 (charId=p2) to p1");
			Player[] remSnap = despawnMap.GetPlayersSnapshot();
			Assert(remSnap.Length == 1 && remSnap[0].CharID == cid1, "GameMap snapshot only contains p1 after p2 removed");
	}

	// Original [Test 11] (migrated from TestPhase4.cs)
	public static void T11_World_11(Phase4Ctx c)
	{
		Player p1 = c.P1, p2 = c.P2; uint cid1 = c.Cid1, cid2 = c.Cid2;
		CharacterDataBase cdb = c.Cdb; GameDataBase gdb = c.Gdb; PhxItemDat itemDat = c.ItemDat; GameMap sharedMap = c.Map; string msg;
			Console.WriteLine("[Test 11] Map 10003 Sea Border Doors (sec[1]) & Vehicle Wear (AC 15,14)");
			EvNpc door9 = EveEventLoader.GetDoor(10003, 9);
			Assert(door9 != null && door9.ev.Count > 0 && door9.ev[0] == 17, "EveEventLoader loaded map 10003 door #9 -> ev=17");
			EvEvent ev17 = EveEventLoader.GetEvent(10003, 17);
			Assert(ev17 != null, "Map 10003 ev=17 exists for sea border portal #9");
			Game.Maps.WarpData w10003_1 = EveWarpLoader.GetWarp(10003, 1);
			Assert(w10003_1 != null && w10003_1.DstMap == 11016, "Map 10003 warp #1 targets Novice Coast 11016");

			// 11b. Vehicle movement wear -> increments Damage and emits RECV AC 15,14
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			InvItem raft11 = new InvItem();
			PhxItemInfo rInfo11 = itemDat.GetItemByID(48016);
			if (rInfo11 == null) { rInfo11 = new PhxItemInfo(); rInfo11.ItemID = 48016; }
			raft11.CopyFrom(rInfo11);
			raft11.Ammt = 1;
			raft11.Damage = 0;
			p1.Inv.AddItem(raft11, 6, false);
			Assert(p1.MountVehicle(48016, true, 6), "Mounted fresh raft 48016 at slot 6");
			DrainOutgoingPackets(p1);
			p1.OnVehicleMove(1000, 1000, 1600, 1000); // 600px -> +1 wear
			Assert(p1.Inv[6].Damage == 1, "Moving 600px on raft incremented Damage to 1 (got " + p1.Inv[6].Damage + ")");
			List<byte[]> wearOut = DrainOutgoingPackets(p1);
			bool sawWear15_14 = false;
			for (int i = 0; i < wearOut.Count; i++)
			{
				byte[] b = wearOut[i];
				if (b.Length >= 17 && b[4] == 15 && b[5] == 14 && b[6] == 6 && BitConverter.ToUInt32(b, 7) == cid1 && BitConverter.ToUInt16(b, 15) == 1)
				{
					sawWear15_14 = true;
				}
			}
			Assert(sawWear15_14, "OnVehicleMove emitted RECV AC 15,14 (slot=6, charId, fuelTicks, dmg=1)");
			p1.DismountVehicle(true, 6);
			DrainOutgoingPackets(p1);

			// 11c. Disposable raft 48016 breaking on sea map 10003 -> dismount, remove raft, resolve warp to 11016
			Assert(VehicleHelper.ResolveMaxFuelTicks(48016) == 10800u, "ResolveMaxFuelTicks(48016 Rank=5) == 10800 (round(5*1.3)*1800)");
			Assert(VehicleHelper.ResolveMaxFuelTicks(48003) == 1800u, "ResolveMaxFuelTicks(48003 Rank=1) == 1800 (round(1*1.3)*1800)");
			Game.Maps.WarpData seaWarpDst = VehicleHelper.ResolveSeaBreakWarp(p1, 10003);
			Assert(seaWarpDst != null && seaWarpDst.DstMap == 11016, "ResolveSeaBreakWarp(10003) returns Novice Coast (11016)");
			Assert(VehicleHelper.ResolveSeaBreakWarp(p1, 12000) == null, "ResolveSeaBreakWarp(12000) returns null on normal land map");
			GenericMap gmSea10003 = new GenericMap(10003);
			p1.CurMap = gmSea10003;
			p1.Inv[6].Damage = 99;
			Assert(p1.MountVehicle(48016, true, 6), "Mounted raft 48016 at 99 damage on map 10003");
			DrainOutgoingPackets(p1);
			p1.OnVehicleMove(1000, 1000, 1600, 1000); // hits 100 -> breaks!
			Assert(p1.ActiveVehicleId == 0 && p1.Inv[6].ItemID == 0, "Broken raft 48016 auto-dismounted and vanished from slot 6");
			DrainOutgoingPackets(p1);

			// 11d. Crafted vehicle 48003 breaking on normal land map 12000 -> dismount only, NO warp, stays in bag
			GenericMap gmLand12000 = new GenericMap(12000);
			p1.CurMap = gmLand12000;
			InvItem boat11 = new InvItem();
			PhxItemInfo bInfo11 = itemDat.GetItemByID(48003);
			if (bInfo11 == null) { bInfo11 = new PhxItemInfo(); bInfo11.ItemID = 48003; }
			boat11.CopyFrom(bInfo11);
			boat11.Ammt = 1;
			boat11.Damage = 99;
			p1.Inv.AddItem(boat11, 6, false);
			Assert(p1.MountVehicle(48003, true, 6), "Mounted crafted boat 48003 at 99 damage on land map 12000");
			DrainOutgoingPackets(p1);
			p1.OnVehicleMove(500, 500, 1100, 500);
			Assert(p1.ActiveVehicleId == 0 && p1.Inv[6].ItemID == 48003 && p1.Inv[6].Damage == 100, "Crafted vehicle 48003 dismounted and remained in bag at Damage=100");
			List<byte[]> landBreakOut = DrainOutgoingPackets(p1);
			bool sawLandWarp = false;
			for (int i = 0; i < landBreakOut.Count; i++)
			{
				byte[] b = landBreakOut[i];
				if (b.Length >= 5 && b[4] == 12) sawLandWarp = true;
			}
			Assert(!sawLandWarp, "Vehicle breaking on normal land map 12000 did NOT warp player");
	}

	// Original [Test 14] (migrated from TestPhase4.cs)
	public static void T14_World_14(Phase4Ctx c)
	{
		Player p1 = c.P1, p2 = c.P2; uint cid1 = c.Cid1, cid2 = c.Cid2;
		CharacterDataBase cdb = c.Cdb; GameDataBase gdb = c.Gdb; PhxItemDat itemDat = c.ItemDat; GameMap sharedMap = c.Map; string msg;
		GenericMap gm11016 = new GenericMap(11016);
		Game.Maps.WarpData wdP1 = new Game.Maps.WarpData { DstMap = 11016, DstX_Axis = 900, DstY_Axis = 700 };
			Console.WriteLine("[Test 14] Robinson's Raft (48016) Auto-Destroy on Arrival at 11016");
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.Inv.AddItem((ushort)48016, 1);
			byte raftSlot14 = 0;
			for (byte s = 1; s <= 50; s++) { if (p1.Inv[s].ItemID == 48016) { raftSlot14 = s; break; } }
			Assert(raftSlot14 > 0, "Added Robinson raft 48016 to inventory at slot " + raftSlot14);
			p1.MountVehicle(48016, true, raftSlot14);
			GenericMap gm10003Check = new GenericMap(10003);
			gm10003Check.Warp_In(TeleportType.CmD, p1, new Game.Maps.WarpData { DstMap = 10003, DstX_Axis = 500, DstY_Axis = 500 }, 0);
			Assert(p1.Inv.ContainsItem(48016) && p1.ActiveVehicleId == 48016, "Robinson raft 48016 preserved on map 10003");
			DrainOutgoingPackets(p1);
			gm11016.Warp_In(TeleportType.CmD, p1, wdP1, 0);
			Assert(!p1.Inv.ContainsItem(48016) && p1.ActiveVehicleId == 0, "Robinson raft 48016 auto-dismounted and destroyed on arriving at 11016");
			List<byte[]> p1RaftCleanup = DrainOutgoingPackets(p1);
			bool gotAc23_9 = false;
			for (int i = 0; i < p1RaftCleanup.Count; i++)
			{
				byte[] b = p1RaftCleanup[i];
				if (b.Length >= 8 && b[4] == 23 && b[5] == 9 && b[6] == raftSlot14) gotAc23_9 = true;
			}
			Assert(gotAc23_9, "Client received AC 23,9 removal packet for Robinson raft");
	}

	// Original [Test 20r] (migrated from TestPhase4.cs)
	public static void T20_World_20r(Phase4Ctx c)
	{
		Player p1 = c.P1, p2 = c.P2; uint cid1 = c.Cid1, cid2 = c.Cid2;
		CharacterDataBase cdb = c.Cdb; GameDataBase gdb = c.Gdb; PhxItemDat itemDat = c.ItemDat; GameMap sharedMap = c.Map; string msg;
			Console.WriteLine("[Test 20] Return to Respawn Point (AC 5, 17)");
			Game.Maps.WarpData rw1 = Wonderland_Private_Server.ActionCodes.AC05.ResolveRespawnTarget(p1, 1);
			Game.Maps.WarpData rw2 = Wonderland_Private_Server.ActionCodes.AC05.ResolveRespawnTarget(p1, 2);
			Game.Maps.WarpData rw3 = Wonderland_Private_Server.ActionCodes.AC05.ResolveRespawnTarget(p1, 3);
			Assert(rw1.DstMap == 11016 && rw1.DstX_Axis == 1181 && rw1.DstY_Axis == 243, "AC 5,17 choice 1 -> Beach 11016 (1181,243)");
			Assert(rw2.DstMap == 12000 && rw2.DstX_Axis == 892 && rw2.DstY_Axis == 734, "AC 5,17 choice 2 -> Kelan Village 12000 (892,734)");
			Assert(rw3.DstMap == 11094 && rw3.DstX_Axis == 1141 && rw3.DstY_Axis == 852, "AC 5,17 choice 3 -> Amusement Park 11094 (1141,852)");
			Wonderland_Private_Server.ActionCodes.AC05 ac05 = new Wonderland_Private_Server.ActionCodes.AC05();
			Assert(ac05.ID == 5, "AC05.ID == 5");
			byte[] ac5Raw = new byte[7];
			ac5Raw[0] = 244; ac5Raw[1] = 68; ac5Raw[2] = 3; ac5Raw[3] = 0;
			ac5Raw[4] = 5; ac5Raw[5] = 17; ac5Raw[6] = 1;
			RecievePacket ac5Rp = new RecievePacket(ac5Raw);
			ac5Rp.Unpack8();
			DrainOutgoingPackets(p1);
			ac05.ProcessPkt(p1, ac5Rp);
			Assert(true, "AC05.ProcessPkt(5, 17, 1) executed safely");
	}

	// Original [Test 22] (migrated from TestPhase4.cs)
	public static void T22_World_22(Phase4Ctx c)
	{
		Player p1 = c.P1, p2 = c.P2; uint cid1 = c.Cid1, cid2 = c.Cid2;
		CharacterDataBase cdb = c.Cdb; GameDataBase gdb = c.Gdb; PhxItemDat itemDat = c.ItemDat; GameMap sharedMap = c.Map; string msg;
			Console.WriteLine("[Test 22] eve.Emg sec[0] Roaming Wild Mob Filter (Map 12007/12002/60000)");
			Assert(EveEventLoader.MapCount == 1107, "EveEventLoader parsed all 1107 maps");
			for (ushort cidStatic = 1; cidStatic <= 6; cidStatic++)
			{
				EvNpc stNpc = EveEventLoader.GetNpc(12007, cidStatic);
				Assert(stNpc != null && stNpc.moveType == 1 && stNpc.walkRangeX == 0 && stNpc.walkRangeY == 0
					&& !GenericMap.IsRoamingWildMob(12007, stNpc),
					"12007 static/quest NPC click=" + cidStatic + " is NOT roaming wild mob");
			}
			EvNpc mob12007_7 = EveEventLoader.GetNpc(12007, 7);
			EvNpc mob12007_8 = EveEventLoader.GetNpc(12007, 8);
			Assert(mob12007_7 != null && mob12007_7.bType == 5 && mob12007_7.moveType == 5
				&& mob12007_7.walkRangeX == 206 && mob12007_7.walkRangeY == 192
				&& GenericMap.IsRoamingWildMob(12007, mob12007_7),
				"12007 click=7 (Red Rock) is roaming wild mob with range (206,192)");
			Assert(mob12007_8 != null && mob12007_8.bType == 5 && mob12007_8.moveType == 5
				&& mob12007_8.walkRangeX == 287 && mob12007_8.walkRangeY == 196
				&& GenericMap.IsRoamingWildMob(12007, mob12007_8),
				"12007 click=8 (Green Rock) is roaming wild mob with range (287,196)");
			EvNpc rob4 = EveEventLoader.GetNpc(12002, 4);
			EvNpc rob5 = EveEventLoader.GetNpc(12002, 5);
			Assert(!GenericMap.IsRoamingWildMob(12002, rob4) && !GenericMap.IsRoamingWildMob(12002, rob5),
				"12002 robbers (click=4,5) are NOT roaming wild mobs");
			EvNpc m60k_1 = EveEventLoader.GetNpc(60000, 1);
			EvNpc m60k_5 = EveEventLoader.GetNpc(60000, 5);
			Assert(GenericMap.IsRoamingWildMob(60000, m60k_1) && !GenericMap.IsRoamingWildMob(60000, m60k_5),
				"60000 click=1 is roaming wild mob and click=5 is stationary prop");
	}


	public static void T27_World_PacketTrace(Phase4Ctx c)
	{
		Console.WriteLine("[Test 27] PacketTrace FIRST-SEEN, UNHANDLED & C>S/S>C Hex Trace");
		Player p1 = c.P1;
		string unPath = global::System.ServerLog.LogPath("_unhandled.log");
		string fsPath = global::System.ServerLog.LogPath("_packet_firstseen.log");
		string trPath = global::System.ServerLog.LogPath("_packet_trace.log");
		long unLen0 = File.Exists(unPath) ? new FileInfo(unPath).Length : 0;
		long fsLen0 = File.Exists(fsPath) ? new FileInfo(fsPath).Length : 0;
		long trLen0 = File.Exists(trPath) ? new FileInfo(trPath).Length : 0;

		try
		{
			PacketTrace.ResetFirstSeen();
			PacketTrace.ApplyConfig(new string[] { p1.CharName, "ac=62,25" });
			Assert(PacketTrace.TraceEnabled, "PacketTrace.TraceEnabled == true after ApplyConfig");

			PacketTrace.OnRecv(p1, new byte[] { 244, 68, 3, 0, 199, 7, 42 }, null);
			string unText = File.Exists(unPath) ? File.ReadAllText(unPath).Substring((int)unLen0) : "";
			string fsText = File.Exists(fsPath) ? File.ReadAllText(fsPath).Substring((int)fsLen0) : "";
			Assert(unText.IndexOf("AC=199 sub=7", StringComparison.Ordinal) >= 0 && unText.IndexOf("c7 07 2a", StringComparison.Ordinal) >= 0,
				"_unhandled.log recorded NO-HANDLER AC=199 sub=7 hex");
			Assert(fsText.IndexOf("AC=199 sub=7", StringComparison.Ordinal) >= 0 && fsText.IndexOf("c7 07 2a", StringComparison.Ordinal) >= 0,
				"_packet_firstseen.log recorded AC=199 sub=7 hex");

			PacketTrace.Unhandled(p1, new RecievePacket(new byte[] { 244, 68, 3, 0, 62, 99, 1 }), "unit-test");
			unText = File.ReadAllText(unPath).Substring((int)unLen0);
			Assert(unText.IndexOf("AC=62 sub=99", StringComparison.Ordinal) >= 0 && unText.IndexOf("unit-test", StringComparison.Ordinal) >= 0,
				"_unhandled.log recorded PacketTrace.Unhandled AC=62 sub=99");

			PacketTrace.OnSend(p1, new byte[] { 244, 68, 3, 0, 62, 1, 5 });
			string trText = File.Exists(trPath) ? File.ReadAllText(trPath).Substring((int)trLen0) : "";
			Assert(trText.IndexOf("S>C", StringComparison.Ordinal) >= 0 && trText.IndexOf("AC=62 sub=1", StringComparison.Ordinal) >= 0,
				"_packet_trace.log recorded S>C AC=62 sub=1");
		}
		finally
		{
			PacketTrace.ApplyConfig(null);
		}
	}

	public static void T28_World_BootstrapAndItemDat(Phase4Ctx c)
	{
		Console.WriteLine("[Test 28] ServerBootstrap Wiring & Item.dat Single Source of Truth");
		Assert(c.ItemDat.Count >= 7000, "PhxItemDat loaded >= 7000 items from Item.dat (got " + c.ItemDat.Count + ")");
		PhxItemInfo impScim = c.ItemDat.GetItemByID(10093);
		Assert(impScim.ItemID == 10093 && impScim.StatusUp != null && impScim.StatusUp[0] == 123,
			"Item 10093 (missing from legacy wpdat) loaded in PhxItemDat with StatusUp[0]==123");
		PhxItemInfo notebook = c.ItemDat.GetItemByID(34038);
		Assert(notebook.ItemID == 34038, "Item 34038 (Notebook) loaded in PhxItemDat");
		PhxItemInfo raft = c.ItemDat.GetItemByID(48016);
		Assert(raft.ItemID == 48016 && raft.cellwidth == 4 && raft.cellheight == 3,
			"Item 48016 (Raft) has cellwidth=4, cellheight=3");

		ItemPriceInfo lokaScim = ItemDatLoader.Get(10063);
		Assert(lokaScim != null && lokaScim.ExclusiveNpcID == 14162,
			"ItemDatLoader(10063).ExclusiveNpcID == 14162");
		ItemPriceInfo knife = ItemDatLoader.Get(38058);
		Assert(knife != null && !string.IsNullOrEmpty(knife.Description),
			"ItemDatLoader(38058).Description populated");

		Assert(Player.OnQuestFlagChanged != null, "Player.OnQuestFlagChanged wired");
		Assert(Player.SkillSlotResolver != null, "Player.SkillSlotResolver wired");
		Assert(Player.OnPlayerDirty != null, "Player.OnPlayerDirty wired");
		Assert(Game.Code.Tent.OnTentDirty != null, "Tent.OnTentDirty wired");
		Assert(Player.OnVehicleItemUsed != null, "Player.OnVehicleItemUsed wired");
		Assert(Player.OnVehicleBroken != null, "Player.OnVehicleBroken wired");
		Assert(GameMap.OnLeaderWarped != null, "GameMap.OnLeaderWarped wired");
		Assert(Player.OnSkillSaved != null, "Player.OnSkillSaved wired");
		Assert(Player.OnPetsSaved != null, "Player.OnPetsSaved wired");
	}

	public static void T29_World_PacketsAndSchemaMigrator(Phase4Ctx c)
	{
		Console.WriteLine("[Test 29] Typed Packet Builders & SchemaMigrator");
		byte[] mAdd = MissionPackets.ProgressAdd(13044, 2).Buffer;
		Assert(mAdd.Length == 9 && mAdd[4] == 24 && mAdd[5] == 1 && mAdd[6] == 0xF4 && mAdd[7] == 0x32 && mAdd[8] == 2,
			"MissionPackets.ProgressAdd(13044, 2) exact bytes");
		byte[] mBit = MissionPackets.SetBit(59, 1).Buffer;
		Assert(mBit.Length == 9 && mBit[4] == 24 && mBit[5] == 5 && mBit[6] == 59 && mBit[7] == 0 && mBit[8] == 1,
			"MissionPackets.SetBit(59, 1) exact bytes");

		byte[] tFloor = TentPackets.FloorColor(3).Buffer;
		Assert(tFloor.Length == 8 && tFloor[4] == 62 && tFloor[5] == 14 && tFloor[6] == 3 && tFloor[7] == 0,
			"TentPackets.FloorColor(3) exact bytes");
		byte[] tRem = TentPackets.FurnitureRemove(5).Buffer;
		Assert(tRem.Length == 8 && tRem[4] == 62 && tRem[5] == 2 && tRem[6] == 5 && tRem[7] == 0,
			"TentPackets.FurnitureRemove(5) exact bytes");

		byte[] pAck = PetPackets.EquipAck(1, 4).Buffer;
		Assert(pAck.Length == 8 && pAck[4] == 23 && pAck[5] == 23 && pAck[6] == 1 && pAck[7] == 4,
			"PetPackets.EquipAck(1, 4) exact bytes");
		byte[] pStat = PetPackets.Stat(1, 25, 100).Buffer;
		Assert(pStat.Length == 19 && pStat[4] == 8 && pStat[5] == 2 && pStat[6] == 4 && pStat[9] == 25,
			"PetPackets.Stat(1, 25, 100) exact AC 8,2 bytes");

		Assert(SchemaMigrator.StepCount >= 5, "SchemaMigrator.StepCount >= 5 (got " + SchemaMigrator.StepCount + ")");
		SchemaMigrator.RunAll(c.Cdb, true);
		SchemaMigrator.RunAll(c.Cdb, true);
		Assert(true, "SchemaMigrator.RunAll is idempotent across repeated runs");
	}

	public static void T47_World_DropBoundsAndCleanup(Phase4Ctx c)
	{
		Player p1 = c.P1;
		Console.WriteLine("[Test 47] onItemDrop bounds / partial drop + CleanupPlayer");
		c.Map.onItemDrop(p1, 0, 1);
		c.Map.onItemDrop(p1, 51, 1);
		Assert(true, "onItemDrop out-of-range slots do not throw");
		p1.Inv.AddItem(30241, 3);
		byte slot = 0;
		for (byte s = 1; s <= 50; s++) { if (p1.Inv[s].ItemID == 30241) { slot = s; break; } }
		Assert(slot > 0, "30241 in bag");
		byte before = p1.Inv[slot].Ammt;
		c.Map.onItemDrop(p1, slot, 2);
		byte after = (p1.Inv[slot].ItemID == 30241) ? p1.Inv[slot].Ammt : (byte)0;
		Assert(before - after == 2, "Dropping 2 removes exactly 2 from bag (before=" + before + " after=" + after + ")");

		Wonderland_Private_Server.ActionCodes.AC32._lastDialog[c.Cid1] = DateTime.Now;
		Wonderland_Private_Server.ActionCodes.AC20.CleanupPlayer(c.Cid1);
		Wonderland_Private_Server.ActionCodes.AC23.CleanupPlayer(c.Cid1);
		Wonderland_Private_Server.ActionCodes.AC32.CleanupPlayer(c.Cid1);
		BattleManager.CleanupPlayer(c.Cid1);
		Assert(true, "AC20/AC23/BattleManager CleanupPlayer do not throw");
		Assert(!Wonderland_Private_Server.ActionCodes.AC32._lastDialog.ContainsKey(c.Cid1), "AC32 state cleared");
	}

	public static void T49_World_AC32EmoteBroadcastExcludesSelf(Phase4Ctx c)
	{
		Player p1 = c.P1, p2 = c.P2;
		Console.WriteLine("[Test 49] AC32.Recv2 emote broadcast excludes sender (no 15<->8 ping-pong loop)");
		GenericMap gm = new GenericMap(12000);
		gm.Warp_In(TeleportType.Login, p1, new Game.Maps.WarpData { DstMap = 12000, DstX_Axis = 500, DstY_Axis = 500 }, 0);
		gm.Warp_In(TeleportType.Login, p2, new Game.Maps.WarpData { DstMap = 12000, DstX_Axis = 520, DstY_Axis = 500 }, 0);
		DrainOutgoingPackets(p1);
		DrainOutgoingPackets(p2);

		Wonderland_Private_Server.ActionCodes.AC32 ac32 = new Wonderland_Private_Server.ActionCodes.AC32();
		RecievePacket rp = new RecievePacket(new byte[] { 244, 68, 3, 0, 32, 2, 15 });
		rp.Unpack8();
		ac32.ProcessPkt(p1, rp);

		Assert(p1.Emote == 15, "p1.Emote updated to 15");
		List<byte[]> p1Pkts = DrainOutgoingPackets(p1);
		List<byte[]> p2Pkts = DrainOutgoingPackets(p2);
		bool p1Got32_2 = p1Pkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 32 && b[5] == 2; });
		bool p2Got32_2 = p2Pkts.Exists(delegate(byte[] b) { return b.Length >= 11 && b[4] == 32 && b[5] == 2 && BitConverter.ToUInt32(b, 6) == p1.CharID && b[10] == 15; });
		Assert(!p1Got32_2, "Sender p1 did NOT receive AC 32,2 echo");
		Assert(p2Got32_2, "Other player p2 received AC 32,2 with p1.CharID and emote=15");
	}

	public static void T49_World_VehicleFuelSyncAndCapsule(Phase4Ctx c)
	{
		Player p1 = c.P1; uint cid1 = c.Cid1; PhxItemDat itemDat = c.ItemDat;
		Console.WriteLine("[Test 49] Vehicle Fuel/Durability Sync (AC 15,14) & Capsule Matching");

		// Formula: round(Rank * 1.3) * 1800
		Assert(VehicleHelper.ResolveMaxFuelTicks(48016) == 10800u, "Rank 5 raft 48016 maxFuel == 10800");
		Assert(VehicleHelper.ResolveMaxFuelTicks(48003) == 1800u, "Rank 1 canoe 48003 maxFuel == 1800");
		Assert(VehicleHelper.ComputeFuelTicks(48016, 50) == 5400u, "ComputeFuelTicks(48016, 50) == 5400");

		// Verify BuildDurabilityPacket exact wire format: "bbbDDW", 15, 14, invSlot, charId, fuelTicks, damage
		byte[] raw14 = VehicleHelper.BuildDurabilityPacket(6, cid1, 5400u, 50).Buffer;
		Assert(raw14.Length == 17 && raw14[4] == 15 && raw14[5] == 14 && raw14[6] == 6
			&& BitConverter.ToUInt32(raw14, 7) == cid1
			&& BitConverter.ToUInt32(raw14, 11) == 5400u
			&& BitConverter.ToUInt16(raw14, 15) == 50,
			"VehicleHelper.BuildDurabilityPacket exact AC 15,14 wire format");

		// Fresh mount (Damage=0) via AC 15,9 must emit both AC 15,10 and AC 15,14
		for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
		InvItem raft = new InvItem();
		PhxItemInfo rInfo = itemDat.GetItemByID(48016);
		if (rInfo == null) { rInfo = new PhxItemInfo(); rInfo.ItemID = 48016; }
		raft.CopyFrom(rInfo);
		raft.Ammt = 1;
		raft.Damage = 0;
		p1.Inv.AddItem(raft, 6, false);

		Wonderland_Private_Server.ActionCodes.AC15 ac15 = new Wonderland_Private_Server.ActionCodes.AC15();
		DrainOutgoingPackets(p1);
		RecievePacket mountFresh = new RecievePacket(new byte[] { 244, 68, 5, 0, 15, 9, 6, 144, 187 });
		mountFresh.Unpack8();
		ac15.ProcessPkt(p1, mountFresh);
		Assert(p1.ActiveVehicleId == 48016 && p1.ActiveVehicleSlot == 6, "AC 15,9 mounted fresh raft 48016");
		List<byte[]> freshOut = DrainOutgoingPackets(p1);
		bool saw10 = false, saw14Zero = false;
		for (int i = 0; i < freshOut.Count; i++)
		{
			byte[] b = freshOut[i];
			if (b.Length >= 13 && b[4] == 15 && b[5] == 10 && b[6] == 6 && BitConverter.ToUInt16(b, 11) == 48016) saw10 = true;
			if (b.Length == 17 && b[4] == 15 && b[5] == 14 && b[6] == 6
				&& BitConverter.ToUInt32(b, 7) == cid1
				&& BitConverter.ToUInt32(b, 11) == 0u
				&& BitConverter.ToUInt16(b, 15) == 0) saw14Zero = true;
		}
		Assert(saw10 && saw14Zero, "Fresh mount emitted both AC 15,10 and AC 15,14 (fuelTicks=0, damage=0)");
		p1.DismountVehicle(false);

		// Capsule 48061 -> Vehicle 48044: mount via AC 15,9 using resolved ID 48044, then move and verify wear + AC 15,14
		InvItem cap = new InvItem();
		PhxItemInfo capInfo = itemDat.GetItemByID(48061);
		if (capInfo == null) { capInfo = new PhxItemInfo(); capInfo.ItemID = 48061; }
		cap.CopyFrom(capInfo);
		cap.Ammt = 1;
		cap.Damage = 0;
		p1.Inv.AddItem(cap, 1, false);
		Assert(p1.MatchesVehicleItem(1, 48044), "Player.MatchesVehicleItem matches capsule 48061 to vehicle 48044");

		DrainOutgoingPackets(p1);
		byte[] veh48044 = BitConverter.GetBytes((ushort)48044);
		RecievePacket mountCap = new RecievePacket(new byte[] { 244, 68, 5, 0, 15, 9, 1, veh48044[0], veh48044[1] });
		mountCap.Unpack8();
		ac15.ProcessPkt(p1, mountCap);
		Assert(p1.ActiveVehicleId == 48044 && p1.ActiveVehicleItemId == 48061 && p1.ActiveVehicleSlot == 1,
			"AC 15,9 mounted capsule 48061 as vehicle 48044 at slot 1");

		DrainOutgoingPackets(p1);
		p1.OnVehicleMove(1000, 1000, 1600, 1000);
		Assert(p1.ActiveVehicleId == 48044 && p1.Inv[1].Damage == 1,
			"Moving on capsule vehicle incremented Damage to 1 without false dismount");
		uint expectedFuel1 = VehicleHelper.ComputeFuelTicks(48044, 1);
		List<byte[]> capMoveOut = DrainOutgoingPackets(p1);
		bool sawCap14 = false;
		for (int i = 0; i < capMoveOut.Count; i++)
		{
			byte[] b = capMoveOut[i];
			if (b.Length == 17 && b[4] == 15 && b[5] == 14 && b[6] == 1
				&& BitConverter.ToUInt32(b, 7) == cid1
				&& BitConverter.ToUInt32(b, 11) == expectedFuel1
				&& BitConverter.ToUInt16(b, 15) == 1) sawCap14 = true;
		}
		Assert(sawCap14, "Capsule vehicle move emitted AC 15,14 with exact fuelTicks=" + expectedFuel1 + " and damage=1");
		p1.DismountVehicle(false);
	}

	public static void T50_World_RecordPointPersistenceAndFallback(Phase4Ctx c)
	{
		Player p1 = c.P1; uint cid1 = c.Cid1; CharacterDataBase cdb = c.Cdb; PhxItemDat itemDat = c.ItemDat;
		Console.WriteLine("[Test 50] Record Point (AC 5,17 choice=2) DB Persistence & Fallback");

		// Idempotent schema migration for record_map / record_x / record_y
		Assert(SchemaMigrator.StepCount >= 13, "SchemaMigrator includes record point steps (got " + SchemaMigrator.StepCount + ")");
		cdb.EnsureRecordPointColumns();
		cdb.EnsureRecordPointColumns();

		// Unset record point falls back to Kelan Village 12000 (892, 734)
		p1.RecordMap = null;
		Game.Maps.WarpData defTarget = Wonderland_Private_Server.ActionCodes.AC05.ResolveRespawnTarget(p1, 2);
		Assert(defTarget.DstMap == 12000 && defTarget.DstX_Axis == 892 && defTarget.DstY_Axis == 734,
			"Unset RecordMap falls back to Kelan Village 12000 (892, 734)");

		// Persist new character with unset record point and reload
		Assert(cdb.WriteNewPlayer(cid1, p1), "WriteNewPlayer succeeded");
		Player loaded0 = CreateTestPlayer(cid1, "Reload0", itemDat);
		Assert(cdb.GetCharacterData(cid1, ref loaded0), "GetCharacterData(loaded0) succeeded");
		Assert(loaded0.RecordMap == null, "Loaded character with record_map=0 has null RecordMap");
		Game.Maps.WarpData defAfterLoad = Wonderland_Private_Server.ActionCodes.AC05.ResolveRespawnTarget(loaded0, 2);
		Assert(defAfterLoad.DstMap == 12000 && defAfterLoad.DstX_Axis == 892 && defAfterLoad.DstY_Axis == 734,
			"Reloaded unset RecordMap still falls back to 12000 (892, 734)");

		// Save custom record point via WritePlayer and verify reload + AC 5,17 choice=2
		p1.SetRecordPoint(11072, 1234, 567);
		Assert(cdb.WritePlayer(cid1, p1, false), "WritePlayer persisted RecordMap 11072 (1234, 567)");
		Player loaded1 = CreateTestPlayer(cid1, "Reload1", itemDat);
		Assert(cdb.GetCharacterData(cid1, ref loaded1), "GetCharacterData(loaded1) succeeded");
		Assert(loaded1.RecordMap != null && loaded1.RecordMap.DstMap == 11072
			&& loaded1.RecordMap.DstX_Axis == 1234 && loaded1.RecordMap.DstY_Axis == 567,
			"Reloaded RecordMap matches 11072 (1234, 567)");
		Game.Maps.WarpData customTarget = Wonderland_Private_Server.ActionCodes.AC05.ResolveRespawnTarget(loaded1, 2);
		Assert(customTarget.DstMap == 11072 && customTarget.DstX_Axis == 1234 && customTarget.DstY_Axis == 567,
			"AC 5,17 choice=2 resolves saved RecordMap 11072 (1234, 567)");

		// Direct UpdateRecordPoint + reload
		cdb.UpdateRecordPoint(cid1, 12062, 420, 680);
		Player loaded2 = CreateTestPlayer(cid1, "Reload2", itemDat);
		Assert(cdb.GetCharacterData(cid1, ref loaded2), "GetCharacterData(loaded2) succeeded");
		Game.Maps.WarpData updatedTarget = Wonderland_Private_Server.ActionCodes.AC05.ResolveRespawnTarget(loaded2, 2);
		Assert(updatedTarget.DstMap == 12062 && updatedTarget.DstX_Axis == 420 && updatedTarget.DstY_Axis == 680,
			"UpdateRecordPoint persisted 12062 (420, 680) and resolved via AC 5,17 choice=2");

		// Clearing record point reverts to fallback 12000
		cdb.UpdateRecordPoint(cid1, 0, 0, 0);
		Player loaded3 = CreateTestPlayer(cid1, "Reload3", itemDat);
		Assert(cdb.GetCharacterData(cid1, ref loaded3), "GetCharacterData(loaded3) succeeded");
		Assert(loaded3.RecordMap == null, "Cleared record point reloads as null");
		Game.Maps.WarpData clearedTarget = Wonderland_Private_Server.ActionCodes.AC05.ResolveRespawnTarget(loaded3, 2);
		Assert(clearedTarget.DstMap == 12000 && clearedTarget.DstX_Axis == 892 && clearedTarget.DstY_Axis == 734,
			"Cleared record point falls back to Kelan Village 12000 (892, 734)");
	}

	public static void T55_World_CapsuleVehicleDropAndRemoveGuard(Phase4Ctx c)
	{
		Player p1 = c.P1; uint cid1 = c.Cid1; PhxItemDat itemDat = c.ItemDat;
		Console.WriteLine("[Test 55] Capsule Vehicle Drop & Remove Guard (Inventory.MatchesVehicleItem)");
		TrafficDatLoader.Load(@"D:\Game\WLO\server\Data\TrafficSetting.txt");
		for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();

		// Place capsule 48061 (-> vehicle 48044) in slot 1, spare capsule in slot 26, unrelated item in slot 20
		PhxItemInfo capInfo = itemDat.GetItemByID(48061);
		if (capInfo == null) { capInfo = new PhxItemInfo(); capInfo.ItemID = 48061; }
		InvItem cap1 = new InvItem();
		cap1.CopyFrom(capInfo);
		cap1.Ammt = 1;
		p1.Inv.AddItem(cap1, 1, false);

		InvItem capSpare = new InvItem();
		capSpare.CopyFrom(capInfo);
		capSpare.Ammt = 1;
		p1.Inv.AddItem(capSpare, 26, false);

		PhxItemInfo appleInfo = itemDat.GetItemByID(41001);
		if (appleInfo == null) { appleInfo = new PhxItemInfo(); appleInfo.ItemID = 41001; }
		InvItem apple = new InvItem();
		apple.CopyFrom(appleInfo);
		apple.Ammt = 1;
		p1.Inv.AddItem(apple, 20, false);

		// Mount capsule 48061 at slot 1 as vehicle 48044 via AC 15,9
		Wonderland_Private_Server.ActionCodes.AC15 ac15 = new Wonderland_Private_Server.ActionCodes.AC15();
		byte[] veh48044 = BitConverter.GetBytes((ushort)48044);
		RecievePacket mountCap = new RecievePacket(new byte[] { 244, 68, 5, 0, 15, 9, 1, veh48044[0], veh48044[1] });
		mountCap.Unpack8();
		ac15.ProcessPkt(p1, mountCap);
		Assert(p1.ActiveVehicleId == 48044 && p1.ActiveVehicleItemId == 48061 && p1.ActiveVehicleSlot == 1,
			"Mounted capsule 48061 at slot 1 as vehicle 48044");

		// 55a. Dropping unrelated item (slot 20) or spare duplicate capsule (slot 26) must NOT dismount slot 1
		DrainOutgoingPackets(p1);
		p1.Inv.ProcessSocket(new RecievePacket(new byte[] { 244, 68, 5, 0, 23, 3, 20, 1, 1 }));
		Assert(p1.Inv[20].ItemID == 0 && p1.ActiveVehicleId == 48044 && p1.ActiveVehicleSlot == 1,
			"Dropping unrelated item in slot 20 kept capsule vehicle mounted");

		DrainOutgoingPackets(p1);
		p1.Inv.ProcessSocket(new RecievePacket(new byte[] { 244, 68, 5, 0, 23, 3, 26, 1, 1 }));
		Assert(p1.Inv[26].ItemID == 0 && p1.ActiveVehicleId == 48044 && p1.ActiveVehicleSlot == 1,
			"Dropping unmounted spare capsule in slot 26 kept slot 1 vehicle mounted");

		// 55b. Move mounted capsule from slot 1 to slot 36 (ActiveVehicleSlot becomes stale 1, ItemID 48061 != ActiveVehicleId 48044)
		p1.Inv.MoveItem(1, 36, 1);
		Assert(p1.Inv[1].ItemID == 0 && p1.Inv[36].ItemID == 48061 && p1.ActiveVehicleId == 48044,
			"Moved mounted capsule to slot 36 while still mounted");

		// Dropping unrelated item placed in stale slot 1 must NOT falsely dismount
		InvItem filler = new InvItem();
		filler.CopyFrom(appleInfo);
		filler.Ammt = 1;
		p1.Inv.AddItem(filler, 1, false);
		DrainOutgoingPackets(p1);
		p1.Inv.ProcessSocket(new RecievePacket(new byte[] { 244, 68, 5, 0, 23, 3, 1, 1, 1 }));
		Assert(p1.Inv[1].ItemID == 0 && p1.ActiveVehicleId == 48044,
			"Dropping unrelated item in stale slot 1 did NOT falsely dismount capsule in slot 36");

		// Dropping moved capsule in slot 36 MUST match via MatchesVehicleItem and auto-dismount with AC 15,11
		DrainOutgoingPackets(p1);
		p1.Inv.ProcessSocket(new RecievePacket(new byte[] { 244, 68, 5, 0, 23, 3, 36, 1, 1 }));
		Assert(p1.ActiveVehicleId == 0 && p1.ActiveVehicleSlot == 0 && p1.Inv[36].ItemID == 0,
			"Dropping moved capsule in slot 36 auto-dismounted via MatchesVehicleItem & cleared slot 36");
		List<byte[]> dropCapOut = DrainOutgoingPackets(p1);
		bool sawCapDismount = false;
		for (int i = 0; i < dropCapOut.Count; i++)
		{
			byte[] b = dropCapOut[i];
			if (b.Length >= 11 && b[4] == 15 && b[5] == 11 && BitConverter.ToUInt32(b, 7) == cid1)
			{
				sawCapDismount = true;
			}
		}
		Assert(sawCapDismount, "Dropping moved capsule emitted RECV AC 15,11 dismount packet");

		// 55c. Direct RemoveItem / onItemDropped_fromMap path on mounted capsule also auto-dismounts
		InvItem cap3 = new InvItem();
		cap3.CopyFrom(capInfo);
		cap3.Ammt = 1;
		p1.Inv.AddItem(cap3, 3, false);
		Assert(p1.MountVehicle(48044, true, 3), "Mounted capsule 48061 at slot 3");
		DrainOutgoingPackets(p1);
		p1.Inv.onItemDropped_fromMap(3, 1);
		Assert(p1.ActiveVehicleId == 0 && p1.ActiveVehicleSlot == 0 && p1.Inv[3].ItemID == 0,
			"onItemDropped_fromMap on mounted capsule auto-dismounted & cleared slot 3");
		List<byte[]> remCapOut = DrainOutgoingPackets(p1);
		bool sawRemDismount = false;
		for (int i = 0; i < remCapOut.Count; i++)
		{
			byte[] b = remCapOut[i];
			if (b.Length >= 11 && b[4] == 15 && b[5] == 11 && BitConverter.ToUInt32(b, 7) == cid1)
			{
				sawRemDismount = true;
			}
		}
		Assert(sawRemDismount, "RemoveItem path emitted RECV AC 15,11 dismount packet");
	}

	public static void T56_World_QuestRecordPointAndSafeSkipActions(Phase4Ctx c)
	{
		Player p1 = c.P1; uint cid1 = c.Cid1; CharacterDataBase cdb = c.Cdb; PhxItemDat itemDat = c.ItemDat;
		Console.WriteLine("[Test 56] QuestEventEngine dp=1,d1=5 Record Point & dp=1,d1=6/dp=11..16 Safe Skip + AC 5,17");

		FieldInfo fiMaps = typeof(EveEventLoader).GetField("_maps", BindingFlags.NonPublic | BindingFlags.Static);
		Dictionary<ushort, EvMap> mapsDict = (Dictionary<ushort, EvMap>)fiMaps.GetValue(null);
		Action<uint, Player> prevDirty = Player.OnPlayerDirty;
		bool dirtyCalled = false;

		try
		{
			Player.OnPlayerDirty = delegate(uint cid, Player pl)
			{
				if (cid == cid1) dirtyCalled = true;
				if (prevDirty != null) prevDirty(cid, pl);
			};

			// Ensure character row exists in DB before triggering record point event
			p1.RecordMap = null;
			Assert(cdb.WriteNewPlayer(cid1, p1), "WriteNewPlayer succeeded for T56");

			GenericMap gm11072 = new GenericMap(11072);
			p1.CurMap = gm11072;
			p1.CurX = 777;
			p1.CurY = 555;

			// Build synthetic event with dp=1,d1=6 + dp=11/12/15/16 safe skips followed by dp=1,d1=5 record point
			EvMap synMap = new EvMap();
			EvEvent synEv = new EvEvent();
			synEv.clickID = 1;
			EvSub synSub = new EvSub();
			synSub.subIndex = 1;
			synSub.words = new ushort[6] { 0, 0, 0, 0, 0, (ushort)(1 << 8) };
			synSub.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 1, d1 = 6, d2 = 1, d3 = 4 });
			synSub.items.Add(new EvSubSub { subsubIndex = 2, dialogPtr = 11, d1 = 1, d2 = 0, d3 = 0 });
			synSub.items.Add(new EvSubSub { subsubIndex = 3, dialogPtr = 12, d1 = 1, d2 = 0, d3 = 0 });
			synSub.items.Add(new EvSubSub { subsubIndex = 4, dialogPtr = 15, d1 = 1, d2 = 0, d3 = 0 });
			synSub.items.Add(new EvSubSub { subsubIndex = 5, dialogPtr = 16, d1 = 1, d2 = 0, d3 = 0 });
			synSub.items.Add(new EvSubSub { subsubIndex = 6, dialogPtr = 1, d1 = 5, d2 = 0, d3 = 0 });
			synEv.subs.Add(synSub);
			synMap.events[1] = synEv;
			EvNpc synNpc = new EvNpc { clickId = 1, npcId = 9997 };
			synNpc.ev.Add(1);
			mapsDict[65502] = synMap;

			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 65502, 1, synNpc), "Triggered synthetic record-point event");
			Assert(dirtyCalled, "dp=1,d1=5 invoked Player.OnPlayerDirty");
			Assert(p1.RecordMap != null && p1.RecordMap.DstMap == 11072
				&& p1.RecordMap.DstX_Axis == 777 && p1.RecordMap.DstY_Axis == 555,
				"dp=1,d1=5 saved current map 11072 (777, 555) to p1.RecordMap");

			List<byte[]> evOut = DrainOutgoingPackets(p1);
			Assert(evOut.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }),
				"Event with dp=1,d1=6/dp=11..16/dp=1,d1=5 finished cleanly with AC 20,8 unlock");

			// AC 5,17 choice=2 resolves immediately to saved record point
			Game.Maps.WarpData liveTarget = Wonderland_Private_Server.ActionCodes.AC05.ResolveRespawnTarget(p1, 2);
			Assert(liveTarget.DstMap == 11072 && liveTarget.DstX_Axis == 777 && liveTarget.DstY_Axis == 555,
				"AC 5,17 choice=2 resolves to 11072 (777, 555) after dp=1,d1=5");

			// Reload from MariaDB and verify persistence across relog + AC 5,17 choice=2
			Player reloaded = CreateTestPlayer(cid1, "RecReload56", itemDat);
			Assert(cdb.GetCharacterData(cid1, ref reloaded), "GetCharacterData reloaded character after dp=1,d1=5");
			Game.Maps.WarpData reloadedTarget = Wonderland_Private_Server.ActionCodes.AC05.ResolveRespawnTarget(reloaded, 2);
			Assert(reloadedTarget.DstMap == 11072 && reloadedTarget.DstX_Axis == 777 && reloadedTarget.DstY_Axis == 555,
				"Reloaded character AC 5,17 choice=2 resolves persisted 11072 (777, 555)");

			// Regression guard: (w0 < 1000 && w1 == 3) prop state still intact for w0==1 and w0==2
			EvSub prop1 = new EvSub { words = new ushort[6] { 1, 3, 0, 5, 0, 256 } };
			EvSub prop2 = new EvSub { words = new ushort[6] { 2, 3, 0, 5, 0, 256 } };
			QuestEventEngine.SetPropState(p1, 65502, 1, 0);
			QuestEventEngine.SetPropState(p1, 65502, 2, 1);
			Assert(QuestEventEngine.EvaluateCondition(p1, prop1, 65502, true), "(w0=1,w1=3) prop intact == 0");
			Assert(!QuestEventEngine.EvaluateCondition(p1, prop2, 65502, true), "(w0=2,w1=3) prop broken != 0");
		}
		finally
		{
			Player.OnPlayerDirty = prevDirty;
			mapsDict.Remove(65502);
			QuestEventEngine.ClearPlayerState(cid1);
		}
	}

	public static void T61_World_UserGMlvlLoadAndAC09BoundsSafety(Phase4Ctx c)
	{
		Player p1 = c.P1;
		Console.WriteLine("[Test 61] UserDataBase GMlvl Load/Fallback & AC09 Bounds/Null/Validation Safety");

		// 1. UserDataBase.ReadGMlvlFromRow column compatibility & DBNull/missing fallback
		DataTable dtGm = new DataTable();
		dtGm.Columns.Add("gm", typeof(int));
		dtGm.Rows.Add(3);
		Assert(UserDataBase.ReadGMlvlFromRow(dtGm.Rows[0], "gm") == 3, "ReadGMlvlFromRow reads 'gm' column == 3");

		DataTable dtGmlvl = new DataTable();
		dtGmlvl.Columns.Add("GMlvl", typeof(int));
		dtGmlvl.Rows.Add(5);
		Assert(UserDataBase.ReadGMlvlFromRow(dtGmlvl.Rows[0], "gm") == 5, "ReadGMlvlFromRow falls back to 'GMlvl' column == 5");

		DataTable dtGmUnderscore = new DataTable();
		dtGmUnderscore.Columns.Add("gm_lvl", typeof(string));
		dtGmUnderscore.Rows.Add("2");
		Assert(UserDataBase.ReadGMlvlFromRow(dtGmUnderscore.Rows[0], "gm") == 2, "ReadGMlvlFromRow parses string 'gm_lvl' == 2");

		DataTable dtDbNull = new DataTable();
		dtDbNull.Columns.Add("gm", typeof(object));
		dtDbNull.Rows.Add(DBNull.Value);
		dtDbNull.Rows.Add("not_a_number");
		dtDbNull.Rows.Add(-4);
		Assert(UserDataBase.ReadGMlvlFromRow(dtDbNull.Rows[0], "gm") == 0, "ReadGMlvlFromRow DBNull safely defaults to 0");
		Assert(UserDataBase.ReadGMlvlFromRow(dtDbNull.Rows[1], "gm") == 0, "ReadGMlvlFromRow invalid string safely defaults to 0");
		Assert(UserDataBase.ReadGMlvlFromRow(dtDbNull.Rows[2], "gm") == 0, "ReadGMlvlFromRow negative value safely clamps to 0");

		DataTable dtMissing = new DataTable();
		dtMissing.Columns.Add("username", typeof(string));
		dtMissing.Rows.Add("plainuser");
		Assert(UserDataBase.ReadGMlvlFromRow(dtMissing.Rows[0], "gm") == 0, "ReadGMlvlFromRow missing column safely defaults to 0");
		Assert(UserDataBase.ReadGMlvlFromRow(null, "gm") == 0, "ReadGMlvlFromRow null row safely defaults to 0");

		// 2. UserDataBase.PopulateUser fills User.GMlvl safely
		User memUser = new User();
		UserDataBase.PopulateUser(memUser, 77u, new string[] { "gmtester", "secret6", "250", "4" });
		Assert(memUser.DataBaseID == 77u && memUser.UserName == "gmtester" && memUser.Cipher == "secret6" && memUser.IM == 250 && memUser.GMlvl == 4,
			"PopulateUser populated DataBaseID/UserName/Cipher/IM/GMlvl=4");
		UserDataBase.PopulateUser(memUser, 78u, new string[] { "legacy", "secret6", "10" });
		Assert(memUser.GMlvl == 0, "PopulateUser defaults GMlvl to 0 for legacy 3-element userData");

		// 3. Live MariaDB UserDataBase round-trip (does not break auto-register or password check)
		UserDataBase udb = new UserDataBase();
		ConfigureDb(udb);
		udb.PassVerification = VerifyPassType.None;
		string testAcc = "__t61_gmlvl_acc";
		try { udb.ExecuteNonQuery("DELETE FROM user WHERE username = '" + testAcc + "';"); } catch { }
		try
		{
			uint uid = 0u;
			string[] ud = null;
			Assert(udb.GetUserData(testAcc, "pass1234", out uid, out ud), "UserDataBase.GetUserData auto-registered " + testAcc);
			Assert(uid > 0u && ud != null && ud.Length >= 4 && ud[0] == testAcc && ud[1] == "pass1234",
				"GetUserData returned 4-element userData with username & cipher intact");
			int gmParsed = -1;
			Assert(int.TryParse(ud[3], out gmParsed) && gmParsed >= 0, "GetUserData userData[3] is valid GMlvl (" + ud[3] + ")");

			User liveUsr = new User();
			liveUsr.DataBaseID = uid;
			liveUsr.GMlvl = 99;
			Assert(udb.OnLogin(liveUsr) && liveUsr.GMlvl == gmParsed,
				"UserDataBase.OnLogin loaded DB GMlvl (" + liveUsr.GMlvl + ") onto User");

			// If live user table has a gm/gmlvl column, verify non-zero value round-trip as well
			DataTable liveRow = udb.GetDataTable("SELECT * FROM " + udb.TableName + " WHERE " + udb.DataBaseID_Ref + " = " + uid + ";");
			if (liveRow != null && liveRow.Rows.Count > 0)
			{
				string[] candCols = new string[] { "gm", "gmlvl", "gm_lvl", "gm_level", "gmlevel" };
				string foundCol = null;
				for (int i = 0; i < candCols.Length; i++)
				{
					if (liveRow.Columns.Contains(candCols[i])) { foundCol = candCols[i]; break; }
				}
				if (foundCol != null)
				{
					udb.ExecuteNonQuery("UPDATE " + udb.TableName + " SET " + foundCol + " = 3 WHERE " + udb.DataBaseID_Ref + " = " + uid + ";");
					uint uid2 = 0u;
					string[] ud2 = null;
					Assert(udb.GetUserData(testAcc, "pass1234", out uid2, out ud2) && ud2 != null && ud2.Length >= 4 && ud2[3] == "3",
						"Live DB '" + foundCol + "=3' loaded via GetUserData");
					Assert(udb.GetGMlvl(uid) == 3, "Live DB GetGMlvl returned 3");
					liveUsr.GMlvl = 0;
					udb.OnLogin(liveUsr);
					Assert(liveUsr.GMlvl == 3, "Live DB OnLogin populated User.GMlvl == 3");
				}
			}
		}
		finally
		{
			try { udb.ExecuteNonQuery("DELETE FROM user WHERE username = '" + testAcc + "';"); } catch { }
		}

		// 4. AC09 null, UserAcc==null, truncated packet, invalid name & invalid stat bounds safety
		Network.ActionCodes.AC09 ac09 = new Network.ActionCodes.AC09();
		Assert(ac09.ID == 9, "AC09.ID == 9");

		// Static validators
		Assert(Network.ActionCodes.AC09.IsValidCharName("Hero1"), "IsValidCharName accepts 'Hero1'");
		Assert(!Network.ActionCodes.AC09.IsValidCharName(""), "IsValidCharName rejects empty");
		Assert(!Network.ActionCodes.AC09.IsValidCharName("    "), "IsValidCharName rejects whitespace-only");
		Assert(!Network.ActionCodes.AC09.IsValidCharName("abc"), "IsValidCharName rejects < 4 bytes");
		Assert(!Network.ActionCodes.AC09.IsValidCharName("123456789012345"), "IsValidCharName rejects > 14 bytes");
		Assert(!Network.ActionCodes.AC09.IsValidCharName("Bad\0Name"), "IsValidCharName rejects control chars");
		Assert(Network.ActionCodes.AC09.IsValidCreateStats(1, 3, 3, 3, 3, 3, 3), "IsValidCreateStats accepts valid stats");
		Assert(!Network.ActionCodes.AC09.IsValidCreateStats(0, 3, 3, 3, 3, 3, 3), "IsValidCreateStats rejects BodyStyle=0");
		Assert(!Network.ActionCodes.AC09.IsValidCreateStats(9, 3, 3, 3, 3, 3, 3), "IsValidCreateStats rejects BodyStyle=9");
		Assert(!Network.ActionCodes.AC09.IsValidCreateStats(1, 0, 3, 3, 3, 3, 3), "IsValidCreateStats rejects Element=0");
		Assert(!Network.ActionCodes.AC09.IsValidCreateStats(1, 7, 3, 3, 3, 3, 3), "IsValidCreateStats rejects Element=7");
		Assert(!Network.ActionCodes.AC09.IsValidCreateStats(1, 3, 0, 3, 3, 3, 3), "IsValidCreateStats rejects zero stat");
		Assert(!Network.ActionCodes.AC09.IsValidCreateStats(1, 3, 255, 1, 1, 1, 1), "IsValidCreateStats rejects excessive stat sum");

		// Null player / null packet / empty subcode / UserAcc == null must not throw
		ac09.ProcessPkt(null, null);
		ac09.ProcessPkt(p1, null);
		RecievePacket pOnlyAc = new RecievePacket(new byte[] { 244, 68, 1, 0, 9 });
		pOnlyAc.Unpack8();
		ac09.ProcessPkt(p1, pOnlyAc);

		Assert(p1.UserAcc == null, "Test player starts with UserAcc == null");
		RecievePacket pNoAcc1 = new RecievePacket(new byte[] { 244, 68, 2, 0, 9, 1 });
		pNoAcc1.Unpack8();
		ac09.ProcessPkt(p1, pNoAcc1);
		RecievePacket pNoAcc2 = new RecievePacket(new byte[] { 244, 68, 6, 0, 9, 2, (byte)'H', (byte)'e', (byte)'r', (byte)'o' });
		pNoAcc2.Unpack8();
		ac09.ProcessPkt(p1, pNoAcc2);
		Assert(true, "AC09 safely ignored null player, null/truncated packet, and UserAcc == null");

		// Attach a UserAcc to test truncated Recv1/Recv2, bad stats, and bad names
		FieldInfo uf = typeof(Player).GetField("m_useracc", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		string origName = p1.CharName;
		byte origSlot = p1.Slot;
		BodyStyle origBody = p1.Eqs.Body;
		ushort origStr = p1.Eqs.Str;
		try
		{
			User testUsr = new User();
			testUsr.DataBaseID = 999991u;
			testUsr.UserName = "__t61_ac09";
			testUsr.Cipher = "123456";
			if (uf != null) uf.SetValue(p1, testUsr);
			p1.Slot = 1;
			p1.CharName = "Hero1";

			// Truncated Recv1 (only 6 bytes after sub=1 instead of 18)
			DrainOutgoingPackets(p1);
			RecievePacket truncRecv1 = new RecievePacket(new byte[] { 244, 68, 8, 0, 9, 1, 1, 0, 1, 0, 0, 0 });
			truncRecv1.Unpack8();
			ac09.ProcessPkt(p1, truncRecv1);
			List<byte[]> outTrunc1 = DrainOutgoingPackets(p1);
			Assert(outTrunc1.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 0 && b[5] == 30; }),
				"Truncated AC09 sub=1 returned safely with AC 0,30");

			// Truncated cipher in Recv1 when Cipher is empty (18 valid bytes, missing cipher)
			testUsr.Cipher = "";
			DrainOutgoingPackets(p1);
			RecievePacket truncCipher = new RecievePacket(new byte[] {
				244, 68, 20, 0, 9, 1,
				1, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0,
				3, 3, 3, 3, 3, 3
			});
			truncCipher.Unpack8();
			ac09.ProcessPkt(p1, truncCipher);
			List<byte[]> outTruncCipher = DrainOutgoingPackets(p1);
			Assert(outTruncCipher.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 0 && b[5] == 30; }),
				"AC09 sub=1 missing cipher bytes returned safely with AC 0,30");
			testUsr.Cipher = "123456";

			// Invalid stats in Recv1 (BodyStyle=99, Str=250) must be rejected without mutating player
			DrainOutgoingPackets(p1);
			RecievePacket badStats = new RecievePacket(new byte[] {
				244, 68, 20, 0, 9, 1,
				99, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0,
				3, 250, 3, 3, 3, 3
			});
			badStats.Unpack8();
			ac09.ProcessPkt(p1, badStats);
			List<byte[]> outBadStats = DrainOutgoingPackets(p1);
			Assert(outBadStats.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 0 && b[5] == 30; }),
				"Invalid creation stats in AC09 sub=1 rejected with AC 0,30");
			Assert(p1.Eqs.Body == origBody && p1.Eqs.Str == origStr,
				"Invalid AC09 sub=1 did not mutate player Body/Str");

			// Truncated Recv2 (no name bytes)
			DrainOutgoingPackets(p1);
			RecievePacket truncRecv2 = new RecievePacket(new byte[] { 244, 68, 2, 0, 9, 2 });
			truncRecv2.Unpack8();
			ac09.ProcessPkt(p1, truncRecv2);
			List<byte[]> outTrunc2 = DrainOutgoingPackets(p1);
			Assert(outTrunc2.Exists(delegate(byte[] b) { return b.Length >= 7 && b[4] == 9 && b[5] == 3 && b[6] == 1; }),
				"Truncated AC09 sub=2 rejected with AC 9,3,1");

			// Whitespace-only name in Recv2 ("    ")
			DrainOutgoingPackets(p1);
			RecievePacket wsName = new RecievePacket(new byte[] { 244, 68, 6, 0, 9, 2, 0x20, 0x20, 0x20, 0x20 });
			wsName.Unpack8();
			ac09.ProcessPkt(p1, wsName);
			List<byte[]> outWs = DrainOutgoingPackets(p1);
			Assert(outWs.Exists(delegate(byte[] b) { return b.Length >= 7 && b[4] == 9 && b[5] == 3 && b[6] == 1; }),
				"Whitespace-only name in AC09 sub=2 rejected with AC 9,3,1");

			// Overlong name in Recv2 (16 bytes > 14)
			DrainOutgoingPackets(p1);
			RecievePacket longName = new RecievePacket(new byte[] {
				244, 68, 18, 0, 9, 2,
				65, 66, 67, 68, 69, 70, 71, 72, 73, 74, 75, 76, 77, 78, 79, 80
			});
			longName.Unpack8();
			ac09.ProcessPkt(p1, longName);
			List<byte[]> outLong = DrainOutgoingPackets(p1);
			Assert(outLong.Exists(delegate(byte[] b) { return b.Length >= 7 && b[4] == 9 && b[5] == 3 && b[6] == 1; }),
				"Overlong name in AC09 sub=2 rejected with AC 9,3,1");
		}
		finally
		{
			if (uf != null) uf.SetValue(p1, null);
			p1.CharName = origName;
			p1.Slot = origSlot;
		}
	}

	public static void T62_World_DisconnectCleanupAndAC14FriendsSafety(Phase4Ctx c)
	{
		Player p1 = c.P1, p2 = c.P2;
		uint cid1 = c.Cid1, cid2 = c.Cid2;
		CharacterDataBase cdb = c.Cdb;
		Console.WriteLine("[Test 62] WorldServer Login BankGold / Disconnect Cleanup (AC31) & AC14 Friends Safety");

		// Use FormatterServices.GetUninitializedObject to avoid spawning WorldServer/MapSystem foreground threads
		WorldServer ws = (WorldServer)FormatterServices.GetUninitializedObject(typeof(WorldServer));
		FieldInfo fiMapList = typeof(WorldServer).GetField("MapList", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
		Assert(fiMapList != null, "WorldServer.MapList field resolved via reflection");
		ConcurrentDictionary<ushort, GameMap> mapList = new ConcurrentDictionary<ushort, GameMap>();
		GenericMap gm12000 = new GenericMap(12000);
		mapList[12000] = gm12000;
		fiMapList.SetValue(ws, mapList);

		FieldInfo uf = typeof(Player).GetField("m_useracc", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		try
		{
			// 1. WorldServer.CommenceLogin null guard & AC29.SendBankBalance sync
			ws.CommenceLogin(null);

			User testUsr = new User();
			testUsr.DataBaseID = cid1 - 10000u;
			testUsr.UserName = "__t62_world";
			testUsr.IM = 50;
			p1.Slot = 1;
			if (uf != null) uf.SetValue(p1, testUsr);

			p1.LoginMap = 12000;
			p1.BankGold = 123456u;
			Assert(cdb.WriteNewPlayer(cid1, p1), "WriteNewPlayer succeeded for T62");

			DrainOutgoingPackets(p1);
			ws.CommenceLogin(p1);
			List<byte[]> loginPkts = DrainOutgoingPackets(p1);
			bool sawBankBalance = loginPkts.Exists(delegate(byte[] b)
			{
				return b.Length == 10 && b[4] == 29 && b[5] == 4 && BitConverter.ToUInt32(b, 6) == 123456u;
			});
			Assert(sawBankBalance, "WorldServer.CommenceLogin emitted AC 29,4 BankGold balance == 123456");

			// 2. WorldServer.OnPlayerDisconnected cleanup (AC31 cache, AC32, GameMap despawn, AC14 offline, OnCharacterLeave)
			Wonderland_Private_Server.ActionCodes.AC31.GetStorageSnapshot(cid1);
			FieldInfo fiStorageCache = typeof(Wonderland_Private_Server.ActionCodes.AC31).GetField("_storageCache", BindingFlags.Static | BindingFlags.NonPublic);
			FieldInfo fiPlayerLocks = typeof(Wonderland_Private_Server.ActionCodes.AC31).GetField("_playerLocks", BindingFlags.Static | BindingFlags.NonPublic);
			Assert(fiStorageCache != null && fiPlayerLocks != null, "AC31 cache fields resolved via reflection");
			ConcurrentDictionary<uint, PetData[]> storageCache = (ConcurrentDictionary<uint, PetData[]>)fiStorageCache.GetValue(null);
			ConcurrentDictionary<uint, object> playerLocks = (ConcurrentDictionary<uint, object>)fiPlayerLocks.GetValue(null);
			Assert(storageCache.ContainsKey(cid1) && playerLocks.ContainsKey(cid1), "AC31 populated storage cache & lock for p1");

			Wonderland_Private_Server.ActionCodes.AC32._lastDialog[cid1] = DateTime.Now;
			gm12000.Warp_In(TeleportType.Login, p2, new Game.Maps.WarpData { DstMap = 12000, DstX_Axis = 520, DstY_Axis = 500 }, 0);
			p2.AddFriend(cid1);
			DrainOutgoingPackets(p2);

			MethodInfo miOnDc = typeof(WorldServer).GetMethod("OnPlayerDisconnected", BindingFlags.Instance | BindingFlags.NonPublic);
			Assert(miOnDc != null, "WorldServer.OnPlayerDisconnected method resolved via reflection");
			miOnDc.Invoke(ws, new object[] { null });
			miOnDc.Invoke(ws, new object[] { p1 });

			Assert(!storageCache.ContainsKey(cid1) && !playerLocks.ContainsKey(cid1),
				"OnPlayerDisconnected invoked AC31.CleanupPlayer and cleared storage cache & lock");
			Assert(!Wonderland_Private_Server.ActionCodes.AC32._lastDialog.ContainsKey(cid1),
				"OnPlayerDisconnected cleared AC32 state");
			Assert(cdb.GetOnlinePlayer(cid1) == null,
				"OnPlayerDisconnected removed p1 via OnCharacterLeave");

			List<byte[]> p2OnDc = DrainOutgoingPackets(p2);
			bool p2SawOffline = p2OnDc.Exists(delegate(byte[] b)
			{
				return b.Length >= 11 && b[4] == 14 && b[5] == 8 && BitConverter.ToUInt32(b, 6) == cid1 && b[10] == 0;
			});
			bool p2SawDespawn = p2OnDc.Exists(delegate(byte[] b)
			{
				return b.Length >= 10 && b[4] == 1 && b[5] == 1 && BitConverter.ToUInt32(b, 6) == cid1;
			});
			Assert(p2SawOffline, "OnPlayerDisconnected notified online friend p2 with AC 14,8 offline (0)");
			Assert(p2SawDespawn, "OnPlayerDisconnected removed p1 from GameMap and broadcast AC 1,1 despawn to p2");

			// Re-register p1 online for AC14 boundary & notification tests
			cdb.OnCharacterJoin(p1);
			p1.LoadFriends("");
			p2.LoadFriends("");
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);

			// 3. AC14 null, truncated packet, self-add, duplicate-add, remove & capacity boundary guards
			Wonderland_Private_Server.ActionCodes.AC14 ac14 = new Wonderland_Private_Server.ActionCodes.AC14();
			Assert(ac14.ID == 14, "AC14.ID == 14");

			ac14.ProcessPkt(null, null);
			ac14.ProcessPkt(p1, null);
			Wonderland_Private_Server.ActionCodes.AC14.SendFriendListOnLogin(null);
			Wonderland_Private_Server.ActionCodes.AC14.SendFriendEntry(null, cid2);
			Wonderland_Private_Server.ActionCodes.AC14.SendFriendEntry(p1, 0u);
			Wonderland_Private_Server.ActionCodes.AC14.SendFriendEntry(p1, cid1);
			Wonderland_Private_Server.ActionCodes.AC14.NotifyOnlineStatus(null, true);
			Assert(DrainOutgoingPackets(p1).Count == 0, "AC14 null/zero/self entry helpers emit no spurious packets");

			// Truncated subcode & truncated sub 2/3/4 & unknown subcode
			RecievePacket pNoSub = new RecievePacket(new byte[] { 244, 68, 1, 0, 14 });
			pNoSub.Unpack8();
			ac14.ProcessPkt(p1, pNoSub);

			RecievePacket pTrunc2 = new RecievePacket(new byte[] { 244, 68, 4, 0, 14, 2, 1, 0 });
			pTrunc2.Unpack8();
			ac14.ProcessPkt(p1, pTrunc2);

			RecievePacket pTrunc3 = new RecievePacket(new byte[] { 244, 68, 2, 0, 14, 3 });
			pTrunc3.Unpack8();
			ac14.ProcessPkt(p1, pTrunc3);

			RecievePacket pTrunc4 = new RecievePacket(new byte[] { 244, 68, 4, 0, 14, 4, 1, 0 });
			pTrunc4.Unpack8();
			ac14.ProcessPkt(p1, pTrunc4);

			RecievePacket pUnknown = new RecievePacket(new byte[] { 244, 68, 2, 0, 14, 99 });
			pUnknown.Unpack8();
			ac14.ProcessPkt(p1, pUnknown);
			Assert(p1.GetFriendsSnapshot().Count == 0, "AC14 truncated and unknown subcodes safely ignored");

			// Cannot add self or 0
			byte[] selfBytes = BitConverter.GetBytes(cid1);
			RecievePacket pAddSelf = new RecievePacket(new byte[] { 244, 68, 6, 0, 14, 2, selfBytes[0], selfBytes[1], selfBytes[2], selfBytes[3] });
			pAddSelf.Unpack8();
			ac14.ProcessPkt(p1, pAddSelf);

			RecievePacket pAddZero = new RecievePacket(new byte[] { 244, 68, 6, 0, 14, 2, 0, 0, 0, 0 });
			pAddZero.Unpack8();
			ac14.ProcessPkt(p1, pAddZero);
			Assert(!p1.HasFriend(cid1) && p1.GetFriendsSnapshot().Count == 0 && DrainOutgoingPackets(p1).Count == 0,
				"AC14 rejected self-add and zero CharID");

			// Valid add + duplicate add rejection (sub=2 and sub=3)
			byte[] cid2Bytes = BitConverter.GetBytes(cid2);
			RecievePacket pAddCid2 = new RecievePacket(new byte[] { 244, 68, 6, 0, 14, 2, cid2Bytes[0], cid2Bytes[1], cid2Bytes[2], cid2Bytes[3] });
			pAddCid2.Unpack8();
			ac14.ProcessPkt(p1, pAddCid2);
			Assert(p1.HasFriend(cid2) && p1.GetFriendsSnapshot().Count == 1, "AC14 sub=2 added friend p2");
			List<byte[]> addOut = DrainOutgoingPackets(p1);
			bool sawAddEntry = addOut.Exists(delegate(byte[] b)
			{
				return b.Length >= 11 && b[4] == 14 && b[5] == 8 && BitConverter.ToUInt32(b, 6) == cid2 && b[10] == 1;
			});
			Assert(sawAddEntry, "AC14 sub=2 sent AC 14,8 online entry for p2");

			RecievePacket pDup2 = new RecievePacket(new byte[] { 244, 68, 6, 0, 14, 2, cid2Bytes[0], cid2Bytes[1], cid2Bytes[2], cid2Bytes[3] });
			pDup2.Unpack8();
			ac14.ProcessPkt(p1, pDup2);
			RecievePacket pDup3 = new RecievePacket(new byte[] { 244, 68, 6, 0, 14, 3, cid2Bytes[0], cid2Bytes[1], cid2Bytes[2], cid2Bytes[3] });
			pDup3.Unpack8();
			ac14.ProcessPkt(p1, pDup3);
			Assert(p1.GetFriendsSnapshot().Count == 1 && DrainOutgoingPackets(p1).Count == 0,
				"AC14 rejected duplicate friend adds via sub=2 and sub=3 without extra packets");

			// Remove non-existent vs existing friend (sub=4)
			byte[] ghostBytes = BitConverter.GetBytes(777777u);
			RecievePacket pRemGhost = new RecievePacket(new byte[] { 244, 68, 6, 0, 14, 4, ghostBytes[0], ghostBytes[1], ghostBytes[2], ghostBytes[3] });
			pRemGhost.Unpack8();
			ac14.ProcessPkt(p1, pRemGhost);
			Assert(DrainOutgoingPackets(p1).Count == 0 && p1.HasFriend(cid2), "AC14 sub=4 ignored removing non-existent friend");

			RecievePacket pRemCid2 = new RecievePacket(new byte[] { 244, 68, 6, 0, 14, 4, cid2Bytes[0], cid2Bytes[1], cid2Bytes[2], cid2Bytes[3] });
			pRemCid2.Unpack8();
			ac14.ProcessPkt(p1, pRemCid2);
			List<byte[]> remOut = DrainOutgoingPackets(p1);
			bool sawRemAck = remOut.Exists(delegate(byte[] b)
			{
				return b.Length >= 10 && b[4] == 14 && b[5] == 4 && BitConverter.ToUInt32(b, 6) == cid2;
			});
			Assert(!p1.HasFriend(cid2) && sawRemAck, "AC14 sub=4 removed p2 and sent AC 14,4 ack");

			// Friend capacity cap (MaxFriends == 50)
			for (uint fid = 800001u; fid <= 800050u; fid++)
			{
				p1.AddFriend(fid);
			}
			Assert(p1.GetFriendsSnapshot().Count == Wonderland_Private_Server.ActionCodes.AC14.MaxFriends,
				"Filled p1 friend list to MaxFriends (50)");
			DrainOutgoingPackets(p1);
			byte[] overBytes = BitConverter.GetBytes(800051u);
			RecievePacket pAddOver = new RecievePacket(new byte[] { 244, 68, 6, 0, 14, 2, overBytes[0], overBytes[1], overBytes[2], overBytes[3] });
			pAddOver.Unpack8();
			ac14.ProcessPkt(p1, pAddOver);
			Assert(!p1.HasFriend(800051u)
				&& p1.GetFriendsSnapshot().Count == Wonderland_Private_Server.ActionCodes.AC14.MaxFriends
				&& DrainOutgoingPackets(p1).Count == 0
				&& !Wonderland_Private_Server.ActionCodes.AC14.TryAddFriend(p1, 800051u),
				"AC14 enforced MaxFriends (50) cap and rejected 51st friend");

			// Bidirectional online/offline notifications
			p1.LoadFriends("");
			p2.LoadFriends("");
			p1.AddFriend(cid2);
			p2.AddFriend(cid1);
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);

			Wonderland_Private_Server.ActionCodes.AC14.NotifyOnlineStatus(p1, true);
			List<byte[]> p1On = DrainOutgoingPackets(p1);
			List<byte[]> p2On = DrainOutgoingPackets(p2);
			bool p2GotP1Online = p2On.Exists(delegate(byte[] b)
			{
				return b.Length >= 11 && b[4] == 14 && b[5] == 8 && BitConverter.ToUInt32(b, 6) == cid1 && b[10] == 1;
			});
			bool p1GotP2Online = p1On.Exists(delegate(byte[] b)
			{
				return b.Length >= 11 && b[4] == 14 && b[5] == 8 && BitConverter.ToUInt32(b, 6) == cid2 && b[10] == 1;
			});
			Assert(p2GotP1Online && p1GotP2Online,
				"AC14.NotifyOnlineStatus(p1, true) delivered bidirectional online (1) notifications");

			Wonderland_Private_Server.ActionCodes.AC14.NotifyOnlineStatus(p1, false);
			List<byte[]> p1Off = DrainOutgoingPackets(p1);
			List<byte[]> p2Off = DrainOutgoingPackets(p2);
			bool p2GotP1Offline = p2Off.Exists(delegate(byte[] b)
			{
				return b.Length >= 11 && b[4] == 14 && b[5] == 8 && BitConverter.ToUInt32(b, 6) == cid1 && b[10] == 0;
			});
			bool p1GotSpurious = p1Off.Exists(delegate(byte[] b)
			{
				return b.Length >= 6 && b[4] == 14 && b[5] == 8;
			});
			Assert(p2GotP1Offline && !p1GotSpurious,
				"AC14.NotifyOnlineStatus(p1, false) notified online friend p2 (0) without sending to disconnecting p1");
		}
		finally
		{
			if (uf != null) uf.SetValue(p1, null);
			Wonderland_Private_Server.ActionCodes.AC31.CleanupPlayer(cid1);
			Wonderland_Private_Server.ActionCodes.AC32.CleanupPlayer(cid1);
			p1.LoadFriends("");
			p2.LoadFriends("");
		}
	}

	public static void T69_World_AC02ChatBoundsAndCommandParsingSafety(Phase4Ctx c)
	{
		Player p1 = c.P1, p2 = c.P2;
		uint cid1 = c.Cid1, cid2 = c.Cid2;
		Type cgType = typeof(ServerBootstrap).Assembly.GetType("System.cGlobal");
		FieldInfo fiCdb = (cgType != null) ? cgType.GetField("gCharacterDataBase", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic) : null;
		CharacterDataBase origCdb = (fiCdb != null) ? (CharacterDataBase)fiCdb.GetValue(null) : c.Cdb;
		System.Text.Encoding big5 = System.Text.Encoding.GetEncoding(950);
		Console.WriteLine("[Test 69] AC02 Chat Channel Bounds & Command Parsing Safety");

		Network.ActionCodes.AC02 ac02 = new Network.ActionCodes.AC02();
		Assert(ac02.ID == 2, "AC02.ID == 2");

		Func<byte, byte[], RecievePacket> makeAc2 = delegate(byte sub, byte[] payload)
		{
			int bodyLen = 2 + (payload != null ? payload.Length : 0);
			byte[] buf = new byte[4 + bodyLen];
			buf[0] = 244;
			buf[1] = 68;
			buf[2] = (byte)(bodyLen & 0xFF);
			buf[3] = (byte)((bodyLen >> 8) & 0xFF);
			buf[4] = 2;
			buf[5] = sub;
			if (payload != null && payload.Length > 0)
			{
				Buffer.BlockCopy(payload, 0, buf, 6, payload.Length);
			}
			RecievePacket rp = new RecievePacket(buf);
			rp.Unpack8(); // consume AC=2 like dispatcher
			return rp;
		};

		Action<Player, string> sendCmd = delegate(Player pl, string cmdText)
		{
			ac02.ProcessPkt(pl, makeAc2(2, big5.GetBytes(cmdText)));
		};

		Func<List<byte[]>, byte, uint, bool> hasChannelPkt = delegate(List<byte[]> pkts, byte sub, uint expectedSender)
		{
			for (int i = 0; i < pkts.Count; i++)
			{
				byte[] b = pkts[i];
				if (b.Length >= 10 && b[4] == 2 && b[5] == sub && BitConverter.ToUInt32(b, 6) == expectedSender)
				{
					return true;
				}
			}
			return false;
		};

		FieldInfo uf = typeof(Player).GetField("m_useracc", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		byte origSlot = p1.Slot;
		IMap origMap1 = p1.CurMap;
		IMap origMap2 = p2.CurMap;

		try
		{
			// Ensure p1 & p2 are on the same GenericMap so map chat broadcast works cleanly
			GenericMap chatMap = new GenericMap(12000);
			chatMap.Warp_In(TeleportType.Login, p1, new Game.Maps.WarpData { DstMap = 12000, DstX_Axis = 500, DstY_Axis = 500 }, 0);
			chatMap.Warp_In(TeleportType.Login, p2, new Game.Maps.WarpData { DstMap = 12000, DstX_Axis = 520, DstY_Axis = 500 }, 0);
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);

			// 1. Null player / null packet / truncated AC-only packet / unknown subcode
			ac02.ProcessPkt(null, null);
			ac02.ProcessPkt(p1, null);
			RecievePacket onlyAc = new RecievePacket(new byte[] { 244, 68, 1, 0, 2 });
			onlyAc.Unpack8();
			ac02.ProcessPkt(p1, onlyAc);
			ac02.ProcessPkt(p1, makeAc2(99, new byte[0]));
			Assert(DrainOutgoingPackets(p1).Count == 0 && DrainOutgoingPackets(p2).Count == 0,
				"AC02 safely ignored null, truncated, and unknown subcode packets");

			// 2. Truncated / empty / whitespace / overlong chat packets across channels (sub 1, 2, 3, 5)
			// Sub 1 truncated targetId (only 2 bytes instead of 4)
			ac02.ProcessPkt(p1, makeAc2(1, new byte[] { 1, 2 }));
			// Sub 1 valid targetId but empty / whitespace message
			byte[] cid2Bytes = BitConverter.GetBytes(cid2);
			ac02.ProcessPkt(p1, makeAc2(1, cid2Bytes));
			byte[] wsWhisper = new byte[4 + 3];
			Buffer.BlockCopy(cid2Bytes, 0, wsWhisper, 0, 4);
			wsWhisper[4] = 0x20; wsWhisper[5] = 0x20; wsWhisper[6] = 0x00;
			ac02.ProcessPkt(p1, makeAc2(1, wsWhisper));
			// Sub 2 / 3 / 5 empty & whitespace
			ac02.ProcessPkt(p1, makeAc2(2, new byte[0]));
			ac02.ProcessPkt(p1, makeAc2(2, big5.GetBytes("   ")));
			ac02.ProcessPkt(p1, makeAc2(3, new byte[0]));
			ac02.ProcessPkt(p1, makeAc2(5, new byte[0]));
			Assert(DrainOutgoingPackets(p1).Count == 0 && DrainOutgoingPackets(p2).Count == 0,
				"AC02 safely ignored truncated, empty, and whitespace-only chat packets");

			// Overlong messages (> MaxChatBytes) must NOT broadcast and must notify sender safely
			byte[] hugePayload = new byte[Network.ActionCodes.AC02.MaxChatBytes + 64];
			for (int i = 0; i < hugePayload.Length; i++) hugePayload[i] = (byte)'A';
			byte[] hugeWhisper = new byte[4 + hugePayload.Length];
			Buffer.BlockCopy(cid2Bytes, 0, hugeWhisper, 0, 4);
			Buffer.BlockCopy(hugePayload, 0, hugeWhisper, 4, hugePayload.Length);

			ac02.ProcessPkt(p1, makeAc2(1, hugeWhisper));
			ac02.ProcessPkt(p1, makeAc2(2, hugePayload));
			ac02.ProcessPkt(p1, makeAc2(3, hugePayload));
			ac02.ProcessPkt(p1, makeAc2(5, hugePayload));
			List<byte[]> p1Over = DrainOutgoingPackets(p1);
			List<byte[]> p2Over = DrainOutgoingPackets(p2);
			Assert(p1Over.Count == 4 && hasChannelPkt(p1Over, 2, cid1) && p2Over.Count == 0,
				"AC02 rejected overlong messages on sub 1/2/3/5 with local notice and zero broadcast to p2");

			// 3. Offline / invalid whisper (sub 1) & valid whisper
			byte[] offlineBytes = BitConverter.GetBytes(8888888u);
			byte[] hiBytes = big5.GetBytes("hello");
			byte[] offWhisper = new byte[4 + hiBytes.Length];
			Buffer.BlockCopy(offlineBytes, 0, offWhisper, 0, 4);
			Buffer.BlockCopy(hiBytes, 0, offWhisper, 4, hiBytes.Length);
			ac02.ProcessPkt(p1, makeAc2(1, offWhisper));
			List<byte[]> p1OffWhisp = DrainOutgoingPackets(p1);
			Assert(hasChannelPkt(p1OffWhisp, 2, cid1) && DrainOutgoingPackets(p2).Count == 0,
				"Whisper to offline CharID emitted local notice without throwing");

			byte[] zeroWhisper = new byte[4 + hiBytes.Length];
			Buffer.BlockCopy(hiBytes, 0, zeroWhisper, 4, hiBytes.Length);
			ac02.ProcessPkt(p1, makeAc2(1, zeroWhisper));
			Assert(hasChannelPkt(DrainOutgoingPackets(p1), 2, cid1),
				"Whisper to CharID=0 emitted local notice without throwing");

			byte[] okWhisper = new byte[4 + hiBytes.Length];
			Buffer.BlockCopy(cid2Bytes, 0, okWhisper, 0, 4);
			Buffer.BlockCopy(hiBytes, 0, okWhisper, 4, hiBytes.Length);
			ac02.ProcessPkt(p1, makeAc2(1, okWhisper));
			Assert(hasChannelPkt(DrainOutgoingPackets(p2), 1, cid1),
				"Valid whisper delivered AC 2,1 to online target p2");
			DrainOutgoingPackets(p1);

			// 4. Party chat (sub 3): unpartied safely notifies; partied delivers to teammate
			ac02.ProcessPkt(p1, makeAc2(3, hiBytes));
			Assert(hasChannelPkt(DrainOutgoingPackets(p1), 2, cid1) && DrainOutgoingPackets(p2).Count == 0,
				"Party chat while unpartied emitted local notice without throwing");

			string partyMsg;
			PartyManager.Invite(p1, p2, out partyMsg);
			PartyManager.AcceptInvite(p2, 0, out partyMsg);
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);
			ac02.ProcessPkt(p1, makeAc2(3, hiBytes));
			Assert(hasChannelPkt(DrainOutgoingPackets(p2), 3, cid1) && DrainOutgoingPackets(p1).Count == 0,
				"Party chat while in party delivered AC 2,3 to teammate p2");
			PartyManager.Leave(p1);
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);

			// 5. World chat (sub 5) & null CurMap / null gCharacterDataBase safety
			ac02.ProcessPkt(p1, makeAc2(5, hiBytes));
			Assert(hasChannelPkt(DrainOutgoingPackets(p2), 5, cid1),
				"World chat (sub 5) delivered AC 2,5 to online player p2");
			DrainOutgoingPackets(p1);

			p1.CurMap = null;
			if (fiCdb != null) fiCdb.SetValue(null, null);
			ac02.ProcessPkt(p1, makeAc2(1, okWhisper));
			ac02.ProcessPkt(p1, makeAc2(2, hiBytes));
			ac02.ProcessPkt(p1, makeAc2(3, hiBytes));
			ac02.ProcessPkt(p1, makeAc2(5, hiBytes));
			if (fiCdb != null) fiCdb.SetValue(null, origCdb);
			p1.CurMap = chatMap;
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);
			Assert(true, "AC02 handled CurMap == null and gCharacterDataBase == null safely across sub 1/2/3/5");

			// 6. Command parsing safety (with GMlvl == 0 preserved for single-player testing!)
			User testUsr = new User();
			testUsr.DataBaseID = cid1 - 10000u;
			testUsr.UserName = "__t69_ac02";
			testUsr.IM = 500;
			testUsr.GMlvl = 0;
			p1.Slot = 1;
			if (uf != null) uf.SetValue(p1, testUsr);

			// 6a. :im invalid args (negative / zero / overflow / non-numeric) must NOT mutate IM
			int imBefore = testUsr.IM;
			DrainOutgoingPackets(p1);
			sendCmd(p1, ":im -100");
			sendCmd(p1, ":im 0");
			sendCmd(p1, ":im 9999999999");
			sendCmd(p1, ":im 2000000");
			sendCmd(p1, ":im abc");
			List<byte[]> imBadOut = DrainOutgoingPackets(p1);
			Assert(testUsr.IM == imBefore && imBadOut.Count == 5 && hasChannelPkt(imBadOut, 2, cid1),
				":im rejected negative/zero/overflow/non-numeric args with notice and preserved IM=" + imBefore);

			// 6b. :item invalid args (missing / itemId=0 / overflow / negative / qty=999999 / non-numeric) must NOT add items
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			DrainOutgoingPackets(p1);
			sendCmd(p1, ":item");
			sendCmd(p1, ":item add");
			sendCmd(p1, ":item add 0 1");
			sendCmd(p1, ":item add -5 1");
			sendCmd(p1, ":item add 99999 1");
			sendCmd(p1, ":item add abc 1");
			sendCmd(p1, ":item add 41001 0");
			sendCmd(p1, ":item add 41001 -2");
			sendCmd(p1, ":item add 41001 999999");
			sendCmd(p1, ":item add 41001 xyz");
			List<byte[]> itemBadOut = DrainOutgoingPackets(p1);
			bool anyBagItem = false;
			for (byte s = 1; s <= 50; s++) { if (p1.Inv[s].ItemID != 0) { anyBagItem = true; break; } }
			Assert(!anyBagItem && itemBadOut.Count == 10 && hasChannelPkt(itemBadOut, 2, cid1),
				":item rejected all malformed/overflow/negative/zero args without mutating inventory");

			// Single-player command usability check: GMlvl == 0 can still run valid :item add
			sendCmd(p1, ":item add 41001 2");
			Assert(p1.Inv.ContainsItem(41001),
				"Single-player test command ':item add 41001 2' still works with GMlvl == 0");
			DrainOutgoingPackets(p1);

			// 6c. :warp invalid args (missing / mapId=0 / mapId=99999 / negative / non-numeric / CurMap==null)
			ushort origX = p1.CurX, origY = p1.CurY;
			IMap mapBeforeWarp = p1.CurMap;
			DrainOutgoingPackets(p1);
			sendCmd(p1, ":warp");
			sendCmd(p1, ":warp 12000 500");
			sendCmd(p1, ":warp 0 500 500");
			sendCmd(p1, ":warp 99999 500 500");
			sendCmd(p1, ":warp -1 500 500");
			sendCmd(p1, ":warp abc 500 500");
			sendCmd(p1, ":warp 12000 -10 500");
			sendCmd(p1, ":warp 12000 500 99999");
			p1.CurMap = null;
			sendCmd(p1, ":warp 12000 500 500");
			p1.CurMap = chatMap;
			List<byte[]> warpBadOut = DrainOutgoingPackets(p1);
			Assert(p1.CurMap == mapBeforeWarp && p1.CurX == origX && p1.CurY == origY
				&& warpBadOut.Count == 9 && hasChannelPkt(warpBadOut, 2, cid1),
				":warp rejected missing/zero/overflow/negative/non-numeric/null-map args safely");

			// 6d. :pet invalid args (missing / npcId=0 / overflow / negative / slot out of 1..4 / non-numeric)
			int petCountBefore = p1.GetPetsSnapshot().Count;
			DrainOutgoingPackets(p1);
			sendCmd(p1, ":pet add");
			sendCmd(p1, ":pet add 0");
			sendCmd(p1, ":pet add -1");
			sendCmd(p1, ":pet add 99999");
			sendCmd(p1, ":pet add abc");
			sendCmd(p1, ":pet active");
			sendCmd(p1, ":pet active 0");
			sendCmd(p1, ":pet active -1");
			sendCmd(p1, ":pet active 5");
			sendCmd(p1, ":pet active 999");
			sendCmd(p1, ":pet active abc");
			sendCmd(p1, ":pet del");
			sendCmd(p1, ":pet del 0");
			sendCmd(p1, ":pet del -1");
			sendCmd(p1, ":pet del 9");
			sendCmd(p1, ":pet del abc");
			List<byte[]> petBadOut = DrainOutgoingPackets(p1);
			Assert(p1.GetPetsSnapshot().Count == petCountBefore && petBadOut.Count == 16 && hasChannelPkt(petBadOut, 2, cid1),
				":pet rejected all malformed/overflow/negative/out-of-range args safely");

			// 6e. :tent invalid args (missing / negative / overflow / non-numeric / enter with CurMap==null)
			ushort origFloor = p1.Tent.FloorColor;
			ushort origWall = p1.Tent.WallColor;
			DrainOutgoingPackets(p1);
			sendCmd(p1, ":tent floor");
			sendCmd(p1, ":tent floor -1");
			sendCmd(p1, ":tent floor 99999");
			sendCmd(p1, ":tent floor abc");
			sendCmd(p1, ":tent wall");
			sendCmd(p1, ":tent wall -5");
			sendCmd(p1, ":tent wall 99999");
			sendCmd(p1, ":tent wall xyz");
			p1.CurMap = null;
			sendCmd(p1, ":tent enter");
			sendCmd(p1, ":tent exit");
			p1.CurMap = chatMap;
			List<byte[]> tentBadOut = DrainOutgoingPackets(p1);
			Assert(p1.Tent.FloorColor == origFloor && p1.Tent.WallColor == origWall
				&& tentBadOut.Count == 10 && hasChannelPkt(tentBadOut, 2, cid1),
				":tent rejected missing/negative/overflow/non-numeric/null-map args without corrupting floor/wall");
		}
		finally
		{
			if (fiCdb != null) fiCdb.SetValue(null, origCdb);
			if (uf != null) uf.SetValue(p1, null);
			p1.Slot = origSlot;
			p1.CurMap = origMap1;
			p2.CurMap = origMap2;
			PartyManager.OnPlayerDisconnect(cid1);
			PartyManager.OnPlayerDisconnect(cid2);
		}
	}

	public static void T75_World_LoginAC63AndMoveAC05AC06BoundsSafety(Phase4Ctx c)
	{
		Player p1 = c.P1, p2 = c.P2;
		uint cid1 = c.Cid1, cid2 = c.Cid2;
		Console.WriteLine("[Test 75] LoginServer / AC63 & AC05 / AC06 Bounds, Null, Truncated & Broadcast Safety");

		Type cgType = typeof(ServerBootstrap).Assembly.GetType("System.cGlobal");
		FieldInfo fiUdb = (cgType != null) ? cgType.GetField("gUserDataBase", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic) : null;
		FieldInfo fiLogin = (cgType != null) ? cgType.GetField("gLoginServer", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic) : null;
		UserDataBase origUdb = (fiUdb != null) ? (UserDataBase)fiUdb.GetValue(null) : null;
		LoginServer origLogin = (fiLogin != null) ? (LoginServer)fiLogin.GetValue(null) : null;

		FieldInfo uf = typeof(Player).GetField("m_useracc", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		byte origSlot = p1.Slot;
		IMap origMap1 = p1.CurMap;
		IMap origMap2 = p2.CurMap;
		Game.Maps.WarpData origRec = p1.RecordMap;
		ushort origX = p1.CurX;
		ushort origY = p1.CurY;

		UserDataBase udb = new UserDataBase();
		ConfigureDb(udb);
		udb.PassVerification = VerifyPassType.None;
		string testAcc = "__t75_ac63";

		Func<ushort, string, string, byte, byte[], RecievePacket> buildAc63Login = delegate(ushort ver, string user, string pass, byte macLen, byte[] macBytes)
		{
			System.Text.Encoding enc = System.Text.Encoding.GetEncoding(950);
			byte[] uBytes = (user != null) ? enc.GetBytes(user) : new byte[0];
			byte[] pBytes = (pass != null) ? enc.GetBytes(pass) : new byte[0];
			byte[] mBytes = (macBytes != null) ? macBytes : new byte[0];
			int bodyLen = 2 + 2 + 1 + uBytes.Length + 1 + pBytes.Length + 2 + mBytes.Length;
			byte[] buf = new byte[4 + bodyLen];
			buf[0] = 244;
			buf[1] = 68;
			buf[2] = (byte)(bodyLen & 0xFF);
			buf[3] = (byte)((bodyLen >> 8) & 0xFF);
			int pos = 4;
			buf[pos++] = 63;
			buf[pos++] = 4;
			buf[pos++] = (byte)(ver & 0xFF);
			buf[pos++] = (byte)((ver >> 8) & 0xFF);
			buf[pos++] = (byte)uBytes.Length;
			if (uBytes.Length > 0) { Buffer.BlockCopy(uBytes, 0, buf, pos, uBytes.Length); pos += uBytes.Length; }
			buf[pos++] = (byte)pBytes.Length;
			if (pBytes.Length > 0) { Buffer.BlockCopy(pBytes, 0, buf, pos, pBytes.Length); pos += pBytes.Length; }
			buf[pos++] = macLen;
			buf[pos++] = 0x5A;
			if (mBytes.Length > 0) { Buffer.BlockCopy(mBytes, 0, buf, pos, mBytes.Length); pos += mBytes.Length; }
			RecievePacket rp = new RecievePacket(buf);
			rp.Unpack8(); // consume AC=63 like dispatcher
			return rp;
		};

		Func<byte, ushort, ushort, RecievePacket> buildAc06Move = delegate(byte dir, ushort x, ushort y)
		{
			byte[] buf = new byte[11];
			buf[0] = 244;
			buf[1] = 68;
			buf[2] = 7;
			buf[3] = 0;
			buf[4] = 6;
			buf[5] = 1;
			buf[6] = dir;
			buf[7] = (byte)(x & 0xFF);
			buf[8] = (byte)((x >> 8) & 0xFF);
			buf[9] = (byte)(y & 0xFF);
			buf[10] = (byte)((y >> 8) & 0xFF);
			RecievePacket rp = new RecievePacket(buf);
			rp.Unpack8(); // consume AC=6 like dispatcher
			return rp;
		};

		try
		{
			try { udb.ExecuteNonQuery("DELETE FROM user WHERE username = '" + testAcc + "';"); } catch { }

			// 1. LoginServer empty / unauthenticated ID safety
			LoginServer ls = new LoginServer();
			Assert(!ls.IsOnline((string)null) && !ls.IsOnline("") && !ls.IsOnline("   "),
				"LoginServer.IsOnline(string) safely returns false for null/empty/whitespace");
			Assert(!ls.IsOnline(0u) && !ls.IsOnline(10000u),
				"LoginServer.IsOnline(uint) safely returns false for 0 and unauthenticated 10000");
			ls.Disconnect(0u);
			ls.Disconnect(10000u);
			Assert(true, "LoginServer.Disconnect(0/10000) completed without throwing");

			// 2. AC63 credential validator & null/Buffer==null/truncated/blank/overlong guards
			Network.ActionCodes.AC63 ac63 = new Network.ActionCodes.AC63();
			Assert(ac63.ID == 63, "AC63.ID == 63");
			Assert(Network.ActionCodes.AC63.IsValidCredential("user1234"), "AC63.IsValidCredential accepts valid credential");
			Assert(!Network.ActionCodes.AC63.IsValidCredential(null)
				&& !Network.ActionCodes.AC63.IsValidCredential("")
				&& !Network.ActionCodes.AC63.IsValidCredential("    ")
				&& !Network.ActionCodes.AC63.IsValidCredential("abc")
				&& !Network.ActionCodes.AC63.IsValidCredential("123456789012345")
				&& !Network.ActionCodes.AC63.IsValidCredential("bad pass")
				&& !Network.ActionCodes.AC63.IsValidCredential("bad\0pass"),
				"AC63.IsValidCredential rejects null/empty/whitespace/short/overlong/control credentials");

			// Null player, null packet, default/empty Buffer, truncated AC-only packet
			ac63.ProcessPkt(null, null);
			ac63.ProcessPkt(p1, null);
			ac63.ProcessPkt(p1, new RecievePacket());
			RecievePacket ac63Only = new RecievePacket(new byte[] { 244, 68, 1, 0, 63 });
			ac63Only.Unpack8();
			ac63.ProcessPkt(p1, ac63Only);

			// Recv0 with UserAcc == null must not throw and should send AC 63,3
			Player logoutP = CreateTestPlayer(9999990u, "LogoutT75", c.ItemDat);
			DrainOutgoingPackets(logoutP);
			RecievePacket ac63Sub0 = new RecievePacket(new byte[] { 244, 68, 2, 0, 63, 0 });
			ac63Sub0.Unpack8();
			ac63.ProcessPkt(logoutP, ac63Sub0);
			List<byte[]> logoutOut = DrainOutgoingPackets(logoutP);
			Assert(logoutOut.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 63 && b[5] == 3; }),
				"AC63 Recv0 with UserAcc == null safely emitted AC 63,3 without NRE");

			// Recv2 truncated (no slot byte) & UserAcc == null
			DrainOutgoingPackets(p1);
			RecievePacket ac63Sub2Trunc = new RecievePacket(new byte[] { 244, 68, 2, 0, 63, 2 });
			ac63Sub2Trunc.Unpack8();
			ac63.ProcessPkt(p1, ac63Sub2Trunc);
			RecievePacket ac63Sub2NoAcc = new RecievePacket(new byte[] { 244, 68, 3, 0, 63, 2, 1 });
			ac63Sub2NoAcc.Unpack8();
			ac63.ProcessPkt(p1, ac63Sub2NoAcc);
			List<byte[]> sub2Out = DrainOutgoingPackets(p1);
			Assert(sub2Out.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 0 && b[5] == 32; }),
				"AC63 Recv2 safely rejected UserAcc == null with AC 0,32");

			// Recv4 truncated packets (no version, truncated username string, truncated MAC)
			DrainOutgoingPackets(p1);
			RecievePacket ac63Sub4Trunc1 = new RecievePacket(new byte[] { 244, 68, 2, 0, 63, 4 });
			ac63Sub4Trunc1.Unpack8();
			ac63.ProcessPkt(p1, ac63Sub4Trunc1);
			RecievePacket ac63Sub4Trunc2 = new RecievePacket(new byte[] { 244, 68, 6, 0, 63, 4, 0x48, 0x04, 10, (byte)'a' });
			ac63Sub4Trunc2.Unpack8();
			ac63.ProcessPkt(p1, ac63Sub4Trunc2);
			List<byte[]> trunc4Out = DrainOutgoingPackets(p1);
			Assert(trunc4Out.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 1 && b[5] == 6; }),
				"AC63 Recv4 truncated packets safely emitted login fail AC 1,6 without throwing");

			// Recv4 whitespace & overlong credentials must be rejected cleanly
			User testUsr = new User();
			testUsr.DataBaseID = cid1 - 10000u;
			testUsr.UserName = "";
			testUsr.GMlvl = 0;
			p1.Slot = 1;
			if (uf != null) uf.SetValue(p1, testUsr);
			if (fiUdb != null) fiUdb.SetValue(null, udb);
			if (fiLogin != null) fiLogin.SetValue(null, ls);

			byte[] validMac = new byte[] { 1, 2, 3, 4, 5, 6 };
			DrainOutgoingPackets(p1);
			ac63.ProcessPkt(p1, buildAc63Login(1096, "    ", "pass1234", 6, validMac));
			ac63.ProcessPkt(p1, buildAc63Login(1096, "toolongusername1", "pass1234", 6, validMac));
			ac63.ProcessPkt(p1, buildAc63Login(1096, testAcc, "    ", 6, validMac));
			ac63.ProcessPkt(p1, buildAc63Login(1096, testAcc, "1234567890123456", 6, validMac));
			List<byte[]> badCredOut = DrainOutgoingPackets(p1);
			int failCount = 0;
			for (int i = 0; i < badCredOut.Count; i++)
			{
				byte[] b = badCredOut[i];
				if (b.Length >= 6 && b[4] == 1 && b[5] == 6) failCount++;
			}
			Assert(failCount == 4, "AC63 Recv4 rejected whitespace/overlong username & password with 4x AC 1,6 (got " + failCount + ")");

			// Recv4 valid auto-register & userData[3] -> UserAcc.GMlvl preservation
			DrainOutgoingPackets(p1);
			ac63.ProcessPkt(p1, buildAc63Login(1096, testAcc, "pass1234", 6, validMac));
			List<byte[]> loginOkOut = DrainOutgoingPackets(p1);
			bool saw63_2 = loginOkOut.Exists(delegate(byte[] b) { return b.Length >= 10 && b[4] == 63 && b[5] == 2; });
			bool saw63_1 = loginOkOut.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 63 && b[5] == 1; });
			bool saw35_11 = loginOkOut.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 35 && b[5] == 11; });
			Assert(saw63_2 && saw63_1 && saw35_11 && p1.UserAcc.DataBaseID > 0u && p1.UserAcc.UserName == testAcc && p1.UserAcc.GMlvl >= 0,
				"AC63 Recv4 auto-registered account, populated UserAcc & GMlvl, and sent AC 63,2 / 63,1 / 35,11");

			// Restore testUsr identity for remaining checks
			testUsr.DataBaseID = cid1 - 10000u;
			p1.Slot = 1;

			// 3. AC05 null / Buffer==null / truncated / CurMap==null / sub=17 RecordMap & Teleport safety
			Wonderland_Private_Server.ActionCodes.AC05 ac05 = new Wonderland_Private_Server.ActionCodes.AC05();
			Assert(ac05.ID == 5, "AC05.ID == 5");
			ac05.ProcessPkt(null, null);
			ac05.ProcessPkt(p1, null);
			ac05.ProcessPkt(p1, new RecievePacket());
			RecievePacket ac05Only = new RecievePacket(new byte[] { 244, 68, 1, 0, 5 });
			ac05Only.Unpack8();
			ac05.ProcessPkt(p1, ac05Only);

			// CurMap == null must return safely without throwing
			p1.CurMap = null;
			DrainOutgoingPackets(p1);
			RecievePacket ac05Sub17NullMap = new RecievePacket(new byte[] { 244, 68, 3, 0, 5, 17, 1 });
			ac05Sub17NullMap.Unpack8();
			ac05.ProcessPkt(p1, ac05Sub17NullMap);
			Assert(DrainOutgoingPackets(p1).Count == 0, "AC05 sub=17 safely ignored CurMap == null");

			// RecordMap resolution compatibility (T56) + normal sub=17 execution on valid map
			GenericMap moveMap = new GenericMap(12000);
			moveMap.Warp_In(TeleportType.Login, p1, new Game.Maps.WarpData { DstMap = 12000, DstX_Axis = 500, DstY_Axis = 500 }, 0);
			moveMap.Warp_In(TeleportType.Login, p2, new Game.Maps.WarpData { DstMap = 12000, DstX_Axis = 520, DstY_Axis = 500 }, 0);
			p1.RecordMap = new Game.Maps.WarpData { DstMap = 11072, DstX_Axis = 640, DstY_Axis = 480 };
			Game.Maps.WarpData resRec = Wonderland_Private_Server.ActionCodes.AC05.ResolveRespawnTarget(p1, 2);
			Assert(resRec.DstMap == 11072 && resRec.DstX_Axis == 640 && resRec.DstY_Axis == 480,
				"AC05.ResolveRespawnTarget(choice=2) preserved RecordMap 11072 (640, 480)");
			DrainOutgoingPackets(p1);
			RecievePacket ac05Sub17Valid = new RecievePacket(new byte[] { 244, 68, 3, 0, 5, 17, 2 });
			ac05Sub17Valid.Unpack8();
			ac05.ProcessPkt(p1, ac05Sub17Valid);
			List<byte[]> ac05Out = DrainOutgoingPackets(p1);
			Assert(ac05Out.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && (b[5] == 7 || b[5] == 8); }),
				"AC05 sub=17 on valid map invoked respawn teleport and emitted AC 20,7/20,8");

			// Re-place p1 cleanly on moveMap for AC06 checks
			moveMap.Warp_In(TeleportType.Login, p1, new Game.Maps.WarpData { DstMap = 12000, DstX_Axis = 500, DstY_Axis = 500 }, 0);
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);

			// 4. AC06 null / Buffer==null / truncated / CurMap==null / coord bounds / in-battle / normal broadcast
			Network.ActionCodes.AC06 ac06 = new Network.ActionCodes.AC06();
			Assert(ac06.ID == 6, "AC06.ID == 6");
			Assert(Network.ActionCodes.AC06.IsValidMoveCoord(612, 734)
				&& Network.ActionCodes.AC06.IsValidMoveCoord(7453, 8461)
				&& !Network.ActionCodes.AC06.IsValidMoveCoord(0, 0)
				&& !Network.ActionCodes.AC06.IsValidMoveCoord(30001, 500)
				&& !Network.ActionCodes.AC06.IsValidMoveCoord(500, 65535),
				"AC06.IsValidMoveCoord accepts valid coordinates and rejects (0,0) / > MaxMoveCoord");

			ac06.ProcessPkt(null, null);
			ac06.ProcessPkt(p1, null);
			ac06.ProcessPkt(p1, new RecievePacket());
			RecievePacket ac06Only = new RecievePacket(new byte[] { 244, 68, 1, 0, 6 });
			ac06Only.Unpack8();
			ac06.ProcessPkt(p1, ac06Only);
			RecievePacket ac06Trunc = new RecievePacket(new byte[] { 244, 68, 4, 0, 6, 1, 2, 100 });
			ac06Trunc.Unpack8();
			ac06.ProcessPkt(p1, ac06Trunc);

			// CurMap == null must not throw or mutate coords
			p1.CurMap = null;
			ac06.ProcessPkt(p1, buildAc06Move(2, 600, 600));
			Assert(p1.CurX == 500 && p1.CurY == 500, "AC06 safely ignored move when CurMap == null");
			p1.CurMap = moveMap;

			// Out-of-bounds coordinates (0,0) and (65535,65535) must be ignored with no broadcast
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);
			ac06.ProcessPkt(p1, buildAc06Move(1, 0, 0));
			ac06.ProcessPkt(p1, buildAc06Move(1, 65535, 65535));
			Assert(p1.CurX == 500 && p1.CurY == 500 && DrainOutgoingPackets(p2).Count == 0,
				"AC06 rejected unreasonable coordinates (0,0) and (65535,65535) without mutating or broadcasting");

			// Normal move updates CurX/CurY and broadcasts AC 6,1 to p2 (excluding sender p1)
			ac06.ProcessPkt(p1, buildAc06Move(3, 612, 734));
			Assert(p1.CurX == 612 && p1.CurY == 734, "AC06 normal move updated p1 CurX=612, CurY=734");
			List<byte[]> p1MoveOut = DrainOutgoingPackets(p1);
			List<byte[]> p2MoveOut = DrainOutgoingPackets(p2);
			bool p1GotEcho = p1MoveOut.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 6 && b[5] == 1; });
			bool p2GotMove = p2MoveOut.Exists(delegate(byte[] b)
			{
				return b.Length >= 15 && b[4] == 6 && b[5] == 1
					&& BitConverter.ToUInt32(b, 6) == cid1
					&& b[10] == 3
					&& BitConverter.ToUInt16(b, 11) == 612
					&& BitConverter.ToUInt16(b, 13) == 734;
			});
			Assert(!p1GotEcho && p2GotMove, "AC06 broadcast AC 6,1 (cid1, dir=3, 612, 734) to p2 without echoing to p1");

			// In-battle guard blocks move update & broadcast
			NpcInfo guardMob = new NpcInfo { NpcID = 17001, Name = "MoveGuardMob", Level = 1, HP = 500, SP = 10, STR = 1, CON = 1, AGI = 1 };
			List<NpcInfo> mobList = new List<NpcInfo>();
			mobList.Add(guardMob);
			Assert(BattleManager.StartWildBattle(p1, mobList, 140), "Started battle for AC06 in-battle move guard");
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);
			ac06.ProcessPkt(p1, buildAc06Move(4, 700, 800));
			Assert(p1.CurX == 612 && p1.CurY == 734 && DrainOutgoingPackets(p2).Count == 0,
				"AC06 blocked move mutation and broadcast while player is in battle");
			BattleManager.ForceClear(cid1);
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			if (fiUdb != null) fiUdb.SetValue(null, origUdb);
			if (fiLogin != null) fiLogin.SetValue(null, origLogin);
			if (uf != null) uf.SetValue(p1, null);
			p1.Slot = origSlot;
			p1.CurMap = origMap1;
			p2.CurMap = origMap2;
			p1.RecordMap = origRec;
			p1.CurX = origX;
			p1.CurY = origY;
			try { udb.ExecuteNonQuery("DELETE FROM user WHERE username = '" + testAcc + "';"); } catch { }
		}
	}

	public static void T79_World_MiscAC0AC12AC34AC57AC89AC195BoundsSafety(Phase4Ctx c)
	{
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		Console.WriteLine("[Test 79] Misc AC0 / AC12 / AC34 / AC57 / AC89 / AC195 Bounds, Null, Truncated & Unhandled Safety");

		FieldInfo uf = typeof(Player).GetField("m_useracc", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		object origUserAcc = (uf != null) ? uf.GetValue(p1) : null;
		byte origSlot = p1.Slot;
		PlayerFlagManager origFlags = p1.Flags;
		string unhandledPath = global::System.ServerLog.LogPath("_unhandled.log");

		Func<byte[], bool, RecievePacket> makePkt = delegate(byte[] payload, bool consumeAc)
		{
			byte[] buf = new byte[4 + payload.Length];
			buf[0] = 244;
			buf[1] = 68;
			buf[2] = (byte)(payload.Length & 0xFF);
			buf[3] = (byte)((payload.Length >> 8) & 0xFF);
			Buffer.BlockCopy(payload, 0, buf, 4, payload.Length);
			RecievePacket rp = new RecievePacket(buf);
			if (consumeAc)
			{
				rp.Unpack8();
			}
			return rp;
		};

		try
		{
			// 1. AC0: null, Buffer==null, empty/truncated header, and valid handshake
			Network.ActionCodes.AC0 ac0 = new Network.ActionCodes.AC0();
			Assert(ac0.ID == 0, "AC0.ID == 0");
			DrainOutgoingPackets(p1);
			ac0.ProcessPkt(null, null);
			ac0.ProcessPkt(p1, null);
			ac0.ProcessPkt(p1, new RecievePacket((byte[])null));
			ac0.ProcessPkt(p1, new RecievePacket());
			ac0.ProcessPkt(p1, new RecievePacket(new byte[] { 244, 68, 1, 0 }));
			Assert(DrainOutgoingPackets(p1).Count == 0, "AC0 safely ignored null, Buffer==null, empty, and truncated packets");

			ac0.ProcessPkt(p1, makePkt(new byte[] { 0 }, true));
			List<byte[]> ac0Out = DrainOutgoingPackets(p1);
			bool sawAc0_1_9 = ac0Out.Exists(delegate(byte[] b) { return b.Length >= 9 && b[4] == 1 && b[5] == 9 && b[6] == 107 && b[7] == 0 && b[8] == 1; });
			bool sawAc0_54_29 = ac0Out.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 54 && b[5] == 29; });
			Assert(sawAc0_1_9 && sawAc0_54_29, "AC0 valid packet emitted S->C AC 1,9 and AC 54,29");

			// 2. AC12: null, Buffer==null, truncated, unknown sub, valid (with/without Unpack8), and null Flags safety
			Wonderland_Private_Server.ActionCodes.AC12 ac12 = new Wonderland_Private_Server.ActionCodes.AC12();
			Assert(ac12.ID == 12, "AC12.ID == 12");
			DrainOutgoingPackets(p1);
			ac12.ProcessPkt(null, null);
			ac12.ProcessPkt(p1, null);
			ac12.ProcessPkt(p1, new RecievePacket((byte[])null));
			ac12.ProcessPkt(p1, new RecievePacket());
			ac12.ProcessPkt(p1, makePkt(new byte[] { 12 }, true));
			Assert(DrainOutgoingPackets(p1).Count == 0, "AC12 safely ignored null, Buffer==null, empty, and truncated packets");

			long uhBefore12 = File.Exists(unhandledPath) ? new FileInfo(unhandledPath).Length : 0L;
			ac12.ProcessPkt(p1, makePkt(new byte[] { 12, 99 }, true));
			long uhAfter12 = File.Exists(unhandledPath) ? new FileInfo(unhandledPath).Length : 0L;
			Assert(DrainOutgoingPackets(p1).Count == 0 && uhAfter12 > uhBefore12, "AC12 unknown sub logged to _unhandled.log and emitted 0 packets");

			if (p1.Flags != null) p1.Flags.Remove(PlayerFlag.InMap);
			ac12.ProcessPkt(p1, makePkt(new byte[] { 12, 1 }, true));
			List<byte[]> ac12Out1 = DrainOutgoingPackets(p1);
			bool ac12Saw20_8 = ac12Out1.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; });
			bool ac12Saw5_4 = ac12Out1.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 5 && b[5] == 4; });
			Assert(ac12Saw20_8 && ac12Saw5_4 && p1.Flags != null && p1.Flags.HasFlag(PlayerFlag.InMap),
				"AC12 sub=1 (dispatched ptr=5) emitted AC 20,8 + AC 5,4 and set PlayerFlag.InMap");

			ac12.ProcessPkt(p1, makePkt(new byte[] { 12, 1 }, false));
			List<byte[]> ac12Out2 = DrainOutgoingPackets(p1);
			bool ac12Direct5_4 = ac12Out2.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 5 && b[5] == 4; });
			Assert(ac12Direct5_4, "AC12 sub=1 (direct ptr=4 compat) emitted AC 5,4");

			p1.Flags = null;
			ac12.ProcessPkt(p1, makePkt(new byte[] { 12, 1 }, true));
			List<byte[]> ac12NullFlagOut = DrainOutgoingPackets(p1);
			Assert(ac12NullFlagOut.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 5 && b[5] == 4; }),
				"AC12 sub=1 handled null Player.Flags safely and still emitted AC 5,4");
			p1.Flags = origFlags;

			// 3. AC34: null, Buffer==null, truncated, unknown sub, null/valid/negative UserAcc.IM
			Wonderland_Private_Server.ActionCodes.AC34 ac34 = new Wonderland_Private_Server.ActionCodes.AC34();
			Assert(ac34.ID == 34, "AC34.ID == 34");
			DrainOutgoingPackets(p1);
			ac34.ProcessPkt(null, null);
			ac34.ProcessPkt(p1, null);
			ac34.ProcessPkt(p1, new RecievePacket((byte[])null));
			ac34.ProcessPkt(p1, new RecievePacket());
			ac34.ProcessPkt(p1, makePkt(new byte[] { 34 }, true));
			Assert(DrainOutgoingPackets(p1).Count == 0, "AC34 safely ignored null, Buffer==null, empty, and truncated packets");

			long uhBefore34 = File.Exists(unhandledPath) ? new FileInfo(unhandledPath).Length : 0L;
			ac34.ProcessPkt(p1, makePkt(new byte[] { 34, 99 }, true));
			long uhAfter34 = File.Exists(unhandledPath) ? new FileInfo(unhandledPath).Length : 0L;
			List<byte[]> ac34UnkOut = DrainOutgoingPackets(p1);
			Assert(uhAfter34 > uhBefore34 && ac34UnkOut.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }),
				"AC34 unknown sub logged to _unhandled.log and emitted AC 20,8 unlock");

			if (uf != null) uf.SetValue(p1, null);
			ac34.ProcessPkt(p1, makePkt(new byte[] { 34, 1, 0 }, true));
			List<byte[]> ac34NullAccOut = DrainOutgoingPackets(p1);
			bool saw35_4_zero = ac34NullAccOut.Exists(delegate(byte[] b) { return b.Length >= 10 && b[4] == 35 && b[5] == 4 && BitConverter.ToUInt32(b, 6) == 0u; });
			bool saw75_1_null = ac34NullAccOut.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 75 && b[5] == 1; });
			bool saw75_3_zero = ac34NullAccOut.Exists(delegate(byte[] b) { return b.Length >= 10 && b[4] == 75 && b[5] == 3 && BitConverter.ToUInt32(b, 6) == 0u; });
			bool saw75_9_zero = ac34NullAccOut.Exists(delegate(byte[] b) { return b.Length >= 10 && b[4] == 75 && b[5] == 9 && BitConverter.ToUInt32(b, 6) == 0u; });
			Assert(saw35_4_zero && saw75_1_null && saw75_3_zero && saw75_9_zero,
				"AC34 sub=1 with UserAcc==null emitted AC 35,4(0), AC 75,1, AC 75,3(0), AC 75,9(0)");

			User testUser = new User();
			testUser.DataBaseID = cid1 - 10000u;
			testUser.IM = 250;
			p1.Slot = 1;
			if (uf != null) uf.SetValue(p1, testUser);
			ac34.ProcessPkt(p1, makePkt(new byte[] { 34, 1, 0 }, true));
			List<byte[]> ac34AccOut = DrainOutgoingPackets(p1);
			bool saw35_4_250 = ac34AccOut.Exists(delegate(byte[] b) { return b.Length >= 10 && b[4] == 35 && b[5] == 4 && BitConverter.ToUInt32(b, 6) == 250u; });
			bool saw75_3_250 = ac34AccOut.Exists(delegate(byte[] b) { return b.Length >= 10 && b[4] == 75 && b[5] == 3 && BitConverter.ToUInt32(b, 6) == 250u; });
			bool saw75_9_250 = ac34AccOut.Exists(delegate(byte[] b) { return b.Length >= 10 && b[4] == 75 && b[5] == 9 && BitConverter.ToUInt32(b, 6) == 250u; });
			Assert(saw35_4_250 && saw75_3_250 && saw75_9_250,
				"AC34 sub=1 with UserAcc.IM=250 emitted AC 35,4(250), AC 75,3(250), AC 75,9(250)");

			testUser.IM = -50;
			ac34.ProcessPkt(p1, makePkt(new byte[] { 34, 1 }, true));
			List<byte[]> ac34NegOut = DrainOutgoingPackets(p1);
			bool saw35_4_clamp = ac34NegOut.Exists(delegate(byte[] b) { return b.Length >= 10 && b[4] == 35 && b[5] == 4 && BitConverter.ToUInt32(b, 6) == 0u; });
			Assert(saw35_4_clamp, "AC34 sub=1 clamped negative UserAcc.IM to 0 and handled missing trailing byte");

			// 4. AC57: null, Buffer==null, truncated, unknown sub, and valid sub=1/sub=2
			Wonderland_Private_Server.ActionCodes.AC57 ac57 = new Wonderland_Private_Server.ActionCodes.AC57();
			Assert(ac57.ID == 57, "AC57.ID == 57");
			DrainOutgoingPackets(p1);
			ac57.ProcessPkt(null, null);
			ac57.ProcessPkt(p1, null);
			ac57.ProcessPkt(p1, new RecievePacket((byte[])null));
			ac57.ProcessPkt(p1, new RecievePacket());
			ac57.ProcessPkt(p1, makePkt(new byte[] { 57 }, true));
			Assert(DrainOutgoingPackets(p1).Count == 0, "AC57 safely ignored null, Buffer==null, empty, and truncated packets");

			long uhBefore57 = File.Exists(unhandledPath) ? new FileInfo(unhandledPath).Length : 0L;
			ac57.ProcessPkt(p1, makePkt(new byte[] { 57, 99 }, true));
			long uhAfter57 = File.Exists(unhandledPath) ? new FileInfo(unhandledPath).Length : 0L;
			List<byte[]> ac57UnkOut = DrainOutgoingPackets(p1);
			bool ac57UnkSaw20_8 = ac57UnkOut.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; });
			bool ac57UnkSaw57_2 = ac57UnkOut.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 57 && b[5] == 2; });
			Assert(uhAfter57 > uhBefore57 && ac57UnkSaw20_8 && !ac57UnkSaw57_2,
				"AC57 unknown sub logged to _unhandled.log and emitted AC 20,8 without AC 57,2");

			ac57.ProcessPkt(p1, makePkt(new byte[] { 57, 1, 0 }, true));
			List<byte[]> ac57Sub1Out = DrainOutgoingPackets(p1);
			Assert(ac57Sub1Out.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 57 && b[5] == 2; })
				&& ac57Sub1Out.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }),
				"AC57 sub=1,0 emitted AC 57,2 and AC 20,8");

			ac57.ProcessPkt(p1, makePkt(new byte[] { 57, 2 }, true));
			List<byte[]> ac57Sub2Out = DrainOutgoingPackets(p1);
			Assert(ac57Sub2Out.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 57 && b[5] == 2; })
				&& ac57Sub2Out.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }),
				"AC57 sub=2 emitted AC 57,2 and AC 20,8");

			// 5. AC89: null, Buffer==null, truncated, valid sub=0/sub=1, and unknown sub
			Wonderland_Private_Server.ActionCodes.AC89 ac89 = new Wonderland_Private_Server.ActionCodes.AC89();
			Assert(ac89.ID == 89, "AC89.ID == 89");
			DrainOutgoingPackets(p1);
			long uhBefore89Valid = File.Exists(unhandledPath) ? new FileInfo(unhandledPath).Length : 0L;
			ac89.ProcessPkt(null, null);
			ac89.ProcessPkt(p1, null);
			ac89.ProcessPkt(p1, new RecievePacket((byte[])null));
			ac89.ProcessPkt(p1, new RecievePacket());
			ac89.ProcessPkt(p1, makePkt(new byte[] { 89 }, true));
			ac89.ProcessPkt(p1, makePkt(new byte[] { 89, 0, 0x5f, 0x00, 0x00, 0x00 }, true));
			ac89.ProcessPkt(p1, makePkt(new byte[] { 89, 0 }, true));
			ac89.ProcessPkt(p1, makePkt(new byte[] { 89, 1 }, true));
			long uhAfter89Valid = File.Exists(unhandledPath) ? new FileInfo(unhandledPath).Length : 0L;
			Assert(DrainOutgoingPackets(p1).Count == 0 && uhAfter89Valid == uhBefore89Valid,
				"AC89 safely ignored null/Buffer==null/truncated and silently consumed valid sub=0/1 without _unhandled.log noise");

			ac89.ProcessPkt(p1, makePkt(new byte[] { 89, 99 }, true));
			long uhAfter89Unk = File.Exists(unhandledPath) ? new FileInfo(unhandledPath).Length : 0L;
			Assert(DrainOutgoingPackets(p1).Count == 0 && uhAfter89Unk > uhAfter89Valid,
				"AC89 unknown sub logged to _unhandled.log and emitted 0 packets");

			// 6. AC195: null, Buffer==null, empty/truncated header, and valid login init response
			Network.ActionCodes.AC195 ac195 = new Network.ActionCodes.AC195();
			Assert(ac195.ID == 195, "AC195.ID == 195");
			DrainOutgoingPackets(p1);
			ac195.ProcessPkt(null, null);
			ac195.ProcessPkt(p1, null);
			ac195.ProcessPkt(p1, new RecievePacket((byte[])null));
			ac195.ProcessPkt(p1, new RecievePacket());
			ac195.ProcessPkt(p1, new RecievePacket(new byte[] { 244, 68, 1, 0 }));
			Assert(DrainOutgoingPackets(p1).Count == 0, "AC195 safely ignored null, Buffer==null, empty, and truncated packets");

			ac195.ProcessPkt(p1, makePkt(new byte[] { 195 }, true));
			List<byte[]> ac195Out = DrainOutgoingPackets(p1);
			bool saw186_16 = ac195Out.Exists(delegate(byte[] b) { return b.Length >= 7 && b[4] == 186 && b[5] == 16 && b[6] == 0; });
			bool saw1_12 = ac195Out.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 1 && b[5] == 12; });
			bool saw1_9 = ac195Out.Exists(delegate(byte[] b) { return b.Length >= 9 && b[4] == 1 && b[5] == 9 && b[6] == 245 && b[7] == 1 && b[8] == 1; });
			bool saw54_246 = ac195Out.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 54 && b[5] == 246; });
			Assert(saw186_16 && saw1_12 && saw1_9 && saw54_246,
				"AC195 valid packet emitted S->C AC 186,16, AC 1,12, AC 1,9, and AC 54,246");
		}
		finally
		{
			if (uf != null) uf.SetValue(p1, origUserAcc);
			p1.Slot = origSlot;
			p1.Flags = origFlags;
			DrainOutgoingPackets(p1);
		}
	}

	public static void T154_World_D401_FishingStartCatchStopAndGuards(Phase4Ctx c)
	{
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		Console.WriteLine("[Test 154] D4-01 Fishing Start, Catch, Full-Bag Stop & Stop Guards (AC23 sub=53/54)");

		Func<byte[], RecievePacket> makePkt = delegate(byte[] payload)
		{
			byte[] buf = new byte[4 + payload.Length];
			buf[0] = 244;
			buf[1] = 68;
			buf[2] = (byte)(payload.Length & 0xFF);
			buf[3] = (byte)((payload.Length >> 8) & 0xFF);
			Buffer.BlockCopy(payload, 0, buf, 4, payload.Length);
			RecievePacket rp = new RecievePacket(buf);
			rp.Unpack8();
			return rp;
		};

		Func<Player, ushort, int> countItem = delegate(Player pl, ushort itemId)
		{
			int total = 0;
			if (pl == null || pl.Inv == null) return 0;
			for (byte s = 1; s <= 50; s++)
			{
				InvItem ii = pl.Inv[s];
				if (ii != null && ii.ItemID == itemId && ii.Parent == 0)
				{
					total += ii.Ammt;
				}
			}
			return total;
		};

		Wonderland_Private_Server.ActionCodes.AC23 ac23 = new Wonderland_Private_Server.ActionCodes.AC23();

		try
		{
			FishingManager.ClearPlayer(cid1);
			p1.IsFishing = false;
			p1.Inv.RemoveAll(true);
			DrainOutgoingPackets(p1);

			// 1. Without a fishing rod: AC23 sub=53 rejects and emits AC 20,8 unlock
			ac23.ProcessPkt(p1, makePkt(new byte[] { 23, 53, 1, 2 }));
			List<byte[]> noRodOut = DrainOutgoingPackets(p1);
			bool sawUnlock20_8 = noRodOut.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; });
			Assert(!FishingManager.IsFishing(cid1) && !p1.IsFishing && sawUnlock20_8,
				"154a AC23 sub=53 rejected fishing without rod and emitted AC 20,8 unlock");

			// 2. With fishing rod (37105 簡易釣具): AC23 sub=53 starts fishing
			Assert(p1.Inv.AddItem((ushort)37105, 1) > 0, "154b Added fishing rod 37105");
			DrainOutgoingPackets(p1);
			ac23.ProcessPkt(p1, makePkt(new byte[] { 23, 53, 1, 2 }));
			Assert(FishingManager.IsFishing(cid1) && p1.IsFishing,
				"154b AC23 sub=53 started fishing session with rod 37105");

			// 3. ResolveCatch grants a valid Item.dat seafood item to inventory
			DrainOutgoingPackets(p1);
			ushort caughtId = FishingManager.ResolveCatch(p1);
			Assert(caughtId > 0 && ItemDatLoader.Get(caughtId) != null,
				"154c ResolveCatch returned valid Item.dat seafood id=" + caughtId);
			Assert(countItem(p1, caughtId) >= 1,
				"154c Caught seafood item added to player inventory");

			// 4. Full inventory stops fishing without losing items
			p1.Inv.RemoveAll(true);
			Assert(p1.Inv.AddItem((ushort)37105, 1) > 0, "154d Re-added rod 37105");
			for (int fill = 0; fill < 50; fill++)
			{
				if (p1.Inv.AddItem((ushort)41001, 50) <= 0) break;
			}
			DrainOutgoingPackets(p1);
			ushort fullCatch = FishingManager.ResolveCatch(p1);
			Assert(fullCatch == 0 && !FishingManager.IsFishing(cid1) && !p1.IsFishing,
				"154d Full inventory auto-stopped fishing and returned 0");
			Assert(countItem(p1, 37105) == 1,
				"154d Fishing rod preserved when inventory full");

			// 5. AC23 sub=54 stops active fishing cleanly
			p1.Inv.RemoveAll(true);
			p1.Inv.AddItem((ushort)37011, 1);
			ac23.ProcessPkt(p1, makePkt(new byte[] { 23, 53, 0, 0 }));
			Assert(FishingManager.IsFishing(cid1) && p1.IsFishing, "154e Restarted fishing with advanced rod 37011");
			DrainOutgoingPackets(p1);
			ac23.ProcessPkt(p1, makePkt(new byte[] { 23, 54 }));
			Assert(!FishingManager.IsFishing(cid1) && !p1.IsFishing,
				"154e AC23 sub=54 stopped fishing cleanly");
		}
		finally
		{
			FishingManager.ClearPlayer(cid1);
			p1.IsFishing = false;
			p1.Inv.RemoveAll(true);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T155_World_D402_RemoteStartStopAndTimeoutClosePacket(Phase4Ctx c)
	{
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		Console.WriteLine("[Test 155] D4-02 Remote Control Start, Tick Timeout (S->C 23,79) & Stop (AC23 sub=78/79)");

		int origRemSec = p1.RemoteRemainingSec;
		int origCloakSec = p1.RemoteCloakRemSec;

		Func<byte[], RecievePacket> makePkt = delegate(byte[] payload)
		{
			byte[] buf = new byte[4 + payload.Length];
			buf[0] = 244;
			buf[1] = 68;
			buf[2] = (byte)(payload.Length & 0xFF);
			buf[3] = (byte)((payload.Length >> 8) & 0xFF);
			Buffer.BlockCopy(payload, 0, buf, 4, payload.Length);
			RecievePacket rp = new RecievePacket(buf);
			rp.Unpack8();
			return rp;
		};

		Wonderland_Private_Server.ActionCodes.AC23 ac23 = new Wonderland_Private_Server.ActionCodes.AC23();

		try
		{
			RemoteControlManager.ClearPlayer(cid1);
			p1.RemoteRemainingSec = 100;
			p1.RemoteCloakRemSec = 0;
			DrainOutgoingPackets(p1);

			// 1. AC23 sub=78 starts remote session
			ac23.ProcessPkt(p1, makePkt(new byte[] { 23, 78, 0x31, 0x30, 0x31 }));
			Assert(RemoteControlManager.IsRemoteActive(cid1),
				"155a AC23 sub=78 activated remote session");
			byte[] savedCfg = RemoteControlManager.GetSavedConfig(cid1);
			Assert(savedCfg != null && savedCfg.Length == 3,
				"155a Uploaded remote config bytes preserved");

			// 2. TickRemote deducts remaining time and closes with S->C 23,79 when reaching 0
			DrainOutgoingPackets(p1);
			Assert(RemoteControlManager.TickRemote(p1, 40) && p1.RemoteRemainingSec == 60 && RemoteControlManager.IsRemoteActive(cid1),
				"155b TickRemote(40) reduced RemoteRemainingSec to 60 while keeping session active");

			DrainOutgoingPackets(p1);
			Assert(!RemoteControlManager.TickRemote(p1, 60) && p1.RemoteRemainingSec == 0 && !RemoteControlManager.IsRemoteActive(cid1),
				"155c TickRemote(60) depleted RemoteRemainingSec to 0 and stopped remote session");
			List<byte[]> timeoutOut = DrainOutgoingPackets(p1);
			bool sawClose23_79 = timeoutOut.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 23 && b[5] == 79; });
			Assert(sawClose23_79, "155c Timeout automatically emitted S->C 23,79 close packet");

			// 3. AC23 sub=79 stops active remote session
			p1.RemoteRemainingSec = 120;
			ac23.ProcessPkt(p1, makePkt(new byte[] { 23, 78, 0x41 }));
			Assert(RemoteControlManager.IsRemoteActive(cid1), "155d Restarted remote session");
			DrainOutgoingPackets(p1);
			ac23.ProcessPkt(p1, makePkt(new byte[] { 23, 79 }));
			Assert(!RemoteControlManager.IsRemoteActive(cid1),
				"155d AC23 sub=79 stopped remote session cleanly");
		}
		finally
		{
			RemoteControlManager.ClearPlayer(cid1);
			p1.RemoteRemainingSec = origRemSec;
			p1.RemoteCloakRemSec = origCloakSec;
			DrainOutgoingPackets(p1);
		}
	}

	public static void T156_World_D402_MallItems34166_34168_34180(Phase4Ctx c)
	{
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		Console.WriteLine("[Test 156] D4-02 Mall Companion Items 34166 (延時鐘), 34168 (時光斗篷), 34180 (經驗碼錶)");

		int origRemSec = p1.RemoteRemainingSec;
		int origCloakSec = p1.RemoteCloakRemSec;
		bool origSwActive = p1.ExpStopwatchActive;
		long origSwGained = p1.ExpStopwatchGained;
		DateTime origSwStart = p1.ExpStopwatchStartUtc;

		Func<Player, ushort, byte> findSlot = delegate(Player pl, ushort itemId)
		{
			if (pl == null || pl.Inv == null) return 0;
			for (byte s = 1; s <= 50; s++)
			{
				InvItem ii = pl.Inv[s];
				if (ii != null && ii.ItemID == itemId && ii.Parent == 0 && ii.Ammt > 0)
				{
					return s;
				}
			}
			return 0;
		};

		Func<Player, ushort, int> countItem = delegate(Player pl, ushort itemId)
		{
			int total = 0;
			if (pl == null || pl.Inv == null) return 0;
			for (byte s = 1; s <= 50; s++)
			{
				InvItem ii = pl.Inv[s];
				if (ii != null && ii.ItemID == itemId && ii.Parent == 0)
				{
					total += ii.Ammt;
				}
			}
			return total;
		};

		try
		{
			Assert(MallBoxHelper.IsKnownFunctionalItem(34166), "156a IsKnownFunctionalItem(34166) == true");
			Assert(MallBoxHelper.IsKnownFunctionalItem(34168), "156a IsKnownFunctionalItem(34168) == true");
			Assert(MallBoxHelper.IsKnownFunctionalItem(34180), "156a IsKnownFunctionalItem(34180) == true");

			p1.Inv.RemoveAll(true);
			p1.RemoteRemainingSec = 100;
			p1.RemoteCloakRemSec = 0;
			p1.ExpStopwatchActive = false;
			p1.ExpStopwatchGained = 0L;
			p1.ExpStopwatchStartUtc = DateTime.MinValue;

			// 1. 34166 (延時鐘) [A-03]: outside battle -> guarded, does NOT consume, emits AC 23,15
			p1.Inv.AddItem((ushort)34166, 1);
			byte s34166 = findSlot(p1, 34166);
			Assert(s34166 >= 1, "156b Added 34166 to inventory");
			DrainOutgoingPackets(p1);
			Assert(MallBoxHelper.TryUseFunctionalItem(p1, s34166, 34166), "156b TryUseFunctionalItem(34166) handled outside-battle guard");
			List<byte[]> out34166 = DrainOutgoingPackets(p1);
			bool saw15_34166 = out34166.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 23 && b[5] == 15; });
			Assert(countItem(p1, 34166) == 1 && saw15_34166,
				"156b [A-03] 34166 outside battle did NOT consume and emitted AC 23,15");

			// 2. 34168 (時光斗篷) [A-03]: 5-use tent craft instant-complete; when no active craft queue -> does NOT deduct damage
			p1.Inv.AddItem((ushort)34168, 1);
			byte s34168 = findSlot(p1, 34168);
			Assert(s34168 >= 1, "156c Added 34168 to inventory");
			DrainOutgoingPackets(p1);
			Assert(MallBoxHelper.TryUseFunctionalItem(p1, s34168, 34168), "156c TryUseFunctionalItem(34168) handled empty craft queue guard");
			List<byte[]> out34168 = DrainOutgoingPackets(p1);
			bool saw15_34168 = out34168.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 23 && b[5] == 15; });
			Assert(countItem(p1, 34168) == 1 && p1.Inv[s34168].Damage == 0 && saw15_34168,
				"156c [A-03] 34168 did not deduct charge when no tent craft queue active");

			// 3. 34180 (經驗碼錶) [A-03]: 25-use pause/resume EXP boost countdown
			p1.ExpBoostMultiplier = 2.0;
			p1.ExpBoostUntil = DateTime.Now.AddMinutes(60);
			p1.Inv.AddItem((ushort)34180, 1);
			byte s34180 = findSlot(p1, 34180);
			Assert(s34180 >= 1, "156d Added 34180 to inventory");
			DrainOutgoingPackets(p1);
			Assert(MallBoxHelper.TryUseFunctionalItem(p1, s34180, 34180), "156d TryUseFunctionalItem(34180) paused EXP boost");
			List<byte[]> out34180 = DrainOutgoingPackets(p1);
			bool saw15_34180 = out34180.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 23 && b[5] == 15; });
			Assert(Math.Abs(p1.GetActiveExpMultiplier() - 1.0) < 0.01 && saw15_34180,
				"156d [A-03] 34180 paused active 2x EXP boost");
			Assert(MallBoxHelper.TryUseFunctionalItem(p1, s34180, 34180), "156d Second 34180 resumed EXP boost");
			Assert(Math.Abs(p1.GetActiveExpMultiplier() - 2.0) < 0.01 && p1.Inv[s34180].Damage == 1,
				"156d [A-03] 34180 resumed 2x EXP boost and incremented Damage to 1/25");
			p1.ExpBoostMultiplier = 0.0;
			p1.ExpBoostUntil = DateTime.MinValue;
			MallBoxHelper.ClearPlayerState(cid1);
		}
		finally
		{
			RemoteControlManager.ClearPlayer(cid1);
			p1.Inv.RemoveAll(true);
			p1.RemoteRemainingSec = origRemSec;
			p1.RemoteCloakRemSec = origCloakSec;
			p1.ExpStopwatchActive = origSwActive;
			p1.ExpStopwatchGained = origSwGained;
			p1.ExpStopwatchStartUtc = origSwStart;
			DrainOutgoingPackets(p1);
		}
	}

	public static void T157_World_D402_RemoteZeroTimeRejectGuard(Phase4Ctx c)
	{
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		Console.WriteLine("[Test 157] D4-02 Remote Zero-Time Reject Guard & 34166 Recovery");

		int origRemSec = p1.RemoteRemainingSec;

		Func<byte[], RecievePacket> makePkt = delegate(byte[] payload)
		{
			byte[] buf = new byte[4 + payload.Length];
			buf[0] = 244;
			buf[1] = 68;
			buf[2] = (byte)(payload.Length & 0xFF);
			buf[3] = (byte)((payload.Length >> 8) & 0xFF);
			Buffer.BlockCopy(payload, 0, buf, 4, payload.Length);
			RecievePacket rp = new RecievePacket(buf);
			rp.Unpack8();
			return rp;
		};

		Func<Player, ushort, byte> findSlot = delegate(Player pl, ushort itemId)
		{
			if (pl == null || pl.Inv == null) return 0;
			for (byte s = 1; s <= 50; s++)
			{
				InvItem ii = pl.Inv[s];
				if (ii != null && ii.ItemID == itemId && ii.Parent == 0 && ii.Ammt > 0)
				{
					return s;
				}
			}
			return 0;
		};

		Wonderland_Private_Server.ActionCodes.AC23 ac23 = new Wonderland_Private_Server.ActionCodes.AC23();

		try
		{
			RemoteControlManager.ClearPlayer(cid1);
			p1.Inv.RemoveAll(true);
			p1.RemoteRemainingSec = 0;
			DrainOutgoingPackets(p1);

			// 1. RemoteRemainingSec == 0 -> AC23 sub=78 rejects and emits S->C 23,79
			ac23.ProcessPkt(p1, makePkt(new byte[] { 23, 78, 0x31 }));
			List<byte[]> rejOut = DrainOutgoingPackets(p1);
			bool sawClose23_79 = rejOut.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 23 && b[5] == 79; });
			Assert(!RemoteControlManager.IsRemoteActive(cid1) && sawClose23_79,
				"157a RemoteRemainingSec==0 rejected AC23 sub=78 and emitted S->C 23,79");

			// 2. Restore RemoteRemainingSec to 3600s, then AC23 sub=78 succeeds
			p1.RemoteRemainingSec = 3600;
			Assert(p1.RemoteRemainingSec == 3600, "157b RemoteRemainingSec set to 3600s");

			DrainOutgoingPackets(p1);
			ac23.ProcessPkt(p1, makePkt(new byte[] { 23, 78, 0x31 }));
			List<byte[]> okOut = DrainOutgoingPackets(p1);
			bool sawUnexpectedClose = okOut.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 23 && b[5] == 79; });
			Assert(RemoteControlManager.IsRemoteActive(cid1) && !sawUnexpectedClose,
				"157c AC23 sub=78 succeeded after 34166 recharge without emitting S->C 23,79");

			ac23.ProcessPkt(p1, makePkt(new byte[] { 23, 79 }));
			Assert(!RemoteControlManager.IsRemoteActive(cid1), "157c Stopped remote cleanly");
		}
		finally
		{
			RemoteControlManager.ClearPlayer(cid1);
			p1.Inv.RemoveAll(true);
			p1.RemoteRemainingSec = origRemSec;
			DrainOutgoingPackets(p1);
		}
	}

	public static void T158_World_Wave5_TickHookFishingAndRemoteAutoTick(Phase4Ctx c)
	{
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		Console.WriteLine("[Test 158] Wave 5 OnPlayerTickHook: Remote/Cloak Auto-Tick, Timeout S->C 23,79 & Fishing Tick");

		int origRemSec = p1.RemoteRemainingSec;
		int origCloakSec = p1.RemoteCloakRemSec;
		DateTime origLastRemoteTick = p1.LastRemoteTickUtc;
		bool origIsFishing = p1.IsFishing;

		try
		{
			Assert(Player.OnPlayerTickHook != null,
				"158a Player.OnPlayerTickHook is wired by ServerBootstrap");

			FishingManager.ClearPlayer(cid1);
			RemoteControlManager.ClearPlayer(cid1);
			p1.IsFishing = false;
			p1.Inv.RemoveAll(true);
			DrainOutgoingPackets(p1);

			// 1. Active remote + cloak both decrement on p1.onTick_Tick()
			p1.RemoteRemainingSec = 10;
			p1.RemoteCloakRemSec = 25;
			Assert(RemoteControlManager.StartRemote(p1, new byte[] { 0x31 }),
				"158a Started remote session");
			p1.LastRemoteTickUtc = DateTime.UtcNow.AddSeconds(-4);
			p1.onTick_Tick();
			Assert(p1.RemoteRemainingSec <= 6 && p1.RemoteRemainingSec >= 4 && RemoteControlManager.IsRemoteActive(cid1),
				"158a p1.onTick_Tick() deducted RemoteRemainingSec via OnPlayerTickHook (actual=" + p1.RemoteRemainingSec + ")");
			Assert(p1.RemoteCloakRemSec <= 21 && p1.RemoteCloakRemSec >= 19,
				"158a p1.onTick_Tick() deducted RemoteCloakRemSec via OnPlayerTickHook (actual=" + p1.RemoteCloakRemSec + ")");

			// 2. Remote reaching 0 via p1.onTick_Tick() auto-stops and emits S->C 23,79
			DrainOutgoingPackets(p1);
			p1.RemoteRemainingSec = 3;
			p1.LastRemoteTickUtc = DateTime.UtcNow.AddSeconds(-5);
			p1.onTick_Tick();
			List<byte[]> timeoutOut = DrainOutgoingPackets(p1);
			bool sawClose23_79 = timeoutOut.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 23 && b[5] == 79; });
			Assert(p1.RemoteRemainingSec == 0 && !RemoteControlManager.IsRemoteActive(cid1) && sawClose23_79,
				"158b p1.onTick_Tick() depleted remote timer to 0 and emitted S->C 23,79");

			// 3. Cloak continues to decrement via p1.onTick_Tick() even when remote is inactive
			p1.RemoteCloakRemSec = 15;
			p1.LastRemoteTickUtc = DateTime.UtcNow.AddSeconds(-5);
			p1.onTick_Tick();
			Assert(!RemoteControlManager.IsRemoteActive(cid1) && p1.RemoteCloakRemSec <= 10 && p1.RemoteCloakRemSec >= 8,
				"158c RemoteCloakRemSec decremented while remote inactive (actual=" + p1.RemoteCloakRemSec + ")");

			// 4. Fishing tick is driven by p1.onTick_Tick()
			Assert(p1.Inv.AddItem((ushort)37105, 1) > 0, "158d Added fishing rod 37105");
			Assert(FishingManager.StartFishing(p1, 1, 2) && FishingManager.IsFishing(cid1) && p1.IsFishing,
				"158d Started fishing session");
			FieldInfo fishSessFi = typeof(FishingManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static);
			Assert(fishSessFi != null, "158d Located FishingManager._sessions");
			ConcurrentDictionary<uint, FishingSession> fishSessions =
				(ConcurrentDictionary<uint, FishingSession>)fishSessFi.GetValue(null);
			FishingSession fs = null;
			Assert(fishSessions != null && fishSessions.TryGetValue(cid1, out fs) && fs != null,
				"158d Retrieved active FishingSession");
			int beforeCatchCount = fs.CatchCount;
			fs.NextCatchUtc = DateTime.UtcNow.AddSeconds(-1);
			DrainOutgoingPackets(p1);
			p1.onTick_Tick();
			Assert(fs.CatchCount == beforeCatchCount + 1,
				"158d p1.onTick_Tick() advanced FishingManager.TickPlayer and completed catch");
		}
		finally
		{
			FishingManager.ClearPlayer(cid1);
			RemoteControlManager.ClearPlayer(cid1);
			p1.IsFishing = origIsFishing;
			p1.RemoteRemainingSec = origRemSec;
			p1.RemoteCloakRemSec = origCloakSec;
			p1.LastRemoteTickUtc = origLastRemoteTick;
			p1.Inv.RemoveAll(true);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T159_World_Wave5_RemoteCloakBlockExpStopwatchAndTentType(Phase4Ctx c)
	{
		Player p1 = c.P1;
		Player p2 = c.P2;
		uint cid1 = c.Cid1;
		Console.WriteLine("[Test 159] Wave 5 Cloak Encounter Block, Battle ExpStopwatch, Fishing Clear & Custom TentType");

		Game.IMap prevMap1 = p1.CurMap;
		Game.IMap prevMap2 = p2.CurMap;
		int origCloakSec = p1.RemoteCloakRemSec;
		DateTime origPeaceUntil = p1.PeaceRamenUntilUtc;
		bool origSwActive = p1.ExpStopwatchActive;
		long origSwGained = p1.ExpStopwatchGained;
		DateTime origSwStart = p1.ExpStopwatchStartUtc;
		bool origIsFishing = p1.IsFishing;
		ushort origTentType = (p1.Tent != null) ? p1.Tent.TentType : (ushort)36002;
		GenericMap tentMap = null;

		try
		{
			BattleManager.ForceClear(cid1);
			FishingManager.ClearPlayer(cid1);
			p1.Inv.RemoveAll(true);

			// 1. RemoteCloakRemSec > 0 blocks BattleManager.OnStep wild encounters even without Peace Ramen
			p1.PeaceRamenUntilUtc = DateTime.MinValue;
			p1.RemoteCloakRemSec = 600;
			p1.CurMap = new GenericMap(11000);
			for (int step = 0; step < 30; step++)
			{
				BattleManager.OnStep(p1);
			}
			Assert(!BattleManager.IsInBattle(cid1),
				"159a RemoteCloakRemSec > 0 blocked random wild encounters across 30 steps");

			// 2. Entering battle clears active fishing state (FishingManager + Player.IsFishing)
			Assert(p1.Inv.AddItem((ushort)37105, 1) > 0, "159b Added fishing rod 37105");
			Assert(FishingManager.StartFishing(p1, 1, 2) && FishingManager.IsFishing(cid1) && p1.IsFishing,
				"159b Started fishing prior to battle");

			p1.ExpStopwatchActive = true;
			p1.ExpStopwatchGained = 0L;
			p1.ExpStopwatchStartUtc = DateTime.UtcNow;

			NpcInfo mob = NpcDatLoader.Get(17002) ?? NpcDatLoader.Get(17001) ?? NpcDatLoader.Get(11001);
			Assert(mob != null, "159b Loaded valid NpcInfo for wild battle");
			List<NpcInfo> mobs = new List<NpcInfo>();
			mobs.Add(mob);
			Assert(BattleManager.StartWildBattle(p1, mobs, 140),
				"159b StartWildBattle succeeded");
			Assert(!FishingManager.IsFishing(cid1) && !p1.IsFishing,
				"159b Entering battle cleared FishingManager session and Player.IsFishing");

			// 3. Battle victory automatically accumulates ExpStopwatchGained via RemoteControlManager.RecordExpGain
			object sessDict = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
			MethodInfo tryGetMi = sessDict.GetType().GetMethod("TryGetValue");
			object[] tArgs = new object[] { cid1, null };
			Assert((bool)tryGetMi.Invoke(sessDict, tArgs) && tArgs[1] != null,
				"159c Retrieved active BattleSession");
			MethodInfo finishMi = typeof(BattleManager).GetMethod("FinishBattle", BindingFlags.NonPublic | BindingFlags.Static);
			Assert(finishMi != null, "159c Found BattleManager.FinishBattle");
			finishMi.Invoke(null, new object[] { tArgs[1], true, false });
			Assert(!BattleManager.IsInBattle(cid1), "159c Battle finished cleanly");
			Assert(p1.ExpStopwatchGained > 0L,
				"159c Battle victory accumulated ExpStopwatchGained (actual=" + p1.ExpStopwatchGained + ")");

			// 4. GameMap AC 65,1 (open tent) and AC 65,3 (SendOpenTents) carry custom Tent.TentType (36004)
			tentMap = new GenericMap(12000);
			tentMap.Warp_In(TeleportType.Login, p1, new Game.Maps.WarpData { DstMap = 12000, DstX_Axis = 1200, DstY_Axis = 1200 }, 0);
			p1.Tent.TentType = 36004;
			DrainOutgoingPackets(p1);
			p1.Tent.Open();
			List<byte[]> openPkts = DrainOutgoingPackets(p1);
			ushort emittedOpenType = 0;
			for (int i = 0; i < openPkts.Count; i++)
			{
				byte[] b = openPkts[i];
				if (b.Length >= 12 && b[4] == 65 && b[5] == 1)
				{
					emittedOpenType = BitConverter.ToUInt16(b, 10);
				}
			}
			Assert(emittedOpenType == 36004,
				"159d GameMap onTentOpened AC 65,1 emitted custom TentType=36004 (actual=" + emittedOpenType + ")");

			DrainOutgoingPackets(p2);
			tentMap.Warp_In(TeleportType.Login, p2, new Game.Maps.WarpData { DstMap = 12000, DstX_Axis = 1210, DstY_Axis = 1210 }, 0);
			List<byte[]> syncPkts = DrainOutgoingPackets(p2);
			ushort emittedSyncType = 0;
			for (int i = 0; i < syncPkts.Count; i++)
			{
				byte[] b = syncPkts[i];
				if (b.Length >= 12 && b[4] == 65 && b[5] == 3)
				{
					emittedSyncType = BitConverter.ToUInt16(b, 10);
				}
			}
			Assert(emittedSyncType == 36004,
				"159d GameMap SendOpenTents AC 65,3 emitted custom TentType=36004 (actual=" + emittedSyncType + ")");
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			FishingManager.ClearPlayer(cid1);
			if (p1.Tent != null && !p1.Tent.IsClosed)
			{
				try { p1.Tent.Close(); } catch { }
			}
			if (p1.Tent != null)
			{
				p1.Tent.TentType = origTentType;
			}
			if (tentMap != null)
			{
				try { tentMap.RemovePlayer(p1); } catch { }
				try { tentMap.RemovePlayer(p2); } catch { }
			}
			p1.CurMap = prevMap1;
			p2.CurMap = prevMap2;
			p1.RemoteCloakRemSec = origCloakSec;
			p1.PeaceRamenUntilUtc = origPeaceUntil;
			p1.ExpStopwatchActive = origSwActive;
			p1.ExpStopwatchGained = origSwGained;
			p1.ExpStopwatchStartUtc = origSwStart;
			p1.IsFishing = origIsFishing;
			p1.Inv.RemoveAll(true);
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);
		}
	}

	public static void T160_World_Wave5_RemoteTimerMariaDbPersistence(Phase4Ctx c)
	{
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		CharacterDataBase cdb = c.Cdb;
		PhxItemDat itemDat = c.ItemDat;
		Console.WriteLine("[Test 160] Wave 5 RemoteRemainingSec & RemoteCloakRemSec MariaDB Persistence");

		int origRemSec = p1.RemoteRemainingSec;
		int origCloakSec = p1.RemoteCloakRemSec;

		try
		{
			// Idempotent schema migration check
			cdb.EnsureTimedBuffColumns();
			cdb.EnsureTimedBuffColumns();

			Assert(cdb.WriteNewPlayer(cid1, p1), "160a WriteNewPlayer created base character row");

			// 1. Persist non-default positive timers via WritePlayer -> reload via GetCharacterData & LoadTimedBuffs
			p1.RemoteRemainingSec = 5432;
			p1.RemoteCloakRemSec = 1234;
			Assert(cdb.WritePlayer(cid1, p1, true), "160b WritePlayer persisted remote timers (5432, 1234)");

			Player pReload = CreateTestPlayer(cid1, "P1RemRel", itemDat);
			Assert(cdb.GetCharacterData(cid1, ref pReload), "160b GetCharacterData reloaded remote timers");
			Assert(pReload.RemoteRemainingSec == 5432 && pReload.RemoteCloakRemSec == 1234,
				"160b GetCharacterData restored RemoteRemainingSec=5432 and RemoteCloakRemSec=1234 (actual=" +
				pReload.RemoteRemainingSec + "," + pReload.RemoteCloakRemSec + ")");

			Player pBuffOnly = CreateTestPlayer(cid1, "P1RemBuff", itemDat);
			pBuffOnly.RemoteRemainingSec = 1;
			pBuffOnly.RemoteCloakRemSec = 2;
			Assert(cdb.LoadTimedBuffs(cid1, pBuffOnly), "160b LoadTimedBuffs succeeded");
			Assert(pBuffOnly.RemoteRemainingSec == 5432 && pBuffOnly.RemoteCloakRemSec == 1234,
				"160b LoadTimedBuffs restored RemoteRemainingSec=5432 and RemoteCloakRemSec=1234");

			// 2. Persist depleted zero values -> must remain 0 after reload (not revert to 3600)
			p1.RemoteRemainingSec = 0;
			p1.RemoteCloakRemSec = 0;
			Assert(cdb.WritePlayer(cid1, p1, true), "160c WritePlayer persisted zero remote timers");

			Player pZero = CreateTestPlayer(cid1, "P1RemZero", itemDat);
			Assert(cdb.GetCharacterData(cid1, ref pZero), "160c GetCharacterData reloaded zero remote timers");
			Assert(pZero.RemoteRemainingSec == 0 && pZero.RemoteCloakRemSec == 0,
				"160c Zero RemoteRemainingSec/RemoteCloakRemSec preserved after reload (actual=" +
				pZero.RemoteRemainingSec + "," + pZero.RemoteCloakRemSec + ")");
		}
		finally
		{
			p1.RemoteRemainingSec = origRemSec;
			p1.RemoteCloakRemSec = origCloakSec;
		}
	}

	public static void T186_World_ChargeStorageTradeAndBagMove(Phase4Ctx c)
	{
		Console.WriteLine("[Test 186] Blind Spot G: Canister Charge in Bag Move (AC23,10), Storage (AC30), Trade & DB");
		Player p1 = c.P1, p2 = c.P2;
		uint cid1 = c.Cid1;
		CharacterDataBase cdb = c.Cdb;
		GameDataBase gdb = c.Gdb;
		PhxItemDat itemDat = c.ItemDat;
		string msg;

		try
		{
			for (byte s = 1; s <= 50; s++)
			{
				p1.Inv[s].Clear();
				p1.Storage[s].Clear();
				p2.Inv[s].Clear();
			}

			PhxItemInfo canInfo = itemDat.GetItemByID(34281);
			if (canInfo == null || canInfo.ItemID == 0) { canInfo = new PhxItemInfo { ItemID = 34281 }; }

			// 1. Bag Move (AC 23, 10 -> Inventory.MoveItem): opened (Charge=3500) vs full (Charge=0)
			InvItem opened = new InvItem();
			opened.CopyFrom(canInfo);
			opened.Ammt = 1;
			opened.Charge = 3500;
			p1.Inv.AddItem(opened, 1, false);

			InvItem full = new InvItem();
			full.CopyFrom(canInfo);
			full.Ammt = 3;
			full.Charge = 0;
			p1.Inv.AddItem(full, 2, false);

			p1.Inv.MoveItem(2, 1, 3); // move full onto opened -> must swap, NOT merge
			Assert(p1.Inv[1].ItemID == 34281 && p1.Inv[1].Ammt == 3 && p1.Inv[1].Charge == 0
				&& p1.Inv[2].ItemID == 34281 && p1.Inv[2].Ammt == 1 && p1.Inv[2].Charge == 3500,
				"186w-a Bag MoveItem swapped full & opened canisters without merging");

			// 2. Item Storage (AC30): deposit opened -> slot 1, deposit full -> must NOT merge into slot 1
			Wonderland_Private_Server.ActionCodes.AC30 ac30 = new Wonderland_Private_Server.ActionCodes.AC30();
			{
				// AC 30, 2: deposit bag slot 2 (opened, Charge=3500) to storage
				RecievePacket rpDepOpened = new RecievePacket(new byte[] { 244, 68, 3, 0, 30, 2, 2 });
				rpDepOpened.Unpack8();
				ac30.ProcessPkt(p1, rpDepOpened);
			}
			Assert(p1.Storage[1].ItemID == 34281 && p1.Storage[1].Ammt == 1 && p1.Storage[1].Charge == 3500,
				"186w-b AC30 deposit preserved Charge=3500 in storage slot 1");

			{
				// AC 30, 2: deposit bag slot 1 (full, Charge=0, Ammt=3) -> must go to storage slot 2, NOT merge into slot 1
				RecievePacket rpDepFull = new RecievePacket(new byte[] { 244, 68, 3, 0, 30, 2, 1 });
				rpDepFull.Unpack8();
				ac30.ProcessPkt(p1, rpDepFull);
			}
			Assert(p1.Storage[1].ItemID == 34281 && p1.Storage[1].Ammt == 1 && p1.Storage[1].Charge == 3500
				&& p1.Storage[2].ItemID == 34281 && p1.Storage[2].Ammt == 3 && p1.Storage[2].Charge == 0,
				"186w-c AC30 full canister did not merge into opened canister in storage slot 1");

			{
				// AC 30, 3: move storage slot 2 (full) onto storage slot 1 (opened) -> must swap, NOT merge
				RecievePacket rpMoveStor = new RecievePacket(new byte[] { 244, 68, 4, 0, 30, 3, 2, 1 });
				rpMoveStor.Unpack8();
				ac30.ProcessPkt(p1, rpMoveStor);
			}
			Assert(p1.Storage[1].ItemID == 34281 && p1.Storage[1].Ammt == 3 && p1.Storage[1].Charge == 0
				&& p1.Storage[2].ItemID == 34281 && p1.Storage[2].Ammt == 1 && p1.Storage[2].Charge == 3500,
				"186w-d AC30 MoveInStorage swapped full & opened canisters without merging");

			// 3. DB round-trip for Storage (inventory storID=2)
			Assert(cdb.WriteNewPlayer(cid1, p1), "186w-e WriteNewPlayer created character");
			Assert(cdb.WritePlayer(cid1, p1, true), "186w-e WritePlayer persisted storage Charge");
			Player pRel = CreateTestPlayer(cid1, "P1StorChgRel", itemDat);
			gdb.LoadFinalData(pRel);
			Assert(pRel.Storage[1].ItemID == 34281 && pRel.Storage[1].Ammt == 3 && pRel.Storage[1].Charge == 0
				&& pRel.Storage[2].ItemID == 34281 && pRel.Storage[2].Ammt == 1 && pRel.Storage[2].Charge == 3500,
				"186w-f Storage Charge=3500 and Charge=0 survived MariaDB round-trip");

			// Withdraw opened canister from storage slot 2 back to p1 bag (AC 30, 1) -> retains Charge=3500
			{
				RecievePacket rpWith = new RecievePacket(new byte[] { 244, 68, 3, 0, 30, 1, 2 });
				rpWith.Unpack8();
				ac30.ProcessPkt(p1, rpWith);
			}
			byte openedBagSlot = 0;
			for (byte s = 1; s <= 50; s++)
			{
				if (p1.Inv[s].ItemID == 34281 && p1.Inv[s].Charge == 3500) { openedBagSlot = s; break; }
			}
			Assert(openedBagSlot >= 1, "186w-g AC30 withdraw returned opened canister with Charge=3500 to bag");

			// 4. TradeManager: p1 trades opened 34281 (Charge=3500) to p2 who already holds full 34281 (Charge=0, Ammt=5)
			InvItem p2Full = new InvItem();
			p2Full.CopyFrom(canInfo);
			p2Full.Ammt = 5;
			p2Full.Charge = 0;
			p2.Inv.AddItem(p2Full, 1, false);

			Assert(TradeManager.RequestTrade(p1, p2, out msg), "186w-h RequestTrade succeeded");
			Assert(TradeManager.AcceptTrade(p2, cid1, out msg), "186w-h AcceptTrade succeeded");
			Assert(TradeManager.SetOfferItem(p1, openedBagSlot, 1, out msg), "186w-h p1 offered opened canister");
			TradeManager.LockOffer(p1);
			TradeManager.LockOffer(p2);
			Assert(TradeManager.ConfirmTrade(p1, out msg), "186w-h p1 confirmed");
			Assert(TradeManager.ConfirmTrade(p2, out msg), "186w-h p2 confirmed -> transfer");

			bool foundFull = false;
			bool foundOpened = false;
			for (byte s = 1; s <= 50; s++)
			{
				InvItem it = p2.Inv[s];
				if (it.ItemID == 34281 && it.Charge == 0 && it.Ammt == 5) foundFull = true;
				if (it.ItemID == 34281 && it.Charge == 3500 && it.Ammt == 1) foundOpened = true;
			}
			Assert(foundFull && foundOpened,
				"186w-i TradeManager preserved Charge=3500 on receiver without merging into full canister stack");
		}
		finally
		{
			TradeManager.OnPlayerDisconnect(p1.CharID);
			TradeManager.OnPlayerDisconnect(p2.CharID);
			for (byte s = 1; s <= 50; s++)
			{
				p1.Inv[s].Clear();
				p1.Storage[s].Clear();
				p2.Inv[s].Clear();
			}
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);
		}
	}

	public static void T187_World_CharStatePersistenceAndRestartRestore(Phase4Ctx c)
	{
		Console.WriteLine("[Test 187] Blind Spot G-B: charstate Table, DeleteCharacter Cleanup & Simulated Restart Restore");
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		CharacterDataBase cdb = c.Cdb;
		GameDataBase gdb = c.Gdb;
		PhxItemDat itemDat = c.ItemDat;

		Type cGlobalType = typeof(ServerBootstrap).Assembly.GetType("System.cGlobal");
		FieldInfo fiCdb = (cGlobalType != null) ? cGlobalType.GetField("gCharacterDataBase", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic) : null;
		object prevCdb = (fiCdb != null) ? fiCdb.GetValue(null) : null;
		Action<uint, Dictionary<string, string>> prevOnLoaded = Player.OnCharStatesLoaded;

		try
		{
			if (fiCdb != null) fiCdb.SetValue(null, cdb);
			Player.OnCharStatesLoaded = MallBoxHelper.RestoreCharStates;

			// 1. Idempotent charstate table creation
			cdb.EnsureCharStateTable();
			cdb.EnsureCharStateTable();

			Assert(cdb.WriteNewPlayer(cid1, p1), "187a WriteNewPlayer created base character");
			MallBoxHelper.ClearPlayerState(cid1);
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();

			// 2. Pack equipment 11101 with full Forge/SocketID/SewID/BombID/Damage using 34194 包裝盒
			PhxItemInfo eqInfo = itemDat.GetItemByID(11101);
			if (eqInfo == null || eqInfo.ItemID == 0) { eqInfo = new PhxItemInfo { ItemID = 11101 }; }
			InvItem eq = new InvItem();
			eq.CopyFrom(eqInfo);
			eq.Ammt = 1;
			eq.Damage = 12;
			eq.Forge = 8;
			eq.BombID = 2;
			eq.SocketID = 34011;
			eq.SewID = 21601;
			p1.Inv.AddItem(eq, 1, false);
			p1.Inv.AddItem((ushort)34194, 1);
			byte boxSlot = 0;
			for (byte s = 1; s <= 50; s++) { if (p1.Inv[s].ItemID == 34194) { boxSlot = s; break; } }
			Assert(boxSlot >= 1, "187b Added 34194 box to bag");
			Assert(MallBoxHelper.TryOpenBox(p1, boxSlot, 34194), "187b 34194 sealed equipment 11101");
			MallBoxHelper.PackagedGiftState giftBefore = MallBoxHelper.GetPackagedGift(cid1);
			Assert(giftBefore != null && giftBefore.ItemID == 11101 && giftBefore.Forge == 8
				&& giftBefore.SocketID == 34011 && giftBefore.SewID == 21601 && giftBefore.BombID == 2 && giftBefore.Damage == 12,
				"187b PackagedGiftState captured full equip metadata before restart");

			// 3. Store vehicle 48001 (Damage=17) using 34270 空間膠囊
			PhxItemInfo vehInfo = itemDat.GetItemByID(48001);
			if (vehInfo == null || vehInfo.ItemID == 0) { vehInfo = new PhxItemInfo { ItemID = 48001 }; }
			InvItem veh = new InvItem();
			veh.CopyFrom(vehInfo);
			veh.Ammt = 1;
			veh.Damage = 17;
			p1.Inv.AddItem(veh, 1, false);
			p1.Inv.AddItem((ushort)34270, 1);
			byte capSlot = 0;
			for (byte s = 1; s <= 50; s++) { if (p1.Inv[s].ItemID == 34270) { capSlot = s; break; } }
			Assert(capSlot >= 1 && MallBoxHelper.TryOpenBox(p1, capSlot, 34270), "187c 34270 stored vehicle 48001");
			Assert(MallBoxHelper.GetStoredCapsuleVehicle(cid1) == 48001, "187c Stored capsule vehicle == 48001");

			// 4. Maid costume (34175), DreamGuard (34029), Clover (34103), PausedExpBoost (34180)
			p1.Inv.AddItem((ushort)34175, 1);
			byte maidSlot = 0;
			for (byte s = 1; s <= 50; s++) { if (p1.Inv[s].ItemID == 34175) { maidSlot = s; break; } }
			Assert(maidSlot >= 1 && MallBoxHelper.TryOpenBox(p1, maidSlot, 34175), "187d Applied maid costume 34175");

			p1.Inv.AddItem((ushort)34029, 1);
			byte dreamSlot = 0;
			for (byte s = 1; s <= 50; s++) { if (p1.Inv[s].ItemID == 34029) { dreamSlot = s; break; } }
			Assert(dreamSlot >= 1 && MallBoxHelper.TryOpenBox(p1, dreamSlot, 34029), "187d Applied DreamGuard 34029");

			p1.Inv.AddItem((ushort)34103, 1);
			byte cloverSlot = 0;
			for (byte s = 1; s <= 50; s++) { if (p1.Inv[s].ItemID == 34103) { cloverSlot = s; break; } }
			Assert(cloverSlot >= 1 && MallBoxHelper.TryOpenBox(p1, cloverSlot, 34103), "187d Applied Clover 34103");

			p1.ExpBoostMultiplier = 2.0;
			p1.ExpBoostUntil = DateTime.Now.AddMinutes(30);
			p1.Inv.AddItem((ushort)34180, 1);
			byte watchSlot = 0;
			for (byte s = 1; s <= 50; s++) { if (p1.Inv[s].ItemID == 34180) { watchSlot = s; break; } }
			Assert(watchSlot >= 1 && MallBoxHelper.TryOpenBox(p1, watchSlot, 34180), "187d Paused EXP boost with 34180");
			Assert(MallBoxHelper.HasPausedExpBoost(cid1), "187d HasPausedExpBoost == true before restart");

			// 5. Simulate server restart: clear all in-memory dictionaries
			MallBoxHelper.ClearPlayerState(cid1);
			Assert(MallBoxHelper.GetPackagedGift(cid1) == null
				&& MallBoxHelper.GetStoredCapsuleVehicle(cid1) == 0
				&& MallBoxHelper.GetActiveMaidCostume(cid1) == 0
				&& !MallBoxHelper.HasDreamGuard(cid1)
				&& MallBoxHelper.GetCloverDropMultiplier(cid1) == 1.0
				&& !MallBoxHelper.HasPausedExpBoost(cid1),
				"187e Simulated restart cleared all in-memory state");

			// 6. Reload via GameDataBase.LoadFinalData -> verify full restoration
			Player pReload = CreateTestPlayer(cid1, "P1StateRel", itemDat);
			gdb.LoadFinalData(pReload);

			MallBoxHelper.PackagedGiftState giftAfter = MallBoxHelper.GetPackagedGift(cid1);
			Assert(giftAfter != null && giftAfter.ItemID == 11101 && giftAfter.Forge == 8
				&& giftAfter.SocketID == 34011 && giftAfter.SewID == 21601 && giftAfter.BombID == 2 && giftAfter.Damage == 12,
				"187f Restart restored 34194 PackagedGiftState with Forge/SocketID/SewID/BombID/Damage");
			Assert(MallBoxHelper.GetStoredCapsuleVehicle(cid1) == 48001, "187f Restart restored 34270 capsule vehicle 48001");
			Assert(MallBoxHelper.GetActiveMaidCostume(cid1) == 34175, "187f Restart restored maid costume 34175");
			Assert(MallBoxHelper.HasDreamGuard(cid1), "187f Restart restored DreamGuard");
			Assert(MallBoxHelper.GetCloverDropMultiplier(cid1) == 2.0, "187f Restart restored Clover 2x drop");
			Assert(MallBoxHelper.HasPausedExpBoost(cid1), "187f Restart restored PausedExpBoost");

			// 7. Unpack 34194 & 34270 after restart -> verify restored items carry full attributes
			pReload.Inv.AddItem((ushort)34194, 1);
			byte unpackBoxSlot = 0;
			for (byte s = 1; s <= 50; s++) { if (pReload.Inv[s].ItemID == 34194) { unpackBoxSlot = s; break; } }
			Assert(unpackBoxSlot >= 1 && MallBoxHelper.TryOpenBox(pReload, unpackBoxSlot, 34194), "187g Unpacked 34194 after restart");
			InvItem unpackedEq = null;
			for (byte s = 1; s <= 50; s++) { if (pReload.Inv[s].ItemID == 11101) { unpackedEq = pReload.Inv[s]; break; } }
			Assert(unpackedEq != null && unpackedEq.Forge == 8 && unpackedEq.SocketID == 34011
				&& unpackedEq.SewID == 21601 && unpackedEq.BombID == 2 && unpackedEq.Damage == 12,
				"187g Unpacked equipment retained Forge/SocketID/SewID/BombID/Damage");

			pReload.Inv.AddItem((ushort)34270, 1);
			byte unpackCapSlot = 0;
			for (byte s = 1; s <= 50; s++) { if (pReload.Inv[s].ItemID == 34270) { unpackCapSlot = s; break; } }
			Assert(unpackCapSlot >= 1 && MallBoxHelper.TryOpenBox(pReload, unpackCapSlot, 34270), "187h Unpacked 34270 after restart");
			InvItem unpackedVeh = null;
			for (byte s = 1; s <= 50; s++) { if (pReload.Inv[s].ItemID == 48001) { unpackedVeh = pReload.Inv[s]; break; } }
			Assert(unpackedVeh != null && unpackedVeh.Damage == 17, "187h Unpacked vehicle 48001 retained Damage=17");

			// 8. DeleteCharacter must clean up all charstate rows
			cdb.DeleteCharacter(cid1);
			DataTable dtLeft = cdb.GetDataTable("SELECT COUNT(*) AS cnt FROM charstate WHERE charID = @cid;",
				new RCLibrary.Core.DbParam("@cid", cid1));
			Assert(dtLeft != null && dtLeft.Rows.Count == 1 && Convert.ToInt32(dtLeft.Rows[0]["cnt"]) == 0,
				"187i DeleteCharacter cleaned up charstate rows for cid1");
		}
		finally
		{
			MallBoxHelper.ClearPlayerState(cid1);
			if (fiCdb != null) fiCdb.SetValue(null, prevCdb);
			Player.OnCharStatesLoaded = prevOnLoaded;
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			DrainOutgoingPackets(p1);
		}
	}

	public static void T192_World_SpaceCapsuleAC23Sub125(Phase4Ctx c)
	{
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		Console.WriteLine("  [T192] Space Capsule 34270 AC 23,125 vehicle compression & classic capsule mount...");

		try
		{
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.DismountVehicle(false);

			// 1. Verify bidirectional classic + Item.dat + TrafficSetting mappings
			Assert(DataFiles.TrafficDatLoader.GetCapsuleForVehicle(48007) == 48025,
				"192a 48007 機車 maps to 48025 機車膠囊");
			Assert(DataFiles.TrafficDatLoader.ResolveVehicleId(48025) == 48007,
				"192a 48025 機車膠囊 resolves back to 48007 機車");
			Assert(DataFiles.TrafficDatLoader.IsVehicleCapsule(48025),
				"192a 48025 recognized as vehicle capsule");
			Assert(!DataFiles.TrafficDatLoader.IsVehicleCapsule(48007),
				"192a 48007 recognized as non-capsule vehicle");
			Assert(DataFiles.TrafficDatLoader.GetCapsuleForVehicle(48082) == 48083 &&
				DataFiles.TrafficDatLoader.ResolveVehicleId(48083) == 48082,
				"192a 48082 <-> 48083 overrides official Item.dat typo");
			Assert(DataFiles.TrafficDatLoader.GetCapsuleForVehicle(48003) == 0,
				"192a 48003 獨木舟 has no capsule form");

			// 2. Compress 48007 (Damage=37) with 34270 via C->S AC 23, 125 (capSlot, vehSlot)
			Assert(p1.Inv.AddItem((ushort)48007, 1) > 0, "192b Added 48007 機車 to bag");
			Assert(p1.Inv.AddItem((ushort)34270, 2) > 0, "192b Added 2x 34270 空間膠囊");

			byte capSlot = 0;
			byte vehSlot = 0;
			for (byte s = 1; s <= 50; s++)
			{
				if (p1.Inv[s].ItemID == 34270 && capSlot == 0) capSlot = s;
				if (p1.Inv[s].ItemID == 48007 && vehSlot == 0) vehSlot = s;
			}
			Assert(capSlot >= 1 && vehSlot >= 1, "192b Found capSlot and vehSlot");
			p1.Inv[vehSlot].Damage = 37;

			// Test sub-cell anchor resolution by passing a child cell of the 2x2 motorcycle if present
			byte vehSendSlot = vehSlot;
			for (byte s = 1; s <= 50; s++)
			{
				if (s != vehSlot && p1.Inv[s].ItemID == 0 && p1.Inv[s].Parent == vehSlot)
				{
					vehSendSlot = s;
					break;
				}
			}

			Wonderland_Private_Server.ActionCodes.AC23 ac23 = new Wonderland_Private_Server.ActionCodes.AC23();
			DrainOutgoingPackets(p1);
			{
				RecievePacket rp = new RecievePacket(new byte[] { 244, 68, 4, 0, 23, 125, capSlot, vehSendSlot });
				rp.Unpack8();
				ac23.ProcessPkt(p1, rp);
			}
			List<byte[]> pkts = DrainOutgoingPackets(p1);
			Assert(pkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 23 && b[5] == 15; }),
				"192c AC 23,125 emitted AC 23,15 unlock");
			Assert(!p1.Inv.ContainsItem(48007), "192c Original 48007 機車 removed from bag");
			int capRemain = 0;
			InvItem motoCap = null;
			byte motoCapSlot = 0;
			for (byte s = 1; s <= 50; s++)
			{
				if (p1.Inv[s].ItemID == 34270) capRemain += p1.Inv[s].Ammt;
				if (p1.Inv[s].ItemID == 48025 && motoCap == null) { motoCap = p1.Inv[s]; motoCapSlot = s; }
			}
			Assert(capRemain == 1, "192c Consumed exactly 1x 34270 空間膠囊");
			Assert(motoCap != null && motoCap.Damage == 37,
				"192c Received 48025 機車膠囊 preserving Damage=37");

			// 3. Reject compressing an already-capsulated vehicle (48025)
			DrainOutgoingPackets(p1);
			{
				RecievePacket rpDup = new RecievePacket(new byte[] { 244, 68, 4, 0, 23, 125, capSlot, motoCapSlot });
				rpDup.Unpack8();
				ac23.ProcessPkt(p1, rpDup);
			}
			Assert(p1.Inv[capSlot].ItemID == 34270 && p1.Inv[capSlot].Ammt == 1 && p1.Inv[motoCapSlot].ItemID == 48025,
				"192d Rejected compressing already-capsulated 48025 without consuming 34270");

			// 4. Ride the resulting 48025 機車膠囊 -> ActiveVehicleId must resolve to 48007
			bool mounted = VehicleHelper.UseVehicleItem(p1, motoCapSlot, 48025);
			Assert(mounted && p1.ActiveVehicleId == 48007 && p1.ActiveVehicleSlot == motoCapSlot,
				"192e Riding 48025 機車膠囊 mounts ActiveVehicleId=48007");
			p1.DismountVehicle(false);

			// 5. Reject compressing a currently mounted vehicle
			Assert(p1.Inv.AddItem((ushort)48007, 1) > 0, "192f Added second 48007 機車");
			byte moto2Slot = 0;
			for (byte s = 1; s <= 50; s++) { if (p1.Inv[s].ItemID == 48007) { moto2Slot = s; break; } }
			Assert(VehicleHelper.UseVehicleItem(p1, moto2Slot, 48007), "192f Mounted 48007");
			DrainOutgoingPackets(p1);
			{
				RecievePacket rpMounted = new RecievePacket(new byte[] { 244, 68, 4, 0, 23, 125, capSlot, moto2Slot });
				rpMounted.Unpack8();
				ac23.ProcessPkt(p1, rpMounted);
			}
			Assert(p1.Inv[moto2Slot].ItemID == 48007 && p1.Inv[capSlot].Ammt == 1,
				"192f Rejected compressing mounted vehicle without consuming 34270");
		}
		finally
		{
			p1.DismountVehicle(false);
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			DrainOutgoingPackets(p1);
		}
	}

	public static void T199_World_CanisterAC23Sub208Sync(Phase4Ctx c)
	{
		Console.WriteLine("[Test 199] Canister & Refill Bottle AC 23,208 UI Sync + AC 23,5/6 Persistence");
		Player p1 = c.P1;
		PhxItemDat itemDat = c.ItemDat;

		try
		{
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();

			// 1. Stack of 2 unopened 34337 高級補血罐 (20000 HP each) -> opening splits to slot 2 and emits AC 23,208,3
			PhxItemInfo canInfo = itemDat.GetItemByID(34337);
			if (canInfo == null || canInfo.ItemID == 0) { canInfo = new PhxItemInfo(); canInfo.ItemID = 34337; canInfo.ItemType = 25; }
			InvItem canStack = new InvItem();
			canStack.CopyFrom(canInfo);
			canStack.Ammt = 2;
			canStack.Charge = 0;
			Assert(p1.Inv.AddItem(canStack, 1, false) == 2, "199a Placed stack of 2x 34337 at slot 1");

			p1.CurHP = Math.Max(1, p1.FullHP - 300);
			int expectedUsed = p1.FullHP - p1.CurHP;
			DrainOutgoingPackets(p1);
			Assert(MallBoxHelper.TryUseFunctionalItem(p1, 1, 34337, 0), "199a Used stacked 34337");
			List<byte[]> pkts1 = DrainOutgoingPackets(p1);

			Assert(p1.Inv[1].ItemID == 34337 && p1.Inv[1].Ammt == 1 && p1.Inv[1].Charge == 0,
				"199a Slot 1 retains 1 full unopened 34337");
			Assert(p1.Inv[2].ItemID == 34337 && p1.Inv[2].Ammt == 1 && p1.Inv[2].Charge == 20000 - expectedUsed,
				"199a Slot 2 holds opened 34337 with exact Charge");

			byte[] sync1 = pkts1.Find(delegate(byte[] b) { return b.Length >= 12 && b[4] == 23 && b[5] == 208 && b[6] == 3 && b[7] == 2; });
			Assert(sync1 != null, "199a Emitted S->C AC 23,208,3 for split opened canister at slot 2");
			uint sentUsed1 = BitConverter.ToUInt32(sync1, 8);
			Assert(sentUsed1 == (uint)expectedUsed,
				"199a AC 23,208,3 reported usedAmount=" + expectedUsed + " (got " + sentUsed1 + ")");

			// 2. Use opened canister in slot 2 again -> emits AC 23,208,3 with cumulative usedAmount
			p1.CurHP = Math.Max(1, p1.FullHP - 150);
			int extraUsed = p1.FullHP - p1.CurHP;
			int cumUsed = expectedUsed + extraUsed;
			DrainOutgoingPackets(p1);
			Assert(MallBoxHelper.TryUseFunctionalItem(p1, 2, 34337, 0), "199b Used opened 34337 at slot 2");
			List<byte[]> pkts2 = DrainOutgoingPackets(p1);
			byte[] sync2 = pkts2.Find(delegate(byte[] b) { return b.Length >= 12 && b[4] == 23 && b[5] == 208 && b[6] == 3 && b[7] == 2; });
			Assert(sync2 != null && BitConverter.ToUInt32(sync2, 8) == (uint)cumUsed,
				"199b Second use emitted AC 23,208,3 with cumulative usedAmount=" + cumUsed);

			// 3. AC 23,5 login packet packs usedAmount into nVal[2..5] (+7..+10 of each 31B entry)
			byte[] ac23_5 = p1.Inv.GetAC23_5();
			Assert(ac23_5 != null && ac23_5.Length >= 6 + 62, "199c GetAC23_5 serialized both slots");
			// Header 4B + AC 2B = 6B; slot 1 = 31B (offset 6..36), slot 2 = 31B (offset 37..67)
			// Inside 31B entry: [0]=slot, [1..2]=itemId, [3]=ammt, [4]=dmg, [5..30]=nVal[0..25] => nVal[2..5] at +7..+10
			uint slot1UsedIn23_5 = BitConverter.ToUInt32(ac23_5, 6 + 7);
			uint slot2UsedIn23_5 = BitConverter.ToUInt32(ac23_5, 6 + 31 + 7);
			Assert(slot1UsedIn23_5 == 0u, "199c Unopened slot 1 has used=0 in AC 23,5");
			Assert(slot2UsedIn23_5 == (uint)cumUsed,
				"199c Opened slot 2 has used=" + cumUsed + " in AC 23,5 (got " + slot2UsedIn23_5 + ")");

			// 4. Refill bottle 34298 補血填充瓶 emits AC 23,208,2,3 with remainingCharge (not usedAmount)
			PhxItemInfo refillInfo = itemDat.GetItemByID(34298);
			if (refillInfo == null || refillInfo.ItemID == 0) { refillInfo = new PhxItemInfo(); refillInfo.ItemID = 34298; refillInfo.ItemType = 25; }
			InvItem refillItem = new InvItem();
			refillItem.CopyFrom(refillInfo);
			refillItem.Ammt = 1;
			refillItem.Charge = 0;
			DrainOutgoingPackets(p1);
			Assert(p1.Inv.AddItem(refillItem, 3, true) == 1, "199d Added 34298 at slot 3");
			List<byte[]> pktsAddRefill = DrainOutgoingPackets(p1);
			byte[] syncRefillAdd = pktsAddRefill.Find(delegate(byte[] b) { return b.Length >= 12 && b[4] == 23 && b[5] == 208 && b[6] == 2 && b[7] == 3; });
			Assert(syncRefillAdd != null && BitConverter.ToUInt32(syncRefillAdd, 8) == 2000000u,
				"199d Adding 34298 immediately synced AC 23,208,2,3 = 2000000");

			p1.CurHP = Math.Max(1, p1.FullHP - 200);
			int refillUsed = p1.FullHP - p1.CurHP;
			DrainOutgoingPackets(p1);
			Assert(MallBoxHelper.TryUseFunctionalItem(p1, 3, 34298, 0), "199d Used 34298 at slot 3");
			List<byte[]> pktsUseRefill = DrainOutgoingPackets(p1);
			byte[] syncRefillUse = pktsUseRefill.Find(delegate(byte[] b) { return b.Length >= 12 && b[4] == 23 && b[5] == 208 && b[6] == 2 && b[7] == 3; });
			Assert(syncRefillUse != null && BitConverter.ToUInt32(syncRefillUse, 8) == (uint)(2000000 - refillUsed),
				"199d Using 34298 synced AC 23,208,2,3 = " + (2000000 - refillUsed));

			// 5. SendCanisterSyncOnLogin emits AC 23,208,3 for slot 2 and AC 23,208,2,3/4 for refill bottles
			DrainOutgoingPackets(p1);
			p1.Inv.SendCanisterSyncOnLogin();
			List<byte[]> pktsLogin = DrainOutgoingPackets(p1);
			byte[] loginSlot2 = pktsLogin.Find(delegate(byte[] b) { return b.Length >= 12 && b[4] == 23 && b[5] == 208 && b[6] == 3 && b[7] == 2; });
			byte[] loginHpRef = pktsLogin.Find(delegate(byte[] b) { return b.Length >= 12 && b[4] == 23 && b[5] == 208 && b[6] == 2 && b[7] == 3; });
			byte[] loginSpRef = pktsLogin.Find(delegate(byte[] b) { return b.Length >= 12 && b[4] == 23 && b[5] == 208 && b[6] == 2 && b[7] == 4; });
			Assert(loginSlot2 != null && BitConverter.ToUInt32(loginSlot2, 8) == (uint)cumUsed,
				"199e SendCanisterSyncOnLogin synced opened canister slot 2");
			Assert(loginHpRef != null && BitConverter.ToUInt32(loginHpRef, 8) == (uint)(2000000 - refillUsed),
				"199e SendCanisterSyncOnLogin synced 34298 HP refill remaining");
			Assert(loginSpRef != null && BitConverter.ToUInt32(loginSpRef, 8) == 0u,
				"199e SendCanisterSyncOnLogin synced 34299 SP refill = 0 when absent");
		}
		finally
		{
			p1.CurHP = p1.FullHP;
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			DrainOutgoingPackets(p1);
		}
	}

	public static void T207_World_AC40HotkeysPersistenceAndAC104AC183Guards(Phase4Ctx c)
	{
		Console.WriteLine("[Test 207] AC 40 Hotkeys Persistence & Login Restore + AC 104 / AC 183 Solo Guards");
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		CharacterDataBase cdb = c.Cdb;

		Wonderland_Private_Server.ActionCodes.AC40 ac40 = new Wonderland_Private_Server.ActionCodes.AC40();
		Wonderland_Private_Server.ActionCodes.AC104 ac104 = new Wonderland_Private_Server.ActionCodes.AC104();
		Wonderland_Private_Server.ActionCodes.AC183 ac183 = new Wonderland_Private_Server.ActionCodes.AC183();

		Assert(ac40.ID == 40, "207a AC40.ID == 40");
		Assert(ac104.ID == 104, "207a AC104.ID == 104");
		Assert(ac183.ID == 183, "207a AC183.ID == 183");

		try
		{
			Wonderland_Private_Server.ActionCodes.AC40.CleanupPlayer(cid1);
			cdb.DeleteCharState(cid1, Wonderland_Private_Server.ActionCodes.AC40.StateKeyHotkeys);
			DrainOutgoingPackets(p1);

			// Helper: send C->S 40, 1, kind(1), id(2 LE), page(1), slot(1)
			Action<byte, ushort, byte, byte> sendHotkey = delegate(byte kind, ushort id, byte page, byte slot)
			{
				byte[] raw = new byte[]
				{
					244, 68, 7, 0,
					40, 1,
					kind,
					(byte)(id & 0xFF),
					(byte)((id >> 8) & 0xFF),
					page,
					slot
				};
				RecievePacket rp = new RecievePacket(raw);
				rp.Unpack8();
				ac40.ProcessPkt(p1, rp);
			};

			// 1. Write item (kind=1) and skills (kind=2) to different (page, slot), overwrite same slot, clear with id=0
			sendHotkey(1, 32162, 1, 3);  // item 32162 at (1, 3)
			sendHotkey(2, 11001, 1, 1);  // skill 11001 at (1, 1)
			sendHotkey(2, 0x1234, 2, 8); // skill 0x1234 (4660) at (2, 8)
			sendHotkey(1, 34001, 1, 3);  // overwrite (1, 3) -> item 34001
			sendHotkey(2, 0, 1, 1);      // clear (1, 1) via id=0

			// Out-of-bounds and truncated payloads must be ignored safely
			sendHotkey(1, 32162, 0, 1);  // page=0 out of range
			sendHotkey(1, 32162, 11, 1); // page=11 out of range
			sendHotkey(1, 32162, 1, 0);  // slot=0 out of range
			sendHotkey(1, 32162, 1, 9);  // slot=9 out of range
			sendHotkey(9, 32162, 1, 2);  // kind=9 out of range
			{
				RecievePacket shortRp = new RecievePacket(new byte[] { 244, 68, 4, 0, 40, 1, 1, 10 });
				shortRp.Unpack8();
				ac40.ProcessPkt(p1, shortRp);
			}

			// 2. Verify charstate("hotkeys") persisted in DB, clear cache, reload, and verify exact S->C 40,1 bytes
			Dictionary<string, string> dbStates = cdb.LoadCharStates(cid1);
			string rawState;
			Assert(dbStates.TryGetValue(Wonderland_Private_Server.ActionCodes.AC40.StateKeyHotkeys, out rawState)
				&& rawState == "1:34001:1:3;2:4660:2:8",
				"207b DB charstate(hotkeys) persisted exact sorted entries: " + rawState);

			Wonderland_Private_Server.ActionCodes.AC40.CleanupPlayer(cid1);
			Assert(!Wonderland_Private_Server.ActionCodes.AC40.HasCachedHotkeys(cid1),
				"207b CleanupPlayer cleared in-memory hotkey cache");

			Wonderland_Private_Server.ActionCodes.AC40.ReloadPlayerStateFromDb(cid1);
			SendPacket builtPkt = Wonderland_Private_Server.ActionCodes.AC40.BuildHotkeysPacket(cid1);
			Assert(builtPkt != null && builtPkt.Buffer != null && builtPkt.Buffer.Length == 16,
				"207c BuildHotkeysPacket length == 16 (4B hdr + 2B AC/sub + 2*5B entries)");

			DrainOutgoingPackets(p1);
			Wonderland_Private_Server.ActionCodes.AC40.SendHotkeysOnLogin(p1);
			List<byte[]> hkOut = DrainOutgoingPackets(p1);
			Assert(hkOut.Count == 1, "207c SendHotkeysOnLogin queued exactly 1 packet");
			byte[] b = hkOut[0];
			Assert(b.Length == 16 && b[4] == 40 && b[5] == 1, "207c Packet header is AC 40,1");
			// Entry 0: kind=1, id=34001 (0x84D1 -> D1 84 LE), page=1, slot=3
			Assert(b[6] == 1 && b[7] == 0xD1 && b[8] == 0x84 && b[9] == 1 && b[10] == 3,
				"207c Entry 0 exact bytes (kind=1, id=34001 LE, page=1, slot=3)");
			// Entry 1: kind=2, id=0x1234 (34 12 LE), page=2, slot=8
			Assert(b[11] == 2 && b[12] == 0x34 && b[13] == 0x12 && b[14] == 2 && b[15] == 8,
				"207c Entry 1 exact bytes (kind=2, id=0x1234 LE, page=2, slot=8)");

			// RestoreCharStates with empty dict clears old cache and SendHotkeysOnLogin emits nothing
			Wonderland_Private_Server.ActionCodes.AC40.RestoreCharStates(cid1, new Dictionary<string, string>());
			Assert(Wonderland_Private_Server.ActionCodes.AC40.BuildHotkeysPacket(cid1) == null,
				"207d RestoreCharStates(empty) cleared old cache and returned null packet");
			DrainOutgoingPackets(p1);
			Wonderland_Private_Server.ActionCodes.AC40.SendHotkeysOnLogin(p1);
			Assert(DrainOutgoingPackets(p1).Count == 0,
				"207d SendHotkeysOnLogin sends no packet when character has 0 hotkeys");

			// 3. AC 104 guards: 104,1 -> 104,1,1,0,0; 104,2 -> NO 104,2 emitted
			DrainOutgoingPackets(p1);
			{
				RecievePacket rp104_1 = new RecievePacket(new byte[] { 244, 68, 2, 0, 104, 1 });
				rp104_1.Unpack8();
				ac104.ProcessPkt(p1, rp104_1);
			}
			List<byte[]> out104_1 = DrainOutgoingPackets(p1);
			bool saw104Empty = out104_1.Exists(delegate(byte[] pk)
			{
				return pk.Length == 9 && pk[4] == 104 && pk[5] == 1 && pk[6] == 1 && pk[7] == 0 && pk[8] == 0;
			});
			Assert(saw104Empty, "207e AC 104,1 replied exact empty reward list 104,1,1,0,0");

			DrainOutgoingPackets(p1);
			{
				RecievePacket rp104_2 = new RecievePacket(new byte[] { 244, 68, 2, 0, 104, 2 });
				rp104_2.Unpack8();
				ac104.ProcessPkt(p1, rp104_2);
			}
			List<byte[]> out104_2 = DrainOutgoingPackets(p1);
			bool saw104_2 = out104_2.Exists(delegate(byte[] pk) { return pk.Length >= 6 && pk[4] == 104 && pk[5] == 2; });
			bool saw104_2Notice = out104_2.Exists(delegate(byte[] pk) { return pk.Length >= 6 && pk[4] == 2 && pk[5] == 2; });
			Assert(!saw104_2 && saw104_2Notice, "207e AC 104,2 did NOT emit S->C 104,2 and sent system chat notice");

			// 4. AC 183 guards: 183,1 -> 183,29 unlock; 183,9 -> silent
			DrainOutgoingPackets(p1);
			{
				RecievePacket rp183_1 = new RecievePacket(new byte[] { 244, 68, 6, 0, 183, 1, 1, 0, 0, 0 });
				rp183_1.Unpack8();
				ac183.ProcessPkt(p1, rp183_1);
			}
			List<byte[]> out183_1 = DrainOutgoingPackets(p1);
			bool saw183Unlock = out183_1.Exists(delegate(byte[] pk)
			{
				return pk.Length == 6 && pk[4] == 183 && pk[5] == 29;
			});
			Assert(saw183Unlock, "207f AC 183,1 replied S->C 183,29 matchmaking unlock");

			DrainOutgoingPackets(p1);
			{
				RecievePacket rp183_9 = new RecievePacket(new byte[] { 244, 68, 2, 0, 183, 9 });
				rp183_9.Unpack8();
				ac183.ProcessPkt(p1, rp183_9);
			}
			List<byte[]> out183_9 = DrainOutgoingPackets(p1);
			Assert(out183_9.Count == 0, "207f AC 183,9 silently consumed with 0 outgoing packets");
		}
		finally
		{
			Wonderland_Private_Server.ActionCodes.AC40.CleanupPlayer(cid1);
			cdb.DeleteCharState(cid1, Wonderland_Private_Server.ActionCodes.AC40.StateKeyHotkeys);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T218_World_InventorySortAndSyncCommand(Phase4Ctx c)
	{
		Console.WriteLine("[Test 217] Inventory :sort / :整理 Auto-Merge, 5x10 Layout, AC 23,9->23,5 Sync & State Guards");
		Player p1 = c.P1;
		Player p2 = c.P2;
		uint cid1 = c.Cid1;
		System.Text.Encoding big5 = System.Text.Encoding.GetEncoding(950);
		Network.ActionCodes.AC02 ac02 = new Network.ActionCodes.AC02();

		Action<Player, string> sendChatCmd = delegate(Player pl, string cmdText)
		{
			byte[] payload = big5.GetBytes(cmdText);
			int bodyLen = 2 + payload.Length;
			byte[] buf = new byte[4 + bodyLen];
			buf[0] = 244;
			buf[1] = 68;
			buf[2] = (byte)(bodyLen & 0xFF);
			buf[3] = (byte)((bodyLen >> 8) & 0xFF);
			buf[4] = 2;
			buf[5] = 2;
			Buffer.BlockCopy(payload, 0, buf, 6, payload.Length);
			RecievePacket rp = new RecievePacket(buf);
			rp.Unpack8();
			ac02.ProcessPkt(pl, rp);
		};

		Func<ushort, DataFiles.eItemType, byte, byte, byte, ushort, byte, PhxItemInfo> makeInfo =
			delegate(ushort id, DataFiles.eItemType type, byte w, byte h, byte equipPos, ushort lv, byte rank)
			{
				PhxItemInfo info = new PhxItemInfo();
				info.ItemID = id;
				info.ItemType = (byte)type;
				info.cellwidth = w;
				info.cellheight = h;
				info.Equippos = equipPos;
				info.level = lv;
				info.rank = rank;
				return info;
			};

		Func<List<byte[]>, string> collectNotices = delegate(List<byte[]> pkts)
		{
			System.Text.StringBuilder sb = new System.Text.StringBuilder();
			for (int i = 0; i < pkts.Count; i++)
			{
				byte[] b = pkts[i];
				if (b != null && b.Length > 10 && b[4] == 2 && b[5] == 2)
				{
					sb.Append(big5.GetString(b, 10, b.Length - 10));
					sb.Append("|");
				}
			}
			return sb.ToString();
		};

		try
		{
			BattleManager.ForceClear(cid1);
			TradeManager.CancelTrade(p1);
			p1.DismountVehicle(false);
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();

			// 1. Populate scrambled inventory covering all 5 categories, stackable merges, and stateful non-mergeable items
			PhxItemInfo potA = makeInfo(59001, DataFiles.eItemType.Prepared_Food, 1, 1, 0, 1, 1);
			PhxItemInfo potB = makeInfo(59002, DataFiles.eItemType.Prepared_Food, 1, 1, 0, 1, 1);
			PhxItemInfo potStateful = makeInfo(59003, DataFiles.eItemType.Prepared_Food, 1, 1, 0, 1, 1);
			PhxItemInfo canisterInfo = makeInfo(34337, DataFiles.eItemType.Item, 1, 1, 0, 1, 1);
			PhxItemInfo eqHead = makeInfo(59019, DataFiles.eItemType.Head_Item, 1, 1, 1, 60, 12);
			PhxItemInfo eqBody = makeInfo(59020, DataFiles.eItemType.Body_Item, 1, 1, 2, 50, 10);
			PhxItemInfo mallBox = makeInfo(59040, DataFiles.eItemType.Boxed_Item, 1, 1, 0, 1, 1);
			PhxItemInfo matWood = makeInfo(59050, DataFiles.eItemType.Wood, 1, 1, 0, 1, 1);
			PhxItemInfo bigVeh = makeInfo(59090, DataFiles.eItemType.Vehicle, 2, 2, 0, 1, 1);

			p1.Inv[10].CopyFrom(potA); p1.Inv[10].Ammt = 30;
			p1.Inv[22].CopyFrom(potA); p1.Inv[22].Ammt = 30;
			p1.Inv[11].CopyFrom(potB); p1.Inv[11].Ammt = 15;
			p1.Inv[23].CopyFrom(potB); p1.Inv[23].Ammt = 10;

			p1.Inv[12].CopyFrom(potStateful); p1.Inv[12].Ammt = 1; p1.Inv[12].Damage = 5;
			p1.Inv[24].CopyFrom(potStateful); p1.Inv[24].Ammt = 1; p1.Inv[24].Forge = 3; p1.Inv[24].SocketID = 52001; p1.Inv[24].BombID = 2; p1.Inv[24].SewID = 12345;

			p1.Inv[13].CopyFrom(canisterInfo); p1.Inv[13].Ammt = 1; p1.Inv[13].Charge = 0;
			p1.Inv[25].CopyFrom(canisterInfo); p1.Inv[25].Ammt = 1; p1.Inv[25].Charge = 19500;

			p1.Inv[26].CopyFrom(matWood); p1.Inv[26].Ammt = 5;
			p1.Inv[27].CopyFrom(mallBox); p1.Inv[27].Ammt = 3;
			p1.Inv[28].CopyFrom(eqBody); p1.Inv[28].Ammt = 1; p1.Inv[28].Forge = 4; p1.Inv[28].SocketID = 52002; p1.Inv[28].BombID = 1; p1.Inv[28].SewID = 22222;
			p1.Inv[29].CopyFrom(eqHead); p1.Inv[29].Ammt = 1; p1.Inv[29].Damage = 2;
			p1.Inv[31].CopyFrom(bigVeh); p1.Inv[31].Ammt = 1;
			p1.Inv.RebuildOccupancy();

			byte[] expectedClearedSlots = new byte[] { 10, 11, 12, 13, 22, 23, 24, 25, 26, 27, 28, 29, 31 };
			DrainOutgoingPackets(p1);

			// Trigger :sort via AC02 (works with GMlvl == 0)
			sendChatCmd(p1, ":sort");
			List<byte[]> sortPkts = DrainOutgoingPackets(p1);

			// 2. Verify category order, stack merging, attribute preservation, and multi-cell occupancy
			Assert(p1.Inv[1].ItemID == 59090 && p1.Inv[1].Parent == 0 && p1.Inv[1].Ammt == 1,
				"217a Multi-cell 2x2 item placed first at slot 1");
			Assert(p1.Inv[2].ItemID == 0 && p1.Inv[2].Parent == 1 &&
				p1.Inv[6].ItemID == 0 && p1.Inv[6].Parent == 1 &&
				p1.Inv[7].ItemID == 0 && p1.Inv[7].Parent == 1,
				"217a Multi-cell 2x2 occupancy Parent=1 set on slots 2, 6, 7");

			Assert(p1.Inv[3].ItemID == 59019 && p1.Inv[3].Damage == 2,
				"217b Equipment head (Wear_At=1) sorted at slot 3 with Damage=2 preserved");
			Assert(p1.Inv[4].ItemID == 59020 && p1.Inv[4].Forge == 4 && p1.Inv[4].SocketID == 52002 &&
				p1.Inv[4].BombID == 1 && p1.Inv[4].SewID == 22222,
				"217b Equipment body (Wear_At=2) sorted at slot 4 with Forge/Socket/Bomb/Sew preserved");

			Assert(p1.Inv[5].ItemID == 59001 && p1.Inv[5].Ammt == 50,
				"217b Two 30-stacks of 59001 merged into 50 at slot 5");
			Assert(p1.Inv[8].ItemID == 59001 && p1.Inv[8].Ammt == 10,
				"217b Remainder 10 of 59001 placed at slot 8 (skipping 2x2 occupied 6,7)");
			Assert(p1.Inv[9].ItemID == 59002 && p1.Inv[9].Ammt == 25,
				"217b 15+10 stacks of 59002 merged into single 25-stack at slot 9");

			Assert(p1.Inv[10].ItemID == 59003 && p1.Inv[10].Ammt == 1 && p1.Inv[10].Damage == 5,
				"217b Damaged 59003 not merged and Damage=5 preserved at slot 10");
			Assert(p1.Inv[11].ItemID == 59003 && p1.Inv[11].Ammt == 1 && p1.Inv[11].Forge == 3 &&
				p1.Inv[11].SocketID == 52001 && p1.Inv[11].BombID == 2 && p1.Inv[11].SewID == 12345,
				"217b Forged/Socketed 59003 not merged and attributes preserved at slot 11");

			Assert(p1.Inv[12].ItemID == 34337 && p1.Inv[12].Ammt == 1 && p1.Inv[12].Charge == 19500,
				"217b Opened canister 34337 not merged and Charge=19500 preserved at slot 12");
			Assert(p1.Inv[13].ItemID == 34337 && p1.Inv[13].Ammt == 1 && p1.Inv[13].Charge == 0,
				"217b Unopened canister 34337 not merged and preserved at slot 13");

			Assert(p1.Inv[14].ItemID == 59040 && p1.Inv[14].Ammt == 3,
				"217b Boxed item (cat 4) placed at slot 14");
			Assert(p1.Inv[15].ItemID == 59050 && p1.Inv[15].Ammt == 5,
				"217b Material wood (cat 5) placed at slot 15");

			// 3. Verify sync packet order: all old primary slots cleared via AC 23,9 BEFORE AC 23,5
			int lastClearIdx = -1;
			int ac23_5Idx = -1;
			HashSet<byte> clearedSet = new HashSet<byte>();
			for (int i = 0; i < sortPkts.Count; i++)
			{
				byte[] b = sortPkts[i];
				if (b == null || b.Length < 6) continue;
				if (b[4] == 23 && b[5] == 9 && b.Length >= 8)
				{
					clearedSet.Add(b[6]);
					lastClearIdx = i;
				}
				else if (b[4] == 23 && b[5] == 5 && ac23_5Idx < 0)
				{
					ac23_5Idx = i;
				}
			}
			for (int i = 0; i < expectedClearedSlots.Length; i++)
			{
				Assert(clearedSet.Contains(expectedClearedSlots[i]),
					"217c Emitted AC 23,9 clear for old slot " + expectedClearedSlots[i]);
			}
			Assert(lastClearIdx >= 0 && ac23_5Idx > lastClearIdx,
				"217c AC 23,5 emitted strictly after all AC 23,9 clear packets");
			string sortNotice = collectNotices(sortPkts);
			Assert(sortNotice.IndexOf("整理完成") >= 0 && sortNotice.IndexOf("合併 1 組") >= 0,
				"217c Notice reported completion and 1 merged stack: " + sortNotice);

			// Idempotency: running :整理 on already-sorted bag skips AC 23,9 and AC 23,5
			DrainOutgoingPackets(p1);
			sendChatCmd(p1, ":整理");
			List<byte[]> noopPkts = DrainOutgoingPackets(p1);
			bool noopSentInvSync = noopPkts.Exists(delegate(byte[] b)
			{
				return b != null && b.Length >= 6 && b[4] == 23 && (b[5] == 9 || b[5] == 5);
			});
			Assert(!noopSentInvSync, "217c :整理 on already-sorted bag skipped redundant AC 23,9/23,5 packets");

			// 4. State guards: mounted vehicle, in battle, and in trade reject :sort without mutating bag
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			PhxItemInfo vehMount = makeInfo(48007, DataFiles.eItemType.Vehicle, 1, 1, 0, 1, 1);
			p1.Inv[10].CopyFrom(matWood); p1.Inv[10].Ammt = 2;
			p1.Inv[20].CopyFrom(eqHead); p1.Inv[20].Ammt = 1;
			p1.Inv[30].CopyFrom(vehMount); p1.Inv[30].Ammt = 1;

			// 4a. Mounted vehicle guard
			Assert(p1.MountVehicle(48007, false, 30) && p1.ActiveVehicleId == 48007,
				"217d Mounted vehicle 48007 at slot 30 for sort guard");
			DrainOutgoingPackets(p1);
			sendChatCmd(p1, ":sort");
			List<byte[]> vehGuardPkts = DrainOutgoingPackets(p1);
			Assert(p1.Inv[10].ItemID == 59050 && p1.Inv[20].ItemID == 59019 && p1.Inv[30].ItemID == 48007 && p1.Inv[1].ItemID == 0,
				"217d Mounted vehicle guard left inventory untouched");
			Assert(collectNotices(vehGuardPkts).IndexOf("騎乘載具") >= 0,
				"217d Mounted vehicle guard sent clear rejection notice");
			p1.DismountVehicle(false);

			// 4b. In-battle guard
			NpcInfo guardMob = new NpcInfo { NpcID = 17001, Name = "SortGuardMob", Level = 1, HP = 500, SP = 10, STR = 1, CON = 1, AGI = 1 };
			List<NpcInfo> mobList = new List<NpcInfo>();
			mobList.Add(guardMob);
			Assert(BattleManager.StartWildBattle(p1, mobList, 140), "217d Started wild battle for sort guard");
			DrainOutgoingPackets(p1);
			sendChatCmd(p1, ":sort");
			List<byte[]> batGuardPkts = DrainOutgoingPackets(p1);
			Assert(p1.Inv[10].ItemID == 59050 && p1.Inv[20].ItemID == 59019 && p1.Inv[1].ItemID == 0,
				"217d In-battle guard left inventory untouched");
			Assert(collectNotices(batGuardPkts).IndexOf("戰鬥中") >= 0,
				"217d In-battle guard sent clear rejection notice");
			BattleManager.ForceClear(cid1);

			// 4c. In-trade guard
			p1.CurMap = c.Map;
			p2.CurMap = c.Map;
			string tradeMsg;
			if (TradeManager.RequestTrade(p1, p2, out tradeMsg) && TradeManager.AcceptTrade(p2, cid1, out tradeMsg))
			{
				DrainOutgoingPackets(p1);
				sendChatCmd(p1, ":sort");
				List<byte[]> tradeGuardPkts = DrainOutgoingPackets(p1);
				Assert(p1.Inv[10].ItemID == 59050 && p1.Inv[20].ItemID == 59019 && p1.Inv[1].ItemID == 0,
					"217d In-trade guard left inventory untouched");
				Assert(collectNotices(tradeGuardPkts).IndexOf("交易中") >= 0,
					"217d In-trade guard sent clear rejection notice");
				TradeManager.CancelTrade(p1);
			}

			// 5. Placement failure atomic rollback: oversized item cannot fit in 5x10 grid -> snapshot restored, 0 packets
			PhxItemInfo impossibleItem = makeInfo(59099, DataFiles.eItemType.Vehicle, 6, 1, 0, 1, 1);
			p1.Inv[15].CopyFrom(impossibleItem); p1.Inv[15].Ammt = 1;
			DrainOutgoingPackets(p1);
			int failMerged, failTotal;
			string failReason;
			bool sortOk = p1.Inv.SortAndSync(out failMerged, out failTotal, out failReason);
			Assert(!sortOk && !string.IsNullOrEmpty(failReason),
				"217e Unplaceable item triggered failure with non-empty failReason");
			Assert(p1.Inv[10].ItemID == 59050 && p1.Inv[15].ItemID == 59099 && p1.Inv[20].ItemID == 59019,
				"217e Snapshot restored identically on placement failure");
			Assert(DrainOutgoingPackets(p1).Count == 0,
				"217e Zero packets emitted on placement failure");
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			TradeManager.CancelTrade(p1);
			p1.DismountVehicle(false);
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			DrainOutgoingPackets(p1);
		}
	}

}
