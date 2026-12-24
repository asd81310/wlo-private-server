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
			Assert(QuestEventEngine.OnDialogNext(p1), "Captain EventLock AC 20,7 ACK");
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
			Assert(QuestEventEngine.OnDialogNext(p1), "Robinson EventLock AC 20,7 ACK");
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

			// Guaranteed combo even with large SPD gap (> 300 SPD difference)
			p1.SetBaseStat((byte)30, (ushort)300);
			Assert(BattleManager.StartWildBattle(p1, comboList, 140), "Large SPD gap combo battle started");
			BattleManager.OnPlayerAction(p1, 4, 2, 1, 2, 10001);
			BattleManager.OnPlayerAction(p1, 3, 2, 1, 2, 10001);
			object[] tArgs2 = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, tArgs2) && tArgs2[1] != null, "Retrieved large-SPD-gap combo BattleSession");
			object tq2 = tArgs2[1].GetType().GetField("TurnQueue").GetValue(tArgs2[1]);
			int qRem2 = (int)tq2.GetType().GetProperty("Count").GetValue(tq2, null);
			Assert(qRem2 == 1, "Player + Pet guaranteed combo even with large SPD gap (remainingQueue=" + qRem2 + ")");
			BattleManager.ForceClear(cid1);
			Assert(!BattleManager.IsInBattle(cid1), "Large SPD gap combo battle cleaned up");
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


	public static void T32_Battle_SkillProficiencyAndEvolution(Phase4Ctx c)
	{
		Console.WriteLine("[Test 32] Skill Proficiency EXP, Level-Up & 改/真 Evolution");
		Assert(SkillDatLoader.GetUpgradeSkill(11016) == 11029, "11016 (紅焰) upgrades to 11029 (紅焰˙改)");
		Assert(SkillDatLoader.GetUpgradeSkill(11029) == 11025, "11029 (紅焰˙改) upgrades to 11025 (真˙紅焰)");
		Assert(SkillDatLoader.GetMaxLevel(11016) == 5 && SkillDatLoader.GetMaxLevel(11029) == 10 &&
			SkillDatLoader.GetMaxLevel(11025) == 15 && SkillDatLoader.GetMaxLevel(10002) == 0,
			"Skill.dat +0x69 MaxLevel decoded (11016=5, 11029=10, 11025=15, 10002=0)");
		Assert(SkillDatLoader.CumulativeExpForLevel(1) == 0u &&
			SkillDatLoader.CumulativeExpForLevel(2) == 14u &&
			SkillDatLoader.CumulativeExpForLevel(3) == 49u &&
			SkillDatLoader.CumulativeExpForLevel(5) == 280u &&
			SkillDatLoader.CumulativeExpForLevel(10) == 3777u,
			"CumulativeExpForLevel matches aLogin.exe FUN_00762f3c (0, 14, 49, 280, 3777)");

		Player p1 = c.P1;
		p1.SetSkill(11016, 1, false);
		DrainOutgoingPackets(p1);

		ushort unlocked;
		Assert(p1.AddSkillExp(11016, 5u, SkillDatLoader.CumulativeExpForLevel, SkillDatLoader.GetMaxLevel, SkillDatLoader.GetUpgradeSkill, out unlocked), "Added 5 skill EXP to 11016");
		Assert(p1.GetSkillLevel(11016) == 1 && p1.GetSkillExp(11016) == 5u && unlocked == 0, "11016 stays Lv1 with 5 EXP");
		List<byte[]> pkts1 = DrainOutgoingPackets(p1);
		bool saw111 = pkts1.Exists(delegate(byte[] b) { return b.Length >= 16 && b[4] == 8 && b[5] == 1 && b[6] == 111 && BitConverter.ToInt32(b, 8) == 5 && BitConverter.ToInt32(b, 12) == 11016; });
		Assert(saw111, "AC 8,1 statId=111 (EXP=5, skill=11016) emitted");
		Assert(p1.AddSkillExp(11016, 9u, SkillDatLoader.CumulativeExpForLevel, SkillDatLoader.GetMaxLevel, SkillDatLoader.GetUpgradeSkill, out unlocked), "Added 9 skill EXP to reach Lv2");
		Assert(p1.GetSkillLevel(11016) == 2 && p1.GetSkillExp(11016) == 14u && unlocked == 0, "11016 reached Lv2 with cumulative EXP=14 (not reset)");
		List<byte[]> pkts2_lv2 = DrainOutgoingPackets(p1);
		bool saw110_lv2 = pkts2_lv2.Exists(delegate(byte[] b) { return b.Length >= 16 && b[4] == 8 && b[5] == 1 && b[6] == 110 && BitConverter.ToInt32(b, 8) == 2 && BitConverter.ToInt32(b, 12) == 11016; });
		bool saw111_14 = pkts2_lv2.Exists(delegate(byte[] b) { return b.Length >= 16 && b[4] == 8 && b[5] == 1 && b[6] == 111 && BitConverter.ToInt32(b, 8) == 14 && BitConverter.ToInt32(b, 12) == 11016; });
		Assert(saw110_lv2 && saw111_14, "AC 8,1 emitted statId=110 (Lv2) and cumulative statId=111 (EXP=14)");

		// Total EXP from Lv1 -> Lv5 (max for 11016) = 280 (already has 14 -> need 266)
		Assert(p1.AddSkillExp(11016, 266u, SkillDatLoader.CumulativeExpForLevel, SkillDatLoader.GetMaxLevel, SkillDatLoader.GetUpgradeSkill, out unlocked), "Leveled 11016 to Max Lv5");
		Assert(p1.GetSkillLevel(11016) == 5 && p1.GetSkillExp(11016) == 280u && unlocked == 11029 && p1.HasSkill(11029), "11016 reached Max Lv5 and unlocked 11029 (紅焰˙改)");
		List<byte[]> pkts2 = DrainOutgoingPackets(p1);
		bool saw110_11016 = pkts2.Exists(delegate(byte[] b) { return b.Length >= 16 && b[4] == 8 && b[5] == 1 && b[6] == 110 && BitConverter.ToInt32(b, 8) == 5 && BitConverter.ToInt32(b, 12) == 11016; });
		bool saw110_11029 = pkts2.Exists(delegate(byte[] b) { return b.Length >= 16 && b[4] == 8 && b[5] == 1 && b[6] == 110 && BitConverter.ToInt32(b, 8) == 1 && BitConverter.ToInt32(b, 12) == 11029; });
		Assert(saw110_11016 && saw110_11029, "AC 8,1 statId=110 emitted for both 11016 (Lv5) and 11029 (Lv1)");

		Assert(p1.AddSkillExp(11029, 3777u, SkillDatLoader.CumulativeExpForLevel, SkillDatLoader.GetMaxLevel, SkillDatLoader.GetUpgradeSkill, out unlocked), "Leveled 11029 to Max Lv10");
		Assert(p1.GetSkillLevel(11029) == 10 && unlocked == 11025 && p1.HasSkill(11025), "11029 (紅焰˙改) Max Lv10 unlocked 11025 (真˙紅焰)");

		Assert(p1.AddSkillExp(11025, 25u, SkillDatLoader.CumulativeExpForLevel, SkillDatLoader.GetMaxLevel, SkillDatLoader.GetUpgradeSkill, out unlocked), "Added 25 EXP to 11025");
		Assert(p1.GetSkillLevel(11025) == 2 && p1.GetSkillExp(11025) == 25u, "11025 reached Lv2 with 25 cumulative EXP");
		Dictionary<ushort, uint> dbExps = c.Cdb.LoadSkillExps(p1.CharID);
		Assert(dbExps.ContainsKey(11025) && dbExps[11025] == 25u, "MariaDB charskills.exp persisted 25 for 11025");
	}

	private static bool HasAC50EffectCode(List<byte[]> pkts, byte effectCode)
	{
		if (pkts == null) return false;
		for (int i = 0; i < pkts.Count; i++)
		{
			byte[] b = pkts[i];
			if (b == null || b.Length < 16 || b[4] != 50 || b[5] != 1) continue;
			int off = 6;
			while (off + 2 <= b.Length)
			{
				int blockLen = b[off] | (b[off + 1] << 8);
				off += 2;
				if (blockLen <= 0 || off + blockLen > b.Length) break;
				int blockEnd = off + blockLen;
				if (off + 6 <= blockEnd)
				{
					byte targetCount = b[off + 5];
					int cur = off + 6;
					for (int t = 0; t < targetCount && cur + 5 <= blockEnd; t++)
					{
						byte effCount = b[cur + 4];
						cur += 5;
						for (int e = 0; e < effCount && cur + 6 <= blockEnd; e++)
						{
							if (b[cur] == effectCode) return true;
							cur += 6;
						}
					}
				}
				off = blockEnd;
			}
		}
		return false;
	}

	private static bool HasAC50HealEffect(List<byte[]> pkts)
	{
		if (pkts == null) return false;
		for (int i = 0; i < pkts.Count; i++)
		{
			byte[] b = pkts[i];
			if (b == null || b.Length < 16 || b[4] != 50 || b[5] != 1) continue;
			int off = 6;
			while (off + 2 <= b.Length)
			{
				int blockLen = b[off] | (b[off + 1] << 8);
				off += 2;
				if (blockLen <= 0 || off + blockLen > b.Length) break;
				int blockEnd = off + blockLen;
				if (off + 6 <= blockEnd)
				{
					byte targetCount = b[off + 5];
					int cur = off + 6;
					for (int t = 0; t < targetCount && cur + 5 <= blockEnd; t++)
					{
						byte effCount = b[cur + 4];
						cur += 5;
						for (int e = 0; e < effCount && cur + 6 <= blockEnd; e++)
						{
							if (b[cur] == BattleManager.EffectCodeHp && b[cur + 5] == 0) return true;
							cur += 6;
						}
					}
				}
				off = blockEnd;
			}
		}
		return false;
	}

	private static bool HasAC50SkillId(List<byte[]> pkts, ushort skillId)
	{
		if (pkts == null) return false;
		for (int i = 0; i < pkts.Count; i++)
		{
			byte[] b = pkts[i];
			if (b == null || b.Length < 12 || b[4] != 50 || b[5] != 1) continue;
			int off = 6;
			while (off + 2 <= b.Length)
			{
				int blockLen = b[off] | (b[off + 1] << 8);
				off += 2;
				if (blockLen <= 0 || off + blockLen > b.Length) break;
				if (off + 4 <= off + blockLen)
				{
					ushort sk = (ushort)(b[off + 2] | (b[off + 3] << 8));
					if (sk == skillId) return true;
				}
				off += blockLen;
			}
		}
		return false;
	}

	public static void T49_Battle_StatusEffectsAndRoundTick(Phase4Ctx c)
	{
		Console.WriteLine("[Test 49] Battle Status Effects (Freeze/Stone/Confuse/Sleep/Poison/Paralyze/Seal), Round Tick & Cleanup");
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		GameMap sharedMap = c.Map;

		Assert(BattleManager.GetStatusEffectCode(BattleStatusType.Freeze) == BattleManager.EffectCodeFreeze &&
			BattleManager.GetStatusEffectCode(BattleStatusType.Stone) == BattleManager.EffectCodeStone &&
			BattleManager.GetStatusEffectCode(BattleStatusType.Confuse) == BattleManager.EffectCodeConfuse &&
			BattleManager.GetStatusEffectCode(BattleStatusType.Sleep) == BattleManager.EffectCodeSleep &&
			BattleManager.GetStatusEffectCode(BattleStatusType.Poison) == BattleManager.EffectCodePoison &&
			BattleManager.GetStatusEffectCode(BattleStatusType.Paralyze) == BattleManager.EffectCodeParalyze &&
			BattleManager.GetStatusEffectCode(BattleStatusType.Seal) == BattleManager.EffectCodeSeal,
			"All 7 BattleStatusType values map to AC 50,1 effect codes 201..207");

		FieldInfo skillsField = typeof(SkillDatLoader).GetField("_skills", BindingFlags.NonPublic | BindingFlags.Static);
		Dictionary<ushort, SkillInfo> skillDict = (Dictionary<ushort, SkillInfo>)skillsField.GetValue(null);
		ushort[] synIds = new ushort[] { 65001, 65002, 65003, 65004 };
		byte prevActivePet = p1.ActivePetSlot;

		try
		{
			// Register isolated synthetic test skills (removed in finally)
			SkillInfo skFreeze = new SkillInfo();
			skFreeze.SkillID = 65001; skFreeze.Name = "TestFreeze"; skFreeze.EffectType = 3; skFreeze.Power = 0; skFreeze.SpCost = 5;
			skFreeze.StatusType = BattleStatusType.Freeze; skFreeze.StatusTurns = 2; skFreeze.StatusChance = 100; skFreeze.TargetCount = 1;
			skillDict[65001] = skFreeze;

			SkillInfo skMagic = new SkillInfo();
			skMagic.SkillID = 65002; skMagic.Name = "TestMagic"; skMagic.EffectType = 2; skMagic.Power = 2.0; skMagic.SpCost = 20;
			skMagic.TargetCount = 1;
			skillDict[65002] = skMagic;

			SkillInfo skPoison = new SkillInfo();
			skPoison.SkillID = 65003; skPoison.Name = "TestPoison"; skPoison.EffectType = 3; skPoison.Power = 0; skPoison.SpCost = 5;
			skPoison.StatusType = BattleStatusType.Poison; skPoison.StatusTurns = 2; skPoison.StatusChance = 100; skPoison.TargetCount = 1;
			skillDict[65003] = skPoison;

			SkillInfo skCure = new SkillInfo();
			skCure.SkillID = 65004; skCure.Name = "\u89e3\u6bd2Test"; skCure.EffectType = 12; skCure.IsAllyTarget = true; skCure.SpCost = 5;
			skCure.TargetCount = 1;
			skillDict[65004] = skCure;

			BattleManager.ForceClear(cid1);
			p1.CurMap = sharedMap;
			p1.SetActivePet(0, false);
			p1.FillHP();
			p1.FillSP();
			p1.SetBaseStat((byte)28, (ushort)20);
			p1.SetBaseStat((byte)30, (ushort)30);

			NpcInfo dummy = new NpcInfo();
			dummy.NpcID = 17001; dummy.Name = "StatusDummy"; dummy.Level = 5;
			dummy.HP = 5000; dummy.SP = 50; dummy.STR = 10; dummy.CON = 1; dummy.AGI = 5;
			List<NpcInfo> mobs = new List<NpcInfo>();
			mobs.Add(dummy);

			Assert(BattleManager.StartWildBattle(p1, mobs, 140), "Started isolated status-effect battle");
			DrainOutgoingPackets(p1);

			object sessDict = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
			object[] tArgs = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, tArgs) && tArgs[1] != null, "Retrieved active BattleSession");
			object sess = tArgs[1];
			Type sessType = sess.GetType();
			System.Collections.IList partsList = (System.Collections.IList)sessType.GetField("Participants").GetValue(sess);
			object part0 = partsList[0];
			object playerStatus = part0.GetType().GetField("PlayerStatus").GetValue(part0);
			List<Game.Battle.MobFighter> mobList = (List<Game.Battle.MobFighter>)sessType.GetField("Mobs").GetValue(sess);
			Game.Battle.MobFighter mob0 = mobList[0];

			MethodInfo getMobStatusMi = typeof(BattleManager).GetMethod("GetMobStatus", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo execSkillMi = typeof(BattleManager).GetMethod("ExecutePlayerSkillTurn", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo procRoundMi = typeof(BattleManager).GetMethod("ProcessRoundStartStatuses", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo dispatchNextMi = typeof(BattleManager).GetMethod("DispatchNextTurn", BindingFlags.NonPublic | BindingFlags.Static);
			Type turnGroupType = typeof(BattleManager).GetNestedType("TurnGroup", BindingFlags.NonPublic);
			object turnQueueObj = sessType.GetField("TurnQueue").GetValue(sess);
			MethodInfo tqClearMi = turnQueueObj.GetType().GetMethod("Clear");
			MethodInfo tqEnqueueMi = turnQueueObj.GetType().GetMethod("Enqueue");
			Action<object> dispatchSingle = delegate(object pt)
			{
				tqClearMi.Invoke(turnQueueObj, null);
				object tg = Activator.CreateInstance(turnGroupType);
				System.Collections.IList tgTurns = (System.Collections.IList)turnGroupType.GetField("Turns").GetValue(tg);
				tgTurns.Add(pt);
				tqEnqueueMi.Invoke(turnQueueObj, new object[] { tg });
				dispatchNextMi.Invoke(null, new object[] { sess });
			};
			Type pendingTurnType = typeof(BattleManager).GetNestedType("PendingTurn", BindingFlags.NonPublic);
			Type statusType = playerStatus.GetType();

			MethodInfo stApply = statusType.GetMethod("Apply");
			MethodInfo stHas = statusType.GetMethod("Has");
			MethodInfo stGetTurns = statusType.GetMethod("GetTurns");
			MethodInfo stHasAny = statusType.GetMethod("HasAny");
			MethodInfo stClear = statusType.GetMethod("Clear");
			MethodInfo stBlocking = statusType.GetMethod("GetBlockingStatus");

			// 49a. Apply Freeze via pure status skill -> AC 50,1 emits EffectCodeFreeze (201) and mob status is recorded
			object freezeTurn = Activator.CreateInstance(pendingTurnType);
			pendingTurnType.GetField("ActorIndex").SetValue(freezeTurn, 0);
			pendingTurnType.GetField("ParticipantIndex").SetValue(freezeTurn, 0);
			pendingTurnType.GetField("DstX").SetValue(freezeTurn, mob0.GridX);
			pendingTurnType.GetField("DstY").SetValue(freezeTurn, mob0.GridY);
			pendingTurnType.GetField("SkillId").SetValue(freezeTurn, (ushort)65001);
			execSkillMi.Invoke(null, new object[] { sess, p1, freezeTurn });
			List<byte[]> freezePkts = DrainOutgoingPackets(p1);
			object mobStatus = getMobStatusMi.Invoke(null, new object[] { sess, mob0 });
			Assert((bool)stHas.Invoke(mobStatus, new object[] { BattleStatusType.Freeze }), "Mob received Freeze status from skill 65001");
			Assert(HasAC50EffectCode(freezePkts, BattleManager.EffectCodeFreeze), "AC 50,1 emitted EffectCodeFreeze (201) on application");

			// 49b. Frozen mob skips turn (no HP damage to player, AC 50,1 emits 201)
			int p1HpBeforeMob = p1.CurHP;
			object mobTurn = Activator.CreateInstance(pendingTurnType);
			pendingTurnType.GetField("ActorIndex").SetValue(mobTurn, 1);
			pendingTurnType.GetField("DstX").SetValue(mobTurn, (byte)4);
			pendingTurnType.GetField("DstY").SetValue(mobTurn, (byte)2);
			pendingTurnType.GetField("SkillId").SetValue(mobTurn, (ushort)10001);
			dispatchSingle(mobTurn);
			List<byte[]> skipPkts = DrainOutgoingPackets(p1);
			Assert(p1.CurHP == p1HpBeforeMob, "Frozen mob skipped attack (player HP unchanged)");
			Assert(HasAC50EffectCode(skipPkts, BattleManager.EffectCodeFreeze), "Frozen mob skip emitted AC 50,1 EffectCodeFreeze (201)");

			// 49c. Sleep wakes up upon taking HP damage
			stClear.Invoke(mobStatus, null);
			stApply.Invoke(mobStatus, new object[] { BattleStatusType.Sleep, 2 });
			Assert((BattleStatusType)stBlocking.Invoke(mobStatus, null) == BattleStatusType.Sleep, "Sleep acts as turn-blocking status");
			object atkTurn = Activator.CreateInstance(pendingTurnType);
			pendingTurnType.GetField("ActorIndex").SetValue(atkTurn, 0);
			pendingTurnType.GetField("ParticipantIndex").SetValue(atkTurn, 0);
			pendingTurnType.GetField("DstX").SetValue(atkTurn, mob0.GridX);
			pendingTurnType.GetField("DstY").SetValue(atkTurn, mob0.GridY);
			pendingTurnType.GetField("SkillId").SetValue(atkTurn, (ushort)10001);
			dispatchSingle(atkTurn);
			DrainOutgoingPackets(p1);
			Assert(!(bool)stHas.Invoke(mobStatus, new object[] { BattleStatusType.Sleep }), "Sleeping mob woke up after taking HP damage");

			// 49d. Stone and Paralyze skip player turn and emit EffectCodeStone (202) / EffectCodeParalyze (206)
			int mobHpBeforeStone = mob0.CurHP;
			stApply.Invoke(playerStatus, new object[] { BattleStatusType.Stone, 2 });
			dispatchSingle(atkTurn);
			List<byte[]> stonePkts = DrainOutgoingPackets(p1);
			Assert(mob0.CurHP == mobHpBeforeStone && HasAC50EffectCode(stonePkts, BattleManager.EffectCodeStone),
				"Stone blocked player turn and emitted EffectCodeStone (202)");
			stClear.Invoke(playerStatus, null);

			stApply.Invoke(playerStatus, new object[] { BattleStatusType.Paralyze, 2 });
			dispatchSingle(atkTurn);
			List<byte[]> paraPkts = DrainOutgoingPackets(p1);
			Assert(mob0.CurHP == mobHpBeforeStone && HasAC50EffectCode(paraPkts, BattleManager.EffectCodeParalyze),
				"Paralyze blocked player turn and emitted EffectCodeParalyze (206)");
			stClear.Invoke(playerStatus, null);

			// 49e. Seal blocks magic skill (SP not consumed, falls back to 10001)
			stApply.Invoke(playerStatus, new object[] { BattleStatusType.Seal, 2 });
			int spBeforeSeal = p1.CurSP;
			object magicTurn = Activator.CreateInstance(pendingTurnType);
			pendingTurnType.GetField("ActorIndex").SetValue(magicTurn, 0);
			pendingTurnType.GetField("ParticipantIndex").SetValue(magicTurn, 0);
			pendingTurnType.GetField("DstX").SetValue(magicTurn, mob0.GridX);
			pendingTurnType.GetField("DstY").SetValue(magicTurn, mob0.GridY);
			pendingTurnType.GetField("SkillId").SetValue(magicTurn, (ushort)65002);
			execSkillMi.Invoke(null, new object[] { sess, p1, magicTurn });
			List<byte[]> sealPkts = DrainOutgoingPackets(p1);
			Assert(p1.CurSP == spBeforeSeal, "Seal prevented magic skill SP consumption (sp=" + p1.CurSP + ")");
			Assert(HasAC50SkillId(sealPkts, 10001), "Sealed player fell back to basic attack 10001");
			stClear.Invoke(playerStatus, null);

			// 49f. Confuse forces random basic attack 10001 WITHOUT attaching EffectCodeConfuse (203) to victim [F-04]
			stApply.Invoke(playerStatus, new object[] { BattleStatusType.Confuse, 2 });
			dispatchSingle(atkTurn);
			List<byte[]> confPkts = DrainOutgoingPackets(p1);
			Assert(!HasAC50EffectCode(confPkts, BattleManager.EffectCodeConfuse) && HasAC50SkillId(confPkts, 10001),
				"Confused player executed basic attack 10001 without wrongly attaching EffectCodeConfuse to target");
			stClear.Invoke(playerStatus, null);

			// 49g. Poison per-round HP damage & turn decrement (2 -> 1 -> 0) via ProcessRoundStartStatuses
			stApply.Invoke(mobStatus, new object[] { BattleStatusType.Poison, 2 });
			int mobHpBeforePoison = mob0.CurHP;
			procRoundMi.Invoke(null, new object[] { sess });
			List<byte[]> poisonPkts = DrainOutgoingPackets(p1);
			int poisonRem1 = (int)stGetTurns.Invoke(mobStatus, new object[] { BattleStatusType.Poison });
			Assert(mob0.CurHP < mobHpBeforePoison, "Poison dealt per-round HP damage to mob (" + mobHpBeforePoison + " -> " + mob0.CurHP + ")");
			Assert(HasAC50EffectCode(poisonPkts, BattleManager.EffectCodeHp) && HasAC50EffectCode(poisonPkts, BattleManager.EffectCodePoison),
				"Poison tick emitted AC 50,1 with EffectCodeHp (25) and EffectCodePoison (205)");
			Assert(poisonRem1 == 1, "Poison remaining turns decremented from 2 to 1 (got " + poisonRem1 + ")");

			procRoundMi.Invoke(null, new object[] { sess });
			DrainOutgoingPackets(p1);
			Assert(!(bool)stHas.Invoke(mobStatus, new object[] { BattleStatusType.Poison }), "Poison expired cleanly after final turn");

			// 49h. Post-battle cleanup clears all statuses
			stApply.Invoke(playerStatus, new object[] { BattleStatusType.Freeze, 3 });
			stApply.Invoke(mobStatus, new object[] { BattleStatusType.Poison, 3 });
			BattleManager.ForceClear(cid1);
			Assert(!BattleManager.IsInBattle(cid1), "Battle cleared via ForceClear");
			Assert(!(bool)stHasAny.Invoke(playerStatus, null) && !(bool)stHasAny.Invoke(mobStatus, null),
				"All player and mob statuses cleared after battle end");
		}
		finally
		{
			for (int i = 0; i < synIds.Length; i++) skillDict.Remove(synIds[i]);
			BattleManager.ForceClear(cid1);
			p1.SetActivePet(prevActivePet, false);
			p1.FillHP();
			p1.FillSP();
			DrainOutgoingPackets(p1);
		}
	}

	public static void T50_Battle_ReviveSkillAllyAndPet(Phase4Ctx c)
	{
		Console.WriteLine("[Test 50] Battle Revive Skill for Fallen Teammate & Pet with State Sync");
		Player p1 = c.P1, p2 = c.P2;
		uint cid1 = c.Cid1, cid2 = c.Cid2;
		GameMap sharedMap = c.Map;

		FieldInfo skillsField = typeof(SkillDatLoader).GetField("_skills", BindingFlags.NonPublic | BindingFlags.Static);
		Dictionary<ushort, SkillInfo> skillDict = (Dictionary<ushort, SkillInfo>)skillsField.GetValue(null);
		byte prevActivePet = p1.ActivePetSlot;
		PetData revPet = p1.GetPet(1);
		if (revPet == null)
		{
			revPet = PetHelper.CreateByNpcId(14162);
			p1.AddPet(revPet, false);
		}

		try
		{
			SkillInfo skRevive = new SkillInfo();
			skRevive.SkillID = 65010;
			skRevive.Name = "\u5fa9\u6d3b\u8853Test";
			skRevive.EffectType = 8;
			skRevive.IsAllyTarget = true;
			skRevive.SpCost = 10;
			skRevive.Power = 1.0;
			skRevive.TargetCount = 1;
			skillDict[65010] = skRevive;
			Assert(skRevive.IsReviveSkill(), "Synthetic revive skill recognized by IsReviveSkill()");

			BattleManager.ForceClear(cid1);
			BattleManager.ForceClear(cid2);
			PartyManager.Leave(p2);
			PartyManager.Leave(p1);

			p1.CurMap = sharedMap;
			p2.CurMap = sharedMap;
			p1.FillHP();
			p1.FillSP();
			p2.FillHP();
			p2.FillSP();
			revPet.CurHP = Math.Max(50, revPet.FullHP);
			p1.SetActivePet(revPet.Slot, false);

			string pMsg;
			Assert(PartyManager.Invite(p1, p2, out pMsg) && PartyManager.AcceptInvite(p2, cid1, out pMsg),
				"Formed 2-player party for revive test");

			NpcInfo dummy = new NpcInfo();
			dummy.NpcID = 17001; dummy.Name = "ReviveDummy"; dummy.Level = 5;
			dummy.HP = 5000; dummy.SP = 50; dummy.STR = 5; dummy.CON = 1; dummy.AGI = 5;
			List<NpcInfo> mobs = new List<NpcInfo>();
			mobs.Add(dummy);

			Assert(BattleManager.StartWildBattle(p1, mobs, 140), "Started co-op battle for revive test");
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);

			object sessDict = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
			object[] tArgs = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, tArgs) && tArgs[1] != null, "Retrieved co-op BattleSession");
			object sess = tArgs[1];
			System.Collections.IList partsList = (System.Collections.IList)sess.GetType().GetField("Participants").GetValue(sess);
			Assert(partsList.Count == 2, "Co-op session has 2 participants");

			object part1 = partsList[0];
			object part2 = partsList[1];
			byte p2Gx = (byte)part2.GetType().GetField("GridX").GetValue(part2);
			byte p2Gy = (byte)part2.GetType().GetField("GridY").GetValue(part2);
			byte petGx = (byte)part1.GetType().GetField("PetGridX").GetValue(part1);
			byte petGy = (byte)part1.GetType().GetField("PetGridY").GetValue(part1);

			object p2Status = part2.GetType().GetField("PlayerStatus").GetValue(part2);
			object petStatus = part1.GetType().GetField("PetStatus").GetValue(part1);
			MethodInfo stApply = p2Status.GetType().GetMethod("Apply");
			MethodInfo stHasAny = p2Status.GetType().GetMethod("HasAny");

			MethodInfo execSkillMi = typeof(BattleManager).GetMethod("ExecutePlayerSkillTurn", BindingFlags.NonPublic | BindingFlags.Static);
			Type pendingTurnType = typeof(BattleManager).GetNestedType("PendingTurn", BindingFlags.NonPublic);

			// 50a. Revive fallen teammate p2 (CurHP = 0)
			p2.CurHP = 0;
			stApply.Invoke(p2Status, new object[] { BattleStatusType.Poison, 2 });
			object revAllyTurn = Activator.CreateInstance(pendingTurnType);
			pendingTurnType.GetField("ActorIndex").SetValue(revAllyTurn, 0);
			pendingTurnType.GetField("ParticipantIndex").SetValue(revAllyTurn, 0);
			pendingTurnType.GetField("DstX").SetValue(revAllyTurn, p2Gx);
			pendingTurnType.GetField("DstY").SetValue(revAllyTurn, p2Gy);
			pendingTurnType.GetField("SkillId").SetValue(revAllyTurn, (ushort)65010);
			execSkillMi.Invoke(null, new object[] { sess, p1, revAllyTurn });

			List<byte[]> p1Pkts = DrainOutgoingPackets(p1);
			List<byte[]> p2Pkts = DrainOutgoingPackets(p2);
			Assert(p2.CurHP > 0, "Revive skill restored fallen teammate CurHP > 0 (CurHP=" + p2.CurHP + ")");
			Assert(!(bool)stHasAny.Invoke(p2Status, null), "Revive skill cleared teammate status effects");
			Assert(HasAC50HealEffect(p1Pkts) && HasAC50HealEffect(p2Pkts), "Both players received AC 50,1 revive heal packet (dmgType=25, sign=0)");
			bool saw51_1 = p2Pkts.Exists(delegate(byte[] b) { return b.Length >= 8 && b[4] == 51 && b[5] == 1 && b[6] == p2Gx && b[7] == p2Gy; });
			bool saw8_1 = p2Pkts.Exists(delegate(byte[] b) { return b.Length >= 8 && b[4] == 8 && b[5] == 1 && b[6] == 25; });
			Assert(saw51_1 && saw8_1, "Revived teammate received AC 51,1 battlefield HP sync and AC 8,1 stat sync");

			// 50b. Revive fallen pet (CurHP = 0)
			revPet.CurHP = 0;
			stApply.Invoke(petStatus, new object[] { BattleStatusType.Freeze, 2 });
			object revPetTurn = Activator.CreateInstance(pendingTurnType);
			pendingTurnType.GetField("ActorIndex").SetValue(revPetTurn, 0);
			pendingTurnType.GetField("ParticipantIndex").SetValue(revPetTurn, 0);
			pendingTurnType.GetField("DstX").SetValue(revPetTurn, petGx);
			pendingTurnType.GetField("DstY").SetValue(revPetTurn, petGy);
			pendingTurnType.GetField("SkillId").SetValue(revPetTurn, (ushort)65010);
			execSkillMi.Invoke(null, new object[] { sess, p1, revPetTurn });

			List<byte[]> petRevPkts = DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);
			Assert(revPet.CurHP > 0, "Revive skill restored fallen pet CurHP > 0 (CurHP=" + revPet.CurHP + ")");
			Assert(!(bool)stHasAny.Invoke(petStatus, null), "Revive skill cleared pet status effects");
			Assert(HasAC50HealEffect(petRevPkts), "Pet revive emitted AC 50,1 heal packet (dmgType=25, sign=0)");
			bool sawPet51_1 = petRevPkts.Exists(delegate(byte[] b) { return b.Length >= 8 && b[4] == 51 && b[5] == 1 && b[6] == petGx && b[7] == petGy; });
			bool sawPet8_2 = petRevPkts.Exists(delegate(byte[] b) { return b.Length >= 8 && b[4] == 8 && b[5] == 2; });
			Assert(sawPet51_1 && sawPet8_2, "Revived pet received AC 51,1 battlefield HP sync and AC 8,2 pet stat sync");
		}
		finally
		{
			skillDict.Remove(65010);
			BattleManager.ForceClear(cid1);
			BattleManager.ForceClear(cid2);
			PartyManager.Leave(p2);
			PartyManager.Leave(p1);
			p1.SetActivePet(prevActivePet, false);
			p1.FillHP();
			p1.FillSP();
			p2.FillHP();
			p2.FillSP();
			if (revPet != null) revPet.CurHP = Math.Max(1, revPet.FullHP);
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);
		}
	}

	public static void T51_Battle_CaptureProtectionAndProbabilities(Phase4Ctx c)
	{
		Console.WriteLine("[Test 51] Boss/Quest/Non-Capturable Protection & Capture/Flee Probability Bounds");
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		GameMap sharedMap = c.Map;
		byte prevActivePet = p1.ActivePetSlot;

		try
		{
			BattleManager.ForceClear(cid1);
			p1.CurMap = sharedMap;
			p1.SetActivePet(0, false);
			p1.FillHP();
			p1.FillSP();

			// 51a. Capture probability formula bounds, monotonicity, level cap, status bonus, and zero-division safety
			Assert(BattleManager.CalcCaptureChance(10, 16, 1, 100, true) == 0, "Target > playerLevel+5 returns 0% capture chance");
			int capFullHp = BattleManager.CalcCaptureChance(10, 5, 100, 100, false);
			int capLowHp = BattleManager.CalcCaptureChance(10, 5, 1, 100, false);
			Assert(capLowHp > capFullHp, "Lower target HP increases capture chance (" + capFullHp + "% -> " + capLowHp + "%)");
			int capNoStatus = BattleManager.CalcCaptureChance(10, 5, 50, 100, false);
			int capWithStatus = BattleManager.CalcCaptureChance(10, 5, 50, 100, true);
			Assert(capWithStatus > capNoStatus, "Abnormal status increases capture chance (" + capNoStatus + "% -> " + capWithStatus + "%)");
			int capMaxBound = BattleManager.CalcCaptureChance(99, 1, 1, 100, true);
			int capMinBound = BattleManager.CalcCaptureChance(1, 6, 100, 100, false);
			Assert(capMaxBound <= 90 && capMinBound >= 5, "Capture chance bounded in [5, 90] (min=" + capMinBound + ", max=" + capMaxBound + ")");
			int capZeroHp = BattleManager.CalcCaptureChance(10, 5, 0, 0, false);
			Assert(capZeroHp >= 5 && capZeroHp <= 90, "CalcCaptureChance handles maxHp=0 without division by zero (got " + capZeroHp + ")");

			// 51b. Flee probability formula bounds, speed monotonicity, and zero-division safety
			int fleeSlow = BattleManager.CalcFleeChance(10, 5, 10, 100);
			int fleeFast = BattleManager.CalcFleeChance(10, 100, 10, 5);
			Assert(fleeFast > fleeSlow, "Higher player SPD increases flee chance (" + fleeSlow + "% -> " + fleeFast + "%)");
			int fleeHigh = BattleManager.CalcFleeChance(99, 500, 1, 1);
			int fleeLow = BattleManager.CalcFleeChance(1, 1, 99, 500);
			Assert(fleeHigh <= 95 && fleeLow >= 40, "Flee chance bounded in [40, 95] (min=" + fleeLow + ", max=" + fleeHigh + ")");
			int fleeZero = BattleManager.CalcFleeChance(10, 0, 10, 0);
			Assert(fleeZero >= 40 && fleeZero <= 95, "CalcFleeChance handles zero speeds without division by zero (got " + fleeZero + ")");

			object sessDict = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
			Type pendingTurnType = typeof(BattleManager).GetNestedType("PendingTurn", BindingFlags.NonPublic);

			// 51c. Boss capture protection (IsBoss=true / HP>=10000)
			NpcInfo bossNpc = new NpcInfo();
			bossNpc.NpcID = 17999; bossNpc.Name = "Test BOSS"; bossNpc.Level = 1;
			bossNpc.HP = 15000; bossNpc.SP = 50; bossNpc.Catchable = true; bossNpc.IsBoss = true;
			List<NpcInfo> bossList = new List<NpcInfo>();
			bossList.Add(bossNpc);
			Assert(BattleManager.StartWildBattle(p1, bossList, 140), "Started Boss battle");
			DrainOutgoingPackets(p1);
			object[] tArgs1 = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, tArgs1) && tArgs1[1] != null, "Retrieved Boss session");
			object bossSess = tArgs1[1];
			List<Game.Battle.MobFighter> bossMobs = (List<Game.Battle.MobFighter>)bossSess.GetType().GetField("Mobs").GetValue(bossSess);
			Assert(!BattleManager.IsTargetCapturable(bossSess, bossMobs[0]), "Boss target rejected by IsTargetCapturable");
			object capTurn1 = Activator.CreateInstance(pendingTurnType);
			pendingTurnType.GetField("ActorIndex").SetValue(capTurn1, 0);
			pendingTurnType.GetField("ParticipantIndex").SetValue(capTurn1, 0);
			pendingTurnType.GetField("DstX").SetValue(capTurn1, bossMobs[0].GridX);
			pendingTurnType.GetField("DstY").SetValue(capTurn1, bossMobs[0].GridY);
			pendingTurnType.GetField("SkillId").SetValue(capTurn1, (ushort)10008);
			bool bossCaptured = BattleManager.ExecutePlayerCaptureTurn(bossSess, p1, capTurn1);
			List<byte[]> bossCapPkts = DrainOutgoingPackets(p1);
			Assert(!bossCaptured && HasAC50SkillId(bossCapPkts, 10009), "Boss capture attempt rejected with fail packet skillId=10009");
			BattleManager.ForceClear(cid1);

			// 51d. Non-capturable NPC (Catchable=false / prop Type=6)
			NpcInfo propNpc = new NpcInfo();
			propNpc.NpcID = 16000; propNpc.Name = "PropChest"; propNpc.Level = 1;
			propNpc.HP = 100; propNpc.SP = 10; propNpc.Type = 6; propNpc.Catchable = false; propNpc.IsBoss = false;
			List<NpcInfo> propList = new List<NpcInfo>();
			propList.Add(propNpc);
			Assert(BattleManager.StartWildBattle(p1, propList, 140), "Started non-capturable NPC battle");
			DrainOutgoingPackets(p1);
			object[] tArgs2 = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, tArgs2) && tArgs2[1] != null, "Retrieved non-capturable session");
			object propSess = tArgs2[1];
			List<Game.Battle.MobFighter> propMobs = (List<Game.Battle.MobFighter>)propSess.GetType().GetField("Mobs").GetValue(propSess);
			Assert(!BattleManager.IsTargetCapturable(propSess, propMobs[0]), "Non-capturable prop rejected by IsTargetCapturable");
			BattleManager.ForceClear(cid1);

			// 51e. Quest battle protection (eBattleType.quest forbids capturing even normal catchable mobs)
			NpcInfo normalMob = new NpcInfo();
			normalMob.NpcID = 17001; normalMob.Name = "QuestJelly"; normalMob.Level = 1;
			normalMob.HP = 100; normalMob.SP = 10; normalMob.Catchable = true; normalMob.IsBoss = false;
			List<NpcInfo> questList = new List<NpcInfo>();
			questList.Add(normalMob);
			Assert(BattleManager.StartWildBattle(p1, questList, 140, delegate(Player pl, bool won) { }, eBattleType.quest),
				"Started quest battle with normal mob");
			DrainOutgoingPackets(p1);
			object[] tArgs3 = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, tArgs3) && tArgs3[1] != null, "Retrieved quest session");
			object questSess = tArgs3[1];
			List<Game.Battle.MobFighter> questMobs = (List<Game.Battle.MobFighter>)questSess.GetType().GetField("Mobs").GetValue(questSess);
			Assert(!BattleManager.IsTargetCapturable(questSess, questMobs[0]), "Quest battle mob rejected by IsTargetCapturable");
			object capTurn3 = Activator.CreateInstance(pendingTurnType);
			pendingTurnType.GetField("ActorIndex").SetValue(capTurn3, 0);
			pendingTurnType.GetField("ParticipantIndex").SetValue(capTurn3, 0);
			pendingTurnType.GetField("DstX").SetValue(capTurn3, questMobs[0].GridX);
			pendingTurnType.GetField("DstY").SetValue(capTurn3, questMobs[0].GridY);
			pendingTurnType.GetField("SkillId").SetValue(capTurn3, (ushort)10008);
			bool questCaptured = BattleManager.ExecutePlayerCaptureTurn(questSess, p1, capTurn3);
			List<byte[]> questCapPkts = DrainOutgoingPackets(p1);
			Assert(!questCaptured && HasAC50SkillId(questCapPkts, 10009), "Quest battle capture attempt rejected with fail packet skillId=10009");
			BattleManager.ForceClear(cid1);

			// 51f. Normal wild battle with catchable mob is allowed
			Assert(BattleManager.StartWildBattle(p1, questList, 140), "Started normal wild battle");
			object[] tArgs4 = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, tArgs4) && tArgs4[1] != null, "Retrieved normal session");
			object normSess = tArgs4[1];
			List<Game.Battle.MobFighter> normMobs = (List<Game.Battle.MobFighter>)normSess.GetType().GetField("Mobs").GetValue(normSess);
			Assert(BattleManager.IsTargetCapturable(normSess, normMobs[0]), "Normal wild catchable mob passes IsTargetCapturable");
			BattleManager.ForceClear(cid1);
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			p1.SetActivePet(prevActivePet, false);
			p1.FillHP();
			p1.FillSP();
			DrainOutgoingPackets(p1);
		}
	}

	public static void T59_Battle_PetDeathAmityAndSkillExpWiring(Phase4Ctx c)
	{
		Console.WriteLine("[Test 59] Battle Pet Death Amity Penalty (No Double-Deduct), Revive Continuation, Skill EXP Wiring & Defeat/Flee Cleanup");
		Player p1 = c.P1, p2 = c.P2;
		uint cid1 = c.Cid1, cid2 = c.Cid2;
		GameMap sharedMap = c.Map;

		FieldInfo skillsField = typeof(SkillDatLoader).GetField("_skills", BindingFlags.NonPublic | BindingFlags.Static);
		Dictionary<ushort, SkillInfo> skillDict = (Dictionary<ushort, SkillInfo>)skillsField.GetValue(null);
		byte prevActivePet = p1.ActivePetSlot;

		PetData pet1 = PetHelper.CreateByNpcId(14162);
		pet1.Level = 15;
		pet1.Con = 10;
		pet1.Int = 20;
		pet1.Wis = 20;
		pet1.Agi = 200;
		pet1.Amity = 2;
		pet1.SkillIDs = new ushort[] { 11016, 0, 0 };
		pet1.SkillLvs = new byte[] { 1, 1, 1 };
		pet1.SkillExps = new uint[] { 0u, 0u, 0u };
		pet1.FullRestore();
		Assert(p1.AddPet(pet1, false), "Added pet1 to slot 1 for T59");
		Assert(p1.SetActivePet(pet1.Slot, false), "Set pet1 active for T59");

		try
		{
			SkillInfo skRevive = new SkillInfo();
			skRevive.SkillID = 65019;
			skRevive.Name = "\u5fa9\u6d3bT59";
			skRevive.EffectType = 8;
			skRevive.IsAllyTarget = true;
			skRevive.SpCost = 5;
			skRevive.Power = 1.0;
			skRevive.TargetCount = 1;
			skillDict[65019] = skRevive;

			BattleManager.ForceClear(cid1);
			BattleManager.ForceClear(cid2);
			PartyManager.Leave(p2);
			PartyManager.Leave(p1);

			p1.CurMap = sharedMap;
			p2.CurMap = sharedMap;
			p1.FillHP();
			p1.FillSP();
			p2.FillHP();
			p2.FillSP();
			p1.SetBaseStat((byte)30, (ushort)10);
			p2.SetBaseStat((byte)30, (ushort)10);

			string partyMsg;
			Assert(PartyManager.Invite(p1, p2, out partyMsg) && PartyManager.AcceptInvite(p2, cid1, out partyMsg),
				"Formed 2-player party for T59 co-op pet death & revive test");

			NpcInfo boss = new NpcInfo();
			boss.NpcID = 17998;
			boss.Name = "T59 Boss";
			boss.Level = 10;
			boss.HP = 5000;
			boss.SP = 100;
			boss.STR = 500;
			boss.CON = 1;
			boss.AGI = 1;
			boss.IsBoss = true;
			List<NpcInfo> bossList = new List<NpcInfo>();
			bossList.Add(boss);

			Assert(BattleManager.StartWildBattle(p1, bossList, 140), "Started co-op Boss battle for T59");
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);

			object sessDict = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
			MethodInfo tryGetMi = sessDict.GetType().GetMethod("TryGetValue");
			object[] tArgs = new object[] { cid1, null };
			Assert((bool)tryGetMi.Invoke(sessDict, tArgs) && tArgs[1] != null, "Retrieved co-op BattleSession");
			object sess = tArgs[1];
			Type sessType = sess.GetType();
			System.Collections.IList partsList = (System.Collections.IList)sessType.GetField("Participants").GetValue(sess);
			Assert(partsList.Count == 2, "Co-op session has 2 participants");
			object part0 = partsList[0];
			object part1 = partsList[1];
			byte petGx = (byte)part0.GetType().GetField("PetGridX").GetValue(part0);
			byte petGy = (byte)part0.GetType().GetField("PetGridY").GetValue(part0);
			byte p1Gx = (byte)part0.GetType().GetField("GridX").GetValue(part0);
			byte p1Gy = (byte)part0.GetType().GetField("GridY").GetValue(part0);
			byte p2Gx = (byte)part1.GetType().GetField("GridX").GetValue(part1);
			byte p2Gy = (byte)part1.GetType().GetField("GridY").GetValue(part1);
			object petStatus = part0.GetType().GetField("PetStatus").GetValue(part0);
			MethodInfo stApply = petStatus.GetType().GetMethod("Apply");
			MethodInfo stHasAny = petStatus.GetType().GetMethod("HasAny");
			List<Game.Battle.MobFighter> mobs = (List<Game.Battle.MobFighter>)sessType.GetField("Mobs").GetValue(sess);
			Game.Battle.MobFighter mob0 = mobs[0];

			MethodInfo procRoundMi = typeof(BattleManager).GetMethod("ProcessRoundStartStatuses", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo handleDeathMi = typeof(BattleManager).GetMethod("HandlePetDeathInBattle", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo execSkillMi = typeof(BattleManager).GetMethod("ExecutePlayerSkillTurn", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo execMobMi = typeof(BattleManager).GetMethod("ExecuteMobTurn", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo execConfMi = typeof(BattleManager).GetMethod("ExecuteConfusedTurn", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo execPetMi = typeof(BattleManager).GetMethod("ExecuteParticipantPetTurn", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo finishMi = typeof(BattleManager).GetMethod("FinishBattle", BindingFlags.NonPublic | BindingFlags.Static);
			Type pendingTurnType = typeof(BattleManager).GetNestedType("PendingTurn", BindingFlags.NonPublic);

			// 59a. Poison tick kills pet -> Player.OnPetDeath deducts amity 2 -> 1, clears statuses, emits AC 8,2; duplicate death does NOT deduct again
			pet1.CurHP = 1;
			stApply.Invoke(petStatus, new object[] { BattleStatusType.Poison, 2 });
			stApply.Invoke(petStatus, new object[] { BattleStatusType.Freeze, 2 });
			DrainOutgoingPackets(p1);
			procRoundMi.Invoke(null, new object[] { sess });
			List<byte[]> poisonDeathPkts = DrainOutgoingPackets(p1);
			Assert(pet1.CurHP == 0 && pet1.IsDead, "Poison tick reduced pet1 CurHP to 0");
			Assert(pet1.Amity == 1, "Poison death deducted pet1 Amity 2 -> 1 (got " + pet1.Amity + ")");
			Assert(!(bool)stHasAny.Invoke(petStatus, null), "Poison death cleared all pet1 abnormal statuses");
			Assert(HasPetStatPacket(poisonDeathPkts, pet1.Slot, 25, 0u, 0u), "Poison death emitted AC 8,2 statId=25 val=0");

			// Duplicate death guard: calling HandlePetDeathInBattle & ProcessRoundStartStatuses again must not deduct Amity again
			handleDeathMi.Invoke(null, new object[] { sess, part0, true });
			procRoundMi.Invoke(null, new object[] { sess });
			Assert(pet1.Amity == 1, "Duplicate death guard kept pet1 Amity at 1 (got " + pet1.Amity + ")");

			// 59b. Teammate p2 revives fallen pet1, then pet1 acts in next round & gains skill EXP via Player.AddPetSkillExp
			object revPetTurn = Activator.CreateInstance(pendingTurnType);
			pendingTurnType.GetField("ActorIndex").SetValue(revPetTurn, 0);
			pendingTurnType.GetField("ParticipantIndex").SetValue(revPetTurn, 1);
			pendingTurnType.GetField("DstX").SetValue(revPetTurn, petGx);
			pendingTurnType.GetField("DstY").SetValue(revPetTurn, petGy);
			pendingTurnType.GetField("SkillId").SetValue(revPetTurn, (ushort)65019);
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);
			execSkillMi.Invoke(null, new object[] { sess, p2, revPetTurn });
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);
			Assert(pet1.CurHP > 0 && !pet1.IsDead, "Teammate p2 revive restored pet1 CurHP > 0 (CurHP=" + pet1.CurHP + ")");
			Assert(!(bool)part0.GetType().GetField("PetDeathProcessed").GetValue(part0), "Revive reset PetDeathProcessed to false");

			// Next round: p1 & p2 defend, revived pet1 casts skill 11016 (highest SPD -> dispatches first)
			pet1.CurSP = pet1.FullSP;
			sessType.GetField("WaitingForAnim").SetValue(sess, false);
			sessType.GetField("WaitingForAction").SetValue(sess, true);
			sessType.GetField("PendingPlayerCmd").SetValue(sess, null);
			sessType.GetField("PendingPetCmd").SetValue(sess, null);
			part0.GetType().GetField("PendingPlayerCmd").SetValue(part0, null);
			part0.GetType().GetField("PendingPetCmd").SetValue(part0, null);
			part1.GetType().GetField("PendingPlayerCmd").SetValue(part1, null);
			int mobHpBeforePetSkill = mob0.CurHP;
			DrainOutgoingPackets(p1);
			BattleManager.OnPlayerAction(p1, p1Gx, p1Gy, p1Gx, p1Gy, 60021);
			BattleManager.OnPlayerAction(p2, p2Gx, p2Gy, p2Gx, p2Gy, 60021);
			BattleManager.OnPlayerAction(p1, petGx, petGy, mob0.GridX, mob0.GridY, 11016);
			List<byte[]> petSkillPkts = DrainOutgoingPackets(p1);
			Assert(mob0.CurHP < mobHpBeforePetSkill, "Revived pet1 acted and damaged Boss (" + mobHpBeforePetSkill + " -> " + mob0.CurHP + ")");
			Assert(pet1.SkillExps[0] == 50u && pet1.SkillLvs[0] >= 2, "Pet skill 11016 gained 50 EXP (exp=" + pet1.SkillExps[0] + ", lv=" + pet1.SkillLvs[0] + ")");
			Assert(HasPetStatPacket(petSkillPkts, pet1.Slot, 111, 50u, 11016u), "Pet skill cast emitted AC 8,2 statId=111 (EXP=50, skill=11016)");

			// Skill level-up via delegated Player.AddPetSkillExp -> emits both statId=110 (targetLv) and statId=111 (EXP=reqNext)
			byte targetLv = (byte)(pet1.SkillLvs[0] + 1);
			uint reqNext = SkillDatLoader.CumulativeExpForLevel(targetLv);
			pet1.SkillExps[0] = (reqNext > 50u) ? (reqNext - 50u) : 0u;
			pet1.CurSP = pet1.FullSP;
			object petLvUpTurn = Activator.CreateInstance(pendingTurnType);
			pendingTurnType.GetField("ActorIndex").SetValue(petLvUpTurn, -1);
			pendingTurnType.GetField("ParticipantIndex").SetValue(petLvUpTurn, 0);
			pendingTurnType.GetField("DstX").SetValue(petLvUpTurn, mob0.GridX);
			pendingTurnType.GetField("DstY").SetValue(petLvUpTurn, mob0.GridY);
			pendingTurnType.GetField("SkillId").SetValue(petLvUpTurn, (ushort)11016);
			DrainOutgoingPackets(p1);
			execPetMi.Invoke(null, new object[] { sess, part0, pet1, petLvUpTurn });
			List<byte[]> petLvUpPkts = DrainOutgoingPackets(p1);
			Assert(pet1.SkillLvs[0] == targetLv && pet1.SkillExps[0] == reqNext,
				"Pet skill 11016 leveled up to Lv" + targetLv + " with cumulative EXP=" + pet1.SkillExps[0]);
			Assert(HasPetStatPacket(petLvUpPkts, pet1.Slot, 110, (uint)targetLv, 11016u) && HasPetStatPacket(petLvUpPkts, pet1.Slot, 111, reqNext, 11016u),
				"Pet skill level-up emitted AC 8,2 statId=110 (Lv" + targetLv + ") & statId=111 (EXP=" + reqNext + ")");

			BattleManager.ForceClear(cid1);
			BattleManager.ForceClear(cid2);
			PartyManager.Leave(p2);
			PartyManager.Leave(p1);

			// Solo battle for 59c (mob kill + floor 0), 59d (confused kill), 59e (flee with dead pet)
			p1.FillHP();
			p1.FillSP();
			pet1.Amity = 1;
			pet1.CurHP = 1;
			pet1.CurSP = pet1.FullSP;
			Assert(BattleManager.StartWildBattle(p1, bossList, 140), "Started solo Boss battle for T59c-e");
			DrainOutgoingPackets(p1);
			object[] sArgs = new object[] { cid1, null };
			Assert((bool)tryGetMi.Invoke(sessDict, sArgs) && sArgs[1] != null, "Retrieved solo BattleSession");
			object soloSess = sArgs[1];
			System.Collections.IList soloParts = (System.Collections.IList)sessType.GetField("Participants").GetValue(soloSess);
			object soloPart0 = soloParts[0];
			object soloPetStatus = soloPart0.GetType().GetField("PetStatus").GetValue(soloPart0);
			List<Game.Battle.MobFighter> soloMobs = (List<Game.Battle.MobFighter>)sessType.GetField("Mobs").GetValue(soloSess);
			Game.Battle.MobFighter soloMob = soloMobs[0];

			// 59c. Mob attack kills pet -> Amity 1 -> 0, status cleared, AC 8,2 synced
			stApply.Invoke(soloPetStatus, new object[] { BattleStatusType.Freeze, 2 });
			List<byte[]> mobKillPkts = new List<byte[]>();
			for (int attempt = 0; attempt < 60 && pet1.CurHP > 0; attempt++)
			{
				p1.CurHP = p1.FullHP;
				DrainOutgoingPackets(p1);
				execMobMi.Invoke(null, new object[] { soloSess, soloMob });
				List<byte[]> stepPkts = DrainOutgoingPackets(p1);
				if (pet1.CurHP <= 0) mobKillPkts = stepPkts;
			}
			Assert(pet1.CurHP == 0 && pet1.IsDead, "Mob attack killed pet1");
			Assert(pet1.Amity == 0, "Mob kill deducted pet1 Amity 1 -> 0 (got " + pet1.Amity + ")");
			Assert(!(bool)stHasAny.Invoke(soloPetStatus, null), "Mob kill cleared pet1 abnormal statuses");
			Assert(HasPetStatPacket(mobKillPkts, pet1.Slot, 25, 0u, 0u), "Mob kill emitted AC 8,2 statId=25 val=0");

			// Floor at 0: revive and kill again at Amity=0 -> stays 0 without underflow
			p1.RevivePet(pet1.Slot, 1, 0, false, false);
			soloPart0.GetType().GetField("PetDeathProcessed").SetValue(soloPart0, false);
			stApply.Invoke(soloPetStatus, new object[] { BattleStatusType.Poison, 2 });
			procRoundMi.Invoke(null, new object[] { soloSess });
			DrainOutgoingPackets(p1);
			Assert(pet1.CurHP == 0 && pet1.Amity == 0, "Pet death at Amity=0 stayed clamped at 0");

			// 59d. Confused attack kills pet -> Amity 5 -> 4, status cleared, AC 8,2 synced
			p1.RevivePet(pet1.Slot, 1, 0, false, false);
			soloPart0.GetType().GetField("PetDeathProcessed").SetValue(soloPart0, false);
			pet1.Amity = 5;
			stApply.Invoke(soloPetStatus, new object[] { BattleStatusType.Seal, 2 });
			int savedMobHp = soloMob.CurHP;
			soloMob.CurHP = 0; // pet1 is now the sole living non-self target for confused player
			DrainOutgoingPackets(p1);
			execConfMi.Invoke(null, new object[] { soloSess, (byte)4, (byte)2, 500, Affinity.Normal, 2, "Player " + cid1, (ushort)10001 });
			soloMob.CurHP = savedMobHp;
			List<byte[]> confKillPkts = DrainOutgoingPackets(p1);
			Assert(pet1.CurHP == 0 && pet1.IsDead, "Confused attack killed pet1");
			Assert(pet1.Amity == 4, "Confused kill deducted pet1 Amity 5 -> 4 (got " + pet1.Amity + ")");
			Assert(!(bool)stHasAny.Invoke(soloPetStatus, null), "Confused kill cleared pet1 abnormal statuses");
			Assert(HasPetStatPacket(confKillPkts, pet1.Slot, 25, 0u, 0u), "Confused kill emitted AC 8,2 statId=25 val=0");

			// 59e. Flee with dead pet -> round resolves immediately without waiting for dead pet, exits cleanly
			sessType.GetField("WaitingForAnim").SetValue(soloSess, false);
			sessType.GetField("WaitingForAction").SetValue(soloSess, true);
			sessType.GetField("PendingPlayerCmd").SetValue(soloSess, null);
			sessType.GetField("PendingPetCmd").SetValue(soloSess, null);
			soloPart0.GetType().GetField("PendingPlayerCmd").SetValue(soloPart0, null);
			soloPart0.GetType().GetField("PendingPetCmd").SetValue(soloPart0, null);
			DrainOutgoingPackets(p1);
			BattleManager.OnPlayerAction(p1, 4, 2, 4, 2, 18001);
			bool stillWaiting = (bool)sessType.GetField("WaitingForAction").GetValue(soloSess);
			Assert(!stillWaiting, "Flee command with dead pet resolved round immediately without deadlocking");
			DrainOutgoingPackets(p1);
			finishMi.Invoke(null, new object[] { soloSess, false, true });
			List<byte[]> fleeExitPkts = DrainOutgoingPackets(p1);
			bool sawFleeExit = fleeExitPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 11 && b[5] == 0; });
			Assert(!BattleManager.IsInBattle(cid1) && sawFleeExit && pet1.Amity == 4,
				"Flee with dead pet exited cleanly with AC 11,0 and preserved Amity=4");

			// 59f. Defeat with dead pet -> exits cleanly, restores player & pet 1/4 HP, no duplicate Amity loss
			p1.FillHP();
			p1.FillSP();
			p1.RevivePet(pet1.Slot, 1, 0, false, false);
			Assert(BattleManager.StartWildBattle(p1, bossList, 140), "Started solo battle for T59f defeat test");
			object[] dArgs = new object[] { cid1, null };
			Assert((bool)tryGetMi.Invoke(sessDict, dArgs) && dArgs[1] != null, "Retrieved defeat BattleSession");
			object defSess = dArgs[1];
			System.Collections.IList defParts = (System.Collections.IList)sessType.GetField("Participants").GetValue(defSess);
			object defPart0 = defParts[0];
			object defPetStatus = defPart0.GetType().GetField("PetStatus").GetValue(defPart0);
			stApply.Invoke(defPetStatus, new object[] { BattleStatusType.Poison, 2 });
			procRoundMi.Invoke(null, new object[] { defSess });
			Assert(pet1.CurHP == 0 && pet1.Amity == 3, "Pet died in T59f (Amity 4 -> 3)");
			p1.CurHP = 0;
			DrainOutgoingPackets(p1);
			finishMi.Invoke(null, new object[] { defSess, false, false });
			List<byte[]> defExitPkts = DrainOutgoingPackets(p1);
			bool sawDefExit = defExitPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 11 && b[5] == 0; });
			int expectedPetDefHp = Math.Max(1, pet1.FullHP / 4);
			Assert(!BattleManager.IsInBattle(cid1) && sawDefExit, "Defeat with dead pet exited cleanly with AC 11,0");
			Assert(p1.CurHP > 0 && pet1.CurHP == expectedPetDefHp && pet1.Amity == 3,
				"Defeat restored player & pet HP (" + pet1.CurHP + "/" + expectedPetDefHp + ") without extra Amity deduction");
			Assert(HasPetStatPacket(defExitPkts, pet1.Slot, 25, (uint)pet1.CurHP, 0u),
				"Defeat emitted AC 8,2 pet HP sync after post-battle revive");
		}
		finally
		{
			skillDict.Remove(65019);
			BattleManager.ForceClear(cid1);
			BattleManager.ForceClear(cid2);
			PartyManager.Leave(p2);
			PartyManager.Leave(p1);
			p1.SetActivePet(prevActivePet, false);
			p1.FillHP();
			p1.FillSP();
			p2.FillHP();
			p2.FillSP();
			if (pet1 != null) pet1.FullRestore();
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);
		}
	}

	private static List<byte[]> ExtractAC50Targets(List<byte[]> pkts)
	{
		List<byte[]> coords = new List<byte[]>();
		if (pkts == null) return coords;
		for (int i = 0; i < pkts.Count; i++)
		{
			byte[] b = pkts[i];
			if (b == null || b.Length < 16 || b[4] != 50 || b[5] != 1) continue;
			int off = 6;
			while (off + 2 <= b.Length)
			{
				int blockLen = b[off] | (b[off + 1] << 8);
				off += 2;
				if (blockLen <= 0 || off + blockLen > b.Length) break;
				int blockEnd = off + blockLen;
				if (off + 6 <= blockEnd)
				{
					byte targetCount = b[off + 5];
					int cur = off + 6;
					for (int t = 0; t < targetCount && cur + 5 <= blockEnd; t++)
					{
						coords.Add(new byte[] { b[cur], b[cur + 1] });
						byte effCount = b[cur + 4];
						cur += 5 + effCount * 6;
					}
				}
				off = blockEnd;
			}
		}
		return coords;
	}

	private static void SetTestPlayerDisconnected(Player pl, bool disconnected)
	{
		if (pl == null) return;
		BindingFlags bf = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
		object sock = typeof(Player).GetField("m_socket", bf).GetValue(pl);
		Type c3 = typeof(SocketClient).BaseType;
		FieldInfo dcField = c3.GetField("m_Disconnected", bf);
		if (dcField != null) dcField.SetValue(sock, disconnected);
	}

	public static void T66_Battle_StatusInteractionsComboRetargetAndDisconnectFlow(Phase4Ctx c)
	{
		Console.WriteLine("[Test 66] Battle Status Interactions (Sleep/Poison/Confuse), Combo Retarget & Party Disconnect Flow");
		Player p1 = c.P1, p2 = c.P2;
		uint cid1 = c.Cid1, cid2 = c.Cid2;
		GameMap sharedMap = c.Map;

		FieldInfo skillsField = typeof(SkillDatLoader).GetField("_skills", BindingFlags.NonPublic | BindingFlags.Static);
		Dictionary<ushort, SkillInfo> skillDict = (Dictionary<ushort, SkillInfo>)skillsField.GetValue(null);
		byte prevActivePet = p1.ActivePetSlot;

		PetData pet1 = PetHelper.CreateByNpcId(14162);
		pet1.Level = 15;
		pet1.Str = 40;
		pet1.Con = 10;
		pet1.Int = 15;
		pet1.Wis = 15;
		pet1.Agi = 30;
		pet1.Amity = 5;
		pet1.FullRestore();
		Assert(p1.AddPet(pet1, false), "Added pet1 for T66");

		try
		{
			// Verify preserved GetAnimWaitMs bounds
			Assert(BattleManager.GetAnimWaitMs(10001, false) == 2200 &&
				BattleManager.GetAnimWaitMs(11016, false) == 3200 &&
				BattleManager.GetAnimWaitMs(10001, true) == 3000 &&
				BattleManager.GetAnimWaitMs(11016, true) == 3800,
				"GetAnimWaitMs preserved exact bounds (2200/3200/3000/3800ms)");

			SkillInfo skSingle = new SkillInfo();
			skSingle.SkillID = 65066;
			skSingle.Name = "T66SingleStrike";
			skSingle.EffectType = 1;
			skSingle.Power = 2.0;
			skSingle.SpCost = 5;
			skSingle.TargetCount = 1;
			skillDict[65066] = skSingle;

			object sessDict = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
			MethodInfo tryGetMi = sessDict.GetType().GetMethod("TryGetValue");
			MethodInfo getMobStatusMi = typeof(BattleManager).GetMethod("GetMobStatus", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo startRoundMi = typeof(BattleManager).GetMethod("StartRound", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo invokeCbMi = typeof(BattleManager).GetMethod("InvokePendingFinishCallback", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo dispatchNextMi = typeof(BattleManager).GetMethod("DispatchNextTurn", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo execSkillMi = typeof(BattleManager).GetMethod("ExecutePlayerSkillTurn", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo execConfMi = typeof(BattleManager).GetMethod("ExecuteConfusedTurn", BindingFlags.NonPublic | BindingFlags.Static);
			Type pendingTurnType = typeof(BattleManager).GetNestedType("PendingTurn", BindingFlags.NonPublic);

			// 66a. Sleep wakes immediately on > 0 damage and does NOT skip the next turn
			BattleManager.ForceClear(cid1);
			p1.CurMap = sharedMap;
			p1.SetActivePet(0, false);
			p1.FillHP();
			p1.FillSP();
			p1.SetBaseStat((byte)28, (ushort)30);
			p1.SetBaseStat((byte)30, (ushort)40);

			NpcInfo sleepMob = new NpcInfo();
			sleepMob.NpcID = 17001; sleepMob.Name = "SleepDummy"; sleepMob.Level = 5;
			sleepMob.HP = 5000; sleepMob.SP = 50; sleepMob.STR = 80; sleepMob.CON = 1; sleepMob.AGI = 5;
			List<NpcInfo> sleepList = new List<NpcInfo>();
			sleepList.Add(sleepMob);
			Assert(BattleManager.StartWildBattle(p1, sleepList, 140), "66a: Started battle for sleep wake-up check");
			DrainOutgoingPackets(p1);

			object[] args66a = new object[] { cid1, null };
			Assert((bool)tryGetMi.Invoke(sessDict, args66a) && args66a[1] != null, "66a: Retrieved BattleSession");
			object sessA = args66a[1];
			Type sessType = sessA.GetType();
			List<Game.Battle.MobFighter> mobsA = (List<Game.Battle.MobFighter>)sessType.GetField("Mobs").GetValue(sessA);
			Game.Battle.MobFighter mobA0 = mobsA[0];
			object mobA0Status = getMobStatusMi.Invoke(null, new object[] { sessA, mobA0 });
			MethodInfo stApply = mobA0Status.GetType().GetMethod("Apply");
			MethodInfo stHas = mobA0Status.GetType().GetMethod("Has");

			stApply.Invoke(mobA0Status, new object[] { BattleStatusType.Sleep, 3 });
			Assert((bool)stHas.Invoke(mobA0Status, new object[] { BattleStatusType.Sleep }), "66a: Applied Sleep(3) to mob");
			BattleManager.OnPlayerAction(p1, 4, 2, mobA0.GridX, mobA0.GridY, 10001);
			DrainOutgoingPackets(p1);
			Assert(!(bool)stHas.Invoke(mobA0Status, new object[] { BattleStatusType.Sleep }), "66a: >0 damage immediately removed Sleep");

			// Advance mob's queued turn -> woken mob MUST act (damage p1) and NOT skip with EffectCodeSleep
			int p1HpBeforeWakeAct = p1.CurHP;
			sessType.GetField("WaitingForAnim").SetValue(sessA, false);
			dispatchNextMi.Invoke(null, new object[] { sessA });
			List<byte[]> wakeActPkts = DrainOutgoingPackets(p1);
			Assert(p1.CurHP < p1HpBeforeWakeAct && !HasAC50EffectCode(wakeActPkts, BattleManager.EffectCodeSleep),
				"66a: Woken mob acted without skipping turn (p1HP=" + p1HpBeforeWakeAct + " -> " + p1.CurHP + ")");
			BattleManager.ForceClear(cid1);

			// 66b-1. Lethal poison at round start kills last mob -> FinishBattle(win) immediately without hanging
			p1.FillHP();
			p1.FillSP();
			bool poisonWinCbFired = false;
			bool poisonWinCbResult = false;
			NpcInfo pWinMob = new NpcInfo();
			pWinMob.NpcID = 17001; pWinMob.Name = "PoisonWinMob"; pWinMob.Level = 3;
			pWinMob.HP = 200; pWinMob.SP = 10; pWinMob.STR = 5; pWinMob.CON = 1; pWinMob.AGI = 5;
			List<NpcInfo> pWinList = new List<NpcInfo>();
			pWinList.Add(pWinMob);
			Assert(BattleManager.StartWildBattle(p1, pWinList, 140, delegate(Player pl, bool won)
			{
				poisonWinCbFired = true;
				poisonWinCbResult = won;
			}, eBattleType.quest), "66b-1: Started battle for lethal poison win test");
			DrainOutgoingPackets(p1);

			object[] argsWin = new object[] { cid1, null };
			Assert((bool)tryGetMi.Invoke(sessDict, argsWin) && argsWin[1] != null, "66b-1: Retrieved poison-win session");
			object sessWin = argsWin[1];
			List<Game.Battle.MobFighter> winMobs = (List<Game.Battle.MobFighter>)sessType.GetField("Mobs").GetValue(sessWin);
			winMobs[0].CurHP = 1;
			object winMobStatus = getMobStatusMi.Invoke(null, new object[] { sessWin, winMobs[0] });
			stApply.Invoke(winMobStatus, new object[] { BattleStatusType.Poison, 2 });
			startRoundMi.Invoke(null, new object[] { sessWin, true });
			invokeCbMi.Invoke(null, new object[] { sessWin });
			List<byte[]> pWinPkts = DrainOutgoingPackets(p1);
			bool winEnded = (bool)sessType.GetField("Ended").GetValue(sessWin);
			bool winWaiting = (bool)sessType.GetField("WaitingForAction").GetValue(sessWin);
			bool sawWinExit = pWinPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 11 && b[5] == 0; });
			Assert(winEnded && !winWaiting && !BattleManager.IsInBattle(cid1) && sawWinExit && poisonWinCbFired && poisonWinCbResult,
				"66b-1: Round-start lethal poison on last mob immediately finished battle as Victory");

			// 66b-2. Lethal poison at round start wipes player & pet -> FinishBattle(defeat), pet Amity deducted once
			p1.FillHP();
			p1.FillSP();
			pet1.Amity = 5;
			pet1.FullRestore();
			p1.SetActivePet(pet1.Slot, false);
			bool poisonLossCbFired = false;
			bool poisonLossCbResult = true;
			NpcInfo pLossMob = new NpcInfo();
			pLossMob.NpcID = 17001; pLossMob.Name = "PoisonLossMob"; pLossMob.Level = 5;
			pLossMob.HP = 5000; pLossMob.SP = 10; pLossMob.STR = 5; pLossMob.CON = 1; pLossMob.AGI = 5;
			List<NpcInfo> pLossList = new List<NpcInfo>();
			pLossList.Add(pLossMob);
			Assert(BattleManager.StartWildBattle(p1, pLossList, 140, delegate(Player pl, bool won)
			{
				poisonLossCbFired = true;
				poisonLossCbResult = won;
			}, eBattleType.quest), "66b-2: Started battle for lethal poison defeat & pet death test");
			DrainOutgoingPackets(p1);

			object[] argsLoss = new object[] { cid1, null };
			Assert((bool)tryGetMi.Invoke(sessDict, argsLoss) && argsLoss[1] != null, "66b-2: Retrieved poison-loss session");
			object sessLoss = argsLoss[1];
			System.Collections.IList lossParts = (System.Collections.IList)sessType.GetField("Participants").GetValue(sessLoss);
			object lossPart0 = lossParts[0];
			object lossPStatus = lossPart0.GetType().GetField("PlayerStatus").GetValue(lossPart0);
			object lossPetStatus = lossPart0.GetType().GetField("PetStatus").GetValue(lossPart0);
			p1.CurHP = 1;
			pet1.CurHP = 1;
			stApply.Invoke(lossPStatus, new object[] { BattleStatusType.Poison, 2 });
			stApply.Invoke(lossPetStatus, new object[] { BattleStatusType.Poison, 2 });
			startRoundMi.Invoke(null, new object[] { sessLoss, true });
			invokeCbMi.Invoke(null, new object[] { sessLoss });
			List<byte[]> pLossPkts = DrainOutgoingPackets(p1);
			bool lossEnded = (bool)sessType.GetField("Ended").GetValue(sessLoss);
			bool lossWaiting = (bool)sessType.GetField("WaitingForAction").GetValue(sessLoss);
			bool sawLossExit = pLossPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 11 && b[5] == 0; });
			Assert(lossEnded && !lossWaiting && !BattleManager.IsInBattle(cid1) && sawLossExit && poisonLossCbFired && !poisonLossCbResult,
				"66b-2: Round-start lethal poison wipe immediately finished battle as Defeat");
			Assert(pet1.Amity == 4, "66b-2: Pet poison death deducted Amity exactly once (5 -> 4, got " + pet1.Amity + ")");

			// 66c. Confused target selection never hits dead units or fled teammates
			BattleManager.ForceClear(cid1);
			BattleManager.ForceClear(cid2);
			PartyManager.Leave(p2);
			PartyManager.Leave(p1);
			p1.SetActivePet(0, false);
			p1.CurMap = sharedMap;
			p2.CurMap = sharedMap;
			p1.FillHP(); p1.FillSP();
			p2.FillHP(); p2.FillSP();
			string partyMsg;
			Assert(PartyManager.Invite(p1, p2, out partyMsg) && PartyManager.AcceptInvite(p2, cid1, out partyMsg),
				"66c: Formed 2-player party for confused target filtering test");
			NpcInfo cMob0 = new NpcInfo();
			cMob0.NpcID = 17001; cMob0.Name = "DeadMob"; cMob0.Level = 5; cMob0.HP = 500; cMob0.SP = 10; cMob0.STR = 5; cMob0.CON = 1; cMob0.AGI = 5;
			NpcInfo cMob1 = new NpcInfo();
			cMob1.NpcID = 17002; cMob1.Name = "AliveMob"; cMob1.Level = 5; cMob1.HP = 5000; cMob1.SP = 10; cMob1.STR = 5; cMob1.CON = 1; cMob1.AGI = 5;
			List<NpcInfo> confMobs = new List<NpcInfo>();
			confMobs.Add(cMob0);
			confMobs.Add(cMob1);
			Assert(BattleManager.StartWildBattle(p1, confMobs, 140), "66c: Started 2-player 2-mob battle");
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);

			object[] argsConf = new object[] { cid1, null };
			Assert((bool)tryGetMi.Invoke(sessDict, argsConf) && argsConf[1] != null, "66c: Retrieved co-op session");
			object sessConf = argsConf[1];
			System.Collections.IList confParts = (System.Collections.IList)sessType.GetField("Participants").GetValue(sessConf);
			object confPart0 = confParts[0];
			object confPart1 = confParts[1];
			byte confP1Gx = (byte)confPart0.GetType().GetField("GridX").GetValue(confPart0);
			byte confP1Gy = (byte)confPart0.GetType().GetField("GridY").GetValue(confPart0);
			byte confP2Gx = (byte)confPart1.GetType().GetField("GridX").GetValue(confPart1);
			byte confP2Gy = (byte)confPart1.GetType().GetField("GridY").GetValue(confPart1);
			List<Game.Battle.MobFighter> confMobList = (List<Game.Battle.MobFighter>)sessType.GetField("Mobs").GetValue(sessConf);
			confMobList[0].CurHP = 0; // dead mob
			confPart1.GetType().GetField("Fled").SetValue(confPart1, true); // fled teammate
			int p2HpBeforeConf = p2.CurHP;
			int aliveMobHpBeforeConf = confMobList[1].CurHP;
			bool hitInvalidTarget = false;
			for (int iter = 0; iter < 12; iter++)
			{
				DrainOutgoingPackets(p1);
				execConfMi.Invoke(null, new object[] { sessConf, confP1Gx, confP1Gy, 100, Affinity.Normal, 2, "Player " + cid1, (ushort)10001 });
				List<byte[]> cPkts = DrainOutgoingPackets(p1);
				List<byte[]> cTargets = ExtractAC50Targets(cPkts);
				for (int ti = 0; ti < cTargets.Count; ti++)
				{
					byte tx = cTargets[ti][0], ty = cTargets[ti][1];
					if ((tx == confP2Gx && ty == confP2Gy) || (tx == confMobList[0].GridX && ty == confMobList[0].GridY))
					{
						hitInvalidTarget = true;
					}
				}
			}
			Assert(!hitInvalidTarget && p2.CurHP == p2HpBeforeConf && confMobList[0].CurHP == 0 && confMobList[1].CurHP < aliveMobHpBeforeConf,
				"66c: Confused attacks never hit dead mob or fled teammate (aliveMobHP=" + confMobList[1].CurHP + ")");
			BattleManager.ForceClear(cid1);
			BattleManager.ForceClear(cid2);
			PartyManager.Leave(p2);
			PartyManager.Leave(p1);

			// 66d. Combo retarget when primary target dies mid-combo & single-target skill retarget on dead target
			p1.FillHP(); p1.FillSP();
			p1.SetBaseStat((byte)28, (ushort)50);
			p1.SetBaseStat((byte)30, (ushort)30);
			pet1.FullRestore();
			p1.SetActivePet(pet1.Slot, false);
			NpcInfo comboM0 = new NpcInfo();
			comboM0.NpcID = 17001; comboM0.Name = "LowHpPrimary"; comboM0.Level = 1; comboM0.HP = 1; comboM0.SP = 10; comboM0.STR = 1; comboM0.CON = 1; comboM0.AGI = 1;
			NpcInfo comboM1 = new NpcInfo();
			comboM1.NpcID = 17002; comboM1.Name = "SurvivorMob"; comboM1.Level = 5; comboM1.HP = 5000; comboM1.SP = 10; comboM1.STR = 1; comboM1.CON = 1; comboM1.AGI = 1;
			List<NpcInfo> comboMobs = new List<NpcInfo>();
			comboMobs.Add(comboM0);
			comboMobs.Add(comboM1);
			Assert(BattleManager.StartWildBattle(p1, comboMobs, 140), "66d: Started 2-mob battle for combo retarget test");
			DrainOutgoingPackets(p1);

			object[] argsCombo = new object[] { cid1, null };
			Assert((bool)tryGetMi.Invoke(sessDict, argsCombo) && argsCombo[1] != null, "66d: Retrieved combo session");
			object sessCombo = argsCombo[1];
			List<Game.Battle.MobFighter> cMobList = (List<Game.Battle.MobFighter>)sessType.GetField("Mobs").GetValue(sessCombo);
			Game.Battle.MobFighter cm0 = cMobList[0];
			Game.Battle.MobFighter cm1 = cMobList[1];
			cm0.CurHP = 1;
			int cm1HpBefore = cm1.CurHP;

			// Both player (4,2) and pet (3,2) target cm0 (1,2) -> simultaneous combo keeps both hits locked on cm0
			// even when hit #1 kills cm0; surviving cm1 stays untouched until a subsequent non-combo action targets dead cm0.
			BattleManager.OnPlayerAction(p1, 4, 2, cm0.GridX, cm0.GridY, 10001);
			BattleManager.OnPlayerAction(p1, 3, 2, cm0.GridX, cm0.GridY, 10001);
			List<byte[]> comboPkts = DrainOutgoingPackets(p1);
			List<byte[]> comboTargets = ExtractAC50Targets(comboPkts);
			Assert(cm0.CurHP == 0 && cm1.CurHP == cm1HpBefore,
				"66d: Simultaneous combo killed primary (HP=0) without splitting 2nd hit onto survivor (" + cm1HpBefore + " -> " + cm1.CurHP + ")");
			Assert(comboTargets.Count == 2 &&
				comboTargets[0][0] == cm0.GridX && comboTargets[0][1] == cm0.GridY &&
				comboTargets[1][0] == cm0.GridX && comboTargets[1][1] == cm0.GridY,
				"66d: AC 50,1 simultaneous combo blocks both struck primary (1,2)");

			// Single-target skill targeting already-dead cm0 (1,2) retargets to surviving cm1 (1,3)
			int cm1HpBeforeSkill = cm1.CurHP;
			object deadTargetTurn = Activator.CreateInstance(pendingTurnType);
			pendingTurnType.GetField("ActorIndex").SetValue(deadTargetTurn, 0);
			pendingTurnType.GetField("ParticipantIndex").SetValue(deadTargetTurn, 0);
			pendingTurnType.GetField("DstX").SetValue(deadTargetTurn, cm0.GridX);
			pendingTurnType.GetField("DstY").SetValue(deadTargetTurn, cm0.GridY);
			pendingTurnType.GetField("SkillId").SetValue(deadTargetTurn, (ushort)65066);
			execSkillMi.Invoke(null, new object[] { sessCombo, p1, deadTargetTurn });
			List<byte[]> singlePkts = DrainOutgoingPackets(p1);
			List<byte[]> singleTargets = ExtractAC50Targets(singlePkts);
			Assert(cm0.CurHP == 0 && cm1.CurHP < cm1HpBeforeSkill &&
				singleTargets.Count == 1 && singleTargets[0][0] == cm1.GridX && singleTargets[0][1] == cm1.GridY,
				"66d: Single-target skill on dead target retargeted to surviving mob (1,3)");
			BattleManager.ForceClear(cid1);

			// 66e. Party battle teammate disconnect / death does not stall round progression
			p1.SetActivePet(0, false);
			p2.SetActivePet(0, false);
			p1.FillHP(); p1.FillSP();
			p2.FillHP(); p2.FillSP();
			Assert(PartyManager.Invite(p1, p2, out partyMsg) && PartyManager.AcceptInvite(p2, cid1, out partyMsg),
				"66e: Formed 2-player party for disconnect/death flow test");
			NpcInfo dcMob = new NpcInfo();
			dcMob.NpcID = 17001; dcMob.Name = "PartyDummy"; dcMob.Level = 5; dcMob.HP = 5000; dcMob.SP = 10; dcMob.STR = 5; dcMob.CON = 1; dcMob.AGI = 1;
			List<NpcInfo> dcList = new List<NpcInfo>();
			dcList.Add(dcMob);
			Assert(BattleManager.StartWildBattle(p1, dcList, 140), "66e: Started 2-player party battle");
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);

			object[] argsDc = new object[] { cid1, null };
			Assert((bool)tryGetMi.Invoke(sessDict, argsDc) && argsDc[1] != null, "66e: Retrieved party session");
			object sessDc = argsDc[1];
			System.Collections.IList dcParts = (System.Collections.IList)sessType.GetField("Participants").GetValue(sessDc);
			object dcPart0 = dcParts[0];
			object dcPart1 = dcParts[1];
			byte dcP1Gx = (byte)dcPart0.GetType().GetField("GridX").GetValue(dcPart0);
			byte dcP1Gy = (byte)dcPart0.GetType().GetField("GridY").GetValue(dcPart0);
			List<Game.Battle.MobFighter> dcMobs = (List<Game.Battle.MobFighter>)sessType.GetField("Mobs").GetValue(sessDc);
			int dcMobHp0 = dcMobs[0].CurHP;

			// 66e-1: p2 disconnects BEFORE p1 submits -> p1 submits -> round advances immediately
			SetTestPlayerDisconnected(p2, true);
			BattleManager.OnPlayerAction(p1, dcP1Gx, dcP1Gy, dcMobs[0].GridX, dcMobs[0].GridY, 10001);
			bool dcWait1 = (bool)sessType.GetField("WaitingForAction").GetValue(sessDc);
			Assert(!dcWait1 && dcMobs[0].CurHP < dcMobHp0,
				"66e-1: Round advanced immediately when p1 submitted after p2 disconnected (mobHP=" + dcMobs[0].CurHP + ")");

			// 66e-2: p1 submits FIRST while p2 connected, THEN p2 disconnects -> TickAll advances immediately without 21s timeout
			SetTestPlayerDisconnected(p2, false);
			sessType.GetField("WaitingForAnim").SetValue(sessDc, false);
			sessType.GetField("WaitingForAction").SetValue(sessDc, true);
			sessType.GetField("RoundDeadline").SetValue(sessDc, DateTime.Now.AddSeconds(20));
			dcPart0.GetType().GetField("PendingPlayerCmd").SetValue(dcPart0, null);
			dcPart1.GetType().GetField("PendingPlayerCmd").SetValue(dcPart1, null);
			int dcMobHp1 = dcMobs[0].CurHP;
			BattleManager.OnPlayerAction(p1, dcP1Gx, dcP1Gy, dcMobs[0].GridX, dcMobs[0].GridY, 10001);
			Assert((bool)sessType.GetField("WaitingForAction").GetValue(sessDc),
				"66e-2: Session waited for connected p2 before disconnect");
			SetTestPlayerDisconnected(p2, true);
			BattleManager.TickAll();
			bool dcWait2 = (bool)sessType.GetField("WaitingForAction").GetValue(sessDc);
			Assert(!dcWait2 && dcMobs[0].CurHP < dcMobHp1,
				"66e-2: TickAll immediately advanced round after p2 disconnected mid-wait (mobHP=" + dcMobs[0].CurHP + ")");

			// 66e-3: p2 is connected but dead (CurHP == 0) -> p1 submits -> round advances immediately
			SetTestPlayerDisconnected(p2, false);
			p2.CurHP = 0;
			sessType.GetField("WaitingForAnim").SetValue(sessDc, false);
			sessType.GetField("WaitingForAction").SetValue(sessDc, true);
			sessType.GetField("RoundDeadline").SetValue(sessDc, DateTime.Now.AddSeconds(20));
			dcPart0.GetType().GetField("PendingPlayerCmd").SetValue(dcPart0, null);
			dcPart1.GetType().GetField("PendingPlayerCmd").SetValue(dcPart1, null);
			int dcMobHp2 = dcMobs[0].CurHP;
			BattleManager.OnPlayerAction(p1, dcP1Gx, dcP1Gy, dcMobs[0].GridX, dcMobs[0].GridY, 10001);
			bool dcWait3 = (bool)sessType.GetField("WaitingForAction").GetValue(sessDc);
			Assert(!dcWait3 && dcMobs[0].CurHP < dcMobHp2,
				"66e-3: Round advanced immediately without waiting for dead teammate p2 (mobHP=" + dcMobs[0].CurHP + ")");
		}
		finally
		{
			skillDict.Remove(65066);
			SetTestPlayerDisconnected(p2, false);
			BattleManager.ForceClear(cid1);
			BattleManager.ForceClear(cid2);
			PartyManager.Leave(p2);
			PartyManager.Leave(p1);
			p1.SetActivePet(prevActivePet, false);
			p1.FillHP();
			p1.FillSP();
			p2.FillHP();
			p2.FillSP();
			if (pet1 != null) pet1.FullRestore();
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);
		}
	}

	private static RecievePacket BuildPacketForHandler(byte ac, byte[] payload)
	{
		int bodyLen = 1 + ((payload != null) ? payload.Length : 0);
		byte[] buf = new byte[4 + bodyLen];
		buf[0] = 244;
		buf[1] = 68;
		buf[2] = (byte)(bodyLen & 0xFF);
		buf[3] = (byte)((bodyLen >> 8) & 0xFF);
		buf[4] = ac;
		if (payload != null && payload.Length > 0)
		{
			Buffer.BlockCopy(payload, 0, buf, 5, payload.Length);
		}
		RecievePacket rp = new RecievePacket(buf);
		rp.Unpack8();
		return rp;
	}

	private static byte[] BuildAC11Sub2Payload(byte kind, uint npcId, ushort clickId)
	{
		byte[] p = new byte[8];
		p[0] = 2;
		p[1] = kind;
		p[2] = (byte)(npcId & 0xFF);
		p[3] = (byte)((npcId >> 8) & 0xFF);
		p[4] = (byte)((npcId >> 16) & 0xFF);
		p[5] = (byte)((npcId >> 24) & 0xFF);
		p[6] = (byte)(clickId & 0xFF);
		p[7] = (byte)((clickId >> 8) & 0xFF);
		return p;
	}

	public static void T76_Battle_AC11AndAC50PacketBoundsAndSafeMapGuards(Phase4Ctx c)
	{
		Console.WriteLine("[Test 76] AC11 & AC50 Packet Bounds, SafeMap/Tent/Trade Guards, Non-Battle Ignore & AnimDone Flow");
		Player p1 = c.P1, p2 = c.P2;
		uint cid1 = c.Cid1, cid2 = c.Cid2;
		GameMap sharedMap = c.Map;
		byte prevActivePet = p1.ActivePetSlot;

		Wonderland_Private_Server.ActionCodes.AC11 ac11 = new Wonderland_Private_Server.ActionCodes.AC11();
		Wonderland_Private_Server.ActionCodes.AC50 ac50 = new Wonderland_Private_Server.ActionCodes.AC50();

		FieldInfo npcsField = typeof(NpcDatLoader).GetField("_npcs", BindingFlags.NonPublic | BindingFlags.Static);
		Dictionary<ushort, NpcInfo> npcDict = (Dictionary<ushort, NpcInfo>)npcsField.GetValue(null);
		FieldInfo evMapsField = typeof(EveEventLoader).GetField("_maps", BindingFlags.NonPublic | BindingFlags.Static);
		Dictionary<ushort, EvMap> evMapDict = (Dictionary<ushort, EvMap>)evMapsField.GetValue(null);

		const ushort synMobId = 65076;
		const ushort synMapId = 65076;
		const ushort safeMapId = 12000;
		const ushort synClickId = 65076;
		bool hadSafeMapEntry = evMapDict.ContainsKey(safeMapId);
		EvMap origSafeMap = hadSafeMapEntry ? evMapDict[safeMapId] : null;
		bool hadSafeClickNpc = (origSafeMap != null && origSafeMap.npcs != null && origSafeMap.npcs.ContainsKey(synClickId));

		try
		{
			BattleManager.ForceClear(cid1);
			BattleManager.ForceClear(cid2);
			TradeManager.CancelTrade(p1);
			TradeManager.CancelTrade(p2);
			p1.SetActivePet(0, false);
			p1.FillHP();
			p1.FillSP();
			p1.CurMap = sharedMap;
			DrainOutgoingPackets(p1);

			// 76a. Null player, null packet, null buffer, empty/EOF buffer, and truncated packets never throw
			ac11.ProcessPkt(null, null);
			ac11.ProcessPkt(p1, null);
			ac11.ProcessPkt(null, BuildPacketForHandler(11, new byte[] { 1 }));
			ac11.ProcessPkt(p1, new RecievePacket((byte[])null));
			ac11.ProcessPkt(p1, new RecievePacket(new byte[0]));
			ac11.ProcessPkt(p1, BuildPacketForHandler(11, new byte[0])); // ptr == Count (no sub byte)
			ac11.ProcessPkt(p1, BuildPacketForHandler(11, new byte[] { 2 }));
			ac11.ProcessPkt(p1, BuildPacketForHandler(11, new byte[] { 2, 3, 1, 0, 0, 0, 1 })); // 6B < 7B

			ac50.ProcessPkt(null, null);
			ac50.ProcessPkt(p1, null);
			ac50.ProcessPkt(null, BuildPacketForHandler(50, new byte[] { 6 }));
			ac50.ProcessPkt(p1, new RecievePacket((byte[])null));
			ac50.ProcessPkt(p1, new RecievePacket(new byte[0]));
			ac50.ProcessPkt(p1, BuildPacketForHandler(50, new byte[0])); // ptr == Count (no sub byte)
			ac50.ProcessPkt(p1, BuildPacketForHandler(50, new byte[] { 1, 4, 2 }));
			ac50.ProcessPkt(p1, BuildPacketForHandler(50, new byte[] { 2, 4, 2, 4, 2 }));
			Assert(!BattleManager.IsInBattle(cid1), "76a: Null/null-buffer/truncated AC11 & AC50 packets handled safely without starting battle");

			// Setup isolated synthetic mob + EvMap entries for non-safe map (65076) and safe map (12000)
			NpcInfo synMob = new NpcInfo();
			synMob.NpcID = synMobId;
			synMob.Name = "T76WildMob";
			synMob.Type = 1;
			synMob.Level = 3;
			synMob.HP = 5000;
			synMob.SP = 20;
			synMob.STR = 5;
			synMob.CON = 1;
			synMob.AGI = 1;
			npcDict[synMobId] = synMob;

			EvNpc synEvNpc = new EvNpc();
			synEvNpc.clickId = synClickId;
			synEvNpc.npcId = synMobId;

			EvMap wildEvMap = new EvMap();
			wildEvMap.npcs[synClickId] = synEvNpc;
			evMapDict[synMapId] = wildEvMap;

			if (!hadSafeMapEntry)
			{
				EvMap safeEvMap = new EvMap();
				safeEvMap.npcs[synClickId] = synEvNpc;
				evMapDict[safeMapId] = safeEvMap;
			}
			else if (origSafeMap != null && origSafeMap.npcs != null && !hadSafeClickNpc)
			{
				origSafeMap.npcs[synClickId] = synEvNpc;
			}

			byte[] validSub2 = BuildAC11Sub2Payload(3, synMobId, synClickId);

			// 76b. AC11 sub=2 allowed on town safe map (spawns exactly 1 NPC), blocked on Tent, MapID uint overflow, Trade, and truncated payload
			Assert(BattleManager.IsSafeMap(safeMapId), "76b: Map 12000 is confirmed safe map (no random step encounters)");
			p1.CurMap = new GenericMap(safeMapId);
			ac11.ProcessPkt(p1, BuildPacketForHandler(11, validSub2));
			Assert(BattleManager.IsInBattle(cid1), "76b: AC11 sub=2 manual NPC PK succeeds on town map 12000");
			{
				object sessDictTown = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
				MethodInfo tryGetTown = sessDictTown.GetType().GetMethod("TryGetValue");
				object[] gArgsTown = new object[] { cid1, null };
				Assert((bool)tryGetTown.Invoke(sessDictTown, gArgsTown) && gArgsTown[1] != null, "76b: Retrieved town PK session");
				object townMobsObj = gArgsTown[1].GetType().GetField("Mobs").GetValue(gArgsTown[1]);
				int townMobCount = (int)townMobsObj.GetType().GetProperty("Count").GetValue(townMobsObj, null);
				Assert(townMobCount == 1, "76b: AC11 sub=2 PK spawns exactly 1 clicked NPC (got " + townMobCount + ")");
			}
			BattleManager.ForceClear(cid1);
			DrainOutgoingPackets(p1);

			Tent tentMap = new Tent(p1);
			p1.CurMap = tentMap;
			ac11.ProcessPkt(p1, BuildPacketForHandler(11, validSub2));
			Assert(!BattleManager.IsInBattle(cid1), "76b: AC11 sub=2 blocked inside Tent (MapType.Tent)");

			p1.CurMap = new GenericMap(63507);
			ac11.ProcessPkt(p1, BuildPacketForHandler(11, validSub2));
			Assert(!BattleManager.IsInBattle(cid1), "76b: AC11 sub=2 blocked on Tent mapId 63507");

			// uint MapID overflow guard: (ushort)(65536u + synMapId) would wrap to synMapId if unchecked
			GameMap overflowMap = new GameMap();
			overflowMap.MapID = 65536u + (uint)synMapId;
			p1.CurMap = overflowMap;
			ac11.ProcessPkt(p1, BuildPacketForHandler(11, validSub2));
			Assert(!BattleManager.IsInBattle(cid1), "76b: AC11 sub=2 blocked when IMap.MapID > ushort.MaxValue");

			GenericMap wildMap = new GenericMap(synMapId);
			p1.CurMap = wildMap;
			p2.CurMap = wildMap;
			string tradeMsg;
			Assert(TradeManager.RequestTrade(p1, p2, out tradeMsg) && TradeManager.IsInTrade(cid1),
				"76b: Entered trade state for AC11 trade-guard check");
			ac11.ProcessPkt(p1, BuildPacketForHandler(11, validSub2));
			Assert(!BattleManager.IsInBattle(cid1), "76b: AC11 sub=2 blocked while player is in trade");
			TradeManager.CancelTrade(p1);
			Assert(!TradeManager.IsInTrade(cid1), "76b: Exited trade cleanly");

			// Truncated sub=2 on valid wild map still blocked
			ac11.ProcessPkt(p1, BuildPacketForHandler(11, new byte[] { 2, 3, (byte)(synMobId & 0xFF), (byte)(synMobId >> 8), 0, 0, 1 }));
			Assert(!BattleManager.IsInBattle(cid1), "76b: Truncated AC11 sub=2 (6B payload) blocked on wild map");

			// Valid AC11 sub=2 on non-safe wild map succeeds
			ac11.ProcessPkt(p1, BuildPacketForHandler(11, validSub2));
			Assert(BattleManager.IsInBattle(cid1), "76b: Valid AC11 sub=2 on wild map started battle");

			object sessDict = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
			MethodInfo tryGetMi = sessDict.GetType().GetMethod("TryGetValue");
			object[] gArgs1 = new object[] { cid1, null };
			Assert((bool)tryGetMi.Invoke(sessDict, gArgs1) && gArgs1[1] != null, "76b: Retrieved active session from AC11 sub=2");
			object firstSess = gArgs1[1];

			// Duplicate AC11 sub=2 while already in battle is ignored (keeps same session)
			ac11.ProcessPkt(p1, BuildPacketForHandler(11, validSub2));
			object[] gArgs2 = new object[] { cid1, null };
			Assert((bool)tryGetMi.Invoke(sessDict, gArgs2) && object.ReferenceEquals(firstSess, gArgs2[1]),
				"76b: AC11 sub=2 ignored while already in battle");

			BattleManager.ForceClear(cid1);
			DrainOutgoingPackets(p1);

			// 76c. Non-battle AC50 commands (sub=1, sub=2, sub=6) are safely ignored
			Assert(!BattleManager.IsInBattle(cid1), "76c: Confirmed player is out of battle");
			ac50.ProcessPkt(p1, BuildPacketForHandler(50, new byte[] { 1, 4, 2, 1, 2, 0x11, 0x27 }));
			ac50.ProcessPkt(p1, BuildPacketForHandler(50, new byte[] { 2, 4, 2, 4, 2, 0x29, 0xA0, 0, 0, 1 }));
			ac50.ProcessPkt(p1, BuildPacketForHandler(50, new byte[] { 6 }));
			List<byte[]> outOfBattlePkts = DrainOutgoingPackets(p1);
			Assert(!BattleManager.IsInBattle(cid1) && outOfBattlePkts.Count == 0,
				"76c: AC50 sub=1/2/6 safely ignored when not in battle (emitted=" + outOfBattlePkts.Count + ")");

			// 76d. In-battle AC50 bounds, truncation & invSlot validation
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.Inv.AddItem((ushort)41001, 2);
			p1.FillHP();
			p1.FillSP();
			p1.CurHP = Math.Max(1, p1.FullHP - 20);

			List<NpcInfo> testMobs = new List<NpcInfo>();
			testMobs.Add(synMob);
			Assert(BattleManager.StartWildBattle(p1, testMobs, 140), "76d: Started solo battle for AC50 bounds check");
			DrainOutgoingPackets(p1);

			object[] bArgs = new object[] { cid1, null };
			Assert((bool)tryGetMi.Invoke(sessDict, bArgs) && bArgs[1] != null, "76d: Retrieved solo BattleSession");
			object sess = bArgs[1];
			Type sessType = sess.GetType();
			System.Collections.IList parts = (System.Collections.IList)sessType.GetField("Participants").GetValue(sess);
			object part0 = parts[0];
			List<Game.Battle.MobFighter> mobs = (List<Game.Battle.MobFighter>)sessType.GetField("Mobs").GetValue(sess);

			// Truncated AC50 sub=1 (< 6 payload bytes)
			ac50.ProcessPkt(p1, BuildPacketForHandler(50, new byte[] { 1 }));
			ac50.ProcessPkt(p1, BuildPacketForHandler(50, new byte[] { 1, 4, 2, 1, 2 }));
			ac50.ProcessPkt(p1, BuildPacketForHandler(50, new byte[] { 1, 4, 2, 1, 2, 0x11 }));
			Assert((bool)sessType.GetField("WaitingForAction").GetValue(sess) &&
				part0.GetType().GetField("PendingPlayerCmd").GetValue(part0) == null,
				"76d: Truncated AC50 sub=1 packets ignored");

			// Truncated AC50 sub=2 (< 6 bytes, or partial trailer 7..8 bytes) & invalid itemId/invSlot (0, 51)
			ac50.ProcessPkt(p1, BuildPacketForHandler(50, new byte[] { 2 }));
			ac50.ProcessPkt(p1, BuildPacketForHandler(50, new byte[] { 2, 4, 2, 4, 2, 0x29 }));
			ac50.ProcessPkt(p1, BuildPacketForHandler(50, new byte[] { 2, 4, 2, 4, 2, 0x29, 0xA0, 0 })); // 7B partial trailer
			ac50.ProcessPkt(p1, BuildPacketForHandler(50, new byte[] { 2, 4, 2, 4, 2, 0x29, 0xA0, 0, 0 })); // 8B partial trailer
			ac50.ProcessPkt(p1, BuildPacketForHandler(50, new byte[] { 2, 4, 2, 4, 2, 0, 0, 0, 0, 1 })); // itemId=0
			ac50.ProcessPkt(p1, BuildPacketForHandler(50, new byte[] { 2, 4, 2, 4, 2, 0x29, 0xA0, 0, 0, 0 })); // invSlot=0 out of bounds
			ac50.ProcessPkt(p1, BuildPacketForHandler(50, new byte[] { 2, 4, 2, 4, 2, 0x29, 0xA0, 0, 0, 51 })); // invSlot=51 out of bounds
			Assert((bool)sessType.GetField("WaitingForAction").GetValue(sess) &&
				part0.GetType().GetField("PendingPlayerCmd").GetValue(part0) == null,
				"76d: Truncated and out-of-bounds AC50 sub=2 packets ignored");

			// Valid AC50 sub=2 (itemId=41001, invSlot=1) resolves round
			ac50.ProcessPkt(p1, BuildPacketForHandler(50, new byte[] { 2, 4, 2, 4, 2, 0x29, 0xA0, 0, 0, 1 }));
			Assert(!(bool)sessType.GetField("WaitingForAction").GetValue(sess),
				"76d: Valid AC50 sub=2 with invSlot=1 accepted and resolved round");

			// Reset to WaitingForAction and verify valid AC50 sub=1 (skill 10001 = 0x2711)
			object tqObj = sessType.GetField("TurnQueue").GetValue(sess);
			MethodInfo tqClear = tqObj.GetType().GetMethod("Clear");
			tqClear.Invoke(tqObj, null);
			sessType.GetField("WaitingForAnim").SetValue(sess, false);
			sessType.GetField("WaitingForAction").SetValue(sess, true);
			sessType.GetField("PendingPlayerCmd").SetValue(sess, null);
			part0.GetType().GetField("PendingPlayerCmd").SetValue(part0, null);
			int mobHpBeforeAtk = mobs[0].CurHP;
			ac50.ProcessPkt(p1, BuildPacketForHandler(50, new byte[] { 1, 4, 2, mobs[0].GridX, mobs[0].GridY, 0x11, 0x27 }));
			// If mob acted first due to higher SPD, advance TurnQueue so player's queued attack executes
			PropertyInfo tqCountProp = tqObj.GetType().GetProperty("Count");
			int guard = 0;
			while (mobs[0].CurHP >= mobHpBeforeAtk && (int)tqCountProp.GetValue(tqObj, null) > 0 && guard++ < 5)
			{
				sessType.GetField("LastActionSentAt").SetValue(sess, DateTime.Now.AddSeconds(-5));
				BattleManager.OnClientAnimDone(p1);
			}
			Assert(!(bool)sessType.GetField("WaitingForAction").GetValue(sess) && mobs[0].CurHP < mobHpBeforeAtk,
				"76d: Valid AC50 sub=1 accepted and dealt damage (" + mobHpBeforeAtk + " -> " + mobs[0].CurHP + ")");

			// 76e. AC11 sub=1, AC11 sub=10, and AC50 sub=6 all trigger BattleManager.OnClientAnimDone and advance round
			byte[] animAc11Subs = new byte[] { 1, 10 };
			for (int i = 0; i < animAc11Subs.Length; i++)
			{
				tqClear.Invoke(tqObj, null);
				sessType.GetField("WaitingForAnim").SetValue(sess, true);
				sessType.GetField("WaitingForAction").SetValue(sess, false);
				sessType.GetField("LastActionSentAt").SetValue(sess, DateTime.Now.AddSeconds(-2));
				DrainOutgoingPackets(p1);
				ac11.ProcessPkt(p1, BuildPacketForHandler(11, new byte[] { animAc11Subs[i] }));
				bool wAnim = (bool)sessType.GetField("WaitingForAnim").GetValue(sess);
				bool wAct = (bool)sessType.GetField("WaitingForAction").GetValue(sess);
				Assert(!wAnim && wAct, "76e: AC11 sub=" + animAc11Subs[i] + " triggered OnClientAnimDone and advanced to next round");
			}

			tqClear.Invoke(tqObj, null);
			sessType.GetField("WaitingForAnim").SetValue(sess, true);
			sessType.GetField("WaitingForAction").SetValue(sess, false);
			sessType.GetField("LastActionSentAt").SetValue(sess, DateTime.Now.AddSeconds(-2));
			DrainOutgoingPackets(p1);
			ac50.ProcessPkt(p1, BuildPacketForHandler(50, new byte[] { 6 }));
			Assert(!(bool)sessType.GetField("WaitingForAnim").GetValue(sess) &&
				(bool)sessType.GetField("WaitingForAction").GetValue(sess),
				"76e: AC50 sub=6 triggered OnClientAnimDone and advanced to next round");
		}
		finally
		{
			npcDict.Remove(synMobId);
			evMapDict.Remove(synMapId);
			if (!hadSafeMapEntry)
			{
				evMapDict.Remove(safeMapId);
			}
			else if (origSafeMap != null && origSafeMap.npcs != null && !hadSafeClickNpc)
			{
				origSafeMap.npcs.Remove(synClickId);
			}
			TradeManager.CancelTrade(p1);
			TradeManager.CancelTrade(p2);
			BattleManager.ForceClear(cid1);
			BattleManager.ForceClear(cid2);
			p1.CurMap = sharedMap;
			p2.CurMap = sharedMap;
			p1.SetActivePet(prevActivePet, false);
			p1.FillHP();
			p1.FillSP();
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);
		}
	}
	private static bool FindAC50ActionBlock(
		List<byte[]> pkts,
		byte expectedSrcX,
		byte expectedSrcY,
		out ushort outSkillId,
		out byte outHit,
		out byte outAtkType,
		out byte outDmgType,
		out uint outAmount,
		out byte outSign,
		out int outBlockCount)
	{
		outSkillId = 0;
		outHit = 0;
		outAtkType = 0;
		outDmgType = 0;
		outAmount = 0;
		outSign = 0;
		outBlockCount = 0;
		if (pkts == null) return false;
		for (int i = 0; i < pkts.Count; i++)
		{
			byte[] b = pkts[i];
			if (b == null || b.Length < 16 || b[4] != 50 || b[5] != 1) continue;
			int blockCount = 0;
			bool matched = false;
			int off = 6;
			while (off + 2 <= b.Length)
			{
				int blockLen = b[off] | (b[off + 1] << 8);
				off += 2;
				if (blockLen <= 0 || off + blockLen > b.Length) break;
				blockCount++;
				int blockEnd = off + blockLen;
				if (!matched && off + 6 <= blockEnd && b[off] == expectedSrcX && b[off + 1] == expectedSrcY)
				{
					outSkillId = (ushort)(b[off + 2] | (b[off + 3] << 8));
					byte targetCount = b[off + 5];
					int cur = off + 6;
					if (targetCount > 0 && cur + 5 <= blockEnd)
					{
						outHit = b[cur + 2];
						outAtkType = b[cur + 3];
						byte effCount = b[cur + 4];
						cur += 5;
						if (effCount > 0 && cur + 6 <= blockEnd)
						{
							outDmgType = b[cur];
							outAmount = BitConverter.ToUInt32(b, cur + 1);
							outSign = b[cur + 5];
						}
					}
					matched = true;
				}
				off = blockEnd;
			}
			if (matched)
			{
				outBlockCount = blockCount;
				return true;
			}
		}
		return false;
	}

	private static Item CreateSyntheticWeaponItem(ushort itemId, byte itemType, string name)
	{
		PhxItemInfo info = new PhxItemInfo();
		info.ItemID = itemId;
		info.ItemType = itemType;
		info.Equippos = 3;
		info.cellwidth = 1;
		info.cellheight = 1;
		if (!string.IsNullOrEmpty(name))
		{
			byte[] enc = System.Text.Encoding.GetEncoding(950).GetBytes(name);
			int len = Math.Min(20, enc.Length);
			info.ItemNameLength = (byte)len;
			info.ItemName = new byte[20];
			Buffer.BlockCopy(enc, 0, info.ItemName, 0, len);
		}
		Item eq = new Item(info);
		eq.Ammt = 1;
		return eq;
	}

	private static void AdvanceBattleQueueToAction(object sess, Player p, ref int guardMax)
	{
		Type sessType = sess.GetType();
		object tqObj = sessType.GetField("TurnQueue").GetValue(sess);
		PropertyInfo tqCountProp = tqObj.GetType().GetProperty("Count");
		int guard = 0;
		while ((int)tqCountProp.GetValue(tqObj, null) > 0 && guard++ < guardMax)
		{
			sessType.GetField("LastActionSentAt").SetValue(sess, DateTime.Now.AddSeconds(-5));
			BattleManager.OnClientAnimDone(p);
		}
	}

	public static void T91_Battle_WeaponBasicAttackPreservedAndFallback(Phase4Ctx c)
	{
		Console.WriteLine("[Test 91] Bow Basic Attack Preserved (10006) & Zero/Invalid Fallback Without Overwriting to 10001");
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		GameMap sharedMap = c.Map;
		byte prevActivePet = p1.ActivePetSlot;
		Wonderland_Private_Server.ActionCodes.AC50 ac50 = new Wonderland_Private_Server.ActionCodes.AC50();

		try
		{
			BattleManager.ForceClear(cid1);
			p1.CurMap = sharedMap;
			p1.SetActivePet(0, false);
			p1.FillHP();
			p1.FillSP();
			p1.SetBaseStat((byte)28, (ushort)20);
			p1.SetBaseStat((byte)30, (ushort)50);

			// Equip Bow (Type=4, WearAt=3)
			p1.Wear(3, CreateSyntheticWeaponItem(65091, 4, "TestBow"));
			Assert(BattleManager.ResolveWeaponBasicAttackSkill(p1) == 10006,
				"91a: Equipped Bow (Type=4) resolves to 10006");

			NpcInfo mobInfo = new NpcInfo();
			mobInfo.NpcID = 17001; mobInfo.Name = "BowDummy"; mobInfo.Level = 5;
			mobInfo.HP = 5000; mobInfo.SP = 10; mobInfo.STR = 5; mobInfo.CON = 1; mobInfo.AGI = 1;
			List<NpcInfo> mobs = new List<NpcInfo>();
			mobs.Add(mobInfo);
			Assert(BattleManager.StartWildBattle(p1, mobs, 140), "91a: Started battle with Bow equipped");
			DrainOutgoingPackets(p1);

			object sessDict = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
			object[] tArgs = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, tArgs) && tArgs[1] != null, "91a: Retrieved active BattleSession");
			object sess = tArgs[1];
			Type sessType = sess.GetType();
			System.Collections.IList parts = (System.Collections.IList)sessType.GetField("Participants").GetValue(sess);
			object part0 = parts[0];
			object tqObj = sessType.GetField("TurnQueue").GetValue(sess);
			MethodInfo tqClear = tqObj.GetType().GetMethod("Clear");

			// 91a. Client sends AC 50,1 with skillId=10006 (0x2716) -> must stay 10006, NOT overwritten to 10001
			ac50.ProcessPkt(p1, BuildPacketForHandler(50, new byte[] { 1, 4, 2, 1, 2, 0x16, 0x27 }));
			int guard = 5;
			AdvanceBattleQueueToAction(sess, p1, ref guard);
			List<byte[]> pkts10006 = DrainOutgoingPackets(p1);
			ushort skOut; byte hitOut, atkTypeOut, dmgTypeOut, signOut; uint amtOut; int blkCnt;
			Assert(FindAC50ActionBlock(pkts10006, 4, 2, out skOut, out hitOut, out atkTypeOut, out dmgTypeOut, out amtOut, out signOut, out blkCnt) &&
				skOut == 10006 && hitOut == 1 && atkTypeOut == 0 && dmgTypeOut == 25 && signOut == 1,
				"91a: AC 50,1 with skillId=10006 emitted 10006 (got skill=" + skOut + ", hit=" + hitOut + ", atkType=" + atkTypeOut + ")");

			// 91b. Client sends AC 50,1 with skillId=0 -> must resolve to 10006 for equipped Bow
			tqClear.Invoke(tqObj, null);
			sessType.GetField("WaitingForAnim").SetValue(sess, false);
			sessType.GetField("WaitingForAction").SetValue(sess, true);
			sessType.GetField("PendingPlayerCmd").SetValue(sess, null);
			part0.GetType().GetField("PendingPlayerCmd").SetValue(part0, null);
			DrainOutgoingPackets(p1);
			ac50.ProcessPkt(p1, BuildPacketForHandler(50, new byte[] { 1, 4, 2, 1, 2, 0x00, 0x00 }));
			guard = 5;
			AdvanceBattleQueueToAction(sess, p1, ref guard);
			List<byte[]> pktsZero = DrainOutgoingPackets(p1);
			Assert(FindAC50ActionBlock(pktsZero, 4, 2, out skOut, out hitOut, out atkTypeOut, out dmgTypeOut, out amtOut, out signOut, out blkCnt) &&
				skOut == 10006,
				"91b: AC 50,1 with skillId=0 resolved to Bow 10006 (got skill=" + skOut + ")");

			// 91c. Unlearned invalid skillId=65099 -> falls back to Bow 10006 (not 10001)
			tqClear.Invoke(tqObj, null);
			sessType.GetField("WaitingForAnim").SetValue(sess, false);
			sessType.GetField("WaitingForAction").SetValue(sess, true);
			sessType.GetField("PendingPlayerCmd").SetValue(sess, null);
			part0.GetType().GetField("PendingPlayerCmd").SetValue(part0, null);
			DrainOutgoingPackets(p1);
			ac50.ProcessPkt(p1, BuildPacketForHandler(50, new byte[] { 1, 4, 2, 1, 2, 0x4B, 0xFE }));
			guard = 5;
			AdvanceBattleQueueToAction(sess, p1, ref guard);
			List<byte[]> pktsInvalid = DrainOutgoingPackets(p1);
			Assert(FindAC50ActionBlock(pktsInvalid, 4, 2, out skOut, out hitOut, out atkTypeOut, out dmgTypeOut, out amtOut, out signOut, out blkCnt) &&
				skOut == 10006,
				"91c: Unlearned skillId fell back to Bow 10006 (got skill=" + skOut + ")");

			// 91d. Unequip weapon -> unarmed skillId=0 resolves to 10001
			p1.unWear(3);
			Assert(BattleManager.ResolveWeaponBasicAttackSkill(p1) == 10001, "91d: Unarmed resolves to 10001");
			tqClear.Invoke(tqObj, null);
			sessType.GetField("WaitingForAnim").SetValue(sess, false);
			sessType.GetField("WaitingForAction").SetValue(sess, true);
			sessType.GetField("PendingPlayerCmd").SetValue(sess, null);
			part0.GetType().GetField("PendingPlayerCmd").SetValue(part0, null);
			DrainOutgoingPackets(p1);
			ac50.ProcessPkt(p1, BuildPacketForHandler(50, new byte[] { 1, 4, 2, 1, 2, 0x00, 0x00 }));
			guard = 5;
			AdvanceBattleQueueToAction(sess, p1, ref guard);
			List<byte[]> pktsUnarmed = DrainOutgoingPackets(p1);
			Assert(FindAC50ActionBlock(pktsUnarmed, 4, 2, out skOut, out hitOut, out atkTypeOut, out dmgTypeOut, out amtOut, out signOut, out blkCnt) &&
				skOut == 10001,
				"91d: Unarmed AC 50,1 skillId=0 resolved to 10001 (got skill=" + skOut + ")");
		}
		finally
		{
			p1.unWear(3);
			BattleManager.ForceClear(cid1);
			p1.SetActivePet(prevActivePet, false);
			p1.FillHP();
			p1.FillSP();
			DrainOutgoingPackets(p1);
		}
	}

	public static void T92_Battle_ResolveAllWeaponTypesAndSealAutoAttack(Phase4Ctx c)
	{
		Console.WriteLine("[Test 92] All Weapon Type Mappings (10001..10007/10026), Seal Fallback & Timeout Auto-Attack");
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		GameMap sharedMap = c.Map;
		byte prevActivePet = p1.ActivePetSlot;

		FieldInfo skillsField = typeof(SkillDatLoader).GetField("_skills", BindingFlags.NonPublic | BindingFlags.Static);
		Dictionary<ushort, SkillInfo> skillDict = (Dictionary<ushort, SkillInfo>)skillsField.GetValue(null);
		FieldInfo itemsField = typeof(ItemDatLoader).GetField("_items", BindingFlags.NonPublic | BindingFlags.Static);
		Dictionary<ushort, ItemPriceInfo> itemDict = (Dictionary<ushort, ItemPriceInfo>)itemsField.GetValue(null);
		const ushort synMagicId = 65092;
		const ushort synBazookaId = 65095;

		try
		{
			BattleManager.ForceClear(cid1);
			p1.CurMap = sharedMap;
			p1.SetActivePet(0, false);
			p1.FillHP();
			p1.FillSP();
			p1.SetBaseStat((byte)28, (ushort)20);
			p1.SetBaseStat((byte)30, (ushort)50);

			// 92a. Verify all Item.Type -> BasicAttackSkill mappings
			p1.unWear(3);
			Assert(BattleManager.ResolveWeaponBasicAttackSkill(p1) == 10001, "92a: Unarmed -> 10001");

			byte[] types = new byte[] { 1, 2, 3, 4, 5, 6, 8, 9, 10, 11 };
			ushort[] expected = new ushort[] { 10002, 10002, 10005, 10006, 10004, 10001, 10003, 10003, 10004, 10007 };
			for (int i = 0; i < types.Length; i++)
			{
				p1.Wear(3, CreateSyntheticWeaponItem((ushort)(65100 + i), types[i], "WepType" + types[i]));
				ushort got = BattleManager.ResolveWeaponBasicAttackSkill(p1);
				Assert(got == expected[i], "92a: Item.Type=" + types[i] + " resolved to " + expected[i] + " (got " + got + ")");
			}

			// Bazooka by name -> 10026
			ItemPriceInfo bazInfo = new ItemPriceInfo();
			bazInfo.ItemID = synBazookaId;
			bazInfo.Type = 11;
			bazInfo.WearAt = 3;
			bazInfo.Name = "\u706b\u7bad\u7b52Test";
			itemDict[synBazookaId] = bazInfo;
			p1.Wear(3, CreateSyntheticWeaponItem(synBazookaId, 11, null));
			Assert(BattleManager.ResolveWeaponBasicAttackSkill(p1) == 10026, "92a: Bazooka name resolved to 10026");

			// 92b. Verify IsBasicAttackSkill & IsMagicOrSpellSkill (Wand 10004 with EffectType=2 is NOT blocked as spell)
			Assert(BattleManager.IsBasicAttackSkill(10004) && BattleManager.IsBasicAttackSkill(10006) &&
				BattleManager.IsBasicAttackSkill(10007) && BattleManager.IsBasicAttackSkill(10026) &&
				!BattleManager.IsBasicAttackSkill(10008) && !BattleManager.IsBasicAttackSkill(10024),
				"92b: IsBasicAttackSkill covers weapon basic attacks and excludes capture/item");
			SkillInfo wandSkill = new SkillInfo();
			wandSkill.SkillID = 10004;
			wandSkill.EffectType = 2;
			wandSkill.SpCost = 0;
			Assert(!wandSkill.IsMagicOrSpellSkill(), "92b: Wand basic attack 10004 (EffectType=2) is not treated as spell by IsMagicOrSpellSkill");

			// 92c. Seal fallback & timeout auto-attack with Gun (Type=11 -> 10007)
			p1.Wear(3, CreateSyntheticWeaponItem(65111, 11, "TestGun"));
			Assert(BattleManager.ResolveWeaponBasicAttackSkill(p1) == 10007, "92c: Equipped Gun -> 10007");

			SkillInfo skMagic = new SkillInfo();
			skMagic.SkillID = synMagicId; skMagic.Name = "TestGunSealMagic"; skMagic.EffectType = 2; skMagic.Power = 2.0; skMagic.SpCost = 20; skMagic.TargetCount = 1;
			skillDict[synMagicId] = skMagic;

			NpcInfo mobInfo = new NpcInfo();
			mobInfo.NpcID = 17001; mobInfo.Name = "GunDummy"; mobInfo.Level = 5;
			mobInfo.HP = 5000; mobInfo.SP = 10; mobInfo.STR = 5; mobInfo.CON = 1; mobInfo.AGI = 1;
			List<NpcInfo> mobs = new List<NpcInfo>();
			mobs.Add(mobInfo);
			Assert(BattleManager.StartWildBattle(p1, mobs, 140), "92c: Started Gun battle");
			DrainOutgoingPackets(p1);

			object sessDict = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
			object[] tArgs = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, tArgs) && tArgs[1] != null, "92c: Retrieved BattleSession");
			object sess = tArgs[1];
			Type sessType = sess.GetType();
			System.Collections.IList parts = (System.Collections.IList)sessType.GetField("Participants").GetValue(sess);
			object part0 = parts[0];
			object playerStatus = part0.GetType().GetField("PlayerStatus").GetValue(part0);
			MethodInfo stApply = playerStatus.GetType().GetMethod("Apply");
			MethodInfo stClear = playerStatus.GetType().GetMethod("Clear");
			MethodInfo execSkillMi = typeof(BattleManager).GetMethod("ExecutePlayerSkillTurn", BindingFlags.NonPublic | BindingFlags.Static);
			Type pendingTurnType = typeof(BattleManager).GetNestedType("PendingTurn", BindingFlags.NonPublic);

			stApply.Invoke(playerStatus, new object[] { BattleStatusType.Seal, 2 });
			int spBefore = p1.CurSP;
			object sealedTurn = Activator.CreateInstance(pendingTurnType);
			pendingTurnType.GetField("ActorIndex").SetValue(sealedTurn, 0);
			pendingTurnType.GetField("ParticipantIndex").SetValue(sealedTurn, 0);
			pendingTurnType.GetField("DstX").SetValue(sealedTurn, (byte)1);
			pendingTurnType.GetField("DstY").SetValue(sealedTurn, (byte)2);
			pendingTurnType.GetField("SkillId").SetValue(sealedTurn, synMagicId);
			execSkillMi.Invoke(null, new object[] { sess, p1, sealedTurn });
			List<byte[]> sealPkts = DrainOutgoingPackets(p1);
			ushort skOut; byte hitOut, atkTypeOut, dmgTypeOut, signOut; uint amtOut; int blkCnt;
			Assert(p1.CurSP == spBefore, "92c: Sealed player did not consume SP");
			Assert(FindAC50ActionBlock(sealPkts, 4, 2, out skOut, out hitOut, out atkTypeOut, out dmgTypeOut, out amtOut, out signOut, out blkCnt) &&
				skOut == 10007,
				"92c: Sealed player with Gun fell back to 10007 (got skill=" + skOut + ")");
			stClear.Invoke(playerStatus, null);

			// Timeout auto-attack via TickAll
			object tqObj = sessType.GetField("TurnQueue").GetValue(sess);
			tqObj.GetType().GetMethod("Clear").Invoke(tqObj, null);
			sessType.GetField("WaitingForAnim").SetValue(sess, false);
			sessType.GetField("WaitingForAction").SetValue(sess, true);
			sessType.GetField("RoundDeadline").SetValue(sess, DateTime.Now.AddSeconds(-5));
			sessType.GetField("PendingPlayerCmd").SetValue(sess, null);
			part0.GetType().GetField("PendingPlayerCmd").SetValue(part0, null);
			DrainOutgoingPackets(p1);
			BattleManager.TickAll();
			int guard = 5;
			AdvanceBattleQueueToAction(sess, p1, ref guard);
			List<byte[]> autoPkts = DrainOutgoingPackets(p1);
			Assert(FindAC50ActionBlock(autoPkts, 4, 2, out skOut, out hitOut, out atkTypeOut, out dmgTypeOut, out amtOut, out signOut, out blkCnt) &&
				skOut == 10007,
				"92d: Timeout auto-attack with Gun emitted 10007 (got skill=" + skOut + ")");
		}
		finally
		{
			skillDict.Remove(synMagicId);
			itemDict.Remove(synBazookaId);
			p1.unWear(3);
			BattleManager.ForceClear(cid1);
			p1.SetActivePet(prevActivePet, false);
			p1.FillHP();
			p1.FillSP();
			DrainOutgoingPackets(p1);
		}
	}

	public static void T93_Battle_PetWeaponBasicAttackAndRangedCombo(Phase4Ctx c)
	{
		Console.WriteLine("[Test 93] Pet Equipped Weapon Basic Attack & Ranged Bow/Gun Combo (AC 50,1)");
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		GameMap sharedMap = c.Map;
		byte prevActivePet = p1.ActivePetSlot;

		FieldInfo itemsField = typeof(ItemDatLoader).GetField("_items", BindingFlags.NonPublic | BindingFlags.Static);
		Dictionary<ushort, ItemPriceInfo> itemDict = (Dictionary<ushort, ItemPriceInfo>)itemsField.GetValue(null);
		const ushort synPetBowId = 65093;
		const ushort synPetGunId = 65094;

		PetData pet = PetHelper.CreateByNpcId(14162);
		p1.AddPet(pet, false);
		p1.SetActivePet(pet.Slot, false);

		try
		{
			ItemPriceInfo petBow = new ItemPriceInfo();
			petBow.ItemID = synPetBowId; petBow.Type = 4; petBow.WearAt = 3; petBow.Name = "PetBowTest";
			itemDict[synPetBowId] = petBow;

			ItemPriceInfo petGun = new ItemPriceInfo();
			petGun.ItemID = synPetGunId; petGun.Type = 11; petGun.WearAt = 3; petGun.Name = "PetGunTest";
			itemDict[synPetGunId] = petGun;

			pet.EnsureArrays();
			pet.EquipIds[2] = 0;
			Assert(BattleManager.ResolvePetBasicAttackSkill(pet) == 10001, "93a: Unarmed pet resolves to 10001");
			pet.EquipIds[2] = synPetGunId;
			Assert(BattleManager.ResolvePetBasicAttackSkill(pet) == 10007, "93a: Pet with Gun resolves to 10007");
			pet.EquipIds[2] = synPetBowId;
			Assert(BattleManager.ResolvePetBasicAttackSkill(pet) == 10006, "93a: Pet with Bow resolves to 10006");

			// Equip player with Gun (10007) and pet with Bow (10006); match SPD for Combo
			p1.CurMap = sharedMap;
			p1.FillHP();
			p1.FillSP();
			pet.CurHP = Math.Max(50, pet.FullHP);
			p1.SetBaseStat((byte)28, (ushort)20);
			p1.SetBaseStat((byte)30, (ushort)20);
			p1.Wear(3, CreateSyntheticWeaponItem(synPetGunId, 11, "PlayerGunTest"));

			NpcInfo mobInfo = new NpcInfo();
			mobInfo.NpcID = 17001; mobInfo.Name = "ComboRangedDummy"; mobInfo.Level = 5;
			mobInfo.HP = 5000; mobInfo.SP = 10; mobInfo.STR = 1; mobInfo.CON = 1; mobInfo.AGI = 1;
			List<NpcInfo> mobs = new List<NpcInfo>();
			mobs.Add(mobInfo);
			Assert(BattleManager.StartWildBattle(p1, mobs, 140), "93b: Started ranged combo battle");
			DrainOutgoingPackets(p1);

			// Submit Player Gun (10007) and Pet Bow (skillId=0 -> resolves to 10006) against same target (1,2)
			BattleManager.OnPlayerAction(p1, 4, 2, 1, 2, 10007);
			BattleManager.OnPlayerAction(p1, 3, 2, 1, 2, 0);

			List<byte[]> comboPkts = DrainOutgoingPackets(p1);
			ushort pSk, petSk;
			byte pHit, pAtkType, pDmgType, pSign, petHit, petAtkType, petDmgType, petSign;
			uint pAmt, petAmt;
			int pBlkCnt, petBlkCnt;
			bool foundPlayer = FindAC50ActionBlock(comboPkts, 4, 2, out pSk, out pHit, out pAtkType, out pDmgType, out pAmt, out pSign, out pBlkCnt);
			bool foundPet = FindAC50ActionBlock(comboPkts, 3, 2, out petSk, out petHit, out petAtkType, out petDmgType, out petAmt, out petSign, out petBlkCnt);
			Assert(foundPlayer && foundPet && pBlkCnt == 2 && petBlkCnt == 2,
				"93b: Player Gun + Pet Bow merged into single 2-block Combo AC 50,1 (pBlk=" + pBlkCnt + ", petBlk=" + petBlkCnt + ")");
			Assert(pSk == 10007 && petSk == 10006,
				"93b: Combo preserved weapon basic skills (player=" + pSk + ", pet=" + petSk + ")");
		}
		finally
		{
			itemDict.Remove(synPetBowId);
			itemDict.Remove(synPetGunId);
			p1.unWear(3);
			if (pet != null && pet.EquipIds != null && pet.EquipIds.Length >= 3) pet.EquipIds[2] = 0;
			BattleManager.ForceClear(cid1);
			p1.SetActivePet(prevActivePet, false);
			p1.FillHP();
			p1.FillSP();
			DrainOutgoingPackets(p1);
		}
	}

	public static void T94_Battle_AC50EffectFieldsAndCritOutOverload(Phase4Ctx c)
	{
		Console.WriteLine("[Test 94] AC 50,1 Effect Fields (Defend/Item/Buff/Ranged) & CalcSkillDamage out isCrit Overload");
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		GameMap sharedMap = c.Map;
		byte prevActivePet = p1.ActivePetSlot;
		Wonderland_Private_Server.ActionCodes.AC50 ac50 = new Wonderland_Private_Server.ActionCodes.AC50();

		FieldInfo skillsField = typeof(SkillDatLoader).GetField("_skills", BindingFlags.NonPublic | BindingFlags.Static);
		Dictionary<ushort, SkillInfo> skillDict = (Dictionary<ushort, SkillInfo>)skillsField.GetValue(null);
		const ushort synBuffId = 65096;

		try
		{
			// 94a. CalcSkillDamage out bool isCrit overload preserves compatibility & reports crit
			bool noneCrit = false;
			int noneDmg = BattleManager.CalcSkillDamage(100, 10, Affinity.Fire, Affinity.Wind, false, 1.0, false, RebornJob.none, RebornJob.none, false, out noneCrit);
			Assert(noneDmg > 0 && !noneCrit, "94a: RebornJob.none physical attack never crits (dmg=" + noneDmg + ")");

			bool sawCrit = false;
			for (int i = 0; i < 200 && !sawCrit; i++)
			{
				bool cFlag;
				BattleManager.CalcSkillDamage(100, 10, Affinity.Fire, Affinity.Wind, false, 1.0, false, RebornJob.Killer, RebornJob.none, false, out cFlag);
				if (cFlag) sawCrit = true;
			}
			Assert(sawCrit, "94a: RebornJob.Killer (15% crit) reported isCrit=true via out overload");

			// 94b. Verify AC 50,1 AtkType/DmgType/Sign across Defend (1), Item 10024 (4), and Buff (4)
			SkillInfo skBuff = new SkillInfo();
			skBuff.SkillID = synBuffId; skBuff.Name = "TestShieldBuff"; skBuff.EffectType = 19; skBuff.IsAllyTarget = true; skBuff.SpCost = 5; skBuff.TargetCount = 1;
			skillDict[synBuffId] = skBuff;
			p1.SetSkill(synBuffId, 1, false);

			BattleManager.ForceClear(cid1);
			p1.CurMap = sharedMap;
			p1.SetActivePet(0, false);
			p1.FillHP();
			p1.FillSP();
			p1.CurHP = Math.Max(1, p1.FullHP - 30);
			p1.SetBaseStat((byte)30, (ushort)50);
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.Inv.AddItem((ushort)41001, 2);

			NpcInfo mobInfo = new NpcInfo();
			mobInfo.NpcID = 17001; mobInfo.Name = "EffectDummy"; mobInfo.Level = 5;
			mobInfo.HP = 5000; mobInfo.SP = 10; mobInfo.STR = 5; mobInfo.CON = 1; mobInfo.AGI = 1;
			List<NpcInfo> mobs = new List<NpcInfo>();
			mobs.Add(mobInfo);
			Assert(BattleManager.StartWildBattle(p1, mobs, 140), "94b: Started effect verification battle");
			DrainOutgoingPackets(p1);

			object sessDict = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
			object[] tArgs = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, tArgs) && tArgs[1] != null, "94b: Retrieved BattleSession");
			object sess = tArgs[1];
			Type sessType = sess.GetType();
			System.Collections.IList parts = (System.Collections.IList)sessType.GetField("Participants").GetValue(sess);
			object part0 = parts[0];
			object tqObj = sessType.GetField("TurnQueue").GetValue(sess);
			MethodInfo tqClear = tqObj.GetType().GetMethod("Clear");

			// Defend (60021 = 0xEA75) -> AtkType=1, DmgType=25, Sign=0
			ac50.ProcessPkt(p1, BuildPacketForHandler(50, new byte[] { 1, 4, 2, 4, 2, 0x75, 0xEA }));
			int guard = 5;
			AdvanceBattleQueueToAction(sess, p1, ref guard);
			List<byte[]> defPkts = DrainOutgoingPackets(p1);
			ushort skOut; byte hitOut, atkTypeOut, dmgTypeOut, signOut; uint amtOut; int blkCnt;
			Assert(FindAC50ActionBlock(defPkts, 4, 2, out skOut, out hitOut, out atkTypeOut, out dmgTypeOut, out amtOut, out signOut, out blkCnt) &&
				skOut == 60021 && hitOut == 1 && atkTypeOut == 1 && dmgTypeOut == 25 && signOut == 0,
				"94b: Defend emitted skill=60021, hit=1, atkType=1, dmgType=25, sign=0 (got sk=" + skOut + ", atkType=" + atkTypeOut + ")");

			// Battle item use (AC 50,2 -> 10024) -> AtkType=4, DmgType=25, Sign=0
			tqClear.Invoke(tqObj, null);
			sessType.GetField("WaitingForAnim").SetValue(sess, false);
			sessType.GetField("WaitingForAction").SetValue(sess, true);
			sessType.GetField("PendingPlayerCmd").SetValue(sess, null);
			part0.GetType().GetField("PendingPlayerCmd").SetValue(part0, null);
			DrainOutgoingPackets(p1);
			ac50.ProcessPkt(p1, BuildPacketForHandler(50, new byte[] { 2, 4, 2, 4, 2, 0x29, 0xA0, 0, 0, 1 }));
			guard = 5;
			AdvanceBattleQueueToAction(sess, p1, ref guard);
			List<byte[]> itemPkts = DrainOutgoingPackets(p1);
			Assert(FindAC50ActionBlock(itemPkts, 4, 2, out skOut, out hitOut, out atkTypeOut, out dmgTypeOut, out amtOut, out signOut, out blkCnt) &&
				skOut == 10024 && hitOut == 1 && atkTypeOut == 4 && dmgTypeOut == 25 && signOut == 0,
				"94c: Battle item use emitted skill=10024, hit=1, atkType=4, dmgType=25, sign=0 (got sk=" + skOut + ", atkType=" + atkTypeOut + ")");

			// Buff / Shield skill (EffectType=19) -> AtkType=4, DmgType=25, Amount=0, Sign=0
			tqClear.Invoke(tqObj, null);
			sessType.GetField("WaitingForAnim").SetValue(sess, false);
			sessType.GetField("WaitingForAction").SetValue(sess, true);
			sessType.GetField("PendingPlayerCmd").SetValue(sess, null);
			part0.GetType().GetField("PendingPlayerCmd").SetValue(part0, null);
			DrainOutgoingPackets(p1);
			ac50.ProcessPkt(p1, BuildPacketForHandler(50, new byte[] { 1, 4, 2, 4, 2, (byte)(synBuffId & 0xFF), (byte)(synBuffId >> 8) }));
			guard = 5;
			AdvanceBattleQueueToAction(sess, p1, ref guard);
			List<byte[]> buffPkts = DrainOutgoingPackets(p1);
			Assert(FindAC50ActionBlock(buffPkts, 4, 2, out skOut, out hitOut, out atkTypeOut, out dmgTypeOut, out amtOut, out signOut, out blkCnt) &&
				skOut == synBuffId && hitOut == 1 && atkTypeOut == 4 && dmgTypeOut == 25 && amtOut == 0 && signOut == 0,
				"94d: Buff skill emitted skill=" + synBuffId + ", hit=1, atkType=4, dmgType=25, amount=0, sign=0 (got atkType=" + atkTypeOut + ")");
		}
		finally
		{
			skillDict.Remove(synBuffId);
			BattleManager.ForceClear(cid1);
			p1.SetActivePet(prevActivePet, false);
			p1.FillHP();
			p1.FillSP();
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			DrainOutgoingPackets(p1);
		}
	}

	public static void T95_Battle_ThrowablesAndEscapeButtonInBattle(Phase4Ctx c)
	{
		Console.WriteLine("[Test 95] In-Battle Throwables (33052/33055/33054) & Escape Button (34164) via AC 50,2");
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		GameMap sharedMap = c.Map;
		byte prevActivePet = p1.ActivePetSlot;
		Wonderland_Private_Server.ActionCodes.AC50 ac50 = new Wonderland_Private_Server.ActionCodes.AC50();

		try
		{
			// 1. Wild battle with high-HP mob (15000 HP, AGI=1) and fast player (AGI=80)
			BattleManager.ForceClear(cid1);
			p1.CurMap = sharedMap;
			p1.SetActivePet(0, false);
			p1.SetBaseStat((byte)29, (ushort)80);
			p1.SetBaseStat((byte)30, (ushort)80);
			p1.FillHP();
			p1.FillSP();
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.Inv.AddItem((ushort)33052, 2); // 制式手榴彈 x2
			p1.Inv.AddItem((ushort)33055, 1); // 強力保齡球 x1
			p1.Inv.AddItem((ushort)33054, 1); // 好孩子棒棒糖 x1

			NpcInfo mobInfo = new NpcInfo();
			mobInfo.NpcID = 17001; mobInfo.Name = "ThrowableDummy"; mobInfo.Level = 5;
			mobInfo.HP = 15000; mobInfo.SP = 10; mobInfo.STR = 80; mobInfo.CON = 1; mobInfo.AGI = 1;
			NpcInfo mobInfo2 = new NpcInfo();
			mobInfo2.NpcID = 17002; mobInfo2.Name = "ThrowableDummy2"; mobInfo2.Level = 5;
			mobInfo2.HP = 5000; mobInfo2.SP = 10; mobInfo2.STR = 5; mobInfo2.CON = 1; mobInfo2.AGI = 1;
			List<NpcInfo> mobs = new List<NpcInfo>();
			mobs.Add(mobInfo);
			mobs.Add(mobInfo2);
			Assert(BattleManager.StartWildBattle(p1, mobs, 140), "95a: Started 2-mob throwable test battle");
			DrainOutgoingPackets(p1);

			object sessDict = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
			object[] tArgs = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, tArgs) && tArgs[1] != null, "95a: Retrieved BattleSession");
			object sess = tArgs[1];
			Type sessType = sess.GetType();
			System.Collections.IList sessMobs = (System.Collections.IList)sessType.GetField("Mobs").GetValue(sess);
			Game.Battle.MobFighter mob0 = (Game.Battle.MobFighter)sessMobs[0];
			byte mobX = mob0.GridX;
			byte mobY = mob0.GridY;
			System.Collections.IList parts = (System.Collections.IList)sessType.GetField("Participants").GetValue(sess);
			object part0 = parts[0];
			object tqObj = sessType.GetField("TurnQueue").GetValue(sess);
			MethodInfo tqClear = tqObj.GetType().GetMethod("Clear");

			// 95b. 33052 制式手榴彈 -> 9999 fixed damage (15000 -> 5001)
			byte sGrenade = FindSlot(p1, 33052);
			ac50.ProcessPkt(p1, BuildPacketForHandler(50, new byte[] { 2, 4, 2, mobX, mobY, (byte)(33052 & 0xFF), (byte)(33052 >> 8), 0, 0, sGrenade }));
			int guard = 5;
			AdvanceBattleQueueToAction(sess, p1, ref guard);
			List<byte[]> grPkts = DrainOutgoingPackets(p1);
			ushort skOut; byte hitOut, atkTypeOut, dmgTypeOut, signOut; uint amtOut; int blkCnt;
			int hpAfterGrenade = mob0.CurHP;
			Assert(CountItem(p1, 33052) == 1 && hpAfterGrenade == 5001,
				"95b: 33052 dealt 9999 dmg (mobHP=" + hpAfterGrenade + ", rem33052=" + CountItem(p1, 33052) + ")");
			Assert(FindAC50ActionBlock(grPkts, 4, 2, out skOut, out hitOut, out atkTypeOut, out dmgTypeOut, out amtOut, out signOut, out blkCnt) &&
				skOut == 10024 && hitOut == 1 && atkTypeOut == 0 && dmgTypeOut == 25 && amtOut == 9999 && signOut == 1,
				"95b: 33052 emitted AC 50,1 skill=10024, hit=1, atkType=0, dmgType=25, amt=9999, sign=1");

			// 95c. 33055 強力保齡球 -> AoE 3000 fixed damage to ALL living mobs (mob0: 5001->2001, mob1: 5000->2000)
			Game.Battle.MobFighter mob1 = (Game.Battle.MobFighter)sessMobs[1];
			tqClear.Invoke(tqObj, null);
			sessType.GetField("WaitingForAnim").SetValue(sess, false);
			sessType.GetField("WaitingForAction").SetValue(sess, true);
			sessType.GetField("PendingPlayerCmd").SetValue(sess, null);
			part0.GetType().GetField("PendingPlayerCmd").SetValue(part0, null);
			DrainOutgoingPackets(p1);
			byte sBowl = FindSlot(p1, 33055);
			ac50.ProcessPkt(p1, BuildPacketForHandler(50, new byte[] { 2, 4, 2, mobX, mobY, (byte)(33055 & 0xFF), (byte)(33055 >> 8), 0, 0, sBowl }));
			guard = 5;
			AdvanceBattleQueueToAction(sess, p1, ref guard);
			List<byte[]> bowlPkts = DrainOutgoingPackets(p1);
			int hpAfterBowl = mob0.CurHP;
			int hp1AfterBowl = mob1.CurHP;
			Assert(CountItem(p1, 33055) == 0 && hpAfterBowl == 2001 && hp1AfterBowl == 2000,
				"95c: 33055 dealt 3000 AoE dmg to all mobs (mob0=" + hpAfterBowl + ", mob1=" + hp1AfterBowl + ")");
			Assert(FindAC50ActionBlock(bowlPkts, 4, 2, out skOut, out hitOut, out atkTypeOut, out dmgTypeOut, out amtOut, out signOut, out blkCnt) &&
				skOut == 10024 && hitOut == 1 && atkTypeOut == 0 && dmgTypeOut == 25 && amtOut == 3000 && signOut == 1,
				"95c: 33055 emitted AC 50,1 skill=10024, hit=1, atkType=0, dmgType=25, amt=3000, sign=1");

			// 95d. 33054 好孩子棒棒糖 -> 5-turn DamageToOne debuff (NOT Sleep); mob attack deals exactly 1 dmg
			tqClear.Invoke(tqObj, null);
			sessType.GetField("WaitingForAnim").SetValue(sess, false);
			sessType.GetField("WaitingForAction").SetValue(sess, true);
			sessType.GetField("PendingPlayerCmd").SetValue(sess, null);
			part0.GetType().GetField("PendingPlayerCmd").SetValue(part0, null);
			DrainOutgoingPackets(p1);
			byte sLolli = FindSlot(p1, 33054);
			ac50.ProcessPkt(p1, BuildPacketForHandler(50, new byte[] { 2, 4, 2, mobX, mobY, (byte)(33054 & 0xFF), (byte)(33054 >> 8), 0, 0, sLolli }));
			guard = 5;
			AdvanceBattleQueueToAction(sess, p1, ref guard);
			List<byte[]> lolliPkts = DrainOutgoingPackets(p1);
			MethodInfo getMobStMi = typeof(BattleManager).GetMethod("GetMobStatus", BindingFlags.NonPublic | BindingFlags.Static);
			object mob0St = getMobStMi.Invoke(null, new object[] { sess, mob0 });
			int d2oTurns = (int)mob0St.GetType().GetField("DamageToOneTurns").GetValue(mob0St);
			bool hasSleep = (bool)mob0St.GetType().GetMethod("Has").Invoke(mob0St, new object[] { BattleStatusType.Sleep });
			Assert(CountItem(p1, 33054) == 0 && d2oTurns == 5 && !hasSleep && !HasAC50EffectCode(lolliPkts, BattleManager.EffectCodeSleep),
				"95d: 33054 applied DamageToOneTurns=5 without Sleep (turns=" + d2oTurns + ")");
			MethodInfo execMobMi = typeof(BattleManager).GetMethod("ExecuteMobTurn", BindingFlags.NonPublic | BindingFlags.Static);
			p1.FillHP();
			int p1HpBeforeMob = p1.CurHP;
			execMobMi.Invoke(null, new object[] { sess, mob0 });
			int p1DmgTaken = p1HpBeforeMob - p1.CurHP;
			Assert(p1DmgTaken == 1, "95d: Mob under 33054 DamageToOne dealt exactly 1 damage (got " + p1DmgTaken + ")");

			// 95e. Second 33052 finishes remaining mob0 2001 HP (with mob1 cleared) -> triggers victory finish on anim done
			mob1.CurHP = 0;
			tqClear.Invoke(tqObj, null);
			sessType.GetField("WaitingForAnim").SetValue(sess, false);
			sessType.GetField("WaitingForAction").SetValue(sess, true);
			sessType.GetField("PendingPlayerCmd").SetValue(sess, null);
			part0.GetType().GetField("PendingPlayerCmd").SetValue(part0, null);
			DrainOutgoingPackets(p1);
			byte sGrenade2 = FindSlot(p1, 33052);
			ac50.ProcessPkt(p1, BuildPacketForHandler(50, new byte[] { 2, 4, 2, mobX, mobY, (byte)(33052 & 0xFF), (byte)(33052 >> 8), 0, 0, sGrenade2 }));
			guard = 5;
			AdvanceBattleQueueToAction(sess, p1, ref guard);
			Assert(mob0.CurHP == 0 && (bool)sessType.GetField("PendingEnd").GetValue(sess) &&
				(bool)sessType.GetField("PendingWin").GetValue(sess),
				"95e: 33052 killed mob and set PendingEnd=true, PendingWin=true");
			sessType.GetField("LastActionSentAt").SetValue(sess, DateTime.Now.AddSeconds(-5));
			BattleManager.OnClientAnimDone(p1);
			Assert(!BattleManager.IsInBattle(cid1), "95e: Battle ended cleanly after OnClientAnimDone");

			// 95f. [A-03] 34164 逃生按鈕 in normal wild battle -> guaranteed flee & 125-use Damage tracking
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.Inv.AddItem((ushort)34164, 1);
			NpcInfo wildMob = new NpcInfo();
			wildMob.NpcID = 17001; wildMob.Name = "WildMob"; wildMob.Level = 99;
			wildMob.HP = 5000; wildMob.SP = 10; wildMob.STR = 5; wildMob.CON = 1; wildMob.AGI = 1;
			List<NpcInfo> wildList = new List<NpcInfo>();
			wildList.Add(wildMob);
			Assert(BattleManager.StartWildBattle(p1, wildList, 140), "95f: Started normal wild battle for 34164");
			DrainOutgoingPackets(p1);
			byte sEsc = FindSlot(p1, 34164);
			ac50.ProcessPkt(p1, BuildPacketForHandler(50, new byte[] { 2, 4, 2, 4, 2, (byte)(34164 & 0xFF), (byte)(34164 >> 8), 0, 0, sEsc }));
			List<byte[]> escOut = DrainOutgoingPackets(p1);
			Assert(CountItem(p1, 34164) == 1 && p1.Inv[sEsc].Damage == 1 &&
				FindAC50ActionBlock(escOut, 4, 2, out skOut, out hitOut, out atkTypeOut, out dmgTypeOut, out amtOut, out signOut, out blkCnt) &&
				skOut == 18001 && hitOut == 1 && atkTypeOut == 17,
				"95f: [A-03] 34164 incremented Damage to 1/125 and emitted flee success (skill=18001, hit=1, atkType=17)");
			object[] tArgsEsc = new object[] { cid1, null };
			if ((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, tArgsEsc) && tArgsEsc[1] != null)
			{
				sessType.GetField("LastActionSentAt").SetValue(tArgsEsc[1], DateTime.Now.AddSeconds(-5));
			}
			BattleManager.OnClientAnimDone(p1);
			Assert(!BattleManager.IsInBattle(cid1), "95f: 34164 exited wild battle cleanly");

			// 95f-2. [A-03] 34164 on 125th use (Damage=124 -> 125) removes item
			p1.Inv[sEsc].Damage = 124;
			Assert(BattleManager.StartWildBattle(p1, wildList, 140), "95f-2: Started 2nd wild battle for 34164 125th use");
			DrainOutgoingPackets(p1);
			ac50.ProcessPkt(p1, BuildPacketForHandler(50, new byte[] { 2, 4, 2, 4, 2, (byte)(34164 & 0xFF), (byte)(34164 >> 8), 0, 0, sEsc }));
			Assert(CountItem(p1, 34164) == 0, "95f-2: [A-03] 34164 removed after 125th use");
			object[] tArgsEsc2 = new object[] { cid1, null };
			if ((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, tArgsEsc2) && tArgsEsc2[1] != null)
			{
				sessType.GetField("LastActionSentAt").SetValue(tArgsEsc2[1], DateTime.Now.AddSeconds(-5));
			}
			BattleManager.OnClientAnimDone(p1);
			Assert(!BattleManager.IsInBattle(cid1), "95f-2: 34164 125th use exited battle cleanly");

			// 95g. 34164 逃生按鈕 in quest battle -> blocked, NOT consumed, stays in battle
			p1.Inv.AddItem((ushort)34164, 1);
			List<NpcInfo> questList = new List<NpcInfo>();
			questList.Add(wildMob);
			Assert(BattleManager.StartWildBattle(p1, questList, 140, null, eBattleType.quest), "95g: Started quest battle for 34164");
			DrainOutgoingPackets(p1);
			byte sEscQ = FindSlot(p1, 34164);
			ac50.ProcessPkt(p1, BuildPacketForHandler(50, new byte[] { 2, 4, 2, 4, 2, (byte)(34164 & 0xFF), (byte)(34164 >> 8), 0, 0, sEscQ }));
			List<byte[]> escQOut = DrainOutgoingPackets(p1);
			Assert(CountItem(p1, 34164) == 1 && BattleManager.IsInBattle(cid1) &&
				FindAC50ActionBlock(escQOut, 4, 2, out skOut, out hitOut, out atkTypeOut, out dmgTypeOut, out amtOut, out signOut, out blkCnt) &&
				skOut == 18001 && hitOut == 0 && atkTypeOut == 17,
				"95g: 34164 blocked in quest battle without consuming and kept player in battle");
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			p1.SetActivePet(prevActivePet, false);
			p1.FillHP();
			p1.FillSP();
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			DrainOutgoingPackets(p1);
		}
	}


	public static void T111_Battle_StandardWeaponCritMagicAndPhysical(Phase4Ctx c)
	{
		Console.WriteLine("[Test 111] Standard Weapon Crit (12175 Magic 46% 2.0x / 12176 Physical 46% 2.0x / 11101 24%)");
		double chance, mult;

		EquipmentPassiveHelper.ResolveWeaponCrit(12175, 0, 0, out chance, out mult);
		Assert(Math.Abs(chance - 0.46) < 1e-6 && Math.Abs(mult - 2.0) < 1e-6,
			"111a: 12175 Angel Spear resolves to 46% / 2.0x (got " + chance + " / " + mult + ")");

		EquipmentPassiveHelper.ResolveWeaponCrit(12176, 0, 0, out chance, out mult);
		Assert(Math.Abs(chance - 0.46) < 1e-6 && Math.Abs(mult - 2.0) < 1e-6,
			"111b: 12176 Elf Spear resolves to 46% / 2.0x (got " + chance + " / " + mult + ")");

		EquipmentPassiveHelper.ResolveWeaponCrit(11101, 0, 0, out chance, out mult);
		Assert(Math.Abs(chance - 0.24) < 1e-6 && Math.Abs(mult - 2.0) < 1e-6,
			"111c: 11101 Sky Blade resolves to 24% / 2.0x (got " + chance + " / " + mult + ")");

		// 111d: Magic attack with 12175 (46% / 2.0x) triggers magic crit and doubles damage
		int magicCritCount = 0;
		long magicCritSum = 0;
		int magicNormalCount = 0;
		long magicNormalSum = 0;
		for (int i = 0; i < 120; i++)
		{
			bool isCrit;
			int dmg = BattleManager.CalcSkillDamage(
				200, 10, Affinity.Normal, Affinity.Normal, false, 1.0, false,
				RebornJob.none, RebornJob.none, true, 0.46, 2.0, 0.0, 0.0, out isCrit);
			if (isCrit) { magicCritCount++; magicCritSum += dmg; }
			else { magicNormalCount++; magicNormalSum += dmg; }
		}
		Assert(magicCritCount > 0 && magicNormalCount > 0,
			"111d: Magic 46% crit produced both crits and non-crits (crit=" + magicCritCount + ", norm=" + magicNormalCount + ")");
		double magicCritAvg = (double)magicCritSum / (double)magicCritCount;
		double magicNormAvg = (double)magicNormalSum / (double)magicNormalCount;
		Assert(magicCritAvg > magicNormAvg * 1.5,
			"111d: Magic 2.0x crit avg significantly exceeds non-crit (critAvg=" + magicCritAvg + ", normAvg=" + magicNormAvg + ")");

		// 111e: Physical attack with 12176 (46% / 2.0x) triggers physical crit even for RebornJob.none
		int physCritCount = 0;
		long physCritSum = 0;
		int physNormalCount = 0;
		long physNormalSum = 0;
		for (int i = 0; i < 120; i++)
		{
			bool isCrit;
			int dmg = BattleManager.CalcSkillDamage(
				200, 10, Affinity.Normal, Affinity.Normal, false, 1.0, false,
				RebornJob.none, RebornJob.none, false, 0.46, 2.0, 0.0, 0.0, out isCrit);
			if (isCrit) { physCritCount++; physCritSum += dmg; }
			else { physNormalCount++; physNormalSum += dmg; }
		}
		Assert(physCritCount > 0 && physNormalCount > 0,
			"111e: Physical 46% crit produced both crits and non-crits (crit=" + physCritCount + ", norm=" + physNormalCount + ")");
		double physCritAvg = (double)physCritSum / (double)physCritCount;
		double physNormAvg = (double)physNormalSum / (double)physNormalCount;
		Assert(physCritAvg > physNormAvg * 1.5,
			"111e: Physical 2.0x crit avg significantly exceeds non-crit (critAvg=" + physCritAvg + ", normAvg=" + physNormAvg + ")");

		// 111f: Legacy 11-param CalcSkillDamage with RebornJob.none still never crits
		for (int i = 0; i < 30; i++)
		{
			bool legacyCrit;
			BattleManager.CalcSkillDamage(200, 10, Affinity.Normal, Affinity.Normal, false, 1.0, false, RebornJob.none, RebornJob.none, false, out legacyCrit);
			Assert(!legacyCrit, "111f: Legacy 11-param RebornJob.none never crits");
		}
	}

	public static void T112_Battle_HighCritWeaponArmorBonusAndCritDiamond(Phase4Ctx c)
	{
		Console.WriteLine("[Test 112] High Crit 3.0x Weapon (10104) + Crit Armor (21410 +0.15) + Crit Diamond (62005 18%)");
		Player p1 = c.P1;
		PhxItemDat itemDat = c.ItemDat;

		try
		{
			double chance, mult;
			EquipmentPassiveHelper.ResolveWeaponCrit(10104, 0, 0, out chance, out mult);
			Assert(Math.Abs(chance - 0.24) < 1e-6 && Math.Abs(mult - 3.0) < 1e-6,
				"112a: 10104 Soul Scythe resolves to 24% / 3.0x (got " + chance + " / " + mult + ")");

			// 10104 + 62005 (18% crit diamond) -> 42% / 3.0x
			EquipmentPassiveHelper.ResolveWeaponCrit(10104, 0, 62005, out chance, out mult);
			Assert(Math.Abs(chance - 0.42) < 1e-6 && Math.Abs(mult - 3.0) < 1e-6,
				"112b: 10104 + 62005 (18% crit diamond) resolves to 42% / 3.0x (got " + chance + " / " + mult + ")");

			// Non-crit weapon + 62005 (18% crit diamond) -> 18% / 2.0x
			EquipmentPassiveHelper.ResolveWeaponCrit(10002, 0, 62005, out chance, out mult);
			Assert(Math.Abs(chance - 0.18) < 1e-6 && Math.Abs(mult - 2.0) < 1e-6,
				"112c: Non-crit weapon + 62005 resolves to 18% / 2.0x (got " + chance + " / " + mult + ")");

			// 21410 Bluebird Outfit (+0.15 crit damage) stacked with 10104 -> 3.15x
			PhxItemInfo info21410 = itemDat.GetItemByID(21410);
			Assert(info21410 != null && info21410.ItemID == 21410, "112d: 21410 exists in Item.dat");
			p1.Wear(2, new Item(info21410));
			double armorBonus = EquipmentPassiveHelper.GetPlayerCritDamageBonus(p1);
			Assert(Math.Abs(armorBonus - 0.15) < 1e-6,
				"112d: 21410 grants +0.15 crit damage bonus (got " + armorBonus + ")");

			double combinedMult = mult; // verify 3.0 + 0.15 = 3.15
			EquipmentPassiveHelper.ResolveWeaponCrit(10104, 0, 62005, out chance, out combinedMult);
			combinedMult += armorBonus;
			Assert(Math.Abs(combinedMult - 3.15) < 1e-6,
				"112e: Combined 10104 + 21410 crit multiplier is 3.15x (got " + combinedMult + ")");

			// Verify 3.15x crit deals ~3x damage compared to non-crit
			long critSum = 0;
			int critCnt = 0;
			long normSum = 0;
			int normCnt = 0;
			for (int i = 0; i < 120; i++)
			{
				bool isCrit;
				int dmg = BattleManager.CalcSkillDamage(
					200, 10, Affinity.Normal, Affinity.Normal, false, 1.0, false,
					RebornJob.none, RebornJob.none, false, chance, combinedMult, 0.0, 0.0, out isCrit);
				if (isCrit) { critCnt++; critSum += dmg; }
				else { normCnt++; normSum += dmg; }
			}
			Assert(critCnt > 0 && normCnt > 0, "112f: 42% crit produced both crits and non-crits");
			double critAvg = (double)critSum / (double)critCnt;
			double normAvg = (double)normSum / (double)normCnt;
			Assert(critAvg > normAvg * 2.4,
				"112f: 3.15x crit avg >> non-crit avg (critAvg=" + critAvg + ", normAvg=" + normAvg + ")");
		}
		finally
		{
			p1.unWear(2);
		}
	}

	public static void T113_Battle_ForgeScalingCritAndForgeMaxHpArmor(Phase4Ctx c)
	{
		Console.WriteLine("[Test 113] Forge-Scaling Crit (11166 / 10112) & Forge Extra MaxHP Armor (21439 sub=182)");
		Player p1 = c.P1;
		PhxItemDat itemDat = c.ItemDat;
		double chance, mult;

		// 113a: 11166 Demon Sword (sub=161: forge/2 %, cap 50%)
		EquipmentPassiveHelper.ResolveWeaponCrit(11166, 0, 0, out chance, out mult);
		Assert(Math.Abs(chance - 0.0) < 1e-6 && Math.Abs(mult - 1.0) < 1e-6,
			"113a: 11166 Forge+0 -> 0% (got " + chance + ")");
		EquipmentPassiveHelper.ResolveWeaponCrit(11166, 20, 0, out chance, out mult);
		Assert(Math.Abs(chance - 0.10) < 1e-6 && Math.Abs(mult - 2.0) < 1e-6,
			"113a: 11166 Forge+20 -> 10% / 2.0x (got " + chance + " / " + mult + ")");
		EquipmentPassiveHelper.ResolveWeaponCrit(11166, 120, 0, out chance, out mult);
		Assert(Math.Abs(chance - 0.50) < 1e-6 && Math.Abs(mult - 2.0) < 1e-6,
			"113a: 11166 Forge+120 -> 50% cap / 2.0x (got " + chance + " / " + mult + ")");

		// 113b: 10112 Azure Dragon Roar (sub=203/177: 30% + forge/10 %, cap 40%)
		EquipmentPassiveHelper.ResolveWeaponCrit(10112, 0, 0, out chance, out mult);
		Assert(Math.Abs(chance - 0.30) < 1e-6 && Math.Abs(mult - 2.0) < 1e-6,
			"113b: 10112 Forge+0 -> 30% / 2.0x (got " + chance + " / " + mult + ")");
		EquipmentPassiveHelper.ResolveWeaponCrit(10112, 50, 0, out chance, out mult);
		Assert(Math.Abs(chance - 0.35) < 1e-6 && Math.Abs(mult - 2.0) < 1e-6,
			"113b: 10112 Forge+50 -> 35% / 2.0x (got " + chance + " / " + mult + ")");
		EquipmentPassiveHelper.ResolveWeaponCrit(10112, 120, 0, out chance, out mult);
		Assert(Math.Abs(chance - 0.40) < 1e-6 && Math.Abs(mult - 2.0) < 1e-6,
			"113b: 10112 Forge+120 -> 40% cap / 2.0x (got " + chance + " / " + mult + ")");

		// 113c: 21439 Chinese Outfit (sub=182: extra MaxHP +2 per forge, cap +200) on Player & Pet
		PetData pet = PetHelper.CreateByNpcId(14162);
		try
		{
			PhxItemInfo info21439 = itemDat.GetItemByID(21439);
			Assert(info21439 != null && info21439.ItemID == 21439, "113c: 21439 exists in Item.dat");
			ItemPriceInfo pInfo21439 = ItemDatLoader.Get(21439);
			Assert(pInfo21439 != null && pInfo21439.SpecialStatus == 182,
				"113c: 21439 SpecialStatus == 182 (got " + (pInfo21439 != null ? pInfo21439.SpecialStatus.ToString() : "null") + ")");

			int posSlots21439 = 0;
			bool hasBaseHp21439 = false;
			if (info21439.StatusType != null && info21439.StatusUp != null)
			{
				int stLen = Math.Min(info21439.StatusType.Length, info21439.StatusUp.Length);
				for (int j = 0; j < stLen; j++)
				{
					ushort st = info21439.StatusType[j];
					if ((st == 207 || st == 208 || st == 210 || st == 211 || st == 214 || st == 215 || st == 216) && info21439.StatusUp[j] > 100)
					{
						posSlots21439++;
						if (st == 207) hasBaseHp21439 = true;
					}
				}
			}
			int stdForge10 = hasBaseHp21439 ? ((posSlots21439 <= 1) ? 20 : 10) : 0;
			int stdForge120 = hasBaseHp21439 ? ((posSlots21439 <= 1) ? 240 : 120) : 0;

			Item eq0 = new Item(info21439);
			eq0.Forge = 0;
			p1.Wear(2, eq0);
			int hpForge0 = p1[(byte)2].HP;

			p1[(byte)2].Forge = 10;
			int hpForge10 = p1[(byte)2].HP;
			Assert(hpForge10 - hpForge0 == stdForge10 + 20,
				"113c: Player 21439 Forge+10 adds +20 sub=182 extra MaxHP (delta=" + (hpForge10 - hpForge0) + ", expected=" + (stdForge10 + 20) + ")");

			p1[(byte)2].Forge = 120;
			int hpForge120 = p1[(byte)2].HP;
			Assert(hpForge120 - hpForge0 == stdForge120 + 200,
				"113c: Player 21439 Forge+120 sub=182 extra MaxHP capped at +200 (delta=" + (hpForge120 - hpForge0) + ", expected=" + (stdForge120 + 200) + ")");

			// Verify same rule on PetData.RecalcEquipBonuses
			pet.SetEquip(2, 21439, 0, 0, 0, 0, 0);
			pet.RecalcEquipBonuses(itemDat);
			int petHp0 = pet.EquipMaxHP;

			pet.SetEquip(2, 21439, 0, 10, 0, 0, 0);
			pet.RecalcEquipBonuses(itemDat);
			int petHp10 = pet.EquipMaxHP;
			Assert(petHp10 - petHp0 == stdForge10 + 20,
				"113d: Pet 21439 Forge+10 adds +20 sub=182 extra MaxHP (delta=" + (petHp10 - petHp0) + ", expected=" + (stdForge10 + 20) + ")");

			pet.SetEquip(2, 21439, 0, 120, 0, 0, 0);
			pet.RecalcEquipBonuses(itemDat);
			int petHp120 = pet.EquipMaxHP;
			Assert(petHp120 - petHp0 == stdForge120 + 200,
				"113d: Pet 21439 Forge+120 sub=182 extra MaxHP capped at +200 (delta=" + (petHp120 - petHp0) + ", expected=" + (stdForge120 + 200) + ")");
		}
		finally
		{
			p1.unWear(2);
		}
	}

	public static void T114_Battle_AntiSealLowHpBoostAndDamageReduction(Phase4Ctx c)
	{
		Console.WriteLine("[Test 114] Anti-Seal (25769/22616 + 80% cap), Low-HP Boost (10133), & Damage Reduction (21500)");
		Player p1 = c.P1;
		PhxItemDat itemDat = c.ItemDat;

		try
		{
			// 114a: Anti-seal stacking (25769 = 15%, 22616 = 5% -> 20%; 6x 15% = 90% -> 80% cap)
			double seal1 = EquipmentPassiveHelper.GetAntiSealChance(new ushort[] { 25769, 0, 0, 0, 0, 0 });
			Assert(Math.Abs(seal1 - 0.15) < 1e-6, "114a: 25769 Flying Ribbon grants 15% anti-seal (got " + seal1 + ")");

			double seal2 = EquipmentPassiveHelper.GetAntiSealChance(new ushort[] { 22616, 0, 0, 0, 0, 0 });
			Assert(Math.Abs(seal2 - 0.05) < 1e-6, "114a: 22616 Angel Blessing grants 5% anti-seal (got " + seal2 + ")");

			double sealBoth = EquipmentPassiveHelper.GetAntiSealChance(new ushort[] { 22616, 0, 0, 0, 0, 25769 });
			Assert(Math.Abs(sealBoth - 0.20) < 1e-6, "114a: 25769 + 22616 stack to 20% anti-seal (got " + sealBoth + ")");

			double sealCap = EquipmentPassiveHelper.GetAntiSealChance(new ushort[] { 25769, 25769, 25769, 25769, 25769, 25769 });
			Assert(Math.Abs(sealCap - 0.80) < 1e-6, "114a: Anti-seal clamps at 80% cap (got " + sealCap + ")");

			Assert(BattleManager.IsControlStatus(BattleStatusType.Freeze) &&
				BattleManager.IsControlStatus(BattleStatusType.Stone) &&
				BattleManager.IsControlStatus(BattleStatusType.Confuse) &&
				BattleManager.IsControlStatus(BattleStatusType.Sleep) &&
				BattleManager.IsControlStatus(BattleStatusType.Paralyze) &&
				BattleManager.IsControlStatus(BattleStatusType.Seal) &&
				!BattleManager.IsControlStatus(BattleStatusType.Poison),
				"114b: IsControlStatus covers all 6 control/seal statuses and excludes Poison");

			// 114c: Low-HP damage boost (10133 Immortal Flame, HP < 50% -> +3%)
			PhxItemInfo info10133 = itemDat.GetItemByID(10133);
			Assert(info10133 != null && info10133.ItemID == 10133, "114c: 10133 exists in Item.dat");
			p1.Wear(3, new Item(info10133));
			p1.FillHP();
			Assert(Math.Abs(EquipmentPassiveHelper.GetPlayerLowHpDamageBonus(p1) - 0.0) < 1e-6,
				"114c: 10133 gives 0% bonus when HP >= 50%");

			p1.CurHP = Math.Max(1, (p1.FullHP / 2) - 1);
			double lowBonus = EquipmentPassiveHelper.GetPlayerLowHpDamageBonus(p1);
			Assert(Math.Abs(lowBonus - 0.03) < 1e-6,
				"114c: 10133 gives 3% bonus when HP < 50% (got " + lowBonus + ")");

			// Verify lowHpBonus increases CalcSkillDamage output
			long baseDmgSum = 0;
			long boostDmgSum = 0;
			for (int i = 0; i < 60; i++)
			{
				bool c1, c2;
				baseDmgSum += BattleManager.CalcSkillDamage(300, 10, Affinity.Normal, Affinity.Normal, false, 1.0, false, RebornJob.none, RebornJob.none, false, 0.0, 1.0, 0.0, 0.0, out c1);
				boostDmgSum += BattleManager.CalcSkillDamage(300, 10, Affinity.Normal, Affinity.Normal, false, 1.0, false, RebornJob.none, RebornJob.none, false, 0.0, 1.0, 0.25, 0.0, out c2);
			}
			Assert(boostDmgSum > baseDmgSum * 1.15,
				"114d: Low-HP boost increases CalcSkillDamage (base=" + baseDmgSum + ", boost=" + boostDmgSum + ")");

			// 114e: Physical-only damage reduction (21500 Crimson Gown: 5% physical only, 0% magic)
			PhxItemInfo info21500 = itemDat.GetItemByID(21500);
			Assert(info21500 != null && info21500.ItemID == 21500, "114e: 21500 exists in Item.dat");
			p1.Wear(2, new Item(info21500));
			double physRed = EquipmentPassiveHelper.GetPlayerDamageReduction(p1, false);
			double magRed = EquipmentPassiveHelper.GetPlayerDamageReduction(p1, true);
			Assert(Math.Abs(physRed - 0.05) < 1e-6 && Math.Abs(magRed - 0.0) < 1e-6,
				"114e: 21500 grants 5% physical reduction and 0% magic reduction (phys=" + physRed + ", mag=" + magRed + ")");

			// Verify targetDmgReduce decreases CalcSkillDamage output
			long redDmgSum = 0;
			for (int i = 0; i < 60; i++)
			{
				bool c3;
				redDmgSum += BattleManager.CalcSkillDamage(300, 10, Affinity.Normal, Affinity.Normal, false, 1.0, false, RebornJob.none, RebornJob.none, false, 0.0, 1.0, 0.0, 0.30, out c3);
			}
			Assert(redDmgSum < baseDmgSum * 0.80,
				"114f: Damage reduction decreases CalcSkillDamage (base=" + baseDmgSum + ", reduced=" + redDmgSum + ")");
		}
		finally
		{
			p1.unWear(2);
			p1.unWear(3);
			p1.FillHP();
		}
	}

	public static void T115_Battle_FriendshipBroochPetDoubleAttack(Phase4Ctx c)
	{
		Console.WriteLine("[Test 115] Friendship Brooch (25207 sub=136): Amity 99 normal vs Amity 100 2x ATK/MATK");
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		PhxItemDat itemDat = c.ItemDat;
		GameMap sharedMap = c.Map;
		byte prevActivePet = p1.ActivePetSlot;

		PetData pet = PetHelper.CreateByNpcId(14162);
		pet.Str = 80;
		pet.Int = 80;
		pet.Con = 40;
		pet.Agi = 40;
		pet.Level = 30;
		p1.AddPet(pet, false);
		p1.SetActivePet(pet.Slot, false);

		try
		{
			ItemPriceInfo broochInfo = ItemDatLoader.Get(25207);
			Assert(broochInfo != null && broochInfo.SpecialStatus == 136,
				"115a: 25207 Friendship Brooch loaded with SpecialStatus=136");

			pet.SetEquip(6, 25207, 0);
			pet.RecalcEquipBonuses(itemDat);
			pet.FullRestore();

			// Amity 99: NOT active
			pet.Amity = 99;
			int baseFullAtk = pet.FullAtk;
			int baseFullMatk = pet.FullMatk;
			Assert(!EquipmentPassiveHelper.IsFriendshipBroochActive(pet),
				"115b: Amity 99 does not activate Friendship Brooch");
			Assert(BattleManager.GetEffectivePetAttackStat(pet, false) == baseFullAtk &&
				BattleManager.GetEffectivePetAttackStat(pet, true) == baseFullMatk,
				"115b: Amity 99 keeps base FullAtk/FullMatk");

			// Amity 100: active -> FullAtk/FullMatk reflect 2x directly, and BattleManager does NOT double-multiply
			pet.Amity = 100;
			Assert(EquipmentPassiveHelper.IsFriendshipBroochActive(pet) &&
				EquipmentPassiveHelper.GetPetFriendshipBroochBonusPct(pet) == 100,
				"115c: Amity 100 activates 25207 Friendship Brooch (+100%)");
			Assert(pet.FullAtk == baseFullAtk * 2 && pet.FullMatk == baseFullMatk * 2,
				"115c: Amity 100 doubles PetData.FullAtk and FullMatk directly on panel");
			Assert(BattleManager.GetEffectivePetAttackStat(pet, false) == pet.FullAtk &&
				BattleManager.GetEffectivePetAttackStat(pet, true) == pet.FullMatk,
				"115c: BattleManager.GetEffectivePetAttackStat does not double-multiply brooch");

			// Tiered brooches: 25799 (+10%), 25810 (+20%), 25821 (+30%), 25635 (+100% upgraded)
			pet.SetEquip(6, 25799, 0);
			pet.RecalcEquipBonuses(itemDat);
			int atk10 = (int)(((long)(pet.RawAtk + pet.EquipAtk) * 110L + 50L) / 100L);
			Assert(EquipmentPassiveHelper.GetPetFriendshipBroochBonusPct(pet) == 10 &&
				pet.FullAtk == atk10 && BattleManager.GetEffectivePetAttackStat(pet, false) == atk10,
				"115c2: 25799 Cute Brooch grants +10% (not 2x, no double-multiply)");
			pet.SetEquip(6, 25810, 0);
			pet.RecalcEquipBonuses(itemDat);
			int atk20 = (int)(((long)(pet.RawAtk + pet.EquipAtk) * 120L + 50L) / 100L);
			Assert(EquipmentPassiveHelper.GetPetFriendshipBroochBonusPct(pet) == 20 &&
				pet.FullAtk == atk20 && BattleManager.GetEffectivePetAttackStat(pet, false) == atk20,
				"115c3: 25810 Naughty Brooch grants +20% (not 2x, no double-multiply)");
			pet.SetEquip(6, 25821, 0);
			pet.RecalcEquipBonuses(itemDat);
			int atk30 = (int)(((long)(pet.RawAtk + pet.EquipAtk) * 130L + 50L) / 100L);
			Assert(EquipmentPassiveHelper.GetPetFriendshipBroochBonusPct(pet) == 30 &&
				pet.FullAtk == atk30 && BattleManager.GetEffectivePetAttackStat(pet, false) == atk30,
				"115c4: 25821 Kind Brooch grants +30% (not 2x, no double-multiply)");
			pet.SetEquip(6, 25635, 0);
			pet.RecalcEquipBonuses(itemDat);
			int atk100 = (pet.RawAtk + pet.EquipAtk) * 2;
			Assert(EquipmentPassiveHelper.GetPetFriendshipBroochBonusPct(pet) == 100 &&
				pet.FullAtk == atk100 && BattleManager.GetEffectivePetAttackStat(pet, false) == atk100,
				"115c5: 25635 Friendship Brooch+10 grants +100% (2x, no double-multiply)");
			// Restore 25207 for battle damage measurement below
			pet.SetEquip(6, 25207, 0);
			pet.RecalcEquipBonuses(itemDat);
			pet.FullRestore();

			// End-to-end battle verification: measure pet damage at Amity 99 vs Amity 100
			p1.CurMap = sharedMap;
			p1.FillHP();
			p1.FillSP();
			p1.SetBaseStat((byte)30, (ushort)20);

			NpcInfo mobInfo = new NpcInfo();
			mobInfo.NpcID = 17001; mobInfo.Name = "BroochDummy"; mobInfo.Level = 5;
			mobInfo.HP = 50000; mobInfo.SP = 10; mobInfo.STR = 1; mobInfo.CON = 1; mobInfo.AGI = 1;
			List<NpcInfo> mobs = new List<NpcInfo>();
			mobs.Add(mobInfo);
			Assert(BattleManager.StartWildBattle(p1, mobs, 140), "115d: Started Friendship Brooch battle");
			DrainOutgoingPackets(p1);

			object sessDict = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
			object[] tArgs = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, tArgs) && tArgs[1] != null, "115d: Retrieved BattleSession");
			object sess = tArgs[1];
			Type sessType = sess.GetType();
			System.Collections.IList sessMobs = (System.Collections.IList)sessType.GetField("Mobs").GetValue(sess);
			Game.Battle.MobFighter mob0 = (Game.Battle.MobFighter)sessMobs[0];

			// Sample 10 pet hits at Amity 99 and 10 pet hits at Amity 100 via BuildOffensiveAttackBlock
			MethodInfo buildBlockMi = typeof(BattleManager).GetMethod("PrepareSingleAttackBlock", BindingFlags.NonPublic | BindingFlags.Static);
			Assert(buildBlockMi != null, "115d: Found PrepareSingleAttackBlock");
			Type pendingTurnType = typeof(BattleManager).GetNestedType("PendingTurn", BindingFlags.NonPublic);
			object petTurn = Activator.CreateInstance(pendingTurnType);
			pendingTurnType.GetField("ActorIndex").SetValue(petTurn, -1);
			pendingTurnType.GetField("ParticipantIndex").SetValue(petTurn, 0);
			pendingTurnType.GetField("DstX").SetValue(petTurn, mob0.GridX);
			pendingTurnType.GetField("DstY").SetValue(petTurn, mob0.GridY);
			pendingTurnType.GetField("SkillId").SetValue(petTurn, (ushort)10001);

			long sumAmity99 = 0;
			pet.Amity = 99;
			for (int i = 0; i < 10; i++)
			{
				mob0.CurHP = 50000;
				buildBlockMi.Invoke(null, new object[] { sess, petTurn, 1.0, mob0 });
				sumAmity99 += (50000 - mob0.CurHP);
			}

			long sumAmity100 = 0;
			pet.Amity = 100;
			for (int i = 0; i < 10; i++)
			{
				mob0.CurHP = 50000;
				buildBlockMi.Invoke(null, new object[] { sess, petTurn, 1.0, mob0 });
				sumAmity100 += (50000 - mob0.CurHP);
			}

			Assert(sumAmity99 > 0 && sumAmity100 > (long)(sumAmity99 * 1.6),
				"115e: Amity 100 pet battle damage ~2x Amity 99 (sum99=" + sumAmity99 + ", sum100=" + sumAmity100 + ")");
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			p1.SetActivePet(prevActivePet, false);
			p1.FillHP();
			p1.FillSP();
			DrainOutgoingPackets(p1);
		}
	}


	public static void T116_Battle_C01SkillClassificationAndWisStatusFormula(Phase4Ctx c)
	{
		Console.WriteLine("[Test 116] C-01 Skill Classification (11051/11080/12043/12048/15100) & C-06 WIS Status Formula");

		SkillInfo sk11051 = SkillDatLoader.Get(11051);
		Assert(sk11051 != null, "116a: Skill 11051 (Ice Freeze) loaded from Skill.dat");
		Assert(!sk11051.IsReviveSkill(), "116a: 11051 must NOT be classified as a revive skill");
		Assert(!sk11051.IsCureSkill(), "116a: 11051 must NOT be classified as a cure skill");
		Assert(sk11051.StatusType == BattleStatusType.Freeze, "116a: 11051 StatusType is Freeze (actual=" + sk11051.StatusType + ")");

		SkillInfo sk11080 = SkillDatLoader.Get(11080);
		Assert(sk11080 != null, "116b: Skill 11080 (Water Mirror Shield) loaded from Skill.dat");
		Assert(!sk11080.IsCureSkill(), "116b: 11080 must NOT be classified as a cure/cleanse skill");
		Assert(!sk11080.IsReviveSkill(), "116b: 11080 must NOT be classified as a revive skill");
		Assert(sk11080.EffectType == 4, "116b: 11080 EffectType == 4 (actual=" + sk11080.EffectType + ")");
		Assert(sk11080.StatusType == BattleStatusType.None, "116b: 11080 StatusType == None");

		SkillInfo sk12043 = SkillDatLoader.Get(12043);
		Assert(sk12043 != null, "116c: Skill 12043 (Awaken) loaded from Skill.dat");
		Assert(sk12043.IsCureSkill(), "116c: 12043 is classified as a cure/cleanse skill");
		Assert(sk12043.StatusType == BattleStatusType.None, "116c: 12043 must NOT be classified as Stone/Seal (actual=" + sk12043.StatusType + ")");

		SkillInfo sk12048 = SkillDatLoader.Get(12048);
		Assert(sk12048 != null, "116d: Skill 12048 (Thaw) loaded from Skill.dat");
		Assert(sk12048.IsCureSkill(), "116d: 12048 is classified as a cure/cleanse skill");
		Assert(sk12048.StatusType == BattleStatusType.None, "116d: 12048 must NOT be classified as Seal/Stone (actual=" + sk12048.StatusType + ")");

		SkillInfo sk15100 = SkillDatLoader.Get(15100);
		Assert(sk15100 != null && sk15100.IsCureSkill() && sk15100.StatusType == BattleStatusType.None,
			"116e: 15100 (Antidote) is cure skill with StatusType == None");

		SkillInfo sk11053 = SkillDatLoader.Get(11053);
		Assert(sk11053 != null && sk11053.IsReviveSkill(), "116f: 11053 (Revive) is recognized by IsReviveSkill()");

		// C-06: WIS differential affects status hit chance
		int lowWisChance = BattleManager.CalcStatusSuccessChance(sk11051, 10, 80, RebornJob.none, RebornJob.none);
		int highWisChance = BattleManager.CalcStatusSuccessChance(sk11051, 120, 20, RebornJob.none, RebornJob.none);
		Assert(highWisChance > lowWisChance,
			"116g: Higher caster WIS yields higher status hit chance (high=" + highWisChance + ", low=" + lowWisChance + ")");
	}

	public static void T117_Battle_C02EffectType4ShieldProtectsAllyWithoutDamagingMob(Phase4Ctx c)
	{
		Player p1 = c.P1; uint cid1 = c.Cid1; GameMap sharedMap = c.Map;
		Console.WriteLine("[Test 117] C-02 EffectType==4 Shield Protects Ally & Does Not Damage Enemy");

		byte prevActivePet = p1.ActivePetSlot;
		try
		{
			BattleManager.ForceClear(cid1);
			p1.CurMap = sharedMap;
			p1.FillHP();
			p1.FillSP();
			p1.SetBaseStat((byte)30, (ushort)20);

			PetData pet = PetHelper.CreateByNpcId(14162);
			Assert(pet != null && p1.AddPet(pet, false), "117a: Added companion pet");
			pet.FullRestore();
			p1.SetActivePet(pet.Slot, false);

			NpcInfo mobInfo = new NpcInfo();
			mobInfo.NpcID = 17001; mobInfo.Name = "ShieldDummy"; mobInfo.Level = 5;
			mobInfo.HP = 5000; mobInfo.SP = 10; mobInfo.STR = 1; mobInfo.CON = 1; mobInfo.AGI = 1;
			List<NpcInfo> mobs = new List<NpcInfo>();
			mobs.Add(mobInfo);
			Assert(BattleManager.StartWildBattle(p1, mobs, 140), "117a: Started wild battle");
			DrainOutgoingPackets(p1);

			object sessDict = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
			object[] tArgs = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, tArgs) && tArgs[1] != null, "117b: Retrieved BattleSession");
			object sess = tArgs[1];
			Type sessType = sess.GetType();
			System.Collections.IList sessParts = (System.Collections.IList)sessType.GetField("Participants").GetValue(sess);
			System.Collections.IList sessMobs = (System.Collections.IList)sessType.GetField("Mobs").GetValue(sess);
			object part0 = sessParts[0];
			Game.Battle.MobFighter mob0 = (Game.Battle.MobFighter)sessMobs[0];

			MethodInfo execPlayerMi = typeof(BattleManager).GetMethod("ExecuteParticipantSkillTurn", BindingFlags.NonPublic | BindingFlags.Static);
			Assert(execPlayerMi != null, "117b: Found ExecuteParticipantSkillTurn");
			Type pendingTurnType = typeof(BattleManager).GetNestedType("PendingTurn", BindingFlags.NonPublic);

			// Cast 11080 (Water Mirror Shield, EffectType=4) on self (4,2)
			object shieldTurn = Activator.CreateInstance(pendingTurnType);
			pendingTurnType.GetField("ActorIndex").SetValue(shieldTurn, 0);
			pendingTurnType.GetField("ParticipantIndex").SetValue(shieldTurn, 0);
			pendingTurnType.GetField("DstX").SetValue(shieldTurn, (byte)4);
			pendingTurnType.GetField("DstY").SetValue(shieldTurn, (byte)2);
			pendingTurnType.GetField("SkillId").SetValue(shieldTurn, (ushort)11080);

			p1.CurSP = Math.Max(p1.FullSP, 200);
			DrainOutgoingPackets(p1);
			execPlayerMi.Invoke(null, new object[] { sess, part0, shieldTurn });
			List<byte[]> pkts = DrainOutgoingPackets(p1);

			int shieldTurns = (int)part0.GetType().GetField("ShieldTurns").GetValue(part0);
			Assert(mob0.CurHP == 5000, "117c: EffectType=4 shield did NOT damage mob (mobHP=" + mob0.CurHP + ")");
			Assert(shieldTurns == 3, "117c: Player ShieldTurns set to 3 (actual=" + shieldTurns + ")");

			bool foundShieldPkt = false;
			for (int i = 0; i < pkts.Count; i++)
			{
				byte[] b = pkts[i];
				// Header(4) + AC(50,1) + bodyLen(2) + srcX(1) + srcY(1) + skill(2) + pad(1) + tCnt(1) + dstX(1) + dstY(1) + hit(1) + atkType(1) + eCnt(1) + dmgType(1) + amount(4) + sign(1) = 25 bytes
				if (b != null && b.Length >= 25 && b[4] == 50 && b[5] == 1 &&
					b[14] == 4 && b[15] == 2 && b[16] == 1 && b[17] == 4 && b[19] == 25 &&
					BitConverter.ToUInt32(b, 20) == 0u && b[24] == 0)
				{
					foundShieldPkt = true;
					break;
				}
			}
			Assert(foundShieldPkt, "117d: Emitted AC 50,1 shield packet (dst=(4,2), hit=1, atkType=4, DmgType=25, Amount=0, Sign=0)");

			// Cast 11080 targeting pet tile (3,2)
			pendingTurnType.GetField("DstX").SetValue(shieldTurn, (byte)3);
			pendingTurnType.GetField("DstY").SetValue(shieldTurn, (byte)2);
			p1.CurSP = Math.Max(p1.FullSP, 200);
			execPlayerMi.Invoke(null, new object[] { sess, part0, shieldTurn });
			int petShieldTurns = (int)part0.GetType().GetField("PetShieldTurns").GetValue(part0);
			Assert(petShieldTurns == 3 && mob0.CurHP == 5000, "117e: Casting EffectType=4 on pet (3,2) sets PetShieldTurns=3 without damaging mob");
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			p1.SetActivePet(prevActivePet, false);
			p1.FillHP();
			p1.FillSP();
			DrainOutgoingPackets(p1);
		}
	}

	public static void T118_Battle_C03PlayerHealsPetAndPetHealsPlayer(Phase4Ctx c)
	{
		Player p1 = c.P1; uint cid1 = c.Cid1; GameMap sharedMap = c.Map;
		Console.WriteLine("[Test 118] C-03 Player Heals Injured Pet at (3,2) & Pet Heals Injured Player at (4,2)");

		byte prevActivePet = p1.ActivePetSlot;
		try
		{
			BattleManager.ForceClear(cid1);
			p1.CurMap = sharedMap;
			p1.FillHP();
			p1.FillSP();
			p1.SetBaseStat((byte)29, (ushort)40);

			PetData pet = PetHelper.CreateByNpcId(14162);
			Assert(pet != null && p1.AddPet(pet, false), "118a: Added companion pet");
			pet.FullRestore();
			p1.SetActivePet(pet.Slot, false);

			NpcInfo mobInfo = new NpcInfo();
			mobInfo.NpcID = 17001; mobInfo.Name = "HealDummy"; mobInfo.Level = 5;
			mobInfo.HP = 5000; mobInfo.SP = 10; mobInfo.STR = 1; mobInfo.CON = 1; mobInfo.AGI = 1;
			List<NpcInfo> mobs = new List<NpcInfo>();
			mobs.Add(mobInfo);
			Assert(BattleManager.StartWildBattle(p1, mobs, 140), "118a: Started wild battle");
			DrainOutgoingPackets(p1);

			object sessDict = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
			object[] tArgs = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, tArgs) && tArgs[1] != null, "118b: Retrieved BattleSession");
			object sess = tArgs[1];
			Type sessType = sess.GetType();
			System.Collections.IList sessParts = (System.Collections.IList)sessType.GetField("Participants").GetValue(sess);
			object part0 = sessParts[0];

			MethodInfo execPlayerMi = typeof(BattleManager).GetMethod("ExecuteParticipantSkillTurn", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo execPetMi = typeof(BattleManager).GetMethod("ExecuteParticipantPetTurn", BindingFlags.NonPublic | BindingFlags.Static);
			Assert(execPlayerMi != null && execPetMi != null, "118b: Found player/pet skill turn methods");
			Type pendingTurnType = typeof(BattleManager).GetNestedType("PendingTurn", BindingFlags.NonPublic);

			// 1. Injure pet and have player cast 11042 (Heal, EffectType=7) targeting pet tile (3,2)
			pet.CurHP = 10;
			int petHpBefore = pet.CurHP;
			object healPetTurn = Activator.CreateInstance(pendingTurnType);
			pendingTurnType.GetField("ActorIndex").SetValue(healPetTurn, 0);
			pendingTurnType.GetField("ParticipantIndex").SetValue(healPetTurn, 0);
			pendingTurnType.GetField("DstX").SetValue(healPetTurn, (byte)3);
			pendingTurnType.GetField("DstY").SetValue(healPetTurn, (byte)2);
			pendingTurnType.GetField("SkillId").SetValue(healPetTurn, (ushort)11042);

			p1.CurSP = Math.Max(p1.FullSP, 200);
			DrainOutgoingPackets(p1);
			execPlayerMi.Invoke(null, new object[] { sess, part0, healPetTurn });
			List<byte[]> healPetPkts = DrainOutgoingPackets(p1);

			Assert(pet.CurHP > petHpBefore, "118c: Player heal on (3,2) restored pet HP (" + petHpBefore + " -> " + pet.CurHP + ")");
			bool foundPetHealPkt = false;
			for (int i = 0; i < healPetPkts.Count; i++)
			{
				byte[] b = healPetPkts[i];
				if (b != null && b.Length >= 25 && b[4] == 50 && b[5] == 1 &&
					b[14] == 3 && b[15] == 2 && b[16] == 1 && b[17] == 4 && b[19] == 25 &&
					BitConverter.ToUInt32(b, 20) > 0u && b[24] == 0)
				{
					foundPetHealPkt = true;
					break;
				}
			}
			Assert(foundPetHealPkt, "118d: Emitted AC 50,1 heal packet targeting pet tile (3,2)");

			// 2. Injure player and have pet cast 11042 targeting player tile (4,2)
			p1.CurHP = 10;
			int playerHpBefore = p1.CurHP;
			pet.CurSP = Math.Max(pet.FullSP, 200);
			object petHealPlayerTurn = Activator.CreateInstance(pendingTurnType);
			pendingTurnType.GetField("ActorIndex").SetValue(petHealPlayerTurn, -1);
			pendingTurnType.GetField("ParticipantIndex").SetValue(petHealPlayerTurn, 0);
			pendingTurnType.GetField("DstX").SetValue(petHealPlayerTurn, (byte)4);
			pendingTurnType.GetField("DstY").SetValue(petHealPlayerTurn, (byte)2);
			pendingTurnType.GetField("SkillId").SetValue(petHealPlayerTurn, (ushort)11042);

			DrainOutgoingPackets(p1);
			execPetMi.Invoke(null, new object[] { sess, part0, pet, petHealPlayerTurn });
			List<byte[]> petHealPkts = DrainOutgoingPackets(p1);

			Assert(p1.CurHP > playerHpBefore, "118e: Pet heal on (4,2) restored player HP (" + playerHpBefore + " -> " + p1.CurHP + ")");
			bool foundPlayerHealPkt = false;
			for (int i = 0; i < petHealPkts.Count; i++)
			{
				byte[] b = petHealPkts[i];
				if (b != null && b.Length >= 25 && b[4] == 50 && b[5] == 1 &&
					b[14] == 4 && b[15] == 2 && b[16] == 1 && b[17] == 4 && b[19] == 25 &&
					BitConverter.ToUInt32(b, 20) > 0u && b[24] == 0)
				{
					foundPlayerHealPkt = true;
					break;
				}
			}
			Assert(foundPlayerHealPkt, "118f: Emitted AC 50,1 heal packet from pet targeting player tile (4,2)");
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			p1.SetActivePet(prevActivePet, false);
			p1.FillHP();
			p1.FillSP();
			DrainOutgoingPackets(p1);
		}
	}

	public static void T119_Battle_P01PetVictoryExpAppliesPlayerMultiplier(Phase4Ctx c)
	{
		Player p1 = c.P1; uint cid1 = c.Cid1; GameMap sharedMap = c.Map;
		Console.WriteLine("[Test 119] P-01 Active Surviving Pet Applies Player 2x EXP Multiplier & High-Level Curve");

		byte prevActivePet = p1.ActivePetSlot;
		double prevMult = p1.ExpBoostMultiplier;
		DateTime prevUntil = p1.ExpBoostUntil;
		try
		{
			Assert(BattleManager.CalcPetMobBaseExp(1) == 40L, "119a: Lv.1 pet base EXP keeps legacy floor (40)");
			Assert(BattleManager.CalcPetMobBaseExp(50) > (50L * 25L + 15L),
				"119a: High-level mob pet base EXP scales above linear 25*Lv+15");

			BattleManager.ForceClear(cid1);
			p1.CurMap = sharedMap;
			p1.FillHP();
			p1.FillSP();

			PetData pet = PetHelper.CreateByNpcId(14162);
			Assert(pet != null && p1.AddPet(pet, false), "119b: Added companion pet");
			pet.Level = 30;
			pet.TotalExp = PetData.ExpForLevel(30, false);
			pet.FullRestore();
			p1.SetActivePet(pet.Slot, false);

			MethodInfo finishMi = typeof(BattleManager).GetMethod("FinishBattle", BindingFlags.NonPublic | BindingFlags.Static);
			Assert(finishMi != null, "119b: Found FinishBattle");

			// Battle 1: 1x EXP multiplier
			p1.ExpBoostMultiplier = 1.0;
			p1.ExpBoostUntil = DateTime.MinValue;
			NpcInfo mob1 = new NpcInfo();
			mob1.NpcID = 17001; mob1.Name = "ExpMob1x"; mob1.Level = 20;
			mob1.HP = 100; mob1.SP = 10; mob1.STR = 1; mob1.CON = 1; mob1.AGI = 1;
			List<NpcInfo> mobs1 = new List<NpcInfo>();
			mobs1.Add(mob1);
			Assert(BattleManager.StartWildBattle(p1, mobs1, 140), "119c: Started 1x EXP battle");

			object sessDict = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
			object[] tArgs1 = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, tArgs1) && tArgs1[1] != null, "119c: Retrieved 1x BattleSession");
			long expBefore1x = pet.TotalExp;
			finishMi.Invoke(null, new object[] { tArgs1[1], true, false });
			long petGain1x = pet.TotalExp - expBefore1x;
			Assert(petGain1x > 0L, "119c: Pet gained EXP at 1x (gain=" + petGain1x + ")");

			// Battle 2: 2x EXP multiplier
			p1.ExpBoostMultiplier = 2.0;
			p1.ExpBoostUntil = DateTime.Now.AddMinutes(30);
			Assert(Math.Abs(p1.GetActiveExpMultiplier() - 2.0) < 0.001, "119d: Player 2x EXP multiplier active");
			NpcInfo mob2 = new NpcInfo();
			mob2.NpcID = 17001; mob2.Name = "ExpMob2x"; mob2.Level = 20;
			mob2.HP = 100; mob2.SP = 10; mob2.STR = 1; mob2.CON = 1; mob2.AGI = 1;
			List<NpcInfo> mobs2 = new List<NpcInfo>();
			mobs2.Add(mob2);
			Assert(BattleManager.StartWildBattle(p1, mobs2, 140), "119d: Started 2x EXP battle");

			object[] tArgs2 = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, tArgs2) && tArgs2[1] != null, "119d: Retrieved 2x BattleSession");
			long expBefore2x = pet.TotalExp;
			finishMi.Invoke(null, new object[] { tArgs2[1], true, false });
			long petGain2x = pet.TotalExp - expBefore2x;
			Assert(petGain2x == petGain1x * 2L,
				"119e: Pet gained exact 2x EXP with 2x EXP potion (1x=" + petGain1x + ", 2x=" + petGain2x + ")");
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			p1.ExpBoostMultiplier = prevMult;
			p1.ExpBoostUntil = prevUntil;
			p1.SetActivePet(prevActivePet, false);
			p1.FillHP();
			p1.FillSP();
			DrainOutgoingPackets(p1);
		}
	}

	public static void T120_Battle_R01AC44PartnerRebornLokaSwitchesNpcIdAndUpgradesEquip(Phase4Ctx c)
	{
		Player p1 = c.P1; uint cid1 = c.Cid1;
		Console.WriteLine("[Test 120] R-01 AC44 Partner Reborn Switches Loka 14162->31025, Upgrades 10063->10077 & Blocks Wild Mobs");

		Wonderland_Private_Server.ActionCodes.AC44 ac44 = new Wonderland_Private_Server.ActionCodes.AC44();
		try
		{
			BattleManager.ForceClear(cid1);

			ushort mappedLoka;
			Assert(PetHelper.TryGetClassicRebornNpcId(14162, out mappedLoka) && mappedLoka == 31025,
				"120a: TryGetClassicRebornNpcId(14162) == 31025");
			ushort mappedWild;
			Assert(!PetHelper.TryGetClassicRebornNpcId(17001, out mappedWild),
				"120a: Wild monster 17001 is NOT in rebornable companion table");

			// 1. Add Loka (14162) with her default weapon 10063 in slot 3 (EquipIds[2])
			PetData loka = PetHelper.CreateByNpcId(14162);
			Assert(loka != null, "120b: Created Loka (14162)");
			loka.EnsureArrays();
			Assert(loka.EquipIds[2] == 10063, "120b: Base Loka starts with exclusive weapon 10063");
			loka.Level = 30;
			loka.TotalExp = PetData.ExpForLevel(30, false);
			loka.Amity = 60;
			loka.Reborn = false;
			loka.FullRestore();
			Assert(p1.AddPet(loka, false), "120b: Added Loka to slot 1");

			DrainOutgoingPackets(p1);
			ac44.ProcessPkt(p1, BuildRawClientPacket(44, 1, loka.Slot));
			List<byte[]> lokaPkts = DrainOutgoingPackets(p1);

			Assert(HasAc44Result(lokaPkts, Wonderland_Private_Server.ActionCodes.AC44.ResultSuccess) && HasAc20Unlock(lokaPkts),
				"120c: AC44 reborn succeeded for Loka with ResultSuccess + 20,8");
			Assert(loka.Reborn && loka.NpcID == 31025 && loka.Level == 1,
				"120c: Loka switched to reborn NpcID=31025, Reborn=true, Level=1 (actual NpcID=" + loka.NpcID + ")");
			Assert(loka.EquipIds[2] == 10077,
				"120d: Loka exclusive weapon upgraded 10063 -> 10077 (actual=" + loka.EquipIds[2] + ")");

			// 2. Wild monster (17001) must be rejected by AC44
			PetData wildMob = new PetData();
			wildMob.NpcID = 17001;
			wildMob.Name = "WildMob";
			wildMob.Level = 50;
			wildMob.Amity = 100;
			wildMob.Reborn = false;
			wildMob.EnsureArrays();
			Assert(p1.AddPet(wildMob, false), "120e: Added wild monster 17001 to slot 2");

			DrainOutgoingPackets(p1);
			ac44.ProcessPkt(p1, BuildRawClientPacket(44, 1, wildMob.Slot));
			List<byte[]> wildPkts = DrainOutgoingPackets(p1);

			Assert(HasAc44Result(wildPkts, Wonderland_Private_Server.ActionCodes.AC44.ResultNotGrowable) && HasAc20Unlock(wildPkts),
				"120f: AC44 rejected wild monster 17001 with ResultNotGrowable (6) + 20,8");
			Assert(!wildMob.Reborn && wildMob.NpcID == 17001,
				"120f: Wild monster remained unchanged (Reborn=false, NpcID=17001)");
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			DrainOutgoingPackets(p1);
		}
	}


	public static void T130_Reborn_R02_JobSkillsAndGoddessSkillGranted(Phase4Ctx c)
	{
		Player p1 = c.P1; uint cid1 = c.Cid1;
		Console.WriteLine("[Test 130] R-02 Six Reborn Jobs Exclusive Skills & Elemental Goddess Skill Granted + AC 5,3 Sync");

		bool prevReborn = p1.Reborn;
		RebornJob prevJob = p1.Job;
		Affinity prevElem = p1.Element;
		ushort prevSp = p1.SkillPoints;
		long prevTotalExp = p1.TotalExp;
		Wonderland_Private_Server.ActionCodes.AC79 ac79 = new Wonderland_Private_Server.ActionCodes.AC79();
		try
		{
			BattleManager.ForceClear(cid1);

			// 1. Verify SkillDatLoader lookup for all 6 reborn jobs and all 4 elements
			RebornJob[] allJobs = new RebornJob[]
			{
				RebornJob.Killer, RebornJob.Warrior, RebornJob.Knight,
				RebornJob.Wit, RebornJob.Priest, RebornJob.Seer
			};
			for (int i = 0; i < allJobs.Length; i++)
			{
				ushort[] jobSkills = SkillDatLoader.GetRebornJobSkills(allJobs[i]);
				Assert(jobSkills != null && jobSkills.Length > 0,
					"130a: GetRebornJobSkills(" + allJobs[i] + ") returned at least 1 skill");
				for (int j = 0; j < jobSkills.Length; j++)
				{
					Assert(SkillDatLoader.Get(jobSkills[j]) != null,
						"130a: SkillDatLoader.Get(" + jobSkills[j] + ") != null for " + allJobs[i]);
				}
			}

			Affinity[] allElems = new Affinity[] { Affinity.Earth, Affinity.Water, Affinity.Fire, Affinity.Wind };
			for (int i = 0; i < allElems.Length; i++)
			{
				ushort gSkill = SkillDatLoader.GetGoddessSkill(allElems[i]);
				Assert(gSkill != 0 && SkillDatLoader.Get(gSkill) != null,
					"130b: GetGoddessSkill(" + allElems[i] + ") returned valid skill " + gSkill);
			}

			// 2. Test AC79 sub=1 initial reborn on p1 (Fire -> Knight) and verify skills + AC 5,3
			p1.Reborn = false;
			p1.Job = RebornJob.none;
			p1.Element = Affinity.Fire;
			ushort[] knightSkills = SkillDatLoader.GetRebornJobSkills(RebornJob.Knight);
			ushort fireGoddess = SkillDatLoader.GetGoddessSkill(Affinity.Fire);

			// Pre-learn first skill at Lv5 to verify AddSkill does NOT overwrite existing skill level
			if (knightSkills.Length > 0)
			{
				p1.SetSkill(knightSkills[0], 5, false);
			}

			DrainOutgoingPackets(p1);
			ac79.ProcessPkt(p1, BuildRawClientPacket(79, 1, (byte)RebornJob.Knight));
			List<byte[]> pkts = DrainOutgoingPackets(p1);

			Assert(p1.Reborn && p1.Job == RebornJob.Knight, "130c: AC79 sub=1 reborned p1 to Knight");
			for (int j = 0; j < knightSkills.Length; j++)
			{
				Assert(p1.HasSkill(knightSkills[j]), "130c: p1 learned Knight skill " + knightSkills[j]);
			}
			if (knightSkills.Length > 0)
			{
				Assert(p1.GetSkillLevel(knightSkills[0]) == 5,
					"130c: Pre-learned skill " + knightSkills[0] + " preserved Lv5 (actual=" + p1.GetSkillLevel(knightSkills[0]) + ")");
			}
			Assert(p1.HasSkill(fireGoddess), "130c: p1 learned Fire goddess skill " + fireGoddess);
			bool saw53 = pkts.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 5 && b[5] == 3; });
			Assert(saw53, "130d: AC79 sub=1 emitted AC 5,3 skill sync packet");

			// 3. Verify PerformReborn grants job + goddess skills for each of the 6 reborn jobs
			for (int i = 0; i < allJobs.Length; i++)
			{
				Player tp = CreateTestPlayer(99000u + (uint)i, "T130Job" + i, c.ItemDat);
				tp.Element = allElems[i % allElems.Length];
				Assert(tp.PerformReborn(allJobs[i]), "130e: PerformReborn succeeded for " + allJobs[i]);
				ushort[] expectedJobSkills = SkillDatLoader.GetRebornJobSkills(allJobs[i]);
				for (int j = 0; j < expectedJobSkills.Length; j++)
				{
					Assert(tp.HasSkill(expectedJobSkills[j]),
						"130e: PerformReborn granted skill " + expectedJobSkills[j] + " for " + allJobs[i]);
				}
				ushort expectedGoddess = SkillDatLoader.GetGoddessSkill(tp.Element);
				Assert(tp.HasSkill(expectedGoddess),
					"130e: PerformReborn granted goddess skill " + expectedGoddess + " for elem " + tp.Element);
			}
		}
		finally
		{
			p1.Reborn = prevReborn;
			p1.Job = prevJob;
			p1.Element = prevElem;
			p1.SkillPoints = prevSp;
			p1.TotalExp = prevTotalExp;
			BattleManager.ForceClear(cid1);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T131_Battle_C05_BossStatusImmunity(Phase4Ctx c)
	{
		Player p1 = c.P1; uint cid1 = c.Cid1;
		Console.WriteLine("[Test 131] C-05 BOSS Hard-CC Status Immunity vs Normal Mob Susceptibility");

		try
		{
			BattleManager.ForceClear(cid1);

			Game.Battle.MobFighter bossByHp = new Game.Battle.MobFighter(17901, "HighHpGuardian", 80, 15000, 500, 100, 100, 100, 50, 50, 1);
			Game.Battle.MobFighter bossByName = new Game.Battle.MobFighter(17902, "雅典娜神像", 60, 800, 300, 80, 80, 80, 50, 50, 2);
			Game.Battle.MobFighter normalMob = new Game.Battle.MobFighter(17903, "ForestSlime", 20, 500, 100, 20, 20, 20, 10, 20, 1);

			Assert(BattleManager.IsBossMob(bossByHp), "131a: MaxHP >= 10000 detected as BOSS");
			Assert(BattleManager.IsBossMob(bossByName), "131a: Boss keyword name detected as BOSS");
			Assert(!BattleManager.IsBossMob(normalMob), "131a: Normal mob is NOT BOSS");

			BattleStatusType[] hardCc = new BattleStatusType[]
			{
				BattleStatusType.Freeze,
				BattleStatusType.Stone,
				BattleStatusType.Paralyze,
				BattleStatusType.Sleep,
				BattleStatusType.Confuse
			};

			for (int i = 0; i < hardCc.Length; i++)
			{
				SkillInfo ccSkill = new SkillInfo();
				ccSkill.SkillID = (ushort)(64800 + i);
				ccSkill.StatusType = hardCc[i];
				ccSkill.StatusChance = 100;
				ccSkill.StatusTurns = 2;
				ccSkill.EffectType = 3;
				ccSkill.TargetCount = 1;

				int bossChanceHp = BattleManager.CalcStatusSuccessChance(ccSkill, 200, 10, RebornJob.Seer, bossByHp);
				int bossChanceName = BattleManager.CalcStatusSuccessChance(ccSkill, 200, 10, RebornJob.Seer, bossByName);
				int normalChance = BattleManager.CalcStatusSuccessChance(ccSkill, 200, 10, RebornJob.Seer, normalMob);

				Assert(bossChanceHp >= 10 && bossChanceHp <= 65 && bossChanceHp < normalChance,
					"131b: BOSS (HP>=10000) resists " + hardCc[i] + " (boss=" + bossChanceHp + ", normal=" + normalChance + ")");
				Assert(bossChanceName >= 10 && bossChanceName <= 65 && bossChanceName < normalChance,
					"131b: BOSS (name) resists " + hardCc[i] + " (boss=" + bossChanceName + ", normal=" + normalChance + ")");
				Assert(normalChance > 0, "131c: Normal mob still susceptible to " + hardCc[i] + " (chance=" + normalChance + ")");
			}

			// Live battle status application path verification
			FieldInfo sessField = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo execPureStatusMi = typeof(BattleManager).GetMethod("ExecutePureStatusSkillOnMobs", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo getMobStatusMi = typeof(BattleManager).GetMethod("GetMobStatus", BindingFlags.NonPublic | BindingFlags.Static);
			Assert(sessField != null && execPureStatusMi != null && getMobStatusMi != null, "131d: Resolved BattleManager reflection members");

			NpcInfo bossNpc = new NpcInfo();
			bossNpc.NpcID = 17901;
			bossNpc.Name = "BOSS_Golem";
			bossNpc.Level = 80;
			bossNpc.HP = 15000;
			bossNpc.SP = 500;
			bossNpc.STR = 50; bossNpc.CON = 50; bossNpc.INT = 50; bossNpc.WIS = 10; bossNpc.AGI = 10;
			List<NpcInfo> bossList = new List<NpcInfo>();
			bossList.Add(bossNpc);
			Assert(BattleManager.StartWildBattle(p1, bossList, 140), "131d: Started BOSS battle");

			object sessDict = sessField.GetValue(null);
			object[] tArgs = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, tArgs) && tArgs[1] != null, "131d: Retrieved BOSS session");
			object bossSession = tArgs[1];
			List<Game.Battle.MobFighter> bossMobs = (List<Game.Battle.MobFighter>)bossSession.GetType().GetField("Mobs").GetValue(bossSession);
			Game.Battle.MobFighter liveBoss = bossMobs[0];

			SkillInfo freezeSkill = new SkillInfo();
			freezeSkill.SkillID = 64810;
			freezeSkill.StatusType = BattleStatusType.Freeze;
			freezeSkill.StatusChance = 100;
			freezeSkill.StatusTurns = 2;
			freezeSkill.EffectType = 3;
			freezeSkill.TargetCount = 1;

			bool bossFrozen = false;
			for (int attempt = 0; attempt < 20 && !bossFrozen; attempt++)
			{
				execPureStatusMi.Invoke(null, new object[] { bossSession, (byte)4, (byte)2, liveBoss.GridX, liveBoss.GridY, freezeSkill.SkillID, freezeSkill, 200, "T131", RebornJob.Seer });
				object bossSt = getMobStatusMi.Invoke(null, new object[] { bossSession, liveBoss });
				bossFrozen = (bool)bossSt.GetType().GetMethod("Has").Invoke(bossSt, new object[] { BattleStatusType.Freeze });
			}
			Assert(bossFrozen, "131e: Live BOSS can be frozen despite BOSS CC resistance");
			BattleManager.ForceClear(cid1);

			NpcInfo normNpc = new NpcInfo();
			normNpc.NpcID = 17903;
			normNpc.Name = "NormalSlime";
			normNpc.Level = 15;
			normNpc.HP = 400;
			normNpc.SP = 50;
			normNpc.STR = 10; normNpc.CON = 10; normNpc.INT = 10; normNpc.WIS = 10; normNpc.AGI = 10;
			List<NpcInfo> normList = new List<NpcInfo>();
			normList.Add(normNpc);
			Assert(BattleManager.StartWildBattle(p1, normList, 140), "131f: Started normal mob battle");

			object[] tArgs2 = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, tArgs2) && tArgs2[1] != null, "131f: Retrieved normal session");
			object normSession = tArgs2[1];
			List<Game.Battle.MobFighter> normMobs = (List<Game.Battle.MobFighter>)normSession.GetType().GetField("Mobs").GetValue(normSession);
			Game.Battle.MobFighter liveNorm = normMobs[0];

			execPureStatusMi.Invoke(null, new object[] { normSession, (byte)4, (byte)2, liveNorm.GridX, liveNorm.GridY, freezeSkill.SkillID, freezeSkill, 200, "T131", RebornJob.Seer });
			object normSt = getMobStatusMi.Invoke(null, new object[] { normSession, liveNorm });
			bool normFrozen = (bool)normSt.GetType().GetMethod("Has").Invoke(normSt, new object[] { BattleStatusType.Freeze });
			Assert(normFrozen, "131f: Live normal mob WAS frozen by 100% Freeze skill");
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T132_Battle_C05_MobAdvancedAiHealAndAoE(Phase4Ctx c)
	{
		Player p1 = c.P1; uint cid1 = c.Cid1;
		Console.WriteLine("[Test 132] C-05 Mob Advanced AI: Heal Low-HP Ally (<40%) & Multi-Target AoE + Valid AC 50,1");

		FieldInfo skillsField = typeof(SkillDatLoader).GetField("_skills", BindingFlags.NonPublic | BindingFlags.Static);
		Dictionary<ushort, SkillInfo> skillDict = (Dictionary<ushort, SkillInfo>)skillsField.GetValue(null);
		const ushort healSkillId = 64901;
		const ushort aoeSkillId = 64902;
		bool hadHeal = skillDict.ContainsKey(healSkillId);
		bool hadAoe = skillDict.ContainsKey(aoeSkillId);
		SkillInfo origHeal = hadHeal ? skillDict[healSkillId] : null;
		SkillInfo origAoe = hadAoe ? skillDict[aoeSkillId] : null;
		byte prevActivePet = p1.ActivePetSlot;

		try
		{
			BattleManager.ForceClear(cid1);

			SkillInfo healSk = new SkillInfo();
			healSk.SkillID = healSkillId;
			healSk.Name = "TestMobHeal";
			healSk.EffectType = 7;
			healSk.Power = 60.0;
			healSk.TargetCount = 1;
			skillDict[healSkillId] = healSk;

			SkillInfo aoeSk = new SkillInfo();
			aoeSk.SkillID = aoeSkillId;
			aoeSk.Name = "TestMobAoE";
			aoeSk.EffectType = 2;
			aoeSk.Power = 40.0;
			aoeSk.TargetCount = 4;
			skillDict[aoeSkillId] = aoeSk;

			FieldInfo sessField = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo execMobMi = typeof(BattleManager).GetMethod("ExecuteMobTurn", BindingFlags.NonPublic | BindingFlags.Static);
			Assert(sessField != null && execMobMi != null, "132a: Resolved BattleManager reflection members");

			// Part A: Mob heals wounded ally (< 40% HP)
			NpcInfo healerNpc = new NpcInfo();
			healerNpc.NpcID = 17911; healerNpc.Name = "HealerMob"; healerNpc.Level = 25;
			healerNpc.HP = 500; healerNpc.SP = 200;
			healerNpc.STR = 20; healerNpc.CON = 20; healerNpc.INT = 60; healerNpc.WIS = 40; healerNpc.AGI = 20;
			healerNpc.SkillIDs = new ushort[] { healSkillId };

			NpcInfo allyNpc = new NpcInfo();
			allyNpc.NpcID = 17912; allyNpc.Name = "WoundedMob"; allyNpc.Level = 25;
			allyNpc.HP = 500; allyNpc.SP = 100;
			allyNpc.STR = 20; allyNpc.CON = 20; allyNpc.INT = 20; allyNpc.WIS = 20; allyNpc.AGI = 20;

			List<NpcInfo> healParty = new List<NpcInfo>();
			healParty.Add(healerNpc);
			healParty.Add(allyNpc);
			Assert(BattleManager.StartWildBattle(p1, healParty, 140), "132b: Started mob-heal battle");

			object sessDict = sessField.GetValue(null);
			object[] tArgs1 = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, tArgs1) && tArgs1[1] != null, "132b: Retrieved heal session");
			object healSession = tArgs1[1];
			List<Game.Battle.MobFighter> healMobs = (List<Game.Battle.MobFighter>)healSession.GetType().GetField("Mobs").GetValue(healSession);
			healMobs[0].SkillIDs = new ushort[] { healSkillId };
			healMobs[1].CurHP = 100; // 20% < 40%

			DrainOutgoingPackets(p1);
			ushort usedHeal = (ushort)execMobMi.Invoke(null, new object[] { healSession, healMobs[0] });
			List<byte[]> healPkts = DrainOutgoingPackets(p1);

			Assert(usedHeal == healSkillId, "132c: Mob AI chose heal skill " + healSkillId + " (actual=" + usedHeal + ")");
			Assert(healMobs[1].CurHP > 100, "132c: Wounded ally mob HP increased from 100 to " + healMobs[1].CurHP);
			bool sawHealAc50 = healPkts.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 50 && b[5] == 1; });
			Assert(sawHealAc50, "132c: Mob AI heal emitted valid AC 50,1 packet");
			BattleManager.ForceClear(cid1);

			// Part B: Mob casts AoE skill hitting both player and active pet
			PetData pet = p1.GetPet(1);
			if (pet == null)
			{
				pet = new PetData();
				pet.NpcID = 14162; pet.Name = "T132Pet"; pet.Level = 20;
				pet.Str = 20; pet.Con = 40; pet.Int = 20; pet.Wis = 20; pet.Agi = 20;
				pet.Amity = 80;
				pet.EnsureArrays();
				Assert(p1.AddPet(pet, false), "132d: Added test pet");
			}
			pet.FullRestore();
			p1.SetActivePet(pet.Slot, false);
			p1.FillHP();

			NpcInfo aoeNpc = new NpcInfo();
			aoeNpc.NpcID = 17913; aoeNpc.Name = "AoEMageMob"; aoeNpc.Level = 30;
			aoeNpc.HP = 600; aoeNpc.SP = 200;
			aoeNpc.STR = 30; aoeNpc.CON = 20; aoeNpc.INT = 80; aoeNpc.WIS = 30; aoeNpc.AGI = 20;
			aoeNpc.SkillIDs = new ushort[] { aoeSkillId };
			List<NpcInfo> aoeList = new List<NpcInfo>();
			aoeList.Add(aoeNpc);
			Assert(BattleManager.StartWildBattle(p1, aoeList, 140), "132d: Started mob-AoE battle");

			object[] tArgs2 = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, tArgs2) && tArgs2[1] != null, "132d: Retrieved AoE session");
			object aoeSession = tArgs2[1];
			List<Game.Battle.MobFighter> aoeMobs = (List<Game.Battle.MobFighter>)aoeSession.GetType().GetField("Mobs").GetValue(aoeSession);
			aoeMobs[0].SkillIDs = new ushort[] { aoeSkillId };

			int pHpBefore = p1.CurHP;
			int petHpBefore = pet.CurHP;
			DrainOutgoingPackets(p1);
			ushort usedAoe = (ushort)execMobMi.Invoke(null, new object[] { aoeSession, aoeMobs[0] });
			List<byte[]> aoePkts = DrainOutgoingPackets(p1);

			Assert(usedAoe == aoeSkillId, "132e: Mob AI chose AoE skill " + aoeSkillId + " (actual=" + usedAoe + ")");
			Assert(p1.CurHP < pHpBefore && pet.CurHP < petHpBefore,
				"132e: Mob AoE damaged both player (" + pHpBefore + "->" + p1.CurHP + ") and pet (" + petHpBefore + "->" + pet.CurHP + ")");
			bool sawAoeAc50 = aoePkts.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 50 && b[5] == 1; });
			Assert(sawAoeAc50, "132e: Mob AI AoE emitted valid AC 50,1 packet");
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			if (hadHeal) skillDict[healSkillId] = origHeal; else skillDict.Remove(healSkillId);
			if (hadAoe) skillDict[aoeSkillId] = origAoe; else skillDict.Remove(aoeSkillId);
			p1.SetActivePet(prevActivePet, false);
			p1.FillHP();
			p1.FillSP();
			DrainOutgoingPackets(p1);
		}
	}

	public static void T133_Battle_C08_ToyPuppetEscapeLeggingsAndCaptureNet(Phase4Ctx c)
	{
		Player p1 = c.P1; uint cid1 = c.Cid1;
		Console.WriteLine("[Test 133] C-08 Equip Passives: 115 Toy Puppet, 116 Escape Leggings & 140 Capture Net");

		FieldInfo itemsField = typeof(ItemDatLoader).GetField("_items", BindingFlags.NonPublic | BindingFlags.Static);
		Dictionary<ushort, ItemPriceInfo> itemDict = (Dictionary<ushort, ItemPriceInfo>)itemsField.GetValue(null);
		const ushort idPuppet = 64915;
		const ushort idLeggings = 64916;
		const ushort idNet = 64940;
		bool hadPuppet = itemDict.ContainsKey(idPuppet);
		bool hadLeggings = itemDict.ContainsKey(idLeggings);
		bool hadNet = itemDict.ContainsKey(idNet);
		ItemPriceInfo origPuppet = hadPuppet ? itemDict[idPuppet] : null;
		ItemPriceInfo origLeggings = hadLeggings ? itemDict[idLeggings] : null;
		ItemPriceInfo origNet = hadNet ? itemDict[idNet] : null;

		ushort prevSlot5Id = p1[5].ItemID;
		byte prevSlot5Dmg = p1[5].Damage;
		ushort prevSlot6Id = p1[6].ItemID;
		byte prevSlot6Dmg = p1[6].Damage;
		byte prevActivePet = p1.ActivePetSlot;

		try
		{
			BattleManager.ForceClear(cid1);

			ItemPriceInfo info115 = new ItemPriceInfo();
			info115.ItemID = idPuppet; info115.Name = "TestToyPuppet"; info115.SpecialStatus = 115;
			itemDict[idPuppet] = info115;

			ItemPriceInfo info116 = new ItemPriceInfo();
			info116.ItemID = idLeggings; info116.Name = "TestEscapeLeggings"; info116.SpecialStatus = 116;
			itemDict[idLeggings] = info116;

			ItemPriceInfo info140 = new ItemPriceInfo();
			info140.ItemID = idNet; info140.Name = "TestCaptureNet"; info140.SpecialStatus = 140;
			itemDict[idNet] = info140;
			EquipmentPassiveHelper.ClearCache();

			// 1. Test 116 Escape Leggings
			SetTestEquipSlot(p1, 5, 0, 0);
			Assert(EquipmentPassiveHelper.GetFleeChanceBonus(p1) == 0, "133a: No escape leggings -> bonus 0");
			int baseFlee = BattleManager.CalcFleeChance(20, 50, 20, 50, 0);
			SetTestEquipSlot(p1, 5, idLeggings, 0);
			int fleeBonus = EquipmentPassiveHelper.GetFleeChanceBonus(p1);
			int boostedFlee = BattleManager.CalcFleeChance(20, 50, 20, 50, fleeBonus);
			Assert(fleeBonus == 50 && boostedFlee == 100 && boostedFlee > baseFlee,
				"133a: 116 Escape Leggings boosted flee chance " + baseFlee + "% -> " + boostedFlee + "%");

			// 2. Test 140 Capture Net
			SetTestEquipSlot(p1, 6, 0, 0);
			Assert(EquipmentPassiveHelper.GetCaptureChanceBonus(p1) == 0, "133b: No capture net -> bonus 0");
			int baseCap = BattleManager.CalcCaptureChance(20, 20, 100, 100, false, 0);
			SetTestEquipSlot(p1, 6, idNet, 0);
			int capBonus = EquipmentPassiveHelper.GetCaptureChanceBonus(p1);
			int boostedCap = BattleManager.CalcCaptureChance(20, 20, 100, 100, false, capBonus);
			int cappedCap = BattleManager.CalcCaptureChance(30, 10, 1, 100, true, capBonus);
			Assert(capBonus == 25 && boostedCap == baseCap + 25 && cappedCap == 95,
				"133b: 140 Capture Net boosted capture chance " + baseCap + "% -> " + boostedCap + "% (cap=" + cappedCap + "%)");

			// 3. Test 115 Toy Puppet exempts pet death amity penalty
			PetData pet = p1.GetPet(1);
			if (pet == null)
			{
				pet = new PetData();
				pet.NpcID = 14162; pet.Name = "T133Pet"; pet.Level = 20;
				pet.Str = 20; pet.Con = 20; pet.Int = 20; pet.Wis = 20; pet.Agi = 20;
				pet.EnsureArrays();
				Assert(p1.AddPet(pet, false), "133c: Added test pet");
			}
			pet.Amity = 70;
			pet.FullRestore();
			p1.SetActivePet(pet.Slot, false);
			SetTestEquipSlot(p1, 6, idPuppet, 0);
			Assert(EquipmentPassiveHelper.HasDeathProtection(p1), "133c: HasDeathProtection(p1) == true with 115 equipped");

			NpcInfo mob = new NpcInfo();
			mob.NpcID = 17920; mob.Name = "TestMob133"; mob.Level = 15;
			mob.HP = 300; mob.SP = 50;
			mob.STR = 10; mob.CON = 10; mob.INT = 10; mob.WIS = 10; mob.AGI = 10;
			List<NpcInfo> mobs = new List<NpcInfo>();
			mobs.Add(mob);
			Assert(BattleManager.StartWildBattle(p1, mobs, 140), "133c: Started battle for 115 death protection test");

			FieldInfo sessField = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo handleDeathMi = typeof(BattleManager).GetMethod("HandlePetDeathInBattle", BindingFlags.NonPublic | BindingFlags.Static);
			object sessDict = sessField.GetValue(null);
			object[] tArgs = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, tArgs) && tArgs[1] != null, "133c: Retrieved session");
			object session = tArgs[1];
			System.Collections.IList parts = (System.Collections.IList)session.GetType().GetField("Participants").GetValue(session);
			object part0 = parts[0];

			pet.CurHP = 0;
			handleDeathMi.Invoke(null, new object[] { session, part0, true });
			Assert(pet.Amity == 70, "133d: Pet amity preserved at 70 with 115 Toy Puppet (actual=" + pet.Amity + ")");

			// Remove 115 and verify normal pet death DOES deduct amity
			SetTestEquipSlot(p1, 6, 0, 0);
			part0.GetType().GetField("PetDeathProcessed").SetValue(part0, false);
			handleDeathMi.Invoke(null, new object[] { session, part0, true });
			Assert(pet.Amity < 70, "133e: Without 115 Toy Puppet, pet amity decreased from 70 to " + pet.Amity);
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			SetTestEquipSlot(p1, 5, prevSlot5Id, prevSlot5Dmg);
			SetTestEquipSlot(p1, 6, prevSlot6Id, prevSlot6Dmg);
			if (hadPuppet) itemDict[idPuppet] = origPuppet; else itemDict.Remove(idPuppet);
			if (hadLeggings) itemDict[idLeggings] = origLeggings; else itemDict.Remove(idLeggings);
			if (hadNet) itemDict[idNet] = origNet; else itemDict.Remove(idNet);
			EquipmentPassiveHelper.ClearCache();
			p1.SetActivePet(prevActivePet, false);
			p1.FillHP();
			p1.FillSP();
			DrainOutgoingPackets(p1);
		}
	}

	public static void T134_Battle_C08_SmilingMudBodhisattvaExpAndDurability(Phase4Ctx c)
	{
		Player p1 = c.P1; uint cid1 = c.Cid1;
		Console.WriteLine("[Test 134] C-08 Smiling Mud Bodhisattva (127/126): 1.5x EXP & 1 Durability Loss Until Damage==100");

		FieldInfo itemsField = typeof(ItemDatLoader).GetField("_items", BindingFlags.NonPublic | BindingFlags.Static);
		Dictionary<ushort, ItemPriceInfo> itemDict = (Dictionary<ushort, ItemPriceInfo>)itemsField.GetValue(null);
		const ushort idMud = 64927;
		bool hadMud = itemDict.ContainsKey(idMud);
		ItemPriceInfo origMud = hadMud ? itemDict[idMud] : null;

		ushort prevSlot6Id = p1[6].ItemID;
		byte prevSlot6Dmg = p1[6].Damage;
		double prevBoostMult = p1.ExpBoostMultiplier;
		DateTime prevBoostUntil = p1.ExpBoostUntil;
		long prevTotalExp = p1.TotalExp;

		try
		{
			BattleManager.ForceClear(cid1);
			p1.ExpBoostMultiplier = 1.0;
			p1.ExpBoostUntil = DateTime.MinValue;

			ItemPriceInfo info127 = new ItemPriceInfo();
			info127.ItemID = idMud; info127.Name = "TestSmilingMudBodhisattva"; info127.SpecialStatus = 127;
			itemDict[idMud] = info127;
			EquipmentPassiveHelper.ClearCache();

			FieldInfo sessField = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo finishMi = typeof(BattleManager).GetMethod("FinishBattle", BindingFlags.NonPublic | BindingFlags.Static);
			object sessDict = sessField.GetValue(null);

			// 1. Baseline win without 127
			SetTestEquipSlot(p1, 6, 0, 0);
			NpcInfo mob = new NpcInfo();
			mob.NpcID = 17930; mob.Name = "ExpDummy"; mob.Level = 20;
			mob.HP = 200; mob.SP = 50;
			mob.STR = 10; mob.CON = 10; mob.INT = 10; mob.WIS = 10; mob.AGI = 10;
			List<NpcInfo> mobs1 = new List<NpcInfo>(); mobs1.Add(mob);
			Assert(BattleManager.StartWildBattle(p1, mobs1, 140), "134a: Started baseline battle");
			object[] a1 = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, a1) && a1[1] != null, "134a: Retrieved baseline session");
			long expBefore0 = p1.TotalExp;
			finishMi.Invoke(null, new object[] { a1[1], true, false });
			long baseGain = p1.TotalExp - expBefore0;
			Assert(baseGain > 0, "134a: Baseline victory EXP > 0 (" + baseGain + ")");

			// 2. Equip 127 at Damage=98 -> 1.5x EXP & Damage becomes 99
			SetTestEquipSlot(p1, 6, idMud, 98);
			byte wearSlot;
			double mult98 = EquipmentPassiveHelper.GetEquipExpMultiplier(p1, out wearSlot);
			Assert(Math.Abs(mult98 - 1.5) < 1e-6 && wearSlot == 6, "134b: GetEquipExpMultiplier == 1.5 at Damage=98");

			List<NpcInfo> mobs2 = new List<NpcInfo>(); mobs2.Add(mob);
			Assert(BattleManager.StartWildBattle(p1, mobs2, 140), "134b: Started boosted battle 1");
			object[] a2 = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, a2) && a2[1] != null, "134b: Retrieved boosted session 1");
			long expBefore1 = p1.TotalExp;
			finishMi.Invoke(null, new object[] { a2[1], true, false });
			long boostedGain1 = p1.TotalExp - expBefore1;
			long expected15x = (long)Math.Round((double)baseGain * 1.5);
			Assert(boostedGain1 == expected15x && p1[6].Damage == 99,
				"134b: Win 1 gave 1.5x EXP (" + boostedGain1 + "==" + expected15x + ") and Damage 98->99 (actual=" + p1[6].Damage + ")");

			// 3. Win 2 at Damage=99 -> 1.5x EXP & Damage becomes 100
			List<NpcInfo> mobs3 = new List<NpcInfo>(); mobs3.Add(mob);
			Assert(BattleManager.StartWildBattle(p1, mobs3, 140), "134c: Started boosted battle 2");
			object[] a3 = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, a3) && a3[1] != null, "134c: Retrieved boosted session 2");
			long expBefore2 = p1.TotalExp;
			finishMi.Invoke(null, new object[] { a3[1], true, false });
			long boostedGain2 = p1.TotalExp - expBefore2;
			Assert(boostedGain2 == expected15x && p1[6].Damage == 100,
				"134c: Win 2 gave 1.5x EXP (" + boostedGain2 + ") and Damage 99->100 (actual=" + p1[6].Damage + ")");

			// 4. At Damage=100 -> broken, multiplier == 1.0, win 3 gives base EXP only
			double mult100 = EquipmentPassiveHelper.GetEquipExpMultiplier(p1, out wearSlot);
			Assert(Math.Abs(mult100 - 1.0) < 1e-6 && wearSlot == 0, "134d: Broken equip (Damage==100) returns 1.0x");

			List<NpcInfo> mobs4 = new List<NpcInfo>(); mobs4.Add(mob);
			Assert(BattleManager.StartWildBattle(p1, mobs4, 140), "134d: Started post-break battle 3");
			object[] a4 = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, a4) && a4[1] != null, "134d: Retrieved session 3");
			long expBefore3 = p1.TotalExp;
			finishMi.Invoke(null, new object[] { a4[1], true, false });
			long brokenGain = p1.TotalExp - expBefore3;
			Assert(brokenGain == baseGain && p1[6].Damage == 100,
				"134d: Broken equip gave 1.0x base EXP (" + brokenGain + "==" + baseGain + ") and Damage remained 100");
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			SetTestEquipSlot(p1, 6, prevSlot6Id, prevSlot6Dmg);
			p1.ExpBoostMultiplier = prevBoostMult;
			p1.ExpBoostUntil = prevBoostUntil;
			p1.TotalExp = prevTotalExp;
			if (hadMud) itemDict[idMud] = origMud; else itemDict.Remove(idMud);
			EquipmentPassiveHelper.ClearCache();
			p1.FillHP();
			p1.FillSP();
			DrainOutgoingPackets(p1);
		}
	}

	public static void T139_Battle_C04_DebuffAndDispelWall(Phase4Ctx c)
	{
		Console.WriteLine("[Test 139] C-04 Debuff (EffectType=15, 11056) & Dispel Wall (EffectType=16, 12046)");
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		byte prevActivePet = p1.ActivePetSlot;
		ushort prevAgi = p1.Agi;
		ushort prevWis = p1.Wis;
		try
		{
			BattleManager.ForceClear(cid1);
			p1.CurMap = c.Map;
			p1.SetActivePet(0, false);
			p1.SetBaseStat((byte)30, (ushort)200);
			p1.SetBaseStat((byte)33, (ushort)100);
			p1.SetSkill(11056, 1, false);
			p1.SetSkill(12046, 1, false);
			p1.FillHP();
			p1.FillSP();

			SkillInfo slowSk = SkillDatLoader.Get(11056);
			SkillInfo dispelSk = SkillDatLoader.Get(12046);
			Assert(slowSk != null && SkillDatLoader.GetDebuffKind(slowSk) == BattleDebuffKind.Spd,
				"139a: 11056 classified as BattleDebuffKind.Spd");
			Assert(dispelSk != null && SkillDatLoader.IsDispelWallSkill(dispelSk),
				"139a: 12046 classified as IsDispelWallSkill");

			NpcInfo mob = new NpcInfo();
			mob.NpcID = 17939; mob.Name = "DebuffDummy"; mob.Level = 25;
			mob.HP = 5000; mob.SP = 100;
			mob.STR = 20; mob.CON = 20; mob.INT = 10; mob.WIS = 10; mob.AGI = 100;
			List<NpcInfo> mobs = new List<NpcInfo>();
			mobs.Add(mob);
			Assert(BattleManager.StartWildBattle(p1, mobs, 140), "139b: Started battle");

			object sessDict = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
			object[] tArgs = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, tArgs) && tArgs[1] != null, "139b: Retrieved session");
			object sess = tArgs[1];
			Type sessType = sess.GetType();
			List<Game.Battle.MobFighter> mobList = (List<Game.Battle.MobFighter>)sessType.GetField("Mobs").GetValue(sess);
			Game.Battle.MobFighter mob0 = mobList[0];
			MethodInfo getMobStatusMi = typeof(BattleManager).GetMethod("GetMobStatus", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo getTurnSpeedMi = typeof(BattleManager).GetMethod("GetTurnSpeed", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo setMobShieldMi = typeof(BattleManager).GetMethod("SetMobShield", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo hasMobShieldMi = typeof(BattleManager).GetMethod("HasMobShield", BindingFlags.NonPublic | BindingFlags.Static);
			Type pendingTurnType = typeof(BattleManager).GetNestedType("PendingTurn", BindingFlags.NonPublic);
			object mobTurn = Activator.CreateInstance(pendingTurnType);
			pendingTurnType.GetField("ActorIndex").SetValue(mobTurn, 1);

			int spdBefore = (int)getTurnSpeedMi.Invoke(null, new object[] { sess, mobTurn });
			DrainOutgoingPackets(p1);

			// Cast 11056 Slow (EffectType=15) on mob0
			BattleManager.OnPlayerAction(p1, 4, 2, mob0.GridX, mob0.GridY, 11056);
			List<byte[]> slowPkts = DrainOutgoingPackets(p1);
			object mobStatus = getMobStatusMi.Invoke(null, new object[] { sess, mob0 });
			int spdDebuffTurns = (int)mobStatus.GetType().GetField("SpdDebuffTurns").GetValue(mobStatus);
			int spdAfter = (int)getTurnSpeedMi.Invoke(null, new object[] { sess, mobTurn });
			ushort skOut; byte hitOut, atkTypeOut, dmgTypeOut, signOut; uint amtOut; int blkCnt;
			Assert(spdDebuffTurns == 3 && spdAfter < spdBefore && mob0.CurHP == 5000,
				"139c: 11056 applied 3-turn SpdDebuff (" + spdBefore + "->" + spdAfter + ", turns=" + spdDebuffTurns + ", mobHP=" + mob0.CurHP + ")");
			Assert(FindAC50ActionBlock(slowPkts, 4, 2, out skOut, out hitOut, out atkTypeOut, out dmgTypeOut, out amtOut, out signOut, out blkCnt) &&
				skOut == 11056 && hitOut == 1 && atkTypeOut == 4,
				"139c: 11056 emitted valid AC 50,1 (skill=" + skOut + ", atkType=" + atkTypeOut + ")");

			// Verify DecrementAll & ClearAll on BattleStatusState
			mobStatus.GetType().GetMethod("DecrementAll").Invoke(mobStatus, null);
			Assert((int)mobStatus.GetType().GetField("SpdDebuffTurns").GetValue(mobStatus) == 2, "139d: DecrementAll reduced SpdDebuffTurns 3->2");
			mobStatus.GetType().GetMethod("ClearAll").Invoke(mobStatus, null);
			Assert((int)mobStatus.GetType().GetField("SpdDebuffTurns").GetValue(mobStatus) == 0, "139d: ClearAll reset SpdDebuffTurns to 0");

			// Reset round state, apply shield to mob0, and cast 12046 Dispel Wall (EffectType=16)
			object tqObj = sessType.GetField("TurnQueue").GetValue(sess);
			tqObj.GetType().GetMethod("Clear").Invoke(tqObj, null);
			sessType.GetField("WaitingForAnim").SetValue(sess, false);
			sessType.GetField("WaitingForAction").SetValue(sess, true);
			System.Collections.IList parts = (System.Collections.IList)sessType.GetField("Participants").GetValue(sess);
			parts[0].GetType().GetField("PendingPlayerCmd").SetValue(parts[0], null);
			sessType.GetField("PendingPlayerCmd").SetValue(sess, null);
			setMobShieldMi.Invoke(null, new object[] { sess, mob0, 3 });
			Assert((bool)hasMobShieldMi.Invoke(null, new object[] { sess, mob0 }), "139e: Mob shield active before 12046");
			DrainOutgoingPackets(p1);

			BattleManager.OnPlayerAction(p1, 4, 2, mob0.GridX, mob0.GridY, 12046);
			List<byte[]> dispelPkts = DrainOutgoingPackets(p1);
			bool stillShielded = (bool)hasMobShieldMi.Invoke(null, new object[] { sess, mob0 });
			Assert(!stillShielded && mob0.CurHP == 5000,
				"139f: 12046 cleared mob shield without dealing attack damage (shielded=" + stillShielded + ", mobHP=" + mob0.CurHP + ")");
			Assert(FindAC50ActionBlock(dispelPkts, 4, 2, out skOut, out hitOut, out atkTypeOut, out dmgTypeOut, out amtOut, out signOut, out blkCnt) &&
				skOut == 12046 && hitOut == 1 && atkTypeOut == 4,
				"139f: 12046 emitted valid AC 50,1 (skill=" + skOut + ", atkType=" + atkTypeOut + ")");
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			p1.SetBaseStat((byte)30, prevAgi);
			p1.SetBaseStat((byte)33, prevWis);
			p1.SetActivePet(prevActivePet, false);
			p1.FillHP();
			p1.FillSP();
			DrainOutgoingPackets(p1);
		}
	}

	public static void T140_Battle_C09_ComboSpeedWindowAndAttackWithStatus(Phase4Ctx c)
	{
		Console.WriteLine("[Test 140] C-09 Combo Speed Window Cap (<=100) & Attack Skill With Secondary Status");
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		byte prevActivePet = p1.ActivePetSlot;
		ushort prevAgi = p1.Agi;
		ushort prevStr = p1.Str;
		FieldInfo skillsField = typeof(SkillDatLoader).GetField("_skills", BindingFlags.NonPublic | BindingFlags.Static);
		Dictionary<ushort, SkillInfo> skillDict = (Dictionary<ushort, SkillInfo>)skillsField.GetValue(null);
		const ushort synthAtkStatusId = 64940;
		const ushort synthPureCtrlId = 64941;
		bool hadAtkStatus = skillDict.ContainsKey(synthAtkStatusId);
		SkillInfo origAtkStatus = hadAtkStatus ? skillDict[synthAtkStatusId] : null;
		bool hadPureCtrl = skillDict.ContainsKey(synthPureCtrlId);
		SkillInfo origPureCtrl = hadPureCtrl ? skillDict[synthPureCtrlId] : null;
		PetData pet = null;
		ushort prevPetAgi = 0;
		try
		{
			BattleManager.ForceClear(cid1);
			p1.CurMap = c.Map;
			pet = p1.GetPet(1);
			if (pet == null)
			{
				pet = PetHelper.CreateByNpcId(14162);
				p1.AddPet(pet, false);
			}
			prevPetAgi = pet.Agi;
			p1.SetActivePet(pet.Slot, false);
			p1.FillHP(); p1.FillSP();
			pet.CurHP = pet.FullHP; pet.CurSP = pet.FullSP;

			SkillInfo atkWithStatus = new SkillInfo();
			atkWithStatus.SkillID = synthAtkStatusId;
			atkWithStatus.Name = "TestPoisonSlash";
			atkWithStatus.EffectType = 1;
			atkWithStatus.Power = 25.0;
			atkWithStatus.TargetCount = 1;
			atkWithStatus.SpCost = 0;
			atkWithStatus.StatusType = BattleStatusType.Poison;
			atkWithStatus.StatusTurns = 2;
			atkWithStatus.StatusChance = 35;
			skillDict[synthAtkStatusId] = atkWithStatus;

			SkillInfo pureCtrl = new SkillInfo();
			pureCtrl.SkillID = synthPureCtrlId;
			pureCtrl.Name = "TestPureFreeze";
			pureCtrl.EffectType = 3;
			pureCtrl.Power = 0.0;
			pureCtrl.TargetCount = 1;
			pureCtrl.StatusType = BattleStatusType.Freeze;
			skillDict[synthPureCtrlId] = pureCtrl;

			// Part A: Guaranteed combo regardless of SPD gap (even when player SPD - pet SPD > 100)
			p1.SetBaseStat((byte)28, (ushort)20);
			p1.SetBaseStat((byte)30, (ushort)400);
			pet.Agi = 320;
			Assert(p1.FullSpd - pet.FullSpd > 100 && p1.FullSpd - pet.FullSpd < (int)(p1.FullSpd * 0.35),
				"140a: Setup high AGI gap > 100 (pSpd=" + p1.FullSpd + ", petSpd=" + pet.FullSpd + ")");

			NpcInfo mob = new NpcInfo();
			mob.NpcID = 17940; mob.Name = "ComboCapDummy"; mob.Level = 10;
			mob.HP = 8000; mob.SP = 50;
			mob.STR = 5; mob.CON = 5; mob.INT = 5; mob.WIS = 5; mob.AGI = 5;
			List<NpcInfo> mobs1 = new List<NpcInfo>(); mobs1.Add(mob);
			Assert(BattleManager.StartWildBattle(p1, mobs1, 140), "140a: Started high-AGI battle");
			BattleManager.OnPlayerAction(p1, 4, 2, 1, 2, 10001);
			BattleManager.OnPlayerAction(p1, 3, 2, 1, 2, 10001);

			object sessDict = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
			object[] a1 = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, a1) && a1[1] != null, "140a: Retrieved session");
			object tq1 = a1[1].GetType().GetField("TurnQueue").GetValue(a1[1]);
			int qRemHighGap = (int)tq1.GetType().GetProperty("Count").GetValue(tq1, null);
			Assert(qRemHighGap == 1,
				"140b: High-AGI gap > 100 guaranteed combo (remainingQueue=" + qRemHighGap + ", expected=1: mob only)");
			BattleManager.ForceClear(cid1);

			// Part B: Within speed window (diff <= 100), direct-damage skill with secondary status CAN combo
			p1.SetSkill(synthAtkStatusId, 1, false);
			pet.Agi = (ushort)(p1.Agi + 20);
			Assert(Math.Abs(p1.FullSpd - pet.FullSpd) <= 100,
				"140c: Setup combo speed gap <= 100 (pSpd=" + p1.FullSpd + ", petSpd=" + pet.FullSpd + ")");
			List<NpcInfo> mobs2 = new List<NpcInfo>(); mobs2.Add(mob);
			Assert(BattleManager.StartWildBattle(p1, mobs2, 140), "140c: Started attack-with-status combo battle");
			object[] a2 = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, a2) && a2[1] != null, "140c: Retrieved session 2");
			MethodInfo isComboMi = typeof(BattleManager).GetMethod("IsComboEligible", BindingFlags.NonPublic | BindingFlags.Static);
			Type ptType = typeof(BattleManager).GetNestedType("PendingTurn", BindingFlags.NonPublic);
			object ptAtkSt = Activator.CreateInstance(ptType);
			ptType.GetField("ActorIndex").SetValue(ptAtkSt, 0);
			ptType.GetField("ParticipantIndex").SetValue(ptAtkSt, 0);
			ptType.GetField("SkillId").SetValue(ptAtkSt, synthAtkStatusId);
			object ptPure = Activator.CreateInstance(ptType);
			ptType.GetField("ActorIndex").SetValue(ptPure, 0);
			ptType.GetField("ParticipantIndex").SetValue(ptPure, 0);
			ptType.GetField("SkillId").SetValue(ptPure, synthPureCtrlId);
			Assert((bool)isComboMi.Invoke(null, new object[] { a2[1], ptAtkSt }), "140c: Attack skill with secondary status is combo eligible");
			Assert(!(bool)isComboMi.Invoke(null, new object[] { a2[1], ptPure }), "140c: Pure status control skill (EffectType=3) is excluded from combo");

			BattleManager.OnPlayerAction(p1, 4, 2, 1, 2, synthAtkStatusId);
			BattleManager.OnPlayerAction(p1, 3, 2, 1, 2, 10001);
			object tq2 = a2[1].GetType().GetField("TurnQueue").GetValue(a2[1]);
			int qRemCombo = (int)tq2.GetType().GetProperty("Count").GetValue(tq2, null);
			Assert(qRemCombo == 1,
				"140d: Player (damage+secondary status) + Pet dispatched in single combo TurnGroup (remainingQueue=" + qRemCombo + ")");
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			if (hadAtkStatus) skillDict[synthAtkStatusId] = origAtkStatus; else skillDict.Remove(synthAtkStatusId);
			if (hadPureCtrl) skillDict[synthPureCtrlId] = origPureCtrl; else skillDict.Remove(synthPureCtrlId);
			p1.SetBaseStat((byte)28, prevStr);
			p1.SetBaseStat((byte)30, prevAgi);
			if (pet != null) pet.Agi = prevPetAgi;
			p1.SetActivePet(prevActivePet, false);
			p1.FillHP();
			p1.FillSP();
			DrainOutgoingPackets(p1);
		}
	}

	public static void T141_Battle_C10_BattleSpecialItemsCoffeeAndThrows(Phase4Ctx c)
	{
		Console.WriteLine("[Test 141] C-10 Battle Special Items: Black Coffee (10073), Energy Drink (10074) & Generic Bomb Throw");
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		byte prevActivePet = p1.ActivePetSlot;
		ushort prevAgi = p1.Agi;
		FieldInfo itemsField = typeof(ItemDatLoader).GetField("_items", BindingFlags.NonPublic | BindingFlags.Static);
		Dictionary<ushort, ItemPriceInfo> itemDict = (Dictionary<ushort, ItemPriceInfo>)itemsField.GetValue(null);
		const ushort bombId = 64930;
		bool hadBomb = itemDict.ContainsKey(bombId);
		ItemPriceInfo origBomb = hadBomb ? itemDict[bombId] : null;
		PetData pet = null;
		try
		{
			BattleManager.ForceClear(cid1);
			p1.CurMap = c.Map;
			pet = p1.GetPet(1);
			if (pet == null)
			{
				pet = PetHelper.CreateByNpcId(14162);
				p1.AddPet(pet, false);
			}
			p1.SetActivePet(pet.Slot, false);
			p1.FillHP(); p1.FillSP();
			p1.SetBaseStat((byte)30, (ushort)120);
			pet.CurHP = pet.FullHP;
			pet.CurSP = Math.Max(0, pet.FullSP - 150);

			ItemPriceInfo bombInfo = new ItemPriceInfo();
			bombInfo.ItemID = bombId;
			bombInfo.Name = "測試炸彈";
			bombInfo.Type = 24;
			bombInfo.WearAt = 8;
			itemDict[bombId] = bombInfo;

			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.Inv.AddItem((ushort)10073, 1); // 黑咖啡
			p1.Inv.AddItem((ushort)10074, 1); // 活力飲料
			p1.Inv.AddItem(bombId, 1);        // 通用投擲炸彈

			NpcInfo mob = new NpcInfo();
			mob.NpcID = 17941; mob.Name = "ItemDummy"; mob.Level = 10;
			mob.HP = 250; mob.SP = 30;
			mob.STR = 5; mob.CON = 5; mob.INT = 5; mob.WIS = 5; mob.AGI = 5;
			List<NpcInfo> mobs = new List<NpcInfo>(); mobs.Add(mob);
			Assert(BattleManager.StartWildBattle(p1, mobs, 140), "141a: Started battle");

			object sessDict = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
			object[] tArgs = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, tArgs) && tArgs[1] != null, "141a: Retrieved session");
			object sess = tArgs[1];
			Type sessType = sess.GetType();
			System.Collections.IList parts = (System.Collections.IList)sessType.GetField("Participants").GetValue(sess);
			object part0 = parts[0];
			object petStatus = part0.GetType().GetField("PetStatus").GetValue(part0);
			List<Game.Battle.MobFighter> mobList = (List<Game.Battle.MobFighter>)sessType.GetField("Mobs").GetValue(sess);
			Game.Battle.MobFighter mob0 = mobList[0];
			MethodInfo execItemMi = typeof(BattleManager).GetMethod("ExecuteParticipantItemTurn", BindingFlags.NonPublic | BindingFlags.Static);
			Type ptType = typeof(BattleManager).GetNestedType("PendingTurn", BindingFlags.NonPublic);

			// 141b. Black Coffee (10073) on sleeping pet -> cures Sleep + restores SP + consumes 1 + AC 50,1
			petStatus.GetType().GetMethod("Apply").Invoke(petStatus, new object[] { BattleStatusType.Sleep, 2 });
			int petSpBefore = pet.CurSP;
			DrainOutgoingPackets(p1);
			object coffeeTurn = Activator.CreateInstance(ptType);
			ptType.GetField("ActorIndex").SetValue(coffeeTurn, 0);
			ptType.GetField("ParticipantIndex").SetValue(coffeeTurn, 0);
			ptType.GetField("IsItemUse").SetValue(coffeeTurn, true);
			ptType.GetField("ItemId").SetValue(coffeeTurn, (ushort)10073);
			ptType.GetField("InvSlot").SetValue(coffeeTurn, FindSlot(p1, 10073));
			ptType.GetField("DstX").SetValue(coffeeTurn, (byte)3);
			ptType.GetField("DstY").SetValue(coffeeTurn, (byte)2);
			execItemMi.Invoke(null, new object[] { sess, part0, coffeeTurn });
			List<byte[]> coffeePkts = DrainOutgoingPackets(p1);
			bool petStillSleep = (bool)petStatus.GetType().GetMethod("Has").Invoke(petStatus, new object[] { BattleStatusType.Sleep });
			ushort skOut; byte hitOut, atkTypeOut, dmgTypeOut, signOut; uint amtOut; int blkCnt;
			Assert(!petStillSleep && pet.CurSP > petSpBefore && CountItem(p1, 10073) == 0,
				"141b: 10073 cured Sleep and restored SP (" + petSpBefore + "->" + pet.CurSP + ", rem=" + CountItem(p1, 10073) + ")");
			Assert(FindAC50ActionBlock(coffeePkts, 4, 2, out skOut, out hitOut, out atkTypeOut, out dmgTypeOut, out amtOut, out signOut, out blkCnt) &&
				skOut == 10024 && hitOut == 1 && atkTypeOut == 4,
				"141b: 10073 emitted valid AC 50,1 (skill=" + skOut + ", atkType=" + atkTypeOut + ")");

			// 141c. Energy Drink (10074) on self -> restores HP & SP + consumes 1 + AC 50,1
			p1.CurHP = Math.Max(1, p1.FullHP - 200);
			p1.CurSP = Math.Max(0, p1.FullSP - 150);
			int pHpBefore = p1.CurHP;
			int pSpBefore = p1.CurSP;
			DrainOutgoingPackets(p1);
			object drinkTurn = Activator.CreateInstance(ptType);
			ptType.GetField("ActorIndex").SetValue(drinkTurn, 0);
			ptType.GetField("ParticipantIndex").SetValue(drinkTurn, 0);
			ptType.GetField("IsItemUse").SetValue(drinkTurn, true);
			ptType.GetField("ItemId").SetValue(drinkTurn, (ushort)10074);
			ptType.GetField("InvSlot").SetValue(drinkTurn, FindSlot(p1, 10074));
			ptType.GetField("DstX").SetValue(drinkTurn, (byte)4);
			ptType.GetField("DstY").SetValue(drinkTurn, (byte)2);
			execItemMi.Invoke(null, new object[] { sess, part0, drinkTurn });
			List<byte[]> drinkPkts = DrainOutgoingPackets(p1);
			Assert(p1.CurHP > pHpBefore && p1.CurSP > pSpBefore && CountItem(p1, 10074) == 0,
				"141c: 10074 restored HP (" + pHpBefore + "->" + p1.CurHP + ") & SP (" + pSpBefore + "->" + p1.CurSP + "), rem=" + CountItem(p1, 10074));
			Assert(FindAC50ActionBlock(drinkPkts, 4, 2, out skOut, out hitOut, out atkTypeOut, out dmgTypeOut, out amtOut, out signOut, out blkCnt) &&
				skOut == 10024 && hitOut == 1 && atkTypeOut == 4,
				"141c: 10074 emitted valid AC 50,1");

			// 141d. Generic throwable bomb kills last mob (250 HP) -> consumes 1, emits AC 50,1, sets PendingEnd & PendingWin
			DrainOutgoingPackets(p1);
			object bombTurn = Activator.CreateInstance(ptType);
			ptType.GetField("ActorIndex").SetValue(bombTurn, 0);
			ptType.GetField("ParticipantIndex").SetValue(bombTurn, 0);
			ptType.GetField("IsItemUse").SetValue(bombTurn, true);
			ptType.GetField("ItemId").SetValue(bombTurn, bombId);
			ptType.GetField("InvSlot").SetValue(bombTurn, FindSlot(p1, bombId));
			ptType.GetField("DstX").SetValue(bombTurn, mob0.GridX);
			ptType.GetField("DstY").SetValue(bombTurn, mob0.GridY);
			execItemMi.Invoke(null, new object[] { sess, part0, bombTurn });
			List<byte[]> bombPkts = DrainOutgoingPackets(p1);
			bool pendingEnd = (bool)sessType.GetField("PendingEnd").GetValue(sess);
			bool pendingWin = (bool)sessType.GetField("PendingWin").GetValue(sess);
			Assert(mob0.CurHP == 0 && CountItem(p1, bombId) == 0 && pendingEnd && pendingWin,
				"141d: Bomb killed last mob, consumed 1, triggered victory pending (mobHP=" + mob0.CurHP + ", win=" + pendingWin + ")");
			Assert(FindAC50ActionBlock(bombPkts, 4, 2, out skOut, out hitOut, out atkTypeOut, out dmgTypeOut, out amtOut, out signOut, out blkCnt) &&
				skOut == 10024 && hitOut == 1 && atkTypeOut == 0 && dmgTypeOut == 25 && amtOut == 250 && signOut == 1,
				"141d: Bomb emitted valid AC 50,1 (dmg=" + amtOut + ")");
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			if (hadBomb) itemDict[bombId] = origBomb; else itemDict.Remove(bombId);
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.SetBaseStat((byte)30, prevAgi);
			p1.SetActivePet(prevActivePet, false);
			p1.FillHP();
			p1.FillSP();
			DrainOutgoingPackets(p1);
		}
	}

	public static void T142_Battle_C11_TargetedCureVsFullCleanse(Phase4Ctx c)
	{
		Console.WriteLine("[Test 142] C-11 Targeted Cure (15100 Antidote) vs Full Cleanse (11043)");
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		byte prevActivePet = p1.ActivePetSlot;
		PetData pet = null;
		try
		{
			BattleManager.ForceClear(cid1);
			p1.CurMap = c.Map;
			pet = p1.GetPet(1);
			if (pet == null)
			{
				pet = PetHelper.CreateByNpcId(14162);
				p1.AddPet(pet, false);
			}
			p1.SetActivePet(pet.Slot, false);
			p1.FillHP(); p1.FillSP();
			pet.CurHP = pet.FullHP;

			SkillInfo skAntidote = SkillDatLoader.Get(15100);
			SkillInfo skThaw = SkillDatLoader.Get(12048);
			SkillInfo skAwaken = SkillDatLoader.Get(12043);
			SkillInfo skCleanse = SkillDatLoader.Get(11043);
			Assert(SkillDatLoader.GetCureTargetStatus(skAntidote) == BattleStatusType.Poison, "142a: 15100 targets Poison");
			Assert(SkillDatLoader.GetCureTargetStatus(skThaw) == BattleStatusType.Freeze, "142a: 12048 targets Freeze");
			Assert(SkillDatLoader.GetCureTargetStatus(skAwaken) == BattleStatusType.Sleep, "142a: 12043 targets Sleep");
			Assert(SkillDatLoader.GetCureTargetStatus(skCleanse) == BattleStatusType.None, "142a: 11043 is full cleanse (None)");

			NpcInfo mob = new NpcInfo();
			mob.NpcID = 17942; mob.Name = "CureDummy"; mob.Level = 10;
			mob.HP = 2000; mob.SP = 30;
			mob.STR = 5; mob.CON = 5; mob.INT = 5; mob.WIS = 5; mob.AGI = 5;
			List<NpcInfo> mobs = new List<NpcInfo>(); mobs.Add(mob);
			Assert(BattleManager.StartWildBattle(p1, mobs, 140), "142b: Started battle");

			object sessDict = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
			object[] tArgs = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, tArgs) && tArgs[1] != null, "142b: Retrieved session");
			object sess = tArgs[1];
			System.Collections.IList parts = (System.Collections.IList)sess.GetType().GetField("Participants").GetValue(sess);
			object part0 = parts[0];
			object petStatus = part0.GetType().GetField("PetStatus").GetValue(part0);
			MethodInfo applyMi = petStatus.GetType().GetMethod("Apply");
			MethodInfo hasMi = petStatus.GetType().GetMethod("Has");
			MethodInfo execCureMi = typeof(BattleManager).GetMethod("ExecuteAllyCureSkill", BindingFlags.NonPublic | BindingFlags.Static);

			// Apply both Poison and Freeze to pet
			applyMi.Invoke(petStatus, new object[] { BattleStatusType.Poison, 3 });
			applyMi.Invoke(petStatus, new object[] { BattleStatusType.Freeze, 3 });

			// 142c. Cast 15100 Antidote -> removes ONLY Poison, preserves Freeze
			DrainOutgoingPackets(p1);
			execCureMi.Invoke(null, new object[] { sess, part0, false, (byte)3, (byte)2, (ushort)15100, skAntidote, "Test142" });
			List<byte[]> antiPkts = DrainOutgoingPackets(p1);
			bool hasPoisonAfter = (bool)hasMi.Invoke(petStatus, new object[] { BattleStatusType.Poison });
			bool hasFreezeAfter = (bool)hasMi.Invoke(petStatus, new object[] { BattleStatusType.Freeze });
			ushort skOut; byte hitOut, atkTypeOut, dmgTypeOut, signOut; uint amtOut; int blkCnt;
			Assert(!hasPoisonAfter && hasFreezeAfter,
				"142c: 15100 cured Poison without clearing Freeze (poison=" + hasPoisonAfter + ", freeze=" + hasFreezeAfter + ")");
			Assert(FindAC50ActionBlock(antiPkts, 4, 2, out skOut, out hitOut, out atkTypeOut, out dmgTypeOut, out amtOut, out signOut, out blkCnt) &&
				skOut == 15100 && hitOut == 1 && atkTypeOut == 4,
				"142c: 15100 emitted valid AC 50,1");

			// 142d. Cast 15100 again when target has NO Poison -> still emits valid AC 50,1 cleanly
			DrainOutgoingPackets(p1);
			execCureMi.Invoke(null, new object[] { sess, part0, false, (byte)3, (byte)2, (ushort)15100, skAntidote, "Test142Noop" });
			List<byte[]> noopPkts = DrainOutgoingPackets(p1);
			Assert((bool)hasMi.Invoke(petStatus, new object[] { BattleStatusType.Freeze }), "142d: Freeze still intact on mismatched cure");
			Assert(FindAC50ActionBlock(noopPkts, 4, 2, out skOut, out hitOut, out atkTypeOut, out dmgTypeOut, out amtOut, out signOut, out blkCnt) &&
				skOut == 15100 && hitOut == 1 && atkTypeOut == 4,
				"142d: Mismatched cure still emitted valid AC 50,1");

			// 142e. Cast 11043 Full Cleanse -> clears Freeze (and any remaining statuses)
			applyMi.Invoke(petStatus, new object[] { BattleStatusType.Sleep, 2 });
			DrainOutgoingPackets(p1);
			execCureMi.Invoke(null, new object[] { sess, part0, false, (byte)3, (byte)2, (ushort)11043, skCleanse, "Test142Full" });
			List<byte[]> fullPkts = DrainOutgoingPackets(p1);
			bool hasAnyAfter = (bool)petStatus.GetType().GetMethod("HasAny").Invoke(petStatus, null);
			Assert(!hasAnyAfter, "142e: 11043 cleared all negative statuses");
			Assert(FindAC50ActionBlock(fullPkts, 4, 2, out skOut, out hitOut, out atkTypeOut, out dmgTypeOut, out amtOut, out signOut, out blkCnt) &&
				skOut == 11043 && hitOut == 1 && atkTypeOut == 4,
				"142e: 11043 emitted valid AC 50,1");
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			p1.SetActivePet(prevActivePet, false);
			p1.FillHP();
			p1.FillSP();
			DrainOutgoingPackets(p1);
		}
	}

	public static void T143_Battle_C12_HotFireBuffHigherMultiplier(Phase4Ctx c)
	{
		Console.WriteLine("[Test 143] C-12 Official Fire Buffs: 15189 Hot Fire (3.0x) vs 15171 Fire Condense (2.0x) vs 11072 General ATK Buff (1.3x)");
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		byte prevActivePet = p1.ActivePetSlot;
		ushort prevStr = p1.Str;
		try
		{
			BattleManager.ForceClear(cid1);
			p1.CurMap = c.Map;
			p1.SetActivePet(0, false);
			p1.unWear(3);
			p1.FillHP(); p1.FillSP();
			p1.SetBaseStat((byte)28, (ushort)120);

			SkillInfo skHotFire = SkillDatLoader.Get(15189);
			SkillInfo skCondense = SkillDatLoader.Get(15171);
			SkillInfo skAtkBuff = SkillDatLoader.Get(11072);
			Assert(skHotFire != null && SkillDatLoader.IsHotFireBuffSkill(skHotFire), "143a: 15189 identified as HotFireBuffSkill");
			Assert(skCondense != null && !SkillDatLoader.IsHotFireBuffSkill(skCondense) && SkillDatLoader.IsFireCondenseBuffSkill(skCondense),
				"143a: 15171 identified as FireCondenseBuffSkill");
			Assert(skAtkBuff != null && !SkillDatLoader.IsHotFireBuffSkill(skAtkBuff) && !SkillDatLoader.IsFireCondenseBuffSkill(skAtkBuff),
				"143a: 11072 is general ATK buff (neither HotFire nor FireCondense)");

			NpcInfo mob = new NpcInfo();
			mob.NpcID = 17943; mob.Name = "HotFireDummy"; mob.Level = 10;
			mob.HP = 50000; mob.SP = 30;
			mob.STR = 5; mob.CON = 10; mob.INT = 5; mob.WIS = 5; mob.AGI = 5;
			List<NpcInfo> mobs = new List<NpcInfo>(); mobs.Add(mob);
			Assert(BattleManager.StartWildBattle(p1, mobs, 140), "143b: Started battle");

			object sessDict = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
			object[] tArgs = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, tArgs) && tArgs[1] != null, "143b: Retrieved session");
			object sess = tArgs[1];
			System.Collections.IList parts = (System.Collections.IList)sess.GetType().GetField("Participants").GetValue(sess);
			object part0 = parts[0];
			MethodInfo execBuffMi = typeof(BattleManager).GetMethod("ExecuteAllyBuffSkill", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo getMultMi = typeof(BattleManager).GetMethod("GetParticipantAtkBuffMultiplier", BindingFlags.NonPublic | BindingFlags.Static);

			// 143c. General ATK Buff (11072) -> 1.30x
			execBuffMi.Invoke(null, new object[] { sess, part0, false, (byte)4, (byte)2, (ushort)11072, skAtkBuff, "Test143Gen" });
			double genMult = (double)getMultMi.Invoke(null, new object[] { part0, false, null });
			Assert(Math.Abs(genMult - 1.30) < 1e-6, "143c: 11072 general ATK buff multiplier == 1.30 (actual=" + genMult + ")");

			long sumGen = 0;
			for (int i = 0; i < 20; i++)
			{
				sumGen += BattleManager.CalcSkillDamage(p1.FullAtk, 40, Affinity.Normal, Affinity.Normal, false, genMult, false);
			}

			// 143d. Fire Condense (15171) -> 2.00x (3 turns)
			execBuffMi.Invoke(null, new object[] { sess, part0, false, (byte)4, (byte)2, (ushort)15171, skCondense, "Test143Condense" });
			int condenseTurns = (int)part0.GetType().GetField("FireCondenseBuffTurns").GetValue(part0);
			double condenseMult = (double)getMultMi.Invoke(null, new object[] { part0, false, null });
			Assert(condenseTurns == 3 && Math.Abs(condenseMult - 2.00) < 1e-6,
				"143d: 15171 FireCondenseBuffTurns==3 and multiplier==2.00 (turns=" + condenseTurns + ", mult=" + condenseMult + ")");

			// 143e. Hot Fire Buff (15189) -> 3.00x (3 turns, overrides 15171 without stacking)
			execBuffMi.Invoke(null, new object[] { sess, part0, false, (byte)4, (byte)2, (ushort)15189, skHotFire, "Test143Fire" });
			int hotFireTurns = (int)part0.GetType().GetField("HotFireBuffTurns").GetValue(part0);
			double hotFireMult = (double)getMultMi.Invoke(null, new object[] { part0, false, null });
			Assert(hotFireTurns == 3 && Math.Abs(hotFireMult - 3.00) < 1e-6,
				"143e: 15189 HotFireBuffTurns==3 and multiplier==3.00 (turns=" + hotFireTurns + ", mult=" + hotFireMult + ")");

			long sumHotFire = 0;
			for (int i = 0; i < 20; i++)
			{
				sumHotFire += BattleManager.CalcSkillDamage(p1.FullAtk, 40, Affinity.Normal, Affinity.Normal, false, hotFireMult, false);
			}
			Assert(sumHotFire > (long)(sumGen * 2.0),
				"143f: Hot Fire damage (" + sumHotFire + ") significantly exceeds general ATK buff (" + sumGen + ")");
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			p1.SetBaseStat((byte)28, prevStr);
			p1.SetActivePet(prevActivePet, false);
			p1.FillHP();
			p1.FillSP();
			DrainOutgoingPackets(p1);
		}
	}

	public static void T166_Battle_C07_GuardInvisibleLifestealAndCounter(Phase4Ctx c)
	{
		Console.WriteLine("[Test 166] C-07 Guard (60031), InvisibleTurns, Lifesteal & Counterattack");
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		byte prevActivePet = p1.ActivePetSlot;
		ushort prevStr = p1.Str;
		ushort prevCon = p1.Con;
		ushort prevAgi = p1.Agi;
		ushort prevEq3 = p1[(byte)3].ItemID;
		byte prevEq3Dmg = p1[(byte)3].Damage;
		ushort prevEq6 = p1[(byte)6].ItemID;
		byte prevEq6Dmg = p1[(byte)6].Damage;

		FieldInfo itemsField = typeof(ItemDatLoader).GetField("_items", BindingFlags.NonPublic | BindingFlags.Static);
		Dictionary<ushort, ItemPriceInfo> itemDict = (Dictionary<ushort, ItemPriceInfo>)itemsField.GetValue(null);
		const ushort counterRingId = 65401;
		const ushort lifestealSwordId = 65402;
		const ushort uncounterBowId = 65403;
		ItemPriceInfo orig1 = null, orig2 = null, orig3 = null;
		bool had1 = itemDict.TryGetValue(counterRingId, out orig1);
		bool had2 = itemDict.TryGetValue(lifestealSwordId, out orig2);
		bool had3 = itemDict.TryGetValue(uncounterBowId, out orig3);
		PetData pet = null;
		try
		{
			BattleManager.ForceClear(cid1);
			p1.CurMap = c.Map;
			p1.SetBaseStat((byte)28, (ushort)120);
			p1.SetBaseStat((byte)29, (ushort)80);
			p1.SetBaseStat((byte)30, (ushort)60);

			pet = p1.GetPet(1);
			if (pet == null)
			{
				pet = PetHelper.CreateByNpcId(14162);
				p1.AddPet(pet, false);
			}
			p1.SetActivePet(pet.Slot, false);
			p1.FillHP();
			p1.FillSP();
			pet.CurHP = pet.FullHP;
			pet.CurSP = pet.FullSP;

			ItemPriceInfo counterRing = new ItemPriceInfo();
			counterRing.ItemID = counterRingId;
			counterRing.Name = "反擊測試戒";
			counterRing.Description = "100%反擊敵人近戰攻擊";
			counterRing.Type = 16;
			itemDict[counterRingId] = counterRing;

			ItemPriceInfo lsSword = new ItemPriceInfo();
			lsSword.ItemID = lifestealSwordId;
			lsSword.Name = "吸血測試劍";
			lsSword.Description = "攻擊時30%吸血回復自身";
			lsSword.Type = 2;
			itemDict[lifestealSwordId] = lsSword;

			ItemPriceInfo bowItem = new ItemPriceInfo();
			bowItem.ItemID = uncounterBowId;
			bowItem.Name = "長弓測試";
			bowItem.Description = "遠程攻擊不被反擊";
			bowItem.Type = 4;
			itemDict[uncounterBowId] = bowItem;
			EquipmentPassiveHelper.ClearCache();

			NpcInfo mobInfo = new NpcInfo();
			mobInfo.NpcID = 17966;
			mobInfo.Name = "C07Dummy";
			mobInfo.Level = 30;
			mobInfo.HP = 50000;
			mobInfo.SP = 100;
			mobInfo.STR = 120;
			mobInfo.CON = 30;
			mobInfo.INT = 10;
			mobInfo.WIS = 10;
			mobInfo.AGI = 10;
			List<NpcInfo> mobs = new List<NpcInfo>();
			mobs.Add(mobInfo);
			Assert(BattleManager.StartWildBattle(p1, mobs, 140), "166a: Started battle");

			object sessDict = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
			object[] tArgs = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, tArgs) && tArgs[1] != null, "166a: Retrieved session");
			object sess = tArgs[1];
			Type sessType = sess.GetType();
			System.Collections.IList parts = (System.Collections.IList)sessType.GetField("Participants").GetValue(sess);
			object part0 = parts[0];
			Type partType = part0.GetType();
			object playerStatus = partType.GetField("PlayerStatus").GetValue(part0);
			object petStatus = partType.GetField("PetStatus").GetValue(part0);
			List<Game.Battle.MobFighter> mobList = (List<Game.Battle.MobFighter>)sessType.GetField("Mobs").GetValue(sess);
			Game.Battle.MobFighter mob0 = mobList[0];

			MethodInfo execMobMi = typeof(BattleManager).GetMethod("ExecuteMobTurn", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo execPlayerSkillMi = typeof(BattleManager).GetMethod("ExecuteParticipantSkillTurn", BindingFlags.NonPublic | BindingFlags.Static);
			Type ptType = typeof(BattleManager).GetNestedType("PendingTurn", BindingFlags.NonPublic);

			// 166b. Guard (60031): pet guards player (4,2); make pet invisible so mob deterministically targets player -> pet intercepts for 70% dmg
			Assert(BattleManager.IsBuiltInBattleSkill(60031), "166b: 60031 is built-in battle skill");
			petStatus.GetType().GetMethod("ApplyInvisible").Invoke(petStatus, new object[] { 2 });
			partType.GetField("PetGuarding").SetValue(part0, true);
			partType.GetField("PetGuardTargetGridX").SetValue(part0, (byte)4);
			partType.GetField("PetGuardTargetGridY").SetValue(part0, (byte)2);
			int p1HpBeforeGuard = p1.CurHP;
			int petHpBeforeGuard = pet.CurHP;
			DrainOutgoingPackets(p1);
			execMobMi.Invoke(null, new object[] { sess, mob0 });
			List<byte[]> guardPkts = DrainOutgoingPackets(p1);
			ushort skOut; byte hitOut, atkTypeOut, dmgTypeOut, signOut; uint amtOut; int blkCnt;
			Assert(p1.CurHP == p1HpBeforeGuard && pet.CurHP < petHpBeforeGuard,
				"166b: Guard protected player (p1HP=" + p1.CurHP + "/" + p1HpBeforeGuard + ") and pet absorbed 70% dmg (petHP=" + pet.CurHP + "/" + petHpBeforeGuard + ")");
			Assert(FindAC50ActionBlock(guardPkts, 3, 2, out skOut, out hitOut, out atkTypeOut, out dmgTypeOut, out amtOut, out signOut, out blkCnt) &&
				skOut == 60031 && atkTypeOut == 2,
				"166b: Guard emitted AC 50,1 with skill=60031 atkType=2");
			partType.GetField("PetGuarding").SetValue(part0, false);
			petStatus.GetType().GetMethod("ClearInvisible").Invoke(petStatus, null);

			// 166c. Invisible: player invisible while pet visible -> mob single-target never hits player; active attack breaks invisibility
			playerStatus.GetType().GetMethod("ApplyInvisible").Invoke(playerStatus, new object[] { 3 });
			int p1HpBeforeInvis = p1.CurHP;
			for (int i = 0; i < 6; i++)
			{
				pet.CurHP = pet.FullHP;
				execMobMi.Invoke(null, new object[] { sess, mob0 });
			}
			Assert(p1.CurHP == p1HpBeforeInvis, "166c: Invisible player was never selected by mob single-target AI");
			int invisBeforeAtk = (int)playerStatus.GetType().GetField("InvisibleTurns").GetValue(playerStatus);
			Assert(invisBeforeAtk == 3, "166c: InvisibleTurns remained 3 before attacking");

			// 166d. Lifesteal + breaking invisibility on active attack
			SetTestEquipSlot(p1, 3, lifestealSwordId, 0);
			p1.CurHP = Math.Max(1, p1.FullHP - 300);
			int p1HpBeforeLs = p1.CurHP;
			DrainOutgoingPackets(p1);
			object atkTurn = Activator.CreateInstance(ptType);
			ptType.GetField("ActorIndex").SetValue(atkTurn, 0);
			ptType.GetField("ParticipantIndex").SetValue(atkTurn, 0);
			ptType.GetField("SkillId").SetValue(atkTurn, (ushort)10002);
			ptType.GetField("DstX").SetValue(atkTurn, mob0.GridX);
			ptType.GetField("DstY").SetValue(atkTurn, mob0.GridY);
			execPlayerSkillMi.Invoke(null, new object[] { sess, part0, atkTurn });
			List<byte[]> lsPkts = DrainOutgoingPackets(p1);
			int invisAfterAtk = (int)playerStatus.GetType().GetField("InvisibleTurns").GetValue(playerStatus);
			Assert(invisAfterAtk == 0, "166d: Active attack broke player invisibility (InvisibleTurns=" + invisAfterAtk + ")");
			Assert(p1.CurHP > p1HpBeforeLs && p1.CurHP <= p1.FullHP,
				"166d: Lifesteal restored player HP (" + p1HpBeforeLs + "->" + p1.CurHP + "/" + p1.FullHP + ")");
			bool sawHpStat51 = false;
			for (int i = 0; i < lsPkts.Count; i++)
			{
				byte[] b = lsPkts[i];
				if (b.Length >= 9 && b[4] == 51 && b[5] == 1 && b[6] == 4 && b[7] == 2 && b[8] == 25)
				{
					sawHpStat51 = true;
					break;
				}
			}
			Assert(sawHpStat51, "166d: Lifesteal broadcast AC 51,1 HP stat update");

			// 166e. Counterattack & Uncounterable bow check
			SetTestEquipSlot(p1, 3, uncounterBowId, 0);
			Assert(EquipmentPassiveHelper.HasUncounterableWeapon(p1), "166e: Bow recognized as uncounterable weapon");
			SetTestEquipSlot(p1, 3, lifestealSwordId, 0);
			SetTestEquipSlot(p1, 6, counterRingId, 0);
			Assert(Math.Abs(EquipmentPassiveHelper.GetPlayerCounterChance(p1) - 1.0) < 1e-6, "166e: Counter ring parsed as 100% counter chance");
			petStatus.GetType().GetMethod("ApplyInvisible").Invoke(petStatus, new object[] { 2 });
			p1.FillHP();
			int mobHpBeforeCounter = mob0.CurHP;
			DrainOutgoingPackets(p1);
			execMobMi.Invoke(null, new object[] { sess, mob0 });
			List<byte[]> cntPkts = DrainOutgoingPackets(p1);
			Assert(mob0.CurHP < mobHpBeforeCounter,
				"166e: Player counterattacked mob on melee hit (mobHP=" + mobHpBeforeCounter + "->" + mob0.CurHP + ")");
			Assert(FindAC50ActionBlock(cntPkts, 4, 2, out skOut, out hitOut, out atkTypeOut, out dmgTypeOut, out amtOut, out signOut, out blkCnt) &&
				hitOut == 1 && atkTypeOut == 0 && dmgTypeOut == 25 && amtOut > 0 && signOut == 1,
				"166e: Counterattack emitted valid AC 50,1 (dmg=" + amtOut + ")");
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			if (had1) itemDict[counterRingId] = orig1; else itemDict.Remove(counterRingId);
			if (had2) itemDict[lifestealSwordId] = orig2; else itemDict.Remove(lifestealSwordId);
			if (had3) itemDict[uncounterBowId] = orig3; else itemDict.Remove(uncounterBowId);
			EquipmentPassiveHelper.ClearCache();
			SetTestEquipSlot(p1, 3, prevEq3, prevEq3Dmg);
			SetTestEquipSlot(p1, 6, prevEq6, prevEq6Dmg);
			p1.SetBaseStat((byte)28, prevStr);
			p1.SetBaseStat((byte)29, prevCon);
			p1.SetBaseStat((byte)30, prevAgi);
			p1.SetActivePet(prevActivePet, false);
			p1.FillHP();
			p1.FillSP();
			if (pet != null) { pet.CurHP = pet.FullHP; pet.CurSP = pet.FullSP; }
			DrainOutgoingPackets(p1);
		}
	}

	public static void T167_Battle_P02_ComfortSaddle25214Regen(Phase4Ctx c)
	{
		Console.WriteLine("[Test 167] P-02 Comfort Saddle (25214) Non-Combat HP/SP Regen");
		Player p1 = c.P1;
		byte prevMounted = p1.MountedPetSlot;
		byte prevActive = p1.ActivePetSlot;
		PetData pet = null;
		ushort prevPetSaddle = 0;
		byte prevPetSaddleDmg = 0;
		try
		{
			BattleManager.ForceClear(c.Cid1);
			p1.CurMap = c.Map;
			pet = p1.GetPet(1);
			if (pet == null)
			{
				pet = PetHelper.CreateByNpcId(14162);
				p1.AddPet(pet, false);
			}
			pet.EnsureArrays();
			prevPetSaddle = pet.EquipIds[5];
			prevPetSaddleDmg = pet.EquipDamages[5];
			pet.CurHP = Math.Max(1, pet.FullHP / 2);
			pet.CurSP = Math.Max(0, pet.FullSP / 2);
			pet.EquipIds[5] = 25214;
			pet.EquipDamages[5] = 0;

			Assert(p1.MountPet(pet.Slot, false) && p1.MountedPetSlot == pet.Slot, "167a: Mounted pet with Comfort Saddle 25214");
			p1.CurHP = Math.Max(1, p1.FullHP / 2);
			p1.CurSP = Math.Max(0, p1.FullSP / 2);
			int pHp0 = p1.CurHP, pSp0 = p1.CurSP;
			int petHp0 = pet.CurHP, petSp0 = pet.CurSP;

			DateTime t0 = DateTime.UtcNow.AddSeconds(10);
			DrainOutgoingPackets(p1);
			Assert(p1.TickComfortSaddleRegen(t0), "167b: First Comfort Saddle tick restored HP/SP");
			Assert(p1.CurHP > pHp0 && p1.CurSP > pSp0,
				"167b: Player HP/SP increased (" + pHp0 + "->" + p1.CurHP + ", " + pSp0 + "->" + p1.CurSP + ")");
			Assert(pet.CurHP > petHp0 && pet.CurSP > petSp0,
				"167b: Mounted pet HP/SP increased (" + petHp0 + "->" + pet.CurHP + ", " + petSp0 + "->" + pet.CurSP + ")");
			List<byte[]> regenPkts = DrainOutgoingPackets(p1);
			Assert(regenPkts.Count > 0, "167b: Comfort Saddle regen synced stats packets");

			// Within 3s cooldown -> should NOT regen
			Assert(!p1.TickComfortSaddleRegen(t0.AddSeconds(1.5)), "167c: Cooldown (<3s) blocked premature regen");

			// After 3s -> regens again and caps at FullHP/FullSP
			int pHp1 = p1.CurHP;
			p1.CurHP = p1.FullHP - 1;
			Assert(p1.TickComfortSaddleRegen(t0.AddSeconds(3.5)), "167d: Tick after 3.5s restored HP/SP again");
			Assert(p1.CurHP == p1.FullHP && p1.CurHP >= pHp1, "167d: Player HP capped cleanly at FullHP");

			// Dismounted -> should NOT regen
			p1.DismountPet(false);
			p1.CurHP = Math.Max(1, p1.FullHP / 2);
			Assert(!p1.TickComfortSaddleRegen(t0.AddSeconds(10.0)), "167e: Dismounted player does not trigger Comfort Saddle regen");
		}
		finally
		{
			p1.DismountPet(false);
			if (pet != null)
			{
				pet.EquipIds[5] = prevPetSaddle;
				pet.EquipDamages[5] = prevPetSaddleDmg;
				pet.CurHP = pet.FullHP;
				pet.CurSP = pet.FullSP;
			}
			if (prevMounted >= 1 && prevMounted <= 4) p1.MountPet(prevMounted, false);
			p1.SetActivePet(prevActive, false);
			p1.FillHP();
			p1.FillSP();
			DrainOutgoingPackets(p1);
		}
	}

	public static void T168_Battle_P05_D403_EquipDurabilityAndVacuumCleaner(Phase4Ctx c)
	{
		Console.WriteLine("[Test 168] P-05 Post-Battle Equip Durability Wear & D4-03 Vacuum Cleaner (117)");
		Player p1 = c.P1;
		ushort[] prevIds = new ushort[6];
		byte[] prevDmgs = new byte[6];
		for (byte s = 1; s <= 6; s++)
		{
			prevIds[s - 1] = p1[s].ItemID;
			prevDmgs[s - 1] = p1[s].Damage;
		}
		Action<uint, Player> prevDirty = Player.OnPlayerDirty;
		FieldInfo itemsField = typeof(ItemDatLoader).GetField("_items", BindingFlags.NonPublic | BindingFlags.Static);
		Dictionary<ushort, ItemPriceInfo> itemDict = (Dictionary<ushort, ItemPriceInfo>)itemsField.GetValue(null);
		const ushort normalArmorId = 65411;
		const ushort vacuumId = 65412;
		ItemPriceInfo origA = null, origV = null;
		bool hadA = itemDict.TryGetValue(normalArmorId, out origA);
		bool hadV = itemDict.TryGetValue(vacuumId, out origV);
		try
		{
			ItemPriceInfo normalArmor = new ItemPriceInfo();
			normalArmor.ItemID = normalArmorId;
			normalArmor.Name = "耐久測試鎧甲";
			normalArmor.Type = 12;
			normalArmor.SpecialStatus = 0;
			itemDict[normalArmorId] = normalArmor;

			ItemPriceInfo vacuum = new ItemPriceInfo();
			vacuum.ItemID = vacuumId;
			vacuum.Name = "超級吸塵器";
			vacuum.Type = 16;
			vacuum.SpecialStatus = EquipmentPassiveHelper.SubVacuumCleaner;
			itemDict[vacuumId] = vacuum;
			EquipmentPassiveHelper.ClearCache();

			for (byte s = 1; s <= 6; s++) SetTestEquipSlot(p1, s, 0, 0);

			int dirtyCount = 0;
			Player.OnPlayerDirty = delegate(uint cid, Player pl)
			{
				if (cid == p1.CharID) dirtyCount++;
			};

			// 168a. Normal equip at Damage=99 wears to 100 and fires OnPlayerDirty; at 100 never exceeds 100
			SetTestEquipSlot(p1, 2, normalArmorId, 99);
			byte wornSlot = BattleManager.ApplyPostBattleEquipDurabilityWear(p1, 100);
			Assert(wornSlot == 2 && p1[(byte)2].Damage == 100 && dirtyCount == 1,
				"168a: Normal equip wore 99->100 and fired OnPlayerDirty (slot=" + wornSlot + ", dmg=" + p1[(byte)2].Damage + ", dirty=" + dirtyCount + ")");

			byte wornAgain = BattleManager.ApplyPostBattleEquipDurabilityWear(p1, 100);
			Assert(wornAgain == 0 && p1[(byte)2].Damage == 100 && dirtyCount == 1,
				"168b: Broken equip (Damage==100) skipped and capped at 100");

			// 168c. Vacuum cleaner (byte[47]==117) exempt from normal wear, detected by HasVacuumCleaner, and boosts drop chance +25%
			Assert(!EquipmentPassiveHelper.HasVacuumCleaner(p1) && BattleManager.GetMobDropChancePct(p1) == 45,
				"168c: Without vacuum cleaner, HasVacuumCleaner==false and dropChance==45");
			SetTestEquipSlot(p1, 6, vacuumId, 0);
			Assert(EquipmentPassiveHelper.HasVacuumCleaner(p1) && BattleManager.GetMobDropChancePct(p1) == 70,
				"168d: With vacuum cleaner (117), HasVacuumCleaner==true and dropChance==70");
			Assert(BattleManager.ApplyPostBattleEquipDurabilityWear(p1, 100) == 0 && p1[(byte)6].Damage == 0,
				"168e: Special accessory (vacuum 117) exempt from random post-battle wear");
			p1[(byte)6].Damage = 100;
			Assert(!EquipmentPassiveHelper.HasVacuumCleaner(p1) && BattleManager.GetMobDropChancePct(p1) == 45,
				"168f: Broken vacuum cleaner (Damage==100) does not grant drop bonus");
		}
		finally
		{
			Player.OnPlayerDirty = prevDirty;
			if (hadA) itemDict[normalArmorId] = origA; else itemDict.Remove(normalArmorId);
			if (hadV) itemDict[vacuumId] = origV; else itemDict.Remove(vacuumId);
			EquipmentPassiveHelper.ClearCache();
			for (byte s = 1; s <= 6; s++) SetTestEquipSlot(p1, s, prevIds[s - 1], prevDmgs[s - 1]);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T169_Battle_R05_D202_RebornLevelBonusAndVehicleDirty(Phase4Ctx c)
	{
		Console.WriteLine("[Test 169] R-05 Pre-Reborn Level Bonus Points & D2-02 Vehicle Wear OnPlayerDirty");
		Player p1 = c.P1;
		Player p2 = c.P2;
		Action<uint, Player> prevDirty = Player.OnPlayerDirty;
		bool p1PrevReborn = p1.Reborn;
		RebornJob p1PrevJob = p1.Job;
		long p1PrevExp = p1.TotalExp;
		ushort p1PrevSp = p1.SkillPoints;
		bool p2PrevReborn = p2.Reborn;
		RebornJob p2PrevJob = p2.Job;
		long p2PrevExp = p2.TotalExp;
		ushort p2PrevSp = p2.SkillPoints;
		try
		{
			// 169a. Verify bonus formula directly
			Assert(Player.CalcRebornLevelBonusPoints(100) == 0 &&
				Player.CalcRebornLevelBonusPoints(120) == 10 &&
				Player.CalcRebornLevelBonusPoints(140) == 20 &&
				Player.CalcRebornLevelBonusPoints(199) == 49,
				"169a: CalcRebornLevelBonusPoints matches (preLv - 100) / 2");

			// 169b. Compare Lv.100 vs Lv.140 PerformReborn free skill point grant
			p1.Reborn = false;
			p1.Job = RebornJob.none;
			p1.SkillPoints = 0;
			long exp100 = 6L;
			for (int lv = 1; lv < 100; lv++) exp100 += p1.CalcMaxExp(0, lv);
			p1.TotalExp = exp100;
			Assert(p1.Level == 100, "169b: p1 set to exact Lv.100 (actual=" + p1.Level + ")");

			p2.Reborn = false;
			p2.Job = RebornJob.none;
			p2.SkillPoints = 0;
			long exp140 = 6L;
			for (int lv = 1; lv < 140; lv++) exp140 += p2.CalcMaxExp(0, lv);
			p2.TotalExp = exp140;
			Assert(p2.Level == 140, "169b: p2 set to exact Lv.140 (actual=" + p2.Level + ")");

			Assert(p1.PerformReborn(RebornJob.Killer), "169b: p1 Lv.100 PerformReborn succeeded");
			Assert(p2.PerformReborn(RebornJob.Killer), "169b: p2 Lv.140 PerformReborn succeeded");
			Assert(p1.SkillPoints == 50 && p2.SkillPoints == 70 && (p2.SkillPoints - p1.SkillPoints) == 20,
				"169b: Lv.140 rebirth granted +20 bonus SkillPoints over Lv.100 (" + p1.SkillPoints + " vs " + p2.SkillPoints + ")");

			// 169c. D2-02: OnVehicleMove triggers OnPlayerDirty when Damage/VehicleFuelTicks crosses integer point
			p1.CurMap = c.Map;
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			InvItem raft = new InvItem();
			PhxItemInfo raftInfo = c.ItemDat.GetItemByID(48016);
			if (raftInfo == null)
			{
				raftInfo = new PhxItemInfo();
				raftInfo.ItemID = 48016;
			}
			raft.CopyFrom(raftInfo);
			raft.Ammt = 1;
			raft.Damage = 0;
			p1.Inv.AddItem(raft, 6, false);
			Assert(p1.MountVehicle(48016, false, 6), "169c: Mounted raft 48016 at slot 6");

			int vehDirtyCount = 0;
			Player.OnPlayerDirty = delegate(uint cid, Player pl)
			{
				if (cid == p1.CharID) vehDirtyCount++;
			};

			// Small move (< 500px) -> no integer wear change -> no dirty callback
			p1.OnVehicleMove(1000, 1000, 1100, 1000);
			Assert(p1.Inv[6].Damage == 0 && vehDirtyCount == 0,
				"169c: Sub-threshold vehicle move did not fire OnPlayerDirty");

			// Move crossing 500px -> Damage 0->1 -> fires OnPlayerDirty once
			p1.OnVehicleMove(1100, 1000, 1600, 1000);
			Assert(p1.Inv[6].Damage == 1 && vehDirtyCount == 1,
				"169d: Vehicle durability wear (0->1) triggered OnPlayerDirty (dirty=" + vehDirtyCount + ")");
		}
		finally
		{
			Player.OnPlayerDirty = prevDirty;
			p1.DismountVehicle(false, 6);
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.Reborn = p1PrevReborn;
			p1.Job = p1PrevJob;
			p1.TotalExp = p1PrevExp;
			p1.SkillPoints = p1PrevSp;
			p2.Reborn = p2PrevReborn;
			p2.Job = p2PrevJob;
			p2.TotalExp = p2PrevExp;
			p2.SkillPoints = p2PrevSp;
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);
		}
	}

	public static void T179_Battle_Batch2_CombatItemsReviveCureAndMallThrowables(Phase4Ctx c)
	{
		Console.WriteLine("[Test 179] Batch 2: Combat Items (Revive/Cure/Glaze/Scalding/Pre-Consume) & Mall Throwables [B-01][A-05][A-06]");
		Player p1 = c.P1;
		Player p2 = c.P2;
		uint cid1 = c.Cid1;
		uint cid2 = c.Cid2;
		GameMap sharedMap = c.Map;
		byte prevPet1 = p1.ActivePetSlot;
		byte prevPet2 = p2.ActivePetSlot;

		try
		{
			BattleManager.ForceClear(cid1);
			BattleManager.ForceClear(cid2);
			PartyManager.Leave(p2);
			PartyManager.Leave(p1);
			p1.CurMap = sharedMap;
			p2.CurMap = sharedMap;
			p1.SetActivePet(0, false);
			p2.SetActivePet(0, false);
			p1.FillHP(); p1.FillSP();
			p2.FillHP(); p2.FillSP();
			for (byte s = 1; s <= 50; s++) { p1.Inv[s].Clear(); p2.Inv[s].Clear(); }

			string pMsg;
			Assert(PartyManager.Invite(p1, p2, out pMsg) && PartyManager.AcceptInvite(p2, cid1, out pMsg),
				"179a: Formed 2-player party");

			// Add combat items to p1
			p1.Inv.AddItem((ushort)46004, 1); // 鳳凰羽毛 (50% HP revive)
			p1.Inv.AddItem((ushort)33031, 1); // 鳳凰血 (100% HP/SP revive)
			p1.Inv.AddItem((ushort)33018, 1); // 解毒藥水
			p1.Inv.AddItem((ushort)33019, 1); // 痊癒藥水
			p1.Inv.AddItem((ushort)33042, 1); // 火琉璃 (Fire elemental magic)
			p1.Inv.AddItem((ushort)33029, 1); // 燙手年糕 (half HP)
			p1.Inv.AddItem((ushort)33053, 2); // 韓國辣年糕 (half HP, reject ally)
			p1.Inv.AddItem((ushort)33054, 1); // 好孩子棒棒糖 (DamageToOne 5 turns)
			p1.Inv.AddItem((ushort)33055, 1); // 強力保齡球 (AoE 3000)

			// Add a real stackable HP food item (32001, Apple) to test pre-consume fullness check
			p1.Inv.AddItem((ushort)32001, 2);
			byte hpPotSlot = FindSlot(p1, 32001);
			Assert(hpPotSlot >= 1 && p1.Inv[hpPotSlot].Ammt == 2, "179a: Added stackable HP food 32001 x2");

			NpcInfo windMob = new NpcInfo();
			windMob.NpcID = 17179; windMob.Name = "WindDummy"; windMob.Level = 10;
			windMob.HP = 10000; windMob.SP = 500; windMob.STR = 80; windMob.CON = 1; windMob.AGI = 1;
			windMob.Element = 4; // Wind (weak to Fire 33042 -> 1.5x)
			NpcInfo mob2 = new NpcInfo();
			mob2.NpcID = 17180; mob2.Name = "Dummy2"; mob2.Level = 10;
			mob2.HP = 5000; mob2.SP = 100; mob2.STR = 10; mob2.CON = 1; mob2.AGI = 1;
			List<NpcInfo> mobs = new List<NpcInfo>();
			mobs.Add(windMob);
			mobs.Add(mob2);
			Assert(BattleManager.StartWildBattle(p1, mobs, 140), "179a: Started 2-player 2-mob battle");
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);

			object sessDict = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
			object[] tArgs = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, tArgs) && tArgs[1] != null, "179a: Got session");
			object sess = tArgs[1];
			Type sessType = sess.GetType();
			System.Collections.IList parts = (System.Collections.IList)sessType.GetField("Participants").GetValue(sess);
			Assert(parts.Count == 2, "179a: Session has 2 participants");
			object part0 = parts[0];
			object part1 = parts[1];
			byte p2X = (byte)part1.GetType().GetField("GridX").GetValue(part1);
			byte p2Y = (byte)part1.GetType().GetField("GridY").GetValue(part1);
			System.Collections.IList sessMobs = (System.Collections.IList)sessType.GetField("Mobs").GetValue(sess);
			Game.Battle.MobFighter m0 = (Game.Battle.MobFighter)sessMobs[0];
			Game.Battle.MobFighter m1 = (Game.Battle.MobFighter)sessMobs[1];

			Type pendingTurnType = typeof(BattleManager).GetNestedType("PendingTurn", BindingFlags.NonPublic);
			MethodInfo execItemMi = typeof(BattleManager).GetMethod("ExecuteParticipantItemTurn", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo getMobStMi = typeof(BattleManager).GetMethod("GetMobStatus", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo execMobMi = typeof(BattleManager).GetMethod("ExecuteMobTurn", BindingFlags.NonPublic | BindingFlags.Static);

			Action<ushort, byte, byte, byte> useItem = delegate(ushort itemId, byte slot, byte dx, byte dy)
			{
				object turn = Activator.CreateInstance(pendingTurnType);
				pendingTurnType.GetField("ActorIndex").SetValue(turn, 0);
				pendingTurnType.GetField("ParticipantIndex").SetValue(turn, 0);
				pendingTurnType.GetField("IsItemUse").SetValue(turn, true);
				pendingTurnType.GetField("ItemId").SetValue(turn, itemId);
				pendingTurnType.GetField("InvSlot").SetValue(turn, slot);
				pendingTurnType.GetField("DstX").SetValue(turn, dx);
				pendingTurnType.GetField("DstY").SetValue(turn, dy);
				execItemMi.Invoke(null, new object[] { sess, part0, turn });
			};

			// 179b. Revive dead teammate p2 with 46004 (50% HP) and 33031 (100% HP/SP)
			p2.CurHP = 0;
			useItem(46004, FindSlot(p1, 46004), p2X, p2Y);
			Assert(CountItem(p1, 46004) == 0 && p2.CurHP > 0 && p2.CurHP <= p2.FullHP,
				"179b: 46004 revived dead teammate p2 (hp=" + p2.CurHP + "/" + p2.FullHP + ")");

			p2.CurHP = 0;
			p2.CurSP = 0;
			useItem(33031, FindSlot(p1, 33031), p2X, p2Y);
			Assert(CountItem(p1, 33031) == 0 && p2.CurHP == p2.FullHP && p2.CurSP == p2.FullSP,
				"179b: 33031 revived dead teammate p2 to 100% HP/SP");

			// 179c. Cure poisoned/confused teammate p2 with 33018 & 33019
			object p2Status = part1.GetType().GetField("PlayerStatus").GetValue(part1);
			MethodInfo stApply = p2Status.GetType().GetMethod("Apply");
			MethodInfo stHas = p2Status.GetType().GetMethod("Has");
			stApply.Invoke(p2Status, new object[] { BattleStatusType.Poison, 3 });
			useItem(33018, FindSlot(p1, 33018), p2X, p2Y);
			Assert(CountItem(p1, 33018) == 0 && !(bool)stHas.Invoke(p2Status, new object[] { BattleStatusType.Poison }),
				"179c: 33018 cured teammate Poison");

			stApply.Invoke(p2Status, new object[] { BattleStatusType.Confuse, 3 });
			stApply.Invoke(p2Status, new object[] { BattleStatusType.Sleep, 2 });
			useItem(33019, FindSlot(p1, 33019), p2X, p2Y);
			Assert(CountItem(p1, 33019) == 0 &&
				!(bool)stHas.Invoke(p2Status, new object[] { BattleStatusType.Confuse }) &&
				!(bool)stHas.Invoke(p2Status, new object[] { BattleStatusType.Sleep }),
				"179c: 33019 cured all negative statuses on teammate");

			// 179d. Full-HP ally using normal HP potion must NOT consume item
			p2.FillHP(); p2.FillSP();
			useItem(32001, hpPotSlot, p2X, p2Y);
			Assert(p1.Inv[hpPotSlot].Ammt == 2, "179d: Normal HP potion NOT consumed on full-HP teammate (ammt=" + p1.Inv[hpPotSlot].Ammt + ")");

			// 179e. Glaze 33042 (Fire) vs Wind mob (official 1.3x -> 585 dmg) & 33029 Scalding Rice Cake (half HP)
			int hpBeforeGlaze = m0.CurHP; // 10000
			useItem(33042, FindSlot(p1, 33042), m0.GridX, m0.GridY);
			int glazeDmg = hpBeforeGlaze - m0.CurHP;
			Assert(CountItem(p1, 33042) == 0 && glazeDmg == 585,
				"179e: 33042 Fire Glaze dealt 1.3x elemental dmg to Wind mob (dmg=" + glazeDmg + ")");

			int hpBeforeScald = m0.CurHP; // 9325
			useItem(33029, FindSlot(p1, 33029), m0.GridX, m0.GridY);
			int expectedScaldDmg = hpBeforeScald / 2;
			Assert(CountItem(p1, 33029) == 0 && (hpBeforeScald - m0.CurHP) == expectedScaldDmg,
				"179e: 33029 Scalding Rice Cake halved mob HP (dmg=" + (hpBeforeScald - m0.CurHP) + ")");

			// 179f. [A-06] 33053 rejects ally tile without consuming; halves enemy HP on mob tile
			int m0HpBefore33053 = m0.CurHP;
			useItem(33053, FindSlot(p1, 33053), p2X, p2Y);
			Assert(CountItem(p1, 33053) == 2 && m0.CurHP == m0HpBefore33053,
				"179f: 33053 targeting ally tile did not consume item or attack mob");
			useItem(33053, FindSlot(p1, 33053), m0.GridX, m0.GridY);
			Assert(CountItem(p1, 33053) == 1 && (m0HpBefore33053 - m0.CurHP) == (m0HpBefore33053 / 2),
				"179f: 33053 on mob halved current HP");

			// 179g. [A-06] 33054 sets DamageToOneTurns=5 and clamps mob attack dmg to 1
			useItem(33054, FindSlot(p1, 33054), m0.GridX, m0.GridY);
			object m0St = getMobStMi.Invoke(null, new object[] { sess, m0 });
			int d2o = (int)m0St.GetType().GetField("DamageToOneTurns").GetValue(m0St);
			Assert(CountItem(p1, 33054) == 0 && d2o == 5, "179g: 33054 set DamageToOneTurns=5 (got " + d2o + ")");
			p1.FillHP(); p2.FillHP();
			int sumHpBefore = p1.CurHP + p2.CurHP;
			execMobMi.Invoke(null, new object[] { sess, m0 });
			int totalMobDmg = sumHpBefore - (p1.CurHP + p2.CurHP);
			Assert(totalMobDmg == 1, "179g: Mob under 33054 dealt exactly 1 damage (got " + totalMobDmg + ")");

			// 179h. [A-06] 33055 deals 3000 AoE damage to ALL living mobs
			m0.CurHP = 4500;
			m1.CurHP = 4200;
			useItem(33055, FindSlot(p1, 33055), m0.GridX, m0.GridY);
			Assert(CountItem(p1, 33055) == 0 && m0.CurHP == 1500 && m1.CurHP == 1200,
				"179h: 33055 dealt 3000 AoE damage to all living mobs (m0=" + m0.CurHP + ", m1=" + m1.CurHP + ")");
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			BattleManager.ForceClear(cid2);
			PartyManager.Leave(p2);
			PartyManager.Leave(p1);
			p1.SetActivePet(prevPet1, false);
			p2.SetActivePet(prevPet2, false);
			p1.FillHP(); p1.FillSP();
			p2.FillHP(); p2.FillSP();
			for (byte s = 1; s <= 50; s++) { p1.Inv[s].Clear(); p2.Inv[s].Clear(); }
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);
		}
	}

	public static void T180_Battle_Batch2_DeadPlayerPetActsQuestCtxAndAsymmetry(Phase4Ctx c)
	{
		Console.WriteLine("[Test 180] Batch 2: DeadPlayer+LivingPet [B-02], MobAI [F-05], ComboCounterOrder [F-08], ArmorCrit [F-09], PetExp/DeadPetSave/AC08 [B-05][B-06][B-11]");
		Player p1 = c.P1;
		Player p2 = c.P2;
		uint cid1 = c.Cid1;
		uint cid2 = c.Cid2;
		GameMap sharedMap = c.Map;
		byte prevPet1 = p1.ActivePetSlot;
		bool prevReborn = p1.Reborn;
		RebornJob prevJob = p1.Job;
		ushort prevPot = p1.Potential;
		PetData addedPet = null;

		FieldInfo itemDictFi = typeof(ItemDatLoader).GetField("_items", BindingFlags.NonPublic | BindingFlags.Static);
		Dictionary<ushort, ItemPriceInfo> itemDict = (Dictionary<ushort, ItemPriceInfo>)itemDictFi.GetValue(null);
		const ushort idPetExp = 65180;
		bool hadPrevExpItem = itemDict.ContainsKey(idPetExp);
		ItemPriceInfo prevExpItem = hadPrevExpItem ? itemDict[idPetExp] : null;

		FieldInfo skDictFi = typeof(SkillDatLoader).GetField("_skills", BindingFlags.NonPublic | BindingFlags.Static);
		Dictionary<ushort, SkillInfo> skDict = (Dictionary<ushort, SkillInfo>)skDictFi.GetValue(null);
		const ushort idSpHealSk = 65181;
		bool hadPrevSk = skDict.ContainsKey(idSpHealSk);
		SkillInfo prevSk = hadPrevSk ? skDict[idSpHealSk] : null;

		try
		{
			BattleManager.ForceClear(cid1);
			BattleManager.ForceClear(cid2);
			PartyManager.Leave(p2);
			PartyManager.Leave(p1);
			p1.CurMap = sharedMap;
			p2.CurMap = sharedMap;
			p1.FillHP(); p1.FillSP();
			p2.FillHP(); p2.FillSP();

			// Ensure p1 has an active pet
			addedPet = PetHelper.CreateByNpcId(14162);
			addedPet.Level = 20;
			addedPet.FullRestore();
			addedPet.Potential = 5;
			p1.AddPet(addedPet, false);
			p1.SetActivePet(addedPet.Slot, false);

			// 180a. [B-02] Dead player (HP=0) with living pet -> pet still submits action & attacks mob
			NpcInfo mobInfo = new NpcInfo();
			mobInfo.NpcID = 17181; mobInfo.Name = "B02Dummy"; mobInfo.Level = 5;
			mobInfo.HP = 5000; mobInfo.SP = 500; mobInfo.STR = 5; mobInfo.CON = 1; mobInfo.AGI = 1;
			List<NpcInfo> mobs = new List<NpcInfo>();
			mobs.Add(mobInfo);
			Assert(BattleManager.StartWildBattle(p1, mobs, 140), "180a: Started battle with active pet");
			DrainOutgoingPackets(p1);

			object sessDict = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
			object[] tArgs = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, tArgs) && tArgs[1] != null, "180a: Got session");
			object sess = tArgs[1];
			Type sessType = sess.GetType();
			System.Collections.IList parts = (System.Collections.IList)sessType.GetField("Participants").GetValue(sess);
			object part0 = parts[0];
			byte petX = (byte)part0.GetType().GetField("PetGridX").GetValue(part0);
			byte petY = (byte)part0.GetType().GetField("PetGridY").GetValue(part0);
			System.Collections.IList sessMobs = (System.Collections.IList)sessType.GetField("Mobs").GetValue(sess);
			Game.Battle.MobFighter mob0 = (Game.Battle.MobFighter)sessMobs[0];

			p1.CurHP = 0; // Player is dead, pet is alive
			int mobHpBeforePet = mob0.CurHP;
			BattleManager.OnPlayerAction(p1, petX, petY, mob0.GridX, mob0.GridY, 10001);
			int guard = 6;
			AdvanceBattleQueueToAction(sess, p1, ref guard);
			Assert(mob0.CurHP < mobHpBeforePet && BattleManager.IsInBattle(cid1),
				"180a: Living pet acted and damaged mob while player HP=0 (mobHP=" + mob0.CurHP + "/" + mobHpBeforePet + ")");

			// 180b. [B-11] AC08 stat allocation blocked in battle for BOTH player (target=0) AND pet (target=1)
			p1.Potential = 5;
			addedPet.Potential = 5;
			Wonderland_Private_Server.ActionCodes.AC08 ac08 = new Wonderland_Private_Server.ActionCodes.AC08();
			ac08.ProcessPkt(p1, BuildPacketForHandler(8, new byte[] { 1, 0, 28, 1, 0 })); // player STR +1
			ac08.ProcessPkt(p1, BuildPacketForHandler(8, new byte[] { 1, addedPet.Slot, 28, 1, 0 })); // pet STR +1
			Assert(p1.Potential == 5 && addedPet.Potential == 5,
				"180b: AC08 blocked stat allocation in battle for both player (pot=" + p1.Potential + ") and pet (pot=" + addedPet.Potential + ")");

			// 180c. [F-05] Low-HP mob AI must NOT cast EffectType==6 (SP restore) when looking for HP heal
			SkillInfo spHealSk = new SkillInfo();
			spHealSk.SkillID = idSpHealSk;
			spHealSk.Name = "TestSpRestore";
			spHealSk.EffectType = 6; // SP restore (NOT HP heal == 7)
			spHealSk.SpCost = 5;
			spHealSk.Power = 1.0;
			skDict[idSpHealSk] = spHealSk;
			mob0.CurHP = 100; // < 35% of 5000
			mob0.CurSP = 200;
			mob0.SkillIDs = new ushort[] { idSpHealSk };
			p1.CurHP = p1.FullHP;
			DrainOutgoingPackets(p1);
			MethodInfo execMobMi = typeof(BattleManager).GetMethod("ExecuteMobTurn", BindingFlags.NonPublic | BindingFlags.Static);
			execMobMi.Invoke(null, new object[] { sess, mob0 });
			List<byte[]> mobAiPkts = DrainOutgoingPackets(p1);
			Assert(!HasAC50SkillId(mobAiPkts, idSpHealSk),
				"180c: Low-HP mob AI did not waste turn casting EffectType==6 SP skill");

			// 180d. [B-05] & [B-06] Pet EXP equip multiplier (1.5x) & dead pet victory persistence (CurHP == 0)
			ItemPriceInfo expInfo = new ItemPriceInfo();
			expInfo.ItemID = idPetExp; expInfo.Name = "TestPetMudBodhisattva"; expInfo.SpecialStatus = 127;
			itemDict[idPetExp] = expInfo;
			EquipmentPassiveHelper.ClearCache();
			addedPet.EquipIds[5] = idPetExp;
			addedPet.EquipDamages[5] = 10;
			int petEqIdx;
			double petExpMult = EquipmentPassiveHelper.GetPetEquipExpMultiplier(addedPet, out petEqIdx);
			Assert(Math.Abs(petExpMult - 1.5) < 1e-6 && petEqIdx == 5,
				"180d: GetPetEquipExpMultiplier returned 1.5x at equipIdx=5 (got " + petExpMult + ", idx=" + petEqIdx + ")");

			// Dead pet on victory: FinishBattle must sync/save 0 HP without throwing
			addedPet.CurHP = 0;
			p1.CurHP = p1.FullHP;
			DrainOutgoingPackets(p1);
			MethodInfo finishMi = typeof(BattleManager).GetMethod("FinishBattle", BindingFlags.NonPublic | BindingFlags.Static);
			finishMi.Invoke(null, new object[] { sess, true, false });
			Assert(!BattleManager.IsInBattle(cid1) && addedPet.CurHP == 0,
				"180d: Dead pet preserved CurHP=0 cleanly through victory FinishBattle");

			// 180e. [F-09] Reborn job innate crit + crit-damage armor without crit weapon
			for (byte slot = 1; slot <= 6; slot++) SetTestEquipSlot(p1, slot, 0, 0);
			PhxItemInfo info21410 = c.ItemDat.GetItemByID(21410);
			if (info21410 != null) p1.Wear(2, new Item(info21410));
			p1.Reborn = true;
			p1.Job = RebornJob.Killer;
			MethodInfo resPassivesMi = typeof(BattleManager).GetMethod("ResolvePlayerAttackPassives", BindingFlags.NonPublic | BindingFlags.Static);
			object epObj = resPassivesMi.Invoke(null, new object[] { p1 });
			double epCritChance = (double)epObj.GetType().GetField("CritChance").GetValue(epObj);
			double epCritMult = (double)epObj.GetType().GetField("CritMult").GetValue(epObj);
			Assert(epCritChance == 0.0 && epCritMult > 1.0,
				"180e: Armor crit damage bonus retained even when weapon CritChance==0 (mult=" + epCritMult + ")");

			// 180f. [F-08] Combo counterattack packet emitted AFTER combo packet
			BattleManager.ForceClear(cid1);
			BattleManager.ForceClear(cid2);
			PartyManager.Leave(p2); PartyManager.Leave(p1);
			p1.SetActivePet(0, false);
			p2.SetActivePet(0, false);
			p1.FillHP(); p2.FillHP();
			string pm2;
			Assert(PartyManager.Invite(p1, p2, out pm2) && PartyManager.AcceptInvite(p2, cid1, out pm2), "180f: Formed party for combo counter test");
			NpcInfo counterMob = new NpcInfo();
			counterMob.NpcID = 17182; counterMob.Name = "CounterDummy"; counterMob.Level = 5;
			counterMob.HP = 5000; counterMob.SP = 100; counterMob.STR = 20; counterMob.CON = 1; counterMob.AGI = 1;
			List<NpcInfo> cMobs = new List<NpcInfo>(); cMobs.Add(counterMob);
			Assert(BattleManager.StartWildBattle(p1, cMobs, 140), "180f: Started combo counter battle");
			DrainOutgoingPackets(p1); DrainOutgoingPackets(p2);

			object[] cArgs = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, cArgs) && cArgs[1] != null, "180f: Got combo session");
			object cSess = cArgs[1];
			System.Collections.IList cSessMobs = (System.Collections.IList)cSess.GetType().GetField("Mobs").GetValue(cSess);
			Game.Battle.MobFighter cm0 = (Game.Battle.MobFighter)cSessMobs[0];
			MethodInfo getMobStMi = typeof(BattleManager).GetMethod("GetMobStatus", BindingFlags.NonPublic | BindingFlags.Static);
			object cmSt = getMobStMi.Invoke(null, new object[] { cSess, cm0 });
			cmSt.GetType().GetMethod("ApplyCounter").Invoke(cmSt, new object[] { 2, 1.0 });

			Type pendingTurnType = typeof(BattleManager).GetNestedType("PendingTurn", BindingFlags.NonPublic);
			object t1 = Activator.CreateInstance(pendingTurnType);
			pendingTurnType.GetField("ActorIndex").SetValue(t1, 0);
			pendingTurnType.GetField("ParticipantIndex").SetValue(t1, 0);
			pendingTurnType.GetField("DstX").SetValue(t1, cm0.GridX);
			pendingTurnType.GetField("DstY").SetValue(t1, cm0.GridY);
			pendingTurnType.GetField("SkillId").SetValue(t1, (ushort)10001);
			object t2 = Activator.CreateInstance(pendingTurnType);
			pendingTurnType.GetField("ActorIndex").SetValue(t2, 0);
			pendingTurnType.GetField("ParticipantIndex").SetValue(t2, 1);
			pendingTurnType.GetField("DstX").SetValue(t2, cm0.GridX);
			pendingTurnType.GetField("DstY").SetValue(t2, cm0.GridY);
			pendingTurnType.GetField("SkillId").SetValue(t2, (ushort)10001);

			Type listPtType = typeof(List<>).MakeGenericType(pendingTurnType);
			System.Collections.IList comboList = (System.Collections.IList)Activator.CreateInstance(listPtType);
			comboList.Add(t1);
			comboList.Add(t2);
			MethodInfo execComboMi = typeof(BattleManager).GetMethod("ExecuteComboGroup", BindingFlags.NonPublic | BindingFlags.Static);
			execComboMi.Invoke(null, new object[] { cSess, comboList });
			List<byte[]> comboOut = DrainOutgoingPackets(p1);
			int comboPktIdx = -1;
			int counterPktIdx = -1;
			for (int pi = 0; pi < comboOut.Count; pi++)
			{
				byte[] raw = comboOut[pi];
				if (raw == null || raw.Length < 16) continue;
				if (raw[4] == 50 && raw[5] == 1)
				{
					byte srcX = raw[8];
					if (srcX == cm0.GridX && counterPktIdx < 0) counterPktIdx = pi;
					else if (srcX != cm0.GridX && comboPktIdx < 0) comboPktIdx = pi;
				}
			}
			Assert(comboPktIdx >= 0 && counterPktIdx > comboPktIdx,
				"180f: Counterattack AC 50,1 arrived AFTER combo AC 50,1 (comboIdx=" + comboPktIdx + ", counterIdx=" + counterPktIdx + ")");
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			BattleManager.ForceClear(cid2);
			PartyManager.Leave(p2);
			PartyManager.Leave(p1);
			if (hadPrevExpItem) itemDict[idPetExp] = prevExpItem;
			else itemDict.Remove(idPetExp);
			if (hadPrevSk) skDict[idSpHealSk] = prevSk;
			else skDict.Remove(idSpHealSk);
			EquipmentPassiveHelper.ClearCache();
			for (byte slot = 1; slot <= 6; slot++) SetTestEquipSlot(p1, slot, 0, 0);
			p1.Reborn = prevReborn;
			p1.Job = prevJob;
			p1.Potential = prevPot;
			p1.SetActivePet(prevPet1, false);
			p1.FillHP(); p1.FillSP();
			p2.FillHP(); p2.FillSP();
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);
		}
	}

	private static void SetTestEquipSlot(Player p, byte slot, ushort itemId, byte dmg)
	{
		if (p == null) return;
		p[slot].Clear();
		if (itemId != 0)
		{
			PhxItemInfo pi = new PhxItemInfo();
			pi.ItemID = itemId;
			p[slot].CopyFrom(pi);
		}
		p[slot].Damage = dmg;
	}


	public static void T183_Battle_Batch3_VictoryMedal34165Clock34166AndAC50SafeFallback(Phase4Ctx c)
	{
		Console.WriteLine("[Test 183] Batch 3: 34166 DelayClock, 34165 VictoryMedal, DreamGuard, Clover 2x Drop & AC50 Safe Fallback");
		Player p1 = c.P1;
		uint cid1 = p1.CharID;
		byte prevActivePet = p1.ActivePetSlot;
		MallBoxHelper.ClearPlayerState(cid1);
		BattleManager.ForceClear(cid1);
		for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
		p1.SetActivePet(0, false);

		try
		{
			Wonderland_Private_Server.ActionCodes.AC50 ac50 = new Wonderland_Private_Server.ActionCodes.AC50();
			FieldInfo sessField = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static);
			object sessDict = sessField.GetValue(null);
			Type sessType = typeof(BattleManager).GetNestedType("BattleSession", BindingFlags.NonPublic);
			FieldInfo deadlineField = sessType.GetField("RoundDeadline");
			FieldInfo lastAnimField = sessType.GetField("LastActionSentAt");

			NpcInfo mob = new NpcInfo();
			mob.NpcID = 17001; mob.Name = "Batch3Mob"; mob.Level = 10;
			mob.HP = 500; mob.SP = 10; mob.STR = 5; mob.CON = 1; mob.AGI = 1;
			List<NpcInfo> mobList = new List<NpcInfo>();
			mobList.Add(mob);

			// 183a. [A-03] 34166 延時鐘 extends RoundDeadline by +20s in battle
			p1.Inv.AddItem((ushort)34166, 1);
			byte sClock = FindSlot(p1, 34166);
			Assert(BattleManager.StartWildBattle(p1, mobList, 140), "183a: Started wild battle for 34166");
			object[] tArgs = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, tArgs) && tArgs[1] != null, "183a: Retrieved session");
			object sess = tArgs[1];
			DateTime beforeDeadline = (DateTime)deadlineField.GetValue(sess);
			DrainOutgoingPackets(p1);
			ac50.ProcessPkt(p1, BuildPacketForHandler(50, new byte[] { 2, 4, 2, 4, 2, (byte)(34166 & 0xFF), (byte)(34166 >> 8), 0, 0, sClock }));
			DateTime afterDeadline = (DateTime)deadlineField.GetValue(sess);
			Assert(CountItem(p1, 34166) == 0 && (afterDeadline - beforeDeadline).TotalSeconds >= 18.0 && BattleManager.IsInBattle(cid1),
				"183a [A-03]: 34166 consumed and extended RoundDeadline by >= 18s while staying in battle");

			// 183b. [A-04] 34165 勝利金牌 instant win in normal wild battle
			p1.SetBaseStat((byte)30, (ushort)80);
			p1.Inv.AddItem((ushort)34165, 1);
			byte sMedal = FindSlot(p1, 34165);
			DrainOutgoingPackets(p1);
			ac50.ProcessPkt(p1, BuildPacketForHandler(50, new byte[] { 2, 4, 2, 4, 2, (byte)(34165 & 0xFF), (byte)(34165 >> 8), 0, 0, sMedal }));
			int medalGuard = 5;
			AdvanceBattleQueueToAction(sess, p1, ref medalGuard);
			Assert(CountItem(p1, 34165) == 0, "183b [A-04]: 34165 consumed in normal wild battle");
			lastAnimField.SetValue(sess, DateTime.Now.AddSeconds(-5));
			BattleManager.OnClientAnimDone(p1);
			Assert(!BattleManager.IsInBattle(cid1), "183b [A-04]: 34165 finished normal wild battle immediately as victory");

			// 183c. [A-04] 34165 勝利金牌 blocked in quest battle without consuming
			p1.Inv.AddItem((ushort)34165, 1);
			byte sMedalQ = FindSlot(p1, 34165);
			Assert(BattleManager.StartWildBattle(p1, mobList, 140, null, eBattleType.quest), "183c: Started quest battle for 34165");
			DrainOutgoingPackets(p1);
			ac50.ProcessPkt(p1, BuildPacketForHandler(50, new byte[] { 2, 4, 2, 4, 2, (byte)(34165 & 0xFF), (byte)(34165 >> 8), 0, 0, sMedalQ }));
			Assert(CountItem(p1, 34165) == 1 && BattleManager.IsInBattle(cid1),
				"183c [A-04]: 34165 blocked in quest battle without consuming");
			BattleManager.ForceClear(cid1);

			// 183d. [D-06] AC50 desynced actor grid safely falls back and emits AC 53,5 (never hangs)
			Assert(BattleManager.StartWildBattle(p1, mobList, 140), "183d: Started wild battle for AC50 safe fallback");
			DrainOutgoingPackets(p1);
			// Send validly framed sub=2 with desynced src grid (9,9) -> triggers ApplySafeFallbackActionLocked
			ac50.ProcessPkt(p1, BuildPacketForHandler(50, new byte[] { 2, 9, 9, 4, 2, (byte)(31001 & 0xFF), (byte)(31001 >> 8), 0, 0, 1 }));
			List<byte[]> fbOut = DrainOutgoingPackets(p1);
			bool hasAc50Or53 = false;
			for (int i = 0; i < fbOut.Count; i++)
			{
				byte[] raw = fbOut[i];
				if (raw != null && raw.Length >= 6 && ((raw[4] == 50 && raw[5] == 1) || (raw[4] == 53 && raw[5] == 5)))
				{
					hasAc50Or53 = true;
					break;
				}
			}
			Assert(hasAc50Or53, "183d [D-06]: AC50 invalid item slot safely fell back and emitted battle resolution packet");
			BattleManager.ForceClear(cid1);

			// 183e. [A-13] Clover 2x drop multiplier reflected in GetMobDropChancePct
			MallBoxHelper.ClearPlayerState(cid1);
			int basePct = BattleManager.GetMobDropChancePct(p1);
			p1.Inv.AddItem((ushort)34125, 1);
			p1.Inv.onItemUsed(FindSlot(p1, 34125), 0, 1);
			int cloverPct = BattleManager.GetMobDropChancePct(p1);
			Assert(cloverPct >= basePct * 2 || cloverPct == 100,
				"183e [A-13]: 34125 Clover doubled GetMobDropChancePct (" + basePct + " -> " + cloverPct + ")");
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			MallBoxHelper.ClearPlayerState(cid1);
			p1.SetActivePet(prevActivePet, false);
			p1.FillHP();
			p1.FillSP();
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			DrainOutgoingPackets(p1);
		}
	}
	private static ushort FindItemIdBySpecialStatus(PhxItemDat itemDat, byte specialStatus)
	{
		if (itemDat == null) return 0;
		for (int id = 10000; id <= 60000; id++)
		{
			ItemPriceInfo info = ItemDatLoader.Get((ushort)id);
			if (info != null && info.SpecialStatus == specialStatus)
			{
				return (ushort)id;
			}
		}
		return 0;
	}

	public static void T188_Battle_EquipPassives_Sub126FixAndAllOfficialAccessories(Phase4Ctx c)
	{
		Console.WriteLine("[Test 188] sub=126 Fix, Official Accessories (135/140/122/133/134/138/119) & Combat/Forge Passives (160/166/167/169/170/172/181/184/188/189/193/202)");
		Player p1 = c.P1;
		PhxItemDat itemDat = c.ItemDat;
		Affinity origElem = p1.Element;
		IMap origMap = p1.CurMap;
		uint origGold = p1.Gold;
		try
		{
			// 188a. sub=126 (34087 泥菩薩) gives counter chance & wears on counter, NO EXP bonus; sub=127 (25150) keeps 1.5x EXP
			SetTestEquipSlot(p1, 6, 34087, 0);
			byte expSlot;
			double exp126 = EquipmentPassiveHelper.GetEquipExpMultiplier(p1, out expSlot);
			Assert(Math.Abs(exp126 - 1.0) < 0.001 && expSlot == 0,
				"188a 34087 (sub=126) no longer grants EXP multiplier (got " + exp126 + ")");
			double counter126 = EquipmentPassiveHelper.GetPlayerCounterChance(p1);
			Assert(counter126 > 0.0, "188a 34087 (sub=126) grants counter chance (" + counter126 + ")");
			Assert(EquipmentPassiveHelper.ConsumePlayerMudBodhisattvaOnCounter(p1, EquipmentPassiveHelper.MudBodhisattvaCounterWear) &&
				p1[(byte)6].Damage == EquipmentPassiveHelper.MudBodhisattvaCounterWear,
				"188a 34087 wears durability on counter trigger (dmg=" + p1[(byte)6].Damage + ")");

			PetData pet = new PetData();
			pet.Slot = 1;
			pet.NpcID = 14162;
			pet.Name = "TestPet188";
			pet.Level = 30;
			pet.Str = 40;
			pet.Con = 30;
			pet.Agi = 40;
			pet.Element = Affinity.Fire;
			pet.EnsureArrays();
			pet.EquipIds[5] = 34087;
			pet.EquipDamages[5] = 0;
			int petExpIdx;
			Assert(Math.Abs(EquipmentPassiveHelper.GetPetEquipExpMultiplier(pet, out petExpIdx) - 1.0) < 0.001,
				"188a Pet 34087 grants no EXP multiplier");
			Assert(EquipmentPassiveHelper.GetPetCounterChance(pet) > 0.0,
				"188a Pet 34087 grants counter chance");
			Assert(EquipmentPassiveHelper.ConsumePetMudBodhisattvaOnCounter(pet, EquipmentPassiveHelper.MudBodhisattvaCounterWear) &&
				pet.EquipDamages[5] == EquipmentPassiveHelper.MudBodhisattvaCounterWear,
				"188a Pet 34087 wears durability on counter trigger");

			SetTestEquipSlot(p1, 6, 25150, 0);
			double exp127 = EquipmentPassiveHelper.GetEquipExpMultiplier(p1, out expSlot);
			Assert(Math.Abs(exp127 - 1.5) < 0.001 && expSlot == 6,
				"188a 25150 (sub=127) still grants 1.5x EXP");
			SetTestEquipSlot(p1, 6, 0, 0);

			// 188b. sub=135 (25196 / 25202 VIP discount card): equipped undamaged -> 50% off NPC shop, broken -> no discount
			SetTestEquipSlot(p1, 6, 25196, 0);
			Assert(EquipmentPassiveHelper.HasShopDiscountVip(p1), "188b HasShopDiscountVip true for undamaged 25196");
			SetTestEquipSlot(p1, 6, 25196, 100);
			Assert(!EquipmentPassiveHelper.HasShopDiscountVip(p1), "188b HasShopDiscountVip false for broken 25196 (Damage=100)");
			SetTestEquipSlot(p1, 6, 25202, 0);
			Assert(EquipmentPassiveHelper.HasShopDiscountVip(p1), "188b HasShopDiscountVip true for undamaged 25202");

			ushort shopMapId = 0, shopItemId = 0;
			ushort shopGroupId = 0;
			uint shopBuyPrice = 0;
			ushort[] probeMaps = new ushort[] { 12000, 12053, 11006, 12102, 12111, 12807 };
			for (int mi = 0; mi < probeMaps.Length && shopItemId == 0; mi++)
			{
				List<EvShopGroup> shops = EveEventLoader.GetShops(probeMaps[mi]);
				if (shops == null) continue;
				for (int sgIdx = 0; sgIdx < shops.Count && shopItemId == 0; sgIdx++)
				{
					EvShopGroup sg = shops[sgIdx];
					if (sg == null || sg.kind < 2 || sg.clickId == 0 || sg.items == null) continue;
					foreach (KeyValuePair<byte, ushort> ikv in sg.items)
					{
						ushort iid = ikv.Value;
						ItemPriceInfo pi = ItemDatLoader.Get(iid);
						if (pi != null && pi.BuyPrice >= 20u && pi.BuyPrice <= 50000u)
						{
							shopMapId = probeMaps[mi];
							shopGroupId = sg.clickId;
							shopItemId = iid;
							shopBuyPrice = pi.BuyPrice;
							break;
						}
					}
				}
			}
			if (shopItemId != 0)
			{
				Wonderland_Private_Server.ActionCodes.AC27 ac27 = new Wonderland_Private_Server.ActionCodes.AC27();
				p1.CurMap = new GenericMap(shopMapId);
				FieldInfo lastShopFi = typeof(Wonderland_Private_Server.ActionCodes.AC20).GetField("_lastShopGroupId", BindingFlags.Static | BindingFlags.NonPublic);
				object shopDict = lastShopFi.GetValue(null);
				shopDict.GetType().GetProperty("Item").SetValue(shopDict, shopGroupId, new object[] { p1.CharID });
				uint startGold = shopBuyPrice * 4u + 500u;
				p1.SetGold((int)startGold);
				DrainOutgoingPackets(p1);
				DispatchAC27(ac27, p1, new byte[] { 244, 68, 6, 0, 27, 1, 1, (byte)(shopItemId & 0xFF), (byte)((shopItemId >> 8) & 0xFF), 2 });
				List<byte[]> buyPkts = DrainOutgoingPackets(p1);
				uint expectedHalf = (uint)Math.Max(1L, ((long)shopBuyPrice * 2L) / 2L);
				Assert(FindAC27Reply(buyPkts, 1) == 0 && p1.Gold == startGold - expectedHalf,
					"188b Equipped 25202 VIP card applied 50% NPC shop discount");
			}
			SetTestEquipSlot(p1, 6, 0, 0);

			// 188c. sub=140 (25218 捕捉網): +10 capture level range
			Assert(EquipmentPassiveHelper.GetCaptureLevelRangeBonus(p1) == 0, "188c No capture net -> 0 range bonus");
			Assert(BattleManager.CalcCaptureChance(10, 20, 1, 100, false, 0, 0) == 0, "188c Lv.10 cannot catch Lv.20 without net");
			SetTestEquipSlot(p1, 6, 25218, 0);
			int capRange = EquipmentPassiveHelper.GetCaptureLevelRangeBonus(p1);
			Assert(capRange == 10, "188c 25218 grants +10 capture level range");
			Assert(BattleManager.CalcCaptureChance(10, 20, 1, 100, false, 25, capRange) > 0, "188c Lv.10 CAN catch Lv.20 with 25218 (+10 range)");
			Assert(BattleManager.CalcCaptureChance(10, 26, 1, 100, false, 25, capRange) == 0, "188c Lv.10 still cannot catch Lv.26 (>10+5+10)");
			SetTestEquipSlot(p1, 6, 0, 0);

			// 188d. sub=122 (34084 月老的紅絲線) & sub=133 (25195 搶劫口罩)
			pet.Amity = 0;
			pet.EquipIds[5] = 0;
			Assert(BattleManager.ShouldPetFleeOnLowAmity(pet), "188d Pet with Amity=0 flees without 34084");
			pet.EquipIds[5] = 34084;
			pet.EquipDamages[5] = 0;
			Assert(EquipmentPassiveHelper.HasPetNoFleeThread(pet) && !BattleManager.ShouldPetFleeOnLowAmity(pet),
				"188d Pet with 34084 is protected from low-amity betrayal");
			pet.EquipIds[5] = 0;

			int dropBase = BattleManager.GetMobDropChancePct(p1);
			SetTestEquipSlot(p1, 6, 25195, 0);
			int robberyBonus = EquipmentPassiveHelper.GetRobberyMaskDropBonusPct(p1);
			int dropWithMask = BattleManager.GetMobDropChancePct(p1);
			Assert(robberyBonus == 20 && dropWithMask == Math.Min(100, dropBase + 20),
				"188d 25195 Robbery Mask adds +20% mob drop chance (" + dropBase + " -> " + dropWithMask + ")");
			SetTestEquipSlot(p1, 6, 0, 0);

			// 188e. sub=134 (18063 / 18066 通浦): halves HP damage, drains target SP, wears weapon fast
			SetTestEquipSlot(p1, 3, 18063, 0);
			double ratio18063 = EquipmentPassiveHelper.GetPlayerSpDrainWeaponRatio(p1);
			Assert(ratio18063 >= 0.50, "188e 18063 SP-drain ratio >= 0.50 (got " + ratio18063 + ")");
			SetTestEquipSlot(p1, 3, 18066, 0);
			double ratio18066 = EquipmentPassiveHelper.GetPlayerSpDrainWeaponRatio(p1);
			Assert(ratio18066 >= 0.70, "188e 18066 (+1) SP-drain ratio >= 0.70 (got " + ratio18066 + ")");
			pet.EquipIds[2] = 18063;
			pet.EquipDamages[2] = 0;
			Assert(EquipmentPassiveHelper.GetPetSpDrainWeaponRatio(pet) >= 0.50, "188e Pet 18063 SP-drain ratio >= 0.50");
			pet.EquipIds[2] = 0;

			SetTestEquipSlot(p1, 3, 18063, 0);
			p1.FillHP();
			p1.FillSP();
			BattleManager.ForceClear(p1.CharID);
			NpcInfo spMobInfo = new NpcInfo();
			spMobInfo.NpcID = 17001; spMobInfo.Name = "SpTestMob"; spMobInfo.Level = 10;
			spMobInfo.HP = 5000; spMobInfo.SP = 200; spMobInfo.STR = 5; spMobInfo.CON = 1; spMobInfo.AGI = 1;
			List<NpcInfo> spMobList = new List<NpcInfo>();
			spMobList.Add(spMobInfo);
			Assert(BattleManager.StartWildBattle(p1, spMobList, 140), "188e Started wild battle for Tongpu test");
			FieldInfo spSessField = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static);
			object spSessDict = spSessField.GetValue(null);
			object[] spArgs = new object[] { p1.CharID, null };
			Assert((bool)spSessDict.GetType().GetMethod("TryGetValue").Invoke(spSessDict, spArgs) && spArgs[1] != null, "188e Retrieved Tongpu session");
			object spSess = spArgs[1];
			Type spSessType = typeof(BattleManager).GetNestedType("BattleSession", BindingFlags.NonPublic);
			List<Game.Battle.MobFighter> spMobs = (List<Game.Battle.MobFighter>)spSessType.GetField("Mobs").GetValue(spSess);
			Assert(spMobs != null && spMobs.Count > 0, "188e Session has mob");
			Game.Battle.MobFighter spMob = spMobs[0];
			BattleManager.OnPlayerAction(p1, 4, 2, spMob.GridX, spMob.GridY, 10003);
			int guardSp = 20;
			AdvanceBattleQueueToAction(spSess, p1, ref guardSp);
			Assert(spMob.CurSP < 200 && spMob.CurSP >= 0, "188e 18063 drained mob SP (" + spMob.CurSP + "/200)");
			Assert(p1[(byte)3].Damage >= EquipmentPassiveHelper.SpDrainWeaponAttackWear,
				"188e 18063 accelerated weapon durability wear (dmg=" + p1[(byte)3].Damage + ")");
			BattleManager.ForceClear(p1.CharID);
			SetTestEquipSlot(p1, 3, 0, 0);

			// 188f. sub=138 (25210 風敏項鍊 / 25211 極風之戒): Wind-only SPD bonus on Player & Pet
			p1.Element = Affinity.Fire;
			int fireSpdBase = p1.FullSpd;
			SetTestEquipSlot(p1, 6, 25210, 0);
			Assert(EquipmentPassiveHelper.GetPlayerWindSpdBonusPct(p1) == 0 && p1.FullSpd == fireSpdBase,
				"188f Non-Wind player gets no SPD bonus from 25210");
			p1.Element = Affinity.Wind;
			SetTestEquipSlot(p1, 6, 0, 0);
			int windSpdBase = p1.FullSpd;
			SetTestEquipSlot(p1, 6, 25210, 0);
			int windSpd25210 = p1.FullSpd;
			Assert(EquipmentPassiveHelper.GetPlayerWindSpdBonusPct(p1) == 15 && windSpd25210 > windSpdBase,
				"188f Wind player gets SPD bonus from 25210 (" + windSpdBase + " -> " + windSpd25210 + ")");
			SetTestEquipSlot(p1, 6, 25211, 0);
			int windSpd25211 = p1.FullSpd;
			Assert(EquipmentPassiveHelper.GetPlayerWindSpdBonusPct(p1) == 25 && windSpd25211 >= windSpd25210,
				"188f Wind player gets higher SPD bonus from 25211 (" + windSpd25211 + ")");
			SetTestEquipSlot(p1, 6, 0, 0);

			pet.Element = Affinity.Fire;
			int petFireSpd = pet.FullSpd;
			pet.EquipIds[5] = 25210;
			pet.EquipDamages[5] = 0;
			Assert(pet.FullSpd == petFireSpd, "188f Non-Wind pet gets no SPD bonus from 25210");
			pet.Element = Affinity.Wind;
			pet.EquipIds[5] = 0;
			int petWindBase = pet.FullSpd;
			pet.EquipIds[5] = 25210;
			Assert(pet.FullSpd > petWindBase, "188f Wind pet gets SPD bonus from 25210 (" + petWindBase + " -> " + pet.FullSpd + ")");
			pet.EquipIds[5] = 0;

			// 188g. sub=119 (25148 / 25151 防彈衣) ranged reduction & sub=193 (21501 magic vs 21500 physical)
			SetTestEquipSlot(p1, 2, 25148, 0);
			Assert(EquipmentPassiveHelper.GetPlayerDamageReduction(p1, false, Affinity.Normal, true) >= 0.25 &&
				EquipmentPassiveHelper.GetPlayerDamageReduction(p1, false, Affinity.Normal, false) == 0.0,
				"188g 25148 grants 25% ranged reduction only");
			SetTestEquipSlot(p1, 2, 25151, 0);
			Assert(EquipmentPassiveHelper.GetPlayerDamageReduction(p1, false, Affinity.Normal, true) >= 0.40,
				"188g 25151 grants 40% ranged reduction");
			SetTestEquipSlot(p1, 2, 25151, 100);
			Assert(EquipmentPassiveHelper.GetPlayerDamageReduction(p1, false, Affinity.Normal, true) == 0.0,
				"188g Broken 25151 grants 0% ranged reduction");

			SetTestEquipSlot(p1, 2, 21501, 0);
			Assert(EquipmentPassiveHelper.GetPlayerDamageReduction(p1, true) > 0.0 &&
				EquipmentPassiveHelper.GetPlayerDamageReduction(p1, false) == 0.0,
				"188g 21501 grants magic-only reduction (0% physical)");
			SetTestEquipSlot(p1, 2, 21500, 0);
			Assert(EquipmentPassiveHelper.GetPlayerDamageReduction(p1, false) > 0.0 &&
				EquipmentPassiveHelper.GetPlayerDamageReduction(p1, true) == 0.0,
				"188g 21500 grants physical-only reduction (0% magic)");
			SetTestEquipSlot(p1, 2, 0, 0);

			// 188h. sub=166/188 (fire), 169/189 (water), 170 (normal), 167 (bow), 181 (sword/gun), 160 (counter), 172/184 (forge)
			ushort idFireRed = FindItemIdBySpecialStatus(itemDat, 166);
			if (idFireRed == 0) idFireRed = FindItemIdBySpecialStatus(itemDat, 188);
			if (idFireRed != 0)
			{
				SetTestEquipSlot(p1, 2, idFireRed, 0);
				Assert(EquipmentPassiveHelper.GetPlayerDamageReduction(p1, false, Affinity.Fire, false) > 0.0 &&
					EquipmentPassiveHelper.GetPlayerDamageReduction(p1, false, Affinity.Water, false) == 0.0,
					"188h sub=166/188 item " + idFireRed + " reduces Fire damage only");
				SetTestEquipSlot(p1, 2, 0, 0);
			}
			ushort idWaterRed = FindItemIdBySpecialStatus(itemDat, 169);
			if (idWaterRed == 0) idWaterRed = FindItemIdBySpecialStatus(itemDat, 189);
			if (idWaterRed != 0)
			{
				SetTestEquipSlot(p1, 2, idWaterRed, 0);
				Assert(EquipmentPassiveHelper.GetPlayerDamageReduction(p1, false, Affinity.Water, false) > 0.0 &&
					EquipmentPassiveHelper.GetPlayerDamageReduction(p1, false, Affinity.Fire, false) == 0.0,
					"188h sub=169/189 item " + idWaterRed + " reduces Water damage only");
				SetTestEquipSlot(p1, 2, 0, 0);
			}
			ushort idNormRed = FindItemIdBySpecialStatus(itemDat, 170);
			if (idNormRed != 0)
			{
				SetTestEquipSlot(p1, 2, idNormRed, 0);
				Assert(EquipmentPassiveHelper.GetPlayerDamageReduction(p1, false, Affinity.Normal, false) > 0.0 &&
					EquipmentPassiveHelper.GetPlayerDamageReduction(p1, false, Affinity.Fire, false) == 0.0,
					"188h sub=170 item " + idNormRed + " reduces Normal damage only");
				SetTestEquipSlot(p1, 2, 0, 0);
			}
			ushort idBowBoost = FindItemIdBySpecialStatus(itemDat, 167);
			if (idBowBoost != 0)
			{
				SetTestEquipSlot(p1, 2, idBowBoost, 0);
				SetTestEquipSlot(p1, 3, 13038, 0); // Bow (type 4)
				Assert(EquipmentPassiveHelper.GetPlayerWeaponTypeDamageBonus(p1) > 0.0, "188h sub=167 boosts Bow damage");
				SetTestEquipSlot(p1, 3, 11033, 0); // Sword (type 2)
				Assert(EquipmentPassiveHelper.GetPlayerWeaponTypeDamageBonus(p1) == 0.0, "188h sub=167 does not boost Sword");
				SetTestEquipSlot(p1, 2, 0, 0);
				SetTestEquipSlot(p1, 3, 0, 0);
			}
			ushort idSgBoost = FindItemIdBySpecialStatus(itemDat, 181);
			if (idSgBoost != 0)
			{
				SetTestEquipSlot(p1, 2, idSgBoost, 0);
				SetTestEquipSlot(p1, 3, 11033, 0); // Sword (type 2)
				Assert(EquipmentPassiveHelper.GetPlayerWeaponTypeDamageBonus(p1) > 0.0, "188h sub=181 boosts Sword damage");
				SetTestEquipSlot(p1, 3, 13038, 0); // Bow (type 4)
				Assert(EquipmentPassiveHelper.GetPlayerWeaponTypeDamageBonus(p1) == 0.0, "188h sub=181 does not boost Bow");
				SetTestEquipSlot(p1, 2, 0, 0);
				SetTestEquipSlot(p1, 3, 0, 0);
			}
			ushort idCounter160 = FindItemIdBySpecialStatus(itemDat, 160);
			if (idCounter160 != 0)
			{
				SetTestEquipSlot(p1, 3, idCounter160, 0);
				Assert(EquipmentPassiveHelper.GetPlayerCounterChance(p1) >= 0.15, "188h sub=160 grants >=15% counter chance");
				SetTestEquipSlot(p1, 3, 0, 0);
			}
			ushort idForge172 = FindItemIdBySpecialStatus(itemDat, 172);
			if (idForge172 != 0)
			{
				PhxItemInfo fi172 = itemDat.GetItemByID(idForge172);
				if (fi172 != null)
				{
					Equip eq172 = new Equip();
					eq172.CopyFrom(fi172);
					int spdF0 = eq172.SPD;
					eq172.Forge = 4;
					Assert(eq172.SPD >= spdF0 + 2, "188h sub=172 +4 forge grants at least +2 extra SPD");
				}
			}
			ushort idForge184 = FindItemIdBySpecialStatus(itemDat, 184);
			if (idForge184 != 0)
			{
				PhxItemInfo fi184 = itemDat.GetItemByID(idForge184);
				if (fi184 != null)
				{
					Equip eq184 = new Equip();
					eq184.CopyFrom(fi184);
					int sum0 = eq184.HP + eq184.SP + eq184.ATK + eq184.DEF + eq184.MAT + eq184.MDF + eq184.SPD;
					eq184.Forge = 4;
					int sum4 = eq184.HP + eq184.SP + eq184.ATK + eq184.DEF + eq184.MAT + eq184.MDF + eq184.SPD;
					Assert(sum4 > sum0, "188h sub=184 +4 forge boosts native non-zero stats");
				}
			}

			// 188i. sub=202 (23315 數羊手環): anti-sleep ONLY when SewID == 0 (both Player & Pet)
			SetTestEquipSlot(p1, 4, 23315, 0);
			p1[(byte)4].SewID = 0;
			Assert(EquipmentPassiveHelper.HasPlayerAntiSleep(p1), "188i 23315 (SewID=0) grants sleep immunity");
			p1[(byte)4].SewID = 23001;
			Assert(!EquipmentPassiveHelper.HasPlayerAntiSleep(p1), "188i 23315 (SewID!=0) disables sleep immunity");
			SetTestEquipSlot(p1, 4, 0, 0);

			pet.EquipIds[3] = 23315;
			pet.EquipDamages[3] = 0;
			pet.EquipSewIds[3] = 0;
			Assert(EquipmentPassiveHelper.HasPetAntiSleep(pet), "188i Pet 23315 (SewID=0) grants sleep immunity");
			pet.EquipSewIds[3] = 23001;
			Assert(!EquipmentPassiveHelper.HasPetAntiSleep(pet), "188i Pet 23315 (SewID!=0) disables sleep immunity");
			pet.EquipIds[3] = 0;
			pet.EquipSewIds[3] = 0;
		}
		finally
		{
			BattleManager.ForceClear(p1.CharID);
			for (byte s = 1; s <= 6; s++) SetTestEquipSlot(p1, s, 0, 0);
			p1.Element = origElem;
			p1.CurMap = origMap;
			p1.SetGold((int)origGold);
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			DrainOutgoingPackets(p1);
		}
	}

	public static void T204_Battle_ComboOverkillStillFiresAllBlocks(Phase4Ctx c)
	{
		Console.WriteLine("[T204] Simultaneous combo still emits all attacker blocks on lockedPrimary even when hit #1 overkills");
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		ushort prevStr = p1.Str;
		ushort prevAgi = p1.Agi;
		byte prevActivePet = p1.ActivePetSlot;
		try
		{
			BattleManager.ForceClear(cid1);
			p1.CurMap = c.Map;
			ClearAllPets(p1);
			PetData pet = PetHelper.CreateByNpcId(14162, 10);
			p1.AddPet(pet, false);
			p1.SetActivePet(pet.Slot, false);
			p1.FillHP(); p1.FillSP();
			pet.CurHP = pet.FullHP; pet.CurSP = pet.FullSP;

			// High player STR + huge SPD gap vs pet so player hits first and overkills a 50-HP mob
			p1.SetBaseStat((byte)28, (ushort)300);
			p1.SetBaseStat((byte)30, (ushort)200);

			// 204a. Single low-HP mob: Player + Pet still emit 2-block combo AC 50,1 targeting (1,2)
			NpcInfo weakMob = new NpcInfo { NpcID = 14118, Name = "WeakMob", Level = 10, HP = 50, SP = 10, STR = 5, CON = 1, AGI = 1 };
			List<NpcInfo> oneMob = new List<NpcInfo>();
			oneMob.Add(weakMob);
			Assert(BattleManager.StartWildBattle(p1, oneMob, 140), "204a Started 1-mob overkill combo battle");
			DrainOutgoingPackets(p1);

			BattleManager.OnPlayerAction(p1, 4, 2, 1, 2, 10002);
			BattleManager.OnPlayerAction(p1, 3, 2, 1, 2, 10005);
			List<byte[]> out1 = DrainOutgoingPackets(p1);
			byte[] comboPkt1 = out1.Find(delegate(byte[] b) { return b != null && b.Length > 30 && b[4] == 50 && b[5] == 1; });
			Assert(comboPkt1 != null, "204a Emitted multi-block combo AC 50,1 packet despite hit #1 overkill");
			if (comboPkt1 != null)
			{
				int b0Len = comboPkt1[6] | (comboPkt1[7] << 8);
				int b1Off = 6 + 2 + b0Len;
				Assert(b1Off + 2 < comboPkt1.Length, "204a Combo packet contains 2nd attacker block (len=" + comboPkt1.Length + ")");
				if (b1Off + 2 < comboPkt1.Length)
				{
					int b1Len = comboPkt1[b1Off] | (comboPkt1[b1Off + 1] << 8);
					byte b0SrcX = comboPkt1[8];
					byte b1SrcX = comboPkt1[b1Off + 2];
					byte b0DstX = comboPkt1[14];
					byte b0DstY = comboPkt1[15];
					byte b1DstX = comboPkt1[b1Off + 8];
					byte b1DstY = comboPkt1[b1Off + 9];
					Assert(b0SrcX == 4 && b1SrcX == 3 && b0DstX == 1 && b0DstY == 2 && b1DstX == 1 && b1DstY == 2 && comboPkt1.Length == b1Off + 2 + b1Len,
						"204a Both Player(4,2) and Pet(3,2) struck same target (1,2) in single combo packet");
				}
			}
			BattleManager.ForceClear(cid1);

			// 204b. Two mobs: Pet stays locked on Mob1 (1,2) during simultaneous combo instead of retargeting Mob2 (1,3)
			NpcInfo weakMob2 = new NpcInfo { NpcID = 14118, Name = "WeakMob1", Level = 10, HP = 50, SP = 10, STR = 5, CON = 1, AGI = 1 };
			NpcInfo tankMob = new NpcInfo { NpcID = 17001, Name = "TankMob2", Level = 10, HP = 5000, SP = 10, STR = 5, CON = 1, AGI = 1 };
			List<NpcInfo> twoMobs = new List<NpcInfo>();
			twoMobs.Add(weakMob2);
			twoMobs.Add(tankMob);
			Assert(BattleManager.StartWildBattle(p1, twoMobs, 140), "204b Started 2-mob overkill combo battle");
			DrainOutgoingPackets(p1);

			BattleManager.OnPlayerAction(p1, 4, 2, 1, 2, 10002);
			BattleManager.OnPlayerAction(p1, 3, 2, 1, 2, 10005);
			List<byte[]> out2 = DrainOutgoingPackets(p1);
			byte[] comboPkt2 = out2.Find(delegate(byte[] b) { return b != null && b.Length > 30 && b[4] == 50 && b[5] == 1; });
			Assert(comboPkt2 != null, "204b Emitted 2-block combo AC 50,1 packet in 2-mob battle");
			if (comboPkt2 != null)
			{
				int b0Len = comboPkt2[6] | (comboPkt2[7] << 8);
				int b1Off = 6 + 2 + b0Len;
				Assert(b1Off + 9 < comboPkt2.Length, "204b 2nd block present");
				if (b1Off + 9 < comboPkt2.Length)
				{
					byte b0DstX = comboPkt2[14];
					byte b0DstY = comboPkt2[15];
					byte b1DstX = comboPkt2[b1Off + 8];
					byte b1DstY = comboPkt2[b1Off + 9];
					Assert(b0DstX == 1 && b0DstY == 2 && b1DstX == 1 && b1DstY == 2,
						"204b Both combo blocks stayed locked on Mob1 (1,2) (b1Dst=(" + b1DstX + "," + b1DstY + "))");
				}
			}
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			p1.SetBaseStat((byte)28, prevStr);
			p1.SetBaseStat((byte)30, prevAgi);
			p1.SetActivePet(prevActivePet, false);
			ClearAllPets(p1);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T205_Battle_SkillDamageMultiplierScaleCapAndAoeAttenuation(Phase4Ctx c)
	{
		Console.WriteLine("[T205] BattleManager.CalcSkillDamageMultiplier (Power*Scale, 2.50 Cap, Large AoE Attenuation & Combo Immunity)");
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		ushort prevStr = p1.Str;
		ushort prevInt = p1.Int;
		try
		{
			BattleManager.ForceClear(cid1);

			// 205a. Null / basic attack (SpCost == 0) returns 1.0
			Assert(Math.Abs(BattleManager.CalcSkillDamageMultiplier(null, 10, 1) - 1.0) < 1e-9,
				"205a null skill returns 1.0");
			SkillInfo basicSk = new SkillInfo { SkillID = 10001, SpCost = 0, Power = 10.0, Scale = 1.2 };
			Assert(Math.Abs(BattleManager.CalcSkillDamageMultiplier(basicSk, 10) - 1.0) < 1e-9,
				"205a SpCost==0 basic attack returns 1.0 (2-param overload)");

			// 205b. Magic skills incorporate Scale, significantly exceeding old formula and aligning with same-tier physical
			ushort[] magicIds = new ushort[] { 25143, 25275, 15154 };
			for (int i = 0; i < magicIds.Length; i++)
			{
				SkillInfo msk = SkillDatLoader.Get(magicIds[i]);
				Assert(msk != null && msk.SpCost > 0, "205b Loaded magic skill " + magicIds[i]);
				double oldMult = 1.0 + Math.Min(1.5, Math.Max(0.15, msk.Power * 0.08)) + (10 - 1) * 0.05;
				double newMult = BattleManager.CalcSkillDamageMultiplier(msk, 10, 1);
				Assert(newMult > oldMult + 0.15,
					"205b Magic skill " + magicIds[i] + " new mult (" + newMult.ToString("0.###") + ") significantly exceeds old (" + oldMult.ToString("0.###") + ")");
			}

			// 205c. High-tier physical skills no longer hit flat 1.5 cap at Power=18.75
			SkillInfo sk25268 = SkillDatLoader.Get(25268); // 斷罪聖擊 (pow=24)
			SkillInfo sk25200 = SkillDatLoader.Get(25200); // 狂狼雷怒 (pow=22)
			SkillInfo sk25135 = SkillDatLoader.Get(25135); // 紅炎狂龍破 (pow=19.6)
			Assert(sk25268 != null && sk25200 != null && sk25135 != null, "205c Loaded high-tier physical skills 25268/25200/25135");
			double m25268 = BattleManager.CalcSkillDamageMultiplier(sk25268, 10, 1);
			double m25200 = BattleManager.CalcSkillDamageMultiplier(sk25200, 10, 1);
			double m25135 = BattleManager.CalcSkillDamageMultiplier(sk25135, 10, 1);
			Assert(m25268 > m25200 && m25200 > m25135,
				"205c High-tier physical differentiation holds: 25268 (" + m25268.ToString("0.###") + ") > 25200 (" + m25200.ToString("0.###") + ") > 25135 (" + m25135.ToString("0.###") + ")");

			SkillInfo sk11012 = SkillDatLoader.Get(11012); // 真˙分身斬
			SkillInfo sk15130 = SkillDatLoader.Get(15130); // 影殺˙改
			Assert(sk11012 != null && sk15130 != null, "205c Loaded 11012 and 15130");
			double m11012 = BattleManager.CalcSkillDamageMultiplier(sk11012, 10, 1);
			double m15130 = BattleManager.CalcSkillDamageMultiplier(sk15130, 10, 1);
			Assert(m11012 > m15130,
				"205c 11012 (" + m11012.ToString("0.###") + ") > 15130 (" + m15130.ToString("0.###") + ")");

			// Cap & NaN/Infinity guards
			SkillInfo extremeSk = new SkillInfo { SkillID = 65001, SpCost = 50, Power = 100.0, Scale = 2.0 };
			Assert(Math.Abs(BattleManager.CalcSkillDamageMultiplier(extremeSk, 1, 1) - 3.50) < 1e-9,
				"205c Extreme Power*Scale caps powerBonus at 2.50 (Lv.1 mult == 3.50)");
			SkillInfo nanSk = new SkillInfo { SkillID = 65002, SpCost = 50, Power = double.NaN, Scale = double.PositiveInfinity };
			Assert(Math.Abs(BattleManager.CalcSkillDamageMultiplier(nanSk, 1, 1) - 1.15) < 1e-9,
				"205c NaN/Infinity Power/Scale safely floors powerBonus at 0.15 (Lv.1 mult == 1.15)");

			// 205d. Official area-coeff attenuation: 1 -> 1.40/1.40, 2 -> 0.85/1.40, 3..4 -> 0.60/1.40, 5 -> 0.50/1.40, 6+ -> 0.45/1.40
			SkillInfo aoeSk = new SkillInfo { SkillID = 65003, SpCost = 60, Power = 12.0, Scale = 1.0, EffectType = 2, TargetCount = 8 };
			double t1 = BattleManager.CalcSkillDamageMultiplier(aoeSk, 5, 1);
			double t2 = BattleManager.CalcSkillDamageMultiplier(aoeSk, 5, 2);
			double t3 = BattleManager.CalcSkillDamageMultiplier(aoeSk, 5, 3);
			double t4 = BattleManager.CalcSkillDamageMultiplier(aoeSk, 5, 4);
			double t5 = BattleManager.CalcSkillDamageMultiplier(aoeSk, 5, 5);
			double t6 = BattleManager.CalcSkillDamageMultiplier(aoeSk, 5, 6);
			double t8 = BattleManager.CalcSkillDamageMultiplier(aoeSk, 5, 8);
			Assert(Math.Abs(t2 - t1 * (0.85 / 1.40)) < 1e-9, "205d Target 2 applies 0.85/1.40 attenuation");
			Assert(Math.Abs(t3 - t1 * (0.60 / 1.40)) < 1e-9 && Math.Abs(t4 - t1 * (0.60 / 1.40)) < 1e-9, "205d Targets 3..4 apply 0.60/1.40 attenuation");
			Assert(Math.Abs(t5 - t1 * (0.50 / 1.40)) < 1e-9, "205d Target 5 applies 0.50/1.40 attenuation");
			Assert(Math.Abs(t6 - t1 * (0.45 / 1.40)) < 1e-9 && Math.Abs(t8 - t1 * (0.45 / 1.40)) < 1e-9, "205d Targets 6+ apply 0.45/1.40 attenuation");

			// 205e. In-battle BuildOffensiveAttackBlock: lockedPrimary (combo single target) keeps 1.0x vs 6-target AoE 0.85x
			p1.CurMap = c.Map;
			p1.SetBaseStat((byte)29, (ushort)200); // INT
			p1.FillHP(); p1.FillSP();
			List<NpcInfo> sixMobs = new List<NpcInfo>();
			for (int i = 0; i < 6; i++)
			{
				sixMobs.Add(new NpcInfo { NpcID = 17001, Name = "AoeDummy" + i, Level = 10, HP = 50000, SP = 10, STR = 5, CON = 5, INT = 5, WIS = 5, AGI = 1 });
			}
			Assert(BattleManager.StartWildBattle(p1, sixMobs, 140), "205e Started 6-mob battle for AoE vs lockedPrimary check");
			DrainOutgoingPackets(p1);

			object sessDict = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
			object[] tArgs = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, tArgs) && tArgs[1] != null, "205e Retrieved BattleSession");
			object sess = tArgs[1];
			System.Collections.IList sessMobs = (System.Collections.IList)sess.GetType().GetField("Mobs").GetValue(sess);
			// StartWildBattle places up to 5 front-row mobs; add a 6th back-row mob so AoE actually hits 6 targets (0.85x)
			if (sessMobs.Count < 6)
			{
				Game.Battle.MobFighter mob6 = new Game.Battle.MobFighter(17001, "AoeDummy5", 10, 50000, 10, 5, 5, 5, 5, 1, (byte)0);
				mob6.GridX = 0;
				mob6.GridY = 2;
				sessMobs.Add(mob6);
			}
			Game.Battle.MobFighter mob0 = (Game.Battle.MobFighter)sessMobs[0];

			MethodInfo buildOffMi = typeof(BattleManager).GetMethod("BuildOffensiveAttackBlock", BindingFlags.NonPublic | BindingFlags.Static);
			Assert(buildOffMi != null, "205e Found BuildOffensiveAttackBlock");

			long sumAoe6 = 0;
			long sumLocked1 = 0;
			for (int sample = 0; sample < 120; sample++)
			{
				for (int m = 0; m < sessMobs.Count; m++) ((Game.Battle.MobFighter)sessMobs[m]).CurHP = 50000;
				buildOffMi.Invoke(null, new object[]
				{
					sess, (byte)4, (byte)2, mob0.GridX, mob0.GridY, (ushort)65003,
					500, 500, Affinity.Normal, aoeSk, 5, 1.0, null, "T205Aoe",
					RebornJob.none, 0.0, 1.0, 0.0, 0, false, false, 0.0
				});
				sumAoe6 += (50000 - mob0.CurHP);

				for (int m = 0; m < sessMobs.Count; m++) ((Game.Battle.MobFighter)sessMobs[m]).CurHP = 50000;
				buildOffMi.Invoke(null, new object[]
				{
					sess, (byte)4, (byte)2, mob0.GridX, mob0.GridY, (ushort)65003,
					500, 500, Affinity.Normal, aoeSk, 5, 1.0, mob0, "T205Locked",
					RebornJob.none, 0.0, 1.0, 0.0, 0, false, false, 0.0
				});
				sumLocked1 += (50000 - mob0.CurHP);
			}
			Assert(sumAoe6 > 0 && sumLocked1 > (long)(sumAoe6 * 1.10),
				"205e Combo lockedPrimary (1 target) unattenuated vs 6-target AoE 0.85x (locked=" + sumLocked1 + ", aoe6=" + sumAoe6 + ")");
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			p1.SetBaseStat((byte)28, prevStr);
			p1.SetBaseStat((byte)29, prevInt);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T211_Battle_OfficialDamageFormulaAndRangedFixedDamage(Phase4Ctx c)
	{
		Console.WriteLine("[T211] Official WLO Battle Damage Formula, Ranged Fixed Damage, Priest Passive, Defend -70% & Fire 3-Buff Rules");
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		byte prevActivePet = p1.ActivePetSlot;
		ushort prevStr = p1.Str;
		ushort prevInt = p1.Int;
		PetData rangedPet = null;
		try
		{
			BattleManager.ForceClear(cid1);

			// 211a. Single-target physical ATK >= DEF vs ATK < DEF (0.179 break-defense margin)
			bool critTmp;
			long sumHighAtk = 0;
			long sumLowAtk = 0;
			const int samples = 40;
			for (int i = 0; i < samples; i++)
			{
				// ATK=500, DEF=300 => 500*1.40 - 300*0.98 = 700 - 294 = 406 (±5)
				sumHighAtk += BattleManager.CalcOfficialDamage(
					500, 300, 100, Affinity.Normal, Affinity.Normal, false,
					0.0, 1.0, 1, 10001, false, RebornJob.none, RebornJob.none, false,
					0.0, 1.0, 0.0, 0.0, false, false, 0, out critTmp);
				// ATK=300, DEF=500 => 300*1.40 - (300*0.98 + 200*0.179) = 420 - 329.8 = 90.2 (±5)
				sumLowAtk += BattleManager.CalcOfficialDamage(
					300, 500, 100, Affinity.Normal, Affinity.Normal, false,
					0.0, 1.0, 1, 10001, false, RebornJob.none, RebornJob.none, false,
					0.0, 1.0, 0.0, 0.0, false, false, 0, out critTmp);
			}
			double avgHighAtk = (double)sumHighAtk / (double)samples;
			double avgLowAtk = (double)sumLowAtk / (double)samples;
			Assert(avgHighAtk >= 398.0 && avgHighAtk <= 414.0,
				"211a: Single phys ATK>=DEF expected ~406 (got " + avgHighAtk.ToString("0.0") + ")");
			Assert(avgLowAtk >= 82.0 && avgLowAtk <= 98.0,
				"211a: Single phys ATK<DEF (0.179 margin) expected ~90.2 (got " + avgLowAtk.ToString("0.0") + ")");

			// 211b. Single-target magic uses max(DEF, MDEF), multi-target magic uses (DEF+MDEF)/2, plus 1/2/3/6 area coeffs
			Assert(Math.Abs(BattleManager.GetOfficialAreaCoeff(1, 0) - 1.40) < 1e-9, "211b: AreaCoeff(1)=1.40");
			Assert(Math.Abs(BattleManager.GetOfficialAreaCoeff(2, 0) - 0.85) < 1e-9, "211b: AreaCoeff(2)=0.85");
			Assert(Math.Abs(BattleManager.GetOfficialAreaCoeff(3, 0) - 0.60) < 1e-9, "211b: AreaCoeff(3)=0.60");
			Assert(Math.Abs(BattleManager.GetOfficialAreaCoeff(6, 0) - 0.45) < 1e-9, "211b: AreaCoeff(6)=0.45");
			Assert(Math.Abs(BattleManager.GetOfficialAreaCoeff(3, 11041) - 0.515) < 1e-9, "211b: AreaCoeff(11041)=0.515");

			long sumSingleMagDefHigh = 0;
			long sumSingleMagBothHigh = 0;
			long sumMulti2Mag = 0;
			long sumMulti3Mag = 0;
			long sumMulti6Mag = 0;
			for (int i = 0; i < samples; i++)
			{
				// Single magic: DEF=400, MDEF=100 => max(400,100)=400 -> 600*1.40 - 400*0.98 = 448
				sumSingleMagDefHigh += BattleManager.CalcOfficialDamage(
					600, 400, 100, Affinity.Normal, Affinity.Normal, false,
					0.0, 1.0, 1, 11005, false, RebornJob.none, RebornJob.none, true,
					0.0, 1.0, 0.0, 0.0, false, false, 0, out critTmp);
				// Single magic: DEF=100, MDEF=400 => max(100,400)=400 -> ~448
				sumSingleMagBothHigh += BattleManager.CalcOfficialDamage(
					600, 100, 400, Affinity.Normal, Affinity.Normal, false,
					0.0, 1.0, 1, 11005, false, RebornJob.none, RebornJob.none, true,
					0.0, 1.0, 0.0, 0.0, false, false, 0, out critTmp);
				// 2-target magic: DEF=400, MDEF=100 => avg=250, area=0.85, defScale=0.85/1.40
				sumMulti2Mag += BattleManager.CalcOfficialDamage(
					600, 400, 100, Affinity.Normal, Affinity.Normal, false,
					0.0, 1.0, 2, 15094, false, RebornJob.none, RebornJob.none, true,
					0.0, 1.0, 0.0, 0.0, false, false, 0, out critTmp);
				// 3-target magic: area=0.60
				sumMulti3Mag += BattleManager.CalcOfficialDamage(
					600, 400, 100, Affinity.Normal, Affinity.Normal, false,
					0.0, 1.0, 3, 15094, false, RebornJob.none, RebornJob.none, true,
					0.0, 1.0, 0.0, 0.0, false, false, 0, out critTmp);
				// 6-target magic: area=0.45
				sumMulti6Mag += BattleManager.CalcOfficialDamage(
					600, 400, 100, Affinity.Normal, Affinity.Normal, false,
					0.0, 1.0, 6, 15094, false, RebornJob.none, RebornJob.none, true,
					0.0, 1.0, 0.0, 0.0, false, false, 0, out critTmp);
			}
			double avgSingleMag1 = (double)sumSingleMagDefHigh / (double)samples;
			double avgSingleMag2 = (double)sumSingleMagBothHigh / (double)samples;
			double avgMulti2 = (double)sumMulti2Mag / (double)samples;
			double avgMulti3 = (double)sumMulti3Mag / (double)samples;
			double avgMulti6 = (double)sumMulti6Mag / (double)samples;
			Assert(avgSingleMag1 >= 440.0 && avgSingleMag1 <= 456.0 && Math.Abs(avgSingleMag1 - avgSingleMag2) <= 10.0,
				"211b: Single magic uses max(DEF,MDEF) ~448 (def400=" + avgSingleMag1.ToString("0.0") + ", mdef400=" + avgSingleMag2.ToString("0.0") + ")");
			Assert(avgSingleMag1 > avgMulti2 && avgMulti2 > avgMulti3 && avgMulti3 > avgMulti6,
				"211b: Multi-target magic decays 1>2>3>6 (" + avgSingleMag1.ToString("0.0") + " > " + avgMulti2.ToString("0.0") + " > " + avgMulti3.ToString("0.0") + " > " + avgMulti6.ToString("0.0") + ")");

			// 211c. Priest passive: MDEF * 0.5 added to effective physical DEF
			long sumVsNone = 0;
			long sumVsPriest = 0;
			for (int i = 0; i < samples; i++)
			{
				// DEF=100, MDEF=400 => none effPhysDef=100 (dmg ~742), Priest effPhysDef=300 (dmg ~546 * 0.95 = ~519)
				sumVsNone += BattleManager.CalcOfficialDamage(
					600, 100, 400, Affinity.Normal, Affinity.Normal, false,
					0.0, 1.0, 1, 10001, false, RebornJob.none, RebornJob.none, false,
					0.0, 1.0, 0.0, 0.0, false, false, 0, out critTmp);
				sumVsPriest += BattleManager.CalcOfficialDamage(
					600, 100, 400, Affinity.Normal, Affinity.Normal, false,
					0.0, 1.0, 1, 10001, false, RebornJob.none, RebornJob.Priest, false,
					0.0, 1.0, 0.0, 0.0, false, false, 0, out critTmp);
			}
			double avgVsNone = (double)sumVsNone / (double)samples;
			double avgVsPriest = (double)sumVsPriest / (double)samples;
			Assert(avgVsNone - avgVsPriest > 180.0,
				"211c: Priest MDEF*0.5 physical DEF passive lowers dmg by >180 (none=" + avgVsNone.ToString("0.0") + ", priest=" + avgVsPriest.ToString("0.0") + ")");

			// 211d. Defend (-70%) reduces melee, while 20038 (450) & 13069 (420) fixed dmg fully penetrate Defend & DEF
			long sumMeleeOpen = 0;
			long sumMeleeDef = 0;
			long sumRocketDef = 0;
			long sumBowDef = 0;
			int fixed20038 = BattleManager.CalcRangedWeaponFixedDamage(20038);
			int fixed13069 = BattleManager.CalcRangedWeaponFixedDamage(13069);
			for (int i = 0; i < samples; i++)
			{
				sumMeleeOpen += BattleManager.CalcOfficialDamage(
					500, 100, 100, Affinity.Normal, Affinity.Normal, false,
					0.0, 1.0, 1, 10002, false, RebornJob.none, RebornJob.none, false,
					0.0, 1.0, 0.0, 0.0, false, false, 0, out critTmp);
				sumMeleeDef += BattleManager.CalcOfficialDamage(
					500, 100, 100, Affinity.Normal, Affinity.Normal, true,
					0.0, 1.0, 1, 10002, false, RebornJob.none, RebornJob.none, false,
					0.0, 1.0, 0.0, 0.0, false, false, 0, out critTmp);
				// Very high DEF=2000 + Defend=true + element disadvantage (Fire vs Water 0.7x): fixed dmg must still fully penetrate!
				sumRocketDef += BattleManager.CalcOfficialDamage(
					100, 2000, 2000, Affinity.Fire, Affinity.Water, true,
					0.0, 1.0, 1, 10026, false, RebornJob.none, RebornJob.none, false,
					0.0, 1.0, 0.0, 0.0, false, false, fixed20038, out critTmp);
				sumBowDef += BattleManager.CalcOfficialDamage(
					100, 2000, 2000, Affinity.Fire, Affinity.Water, true,
					0.0, 1.0, 1, 10006, false, RebornJob.none, RebornJob.none, false,
					0.0, 1.0, 0.0, 0.0, false, false, fixed13069, out critTmp);
			}
			double avgMeleeOpen = (double)sumMeleeOpen / (double)samples;
			double avgMeleeDef = (double)sumMeleeDef / (double)samples;
			double avgRocketDef = (double)sumRocketDef / (double)samples;
			double avgBowDef = (double)sumBowDef / (double)samples;
			double defendRatio = avgMeleeDef / avgMeleeOpen;
			Assert(defendRatio >= 0.27 && defendRatio <= 0.33,
				"211d: Defend reduces melee to ~30% (-70%) (ratio=" + defendRatio.ToString("0.###") + ", open=" + avgMeleeOpen.ToString("0.0") + ", def=" + avgMeleeDef.ToString("0.0") + ")");
			Assert(avgRocketDef >= 445.0 && avgRocketDef <= 460.0,
				"211d: 20038 Rocket 450 fixed dmg penetrates DEF & Defend (got " + avgRocketDef.ToString("0.0") + ")");
			Assert(avgBowDef >= 415.0 && avgBowDef <= 430.0,
				"211d: 13069 Bow 420 fixed dmg penetrates DEF & Defend (got " + avgBowDef.ToString("0.0") + ")");

			// 211e. CalcRangedWeaponFixedDamage exact values & forge/socket invariance
			Assert(BattleManager.CalcRangedWeaponFixedDamage(13041) == 130, "211e: 13041=130 (got " + BattleManager.CalcRangedWeaponFixedDamage(13041) + ")");
			Assert(BattleManager.CalcRangedWeaponFixedDamage(13043) == 180, "211e: 13043=180 (got " + BattleManager.CalcRangedWeaponFixedDamage(13043) + ")");
			Assert(fixed13069 == 420, "211e: 13069=420 (got " + fixed13069 + ")");
			Assert(BattleManager.CalcRangedWeaponFixedDamage(13075) == 550, "211e: 13075=550 excluding MaxHP (got " + BattleManager.CalcRangedWeaponFixedDamage(13075) + ")");
			Assert(BattleManager.CalcRangedWeaponFixedDamage(20031) == 100, "211e: 20031=100 (got " + BattleManager.CalcRangedWeaponFixedDamage(20031) + ")");
			Assert(BattleManager.CalcRangedWeaponFixedDamage(20037) == 400, "211e: 20037=400 (got " + BattleManager.CalcRangedWeaponFixedDamage(20037) + ")");
			Assert(fixed20038 == 450, "211e: 20038=450 (got " + fixed20038 + ")");
			Assert(BattleManager.CalcRangedWeaponFixedDamage(20048) == 750, "211e: 20048=750 (got " + BattleManager.CalcRangedWeaponFixedDamage(20048) + ")");
			Assert(BattleManager.CalcRangedWeaponFixedDamage(11031) == 0, "211e: 11031 melee=0 (got " + BattleManager.CalcRangedWeaponFixedDamage(11031) + ")");

			PhxItemInfo info20038 = c.ItemDat.GetItemByID(20038);
			Assert(info20038 != null && info20038.ItemID == 20038, "211e: Loaded 20038 from ItemDat");
			Item forgedRocket = new Item();
			forgedRocket.CopyFrom(info20038);
			forgedRocket.Forge = 10;
			forgedRocket.SocketID = 61022;
			p1.Wear(3, forgedRocket);
			Assert(BattleManager.CalcRangedWeaponFixedDamage(p1[(byte)3].ItemID) == 450,
				"211e: Forge+10 and SocketID=61022 do not alter ranged fixed dmg (450)");
			p1.unWear(3);

			// 211f. Fire 3-buff verification (15189 HotFire 3.0x, 15171 FireCondense 2.0x, 11072 AtkBuff 1.3x)
			p1.CurMap = c.Map;
			p1.SetActivePet(0, false);
			p1.FillHP(); p1.FillSP();
			p1.SetBaseStat((byte)28, (ushort)120);
			p1.SetBaseStat((byte)29, (ushort)120);
			List<NpcInfo> fireMobs = new List<NpcInfo>();
			fireMobs.Add(new NpcInfo { NpcID = 17944, Name = "OfficialDummy", Level = 10, HP = 50000, SP = 30, STR = 5, CON = 10, INT = 5, WIS = 5, AGI = 5 });
			Assert(BattleManager.StartWildBattle(p1, fireMobs, 140), "211f: Started battle");

			object sessDict = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
			object[] tArgs = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, tArgs) && tArgs[1] != null, "211f: Retrieved session");
			object sess = tArgs[1];
			System.Collections.IList parts = (System.Collections.IList)sess.GetType().GetField("Participants").GetValue(sess);
			object part0 = parts[0];
			MethodInfo execBuffMi = typeof(BattleManager).GetMethod("ExecuteAllyBuffSkill", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo getMultCoreMi = typeof(BattleManager).GetMethod("GetParticipantAtkBuffMultiplierCore", BindingFlags.NonPublic | BindingFlags.Static);
			Assert(execBuffMi != null && getMultCoreMi != null, "211f: Found ExecuteAllyBuffSkill & GetParticipantAtkBuffMultiplierCore");

			SkillInfo skHotFire = SkillDatLoader.Get(15189);
			SkillInfo skCondense = SkillDatLoader.Get(15171);
			SkillInfo skAtkBuff = SkillDatLoader.Get(11072);
			SkillInfo skFireball = SkillDatLoader.Get(11005); // Magic skill
			SkillInfo skArrowRain = SkillDatLoader.Get(11041); // Arrow Rain

			// Apply 15171 Fire Condense only -> 2.0x for magic & melee, 1.0x for bow/rocket basic & 11041 arrow rain
			execBuffMi.Invoke(null, new object[] { sess, part0, false, (byte)4, (byte)2, (ushort)15171, skCondense, "T211Cond" });
			double condMagic = (double)getMultCoreMi.Invoke(null, new object[] { part0, false, skFireball, (ushort)11005, (ushort)0 });
			double condMelee = (double)getMultCoreMi.Invoke(null, new object[] { part0, false, null, (ushort)10002, (ushort)0 });
			double condBow = (double)getMultCoreMi.Invoke(null, new object[] { part0, false, null, (ushort)10006, (ushort)13069 });
			double condRocket = (double)getMultCoreMi.Invoke(null, new object[] { part0, false, null, (ushort)10026, (ushort)20038 });
			double condArrowRain = (double)getMultCoreMi.Invoke(null, new object[] { part0, false, skArrowRain, (ushort)11041, (ushort)13069 });
			Assert(Math.Abs(condMagic - 2.0) < 1e-6 && Math.Abs(condMelee - 2.0) < 1e-6,
				"211f: 15171 Fire Condense applies 2.0x to magic (" + condMagic + ") and melee (" + condMelee + ")");
			Assert(Math.Abs(condBow - 1.0) < 1e-6 && Math.Abs(condRocket - 1.0) < 1e-6 && Math.Abs(condArrowRain - 1.0) < 1e-6,
				"211f: 15171 Fire Condense excludes bow/rocket/arrow-rain (" + condBow + "/" + condRocket + "/" + condArrowRain + ")");

			// Apply 15189 Hot Fire on top of 15171 -> 3.0x (no stacking) for magic & melee, still 1.0x for bow/rocket/arrow-rain
			execBuffMi.Invoke(null, new object[] { sess, part0, false, (byte)4, (byte)2, (ushort)15189, skHotFire, "T211Hot" });
			double hotMagic = (double)getMultCoreMi.Invoke(null, new object[] { part0, false, skFireball, (ushort)11005, (ushort)0 });
			double hotMelee = (double)getMultCoreMi.Invoke(null, new object[] { part0, false, null, (ushort)10002, (ushort)0 });
			double hotBow = (double)getMultCoreMi.Invoke(null, new object[] { part0, false, null, (ushort)10006, (ushort)13069 });
			double hotArrowRain = (double)getMultCoreMi.Invoke(null, new object[] { part0, false, skArrowRain, (ushort)11041, (ushort)13069 });
			Assert(Math.Abs(hotMagic - 3.0) < 1e-6 && Math.Abs(hotMelee - 3.0) < 1e-6,
				"211f: 15189 Hot Fire applies 3.0x (non-stacking) to magic (" + hotMagic + ") and melee (" + hotMelee + ")");
			Assert(Math.Abs(hotBow - 1.0) < 1e-6 && Math.Abs(hotArrowRain - 1.0) < 1e-6,
				"211f: 15189 Hot Fire excludes bow (" + hotBow + ") and arrow-rain (" + hotArrowRain + ")");

			// Apply 11072 General ATK Buff -> bow/rocket/arrow-rain now receive 1.30x
			execBuffMi.Invoke(null, new object[] { sess, part0, false, (byte)4, (byte)2, (ushort)11072, skAtkBuff, "T211Atk" });
			double atkBow = (double)getMultCoreMi.Invoke(null, new object[] { part0, false, null, (ushort)10006, (ushort)13069 });
			double atkRocket = (double)getMultCoreMi.Invoke(null, new object[] { part0, false, null, (ushort)10026, (ushort)20038 });
			double atkArrowRain = (double)getMultCoreMi.Invoke(null, new object[] { part0, false, skArrowRain, (ushort)11041, (ushort)13069 });
			Assert(Math.Abs(atkBow - 1.30) < 1e-6 && Math.Abs(atkRocket - 1.30) < 1e-6 && Math.Abs(atkArrowRain - 1.30) < 1e-6,
				"211f: 11072 applies 1.30x to bow (" + atkBow + "), rocket (" + atkRocket + ") and arrow-rain (" + atkArrowRain + ")");

			// 211g. Pet equipping ranged weapon 20048 (750 fixed dmg) applies fixed dmg & scales with crit
			BattleManager.ForceClear(cid1);
			rangedPet = PetHelper.CreateByNpcId(14162);
			Assert(rangedPet != null, "211g: Created test pet 14162");
			rangedPet.SetEquip(3, 20048, 0, 0, 0, 0, 0);
			rangedPet.RecalcEquipBonuses(c.ItemDat);
			rangedPet.CurHP = rangedPet.FullHP;
			rangedPet.CurSP = rangedPet.FullSP;
			Assert(p1.AddPet(rangedPet, false), "211g: Added test pet 14162");
			p1.SetActivePet(rangedPet.Slot, false);

			List<NpcInfo> tankMobs = new List<NpcInfo>();
			tankMobs.Add(new NpcInfo { NpcID = 17945, Name = "HighDefTank", Level = 100, HP = 50000, SP = 30, STR = 5, CON = 2000, INT = 5, WIS = 2000, AGI = 5 });
			Assert(BattleManager.StartWildBattle(p1, tankMobs, 140), "211g: Started pet ranged battle");
			object[] tArgs2 = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, tArgs2) && tArgs2[1] != null, "211g: Retrieved pet battle session");
			object sess2 = tArgs2[1];
			System.Collections.IList parts2 = (System.Collections.IList)sess2.GetType().GetField("Participants").GetValue(sess2);
			object part20 = parts2[0];
			System.Collections.IList mobs2 = (System.Collections.IList)sess2.GetType().GetField("Mobs").GetValue(sess2);
			Game.Battle.MobFighter tankMob = (Game.Battle.MobFighter)mobs2[0];

			Type ptType = typeof(BattleManager).GetNestedType("PendingTurn", BindingFlags.NonPublic);
			object petTurn = Activator.CreateInstance(ptType);
			ptType.GetField("ActorIndex").SetValue(petTurn, -1);
			ptType.GetField("ParticipantIndex").SetValue(petTurn, 0);
			ptType.GetField("DstX").SetValue(petTurn, tankMob.GridX);
			ptType.GetField("DstY").SetValue(petTurn, tankMob.GridY);
			ptType.GetField("SkillId").SetValue(petTurn, BattleManager.ResolvePetBasicAttackSkill(rangedPet));

			MethodInfo execPetMi = typeof(BattleManager).GetMethod("ExecuteParticipantPetTurn", BindingFlags.NonPublic | BindingFlags.Static);
			int hpBeforePetHit = tankMob.CurHP;
			execPetMi.Invoke(null, new object[] { sess2, part20, rangedPet, petTurn });
			int petHitDmg = hpBeforePetHit - tankMob.CurHP;
			Assert(petHitDmg >= 745,
				"211g: Pet with 20048 dealt >=745 ranged fixed dmg through high DEF (got " + petHitDmg + ")");

			// Verify ranged fixed damage also multiplies on crit (e.g. 2.0x crit on 750 fixed -> ~1500)
			int critHitCount = 0;
			long critHitSum = 0;
			int normHitCount = 0;
			long normHitSum = 0;
			for (int i = 0; i < 120; i++)
			{
				bool isC;
				int d = BattleManager.CalcOfficialDamage(
					100, 3000, 3000, Affinity.Normal, Affinity.Normal, true,
					0.0, 1.0, 1, 10007, false, RebornJob.none, RebornJob.none, false,
					0.50, 2.0, 0.0, 0.0, false, false, 750, out isC);
				if (isC) { critHitCount++; critHitSum += d; }
				else { normHitCount++; normHitSum += d; }
			}
			Assert(critHitCount > 0 && normHitCount > 0, "211g: Ranged 50% crit produced both crit & non-crit");
			double rangedCritAvg = (double)critHitSum / (double)critHitCount;
			double rangedNormAvg = (double)normHitSum / (double)normHitCount;
			Assert(rangedCritAvg >= 1480.0 && rangedNormAvg >= 740.0 && rangedNormAvg <= 765.0,
				"211g: Ranged 750 fixed dmg doubles on 2.0x crit (critAvg=" + rangedCritAvg.ToString("0.0") + ", normAvg=" + rangedNormAvg.ToString("0.0") + ")");
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			p1.unWear(3);
			p1.SetBaseStat((byte)28, prevStr);
			p1.SetBaseStat((byte)29, prevInt);
			p1.SetActivePet(prevActivePet, false);
			p1.FillHP();
			p1.FillSP();
			DrainOutgoingPackets(p1);
		}
	}

	private static void SetTestEquipSlotFromDat(Player p, PhxItemDat itemDat, byte slot, ushort itemId, byte dmg, ushort socketId)
	{
		if (p == null) return;
		p[slot].Clear();
		if (itemId != 0)
		{
			PhxItemInfo pi = (itemDat != null) ? itemDat.GetItemByID(itemId) : null;
			if (pi == null)
			{
				pi = new PhxItemInfo();
				pi.ItemID = itemId;
			}
			p[slot].CopyFrom(pi);
			p[slot].Damage = dmg;
			p[slot].SocketID = socketId;
		}
	}

	public static void T213_Battle_EquipmentSetBonusesPlayerAndPet(Phase4Ctx c)
	{
		Console.WriteLine("[Test 213] Complete Equipment Set Bonuses (Player/Pet Panel, DoubleSocket, Tiered, BowFlat, ElementSet, Wiki)");
		Player p1 = c.P1;
		uint cid1 = p1.CharID;
		BattleManager.ForceClear(cid1);

		// Snapshot original player equips, stats, and bag slot 1
		Equip[] savedEquips = new Equip[7];
		for (byte s = 1; s <= 6; s++)
		{
			savedEquips[s] = new Equip();
			if (p1[s].ItemID != 0) savedEquips[s].CopyFrom(p1[s]);
		}
		InvItem savedBag1 = new InvItem();
		if (p1.Inv[1].ItemID != 0) savedBag1.CopyFrom(p1.Inv[1]);
		ushort prevStr = p1.Str;
		ushort prevInt = p1.Int;
		ushort prevAgi = p1.Agi;
		ushort prevCon = p1.Con;
		ushort prevWis = p1.Wis;

		try
		{
			for (byte s = 1; s <= 6; s++) p1[s].Clear();
			p1.Inv[1].Clear();

			// Verify full catalog registration
			Assert(EquipmentSetHelper.RegisteredSetCount >= 43 && EquipmentSetHelper.RegisteredItemCount >= 234,
				"213 Registry loaded all sets (" + EquipmentSetHelper.RegisteredSetCount + " sets, " + EquipmentSetHelper.RegisteredItemCount + " items)");
			string inariSummary = EquipmentSetHelper.GetSetSummaryForItem(12186);
			Assert(!string.IsNullOrEmpty(inariSummary) && inariSummary.IndexOf("伏見稻荷", StringComparison.Ordinal) >= 0,
				"213 GetSetSummaryForItem(12186) contains 伏見稻荷: " + inariSummary);

			// 213a. 涼風套裝 (+100 SPD) & 聖誕馴鹿套裝 (+450 MaxHP + CurHP clip on unWear)
			int spdBeforeCool = p1.FullSpd;
			SetTestEquipSlotFromDat(p1, c.ItemDat, 1, 21376, 0, 0);
			SetTestEquipSlotFromDat(p1, c.ItemDat, 2, 22609, 0, 0);
			SetTestEquipSlotFromDat(p1, c.ItemDat, 4, 23223, 0, 0);
			SetTestEquipSlotFromDat(p1, c.ItemDat, 5, 24273, 0, 0);
			int itemSpdSum = p1[1].SPD + p1[2].SPD + p1[4].SPD + p1[5].SPD;
			Assert(p1.FullSpd == spdBeforeCool + itemSpdSum + 100,
				"213a 涼風套裝 4/4 grants +100 FullSpd (expected " + (spdBeforeCool + itemSpdSum + 100) + ", got " + p1.FullSpd + ")");
			int piece5Spd = p1[5].SPD;
			p1[5].Clear();
			Assert(p1.FullSpd == spdBeforeCool + (itemSpdSum - piece5Spd),
				"213a Unequipping 1 piece of 涼風套裝 removes +100 FullSpd immediately");

			for (byte s = 1; s <= 6; s++) p1[s].Clear();
			int hpBeforeDeer = p1.FullHP;
			SetTestEquipSlotFromDat(p1, c.ItemDat, 1, 21599, 0, 0);
			SetTestEquipSlotFromDat(p1, c.ItemDat, 2, 22819, 0, 0);
			SetTestEquipSlotFromDat(p1, c.ItemDat, 4, 23323, 0, 0);
			SetTestEquipSlotFromDat(p1, c.ItemDat, 5, 24358, 0, 0);
			int deerItemHp = p1[1].HP + p1[2].HP + p1[4].HP + p1[5].HP;
			int expectedDeerHp = hpBeforeDeer + deerItemHp + 450;
			Assert(p1.FullHP == expectedDeerHp,
				"213a 聖誕馴鹿套裝 4/4 grants +450 FullHP (expected " + expectedDeerHp + ", got " + p1.FullHP + ")");
			p1.CurHP = p1.FullHP;
			int hpPiece1 = p1[1].HP;
			// Unequip slot 1 via AC23 sub 12 to verify real-time CurHP clamping
			byte[] unwearRaw = new byte[] { 244, 68, 4, 0, 23, 12, 1, 1 };
			RecievePacket unwearPkt = new RecievePacket(unwearRaw);
			unwearPkt.SetPtr(5);
			p1.ProcessSocket(p1, unwearPkt);
			int expectedAfterUnwear = hpBeforeDeer + (deerItemHp - hpPiece1);
			Assert(p1.FullHP == expectedAfterUnwear && p1.CurHP == expectedAfterUnwear,
				"213a AC23 unWear drops 聖誕馴鹿 +450 FullHP and clamps CurHP (FullHP=" + p1.FullHP + ", CurHP=" + p1.CurHP + ")");
			p1.Inv[1].Clear();

			// 213b. 殺手套裝 5/5 DoubleSocketStats with gem 61044
			for (byte s = 1; s <= 6; s++) p1[s].Clear();
			SetTestEquipSlotFromDat(p1, c.ItemDat, 3, 10069, 0, 61044);
			SetTestEquipSlotFromDat(p1, c.ItemDat, 1, 21190, 0, 0);
			SetTestEquipSlotFromDat(p1, c.ItemDat, 2, 22198, 0, 0);
			SetTestEquipSlotFromDat(p1, c.ItemDat, 4, 23144, 0, 0);
			EquipSetBonusResult assassin4 = EquipmentSetHelper.EvaluatePlayer(p1);
			Assert(!assassin4.DoubleSocketStats, "213b 殺手套裝 4/5 does NOT trigger DoubleSocketStats");
			int atk4 = p1.FullAtk;
			int def4 = p1.FullDef;
			int matk4 = p1.FullMatk;
			int mdef4 = p1.FullMdef;
			int spd4 = p1.FullSpd;
			int hp4 = p1.FullHP;
			int sp4 = p1.FullSP;

			SetTestEquipSlotFromDat(p1, c.ItemDat, 5, 24152, 0, 0);
			EquipSetBonusResult assassin5 = EquipmentSetHelper.EvaluatePlayer(p1);
			Assert(assassin5.DoubleSocketStats, "213b 殺手套裝 5/5 enables DoubleSocketStats");
			int sockAtk = p1[3].GetSocketStatBonus(210);
			int sockDef = p1[3].GetSocketStatBonus(211);
			int sockMatk = p1[3].GetSocketStatBonus(215);
			int sockMdef = p1[3].GetSocketStatBonus(216);
			int sockSpd = p1[3].GetSocketStatBonus(214);
			int sockHp = p1[3].GetSocketStatBonus(207);
			int sockSp = p1[3].GetSocketStatBonus(208);
			int totalSockStats = sockAtk + sockDef + sockMatk + sockMdef + sockSpd + sockHp + sockSp;
			Assert(totalSockStats > 0, "213b Gem 61044 provides non-zero socket stats (" + totalSockStats + ")");
			Assert(p1.FullAtk == atk4 + p1[5].ATK + sockAtk
				&& p1.FullDef == def4 + p1[5].DEF + sockDef
				&& p1.FullMatk == matk4 + p1[5].MAT + sockMatk
				&& p1.FullMdef == mdef4 + p1[5].MDF + sockMdef
				&& p1.FullSpd == spd4 + p1[5].SPD + sockSpd
				&& p1.FullHP == hp4 + p1[5].HP + sockHp
				&& p1.FullSP == sp4 + p1[5].SP + sockSp,
				"213b 殺手套裝 5/5 doubles 61044 socket stats across all panel stats");

			// 213c. Tiered sets (伏見稻荷, 騎皇, 處刑者, 不滅, 冥海, 大正爛漫) + Damage=100 invalidation
			for (byte s = 1; s <= 6; s++) p1[s].Clear();
			SetTestEquipSlotFromDat(p1, c.ItemDat, 3, 12186, 0, 0);
			SetTestEquipSlotFromDat(p1, c.ItemDat, 1, 21690, 0, 0);
			SetTestEquipSlotFromDat(p1, c.ItemDat, 2, 22896, 0, 0);
			SetTestEquipSlotFromDat(p1, c.ItemDat, 4, 23364, 0, 0);
			SetTestEquipSlotFromDat(p1, c.ItemDat, 5, 24425, 0, 0);
			SetTestEquipSlotFromDat(p1, c.ItemDat, 6, 25946, 0, 0);
			EquipSetBonusResult inari6 = EquipmentSetHelper.EvaluatePlayer(p1);
			Assert(inari6.Def == 30 && inari6.Mdef == 30 && inari6.Atk == 20 && inari6.Matk == 20
				&& Math.Abs(inari6.AntiSealBonus - 0.05) < 1e-6
				&& Math.Abs(inari6.DamageReductionPct - 0.05) < 1e-6
				&& Math.Abs(inari6.DamageBonusPct - 0.05) < 1e-6
				&& inari6.ActiveSetSummaries.Contains("伏見稻荷 (6/6)"),
				"213c 伏見稻荷 6/6 applies all cumulative tiers");
			// Break slot 6 (Damage=100) -> drops to 5/6 (loses 6pc DmgBonus+5%)
			p1[6].Damage = 100;
			EquipSetBonusResult inari5Broken = EquipmentSetHelper.EvaluatePlayer(p1);
			Assert(Math.Abs(inari5Broken.DamageBonusPct) < 1e-6
				&& Math.Abs(inari5Broken.DamageReductionPct - 0.05) < 1e-6
				&& inari5Broken.ActiveSetSummaries.Contains("伏見稻荷 (5/6)"),
				"213c Damage=100 excludes broken piece from 伏見稻荷 set count (5/6)");

			// 騎皇 6/6
			for (byte s = 1; s <= 6; s++) p1[s].Clear();
			SetTestEquipSlotFromDat(p1, c.ItemDat, 3, 12190, 0, 0);
			SetTestEquipSlotFromDat(p1, c.ItemDat, 1, 21725, 0, 0);
			SetTestEquipSlotFromDat(p1, c.ItemDat, 2, 22928, 0, 0);
			SetTestEquipSlotFromDat(p1, c.ItemDat, 4, 23388, 0, 0);
			SetTestEquipSlotFromDat(p1, c.ItemDat, 5, 24446, 0, 0);
			SetTestEquipSlotFromDat(p1, c.ItemDat, 6, 25980, 0, 0);
			EquipSetBonusResult king6 = EquipmentSetHelper.EvaluatePlayer(p1);
			Assert(king6.MaxHp == 300 && king6.MaxSp == 300
				&& Math.Abs(king6.DamageReductionPct - 0.05) < 1e-6
				&& Math.Abs(king6.DamageBonusPct - 0.05) < 1e-6
				&& Math.Abs(king6.CritDamageBonus - 0.05) < 1e-6
				&& Math.Abs(king6.AntiSealBonus - 0.10) < 1e-6,
				"213c 騎皇 6/6 cumulative stats & combat passives verified");

			// 處刑者 5/5
			for (byte s = 1; s <= 6; s++) p1[s].Clear();
			SetTestEquipSlotFromDat(p1, c.ItemDat, 3, 11281, 0, 0);
			SetTestEquipSlotFromDat(p1, c.ItemDat, 1, 21747, 0, 0);
			SetTestEquipSlotFromDat(p1, c.ItemDat, 2, 22951, 0, 0);
			SetTestEquipSlotFromDat(p1, c.ItemDat, 4, 23407, 0, 0);
			SetTestEquipSlotFromDat(p1, c.ItemDat, 5, 24460, 0, 0);
			EquipSetBonusResult exec5 = EquipmentSetHelper.EvaluatePlayer(p1);
			Assert(exec5.MaxHp == 200 && exec5.MaxSp == 200
				&& Math.Abs(exec5.AntiSealBonus - 0.05) < 1e-6
				&& Math.Abs(exec5.CritChanceBonus - 0.05) < 1e-6
				&& Math.Abs(exec5.DamageBonusPct - 0.05) < 1e-6,
				"213c 處刑者 5/5 verified");

			// 不滅 6/6 LowHP bonus (HP < 50% vs full HP)
			for (byte s = 1; s <= 6; s++) p1[s].Clear();
			SetTestEquipSlotFromDat(p1, c.ItemDat, 3, 10133, 0, 0);
			SetTestEquipSlotFromDat(p1, c.ItemDat, 1, 21568, 0, 0);
			SetTestEquipSlotFromDat(p1, c.ItemDat, 2, 22718, 0, 0);
			SetTestEquipSlotFromDat(p1, c.ItemDat, 4, 23326, 0, 0);
			SetTestEquipSlotFromDat(p1, c.ItemDat, 5, 24365, 0, 0);
			SetTestEquipSlotFromDat(p1, c.ItemDat, 6, 25880, 0, 0);
			p1.FillHP();
			double lowHpFull = EquipmentPassiveHelper.GetPlayerLowHpDamageBonus(p1);
			p1.CurHP = Math.Max(1, p1.FullHP / 4);
			double lowHpHalf = EquipmentPassiveHelper.GetPlayerLowHpDamageBonus(p1);
			p1.FillHP();
			Assert(lowHpHalf >= lowHpFull + 0.10 - 1e-6,
				"213c 不滅 6/6 grants +10% LowHpDamageBonus when HP < 50% (full=" + lowHpFull + ", low=" + lowHpHalf + ")");

			// 冥海 6/6 DamageReduction (+8% non-cumulative)
			for (byte s = 1; s <= 6; s++) p1[s].Clear();
			SetTestEquipSlotFromDat(p1, c.ItemDat, 3, 14234, 0, 0);
			SetTestEquipSlotFromDat(p1, c.ItemDat, 1, 21623, 0, 0);
			SetTestEquipSlotFromDat(p1, c.ItemDat, 2, 22837, 0, 0);
			SetTestEquipSlotFromDat(p1, c.ItemDat, 4, 23333, 0, 0);
			SetTestEquipSlotFromDat(p1, c.ItemDat, 5, 24376, 0, 0);
			SetTestEquipSlotFromDat(p1, c.ItemDat, 6, 25884, 0, 0);
			EquipSetBonusResult abyss6 = EquipmentSetHelper.EvaluatePlayer(p1);
			Assert(Math.Abs(abyss6.DamageReductionPct - 0.08) < 1e-6,
				"213c 冥海 6/6 grants exact 8% DamageReductionPct (non-cumulative)");

			// 大正爛漫 6/6 FireDamageReduction (+12% vs Fire, 0% vs Water)
			for (byte s = 1; s <= 6; s++) p1[s].Clear();
			SetTestEquipSlotFromDat(p1, c.ItemDat, 3, 11238, 0, 0);
			SetTestEquipSlotFromDat(p1, c.ItemDat, 1, 21657, 0, 0);
			SetTestEquipSlotFromDat(p1, c.ItemDat, 2, 22862, 0, 0);
			SetTestEquipSlotFromDat(p1, c.ItemDat, 4, 23341, 0, 0);
			SetTestEquipSlotFromDat(p1, c.ItemDat, 5, 24391, 0, 0);
			SetTestEquipSlotFromDat(p1, c.ItemDat, 6, 25912, 0, 0);
			double drFire = EquipmentPassiveHelper.GetPlayerDamageReduction(p1, false, Affinity.Fire, true);
			double drWater = EquipmentPassiveHelper.GetPlayerDamageReduction(p1, false, Affinity.Water, true);
			Assert(drFire >= drWater + 0.12 - 1e-6,
				"213c 大正爛漫 6/6 grants +12% FireDamageReduction vs Fire attacks (fire=" + drFire + ", water=" + drWater + ")");

			// 213d. 兔女郎 6/6 BowFlatDamageBonus (+1000) & 火系套裝 5/5 ElementSet (+20% vs Wind, x0.50 vs Water)
			for (byte s = 1; s <= 6; s++) p1[s].Clear();
			SetTestEquipSlotFromDat(p1, c.ItemDat, 3, 13089, 0, 0);
			Assert(EquipmentPassiveHelper.GetPlayerBowFlatDamageBonus(p1) == 0, "213d 1pc 兔女郎 bow has 0 flat bonus");
			SetTestEquipSlotFromDat(p1, c.ItemDat, 1, 21643, 0, 0);
			SetTestEquipSlotFromDat(p1, c.ItemDat, 2, 22853, 0, 0);
			SetTestEquipSlotFromDat(p1, c.ItemDat, 4, 23338, 0, 0);
			SetTestEquipSlotFromDat(p1, c.ItemDat, 5, 24385, 0, 0);
			SetTestEquipSlotFromDat(p1, c.ItemDat, 6, 25900, 0, 0);
			Assert(EquipmentPassiveHelper.GetPlayerBowFlatDamageBonus(p1) == 1000,
				"213d 兔女郎 6/6 with 13089 bow grants +1000 BowFlatDamageBonus");

			// Real battle damage check using BuildOffensiveAttackBlockCore
			p1.CurMap = c.Map;
			p1.FillHP(); p1.FillSP();
			List<NpcInfo> setTestMobs = new List<NpcInfo>();
			NpcInfo windMob = new NpcInfo { NpcID = 17001, Name = "SetWindMob", Level = 10, HP = 50000, SP = 10, STR = 5, CON = 5, INT = 5, WIS = 5, AGI = 1, Element = 4 };
			NpcInfo waterMob = new NpcInfo { NpcID = 17002, Name = "SetWaterMob", Level = 10, HP = 50000, SP = 10, STR = 5, CON = 5, INT = 5, WIS = 5, AGI = 1, Element = 2 };
			setTestMobs.Add(windMob);
			setTestMobs.Add(waterMob);
			Assert(BattleManager.StartWildBattle(p1, setTestMobs, 140), "213d Started battle for BowFlat & FireSet verification");
			DrainOutgoingPackets(p1);

			object sessDict = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
			object[] tArgs = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, tArgs) && tArgs[1] != null, "213d Retrieved BattleSession");
			object sess = tArgs[1];
			System.Collections.IList sessMobs = (System.Collections.IList)sess.GetType().GetField("Mobs").GetValue(sess);
			Game.Battle.MobFighter mobWind = (Game.Battle.MobFighter)sessMobs[0];
			Game.Battle.MobFighter mobWater = (Game.Battle.MobFighter)sessMobs[1];
			Assert(mobWind.Element == Affinity.Wind && mobWater.Element == Affinity.Water,
				"213d Battle mobs initialized with Wind and Water affinities");

			MethodInfo buildCoreMi = typeof(BattleManager).GetMethod("BuildOffensiveAttackBlockCore", BindingFlags.NonPublic | BindingFlags.Static);
			Assert(buildCoreMi != null, "213d Found BuildOffensiveAttackBlockCore");

			long bowBaseSum = 0;
			long bowBonusSum = 0;
			for (int sample = 0; sample < 60; sample++)
			{
				mobWind.CurHP = 50000;
				buildCoreMi.Invoke(null, new object[]
				{
					sess, (byte)4, (byte)2, mobWind.GridX, mobWind.GridY, (ushort)10006,
					300, 100, Affinity.Normal, null, 1, 1.0, mobWind, "T213BowBase",
					RebornJob.none, 0.0, 1.0, 0.0, 0, false, false, 0.0, (ushort)0, 0, Affinity.Normal
				});
				bowBaseSum += (50000 - mobWind.CurHP);

				mobWind.CurHP = 50000;
				buildCoreMi.Invoke(null, new object[]
				{
					sess, (byte)4, (byte)2, mobWind.GridX, mobWind.GridY, (ushort)10006,
					300, 100, Affinity.Normal, null, 1, 1.0, mobWind, "T213Bow1000",
					RebornJob.none, 0.0, 1.0, 0.0, 0, false, false, 0.0, (ushort)0, 1000, Affinity.Normal
				});
				bowBonusSum += (50000 - mobWind.CurHP);
			}
			double bowAvgDiff = (double)(bowBonusSum - bowBaseSum) / 60.0;
			Assert(bowAvgDiff >= 900.0 && bowAvgDiff <= 1100.0,
				"213d 兔女郎 6/6 bow basic attack (10006) adds ~+1000 flat damage (avgDiff=" + bowAvgDiff.ToString("F1") + ")");

			// 火系套裝 5/5
			for (byte s = 1; s <= 6; s++) p1[s].Clear();
			SetTestEquipSlotFromDat(p1, c.ItemDat, 3, 12507, 0, 0);
			SetTestEquipSlotFromDat(p1, c.ItemDat, 1, 21227, 0, 0);
			SetTestEquipSlotFromDat(p1, c.ItemDat, 2, 22226, 0, 0);
			SetTestEquipSlotFromDat(p1, c.ItemDat, 4, 23158, 0, 0);
			SetTestEquipSlotFromDat(p1, c.ItemDat, 5, 24171, 0, 0);
			EquipSetBonusResult fireSet = EquipmentSetHelper.EvaluatePlayer(p1);
			Assert(fireSet.ElementSetAffinity == Affinity.Fire, "213d 火系套裝 5/5 sets ElementSetAffinity=Fire");
			Assert(Math.Abs(BattleManager.GetElementSetMultiplier(Affinity.Fire, Affinity.Wind) - 1.20) < 1e-9
				&& Math.Abs(BattleManager.GetElementSetMultiplier(Affinity.Fire, Affinity.Water) - 0.50) < 1e-9
				&& Math.Abs(BattleManager.GetElementSetMultiplier(Affinity.Fire, Affinity.Fire) - 1.00) < 1e-9,
				"213d GetElementSetMultiplier Fire: +20% vs Wind, x0.50 vs Water, x1.00 vs Fire");

			long fireNoSetWind = 0;
			long fireSetWind = 0;
			long fireNoSetWater = 0;
			long fireSetWater = 0;
			for (int sample = 0; sample < 80; sample++)
			{
				mobWind.CurHP = 50000;
				buildCoreMi.Invoke(null, new object[]
				{
					sess, (byte)4, (byte)2, mobWind.GridX, mobWind.GridY, (ushort)10000,
					600, 100, Affinity.Normal, null, 1, 1.0, mobWind, "T213NoSetWind",
					RebornJob.none, 0.0, 1.0, 0.0, 0, false, false, 0.0, (ushort)0, 0, Affinity.Normal
				});
				fireNoSetWind += (50000 - mobWind.CurHP);

				mobWind.CurHP = 50000;
				buildCoreMi.Invoke(null, new object[]
				{
					sess, (byte)4, (byte)2, mobWind.GridX, mobWind.GridY, (ushort)10000,
					600, 100, Affinity.Normal, null, 1, 1.0, mobWind, "T213FireSetWind",
					RebornJob.none, 0.0, 1.0, 0.0, 0, false, false, 0.0, (ushort)0, 0, Affinity.Fire
				});
				fireSetWind += (50000 - mobWind.CurHP);

				mobWater.CurHP = 50000;
				buildCoreMi.Invoke(null, new object[]
				{
					sess, (byte)4, (byte)2, mobWater.GridX, mobWater.GridY, (ushort)10000,
					600, 100, Affinity.Normal, null, 1, 1.0, mobWater, "T213NoSetWater",
					RebornJob.none, 0.0, 1.0, 0.0, 0, false, false, 0.0, (ushort)0, 0, Affinity.Normal
				});
				fireNoSetWater += (50000 - mobWater.CurHP);

				mobWater.CurHP = 50000;
				buildCoreMi.Invoke(null, new object[]
				{
					sess, (byte)4, (byte)2, mobWater.GridX, mobWater.GridY, (ushort)10000,
					600, 100, Affinity.Normal, null, 1, 1.0, mobWater, "T213FireSetWater",
					RebornJob.none, 0.0, 1.0, 0.0, 0, false, false, 0.0, (ushort)0, 0, Affinity.Fire
				});
				fireSetWater += (50000 - mobWater.CurHP);
			}
			double windRatio = (double)fireSetWind / (double)Math.Max(1L, fireNoSetWind);
			double waterRatio = (double)fireSetWater / (double)Math.Max(1L, fireNoSetWater);
			Assert(windRatio > 1.12 && windRatio < 1.28 && waterRatio > 0.44 && waterRatio < 0.56,
				"213d 火系套裝 5/5 battle damage ratio vs Wind=" + windRatio.ToString("F2") + " (~1.20), vs Water=" + waterRatio.ToString("F2") + " (~0.50)");

			BattleManager.ForceClear(cid1);

			// 213e. PetData symmetry: 貓又 5/5 & 伏見稻荷 6/6
			PetData testPet = new PetData();
			testPet.Level = 100;
			testPet.Str = 50; testPet.Con = 50; testPet.Int = 50; testPet.Wis = 50; testPet.Agi = 50;
			testPet.EquipIds = new ushort[6];
			testPet.EquipDamages = new byte[6];
			testPet.EquipSockets = new ushort[6];
			testPet.EquipForges = new byte[6];
			testPet.EquipSewIds = new ushort[6];
			testPet.EquipBombIds = new byte[6];

			// 貓又 5/5 (MaxHP+250, ATK+30, MATK+30, AntiSeal+10%, DmgBonus+5%)
			testPet.EquipIds[0] = 21658;
			testPet.EquipIds[1] = 22863;
			testPet.EquipIds[2] = 10147;
			testPet.EquipIds[3] = 23342;
			testPet.EquipIds[4] = 24392;
			testPet.RecalcEquipBonuses(c.ItemDat);
			int petNekoHp5 = testPet.EquipMaxHP;
			int petNekoAtk5 = testPet.EquipAtk;
			int petNekoMatk5 = testPet.EquipMatk;
			EquipSetBonusResult petNekoRes = EquipmentSetHelper.EvaluatePet(testPet);
			Assert(petNekoRes.MaxHp == 250 && petNekoRes.Atk == 30 && petNekoRes.Matk == 30
				&& Math.Abs(petNekoRes.AntiSealBonus - 0.10) < 1e-6
				&& Math.Abs(petNekoRes.DamageBonusPct - 0.05) < 1e-6,
				"213e PetData 貓又 5/5 EvaluatePet matches Player");
			Assert(EquipmentPassiveHelper.GetPetAntiSealChance(testPet) >= 0.10 - 1e-6,
				"213e PetData 貓又 5/5 grants >=10% AntiSealChance");
			// Verify RecalcEquipBonuses drops set flat bonuses when 1 piece breaks (Damage=100 -> 4/5 keeps HP+250, ATK+30, MATK+30; break 4 pieces -> 1/5 loses all)
			testPet.EquipDamages[0] = 100;
			testPet.EquipDamages[1] = 100;
			testPet.EquipDamages[3] = 100;
			testPet.EquipDamages[4] = 100;
			testPet.RecalcEquipBonuses(c.ItemDat);
			Assert(testPet.EquipMaxHP < petNekoHp5 && testPet.EquipAtk <= petNekoAtk5 - 30 && testPet.EquipMatk <= petNekoMatk5 - 30,
				"213e PetData RecalcEquipBonuses reflects 貓又 flat stats and Damage=100 drop");

			// 伏見稻荷 6/6 on PetData + ResolvePetAttackPassives symmetry
			for (int i = 0; i < 6; i++) testPet.EquipDamages[i] = 0;
			testPet.EquipIds[0] = 21690;
			testPet.EquipIds[1] = 22896;
			testPet.EquipIds[2] = 12186;
			testPet.EquipIds[3] = 23364;
			testPet.EquipIds[4] = 24425;
			testPet.EquipIds[5] = 25946;
			testPet.RecalcEquipBonuses(c.ItemDat);
			EquipSetBonusResult petInariRes = EquipmentSetHelper.EvaluatePet(testPet);
			Assert(petInariRes.Def == 30 && petInariRes.Mdef == 30 && petInariRes.Atk == 20 && petInariRes.Matk == 20
				&& Math.Abs(petInariRes.AntiSealBonus - 0.05) < 1e-6
				&& Math.Abs(petInariRes.DamageReductionPct - 0.05) < 1e-6
				&& Math.Abs(petInariRes.DamageBonusPct - 0.05) < 1e-6,
				"213e PetData 伏見稻荷 6/6 EvaluatePet matches Player");
			Assert(EquipmentPassiveHelper.GetPetDamageReduction(testPet, false, Affinity.Normal, false) >= 0.05 - 1e-6,
				"213e PetData 伏見稻荷 6/6 DamageReduction >= 5%");
			MethodInfo resolvePetMi = typeof(BattleManager).GetMethod("ResolvePetAttackPassives", BindingFlags.NonPublic | BindingFlags.Static);
			Assert(resolvePetMi != null, "213e Found ResolvePetAttackPassives");
			object petEpObj = resolvePetMi.Invoke(null, new object[] { testPet });
			double petSetDmgBonus = (double)petEpObj.GetType().GetField("SetDamageBonus").GetValue(petEpObj);
			Assert(Math.Abs(petSetDmgBonus - 0.05) < 1e-6,
				"213e PetData 伏見稻荷 6/6 ResolvePetAttackPassives.SetDamageBonus == 0.05");
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			for (byte s = 1; s <= 6; s++)
			{
				p1[s].Clear();
				if (savedEquips[s].ItemID != 0) p1[s].CopyFrom(savedEquips[s]);
			}
			p1.Inv[1].Clear();
			if (savedBag1.ItemID != 0) p1.Inv[1].CopyFrom(savedBag1);
			p1.SetBaseStat((byte)28, prevStr);
			p1.SetBaseStat((byte)29, prevInt);
			p1.SetBaseStat((byte)30, prevAgi);
			p1.SetBaseStat((byte)27, prevCon);
			p1.SetBaseStat((byte)31, prevWis);
			p1.FillHP();
			p1.FillSP();
			DrainOutgoingPackets(p1);
		}
	}
	public static void T216_Battle_RebornJobGoddessAndDragonSoulSkills(Phase4Ctx c)
	{
		Player p1 = c.P1; uint cid1 = c.Cid1;
		Console.WriteLine("[Test 216] Reborn Job Exclusive Skills, Tier1+2 Goddess Skills, 4 Dragon Soul Skills & Fatal Strike");

		ushort prevStr = p1.Str;
		ushort prevInt = p1.Int;
		ushort prevAgi = p1.Agi;
		ushort prevCon = p1.Con;
		ushort prevWis = p1.Wis;
		RebornJob prevJob = p1.Job;
		Affinity prevElem = p1.Element;
		Equip[] savedEquips = new Equip[7];
		for (byte s = 1; s <= 6; s++)
		{
			savedEquips[s] = new Equip();
			if (p1[s].ItemID != 0) savedEquips[s].CopyFrom(p1[s]);
		}

		try
		{
			BattleManager.ForceClear(cid1);

			// 216a. SkillDatLoader exact mappings + AC79 idempotent grant
			ushort[] killerSk = SkillDatLoader.GetRebornJobSkills(RebornJob.Killer);
			ushort[] warriorSk = SkillDatLoader.GetRebornJobSkills(RebornJob.Warrior);
			ushort[] knightSk = SkillDatLoader.GetRebornJobSkills(RebornJob.Knight);
			ushort[] witSk = SkillDatLoader.GetRebornJobSkills(RebornJob.Wit);
			ushort[] priestSk = SkillDatLoader.GetRebornJobSkills(RebornJob.Priest);
			ushort[] seerSk = SkillDatLoader.GetRebornJobSkills(RebornJob.Seer);

			Assert(killerSk.Length >= 1 && killerSk[0] == 15241, "216a: Killer primary reborn skill == 15241");
			Assert(warriorSk.Length >= 1 && warriorSk[0] == 15240, "216a: Warrior primary reborn skill == 15240");
			Assert(knightSk.Length >= 1 && knightSk[0] == 15242, "216a: Knight primary reborn skill == 15242");
			Assert(witSk.Length >= 2 && Array.IndexOf(witSk, (ushort)15243) >= 0 && Array.IndexOf(witSk, (ushort)15239) >= 0,
				"216a: Wit reborn skills contain 15243 and 15239");
			Assert(priestSk.Length >= 2 && Array.IndexOf(priestSk, (ushort)15244) >= 0 && Array.IndexOf(priestSk, (ushort)11053) >= 0,
				"216a: Priest reborn skills contain 15244 and 11053");
			Assert(seerSk.Length >= 1 && seerSk[0] == 15245, "216a: Seer primary reborn skill == 15245");

			ushort[] gEarth = SkillDatLoader.GetGoddessSkills(Affinity.Earth);
			ushort[] gWater = SkillDatLoader.GetGoddessSkills(Affinity.Water);
			ushort[] gFire = SkillDatLoader.GetGoddessSkills(Affinity.Fire);
			ushort[] gWind = SkillDatLoader.GetGoddessSkills(Affinity.Wind);
			Assert(gEarth.Length == 2 && gEarth[0] == 15187 && gEarth[1] == 17018, "216a: Earth Goddess == {15187, 17018}");
			Assert(gWater.Length == 2 && gWater[0] == 15188 && gWater[1] == 17011, "216a: Water Goddess == {15188, 17011}");
			Assert(gFire.Length == 2 && gFire[0] == 15189 && gFire[1] == 17019, "216a: Fire Goddess == {15189, 17019}");
			Assert(gWind.Length == 2 && gWind[0] == 15190 && gWind[1] == 17013, "216a: Wind Goddess == {15190, 17013}");

			Assert(SkillDatLoader.GetDragonSoulSkill(Affinity.Earth) == 15222, "216a: Earth DragonSoul == 15222");
			Assert(SkillDatLoader.GetDragonSoulSkill(Affinity.Water) == 15225, "216a: Water DragonSoul == 15225");
			Assert(SkillDatLoader.GetDragonSoulSkill(Affinity.Fire) == 25067, "216a: Fire DragonSoul == 25067");
			Assert(SkillDatLoader.GetDragonSoulSkill(Affinity.Wind) == 15166, "216a: Wind DragonSoul == 15166");

			Player grantP = CreateTestPlayer(99216u, "T216Grant", c.ItemDat);
			grantP.Element = Affinity.Fire;
			int granted1 = Wonderland_Private_Server.ActionCodes.AC79.GrantRebornJobSkillsAndGoddess(grantP, RebornJob.Wit, false);
			int granted2 = Wonderland_Private_Server.ActionCodes.AC79.GrantRebornJobSkillsAndGoddess(grantP, RebornJob.Wit, false);
			Assert(granted1 >= 6 && granted2 == 0, "216a: AC79 grant idempotent (first=" + granted1 + ", second=" + granted2 + ")");
			Assert(grantP.HasSkill(15243) && grantP.HasSkill(15239) && grantP.HasSkill(15189) &&
				grantP.HasSkill(17019) && grantP.HasSkill(25067) && grantP.HasSkill(25147),
				"216a: AC79 granted Wit + Fire Tier1/2 Goddess + Fire DragonSoul + 25147");

			// Prepare player stats and skills for isolated combat tests
			for (byte s = 1; s <= 6; s++) p1[s].Clear();
			p1.SetBaseStat((byte)28, (ushort)220); // STR
			p1.SetBaseStat((byte)27, (ushort)220); // INT
			p1.SetBaseStat((byte)30, (ushort)120); // AGI
			p1.SetBaseStat((byte)29, (ushort)200); // CON
			p1.SetBaseStat((byte)33, (ushort)180); // WIS
			p1.Job = RebornJob.Wit;
			p1.Element = Affinity.Fire;
			p1.FillHP();
			p1.FillSP();

			ushort[] allTestSkills = new ushort[]
			{
				15240, 15241, 15242, 15243, 15244, 15245, 15239, 11053,
				15187, 15188, 15189, 15190, 17011, 17013, 17018, 17019, 15226,
				15222, 15225, 25067, 15166, 25147, 10001, 10004
			};
			for (int i = 0; i < allTestSkills.Length; i++)
			{
				p1.SetSkill(allTestSkills[i], 10, false);
			}

			// Create 2 high-HP dummy mobs
			List<NpcInfo> mobs = new List<NpcInfo>();
			for (int i = 0; i < 2; i++)
			{
				NpcInfo npc = new NpcInfo();
				npc.NpcID = (ushort)(49200 + i);
				npc.Name = "T216Dummy" + i;
				npc.Level = 100;
				npc.HP = 50000;
				npc.SP = 5000;
				npc.STR = 120;
				npc.CON = 120;
				npc.INT = 160;
				npc.WIS = 100;
				npc.AGI = 50;
				npc.Element = (byte)Affinity.Normal;
				mobs.Add(npc);
			}
			Assert(BattleManager.StartWildBattle(p1, mobs, 140), "216b: Started wild battle");
			DrainOutgoingPackets(p1);

			object sessDict = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
			object[] tArgs = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, tArgs) && tArgs[1] != null, "216b: Got BattleSession");
			object sess = tArgs[1];
			Type sessType = sess.GetType();
			System.Collections.IList partsList = (System.Collections.IList)sessType.GetField("Participants").GetValue(sess);
			object part0 = partsList[0];
			object pStatus = part0.GetType().GetField("PlayerStatus").GetValue(part0);
			Type stType = pStatus.GetType();
			List<Game.Battle.MobFighter> mobList = (List<Game.Battle.MobFighter>)sessType.GetField("Mobs").GetValue(sess);
			Game.Battle.MobFighter mob0 = mobList[0];
			Game.Battle.MobFighter mob1 = mobList[1];

			MethodInfo getMobStatusMi = typeof(BattleManager).GetMethod("GetMobStatus", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo execSkillMi = typeof(BattleManager).GetMethod("ExecuteParticipantSkillTurn", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo execMobMi = typeof(BattleManager).GetMethod("ExecuteMobTurn", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo procRoundMi = typeof(BattleManager).GetMethod("ProcessRoundStartStatuses", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo resolveDeadMi = typeof(BattleManager).GetMethod("ResolveDeadAllyTarget", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo getActorSpdMi = typeof(BattleManager).GetMethod("GetActorSpeed", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo getAtkBuffMi = typeof(BattleManager).GetMethod("GetParticipantAtkBuffMultiplierCore", BindingFlags.NonPublic | BindingFlags.Static);
			Type pendingTurnType = typeof(BattleManager).GetNestedType("PendingTurn", BindingFlags.NonPublic);
			object mob0Status = getMobStatusMi.Invoke(null, new object[] { sess, mob0 });

			Action<ushort, byte, byte> castPlayerSkill = delegate(ushort skId, byte dx, byte dy)
			{
				p1.CurSP = Math.Max(p1.FullSP, 300);
				object pt = Activator.CreateInstance(pendingTurnType);
				pendingTurnType.GetField("ActorIndex").SetValue(pt, 0);
				pendingTurnType.GetField("ParticipantIndex").SetValue(pt, 0);
				pendingTurnType.GetField("DstX").SetValue(pt, dx);
				pendingTurnType.GetField("DstY").SetValue(pt, dy);
				pendingTurnType.GetField("SkillId").SetValue(pt, skId);
				execSkillMi.Invoke(null, new object[] { sess, part0, pt });
				DrainOutgoingPackets(p1);
			};

			// Deterministic non-crit damage sampler (min over 6 rolls removes random crit variance)
			Func<ushort, int> sampleMinMobDmg = delegate(ushort skId)
			{
				int best = int.MaxValue;
				for (int sIdx = 0; sIdx < 6; sIdx++)
				{
					mob0.CurHP = mob0.MaxHP;
					int before = mob0.CurHP;
					castPlayerSkill(skId, mob0.GridX, mob0.GridY);
					int d = before - mob0.CurHP;
					if (d < best) best = d;
				}
				return best;
			};

			// 216b-1: 15241 暗殺 (uncontrolled vs controlled + 10170 殺手鋒刃 +30% undamaged vs damaged)
			stType.GetMethod("ClearAll").Invoke(mob0Status, null);
			int dmgNormal = sampleMinMobDmg(15241);

			stType.GetMethod("Apply").Invoke(mob0Status, new object[] { BattleStatusType.Freeze, 2 });
			int dmgControlled = sampleMinMobDmg(15241);
			Assert(dmgNormal > 0 && dmgControlled > (int)(dmgNormal * 1.4),
				"216b-1: 15241 controlled dmg (" + dmgControlled + ") >> normal dmg (" + dmgNormal + ")");

			// Equip 10170 undamaged vs damaged
			p1[3].Clear();
			p1[3].CopyFrom(new PhxItemInfo { ItemID = 10170 });
			p1[3].Damage = 0;
			stType.GetMethod("Apply").Invoke(mob0Status, new object[] { BattleStatusType.Freeze, 2 });
			int dmgKillerBlade = sampleMinMobDmg(15241);

			p1[3].Damage = 100;
			int dmgKillerBladeBroken = sampleMinMobDmg(15241);
			p1[3].Clear();
			Assert(dmgKillerBlade > (int)(dmgKillerBladeBroken * 1.15),
				"216b-1: 10170 undamaged (" + dmgKillerBlade + ") > damaged (" + dmgKillerBladeBroken + ")");

			// 216b-2: 15240 聖殿之盾 (3T MagicReflectTurns; reflects enemy single-target magic attack)
			stType.GetMethod("ClearAll").Invoke(pStatus, null);
			castPlayerSkill(15240, 4, 2);
			Assert((int)stType.GetField("MagicReflectTurns").GetValue(pStatus) == 3, "216b-2: 15240 set MagicReflectTurns == 3");
			mob0.SkillIDs = new ushort[] { 10004 };
			bool reflectedMagic = false;
			int pHpAfterRef = 0, mHpAfterRef = 0;
			for (int attempt = 0; attempt < 40; attempt++)
			{
				p1.CurHP = p1.FullHP;
				mob0.CurHP = mob0.MaxHP;
				int pHpBeforeRef = p1.CurHP;
				int mHpBeforeRef = mob0.CurHP;
				ushort usedMobSkill = (ushort)execMobMi.Invoke(null, new object[] { sess, mob0 });
				DrainOutgoingPackets(p1);
				if (usedMobSkill == 10004)
				{
					pHpAfterRef = p1.CurHP;
					mHpAfterRef = mob0.CurHP;
					reflectedMagic = (p1.CurHP == pHpBeforeRef && mob0.CurHP < mHpBeforeRef);
					break;
				}
			}
			Assert(reflectedMagic,
				"216b-2: 15240 reflected magic attack (playerHP=" + pHpAfterRef + "/" + p1.FullHP + ", mobHP=" + mHpAfterRef + "/" + mob0.MaxHP + ")");
			mob0.SkillIDs = new ushort[0];
			stType.GetMethod("ClearAll").Invoke(pStatus, null);

			// 216b-3: 15242 騎士精神 (2T StatusImmuneTurns; blocks all negative statuses)
			castPlayerSkill(15242, 4, 2);
			Assert((int)stType.GetField("StatusImmuneTurns").GetValue(pStatus) == 2, "216b-3: 15242 set StatusImmuneTurns == 2");
			stType.GetMethod("Apply").Invoke(pStatus, new object[] { BattleStatusType.Freeze, 2 });
			Assert(!(bool)stType.GetMethod("Has").Invoke(pStatus, new object[] { BattleStatusType.Freeze }), "216b-3: StatusImmune blocked Freeze");
			Assert(!(bool)stType.GetMethod("ApplyCurse").Invoke(pStatus, new object[] { 3 }), "216b-3: StatusImmune blocked Curse");
			Assert(!(bool)stType.GetMethod("ApplyShrink").Invoke(pStatus, new object[] { 3 }), "216b-3: StatusImmune blocked Shrink");
			Assert(!(bool)stType.GetMethod("ApplyDustSeal").Invoke(pStatus, new object[] { 3 }), "216b-3: StatusImmune blocked DustSeal");
			stType.GetMethod("ClearAll").Invoke(pStatus, null);

			// 216b-4: 15243 詛咒 (+50% dmg; 14274 咒言法杖 +150% dmg & no crit) + 15239 六體回魔
			stType.GetMethod("ClearAll").Invoke(mob0Status, null);
			p1.Job = RebornJob.Wit;
			int dmgBaseMagic = sampleMinMobDmg(10004);

			castPlayerSkill(15243, mob0.GridX, mob0.GridY);
			Assert((int)stType.GetField("CurseTurns").GetValue(mob0Status) == 3, "216b-4: 15243 set CurseTurns == 3");
			int dmgCursed = sampleMinMobDmg(10004);
			Assert(dmgCursed > (int)(dmgBaseMagic * 1.25), "216b-4: Curse amplified damage (" + dmgCursed + " vs " + dmgBaseMagic + ")");

			p1[3].Clear();
			p1[3].CopyFrom(new PhxItemInfo { ItemID = 14274 });
			p1[3].Damage = 0;
			int dmgCurseStaff = sampleMinMobDmg(10004);
			p1[3].Clear();
			Assert(dmgCurseStaff > (int)(dmgCursed * 1.35), "216b-4: 14274 amplified Curse damage to 2.5x (" + dmgCurseStaff + " vs " + dmgCursed + ")");

			p1.CurSP = 100;
			object spTurn = Activator.CreateInstance(pendingTurnType);
			pendingTurnType.GetField("ActorIndex").SetValue(spTurn, 0);
			pendingTurnType.GetField("ParticipantIndex").SetValue(spTurn, 0);
			pendingTurnType.GetField("DstX").SetValue(spTurn, (byte)4);
			pendingTurnType.GetField("DstY").SetValue(spTurn, (byte)2);
			pendingTurnType.GetField("SkillId").SetValue(spTurn, (ushort)15239);
			execSkillMi.Invoke(null, new object[] { sess, part0, spTurn });
			DrainOutgoingPackets(p1);
			Assert(p1.CurSP > 100, "216b-4: 15239 restored player SP (" + p1.CurSP + ")");

			// 216b-5: 15244 安息 (NoReviveTurns == 3; blocks 11053 and ResolveDeadAllyTarget)
			stType.GetMethod("ClearAll").Invoke(mob0Status, null);
			mob0.CurHP = mob0.MaxHP;
			int hpBefore = mob0.CurHP;
			castPlayerSkill(15244, mob0.GridX, mob0.GridY);
			Assert((int)stType.GetField("NoReviveTurns").GetValue(mob0Status) == 3 && mob0.CurHP < hpBefore,
				"216b-5: 15244 set NoReviveTurns == 3 and dealt light holy dmg on living mob");

			stType.GetMethod("ClearAll").Invoke(pStatus, null);
			stType.GetMethod("ApplyNoRevive").Invoke(pStatus, new object[] { 3 });
			p1.CurHP = 0;
			object[] deadArgs = new object[] { sess, (byte)4, (byte)2, null, false };
			bool canReviveItem = (bool)resolveDeadMi.Invoke(null, deadArgs);
			Assert(!canReviveItem, "216b-5: NoRevive blocked ResolveDeadAllyTarget (revive item path)");
			p1.CurHP = p1.FullHP;
			stType.GetMethod("ClearAll").Invoke(pStatus, null);

			// 216b-6: 15245 預言 (ProphecyTurns == 3; auto-cleanses negative statuses on round tick)
			castPlayerSkill(15245, 4, 2);
			Assert((int)stType.GetField("ProphecyTurns").GetValue(pStatus) == 3, "216b-6: 15245 set ProphecyTurns == 3");
			stType.GetMethod("Apply").Invoke(pStatus, new object[] { BattleStatusType.Freeze, 2 });
			stType.GetMethod("ApplyCurse").Invoke(pStatus, new object[] { 3 });
			stType.GetMethod("ApplyDustSeal").Invoke(pStatus, new object[] { 3 });
			procRoundMi.Invoke(null, new object[] { sess });
			DrainOutgoingPackets(p1);
			Assert(!(bool)stType.GetMethod("Has").Invoke(pStatus, new object[] { BattleStatusType.Freeze }) &&
				(int)stType.GetField("CurseTurns").GetValue(pStatus) == 0 &&
				(int)stType.GetField("DustSealTurns").GetValue(pStatus) == 0 &&
				(int)stType.GetField("ProphecyTurns").GetValue(pStatus) == 2,
				"216b-6: 15245 Prophecy auto-cleansed negative statuses and ticked 3 -> 2");
			stType.GetMethod("ClearAll").Invoke(pStatus, null);

			// 216c-1: 15187 塵封術 (DustSealTurns == 3; blocks assist & Dragon Soul skills)
			stType.GetMethod("ClearAll").Invoke(mob0Status, null);
			castPlayerSkill(15187, mob0.GridX, mob0.GridY);
			Assert((int)stType.GetField("DustSealTurns").GetValue(mob0Status) == 3, "216c-1: 15187 set DustSealTurns == 3 on mob");
			stType.GetMethod("ApplyDustSeal").Invoke(pStatus, new object[] { 3 });
			p1.CurSP = 500;
			int spBeforeDust = p1.CurSP;
			object dsBlockedTurn = Activator.CreateInstance(pendingTurnType);
			pendingTurnType.GetField("ActorIndex").SetValue(dsBlockedTurn, 0);
			pendingTurnType.GetField("ParticipantIndex").SetValue(dsBlockedTurn, 0);
			pendingTurnType.GetField("DstX").SetValue(dsBlockedTurn, mob0.GridX);
			pendingTurnType.GetField("DstY").SetValue(dsBlockedTurn, mob0.GridY);
			pendingTurnType.GetField("SkillId").SetValue(dsBlockedTurn, (ushort)15222);
			execSkillMi.Invoke(null, new object[] { sess, part0, dsBlockedTurn });
			DrainOutgoingPackets(p1);
			Assert(p1.CurSP == spBeforeDust, "216c-1: DustSeal downgraded 15222 DragonSoul to basic attack (SP unchanged)");
			stType.GetMethod("ClearAll").Invoke(pStatus, null);

			// 216c-2: 15188 縮水術 (ShrinkTurns == 3; +30% incoming dmg)
			stType.GetMethod("ClearAll").Invoke(mob0Status, null);
			int dmgPreShrink = sampleMinMobDmg(10001);
			castPlayerSkill(15188, mob0.GridX, mob0.GridY);
			Assert((int)stType.GetField("ShrinkTurns").GetValue(mob0Status) == 3, "216c-2: 15188 set ShrinkTurns == 3");
			int dmgPostShrink = sampleMinMobDmg(10001);
			Assert(dmgPostShrink > (int)(dmgPreShrink * 1.15), "216c-2: Shrink increased incoming dmg (" + dmgPostShrink + " vs " + dmgPreShrink + ")");
			stType.GetMethod("ClearAll").Invoke(mob0Status, null);

			// 216c-3: 15190 隱形術 (StealthTurns == 3; dodges normal mob attack; cleared on attack)
			castPlayerSkill(15190, 4, 2);
			Assert((int)stType.GetField("StealthTurns").GetValue(pStatus) == 3 && (bool)stType.GetMethod("IsInvisible").Invoke(pStatus, null),
				"216c-3: 15190 set StealthTurns == 3 & IsInvisible");
			p1.CurHP = p1.FullHP;
			int hpBeforeStealth = p1.CurHP;
			execMobMi.Invoke(null, new object[] { sess, mob0 });
			DrainOutgoingPackets(p1);
			Assert(p1.CurHP == hpBeforeStealth, "216c-3: Mob normal attack missed stealthed player");
			castPlayerSkill(10001, mob0.GridX, mob0.GridY);
			Assert((int)stType.GetField("StealthTurns").GetValue(pStatus) == 0, "216c-3: Attacking cleared StealthTurns");

			// 216c-4: 17018 蓋亞的守護 (GaiaGuardTurns == 3, PlayerShieldTurns == 3, -50% dmg)
			stType.GetMethod("ClearAll").Invoke(pStatus, null);
			p1.CurHP = p1.FullHP;
			hpBefore = p1.CurHP;
			execMobMi.Invoke(null, new object[] { sess, mob0 });
			DrainOutgoingPackets(p1);
			int mobDmgNoGaia = hpBefore - p1.CurHP;

			castPlayerSkill(17018, 4, 2);
			Assert((int)stType.GetField("GaiaGuardTurns").GetValue(pStatus) == 3 &&
				(int)sessType.GetField("PlayerShieldTurns").GetValue(sess) == 3,
				"216c-4: 17018 set GaiaGuardTurns == 3 and PlayerShieldTurns == 3");
			p1.CurHP = p1.FullHP;
			hpBefore = p1.CurHP;
			execMobMi.Invoke(null, new object[] { sess, mob0 });
			DrainOutgoingPackets(p1);
			int mobDmgWithGaia = hpBefore - p1.CurHP;
			Assert(mobDmgWithGaia < (int)(mobDmgNoGaia * 0.70),
				"216c-4: GaiaGuard reduced mob damage by ~50% (" + mobDmgWithGaia + " vs " + mobDmgNoGaia + ")");
			stType.GetMethod("ClearAll").Invoke(pStatus, null);
			part0.GetType().GetField("ShieldTurns").SetValue(part0, 0);
			sessType.GetField("PlayerShieldTurns").SetValue(sess, 0);

			// 216c-5: 17011 納亞茲的回憶 (AoE Water dmg + party HP heal) & 17019 薩薇爾的振翅 (AoE Fire dmg)
			mob0.CurHP = mob0.MaxHP;
			mob1.CurHP = mob1.MaxHP;
			p1.CurHP = Math.Max(1, p1.FullHP / 2);
			int pHpBefore17011 = p1.CurHP;
			castPlayerSkill(17011, mob0.GridX, mob0.GridY);
			Assert(mob0.CurHP < mob0.MaxHP && mob1.CurHP < mob1.MaxHP && p1.CurHP > pHpBefore17011,
				"216c-5: 17011 hit all mobs and healed player HP (" + pHpBefore17011 + " -> " + p1.CurHP + ")");

			mob0.CurHP = mob0.MaxHP;
			mob1.CurHP = mob1.MaxHP;
			castPlayerSkill(17019, mob0.GridX, mob0.GridY);
			Assert(mob0.CurHP < mob0.MaxHP && mob1.CurHP < mob1.MaxHP,
				"216c-5: 17019 hit all mobs with AoE Fire magic");

			// 216c-6: 17013 齊菲兒的呢喃 (cleanse + ZephyrTurns == 3, SPD +30%, dmg +20%) & 15226 聖癒之光
			stType.GetMethod("ClearAll").Invoke(pStatus, null);
			int spdBeforeZephyr = (int)getActorSpdMi.Invoke(null, new object[] { sess, p1, 0 });
			double buffBeforeZephyr = (double)getAtkBuffMi.Invoke(null, new object[] { part0, false, SkillDatLoader.Get(10001), (ushort)10001, (ushort)0 });
			stType.GetMethod("Apply").Invoke(pStatus, new object[] { BattleStatusType.Poison, 2 });
			stType.GetMethod("ApplyCurse").Invoke(pStatus, new object[] { 3 });
			castPlayerSkill(17013, 4, 2);
			int spdAfterZephyr = (int)getActorSpdMi.Invoke(null, new object[] { sess, p1, 0 });
			double buffAfterZephyr = (double)getAtkBuffMi.Invoke(null, new object[] { part0, false, SkillDatLoader.Get(10001), (ushort)10001, (ushort)0 });
			Assert((int)stType.GetField("ZephyrTurns").GetValue(pStatus) == 3 &&
				!(bool)stType.GetMethod("Has").Invoke(pStatus, new object[] { BattleStatusType.Poison }) &&
				(int)stType.GetField("CurseTurns").GetValue(pStatus) == 0 &&
				spdAfterZephyr > (int)(spdBeforeZephyr * 1.20) &&
				buffAfterZephyr >= buffBeforeZephyr * 1.19,
				"216c-6: 17013 cleansed debuffs and applied Zephyr (+30% SPD, +20% dmg)");
			stType.GetMethod("ClearAll").Invoke(pStatus, null);

			p1.CurHP = Math.Max(1, p1.FullHP / 3);
			int pHpBefore15226 = p1.CurHP;
			castPlayerSkill(15226, 4, 2);
			Assert(p1.CurHP > pHpBefore15226, "216c-6: 15226 聖癒之光 healed player HP (" + pHpBefore15226 + " -> " + p1.CurHP + ")");

			// 216d: 4 Dragon Soul skills (15222/15225/25067/15166) & 25147 致命一擊
			// 25067 熾 ignores 15190 Stealth
			stType.GetMethod("ClearAll").Invoke(mob0Status, null);
			stType.GetMethod("ApplyStealth").Invoke(mob0Status, new object[] { 3 });
			mob0.CurHP = mob0.MaxHP;
			castPlayerSkill(10001, mob0.GridX, mob0.GridY);
			Assert(mob0.CurHP == mob0.MaxHP, "216d: Normal attack missed stealthed mob");
			castPlayerSkill(25067, mob0.GridX, mob0.GridY);
			Assert(mob0.CurHP < mob0.MaxHP, "216d: 25067 熾 ignored Stealth and dealt damage");

			// 15166 極 ignores GaiaGuard shield
			stType.GetMethod("ClearAll").Invoke(mob0Status, null);
			mob0.CurHP = mob0.MaxHP;
			hpBefore = mob0.CurHP;
			castPlayerSkill(15166, mob0.GridX, mob0.GridY);
			int windDsNoShield = hpBefore - mob0.CurHP;
			stType.GetField("GaiaGuardTurns").SetValue(mob0Status, 3);
			mob0.CurHP = mob0.MaxHP;
			hpBefore = mob0.CurHP;
			castPlayerSkill(15166, mob0.GridX, mob0.GridY);
			int windDsVsGaia = hpBefore - mob0.CurHP;
			Assert(windDsNoShield > 0 && windDsVsGaia > (int)(windDsNoShield * 0.75),
				"216d: 15166 極 ignored GaiaGuard (" + windDsVsGaia + " vs " + windDsNoShield + ")");

			// 15222 崩, 15225 凝, 25147 致命一擊
			stType.GetMethod("ClearAll").Invoke(mob0Status, null);
			mob0.CurHP = mob0.MaxHP;
			castPlayerSkill(15222, mob0.GridX, mob0.GridY);
			Assert(mob0.CurHP < mob0.MaxHP, "216d: 15222 崩 dealt high Earth damage");

			stType.GetMethod("ClearAll").Invoke(mob0Status, null);
			mob0.CurHP = mob0.MaxHP;
			castPlayerSkill(15225, mob0.GridX, mob0.GridY);
			Assert(mob0.CurHP < mob0.MaxHP, "216d: 15225 凝 dealt high Water damage");

			stType.GetMethod("ClearAll").Invoke(mob0Status, null);
			mob0.CurHP = mob0.MaxHP;
			hpBefore = mob0.CurHP;
			castPlayerSkill(25147, mob0.GridX, mob0.GridY);
			int fatalDmg = hpBefore - mob0.CurHP;
			Assert(fatalDmg > 0, "216d: 25147 致命一擊 dealt burst damage (" + fatalDmg + ")");

			// 216e: All 10 new status fields tick on TickRound and zero on ClearAll()
			stType.GetMethod("ClearAll").Invoke(pStatus, null);
			string[] newFields = new string[]
			{
				"MagicReflectTurns", "StatusImmuneTurns", "CurseTurns", "NoReviveTurns", "ProphecyTurns",
				"DustSealTurns", "ShrinkTurns", "StealthTurns", "GaiaGuardTurns", "ZephyrTurns"
			};
			for (int i = 0; i < newFields.Length; i++)
			{
				stType.GetField(newFields[i]).SetValue(pStatus, 2);
			}
			stType.GetMethod("TickRound").Invoke(pStatus, null);
			Assert((int)stType.GetField("MagicReflectTurns").GetValue(pStatus) == 1 &&
				(int)stType.GetField("StatusImmuneTurns").GetValue(pStatus) == 1 &&
				(int)stType.GetField("NoReviveTurns").GetValue(pStatus) == 1 &&
				(int)stType.GetField("ProphecyTurns").GetValue(pStatus) == 1 &&
				(int)stType.GetField("StealthTurns").GetValue(pStatus) == 1 &&
				(int)stType.GetField("GaiaGuardTurns").GetValue(pStatus) == 1 &&
				(int)stType.GetField("ZephyrTurns").GetValue(pStatus) == 1,
				"216e: TickRound decremented active status turns (2 -> 1)");
			stType.GetMethod("ClearAll").Invoke(pStatus, null);
			for (int i = 0; i < newFields.Length; i++)
			{
				Assert((int)stType.GetField(newFields[i]).GetValue(pStatus) == 0,
					"216e: ClearAll zeroed " + newFields[i]);
			}
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			for (byte s = 1; s <= 6; s++)
			{
				p1[s].Clear();
				if (savedEquips[s].ItemID != 0) p1[s].CopyFrom(savedEquips[s]);
			}
			p1.SetBaseStat((byte)28, prevStr);
			p1.SetBaseStat((byte)29, prevInt);
			p1.SetBaseStat((byte)30, prevAgi);
			p1.SetBaseStat((byte)27, prevCon);
			p1.SetBaseStat((byte)31, prevWis);
			p1.Job = prevJob;
			p1.Element = prevElem;
			p1.FillHP();
			p1.FillSP();
			DrainOutgoingPackets(p1);
		}
	}

	public static void T217_Battle_StatusOffset102ClassificationAndAC53VisualSync(Phase4Ctx c)
	{
		Player p1 = c.P1; uint cid1 = c.Cid1; GameMap sharedMap = c.Map;
		Console.WriteLine("[Test 217] Skill.dat +102 Status Classification & S->C AC 53,1 Visual Sync");

		// 217a. Verify SkillDatLoader offset +102 classification and EffectType == 15 exclusions
		SkillInfo sk25267 = SkillDatLoader.Get(25267);
		Assert(sk25267 != null && sk25267.StatusType == BattleStatusType.Freeze,
			"217a: 25267 (寒冰吹雪) classified as Freeze (actual=" + (sk25267 != null ? sk25267.StatusType.ToString() : "null") + ")");

		SkillInfo sk11051 = SkillDatLoader.Get(11051);
		Assert(sk11051 != null && sk11051.StatusType == BattleStatusType.Freeze,
			"217a: 11051 (冰凍術) classified as Freeze (actual=" + (sk11051 != null ? sk11051.StatusType.ToString() : "null") + ")");

		SkillInfo sk15035 = SkillDatLoader.Get(15035);
		Assert(sk15035 != null && sk15035.StatusType == BattleStatusType.Stone,
			"217a: 15035 (石化術) classified as Stone (actual=" + (sk15035 != null ? sk15035.StatusType.ToString() : "null") + ")");

		SkillInfo sk15032 = SkillDatLoader.Get(15032);
		Assert(sk15032 != null && sk15032.StatusType == BattleStatusType.Seal,
			"217a: 15032 (咒縛術) classified as Seal (actual=" + (sk15032 != null ? sk15032.StatusType.ToString() : "null") + ")");

		SkillInfo sk25285 = SkillDatLoader.Get(25285);
		Assert(sk25285 != null && sk25285.StatusType == BattleStatusType.Sleep,
			"217a: 25285 (哈比睡眠) classified as Sleep (actual=" + (sk25285 != null ? sk25285.StatusType.ToString() : "null") + ")");

		SkillInfo sk11003 = SkillDatLoader.Get(11003);
		Assert(sk11003 != null && sk11003.StatusType == BattleStatusType.Confuse && SkillDatLoader.GetDebuffKind(sk11003) == BattleDebuffKind.None,
			"217a: 11003 (混亂術) classified as Confuse & not stat debuff (actual=" + (sk11003 != null ? sk11003.StatusType.ToString() : "null") + ")");

		SkillInfo sk11002 = SkillDatLoader.Get(11002);
		Assert(sk11002 != null && sk11002.StatusType == BattleStatusType.Poison && SkillDatLoader.GetDebuffKind(sk11002) == BattleDebuffKind.None,
			"217a: 11002 (中毒術) classified as Poison & not stat debuff (actual=" + (sk11002 != null ? sk11002.StatusType.ToString() : "null") + ")");

		SkillInfo sk15187 = SkillDatLoader.Get(15187);
		Assert(sk15187 != null && sk15187.StatusType == BattleStatusType.None,
			"217a: 15187 (塵封術) remains StatusType.None (actual=" + (sk15187 != null ? sk15187.StatusType.ToString() : "null") + ")");

		SkillInfo sk11056 = SkillDatLoader.Get(11056);
		Assert(sk11056 != null && sk11056.StatusType == BattleStatusType.None && SkillDatLoader.GetDebuffKind(sk11056) == BattleDebuffKind.Spd,
			"217a: 11056 (降敏術) remains StatusType.None and Spd debuff");

		SkillInfo sk11073 = SkillDatLoader.Get(11073);
		Assert(sk11073 != null && sk11073.StatusType == BattleStatusType.None,
			"217a: 11073 (碎盾術) remains StatusType.None");

		ushort prevWis = p1.Wis;
		byte prevActivePet = p1.ActivePetSlot;
		PetData snowPet = null;

		Func<List<byte[]>, byte, byte, byte, ushort, bool> hasAc53 = delegate(List<byte[]> pkts, byte gx, byte gy, byte slotType, ushort skillId)
		{
			if (pkts == null) return false;
			for (int i = 0; i < pkts.Count; i++)
			{
				byte[] b = pkts[i];
				if (b != null && b.Length >= 11 && b[4] == 53 && b[5] == 1 &&
					b[6] == gx && b[7] == gy && b[8] == slotType && BitConverter.ToUInt16(b, 9) == skillId)
				{
					return true;
				}
			}
			return false;
		};

		try
		{
			BattleManager.ForceClear(cid1);
			p1.CurMap = sharedMap;
			p1.SetBaseStat((byte)33, (ushort)250);
			p1.FillHP();
			p1.FillSP();

			// Add a pet with 25267 (寒冰吹雪) and high WIS to simulate Snow Maiden
			snowPet = PetHelper.CreateByNpcId(14162);
			Assert(snowPet != null, "217b: Created test pet");
			snowPet.Wis = 250;
			snowPet.SkillIDs[0] = 25267;
			snowPet.SkillLvs[0] = 10;
			snowPet.CurHP = snowPet.FullHP;
			snowPet.CurSP = snowPet.FullSP;
			Assert(p1.AddPet(snowPet, false), "217b: Added test pet");
			p1.SetActivePet(snowPet.Slot, false);

			List<NpcInfo> mobs = new List<NpcInfo>();
			mobs.Add(new NpcInfo { NpcID = 17002, Name = "StatusDummy", Level = 10, HP = 5000, SP = 50, STR = 30, CON = 20, INT = 5, WIS = 5, AGI = 10 });
			Assert(BattleManager.StartWildBattle(p1, mobs, 140), "217b: Started wild battle");
			DrainOutgoingPackets(p1);

			object sessDict = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
			object[] tArgs = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, tArgs) && tArgs[1] != null, "217b: Retrieved BattleSession");
			object sess = tArgs[1];
			Type sessType = sess.GetType();
			System.Collections.IList partsList = (System.Collections.IList)sessType.GetField("Participants").GetValue(sess);
			object part0 = partsList[0];
			List<Game.Battle.MobFighter> mobList = (List<Game.Battle.MobFighter>)sessType.GetField("Mobs").GetValue(sess);
			Game.Battle.MobFighter mob0 = mobList[0];

			MethodInfo getMobStatusMi = typeof(BattleManager).GetMethod("GetMobStatus", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo execSkillMi = typeof(BattleManager).GetMethod("ExecuteParticipantSkillTurn", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo execPetMi = typeof(BattleManager).GetMethod("ExecuteParticipantPetTurn", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo procRoundMi = typeof(BattleManager).GetMethod("ProcessRoundStartStatuses", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo dispatchNextMi = typeof(BattleManager).GetMethod("DispatchNextTurn", BindingFlags.NonPublic | BindingFlags.Static);
			Type pendingTurnType = typeof(BattleManager).GetNestedType("PendingTurn", BindingFlags.NonPublic);
			object turnQueueObj = sessType.GetField("TurnQueue").GetValue(sess);
			MethodInfo tqClearMi = turnQueueObj.GetType().GetMethod("Clear");
			MethodInfo tqEnqueueMi = turnQueueObj.GetType().GetMethod("Enqueue");

			object mob0Status = getMobStatusMi.Invoke(null, new object[] { sess, mob0 });
			Type stType = mob0Status.GetType();
			MethodInfo stHas = stType.GetMethod("Has");
			MethodInfo stClearAll = stType.GetMethod("ClearAll");
			MethodInfo stApply = stType.GetMethod("Apply");
			MethodInfo stSetVisual = stType.GetMethod("SetVisualSkill");

			// 217b. Pet casts 25267 (寒冰吹雪) -> Freeze applied, AC 53,1(slot=1, skill=25267) sent, mob skips turn
			bool freezeApplied = false;
			List<byte[]> freezePkts = null;
			for (int attempt = 0; attempt < 25 && !freezeApplied; attempt++)
			{
				snowPet.CurSP = snowPet.FullSP;
				DrainOutgoingPackets(p1);
				object petTurn = Activator.CreateInstance(pendingTurnType);
				pendingTurnType.GetField("ActorIndex").SetValue(petTurn, -1);
				pendingTurnType.GetField("ParticipantIndex").SetValue(petTurn, 0);
				pendingTurnType.GetField("DstX").SetValue(petTurn, mob0.GridX);
				pendingTurnType.GetField("DstY").SetValue(petTurn, mob0.GridY);
				pendingTurnType.GetField("SkillId").SetValue(petTurn, (ushort)25267);
				execPetMi.Invoke(null, new object[] { sess, part0, snowPet, petTurn });
				freezePkts = DrainOutgoingPackets(p1);
				freezeApplied = (bool)stHas.Invoke(mob0Status, new object[] { BattleStatusType.Freeze });
			}
			Assert(freezeApplied, "217b: Pet skill 25267 applied Freeze to mob");
			Assert(hasAc53(freezePkts, mob0.GridX, mob0.GridY, 1, 25267),
				"217b: AC 53,1 sent with grid=(" + mob0.GridX + "," + mob0.GridY + ") slot=1 skill=25267");

			// Frozen mob skips its next turn without attacking player or pet
			int p1HpBefore = p1.CurHP;
			int petHpBefore = snowPet.CurHP;
			object mobTurn = Activator.CreateInstance(pendingTurnType);
			pendingTurnType.GetField("ActorIndex").SetValue(mobTurn, 1);
			pendingTurnType.GetField("DstX").SetValue(mobTurn, (byte)4);
			pendingTurnType.GetField("DstY").SetValue(mobTurn, (byte)2);
			pendingTurnType.GetField("SkillId").SetValue(mobTurn, (ushort)10001);
			Type turnGroupType = typeof(BattleManager).GetNestedType("TurnGroup", BindingFlags.NonPublic);
			object mobGroup = Activator.CreateInstance(turnGroupType);
			object mobGroupTurns = turnGroupType.GetField("Turns").GetValue(mobGroup);
			mobGroupTurns.GetType().GetMethod("Add").Invoke(mobGroupTurns, new object[] { mobTurn });
			tqClearMi.Invoke(turnQueueObj, null);
			tqEnqueueMi.Invoke(turnQueueObj, new object[] { mobGroup });
			dispatchNextMi.Invoke(null, new object[] { sess });
			List<byte[]> skipPkts = DrainOutgoingPackets(p1);
			Assert(p1.CurHP == p1HpBefore && snowPet.CurHP == petHpBefore,
				"217b: Frozen mob skipped turn without dealing damage");
			Assert(HasAC50EffectCode(skipPkts, BattleManager.EffectCodeFreeze),
				"217b: Frozen mob skip emitted AC 50,1 EffectCodeFreeze (201)");

			// Expire Freeze via ProcessRoundStartStatuses -> AC 53,1(slot=1, skill=0) clears visual
			bool clearedOnExpire = false;
			for (int r = 0; r < 5 && !clearedOnExpire; r++)
			{
				DrainOutgoingPackets(p1);
				procRoundMi.Invoke(null, new object[] { sess });
				List<byte[]> expPkts = DrainOutgoingPackets(p1);
				if (hasAc53(expPkts, mob0.GridX, mob0.GridY, 1, 0))
				{
					clearedOnExpire = true;
				}
			}
			Assert(clearedOnExpire && !(bool)stHas.Invoke(mob0Status, new object[] { BattleStatusType.Freeze }),
				"217b: AC 53,1(slot=1, skill=0) cleared Freeze visual on expiration");

			// 217c. Player casts 11003 (混亂術) & 11002 (中毒術) -> status applied & AC 53,1 sent
			stClearAll.Invoke(mob0Status, null);
			bool confuseApplied = false;
			List<byte[]> confusePkts = null;
			for (int attempt = 0; attempt < 25 && !confuseApplied; attempt++)
			{
				p1.CurSP = Math.Max(p1.FullSP, 300);
				DrainOutgoingPackets(p1);
				object pt = Activator.CreateInstance(pendingTurnType);
				pendingTurnType.GetField("ActorIndex").SetValue(pt, 0);
				pendingTurnType.GetField("ParticipantIndex").SetValue(pt, 0);
				pendingTurnType.GetField("DstX").SetValue(pt, mob0.GridX);
				pendingTurnType.GetField("DstY").SetValue(pt, mob0.GridY);
				pendingTurnType.GetField("SkillId").SetValue(pt, (ushort)11003);
				execSkillMi.Invoke(null, new object[] { sess, part0, pt });
				confusePkts = DrainOutgoingPackets(p1);
				confuseApplied = (bool)stHas.Invoke(mob0Status, new object[] { BattleStatusType.Confuse });
			}
			Assert(confuseApplied, "217c: 11003 (混亂術) applied Confuse to mob");
			Assert(hasAc53(confusePkts, mob0.GridX, mob0.GridY, 2, 11003),
				"217c: AC 53,1 sent with slot=2 skill=11003 for Confuse");

			bool poisonApplied = false;
			List<byte[]> poisonPkts = null;
			for (int attempt = 0; attempt < 25 && !poisonApplied; attempt++)
			{
				p1.CurSP = Math.Max(p1.FullSP, 300);
				DrainOutgoingPackets(p1);
				object pt = Activator.CreateInstance(pendingTurnType);
				pendingTurnType.GetField("ActorIndex").SetValue(pt, 0);
				pendingTurnType.GetField("ParticipantIndex").SetValue(pt, 0);
				pendingTurnType.GetField("DstX").SetValue(pt, mob0.GridX);
				pendingTurnType.GetField("DstY").SetValue(pt, mob0.GridY);
				pendingTurnType.GetField("SkillId").SetValue(pt, (ushort)11002);
				execSkillMi.Invoke(null, new object[] { sess, part0, pt });
				poisonPkts = DrainOutgoingPackets(p1);
				poisonApplied = (bool)stHas.Invoke(mob0Status, new object[] { BattleStatusType.Poison });
			}
			Assert(poisonApplied, "217c: 11002 (中毒術) applied Poison to mob");
			Assert(hasAc53(poisonPkts, mob0.GridX, mob0.GridY, 3, 11002),
				"217c: AC 53,1 sent with slot=3 skill=11002 for Poison");

			// 217d. Shared slotType=1 protection on partial expire + clear on mob death
			stClearAll.Invoke(mob0Status, null);
			stApply.Invoke(mob0Status, new object[] { BattleStatusType.Freeze, 2 });
			stSetVisual.Invoke(mob0Status, new object[] { BattleStatusType.Freeze, (ushort)25267 });
			stApply.Invoke(mob0Status, new object[] { BattleStatusType.Seal, 1 });
			stSetVisual.Invoke(mob0Status, new object[] { BattleStatusType.Seal, (ushort)15032 });
			DrainOutgoingPackets(p1);
			procRoundMi.Invoke(null, new object[] { sess });
			List<byte[]> partialExpPkts = DrainOutgoingPackets(p1);
			Assert(hasAc53(partialExpPkts, mob0.GridX, mob0.GridY, 1, 25267) && !hasAc53(partialExpPkts, mob0.GridX, mob0.GridY, 1, 0),
				"217d: Expiring Seal while Freeze remains refreshes slot=1 with 25267 instead of clearing");

			// Killing frozen mob emits AC 53,1(slot=1, skill=0)
			mob0.CurHP = 1;
			DrainOutgoingPackets(p1);
			object killTurn = Activator.CreateInstance(pendingTurnType);
			pendingTurnType.GetField("ActorIndex").SetValue(killTurn, 0);
			pendingTurnType.GetField("ParticipantIndex").SetValue(killTurn, 0);
			pendingTurnType.GetField("DstX").SetValue(killTurn, mob0.GridX);
			pendingTurnType.GetField("DstY").SetValue(killTurn, mob0.GridY);
			pendingTurnType.GetField("SkillId").SetValue(killTurn, (ushort)10001);
			execSkillMi.Invoke(null, new object[] { sess, part0, killTurn });
			List<byte[]> deathPkts = DrainOutgoingPackets(p1);
			Assert(mob0.CurHP <= 0 && hasAc53(deathPkts, mob0.GridX, mob0.GridY, 1, 0),
				"217d: Mob death emitted AC 53,1(slot=1, skill=0) to clear Freeze visual");
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			if (snowPet != null)
			{
				p1.RemovePet(snowPet.Slot, false);
			}
			p1.SetActivePet(prevActivePet, false);
			p1.SetBaseStat((byte)33, prevWis);
			p1.FillHP();
			p1.FillSP();
			DrainOutgoingPackets(p1);
		}
	}


	public static void T231_Battle_FleeFormulaAndPetFleeFlow(Phase4Ctx c)
	{
		Console.WriteLine("[T231] Battle Flee Formula Floor/Monotonicity & Pet 60041 Flee Flow (Normal + NoFlee + Dead Hero)");
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		byte prevActivePet = p1.ActivePetSlot;
		PetData addedPet = null;

		try
		{
			BattleManager.ForceClear(cid1);
			p1.CurMap = c.Map;
			p1.FillHP();
			p1.FillSP();

			// 231a. CalcFleeChance cross-level negative diff floor (>= 40), speed monotonicity, and equipBonus
			int crossLvBase = BattleManager.CalcFleeChance(40, 50, 175, 200, 0);
			Assert(crossLvBase >= 40 && crossLvBase <= 95,
				"231a: Cross-level flee (Lv.40 vs Lv.175) maintains >= 40% floor (got " + crossLvBase + "%)");
			int crossLvSlow = BattleManager.CalcFleeChance(40, 50, 175, 300, 0);
			int crossLvFast = BattleManager.CalcFleeChance(40, 300, 175, 100, 0);
			Assert(crossLvFast > crossLvSlow,
				"231a: Higher SPD raises flee chance under negative level diff (" + crossLvSlow + "% -> " + crossLvFast + "%)");
			int crossLvBoost = BattleManager.CalcFleeChance(40, 50, 175, 200, 50);
			int crossLvCap = BattleManager.CalcFleeChance(40, 300, 175, 100, 80);
			Assert(crossLvBoost > crossLvBase && crossLvCap == 100,
				"231a: equipBonus raises flee chance and caps at 100% (base=" + crossLvBase + "%, boost=" + crossLvBoost + "%, cap=" + crossLvCap + "%)");

			addedPet = PetHelper.CreateByNpcId(14162);
			addedPet.Level = 50;
			addedPet.Agi = 200;
			addedPet.FullRestore();
			p1.AddPet(addedPet, false);
			p1.SetActivePet(addedPet.Slot, false);

			// 231b. NoFlee battle blocks pet 60041 flee without deducting SP or falling into Buff branch
			NpcInfo mobNoFlee = new NpcInfo();
			mobNoFlee.NpcID = 17231; mobNoFlee.Name = "NoFleeDummy"; mobNoFlee.Level = 1;
			mobNoFlee.HP = 5000; mobNoFlee.SP = 50; mobNoFlee.STR = 1; mobNoFlee.CON = 1; mobNoFlee.AGI = 1;
			List<NpcInfo> nfList = new List<NpcInfo>();
			nfList.Add(mobNoFlee);
			Assert(BattleManager.StartWildBattle(p1, nfList, 140), "231b: Started NoFlee test battle");

			object sessDict = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
			MethodInfo tryGetMi = sessDict.GetType().GetMethod("TryGetValue");
			object[] nfArgs = new object[] { cid1, null };
			Assert((bool)tryGetMi.Invoke(sessDict, nfArgs) && nfArgs[1] != null, "231b: Retrieved NoFlee session");
			object nfSess = nfArgs[1];
			Type sessType = nfSess.GetType();
			sessType.GetField("NoFlee").SetValue(nfSess, true);
			System.Collections.IList nfParts = (System.Collections.IList)sessType.GetField("Participants").GetValue(nfSess);
			object nfPart0 = nfParts[0];
			byte petX = (byte)nfPart0.GetType().GetField("PetGridX").GetValue(nfPart0);
			byte petY = (byte)nfPart0.GetType().GetField("PetGridY").GetValue(nfPart0);

			p1.CurHP = 0; // Hero dead, only pet alive
			int petSpBefore = addedPet.CurSP;
			DrainOutgoingPackets(p1);
			BattleManager.OnPlayerAction(p1, petX, petY, petX, petY, 60041);
			List<byte[]> nfPkts = DrainOutgoingPackets(p1);
			ushort skOut; byte hitOut, atkTypeOut, dmgTypeOut, signOut; uint amtOut; int blkCnt;
			bool foundNfFlee = FindAC50ActionBlock(nfPkts, petX, petY, out skOut, out hitOut, out atkTypeOut, out dmgTypeOut, out amtOut, out signOut, out blkCnt);
			Assert(foundNfFlee && skOut == 60041 && hitOut == 0 && atkTypeOut == 17,
				"231b: NoFlee blocked pet 60041 with flee action (sk=" + skOut + ", hit=" + hitOut + ", atkType=" + atkTypeOut + ")");
			Assert(addedPet.CurSP == petSpBefore, "231b: Pet flee did not deduct SP (" + addedPet.CurSP + "/" + petSpBefore + ")");
			Assert(!(bool)sessType.GetField("PendingEnd").GetValue(nfSess) && BattleManager.IsInBattle(cid1),
				"231b: NoFlee battle remained active after blocked pet flee");
			BattleManager.ForceClear(cid1);

			// 231c. Normal battle with dead hero & living pet: pet 60041 flees and ends battle cleanly
			p1.FillHP();
			p1.FillSP();
			addedPet.FullRestore();
			NpcInfo mobFlee = new NpcInfo();
			mobFlee.NpcID = 17232; mobFlee.Name = "FleeDummy"; mobFlee.Level = 1;
			mobFlee.HP = 5000; mobFlee.SP = 50; mobFlee.STR = 1; mobFlee.CON = 1; mobFlee.AGI = 1;
			List<NpcInfo> fList = new List<NpcInfo>();
			fList.Add(mobFlee);
			Assert(BattleManager.StartWildBattle(p1, fList, 140), "231c: Started normal flee battle");

			object[] fArgs = new object[] { cid1, null };
			Assert((bool)tryGetMi.Invoke(sessDict, fArgs) && fArgs[1] != null, "231c: Retrieved normal flee session");
			object fSess = fArgs[1];
			System.Collections.IList fParts = (System.Collections.IList)sessType.GetField("Participants").GetValue(fSess);
			object fPart0 = fParts[0];
			petX = (byte)fPart0.GetType().GetField("PetGridX").GetValue(fPart0);
			petY = (byte)fPart0.GetType().GetField("PetGridY").GetValue(fPart0);

			p1.CurHP = 0; // Hero dead, only pet alive
			petSpBefore = addedPet.CurSP;
			bool petFledOk = false;
			bool sawFleeAtkType = false;
			for (int attempt = 0; attempt < 15 && !petFledOk; attempt++)
			{
				DrainOutgoingPackets(p1);
				BattleManager.OnPlayerAction(p1, petX, petY, petX, petY, 60041);
				List<byte[]> fPkts = DrainOutgoingPackets(p1);
				if (FindAC50ActionBlock(fPkts, petX, petY, out skOut, out hitOut, out atkTypeOut, out dmgTypeOut, out amtOut, out signOut, out blkCnt) &&
					skOut == 60041 && atkTypeOut == 17)
				{
					sawFleeAtkType = true;
				}
				bool pendEnd = (bool)sessType.GetField("PendingEnd").GetValue(fSess);
				bool pendFlee = (bool)sessType.GetField("PendingFlee").GetValue(fSess);
				if (pendEnd && pendFlee)
				{
					petFledOk = true;
					int guard = 6;
					AdvanceBattleQueueToAction(fSess, p1, ref guard);
					if ((bool)sessType.GetField("WaitingForAnim").GetValue(fSess))
					{
						sessType.GetField("LastActionSentAt").SetValue(fSess, DateTime.Now.AddSeconds(-5));
						BattleManager.OnClientAnimDone(p1);
					}
					break;
				}
				int guardNext = 6;
				AdvanceBattleQueueToAction(fSess, p1, ref guardNext);
				if ((bool)sessType.GetField("WaitingForAnim").GetValue(fSess))
				{
					sessType.GetField("LastActionSentAt").SetValue(fSess, DateTime.Now.AddSeconds(-5));
					BattleManager.OnClientAnimDone(p1);
				}
			}
			Assert(sawFleeAtkType, "231c: Pet 60041 routed through flee path (atkType=17), not buff branch");
			Assert(addedPet.CurSP == petSpBefore, "231c: Pet 60041 flee did not consume SP");
			Assert(petFledOk && !BattleManager.IsInBattle(cid1), "231c: Pet flee with dead hero set PendingFlee and exited battle cleanly");
			Assert(p1.CurHP >= 1, "231c: Dead hero restored to at least 1 HP after pet carried them out of battle (hp=" + p1.CurHP + ")");
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			if (addedPet != null)
			{
				p1.RemovePet(addedPet.Slot, false);
			}
			p1.SetActivePet(prevActivePet, false);
			p1.FillHP();
			p1.FillSP();
			DrainOutgoingPackets(p1);
		}
	}

	public static void T232_Battle_DeadHeroAlivePetAndPartySurvival(Phase4Ctx c)
	{
		Console.WriteLine("[T232] Full-Party Survival Boundary: Dead Hero + Alive Pet & Dead Leader + Alive Teammate");
		Player p1 = c.P1;
		Player p2 = c.P2;
		uint cid1 = c.Cid1;
		uint cid2 = c.Cid2;
		byte prevPet1 = p1.ActivePetSlot;
		byte prevPet2 = p2.ActivePetSlot;
		PetData addedPet = null;

		try
		{
			BattleManager.ForceClear(cid1);
			BattleManager.ForceClear(cid2);
			PartyManager.Leave(p2);
			PartyManager.Leave(p1);
			p1.CurMap = c.Map;
			p2.CurMap = c.Map;
			p1.FillHP(); p1.FillSP();
			p2.FillHP(); p2.FillSP();
			p2.SetActivePet(0, false);

			MethodInfo anyAliveMi = typeof(BattleManager).GetMethod("AnyParticipantAlive", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo allReadyMi = typeof(BattleManager).GetMethod("AllParticipantsReady", BindingFlags.NonPublic | BindingFlags.Static);
			object sessDict = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
			MethodInfo tryGetMi = sessDict.GetType().GetMethod("TryGetValue");

			// 232a. Solo + Pet: Hero HP=0, Pet alive -> battle NOT defeat, next round advances with only pet command
			addedPet = PetHelper.CreateByNpcId(14162);
			addedPet.Level = 25;
			addedPet.FullRestore();
			p1.AddPet(addedPet, false);
			p1.SetActivePet(addedPet.Slot, false);

			NpcInfo mob1 = new NpcInfo();
			mob1.NpcID = 17233; mob1.Name = "SurvivePetDummy"; mob1.Level = 1;
			mob1.HP = 5000; mob1.SP = 50; mob1.STR = 1; mob1.CON = 1; mob1.AGI = 1;
			List<NpcInfo> mobs1 = new List<NpcInfo>();
			mobs1.Add(mob1);
			Assert(BattleManager.StartWildBattle(p1, mobs1, 140), "232a: Started solo+pet battle");

			object[] a1 = new object[] { cid1, null };
			Assert((bool)tryGetMi.Invoke(sessDict, a1) && a1[1] != null, "232a: Retrieved solo+pet session");
			object sess1 = a1[1];
			Type sessType = sess1.GetType();
			System.Collections.IList parts1 = (System.Collections.IList)sessType.GetField("Participants").GetValue(sess1);
			object part1 = parts1[0];
			byte petX = (byte)part1.GetType().GetField("PetGridX").GetValue(part1);
			byte petY = (byte)part1.GetType().GetField("PetGridY").GetValue(part1);
			System.Collections.IList sessMobs1 = (System.Collections.IList)sessType.GetField("Mobs").GetValue(sess1);
			Game.Battle.MobFighter mf1 = (Game.Battle.MobFighter)sessMobs1[0];

			p1.CurHP = 0;
			Assert((bool)anyAliveMi.Invoke(null, new object[] { sess1 }), "232a: AnyParticipantAlive is true when hero HP=0 and pet alive");
			Assert(!(bool)allReadyMi.Invoke(null, new object[] { sess1 }), "232a: AllParticipantsReady waits for living pet before input");

			int hpBefore1 = mf1.CurHP;
			BattleManager.OnPlayerAction(p1, petX, petY, mf1.GridX, mf1.GridY, 10001);
			int guard1 = 6;
			AdvanceBattleQueueToAction(sess1, p1, ref guard1);
			if ((bool)sessType.GetField("WaitingForAnim").GetValue(sess1))
			{
				sessType.GetField("LastActionSentAt").SetValue(sess1, DateTime.Now.AddSeconds(-5));
				BattleManager.OnClientAnimDone(p1);
			}
			Assert(BattleManager.IsInBattle(cid1), "232a: Battle did not end in defeat while pet remained alive");
			Assert(mf1.CurHP < hpBefore1, "232a: Round progressed on pet command alone without stalling for dead hero");
			Assert((bool)sessType.GetField("WaitingForAction").GetValue(sess1), "232a: Entered next round WaitingForAction cleanly");
			BattleManager.ForceClear(cid1);

			// 232b. Party co-op: Leader HP=0, Teammate alive -> battle NOT defeat, teammate command advances round
			p1.SetActivePet(0, false);
			p1.FillHP(); p1.FillSP();
			p2.FillHP(); p2.FillSP();
			string partyMsg;
			Assert(PartyManager.Invite(p1, p2, out partyMsg) && PartyManager.AcceptInvite(p2, cid1, out partyMsg),
				"232b: Formed 2-player party");

			NpcInfo mob2 = new NpcInfo();
			mob2.NpcID = 17234; mob2.Name = "SurvivePartyDummy"; mob2.Level = 1;
			mob2.HP = 5000; mob2.SP = 50; mob2.STR = 1; mob2.CON = 1; mob2.AGI = 1;
			List<NpcInfo> mobs2 = new List<NpcInfo>();
			mobs2.Add(mob2);
			Assert(BattleManager.StartWildBattle(p1, mobs2, 140), "232b: Started party battle");

			object[] a2 = new object[] { cid1, null };
			Assert((bool)tryGetMi.Invoke(sessDict, a2) && a2[1] != null, "232b: Retrieved party session");
			object sess2 = a2[1];
			System.Collections.IList parts2 = (System.Collections.IList)sessType.GetField("Participants").GetValue(sess2);
			Assert(parts2.Count == 2, "232b: Party session has 2 participants");
			object partMate = parts2[1];
			byte mateX = (byte)partMate.GetType().GetField("GridX").GetValue(partMate);
			byte mateY = (byte)partMate.GetType().GetField("GridY").GetValue(partMate);
			System.Collections.IList sessMobs2 = (System.Collections.IList)sessType.GetField("Mobs").GetValue(sess2);
			Game.Battle.MobFighter mf2 = (Game.Battle.MobFighter)sessMobs2[0];

			p1.CurHP = 0; // Leader dead, teammate alive
			Assert((bool)anyAliveMi.Invoke(null, new object[] { sess2 }), "232b: AnyParticipantAlive is true when leader HP=0 and teammate alive");
			Assert(!(bool)allReadyMi.Invoke(null, new object[] { sess2 }), "232b: AllParticipantsReady waits for living teammate");

			int hpBefore2 = mf2.CurHP;
			BattleManager.OnPlayerAction(p2, mateX, mateY, mf2.GridX, mf2.GridY, 10001);
			int guard2 = 6;
			AdvanceBattleQueueToAction(sess2, p2, ref guard2);
			Assert(BattleManager.IsInBattle(cid1) && BattleManager.IsInBattle(cid2),
				"232b: Party battle did not end in defeat while teammate remained alive");
			Assert(mf2.CurHP < hpBefore2, "232b: Teammate command advanced round without waiting for dead leader");
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			BattleManager.ForceClear(cid2);
			PartyManager.Leave(p2);
			PartyManager.Leave(p1);
			if (addedPet != null)
			{
				p1.RemovePet(addedPet.Slot, false);
			}
			p1.SetActivePet(prevPet1, false);
			p2.SetActivePet(prevPet2, false);
			p1.FillHP(); p1.FillSP();
			p2.FillHP(); p2.FillSP();
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);
		}
	}

	public static void T233_Battle_ScalingTargetCountAndComboExclusion(Phase4Ctx c)
	{
		Console.WriteLine("[T233] Skill.dat +109..+112 Level-Scaling TargetCount & Multi-Target Combo Exclusion (25266)");
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		byte prevActivePet = p1.ActivePetSlot;
		ushort prevAgi = p1.Agi;
		PetData snowPet = null;

		FieldInfo skDictFi = typeof(SkillDatLoader).GetField("_skills", BindingFlags.NonPublic | BindingFlags.Static);
		Dictionary<ushort, SkillInfo> skDict = (Dictionary<ushort, SkillInfo>)skDictFi.GetValue(null);
		const ushort diamondDustId = 25266;
		bool hadPrev25266 = skDict.ContainsKey(diamondDustId);
		SkillInfo prev25266 = hadPrev25266 ? skDict[diamondDustId] : null;

		try
		{
			BattleManager.ForceClear(cid1);
			p1.CurMap = c.Map;
			p1.FillHP();
			p1.FillSP();

			// 233a. Unit verification of SkillInfo.GetTargetCountForLevel
			SkillInfo synDiamond = new SkillInfo();
			synDiamond.SkillID = diamondDustId;
			synDiamond.Name = "鑽石冰塵";
			synDiamond.EffectType = 2;
			synDiamond.Power = 12.0;
			synDiamond.Scale = 1.0;
			synDiamond.SpCost = 20;
			synDiamond.TargetCount = 1;
			synDiamond.TargetCounts = new byte[] { 1, 2, 2, 4 };

			Assert(synDiamond.GetTargetCountForLevel(1) == 1, "233a: 25266 Lv.1 -> 1 target");
			Assert(synDiamond.GetTargetCountForLevel(3) == 1, "233a: 25266 Lv.3 -> 1 target");
			Assert(synDiamond.GetTargetCountForLevel(4) == 2, "233a: 25266 Lv.4 -> 2 targets");
			Assert(synDiamond.GetTargetCountForLevel(9) == 2, "233a: 25266 Lv.9 -> 2 targets");
			Assert(synDiamond.GetTargetCountForLevel(10) == 4, "233a: 25266 Lv.10 -> 4 targets");
			Assert(synDiamond.GetTargetCountForLevel(12) == 4, "233a: 25266 Lv.12 -> 4 targets");

			SkillInfo legacySk = new SkillInfo();
			legacySk.TargetCount = 3;
			Assert(legacySk.GetTargetCountForLevel(1) == 3 && legacySk.GetTargetCountForLevel(10) == 3,
				"233a: Legacy SkillInfo without TargetCounts falls back to TargetCount=3");

			if (prev25266 != null)
			{
				Assert(prev25266.GetTargetCountForLevel(1) == 1 &&
					prev25266.GetTargetCountForLevel(4) == 2 &&
					prev25266.GetTargetCountForLevel(10) == 4,
					"233a: Loaded Skill.dat 25266 TargetCounts match [1,2,2,4] (lv1=" +
					prev25266.GetTargetCountForLevel(1) + ", lv4=" +
					prev25266.GetTargetCountForLevel(4) + ", lv10=" +
					prev25266.GetTargetCountForLevel(10) + ")");
			}
			else
			{
				skDict[diamondDustId] = synDiamond;
			}

			// 233b. Live battle: Snow Maiden casts Lv.10 25266 (4 targets) while hero attacks same primary target -> NOT merged into single-target combo; all 4 mobs take damage
			snowPet = PetHelper.CreateByNpcId(14162);
			snowPet.Level = 50;
			snowPet.Int = 150;
			snowPet.Agi = 80;
			snowPet.SkillIDs = new ushort[] { diamondDustId, 0, 0 };
			snowPet.SkillLvs = new byte[] { 10, 0, 0 };
			snowPet.FullRestore();
			snowPet.CurSP = Math.Max(snowPet.CurSP, 500);
			p1.AddPet(snowPet, false);
			p1.SetActivePet(snowPet.Slot, false);
			p1.SetBaseStat((byte)30, (ushort)80); // Match SPD with pet so combo would trigger if eligible

			List<NpcInfo> fourMobs = new List<NpcInfo>();
			for (int mi = 0; mi < 4; mi++)
			{
				NpcInfo mInfo = new NpcInfo();
				mInfo.NpcID = (ushort)(17240 + mi);
				mInfo.Name = "IceDustMob" + mi;
				mInfo.Level = 10;
				mInfo.HP = 50000;
				mInfo.SP = 100;
				mInfo.STR = 5; mInfo.CON = 5; mInfo.INT = 5; mInfo.WIS = 5; mInfo.AGI = 1;
				fourMobs.Add(mInfo);
			}
			Assert(BattleManager.StartWildBattle(p1, fourMobs, 140), "233b: Started 4-mob battle with Snow Maiden");

			object sessDict = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
			object[] tArgs = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, tArgs) && tArgs[1] != null, "233b: Retrieved session");
			object sess = tArgs[1];
			Type sessType = sess.GetType();
			System.Collections.IList parts = (System.Collections.IList)sessType.GetField("Participants").GetValue(sess);
			object part0 = parts[0];
			byte pX = (byte)part0.GetType().GetField("GridX").GetValue(part0);
			byte pY = (byte)part0.GetType().GetField("GridY").GetValue(part0);
			byte petX = (byte)part0.GetType().GetField("PetGridX").GetValue(part0);
			byte petY = (byte)part0.GetType().GetField("PetGridY").GetValue(part0);
			System.Collections.IList sessMobs = (System.Collections.IList)sessType.GetField("Mobs").GetValue(sess);
			Assert(sessMobs.Count == 4, "233b: Session spawned 4 mobs");
			Game.Battle.MobFighter mob0 = (Game.Battle.MobFighter)sessMobs[0];

			// Verify IsComboEligible excludes Lv.10 25266 (targetCount=4 > 1)
			Type pendingTurnType = typeof(BattleManager).GetNestedType("PendingTurn", BindingFlags.NonPublic);
			MethodInfo isComboMi = typeof(BattleManager).GetMethod("IsComboEligible", BindingFlags.NonPublic | BindingFlags.Static);
			object petTurnProbe = Activator.CreateInstance(pendingTurnType);
			pendingTurnType.GetField("ActorIndex").SetValue(petTurnProbe, -1);
			pendingTurnType.GetField("ParticipantIndex").SetValue(petTurnProbe, 0);
			pendingTurnType.GetField("DstX").SetValue(petTurnProbe, mob0.GridX);
			pendingTurnType.GetField("DstY").SetValue(petTurnProbe, mob0.GridY);
			pendingTurnType.GetField("SkillId").SetValue(petTurnProbe, diamondDustId);
			Assert(!(bool)isComboMi.Invoke(null, new object[] { sess, petTurnProbe }),
				"233b: IsComboEligible returns false for Lv.10 25266 (4 targets)");

			// Both hero (10001) and pet (Lv.10 25266) target mob0 in the same round
			DrainOutgoingPackets(p1);
			BattleManager.OnPlayerAction(p1, pX, pY, mob0.GridX, mob0.GridY, 10001);
			BattleManager.OnPlayerAction(p1, petX, petY, mob0.GridX, mob0.GridY, diamondDustId);
			int guard = 10;
			AdvanceBattleQueueToAction(sess, p1, ref guard);

			int damagedCount = 0;
			for (int mi = 0; mi < sessMobs.Count; mi++)
			{
				Game.Battle.MobFighter mf = (Game.Battle.MobFighter)sessMobs[mi];
				if (mf.CurHP < 50000)
				{
					damagedCount++;
				}
			}
			Assert(damagedCount == 4,
				"233b: Lv.10 25266 hit all 4 mobs despite hero attacking same primary target (damaged=" + damagedCount + "/4)");
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			if (hadPrev25266) skDict[diamondDustId] = prev25266;
			else skDict.Remove(diamondDustId);
			if (snowPet != null)
			{
				p1.RemovePet(snowPet.Slot, false);
			}
			p1.SetActivePet(prevActivePet, false);
			p1.SetBaseStat((byte)30, prevAgi);
			p1.FillHP();
			p1.FillSP();
			DrainOutgoingPackets(p1);
		}
	}

	private static int FindAC50Index(List<byte[]> pkts)
	{
		if (pkts == null) return -1;
		return pkts.FindIndex(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 50 && b[5] == 1; });
	}

	private static int FindAC51StatIndex(List<byte[]> pkts, byte gx, byte gy, byte statType, uint expectedVal)
	{
		if (pkts == null) return -1;
		return pkts.FindIndex(delegate(byte[] b)
		{
			return b != null && b.Length >= 13 &&
				b[4] == 51 && b[5] == 1 &&
				b[6] == gx && b[7] == gy &&
				b[8] == statType &&
				BitConverter.ToUInt32(b, 9) == expectedVal;
		});
	}

	private static int FindPetStatIndex(List<byte[]> pkts, byte slot, byte statId, uint expectedVal)
	{
		if (pkts == null) return -1;
		return pkts.FindIndex(delegate(byte[] b)
		{
			return b != null && b.Length >= 15 &&
				b[4] == 8 && b[5] == 2 && b[6] == 4 &&
				BitConverter.ToUInt16(b, 7) == (ushort)slot &&
				b[9] == statId &&
				BitConverter.ToUInt32(b, 11) == expectedVal;
		});
	}

	private static int FindPetStatAnyValIndex(List<byte[]> pkts, byte slot, byte statId)
	{
		if (pkts == null) return -1;
		return pkts.FindIndex(delegate(byte[] b)
		{
			return b != null && b.Length >= 15 &&
				b[4] == 8 && b[5] == 2 && b[6] == 4 &&
				BitConverter.ToUInt16(b, 7) == (ushort)slot &&
				b[9] == statId;
		});
	}

	public static void T234_Battle_ImmediateHpSpSync_MobAndCounter(Phase4Ctx c)
	{
		Console.WriteLine("[T234] Immediate AC 51,1 + SendPetStat (AC 8,2) Sync Order: Mob Single/AoE & Counter");
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		byte prevActivePet = p1.ActivePetSlot;
		PetData syncPet = null;

		FieldInfo skDictFi = typeof(SkillDatLoader).GetField("_skills", BindingFlags.NonPublic | BindingFlags.Static);
		Dictionary<ushort, SkillInfo> skDict = (Dictionary<ushort, SkillInfo>)skDictFi.GetValue(null);
		const ushort synAoeId = 65234;
		bool hadPrevAoe = skDict.ContainsKey(synAoeId);
		SkillInfo prevAoe = hadPrevAoe ? skDict[synAoeId] : null;

		try
		{
			BattleManager.ForceClear(cid1);
			p1.CurMap = c.Map;
			p1.FillHP();
			p1.FillSP();

			syncPet = PetHelper.CreateByNpcId(14162);
			syncPet.Level = 30;
			syncPet.Con = 80;
			syncPet.FullRestore();
			syncPet.Amity = 10;
			p1.AddPet(syncPet, false);
			p1.SetActivePet(syncPet.Slot, false);

			NpcInfo mobInfo = new NpcInfo();
			mobInfo.NpcID = 17250;
			mobInfo.Name = "SyncTestMob";
			mobInfo.Level = 30;
			mobInfo.HP = 50000;
			mobInfo.SP = 500;
			mobInfo.STR = 120; mobInfo.CON = 30; mobInfo.INT = 120; mobInfo.WIS = 20; mobInfo.AGI = 20;
			List<NpcInfo> mobInfos = new List<NpcInfo>();
			mobInfos.Add(mobInfo);
			Assert(BattleManager.StartWildBattle(p1, mobInfos, 140), "234: Started wild battle");

			object sessDict = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
			object[] tArgs = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, tArgs) && tArgs[1] != null, "234: Retrieved session");
			object sess = tArgs[1];
			Type sessType = sess.GetType();
			System.Collections.IList parts = (System.Collections.IList)sessType.GetField("Participants").GetValue(sess);
			object part0 = parts[0];
			Type partType = part0.GetType();
			byte pX = (byte)partType.GetField("GridX").GetValue(part0);
			byte pY = (byte)partType.GetField("GridY").GetValue(part0);
			byte petX = (byte)partType.GetField("PetGridX").GetValue(part0);
			byte petY = (byte)partType.GetField("PetGridY").GetValue(part0);
			object playerStatus = partType.GetField("PlayerStatus").GetValue(part0);
			System.Collections.IList sessMobs = (System.Collections.IList)sessType.GetField("Mobs").GetValue(sess);
			Game.Battle.MobFighter mob0 = (Game.Battle.MobFighter)sessMobs[0];

			MethodInfo execMobMi = typeof(BattleManager).GetMethod("ExecuteMobTurn", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo mobCounterMi = typeof(BattleManager).GetMethod("TryTriggerMobCounter", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo getMobStMi = typeof(BattleManager).GetMethod("GetMobStatus", BindingFlags.NonPublic | BindingFlags.Static);
			Assert(execMobMi != null && mobCounterMi != null && getMobStMi != null, "234: Resolved BattleManager methods");

			// 234a. Mob single-target attack hits pet -> AC 50,1 -> AC 51,1 (pet HP) + SendPetStat (AC 8,2 HP)
			mob0.SkillIDs = new ushort[0];
			playerStatus.GetType().GetMethod("ApplyInvisible").Invoke(playerStatus, new object[] { 2 });
			int petHpBeforeSingle = syncPet.CurHP;
			DrainOutgoingPackets(p1);
			execMobMi.Invoke(null, new object[] { sess, mob0 });
			List<byte[]> singlePkts = DrainOutgoingPackets(p1);
			playerStatus.GetType().GetMethod("ClearInvisible").Invoke(playerStatus, null);

			Assert(syncPet.CurHP < petHpBeforeSingle, "234a: Mob single hit damaged pet (" + petHpBeforeSingle + " -> " + syncPet.CurHP + ")");
			int idx50Single = FindAC50Index(singlePkts);
			int idx51SinglePet = FindAC51StatIndex(singlePkts, petX, petY, BattleManager.EffectCodeHp, (uint)Math.Max(0, syncPet.CurHP));
			int idxHudSinglePet = FindPetStatIndex(singlePkts, syncPet.Slot, BattleManager.EffectCodeHp, (uint)Math.Max(0, syncPet.CurHP));
			Assert(idx50Single >= 0 && idx51SinglePet > idx50Single && idxHudSinglePet > idx50Single,
				"234a: Single mob hit emitted AC 50,1(" + idx50Single + ") -> AC 51,1(" + idx51SinglePet + ") & SendPetStat(" + idxHudSinglePet + ")");

			// 234b. Mob AoE simultaneously kills pet and wounds hero -> AC 50,1 -> AC 51,1 + SendPetStat -> HandlePetDeathInBattle
			SkillInfo aoeSk = new SkillInfo();
			aoeSk.SkillID = synAoeId;
			aoeSk.Name = "SyncTestAoE";
			aoeSk.EffectType = 1;
			aoeSk.Power = 40.0;
			aoeSk.Scale = 1.0;
			aoeSk.TargetCount = 4;
			skDict[synAoeId] = aoeSk;

			p1.FillHP();
			int heroHpBeforeAoe = p1.CurHP;
			syncPet.CurHP = 1;
			syncPet.Amity = 10;
			partType.GetField("PetDeathProcessed").SetValue(part0, false);
			mob0.SkillIDs = new ushort[] { synAoeId };

			DrainOutgoingPackets(p1);
			execMobMi.Invoke(null, new object[] { sess, mob0 });
			List<byte[]> aoePkts = DrainOutgoingPackets(p1);

			Assert(syncPet.CurHP == 0 && p1.CurHP < heroHpBeforeAoe,
				"234b: Mob AoE killed pet (hp=" + syncPet.CurHP + ") and wounded hero (" + heroHpBeforeAoe + " -> " + p1.CurHP + ")");
			int idx50Aoe = FindAC50Index(aoePkts);
			int idx51AoeHero = FindAC51StatIndex(aoePkts, pX, pY, BattleManager.EffectCodeHp, (uint)Math.Max(0, p1.CurHP));
			int idx51AoePet = FindAC51StatIndex(aoePkts, petX, petY, BattleManager.EffectCodeHp, 0u);
			int idxHudAoePet = FindPetStatIndex(aoePkts, syncPet.Slot, BattleManager.EffectCodeHp, 0u);
			int idxDeathAllStats = FindPetStatAnyValIndex(aoePkts, syncPet.Slot, 35); // SendPetAllStats from OnPetDeath
			Assert(idx50Aoe >= 0 && idx51AoeHero > idx50Aoe && idx51AoePet > idx50Aoe && idxHudAoePet > idx50Aoe,
				"234b: AoE emitted AC 50,1(" + idx50Aoe + ") before Hero AC 51,1(" + idx51AoeHero + "), Pet AC 51,1(" + idx51AoePet + "), SendPetStat(" + idxHudAoePet + ")");
			Assert(idxDeathAllStats > idx51AoePet && idxDeathAllStats > idxHudAoePet,
				"234b: HandlePetDeathInBattle(" + idxDeathAllStats + ") ran strictly after Pet AC 51,1(" + idx51AoePet + ") & SendPetStat(" + idxHudAoePet + ")");

			// 234c. Mob counter (TryTriggerMobCounter) hits pet -> AC 50,1 -> AC 51,1 + SendPetStat
			p1.RevivePet(syncPet.Slot, syncPet.FullHP, syncPet.FullSP, false, false);
			partType.GetField("PetDeathProcessed").SetValue(part0, false);
			object mobSt = getMobStMi.Invoke(null, new object[] { sess, mob0 });
			mobSt.GetType().GetMethod("ApplyCounter").Invoke(mobSt, new object[] { 3, 1.0 });

			BattleManager.ComboActionBlock counterBlock = new BattleManager.ComboActionBlock();
			counterBlock.SrcX = petX;
			counterBlock.SrcY = petY;
			counterBlock.SkillId = 10001;
			BattleManager.BattleTargetResult ctr = new BattleManager.BattleTargetResult();
			ctr.DstX = mob0.GridX;
			ctr.DstY = mob0.GridY;
			ctr.Hit = 1;
			counterBlock.Targets.Add(ctr);

			int petHpBeforeCounter = syncPet.CurHP;
			DrainOutgoingPackets(p1);
			mobCounterMi.Invoke(null, new object[] { sess, part0, true, (ushort)10001, null, counterBlock });
			List<byte[]> counterPkts = DrainOutgoingPackets(p1);

			Assert(syncPet.CurHP < petHpBeforeCounter,
				"234c: Mob counter damaged pet (" + petHpBeforeCounter + " -> " + syncPet.CurHP + ")");
			int idx50Ctr = FindAC50Index(counterPkts);
			int idx51CtrPet = FindAC51StatIndex(counterPkts, petX, petY, BattleManager.EffectCodeHp, (uint)Math.Max(0, syncPet.CurHP));
			int idxHudCtrPet = FindPetStatIndex(counterPkts, syncPet.Slot, BattleManager.EffectCodeHp, (uint)Math.Max(0, syncPet.CurHP));
			Assert(idx50Ctr >= 0 && idx51CtrPet > idx50Ctr && idxHudCtrPet > idx50Ctr,
				"234c: Mob counter emitted AC 50,1(" + idx50Ctr + ") -> AC 51,1(" + idx51CtrPet + ") & SendPetStat(" + idxHudCtrPet + ")");
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			if (hadPrevAoe) skDict[synAoeId] = prevAoe;
			else skDict.Remove(synAoeId);
			if (syncPet != null)
			{
				p1.RemovePet(syncPet.Slot, false);
			}
			p1.SetActivePet(prevActivePet, false);
			p1.FillHP();
			p1.FillSP();
			DrainOutgoingPackets(p1);
		}
	}

	public static void T235_Battle_ImmediateHpSpSync_ItemConfuseReviveHeal(Phase4Ctx c)
	{
		Console.WriteLine("[T235] Immediate AC 51,1 + SendPetStat (AC 8,2) Sync: Item, Confuse, Revive & Ally Heal");
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		byte prevActivePet = p1.ActivePetSlot;
		PetData syncPet = null;

		try
		{
			BattleManager.ForceClear(cid1);
			p1.CurMap = c.Map;
			p1.FillHP();
			p1.FillSP();

			syncPet = PetHelper.CreateByNpcId(14162);
			syncPet.Level = 30;
			syncPet.Con = 80;
			syncPet.FullRestore();
			syncPet.Amity = 10;
			p1.AddPet(syncPet, false);
			p1.SetActivePet(syncPet.Slot, false);

			NpcInfo mobInfo = new NpcInfo();
			mobInfo.NpcID = 17251;
			mobInfo.Name = "SyncTestMob2";
			mobInfo.Level = 20;
			mobInfo.HP = 50000;
			mobInfo.SP = 500;
			mobInfo.STR = 40; mobInfo.CON = 20; mobInfo.INT = 40; mobInfo.WIS = 10; mobInfo.AGI = 10;
			List<NpcInfo> mobInfos = new List<NpcInfo>();
			mobInfos.Add(mobInfo);
			Assert(BattleManager.StartWildBattle(p1, mobInfos, 140), "235: Started wild battle");

			object sessDict = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
			object[] tArgs = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, tArgs) && tArgs[1] != null, "235: Retrieved session");
			object sess = tArgs[1];
			Type sessType = sess.GetType();
			System.Collections.IList parts = (System.Collections.IList)sessType.GetField("Participants").GetValue(sess);
			object part0 = parts[0];
			Type partType = part0.GetType();
			byte pX = (byte)partType.GetField("GridX").GetValue(part0);
			byte pY = (byte)partType.GetField("GridY").GetValue(part0);
			byte petX = (byte)partType.GetField("PetGridX").GetValue(part0);
			byte petY = (byte)partType.GetField("PetGridY").GetValue(part0);
			System.Collections.IList sessMobs = (System.Collections.IList)sessType.GetField("Mobs").GetValue(sess);
			Game.Battle.MobFighter mob0 = (Game.Battle.MobFighter)sessMobs[0];

			Type pendingTurnType = typeof(BattleManager).GetNestedType("PendingTurn", BindingFlags.NonPublic);
			MethodInfo execItemMi = typeof(BattleManager).GetMethod("ExecuteParticipantItemTurn", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo execConfMi = typeof(BattleManager).GetMethod("ExecuteConfusedTurn", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo execRevMi = typeof(BattleManager).GetMethod("ExecuteReviveSkill", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo execHealMi = typeof(BattleManager).GetMethod("ExecuteAllyHealSkill", BindingFlags.NonPublic | BindingFlags.Static);
			Assert(execItemMi != null && execConfMi != null && execRevMi != null && execHealMi != null, "235: Resolved BattleManager methods");

			// 235a. ExecuteParticipantItemTurn: heal pet, revive pet, heal hero
			p1.Inv.AddItem((ushort)33036, 2); // 活力飲料 (+300 HP / +200 SP)
			p1.Inv.AddItem((ushort)46004, 1); // 鳳凰羽毛 (Revive)

			Action<ushort, byte, byte, byte> invokeItem = delegate(ushort itemId, byte slot, byte dx, byte dy)
			{
				object turn = Activator.CreateInstance(pendingTurnType);
				pendingTurnType.GetField("ActorIndex").SetValue(turn, 0);
				pendingTurnType.GetField("ParticipantIndex").SetValue(turn, 0);
				pendingTurnType.GetField("IsItemUse").SetValue(turn, true);
				pendingTurnType.GetField("ItemId").SetValue(turn, itemId);
				pendingTurnType.GetField("InvSlot").SetValue(turn, slot);
				pendingTurnType.GetField("DstX").SetValue(turn, dx);
				pendingTurnType.GetField("DstY").SetValue(turn, dy);
				execItemMi.Invoke(null, new object[] { sess, part0, turn });
			};

			syncPet.CurHP = Math.Max(1, syncPet.FullHP / 2);
			int petHpBeforeItem = syncPet.CurHP;
			DrainOutgoingPackets(p1);
			invokeItem(33036, FindSlot(p1, 33036), petX, petY);
			List<byte[]> itemPetHealPkts = DrainOutgoingPackets(p1);
			Assert(syncPet.CurHP > petHpBeforeItem, "235a: Item healed pet (" + petHpBeforeItem + " -> " + syncPet.CurHP + ")");
			int i50 = FindAC50Index(itemPetHealPkts);
			int i51 = FindAC51StatIndex(itemPetHealPkts, petX, petY, BattleManager.EffectCodeHp, (uint)syncPet.CurHP);
			int iHud = FindPetStatIndex(itemPetHealPkts, syncPet.Slot, BattleManager.EffectCodeHp, (uint)syncPet.CurHP);
			Assert(i50 >= 0 && i51 > i50 && iHud > i50,
				"235a: Item pet heal emitted AC 50,1(" + i50 + ") -> AC 51,1(" + i51 + ") & SendPetStat(" + iHud + ")");

			syncPet.CurHP = 0;
			DrainOutgoingPackets(p1);
			invokeItem(46004, FindSlot(p1, 46004), petX, petY);
			List<byte[]> itemPetRevPkts = DrainOutgoingPackets(p1);
			Assert(syncPet.CurHP > 0, "235a: Revive item revived pet (hp=" + syncPet.CurHP + ")");
			i50 = FindAC50Index(itemPetRevPkts);
			i51 = FindAC51StatIndex(itemPetRevPkts, petX, petY, BattleManager.EffectCodeHp, (uint)syncPet.CurHP);
			iHud = FindPetStatIndex(itemPetRevPkts, syncPet.Slot, BattleManager.EffectCodeHp, (uint)syncPet.CurHP);
			Assert(i50 >= 0 && i51 > i50 && iHud > i50,
				"235a: Item pet revive emitted AC 50,1(" + i50 + ") -> AC 51,1(" + i51 + ") & SendPetStat(" + iHud + ")");

			p1.CurHP = Math.Max(1, p1.FullHP / 2);
			int heroHpBeforeItem = p1.CurHP;
			DrainOutgoingPackets(p1);
			invokeItem(33036, FindSlot(p1, 33036), pX, pY);
			List<byte[]> itemHeroHealPkts = DrainOutgoingPackets(p1);
			Assert(p1.CurHP > heroHpBeforeItem, "235a: Item healed hero (" + heroHpBeforeItem + " -> " + p1.CurHP + ")");
			i50 = FindAC50Index(itemHeroHealPkts);
			i51 = FindAC51StatIndex(itemHeroHealPkts, pX, pY, BattleManager.EffectCodeHp, (uint)p1.CurHP);
			Assert(i50 >= 0 && i51 > i50,
				"235a: Item hero heal emitted AC 50,1(" + i50 + ") -> AC 51,1(" + i51 + ")");

			// 235b. ExecuteConfusedTurn: hit pet, hit hero, hit mob
			int savedMobHp = mob0.CurHP;
			mob0.CurHP = 0; // pet is sole non-self living target for hero
			syncPet.FullRestore();
			int petHpBeforeConf = syncPet.CurHP;
			DrainOutgoingPackets(p1);
			execConfMi.Invoke(null, new object[] { sess, pX, pY, 80, Affinity.Normal, 2, "Player " + cid1, (ushort)10001 });
			List<byte[]> confPetPkts = DrainOutgoingPackets(p1);
			Assert(syncPet.CurHP < petHpBeforeConf, "235b: Confused hit damaged pet (" + petHpBeforeConf + " -> " + syncPet.CurHP + ")");
			i50 = FindAC50Index(confPetPkts);
			i51 = FindAC51StatIndex(confPetPkts, petX, petY, BattleManager.EffectCodeHp, (uint)Math.Max(0, syncPet.CurHP));
			iHud = FindPetStatIndex(confPetPkts, syncPet.Slot, BattleManager.EffectCodeHp, (uint)Math.Max(0, syncPet.CurHP));
			Assert(i50 >= 0 && i51 > i50 && iHud > i50,
				"235b: Confused pet hit emitted AC 50,1(" + i50 + ") -> AC 51,1(" + i51 + ") & SendPetStat(" + iHud + ")");

			// Confused pet hits hero (mob0 still dead, pet is self -> hero is sole non-self target)
			p1.FillHP();
			int heroHpBeforeConf = p1.CurHP;
			DrainOutgoingPackets(p1);
			execConfMi.Invoke(null, new object[] { sess, petX, petY, 80, Affinity.Normal, 2, "Pet", (ushort)10001 });
			List<byte[]> confHeroPkts = DrainOutgoingPackets(p1);
			Assert(p1.CurHP < heroHpBeforeConf, "235b: Confused hit damaged hero (" + heroHpBeforeConf + " -> " + p1.CurHP + ")");
			i50 = FindAC50Index(confHeroPkts);
			i51 = FindAC51StatIndex(confHeroPkts, pX, pY, BattleManager.EffectCodeHp, (uint)Math.Max(0, p1.CurHP));
			Assert(i50 >= 0 && i51 > i50,
				"235b: Confused hero hit emitted AC 50,1(" + i50 + ") -> AC 51,1(" + i51 + ")");

			// Confused hero hits mob (pet dead, hero is self -> mob0 is sole non-self target)
			mob0.CurHP = savedMobHp;
			syncPet.CurHP = 0;
			int mobHpBeforeConf = mob0.CurHP;
			DrainOutgoingPackets(p1);
			execConfMi.Invoke(null, new object[] { sess, pX, pY, 80, Affinity.Normal, 2, "Player " + cid1, (ushort)10001 });
			List<byte[]> confMobPkts = DrainOutgoingPackets(p1);
			Assert(mob0.CurHP < mobHpBeforeConf, "235b: Confused hit damaged mob (" + mobHpBeforeConf + " -> " + mob0.CurHP + ")");
			i50 = FindAC50Index(confMobPkts);
			i51 = FindAC51StatIndex(confMobPkts, mob0.GridX, mob0.GridY, BattleManager.EffectCodeHp, (uint)Math.Max(0, mob0.CurHP));
			Assert(i50 >= 0 && i51 > i50,
				"235b: Confused mob hit emitted AC 50,1(" + i50 + ") -> AC 51,1(" + i51 + ")");

			// 235c. ExecuteReviveSkill & ExecuteAllyHealSkill on pet and hero
			SkillInfo revSk = new SkillInfo();
			revSk.SkillID = 11053;
			revSk.Name = "SyncTestRevive";
			revSk.EffectType = 8;
			revSk.Power = 20.0;
			revSk.TargetCount = 1;

			syncPet.CurHP = 0;
			partType.GetField("PetDeathProcessed").SetValue(part0, true);
			DrainOutgoingPackets(p1);
			execRevMi.Invoke(null, new object[] { sess, pX, pY, petX, petY, (ushort)11053, revSk, 5, "Player " + cid1, RebornJob.none });
			List<byte[]> revPetPkts = DrainOutgoingPackets(p1);
			Assert(syncPet.CurHP > 0, "235c: ExecuteReviveSkill revived pet (hp=" + syncPet.CurHP + ")");
			i50 = FindAC50Index(revPetPkts);
			i51 = FindAC51StatIndex(revPetPkts, petX, petY, BattleManager.EffectCodeHp, (uint)syncPet.CurHP);
			iHud = FindPetStatIndex(revPetPkts, syncPet.Slot, BattleManager.EffectCodeHp, (uint)syncPet.CurHP);
			Assert(i50 >= 0 && i51 > i50 && iHud > i50,
				"235c: Revive skill on pet emitted AC 50,1(" + i50 + ") -> AC 51,1(" + i51 + ") & SendPetStat(" + iHud + ")");

			p1.CurHP = 0;
			DrainOutgoingPackets(p1);
			execRevMi.Invoke(null, new object[] { sess, petX, petY, pX, pY, (ushort)11053, revSk, 5, "Pet", RebornJob.none });
			List<byte[]> revHeroPkts = DrainOutgoingPackets(p1);
			Assert(p1.CurHP > 0, "235c: ExecuteReviveSkill revived hero (hp=" + p1.CurHP + ")");
			i50 = FindAC50Index(revHeroPkts);
			i51 = FindAC51StatIndex(revHeroPkts, pX, pY, BattleManager.EffectCodeHp, (uint)p1.CurHP);
			Assert(i50 >= 0 && i51 > i50,
				"235c: Revive skill on hero emitted AC 50,1(" + i50 + ") -> AC 51,1(" + i51 + ")");

			SkillInfo healSk = new SkillInfo();
			healSk.SkillID = 11001;
			healSk.Name = "SyncTestHeal";
			healSk.EffectType = 7;
			healSk.Power = 30.0;
			healSk.TargetCount = 1;

			syncPet.CurHP = Math.Max(1, syncPet.FullHP / 2);
			int petHpBeforeHeal = syncPet.CurHP;
			DrainOutgoingPackets(p1);
			execHealMi.Invoke(null, new object[] { sess, part0, false, petX, petY, (ushort)11001, healSk, 100, 5, RebornJob.none, "Player " + cid1 });
			List<byte[]> healPetPkts = DrainOutgoingPackets(p1);
			Assert(syncPet.CurHP > petHpBeforeHeal, "235c: ExecuteAllyHealSkill healed pet (" + petHpBeforeHeal + " -> " + syncPet.CurHP + ")");
			i50 = FindAC50Index(healPetPkts);
			i51 = FindAC51StatIndex(healPetPkts, petX, petY, BattleManager.EffectCodeHp, (uint)syncPet.CurHP);
			iHud = FindPetStatIndex(healPetPkts, syncPet.Slot, BattleManager.EffectCodeHp, (uint)syncPet.CurHP);
			Assert(i50 >= 0 && i51 > i50 && iHud > i50,
				"235c: Ally heal on pet emitted AC 50,1(" + i50 + ") -> AC 51,1(" + i51 + ") & SendPetStat(" + iHud + ")");

			p1.CurHP = Math.Max(1, p1.FullHP / 2);
			int heroHpBeforeHeal = p1.CurHP;
			DrainOutgoingPackets(p1);
			execHealMi.Invoke(null, new object[] { sess, part0, false, pX, pY, (ushort)11001, healSk, 100, 5, RebornJob.none, "Player " + cid1 });
			List<byte[]> healHeroPkts = DrainOutgoingPackets(p1);
			Assert(p1.CurHP > heroHpBeforeHeal, "235c: ExecuteAllyHealSkill healed hero (" + heroHpBeforeHeal + " -> " + p1.CurHP + ")");
			i50 = FindAC50Index(healHeroPkts);
			i51 = FindAC51StatIndex(healHeroPkts, pX, pY, BattleManager.EffectCodeHp, (uint)p1.CurHP);
			Assert(i50 >= 0 && i51 > i50,
				"235c: Ally heal on hero emitted AC 50,1(" + i50 + ") -> AC 51,1(" + i51 + ")");
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			if (syncPet != null)
			{
				p1.RemovePet(syncPet.Slot, false);
			}
			p1.SetActivePet(prevActivePet, false);
			p1.FillHP();
			p1.FillSP();
			DrainOutgoingPackets(p1);
		}
	}

	private static List<BattleManager.BattleTargetResult> MakeAoeTargets(params byte[] xyPairs)
	{
		List<BattleManager.BattleTargetResult> list = new List<BattleManager.BattleTargetResult>();
		for (int i = 0; i + 1 < xyPairs.Length; i += 2)
		{
			BattleManager.BattleTargetResult tr = new BattleManager.BattleTargetResult();
			tr.DstX = xyPairs[i];
			tr.DstY = xyPairs[i + 1];
			tr.Hit = 1;
			list.Add(tr);
		}
		return list;
	}

	public static void T236_Battle_AoePatternPacketAndEveFlags(Phase4Ctx c)
	{
		Console.WriteLine("[T236] Battle AC 50,6 AoE Pattern Sync & EvBattleGroupEx Flags");
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		byte prevActivePet = p1.ActivePetSlot;
		ushort prevAgi = p1.Agi;
		PetData snowPet = null;
		const ushort diamondDustId = 25266;

		// 236a. Unit assertions on ResolveClientAoePattern (matching FUN_00772424)
		Assert(BattleManager.ResolveClientAoePattern(MakeAoeTargets(1, 2)) == 0, "236a: 1 target -> pattern 0");
		Assert(BattleManager.ResolveClientAoePattern(MakeAoeTargets(1, 2, 2, 2)) == 1, "236a: (1,2)+(2,2) -> pattern 1 (front+back)");
		Assert(BattleManager.ResolveClientAoePattern(MakeAoeTargets(1, 3, 1, 2)) == 2, "236a: (1,3)+(1,2) -> pattern 2 (same-row 3-neighbor)");
		Assert(BattleManager.ResolveClientAoePattern(MakeAoeTargets(1, 2, 1, 3, 2, 2)) == 3, "236a: (1,2)+(1,3)+(2,2) -> pattern 3 (cross)");
		Assert(BattleManager.ResolveClientAoePattern(MakeAoeTargets(1, 1, 1, 4)) == 4, "236a: (1,1)+(1,4) -> pattern 4 (entire row)");
		Assert(BattleManager.ResolveClientAoePattern(MakeAoeTargets(1, 2, 1, 3, 2, 3)) == 6, "236a: (1,2)+(1,3)+(2,3) -> pattern 6 (2x3 block)");
		Assert(BattleManager.ResolveClientAoePattern(MakeAoeTargets(1, 1, 2, 4)) == 7, "236a: (1,1)+(2,4) -> pattern 7 (entire side)");

		// 236b. EvBattleGroupEx flag bitmasks & category helpers
		EvBattleGroupEx bgWild = new EvBattleGroupEx();
		bgWild.Flags = 0x00000601u;
		Assert(!bgWild.NoFlee && !bgWild.MustLose && !bgWild.IsBossFlag && bgWild.BattleCategory == 1,
			"236b: 0x00000601 -> wild (NoFlee=false, MustLose=false, IsBossFlag=false)");

		EvBattleGroupEx bgQuest = new EvBattleGroupEx();
		bgQuest.Flags = 0x00000102u;
		Assert(!bgQuest.NoFlee && !bgQuest.MustLose && !bgQuest.IsBossFlag && bgQuest.BattleCategory == 2,
			"236b: 0x00000102 -> quest (NoFlee=false, MustLose=false, IsBossFlag=false)");

		EvBattleGroupEx bgBoss = new EvBattleGroupEx();
		bgBoss.Flags = 0x00000103u;
		Assert(!bgBoss.NoFlee && !bgBoss.MustLose && bgBoss.IsBossFlag && bgBoss.BattleCategory == 3,
			"236b: 0x00000103 -> major boss (NoFlee=false, MustLose=false, IsBossFlag=true)");

		EvBattleGroupEx bgNoFlee = new EvBattleGroupEx();
		bgNoFlee.Flags = 0x01000202u;
		Assert(bgNoFlee.NoFlee && !bgNoFlee.MustLose && !bgNoFlee.IsBossFlag && bgNoFlee.BattleCategory == 2,
			"236b: 0x01000202 -> NoFlee flag set (NoFlee=true, MustLose=false, IsBossFlag=false)");

		// 236c. Live 2-mob battle: pet casts 25266 at Lv.5 (2 targets) -> AC 50,6 (pattern=2) sent BEFORE AC 50,1 (targetCount=2)
		FieldInfo skField = typeof(SkillDatLoader).GetField("_skills", BindingFlags.NonPublic | BindingFlags.Static);
		Dictionary<ushort, SkillInfo> skDict = (Dictionary<ushort, SkillInfo>)skField.GetValue(null);
		SkillInfo prev25266 = null;
		bool hadPrev25266 = skDict.TryGetValue(diamondDustId, out prev25266);

		try
		{
			BattleManager.ForceClear(cid1);
			PartyManager.Leave(p1);
			p1.CurMap = c.Map;
			p1.FillHP();
			p1.FillSP();

			if (!hadPrev25266 || prev25266 == null)
			{
				SkillInfo syn = new SkillInfo();
				syn.SkillID = diamondDustId;
				syn.Name = "鑽石冰塵";
				syn.EffectType = 1;
				syn.SpCost = 20;
				syn.Power = 60;
				syn.TargetCount = 1;
				syn.TargetCounts = new byte[] { 1, 2, 2, 4 };
				skDict[diamondDustId] = syn;
			}

			snowPet = PetHelper.CreateByNpcId(14162);
			snowPet.Level = 50;
			snowPet.Int = 150;
			snowPet.Agi = 120;
			snowPet.SkillIDs = new ushort[] { diamondDustId, 0, 0 };
			snowPet.SkillLvs = new byte[] { 5, 0, 0 }; // tier 1 -> TargetCounts[1] == 2
			snowPet.FullRestore();
			snowPet.CurSP = Math.Max(snowPet.CurSP, 500);
			p1.AddPet(snowPet, false);
			p1.SetActivePet(snowPet.Slot, false);
			p1.SetBaseStat((byte)30, (ushort)10); // pet acts before hero

			List<NpcInfo> twoMobs = new List<NpcInfo>();
			for (int mi = 0; mi < 2; mi++)
			{
				NpcInfo mInfo = new NpcInfo();
				mInfo.NpcID = (ushort)(17250 + mi);
				mInfo.Name = "AoePatMob" + mi;
				mInfo.Level = 10;
				mInfo.HP = 50000;
				mInfo.SP = 100;
				mInfo.STR = 5; mInfo.CON = 5; mInfo.INT = 5; mInfo.WIS = 5; mInfo.AGI = 1;
				twoMobs.Add(mInfo);
			}
			Assert(BattleManager.StartWildBattle(p1, twoMobs, 140), "236c: Started 2-mob battle with Snow Maiden");

			object sessDict = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
			object[] tArgs = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, tArgs) && tArgs[1] != null, "236c: Retrieved session");
			object sess = tArgs[1];
			Type sessType = sess.GetType();
			System.Collections.IList parts = (System.Collections.IList)sessType.GetField("Participants").GetValue(sess);
			object part0 = parts[0];
			byte pX = (byte)part0.GetType().GetField("GridX").GetValue(part0);
			byte pY = (byte)part0.GetType().GetField("GridY").GetValue(part0);
			byte petX = (byte)part0.GetType().GetField("PetGridX").GetValue(part0);
			byte petY = (byte)part0.GetType().GetField("PetGridY").GetValue(part0);
			System.Collections.IList sessMobs = (System.Collections.IList)sessType.GetField("Mobs").GetValue(sess);
			Assert(sessMobs.Count == 2, "236c: Session spawned 2 mobs");
			Game.Battle.MobFighter mob0 = (Game.Battle.MobFighter)sessMobs[0];

			DrainOutgoingPackets(p1);
			BattleManager.OnPlayerAction(p1, petX, petY, mob0.GridX, mob0.GridY, diamondDustId);
			BattleManager.OnPlayerAction(p1, pX, pY, pX, pY, 10001); // player defends/acts after pet
			List<byte[]> pkts = DrainOutgoingPackets(p1);

			int idx50_6 = -1;
			int idx50_1 = -1;
			byte gotPat = 255;
			byte gotTargetCount = 0;
			for (int i = 0; i < pkts.Count; i++)
			{
				byte[] d = pkts[i];
				if (d != null && d.Length >= 9 && d[4] == 50 && d[5] == 6 && d[6] == petX && d[7] == petY)
				{
					idx50_6 = i;
					gotPat = d[8];
				}
				else if (d != null && d.Length >= 14 && d[4] == 50 && d[5] == 1 && d[8] == petX && d[9] == petY)
				{
					idx50_1 = i;
					gotTargetCount = d[13];
				}
			}
			Assert(idx50_6 >= 0 && gotPat == 2, "236c: Sent AC 50,6 with src=(" + petX + "," + petY + ") pattern=2 (got idx=" + idx50_6 + ", pat=" + gotPat + ")");
			Assert(idx50_1 >= 0 && gotTargetCount == 2, "236c: Sent AC 50,1 with targetCount=2 (got idx=" + idx50_1 + ", tc=" + gotTargetCount + ")");
			Assert(idx50_6 < idx50_1, "236c: AC 50,6 preceded AC 50,1 (" + idx50_6 + " < " + idx50_1 + ")");
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			if (hadPrev25266) skDict[diamondDustId] = prev25266;
			else skDict.Remove(diamondDustId);
			if (snowPet != null)
			{
				p1.RemovePet(snowPet.Slot, false);
			}
			p1.SetActivePet(prevActivePet, false);
			p1.SetBaseStat((byte)30, prevAgi);
			p1.FillHP();
			p1.FillSP();
			DrainOutgoingPackets(p1);
		}
	}

	public static void T256_Symmetry_PlayerVsPet_BattleModifiers(Phase4Ctx c)
	{
		Console.WriteLine("[T235] Player vs. Pet Battle Attack Passives, Broken Weapon Crit Guard, Damage Reduction & Flee Symmetry");
		Player p1 = c.P1;
		Assert(p1 != null, "T235 Preconditions ready");

		Equip[] savedEquips = new Equip[7];
		for (byte s = 1; s <= 6; s++)
		{
			savedEquips[s] = new Equip();
			if (p1[s].ItemID != 0) savedEquips[s].CopyFrom(p1[s]);
		}
		int prevHp = p1.CurHP;

		FieldInfo itemDictFi = typeof(ItemDatLoader).GetField("_items", BindingFlags.NonPublic | BindingFlags.Static);
		Dictionary<ushort, ItemPriceInfo> itemDict = (Dictionary<ushort, ItemPriceInfo>)itemDictFi.GetValue(null);
		ushort[] synthIds = new ushort[] { 65421, 65422, 65423, 65424, 65425, 65426 };
		Dictionary<ushort, ItemPriceInfo> prevSynth = new Dictionary<ushort, ItemPriceInfo>();
		for (int i = 0; i < synthIds.Length; i++)
		{
			ItemPriceInfo oldVal;
			if (itemDict.TryGetValue(synthIds[i], out oldVal)) prevSynth[synthIds[i]] = oldVal;
		}

		try
		{
			itemDict[65421] = new ItemPriceInfo { ItemID = 65421, Name = "SymHighCritBow", Type = 4, SpecialStatus = EquipmentPassiveHelper.SubHighCritWeapon, Description = "25%爆擊 爆擊時造成的傷害大幅增加" };
			itemDict[65422] = new ItemPriceInfo { ItemID = 65422, Name = "SymCritDiamond20%", Type = 54, Description = "20%爆擊鑽" };
			itemDict[65423] = new ItemPriceInfo { ItemID = 65423, Name = "SymCritArmor", SpecialStatus = EquipmentPassiveHelper.SubCritDamageArmor, Description = "爆擊時造成的傷害微幅增加" };
			itemDict[65424] = new ItemPriceInfo { ItemID = 65424, Name = "SymLowHp", SpecialStatus = EquipmentPassiveHelper.SubLowHpDamageBoost, Description = "HP低於50%時傷害增加8%" };
			itemDict[65425] = new ItemPriceInfo { ItemID = 65425, Name = "SymFireVest", SpecialStatus = EquipmentPassiveHelper.SubFireDmgReduceB, Description = "火屬性傷害減少5%" };
			itemDict[65426] = new ItemPriceInfo { ItemID = 65426, Name = "SymRangedVest", SpecialStatus = EquipmentPassiveHelper.SubBulletproofVest, Description = "強力防彈衣" };
			EquipmentPassiveHelper.ClearCache();

			for (byte s = 1; s <= 6; s++) p1[s].Clear();
			p1[(byte)1].CopyFrom(new PhxItemInfo { ItemID = 65423 });
			p1[(byte)2].CopyFrom(new PhxItemInfo { ItemID = 65424 });
			p1[(byte)3].CopyFrom(new PhxItemInfo { ItemID = 65421 });
			p1[(byte)3].SocketID = 65422;
			p1[(byte)4].CopyFrom(new PhxItemInfo { ItemID = 65425 });
			p1[(byte)5].CopyFrom(new PhxItemInfo { ItemID = 65426 });
			for (byte s = 1; s <= 5; s++) p1[s].Damage = 0;

			PetData pet = new PetData();
			pet.NpcID = 14162;
			pet.Level = 50;
			pet.Str = 40; pet.Con = 40; pet.Int = 40; pet.Wis = 40; pet.Agi = 40;
			pet.Amity = 80;
			pet.EnsureArrays();
			pet.SetEquip(1, 65423, 0);
			pet.SetEquip(2, 65424, 0);
			pet.SetEquip(3, 65421, 0);
			pet.EquipSockets[2] = 65422;
			pet.SetEquip(4, 65425, 0);
			pet.SetEquip(5, 65426, 0);

			p1.CurHP = Math.Max(1, p1.FullHP / 4);
			pet.CurHP = Math.Max(1, pet.FullHP / 4);

			MethodInfo miPlayerEp = typeof(BattleManager).GetMethod("ResolvePlayerAttackPassives", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo miPetEp = typeof(BattleManager).GetMethod("ResolvePetAttackPassives", BindingFlags.NonPublic | BindingFlags.Static);
			Assert(miPlayerEp != null && miPetEp != null, "235a Resolved ResolvePlayerAttackPassives & ResolvePetAttackPassives");

			object pEp = miPlayerEp.Invoke(null, new object[] { p1 });
			object petEp = miPetEp.Invoke(null, new object[] { pet });
			Type epType = pEp.GetType();

			double pCrit = (double)epType.GetField("CritChance").GetValue(pEp);
			double petCrit = (double)epType.GetField("CritChance").GetValue(petEp);
			double pCritMult = (double)epType.GetField("CritMult").GetValue(pEp);
			double petCritMult = (double)epType.GetField("CritMult").GetValue(petEp);
			double pLowHp = (double)epType.GetField("LowHpBonus").GetValue(pEp);
			double petLowHp = (double)epType.GetField("LowHpBonus").GetValue(petEp);

			Assert(Math.Abs(pCrit - 0.45) < 0.0001 && Math.Abs(pCrit - petCrit) < 0.0001,
				"235a Intact weapon CritChance symmetric (P=" + pCrit + ", Pet=" + petCrit + ")");
			Assert(Math.Abs(pCritMult - 3.15) < 0.0001 && Math.Abs(pCritMult - petCritMult) < 0.0001,
				"235a Intact weapon CritMult symmetric (P=" + pCritMult + ", Pet=" + petCritMult + ")");
			Assert(Math.Abs(pLowHp - 0.08) < 0.0001 && Math.Abs(pLowHp - petLowHp) < 0.0001,
				"235a LowHpBonus symmetric (P=" + pLowHp + ", Pet=" + petLowHp + ")");

			// 235b. Broken weapon (Damage=100) must disable weapon crit & 3.0x high crit mult on BOTH Player and Pet
			p1[(byte)3].Damage = 100;
			pet.EquipDamages[2] = 100;
			object pEpBroken = miPlayerEp.Invoke(null, new object[] { p1 });
			object petEpBroken = miPetEp.Invoke(null, new object[] { pet });
			double pCritBroken = (double)epType.GetField("CritChance").GetValue(pEpBroken);
			double petCritBroken = (double)epType.GetField("CritChance").GetValue(petEpBroken);
			double pMultBroken = (double)epType.GetField("CritMult").GetValue(pEpBroken);
			double petMultBroken = (double)epType.GetField("CritMult").GetValue(petEpBroken);
			Assert(pCritBroken == 0.0 && petCritBroken == 0.0,
				"235b Broken weapon grants 0 CritChance on both (P=" + pCritBroken + ", Pet=" + petCritBroken + ")");
			Assert(Math.Abs(pMultBroken - 1.15) < 0.0001 && Math.Abs(pMultBroken - petMultBroken) < 0.0001,
				"235b Broken weapon drops 3.0x mult and matches (P=" + pMultBroken + ", Pet=" + petMultBroken + ")");

			// 235c. 4-param DamageReduction (fire + ranged bulletproof vest) symmetric on Player and Pet
			double pRed = EquipmentPassiveHelper.GetPlayerDamageReduction(p1, false, Affinity.Fire, true);
			double petRed = EquipmentPassiveHelper.GetPetDamageReduction(pet, false, Affinity.Fire, true);
			Assert(Math.Abs(pRed - 0.30) < 0.0001 && Math.Abs(pRed - petRed) < 0.0001,
				"235c 4-param DamageReduction (Fire 5% + Ranged 25%) symmetric (P=" + pRed + ", Pet=" + petRed + ")");

			Console.WriteLine("  [PASS] T256_Symmetry_PlayerVsPet_BattleModifiers");
		}
		finally
		{
			for (int i = 0; i < synthIds.Length; i++)
			{
				ItemPriceInfo oldVal;
				if (prevSynth.TryGetValue(synthIds[i], out oldVal)) itemDict[synthIds[i]] = oldVal;
				else itemDict.Remove(synthIds[i]);
			}
			EquipmentPassiveHelper.ClearCache();
			for (byte s = 1; s <= 6; s++)
			{
				p1[s].Clear();
				if (savedEquips[s].ItemID != 0) p1[s].CopyFrom(savedEquips[s]);
			}
			p1.CurHP = prevHp;
			DrainOutgoingPackets(p1);
		}
	}

	public static void T258_Battle_ValidGridCoordinatesNoZeroY(Phase4Ctx c)
	{
		Console.WriteLine("[T258] Battle grid coordinates strictly 1-based (no GridY=0) for 5-mob and 8-mob fights");
		Player p1 = c.P1;
		uint cid1 = p1.CharID;
		FieldInfo fiSessions = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static);
		Assert(fiSessions != null, "T258 Resolved BattleManager._sessions");
		System.Collections.IDictionary sessDict = (System.Collections.IDictionary)fiSessions.GetValue(null);

		try
		{
			List<NpcInfo> mobs5 = new List<NpcInfo>();
			for (int i = 0; i < 5; i++)
			{
				mobs5.Add(new NpcInfo { NpcID = (ushort)(12091 + i), Name = "Pirate" + i, Level = 50, HP = 500, SP = 100, STR = 10, CON = 10, INT = 10, WIS = 10, AGI = 10, Element = (byte)Affinity.Fire });
			}
			Assert(BattleManager.StartWildBattle(p1, mobs5, 140), "T258a Started 5-mob battle");
			object sess5 = sessDict[cid1];
			Assert(sess5 != null, "T258a Got BattleSession");
			List<Game.Battle.MobFighter> spawned5 = (List<Game.Battle.MobFighter>)sess5.GetType().GetField("Mobs").GetValue(sess5);
			Assert(spawned5.Count == 5, "T258a All 5 mobs spawned");
			HashSet<int> used5 = new HashSet<int>();
			for (int i = 0; i < spawned5.Count; i++)
			{
				Game.Battle.MobFighter m = spawned5[i];
				Assert(m.GridX >= 1 && m.GridX <= 2 && m.GridY >= 1 && m.GridY <= 4,
					"T258a Mob " + i + " grid (" + m.GridX + "," + m.GridY + ") within valid 1-based bounds");
				Assert(used5.Add(((int)m.GridX << 8) | m.GridY),
					"T258a Mob " + i + " occupies unique tile (" + m.GridX + "," + m.GridY + ")");
			}
			Assert(spawned5[4].GridX == 2 && spawned5[4].GridY == 2,
				"T258a 5th mob placed on back row (2,2), not invalid (1,0)");
			BattleManager.ForceClear(cid1);

			List<NpcInfo> mobs8 = new List<NpcInfo>();
			for (int i = 0; i < 8; i++)
			{
				mobs8.Add(new NpcInfo { NpcID = (ushort)(12091 + (i % 4)), Name = "StageMob" + i, Level = 60, HP = 600, SP = 100, STR = 10, CON = 10, INT = 10, WIS = 10, AGI = 10, Element = (byte)Affinity.Water });
			}
			Assert(BattleManager.StartWildBattle(p1, mobs8, 140), "T258b Started 8-mob battle");
			object sess8 = sessDict[cid1];
			Assert(sess8 != null, "T258b Got BattleSession");
			List<Game.Battle.MobFighter> spawned8 = (List<Game.Battle.MobFighter>)sess8.GetType().GetField("Mobs").GetValue(sess8);
			Assert(spawned8.Count == 8, "T258b All 8 mobs spawned");
			HashSet<int> used8 = new HashSet<int>();
			for (int i = 0; i < spawned8.Count; i++)
			{
				Game.Battle.MobFighter m = spawned8[i];
				Assert(m.GridX >= 1 && m.GridX <= 2 && m.GridY >= 1 && m.GridY <= 4,
					"T258b Mob " + i + " grid (" + m.GridX + "," + m.GridY + ") within valid 1-based bounds");
				Assert(used8.Add(((int)m.GridX << 8) | m.GridY),
					"T258b Mob " + i + " occupies unique tile (" + m.GridX + "," + m.GridY + ")");
			}
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T259_Battle_WildRandomEncounterAndMobChaseAggro(Phase4Ctx c)
	{
		Console.WriteLine("[T259] Wild walking random encounters (OnStep) and roaming mob chase + contact aggro");
		Player p1 = c.P1;
		uint cid1 = p1.CharID;
		IMap prevMap = p1.CurMap;
		ushort prevX = p1.CurX;
		ushort prevY = p1.CurY;
		DateTime prevPeace = p1.PeaceRamenUntilUtc;

		GenericMap townMap = new GenericMap(12050);
		GenericMap wildMap = new GenericMap(11030);
		FieldInfo fiNextWander = typeof(GenericMap).GetField("_nextWander", BindingFlags.NonPublic | BindingFlags.Instance);
		Assert(fiNextWander != null, "T259 Resolved GenericMap._nextWander");

		try
		{
			BattleManager.ForceClear(cid1);
			p1.PeaceRamenUntilUtc = DateTime.MinValue;

			// 259a. Wild map detection
			Assert(GenericMap.HasWildMobs(11030), "T259a Map 11030 has roaming wild mobs");
			Assert(!GenericMap.HasWildMobs(12050), "T259a Town map 12050 has NO roaming wild mobs");

			// 259b. Walking on town 12050 never triggers random battle
			p1.CurMap = townMap;
			for (int i = 0; i < 40; i++) BattleManager.OnStep(p1);
			Assert(!BattleManager.IsInBattle(cid1), "T259b Town 12050 walking never triggers battle");

			// 259c. PeaceRamen suppresses random battle on wild map 11030
			p1.CurMap = wildMap;
			p1.PeaceRamenUntilUtc = DateTime.UtcNow.AddMinutes(5);
			for (int i = 0; i < 40; i++) BattleManager.OnStep(p1);
			Assert(!BattleManager.IsInBattle(cid1), "T259c PeaceRamen suppresses random battle on wild map 11030");

			// 259d. Walking on wild map 11030 without PeaceRamen triggers random battle within 30 steps
			p1.PeaceRamenUntilUtc = DateTime.MinValue;
			for (int i = 0; i < 30 && !BattleManager.IsInBattle(cid1); i++) BattleManager.OnStep(p1);
			Assert(BattleManager.IsInBattle(cid1), "T259d Walking on wild map 11030 triggered random wild battle within 30 steps");

			// 259e. Post-battle grace blocks immediate re-aggro
			MethodInfo miFinish = typeof(BattleManager).GetMethod("FinishBattle", BindingFlags.NonPublic | BindingFlags.Static);
			FieldInfo fiSessions = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static);
			System.Collections.IDictionary sessDict = (System.Collections.IDictionary)fiSessions.GetValue(null);
			object sess = sessDict[cid1];
			Assert(miFinish != null && sess != null, "T259e Retrieved session for FinishBattle");
			miFinish.Invoke(null, new object[] { sess, true, false });
			Assert(BattleManager.IsInPostBattleGrace(cid1), "T259e Post-battle grace active immediately after FinishBattle");
			Assert(!BattleManager.CanTriggerWildEncounter(p1), "T259e CanTriggerWildEncounter blocked during post-battle grace");
			BattleManager.ForceClear(cid1); // clears grace for chase test

			// 259f. Roaming wild mob chases player within 240px and triggers contact battle <= 65px
			List<EvNpc> roaming = GenericMap.GetRoamingWildMobs(11030);
			Assert(roaming != null && roaming.Count > 0, "T259f Loaded roaming wild mobs for map 11030");
			EvNpc targetMob = roaming[0];
			wildMap.Warp_In(TeleportType.Login, p1, new Game.Maps.WarpData { DstMap = 11030, DstX_Axis = (ushort)(targetMob.x + 150), DstY_Axis = (ushort)targetMob.y }, 0);
			p1.CurMap = wildMap;
			p1.CurX = (ushort)(targetMob.x + 150);
			p1.CurY = (ushort)targetMob.y;
			DrainOutgoingPackets(p1);

			fiNextWander.SetValue(wildMap, DateTime.MinValue);
			wildMap.TickMobWandering();
			List<byte[]> chasePkts = DrainOutgoingPackets(p1);
			bool sawChaseMove = chasePkts.Exists(delegate(byte[] b)
			{
				return b.Length >= 13 && b[4] == 22 && b[5] == 2
					&& BitConverter.ToUInt16(b, 6) == targetMob.clickId
					&& BitConverter.ToUInt16(b, 8) > targetMob.x;
			});
			Assert(sawChaseMove, "T259f Roaming mob emitted AC 22,2 moving closer to nearby player");
			Assert(!BattleManager.IsInBattle(cid1), "T259f First chase step at 150px does not aggro prematurely");

			// Second tick closes distance to <= 65px and triggers contact battle
			fiNextWander.SetValue(wildMap, DateTime.MinValue);
			wildMap.TickMobWandering();
			Assert(BattleManager.IsInBattle(cid1), "T259f Second chase step closed contact range and triggered wild battle");
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			wildMap.RemovePlayer(p1);
			p1.CurMap = prevMap;
			p1.CurX = prevX;
			p1.CurY = prevY;
			p1.PeaceRamenUntilUtc = prevPeace;
			DrainOutgoingPackets(p1);
		}
	}

	public static void T268_Battle_SkillLevelTotalDamageMultiplier(Phase4Ctx c)
	{
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		Console.WriteLine("[Test 268] Skill Level Total Damage Multiplier (+2.5% per level)");

		SkillInfo basic = SkillDatLoader.Get(10001);
		SkillInfo ice = SkillDatLoader.Get(25266);
		Assert(ice != null, "T268 Loaded skill 25266 (鑽石冰塵)");
		Assert(Math.Abs(BattleManager.CalcSkillLevelDamageMultiplier(basic, 10) - 1.0) < 0.0001,
			"T268 Basic attack 10001 stays at 1.0x regardless of level");
		Assert(Math.Abs(BattleManager.CalcSkillLevelDamageMultiplier(ice, 1) - 1.0) < 0.0001, "T268 25266 Lv.1 == 1.0x");
		Assert(Math.Abs(BattleManager.CalcSkillLevelDamageMultiplier(ice, 8) - 1.175) < 0.0001, "T268 25266 Lv.8 == 1.175x");
		Assert(Math.Abs(BattleManager.CalcSkillLevelDamageMultiplier(ice, 10) - 1.225) < 0.0001, "T268 25266 Lv.10 == 1.225x");
		Assert(Math.Abs(BattleManager.CalcSkillLevelDamageMultiplier(ice, 12) - 1.275) < 0.0001, "T268 25266 Lv.12 == 1.275x");

		try
		{
			List<NpcInfo> mobs = new List<NpcInfo>();
			mobs.Add(new NpcInfo { NpcID = 65520, Name = "DummyLv", Level = 1, HP = 50000, SP = 0, Element = 1, CON = 0, WIS = 0 });
			BattleManager.StartWildBattle(p1, mobs, 140, null, eBattleType.normal);
			FieldInfo fiSess = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static);
			System.Collections.IDictionary sd = (System.Collections.IDictionary)fiSess.GetValue(null);
			object sess = sd[cid1];
			Assert(sess != null, "T268 Created battle session");

			IList<Game.Battle.MobFighter> mobList = (IList<Game.Battle.MobFighter>)sess.GetType().GetField("Mobs").GetValue(sess);
			Game.Battle.MobFighter dummy = mobList[0];
			dummy.CurHP = 50000;

			MethodInfo miCore = typeof(BattleManager).GetMethod("BuildOffensiveAttackBlock", BindingFlags.NonPublic | BindingFlags.Static);
			Assert(miCore != null, "T268 Found BuildOffensiveAttackBlock via reflection");

			SkillInfo singleIce = SkillDatLoader.Get(25275);
			Assert(singleIce != null, "T268 Loaded skill 25275 (冰瀑爆)");

			int hpBefore1 = dummy.CurHP;
			miCore.Invoke(null, new object[] {
				sess, (byte)4, (byte)2, dummy.GridX, dummy.GridY, (ushort)25275,
				0, 2000, Affinity.Water, singleIce, 1, 1.0, null, "T268Lv1", RebornJob.none,
				0.0, 1.0, 0.0, 0, false, false, 0.0
			});
			int dmgLv1 = hpBefore1 - dummy.CurHP;

			dummy.CurHP = 50000;
			int hpBefore10 = dummy.CurHP;
			miCore.Invoke(null, new object[] {
				sess, (byte)4, (byte)2, dummy.GridX, dummy.GridY, (ushort)25275,
				0, 2000, Affinity.Water, singleIce, 10, 1.0, null, "T268Lv10", RebornJob.none,
				0.0, 1.0, 0.0, 0, false, false, 0.0
			});
			int dmgLv10 = hpBefore10 - dummy.CurHP;

			double ratio = (dmgLv1 > 0) ? ((double)dmgLv10 / (double)dmgLv1) : 0.0;
			Assert(dmgLv1 > 0 && dmgLv10 > dmgLv1 && ratio >= 1.15 && ratio <= 1.38,
				"T268 Lv.10 dmg (" + dmgLv10 + ") vs Lv.1 dmg (" + dmgLv1 + ") ratio=" + ratio.ToString("0.000"));
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T286_Battle_SpecialSkillEffectsMatrix(Phase4Ctx c)
	{
		Console.WriteLine("[T286] Special Skill Effects Matrix (Status Combo, Fatal Strike, Ignore Ranged Reduce, Sure-Hit, Dragon Soul Immunity, Stun/Poison/Reveal/Buff/DustSeal)");
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		Assert(p1 != null, "T286 Preconditions ready");

		Equip[] savedEquips = new Equip[7];
		for (byte s = 1; s <= 6; s++)
		{
			savedEquips[s] = new Equip();
			if (p1[s].ItemID != 0) savedEquips[s].CopyFrom(p1[s]);
		}
		int prevHp = p1.CurHP;
		int prevSp = p1.CurSP;

		FieldInfo itemDictFi = typeof(ItemDatLoader).GetField("_items", BindingFlags.NonPublic | BindingFlags.Static);
		Dictionary<ushort, ItemPriceInfo> itemDict = (Dictionary<ushort, ItemPriceInfo>)itemDictFi.GetValue(null);
		ItemPriceInfo prevVest = null;
		bool hadPrevVest = itemDict.TryGetValue(65486, out prevVest);

		try
		{
			// 1. Setup battle session with normal mob (<10000 HP so IsBossMob == false) + 4 elemental mobs for Dragon Soul immunity
			List<NpcInfo> mobs = new List<NpcInfo>();
			mobs.Add(new NpcInfo { NpcID = 65530, Name = "T286Normal", Level = 50, HP = 9000, SP = 500, Element = (byte)Affinity.Normal, STR = 80, CON = 50, INT = 80, WIS = 50, AGI = 40 });
			mobs.Add(new NpcInfo { NpcID = 65531, Name = "T286Wind", Level = 50, HP = 5000, SP = 500, Element = (byte)Affinity.Wind, STR = 80, CON = 50, INT = 80, WIS = 50, AGI = 40 });
			mobs.Add(new NpcInfo { NpcID = 65532, Name = "T286Earth", Level = 50, HP = 5000, SP = 500, Element = (byte)Affinity.Earth, STR = 80, CON = 50, INT = 80, WIS = 50, AGI = 40 });
			mobs.Add(new NpcInfo { NpcID = 65533, Name = "T286Water", Level = 50, HP = 5000, SP = 500, Element = (byte)Affinity.Water, STR = 80, CON = 50, INT = 80, WIS = 50, AGI = 40 });
			mobs.Add(new NpcInfo { NpcID = 65534, Name = "T286Fire", Level = 50, HP = 5000, SP = 500, Element = (byte)Affinity.Fire, STR = 80, CON = 50, INT = 80, WIS = 50, AGI = 40 });
			Assert(BattleManager.StartWildBattle(p1, mobs, 140, null, eBattleType.normal), "T286 Started battle session");
			DrainOutgoingPackets(p1);

			FieldInfo fiSess = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static);
			System.Collections.IDictionary sd = (System.Collections.IDictionary)fiSess.GetValue(null);
			object sess = sd[cid1];
			Assert(sess != null, "T286 Got BattleSession");
			Type sessType = sess.GetType();
			System.Collections.IList partsList = (System.Collections.IList)sessType.GetField("Participants").GetValue(sess);
			object part0 = partsList[0];
			object pStatus = part0.GetType().GetField("PlayerStatus").GetValue(part0);
			Type stType = pStatus.GetType();
			List<Game.Battle.MobFighter> mobList = (List<Game.Battle.MobFighter>)sessType.GetField("Mobs").GetValue(sess);
			Game.Battle.MobFighter mobNorm = mobList[0];
			Game.Battle.MobFighter mobWind = mobList[1];
			Game.Battle.MobFighter mobEarth = mobList[2];
			Game.Battle.MobFighter mobWater = mobList[3];
			Game.Battle.MobFighter mobFire = mobList[4];

			MethodInfo getMobStatusMi = typeof(BattleManager).GetMethod("GetMobStatus", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo miBlock = typeof(BattleManager).GetMethod("BuildOffensiveAttackBlock", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo execSkillMi = typeof(BattleManager).GetMethod("ExecuteParticipantSkillTurn", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo getAtkBuffMi = typeof(BattleManager).GetMethod("GetParticipantAtkBuffMultiplierCore", BindingFlags.NonPublic | BindingFlags.Static);
			Type pendingTurnType = typeof(BattleManager).GetNestedType("PendingTurn", BindingFlags.NonPublic);
			Assert(getMobStatusMi != null && miBlock != null && execSkillMi != null && getAtkBuffMi != null && pendingTurnType != null,
				"T286 Resolved reflection methods");

			object mobNormSt = getMobStatusMi.Invoke(null, new object[] { sess, mobNorm });
			MethodInfo stClearAll = stType.GetMethod("ClearAll");
			MethodInfo stApply = stType.GetMethod("Apply");
			MethodInfo stHas = stType.GetMethod("Has");

			Func<ushort, SkillInfo> getOrSynthSkill = delegate(ushort sid)
			{
				SkillInfo loaded = SkillDatLoader.Get(sid);
				if (loaded != null) return loaded;
				SkillInfo syn = new SkillInfo();
				syn.SkillID = sid;
				syn.Name = "Synth" + sid;
				syn.EffectType = 1;
				syn.Power = 60.0;
				syn.TargetCount = 1;
				syn.TargetCounts = new byte[] { 1, 1, 1, 1 };
				SkillDatLoader.PopulateStatusMetadata(syn);
				return syn;
			};

			Func<Game.Battle.MobFighter, ushort, int, int, object> invokeAttack = delegate(Game.Battle.MobFighter target, ushort sid, int atk, int matk)
			{
				SkillInfo sk = getOrSynthSkill(sid);
				return miBlock.Invoke(null, new object[] {
					sess, (byte)4, (byte)2, target.GridX, target.GridY, sid,
					atk, matk, Affinity.Normal, sk, 1, 1.0, target, "T286", RebornJob.none,
					0.0, 1.0, 0.0, 50, false, false, 0.0
				});
			};

			// Part A: Status combo damage multipliers (25275 -> 1.8x Freeze; 25290..25293 -> 3.0x; 25294..25297 -> 1.8x; mismatch -> 1.0x)
			ushort[] comboIds = new ushort[] { 25275, 25290, 25291, 25292, 25293, 25294, 25295, 25296, 25297 };
			BattleStatusType[] comboMatch = new BattleStatusType[] {
				BattleStatusType.Freeze,
				BattleStatusType.Freeze, BattleStatusType.Confuse, BattleStatusType.Paralyze, BattleStatusType.Stone,
				BattleStatusType.Freeze, BattleStatusType.Confuse, BattleStatusType.Paralyze, BattleStatusType.Stone
			};
			BattleStatusType[] comboWrong = new BattleStatusType[] {
				BattleStatusType.Confuse,
				BattleStatusType.Confuse, BattleStatusType.Freeze, BattleStatusType.Stone, BattleStatusType.Paralyze,
				BattleStatusType.Stone, BattleStatusType.Paralyze, BattleStatusType.Freeze, BattleStatusType.Confuse
			};
			double[] comboExpected = new double[] { 1.80, 3.00, 3.00, 3.00, 3.00, 1.80, 1.80, 1.80, 1.80 };

			for (int i = 0; i < comboIds.Length; i++)
			{
				ushort sid = comboIds[i];
				stClearAll.Invoke(mobNormSt, null);
				mobNorm.CurHP = mobNorm.MaxHP;
				int baseBefore = mobNorm.CurHP;
				invokeAttack(mobNorm, sid, 600, 600);
				int baseDmg = baseBefore - mobNorm.CurHP;

				stClearAll.Invoke(mobNormSt, null);
				stApply.Invoke(mobNormSt, new object[] { comboMatch[i], 2 });
				mobNorm.CurHP = mobNorm.MaxHP;
				int matchBefore = mobNorm.CurHP;
				invokeAttack(mobNorm, sid, 600, 600);
				int matchDmg = matchBefore - mobNorm.CurHP;

				stClearAll.Invoke(mobNormSt, null);
				stApply.Invoke(mobNormSt, new object[] { comboWrong[i], 2 });
				mobNorm.CurHP = mobNorm.MaxHP;
				int wrongBefore = mobNorm.CurHP;
				invokeAttack(mobNorm, sid, 600, 600);
				int wrongDmg = wrongBefore - mobNorm.CurHP;

				double matchRatio = (baseDmg > 0) ? ((double)matchDmg / (double)baseDmg) : 0.0;
				double wrongRatio = (baseDmg > 0) ? ((double)wrongDmg / (double)baseDmg) : 0.0;
				double exp = comboExpected[i];
				Assert(baseDmg > 0 && matchRatio >= exp - 0.15 && matchRatio <= exp + 0.15,
					"T286A skill=" + sid + " match " + comboMatch[i] + " ratio=" + matchRatio.ToString("0.00") + " expected~" + exp.ToString("0.00"));
				Assert(wrongRatio >= 0.90 && wrongRatio <= 1.10,
					"T286A skill=" + sid + " wrong " + comboWrong[i] + " stayed ~1.0x (ratio=" + wrongRatio.ToString("0.00") + ")");
			}

			// Part B: 25147 致命一擊 (HP < 50% non-Boss instant kill, HP >= 50% no instant kill, Boss HP < 50% -> ~2.0x no instant kill)
			stClearAll.Invoke(mobNormSt, null);
			sessType.GetField("BattleIsBoss").SetValue(sess, false);
			mobNorm.CurHP = 4600; // >= 50% of 9000
			invokeAttack(mobNorm, 25147, 300, 300);
			Assert(mobNorm.CurHP > 0 && mobNorm.CurHP < 4600,
				"T286B 25147 did not instant-kill mob at HP>=50% (remHP=" + mobNorm.CurHP + ")");

			mobNorm.CurHP = 4400; // < 50% of 9000
			invokeAttack(mobNorm, 25147, 300, 300);
			Assert(mobNorm.CurHP == 0, "T286B 25147 instant-killed non-Boss mob at HP<50%");

			sessType.GetField("BattleIsBoss").SetValue(sess, true);
			mobNorm.CurHP = 8000;
			int bossHighBefore = mobNorm.CurHP;
			invokeAttack(mobNorm, 25147, 300, 300);
			int bossHighDmg = bossHighBefore - mobNorm.CurHP;
			mobNorm.CurHP = 4400; // < 50% in Boss battle
			int bossLowBefore = mobNorm.CurHP;
			invokeAttack(mobNorm, 25147, 300, 300);
			int bossLowDmg = bossLowBefore - mobNorm.CurHP;
			double bossExecRatio = (bossHighDmg > 0) ? ((double)bossLowDmg / (double)bossHighDmg) : 0.0;
			Assert(mobNorm.CurHP > 0 && bossExecRatio >= 1.80 && bossExecRatio <= 2.20,
				"T286B 25147 vs Boss HP<50% dealt ~2.0x without 1-shot (ratio=" + bossExecRatio.ToString("0.00") + ", remHP=" + mobNorm.CurHP + ")");
			sessType.GetField("BattleIsBoss").SetValue(sess, false);

			// Part C: 25181 / 30101 ignore ranged damage reduction; 25319 sure-hit never misses; Dragon Soul element immunity
			itemDict[65486] = new ItemPriceInfo { ItemID = 65486, Name = "T286StrongBulletproofVest", SpecialStatus = EquipmentPassiveHelper.SubBulletproofVest, Description = "強力防彈衣" };
			EquipmentPassiveHelper.ClearCache();
			for (byte s = 1; s <= 6; s++) p1[s].Clear();
			p1[(byte)5].CopyFrom(new PhxItemInfo { ItemID = 65486 });
			p1[(byte)5].Damage = 0;

			PetData testPet = new PetData();
			testPet.NpcID = 14162;
			testPet.Level = 50;
			testPet.EnsureArrays();
			testPet.SetEquip(5, 65486, 0);

			SkillInfo sk25181 = new SkillInfo { SkillID = 25181, Name = "火槍四連發", EffectType = 1, Power = 60.0 };
			SkillInfo sk30101 = new SkillInfo { SkillID = 30101, Name = "快槍四連發", EffectType = 1, Power = 60.0 };
			Assert(BattleManager.IgnoresRangedDamageReduction(25181) && BattleManager.IgnoresRangedDamageReduction(30101),
				"T286C IgnoresRangedDamageReduction true for 25181 and 30101");
			Assert(!BattleManager.IsRangedAttack(25181, sk25181) && !BattleManager.IsRangedAttack(30101, sk30101),
				"T286C IsRangedAttack false for 25181 and 30101");
			double pRedNormalRanged = EquipmentPassiveHelper.GetPlayerDamageReduction(p1, false, Affinity.Normal, BattleManager.IsRangedAttack(10006, null));
			double pRed25181 = EquipmentPassiveHelper.GetPlayerDamageReduction(p1, false, Affinity.Normal, BattleManager.IsRangedAttack(25181, sk25181));
			double petRed30101 = EquipmentPassiveHelper.GetPetDamageReduction(testPet, false, Affinity.Normal, BattleManager.IsRangedAttack(30101, sk30101));
			Assert(pRedNormalRanged >= 0.25 && pRed25181 == 0.0 && petRed30101 == 0.0,
				"T286C 25181/30101 bypassed RangedDmgReducePct (normalRanged=" + pRedNormalRanged + ", 25181=" + pRed25181 + ", 30101=" + petRed30101 + ")");

			// 25319 燭天神焰 sure-hit (never Hit=0 Miss even vs stealth/invisible)
			Assert(BattleManager.IsSureHitSkill(25319), "T286C IsSureHitSkill(25319) == true");
			stClearAll.Invoke(mobNormSt, null);
			stType.GetMethod("ApplyStealth").Invoke(mobNormSt, new object[] { 3 });
			mobNorm.CurHP = 5000;
			object blk25319 = invokeAttack(mobNorm, 25319, 800, 800);
			Assert(blk25319 != null && mobNorm.CurHP < 5000, "T286C 25319 hit stealthed mob without missing");
			System.Collections.IList targets25319 = (System.Collections.IList)blk25319.GetType().GetField("Targets").GetValue(blk25319);
			Assert(targets25319 != null && targets25319.Count == 1 && (byte)targets25319[0].GetType().GetField("Hit").GetValue(targets25319[0]) == 1,
				"T286C 25319 target Hit == 1 (never Miss)");

			// Dragon Soul 4-element immunity (15222 vs Wind, 15225 vs Earth, 25067 vs Water, 15166 vs Fire -> dmg=0, no status)
			ushort[] dsIds = new ushort[] { 15222, 15225, 25067, 15166 };
			Game.Battle.MobFighter[] dsImmuneMobs = new Game.Battle.MobFighter[] { mobWind, mobEarth, mobWater, mobFire };
			for (int i = 0; i < dsIds.Length; i++)
			{
				Game.Battle.MobFighter im = dsImmuneMobs[i];
				object imSt = getMobStatusMi.Invoke(null, new object[] { sess, im });
				stClearAll.Invoke(imSt, null);
				im.CurHP = 5000;
				invokeAttack(im, dsIds[i], 1000, 1000);
				bool hasAnySt = (bool)stType.GetMethod("HasAny").Invoke(imSt, null);
				Assert(im.CurHP == 5000 && !hasAnySt,
					"T286C Dragon Soul " + dsIds[i] + " immune vs " + im.Element + " (hp=" + im.CurHP + ", hasStatus=" + hasAnySt + ")");
			}

			// Part D: 15209 Poison metadata; 25059 Remove Stealth; 25316 GiantGuard 3T; 25344 WarCry 3T; 25244 Demon Shield; 25134/25202/25215 DustSeal; 15006/15041/30009 On-hit Stun
			SkillInfo sk15209 = SkillDatLoader.Get(15209);
			if (sk15209 == null)
			{
				sk15209 = new SkillInfo { SkillID = 15209, Name = "毒花粉", EffectType = 15, StatusCodeRaw = 85 };
				SkillDatLoader.PopulateStatusMetadata(sk15209);
			}
			Assert(sk15209.StatusType == BattleStatusType.Poison && sk15209.StatusTurns == 3 && sk15209.StatusChance == 65,
				"T286D 15209 mapped to Poison (turns=" + sk15209.StatusTurns + ", chance=" + sk15209.StatusChance + ")");

			Action<ushort, byte, byte> castPlayerSkill = delegate(ushort skId, byte dx, byte dy)
			{
				p1.CurSP = Math.Max(p1.FullSP, 300);
				object pt = Activator.CreateInstance(pendingTurnType);
				pendingTurnType.GetField("ActorIndex").SetValue(pt, 0);
				pendingTurnType.GetField("ParticipantIndex").SetValue(pt, 0);
				pendingTurnType.GetField("DstX").SetValue(pt, dx);
				pendingTurnType.GetField("DstY").SetValue(pt, dy);
				pendingTurnType.GetField("SkillId").SetValue(pt, skId);
				execSkillMi.Invoke(null, new object[] { sess, part0, pt });
				DrainOutgoingPackets(p1);
			};

			// 25059 去除隱形 clears stealth on mob
			stClearAll.Invoke(mobNormSt, null);
			stType.GetMethod("ApplyStealth").Invoke(mobNormSt, new object[] { 3 });
			Assert((bool)stType.GetMethod("IsInvisible").Invoke(mobNormSt, null), "T286D mob stealthed before 25059");
			castPlayerSkill(25059, mobNorm.GridX, mobNorm.GridY);
			Assert(!(bool)stType.GetMethod("IsInvisible").Invoke(mobNormSt, null), "T286D 25059 removed stealth from mob");

			// 25316 巨大化 -> GiantGuardTurns == 3 (0.70x damage taken)
			stClearAll.Invoke(pStatus, null);
			castPlayerSkill(25316, 4, 2);
			Assert((int)stType.GetField("GiantGuardTurns").GetValue(pStatus) == 3, "T286D 25316 set GiantGuardTurns == 3");

			// Verify GiantGuard reduces incoming damage by ~30% (0.70x)
			stClearAll.Invoke(mobNormSt, null);
			mobNorm.CurHP = mobNorm.MaxHP;
			int noGiantBefore = mobNorm.CurHP;
			invokeAttack(mobNorm, 10001, 800, 800);
			int noGiantDmg = noGiantBefore - mobNorm.CurHP;
			stType.GetField("GiantGuardTurns").SetValue(mobNormSt, 3);
			mobNorm.CurHP = mobNorm.MaxHP;
			int giantBefore = mobNorm.CurHP;
			invokeAttack(mobNorm, 10001, 800, 800);
			int giantDmg = giantBefore - mobNorm.CurHP;
			double giantRatio = (noGiantDmg > 0) ? ((double)giantDmg / (double)noGiantDmg) : 0.0;
			Assert(giantRatio >= 0.62 && giantRatio <= 0.78, "T286D GiantGuard reduced dmg to ~0.70x (ratio=" + giantRatio.ToString("0.00") + ")");

			// 25344 戰吼 -> HotFireBuffTurns == 3 & atk buff mult >= 2.5x
			part0.GetType().GetField("HotFireBuffTurns").SetValue(part0, 0);
			castPlayerSkill(25344, 4, 2);
			int hotTurns = (int)part0.GetType().GetField("HotFireBuffTurns").GetValue(part0);
			double warCryMult = (double)getAtkBuffMi.Invoke(null, new object[] { part0, false, null, (ushort)10001, (ushort)0 });
			Assert(hotTurns == 3 && warCryMult >= 2.5,
				"T286D 25344 applied 3-turn atk buff (turns=" + hotTurns + ", mult=" + warCryMult.ToString("0.00") + ")");

			// 25244 魔界護盾 -> StatusImmuneTurns == 2 & blocks negative status
			stClearAll.Invoke(pStatus, null);
			castPlayerSkill(25244, 4, 2);
			Assert((int)stType.GetField("StatusImmuneTurns").GetValue(pStatus) == 2, "T286D 25244 set StatusImmuneTurns == 2");
			stApply.Invoke(pStatus, new object[] { BattleStatusType.Paralyze, 2 });
			Assert(!(bool)stHas.Invoke(pStatus, new object[] { BattleStatusType.Paralyze }), "T286D 25244 blocked Paralyze status");

			// 25134 / 25202 / 25215 DustSeal family -> DustSealTurns == 3
			ushort[] dustIds = new ushort[] { 25134, 25202, 25215 };
			for (int i = 0; i < dustIds.Length; i++)
			{
				stClearAll.Invoke(mobNormSt, null);
				mobNorm.CurHP = 5000;
				castPlayerSkill(dustIds[i], mobNorm.GridX, mobNorm.GridY);
				int dsTurns = (int)stType.GetField("DustSealTurns").GetValue(mobNormSt);
				Assert(dsTurns == 3, "T286D dust seal skill " + dustIds[i] + " set DustSealTurns == 3 (actual=" + dsTurns + ")");
			}

			// 15006 / 15041 / 30009 on-hit stun sampling (multi-roll avoids random flake) + blocked by StatusImmune
			ushort[] stunIds = new ushort[] { 15006, 15041, 30009 };
			for (int i = 0; i < stunIds.Length; i++)
			{
				ushort sid = stunIds[i];
				bool stunned = false;
				for (int trial = 0; trial < 80; trial++)
				{
					stClearAll.Invoke(mobNormSt, null);
					mobNorm.CurHP = mobNorm.MaxHP;
					invokeAttack(mobNorm, sid, 200, 200);
					if ((bool)stHas.Invoke(mobNormSt, new object[] { BattleStatusType.Paralyze }))
					{
						stunned = true;
						break;
					}
				}
				Assert(stunned, "T286D on-hit stun skill " + sid + " triggered Paralyze within 80 trials");
			}

			// Verify StatusImmune blocks 15041 on-hit stun across 30 trials
			bool stunnedWhileImmune = false;
			for (int trial = 0; trial < 30; trial++)
			{
				stClearAll.Invoke(mobNormSt, null);
				stType.GetField("StatusImmuneTurns").SetValue(mobNormSt, 2);
				mobNorm.CurHP = 5000;
				invokeAttack(mobNorm, 15041, 200, 200);
				if ((bool)stHas.Invoke(mobNormSt, new object[] { BattleStatusType.Paralyze }))
				{
					stunnedWhileImmune = true;
					break;
				}
			}
			Assert(!stunnedWhileImmune, "T286D StatusImmune completely blocked 15041 on-hit stun");

			Console.WriteLine("  [PASS] T286_Battle_SpecialSkillEffectsMatrix");
		}
		finally
		{
			if (hadPrevVest) itemDict[65486] = prevVest;
			else itemDict.Remove(65486);
			EquipmentPassiveHelper.ClearCache();
			for (byte s = 1; s <= 6; s++)
			{
				p1[s].Clear();
				if (savedEquips[s].ItemID != 0) p1[s].CopyFrom(savedEquips[s]);
			}
			p1.CurHP = prevHp;
			p1.CurSP = prevSp;
			BattleManager.ForceClear(cid1);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T287_Battle_AreaCoeffUsesSkillTargetCountNotAliveMobs(Phase4Ctx c)
	{
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		Console.WriteLine("[Test 287] AoE AreaCoeff uses skill target count, not alive mob count");

		SkillInfo singleIce = SkillDatLoader.Get(25275);
		SkillInfo aoeIce = SkillDatLoader.Get(25276);
		Assert(singleIce != null, "T287 Loaded skill 25275 (冰瀑爆)");
		Assert(aoeIce != null, "T287 Loaded skill 25276 (鑽石冰塵•改)");

		FieldInfo fiSess = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static);
		MethodInfo miCore = typeof(BattleManager).GetMethod("BuildOffensiveAttackBlock", BindingFlags.NonPublic | BindingFlags.Static);
		Assert(fiSess != null && miCore != null, "T287 Reflected _sessions and BuildOffensiveAttackBlock");

		try
		{
			// 1-mob battle
			List<NpcInfo> oneMob = new List<NpcInfo>();
			oneMob.Add(new NpcInfo { NpcID = 65521, Name = "DummyA", Level = 1, HP = 50000, SP = 0, Element = 1, CON = 0, WIS = 0 });
			BattleManager.StartWildBattle(p1, oneMob, 140, null, eBattleType.normal);
			System.Collections.IDictionary sd = (System.Collections.IDictionary)fiSess.GetValue(null);
			object sess1 = sd[cid1];
			Assert(sess1 != null, "T287 Created 1-mob battle session");
			IList<Game.Battle.MobFighter> mobList1 = (IList<Game.Battle.MobFighter>)sess1.GetType().GetField("Mobs").GetValue(sess1);
			Game.Battle.MobFighter m1 = mobList1[0];

			m1.CurHP = 50000;
			int hpBeforeAoe1 = m1.CurHP;
			miCore.Invoke(null, new object[] {
				sess1, (byte)4, (byte)2, m1.GridX, m1.GridY, (ushort)25276,
				0, 2000, Affinity.Water, aoeIce, 1, 1.0, null, "T287Aoe1", RebornJob.none,
				0.0, 1.0, 0.0, 0, false, false, 0.0
			});
			int dmgAoe1Mob = hpBeforeAoe1 - m1.CurHP;

			m1.CurHP = 50000;
			int hpBeforeSingle1 = m1.CurHP;
			miCore.Invoke(null, new object[] {
				sess1, (byte)4, (byte)2, m1.GridX, m1.GridY, (ushort)25275,
				0, 2000, Affinity.Water, singleIce, 1, 1.0, null, "T287Single1", RebornJob.none,
				0.0, 1.0, 0.0, 0, false, false, 0.0
			});
			int dmgSingle1Mob = hpBeforeSingle1 - m1.CurHP;

			BattleManager.ForceClear(cid1);
			DrainOutgoingPackets(p1);

			// 4-mob battle
			List<NpcInfo> fourMobs = new List<NpcInfo>();
			for (int i = 0; i < 4; i++)
			{
				fourMobs.Add(new NpcInfo { NpcID = 65521, Name = "DummyA", Level = 1, HP = 50000, SP = 0, Element = 1, CON = 0, WIS = 0 });
			}
			BattleManager.StartWildBattle(p1, fourMobs, 140, null, eBattleType.normal);
			object sess4 = sd[cid1];
			Assert(sess4 != null, "T287 Created 4-mob battle session");
			IList<Game.Battle.MobFighter> mobList4 = (IList<Game.Battle.MobFighter>)sess4.GetType().GetField("Mobs").GetValue(sess4);
			Game.Battle.MobFighter m4_0 = mobList4[0];

			m4_0.CurHP = 50000;
			int hpBeforeAoe4 = m4_0.CurHP;
			miCore.Invoke(null, new object[] {
				sess4, (byte)4, (byte)2, m4_0.GridX, m4_0.GridY, (ushort)25276,
				0, 2000, Affinity.Water, aoeIce, 1, 1.0, null, "T287Aoe4", RebornJob.none,
				0.0, 1.0, 0.0, 0, false, false, 0.0
			});
			int dmgAoe4Mobs = hpBeforeAoe4 - m4_0.CurHP;

			double aoeRatio = (dmgAoe4Mobs > 0) ? ((double)dmgAoe1Mob / (double)dmgAoe4Mobs) : 0.0;
			Assert(dmgAoe1Mob > 0 && aoeRatio >= 0.94 && aoeRatio <= 1.06,
				"T287 25276 per-target dmg consistent for 1 mob (" + dmgAoe1Mob + ") vs 4 mobs (" + dmgAoe4Mobs + ", ratio=" + aoeRatio.ToString("0.000") + ")");
			Assert(dmgSingle1Mob > dmgAoe1Mob * 2.5,
				"T287 25275 single-target dmg (" + dmgSingle1Mob + ") > 2.5x 25276 AoE dmg (" + dmgAoe1Mob + ")");

			Console.WriteLine("  [PASS] T287_Battle_AreaCoeffUsesSkillTargetCountNotAliveMobs");
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T288_Battle_SkillTierDamageMultiplier(Phase4Ctx c)
	{
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		Console.WriteLine("[Test 288] Skill Tier Damage Multiplier (1.0 + effPower * 0.04)");

		SkillInfo basic = SkillDatLoader.Get(10001);
		SkillInfo arrowRain = SkillDatLoader.Get(11041);
		SkillInfo assassinate = SkillDatLoader.Get(15241);
		SkillInfo lowFire = SkillDatLoader.Get(11016);
		SkillInfo hakenTrue = SkillDatLoader.Get(15045);
		SkillInfo iceFall = SkillDatLoader.Get(25275);
		SkillInfo dragonSoul = SkillDatLoader.Get(15222);
		SkillInfo fatalStrike = SkillDatLoader.Get(25147);

		Assert(lowFire != null && hakenTrue != null && iceFall != null && dragonSoul != null && fatalStrike != null,
			"T288 Loaded core test skills from Skill.dat");

		Assert(Math.Abs(BattleManager.CalcSkillTierDamageMultiplier(basic) - 1.0) < 0.0001, "T288 10001 basic == 1.0x");
		Assert(Math.Abs(BattleManager.CalcSkillTierDamageMultiplier(arrowRain) - 1.0) < 0.0001, "T288 11041 arrow rain == 1.0x");
		Assert(Math.Abs(BattleManager.CalcSkillTierDamageMultiplier(assassinate) - 1.0) < 0.0001, "T288 15241 assassinate == 1.0x");
		Assert(Math.Abs(BattleManager.CalcSkillTierDamageMultiplier(lowFire) - 1.0672) < 0.01,
			"T288 11016 (紅焰) ~= 1.067x (actual=" + BattleManager.CalcSkillTierDamageMultiplier(lowFire).ToString("0.0000") + ")");
		Assert(Math.Abs(BattleManager.CalcSkillTierDamageMultiplier(hakenTrue) - 1.4723) < 0.01,
			"T288 15045 (真˙哈肯迪斯) ~= 1.472x (actual=" + BattleManager.CalcSkillTierDamageMultiplier(hakenTrue).ToString("0.0000") + ")");
		Assert(Math.Abs(BattleManager.CalcSkillTierDamageMultiplier(iceFall) - 1.6035) < 0.01,
			"T288 25275 (冰瀑爆) ~= 1.604x (actual=" + BattleManager.CalcSkillTierDamageMultiplier(iceFall).ToString("0.0000") + ")");
		Assert(Math.Abs(BattleManager.CalcSkillTierDamageMultiplier(dragonSoul) - 1.54) < 0.0001,
			"T288 15222 (Dragon Soul) == 1.54x");
		Assert(Math.Abs(BattleManager.CalcSkillTierDamageMultiplier(fatalStrike) - 1.60) < 0.0001,
			"T288 25147 (致命一擊) == 1.60x");

		try
		{
			List<NpcInfo> mobs = new List<NpcInfo>();
			mobs.Add(new NpcInfo { NpcID = 65522, Name = "DummyTier", Level = 1, HP = 50000, SP = 0, Element = 0, CON = 0, WIS = 0 });
			BattleManager.StartWildBattle(p1, mobs, 140, null, eBattleType.normal);
			FieldInfo fiSess = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static);
			System.Collections.IDictionary sd = (System.Collections.IDictionary)fiSess.GetValue(null);
			object sess = sd[cid1];
			Assert(sess != null, "T288 Created battle session");
			IList<Game.Battle.MobFighter> mobList = (IList<Game.Battle.MobFighter>)sess.GetType().GetField("Mobs").GetValue(sess);
			Game.Battle.MobFighter dummy = mobList[0];
			MethodInfo miCore = typeof(BattleManager).GetMethod("BuildOffensiveAttackBlock", BindingFlags.NonPublic | BindingFlags.Static);
			Assert(miCore != null, "T288 Found BuildOffensiveAttackBlock");

			dummy.CurHP = 50000;
			int hpBeforeLow = dummy.CurHP;
			miCore.Invoke(null, new object[] {
				sess, (byte)4, (byte)2, dummy.GridX, dummy.GridY, (ushort)11016,
				5000, 5000, Affinity.Normal, lowFire, 1, 1.0, null, "T288Low", RebornJob.none,
				0.0, 1.0, 0.0, 0, false, false, 0.0
			});
			int dmg11016 = hpBeforeLow - dummy.CurHP;

			dummy.CurHP = 50000;
			int hpBeforeHigh = dummy.CurHP;
			miCore.Invoke(null, new object[] {
				sess, (byte)4, (byte)2, dummy.GridX, dummy.GridY, (ushort)25275,
				5000, 5000, Affinity.Normal, iceFall, 1, 1.0, null, "T288High", RebornJob.none,
				0.0, 1.0, 0.0, 0, false, false, 0.0
			});
			int dmg25275 = hpBeforeHigh - dummy.CurHP;

			double ratio = (dmg11016 > 0) ? ((double)dmg25275 / (double)dmg11016) : 0.0;
			Assert(dmg11016 > 0 && dmg25275 > dmg11016 && ratio >= 1.45 && ratio <= 1.65,
				"T288 High-tier 25275 (" + dmg25275 + ") vs low-tier 11016 (" + dmg11016 + ") ratio=" + ratio.ToString("0.000"));

			Console.WriteLine("  [PASS] T288_Battle_SkillTierDamageMultiplier");
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T292_Battle_TurnSkippedActorDoesNotBlockRoundReadiness(Phase4Ctx c)
	{
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		Console.WriteLine("[Test 292] Turn-skipped actor (Paralyze/Freeze) does not block AllParticipantsReady");

		List<PetData> prevPets = p1.GetPetsSnapshot();
		byte prevActive = p1.ActivePetSlot;
		int origHp = p1.CurHP;
		int origFullHp = p1.FullHP;

		try
		{
			BattleManager.ForceClear(cid1);
			for (byte s = 1; s <= 4; s++) { if (p1.GetPet(s) != null) p1.RemovePet(s, false); }
			p1.CurHP = Math.Max(1, origFullHp);

			PetData pet = new PetData();
			pet.NpcID = 31153;
			pet.Name = "SnowGirlTest";
			pet.Level = 75;
			pet.CurHP = 3000;
			pet.CurSP = 500;
			pet.Int = 100; pet.Con = 50; pet.Str = 20; pet.Wis = 50; pet.Agi = 50;
			Assert(p1.AddPet(pet, false) && p1.SetActivePet(1, false), "T292 Added active test pet");

			NpcInfo mobNpc = new NpcInfo { NpcID = 17910, Name = "TestMob", Level = 20, HP = 5000, SP = 100, STR = 10, CON = 10, INT = 10, WIS = 10, AGI = 10 };
			List<NpcInfo> mobList = new List<NpcInfo> { mobNpc };

			FieldInfo fiSessions = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo miReady = typeof(BattleManager).GetMethod("AllParticipantsReady", BindingFlags.NonPublic | BindingFlags.Static);
			Assert(fiSessions != null && miReady != null, "T292 Resolved BattleManager reflection members");
			object sessDict = fiSessions.GetValue(null);

			// Case A: Player is Paralyzed, pet submits AC 50,1 ONLY -> round must resolve immediately!
			Assert(BattleManager.StartWildBattle(p1, mobList, 140), "T292a Started battle");
			object[] tArgs = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, tArgs) && tArgs[1] != null, "T292a Got session");
			object sess = tArgs[1];
			FieldInfo fiWaiting = sess.GetType().GetField("WaitingForAction");
			System.Collections.IList parts = (System.Collections.IList)sess.GetType().GetField("Participants").GetValue(sess);
			object part = parts[0];
			object pStatus = part.GetType().GetField("PlayerStatus").GetValue(part);
			object petStatus = part.GetType().GetField("PetStatus").GetValue(part);
			byte pGridX = (byte)part.GetType().GetField("GridX").GetValue(part);
			byte pGridY = (byte)part.GetType().GetField("GridY").GetValue(part);
			byte petGridX = (byte)part.GetType().GetField("PetGridX").GetValue(part);
			byte petGridY = (byte)part.GetType().GetField("PetGridY").GetValue(part);
			List<Game.Battle.MobFighter> mobs = (List<Game.Battle.MobFighter>)sess.GetType().GetField("Mobs").GetValue(sess);
			Game.Battle.MobFighter liveMob = mobs[0];

			pStatus.GetType().GetMethod("Apply").Invoke(pStatus, new object[] { BattleStatusType.Paralyze, 2 });
			Assert(!(bool)miReady.Invoke(null, new object[] { sess }), "T292a Not ready before pet submits command");

			BattleManager.OnPlayerAction(p1, petGridX, petGridY, liveMob.GridX, liveMob.GridY, 10001);
			Assert(!(bool)fiWaiting.GetValue(sess), "T292a Pet-only command resolved round immediately when player is Paralyzed");
			BattleManager.ForceClear(cid1);

			// Case B: Pet is Frozen, player submits AC 50,1 ONLY -> round must resolve immediately!
			Assert(BattleManager.StartWildBattle(p1, mobList, 140), "T292b Started battle");
			object[] tArgs2 = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, tArgs2) && tArgs2[1] != null, "T292b Got session");
			object sess2 = tArgs2[1];
			System.Collections.IList parts2 = (System.Collections.IList)sess2.GetType().GetField("Participants").GetValue(sess2);
			object part2 = parts2[0];
			object petStatus2 = part2.GetType().GetField("PetStatus").GetValue(part2);
			byte pGridX2 = (byte)part2.GetType().GetField("GridX").GetValue(part2);
			byte pGridY2 = (byte)part2.GetType().GetField("GridY").GetValue(part2);
			List<Game.Battle.MobFighter> mobs2 = (List<Game.Battle.MobFighter>)sess2.GetType().GetField("Mobs").GetValue(sess2);
			Game.Battle.MobFighter liveMob2 = mobs2[0];

			petStatus2.GetType().GetMethod("Apply").Invoke(petStatus2, new object[] { BattleStatusType.Freeze, 2 });
			Assert(!(bool)miReady.Invoke(null, new object[] { sess2 }), "T292b Not ready before player submits command");

			BattleManager.OnPlayerAction(p1, pGridX2, pGridY2, liveMob2.GridX, liveMob2.GridY, 10001);
			Assert(!(bool)sess2.GetType().GetField("WaitingForAction").GetValue(sess2), "T292b Player-only command resolved round immediately when pet is Frozen");
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			for (byte s = 1; s <= 4; s++) { if (p1.GetPet(s) != null) p1.RemovePet(s, false); }
			for (int i = 0; i < prevPets.Count; i++) p1.AddPet(prevPets[i], false);
			if (prevActive >= 1 && prevActive <= 4 && p1.GetPet(prevActive) != null) p1.SetActivePet(prevActive, false);
			p1.CurHP = origHp;
			DrainOutgoingPackets(p1);
		}
	}

	public static void T293_Battle_SkillDataMbtmAnimWaitCoversLateHitPopups(Phase4Ctx c)
	{
		Console.WriteLine("[Test 293] SkillData.MBTM anim timing loader & GetAnimWaitMs covers late-hit popups (25275)");
		int origCount = SkillDatLoader.AnimTimingCount;
		Assert(origCount > 1000, "T293 AnimTimingCount > 1000 (actual=" + origCount + ")");

		int dur;
		int lastHit;
		Assert(SkillDatLoader.TryGetAnimTiming(25275, out dur, out lastHit) && dur == 7254 && lastHit == 5500,
			"T293 Skill 25275 timing matched (dur=" + dur + ", lastHit=" + lastHit + ")");
		Assert(BattleManager.GetAnimWaitMs(25275, false) >= 6400 && BattleManager.GetAnimWaitMs(25275, true) >= 6700,
			"T293 Skill 25275 GetAnimWaitMs covers 5500ms hit popup (normal=" + BattleManager.GetAnimWaitMs(25275, false) + ", end=" + BattleManager.GetAnimWaitMs(25275, true) + ")");
		Assert(BattleManager.GetAnimWaitMs(25263, false) >= 7100,
			"T293 Sibling late-hit skill 25263 GetAnimWaitMs >= 7100 (actual=" + BattleManager.GetAnimWaitMs(25263, false) + ")");

		Assert(BattleManager.GetAnimWaitMs(10001, false) == 2200 &&
			BattleManager.GetAnimWaitMs(11016, false) == 3200 &&
			BattleManager.GetAnimWaitMs(25276, false) == 3200 &&
			BattleManager.GetAnimWaitMs(15045, false) == 3200,
			"T293 Normal/fast skills stayed snappy (10001/11016/25276/15045)");

		Assert(!SkillDatLoader.LoadAnimData(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "nonexistent_mbtm_293.MBTM")) &&
			SkillDatLoader.AnimTimingCount == origCount,
			"T293 Failed LoadAnimData returned false and preserved cached timings");
	}

	public static void T294_Battle_FullRestorePotionsAndPizzaInBattleAndField(Phase4Ctx c)
	{
		Console.WriteLine("[Test 294] Full-restore consumables (SpecialStatus 25/123: 33019, 32310, 32162) in battle & field");
		Player p1 = c.P1;
		uint cid1 = p1.CharID;
		int origHp = p1.CurHP;
		int origSp = p1.CurSP;
		List<PetData> prevPets = new List<PetData>();
		byte prevActive = p1.ActivePetSlot;
		for (byte s = 1; s <= 4; s++)
		{
			PetData ep = p1.GetPet(s);
			if (ep != null) prevPets.Add(ep);
		}

		try
		{
			BattleManager.ForceClear(cid1);
			for (byte s = 1; s <= 50; s++)
			{
				if (p1.Inv[s] != null && p1.Inv[s].ItemID > 0)
				{
					p1.Inv.RemoveItem(s, p1.Inv[s].Ammt, false);
				}
			}
			for (byte s = 1; s <= 4; s++)
			{
				if (p1.GetPet(s) != null) p1.RemovePet(s, false);
			}

			PetData pet = new PetData();
			pet.NpcID = 31153;
			pet.Name = "Snow294";
			pet.Level = 50;
			pet.CurHP = 100;
			pet.CurSP = 20;
			pet.Amity = 100;
			pet.Str = 20;
			pet.Con = 40;
			pet.Int = 50;
			pet.Wis = 30;
			pet.Agi = 30;
			Assert(p1.AddPet(pet, false), "T294 Added active pet");
			PetData addedPet = null;
			for (byte s = 1; s <= 4; s++)
			{
				if (p1.GetPet(s) != null) { addedPet = p1.GetPet(s); break; }
			}
			Assert(addedPet != null && p1.SetActivePet(addedPet.Slot, false), "T294 Activated pet slot=" + (addedPet != null ? addedPet.Slot : (byte)0));
			addedPet.CurHP = Math.Min(100, Math.Max(1, addedPet.FullHP - 100));
			addedPet.CurSP = Math.Min(20, Math.Max(0, addedPet.FullSP - 50));

			p1.Inv.AddItem((ushort)33019, 5); // 痊癒藥水
			p1.Inv.AddItem((ushort)32310, 2); // 痊癒聖水
			p1.Inv.AddItem((ushort)32162, 5); // 披薩

			NpcInfo mob = new NpcInfo();
			mob.NpcID = 17294; mob.Name = "Dummy294"; mob.Level = 10;
			mob.HP = 10000; mob.SP = 500; mob.STR = 10; mob.CON = 1; mob.AGI = 1;
			List<NpcInfo> mobs = new List<NpcInfo>();
			mobs.Add(mob);
			Assert(BattleManager.StartWildBattle(p1, mobs, 140), "T294 Started battle");
			DrainOutgoingPackets(p1);

			object sessDict = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
			object[] tArgs = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, tArgs) && tArgs[1] != null, "T294 Got session");
			object sess = tArgs[1];
			System.Collections.IList parts = (System.Collections.IList)sess.GetType().GetField("Participants").GetValue(sess);
			object part0 = parts[0];
			byte pX = (byte)part0.GetType().GetField("GridX").GetValue(part0);
			byte pY = (byte)part0.GetType().GetField("GridY").GetValue(part0);
			byte petX = (byte)part0.GetType().GetField("PetGridX").GetValue(part0);
			byte petY = (byte)part0.GetType().GetField("PetGridY").GetValue(part0);

			Type pendingTurnType = typeof(BattleManager).GetNestedType("PendingTurn", BindingFlags.NonPublic);
			MethodInfo execItemMi = typeof(BattleManager).GetMethod("ExecuteParticipantItemTurn", BindingFlags.NonPublic | BindingFlags.Static);

			Action<ushort, byte, byte, byte> useItem = delegate(ushort itemId, byte slot, byte dx, byte dy)
			{
				object turn = Activator.CreateInstance(pendingTurnType);
				pendingTurnType.GetField("ActorIndex").SetValue(turn, 0);
				pendingTurnType.GetField("ParticipantIndex").SetValue(turn, 0);
				pendingTurnType.GetField("IsItemUse").SetValue(turn, true);
				pendingTurnType.GetField("ItemId").SetValue(turn, itemId);
				pendingTurnType.GetField("InvSlot").SetValue(turn, slot);
				pendingTurnType.GetField("DstX").SetValue(turn, dx);
				pendingTurnType.GetField("DstY").SetValue(turn, dy);
				execItemMi.Invoke(null, new object[] { sess, part0, turn });
			};

			// 1. 33019 in battle on injured player -> full HP & AC 50,1 EffectCodeHp == FullHP - 100
			p1.CurHP = Math.Min(100, Math.Max(1, p1.FullHP - 50));
			int expectedHeal = p1.FullHP - p1.CurHP;
			int cnt33019Before = CountItem(p1, 33019);
			DrainOutgoingPackets(p1);
			useItem(33019, FindSlot(p1, 33019), pX, pY);
			Assert(CountItem(p1, 33019) == cnt33019Before - 1 && p1.CurHP == p1.FullHP,
				"T294a 33019 healed injured player to FullHP (hp=" + p1.CurHP + "/" + p1.FullHP + ")");
			List<byte[]> pkts = DrainOutgoingPackets(p1);
			bool sawExpectedHpEffect = false;
			for (int i = 0; i < pkts.Count; i++)
			{
				byte[] b = pkts[i];
				// AC 50,1 multi-action packet: check for EffectCodeHp (25) with uint value == expectedHeal
				if (b != null && b.Length >= 20 && b[4] == 50 && b[5] == 1)
				{
					for (int off = 0; off + 5 <= b.Length; off++)
					{
						if (b[off] == 25)
						{
							uint val = BitConverter.ToUInt32(b, off + 1);
							if (val == (uint)expectedHeal)
							{
								sawExpectedHpEffect = true;
								break;
							}
						}
					}
				}
			}
			Assert(sawExpectedHpEffect, "T294a 33019 broadcast AC 50,1 with EffectCodeHp=" + expectedHeal);

			// 2. 33019 in battle on full-HP player with NO negative status -> NOT consumed
			p1.CurHP = p1.FullHP;
			cnt33019Before = CountItem(p1, 33019);
			useItem(33019, FindSlot(p1, 33019), pX, pY);
			Assert(CountItem(p1, 33019) == cnt33019Before,
				"T294b 33019 NOT consumed on full-HP player without negative status");

			// 3. 33019 in battle on injured + poisoned/confused active pet -> full HP & statuses cleared
			addedPet.CurHP = Math.Min(100, Math.Max(1, addedPet.FullHP - 80));
			object petStatus = part0.GetType().GetField("PetStatus").GetValue(part0);
			MethodInfo stApply = petStatus.GetType().GetMethod("Apply");
			MethodInfo stHas = petStatus.GetType().GetMethod("Has");
			stApply.Invoke(petStatus, new object[] { BattleStatusType.Poison, 3 });
			stApply.Invoke(petStatus, new object[] { BattleStatusType.Confuse, 2 });
			cnt33019Before = CountItem(p1, 33019);
			useItem(33019, FindSlot(p1, 33019), petX, petY);
			Assert(CountItem(p1, 33019) == cnt33019Before - 1 &&
				addedPet.CurHP == addedPet.FullHP &&
				!(bool)stHas.Invoke(petStatus, new object[] { BattleStatusType.Poison }) &&
				!(bool)stHas.Invoke(petStatus, new object[] { BattleStatusType.Confuse }),
				"T294c 33019 healed injured pet to FullHP and cleared Poison/Confuse");

			// 4. 32310 in battle on injured player -> full HP
			p1.CurHP = Math.Min(100, Math.Max(1, p1.FullHP - 50));
			int cnt32310Before = CountItem(p1, 32310);
			useItem(32310, FindSlot(p1, 32310), pX, pY);
			Assert(CountItem(p1, 32310) == cnt32310Before - 1 && p1.CurHP == p1.FullHP,
				"T294d 32310 healed injured player to FullHP");

			// 5. 32162 Pizza in battle on injured + low-SP player -> full HP & full SP; full -> NOT consumed
			p1.CurHP = Math.Min(100, Math.Max(1, p1.FullHP - 50));
			p1.CurSP = Math.Min(10, Math.Max(0, p1.FullSP - 30));
			int cnt32162Before = CountItem(p1, 32162);
			useItem(32162, FindSlot(p1, 32162), pX, pY);
			Assert(CountItem(p1, 32162) == cnt32162Before - 1 && p1.CurHP == p1.FullHP && p1.CurSP == p1.FullSP,
				"T294e 32162 restored player to FullHP and FullSP in battle");

			cnt32162Before = CountItem(p1, 32162);
			useItem(32162, FindSlot(p1, 32162), pX, pY);
			Assert(CountItem(p1, 32162) == cnt32162Before,
				"T294e 32162 NOT consumed on full HP/SP player");

			// 6. Out-of-battle Inventory.onItemUsed
			BattleManager.ForceClear(cid1);

			// 6a. 33019 on injured player with qty=2 -> consumes only 1, FullHP
			p1.CurHP = Math.Min(100, Math.Max(1, p1.FullHP - 50));
			cnt33019Before = CountItem(p1, 33019);
			p1.Inv.onItemUsed(FindSlot(p1, 33019), 0, 2);
			Assert(CountItem(p1, 33019) == cnt33019Before - 1 && p1.CurHP == p1.FullHP,
				"T294f 33019 out-of-battle consumed 1 (qty=2 requested) and restored FullHP");

			// 6b. 33019 on full-HP player -> consumes 0
			cnt33019Before = CountItem(p1, 33019);
			p1.Inv.onItemUsed(FindSlot(p1, 33019), 0, 1);
			Assert(CountItem(p1, 33019) == cnt33019Before,
				"T294f 33019 out-of-battle NOT consumed on full-HP player");

			// 6c. 32162 on injured + low-SP pet with qty=2 -> consumes only 1, pet FullHP & FullSP
			addedPet.CurHP = Math.Min(100, Math.Max(1, addedPet.FullHP - 80));
			addedPet.CurSP = Math.Min(10, Math.Max(0, addedPet.FullSP - 40));
			cnt32162Before = CountItem(p1, 32162);
			p1.Inv.onItemUsed(FindSlot(p1, 32162), addedPet.Slot, 2);
			Assert(CountItem(p1, 32162) == cnt32162Before - 1 && addedPet.CurHP == addedPet.FullHP && addedPet.CurSP == addedPet.FullSP,
				"T294g 32162 out-of-battle consumed 1 (qty=2 requested) and restored pet FullHP & FullSP");
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			for (byte s = 1; s <= 4; s++) { if (p1.GetPet(s) != null) p1.RemovePet(s, false); }
			for (int i = 0; i < prevPets.Count; i++) p1.AddPet(prevPets[i], false);
			if (prevActive >= 1 && prevActive <= 4 && p1.GetPet(prevActive) != null) p1.SetActivePet(prevActive, false);
			p1.CurHP = origHp;
			p1.CurSP = origSp;
			DrainOutgoingPackets(p1);
		}
	}
}
