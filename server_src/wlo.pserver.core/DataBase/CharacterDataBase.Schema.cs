using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using RCLibrary.Core;

namespace DataBase
{
	public sealed partial class CharacterDataBase : RCLibrary.Core.DataBase
	{		private void Setup()
		{
			CharNames.Add("tatsuya", 3322u);
			CharNames.Add("compass", 3322u);
			CharNames.Add("sharky", 3322u);
			CharNames.Add("rcharnel", 3322u);
			CharNames.Add("Petron", 3322u);
			CharNames.Add("nipple", 3322u);
			CharNames.Add("dragon", 3322u);
			CharNames.Add("maganda", 3322u);
			CharNames.Add("flurrih", 3132u);
		}

		public void VerifySetup()
		{
			Dictionary<string, string> dictionary = new Dictionary<string, string>();
			dictionary.Add("charID", "int/NN/PK");
			dictionary.Add("slot", "int/NN");
			dictionary.Add("head", "int/NN");
			dictionary.Add("body", "int/NN");
			dictionary.Add("name", "text");
			dictionary.Add("name_clean", "text");
			dictionary.Add("nickname", "text");
			dictionary.Add("location_map", "int/NN");
			dictionary.Add("location_x", "int/NN");
			dictionary.Add("location_y", "int/NN");
			dictionary.Add("haircolor", "int/NN");
			dictionary.Add("skincolor", "int/NN");
			dictionary.Add("clothingcolor", "int/NN");
			dictionary.Add("eyecolor", "int/NN");
			dictionary.Add("gold", "int/NN");
			dictionary.Add("element", "int/NN");
			dictionary.Add("rebirth", "int/NN");
			dictionary.Add("job", "int/NN");
			dictionary.Add("online", "int/NN");
			Dictionary<string, string> dictionary2 = new Dictionary<string, string>();
			dictionary2.Add("charID", "int/NN/PK");
			dictionary2.Add("Settings", "text");
			dictionary2.Add("Friends", "text");
			dictionary2.Add("Guild", "text");
			dictionary2.Add("Mail", "text");
			Dictionary<string, string> dictionary3 = new Dictionary<string, string>();
			dictionary3.Add("charID", "int/NN/PK");
			dictionary3.Add("locked", "int");
			dictionary3.Add("enlarged", "int");
			dictionary3.Add("tenttype", "int");
			dictionary3.Add("floor1Color", "int");
			dictionary3.Add("floor1wallpaper", "int");
			dictionary3.Add("floor2Color", "int");
			dictionary3.Add("floor2wallpaperr", "int");
			Dictionary<string, string> dictionary4 = new Dictionary<string, string>();
			dictionary4.Add("pri_key", "int/NN/AI/PK");
			dictionary4.Add("charID", "int/NN");
			dictionary4.Add("quest_started", "int");
			dictionary4.Add("quest_pos", "int");
			Dictionary<string, string> dictionary5 = new Dictionary<string, string>();
			dictionary5.Add("pri_key", "int/NN/AI/PK");
			dictionary5.Add("charID", "int/NN");
			dictionary5.Add("maploc", "int");
			dictionary5.Add("clickID", "int");
			Dictionary<string, string> dictionary6 = new Dictionary<string, string>();
			dictionary6.Add("pri_key", "int/NN/AI/PK");
			dictionary6.Add("invIdx", "int/NN");
			dictionary6.Add("charID", "int");
			dictionary6.Add("storID", "int");
			dictionary6.Add("itemID", "int");
			dictionary6.Add("dmg", "int");
			dictionary6.Add("qty", "int");
			dictionary6.Add("pos", "int");
			dictionary6.Add("socketID", "int");
			dictionary6.Add("bombID", "int");
			dictionary6.Add("sewID", "int");
			dictionary6.Add("forge", "int");
			dictionary6.Add("charge", "int");
			Dictionary<string, string> dictionary7 = new Dictionary<string, string>();
			dictionary7.Add("pri_key", "int/NN/AI/PK");
			dictionary7.Add("statIdx", "int/NN");
			dictionary7.Add("charID", "int");
			dictionary7.Add("statID", "int");
			dictionary7.Add("StatusUp", "bigint");
			dictionary7.Add("potential", "int");
			DebugSystem.Write("Checking for characters table");
			while (true)
			{
				IL_0429:
				if (GetDataTable("SELECT * FROM characters") == null)
				{
					DebugSystem.Write("Setuping up characters table");
					string text = "";
					string text2 = "create table characters (";
					foreach (KeyValuePair<string, string> item in dictionary)
					{
						string text3 = "";
						string[] array = item.Value.Split('/');
						switch (ServType)
						{
						case DataBaseTypes.MySQl:
						{
							string[] array2 = array;
							for (int i = 0; i < array2.Length; i++)
							{
								switch (array2[i])
								{
								case "text":
									text3 += "text ";
									break;
								case "int":
									text3 += "int(11) ";
									break;
								case "NN":
									text3 += "NOT NULL ";
									break;
								case "AI":
									text3 += "AUTO_INCREMENT ";
									break;
								case "PK":
									text = "PRIMARY KEY (" + item.Key + ")";
									break;
								}
							}
							break;
						}
						case DataBaseTypes.Sqlite:
						{
							if (array.Count((string c) => c == "pk") > 0 && array.Count((string c) => c == "NN") > 0)
							{
								array = array.Where((string c) => c != "NN").ToArray();
							}
							string[] array2 = array;
							for (int i = 0; i < array2.Length; i++)
							{
								switch (array2[i])
								{
								case "text":
									text3 += "TEXT ";
									break;
								case "int":
									text3 += "INTEGER ";
									break;
								case "PK":
									text3 += "PRIMARY KEY ";
									break;
								}
							}
							break;
						}
						}
						text2 += string.Format("{0} {1},", item.Key, text3);
					}
					if (text != "")
					{
						text2 += string.Format("{0},", text);
					}
					text2 = text2.Substring(0, text2.Length - 1);
					if (ServType == DataBaseTypes.MySQl)
					{
						text2 += ") ENGINE=InnoDB DEFAULT CHARSET=utf8;";
					}
					else if (ServType == DataBaseTypes.Sqlite)
					{
						text2 += ");";
					}
					ExecuteNonQuery(text2);
				}
				DebugSystem.Write("Found characters table");
				DebugSystem.Write("Verifying characters columns");
				foreach (string key in dictionary.Keys)
				{
					if (GetDataTable("select " + key + " from characters") == null)
					{
						DebugSystem.Write("WARNING: missing column '" + key + "' in characters table");
					}
				}
				break;
			}
			DebugSystem.Write("Checking for charactersextdata table");
			while (true)
			{
				IL_081d:
				if (GetDataTable("SELECT * FROM charactersextdata") == null)
				{
					DebugSystem.Write("Setuping up charactersextdata table");
					string text = "";
					string text2 = "create table charactersextdata (";
					foreach (KeyValuePair<string, string> item2 in dictionary2)
					{
						string text3 = "";
						string[] array = item2.Value.Split('/');
						switch (ServType)
						{
						case DataBaseTypes.MySQl:
						{
							string[] array2 = array;
							for (int i = 0; i < array2.Length; i++)
							{
								switch (array2[i])
								{
								case "text":
									text3 += "text ";
									break;
								case "int":
									text3 += "int(11) ";
									break;
								case "NN":
									text3 += "NOT NULL ";
									break;
								case "PK":
									text = "PRIMARY KEY (" + item2.Key + ")";
									break;
								}
							}
							break;
						}
						case DataBaseTypes.Sqlite:
						{
							if (array.Count((string c) => c == "pk") > 0 && array.Count((string c) => c == "NN") > 0)
							{
								array = array.Where((string c) => c != "NN").ToArray();
							}
							string[] array2 = array;
							for (int i = 0; i < array2.Length; i++)
							{
								switch (array2[i])
								{
								case "text":
									text3 += "TEXT ";
									break;
								case "int":
									text3 += "INTEGER ";
									break;
								case "PK":
									text3 += "PRIMARY KEY ";
									break;
								}
							}
							break;
						}
						}
						text2 += string.Format("{0} {1},", item2.Key, text3);
					}
					if (text != "")
					{
						text2 += string.Format("{0},", text);
					}
					text2 = text2.Substring(0, text2.Length - 1);
					if (ServType == DataBaseTypes.MySQl)
					{
						text2 += ") ENGINE=InnoDB DEFAULT CHARSET=utf8;";
					}
					else if (ServType == DataBaseTypes.Sqlite)
					{
						text2 += ");";
					}
					ExecuteNonQuery(text2);
				}
				DebugSystem.Write("Found charactersextdata table");
				DebugSystem.Write("Verifying charactersextdata columns");
				foreach (string key2 in dictionary2.Keys)
				{
					if (GetDataTable("select " + key2 + " from charactersextdata") == null)
					{
						DebugSystem.Write("WARNING: missing column '" + key2 + "' in charactersextdata table");
					}
				}
				break;
			}
			DebugSystem.Write("Checking for chartent table");
			while (true)
			{
				IL_0bf3:
				if (GetDataTable("SELECT * FROM chartent") == null)
				{
					DebugSystem.Write("Setuping up chartent table");
					string text = "";
					string text2 = "create table chartent (";
					foreach (KeyValuePair<string, string> item3 in dictionary3)
					{
						string text3 = "";
						string[] array = item3.Value.Split('/');
						switch (ServType)
						{
						case DataBaseTypes.MySQl:
						{
							string[] array2 = array;
							for (int i = 0; i < array2.Length; i++)
							{
								switch (array2[i])
								{
								case "text":
									text3 += "text ";
									break;
								case "int":
									text3 += "int(11) ";
									break;
								case "NN":
									text3 += "NOT NULL ";
									break;
								case "PK":
									text = "PRIMARY KEY (" + item3.Key + ")";
									break;
								}
							}
							break;
						}
						case DataBaseTypes.Sqlite:
						{
							if (array.Count((string c) => c == "pk") > 0 && array.Count((string c) => c == "NN") > 0)
							{
								array = array.Where((string c) => c != "NN").ToArray();
							}
							string[] array2 = array;
							for (int i = 0; i < array2.Length; i++)
							{
								switch (array2[i])
								{
								case "text":
									text3 += "TEXT ";
									break;
								case "int":
									text3 += "INTEGER ";
									break;
								case "PK":
									text3 += "PRIMARY KEY ";
									break;
								}
							}
							break;
						}
						}
						text2 += string.Format("{0} {1},", item3.Key, text3);
					}
					if (text != "")
					{
						text2 += string.Format("{0},", text);
					}
					text2 = text2.Substring(0, text2.Length - 1);
					if (ServType == DataBaseTypes.MySQl)
					{
						text2 += ") ENGINE=InnoDB DEFAULT CHARSET=utf8;";
					}
					else if (ServType == DataBaseTypes.Sqlite)
					{
						text2 += ");";
					}
					ExecuteNonQuery(text2);
				}
				foreach (string key3 in dictionary3.Keys)
				{
					if (GetDataTable("select " + key3 + " from chartent") == null)
					{
						DebugSystem.Write("WARNING: missing column '" + key3 + "' in chartent table");
					}
				}
				break;
			}
			DebugSystem.Write("Checking for charquest table");
			while (true)
			{
				IL_0fb3:
				if (GetDataTable("SELECT * FROM charquest") == null)
				{
					DebugSystem.Write("Setuping up charquest table");
					string text = "";
					string text2 = "create table charquest (";
					foreach (KeyValuePair<string, string> item4 in dictionary4)
					{
						string text3 = "";
						string[] array = item4.Value.Split('/');
						switch (ServType)
						{
						case DataBaseTypes.MySQl:
						{
							string[] array2 = array;
							for (int i = 0; i < array2.Length; i++)
							{
								switch (array2[i])
								{
								case "text":
									text3 += "text ";
									break;
								case "int":
									text3 += "int(11) ";
									break;
								case "NN":
									text3 += "NOT NULL ";
									break;
								case "AI":
									text3 += "AUTO_INCREMENT ";
									break;
								case "PK":
									text = "PRIMARY KEY (" + item4.Key + ")";
									break;
								}
							}
							break;
						}
						case DataBaseTypes.Sqlite:
						{
							if (array.Count((string c) => c == "pk") > 0 && array.Count((string c) => c == "NN") > 0)
							{
								array = array.Where((string c) => c != "NN").ToArray();
							}
							string[] array2 = array;
							for (int i = 0; i < array2.Length; i++)
							{
								switch (array2[i])
								{
								case "text":
									text3 += "TEXT ";
									break;
								case "int":
									text3 += "INTEGER ";
									break;
								case "PK":
									text3 += "PRIMARY KEY ";
									break;
								}
							}
							break;
						}
						}
						text2 += string.Format("{0} {1},", item4.Key, text3);
					}
					if (text != "")
					{
						text2 += string.Format("{0},", text);
					}
					text2 = text2.Substring(0, text2.Length - 1);
					if (ServType == DataBaseTypes.MySQl)
					{
						text2 += ") ENGINE=InnoDB DEFAULT CHARSET=utf8;";
					}
					else if (ServType == DataBaseTypes.Sqlite)
					{
						text2 += ");";
					}
					ExecuteNonQuery(text2);
				}
				foreach (string key4 in dictionary4.Keys)
				{
					if (GetDataTable("select " + key4 + " from charquest") == null)
					{
						DebugSystem.Write("WARNING: missing column '" + key4 + "' in charquest table");
					}
				}
				break;
			}
			DebugSystem.Write("Checking for charunlocks table");
			while (true)
			{
				IL_1373:
				if (GetDataTable("SELECT * FROM charunlocks") == null)
				{
					DebugSystem.Write("Setuping up charunlocks table");
					string text = "";
					string text2 = "create table charunlocks (";
					foreach (KeyValuePair<string, string> item5 in dictionary5)
					{
						string text3 = "";
						string[] array = item5.Value.Split('/');
						switch (ServType)
						{
						case DataBaseTypes.MySQl:
						{
							string[] array2 = array;
							for (int i = 0; i < array2.Length; i++)
							{
								switch (array2[i])
								{
								case "text":
									text3 += "text ";
									break;
								case "int":
									text3 += "int(11) ";
									break;
								case "NN":
									text3 += "NOT NULL ";
									break;
								case "AI":
									text3 += "AUTO_INCREMENT ";
									break;
								case "PK":
									text = "PRIMARY KEY (" + item5.Key + ")";
									break;
								}
							}
							break;
						}
						case DataBaseTypes.Sqlite:
						{
							if (array.Count((string c) => c == "pk") > 0 && array.Count((string c) => c == "NN") > 0)
							{
								array = array.Where((string c) => c != "NN").ToArray();
							}
							string[] array2 = array;
							for (int i = 0; i < array2.Length; i++)
							{
								switch (array2[i])
								{
								case "text":
									text3 += "TEXT ";
									break;
								case "int":
									text3 += "INTEGER ";
									break;
								case "PK":
									text3 += "PRIMARY KEY ";
									break;
								}
							}
							break;
						}
						}
						text2 += string.Format("{0} {1},", item5.Key, text3);
					}
					if (text != "")
					{
						text2 += string.Format("{0},", text);
					}
					text2 = text2.Substring(0, text2.Length - 1);
					if (ServType == DataBaseTypes.MySQl)
					{
						text2 += ") ENGINE=InnoDB DEFAULT CHARSET=utf8;";
					}
					else if (ServType == DataBaseTypes.Sqlite)
					{
						text2 += ");";
					}
					ExecuteNonQuery(text2);
				}
				foreach (string key5 in dictionary5.Keys)
				{
					if (GetDataTable("select " + key5 + " from charunlocks") == null)
					{
						DebugSystem.Write("WARNING: missing column '" + key5 + "' in charunlocks table");
					}
				}
				break;
			}
			DebugSystem.Write("Checking for inventory table");
			while (true)
			{
				IL_1735:
				if (GetDataTable("SELECT * FROM inventory") == null)
				{
					DebugSystem.Write("Setuping up inventory table");
					string text = "";
					string text2 = "create table inventory (";
					foreach (KeyValuePair<string, string> item6 in dictionary6)
					{
						string text3 = "";
						string[] array = item6.Value.Split('/');
						switch (ServType)
						{
						case DataBaseTypes.MySQl:
						{
							string[] array2 = array;
							for (int i = 0; i < array2.Length; i++)
							{
								switch (array2[i])
								{
								case "text":
									text3 += "text ";
									break;
								case "int":
									text3 += "int(11) ";
									break;
								case "NN":
									text3 += "NOT NULL ";
									break;
								case "AI":
									text3 += "AUTO_INCREMENT ";
									break;
								case "PK":
									text = "PRIMARY KEY (" + item6.Key + ")";
									break;
								}
							}
							break;
						}
						case DataBaseTypes.Sqlite:
						{
							if (array.Count((string c) => c == "pk") > 0 && array.Count((string c) => c == "NN") > 0)
							{
								array = array.Where((string c) => c != "NN").ToArray();
							}
							string[] array2 = array;
							for (int i = 0; i < array2.Length; i++)
							{
								switch (array2[i])
								{
								case "text":
									text3 += "TEXT ";
									break;
								case "int":
									text3 += "INTEGER ";
									break;
								case "PK":
									text3 += "PRIMARY KEY ";
									break;
								}
							}
							break;
						}
						}
						text2 += string.Format("{0} {1},", item6.Key, text3);
					}
					if (text != "")
					{
						text2 += string.Format("{0},", text);
					}
					text2 = text2.Substring(0, text2.Length - 1);
					if (ServType == DataBaseTypes.MySQl)
					{
						text2 += ") ENGINE=InnoDB DEFAULT CHARSET=utf8;";
					}
					else if (ServType == DataBaseTypes.Sqlite)
					{
						text2 += ");";
					}
					ExecuteNonQuery(text2);
				}
				EnsureInventoryChargeColumn();
				foreach (string key6 in dictionary6.Keys)
				{
					if (GetDataTable("select " + key6 + " from inventory") == null)
					{
						DebugSystem.Write("WARNING: missing column '" + key6 + "' in inventory table");
					}
				}
				break;
			}
			DebugSystem.Write("Checking for stats table");
			while (true)
			{
				if (GetDataTable("SELECT * FROM stats") == null)
				{
					DebugSystem.Write("Setuping up stats table");
					string text = "";
					string text2 = "create table stats (";
					foreach (KeyValuePair<string, string> item7 in dictionary7)
					{
						string text3 = "";
						string[] array = item7.Value.Split('/');
						switch (ServType)
						{
						case DataBaseTypes.MySQl:
						{
							string[] array2 = array;
							for (int i = 0; i < array2.Length; i++)
							{
								switch (array2[i])
								{
								case "text":
									text3 += "text ";
									break;
								case "int":
									text3 += "int(11) ";
									break;
								case "bigint":
									text3 += "BIGINT NOT NULL DEFAULT 0 ";
									break;
								case "NN":
									text3 += "NOT NULL ";
									break;
								case "AI":
									text3 += "AUTO_INCREMENT ";
									break;
								case "PK":
									text = "PRIMARY KEY (" + item7.Key + ")";
									break;
								}
							}
							break;
						}
						case DataBaseTypes.Sqlite:
						{
							if (array.Count((string c) => c == "pk") > 0 && array.Count((string c) => c == "NN") > 0)
							{
								array = array.Where((string c) => c != "NN").ToArray();
							}
							string[] array2 = array;
							for (int i = 0; i < array2.Length; i++)
							{
								switch (array2[i])
								{
								case "text":
									text3 += "TEXT ";
									break;
								case "int":
								case "bigint":
									text3 += "INTEGER ";
									break;
								case "PK":
									text3 += "PRIMARY KEY ";
									break;
								}
							}
							break;
						}
						}
						text2 += string.Format("{0} {1},", item7.Key, text3);
					}
					if (text != "")
					{
						text2 += string.Format("{0},", text);
					}
					text2 = text2.Substring(0, text2.Length - 1);
					if (ServType == DataBaseTypes.MySQl)
					{
						text2 += ") ENGINE=InnoDB DEFAULT CHARSET=utf8;";
					}
					else if (ServType == DataBaseTypes.Sqlite)
					{
						text2 += ");";
					}
					ExecuteNonQuery(text2);
				}
				DebugSystem.Write("Found stats table");
				DebugSystem.Write("Verifying stats columns");
				foreach (string key7 in dictionary7.Keys)
				{
					if (GetDataTable("select " + key7 + " from stats") == null)
					{
						DebugSystem.Write("WARNING: missing column '" + key7 + "' in stats table");
					}
				}
				EnsureRecordPointColumns();
				EnsureBankGoldColumn();
				EnsureSkillsTable();
				EnsurePetsTable();
				EnsureTentItemsTable();
				EnsureTentStorageTable();
				EnsureTimedBuffColumns();
				EnsureInventoryChargeColumn();
				EnsureStatsStatusUpBigInt();
				EnsureCharStateTable();
				return;
			}
		}

