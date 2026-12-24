#pragma warning disable 168
using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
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
			Assert(p1.Inv[trashSlot].ItemID != 41001, "25e C->S 62,5 recycled 41001 into recycling bin slot 2");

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

		// 49b. Enlarge via AC 65,12 (1) with space contract 34133 -> broadcasts 65,12 (must NOT emit dead S->C 62,19 / 62,20)
		p1.Inv.AddItem((ushort)34133, 1);
		DrainOutgoingPackets(p1);
		{
			RecievePacket rp = new RecievePacket(new byte[] { 244, 68, 3, 0, 65, 12, 1 });
			rp.Unpack8();
			ac65.ProcessPkt(p1, rp);
		}
		List<byte[]> enPkts = DrainOutgoingPackets(p1);
		Assert(p1.Tent.Enlarged, "49b AC 65,12 enabled Enlarged");
		Assert(enPkts.Exists(delegate(byte[] b) { return b.Length >= 8 && b[4] == 65 && b[5] == 12 && b[6] == 3 && b[7] == 0; })
			&& enPkts.Exists(delegate(byte[] b) { return b.Length >= 8 && b[4] == 65 && b[5] == 12 && b[6] == 3 && b[7] == 1; }),
			"49b Emitted 4B S->C AC 65,12 (3,0) and (3,1)");
		Assert(!enPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 62 && b[5] == 19; }), "49b Did NOT emit dead S->C AC 62,19 on enlarge");
		Assert(!enPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 62 && b[5] == 20; }), "49b Did NOT emit dead S->C AC 62,20 on enlarge");

		// 49c. Independently switch 1F & 2F floor/wall colors (2F persists in state without emitting dead S->C 62,19 / 62,20)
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
		Assert(!colPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 62 && b[5] == 19; }),
			"49c Did NOT emit dead S->C 62,19");
		Assert(!colPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 62 && b[5] == 20; }),
			"49c Did NOT emit dead S->C 62,20");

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
		Assert(smiPkts.Exists(delegate(byte[] b) { return b.Length >= 8 && b[4] == 65 && b[5] == 12 && b[6] == 3 && b[7] == 0; })
			&& smiPkts.Exists(delegate(byte[] b) { return b.Length >= 8 && b[4] == 65 && b[5] == 12 && b[6] == 3 && b[7] == 1; }),
			"49e SendMapInfo emitted 4B AC 65,12 (3,0) and (3,1)");
		Assert(!smiPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 62 && b[5] == 19; }), "49e SendMapInfo did NOT emit dead AC 62,19");
		Assert(!smiPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 62 && b[5] == 20; }), "49e SendMapInfo did NOT emit dead AC 62,20");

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
		Assert(p1.Inv[trashSlot].ItemID != 41001, "50c Secondary cell resolved to Parent & clamped qty safely recycled 41001");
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

	public static void T60_Tent_Floor2WorkbenchCraftAndRollbackSafety(Phase4Ctx c)
	{
		Console.WriteLine("[Test 60] Tent 2F Workbench, Attached Tool, AC 64 Craft/Bounds/Rollback & 2F Functional Furniture");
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
		Assert(p1.CurMap == p1.Tent, "60a Entered Tent");

		Wonderland_Private_Server.ActionCodes.AC62 ac62 = new Wonderland_Private_Server.ActionCodes.AC62();
		Wonderland_Private_Server.ActionCodes.AC64 ac64 = new Wonderland_Private_Server.ActionCodes.AC64();
		Wonderland_Private_Server.ActionCodes.AC65 ac65 = new Wonderland_Private_Server.ActionCodes.AC65();

		// 60a. Enlarge to 2F (requires space contract 34133), place workbench 38007 & 38049 on floor 1, attach 38058 to 2F 38049
		p1.Inv.AddItem((ushort)34133, 1);
		{
			RecievePacket rpEn = new RecievePacket(new byte[] { 244, 68, 3, 0, 65, 12, 1 });
			rpEn.Unpack8();
			ac65.ProcessPkt(p1, rpEn);
		}
		Assert(p1.Tent.Enlarged, "60a Enlarged tent to 2F");

		p1.Inv.AddItem(38007, 1);
		byte sawBagSlot = 0;
		for (byte s = 1; s <= 50; s++) { if (p1.Inv[s].ItemID == 38007) { sawBagSlot = s; break; } }
		Assert(sawBagSlot > 0, "60a Added 38007 to bag slot " + sawBagSlot);
		DrainOutgoingPackets(p1);
		byte[] plSaw2f = new byte[4 + 17];
		plSaw2f[0] = 244; plSaw2f[1] = 68; plSaw2f[2] = 17; plSaw2f[3] = 0;
		plSaw2f[4] = 62; plSaw2f[5] = 1; plSaw2f[6] = sawBagSlot;
		BitConverter.GetBytes(35u).CopyTo(plSaw2f, 7);
		BitConverter.GetBytes(44u).CopyTo(plSaw2f, 11);
		BitConverter.GetBytes(1u).CopyTo(plSaw2f, 15);
		plSaw2f[19] = 0; plSaw2f[20] = 1;
		{
			RecievePacket rp = new RecievePacket(plSaw2f); rp.Unpack8(); ac62.ProcessPkt(p1, rp);
		}
		List<byte[]> sawPkts = DrainOutgoingPackets(p1);
		byte[] p62_1Saw = sawPkts.Find(delegate(byte[] b) { return b.Length >= 8 && b[4] == 62 && b[5] == 1; });
		Assert(p62_1Saw != null, "60a Emitted S->C 62,1 for 2F 38007");
		ushort sawSlot2f = BitConverter.ToUInt16(p62_1Saw, 6);
		TentItem sawTi2f = p1.Tent.GetFurnitureByIndex((byte)sawSlot2f);
		Assert(sawTi2f != null && sawTi2f.ItemID == 38007 && sawTi2f.floor == 1 && p1.Tent.HasItem(38007) && p1.Tent.HasItemOnFloor(38007, 1),
			"60a 38007 placed on 2F (floor=1) and detected by HasItem/HasItemOnFloor");

		p1.Inv.AddItem(38049, 1);
		byte wbBagSlot = 0;
		for (byte s = 1; s <= 50; s++) { if (p1.Inv[s].ItemID == 38049) { wbBagSlot = s; break; } }
		DrainOutgoingPackets(p1);
		byte[] plWb2f = new byte[4 + 17];
		plWb2f[0] = 244; plWb2f[1] = 68; plWb2f[2] = 17; plWb2f[3] = 0;
		plWb2f[4] = 62; plWb2f[5] = 1; plWb2f[6] = wbBagSlot;
		BitConverter.GetBytes(32u).CopyTo(plWb2f, 7);
		BitConverter.GetBytes(40u).CopyTo(plWb2f, 11);
		BitConverter.GetBytes(1u).CopyTo(plWb2f, 15);
		plWb2f[19] = 0; plWb2f[20] = 1;
		{
			RecievePacket rp = new RecievePacket(plWb2f); rp.Unpack8(); ac62.ProcessPkt(p1, rp);
		}
		List<byte[]> wbPkts = DrainOutgoingPackets(p1);
		byte[] p62_1Wb = wbPkts.Find(delegate(byte[] b) { return b.Length >= 8 && b[4] == 62 && b[5] == 1; });
		Assert(p62_1Wb != null, "60a Emitted S->C 62,1 for 2F 38049");
		ushort wbSlot2f = BitConverter.ToUInt16(p62_1Wb, 6);

		p1.Inv.AddItem(38058, 1);
		byte knifeBagSlot = 0;
		for (byte s = 1; s <= 50; s++) { if (p1.Inv[s].ItemID == 38058) { knifeBagSlot = s; break; } }
		DrainOutgoingPackets(p1);
		{
			byte[] mntRaw = new byte[] { 244, 68, 5, 0, 62, 4, knifeBagSlot, (byte)(wbSlot2f & 0xFF), (byte)(wbSlot2f >> 8) };
			RecievePacket rp = new RecievePacket(mntRaw); rp.Unpack8(); ac62.ProcessPkt(p1, rp);
		}
		List<byte[]> mntPkts = DrainOutgoingPackets(p1);
		byte[] p62_5 = mntPkts.Find(delegate(byte[] b) { return b.Length >= 12 && b[4] == 62 && b[5] == 5; });
		Assert(p62_5 != null, "60a Attached 38058 onto 2F 38049");
		ushort knifeChildSlot = BitConverter.ToUInt16(p62_5, 6);
		TentItem knifeTi2f = p1.Tent.GetFurnitureByIndex((byte)knifeChildSlot);
		Assert(knifeTi2f != null && knifeTi2f.ItemID == 38058 && knifeTi2f.floor == 1 && knifeTi2f.parentSlot == (byte)wbSlot2f
			&& p1.Tent.HasItem(38058) && p1.Tent.HasItemOnFloor(38058, 1) && p1.Tent.HasAttachedTool((byte)wbSlot2f, 38058),
			"60a 2F attached 38058 inherited floor=1 and detected by Tent queries");

		// Verify DB save/load preserves floor=1 and parentSlot for 2F workbench & attached tool
		Assert(cdb.SaveTent(cid1, p1.Tent), "60a SaveTent persisted 2F workbench & attached tool");
		Player pReload60 = CreateTestPlayer(cid1, "P1Rel60", itemDat);
		gdb.LoadFinalData(pReload60);
		TentItem relSaw2f = pReload60.Tent.GetFurnitureByIndex((byte)sawSlot2f);
		TentItem relKnife2f = pReload60.Tent.GetFurnitureByIndex((byte)knifeChildSlot);
		Assert(relSaw2f != null && relSaw2f.ItemID == 38007 && relSaw2f.floor == 1, "60a Reloaded 38007 preserved floor=1");
		Assert(relKnife2f != null && relKnife2f.ItemID == 38058 && relKnife2f.floor == 1 && relKnife2f.parentSlot == (byte)wbSlot2f,
			"60a Reloaded 38058 preserved floor=1 and parentSlot");

		// 60b. Craft via AC 64,1 using 2F 38007 (37010) and 2F attached 38058 without harming enhanced gear
		ushort rec38007Idx = 0;
		Compound2Recipe rec38007 = null;
		ushort rec38058Idx = 0;
		Compound2Recipe rec38058 = null;
		for (ushort ri = 1; ri <= 800; ri++)
		{
			Compound2Recipe cand = Compound2DatLoader.GetByIndex(ri);
			if (cand == null || cand.Materials.Count == 0) continue;
			if (rec38007 == null && cand.OutputItemID == 37010 && cand.ToolItemID == 38007)
			{
				rec38007Idx = ri;
				rec38007 = cand;
			}
			if (rec38058 == null && cand.ToolItemID == 38058)
			{
				rec38058Idx = ri;
				rec38058 = cand;
			}
		}
		Assert(rec38007 != null && rec38058 != null, "60b Found Compound2 recipes for 38007 & 38058");

		for (int mi = 0; mi < rec38007.Materials.Count; mi++)
		{
			p1.Inv.AddItem(rec38007.Materials[mi].ItemID, rec38007.Materials[mi].Qty);
		}
		DrainOutgoingPackets(p1);
		{
			byte[] c07Raw = new byte[] {
				244, 68, 12, 0,
				64, 1, (byte)(sawSlot2f & 0xFF), (byte)(sawSlot2f >> 8),
				(byte)(rec38007Idx & 0xFF), (byte)(rec38007Idx >> 8),
				1, 0, 0, 0, 0, 0, 0
			};
			RecievePacket rp = new RecievePacket(c07Raw); rp.Unpack8(); ac64.ProcessPkt(p1, rp);
		}
		List<byte[]> c07Pkts = DrainOutgoingPackets(p1);
		Assert(p1.Inv.ContainsItem(37010)
			&& c07Pkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 64 && b[5] == 1; })
			&& c07Pkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 64 && b[5] == 4; }),
			"60b Crafted 37010 using 2F workbench 38007");

		for (int mi = 0; mi < rec38058.Materials.Count; mi++)
		{
			p1.Inv.AddItem(rec38058.Materials[mi].ItemID, rec38058.Materials[mi].Qty);
		}
		DrainOutgoingPackets(p1);
		{
			byte[] c58Raw = new byte[] {
				244, 68, 12, 0,
				64, 1, (byte)(wbSlot2f & 0xFF), (byte)(wbSlot2f >> 8),
				(byte)(rec38058Idx & 0xFF), (byte)(rec38058Idx >> 8),
				1, 0, 0, 0, 0, 0, 0
			};
			RecievePacket rp = new RecievePacket(c58Raw); rp.Unpack8(); ac64.ProcessPkt(p1, rp);
		}
		Assert(p1.Inv.ContainsItem(rec38058.OutputItemID), "60b Crafted " + rec38058.OutputItemID + " using 2F attached 38058");

		// 60c. Batch bound (batchQty=0) & broken tool durability (Damage>=100) emit S->C 64,11 unlock
		DrainOutgoingPackets(p1);
		{
			byte[] badQtyRaw = new byte[] {
				244, 68, 12, 0,
				64, 1, (byte)(sawSlot2f & 0xFF), (byte)(sawSlot2f >> 8),
				(byte)(rec38007Idx & 0xFF), (byte)(rec38007Idx >> 8),
				0, 0, 0, 0, 0, 0, 0
			};
			RecievePacket rp = new RecievePacket(badQtyRaw); rp.Unpack8(); ac64.ProcessPkt(p1, rp);
		}
		List<byte[]> badQtyPkts = DrainOutgoingPackets(p1);
		Assert(badQtyPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 64 && b[5] == 11; }),
			"60c batchQty=0 rejected with S->C 64,11 unlock");

		sawTi2f.Damage = 100;
		DrainOutgoingPackets(p1);
		{
			byte[] brokenRaw = new byte[] {
				244, 68, 12, 0,
				64, 1, (byte)(sawSlot2f & 0xFF), (byte)(sawSlot2f >> 8),
				(byte)(rec38007Idx & 0xFF), (byte)(rec38007Idx >> 8),
				1, 0, 0, 0, 0, 0, 0
			};
			RecievePacket rp = new RecievePacket(brokenRaw); rp.Unpack8(); ac64.ProcessPkt(p1, rp);
		}
		List<byte[]> brokenPkts = DrainOutgoingPackets(p1);
		Assert(brokenPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 64 && b[5] == 11; }),
			"60c Broken 2F workbench (Damage=100) rejected with S->C 64,11 unlock");
		sawTi2f.Damage = 0;

		// 60d. Inventory full exact-slot rollback preserving enhanced equipment of same OutputItemID
		for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
		PhxItemInfo outPhx = itemDat.GetItemByID(rec38007.OutputItemID);
		Assert(outPhx != null && outPhx.ItemID == rec38007.OutputItemID, "60d Resolved output PhxItemInfo");
		p1.Inv.AddItem(rec38007.OutputItemID, 1);
		byte enhSlot = 0;
		for (byte s = 1; s <= 50; s++) { if (p1.Inv[s].ItemID == rec38007.OutputItemID) { enhSlot = s; break; } }
		Assert(enhSlot > 0, "60d Placed enhanced output item at slot " + enhSlot);
		p1.Inv[enhSlot].Forge = 7;
		p1.Inv[enhSlot].SocketID = 2001;
		byte enhAmtBefore = p1.Inv[enhSlot].Stackable ? (byte)50 : (byte)1;
		p1.Inv[enhSlot].Ammt = enhAmtBefore;

		Dictionary<ushort, int> matReqMap = new Dictionary<ushort, int>();
		for (int mi = 0; mi < rec38007.Materials.Count; mi++)
		{
			int cur;
			matReqMap.TryGetValue(rec38007.Materials[mi].ItemID, out cur);
			matReqMap[rec38007.Materials[mi].ItemID] = cur + rec38007.Materials[mi].Qty;
		}
		List<byte> matSlots = new List<byte>();
		List<ushort> matIds = new List<ushort>();
		List<byte> matAmts = new List<byte>();
		foreach (KeyValuePair<ushort, int> kv in matReqMap)
		{
			byte giveQty = (byte)Math.Min(50, kv.Value + 1);
			p1.Inv.AddItem(kv.Key, giveQty);
			for (byte s = 1; s <= 50; s++)
			{
				if (p1.Inv[s].ItemID == kv.Key && !matSlots.Contains(s))
				{
					matSlots.Add(s);
					matIds.Add(kv.Key);
					matAmts.Add(p1.Inv[s].Ammt);
				}
			}
		}
		ushort fillerId = 41001;
		if (fillerId == rec38007.OutputItemID || matReqMap.ContainsKey(fillerId)) fillerId = 41002;
		PhxItemInfo fillerInfo = itemDat.GetItemByID(fillerId);
		Assert(fillerInfo != null && fillerInfo.ItemID == fillerId, "60d Resolved filler PhxItemInfo");
		for (byte s = 1; s <= 50; s++)
		{
			if (p1.Inv[s].ItemID == 0 && p1.Inv[s].Parent == 0)
			{
				p1.Inv[s].CopyFrom(fillerInfo);
				p1.Inv[s].Ammt = 1;
			}
		}
		Assert(p1.Inv.unFilledCount == 0, "60d Inventory completely full before craft rollback test");

		DrainOutgoingPackets(p1);
		{
			byte[] fullRaw = new byte[] {
				244, 68, 12, 0,
				64, 1, (byte)(sawSlot2f & 0xFF), (byte)(sawSlot2f >> 8),
				(byte)(rec38007Idx & 0xFF), (byte)(rec38007Idx >> 8),
				1, 0, 0, 0, 0, 0, 0
			};
			RecievePacket rp = new RecievePacket(fullRaw); rp.Unpack8(); ac64.ProcessPkt(p1, rp);
		}
		List<byte[]> fullPkts = DrainOutgoingPackets(p1);
		Assert(fullPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 64 && b[5] == 11; }),
			"60d Full bag craft failure emitted S->C 64,11 unlock");
		Assert(p1.Inv[enhSlot].ItemID == rec38007.OutputItemID && p1.Inv[enhSlot].Ammt == enhAmtBefore
			&& p1.Inv[enhSlot].Forge == 7 && p1.Inv[enhSlot].SocketID == 2001,
			"60d Existing enhanced equipment preserved untouched on rollback");
		for (int i = 0; i < matSlots.Count; i++)
		{
			byte ms = matSlots[i];
			Assert(p1.Inv[ms].ItemID == matIds[i] && p1.Inv[ms].Ammt == matAmts[i],
				"60d Material slot " + ms + " rolled back to exact item " + matIds[i] + " x" + matAmts[i]);
		}

		// 60e. 2F Recycle Bin (AC 62,5) & 2F Functional Furniture (AC 62,7 rest / AC 62,9 storage)
		for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
		TentItem bin2f;
		TentItem bed2f;
		TentItem cab2f;
		Assert(p1.Tent.AddFurnitureDirect(38055, 38, 40, 1, 0, 1, out bin2f) && bin2f != null && bin2f.floor == 1, "60e Placed 2F recycle bin 38055");
		Assert(p1.Tent.AddFurnitureDirect(39022, 34, 42, 1, 0, 1, out bed2f) && bed2f != null && bed2f.floor == 1, "60e Placed 2F rest furniture 39022");
		Assert(p1.Tent.AddFurnitureDirect(39019, 36, 42, 1, 0, 1, out cab2f) && cab2f != null && cab2f.floor == 1, "60e Placed 2F storage cabinet 39019");

		p1.Inv.AddItem(41001, 1);
		byte trashSlot2f = 0;
		for (byte s = 1; s <= 50; s++) { if (p1.Inv[s].ItemID == 41001) { trashSlot2f = s; break; } }
		DrainOutgoingPackets(p1);
		{
			RecievePacket rpRec2f = new RecievePacket(new byte[] { 244, 68, 6, 0, 62, 5, trashSlot2f, 1, bin2f.index, 0 });
			rpRec2f.Unpack8();
			ac62.ProcessPkt(p1, rpRec2f);
		}
		List<byte[]> rec2fPkts = DrainOutgoingPackets(p1);
		Assert(p1.Inv[trashSlot2f].ItemID != 41001 && rec2fPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }),
			"60e AC 62,5 recycled item into 2F recycle bin and emitted AC 20,8");

		p1.CurHP = 1;
		p1.CurSP = 1;
		DrainOutgoingPackets(p1);
		{
			RecievePacket rpBed2f = new RecievePacket(new byte[] { 244, 68, 4, 0, 62, 7, bed2f.index, 0 });
			rpBed2f.Unpack8();
			ac62.ProcessPkt(p1, rpBed2f);
		}
		List<byte[]> bed2fPkts = DrainOutgoingPackets(p1);
		Assert(p1.CurHP == p1.FullHP && p1.CurSP == p1.FullSP
			&& bed2fPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 8 && b[5] == 1; })
			&& bed2fPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }),
			"60e AC 62,7 on 2F rest furniture restored HP/SP and emitted AC 8,1 + AC 20,8");

		DrainOutgoingPackets(p1);
		{
			RecievePacket rpCab2f = new RecievePacket(new byte[] { 244, 68, 4, 0, 62, 9, cab2f.index, 0 });
			rpCab2f.Unpack8();
			ac62.ProcessPkt(p1, rpCab2f);
		}
		List<byte[]> cab2fPkts = DrainOutgoingPackets(p1);
		Assert(cab2fPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 30 && b[5] == 8; })
			&& cab2fPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 30 && b[5] == 1; })
			&& cab2fPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }),
			"60e AC 62,9 on 2F storage furniture opened storage");

		// 60f. Detach 2F attached tool via AC 62,6 and confirm parent 2F floor preserved
		{
			byte[] det2fRaw = new byte[] { 244, 68, 6, 0, 62, 6, (byte)(knifeChildSlot & 0xFF), (byte)(knifeChildSlot >> 8), (byte)(wbSlot2f & 0xFF), (byte)(wbSlot2f >> 8) };
			RecievePacket rp = new RecievePacket(det2fRaw); rp.Unpack8(); ac62.ProcessPkt(p1, rp);
		}
		TentItem wbAfterDetach = p1.Tent.GetFurnitureByIndex((byte)wbSlot2f);
		Assert(!p1.Tent.HasItem(38058) && p1.Inv.ContainsItem(38058) && wbAfterDetach != null && wbAfterDetach.floor == 1,
			"60f Detached 2F 38058 back to bag while parent 2F workbench retained floor=1");

		p1.Tent.Close();
		gm12000.RemovePlayer(p1);
	}

	private static PhxItemInfo FindFirstWearableBySlot(PhxItemDat itemDat, byte wearSlot, ushort excludeItemId)
	{
		if (itemDat == null) return null;
		for (ushort id = 10001; id <= 30000; id++)
		{
			if (id == excludeItemId) continue;
			PhxItemInfo info = itemDat.GetItemByID(id);
			if (info != null && info.ItemID == id && info.Equippos == wearSlot)
			{
				return info;
			}
		}
		return null;
	}

	private static List<string> ExtractBig5ChatNotices(List<byte[]> pkts)
	{
		List<string> msgs = new List<string>();
		if (pkts == null) return msgs;
		global::System.Text.Encoding big5 = global::System.Text.Encoding.GetEncoding(950);
		for (int i = 0; i < pkts.Count; i++)
		{
			byte[] b = pkts[i];
			if (b != null && b.Length > 10 && b[4] == 2 && b[5] == 2)
			{
				msgs.Add(big5.GetString(b, 10, b.Length - 10));
			}
		}
		return msgs;
	}

	public static void T135_Craft_D301_MagnifierAndRestoreBox(Phase4Ctx c)
	{
		Player p1 = c.P1;
		PhxItemDat itemDat = c.ItemDat;
		Console.WriteLine("[Test 135] D3-01 Magnifier (34179) & Restore Box (34198)");

		Assert(MallBoxHelper.IsKnownFunctionalItem(34179), "135 IsKnownFunctionalItem(34179)");
		Assert(MallBoxHelper.IsKnownFunctionalItem(34198), "135 IsKnownFunctionalItem(34198)");

		PhxItemInfo wpnA = FindFirstWearableBySlot(itemDat, 3, 0);
		PhxItemInfo wpnB = FindFirstWearableBySlot(itemDat, 3, (wpnA != null) ? wpnA.ItemID : (ushort)0);
		Assert(wpnA != null && wpnB != null, "135 Resolved two wearable weapon PhxItemInfo entries");

		for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
		p1.Inv[1].CopyFrom(wpnA);
		p1.Inv[1].Ammt = 1;
		p1.Inv[1].Forge = 4;
		p1.Inv[1].SocketID = 2001;
		p1.Inv[1].SewID = wpnB.ItemID;
		p1.Inv[1].Damage = 12;

		Assert(p1.Inv.AddItem(34179, 1) == 1, "135 Added 1x Magnifier (34179)");
		byte magSlot = 0;
		for (byte s = 1; s <= 50; s++) { if (p1.Inv[s].ItemID == 34179) { magSlot = s; break; } }
		Assert(magSlot >= 1, "135 Located Magnifier slot");

		DrainOutgoingPackets(p1);
		Assert(MallBoxHelper.TryUseFunctionalItem(p1, magSlot, 34179), "135 TryUseFunctionalItem(34179) handled");
		List<byte[]> magPkts = DrainOutgoingPackets(p1);
		Assert(p1.Inv[magSlot].ItemID == 0, "135 Magnifier consumed 1");
		Assert(magPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 23 && b[5] == 15; }),
			"135 Magnifier emitted AC 23,15 unlock");
		List<string> magMsgs = ExtractBig5ChatNotices(magPkts);
		Assert(magMsgs.Exists(delegate(string s)
		{
			return s.IndexOf("[放大鏡]", StringComparison.Ordinal) >= 0
				&& s.IndexOf("+4", StringComparison.Ordinal) >= 0
				&& s.IndexOf(wpnB.ItemID.ToString(), StringComparison.Ordinal) >= 0;
		}), "135 Magnifier output detailed chat inspection");

		// Restore Box (34198): clear SewID first, then guard when no restorable equip remains
		Assert(p1.Inv.AddItem(34198, 2) == 2, "135 Added 2x Restore Box (34198)");
		byte boxSlot = 0;
		for (byte s = 1; s <= 50; s++) { if (p1.Inv[s].ItemID == 34198) { boxSlot = s; break; } }
		Assert(boxSlot >= 1 && p1.Inv[boxSlot].Ammt == 2, "135 Located 2x Restore Box slot");

		DrainOutgoingPackets(p1);
		Assert(MallBoxHelper.TryUseFunctionalItem(p1, boxSlot, 34198), "135 TryUseFunctionalItem(34198) restored SewID");
		List<byte[]> restorePkts = DrainOutgoingPackets(p1);
		Assert(p1.Inv[1].SewID == 0, "135 Restore Box cleared SewID to 0");
		Assert(p1.Inv[boxSlot].ItemID == 34198 && p1.Inv[boxSlot].Ammt == 1, "135 Restore Box consumed 1 (1 remaining)");
		Assert(restorePkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 23 && b[5] == 15; }),
			"135 Restore Box emitted AC 23,15 unlock");

		// Clear remaining mods so no restorable equipment exists -> must NOT consume
		p1.Inv[1].Forge = 0;
		p1.Inv[1].SocketID = 0;
		p1.Inv[1].BombID = 0;
		DrainOutgoingPackets(p1);
		Assert(MallBoxHelper.TryUseFunctionalItem(p1, boxSlot, 34198), "135 TryUseFunctionalItem(34198) handled when nothing to restore");
		List<byte[]> noRestorePkts = DrainOutgoingPackets(p1);
		Assert(p1.Inv[boxSlot].ItemID == 34198 && p1.Inv[boxSlot].Ammt == 1, "135 Restore Box NOT consumed when no restorable equip");
		Assert(noRestorePkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 23 && b[5] == 15; }),
			"135 Restore Box no-op still emitted AC 23,15 unlock");
	}

	public static void T136_Craft_D301_SewingKitAndWeaponMold(Phase4Ctx c)
	{
		Player p1 = c.P1;
		PhxItemDat itemDat = c.ItemDat;
		Console.WriteLine("[Test 136] D3-01 Sewing Kit (34167) & Weapon Mold (34170)");

		Assert(MallBoxHelper.IsKnownFunctionalItem(34167), "136 IsKnownFunctionalItem(34167)");
		Assert(MallBoxHelper.IsKnownFunctionalItem(34170), "136 IsKnownFunctionalItem(34170)");

		PhxItemInfo wpnA = FindFirstWearableBySlot(itemDat, 3, 0);
		PhxItemInfo wpnB = FindFirstWearableBySlot(itemDat, 3, (wpnA != null) ? wpnA.ItemID : (ushort)0);
		PhxItemInfo hatA = FindFirstWearableBySlot(itemDat, 1, 0);
		Assert(wpnA != null && wpnB != null && hatA != null, "136 Resolved two weapons and one headgear");

		// Guard: mismatched wear slots -> Sewing Kit must NOT consume
		for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
		p1.Inv[1].CopyFrom(wpnA);
		p1.Inv[1].Ammt = 1;
		p1.Inv[2].CopyFrom(hatA);
		p1.Inv[2].Ammt = 1;
		Assert(p1.Inv.AddItem(34167, 1) == 1, "136 Added 1x Sewing Kit (34167)");
		byte kitSlot = 0;
		for (byte s = 1; s <= 50; s++) { if (p1.Inv[s].ItemID == 34167) { kitSlot = s; break; } }
		Assert(kitSlot >= 1, "136 Located Sewing Kit slot");

		DrainOutgoingPackets(p1);
		Assert(MallBoxHelper.TryUseFunctionalItem(p1, kitSlot, 34167), "136 Sewing Kit handled mismatched slots");
		List<byte[]> mismatchPkts = DrainOutgoingPackets(p1);
		Assert(p1.Inv[kitSlot].ItemID == 34167 && p1.Inv[kitSlot].Ammt == 1, "136 Sewing Kit NOT consumed on mismatched slots");
		Assert(p1.Inv[1].SewID == 0, "136 Base weapon SewID unchanged on guard");
		Assert(mismatchPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 23 && b[5] == 15; }),
			"136 Sewing Kit guard emitted AC 23,15 unlock");

		// Success: two same-slot weapons -> SewID set to wpnB.ItemID, consume wpnB & 34167
		p1.Inv[2].CopyFrom(wpnB);
		p1.Inv[2].Ammt = 1;
		DrainOutgoingPackets(p1);
		Assert(MallBoxHelper.TryUseFunctionalItem(p1, kitSlot, 34167), "136 Sewing Kit succeeded on same-slot weapons");
		List<byte[]> sewPkts = DrainOutgoingPackets(p1);
		Assert(p1.Inv[1].SewID == wpnB.ItemID, "136 Base weapon SewID set to look weapon ItemID");
		Assert(p1.Inv[2].ItemID == 0, "136 Look weapon consumed");
		Assert(p1.Inv[kitSlot].ItemID == 0, "136 Sewing Kit consumed");
		Assert(sewPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 23 && b[5] == 15; }),
			"136 Sewing Kit success emitted AC 23,15 unlock");

		// Weapon Mold (34170) [A-07]: authentic weapon appearance sewing (same weapon type) via AC 23,14 triple compound
		for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
		p1.Inv[1].CopyFrom(wpnA);
		p1.Inv[1].Ammt = 1;
		PhxItemInfo wpnSameType = null;
		foreach (ItemPriceInfo cand in ItemDatLoader.GetAll())
		{
			if (cand != null && cand.ItemID != wpnA.ItemID && cand.WearAt == 3 && cand.Type == wpnA.ItemType)
			{
				wpnSameType = itemDat.GetItemByID(cand.ItemID);
				if (wpnSameType != null) break;
			}
		}
		Assert(wpnSameType != null, "136 Found same-type weapon for 34170 Weapon Mold sewing");
		p1.Inv[2].CopyFrom(wpnSameType);
		p1.Inv[2].Ammt = 1;
		Assert(p1.Inv.AddItem(34170, 1) == 1, "136 Added 1x Weapon Mold (34170)");
		byte moldSlot = 0;
		for (byte s = 1; s <= 50; s++) { if (p1.Inv[s].ItemID == 34170) { moldSlot = s; break; } }
		Assert(moldSlot >= 1, "136 Located 34170 Weapon Mold slot");

		Wonderland_Private_Server.ActionCodes.AC23 ac23Mold = new Wonderland_Private_Server.ActionCodes.AC23();
		DrainOutgoingPackets(p1);
		RecievePacket rpMold = new RecievePacket(new byte[] { 244, 68, 6, 0, 23, 14, 3, 1, 2, moldSlot });
		rpMold.Unpack8();
		ac23Mold.ProcessPkt(p1, rpMold);
		List<byte[]> moldPkts = DrainOutgoingPackets(p1);
		Assert(p1.Inv[1].SewID == wpnSameType.ItemID && p1.Inv[2].ItemID == 0 && p1.Inv[moldSlot].ItemID == 0,
			"136 [A-07] 34170 Weapon Mold sewed same-type weapon appearance and consumed look weapon + mold");
		Assert(moldPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 23 && b[5] == 13; }),
			"136 Weapon Mold emitted AC 23,13 compound result");
	}

	public static void T137_Tent_D104_FurnitureDamagePreservedOnPickupAndDb(Phase4Ctx c)
	{
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		CharacterDataBase cdb = c.Cdb;
		PhxItemDat itemDat = c.ItemDat;
		Console.WriteLine("[Test 137] D1-04 Tent furniture/tool damage preserved on DB round-trip & pickup");

		// Idempotent schema check
		cdb.EnsureTentItemsTable();
		cdb.EnsureTentItemsTable();

		for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
		Assert(p1.Inv.AddItem(38007, 1) == 1, "137 Added furniture 38007 to bag");
		byte furnBagSlot = 0;
		for (byte s = 1; s <= 50; s++) { if (p1.Inv[s].ItemID == 38007) { furnBagSlot = s; break; } }
		Assert(furnBagSlot >= 1, "137 Located 38007 in bag");
		p1.Inv[furnBagSlot].Damage = 35;

		TentItem placed;
		Assert(p1.Tent.PlaceFurniture(p1, furnBagSlot, 36, 45, 1, 0, 0, out placed) && placed != null,
			"137 Placed furniture 38007 in tent");
		Assert(placed.Damage == 35, "137 Placed TentItem kept Damage=35");

		Assert(cdb.SaveTent(cid1, p1.Tent), "137 SaveTent persisted chartentitems.damage");
		DataTable dmgDt = cdb.GetDataTable("SELECT damage FROM chartentitems WHERE charID = @cid AND itemID = 38007;",
			new RCLibrary.Core.DbParam("@cid", cid1));
		Assert(dmgDt != null && dmgDt.Rows.Count == 1 && Convert.ToInt32(dmgDt.Rows[0]["damage"]) == 35,
			"137 chartentitems.damage stored 35 in DB");

		Player pReload = CreateTestPlayer(cid1, "P1TentDmgRel", itemDat);
		Assert(cdb.LoadTent(cid1, pReload.Tent), "137 LoadTent reloaded tent from DB");
		TentItem relItem = pReload.Tent.GetFurnitureByIndex(placed.index);
		Assert(relItem != null && relItem.ItemID == 38007 && relItem.Damage == 35,
			"137 Reloaded TentItem restored Damage=35");

		for (byte s = 1; s <= 50; s++) pReload.Inv[s].Clear();
		Assert(pReload.Tent.PickupFurniture(pReload, relItem.index), "137 PickupFurniture returned 38007 to bag");
		byte retSlot = 0;
		for (byte s = 1; s <= 50; s++) { if (pReload.Inv[s].ItemID == 38007) { retSlot = s; break; } }
		Assert(retSlot >= 1 && pReload.Inv[retSlot].Damage == 35,
			"137 Picked-up furniture retained Damage=35 in bag (not reset to 0)");

		// Also verify DetachTool preserves attached tool Damage
		TentItem wb;
		Assert(pReload.Tent.AddFurnitureDirect(38049, 30, 30, 1, 0, 0, out wb) && wb != null,
			"137 Added workbench 38049 for DetachTool check");
		Assert(pReload.Inv.AddItem(38058, 1) == 1, "137 Added tool 38058 to bag");
		byte toolBagSlot = 0;
		for (byte s = 1; s <= 50; s++) { if (pReload.Inv[s].ItemID == 38058) { toolBagSlot = s; break; } }
		pReload.Inv[toolBagSlot].Damage = 22;
		TentItem attachedTool;
		Assert(pReload.Tent.AttachTool(pReload, toolBagSlot, wb.index, out attachedTool) && attachedTool != null && attachedTool.Damage == 22,
			"137 Attached tool 38058 retained Damage=22");
		ushort detachedId;
		Assert(pReload.Tent.DetachTool(pReload, attachedTool.index, wb.index, out detachedId) && detachedId == 38058,
			"137 DetachTool returned 38058 to bag");
		byte detSlot = 0;
		for (byte s = 1; s <= 50; s++) { if (pReload.Inv[s].ItemID == 38058) { detSlot = s; break; } }
		Assert(detSlot >= 1 && pReload.Inv[detSlot].Damage == 22,
			"137 Detached tool retained Damage=22 in bag");
	}

	public static void T138_Account_D405_ExpBoostAndPeaceRamenPersistence(Phase4Ctx c)
	{
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		CharacterDataBase cdb = c.Cdb;
		PhxItemDat itemDat = c.ItemDat;
		Console.WriteLine("[Test 138] D4-05 ExpBoost & PeaceRamen timed buff persistence");

		// Idempotent schema check
		cdb.EnsureTimedBuffColumns();
		cdb.EnsureTimedBuffColumns();

		Assert(cdb.WriteNewPlayer(cid1, p1), "138 WriteNewPlayer created base character row");

		p1.ExpBoostMultiplier = 2.0;
		p1.ExpBoostUntil = DateTime.Now.AddSeconds(600);
		p1.PeaceRamenUntilUtc = DateTime.UtcNow.AddSeconds(600);
		Assert(cdb.WritePlayer(cid1, p1, true), "138 WritePlayer persisted active timed buffs");

		Player pReload = CreateTestPlayer(cid1, "P1BuffRel", itemDat);
		Assert(cdb.GetCharacterData(cid1, ref pReload), "138 GetCharacterData reloaded active timed buffs");
		double expRem = (pReload.ExpBoostUntil - DateTime.Now).TotalSeconds;
		double peaceRem = (pReload.PeaceRamenUntilUtc - DateTime.UtcNow).TotalSeconds;
		Assert(Math.Abs(pReload.ExpBoostMultiplier - 2.0) < 0.001, "138 Restored ExpBoostMultiplier == 2.0");
		Assert(expRem >= 580.0 && expRem <= 610.0, "138 Restored ExpBoostUntil ~600s remaining (actual=" + expRem.ToString("F1") + ")");
		Assert(peaceRem >= 580.0 && peaceRem <= 610.0, "138 Restored PeaceRamenUntilUtc ~600s remaining (actual=" + peaceRem.ToString("F1") + ")");

		// Expired buffs must persist as 0 and stay inactive after reload
		p1.ExpBoostMultiplier = 2.0;
		p1.ExpBoostUntil = DateTime.Now.AddSeconds(-60);
		p1.PeaceRamenUntilUtc = DateTime.UtcNow.AddSeconds(-60);
		Assert(cdb.WritePlayer(cid1, p1, true), "138 WritePlayer persisted expired timed buffs as 0");

		Player pExpired = CreateTestPlayer(cid1, "P1BuffExp", itemDat);
		Assert(cdb.GetCharacterData(cid1, ref pExpired), "138 GetCharacterData reloaded expired timed buffs");
		Assert(pExpired.ExpBoostMultiplier == 0.0, "138 Expired ExpBoostMultiplier reset to 0");
		Assert(pExpired.ExpBoostUntil <= DateTime.Now, "138 Expired ExpBoostUntil inactive");
		Assert(pExpired.PeaceRamenUntilUtc <= DateTime.UtcNow, "138 Expired PeaceRamenUntilUtc inactive");
	}

	public static void T149_Tent_D101_IndependentCabinetDepositMoveWithdraw(Phase4Ctx c)
	{
		Console.WriteLine("[Test 149] D1-01 Independent Tent Storage Cabinets (Deposit / Move / Withdraw / Pickup Guard)");
		Player p1 = c.P1;
		Game.IMap prevMap = p1.CurMap;
		List<TentItem> prevItems = p1.Tent.GetItemsSnapshot();
		Dictionary<byte, Dictionary<byte, InvItem>> prevCabs = p1.Tent.GetCabinetSnapshot();
		try
		{
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.Tent.ClearCabinetStorage();
			Wonderland_Private_Server.ActionCodes.AC62 ac62 = new Wonderland_Private_Server.ActionCodes.AC62();

			TentItem cabA;
			TentItem cabB;
			Assert(p1.Tent.AddFurnitureDirect(39019, 32, 40, 1, 0, 0, out cabA) && cabA != null, "149a Placed cabinet A (39019)");
			Assert(p1.Tent.AddFurnitureDirect(39023, 38, 40, 1, 0, 0, out cabB) && cabB != null && cabB.index != cabA.index, "149a Placed cabinet B (39023) on distinct furnSlot");

			// Put two distinct items in bag
			Assert(p1.Inv.AddItem(32162, 5) == 5, "149b Added 32162 x5 to bag");
			Assert(p1.Inv.AddItem(46004, 3) == 3, "149b Added 46004 x3 to bag");
			byte slotA = 0;
			byte slotB = 0;
			for (byte s = 1; s <= 50; s++)
			{
				if (p1.Inv[s].ItemID == 32162) slotA = s;
				else if (p1.Inv[s].ItemID == 46004) slotB = s;
			}
			Assert(slotA >= 1 && slotB >= 1, "149b Located both items in bag");

			// Deposit 32162 x3 into cabinet A slot 2 via C->S 62,7 (5B payload: invSlot, cabSlot, qty, furnSlot(2))
			DrainOutgoingPackets(p1);
			{
				RecievePacket rpDepA = new RecievePacket(new byte[] { 244, 68, 7, 0, 62, 7, slotA, 2, 3, cabA.index, 0 });
				rpDepA.Unpack8();
				ac62.ProcessPkt(p1, rpDepA);
			}
			List<byte[]> depAPkts = DrainOutgoingPackets(p1);
			Assert(depAPkts.Exists(delegate(byte[] b)
			{
				return b != null && b.Length == 38 && b[4] == 62 && b[5] == 11
					&& BitConverter.ToUInt16(b, 6) == 32162 && b[8] == 3 && b[18] == 2;
			}), "149c Deposit to cabinet A emitted S->C 62,11 (32B client layout, cabSlot at +12)");
			Assert(p1.Inv[slotA].Ammt == 2, "149c Bag 32162 deducted 5 -> 2");

			// Deposit 46004 x2 into cabinet B slot 2 (same cabSlot, different furnSlot)
			DrainOutgoingPackets(p1);
			{
				RecievePacket rpDepB = new RecievePacket(new byte[] { 244, 68, 7, 0, 62, 7, slotB, 2, 2, cabB.index, 0 });
				rpDepB.Unpack8();
				ac62.ProcessPkt(p1, rpDepB);
			}
			List<byte[]> depBPkts = DrainOutgoingPackets(p1);
			Assert(depBPkts.Exists(delegate(byte[] b)
			{
				return b != null && b.Length == 38 && b[4] == 62 && b[5] == 11
					&& BitConverter.ToUInt16(b, 6) == 46004 && b[8] == 2 && b[18] == 2;
			}), "149d Deposit to cabinet B emitted S->C 62,11 (32B client layout)");

			// Verify complete independence between cabA and cabB
			InvItem[] slotsA = p1.Tent.GetCabinetSlots(cabA.index);
			InvItem[] slotsB = p1.Tent.GetCabinetSlots(cabB.index);
			Assert(slotsA[2].ItemID == 32162 && slotsA[2].Ammt == 3, "149d Cabinet A slot 2 holds 32162 x3");
			Assert(slotsB[2].ItemID == 46004 && slotsB[2].Ammt == 2, "149d Cabinet B slot 2 holds 46004 x2 independently");

			// Open/list cabinet A via C->S 62,12 -> S->C 62,7 (1 item * 31B + trailing furnSlot(2))
			DrainOutgoingPackets(p1);
			{
				RecievePacket rpListA = new RecievePacket(new byte[] { 244, 68, 4, 0, 62, 12, cabA.index, 0 });
				rpListA.Unpack8();
				ac62.ProcessPkt(p1, rpListA);
			}
			List<byte[]> listAPkts = DrainOutgoingPackets(p1);
			Assert(listAPkts.Exists(delegate(byte[] b)
			{
				return b != null && b.Length == 39 && b[4] == 62 && b[5] == 7 && b[6] == 2
					&& BitConverter.ToUInt16(b, 7) == 32162 && b[9] == 3
					&& BitConverter.ToUInt16(b, 37) == cabA.index;
			}), "149e C->S 62,12 emitted S->C 62,7 with 31B block + trailing furnSlot");

			// Entering tent (SendCabinetContents) must also emit S->C 62,7 for independent storage room/cabinets
			DrainOutgoingPackets(p1);
			p1.Tent.SendCabinetContents(p1);
			List<byte[]> enterCabPkts = DrainOutgoingPackets(p1);
			Assert(enterCabPkts.Exists(delegate(byte[] b)
			{
				return b != null && b.Length == 39 && b[4] == 62 && b[5] == 7 && b[6] == 2
					&& BitConverter.ToUInt16(b, 7) == 46004 && b[9] == 2
					&& BitConverter.ToUInt16(b, 37) == cabB.index;
			}), "149e-2 SendCabinetContents emitted S->C 62,7 on tent entry for cabinet B (39023)");

			// Move inside cabinet A from slot 2 -> slot 7 via C->S 62,8 -> S->C 62,7 refresh
			DrainOutgoingPackets(p1);
			{
				RecievePacket rpMoveA = new RecievePacket(new byte[] { 244, 68, 7, 0, 62, 8, 2, 7, 3, cabA.index, 0 });
				rpMoveA.Unpack8();
				ac62.ProcessPkt(p1, rpMoveA);
			}
			List<byte[]> moveAPkts = DrainOutgoingPackets(p1);
			Assert(moveAPkts.Exists(delegate(byte[] b)
			{
				return b != null && b.Length == 39 && b[4] == 62 && b[5] == 7 && b[6] == 7
					&& BitConverter.ToUInt16(b, 7) == 32162 && b[9] == 3
					&& BitConverter.ToUInt16(b, 37) == cabA.index;
			}), "149f C->S 62,8 moved cabinet A slot 2 -> 7 and emitted S->C 62,7");
			slotsA = p1.Tent.GetCabinetSlots(cabA.index);
			Assert(slotsA[2].ItemID == 0 && slotsA[7].ItemID == 32162 && slotsA[7].Ammt == 3, "149f Cabinet A slot 2 empty, slot 7 has 32162 x3");

			// Pickup guard: cabinet A with items MUST refuse PickupFurniture
			Assert(p1.Tent.HasCabinetItems(cabA.index), "149g HasCabinetItems(cabA) is true");
			Assert(!p1.Tent.PickupFurniture(p1, cabA.index), "149g PickupFurniture rejected non-empty cabinet A");
			Assert(p1.Tent.GetFurnitureByIndex(cabA.index) != null, "149g Cabinet A remained placed in tent");

			// Withdraw all 32162 x3 from cabinet A slot 7 to bag via C->S 62,9 (5B payload: cabSlot, invSlot, qty, furnSlot(2))
			DrainOutgoingPackets(p1);
			{
				RecievePacket rpWithA = new RecievePacket(new byte[] { 244, 68, 7, 0, 62, 9, 7, 0, 3, cabA.index, 0 });
				rpWithA.Unpack8();
				ac62.ProcessPkt(p1, rpWithA);
			}
			List<byte[]> withAPkts = DrainOutgoingPackets(p1);
			Assert(withAPkts.Exists(delegate(byte[] b)
			{
				return b != null && b.Length == 8 && b[4] == 62 && b[5] == 13 && b[6] == 7 && b[7] == 3;
			}), "149h Withdraw emitted S->C 62,13 (cabSlot=7, qty=3)");
			Assert(!p1.Tent.HasCabinetItems(cabA.index), "149h Cabinet A now empty");
			Assert(p1.Tent.HasCabinetItems(cabB.index), "149h Cabinet B still retains its items");
			int total32162 = 0;
			for (byte s = 1; s <= 50; s++) { if (p1.Inv[s].ItemID == 32162) total32162 += p1.Inv[s].Ammt; }
			Assert(total32162 == 5, "149h Bag restored full 32162 x5 after withdraw");

			// Now that cabinet A is empty, PickupFurniture succeeds
			Assert(p1.Tent.PickupFurniture(p1, cabA.index), "149i PickupFurniture succeeded after emptying cabinet A");
		}
		finally
		{
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.Tent.LoadItems(prevItems);
			p1.Tent.LoadCabinetItems(prevCabs);
			p1.CurMap = prevMap;
			DrainOutgoingPackets(p1);
		}
	}

	public static void T150_Tent_D101_CabinetMariaDbPersistenceAndEquipMeta(Phase4Ctx c)
	{
		Console.WriteLine("[Test 150] D1-01 Tent Cabinet MariaDB Persistence & Equip Metadata (Forge/Socket/Bomb/Sew/Damage)");
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		CharacterDataBase cdb = c.Cdb;
		GameDataBase gdb = c.Gdb;
		PhxItemDat itemDat = c.ItemDat;
		List<TentItem> prevItems = p1.Tent.GetItemsSnapshot();
		Dictionary<byte, Dictionary<byte, InvItem>> prevCabs = p1.Tent.GetCabinetSnapshot();
		try
		{
			// Idempotent table creation
			cdb.EnsureTentStorageTable();
			cdb.EnsureTentStorageTable();

			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.Tent.ClearCabinetStorage();

			TentItem cab;
			Assert(p1.Tent.AddFurnitureDirect(39019, 34, 42, 1, 0, 0, out cab) && cab != null, "150a Placed storage cabinet 39019");

			// Build an equipment item with full metadata (Damage/Forge/SocketID/BombID/SewID)
			InvItem eq = new InvItem();
			PhxItemInfo eqInfo = itemDat.GetItemByID(22156);
			if (eqInfo == null || eqInfo.ItemID == 0) { eqInfo = new PhxItemInfo { ItemID = 22156 }; }
			eq.CopyFrom(eqInfo);
			eq.Ammt = 1;
			eq.Damage = 19;
			eq.Forge = 7;
			eq.SocketID = 34011;
			eq.BombID = 3;
			eq.SewID = 21601;
			Assert(p1.Inv.AddItem(eq, 1, false) == 1, "150b Added equipment 22156 with full metadata to bag slot 1");

			byte actualCabSlot;
			InvItem stored;
			Assert(p1.Tent.DepositToCabinet(p1, cab.index, 1, 5, 1, out actualCabSlot, out stored) && actualCabSlot == 5,
				"150b Deposited equipment into cabinet slot 5");
			Assert(cdb.SaveTent(cid1, p1.Tent), "150c SaveTent persisted chartentstorage");

			DataTable dt = cdb.GetDataTable(
				"SELECT furnSlot, cabSlot, itemID, qty, damage, forge, socketID, bombID, sewID FROM chartentstorage WHERE charID = @cid;",
				new RCLibrary.Core.DbParam("@cid", cid1));
			Assert(dt != null && dt.Rows.Count == 1
				&& Convert.ToInt32(dt.Rows[0]["furnSlot"]) == cab.index
				&& Convert.ToInt32(dt.Rows[0]["cabSlot"]) == 5
				&& Convert.ToInt32(dt.Rows[0]["itemID"]) == 22156
				&& Convert.ToInt32(dt.Rows[0]["damage"]) == 19
				&& Convert.ToInt32(dt.Rows[0]["forge"]) == 7
				&& Convert.ToInt32(dt.Rows[0]["socketID"]) == 34011
				&& Convert.ToInt32(dt.Rows[0]["bombID"]) == 3
				&& Convert.ToInt32(dt.Rows[0]["sewID"]) == 21601,
				"150c chartentstorage row persisted exact equip metadata");

			// Verify GameDataBase.LoadFinalData round-trip
			Player pReload = CreateTestPlayer(cid1, "P1CabReload", itemDat);
			gdb.LoadFinalData(pReload);
			InvItem relEq = pReload.Tent.GetCabinetSlots(cab.index)[5];
			Assert(relEq != null && relEq.ItemID == 22156 && relEq.Ammt == 1
				&& relEq.Damage == 19 && relEq.Forge == 7 && relEq.SocketID == 34011
				&& relEq.BombID == 3 && relEq.SewID == 21601,
				"150d LoadFinalData restored cabinet equip metadata identically");

			// Verify CharacterDataBase.LoadTent round-trip
			Player pReload2 = CreateTestPlayer(cid1, "P1CabReload2", itemDat);
			Assert(cdb.LoadTent(cid1, pReload2.Tent), "150e LoadTent succeeded");
			InvItem relEq2 = pReload2.Tent.GetCabinetSlots(cab.index)[5];
			Assert(relEq2 != null && relEq2.ItemID == 22156 && relEq2.Forge == 7 && relEq2.SocketID == 34011 && relEq2.SewID == 21601,
				"150e LoadTent restored cabinet equip metadata identically");
		}
		finally
		{
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.Tent.LoadItems(prevItems);
			p1.Tent.LoadCabinetItems(prevCabs);
			cdb.SaveTent(cid1, p1.Tent);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T151_Tent_D101_CabinetFullBagAndBoundsGuards(Phase4Ctx c)
	{
		Console.WriteLine("[Test 151] D1-01 Tent Cabinet Full-Bag, Bounds, Non-Storage, 2F & Locked-Item Guards");
		Player p1 = c.P1;
		bool prevEnlarged = p1.Tent.Enlarged;
		List<TentItem> prevItems = p1.Tent.GetItemsSnapshot();
		Dictionary<byte, Dictionary<byte, InvItem>> prevCabs = p1.Tent.GetCabinetSnapshot();
		try
		{
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.Tent.ClearCabinetStorage();
			p1.Tent.Enlarged = false;
			Wonderland_Private_Server.ActionCodes.AC62 ac62 = new Wonderland_Private_Server.ActionCodes.AC62();

			TentItem cab1F;
			TentItem restTub;
			TentItem cab2F;
			Assert(p1.Tent.AddFurnitureDirect(39019, 32, 40, 1, 0, 0, out cab1F) && cab1F != null, "151a Placed 1F cabinet");
			Assert(p1.Tent.AddFurnitureDirect(39022, 36, 40, 1, 0, 0, out restTub) && restTub != null, "151a Placed non-storage rest tub 39022");
			Assert(p1.Tent.AddFurnitureDirect(39019, 32, 40, 1, 0, 1, out cab2F) && cab2F != null, "151a Placed 2F cabinet");

			// Deposit 1 non-stackable item (34163) into 1F cabinet slot 1
			Assert(p1.Inv.AddItem(34163, 1) == 1, "151b Added 34163 to bag");
			byte actualCabSlot;
			InvItem stored;
			Assert(p1.Tent.DepositToCabinet(p1, cab1F.index, 1, 1, 1, out actualCabSlot, out stored), "151b Deposited 34163 to 1F cabinet slot 1");

			// Fill bag 50/50 with non-stackable 34163 -> withdraw via C->S 62,9 MUST NOT deduct cabinet and MUST send AC 20,8
			for (byte s = 1; s <= 50; s++) p1.Inv.AddItem(34163, 1);
			Assert(p1.Inv.unFilledCount == 0, "151c Bag 50/50 full");
			DrainOutgoingPackets(p1);
			{
				RecievePacket rpFull = new RecievePacket(new byte[] { 244, 68, 7, 0, 62, 9, 1, 0, 1, cab1F.index, 0 });
				rpFull.Unpack8();
				ac62.ProcessPkt(p1, rpFull);
			}
			List<byte[]> fullPkts = DrainOutgoingPackets(p1);
			Assert(fullPkts.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 20 && b[5] == 8; }),
				"151c Full-bag withdraw emitted AC 20,8 unlock");
			Assert(p1.Tent.GetCabinetSlots(cab1F.index)[1].ItemID == 34163 && p1.Tent.GetCabinetSlots(cab1F.index)[1].Ammt == 1,
				"151c Full-bag withdraw did NOT deduct cabinet item");

			// Clear bag and test invalid bounds, non-storage furniture, un-enlarged 2F cabinet, locked item, and tent item
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			Assert(p1.Inv.AddItem(32162, 2) == 2, "151d Added 32162 x2 to bag slot 1");

			// Non-storage furniture (39022)
			DrainOutgoingPackets(p1);
			{
				RecievePacket rpNonStor = new RecievePacket(new byte[] { 244, 68, 7, 0, 62, 7, 1, 2, 1, restTub.index, 0 });
				rpNonStor.Unpack8();
				ac62.ProcessPkt(p1, rpNonStor);
			}
			Assert(DrainOutgoingPackets(p1).Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 20 && b[5] == 8; })
				&& p1.Inv[1].Ammt == 2, "151d Non-storage furniture deposit rejected with AC 20,8");

			// Un-enlarged 2F cabinet
			DrainOutgoingPackets(p1);
			{
				RecievePacket rp2F = new RecievePacket(new byte[] { 244, 68, 7, 0, 62, 7, 1, 2, 1, cab2F.index, 0 });
				rp2F.Unpack8();
				ac62.ProcessPkt(p1, rp2F);
			}
			Assert(DrainOutgoingPackets(p1).Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 20 && b[5] == 8; })
				&& p1.Inv[1].Ammt == 2, "151e Un-enlarged 2F cabinet deposit rejected with AC 20,8");

			// Out-of-bounds cabSlot (51) and furnSlot (0)
			DrainOutgoingPackets(p1);
			{
				RecievePacket rpOob = new RecievePacket(new byte[] { 244, 68, 7, 0, 62, 7, 1, 51, 1, cab1F.index, 0 });
				rpOob.Unpack8();
				ac62.ProcessPkt(p1, rpOob);
			}
			Assert(DrainOutgoingPackets(p1).Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 20 && b[5] == 8; })
				&& p1.Inv[1].Ammt == 2, "151f Out-of-bounds cabSlot=51 rejected with AC 20,8");

			// Locked item guard
			p1.Inv[1].isLocked = true;
			DrainOutgoingPackets(p1);
			{
				RecievePacket rpLocked = new RecievePacket(new byte[] { 244, 68, 7, 0, 62, 7, 1, 3, 1, cab1F.index, 0 });
				rpLocked.Unpack8();
				ac62.ProcessPkt(p1, rpLocked);
			}
			Assert(DrainOutgoingPackets(p1).Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 20 && b[5] == 8; })
				&& p1.Inv[1].Ammt == 2 && p1.Tent.GetCabinetSlots(cab1F.index)[3].ItemID == 0,
				"151g Locked item deposit rejected with AC 20,8");
			p1.Inv[1].isLocked = false;
		}
		finally
		{
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.Tent.Enlarged = prevEnlarged;
			p1.Tent.LoadItems(prevItems);
			p1.Tent.LoadCabinetItems(prevCabs);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T186_Tent_ChargeCabinetAndDbPersistence(Phase4Ctx c)
	{
		Console.WriteLine("[Test 186] Blind Spot G: Canister Charge Preservation in Tent Cabinet (AC62) & MariaDB");
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		CharacterDataBase cdb = c.Cdb;
		GameDataBase gdb = c.Gdb;
		PhxItemDat itemDat = c.ItemDat;
		List<TentItem> prevItems = p1.Tent.GetItemsSnapshot();
		Dictionary<byte, Dictionary<byte, InvItem>> prevCabs = p1.Tent.GetCabinetSnapshot();
		try
		{
			// Idempotent chartentstorage.charge migration check
			cdb.EnsureTentStorageTable();
			cdb.EnsureTentStorageTable();

			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.Tent.ClearCabinetStorage();

			TentItem cab;
			Assert(p1.Tent.AddFurnitureDirect(39019, 34, 42, 1, 0, 0, out cab) && cab != null, "186a Placed storage cabinet 39019");

			// Slot 1: opened HP canister (34281) with Charge=4321; Slot 2: full canister (Charge=0, Ammt=2)
			PhxItemInfo canInfo = itemDat.GetItemByID(34281);
			if (canInfo == null || canInfo.ItemID == 0) { canInfo = new PhxItemInfo { ItemID = 34281 }; }

			InvItem opened = new InvItem();
			opened.CopyFrom(canInfo);
			opened.Ammt = 1;
			opened.Charge = 4321;
			Assert(p1.Inv.AddItem(opened, 1, false) == 1 && p1.Inv[1].Charge == 4321, "186b Placed opened 34281 (Charge=4321) in bag slot 1");

			InvItem full = new InvItem();
			full.CopyFrom(canInfo);
			full.Ammt = 2;
			full.Charge = 0;
			Assert(p1.Inv.AddItem(full, 2, false) == 2 && p1.Inv[2].Charge == 0, "186b Placed full 34281 (Charge=0, Ammt=2) in bag slot 2");

			Wonderland_Private_Server.ActionCodes.AC62 ac62 = new Wonderland_Private_Server.ActionCodes.AC62();
			p1.CurMap = p1.Tent;

			// Deposit opened canister -> cabinet slot 1 via AC 62,7
			DrainOutgoingPackets(p1);
			{
				RecievePacket rpDep1 = new RecievePacket(new byte[] { 244, 68, 7, 0, 62, 7, 1, 1, 1, cab.index, 0 });
				rpDep1.Unpack8();
				ac62.ProcessPkt(p1, rpDep1);
			}
			InvItem[] cabSlots = p1.Tent.GetCabinetSlots(cab.index);
			Assert(cabSlots[1].ItemID == 34281 && cabSlots[1].Ammt == 1 && cabSlots[1].Charge == 4321,
				"186c AC62 deposit preserved Charge=4321 in cabinet slot 1");

			// Attempt to deposit full canister ONTO cabinet slot 1 (opened) -> MUST reject merge
			DrainOutgoingPackets(p1);
			{
				RecievePacket rpMergeReject = new RecievePacket(new byte[] { 244, 68, 7, 0, 62, 7, 2, 1, 2, cab.index, 0 });
				rpMergeReject.Unpack8();
				ac62.ProcessPkt(p1, rpMergeReject);
			}
			cabSlots = p1.Tent.GetCabinetSlots(cab.index);
			Assert(cabSlots[1].Ammt == 1 && cabSlots[1].Charge == 4321 && p1.Inv[2].Ammt == 2,
				"186d Full canister refused to merge into opened canister in cabinet slot 1");

			// Deposit full canister into cabinet slot 2 -> succeeds cleanly
			{
				RecievePacket rpDep2 = new RecievePacket(new byte[] { 244, 68, 7, 0, 62, 7, 2, 2, 2, cab.index, 0 });
				rpDep2.Unpack8();
				ac62.ProcessPkt(p1, rpDep2);
			}
			cabSlots = p1.Tent.GetCabinetSlots(cab.index);
			Assert(cabSlots[2].ItemID == 34281 && cabSlots[2].Ammt == 2 && cabSlots[2].Charge == 0,
				"186e Full canister stored separately in cabinet slot 2");

			// Move cabinet slot 2 (full) onto cabinet slot 1 (opened) via AC 62,8 -> MUST swap, NOT merge
			{
				RecievePacket rpMove = new RecievePacket(new byte[] { 244, 68, 7, 0, 62, 8, 2, 1, 2, cab.index, 0 });
				rpMove.Unpack8();
				ac62.ProcessPkt(p1, rpMove);
			}
			cabSlots = p1.Tent.GetCabinetSlots(cab.index);
			Assert(cabSlots[1].ItemID == 34281 && cabSlots[1].Ammt == 2 && cabSlots[1].Charge == 0
				&& cabSlots[2].ItemID == 34281 && cabSlots[2].Ammt == 1 && cabSlots[2].Charge == 4321,
				"186f AC62 cabinet move swapped full & opened canisters without merging");

			// Persist to MariaDB chartentstorage and reload via LoadFinalData
			Assert(cdb.SaveTent(cid1, p1.Tent), "186g SaveTent persisted chartentstorage with charge");
			DataTable dt = cdb.GetDataTable(
				"SELECT cabSlot, qty, charge FROM chartentstorage WHERE charID = @cid ORDER BY cabSlot ASC;",
				new RCLibrary.Core.DbParam("@cid", cid1));
			Assert(dt != null && dt.Rows.Count == 2
				&& Convert.ToInt32(dt.Rows[0]["cabSlot"]) == 1 && Convert.ToInt32(dt.Rows[0]["charge"]) == 0
				&& Convert.ToInt32(dt.Rows[1]["cabSlot"]) == 2 && Convert.ToInt32(dt.Rows[1]["charge"]) == 4321,
				"186g chartentstorage persisted exact charge values (0 and 4321)");

			Player pReload = CreateTestPlayer(cid1, "P1CabChgRel", itemDat);
			gdb.LoadFinalData(pReload);
			InvItem[] relSlots = pReload.Tent.GetCabinetSlots(cab.index);
			Assert(relSlots != null
				&& relSlots[1].ItemID == 34281 && relSlots[1].Ammt == 2 && relSlots[1].Charge == 0
				&& relSlots[2].ItemID == 34281 && relSlots[2].Ammt == 1 && relSlots[2].Charge == 4321,
				"186h GameDataBase.LoadFinalData restored cabinet Charge=4321 and Charge=0");

			// Withdraw opened canister to bag when bag already has full canister at slot 1 -> must NOT merge
			InvItem bagFull = new InvItem();
			bagFull.CopyFrom(canInfo);
			bagFull.Ammt = 3;
			bagFull.Charge = 0;
			p1.Inv.AddItem(bagFull, 1, false);
			byte dstBagSlot;
			InvItem withdrawn;
			Assert(!p1.Tent.WithdrawFromCabinet(p1, cab.index, 2, 1, 1, out dstBagSlot, out withdrawn),
				"186i Withdraw opened canister directly onto full bag slot 1 rejected");
			Assert(p1.Tent.WithdrawFromCabinet(p1, cab.index, 2, 0, 1, out dstBagSlot, out withdrawn) && dstBagSlot != 1,
				"186i Withdraw opened canister auto-placed into separate bag slot " + dstBagSlot);
			Assert(p1.Inv[1].Ammt == 3 && p1.Inv[1].Charge == 0
				&& p1.Inv[dstBagSlot].ItemID == 34281 && p1.Inv[dstBagSlot].Ammt == 1 && p1.Inv[dstBagSlot].Charge == 4321,
				"186j Bag kept full (Ammt=3, Charge=0) and opened (Ammt=1, Charge=4321) canisters separate");
		}
		finally
		{
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.Tent.LoadItems(prevItems);
			p1.Tent.LoadCabinetItems(prevCabs);
			p1.CurMap = c.Map;
			DrainOutgoingPackets(p1);
		}
	}

	public static void T195_Tent_WardrobeAndSpecializedCabinets(Phase4Ctx c)
	{
		Console.WriteLine("[Test 195] Tent Wardrobe (AC 62,41/42), Specialized Cabinets (AC 62,52<->57), Storage Room 39030 & Persistence");
		Player p1 = c.P1;
		Player p2 = c.P2;
		uint cid1 = c.Cid1;
		CharacterDataBase cdb = c.Cdb;
		GameDataBase gdb = c.Gdb;
		PhxItemDat itemDat = c.ItemDat;
		List<TentItem> prevItems = p1.Tent.GetItemsSnapshot();
		Dictionary<byte, Dictionary<byte, InvItem>> prevCabs = p1.Tent.GetCabinetSnapshot();
		IMap prevMap = p1.CurMap;
		try
		{
			cdb.EnsureTentStorageTable();
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.Tent.ClearCabinetStorage();
			p1.CurMap = p1.Tent;
			Wonderland_Private_Server.ActionCodes.AC62 ac62 = new Wonderland_Private_Server.ActionCodes.AC62();

			// Place 39018 小櫥櫃 (5 slots), 39132 材料櫃 (specType=2), 39054 書櫃 (specType=4, 25 slots), 39030 儲藏室
			TentItem smallWardrobe;
			TentItem matCab;
			TentItem bookCab;
			TentItem storRoom;
			Assert(p1.Tent.AddFurnitureDirect(39018, 32, 40, 1, 0, 0, out smallWardrobe) && smallWardrobe != null, "195a Placed 39018 小櫥櫃");
			Assert(p1.Tent.AddFurnitureDirect(39132, 34, 40, 1, 0, 0, out matCab) && matCab != null, "195a Placed 39132 材料櫃");
			Assert(p1.Tent.AddFurnitureDirect(39054, 36, 40, 1, 0, 0, out bookCab) && bookCab != null, "195a Placed 39054 書櫃");
			Assert(p1.Tent.AddFurnitureDirect(39030, 38, 40, 1, 0, 0, out storRoom) && storRoom != null, "195a Placed 39030 儲藏室");

			// 1) 39018 小櫥櫃: C->S AC 62,41 deposit equipment with full metadata into subSlot 2
			InvItem eq = new InvItem();
			PhxItemInfo eqInfo = itemDat.GetItemByID(22156);
			if (eqInfo == null || eqInfo.ItemID == 0) { eqInfo = new PhxItemInfo { ItemID = 22156 }; }
			eq.CopyFrom(eqInfo);
			eq.Ammt = 1;
			eq.Damage = 11;
			eq.Forge = 6;
			eq.SocketID = 34011;
			eq.BombID = 2;
			eq.SewID = 21601;
			Assert(p1.Inv.AddItem(eq, 4, false) == 1, "195b Added equip 22156 to bag slot 4");

			// Out-of-bounds subSlot 6 for 39018 (max 5) must be rejected
			DrainOutgoingPackets(p1);
			{
				RecievePacket rpBad = new RecievePacket(new byte[] { 244, 68, 6, 0, 62, 41, smallWardrobe.index, 0, 4, 6 });
				rpBad.Unpack8();
				ac62.ProcessPkt(p1, rpBad);
			}
			Assert(p1.Inv[4].ItemID == 22156, "195b 39018 rejected out-of-bounds subSlot 6");

			// Valid deposit to subSlot 2 via C->S 62, 41
			DrainOutgoingPackets(p1);
			{
				RecievePacket rpDepW = new RecievePacket(new byte[] { 244, 68, 6, 0, 62, 41, smallWardrobe.index, 0, 4, 2 });
				rpDepW.Unpack8();
				ac62.ProcessPkt(p1, rpDepW);
			}
			List<byte[]> depWPkts = DrainOutgoingPackets(p1);
			byte assignedGlobalIdx = 0;
			Assert(depWPkts.Exists(delegate(byte[] b)
			{
				if (b != null && b.Length == 60 && b[4] == 62 && b[5] == 41
					&& BitConverter.ToUInt16(b, 6) == smallWardrobe.index
					&& b[8] == 2 && b[9] >= 1 && b[9] <= 50
					&& BitConverter.ToUInt16(b, 11) == 22156 && b[13] == 1 && b[14] == 11
					&& BitConverter.ToUInt16(b, 36) == 34011 && b[46] == 6 && b[47] == 2
					&& BitConverter.ToUInt16(b, 48) == 21601)
				{
					assignedGlobalIdx = b[9];
					return true;
				}
				return false;
			}), "195c C->S 62,41 emitted S->C 62,41 (56B payload with exact 50B raw item metadata)");
			Assert(p1.Inv[4].ItemID == 0, "195c Bag slot 4 cleared after wardrobe deposit");
			Assert(p1.Tent.HasCabinetItems(smallWardrobe.index), "195c Pickup guard sees wardrobe item");

			// 2) Specialized cabinets: C->S AC 62, 52 (sub2=3 Material Cabinet slot 3; sub2=7 Bookcase slot 25)
			InvItem matItem = new InvItem();
			PhxItemInfo matInfo = itemDat.GetItemByID(45007);
			if (matInfo == null || matInfo.ItemID == 0) { matInfo = new PhxItemInfo { ItemID = 45007 }; }
			matItem.CopyFrom(matInfo);
			matItem.Ammt = 12;
			Assert(p1.Inv.AddItem(matItem, 10, false) == 12, "195d Added 45007 x12 to bag slot 10");
			InvItem bookItem = new InvItem();
			PhxItemInfo bookInfo = itemDat.GetItemByID(46004);
			if (bookInfo == null || bookInfo.ItemID == 0) { bookInfo = new PhxItemInfo { ItemID = 46004 }; }
			bookItem.CopyFrom(bookInfo);
			bookItem.Ammt = 3;
			Assert(p1.Inv.AddItem(bookItem, 11, false) == 3, "195d Added 46004 x3 to bag slot 11");
			DrainOutgoingPackets(p1);
			{
				// Exact live wire format: 62, 52, 3, furnSlot, cabSlot=3, invSlot=10
				RecievePacket rpDepMat = new RecievePacket(new byte[] { 244, 68, 6, 0, 62, 52, 3, matCab.index, 3, 10 });
				rpDepMat.Unpack8();
				ac62.ProcessPkt(p1, rpDepMat);
			}
			List<byte[]> depMatPkts = DrainOutgoingPackets(p1);
			Assert(depMatPkts.Exists(delegate(byte[] b)
			{
				return b != null && b.Length == 11 && b[4] == 62 && b[5] == 57
					&& b[6] == 3 && b[7] == 3 && BitConverter.ToUInt16(b, 8) == 45007 && b[10] == 12;
			}), "195d C->S 62,52 sub2=3 emitted S->C 62,57 (sub2=3, slot=3, item=45007, qty=12)");
			Assert(p1.Inv[10].ItemID == 0, "195d Bag slot 10 cleared after material cabinet deposit");

			// Bookcase (sub2=7, max 25 slots -> test slot 25)
			DrainOutgoingPackets(p1);
			{
				RecievePacket rpDepBook = new RecievePacket(new byte[] { 244, 68, 6, 0, 62, 52, 7, bookCab.index, 25, 11 });
				rpDepBook.Unpack8();
				ac62.ProcessPkt(p1, rpDepBook);
			}
			List<byte[]> depBookPkts = DrainOutgoingPackets(p1);
			Assert(depBookPkts.Exists(delegate(byte[] b)
			{
				return b != null && b.Length == 11 && b[4] == 62 && b[5] == 57
					&& b[6] == 7 && b[7] == 25 && BitConverter.ToUInt16(b, 8) == 46004 && b[10] == 3;
			}), "195e C->S 62,52 sub2=7 (Bookcase slot 25) emitted S->C 62,57");

			// 3) 39030 儲藏室 open via C->S 62, 12 must emit BOTH S->C 62,7 AND S->C 62,50
			DrainOutgoingPackets(p1);
			{
				RecievePacket rpOpen39030 = new RecievePacket(new byte[] { 244, 68, 4, 0, 62, 12, storRoom.index, 0 });
				rpOpen39030.Unpack8();
				ac62.ProcessPkt(p1, rpOpen39030);
			}
			List<byte[]> open39030Pkts = DrainOutgoingPackets(p1);
			Assert(open39030Pkts.Exists(delegate(byte[] b) { return b != null && b.Length >= 8 && b[4] == 62 && b[5] == 7; })
				&& open39030Pkts.Exists(delegate(byte[] b) { return b != null && b.Length == 6 && b[4] == 62 && b[5] == 50; }),
				"195f 39030 儲藏室 C->S 62,12 emitted S->C 62,7 list + S->C 62,50 open window");

			// 4) MariaDB SaveTent -> GameDataBase.LoadFinalData & CharacterDataBase.LoadTent round-trip
			Assert(cdb.SaveTent(cid1, p1.Tent), "195g SaveTent persisted wardrobe + specialized cabinets (virtual furnSlot 202/204)");
			Player pRel1 = CreateTestPlayer(cid1, "P1SpecCabRel1", itemDat);
			gdb.LoadFinalData(pRel1);
			Assert(pRel1.Tent.GetCabinetSlots(smallWardrobe.index)[2].ItemID == 22156
				&& pRel1.Tent.GetCabinetSlots(smallWardrobe.index)[2].Forge == 6
				&& pRel1.Tent.GetSpecialCabinetSlots(2)[3].ItemID == 45007
				&& pRel1.Tent.GetSpecialCabinetSlots(2)[3].Ammt == 12
				&& pRel1.Tent.GetSpecialCabinetSlots(4)[25].ItemID == 46004
				&& pRel1.Tent.GetSpecialCabinetSlots(4)[25].Ammt == 3,
				"195g LoadFinalData restored wardrobe + specialized cabinets");

			Player pRel2 = CreateTestPlayer(cid1, "P1SpecCabRel2", itemDat);
			Assert(cdb.LoadTent(cid1, pRel2.Tent), "195h LoadTent succeeded");
			Assert(pRel2.Tent.GetSpecialCabinetSlots(2)[3].ItemID == 45007
				&& pRel2.Tent.GetSpecialCabinetSlots(4)[25].ItemID == 46004,
				"195h CharacterDataBase.LoadTent restored specialized cabinets");

			// 5) Tent-entry sync: owner receives S->C 62,41 + S->C 62,57; visitor receives neither
			DrainOutgoingPackets(pRel1);
			DrainOutgoingPackets(p2);
			pRel1.Tent.SendCabinetContents(pRel1);
			pRel1.Tent.SendCabinetContents(p2);
			List<byte[]> ownerSyncPkts = DrainOutgoingPackets(pRel1);
			List<byte[]> visitorSyncPkts = DrainOutgoingPackets(p2);
			Assert(ownerSyncPkts.Exists(delegate(byte[] b) { return b != null && b.Length == 60 && b[4] == 62 && b[5] == 41 && BitConverter.ToUInt16(b, 11) == 22156; })
				&& ownerSyncPkts.Exists(delegate(byte[] b) { return b != null && b.Length == 11 && b[4] == 62 && b[5] == 57 && b[6] == 3 && b[7] == 3 && BitConverter.ToUInt16(b, 8) == 45007; })
				&& ownerSyncPkts.Exists(delegate(byte[] b) { return b != null && b.Length == 11 && b[4] == 62 && b[5] == 57 && b[6] == 7 && b[7] == 25 && BitConverter.ToUInt16(b, 8) == 46004; }),
				"195i Owner SendCabinetContents emitted S->C 62,41 + S->C 62,57 sync packets");
			Assert(visitorSyncPkts.Count == 0, "195i Non-owner visitor did not receive private cabinet sync packets");

			// 6) Withdraw via C->S 62,42 (wardrobe) and C->S 62,52 sub2=4 (material cabinet)
			DrainOutgoingPackets(p1);
			{
				RecievePacket rpWithW = new RecievePacket(new byte[] { 244, 68, 5, 0, 62, 42, smallWardrobe.index, 0, 2 });
				rpWithW.Unpack8();
				ac62.ProcessPkt(p1, rpWithW);
			}
			List<byte[]> withWPkts = DrainOutgoingPackets(p1);
			Assert(withWPkts.Exists(delegate(byte[] b)
			{
				return b != null && b.Length == 10 && b[4] == 62 && b[5] == 42
					&& BitConverter.ToUInt16(b, 6) == smallWardrobe.index && b[8] == 2 && b[9] == assignedGlobalIdx;
			}), "195j C->S 62,42 emitted S->C 62,42 with matching globalIdx");
			Assert(!p1.Tent.HasCabinetItems(smallWardrobe.index), "195j Wardrobe empty after withdraw");
			bool foundRestoredEq = false;
			for (byte s = 1; s <= 50; s++)
			{
				InvItem it = p1.Inv[s];
				if (it != null && it.ItemID == 22156 && it.Forge == 6 && it.SocketID == 34011 && it.BombID == 2 && it.SewID == 21601 && it.Damage == 11)
				{
					foundRestoredEq = true;
					break;
				}
			}
			Assert(foundRestoredEq, "195j Withdrawn equipment kept full Forge/Socket/Bomb/Sew/Damage metadata");

			DrainOutgoingPackets(p1);
			{
				RecievePacket rpWithMat = new RecievePacket(new byte[] { 244, 68, 5, 0, 62, 52, 4, matCab.index, 3 });
				rpWithMat.Unpack8();
				ac62.ProcessPkt(p1, rpWithMat);
			}
			List<byte[]> withMatPkts = DrainOutgoingPackets(p1);
			Assert(withMatPkts.Exists(delegate(byte[] b)
			{
				return b != null && b.Length == 8 && b[4] == 62 && b[5] == 57 && b[6] == 4 && b[7] == 3;
			}), "195k C->S 62,52 sub2=4 emitted S->C 62,57 withdraw ACK");
			Assert(p1.Tent.GetSpecialCabinetSlots(2)[3].ItemID == 0, "195k Material cabinet slot 3 cleared");
			int total45007 = 0;
			for (byte s = 1; s <= 50; s++) { if (p1.Inv[s].ItemID == 45007) total45007 += p1.Inv[s].Ammt; }
			Assert(total45007 == 12, "195k Bag restored 45007 x12 after specialized cabinet withdraw");
		}
		finally
		{
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.Tent.LoadItems(prevItems);
			p1.Tent.LoadCabinetItems(prevCabs);
			cdb.SaveTent(cid1, p1.Tent);
			p1.CurMap = prevMap;
			DrainOutgoingPackets(p1);
		}
	}

	public static void T196_Tent_GarageAndDisplayPlatform(Phase4Ctx c)
	{
		Console.WriteLine("[Test 196] Tent Garage (39069) & Display Platform (39001) (AC 62,47/48/49/51/54/55), Active Vehicle Guard & Persistence");
		Player p1 = c.P1;
		Player p2 = c.P2;
		uint cid1 = c.Cid1;
		CharacterDataBase cdb = c.Cdb;
		GameDataBase gdb = c.Gdb;
		PhxItemDat itemDat = c.ItemDat;
		List<TentItem> prevItems = p1.Tent.GetItemsSnapshot();
		Dictionary<byte, Dictionary<byte, InvItem>> prevCabs = p1.Tent.GetCabinetSnapshot();
		string prevDisp = p1.Tent.SerializeDisplayPlatforms();
		string prevPets = p1.Tent.SerializePetFurniture();
		string prevBgm = p1.Tent.SerializeBgm();
		IMap prevMap1 = p1.CurMap;
		IMap prevMap2 = p2.CurMap;
		Func<ushort, ushort> prevResolveVeh = Player.ResolveVehicleIdFunc;
		GenericMap gm12000 = new GenericMap(12000);
		try
		{
			cdb.EnsureTentStorageTable();
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.DismountVehicle(false);
			p1.Tent.ClearCabinetStorage();
			p1.Tent.DeserializeDisplayPlatforms("");
			p1.Tent.DeserializeBgm("");

			gm12000.Warp_In(TeleportType.Login, p1, new Game.Maps.WarpData { DstMap = 12000, DstX_Axis = 1200, DstY_Axis = 1200 }, 0);
			gm12000.Warp_In(TeleportType.Login, p2, new Game.Maps.WarpData { DstMap = 12000, DstX_Axis = 1220, DstY_Axis = 1200 }, 0);
			p1.Tent.Open();
			gm12000.onEnterTent(cid1, p1);
			gm12000.onEnterTent(cid1, p2);
			Assert(p1.CurMap == p1.Tent && p2.CurMap == p1.Tent, "196a Owner and visitor entered tent");

			Wonderland_Private_Server.ActionCodes.AC62 ac62 = new Wonderland_Private_Server.ActionCodes.AC62();

			TentItem garage;
			TentItem display;
			Assert(p1.Tent.AddFurnitureDirect(39069, 32, 42, 1, 0, 0, out garage) && garage != null, "196a Placed garage 39069");
			Assert(p1.Tent.AddFurnitureDirect(39001, 36, 42, 1, 0, 0, out display) && display != null, "196a Placed display platform 39001");

			// 1) Open Garage UI: C->S 62, 51 -> S->C "bbb", 62, 51, 2
			DrainOutgoingPackets(p1);
			{
				RecievePacket rpOpen = new RecievePacket(new byte[] { 244, 68, 4, 0, 62, 51, garage.index, 0 });
				rpOpen.Unpack8();
				ac62.ProcessPkt(p1, rpOpen);
			}
			List<byte[]> openGaragePkts = DrainOutgoingPackets(p1);
			Assert(openGaragePkts.Exists(delegate(byte[] b)
			{
				return b != null && b.Length == 7 && b[4] == 62 && b[5] == 51 && b[6] == 2;
			}), "196b C->S 62,51 emitted S->C 62,51,2 unlocking all 4 garage slots");

			// 2) Active-vehicle guard using capsule ID resolved via Player.ResolveVehicleIdFunc
			Player.ResolveVehicleIdFunc = delegate(ushort itemId)
			{
				if (itemId == 48025) return (ushort)48007;
				return itemId;
			};
			InvItem vehItem = new InvItem();
			PhxItemInfo vehInfo = itemDat.GetItemByID(48025);
			if (vehInfo == null || vehInfo.ItemID == 0) { vehInfo = new PhxItemInfo { ItemID = 48025 }; }
			vehItem.CopyFrom(vehInfo);
			vehItem.Ammt = 1;
			vehItem.Damage = 9;
			vehItem.Forge = 3;
			vehItem.SocketID = 34012;
			vehItem.BombID = 1;
			vehItem.SewID = 48007;
			Assert(p1.Inv.AddItem(vehItem, 5, false) == 1, "196c Added vehicle capsule 48025 to bag slot 5");
			Assert(p1.MountVehicle(48007, false, 5) && p1.ActiveVehicleId == 48007, "196c Mounted resolved vehicle 48007 from capsule slot 5");

			DrainOutgoingPackets(p1);
			{
				RecievePacket rpDepMounted = new RecievePacket(new byte[] { 244, 68, 6, 0, 62, 47, garage.index, 0, 5, 1 });
				rpDepMounted.Unpack8();
				ac62.ProcessPkt(p1, rpDepMounted);
			}
			List<byte[]> depMountedPkts = DrainOutgoingPackets(p1);
			Assert(p1.Inv[5].ItemID == 48025 && !p1.Tent.HasCabinetItems(garage.index)
				&& depMountedPkts.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 20 && b[5] == 8; }),
				"196c C->S 62,47 rejected depositing currently mounted vehicle capsule via ResolveVehicleIdFunc");

			p1.DismountVehicle(false);

			// 3) Deposit vehicle into garage (subSlot=0 auto-assigns slot 1)
			DrainOutgoingPackets(p1);
			{
				RecievePacket rpDep = new RecievePacket(new byte[] { 244, 68, 6, 0, 62, 47, garage.index, 0, 5, 0 });
				rpDep.Unpack8();
				ac62.ProcessPkt(p1, rpDep);
			}
			List<byte[]> depPkts = DrainOutgoingPackets(p1);
			Assert(depPkts.Exists(delegate(byte[] b)
			{
				return b != null && b.Length == 60 && b[4] == 62 && b[5] == 47
					&& BitConverter.ToUInt16(b, 6) == garage.index && b[8] == 1 && b[9] == 1
					&& BitConverter.ToUInt16(b, 11) == 48025 && b[13] == 1 && b[14] == 9
					&& BitConverter.ToUInt16(b, 36) == 34012 && b[46] == 3 && b[47] == 1
					&& BitConverter.ToUInt16(b, 48) == 48007;
			}), "196d C->S 62,47 emitted S->C 62,47 (60B wire with globalIdx=1 and 50B raw item)");
			Assert(p1.Inv[5].ItemID == 0 && p1.Tent.HasCabinetItems(garage.index), "196d Bag slot 5 cleared and garage pickup guard active");

			// Pickup guard blocks picking up non-empty garage via AC 62, 2
			DrainOutgoingPackets(p1);
			{
				RecievePacket rpPick = new RecievePacket(new byte[] { 244, 68, 4, 0, 62, 2, garage.index, 0 });
				rpPick.Unpack8();
				ac62.ProcessPkt(p1, rpPick);
			}
			Assert(p1.Tent.GetFurnitureByIndex(garage.index) != null, "196d Pickup of non-empty garage blocked");

			// 4) Open Display Platform UI: C->S 62, 55 -> S->C 62, 47 sync + S->C 62, 54, 1
			DrainOutgoingPackets(p1);
			{
				RecievePacket rpOpenDisp = new RecievePacket(new byte[] { 244, 68, 4, 0, 62, 55, display.index, 0 });
				rpOpenDisp.Unpack8();
				ac62.ProcessPkt(p1, rpOpenDisp);
			}
			List<byte[]> openDispPkts = DrainOutgoingPackets(p1);
			Assert(openDispPkts.Exists(delegate(byte[] b) { return b != null && b.Length == 60 && b[4] == 62 && b[5] == 47 && b[8] == 1; })
				&& openDispPkts.Exists(delegate(byte[] b) { return b != null && b.Length == 7 && b[4] == 62 && b[5] == 54 && b[6] == 1; }),
				"196e C->S 62,55 synced garage slot and emitted S->C 62,54,1");

			// 5) Set Display Platform vehicle (6B payload): broadcast S->C 62, 55 to owner and visitor
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);
			{
				RecievePacket rpSetDisp = new RecievePacket(new byte[] {
					244, 68, 8, 0, 62, 49,
					display.index, 0,
					1, 0, 0, 0
				});
				rpSetDisp.Unpack8();
				ac62.ProcessPkt(p1, rpSetDisp);
			}
			List<byte[]> dispOwnerPkts = DrainOutgoingPackets(p1);
			List<byte[]> dispVisitorPkts = DrainOutgoingPackets(p2);
			Predicate<byte[]> isSetDisplay55 = delegate(byte[] b)
			{
				return b != null && b.Length == 18 && b[4] == 62 && b[5] == 55
					&& BitConverter.ToUInt32(b, 6) == cid1
					&& BitConverter.ToUInt32(b, 10) == 1u
					&& BitConverter.ToUInt16(b, 14) == display.index
					&& BitConverter.ToUInt16(b, 16) == 48025;
			};
			Assert(dispOwnerPkts.Exists(isSetDisplay55) && dispVisitorPkts.Exists(isSetDisplay55),
				"196f C->S 62,49 (6B) broadcast S->C 62,55 to both owner and visitor");
			Assert(p1.Tent.GetDisplayPlatformGarageSlot(display.index) == 1, "196f Display platform mapped to garageSlot 1");

			// 6) MariaDB SaveTent -> GameDataBase.LoadFinalData & CharacterDataBase.LoadTent round-trip
			Assert(cdb.SaveTent(cid1, p1.Tent), "196g SaveTent persisted garage and tent_display");
			Player pRel1 = CreateTestPlayer(cid1, "P1GarageRel1", itemDat);
			gdb.LoadFinalData(pRel1);
			Assert(pRel1.Tent.GetCabinetSlots(garage.index)[1].ItemID == 48025
				&& pRel1.Tent.GetDisplayPlatformGarageSlot(display.index) == 1,
				"196g LoadFinalData restored garage vehicle and tent_display");

			Player pRel2 = CreateTestPlayer(cid1, "P1GarageRel2", itemDat);
			Assert(cdb.LoadTent(cid1, pRel2.Tent), "196g LoadTent succeeded");
			Assert(pRel2.Tent.GetCabinetSlots(garage.index)[1].ItemID == 48025
				&& pRel2.Tent.GetDisplayPlatformGarageSlot(display.index) == 1,
				"196g CharacterDataBase.LoadTent restored garage vehicle and tent_display");

			// 7) SendMapInfo sync: owner receives 62,47 + 62,55; visitor receives 62,55 ONLY (no 62,47)
			MethodInfo sendMapInfo = typeof(Tent).GetMethod("SendMapInfo", BindingFlags.Instance | BindingFlags.NonPublic);
			Assert(sendMapInfo != null, "196h Resolved Tent.SendMapInfo");
			DrainOutgoingPackets(pRel1);
			DrainOutgoingPackets(p2);
			sendMapInfo.Invoke(pRel1.Tent, new object[] { pRel1, false });
			sendMapInfo.Invoke(pRel1.Tent, new object[] { p2, false });
			List<byte[]> smiOwner = DrainOutgoingPackets(pRel1);
			List<byte[]> smiVisitor = DrainOutgoingPackets(p2);
			Assert(smiOwner.Exists(delegate(byte[] b) { return b != null && b.Length == 60 && b[4] == 62 && b[5] == 47 && BitConverter.ToUInt16(b, 11) == 48025; })
				&& smiOwner.Exists(isSetDisplay55),
				"196h Owner SendMapInfo received S->C 62,47 + S->C 62,55");
			Assert(!smiVisitor.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 62 && b[5] == 47; })
				&& smiVisitor.Exists(isSetDisplay55),
				"196h Visitor SendMapInfo received S->C 62,55 without private S->C 62,47");

			// 8) 10B auto-cancel C->S 62, 49 clears display platform, then re-set and test withdraw auto-clear
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);
			{
				RecievePacket rpCancel10 = new RecievePacket(new byte[] {
					244, 68, 12, 0, 62, 49,
					1, 0,
					0, 0, 0, 0,
					0, 0, 0, 0
				});
				rpCancel10.Unpack8();
				ac62.ProcessPkt(p1, rpCancel10);
			}
			List<byte[]> cancel10Owner = DrainOutgoingPackets(p1);
			Predicate<byte[]> isClearDisplay55 = delegate(byte[] b)
			{
				return b != null && b.Length == 18 && b[4] == 62 && b[5] == 55
					&& BitConverter.ToUInt32(b, 6) == cid1
					&& BitConverter.ToUInt32(b, 10) == 0u
					&& BitConverter.ToUInt16(b, 14) == display.index
					&& BitConverter.ToUInt16(b, 16) == 0;
			};
			Assert(cancel10Owner.Exists(isClearDisplay55) && p1.Tent.GetDisplayPlatformGarageSlot(display.index) == 0,
				"196i C->S 62,49 (10B auto-cancel) cleared display platform and broadcast S->C 62,55");

			// Re-set display and withdraw from garage -> must broadcast clear 62,55 + emit 62,48 + restore vehicle
			ushort outVehId;
			Assert(p1.Tent.SetDisplayPlatform(display.index, 1, out outVehId) && outVehId == 48025, "196j Re-linked display to garageSlot 1");
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);
			{
				RecievePacket rpWith = new RecievePacket(new byte[] { 244, 68, 5, 0, 62, 48, garage.index, 0, 1 });
				rpWith.Unpack8();
				ac62.ProcessPkt(p1, rpWith);
			}
			List<byte[]> withOwner = DrainOutgoingPackets(p1);
			List<byte[]> withVisitor = DrainOutgoingPackets(p2);
			Assert(withOwner.Exists(delegate(byte[] b)
			{
				return b != null && b.Length == 10 && b[4] == 62 && b[5] == 48
					&& BitConverter.ToUInt16(b, 6) == garage.index && b[8] == 1 && b[9] == 1;
			}), "196j C->S 62,48 emitted S->C 62,48 with globalIdx=1");
			Assert(withOwner.Exists(isClearDisplay55) && withVisitor.Exists(isClearDisplay55),
				"196j Withdrawing displayed vehicle broadcast S->C 62,55 clear to all occupants");
			Assert(!p1.Tent.HasCabinetItems(garage.index) && p1.Tent.GetDisplayPlatformGarageSlot(display.index) == 0,
				"196j Garage and display state cleared after withdraw");
			bool foundVeh = false;
			for (byte s = 1; s <= 50; s++)
			{
				if (p1.Inv[s].ItemID == 48025 && p1.Inv[s].Damage == 9 && p1.Inv[s].Forge == 3
					&& p1.Inv[s].SocketID == 34012 && p1.Inv[s].BombID == 1 && p1.Inv[s].SewID == 48007)
				{
					foundVeh = true;
					break;
				}
			}
			Assert(foundVeh, "196j Withdrawn vehicle preserved full metadata in bag");
		}
		finally
		{
			Player.ResolveVehicleIdFunc = prevResolveVeh;
			p1.DismountVehicle(false);
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.Tent.LoadItems(prevItems);
			p1.Tent.LoadCabinetItems(prevCabs);
			p1.Tent.DeserializeDisplayPlatforms(prevDisp);
			p1.Tent.DeserializePetFurniture(prevPets);
			p1.Tent.DeserializeBgm(prevBgm);
			cdb.SaveTent(cid1, p1.Tent);
			p1.Tent.Close();
			gm12000.RemovePlayer(p1);
			gm12000.RemovePlayer(p2);
			p1.CurMap = prevMap1;
			p2.CurMap = prevMap2;
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);
		}
	}

	public static void T197_Tent_PetFurnitureAC62Sub43And44(Phase4Ctx c)
	{
		Console.WriteLine("[Test 197] Tent Pet Furniture (12 IDs, AC 62,43/44), 329B Wire Layout, Pickup Guard & Persistence");
		Player p1 = c.P1;
		Player p2 = c.P2;
		uint cid1 = c.Cid1;
		CharacterDataBase cdb = c.Cdb;
		GameDataBase gdb = c.Gdb;
		PhxItemDat itemDat = c.ItemDat;
		List<TentItem> prevItems = p1.Tent.GetItemsSnapshot();
		Dictionary<byte, Dictionary<byte, InvItem>> prevCabs = p1.Tent.GetCabinetSnapshot();
		string prevDisp = p1.Tent.SerializeDisplayPlatforms();
		string prevPets = p1.Tent.SerializePetFurniture();
		string prevBgm = p1.Tent.SerializeBgm();
		List<PetData> prevP1Pets = p1.GetPetsSnapshot();
		byte prevActivePet = p1.ActivePetSlot;
		IMap prevMap1 = p1.CurMap;
		try
		{
			// 1) Verify all 12 supported IDs & capacities from FUN_007e680c
			ushort[] cap1 = new ushort[] { 39009, 39271, 39315, 39351 };
			ushort[] cap2 = new ushort[] { 39012, 39255 };
			ushort[] cap4 = new ushort[] { 39124, 39279, 39467, 39498, 39601, 39749 };
			for (int i = 0; i < cap1.Length; i++) Assert(Tent.GetPetFurnitureSlotCount(cap1[i]) == 1, "197a Cap1 ID " + cap1[i]);
			for (int i = 0; i < cap2.Length; i++) Assert(Tent.GetPetFurnitureSlotCount(cap2[i]) == 2, "197a Cap2 ID " + cap2[i]);
			for (int i = 0; i < cap4.Length; i++) Assert(Tent.GetPetFurnitureSlotCount(cap4[i]) == 4, "197a Cap4 ID " + cap4[i]);
			Assert(Tent.GetPetFurnitureSlotCount(39018) == 0 && Tent.GetPetFurnitureSlotCount(39069) == 0, "197a Unsupported furniture returns 0");

			for (byte s = 1; s <= 4; s++) { if (p1.GetPet(s) != null) p1.RemovePet(s, false); }
			p1.Tent.ClearCabinetStorage();
			p1.Tent.DeserializePetFurniture("");
			p1.CurMap = p1.Tent;
			Wonderland_Private_Server.ActionCodes.AC62 ac62 = new Wonderland_Private_Server.ActionCodes.AC62();

			TentItem petFurn1;
			TentItem petFurn2;
			TentItem petFurn4;
			Assert(p1.Tent.AddFurnitureDirect(39009, 32, 40, 1, 0, 0, out petFurn1) && petFurn1 != null, "197b Placed 1-slot 39009");
			Assert(p1.Tent.AddFurnitureDirect(39012, 34, 40, 1, 0, 0, out petFurn2) && petFurn2 != null, "197b Placed 2-slot 39012");
			Assert(p1.Tent.AddFurnitureDirect(39124, 36, 40, 1, 0, 0, out petFurn4) && petFurn4 != null, "197b Placed 4-slot 39124");

			// Build rich test pet with skills, equips, reborn, job, potential, amity
			PetData richPet = new PetData();
			richPet.NpcID = 23001;
			richPet.Name = "RocaTest";
			richPet.Level = 65;
			richPet.TotalExp = 1234567L;
			richPet.CurHP = 880;
			richPet.CurSP = 420;
			richPet.Str = 41;
			richPet.Con = 52;
			richPet.Int = 63;
			richPet.Wis = 74;
			richPet.Agi = 85;
			richPet.Element = Affinity.Fire;
			richPet.Amity = 93;
			richPet.Reborn = true;
			richPet.Job = 3;
			richPet.Potential = 7;
			richPet.SkillPoints = 19;
			richPet.SkillIDs[0] = 11001; richPet.SkillLvs[0] = 5; richPet.SkillExps[0] = 200;
			richPet.SkillIDs[1] = 11002; richPet.SkillLvs[1] = 8; richPet.SkillExps[1] = 350;
			richPet.EquipIds[0] = 21001; richPet.EquipDamages[0] = 4; richPet.EquipSockets[0] = 34011; richPet.EquipForges[0] = 5; richPet.EquipBombIds[0] = 2; richPet.EquipSewIds[0] = 21002;
			richPet.EquipIds[2] = 22156; richPet.EquipDamages[2] = 12; richPet.EquipSockets[2] = 34012; richPet.EquipForges[2] = 7; richPet.EquipBombIds[2] = 1; richPet.EquipSewIds[2] = 21601;
			Assert(p1.AddPet(richPet, false), "197b Added richPet to p1 slot 1");
			Assert(p1.SetActivePet(1, false) && p1.ActivePetSlot == 1, "197b Set richPet active in slot 1");

			// 2) Deposit via C->S AC 62, 43: active pet auto-rested, exact 329B petRecord verified
			DrainOutgoingPackets(p1);
			{
				RecievePacket rpDep = new RecievePacket(new byte[] { 244, 68, 5, 0, 62, 43, petFurn1.index, 0, 1 });
				rpDep.Unpack8();
				ac62.ProcessPkt(p1, rpDep);
			}
			List<byte[]> depPkts = DrainOutgoingPackets(p1);
			Assert(p1.ActivePetSlot == 0 && p1.GetPet(1) == null, "197c Active pet auto-rested and removed from party");
			byte assignedGlobalIdx = 0;
			Assert(depPkts.Exists(delegate(byte[] b)
			{
				if (b == null || b.Length != 339 || b[4] != 62 || b[5] != 43) return false;
				if (BitConverter.ToUInt16(b, 6) != petFurn1.index || b[8] != 1 || b[9] < 1 || b[9] > 6) return false;
				int r = 10; // petRecord start
				if (BitConverter.ToUInt16(b, r + 0x00) != 23001) return false;
				if (b[r + 0x02] != 8 || Encoding.ASCII.GetString(b, r + 0x03, 8) != "RocaTest") return false;
				if (BitConverter.ToUInt16(b, r + 0x0d) != 880 || BitConverter.ToUInt16(b, r + 0x0f) != 420) return false;
				if (BitConverter.ToUInt16(b, r + 0x11) != 41 || BitConverter.ToUInt16(b, r + 0x13) != 52
					|| BitConverter.ToUInt16(b, r + 0x15) != 63 || BitConverter.ToUInt16(b, r + 0x17) != 85
					|| BitConverter.ToUInt16(b, r + 0x19) != 74) return false;
				if (b[r + 0x1b] != 65 || BitConverter.ToUInt32(b, r + 0x1c) != 1234567u) return false;
				if (BitConverter.ToUInt16(b, r + 0x20) != 19 || b[r + 0x22] != 93 || b[r + 0x23] != 1) return false;
				if (BitConverter.ToUInt16(b, r + 0x29) != 11001 || b[r + 0x2d] != 5) return false;
				if (BitConverter.ToUInt16(b, r + 0x2e) != 11002 || b[r + 0x32] != 8) return false;
				int eq0 = r + 0x5a;
				int eq2 = r + 0x5a + 2 * 0x22;
				if (BitConverter.ToUInt16(b, eq0) != 21001 || b[eq0 + 0x02] != 4 || BitConverter.ToUInt16(b, eq0 + 0x0a) != 34011
					|| b[eq0 + 0x14] != 5 || b[eq0 + 0x15] != 2 || BitConverter.ToUInt16(b, eq0 + 0x16) != 21002) return false;
				if (BitConverter.ToUInt16(b, eq2) != 22156 || b[eq2 + 0x02] != 12 || BitConverter.ToUInt16(b, eq2 + 0x0a) != 34012
					|| b[eq2 + 0x14] != 7 || b[eq2 + 0x15] != 1 || BitConverter.ToUInt16(b, eq2 + 0x16) != 21601) return false;
				if (b[r + 0x126] != 1 || b[r + 0x12a] != 7 || b[r + 0x12d] != 3 || b[r + 0x12e] != (byte)Affinity.Fire) return false;
				assignedGlobalIdx = b[9];
				return true;
			}), "197c C->S 62,43 emitted exact 339B wire (329B petRecord) matching all 0x149 offsets");

			// 3) Pickup guard blocks AC 62, 2 when pet furniture has stored pet
			Assert(p1.Tent.HasPetFurniturePets(petFurn1.index), "197d HasPetFurniturePets true");
			DrainOutgoingPackets(p1);
			{
				RecievePacket rpPick = new RecievePacket(new byte[] { 244, 68, 4, 0, 62, 2, petFurn1.index, 0 });
				rpPick.Unpack8();
				ac62.ProcessPkt(p1, rpPick);
			}
			Assert(p1.Tent.GetFurnitureByIndex(petFurn1.index) != null, "197d Pickup of non-empty pet furniture blocked");

			// 4) Fill remaining 5 global slots (total 6) across petFurn2 (2) and petFurn4 (3 of 4); 7th must be rejected
			for (int k = 0; k < 5; k++)
			{
				PetData dummy = new PetData { NpcID = (ushort)(23010 + k), Name = "Pet" + k, Level = (byte)(10 + k), CurHP = 100, CurSP = 50 };
				byte targetFurn = (k < 2) ? petFurn2.index : petFurn4.index;
				byte dummySub;
				byte dummyGlob;
				Assert(p1.Tent.DepositPetToFurniture(targetFurn, dummy, out dummySub, out dummyGlob), "197e Filled global slot #" + (k + 2));
			}
			Assert(p1.Tent.GetStoredPetCount() == 6 && !p1.Tent.CanDepositPetToFurniture(petFurn4.index),
				"197e Global 6-pet cap enforced across all pet furniture");

			// 5) MariaDB SaveTent -> LoadFinalData & LoadTent round-trip
			Assert(cdb.SaveTent(cid1, p1.Tent), "197f SaveTent persisted tent_pets");
			Player pRel1 = CreateTestPlayer(cid1, "P1PetFurnRel1", itemDat);
			gdb.LoadFinalData(pRel1);
			PetData loadedPet = pRel1.Tent.GetStoredPet(petFurn1.index, 1);
			Assert(loadedPet != null && loadedPet.NpcID == 23001 && loadedPet.Name == "RocaTest"
				&& loadedPet.Level == 65 && loadedPet.TotalExp == 1234567L && loadedPet.Amity == 93
				&& loadedPet.Reborn && loadedPet.Job == 3 && loadedPet.Potential == 7
				&& loadedPet.SkillIDs[0] == 11001 && loadedPet.SkillLvs[0] == 5
				&& loadedPet.EquipIds[2] == 22156 && loadedPet.EquipForges[2] == 7 && loadedPet.EquipSockets[2] == 34012 && loadedPet.EquipSewIds[2] == 21601
				&& pRel1.Tent.GetStoredPetCount() == 6,
				"197f LoadFinalData restored all 6 stored pets with full attributes, skills & equips");

			Player pRel2 = CreateTestPlayer(cid1, "P1PetFurnRel2", itemDat);
			Assert(cdb.LoadTent(cid1, pRel2.Tent) && pRel2.Tent.GetStoredPetCount() == 6,
				"197f CharacterDataBase.LoadTent restored all 6 stored pets");

			// 6) Owner-only SendCabinetContents sync
			DrainOutgoingPackets(pRel1);
			DrainOutgoingPackets(p2);
			pRel1.Tent.SendCabinetContents(pRel1);
			pRel1.Tent.SendCabinetContents(p2);
			List<byte[]> ownerPetSync = DrainOutgoingPackets(pRel1);
			List<byte[]> visitorPetSync = DrainOutgoingPackets(p2);
			int count62_43 = 0;
			for (int i = 0; i < ownerPetSync.Count; i++)
			{
				if (ownerPetSync[i] != null && ownerPetSync[i].Length == 339 && ownerPetSync[i][4] == 62 && ownerPetSync[i][5] == 43)
					count62_43++;
			}
			Assert(count62_43 == 6 && visitorPetSync.Count == 0,
				"197g Owner SendCabinetContents emitted 6x S->C 62,43; visitor received 0");

			// 7) Full party (4 pets) withdrawal rejected cleanly
			for (int k = 0; k < 4; k++)
			{
				p1.AddPet(new PetData { NpcID = (ushort)(24001 + k), Name = "Full" + k, Level = 5, CurHP = 50, CurSP = 20 }, false);
			}
			DrainOutgoingPackets(p1);
			{
				RecievePacket rpWithFull = new RecievePacket(new byte[] { 244, 68, 5, 0, 62, 44, petFurn1.index, 0, 1 });
				rpWithFull.Unpack8();
				ac62.ProcessPkt(p1, rpWithFull);
			}
			List<byte[]> withFullPkts = DrainOutgoingPackets(p1);
			Assert(p1.Tent.GetStoredPet(petFurn1.index, 1) != null
				&& withFullPkts.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 20 && b[5] == 8; }),
				"197h Withdraw rejected with AC 20,8 when player party is full (4/4)");

			// Remove slot 2 (sparse-slot model leaves slot 2 empty without shifting slots 3/4) and withdraw richPet via C->S AC 62, 44
			PetData slot3Before = p1.GetPet(3);
			PetData slot4Before = p1.GetPet(4);
			p1.RemovePet(2, false);
			Assert(p1.GetPet(2) == null && p1.GetPet(3) == slot3Before && p1.GetPet(4) == slot4Before,
				"197i RemovePet(2) left slot 2 empty and kept slots 3 and 4 unchanged");
			DrainOutgoingPackets(p1);
			{
				RecievePacket rpWith = new RecievePacket(new byte[] { 244, 68, 5, 0, 62, 44, petFurn1.index, 0, 1 });
				rpWith.Unpack8();
				ac62.ProcessPkt(p1, rpWith);
			}
			List<byte[]> withPkts = DrainOutgoingPackets(p1);
			int idxWithAdd = withPkts.FindIndex(delegate(byte[] b)
			{
				return b != null && b.Length >= 14 && b[4] == 15 && b[5] == 1 && BitConverter.ToUInt32(b, 10) == 23001u;
			});
			int idxWith62_44 = withPkts.FindIndex(delegate(byte[] b)
			{
				return b != null && b.Length == 11 && b[4] == 62 && b[5] == 44
					&& BitConverter.ToUInt16(b, 6) == petFurn1.index && b[8] == 1 && b[9] == assignedGlobalIdx && b[10] == 2;
			});
			Assert(idxWithAdd >= 0 && idxWith62_44 >= 0 && idxWithAdd < idxWith62_44,
				"197i C->S 62,44 emitted S->C 15,1 (SendPetAdd) before S->C 62,44 with dstPetSlot=2");
			Assert(withPkts.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 8 && b[5] == 2; })
				&& withPkts.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 23 && b[5] == 24; })
				&& withPkts.Exists(delegate(byte[] b) { return b != null && b.Length >= 19 && b[4] == 8 && b[5] == 2 && BitConverter.ToUInt16(b, 7) == 2 && b[9] == 110 && BitConverter.ToUInt32(b, 15) == 11001u; }),
				"197i Withdraw emitted follow-up pet stat (AC 8,2), equip (AC 23,24) and skill (AC 8,2 stat 110) sync packets");
			PetData restored = p1.GetPet(2);
			Assert(restored != null && restored.NpcID == 23001 && restored.Name == "RocaTest"
				&& restored.Amity == 93 && restored.Reborn && restored.Potential == 7
				&& restored.EquipIds[2] == 22156 && restored.EquipForges[2] == 7 && restored.EquipSockets[2] == 34012 && restored.EquipSewIds[2] == 21601
				&& !p1.Tent.HasPetFurniturePets(petFurn1.index),
				"197i Withdrawn pet restored full stats, equips & skills to party slot 2");
		}
		finally
		{
			for (byte s = 1; s <= 4; s++) { if (p1.GetPet(s) != null) p1.RemovePet(s, false); }
			for (int i = 0; i < prevP1Pets.Count; i++) p1.AddPet(prevP1Pets[i], false);
			if (prevActivePet >= 1 && prevActivePet <= 4 && p1.GetPet(prevActivePet) != null) p1.SetActivePet(prevActivePet, false);
			p1.Tent.LoadItems(prevItems);
			p1.Tent.LoadCabinetItems(prevCabs);
			p1.Tent.DeserializeDisplayPlatforms(prevDisp);
			p1.Tent.DeserializePetFurniture(prevPets);
			p1.Tent.DeserializeBgm(prevBgm);
			cdb.SaveTent(cid1, p1.Tent);
			p1.CurMap = prevMap1;
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);
		}
	}

	public static void T198_Tent_JukeboxBgmAC62Sub61(Phase4Ctx c)
	{
		Console.WriteLine("[Test 198] Tent Jukebox BGM (C->S AC 62,61 <-> S->C AC 62,59,1), Broadcast, Validation & Persistence");
		Player p1 = c.P1;
		Player p2 = c.P2;
		uint cid1 = c.Cid1;
		CharacterDataBase cdb = c.Cdb;
		GameDataBase gdb = c.Gdb;
		PhxItemDat itemDat = c.ItemDat;
		string prevBgm = p1.Tent.SerializeBgm();
		IMap prevMap1 = p1.CurMap;
		IMap prevMap2 = p2.CurMap;
		GenericMap gm12000 = new GenericMap(12000);
		try
		{
			p1.Tent.DeserializeBgm("");
			gm12000.Warp_In(TeleportType.Login, p1, new Game.Maps.WarpData { DstMap = 12000, DstX_Axis = 1200, DstY_Axis = 1200 }, 0);
			gm12000.Warp_In(TeleportType.Login, p2, new Game.Maps.WarpData { DstMap = 12000, DstX_Axis = 1220, DstY_Axis = 1200 }, 0);
			p1.Tent.Open();
			gm12000.onEnterTent(cid1, p1);
			gm12000.onEnterTent(cid1, p2);
			Wonderland_Private_Server.ActionCodes.AC62 ac62 = new Wonderland_Private_Server.ActionCodes.AC62();

			// Helper to build C->S 62, 61 packet
			byte[] nameBytes = Encoding.ASCII.GetBytes("BGM001.ogg");
			byte[] setRaw = new byte[4 + 6 + nameBytes.Length];
			setRaw[0] = 244; setRaw[1] = 68;
			ushort setBodyLen = (ushort)(6 + nameBytes.Length);
			setRaw[2] = (byte)(setBodyLen & 0xFF); setRaw[3] = (byte)(setBodyLen >> 8);
			setRaw[4] = 62; setRaw[5] = 61;
			setRaw[6] = 5; setRaw[7] = 0; setRaw[8] = 0; setRaw[9] = 0; // trackIdx = 5
			Buffer.BlockCopy(nameBytes, 0, setRaw, 10, nameBytes.Length);

			// 1) Non-owner visitor rejected with AC 20,8
			DrainOutgoingPackets(p2);
			{
				RecievePacket rpVis = new RecievePacket(setRaw);
				rpVis.Unpack8();
				ac62.ProcessPkt(p2, rpVis);
			}
			List<byte[]> visRejectPkts = DrainOutgoingPackets(p2);
			Assert(p1.Tent.BgmTrackIndex == 0 && string.IsNullOrEmpty(p1.Tent.BgmName)
				&& visRejectPkts.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 20 && b[5] == 8; }),
				"198a Non-owner C->S 62,61 rejected with AC 20,8");

			// 2) Invalid BGM name (path traversal / illegal char) rejected
			byte[] badName = Encoding.ASCII.GetBytes("../evil.ogg");
			byte[] badRaw = new byte[4 + 6 + badName.Length];
			badRaw[0] = 244; badRaw[1] = 68;
			ushort badBodyLen = (ushort)(6 + badName.Length);
			badRaw[2] = (byte)(badBodyLen & 0xFF); badRaw[3] = (byte)(badBodyLen >> 8);
			badRaw[4] = 62; badRaw[5] = 61;
			badRaw[6] = 5;
			Buffer.BlockCopy(badName, 0, badRaw, 10, badName.Length);
			DrainOutgoingPackets(p1);
			{
				RecievePacket rpBad = new RecievePacket(badRaw);
				rpBad.Unpack8();
				ac62.ProcessPkt(p1, rpBad);
			}
			Assert(p1.Tent.BgmTrackIndex == 0 && string.IsNullOrEmpty(p1.Tent.BgmName),
				"198b Invalid BGM name rejected");

			// 3) Owner sets BGM -> broadcast S->C 62, 59, 1 to both owner and visitor
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);
			{
				RecievePacket rpSet = new RecievePacket(setRaw);
				rpSet.Unpack8();
				ac62.ProcessPkt(p1, rpSet);
			}
			List<byte[]> setOwnerPkts = DrainOutgoingPackets(p1);
			List<byte[]> setVisitorPkts = DrainOutgoingPackets(p2);
			Predicate<byte[]> isBgm59 = delegate(byte[] b)
			{
				return b != null && b.Length == 11 + nameBytes.Length
					&& b[4] == 62 && b[5] == 59 && b[6] == 1
					&& BitConverter.ToUInt32(b, 7) == 5u
					&& Encoding.ASCII.GetString(b, 11, nameBytes.Length) == "BGM001.ogg";
			};
			Assert(setOwnerPkts.Exists(isBgm59) && setVisitorPkts.Exists(isBgm59),
				"198c Owner C->S 62,61 broadcast S->C 62,59,1 to both owner and visitor");
			Assert(p1.Tent.BgmTrackIndex == 5u && p1.Tent.BgmName == "BGM001.ogg",
				"198c Tent BGM state updated");

			// 4) MariaDB SaveTent -> LoadFinalData & LoadTent round-trip
			Assert(cdb.SaveTent(cid1, p1.Tent), "198d SaveTent persisted tent_bgm");
			Player pRel1 = CreateTestPlayer(cid1, "P1BgmRel1", itemDat);
			gdb.LoadFinalData(pRel1);
			Assert(pRel1.Tent.BgmTrackIndex == 5u && pRel1.Tent.BgmName == "BGM001.ogg",
				"198d LoadFinalData restored tent_bgm");

			Player pRel2 = CreateTestPlayer(cid1, "P1BgmRel2", itemDat);
			Assert(cdb.LoadTent(cid1, pRel2.Tent) && pRel2.Tent.BgmTrackIndex == 5u && pRel2.Tent.BgmName == "BGM001.ogg",
				"198d CharacterDataBase.LoadTent restored tent_bgm");

			// 5) SendMapInfo syncs BGM to both owner and visitor
			MethodInfo sendMapInfo = typeof(Tent).GetMethod("SendMapInfo", BindingFlags.Instance | BindingFlags.NonPublic);
			DrainOutgoingPackets(pRel1);
			DrainOutgoingPackets(p2);
			sendMapInfo.Invoke(pRel1.Tent, new object[] { pRel1, false });
			sendMapInfo.Invoke(pRel1.Tent, new object[] { p2, false });
			Assert(DrainOutgoingPackets(pRel1).Exists(isBgm59) && DrainOutgoingPackets(p2).Exists(isBgm59),
				"198e SendMapInfo synced S->C 62,59,1 to both owner and visitor");

			// 6) trackIdx == 0 clears BGM; ResetToDefaults also clears BGM
			DrainOutgoingPackets(p1);
			{
				RecievePacket rpClr = new RecievePacket(new byte[] { 244, 68, 6, 0, 62, 61, 0, 0, 0, 0 });
				rpClr.Unpack8();
				ac62.ProcessPkt(p1, rpClr);
			}
			Assert(p1.Tent.BgmTrackIndex == 0u && string.IsNullOrEmpty(p1.Tent.BgmName),
				"198f C->S 62,61 with trackIdx=0 cleared BGM");

			pRel1.Tent.ResetToDefaults();
			Assert(pRel1.Tent.BgmTrackIndex == 0u && string.IsNullOrEmpty(pRel1.Tent.BgmName),
				"198f Tent.ResetToDefaults cleared BGM");
		}
		finally
		{
			p1.Tent.DeserializeBgm(prevBgm);
			cdb.SaveTent(cid1, p1.Tent);
			p1.Tent.Close();
			gm12000.RemovePlayer(p1);
			gm12000.RemovePlayer(p2);
			p1.CurMap = prevMap1;
			p2.CurMap = prevMap2;
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);
		}
	}

	public static void T214_Tent_ExpansionFloorWallAndRestProtocol(Phase4Ctx c)
	{
		Console.WriteLine("[T214] Tent Expansion (AC 65,12 4B + 34133/34148), Floor/Wall Drag (AC 62,10/11), Elevator Guard (AC 62,14) & Rest/Props (AC 23,71/99, 62,57/60/64-66)");
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		Game.IMap prevMap = p1.CurMap;

		GenericMap gm12000 = new GenericMap(12000);
		gm12000.Warp_In(TeleportType.Login, p1, new Game.Maps.WarpData { DstMap = 12000, DstX_Axis = 1200, DstY_Axis = 1200 }, 0);
		p1.Tent.Open();
		gm12000.onEnterTent(cid1, p1);
		Assert(p1.CurMap == p1.Tent, "T214 Entered tent via onEnterTent");

		Wonderland_Private_Server.ActionCodes.AC65 ac65 = new Wonderland_Private_Server.ActionCodes.AC65();
		Wonderland_Private_Server.ActionCodes.AC62 ac62 = new Wonderland_Private_Server.ActionCodes.AC62();
		Wonderland_Private_Server.ActionCodes.AC23 ac23 = new Wonderland_Private_Server.ActionCodes.AC23();

		try
		{
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();

			// 1. 34133 & 34148 Space Contracts both registered, enlarge tent, emit 4B S->C 65,12 (3,0)/(3,1)
			Assert(MallBoxHelper.IsKnownFunctionalItem(34133) && MallBoxHelper.IsKnownFunctionalItem(34148),
				"T214a Both 34133 and 34148 registered in IsKnownFunctionalItem");

			p1.Tent.SetEnlarged(false);
			p1.Inv.AddItem((ushort)34133, 1);
			byte slot34133 = 0;
			for (byte s = 1; s <= 50; s++) { if (p1.Inv[s].ItemID == 34133) { slot34133 = s; break; } }
			Assert(slot34133 > 0, "T214a Added 34133 to bag");
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(slot34133, 0, 1);
			List<byte[]> pkts34133 = DrainOutgoingPackets(p1);
			Assert(p1.Tent.Enlarged && !p1.Inv.ContainsItem(34133), "T214a 34133 enabled Enlarged and consumed 1");
			Assert(pkts34133.Exists(delegate(byte[] b) { return b.Length == 8 && b[4] == 65 && b[5] == 12 && b[6] == 3 && b[7] == 0; })
				&& pkts34133.Exists(delegate(byte[] b) { return b.Length == 8 && b[4] == 65 && b[5] == 12 && b[6] == 3 && b[7] == 1; }),
				"T214a 34133 emitted 4B S->C 65,12 (3,0) and (3,1)");

			p1.Tent.SetEnlarged(false);
			p1.Inv.AddItem((ushort)34148, 1);
			byte slot34148 = 0;
			for (byte s = 1; s <= 50; s++) { if (p1.Inv[s].ItemID == 34148) { slot34148 = s; break; } }
			Assert(slot34148 > 0, "T214b Added 34148 to bag");
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(slot34148, 0, 1);
			List<byte[]> pkts34148 = DrainOutgoingPackets(p1);
			Assert(p1.Tent.Enlarged && !p1.Inv.ContainsItem(34148), "T214b 34148 enabled Enlarged and consumed 1");
			Assert(pkts34148.Exists(delegate(byte[] b) { return b.Length == 8 && b[4] == 65 && b[5] == 12 && b[6] == 3 && b[7] == 0; })
				&& pkts34148.Exists(delegate(byte[] b) { return b.Length == 8 && b[4] == 65 && b[5] == 12 && b[6] == 3 && b[7] == 1; }),
				"T214b 34148 emitted 4B S->C 65,12 (3,0) and (3,1)");

			// SendMapInfo emits 4B 65,12 (3,0) & (3,1) BEFORE BuildFurnitureListPacket (62,4)
			DrainOutgoingPackets(p1);
			MethodInfo smi = typeof(Tent).GetMethod("SendMapInfo", BindingFlags.Instance | BindingFlags.NonPublic);
			smi.Invoke(p1.Tent, new object[] { p1, false });
			List<byte[]> smiPkts = DrainOutgoingPackets(p1);
			int idx65_0 = smiPkts.FindIndex(delegate(byte[] b) { return b.Length == 8 && b[4] == 65 && b[5] == 12 && b[6] == 3 && b[7] == 0; });
			int idx65_1 = smiPkts.FindIndex(delegate(byte[] b) { return b.Length == 8 && b[4] == 65 && b[5] == 12 && b[6] == 3 && b[7] == 1; });
			int idx62_4 = smiPkts.FindIndex(delegate(byte[] b) { return b.Length >= 6 && b[4] == 62 && b[5] == 4; });
			Assert(idx65_0 >= 0 && idx65_1 >= 0 && idx62_4 >= 0 && idx65_0 < idx62_4 && idx65_1 < idx62_4,
				"T214c SendMapInfo emitted 4B 65,12 (3,0)/(3,1) before furniture list 62,4");

			// 2. C->S 62,10 (floor tile 39062) & C->S 62,11 (wallpaper 39064) consume 1 and broadcast S->C 62,14 / 62,15
			p1.Tent.FloorColor = 39001;
			p1.Tent.WallColor = 39002;
			p1.Inv.AddItem((ushort)39062, 2);
			p1.Inv.AddItem((ushort)39064, 2);
			byte floorBagSlot = 0;
			byte wallBagSlot = 0;
			for (byte s = 1; s <= 50; s++)
			{
				if (floorBagSlot == 0 && p1.Inv[s].ItemID == 39062) floorBagSlot = s;
				if (wallBagSlot == 0 && p1.Inv[s].ItemID == 39064) wallBagSlot = s;
			}
			Assert(floorBagSlot > 0 && wallBagSlot > 0, "T214d Added 39062 and 39064 to bag");

			DrainOutgoingPackets(p1);
			{
				RecievePacket rpFloor = new RecievePacket(new byte[] { 244, 68, 3, 0, 62, 10, floorBagSlot });
				rpFloor.Unpack8();
				ac62.ProcessPkt(p1, rpFloor);
			}
			List<byte[]> floorPkts = DrainOutgoingPackets(p1);
			int remFloor = 0;
			for (byte s = 1; s <= 50; s++) if (p1.Inv[s].ItemID == 39062) remFloor += p1.Inv[s].Ammt;
			Assert(p1.Tent.FloorColor == 39062 && remFloor == 1,
				"T214d C->S 62,10 consumed 1x 39062 and updated Tent.FloorColor");
			Assert(floorPkts.Exists(delegate(byte[] b) { return b.Length >= 8 && b[4] == 62 && b[5] == 14 && BitConverter.ToUInt16(b, 6) == 39062; }),
				"T214d C->S 62,10 broadcast S->C 62,14 (39062)");

			DrainOutgoingPackets(p1);
			{
				RecievePacket rpWall = new RecievePacket(new byte[] { 244, 68, 3, 0, 62, 11, wallBagSlot });
				rpWall.Unpack8();
				ac62.ProcessPkt(p1, rpWall);
			}
			List<byte[]> wallPkts = DrainOutgoingPackets(p1);
			int remWall = 0;
			for (byte s = 1; s <= 50; s++) if (p1.Inv[s].ItemID == 39064) remWall += p1.Inv[s].Ammt;
			Assert(p1.Tent.WallColor == 39064 && remWall == 1,
				"T214e C->S 62,11 consumed 1x 39064 and updated Tent.WallColor");
			Assert(wallPkts.Exists(delegate(byte[] b) { return b.Length >= 8 && b[4] == 62 && b[5] == 15 && BitConverter.ToUInt16(b, 6) == 39064; }),
				"T214e C->S 62,11 broadcast S->C 62,15 (39064)");

			// 3. C->S 62,14 with elevator furniture slot (39014) must NOT overwrite FloorColor
			TentItem elev;
			Assert(p1.Tent.AddFurnitureDirect(39014, 33, 30, 1, 0, 0, out elev) && elev != null,
				"T214f Added elevator 39014 at Y=30");
			ushort floorBeforeElev = p1.Tent.FloorColor;
			DrainOutgoingPackets(p1);
			{
				RecievePacket rpElev = new RecievePacket(new byte[] { 244, 68, 4, 0, 62, 14, (byte)(elev.index & 0xFF), (byte)(elev.index >> 8) });
				rpElev.Unpack8();
				ac62.ProcessPkt(p1, rpElev);
			}
			List<byte[]> elevPkts = DrainOutgoingPackets(p1);
			Assert(p1.Tent.FloorColor == floorBeforeElev,
				"T214f C->S 62,14 with elevator furnSlot did NOT overwrite FloorColor");
			Assert(elevPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }),
				"T214f C->S 62,14 elevator click emitted AC 20,8 unlock");

			// 4. C->S 23,71 clicking tent bed (39022) restores player and active pet HP/SP to full
			TentItem bed;
			Assert(p1.Tent.AddFurnitureDirect(39022, 35, 32, 1, 0, 0, out bed) && bed != null,
				"T214g Added bed 39022");
			PetData restPet = new PetData
			{
				NpcID = 14162,
				Name = "T214Pet",
				Level = 10,
				Str = 20,
				Con = 20,
				Int = 20,
				Wis = 20,
				Agi = 20,
				CurHP = 10,
				CurSP = 5
			};
			Assert(p1.AddPet(restPet, false), "T214g Added active pet");
			p1.SetActivePet(restPet.Slot, false);
			p1.CurHP = 1;
			p1.CurSP = 1;
			restPet.CurHP = 1;
			restPet.CurSP = 1;
			DrainOutgoingPackets(p1);
			{
				RecievePacket rpRest = new RecievePacket(new byte[] { 244, 68, 5, 0, 23, 71, (byte)(bed.index & 0xFF), (byte)(bed.index >> 8), 0 });
				rpRest.Unpack8();
				ac23.ProcessPkt(p1, rpRest);
			}
			List<byte[]> restPkts = DrainOutgoingPackets(p1);
			Assert(p1.CurHP == p1.FullHP && p1.CurSP == p1.FullSP,
				"T214g C->S 23,71 restored player HP/SP to full");
			Assert(restPet.CurHP == restPet.FullHP && restPet.CurSP == restPet.FullSP,
				"T214g C->S 23,71 restored active pet HP/SP to full");
			Assert(restPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }),
				"T214g C->S 23,71 emitted AC 20,8 unlock");

			// 5. C->S 65,12 (3B appearance mode) & AC 62,57/60/64/65/66 & AC 23,99 all handled safely
			p1.Tent.TentType = 36002;
			p1.Inv.AddItem((ushort)34160, 1);
			byte claySlot = 0;
			for (byte s = 1; s <= 50; s++) { if (p1.Inv[s].ItemID == 34160) { claySlot = s; break; } }
			Assert(claySlot > 0, "T214h Added 34160 clay to bag");
			DrainOutgoingPackets(p1);
			{
				RecievePacket rpStyle = new RecievePacket(new byte[] { 244, 68, 5, 0, 65, 12, 3, claySlot, 2 });
				rpStyle.Unpack8();
				ac65.ProcessPkt(p1, rpStyle);
			}
			List<byte[]> stylePkts = DrainOutgoingPackets(p1);
			Assert(p1.Tent.TentType == 36004 && !p1.Inv.ContainsItem(34160),
				"T214h C->S 65,12 (3B appearance mode) applied 34160 TentType without demanding 34133");
			Assert(stylePkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 23 && b[5] == 15; })
				&& stylePkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }),
				"T214h C->S 65,12 (3B appearance mode) emitted AC 23,15 and AC 20,8 unlock");

			byte[] propSubs = new byte[] { 57, 60, 64, 65, 66 };
			for (int i = 0; i < propSubs.Length; i++)
			{
				DrainOutgoingPackets(p1);
				RecievePacket rpProp = new RecievePacket(new byte[] { 244, 68, 4, 0, 62, propSubs[i], 1, 0 });
				rpProp.Unpack8();
				ac62.ProcessPkt(p1, rpProp);
				List<byte[]> propPkts = DrainOutgoingPackets(p1);
				Assert(propPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }),
					"T214i C->S 62," + propSubs[i] + " handled safely and emitted AC 20,8");
			}

			DrainOutgoingPackets(p1);
			{
				RecievePacket rpPiano = new RecievePacket(new byte[] { 244, 68, 4, 0, 23, 99, 1, 0 });
				rpPiano.Unpack8();
				ac23.ProcessPkt(p1, rpPiano);
			}
			List<byte[]> pianoPkts = DrainOutgoingPackets(p1);
			Assert(pianoPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 23 && b[5] == 15; })
				&& pianoPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }),
				"T214j C->S 23,99 piano sit handled safely and emitted AC 23,15 + AC 20,8");
		}
		finally
		{
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.Tent.Close();
			gm12000.RemovePlayer(p1);
			p1.CurMap = prevMap;
			DrainOutgoingPackets(p1);
		}
	}

	public static void T228_Tent_EnterPreservesPrevMapCoordinates(Phase4Ctx c)
	{
		Console.WriteLine("[T228] GameMap.onEnterTent preserves PrevMap outer-map coordinates (no 460,700 ocean bug)");
		Player p1 = c.P1;
		IMap prevMap = p1.CurMap;
		GenericMap gm12000 = new GenericMap(12000);
		try
		{
			gm12000.Warp_In(TeleportType.Login, p1, new Game.Maps.WarpData { DstMap = 12000, DstX_Axis = 4242, DstY_Axis = 3475 }, 0);
			p1.Tent.Open();
			gm12000.onEnterTent(p1.CharID, p1);
			Assert(p1.CurMap == p1.Tent, "T228 Entered tent map");
			Assert(p1.CurX == 460 && p1.CurY == 700, "T228 Inside tent CurX/CurY = (460, 700)");
			Assert(p1.PrevMap != null && p1.PrevMap.DstMap == 12000 && p1.PrevMap.DstX_Axis == 4242 && p1.PrevMap.DstY_Axis == 3475,
				"T228 PrevMap preserved outer coordinates (12000, 4242, 3475) instead of (460, 700)");
		}
		finally
		{
			p1.Tent.Close();
			gm12000.RemovePlayer(p1);
			p1.CurMap = prevMap;
			DrainOutgoingPackets(p1);
		}
	}


	public static void T251_Tent_ExitPreservesPrevMapAndOwnerOccupantSync(Phase4Ctx c)
	{
		Console.WriteLine("[T251] Tent Exit preserves PrevMap coordinates & SetFloor/Wall/Locked syncs both occupants and outside owner");
		Player p1 = c.P1;
		Player p2 = c.P2;
		IMap prevMap1 = p1.CurMap;
		IMap prevMap2 = p2.CurMap;
		GenericMap gm12000 = new GenericMap(12000);
		Action<uint, Tent> origTentDirty = Tent.OnTentDirty;
		try
		{
			gm12000.Warp_In(TeleportType.Login, p1, new Game.Maps.WarpData { DstMap = 12000, DstX_Axis = 4242, DstY_Axis = 3475 }, 0);
			gm12000.Warp_In(TeleportType.Login, p2, new Game.Maps.WarpData { DstMap = 12000, DstX_Axis = 4260, DstY_Axis = 3475 }, 0);
			p1.Tent.Open();

			// 251a. Enter and exit tent must preserve outer PrevMap (12000, 4242, 3475) and never corrupt it with tent MapID or (460, 700)
			gm12000.onEnterTent(p1.CharID, p1);
			Assert(p1.CurMap == p1.Tent, "T251a p1 entered tent");
			p1.Tent.Exit(p1);
			Assert(p1.CurMap == gm12000, "T251a p1 exited tent back to gm12000");
			Assert(p1.PrevMap != null && p1.PrevMap.DstMap == 12000 && p1.PrevMap.DstX_Axis == 4242 && p1.PrevMap.DstY_Axis == 3475,
				"T251a PrevMap preserved outer coordinates (12000, 4242, 3475) after Tent.Exit");

			// 251b. Visitor p2 enters tent while owner p1 stays outside; FloorColor/WallColor/SetLocked syncs BOTH p2 (occupant) and p1 (outside owner)
			gm12000.onEnterTent(p1.CharID, p2);
			Assert(p2.CurMap == p1.Tent && p1.CurMap == gm12000, "T251b Visitor p2 inside tent while owner p1 outside");
			int dirtyCount = 0;
			Tent.OnTentDirty = delegate(uint cid, Tent t) { if (cid == p1.CharID) dirtyCount++; };
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);

			p1.Tent.SetFloorColor(3);
			p1.Tent.SetWallColor(4);
			p1.Tent.SetLocked(true);

			List<byte[]> p1Pkts = DrainOutgoingPackets(p1);
			List<byte[]> p2Pkts = DrainOutgoingPackets(p2);
			bool p1Floor = p1Pkts.Exists(delegate(byte[] b) { return b.Length >= 8 && b[4] == 62 && b[5] == 14 && BitConverter.ToUInt16(b, 6) == 3; });
			bool p2Floor = p2Pkts.Exists(delegate(byte[] b) { return b.Length >= 8 && b[4] == 62 && b[5] == 14 && BitConverter.ToUInt16(b, 6) == 3; });
			bool p1Wall = p1Pkts.Exists(delegate(byte[] b) { return b.Length >= 8 && b[4] == 62 && b[5] == 15 && BitConverter.ToUInt16(b, 6) == 4; });
			bool p2Wall = p2Pkts.Exists(delegate(byte[] b) { return b.Length >= 8 && b[4] == 62 && b[5] == 15 && BitConverter.ToUInt16(b, 6) == 4; });
			bool p1Lock = p1Pkts.Exists(delegate(byte[] b) { return b.Length >= 7 && b[4] == 65 && b[5] == 14 && b[6] == 1; });
			bool p2Lock = p2Pkts.Exists(delegate(byte[] b) { return b.Length >= 7 && b[4] == 65 && b[5] == 14 && b[6] == 1; });
			Assert(p1Floor && p2Floor && p1Wall && p2Wall && p1Lock && p2Lock && dirtyCount >= 3,
				"T251b SetFloorColor/SetWallColor/SetLocked synced symmetrically to both inside visitor p2 and outside owner p1 with dirty saves");

			// 251c. AC65 sub=12 enlarge success emits AC 20,8 unlock
			p1.Tent.SetLocked(false);
			p1.Tent.SetEnlarged(false);
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			PhxItemInfo contractInfo = c.ItemDat.GetItemByID(34133);
			if (contractInfo == null) { contractInfo = new PhxItemInfo(); contractInfo.ItemID = 34133; }
			InvItem contractItem = new InvItem();
			contractItem.CopyFrom(contractInfo);
			contractItem.Ammt = 1;
			p1.Inv.AddItem(contractItem, 1, false);
			DrainOutgoingPackets(p1);

			Wonderland_Private_Server.ActionCodes.AC65 ac65 = new Wonderland_Private_Server.ActionCodes.AC65();
			RecievePacket rp = new RecievePacket(new byte[] { 244, 68, 3, 0, 65, 12, 1 });
			rp.Unpack8();
			ac65.ProcessPkt(p1, rp);
			List<byte[]> enlargePkts = DrainOutgoingPackets(p1);
			bool gotUnlock20_8 = enlargePkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; });
			Assert(p1.Tent.Enlarged && gotUnlock20_8, "T251c AC65 sub=12 enlarge success emitted AC 20,8 dialog unlock");
		}
		finally
		{
			Tent.OnTentDirty = origTentDirty;
			p1.Tent.SetLocked(false);
			p1.Tent.Close();
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			gm12000.RemovePlayer(p1);
			gm12000.RemovePlayer(p2);
			p1.CurMap = prevMap1;
			p2.CurMap = prevMap2;
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);
		}
	}

	public static void T289_Tent_WallpaperOrderAndStairsFloorSwitch(Phase4Ctx c)
	{
		Player p1 = c.P1;
		Console.WriteLine("[Test 289] Tent AC 62,14/15 sent after 62,4 + 2F Stairs SwitchFloor via AC 12");

		IMap prevMap = p1.CurMap;
		try
		{
			p1.Tent.ResetToDefaults();
			p1.Tent.Enlarged = true;
			p1.Tent.FloorColor = 39362;
			p1.Tent.WallColor = 39441;
			p1.Tent.Floor2Color = 39177;
			p1.Tent.Wall2Color = 39174;
			TentItem stairs1F;
			TentItem stairs2F;
			Assert(p1.Tent.AddFurnitureDirect(39031, 42, 30, 1, 0, 0, out stairs1F) && stairs1F != null, "T289 Added 1F stairs 39031");
			Assert(p1.Tent.AddFurnitureDirect(39031, 42, 30, 1, 0, 1, out stairs2F) && stairs2F != null, "T289 Added 2F stairs 39031");

			p1.CurMap = p1.Tent;
			p1.Tent.SetPlayerFloor(p1, 0);
			DrainOutgoingPackets(p1);

			MethodInfo smi = typeof(Tent).GetMethod("SendMapInfo", BindingFlags.NonPublic | BindingFlags.Instance);
			Assert(smi != null, "T289 Found Tent.SendMapInfo via reflection");
			smi.Invoke(p1.Tent, new object[] { p1, false });

			List<byte[]> enterPkts = DrainOutgoingPackets(p1);
			int idx62_4 = enterPkts.FindIndex(delegate(byte[] b) { return b.Length >= 6 && b[4] == 62 && b[5] == 4; });
			int idx62_14 = enterPkts.FindIndex(delegate(byte[] b) { return b.Length >= 8 && b[4] == 62 && b[5] == 14; });
			int idx62_15 = enterPkts.FindIndex(delegate(byte[] b) { return b.Length >= 8 && b[4] == 62 && b[5] == 15; });
			Assert(idx62_4 >= 0 && idx62_14 > idx62_4 && idx62_15 > idx62_4,
				"T289 SendMapInfo emitted AC 62,14/15 AFTER AC 62,4 (62,4=" + idx62_4 + ", 62,14=" + idx62_14 + ", 62,15=" + idx62_15 + ")");
			Assert(BitConverter.ToUInt16(enterPkts[idx62_14], 6) == 39362 && BitConverter.ToUInt16(enterPkts[idx62_15], 6) == 39441,
				"T289 1F colors matched 39362/39441");

			// Click 1F stairs via C->S 62,14 -> switch to 2F
			Wonderland_Private_Server.ActionCodes.AC62 ac62 = new Wonderland_Private_Server.ActionCodes.AC62();
			RecievePacket rpUp = new RecievePacket(new byte[] { 244, 68, 4, 0, 62, 14, (byte)(stairs1F.index & 0xFF), (byte)(stairs1F.index >> 8) });
			rpUp.Unpack8();
			ac62.ProcessPkt(p1, rpUp);

			Assert(p1.Tent.GetPlayerFloor(p1) == 1, "T289 Clicking 1F stairs switched player floor to 1 (2F)");
			List<byte[]> upPkts = DrainOutgoingPackets(p1);
			int idxAc12Up = upPkts.FindIndex(delegate(byte[] b) { return b.Length >= 21 && b[4] == 12; });
			Assert(idxAc12Up >= 0
				&& BitConverter.ToUInt16(upPkts[idxAc12Up], 9) == 63507
				&& upPkts[idxAc12Up][17] == 1
				&& upPkts[idxAc12Up][18] == 3
				&& upPkts[idxAc12Up][20] == 3,
				"T289 SwitchFloor(1) emitted AC 12 mapId=63507 tentFloor=1 sizeLevel=3 for both floors");
			int up62_4 = upPkts.FindIndex(delegate(byte[] b) { return b.Length >= 6 && b[4] == 62 && b[5] == 4; });
			int up62_14 = upPkts.FindIndex(delegate(byte[] b) { return b.Length >= 8 && b[4] == 62 && b[5] == 14; });
			int up62_15 = upPkts.FindIndex(delegate(byte[] b) { return b.Length >= 8 && b[4] == 62 && b[5] == 15; });
			Assert(up62_4 >= 0 && up62_14 > up62_4 && up62_15 > up62_4
				&& BitConverter.ToUInt16(upPkts[up62_14], 6) == 39177
				&& BitConverter.ToUInt16(upPkts[up62_15], 6) == 39174,
				"T289 2F switch emitted AC 62,14=39177 and 62,15=39174 AFTER AC 62,4");

			// Duplicate stale AC 62,14 on 1F stairs (floor=0) while already on 2F (floor=1) must NOT bounce back
			RecievePacket rpUpDup = new RecievePacket(new byte[] { 244, 68, 4, 0, 62, 14, (byte)(stairs1F.index & 0xFF), (byte)(stairs1F.index >> 8) });
			rpUpDup.Unpack8();
			ac62.ProcessPkt(p1, rpUpDup);
			Assert(p1.Tent.GetPlayerFloor(p1) == 1, "T289 Duplicate 1F stairs click did NOT bounce player back to 1F");
			List<byte[]> dupUpPkts = DrainOutgoingPackets(p1);
			int dupUpAc12 = dupUpPkts.FindIndex(delegate(byte[] b) { return b.Length >= 21 && b[4] == 12; });
			Assert(dupUpAc12 == -1, "T289 Duplicate 1F stairs click emitted NO AC 12 reload");

			// Click 2F stairs via C->S 62,14 -> return to 1F
			RecievePacket rpDown = new RecievePacket(new byte[] { 244, 68, 4, 0, 62, 14, (byte)(stairs2F.index & 0xFF), (byte)(stairs2F.index >> 8) });
			rpDown.Unpack8();
			ac62.ProcessPkt(p1, rpDown);

			Assert(p1.Tent.GetPlayerFloor(p1) == 0, "T289 Clicking 2F stairs switched player floor back to 0 (1F)");
			List<byte[]> downPkts = DrainOutgoingPackets(p1);
			int dn62_4 = downPkts.FindIndex(delegate(byte[] b) { return b.Length >= 6 && b[4] == 62 && b[5] == 4; });
			int dn62_14 = downPkts.FindIndex(delegate(byte[] b) { return b.Length >= 8 && b[4] == 62 && b[5] == 14; });
			int dn62_15 = downPkts.FindIndex(delegate(byte[] b) { return b.Length >= 8 && b[4] == 62 && b[5] == 15; });
			Assert(dn62_4 >= 0 && dn62_14 > dn62_4 && dn62_15 > dn62_4
				&& BitConverter.ToUInt16(downPkts[dn62_14], 6) == 39362
				&& BitConverter.ToUInt16(downPkts[dn62_15], 6) == 39441,
				"T289 1F return emitted AC 62,14=39362 and 62,15=39441 AFTER AC 62,4");

			// Duplicate stale AC 62,14 on 2F stairs (floor=1) while already on 1F (floor=0) must NOT bounce back
			RecievePacket rpDownDup = new RecievePacket(new byte[] { 244, 68, 4, 0, 62, 14, (byte)(stairs2F.index & 0xFF), (byte)(stairs2F.index >> 8) });
			rpDownDup.Unpack8();
			ac62.ProcessPkt(p1, rpDownDup);
			Assert(p1.Tent.GetPlayerFloor(p1) == 0, "T289 Duplicate 2F stairs click did NOT bounce player back to 2F");
			List<byte[]> dupDownPkts = DrainOutgoingPackets(p1);
			int dupDownAc12 = dupDownPkts.FindIndex(delegate(byte[] b) { return b.Length >= 21 && b[4] == 12; });
			Assert(dupDownAc12 == -1, "T289 Duplicate 2F stairs click emitted NO AC 12 reload");
		}
		finally
		{
			p1.Tent.SetPlayerFloor(p1, 0);
			p1.CurMap = prevMap;
			DrainOutgoingPackets(p1);
		}
	}

	public static void T290_Tent_MaidButlerAC76_StoragePetAndOutfit(Phase4Ctx c)
	{
		Console.WriteLine("[Test 290] Tent Maid/Butler AC 76 (item bank, pet storage, outfit swap, unlock)");
		Player p1 = c.P1;
		PhxItemDat itemDat = c.ItemDat;
		List<TentItem> prevItems = p1.Tent.GetItemsSnapshot();
		IMap prevMap = p1.CurMap;
		GenericMap gm12000 = new GenericMap(12000);
		try
		{
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.Tent.ResetToDefaults();
			p1.Tent.Enlarged = true;

			TentItem butler;
			Assert(p1.Tent.AddFurnitureDirect(39277, 36, 36, 1, 0, 1, out butler) && butler != null,
				"T290 Placed 39277 浴袍執事 on 2F");

			gm12000.Warp_In(TeleportType.Login, p1, new Game.Maps.WarpData { DstMap = 12000, DstX_Axis = 1200, DstY_Axis = 1200 }, 0);
			p1.Tent.Open();
			gm12000.onEnterTent(c.Cid1, p1);
			Assert(p1.CurMap == p1.Tent, "T290 Player entered tent via onEnterTent");

			Wonderland_Private_Server.ActionCodes.AC76 ac76 = new Wonderland_Private_Server.ActionCodes.AC76();
			byte furnSlot = butler.index;

			// 1) sub=1: Item bank snapshot + S->C 76,1
			DrainOutgoingPackets(p1);
			{
				RecievePacket rp = new RecievePacket(new byte[] { 244, 68, 3, 0, 76, 1, furnSlot });
				rp.Unpack8();
				ac76.ProcessPkt(p1, rp);
			}
			List<byte[]> sub1Pkts = DrainOutgoingPackets(p1);
			Assert(sub1Pkts.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 30 && b[5] == 8; })
				&& sub1Pkts.Exists(delegate(byte[] b) { return b != null && b.Length == 6 && b[4] == 76 && b[5] == 1; }),
				"T290 AC 76,1 emitted S->C 30,8 snapshot and S->C 76,1");

			// 2) sub=2: Pet storage sync + S->C 76,2
			DrainOutgoingPackets(p1);
			{
				RecievePacket rp = new RecievePacket(new byte[] { 244, 68, 3, 0, 76, 2, furnSlot });
				rp.Unpack8();
				ac76.ProcessPkt(p1, rp);
			}
			List<byte[]> sub2Pkts = DrainOutgoingPackets(p1);
			Assert(sub2Pkts.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 31 && b[5] == 12; })
				&& sub2Pkts.Exists(delegate(byte[] b) { return b != null && b.Length == 6 && b[4] == 76 && b[5] == 2; }),
				"T290 AC 76,2 emitted S->C 31,12 sync and S->C 76,2");

			// 3) sub=250: Close / unlock
			DrainOutgoingPackets(p1);
			{
				RecievePacket rp = new RecievePacket(new byte[] { 244, 68, 3, 0, 76, 250, furnSlot });
				rp.Unpack8();
				ac76.ProcessPkt(p1, rp);
			}
			List<byte[]> sub250Pkts = DrainOutgoingPackets(p1);
			Assert(sub250Pkts.Exists(delegate(byte[] b) { return b != null && b.Length == 6 && b[4] == 76 && b[5] == 250; }),
				"T290 AC 76,250 emitted S->C 76,250 unlock");

			// 4) sub=3: Outfit change (menuIdx=15 -> 34550 聖誕女僕裝 -> 39450 聖誕智慧女僕)
			PhxItemInfo outfitInfo = itemDat.GetItemByID(34550);
			if (outfitInfo == null || outfitInfo.ItemID == 0) { outfitInfo = new PhxItemInfo { ItemID = 34550 }; }
			InvItem outfitItem = new InvItem();
			outfitItem.CopyFrom(outfitInfo);
			outfitItem.Ammt = 1;
			Assert(p1.Inv.AddItem(outfitItem, 1, false) == 1, "T290 Added 34550 聖誕女僕裝 to bag slot 1");

			DrainOutgoingPackets(p1);
			{
				RecievePacket rp = new RecievePacket(new byte[] { 244, 68, 5, 0, 76, 3, furnSlot, 15, 1 });
				rp.Unpack8();
				ac76.ProcessPkt(p1, rp);
			}
			List<byte[]> sub3Pkts = DrainOutgoingPackets(p1);
			TentItem updated = p1.Tent.GetFurnitureByIndex(furnSlot);
			Assert(updated != null && updated.ItemID == 39450,
				"T290 AC 76,3 updated furniture ItemID from 39277 to 39450");
			Assert(p1.Inv[1] == null || p1.Inv[1].ItemID == 0,
				"T290 AC 76,3 consumed outfit item from bag slot 1");
			Assert(sub3Pkts.Exists(delegate(byte[] b)
			{
				return b != null && b.Length == 9 && b[4] == 76 && b[5] == 3
					&& b[6] == furnSlot && BitConverter.ToUInt16(b, 7) == 39450;
			}), "T290 AC 76,3 emitted S->C 76,3 with furnSlot and newItemId=39450");

			// 5) Invalid furnSlot must still unlock with S->C 76,250
			DrainOutgoingPackets(p1);
			{
				RecievePacket rp = new RecievePacket(new byte[] { 244, 68, 3, 0, 76, 2, 99 });
				rp.Unpack8();
				ac76.ProcessPkt(p1, rp);
			}
			List<byte[]> badPkts = DrainOutgoingPackets(p1);
			Assert(badPkts.Exists(delegate(byte[] b) { return b != null && b.Length == 6 && b[4] == 76 && b[5] == 250; }),
				"T290 Invalid furnSlot unlocked with S->C 76,250");
		}
		finally
		{
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.Tent.LoadItems(prevItems);
			p1.Tent.Close();
			gm12000.RemovePlayer(p1);
			p1.CurMap = prevMap;
			DrainOutgoingPackets(p1);
		}
	}
}
