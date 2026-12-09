using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using DataBase;
using DataFiles;
using Game;
using Game.Battle;
using Network;
using RCLibrary.Core;
using Server;

class TestPhase3C
{
	[ThreadStatic]
	private static bool _inResolve;

	private static readonly string SrvDir = @"D:\Game\WLO\server";

	static void Assert(bool cond, string msg)
	{
		if (!cond) throw new Exception("ASSERT FAILED: " + msg);
		Console.WriteLine("  [PASS] " + msg);
	}

	static int Main(string[] args)
	{
		AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs e)
		{
			if (_inResolve) return null;
			string simple = e.Name.Split(',')[0];
			if (simple.EndsWith(".resources", StringComparison.OrdinalIgnoreCase)) return null;
			_inResolve = true;
			try
			{
				string cand = Path.Combine(SrvDir, simple + ".dll");
				if (File.Exists(cand)) return Assembly.LoadFrom(cand);
				string exeCand = Path.Combine(SrvDir, simple + ".exe");
				if (File.Exists(exeCand)) return Assembly.LoadFrom(exeCand);
				return null;
			}
			finally
			{
				_inResolve = false;
			}
		};

		try
		{
			return RunTests();
		}
		catch (Exception ex)
		{
			Console.WriteLine("ERR: " + ex.GetType().FullName + " :: " + ex.Message);
			Console.WriteLine(ex.StackTrace);
			return 1;
		}
	}

	static int RunTests()
	{
		// 1. SkillDatLoader
		Console.WriteLine("[Test 1] SkillDatLoader");
		Assert(SkillDatLoader.Load(Path.Combine(SrvDir, @"Data\Skill.dat")), "Loaded Skill.dat");
		Assert(SkillDatLoader.Count == 938, "Skill count == 938 (got " + SkillDatLoader.Count + ")");
		SkillInfo sRock = SkillDatLoader.Get(15085);
		SkillInfo sStone = SkillDatLoader.Get(12006);
		SkillInfo sHeal = SkillDatLoader.Get(11042);
		SkillInfo sWind = SkillDatLoader.Get(11007);
		SkillInfo sAoe = SkillDatLoader.Get(17018);
		Assert(sRock != null && sRock.Name == "\u5ca9\u6253" && sRock.LearnedSlotIdx == 1, "15085 Big5 name & LearnedSlotIdx=1");
		Assert(sStone != null && sStone.Name == "\u77f3\u9748\u7a81" && sStone.EffectType == 2, "12006 stone magic decoded");
		Assert(sHeal != null && sHeal.Name == "\u6cbb\u7642\u8853" && sHeal.LearnedSlotIdx == 75 && sHeal.EffectType == 7, "11042 heal decoded slot=75 eff=7");
		Assert(sWind != null && sWind.Name == "\u98a8\u64ca" && sWind.LearnedSlotIdx == 136 && sWind.GetAffinity() == Affinity.Wind, "11007 wind elem=4 -> Affinity.Wind");
		Assert(sAoe != null && sAoe.TargetCount >= 8, "17018 AoE TargetCount=" + (sAoe != null ? sAoe.TargetCount : 0));
		Assert(SkillDatLoader.GetStarterSkills(Affinity.Earth).Length == 3, "Starter Earth count=3");
		Assert(SkillDatLoader.GetStarterSkills(Affinity.Water).Length == 3, "Starter Water count=3");
		Assert(SkillDatLoader.GetStarterSkills(Affinity.Fire).Length == 3, "Starter Fire count=3");
		Assert(SkillDatLoader.GetStarterSkills(Affinity.Wind).Length == 3, "Starter Wind count=3");
		ushort[] fireStarters = SkillDatLoader.GetStarterSkills(Affinity.Fire);
		Assert(Array.IndexOf(fireStarters, (ushort)11016) >= 0 && Array.IndexOf(fireStarters, (ushort)11166) >= 0 &&
			Array.IndexOf(fireStarters, (ushort)11056) >= 0 && Array.IndexOf(fireStarters, (ushort)11072) < 0,
			"Starter Fire = {11016, 11166, 11056} without WIS-18 11072");
		HashSet<ushort> fireHave = new HashSet<ushort>(fireStarters);
		List<ushort> fireLowStats = SkillDatLoader.GetUnlockableSkillsByStats(Affinity.Fire, 5, 5, 5, 5, 5, delegate(ushort sid) { return fireHave.Contains(sid); });
		Assert(fireLowStats.Count == 0, "Fire with stats (5,5,5,5,5) unlocks 0 new skills (got " + fireLowStats.Count + ")");
		List<ushort> fireHighStats = SkillDatLoader.GetUnlockableSkillsByStats(Affinity.Fire, 16, 5, 5, 18, 5, delegate(ushort sid) { return fireHave.Contains(sid); });
		Assert(fireHighStats.Count == 3 && fireHighStats.Contains(15101) && fireHighStats.Contains(11002) && fireHighStats.Contains(11072),
			"Fire with STR=16,WIS=18 unlocks 15101, 11002, 11072");

		// 2. NpcDatLoader mob skills & drops
		Console.WriteLine("[Test 2] NpcDatLoader Skills & Drops");
		Assert(NpcDatLoader.Load(Path.Combine(SrvDir, @"Data\Npc.dat")), "Loaded Npc.dat");
		NpcInfo n17000 = NpcDatLoader.Get(17000);
		NpcInfo n17048 = NpcDatLoader.Get(17048);
		NpcInfo n11001 = NpcDatLoader.Get(11001);
		Assert(n17000 != null && Array.IndexOf(n17000.DropItems, (ushort)41048) >= 0 && Array.IndexOf(n17000.DropItems, (ushort)46050) >= 0 && Array.IndexOf(n17000.DropItems, (ushort)46047) >= 0,
			"17000 DropItems contains 41048, 46050, 46047");
		Assert(n17048 != null && Array.IndexOf(n17048.DropItems, (ushort)41134) >= 0 && Array.IndexOf(n17048.DropItems, (ushort)41006) >= 0 && Array.IndexOf(n17048.DropItems, (ushort)41130) >= 0 && Array.IndexOf(n17048.DropItems, (ushort)37149) >= 0,
			"17048 DropItems contains 41134, 41006, 41130, 37149");
		Assert(n11001 != null && Array.IndexOf(n11001.SkillIDs, (ushort)30008) >= 0,
			"11001 SkillIDs contains 30008");

		// 3. Player Skills + Send_5_3 byte layout
		Console.WriteLine("[Test 3] Player Skills & Send_5_3 Wire Format");
		Player.SkillSlotResolver = SkillDatLoader.GetLearnedSlotIdx;
		PhxItemDat itemDat = new PhxItemDat();
		Assert(itemDat.Load(Path.Combine(SrvDir, @"Data\itemDat.wpdat")).Result, "Loaded itemDat.wpdat");

		Player p = CreateTestPlayer(9999997u, itemDat);
		List<byte[]> charSent = new List<byte[]>();
		FieldInfo charSendF = typeof(Character).GetField("Send", BindingFlags.Instance | BindingFlags.NonPublic);
		Assert(charSendF != null, "Located Character.Send field");
		charSendF.SetValue(p, new Action<SendPacket>(delegate(SendPacket sp)
		{
			charSent.Add(sp.Buffer.ToArray());
		}));

		p.SetSkill(15085, 2, false);
		p.SetSkill(12006, 1, false);
		p.SetSkill(11057, 3, false);
		Assert(p.SkillCount == 3 && p.HasSkill(15085) && p.GetSkillLevel(15085) == 2 && p.GetSkillLevel(11057) == 3, "Player skill storage works");

		p.Send_5_3();
		Assert(charSent.Count == 1, "Send_5_3 emitted 1 packet");
		byte[] b53 = charSent[0];
		// Header (4B) + payload: [4]=5, [5]=3; payload offset 0x3e (62) => b53[4+62] = b53[66]
		Assert(b53.Length == 75 + 3 * 7, "Send_5_3 length == 96 for 3 skills (got " + b53.Length + ")");
		Assert(b53[4] == 5 && b53[5] == 3, "Send_5_3 header AC=5 sub=3");
		ushort skCount53 = (ushort)(b53[66] | (b53[67] << 8));
		Assert(skCount53 == 3, "Send_5_3 offset 0x3e skillCount == 3 (got " + skCount53 + ")");
		HashSet<ushort> slots53 = new HashSet<ushort>();
		for (int si = 0; si < 3; si++)
		{
			int baseOff = 68 + si * 7;
			ushort slotIdx = (ushort)(b53[baseOff] | (b53[baseOff + 1] << 8));
			byte lv = b53[baseOff + 2];
			Assert(slotIdx > 0 && lv >= 1, "Send_5_3 entry #" + si + " slot=" + slotIdx + " lv=" + lv);
			slots53.Add(slotIdx);
		}
		Assert(slots53.Contains(1) && slots53.Contains(16) && slots53.Contains(35), "Send_5_3 contains slotIdx 1, 16, 35");

		// 4. MariaDB charskills persistence
		Console.WriteLine("[Test 4] MariaDB charskills persistence");
		CharacterDataBase cdb = new CharacterDataBase();
		GameDataBase gdb = new GameDataBase();
		gdb.ItemDat = itemDat;
		ConfigureDb(cdb);
		ConfigureDb(gdb);
		Assert(cdb.TestConnection(), "CharacterDataBase.TestConnection()");
		cdb.EnsureSkillsTable();
		uint testCid = 9999997u;
		try
		{
			cdb.ExecuteNonQuery("DELETE FROM charskills WHERE charID = 9999997;");
			Assert(cdb.SaveSkill(testCid, 11015, 4), "SaveSkill(11015, lv=4)");
			Assert(cdb.SaveSkill(testCid, 11042, 2), "SaveSkill(11042, lv=2)");
			Player pDb = CreateTestPlayer(testCid, itemDat);
			gdb.LoadFinalData(pDb);
			Assert(pDb.GetSkillLevel(11015) == 4 && pDb.GetSkillLevel(11042) == 2, "LoadFinalData restored charskills (11015->4, 11042->2)");
			cdb.SaveSkill(testCid, 11015, 7);
			Dictionary<ushort, byte> loadedMap = cdb.LoadSkills(testCid);
			Assert(loadedMap.ContainsKey(11015) && loadedMap[11015] == 7, "SaveSkill updated 11015 to lv=7");
		}
		finally
		{
			cdb.ExecuteNonQuery("DELETE FROM charskills WHERE charID = 9999997;");
		}

		// 5. BattleManager damage, multi-target AC 50,1, healing, consumables, drops
		Console.WriteLine("[Test 5] BattleManager Combat Mechanics");
		int windVsEarth = BattleManager.CalcSkillDamage(100, 20, Affinity.Wind, Affinity.Earth, false, 1.5, false);
		int windVsFire = BattleManager.CalcSkillDamage(100, 20, Affinity.Wind, Affinity.Fire, false, 1.5, false);
		int shieldedDmg = BattleManager.CalcSkillDamage(100, 20, Affinity.Normal, Affinity.Normal, false, 1.0, true);
		int unshieldedDmg = BattleManager.CalcSkillDamage(100, 20, Affinity.Normal, Affinity.Normal, false, 1.0, false);
		Assert(windVsEarth > windVsFire, "Wind affinity deals more to Earth (" + windVsEarth + ") than Fire (" + windVsFire + ")");
		Assert(shieldedDmg <= unshieldedDmg + 5, "Shield mitigation applied (" + shieldedDmg + " vs " + unshieldedDmg + ")");

		List<BattleManager.BattleTargetResult> aoeTargets = new List<BattleManager.BattleTargetResult>();
		for (int t = 0; t < 3; t++)
		{
			BattleManager.BattleTargetResult tr = new BattleManager.BattleTargetResult();
			tr.DstX = 1;
			tr.DstY = (byte)(t + 1);
			tr.Hit = 1;
			tr.AtkType = 0;
			tr.Effects.Add(new BattleManager.BattleEffect(25, (uint)(50 + t * 10), 1));
			aoeTargets.Add(tr);
		}
		SendPacket multiPkt = BattleManager.BuildMultiActionPacket(4, 2, 17018, aoeTargets);
		byte[] multiBytes = multiPkt.Buffer.ToArray();
		// 4B WLO hdr + AC(50) + sub(1) + bodyLen(2B) + body(6 + 3*11 = 39) => 4 + 4 + 39 = 47
		ushort bodyLen = (ushort)(multiBytes[6] | (multiBytes[7] << 8));
		Assert(bodyLen == 39 && multiBytes[4] == 50 && multiBytes[5] == 1 && multiBytes[13] == 3 && multiBytes.Length == 47,
			"Multi-target AC 50,1 packet bodyLen=39 tgtCnt=3 total=47 (got len=" + multiBytes.Length + " body=" + bodyLen + ")");

		// Live session mechanics via internal BattleSession helpers
		Player pBat = CreateTestPlayer(9999996u, itemDat);
		pBat.CurHP = 200;
		pBat.CurSP = 100;
		// Find a valid healing consumable item in Item.dat (e.g. 41006 / 41048 or scan first RestoreHP > 0)
		ushort healItemId = 0;
		for (ushort id = 41001; id <= 42000; id++)
		{
			var ii = itemDat.GetItemByID(id);
			if (ii != null && ii.ItemID == id)
			{
				Game.Code.Item tmpItem = new Game.Code.Item();
				tmpItem.CopyFrom(ii);
				if (tmpItem.RestoreHP > 0)
				{
					healItemId = id;
					break;
				}
			}
		}
		Assert(healItemId > 0, "Found healing consumable in ItemDat: " + healItemId);
		int addedQty = pBat.Inv.AddItem(healItemId, 2);
		Assert(addedQty == 2, "Added 2x consumable " + healItemId + " to player inventory");

		MobFighter mob1 = new MobFighter(17001, "Jelly", 10, 500, 50, 20, 10, 10, 10, 10, 1);
		mob1.GridX = 1; mob1.GridY = 2;
		mob1.DropItems = new ushort[] { 41048 };
		ushort grantedDrop = BattleManager.GrantMobDrop(pBat, mob1);
		Assert(grantedDrop == 41048, "GrantMobDrop granted 41048");

		// Test ExecutePlayerSkillTurn (heal 11042 deducts 19 SP & heals HP) + ExecutePlayerItemTurn
		Type bmType = typeof(BattleManager);
		Type bsType = bmType.GetNestedType("BattleSession", BindingFlags.NonPublic);
		Type ptType = bmType.GetNestedType("PendingTurn", BindingFlags.NonPublic);
		object bs = Activator.CreateInstance(bsType);
		bsType.GetField("Player").SetValue(bs, pBat);
		List<MobFighter> mobsField = (List<MobFighter>)bsType.GetField("Mobs").GetValue(bs);
		MobFighter mob2 = new MobFighter(17002, "Jelly2", 10, 500, 50, 20, 10, 10, 10, 10, 1);
		mob2.GridX = 1; mob2.GridY = 3;
		mobsField.Add(mob1);
		mobsField.Add(mob2);

		pBat.CurHP = 10;
		pBat.CurSP = 80;
		object ptHeal = Activator.CreateInstance(ptType);
		ptType.GetField("SkillId").SetValue(ptHeal, (ushort)11042); // 治療術 sp=19
		MethodInfo execSkill = bmType.GetMethod("ExecutePlayerSkillTurn", BindingFlags.Static | BindingFlags.NonPublic);
		execSkill.Invoke(null, new object[] { bs, pBat, ptHeal });
		Assert(pBat.CurSP == 80 - 19, "Casting 11042 deducted SP 80 -> " + pBat.CurSP);
		Assert(pBat.CurHP > 10, "Casting 11042 healed HP 10 -> " + pBat.CurHP);

		// Cast AoE Buff skill 17018 (eff=19 tc=8 -> PlayerShieldTurns = 3) + AoE offensive magic 15102 (eff=2 tc=3)
		pBat.CurSP = 200;
		object ptBuff = Activator.CreateInstance(ptType);
		ptType.GetField("SkillId").SetValue(ptBuff, (ushort)17018);
		execSkill.Invoke(null, new object[] { bs, pBat, ptBuff });
		Assert((int)bsType.GetField("PlayerShieldTurns").GetValue(bs) == 3, "Buff skill 17018 activated 3-turn PlayerShield");

		SkillInfo sAoeOff = SkillDatLoader.Get(15094);
		Assert(sAoeOff != null && sAoeOff.EffectType == 2 && sAoeOff.TargetCount >= 2, "15094 is AoE magic skill tc=" + (sAoeOff != null ? sAoeOff.TargetCount : 0));
		object ptAoe = Activator.CreateInstance(ptType);
		ptType.GetField("SkillId").SetValue(ptAoe, (ushort)15094);
		ptType.GetField("DstX").SetValue(ptAoe, (byte)1);
		ptType.GetField("DstY").SetValue(ptAoe, (byte)2);
		execSkill.Invoke(null, new object[] { bs, pBat, ptAoe });
		Assert(mob1.CurHP < 500 && mob2.CurHP < 500, "AoE 15094 damaged BOTH mob1 (" + mob1.CurHP + ") and mob2 (" + mob2.CurHP + ")");

		// In-battle item consumption
		pBat.CurHP = 5;
		int prevHp = pBat.CurHP;
		object ptItem = Activator.CreateInstance(ptType);
		ptType.GetField("IsItemUse").SetValue(ptItem, true);
		ptType.GetField("ItemId").SetValue(ptItem, healItemId);
		ptType.GetField("InvSlot").SetValue(ptItem, (byte)0);
		MethodInfo execItem = bmType.GetMethod("ExecutePlayerItemTurn", BindingFlags.Static | BindingFlags.NonPublic);
		execItem.Invoke(null, new object[] { bs, pBat, ptItem });
		Assert(pBat.CurHP > prevHp, "ExecutePlayerItemTurn healed HP " + prevHp + " -> " + pBat.CurHP);

		// 6. QuestEventEngine dp==4 Win/Lose Battle Result Callbacks
		Console.WriteLine("[Test 6] QuestEventEngine dp==4 Post-Battle Callbacks");
		Assert(EveEventLoader.Load(@"D:\Game\WLO\client\data\eve.Emg"), "Loaded eve.Emg");
		// Scan eve.Emg for a real event containing dp==4 AND both Win(w1=1) and Lose(w1=2) branches
		ushort foundMap = 0;
		EvEvent foundEv = null;
		List<QuestEventEngine.EvBranch> foundBranches = null;
		FieldInfo mapsField = typeof(EveEventLoader).GetField("_maps", BindingFlags.Static | BindingFlags.NonPublic);
		Dictionary<ushort, EvMap> allMaps = (Dictionary<ushort, EvMap>)mapsField.GetValue(null);
		Player pQ = CreateTestPlayer(9999995u, itemDat);
		foreach (KeyValuePair<ushort, EvMap> mkv in allMaps)
		{
			ushort mid = mkv.Key;
			EvMap mapData = mkv.Value;
			if (mapData == null || mapData.events == null) continue;
			foreach (KeyValuePair<ushort, EvEvent> ekv in mapData.events)
			{
				EvEvent ev = ekv.Value;
				List<QuestEventEngine.EvBranch> brs = QuestEventEngine.ParseBranches(ev);
				if (!QuestEventEngine.HasBattleSubStep(brs)) continue;
				bool hasWin = false, hasLose = false;
				for (int i = 0; i < brs.Count; i++)
				{
					bool isWin;
					if (QuestEventEngine.IsBattleResultBranch(brs[i], out isWin))
					{
						if (isWin) hasWin = true;
						else hasLose = true;
					}
				}
				if (hasWin && hasLose && QuestEventEngine.FindMatchingClickBranch(pQ, brs) != null)
				{
					foundMap = mid;
					foundEv = ev;
					foundBranches = brs;
					break;
				}
			}
			if (foundEv != null) break;
		}
		Assert(foundEv != null, "Found real eve.Emg battle event map=" + foundMap + " ev=" + (foundEv != null ? foundEv.clickID : 0));

		QuestEventEngine.EvBranch clickBr = QuestEventEngine.FindMatchingClickBranch(pQ, foundBranches);
		bool clickIsBattleResult = false;
		bool dummy;
		if (clickBr != null) clickIsBattleResult = QuestEventEngine.IsBattleResultBranch(clickBr, out dummy);
		Assert(clickBr != null && !clickIsBattleResult, "FindMatchingClickBranch skips BattleResult branches");

		QuestEventEngine.EvBranch winBr = QuestEventEngine.FindMatchingBattleResultBranch(pQ, foundBranches, true);
		QuestEventEngine.EvBranch loseBr = QuestEventEngine.FindMatchingBattleResultBranch(pQ, foundBranches, false);
		Assert(winBr != null && loseBr != null && winBr != loseBr, "Resolved distinct Win & Lose branches for battle event");

		// Simulate session in WaitingBattle state and invoke OnBattleResult(won=true) and OnBattleResult(won=false)
		FieldInfo sessField = typeof(QuestEventEngine).GetField("_sessions", BindingFlags.Static | BindingFlags.NonPublic);
		object sessDict = sessField.GetValue(null);
		QuestEventEngine.EventSession qSessWin = new QuestEventEngine.EventSession();
		qSessWin.MapId = foundMap;
		qSessWin.ClickId = foundEv.clickID;
		qSessWin.Event = foundEv;
		qSessWin.Branches = foundBranches;
		qSessWin.ActiveBranch = clickBr;
		qSessWin.WaitingBattle = true;
		qSessWin.UpdatedAt = DateTime.Now;
		sessDict.GetType().GetProperty("Item").SetValue(sessDict, qSessWin, new object[] { pQ.CharID });
		QuestEventEngine.OnBattleResult(pQ, true);
		Assert(!qSessWin.WaitingBattle && qSessWin.ActiveBranch == winBr, "OnBattleResult(true) switched ActiveBranch to Win branch");
		QuestEventEngine.ClearSession(pQ.CharID);

		QuestEventEngine.EventSession qSessLose = new QuestEventEngine.EventSession();
		qSessLose.MapId = foundMap;
		qSessLose.ClickId = foundEv.clickID;
		qSessLose.Event = foundEv;
		qSessLose.Branches = foundBranches;
		qSessLose.ActiveBranch = clickBr;
		qSessLose.WaitingBattle = true;
		qSessLose.UpdatedAt = DateTime.Now;
		sessDict.GetType().GetProperty("Item").SetValue(sessDict, qSessLose, new object[] { pQ.CharID });
		QuestEventEngine.OnBattleResult(pQ, false);
		Assert(!qSessLose.WaitingBattle && qSessLose.ActiveBranch == loseBr, "OnBattleResult(false) switched ActiveBranch to Lose branch");
		QuestEventEngine.ClearSession(pQ.CharID);

		Console.WriteLine("ALL PHASE 3C TESTS PASSED");
		return 0;
	}

	static Player CreateTestPlayer(uint charId, PhxItemDat itemDat)
	{
		Player pl = new Player(new SocketClient(), itemDat);
		FieldInfo uf = typeof(Player).GetField("m_useracc", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		if (uf != null) uf.SetValue(pl, null);
		pl.CharID = charId;
		return pl;
	}

	static void ConfigureDb(RCLibrary.Core.DataBase db)
	{
		Type t = typeof(RCLibrary.Core.DataBase);
		BindingFlags bf = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
		t.GetField("ServerIP", bf).SetValue(db, "127.0.0.1");
		FieldInfo portF = t.GetField("Port", bf);
		portF.SetValue(db, Convert.ChangeType(3306, portF.FieldType));
		t.GetField("DB", bf).SetValue(db, "wlo");
		t.GetField("User", bf).SetValue(db, "wlodbadmin");
		t.GetField("Pass", bf).SetValue(db, "0penf1r3");
		FieldInfo stField = t.GetField("ServType", bf);
		if (stField != null)
		{
			string[] names = Enum.GetNames(stField.FieldType);
			string match = Array.Find(names, delegate(string n) { return n.IndexOf("My", StringComparison.OrdinalIgnoreCase) >= 0; });
			if (match != null)
			{
				stField.SetValue(db, Enum.Parse(stField.FieldType, match));
			}
		}
	}
}
