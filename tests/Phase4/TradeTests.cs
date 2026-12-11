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
// Domain: Trade (tests run in original order; use dev.ps1 -TestFilter Trade)
static partial class Phase4Tests
{
	// Original [Test 2] (migrated from TestPhase4.cs)
	public static void T02_Trade_2(Phase4Ctx c)
	{
		Player p1 = c.P1, p2 = c.P2; uint cid1 = c.Cid1, cid2 = c.Cid2;
		CharacterDataBase cdb = c.Cdb; GameDataBase gdb = c.Gdb; PhxItemDat itemDat = c.ItemDat; GameMap sharedMap = c.Map; string msg;
			Console.WriteLine("[Test 2] TradeManager Atomic Swap & Cancel Rollback");
			p1.SetGold(500);
			p2.SetGold(100);
			Assert(p1.Inv.AddItem(41001, 2) > 0, "Added 41001 x2 to p1");
			Assert(p2.Inv.AddItem(41002, 1) > 0, "Added 41002 x1 to p2");

			Assert(TradeManager.RequestTrade(p1, p2, out msg), "TradeManager.RequestTrade");
			Assert(TradeManager.AcceptTrade(p2, cid1, out msg), "TradeManager.AcceptTrade");
			Assert(TradeManager.SetOfferGold(p1, 200, out msg), "p1 set gold 200");
			Assert(TradeManager.CancelTrade(p1), "CancelTrade succeeded");
			Assert(p1.Gold == 500 && p2.Gold == 100, "Cancel left gold untouched");

			Assert(TradeManager.RequestTrade(p1, p2, out msg), "Re-request trade");
			Assert(TradeManager.AcceptTrade(p2, cid1, out msg), "Re-accept trade");
			byte s1 = 0, s2 = 0;
			Assert(p1.Inv.ContainsItem(41001, out s1), "p1 has 41001 at slot " + s1);
			Assert(p2.Inv.ContainsItem(41002, out s2), "p2 has 41002 at slot " + s2);
			Assert(TradeManager.SetOfferItem(p1, s1, 2, out msg), "p1 offered 41001 x2");
			Assert(TradeManager.SetOfferGold(p1, 200, out msg), "p1 offered 200 gold");
			Assert(TradeManager.SetOfferItem(p2, s2, 1, out msg), "p2 offered 41002 x1");
			Assert(!TradeManager.ConfirmTrade(p1, out msg), "ConfirmTrade rejected before lock");
			TradeManager.LockOffer(p1);
			TradeManager.LockOffer(p2);
			Assert(TradeManager.ConfirmTrade(p1, out msg), "p1 confirmed");
			Assert(TradeManager.ConfirmTrade(p2, out msg), "p2 confirmed -> atomic swap");
			Assert(p1.Gold == 300 && p2.Gold == 300, "Gold swapped (p1=300, p2=300)");
			Assert(!p1.Inv.ContainsItem(41001) && p1.Inv.ContainsItem(41002), "p1 received 41002 and sent 41001");
			Assert(p2.Inv.ContainsItem(41001) && !p2.Inv.ContainsItem(41002), "p2 received 41001 and sent 41002");
	}

