using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Reflection;
using DataFiles;
using Game;
using Game.Bots;
using Game.Code;
using MySql.Data.MySqlClient;
using Network;
using RCLibrary.Core;
using RCLibrary.Core.Networking;

namespace DataBase
{
	public sealed class CharacterDataBase : RCLibrary.Core.DataBase
	{
		private const string DBServer = "CharacterDataBase";

		private ConcurrentDictionary<int, Character> Characters_Online;

		private List<CharacterDataRequest> CacheCharacters;

		private readonly object _nameLock = new object();

		private List<string> client_requested_names = new List<string>();

		private ConcurrentDictionary<int, Character> Cache = new ConcurrentDictionary<int, Character>();

		private Dictionary<string, uint> CharNames = new Dictionary<string, uint>();

		public PhxItemDat ItemDat { private get; set; }

		public CharacterDataBase()
		{
			Characters_Online = new ConcurrentDictionary<int, Character>();
			CacheCharacters = new List<CharacterDataRequest>();
			DebugSystem.Write("[Init] - Configuring restricted Names");
			Setup();
		}

		private void Setup()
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
			Dictionary<string, string> dictionary7 = new Dictionary<string, string>();
			dictionary7.Add("pri_key", "int/NN/AI/PK");
			dictionary7.Add("statIdx", "int/NN");
			dictionary7.Add("charID", "int");
			dictionary7.Add("statID", "int");
			dictionary7.Add("StatusUp", "int");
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
								case "NN":
									text3 += "NOT NULL ";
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
				EnsureSkillsTable();
				EnsurePetsTable();
				EnsureTentItemsTable();
				return;
			}
		}

		public void EnsureTentItemsTable()
		{
			try
			{
				ExecuteNonQuery("CREATE TABLE IF NOT EXISTS chartentitems (id INT NOT NULL AUTO_INCREMENT PRIMARY KEY, charID INT NOT NULL, slotIdx TINYINT NOT NULL, itemID SMALLINT UNSIGNED NOT NULL, x SMALLINT UNSIGNED NOT NULL, y SMALLINT UNSIGNED NOT NULL, z SMALLINT UNSIGNED NOT NULL, rotate TINYINT NOT NULL, floor TINYINT NOT NULL, parentSlot TINYINT UNSIGNED NOT NULL DEFAULT 0, INDEX idx_chartentitems_char (charID)) ENGINE=InnoDB DEFAULT CHARSET=utf8;");
				DataTable cols = GetDataTable("SHOW COLUMNS FROM chartentitems LIKE 'parentSlot'");
				if (cols == null || cols.Rows.Count == 0)
				{
					ExecuteNonQuery("ALTER TABLE chartentitems ADD COLUMN parentSlot TINYINT UNSIGNED NOT NULL DEFAULT 0;");
				}
			}
			catch
			{
			}
		}

		public void EnsurePetsTable()
		{
			DataTable existing = GetDataTable("SELECT * FROM charpets LIMIT 1");
			if (existing != null)
			{
				if (!existing.Columns.Contains("equips"))
				{
					try
					{
						ExecuteNonQuery("ALTER TABLE charpets ADD COLUMN equips VARCHAR(128) NOT NULL DEFAULT '';");
					}
					catch
					{
					}
				}
				return;
			}
			DebugSystem.Write("Setuping up charpets table");
			if (ServType == DataBaseTypes.MySQl)
			{
				ExecuteNonQuery("CREATE TABLE charpets (charID INT NOT NULL, slot TINYINT UNSIGNED NOT NULL, npcID INT UNSIGNED NOT NULL, name VARCHAR(32) NOT NULL DEFAULT '', level TINYINT UNSIGNED NOT NULL DEFAULT 1, totalExp BIGINT NOT NULL DEFAULT 0, curHP INT NOT NULL DEFAULT 100, curSP INT NOT NULL DEFAULT 50, str SMALLINT UNSIGNED NOT NULL DEFAULT 1, con SMALLINT UNSIGNED NOT NULL DEFAULT 1, intel SMALLINT UNSIGNED NOT NULL DEFAULT 1, wis SMALLINT UNSIGNED NOT NULL DEFAULT 1, agi SMALLINT UNSIGNED NOT NULL DEFAULT 1, element TINYINT UNSIGNED NOT NULL DEFAULT 0, amity TINYINT UNSIGNED NOT NULL DEFAULT 60, isActive TINYINT UNSIGNED NOT NULL DEFAULT 0, equips VARCHAR(128) NOT NULL DEFAULT '', PRIMARY KEY (charID, slot)) ENGINE=InnoDB DEFAULT CHARSET=utf8;");
			}
			else if (ServType == DataBaseTypes.Sqlite)
			{
				ExecuteNonQuery("CREATE TABLE charpets (charID INTEGER NOT NULL, slot INTEGER NOT NULL, npcID INTEGER NOT NULL, name TEXT NOT NULL DEFAULT '', level INTEGER NOT NULL DEFAULT 1, totalExp INTEGER NOT NULL DEFAULT 0, curHP INTEGER NOT NULL DEFAULT 100, curSP INTEGER NOT NULL DEFAULT 50, str INTEGER NOT NULL DEFAULT 1, con INTEGER NOT NULL DEFAULT 1, intel INTEGER NOT NULL DEFAULT 1, wis INTEGER NOT NULL DEFAULT 1, agi INTEGER NOT NULL DEFAULT 1, element INTEGER NOT NULL DEFAULT 0, amity INTEGER NOT NULL DEFAULT 60, isActive INTEGER NOT NULL DEFAULT 0, equips TEXT NOT NULL DEFAULT '', PRIMARY KEY (charID, slot));");
			}
		}

		public void EnsureSkillsTable()
		{
			if (GetDataTable("SELECT * FROM charskills LIMIT 1") != null)
			{
				return;
			}
			DebugSystem.Write("Setuping up charskills table");
			if (ServType == DataBaseTypes.MySQl)
			{
				ExecuteNonQuery("CREATE TABLE charskills (charID INT NOT NULL, skillID SMALLINT UNSIGNED NOT NULL, level TINYINT UNSIGNED NOT NULL DEFAULT 1, exp INT UNSIGNED NOT NULL DEFAULT 0, PRIMARY KEY (charID, skillID)) ENGINE=InnoDB DEFAULT CHARSET=utf8;");
			}
			else if (ServType == DataBaseTypes.Sqlite)
			{
				ExecuteNonQuery("CREATE TABLE charskills (charID INTEGER NOT NULL, skillID INTEGER NOT NULL, level INTEGER NOT NULL DEFAULT 1, exp INTEGER NOT NULL DEFAULT 0, PRIMARY KEY (charID, skillID));");
			}
		}

		public bool LockName(uint dbacc, string name)
		{
			if (string.IsNullOrEmpty(name))
			{
				return false;
			}
			string lower = name.ToLower();
			DataTable dataTable = null;
			try
			{
				dataTable = GetDataTable("SELECT charID FROM characters where name_clean = @myname", new DbParam("@myname", lower));
			}
			catch (MySqlException ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "LockName", "d:\\Wonderland-Private-Server-Develop\\wlo.pserver.core\\DataBase\\CharacterDataBase.cs", 737));
				throw;
			}
			if (dataTable == null || dataTable.Rows.Count > 0)
			{
				return false;
			}
			lock (_nameLock)
			{
				if (client_requested_names.Contains(lower))
				{
					return false;
				}
				if (CharNames.ContainsKey(lower) && CharNames[lower] != dbacc)
				{
					return false;
				}
				client_requested_names.Add(lower);
				return true;
			}
		}

		public void unLockName(string name)
		{
			if (string.IsNullOrEmpty(name)) return;
			lock (_nameLock)
			{
				client_requested_names.Remove(name.ToLower());
			}
		}

		public void DeleteCharacter(uint ID)
		{
			if (ID == 0) return;
			DbParam cidParam = new DbParam("@cid", ID);
			string[] tables = new string[] { "characters", "stats", "inventory", "charactersextdata", "chartent", "charquest", "charunlocks", "charskills", "charpets" };
			foreach (string tbl in tables)
			{
				try
				{
					ExecuteNonQuery("DELETE FROM " + tbl + " WHERE charID = @cid;", cidParam);
				}
				catch (MySqlException ex)
				{
					DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "DeleteCharacter", "CharacterDataBase.cs", 823));
					if (tbl == "characters" || tbl == "stats" || tbl == "inventory")
					{
						throw;
					}
				}
			}
			if (Cache.ContainsKey((int)ID))
			{
				Character value;
				Cache.TryRemove((int)ID, out value);
			}
		}

		public Character GetCharacterData(uint charID)
		{
			if (charID == 0) return null;
			Character character = new Character();
			DataTable dataTable = null;
			try
			{
				dataTable = GetDataTable("SELECT * FROM characters where charID = @cid", new DbParam("@cid", charID));
			}
			catch (MySqlException ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "GetCharacterData", "d:\\Wonderland-Private-Server-Develop\\wlo.pserver.core\\DataBase\\CharacterDataBase.cs", 853));
				throw;
			}
			if (dataTable != null && dataTable.Rows.Count > 0)
			{
				DataRow row0 = dataTable.Rows[0];
				byte slotVal = 0; byte.TryParse(row0["slot"].ToString(), out slotVal); character.Slot = slotVal;
				uint cidVal = charID; uint.TryParse(row0["charID"].ToString(), out cidVal); character.CharID = cidVal;
				byte headVal = 0; byte.TryParse(row0["head"].ToString(), out headVal); character.Head = headVal;
				uint bodyVal = 0; uint.TryParse(row0["body"].ToString(), out bodyVal); character.Body = (BodyStyle)bodyVal;
				character.CharName = row0["name"].ToString();
				character.NickName = row0["nickname"].ToString();
				ushort mapVal = 10001; ushort.TryParse(row0["location_map"].ToString(), out mapVal); character.LoginMap = mapVal;
				ushort xVal = 0; ushort.TryParse(row0["location_x"].ToString(), out xVal); character.CurX = xVal;
				ushort yVal = 0; ushort.TryParse(row0["location_y"].ToString(), out yVal); character.CurY = yVal;
				ushort hc = 0; ushort.TryParse(row0["haircolor"].ToString(), out hc); character.HairColor = hc;
				ushort sc = 0; ushort.TryParse(row0["skincolor"].ToString(), out sc); character.SkinColor = sc;
				ushort cc = 0; ushort.TryParse(row0["clothingcolor"].ToString(), out cc); character.ClothingColor = cc;
				ushort ec = 0; ushort.TryParse(row0["eyecolor"].ToString(), out ec); character.EyeColor = ec;
				int goldVal = 0; int.TryParse(row0["gold"].ToString(), out goldVal); character.SetGold(goldVal);
				byte elemVal = 0; byte.TryParse(row0["element"].ToString(), out elemVal); character.Element = (Affinity)elemVal;
				byte jobVal = 0; byte.TryParse(row0["job"].ToString(), out jobVal); character.Job = (RebornJob)jobVal;

				dataTable = GetDataTable("SELECT * FROM stats where charID = @cid", new DbParam("@cid", charID));
				if (dataTable != null && dataTable.Rows.Count > 0)
				{
					bool potLoaded = false;
					foreach (DataRow dataRow in dataTable.Rows)
					{
						if (!potLoaded && dataRow["potential"] != DBNull.Value)
						{
							byte pot = 0;
							if (byte.TryParse(dataRow["potential"].ToString(), out pot))
							{
								character.Potential = pot;
								potLoaded = true;
							}
						}
						long num = 0;
						long.TryParse(dataRow["statID"].ToString(), out num);
						if (num == 25L)
						{
							int hpVal = 0; int.TryParse(dataRow["StatusUp"].ToString(), out hpVal);
							character.CurHP = hpVal;
						}
						else if (num == 26L)
						{
							ushort spVal = 0; ushort.TryParse(dataRow["StatusUp"].ToString(), out spVal);
							character.CurSP = spVal;
						}
						else if (num == 38L)
						{
							ushort ptVal = 0; ushort.TryParse(dataRow["StatusUp"].ToString(), out ptVal);
							character.SkillPoints = ptVal;
						}
						else if (num == 36L)
						{
							long expVal = 0; long.TryParse(dataRow["StatusUp"].ToString(), out expVal);
							character.TotalExp = Math.Max(0L, expVal);
						}
						else
						{
							ushort statVal = 0;
							ushort.TryParse(dataRow["StatusUp"].ToString(), out statVal);
							character.SetBaseStat((byte)num, statVal);
						}
					}
				}
				dataTable = GetDataTable("SELECT * FROM inventory where charID = @cid AND storID = 1", new DbParam("@cid", charID));
				if (dataTable != null && dataTable.Rows.Count > 0)
				{
					foreach (DataRow erow in dataTable.Rows)
					{
						ushort num2 = 0; ushort.TryParse(erow["itemID"].ToString(), out num2);
						byte pos = 0; byte.TryParse(erow["pos"].ToString(), out pos);
						if (num2 != 0 && pos >= 1 && pos <= 6)
						{
							PhxItemInfo eqInfo = ItemDat.GetItemByID(num2);
							if (eqInfo != null && eqInfo.ItemID != 0)
							{
								byte dmgVal = 0; byte.TryParse(erow["dmg"].ToString(), out dmgVal);
								character[pos].CopyFrom(eqInfo);
								character[pos].Ammt = 1;
								character[pos].Damage = dmgVal;
							}
						}
					}
				}
				return character;
			}
			DebugSystem.Write("CharacterDataBaseNo Character Data found for " + charID);
			return null;
		}

		public bool GetCharacterData(uint charID, ref Player t)
		{
			if (charID == 0 || t == null)
			{
				return false;
			}
			DataTable dataTable = null;
			try
			{
				dataTable = GetDataTable("SELECT * FROM characters where charID = @cid", new DbParam("@cid", charID));
			}
			catch (MySqlException ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "GetCharacterData", "d:\\Wonderland-Private-Server-Develop\\wlo.pserver.core\\DataBase\\CharacterDataBase.cs", 966));
				throw;
			}
			if (dataTable != null && dataTable.Rows.Count > 0)
			{
				DataRow row0 = dataTable.Rows[0];
				uint cidVal = charID; uint.TryParse(row0["charID"].ToString(), out cidVal); t.CharID = cidVal;
				byte headVal = 0; byte.TryParse(row0["head"].ToString(), out headVal); t.Head = headVal;
				uint bodyVal = 0; uint.TryParse(row0["body"].ToString(), out bodyVal); t.Body = (BodyStyle)bodyVal;
				t.CharName = row0["name"].ToString();
				t.NickName = row0["nickname"].ToString();
				ushort mapVal = 10001; ushort.TryParse(row0["location_map"].ToString(), out mapVal); t.LoginMap = mapVal;
				ushort xVal = 0; ushort.TryParse(row0["location_x"].ToString(), out xVal); t.CurX = xVal;
				ushort yVal = 0; ushort.TryParse(row0["location_y"].ToString(), out yVal); t.CurY = yVal;
				ushort hc = 0; ushort.TryParse(row0["haircolor"].ToString(), out hc); t.HairColor = hc;
				ushort sc = 0; ushort.TryParse(row0["skincolor"].ToString(), out sc); t.SkinColor = sc;
				ushort cc = 0; ushort.TryParse(row0["clothingcolor"].ToString(), out cc); t.ClothingColor = cc;
				ushort ec = 0; ushort.TryParse(row0["eyecolor"].ToString(), out ec); t.EyeColor = ec;
				int goldVal = 0; int.TryParse(row0["gold"].ToString(), out goldVal); t.SetGold(goldVal);
				byte elemVal = 0; byte.TryParse(row0["element"].ToString(), out elemVal); t.Element = (Affinity)elemVal;
				byte jobVal = 0; byte.TryParse(row0["job"].ToString(), out jobVal); t.Job = (RebornJob)jobVal;

				dataTable = GetDataTable("SELECT * FROM stats where charID = @cid", new DbParam("@cid", charID));
				if (dataTable != null && dataTable.Rows.Count > 0)
				{
					bool potLoaded = false;
					foreach (DataRow dataRow in dataTable.Rows)
					{
						if (!potLoaded && dataRow["potential"] != DBNull.Value)
						{
							byte pot = 0;
							if (byte.TryParse(dataRow["potential"].ToString(), out pot))
							{
								t.Potential = pot;
								potLoaded = true;
							}
						}
						long num = 0;
						long.TryParse(dataRow["statID"].ToString(), out num);
						if (num == 25L)
						{
							int hpVal = 0; int.TryParse(dataRow["StatusUp"].ToString(), out hpVal);
							t.CurHP = hpVal;
						}
						else if (num == 26L)
						{
							ushort spVal = 0; ushort.TryParse(dataRow["StatusUp"].ToString(), out spVal);
							t.CurSP = spVal;
						}
						else if (num == 38L)
						{
							ushort ptVal = 0; ushort.TryParse(dataRow["StatusUp"].ToString(), out ptVal);
							t.SkillPoints = ptVal;
						}
						else if (num == 36L)
						{
							long expVal = 0; long.TryParse(dataRow["StatusUp"].ToString(), out expVal);
							t.TotalExp = Math.Max(0L, expVal);
						}
						else if (num == 27L || num == 28L || num == 29L || num == 30L || num == 33L)
						{
							ushort statVal = 0; ushort.TryParse(dataRow["StatusUp"].ToString(), out statVal);
							t.SetBaseStat((byte)num, statVal);
						}
					}
				}
				dataTable = GetDataTable("SELECT * FROM inventory where charID = @cid AND storID = 1", new DbParam("@cid", charID));
				if (dataTable != null && dataTable.Rows.Count > 0)
				{
					foreach (DataRow erow in dataTable.Rows)
					{
						ushort num2 = 0; ushort.TryParse(erow["itemID"].ToString(), out num2);
						byte pos = 0; byte.TryParse(erow["pos"].ToString(), out pos);
						if (num2 != 0 && pos >= 1 && pos <= 6)
						{
							PhxItemInfo eqInfo = ItemDat.GetItemByID(num2);
							if (eqInfo != null && eqInfo.ItemID != 0)
							{
								byte dmgVal = 0; byte.TryParse(erow["dmg"].ToString(), out dmgVal);
								t[pos].CopyFrom(eqInfo);
								t[pos].Ammt = 1;
								t[pos].Damage = dmgVal;
							}
						}
					}
				}
				return true;
			}
			DebugSystem.Write("Character not found for " + charID);
			return false;
		}

		public bool WriteNewPlayer(uint charID, Player player)
		{
			if (charID == 0)
			{
				return false;
			}
			DataTable dataTable = null;
			DataRow[] array = new DataRow[0];
			Dictionary<string, object> dictionary = new Dictionary<string, object>();
			dictionary.Add("charID", player.CharID);
			dictionary.Add("slot", player.Slot);
			dictionary.Add("head", player.Head.ToString());
			dictionary.Add("body", (byte)player.Body);
			dictionary.Add("name", player.CharName);
			dictionary.Add("name_clean", player.CharName.ToLower());
			dictionary.Add("nickname", player.NickName);
			dictionary.Add("location_map", player.LoginMap);
			dictionary.Add("location_x", player.CurX);
			dictionary.Add("location_y", player.CurY);
			dictionary.Add("haircolor", player.HairColor);
			dictionary.Add("skincolor", player.SkinColor);
			dictionary.Add("clothingcolor", player.ClothingColor);
			dictionary.Add("eyecolor", player.EyeColor);
			dictionary.Add("gold", player.Gold);
			dictionary.Add("element", (byte)player.Element);
			dictionary.Add("rebirth", BitConverter.GetBytes(player.Reborn)[0]);
			dictionary.Add("job", (byte)player.Job);
			dictionary.Add("online", BitConverter.GetBytes(false)[0]);
			try
			{
				Insert("characters", dictionary);
			}
			catch (MySqlException ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "WriteNewPlayer", "d:\\Wonderland-Private-Server-Develop\\wlo.pserver.core\\DataBase\\CharacterDataBase.cs", 1075));
				return false;
			}
			try
			{
				dataTable = GetDataTable("SELECT * FROM charactersextdata where charID = @cid", new DbParam("@cid", charID));
			}
			catch (MySqlException ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "WriteNewPlayer", "d:\\Wonderland-Private-Server-Develop\\wlo.pserver.core\\DataBase\\CharacterDataBase.cs", 1082));
				return false;
			}
			Dictionary<string, object> dictionary2 = new Dictionary<string, object>();
			dictionary2.Add("charID", charID.ToString());
			dictionary2.Add("Settings", player.Settings.ToString());
			dictionary2.Add("Friends", "");
			dictionary2.Add("Guild", "0");
			dictionary2.Add("Mail", "");
			if (dataTable == null || dataTable.Rows.Count == 0)
			{
				try
				{
					Insert("charactersextdata", dictionary2);
				}
				catch (MySqlException ex)
				{
					DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "WriteNewPlayer", "d:\\Wonderland-Private-Server-Develop\\wlo.pserver.core\\DataBase\\CharacterDataBase.cs", 1094));
					throw;
				}
			}
			else
			{
				try
				{
					Update("charactersextdata", dictionary2, "charID = '" + charID + "';");
				}
				catch (MySqlException ex)
				{
					DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "WriteNewPlayer", "d:\\Wonderland-Private-Server-Develop\\wlo.pserver.core\\DataBase\\CharacterDataBase.cs", 1099));
					throw;
				}
			}
			foreach (long[] item in player.Stat_toSave)
			{
				try
				{
					dataTable = GetDataTable(string.Format("SELECT * FROM {0} where {1}", "stats", "charID = '" + charID + "' AND statID = '" + item[0] + "'"));
				}
				catch (MySqlException ex)
				{
					DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "WriteNewPlayer", "d:\\Wonderland-Private-Server-Develop\\wlo.pserver.core\\DataBase\\CharacterDataBase.cs", 1108));
				}
				dictionary2 = new Dictionary<string, object>();
				dictionary2.Add("statIdx", "0");
				dictionary2.Add("charID", charID.ToString());
				dictionary2.Add("statID", item[0].ToString());
				dictionary2.Add("StatusUp", item[1].ToString());
				dictionary2.Add("potential", player.Potential.ToString());
				if (dataTable.Rows.Count == 0)
				{
					try
					{
						Insert("stats", dictionary2);
					}
					catch (MySqlException ex)
					{
						DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "WriteNewPlayer", "d:\\Wonderland-Private-Server-Develop\\wlo.pserver.core\\DataBase\\CharacterDataBase.cs", 1125));
						throw;
					}
					continue;
				}
				try
				{
					Update("stats", dictionary2, "charID = '" + charID + "'AND statID = '" + item[0] + "';");
				}
				catch (MySqlException ex)
				{
					DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "WriteNewPlayer", "d:\\Wonderland-Private-Server-Develop\\wlo.pserver.core\\DataBase\\CharacterDataBase.cs", 1130));
					throw;
				}
			}
			try
			{
				ExecuteNonQuery("DELETE FROM inventory where charID ='" + charID + "';");
			}
			catch (MySqlException ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "WriteNewPlayer", "d:\\Wonderland-Private-Server-Develop\\wlo.pserver.core\\DataBase\\CharacterDataBase.cs", 1137));
				throw;
			}
			if (player.Inv.InventoryDBData != null)
			{
				string text = "";
				foreach (KeyValuePair<byte, uint[]> inventoryDBDatum in player.Inv.InventoryDBData)
				{
					text += string.Format("('{0}','{1}','0','{2}','{3}','{4}','{5}','{6}','{7}','{8}','{9}'),", inventoryDBDatum.Key, charID, inventoryDBDatum.Value[0], inventoryDBDatum.Value[1], inventoryDBDatum.Value[2], inventoryDBDatum.Value[3], inventoryDBDatum.Value[4], inventoryDBDatum.Value[5], inventoryDBDatum.Value[6], inventoryDBDatum.Value[7]);
				}
				text = text.Substring(0, text.Length - 1);
				text += ";";
				ExecuteNonQuery(string.Format("INSERT INTO inventory (invIdx,charID,storID,itemID,dmg,qty,pos,socketID,bombID,sewID,forge) VALUES {0}", text));
			}
			if (player.EqData != null)
			{
				string text = "";
				foreach (KeyValuePair<byte, uint[]> eqDatum in player.EqData)
				{
					text += string.Format("('{0}','{1}','1','{2}','{3}','{4}','{5}','{6}','{7}','{8}','{9}'),", eqDatum.Key, charID, eqDatum.Value[0], eqDatum.Value[1], eqDatum.Value[2], eqDatum.Value[3], eqDatum.Value[4], eqDatum.Value[5], eqDatum.Value[6], eqDatum.Value[7]);
				}
				text = text.Substring(0, text.Length - 1);
				text += ";";
				ExecuteNonQuery(string.Format("INSERT INTO inventory (invIdx,charID,storID,itemID,dmg,qty,pos,socketID,bombID,sewID,forge) VALUES {0}", text));
			}
			if (Cache.ContainsKey((int)charID))
			{
				Cache[(int)charID] = player;
			}
			return true;
		}

		public bool WritePlayer(uint charID, Player player)
		{
			if (charID == 0 || player == null)
			{
				return false;
			}
			ushort saveMap = player.LoginMap;
			ushort saveX = player.CurX;
			ushort saveY = player.CurY;
			if (player.CurMap != null && player.CurMap.Type == MapType.RegularMap)
			{
				saveMap = (ushort)player.CurMap.MapID;
			}
			else if (player.PrevMap != null && player.PrevMap.DstMap != 0)
			{
				saveMap = player.PrevMap.DstMap;
				saveX = player.PrevMap.DstX_Axis;
				saveY = player.PrevMap.DstY_Axis;
			}
			if (Cache.ContainsKey((int)charID))
			{
				Cache[(int)charID] = player;
			}
			ExecuteNonQuery(
				"UPDATE characters SET head = @head, body = @body, nickname = @nick, location_map = @map, location_x = @x, location_y = @y, " +
				"haircolor = @hc, skincolor = @sc, clothingcolor = @cc, eyecolor = @ec, gold = @gold, element = @elem, rebirth = @reb, job = @job, online = 0 " +
				"WHERE charID = @cid;",
				new DbParam("@head", player.Head),
				new DbParam("@body", (byte)player.Body),
				new DbParam("@nick", player.NickName ?? ""),
				new DbParam("@map", saveMap),
				new DbParam("@x", saveX),
				new DbParam("@y", saveY),
				new DbParam("@hc", player.HairColor),
				new DbParam("@sc", player.SkinColor),
				new DbParam("@cc", player.ClothingColor),
				new DbParam("@ec", player.EyeColor),
				new DbParam("@gold", player.Gold),
				new DbParam("@elem", (byte)player.Element),
				new DbParam("@reb", BitConverter.GetBytes(player.Reborn)[0]),
				new DbParam("@job", (byte)player.Job),
				new DbParam("@cid", charID));

			try
			{
				ExecuteNonQuery("DELETE FROM inventory WHERE charID = @cid AND storID = 0;", new DbParam("@cid", charID));
				if (player.Inv != null && player.Inv.InventoryDBData != null)
				{
					foreach (KeyValuePair<byte, uint[]> inventoryDBDatum in player.Inv.InventoryDBData)
					{
						if (inventoryDBDatum.Value[0] != 0)
						{
							ExecuteNonQuery(
								"INSERT INTO inventory (invIdx,charID,storID,itemID,dmg,qty,pos,socketID,bombID,sewID,forge) VALUES(@idx,@cid,0,@iid,@dmg,@qty,@pos,@sock,@bomb,@sew,@forge);",
								new DbParam("@idx", inventoryDBDatum.Key),
								new DbParam("@cid", charID),
								new DbParam("@iid", inventoryDBDatum.Value[0]),
								new DbParam("@dmg", inventoryDBDatum.Value[1]),
								new DbParam("@qty", inventoryDBDatum.Value[2]),
								new DbParam("@pos", inventoryDBDatum.Value[3]),
								new DbParam("@sock", inventoryDBDatum.Value[4]),
								new DbParam("@bomb", inventoryDBDatum.Value[5]),
								new DbParam("@sew", inventoryDBDatum.Value[6]),
								new DbParam("@forge", inventoryDBDatum.Value[7]));
						}
					}
				}
			}
			catch (Exception ex)
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_writeplayer_debug.log"), string.Concat("[INV] ", DateTime.Now.ToString("HH:mm:ss"), " ", ex, "\r\n"));
				}
				catch
				{
				}
			}

			foreach (long[] item in player.Stat_toSave)
			{
				DataTable stDt = GetDataTable("SELECT statID FROM stats WHERE charID = @cid AND statID = @sid", new DbParam("@cid", charID), new DbParam("@sid", item[0]));
				if (stDt == null || stDt.Rows.Count == 0)
				{
					ExecuteNonQuery("INSERT INTO stats (statIdx,charID,statID,StatusUp,potential) VALUES(0,@cid,@sid,@val,@pot);",
						new DbParam("@cid", charID), new DbParam("@sid", item[0]), new DbParam("@val", item[1]), new DbParam("@pot", player.Potential));
				}
				else
				{
					ExecuteNonQuery("UPDATE stats SET StatusUp = @val, potential = @pot WHERE charID = @cid AND statID = @sid;",
						new DbParam("@cid", charID), new DbParam("@sid", item[0]), new DbParam("@val", item[1]), new DbParam("@pot", player.Potential));
				}
			}

			try
			{
				ExecuteNonQuery("DELETE FROM inventory WHERE charID = @cid AND storID = 1;", new DbParam("@cid", charID));
				if (player.EqData != null)
				{
					foreach (KeyValuePair<byte, uint[]> eqDatum in player.EqData)
					{
						if (eqDatum.Value[0] != 0)
						{
							ExecuteNonQuery(
								"INSERT INTO inventory (invIdx,charID,storID,itemID,dmg,qty,pos,socketID,bombID,sewID,forge) VALUES(@idx,@cid,1,@iid,@dmg,@qty,@pos,@sock,@bomb,@sew,@forge);",
								new DbParam("@idx", eqDatum.Key),
								new DbParam("@cid", charID),
								new DbParam("@iid", eqDatum.Value[0]),
								new DbParam("@dmg", eqDatum.Value[1]),
								new DbParam("@qty", eqDatum.Value[2]),
								new DbParam("@pos", eqDatum.Value[3]),
								new DbParam("@sock", eqDatum.Value[4]),
								new DbParam("@bomb", eqDatum.Value[5]),
								new DbParam("@sew", eqDatum.Value[6]),
								new DbParam("@forge", eqDatum.Value[7]));
						}
					}
				}
			}
			catch (Exception ex)
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_writeplayer_debug.log"), string.Concat("[EQ] ", DateTime.Now.ToString("HH:mm:ss"), " ", ex, "\r\n"));
				}
				catch
				{
				}
			}

			try
			{
				ExecuteNonQuery("DELETE FROM inventory WHERE charID = @cid AND storID = 2;", new DbParam("@cid", charID));
				if (player.Storage != null && player.Storage.InventoryDBData != null)
				{
					foreach (KeyValuePair<byte, uint[]> inventoryDBDatum2 in player.Storage.InventoryDBData)
					{
						if (inventoryDBDatum2.Value[0] != 0)
						{
							ExecuteNonQuery(
								"INSERT INTO inventory (invIdx,charID,storID,itemID,dmg,qty,pos,socketID,bombID,sewID,forge) VALUES(@idx,@cid,2,@iid,@dmg,@qty,@pos,@sock,@bomb,@sew,@forge);",
								new DbParam("@idx", inventoryDBDatum2.Key),
								new DbParam("@cid", charID),
								new DbParam("@iid", inventoryDBDatum2.Value[0]),
								new DbParam("@dmg", inventoryDBDatum2.Value[1]),
								new DbParam("@qty", inventoryDBDatum2.Value[2]),
								new DbParam("@pos", inventoryDBDatum2.Value[3]),
								new DbParam("@sock", inventoryDBDatum2.Value[4]),
								new DbParam("@bomb", inventoryDBDatum2.Value[5]),
								new DbParam("@sew", inventoryDBDatum2.Value[6]),
								new DbParam("@forge", inventoryDBDatum2.Value[7]));
						}
					}
				}
			}
			catch (Exception ex)
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_writeplayer_debug.log"), string.Concat("[STOR] ", DateTime.Now.ToString("HH:mm:ss"), " ", ex, "\r\n"));
				}
				catch
				{
				}
			}

			if (Cache.ContainsKey((int)charID))
			{
				Cache[(int)charID] = player;
			}
			try
			{
				string friendsCsv = player.SerializeFriends();
				int extRows = ExecuteNonQuery(
					"UPDATE charactersextdata SET Settings = @set, Friends = @fr, Guild = '0', Mail = '' WHERE charID = @cid;",
					new DbParam("@set", player.Settings != null ? player.Settings.ToString() : ""),
					new DbParam("@fr", friendsCsv ?? ""),
					new DbParam("@cid", charID));
				if (extRows == 0)
				{
					ExecuteNonQuery(
						"INSERT INTO charactersextdata (charID, Settings, Friends, Guild, Mail) VALUES(@cid, @set, @fr, '0', '');",
						new DbParam("@cid", charID),
						new DbParam("@set", player.Settings != null ? player.Settings.ToString() : ""),
						new DbParam("@fr", friendsCsv ?? ""));
				}
			}
			catch (Exception ex)
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_writeplayer_debug.log"), string.Concat("[EXT] ", DateTime.Now.ToString("HH:mm:ss"), " ", ex, "\r\n"));
				}
				catch
				{
				}
			}

			try
			{
				ExecuteNonQuery("DELETE FROM charquest WHERE charID = @cid;", new DbParam("@cid", charID));
				List<KeyValuePair<ushort, int>> qFlags = player.GetQuestFlagsSnapshot();
				for (int qi = 0; qi < qFlags.Count; qi++)
				{
					if (qFlags[qi].Value != 0)
					{
						ExecuteNonQuery(
							"INSERT INTO charquest (charID, quest_started, quest_pos) VALUES(@cid, @qid, @qpos);",
							new DbParam("@cid", charID),
							new DbParam("@qid", qFlags[qi].Key),
							new DbParam("@qpos", qFlags[qi].Value));
					}
				}
			}
			catch (Exception ex)
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_writeplayer_debug.log"), string.Concat("[QUEST] ", DateTime.Now.ToString("HH:mm:ss"), " ", ex, "\r\n"));
				}
				catch
				{
				}
			}

			try
			{
				ExecuteNonQuery("DELETE FROM charunlocks WHERE charID = @cid;", new DbParam("@cid", charID));
				List<KeyValuePair<ushort, ushort>> unlocks = player.GetUnlocksSnapshot();
				for (int ui = 0; ui < unlocks.Count; ui++)
				{
					ExecuteNonQuery(
						"INSERT INTO charunlocks (charID, maploc, clickID) VALUES(@cid, @map, @click);",
						new DbParam("@cid", charID),
						new DbParam("@map", unlocks[ui].Key),
						new DbParam("@click", unlocks[ui].Value));
				}
			}
			catch (Exception ex)
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_writeplayer_debug.log"), string.Concat("[UNLOCK] ", DateTime.Now.ToString("HH:mm:ss"), " ", ex, "\r\n"));
				}
				catch
				{
				}
			}

			try
			{
				ExecuteNonQuery("DELETE FROM charskills WHERE charID = @cid;", new DbParam("@cid", charID));
				Dictionary<ushort, byte> skills = player.GetSkillsSnapshot();
				foreach (KeyValuePair<ushort, byte> kv in skills)
				{
					if (kv.Key != 0 && kv.Value > 0)
					{
						ExecuteNonQuery(
							"INSERT INTO charskills (charID, skillID, level, exp) VALUES(@cid, @sid, @lv, 0);",
							new DbParam("@cid", charID),
							new DbParam("@sid", kv.Key),
							new DbParam("@lv", kv.Value));
					}
				}
			}
			catch (Exception ex)
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_writeplayer_debug.log"), string.Concat("[SKILLS] ", DateTime.Now.ToString("HH:mm:ss"), " ", ex, "\r\n"));
				}
				catch
				{
				}
			}

			try
			{
				SavePets(charID, player.GetPetsSnapshot());
			}
			catch (Exception ex)
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_writeplayer_debug.log"), string.Concat("[PETS] ", DateTime.Now.ToString("HH:mm:ss"), " ", ex, "\r\n"));
				}
				catch
				{
				}
			}

			try
			{
				if (player.Tent != null)
				{
					SaveTent(charID, player.Tent);
				}
			}
			catch (Exception ex)
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_writeplayer_debug.log"), string.Concat("[TENT] ", DateTime.Now.ToString("HH:mm:ss"), " ", ex, "\r\n"));
				}
				catch
				{
				}
			}
			return true;
		}

		public bool SaveTent(uint charID, Tent tent)
		{
			if (charID == 0 || tent == null) return false;
			try
			{
				string wall2Col = "floor2wallpaperr";
				DataTable schema = GetDataTable("SELECT * FROM chartent WHERE 1=0");
				if (schema != null && schema.Columns.Contains("floor2wallpaper") && !schema.Columns.Contains("floor2wallpaperr"))
				{
					wall2Col = "floor2wallpaper";
				}
				int rows = ExecuteNonQuery(
					"UPDATE chartent SET locked = @lk, enlarged = @en, tenttype = @tt, floor1Color = @fc1, floor1wallpaper = @wc1, floor2Color = @fc2, " + wall2Col + " = @wc2 WHERE charID = @cid;",
					new DbParam("@lk", tent.Locked ? 1 : 0),
					new DbParam("@en", tent.Enlarged ? 1 : 0),
					new DbParam("@tt", (int)tent.TentType),
					new DbParam("@fc1", (int)tent.FloorColor),
					new DbParam("@wc1", (int)tent.WallColor),
					new DbParam("@fc2", (int)tent.Floor2Color),
					new DbParam("@wc2", (int)tent.Wall2Color),
					new DbParam("@cid", charID));
				if (rows == 0)
				{
					ExecuteNonQuery(
						"INSERT INTO chartent (charID, locked, enlarged, tenttype, floor1Color, floor1wallpaper, floor2Color, " + wall2Col + ") VALUES(@cid, @lk, @en, @tt, @fc1, @wc1, @fc2, @wc2);",
						new DbParam("@cid", charID),
						new DbParam("@lk", tent.Locked ? 1 : 0),
						new DbParam("@en", tent.Enlarged ? 1 : 0),
						new DbParam("@tt", (int)tent.TentType),
						new DbParam("@fc1", (int)tent.FloorColor),
						new DbParam("@wc1", (int)tent.WallColor),
						new DbParam("@fc2", (int)tent.Floor2Color),
						new DbParam("@wc2", (int)tent.Wall2Color));
				}
				EnsureTentItemsTable();
				ExecuteNonQuery("DELETE FROM chartentitems WHERE charID = @cid;", new DbParam("@cid", charID));
				List<TentItem> items = tent.GetItemsSnapshot();
				for (int i = 0; i < items.Count; i++)
				{
					TentItem ti = items[i];
					if (ti == null || ti.ItemID == 0) continue;
					ExecuteNonQuery(
						"INSERT INTO chartentitems (charID, slotIdx, itemID, x, y, z, rotate, floor, parentSlot) VALUES(@cid, @idx, @iid, @x, @y, @z, @rot, @fl, @ps);",
						new DbParam("@cid", charID),
						new DbParam("@idx", ti.index),
						new DbParam("@iid", ti.ItemID),
						new DbParam("@x", ti.tentX),
						new DbParam("@y", ti.tentY),
						new DbParam("@z", ti.tentZ),
						new DbParam("@rot", ti.rotate),
						new DbParam("@fl", ti.floor),
						new DbParam("@ps", ti.parentSlot));
				}
				return true;
			}
			catch
			{
				return false;
			}
		}

		public bool SavePets(uint charID, List<PetData> pets)
		{
			if (charID == 0) return false;
			try
			{
				ExecuteNonQuery("DELETE FROM charpets WHERE charID = @cid;", new DbParam("@cid", charID));
				if (pets != null)
				{
					for (int i = 0; i < pets.Count; i++)
					{
						PetData pet = pets[i];
						if (pet == null || pet.NpcID == 0) continue;
						ExecuteNonQuery(
							"INSERT INTO charpets (charID, slot, npcID, name, level, totalExp, curHP, curSP, str, con, intel, wis, agi, element, amity, isActive, equips) VALUES(@cid,@slot,@nid,@nm,@lv,@exp,@hp,@sp,@str,@con,@int,@wis,@agi,@elem,@am,@act,@eq);",
							new DbParam("@cid", charID),
							new DbParam("@slot", pet.Slot),
							new DbParam("@nid", pet.NpcID),
							new DbParam("@nm", pet.Name ?? ""),
							new DbParam("@lv", pet.Level),
							new DbParam("@exp", pet.TotalExp),
							new DbParam("@hp", pet.CurHP),
							new DbParam("@sp", pet.CurSP),
							new DbParam("@str", pet.Str),
							new DbParam("@con", pet.Con),
							new DbParam("@int", pet.Int),
							new DbParam("@wis", pet.Wis),
							new DbParam("@agi", pet.Agi),
							new DbParam("@elem", (byte)pet.Element),
							new DbParam("@am", pet.Amity),
							new DbParam("@act", pet.IsActive ? 1 : 0),
							new DbParam("@eq", pet.SerializeEquips()));
					}
				}
				return true;
			}
			catch
			{
				return false;
			}
		}

		public List<PetData> LoadPets(uint charID)
		{
			List<PetData> result = new List<PetData>();
			if (charID == 0) return result;
			try
			{
				DataTable pdt = GetDataTable("SELECT slot, npcID, name, level, totalExp, curHP, curSP, str, con, intel, wis, agi, element, amity, isActive, equips FROM charpets WHERE charID = @cid ORDER BY slot ASC", new DbParam("@cid", charID));
				if (pdt != null && pdt.Rows.Count > 0)
				{
					for (int i = 0; i < pdt.Rows.Count; i++)
					{
						PetData pet = new PetData();
						byte.TryParse(pdt.Rows[i]["slot"].ToString(), out pet.Slot);
						ushort.TryParse(pdt.Rows[i]["npcID"].ToString(), out pet.NpcID);
						pet.Name = pdt.Rows[i]["name"] != DBNull.Value ? pdt.Rows[i]["name"].ToString() : "";
						byte.TryParse(pdt.Rows[i]["level"].ToString(), out pet.Level);
						long.TryParse(pdt.Rows[i]["totalExp"].ToString(), out pet.TotalExp);
						int.TryParse(pdt.Rows[i]["curHP"].ToString(), out pet.CurHP);
						int.TryParse(pdt.Rows[i]["curSP"].ToString(), out pet.CurSP);
						ushort.TryParse(pdt.Rows[i]["str"].ToString(), out pet.Str);
						ushort.TryParse(pdt.Rows[i]["con"].ToString(), out pet.Con);
						ushort.TryParse(pdt.Rows[i]["intel"].ToString(), out pet.Int);
						ushort.TryParse(pdt.Rows[i]["wis"].ToString(), out pet.Wis);
						ushort.TryParse(pdt.Rows[i]["agi"].ToString(), out pet.Agi);
						byte elemByte = 0;
						byte.TryParse(pdt.Rows[i]["element"].ToString(), out elemByte);
						pet.Element = (elemByte >= 1 && elemByte <= 4) ? (Affinity)elemByte : Affinity.Normal;
						byte.TryParse(pdt.Rows[i]["amity"].ToString(), out pet.Amity);
						byte actByte = 0;
						byte.TryParse(pdt.Rows[i]["isActive"].ToString(), out actByte);
						pet.IsActive = (actByte != 0);
						if (pdt.Columns.Contains("equips") && pdt.Rows[i]["equips"] != DBNull.Value)
						{
							pet.DeserializeEquips(pdt.Rows[i]["equips"].ToString());
						}
						if (pet.NpcID > 0)
						{
							result.Add(pet);
						}
					}
				}
			}
			catch
			{
			}
			return result;
		}

		public bool DeleteCharacterSkills(uint charID)
		{
			if (charID == 0) return false;
			try
			{
				ExecuteNonQuery("DELETE FROM charskills WHERE charID = @cid;", new DbParam("@cid", charID));
				return true;
			}
			catch
			{
				return false;
			}
		}

		public bool SaveSkill(uint charID, ushort skillID, byte level)
		{
			if (charID == 0 || skillID == 0) return false;
			try
			{
				ExecuteNonQuery("DELETE FROM charskills WHERE charID = @cid AND skillID = @sid;",
					new DbParam("@cid", charID), new DbParam("@sid", skillID));
				if (level > 0)
				{
					ExecuteNonQuery("INSERT INTO charskills (charID, skillID, level, exp) VALUES(@cid, @sid, @lv, 0);",
						new DbParam("@cid", charID), new DbParam("@sid", skillID), new DbParam("@lv", level));
				}
				return true;
			}
			catch
			{
				return false;
			}
		}

		public Dictionary<ushort, byte> LoadSkills(uint charID)
		{
			Dictionary<ushort, byte> result = new Dictionary<ushort, byte>();
			if (charID == 0) return result;
			try
			{
				DataTable sdt = GetDataTable("SELECT skillID, level FROM charskills WHERE charID = @cid", new DbParam("@cid", charID));
				if (sdt != null && sdt.Rows.Count > 0)
				{
					for (int i = 0; i < sdt.Rows.Count; i++)
					{
						ushort sid = 0;
						byte lv = 1;
						ushort.TryParse(sdt.Rows[i]["skillID"].ToString(), out sid);
						byte.TryParse(sdt.Rows[i]["level"].ToString(), out lv);
						if (sid > 0 && lv > 0)
						{
							result[sid] = lv;
						}
					}
				}
			}
			catch
			{
			}
			return result;
		}

		public void SaveQuestFlag(uint charID, ushort flagId, int val)
		{
			if (charID == 0 || flagId == 0) return;
			try
			{
				ExecuteNonQuery("DELETE FROM charquest WHERE charID = @cid AND quest_started = @qid;",
					new DbParam("@cid", charID), new DbParam("@qid", flagId));
				if (val != 0)
				{
					ExecuteNonQuery("INSERT INTO charquest (charID, quest_started, quest_pos) VALUES(@cid, @qid, @qpos);",
						new DbParam("@cid", charID), new DbParam("@qid", flagId), new DbParam("@qpos", val));
				}
			}
			catch
			{
			}
		}

		public void SaveUnlock(uint charID, ushort mapId, ushort clickId)
		{
			if (charID == 0 || mapId == 0) return;
			try
			{
				ExecuteNonQuery("DELETE FROM charunlocks WHERE charID = @cid AND maploc = @map AND clickID = @click;",
					new DbParam("@cid", charID), new DbParam("@map", mapId), new DbParam("@click", clickId));
				ExecuteNonQuery("INSERT INTO charunlocks (charID, maploc, clickID) VALUES(@cid, @map, @click);",
					new DbParam("@cid", charID), new DbParam("@map", mapId), new DbParam("@click", clickId));
			}
			catch
			{
			}
		}

		public void UpdatePosition(uint charID, ushort mapID, ushort x, ushort y)
		{
			try
			{
				ExecuteNonQuery("UPDATE characters SET location_map = @map, location_x = @x, location_y = @y WHERE charID = @cid",
					new DbParam("@map", mapID), new DbParam("@x", x), new DbParam("@y", y), new DbParam("@cid", charID));
			}
			catch (Exception ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "UpdatePosition", "d:\\Wonderland-Private-Server-Develop\\wlo.pserver.core\\DataBase\\CharacterDataBase.cs", 1295));
			}
		}

		public void SendOnlineCharacters(Player src)
		{
			if (src == null) return;
			foreach (Type item in from c in Assembly.GetExecutingAssembly().GetTypes()
				where c.IsClass && c.IsSubclassOf(typeof(GmBot))
				select c)
			{
				GmBot gmBot = Activator.CreateInstance(item) as GmBot;
				if (gmBot == null) continue;
				SendPacket sendPacket = new SendPacket(17652);
				sendPacket.Pack8(4);
				sendPacket.Pack32(gmBot.CharID);
				sendPacket.Pack8((byte)gmBot.Body);
				sendPacket.Pack8((byte)gmBot.Element);
				sendPacket.Pack8(gmBot.Level);
				sendPacket.Pack16(10019);
				sendPacket.Pack16(722);
				sendPacket.Pack16(995);
				sendPacket.Pack8(0);
				sendPacket.Pack16(gmBot.Head);
				sendPacket.Pack16(gmBot.HairColor);
				sendPacket.Pack16(gmBot.SkinColor);
				sendPacket.Pack16(gmBot.ClothingColor);
				sendPacket.Pack16(gmBot.EyeColor);
				sendPacket.Pack8(gmBot.WornCount);
				sendPacket.PackArray(gmBot.Worn_Equips);
				sendPacket.Pack32(0u);
				sendPacket.Pack8(0);
				sendPacket.PackBool(gmBot.Reborn);
				sendPacket.Pack8((byte)gmBot.Job);
				sendPacket.PackString(gmBot.CharName);
				sendPacket.PackString(gmBot.NickName);
				sendPacket.Pack8(byte.MaxValue);
				src.Send(sendPacket);
			}
			foreach (Character value in Characters_Online.Values)
			{
				if (value == null || value.CurMap == null) continue;
				SendPacket sendPacket = new SendPacket(17652);
				sendPacket.Pack8(4);
				sendPacket.Pack32(value.CharID);
				sendPacket.Pack8((byte)value.Body);
				sendPacket.Pack8((byte)value.Element);
				sendPacket.Pack8(value.Level);
				sendPacket.Pack16((ushort)value.CurMap.MapID);
				sendPacket.Pack16(value.CurX);
				sendPacket.Pack16(value.CurY);
				sendPacket.Pack8(0);
				sendPacket.Pack8(value.Head);
				sendPacket.Pack8(0);
				sendPacket.Pack16(value.HairColor);
				sendPacket.Pack16(value.SkinColor);
				sendPacket.Pack16(value.ClothingColor);
				sendPacket.Pack16(value.EyeColor);
				sendPacket.Pack8(value.WornCount);
				sendPacket.PackArray(value.Worn_Equips);
				sendPacket.Pack32(0u);
				sendPacket.Pack8(0);
				sendPacket.PackBool(value.Reborn);
				sendPacket.Pack8((byte)value.Job);
				sendPacket.PackString(value.CharName);
				sendPacket.PackString(value.NickName);
				sendPacket.Pack8(byte.MaxValue);
				src.Send(sendPacket);
			}
		}

		public Player GetOnlinePlayer(uint charID)
		{
			if (charID == 0) return null;
			Character ch;
			if (Characters_Online.TryGetValue((int)charID, out ch))
			{
				return ch as Player;
			}
			return null;
		}

		public Player GetOnlinePlayerByName(string name)
		{
			if (string.IsNullOrEmpty(name)) return null;
			foreach (Character ch in Characters_Online.Values)
			{
				Player p = ch as Player;
				if (p != null && string.Equals(p.CharName, name, StringComparison.OrdinalIgnoreCase))
				{
					return p;
				}
			}
			return null;
		}

		public List<Player> GetAllOnlinePlayers()
		{
			List<Player> list = new List<Player>();
			foreach (Character ch in Characters_Online.Values)
			{
				Player p = ch as Player;
				if (p != null) list.Add(p);
			}
			return list;
		}

		public void OnCharacterJoin(Player src)
		{
			Characters_Online.TryAdd((int)src.CharID, src);
		}

		public void OnCharacterLeave(Player src)
		{
			Character value;
			if (!Characters_Online.TryRemove((int)src.CharID, out value))
			{
				return;
			}
			try
			{
				WritePlayer(src.CharID, src);
			}
			catch (Exception ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "OnCharacterLeave", "d:\\Wonderland-Private-Server-Develop\\wlo.pserver.core\\DataBase\\CharacterDataBase.cs", 1383));
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_writeplayer_debug.log"), string.Concat("[LEAVE] ", DateTime.Now.ToString("HH:mm:ss"), " ", ex, "\r\n"));
				}
				catch
				{
				}
			}
		}
	}
}
