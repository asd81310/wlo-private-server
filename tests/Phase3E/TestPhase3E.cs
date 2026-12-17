using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using DataBase;
using DataFiles;
using Game;
using Game.Code;
using Network;
using Server;
using Wonderland_Private_Server.ActionCodes;

class TestPhase3E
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

	[MethodImpl(MethodImplOptions.NoInlining)]
	static int RunTests()
	{
		Assert(ItemDatLoader.Load(Path.Combine(SrvDir, @"Data\Item.dat")), "Loaded Item.dat");
		Assert(NpcDatLoader.Load(Path.Combine(SrvDir, @"Data\Npc.dat")), "Loaded Npc.dat");
		Assert(CompoundDatLoader.Load(@"D:\Game\WLO\client\data\Compound.dat"), "Loaded Compound.dat");
		PhxItemDat itemDat = new PhxItemDat();
		Assert(itemDat.Load(Path.Combine(SrvDir, @"Data\itemDat.wpdat")).Result, "Loaded itemDat.wpdat");
		Type cgType = typeof(PetHelper).Assembly.GetType("System.cGlobal");
		if (cgType != null)
		{
			FieldInfo idm = cgType.GetField("ItemDatManager", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
			if (idm != null) idm.SetValue(null, itemDat);
		}

		// 1. CompoundDatLoader & ItemDatLoader Rank/WearAt
		Console.WriteLine("[Test 1] CompoundDatLoader & ItemDatLoader");
		Assert(CompoundDatLoader.Count >= 1360, "CompoundDatLoader.Count >= 1360 (got " + CompoundDatLoader.Count + ")");
		ItemPriceInfo it21001 = ItemDatLoader.Get(21001);
		Assert(it21001 != null && it21001.Type == 12 && it21001.WearAt == 2 && it21001.Rank >= 1,
			"21001 decoded Type=" + (it21001 != null ? it21001.Type : 0) + " WearAt=" + (it21001 != null ? it21001.WearAt : 0) + " Rank=" + (it21001 != null ? it21001.Rank : 0));

		ItemPriceInfo mat1 = ItemDatLoader.Get(10002);
		Assert(mat1 != null && mat1.Type == 1, "10002 Type == 1");
		List<ItemPriceInfo> compIn = new List<ItemPriceInfo>();
		compIn.Add(mat1);
		compIn.Add(mat1);
		ushort compOut = 0;
		Assert(CompoundDatLoader.TryCompound(compIn, new Random(42), out compOut) && compOut > 0,
			"TryCompound(10002, 10002) -> " + compOut);

		ItemPriceInfo badMat = new ItemPriceInfo();
		badMat.ItemID = 60000;
		badMat.Type = 250;
		List<ItemPriceInfo> badIn = new List<ItemPriceInfo>();
		badIn.Add(badMat);
		badIn.Add(badMat);
		ushort badOut = 0;
		Assert(!CompoundDatLoader.TryCompound(badIn, new Random(42), out badOut),
			"TryCompound(Type=250, Type=250) returns false");

		// 2. Pet Equipment, AC 23,24 Login Packet, AC 23,17/18 & AC 23,14 Compound
		Console.WriteLine("[Test 2] Pet Equipment & AC23 Handlers");
		Player p = CreateTestPlayer(9999993u, itemDat);
		PetData loka = PetHelper.CreateByNpcId(14162);
		Assert(loka != null && loka.EquipIds[2] == 10063 && loka.EquipAtk == 10 && loka.EquipDef == 10,
			"Loka (14162) starts with 10063 (ATK+10, DEF+10): eq3=" + loka.EquipIds[2] + " atk=" + loka.EquipAtk + " def=" + loka.EquipDef);

		PetData xiaolan = PetHelper.CreateByNpcId(14156);
		Assert(xiaolan != null && xiaolan.EquipIds[5] == 25028 && xiaolan.EquipAtk == 11 && xiaolan.EquipDef == 10,
			"XiaoLan (14156) starts with 25028 in slot 6 (ATK+11, DEF+10)");

		PetData niss = PetHelper.CreateByNpcId(14081);
		PetData monkey = PetHelper.CreateByNpcId(17162);
		bool nissEmpty = niss != null && niss.EquipIds.All(id => id == 0);
		bool monkeyEmpty = monkey != null && monkey.EquipIds.All(id => id == 0);
		Assert(nissEmpty && monkeyEmpty, "Niss (14081) & Monkey (17162) start with no starter equipment");

		DrainPackets(p);
		Assert(p.AddPet(loka, true), "Added Loka to player (notify=true)");
		List<byte[]> joinPkts = DrainPackets(p);
		bool saw15_1 = joinPkts.Any(b => b.Length >= 6 && b[4] == 15 && b[5] == 1);
		bool saw23_24 = joinPkts.Any(b => b.Length >= 9 && b[4] == 23 && b[5] == 24 && (ushort)(b[7] | (b[8] << 8)) == 10063);
		bool saw8_2 = joinPkts.Any(b => b.Length >= 6 && b[4] == 8 && b[5] == 2);
		Assert(saw15_1 && saw23_24 && saw8_2, "AddPet(loka, true) emitted AC 15,1 + AC 23,24 (10063) + AC 8,2");

		// Unequip Loka's starter 10063 into bag slot 50 before running 10002 (+1/+1) equip test
		Assert(AC23.ProcessPetUnequip(p, 1, 3, 50), "Unequipped Loka starter 10063 into bag slot 50");
		Assert(loka.EquipIds[2] == 0 && loka.EquipAtk == 0 && p.Inv[50].ItemID == 10063,
			"Starter 10063 moved to bag slot 50 & Loka EquipAtk reset to 0");

		byte[] eqLoginPkt = p.BuildPetEquipLoginPacket(1, 21001, 0).Buffer.ToArray();
		Assert(eqLoginPkt.Length == 28 && eqLoginPkt[4] == 23 && eqLoginPkt[5] == 24 && eqLoginPkt[6] == 1,
			"BuildPetEquipLoginPacket len == 28 (AC=23,24 + 22B) got " + eqLoginPkt.Length);

		// Find an equipment item with ATK or DEF bonus in itemDat
		ushort equipId = 0;
		for (ushort id = 10001; id <= 25000; id++)
		{
			PhxItemInfo pi = itemDat.GetItemByID(id);
			if (pi != null && pi.Equippos >= 1 && pi.Equippos <= 6 && pi.StatusType != null &&
				(pi.StatusType[0] == 210 || pi.StatusType[0] == 211) && pi.StatusUp[0] > 0)
			{
				equipId = id;
				break;
			}
		}
		Assert(equipId > 0 && p.Inv.AddItem(equipId, 1) > 0, "Added test equip " + equipId + " to bag");
		byte eqBagSlot = 0;
		for (byte s = 1; s <= 50; s++)
		{
			if (p.Inv[s].ItemID == equipId) { eqBagSlot = s; break; }
		}
		Assert(eqBagSlot > 0, "Found equip at bag slot " + eqBagSlot);
		int baseAtk = loka.FullAtk;
		int baseDef = loka.FullDef;
		Assert(AC23.ProcessPetEquip(p, 1, eqBagSlot), "AC23.ProcessPetEquip(1, " + eqBagSlot + ") succeeded");
		Assert(p.Inv[eqBagSlot].ItemID == 0, "Bag slot cleared after pet equip");
		Assert(loka.FullAtk > baseAtk || loka.FullDef > baseDef,
			"Pet stats increased: ATK " + baseAtk + "->" + loka.FullAtk + ", DEF " + baseDef + "->" + loka.FullDef);
		Assert(loka.EquipAtk == 1 && loka.EquipDef == 1 && loka.FullAtk == baseAtk + 1 && loka.FullDef == baseDef + 1,
			"Exact +100 bias decoded for 10002: EquipAtk=" + loka.EquipAtk + ", EquipDef=" + loka.EquipDef);

		byte wearSlot = (byte)itemDat.GetItemByID(equipId).Equippos;
		Assert(AC23.ProcessPetUnequip(p, 1, wearSlot, eqBagSlot), "AC23.ProcessPetUnequip succeeded");
		Assert(loka.EquipIds[wearSlot - 1] == 0 && p.Inv[eqBagSlot].ItemID == equipId, "Equip returned to bag & cleared from pet");

		// Regression: positive dual-stat weapon 15052 (Honor Claw: +2 ATK, +2 SPD) & negative-stat weapon 12091 (Heavy Spear: -8 SPD)
		loka.EquipIds[2] = 15052;
		PetHelper.RecalcPetEquipBonuses(loka, itemDat);
		Assert(loka.EquipAtk == 2 && loka.EquipSpd == 2,
			"Honor Claw (15052) gives +2 ATK / +2 SPD (got +" + loka.EquipAtk + " ATK / +" + loka.EquipSpd + " SPD)");

		loka.EquipIds[2] = 12091;
		PetHelper.RecalcPetEquipBonuses(loka, itemDat);
		Assert(loka.EquipSpd == -8,
			"Heavy Spear (12091) gives -8 SPD (got " + loka.EquipSpd + " SPD)");

		loka.EquipIds[2] = 0;
		PetHelper.RecalcPetEquipBonuses(loka, itemDat);

		// Re-equip for DB test
		Assert(AC23.ProcessPetEquip(p, 1, eqBagSlot), "Re-equipped pet for DB persistence test");

		// Test ProcessCompound on bag
		Assert(p.Inv.AddItem(10002, 2) > 0, "Added 2x 10002 to bag");
		List<byte> cSlots = new List<byte>();
		for (byte s = 1; s <= 50 && cSlots.Count < 2; s++)
		{
			if (p.Inv[s].ItemID == 10002)
			{
				cSlots.Add(s);
				if (p.Inv[s].Ammt >= 2 && cSlots.Count == 1)
				{
					// Split or add another item type=1
					break;
				}
			}
		}
		Assert(p.Inv.AddItem(10003, 1) > 0, "Added 10003 to bag");
		byte slotA = 0, slotB = 0;
		for (byte s = 1; s <= 50; s++)
		{
			if (p.Inv[s].ItemID == 10002 && slotA == 0) slotA = s;
			else if (p.Inv[s].ItemID == 10003 && slotB == 0) slotB = s;
		}
		if (slotA > 0 && slotB > 0)
		{
			List<byte> twoSlots = new List<byte>();
			twoSlots.Add(slotA);
			twoSlots.Add(slotB);
			Assert(AC23.ProcessCompound(p, twoSlots), "AC23.ProcessCompound consumed inputs & created output");
		}

		// 3. MariaDB charpets.equips & storage persistence
		Console.WriteLine("[Test 3] MariaDB charpets.equips & Storage persistence");
		CharacterDataBase cdb = new CharacterDataBase();
		GameDataBase gdb = new GameDataBase();
		cdb.ItemDat = itemDat;
		gdb.ItemDat = itemDat;
		ConfigureDb(cdb);
		ConfigureDb(gdb);
		Assert(cdb.TestConnection(), "CharacterDataBase.TestConnection()");
		cdb.EnsurePetsTable();

		uint dbCid = 9999993u;
		try
		{
			cdb.ExecuteNonQuery("DELETE FROM charpets WHERE charID = 9999993;");
			cdb.ExecuteNonQuery("DELETE FROM inventory WHERE charID = 9999993;");

			Assert(cdb.SavePets(dbCid, p.GetPetsSnapshot()), "SavePets wrote pet equips=" + loka.SerializeEquips());

			// Store an item into Storage
			InvItem stItem = new InvItem();
			stItem.CopyFrom(itemDat.GetItemByID(41001));
			stItem.Ammt = 3;
			p.Storage[1].CopyFrom(stItem);
			Assert(cdb.WritePlayer(dbCid, p), "WritePlayer saved storage & pets");

			Player pLoaded = CreateTestPlayer(dbCid, itemDat);
			gdb.LoadFinalData(pLoaded);
			PetHelper.HydrateLoadedPets(pLoaded);
			PetData loadedPet = pLoaded.GetPet(1);
			Assert(loadedPet != null && loadedPet.EquipIds[wearSlot - 1] == equipId,
				"LoadFinalData restored pet equipId=" + (loadedPet != null ? loadedPet.EquipIds[wearSlot - 1] : 0));
			Assert(loadedPet.FullAtk > baseAtk || loadedPet.FullDef > baseDef,
				"HydrateLoadedPets recalculated pet equip bonuses");
			Assert(pLoaded.Storage[1].ItemID == 41001 && pLoaded.Storage[1].Ammt == 3,
				"LoadFinalData restored Storage[1] (41001 x3)");
		}
		finally
		{
			cdb.ExecuteNonQuery("DELETE FROM charpets WHERE charID = 9999993;");
			cdb.ExecuteNonQuery("DELETE FROM inventory WHERE charID = 9999993;");
		}

		Console.WriteLine("ALL PHASE 3E TESTS PASSED");
		return 0;
	}

	static Player CreateTestPlayer(uint charId, PhxItemDat itemDat)
	{
		SocketClient sc = new SocketClient();
		BindingFlags cbf = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
		Type c3 = typeof(SocketClient).BaseType;
		c3.GetField("m_Disconnected", cbf).SetValue(sc, false);
		c3.GetField("is_recieving", cbf).SetValue(sc, true);
		c3.GetField("is_sending", cbf).SetValue(sc, true);
		Player pl = new Player(sc, itemDat);
		FieldInfo uf = typeof(Player).GetField("m_useracc", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		if (uf != null) uf.SetValue(pl, null);
		pl.CharID = charId;
		return pl;
	}

	static List<byte[]> DrainPackets(Player pl)
	{
		List<byte[]> res = new List<byte[]>();
		BindingFlags bf = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
		object sock = typeof(Player).GetField("m_socket", bf).GetValue(pl);
		object q = typeof(SocketClient).BaseType.GetField("m_OutgoingPackets", bf).GetValue(sock);
		MethodInfo tryDequeue = q.GetType().GetMethod("TryDequeue");
		object[] args = new object[1];
		while ((bool)tryDequeue.Invoke(q, args))
		{
			RCLibrary.Core.Networking.IPacket pkt = args[0] as RCLibrary.Core.Networking.IPacket;
			if (pkt != null && pkt.Buffer != null) res.Add(pkt.Buffer.ToArray());
		}
		return res;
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
			if (match != null) stField.SetValue(db, Enum.Parse(stField.FieldType, match));
		}
	}
}
