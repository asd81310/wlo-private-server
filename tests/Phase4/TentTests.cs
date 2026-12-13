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
// Domain: Tent (tests run in original order; use dev.ps1 -TestFilter Tent)
static partial class Phase4Tests
{
	// Original [Test 19] (migrated from TestPhase4.cs)
	public static void T19_Tent_19(Phase4Ctx c)
	{
		Player p1 = c.P1, p2 = c.P2; uint cid1 = c.Cid1, cid2 = c.Cid2;
		CharacterDataBase cdb = c.Cdb; GameDataBase gdb = c.Gdb; PhxItemDat itemDat = c.ItemDat; GameMap sharedMap = c.Map; string msg;
			Console.WriteLine("[Test 19] Tent Entry MapID 63507 (CharID=10002 collision fix)");
			Player tentPlayer = CreateTestPlayer(10002u, "TentOwner10002", itemDat);
			GenericMap gm12000_19 = new GenericMap(12000);
			gm12000_19.Warp_In(TeleportType.Login, tentPlayer, new Game.Maps.WarpData { DstMap = 12000, DstX_Axis = 1200, DstY_Axis = 1200 }, 0);
			tentPlayer.Tent.Open();
			DrainOutgoingPackets(tentPlayer);
			gm12000_19.onEnterTent(10002u, tentPlayer);
			Assert(tentPlayer.CurMap is Tent && tentPlayer.Flags.HasFlag(PlayerFlag.InTent), "tentPlayer entered Tent instance with InTent flag");
			List<byte[]> tentAc12 = DrainOutgoingPackets(tentPlayer);
			int ac12Count19 = 0;
			bool anyBad10002 = false;
			for (int i = 0; i < tentAc12.Count; i++)
			{
				byte[] b = tentAc12[i];
				if (b.Length >= 11 && b[4] == 12)
				{
					ac12Count19++;
					ushort dstMap = BitConverter.ToUInt16(b, 9);
					if (dstMap != 63507) anyBad10002 = true;
				}
			}
			Assert(ac12Count19 == 1 && !anyBad10002, "Single Warp_Out AC 12 packet used DstMap=63507 (no duplicate banner and no 10002 leak)");
			Assert(tentPlayer.Tent.HasItem(38049) && tentPlayer.Tent.HasItem(38055), "Starter Workbench (38049) and Recycling Bin (38055) seeded in fresh tent");
			Wonderland_Private_Server.ActionCodes.AC20 ac20_19 = new Wonderland_Private_Server.ActionCodes.AC20();
			byte[] exitTentRaw = new byte[8];
			exitTentRaw[0] = 244; exitTentRaw[1] = 68; exitTentRaw[2] = 4; exitTentRaw[3] = 0;
			exitTentRaw[4] = 20; exitTentRaw[5] = 8; exitTentRaw[6] = 1; exitTentRaw[7] = 0;
			RecievePacket exitTentRp = new RecievePacket(exitTentRaw);
			exitTentRp.Unpack8();
			ac20_19.ProcessPkt(tentPlayer, exitTentRp);
			Assert(tentPlayer.CurMap == gm12000_19 && !tentPlayer.Flags.HasFlag(PlayerFlag.InTent), "AC 20,8 portal=1 cleanly exited tent back to Map 12000");
			tentPlayer.Tent.Close();
			gm12000_19.RemovePlayer(tentPlayer);
	}

	// Original [Test 23] (migrated from TestPhase4.cs)
	public static void T23_Tent_23(Phase4Ctx c)
	{
		Player p1 = c.P1, p2 = c.P2; uint cid1 = c.Cid1, cid2 = c.Cid2;
		CharacterDataBase cdb = c.Cdb; GameDataBase gdb = c.Gdb; PhxItemDat itemDat = c.ItemDat; GameMap sharedMap = c.Map; string msg;
			Console.WriteLine("[Test 23] Tent Furniture List AC 62,4 & Legacy Coordinate Migration");
			Player tent23 = CreateTestPlayer(10002u, "TentOwner23", itemDat);
			GenericMap gm12000_23 = new GenericMap(12000);
			gm12000_23.Warp_In(TeleportType.Login, tent23, new Game.Maps.WarpData { DstMap = 12000, DstX_Axis = 1200, DstY_Axis = 1200 }, 0);
			tent23.Tent.Open();
			DrainOutgoingPackets(tent23);
			gm12000_23.onEnterTent(10002u, tent23);
			List<byte[]> tentPkts23 = DrainOutgoingPackets(tent23);
			byte[] ac62_4 = null;
			bool gotWrong65_7 = false;
			for (int i = 0; i < tentPkts23.Count; i++)
			{
				byte[] b = tentPkts23[i];
				if (b.Length >= 6 && b[4] == 65 && b[5] == 7) gotWrong65_7 = true;
				if (b.Length >= 10 && b[4] == 62 && b[5] == 4) ac62_4 = b;
			}
			Assert(!gotWrong65_7, "onEnterTent did NOT emit wrong AC 65,7 packet");
			Assert(ac62_4 != null && ac62_4.Length == 128, "AC 62,4 packet emitted with exact length 128B (10 + 2*59)");
			Assert(BitConverter.ToUInt32(ac62_4, 6) == 10002u, "AC 62,4 ownerCharId == 10002");
			// Entry #0 at offset 10: slot=1, item=38049, X=32, Y=40, Z=1, rot=0, floor=0 (+49=59)
			Assert(BitConverter.ToUInt16(ac62_4, 10) == 1 && BitConverter.ToUInt16(ac62_4, 12) == 38049
				&& BitConverter.ToUInt32(ac62_4, 14) == 32 && BitConverter.ToUInt32(ac62_4, 18) == 40
				&& BitConverter.ToUInt32(ac62_4, 22) == 1 && ac62_4[26] == 0 && ac62_4[59] == 0,
				"Entry #0 (Workbench 38049) encoded at (32,40,1) floor=0");
			// Entry #1 at offset 69: slot=2, item=38055, X=38, Y=40, Z=1, rot=0, floor=0 (+49=118)
			Assert(BitConverter.ToUInt16(ac62_4, 69) == 2 && BitConverter.ToUInt16(ac62_4, 71) == 38055
				&& BitConverter.ToUInt32(ac62_4, 73) == 38 && BitConverter.ToUInt32(ac62_4, 77) == 40
				&& BitConverter.ToUInt32(ac62_4, 81) == 1 && ac62_4[85] == 0 && ac62_4[118] == 0,
				"Entry #1 (Recycling Bin 38055) encoded at (38,40,1) floor=0");

			// Legacy invalid pixel/floor rows auto-migrate on LoadItems
			List<TentItem> legacy = new List<TentItem>();
			PhxItemInfo infoWb = new PhxItemInfo(); infoWb.ItemID = 38049;
			PhxItemInfo infoRb = new PhxItemInfo(); infoRb.ItemID = 38055;
			TentItem legWb = new TentItem(); legWb.CopyFrom(infoWb); legWb.index = 1; legWb.tentX = 420; legWb.tentY = 420; legWb.tentZ = 0; legWb.floor = 1;
			TentItem legRb = new TentItem(); legRb.CopyFrom(infoRb); legRb.index = 2; legRb.tentX = 560; legRb.tentY = 420; legRb.tentZ = 0; legRb.floor = 1;
			legacy.Add(legWb); legacy.Add(legRb);
			tent23.Tent.LoadItems(legacy);
			List<TentItem> migratedSnap = tent23.Tent.GetItemsSnapshot();
			Assert(migratedSnap.Count == 2
				&& migratedSnap[0].tentX == 32 && migratedSnap[0].tentY == 40 && migratedSnap[0].tentZ == 1 && migratedSnap[0].floor == 0
				&& migratedSnap[1].tentX == 38 && migratedSnap[1].tentY == 40 && migratedSnap[1].tentZ == 1 && migratedSnap[1].floor == 0,
				"Legacy (420,420,0,fl=1) & (560,420,0,fl=1) migrated to valid 1F grid coords");
			tent23.Tent.Close();
			gm12000_23.RemovePlayer(tent23);
	}

