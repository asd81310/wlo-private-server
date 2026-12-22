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

class TestPhase3D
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
		Assert(NpcDatLoader.Load(Path.Combine(SrvDir, @"Data\Npc.dat")), "Loaded Npc.dat");
		Assert(SkillDatLoader.Load(Path.Combine(SrvDir, @"Data\Skill.dat")), "Loaded Skill.dat");
		Assert(EveEventLoader.Load(@"D:\Game\WLO\client\data\eve.Emg"), "Loaded eve.Emg");

		PhxItemDat itemDat = new PhxItemDat();
		Assert(itemDat.Load(Path.Combine(SrvDir, @"Data\itemDat.wpdat")).Result, "Loaded itemDat.wpdat");

		// 1. PetHelper.CreateByNpcId(14162) -> Loka
		Console.WriteLine("[Test 1] PetHelper & Packet Formats");
		PetData loka = PetHelper.CreateByNpcId(14162);
		Assert(loka != null && loka.NpcID == 14162 && loka.Name.Length > 0, "Created Loka NpcID=14162 name=" + (loka != null ? loka.Name : ""));
		Assert(loka.FullHP > 20 && loka.CurHP == loka.FullHP, "Loka FullHP=" + loka.FullHP);

		Player p = CreateTestPlayer(9999994u, itemDat);
		byte[] pktAdd = p.BuildPetAddPacket(loka).Buffer.ToArray();
		Assert(pktAdd.Length == 56 && pktAdd[4] == 15 && pktAdd[5] == 1 && pktAdd[14] == 1, "BuildPetAddPacket length == 56 (AC=15,1 + 50B, normalMode=1) got " + pktAdd.Length + " mode=" + pktAdd[14]);
		byte[] pktRem = p.BuildPetRemovePacket(1).Buffer.ToArray();
		Assert(pktRem.Length == 11 && pktRem[4] == 15 && pktRem[5] == 2 && pktRem[10] == 1, "BuildPetRemovePacket length == 11 (AC=15,2 + 5B) got " + pktRem.Length);

		p.AddPet(loka, false);
		Assert(p.MountPet(1, false) && p.MountedPetSlot == 1, "MountPet(1) succeeded");
		byte[] pktMount = Tools.FromFormat("bbbdd", 15, 16, (byte)1, p.CharID, loka.NpcID).Buffer.ToArray();
		Assert(pktMount.Length == 15 && pktMount[4] == 15 && pktMount[5] == 16 && pktMount[6] == 1,
			"AC=15,16 mount packet len=15 slot=1");
		p.DismountPet(false);
		byte[] pktDismount = Tools.FromFormat("bbd", 15, 17, p.CharID).Buffer.ToArray();
		Assert(p.MountedPetSlot == 0 && pktDismount.Length == 10 && pktDismount[4] == 15 && pktDismount[5] == 17,
			"AC=15,17 dismount packet len=10");

		// 2. MariaDB charpets persistence
		Console.WriteLine("[Test 2] MariaDB charpets persistence");
		CharacterDataBase cdb = new CharacterDataBase();
		GameDataBase gdb = new GameDataBase();
		gdb.ItemDat = itemDat;
		ConfigureDb(cdb);
		ConfigureDb(gdb);
		Assert(cdb.TestConnection(), "CharacterDataBase.TestConnection()");
		cdb.EnsurePetsTable();

		uint dbCid = 9999994u;
		try
		{
			cdb.ExecuteNonQuery("DELETE FROM charpets WHERE charID = 9999994;");
			loka.Slot = 1;
			loka.IsActive = true;
			loka.Amity = 77;
			loka.CurHP = Math.Max(1, loka.FullHP - 15);
			Assert(cdb.SavePets(dbCid, new List<PetData> { loka }), "SavePets wrote Loka to charpets");

			Player pDb = CreateTestPlayer(dbCid, itemDat);
			gdb.LoadFinalData(pDb);
			PetHelper.HydrateLoadedPets(pDb);
			Assert(pDb.PetCount == 1 && pDb.ActivePetSlot == 1, "LoadFinalData restored 1 pet active slot=1");
			PetData loadedLoka = pDb.GetActivePet();
			Assert(loadedLoka != null && loadedLoka.NpcID == 14162 && loadedLoka.Amity == 77 && loadedLoka.CurHP == loka.CurHP,
				"Loaded Loka fields match (Amity=77, CurHP=" + loadedLoka.CurHP + ")");
		}
		finally
		{
			cdb.ExecuteNonQuery("DELETE FROM charpets WHERE charID = 9999994;");
		}

		// 3. QuestEventEngine Map 12001 ev=3 (Loka dp=3 join & w0==2 conditions)
		Console.WriteLine("[Test 3] QuestEventEngine dp==3 Loka Join & w0==2 Conditions");
		Player pQ = CreateTestPlayer(9999993u, itemDat);
		EvNpc lokaNpc = EveEventLoader.GetNpc(12001, 1);
		Assert(lokaNpc != null, "Loaded Loka EvNpc (map 12001 click 1)");
		Assert(QuestEventEngine.StartNpcInteraction(pQ, 12001, 1, lokaNpc), "StartNpcInteraction(Loka)");
		Assert(QuestEventEngine.OnDialogNext(pQ), "EventLock AC 20,7 ACK");
		Assert(QuestEventEngine.OnDialogNext(pQ), "Dialog #1");
		Assert(QuestEventEngine.OnDialogNext(pQ), "Dialog #2 -> menu");
		Assert(QuestEventEngine.OnMenuChoice(pQ, 30), "Accept quest -> entered SUB#5");
		for (int s = 0; s < 9; s++)
		{
			Assert(QuestEventEngine.OnDialogNext(pQ), "SUB#5 dialog next #" + (s + 1));
		}
		Assert(pQ.HasPet(14162), "SUB#5 dp==3 added Loka (14162) to Player!");
		Assert(pQ.ActivePetSlot == 1, "Loka auto-set active slot=1");

		EvSub condHasPet = new EvSub { words = new ushort[] { 2, 1, 14162, 0, 0, 256 } };
		EvSub condNoPet = new EvSub { words = new ushort[] { 2, 2, 14162, 0, 0, 256 } };
		EvSub condFreeSlots = new EvSub { words = new ushort[] { 2, 5, 0, (ushort)((3 << 8) | 5), 0, 256 } };
		Assert(QuestEventEngine.EvaluateCondition(pQ, condHasPet), "Condition (2,1,14162) HasPet == true");
		Assert(!QuestEventEngine.EvaluateCondition(pQ, condNoPet), "Condition (2,2,14162) !HasPet == false");
		Assert(QuestEventEngine.EvaluateCondition(pQ, condFreeSlots), "Condition (2,5,op=5,target=3) FreePetSlots == 3 -> true");
		QuestEventEngine.ClearSession(pQ.CharID);

		// 4. Inventory.onItemUsed with tgrt=1 heals pet HP
		Console.WriteLine("[Test 4] Inventory Consumable on Pet (tgrt=1)");
		ushort healItemId = 0;
		for (ushort id = 41001; id <= 42000; id++)
		{
			var ii = itemDat.GetItemByID(id);
			if (ii != null && ii.ItemID == id)
			{
				Game.Code.Item tmp = new Game.Code.Item();
				tmp.CopyFrom(ii);
				if (tmp.RestoreHP > 0) { healItemId = id; break; }
			}
		}
		Assert(healItemId > 0, "Found healing item " + healItemId);
		pQ.Inv.AddItem(healItemId, 2);
		PetData qPet = pQ.GetPet(1);
		qPet.CurHP = 10;
		pQ.Inv.onItemUsed(1, 1, 1);
		Assert(qPet.CurHP > 10 && pQ.Inv[1].Ammt == 1, "onItemUsed(tgrt=1) healed pet HP 10 -> " + qPet.CurHP + " & consumed 1 item");

		// 5. BattleManager Pet Participation, Capture & Exp Gain
		Console.WriteLine("[Test 5] BattleManager Pet Combat, Capture & EXP");
		Player pBat = CreateTestPlayer(9999992u, itemDat);
		PetData batPet = PetHelper.CreateByNpcId(14162);
		batPet.CurHP = batPet.FullHP;
		Assert(pBat.AddPet(batPet, false) && pBat.SetActivePet(1, false), "Added & activated Loka on battle test player");

		Type bmType = typeof(BattleManager);
		Type bsType = bmType.GetNestedType("BattleSession", BindingFlags.NonPublic);
		Type ptType = bmType.GetNestedType("PendingTurn", BindingFlags.NonPublic);
		object bs = Activator.CreateInstance(bsType);
		bsType.GetField("Player").SetValue(bs, pBat);
		bsType.GetField("Pet").SetValue(bs, batPet);
		List<MobFighter> mobsField = (List<MobFighter>)bsType.GetField("Mobs").GetValue(bs);
		MobFighter m1 = new MobFighter(17001, "Jelly", 1, 100, 20, 5, 5, 5, 5, 5, 1);
		m1.GridX = 1; m1.GridY = 2;
		mobsField.Add(m1);

		object petTurn = Activator.CreateInstance(ptType);
		ptType.GetField("ActorIndex").SetValue(petTurn, -1);
		ptType.GetField("DstX").SetValue(petTurn, (byte)1);
		ptType.GetField("DstY").SetValue(petTurn, (byte)2);
		ptType.GetField("SkillId").SetValue(petTurn, (ushort)10001);
		MethodInfo execPet = bmType.GetMethod("ExecutePetTurn", BindingFlags.Static | BindingFlags.NonPublic);
		execPet.Invoke(null, new object[] { bs, pBat, batPet, petTurn });
		Assert(m1.CurHP < 100, "ExecutePetTurn damaged mob HP 100 -> " + m1.CurHP);

		// Capture test: low HP Lv.1 mob with free pet slots succeeds reliably within a few attempts
		bool captured = false;
		for (int attempt = 0; attempt < 15 && !captured; attempt++)
		{
			m1.CurHP = 1;
			object capTurn = Activator.CreateInstance(ptType);
			ptType.GetField("ActorIndex").SetValue(capTurn, 0);
			ptType.GetField("DstX").SetValue(capTurn, (byte)1);
			ptType.GetField("DstY").SetValue(capTurn, (byte)2);
			ptType.GetField("SkillId").SetValue(capTurn, (ushort)10008);
			captured = BattleManager.ExecutePlayerCaptureTurn(bs, pBat, capTurn);
		}
		Assert(captured && pBat.PetCount == 2 && m1.CurHP == 0, "Capture (10008) succeeded, PetCount=2, mob HP=0");

		// Pet EXP gain & level up (client-aligned FUN_00762e30 curve)
		byte oldPetLv = batPet.Level;
		long reqExp = PetData.ExpForSingleLevel(oldPetLv + 1, batPet.Reborn);
		bool leveled = batPet.GainExp(reqExp);
		Assert(leveled && batPet.Level > oldPetLv, "Pet GainExp(" + reqExp + ") leveled up " + oldPetLv + " -> " + batPet.Level);

		Console.WriteLine("ALL PHASE 3D TESTS PASSED");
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
