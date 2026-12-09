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
// Domain: Battle (tests run in original order; use dev.ps1 -TestFilter Battle)
static partial class Phase4Tests
{
	// Original [Test 5] (migrated from TestPhase4.cs)
	public static void T05_Battle_5(Phase4Ctx c)
	{
		Player p1 = c.P1, p2 = c.P2; uint cid1 = c.Cid1, cid2 = c.Cid2;
		CharacterDataBase cdb = c.Cdb; GameDataBase gdb = c.Gdb; PhxItemDat itemDat = c.ItemDat; GameMap sharedMap = c.Map; string msg;
		PetData loka = PetHelper.CreateByNpcId(14162); p1.AddPet(loka, false); p1.SetActivePet(loka.Slot, false);
			Console.WriteLine("[Test 5] Quest Warps & Battle Combo Attack (AC 50,1)");
			Assert(EveEventLoader.Load(Path.Combine(SrvDir, @"Data\eve.Emg")), "Loaded eve.Emg events");
			Assert(EveWarpLoader.Load(Path.Combine(SrvDir, @"Data\eve.Emg")), "Loaded eve.Emg warps");
			GenericMap gm10003 = new GenericMap(10003);
			Assert(gm10003.HasPortal(1), "GenericMap(10003).HasPortal(1) == true");
			Game.Maps.WarpData w10003 = EveWarpLoader.GetWarp(10003, 1);
			Assert(w10003 != null && w10003.DstMap == 11016, "EveWarpLoader(10003,1) -> 11016");

			EvNpc capNpc = EveEventLoader.GetNpc(10001, 10);
			Assert(capNpc != null && capNpc.npcId == 14003, "Found Captain NPC 14003 on map 10001");
			p1.CurMap = new GenericMap(10001);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 10001, 10, capNpc), "Captain StartNpcInteraction started");
			bool wd, wm;
			int actIdx;
			Assert(QuestEventEngine.GetSessionState(cid1, out wd, out wm, out actIdx) && wd && actIdx == 1,
				"Captain stopped at dialog #1 instead of instant-warping");
			Assert(QuestEventEngine.OnDialogNext(p1) && QuestEventEngine.GetSessionState(cid1, out wd, out wm, out actIdx) && wd && actIdx == 2,
				"Captain advanced to dialog #2");
			QuestEventEngine.ClearSession(cid1);

			EvNpc robNpc = EveEventLoader.GetNpc(10003, 1);
			Assert(robNpc != null && robNpc.npcId == 12032, "Found Robinson NPC 12032 on map 10003");
			p1.CurMap = gm10003;
			p1.SetQuestFlag(12040, 0);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 10003, 1, robNpc), "Robinson StartNpcInteraction started");
			Assert(QuestEventEngine.GetSessionState(cid1, out wd, out wm, out actIdx) && wd && actIdx == 1,
				"Robinson stopped at dialog #1 instead of instant-warping");
			QuestEventEngine.ClearSession(cid1);

			// Verify multi-block AC 50,1 packet format matching aLogin.exe 0x00786572..0x00786758
			List<BattleManager.ComboActionBlock> cBlocks = new List<BattleManager.ComboActionBlock>();
			BattleManager.ComboActionBlock cb1 = new BattleManager.ComboActionBlock();
			cb1.SrcX = 4; cb1.SrcY = 2; cb1.SkillId = 10001;
			BattleManager.BattleTargetResult ctr1 = new BattleManager.BattleTargetResult();
			ctr1.DstX = 1; ctr1.DstY = 2; ctr1.Hit = 1; ctr1.AtkType = 0;
			ctr1.Effects.Add(new BattleManager.BattleEffect(25, 120, 1));
			cb1.Targets.Add(ctr1);
			BattleManager.ComboActionBlock cb2 = new BattleManager.ComboActionBlock();
			cb2.SrcX = 3; cb2.SrcY = 2; cb2.SkillId = 10001;
			BattleManager.BattleTargetResult ctr2 = new BattleManager.BattleTargetResult();
			ctr2.DstX = 1; ctr2.DstY = 2; ctr2.Hit = 1; ctr2.AtkType = 0;
			ctr2.Effects.Add(new BattleManager.BattleEffect(25, 95, 1));
			cb2.Targets.Add(ctr2);
			cBlocks.Add(cb1);
			cBlocks.Add(cb2);
			byte[] comboBytes = BattleManager.BuildComboActionPacket(cBlocks).Buffer;
			int b0Len = comboBytes[6] | (comboBytes[7] << 8);
			int b1Off = 6 + 2 + b0Len;
			int b1Len = comboBytes[b1Off] | (comboBytes[b1Off + 1] << 8);
			Assert(comboBytes[4] == 50 && comboBytes[5] == 1 && b0Len == 17 && b1Len == 17 &&
				comboBytes[b1Off + 2] == 3 && comboBytes[b1Off + 3] == 2 && comboBytes.Length == b1Off + 2 + b1Len,
				"BuildComboActionPacket packed 2 attacker blocks inside single AC 50,1 (len=" + comboBytes.Length + ")");

			// Verify Player + Pet targeting same mob trigger combo in single round dispatch
			p1.CurMap = sharedMap;
			p1.FillHP();
			p1.FillSP();
			loka.CurHP = loka.FullHP;
			p1.SetBaseStat((byte)28, (ushort)20); // keep hits gentle so mob survives or finishes cleanly
			p1.SetBaseStat((byte)30, (ushort)20); // SPD close to Loka so combo triggers
			NpcInfo comboMob = new NpcInfo();
			comboMob.NpcID = 17001;
			comboMob.Name = "ComboDummy";
			comboMob.Level = 5;
			comboMob.HP = 5000;
			comboMob.SP = 10;
			comboMob.STR = 1;
			comboMob.CON = 1;
			comboMob.AGI = 1;
			List<NpcInfo> comboList = new List<NpcInfo>();
			comboList.Add(comboMob);
			Assert(BattleManager.StartWildBattle(p1, comboList, 140), "Combo battle started");
			// Measure solo damage baseline via BuildCombo/Resolve vs combined hit:
			// Submit both player (4,2)->(1,2) and pet (3,2)->(1,2) actions
			BattleManager.OnPlayerAction(p1, 4, 2, 1, 2, 10001);
			BattleManager.OnPlayerAction(p1, 3, 2, 1, 2, 10001);
			// Verify Player + Pet executed together in ONE combo TurnGroup (only 1 Mob turn remains in TurnQueue)
			object sessDict = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
			object[] tArgs = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, tArgs) && tArgs[1] != null, "Retrieved active combo BattleSession");
			object sess = tArgs[1];
			object tq = sess.GetType().GetField("TurnQueue").GetValue(sess);
			int qRem = (int)tq.GetType().GetProperty("Count").GetValue(tq, null);
			List<Game.Battle.MobFighter> mobsList = (List<Game.Battle.MobFighter>)sess.GetType().GetField("Mobs").GetValue(sess);
			int mobHpAfter = mobsList[0].CurHP;
			Assert(qRem == 1 && mobHpAfter < 5000,
				"Player + Pet dispatched as single Combo TurnGroup (remainingQueue=" + qRem + ", mobHP=" + mobHpAfter + "/5000)");
			BattleManager.ForceClear(cid1);
			Assert(!BattleManager.IsInBattle(cid1), "Combo battle cleaned up");
	}

	// Original [Test 9] (migrated from TestPhase4.cs)
	public static void T09_Battle_9(Phase4Ctx c)
	{
		Player p1 = c.P1, p2 = c.P2; uint cid1 = c.Cid1, cid2 = c.Cid2;
		CharacterDataBase cdb = c.Cdb; GameDataBase gdb = c.Gdb; PhxItemDat itemDat = c.ItemDat; GameMap sharedMap = c.Map; string msg;
		PetData loka = PetHelper.CreateByNpcId(14162); p1.AddPet(loka, false); p1.SetActivePet(loka.Slot, false);
		p1.CurMap = sharedMap; p1.FillHP(); p1.FillSP(); loka.CurHP = loka.FullHP; p1.SetBaseStat((byte)28, (ushort)20); p1.SetBaseStat((byte)30, (ushort)20);
		NpcInfo comboMob = new NpcInfo(); comboMob.NpcID = 17001; comboMob.Name = "ComboDummy"; comboMob.Level = 5; comboMob.HP = 5000; comboMob.SP = 10; comboMob.STR = 1; comboMob.CON = 1; comboMob.AGI = 1;
		List<NpcInfo> comboList = new List<NpcInfo>(); comboList.Add(comboMob);
		object sessDict = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
			Console.WriteLine("[Test 9] In-Battle Pet Deploy (AC 19,1) & Rest (AC 19,2)");
			p1.SetActivePet(0, false); // enter battle with pet resting
			PetData testPet9 = p1.GetPet(1);
			Assert(testPet9 != null, "Player has pet in slot 1 for battle switch test");
			testPet9.CurHP = Math.Max(50, testPet9.FullHP);
			p1.CurHP = p1.FullHP;
			Assert(BattleManager.StartWildBattle(p1, comboList, 140), "Started battle with pet resting");
			DrainOutgoingPackets(p1);

			// 9a. Deploy pet mid-battle via AC 19, sub 1 -> should emit AC 11,5 (31-byte pet entry) and advance round (not deadlock!)
			Wonderland_Private_Server.ActionCodes.AC19 ac19 = new Wonderland_Private_Server.ActionCodes.AC19();
			byte[] npcBytes = BitConverter.GetBytes((uint)testPet9.NpcID);
			RecievePacket depPkt = new RecievePacket(new byte[] { 244, 68, 6, 0, 19, 1, npcBytes[0], npcBytes[1], npcBytes[2], npcBytes[3] });
			depPkt.Unpack8();
			ac19.ProcessPkt(p1, depPkt);
			List<byte[]> depOut = DrainOutgoingPackets(p1);
			bool sawSpawn11_5 = false;
			bool sawAction50_1 = false;
			for (int i = 0; i < depOut.Count; i++)
			{
				byte[] b = depOut[i];
				// Header 4 bytes + AC(11) + sub(5) + battleType(3) + 31 bytes = 38 bytes
				if (b.Length == 38 && b[4] == 11 && b[5] == 5 && b[7] == 4 && BitConverter.ToUInt32(b, 8) == testPet9.NpcID)
				{
					sawSpawn11_5 = true;
				}
				if (b.Length >= 6 && b[4] == 50 && b[5] == 1) sawAction50_1 = true;
			}
			Assert(sawSpawn11_5, "In-battle AC 19,1 emitted AC 11,5 (31-byte pet SupportRoleInfo)");
			Assert(sawAction50_1, "In-battle AC 19,1 resolved round (mob acted) without deadlocking");

			// Reset session to WaitingForAction for next round
			object[] tryArgs9 = new object[] { cid1, null };
			if ((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, tryArgs9))
			{
				object bs = tryArgs9[1];
				bs.GetType().GetField("WaitingForAnim").SetValue(bs, false);
				bs.GetType().GetField("WaitingForAction").SetValue(bs, true);
				bs.GetType().GetField("PendingPlayerCmd").SetValue(bs, null);
				bs.GetType().GetField("PendingPetCmd").SetValue(bs, null);
				object partsObj = bs.GetType().GetField("Participants").GetValue(bs);
				System.Collections.IList partsList = (System.Collections.IList)partsObj;
				object part0 = partsList[0];
				part0.GetType().GetField("PendingPlayerCmd").SetValue(part0, null);
				part0.GetType().GetField("PendingPetCmd").SetValue(part0, null);
			}
			DrainOutgoingPackets(p1);

			// 9b. Rest pet mid-battle via AC 19, sub 2 -> should emit AC 11,1 (remove pet at 3,2) and resolve round cleanly
			RecievePacket restPkt = new RecievePacket(new byte[] { 244, 68, 2, 0, 19, 2 });
			restPkt.Unpack8();
			ac19.ProcessPkt(p1, restPkt);
			List<byte[]> restOut = DrainOutgoingPackets(p1);
			bool sawRem11_1 = false;
			bool sawRestRound = false;
			for (int i = 0; i < restOut.Count; i++)
			{
				byte[] b = restOut[i];
				if (b.Length >= 8 && b[4] == 11 && b[5] == 1 && b[6] == 3 && b[7] == 2) sawRem11_1 = true;
				if (b.Length >= 6 && b[4] == 50 && b[5] == 1) sawRestRound = true;
			}
			Assert(sawRem11_1, "In-battle AC 19,2 emitted AC 11,1 (remove pet from grid 3,2)");
			Assert(sawRestRound, "In-battle AC 19,2 resolved round without deadlocking");
			BattleManager.ForceClear(cid1);
			DrainOutgoingPackets(p1);
	}

	// Original [Test 16] (migrated from TestPhase4.cs)
	public static void T16_Battle_16(Phase4Ctx c)
	{
		Player p1 = c.P1, p2 = c.P2; uint cid1 = c.Cid1, cid2 = c.Cid2;
		CharacterDataBase cdb = c.Cdb; GameDataBase gdb = c.Gdb; PhxItemDat itemDat = c.ItemDat; GameMap sharedMap = c.Map; string msg;
		GenericMap gm11016 = new GenericMap(11016);
			Console.WriteLine("[Test 16] Co-op Battle AC 11,250, Trade AC 25,2 1B Slots, Ground Item Hide");
			// 16a. Co-op battle: verify every 32B fighter entry in AC 11,250 starts with battleType=3
			string b16Msg;
			Assert(PartyManager.Invite(p1, p2, out b16Msg) && PartyManager.AcceptInvite(p2, cid1, out b16Msg), "Formed 2-player party for co-op AC 11,250 check");
			p1.CurMap = gm11016;
			p2.CurMap = gm11016;
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);
			List<NpcInfo> mobs16 = new List<NpcInfo>();
			NpcInfo m16 = NpcDatLoader.Get(17003);
			if (m16 == null) { m16 = new NpcInfo { NpcID = 17003, Name = "Slime", Level = 1, HP = 40, SP = 10 }; }
			mobs16.Add(m16);
			Assert(BattleManager.StartWildBattle(p1, mobs16, 140), "Started co-op battle");
			List<byte[]> p2BattlePkts = DrainOutgoingPackets(p2);
			byte[] ac11_250 = null;
			for (int i = 0; i < p2BattlePkts.Count; i++)
			{
				if (p2BattlePkts[i].Length >= 40 && p2BattlePkts[i][4] == 11 && p2BattlePkts[i][5] == 250) { ac11_250 = p2BattlePkts[i]; break; }
			}
			Assert(ac11_250 != null, "Party member p2 received AC 11,250");
			// Header: [0..3]=hdr, [4]=11, [5]=250, [6..7]=bg(2), [8..]=32B per fighter
			int fighterBytes = ac11_250.Length - 8;
			Assert(fighterBytes % 32 == 0 && fighterBytes >= 96, "AC 11,250 fighter payload is exact multiple of 32B (bytes=" + fighterBytes + ")");
			bool foundP1WithBt3 = false, foundP2WithBt3 = false;
			for (int off = 8; off + 32 <= ac11_250.Length; off += 32)
			{
				byte bt = ac11_250[off];
				byte ft = ac11_250[off + 1];
				uint fid = BitConverter.ToUInt32(ac11_250, off + 2);
				if (ft == 2 && fid == cid1 && bt == 3) foundP1WithBt3 = true;
				if (ft == 2 && fid == cid2 && bt == 3) foundP2WithBt3 = true;
			}
			Assert(foundP1WithBt3 && foundP2WithBt3, "Both p1 and p2 have battleType=3 at byte 0 of their 32B entry");
			BattleManager.ForceClear(cid1);
			BattleManager.ForceClear(cid2);
			PartyManager.Leave(p2);

			// 16b. Trade AC 25,2 with 1-byte-per-slot (2 items: slot 1 and slot 2)
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.Inv.AddItem(41001, 1);
			p1.Inv.AddItem(41002, 1);
			Assert(TradeManager.RequestTrade(p1, p2, out b16Msg), "Opened trade for 2-item 1B-slot test");
			DrainOutgoingPackets(p2);
			Wonderland_Private_Server.ActionCodes.AC25 ac25 = new Wonderland_Private_Server.ActionCodes.AC25();
			byte[] offerRaw = new byte[12];
			offerRaw[0] = 244; offerRaw[1] = 68; offerRaw[2] = 8; offerRaw[3] = 0;
			offerRaw[4] = 25; offerRaw[5] = 2;
			// gold=0 at [6..9], slots 1 and 2 at [10] and [11]
			offerRaw[10] = 1; offerRaw[11] = 2;
			RecievePacket offerRp = new RecievePacket(offerRaw);
			offerRp.Unpack8();
			ac25.ProcessPkt(p1, offerRp);
			List<byte[]> p2Offer2 = DrainOutgoingPackets(p2);
			bool got2ItemsIn25_3 = false;
			for (int i = 0; i < p2Offer2.Count; i++)
			{
				byte[] b = p2Offer2[i];
				// [0..3]=hdr, [4]=25, [5]=3, [6..9]=gold(4), [10..]=2*30B = 60B -> total 70B
				if (b.Length == 70 && b[4] == 25 && b[5] == 3) got2ItemsIn25_3 = true;
			}
			Assert(got2ItemsIn25_3, "AC 25,2 with 2 1-byte slots emitted RECV AC 25,3 containing both 30B item blocks");
			TradeManager.CancelTrade(p1);

			// 16c. Ground item pickup broadcasts AC 23,2 with clickId (NOT itemID) and hides item
			GenericMap gm12004 = new GenericMap(12004);
			gm12004.Warp_In(TeleportType.Login, p1, new Game.Maps.WarpData { DstMap = 12004, DstX_Axis = 460, DstY_Axis = 395 }, 0);
			DrainOutgoingPackets(p1);
			Wonderland_Private_Server.ActionCodes.AC23 ac23 = new Wonderland_Private_Server.ActionCodes.AC23();
			byte[] pickRaw = new byte[8];
			pickRaw[0] = 244; pickRaw[1] = 68; pickRaw[2] = 4; pickRaw[3] = 0;
			pickRaw[4] = 23; pickRaw[5] = 2; pickRaw[6] = 1; pickRaw[7] = 0; // clickId=1
			RecievePacket pickRp = new RecievePacket(pickRaw);
			pickRp.Unpack8();
			ac23.ProcessPkt(p1, pickRp);
			Assert(Wonderland_Private_Server.ActionCodes.AC23.IsGroundItemHidden(12004, 1), "Ground item (12004, click=1) marked hidden after pickup");
			List<byte[]> pickOut = DrainOutgoingPackets(p1);
			bool gotHide23_2 = false;
			for (int i = 0; i < pickOut.Count; i++)
			{
				byte[] b = pickOut[i];
				if (b.Length >= 9 && b[4] == 23 && b[5] == 2 && BitConverter.ToUInt16(b, 6) == 1 && b[8] == 1) gotHide23_2 = true;
			}
			Assert(gotHide23_2, "Ground item pickup broadcast RECV AC 23,2 with clickId=1 (not itemID)");
	}

}
