using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using DataBase;
using DataFiles;
using Game;
using Server;

/// <summary>Per-test fixture. Rebuilt (fresh Players, clean DB rows, no party/trade/quest state) before EVERY test.</summary>
public class Phase4Ctx
{
	public uint Cid1 = 9999999u;
	public uint Cid2 = 9999998u;

	public CharacterDataBase Cdb;
	public GameDataBase Gdb;
	public PhxItemDat ItemDat;
	public Player P1, P2;
	public GameMap Map;

	public void Reset()
	{
		Teardown();
		TestEnv.CleanupAll(Cdb, Cid1);
		TestEnv.CleanupAll(Cdb, Cid2);
		QuestEventEngine.ClearPlayerState(Cid1);
		QuestEventEngine.ClearPlayerState(Cid2);
		P1 = TestEnv.CreateTestPlayer(Cid1, "TestLeader", ItemDat);
		P2 = TestEnv.CreateTestPlayer(Cid2, "TestMate", ItemDat);
		Map = new GameMap();
		P1.CurMap = Map;
		P2.CurMap = Map;
		Cdb.OnCharacterJoin(P1);
		Cdb.OnCharacterJoin(P2);
	}

	public void Teardown()
	{
		PartyManager.OnPlayerDisconnect(Cid1);
		PartyManager.OnPlayerDisconnect(Cid2);
		TradeManager.OnPlayerDisconnect(Cid1);
		TradeManager.OnPlayerDisconnect(Cid2);
		if (P1 != null) { try { Cdb.OnCharacterLeave(P1); } catch { } }
		if (P2 != null) { try { Cdb.OnCharacterLeave(P2); } catch { } }
		QuestEventEngine.ClearPlayerState(Cid1);
		QuestEventEngine.ClearPlayerState(Cid2);
		TestEnv.CleanupAll(Cdb, Cid1);
		TestEnv.CleanupAll(Cdb, Cid2);
		P1 = null;
		P2 = null;
	}
}

/// <summary>Test runner. Usage: TestPhase4.exe [filter ...]  (substring match on method name, e.g. "Tent", "T05", "World_7")</summary>
static partial class Phase4Tests
{
	static void Assert(bool cond, string msg) { TestEnv.Assert(cond, msg); }
	static Player CreateTestPlayer(uint id, string name, PhxItemDat itemDat) { return TestEnv.CreateTestPlayer(id, name, itemDat); }
	static List<byte[]> DrainOutgoingPackets(Player pl) { return TestEnv.DrainOutgoingPackets(pl); }
	static void CleanupAll(CharacterDataBase cdb, uint cid) { TestEnv.CleanupAll(cdb, cid); }
	static void ConfigureDb(RCLibrary.Core.DataBase db) { TestEnv.ConfigureDb(db); }
	static string SrvDir { get { return TestEnv.SrvDir; } }

	static int Main(string[] args)
	{
		TestEnv.InstallResolver();
		try { return Run(args); }
		catch (Exception ex)
		{
			Console.WriteLine("ERR: " + ex.GetType().FullName + " :: " + ex.Message);
			Console.WriteLine(ex.StackTrace);
			return 1;
		}
	}

	static int Run(string[] args)
	{
		string srv = TestEnv.SrvDir;
		Assert(ItemDatLoader.Load(Path.Combine(srv, @"Data\Item.dat")), "Loaded Item.dat");
		Assert(Compound2DatLoader.Load(Path.Combine(srv, @"Data\Compound2.dat")), "Loaded Compound2.dat");
		Assert(NpcDatLoader.Load(Path.Combine(srv, @"Data\Npc.dat")), "Loaded Npc.dat");
		Assert(SkillDatLoader.Load(Path.Combine(srv, @"Data\Skill.dat")), "Loaded Skill.dat");
		PhxItemDat itemDat = new PhxItemDat();
		itemDat.onDebug = delegate(object o) { };
		Assert(itemDat.Load(Path.Combine(srv, @"Data\itemDat.wpdat")).Result, "Loaded PhxItemDat");

		Phase4Ctx ctx = new Phase4Ctx();
		ctx.ItemDat = itemDat;
		ctx.Cdb = new CharacterDataBase();
		ctx.Gdb = new GameDataBase();
		ctx.Cdb.ItemDat = itemDat;
		ctx.Gdb.ItemDat = itemDat;
		TestEnv.ConfigureDb(ctx.Cdb);
		TestEnv.ConfigureDb(ctx.Gdb);
		Assert(ctx.Cdb.TestConnection(), "CharacterDataBase.TestConnection()");
		Type cgType = typeof(BattleManager).Assembly.GetType("System.cGlobal");
		BindingFlags sbf = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
		cgType.GetField("gCharacterDataBase", sbf).SetValue(null, ctx.Cdb);
		cgType.GetField("gGameDataBase", sbf).SetValue(null, ctx.Gdb);

		List<MethodInfo> tests = new List<MethodInfo>();
		foreach (MethodInfo mi in typeof(Phase4Tests).GetMethods(BindingFlags.Static | BindingFlags.Public))
		{
			if (!mi.Name.StartsWith("T") || mi.GetParameters().Length != 1) continue;
			if (mi.GetParameters()[0].ParameterType != typeof(Phase4Ctx)) continue;
			bool match = args.Length == 0;
			for (int i = 0; i < args.Length; i++)
				if (mi.Name.IndexOf(args[i], StringComparison.OrdinalIgnoreCase) >= 0) match = true;
			if (match) tests.Add(mi);
		}
		tests.Sort(delegate(MethodInfo a, MethodInfo b) { return string.CompareOrdinal(a.Name, b.Name); });

		List<string> failed = new List<string>();
		int passed = 0;
		for (int i = 0; i < tests.Count; i++)
		{
			Console.WriteLine("=== " + tests[i].Name);
			try
			{
				ctx.Reset();
				tests[i].Invoke(null, new object[] { ctx });
				passed++;
			}
			catch (Exception ex)
			{
				Exception inner = (ex is TargetInvocationException && ex.InnerException != null) ? ex.InnerException : ex;
				Console.WriteLine("  [FAIL] " + tests[i].Name + " :: " + inner.Message);
				Console.WriteLine(inner.StackTrace);
				failed.Add(tests[i].Name);
			}
		}
		ctx.Teardown();

		Console.WriteLine("PHASE 4 SUMMARY: " + passed + " passed, " + failed.Count + " failed, " + tests.Count + " total");
		if (failed.Count > 0)
		{
			for (int i = 0; i < failed.Count; i++) Console.WriteLine("  FAILED: " + failed[i]);
			return 1;
		}
		Console.WriteLine("ALL PHASE 4 TESTS PASSED");
		return 0;
	}
}

