using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SQLite;
using System.IO;
using MySql.Data.MySqlClient;

namespace DBConnector
{
	public sealed class DBOAuth : IDBConnector
	{
		private DataSet CharDB = new DataSet();

		private readonly DBType ServType = DBType.Sqlite;

		private readonly string User = "";

		private readonly string Pass = "";

		private readonly string DataBase = "";

		private readonly string Port = "";

		private readonly string ServerIP = "";

		private readonly string FileLocation = "C:\\PServerFiles\\WonderlandPServer.s3db";

		private readonly string OverrideFile = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData) + "\\PServer\\Config.database.txt";

		public DBType TypeofDB
		{
			get
			{
				return ServType;
			}
		}

		private string Connection_String
		{
			get
			{
				if (ServType == DBType.MySQl)
				{
					return string.Format("Server = {0}; Port = {1}; Database = {2}; Uid = {3}; Pwd = {4}", ServerIP, Port, DataBase, User, Pass);
				}
				if (ServType == DBType.Sqlite)
				{
					return string.Format("Data Source={0};Version=3;", FileLocation);
				}
				if (ServType == DBType.SQl)
				{
					return string.Format("Server={0};Database={1};User Id={2};Password={3};", ServerIP, DataBase, User, Pass);
				}
				return "";
			}
		}

