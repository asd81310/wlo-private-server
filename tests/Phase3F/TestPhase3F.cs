using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using DataBase;
using DataFiles;
using Game;
using Game.Code;
using Network;
using Server;

class TestPhase3F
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
		PhxItemDat itemDat = new PhxItemDat();
		itemDat.onDebug = delegate(object o) { };
		Assert(itemDat.Load(Path.Combine(SrvDir, @"Data\itemDat.wpdat")).Result, "Loaded PhxItemDat");

		// 1. Compound2.dat Workbench Recipes
		Console.WriteLine("[Test 1] Compound2DatLoader & Workbench Crafting");
		string c2Path = Path.Combine(SrvDir, @"Data\Compound2.dat");
		if (!File.Exists(c2Path)) c2Path = @"D:\Game\WLO\client\data\Compound2.dat";
		Assert(Compound2DatLoader.Load(c2Path), "Compound2DatLoader.Load succeeded");
		Assert(Compound2DatLoader.Count == 788, "Compound2.dat loaded 788 recipes (got " + Compound2DatLoader.Count + ")");

		Compound2Recipe r37001 = Compound2DatLoader.GetByOutput(37001);
		Assert(r37001 != null && r37001.ToolItemID == 38036 && r37001.OutputQty == 2 && r37001.Materials.Count == 1 && r37001.Materials[0].ItemID == 45002,
			"Recipe 37001 verified (tool=38036, outQty=2, mat=45002x1)");

		Compound2Recipe r37010 = Compound2DatLoader.GetByOutput(37010);
		Assert(r37010 != null && r37010.ToolItemID == 38007 && r37010.Materials.Count == 4,
			"Recipe 37010 verified (tool=38007, 4 materials)");

		Player p = CreateTestPlayer(9999999u, itemDat);
		string craftMsg;
		Assert(!Compound2DatLoader.TryCraft(p, 37001, 1, true, out craftMsg), "TryCraft rejects missing tool: " + craftMsg);
		Assert(p.Inv.AddItem(38036, 1) > 0, "Added tool 38036 to bag");
		Assert(!Compound2DatLoader.TryCraft(p, 37001, 1, true, out craftMsg), "TryCraft rejects missing materials: " + craftMsg);
		Assert(p.Inv.AddItem(45002, 1) > 0, "Added material 45002 x1 to bag");
		Assert(Compound2DatLoader.TryCraft(p, 37001, 1, true, out craftMsg), "TryCraft succeeded: " + craftMsg);
		Assert(p.Inv.ContainsItem(37001), "Crafted output 37001 present in bag");
		Assert(!p.Inv.ContainsItem(45002), "Material 45002 consumed");

		// 2. Tent & Furniture DB Persistence
		Console.WriteLine("[Test 2] Tent, Furniture & MariaDB Persistence");
		CharacterDataBase cdb = new CharacterDataBase();
		GameDataBase gdb = new GameDataBase();
		cdb.ItemDat = itemDat;
		gdb.ItemDat = itemDat;
		ConfigureDb(cdb);
		ConfigureDb(gdb);
		Assert(cdb.TestConnection(), "CharacterDataBase.TestConnection()");
		cdb.EnsureTentItemsTable();

		uint testCid = 9999999u;
		try
		{
			CleanupChar(cdb, testCid);
			GameMap map = new GameMap();
			p.CurMap = map;
			p.CurX = 500;
			p.CurY = 600;
			p.Tent.Open();
			Assert(!p.Tent.IsClosed, "Tent opened");

			Assert(p.Inv.AddItem(38007, 1) > 0, "Added workbench 38007 to bag");
			byte wbSlot = 0;
			Assert(p.Inv.ContainsItem(38007, out wbSlot), "Found workbench slot=" + wbSlot);
			TentItem placed;
			Assert(p.Tent.PlaceFurniture(p, wbSlot, 320, 440, 10, 2, 1, out placed), "Placed furniture 38007 in Tent");
			Assert(!p.Inv.ContainsItem(38007), "Furniture removed from bag on placement");
			Assert(p.Tent.MoveFurniture(placed.index, 350, 460, 12, 3, 1), "Moved furniture in Tent");
			p.Tent.SetFloorColor(39100);
			p.Tent.SetWallColor(39105);
			p.Tent.SetLocked(true);

			Assert(cdb.SaveTent(testCid, p.Tent), "SaveTent wrote chartent + chartentitems");

			Player pReload = CreateTestPlayer(testCid, itemDat);
			gdb.LoadFinalData(pReload);
			Assert(pReload.Tent.Locked && pReload.Tent.FloorColor == 39100 && pReload.Tent.WallColor == 39105,
				"LoadFinalData restored Tent lock & colors");
			List<TentItem> loadedItems = pReload.Tent.GetItemsSnapshot();
			Assert(loadedItems.Count == 1 && loadedItems[0].ItemID == 38007 && loadedItems[0].tentX == 350 && loadedItems[0].rotate == 3,
				"LoadFinalData restored placed furniture 38007 at (350,460) rot=3");

			Assert(p.Tent.PickupFurniture(p, placed.index), "PickupFurniture returned 38007 to bag");
			Assert(p.Inv.ContainsItem(38007), "38007 restored to bag");
			p.Tent.Close();
			Assert(p.Tent.IsClosed, "Tent closed");
		}
		finally
		{
			CleanupChar(cdb, testCid);
		}

		// 3. Vehicles & TrafficSetting
		Console.WriteLine("[Test 3] TrafficDatLoader, Vehicle Mount/Dismount & Quest Cond (1,4)");
		string tfPath = Path.Combine(SrvDir, @"Data\TrafficSetting.txt");
		if (!File.Exists(tfPath)) tfPath = @"D:\Game\WLO\client\data\TrafficSetting.txt";
		TrafficDatLoader.Load(tfPath);
		Assert(TrafficDatLoader.Loaded && TrafficDatLoader.Count >= 40, "TrafficDatLoader loaded vehicles: " + TrafficDatLoader.Count);
		Assert(TrafficDatLoader.ResolveVehicleId(48061) == 48044, "Capsule 48061 -> Vehicle 48044 (Duck)");
		Assert(TrafficDatLoader.ResolveVehicleId(48003) == 48003, "Vehicle 48003 (Canoe) resolved");

		Player.ResolveVehicleIdFunc = TrafficDatLoader.ResolveVehicleId;
		p.Inv.AddItem(48061, 1);
		byte capSlot = 0;
		p.Inv.ContainsItem(48061, out capSlot);
		p.Inv.AddItem(48003, 1);
		byte canoeSlot = 0;
		p.Inv.ContainsItem(48003, out canoeSlot);

		Assert(VehicleHelper.UseVehicleItem(p, capSlot, 48061), "UseVehicleItem(48061) mounted 48044");
		Assert(p.ActiveVehicleId == 48044, "ActiveVehicleId == 48044");
		Assert(VehicleHelper.UseVehicleItem(p, canoeSlot, 48003), "UseVehicleItem(48003) mounted 48003");
		Assert(p.ActiveVehicleId == 48003, "ActiveVehicleId == 48003");

		EvSub vehCond = new EvSub();
		vehCond.words = new ushort[6] { 1, 4, 48003, 5, 0, 0 };
		Assert(QuestEventEngine.EvaluateCondition(p, vehCond), "Quest cond (1,4,48003) passed while mounted");
		p.DismountVehicle(false);
		p.Inv.RemoveItem(canoeSlot, 1, false);
		p.Inv.RemoveItem(capSlot, 1, false);
		Assert(p.ActiveVehicleId == 0, "DismountVehicle cleared ActiveVehicleId");
		Assert(!QuestEventEngine.EvaluateCondition(p, vehCond), "Quest cond (1,4,48003) false after dismount & no item in bag");

		Console.WriteLine("ALL PHASE 3F TESTS PASSED");
		return 0;
	}

	static void CleanupChar(CharacterDataBase cdb, uint cid)
	{
		cdb.ExecuteNonQuery("DELETE FROM chartentitems WHERE charID = " + cid + ";");
		cdb.ExecuteNonQuery("DELETE FROM chartent WHERE charID = " + cid + ";");
		cdb.ExecuteNonQuery("DELETE FROM inventory WHERE charID = " + cid + ";");
	}

	static Player CreateTestPlayer(uint charId, PhxItemDat itemDat)
	{
		Player pl = new Player(new SocketClient(), itemDat);
		FieldInfo uf = typeof(Player).GetField("m_useracc", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		if (uf != null) uf.SetValue(pl, null);
		pl.CharID = charId;
		pl.CharName = "Test3F";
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
			if (match != null) stField.SetValue(db, Enum.Parse(stField.FieldType, match));
		}
	}
}
