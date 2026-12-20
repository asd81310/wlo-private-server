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

	private static int FindAC27Reply(List<byte[]> pkts, byte sub)
	{
		if (pkts == null) return -1;
		for (int i = pkts.Count - 1; i >= 0; i--)
		{
			byte[] b = pkts[i];
			if (b != null && b.Length >= 7 && b[4] == 27 && b[5] == sub)
			{
				return b[6];
			}
		}
		return -1;
	}

	private static bool HasPacket(List<byte[]> pkts, byte ac, byte sub)
	{
		if (pkts == null) return false;
		for (int i = 0; i < pkts.Count; i++)
		{
			byte[] b = pkts[i];
			if (b != null && b.Length >= 6 && b[4] == ac && b[5] == sub)
			{
				return true;
			}
		}
		return false;
	}

	private static void DispatchAC27(Wonderland_Private_Server.ActionCodes.AC27 ac27, Player p, byte[] raw)
	{
		RecievePacket rp = new RecievePacket(raw);
		rp.Unpack8(); // consume AC=27 like packet dispatcher
		ac27.ProcessPkt(p, rp);
	}

	public static void T64_Trade_NpcShopBuySellBoundsAndVehicleGuard(Phase4Ctx c)
	{
		Player p1 = c.P1; uint cid1 = c.Cid1; PhxItemDat itemDat = c.ItemDat;
		Console.WriteLine("[Test 64] AC27 NPC Shop Buy/Sell Bounds, Overflow, Gold Cap, Battle & Vehicle Guard");

		// Discover a real shop group & buyable/sellable item from loaded eve.Emg + Item.dat
		ushort shopMapId = 0;
		ushort shopGroupId = 0;
		ushort shopItemId = 0;
		uint buyPrice = 0;
		uint sellPrice = 0;
		ItemPriceInfo shopPriceInfo = null;

		FieldInfo mapsFi = typeof(EveEventLoader).GetField("_maps", BindingFlags.Static | BindingFlags.NonPublic);
		Dictionary<ushort, EvMap> eveMaps = (mapsFi != null) ? (Dictionary<ushort, EvMap>)mapsFi.GetValue(null) : null;
		if (eveMaps != null)
		{
			foreach (KeyValuePair<ushort, EvMap> kv in eveMaps)
			{
				EvMap evMap = kv.Value;
				if (evMap == null || evMap.shops == null) continue;
				for (int si = 0; si < evMap.shops.Count && shopItemId == 0; si++)
				{
					EvShopGroup sg = evMap.shops[si];
					if (sg == null || sg.kind < 2 || sg.clickId == 0 || sg.items == null) continue;
					foreach (KeyValuePair<byte, ushort> ikv in sg.items)
					{
						ushort iid = ikv.Value;
						if (iid == 0) continue;
						PhxItemInfo phx = itemDat.GetItemByID(iid);
						ItemPriceInfo pi = ItemDatLoader.Get(iid);
						Item chk = (phx != null && phx.ItemID == iid) ? new Item(phx) : null;
						if (chk != null && chk.Stackable && pi != null && pi.BuyPrice > 0 && pi.BuyPrice <= 50000 && pi.SellPrice > 0)
						{
							shopMapId = kv.Key;
							shopGroupId = sg.clickId;
							shopItemId = iid;
							buyPrice = pi.BuyPrice;
							sellPrice = pi.SellPrice;
							shopPriceInfo = pi;
							break;
						}
					}
				}
				if (shopItemId != 0) break;
			}
		}
		Assert(shopItemId != 0 && shopPriceInfo != null, "64.0 Found real NPC shop item in eve.Emg + Item.dat");

		Wonderland_Private_Server.ActionCodes.AC27 ac27 = new Wonderland_Private_Server.ActionCodes.AC27();
		p1.CurMap = new GenericMap(shopMapId);
		FieldInfo lastShopGroupFi = typeof(Wonderland_Private_Server.ActionCodes.AC20).GetField("_lastShopGroupId", BindingFlags.Static | BindingFlags.NonPublic);
		Assert(lastShopGroupFi != null, "64.0 Located AC20._lastShopGroupId");
		object shopGroupDict = lastShopGroupFi.GetValue(null);
		shopGroupDict.GetType().GetProperty("Item").SetValue(shopGroupDict, shopGroupId, new object[] { cid1 });

		byte idLo = (byte)(shopItemId & 0xFF);
		byte idHi = (byte)((shopItemId >> 8) & 0xFF);

		try
		{
			// 64a. Normal Buy (AC 27,1) & Normal Sell (AC 27,2)
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			uint startGold = buyPrice * 2u + 500u;
			p1.SetGold((int)startGold);
			DrainOutgoingPackets(p1);
			DispatchAC27(ac27, p1, new byte[] { 244, 68, 6, 0, 27, 1, 1, idLo, idHi, 2 });
			List<byte[]> buyOkPkts = DrainOutgoingPackets(p1);
			Assert(FindAC27Reply(buyOkPkts, 1) == 0, "64a Normal buy returned AC 27,1,0");
			Assert(p1.Gold == startGold - buyPrice * 2u, "64a Gold deducted accurately after normal buy");
			byte boughtSlot = 0;
			Assert(p1.Inv.ContainsItem(shopItemId, out boughtSlot) && p1.Inv[boughtSlot].Ammt == 2,
				"64a Bought item x2 placed in bag");

			uint goldBeforeSell = p1.Gold;
			DrainOutgoingPackets(p1);
			DispatchAC27(ac27, p1, new byte[] { 244, 68, 4, 0, 27, 2, boughtSlot, 0 });
			List<byte[]> sellOkPkts = DrainOutgoingPackets(p1);
			Assert(FindAC27Reply(sellOkPkts, 2) == 0, "64a Normal sell returned AC 27,2,0");
			Assert(p1.Gold == goldBeforeSell + sellPrice * 2u, "64a Gold increased accurately after normal sell");
			Assert(p1.Inv[boughtSlot].ItemID == 0, "64a Sold slot cleared");

			// 64a2. Multi-slot Parent root resolution on Sell
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			PhxItemInfo shopPhx = itemDat.GetItemByID(shopItemId);
			InvItem parentItem = new InvItem();
			parentItem.CopyFrom(shopPhx);
			parentItem.Ammt = 1;
			p1.Inv.AddItem(parentItem, 1, false);
			p1.Inv[2].Clear();
			p1.Inv[2].Parent = 1;
			uint goldBeforeParentSell = p1.Gold;
			DrainOutgoingPackets(p1);
			DispatchAC27(ac27, p1, new byte[] { 244, 68, 4, 0, 27, 2, 2, 0 });
			List<byte[]> parentSellPkts = DrainOutgoingPackets(p1);
			Assert(FindAC27Reply(parentSellPkts, 2) == 0, "64a2 Selling child cell resolved Parent root slot and succeeded");
			Assert(p1.Gold == goldBeforeParentSell + sellPrice, "64a2 Gold credited for Parent root item");
			Assert(p1.Inv[1].ItemID == 0 && p1.Inv[2].Parent == 0, "64a2 Root and child cells cleared");

			// 64b. Zero quantity / over-stack quantity (qty=0, qty=51)
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.SetGold((int)startGold);
			DrainOutgoingPackets(p1);
			DispatchAC27(ac27, p1, new byte[] { 244, 68, 6, 0, 27, 1, 1, idLo, idHi, 0 });
			Assert(FindAC27Reply(DrainOutgoingPackets(p1), 1) == 1 && p1.Gold == startGold && !p1.Inv.ContainsItem(shopItemId),
				"64b qty=0 buy rejected with AC 27,1,1 and no state change");

			DrainOutgoingPackets(p1);
			DispatchAC27(ac27, p1, new byte[] { 244, 68, 6, 0, 27, 1, 1, idLo, idHi, 51 });
			Assert(FindAC27Reply(DrainOutgoingPackets(p1), 1) == 1 && p1.Gold == startGold && !p1.Inv.ContainsItem(shopItemId),
				"64b qty=51 (over stack limit) buy rejected with AC 27,1,1 and no state change");

			// 64c. Insufficient gold & long price overflow protection (int/uint overflow)
			uint lowGold = (buyPrice > 1u) ? (buyPrice - 1u) : 0u;
			p1.SetGold((int)lowGold);
			DrainOutgoingPackets(p1);
			DispatchAC27(ac27, p1, new byte[] { 244, 68, 6, 0, 27, 1, 1, idLo, idHi, 1 });
			Assert(FindAC27Reply(DrainOutgoingPackets(p1), 1) == 2 && p1.Gold == lowGold && !p1.Inv.ContainsItem(shopItemId),
				"64c Insufficient gold rejected with AC 27,1,2");

			uint origBuyPrice = shopPriceInfo.BuyPrice;
			try
			{
				// 100,000,000 * 50 = 5,000,000,000 -> overflows both int32 and uint32
				shopPriceInfo.BuyPrice = 100000000u;
				p1.SetGold(999999);
				DrainOutgoingPackets(p1);
				DispatchAC27(ac27, p1, new byte[] { 244, 68, 6, 0, 27, 1, 1, idLo, idHi, 50 });
				Assert(FindAC27Reply(DrainOutgoingPackets(p1), 1) == 2 && p1.Gold == 999999u && !p1.Inv.ContainsItem(shopItemId),
					"64c Price overflow (100M * 50) safely computed in long and rejected with AC 27,1,2");
			}
			finally
			{
				shopPriceInfo.BuyPrice = origBuyPrice;
			}

			// 64d. Full bag buy MUST NOT deduct gold
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			ushort fillerId = (shopItemId == 41001) ? (ushort)41002 : (ushort)41001;
			PhxItemInfo fillerPhx = itemDat.GetItemByID(fillerId);
			if (fillerPhx == null) { fillerPhx = new PhxItemInfo(); fillerPhx.ItemID = fillerId; }
			for (byte s = 1; s <= 50; s++)
			{
				InvItem filler = new InvItem();
				filler.CopyFrom(fillerPhx);
				filler.Ammt = 1;
				p1.Inv.AddItem(filler, s, false);
			}
			p1.SetGold((int)startGold);
			DrainOutgoingPackets(p1);
			DispatchAC27(ac27, p1, new byte[] { 244, 68, 6, 0, 27, 1, 1, idLo, idHi, 1 });
			List<byte[]> fullBagPkts = DrainOutgoingPackets(p1);
			Assert(FindAC27Reply(fullBagPkts, 1) == 3, "64d Full bag buy rejected with AC 27,1,3");
			Assert(p1.Gold == startGold && !HasPacket(fullBagPkts, 26, 2),
				"64d Full bag buy did NOT deduct gold or emit AC 26,2");

			// 64e. 999,999 Gold Cap Sell Protection (must not eat item)
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			InvItem capSellItem = new InvItem();
			capSellItem.CopyFrom(shopPhx);
			capSellItem.Ammt = 1;
			p1.Inv.AddItem(capSellItem, 1, false);
			p1.SetGold(999999);
			DrainOutgoingPackets(p1);
			DispatchAC27(ac27, p1, new byte[] { 244, 68, 4, 0, 27, 2, 1, 0 });
			Assert(FindAC27Reply(DrainOutgoingPackets(p1), 2) == 1, "64e Sell exceeding 999,999 cap rejected with AC 27,2,1");
			Assert(p1.Gold == 999999u && p1.Inv[1].ItemID == shopItemId && p1.Inv[1].Ammt == 1,
				"64e Gold cap rejection kept gold at 999,999 and did NOT eat item");

			// 64f. Mounted Vehicle Capsule Anti-Accidental-Sell Guard
			if (TrafficDatLoader.Count == 0)
			{
				TrafficDatLoader.Load(Path.Combine(SrvDir, "Data", "TrafficSetting.txt"));
			}
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.SetGold(1000);
			PhxItemInfo capInfo = itemDat.GetItemByID(48061);
			if (capInfo == null) { capInfo = new PhxItemInfo(); capInfo.ItemID = 48061; }
			InvItem capMounted = new InvItem();
			capMounted.CopyFrom(capInfo);
			capMounted.Ammt = 1;
			p1.Inv.AddItem(capMounted, 1, false);

			InvItem capSpare = new InvItem();
			capSpare.CopyFrom(capInfo);
			capSpare.Ammt = 1;
			p1.Inv.AddItem(capSpare, 26, false);

			ItemPriceInfo capPrice = ItemDatLoader.Get(48061);
			uint origCapSell = (capPrice != null) ? capPrice.SellPrice : 0u;
			if (capPrice != null && capPrice.SellPrice == 0u)
			{
				capPrice.SellPrice = 100u;
			}
			try
			{
				Wonderland_Private_Server.ActionCodes.AC15 ac15 = new Wonderland_Private_Server.ActionCodes.AC15();
				byte[] veh48044 = BitConverter.GetBytes((ushort)48044);
				RecievePacket mountCap = new RecievePacket(new byte[] { 244, 68, 5, 0, 15, 9, 1, veh48044[0], veh48044[1] });
				mountCap.Unpack8();
				ac15.ProcessPkt(p1, mountCap);
				Assert(p1.ActiveVehicleId == 48044 && p1.ActiveVehicleItemId == 48061 && p1.ActiveVehicleSlot == 1,
					"64f Mounted vehicle capsule 48061 -> 48044 at slot 1");

				// Selling mounted capsule at slot 1 must be rejected
				DrainOutgoingPackets(p1);
				DispatchAC27(ac27, p1, new byte[] { 244, 68, 4, 0, 27, 2, 1, 0 });
				Assert(FindAC27Reply(DrainOutgoingPackets(p1), 2) == 2 && p1.Inv[1].ItemID == 48061 && p1.ActiveVehicleId == 48044 && p1.Gold == 1000u,
					"64f Selling mounted capsule in slot 1 rejected; item & mount intact");

				// Selling unmounted spare capsule at slot 26 must succeed while slot 1 stays mounted
				DrainOutgoingPackets(p1);
				DispatchAC27(ac27, p1, new byte[] { 244, 68, 4, 0, 27, 2, 26, 0 });
				Assert(FindAC27Reply(DrainOutgoingPackets(p1), 2) == 0 && p1.Inv[26].ItemID == 0 && p1.ActiveVehicleId == 48044 && p1.Inv[1].ItemID == 48061,
					"64f Selling unmounted spare capsule in slot 26 succeeded while slot 1 remained mounted");

				// Move mounted capsule from slot 1 to slot 36 (ActiveVehicleSlot becomes stale 1, ItemID 48061 != ActiveVehicleId 48044)
				p1.Inv.MoveItem(1, 36, 1);
				Assert(p1.Inv[1].ItemID == 0 && p1.Inv[36].ItemID == 48061, "64f Moved mounted capsule to slot 36");
				uint goldBeforeMovedSell = p1.Gold;
				DrainOutgoingPackets(p1);
				DispatchAC27(ac27, p1, new byte[] { 244, 68, 4, 0, 27, 2, 36, 0 });
				Assert(FindAC27Reply(DrainOutgoingPackets(p1), 2) == 2 && p1.Inv[36].ItemID == 48061 && p1.ActiveVehicleId == 48044 && p1.Gold == goldBeforeMovedSell,
					"64f Selling moved mounted capsule in slot 36 rejected via MatchesVehicleItem/ResolveVehicleIdFunc");

				// Dismount -> now selling slot 36 succeeds
				p1.DismountVehicle(false);
				Assert(p1.ActiveVehicleId == 0, "64f Dismounted vehicle");
				DrainOutgoingPackets(p1);
				DispatchAC27(ac27, p1, new byte[] { 244, 68, 4, 0, 27, 2, 36, 0 });
				Assert(FindAC27Reply(DrainOutgoingPackets(p1), 2) == 0 && p1.Inv[36].ItemID == 0,
					"64f After dismount, selling capsule in slot 36 succeeded");
			}
			finally
			{
				if (p1.ActiveVehicleId != 0) p1.DismountVehicle(false);
				if (capPrice != null) capPrice.SellPrice = origCapSell;
			}

			// 64g. In-Battle Guard (Buy & Sell blocked cleanly without lingering lock)
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			InvItem batSellItem = new InvItem();
			batSellItem.CopyFrom(shopPhx);
			batSellItem.Ammt = 1;
			p1.Inv.AddItem(batSellItem, 1, false);
			p1.SetGold((int)startGold);
			List<NpcInfo> mobs64 = new List<NpcInfo>();
			NpcInfo m64 = NpcDatLoader.Get(17003);
			if (m64 == null) { m64 = new NpcInfo { NpcID = 17003, Name = "Slime", Level = 1, HP = 40, SP = 10 }; }
			mobs64.Add(m64);
			Assert(BattleManager.StartWildBattle(p1, mobs64, 140), "64g Started battle for in-battle shop guard");
			try
			{
				DrainOutgoingPackets(p1);
				DispatchAC27(ac27, p1, new byte[] { 244, 68, 6, 0, 27, 1, 1, idLo, idHi, 1 });
				Assert(FindAC27Reply(DrainOutgoingPackets(p1), 1) == 1 && p1.Gold == startGold,
					"64g Buy blocked during battle with AC 27,1,1");

				DrainOutgoingPackets(p1);
				DispatchAC27(ac27, p1, new byte[] { 244, 68, 4, 0, 27, 2, 1, 0 });
				Assert(FindAC27Reply(DrainOutgoingPackets(p1), 2) == 4 && p1.Inv[1].ItemID == shopItemId && p1.Gold == startGold,
					"64g Sell blocked during battle with AC 27,2,4");
			}
			finally
			{
				BattleManager.ForceClear(cid1);
			}

			// 64h. Truncated & out-of-range packets safety
			DrainOutgoingPackets(p1);
			DispatchAC27(ac27, p1, new byte[] { 244, 68, 1, 0, 27 }); // missing subcode
			DispatchAC27(ac27, p1, new byte[] { 244, 68, 2, 0, 27, 1 }); // buy empty payload
			Assert(FindAC27Reply(DrainOutgoingPackets(p1), 1) == 1, "64h Truncated buy (empty) replied AC 27,1,1");

			DrainOutgoingPackets(p1);
			DispatchAC27(ac27, p1, new byte[] { 244, 68, 3, 0, 27, 1, 1 }); // buy 1-byte truncated
			Assert(FindAC27Reply(DrainOutgoingPackets(p1), 1) == 1, "64h Truncated buy (1 byte) replied AC 27,1,1");

			DrainOutgoingPackets(p1);
			DispatchAC27(ac27, p1, new byte[] { 244, 68, 2, 0, 27, 2 }); // sell empty payload
			Assert(FindAC27Reply(DrainOutgoingPackets(p1), 2) == 4, "64h Truncated sell (empty) replied AC 27,2,4");

			DrainOutgoingPackets(p1);
			DispatchAC27(ac27, p1, new byte[] { 244, 68, 3, 0, 27, 2, 1 }); // sell missing tail flag
			Assert(FindAC27Reply(DrainOutgoingPackets(p1), 2) == 4, "64h Truncated sell (missing flag) replied AC 27,2,4");

			DrainOutgoingPackets(p1);
			DispatchAC27(ac27, p1, new byte[] { 244, 68, 4, 0, 27, 2, 0, 0 }); // slot 0 out of range
			Assert(FindAC27Reply(DrainOutgoingPackets(p1), 2) == 4, "64h Sell slot=0 rejected with AC 27,2,4");

			DrainOutgoingPackets(p1);
			DispatchAC27(ac27, p1, new byte[] { 244, 68, 4, 0, 27, 2, 51, 0 }); // slot 51 out of range
			Assert(FindAC27Reply(DrainOutgoingPackets(p1), 2) == 4, "64h Sell slot=51 rejected with AC 27,2,4");
		}
		finally
		{
			Wonderland_Private_Server.ActionCodes.AC20.CleanupPlayer(cid1);
			BattleManager.ForceClear(cid1);
		}
	}

	public static void T242_TradeShopStorageCrafting_AsymmetryAudit(Phase4Ctx c)
	{
		Console.WriteLine("[T242] Trade/Shop/Storage/Crafting Packet Asymmetry Audit");
		Player p1 = c.P1, p2 = c.P2;
		uint cid1 = c.Cid1, cid2 = c.Cid2;
		string msg;
		try
		{
			ClearBag(p1);
			ClearBag(p2);
			for (byte s = 1; s <= 50; s++) p1.Storage[s].Clear();

			// (a) TradeManager.SubmitOffer packs enhanceable saddle 25535 Forge into tail[22]
			{
				PhxItemInfo sadInfo = c.ItemDat.GetItemByID(25535) ?? new PhxItemInfo { ItemID = 25535, cellwidth = 1, cellheight = 1 };
				p1.Inv[1].CopyFrom(sadInfo);
				p1.Inv[1].Ammt = 1;
				p1.Inv[1].Forge = 7;
				Assert(TradeManager.RequestTrade(p1, p2, out msg), "T242a RequestTrade");
				DrainOutgoingPackets(p2);
				List<TradeOfferItem> offers = new List<TradeOfferItem>();
				TradeOfferItem oi = new TradeOfferItem();
				oi.InvSlot = 1;
				oi.Qty = 1;
				offers.Add(oi);
				Assert(TradeManager.SubmitOffer(p1, 0, offers, out msg), "T242a SubmitOffer saddle");
				List<byte[]> p2Pkts = DrainOutgoingPackets(p2);
				bool saddleByteOk = false;
				for (int i = 0; i < p2Pkts.Count; i++)
				{
					byte[] b = p2Pkts[i];
					// [4]=25, [5]=3, [6..9]=gold, [10..11]=itemId, [12]=qty, [13]=dmg, [14..39]=tail26
					if (b != null && b.Length >= 40 && b[4] == 25 && b[5] == 3
						&& BitConverter.ToUInt16(b, 10) == 25535 && b[14 + 22] == 7 && b[14 + 18] == 0)
					{
						saddleByteOk = true;
					}
				}
				Assert(saddleByteOk, "T242a S->C AC 25,3 encoded saddle 25535 Forge=7 at tail[22]");
				TradeManager.CancelTrade(p1);
			}

			// (b) TradeManager.ConfirmTrade silent rollback on full bag (zero spurious 23,9 / 23,6, exact slot preserved)
			{
				ClearBag(p1);
				ClearBag(p2);
				PhxItemInfo eqInfo = c.ItemDat.GetItemByID(10002) ?? new PhxItemInfo { ItemID = 10002, cellwidth = 1, cellheight = 1 };
				p1.Inv[7].CopyFrom(eqInfo);
				p1.Inv[7].Ammt = 1;
				for (byte s = 1; s <= 50; s++)
				{
					p2.Inv[s].CopyFrom(eqInfo);
					p2.Inv[s].Ammt = 1;
				}
				Assert(TradeManager.RequestTrade(p1, p2, out msg), "T242b RequestTrade");
				List<TradeOfferItem> offersA = new List<TradeOfferItem>();
				TradeOfferItem oi = new TradeOfferItem();
				oi.InvSlot = 7;
				oi.Qty = 1;
				offersA.Add(oi);
				Assert(TradeManager.SubmitOffer(p1, 0, offersA, out msg), "T242b p1 SubmitOffer");
				Assert(TradeManager.SubmitOffer(p2, 0, new List<TradeOfferItem>(), out msg), "T242b p2 SubmitOffer");
				DrainOutgoingPackets(p1);
				DrainOutgoingPackets(p2);
				Assert(TradeManager.ConfirmTrade(p1, out msg), "T242b p1 confirm");
				Assert(!TradeManager.ConfirmTrade(p2, out msg), "T242b p2 confirm rejected due to full bag");
				List<byte[]> p1Roll = DrainOutgoingPackets(p1);
				List<byte[]> p2Roll = DrainOutgoingPackets(p2);
				bool spuriousInv = false, p1GotCancel7 = false, p2GotCancel7 = false;
				for (int i = 0; i < p1Roll.Count; i++)
				{
					byte[] b = p1Roll[i];
					if (b != null && b.Length >= 6 && b[4] == 23 && (b[5] == 6 || b[5] == 9)) spuriousInv = true;
					if (b != null && b.Length >= 7 && b[4] == 25 && b[5] == 2 && b[6] == 7) p1GotCancel7 = true;
				}
				for (int i = 0; i < p2Roll.Count; i++)
				{
					byte[] b = p2Roll[i];
					if (b != null && b.Length >= 6 && b[4] == 23 && (b[5] == 6 || b[5] == 9)) spuriousInv = true;
					if (b != null && b.Length >= 7 && b[4] == 25 && b[5] == 2 && b[6] == 7) p2GotCancel7 = true;
				}
				Assert(!spuriousInv, "T242b Rollback emitted zero spurious AC 23,6 / 23,9 packets");
				Assert(p1GotCancel7 && p2GotCancel7, "T242b Both sides received symmetric AC 25,2,7");
				Assert(p1.Inv[7].ItemID == 10002 && p1.Inv[7].Ammt == 1, "T242b p1 item restored to original slot 7");
				ClearBag(p1);
				ClearBag(p2);
			}

			// (c) AC27.SellSlots removes item (AC 23,9) BEFORE crediting gold (AC 26,2)
			{
				ClearBag(p1);
				p1.SetGold(100);
				Assert(p1.Inv.AddItem(10002, 1) > 0, "T242c Added 10002 to sell");
				byte sellSlot = 0;
				Assert(p1.Inv.ContainsItem(10002, out sellSlot), "T242c Found 10002 at slot " + sellSlot);
				DrainOutgoingPackets(p1);
				Wonderland_Private_Server.ActionCodes.AC27 ac27 = new Wonderland_Private_Server.ActionCodes.AC27();
				DispatchAC27(ac27, p1, new byte[] { 244, 68, 4, 0, 27, 2, sellSlot, 0 });
				List<byte[]> sellOut = DrainOutgoingPackets(p1);
				int idx23_9 = -1, idx26_4 = -1;
				for (int i = 0; i < sellOut.Count; i++)
				{
					byte[] b = sellOut[i];
					if (b != null && b.Length >= 6 && b[4] == 23 && b[5] == 9 && idx23_9 < 0) idx23_9 = i;
					if (b != null && b.Length >= 6 && b[4] == 26 && b[5] == 4 && idx26_4 < 0) idx26_4 = i;
				}
				Assert(idx23_9 >= 0 && idx26_4 > idx23_9, "T242c AC27 sell emitted AC 23,9 before AC 26,4 (" + idx23_9 + " < " + idx26_4 + ")");
				Assert(!p1.Inv.ContainsItem(10002) && p1.Gold > 100, "T242c AC27 sell removed item and credited gold");
			}

			// (d) AC30 full-bag TransferStorageToBag guard & saddle tail[22] in SendStorageItems
			{
				ClearBag(p1);
				for (byte s = 1; s <= 50; s++) p1.Storage[s].Clear();
				PhxItemInfo eqInfo = c.ItemDat.GetItemByID(10002) ?? new PhxItemInfo { ItemID = 10002, cellwidth = 1, cellheight = 1 };
				for (byte s = 1; s <= 50; s++)
				{
					p1.Inv[s].CopyFrom(eqInfo);
					p1.Inv[s].Ammt = 1;
				}
				PhxItemInfo sadInfo = c.ItemDat.GetItemByID(25535) ?? new PhxItemInfo { ItemID = 25535, cellwidth = 1, cellheight = 1 };
				p1.Storage[1].CopyFrom(sadInfo);
				p1.Storage[1].Ammt = 1;
				p1.Storage[1].Forge = 5;
				Wonderland_Private_Server.ActionCodes.AC30 ac30 = new Wonderland_Private_Server.ActionCodes.AC30();
				DrainOutgoingPackets(p1);
				// C->S AC 30, 3, storSlot=1 (transfer storage -> bag) while bag is full
				RecievePacket wdPkt = MakeClientPacket(new byte[] { 30, 3, 1 });
				wdPkt.Unpack8();
				ac30.ProcessPkt(p1, wdPkt);
				Assert(p1.Storage[1].ItemID == 25535 && p1.Storage[1].Forge == 5,
					"T242d AC30 full-bag withdraw preserved storage item without loss");
				// Verify SendStorageItems encodes saddle Forge=5 at tail[22]
				DrainOutgoingPackets(p1);
				MethodInfo miSendStor = typeof(Wonderland_Private_Server.ActionCodes.AC30).GetMethod("SendStorageItems", BindingFlags.NonPublic | BindingFlags.Static);
				miSendStor.Invoke(null, new object[] { p1 });
				List<byte[]> storOut = DrainOutgoingPackets(p1);
				bool storSaddleOk = false;
				for (int i = 0; i < storOut.Count; i++)
				{
					byte[] b = storOut[i];
					// [4]=30, [5]=1, [6]=slot, [7..8]=itemId, [9]=ammt, [10]=dmg, [11..36]=tail26
					if (b != null && b.Length >= 37 && b[4] == 30 && b[5] == 1
						&& BitConverter.ToUInt16(b, 7) == 25535 && b[11 + 22] == 5 && b[11 + 18] == 0)
					{
						storSaddleOk = true;
					}
				}
				Assert(storSaddleOk, "T242d AC30 SendStorageItems encoded saddle 25535 Forge=5 at tail[22]");
				ClearBag(p1);
				for (byte s = 1; s <= 50; s++) p1.Storage[s].Clear();
			}

			// (e) AC64 case 3 (pause) and case 4 (cancel) emit AC 64,11 unlock
			{
				Wonderland_Private_Server.ActionCodes.AC64 ac64 = new Wonderland_Private_Server.ActionCodes.AC64();
				DrainOutgoingPackets(p1);
				RecievePacket p3 = MakeClientPacket(new byte[] { 64, 3, 1 });
				p3.Unpack8();
				ac64.ProcessPkt(p1, p3);
				List<byte[]> out3 = DrainOutgoingPackets(p1);
				bool got64_11_a = false;
				for (int i = 0; i < out3.Count; i++)
				{
					byte[] b = out3[i];
					if (b != null && b.Length >= 6 && b[4] == 64 && b[5] == 11) got64_11_a = true;
				}
				Assert(got64_11_a, "T242e AC64 case 3 emitted AC 64,11 unlock");

				DrainOutgoingPackets(p1);
				RecievePacket p4 = MakeClientPacket(new byte[] { 64, 4, 1 });
				p4.Unpack8();
				ac64.ProcessPkt(p1, p4);
				List<byte[]> out4 = DrainOutgoingPackets(p1);
				bool got64_11_b = false;
				for (int i = 0; i < out4.Count; i++)
				{
					byte[] b = out4[i];
					if (b != null && b.Length >= 6 && b[4] == 64 && b[5] == 11) got64_11_b = true;
				}
				Assert(got64_11_b, "T242e AC64 case 4 emitted AC 64,11 unlock");
			}
		}
		finally
		{
			TradeManager.CancelTrade(p1);
			TradeManager.CancelTrade(p2);
			ClearBag(p1);
			ClearBag(p2);
		}

		Console.WriteLine("  [PASS] T242_TradeShopStorageCrafting_AsymmetryAudit");
	}

}