		public DBOAuth()
		{
			if (!File.Exists(OverrideFile))
			{
				return;
			}
			try
			{
				string text = "";
				using (StreamReader streamReader = new StreamReader(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData) + "\\PServer\\Config.database.txt"))
				{
					while ((text = streamReader.ReadLine()) != null)
					{
						switch (text.Split('|')[0])
						{
						case "Type":
							ServType = (DBType)byte.Parse(text.Split('|')[1]);
							break;
						case "User":
							User = text.Split('|')[1];
							break;
						case "Pass":
							Pass = text.Split('|')[1];
							break;
						case "DB":
							DataBase = text.Split('|')[1];
							break;
						case "Port":
							Port = text.Split('|')[1];
							break;
						case "IP":
							ServerIP = text.Split('|')[1];
							break;
						case "File":
							FileLocation = text.Split('|')[1];
							break;
						}
					}
				}
			}
			catch
			{
			}
		}

		public bool VerifyConnection()
		{
			switch (ServType)
			{
			case DBType.Sqlite:
				if (File.Exists(FileLocation))
				{
					SQLiteConnection sQLiteConnection = new SQLiteConnection(Connection_String);
					sQLiteConnection.Open();
					sQLiteConnection.Close();
					return true;
				}
				break;
			case DBType.MySQl:
				try
				{
					MySqlConnection mySqlConnection = new MySqlConnection(Connection_String);
					mySqlConnection.Open();
					mySqlConnection.Close();
					return true;
				}
				catch
				{
				}
				break;
			}
			return false;
		}

		public DataTable GetDataTable(string query, KeyValuePair<string, string>[] parameters = null)
		{
			DataTable dataTable = new DataTable();
			switch (ServType)
			{
			case DBType.Sqlite:
			{
				SQLiteConnection sQLiteConnection = new SQLiteConnection(Connection_String);
				try
				{
					sQLiteConnection.Open();
					SQLiteCommand sQLiteCommand = new SQLiteCommand(sQLiteConnection);
					sQLiteCommand.CommandText = query;
					if (parameters != null)
					{
						KeyValuePair<string, string>[] array = parameters;
						for (int i = 0; i < array.Length; i++)
						{
							KeyValuePair<string, string> keyValuePair = array[i];
							sQLiteCommand.Parameters.AddWithValue(keyValuePair.Key, keyValuePair.Value);
						}
					}
					SQLiteDataReader sQLiteDataReader = sQLiteCommand.ExecuteReader();
					dataTable.Load(sQLiteDataReader);
					sQLiteDataReader.Close();
					sQLiteConnection.Close();
					return dataTable;
				}
				catch
				{
					sQLiteConnection.Close();
				}
				break;
			}
			case DBType.MySQl:
			{
				MySqlConnection mySqlConnection = new MySqlConnection(Connection_String);
				try
				{
					mySqlConnection.Open();
					MySqlCommand mySqlCommand = new MySqlCommand(query, mySqlConnection);
					if (parameters != null)
					{
						KeyValuePair<string, string>[] array = parameters;
						for (int i = 0; i < array.Length; i++)
						{
							KeyValuePair<string, string> keyValuePair = array[i];
							mySqlCommand.Parameters.AddWithValue(keyValuePair.Key, keyValuePair.Value);
						}
					}
					MySqlDataReader mySqlDataReader = mySqlCommand.ExecuteReader();
					dataTable.Load(mySqlDataReader);
					mySqlDataReader.Close();
					mySqlConnection.Close();
					return dataTable;
				}
				catch
				{
					mySqlConnection.Close();
				}
				break;
			}
			}
			return null;
		}

		public DataTable GetDataTable(string Table, string where, KeyValuePair<string, string>[] parameters = null)
		{
			DataTable dataTable = new DataTable();
			switch (ServType)
			{
			case DBType.Sqlite:
			{
				SQLiteConnection sQLiteConnection = new SQLiteConnection(Connection_String);
				try
				{
					sQLiteConnection.Open();
					SQLiteCommand sQLiteCommand = new SQLiteCommand(sQLiteConnection);
					sQLiteCommand.CommandText = string.Format("select* from {0} where {1}", Table, where);
					if (parameters != null)
					{
						KeyValuePair<string, string>[] array = parameters;
						for (int i = 0; i < array.Length; i++)
						{
							KeyValuePair<string, string> keyValuePair = array[i];
							sQLiteCommand.Parameters.AddWithValue(keyValuePair.Key, keyValuePair.Value);
						}
					}
					SQLiteDataReader sQLiteDataReader = sQLiteCommand.ExecuteReader();
					dataTable.Load(sQLiteDataReader);
					sQLiteDataReader.Close();
					sQLiteConnection.Close();
					return dataTable;
				}
				catch
				{
					sQLiteConnection.Close();
				}
				break;
			}
			case DBType.MySQl:
			{
				MySqlConnection mySqlConnection = new MySqlConnection(Connection_String);
				try
				{
					mySqlConnection.Open();
					MySqlCommand mySqlCommand = new MySqlCommand(string.Format("select* from {0} where {1}", Table, where), mySqlConnection);
					if (parameters != null)
					{
						KeyValuePair<string, string>[] array = parameters;
						for (int i = 0; i < array.Length; i++)
						{
							KeyValuePair<string, string> keyValuePair = array[i];
							mySqlCommand.Parameters.AddWithValue(keyValuePair.Key, keyValuePair.Value);
						}
					}
					MySqlDataReader mySqlDataReader = mySqlCommand.ExecuteReader();
					dataTable.Load(mySqlDataReader);
					mySqlDataReader.Close();
					mySqlConnection.Close();
					return dataTable;
				}
				catch
				{
					mySqlConnection.Close();
				}
				break;
			}
			}
			return null;
		}

		public int ExecuteNonQuery(string sql, KeyValuePair<string, string>[] parameters = null)
		{
			int result = 0;
			switch (ServType)
			{
			case DBType.Sqlite:
			{
				SQLiteConnection sQLiteConnection = new SQLiteConnection(Connection_String);
				sQLiteConnection.Open();
				SQLiteCommand sQLiteCommand = new SQLiteCommand(sQLiteConnection);
				sQLiteCommand.CommandText = sql;
				if (parameters != null)
				{
					KeyValuePair<string, string>[] array = parameters;
					for (int i = 0; i < array.Length; i++)
					{
						KeyValuePair<string, string> keyValuePair = array[i];
						sQLiteCommand.Parameters.AddWithValue(keyValuePair.Key, keyValuePair.Value);
					}
				}
				result = sQLiteCommand.ExecuteNonQuery();
				sQLiteConnection.Close();
				break;
			}
			case DBType.MySQl:
			{
				MySqlConnection mySqlConnection = new MySqlConnection(Connection_String);
				mySqlConnection.Open();
				MySqlCommand mySqlCommand = new MySqlCommand(sql, mySqlConnection);
				if (parameters != null)
				{
					KeyValuePair<string, string>[] array = parameters;
					for (int i = 0; i < array.Length; i++)
					{
						KeyValuePair<string, string> keyValuePair = array[i];
						mySqlCommand.Parameters.AddWithValue(keyValuePair.Key, keyValuePair.Value);
					}
				}
				result = mySqlCommand.ExecuteNonQuery();
				mySqlConnection.Close();
				break;
			}
			}
			return result;
		}

		public void Update(string tableName, Dictionary<string, string> data, string where, KeyValuePair<string, string>[] parameters = null)
		{
			string text = "";
			if (data.Count >= 1)
			{
				foreach (KeyValuePair<string, string> datum in data)
				{
					text += string.Format(" {0} = '{1}',", datum.Key.ToString(), datum.Value.ToString());
				}
				text = text.Substring(0, text.Length - 1);
			}
			ExecuteNonQuery(string.Format("update {0} set {1} where {2};", tableName, text, where), parameters);
		}

		public void Delete(string tableName, string where, KeyValuePair<string, string>[] parameters = null)
		{
			ExecuteNonQuery(string.Format("delete from {0} where {1};", tableName, where, parameters));
		}

		public void Insert(string tableName, Dictionary<string, string> data)
		{
			string text = "";
			string text2 = "";
			foreach (KeyValuePair<string, string> datum in data)
			{
				text += string.Format(" {0},", datum.Key.ToString());
				text2 += string.Format(" '{0}',", datum.Value);
			}
			text = text.Substring(0, text.Length - 1);
			text2 = text2.Substring(0, text2.Length - 1);
			ExecuteNonQuery(string.Format("insert into {0}({1}) values({2});", tableName, text, text2));
		}

		public bool VerifyPassword(string check, string with)
		{
			return check == with;
		}
	}
}