		public void EnsureTentItemsTable()
		{
			bool isMy = (ServType == DataBaseTypes.MySQl);
			try
			{
				SchemaMigrator.RunStep(this, isMy, "001_chartentitems_table");
				if (isMy)
				{
					DataTable cols = GetDataTable("SHOW COLUMNS FROM chartentitems LIKE 'parentSlot'");
					if (cols == null || cols.Rows.Count == 0)
					{
						SchemaMigrator.RunStep(this, true, "002_chartentitems_parentSlot");
					}
					DataTable dmgCols = GetDataTable("SHOW COLUMNS FROM chartentitems LIKE 'damage'");
					if (dmgCols == null || dmgCols.Rows.Count == 0)
					{
						ExecuteNonQuery("ALTER TABLE chartentitems ADD COLUMN damage SMALLINT UNSIGNED NOT NULL DEFAULT 0;");
					}
					SchemaMigrator.RunStep(this, true, "017_chartentitems_slot_smallint");
				}
				else
				{
					SchemaMigrator.RunStep(this, false, "002_chartentitems_parentSlot");
					DataTable existing = GetDataTable("SELECT * FROM chartentitems LIMIT 1");
					if (existing != null && !existing.Columns.Contains("damage"))
					{
						ExecuteNonQuery("ALTER TABLE chartentitems ADD COLUMN damage INTEGER NOT NULL DEFAULT 0;");
					}
				}
			}
			catch
			{
			}
		}