	// Original [Test 15] (migrated from TestPhase4.cs)
	public static void T15_Trade_15(Phase4Ctx c)
	{
		Player p1 = c.P1, p2 = c.P2; uint cid1 = c.Cid1, cid2 = c.Cid2;
		CharacterDataBase cdb = c.Cdb; GameDataBase gdb = c.Gdb; PhxItemDat itemDat = c.ItemDat; GameMap sharedMap = c.Map; string msg;
		p1.SetGold(500); p2.SetGold(100);
			Console.WriteLine("[Test 15] Bidirectional Trade UI (AC 25,1/2/3) & Member Leave Party (AC 13,4)");
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);
			string t15Msg;
			Assert(TradeManager.RequestTrade(p1, p2, out t15Msg), "RequestTrade opened session immediately");
			List<byte[]> p1TradeOpen = DrainOutgoingPackets(p1);
			List<byte[]> p2TradeOpen = DrainOutgoingPackets(p2);
			bool p1Got25_1 = false, p2Got25_1 = false;
			for (int i = 0; i < p1TradeOpen.Count; i++)
			{
				byte[] b = p1TradeOpen[i];
				if (b.Length >= 10 && b[4] == 25 && b[5] == 1 && BitConverter.ToUInt32(b, 6) == cid2) p1Got25_1 = true;
			}
			for (int i = 0; i < p2TradeOpen.Count; i++)
			{
				byte[] b = p2TradeOpen[i];
				if (b.Length >= 10 && b[4] == 25 && b[5] == 1 && BitConverter.ToUInt32(b, 6) == cid1) p2Got25_1 = true;
			}
			Assert(p1Got25_1 && p2Got25_1, "Both p1 and p2 received RECV AC 25,1 with partner CharID");
			Assert(TradeManager.SubmitOffer(p1, 50, new List<TradeOfferItem>(), out t15Msg), "SubmitOffer gold=50 succeeded");
			List<byte[]> p2OfferPkts = DrainOutgoingPackets(p2);
			bool p2Got25_3 = false;
			for (int i = 0; i < p2OfferPkts.Count; i++)
			{
				byte[] b = p2OfferPkts[i];
				if (b.Length >= 10 && b[4] == 25 && b[5] == 3 && BitConverter.ToUInt32(b, 6) == 50) p2Got25_3 = true;
			}
			Assert(p2Got25_3, "Partner p2 received RECV AC 25,3 offer packet with gold=50");
			Assert(TradeManager.CancelTrade(p1), "CancelTrade succeeded");
			List<byte[]> p2CancelPkts = DrainOutgoingPackets(p2);
			bool p2Got25_2_3 = false;
			for (int i = 0; i < p2CancelPkts.Count; i++)
			{
				byte[] b = p2CancelPkts[i];
				if (b.Length >= 7 && b[4] == 25 && b[5] == 2 && b[6] == 3) p2Got25_2_3 = true;
			}
			Assert(p2Got25_2_3, "CancelTrade emitted RECV AC 25,2,3 (close Trade UI)");

