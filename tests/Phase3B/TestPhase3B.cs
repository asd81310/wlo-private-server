using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using DataBase;
using DataFiles;
using Game;
using Network;
using RCLibrary.Core;
using Server;

class TestPhase3B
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
        bool ok = EveEventLoader.Load(@"D:\Game\WLO\client\data\eve.Emg");
        Assert(ok, "Loaded eve.Emg maps=" + EveEventLoader.MapCount);

        PhxItemDat itemDat = new PhxItemDat();
        Player p = CreateTestPlayer(9999999u, itemDat);

        // Test 1: Chest Map 10003 ev=1
        Console.WriteLine("[Test 1] Map 10003 ev=1 (Chest)");
        EvEvent evChest = EveEventLoader.GetEvent(10003, 1);
        List<QuestEventEngine.EvBranch> chestBranches = QuestEventEngine.ParseBranches(evChest);
        Assert(chestBranches.Count >= 1, "Chest branches count=" + chestBranches.Count);
        QuestEventEngine.EvBranch bChest0 = QuestEventEngine.FindMatchingClickBranch(p, chestBranches);
        Assert(bChest0 != null && bChest0.Head.subIndex == 1, "Chest initial matches SUB#1");
        p.SetQuestFlag(12027, 1);
        QuestEventEngine.EvBranch bChest1 = QuestEventEngine.FindMatchingClickBranch(p, chestBranches);
        Assert(bChest1 == null, "Chest after flag 12027=1 returns null");
        p.SetQuestFlag(12027, 0);

        // Test 2: Loka Map 12001 ev=3
        Console.WriteLine("[Test 2] Map 12001 ev=3 (Loka)");
        EvEvent evLoka = EveEventLoader.GetEvent(12001, 3);
        List<QuestEventEngine.EvBranch> lokaBranches = QuestEventEngine.ParseBranches(evLoka);
        QuestEventEngine.EvBranch bLoka0 = QuestEventEngine.FindMatchingClickBranch(p, lokaBranches);
        Assert(bLoka0 != null && bLoka0.Head.subIndex == 1, "Loka initial matches SUB#1");

        QuestEventEngine.EvBranch bLokaAccept = QuestEventEngine.FindMatchingChoiceBranch(p, lokaBranches, 1, 30);
        Assert(bLokaAccept != null && bLokaAccept.Head.subIndex == 5, "Loka choice (1,30) matches SUB#5 (got " + (bLokaAccept != null ? bLokaAccept.Head.subIndex.ToString() : "null") + ")");

        QuestEventEngine.EvBranch bLokaReject = QuestEventEngine.FindMatchingChoiceBranch(p, lokaBranches, 1, 31);
        Assert(bLokaReject != null && bLokaReject.Head.subIndex == 7, "Loka choice (1,31) matches SUB#7");

        p.SetQuestFlag(13044, 1);
        QuestEventEngine.EvBranch bLokaWait = QuestEventEngine.FindMatchingClickBranch(p, lokaBranches);
        Assert(bLokaWait != null && bLokaWait.Head.subIndex == 8, "Loka flag 13044=1 matches SUB#8 (got " + (bLokaWait != null ? bLokaWait.Head.subIndex.ToString() : "null") + ")");

        p.SetQuestFlag(13044, 5);
        QuestEventEngine.EvBranch bLokaTurnIn = QuestEventEngine.FindMatchingClickBranch(p, lokaBranches);
        Assert(bLokaTurnIn != null && bLokaTurnIn.Head.subIndex == 14, "Loka flag 13044=5 (empty bag) matches SUB#14");

        QuestEventEngine.EvBranch bLokaRew30 = QuestEventEngine.FindMatchingChoiceBranch(p, lokaBranches, 5, 30);
        Assert(bLokaRew30 != null && bLokaRew30.Head.subIndex == 17, "Loka reward choice (5,30) matches SUB#17");
        QuestEventEngine.EvBranch bLokaRew31 = QuestEventEngine.FindMatchingChoiceBranch(p, lokaBranches, 5, 31);
        Assert(bLokaRew31 != null && bLokaRew31.Head.subIndex == 18, "Loka reward choice (5,31) matches SUB#18");
        p.SetQuestFlag(13044, 0);

        // Test 3: Shops Map 12000 ev=31 & 34
        Console.WriteLine("[Test 3] Map 12000 ev=31 & ev=34 (Shops)");
        ushort[][] shopCases = new ushort[][] { new ushort[] { 31, 5 }, new ushort[] { 34, 9 } };
        for (int i = 0; i < shopCases.Length; i++)
        {
            ushort evId = shopCases[i][0];
            ushort grp = shopCases[i][1];
            EvEvent evShop = EveEventLoader.GetEvent(12000, evId);
            List<QuestEventEngine.EvBranch> sb = QuestEventEngine.ParseBranches(evShop);
            QuestEventEngine.EvBranch bClick = QuestEventEngine.FindMatchingClickBranch(p, sb);
            Assert(bClick != null && bClick.Head.subIndex == 1, "Shop ev=" + evId + " click matches SUB#1");
            QuestEventEngine.EvBranch bBuy = QuestEventEngine.FindMatchingChoiceBranch(p, sb, grp, 30);
            Assert(bBuy != null && bBuy.Head.subIndex == 2, "Shop ev=" + evId + " choice (" + grp + ",30) matches SUB#2");
            QuestEventEngine.EvBranch bSell = QuestEventEngine.FindMatchingChoiceBranch(p, sb, grp, 31);
            Assert(bSell != null && bSell.Head.subIndex == 3, "Shop ev=" + evId + " choice (" + grp + ",31) matches SUB#3");
        }

        // Test 4: MariaDB persistence
        Console.WriteLine("[Test 4] MariaDB charquest & charunlocks round-trip");
        CharacterDataBase cdb = new CharacterDataBase();
        GameDataBase gdb = new GameDataBase();
        gdb.ItemDat = itemDat;
        ConfigureDb(cdb);
        ConfigureDb(gdb);

        Assert(cdb.TestConnection(), "CharacterDataBase.TestConnection()");
        Assert(gdb.TestConnection(), "GameDataBase.TestConnection()");

        uint testCid = 9999999u;
        try
        {
            cdb.ExecuteNonQuery("DELETE FROM charquest WHERE charID = 9999999;");
            cdb.ExecuteNonQuery("DELETE FROM charunlocks WHERE charID = 9999999;");

            cdb.SaveQuestFlag(testCid, 13044, 1);
            cdb.SaveQuestFlag(testCid, 12027, 1);
            cdb.SaveUnlock(testCid, 12001, 3);

            Player pLoad = CreateTestPlayer(testCid, itemDat);
            Assert(pLoad.CharID == testCid, "Test player CharID==" + testCid);
            gdb.LoadFinalData(pLoad);

            Assert(pLoad.GetQuestFlag(13044) == 1, "LoadFinalData restored quest flag 13044=1");
            Assert(pLoad.GetQuestFlag(12027) == 1, "LoadFinalData restored quest flag 12027=1");
            Assert(pLoad.HasUnlock(12001, 3), "LoadFinalData restored unlock (12001,3)");

            cdb.SaveQuestFlag(testCid, 13044, 0);
            Player pLoad2 = CreateTestPlayer(testCid, itemDat);
            gdb.LoadFinalData(pLoad2);
            Assert(pLoad2.GetQuestFlag(13044) == 0, "SaveQuestFlag(val=0) removed flag 13044");
            Assert(pLoad2.GetQuestFlag(12027) == 1, "Flag 12027 preserved");
        }
        finally
        {
            cdb.ExecuteNonQuery("DELETE FROM charquest WHERE charID = 9999999;");
            cdb.ExecuteNonQuery("DELETE FROM charunlocks WHERE charID = 9999999;");
            Console.WriteLine("  [CLEANUP] Removed test charID=9999999 rows from charquest & charunlocks");
        }

        // Test 5: Step-by-step dialog advance (Map 12001 ev=3 Loka)
        Console.WriteLine("[Test 5] Step-by-step dialog advance (Map 12001 ev=3 Loka)");
        Player pStep = CreateTestPlayer(9999998u, itemDat);
        EvNpc lokaNpc = EveEventLoader.GetNpc(12001, 1);
        Assert(lokaNpc != null, "Loaded Loka EvNpc (map 12001 click 1)");
        bool wDlg, wMenu;
        int actIdx;
        Assert(QuestEventEngine.StartNpcInteraction(pStep, 12001, 1, lokaNpc), "StartNpcInteraction(Loka) started");
        Assert(QuestEventEngine.OnDialogNext(pStep), "EventLock AC 20,7 ACK");
        Assert(QuestEventEngine.GetSessionState(pStep.CharID, out wDlg, out wMenu, out actIdx) && wDlg && !wMenu && actIdx == 1,
            "Stopped at dialog #1 (WaitingDialog=true, ActionIndex=1)");
        Assert(QuestEventEngine.OnDialogNext(pStep), "OnDialogNext #1");
        Assert(QuestEventEngine.GetSessionState(pStep.CharID, out wDlg, out wMenu, out actIdx) && wDlg && !wMenu && actIdx == 2,
            "Stopped at dialog #2 (WaitingDialog=true, ActionIndex=2)");
        Assert(QuestEventEngine.OnDialogNext(pStep), "OnDialogNext #2");
        Assert(QuestEventEngine.GetSessionState(pStep.CharID, out wDlg, out wMenu, out actIdx) && !wDlg && wMenu && actIdx == 3,
            "Stopped at choice menu (WaitingMenu=true, ActionIndex=3)");
        Assert(QuestEventEngine.OnMenuChoice(pStep, 30), "OnMenuChoice(30) entered SUB#5");
        Assert(QuestEventEngine.OnDialogNext(pStep), "SUB#5 absorbed menu-close AC 20,6");
        Assert(QuestEventEngine.GetSessionState(pStep.CharID, out wDlg, out wMenu, out actIdx) && wDlg && !wMenu && actIdx == 1,
            "SUB#5 stopped at dialog #1 (WaitingDialog=true, ActionIndex=1)");
        Assert(pStep.GetQuestFlag(13044) == 0, "Flag 13044 still 0 during SUB#5 dialogs");
        for (int step = 2; step <= 8; step++)
        {
            Assert(QuestEventEngine.OnDialogNext(pStep), "SUB#5 OnDialogNext #" + (step - 1));
            Assert(QuestEventEngine.GetSessionState(pStep.CharID, out wDlg, out wMenu, out actIdx) && wDlg && !wMenu && actIdx == step,
                "SUB#5 stopped at dialog #" + step);
            Assert(pStep.GetQuestFlag(13044) == 0, "Flag 13044 still 0 at step " + step);
        }
        Assert(QuestEventEngine.OnDialogNext(pStep), "SUB#5 final OnDialogNext");
        Assert(!QuestEventEngine.GetSessionState(pStep.CharID, out wDlg, out wMenu, out actIdx), "Session closed after final step");
        Assert(pStep.GetQuestFlag(13044) == 1, "Flag 13044 set to 1 after final step");
        // Verify AC 20,9,40 fallback when WaitingDialog==true and WaitingMenu==false
        pStep.SetQuestFlag(13044, 0);
        Assert(QuestEventEngine.StartNpcInteraction(pStep, 12001, 1, lokaNpc), "Restart Loka for choice=40 test");
        Assert(QuestEventEngine.OnDialogNext(pStep), "EventLock AC 20,7 ACK (choice=40 test)");
        Assert(QuestEventEngine.OnMenuChoice(pStep, 40), "OnMenuChoice(40) while WaitingDialog advances to dialog #2");
        Assert(QuestEventEngine.GetSessionState(pStep.CharID, out wDlg, out wMenu, out actIdx) && wDlg && actIdx == 2,
            "choice=40 advanced ActionIndex to 2");
        QuestEventEngine.ClearSession(pStep.CharID);

        Console.WriteLine("ALL PHASE 3B REGRESSION TESTS PASSED");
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