		public void EnsureTentStorageTable()
		{
			bool isMy = (ServType == DataBaseTypes.MySQl);
			try
			{
				if (isMy)
				{
					ExecuteNonQuery(
						"CREATE TABLE IF NOT EXISTS chartentstorage ("
						+ "charID INT UNSIGNED NOT NULL, "
						+ "furnSlot TINYINT UNSIGNED NOT NULL, "
						+ "cabSlot TINYINT UNSIGNED NOT NULL, "
						+ "itemID SMALLINT UNSIGNED NOT NULL, "
						+ "qty TINYINT UNSIGNED NOT NULL DEFAULT 1, "
						+ "damage TINYINT UNSIGNED NOT NULL DEFAULT 0, "
						+ "forge TINYINT UNSIGNED NOT NULL DEFAULT 0, "
						+ "socketID SMALLINT UNSIGNED NOT NULL DEFAULT 0, "
						+ "bombID TINYINT UNSIGNED NOT NULL DEFAULT 0, "
						+ "sewID SMALLINT UNSIGNED NOT NULL DEFAULT 0, "
						+ "charge INT NOT NULL DEFAULT 0, "
						+ "PRIMARY KEY (charID, furnSlot, cabSlot)"
						+ ") ENGINE=InnoDB DEFAULT CHARSET=utf8;");
				}
				else
				{
					ExecuteNonQuery(
						"CREATE TABLE IF NOT EXISTS chartentstorage ("
						+ "charID INTEGER NOT NULL, "
						+ "furnSlot INTEGER NOT NULL, "
						+ "cabSlot INTEGER NOT NULL, "
						+ "itemID INTEGER NOT NULL, "
						+ "qty INTEGER NOT NULL DEFAULT 1, "
						+ "damage INTEGER NOT NULL DEFAULT 0, "
						+ "forge INTEGER NOT NULL DEFAULT 0, "
						+ "socketID INTEGER NOT NULL DEFAULT 0, "
						+ "bombID INTEGER NOT NULL DEFAULT 0, "
						+ "sewID INTEGER NOT NULL DEFAULT 0, "
						+ "charge INTEGER NOT NULL DEFAULT 0, "
						+ "PRIMARY KEY (charID, furnSlot, cabSlot)"
						+ ");");
				}
				DataTable existing = GetDataTable("SELECT * FROM chartentstorage LIMIT 1");
				if (existing != null && !existing.Columns.Contains("charge"))
				{
					SchemaMigrator.RunStep(this, isMy, "020_chartentstorage_charge");
				}
			}
			catch
			{
			}
		}

