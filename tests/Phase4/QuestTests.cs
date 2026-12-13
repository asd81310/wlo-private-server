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
// Domain: Quest (tests run in original order; use dev.ps1 -TestFilter Quest)
static partial class Phase4Tests
{
	// Original [Test 4] (migrated from TestPhase4.cs)
	public static void T04_Quest_4(Phase4Ctx c)
	{
		Player p1 = c.P1, p2 = c.P2; uint cid1 = c.Cid1, cid2 = c.Cid2;
		CharacterDataBase cdb = c.Cdb; GameDataBase gdb = c.Gdb; PhxItemDat itemDat = c.ItemDat; GameMap sharedMap = c.Map; string msg;
			Console.WriteLine("[Test 4] Advanced Quest Conditions, Actions & PerformReborn");
			p1.SetQuestFlag(10040, 2);
			EvSub flagCond = new EvSub();
			flagCond.words = new ushort[6] { 10040, 5, 2, 5, 0, 0 }; // flag 10040 == 0? wait w3: op=5 target=0 -> wait target=2 => (2<<8)|5 = 517
			flagCond.words[3] = (ushort)((2 << 8) | 5);
			Assert(QuestEventEngine.EvaluateCondition(p1, flagCond), "Quest cond (flag, w1=5) == 2 passed");

			PetData loka = PetHelper.CreateByNpcId(14162);
			p1.AddPet(loka, false);
			p1.SetActivePet(loka.Slot, false);
			EvSub compCond = new EvSub();
			compCond.words = new ushort[6] { 2, 9, 14162, 0, 0, 0 };
			Assert(QuestEventEngine.EvaluateCondition(p1, compCond), "Quest cond (2,9,14162) companion check passed");

			// Synthetic EveEventLoader map + StartNpcInteraction action test (dp=14 skill, dp=1 d1=11 item, dp=1 d1=4 heal)
			FieldInfo fiMaps = typeof(EveEventLoader).GetField("_maps", BindingFlags.NonPublic | BindingFlags.Static);
			Dictionary<ushort, EvMap> mapsDict = (Dictionary<ushort, EvMap>)fiMaps.GetValue(null);
			EvMap synMap = new EvMap();
			EvEvent synEv = new EvEvent();
			synEv.clickID = 1;
			EvSub synSub = new EvSub();
			synSub.subIndex = 1;
			synSub.words = new ushort[6] { 0, 0, 0, 0, 0, (ushort)(1 << 8) };
			EvSubSub actSkill = new EvSubSub();
			actSkill.subsubIndex = 1;
			actSkill.dialogPtr = 14;
			actSkill.d1 = 11014;
			EvSubSub actItem = new EvSubSub();
			actItem.subsubIndex = 2;
			actItem.dialogPtr = 1;
			actItem.d1 = 11;
			actItem.d2 = 41001;
			EvSubSub actHeal = new EvSubSub();
			actHeal.subsubIndex = 3;
			actHeal.dialogPtr = 1;
			actHeal.d1 = 4;
			synSub.items.Add(actSkill);
			synSub.items.Add(actItem);
			synSub.items.Add(actHeal);
			synEv.subs.Add(synSub);
			synMap.events[1] = synEv;
			EvNpc synNpc = new EvNpc();
			synNpc.clickId = 1;
			synNpc.npcId = 9999;
			synNpc.ev.Add(1);
			mapsDict[65500] = synMap;

			p1.CurHP = 1;
			p1.CurSP = 1;
			Assert(QuestEventEngine.StartNpcInteraction(p1, 65500, 1, synNpc), "QuestEventEngine.StartNpcInteraction succeeded");
			Assert(p1.HasSkill(11014), "Quest action dp=14 granted skill 11014");
			Assert(p1.Inv.ContainsItem(41001), "Quest action dp=1,d1=11 granted item 41001");
			Assert(p1.CurHP == p1.FullHP && p1.CurSP == p1.FullSP, "Quest action dp=1,d1=4 restored HP/SP");

			// Insert synthetic character row for Rebirth DB round-trip test
			cdb.ExecuteNonQuery("INSERT INTO characters (charID, slot, head, body, name, name_clean, nickname, location_map, location_x, location_y, haircolor, skincolor, clothingcolor, eyecolor, gold, element, rebirth, job, online) VALUES (9999999, 1, 1, 1, 'TestLeader', 'testleader', '', 10001, 500, 500, 0, 0, 0, 0, 300, 1, 0, 0, 0);");
			p1.TotalExp = 5000L;
			Assert(p1.PerformReborn(RebornJob.Killer), "PerformReborn(Killer) succeeded");
			Assert(p1.Reborn && p1.Job == RebornJob.Killer && p1.TotalExp == 0L, "Reborn=true, Job=Killer, TotalExp reset to 0");
			Assert(!p1.PerformReborn(RebornJob.Warrior), "Second PerformReborn blocked");
			Assert(cdb.WritePlayer(cid1, p1), "WritePlayer persisted rebirth & job");
			DataTable dtReb = cdb.GetDataTable("SELECT rebirth, job FROM characters WHERE charID = 9999999;");
			Assert(dtReb != null && dtReb.Rows.Count == 1 && dtReb.Rows[0]["rebirth"].ToString() == "1" && dtReb.Rows[0]["job"].ToString() == ((int)RebornJob.Killer).ToString(),
				"MariaDB characters.rebirth=1 & job=Killer verified");
	}

