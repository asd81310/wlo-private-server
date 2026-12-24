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
using Network.Packets;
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
			EvSub compCond = new EvSub();
			compCond.words = new ushort[6] { 2, 9, 14162, 0, 0, 0 };
			Assert(QuestEventEngine.EvaluateCondition(p1, compCond), "Quest cond (2,9,14162) true when companion not in party");
			p1.AddPet(loka, false);
			p1.SetActivePet(loka.Slot, false);
			Assert(!QuestEventEngine.EvaluateCondition(p1, compCond), "Quest cond (2,9,14162) false when companion already in party");

			// Synthetic EveEventLoader map + StartNpcInteraction action test (dp=11 skill, dp=1 d1=11 item, dp=1 d1=4 heal)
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
			actSkill.dialogPtr = 11;
			actSkill.d1 = 11014;
			actSkill.d2 = 1;
			actSkill.d4 = 256;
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
			Assert(p1.HasSkill(11014), "Quest action dp=11 granted skill 11014");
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
			Assert(QuestEventEngine.OnDialogNext(p1), "T12 EventLock AC 20,7 ACK");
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
			Assert(QuestEventEngine.OnDialogNext(p1), "T17 EventLock AC 20,7 ACK");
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
			Assert(QuestEventEngine.OnDialogNext(p1), "T18 EventLock AC 20,7 ACK");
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
			Assert(QuestEventEngine.OnDialogNext(p1), "Menu-close AC 20,6 absorbed");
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
			Assert(QuestEventEngine.GetSupplementalStarReward(13021) == 1, "GetSupplementalStarReward(13021) == 1 (Boar Dream)");
			Assert(QuestEventEngine.GetSupplementalStarReward(50021) == 1, "GetSupplementalStarReward(50021) == 1");
			Assert(QuestEventEngine.GetSupplementalStarReward(13037) == 1, "GetSupplementalStarReward(13037) == 1 (Maya Dodgeball)");
			Assert(QuestEventEngine.GetSupplementalStarReward(14003) == 1, "GetSupplementalStarReward(14003) == 1 (Hawaii Dodgeball)");
			Assert(QuestEventEngine.GetSupplementalStarReward(13007) == 2, "GetSupplementalStarReward(13007) == 2");
			Assert(QuestEventEngine.GetSupplementalStarReward(13025) == 2, "GetSupplementalStarReward(13025) == 2");
			Assert(QuestEventEngine.GetSupplementalStarReward(12021) == 0, "GetSupplementalStarReward(12021) == 0 (non-Star quest)");

			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.SetQuestFlag(13032, 0);
			p1.SetQuestFlag(13033, 0);
			p1.CurMap = gm12002_test18;
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 12002, 4, npc12002_4), "Started Xiao Lan 12002 EV#5 for Star test");
			Assert(QuestEventEngine.OnDialogNext(p1), "Xiao Lan Star test EventLock AC 20,7 ACK");
			for (int d = 0; d < 4; d++) Assert(QuestEventEngine.OnDialogNext(p1), "Xiao Lan pre-menu dialog #" + (d + 1));
			Assert(QuestEventEngine.OnMenuChoice(p1, 30), "Selected fight robber (choice=30)");
			Assert(QuestEventEngine.OnDialogNext(p1), "Menu-close AC 20,6 absorbed");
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

	public static void T49_Quest_W0Eq2PetConditionsAndSafeSkipActions(Phase4Ctx c)
	{
		Player p1 = c.P1;
		Console.WriteLine("[Test 49] QuestEventEngine w0==2 Pet Conditions, Prop Guard (w1==3) & Safe Skip Actions");
		FieldInfo fiMaps = typeof(EveEventLoader).GetField("_maps", BindingFlags.NonPublic | BindingFlags.Static);
		Dictionary<ushort, EvMap> mapsDict = (Dictionary<ushort, EvMap>)fiMaps.GetValue(null);
		try
		{
			// 1. w0==2, w1==1 (Pet NpcID ownership + explicit op + w2==0 count/default)
			EvSub cHasLoka = new EvSub { words = new ushort[6] { 2, 1, 14162, 0, 0, 256 } };
			EvSub cHasLokaEq0 = new EvSub { words = new ushort[6] { 2, 1, 14162, (ushort)((0 << 8) | 5), 0, 256 } };
			EvSub cPetCountGe1 = new EvSub { words = new ushort[6] { 2, 1, 0, (ushort)((1 << 8) | 4), 0, 256 } };
			EvSub cW2ZeroOp0 = new EvSub { words = new ushort[6] { 2, 1, 0, 0, 0, 256 } };
			Assert(!QuestEventEngine.EvaluateCondition(p1, cHasLoka), "[2,1,14162,0] false without Loka");
			Assert(QuestEventEngine.EvaluateCondition(p1, cHasLokaEq0), "[2,1,14162,op=5/t=0] true without Loka");
			Assert(!QuestEventEngine.EvaluateCondition(p1, cPetCountGe1), "[2,1,0,op=4/t=1] false when PetCount==0");
			Assert(QuestEventEngine.EvaluateCondition(p1, cW2ZeroOp0), "[2,1,0,0] stays true safely");

			PetData loka = PetHelper.CreateByNpcId(14162);
			loka.Amity = 85;
			p1.AddPet(loka, false);
			p1.SetActivePet(loka.Slot, false);
			Assert(QuestEventEngine.EvaluateCondition(p1, cHasLoka), "[2,1,14162,0] true with Loka");
			Assert(!QuestEventEngine.EvaluateCondition(p1, cHasLokaEq0), "[2,1,14162,op=5/t=0] false with Loka");
			Assert(QuestEventEngine.EvaluateCondition(p1, cPetCountGe1), "[2,1,0,op=4/t=1] true when PetCount>=1");

			// 2. w0==2, w1==9 (Companion NOT currently in party: e.g. 11016 ev=3 [2,9,12178], 12052 ev=9 [2,9,14081])
			EvSub cComp12178 = new EvSub { words = new ushort[6] { 2, 9, 12178, 0, 0, 256 } };
			EvSub cComp12178Eq0 = new EvSub { words = new ushort[6] { 2, 9, 12178, (ushort)((0 << 8) | 5), 0, 256 } };
			Assert(QuestEventEngine.EvaluateCondition(p1, cComp12178), "[2,9,12178,0] true before adding pet 12178");
			Assert(!QuestEventEngine.EvaluateCondition(p1, cComp12178Eq0), "[2,9,12178,op=5/t=0] false before adding pet 12178");
			PetData robinson = new PetData { NpcID = 12178, Name = "Robinson", Level = 1, Amity = 60 };
			p1.AddPet(robinson, false);
			Assert(!QuestEventEngine.EvaluateCondition(p1, cComp12178), "[2,9,12178,0] false when pet 12178 is owned");
			Assert(QuestEventEngine.EvaluateCondition(p1, cComp12178Eq0), "[2,9,12178,op=5/t=0] true when pet 12178 is owned");

			// 3. w0==2, w1==6 (Active pet NpcID: [2,6,0,20998,55] -> active != 14162, [2,6,0,20997,55] -> active == 14162) & w0==2, w1==7 (Companion Amity)
			EvSub cActiveNeqLoka = new EvSub { words = new ushort[6] { 2, 6, 0, 20998, 55, 256 } }; // (82<<8)|6, (55<<8)|82 = 14162
			EvSub cActiveEqLoka = new EvSub { words = new ushort[6] { 2, 6, 0, 20997, 55, 256 } };  // (82<<8)|5, (55<<8)|82 = 14162
			EvSub cLokaAmityGe80 = new EvSub { words = new ushort[6] { 2, 7, 14162, (ushort)((80 << 8) | 4), 0, 256 } };
			Assert(!QuestEventEngine.EvaluateCondition(p1, cActiveNeqLoka), "[2,6,0,20998,55] false when active pet is Loka (14162)");
			Assert(QuestEventEngine.EvaluateCondition(p1, cActiveEqLoka), "[2,6,0,20997,55] true when active pet is Loka (14162)");
			p1.SetActivePet(robinson.Slot, false);
			robinson.Amity = 1;
			Assert(QuestEventEngine.EvaluateCondition(p1, cActiveNeqLoka), "[2,6,0,20998,55] true when active pet is Robinson (12178 != 14162)");
			Assert(!QuestEventEngine.EvaluateCondition(p1, cActiveEqLoka), "[2,6,0,20997,55] false when active pet is Robinson (12178 != 14162)");
			Assert(QuestEventEngine.EvaluateCondition(p1, cLokaAmityGe80), "[2,7,14162,op=4/t=80] checks specific resting pet Loka Amity=85 >= 80");

			// 4. w0==2, w1==2 & w1==5 (Absence, active status, free slots)
			EvSub cNoLoka = new EvSub { words = new ushort[6] { 2, 2, 14162, 0, 0, 256 } };
			EvSub cActiveEq1 = new EvSub { words = new ushort[6] { 2, 2, 0, (ushort)((1 << 8) | 5), 0, 256 } };
			EvSub cFreeEq0 = new EvSub { words = new ushort[6] { 2, 5, 0, 5, 0, 256 } };
			EvSub cFreeLt1 = new EvSub { words = new ushort[6] { 2, 5, 0, 257, 0, 256 } };
			Assert(!QuestEventEngine.EvaluateCondition(p1, cNoLoka), "[2,2,14162,0] false when Loka owned");
			Assert(QuestEventEngine.EvaluateCondition(p1, cActiveEq1), "[2,2,0,op=5/t=1] true when active pet is set");
			Assert(!QuestEventEngine.EvaluateCondition(p1, cFreeEq0), "[2,5,0,5] false when FreePetSlots==2");
			Assert(!QuestEventEngine.EvaluateCondition(p1, cFreeLt1), "[2,5,0,257] false when FreePetSlots==2");
			p1.AddPet(new PetData { NpcID = 14001, Name = "P3", Level = 1 }, false);
			p1.AddPet(new PetData { NpcID = 14002, Name = "P4", Level = 1 }, false);
			Assert(QuestEventEngine.EvaluateCondition(p1, cFreeEq0), "[2,5,0,5] true when FreePetSlots==0");
			Assert(QuestEventEngine.EvaluateCondition(p1, cFreeLt1), "[2,5,0,257] true when FreePetSlots<1");

			// 5. Regression guard: (w0 < 1000 && w1 == 3) MUST still evaluate prop state for w0==1 and w0==2
			EvSub cProp2Intact = new EvSub { words = new ushort[6] { 2, 3, 0, 5, 0, 256 } };
			QuestEventEngine.SetPropState(p1, 65501, 2, 0);
			Assert(QuestEventEngine.EvaluateCondition(p1, cProp2Intact, 65501, true), "(w0=2,w1=3) prop state intact == 0");
			QuestEventEngine.SetPropState(p1, 65501, 2, 1);
			Assert(!QuestEventEngine.EvaluateCondition(p1, cProp2Intact, 65501, true), "(w0=2,w1=3) prop state broken != 0");

			// 6. Safe skip for high-frequency actions dp=1,d1=7 / dp=13 / dp=17 without hanging session
			EvMap synMap = new EvMap();
			EvEvent synEv = new EvEvent();
			synEv.clickID = 1;
			EvSub synSub = new EvSub();
			synSub.subIndex = 1;
			synSub.words = new ushort[6] { 0, 0, 0, 0, 0, (ushort)(1 << 8) };
			synSub.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 1, d1 = 7, d2 = 2, d3 = 1 });
			synSub.items.Add(new EvSubSub { subsubIndex = 2, dialogPtr = 13, d1 = 1, d2 = 3, d3 = 1, dw1 = 50331648u });
			synSub.items.Add(new EvSubSub { subsubIndex = 3, dialogPtr = 17, d1 = 1, d2 = 1, d4 = 256 });
			synSub.items.Add(new EvSubSub { subsubIndex = 4, dialogPtr = 5, d1 = 19999, d2 = 1, d4 = 256 });
			synEv.subs.Add(synSub);
			synMap.events[1] = synEv;
			EvNpc synNpc = new EvNpc { clickId = 1, npcId = 9998 };
			synNpc.ev.Add(1);
			mapsDict[65501] = synMap;

			p1.SetQuestFlag(19999, 0);
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 65501, 1, synNpc), "Started synthetic skip-action event");
			Assert(QuestEventEngine.GetDungeonVar(c.Cid1, 65501, 1) == 1, "dp=17 (d1=1,d2=1,d4=256) incremented var 1 to 1");
			Assert(p1.GetQuestFlag(19999) == 1, "Trailing dp=5 flag action executed after dp=1,d1=7 & dp=13 & dp=17");
			List<byte[]> skipOut = DrainOutgoingPackets(p1);
			Assert(skipOut.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }),
				"Skip-action branch finished cleanly with AC 20,8 unlock");
		}
		finally
		{
			mapsDict.Remove(65501);
			QuestEventEngine.ClearPlayerState(c.Cid1);
		}
	}

	public static void T50_Quest_OpenShopInnRestAndPendingFallback(Phase4Ctx c)
	{
		Player p1 = c.P1;
		Console.WriteLine("[Test 50] AC20.OpenShop d1=7 Inn Rest & Pending RE d1=13,21,23,24 Safe Unlock");
		FieldInfo fiMaps = typeof(EveEventLoader).GetField("_maps", BindingFlags.NonPublic | BindingFlags.Static);
		Dictionary<ushort, EvMap> mapsDict = (Dictionary<ushort, EvMap>)fiMaps.GetValue(null);
		try
		{
			// 1. d1=7 Inn rest restores player + all party pets (active & resting) and emits AC 8,1 + AC 8,2 + AC 20,8
			PetData pet1 = PetHelper.CreateByNpcId(14162);
			PetData pet2 = new PetData { NpcID = 12178, Name = "Pet2", Level = 10, Con = 10, Wis = 10 };
			p1.AddPet(pet1, false);
			p1.AddPet(pet2, false);
			p1.SetActivePet(pet1.Slot, false);
			p1.CurHP = 1;
			p1.CurSP = 1;
			pet1.CurHP = 1;
			pet1.CurSP = 1;
			pet2.CurHP = 1;
			pet2.CurSP = 1;

			EvMap synMap = new EvMap();
			ushort[] d1List = new ushort[] { 7, 13, 21, 23, 24 };
			for (int i = 0; i < d1List.Length; i++)
			{
				ushort evId = (ushort)(i + 1);
				EvEvent ev = new EvEvent { clickID = evId };
				EvSub sub = new EvSub { subIndex = 1, words = new ushort[6] { 0, 0, 0, 0, 0, (ushort)(1 << 8) } };
				sub.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 7, d1 = d1List[i] });
				ev.subs.Add(sub);
				synMap.events[evId] = ev;
			}
			mapsDict[65502] = synMap;

			EvNpc innNpc = new EvNpc { clickId = 1, npcId = 9997 };
			innNpc.ev.Add((byte)1);
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 65502, 1, innNpc), "Started OpenShop d1=7 Inn event");
			Assert(p1.CurHP == p1.FullHP && p1.CurSP == p1.FullSP, "OpenShop d1=7 restored player HP/SP to full");
			Assert(pet1.CurHP == pet1.FullHP && pet1.CurSP == pet1.FullSP, "OpenShop d1=7 restored active pet HP/SP to full");
			Assert(pet2.CurHP == pet2.FullHP && pet2.CurSP == pet2.FullSP, "OpenShop d1=7 restored resting pet HP/SP to full");
			List<byte[]> innPkts = DrainOutgoingPackets(p1);
			bool gotAc8_1 = innPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 8 && b[5] == 1; });
			bool gotAc8_2 = innPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 8 && b[5] == 2; });
			bool gotAc20_8 = innPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; });
			Assert(gotAc8_1 && gotAc8_2 && gotAc20_8, "OpenShop d1=7 emitted AC 8,1 + AC 8,2 + AC 20,8");

			// 2. Pending-RE d1 values (13, 21, 23, 24) must unlock safely with ONLY AC 20,8 (d1=5/6/9/10/25/27 are now wired)
			for (int i = 1; i < d1List.Length; i++)
			{
				ushort evId = (ushort)(i + 1);
				EvNpc npc = new EvNpc { clickId = evId, npcId = 9997 };
				npc.ev.Add((byte)evId);
				DrainOutgoingPackets(p1);
				Assert(QuestEventEngine.StartNpcInteraction(p1, 65502, evId, npc), "Started OpenShop d1=" + d1List[i]);
				List<byte[]> pkts = DrainOutgoingPackets(p1);
				bool has20_8 = pkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; });
				if (d1List[i] == 13)
				{
					Assert(has20_8 && pkts.Exists(delegate(byte[] b) { return b.Length >= 7 && b[4] == 80 && b[5] == 1; }),
						"OpenShop d1=13 emitted AC 80,1 + AC 20,8");
				}
				else if (d1List[i] == 21 || d1List[i] == 23)
				{
					Assert(has20_8 && pkts.Exists(delegate(byte[] b) { return b.Length >= 13 && b[4] == 80 && b[5] == 4; }),
						"OpenShop d1=" + d1List[i] + " emitted AC 80,4 + AC 20,8");
				}
				else if (d1List[i] == 24)
				{
					Assert(has20_8 && pkts.Exists(delegate(byte[] b) { return b.Length >= 7 && b[4] == 86 && b[5] == 3 && b[6] == 2; }),
						"OpenShop d1=24 emitted AC 86,3,2 + AC 20,8");
				}
				else
				{
					Assert(pkts.Count == 1 && has20_8,
						"OpenShop d1=" + d1List[i] + " emitted only safe AC 20,8 unlock");
				}
			}
		}
		finally
		{
			mapsDict.Remove(65502);
			QuestEventEngine.ClearPlayerState(c.Cid1);
		}
	}

	public static void T54_Quest_OpenShopExtendedWindows(Phase4Ctx c)
	{
		Player p1 = c.P1;
		Console.WriteLine("[Test 54] OpenShop Extended Windows (d1=1/2/4/7/5/6/9/10/27) + AC29 Bank & AC31 PetStorage Protocol");
		FieldInfo fiMaps = typeof(EveEventLoader).GetField("_maps", BindingFlags.NonPublic | BindingFlags.Static);
		Dictionary<ushort, EvMap> mapsDict = (Dictionary<ushort, EvMap>)fiMaps.GetValue(null);
		try
		{
			// 1. OpenShop d1=1 (buy), d1=2 (sell), d1=4 (item storage), d1=5 (pet storage), d1=6 (gold bank), d1=9 (warehouse item storage), d1=10 (job rebirth), d1=27 (pet rebirth), and pending d1=13 safe unlock
			EvMap synMap = new EvMap();
			ushort[] d1Cases = new ushort[] { 1, 2, 4, 5, 6, 9, 10, 27, 13 };
			for (int i = 0; i < d1Cases.Length; i++)
			{
				ushort evId = (ushort)(i + 1);
				EvEvent ev = new EvEvent { clickID = evId };
				EvSub sub = new EvSub { subIndex = 1, words = new ushort[6] { 0, 0, 0, 0, 0, (ushort)(1 << 8) } };
				sub.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 7, d1 = d1Cases[i] });
				ev.subs.Add(sub);
				synMap.events[evId] = ev;
			}
			mapsDict[65504] = synMap;

			// d1=1 -> AC 27,4
			EvNpc npcBuy = new EvNpc { clickId = 1, npcId = 9996 };
			npcBuy.ev.Add((byte)1);
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 65504, 1, npcBuy), "OpenShop d1=1 started");
			List<byte[]> buyPkts = DrainOutgoingPackets(p1);
			Assert(buyPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 27 && b[5] == 4; }),
				"OpenShop d1=1 emitted AC 27,4 (buy window)");

			// d1=2 -> AC 27,3
			EvNpc npcSell = new EvNpc { clickId = 2, npcId = 9996 };
			npcSell.ev.Add((byte)2);
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 65504, 2, npcSell), "OpenShop d1=2 started");
			List<byte[]> sellPkts = DrainOutgoingPackets(p1);
			Assert(sellPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 27 && b[5] == 3; }),
				"OpenShop d1=2 emitted AC 27,3 (sell window)");

			// d1=4 -> AC 30,8 + AC 30,1 + AC 29,6 + AC 20,8
			EvNpc npcStor = new EvNpc { clickId = 3, npcId = 9996 };
			npcStor.ev.Add((byte)3);
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 65504, 3, npcStor), "OpenShop d1=4 started");
			List<byte[]> storPkts = DrainOutgoingPackets(p1);
			Assert(storPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 29 && b[5] == 6; }),
				"OpenShop d1=4 emitted AC 29,6 (open item storage UI)");
			Assert(storPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }),
				"OpenShop d1=4 emitted AC 20,8 unlock");

			// d1=5  -> wired to AC31.SendPetStorageOpen (AC 31,7 + 31,12 + 20,8)
			// d1=6  -> wired to AC29.SendBankOpen (AC 29,4 + 29,5 + 20,8)
			// d1=9  -> wired to AC30.SendStorageOpen (AC 29,6 + 20,8)
			// d1=10 -> Player Reborn Job UI (AC 79,1 + 20,8)
			// d1=27 -> Pet Reborn UI (AC 44,2 + 20,8)
			// Pending d1=13 -> safe AC 20,8 unlock only
			for (int i = 3; i < d1Cases.Length; i++)
			{
				ushort evId = (ushort)(i + 1);
				ushort d1Val = d1Cases[i];
				EvNpc npc = new EvNpc { clickId = evId, npcId = 9996 };
				npc.ev.Add((byte)evId);
				DrainOutgoingPackets(p1);
				Assert(QuestEventEngine.StartNpcInteraction(p1, 65504, evId, npc), "OpenShop d1=" + d1Val + " started");
				List<byte[]> pkts = DrainOutgoingPackets(p1);
				if (d1Val == 5)
				{
					Assert(pkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 31 && b[5] == 7; })
						&& pkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 31 && b[5] == 12; })
						&& pkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }),
						"OpenShop d1=5 wired to AC31.SendPetStorageOpen (31,7 + 31,12 + 20,8)");
				}
				else if (d1Val == 6)
				{
					Assert(pkts.Exists(delegate(byte[] b) { return b.Length >= 10 && b[4] == 29 && b[5] == 4; })
						&& pkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 29 && b[5] == 5; })
						&& pkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }),
						"OpenShop d1=6 wired to AC29.SendBankOpen (29,4 + 29,5 + 20,8)");
				}
				else if (d1Val == 9)
				{
					Assert(pkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 29 && b[5] == 6; })
						&& pkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }),
						"OpenShop d1=9 wired to AC30.SendStorageOpen (29,6 + 20,8)");
				}
				else if (d1Val == 10)
				{
					Assert(pkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 79 && b[5] == 1; })
						&& pkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }),
						"OpenShop d1=10 emitted AC 79,1 + 20,8 (player job rebirth)");
				}
				else if (d1Val == 27)
				{
					Assert(pkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 44 && b[5] == 2; })
						&& pkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }),
						"OpenShop d1=27 emitted AC 44,2 + 20,8 (pet rebirth)");
				}
				else if (d1Val == 13)
				{
					Assert(pkts.Exists(delegate(byte[] b) { return b.Length >= 7 && b[4] == 80 && b[5] == 1; })
						&& pkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }),
						"OpenShop d1=13 emitted AC 80,1 + 20,8");
				}
				else
				{
					Assert(pkts.Count == 1 && pkts[0].Length >= 6 && pkts[0][4] == 20 && pkts[0][5] == 8,
						"OpenShop d1=" + d1Val + " stayed safely unlocked with only AC 20,8");
				}
			}

			// 2. AC29 (Gold Bank): verified S->C open (29,5 + 20,8) & safe C->S unlock (29,7 + 29,8)
			Wonderland_Private_Server.ActionCodes.AC29 ac29 = new Wonderland_Private_Server.ActionCodes.AC29();
			Assert(ac29.ID == 29, "AC29.ID == 29");
			DrainOutgoingPackets(p1);
			Wonderland_Private_Server.ActionCodes.AC29.SendBankOpen(p1);
			List<byte[]> bankOpen = DrainOutgoingPackets(p1);
			Assert(bankOpen.Count == 3
				&& bankOpen[0].Length >= 10 && bankOpen[0][4] == 29 && bankOpen[0][5] == 4
				&& bankOpen[1].Length >= 6 && bankOpen[1][4] == 29 && bankOpen[1][5] == 5
				&& bankOpen[2].Length >= 6 && bankOpen[2][4] == 20 && bankOpen[2][5] == 8,
				"AC29.SendBankOpen emitted verified 29,4 + 29,5 + 20,8");

			uint goldBefore = p1.Gold;
			byte[] raw29 = new byte[10];
			raw29[0] = 244; raw29[1] = 68; raw29[2] = 6; raw29[3] = 0;
			raw29[4] = 29; raw29[5] = 1; raw29[6] = 100; raw29[7] = 0; raw29[8] = 0; raw29[9] = 0;
			RecievePacket rp29 = new RecievePacket(raw29);
			rp29.Unpack8();
			ac29.ProcessPkt(p1, rp29);
			List<byte[]> bankUnlock = DrainOutgoingPackets(p1);
			Assert(p1.Gold == goldBefore, "AC29.ProcessPkt did not guess-mutate Gold while C->S body RE is pending");
			Assert(bankUnlock.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 29 && b[5] == 7; })
				&& bankUnlock.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 29 && b[5] == 8; }),
				"AC29.ProcessPkt emitted verified unlock 29,7 + 29,8");

			// 3. AC31 (Pet Storage): verified S->C open (31,7 + 31,12 + 20,8), ack wire formats, and safe C->S unlock (31,8 + 31,9 + 31,12)
			Wonderland_Private_Server.ActionCodes.AC31 ac31 = new Wonderland_Private_Server.ActionCodes.AC31();
			Assert(ac31.ID == 31, "AC31.ID == 31");
			DrainOutgoingPackets(p1);
			Wonderland_Private_Server.ActionCodes.AC31.SendPetStorageOpen(p1);
			List<byte[]> petOpen = DrainOutgoingPackets(p1);
			Assert(petOpen.Count == 3
				&& petOpen[0].Length >= 6 && petOpen[0][4] == 31 && petOpen[0][5] == 7
				&& petOpen[1].Length >= 6 && petOpen[1][4] == 31 && petOpen[1][5] == 12
				&& petOpen[2].Length >= 6 && petOpen[2][4] == 20 && petOpen[2][5] == 8,
				"AC31.SendPetStorageOpen emitted verified 31,7 + 31,12 + 20,8");

			DrainOutgoingPackets(p1);
			Wonderland_Private_Server.ActionCodes.AC31.SendPetDepositAck(p1, 2, 1);
			Wonderland_Private_Server.ActionCodes.AC31.SendPetClearSlot(p1, 2);
			Wonderland_Private_Server.ActionCodes.AC31.SendPetWithdrawAck(p1, 2, 1);
			Wonderland_Private_Server.ActionCodes.AC31.SendPetSwapAck(p1, 1, 2);
			List<byte[]> petAcks = DrainOutgoingPackets(p1);
			Assert(petAcks.Count == 4
				&& petAcks[0].Length >= 8 && petAcks[0][4] == 31 && petAcks[0][5] == 3 && petAcks[0][6] == 2 && petAcks[0][7] == 1
				&& petAcks[1].Length >= 7 && petAcks[1][4] == 31 && petAcks[1][5] == 4 && petAcks[1][6] == 2
				&& petAcks[2].Length >= 8 && petAcks[2][4] == 31 && petAcks[2][5] == 5 && petAcks[2][6] == 2 && petAcks[2][7] == 1
				&& petAcks[3].Length >= 8 && petAcks[3][4] == 31 && petAcks[3][5] == 15 && petAcks[3][6] == 1 && petAcks[3][7] == 2,
				"AC31 verified S->C 31,3/4/5/15 wire formats match client_re/ac_handlers/AC31.txt");

			byte[] raw31 = new byte[8];
			raw31[0] = 244; raw31[1] = 68; raw31[2] = 4; raw31[3] = 0;
			raw31[4] = 31; raw31[5] = 1; raw31[6] = 1; raw31[7] = 1;
			RecievePacket rp31 = new RecievePacket(raw31);
			rp31.Unpack8();
			ac31.ProcessPkt(p1, rp31);
			List<byte[]> petUnlock = DrainOutgoingPackets(p1);
			Assert(petUnlock.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 31 && b[5] == 8; })
				&& petUnlock.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 31 && b[5] == 9; })
				&& petUnlock.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 31 && b[5] == 12; }),
				"AC31.ProcessPkt emitted verified unlock 31,8 + 31,9 + 31,12");
		}
		finally
		{
			mapsDict.Remove(65504);
			QuestEventEngine.ClearPlayerState(c.Cid1);
		}
	}

	public static void T57_Quest_OpenShopBankAndPetStorageWiring(Phase4Ctx c)
	{
		Player p1 = c.P1;
		Console.WriteLine("[Test 57] AC20.OpenShop Confirmed Wiring (d1=5 Pet Storage, d1=6 Gold Bank, d1=9 Item Storage, d1=10/27 Rebirth) & Unconfirmed Guard (d1=13,21,24)");
		FieldInfo fiMaps = typeof(EveEventLoader).GetField("_maps", BindingFlags.NonPublic | BindingFlags.Static);
		Dictionary<ushort, EvMap> mapsDict = (Dictionary<ushort, EvMap>)fiMaps.GetValue(null);
		try
		{
			EvMap synMap = new EvMap();
			ushort[] wiredAndPending = new ushort[] { 5, 6, 9, 10, 27, 13, 21, 24 };
			for (int i = 0; i < wiredAndPending.Length; i++)
			{
				ushort evId = (ushort)(i + 1);
				EvEvent ev = new EvEvent { clickID = evId };
				EvSub sub = new EvSub { subIndex = 1, words = new ushort[6] { 0, 0, 0, 0, 0, (ushort)(1 << 8) } };
				sub.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 7, d1 = wiredAndPending[i] });
				ev.subs.Add(sub);
				synMap.events[evId] = ev;
			}
			mapsDict[65505] = synMap;

			uint goldBefore = p1.Gold;

			// 1. d1=5 (Pet Storage, e.g. 12062 ev=3 / 11072 ev=7 / 12000 ev=30 sub=4) -> AC31.SendPetStorageOpen(p)
			EvNpc npcPetStor = new EvNpc { clickId = 1, npcId = 9995 };
			npcPetStor.ev.Add((byte)1);
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 65505, 1, npcPetStor), "OpenShop d1=5 interaction started");
			List<byte[]> petStorPkts = DrainOutgoingPackets(p1);
			Assert(petStorPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 31 && b[5] == 7; }),
				"OpenShop d1=5 emitted AC 31,7 (open pet storage)");
			Assert(petStorPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 31 && b[5] == 12; }),
				"OpenShop d1=5 emitted AC 31,12 (pet storage refresh/unlock)");
			Assert(petStorPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }),
				"OpenShop d1=5 emitted AC 20,8 unlock");
			Assert(!petStorPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 29 && (b[5] == 5 || b[5] == 6); }),
				"OpenShop d1=5 did not emit AC 29 bank/item-storage packets");
			Assert(p1.Gold == goldBefore, "OpenShop d1=5 did not mutate p1.Gold");

			// 2. d1=6 (Gold Bank, e.g. 12062 ev=4 sub=3 / 11072 ev=3 sub=3) -> AC29.SendBankOpen(p)
			EvNpc npcBank = new EvNpc { clickId = 2, npcId = 9995 };
			npcBank.ev.Add((byte)2);
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 65505, 2, npcBank), "OpenShop d1=6 interaction started");
			List<byte[]> bankPkts = DrainOutgoingPackets(p1);
			Assert(bankPkts.Exists(delegate(byte[] b) { return b.Length >= 10 && b[4] == 29 && b[5] == 4; }),
				"OpenShop d1=6 emitted AC 29,4 (bank balance sync)");
			Assert(bankPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 29 && b[5] == 5; }),
				"OpenShop d1=6 emitted AC 29,5 (open gold bank)");
			Assert(bankPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }),
				"OpenShop d1=6 emitted AC 20,8 unlock");
			Assert(!bankPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 31 && b[5] == 7; }),
				"OpenShop d1=6 did not emit AC 31,7 pet storage packet");
			Assert(p1.Gold == goldBefore, "OpenShop d1=6 did not mutate p1.Gold");

			// 3. d1=9 (Warehouse Keeper npc=14181, e.g. 12000 ev=55 / 12062 ev=5) -> AC30.SendStorageOpen(p)
			EvNpc npcWarehouse = new EvNpc { clickId = 3, npcId = 9995 };
			npcWarehouse.ev.Add((byte)3);
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 65505, 3, npcWarehouse), "OpenShop d1=9 interaction started");
			List<byte[]> warehousePkts = DrainOutgoingPackets(p1);
			Assert(warehousePkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 29 && b[5] == 6; }),
				"OpenShop d1=9 emitted AC 29,6 (open item storage)");
			Assert(warehousePkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }),
				"OpenShop d1=9 emitted AC 20,8 unlock");
			Assert(!warehousePkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 29 && b[5] == 5; }),
				"OpenShop d1=9 did not mis-open gold bank (AC 29,5)");
			Assert(!warehousePkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 31 && b[5] == 7; }),
				"OpenShop d1=9 did not emit AC 31,7 pet storage packet");
			Assert(p1.Gold == goldBefore, "OpenShop d1=9 did not mutate p1.Gold");

			// 4. d1=10 (Player Reborn Job UI, 12625 ev=3/4) -> AC 79,1 + 20,8
			EvNpc npcJobReborn = new EvNpc { clickId = 4, npcId = 9995 };
			npcJobReborn.ev.Add((byte)4);
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 65505, 4, npcJobReborn), "OpenShop d1=10 interaction started");
			List<byte[]> jobRebornPkts = DrainOutgoingPackets(p1);
			Assert(jobRebornPkts.Count == 2
				&& jobRebornPkts[0].Length == 6 && jobRebornPkts[0][4] == 79 && jobRebornPkts[0][5] == 1
				&& jobRebornPkts[1].Length == 6 && jobRebornPkts[1][4] == 20 && jobRebornPkts[1][5] == 8,
				"OpenShop d1=10 emitted AC 79,1 + 20,8 (player job rebirth)");

			// 5. d1=27 (Pet Reborn UI, 12766 ev=1) -> AC 44,2 + 20,8
			EvNpc npcPetReborn = new EvNpc { clickId = 5, npcId = 9995 };
			npcPetReborn.ev.Add((byte)5);
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 65505, 5, npcPetReborn), "OpenShop d1=27 interaction started");
			List<byte[]> petRebornPkts = DrainOutgoingPackets(p1);
			Assert(petRebornPkts.Count == 2
				&& petRebornPkts[0].Length == 6 && petRebornPkts[0][4] == 44 && petRebornPkts[0][5] == 2
				&& petRebornPkts[1].Length == 6 && petRebornPkts[1][4] == 20 && petRebornPkts[1][5] == 8,
				"OpenShop d1=27 emitted AC 44,2 + 20,8 (pet rebirth)");

			// 6. Unconfirmed d1=13, 21, 24 must stay safe AC 20,8 only (d1=25 is now wired and tested by T126)
			for (int i = 5; i < wiredAndPending.Length; i++)
			{
				ushort evId = (ushort)(i + 1);
				ushort d1Val = wiredAndPending[i];
				EvNpc npcPending = new EvNpc { clickId = evId, npcId = 9995 };
				npcPending.ev.Add((byte)evId);
				DrainOutgoingPackets(p1);
				Assert(QuestEventEngine.StartNpcInteraction(p1, 65505, evId, npcPending), "OpenShop d1=" + d1Val + " started");
				List<byte[]> pendingPkts = DrainOutgoingPackets(p1);
				bool hasUnlock = pendingPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; });
				if (d1Val == 13)
				{
					Assert(hasUnlock && pendingPkts.Exists(delegate(byte[] b) { return b.Length >= 7 && b[4] == 80 && b[5] == 1; }),
						"OpenShop d1=13 emitted AC 80,1 + AC 20,8");
				}
				else if (d1Val == 21 || d1Val == 23)
				{
					Assert(hasUnlock && pendingPkts.Exists(delegate(byte[] b) { return b.Length >= 13 && b[4] == 80 && b[5] == 4; }),
						"OpenShop d1=" + d1Val + " emitted AC 80,4 + AC 20,8");
				}
				else if (d1Val == 24)
				{
					Assert(hasUnlock && pendingPkts.Exists(delegate(byte[] b) { return b.Length >= 7 && b[4] == 86 && b[5] == 3 && b[6] == 2; }),
						"OpenShop d1=24 emitted AC 86,3,2 + AC 20,8");
				}
				else
				{
					Assert(pendingPkts.Count == 1 && hasUnlock,
						"OpenShop d1=" + d1Val + " emitted only safe AC 20,8 unlock");
				}
			}
		}
		finally
		{
			mapsDict.Remove(65505);
			QuestEventEngine.ClearPlayerState(c.Cid1);
		}
	}

	public static void T72_Quest_EventEngineAntiSoftlockAndConditionBounds(Phase4Ctx c)
	{
		Player p1 = c.P1;
		Player p2 = c.P2;
		uint cid1 = c.Cid1;
		uint cid2 = c.Cid2;
		Console.WriteLine("[Test 72] QuestEventEngine Anti-Softlock, In-Battle Guard, Condition Bounds, Safe Skip & ClearPlayerState");
		FieldInfo fiMaps = typeof(EveEventLoader).GetField("_maps", BindingFlags.NonPublic | BindingFlags.Static);
		Dictionary<ushort, EvMap> mapsDict = (Dictionary<ushort, EvMap>)fiMaps.GetValue(null);
		Func<List<byte[]>, bool> hasAc20_8 = delegate(List<byte[]> pkts)
		{
			return pkts != null && pkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; });
		};
		try
		{
			bool wDlg, wMenu;
			int actIdx;

			// 1. Invalid dialog / menu with no active session -> returns false and safely emits AC 20,8 unlock
			QuestEventEngine.ClearPlayerState(cid1);
			DrainOutgoingPackets(p1);
			Assert(!QuestEventEngine.OnDialogNext(p1), "OnDialogNext without session returns false");
			Assert(hasAc20_8(DrainOutgoingPackets(p1)), "OnDialogNext without session emitted safe AC 20,8 unlock");

			DrainOutgoingPackets(p1);
			Assert(!QuestEventEngine.OnMenuChoice(p1, 30), "OnMenuChoice without session returns false");
			Assert(hasAc20_8(DrainOutgoingPackets(p1)), "OnMenuChoice without session emitted safe AC 20,8 unlock");

			// Null/empty NPC or missing door -> returns false and safely emits AC 20,8 unlock
			DrainOutgoingPackets(p1);
			Assert(!QuestEventEngine.StartNpcInteraction(p1, 65506, 1, null), "StartNpcInteraction(null npc) returns false");
			Assert(hasAc20_8(DrainOutgoingPackets(p1)), "StartNpcInteraction(null npc) emitted safe AC 20,8 unlock");

			EvNpc emptyNpc = new EvNpc { clickId = 1, npcId = 9994 };
			DrainOutgoingPackets(p1);
			Assert(!QuestEventEngine.StartNpcInteraction(p1, 65506, 1, emptyNpc), "StartNpcInteraction(empty ev) returns false");
			Assert(hasAc20_8(DrainOutgoingPackets(p1)), "StartNpcInteraction(empty ev) emitted safe AC 20,8 unlock");

			DrainOutgoingPackets(p1);
			Assert(!QuestEventEngine.StartDoorInteraction(p1, 65506, 99), "StartDoorInteraction(missing map/door) returns false");
			Assert(hasAc20_8(DrainOutgoingPackets(p1)), "StartDoorInteraction(missing map/door) emitted safe AC 20,8 unlock");

			// Build synthetic map 65506 with:
			//   ev=1: menu branch (dp=1,d1=4,d2=1) + choice 30 dialog
			//   ev=2: high-freq skip actions (dp=11,12,13,15,16,17, dp=1 d1=6/7) + trailing dp=5 flag 19997=1
			//   ev=3: quest flag overflow test (dp=5, d1=19998, d2=1, d4=256 => +1)
			EvMap synMap = new EvMap();

			EvEvent evMenu = new EvEvent { clickID = 1, ubyte1 = 1 };
			EvSub subMenu = new EvSub { subIndex = 1, words = new ushort[6] { 0, 0, 0, 0, 0, (ushort)(1 << 8) } };
			subMenu.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 1, d1 = 4, d2 = 1 });
			evMenu.subs.Add(subMenu);
			EvSub subChoice30 = new EvSub { subIndex = 2, words = new ushort[6] { 1, 30, 0, 0, 0, (ushort)(1 << 8) } };
			subChoice30.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 5, d1 = 19996, d2 = 0, d3 = 1 });
			evMenu.subs.Add(subChoice30);
			synMap.events[1] = evMenu;

			EvEvent evSkip = new EvEvent { clickID = 2, ubyte1 = 1 };
			EvSub subSkip = new EvSub { subIndex = 1, words = new ushort[6] { 0, 0, 0, 0, 0, (ushort)(1 << 8) } };
			subSkip.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 11, d1 = 15993, d2 = 1, d4 = 256 });
			subSkip.items.Add(new EvSubSub { subsubIndex = 2, dialogPtr = 12, d1 = 1, d2 = 13 });
			subSkip.items.Add(new EvSubSub { subsubIndex = 3, dialogPtr = 13, d1 = 1, d2 = 3, d3 = 1, dw1 = 50331648u });
			subSkip.items.Add(new EvSubSub { subsubIndex = 4, dialogPtr = 14, d1 = 11008, d2 = 1, d4 = (ushort)(180 << 8) });
			subSkip.items.Add(new EvSubSub { subsubIndex = 5, dialogPtr = 15, d1 = 1, d2 = 2 });
			subSkip.items.Add(new EvSubSub { subsubIndex = 6, dialogPtr = 16, d1 = 1, d2 = 2 });
			subSkip.items.Add(new EvSubSub { subsubIndex = 7, dialogPtr = 17, d1 = 1, d2 = 1, d4 = 256 });
			subSkip.items.Add(new EvSubSub { subsubIndex = 8, dialogPtr = 18, d1 = 1, d2 = 1, d3 = 17001, d4 = (ushort)(5 << 8) });
			subSkip.items.Add(new EvSubSub { subsubIndex = 9, dialogPtr = 1, d1 = 6, d2 = 1, d3 = 4 });
			subSkip.items.Add(new EvSubSub { subsubIndex = 10, dialogPtr = 1, d1 = 7, d2 = 2, d3 = 1 });
			subSkip.items.Add(new EvSubSub { subsubIndex = 11, dialogPtr = 5, d1 = 19997, d2 = 1, d4 = 256 });
			evSkip.subs.Add(subSkip);
			synMap.events[2] = evSkip;

			EvEvent evOverflow = new EvEvent { clickID = 3, ubyte1 = 1 };
			EvSub subOverflow = new EvSub { subIndex = 1, words = new ushort[6] { 0, 0, 0, 0, 0, (ushort)(1 << 8) } };
			subOverflow.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 5, d1 = 19998, d2 = 1, d4 = 256 });
			evOverflow.subs.Add(subOverflow);
			synMap.events[3] = evOverflow;

			EvNpc menuNpc = new EvNpc { clickId = 1, npcId = 9994 };
			menuNpc.ev.Add((byte)1);
			synMap.doors[1] = menuNpc;

			EvNpc skipNpc = new EvNpc { clickId = 2, npcId = 9994 };
			skipNpc.ev.Add((byte)2);

			EvNpc overflowNpc = new EvNpc { clickId = 3, npcId = 9994 };
			overflowNpc.ev.Add((byte)3);

			mapsDict[65506] = synMap;

			// Invalid menu choice byte (99) while WaitingMenu -> safely clears session and sends AC 20,8
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 65506, 1, menuNpc), "Started synthetic menu interaction");
			Assert(QuestEventEngine.OnDialogNext(p1), "T72 menu #1 EventLock AC 20,7 ACK");
			Assert(QuestEventEngine.GetSessionState(cid1, out wDlg, out wMenu, out actIdx) && wMenu && !wDlg,
				"Session entered WaitingMenu state");
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.OnMenuChoice(p1, 99), "Invalid menu choice 99 handled safely");
			Assert(hasAc20_8(DrainOutgoingPackets(p1)), "Invalid menu choice 99 emitted AC 20,8 unlock");
			Assert(!QuestEventEngine.GetSessionState(cid1, out wDlg, out wMenu, out actIdx), "Session cleared after invalid menu choice");

			// Unexpected OnDialogNext while WaitingMenu -> safely clears session and sends AC 20,8
			Assert(QuestEventEngine.StartNpcInteraction(p1, 65506, 1, menuNpc), "Restarted menu interaction");
			Assert(QuestEventEngine.OnDialogNext(p1), "T72 menu #2 EventLock AC 20,7 ACK");
			DrainOutgoingPackets(p1);
			Assert(!QuestEventEngine.OnDialogNext(p1), "OnDialogNext while WaitingMenu returns false");
			Assert(hasAc20_8(DrainOutgoingPackets(p1)), "OnDialogNext while WaitingMenu emitted AC 20,8 unlock");
			Assert(!QuestEventEngine.GetSessionState(cid1, out wDlg, out wMenu, out actIdx), "Stuck WaitingMenu session cleared on invalid OnDialogNext");

			// 2. In-battle interaction guard: StartNpcInteraction & StartDoorInteraction must block and emit AC 20,8
			NpcInfo guardMob = new NpcInfo();
			guardMob.NpcID = 17001;
			guardMob.Name = "QuestGuardMob";
			guardMob.Level = 1;
			guardMob.HP = 500;
			guardMob.SP = 10;
			guardMob.STR = 1;
			guardMob.CON = 1;
			guardMob.AGI = 1;
			List<NpcInfo> mobList = new List<NpcInfo>();
			mobList.Add(guardMob);
			Assert(BattleManager.StartWildBattle(p1, mobList, 140), "Started wild battle for in-battle interaction guard");
			Assert(BattleManager.IsInBattle(cid1), "Player is in battle");

			DrainOutgoingPackets(p1);
			Assert(!QuestEventEngine.StartNpcInteraction(p1, 65506, 1, menuNpc), "StartNpcInteraction blocked during battle");
			Assert(hasAc20_8(DrainOutgoingPackets(p1)), "In-battle StartNpcInteraction emitted safe AC 20,8 unlock");
			Assert(!QuestEventEngine.GetSessionState(cid1, out wDlg, out wMenu, out actIdx), "No quest session created during battle");

			DrainOutgoingPackets(p1);
			Assert(!QuestEventEngine.StartDoorInteraction(p1, 65506, 1), "StartDoorInteraction blocked during battle");
			Assert(hasAc20_8(DrainOutgoingPackets(p1)), "In-battle StartDoorInteraction emitted safe AC 20,8 unlock");
			Assert(BattleManager.IsInBattle(cid1), "Battle state preserved after blocked quest interactions");
			BattleManager.ForceClear(cid1);

			// 3. EvaluateCondition short array, null & arithmetic overflow protection
			EvSub validCond = new EvSub { words = new ushort[6] { 0, 0, 0, 0, 0, 256 } };
			Assert(!QuestEventEngine.EvaluateCondition(null, validCond), "EvaluateCondition(null player) returns false safely");
			Assert(!QuestEventEngine.EvaluateCondition(p1, null), "EvaluateCondition(null cond) returns false safely");
			Assert(!QuestEventEngine.EvaluateCondition(p1, new EvSub { words = null }), "EvaluateCondition(null words) returns false safely");
			Assert(!QuestEventEngine.EvaluateCondition(p1, new EvSub { words = new ushort[0] }), "EvaluateCondition(len 0) returns false safely");
			Assert(!QuestEventEngine.EvaluateCondition(p1, new EvSub { words = new ushort[3] { 1, 2, 0 } }), "EvaluateCondition(len 3) returns false safely");
			Assert(!QuestEventEngine.EvaluateBranchConditions(null, new QuestEventEngine.EvBranch()), "EvaluateBranchConditions(null player) returns false safely");

			// Length-4 array hitting w0==1, w1==2 (level check that optionally inspects words[4]) must not throw
			EvSub shortLvlCond = new EvSub { words = new ushort[4] { 1, 2, 0, (ushort)((1 << 8) | 6) } };
			bool lvlOk = QuestEventEngine.EvaluateCondition(p1, shortLvlCond);
			Assert(lvlOk == (p1.Level >= 1), "EvaluateCondition(len 4, w0=1 w1=2) evaluated safely without IndexOutOfRangeException");

			// Quest flag arithmetic overflow protection (int.MaxValue + 1 clamps to int.MaxValue, never wraps to 0)
			p1.SetQuestFlag(19998, int.MaxValue);
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 65506, 3, overflowNpc), "Started overflow guard event");
			Assert(p1.GetQuestFlag(19998) == int.MaxValue, "dp=5 flag increment clamped at int.MaxValue without overflow");
			Assert(hasAc20_8(DrainOutgoingPackets(p1)), "Overflow guard event finished with AC 20,8 unlock");

			// 4. High-frequency unimplemented actions (dp=11/12/13/15/16/17, dp=1 d1=6/7) skip safely without softlock
			p1.SetQuestFlag(19997, 0);
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 65506, 2, skipNpc), "Started dp=11/12/13/15/16/17 & dp=1 d1=6/7 skip event");
			Assert(p1.GetQuestFlag(19997) == 1, "Trailing dp=5 flag executed after skipping dp=11/12/13/15/16/17 & dp=1 d1=6/7");
			Assert(hasAc20_8(DrainOutgoingPackets(p1)), "Skip-action branch finished cleanly with AC 20,8 unlock");
			Assert(!QuestEventEngine.GetSessionState(cid1, out wDlg, out wMenu, out actIdx), "No lingering session after skip-action branch");

			// 5. Pitfall #4 regression guard: w0==1 and w0==2 with w1==3 MUST evaluate breakable prop states
			EvSub prop1Intact = new EvSub { words = new ushort[6] { 1, 3, 0, 5, 0, 256 } };
			EvSub prop2Intact = new EvSub { words = new ushort[6] { 2, 3, 0, 5, 0, 256 } };
			QuestEventEngine.SetPropState(p1, 65506, 1, 0);
			QuestEventEngine.SetPropState(p1, 65506, 2, 0);
			Assert(QuestEventEngine.EvaluateCondition(p1, prop1Intact, 65506, true), "Pitfall #4: (w0=1, w1=3) intact prop == 0");
			Assert(QuestEventEngine.EvaluateCondition(p1, prop2Intact, 65506, true), "Pitfall #4: (w0=2, w1=3) intact prop == 0");
			QuestEventEngine.SetPropState(p1, 65506, 1, 1);
			QuestEventEngine.SetPropState(p1, 65506, 2, 1);
			Assert(!QuestEventEngine.EvaluateCondition(p1, prop1Intact, 65506, true), "Pitfall #4: (w0=1, w1=3) broken prop != 0");
			Assert(!QuestEventEngine.EvaluateCondition(p1, prop2Intact, 65506, true), "Pitfall #4: (w0=2, w1=3) broken prop != 0");

			// 6. ClearPlayerState(cid1) releases all sessions and temp dictionaries for cid1 without affecting cid2
			Assert(QuestEventEngine.StartNpcInteraction(p1, 65506, 1, menuNpc), "Created active menu session for ClearPlayerState test");
			QuestEventEngine.SetPropState(p1, 65506, 1, 1);
			QuestEventEngine.SetPropState(p1, 65506, 2, 1);
			QuestEventEngine.SetPropState(p2, 65506, 1, 1);
			Wonderland_Private_Server.ActionCodes.AC32._lastDialog[cid1] = DateTime.Now;

			QuestEventEngine.ClearPlayerState(cid1);

			Assert(!QuestEventEngine.GetSessionState(cid1, out wDlg, out wMenu, out actIdx), "ClearPlayerState removed cid1 session");
			FieldInfo fiProps = typeof(QuestEventEngine).GetField("_propStates", BindingFlags.NonPublic | BindingFlags.Static);
			global::System.Collections.Concurrent.ConcurrentDictionary<string, byte> propDict =
				(global::System.Collections.Concurrent.ConcurrentDictionary<string, byte>)fiProps.GetValue(null);
			string cid1Prefix = cid1 + ":";
			bool cid1HasProps = false;
			foreach (string k in propDict.Keys)
			{
				if (k != null && k.StartsWith(cid1Prefix, StringComparison.Ordinal))
				{
					cid1HasProps = true;
					break;
				}
			}
			Assert(!cid1HasProps, "ClearPlayerState removed all _propStates entries for cid1");
			Assert(propDict.ContainsKey(cid2 + ":65506:1"), "ClearPlayerState(cid1) preserved cid2 prop state");

			FieldInfo fiShopGrp = typeof(Wonderland_Private_Server.ActionCodes.AC20).GetField("_lastShopGroupId", BindingFlags.NonPublic | BindingFlags.Static);
			global::System.Collections.Concurrent.ConcurrentDictionary<uint, ushort> shopGrpDict =
				(global::System.Collections.Concurrent.ConcurrentDictionary<uint, ushort>)fiShopGrp.GetValue(null);
			Assert(!shopGrpDict.ContainsKey(cid1), "ClearPlayerState cleared AC20._lastShopGroupId for cid1");
			Assert(!Wonderland_Private_Server.ActionCodes.AC32._lastDialog.ContainsKey(cid1), "ClearPlayerState cleared AC32._lastDialog for cid1");
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			mapsDict.Remove(65506);
			QuestEventEngine.ClearPlayerState(cid1);
			QuestEventEngine.ClearPlayerState(cid2);
		}
	}

	public static void T77_Quest_AC20AC32AC35AC65PacketBoundsSafety(Phase4Ctx c)
	{
		Player p1 = c.P1;
		Player p2 = c.P2;
		Console.WriteLine("[Test 77] AC20/AC32/AC35/AC65 Null, Null-Buffer & Truncated Packet Bounds Safety + AC32.Recv2 Excludes Self");
		Func<List<byte[]>, bool> hasAc20_8 = delegate(List<byte[]> pkts)
		{
			return pkts != null && pkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; });
		};
		Func<List<byte[]>, byte, bool> hasAc35Fail = delegate(List<byte[]> pkts, byte slot)
		{
			return pkts != null && pkts.Exists(delegate(byte[] b) { return b.Length >= 8 && b[4] == 35 && b[5] == 2 && b[6] == 3 && b[7] == slot; });
		};
		Func<byte[], RecievePacket> makePktAfterAc = delegate(byte[] raw)
		{
			RecievePacket rp = new RecievePacket(raw);
			rp.Unpack8();
			return rp;
		};

		// 1. AC20 null / null-buffer / truncated subcode / truncated Recv1, Recv8, Recv9 / unknown sub -> safe AC 20,8 unlock
		Wonderland_Private_Server.ActionCodes.AC20 ac20 = new Wonderland_Private_Server.ActionCodes.AC20();
		ac20.ProcessPkt(null, null);
		ac20.ProcessPkt(null, new RecievePacket((byte[])null));

		DrainOutgoingPackets(p1);
		ac20.ProcessPkt(p1, null);
		Assert(hasAc20_8(DrainOutgoingPackets(p1)), "AC20(p1, null) emitted safe AC 20,8 unlock");

		DrainOutgoingPackets(p1);
		ac20.ProcessPkt(p1, new RecievePacket((byte[])null));
		Assert(hasAc20_8(DrainOutgoingPackets(p1)), "AC20(p1, null Buffer) emitted safe AC 20,8 unlock");

		DrainOutgoingPackets(p1);
		ac20.ProcessPkt(p1, makePktAfterAc(new byte[] { 244, 68, 1, 0, 20 }));
		Assert(hasAc20_8(DrainOutgoingPackets(p1)), "AC20 missing subcode emitted safe AC 20,8 unlock");

		DrainOutgoingPackets(p1);
		ac20.ProcessPkt(p1, makePktAfterAc(new byte[] { 244, 68, 2, 0, 20, 1 }));
		Assert(hasAc20_8(DrainOutgoingPackets(p1)), "AC20,1 truncated (0B clickId) emitted safe AC 20,8 unlock");

		DrainOutgoingPackets(p1);
		ac20.ProcessPkt(p1, makePktAfterAc(new byte[] { 244, 68, 3, 0, 20, 1, 5 }));
		Assert(hasAc20_8(DrainOutgoingPackets(p1)), "AC20,1 truncated (1B clickId) emitted safe AC 20,8 unlock");

		DrainOutgoingPackets(p1);
		ac20.ProcessPkt(p1, makePktAfterAc(new byte[] { 244, 68, 2, 0, 20, 8 }));
		Assert(hasAc20_8(DrainOutgoingPackets(p1)), "AC20,8 truncated (0B doorId) emitted safe AC 20,8 unlock");

		DrainOutgoingPackets(p1);
		ac20.ProcessPkt(p1, makePktAfterAc(new byte[] { 244, 68, 3, 0, 20, 8, 2 }));
		Assert(hasAc20_8(DrainOutgoingPackets(p1)), "AC20,8 truncated (1B doorId) emitted safe AC 20,8 unlock");

		DrainOutgoingPackets(p1);
		ac20.ProcessPkt(p1, makePktAfterAc(new byte[] { 244, 68, 2, 0, 20, 9 }));
		Assert(hasAc20_8(DrainOutgoingPackets(p1)), "AC20,9 truncated (0B choice) emitted safe AC 20,8 unlock");

		DrainOutgoingPackets(p1);
		ac20.ProcessPkt(p1, makePktAfterAc(new byte[] { 244, 68, 2, 0, 20, 99 }));
		Assert(hasAc20_8(DrainOutgoingPackets(p1)), "AC20 unknown sub 99 emitted safe AC 20,8 unlock");

		// 2. AC32 null / null-buffer / truncated subcode / truncated Recv2 + Pitfall #9 (Recv2 excludes self)
		Wonderland_Private_Server.ActionCodes.AC32 ac32 = new Wonderland_Private_Server.ActionCodes.AC32();
		ac32.ProcessPkt(null, null);
		ac32.ProcessPkt(p1, null);
		ac32.ProcessPkt(p1, new RecievePacket((byte[])null));
		ac32.ProcessPkt(p1, makePktAfterAc(new byte[] { 244, 68, 1, 0, 32 }));

		GenericMap gm32 = new GenericMap(12000);
		gm32.Warp_In(TeleportType.Login, p1, new Game.Maps.WarpData { DstMap = 12000, DstX_Axis = 500, DstY_Axis = 500 }, 0);
		gm32.Warp_In(TeleportType.Login, p2, new Game.Maps.WarpData { DstMap = 12000, DstX_Axis = 520, DstY_Axis = 500 }, 0);
		p1.Emote = 7;
		DrainOutgoingPackets(p1);
		DrainOutgoingPackets(p2);

		ac32.ProcessPkt(p1, makePktAfterAc(new byte[] { 244, 68, 2, 0, 32, 2 }));
		Assert(p1.Emote == 7, "AC32,2 truncated packet did not overwrite p1.Emote");
		Assert(!DrainOutgoingPackets(p2).Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 32 && b[5] == 2; }),
			"AC32,2 truncated packet did not broadcast to p2");

		DrainOutgoingPackets(p1);
		DrainOutgoingPackets(p2);
		ac32.ProcessPkt(p1, makePktAfterAc(new byte[] { 244, 68, 3, 0, 32, 2, 15 }));
		Assert(p1.Emote == 15, "AC32,2 valid packet updated p1.Emote to 15");
		List<byte[]> p1Ac32Pkts = DrainOutgoingPackets(p1);
		List<byte[]> p2Ac32Pkts = DrainOutgoingPackets(p2);
		Assert(!p1Ac32Pkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 32 && b[5] == 2; }),
			"Pitfall #9: AC32.Recv2 strictly excluded sender p1 from broadcast");
		Assert(p2Ac32Pkts.Exists(delegate(byte[] b) { return b.Length >= 11 && b[4] == 32 && b[5] == 2 && BitConverter.ToUInt32(b, 6) == p1.CharID && b[10] == 15; }),
			"Pitfall #9: AC32.Recv2 broadcast emote=15 to other player p2");
		gm32.RemovePlayer(p1);
		gm32.RemovePlayer(p2);

		// 3. AC35 null / null-buffer / truncated sub & Recv2 / out-of-range slot / truncated string / unknown sub
		Network.ActionCodes.AC35 ac35 = new Network.ActionCodes.AC35();
		ac35.ProcessPkt(null, null);
		ac35.ProcessPkt(null, new RecievePacket((byte[])null));

		DrainOutgoingPackets(p1);
		ac35.ProcessPkt(p1, null);
		Assert(hasAc20_8(DrainOutgoingPackets(p1)), "AC35(p1, null) emitted safe AC 20,8 unlock");

		DrainOutgoingPackets(p1);
		ac35.ProcessPkt(p1, new RecievePacket((byte[])null));
		Assert(hasAc20_8(DrainOutgoingPackets(p1)), "AC35(p1, null Buffer) emitted safe AC 20,8 unlock");

		DrainOutgoingPackets(p1);
		ac35.ProcessPkt(p1, makePktAfterAc(new byte[] { 244, 68, 1, 0, 35 }));
		Assert(hasAc20_8(DrainOutgoingPackets(p1)), "AC35 missing subcode emitted safe AC 20,8 unlock");

		DrainOutgoingPackets(p1);
		ac35.ProcessPkt(p1, makePktAfterAc(new byte[] { 244, 68, 2, 0, 35, 2 }));
		List<byte[]> ac35TruncSlot = DrainOutgoingPackets(p1);
		Assert(hasAc35Fail(ac35TruncSlot, 0) && hasAc20_8(ac35TruncSlot), "AC35,2 missing slot emitted fail frame and AC 20,8 unlock");

		DrainOutgoingPackets(p1);
		ac35.ProcessPkt(p1, makePktAfterAc(new byte[] { 244, 68, 5, 0, 35, 2, 9, 0, 0 }));
		List<byte[]> ac35BadSlot = DrainOutgoingPackets(p1);
		Assert(hasAc35Fail(ac35BadSlot, 9) && hasAc20_8(ac35BadSlot), "AC35,2 out-of-range slot 9 rejected safely");

		DrainOutgoingPackets(p1);
		ac35.ProcessPkt(p1, makePktAfterAc(new byte[] { 244, 68, 5, 0, 35, 2, 1, 10, 65 }));
		List<byte[]> ac35TruncStr = DrainOutgoingPackets(p1);
		Assert(hasAc35Fail(ac35TruncStr, 1) && hasAc20_8(ac35TruncStr), "AC35,2 truncated length-prefixed string rejected safely");

		DrainOutgoingPackets(p1);
		ac35.ProcessPkt(p1, makePktAfterAc(new byte[] { 244, 68, 2, 0, 35, 99 }));
		Assert(hasAc20_8(DrainOutgoingPackets(p1)), "AC35 unknown sub 99 emitted safe AC 20,8 unlock");

		// 4. AC65 null / null-buffer / truncated sub & sub 1 / invalid ownerId=0 / unknown sub
		Wonderland_Private_Server.ActionCodes.AC65 ac65 = new Wonderland_Private_Server.ActionCodes.AC65();
		ac65.ProcessPkt(null, null);
		ac65.ProcessPkt(null, new RecievePacket((byte[])null));

		DrainOutgoingPackets(p1);
		ac65.ProcessPkt(p1, null);
		Assert(hasAc20_8(DrainOutgoingPackets(p1)), "AC65(p1, null) emitted safe AC 20,8 unlock");

		DrainOutgoingPackets(p1);
		ac65.ProcessPkt(p1, new RecievePacket((byte[])null));
		Assert(hasAc20_8(DrainOutgoingPackets(p1)), "AC65(p1, null Buffer) emitted safe AC 20,8 unlock");

		DrainOutgoingPackets(p1);
		ac65.ProcessPkt(p1, makePktAfterAc(new byte[] { 244, 68, 1, 0, 65 }));
		Assert(hasAc20_8(DrainOutgoingPackets(p1)), "AC65 missing subcode emitted safe AC 20,8 unlock");

		DrainOutgoingPackets(p1);
		ac65.ProcessPkt(p1, makePktAfterAc(new byte[] { 244, 68, 4, 0, 65, 1, 1, 0 }));
		Assert(hasAc20_8(DrainOutgoingPackets(p1)), "AC65,1 truncated (2B ownerId) emitted safe AC 20,8 unlock");

		DrainOutgoingPackets(p1);
		ac65.ProcessPkt(p1, makePktAfterAc(new byte[] { 244, 68, 6, 0, 65, 1, 0, 0, 0, 0 }));
		Assert(hasAc20_8(DrainOutgoingPackets(p1)), "AC65,1 invalid ownerId=0 emitted safe AC 20,8 unlock");

		DrainOutgoingPackets(p1);
		ac65.ProcessPkt(p1, makePktAfterAc(new byte[] { 244, 68, 2, 0, 65, 99 }));
		Assert(hasAc20_8(DrainOutgoingPackets(p1)), "AC65 unknown sub 99 emitted safe AC 20,8 unlock");
	}


	public static void T80_Quest_MissionHelperAndPacketsBoundsSafety(Phase4Ctx c)
	{
		Player p1 = c.P1;
		Console.WriteLine("[Test 80] MissionHelper & MissionPackets Null, Empty, Bounds, Wire Format & Idempotency");

		// 1. MissionPackets invalid ID / delta / bitIndex bounds guards
		Assert(MissionPackets.ProgressAdd(0, 1) == null, "ProgressAdd(0, 1) returns null for invalid flagId=0");
		Assert(MissionPackets.ProgressAdd(13044, 0) == null, "ProgressAdd(13044, 0) returns null for zero delta");
		Assert(MissionPackets.ProgressSub(0, 1) == null, "ProgressSub(0, 1) returns null for invalid flagId=0");
		Assert(MissionPackets.ProgressSub(13044, 0) == null, "ProgressSub(13044, 0) returns null for zero delta");
		Assert(MissionPackets.Clear(0) == null, "Clear(0) returns null for invalid flagId=0");
		Assert(MissionPackets.SetBit(0, 1) == null, "SetBit(0, 1) returns null for invalid bitIndex=0");
		Assert(MissionPackets.SetBit(2041, 1) == null, "SetBit(2041, 1) returns null for out-of-range bitIndex > 2040");
		Assert(MissionPackets.SetBit(ushort.MaxValue, 1) == null, "SetBit(ushort.MaxValue, 1) returns null");

		// TryGetBitPosition boundary checks
		int bIdx;
		byte bMask;
		Assert(!MissionPackets.TryGetBitPosition(0, out bIdx, out bMask), "TryGetBitPosition(0) is false");
		Assert(MissionPackets.TryGetBitPosition(1, out bIdx, out bMask) && bIdx == 1 && bMask == 0x01, "TryGetBitPosition(1) -> (1, 0x01)");
		Assert(MissionPackets.TryGetBitPosition(32, out bIdx, out bMask) && bIdx == 4 && bMask == 0x80, "TryGetBitPosition(32) -> (4, 0x80)");
		Assert(MissionPackets.TryGetBitPosition(59, out bIdx, out bMask) && bIdx == 8 && bMask == 0x04, "TryGetBitPosition(59) -> (8, 0x04)");
		Assert(MissionPackets.TryGetBitPosition(2040, out bIdx, out bMask) && bIdx == 255 && bMask == 0x80, "TryGetBitPosition(2040) -> (255, 0x80)");
		Assert(!MissionPackets.TryGetBitPosition(2041, out bIdx, out bMask), "TryGetBitPosition(2041) is false");

		// 2. MissionPackets exact framing, endianness & bitVal normalization
		byte[] bAdd = MissionPackets.ProgressAdd(13044, 2).Buffer;
		Assert(bAdd.Length == 9 && bAdd[0] == 0xF4 && bAdd[1] == 0x44 && BitConverter.ToUInt16(bAdd, 2) == 5
			&& bAdd[4] == 24 && bAdd[5] == 1 && BitConverter.ToUInt16(bAdd, 6) == 13044 && bAdd[8] == 2,
			"ProgressAdd(13044, 2) exact LE wire format");

		byte[] bSub = MissionPackets.ProgressSub(13044, 3).Buffer;
		Assert(bSub.Length == 9 && bSub[0] == 0xF4 && bSub[1] == 0x44 && BitConverter.ToUInt16(bSub, 2) == 5
			&& bSub[4] == 24 && bSub[5] == 2 && BitConverter.ToUInt16(bSub, 6) == 13044 && bSub[8] == 3,
			"ProgressSub(13044, 3) exact LE wire format");

		byte[] bClr = MissionPackets.Clear(13044).Buffer;
		Assert(bClr.Length == 8 && bClr[0] == 0xF4 && bClr[1] == 0x44 && BitConverter.ToUInt16(bClr, 2) == 4
			&& bClr[4] == 24 && bClr[5] == 4 && BitConverter.ToUInt16(bClr, 6) == 13044,
			"Clear(13044) exact LE wire format");

		byte[] bBitMax = MissionPackets.SetBit(2040, 7).Buffer;
		Assert(bBitMax.Length == 9 && BitConverter.ToUInt16(bBitMax, 2) == 5
			&& bBitMax[4] == 24 && bBitMax[5] == 5 && BitConverter.ToUInt16(bBitMax, 6) == 2040 && bBitMax[8] == 1,
			"SetBit(2040, 7) normalized bitVal to 1 with exact LE bitIndex");

		byte[] bBitZero = MissionPackets.SetBit(59, 0).Buffer;
		Assert(bBitZero.Length == 9 && bBitZero[4] == 24 && bBitZero[5] == 5
			&& BitConverter.ToUInt16(bBitZero, 6) == 59 && bBitZero[8] == 0,
			"SetBit(59, 0) exact wire format");

		// 3. MissionPackets.SyncOngoing null / empty / invalid entries / duplicate / >200 cap
		byte[] bOngNull = MissionPackets.SyncOngoing(null).Buffer;
		Assert(bOngNull.Length == 6 && BitConverter.ToUInt16(bOngNull, 2) == 2 && bOngNull[4] == 24 && bOngNull[5] == 6,
			"SyncOngoing(null) returns safe empty 6B AC 24,6 frame");

		byte[] bOngEmpty = MissionPackets.SyncOngoing(new List<KeyValuePair<ushort, byte>>()).Buffer;
		Assert(bOngEmpty.Length == 6 && BitConverter.ToUInt16(bOngEmpty, 2) == 2 && bOngEmpty[4] == 24 && bOngEmpty[5] == 6,
			"SyncOngoing(empty) returns safe empty 6B AC 24,6 frame");

		List<KeyValuePair<ushort, byte>> bigOngoing = new List<KeyValuePair<ushort, byte>>();
		bigOngoing.Add(new KeyValuePair<ushort, byte>(0, 5));     // invalid flagId=0
		bigOngoing.Add(new KeyValuePair<ushort, byte>(10001, 0)); // invalid progress=0
		bigOngoing.Add(new KeyValuePair<ushort, byte>(10002, 4));
		bigOngoing.Add(new KeyValuePair<ushort, byte>(10002, 9)); // duplicate flagId
		for (int i = 0; i < 260; i++)
		{
			bigOngoing.Add(new KeyValuePair<ushort, byte>((ushort)(20000 + i), 1));
		}
		byte[] bOngBig = MissionPackets.SyncOngoing(bigOngoing).Buffer;
		Assert(bOngBig.Length == 4 + 2 + MissionPackets.MaxOngoingSlots * 4
			&& BitConverter.ToUInt16(bOngBig, 2) == 2 + MissionPackets.MaxOngoingSlots * 4,
			"SyncOngoing caps at 200 slots and skips flagId=0, progress=0, and duplicates");
		Assert(bOngBig[6] == 1 && BitConverter.ToUInt16(bOngBig, 7) == 10002 && bOngBig[9] == 4,
			"SyncOngoing slot 1 is first valid entry (10002, 4)");
		int lastSlotOff = 6 + (MissionPackets.MaxOngoingSlots - 1) * 4;
		Assert(bOngBig[lastSlotOff] == 200 && BitConverter.ToUInt16(bOngBig, lastSlotOff + 1) == 20198 && bOngBig[lastSlotOff + 3] == 1,
			"SyncOngoing last slot is 200 without byte wraparound");

		// 4. MissionPackets.SyncCompletedBits null / empty / len=1 / all-zero / oversized array
		byte[] bBitsNull = MissionPackets.SyncCompletedBits(null).Buffer;
		Assert(bBitsNull.Length == 6 && BitConverter.ToUInt16(bBitsNull, 2) == 2 && bBitsNull[4] == 24 && bBitsNull[5] == 7,
			"SyncCompletedBits(null) returns safe empty 6B AC 24,7 frame");

		byte[] bBitsLen0 = MissionPackets.SyncCompletedBits(new byte[0]).Buffer;
		byte[] bBitsLen1 = MissionPackets.SyncCompletedBits(new byte[] { 0xFF }).Buffer;
		byte[] bBitsZero = MissionPackets.SyncCompletedBits(new byte[256]).Buffer;
		Assert(bBitsLen0.Length == 6 && bBitsLen1.Length == 6 && bBitsZero.Length == 6,
			"SyncCompletedBits(len=0 / len=1 / all-zero) ignores index 0 and returns 6B AC 24,7 frame");

		byte[] oversizedBits = new byte[300];
		oversizedBits[0] = 0xFF;   // index 0 ignored
		oversizedBits[4] = 0x80;   // valid
		oversizedBits[255] = 0x01; // max valid byteIdx
		oversizedBits[256] = 0xFF; // out of client range, ignored
		oversizedBits[299] = 0xFF; // out of client range, ignored
		byte[] bBitsOver = MissionPackets.SyncCompletedBits(oversizedBits).Buffer;
		Assert(bBitsOver.Length == 10 && BitConverter.ToUInt16(bBitsOver, 2) == 6
			&& bBitsOver[4] == 24 && bBitsOver[5] == 7
			&& bBitsOver[6] == 4 && bBitsOver[7] == 0x80
			&& bBitsOver[8] == 255 && bBitsOver[9] == 0x01,
			"SyncCompletedBits caps at byteIdx=255 and ignores index 0 and >=256");

		// 5. MissionHelper null / uninitialized Player / CurMap==null / invalid flagId guards
		MissionHelper.OnQuestFlagChanged(null, 13044, 0, 1);
		MissionHelper.SendAllMissionsOnLogin(null);

		Player uninitPlayer = (Player)global::System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(Player));
		MissionHelper.OnQuestFlagChanged(uninitPlayer, 13044, 0, 1);
		MissionHelper.SendAllMissionsOnLogin(uninitPlayer);

		IMap prevMap = p1.CurMap;
		try
		{
			Assert(MarkDatLoader.Loaded, "MarkDatLoader.Loaded is true in Phase4");
			Assert(MarkDatLoader.Get(13044) != null && MarkDatLoader.Get(13044).BitIndex == 0, "Mark 13044 is ongoing (BitIndex=0)");
			Assert(MarkDatLoader.Get(13004) != null && MarkDatLoader.Get(13004).BitIndex == 0, "Mark 13004 is ongoing (BitIndex=0)");
			Assert(MarkDatLoader.Get(13045) != null && MarkDatLoader.Get(13045).BitIndex == 59, "Mark 13045 is bit 59");
			Assert(MarkDatLoader.Get(13033) != null && MarkDatLoader.Get(13033).BitIndex == 32, "Mark 13033 is bit 32");

			// Invalid / unknown flag IDs emit nothing
			DrainOutgoingPackets(p1);
			MissionHelper.OnQuestFlagChanged(p1, 0, 0, 1);
			MissionHelper.OnQuestFlagChanged(p1, 65534, 0, 1);
			Assert(DrainOutgoingPackets(p1).Count == 0, "OnQuestFlagChanged ignores flagId=0 and unknown mark IDs");

			// Ongoing flag idempotency, negative values, and int overflow clamping
			DrainOutgoingPackets(p1);
			MissionHelper.OnQuestFlagChanged(p1, 13044, 0, 0);
			MissionHelper.OnQuestFlagChanged(p1, 13044, 2, 2);
			MissionHelper.OnQuestFlagChanged(p1, 13044, -5, -1);
			MissionHelper.OnQuestFlagChanged(p1, 13044, 0, -2);
			MissionHelper.OnQuestFlagChanged(p1, 13044, 255, 300);
			MissionHelper.OnQuestFlagChanged(p1, 13044, 300, 260);
			MissionHelper.OnQuestFlagChanged(p1, 13044, 300, 305);
			Assert(DrainOutgoingPackets(p1).Count == 0, "Ongoing OnQuestFlagChanged no-ops on identical, non-positive, or >=255 clamped transitions");

			DrainOutgoingPackets(p1);
			MissionHelper.OnQuestFlagChanged(p1, 13044, -10, 3);
			MissionHelper.OnQuestFlagChanged(p1, 13044, int.MinValue, int.MaxValue);
			MissionHelper.OnQuestFlagChanged(p1, 13044, 300, 200);
			MissionHelper.OnQuestFlagChanged(p1, 13044, int.MaxValue, int.MinValue);
			List<byte[]> edgeOngoing = DrainOutgoingPackets(p1);
			Assert(edgeOngoing.Count == 4, "Ongoing boundary transitions emitted 4 packets (got " + edgeOngoing.Count + ")");
			Assert(edgeOngoing[0].Length == 9 && edgeOngoing[0][4] == 24 && edgeOngoing[0][5] == 1 && BitConverter.ToUInt16(edgeOngoing[0], 6) == 13044 && edgeOngoing[0][8] == 3,
				"(-10 -> 3) emitted ProgressAdd(13044, 3)");
			Assert(edgeOngoing[1].Length == 9 && edgeOngoing[1][4] == 24 && edgeOngoing[1][5] == 1 && BitConverter.ToUInt16(edgeOngoing[1], 6) == 13044 && edgeOngoing[1][8] == 255,
				"(int.MinValue -> int.MaxValue) clamped safely to ProgressAdd(13044, 255)");
			Assert(edgeOngoing[2].Length == 9 && edgeOngoing[2][4] == 24 && edgeOngoing[2][5] == 2 && BitConverter.ToUInt16(edgeOngoing[2], 6) == 13044 && edgeOngoing[2][8] == 55,
				"(300 -> 200) clamped oldVal to 255 and emitted ProgressSub(13044, 55)");
			Assert(edgeOngoing[3].Length == 8 && edgeOngoing[3][4] == 24 && edgeOngoing[3][5] == 4 && BitConverter.ToUInt16(edgeOngoing[3], 6) == 13044,
				"(int.MaxValue -> int.MinValue) emitted Clear(13044)");

			// Completed bit flag idempotency (1->2 and 0->-1 must not emit duplicate AC 24,5)
			DrainOutgoingPackets(p1);
			MissionHelper.OnQuestFlagChanged(p1, 13045, 0, 1);
			MissionHelper.OnQuestFlagChanged(p1, 13045, 1, 2);
			MissionHelper.OnQuestFlagChanged(p1, 13045, 1, 1);
			MissionHelper.OnQuestFlagChanged(p1, 13045, 1, 0);
			MissionHelper.OnQuestFlagChanged(p1, 13045, 0, -1);
			List<byte[]> bitPkts = DrainOutgoingPackets(p1);
			Assert(bitPkts.Count == 2, "Completed bit transitions emitted only 2 packets (0->1 and 1->0, got " + bitPkts.Count + ")");
			Assert(bitPkts[0].Length == 9 && bitPkts[0][4] == 24 && bitPkts[0][5] == 5 && BitConverter.ToUInt16(bitPkts[0], 6) == 59 && bitPkts[0][8] == 1,
				"Bit transition 0->1 emitted SetBit(59, 1)");
			Assert(bitPkts[1].Length == 9 && bitPkts[1][4] == 24 && bitPkts[1][5] == 5 && BitConverter.ToUInt16(bitPkts[1], 6) == 59 && bitPkts[1][8] == 0,
				"Bit transition 1->0 emitted SetBit(59, 0)");

			// 6. SendAllMissionsOnLogin empty / non-positive / CurMap==null / deterministic idempotency
			p1.CurMap = null;
			p1.LoadQuestFlags(null);
			DrainOutgoingPackets(p1);
			MissionHelper.SendAllMissionsOnLogin(p1);
			Assert(DrainOutgoingPackets(p1).Count == 0, "SendAllMissionsOnLogin with empty flags emits 0 packets");

			p1.SetQuestFlag(13044, -5);
			p1.SetQuestFlag(65534, 10);
			DrainOutgoingPackets(p1);
			MissionHelper.SendAllMissionsOnLogin(p1);
			Assert(DrainOutgoingPackets(p1).Count == 0, "SendAllMissionsOnLogin with only negative/unknown flags emits 0 packets");

			p1.LoadQuestFlags(null);
			p1.SetQuestFlag(13044, 500); // ongoing, clamped to 255
			p1.SetQuestFlag(13004, 2);   // ongoing, sorted before 13044
			p1.SetQuestFlag(13045, 1);   // bit 59 -> byteIdx=8, mask=0x04
			p1.SetQuestFlag(13033, 1);   // bit 32 -> byteIdx=4, mask=0x80
			DrainOutgoingPackets(p1);

			MissionHelper.SendAllMissionsOnLogin(p1);
			List<byte[]> sync1 = DrainOutgoingPackets(p1);
			MissionHelper.SendAllMissionsOnLogin(p1);
			List<byte[]> sync2 = DrainOutgoingPackets(p1);

			Assert(sync1.Count == 2 && sync2.Count == 2, "SendAllMissionsOnLogin emitted 2 packets (24,6 + 24,7) consistently on CurMap==null");
			byte[] s1Ong = sync1[0];
			byte[] s1Bit = sync1[1];
			Assert(s1Ong.Length == 14 && s1Ong[4] == 24 && s1Ong[5] == 6
				&& s1Ong[6] == 1 && BitConverter.ToUInt16(s1Ong, 7) == 13004 && s1Ong[9] == 2
				&& s1Ong[10] == 2 && BitConverter.ToUInt16(s1Ong, 11) == 13044 && s1Ong[13] == 255,
				"SendAllMissionsOnLogin AC 24,6 deterministic sorted order & 255 clamp");
			Assert(s1Bit.Length == 10 && s1Bit[4] == 24 && s1Bit[5] == 7
				&& s1Bit[6] == 4 && s1Bit[7] == 0x80
				&& s1Bit[8] == 8 && s1Bit[9] == 0x04,
				"SendAllMissionsOnLogin AC 24,7 exact bitmask bytes (4:0x80, 8:0x04)");

			bool identical = (sync1[0].Length == sync2[0].Length) && (sync1[1].Length == sync2[1].Length);
			for (int i = 0; identical && i < sync1[0].Length; i++)
			{
				if (sync1[0][i] != sync2[0][i]) identical = false;
			}
			for (int i = 0; identical && i < sync1[1].Length; i++)
			{
				if (sync1[1][i] != sync2[1][i]) identical = false;
			}
			Assert(identical, "Repeated SendAllMissionsOnLogin is byte-for-byte idempotent");
			Assert(p1.GetQuestFlag(13004) == 2 && p1.GetQuestFlag(13044) == 500
				&& p1.GetQuestFlag(13045) == 1 && p1.GetQuestFlag(13033) == 1,
				"SendAllMissionsOnLogin does not mutate player quest flags");
		}
		finally
		{
			p1.CurMap = prevMap;
		}
	}

	public static void T87_Quest_OpenShopCorrectedWiring(Phase4Ctx c)
	{
		Player p1 = c.P1;
		Console.WriteLine("[Test 87] AC20.OpenShop Corrected Wiring (d1=4/5/6/9/10/27 & unknown d1=99)");
		FieldInfo fiMaps = typeof(EveEventLoader).GetField("_maps", BindingFlags.NonPublic | BindingFlags.Static);
		Dictionary<ushort, EvMap> mapsDict = (Dictionary<ushort, EvMap>)fiMaps.GetValue(null);
		try
		{
			EvMap synMap = new EvMap();
			ushort[] d1List = new ushort[] { 4, 5, 6, 9, 10, 27, 99 };
			for (int i = 0; i < d1List.Length; i++)
			{
				ushort evId = (ushort)(i + 1);
				EvEvent ev = new EvEvent { clickID = evId };
				EvSub sub = new EvSub { subIndex = 1, words = new ushort[6] { 0, 0, 0, 0, 0, (ushort)(1 << 8) } };
				sub.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 7, d1 = d1List[i] });
				ev.subs.Add(sub);
				synMap.events[evId] = ev;
			}
			mapsDict[65507] = synMap;

			uint goldBefore = p1.Gold;

			Func<ushort, List<byte[]>> triggerOpenShop = delegate(ushort evId)
			{
				EvNpc npc = new EvNpc { clickId = evId, npcId = 9993 };
				npc.ev.Add((byte)evId);
				DrainOutgoingPackets(p1);
				Assert(QuestEventEngine.StartNpcInteraction(p1, 65507, evId, npc), "T87 OpenShop ev=" + evId + " started");
				return DrainOutgoingPackets(p1);
			};

			// 1. d1=4 -> Item Storage (AC 29,6 + 20,8)
			List<byte[]> pkts4 = triggerOpenShop(1);
			Assert(pkts4.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 29 && b[5] == 6; }),
				"T87 d1=4 emitted AC 29,6 (open item storage)");
			Assert(pkts4.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }),
				"T87 d1=4 emitted AC 20,8 unlock");
			Assert(!pkts4.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 29 && b[5] == 5; }),
				"T87 d1=4 did not emit AC 29,5 bank open");

			// 2. d1=5 -> Pet Storage (AC 31,7 + 31,12 + 20,8)
			List<byte[]> pkts5 = triggerOpenShop(2);
			Assert(pkts5.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 31 && b[5] == 7; }),
				"T87 d1=5 emitted AC 31,7 (open pet storage)");
			Assert(pkts5.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 31 && b[5] == 12; }),
				"T87 d1=5 emitted AC 31,12 (pet storage refresh/unlock)");
			Assert(pkts5.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }),
				"T87 d1=5 emitted AC 20,8 unlock");
			Assert(!pkts5.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 29 && (b[5] == 5 || b[5] == 6); }),
				"T87 d1=5 did not emit AC 29 bank/item-storage packets");

			// 3. d1=6 -> Gold Bank (AC 29,4 + 29,5 + 20,8)
			List<byte[]> pkts6 = triggerOpenShop(3);
			Assert(pkts6.Exists(delegate(byte[] b) { return b.Length >= 10 && b[4] == 29 && b[5] == 4; }),
				"T87 d1=6 emitted AC 29,4 (bank balance sync)");
			Assert(pkts6.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 29 && b[5] == 5; }),
				"T87 d1=6 emitted AC 29,5 (open gold bank)");
			Assert(pkts6.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }),
				"T87 d1=6 emitted AC 20,8 unlock");
			Assert(!pkts6.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 31 && b[5] == 7; }),
				"T87 d1=6 did not emit AC 31,7 pet storage packet");

			// 4. d1=9 -> Warehouse Keeper Item Storage (AC 29,6 + 20,8, no longer Gold Bank)
			List<byte[]> pkts9 = triggerOpenShop(4);
			Assert(pkts9.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 29 && b[5] == 6; }),
				"T87 d1=9 emitted AC 29,6 (open item storage)");
			Assert(pkts9.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }),
				"T87 d1=9 emitted AC 20,8 unlock");
			Assert(!pkts9.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 29 && b[5] == 5; }),
				"T87 d1=9 did not mis-open gold bank (AC 29,5)");
			Assert(!pkts9.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 31 && b[5] == 7; }),
				"T87 d1=9 did not emit AC 31,7 pet storage packet");

			// 5. d1=10 -> Player Reborn Job UI (AC 79,1 + 20,8)
			List<byte[]> pkts10 = triggerOpenShop(5);
			Assert(pkts10.Count == 2
				&& pkts10[0].Length == 6 && pkts10[0][4] == 79 && pkts10[0][5] == 1
				&& pkts10[1].Length == 6 && pkts10[1][4] == 20 && pkts10[1][5] == 8,
				"T87 d1=10 emitted exact AC 79,1 + AC 20,8");

			// 6. d1=27 -> Pet Reborn UI (AC 44,2 + 20,8)
			List<byte[]> pkts27 = triggerOpenShop(6);
			Assert(pkts27.Count == 2
				&& pkts27[0].Length == 6 && pkts27[0][4] == 44 && pkts27[0][5] == 2
				&& pkts27[1].Length == 6 && pkts27[1][4] == 20 && pkts27[1][5] == 8,
				"T87 d1=27 emitted exact AC 44,2 + AC 20,8");

			// 7. Unknown d1=99 -> safe AC 20,8 unlock only
			List<byte[]> pkts99 = triggerOpenShop(7);
			Assert(pkts99.Count == 1 && pkts99[0].Length == 6 && pkts99[0][4] == 20 && pkts99[0][5] == 8,
				"T87 unknown d1=99 emitted only safe AC 20,8 unlock");

			Assert(p1.Gold == goldBefore, "T87 OpenShop window openers did not mutate p1.Gold");
		}
		finally
		{
			mapsDict.Remove(65507);
			QuestEventEngine.ClearPlayerState(c.Cid1);
		}
	}

	public static void T89_Quest_PlaygroundAC57RoutingAndBounds(Phase4Ctx c)
	{
		Player p1 = c.P1;
		Console.WriteLine("[Test 89] Playground AC57 Routing (dp=9 d1=6/7/8/9/11/12/15/22), Stale Singleton Close & Sub 1..12 Bounds Safety");
		FieldInfo fiMaps = typeof(EveEventLoader).GetField("_maps", BindingFlags.NonPublic | BindingFlags.Static);
		Dictionary<ushort, EvMap> mapsDict = (Dictionary<ushort, EvMap>)fiMaps.GetValue(null);
		string playgroundLogPath = global::System.ServerLog.LogPath("_playground_debug.log");
		string unhandledLogPath = global::System.ServerLog.LogPath("_unhandled.log");
		try
		{
			QuestEventEngine.ClearPlayerState(c.Cid1);

			EvMap synMap = new EvMap();
			ushort[] machineTypes = new ushort[] { 6, 7, 8, 9, 11, 12, 15, 22 };
			for (int i = 0; i < machineTypes.Length; i++)
			{
				ushort evId = (ushort)(i + 1);
				ushort d1Val = machineTypes[i];
				ushort d2Val = (ushort)(10000 + d1Val);
				ushort d3Val = (ushort)(1 + (i % 3));
				EvEvent ev = new EvEvent { clickID = evId };
				EvSub sub = new EvSub { subIndex = 1, words = new ushort[6] { 0, 0, 0, 0, 0, (ushort)(1 << 8) } };
				sub.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 9, d1 = d1Val, d2 = d2Val, d3 = d3Val });
				ev.subs.Add(sub);
				synMap.events[evId] = ev;
			}
			// Out-of-range dp=9 cases: d1=0 (below 1) and d1=23 (above 22)
			ushort[] skippedTypes = new ushort[] { 0, 23 };
			for (int i = 0; i < skippedTypes.Length; i++)
			{
				ushort evId = (ushort)(machineTypes.Length + i + 1);
				EvEvent ev = new EvEvent { clickID = evId };
				EvSub sub = new EvSub { subIndex = 1, words = new ushort[6] { 0, 0, 0, 0, 0, (ushort)(1 << 8) } };
				sub.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 9, d1 = skippedTypes[i], d2 = 100, d3 = 1 });
				ev.subs.Add(sub);
				synMap.events[evId] = ev;
			}
			mapsDict[65508] = synMap;

			Wonderland_Private_Server.ActionCodes.AC57 ac57 = new Wonderland_Private_Server.ActionCodes.AC57();
			Assert(ac57.ID == 57, "T89 AC57.ID == 57");

			Func<byte[], bool, RecievePacket> makePkt = delegate(byte[] body, bool unpackAc)
			{
				byte[] rawPkt = new byte[4 + body.Length];
				rawPkt[0] = 244; rawPkt[1] = 68;
				rawPkt[2] = (byte)(body.Length & 0xFF);
				rawPkt[3] = (byte)((body.Length >> 8) & 0xFF);
				Buffer.BlockCopy(body, 0, rawPkt, 4, body.Length);
				RecievePacket rp = new RecievePacket(rawPkt);
				if (unpackAc && body.Length > 0) rp.Unpack8();
				return rp;
			};

			// 1. Clean open + close cycle for every machine d1 in {6, 7, 8, 9, 11, 12, 15, 22}
			for (int i = 0; i < machineTypes.Length; i++)
			{
				ushort evId = (ushort)(i + 1);
				ushort d1Val = machineTypes[i];
				ushort d2Val = (ushort)(10000 + d1Val);
				byte d3Val = (byte)(1 + (i % 3));
				EvNpc npc = new EvNpc { clickId = evId, npcId = 18000 };
				npc.ev.Add((byte)evId);

				DrainOutgoingPackets(p1);
				Assert(QuestEventEngine.StartNpcInteraction(p1, 65508, evId, npc), "T89 StartNpcInteraction d1=" + d1Val);
				List<byte[]> openPkts = DrainOutgoingPackets(p1);
				Assert(openPkts.Count == 1
					&& openPkts[0].Length == 10
					&& openPkts[0][4] == 57 && openPkts[0][5] == 1
					&& openPkts[0][6] == (byte)d1Val
					&& BitConverter.ToUInt16(openPkts[0], 7) == d2Val
					&& openPkts[0][9] == d3Val,
					"T89 dp=9 d1=" + d1Val + " emitted exact S->C 57,1," + d1Val + "," + d2Val + "," + d3Val);

				// Alternate closing via C->S 57,1,0 and C->S 57,2
				byte[] closeBody = (i % 2 == 0) ? new byte[] { 57, 1, 0 } : new byte[] { 57, 2 };
				ac57.ProcessPkt(p1, makePkt(closeBody, true));
				List<byte[]> closePkts = DrainOutgoingPackets(p1);
				Assert(closePkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 57 && b[5] == 2; })
					&& closePkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }),
					"T89 AC57 close emitted S->C 57,2 and 20,8 after d1=" + d1Val);
			}

			// 2. Switching directly between machines without prior AC57 close emits S->C 57,2 before 57,1
			EvNpc slotNpc = new EvNpc { clickId = 3, npcId = 18000 }; slotNpc.ev.Add((byte)3); // d1=8
			EvNpc flipNpc = new EvNpc { clickId = 5, npcId = 18000 }; flipNpc.ev.Add((byte)5); // d1=11
			EvNpc gacha1Npc = new EvNpc { clickId = 1, npcId = 18000 }; gacha1Npc.ev.Add((byte)1); // d1=6
			EvNpc gacha2Npc = new EvNpc { clickId = 8, npcId = 18000 }; gacha2Npc.ev.Add((byte)8); // d1=22

			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 65508, 3, slotNpc), "T89 open d1=8 (slot) succeeded");
			List<byte[]> slotFirst = DrainOutgoingPackets(p1);
			Assert(slotFirst.Count == 1 && slotFirst[0][4] == 57 && slotFirst[0][5] == 1 && slotFirst[0][6] == 8,
				"T89 initial d1=8 open emitted only S->C 57,1,8");

			Assert(QuestEventEngine.StartNpcInteraction(p1, 65508, 5, flipNpc), "T89 switch directly to d1=11 succeeded");
			List<byte[]> switchTo11 = DrainOutgoingPackets(p1);
			Assert(switchTo11.Count == 2
				&& switchTo11[0].Length == 6 && switchTo11[0][4] == 57 && switchTo11[0][5] == 2
				&& switchTo11[1].Length == 10 && switchTo11[1][4] == 57 && switchTo11[1][5] == 1 && switchTo11[1][6] == 11,
				"T89 direct switch 8->11 emitted S->C 57,2 (close stale singleton) before 57,1,11");

			// Shared singleton PTR_DAT_008b4be0 switch: d1=6 -> d1=22
			Assert(QuestEventEngine.StartNpcInteraction(p1, 65508, 1, gacha1Npc), "T89 switch to d1=6 succeeded");
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 65508, 8, gacha2Npc), "T89 switch 6->22 succeeded");
			List<byte[]> switch6To22 = DrainOutgoingPackets(p1);
			Assert(switch6To22.Count == 2
				&& switch6To22[0].Length == 6 && switch6To22[0][4] == 57 && switch6To22[0][5] == 2
				&& switch6To22[1].Length == 10 && switch6To22[1][4] == 57 && switch6To22[1][5] == 1 && switch6To22[1][6] == 22,
				"T89 direct switch 6->22 emitted S->C 57,2 before 57,1,22");

			// 3. Out-of-range dp=9 (d1=0, d1=23) skipped safely with AC 20,8 and no AC 57,1
			for (int i = 0; i < skippedTypes.Length; i++)
			{
				ushort evId = (ushort)(machineTypes.Length + i + 1);
				EvNpc skipNpc = new EvNpc { clickId = evId, npcId = 18000 };
				skipNpc.ev.Add((byte)evId);
				DrainOutgoingPackets(p1);
				Assert(QuestEventEngine.StartNpcInteraction(p1, 65508, evId, skipNpc), "T89 skipped dp=9 d1=" + skippedTypes[i]);
				List<byte[]> skipPkts = DrainOutgoingPackets(p1);
				Assert(!skipPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 57 && b[5] == 1; })
					&& skipPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }),
					"T89 dp=9 d1=" + skippedTypes[i] + " skipped 57,1 and unlocked with 20,8");
			}

			// 4. AC57 sub=3..12 safe handling + hex logging to _playground_debug.log (no crash, emits 20,8 without 57,2)
			long pgLenBefore = File.Exists(playgroundLogPath) ? new FileInfo(playgroundLogPath).Length : 0L;
			for (byte subCode = 3; subCode <= 12; subCode++)
			{
				DrainOutgoingPackets(p1);
				ac57.ProcessPkt(p1, makePkt(new byte[] { 57, subCode, 0x01, 0xAB }, true));
				List<byte[]> subOut = DrainOutgoingPackets(p1);
				bool saw20_8 = subOut.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; });
				bool saw57_2 = subOut.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 57 && b[5] == 2; });
				Assert(saw20_8 && !saw57_2, "T89 AC57 sub=" + subCode + " safely emitted AC 20,8 without AC 57,2");
			}
			long pgLenAfter = File.Exists(playgroundLogPath) ? new FileInfo(playgroundLogPath).Length : 0L;
			Assert(pgLenAfter > pgLenBefore, "T89 AC57 sub=3..12 wrote hex payload entries to _playground_debug.log");
			// Verify AC57 sub=9 (Flip-Card) with no active session safely emits 20,8 across actions 1..4
			for (byte act = 1; act <= 4; act++)
			{
				DrainOutgoingPackets(p1);
				ac57.ProcessPkt(p1, makePkt(new byte[] { 57, 9, act, 1 }, true));
				List<byte[]> sub9Out = DrainOutgoingPackets(p1);
				bool saw20_8 = sub9Out.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; });
				bool saw57_2 = sub9Out.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 57 && b[5] == 2; });
				Assert(saw20_8 && !saw57_2, "T89 AC57 sub=9 (no session) action=" + act + " safely emitted AC 20,8 without AC 57,2");
			}
			string pgTail = File.ReadAllText(playgroundLogPath);
			Assert(pgTail.IndexOf("39 03 01 AB", StringComparison.OrdinalIgnoreCase) >= 0
				&& pgTail.IndexOf("39 0C 01 AB", StringComparison.OrdinalIgnoreCase) >= 0,
				"T89 _playground_debug.log contains full hex payload for sub=3..12");

			// 5. AC57 null, Buffer==null, empty, truncated, and unknown sub=99 bounds safety (T79 compatibility)
			DrainOutgoingPackets(p1);
			ac57.ProcessPkt(null, null);
			ac57.ProcessPkt(p1, null);
			ac57.ProcessPkt(p1, new RecievePacket((byte[])null));
			ac57.ProcessPkt(p1, new RecievePacket());
			ac57.ProcessPkt(p1, makePkt(new byte[] { 57 }, true));
			Assert(DrainOutgoingPackets(p1).Count == 0, "T89 AC57 safely ignored null/empty/truncated packets");

			long uhBefore = File.Exists(unhandledLogPath) ? new FileInfo(unhandledLogPath).Length : 0L;
			ac57.ProcessPkt(p1, makePkt(new byte[] { 57, 99 }, true));
			long uhAfter = File.Exists(unhandledLogPath) ? new FileInfo(unhandledLogPath).Length : 0L;
			List<byte[]> unkOut = DrainOutgoingPackets(p1);
			Assert(uhAfter > uhBefore
				&& unkOut.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; })
				&& !unkOut.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 57 && b[5] == 2; }),
				"T89 AC57 unknown sub=99 preserved T79 behavior (_unhandled.log + AC 20,8 without 57,2)");
		}
		finally
		{
			mapsDict.Remove(65508);
			QuestEventEngine.ClearPlayerState(c.Cid1);
		}
	}

	public static void T126_Quest_Q03_SoloDungeonEntryAndGolden12Switch(Phase4Ctx c)
	{
		Player p1 = c.P1;
		Console.WriteLine("[Test 126] Q-03: AC20 OpenShop d1=25 Solo 20-Stage Entry & Golden 12 Houses (MarkID 50359) Always-On Switch");
		FieldInfo fiMaps = typeof(EveEventLoader).GetField("_maps", BindingFlags.NonPublic | BindingFlags.Static);
		Dictionary<ushort, EvMap> mapsDict = (Dictionary<ushort, EvMap>)fiMaps.GetValue(null);
		bool origAlways = TaskManager.AlwaysAllowScheduledEvents;
		try
		{
			QuestEventEngine.ClearPlayerState(c.Cid1);
			QuestEventEngine.SetDungeonVar(c.Cid1, 10180, 3, 7);
			Assert(QuestEventEngine.GetDungeonVar(c.Cid1, 10180, 3) == 7, "T126 pre-seeded dungeon var before d1=25");

			EvMap synMap = new EvMap();
			EvEvent ev = new EvEvent { clickID = 1 };
			EvSub sub = new EvSub { subIndex = 1, words = new ushort[6] { 0, 0, 0, 0, 0, (ushort)(1 << 8) } };
			sub.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 7, d1 = 25 });
			ev.subs.Add(sub);
			synMap.events[1] = ev;
			mapsDict[65526] = synMap;

			EvNpc npc = new EvNpc { clickId = 1, npcId = 14183 };
			npc.ev.Add((byte)1);

			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 65526, 1, npc), "T126 OpenShop d1=25 succeeded without gWorld crash");
			Assert(QuestEventEngine.GetDungeonVar(c.Cid1, 10180, 3) == 0, "T126 OpenShop d1=25 cleared player dungeon vars");

			List<byte[]> pkts = DrainOutgoingPackets(p1);
			bool hasNotice = pkts.Exists(delegate(byte[] b) { return b.Length > 10 && b[4] == 2 && b[5] == 2; });
			bool hasUnlock = pkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; });
			Assert(hasNotice, "T126 OpenShop d1=25 emitted AC 2,2 registration success chat notice");
			Assert(hasUnlock, "T126 OpenShop d1=25 emitted safe AC 20,8 unlock");

			// Golden 12 Houses MarkID 50359 switch
			p1.SetQuestFlag(50359, 0);
			EvSub cond50359Eq1 = new EvSub { words = new ushort[6] { 50359, 1, 0, (ushort)((1 << 8) | 5), 0, 256 } };
			EvSub cond50359NotSet = new EvSub { words = new ushort[6] { 50359, 2, 0, 0, 0, 256 } };

			TaskManager.AlwaysAllowScheduledEvents = true;
			Assert(QuestEventEngine.EvaluateCondition(p1, cond50359Eq1), "T126 MarkID 50359 == 1 passes when AlwaysAllowScheduledEvents=true");
			Assert(!QuestEventEngine.EvaluateCondition(p1, cond50359NotSet), "T126 MarkID 50359 w1=2 (!HasQuestFlag) returns false when AlwaysAllowScheduledEvents=true");

			TaskManager.AlwaysAllowScheduledEvents = false;
			Assert(!QuestEventEngine.EvaluateCondition(p1, cond50359Eq1), "T126 MarkID 50359 == 1 fails when AlwaysAllowScheduledEvents=false and flag=0");
			Assert(QuestEventEngine.EvaluateCondition(p1, cond50359NotSet), "T126 MarkID 50359 w1=2 returns true when AlwaysAllowScheduledEvents=false and flag=0");

			p1.SetQuestFlag(50359, 1);
			Assert(QuestEventEngine.EvaluateCondition(p1, cond50359Eq1), "T126 MarkID 50359 == 1 passes when AlwaysAllowScheduledEvents=false and flag=1");
			Assert(!QuestEventEngine.EvaluateCondition(p1, cond50359NotSet), "T126 MarkID 50359 w1=2 returns false when AlwaysAllowScheduledEvents=false and flag=1");
		}
		finally
		{
			TaskManager.AlwaysAllowScheduledEvents = origAlways;
			p1.SetQuestFlag(50359, 0);
			mapsDict.Remove(65526);
			QuestEventEngine.ClearPlayerState(c.Cid1);
		}
	}

	public static void T127_Quest_Q01_DungeonVarsAndDp17Conditions(Phase4Ctx c)
	{
		Player p1 = c.P1;
		Console.WriteLine("[Test 127] Q-01: QuestEventEngine DungeonVar Helpers, dp=17 Execution & w0=3..999 Condition Compatibility");
		FieldInfo fiMaps = typeof(EveEventLoader).GetField("_maps", BindingFlags.NonPublic | BindingFlags.Static);
		Dictionary<ushort, EvMap> mapsDict = (Dictionary<ushort, EvMap>)fiMaps.GetValue(null);
		try
		{
			QuestEventEngine.ClearPlayerState(c.Cid1);

			// 1. Non-dungeon map (< 30000): uninitialized w0=3..999 falls back to true; dungeon map (>= 30000): defaults to 0!
			EvSub cond3Ge5 = new EvSub { words = new ushort[6] { 3, 1, 0, (ushort)((5 << 8) | 4), 0, 256 } };
			EvSub cond3Eq5 = new EvSub { words = new ushort[6] { 3, 1, 0, (ushort)((5 << 8) | 5), 0, 256 } };
			EvSub cond3Lt5 = new EvSub { words = new ushort[6] { 3, 1, 0, (ushort)((5 << 8) | 1), 0, 256 } };
			EvSub cond1Eq0 = new EvSub { words = new ushort[6] { 1, 1, 0, (ushort)((0 << 8) | 5), 0, 256 } };
			EvSub cond1Eq1 = new EvSub { words = new ushort[6] { 1, 1, 0, (ushort)((1 << 8) | 5), 0, 256 } };
			Assert(QuestEventEngine.EvaluateCondition(p1, cond3Ge5, 12000, true), "T127 non-dungeon uninitialized w0=3 falls back to true");
			Assert(!QuestEventEngine.EvaluateCondition(p1, cond3Ge5, 30000, true), "T127 dungeon map 30000 uninitialized w0=3 defaults to 0 (fails >= 5)");
			Assert(QuestEventEngine.EvaluateCondition(p1, cond3Lt5, 30000, true), "T127 dungeon map 30000 uninitialized w0=3 defaults to 0 (passes < 5)");
			Assert(QuestEventEngine.EvaluateCondition(p1, cond1Eq0, 30000, true), "T127 dungeon map 30000 uninitialized w0=1 defaults to 0 (passes == 0)");
			Assert(!QuestEventEngine.EvaluateCondition(p1, cond1Eq1, 30000, true), "T127 dungeon map 30000 uninitialized w0=1 defaults to 0 (fails == 1)");

			// 2. Set / Increment / Clear helpers + strict comparison
			QuestEventEngine.SetDungeonVar(c.Cid1, 30000, 3, 2);
			Assert(QuestEventEngine.GetDungeonVar(c.Cid1, 30000, 3) == 2, "T127 SetDungeonVar stored 2");
			Assert(!QuestEventEngine.EvaluateCondition(p1, cond3Ge5, 30000, true), "T127 w0=3 >= 5 is false when val=2");
			Assert(!QuestEventEngine.EvaluateCondition(p1, cond3Eq5, 30000, true), "T127 w0=3 == 5 is false when val=2");
			Assert(QuestEventEngine.EvaluateCondition(p1, cond3Lt5, 30000, true), "T127 w0=3 < 5 is true when val=2");
			Assert(!QuestEventEngine.EvaluateCondition(p1, cond3Ge5, 30001, true), "T127 other dungeon map 30001 remains 0 -> fails >= 5");

			int afterInc = QuestEventEngine.IncrementDungeonVar(c.Cid1, 30000, 3, 3);
			Assert(afterInc == 5 && QuestEventEngine.GetDungeonVar(c.Cid1, 30000, 3) == 5, "T127 IncrementDungeonVar advanced 2 -> 5");
			Assert(QuestEventEngine.EvaluateCondition(p1, cond3Ge5, 30000, true), "T127 w0=3 >= 5 is true when val=5");
			Assert(QuestEventEngine.EvaluateCondition(p1, cond3Eq5, 30000, true), "T127 w0=3 == 5 is true when val=5");
			Assert(!QuestEventEngine.EvaluateCondition(p1, cond3Lt5, 30000, true), "T127 w0=3 < 5 is false when val=5");

			QuestEventEngine.ClearDungeonVars(c.Cid1);
			Assert(QuestEventEngine.GetDungeonVar(c.Cid1, 30000, 3) == 0, "T127 ClearDungeonVars cleared map 30000 var 3");
			Assert(!QuestEventEngine.EvaluateCondition(p1, cond3Ge5, 30000, true), "T127 after ClearDungeonVars map 30000 w0=3 is 0 (fails >= 5)");

			// 3. dp=17 actions (d1=varId, d2=1 inc / d2=2 reset / d2=3 set, d4=step<<8, unknown d2=99 safe)
			EvMap synMap = new EvMap();
			EvEvent evMut = new EvEvent { clickID = 1 };
			EvSub subMut = new EvSub { subIndex = 1, words = new ushort[6] { 0, 0, 0, 0, 0, (ushort)(1 << 8) } };
			subMut.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 17, d1 = 4, d2 = 3, d3 = 2 });
			subMut.items.Add(new EvSubSub { subsubIndex = 2, dialogPtr = 17, d1 = 4, d2 = 1, d4 = (ushort)(3 << 8) });
			subMut.items.Add(new EvSubSub { subsubIndex = 3, dialogPtr = 17, d1 = 4, d2 = 99, d3 = 1 });
			evMut.subs.Add(subMut);
			synMap.events[1] = evMut;

			EvEvent evReset = new EvEvent { clickID = 2 };
			EvSub subReset = new EvSub { subIndex = 1, words = new ushort[6] { 0, 0, 0, 0, 0, (ushort)(1 << 8) } };
			subReset.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 17, d1 = 4, d2 = 2, d3 = 0 });
			evReset.subs.Add(subReset);
			synMap.events[2] = evReset;
			mapsDict[65527] = synMap;

			EvNpc npc1 = new EvNpc { clickId = 1, npcId = 9991 };
			npc1.ev.Add((byte)1);
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 65527, 1, npc1), "T127 dp=17 set+inc+unknown executed safely");
			Assert(QuestEventEngine.GetDungeonVar(c.Cid1, 65527, 4) == 5, "T127 dp=17 set(2)+inc(3) produced 5");
			List<byte[]> pkts1 = DrainOutgoingPackets(p1);
			Assert(pkts1.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }), "T127 dp=17 unlocked with AC 20,8");

			EvNpc npc2 = new EvNpc { clickId = 2, npcId = 9991 };
			npc2.ev.Add((byte)2);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 65527, 2, npc2), "T127 dp=17 d2=2 reset executed safely");
			Assert(QuestEventEngine.GetDungeonVar(c.Cid1, 65527, 4) == 0, "T127 dp=17 d2=2 reset var 4 to 0");
			EvSub cond4Ge1 = new EvSub { words = new ushort[6] { 4, 1, 0, (ushort)((1 << 8) | 4), 0, 256 } };
			Assert(!QuestEventEngine.EvaluateCondition(p1, cond4Ge1, 65527, true), "T127 var 4 reset to 0 fails >= 1");
		}
		finally
		{
			mapsDict.Remove(65527);
			QuestEventEngine.ClearPlayerState(c.Cid1);
		}
	}

	public static void T128_Quest_Pitfall4_BreakablePropW0Eq1And2Regression(Phase4Ctx c)
	{
		Player p1 = c.P1;
		Console.WriteLine("[Test 128] Pitfall #4 Regression: w0==1,w1==3 & w0==2,w1==3 Breakable Prop State Evaluation");
		try
		{
			QuestEventEngine.ClearPlayerState(c.Cid1);
			ushort testMap = 65528;

			// Even if dungeon vars 1/2 are mutated, w1==3 MUST strictly evaluate GetPropState
			QuestEventEngine.SetDungeonVar(c.Cid1, testMap, 1, 99);
			QuestEventEngine.SetDungeonVar(c.Cid1, testMap, 2, 99);

			EvSub condProp1Intact = new EvSub { words = new ushort[6] { 1, 3, 0, (ushort)((0 << 8) | 5), 0, 256 } };
			EvSub condProp1Broken = new EvSub { words = new ushort[6] { 1, 3, 0, (ushort)((1 << 8) | 5), 0, 256 } };
			EvSub condProp2Intact = new EvSub { words = new ushort[6] { 2, 3, 0, (ushort)((0 << 8) | 5), 0, 256 } };
			EvSub condProp2Broken = new EvSub { words = new ushort[6] { 2, 3, 0, (ushort)((1 << 8) | 5), 0, 256 } };

			QuestEventEngine.SetPropState(p1, testMap, 1, 0);
			QuestEventEngine.SetPropState(p1, testMap, 2, 0);
			Assert(QuestEventEngine.EvaluateCondition(p1, condProp1Intact, testMap, true), "T128 w0=1,w1=3 intact == 0 true");
			Assert(!QuestEventEngine.EvaluateCondition(p1, condProp1Broken, testMap, true), "T128 w0=1,w1=3 broken == 1 false when intact");
			Assert(QuestEventEngine.EvaluateCondition(p1, condProp2Intact, testMap, true), "T128 w0=2,w1=3 intact == 0 true");
			Assert(!QuestEventEngine.EvaluateCondition(p1, condProp2Broken, testMap, true), "T128 w0=2,w1=3 broken == 1 false when intact");

			QuestEventEngine.SetPropState(p1, testMap, 1, 1);
			QuestEventEngine.SetPropState(p1, testMap, 2, 1);
			Assert(!QuestEventEngine.EvaluateCondition(p1, condProp1Intact, testMap, true), "T128 w0=1,w1=3 intact == 0 false when broken");
			Assert(QuestEventEngine.EvaluateCondition(p1, condProp1Broken, testMap, true), "T128 w0=1,w1=3 broken == 1 true when broken");
			Assert(!QuestEventEngine.EvaluateCondition(p1, condProp2Intact, testMap, true), "T128 w0=2,w1=3 intact == 0 false when broken");
			Assert(QuestEventEngine.EvaluateCondition(p1, condProp2Broken, testMap, true), "T128 w0=2,w1=3 broken == 1 true when broken");

			Assert(QuestEventEngine.EvaluateCondition(p1, condProp1Intact, testMap, false), "T128 w0=1,w1=3 evalPropState=false returns true");
			Assert(QuestEventEngine.EvaluateCondition(p1, condProp2Intact, testMap, false), "T128 w0=2,w1=3 evalPropState=false returns true");
		}
		finally
		{
			QuestEventEngine.ClearPlayerState(c.Cid1);
		}
	}

	public static void T129_Quest_Q02_PlayerRebornGoldAndLevelConditions(Phase4Ctx c)
	{
		Player p1 = c.P1;
		Console.WriteLine("[Test 129] Q-02: w0==1 Player Reborn (w1==6), Gold (w1==7), Level (w1==1) & Safe Fallback");
		try
		{
			// 1. Reborn condition (w0=1, w1=6)
			EvSub condRebornDefault = new EvSub { words = new ushort[6] { 1, 6, 0, 0, 0, 256 } };
			EvSub condRebornEq1 = new EvSub { words = new ushort[6] { 1, 6, 0, (ushort)((1 << 8) | 5), 0, 256 } };
			EvSub condRebornEq0 = new EvSub { words = new ushort[6] { 1, 6, 0, (ushort)((0 << 8) | 5), 0, 256 } };

			p1.Reborn = false;
			Assert(!QuestEventEngine.EvaluateCondition(p1, condRebornDefault), "T129 w0=1,w1=6 op=0 false when not reborn");
			Assert(!QuestEventEngine.EvaluateCondition(p1, condRebornEq1), "T129 w0=1,w1=6 ==1 false when not reborn");
			Assert(QuestEventEngine.EvaluateCondition(p1, condRebornEq0), "T129 w0=1,w1=6 ==0 true when not reborn");

			p1.Reborn = true;
			Assert(QuestEventEngine.EvaluateCondition(p1, condRebornDefault), "T129 w0=1,w1=6 op=0 true when reborn");
			Assert(QuestEventEngine.EvaluateCondition(p1, condRebornEq1), "T129 w0=1,w1=6 ==1 true when reborn");
			Assert(!QuestEventEngine.EvaluateCondition(p1, condRebornEq0), "T129 w0=1,w1=6 ==0 false when reborn");

			// 2. Gold condition (w0=1, w1=7 & eve.Emg 24-bit Gold w0=1, w1=2)
			EvSub condGold1000Default = new EvSub { words = new ushort[6] { 1, 7, 1000, 0, 0, 256 } };
			EvSub condGold1000Ge = new EvSub { words = new ushort[6] { 1, 7, 1000, 4, 0, 256 } };
			EvSub condGoldUnspecified = new EvSub { words = new ushort[6] { 1, 7, 0, 0, 0, 256 } };
			EvSub condGold30kW1Eq2 = new EvSub { words = new ushort[6] { 1, 2, 0, (ushort)((48 << 8) | 4), 117, 256 } }; // (117<<8)|48 = 30000, op=4 (>=)

			p1.SetGold(500);
			Assert(!QuestEventEngine.EvaluateCondition(p1, condGold1000Default), "T129 w0=1,w1=7 gold=500 < 1000 (op=0) false");
			Assert(!QuestEventEngine.EvaluateCondition(p1, condGold1000Ge), "T129 w0=1,w1=7 gold=500 < 1000 (op=4 >=) false");
			Assert(QuestEventEngine.EvaluateCondition(p1, condGoldUnspecified), "T129 w0=1,w1=7 unspecified params fallback true");
			Assert(!QuestEventEngine.EvaluateCondition(p1, condGold30kW1Eq2), "T129 w0=1,w1=2 gold=500 < 30000 false");

			p1.SetGold(30000);
			Assert(QuestEventEngine.EvaluateCondition(p1, condGold1000Default), "T129 w0=1,w1=7 gold=30000 >= 1000 (op=0) true");
			Assert(QuestEventEngine.EvaluateCondition(p1, condGold1000Ge), "T129 w0=1,w1=7 gold=30000 >= 1000 (op=4 >=) true");
			Assert(QuestEventEngine.EvaluateCondition(p1, condGold30kW1Eq2), "T129 w0=1,w1=2 gold=30000 >= 30000 true");

			// 3. Level condition (w0=1, w1=1, w2<10000)
			EvSub condLvGe10 = new EvSub { words = new ushort[6] { 1, 1, 0, (ushort)((10 << 8) | 4), 0, 256 } };
			EvSub condLvGe1 = new EvSub { words = new ushort[6] { 1, 1, 0, (ushort)((1 << 8) | 4), 0, 256 } };
			EvSub condLvUnspecified = new EvSub { words = new ushort[6] { 1, 1, 0, 0, 0, 256 } };

			Assert(!QuestEventEngine.EvaluateCondition(p1, condLvGe10), "T129 w0=1,w1=1 Lv1 >= 10 false");
			Assert(QuestEventEngine.EvaluateCondition(p1, condLvGe1), "T129 w0=1,w1=1 Lv1 >= 1 true");
			Assert(QuestEventEngine.EvaluateCondition(p1, condLvUnspecified), "T129 w0=1,w1=1 unspecified fallback true");
		}
		finally
		{
			p1.Reborn = false;
			p1.SetGold(0);
		}
	}

	public static void T163_Quest_Q07_EveBattleGroupAlliesAndFlagsParsed(Phase4Ctx c)
	{
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		Console.WriteLine("[Test 163] Q-07: EveEventLoader BattleGroup Allies/Flags Parsing & QuestEventEngine Defeat Branch Wiring");
		FieldInfo fiMaps = typeof(EveEventLoader).GetField("_maps", BindingFlags.NonPublic | BindingFlags.Static);
		Dictionary<ushort, EvMap> mapsDict = (Dictionary<ushort, EvMap>)fiMaps.GetValue(null);
		try
		{
			Assert(EveEventLoader.Loaded && EveEventLoader.MapCount > 0, "T163 EveEventLoader loaded eve.Emg maps");
			List<ushort> allMapIds = EveEventLoader.GetAllMapIds();
			Assert(allMapIds != null && allMapIds.Count == EveEventLoader.MapCount, "T163 GetAllMapIds count matches MapCount");

			int totalEvents = 0;
			int totalBattleGroups = 0;
			int groupsWithAllies = 0;
			int groupsWithFlags = 0;
			for (int i = 0; i < allMapIds.Count; i++)
			{
				EvMap em = EveEventLoader.GetMap(allMapIds[i]);
				if (em == null) continue;
				if (em.events != null) totalEvents += em.events.Count;
				if (em.battleGroups != null)
				{
					foreach (EvBattleGroup bg in em.battleGroups.Values)
					{
						if (bg == null) continue;
						totalBattleGroups++;
						EvBattleGroupEx bgEx = bg as EvBattleGroupEx;
						Assert(bgEx != null, "T163 every loaded BattleGroup is EvBattleGroupEx");
						if (bgEx.Allies != null && bgEx.Allies.Count > 0) groupsWithAllies++;
						if (bgEx.Flags != 0u) groupsWithFlags++;
					}
				}
			}
			Assert(totalEvents > 0, "T163 eve.Emg total events > 0 (zero regression)");
			Assert(totalBattleGroups > 0, "T163 eve.Emg total battle groups > 0");
			Assert(groupsWithAllies > 0 || groupsWithFlags > 0,
				"T163 parsed real BattleGroups with Allies (" + groupsWithAllies + ") or non-zero Flags (" + groupsWithFlags + ")");

			// Verify known 12007 BattleGroup #2 (17175 Giant Chameleon) remains offset-intact
			EvBattleGroupEx bg12007 = EveEventLoader.GetBattleGroupEx(12007, 2);
			Assert(bg12007 != null && bg12007.mobNpcIds != null && bg12007.mobNpcIds.Contains(17175),
				"T163 map 12007 group #2 still contains mob 17175 with zero byte-offset drift");

			// Synthetic Q-07 battle group with Allies + NoFlee/MustLose/IsBossFlag & defeat branch continuation
			EvMap synMap = new EvMap();
			EvBattleGroupEx synBg = new EvBattleGroupEx();
			synBg.groupId = 1;
			synBg.mobNpcIds.Add(17001);
			synBg.Flags = EvBattleGroupEx.FlagNoFlee | EvBattleGroupEx.FlagMustLose | EvBattleGroupEx.FlagBoss;
			EvBattleAlly synAlly = new EvBattleAlly();
			synAlly.NpcID = 14162;
			synAlly.GridPos = 2;
			synBg.Allies.Add(synAlly);
			synMap.battleGroups[1] = synBg;
			Assert(synBg.NoFlee && synBg.MustLose && synBg.IsBossFlag, "T163 EvBattleGroupEx flag helpers match bitmask");

			EvEvent synEv = new EvEvent { clickID = 1, ubyte1 = 1 };
			EvSub subStart = new EvSub { subIndex = 1, words = new ushort[6] { 0, 0, 0, 0, 0, (ushort)(1 << 8) } };
			subStart.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 4, d1 = 1, d2 = 1 });
			synEv.subs.Add(subStart);
			EvSub subLose = new EvSub { subIndex = 2, words = new ushort[6] { 1, 2, 0, 0, 0, (ushort)(1 << 8) } };
			subLose.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 5, d1 = 19963, d2 = 0, d3 = 1 });
			synEv.subs.Add(subLose);
			synMap.events[1] = synEv;
			mapsDict[65463] = synMap;

			EvNpc synNpc = new EvNpc { clickId = 1, npcId = 17001 };
			synNpc.ev.Add((byte)1);
			p1.SetQuestFlag(19963, 0);
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 65463, 1, synNpc), "T163 started synthetic Q-07 battle event");
			Assert(BattleManager.IsInBattle(cid1), "T163 entered battle for synthetic Q-07 group");

			ushort activeGrp;
			uint activeFlags;
			List<EvBattleAlly> activeAllies;
			Assert(QuestEventEngine.GetActiveBattleContext(cid1, out activeGrp, out activeFlags, out activeAllies),
				"T163 QuestEventEngine recorded active battle context");
			Assert(activeGrp == 1 && activeFlags == synBg.Flags && activeAllies != null && activeAllies.Count == 1 && activeAllies[0].NpcID == 14162,
				"T163 active battle context preserved groupId=1, Flags, and Ally NpcID=14162");

			BattleManager.ForceClear(cid1);
			QuestEventEngine.OnBattleResult(p1, false);
			Assert(p1.GetQuestFlag(19963) == 1, "T163 defeat storyline branch (w1==2) executed and set flag 19963=1");
		}
		finally
		{
			p1.SetQuestFlag(19963, 0);
			BattleManager.ForceClear(cid1);
			mapsDict.Remove(65463);
			QuestEventEngine.ClearPlayerState(cid1);
		}
	}

	public static void T164_Quest_Q02_RemainingActionsAndCharConditions(Phase4Ctx c)
	{
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		Console.WriteLine("[Test 164] Q-02: Remaining Actions (dp=1 d1=6/7, dp=11/12/13/15/16), w0==1 Conditions & Pitfall #4 12002 Jar");
		FieldInfo fiMaps = typeof(EveEventLoader).GetField("_maps", BindingFlags.NonPublic | BindingFlags.Static);
		Dictionary<ushort, EvMap> mapsDict = (Dictionary<ushort, EvMap>)fiMaps.GetValue(null);
		uint origGold = p1.Gold;
		bool origReborn = p1.Reborn;
		RebornJob origJob = p1.Job;
		Affinity origElem = p1.Element;
		BodyStyle origBody = p1.Body;
		int origHp = p1.CurHP;
		int origSp = p1.CurSP;
		try
		{
			QuestEventEngine.ClearPlayerState(cid1);
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			for (byte eqs = 1; eqs <= 6; eqs++) p1.Eqs[eqs].Clear();

			// Seed active pet + inventory item + gold + HP for action tests
			PetData pet = PetHelper.CreateByNpcId(14162);
			pet.Amity = 60;
			pet.CurHP = 1;
			p1.AddPet(pet, false);
			p1.SetActivePet(pet.Slot, false);
			p1.SetGold(1000);
			p1.CurHP = 10;
			p1.Inv.AddItem(41001, 3);
			p1.SetQuestFlag(19964, 0);
			p1.SetQuestFlag(19965, 0);
			QuestEventEngine.SetPropState(p1, 65464, 7, 0);

			long origExp = p1.TotalExp;
			EvMap synMap = new EvMap();
			EvEvent synEv = new EvEvent { clickID = 1, ubyte1 = 1 };
			EvSub sub = new EvSub { subIndex = 1, words = new ushort[6] { 0, 0, 0, 0, 0, (ushort)(1 << 8) } };
			// dp=1, d1=1, d2=2: 24-bit gold +500 (hi=1, lo=244 -> d4=0xF400, dw1=1) and -200 (hi=-1, lo=56 -> d4=0x3800, dw1=0xFFFF)
			sub.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 1, d1 = 1, d2 = 2, d3 = 0, d4 = (ushort)(244 << 8), dw1 = 1u });
			sub.items.Add(new EvSubSub { subsubIndex = 2, dialogPtr = 1, d1 = 1, d2 = 2, d3 = 0, d4 = (ushort)(56 << 8), dw1 = 0x0000FFFFu });
			// Safe visual no-ops: dp=1 d1=6/7, dp=12, dp=13, dp=14, dp=16 MUST NOT pollute Gold/HP/Inv/PropState/Pet/Skill/Flags/DungeonVars
			sub.items.Add(new EvSubSub { subsubIndex = 3, dialogPtr = 1, d1 = 6, d2 = 1, d3 = 500 });
			sub.items.Add(new EvSubSub { subsubIndex = 4, dialogPtr = 1, d1 = 7, d2 = 1, d3 = 20 });
			sub.items.Add(new EvSubSub { subsubIndex = 5, dialogPtr = 1, d1 = 7, d2 = 14, d3 = 3 });
			sub.items.Add(new EvSubSub { subsubIndex = 6, dialogPtr = 12, d1 = 41001, d2 = 2 });
			sub.items.Add(new EvSubSub { subsubIndex = 7, dialogPtr = 12, d1 = 7, d2 = 0 });
			sub.items.Add(new EvSubSub { subsubIndex = 8, dialogPtr = 13, d1 = 1, d2 = 0, d3 = 5 });
			sub.items.Add(new EvSubSub { subsubIndex = 9, dialogPtr = 13, d1 = 2, d2 = 0 });
			sub.items.Add(new EvSubSub { subsubIndex = 10, dialogPtr = 14, d1 = 11008, d2 = 1, d4 = (ushort)(180 << 8) });
			// dp=15: scene effect cue (type=1, fxId=42)
			sub.items.Add(new EvSubSub { subsubIndex = 11, dialogPtr = 15, d1 = 1, d2 = 42 });
			// dp=16: siege control safe no-op
			sub.items.Add(new EvSubSub { subsubIndex = 12, dialogPtr = 16, d1 = 19965, d2 = 0, d3 = 7 });
			sub.items.Add(new EvSubSub { subsubIndex = 13, dialogPtr = 16, d1 = 9, d2 = 0, d3 = 4 });
			// Trailing dp=5 flag to confirm uninterrupted execution
			sub.items.Add(new EvSubSub { subsubIndex = 14, dialogPtr = 5, d1 = 19964, d2 = 0, d3 = 1 });
			synEv.subs.Add(sub);
			synMap.events[1] = synEv;

			// Separate event for dp=1, d1=1, d2=5 (+300 EXP) so Lv.1 level-up HP refill doesn't mask dp=1,d1=7 HP assertion
			EvEvent synEvExp = new EvEvent { clickID = 2, ubyte1 = 1 };
			EvSub subExp = new EvSub { subIndex = 1, words = new ushort[6] { 0, 0, 0, 0, 0, (ushort)(1 << 8) } };
			subExp.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 1, d1 = 1, d2 = 5, d3 = 1, d4 = 11264, dw1 = 0x1D000001u });
			synEvExp.subs.Add(subExp);
			synMap.events[2] = synEvExp;
			mapsDict[65464] = synMap;

			EvNpc synNpc = new EvNpc { clickId = 1, npcId = 9964 };
			synNpc.ev.Add((byte)1);
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 65464, 1, synNpc), "T164 synthetic Q-02 actions ran cleanly");
			Assert(p1.Gold == 1300u, "T164 dp=1,d1=1,d2=2 updated Gold 1000 + 500 - 200 = 1300 (dp=1,d1=6/7 did not pollute)");
			Assert(p1.CurHP == 10, "T164 dp=1,d1=7 safe no-op did not mutate HP");
			Assert(QuestEventEngine.GetDungeonVar(cid1, 65464, 10014) == 0, "T164 dp=1,d1=7 safe no-op did not pollute DungeonVar");
			Assert(p1.Inv.ContainsItem(41001) && p1.Inv[1].Ammt == 3, "T164 dp=12 safe no-op did not deduct item 41001");
			Assert(QuestEventEngine.GetPropState(p1, 65464, 7) == 0, "T164 dp=12 safe no-op did not corrupt map prop #7 state");
			Assert(pet.Amity == 60 && pet.CurHP == 1, "T164 dp=13 safe no-op did not corrupt pet amity or HP");
			Assert(!p1.HasSkill(11008), "T164 dp=14 gather cooldown mark did not pollute skill table");
			ushort fxType, fxId;
			Assert(QuestEventEngine.TryGetLastSceneEffect(cid1, out fxType, out fxId) && fxType == 1 && fxId == 42,
				"T164 dp=15 recorded scene effect cue (1, 42)");
			Assert(p1.GetQuestFlag(19965) == 0 && QuestEventEngine.GetDungeonVar(cid1, 65464, 9) == 0,
				"T164 dp=16 safe no-op did not pollute quest flag 19965 or DungeonVar 9");
			Assert(p1.GetQuestFlag(19964) == 1, "T164 trailing dp=5 flag 19964=1 executed without stall");

			List<byte[]> outPkts = DrainOutgoingPackets(p1);
			Assert(outPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 26 && b[5] == 4; }), "T164 emitted AC 26,4 gold sync");
			Assert(outPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }), "T164 emitted AC 20,8 unlock");

			EvNpc synNpcExp = new EvNpc { clickId = 2, npcId = 9965 };
			synNpcExp.ev.Add((byte)2);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 65464, 2, synNpcExp), "T164 dp=1,d1=1,d2=5 EXP event ran cleanly");
			Assert(p1.TotalExp == origExp + 300L, "T164 dp=1,d1=1,d2=5 granted +300 EXP");
			Assert(!p1.Inv.ContainsItem(1), "T164 dp=1,d1=1,d2=5 did NOT grant fake ItemID=1");
			DrainOutgoingPackets(p1);

			// w0 == 1 character conditions: gender (w1=8), element (w1=9), equipped item (w1=5), reborn job (w1=10), free slots (w1=0)
			p1.Body = BodyStyle.Small_Female;
			p1.Element = Affinity.Fire;
			p1.Reborn = true;
			p1.Job = RebornJob.Priest;
			EvSub condFemale = new EvSub { words = new ushort[6] { 1, 8, 2, 0, 0, 256 } };
			EvSub condMale = new EvSub { words = new ushort[6] { 1, 8, 1, 0, 0, 256 } };
			EvSub condFire = new EvSub { words = new ushort[6] { 1, 9, (ushort)Affinity.Fire, 0, 0, 256 } };
			EvSub condWater = new EvSub { words = new ushort[6] { 1, 9, (ushort)Affinity.Water, 0, 0, 256 } };
			EvSub condJobPriest = new EvSub { words = new ushort[6] { 1, 10, (ushort)RebornJob.Priest, 0, 0, 256 } };
			EvSub condFreeGe1 = new EvSub { words = new ushort[6] { 1, 0, 0, (ushort)((1 << 8) | 4), 0, 256 } };
			Assert(QuestEventEngine.EvaluateCondition(p1, condFemale), "T164 w0=1,w1=8 female check true");
			Assert(!QuestEventEngine.EvaluateCondition(p1, condMale), "T164 w0=1,w1=8 male check false");
			Assert(QuestEventEngine.EvaluateCondition(p1, condFire), "T164 w0=1,w1=9 Fire element check true");
			Assert(!QuestEventEngine.EvaluateCondition(p1, condWater), "T164 w0=1,w1=9 Water element check false");
			Assert(QuestEventEngine.EvaluateCondition(p1, condJobPriest), "T164 w0=1,w1=10 Priest job check true");
			Assert(QuestEventEngine.EvaluateCondition(p1, condFreeGe1), "T164 w0=1,w1=0 free bag slots >= 1 true");

			// Equipped item check (w0=1, w1=5)
			Item eqItem = new Item(c.ItemDat.GetItemByID(10002));
			EvSub condEq10002 = new EvSub { words = new ushort[6] { 1, 5, 10002, 0, 0, 256 } };
			Assert(!QuestEventEngine.EvaluateCondition(p1, condEq10002), "T164 w0=1,w1=5 equipped 10002 false before wearing");
			p1.Eqs.Wear(eqItem);
			Assert(QuestEventEngine.EvaluateCondition(p1, condEq10002), "T164 w0=1,w1=5 equipped 10002 true after wearing");

			// Pitfall #4 regression guard: Map 12002 click=1 breakable jar (w0==1, w1==3) MUST still evaluate prop state
			EvSub jar12002Intact = new EvSub { words = new ushort[6] { 1, 3, 0, 5, 0, 256 } };
			EvSub jar12002Broken = new EvSub { words = new ushort[6] { 1, 3, 0, (ushort)((1 << 8) | 5), 0, 256 } };
			QuestEventEngine.SetPropState(p1, 12002, 1, 0);
			Assert(QuestEventEngine.EvaluateCondition(p1, jar12002Intact, 12002, true), "T164 Pitfall #4: 12002 click=1 jar intact == 0 true");
			Assert(!QuestEventEngine.EvaluateCondition(p1, jar12002Broken, 12002, true), "T164 Pitfall #4: 12002 click=1 jar broken == 1 false");
			QuestEventEngine.SetPropState(p1, 12002, 1, 1);
			Assert(!QuestEventEngine.EvaluateCondition(p1, jar12002Intact, 12002, true), "T164 Pitfall #4: 12002 click=1 jar intact == 0 false when broken");
			Assert(QuestEventEngine.EvaluateCondition(p1, jar12002Broken, 12002, true), "T164 Pitfall #4: 12002 click=1 jar broken == 1 true when broken");
		}
		finally
		{
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			for (byte eqs = 1; eqs <= 6; eqs++) p1.Eqs[eqs].Clear();
			p1.RemovePetByNpcId(14162, false);
			p1.SetGold((origGold > (uint)int.MaxValue) ? int.MaxValue : (int)origGold);
			p1.Reborn = origReborn;
			p1.Job = origJob;
			p1.Element = origElem;
			p1.Body = origBody;
			p1.CurHP = origHp;
			p1.CurSP = origSp;
			p1.SetQuestFlag(19964, 0);
			p1.SetQuestFlag(19965, 0);
			mapsDict.Remove(65464);
			QuestEventEngine.ClearPlayerState(cid1);
		}
	}

	public static void T165_Quest_R04_RebornCommandJobNumbersMatchEnum(Phase4Ctx c)
	{
		Player p1 = c.P1;
		Player p2 = c.P2;
		Console.WriteLine("[Test 165] R-04: AC02 :reborn 5=Priest / 6=Seer Help Text & Enum Alignment (Pitfall #2 unlocked)");
		bool p1OrigReborn = p1.Reborn;
		RebornJob p1OrigJob = p1.Job;
		bool p2OrigReborn = p2.Reborn;
		RebornJob p2OrigJob = p2.Job;
		try
		{
			p1.Reborn = false;
			p1.Job = RebornJob.none;
			p2.Reborn = false;
			p2.Job = RebornJob.none;

			Network.ActionCodes.AC02 ac02 = new Network.ActionCodes.AC02();
			System.Text.Encoding big5 = System.Text.Encoding.GetEncoding(950);
			Action<Player, string> sendChatCmd = delegate(Player target, string cmd)
			{
				byte[] payload = big5.GetBytes(cmd);
				int bodyLen = 2 + payload.Length;
				byte[] buf = new byte[4 + bodyLen];
				buf[0] = 244; buf[1] = 68;
				buf[2] = (byte)(bodyLen & 0xFF); buf[3] = (byte)((bodyLen >> 8) & 0xFF);
				buf[4] = 2; buf[5] = 2;
				Buffer.BlockCopy(payload, 0, buf, 6, payload.Length);
				RecievePacket rp = new RecievePacket(buf);
				rp.Unpack8();
				ac02.ProcessPkt(target, rp);
			};

			// 1. Help text must map 5=牧師 and 6=先知 (never reversed)
			DrainOutgoingPackets(p1);
			sendChatCmd(p1, ":reborn");
			List<byte[]> helpPkts = DrainOutgoingPackets(p1);
			string helpText = "";
			for (int i = 0; i < helpPkts.Count; i++)
			{
				byte[] b = helpPkts[i];
				if (b.Length > 10 && b[4] == 2 && b[5] == 2)
				{
					helpText = big5.GetString(b, 10, b.Length - 10);
					break;
				}
			}
			Assert(helpText.IndexOf("5=牧師", StringComparison.Ordinal) >= 0 && helpText.IndexOf("6=先知", StringComparison.Ordinal) >= 0,
				"T165 :reborn usage notice lists 5=牧師 and 6=先知");
			Assert(helpText.IndexOf("5=先知", StringComparison.Ordinal) < 0 && helpText.IndexOf("6=牧師", StringComparison.Ordinal) < 0,
				"T165 :reborn usage notice no longer has reversed 5=先知 / 6=牧師");

			// 2. :reborn 5 -> RebornJob.Priest (5); :reborn 6 -> RebornJob.Seer (6) without GMlvl gate
			Assert((byte)RebornJob.Priest == 5 && (byte)RebornJob.Seer == 6, "T165 RebornJob enum values Priest=5, Seer=6");
			DrainOutgoingPackets(p1);
			sendChatCmd(p1, ":reborn 5");
			Assert(p1.Reborn && p1.Job == RebornJob.Priest, "T165 :reborn 5 set RebornJob.Priest");

			DrainOutgoingPackets(p2);
			sendChatCmd(p2, ":reborn 6");
			Assert(p2.Reborn && p2.Job == RebornJob.Seer, "T165 :reborn 6 set RebornJob.Seer");
		}
		finally
		{
			p1.Reborn = p1OrigReborn;
			p1.Job = p1OrigJob;
			p2.Reborn = p2OrigReborn;
			p2.Job = p2OrigJob;
		}
	}

	public static void T178_Quest_Batch1_FullBagRewardGuardAndTentContract(Phase4Ctx c)
	{
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		Console.WriteLine("[Test 178] Batch 1: Quest Full-Bag Reward Guard (F-01) & Tent 2F Space Contract Guard (F-02)");
		FieldInfo fiMaps = typeof(EveEventLoader).GetField("_maps", BindingFlags.NonPublic | BindingFlags.Static);
		Dictionary<ushort, EvMap> mapsDict = (Dictionary<ushort, EvMap>)fiMaps.GetValue(null);
		bool origEnlarged = (p1.Tent != null) && p1.Tent.Enlarged;
		try
		{
			// 178a. [F-01] Full bag (50/50) aborts quest reward branch before deducting material or setting flag
			QuestEventEngine.ClearPlayerState(cid1);
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.SetQuestFlag(19978, 0);

			for (byte s = 1; s <= 49; s++)
			{
				InvItem filler = new InvItem();
				filler.CopyFrom(c.ItemDat.GetItemByID(34163));
				filler.Ammt = 1;
				p1.Inv.AddItem(filler, s, false);
			}
			InvItem mat = new InvItem();
			mat.CopyFrom(c.ItemDat.GetItemByID(41001));
			mat.Ammt = 2;
			p1.Inv.AddItem(mat, 50, false);
			Assert(p1.Inv.FindFirstEmptySlot() == 0, "178a Bag is 50/50 full before quest trigger");

			EvMap synMap = new EvMap();
			EvEvent synEv = new EvEvent { clickID = 1, ubyte1 = 1 };
			EvSub sub = new EvSub { subIndex = 1, words = new ushort[6] { 0, 0, 0, 0, 0, (ushort)(1 << 8) } };
			// Deduct 1x 41001 (dp=1, d1=1, d2=1, d3=41001, d4=-1<<8), give 1x non-stackable 10002, set quest flag 19978=1
			sub.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 1, d1 = 1, d2 = 1, d3 = 41001, d4 = unchecked((ushort)((-1) << 8)) });
			sub.items.Add(new EvSubSub { subsubIndex = 2, dialogPtr = 1, d1 = 1, d2 = 1, d3 = 10002, d4 = 256 });
			sub.items.Add(new EvSubSub { subsubIndex = 3, dialogPtr = 5, d1 = 19978, d2 = 0, d3 = 1 });
			synEv.subs.Add(sub);
			synMap.events[1] = synEv;
			mapsDict[65478] = synMap;

			EvNpc synNpc = new EvNpc { clickId = 1, npcId = 9978 };
			synNpc.ev.Add((byte)1);

			DrainOutgoingPackets(p1);
			QuestEventEngine.StartNpcInteraction(p1, 65478, 1, synNpc);
			List<byte[]> blockedPkts = DrainOutgoingPackets(p1);
			Assert(p1.Inv[50].ItemID == 41001 && p1.Inv[50].Ammt == 2,
				"178a [F-01] Full bag aborted before deducting material 41001");
			Assert(!p1.Inv.ContainsItem(10002) && p1.GetQuestFlag(19978) == 0,
				"178a [F-01] Full bag did not grant 10002 or advance quest flag 19978");
			Assert(blockedPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }),
				"178a [F-01] Full bag emitted AC 20,8 dialog unlock");
			Assert(blockedPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 2 && b[5] == 2; }),
				"178a [F-01] Full bag emitted chat notice");

			// Free enough slots for 1x2 weapon (10002 -> slots 1 & 6) + bonus star (30025 -> slot 2) and retry -> succeeds cleanly
			p1.Inv[1].Clear();
			p1.Inv[6].Clear();
			p1.Inv[2].Clear();
			DrainOutgoingPackets(p1);
			QuestEventEngine.StartNpcInteraction(p1, 65478, 1, synNpc);
			DrainOutgoingPackets(p1);
			Assert(p1.Inv[50].ItemID == 41001 && p1.Inv[50].Ammt == 1
				&& p1.Inv.ContainsItem(10002) && p1.GetQuestFlag(19978) == 1,
				"178a [F-01] After freeing 1 slot, quest deducted material, granted 10002, and set flag 19978=1");

			// 178b. [F-02] Tent 2F enlargement (AC 65,12,1) requires and consumes 34133 or 34148
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			GenericMap gm12000 = new GenericMap(12000);
			gm12000.Warp_In(TeleportType.Login, p1, new Game.Maps.WarpData { DstMap = 12000, DstX_Axis = 1200, DstY_Axis = 1200 }, 0);
			p1.Tent.Open();
			gm12000.onEnterTent(cid1, p1);
			p1.Tent.SetEnlarged(false);
			Wonderland_Private_Server.ActionCodes.AC65 ac65 = new Wonderland_Private_Server.ActionCodes.AC65();

			DrainOutgoingPackets(p1);
			{
				RecievePacket rpNoContract = new RecievePacket(new byte[] { 244, 68, 3, 0, 65, 12, 1 });
				rpNoContract.Unpack8();
				ac65.ProcessPkt(p1, rpNoContract);
			}
			List<byte[]> noContractPkts = DrainOutgoingPackets(p1);
			Assert(!p1.Tent.Enlarged, "178b [F-02] Rejected tent 2F enlargement without 34133/34148");
			Assert(noContractPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }),
				"178b [F-02] Missing space contract emitted AC 20,8 unlock");
			Assert(noContractPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 2 && b[5] == 2; }),
				"178b [F-02] Missing space contract emitted chat notice");

			// Provide 34148 (空間合約) -> consumes 1 and enlarges tent
			p1.Inv.AddItem((ushort)34148, 1);
			Assert(p1.Inv.ContainsItem(34148), "178b Added 34148 space contract");
			DrainOutgoingPackets(p1);
			{
				RecievePacket rpWithContract = new RecievePacket(new byte[] { 244, 68, 3, 0, 65, 12, 1 });
				rpWithContract.Unpack8();
				ac65.ProcessPkt(p1, rpWithContract);
			}
			List<byte[]> withContractPkts = DrainOutgoingPackets(p1);
			Assert(p1.Tent.Enlarged && !p1.Inv.ContainsItem(34148),
				"178b [F-02] Consumed 1x 34148 and enabled Tent.Enlarged");
			Assert(withContractPkts.Exists(delegate(byte[] b) { return b.Length >= 8 && b[4] == 65 && b[5] == 12 && b[6] == 3 && b[7] == 0; }) &&
				withContractPkts.Exists(delegate(byte[] b) { return b.Length >= 8 && b[4] == 65 && b[5] == 12 && b[6] == 3 && b[7] == 1; }),
				"178b [F-02] Emitted 4B S->C AC 65,12 (3,0)/(3,1) after consuming 34148");
		}
		finally
		{
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.SetQuestFlag(19978, 0);
			mapsDict.Remove(65478);
			QuestEventEngine.ClearPlayerState(cid1);
			if (p1.Tent != null) p1.Tent.SetEnlarged(origEnlarged);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T193_Quest_ForwardChainAndQuizFallthrough(Phase4Ctx c)
	{
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		Console.WriteLine("  [T193] QuestEventEngine forward chaining (晚餐事件 艾密 SUB#9->10 / SUB#16->21 & quiz wrong-choice fallthrough)...");

		try
		{
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.SetQuestFlag(12018, 0);
			p1.SetQuestFlag(12019, 0);
			p1.SetQuestFlag(12042, 0);
			p1.SetQuestFlag(12043, 0);
			QuestEventEngine.ClearPlayerState(cid1);

			GenericMap gm12000 = new GenericMap(12000);
			gm12000.Warp_In(TeleportType.Login, p1, new Game.Maps.WarpData { DstMap = 12000, DstX_Axis = 1700, DstY_Axis = 730 }, 0);
			EvNpc npcDor = EveEventLoader.GetNpc(12000, 12);
			EvNpc npcAmy = EveEventLoader.GetNpc(12000, 11);
			Assert(npcDor != null && npcAmy != null, "193 Loaded map 12000 NPCs 多爾(12) and 艾密(11)");

			// 1. 多爾 (map 12000 click=12 ev=14): accept choice (1, 30) sets 12018=1 (SUB#3) and MUST chain forward to SUB#5 dialog 20228
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 12000, 12, npcDor), "193a Started 多爾 (click=12)");
			Assert(QuestEventEngine.OnDialogNext(p1), "193a EventLock AC 20,7 ACK");
			for (int step = 0; step < 5; step++) QuestEventEngine.OnDialogNext(p1);
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.OnMenuChoice(p1, 30), "193a Picked Yes (30) on 多爾 menu");
			List<byte[]> dorPkts = DrainOutgoingPackets(p1);
			Assert(p1.GetQuestFlag(12018) == 1, "193a 多爾 set quest flag 12018=1");
			Assert(dorPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 1; }),
				"193a 多爾 SUB#3 chained forward to SUB#5 dialog instead of silent unlock");
			QuestEventEngine.OnDialogNext(p1);
			QuestEventEngine.ClearSession(cid1);

			// 2. 艾密 (map 12000 click=11 ev=16): clicking with 12018=1 hits SUB#9 (clear 12042) and MUST chain forward to SUB#10 (NOT stall on SUB#9!)
			p1.SetQuestFlag(12042, 2); // stale quiz score before retry
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 12000, 11, npcAmy), "193b Started 艾密 (click=11)");
			Assert(QuestEventEngine.OnDialogNext(p1), "193b EventLock AC 20,7 ACK");
			List<byte[]> amyStartPkts = DrainOutgoingPackets(p1);
			Assert(p1.GetQuestFlag(12042) == 0, "193b SUB#9 reset stale quiz score 12042 to 0");
			Assert(amyStartPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 1; }),
				"193b SUB#9 chained forward into SUB#10 dialog (no silent lock)");

			// Advance 4 intro dialogs of SUB#10 -> sets 12042=1 and opens menu group 10
			for (int step = 0; step < 4; step++) QuestEventEngine.OnDialogNext(p1);
			Assert(p1.GetQuestFlag(12042) == 1, "193b SUB#10 incremented 12042 to 1 before menu 10");

			// 2a. Wrong answers path: Q1=30 (wrong) -> client sends automatic AC 20,6 menu-transition ACK -> Q2=30 (unlisted choice in group 11) -> MUST fall through to SUB#17 (fail dialog 20339), NOT silent 20,8
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.OnMenuChoice(p1, 30), "193c Picked wrong Q1 choice 30 -> opens menu 11");
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.OnDialogNext(p1), "193c Automatic client AC 20,6 between menu 10 and menu 11 is absorbed cleanly");
			Assert(!DrainOutgoingPackets(p1).Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }),
				"193c Menu-transition AC 20,6 did NOT emit premature AC 20,8");
			Assert(QuestEventEngine.OnMenuChoice(p1, 30), "193c Picked unlisted wrong Q2 choice 30 -> falls through to SUB#17");
			List<byte[]> wrongPkts = DrainOutgoingPackets(p1);
			Assert(wrongPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 1; }),
				"193c Unlisted wrong Q2 choice fell through to SUB#17 fail dialog");
			Assert(!p1.Inv.ContainsItem(30028) && p1.GetQuestFlag(12018) == 1,
				"193c Wrong answers did not grant 山椒(30028) or advance 12018");
			QuestEventEngine.OnDialogNext(p1);
			QuestEventEngine.ClearSession(cid1);

			// 2b. Correct answers path: click 艾密 -> SUB#9->SUB#10 -> Q1=31 (12042=2) -> automatic AC 20,6 ACK -> Q2=31 (SUB#16: 12042=3) -> MUST chain forward to SUB#21 (NOT back to SUB#9!)
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 12000, 11, npcAmy), "193d Restarted 艾密 for correct-answer pass");
			Assert(QuestEventEngine.OnDialogNext(p1), "193d EventLock AC 20,7 ACK");
			for (int step = 0; step < 4; step++) QuestEventEngine.OnDialogNext(p1);
			Assert(QuestEventEngine.OnMenuChoice(p1, 31), "193d Picked correct Q1 choice 31");
			Assert(p1.GetQuestFlag(12042) == 2, "193d Q1 correct incremented 12042 to 2");
			Assert(QuestEventEngine.OnDialogNext(p1), "193d Automatic client AC 20,6 between menu 10 and menu 11 absorbed cleanly");
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.OnMenuChoice(p1, 31), "193d Picked correct Q2 choice 31 (SUB#16 -> SUB#21)");
			List<byte[]> winPkts = DrainOutgoingPackets(p1);
			Assert(winPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 1; }),
				"193d SUB#16 chained forward to SUB#21 success dialog");
			// Absorb menu-close AC 20,6, then finish SUB#21 dialog -> grants 山椒(30028), clears 12042, sets 12043=1 and 12018=2
			Assert(QuestEventEngine.OnDialogNext(p1), "193d Automatic client AC 20,6 after Q2 choice absorbed cleanly");
			QuestEventEngine.OnDialogNext(p1);
			Assert(p1.Inv.ContainsItem(30028), "193d SUB#21 granted 山椒 (30028)");
			Assert(p1.GetQuestFlag(12018) == 2 && p1.GetQuestFlag(12043) == 1 && p1.GetQuestFlag(12042) == 0,
				"193d SUB#21 advanced 12018->2, set 12043=1, cleared 12042=0");

			// 2c. Close/Cancel button (choice=40) on menu 11 MUST unlock cleanly without triggering SUB#17 fail dialog
			p1.SetQuestFlag(12018, 1);
			p1.SetQuestFlag(12043, 0);
			p1.SetQuestFlag(12042, 0);
			QuestEventEngine.ClearSession(cid1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 12000, 11, npcAmy), "193e Started 艾密 for cancel(40) test");
			Assert(QuestEventEngine.OnDialogNext(p1), "193e EventLock AC 20,7 ACK");
			for (int step = 0; step < 4; step++) QuestEventEngine.OnDialogNext(p1);
			Assert(QuestEventEngine.OnMenuChoice(p1, 30), "193e Opened menu 11");
			Assert(QuestEventEngine.OnDialogNext(p1), "193e Absorbed menu-transition AC 20,6");
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.OnMenuChoice(p1, 40), "193e Clicked Close(40) on menu 11");
			List<byte[]> cancelPkts = DrainOutgoingPackets(p1);
			Assert(cancelPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; })
				&& !cancelPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 1; }),
				"193e Close(40) unlocked cleanly without triggering SUB#17 fail dialog");
		}
		finally
		{
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.SetQuestFlag(12018, 0);
			p1.SetQuestFlag(12019, 0);
			p1.SetQuestFlag(12042, 0);
			p1.SetQuestFlag(12043, 0);
			QuestEventEngine.ClearPlayerState(cid1);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T200_Quest_CompareOp4AndMap12000DinnerTurnIn(Phase4Ctx c)
	{
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		Console.WriteLine("[Test 200] eve.Emg CompareOp (op=4 >=, op=6 !=) & Map 12000 Dinner Quest (30028 山椒) Turn-in");
		try
		{
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.SetQuestFlag(12018, 2);
			p1.SetQuestFlag(12019, 0);
			QuestEventEngine.ClearPlayerState(cid1);
			p1.CurMap = new GenericMap(12000);

			// 1. Direct operator truth table for item count (op=4 is >=, op=6 is !=)
			EvSub itemGe1 = new EvSub { words = new ushort[6] { 1, 1, 30028, (ushort)((1 << 8) | 4), 0, 256 } }; // 260
			EvSub flagNeq1 = new EvSub { words = new ushort[6] { 12018, 1, 1, (ushort)((1 << 8) | 6), 0, 256 } };
			EvSub flagNeq2 = new EvSub { words = new ushort[6] { 12018, 1, 1, (ushort)((2 << 8) | 6), 0, 256 } };
			Assert(!QuestEventEngine.EvaluateCondition(p1, itemGe1), "200a item 30028 count=0 fails op=4 (>= 1)");
			Assert(QuestEventEngine.EvaluateCondition(p1, flagNeq1), "200a flag 12018=2 passes op=6 (!= 1)");
			Assert(!QuestEventEngine.EvaluateCondition(p1, flagNeq2), "200a flag 12018=2 fails op=6 (!= 2)");

			// 2. Give exactly 1x 30028 愛蜜的山椒 -> op=4 (>= 1) MUST match!
			Assert(p1.Inv.AddItem((ushort)30028, 1) == 1, "200b Added 1x 30028 愛蜜的山椒");
			Assert(QuestEventEngine.EvaluateCondition(p1, itemGe1), "200b item 30028 count=1 passes op=4 (>= 1)");

			// 3. Real Map 12000 click=12 (多爾, ev=[14,52,53]) MUST pick ev=14 SUB#10 (NOT fallback ev=53)
			EvNpc npcDole = EveEventLoader.GetNpc(12000, 12);
			Assert(npcDole != null, "200c Loaded Map 12000 click=12 多爾");
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 12000, 12, npcDole), "200c Started 多爾 turn-in dialog");
			Assert(QuestEventEngine.OnDialogNext(p1), "200c EventLock AC 20,7 ACK");
			// SUB#10 has 6 dialog steps (20233..20238) then removes 30028, grants 34076, clears 12018, sets 12019=1
			for (int step = 0; step < 6; step++)
			{
				QuestEventEngine.OnDialogNext(p1);
			}
			Assert(!p1.Inv.ContainsItem(30028), "200d 多爾 consumed 30028 愛蜜的山椒");
			Assert(p1.Inv.ContainsItem(34076), "200d 多爾 granted quest reward 34076");
			Assert(p1.GetQuestFlag(12018) == 0 && p1.GetQuestFlag(12019) == 1,
				"200d 多爾 cleared flag 12018=0 and set flag 12019=1");

			// 4. Vehicle (1,4) op=6 (!= hasVeh)
			EvSub vehNotOwned = new EvSub { words = new ushort[6] { 1, 4, 48017, 6, 0, 256 } };
			EvSub vehOwned = new EvSub { words = new ushort[6] { 1, 4, 48017, 5, 0, 256 } };
			Assert(QuestEventEngine.EvaluateCondition(p1, vehNotOwned), "200e veh(1,4) op=6 true when vehicle not owned");
			Assert(!QuestEventEngine.EvaluateCondition(p1, vehOwned), "200e veh(1,4) op=5 false when vehicle not owned");
			p1.Inv.AddItem((ushort)48017, 1);
			Assert(!QuestEventEngine.EvaluateCondition(p1, vehNotOwned), "200e veh(1,4) op=6 false when vehicle owned");
			Assert(QuestEventEngine.EvaluateCondition(p1, vehOwned), "200e veh(1,4) op=5 true when vehicle owned");
		}
		finally
		{
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.SetQuestFlag(12018, 0);
			p1.SetQuestFlag(12019, 0);
			QuestEventEngine.ClearPlayerState(cid1);
			DrainOutgoingPackets(p1);
		}
	}


	public static void T201_Quest_EveActionAuditFixes(Phase4Ctx c)
	{
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		Console.WriteLine("[Test 201] eve.Emg Action Audit Fixes (dp=1 d1=1 d2=2/5/6/7, dp=1 d1=10, dp=3 d1=3/4, dp=5 d2=3, dp=11 vs dp=14, dp=17/18/10 + map 30000)");
		FieldInfo fiMaps = typeof(EveEventLoader).GetField("_maps", BindingFlags.NonPublic | BindingFlags.Static);
		Dictionary<ushort, EvMap> mapsDict = (Dictionary<ushort, EvMap>)fiMaps.GetValue(null);
		uint origGold = p1.Gold;
		try
		{
			QuestEventEngine.ClearPlayerState(cid1);
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();

			// 201a. DecodeSigned24 empirical vectors from 1,107-map eve.Emg audit
			Assert(QuestEventEngine.DecodeSigned24(53248, 0x01FFFF8Au) == -30000, "201a DecodeSigned24 10005 EV#2 == -30000");
			Assert(QuestEventEngine.DecodeSigned24(3072, 0x02FFFFFEu) == -500, "201a DecodeSigned24 10080 EV#9 == -500");
			Assert(QuestEventEngine.DecodeSigned24(49152, 0x16FFF0BDu) == -1000000, "201a DecodeSigned24 12150 EV#54 == -1000000");
			Assert(QuestEventEngine.DecodeSigned24(11264, 0x1D000001u) == 300, "201a DecodeSigned24 11003 EV#43 == +300");
			Assert(QuestEventEngine.DecodeSigned24(51200, 0x01000000u) == 200, "201a DecodeSigned24 11044 EV#3 == +200");
			Assert(QuestEventEngine.DecodeSigned24(59392, 0x01000003u) == 1000, "201a DecodeSigned24 11048 EV#3 == +1000");

			// Fill all 50 bag slots to verify d2=2 (Gold) & d2=5 (EXP) are NOT blocked by CollectPendingRewardItems
			for (byte s = 1; s <= 50; s++)
			{
				InvItem filler = new InvItem();
				filler.CopyFrom(c.ItemDat.GetItemByID(34163));
				filler.Ammt = 1;
				p1.Inv.AddItem(filler, s, false);
			}
			Assert(p1.Inv.FindFirstEmptySlot() == 0, "201b Bag is 50/50 full");

			EvMap synMap = new EvMap();

			// ev=1: dp=1,d1=1 with d2=2 (gold -30000, +1000, -500) and d2=5 (EXP +1000)
			EvEvent ev1 = new EvEvent { clickID = 1, ubyte1 = 1 };
			EvSub sub1 = new EvSub { subIndex = 1, words = new ushort[6] { 0, 0, 0, 0, 0, (ushort)(1 << 8) } };
			sub1.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 1, d1 = 1, d2 = 2, d3 = 0, d4 = 53248, dw1 = 0x01FFFF8Au }); // -30000
			sub1.items.Add(new EvSubSub { subsubIndex = 2, dialogPtr = 1, d1 = 1, d2 = 2, d3 = 0, d4 = 59392, dw1 = 0x01000003u }); // +1000
			sub1.items.Add(new EvSubSub { subsubIndex = 3, dialogPtr = 1, d1 = 1, d2 = 2, d3 = 0, d4 = 3072, dw1 = 0x02FFFFFEu });  // -500
			sub1.items.Add(new EvSubSub { subsubIndex = 4, dialogPtr = 1, d1 = 1, d2 = 5, d3 = 1, d4 = 59392, dw1 = 0x01000003u }); // EXP +1000
			ev1.subs.Add(sub1);
			synMap.events[1] = ev1;

			// ev=11: dp=1,d1=1,d2=6 (gather resType=3) tested in its own branch with free bag space
			EvEvent ev11 = new EvEvent { clickID = 11, ubyte1 = 1 };
			EvSub sub11 = new EvSub { subIndex = 1, words = new ushort[6] { 0, 0, 0, 0, 0, (ushort)(1 << 8) } };
			sub11.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 1, d1 = 1, d2 = 6, d3 = 3, d4 = 256 });
			ev11.subs.Add(sub11);
			synMap.events[11] = ev11;

			// ev=2: dp=1,d1=1,d2=2 large deduct -1,000,000 clamps gold safely to 0
			EvEvent ev2 = new EvEvent { clickID = 2, ubyte1 = 1 };
			EvSub sub2 = new EvSub { subIndex = 1, words = new ushort[6] { 0, 0, 0, 0, 0, (ushort)(1 << 8) } };
			sub2.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 1, d1 = 1, d2 = 2, d3 = 0, d4 = 49152, dw1 = 0x16FFF0BDu }); // -1000000
			ev2.subs.Add(sub2);
			synMap.events[2] = ev2;

			// ev=3: dp=1,d1=1,d2=7 real item grant (+2x 30028) & ev=4: d2=7 deduct (-1x 30028)
			EvEvent ev3 = new EvEvent { clickID = 3, ubyte1 = 1 };
			EvSub sub3 = new EvSub { subIndex = 1, words = new ushort[6] { 0, 0, 0, 0, 0, (ushort)(1 << 8) } };
			sub3.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 1, d1 = 1, d2 = 7, d3 = 30028, d4 = (ushort)(2 << 8) });
			ev3.subs.Add(sub3);
			synMap.events[3] = ev3;

			EvEvent ev4 = new EvEvent { clickID = 4, ubyte1 = 1 };
			EvSub sub4 = new EvSub { subIndex = 1, words = new ushort[6] { 0, 0, 0, 0, 0, (ushort)(1 << 8) } };
			sub4.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 1, d1 = 1, d2 = 7, d3 = 30028, d4 = unchecked((ushort)((-1) << 8)) });
			ev4.subs.Add(sub4);
			synMap.events[4] = ev4;

			// ev=5: dp=1,d1=10 equipment grant (10002) with full-bag guard
			EvEvent ev5 = new EvEvent { clickID = 5, ubyte1 = 1 };
			EvSub sub5 = new EvSub { subIndex = 1, words = new ushort[6] { 0, 0, 0, 0, 0, (ushort)(1 << 8) } };
			sub5.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 1, d1 = 10, d2 = 10002, d4 = 256 });
			ev5.subs.Add(sub5);
			synMap.events[5] = ev5;

			// ev=6 & ev=7: dp=3,d1=3 join (30178 魚人) & dp=3,d1=4 leave (30178)
			EvEvent ev6 = new EvEvent { clickID = 6, ubyte1 = 1 };
			EvSub sub6 = new EvSub { subIndex = 1, words = new ushort[6] { 0, 0, 0, 0, 0, (ushort)(1 << 8) } };
			sub6.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 3, d1 = 3, d2 = 30178 });
			ev6.subs.Add(sub6);
			synMap.events[6] = ev6;

			EvEvent ev7 = new EvEvent { clickID = 7, ubyte1 = 1 };
			EvSub sub7 = new EvSub { subIndex = 1, words = new ushort[6] { 0, 0, 0, 0, 0, (ushort)(1 << 8) } };
			sub7.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 3, d1 = 4, d2 = 30178 });
			ev7.subs.Add(sub7);
			synMap.events[7] = ev7;

			// ev=8: dp=5,d2=3 8-bit puzzle mask (flag 10040 bits 1..8 -> 255) & ev=9 clear bit 3 -> 251
			EvEvent ev8 = new EvEvent { clickID = 8, ubyte1 = 1 };
			EvSub sub8 = new EvSub { subIndex = 1, words = new ushort[6] { 0, 0, 0, 0, 0, (ushort)(1 << 8) } };
			for (byte bit = 1; bit <= 8; bit++)
			{
				sub8.items.Add(new EvSubSub { subsubIndex = bit, dialogPtr = 5, d1 = 10040, d2 = 3, d3 = bit, d4 = 256 });
			}
			ev8.subs.Add(sub8);
			synMap.events[8] = ev8;

			EvEvent ev9 = new EvEvent { clickID = 9, ubyte1 = 1 };
			EvSub sub9 = new EvSub { subIndex = 1, words = new ushort[6] { 0, 0, 0, 0, 0, (ushort)(1 << 8) } };
			sub9.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 5, d1 = 10040, d2 = 3, d3 = 3, d4 = 0 });
			ev9.subs.Add(sub9);
			synMap.events[9] = ev9;

			// ev=10: dp=11 GiveSkill (15993 釣魚術) vs dp=14 GatherCooldownMark (11008)
			EvEvent ev10 = new EvEvent { clickID = 10, ubyte1 = 1 };
			EvSub sub10 = new EvSub { subIndex = 1, words = new ushort[6] { 0, 0, 0, 0, 0, (ushort)(1 << 8) } };
			sub10.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 11, d1 = 15993, d2 = 1, d3 = 0, d4 = 256 });
			sub10.items.Add(new EvSubSub { subsubIndex = 2, dialogPtr = 14, d1 = 11008, d2 = 1, d3 = 0, d4 = (ushort)(180 << 8) });
			ev10.subs.Add(sub10);
			synMap.events[10] = ev10;

			mapsDict[65499] = synMap;

			// Run ev=1 with full bag: Gold 50000 - 30000 + 1000 - 500 = 20500, EXP +1000, no fake ItemID=1 or ItemID=3
			p1.SetGold(50000);
			long expBefore = p1.TotalExp;
			EvNpc npc1 = new EvNpc { clickId = 1, npcId = 9901 }; npc1.ev.Add((byte)1);
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 65499, 1, npc1), "201b ev=1 ran cleanly even with 50/50 full bag");
			Assert(p1.Gold == 20500u, "201b dp=1,d1=1,d2=2 updated Gold 50000 - 30000 + 1000 - 500 = 20500");
			Assert(p1.TotalExp == expBefore + 1000L, "201b dp=1,d1=1,d2=5 granted +1000 EXP");
			Assert(!p1.Inv.ContainsItem(1) && !p1.Inv.ContainsItem(3), "201b d2=5 & d2=6 did not grant fake ItemID=1 or ItemID=3");
			List<byte[]> ev1Pkts = DrainOutgoingPackets(p1);
			Assert(ev1Pkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 26 && b[5] == 4; }), "201b d2=2 emitted AC 26,4 gold sync");
			Assert(ev1Pkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 8 && b[5] == 1; }), "201b d2=5 emitted AC 8,1 exp/stat sync");

			// Run ev=2: -1,000,000 gold clamps safely to 0
			EvNpc npc2 = new EvNpc { clickId = 2, npcId = 9902 }; npc2.ev.Add((byte)2);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 65499, 2, npc2), "201b ev=2 ran cleanly");
			Assert(p1.Gold == 0u, "201b dp=1,d1=1,d2=2 -1,000,000 clamped gold safely to 0");

			// Run ev=3 (d2=7 grant 2x 30028) & ev=5 (dp=1,d1=10 grant 10002): blocked on full bag, succeed after freeing slots
			EvNpc npc3 = new EvNpc { clickId = 3, npcId = 9903 }; npc3.ev.Add((byte)3);
			EvNpc npc4 = new EvNpc { clickId = 4, npcId = 9904 }; npc4.ev.Add((byte)4);
			EvNpc npc5 = new EvNpc { clickId = 5, npcId = 9905 }; npc5.ev.Add((byte)5);
			QuestEventEngine.StartNpcInteraction(p1, 65499, 3, npc3);
			Assert(!p1.Inv.ContainsItem(30028), "201c dp=1,d1=1,d2=7 blocked when bag is 50/50 full");
			QuestEventEngine.StartNpcInteraction(p1, 65499, 5, npc5);
			Assert(!p1.Inv.ContainsItem(10002), "201d dp=1,d1=10 blocked when bag is 50/50 full");

			p1.Inv[1].Clear();
			p1.Inv[6].Clear();
			p1.Inv[2].Clear();
			QuestEventEngine.StartNpcInteraction(p1, 65499, 3, npc3);
			Assert(p1.Inv.ContainsItem(30028), "201c dp=1,d1=1,d2=7 granted 30028 after freeing bag slot");
			QuestEventEngine.StartNpcInteraction(p1, 65499, 4, npc4);
			int rem30028 = 0;
			for (byte s = 1; s <= 50; s++) if (p1.Inv[s].ItemID == 30028) rem30028 += p1.Inv[s].Ammt;
			Assert(rem30028 == 1, "201c dp=1,d1=1,d2=7 deducted 1x 30028 (2 -> 1)");

			QuestEventEngine.StartNpcInteraction(p1, 65499, 5, npc5);
			Assert(p1.Inv.ContainsItem(10002), "201d dp=1,d1=10 granted equipment 10002 after freeing slots");

			// Run ev=11: dp=1,d1=1,d2=6 (gather resType=3) with free bag space grants real gather material, not fake ItemID=3
			p1.Inv[3].Clear();
			EvNpc npc11 = new EvNpc { clickId = 11, npcId = 9911 }; npc11.ev.Add((byte)11);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 65499, 11, npc11), "201d ev=11 dp=1,d1=1,d2=6 ran cleanly with free bag slot");
			Assert(!p1.Inv.ContainsItem(3), "201d dp=1,d1=1,d2=6 did not grant fake ItemID=3");

			// Run ev=6 & ev=7: dp=3 d1=3 join & d1=4 leave (30178 魚人)
			EvNpc npc6 = new EvNpc { clickId = 6, npcId = 9906 }; npc6.ev.Add((byte)6);
			EvNpc npc7 = new EvNpc { clickId = 7, npcId = 9907 }; npc7.ev.Add((byte)7);
			Assert(!p1.HasPet(30178), "201e player does not have 30178 initially");
			QuestEventEngine.StartNpcInteraction(p1, 65499, 6, npc6);
			Assert(p1.HasPet(30178), "201e dp=3,d1=3 added companion 30178 (魚人)");
			QuestEventEngine.StartNpcInteraction(p1, 65499, 7, npc7);
			Assert(!p1.HasPet(30178), "201e dp=3,d1=4 removed companion 30178 (魚人)");

			// Run ev=8 & ev=9: dp=5,d2=3 8-bit bitmask -> 255, clear bit 3 -> 251
			p1.SetQuestFlag(10040, 0);
			EvNpc npc8 = new EvNpc { clickId = 8, npcId = 9908 }; npc8.ev.Add((byte)8);
			EvNpc npc9 = new EvNpc { clickId = 9, npcId = 9909 }; npc9.ev.Add((byte)9);
			QuestEventEngine.StartNpcInteraction(p1, 65499, 8, npc8);
			Assert(p1.GetQuestFlag(10040) == 255, "201f dp=5,d2=3 bits 1..8 combined to 255 (0xFF)");
			EvSub condPuzzleDone = new EvSub { words = new ushort[6] { 10040, 1, 0, (ushort)((255 << 8) | 5), 0, 256 } };
			Assert(QuestEventEngine.EvaluateCondition(p1, condPuzzleDone), "201f flag 10040 == 255 condition satisfied");
			QuestEventEngine.StartNpcInteraction(p1, 65499, 9, npc9);
			Assert(p1.GetQuestFlag(10040) == 251, "201f dp=5,d2=3 clearing bit 3 produced 251 (0xFB)");

			// Run ev=10: dp=11 grants skill 15993 (釣魚術), dp=14 does NOT grant fake skill 11008
			EvNpc npc10 = new EvNpc { clickId = 10, npcId = 9910 }; npc10.ev.Add((byte)10);
			DrainOutgoingPackets(p1);
			QuestEventEngine.StartNpcInteraction(p1, 65499, 10, npc10);
			Assert(p1.HasSkill(15993), "201g dp=11 granted real Skill.dat skill 15993 (釣魚術)");
			Assert(!p1.HasSkill(11008), "201g dp=14 gather cooldown mark 11008 did NOT pollute skill table");

			// 201h. Dungeon map 30000 flow: var 3 (0 -> 15), var 1 (0 -> 1), dp=18 meta, dp=10 d1=6 exit clears vars
			EvMap dngMap = new EvMap();
			EvEvent dngEv = new EvEvent { clickID = 1, ubyte1 = 1 };
			EvSub dngSub = new EvSub { subIndex = 1, words = new ushort[6] { 0, 0, 0, 0, 0, (ushort)(1 << 8) } };
			dngSub.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 18, d1 = 1, d2 = 3, d3 = 17001, d4 = (ushort)(15 << 8) });
			dngSub.items.Add(new EvSubSub { subsubIndex = 2, dialogPtr = 17, d1 = 3, d2 = 1, d4 = (ushort)(15 << 8) });
			dngSub.items.Add(new EvSubSub { subsubIndex = 3, dialogPtr = 17, d1 = 1, d2 = 1, d4 = 256 });
			dngEv.subs.Add(dngSub);
			dngMap.events[1] = dngEv;

			EvEvent dngExitEv = new EvEvent { clickID = 2, ubyte1 = 1 };
			EvSub dngExitSub = new EvSub { subIndex = 1, words = new ushort[6] { 0, 0, 0, 0, 0, (ushort)(1 << 8) } };
			dngExitSub.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 10, d1 = 6, d2 = 0 });
			dngExitEv.subs.Add(dngExitSub);
			dngMap.events[2] = dngExitEv;

			EvMap origMap30000 = null;
			bool hadMap30000 = mapsDict.TryGetValue(30000, out origMap30000);
			try
			{
				mapsDict[30000] = dngMap;
				QuestEventEngine.ClearDungeonVars(cid1);

				EvSub var3Lt15 = new EvSub { words = new ushort[6] { 3, 1, 0, 3841, 0, 256 } }; // (15<<8)|1 (< 15)
				EvSub var3Ge15 = new EvSub { words = new ushort[6] { 3, 1, 0, 3844, 0, 256 } }; // (15<<8)|4 (>= 15)
				EvSub var1Eq0 = new EvSub { words = new ushort[6] { 1, 1, 0, 5, 0, 256 } };     // (0<<8)|5 (== 0)
				EvSub var1Eq1 = new EvSub { words = new ushort[6] { 1, 1, 0, 261, 0, 256 } };   // (1<<8)|5 (== 1)

				Assert(QuestEventEngine.EvaluateCondition(p1, var3Lt15, 30000, true), "201h map 30000 initial var3=0 < 15 true");
				Assert(!QuestEventEngine.EvaluateCondition(p1, var3Ge15, 30000, true), "201h map 30000 initial var3=0 >= 15 false");
				Assert(QuestEventEngine.EvaluateCondition(p1, var1Eq0, 30000, true), "201h map 30000 initial var1=0 == 0 true");
				Assert(!QuestEventEngine.EvaluateCondition(p1, var1Eq1, 30000, true), "201h map 30000 initial var1=0 == 1 false");

				EvNpc dngNpc = new EvNpc { clickId = 1, npcId = 9911 }; dngNpc.ev.Add((byte)1);
				Assert(QuestEventEngine.StartNpcInteraction(p1, 30000, 1, dngNpc), "201h ran map 30000 dp=18 + dp=17 actions");
				Assert(QuestEventEngine.GetDungeonVar(cid1, 30000, 3) == 15, "201h map 30000 var3 incremented to 15");
				Assert(QuestEventEngine.GetDungeonVar(cid1, 30000, 1) == 1, "201h map 30000 var1 incremented to 1");
				Assert(!QuestEventEngine.EvaluateCondition(p1, var3Lt15, 30000, true), "201h map 30000 var3=15 < 15 false");
				Assert(QuestEventEngine.EvaluateCondition(p1, var3Ge15, 30000, true), "201h map 30000 var3=15 >= 15 true");
				Assert(!QuestEventEngine.EvaluateCondition(p1, var1Eq0, 30000, true), "201h map 30000 var1=1 == 0 false");
				Assert(QuestEventEngine.EvaluateCondition(p1, var1Eq1, 30000, true), "201h map 30000 var1=1 == 1 true");

				EvNpc dngExitNpc = new EvNpc { clickId = 2, npcId = 9912 }; dngExitNpc.ev.Add((byte)2);
				Assert(QuestEventEngine.StartNpcInteraction(p1, 30000, 2, dngExitNpc), "201h ran map 30000 dp=10 d1=6 exit");
				Assert(QuestEventEngine.GetDungeonVar(cid1, 30000, 3) == 0 && QuestEventEngine.GetDungeonVar(cid1, 30000, 1) == 0,
					"201h dp=10 d1=6 on map 30000 cleared dungeon vars");
			}
			finally
			{
				if (hadMap30000) mapsDict[30000] = origMap30000;
				else mapsDict.Remove(30000);
			}
		}
		finally
		{
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.RemovePetByNpcId(30178, false);
			p1.SetGold((origGold > (uint)int.MaxValue) ? int.MaxValue : (int)origGold);
			p1.SetQuestFlag(10040, 0);
			mapsDict.Remove(65499);
			QuestEventEngine.ClearPlayerState(cid1);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T202_Quest_GatheringTransformAndShrineLottery(Phase4Ctx c)
	{
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		Console.WriteLine("[Test 202] Gathering 30 Nodes (dp=1,d1=1,d2=6 + dp=14), Transform AC 5,5 (dp=12/Riceball/:untransform), Shrine Lottery (dp=1,d1=8) & OpenShop d1=19/26");
		FieldInfo fiMaps = typeof(EveEventLoader).GetField("_maps", BindingFlags.NonPublic | BindingFlags.Static);
		Dictionary<ushort, EvMap> mapsDict = (Dictionary<ushort, EvMap>)fiMaps.GetValue(null);
		int prevMaxCd = QuestEventEngine.MaxGatherCooldownMinutes;
		try
		{
			QuestEventEngine.ClearPlayerState(cid1);
			QuestEventEngine.MaxGatherCooldownMinutes = 5;
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();

			// 202a. Gathering point flow matching 11026 EV#4 (sub=1 cooldown dialog, sub=2 gather + dp=14 mark 11014)
			EvMap synMap = new EvMap();
			EvEvent evGather = new EvEvent { clickID = 1, ubyte1 = 1 };
			EvSub subCd = new EvSub { subIndex = 1, words = new ushort[6] { 11014, 1, 0, 0, 0, (ushort)(1 << 8) } };
			subCd.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 1, d1 = 2, d2 = 50061 });
			EvSub subMine = new EvSub { subIndex = 2, words = new ushort[6] { 11014, 2, 0, 0, 0, (ushort)(1 << 8) } };
			subMine.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 1, d1 = 1, d2 = 1, d3 = 0 });
			subMine.items[0].d2 = 6; subMine.items[0].d3 = 5; subMine.items[0].d4 = 256;
			subMine.items.Add(new EvSubSub { subsubIndex = 2, dialogPtr = 14, d1 = 11014, d2 = 1, d3 = 0, d4 = (ushort)(180 << 8) });
			evGather.subs.Add(subCd);
			evGather.subs.Add(subMine);
			synMap.events[1] = evGather;

			// ev=2: dp=12 transform (d1=2,d2=14531) & ev=3: dp=12 untransform (d1=3)
			EvEvent evTr = new EvEvent { clickID = 2, ubyte1 = 1 };
			EvSub subTr = new EvSub { subIndex = 1, words = new ushort[6] { 0, 0, 0, 0, 0, (ushort)(1 << 8) } };
			subTr.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 12, d1 = 2, d2 = 14531 });
			evTr.subs.Add(subTr);
			synMap.events[2] = evTr;

			EvEvent evUntr = new EvEvent { clickID = 3, ubyte1 = 1 };
			EvSub subUntr = new EvSub { subIndex = 1, words = new ushort[6] { 0, 0, 0, 0, 0, (ushort)(1 << 8) } };
			subUntr.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 12, d1 = 3, d2 = 0 });
			evUntr.subs.Add(subUntr);
			synMap.events[3] = evUntr;

			// ev=4: Shrine lottery pool (3 consecutive dp=1,d1=8,d2=1 items)
			EvEvent evLot = new EvEvent { clickID = 4, ubyte1 = 1 };
			EvSub subLot = new EvSub { subIndex = 1, words = new ushort[6] { 0, 0, 0, 0, 0, (ushort)(1 << 8) } };
			subLot.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 1, d1 = 8, d2 = 1, d3 = 30028 });
			subLot.items.Add(new EvSubSub { subsubIndex = 2, dialogPtr = 1, d1 = 8, d2 = 1, d3 = 30063 });
			subLot.items.Add(new EvSubSub { subsubIndex = 3, dialogPtr = 1, d1 = 8, d2 = 1, d3 = 32162 });
			evLot.subs.Add(subLot);
			synMap.events[4] = evLot;

			mapsDict[65498] = synMap;

			EvNpc npcGather = new EvNpc { clickId = 1, npcId = 9921 }; npcGather.ev.Add((byte)1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 65498, 1, npcGather), "202a First gather succeeded");
			Assert(QuestEventEngine.IsGatherCooldownActive(cid1, 11014), "202a Mark 11014 cooldown became active after dp=14");
			Assert(!p1.HasSkill(11014), "202a dp=14 did NOT teach fake skill 11014");

			ushort[] tier1Ores = new ushort[] { 42008, 42038, 42024, 42028 };
			int oreTotal = 0;
			for (int i = 0; i < tier1Ores.Length; i++)
			{
				for (byte s = 1; s <= 50; s++)
				{
					if (p1.Inv[s].ItemID == tier1Ores[i]) oreTotal += p1.Inv[s].Ammt;
				}
			}
			Assert(oreTotal >= 1 && oreTotal <= 2, "202a First gather without mining skill granted 1..2 tier-1 ore (got " + oreTotal + ")");

			// Second click hits cooldown branch (50061) and grants no additional ore
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 65498, 1, npcGather), "202a Second gather during cooldown ran cleanly");
			int oreAfterCd = 0;
			for (int i = 0; i < tier1Ores.Length; i++)
			{
				for (byte s = 1; s <= 50; s++)
				{
					if (p1.Inv[s].ItemID == tier1Ores[i]) oreAfterCd += p1.Inv[s].Ammt;
				}
			}
			Assert(oreAfterCd == oreTotal, "202a Second gather during cooldown did not grant extra ore");

			// Clear cooldown + learn 15985 Mining Lv5 -> bonus yield (>= 3)
			QuestEventEngine.ClearGatherCooldowns(cid1);
			Assert(!QuestEventEngine.IsGatherCooldownActive(cid1, 11014), "202a ClearGatherCooldowns cleared 11014");
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.SetSkill(15985, 5, false);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 65498, 1, npcGather), "202a Gather with Mining Lv5 succeeded");
			int oreWithSkill = 0;
			for (int i = 0; i < tier1Ores.Length; i++)
			{
				for (byte s = 1; s <= 50; s++)
				{
					if (p1.Inv[s].ItemID == tier1Ores[i]) oreWithSkill += p1.Inv[s].Ammt;
				}
			}
			Assert(oreWithSkill >= 3 && oreWithSkill <= 5, "202a Mining Lv5 boosted gather yield to 3..5 (got " + oreWithSkill + ")");

			// All 8 resource types resolve valid Item.dat items
			for (ushort rt = 1; rt <= 8; rt++)
			{
				ushort sk;
				ushort[] pool = QuestEventEngine.ResolveGatherPool(rt, 1, out sk);
				Assert(pool != null && pool.Length > 0 && sk > 0, "202a resType=" + rt + " has non-empty pool and skillId");
				for (int pi = 0; pi < pool.Length; pi++)
				{
					Assert(ItemDatLoader.Get(pool[pi]) != null, "202a resType=" + rt + " item " + pool[pi] + " exists in Item.dat");
				}
			}

			// 202b. Character true transform S->C AC 5,5 (dp=12, riceball 34202, AC02 :untransform/:解除變身)
			EvNpc npcTr = new EvNpc { clickId = 2, npcId = 9922 }; npcTr.ev.Add((byte)2);
			EvNpc npcUntr = new EvNpc { clickId = 3, npcId = 9923 }; npcUntr.ev.Add((byte)3);
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 65498, 2, npcTr), "202b dp=12 d1=2 d2=14531 ran cleanly");
			Assert(p1.TransformNpcId == 14531, "202b p1.TransformNpcId set to 14531");
			List<byte[]> trPkts = DrainOutgoingPackets(p1);
			Assert(trPkts.Exists(delegate(byte[] b)
			{
				if (b.Length != 12 || b[4] != 5 || b[5] != 5) return false;
				uint pktCid = (uint)(b[6] | (b[7] << 8) | (b[8] << 16) | (b[9] << 24));
				ushort pktNpc = (ushort)(b[10] | (b[11] << 8));
				return pktCid == cid1 && pktNpc == 14531;
			}), "202b dp=12 emitted 8B payload AC 5,5 (charId, 14531)");

			Assert(QuestEventEngine.StartNpcInteraction(p1, 65498, 3, npcUntr), "202b dp=12 d1=3 ran cleanly");
			Assert(p1.TransformNpcId == 0, "202b dp=12 d1=3 cleared p1.TransformNpcId to 0");
			List<byte[]> untrPkts = DrainOutgoingPackets(p1);
			Assert(untrPkts.Exists(delegate(byte[] b)
			{
				if (b.Length != 12 || b[4] != 5 || b[5] != 5) return false;
				ushort pktNpc = (ushort)(b[10] | (b[11] << 8));
				return pktNpc == 0;
			}), "202b dp=12 d1=3 emitted AC 5,5 (charId, 0)");

			// Transform riceball 34202
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.Inv.AddItem((ushort)34202, 1);
			ItemPriceInfo rbInfo = ItemDatLoader.Get(34202);
			ushort expectedRbNpc = (rbInfo != null) ? rbInfo.ExclusiveNpcID : (ushort)0;
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(1, 0, 1);
			Assert(p1.TransformNpcId == expectedRbNpc && expectedRbNpc > 0, "202b 34202 riceball set TransformNpcId=" + expectedRbNpc);
			List<byte[]> rbTrPkts = DrainOutgoingPackets(p1);
			Assert(rbTrPkts.Exists(delegate(byte[] b) { return b.Length == 12 && b[4] == 5 && b[5] == 5; }),
				"202b 34202 riceball emitted AC 5,5");

			// AC02 :解除變身 restores TransformNpcId == 0 with GMlvl == 0
			Network.ActionCodes.AC02 ac02 = new Network.ActionCodes.AC02();
			System.Text.Encoding big5 = System.Text.Encoding.GetEncoding(950);
			byte[] cmdBytes = big5.GetBytes(":解除變身");
			byte[] cmdBuf = new byte[4 + 2 + cmdBytes.Length];
			cmdBuf[0] = 244; cmdBuf[1] = 68;
			cmdBuf[2] = (byte)((2 + cmdBytes.Length) & 0xFF); cmdBuf[3] = (byte)(((2 + cmdBytes.Length) >> 8) & 0xFF);
			cmdBuf[4] = 2; cmdBuf[5] = 2;
			Buffer.BlockCopy(cmdBytes, 0, cmdBuf, 6, cmdBytes.Length);
			RecievePacket cmdRp = new RecievePacket(cmdBuf);
			cmdRp.Unpack8();
			DrainOutgoingPackets(p1);
			ac02.ProcessPkt(p1, cmdRp);
			Assert(p1.TransformNpcId == 0, "202b AC02 :解除變身 cleared TransformNpcId to 0");
			List<byte[]> cmdUntrPkts = DrainOutgoingPackets(p1);
			Assert(cmdUntrPkts.Exists(delegate(byte[] b)
			{
				return b.Length == 12 && b[4] == 5 && b[5] == 5 && b[10] == 0 && b[11] == 0;
			}), "202b AC02 :解除變身 emitted AC 5,5 (charId, 0)");

			// 202c. Shrine lottery pool (dp=1,d1=8,d2=1) & OpenShop d1=19/26
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			EvNpc npcLot = new EvNpc { clickId = 4, npcId = 9924 }; npcLot.ev.Add((byte)4);
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 65498, 4, npcLot), "202c Shrine lottery ran cleanly");
			int lotCount = 0;
			for (byte s = 1; s <= 50; s++)
			{
				if (p1.Inv[s].ItemID != 0) lotCount += p1.Inv[s].Ammt;
			}
			Assert(lotCount == 1, "202c Shrine lottery granted exactly 1 random prize out of 3-item pool (got " + lotCount + ")");
			List<byte[]> lotPkts = DrainOutgoingPackets(p1);
			Assert(lotPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }),
				"202c Shrine lottery unlocked client with AC 20,8");

			// Full bag lottery safety
			for (byte s = 1; s <= 50; s++)
			{
				if (p1.Inv[s].ItemID == 0)
				{
					InvItem filler = new InvItem();
					filler.CopyFrom(c.ItemDat.GetItemByID(34163));
					filler.Ammt = 1;
					p1.Inv.AddItem(filler, s, false);
				}
			}
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 65498, 4, npcLot), "202c Full-bag shrine lottery did not crash");
			List<byte[]> lotFullPkts = DrainOutgoingPackets(p1);
			Assert(lotFullPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }),
				"202c Full-bag shrine lottery emitted AC 20,8 unlock");

			// OpenShop d1=19 & d1=26 (AC20.OpenShop is internal)
			DrainOutgoingPackets(p1);
			MethodInfo openShopMi = typeof(Wonderland_Private_Server.ActionCodes.AC20).GetMethod("OpenShop", BindingFlags.NonPublic | BindingFlags.Static);
			Assert(openShopMi != null, "202c Found AC20.OpenShop via reflection");
			openShopMi.Invoke(null, new object[] { p1, new EvSubSub { dialogPtr = 7, d1 = 19 } });
			openShopMi.Invoke(null, new object[] { p1, new EvSubSub { dialogPtr = 7, d1 = 26 } });
			List<byte[]> shopPkts = DrainOutgoingPackets(p1);
			int unlockCount = 0;
			for (int i = 0; i < shopPkts.Count; i++)
			{
				if (shopPkts[i].Length >= 6 && shopPkts[i][4] == 20 && shopPkts[i][5] == 8) unlockCount++;
			}
			Assert(unlockCount == 2, "202c OpenShop d1=19 and d1=26 each emitted AC 20,8 unlock");
		}
		finally
		{
			QuestEventEngine.MaxGatherCooldownMinutes = prevMaxCd;
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.SetTransformNpc(0, false);
			mapsDict.Remove(65498);
			QuestEventEngine.ClearPlayerState(cid1);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T208_AuditPlanB_GatherFullBagAC80SyncRebornRefreshAndMiniGameCleanup(Phase4Ctx c)
	{
		Console.WriteLine("[Test 208] Plan B Audit Fixes: [B-01] RandomPool Full-Bag Guard, [B-02] AC80 Send8_1, [B-03] Rebirth Refresh Order, [B-04] MiniGame Cleanup");
		Player p1 = c.P1;
		uint cid1 = c.Cid1;

		FieldInfo fiMaps = typeof(EveEventLoader).GetField("_maps", BindingFlags.Static | BindingFlags.NonPublic);
		Assert(fiMaps != null, "208 Found EveEventLoader._maps");
		Dictionary<ushort, EvMap> mapsDict = (Dictionary<ushort, EvMap>)fiMaps.GetValue(null);
		Assert(mapsDict != null, "208 EveEventLoader._maps loaded");

		UserDataBase udb = new UserDataBase();
		TestEnv.ConfigureDb(udb);
		Type cGlobalType = typeof(Wonderland_Private_Server.ActionCodes.AC75).Assembly.GetType("System.cGlobal");
		FieldInfo fiUdb = cGlobalType.GetField("gUserDataBase", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
		object prevUdb = fiUdb.GetValue(null);
		FieldInfo fiUa = typeof(Player).GetField("m_useracc", BindingFlags.Instance | BindingFlags.NonPublic);
		object prevUa = fiUa.GetValue(p1);
		byte prevSlot = p1.Slot;
		long prevExp = p1.TotalExp;
		uint prevGold = p1.Gold;
		const ushort testMapId = 65497;

		try
		{
			// =========================================================================
			// [B-01] Full-bag pre-check for gather (dp=1,d1=1,d2=6) & shrine lottery (dp=1,d1=8,d2=1)
			// =========================================================================
			QuestEventEngine.ClearPlayerState(cid1);
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			for (byte s = 1; s <= 50; s++)
			{
				InvItem filler = new InvItem();
				filler.CopyFrom(c.ItemDat.GetItemByID(34163));
				filler.Ammt = 1;
				p1.Inv.AddItem(filler, s, false);
			}
			Assert(p1.Inv.FindFirstEmptySlot() == 0, "208a Bag is 50/50 full");

			EvMap synMap = new EvMap();

			// ev=1: gather (dp=1,d1=1,d2=6) followed by dp=14 cooldown (11020)
			EvEvent evGather = new EvEvent { clickID = 1, ubyte1 = 1 };
			EvSub subGather = new EvSub { subIndex = 1, words = new ushort[6] { 0, 0, 0, 0, 0, (ushort)(1 << 8) } };
			subGather.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 1, d1 = 1, d2 = 6, d3 = 1, d4 = 256 });
			subGather.items.Add(new EvSubSub { subsubIndex = 2, dialogPtr = 14, d1 = 11020, d2 = 1, d3 = 0, d4 = (ushort)(180 << 8) });
			evGather.subs.Add(subGather);
			synMap.events[1] = evGather;

			// ev=2: deduct 500 gold (dp=1,d1=1,d2=2) followed by shrine lottery (dp=1,d1=8,d2=1)
			EvEvent evLottery = new EvEvent { clickID = 2, ubyte1 = 1 };
			EvSub subLottery = new EvSub { subIndex = 1, words = new ushort[6] { 0, 0, 0, 0, 0, (ushort)(1 << 8) } };
			subLottery.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 1, d1 = 1, d2 = 2, d3 = 0, d4 = 3072, dw1 = 0x02FFFFFEu }); // -500 gold
			subLottery.items.Add(new EvSubSub { subsubIndex = 2, dialogPtr = 1, d1 = 8, d2 = 1, d3 = 30028, d4 = 0 });
			subLottery.items.Add(new EvSubSub { subsubIndex = 3, dialogPtr = 1, d1 = 8, d2 = 1, d3 = 30029, d4 = 0 });
			evLottery.subs.Add(subLottery);
			synMap.events[2] = evLottery;

			mapsDict[testMapId] = synMap;

			EvNpc npcGather = new EvNpc { clickId = 1, npcId = 9951 }; npcGather.ev.Add((byte)1);
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, testMapId, 1, npcGather), "208a Full-bag gather returned cleanly");
			List<byte[]> gatherFullPkts = DrainOutgoingPackets(p1);
			Assert(gatherFullPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }),
				"208a Full-bag gather emitted AC 20,8 unlock");
			Assert(!QuestEventEngine.IsGatherCooldownActive(cid1, 11020),
				"208a Full-bag gather aborted before writing dp=14 cooldown 11020");

			p1.SetGold(10000);
			EvNpc npcLottery = new EvNpc { clickId = 2, npcId = 9952 }; npcLottery.ev.Add((byte)2);
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, testMapId, 2, npcLottery), "208a Full-bag shrine lottery returned cleanly");
			List<byte[]> lotFullPkts = DrainOutgoingPackets(p1);
			Assert(lotFullPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }),
				"208a Full-bag shrine lottery emitted AC 20,8 unlock");
			Assert(p1.Gold == 10000u, "208a Full-bag shrine lottery aborted before deducting 500 gold (still 10000)");

			// =========================================================================
			// [B-02] AC80,2 player level-up emits AC 8,1 immediate sync packet & Level +1
			// =========================================================================
			fiUdb.SetValue(null, udb);
			uint testUid = 0u;
			string[] udOut = null;
			udb.GetUserData("phase4_mall_test", "pw", out testUid, out udOut);
			udb.UpdateUser(testUid, null, 200);
			User ua = new User();
			ua.DataBaseID = testUid;
			ua.UserName = "phase4_mall_test";
			ua.IM = 200;
			fiUa.SetValue(p1, ua);
			p1.Slot = 1;

			byte reb = BitConverter.GetBytes(p1.Reborn)[0];
			long expToLv10 = 6L;
			for (int lv = 1; lv < 10; lv++) expToLv10 += p1.CalcMaxExp(reb, lv);
			p1.TotalExp = expToLv10;
			Assert(p1.Level == 10, "208b Player initialized to Lv.10");

			MethodInfo miOpenShop = typeof(Wonderland_Private_Server.ActionCodes.AC20).GetMethod("OpenShop", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
			Assert(miOpenShop != null, "208b Found AC20.OpenShop");
			miOpenShop.Invoke(null, new object[] { p1, new EvSubSub { dialogPtr = 7, d1 = 21 } });
			DrainOutgoingPackets(p1);

			Wonderland_Private_Server.ActionCodes.AC80 ac80 = new Wonderland_Private_Server.ActionCodes.AC80();
			RecievePacket upConfirm = new RecievePacket(new byte[] { 244, 68, 2, 0, 80, 2 });
			upConfirm.Unpack8();
			ac80.ProcessPkt(p1, upConfirm);
			List<byte[]> upOut = DrainOutgoingPackets(p1);
			Assert(p1.Level == 11, "208b AC80,2 leveled player from Lv.10 to Lv.11");
			Assert(upOut.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 8 && b[5] == 1; }),
				"208b AC80,2 emitted AC 8,1 immediate level/stat sync packet");
			Wonderland_Private_Server.ActionCodes.AC80.CleanupPlayer(p1.CharID);
			fiUa.SetValue(p1, prevUa);
			p1.Slot = prevSlot;

			// =========================================================================
			// [B-03] Rebirth pill (34421) refreshes active pet with AC 15,2 before AC 15,1
			// =========================================================================
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			for (byte ps = 1; ps <= 4; ps++) { if (p1.GetPet(ps) != null) p1.RemovePet(ps, false); }

			PetData impLoca = PetHelper.CreateByNpcId(17999);
			Assert(impLoca != null && p1.AddPet(impLoca, false), "208c Added 17999 Imperial Loca");
			byte locaSlot = impLoca.Slot;
			p1.SetActivePet(locaSlot, false);
			p1.Inv.AddItem((ushort)34421, 1);
			byte pillSlot = 0;
			for (byte s = 1; s <= 50; s++) { if (p1.Inv[s].ItemID == 34421) { pillSlot = s; break; } }
			Assert(pillSlot > 0, "208c Found 34421 in bag");

			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(pillSlot, 0, 1);
			List<byte[]> rebOut = DrainOutgoingPackets(p1);
			int idxRemove = -1;
			int idxAdd = -1;
			for (int i = 0; i < rebOut.Count; i++)
			{
				byte[] b = rebOut[i];
				if (b == null) continue;
				if (idxRemove < 0 && b.Length >= 11 && b[4] == 15 && b[5] == 2 && b[10] == locaSlot)
				{
					idxRemove = i;
				}
				if (idxAdd < 0 && b.Length >= 12 && b[4] == 15 && b[5] == 1 && (ushort)(b[10] | (b[11] << 8)) == 31082)
				{
					idxAdd = i;
				}
			}
			Assert(idxRemove >= 0 && idxAdd >= 0 && idxRemove < idxAdd,
				string.Format("208c Rebirth pill emitted AC 15,2 (idx={0}) strictly before AC 15,1 (idx={1})", idxRemove, idxAdd));

			// =========================================================================
			// [B-04] WorldServer.CleanupPlayerSession clears AC57 & AC71 mini-game sessions
			// =========================================================================
			Type ac57Type = typeof(Wonderland_Private_Server.ActionCodes.AC57);
			Type ac71Type = typeof(Wonderland_Private_Server.ActionCodes.AC71);
			MethodInfo miTrack = ac57Type.GetMethod("TrackMiniGameOpen", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
			MethodInfo miHas57 = ac57Type.GetMethod("HasActiveMiniGame", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
			MethodInfo miHas71 = ac71Type.GetMethod("HasActiveFlipCardSession", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
			FieldInfo fiFlipDict = ac71Type.GetField("_flipSessions", BindingFlags.Static | BindingFlags.NonPublic);
			Type flipSessType = ac71Type.GetNestedType("FlipCardSession", BindingFlags.NonPublic | BindingFlags.Public);
			Assert(miTrack != null && miHas57 != null && miHas71 != null && fiFlipDict != null && flipSessType != null,
				"208d Resolved AC57/AC71 mini-game state reflection handles");

			miTrack.Invoke(null, new object[] { cid1, (byte)1 });
			object flipDictObj = fiFlipDict.GetValue(null);
			object flipSessObj = Activator.CreateInstance(flipSessType);
			PropertyInfo piIndexer = flipDictObj.GetType().GetProperty("Item");
			piIndexer.SetValue(flipDictObj, flipSessObj, new object[] { cid1 });

			object[] has57ArgsBefore = new object[] { cid1, (byte)0 };
			bool active57Before = (bool)miHas57.Invoke(null, has57ArgsBefore);
			bool active71Before = (bool)miHas71.Invoke(null, new object[] { cid1 });
			Assert(active57Before && active71Before, "208d AC57 active mini-game and AC71 flip session populated before cleanup");

			WorldServer.CleanupPlayerSession(p1, false, false);

			object[] has57ArgsAfter = new object[] { cid1, (byte)0 };
			bool active57After = (bool)miHas57.Invoke(null, has57ArgsAfter);
			bool active71After = (bool)miHas71.Invoke(null, new object[] { cid1 });
			Assert(!active57After && !active71After, "208d WorldServer.CleanupPlayerSession cleared both AC57 and AC71 sessions");
		}
		finally
		{
			mapsDict.Remove(testMapId);
			fiUdb.SetValue(null, prevUdb);
			fiUa.SetValue(p1, prevUa);
			p1.Slot = prevSlot;
			p1.TotalExp = prevExp;
			p1.SetGold((int)prevGold);
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			for (byte ps = 1; ps <= 4; ps++) { if (p1.GetPet(ps) != null) p1.RemovePet(ps, false); }
			Wonderland_Private_Server.ActionCodes.AC80.CleanupPlayer(cid1);
			MethodInfo miClear57 = typeof(Wonderland_Private_Server.ActionCodes.AC57).GetMethod("ClearActiveMiniGame", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
			if (miClear57 != null) miClear57.Invoke(null, new object[] { cid1 });
			QuestEventEngine.ClearPlayerState(cid1);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T209_Quest_MiniGame_RabbitAndAllTypes(Phase4Ctx c)
	{
		Console.WriteLine("--- T209: Quest Mini-Game (AC 57 / dp=9 d1=1..5) Rabbit & All Types ---");
		Player p1 = c.P1;
		uint cid1 = c.Cid1;

		Wonderland_Private_Server.ActionCodes.AC57 ac57 = new Wonderland_Private_Server.ActionCodes.AC57();
		Type ac57Type = typeof(Wonderland_Private_Server.ActionCodes.AC57);
		MethodInfo miTrack = ac57Type.GetMethod("TrackMiniGameOpen", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
		MethodInfo miClear = ac57Type.GetMethod("ClearActiveMiniGame", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
		Assert(miTrack != null && miClear != null, "T209 Resolved AC57 reflection handles");

		Func<byte[], bool, RecievePacket> makePkt = delegate(byte[] body, bool unpackAc)
		{
			byte[] rawPkt = new byte[4 + body.Length];
			rawPkt[0] = 244; rawPkt[1] = 68;
			rawPkt[2] = (byte)(body.Length & 0xFF);
			rawPkt[3] = (byte)((body.Length >> 8) & 0xFF);
			Buffer.BlockCopy(body, 0, rawPkt, 4, body.Length);
			RecievePacket rp = new RecievePacket(rawPkt);
			if (unpackAc && body.Length > 0) rp.Unpack8();
			return rp;
		};

		Func<ushort, int> countItem = delegate(ushort itemId)
		{
			int total = 0;
			for (byte s = 1; s <= 50; s++)
			{
				InvItem it = p1.Inv[s];
				if (it != null && it.ItemID == itemId && it.Ammt > 0)
				{
					total += it.Ammt;
				}
			}
			return total;
		};

		Func<List<byte[]>, byte, byte, byte[]> findPkt = delegate(List<byte[]> pkts, byte ac, byte sub)
		{
			for (int i = 0; i < pkts.Count; i++)
			{
				byte[] b = pkts[i];
				if (b != null && b.Length >= 6 && b[4] == ac && b[5] == sub)
				{
					return b;
				}
			}
			return null;
		};

		Func<List<byte[]>, ushort, bool> hasMenuGroup = delegate(List<byte[]> pkts, ushort groupId)
		{
			for (int i = 0; i < pkts.Count; i++)
			{
				byte[] b = pkts[i];
				if (b != null && b.Length >= 21 && b[4] == 20 && b[5] == 1 && b[10] == 6 && (b[11] == 3 || b[11] == 7) && BitConverter.ToUInt16(b, 19) == groupId)
				{
					return true;
				}
			}
			return false;
		};

		Func<List<byte[]>, bool> hasAnyDialog = delegate(List<byte[]> pkts)
		{
			for (int i = 0; i < pkts.Count; i++)
			{
				byte[] b = pkts[i];
				if (b != null && b.Length >= 21 && b[4] == 20 && b[5] == 1 && (b[11] == 7 || b[11] == 3) && b[10] != 6)
				{
					return true;
				}
			}
			return false;
		};

		Func<List<byte[]>, ushort, bool> hasDialogId = delegate(List<byte[]> pkts, ushort dlgId)
		{
			for (int i = 0; i < pkts.Count; i++)
			{
				byte[] b = pkts[i];
				if (b != null && b.Length >= 21 && b[4] == 20 && b[5] == 1 && (b[11] == 7 || b[11] == 3) && b[10] != 6 && BitConverter.ToUInt16(b, 19) == dlgId)
				{
					return true;
				}
			}
			return false;
		};

		Func<int, List<byte[]>> advanceDialogs = delegate(int maxSteps)
		{
			List<byte[]> collected = new List<byte[]>();
			for (int step = 0; step < maxSteps; step++)
			{
				bool wDlg, wMenu;
				int actIdx;
				if (!QuestEventEngine.GetSessionState(cid1, out wDlg, out wMenu, out actIdx))
				{
					break;
				}
				if (!wDlg || wMenu || QuestEventEngine.IsWaitingMiniGame(cid1))
				{
					break;
				}
				QuestEventEngine.OnDialogNext(p1);
				collected.AddRange(DrainOutgoingPackets(p1));
			}
			return collected;
		};

		try
		{
			// =========================================================================
			// 1. Kelan Village Rabbit (Map 12000 EV#41, click=25, d1=3)
			// =========================================================================
			QuestEventEngine.ClearPlayerState(cid1);
			miClear.Invoke(null, new object[] { cid1 });
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.SetQuestFlag(12048, 0);
			p1.SetQuestFlag(12049, 0);

			EvNpc npcRabbit = EveEventLoader.GetNpc(12000, 25);
			Assert(npcRabbit != null, "T209 Loaded Map 12000 click=25 (Rabbit)");

			// 1a. First click -> menu group=12, no premature reward
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 12000, 25, npcRabbit), "T209 Rabbit first click succeeded");
			List<byte[]> rClick1 = DrainOutgoingPackets(p1);
			rClick1.AddRange(advanceDialogs(10));
			bool wDlg1, wMenu1;
			int actIdx1;
			Assert(QuestEventEngine.GetSessionState(cid1, out wDlg1, out wMenu1, out actIdx1) && wMenu1,
				"T209 Rabbit first click paused at menu");
			Assert(hasMenuGroup(rClick1, 12), "T209 Rabbit first click emitted menu group=12");
			Assert(countItem(32102) == 0 && p1.GetQuestFlag(12049) == 0,
				"T209 Rabbit first click did not grant 32102 or set flag 12049");

			// 1b. Choice 30 -> S->C AC 57,1 (type=3, d2=10000, d3=1), flag 12048=1, WaitingMiniGame=true
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.OnMenuChoice(p1, 30), "T209 Rabbit choice 30 succeeded");
			List<byte[]> rOpen = DrainOutgoingPackets(p1);
			rOpen.AddRange(advanceDialogs(10));
			byte[] open57Rabbit = findPkt(rOpen, 57, 1);
			Assert(open57Rabbit != null && open57Rabbit.Length == 10
				&& open57Rabbit[6] == 3
				&& BitConverter.ToUInt16(open57Rabbit, 7) == 10000
				&& open57Rabbit[9] == 1,
				"T209 Rabbit choice 30 emitted S->C 57,1,3,10000(W),1");
			Assert(p1.GetQuestFlag(12048) == 1 && QuestEventEngine.IsWaitingMiniGame(cid1),
				"T209 Rabbit set flag 12048=1 and entered WaitingMiniGame");
			Assert(countItem(32102) == 0 && p1.GetQuestFlag(12049) == 0,
				"T209 Rabbit open did not grant 32102 or set flag 12049");

			// Guard check: OnDialogNext / OnMenuChoice ignored while WaitingMiniGame
			DrainOutgoingPackets(p1);
			Assert(!QuestEventEngine.OnDialogNext(p1) && !QuestEventEngine.OnMenuChoice(p1, 30),
				"T209 WaitingMiniGame ignored stray OnDialogNext/OnMenuChoice");
			List<byte[]> strayPkts = DrainOutgoingPackets(p1);
			Assert(findPkt(strayPkts, 20, 8) == null && QuestEventEngine.IsWaitingMiniGame(cid1),
				"T209 WaitingMiniGame did not emit premature 20,8 or clear session");

			// 1c. Simulate loss C->S 57,1,0 -> S->C 57,2 + lose dialog (no premature 20,8)
			DrainOutgoingPackets(p1);
			ac57.ProcessPkt(p1, makePkt(new byte[] { 57, 1, 0 }, true));
			List<byte[]> rLose = DrainOutgoingPackets(p1);
			Assert(findPkt(rLose, 57, 2) != null, "T209 Rabbit loss emitted S->C 57,2");
			Assert(hasAnyDialog(rLose) && findPkt(rLose, 20, 8) == null,
				"T209 Rabbit loss emitted defeat dialog without premature 20,8");
			advanceDialogs(10);
			Assert(p1.GetQuestFlag(12049) == 0 && countItem(32102) == 0,
				"T209 Rabbit loss kept flag 12049=0 and 0 carrots");

			// 1d. Click rabbit again after loss -> resets 12048=0 and re-opens menu group=12
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 12000, 25, npcRabbit), "T209 Rabbit retry click succeeded");
			List<byte[]> rRetry = DrainOutgoingPackets(p1);
			rRetry.AddRange(advanceDialogs(10));
			bool wDlgRetry, wMenuRetry;
			int actIdxRetry;
			Assert(p1.GetQuestFlag(12048) == 0
				&& QuestEventEngine.GetSessionState(cid1, out wDlgRetry, out wMenuRetry, out actIdxRetry) && wMenuRetry
				&& hasMenuGroup(rRetry, 12),
				"T209 Rabbit retry reset flag 12048=0 and showed menu group=12");

			// 1e. Choice 30 + win C->S 57,1,1 -> 57,2 + win dialog 20363 -> OnDialogNext grants 32102 x10, 12048=0, 12049=1
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.OnMenuChoice(p1, 30), "T209 Rabbit retry choice 30 succeeded");
			DrainOutgoingPackets(p1);
			advanceDialogs(10);
			Assert(QuestEventEngine.IsWaitingMiniGame(cid1), "T209 Rabbit retry entered WaitingMiniGame");

			DrainOutgoingPackets(p1);
			ac57.ProcessPkt(p1, makePkt(new byte[] { 57, 1, 1 }, true));
			List<byte[]> rWin = DrainOutgoingPackets(p1);
			Assert(findPkt(rWin, 57, 2) != null, "T209 Rabbit win emitted S->C 57,2");
			Assert(hasDialogId(rWin, 20363) && findPkt(rWin, 20, 8) == null,
				"T209 Rabbit win emitted victory dialog 20363 without premature 20,8");
			advanceDialogs(10);
			Assert(countItem(32102) == 10 && p1.GetQuestFlag(12048) == 0 && p1.GetQuestFlag(12049) == 1,
				string.Format("T209 Rabbit win granted 32102 x10 and set 12048=0, 12049=1 (qty={0}, f48={1}, f49={2})",
					countItem(32102), p1.GetQuestFlag(12048), p1.GetQuestFlag(12049)));

			// 1f. Post-win repeat click -> no duplicate 32102, no mini-game reopen
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 12000, 25, npcRabbit), "T209 Rabbit post-win repeat click succeeded");
			List<byte[]> rRepeat = DrainOutgoingPackets(p1);
			rRepeat.AddRange(advanceDialogs(10));
			Assert(findPkt(rRepeat, 57, 1) == null && !QuestEventEngine.IsWaitingMiniGame(cid1),
				"T209 Rabbit post-win click did not reopen mini-game");
			Assert(countItem(32102) == 10 && p1.GetQuestFlag(12049) == 1,
				"T209 Rabbit post-win click did not duplicate 32102 reward");

			// =========================================================================
			// 2. d1=1 (Map 12150 EV#14, click=10) bag-slot guard & 6-byte open packet
			// =========================================================================
			QuestEventEngine.ClearPlayerState(cid1);
			miClear.Invoke(null, new object[] { cid1 });
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.SetQuestFlag(13036, 0);
			p1.SetQuestFlag(13037, 0);

			EvNpc npcMaya = EveEventLoader.GetNpc(12150, 10);
			Assert(npcMaya != null, "T209 Loaded Map 12150 click=10 (Maya Ball)");

			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 12150, 10, npcMaya), "T209 Maya first click succeeded");
			DrainOutgoingPackets(p1);
			advanceDialogs(10);
			bool wDlgMaya, wMenuMaya;
			int actIdxMaya;
			Assert(QuestEventEngine.GetSessionState(cid1, out wDlgMaya, out wMenuMaya, out actIdxMaya) && wMenuMaya
				&& p1.GetQuestFlag(13037) == 0 && !QuestEventEngine.IsWaitingMiniGame(cid1),
				"T209 Maya click with free bag slots routed to menu, not SUB#9 result branch");

			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.OnMenuChoice(p1, 30), "T209 Maya choice 30 succeeded");
			List<byte[]> mOpen = DrainOutgoingPackets(p1);
			mOpen.AddRange(advanceDialogs(10));
			byte[] open57Maya = findPkt(mOpen, 57, 1);
			Assert(open57Maya != null && open57Maya.Length == 11
				&& open57Maya[6] == 1
				&& BitConverter.ToUInt16(open57Maya, 7) == 14605
				&& open57Maya[9] == 1
				&& open57Maya[10] == 0,
				"T209 Maya d1=1 emitted 6-byte body S->C 57,1,1,14605(W),1,0");
			Assert(QuestEventEngine.IsWaitingMiniGame(cid1), "T209 Maya entered WaitingMiniGame");

			DrainOutgoingPackets(p1);
			ac57.ProcessPkt(p1, makePkt(new byte[] { 57, 1, 1 }, true));
			List<byte[]> mWin = DrainOutgoingPackets(p1);
			Assert(findPkt(mWin, 57, 2) != null, "T209 Maya win emitted S->C 57,2");
			advanceDialogs(10);
			Assert(p1.GetQuestFlag(13037) == 1,
				"T209 Maya win set flag 13037=1 (actual=" + p1.GetQuestFlag(13037) + ")");

			// =========================================================================
			// 3a. d1=5 (Map 12000 EV#17, click=3) lose & win (flag 13021)
			// =========================================================================
			QuestEventEngine.ClearPlayerState(cid1);
			miClear.Invoke(null, new object[] { cid1 });
			p1.SetQuestFlag(13020, 0);
			p1.SetQuestFlag(13021, 0);

			EvNpc npcPig = EveEventLoader.GetNpc(12000, 3);
			Assert(npcPig != null, "T209 Loaded Map 12000 click=3 (Dream Pig d1=5)");

			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 12000, 3, npcPig), "T209 Pig click for loss succeeded");
			List<byte[]> pigOpen1 = DrainOutgoingPackets(p1);
			pigOpen1.AddRange(advanceDialogs(10));
			bool wDlgPig1, wMenuPig1;
			int actIdxPig1;
			if (QuestEventEngine.GetSessionState(cid1, out wDlgPig1, out wMenuPig1, out actIdxPig1) && wMenuPig1)
			{
				Assert(QuestEventEngine.OnMenuChoice(p1, 30), "T209 Pig choice 30 succeeded");
				pigOpen1.AddRange(DrainOutgoingPackets(p1));
				pigOpen1.AddRange(advanceDialogs(10));
			}
			byte[] open57Pig1 = findPkt(pigOpen1, 57, 1);
			Assert(open57Pig1 != null && open57Pig1.Length == 10 && open57Pig1[6] == 5 && QuestEventEngine.IsWaitingMiniGame(cid1),
				"T209 Pig emitted S->C 57,1 type=5 and entered WaitingMiniGame");

			DrainOutgoingPackets(p1);
			ac57.ProcessPkt(p1, makePkt(new byte[] { 57, 1, 0 }, true));
			List<byte[]> pigLose = DrainOutgoingPackets(p1);
			Assert(findPkt(pigLose, 57, 2) != null, "T209 Pig loss emitted S->C 57,2");
			advanceDialogs(10);
			Assert(p1.GetQuestFlag(13021) == 0, "T209 Pig loss kept flag 13021=0");

			// Retry & win d1=5
			QuestEventEngine.ClearPlayerState(cid1);
			miClear.Invoke(null, new object[] { cid1 });
			p1.SetQuestFlag(13020, 0);
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 12000, 3, npcPig), "T209 Pig click for win succeeded");
			List<byte[]> pigOpen2 = DrainOutgoingPackets(p1);
			pigOpen2.AddRange(advanceDialogs(10));
			bool wDlgPig2, wMenuPig2;
			int actIdxPig2;
			if (QuestEventEngine.GetSessionState(cid1, out wDlgPig2, out wMenuPig2, out actIdxPig2) && wMenuPig2)
			{
				Assert(QuestEventEngine.OnMenuChoice(p1, 30), "T209 Pig win choice 30 succeeded");
				pigOpen2.AddRange(DrainOutgoingPackets(p1));
				pigOpen2.AddRange(advanceDialogs(10));
			}
			Assert(QuestEventEngine.IsWaitingMiniGame(cid1), "T209 Pig win run entered WaitingMiniGame");
			DrainOutgoingPackets(p1);
			ac57.ProcessPkt(p1, makePkt(new byte[] { 57, 1, 1 }, true));
			List<byte[]> pigWin = DrainOutgoingPackets(p1);
			Assert(findPkt(pigWin, 57, 2) != null, "T209 Pig win emitted S->C 57,2");
			advanceDialogs(10);
			Assert(p1.GetQuestFlag(13021) == 1,
				"T209 Pig win set flag 13021=1 (actual=" + p1.GetQuestFlag(13021) + ")");
			int pigStars = 0;
			for (byte s = 1; s <= 50; s++)
			{
				if (p1.Inv[s] != null && p1.Inv[s].ItemID == 30025) pigStars += p1.Inv[s].Ammt;
			}
			Assert(pigStars >= 1, "T209 Pig win granted 30025 Star x1 (actual=" + pigStars + ")");

			// =========================================================================
			// 3b. ChainBranch after MiniGame win (Map 60002 EV#6, click=12 -> SUB#11)
			// =========================================================================
			QuestEventEngine.ClearPlayerState(cid1);
			miClear.Invoke(null, new object[] { cid1 });
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.SetQuestFlag(11004, 0);
			p1.SetQuestFlag(11005, 0);
			p1.SetQuestFlag(11006, 0);
			p1.SetQuestFlag(11007, 0);

			EvNpc npcMole = EveEventLoader.GetNpc(60002, 12);
			Assert(npcMole != null, "T209 Loaded Map 60002 click=12 (Whack-a-Mole)");

			// Map 60002 click=12 has ev=[18, 6]: first click runs EV#18 (pop-out propState 0->1), second click runs EV#6 (Whack-a-Mole)
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 60002, 12, npcMole), "T209 Mole pop-out click (EV#18) succeeded");
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 60002, 12, npcMole), "T209 Mole mini-game click (EV#6) succeeded");
			List<byte[]> moleOpen = DrainOutgoingPackets(p1);
			moleOpen.AddRange(advanceDialogs(10));
			bool wDlgMole, wMenuMole;
			int actIdxMole;
			if (QuestEventEngine.GetSessionState(cid1, out wDlgMole, out wMenuMole, out actIdxMole) && wMenuMole)
			{
				Assert(QuestEventEngine.OnMenuChoice(p1, 30), "T209 Mole choice 30 succeeded");
				moleOpen.AddRange(DrainOutgoingPackets(p1));
				moleOpen.AddRange(advanceDialogs(10));
			}
			Assert(findPkt(moleOpen, 57, 1) != null && QuestEventEngine.IsWaitingMiniGame(cid1),
				"T209 Mole entered WaitingMiniGame with S->C 57,1");

			DrainOutgoingPackets(p1);
			ac57.ProcessPkt(p1, makePkt(new byte[] { 57, 1, 1 }, true));
			List<byte[]> moleWin = DrainOutgoingPackets(p1);
			Assert(findPkt(moleWin, 57, 2) != null, "T209 Mole win emitted S->C 57,2");
			advanceDialogs(10);
			Assert(countItem(41123) == 5 && p1.GetQuestFlag(11007) == 1,
				string.Format("T209 Mole win chained to SUB#11 granting 41123 x5 and flag 11007=1 (qty={0}, f11007={1})",
					countItem(41123), p1.GetQuestFlag(11007)));

			// =========================================================================
			// 4. Playground machine (d1=8) regression: 57,1,0 -> 57,2 + 20,8
			// =========================================================================
			QuestEventEngine.ClearPlayerState(cid1);
			miClear.Invoke(null, new object[] { cid1 });
			miTrack.Invoke(null, new object[] { cid1, (byte)8 });
			DrainOutgoingPackets(p1);
			ac57.ProcessPkt(p1, makePkt(new byte[] { 57, 1, 0 }, true));
			List<byte[]> pgOut = DrainOutgoingPackets(p1);
			Assert(pgOut.Count == 2
				&& pgOut[0].Length == 6 && pgOut[0][4] == 57 && pgOut[0][5] == 2
				&& pgOut[1].Length == 6 && pgOut[1][4] == 20 && pgOut[1][5] == 8,
				"T209 Playground machine d1=8 close emitted exact S->C 57,2 then 20,8");
		}
		finally
		{
			p1.SetQuestFlag(12048, 0);
			p1.SetQuestFlag(12049, 0);
			p1.SetQuestFlag(13036, 0);
			p1.SetQuestFlag(13037, 0);
			p1.SetQuestFlag(13020, 0);
			p1.SetQuestFlag(13021, 0);
			p1.SetQuestFlag(11004, 0);
			p1.SetQuestFlag(11005, 0);
			p1.SetQuestFlag(11006, 0);
			p1.SetQuestFlag(11007, 0);
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			miClear.Invoke(null, new object[] { cid1 });
			QuestEventEngine.ClearPlayerState(cid1);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T219_Quest_NiseInn2F_W29AndDp10(Phase4Ctx c)
	{
		Console.WriteLine("[Test 219] Nise Inn 2F (map 12052): (2,9,NpcID) Companion Rejoin & dp=10,d1=1 Cutscene Continuation");
		Player p1 = c.P1;
		uint cid1 = c.Cid1;

		try
		{
			QuestEventEngine.ClearPlayerState(cid1);
			p1.SetQuestFlag(13076, 0);
			p1.SetQuestFlag(13077, 1);
			p1.SetQuestFlag(13173, 0);
			p1.RemovePetByNpcId(14081, false);

			// 1. Map 12052 click=4 (Nise 14081, ev=9): when 13076=0, 13077=1, 14081 NOT in party and free slot > 0, matches SUB#5 and rejoins 14081
			EvMap map12052 = EveEventLoader.GetMap(12052);
			Assert(map12052 != null, "219a: Loaded map 12052 from eve.Emg");
			EvNpc niseNpc = null;
			map12052.npcs.TryGetValue(4, out niseNpc);
			Assert(niseNpc != null && niseNpc.npcId == 14081, "219a: Located Nise click=4 (14081) on map 12052");

			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 12052, 4, niseNpc), "219a: Nise click=4 interaction matched branch after leaving party");
			Assert(p1.HasPet(14081), "219a: Nise (14081) successfully rejoined player's party");

			// When 14081 is already in party, ev=9 should NOT match (2,9,14081) or duplicate pet
			int countAfterRejoin = p1.PetCount;
			QuestEventEngine.ClearPlayerState(cid1);
			QuestEventEngine.StartNpcInteraction(p1, 12052, 4, niseNpc);
			Assert(p1.PetCount == countAfterRejoin, "219a: Nise click=4 does not duplicate 14081 while already in party");

			// 2. Map 12052 door click=2 (ev=6 SUB#12): dp=10,d1=1 must NOT open warehouse (AC 29,6) and must continue to dp=8 cutscene
			QuestEventEngine.ClearPlayerState(cid1);
			p1.SetQuestFlag(13076, 1);
			p1.SetQuestFlag(13077, 0);
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartDoorInteraction(p1, 12052, 2), "219b: Map 12052 door click=2 (ev=6 SUB#12) started cleanly");
			List<byte[]> doorPkts = DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.OnDialogNext(p1), "219b: EventLock AC 20,7 ACK");
			doorPkts.AddRange(DrainOutgoingPackets(p1));
			bool openedWarehouse = doorPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 29 && b[5] == 6; });
			bool sentCutscene = doorPkts.Exists(delegate(byte[] b) { return b.Length >= 12 && b[4] == 20 && b[10] == 5; });
			Assert(!openedWarehouse, "219b: dp=10,d1=1 did NOT mistakenly open warehouse (AC 29,6)");
			Assert(sentCutscene, "219b: dp=10,d1=1 continued to [2] dp=8 story cutscene packet");

			// 3. CompanionLeave (dp=3,d1=2) removing slot 1 clears only slot 1 (sparse-slot model: no resync/shift on slot 2)
			QuestEventEngine.ClearPlayerState(cid1);
			p1.RemovePetByNpcId(14081, false);
			p1.RemovePetByNpcId(31148, false);
			PetData niseSlot1 = PetHelper.CreateByNpcId(14081);
			PetData snowSlot2 = PetHelper.CreateByNpcId(31148);
			Assert(niseSlot1 != null && snowSlot2 != null && p1.AddPet(niseSlot1, false) && p1.AddPet(snowSlot2, false),
				"219c: Seeded slot 1=Nise(14081) and slot 2=Snow(31148)");
			FieldInfo fiMaps = typeof(EveEventLoader).GetField("_maps", BindingFlags.NonPublic | BindingFlags.Static);
			Dictionary<ushort, EvMap> mapsDict = (Dictionary<ushort, EvMap>)fiMaps.GetValue(null);
			EvMap leaveMap = new EvMap();
			EvEvent leaveEv = new EvEvent { clickID = 1, ubyte1 = 1 };
			EvSub leaveSub = new EvSub { subIndex = 1, words = new ushort[6] { 0, 0, 0, 0, 0, 256 } };
			leaveSub.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 3, d1 = 2, d2 = 14081 });
			leaveEv.subs.Add(leaveSub);
			leaveMap.events[1] = leaveEv;
			mapsDict[65497] = leaveMap;
			try
			{
				EvNpc leaveNpc = new EvNpc { clickId = 1, npcId = 14081 };
				leaveNpc.ev.Add(1);
				DrainOutgoingPackets(p1);
				Assert(QuestEventEngine.StartNpcInteraction(p1, 65497, 1, leaveNpc), "219c: CompanionLeave event ran");
				List<byte[]> leavePkts = DrainOutgoingPackets(p1);
				int ac15_2Count = 0;
				bool removedSlot1 = false;
				bool removedSlot2 = false;
				bool anyAc15_1 = false;
				for (int li = 0; li < leavePkts.Count; li++)
				{
					byte[] b = leavePkts[li];
					if (b == null || b.Length < 6) continue;
					if (b[4] == 15 && b[5] == 2 && b.Length >= 11)
					{
						ac15_2Count++;
						if (b[10] == 1) removedSlot1 = true;
						if (b[10] == 2) removedSlot2 = true;
					}
					if (b[4] == 15 && b[5] == 1) anyAc15_1 = true;
				}
				Assert(ac15_2Count == 1 && removedSlot1 && !removedSlot2 && !anyAc15_1
					&& p1.PetCount == 1 && p1.GetPet(1) == null && p1.GetPet(2) != null && p1.GetPet(2).NpcID == 31148,
					"219c: CompanionLeave emitted single AC 15,2(slot 1) and left Snow(31148) untouched in slot 2");
			}
			finally
			{
				mapsDict.Remove(65497);
				p1.RemovePetByNpcId(31148, false);
			}
		}
		finally
		{
			p1.SetQuestFlag(13076, 0);
			p1.SetQuestFlag(13077, 0);
			p1.SetQuestFlag(13173, 0);
			p1.RemovePetByNpcId(14081, false);
			QuestEventEngine.ClearPlayerState(cid1);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T225_Quest_MostSpecificBranchSelection_Dick12050(Phase4Ctx c)
	{
		Console.WriteLine("[T225] Quest Most-Specific Branch Selection (Map 12050 Dick ev=46 + Unconditional Fallback)");
		Player p1 = c.P1;
		uint cid1 = c.Cid1;

		EvEvent ev46 = EveEventLoader.GetEvent(12050, 46);
		Assert(ev46 != null, "225a: Map 12050 ev=46 (Dick) loaded from eve.Emg");
		List<QuestEventEngine.EvBranch> branches = QuestEventEngine.ParseBranches(ev46);
		Assert(branches != null && branches.Count >= 6, "225a: ev=46 parsed branches");

		// 1. Accepted quest (flag 15004=1, 15005=0) WITHOUT materials -> selects SUB#1 reminder (2 conditions)
		for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
		p1.SetQuestFlag(15004, 1);
		p1.SetQuestFlag(15005, 0);
		QuestEventEngine.EvBranch noItemsMatch = QuestEventEngine.FindMatchingClickBranch(p1, branches);
		Assert(noItemsMatch != null && noItemsMatch.Head != null && noItemsMatch.Head.subIndex == 1,
			"225b: Without materials, Dick selects SUB#1 reminder (got SUB#" + (noItemsMatch != null && noItemsMatch.Head != null ? noItemsMatch.Head.subIndex.ToString() : "null") + ")");

		// 2. Accepted quest (flag 15004=1, 15005=0) WITH all 5 materials -> selects SUB#7 turn-in (6 conditions > SUB#1's 2)
		Assert(p1.Inv.AddItem(40022, 1) > 0, "225c: Added 40022 x1");
		Assert(p1.Inv.AddItem(40015, 2) > 0, "225c: Added 40015 x2");
		Assert(p1.Inv.AddItem(40014, 2) > 0, "225c: Added 40014 x2");
		Assert(p1.Inv.AddItem(41127, 1) > 0, "225c: Added 41127 x1");
		Assert(p1.Inv.AddItem(43001, 2) > 0, "225c: Added 43001 x2");
		QuestEventEngine.EvBranch withItemsMatch = QuestEventEngine.FindMatchingClickBranch(p1, branches);
		Assert(withItemsMatch != null && withItemsMatch.Head != null && withItemsMatch.Head.subIndex == 7,
			"225c: With all 5 materials, Dick selects SUB#7 turn-in (got SUB#" + (withItemsMatch != null && withItemsMatch.Head != null ? withItemsMatch.Head.subIndex.ToString() : "null") + ")");

		// 3. Stage 2 (flag 15004=2, 15005=0) with free bag slots -> selects SUB#15 reward
		p1.SetQuestFlag(15004, 2);
		QuestEventEngine.EvBranch rewardMatch = QuestEventEngine.FindMatchingClickBranch(p1, branches);
		Assert(rewardMatch != null && rewardMatch.Head != null && rewardMatch.Head.subIndex == 15,
			"225d: Stage 2 with bag space selects SUB#15 reward (got SUB#" + (rewardMatch != null && rewardMatch.Head != null ? rewardMatch.Head.subIndex.ToString() : "null") + ")");

		// 4. Synthetic: unconditional fallback (w0=0, specificity=0) listed BEFORE a 1-condition branch (specificity=1)
		//    must NOT shadow the 1-condition branch when that condition is satisfied.
		EvEvent synEv = new EvEvent { clickID = 1, ubyte1 = 1 };
		EvSub subFallback = new EvSub { subIndex = 1, words = new ushort[6] { 0, 0, 0, 0, 0, 256 } };
		subFallback.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 2, d1 = 1, d2 = 1, d3 = 10001 });
		EvSub subFlag = new EvSub { subIndex = 2, words = new ushort[6] { 15005, 1, 1, 261, 0, 256 } };
		subFlag.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 2, d1 = 1, d2 = 1, d3 = 10002 });
		synEv.subs.Add(subFallback);
		synEv.subs.Add(subFlag);
		List<QuestEventEngine.EvBranch> synBranches = QuestEventEngine.ParseBranches(synEv);

		p1.SetQuestFlag(15005, 0);
		QuestEventEngine.EvBranch synOff = QuestEventEngine.FindMatchingClickBranch(p1, synBranches);
		Assert(synOff != null && synOff.Head.subIndex == 1, "225e: When flag=0, unconditional fallback SUB#1 selected");

		p1.SetQuestFlag(15005, 1);
		QuestEventEngine.EvBranch synOn = QuestEventEngine.FindMatchingClickBranch(p1, synBranches);
		Assert(synOn != null && synOn.Head.subIndex == 2, "225e: When flag=1, 1-condition SUB#2 beats unconditional fallback SUB#1");

		p1.SetQuestFlag(15004, 0);
		p1.SetQuestFlag(15005, 0);
		QuestEventEngine.ClearPlayerState(cid1);
		DrainOutgoingPackets(p1);
	}

	public static void T226_Quest_MatcherEdgeCases(Phase4Ctx c)
	{
		Console.WriteLine("[T226] Quest Matcher Edge Cases (Flag </<=, Pure State Setup, Choice/Battle Specificity, Non-Head Choice, Reflection)");
		Player p1 = c.P1;
		uint cid1 = c.Cid1;

		try
		{
			QuestEventEngine.ClearPlayerState(cid1);
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();

			// (a) Quest flag '<' (op=1) and '<=' (op=3) with target > 0:
			//     curVal == 0 (inactive flag) MUST return false; curVal == 1 MUST return true.
			EvSub flagLtCond = new EvSub { subIndex = 1, words = new ushort[6] { 59901, 1, 0, (ushort)((2 << 8) | 1), 0, 256 } };
			EvSub flagLeCond = new EvSub { subIndex = 2, words = new ushort[6] { 59901, 1, 0, (ushort)((2 << 8) | 3), 0, 256 } };

			p1.SetQuestFlag(59901, 0);
			Assert(!QuestEventEngine.EvaluateCondition(p1, flagLtCond), "226a: flag < 2 returns false when curVal==0");
			Assert(!QuestEventEngine.EvaluateCondition(p1, flagLeCond), "226a: flag <= 2 returns false when curVal==0");

			p1.SetQuestFlag(59901, 1);
			Assert(QuestEventEngine.EvaluateCondition(p1, flagLtCond), "226a: flag < 2 returns true when curVal==1");
			Assert(QuestEventEngine.EvaluateCondition(p1, flagLeCond), "226a: flag <= 2 returns true when curVal==1");

			p1.SetQuestFlag(59901, 2);
			Assert(!QuestEventEngine.EvaluateCondition(p1, flagLtCond), "226a: flag < 2 returns false when curVal==2");
			Assert(QuestEventEngine.EvaluateCondition(p1, flagLeCond), "226a: flag <= 2 returns true when curVal==2");

			// (b) Pure state-setup prefix branch (only dp=5 flag write, no dialog/menu/battle/warp)
			//     listed BEFORE a more-specific interactive branch must still win top-to-bottom.
			EvEvent evSetup = new EvEvent { clickID = 1, ubyte1 = 1 };
			EvSub setupSub = new EvSub { subIndex = 1, words = new ushort[6] { 59902, 1, 0, (ushort)((1 << 8) | 5), 0, 256 } };
			setupSub.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 5, d1 = 59903, d2 = 0, d3 = 1 });
			EvSub interHead = new EvSub { subIndex = 2, words = new ushort[6] { 59902, 1, 0, (ushort)((1 << 8) | 5), 0, 512 } };
			interHead.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 2, d1 = 1, d2 = 1, d3 = 10001 });
			EvSub interCond2 = new EvSub { subIndex = 3, words = new ushort[6] { 59903, 2, 0, 0, 0, 0 } };
			evSetup.subs.Add(setupSub);
			evSetup.subs.Add(interHead);
			evSetup.subs.Add(interCond2);
			List<QuestEventEngine.EvBranch> setupBranches = QuestEventEngine.ParseBranches(evSetup);

			p1.SetQuestFlag(59902, 1);
			p1.SetQuestFlag(59903, 0);
			QuestEventEngine.EvBranch setupMatch = QuestEventEngine.FindMatchingClickBranch(p1, setupBranches);
			Assert(setupMatch != null && setupMatch.Head != null && setupMatch.Head.subIndex == 1,
				"226b: Pure dp=5 state-setup prefix SUB#1 wins over 2-condition interactive SUB#2");

			// (c1) FindMatchingChoiceBranch: same choice & menuGroupId -> more specific branch beats less specific
			EvEvent evChoice = new EvEvent { clickID = 2, ubyte1 = 1 };
			EvSub choiceGeneric = new EvSub { subIndex = 1, words = new ushort[6] { 4, 30, 0, 0, 0, 256 } };
			choiceGeneric.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 2, d1 = 1, d2 = 1, d3 = 10010 });
			EvSub choiceSpecHead = new EvSub { subIndex = 2, words = new ushort[6] { 4, 30, 0, 0, 0, 768 } };
			choiceSpecHead.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 2, d1 = 1, d2 = 1, d3 = 10011 });
			EvSub choiceSpecC1 = new EvSub { subIndex = 3, words = new ushort[6] { 59904, 1, 0, (ushort)((1 << 8) | 5), 0, 0 } };
			EvSub choiceSpecC2 = new EvSub { subIndex = 4, words = new ushort[6] { 59905, 1, 0, (ushort)((1 << 8) | 5), 0, 0 } };
			evChoice.subs.Add(choiceGeneric);
			evChoice.subs.Add(choiceSpecHead);
			evChoice.subs.Add(choiceSpecC1);
			evChoice.subs.Add(choiceSpecC2);
			List<QuestEventEngine.EvBranch> choiceBranches = QuestEventEngine.ParseBranches(evChoice);

			p1.SetQuestFlag(59904, 1);
			p1.SetQuestFlag(59905, 1);
			QuestEventEngine.EvBranch choiceSpecMatch = QuestEventEngine.FindMatchingChoiceBranch(p1, choiceBranches, 4, 30);
			Assert(choiceSpecMatch != null && choiceSpecMatch.Head != null && choiceSpecMatch.Head.subIndex == 2,
				"226c: FindMatchingChoiceBranch picks more-specific SUB#2 over generic SUB#1");

			p1.SetQuestFlag(59904, 0);
			QuestEventEngine.EvBranch choiceFallbackMatch = QuestEventEngine.FindMatchingChoiceBranch(p1, choiceBranches, 4, 30);
			Assert(choiceFallbackMatch != null && choiceFallbackMatch.Head != null && choiceFallbackMatch.Head.subIndex == 1,
				"226c: FindMatchingChoiceBranch falls back to SUB#1 when extra flags not met");

			// (c2) FindMatchingBattleResultBranch: same win/lose outcome -> more specific branch beats less specific
			EvEvent evBattle = new EvEvent { clickID = 3, ubyte1 = 1 };
			EvSub battleGeneric = new EvSub { subIndex = 1, words = new ushort[6] { 1, 1, 0, 0, 0, 256 } };
			battleGeneric.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 2, d1 = 1, d2 = 1, d3 = 10020 });
			EvSub battleSpecHead = new EvSub { subIndex = 2, words = new ushort[6] { 1, 1, 0, 0, 0, 512 } };
			battleSpecHead.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 2, d1 = 1, d2 = 1, d3 = 10021 });
			EvSub battleSpecC1 = new EvSub { subIndex = 3, words = new ushort[6] { 59904, 1, 0, (ushort)((1 << 8) | 5), 0, 0 } };
			evBattle.subs.Add(battleGeneric);
			evBattle.subs.Add(battleSpecHead);
			evBattle.subs.Add(battleSpecC1);
			List<QuestEventEngine.EvBranch> battleBranches = QuestEventEngine.ParseBranches(evBattle);

			p1.SetQuestFlag(59904, 1);
			QuestEventEngine.EvBranch battleSpecMatch = QuestEventEngine.FindMatchingBattleResultBranch(p1, battleBranches, true);
			Assert(battleSpecMatch != null && battleSpecMatch.Head != null && battleSpecMatch.Head.subIndex == 2,
				"226c: FindMatchingBattleResultBranch picks more-specific win SUB#2 over generic SUB#1");

			p1.SetQuestFlag(59904, 0);
			QuestEventEngine.EvBranch battleFallbackMatch = QuestEventEngine.FindMatchingBattleResultBranch(p1, battleBranches, true);
			Assert(battleFallbackMatch != null && battleFallbackMatch.Head != null && battleFallbackMatch.Head.subIndex == 1,
				"226c: FindMatchingBattleResultBranch falls back to win SUB#1 when extra flag not met");

			// (d) Choice condition placed in Conditions[1..N] (non-Head, e.g. map=10068 ev=6 SUB#7: [50356==1, item 49003<1, choice (4,30)])
			EvEvent evNonHead = new EvEvent { clickID = 6, ubyte1 = 1 };
			EvSub nhHead = new EvSub { subIndex = 7, words = new ushort[6] { 50356, 1, 0, (ushort)((1 << 8) | 5), 0, 768 } };
			nhHead.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 2, d1 = 1, d2 = 1, d3 = 10030 });
			EvSub nhItem = new EvSub { subIndex = 8, words = new ushort[6] { 1, 1, 49003, (ushort)((1 << 8) | 1), 0, 0 } };
			EvSub nhChoice = new EvSub { subIndex = 9, words = new ushort[6] { 4, 30, 0, 0, 0, 0 } };
			EvSub nhClickFallback = new EvSub { subIndex = 10, words = new ushort[6] { 0, 0, 0, 0, 0, 256 } };
			nhClickFallback.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 2, d1 = 1, d2 = 1, d3 = 10031 });
			evNonHead.subs.Add(nhHead);
			evNonHead.subs.Add(nhItem);
			evNonHead.subs.Add(nhChoice);
			evNonHead.subs.Add(nhClickFallback);
			List<QuestEventEngine.EvBranch> nhBranches = QuestEventEngine.ParseBranches(evNonHead);

			Assert(nhBranches.Count == 2, "226d: Parsed 2 branches for non-Head choice test");
			QuestEventEngine.EvBranch nhChoiceBranch = nhBranches[0];
			Assert(nhChoiceBranch.IsChoiceBranch, "226d: Branch with choice in Conditions[2] has IsChoiceBranch==true");
			Assert(nhChoiceBranch.ChoiceGroupId == 4 && nhChoiceBranch.ChoiceByte == 30,
				"226d: Branch with choice in Conditions[2] exposes ChoiceGroupId=4, ChoiceByte=30");

			p1.SetQuestFlag(50356, 1);
			QuestEventEngine.EvBranch nhClickMatch = QuestEventEngine.FindMatchingClickBranch(p1, nhBranches);
			Assert(nhClickMatch != null && nhClickMatch.Head != null && nhClickMatch.Head.subIndex == 10,
				"226d: FindMatchingClickBranch skips non-Head choice SUB#7 and selects click fallback SUB#10");

			QuestEventEngine.EvBranch nhSelected = QuestEventEngine.FindMatchingChoiceBranch(p1, nhBranches, 4, 30);
			Assert(nhSelected != null && nhSelected.Head != null && nhSelected.Head.subIndex == 7,
				"226d: FindMatchingChoiceBranch matches non-Head choice SUB#7 for (group=4, choice=30)");

			// Verify real eve.Emg map=10068 ev=6 SUB#7 when loaded
			EvEvent realEv10068 = EveEventLoader.GetEvent(10068, 6);
			if (realEv10068 != null)
			{
				List<QuestEventEngine.EvBranch> realBranches = QuestEventEngine.ParseBranches(realEv10068);
				QuestEventEngine.EvBranch realSub7 = null;
				for (int bi = 0; bi < realBranches.Count; bi++)
				{
					if (realBranches[bi] != null && realBranches[bi].Head != null && realBranches[bi].Head.subIndex == 7)
					{
						realSub7 = realBranches[bi];
						break;
					}
				}
				Assert(realSub7 != null && realSub7.IsChoiceBranch && realSub7.ChoiceGroupId == 4 && realSub7.ChoiceByte == 30,
					"226d: Real eve.Emg map=10068 ev=6 SUB#7 detected as choice (4, 30)");
			}

			// (e) Reflection compatibility for QuestEventEngine._sessions and QuestEventEngine._propStates
			FieldInfo fiSessions = typeof(QuestEventEngine).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static);
			Assert(fiSessions != null, "226e: Reflection found QuestEventEngine._sessions");
			object sessionsVal = fiSessions.GetValue(null);
			Assert(sessionsVal is global::System.Collections.Concurrent.ConcurrentDictionary<uint, QuestEventEngine.EventSession>,
				"226e: QuestEventEngine._sessions is ConcurrentDictionary<uint, EventSession>");

			FieldInfo fiProps = typeof(QuestEventEngine).GetField("_propStates", BindingFlags.NonPublic | BindingFlags.Static);
			Assert(fiProps != null, "226e: Reflection found QuestEventEngine._propStates");
			object propsVal = fiProps.GetValue(null);
			Assert(propsVal is global::System.Collections.Concurrent.ConcurrentDictionary<string, byte>,
				"226e: QuestEventEngine._propStates is ConcurrentDictionary<string, byte>");
		}
		finally
		{
			p1.SetQuestFlag(59901, 0);
			p1.SetQuestFlag(59902, 0);
			p1.SetQuestFlag(59903, 0);
			p1.SetQuestFlag(59904, 0);
			p1.SetQuestFlag(59905, 0);
			p1.SetQuestFlag(50356, 0);
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			QuestEventEngine.ClearPlayerState(cid1);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T253_Quest_MapBroadcastPolymorphismAbortTeleportAndDirtySync(Phase4Ctx c)
	{
		Console.WriteLine("[T253] IMap.Broadcast polymorphism/offline safety, Teleport failure AbortTeleport (AC 20,8 + AC 5,4), and OpenShop inn persistence");
		Player p1 = c.P1;
		Player p2 = c.P2;
		IMap prevMap1 = p1.CurMap;
		IMap prevMap2 = p2.CurMap;
		GenericMap gm = new GenericMap(12000);
		Action<uint, List<PetData>> origPetsSaved = Player.OnPetsSaved;
		Action<uint, Player> origPlayerDirty = Player.OnPlayerDirty;
		try
		{
			// 253a. Calling Broadcast via IMap interface uses virtual GameMap.Broadcast (handles Player object in Ex/To, null To, and offline skip)
			gm.Warp_In(TeleportType.Login, p1, new Game.Maps.WarpData { DstMap = 12000, DstX_Axis = 500, DstY_Axis = 500 }, 0);
			gm.Warp_In(TeleportType.Login, p2, new Game.Maps.WarpData { DstMap = 12000, DstX_Axis = 520, DstY_Axis = 500 }, 0);
			Player offline = CreateTestPlayer(9999993u, "TestOfflinePoly", c.ItemDat);
			gm.Warp_In(TeleportType.Login, offline, new Game.Maps.WarpData { DstMap = 12000, DstX_Axis = 540, DstY_Axis = 500 }, 0);
			offline.Disconnect();
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);
			DrainOutgoingPackets(offline);

			IMap imap = gm;
			imap.Broadcast(Tools.FromFormat("bb", 2, 2), "Ex", p1);
			Assert(DrainOutgoingPackets(p1).Count == 0 && DrainOutgoingPackets(p2).Count == 1 && DrainOutgoingPackets(offline).Count == 0,
				"T253a IMap.Broadcast Ex with Player instance excluded p1, delivered to p2, and skipped disconnected player");

			imap.Broadcast(Tools.FromFormat("bb", 2, 2), "Ex", (object[])null);
			Assert(DrainOutgoingPackets(p1).Count == 1 && DrainOutgoingPackets(p2).Count == 1 && DrainOutgoingPackets(offline).Count == 0,
				"T253a IMap.Broadcast Ex with null To delivered safely without NullReferenceException");

			// 253b. Teleport failure invokes AbortTeleport: clears Warping, restores InMap, emits AC 20,8 AND AC 5,4
			p1.Flags.Add(PlayerFlag.Warping);
			DrainOutgoingPackets(p1);
			bool ok = gm.Teleport(TeleportType.Regular, p1, 250, null);
			List<byte[]> abortPkts = DrainOutgoingPackets(p1);
			bool got20_8 = abortPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; });
			bool got5_4 = abortPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 5 && b[5] == 4; });
			Assert(!ok && !p1.Flags.HasFlag(PlayerFlag.Warping) && p1.Flags.HasFlag(PlayerFlag.InMap) && got20_8 && got5_4,
				"T253b Failed Teleport restored PlayerFlag.InMap, cleared Warping, and sent both AC 20,8 and AC 5,4");

			// 253c. AC20.OpenShop d1=7 (inn rest) persists healed pets via SavePetsNow + OnPlayerDirty + emits AC 20,8
			for (byte s = 1; s <= 4; s++) p1.RemovePet(s, false);
			PetData pet = PetHelper.CreateByNpcId(14162, 5);
			Assert(p1.AddPet(pet, false), "T253c Added pet for inn rest check");
			pet.CurHP = 1;
			pet.CurSP = 1;
			int petSaves = 0;
			int dirtySaves = 0;
			Player.OnPetsSaved = delegate(uint cid, List<PetData> list) { if (cid == p1.CharID) petSaves++; };
			Player.OnPlayerDirty = delegate(uint cid, Player pl) { if (cid == p1.CharID) dirtySaves++; };
			DrainOutgoingPackets(p1);

			MethodInfo miOpenShop = typeof(Wonderland_Private_Server.ActionCodes.AC20).GetMethod("OpenShop", BindingFlags.NonPublic | BindingFlags.Static);
			Assert(miOpenShop != null, "T253c Found AC20.OpenShop via reflection");
			EvSubSub innSs = new EvSubSub();
			innSs.dialogPtr = 7;
			innSs.d1 = 7;
			miOpenShop.Invoke(null, new object[] { p1, innSs });
			List<byte[]> innPkts = DrainOutgoingPackets(p1);
			bool inn20_8 = innPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; });
			Assert(pet.CurHP == pet.FullHP && pet.CurSP == pet.FullSP && petSaves == 1 && dirtySaves == 1 && inn20_8,
				"T253c AC20.OpenShop d1=7 healed pet, persisted via OnPetsSaved + OnPlayerDirty, and emitted AC 20,8");
		}
		finally
		{
			Player.OnPetsSaved = origPetsSaved;
			Player.OnPlayerDirty = origPlayerDirty;
			for (byte s = 1; s <= 4; s++) p1.RemovePet(s, false);
			gm.RemovePlayer(p1);
			gm.RemovePlayer(p2);
			p1.CurMap = prevMap1;
			p2.CurMap = prevMap2;
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);
		}
	}

	public static void T257_Quest_CrossEventMenuAndLevelCondition12050(Phase4Ctx c)
	{
		Console.WriteLine("[T257] Cross-event menu lookup (map 12050 click=38 ev=[62,61]) and w0=1,w1=3 level vs prop disambiguation");
		Player p1 = c.P1;
		uint cid1 = p1.CharID;
		long origExp = p1.TotalExp;
		int orig13208 = p1.GetQuestFlag(13208);
		int orig13209 = p1.GetQuestFlag(13209);
		byte reb = BitConverter.GetBytes(p1.Reborn)[0];

		try
		{
			EvNpc guard = EveEventLoader.GetNpc(12050, 38);
			Assert(guard != null && guard.ev != null && guard.ev.Count >= 2, "T257 Loaded map 12050 click=38 (guard) with multiple events");

			// 257a. Low-level player (Lv.10): ev=62 opens menu group=11, choice=30 resolves in sibling ev=61 sub[15] (dialog 21034, no flag 13208 set)
			long expLv10 = 6L;
			for (int lv = 1; lv < 10; lv++) expLv10 += p1.CalcMaxExp(reb, lv);
			p1.TotalExp = expLv10;
			p1.SetQuestFlag(13208, 0);
			p1.SetQuestFlag(13209, 0);
			QuestEventEngine.ClearPlayerState(cid1);
			DrainOutgoingPackets(p1);

			Assert(QuestEventEngine.StartNpcInteraction(p1, 12050, 38, guard), "T257a Started guard interaction (Lv.10)");
			Assert(QuestEventEngine.OnDialogNext(p1), "T257a EventLock AC 20,7 ACK");
			List<byte[]> startLowPkts = DrainOutgoingPackets(p1);
			Assert(startLowPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 1; }),
				"T257a Guard opened menu dialog (AC 20,1)");

			Assert(QuestEventEngine.OnMenuChoice(p1, 30), "T257a Chose 願意 (30) on Lv.10");
			List<byte[]> lowChoicePkts = DrainOutgoingPackets(p1);
			bool lowGotDialog = lowChoicePkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 1; });
			bool lowGotUnlock = lowChoicePkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; });
			Assert(lowGotDialog && !lowGotUnlock && p1.GetQuestFlag(13208) == 0,
				"T257a Lv.10 routed to sibling ev=61 low-level dialog without unlocking or setting flag 13208");

			// 257b. High-level player (Lv.58): ev=62 opens menu group=11, choice=30 resolves in sibling ev=61 sub[17] (dialog 33067 + sets flag 13208=1)
			long expLv58 = 6L;
			for (int lv = 1; lv < 58; lv++) expLv58 += p1.CalcMaxExp(reb, lv);
			p1.TotalExp = expLv58;
			p1.SetQuestFlag(13208, 0);
			p1.SetQuestFlag(13209, 0);
			QuestEventEngine.ClearPlayerState(cid1);
			DrainOutgoingPackets(p1);

			Assert(QuestEventEngine.StartNpcInteraction(p1, 12050, 38, guard), "T257b Started guard interaction (Lv.58)");
			Assert(QuestEventEngine.OnDialogNext(p1), "T257b EventLock AC 20,7 ACK");
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.OnMenuChoice(p1, 30), "T257b Chose 願意 (30) on Lv.58");
			List<byte[]> hiChoicePkts = DrainOutgoingPackets(p1);
			bool hiGotDialog = hiChoicePkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 1; });
			bool hiGotUnlock = hiChoicePkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; });
			Assert(hiGotDialog && !hiGotUnlock, "T257b Lv.58 routed to sibling ev=61 accept dialog (no premature 20,8)");

			// Advance menu-close ACK + dialog to run dp=5 (set flag 13208=1)
			for (int step = 0; step < 4; step++) QuestEventEngine.OnDialogNext(p1);
			Assert(p1.GetQuestFlag(13208) == 1, "T257b Lv.58 set quest flag 13208=1 after advancing dialog");

			// 257c. Verify Pitfall #4 preserved: w0=1, w1=3, op=5, target=0 still evaluates as prop-state, not level
			EvSub propCond = new EvSub { words = new ushort[] { 1, 3, 0, 5 } }; // op=5, target=0
			QuestEventEngine.SetPropState(p1, 12002, 1, 0);
			Assert(QuestEventEngine.EvaluateCondition(p1, propCond, 12002, true), "T257c Prop state 0 matches (w0=1,w1=3,op=5,target=0)");
			QuestEventEngine.SetPropState(p1, 12002, 1, 1);
			Assert(!QuestEventEngine.EvaluateCondition(p1, propCond, 12002, true), "T257c Prop state 1 does NOT match (w0=1,w1=3,op=5,target=0)");

			// Direct level check: w0=1, w1=3, op=1 (<), target=30
			EvSub lvlLt30 = new EvSub { words = new ushort[] { 1, 3, 0, (ushort)((30 << 8) | 1) } };
			Assert(!QuestEventEngine.EvaluateCondition(p1, lvlLt30, 12050, true), "T257c Lv.58 fails (w0=1,w1=3,op=1,target=30)");
			p1.TotalExp = expLv10;
			Assert(QuestEventEngine.EvaluateCondition(p1, lvlLt30, 12050, true), "T257c Lv.10 passes (w0=1,w1=3,op=1,target=30)");
		}
		finally
		{
			p1.TotalExp = origExp;
			p1.SetQuestFlag(13208, orig13208);
			p1.SetQuestFlag(13209, orig13209);
			QuestEventEngine.ClearPlayerState(cid1);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T260_Quest_PreEventStateMutations_RocaFatherDeath12055(Phase4Ctx c)
	{
		Console.WriteLine("[T260] Pre-event state mutations (dp=5/dp=3) and AC20.BuildDialog MODE=1 fix for map 12055");
		Player p1 = c.P1;
		uint cid1 = p1.CharID;
		int orig13098 = p1.GetQuestFlag(13098);
		int orig13099 = p1.GetQuestFlag(13099);
		int orig13052 = p1.GetQuestFlag(13052);

		try
		{
			p1.SetQuestFlag(13098, 4);
			p1.SetQuestFlag(13099, 0);
			p1.SetQuestFlag(13052, 0);
			if (!p1.HasPet(14162))
			{
				PetData roca = PetHelper.CreateByNpcId(14162);
				Assert(roca != null && p1.AddPet(roca, false), "T260 Added Roca (14162) to party");
			}
			QuestEventEngine.ClearPlayerState(cid1);
			DrainOutgoingPackets(p1);

			QuestEventEngine.ApplyPreEvents(p1, 12055);
			List<byte[]> prePkts = DrainOutgoingPackets(p1);
			Assert(p1.GetQuestFlag(13098) == 5, "T260a PreEvent incremented flag 13098 from 4 to 5");
			Assert(!p1.HasPet(14162), "T260a PreEvent removed Roca (14162) from party");
			bool gotPreSty11017 = prePkts.Exists(delegate(byte[] b) { return b != null && b.Length >= 19 && b[4] == 20 && b[5] == 1 && b[10] == 5 && b[14] == 1 && BitConverter.ToUInt32(b, 15) == 11017u; });
			Assert(gotPreSty11017, "T260a PreEvent immediately emitted AC 20,1 MODE=5 sty=11017 (not warping)");
			Assert(QuestEventEngine.OnDialogNext(p1), "T260a OnDialogNext handled completion of pre-event cutscene");
			List<byte[]> preUnlockPkts = DrainOutgoingPackets(p1);
			Assert(preUnlockPkts.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 20 && b[5] == 8; }),
				"T260a OnDialogNext unlocked client with AC 20,8 after sty=11017");

			// Warping path: queue pre-event cutscene and flush via TryFlushPendingPreEventCutscene
			p1.SetQuestFlag(13098, 4);
			p1.Flags.Add(PlayerFlag.Warping);
			QuestEventEngine.ClearPlayerState(cid1);
			DrainOutgoingPackets(p1);
			QuestEventEngine.ApplyPreEvents(p1, 12055);
			List<byte[]> warpPrePkts = DrainOutgoingPackets(p1);
			bool immediateStyDuringWarp = warpPrePkts.Exists(delegate(byte[] b) { return b != null && b.Length >= 19 && b[4] == 20 && b[5] == 1 && b[10] == 5; });
			Assert(!immediateStyDuringWarp, "T260a-warp PreEvent queued sty=11017 instead of sending during warp");
			Assert(QuestEventEngine.TryFlushPendingPreEventCutscene(p1), "T260a-warp TryFlushPendingPreEventCutscene returned true");
			List<byte[]> flushedPkts = DrainOutgoingPackets(p1);
			bool gotFlushedSty11017 = flushedPkts.Exists(delegate(byte[] b) { return b != null && b.Length >= 19 && b[4] == 20 && b[5] == 1 && b[10] == 5 && b[14] == 1 && BitConverter.ToUInt32(b, 15) == 11017u; });
			Assert(gotFlushedSty11017, "T260a-warp Flushed AC 20,1 MODE=5 sty=11017");
			Assert(QuestEventEngine.OnDialogNext(p1), "T260a-warp OnDialogNext unlocked after flushed sty=11017");
			p1.Flags.Remove(PlayerFlag.Warping);
			DrainOutgoingPackets(p1);

			// Idempotent on re-entry (pe=1 sub#1 no longer matches when 13098==5)
			QuestEventEngine.ApplyPreEvents(p1, 12055);
			Assert(p1.GetQuestFlag(13098) == 5, "T260b Re-entering map 12055 keeps flag 13098 at 5");

			// T260c: Clicking Roca (click=4) triggers EV 6; dialog 31404 (d3=3) must send MODE=1 (not 3) and complete flags
			DrainOutgoingPackets(p1);
			EvNpc npc4 = EveEventLoader.GetNpc(12055, 4);
			Assert(npc4 != null, "T260c Loaded map 12055 click=4 (Roca)");
			Assert(QuestEventEngine.StartNpcInteraction(p1, 12055, 4, npc4), "T260c StartNpcInteraction(12055, 4) returned true");

			List<byte[]> allPkts = new List<byte[]>();
			allPkts.AddRange(DrainOutgoingPackets(p1));
			for (int step = 0; step < 20 && p1.GetQuestFlag(13099) != 1; step++)
			{
				QuestEventEngine.OnDialogNext(p1);
				allPkts.AddRange(DrainOutgoingPackets(p1));
			}

			bool saw31404Mode1 = false;
			bool sawBadMode = false;
			for (int i = 0; i < allPkts.Count; i++)
			{
				byte[] b = allPkts[i];
				if (b != null && b.Length >= 21 && b[4] == 20 && b[5] == 1)
				{
					byte mode = b[10];
					byte dlgType = b[11];
					ushort dlgId = BitConverter.ToUInt16(b, 19);
					if (mode == 2 || mode == 3) sawBadMode = true;
					if (dlgId == 31404 && mode == 1 && dlgType == 7) saw31404Mode1 = true;
				}
			}
			Assert(saw31404Mode1, "T260c Dialog 31404 (dp=1 d1=2 d3=3) emitted with MODE=1 and type=7");
			Assert(!sawBadMode, "T260c No AC 20,1 packet emitted bad MODE=2 (skip) or MODE=3 (AC 11,1 soft-lock)");
			Assert(p1.GetQuestFlag(13098) == 0 && p1.GetQuestFlag(13099) == 1 && p1.GetQuestFlag(13052) == 1,
				"T260c EV 6 completed final quest flags (13098=0, 13099=1, 13052=1)");

			// T260d: Verify dp=1 d1=2 d3=2 (e.g. dialog 30961) also emits MODE=1 (not 2)
			MethodInfo buildDialog = typeof(Wonderland_Private_Server.ActionCodes.AC20).GetMethod("BuildDialog", BindingFlags.NonPublic | BindingFlags.Static);
			Assert(buildDialog != null, "T260d Found AC20.BuildDialog via reflection");
			EvEvent synEv = new EvEvent { ubyte1 = 1 };
			EvSubSub synSs = new EvSubSub { subsubIndex = 1, dialogPtr = 1, d1 = 2, d2 = 30961, d3 = 2 };
			SendPacket pktObj = (SendPacket)buildDialog.Invoke(null, new object[] { synEv, synSs });
			byte[] raw = pktObj.Buffer;
			Assert(raw != null && raw.Length >= 21 && raw[4] == 20 && raw[5] == 1 && raw[10] == 1 && raw[11] == 7 && BitConverter.ToUInt16(raw, 19) == 30961,
				"T260d dp=1 d1=2 d3=2 dialog 30961 emits MODE=1 (not 2)");
		}
		finally
		{
			p1.SetQuestFlag(13098, orig13098);
			p1.SetQuestFlag(13099, orig13099);
			p1.SetQuestFlag(13052, orig13052);
			p1.RemovePetByNpcId(14162, false);
			QuestEventEngine.ClearPlayerState(cid1);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T261_Quest_Sec5WeightedRandomRewardGroups(Phase4Ctx c)
	{
		Console.WriteLine("[T261] eve.Emg sec[5] action group parsing (mode=3) and weighted random pick-1 for map=12050 ev=61");
		Player p1 = c.P1;
		uint cid1 = p1.CharID;
		int orig13208 = p1.GetQuestFlag(13208);
		int orig13209 = p1.GetQuestFlag(13209);

		try
		{
			// 261a. Verify EveEventLoader parses map=12050 sec[5] groups 33 (5 items), 35 (16 items), 37 (25 items) as mode=3 with weight sum 100
			ushort[] expectedGids = new ushort[] { 33, 35, 37 };
			int[] expectedCounts = new int[] { 5, 16, 25 };
			for (int i = 0; i < expectedGids.Length; i++)
			{
				EvActionGroup grp = EveEventLoader.GetActionGroup(12050, expectedGids[i]);
				Assert(grp != null, "T261a Loaded map=12050 sec[5] group " + expectedGids[i]);
				Assert(grp.Mode == 3, "T261a Group " + expectedGids[i] + " has mode=3 (got " + grp.Mode + ")");
				Assert(grp.Items != null && grp.Items.Count == expectedCounts[i],
					"T261a Group " + expectedGids[i] + " has " + expectedCounts[i] + " items (got " + (grp.Items != null ? grp.Items.Count : 0) + ")");
				int weightSum = 0;
				for (int j = 0; j < grp.Items.Count; j++) weightSum += grp.Items[j].Weight;
				Assert(weightSum == 100, "T261a Group " + expectedGids[i] + " weight sum is 100 (got " + weightSum + ")");
			}

			// 261b. Execute map=12050 ev=61 sub[8] (Lv.50-89, gid=35, 16 necklaces): verify exactly 1 necklace granted per run
			EvEvent ev61 = EveEventLoader.GetEvent(12050, 61);
			Assert(ev61 != null && ev61.subs != null && ev61.subs.Count > 0, "T261b Loaded map=12050 ev=61");

			EvSub sub8 = null;
			for (int i = 0; i < ev61.subs.Count; i++)
			{
				EvSub cand = ev61.subs[i];
				if (cand == null || cand.items == null) continue;
				bool hasGid35 = false;
				for (int j = 0; j < cand.items.Count; j++)
				{
					EvSubSub act = cand.items[j];
					if (act != null && ((act.dw1 >> 24) & 0xFFu) == 35u)
					{
						hasGid35 = true;
						break;
					}
				}
				if (hasGid35)
				{
					sub8 = cand;
					if (cand.subIndex == 8) break;
				}
			}
			Assert(sub8 != null, "T261b Located map=12050 ev=61 sub[8] containing gid=35");

			HashSet<ushort> poolIds = new HashSet<ushort>();
			for (int i = 0; i < sub8.items.Count; i++)
			{
				EvSubSub act = sub8.items[i];
				if (act == null || ((act.dw1 >> 24) & 0xFFu) != 35u) continue;
				if (act.dialogPtr == 1 && act.d1 == 1 && (act.d2 == 1 || act.d2 == 7) && act.d3 > 0)
				{
					poolIds.Add(act.d3);
				}
				else if (act.dialogPtr == 1 && (act.d1 == 10 || act.d1 == 11) && act.d2 > 0)
				{
					poolIds.Add(act.d2);
				}
			}
			Assert(poolIds.Count == 16, "T261b sub[8] gid=35 pool has 16 necklace IDs (got " + poolIds.Count + ")");

			FieldInfo fiSessions = typeof(QuestEventEngine).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo miAdvance = typeof(QuestEventEngine).GetMethod("AdvanceSession", BindingFlags.NonPublic | BindingFlags.Static);
			Assert(fiSessions != null && miAdvance != null, "T261b Found QuestEventEngine._sessions and AdvanceSession via reflection");
			global::System.Collections.Concurrent.ConcurrentDictionary<uint, QuestEventEngine.EventSession> sessions =
				(global::System.Collections.Concurrent.ConcurrentDictionary<uint, QuestEventEngine.EventSession>)fiSessions.GetValue(null);

			HashSet<ushort> drawnIds = new HashSet<ushort>();
			for (int run = 0; run < 25; run++)
			{
				QuestEventEngine.ClearPlayerState(cid1);
				for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
				DrainOutgoingPackets(p1);

				QuestEventEngine.EvBranch br = new QuestEventEngine.EvBranch();
				br.Head = sub8;
				br.Actions = sub8.items;
				QuestEventEngine.EventSession sess = new QuestEventEngine.EventSession();
				sess.MapId = 12050;
				sess.ClickId = 38;
				sess.Event = ev61;
				sess.Branches = new List<QuestEventEngine.EvBranch>();
				sess.Branches.Add(br);
				sess.ActiveBranch = br;
				sess.ActionIndex = 0;
				sess.UpdatedAt = DateTime.Now;
				sessions[cid1] = sess;

				miAdvance.Invoke(null, new object[] { p1, sess });
				for (int step = 0; step < 20 && sess.WaitingDialog; step++)
				{
					QuestEventEngine.OnDialogNext(p1);
				}

				int addedCount = 0;
				ushort grantedItem = 0;
				for (byte s = 1; s <= 50; s++)
				{
					if (p1.Inv[s].ItemID > 0 && p1.Inv[s].Ammt > 0)
					{
						addedCount += p1.Inv[s].Ammt;
						grantedItem = p1.Inv[s].ItemID;
					}
				}
				Assert(addedCount == 1, "T261b Run " + run + " granted exactly 1 necklace (got " + addedCount + ")");
				Assert(poolIds.Contains(grantedItem), "T261b Run " + run + " granted item " + grantedItem + " is in gid=35 pool");
				drawnIds.Add(grantedItem);
			}
			Assert(drawnIds.Count >= 2, "T261b 25 weighted runs drew multiple distinct necklaces (distinct=" + drawnIds.Count + ")");

			// 261c. Verify 1-free-slot bag check passes (does not falsely demand 16 free slots for mode=3 group)
			QuestEventEngine.ClearPlayerState(cid1);
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			for (byte s = 1; s <= 49; s++)
			{
				InvItem filler = new InvItem();
				filler.CopyFrom(c.ItemDat.GetItemByID(34163));
				filler.Ammt = 1;
				p1.Inv.AddItem(filler, s, false);
			}
			DrainOutgoingPackets(p1);

			QuestEventEngine.EvBranch brOneSlot = new QuestEventEngine.EvBranch();
			brOneSlot.Head = sub8;
			brOneSlot.Actions = sub8.items;
			QuestEventEngine.EventSession sessOneSlot = new QuestEventEngine.EventSession();
			sessOneSlot.MapId = 12050;
			sessOneSlot.ClickId = 38;
			sessOneSlot.Event = ev61;
			sessOneSlot.Branches = new List<QuestEventEngine.EvBranch>();
			sessOneSlot.Branches.Add(brOneSlot);
			sessOneSlot.ActiveBranch = brOneSlot;
			sessOneSlot.ActionIndex = 0;
			sessOneSlot.UpdatedAt = DateTime.Now;
			sessions[cid1] = sessOneSlot;

			miAdvance.Invoke(null, new object[] { p1, sessOneSlot });
			for (int step = 0; step < 20 && sessOneSlot.WaitingDialog; step++)
			{
				QuestEventEngine.OnDialogNext(p1);
			}
			Assert(p1.Inv[50].ItemID > 0 && poolIds.Contains(p1.Inv[50].ItemID),
				"T261c With 1 empty slot (49/50 full), mode=3 reward succeeded and placed 1 necklace in slot 50");
		}
		finally
		{
			p1.SetQuestFlag(13208, orig13208);
			p1.SetQuestFlag(13209, orig13209);
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			QuestEventEngine.ClearPlayerState(cid1);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T262_Quest_Dp2D2_9NpcWalkOffCutscene(Phase4Ctx c)
	{
		Console.WriteLine("[T262] dp=2,d2=9 NPC walk-off cutscene (AC 20,1 MODE=4 TARGET=3 SUB=3) and AC 20,6 advance on map=12067 ev=6 sub[1]");
		Player p1 = c.P1;
		uint cid1 = p1.CharID;
		int orig13208 = p1.GetQuestFlag(13208);

		try
		{
			EvEvent ev6 = EveEventLoader.GetEvent(12067, 6);
			Assert(ev6 != null && ev6.subs != null && ev6.subs.Count > 0, "T262 Loaded map=12067 ev=6");

			EvSub sub1 = null;
			for (int i = 0; i < ev6.subs.Count; i++)
			{
				EvSub cand = ev6.subs[i];
				if (cand == null || cand.items == null) continue;
				bool hasDp2D2_9 = false;
				for (int j = 0; j < cand.items.Count; j++)
				{
					EvSubSub act = cand.items[j];
					if (act != null && act.dialogPtr == 2 && act.d2 == 9)
					{
						hasDp2D2_9 = true;
						break;
					}
				}
				if (hasDp2D2_9)
				{
					sub1 = cand;
					if (cand.subIndex == 1) break;
				}
			}
			Assert(sub1 != null, "T262 Located map=12067 ev=6 sub[1] containing dp=2,d2=9 actions");

			FieldInfo fiSessions = typeof(QuestEventEngine).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo miAdvance = typeof(QuestEventEngine).GetMethod("AdvanceSession", BindingFlags.NonPublic | BindingFlags.Static);
			Assert(fiSessions != null && miAdvance != null, "T262 Found QuestEventEngine._sessions and AdvanceSession via reflection");
			global::System.Collections.Concurrent.ConcurrentDictionary<uint, QuestEventEngine.EventSession> sessions =
				(global::System.Collections.Concurrent.ConcurrentDictionary<uint, QuestEventEngine.EventSession>)fiSessions.GetValue(null);

			p1.SetQuestFlag(13208, 0);
			QuestEventEngine.ClearPlayerState(cid1);
			DrainOutgoingPackets(p1);

			QuestEventEngine.EvBranch br = new QuestEventEngine.EvBranch();
			br.Head = sub1;
			br.Actions = sub1.items;
			QuestEventEngine.EventSession sess = new QuestEventEngine.EventSession();
			sess.MapId = 12067;
			sess.ClickId = 6;
			sess.Event = ev6;
			sess.Branches = new List<QuestEventEngine.EvBranch>();
			sess.Branches.Add(br);
			sess.ActiveBranch = br;
			sess.ActionIndex = 0;
			sess.UpdatedAt = DateTime.Now;
			sessions[cid1] = sess;

			miAdvance.Invoke(null, new object[] { p1, sess });

			List<ushort> walkOffClicks = new List<ushort>();
			for (int step = 0; step < 30; step++)
			{
				List<byte[]> pkts = DrainOutgoingPackets(p1);
				for (int k = 0; k < pkts.Count; k++)
				{
					byte[] b = pkts[k];
					if (b.Length >= 22 && b[4] == 20 && b[5] == 1 && b[10] == 4 && b[11] == 3 && b[14] == 3)
					{
						ushort targetClick = BitConverter.ToUInt16(b, 12);
						walkOffClicks.Add(targetClick);
						Assert(sess.WaitingDialog, "T262 Paused with WaitingDialog=true after walk-off cutscene for click=" + targetClick);
					}
				}
				if (!sess.WaitingDialog) break;
				QuestEventEngine.OnDialogNext(p1);
			}

			Assert(walkOffClicks.Count == 4, "T262 Emitted 4 NPC walk-off AC 20,1 packets (got " + walkOffClicks.Count + ")");
			Assert(walkOffClicks[0] == 4 && walkOffClicks[1] == 3 && walkOffClicks[2] == 2 && walkOffClicks[3] == 1,
				"T262 Walk-off NPC clickIds emitted in order 4, 3, 2, 1");
			Assert(p1.GetQuestFlag(13208) > 0, "T262 Advanced quest flag 13208 after completing all walk-off cutscenes (flag=" + p1.GetQuestFlag(13208) + ")");
			Assert(!sess.WaitingDialog, "T262 Session completed cleanly without lingering WaitingDialog");
		}
		finally
		{
			p1.SetQuestFlag(13208, orig13208);
			QuestEventEngine.ClearPlayerState(cid1);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T263_Quest_EventLockHandshakeAc20_7AndAc06Block(Phase4Ctx c)
	{
		Player p1 = c.P1;
		Player p2 = c.P2;
		uint cid1 = c.Cid1;
		Console.WriteLine("[Test 263] Official RECV AC 20,7 -> AC 20,6 -> AC 20,1 Handshake & AC06 Movement Block During Active Session");

		FieldInfo fiMaps = typeof(EveEventLoader).GetField("_maps", BindingFlags.NonPublic | BindingFlags.Static);
		Assert(fiMaps != null, "T263 Found EveEventLoader._maps via reflection");
		Dictionary<ushort, EvMap> mapsDict = (Dictionary<ushort, EvMap>)fiMaps.GetValue(null);
		Assert(mapsDict != null, "T263 Loaded EveEventLoader._maps dictionary");

		Game.IMap origMap1 = p1.CurMap;
		Game.IMap origMap2 = p2.CurMap;
		ushort origX1 = p1.CurX, origY1 = p1.CurY;
		ushort origX2 = p2.CurX, origY2 = p2.CurY;

		Func<List<byte[]>, byte, int> countAc20Sub = delegate(List<byte[]> pkts, byte sub)
		{
			int cnt = 0;
			if (pkts == null) return 0;
			for (int i = 0; i < pkts.Count; i++)
			{
				byte[] b = pkts[i];
				if (b != null && b.Length >= 6 && b[4] == 20 && b[5] == sub) cnt++;
			}
			return cnt;
		};

		Func<byte, ushort, ushort, RecievePacket> buildAc06Move = delegate(byte dir, ushort x, ushort y)
		{
			RecievePacket rp = new RecievePacket(new byte[]
			{
				244, 68, 7, 0,
				6, 1, dir,
				(byte)(x & 0xFF), (byte)((x >> 8) & 0xFF),
				(byte)(y & 0xFF), (byte)((y >> 8) & 0xFF)
			});
			rp.Unpack8();
			return rp;
		};

		try
		{
			QuestEventEngine.ClearPlayerState(cid1);
			BattleManager.ForceClear(cid1);

			// Build synthetic map 65534 with:
			// ev=1: 2-page interactive dialog
			// ev=2: pure portal (dp=1 d1=3 d2=1)
			// ev=3: pre-battle dialog -> dp=4 battle -> post-battle win dialog
			EvMap synMap = new EvMap();

			EvEvent evDlg = new EvEvent { clickID = 1, ubyte1 = 1 };
			EvSub subDlg = new EvSub { subIndex = 1, words = new ushort[6] { 0, 0, 0, 0, 0, (ushort)(1 << 8) } };
			subDlg.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 2, d1 = 1, d2 = 0, d3 = 20001 });
			subDlg.items.Add(new EvSubSub { subsubIndex = 2, dialogPtr = 2, d1 = 1, d2 = 0, d3 = 20002 });
			evDlg.subs.Add(subDlg);
			synMap.events[1] = evDlg;

			EvEvent evPortal = new EvEvent { clickID = 2, ubyte1 = 1 };
			EvSub subPortal = new EvSub { subIndex = 1, words = new ushort[6] { 0, 0, 0, 0, 0, (ushort)(1 << 8) } };
			subPortal.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 1, d1 = 3, d2 = 1 });
			evPortal.subs.Add(subPortal);
			synMap.events[2] = evPortal;

			EvBattleGroupEx synBg = new EvBattleGroupEx();
			synBg.groupId = 1;
			synBg.mobNpcIds.Add(17001);
			synMap.battleGroups[1] = synBg;

			EvEvent evBattle = new EvEvent { clickID = 3, ubyte1 = 1 };
			EvSub subPreBattle = new EvSub { subIndex = 1, words = new ushort[6] { 0, 0, 0, 0, 0, (ushort)(1 << 8) } };
			subPreBattle.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 2, d1 = 3, d2 = 0, d3 = 20004 });
			subPreBattle.items.Add(new EvSubSub { subsubIndex = 2, dialogPtr = 4, d1 = 1, d2 = 1 });
			evBattle.subs.Add(subPreBattle);
			EvSub subWin = new EvSub { subIndex = 2, words = new ushort[6] { 1, 1, 0, 0, 0, (ushort)(1 << 8) } };
			subWin.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 2, d1 = 3, d2 = 0, d3 = 20005 });
			evBattle.subs.Add(subWin);
			synMap.events[3] = evBattle;

			mapsDict[65534] = synMap;

			EvNpc dlgNpc = new EvNpc { clickId = 1, npcId = 14003 };
			dlgNpc.ev.Add((byte)1);
			EvNpc battleNpc = new EvNpc { clickId = 3, npcId = 17001 };
			battleNpc.ev.Add((byte)3);

			// (a) First interactive event sends AC 20,7 (no AC 20,1 yet); one OnDialogNext sends first AC 20,1
			GenericMap moveMap = new GenericMap(12000);
			moveMap.Warp_In(TeleportType.Login, p1, new Game.Maps.WarpData { DstMap = 12000, DstX_Axis = 500, DstY_Axis = 500 }, 0);
			moveMap.Warp_In(TeleportType.Login, p2, new Game.Maps.WarpData { DstMap = 12000, DstX_Axis = 520, DstY_Axis = 500 }, 0);
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);

			Assert(QuestEventEngine.StartNpcInteraction(p1, 65534, 1, dlgNpc), "T263a Started interactive dialog session");
			List<byte[]> lockPkts = DrainOutgoingPackets(p1);
			Assert(countAc20Sub(lockPkts, 7) == 1 && countAc20Sub(lockPkts, 1) == 0,
				"T263a First interactive action sent AC 20,7 only (no AC 20,1 before client ACK)");
			Assert(QuestEventEngine.HasActiveSession(cid1), "T263a HasActiveSession is true while awaiting AC 20,6 lock ACK");

			// (c-1) While HasActiveSession is true (WaitingLockAck), AC06.Recv1 must ignore movement
			Network.ActionCodes.AC06 ac06 = new Network.ActionCodes.AC06();
			DrainOutgoingPackets(p2);
			ac06.ProcessPkt(p1, buildAc06Move(3, 612, 734));
			Assert(p1.CurX == 500 && p1.CurY == 500 && DrainOutgoingPackets(p2).Count == 0 && !BattleManager.IsInBattle(cid1),
				"T263c AC06 blocked movement during WaitingLockAck (coords unchanged, no broadcast, no encounter)");

			// Client AC 20,6 ACK -> server now emits first AC 20,1 dialog
			Assert(QuestEventEngine.OnDialogNext(p1), "T263a First OnDialogNext (AC 20,6 lock ACK) succeeded");
			List<byte[]> firstDlgPkts = DrainOutgoingPackets(p1);
			Assert(countAc20Sub(firstDlgPkts, 7) == 0 && countAc20Sub(firstDlgPkts, 1) == 1,
				"T263a After lock ACK, server emitted first AC 20,1 without duplicate AC 20,7");

			// (c-2) While HasActiveSession is true (WaitingDialog), AC06.Recv1 must still ignore movement
			DrainOutgoingPackets(p2);
			ac06.ProcessPkt(p1, buildAc06Move(3, 620, 740));
			Assert(p1.CurX == 500 && p1.CurY == 500 && DrainOutgoingPackets(p2).Count == 0 && !BattleManager.IsInBattle(cid1),
				"T263c AC06 blocked movement during active dialog (coords unchanged, no broadcast, no encounter)");

			// Second dialog page does NOT re-send AC 20,7
			Assert(QuestEventEngine.OnDialogNext(p1), "T263a Advanced to second dialog page");
			List<byte[]> secondDlgPkts = DrainOutgoingPackets(p1);
			Assert(countAc20Sub(secondDlgPkts, 7) == 0 && countAc20Sub(secondDlgPkts, 1) == 1,
				"T263a Subsequent dialog page emitted AC 20,1 directly without re-sending AC 20,7");

			// End dialog -> AC 20,8 unlock
			Assert(QuestEventEngine.OnDialogNext(p1), "T263a Final OnDialogNext closed session");
			List<byte[]> endPkts = DrainOutgoingPackets(p1);
			Assert(countAc20Sub(endPkts, 8) >= 1 && !QuestEventEngine.HasActiveSession(cid1),
				"T263a Session ended with AC 20,8 and HasActiveSession=false");

			// (c-3) After AC 20,8 unlock, AC06 movement resumes normally
			DrainOutgoingPackets(p2);
			ac06.ProcessPkt(p1, buildAc06Move(3, 612, 734));
			Assert(p1.CurX == 612 && p1.CurY == 734, "T263c After AC 20,8 unlock, AC06 updated p1 coords to (612, 734)");
			List<byte[]> p2AfterUnlock = DrainOutgoingPackets(p2);
			bool p2GotMove = p2AfterUnlock.Exists(delegate(byte[] b)
			{
				return b != null && b.Length >= 15 && b[4] == 6 && b[5] == 1
					&& BitConverter.ToUInt32(b, 6) == cid1
					&& b[10] == 3
					&& BitConverter.ToUInt16(b, 11) == 612
					&& BitConverter.ToUInt16(b, 13) == 734;
			});
			Assert(p2GotMove, "T263c After AC 20,8 unlock, AC06 broadcast AC 6,1 to p2");

			// (b) Pure portal (dp=1 d1=3) must NOT send an extra AC 20,7 before Teleport
			EvNpc portalDoor = EveEventLoader.GetDoor(12000, 1);
			Assert(portalDoor != null, "T263b Loaded pure portal door (map 12000 click=1)");
			p1.CurMap = moveMap;
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartDoorInteraction(p1, 12000, 1), "T263b Pure portal StartDoorInteraction ran cleanly");
			List<byte[]> portalPkts = DrainOutgoingPackets(p1);
			int portalAc20_7 = countAc20Sub(portalPkts, 7);
			Assert(portalAc20_7 <= 1 && !QuestEventEngine.HasActiveSession(cid1),
				"T263b Pure portal (dp=1 d1=3) did NOT emit extra AC 20,7 or pause waiting for lock ACK (count=" + portalAc20_7 + ")");

			// (d) Post-battle story (OnBattleResult) re-sends AC 20,7 before post-battle AC 20,1
			p1.CurMap = moveMap;
			QuestEventEngine.ClearPlayerState(cid1);
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 65534, 3, battleNpc), "T263d Started pre-battle event");
			Assert(countAc20Sub(DrainOutgoingPackets(p1), 7) == 1, "T263d Pre-battle dialog sent initial AC 20,7");
			Assert(QuestEventEngine.OnDialogNext(p1), "T263d Pre-battle lock ACK -> pre-battle AC 20,1");
			Assert(countAc20Sub(DrainOutgoingPackets(p1), 1) == 1, "T263d Pre-battle dialog emitted AC 20,1");
			Assert(QuestEventEngine.OnDialogNext(p1), "T263d Pre-battle dialog next -> entered battle");
			Assert(BattleManager.IsInBattle(cid1), "T263d Entered scripted battle");

			DrainOutgoingPackets(p1);
			QuestEventEngine.OnBattleResult(p1, true);
			BattleManager.ForceClear(cid1);
			List<byte[]> postBattleLockPkts = DrainOutgoingPackets(p1);
			Assert(countAc20Sub(postBattleLockPkts, 7) == 1 && countAc20Sub(postBattleLockPkts, 1) == 0,
				"T263d OnBattleResult re-sent AC 20,7 before post-battle AC 20,1");
			Assert(QuestEventEngine.OnDialogNext(p1), "T263d Post-battle lock ACK -> post-battle AC 20,1");
			List<byte[]> postBattleDlgPkts = DrainOutgoingPackets(p1);
			Assert(countAc20Sub(postBattleDlgPkts, 7) == 0 && countAc20Sub(postBattleDlgPkts, 1) == 1,
				"T263d After post-battle lock ACK, emitted post-battle AC 20,1");
			Assert(QuestEventEngine.OnDialogNext(p1), "T263d Finished post-battle dialog");
			Assert(countAc20Sub(DrainOutgoingPackets(p1), 8) >= 1 && !QuestEventEngine.HasActiveSession(cid1),
				"T263d Post-battle session closed cleanly with AC 20,8");
		}
		finally
		{
			mapsDict.Remove(65534);
			BattleManager.ForceClear(cid1);
			QuestEventEngine.ClearPlayerState(cid1);
			p1.CurMap = origMap1;
			p2.CurMap = origMap2;
			p1.CurX = origX1;
			p1.CurY = origY1;
			p2.CurX = origX2;
			p2.CurY = origY2;
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);
		}
	}

	public static void T264_Quest_PostWarpAndPostBattleSameBranchResume(Phase4Ctx c)
	{
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		Console.WriteLine("[Test 264] Post-Warp (dp=1 d1=3) & Post-Battle (dp=4) Same-Branch Resume");

		FieldInfo fiMaps = typeof(EveEventLoader).GetField("_maps", BindingFlags.NonPublic | BindingFlags.Static);
		Assert(fiMaps != null, "T264 Found EveEventLoader._maps via reflection");
		Dictionary<ushort, EvMap> mapsDict = (Dictionary<ushort, EvMap>)fiMaps.GetValue(null);
		Assert(mapsDict != null, "T264 Loaded EveEventLoader._maps dictionary");

		FieldInfo fiSessions = typeof(QuestEventEngine).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static);
		Assert(fiSessions != null, "T264 Found QuestEventEngine._sessions via reflection");
		global::System.Collections.Concurrent.ConcurrentDictionary<uint, QuestEventEngine.EventSession> sessions =
			(global::System.Collections.Concurrent.ConcurrentDictionary<uint, QuestEventEngine.EventSession>)fiSessions.GetValue(null);

		Game.IMap origMap = p1.CurMap;
		ushort origX = p1.CurX, origY = p1.CurY;
		int origFlag = p1.GetQuestFlag(19002);
		ushort rewardItemId = 34163;

		try
		{
			QuestEventEngine.ClearPlayerState(cid1);
			BattleManager.ForceClear(cid1);
			p1.SetQuestFlag(19002, 0);
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();

			// 264a. Synthetic Warp -> Flag -> Dialog resume via TryResumeAfterWarp (and AC20 Recv6 Warping flow)
			EvMap synMap = new EvMap();
			EvEvent evWarp = new EvEvent { clickID = 1, ubyte1 = 1 };
			EvSub subWarp = new EvSub { subIndex = 1, words = new ushort[6] { 0, 0, 0, 0, 0, (ushort)(1 << 8) } };
			subWarp.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 1, d1 = 3, d2 = 1 });
			subWarp.items.Add(new EvSubSub { subsubIndex = 2, dialogPtr = 5, d1 = 19002, d2 = 1, d3 = 0, d4 = 256 });
			subWarp.items.Add(new EvSubSub { subsubIndex = 3, dialogPtr = 2, d1 = 1, d2 = 0, d3 = 20001 });
			evWarp.subs.Add(subWarp);
			synMap.events[1] = evWarp;

			// 264b. Synthetic Battle -> same-branch reward (no separate post-battle win branch)
			EvBattleGroupEx synBg = new EvBattleGroupEx();
			synBg.groupId = 1;
			synBg.mobNpcIds.Add(17001);
			synMap.battleGroups[1] = synBg;

			EvEvent evBattle = new EvEvent { clickID = 2, ubyte1 = 1 };
			EvSub subBattle = new EvSub { subIndex = 1, words = new ushort[6] { 0, 0, 0, 0, 0, (ushort)(1 << 8) } };
			subBattle.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 4, d1 = 1, d2 = 1 });
			subBattle.items.Add(new EvSubSub { subsubIndex = 2, dialogPtr = 1, d1 = 1, d2 = 1, d3 = rewardItemId, d4 = 256 });
			evBattle.subs.Add(subBattle);
			synMap.events[2] = evBattle;

			mapsDict[65533] = synMap;

			GenericMap srcMap = new GenericMap(12000);
			srcMap.Warp_In(TeleportType.Login, p1, new Game.Maps.WarpData { DstMap = 12000, DstX_Axis = 500, DstY_Axis = 500 }, 0);
			DrainOutgoingPackets(p1);

			QuestEventEngine.EvBranch brWarp = new QuestEventEngine.EvBranch();
			brWarp.Head = subWarp;
			brWarp.Actions = subWarp.items;
			QuestEventEngine.EventSession sessWarp = new QuestEventEngine.EventSession();
			sessWarp.MapId = 65533;
			sessWarp.ClickId = 1;
			sessWarp.Event = evWarp;
			sessWarp.Branches = new List<QuestEventEngine.EvBranch> { brWarp };
			sessWarp.ActiveBranch = brWarp;
			sessWarp.ActionIndex = 1;
			sessWarp.SetWaitState(QuestEventEngine.QuestWaitState.WarpResume);
			sessWarp.EventLockSent = true;
			sessWarp.UpdatedAt = DateTime.Now;
			sessions[cid1] = sessWarp;

			// While WaitingWarpResume is true, OnDialogNext must return false so AC20.Recv6 handles Warping fade-in first
			Assert(!QuestEventEngine.OnDialogNext(p1), "T264a OnDialogNext returns false while WaitingWarpResume is true");
			Assert(QuestEventEngine.TryResumeAfterWarp(p1), "T264a TryResumeAfterWarp resumed session cleanly");
			Assert(p1.GetQuestFlag(19002) == 1, "T264a Post-warp flag 19002 incremented to 1");
			List<byte[]> postWarpLockPkts = DrainOutgoingPackets(p1);
			bool gotPostWarpLock = postWarpLockPkts.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 20 && b[5] == 7; });
			Assert(gotPostWarpLock, "T264a Post-warp re-locked client with AC 20,7 (since GameMap.SendMapInfo sent AC 20,8 during Warp_In)");
			Assert(QuestEventEngine.OnDialogNext(p1), "T264a Client AC 20,6 lock ACK after post-warp AC 20,7");
			List<byte[]> postWarpPkts = DrainOutgoingPackets(p1);
			bool gotDialog = postWarpPkts.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 20 && b[5] == 1; });
			Assert(gotDialog, "T264a Post-warp dialog emitted AC 20,1 after re-lock ACK");

			// 264b. Post-battle win with no separate win branch resumes same branch and grants item reward
			QuestEventEngine.ClearPlayerState(cid1);
			DrainOutgoingPackets(p1);
			EvNpc battleNpc = new EvNpc { clickId = 2, npcId = 17001 };
			battleNpc.ev.Add((byte)2);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 65533, 2, battleNpc), "T264b Started battle event");
			Assert(BattleManager.IsInBattle(cid1), "T264b Entered battle");

			// Pitfall #5: call OnBattleResult(true) BEFORE BattleManager.ForceClear
			QuestEventEngine.OnBattleResult(p1, true);
			BattleManager.ForceClear(cid1);

			int rewardCount = 0;
			for (byte s = 1; s <= 50; s++)
			{
				if (p1.Inv[s] != null && p1.Inv[s].ItemID == rewardItemId)
				{
					rewardCount += p1.Inv[s].Ammt;
				}
			}
			Assert(rewardCount == 1, "T264b Same-branch post-battle reward granted 1x item " + rewardItemId + " (got " + rewardCount + ")");
		}
		finally
		{
			mapsDict.Remove(65533);
			BattleManager.ForceClear(cid1);
			QuestEventEngine.ClearPlayerState(cid1);
			p1.SetQuestFlag(19002, origFlag);
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.CurMap = origMap;
			p1.CurX = origX;
			p1.CurY = origY;
			DrainOutgoingPackets(p1);
		}
	}

	public static void T265_Quest_OddFlagClearDp5D4ZeroAndPreEventConvergence(Phase4Ctx c)
	{
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		Console.WriteLine("[Test 265] dp=5 d2=1 d4=0 Odd Flag Clear & PreEvent dp=12 Disguise Convergence");

		FieldInfo fiMaps = typeof(EveEventLoader).GetField("_maps", BindingFlags.NonPublic | BindingFlags.Static);
		Assert(fiMaps != null, "T265 Found EveEventLoader._maps via reflection");
		Dictionary<ushort, EvMap> mapsDict = (Dictionary<ushort, EvMap>)fiMaps.GetValue(null);
		Assert(mapsDict != null, "T265 Loaded EveEventLoader._maps dictionary");

		int origOdd = p1.GetQuestFlag(19001);
		int origEven = p1.GetQuestFlag(19002);
		ushort origTr = p1.TransformNpcId;

		try
		{
			MethodInfo miApplyFlag = typeof(QuestEventEngine).GetMethod("ApplyQuestFlagAction", BindingFlags.NonPublic | BindingFlags.Static);
			Assert(miApplyFlag != null, "T265 Found QuestEventEngine.ApplyQuestFlagAction via reflection");
			QuestEventEngine.ClearPlayerState(cid1);
			// Odd flag with d2=1, d4=0 must clear to 0
			p1.SetQuestFlag(19001, 5);
			EvSubSub oddClear = new EvSubSub { dialogPtr = 5, d1 = 19001, d2 = 1, d3 = 0, d4 = 0 };
			object[] oddArgs = new object[] { p1, oddClear, "T265Odd", 0, 0 };
			miApplyFlag.Invoke(null, oddArgs);
			int prevOdd = (int)oddArgs[3];
			int newOdd = (int)oddArgs[4];
			Assert(prevOdd == 5 && newOdd == 0 && p1.GetQuestFlag(19001) == 0,
				"T265 Odd flag (19001) with dp=5 d2=1 d4=0 cleared to 0 (got " + newOdd + ")");

			// Even flag with d2=1, d4=0 must still increment by +1
			p1.SetQuestFlag(19002, 2);
			EvSubSub evenInc = new EvSubSub { dialogPtr = 5, d1 = 19002, d2 = 1, d3 = 0, d4 = 0 };
			object[] evenArgs = new object[] { p1, evenInc, "T265Even", 0, 0 };
			miApplyFlag.Invoke(null, evenArgs);
			int prevEven = (int)evenArgs[3];
			int newEven = (int)evenArgs[4];
			Assert(prevEven == 2 && newEven == 3 && p1.GetQuestFlag(19002) == 3,
				"T265 Even flag (19002) with dp=5 d2=1 d4=0 incremented to 3 (got " + newEven + ")");

			// ApplyPreEvents dp=12 disguise apply (d1=2) and clear (d1=3)
			EvMap synMap = new EvMap();
			EvEvent preApply = new EvEvent { clickID = 1, ubyte1 = 1 };
			EvSub subApply = new EvSub { subIndex = 1, words = new ushort[6] { 0, 0, 0, 0, 0, (ushort)(1 << 8) } };
			subApply.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 12, d1 = 2, d2 = 14001 });
			preApply.subs.Add(subApply);
			synMap.preEvents.Add(preApply);
			mapsDict[65532] = synMap;

			QuestEventEngine.ApplyPreEvents(p1, 65532);
			Assert(p1.TransformNpcId == 14001, "T265 ApplyPreEvents dp=12 d1=2 transformed player to NPC 14001");

			subApply.items.Clear();
			subApply.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 12, d1 = 3, d2 = 0 });
			QuestEventEngine.ApplyPreEvents(p1, 65532);
			Assert(p1.TransformNpcId == 0, "T265 ApplyPreEvents dp=12 d1=3 cleared player transform");
		}
		finally
		{
			mapsDict.Remove(65532);
			p1.SetQuestFlag(19001, origOdd);
			p1.SetQuestFlag(19002, origEven);
			p1.SetTransformNpc(origTr, true);
			QuestEventEngine.ClearPlayerState(cid1);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T266_Quest_CheckpointAutoSnapshotAndRollback(Phase4Ctx c)
	{
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		Console.WriteLine("[Test 266] Automatic Quest Checkpoint Snapshot & :qback Rollback");

		int orig19010 = p1.GetQuestFlag(19010);
		int orig19011 = p1.GetQuestFlag(19011);
		bool hadPet14001 = p1.HasPet(14001);

		try
		{
			QuestEventEngine.ClearPlayerState(cid1);
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			p1.SetQuestFlag(19010, 2);
			p1.SetQuestFlag(19011, 0);
			long expectedExp = 0L;
			if (!hadPet14001 && p1.FreePetSlots > 0)
			{
				PetData seedPet = PetHelper.CreateByNpcId(14001);
				if (seedPet != null)
				{
					seedPet.Amity = 88;
					p1.AddPet(seedPet, false);
					expectedExp = seedPet.TotalExp;
				}
			}
			bool petSeeded = p1.HasPet(14001);
			Func<ushort, int> countItem = delegate(ushort id)
			{
				int total = 0;
				for (byte s = 1; s <= 50; s++)
				{
					InvItem it = p1.Inv[s];
					if (it != null && it.ItemID == id) total += it.Ammt;
				}
				return total;
			};
			p1.Inv.AddItem(41001, 1);

			MethodInfo miApplyFlag = typeof(QuestEventEngine).GetMethod("ApplyQuestFlagAction", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo miApplyCompanion = typeof(QuestEventEngine).GetMethod("ApplyCompanionAction", BindingFlags.NonPublic | BindingFlags.Static);
			MethodInfo miApplyItem = typeof(QuestEventEngine).GetMethod("ApplyItemGrantOrTakeAction", BindingFlags.NonPublic | BindingFlags.Static);
			Assert(miApplyFlag != null && miApplyCompanion != null && miApplyItem != null, "T266 Found QuestEventEngine internal helpers via reflection");

			// Record initial checkpoint via ApplyQuestFlagAction (mutates 19010 from 2 -> 5)
			EvSubSub flagMut = new EvSubSub { dialogPtr = 5, d1 = 19010, d2 = 0, d3 = 5 };
			miApplyFlag.Invoke(null, new object[] { p1, flagMut, "T266Flag", 0, 0 });
			Assert(p1.GetQuestFlag(19010) == 5, "T266 Flag 19010 mutated to 5 after checkpoint");

			// Also add a new flag (19011), remove companion 14001 via ApplyCompanionAction (backs up exact PetData),
			// take item 41001 and grant item 41002 via ApplyItemGrantOrTakeAction
			p1.SetQuestFlag(19011, 1);
			if (petSeeded)
			{
				EvSubSub leaveAct = new EvSubSub { dialogPtr = 3, d1 = 2, d2 = 14001 };
				miApplyCompanion.Invoke(null, new object[] { p1, (ushort)12055, leaveAct, "T266Companion" });
			}
			EvSubSub takeAct = new EvSubSub { dialogPtr = 1, d1 = 1, d2 = 1, d3 = 41001, d4 = unchecked((ushort)((-1) << 8)) };
			miApplyItem.Invoke(null, new object[] { p1, (ushort)12055, takeAct, "T266Item" });
			EvSubSub giveAct = new EvSubSub { dialogPtr = 1, d1 = 1, d2 = 1, d3 = 41002, d4 = (ushort)(1 << 8) };
			miApplyItem.Invoke(null, new object[] { p1, (ushort)12055, giveAct, "T266Item" });

			Assert(p1.GetQuestFlag(19011) == 1, "T266 Added new flag 19011=1");
			if (petSeeded) Assert(!p1.HasPet(14001), "T266 Removed companion 14001 before rollback");
			Assert(countItem(41001) == 0 && countItem(41002) == 1, "T266 Item delta applied (took 41001, gave 41002)");

			// Verify FormatCheckpoints reports the recorded snapshot
			string listText = QuestEventEngine.FormatCheckpoints(p1);
			Assert(!string.IsNullOrEmpty(listText) && listText.Contains("#1"), "T266 FormatCheckpoints lists #1 snapshot");

			// Roll back 1 step
			string msg;
			bool ok = QuestEventEngine.RollbackLastQuestCheckpoint(p1, 1, out msg);
			Assert(ok, "T266 RollbackLastQuestCheckpoint returned true: " + msg);
			Assert(p1.GetQuestFlag(19010) == 2, "T266 Restored flag 19010 back to 2 (got " + p1.GetQuestFlag(19010) + ")");
			Assert(p1.GetQuestFlag(19011) == 0, "T266 Zeroed newly added flag 19011 back to 0 (got " + p1.GetQuestFlag(19011) + ")");
			if (petSeeded)
			{
				PetData restoredPet = p1.GetPetByNpcId(14001);
				Assert(restoredPet != null, "T266 Restored missing companion 14001");
				Assert(restoredPet.Amity == 88 && restoredPet.TotalExp == expectedExp,
					"T266 Restored exact PetData (amity=" + restoredPet.Amity + ", exp=" + restoredPet.TotalExp + ")");
			}
			Assert(countItem(41001) == 1 && countItem(41002) == 0,
				"T266 Reverted quest item deltas (41001 restored=" + countItem(41001) + ", 41002 reclaimed=" + countItem(41002) + ")");

			// Second rollback should fail because the snapshot was consumed
			string msg2;
			Assert(!QuestEventEngine.RollbackLastQuestCheckpoint(p1, 1, out msg2), "T266 Consumed snapshot cannot be rolled back twice");
		}
		finally
		{
			p1.SetQuestFlag(19010, orig19010);
			p1.SetQuestFlag(19011, orig19011);
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			if (!hadPet14001 && p1.HasPet(14001)) p1.RemovePetByNpcId(14001, false);
			QuestEventEngine.ClearPlayerState(cid1);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T267_Quest_Dp2NpcPoseAndEmoteActions(Phase4Ctx c)
	{
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		Console.WriteLine("[Test 267] dp=2 NPC Pose/Emote (AC 22,7/8/9) & Facing (AC 20,1 MODE=11)");

		int orig13098 = p1.GetQuestFlag(13098);
		int orig13099 = p1.GetQuestFlag(13099);
		FieldInfo fiMaps = typeof(EveEventLoader).GetField("_maps", BindingFlags.NonPublic | BindingFlags.Static);
		Dictionary<ushort, EvMap> mapsDict = (Dictionary<ushort, EvMap>)fiMaps.GetValue(null);
		const ushort synMapId = 65533;

		try
		{
			// 1. Verify map 12055 pe=1 (13098 == 4, 13099 == 0) emits AC 22,9 (click=4/5/6, action=26, param=1)
			QuestEventEngine.ClearPlayerState(cid1);
			p1.SetQuestFlag(13098, 4);
			p1.SetQuestFlag(13099, 0);
			DrainOutgoingPackets(p1);
			QuestEventEngine.ApplyPreEvents(p1, 12055);
			List<byte[]> preOut = DrainOutgoingPackets(p1);
			bool gotPose4 = false, gotPose5 = false, gotPose6 = false;
			for (int i = 0; i < preOut.Count; i++)
			{
				byte[] b = preOut[i];
				if (b.Length >= 10 && b[4] == 22 && b[5] == 9 && b[8] == 26 && b[9] == 1)
				{
					ushort clickId = BitConverter.ToUInt16(b, 6);
					if (clickId == 4) gotPose4 = true;
					else if (clickId == 5) gotPose5 = true;
					else if (clickId == 6) gotPose6 = true;
				}
			}
			Assert(gotPose4 && gotPose5 && gotPose6,
				"T267 map=12055 pe=1 emitted AC 22,9 action=26 param=1 for clicks 4,5,6 (got " + gotPose4 + "," + gotPose5 + "," + gotPose6 + ")");

			// 2. Verify AdvanceSession dp=2 d2=4/7/8 (fire-and-forget) & d2=10 (locked MODE=11 + missing target guard)
			QuestEventEngine.ClearPlayerState(cid1);
			EvMap synMap = new EvMap();
			EvEvent synEv = new EvEvent { clickID = 1, ubyte1 = 0 };
			EvSub synSub = new EvSub { subIndex = 1, words = new ushort[6] { 0, 0, 0, 0, 0, (ushort)(1 << 8) } };
			synSub.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 2, d1 = 4, d2 = 4, d3 = 16, d4 = 0 });
			synSub.items.Add(new EvSubSub { subsubIndex = 2, dialogPtr = 2, d1 = 5, d2 = 7, d3 = 26, d4 = 256 });
			synSub.items.Add(new EvSubSub { subsubIndex = 3, dialogPtr = 2, d1 = 6, d2 = 8, d3 = 3, d4 = 0 });
			synSub.items.Add(new EvSubSub { subsubIndex = 4, dialogPtr = 2, d1 = 4, d2 = 10, d3 = 2, d4 = 0, dw2 = 999 });
			synSub.items.Add(new EvSubSub { subsubIndex = 5, dialogPtr = 2, d1 = 4, d2 = 10, d3 = 3, d4 = 0, dw2 = 6 });
			synEv.subs.Add(synSub);
			synMap.events[1] = synEv;
			EvNpc synNpc = new EvNpc { clickId = 1, npcId = 9999 };
			synNpc.ev.Add(1);
			mapsDict[synMapId] = synMap;

			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, synMapId, 1, synNpc), "T267 Started synthetic dp=2 interaction");
			List<byte[]> firstOut = DrainOutgoingPackets(p1);
			bool gotAc22_8 = false, gotAc22_9 = false, gotAc22_7 = false, gotLock = false, gotUnexpectedMode11 = false;
			for (int i = 0; i < firstOut.Count; i++)
			{
				byte[] b = firstOut[i];
				if (b.Length >= 9 && b[4] == 22 && b[5] == 8 && BitConverter.ToUInt16(b, 6) == 4 && b[8] == 16) gotAc22_8 = true;
				if (b.Length >= 10 && b[4] == 22 && b[5] == 9 && BitConverter.ToUInt16(b, 6) == 5 && b[8] == 26 && b[9] == 1) gotAc22_9 = true;
				if (b.Length >= 9 && b[4] == 22 && b[5] == 7 && BitConverter.ToUInt16(b, 6) == 6 && b[8] == 3) gotAc22_7 = true;
				if (b.Length >= 6 && b[4] == 20 && b[5] == 7) gotLock = true;
				if (b.Length >= 19 && b[4] == 20 && b[5] == 1 && b[10] == 11) gotUnexpectedMode11 = true;
			}
			Assert(gotAc22_8 && gotAc22_9 && gotAc22_7,
				"T267 Emitted fire-and-forget AC 22,8 / 22,9 / 22,7 (" + gotAc22_8 + "," + gotAc22_9 + "," + gotAc22_7 + ")");
			Assert(gotLock && !gotUnexpectedMode11,
				"T267 Skipped missing-NPC d2=10 d3=2 and sent AC 20,7 lock before valid d2=10 d3=3");

			// ACK event lock -> should emit AC 20,1 MODE=11 (click=4, sub=3, param=6) and wait for AC 20,6
			Assert(QuestEventEngine.OnDialogNext(p1), "T267 EventLock AC 20,7 ACK");
			bool wDlg, wMenu;
			int actIdx;
			Assert(QuestEventEngine.GetSessionState(cid1, out wDlg, out wMenu, out actIdx) && wDlg,
				"T267 Session paused WaitingDialog=true after AC 20,1 MODE=11");
			List<byte[]> faceOut = DrainOutgoingPackets(p1);
			bool gotMode11 = false;
			for (int i = 0; i < faceOut.Count; i++)
			{
				byte[] b = faceOut[i];
				if (b.Length >= 19 && b[4] == 20 && b[5] == 1 && b[10] == 11 && b[11] == 4 && b[14] == 3 && BitConverter.ToUInt32(b, 15) == 6u)
				{
					gotMode11 = true;
				}
			}
			Assert(gotMode11, "T267 Emitted AC 20,1 MODE=11 (click=4, sub=3, param=6)");

			// Next ACK finishes the session and sends AC 20,8
			Assert(QuestEventEngine.OnDialogNext(p1), "T267 AC 20,6 after MODE=11 completed session");
			List<byte[]> endOut = DrainOutgoingPackets(p1);
			bool gotEnd = false;
			for (int i = 0; i < endOut.Count; i++)
			{
				byte[] b = endOut[i];
				if (b.Length >= 6 && b[4] == 20 && b[5] == 8) gotEnd = true;
			}
			Assert(gotEnd, "T267 Emitted AC 20,8 unlock after MODE=11 completed");
		}
		finally
		{
			mapsDict.Remove(synMapId);
			p1.SetQuestFlag(13098, orig13098);
			p1.SetQuestFlag(13099, orig13099);
			QuestEventEngine.ClearPlayerState(cid1);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T269_Quest_AC20Recv9DispatchesMenuChoice(Phase4Ctx c)
	{
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		Console.WriteLine("[Test 269] AC20.ProcessPkt Recv9 end-to-end dispatches menu choice (map=12054 click=1 shop)");

		Game.IMap prevMap = p1.CurMap;
		Wonderland_Private_Server.ActionCodes.AC20 ac20 = new Wonderland_Private_Server.ActionCodes.AC20();
		FieldInfo fiLastClick = typeof(Wonderland_Private_Server.ActionCodes.AC20).GetField("_lastNpcClick", BindingFlags.NonPublic | BindingFlags.Static);
		Func<byte[], RecievePacket> makePktAfterAc = delegate(byte[] raw)
		{
			RecievePacket rp = new RecievePacket(raw);
			rp.Unpack8();
			return rp;
		};
		Action clearClickCooldown = delegate()
		{
			if (fiLastClick != null)
			{
				System.Collections.Concurrent.ConcurrentDictionary<string, DateTime> dict =
					fiLastClick.GetValue(null) as System.Collections.Concurrent.ConcurrentDictionary<string, DateTime>;
				if (dict != null)
				{
					DateTime removed;
					dict.TryRemove(cid1 + ":12054:1", out removed);
				}
			}
		};

		try
		{
			p1.CurMap = new GenericMap(12054);

			// Cycle 1: choice 30 (Buy)
			QuestEventEngine.ClearPlayerState(cid1);
			clearClickCooldown();
			DrainOutgoingPackets(p1);

			ac20.ProcessPkt(p1, makePktAfterAc(new byte[] { 244, 68, 4, 0, 20, 1, 1, 0 }));
			List<byte[]> out1 = DrainOutgoingPackets(p1);
			bool gotLock1 = out1.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 7; });
			Assert(gotLock1, "T269 Cycle 1: AC 20,1 click=1 emitted AC 20,7 lock");

			ac20.ProcessPkt(p1, makePktAfterAc(new byte[] { 244, 68, 2, 0, 20, 6 }));
			List<byte[]> out2 = DrainOutgoingPackets(p1);
			bool gotMenu1 = out2.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 1; });
			bool wDlg1, wMenu1;
			int actIdx1;
			Assert(gotMenu1 && QuestEventEngine.GetSessionState(cid1, out wDlg1, out wMenu1, out actIdx1) && wMenu1,
				"T269 Cycle 1: AC 20,6 emitted AC 20,1 menu and set WaitingMenu=true");

			ac20.ProcessPkt(p1, makePktAfterAc(new byte[] { 244, 68, 3, 0, 20, 9, 30 }));
			List<byte[]> out3 = DrainOutgoingPackets(p1);
			bool gotBuyShop = out3.Exists(delegate(byte[] b) { return b.Length >= 11 && b[4] == 20 && b[5] == 1 && b[10] == 6; });
			Assert(gotBuyShop, "T269 Cycle 1: AC 20,9 choice=30 dispatched through Recv9 and emitted AC 20,1 MODE=6 (buy shop), got " + out3.Count + " pkts");
			Assert(!QuestEventEngine.HasActiveSession(cid1), "T269 Cycle 1: buy store group cleared active session");

			// Cycle 2: choice 31 (Sell)
			QuestEventEngine.ClearPlayerState(cid1);
			clearClickCooldown();
			DrainOutgoingPackets(p1);

			ac20.ProcessPkt(p1, makePktAfterAc(new byte[] { 244, 68, 4, 0, 20, 1, 1, 0 }));
			DrainOutgoingPackets(p1);
			ac20.ProcessPkt(p1, makePktAfterAc(new byte[] { 244, 68, 2, 0, 20, 6 }));
			DrainOutgoingPackets(p1);

			ac20.ProcessPkt(p1, makePktAfterAc(new byte[] { 244, 68, 3, 0, 20, 9, 31 }));
			List<byte[]> out4 = DrainOutgoingPackets(p1);
			bool gotSellShop = out4.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 27 && (b[5] == 3 || b[5] == 4); });
			Assert(gotSellShop, "T269 Cycle 2: AC 20,9 choice=31 dispatched through Recv9 and emitted AC 27,3/4 (sell shop), got " + out4.Count + " pkts");
		}
		finally
		{
			p1.CurMap = prevMap;
			QuestEventEngine.ClearPlayerState(cid1);
			clearClickCooldown();
			DrainOutgoingPackets(p1);
		}
	}

	public static void T270_Quest_PostInteractionNonInteractiveChainBranch(Phase4Ctx c)
	{
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		Console.WriteLine("[Test 270] Post-interaction non-interactive ChainBranch (map=11156 lever->chest & negative guard)");

		Game.IMap prevMap = p1.CurMap;
		int orig10038 = p1.GetQuestFlag(10038);
		int orig10039 = p1.GetQuestFlag(10039);
		int origSynFlag = p1.GetQuestFlag(59990);
		int origSynDoneFlag = p1.GetQuestFlag(59991);
		FieldInfo fiMaps = typeof(EveEventLoader).GetField("_maps", BindingFlags.NonPublic | BindingFlags.Static);
		Dictionary<ushort, EvMap> mapsDict = (Dictionary<ushort, EvMap>)fiMaps.GetValue(null);
		const ushort synMapId = 65532;

		try
		{
			// Part 1: Real map=11156 click=2 (地下密室 lever): SUB#1 plays cutscene dp=8 & sets 10038=4 -> must chain to SUB#3 PropVis click=1 show=True
			p1.CurMap = new GenericMap(11156);
			QuestEventEngine.ClearPlayerState(cid1);
			p1.SetQuestFlag(10038, 2);
			p1.SetQuestFlag(10039, 0);
			DrainOutgoingPackets(p1);

			EvNpc lever = EveEventLoader.GetNpc(11156, 2);
			Assert(lever != null, "T270 Loaded map=11156 click=2 lever");
			Assert(QuestEventEngine.StartNpcInteraction(p1, 11156, 2, lever), "T270 Started lever interaction");

			// First pass emits PropState click=2 state=1 and AC 20,7 lock before cutscene
			List<byte[]> lockOut = DrainOutgoingPackets(p1);
			bool gotLock = lockOut.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 7; });
			Assert(gotLock, "T270 Sent AC 20,7 lock before cutscene");

			// ACK lock -> sends cutscene (AC 20,1)
			Assert(QuestEventEngine.OnDialogNext(p1), "T270 ACK lock");
			List<byte[]> styOut = DrainOutgoingPackets(p1);
			bool gotCutscene = styOut.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 1; });
			Assert(gotCutscene, "T270 Sent AC 20,1 cutscene");

			// ACK cutscene -> sets 10038=4 AND chains to SUB#3 emitting AC 22,11 (show click=1 chest)
			Assert(QuestEventEngine.OnDialogNext(p1), "T270 ACK cutscene");
			List<byte[]> endOut = DrainOutgoingPackets(p1);
			bool gotShowChest = endOut.Exists(delegate(byte[] b) { return b.Length >= 8 && b[4] == 22 && b[5] == 11 && BitConverter.ToUInt16(b, 6) == 1; });
			bool gotUnlock = endOut.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; });
			Assert(p1.GetQuestFlag(10038) == 4 && gotShowChest && gotUnlock,
				"T270 Chained SUB#1->SUB#3 after cutscene: flag 10038=4, emitted AC 22,11 show click=1 (gotShow=" + gotShowChest + ", gotUnlock=" + gotUnlock + ")");

			// Part 2: Negative guard - post-completion interactive follow-up branch (odd flag 59991==1) must NOT auto-chain after ShowedInteraction
			QuestEventEngine.ClearPlayerState(cid1);
			p1.SetQuestFlag(59990, 1);
			p1.SetQuestFlag(59991, 0);
			EvMap synMap = new EvMap();
			EvEvent synEv = new EvEvent { clickID = 1, ubyte1 = 0 };
			EvSub sub1 = new EvSub { subIndex = 1, words = new ushort[6] { 59990, 1, 1, 261, 0, 256 } };
			sub1.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 8, d1 = 1, d2 = 0, d3 = 0, d4 = 41216, dw1 = 58 });
			sub1.items.Add(new EvSubSub { subsubIndex = 2, dialogPtr = 5, d1 = 59990, d2 = 2, d3 = 1, d4 = 0 });
			sub1.items.Add(new EvSubSub { subsubIndex = 3, dialogPtr = 5, d1 = 59991, d2 = 1, d3 = 1, d4 = 256 });
			EvSub sub2 = new EvSub { subIndex = 2, words = new ushort[6] { 59991, 1, 1, 261, 0, 256 } };
			sub2.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 8, d1 = 1, d2 = 0, d3 = 0, d4 = 41216, dw1 = 59 });
			synEv.subs.Add(sub1);
			synEv.subs.Add(sub2);
			synMap.events[1] = synEv;
			EvNpc synNpc = new EvNpc { clickId = 1, npcId = 9999 };
			synNpc.ev.Add(1);
			mapsDict[synMapId] = synMap;
			p1.CurMap = new GenericMap(synMapId);

			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, synMapId, 1, synNpc), "T270 NegGuard started");
			DrainOutgoingPackets(p1); // lock
			Assert(QuestEventEngine.OnDialogNext(p1), "T270 NegGuard ACK lock");
			List<byte[]> dlg1 = DrainOutgoingPackets(p1);
			Assert(dlg1.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 1; }), "T270 NegGuard sent first dialog");

			Assert(QuestEventEngine.OnDialogNext(p1), "T270 NegGuard ACK first dialog");
			List<byte[]> after1 = DrainOutgoingPackets(p1);
			bool gotSecondDlg = after1.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 1; });
			bool gotEndUnlock = after1.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; });
			Assert(p1.GetQuestFlag(59990) == 0 && p1.GetQuestFlag(59991) == 1 && !gotSecondDlg && gotEndUnlock,
				"T270 NegGuard blocked auto-chain into post-completion interactive follow-up branch (gotDlg2=" + gotSecondDlg + ", gotUnlock=" + gotEndUnlock + ")");
		}
		finally
		{
			mapsDict.Remove(synMapId);
			p1.CurMap = prevMap;
			p1.SetQuestFlag(10038, orig10038);
			p1.SetQuestFlag(10039, orig10039);
			p1.SetQuestFlag(59990, origSynFlag);
			p1.SetQuestFlag(59991, origSynDoneFlag);
			QuestEventEngine.ClearPlayerState(cid1);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T271_Quest_PasswordLockMiniGameDp9D13ToClient15(Phase4Ctx c)
	{
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		Console.WriteLine("[Test 271] map=11186 dp=9 d1=13 -> client AC 57,1,15 (TSport_MemoryGame) & win result branch SUB#13");

		Game.IMap prevMap = p1.CurMap;
		int orig20038 = p1.GetQuestFlag(20038);
		int orig20039 = p1.GetQuestFlag(20039);
		int orig34148 = 0;
		for (byte s = 1; s <= 50; s++)
		{
			Game.Code.InvItem it = p1.Inv[s];
			if (it != null && it.ItemID == 34148) orig34148 += it.Ammt;
		}
		Wonderland_Private_Server.ActionCodes.AC57 ac57 = new Wonderland_Private_Server.ActionCodes.AC57();
		MethodInfo miClearMg = typeof(Wonderland_Private_Server.ActionCodes.AC57).GetMethod("ClearActiveMiniGame", BindingFlags.NonPublic | BindingFlags.Static);

		try
		{
			p1.CurMap = new GenericMap(11186);
			QuestEventEngine.ClearPlayerState(cid1);
			if (miClearMg != null) miClearMg.Invoke(null, new object[] { cid1 });
			p1.SetQuestFlag(20038, 0);
			p1.SetQuestFlag(20039, 0);
			DrainOutgoingPackets(p1);

			EvNpc chest = EveEventLoader.GetNpc(11186, 1);
			Assert(chest != null, "T271 Loaded map=11186 click=1 chest");
			Assert(QuestEventEngine.StartNpcInteraction(p1, 11186, 1, chest), "T271 Started chest interaction");
			DrainOutgoingPackets(p1); // lock
			Assert(QuestEventEngine.OnDialogNext(p1), "T271 ACK lock -> menu");
			bool wDlg, wMenu;
			int actIdx;
			Assert(QuestEventEngine.GetSessionState(cid1, out wDlg, out wMenu, out actIdx) && wMenu,
				"T271 WaitingMenu=true after lock ACK");
			DrainOutgoingPackets(p1);

			// Choose 30 ("要。") -> must send AC 57,1,15 (NOT 13) and keep session waiting minigame
			Assert(QuestEventEngine.OnMenuChoice(p1, 30), "T271 Chose option 30");
			List<byte[]> mgOut = DrainOutgoingPackets(p1);
			bool gotCase15 = mgOut.Exists(delegate(byte[] b) { return b.Length >= 7 && b[4] == 57 && b[5] == 1 && b[6] == 15; });
			bool gotCase13 = mgOut.Exists(delegate(byte[] b) { return b.Length >= 7 && b[4] == 57 && b[5] == 1 && b[6] == 13; });
			Assert(gotCase15 && !gotCase13 && QuestEventEngine.IsWaitingMiniGame(cid1),
				"T271 Sent AC 57,1,15 (TSport_MemoryGame) instead of 13 and set WaitingMiniGame=true (got15=" + gotCase15 + ", got13=" + gotCase13 + ")");

			// Dispatch C->S AC 57,1,1 (win!) -> closes minigame (57,2) and runs SUB#13 (item 34148, flag 20039=1, PropState click=1 state=1)
			RecievePacket winPkt = new RecievePacket(new byte[] { 244, 68, 3, 0, 57, 1, 1 });
			winPkt.Unpack8();
			ac57.ProcessPkt(p1, winPkt);
			List<byte[]> resOut = DrainOutgoingPackets(p1);
			bool gotClose57 = resOut.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 57 && b[5] == 2; });
			bool gotOpenChest = resOut.Exists(delegate(byte[] b) { return b.Length >= 9 && b[4] == 22 && b[5] == 1 && BitConverter.ToUInt16(b, 6) == 1 && b[8] == 1; });
			int after34148 = 0;
			for (byte s = 1; s <= 50; s++)
			{
				Game.Code.InvItem it = p1.Inv[s];
				if (it != null && it.ItemID == 34148) after34148 += it.Ammt;
			}
			Assert(gotClose57 && gotOpenChest && p1.GetQuestFlag(20039) == 1 && after34148 == orig34148 + 1,
				"T271 Win routed to SUB#13: closed 57,2=" + gotClose57 + ", chest state=1=" + gotOpenChest + ", 20039=" + p1.GetQuestFlag(20039) + ", 34148 delta=" + (after34148 - orig34148));
		}
		finally
		{
			p1.CurMap = prevMap;
			p1.SetQuestFlag(20038, orig20038);
			p1.SetQuestFlag(20039, orig20039);
			QuestEventEngine.ClearPlayerState(cid1);
			if (miClearMg != null) miClearMg.Invoke(null, new object[] { cid1 });
			DrainOutgoingPackets(p1);
		}
	}

	public static void T272_Quest_BlindSpotFixes_PropStateChainAndDp9D10D14(Phase4Ctx c)
	{
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		Console.WriteLine("[Test 272] Blind-spot fixes: dp=9 d1=10->13, d1=14->2 & PropState MutatedState ChainBranch");

		Game.IMap prevMap = p1.CurMap;
		int orig21032 = p1.GetQuestFlag(21032);
		int orig12081 = p1.GetQuestFlag(12081);
		int orig12112 = p1.GetQuestFlag(12112);
		FieldInfo fiMaps = typeof(EveEventLoader).GetField("_maps", BindingFlags.NonPublic | BindingFlags.Static);
		Dictionary<ushort, EvMap> mapsDict = (Dictionary<ushort, EvMap>)fiMaps.GetValue(null);
		const ushort synMapId = 65531;
		Wonderland_Private_Server.ActionCodes.AC57 ac57 = new Wonderland_Private_Server.ActionCodes.AC57();
		MethodInfo miClearMg = typeof(Wonderland_Private_Server.ActionCodes.AC57).GetMethod("ClearActiveMiniGame", BindingFlags.NonPublic | BindingFlags.Static);

		try
		{
			// 1. dp=9 d1=10 -> client AC 57,1,13 (TLuckey) on real map=12450 ev=24 (SUB#3: 21032 == 4)
			p1.CurMap = new GenericMap(12450);
			QuestEventEngine.ClearPlayerState(cid1);
			if (miClearMg != null) miClearMg.Invoke(null, new object[] { cid1 });
			p1.SetQuestFlag(21032, 4);
			DrainOutgoingPackets(p1);

			EvNpc npc12450 = new EvNpc { clickId = 24, npcId = 10000 };
			npc12450.ev.Add(24);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 12450, 24, npc12450), "T272 Started map=12450 ev=24");
			DrainOutgoingPackets(p1); // lock
			Assert(QuestEventEngine.OnDialogNext(p1), "T272 map=12450 ACK lock -> dialog 45223");
			DrainOutgoingPackets(p1); // dialog 45223
			Assert(QuestEventEngine.OnDialogNext(p1), "T272 map=12450 ACK dialog -> minigame");
			List<byte[]> out10 = DrainOutgoingPackets(p1);
			bool gotCase13 = out10.Exists(delegate(byte[] b) { return b.Length >= 7 && b[4] == 57 && b[5] == 1 && b[6] == 13; });
			Assert(gotCase13 && QuestEventEngine.IsWaitingMiniGame(cid1),
				"T272 dp=9 d1=10 redirected to AC 57,1,13 (TLuckey) and WaitingMiniGame=true");

			RecievePacket win10 = new RecievePacket(new byte[] { 244, 68, 3, 0, 57, 1, 1 });
			win10.Unpack8();
			ac57.ProcessPkt(p1, win10);
			Assert(p1.GetQuestFlag(21032) == 5, "T272 dp=9 d1=10 win routed to SUB#5 (21032=5, got " + p1.GetQuestFlag(21032) + ")");

			// 2. dp=9 d1=14 -> client AC 57,1,2 (TSport_scotd) on real map=12120 ev=7 (SUB#5: 12081 == 1)
			p1.CurMap = new GenericMap(12120);
			QuestEventEngine.ClearPlayerState(cid1);
			if (miClearMg != null) miClearMg.Invoke(null, new object[] { cid1 });
			p1.SetQuestFlag(12081, 1);
			p1.SetQuestFlag(12112, 0);
			p1.SetQuestFlag(12113, 0);
			DrainOutgoingPackets(p1);

			EvNpc npc12120 = new EvNpc { clickId = 7, npcId = 14482 };
			npc12120.ev.Add(7);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 12120, 7, npc12120), "T272 Started map=12120 ev=7");
			// Advance through dialogs/lock until minigame packet arrives
			bool gotCase2 = false;
			for (int step = 0; step < 20; step++)
			{
				List<byte[]> buf = DrainOutgoingPackets(p1);
				if (buf.Exists(delegate(byte[] b) { return b.Length >= 7 && b[4] == 57 && b[5] == 1 && b[6] == 2; }))
				{
					gotCase2 = true;
					break;
				}
				if (!QuestEventEngine.OnDialogNext(p1)) break;
			}
			Assert(gotCase2 && QuestEventEngine.IsWaitingMiniGame(cid1),
				"T272 dp=9 d1=14 redirected to AC 57,1,2 (TSport_scotd) and WaitingMiniGame=true");

			RecievePacket win14 = new RecievePacket(new byte[] { 244, 68, 3, 0, 57, 1, 1 });
			win14.Unpack8();
			ac57.ProcessPkt(p1, win14);
			for (int step = 0; step < 15 && p1.GetQuestFlag(12113) == 0; step++)
			{
				if (!QuestEventEngine.OnDialogNext(p1)) break;
			}
			Assert(p1.GetQuestFlag(12113) == 1 && p1.GetQuestFlag(12112) == 0,
				"T272 dp=9 d1=14 win routed to SUB#13 and chained SUB#20 reward (12113=" + p1.GetQuestFlag(12113) + ", 12112=" + p1.GetQuestFlag(12112) + ")");

			// 3. PropState-only mutation sets MutatedState=true and triggers ChainBranch
			QuestEventEngine.ClearPlayerState(cid1);
			EvMap synMap = new EvMap();
			EvEvent synEv = new EvEvent { clickID = 1, ubyte1 = 0 };
			EvSub sub1 = new EvSub { subIndex = 1, words = new ushort[6] { 1, 3, 0, 5, 0, 256 } };
			sub1.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 2, d1 = 1, d2 = 5, d3 = 1, d4 = 256 });
			EvSub sub2 = new EvSub { subIndex = 2, words = new ushort[6] { 1, 3, 0, 261, 0, 256 } };
			sub2.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 2, d1 = 2, d2 = 3, d3 = 1, d4 = 65280, dw1 = 255 });
			synEv.subs.Add(sub1);
			synEv.subs.Add(sub2);
			synMap.events[1] = synEv;
			EvNpc synNpc = new EvNpc { clickId = 1, npcId = 19014 };
			synNpc.ev.Add(1);
			mapsDict[synMapId] = synMap;
			p1.CurMap = new GenericMap(synMapId);
			QuestEventEngine.SetPropState(p1, synMapId, 1, 0);
			DrainOutgoingPackets(p1);

			Assert(QuestEventEngine.StartNpcInteraction(p1, synMapId, 1, synNpc), "T272 PropState chain started");
			List<byte[]> propOut = DrainOutgoingPackets(p1);
			bool gotShowClick2 = propOut.Exists(delegate(byte[] b) { return b.Length >= 8 && b[4] == 22 && b[5] == 11 && BitConverter.ToUInt16(b, 6) == 2; });
			Assert(gotShowClick2, "T272 PropState-only mutation triggered ChainBranch and emitted AC 22,11 (show click=2)");
		}
		finally
		{
			mapsDict.Remove(synMapId);
			p1.CurMap = prevMap;
			p1.SetQuestFlag(21032, orig21032);
			p1.SetQuestFlag(12081, orig12081);
			p1.SetQuestFlag(12112, orig12112);
			QuestEventEngine.ClearPlayerState(cid1);
			if (miClearMg != null) miClearMg.Invoke(null, new object[] { cid1 });
			DrainOutgoingPackets(p1);
		}
	}

	public static void T273_Quest_AutoPropBreakSkipsFailAndExplicitEvents(Phase4Ctx c)
	{
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		Console.WriteLine("[Test 273] AutoPropBreak skips cancel/fail & explicit SetPropState events, still breaks pure props");

		Game.IMap prevMap = p1.CurMap;
		int orig20038 = p1.GetQuestFlag(20038);
		int orig20039 = p1.GetQuestFlag(20039);
		Wonderland_Private_Server.ActionCodes.AC57 ac57 = new Wonderland_Private_Server.ActionCodes.AC57();
		MethodInfo miClearMg = typeof(Wonderland_Private_Server.ActionCodes.AC57).GetMethod("ClearActiveMiniGame", BindingFlags.NonPublic | BindingFlags.Static);

		try
		{
			// 1. map=11186 click=1 ev=2: cancel/fail minigame (AC 57,1,0) MUST NOT open/unlock chest
			p1.CurMap = new GenericMap(11186);
			QuestEventEngine.ClearPlayerState(cid1);
			if (miClearMg != null) miClearMg.Invoke(null, new object[] { cid1 });
			p1.SetQuestFlag(20038, 0);
			p1.SetQuestFlag(20039, 0);
			DrainOutgoingPackets(p1);

			EvNpc chest = EveEventLoader.GetNpc(11186, 1);
			Assert(chest != null, "T273 Loaded map=11186 click=1 chest");
			Assert(QuestEventEngine.StartNpcInteraction(p1, 11186, 1, chest), "T273 Started chest interaction");
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.OnDialogNext(p1), "T273 ACK lock -> menu");
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.OnMenuChoice(p1, 30), "T273 Chose option 30 to open minigame");
			DrainOutgoingPackets(p1);

			RecievePacket cancelPkt = new RecievePacket(new byte[] { 244, 68, 3, 0, 57, 1, 0 });
			cancelPkt.Unpack8();
			ac57.ProcessPkt(p1, cancelPkt);
			List<byte[]> cancelOut = DrainOutgoingPackets(p1);
			// Advance fail dialog (d2=11033) to completion
			for (int step = 0; step < 3; step++)
			{
				if (!QuestEventEngine.OnDialogNext(p1)) break;
				cancelOut.AddRange(DrainOutgoingPackets(p1));
			}

			bool gotBrokenChest = cancelOut.Exists(delegate(byte[] b)
			{
				return b.Length >= 9 && b[4] == 22 && b[5] == 1 && BitConverter.ToUInt16(b, 6) == 1 && b[8] == 1;
			});
			byte propStateAfterCancel = QuestEventEngine.GetPropState(p1, 11186, 1);
			bool hasUnlockAfterCancel = p1.HasUnlock(11186, 2);
			Assert(!gotBrokenChest && propStateAfterCancel == 0 && !hasUnlockAfterCancel,
				"T273 Cancel did NOT break chest (got22_1_1=" + gotBrokenChest + ", propState=" + propStateAfterCancel + ", hasUnlock=" + hasUnlockAfterCancel + ")");

			// Re-clicking the chest must still open the prompt normally
			Assert(QuestEventEngine.StartNpcInteraction(p1, 11186, 1, chest), "T273 Re-clicked chest and reopened prompt");
			DrainOutgoingPackets(p1);

			// 2. Pure breakable prop without explicit dp=2,d2=5 (map=11003 click=1 ev=15) MUST still AutoPropBreak on item grant
			QuestEventEngine.ClearPlayerState(cid1);
			p1.CurMap = new GenericMap(11003);
			QuestEventEngine.SetPropState(p1, 11003, 1, 0);
			EvNpc prop = EveEventLoader.GetNpc(11003, 1);
			Assert(prop != null, "T273 Loaded map=11003 click=1 prop");
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 11003, 1, prop), "T273 Interacted with map=11003 click=1");
			List<byte[]> propOut = DrainOutgoingPackets(p1);
			for (int step = 0; step < 3; step++)
			{
				if (!QuestEventEngine.OnDialogNext(p1)) break;
				propOut.AddRange(DrainOutgoingPackets(p1));
			}
			bool gotPropBreak = propOut.Exists(delegate(byte[] b)
			{
				return b.Length >= 9 && b[4] == 22 && b[5] == 1 && BitConverter.ToUInt16(b, 6) == 1 && b[8] == 1;
			});
			byte propStateAfterBreak = QuestEventEngine.GetPropState(p1, 11003, 1);
			Assert(gotPropBreak && propStateAfterBreak == 1,
				"T273 Pure breakable prop auto-broke after item grant (got22_1_1=" + gotPropBreak + ", propState=" + propStateAfterBreak + ")");
		}
		finally
		{
			p1.CurMap = prevMap;
			p1.SetQuestFlag(20038, orig20038);
			p1.SetQuestFlag(20039, orig20039);
			QuestEventEngine.ClearPlayerState(cid1);
			if (miClearMg != null) miClearMg.Invoke(null, new object[] { cid1 });
			DrainOutgoingPackets(p1);
		}
	}

	public static void T274_Quest_MenuChoiceCloseAckDoesNotSkipCutsceneOrDialog(Phase4Ctx c)
	{
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		Console.WriteLine("[Test 274] map=11015 click=2 ev=8 menu-close AC 20,6 must NOT skip StoryCutscene sty=128 into battle");

		Game.IMap prevMap = p1.CurMap;
		int orig13024 = p1.GetQuestFlag(13024);
		int orig13025 = p1.GetQuestFlag(13025);

		try
		{
			BattleManager.ForceClear(cid1);
			p1.CurMap = new GenericMap(11015);
			QuestEventEngine.ClearPlayerState(cid1);
			p1.SetQuestFlag(13024, 9);
			p1.SetQuestFlag(13025, 0);
			DrainOutgoingPackets(p1);

			EvNpc priest = EveEventLoader.GetNpc(11015, 2);
			Assert(priest != null, "T274 Loaded map=11015 click=2 priest");
			Assert(QuestEventEngine.StartNpcInteraction(p1, 11015, 2, priest), "T274 Started priest interaction");
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.OnDialogNext(p1), "T274 ACK EventLock -> menu group=3");
			bool wDlg, wMenu;
			int actIdx;
			Assert(QuestEventEngine.GetSessionState(cid1, out wDlg, out wMenu, out actIdx) && wMenu,
				"T274 WaitingMenu=true after lock ACK");
			DrainOutgoingPackets(p1);

			// Choose 30 -> SUB#11 sets 13024=10, chains SUB#13 -> StoryCutscene sty=128 (NOT battle yet!)
			Assert(QuestEventEngine.OnMenuChoice(p1, 30), "T274 Chose option 30");
			List<byte[]> choiceOut = DrainOutgoingPackets(p1);
			bool gotSty = choiceOut.Exists(delegate(byte[] b) { return b.Length >= 8 && b[4] == 20 && b[5] == 1; });
			Assert(p1.GetQuestFlag(13024) == 10 && gotSty && !BattleManager.IsInBattle(cid1),
				"T274 Chained to SUB#13 StoryCutscene sty=128 without starting battle");
			Assert(QuestEventEngine.GetSessionState(cid1, out wDlg, out wMenu, out actIdx) && wDlg && !wMenu,
				"T274 WaitingDialog=true while cutscene sty=128 plays");

			// Automatic client menu-close AC 20,6 -> MUST be absorbed, cutscene NOT skipped!
			Assert(QuestEventEngine.OnDialogNext(p1), "T274 Trailing menu-close AC 20,6 absorbed");
			Assert(!BattleManager.IsInBattle(cid1)
				&& QuestEventEngine.GetSessionState(cid1, out wDlg, out wMenu, out actIdx) && wDlg,
				"T274 Trailing menu-close AC 20,6 did NOT skip sty=128 into battle");

			// Real cutscene-finish AC 20,6 -> NOW battle starts
			Assert(QuestEventEngine.OnDialogNext(p1), "T274 Cutscene finish ACK processed");
			Assert(BattleManager.IsInBattle(cid1), "T274 Guards battle started after cutscene sty=128 finished");

			// T274b: map=11186 click=1 ev=2 cancel (AC 57,1,0) -> trailing AC 20,6 after AC 57,2 must NOT skip fail dialog 11033
			BattleManager.ForceClear(cid1);
			QuestEventEngine.ClearPlayerState(cid1);
			p1.CurMap = new GenericMap(11186);
			int orig20038 = p1.GetQuestFlag(20038);
			int orig20039 = p1.GetQuestFlag(20039);
			try
			{
				p1.SetQuestFlag(20038, 0);
				p1.SetQuestFlag(20039, 0);
				DrainOutgoingPackets(p1);

				EvNpc chest = EveEventLoader.GetNpc(11186, 1);
				Assert(chest != null && QuestEventEngine.StartNpcInteraction(p1, 11186, 1, chest), "T274b Started map=11186 chest");
				Assert(QuestEventEngine.OnDialogNext(p1), "T274b ACK EventLock -> menu");
				Assert(QuestEventEngine.OnMenuChoice(p1, 30), "T274b Chose option 30 -> open minigame");
				DrainOutgoingPackets(p1);

				Wonderland_Private_Server.ActionCodes.AC57 ac57 = new Wonderland_Private_Server.ActionCodes.AC57();
				RecievePacket cancelPkt = new RecievePacket(new byte[] { 244, 68, 3, 0, 57, 1, 0 });
				cancelPkt.Unpack8();
				ac57.ProcessPkt(p1, cancelPkt);
				DrainOutgoingPackets(p1);

				Assert(QuestEventEngine.GetSessionState(cid1, out wDlg, out wMenu, out actIdx) && wDlg && !wMenu,
					"T274b Entered fail dialog 11033 (WaitingDialog=true)");
				// Automatic trailing AC 20,6 after AC 57,2 MUST be absorbed cleanly
				Assert(QuestEventEngine.OnDialogNext(p1), "T274b Trailing AC 20,6 after AC 57,2 absorbed");
				List<byte[]> afterAbsorb = DrainOutgoingPackets(p1);
				bool prematureUnlock = afterAbsorb.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; });
				Assert(!prematureUnlock && QuestEventEngine.GetSessionState(cid1, out wDlg, out wMenu, out actIdx) && wDlg,
					"T274b Fail dialog 11033 NOT skipped by trailing AC 20,6");
				// Player clicks next -> closes dialog 11033 and emits AC 20,8
				Assert(QuestEventEngine.OnDialogNext(p1), "T274b Player finished fail dialog 11033");
				List<byte[]> afterFinish = DrainOutgoingPackets(p1);
				bool gotFinalUnlock = afterFinish.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; });
				Assert(gotFinalUnlock, "T274b Emitted AC 20,8 after player closed fail dialog 11033");
			}
			finally
			{
				p1.SetQuestFlag(20038, orig20038);
				p1.SetQuestFlag(20039, orig20039);
				MethodInfo miClearMg = typeof(Wonderland_Private_Server.ActionCodes.AC57).GetMethod("ClearActiveMiniGame", BindingFlags.NonPublic | BindingFlags.Static);
				if (miClearMg != null) miClearMg.Invoke(null, new object[] { cid1 });
			}
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			p1.CurMap = prevMap;
			p1.SetQuestFlag(13024, orig13024);
			p1.SetQuestFlag(13025, orig13025);
			QuestEventEngine.ClearPlayerState(cid1);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T275_Quest_WaitStateAndTimingRegressionMatrix(Phase4Ctx c)
	{
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		Console.WriteLine("[Test 275] QuestWaitState convergence & timing regression matrix (menu/cutscene/battle/minigame/warp/shop)");

		Game.IMap prevMap = p1.CurMap;
		FieldInfo fiMaps = typeof(EveEventLoader).GetField("_maps", BindingFlags.NonPublic | BindingFlags.Static);
		Dictionary<ushort, EvMap> mapsDict = (Dictionary<ushort, EvMap>)fiMaps.GetValue(null);
		FieldInfo fiSessions = typeof(QuestEventEngine).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static);
		System.Collections.Concurrent.ConcurrentDictionary<uint, QuestEventEngine.EventSession> sessions =
			(System.Collections.Concurrent.ConcurrentDictionary<uint, QuestEventEngine.EventSession>)fiSessions.GetValue(null);
		FieldInfo fiLastClick = typeof(Wonderland_Private_Server.ActionCodes.AC20).GetField("_lastNpcClick", BindingFlags.NonPublic | BindingFlags.Static);
		MethodInfo miClearMg = typeof(Wonderland_Private_Server.ActionCodes.AC57).GetMethod("ClearActiveMiniGame", BindingFlags.NonPublic | BindingFlags.Static);
		Wonderland_Private_Server.ActionCodes.AC20 ac20 = new Wonderland_Private_Server.ActionCodes.AC20();
		Wonderland_Private_Server.ActionCodes.AC57 ac57 = new Wonderland_Private_Server.ActionCodes.AC57();
		const ushort synMapId = 65532;

		Func<byte[], RecievePacket> makePktAfterAc = delegate(byte[] rawPkt)
		{
			RecievePacket rp = new RecievePacket(rawPkt);
			rp.Unpack8();
			return rp;
		};
		Action<ushort, ushort> clearClickCooldown = delegate(ushort mapId, ushort clickId)
		{
			if (fiLastClick != null)
			{
				System.Collections.Concurrent.ConcurrentDictionary<string, DateTime> dict =
					fiLastClick.GetValue(null) as System.Collections.Concurrent.ConcurrentDictionary<string, DateTime>;
				if (dict != null)
				{
					DateTime removed;
					dict.TryRemove(cid1 + ":" + mapId + ":" + clickId, out removed);
				}
			}
		};

		try
		{
			// 0. EventSession QuestWaitState exclusivity & compatibility properties
			QuestEventEngine.EventSession probe = new QuestEventEngine.EventSession();
			Assert(probe.WaitState == QuestEventEngine.QuestWaitState.None && !probe.WaitingDialog && !probe.WaitingMenu,
				"T275-0 Default WaitState is None");
			probe.WaitingMenu = true;
			probe.PendingMenuGroupId = 9;
			Assert(probe.WaitState == QuestEventEngine.QuestWaitState.Menu && probe.WaitingMenu && !probe.WaitingDialog,
				"T275-0 WaitingMenu=true sets WaitState=Menu");
			probe.SetWaitState(QuestEventEngine.QuestWaitState.Dialog);
			probe.ArmIgnoreNextMenuCloseAckIfInteractive();
			Assert(probe.WaitState == QuestEventEngine.QuestWaitState.Dialog && !probe.WaitingMenu
				&& probe.PendingMenuGroupId == 0 && probe.IgnoreNextMenuCloseAck,
				"T275-0 Transition to Dialog cleared PendingMenuGroupId and armed IgnoreNextMenuCloseAck");
			probe.SetWaitState(QuestEventEngine.QuestWaitState.Battle);
			Assert(probe.WaitState == QuestEventEngine.QuestWaitState.Battle && probe.WaitingBattle && !probe.WaitingDialog
				&& !probe.IgnoreNextMenuCloseAck,
				"T275-0 Transition to Battle cleared IgnoreNextMenuCloseAck and WaitingDialog");
			probe.ClearWaitState();
			Assert(probe.WaitState == QuestEventEngine.QuestWaitState.None && !probe.WaitingBattle && !probe.IgnoreNextMenuCloseAck,
				"T275-0 ClearWaitState resets WaitState and IgnoreNextMenuCloseAck");

			// Build synthetic map 65532 for deterministic matrix scenarios 275a-275d
			EvMap synMap = new EvMap();

			// Event 1 (275a): NPC Menu (dp=2 d2=6 -> b[11]==3) -> StoryCutscene (dp=8) -> Dialog #1 -> Dialog #2
			EvEvent ev1 = new EvEvent { clickID = 1, ubyte1 = 0 };
			EvSub ev1Click = new EvSub { subIndex = 1, words = new ushort[6] { 0, 0, 0, 0, 0, 256 } };
			ev1Click.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 2, d1 = 1, d2 = 6, d3 = 5 });
			EvSub ev1Choice = new EvSub { subIndex = 2, words = new ushort[6] { 5, 30, 0, 0, 0, 256 } };
			ev1Choice.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 8, d1 = 1, d4 = (ushort)(128 << 8), dw1 = 0 });
			ev1Choice.items.Add(new EvSubSub { subsubIndex = 2, dialogPtr = 2, d1 = 1, d2 = 1, d3 = 2001 });
			ev1Choice.items.Add(new EvSubSub { subsubIndex = 3, dialogPtr = 2, d1 = 1, d2 = 1, d3 = 2002 });
			ev1.subs.Add(ev1Click);
			ev1.subs.Add(ev1Choice);
			synMap.events[1] = ev1;

			// Event 2 (275b): NPC Menu -> Battle (dp=4) -> Post-battle Dialog (dp=2 d2=1)
			EvEvent ev2 = new EvEvent { clickID = 2, ubyte1 = 0 };
			EvSub ev2Click = new EvSub { subIndex = 1, words = new ushort[6] { 0, 0, 0, 0, 0, 256 } };
			ev2Click.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 2, d1 = 2, d2 = 6, d3 = 6 });
			EvSub ev2Choice = new EvSub { subIndex = 2, words = new ushort[6] { 6, 30, 0, 0, 0, 256 } };
			ev2Choice.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 4, d1 = 1, d2 = 1 });
			ev2Choice.items.Add(new EvSubSub { subsubIndex = 2, dialogPtr = 2, d1 = 2, d2 = 1, d3 = 2010 });
			ev2.subs.Add(ev2Click);
			ev2.subs.Add(ev2Choice);
			synMap.events[2] = ev2;

			// Event 3 (275c): Prop MiniGame cancel/fail -> Fail Dialog (no explicit dp=2,d2=5; must NOT AutoPropBreak)
			EvEvent ev3 = new EvEvent { clickID = 3, ubyte1 = 0 };
			EvSub ev3Click = new EvSub { subIndex = 1, words = new ushort[6] { 3, 3, 0, 5, 0, 256 } };
			ev3Click.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 9, d1 = 3, d2 = 10000, d3 = 1 });
			// 2-condition AND branch (Head carries items + condCount=2; extra cond has empty items): prop intact AND minigame type=3 result == 0
			EvSub ev3FailHead = new EvSub { subIndex = 2, words = new ushort[6] { 3, 3, 0, 5, 0, 512 } };
			ev3FailHead.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 2, d1 = 3, d2 = 1, d3 = 2020 });
			EvSub ev3FailCond2 = new EvSub { subIndex = 3, words = new ushort[6] { 3, 0, 0, 5, 0, 0 } };
			ev3.subs.Add(ev3Click);
			ev3.subs.Add(ev3FailHead);
			ev3.subs.Add(ev3FailCond2);
			synMap.events[3] = ev3;

			// Event 4 (275d): Post-warp resume -> Player Menu (dp=1 d1=4 -> b[11]==7) -> Dialog
			EvEvent ev4 = new EvEvent { clickID = 4, ubyte1 = 0 };
			EvSub ev4Warp = new EvSub { subIndex = 1, words = new ushort[6] { 0, 0, 0, 0, 0, 256 } };
			ev4Warp.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 1, d1 = 3, d2 = 12000, d3 = 500, d4 = 500 });
			ev4Warp.items.Add(new EvSubSub { subsubIndex = 2, dialogPtr = 1, d1 = 4, d2 = 7 });
			EvSub ev4Choice = new EvSub { subIndex = 2, words = new ushort[6] { 7, 30, 0, 0, 0, 256 } };
			ev4Choice.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 2, d1 = 4, d2 = 1, d3 = 2030 });
			ev4.subs.Add(ev4Warp);
			ev4.subs.Add(ev4Choice);
			synMap.events[4] = ev4;

			mapsDict[synMapId] = synMap;
			p1.CurMap = new GenericMap(synMapId);

			// 275a: Menu -> StoryCutscene -> Dialog (trailing AC 20,6 absorbed once; IgnoreNextMenuCloseAck does NOT leak)
			BattleManager.ForceClear(cid1);
			QuestEventEngine.ClearPlayerState(cid1);
			DrainOutgoingPackets(p1);

			EvNpc npc1 = new EvNpc { clickId = 1, npcId = 17101 };
			npc1.ev.Add(1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, synMapId, 1, npc1), "T275a Started event 1");
			Assert(QuestEventEngine.GetSessionWaitState(cid1) == QuestEventEngine.QuestWaitState.LockAck,
				"T275a WaitState=LockAck after StartNpcInteraction");
			DrainOutgoingPackets(p1);

			Assert(QuestEventEngine.OnDialogNext(p1), "T275a Lock ACK -> NPC menu");
			List<byte[]> aMenuPkts = DrainOutgoingPackets(p1);
			bool gotDp2Menu = aMenuPkts.Exists(delegate(byte[] b) { return b != null && b.Length >= 12 && b[4] == 20 && b[5] == 1 && b[10] == 6 && b[11] == 3; });
			Assert(gotDp2Menu && QuestEventEngine.GetSessionWaitState(cid1) == QuestEventEngine.QuestWaitState.Menu,
				"T275a Emitted dp=2 menu (b[11]==3) and entered WaitState=Menu");

			Assert(QuestEventEngine.OnMenuChoice(p1, 30), "T275a Chose menu option 30 -> StoryCutscene");
			List<byte[]> aStyPkts = DrainOutgoingPackets(p1);
			bool gotSty = aStyPkts.Exists(delegate(byte[] b) { return b != null && b.Length >= 11 && b[4] == 20 && b[5] == 1 && b[10] == 5; });
			QuestEventEngine.EventSession sessA = null;
			Assert(gotSty && sessions.TryGetValue(cid1, out sessA) && sessA != null
				&& sessA.WaitState == QuestEventEngine.QuestWaitState.Dialog && sessA.IgnoreNextMenuCloseAck,
				"T275a Emitted StoryCutscene (MODE=5), WaitState=Dialog, IgnoreNextMenuCloseAck=true");

			// Trailing menu-close AC 20,6 MUST be absorbed without advancing ActionIndex
			Assert(QuestEventEngine.OnDialogNext(p1), "T275a Trailing menu-close AC 20,6 absorbed");
			List<byte[]> aAbsorbPkts = DrainOutgoingPackets(p1);
			Assert(aAbsorbPkts.Count == 0 && sessA.WaitState == QuestEventEngine.QuestWaitState.Dialog
				&& !sessA.IgnoreNextMenuCloseAck && sessA.ActionIndex == 1,
				"T275a Trailing AC 20,6 did not skip StoryCutscene and cleared IgnoreNextMenuCloseAck");

			// Real cutscene finish -> Dialog #1 (IgnoreNextMenuCloseAck must stay false)
			Assert(QuestEventEngine.OnDialogNext(p1), "T275a Cutscene finish ACK -> Dialog #1");
			List<byte[]> aDlg1 = DrainOutgoingPackets(p1);
			bool gotDlg1 = aDlg1.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 20 && b[5] == 1; });
			Assert(gotDlg1 && !sessA.IgnoreNextMenuCloseAck && sessA.ActionIndex == 2,
				"T275a Advanced to Dialog #1 without IgnoreNextMenuCloseAck leak");

			// Dialog #1 -> Dialog #2 -> AC 20,8 completion
			Assert(QuestEventEngine.OnDialogNext(p1), "T275a Dialog #1 ACK -> Dialog #2");
			List<byte[]> aDlg2 = DrainOutgoingPackets(p1);
			bool gotDlg2 = aDlg2.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 20 && b[5] == 1; });
			Assert(gotDlg2 && !sessA.IgnoreNextMenuCloseAck && sessA.ActionIndex == 3,
				"T275a Advanced to Dialog #2");
			Assert(QuestEventEngine.OnDialogNext(p1), "T275a Dialog #2 ACK -> finish");
			List<byte[]> aEnd = DrainOutgoingPackets(p1);
			bool gotEndA = aEnd.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 20 && b[5] == 8; });
			Assert(gotEndA && QuestEventEngine.GetSessionWaitState(cid1) == QuestEventEngine.QuestWaitState.None
				&& !QuestEventEngine.HasActiveSession(cid1),
				"T275a Completed cleanly with AC 20,8 and WaitState=None");

			// 275b: Menu -> Battle -> Post-battle Dialog (trailing AC 20,6 ignored during Battle + EventLockSent re-lock handshake)
			BattleManager.ForceClear(cid1);
			QuestEventEngine.ClearPlayerState(cid1);
			DrainOutgoingPackets(p1);

			EvNpc npc2 = new EvNpc { clickId = 2, npcId = 17102 };
			npc2.ev.Add(2);
			Assert(QuestEventEngine.StartNpcInteraction(p1, synMapId, 2, npc2), "T275b Started event 2");
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.OnDialogNext(p1), "T275b Lock ACK -> menu");
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.OnMenuChoice(p1, 30), "T275b Chose option 30 -> Battle");
			DrainOutgoingPackets(p1);
			QuestEventEngine.EventSession sessB;
			Assert(BattleManager.IsInBattle(cid1)
				&& QuestEventEngine.GetSessionWaitState(cid1) == QuestEventEngine.QuestWaitState.Battle
				&& sessions.TryGetValue(cid1, out sessB) && sessB != null && !sessB.IgnoreNextMenuCloseAck,
				"T275b Entered Battle with WaitState=Battle and IgnoreNextMenuCloseAck=false");

			// Trailing menu-close AC 20,6 during Battle must be ignored cleanly
			Assert(!QuestEventEngine.OnDialogNext(p1), "T275b Trailing AC 20,6 ignored during Battle");
			List<byte[]> bStray = DrainOutgoingPackets(p1);
			bool bPrematureUnlock = bStray.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 20 && b[5] == 8; });
			Assert(!bPrematureUnlock && QuestEventEngine.GetSessionWaitState(cid1) == QuestEventEngine.QuestWaitState.Battle,
				"T275b Trailing AC 20,6 during Battle did not unlock or alter WaitState");

			// Call OnBattleResult BEFORE BattleManager.ForceClear -> must re-lock with AC 20,7 (EventLockSent handshake)
			QuestEventEngine.OnBattleResult(p1, true);
			BattleManager.ForceClear(cid1);
			List<byte[]> bRelock = DrainOutgoingPackets(p1);
			bool gotBattleRelock = bRelock.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 20 && b[5] == 7; });
			Assert(gotBattleRelock && QuestEventEngine.GetSessionWaitState(cid1) == QuestEventEngine.QuestWaitState.LockAck,
				"T275b Post-battle re-locked with AC 20,7 and WaitState=LockAck");

			Assert(QuestEventEngine.OnDialogNext(p1), "T275b Post-battle lock ACK -> post-battle dialog");
			List<byte[]> bPostDlg = DrainOutgoingPackets(p1);
			bool gotPostDlg = bPostDlg.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 20 && b[5] == 1; });
			Assert(gotPostDlg && QuestEventEngine.GetSessionWaitState(cid1) == QuestEventEngine.QuestWaitState.Dialog,
				"T275b Post-battle dialog emitted AC 20,1 after re-lock ACK");

			Assert(QuestEventEngine.OnDialogNext(p1), "T275b Post-battle dialog ACK -> finish");
			List<byte[]> bEnd = DrainOutgoingPackets(p1);
			bool gotEndB = bEnd.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 20 && b[5] == 8; });
			Assert(gotEndB && QuestEventEngine.GetSessionWaitState(cid1) == QuestEventEngine.QuestWaitState.None,
				"T275b Post-battle dialog finished cleanly with AC 20,8");

			// 275c: MiniGame cancel/fail -> Dialog (trailing AC 20,6 absorbed AND AutoPropBreak NOT triggered)
			QuestEventEngine.ClearPlayerState(cid1);
			if (miClearMg != null) miClearMg.Invoke(null, new object[] { cid1 });
			QuestEventEngine.SetPropState(p1, synMapId, 3, 0);
			DrainOutgoingPackets(p1);

			EvNpc propNpc3 = new EvNpc { clickId = 3, npcId = 16000 };
			propNpc3.ev.Add(3);
			Assert(QuestEventEngine.StartNpcInteraction(p1, synMapId, 3, propNpc3), "T275c Started prop minigame event 3");
			List<byte[]> cOpenMg = DrainOutgoingPackets(p1);
			bool gotOpenMg = cOpenMg.Exists(delegate(byte[] b) { return b != null && b.Length >= 7 && b[4] == 57 && b[5] == 1 && b[6] == 3; });
			Assert(gotOpenMg && QuestEventEngine.GetSessionWaitState(cid1) == QuestEventEngine.QuestWaitState.MiniGame
				&& QuestEventEngine.IsWaitingMiniGame(cid1),
				"T275c Emitted AC 57,1 type=3 and entered WaitState=MiniGame");

			// Dispatch C->S AC 57,1,0 (cancel/fail)
			ac57.ProcessPkt(p1, makePktAfterAc(new byte[] { 244, 68, 3, 0, 57, 1, 0 }));
			List<byte[]> cFailOut = DrainOutgoingPackets(p1);
			bool gotClose57 = cFailOut.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 57 && b[5] == 2; });
			bool gotLock20_7 = cFailOut.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 20 && b[5] == 7; });
			QuestEventEngine.EventSession sessC = null;
			Assert(gotClose57 && gotLock20_7 && sessions.TryGetValue(cid1, out sessC) && sessC != null
				&& sessC.WaitState == QuestEventEngine.QuestWaitState.LockAck,
				"T275c MiniGame cancel closed 57,2 and sent AC 20,7 lock before fail dialog");

			// Client AC 20,6 lock ACK -> shows fail dialog
			Assert(QuestEventEngine.OnDialogNext(p1), "T275c Lock ACK -> fail dialog");
			List<byte[]> cFailDlg = DrainOutgoingPackets(p1);
			bool gotFailDlg = cFailDlg.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 20 && b[5] == 1; });
			Assert(gotFailDlg && sessC.WaitState == QuestEventEngine.QuestWaitState.Dialog,
				"T275c Fail dialog emitted AC 20,1 and entered WaitState=Dialog");

			// Player closes fail dialog -> AC 20,8 and NO AutoPropBreak (MutatedState==false)
			Assert(QuestEventEngine.OnDialogNext(p1), "T275c Fail dialog ACK -> finish");
			List<byte[]> cEnd = DrainOutgoingPackets(p1);
			bool gotEndC = cEnd.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 20 && b[5] == 8; });
			bool gotAutoBreak = cEnd.Exists(delegate(byte[] b)
			{
				return b != null && b.Length >= 9 && b[4] == 22 && b[5] == 1 && BitConverter.ToUInt16(b, 6) == 3 && b[8] == 1;
			});
			Assert(gotEndC && !gotAutoBreak && QuestEventEngine.GetPropState(p1, synMapId, 3) == 0 && !p1.HasUnlock(synMapId, 3),
				"T275c MiniGame fail finished without AutoPropBreak (got20_8=" + gotEndC + ", got22_1=" + gotAutoBreak + ")");

			// 275d: Post-warp auto-resume -> Player Menu (dp=1 d1=4 -> b[11]==7) -> Choice -> Dialog
			QuestEventEngine.ClearPlayerState(cid1);
			DrainOutgoingPackets(p1);

			QuestEventEngine.EvBranch brWarp4 = new QuestEventEngine.EvBranch();
			brWarp4.Head = ev4Warp;
			brWarp4.Actions = ev4Warp.items;
			QuestEventEngine.EvBranch brChoice4 = new QuestEventEngine.EvBranch();
			brChoice4.Head = ev4Choice;
			brChoice4.Actions = ev4Choice.items;
			QuestEventEngine.EventSession sessD = new QuestEventEngine.EventSession();
			sessD.MapId = synMapId;
			sessD.ClickId = 4;
			sessD.Event = ev4;
			sessD.Branches = new List<QuestEventEngine.EvBranch> { brWarp4, brChoice4 };
			sessD.ActiveBranch = brWarp4;
			sessD.ActionIndex = 1;
			sessD.SetWaitState(QuestEventEngine.QuestWaitState.WarpResume);
			sessD.EventLockSent = true;
			sessD.UpdatedAt = DateTime.Now;
			sessions[cid1] = sessD;

			Assert(!QuestEventEngine.OnDialogNext(p1), "T275d OnDialogNext returns false while WaitState=WarpResume");
			Assert(QuestEventEngine.TryResumeAfterWarp(p1), "T275d TryResumeAfterWarp resumed cleanly");
			List<byte[]> dLock = DrainOutgoingPackets(p1);
			bool gotWarpRelock = dLock.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 20 && b[5] == 7; });
			Assert(gotWarpRelock && QuestEventEngine.GetSessionWaitState(cid1) == QuestEventEngine.QuestWaitState.LockAck,
				"T275d Post-warp resume re-locked with AC 20,7 (WaitState=LockAck)");

			Assert(QuestEventEngine.OnDialogNext(p1), "T275d Post-warp lock ACK -> dp=1 d1=4 player menu");
			List<byte[]> dMenu = DrainOutgoingPackets(p1);
			bool gotDp1Menu = dMenu.Exists(delegate(byte[] b) { return b != null && b.Length >= 12 && b[4] == 20 && b[5] == 1 && b[10] == 6 && b[11] == 7; });
			Assert(gotDp1Menu && QuestEventEngine.GetSessionWaitState(cid1) == QuestEventEngine.QuestWaitState.Menu,
				"T275d Post-warp emitted dp=1 player menu (b[11]==7) and WaitState=Menu");

			Assert(QuestEventEngine.OnMenuChoice(p1, 30), "T275d Chose option 30 -> post-warp dialog");
			List<byte[]> dDlg = DrainOutgoingPackets(p1);
			bool gotWarpDlg = dDlg.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 20 && b[5] == 1; });
			Assert(gotWarpDlg && QuestEventEngine.GetSessionWaitState(cid1) == QuestEventEngine.QuestWaitState.Dialog && sessD.IgnoreNextMenuCloseAck,
				"T275d Post-warp choice showed dialog and armed IgnoreNextMenuCloseAck");
			Assert(QuestEventEngine.OnDialogNext(p1), "T275d Post-warp trailing AC 20,6 absorbed");
			Assert(DrainOutgoingPackets(p1).Count == 0 && sessD.WaitState == QuestEventEngine.QuestWaitState.Dialog,
				"T275d Post-warp trailing AC 20,6 did not skip dialog");
			Assert(QuestEventEngine.OnDialogNext(p1), "T275d Post-warp dialog finished");
			List<byte[]> dEnd = DrainOutgoingPackets(p1);
			bool gotEndD = dEnd.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 20 && b[5] == 8; });
			Assert(gotEndD && QuestEventEngine.GetSessionWaitState(cid1) == QuestEventEngine.QuestWaitState.None,
				"T275d Post-warp menu->dialog finished cleanly with AC 20,8");

			// 275e: Non-quest normal NPC shop AC 20,9 NOT blocked by quest session guard (Buy & Sell via AC20.ProcessPkt)
			p1.CurMap = new GenericMap(12054);
			QuestEventEngine.ClearPlayerState(cid1);
			clearClickCooldown(12054, 1);
			DrainOutgoingPackets(p1);

			ac20.ProcessPkt(p1, makePktAfterAc(new byte[] { 244, 68, 4, 0, 20, 1, 1, 0 }));
			DrainOutgoingPackets(p1);
			ac20.ProcessPkt(p1, makePktAfterAc(new byte[] { 244, 68, 2, 0, 20, 6 }));
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.HasActiveSession(cid1)
				&& QuestEventEngine.GetSessionWaitState(cid1) == QuestEventEngine.QuestWaitState.Menu,
				"T275e Shop NPC active session is in WaitState=Menu before AC 20,9");

			ac20.ProcessPkt(p1, makePktAfterAc(new byte[] { 244, 68, 3, 0, 20, 9, 30 }));
			List<byte[]> eBuy = DrainOutgoingPackets(p1);
			bool gotShopBuy = eBuy.Exists(delegate(byte[] b) { return b != null && b.Length >= 11 && b[4] == 20 && b[5] == 1 && b[10] == 6; });
			Assert(gotShopBuy && !QuestEventEngine.HasActiveSession(cid1),
				"T275e AC 20,9 choice=30 opened normal NPC Buy shop without being blocked by HasActiveSession");

			QuestEventEngine.ClearPlayerState(cid1);
			clearClickCooldown(12054, 1);
			DrainOutgoingPackets(p1);
			ac20.ProcessPkt(p1, makePktAfterAc(new byte[] { 244, 68, 4, 0, 20, 1, 1, 0 }));
			DrainOutgoingPackets(p1);
			ac20.ProcessPkt(p1, makePktAfterAc(new byte[] { 244, 68, 2, 0, 20, 6 }));
			DrainOutgoingPackets(p1);
			ac20.ProcessPkt(p1, makePktAfterAc(new byte[] { 244, 68, 3, 0, 20, 9, 31 }));
			List<byte[]> eSell = DrainOutgoingPackets(p1);
			bool gotShopSell = eSell.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 27 && (b[5] == 3 || b[5] == 4); });
			Assert(gotShopSell, "T275e AC 20,9 choice=31 opened normal NPC Sell shop without being blocked");
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			mapsDict.Remove(synMapId);
			p1.CurMap = prevMap;
			QuestEventEngine.ClearPlayerState(cid1);
			clearClickCooldown(12054, 1);
			if (miClearMg != null) miClearMg.Invoke(null, new object[] { cid1 });
			DrainOutgoingPackets(p1);
		}
	}

	public static void T277_Quest_MirrorPuzzleMenuNotHijackedByPostChoiceBranch(Phase4Ctx c)
	{
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		Console.WriteLine("[Test 277] Map 11157 Mirror Puzzle Menu Not Hijacked by Post-Choice Branch");

		FieldInfo fiMaps = typeof(EveEventLoader).GetField("_maps", BindingFlags.NonPublic | BindingFlags.Static);
		Assert(fiMaps != null, "T277 Found EveEventLoader._maps via reflection");
		Dictionary<ushort, EvMap> mapsDict = (Dictionary<ushort, EvMap>)fiMaps.GetValue(null);
		Assert(mapsDict != null && mapsDict.ContainsKey(11157), "T277 Loaded map 11157 from eve.Emg");

		EvMap m11157 = mapsDict[11157];
		EvNpc mirrorNpc = null;
		m11157.npcs.TryGetValue((ushort)2, out mirrorNpc);
		Assert(mirrorNpc != null, "T277 Found map 11157 click=2 mirror NPC");

		Game.IMap origMap = p1.CurMap;
		try
		{
			QuestEventEngine.ClearPlayerState(cid1);
			p1.CurMap = new GenericMap(11157);
			QuestEventEngine.SetPropState(p1, 11157, 18, 0);
			QuestEventEngine.SetPropState(p1, 11157, 2, 0);
			QuestEventEngine.SetPropState(p1, 11157, 20, 0);
			DrainOutgoingPackets(p1);

			Assert(QuestEventEngine.StartNpcInteraction(p1, 11157, 2, mirrorNpc), "T277 Started map 11157 click=2 interaction");
			Assert(QuestEventEngine.GetSessionWaitState(cid1) == QuestEventEngine.QuestWaitState.LockAck, "T277 Sent AC 20,7 lock before menu");
			Assert(QuestEventEngine.OnDialogNext(p1), "T277 AC 20,6 lock ACK opened mirror menu");
			Assert(QuestEventEngine.GetSessionWaitState(cid1) == QuestEventEngine.QuestWaitState.Menu, "T277 Entered WaitState=Menu (SUB#1, not hijacked by SUB#8 laser branch)");

			List<byte[]> menuPkts = DrainOutgoingPackets(p1);
			bool gotMenu = menuPkts.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 20 && b[5] == 1; });
			Assert(gotMenu, "T277 Emitted AC 20,1 menu packet for mirror rotation");

			Assert(QuestEventEngine.OnMenuChoice(p1, 30), "T277 OnMenuChoice(30) executed mirror rotation");
			Assert(QuestEventEngine.GetPropState(p1, 11157, 5) == 1 && QuestEventEngine.GetPropState(p1, 11157, 20) == 1,
				"T277 Rotating mirror updated prop[5]=1 and prop[20]=1");
		}
		finally
		{
			QuestEventEngine.ClearPlayerState(cid1);
			p1.CurMap = origMap;
			DrainOutgoingPackets(p1);
		}
	}

	public static void T278_Quest_DecodedEveConditionsAndDp1D8D2TempVar(Phase4Ctx c)
	{
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		Console.WriteLine("[Test 278] Decoded eve.Emg Conditions (2,8 / 2,11 / 2,>=1000 / 1,5) & dp=1,d1=8,d2=2");

		PetData origPet1 = p1.GetPet(1);
		try
		{
			QuestEventEngine.ClearPlayerState(cid1);
			for (byte s = 1; s <= 4; s++) p1.RemovePet(s, false);
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();

			// 1. (w0=2, w1=8, w2=14162, op=0) -> HasPet(14162)
			EvSub condHasPet8 = new EvSub { words = new ushort[] { 2, 8, 14162, 0, 0, 0 } };
			Assert(!QuestEventEngine.EvaluateCondition(p1, condHasPet8), "T278 (2,8,14162) false without Loka");
			PetData loka = PetHelper.CreateByNpcId(14162, 12);
			Assert(loka != null && p1.AddPet(loka, false), "T278 Added Loka Lv.12");
			p1.SetActivePet(1, false);
			Assert(QuestEventEngine.EvaluateCondition(p1, condHasPet8), "T278 (2,8,14162) true with Loka");

			// 2. (w0=2, w1=11, op=1(<)/2(>)) -> ActivePet.Level
			EvSub condPetLvLt10 = new EvSub { words = new ushort[] { 2, 11, 0, (ushort)((10 << 8) | 1), 0, 0 } };
			EvSub condPetLvGt49 = new EvSub { words = new ushort[] { 2, 11, 0, (ushort)((49 << 8) | 2), 0, 0 } };
			Assert(!QuestEventEngine.EvaluateCondition(p1, condPetLvLt10), "T278 (2,11) Lv.12 < 10 is false");
			Assert(!QuestEventEngine.EvaluateCondition(p1, condPetLvGt49), "T278 (2,11) Lv.12 > 49 is false");
			loka.Level = 9;
			Assert(QuestEventEngine.EvaluateCondition(p1, condPetLvLt10), "T278 (2,11) Lv.9 < 10 is true");
			loka.Level = 50;
			Assert(QuestEventEngine.EvaluateCondition(p1, condPetLvGt49), "T278 (2,11) Lv.50 > 49 is true");

			// 3. (w0=2, w1=48013, op=0) -> free bag slot check
			EvSub condBag48013 = new EvSub { words = new ushort[] { 2, 48013, 0, 0, 0, 0 } };
			Assert(QuestEventEngine.EvaluateCondition(p1, condBag48013), "T278 (2,48013) true when bag has free slot");
			for (byte s = 1; s <= 50; s++)
			{
				InvItem filler = new InvItem();
				filler.CopyFrom(new PhxItemInfo { ItemID = 41001 });
				filler.Ammt = 1;
				p1.Inv.AddItem(filler, s, false);
			}
			Assert(!QuestEventEngine.EvaluateCondition(p1, condBag48013), "T278 (2,48013) false when bag is 50/50 full");
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();

			// 4. (w0=1, w1=5, op=5) + dp=1, d1=8, d2=2 temp var setter
			EvSub condTemp10 = new EvSub { words = new ushort[] { 1, 5, 0, (ushort)((10 << 8) | 5), 0, 0 } };
			EvSub condTemp20 = new EvSub { words = new ushort[] { 1, 5, 0, (ushort)((20 << 8) | 5), 0, 0 } };
			Assert(!QuestEventEngine.EvaluateCondition(p1, condTemp10), "T278 (1,5==10) false initially");
			QuestEventEngine.SetPlayerTempVar(cid1, 10);
			Assert(QuestEventEngine.EvaluateCondition(p1, condTemp10) && !QuestEventEngine.EvaluateCondition(p1, condTemp20),
				"T278 SetPlayerTempVar(10) matches (1,5==10) only");
			QuestEventEngine.ClearPlayerState(cid1);
			Assert(QuestEventEngine.GetPlayerTempVar(cid1) == 0, "T278 ClearPlayerState cleared temp var");

			// Execute map=12063 ev=7 synthetic dp=1,d1=8,d2=2 action via AdvanceSession
			EvEvent evTemp = new EvEvent { clickID = 7, ubyte1 = 1 };
			EvSub sAct = new EvSub { subIndex = 1, words = new ushort[] { 0, 0, 0, 0, 0, 256 } };
			sAct.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 1, d1 = 8, d2 = 2, d3 = 0, d4 = 5120 }); // 20 << 8
			evTemp.subs.Add(sAct);
			QuestEventEngine.EvBranch br = new QuestEventEngine.EvBranch { Head = sAct, Actions = sAct.items };
			QuestEventEngine.EventSession sess = new QuestEventEngine.EventSession
			{
				MapId = 12063,
				ClickId = 7,
				Event = evTemp,
				Branches = new List<QuestEventEngine.EvBranch> { br },
				ActiveBranch = br,
				ActionIndex = 0,
				UpdatedAt = DateTime.Now
			};
			MethodInfo miAdvance = typeof(QuestEventEngine).GetMethod("AdvanceSession", BindingFlags.NonPublic | BindingFlags.Static);
			Assert(miAdvance != null, "T278 Found AdvanceSession via reflection");
			miAdvance.Invoke(null, new object[] { p1, sess });
			Assert(QuestEventEngine.GetPlayerTempVar(cid1) == 20 && sess.MutatedState,
				"T278 dp=1,d1=8,d2=2 set player temp var to 20 and MutatedState=true");

			// 5. (w0=2, w1=4, w2=14162, op=0) -> !HasPet(14162)
			for (byte s = 1; s <= 4; s++) p1.RemovePet(s, false);
			EvSub condNoPet4 = new EvSub { words = new ushort[] { 2, 4, 14162, 0, 0, 0 } };
			Assert(QuestEventEngine.EvaluateCondition(p1, condNoPet4), "T278 (2,4,14162) true without Loka");
			Assert(p1.AddPet(loka, false), "T278 Re-added Loka for (2,4) and (2,10)");
			Assert(!QuestEventEngine.EvaluateCondition(p1, condNoPet4), "T278 (2,4,14162) false with Loka");

			// 6. (w0=2, w1=10, w2=14162, op=2, target=39) -> companion level > 39
			EvSub condPet10Gt39 = new EvSub { words = new ushort[] { 2, 10, 14162, (ushort)((39 << 8) | 2), 0, 0 } };
			loka.Level = 39;
			Assert(!QuestEventEngine.EvaluateCondition(p1, condPet10Gt39), "T278 (2,10,14162) Lv.39 > 39 is false");
			loka.Level = 40;
			Assert(QuestEventEngine.EvaluateCondition(p1, condPet10Gt39), "T278 (2,10,14162) Lv.40 > 39 is true");

			// 7. (w0=2, w1=22211, w2=0, op=5/6) -> equipment check
			EvSub condEq22211 = new EvSub { words = new ushort[] { 2, 22211, 0, 5, 0, 0 } };
			EvSub condNotEq22211 = new EvSub { words = new ushort[] { 2, 22211, 0, 6, 0, 0 } };
			Assert(!QuestEventEngine.EvaluateCondition(p1, condEq22211) && QuestEventEngine.EvaluateCondition(p1, condNotEq22211),
				"T278 (2,22211) op=5/6 reflects unequipped state");
		}
		finally
		{
			QuestEventEngine.ClearPlayerState(cid1);
			for (byte s = 1; s <= 4; s++) p1.RemovePet(s, false);
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			if (origPet1 != null) p1.AddPet(origPet1, false);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T280_Quest_AC20_Sub4_ClickDoorRopeLadder(Phase4Ctx c)
	{
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		Console.WriteLine("[Test 280] AC20.ProcessPkt sub=4 click door rope ladder (map=11162 door=2 -> warp 11005)");

		if (!EveEventLoader.Loaded)
		{
			EveEventLoader.Load(Path.Combine(TestEnv.SrvDir, "Data", "eve.Emg"));
		}
		if (!EveWarpLoader.Loaded)
		{
			EveWarpLoader.Load(Path.Combine(TestEnv.SrvDir, "Data", "eve.Emg"));
		}

		Game.IMap prevMap = p1.CurMap;
		Wonderland_Private_Server.ActionCodes.AC20 ac20 = new Wonderland_Private_Server.ActionCodes.AC20();
		Func<byte[], RecievePacket> makePktAfterAc = delegate(byte[] raw)
		{
			RecievePacket rp = new RecievePacket(raw);
			rp.Unpack8();
			return rp;
		};

		try
		{
			Game.Maps.WarpData w2 = EveWarpLoader.GetWarp(11162, 2);
			Assert(w2 != null && w2.DstMap == 11005, "T280 EveWarpLoader.GetWarp(11162, 2) resolves to map 11005");

			p1.CurMap = new GenericMap(11162);
			QuestEventEngine.ClearPlayerState(cid1);
			DrainOutgoingPackets(p1);

			// Click rope ladder: client sends AC 20, 4, 2, 0
			ac20.ProcessPkt(p1, makePktAfterAc(new byte[] { 244, 68, 4, 0, 20, 4, 2, 0 }));
			Assert(QuestEventEngine.HasActiveSession(cid1), "T280 AC 20,4 door=2 started active quest session on map 11162");
			List<byte[]> out1 = DrainOutgoingPackets(p1);
			bool gotLock = out1.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 7; });
			bool gotMenu = out1.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 1; });
			Assert(gotLock || gotMenu, "T280 AC 20,4 emitted AC 20,7 lock or AC 20,1 menu");

			bool wDlg, wMenu;
			int actIdx;
			Assert(QuestEventEngine.GetSessionState(cid1, out wDlg, out wMenu, out actIdx), "T280 Session state available");
			if (!wMenu && wDlg)
			{
				ac20.ProcessPkt(p1, makePktAfterAc(new byte[] { 244, 68, 2, 0, 20, 6 }));
				List<byte[]> out2 = DrainOutgoingPackets(p1);
				gotMenu = out2.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 1; });
				Assert(gotMenu && QuestEventEngine.GetSessionState(cid1, out wDlg, out wMenu, out actIdx) && wMenu,
					"T280 AC 20,6 emitted menu and transitioned to WaitingMenu=true");
			}
			Assert(wMenu, "T280 Session is waiting for menu choice before AC 20,9");

			// Select choice 30 (climb up)
			ac20.ProcessPkt(p1, makePktAfterAc(new byte[] { 244, 68, 3, 0, 20, 9, 30 }));
			List<byte[]> out3 = DrainOutgoingPackets(p1);
			Assert(!QuestEventEngine.HasActiveSession(cid1), "T280 Choice 30 completed door warp session without hanging");
			bool gotUnlockOrWarp = out3.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && (b[5] == 7 || b[5] == 8); });
			Assert(gotUnlockOrWarp, "T280 Choice 30 emitted AC 20,7 warp lock or AC 20,8 unlock");
		}
		finally
		{
			p1.CurMap = prevMap;
			QuestEventEngine.ClearPlayerState(cid1);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T283_Quest_OddCompletionFlagIdempotentSet(Phase4Ctx c)
	{
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		Console.WriteLine("[Test 283] Odd quest completion flag (15013) is idempotent 0/1; map=11110 door=1 stays accessible");

		if (!EveEventLoader.Loaded)
		{
			EveEventLoader.Load(Path.Combine(TestEnv.SrvDir, "Data", "eve.Emg"));
		}

		int orig15012 = p1.GetQuestFlag(15012);
		int orig15013 = p1.GetQuestFlag(15013);
		Game.IMap prevMap = p1.CurMap;
		MethodInfo miApplyFlag = typeof(QuestEventEngine).GetMethod("ApplyQuestFlagAction", BindingFlags.NonPublic | BindingFlags.Static);
		Assert(miApplyFlag != null, "T283 Found ApplyQuestFlagAction via reflection");

		try
		{
			p1.SetQuestFlag(15012, 0);
			p1.SetQuestFlag(15013, 0);

			// 1. Odd flag 15013 with d2=1, d3=1, d4=256 -> 1st call = 1, 2nd call = STILL 1 (idempotent)
			EvSubSub setOdd = new EvSubSub { dialogPtr = 5, d1 = 15013, d2 = 1, d3 = 1, d4 = 256 };
			object[] args1 = new object[] { p1, setOdd, "T283", 0, 0 };
			miApplyFlag.Invoke(null, args1);
			Assert((int)args1[4] == 1 && p1.GetQuestFlag(15013) == 1, "T283 Odd flag 15013 set 0 -> 1");

			object[] args2 = new object[] { p1, setOdd, "T283", 0, 0 };
			miApplyFlag.Invoke(null, args2);
			Assert((int)args2[4] == 1 && p1.GetQuestFlag(15013) == 1, "T283 Odd flag 15013 re-set stays 1 (not 2)");

			// 2. Map 11110 door=1 (ev=1 requires 15012==0 && 15013==1) still matches!
			p1.CurMap = new GenericMap(11110);
			EvNpc door1 = EveEventLoader.GetDoor(11110, 1);
			Assert(door1 != null && door1.ev != null && door1.ev.Count > 0, "T283 Loaded map 11110 door=1");
			EvEvent ev1 = EveEventLoader.GetEvent(11110, door1.ev[0]);
			Assert(ev1 != null, "T283 Loaded map 11110 ev=1");
			QuestEventEngine.EvBranch matched = QuestEventEngine.FindMatchingClickBranch(p1, QuestEventEngine.ParseBranches(ev1));
			Assert(matched != null, "T283 map=11110 door=1 still matches after 15013 set twice");

			// 3. Odd flag with d4=0 resets to 0
			EvSubSub clearOdd = new EvSubSub { dialogPtr = 5, d1 = 15013, d2 = 1, d3 = 1, d4 = 0 };
			object[] args3 = new object[] { p1, clearOdd, "T283", 0, 0 };
			miApplyFlag.Invoke(null, args3);
			Assert((int)args3[4] == 0 && p1.GetQuestFlag(15013) == 0, "T283 Odd flag 15013 with d4=0 resets to 0");

			// 4. Even flag 15012 with d2=1, d3=1, d4=256 still increments 0 -> 1 -> 2
			EvSubSub incEven = new EvSubSub { dialogPtr = 5, d1 = 15012, d2 = 1, d3 = 1, d4 = 256 };
			object[] eArgs1 = new object[] { p1, incEven, "T283", 0, 0 };
			miApplyFlag.Invoke(null, eArgs1);
			Assert((int)eArgs1[4] == 1 && p1.GetQuestFlag(15012) == 1, "T283 Even flag 15012 increments 0 -> 1");
			object[] eArgs2 = new object[] { p1, incEven, "T283", 0, 0 };
			miApplyFlag.Invoke(null, eArgs2);
			Assert((int)eArgs2[4] == 2 && p1.GetQuestFlag(15012) == 2, "T283 Even flag 15012 increments 1 -> 2");
		}
		finally
		{
			p1.CurMap = prevMap;
			p1.SetQuestFlag(15012, orig15012);
			p1.SetQuestFlag(15013, orig15013);
			QuestEventEngine.ClearPlayerState(cid1);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T284_Quest_CurryQuestSeamlessMultiBranchChain(Phase4Ctx c)
	{
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		Console.WriteLine("[Test 284] Curry quest (map=12300 ev=8) chains SUB#7 -> SUB#12 -> SUB#17 seamlessly without extra NPC click");

		if (!EveEventLoader.Loaded)
		{
			EveEventLoader.Load(Path.Combine(TestEnv.SrvDir, "Data", "eve.Emg"));
		}

		Game.IMap prevMap = p1.CurMap;
		int orig15118 = p1.GetQuestFlag(15118);
		int orig15119 = p1.GetQuestFlag(15119);
		Wonderland_Private_Server.ActionCodes.AC20 ac20 = new Wonderland_Private_Server.ActionCodes.AC20();
		FieldInfo fiLastClick = typeof(Wonderland_Private_Server.ActionCodes.AC20).GetField("_lastNpcClick", BindingFlags.NonPublic | BindingFlags.Static);
		Func<byte[], RecievePacket> makePktAfterAc = delegate(byte[] raw)
		{
			RecievePacket rp = new RecievePacket(raw);
			rp.Unpack8();
			return rp;
		};
		Action clearClickCooldown = delegate()
		{
			if (fiLastClick != null)
			{
				System.Collections.Concurrent.ConcurrentDictionary<string, DateTime> dict =
					fiLastClick.GetValue(null) as System.Collections.Concurrent.ConcurrentDictionary<string, DateTime>;
				if (dict != null)
				{
					DateTime removed;
					dict.TryRemove(cid1 + ":12300:2", out removed);
				}
			}
		};
		Action giveCurryIngredients = delegate()
		{
			p1.Inv.AddItem(41008, 6);
			p1.Inv.AddItem(41022, 5);
			p1.Inv.AddItem(41020, 4);
			p1.Inv.AddItem(41017, 3);
		};

		Func<ushort, int> countItem = delegate(ushort id)
		{
			int sum = 0;
			for (byte s = 1; s <= 50; s++)
			{
				InvItem it = p1.Inv[s];
				if (it != null && it.ItemID == id) sum += it.Ammt;
			}
			return sum;
		};

		try
		{
			p1.CurMap = new GenericMap(12300);
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();

			// 1. Accept quest (SUB#3 -> choice 30 -> SUB#6, 15118: 0 -> 1) must NOT auto-chain into SUB#7 even with ingredients in bag
			p1.SetQuestFlag(15118, 0);
			p1.SetQuestFlag(15119, 0);
			giveCurryIngredients();
			QuestEventEngine.ClearPlayerState(cid1);
			clearClickCooldown();
			DrainOutgoingPackets(p1);

			ac20.ProcessPkt(p1, makePktAfterAc(new byte[] { 244, 68, 4, 0, 20, 1, 2, 0 }));
			for (int step = 0; step < 15 && QuestEventEngine.HasActiveSession(cid1); step++)
			{
				bool wDlg, wMenu;
				int actIdx;
				if (!QuestEventEngine.GetSessionState(cid1, out wDlg, out wMenu, out actIdx)) break;
				if (wMenu)
				{
					ac20.ProcessPkt(p1, makePktAfterAc(new byte[] { 244, 68, 3, 0, 20, 9, 30 }));
				}
				else
				{
					ac20.ProcessPkt(p1, makePktAfterAc(new byte[] { 244, 68, 2, 0, 20, 6 }));
				}
			}
			Assert(p1.GetQuestFlag(15118) == 1 && p1.GetQuestFlag(15119) == 0,
				"T284 Accepting quest (0->1) stopped before turn-in SUB#7 even with ingredients (15118=" + p1.GetQuestFlag(15118) + ", 15119=" + p1.GetQuestFlag(15119) + ")");
			Assert(countItem(41008) == 6 && countItem(32308) == 0,
				"T284 Accepting quest did not consume ingredients or grant curry yet");

			// 2. Single NPC click with 15118==1 and ingredients must chain SUB#7 -> SUB#12 -> SUB#17 seamlessly
			QuestEventEngine.ClearPlayerState(cid1);
			clearClickCooldown();
			DrainOutgoingPackets(p1);

			ac20.ProcessPkt(p1, makePktAfterAc(new byte[] { 244, 68, 4, 0, 20, 1, 2, 0 }));
			List<byte[]> allOut = new List<byte[]>();
			allOut.AddRange(DrainOutgoingPackets(p1));
			for (int step = 0; step < 25 && QuestEventEngine.HasActiveSession(cid1); step++)
			{
				ac20.ProcessPkt(p1, makePktAfterAc(new byte[] { 244, 68, 2, 0, 20, 6 }));
				allOut.AddRange(DrainOutgoingPackets(p1));
			}
			Assert(!QuestEventEngine.HasActiveSession(cid1), "T284 Curry quest session completed cleanly within 25 dialog steps");
			Assert(p1.GetQuestFlag(15118) == 0 && p1.GetQuestFlag(15119) == 1,
				"T284 Single click completed SUB#7->SUB#12->SUB#17 (15118=" + p1.GetQuestFlag(15118) + ", 15119=" + p1.GetQuestFlag(15119) + ")");
			Assert(countItem(41008) == 0 && countItem(41022) == 0 &&
				countItem(41020) == 0 && countItem(41017) == 0,
				"T284 All 4 curry ingredients consumed");
			Assert(countItem(32308) == 30,
				"T284 Granted 30x curry (32308), got " + countItem(32308));

			// Ensure post-quest greeting SUB#20 (dlgId=26002) was NOT chained after completion
			bool sawPostQuest26002 = allOut.Exists(delegate(byte[] b)
			{
				for (int i = 0; i + 1 < b.Length; i++)
				{
					if (b[4] == 20 && b[5] == 1 && BitConverter.ToUInt16(b, i) == 26002) return true;
				}
				return false;
			});
			Assert(!sawPostQuest26002, "T284 Post-quest greeting SUB#20 (26002) was NOT chained after quest completion");
		}
		finally
		{
			p1.CurMap = prevMap;
			p1.SetQuestFlag(15118, orig15118);
			p1.SetQuestFlag(15119, orig15119);
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			QuestEventEngine.ClearPlayerState(cid1);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T285_Quest_SnakeKingChainedMultiBattleNoLoop(Phase4Ctx c)
	{
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		Console.WriteLine("[Test 285] Snake King (map=12307 ev=1) chained multi-battle advances SUB#1 -> SUB#2 -> SUB#3 without loop");

		if (!EveEventLoader.Loaded)
		{
			EveEventLoader.Load(Path.Combine(TestEnv.SrvDir, "Data", "eve.Emg"));
		}

		Game.IMap prevMap = p1.CurMap;
		int orig20000 = p1.GetQuestFlag(20000);
		Func<ushort, int> countItem = delegate(ushort id)
		{
			int sum = 0;
			for (byte s = 1; s <= 50; s++)
			{
				InvItem it = p1.Inv[s];
				if (it != null && it.ItemID == id) sum += it.Ammt;
			}
			return sum;
		};
		Action pumpUntilBattleOrEnd = delegate()
		{
			for (int step = 0; step < 25 && QuestEventEngine.HasActiveSession(cid1); step++)
			{
				if (BattleManager.IsInBattle(cid1))
				{
					BattleManager.ForceClear(cid1);
					break;
				}
				QuestEventEngine.OnDialogNext(p1);
				if (BattleManager.IsInBattle(cid1))
				{
					break;
				}
			}
		};

		try
		{
			p1.CurMap = new GenericMap(12307);
			p1.SetQuestFlag(20000, 1);
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			QuestEventEngine.ClearPlayerState(cid1);
			BattleManager.ForceClear(cid1);
			DrainOutgoingPackets(p1);

			EvNpc snake = EveEventLoader.GetNpc(12307, 1);
			Assert(snake != null, "T285 Loaded map=12307 click=1 NPC");
			Assert(QuestEventEngine.StartNpcInteraction(p1, 12307, 1, snake), "T285 Started Snake King interaction");

			// 1. Advance SUB#1 to Battle 1 (grp=2)
			for (int step = 0; step < 15 && QuestEventEngine.HasActiveSession(cid1); step++)
			{
				if (QuestEventEngine.GetSessionWaitState(cid1) == QuestEventEngine.QuestWaitState.Battle) break;
				QuestEventEngine.OnDialogNext(p1);
			}
			Assert(QuestEventEngine.GetSessionWaitState(cid1) == QuestEventEngine.QuestWaitState.Battle,
				"T285 Reached Battle 1 (WaitState=Battle)");

			// 2. Win Battle 1 -> must route to SUB#2 and start Battle 2 (grp=1)
			// Pitfall #5: call OnBattleResult(true) BEFORE BattleManager.ForceClear so WaitState leaves Battle first.
			QuestEventEngine.OnBattleResult(p1, true);
			BattleManager.ForceClear(cid1);
			for (int step = 0; step < 20 && QuestEventEngine.HasActiveSession(cid1); step++)
			{
				if (QuestEventEngine.GetSessionWaitState(cid1) == QuestEventEngine.QuestWaitState.Battle) break;
				QuestEventEngine.OnDialogNext(p1);
			}
			Assert(QuestEventEngine.GetSessionWaitState(cid1) == QuestEventEngine.QuestWaitState.Battle,
				"T285 Winning Battle 1 entered SUB#2 and started Battle 2 (WaitState=Battle)");

			// 3. Win Battle 2 -> must route to SUB#3 (NOT loop back to SUB#2!), grant 30054, set flag 20000=2, and finish
			QuestEventEngine.OnBattleResult(p1, true);
			BattleManager.ForceClear(cid1);
			bool enteredBattle3 = false;
			for (int step = 0; step < 20 && QuestEventEngine.HasActiveSession(cid1); step++)
			{
				if (QuestEventEngine.GetSessionWaitState(cid1) == QuestEventEngine.QuestWaitState.Battle)
				{
					enteredBattle3 = true;
					break;
				}
				QuestEventEngine.OnDialogNext(p1);
			}
			Assert(!enteredBattle3, "T285 Winning Battle 2 did NOT loop into a 3rd battle");
			Assert(!QuestEventEngine.HasActiveSession(cid1), "T285 Session completed cleanly after SUB#3");
			Assert(p1.GetQuestFlag(20000) == 2, "T285 Flag 20000 advanced 1 -> 2 (got " + p1.GetQuestFlag(20000) + ")");
			Assert(countItem(30054) == 1, "T285 Player received reward item 30054 x1 (got " + countItem(30054) + ")");
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			p1.CurMap = prevMap;
			p1.SetQuestFlag(20000, orig20000);
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			QuestEventEngine.ClearPlayerState(cid1);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T291_GmPanel_QuestTeleportDoorTileToPixelAndStageRouting(Phase4Ctx c)
	{
		Console.WriteLine("[Test 291] GM Panel Quest Teleport: Door tile->pixel (*20) & Stage-aware next waypoint");
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		int orig13030 = p1.GetQuestFlag(13030);
		int orig10048 = p1.GetQuestFlag(10048);
		int orig13006 = p1.GetQuestFlag(13006);
		int orig13170 = p1.GetQuestFlag(13170);

		Func<string, string, int> readJsonInt = delegate(string json, string key)
		{
			string needle = "\"" + key + "\":";
			int idx = json.IndexOf(needle, StringComparison.Ordinal);
			if (idx < 0) return -99999;
			idx += needle.Length;
			int end = idx;
			while (end < json.Length && (json[end] == '-' || (json[end] >= '0' && json[end] <= '9'))) end++;
			int val;
			return int.TryParse(json.Substring(idx, end - idx), out val) ? val : -99999;
		};

		try
		{
			// 1) Mark #50046 (蘿卡與小蘭洗溫泉大CG): must NOT return door tile (109, 208); must return pixel coords (>= 2000, >= 4000)
			GmApiResponse r50046 = GmWebServer.HandleApiRequest("GET", "/api/wiki/quests?q=50046&includeMisc=1", "");
			Assert(r50046 != null && r50046.StatusCode == 200 && r50046.Body.Contains("50046"),
				"T291a /api/wiki/quests?q=50046 returned OK");
			int x50046 = readJsonInt(r50046.Body, "x");
			int y50046 = readJsonInt(r50046.Body, "y");
			Assert(x50046 >= 2000 && y50046 >= 4000,
				"T291a Mark #50046 coords converted to pixels (got " + x50046 + "," + y50046 + ", NOT 109,208)");

			// 2) Mark #13072 (door-only 23, 11 -> 460, 220)
			GmApiResponse r13072 = GmWebServer.HandleApiRequest("GET", "/api/wiki/quests?q=13072&includeMisc=1", "");
			Assert(r13072 != null && r13072.StatusCode == 200 && r13072.Body.Contains("13072"),
				"T291b /api/wiki/quests?q=13072 returned OK");
			int x13072 = readJsonInt(r13072.Body, "x");
			int y13072 = readJsonInt(r13072.Body, "y");
			Assert(x13072 == 460 && y13072 == 220,
				"T291b Mark #13072 door tile (23,11) converted to pixels (460,220), got (" + x13072 + "," + y13072 + ")");

			// 3) Mark #13030 (美人魚): stage 0 (not started) -> 60001 (尼厄麗德 quest giver, NOT 60000 conch pickup); stage 1 -> valid next stage
			p1.SetQuestFlag(13030, 0);
			c.Cdb.SaveQuestFlag(cid1, 13030, 0);
			GmApiResponse rMer0 = GmWebServer.HandleApiRequest("GET", "/api/wiki/quests?q=13030&includeMisc=1&charId=" + cid1, "");
			Assert(rMer0 != null && rMer0.StatusCode == 200 && rMer0.Body.Contains("13030"),
				"T291c /api/wiki/quests?q=13030 stage 0 returned OK");
			int nextMap0 = readJsonInt(rMer0.Body, "nextMapId");
			Assert(rMer0.Body.Contains("\"waypoints\":["), "T291c Response contains waypoints array");
			Assert(nextMap0 == 60001, "T291c Mark #13030 stage 0 points to quest giver 60001 (got " + nextMap0 + ")");

			p1.SetQuestFlag(13030, 1);
			c.Cdb.SaveQuestFlag(cid1, 13030, 1);
			GmApiResponse rMer1 = GmWebServer.HandleApiRequest("GET", "/api/wiki/quests?q=13030&includeMisc=1&charId=" + cid1, "");
			Assert(rMer1 != null && rMer1.StatusCode == 200 && rMer1.Body.Contains("13030"),
				"T291d /api/wiki/quests?q=13030 stage 1 returned OK");
			int nextMap1 = readJsonInt(rMer1.Body, "nextMapId");
			Assert(nextMap1 == 60001 || nextMap1 == 60000, "T291d Mark #13030 stage 1 points to valid mermaid stage (got " + nextMap1 + ")");

			// 4) Choice-branch quest givers (not_started) must point to the quest giver, NOT downstream objects
			p1.SetQuestFlag(10048, 0); c.Cdb.SaveQuestFlag(cid1, 10048, 0);
			p1.SetQuestFlag(13006, 0); c.Cdb.SaveQuestFlag(cid1, 13006, 0);
			p1.SetQuestFlag(13170, 0); c.Cdb.SaveQuestFlag(cid1, 13170, 0);

			GmApiResponse r10048 = GmWebServer.HandleApiRequest("GET", "/api/wiki/quests?q=10048&includeMisc=1&charId=" + cid1, "");
			int nm10048 = readJsonInt(r10048.Body, "nextMapId");
			Assert(nm10048 == 11003, "T291e Mark #10048 not_started points to 11003 (got " + nm10048 + ")");

			GmApiResponse r13006 = GmWebServer.HandleApiRequest("GET", "/api/wiki/quests?q=13006&includeMisc=1&charId=" + cid1, "");
			int nm13006 = readJsonInt(r13006.Body, "nextMapId");
			Assert(nm13006 == 11004, "T291f Mark #13006 not_started points to 11004 (got " + nm13006 + ")");

			GmApiResponse r13170 = GmWebServer.HandleApiRequest("GET", "/api/wiki/quests?q=13170&includeMisc=1&charId=" + cid1, "");
			int nm13170 = readJsonInt(r13170.Body, "nextMapId");
			Assert(nm13170 == 60010, "T291g Mark #13170 not_started points to 60010 (got " + nm13170 + ")");

			// h) Cave/tunnel quests when not_started resolve to outdoor non-cave entrance (>= 12000) via reverse-BFS
			int orig15008 = p1.GetQuestFlag(15008);
			int orig15009 = p1.GetQuestFlag(15009);
			int orig13086 = p1.GetQuestFlag(13086);
			int orig13087 = p1.GetQuestFlag(13087);
			int orig13102 = p1.GetQuestFlag(13102);
			int orig13103 = p1.GetQuestFlag(13103);
			try
			{
				p1.SetQuestFlag(15008, 0); c.Cdb.SaveQuestFlag(cid1, 15008, 0);
				p1.SetQuestFlag(15009, 0); c.Cdb.SaveQuestFlag(cid1, 15009, 0);
				GmApiResponse r15008 = GmWebServer.HandleApiRequest("GET", "/api/wiki/quests?q=15008&charId=" + cid1, "");
				Assert(r15008 != null && r15008.StatusCode == 200, "T291h /api/wiki/quests?q=15008 returned OK");
				int nm15008 = readJsonInt(r15008.Body, "nextMapId");
				int nx15008 = readJsonInt(r15008.Body, "nextX");
				int ny15008 = readJsonInt(r15008.Body, "nextY");
				Assert(nm15008 == 60003 && (nx15008 > 40 || ny15008 > 40),
					"T291h Mark #15008 (11103 cave) resolves to outdoor entrance 60003 with real coords, not 11038 or (20,20) (got " + nm15008 + " " + nx15008 + "," + ny15008 + ")");

				p1.SetQuestFlag(13086, 0); c.Cdb.SaveQuestFlag(cid1, 13086, 0);
				p1.SetQuestFlag(13087, 0); c.Cdb.SaveQuestFlag(cid1, 13087, 0);
				GmApiResponse r13086 = GmWebServer.HandleApiRequest("GET", "/api/wiki/quests?q=13086&charId=" + cid1, "");
				Assert(r13086 != null && r13086.StatusCode == 200, "T291h /api/wiki/quests?q=13086 returned OK");
				int nm13086 = readJsonInt(r13086.Body, "nextMapId");
				int nx13086 = readJsonInt(r13086.Body, "nextX");
				int ny13086 = readJsonInt(r13086.Body, "nextY");
				Assert(nm13086 == 60003 && (nx13086 > 40 || ny13086 > 40),
					"T291h Mark #13086 (11037 小蘭的命運) resolves to outdoor entrance 60003 with real coords, not 11038 or (20,20) (got " + nm13086 + " " + nx13086 + "," + ny13086 + ")");

				p1.SetQuestFlag(13102, 0); c.Cdb.SaveQuestFlag(cid1, 13102, 0);
				p1.SetQuestFlag(13103, 0); c.Cdb.SaveQuestFlag(cid1, 13103, 0);
				GmApiResponse r13102 = GmWebServer.HandleApiRequest("GET", "/api/wiki/quests?q=13102&charId=" + cid1, "");
				Assert(r13102 != null && r13102.StatusCode == 200, "T291h /api/wiki/quests?q=13102 returned OK");
				int nm13102 = readJsonInt(r13102.Body, "nextMapId");
				int nx13102 = readJsonInt(r13102.Body, "nextX");
				int ny13102 = readJsonInt(r13102.Body, "nextY");
				Assert(nm13102 == 60003 && (nx13102 > 0 || ny13102 > 0),
					"T291h Mark #13102 (11039 tunnel) resolves to outdoor entrance 60003 (got " + nm13102 + " " + nx13102 + "," + ny13102 + ")");
			}
			finally
			{
				p1.SetQuestFlag(15008, orig15008); c.Cdb.SaveQuestFlag(cid1, 15008, orig15008);
				p1.SetQuestFlag(15009, orig15009); c.Cdb.SaveQuestFlag(cid1, 15009, orig15009);
				p1.SetQuestFlag(13086, orig13086); c.Cdb.SaveQuestFlag(cid1, 13086, orig13086);
				p1.SetQuestFlag(13087, orig13087); c.Cdb.SaveQuestFlag(cid1, 13087, orig13087);
				p1.SetQuestFlag(13102, orig13102); c.Cdb.SaveQuestFlag(cid1, 13102, orig13102);
				p1.SetQuestFlag(13103, orig13103); c.Cdb.SaveQuestFlag(cid1, 13103, orig13103);
			}
		}
		finally
		{
			p1.SetQuestFlag(13030, orig13030);
			c.Cdb.SaveQuestFlag(cid1, 13030, orig13030);
			p1.SetQuestFlag(10048, orig10048);
			c.Cdb.SaveQuestFlag(cid1, 10048, orig10048);
			p1.SetQuestFlag(13006, orig13006);
			c.Cdb.SaveQuestFlag(cid1, 13006, orig13006);
			p1.SetQuestFlag(13170, orig13170);
			c.Cdb.SaveQuestFlag(cid1, 13170, orig13170);
		}
	}

	public static void T295_GmPanel_PartnerQuestLinesOrderAndPrereqs(Phase4Ctx c)
	{
		Console.WriteLine("[Test 295] GM Panel Partner Quest Lines: ordering, stage labels & live prereq checking");
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		ushort testPrereqMark = 13044;
		int orig13044 = p1.GetQuestFlag(testPrereqMark);

		Func<string, string, int> readJsonInt = delegate(string json, string key)
		{
			string needle = "\"" + key + "\":";
			int idx = json.IndexOf(needle, StringComparison.Ordinal);
			if (idx < 0) return -99999;
			idx += needle.Length;
			int end = idx;
			while (end < json.Length && (json[end] == '-' || (json[end] >= '0' && json[end] <= '9'))) end++;
			int val;
			return int.TryParse(json.Substring(idx, end - idx), out val) ? val : -99999;
		};

		try
		{
			// 1) All partners overview
			GmApiResponse rAll = GmWebServer.HandleApiRequest("GET", "/api/wiki/quests?major=partners&sub=all&pageSize=200&charId=" + cid1, "");
			Assert(rAll != null && rAll.StatusCode == 200 && rAll.Body.Contains("\"ok\":true"),
				"T295a /api/wiki/quests?major=partners returned OK");
			int partnerTotal = readJsonInt(rAll.Body, "partners");
			Assert(partnerTotal > 50, "T295a majorCounts.partners > 50 (actual=" + partnerTotal + ")");
			int tabCount = 0;
			int pos = 0;
			int tabsStart = rAll.Body.IndexOf("\"partnerTabs\":[", StringComparison.Ordinal);
			int tabsEnd = (tabsStart >= 0) ? rAll.Body.IndexOf("],\"items\":", tabsStart, StringComparison.Ordinal) : -1;
			if (tabsStart >= 0 && tabsEnd > tabsStart)
			{
				string tabsSlice = rAll.Body.Substring(tabsStart, tabsEnd - tabsStart);
				while ((pos = tabsSlice.IndexOf("\"npcId\":", pos, StringComparison.Ordinal)) >= 0)
				{
					tabCount++;
					pos += 8;
				}
			}
			Assert(tabCount >= 20, "T295a partnerTabs has >= 20 partners (actual=" + tabCount + ")");

			// 2) Roca quest line strictly increasing partnerStep & non-empty partnerStageLabel
			p1.SetQuestFlag(testPrereqMark, 0);
			c.Cdb.SaveQuestFlag(cid1, testPrereqMark, 0);
			GmApiResponse rRoca0 = GmWebServer.HandleApiRequest("GET", "/api/wiki/quests?major=partners&sub=roca&pageSize=50&charId=" + cid1, "");
			Assert(rRoca0 != null && rRoca0.StatusCode == 200 && rRoca0.Body.Contains("\"partnerId\":\"roca\""),
				"T295b Roca quest line returned OK");
			Assert(rRoca0.Body.Contains("\"partnerStageLabel\":") && rRoca0.Body.Contains("入隊"),
				"T295b Roca quest line includes stage labels");

			int prevStep = 0;
			int stepIdx = 0;
			int stepCount = 0;
			int itemsStart = rRoca0.Body.IndexOf("\"items\":[", StringComparison.Ordinal);
			int itemsEnd = (itemsStart >= 0) ? rRoca0.Body.IndexOf("],\"quests\":", itemsStart, StringComparison.Ordinal) : -1;
			string itemsSlice = (itemsStart >= 0 && itemsEnd > itemsStart) ? rRoca0.Body.Substring(itemsStart, itemsEnd - itemsStart) : rRoca0.Body;
			while ((stepIdx = itemsSlice.IndexOf("\"partnerStep\":", stepIdx, StringComparison.Ordinal)) >= 0)
			{
				int valStart = stepIdx + 14;
				int valEnd = valStart;
				while (valEnd < itemsSlice.Length && itemsSlice[valEnd] >= '0' && itemsSlice[valEnd] <= '9') valEnd++;
				int curStep = int.Parse(itemsSlice.Substring(valStart, valEnd - valStart));
				Assert(curStep > prevStep, "T295b Roca partnerStep strictly increasing (" + prevStep + " -> " + curStep + ")");
				prevStep = curStep;
				stepCount++;
				stepIdx = valEnd;
			}
			Assert(stepCount >= 5, "T295b Roca has >= 5 ordered steps (actual=" + stepCount + ")");

			// 3) Live prereq checking on 13044 (initially false, then true after SetQuestFlag)
			string prereqNeedleFalse = "{\"markId\":" + testPrereqMark + ",";
			int pIdx0 = rRoca0.Body.IndexOf(prereqNeedleFalse, StringComparison.Ordinal);
			Assert(pIdx0 >= 0, "T295c Roca contains prereq mark #13044");
			int pEnd0 = rRoca0.Body.IndexOf('}', pIdx0);
			string prereqObj0 = rRoca0.Body.Substring(pIdx0, pEnd0 - pIdx0 + 1);
			Assert(prereqObj0.Contains("\"done\":false"), "T295c Prereq #13044 is done=false when flag is 0 (" + prereqObj0 + ")");

			p1.SetQuestFlag(testPrereqMark, 1);
			c.Cdb.SaveQuestFlag(cid1, testPrereqMark, 1);
			GmApiResponse rRoca1 = GmWebServer.HandleApiRequest("GET", "/api/wiki/quests?major=partners&sub=roca&pageSize=50&charId=" + cid1, "");
			int pIdx1 = rRoca1.Body.IndexOf(prereqNeedleFalse, StringComparison.Ordinal);
			Assert(pIdx1 >= 0, "T295c Roca still contains prereq mark #13044 after flag set");
			int pEnd1 = rRoca1.Body.IndexOf('}', pIdx1);
			string prereqObj1 = rRoca1.Body.Substring(pIdx1, pEnd1 - pIdx1 + 1);
			Assert(prereqObj1.Contains("\"done\":true"), "T295c Prereq #13044 is done=true after flag set to 1 (" + prereqObj1 + ")");

			// 4) Normal regional tab still works and exposes prereqText
			GmApiResponse rReg = GmWebServer.HandleApiRequest("GET", "/api/wiki/quests?major=starter_islands&pageSize=10&charId=" + cid1, "");
			Assert(rReg != null && rReg.StatusCode == 200 && rReg.Body.Contains("\"prereqText\":"),
				"T295d Regional tab still returns OK with prereqText field");

			// 5) Single-even-mark completion (50047 = 1 completes 50046) & no byMark hijacking
			int orig50046 = p1.GetQuestFlag(50046);
			int orig50047 = p1.GetQuestFlag(50047);
			try
			{
				p1.SetQuestFlag(50046, 0);
				c.Cdb.SaveQuestFlag(cid1, 50046, 0);
				p1.SetQuestFlag(50047, 1);
				c.Cdb.SaveQuestFlag(cid1, 50047, 1);

				GmApiResponse rRocaFix = GmWebServer.HandleApiRequest("GET", "/api/wiki/quests?major=partners&sub=roca&pageSize=50&charId=" + cid1, "");
				Assert(rRocaFix != null && rRocaFix.StatusCode == 200, "T295e Roca list returned OK");
				int fxStart = rRocaFix.Body.IndexOf("\"items\":[", StringComparison.Ordinal);
				int fxEnd = (fxStart >= 0) ? rRocaFix.Body.IndexOf("],\"quests\":", fxStart, StringComparison.Ordinal) : -1;
				string fxSlice = (fxStart >= 0 && fxEnd > fxStart) ? rRocaFix.Body.Substring(fxStart, fxEnd - fxStart) : rRocaFix.Body;

				int spaIdx = fxSlice.IndexOf("蘿卡與小蘭洗溫泉大CG", StringComparison.Ordinal);
				Assert(spaIdx >= 0, "T295e Roca contains 蘿卡與小蘭洗溫泉大CG");
				int spaObjStart = fxSlice.LastIndexOf('{', spaIdx);
				int spaObjEnd = fxSlice.IndexOf("\"prereqText\":", spaIdx, StringComparison.Ordinal);
				string spaObj = (spaObjStart >= 0 && spaObjEnd > spaObjStart) ? fxSlice.Substring(spaObjStart, spaObjEnd - spaObjStart) : fxSlice;
				Assert(spaObj.Contains("\"status\":\"done\""), "T295e 50047=1 marks 蘿卡與小蘭洗溫泉大CG (50046) as done");

				Assert(fxSlice.Contains("蘿卡父親的死亡"), "T295e 13098 蘿卡父親的死亡 is not hijacked");
				Assert(fxSlice.Contains("冥王霍爾特"), "T295e 13172 冥王霍爾特 is not hijacked");
				Assert(fxSlice.Contains("穆特的野心"), "T295e 13202 穆特的野心 is not hijacked");
				Assert(!fxSlice.Contains("夥伴入隊：蘿卡"), "T295e Synthetic 夥伴入隊：蘿卡 does not hijack real quests");

				int idxRestart = fxSlice.IndexOf("與蘿卡的再出發", StringComparison.Ordinal);
				int idxFred = fxSlice.IndexOf("死戰！強敵弗雷德！", StringComparison.Ordinal);
				Assert(idxRestart >= 0 && idxFred >= 0 && idxRestart < idxFred,
					"T295e 與蘿卡的再出發 (13052) appears before 死戰！強敵弗雷德！ (13150)");
			}
			finally
			{
				p1.SetQuestFlag(50046, orig50046);
				c.Cdb.SaveQuestFlag(cid1, 50046, orig50046);
				p1.SetQuestFlag(50047, orig50047);
				c.Cdb.SaveQuestFlag(cid1, 50047, orig50047);
			}
		}
		finally
		{
			p1.SetQuestFlag(testPrereqMark, orig13044);
			c.Cdb.SaveQuestFlag(cid1, testPrereqMark, orig13044);
		}
	}

	public static void T296_Pet_NoDuplicateRecruitWhenStoredAndDismissEquipNotice(Phase4Ctx c)
	{
		Console.WriteLine("[Test 296] No duplicate companion recruit when stored in Tent/AC31 & AC15 dismiss equip notice");
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		Wonderland_Private_Server.ActionCodes.AC31.CleanupPlayer(cid1);
		for (byte s = 1; s <= 4; s++) { if (p1.GetPet(s) != null) p1.RemovePet(s, false); }
		p1.Tent.DeserializePetFurniture("");
		c.Cdb.SavePetStorage(cid1, new PetData[10]);

		try
		{
			System.Reflection.MethodInfo miOwns = typeof(QuestEventEngine).GetMethod(
				"OwnsPetAnywhere",
				System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
			System.Reflection.MethodInfo miApply = typeof(QuestEventEngine).GetMethod(
				"ApplyCompanionAction",
				System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
			Assert(miOwns != null && miApply != null, "T296 Reflected OwnsPetAnywhere & ApplyCompanionAction");
			Func<Player, ushort, bool> ownsAnywhere = delegate(Player pl, ushort nid)
			{
				return (bool)miOwns.Invoke(null, new object[] { pl, nid });
			};
			Func<Player, ushort, EvSubSub, string, bool> applyCompanion = delegate(Player pl, ushort mid, EvSubSub act, string tag)
			{
				return (bool)miApply.Invoke(null, new object[] { pl, mid, act, tag });
			};

			// 1) Tent pet furniture blocks duplicate recruit & negative ownership conditions
			TentItem petFurn;
			Assert(p1.Tent.AddFurnitureDirect(39009, 32, 40, 1, 0, 0, out petFurn) && petFurn != null,
				"T296a Placed pet furniture 39009");
			PetData cliff = PetHelper.CreateByNpcId(14175);
			Assert(cliff != null, "T296a Created Cliff (14175)");
			byte dummySub;
			byte dummyGlob;
			Assert(p1.Tent.DepositPetToFurniture(petFurn.index, cliff, out dummySub, out dummyGlob),
				"T296a Deposited Cliff into tent pet furniture");

			Assert(ownsAnywhere(p1, 14175),
				"T296a OwnsPetAnywhere true when Cliff stored in Tent");
			EvSub condNotHas2 = new EvSub { words = new ushort[] { 2, 2, 14175, 0, 0, 0 } };
			EvSub condNotHas4 = new EvSub { words = new ushort[] { 2, 4, 14175, 0, 0, 0 } };
			EvSub condNotHas9 = new EvSub { words = new ushort[] { 2, 9, 14175, 0, 0, 0 } };
			Assert(!QuestEventEngine.EvaluateCondition(p1, condNotHas2), "T296a Cond (2,2,14175) false when stored in Tent");
			Assert(!QuestEventEngine.EvaluateCondition(p1, condNotHas4), "T296a Cond (2,4,14175) false when stored in Tent");
			Assert(!QuestEventEngine.EvaluateCondition(p1, condNotHas9), "T296a Cond (2,9,14175) false when stored in Tent");

			EvSubSub joinAct = new EvSubSub { dialogPtr = 3, d1 = 1, d2 = 14175 };
			Assert(!applyCompanion(p1, 11040, joinAct, "T296"),
				"T296a ApplyCompanionAction blocked when Cliff stored in Tent");
			Assert(p1.PetCount == 0, "T296a No duplicate Cliff added to party");

			// 2) AC31 pet storage blocks duplicate recruit
			p1.Tent.DeserializePetFurniture("");
			Assert(!ownsAnywhere(p1, 14175), "T296b OwnsPetAnywhere false after Tent cleared");
			PetData[] stor = new PetData[10];
			stor[0] = PetHelper.CreateByNpcId(14175);
			c.Cdb.SavePetStorage(cid1, stor);
			Wonderland_Private_Server.ActionCodes.AC31.CleanupPlayer(cid1);

			Assert(ownsAnywhere(p1, 14175), "T296b OwnsPetAnywhere true when Cliff in AC31 storage");
			Assert(!QuestEventEngine.EvaluateCondition(p1, condNotHas2), "T296b Cond (2,2,14175) false when in AC31 storage");
			Assert(!applyCompanion(p1, 11040, joinAct, "T296"),
				"T296b ApplyCompanionAction blocked when Cliff in AC31 storage");

			// 3) Reborn Cliff (31028) satisfies base Cliff (14175) ownership check
			c.Cdb.SavePetStorage(cid1, new PetData[10]);
			Wonderland_Private_Server.ActionCodes.AC31.CleanupPlayer(cid1);
			PetData rebornCliff = new PetData { NpcID = 31028, Name = "克里夫", Level = 1, CurHP = 100, CurSP = 50, Reborn = true };
			Assert(p1.AddPet(rebornCliff, false), "T296c Added reborn Cliff (31028) to party");
			Assert(ownsAnywhere(p1, 14175), "T296c OwnsPetAnywhere(14175) true when reborn 31028 owned");
			Assert(!applyCompanion(p1, 11040, joinAct, "T296"),
				"T296c ApplyCompanionAction blocked when reborn Cliff owned");
			p1.RemovePet(rebornCliff.Slot, false);

			// 4) AC15 sub=2 blocks dismiss with chat notice when equipped, succeeds once unequipped
			PetData eqCliff = PetHelper.CreateByNpcId(14175);
			eqCliff.EquipIds = new ushort[] { 0, 0, 18065, 0, 0, 0 };
			Assert(p1.AddPet(eqCliff, false), "T296d Added equipped Cliff to party");
			byte cSlot = eqCliff.Slot;

			Wonderland_Private_Server.ActionCodes.AC15 ac15 = new Wonderland_Private_Server.ActionCodes.AC15();
			DrainOutgoingPackets(p1);
			{
				RecievePacket rp = new RecievePacket(new byte[] { 244, 68, 3, 0, 15, 2, cSlot });
				rp.Unpack8();
				ac15.ProcessPkt(p1, rp);
			}
			Assert(p1.GetPet(cSlot) != null, "T296d Equipped Cliff was NOT dismissed");
			List<byte[]> outMsgs = DrainOutgoingPackets(p1);
			bool gotNotice = false;
			for (int i = 0; i < outMsgs.Count; i++)
			{
				byte[] b = outMsgs[i];
				if (b != null && b.Length >= 6 && b[4] == 2 && b[5] == 2)
				{
					gotNotice = true;
					break;
				}
			}
			Assert(gotNotice, "T296d AC15 sub=2 sent AC 2,2 chat notice when blocked by equipment");

			eqCliff.EquipIds[2] = 0;
			DrainOutgoingPackets(p1);
			{
				RecievePacket rp2 = new RecievePacket(new byte[] { 244, 68, 3, 0, 15, 2, cSlot });
				rp2.Unpack8();
				ac15.ProcessPkt(p1, rp2);
			}
			Assert(p1.GetPet(cSlot) == null, "T296d Unequipped Cliff was dismissed");
		}
		finally
		{
			p1.Tent.DeserializePetFurniture("");
			c.Cdb.SavePetStorage(cid1, new PetData[10]);
			Wonderland_Private_Server.ActionCodes.AC31.CleanupPlayer(cid1);
			for (byte s = 1; s <= 4; s++) { if (p1.GetPet(s) != null) p1.RemovePet(s, false); }
		}
	}
}