		public void EnsureCharStateTable()
		{
			bool isMy = (ServType == DataBaseTypes.MySQl);
			try
			{
				SchemaMigrator.RunStep(this, isMy, "021_charstate_table");
			}
			catch
			{
			}
		}

		public void EnsurePetsTable()
		{
			bool isMy = (ServType == DataBaseTypes.MySQl);
			DataTable existing = GetDataTable("SELECT * FROM charpets LIMIT 1");
			if (existing != null)
			{
				if (!existing.Columns.Contains("equips"))
				{
					SchemaMigrator.RunStep(this, isMy, "004_charpets_equips");
				}
				if (!existing.Columns.Contains("potential"))
				{
					SchemaMigrator.RunStep(this, isMy, "006_charpets_potential");
				}
				if (!existing.Columns.Contains("skillPoints"))
				{
					SchemaMigrator.RunStep(this, isMy, "007_charpets_skillpoints");
				}
				if (!existing.Columns.Contains("reborn"))
				{
					SchemaMigrator.RunStep(this, isMy, "008_charpets_reborn");
				}
				if (!existing.Columns.Contains("job"))
				{
					SchemaMigrator.RunStep(this, isMy, "009_charpets_job");
				}
				if (!existing.Columns.Contains("skills"))
				{
					SchemaMigrator.RunStep(this, isMy, "010_charpets_skills");
				}
				if (!existing.Columns.Contains("snackCount"))
				{
					SchemaMigrator.RunStep(this, isMy, "022_charpets_snack_count");
				}
				if (isMy)
				{
					SchemaMigrator.RunStep(this, true, "018_charpets_equips_varchar512");
				}
				return;
			}
			DebugSystem.Write("Setuping up charpets table");
			SchemaMigrator.RunStep(this, isMy, "003_charpets_table");
		}