	// Original [Test 25] (migrated from TestPhase4.cs)
	public static void T26_Tent_25(Phase4Ctx c)
	{
		Player p1 = c.P1, p2 = c.P2; uint cid1 = c.Cid1, cid2 = c.Cid2;
		CharacterDataBase cdb = c.Cdb; GameDataBase gdb = c.Gdb; PhxItemDat itemDat = c.ItemDat; GameMap sharedMap = c.Map; string msg;
		GenericMap gm12000_23 = new GenericMap(12000);
		Wonderland_Private_Server.ActionCodes.AC64 ac64 = new Wonderland_Private_Server.ActionCodes.AC64();
			Console.WriteLine("[Test 25] Tent Furniture AC 62 (1..6), Tool Mount & Mission Notebook AC 24");
			cdb.EnsureTentItemsTable();
			Tent t25 = p1.Tent;
			p1.CurMap = gm12000_23;
			p1.CurX = 500;
			p1.CurY = 500;
			t25.Open();
			gm12000_23.onEnterTent(cid1, p1);
			Assert(p1.CurMap == t25, "25a p1 entered Tent via onEnterTent");
			Wonderland_Private_Server.ActionCodes.AC62 ac62 = new Wonderland_Private_Server.ActionCodes.AC62();

			// 25a. Mount 石刀 (38058) from bag onto 工作平台 (38049, slot 1) via C->S 62,4
			p1.Inv.AddItem(38058, 1);
			byte knifeBagSlot = 0;
			for (byte s = 1; s <= 50; s++) { if (p1.Inv[s].ItemID == 38058) { knifeBagSlot = s; break; } }
			Assert(knifeBagSlot > 0, "25a Added 38058 to bag slot " + knifeBagSlot);
			DrainOutgoingPackets(p1);
			byte[] mntRaw = new byte[] { 244, 68, 5, 0, 62, 4, knifeBagSlot, 1, 0 };
			RecievePacket mntRp = new RecievePacket(mntRaw); mntRp.Unpack8();
			ac62.ProcessPkt(p1, mntRp);
			List<byte[]> mntPkts = DrainOutgoingPackets(p1);
			byte[] p62_5 = mntPkts.Find(delegate(byte[] b) { return b.Length >= 12 && b[4] == 62 && b[5] == 5; });
			Assert(p62_5 != null && BitConverter.ToUInt16(p62_5, 6) == 3 && BitConverter.ToUInt16(p62_5, 8) == 38058 && BitConverter.ToUInt16(p62_5, 10) == 1,
				"25a C->S 62,4 emitted S->C 62,5 (childSlot=3, item=38058, parentSlot=1)");
			Assert(t25.HasItem(38058) && p1.Inv[knifeBagSlot].ItemID == 0, "25a Tent has 38058 & bag slot cleared");

			// 25b. Craft a recipe requiring ToolItemID == 38058 via AC 64,1
			ushort rec38058Idx = 0;
			Compound2Recipe rec38058 = null;
			for (ushort ri = 1; ri <= 800; ri++)
			{
				Compound2Recipe cand = Compound2DatLoader.GetByIndex(ri);
				if (cand != null && cand.ToolItemID == 38058 && cand.Materials.Count > 0)
				{
					rec38058Idx = ri;
					rec38058 = cand;
					break;
				}
			}
			Assert(rec38058 != null, "25b Found Compound2 recipe requiring 38058: idx=" + rec38058Idx + " out=" + (rec38058 != null ? rec38058.OutputItemID : 0));
			for (int mi = 0; mi < rec38058.Materials.Count; mi++)
			{
				p1.Inv.AddItem(rec38058.Materials[mi].ItemID, (byte)rec38058.Materials[mi].Qty);
			}
			DrainOutgoingPackets(p1);
			byte[] c58Raw = new byte[] {
				244, 68, 12, 0,
				64, 1, 1, 0,
				(byte)(rec38058Idx & 0xFF), (byte)(rec38058Idx >> 8),
				1,
				0, 0, 0, 0, 0, 0
			};
			RecievePacket c58Rp = new RecievePacket(c58Raw); c58Rp.Unpack8();
			ac64.ProcessPkt(p1, c58Rp);
			Assert(p1.Inv.ContainsItem(rec38058.OutputItemID), "25b Crafted " + rec38058.OutputItemID + " using mounted 38058");

			// 25c. Place floor workstation 木工鋸台 (38007) via C->S 62,1, move/rotate via C->S 62,3, and craft 37010
			p1.Inv.AddItem(38007, 1);
			byte sawBagSlot = 0;
			for (byte s = 1; s <= 50; s++) { if (p1.Inv[s].ItemID == 38007) { sawBagSlot = s; break; } }
			Assert(sawBagSlot > 0, "25c Added 38007 to bag slot " + sawBagSlot);
			DrainOutgoingPackets(p1);
			byte[] plRaw = new byte[4 + 16];
			plRaw[0] = 244; plRaw[1] = 68; plRaw[2] = 16; plRaw[3] = 0;
			plRaw[4] = 62; plRaw[5] = 1; plRaw[6] = sawBagSlot;
			BitConverter.GetBytes(35u).CopyTo(plRaw, 7);
			BitConverter.GetBytes(44u).CopyTo(plRaw, 11);
			BitConverter.GetBytes(1u).CopyTo(plRaw, 15);
			plRaw[19] = 1;
			RecievePacket plRp = new RecievePacket(plRaw); plRp.Unpack8();
			ac62.ProcessPkt(p1, plRp);
			List<byte[]> plPkts = DrainOutgoingPackets(p1);
			byte[] p62_1 = plPkts.Find(delegate(byte[] b) { return b.Length >= 8 && b[4] == 62 && b[5] == 1; });
			Assert(p62_1 != null && p62_1.Length == 65 && t25.HasItem(38007), "25c C->S 62,1 placed 38007 & emitted 65B S->C 62,1");
			ushort sawFurnSlot = BitConverter.ToUInt16(p62_1, 6);

			DrainOutgoingPackets(p1);
			byte[] mvRaw = new byte[4 + 17];
			mvRaw[0] = 244; mvRaw[1] = 68; mvRaw[2] = 17; mvRaw[3] = 0;
			mvRaw[4] = 62; mvRaw[5] = 3;
			BitConverter.GetBytes(sawFurnSlot).CopyTo(mvRaw, 6);
			BitConverter.GetBytes(36u).CopyTo(mvRaw, 8);
			BitConverter.GetBytes(45u).CopyTo(mvRaw, 12);
			BitConverter.GetBytes(1u).CopyTo(mvRaw, 16);
			mvRaw[20] = 2;
			RecievePacket mvRp = new RecievePacket(mvRaw); mvRp.Unpack8();
			ac62.ProcessPkt(p1, mvRp);
			List<byte[]> mvPkts = DrainOutgoingPackets(p1);
			byte[] p62_3 = mvPkts.Find(delegate(byte[] b) { return b.Length >= 6 && b[4] == 62 && b[5] == 3; });
			TentItem sawTi = t25.GetFurnitureByIndex((byte)sawFurnSlot);
			Assert(p62_3 != null && p62_3.Length == 21 && sawTi != null && sawTi.tentX == 36 && sawTi.tentY == 45 && sawTi.rotate == 2,
				"25c C->S 62,3 moved 38007 to (36,45,rot=2) & emitted 21B S->C 62,3");

			// Craft 37010 (requires 38007)
			ushort rec38007Idx = 0;
			Compound2Recipe rec38007 = null;
			for (ushort ri = 1; ri <= 800; ri++)
			{
				Compound2Recipe cand = Compound2DatLoader.GetByIndex(ri);
				if (cand != null && cand.OutputItemID == 37010 && cand.ToolItemID == 38007)
				{
					rec38007Idx = ri;
					rec38007 = cand;
					break;
				}
			}
			Assert(rec38007 != null, "25c Found 37010 recipe requiring 38007 idx=" + rec38007Idx);
			for (int mi = 0; mi < rec38007.Materials.Count; mi++)
			{
				p1.Inv.AddItem(rec38007.Materials[mi].ItemID, (byte)rec38007.Materials[mi].Qty);
			}
			byte[] c07Raw = new byte[] {
				244, 68, 12, 0,
				64, 1, (byte)(sawFurnSlot & 0xFF), (byte)(sawFurnSlot >> 8),
				(byte)(rec38007Idx & 0xFF), (byte)(rec38007Idx >> 8),
				1,
				0, 0, 0, 0, 0, 0
			};
			RecievePacket c07Rp = new RecievePacket(c07Raw); c07Rp.Unpack8();
			ac64.ProcessPkt(p1, c07Rp);
			Assert(p1.Inv.ContainsItem(37010), "25c Crafted 37010 using placed floor workstation 38007");

			// 25d. MariaDB chartentitems parentSlot persistence + SendMapInfo AC 62,4 + 62,5
			Assert(cdb.SaveTent(cid1, t25), "25d SaveTent persisted tent + attached 38058 + placed 38007");
			Player p1Reload25 = CreateTestPlayer(cid1, "P1Rel", itemDat);
			gdb.LoadFinalData(p1Reload25);
			TentItem relKnife = p1Reload25.Tent.GetFurnitureByIndex(3);
			TentItem relSaw = p1Reload25.Tent.GetFurnitureByIndex((byte)sawFurnSlot);
			Assert(relKnife != null && relKnife.ItemID == 38058 && relKnife.parentSlot == 1, "25d Reloaded 38058 with parentSlot=1");
			Assert(relSaw != null && relSaw.ItemID == 38007 && relSaw.tentX == 36 && relSaw.tentY == 45, "25d Reloaded 38007 at (36,45)");

			DrainOutgoingPackets(p1);
			MethodInfo sendMapInfo25 = typeof(Tent).GetMethod("SendMapInfo", BindingFlags.Instance | BindingFlags.NonPublic);
			sendMapInfo25.Invoke(t25, new object[] { p1, false });
			List<byte[]> enterPkts = DrainOutgoingPackets(p1);
			bool has62_4 = enterPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 62 && b[5] == 4; });
			bool has62_5 = enterPkts.Exists(delegate(byte[] b) { return b.Length >= 12 && b[4] == 62 && b[5] == 5 && BitConverter.ToUInt16(b, 8) == 38058; });
			Assert(has62_4 && has62_5, "25d Tent SendMapInfo emitted AC 62,4 + AC 62,5 for attached 38058");

			// 25e. Pickup guard when workbench has child, Detach (62,6), Pickup (62,2), Recycle (62,5)
			byte[] pkParentRaw = new byte[] { 244, 68, 4, 0, 62, 2, 1, 0 };
			RecievePacket pkParentRp = new RecievePacket(pkParentRaw); pkParentRp.Unpack8();
			ac62.ProcessPkt(p1, pkParentRp);
			Assert(t25.HasItem(38049), "25e Pickup of parent workbench blocked while 38058 attached");

			byte[] detRaw = new byte[] { 244, 68, 6, 0, 62, 6, 3, 0, 1, 0 };
			RecievePacket detRp = new RecievePacket(detRaw); detRp.Unpack8();
			ac62.ProcessPkt(p1, detRp);
			Assert(!t25.HasItem(38058) && p1.Inv.ContainsItem(38058), "25e C->S 62,6 detached 38058 back to bag");

			byte[] pkSawRaw = new byte[] { 244, 68, 4, 0, 62, 2, (byte)(sawFurnSlot & 0xFF), (byte)(sawFurnSlot >> 8) };
			RecievePacket pkSawRp = new RecievePacket(pkSawRaw); pkSawRp.Unpack8();
			ac62.ProcessPkt(p1, pkSawRp);
			Assert(!t25.HasItem(38007) && p1.Inv.ContainsItem(38007), "25e C->S 62,2 picked up 38007 back to bag");

			p1.Inv.AddItem(41001, 1);
			byte trashSlot = 0;
			for (byte s = 1; s <= 50; s++) { if (p1.Inv[s].ItemID == 41001) { trashSlot = s; break; } }
			Assert(trashSlot > 0, "25e Added 41001 to bag slot " + trashSlot + " for recycle test");
			byte[] recRaw = new byte[] { 244, 68, 6, 0, 62, 5, trashSlot, 1, 2, 0 };
			RecievePacket recRp = new RecievePacket(recRaw); recRp.Unpack8();
			ac62.ProcessPkt(p1, recRp);
			Assert(p1.Inv[trashSlot].ItemID == 0, "25e C->S 62,5 recycled 41001 into recycling bin slot 2");

			// 25f. Mission Notebook (Mark.dat + AC 24)
			Assert(MarkDatLoader.Load(@"D:\Game\WLO\client\data\Mark.dat"), "25f Loaded Mark.dat");
			Assert(MarkDatLoader.Count >= 2000, "25f MarkDatLoader.Count >= 2000 (got " + MarkDatLoader.Count + ")");
			MarkInfo m13044 = MarkDatLoader.Get(13044);
			MarkInfo m13045 = MarkDatLoader.Get(13045);
			Assert(m13044 != null && m13044.BitIndex == 0 && m13045 != null && m13045.BitIndex == 59,
				"25f Mark.dat 13044 BitIndex=0, 13045 BitIndex=59");

			Player.OnQuestFlagChanged = MissionHelper.OnQuestFlagChanged;
			p1.SetQuestFlag(13044, 0);
			p1.SetQuestFlag(13045, 0);
			DrainOutgoingPackets(p1);
			p1.SetQuestFlag(13044, 1);
			p1.SetQuestFlag(13044, 3);
			p1.SetQuestFlag(13044, 0);
			p1.SetQuestFlag(13045, 1);
			List<byte[]> qPkts = DrainOutgoingPackets(p1);
			Assert(qPkts.Count == 4, "25f SetQuestFlag emitted 4 AC 24 packets (got " + qPkts.Count + ")");
			Assert(qPkts[0][4] == 24 && qPkts[0][5] == 1 && BitConverter.ToUInt16(qPkts[0], 6) == 13044 && qPkts[0][8] == 1, "25f AC 24,1 (13044, +1)");
			Assert(qPkts[1][4] == 24 && qPkts[1][5] == 1 && BitConverter.ToUInt16(qPkts[1], 6) == 13044 && qPkts[1][8] == 2, "25f AC 24,1 (13044, +2)");
			Assert(qPkts[2][4] == 24 && qPkts[2][5] == 4 && BitConverter.ToUInt16(qPkts[2], 6) == 13044, "25f AC 24,4 (13044 cleared)");
			Assert(qPkts[3][4] == 24 && qPkts[3][5] == 5 && BitConverter.ToUInt16(qPkts[3], 6) == 59 && qPkts[3][8] == 1, "25f AC 24,5 (BitIndex=59, 1)");

			Player pLog = CreateTestPlayer(9999983u, "P24Log", itemDat);
			pLog.SetQuestFlag(13004, 2);
			pLog.SetQuestFlag(13045, 1); // BitIndex 59 -> byteIdx=8, mask=1<<2=0x04
			pLog.SetQuestFlag(13033, 1); // BitIndex 32 -> byteIdx=4, mask=1<<7=0x80
			DrainOutgoingPackets(pLog);
			MissionHelper.SendAllMissionsOnLogin(pLog);
			List<byte[]> logPkts = DrainOutgoingPackets(pLog);
			byte[] p24_6 = logPkts.Find(delegate(byte[] b) { return b.Length >= 10 && b[4] == 24 && b[5] == 6; });
			byte[] p24_7 = logPkts.Find(delegate(byte[] b) { return b.Length >= 10 && b[4] == 24 && b[5] == 7; });
			Assert(p24_6 != null && p24_6[6] == 1 && BitConverter.ToUInt16(p24_6, 7) == 13004 && p24_6[9] == 2,
				"25f SendAllMissionsOnLogin emitted AC 24,6 (slot=1, 13004, 2)");
			bool hasBit32 = false, hasBit59 = false;
			if (p24_7 != null)
			{
				for (int idx = 6; idx + 1 < p24_7.Length; idx += 2)
				{
					if (p24_7[idx] == 4 && (p24_7[idx + 1] & 0x80) != 0) hasBit32 = true;
					if (p24_7[idx] == 8 && (p24_7[idx + 1] & 0x04) != 0) hasBit59 = true;
				}
			}
			Assert(hasBit32 && hasBit59, "25f SendAllMissionsOnLogin emitted AC 24,7 with BitIndex 32 (4,0x80) & 59 (8,0x04)");
			QuestEventEngine.ClearPlayerState(cid1);
	}


	public static void T30_Tent_EnterRightAfterLoginUnlocksInput(Phase4Ctx c)
	{
		Console.WriteLine("[Test 30] Tent Entry Right After Login Sets Warping & Emits AC 5,4 on AC 12,1");
		Player p1 = c.P1;
		Assert(!p1.Flags.HasFlag(PlayerFlag.Warping), "Fresh login player starts without PlayerFlag.Warping");

		GenericMap gm12000 = new GenericMap(12000);
		gm12000.Warp_In(TeleportType.Login, p1, new Game.Maps.WarpData { DstMap = 12000, DstX_Axis = 1200, DstY_Axis = 1200 }, 0);
		p1.Tent.Open();
		DrainOutgoingPackets(p1);

		gm12000.onEnterTent(p1.CharID, p1);
		Assert(p1.Flags.HasFlag(PlayerFlag.Warping), "onEnterTent set PlayerFlag.Warping");
		DrainOutgoingPackets(p1);

		Wonderland_Private_Server.ActionCodes.AC12 ac12 = new Wonderland_Private_Server.ActionCodes.AC12();
		ac12.ProcessPkt(p1, new RecievePacket(new byte[] { 244, 68, 2, 0, 12, 1 }));
		List<byte[]> enterPkts = DrainOutgoingPackets(p1);
		bool saw5_4 = enterPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 5 && b[5] == 4; });
		bool saw20_8 = enterPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; });
		Assert(saw5_4 && saw20_8, "AC 12,1 after tent entry emitted AC 5,4 (unlock scene input) & AC 20,8");

		p1.Flags.Remove(PlayerFlag.Warping);
		p1.Tent.Exit(p1);
		Assert(p1.Flags.HasFlag(PlayerFlag.Warping), "Tent.Exit set PlayerFlag.Warping");
		DrainOutgoingPackets(p1);
		ac12.ProcessPkt(p1, new RecievePacket(new byte[] { 244, 68, 2, 0, 12, 1 }));
		List<byte[]> exitPkts = DrainOutgoingPackets(p1);
		bool exit5_4 = exitPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 5 && b[5] == 4; });
		Assert(exit5_4, "AC 12,1 after Tent.Exit emitted AC 5,4");
	}

	public static void T31_Tent_CloseViaAC65Sub2AndToggle(Phase4Ctx c)
	{
		Console.WriteLine("[Test 31] Close Open Tent via AC 65,2 (Outside & Inside) + Inventory Toggle");
		Player p1 = c.P1;
		GenericMap gm12000 = new GenericMap(12000);
		gm12000.Warp_In(TeleportType.Login, p1, new Game.Maps.WarpData { DstMap = 12000, DstX_Axis = 1200, DstY_Axis = 1200 }, 0);
		p1.Tent.Open();
		Assert(!p1.Tent.IsClosed, "Tent opened on map 12000");
		DrainOutgoingPackets(p1);

		Wonderland_Private_Server.ActionCodes.AC65 ac65 = new Wonderland_Private_Server.ActionCodes.AC65();
		{ RecievePacket rp65 = new RecievePacket(new byte[] { 244, 68, 3, 0, 65, 2, 8 }); rp65.Unpack8(); ac65.ProcessPkt(p1, rp65); }
		Assert(p1.Tent.IsClosed, "AC 65,2 closed open tent from outside");
		List<byte[]> outPkts = DrainOutgoingPackets(p1);
		bool got65_4 = outPkts.Exists(delegate(byte[] b) { return b.Length >= 10 && b[4] == 65 && b[5] == 4 && BitConverter.ToUInt32(b, 6) == p1.CharID; });
		Assert(got65_4, "AC 65,2 emitted S->C AC 65,4 with CharID");

		p1.Tent.Open();
		gm12000.onEnterTent(p1.CharID, p1);
		Assert(p1.CurMap == p1.Tent, "Entered tent");
		DrainOutgoingPackets(p1);

		{ RecievePacket rp65 = new RecievePacket(new byte[] { 244, 68, 3, 0, 65, 2, 8 }); rp65.Unpack8(); ac65.ProcessPkt(p1, rp65); }
		Assert(p1.Tent.IsClosed, "AC 65,2 closed open tent from inside");
		Assert(p1.CurMap == gm12000, "Owner warped back to map 12000 on close");
		List<byte[]> inPkts = DrainOutgoingPackets(p1);
		bool got65_4_inside = inPkts.Exists(delegate(byte[] b) { return b.Length >= 10 && b[4] == 65 && b[5] == 4 && BitConverter.ToUInt32(b, 6) == p1.CharID; });
		Assert(got65_4_inside, "Closing tent from inside emitted S->C AC 65,4 to owner");
	}

	public static void T46_Tent_BoundsAndFloorChildSync(Phase4Ctx c)
	{
		Player p1 = c.P1;
		Console.WriteLine("[Test 46] Tent bounds + floor sync to attached children");
		Tent t = p1.Tent;
		TentItem placed;
		Assert(!t.PlaceFurniture(p1, 0, 100, 100, 0, 0, 1, out placed), "PlaceFurniture invSlot=0 rejected");
		Assert(!t.PlaceFurniture(p1, 51, 100, 100, 0, 0, 1, out placed), "PlaceFurniture invSlot=51 rejected");
		TentItem child;
		Assert(!t.AttachTool(p1, 0, 1, out child), "AttachTool invSlot=0 rejected");
		Assert(!t.AttachTool(p1, 51, 1, out child), "AttachTool invSlot=51 rejected");

		p1.Inv.AddItem(38049, 1);
		byte bs = 0;
		for (byte s = 1; s <= 50; s++) { if (p1.Inv[s].ItemID == 38049) { bs = s; break; } }
		Assert(bs > 0, "38049 in bag");
		Assert(t.PlaceFurniture(p1, bs, 420, 420, 0, 0, 0, out placed) && placed != null, "Placed 38049 on floor 0");
		p1.Inv.AddItem(38058, 1);
		byte ks = 0;
		for (byte s = 1; s <= 50; s++) { if (p1.Inv[s].ItemID == 38058) { ks = s; break; } }
		Assert(t.AttachTool(p1, ks, placed.index, out child) && child != null, "Attached 38058 to 38049");
		Assert(t.MoveFurniture(placed.index, 430, 430, 0, 0, 1), "Moved parent to floor 1");
		Assert(child.floor == 1, "Child floor synced to parent floor 1");
		Assert(!t.PickupFurniture(p1, placed.index), "Parent with child cannot be picked up");
	}

	public static void T49_Tent_EnlargedAndFloor2ColorsPersistence(Phase4Ctx c)
	{
		Console.WriteLine("[Test 49] Tent 2F Enlargement, Floor2/Wall2 Independent Switching & Persistence");
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		CharacterDataBase cdb = c.Cdb;
		GameDataBase gdb = c.Gdb;
		PhxItemDat itemDat = c.ItemDat;
		cdb.EnsureTentItemsTable();

		GenericMap gm12000 = new GenericMap(12000);
		gm12000.Warp_In(TeleportType.Login, p1, new Game.Maps.WarpData { DstMap = 12000, DstX_Axis = 1200, DstY_Axis = 1200 }, 0);
		p1.Tent.Open();
		gm12000.onEnterTent(cid1, p1);
		Assert(p1.CurMap == p1.Tent, "49a Entered Tent");

		Wonderland_Private_Server.ActionCodes.AC62 ac62 = new Wonderland_Private_Server.ActionCodes.AC62();
		Wonderland_Private_Server.ActionCodes.AC65 ac65 = new Wonderland_Private_Server.ActionCodes.AC65();

		// 49a. Before enlargement, 2F floor/wall changes & 2F placement are blocked and emit unlock AC 20,8
		ushort origF2 = p1.Tent.Floor2Color;
		ushort origW2 = p1.Tent.Wall2Color;
		DrainOutgoingPackets(p1);
		{
			RecievePacket rp = new RecievePacket(new byte[] { 244, 68, 4, 0, 62, 19, 0x10, 0x99 });
			rp.Unpack8();
			ac62.ProcessPkt(p1, rp);
		}
		List<byte[]> blockedF2 = DrainOutgoingPackets(p1);
		Assert(p1.Tent.Floor2Color == origF2, "49a AC 62,19 rejected while !Enlarged");
		Assert(blockedF2.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }), "49a Rejected AC 62,19 emitted unlock AC 20,8");

		DrainOutgoingPackets(p1);
		{
			RecievePacket rp = new RecievePacket(new byte[] { 244, 68, 4, 0, 62, 20, 0x15, 0x99 });
			rp.Unpack8();
			ac62.ProcessPkt(p1, rp);
		}
		List<byte[]> blockedW2 = DrainOutgoingPackets(p1);
		Assert(p1.Tent.Wall2Color == origW2, "49a AC 62,20 rejected while !Enlarged");
		Assert(blockedW2.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }), "49a Rejected AC 62,20 emitted unlock AC 20,8");

		p1.Inv.AddItem(38007, 1);
		byte sawSlot = 0;
		for (byte s = 1; s <= 50; s++) { if (p1.Inv[s].ItemID == 38007) { sawSlot = s; break; } }
		Assert(sawSlot > 0, "49a Added 38007 to bag slot " + sawSlot);
		DrainOutgoingPackets(p1);
		byte[] pl2fRaw = new byte[4 + 17];
		pl2fRaw[0] = 244; pl2fRaw[1] = 68; pl2fRaw[2] = 17; pl2fRaw[3] = 0;
		pl2fRaw[4] = 62; pl2fRaw[5] = 1; pl2fRaw[6] = sawSlot;
		BitConverter.GetBytes(35u).CopyTo(pl2fRaw, 7);
		BitConverter.GetBytes(44u).CopyTo(pl2fRaw, 11);
		BitConverter.GetBytes(1u).CopyTo(pl2fRaw, 15);
		pl2fRaw[19] = 0; pl2fRaw[20] = 1; // floor=1
		{
			RecievePacket rp = new RecievePacket(pl2fRaw);
			rp.Unpack8();
			ac62.ProcessPkt(p1, rp);
		}
		List<byte[]> blockedPl2f = DrainOutgoingPackets(p1);
		Assert(!p1.Tent.HasItem(38007) && p1.Inv[sawSlot].ItemID == 38007, "49a 2F placement blocked before enlargement");
		Assert(blockedPl2f.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }), "49a Blocked 2F placement emitted AC 20,8");

		// 49b. Enlarge via AC 65,12 (1) -> broadcasts 65,12 + 62,19 + 62,20
		DrainOutgoingPackets(p1);
		{
			RecievePacket rp = new RecievePacket(new byte[] { 244, 68, 3, 0, 65, 12, 1 });
			rp.Unpack8();
			ac65.ProcessPkt(p1, rp);
		}
		List<byte[]> enPkts = DrainOutgoingPackets(p1);
		Assert(p1.Tent.Enlarged, "49b AC 65,12 enabled Enlarged");
		Assert(enPkts.Exists(delegate(byte[] b) { return b.Length >= 7 && b[4] == 65 && b[5] == 12 && b[6] == 1; }), "49b Emitted S->C AC 65,12 (1)");
		Assert(enPkts.Exists(delegate(byte[] b) { return b.Length >= 8 && b[4] == 62 && b[5] == 19; }), "49b Emitted S->C AC 62,19 on enlarge");
		Assert(enPkts.Exists(delegate(byte[] b) { return b.Length >= 8 && b[4] == 62 && b[5] == 20; }), "49b Emitted S->C AC 62,20 on enlarge");

		// 49c. Independently switch 1F & 2F floor/wall colors
		DrainOutgoingPackets(p1);
		{
			RecievePacket rp14 = new RecievePacket(new byte[] { 244, 68, 4, 0, 62, 14, (byte)(39101 & 0xFF), (byte)(39101 >> 8) }); rp14.Unpack8(); ac62.ProcessPkt(p1, rp14);
			RecievePacket rp15 = new RecievePacket(new byte[] { 244, 68, 4, 0, 62, 15, (byte)(39102 & 0xFF), (byte)(39102 >> 8) }); rp15.Unpack8(); ac62.ProcessPkt(p1, rp15);
			RecievePacket rp19 = new RecievePacket(new byte[] { 244, 68, 4, 0, 62, 19, (byte)(39120 & 0xFF), (byte)(39120 >> 8) }); rp19.Unpack8(); ac62.ProcessPkt(p1, rp19);
			RecievePacket rp20 = new RecievePacket(new byte[] { 244, 68, 4, 0, 62, 20, (byte)(39125 & 0xFF), (byte)(39125 >> 8) }); rp20.Unpack8(); ac62.ProcessPkt(p1, rp20);
		}
		List<byte[]> colPkts = DrainOutgoingPackets(p1);
		Assert(p1.Tent.FloorColor == 39101 && p1.Tent.WallColor == 39102 && p1.Tent.Floor2Color == 39120 && p1.Tent.Wall2Color == 39125,
			"49c 1F and 2F floor/wall colors updated independently");
		Assert(colPkts.Exists(delegate(byte[] b) { return b.Length >= 8 && b[4] == 62 && b[5] == 19 && BitConverter.ToUInt16(b, 6) == 39120; }),
			"49c Broadcasted S->C 62,19 (39120)");
		Assert(colPkts.Exists(delegate(byte[] b) { return b.Length >= 8 && b[4] == 62 && b[5] == 20 && BitConverter.ToUInt16(b, 6) == 39125; }),
			"49c Broadcasted S->C 62,20 (39125)");

		// Zero color rejected
		DrainOutgoingPackets(p1);
		{
			RecievePacket rp0 = new RecievePacket(new byte[] { 244, 68, 4, 0, 62, 19, 0, 0 }); rp0.Unpack8(); ac62.ProcessPkt(p1, rp0);
		}
		Assert(p1.Tent.Floor2Color == 39120, "49c Zero 2F floor color rejected");

		// 49d. Place furniture on 2F now succeeds; shrinking while 2F occupied is blocked
		{
			RecievePacket rp = new RecievePacket(pl2fRaw);
			rp.Unpack8();
			ac62.ProcessPkt(p1, rp);
		}
		Assert(p1.Tent.HasItem(38007) && p1.Tent.HasFloorItems(1), "49d 2F placement succeeded after enlargement");

		DrainOutgoingPackets(p1);
		{
			RecievePacket rpShrink = new RecievePacket(new byte[] { 244, 68, 3, 0, 65, 12, 0 }); rpShrink.Unpack8(); ac65.ProcessPkt(p1, rpShrink);
		}
		List<byte[]> shrinkPkts = DrainOutgoingPackets(p1);
		Assert(p1.Tent.Enlarged, "49d Cannot disable Enlarged while 2F has furniture");
		Assert(shrinkPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }), "49d Blocked shrink emitted AC 20,8");

		// 49e. DB persistence + SendMapInfo sync
		Assert(cdb.SaveTent(cid1, p1.Tent), "49e SaveTent succeeded");
		Player pReload = CreateTestPlayer(cid1, "P1Rel49", itemDat);
		gdb.LoadFinalData(pReload);
		Assert(pReload.Tent.Enlarged && pReload.Tent.FloorColor == 39101 && pReload.Tent.WallColor == 39102
			&& pReload.Tent.Floor2Color == 39120 && pReload.Tent.Wall2Color == 39125,
			"49e LoadFinalData restored Enlarged and 1F/2F colors");

		DrainOutgoingPackets(p1);
		MethodInfo smi = typeof(Tent).GetMethod("SendMapInfo", BindingFlags.Instance | BindingFlags.NonPublic);
		smi.Invoke(p1.Tent, new object[] { p1, false });
		List<byte[]> smiPkts = DrainOutgoingPackets(p1);
		Assert(smiPkts.Exists(delegate(byte[] b) { return b.Length >= 7 && b[4] == 65 && b[5] == 12 && b[6] == 1; }), "49e SendMapInfo emitted AC 65,12 (1)");
		Assert(smiPkts.Exists(delegate(byte[] b) { return b.Length >= 8 && b[4] == 62 && b[5] == 19 && BitConverter.ToUInt16(b, 6) == 39120; }), "49e SendMapInfo emitted AC 62,19");
		Assert(smiPkts.Exists(delegate(byte[] b) { return b.Length >= 8 && b[4] == 62 && b[5] == 20 && BitConverter.ToUInt16(b, 6) == 39125; }), "49e SendMapInfo emitted AC 62,20");

		p1.Tent.Close();
		gm12000.RemovePlayer(p1);
	}

	public static void T50_Tent_FunctionalFurnitureAndInvalidSubcodeUnlock(Phase4Ctx c)
	{
		Console.WriteLine("[Test 50] Tent Functional Furniture (Rest/Storage/Recycle), Multi-Slot Parent & Invalid Subcode Unlock");
		Player p1 = c.P1;
		uint cid1 = c.Cid1;

		GenericMap gm12000 = new GenericMap(12000);
		gm12000.Warp_In(TeleportType.Login, p1, new Game.Maps.WarpData { DstMap = 12000, DstX_Axis = 1200, DstY_Axis = 1200 }, 0);
		p1.Tent.Open();
		gm12000.onEnterTent(cid1, p1);
		Assert(p1.CurMap == p1.Tent, "50a Entered Tent");

		Wonderland_Private_Server.ActionCodes.AC62 ac62 = new Wonderland_Private_Server.ActionCodes.AC62();
		Wonderland_Private_Server.ActionCodes.AC65 ac65 = new Wonderland_Private_Server.ActionCodes.AC65();

		// 50a. Rest furniture (39022 香精檜木浴桶) restores HP/SP to full + emits AC 8,1 & AC 20,8
		TentItem bed;
		Assert(p1.Tent.AddFurnitureDirect(39022, 34, 42, 1, 0, 0, out bed) && bed != null, "50a Added rest furniture 39022");
		p1.CurHP = 1;
		p1.CurSP = 1;
		DrainOutgoingPackets(p1);
		{
			RecievePacket rpRest = new RecievePacket(new byte[] { 244, 68, 4, 0, 62, 7, bed.index, 0 });
			rpRest.Unpack8();
			ac62.ProcessPkt(p1, rpRest);
		}
		List<byte[]> restPkts = DrainOutgoingPackets(p1);
		Assert(p1.CurHP == p1.FullHP && p1.CurSP == p1.FullSP, "50a Rest furniture restored full HP/SP");
		Assert(restPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 8 && b[5] == 1; }), "50a Emitted AC 8,1 stat sync");
		Assert(restPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }), "50a Emitted AC 20,8 unlock");

		// 50b. Storage furniture (39019 大櫥櫃) opens storage via AC30.SendStorageOpen
		TentItem cabinet;
		Assert(p1.Tent.AddFurnitureDirect(39019, 36, 42, 1, 0, 0, out cabinet) && cabinet != null, "50b Added storage furniture 39019");
		DrainOutgoingPackets(p1);
		{
			RecievePacket rpStor = new RecievePacket(new byte[] { 244, 68, 4, 0, 62, 7, cabinet.index, 0 });
			rpStor.Unpack8();
			ac62.ProcessPkt(p1, rpStor);
		}
		List<byte[]> storPkts = DrainOutgoingPackets(p1);
		Assert(storPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 30 && b[5] == 8; }), "50b Emitted AC 30,8 storage open");
		Assert(storPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 30 && b[5] == 1; }), "50b Emitted AC 30,1 storage items");
		Assert(storPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }), "50b Emitted AC 20,8 unlock");

		// 50c. Recycle bin (38055 at starter slot 2): qty clamping, locked item guard & multi-slot Parent resolution
		p1.Inv.AddItem(41001, 2);
		byte trashSlot = 0;
		for (byte s = 1; s <= 50; s++) { if (p1.Inv[s].ItemID == 41001) { trashSlot = s; break; } }
		Assert(trashSlot > 0, "50c Added 41001 x2 at slot " + trashSlot);
		// Lock test: locked item cannot be recycled
		p1.Inv[trashSlot].isLocked = true;
		DrainOutgoingPackets(p1);
		{
			RecievePacket rpLock = new RecievePacket(new byte[] { 244, 68, 6, 0, 62, 5, trashSlot, 1, 2, 0 });
			rpLock.Unpack8();
			ac62.ProcessPkt(p1, rpLock);
		}
		List<byte[]> lockPkts = DrainOutgoingPackets(p1);
		Assert(p1.Inv[trashSlot].ItemID == 41001 && p1.Inv[trashSlot].Ammt == 2, "50c Locked item protected from recycle bin");
		Assert(lockPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }), "50c Locked recycle emitted AC 20,8");
		p1.Inv[trashSlot].isLocked = false;

		// Multi-slot child cell -> Parent resolution on recycle bin
		byte childCell = 0;
		for (byte s = 1; s <= 50; s++) { if (s != trashSlot && p1.Inv[s].ItemID == 0) { childCell = s; break; } }
		Assert(childCell > 0, "50c Found empty secondary cell " + childCell);
		p1.Inv[childCell].Parent = trashSlot;
		{
			RecievePacket rpRec = new RecievePacket(new byte[] { 244, 68, 6, 0, 62, 5, childCell, 99, 2, 0 });
			rpRec.Unpack8();
			ac62.ProcessPkt(p1, rpRec);
		}
		Assert(p1.Inv[trashSlot].ItemID == 0, "50c Secondary cell resolved to Parent & clamped qty safely recycled 41001");
		p1.Inv[childCell].Parent = 0;

		// Multi-slot child cell -> Parent resolution on PlaceFurniture (AC 62,1)
		p1.Inv.AddItem(38007, 1);
		byte furnMain = 0;
		for (byte s = 1; s <= 50; s++) { if (p1.Inv[s].ItemID == 38007) { furnMain = s; break; } }
		byte furnSub = 0;
		for (byte s = 1; s <= 50; s++) { if (s != furnMain && p1.Inv[s].ItemID == 0) { furnSub = s; break; } }
		Assert(furnMain > 0 && furnSub > 0, "50c Prepared 38007 main=" + furnMain + " sub=" + furnSub);
		p1.Inv[furnSub].Parent = furnMain;
		byte[] plSubRaw = new byte[4 + 16];
		plSubRaw[0] = 244; plSubRaw[1] = 68; plSubRaw[2] = 16; plSubRaw[3] = 0;
		plSubRaw[4] = 62; plSubRaw[5] = 1; plSubRaw[6] = furnSub;
		BitConverter.GetBytes(35u).CopyTo(plSubRaw, 7);
		BitConverter.GetBytes(44u).CopyTo(plSubRaw, 11);
		BitConverter.GetBytes(1u).CopyTo(plSubRaw, 15);
		plSubRaw[19] = 0;
		{
			RecievePacket rp = new RecievePacket(plSubRaw);
			rp.Unpack8();
			ac62.ProcessPkt(p1, rp);
		}
		Assert(p1.Tent.HasItem(38007) && p1.Inv[furnMain].ItemID == 0, "50c AC 62,1 resolved multi-slot Parent and placed 38007");
		p1.Inv[furnSub].Parent = 0;

		// 50d. Invalid subcodes in AC62 & AC65 and truncated AC65,1 always emit unlock AC 20,8
		DrainOutgoingPackets(p1);
		{
			RecievePacket rpBad62 = new RecievePacket(new byte[] { 244, 68, 2, 0, 62, 99 });
			rpBad62.Unpack8();
			ac62.ProcessPkt(p1, rpBad62);
		}
		List<byte[]> bad62Pkts = DrainOutgoingPackets(p1);
		Assert(bad62Pkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }), "50d Invalid AC 62,99 emitted AC 20,8 unlock");

		DrainOutgoingPackets(p1);
		{
			RecievePacket rpBad65 = new RecievePacket(new byte[] { 244, 68, 2, 0, 65, 99 });
			rpBad65.Unpack8();
			ac65.ProcessPkt(p1, rpBad65);
		}
		List<byte[]> bad65Pkts = DrainOutgoingPackets(p1);
		Assert(bad65Pkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }), "50d Invalid AC 65,99 emitted AC 20,8 unlock");

		DrainOutgoingPackets(p1);
		{
			RecievePacket rpTrunc65 = new RecievePacket(new byte[] { 244, 68, 2, 0, 65, 1 });
			rpTrunc65.Unpack8();
			ac65.ProcessPkt(p1, rpTrunc65);
		}
		List<byte[]> trunc65Pkts = DrainOutgoingPackets(p1);
		Assert(trunc65Pkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }), "50d Truncated AC 65,1 emitted AC 20,8 unlock");

		p1.Tent.Close();
		gm12000.RemovePlayer(p1);
	}
}
