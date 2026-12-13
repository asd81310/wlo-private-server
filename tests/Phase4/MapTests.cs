#pragma warning disable 168
using System;
using System.Collections.Generic;
using System.IO;
using Game;
using Game.Maps;
using Network;
using Server;

// Domain: Map & Eve loaders (use dev.ps1 -TestFilter Map or T78)
public static partial class Phase4Tests
{
	public static void T78_Map_GenericMapBroadcastAndEveLoaderBoundsSafety(Phase4Ctx c)
	{
		Console.WriteLine("[Test 78] GenericMap Broadcast/RemovePlayer/Null Safety & EveWarpLoader/EveEventLoader Bounds Safety");
		Player p1 = c.P1;
		Player p2 = c.P2;

		GenericMap gm = new GenericMap(12000);
		IMap imap = gm;
		Assert(imap.MapID == 12000u, "GenericMap implements IMap with uint MapID 12000u");

		// 1. Null-player / null-warp / portalID == 0 safety
		gm.Warp_In(TeleportType.Login, null, null, 0);
		gm.Warp_Out(0, null, null, false);
		gm.RemovePlayer(null);
		Assert(gm.GetPlayersSnapshot().Length == 0, "Warp_In(null) did not add null player");
		Assert(!gm.Teleport(TeleportType.Regular, null, 1, null), "Teleport(null player) returns false safely");
		Assert(!gm.HasPortal(0), "HasPortal(0) returns false");
		Assert(gm.HasPortal(1), "GenericMap(12000).HasPortal(1) returns true");

		GenericMap unknownMap = new GenericMap(65534);
		Assert(!unknownMap.HasPortal(1), "Unknown map GenericMap(65534).HasPortal(1) returns false");

		// 2. Warp_In two online players + Broadcast (null / ALL / Ex / To / null To / offline skip)
		gm.Warp_In(TeleportType.Login, p1, new WarpData { DstMap = 12000, DstX_Axis = 500, DstY_Axis = 500 }, 0);
		gm.Warp_In(TeleportType.Login, p2, new WarpData { DstMap = 12000, DstX_Axis = 520, DstY_Axis = 500 }, 0);
		Assert(gm.GetPlayersSnapshot().Length == 2, "GenericMap snapshot contains both warped-in players");
		DrainOutgoingPackets(p1);
		DrainOutgoingPackets(p2);

		gm.Broadcast(null);
		gm.Broadcast(null, "Ex", p1.CharID);
		gm.Broadcast(Tools.FromFormat("bb", 2, 2), null);
		Assert(DrainOutgoingPackets(p1).Count == 0 && DrainOutgoingPackets(p2).Count == 0,
			"Null packet or null broadcast mode sends nothing and does not throw");

		// Exclude P1 via "Ex"
		gm.Broadcast(Tools.FromFormat("bbd", 10, 3, p1.CharID), "Ex", p1.CharID);
		List<byte[]> p1Ex = DrainOutgoingPackets(p1);
		List<byte[]> p2Ex = DrainOutgoingPackets(p2);
		Assert(p1Ex.Count == 0 && p2Ex.Count == 1, "Broadcast Ex excluded P1 and delivered to P2");

		// "Ex" with null To array must not throw ArgumentNullException
		gm.Broadcast(Tools.FromFormat("bb", 2, 2), "Ex", (object[])null);
		Assert(DrainOutgoingPackets(p1).Count == 1 && DrainOutgoingPackets(p2).Count == 1,
			"Broadcast Ex with null To array delivers to all online players safely");

		// "To" targeting P1 with a null element in To array
		gm.Broadcast(Tools.FromFormat("bb", 2, 2), "To", null, p1.CharID);
		Assert(DrainOutgoingPackets(p1).Count == 1 && DrainOutgoingPackets(p2).Count == 0,
			"Broadcast To delivered only to P1 and safely ignored null target element");

		// Disconnected player must be skipped by Warp_In and Broadcast
		Player offline = CreateTestPlayer(9999997u, "TestOfflineMap", c.ItemDat);
		gm.Warp_In(TeleportType.Login, offline, new WarpData { DstMap = 12000, DstX_Axis = 540, DstY_Axis = 500 }, 0);
		DrainOutgoingPackets(p1);
		DrainOutgoingPackets(p2);
		DrainOutgoingPackets(offline);
		offline.Disconnect();
		gm.Broadcast(Tools.FromFormat("bb", 2, 2));
		Assert(DrainOutgoingPackets(p1).Count == 1 && DrainOutgoingPackets(p2).Count == 1 && DrainOutgoingPackets(offline).Count == 0,
			"Broadcast ALL skipped disconnected player");

		// 3. RemovePlayer safety (notifies remaining players with AC 1,1 and is idempotent)
		DrainOutgoingPackets(p1);
		DrainOutgoingPackets(p2);
		gm.RemovePlayer(p2);
		Player[] afterRemove = gm.GetPlayersSnapshot();
		Assert(afterRemove.Length == 1 && afterRemove[0].CharID == p1.CharID,
			"RemovePlayer removed P2 and pruned disconnected player from snapshot");
		List<byte[]> p1Leave = DrainOutgoingPackets(p1);
		bool gotLeavePkt = false;
		for (int i = 0; i < p1Leave.Count; i++)
		{
			byte[] b = p1Leave[i];
			if (b.Length >= 10 && b[4] == 1 && b[5] == 1 && BitConverter.ToUInt32(b, 6) == p2.CharID)
			{
				gotLeavePkt = true;
				break;
			}
		}
		Assert(gotLeavePkt, "RemovePlayer broadcast AC 1,1 leave packet for P2 to P1");
		gm.RemovePlayer(p2);
		gm.RemovePlayer(null);
		gm.RemovePlayer(p1);
		Assert(gm.GetPlayersSnapshot().Length == 0, "RemovePlayer is idempotent and clears remaining player");

		// 4. EveWarpLoader & EveEventLoader bounds and fallback safety
		Assert(!EveWarpLoader.IsKnownMap(0), "EveWarpLoader.IsKnownMap(0) == false");
		Assert(!EveWarpLoader.IsKnownMap(65534), "EveWarpLoader.IsKnownMap(65534) == false");
		Assert(EveWarpLoader.GetWarp(0, 1) == null, "EveWarpLoader.GetWarp(0, 1) == null");
		Assert(EveWarpLoader.GetWarp(65534, 1) == null, "EveWarpLoader.GetWarp(65534, 1) == null");
		Assert(EveWarpLoader.GetWarp(12000, 0) == null, "EveWarpLoader.GetWarp(12000, 0) == null");
		Assert(EveWarpLoader.GetWarp(12000, 9999) == null, "EveWarpLoader.GetWarp(12000, 9999) == null");

		Assert(EveEventLoader.GetMap(0) == null, "EveEventLoader.GetMap(0) == null");
		Assert(EveEventLoader.GetMap(65534) == null, "EveEventLoader.GetMap(65534) == null");
		Assert(EveEventLoader.GetNpc(12000, 0) == null, "EveEventLoader.GetNpc(12000, 0) == null");
		Assert(EveEventLoader.GetNpc(65534, 1) == null, "EveEventLoader.GetNpc(65534, 1) == null");
		Assert(EveEventLoader.GetDoor(12000, 0) == null, "EveEventLoader.GetDoor(12000, 0) == null");
		Assert(EveEventLoader.GetDoor(65534, 1) == null, "EveEventLoader.GetDoor(65534, 1) == null");
		Assert(EveEventLoader.GetEvent(12000, 0) == null, "EveEventLoader.GetEvent(12000, 0) == null");
		Assert(EveEventLoader.GetEvent(65534, 1) == null, "EveEventLoader.GetEvent(65534, 1) == null");
		Assert(EveEventLoader.GetGroundItems(65534) == null, "EveEventLoader.GetGroundItems(65534) == null");
		Assert(EveEventLoader.GetShops(65534) == null, "EveEventLoader.GetShops(65534) == null");
		Assert(EveEventLoader.GetPreEvents(65534) == null, "EveEventLoader.GetPreEvents(65534) == null");
		Assert(EveEventLoader.GetBattleGroup(12000, 0) == null, "EveEventLoader.GetBattleGroup(12000, 0) == null");
		Assert(EveEventLoader.GetBattleGroup(65534, 1) == null, "EveEventLoader.GetBattleGroup(65534, 1) == null");

		// Empty / missing file load fallback must return false without clobbering loaded tables
		string emptyFile = Path.Combine(Path.GetTempPath(), "wlo_b6t6_empty_eve.bin");
		File.WriteAllBytes(emptyFile, new byte[0]);
		try
		{
			Assert(!EveWarpLoader.Load(null), "EveWarpLoader.Load(null) returns false");
			Assert(!EveWarpLoader.Load(""), "EveWarpLoader.Load(\"\") returns false");
			Assert(!EveWarpLoader.Load(emptyFile), "EveWarpLoader.Load(empty file) returns false");
			Assert(!EveEventLoader.Load(null), "EveEventLoader.Load(null) returns false");
			Assert(!EveEventLoader.Load(""), "EveEventLoader.Load(\"\") returns false");
			Assert(!EveEventLoader.Load(emptyFile), "EveEventLoader.Load(empty file) returns false");
		}
		finally
		{
			try { if (File.Exists(emptyFile)) File.Delete(emptyFile); } catch { }
		}

		// 5. Authentic 12000 / 60000 / 12052 tables remain intact (T18/T48 compatibility)
		WarpData w12000 = EveWarpLoader.GetWarp(12000, 2);
		WarpData w60000 = EveWarpLoader.GetWarp(60000, 4);
		EvNpc d12052 = EveEventLoader.GetDoor(12052, 1);
		Assert(w12000 != null && w12000.DstMap == 60001, "Preserved authentic 12000 wid #2 -> 60001");
		Assert(w60000 != null && w60000.DstMap == 12000, "Preserved authentic 60000 wid #4 -> 12000");
		Assert(d12052 != null, "Preserved authentic 12052 door #1");
	}
}