		public void EnsureSkillsTable()
		{
			if (GetDataTable("SELECT * FROM charskills LIMIT 1") != null)
			{
				return;
			}
			DebugSystem.Write("Setuping up charskills table");
			SchemaMigrator.RunStep(this, ServType == DataBaseTypes.MySQl, "005_charskills_table");
		}

		public void EnsureRecordPointColumns()
		{
			bool isMy = (ServType == DataBaseTypes.MySQl);
			DataTable existing = GetDataTable("SELECT * FROM characters LIMIT 1");
			if (existing == null)
			{
				return;
			}
			if (!existing.Columns.Contains("record_map"))
			{
				SchemaMigrator.RunStep(this, isMy, "011_characters_record_map");
			}
			if (!existing.Columns.Contains("record_x"))
			{
				SchemaMigrator.RunStep(this, isMy, "012_characters_record_x");
			}
			if (!existing.Columns.Contains("record_y"))
			{
				SchemaMigrator.RunStep(this, isMy, "013_characters_record_y");
			}
		}

		public void EnsureBankGoldColumn()
		{
			bool isMy = (ServType == DataBaseTypes.MySQl);
			DataTable existing = GetDataTable("SELECT * FROM characters LIMIT 1");
			if (existing == null)
			{
				return;
			}
			if (!existing.Columns.Contains("bankGold"))
			{
				SchemaMigrator.RunStep(this, isMy, "014_characters_bank_gold");
			}
		}