			// Non-leader member sending AC 13,4 with leaderId leaves party
			string p15Msg;
			Assert(PartyManager.Invite(p1, p2, out p15Msg), "p1 invited p2 to party");
			Assert(PartyManager.AcceptInvite(p2, cid1, out p15Msg), "p2 accepted party invite");
			Assert(PartyManager.GetPartyMembers(cid2).Count == 2, "Party has 2 members");
			Wonderland_Private_Server.ActionCodes.AC13 ac13 = new Wonderland_Private_Server.ActionCodes.AC13();
			byte[] leavePayload = new byte[10];
			leavePayload[0] = 244; leavePayload[1] = 68; leavePayload[2] = 6; leavePayload[3] = 0;
			leavePayload[4] = 13; leavePayload[5] = 4;
			Array.Copy(BitConverter.GetBytes(cid1), 0, leavePayload, 6, 4);
			RecievePacket leaveRp = new RecievePacket(leavePayload);
			leaveRp.Unpack8(); // consume AC=13 like packet dispatcher
			ac13.ProcessPkt(p2, leaveRp);
			Assert(PartyManager.GetPartyMembers(cid2).Count == 0 && PartyManager.GetPartyMembers(cid1).Count == 0, "Non-leader AC 13,4 (with leaderId) cleanly left and disbanded 2-person party");
	}

	// Original [Test 20b] (migrated from TestPhase4.cs)
	public static void T25_Trade_20b(Phase4Ctx c)
	{
		Player p1 = c.P1, p2 = c.P2; uint cid1 = c.Cid1, cid2 = c.Cid2;
		CharacterDataBase cdb = c.Cdb; GameDataBase gdb = c.Gdb; PhxItemDat itemDat = c.ItemDat; GameMap sharedMap = c.Map; string msg;
		GenericMap gm11016 = new GenericMap(11016);
		Wonderland_Private_Server.ActionCodes.AC25 ac25 = new Wonderland_Private_Server.ActionCodes.AC25();
		List<NpcInfo> mobs16 = new List<NpcInfo>(); NpcInfo m16 = NpcDatLoader.Get(17003); if (m16 == null) { m16 = new NpcInfo { NpcID = 17003, Name = "Slime", Level = 1, HP = 40, SP = 10 }; } mobs16.Add(m16);
			Console.WriteLine("[Test 20] Trade 30B Stride (3 items), Party Battle Self-First & Exit Order, TAIL[8] BattleGroup, 12001 Turn-In & Workbench AC 64");
			// 20a. Trade 3-item offer + transfer
			for (byte s = 1; s <= 50; s++) { p1.Inv[s].Clear(); p2.Inv[s].Clear(); }
			p1.Inv.AddItem(41001, 2);
			p1.Inv.AddItem(41002, 3);
			p1.Inv.AddItem(43002, 1);
			string t20Msg;
			Assert(TradeManager.RequestTrade(p1, p2, out t20Msg), "20a RequestTrade");
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);
			byte[] offer3Raw = new byte[13];
			offer3Raw[0] = 244; offer3Raw[1] = 68; offer3Raw[2] = 9; offer3Raw[3] = 0;
			offer3Raw[4] = 25; offer3Raw[5] = 2;
			offer3Raw[10] = 1; offer3Raw[11] = 2; offer3Raw[12] = 3;
			RecievePacket offer3Rp = new RecievePacket(offer3Raw);
			offer3Rp.Unpack8();
			ac25.ProcessPkt(p1, offer3Rp);
			List<byte[]> p2Offer3 = DrainOutgoingPackets(p2);
			byte[] pkt25_3 = null;
			for (int i = 0; i < p2Offer3.Count; i++)
			{
				if (p2Offer3[i].Length >= 10 && p2Offer3[i][4] == 25 && p2Offer3[i][5] == 3) { pkt25_3 = p2Offer3[i]; break; }
			}
			Assert(pkt25_3 != null && pkt25_3.Length == 100, "20a AC 25,3 3-item payload is exact 100 bytes (4+2+4+3*30)");
			Assert(BitConverter.ToUInt16(pkt25_3, 10) == 41001 && pkt25_3[12] == 2, "20a item #1 at +10 = 41001 x2");
			Assert(BitConverter.ToUInt16(pkt25_3, 40) == 41002 && pkt25_3[42] == 3, "20a item #2 at +40 = 41002 x3");
			Assert(BitConverter.ToUInt16(pkt25_3, 70) == 43002 && pkt25_3[72] == 1, "20a item #3 at +70 = 43002 x1");
			Assert(TradeManager.SubmitOffer(p2, 0, new List<TradeOfferItem>(), out t20Msg), "20a p2 SubmitOffer");
			Assert(TradeManager.ConfirmTrade(p1, out t20Msg) && TradeManager.ConfirmTrade(p2, out t20Msg), "20a ConfirmTrade");
			Assert(p2.Inv.ContainsItem(41001) && p2.Inv.ContainsItem(41002) && p2.Inv.ContainsItem(43002), "20a p2 received all 3 traded items");

			// 20b. Party 2-player battle AC 11,250 self-first + FinishBattle exit ordering
			Assert(PartyManager.Invite(p1, p2, out t20Msg) && PartyManager.AcceptInvite(p2, cid1, out t20Msg), "20b Formed 2-player party");
			p1.CurMap = gm11016;
			p2.CurMap = gm11016;
			PetData pet20 = PetHelper.CreateByNpcId(14162, 5);
			p2.AddPet(pet20, false);
			p2.SetActivePet(pet20.Slot, false);
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);
			Assert(BattleManager.StartWildBattle(p1, mobs16, 140), "20b Started co-op battle");
			List<byte[]> p1InitPkts = DrainOutgoingPackets(p1);
			List<byte[]> p2InitPkts = DrainOutgoingPackets(p2);
			byte[] p1_250 = null, p2_250 = null;
			for (int i = 0; i < p1InitPkts.Count; i++) if (p1InitPkts[i].Length >= 40 && p1InitPkts[i][4] == 11 && p1InitPkts[i][5] == 250) p1_250 = p1InitPkts[i];
			for (int i = 0; i < p2InitPkts.Count; i++) if (p2InitPkts[i].Length >= 40 && p2InitPkts[i][4] == 11 && p2InitPkts[i][5] == 250) p2_250 = p2InitPkts[i];
			Assert(p1_250 != null && BitConverter.ToUInt32(p1_250, 10) == cid1, "20b p1 AC 11,250 packs p1 FIRST");
			Assert(p2_250 != null && BitConverter.ToUInt32(p2_250, 10) == cid2, "20b p2 AC 11,250 packs p2 FIRST (slot 1)");
			Assert(p2_250[8 + 32 + 1] == (byte)eFighterType.Pet && BitConverter.ToUInt32(p2_250, 8 + 32 + 8) == cid2, "20b p2 active pet packed right after p2");
			// Finish battle via FinishBattle reflection & verify p2 receives 11,1(pet), 11,1(player), 11,0(p2) BEFORE any 11,0(p1)
			MethodInfo finishMi = typeof(BattleManager).GetMethod("FinishBattle", BindingFlags.Static | BindingFlags.NonPublic);
			object sessObj = typeof(BattleManager).GetField("_sessions", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
			object sessP2 = sessObj.GetType().GetProperty("Item").GetValue(sessObj, new object[] { cid2 });
			DrainOutgoingPackets(p2);
			finishMi.Invoke(null, new object[] { sessP2, true, false });
			List<byte[]> p2ExitPkts = DrainOutgoingPackets(p2);
			int idxPet11_1 = -1, idxSelf11_1 = -1, idxSelf11_0 = -1, idxOther11_0 = -1;
			for (int i = 0; i < p2ExitPkts.Count; i++)
			{
				byte[] b = p2ExitPkts[i];
				if (b.Length >= 8 && b[4] == 11 && b[5] == 1)
				{
					if (b[6] == 3) idxPet11_1 = i;
					else if (b[6] == 4) idxSelf11_1 = i;
				}
				else if (b.Length >= 10 && b[4] == 11 && b[5] == 0)
				{
					uint who = BitConverter.ToUInt32(b, 6);
					if (who == cid2 && idxSelf11_0 == -1) idxSelf11_0 = i;
					else if (who == cid1 && idxOther11_0 == -1) idxOther11_0 = i;
				}
			}
			Assert(idxPet11_1 >= 0 && idxSelf11_1 > idxPet11_1 && idxSelf11_0 > idxSelf11_1, "20b p2 received 11,1(pet) -> 11,1(self) -> 11,0(self)");
			Assert(idxOther11_0 == -1 || idxOther11_0 > idxSelf11_0, "20b p2 received own exit before any map broadcast of p1 11,0");
			BattleManager.ForceClear(cid1);
			BattleManager.ForceClear(cid2);
			PartyManager.Leave(p2);

			// 20c. eve.Emg TAIL[8] Map 12007 Battle Group 2 (17175 大變色龍, NOT 19051)
			EvBattleGroup bg12007_2 = EveEventLoader.GetBattleGroup(12007, 2);
			Assert(bg12007_2 != null && bg12007_2.mobNpcIds.Count > 0 && bg12007_2.mobNpcIds[0] == 17175, "20c Map 12007 BattleGroup #2 = 17175");
			EvNpc npc12007_1 = EveEventLoader.GetNpc(12007, 1);
			DrainOutgoingPackets(p1);
			MethodInfo startEvBatMi = typeof(Wonderland_Private_Server.ActionCodes.AC20).GetMethod("StartEventBattle", BindingFlags.Static | BindingFlags.NonPublic, null, new Type[] { typeof(Player), typeof(ushort), typeof(EvNpc), typeof(ushort), typeof(Action<Player, bool>) }, null);
			startEvBatMi.Invoke(null, new object[] { p1, (ushort)12007, npc12007_1, (ushort)2, null });
			List<byte[]> evBatPkts = DrainOutgoingPackets(p1);
			byte[] ev250 = null;
			for (int i = 0; i < evBatPkts.Count; i++) if (evBatPkts[i].Length >= 40 && evBatPkts[i][4] == 11 && evBatPkts[i][5] == 250) ev250 = evBatPkts[i];
			bool has17175 = false, has19051 = false;
			for (int off = 8; ev250 != null && off + 32 <= ev250.Length; off += 32)
			{
				if (ev250[off + 1] == (byte)eFighterType.Npc_Mob)
				{
					uint mid = BitConverter.ToUInt32(ev250, off + 2);
					if (mid == 17175) has17175 = true;
					if (mid == 19051) has19051 = true;
				}
			}
			Assert(has17175 && !has19051, "20c StartEventBattle spawned 17175 instead of prop 19051");
			BattleManager.ForceClear(cid1);

			// 20d. Map 12001 DOOR click=2 + silent branch chaining (Roca turn-in)
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.Inv.AddItem(30001, 1);
			p1.SetQuestFlag(13044, 3);
			if (!p1.HasPet(14162)) p1.AddPet(PetHelper.CreateByNpcId(14162, 12), false);
			GenericMap gm12001 = new GenericMap(12001);
			gm12001.Warp_In(TeleportType.Login, p1, new Game.Maps.WarpData { DstMap = 12001, DstX_Axis = 500, DstY_Axis = 400 }, 0);
			DrainOutgoingPackets(p1);
			Wonderland_Private_Server.ActionCodes.AC20 ac20 = new Wonderland_Private_Server.ActionCodes.AC20();
			byte[] door2Raw = new byte[8];
			door2Raw[0] = 244; door2Raw[1] = 68; door2Raw[2] = 4; door2Raw[3] = 0;
			door2Raw[4] = 20; door2Raw[5] = 8; door2Raw[6] = 2; door2Raw[7] = 0;
			RecievePacket door2Rp = new RecievePacket(door2Raw);
			door2Rp.Unpack8();
			ac20.ProcessPkt(p1, door2Rp);
			Assert(p1.CurMap != null && p1.CurMap.MapID == 12001, "20d Recv8(portal=2) on 12001 did NOT warp outside to 12000");
			Assert(p1.GetQuestFlag(13044) == 4 && !p1.HasPet(14162), "20d Silent SUB #1 advanced flag 13044=4 and removed Roca");
			bool wDlg20, wMenu20; int actIdx20;
			Assert(QuestEventEngine.GetSessionState(cid1, out wDlg20, out wMenu20, out actIdx20) && wDlg20, "20d Chained automatically to SUB #5 dialog (30665)");
			for (int guard = 0; guard < 10 && QuestEventEngine.OnDialogNext(p1); guard++) { }
			Assert(p1.GetQuestFlag(13044) == 5 && !p1.Inv.ContainsItem(30001), "20d Turn-in consumed 30001 and set flag 13044=5");

			// 20e. Workbench AC 64, 1 (recipeIdx=526 -> 38058)
			Compound2Recipe rec526 = Compound2DatLoader.GetByIndex(526);
			Assert(rec526 != null && rec526.OutputItemID == 38058, "20e Compound2DatLoader.GetByIndex(526) == 38058");
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.Inv.AddItem(43002, 1);
			p1.Inv.AddItem(45007, 1);
			p1.Tent.LoadItems(new List<TentItem>());
			typeof(Tent).GetMethod("EnsureStarterFacilities", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(p1.Tent, null);
			DrainOutgoingPackets(p1);
			Wonderland_Private_Server.ActionCodes.AC64 ac64 = new Wonderland_Private_Server.ActionCodes.AC64();
			byte[] craftRaw = new byte[] { 244,68, 26,0, 64,1, 1,0, 14,2, 1, 0,0,0, 0,0,0, 2, 3,1, 8,1, 0, 0,0, 0, 0,0,0,0 };
			RecievePacket craftRp = new RecievePacket(craftRaw);
			craftRp.Unpack8();
			ac64.ProcessPkt(p1, craftRp);
			Assert(p1.Inv.ContainsItem(38058) && !p1.Inv.ContainsItem(43002) && !p1.Inv.ContainsItem(45007), "20e AC 64,1 consumed mats and crafted 38058");
			List<byte[]> craftPkts = DrainOutgoingPackets(p1);
			bool has64_1 = false, has64_2 = false, has64_4 = false;
			for (int i = 0; i < craftPkts.Count; i++)
			{
				byte[] b = craftPkts[i];
				if (b.Length >= 6 && b[4] == 64)
				{
					if (b[5] == 1 && b.Length >= 13 && BitConverter.ToUInt16(b, 7) == 38058) has64_1 = true;
					else if (b[5] == 2) has64_2 = true;
					else if (b[5] == 4) has64_4 = true;
				}
			}
			Assert(has64_1 && has64_2 && has64_4, "20e AC 64,1 emitted S->C 64,1 + 64,2 + 64,4");
			// Insufficient materials -> S->C 64,11 unlock
			DrainOutgoingPackets(p1);
			RecievePacket craftFailRp = new RecievePacket(craftRaw);
			craftFailRp.Unpack8();
			ac64.ProcessPkt(p1, craftFailRp);
			List<byte[]> failPkts = DrainOutgoingPackets(p1);
			bool has64_11 = false;
			for (int i = 0; i < failPkts.Count; i++) if (failPkts[i].Length >= 6 && failPkts[i][4] == 64 && failPkts[i][5] == 11) has64_11 = true;
			Assert(has64_11, "20e Insufficient mats emitted S->C 64,11 unlock");
	}

}
