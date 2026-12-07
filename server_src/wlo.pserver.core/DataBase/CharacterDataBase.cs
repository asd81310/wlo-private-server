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
						DebugSystem.Write("Recreating characters table");
						ExecuteNonQuery("drop table if exists characters");
						goto IL_0429;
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
						DebugSystem.Write("Recreating charactersextdata table");
						ExecuteNonQuery("drop table if exists charactersextdata");
						goto IL_081d;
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
						DebugSystem.Write("Recreating chartent table");
						ExecuteNonQuery("drop table if exists chartent");
						goto IL_0bf3;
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
						DebugSystem.Write("Recreating charquest table");
						ExecuteNonQuery("drop table if exists charquest");
						goto IL_0fb3;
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
						DebugSystem.Write("Recreating charunlocks table");
						ExecuteNonQuery("drop table if exists charunlocks");
						goto IL_1373;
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
						DebugSystem.Write("Recreating inventory table");
						ExecuteNonQuery("drop table if exists inventory");
						goto IL_1735;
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
				using (Dictionary<string, string>.KeyCollection.Enumerator enumerator2 = dictionary7.Keys.GetEnumerator())
				{
					string current2;
					do
					{
						if (enumerator2.MoveNext())
						{
							current2 = enumerator2.Current;
							continue;
						}
						return;
					}
					while (GetDataTable("select " + current2 + " from stats") != null);
					DebugSystem.Write("Recreating stats table");
					ExecuteNonQuery("drop table if exists stats");
				}
			}
		}

		public bool LockName(uint dbacc, string name)
		{
			if (name == null)
			{
				return false;
			}
			List<KeyValuePair<string, object>> list = new List<KeyValuePair<string, object>>();
			list.Add(new KeyValuePair<string, object>("@myname", name.ToLower()));
			DataTable dataTable = null;
			if (!client_requested_names.Contains(name.ToLower()))
			{
				try
				{
					dataTable = GetDataTable("SELECT * FROM characters where name_clean = @myname", new DbParam("@myname", name.ToLower()));
				}
				catch (MySqlException ex)
				{
					DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "LockName", "d:\\Wonderland-Private-Server-Develop\\wlo.pserver.core\\DataBase\\CharacterDataBase.cs", 737));
					throw;
				}
				if (dataTable.Rows.Count == 0)
				{
					if (CharNames.ContainsKey(name.ToLower()))
					{
						if (CharNames[name.ToLower()] != dbacc)
						{
							return false;
						}
						client_requested_names.Add(name.ToLower());
						return true;
					}
					client_requested_names.Add(name.ToLower());
					return true;
				}
				return false;
			}
			return false;
		}

		public void unLockName(string name)
		{
			if (name != null && client_requested_names.Contains(name.ToLower()))
			{
				client_requested_names.Remove(name.ToLower());
			}
		}

		public void DeleteCharacter(uint ID)
		{
			try
			{
				ExecuteNonQuery("DELETE FROM characters WHERE charID = " + ID + ";");
			}
			catch (MySqlException ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "DeleteCharacter", "d:\\Wonderland-Private-Server-Develop\\wlo.pserver.core\\DataBase\\CharacterDataBase.cs", 823));
				throw;
			}
			try
			{
				ExecuteNonQuery("DELETE FROM stats WHERE charID = " + ID + ";");
			}
			catch (MySqlException ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "DeleteCharacter", "d:\\Wonderland-Private-Server-Develop\\wlo.pserver.core\\DataBase\\CharacterDataBase.cs", 826));
				throw;
			}
			try
			{
				ExecuteNonQuery("DELETE FROM inventory WHERE charID = " + ID + ";");
			}
			catch (MySqlException ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "DeleteCharacter", "d:\\Wonderland-Private-Server-Develop\\wlo.pserver.core\\DataBase\\CharacterDataBase.cs", 829));
				throw;
			}
			if (Cache.ContainsKey((int)ID))
			{
				Character value;
				Cache.TryRemove((int)ID, out value);
			}
		}

		public Character GetCharacterData(uint charID)
		{
			bool flag = true;
			if (Cache.ContainsKey((int)charID))
			{
				return Cache[(int)charID];
			}
			Character character = new Character();
			DataTable dataTable = null;
			try
			{
				dataTable = GetDataTable("SELECT * FROM characters where charID = '" + charID + "'");
			}
			catch (MySqlException ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "GetCharacterData", "d:\\Wonderland-Private-Server-Develop\\wlo.pserver.core\\DataBase\\CharacterDataBase.cs", 853));
				throw;
			}
			if (dataTable.Rows.Count > 0)
			{
				DataRow[] array = new DataRow[dataTable.Rows.Count];
				dataTable.Rows.CopyTo(array, 0);
				character.Slot = byte.Parse(array[0]["slot"].ToString());
				character.CharID = uint.Parse(array[0]["charID"].ToString());
				character.Head = byte.Parse(array[0]["head"].ToString());
				character.Body = (BodyStyle)uint.Parse(array[0]["body"].ToString());
				character.CharName = array[0]["name"].ToString();
				character.NickName = array[0]["nickname"].ToString();
				character.LoginMap = ushort.Parse(array[0]["location_map"].ToString());
				character.CurX = ushort.Parse(array[0]["location_x"].ToString());
				character.CurY = ushort.Parse(array[0]["location_y"].ToString());
				character.HairColor = ushort.Parse(array[0]["haircolor"].ToString());
				character.SkinColor = ushort.Parse(array[0]["skincolor"].ToString());
				character.ClothingColor = ushort.Parse(array[0]["clothingcolor"].ToString());
				character.EyeColor = ushort.Parse(array[0]["eyecolor"].ToString());
				character.SetGold(int.Parse(array[0]["gold"].ToString()));
				character.Element = (Affinity)byte.Parse(array[0]["element"].ToString());
				character.Job = (RebornJob)byte.Parse(array[0]["job"].ToString());
				dataTable = GetDataTable("SELECT * FROM stats where charID = '" + charID + "'");
				if (dataTable.Rows.Count > 0)
				{
					array = new DataRow[dataTable.Rows.Count];
					dataTable.Rows.CopyTo(array, 0);
					List<long[]> list = new List<long[]>();
					if (character == null)
					{
						character = new Character();
					}
					DataRow[] array2 = array;
					foreach (DataRow dataRow in array2)
					{
						long num = long.Parse(dataRow["statID"].ToString());
						if (num <= 26)
						{
							if (num < 25)
							{
								goto IL_041f;
							}
							switch (num - 25)
							{
							case 0L:
								character.CurHP = int.Parse(dataRow["StatusUp"].ToString());
								continue;
							case 1L:
								character.CurSP = ushort.Parse(dataRow["StatusUp"].ToString());
								continue;
							}
						}
						if (num <= 38 && num >= 36)
						{
							switch (num - 36)
							{
							case 2L:
								character.SkillPoints = ushort.Parse(dataRow["StatusUp"].ToString());
								continue;
							case 0L:
								character.TotalExp = long.Parse(dataRow["StatusUp"].ToString());
								continue;
							}
						}
						goto IL_041f;
						IL_041f:
						character.SetBaseStat(dataRow["statID"], ushort.Parse(dataRow["StatusUp"].ToString()));
					}
				}
				dataTable = GetDataTable("SELECT * FROM inventory where charID = '" + charID + "' AND storID =1");
				if (dataTable.Rows.Count > 0)
				{
					array = new DataRow[dataTable.Rows.Count];
					dataTable.Rows.CopyTo(array, 0);
					for (int j = 0; j < array.Length; j++)
					{
						ushort num2 = ushort.Parse(array[j]["itemID"].ToString());
						if (num2 != 0)
						{
							character[byte.Parse(array[j]["pos"].ToString())].CopyFrom(ItemDat.GetItemByID(num2));
							character[byte.Parse(array[j]["pos"].ToString())].Ammt = 1;
							character[byte.Parse(array[j]["pos"].ToString())].Damage = byte.Parse(array[j]["dmg"].ToString());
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
			if (charID == 0)
			{
				return false;
			}
			if (Cache.ContainsKey((int)charID))
			{
				t.CharID = Cache[(int)charID].CharID;
				t.Head = Cache[(int)charID].Head;
				t.Body = Cache[(int)charID].Body;
				t.CharName = Cache[(int)charID].CharName;
				t.NickName = Cache[(int)charID].NickName;
				t.LoginMap = Cache[(int)charID].LoginMap;
				t.CurX = Cache[(int)charID].CurX;
				t.CurY = Cache[(int)charID].CurY;
				t.HairColor = Cache[(int)charID].HairColor;
				t.SkinColor = Cache[(int)charID].SkinColor;
				t.ClothingColor = Cache[(int)charID].ClothingColor;
				t.EyeColor = Cache[(int)charID].EyeColor;
				t.SetGold((int)Cache[(int)charID].Gold);
				t.Element = Cache[(int)charID].Element;
				t.Job = Cache[(int)charID].Job;
				return true;
			}
			DataTable dataTable = null;
			DataRow[] array = new DataRow[0];
			try
			{
				dataTable = GetDataTable("SELECT * FROM characters where charID = '" + charID + "'");
			}
			catch (MySqlException ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "GetCharacterData", "d:\\Wonderland-Private-Server-Develop\\wlo.pserver.core\\DataBase\\CharacterDataBase.cs", 966));
				throw;
			}
			if (dataTable.Rows.Count > 0)
			{
				array = new DataRow[dataTable.Rows.Count];
				dataTable.Rows.CopyTo(array, 0);
				t.CharID = uint.Parse(array[0]["charID"].ToString());
				t.Head = byte.Parse(array[0]["head"].ToString());
				t.Body = (BodyStyle)uint.Parse(array[0]["body"].ToString());
				t.CharName = array[0]["name"].ToString();
				t.NickName = array[0]["nickname"].ToString();
				t.LoginMap = ushort.Parse(array[0]["location_map"].ToString());
				t.CurX = ushort.Parse(array[0]["location_x"].ToString());
				t.CurY = ushort.Parse(array[0]["location_y"].ToString());
				t.HairColor = ushort.Parse(array[0]["haircolor"].ToString());
				t.SkinColor = ushort.Parse(array[0]["skincolor"].ToString());
				t.ClothingColor = ushort.Parse(array[0]["clothingcolor"].ToString());
				t.EyeColor = ushort.Parse(array[0]["eyecolor"].ToString());
				t.SetGold(int.Parse(array[0]["gold"].ToString()));
				t.Element = (Affinity)byte.Parse(array[0]["element"].ToString());
				t.Job = (RebornJob)byte.Parse(array[0]["job"].ToString());
				dataTable = GetDataTable("SELECT * FROM stats where charID = '" + charID + "'");
				if (dataTable.Rows.Count > 0)
				{
					array = new DataRow[dataTable.Rows.Count];
					dataTable.Rows.CopyTo(array, 0);
					List<long[]> list = new List<long[]>();
					DataRow[] array2 = array;
					foreach (DataRow dataRow in array2)
					{
						long num = long.Parse(dataRow["statID"].ToString());
						if (num <= 38 && num >= 25)
						{
							switch (num - 25)
							{
							case 0L:
								t.CurHP = int.Parse(dataRow["StatusUp"].ToString());
								break;
							case 1L:
								t.CurSP = ushort.Parse(dataRow["StatusUp"].ToString());
								break;
							case 13L:
								t.SkillPoints = ushort.Parse(dataRow["StatusUp"].ToString());
								break;
							case 11L:
								t.TotalExp = long.Parse(dataRow["StatusUp"].ToString());
								break;
							case 3L:
								t.SetBaseStat(28, ushort.Parse(dataRow["StatusUp"].ToString()));
								break;
							case 4L:
								t.SetBaseStat(29, ushort.Parse(dataRow["StatusUp"].ToString()));
								break;
							case 5L:
								t.SetBaseStat(30, ushort.Parse(dataRow["StatusUp"].ToString()));
								break;
							case 2L:
								t.SetBaseStat(27, ushort.Parse(dataRow["StatusUp"].ToString()));
								break;
							case 8L:
								t.SetBaseStat(33, ushort.Parse(dataRow["StatusUp"].ToString()));
								break;
							}
						}
					}
				}
				dataTable = GetDataTable("SELECT * FROM inventory where charID = '" + charID + "' AND storID =1");
				if (dataTable.Rows.Count > 0)
				{
					array = new DataRow[dataTable.Rows.Count];
					dataTable.Rows.CopyTo(array, 0);
					for (int j = 0; j < array.Length; j++)
					{
						ushort num2 = ushort.Parse(array[j]["itemID"].ToString());
						if (num2 != 0)
						{
							t[byte.Parse(array[j]["pos"].ToString())].CopyFrom(ItemDat.GetItemByID(num2));
							t[byte.Parse(array[j]["pos"].ToString())].Ammt = 1;
							t[byte.Parse(array[j]["pos"].ToString())].Damage = byte.Parse(array[j]["dmg"].ToString());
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
				dataTable = GetDataTable(string.Format("SELECT * FROM {0} where {1}", "charactersExtData", "charID = '" + charID + "'"));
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
			if (dataTable.Rows.Count == 0)
			{
				try
				{
					Insert("charactersExtData", dictionary2);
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
					Update("charactersExtData", dictionary2, "charID = '" + charID + "';");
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
			bool result = false;
			if (charID == 0)
			{
				return result;
			}
			if (Cache.ContainsKey((int)charID))
			{
				Cache[(int)charID] = player;
			}
			DataTable dataTable = null;
			Dictionary<string, object> dictionary = new Dictionary<string, object>();
			dictionary.Add("head", player.Head.ToString());
			dictionary.Add("body", ((byte)player.Body).ToString());
			dictionary.Add("nickname", player.NickName);
			dictionary.Add("location_map", (player.CurMap.Type == MapType.RegularMap) ? player.CurMap.MapID.ToString() : player.PrevMap.DstMap.ToString());
			dictionary.Add("location_x", (player.CurMap.Type == MapType.RegularMap) ? player.CurX.ToString() : player.PrevMap.DstX_Axis.ToString());
			dictionary.Add("location_y", (player.CurMap.Type == MapType.RegularMap) ? player.CurY.ToString() : player.PrevMap.DstY_Axis.ToString());
			dictionary.Add("haircolor", player.HairColor.ToString());
			dictionary.Add("skincolor", player.SkinColor.ToString());
			dictionary.Add("clothingcolor", player.ClothingColor.ToString());
			dictionary.Add("eyecolor", player.EyeColor.ToString());
			dictionary.Add("gold", player.Gold.ToString());
			dictionary.Add("element", ((byte)player.Element).ToString());
			dictionary.Add("rebirth", BitConverter.GetBytes(player.Reborn)[0].ToString());
			dictionary.Add("job", ((byte)player.Job).ToString());
			dictionary.Add("online", BitConverter.GetBytes(false)[0].ToString());
			Update("characters", dictionary, "charID = '" + charID + "'");
			string text = "";
			try
			{
				if (player.Inv.InventoryDBData != null)
				{
					foreach (KeyValuePair<byte, uint[]> inventoryDBDatum in player.Inv.InventoryDBData)
					{
						ExecuteNonQuery(string.Format("UPDATE inventory SET {0} where {1};", string.Format("itemID = '{0}', dmg = '{1}', qty = '{2}', pos = '{3}', socketID = '{4}', bombID = '{5}', sewID = '{6}', forge = '{7}'", inventoryDBDatum.Value[0], inventoryDBDatum.Value[1], inventoryDBDatum.Value[2], inventoryDBDatum.Value[3], inventoryDBDatum.Value[4], inventoryDBDatum.Value[5], inventoryDBDatum.Value[6], inventoryDBDatum.Value[7]), "charID ='" + charID + "' AND storID ='0' AND invIdx = '" + inventoryDBDatum.Key + "'"));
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
				dataTable = GetDataTable(string.Format("SELECT * FROM {0} where {1}", "stats", "charID = '" + charID + "' AND statID = '" + item[0] + "'"));
				if (dataTable.Rows.Count == 0)
				{
					ExecuteNonQuery(string.Format("INSERT INTO stats {0}", string.Format("(statIdx,charID,statID,StatusUp,potential) VALUES('0','{0}','{1}','{2}','{3}');", charID, item[0], item[1], player.Potential)));
				}
				else
				{
					ExecuteNonQuery(string.Format("UPDATE stats SET {0} where charID = '" + charID + "' AND statID = '" + item[0] + "'", string.Format(" statID = '{0}',StatusUp ='{1}',potential ='{2}'", item[0], item[1], player.Potential)));
				}
			}
			text = "";
			if (player.EqData != null)
			{
				foreach (KeyValuePair<byte, uint[]> eqDatum in player.EqData)
				{
					ExecuteNonQuery(string.Format("UPDATE inventory SET {0} where {1};", string.Format("itemID = '{0}', dmg = '{1}', qty = '{2}', pos = '{3}', socketID = '{4}', bombID = '{5}', sewID = '{6}', forge = '{7}'", eqDatum.Value[0], eqDatum.Value[1], eqDatum.Value[2], eqDatum.Value[3], eqDatum.Value[4], eqDatum.Value[5], eqDatum.Value[6], eqDatum.Value[7]), "charID ='" + charID + "' AND storID ='1' AND invIdx = '" + eqDatum.Key + "'"));
				}
			}
			try
			{
				ExecuteNonQuery("DELETE FROM inventory where charID ='" + charID + "' AND storID ='2';");
				if (player.Storage != null && player.Storage.InventoryDBData != null)
				{
					foreach (KeyValuePair<byte, uint[]> inventoryDBDatum2 in player.Storage.InventoryDBData)
					{
						if (inventoryDBDatum2.Value[0] != 0)
						{
							ExecuteNonQuery(string.Format("INSERT INTO inventory (invIdx,charID,storID,itemID,dmg,qty,pos,socketID,bombID,sewID,forge) VALUES('{0}','{1}','2','{2}','{3}','{4}','{5}','{6}','{7}','{8}','{9}');", inventoryDBDatum2.Key, charID, inventoryDBDatum2.Value[0], inventoryDBDatum2.Value[1], inventoryDBDatum2.Value[2], inventoryDBDatum2.Value[3], inventoryDBDatum2.Value[4], inventoryDBDatum2.Value[5], inventoryDBDatum2.Value[6], inventoryDBDatum2.Value[7]));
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
			ExecuteNonQuery(string.Format("UPDATE charactersExtData SET {0} where charID = '" + charID + "';", string.Format(" Settings = '{0}', Friends = '{1}', Guild = '{2}', Mail = '{3}'", player.Settings.ToString(), "", "0", "")));
			return true;
		}

		public void UpdatePosition(uint charID, ushort mapID, ushort x, ushort y)
		{
			try
			{
				ExecuteNonQuery(string.Format("UPDATE characters SET location_map = '{0}', location_x = '{1}', location_y = '{2}' WHERE charID = '{3}'", mapID, x, y, charID));
			}
			catch (Exception ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "UpdatePosition", "d:\\Wonderland-Private-Server-Develop\\wlo.pserver.core\\DataBase\\CharacterDataBase.cs", 1295));
			}
		}

		public void SendOnlineCharacters(Player src)
		{
			PacketBuilder packetBuilder = new PacketBuilder();
			packetBuilder.Begin(null);
			foreach (Type item in from c in Assembly.GetExecutingAssembly().GetTypes()
				where c.IsClass && c.IsSubclassOf(typeof(GmBot))
				select c)
			{
				GmBot gmBot = Activator.CreateInstance(item) as GmBot;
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
				packetBuilder.Add(sendPacket);
			}
			foreach (Character value in Characters_Online.Values)
			{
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
				packetBuilder.Add(sendPacket);
			}
			src.Send(packetBuilder.End());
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