		public void EnsureStatsStatusUpBigInt()
		{
			bool isMy = (ServType == DataBaseTypes.MySQl);
			if (isMy)
			{
				SchemaMigrator.RunStep(this, true, "016_stats_statusup_bigint");
			}
		}

		public void EnsureInventoryChargeColumn()
		{
			bool isMy = (ServType == DataBaseTypes.MySQl);
			DataTable existing = GetDataTable("SELECT * FROM inventory LIMIT 1");
			if (existing == null)
			{
				return;
			}
			if (!existing.Columns.Contains("charge"))
			{
				SchemaMigrator.RunStep(this, isMy, "015_inventory_charge");
			}
		}

		public void EnsureTimedBuffColumns()
		{
			bool isMy = (ServType == DataBaseTypes.MySQl);
			DataTable existing = GetDataTable("SELECT * FROM characters LIMIT 1");
			if (existing == null)
			{
				return;
			}
			if (!existing.Columns.Contains("exp_boost_mult"))
			{
				try
				{
					ExecuteNonQuery(isMy
						? "ALTER TABLE characters ADD COLUMN exp_boost_mult DOUBLE NOT NULL DEFAULT 0;"
						: "ALTER TABLE characters ADD COLUMN exp_boost_mult REAL NOT NULL DEFAULT 0;");
				}
				catch
				{
				}
			}
			if (!existing.Columns.Contains("exp_boost_rem_sec"))
			{
				try
				{
					ExecuteNonQuery(isMy
						? "ALTER TABLE characters ADD COLUMN exp_boost_rem_sec INT NOT NULL DEFAULT 0;"
						: "ALTER TABLE characters ADD COLUMN exp_boost_rem_sec INTEGER NOT NULL DEFAULT 0;");
				}
				catch
				{
				}
			}
			if (!existing.Columns.Contains("peace_ramen_rem_sec"))
			{
				try
				{
					ExecuteNonQuery(isMy
						? "ALTER TABLE characters ADD COLUMN peace_ramen_rem_sec INT NOT NULL DEFAULT 0;"
						: "ALTER TABLE characters ADD COLUMN peace_ramen_rem_sec INTEGER NOT NULL DEFAULT 0;");
				}
				catch
				{
				}
			}
			if (!existing.Columns.Contains("remote_rem_sec"))
			{
				try
				{
					ExecuteNonQuery(isMy
						? "ALTER TABLE characters ADD COLUMN remote_rem_sec INT NOT NULL DEFAULT 3600;"
						: "ALTER TABLE characters ADD COLUMN remote_rem_sec INTEGER NOT NULL DEFAULT 3600;");
				}
				catch
				{
				}
			}
			if (!existing.Columns.Contains("remote_cloak_rem_sec"))
			{
				try
				{
					ExecuteNonQuery(isMy
						? "ALTER TABLE characters ADD COLUMN remote_cloak_rem_sec INT NOT NULL DEFAULT 0;"
						: "ALTER TABLE characters ADD COLUMN remote_cloak_rem_sec INTEGER NOT NULL DEFAULT 0;");
				}
				catch
				{
				}
			}
		}
	}
}