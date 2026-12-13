#pragma warning disable 168
using System;
using System.Collections.Generic;
using System.IO;
using DataFiles;
using Game;
using Game.Maps;
using Network;
using Server;

// Domain: Map & Eve loaders (use dev.ps1 -TestFilter Map or T78/T81)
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

	public static void T81_Map_DatLoadersBoundsAndNullSafety(Phase4Ctx c)
	{
		Console.WriteLine("[Test 81] All 7 DataFiles Loaders Atomic Load, Bounds & Null Safety");

		// 1. Snapshot pre-loaded counts from ServerBootstrap
		Assert(ItemDatLoader.Loaded && ItemDatLoader.Count > 0, "ItemDatLoader preloaded (" + ItemDatLoader.Count + ")");
		Assert(NpcDatLoader.Loaded && NpcDatLoader.Count > 0, "NpcDatLoader preloaded (" + NpcDatLoader.Count + ")");
		Assert(SkillDatLoader.Loaded && SkillDatLoader.Count > 0, "SkillDatLoader preloaded (" + SkillDatLoader.Count + ")");
		Assert(CompoundDatLoader.Loaded && CompoundDatLoader.Count > 0, "CompoundDatLoader preloaded (" + CompoundDatLoader.Count + ")");
		Assert(Compound2DatLoader.Loaded && Compound2DatLoader.Count > 0, "Compound2DatLoader preloaded (" + Compound2DatLoader.Count + ")");
		Assert(TrafficDatLoader.Loaded && TrafficDatLoader.Count > 0, "TrafficDatLoader preloaded (" + TrafficDatLoader.Count + ")");
		Assert(MarkDatLoader.Loaded && MarkDatLoader.Count > 0, "MarkDatLoader preloaded (" + MarkDatLoader.Count + ")");

		int origItemCount = ItemDatLoader.Count;
		int origNpcCount = NpcDatLoader.Count;
		int origSkillCount = SkillDatLoader.Count;
		int origCompoundCount = CompoundDatLoader.Count;
		int origCompound2Count = Compound2DatLoader.Count;
		int origTrafficCount = TrafficDatLoader.Count;
		int origMarkCount = MarkDatLoader.Count;

		// 2. Load(null / "" / missing / 0-byte temp / corrupt temp) must return false without clobbering cache
		string missingPath = Path.Combine(Path.GetTempPath(), "wlo_t81_nonexistent_" + Guid.NewGuid().ToString("N") + ".dat");
		string emptyFile = Path.GetTempFileName();
		string corruptFile = Path.GetTempFileName();
		try
		{
			File.WriteAllBytes(emptyFile, new byte[0]);
			File.WriteAllBytes(corruptFile, new byte[] { 0xFF, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C });

			string[] badPaths = new string[] { null, "", missingPath, emptyFile, corruptFile };
			for (int i = 0; i < badPaths.Length; i++)
			{
				string p = badPaths[i];
				Assert(!ItemDatLoader.Load(p), "ItemDatLoader.Load(bad#" + i + ") returns false");
				Assert(!NpcDatLoader.Load(p), "NpcDatLoader.Load(bad#" + i + ") returns false");
				Assert(!SkillDatLoader.Load(p), "SkillDatLoader.Load(bad#" + i + ") returns false");
				Assert(!CompoundDatLoader.Load(p), "CompoundDatLoader.Load(bad#" + i + ") returns false");
				Assert(!Compound2DatLoader.Load(p), "Compound2DatLoader.Load(bad#" + i + ") returns false");
				Assert(!TrafficDatLoader.Load(p), "TrafficDatLoader.Load(bad#" + i + ") returns false");
				Assert(!MarkDatLoader.Load(p), "MarkDatLoader.Load(bad#" + i + ") returns false");
			}
		}
		finally
		{
			try { if (File.Exists(emptyFile)) File.Delete(emptyFile); } catch { }
			try { if (File.Exists(corruptFile)) File.Delete(corruptFile); } catch { }
		}

		// Verify all 7 cached tables remained completely intact
		Assert(ItemDatLoader.Loaded && ItemDatLoader.Count == origItemCount, "ItemDatLoader cache preserved (" + ItemDatLoader.Count + ")");
		Assert(NpcDatLoader.Loaded && NpcDatLoader.Count == origNpcCount, "NpcDatLoader cache preserved (" + NpcDatLoader.Count + ")");
		Assert(SkillDatLoader.Loaded && SkillDatLoader.Count == origSkillCount, "SkillDatLoader cache preserved (" + SkillDatLoader.Count + ")");
		Assert(CompoundDatLoader.Loaded && CompoundDatLoader.Count == origCompoundCount, "CompoundDatLoader cache preserved (" + CompoundDatLoader.Count + ")");
		Assert(Compound2DatLoader.Loaded && Compound2DatLoader.Count == origCompound2Count, "Compound2DatLoader cache preserved (" + Compound2DatLoader.Count + ")");
		Assert(TrafficDatLoader.Loaded && TrafficDatLoader.Count == origTrafficCount, "TrafficDatLoader cache preserved (" + TrafficDatLoader.Count + ")");
		Assert(MarkDatLoader.Loaded && MarkDatLoader.Count == origMarkCount, "MarkDatLoader cache preserved (" + MarkDatLoader.Count + ")");

		// 3. Unknown IDs (0, 65535), null inputs, and negative params safe fallback
		Assert(ItemDatLoader.Get(0) == null && ItemDatLoader.Get(65535) == null, "ItemDatLoader.Get(0/65535) == null");
		Assert(ItemDatLoader.FindByName(null) == 0 && ItemDatLoader.FindByName("") == 0 && ItemDatLoader.FindByName("   ") == 0,
			"ItemDatLoader.FindByName(null/empty/whitespace) == 0");
		Assert(ItemDatLoader.GetByTypeAndRankRange(1, 10, 5).Count == 0 && ItemDatLoader.GetByTypeAndRankRange(1, -10, -1).Count == 0,
			"ItemDatLoader.GetByTypeAndRankRange invalid/negative range returns empty");
		Assert(ItemDatLoader.GetAll() != null, "ItemDatLoader.GetAll() != null");

		Assert(NpcDatLoader.Get(0) == null && NpcDatLoader.Get(65535) == null, "NpcDatLoader.Get(0/65535) == null");
		Assert(!NpcDatLoader.IsCapturable(null), "NpcDatLoader.IsCapturable(null) == false");
		List<NpcInfo> pickedNullRng = NpcDatLoader.PickWildMobs(0, 0, null);
		Assert(pickedNullRng != null && pickedNullRng.Count >= 1, "NpcDatLoader.PickWildMobs(0, 0, null) safely returns mobs");

		Assert(SkillDatLoader.Get(0) == null && SkillDatLoader.Get(65535) == null, "SkillDatLoader.Get(0/65535) == null");
		Assert(SkillDatLoader.GetLearnedSlotIdx(0) == 0 && SkillDatLoader.GetLearnedSlotIdx(65535) == 0, "SkillDatLoader.GetLearnedSlotIdx(0/65535) == 0");
		Assert(SkillDatLoader.GetMaxLevel(0) == 0 && SkillDatLoader.GetMaxLevel(65535) == 0, "SkillDatLoader.GetMaxLevel(0/65535) == 0");
		Assert(SkillDatLoader.GetUpgradeSkill(0) == 0 && SkillDatLoader.GetUpgradeSkill(65535) == 0, "SkillDatLoader.GetUpgradeSkill(0/65535) == 0");
		Assert(SkillDatLoader.ExpDeltaForLevel(0) == 0u && SkillDatLoader.CumulativeExpForLevel(0) == 0u, "SkillDatLoader EXP helpers safe for 0");
		Assert(SkillDatLoader.GetStarterSkills(Affinity.Normal).Length > 0, "SkillDatLoader.GetStarterSkills(Normal) returns fallback");
		Assert(SkillDatLoader.GetUnlockableSkillsByStats(Affinity.Fire, -5, -5, -5, -5, -5, null).Count == 0,
			"SkillDatLoader.GetUnlockableSkillsByStats(null delegate) returns empty");
		Assert(SkillDatLoader.GetUnlockableSkillsByStats(Affinity.Fire, -5, -5, -5, -5, -5, delegate(ushort sid) { return false; }).Count == 0,
			"SkillDatLoader.GetUnlockableSkillsByStats(negative stats) returns empty");
		Assert(SkillDatLoader.GetUnlockableSkillsByStats(Affinity.Normal, 100, 100, 100, 100, 100, delegate(ushort sid) { return false; }).Count == 0,
			"SkillDatLoader.GetUnlockableSkillsByStats(Affinity.Normal) returns empty");

		ushort compOut = 99;
		Assert(!CompoundDatLoader.TryCompound(null, null, out compOut) && compOut == 0, "CompoundDatLoader.TryCompound(null) returns false");
		List<ItemPriceInfo> nullItems = new List<ItemPriceInfo>();
		nullItems.Add(null);
		nullItems.Add(null);
		Assert(!CompoundDatLoader.TryCompound(nullItems, null, out compOut) && compOut == 0, "CompoundDatLoader.TryCompound(null elements) returns false");

		Assert(Compound2DatLoader.GetByOutput(0) == null && Compound2DatLoader.GetByOutput(65535) == null, "Compound2DatLoader.GetByOutput(0/65535) == null");
		Assert(Compound2DatLoader.GetByIndex(0) == null && Compound2DatLoader.GetByIndex(65535) == null, "Compound2DatLoader.GetByIndex(0/65535) == null");
		Assert(Compound2DatLoader.GetByTool(0).Count == 0 && Compound2DatLoader.GetByTool(65535).Count == 0, "Compound2DatLoader.GetByTool(0/65535) empty");
		Assert(Compound2DatLoader.GetAll() != null, "Compound2DatLoader.GetAll() != null");
		string craftMsg;
		Assert(!Compound2DatLoader.TryCraft(null, 37001, 1, true, out craftMsg), "Compound2DatLoader.TryCraft(null player) returns false");
		Assert(!Compound2DatLoader.TryCraft(c.P1, 0, 1, false, out craftMsg), "Compound2DatLoader.TryCraft(id=0) returns false");
		Assert(!Compound2DatLoader.TryCraft(c.P1, 65535, 1, false, out craftMsg), "Compound2DatLoader.TryCraft(id=65535) returns false");
		Assert(!Compound2DatLoader.TryCraft(c.P1, 37001, -1, false, out craftMsg), "Compound2DatLoader.TryCraft(qty=-1) returns false");

		Assert(TrafficDatLoader.ResolveVehicleId(0) == 0 && TrafficDatLoader.ResolveVehicleId(65535) == 0, "TrafficDatLoader.ResolveVehicleId(0/65535) == 0");
		Assert(!TrafficDatLoader.IsVehicleOrCapsule(0) && !TrafficDatLoader.IsVehicleOrCapsule(65535), "TrafficDatLoader.IsVehicleOrCapsule(0/65535) == false");
		Assert(TrafficDatLoader.GetAllVehicleIds() != null && TrafficDatLoader.GetAllVehicleIds().Count == origTrafficCount, "TrafficDatLoader.GetAllVehicleIds() intact");

		Assert(MarkDatLoader.Get(0) == null && MarkDatLoader.Get(65535) == null, "MarkDatLoader.Get(0/65535) == null");

		// 4. Representative authentic entries remain intact
		Assert(TrafficDatLoader.ResolveVehicleId(48061) == 48044, "TrafficDatLoader preserves 48061 -> 48044");
		Assert(TrafficDatLoader.ResolveVehicleId(48003) == 48003, "TrafficDatLoader preserves 48003 -> 48003");
		ItemPriceInfo it10002 = ItemDatLoader.Get(10002);
		Assert(it10002 != null && it10002.ItemID == 10002 && it10002.Type == 1, "ItemDatLoader preserves 10002");
		ItemPriceInfo it10063 = ItemDatLoader.Get(10063);
		Assert(it10063 != null && it10063.ExclusiveNpcID == 14162, "ItemDatLoader preserves 10063 (ExclusiveNpcID=14162)");
		NpcInfo npc14162 = NpcDatLoader.Get(14162);
		Assert(npc14162 != null && npc14162.NpcID == 14162, "NpcDatLoader preserves 14162");
		SkillInfo sk15085 = SkillDatLoader.Get(15085);
		Assert(sk15085 != null && sk15085.LearnedSlotIdx == 1, "SkillDatLoader preserves 15085 (slot=1)");
		Compound2Recipe r37001 = Compound2DatLoader.GetByOutput(37001);
		Assert(r37001 != null && r37001.ToolItemID == 38036, "Compound2DatLoader preserves 37001");
		MarkInfo m13044 = MarkDatLoader.Get(13044);
		Assert(m13044 != null && m13044.MarkID == 13044, "MarkDatLoader preserves 13044");
	}
}