	// Original [Test 12] (migrated from TestPhase4.cs)
	public static void T12_Quest_12(Phase4Ctx c)
	{
		Player p1 = c.P1, p2 = c.P2; uint cid1 = c.Cid1, cid2 = c.Cid2;
		CharacterDataBase cdb = c.Cdb; GameDataBase gdb = c.Gdb; PhxItemDat itemDat = c.ItemDat; GameMap sharedMap = c.Map; string msg;
			Console.WriteLine("[Test 12] Fortune-Teller Grandma Cutscene (dp=8) + Tent (36002) & Notebook (34038) Reward");
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.SetQuestFlag(13042, 1);
			p1.SetQuestFlag(13043, 0);
			GenericMap gm12003 = new GenericMap(12003);
			p1.CurMap = gm12003;
			EvNpc door12003_2 = EveEventLoader.GetDoor(12003, 2);
			Assert(door12003_2 != null && door12003_2.ev.Count > 0 && door12003_2.ev[0] == 4, "Loaded map 12003 door #2 -> ev=4");
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 12003, 2, door12003_2), "Started map 12003 door #2 interaction");
			bool wDlg12, wMenu12; int actIdx12;
			Assert(QuestEventEngine.GetSessionState(cid1, out wDlg12, out wMenu12, out actIdx12) && wDlg12, "Session paused waiting for .sty cutscene 11003");
			Assert(!p1.Inv.ContainsItem(36002), "Tent (36002) not yet granted before cutscene ends");
			List<byte[]> styOut12 = DrainOutgoingPackets(p1);
			bool gotSty11003 = false;
			for (int i = 0; i < styOut12.Count; i++)
			{
				byte[] b = styOut12[i];
				if (b.Length >= 19 && b[4] == 20 && b[5] == 1 && b[10] == 5 && b[14] == 1 && BitConverter.ToUInt32(b, 15) == 11003u)
					gotSty11003 = true;
			}
			Assert(gotSty11003, "Emitted AC 20,1 actionType=5 mode=1 sty=11003");
			Assert(QuestEventEngine.OnDialogNext(p1), "OnDialogNext advanced after cutscene 11003");
			Assert(p1.Inv.ContainsItem(36002), "Fortune-Teller door #2 granted Tent (36002)");
			Assert(p1.Inv.ContainsItem(34038), "Fortune-Teller door #2 granted Notebook (34038) via Item.dat fallback");
			Assert(p1.GetQuestFlag(13042) == 0 && p1.GetQuestFlag(13043) == 1, "Fortune-Teller quest flags updated (13042=0, 13043=1)");
			List<byte[]> afterSty12 = DrainOutgoingPackets(p1);
			bool gotHideGrandma1 = false, gotShowGrandma2 = false, gotAc20End12 = false;
			for (int i = 0; i < afterSty12.Count; i++)
			{
				byte[] b = afterSty12[i];
				if (b.Length >= 10 && b[4] == 22 && b[5] == 10 && BitConverter.ToUInt16(b, 6) == 1) gotHideGrandma1 = true;
				if (b.Length >= 10 && b[4] == 22 && b[5] == 11 && BitConverter.ToUInt16(b, 6) == 2) gotShowGrandma2 = true;
				if (b.Length >= 6 && b[4] == 20 && b[5] == 8) gotAc20End12 = true;
			}
			Assert(gotHideGrandma1 && gotShowGrandma2 && gotAc20End12, "Grandma #1 hidden (AC 22,10), Grandma #2 shown (AC 22,11), and AC 20,8 sent");
			QuestEventEngine.ClearPlayerState(cid1);
	}

	// Original [Test 17] (migrated from TestPhase4.cs)
	public static void T17_Quest_17(Phase4Ctx c)
	{
		Player p1 = c.P1, p2 = c.P2; uint cid1 = c.Cid1, cid2 = c.Cid2;
		CharacterDataBase cdb = c.Cdb; GameDataBase gdb = c.Gdb; PhxItemDat itemDat = c.ItemDat; GameMap sharedMap = c.Map; string msg;
		GenericMap gm11016 = new GenericMap(11016);
			Console.WriteLine("[Test 17] Little Monkey Multi-Cutscene Chain (12000 -> 11011) + Join + Hide");
			p1.RemovePetByNpcId(17162, true);
			p1.SetQuestFlag(12002, 0);
			p1.SetQuestFlag(12003, 0);
			p1.CurMap = gm11016;
			EvNpc npc11016_1 = EveEventLoader.GetNpc(11016, 1);
			Assert(npc11016_1 != null && npc11016_1.ev.Count > 0 && npc11016_1.ev[0] == 1, "Loaded map 11016 NPC #1 -> ev=1");
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 11016, 1, npc11016_1), "Started map 11016 NPC #1 interaction");
			bool wDlg17, wMenu17; int actIdx17;
			Assert(QuestEventEngine.GetSessionState(cid1, out wDlg17, out wMenu17, out actIdx17) && wDlg17, "Session paused on first .sty cutscene 12000");
			List<byte[]> styOut17_1 = DrainOutgoingPackets(p1);
			bool gotSty12000 = false;
			for (int i = 0; i < styOut17_1.Count; i++)
			{
				byte[] b = styOut17_1[i];
				if (b.Length >= 19 && b[4] == 20 && b[5] == 1 && b[10] == 5 && b[14] == 2 && BitConverter.ToUInt32(b, 15) == 12000u)
					gotSty12000 = true;
			}
			Assert(gotSty12000, "Emitted AC 20,1 actionType=5 mode=2 sty=12000");
			Assert(QuestEventEngine.OnDialogNext(p1), "OnDialogNext advanced from 12000 to 11011");
			Assert(QuestEventEngine.GetSessionState(cid1, out wDlg17, out wMenu17, out actIdx17) && wDlg17, "Session paused on second .sty cutscene 11011");
			List<byte[]> styOut17_2 = DrainOutgoingPackets(p1);
			bool gotSty11011 = false;
			for (int i = 0; i < styOut17_2.Count; i++)
			{
				byte[] b = styOut17_2[i];
				if (b.Length >= 19 && b[4] == 20 && b[5] == 1 && b[10] == 5 && b[14] == 1 && BitConverter.ToUInt32(b, 15) == 11011u)
					gotSty11011 = true;
			}
			Assert(gotSty11011, "Emitted AC 20,1 actionType=5 mode=1 sty=11011");
			Assert(QuestEventEngine.OnDialogNext(p1), "OnDialogNext completed EV#1 Sub#7 after 11011");
			Assert(p1.HasPet(17162), "Little Monkey (17162) joined party");
			Assert(p1.GetQuestFlag(12003) == 1, "Flag 12003 incremented to 1");
			List<byte[]> afterSty17 = DrainOutgoingPackets(p1);
			bool gotHideMonkey = false, gotAc20End17 = false;
			for (int i = 0; i < afterSty17.Count; i++)
			{
				byte[] b = afterSty17[i];
				if (b.Length >= 10 && b[4] == 22 && b[5] == 10 && BitConverter.ToUInt16(b, 6) == 1) gotHideMonkey = true;
				if (b.Length >= 6 && b[4] == 20 && b[5] == 8) gotAc20End17 = true;
			}
			Assert(gotHideMonkey && gotAc20End17, "Little Monkey hidden (AC 22,10 click=1) and AC 20,8 sent");
			QuestEventEngine.ClearPlayerState(cid1);
	}

	// Original [Test 18] (migrated from TestPhase4.cs)
	public static void T18_Quest_18(Phase4Ctx c)
	{
		Player p1 = c.P1, p2 = c.P2; uint cid1 = c.Cid1, cid2 = c.Cid2;
		CharacterDataBase cdb = c.Cdb; GameDataBase gdb = c.Gdb; PhxItemDat itemDat = c.ItemDat; GameMap sharedMap = c.Map; string msg;
		PetData loka = PetHelper.CreateByNpcId(14162); p1.AddPet(loka, false); p1.SetActivePet(loka.Slot, false);
			Console.WriteLine("[Test 18] Authentic Warp Table (12000/60000/12005) & Xiao Lan Battle Choice Menu (12002 EV#5)");
			Assert(EveWarpLoader.GetWarp(12000, 1).DstMap == 60000, "12000 wid #1 (door #1) -> 60000 (North Island)");
			Assert(EveWarpLoader.GetWarp(12000, 2).DstMap == 60001, "12000 wid #2 (door #7) -> 60001 (South Forest)");
			Assert(EveWarpLoader.GetWarp(12000, 3).DstMap == 12001, "12000 wid #3 (door #4) -> 12001 (Loka House)");
			Assert(EveWarpLoader.GetWarp(12000, 4).DstMap == 12002, "12000 wid #4 (door #2) -> 12002 (Xiao Lan House)");
			Assert(EveWarpLoader.GetWarp(12000, 5).DstMap == 12004, "12000 wid #5 (door #3) -> 12004 (Villager House)");
			Assert(EveWarpLoader.GetWarp(12000, 6).DstMap == 12003, "12000 wid #6 (door #6) -> 12003 (Fortune-Teller)");
			Assert(EveWarpLoader.GetWarp(12000, 7).DstMap == 12005, "12000 wid #7 (door #5) -> 12005 (Loka Cave 1F)");
			Assert(EveWarpLoader.GetWarp(60000, 1).DstMap == 11016, "60000 wid #1 (door #1) -> 11016 (Beach)");
			Assert(EveWarpLoader.GetWarp(60000, 2).DstMap == 58001, "60000 wid #2 (door #3/#4) -> 58001 (Top-Left Sea)");
			Assert(EveWarpLoader.GetWarp(60000, 4).DstMap == 12000, "60000 wid #4 (door #2) -> 12000 (Kelan Village)");
			Assert(EveWarpLoader.GetWarp(12005, 1).DstMap == 12006, "12005 wid #1 (door #2) -> 12006 (Loka Cave 2F)");
			Assert(EveWarpLoader.GetWarp(12005, 2).DstMap == 12000, "12005 wid #2 (door #1) -> 12000 (Kelan Village)");

			// 18b. Xiao Lan (12002 NPC #4 -> EV#5): 4 dialogs -> dp=1,d1=4,d2=1 choice menu -> choice 30 -> 2 dialogs -> battle
			p1.SetQuestFlag(13032, 0);
			p1.SetQuestFlag(13033, 0);
			GenericMap gm12002_test18 = new GenericMap(12002);
			p1.CurMap = gm12002_test18;
			EvNpc npc12002_4 = EveEventLoader.GetNpc(12002, 4);
			Assert(npc12002_4 != null && npc12002_4.ev.Count > 0 && npc12002_4.ev[0] == 5, "Loaded map 12002 NPC #4 -> ev=5");
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 12002, 4, npc12002_4), "Started Xiao Lan robber interaction (12002 EV#5)");
			for (int d = 0; d < 3; d++)
			{
				Assert(QuestEventEngine.OnDialogNext(p1), "Xiao Lan dialog next #" + (d + 1));
			}
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.OnDialogNext(p1), "Xiao Lan dialog #4 -> player choice menu (dp=1, d1=4, d2=1)");
			bool wDlg18, wMenu18; int actIdx18;
			Assert(QuestEventEngine.GetSessionState(cid1, out wDlg18, out wMenu18, out actIdx18) && wMenu18 && !wDlg18,
				"Session waiting on player choice menu (WaitingMenu=true)");
			List<byte[]> menuOut18 = DrainOutgoingPackets(p1);
			bool gotPlayerMenu18 = false;
			for (int i = 0; i < menuOut18.Count; i++)
			{
				byte[] b = menuOut18[i];
				if (b.Length >= 22 && b[4] == 20 && b[5] == 1 && b[10] == 6 && b[11] == 7 && BitConverter.ToUInt16(b, 19) == 1)
					gotPlayerMenu18 = true;
			}
			Assert(gotPlayerMenu18, "Emitted AC 20,1 actionType=6 targetKind=7 groupId=1 for dp=1,d1=4 menu");
			Assert(QuestEventEngine.OnMenuChoice(p1, 30), "Selected choice 30 (fight robber)");
			Assert(QuestEventEngine.OnDialogNext(p1), "Advanced choice dialog #1");
			Assert(QuestEventEngine.OnDialogNext(p1), "Advanced choice dialog #2 -> triggered dp=4 battle");
			Assert(BattleManager.IsInBattle(cid1), "Xiao Lan robber battle started!");
			BattleManager.ForceClear(cid1);
			QuestEventEngine.ClearPlayerState(cid1);
	}

	// Original [Test 21] (migrated from TestPhase4.cs)
	public static void T21_Quest_21(Phase4Ctx c)
	{
		Player p1 = c.P1, p2 = c.P2; uint cid1 = c.Cid1, cid2 = c.Cid2;
		CharacterDataBase cdb = c.Cdb; GameDataBase gdb = c.Gdb; PhxItemDat itemDat = c.ItemDat; GameMap sharedMap = c.Map; string msg;
		PetData loka = PetHelper.CreateByNpcId(14162); p1.AddPet(loka, false); p1.SetActivePet(loka.Slot, false);
			Console.WriteLine("[Test 21] Map-Enter Pre-Events (sec[9]) Visibility");
			List<EvEvent> pre12007 = EveEventLoader.GetPreEvents(12007);
			Assert(pre12007 != null && pre12007.Count == 3, "Loaded 3 sec[9] pre-events for Map 12007");
			p1.RemovePetByNpcId(14162, true);
			PetData lokaPet = PetHelper.CreateByNpcId(14162);
			Assert(lokaPet != null && p1.AddPet(lokaPet, true), "Added Loka (14162) pet for 12007 pre-event test");
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.SetQuestFlag(13044, 1);
			p1.SetQuestFlag(13045, 0);
			DrainOutgoingPackets(p1);
			QuestEventEngine.ApplyPreEvents(p1, 12007);
			List<byte[]> preOut12007 = DrainOutgoingPackets(p1);
			bool showBabyCham = false, showScroll = false;
			for (int i = 0; i < preOut12007.Count; i++)
			{
				byte[] b = preOut12007[i];
				if (b.Length >= 10 && b[4] == 22 && b[5] == 11)
				{
					ushort cidPre = BitConverter.ToUInt16(b, 6);
					if (cidPre == 1) showBabyCham = true;
					if (cidPre == 3) showScroll = true;
				}
			}
			Assert(showBabyCham && showScroll, "12007 ApplyPreEvents showed Baby Chameleon (click=1) and Scroll (click=3)");
			p1.RemovePetByNpcId(14162, true);

			p1.SetQuestFlag(13042, 0);
			p1.SetQuestFlag(13043, 1);
			DrainOutgoingPackets(p1);
			QuestEventEngine.ApplyPreEvents(p1, 12003);
			List<byte[]> preOut12003 = DrainOutgoingPackets(p1);
			bool hideGrandma1_pre = false, showGrandma2_pre = false;
			for (int i = 0; i < preOut12003.Count; i++)
			{
				byte[] b = preOut12003[i];
				if (b.Length >= 10 && b[4] == 22 && b[5] == 10 && BitConverter.ToUInt16(b, 6) == 1) hideGrandma1_pre = true;
				if (b.Length >= 10 && b[4] == 22 && b[5] == 11 && BitConverter.ToUInt16(b, 6) == 2) showGrandma2_pre = true;
			}
			Assert(hideGrandma1_pre && showGrandma2_pre, "12003 ApplyPreEvents hid Grandma #1 and showed Grandma #2");

			p1.SetQuestFlag(13032, 0);
			p1.SetQuestFlag(13033, 1);
			DrainOutgoingPackets(p1);
			QuestEventEngine.ApplyPreEvents(p1, 12002);
			List<byte[]> preOut12002 = DrainOutgoingPackets(p1);
			bool hideRobber4 = false, hideRobber5 = false;
			for (int i = 0; i < preOut12002.Count; i++)
			{
				byte[] b = preOut12002[i];
				if (b.Length >= 10 && b[4] == 22 && b[5] == 10)
				{
					ushort cidPre = BitConverter.ToUInt16(b, 6);
					if (cidPre == 4) hideRobber4 = true;
					if (cidPre == 5) hideRobber5 = true;
				}
			}
			Assert(hideRobber4 && hideRobber5, "12002 ApplyPreEvents hid defeated robbers (click=4,5)");
	}

	// Original [Test 24] (migrated from TestPhase4.cs)
	public static void T24_Quest_24(Phase4Ctx c)
	{
		Player p1 = c.P1, p2 = c.P2; uint cid1 = c.Cid1, cid2 = c.Cid2;
		CharacterDataBase cdb = c.Cdb; GameDataBase gdb = c.Gdb; PhxItemDat itemDat = c.ItemDat; GameMap sharedMap = c.Map; string msg;
		GenericMap gm12002_test18 = new GenericMap(12002);
		EvNpc npc12002_4 = EveEventLoader.GetNpc(12002, 4);
			Console.WriteLine("[Test 24] Supplemental Star (30025) Rewards & No-Duplicate Guard");
			Assert(QuestEventEngine.GetSupplementalStarReward(13033) == 1, "GetSupplementalStarReward(13033) == 1");
			Assert(QuestEventEngine.GetSupplementalStarReward(10023) == 1, "GetSupplementalStarReward(10023) == 1");
			Assert(QuestEventEngine.GetSupplementalStarReward(50021) == 1, "GetSupplementalStarReward(50021) == 1");
			Assert(QuestEventEngine.GetSupplementalStarReward(13007) == 2, "GetSupplementalStarReward(13007) == 2");
			Assert(QuestEventEngine.GetSupplementalStarReward(13025) == 2, "GetSupplementalStarReward(13025) == 2");
			Assert(QuestEventEngine.GetSupplementalStarReward(12021) == 0, "GetSupplementalStarReward(12021) == 0 (non-Star quest)");

			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.SetQuestFlag(13032, 0);
			p1.SetQuestFlag(13033, 0);
			p1.CurMap = gm12002_test18;
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 12002, 4, npc12002_4), "Started Xiao Lan 12002 EV#5 for Star test");
			for (int d = 0; d < 4; d++) Assert(QuestEventEngine.OnDialogNext(p1), "Xiao Lan pre-menu dialog #" + (d + 1));
			Assert(QuestEventEngine.OnMenuChoice(p1, 30), "Selected fight robber (choice=30)");
			Assert(QuestEventEngine.OnDialogNext(p1), "Choice dialog #1");
			Assert(QuestEventEngine.OnDialogNext(p1), "Choice dialog #2 -> battle");
			Assert(BattleManager.IsInBattle(cid1), "Xiao Lan battle started for Star test");
			QuestEventEngine.OnBattleResult(p1, true);
			for (int guard = 0; guard < 30 && QuestEventEngine.OnDialogNext(p1); guard++) { }
			BattleManager.ForceClear(cid1);
			Assert(p1.GetQuestFlag(13033) == 1, "Xiao Lan completion flag 13033 set to 1");

			int shaleCount = 0, starCount = 0;
			for (byte s = 1; s <= 50; s++)
			{
				InvItem it = p1.Inv[s];
				if (it != null && it.Ammt > 0)
				{
					if (it.ItemID == 43002) shaleCount += it.Ammt;
					if (it.ItemID == 30025) starCount += it.Ammt;
				}
			}
			Assert(shaleCount == 2 && starCount == 1, "Xiao Lan quest awarded BOTH Shale (43002) x2 and Star (30025) x1");

			// Re-triggering OnBattleResult when flag 13033 is already 1 must NOT duplicate 30025
			QuestEventEngine.OnBattleResult(p1, true);
			int starCountAfter = 0;
			for (byte s = 1; s <= 50; s++)
			{
				InvItem it = p1.Inv[s];
				if (it != null && it.Ammt > 0 && it.ItemID == 30025) starCountAfter += it.Ammt;
			}
			Assert(starCountAfter == 1, "No duplicate 30025 Star awarded when flag 13033 already set");
			QuestEventEngine.ClearPlayerState(cid1);
	}

	public static void T48_Quest_DoorEventDispatchAndNoSelfLoop(Phase4Ctx c)
	{
		Player p1 = c.P1;
		Console.WriteLine("[Test 48] AC20.Recv8 door-event-first dispatch (12052 Inn 2F escape, 12050/12000/12005/60000)");
		Type cgType = typeof(WorldServer).Assembly.GetType("System.cGlobal");
		FieldInfo gWorldF = cgType.GetField("gWorld", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
		object prevWorld = gWorldF.GetValue(null);
		WorldServer ws = (WorldServer)global::System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(WorldServer));
		FieldInfo mlF = typeof(WorldServer).GetField("MapList", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		if (mlF != null) mlF.SetValue(ws, new global::System.Collections.Concurrent.ConcurrentDictionary<ushort, GameMap>());
		gWorldF.SetValue(null, ws);
		try
		{
		Wonderland_Private_Server.ActionCodes.AC20 ac20 = new Wonderland_Private_Server.ActionCodes.AC20();
		Action<ushort, ushort> stepDoor = delegate(ushort mapId, ushort doorId)
		{
			GameMap m = ws.GetMap(mapId);
			m.Warp_In(TeleportType.Login, p1, new Game.Maps.WarpData { DstMap = mapId, DstX_Axis = 500, DstY_Axis = 300 }, 0);
			p1.Flags.Remove(PlayerFlag.Warping);
			DrainOutgoingPackets(p1);
			byte[] raw = new byte[8];
			raw[0] = 244; raw[1] = 68; raw[2] = 4; raw[3] = 0;
			raw[4] = 20; raw[5] = 8; raw[6] = (byte)(doorId & 0xFF); raw[7] = (byte)(doorId >> 8);
			RecievePacket rp = new RecievePacket(raw);
			rp.Unpack8();
			ac20.ProcessPkt(p1, rp);
		};

		// 12052 Inn 2F: door #2 (Niece quest trigger) must NOT self-loop warp to (403,384)
		stepDoor(12052, 2);
		Assert(p1.CurMap != null && p1.CurMap.MapID == 12052 && p1.CurX == 500 && p1.CurY == 300,
			"12052 door #2 did NOT self-loop teleport player away from stairs");
		List<byte[]> pkts12052_2 = DrainOutgoingPackets(p1);
		Assert(pkts12052_2.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }),
			"12052 door #2 sent AC 20,8 unlock");

		// 12052 Inn 2F: door #1 (stairs) must exit cleanly to 12051 Inn 1F
		stepDoor(12052, 1);
		Assert(p1.CurMap != null && p1.CurMap.MapID == 12051, "12052 door #1 exited to 12051 (Inn 1F)");

		// 12050 Wellington Village: doors route via door.ev -> true warpId, quest door #15 does NOT hijack-warp to 12052
		stepDoor(12050, 2);
		Assert(p1.CurMap.MapID == 12051, "12050 door #2 -> 12051 (Inn 1F)");
		stepDoor(12050, 6);
		Assert(p1.CurMap.MapID == 12054, "12050 door #6 -> 12054 (Item Shop)");
		stepDoor(12050, 7);
		Assert(p1.CurMap.MapID == 12053, "12050 door #7 -> 12053 (Weapon Shop)");
		stepDoor(12050, 15);
		Assert(p1.CurMap.MapID == 12050, "12050 door #15 quest trigger did NOT hijack-warp to 12052");

		// 12000 Kelan Village & 12005 Cave 1F & 60000 North Island
		stepDoor(12000, 2);
		Assert(p1.CurMap.MapID == 12002, "12000 door #2 -> 12002 (Xiao Lan House)");
		stepDoor(12000, 5);
		Assert(p1.CurMap.MapID == 12005, "12000 door #5 -> 12005 (Loka Cave 1F)");
		stepDoor(12000, 7);
		Assert(p1.CurMap.MapID == 60001, "12000 door #7 -> 60001 (South Forest)");
		stepDoor(12000, 8);
		Assert(p1.CurMap.MapID == 12000 && p1.CurX == 500 && p1.CurY == 300, "12000 door #8 hot spring trigger did NOT self-loop");
		stepDoor(12005, 1);
		Assert(p1.CurMap.MapID == 12000, "12005 door #1 -> 12000 (Kelan Village)");
		stepDoor(12005, 2);
		Assert(p1.CurMap.MapID == 12006, "12005 door #2 -> 12006 (Loka Cave 2F)");
		stepDoor(60000, 2);
		Assert(p1.CurMap.MapID == 12000, "60000 door #2 -> 12000 (Kelan Village)");
		stepDoor(60000, 3);
		Assert(p1.CurMap.MapID == 58001, "60000 door #3 -> 58001 (Top-Left Sea)");
		}
		finally
		{
			gWorldF.SetValue(null, prevWorld);
			QuestEventEngine.ClearPlayerState(c.Cid1);
		}
	}

}
