using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Data.SQLite;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using MySql.Data.MySqlClient;

namespace RCLibrary.Core
{
	public class DataBase
	{
		private readonly object mlock = new object();

		private MySqlConnection mysqladptcnn;

		private MySqlDataAdapter mysqldbAdpter;

		protected DataBaseTypes ServType = DataBaseTypes.MySQl;

		protected string DBFile = "";

		protected string User = "wlodbadmin";

		protected string Pass = "0penf1r3";

		protected string DB = "wlo";

		protected string Port = "3306";

		protected string ServerIP = "127.0.0.1";

		private string Connection_String
		{
			get
			{
				if (ServType == DataBaseTypes.MySQl)
				{
					return string.Format("Server = {0}; Port = {1}; Database = {2}; Uid = {3}; Pwd = {4}", ServerIP, Port, DB, User, Pass);
				}
				if (ServType == DataBaseTypes.Sqlite)
				{
					return string.Format("Data Source={0};Version=3;", DBFile);
				}
				if (ServType == DataBaseTypes.SQl)
				{
					return string.Format("Server={0};Database={1};User Id={2};Password={3};", ServerIP, DB, User, Pass);
				}
				return "";
			}
		}

		public DataBase()
		{
			try
			{
				string text = "";
				if (!File.Exists("database.override.txt"))
				{
					return;
				}
				using (StreamReader streamReader = new StreamReader("database.override.txt"))
				{
					while ((text = streamReader.ReadLine()) != null)
					{
						switch (text.Split('|')[0])
						{
						case "Type":
							ServType = (DataBaseTypes)byte.Parse(text.Split('|')[1]);
							break;
						case "User":
							User = text.Split('|')[1];
							break;
						case "Pass":
							Pass = text.Split('|')[1];
							break;
						case "DB":
							DB = text.Split('|')[1];
							break;
						case "Port":
							Port = text.Split('|')[1];
							break;
						case "IP":
							ServerIP = text.Split('|')[1];
							break;
						case "File":
							DBFile = text.Split('|')[1];
							break;
						}
					}
				}
			}
			catch
			{
			}
		}

		~DataBase()
		{
			try
			{
				if (mysqladptcnn != null)
				{
					mysqladptcnn.Close();
				}
			}
			catch
			{
			}
		}

		public bool TestConnection()
		{
			switch (ServType)
			{
			case DataBaseTypes.Sqlite:
			{
				SQLiteConnection sQLiteConnection = new SQLiteConnection(Connection_String);
				try
				{
					sQLiteConnection.Open();
					sQLiteConnection.Close();
					return true;
				}
				catch (Exception)
				{
					sQLiteConnection.Close();
				}
				break;
			}
			case DataBaseTypes.MySQl:
			{
				MySqlConnection mySqlConnection = new MySqlConnection(Connection_String);
				try
				{
					mySqlConnection.Open();
					mySqlConnection.Close();
					return true;
				}
				catch (Exception)
				{
					mySqlConnection.Close();
				}
				break;
			}
			}
			return false;
		}

		public void Dispose()
		{
			if (mysqldbAdpter != null)
			{
				mysqldbAdpter.Dispose();
			}
			if (mysqladptcnn == null)
			{
				return;
			}
			try
			{
				if (mysqladptcnn != null)
				{
					mysqladptcnn.Close();
				}
			}
			catch
			{
			}
		}

		public bool InitializeMysqlAdapter(string selectquery)
		{
			try
			{
				mysqladptcnn = new MySqlConnection(string.Format("Server = {0}; Port = {1}; Database = {2}; Uid = {3}; Pwd = {4}", ServerIP, Port, DB, User, Pass));
				mysqldbAdpter = new MySqlDataAdapter(selectquery, mysqladptcnn);
				mysqladptcnn.Open();
				MySqlCommandBuilder mySqlCommandBuilder = new MySqlCommandBuilder(mysqldbAdpter);
				mysqldbAdpter.DeleteCommand = mySqlCommandBuilder.GetDeleteCommand();
				mysqldbAdpter.UpdateCommand = mySqlCommandBuilder.GetUpdateCommand();
				mysqldbAdpter.InsertCommand = mySqlCommandBuilder.GetInsertCommand();
				return true;
			}
			catch (Exception ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "InitializeMysqlAdapter", "C:\\Users\\Rommel JR\\Dropbox\\Wonderland Online Dev Group\\Pserver Core\\CServer\\RCLibrary\\Database\\Database.cs", 205));
			}
			return false;
		}

		public int Refresh(ref DataSet src)
		{
			try
			{
				src.Clear();
				return mysqldbAdpter.Fill(src);
			}
			catch (Exception ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "Refresh", "C:\\Users\\Rommel JR\\Dropbox\\Wonderland Online Dev Group\\Pserver Core\\CServer\\RCLibrary\\Database\\Database.cs", 216));
			}
			return 0;
		}

		public int Refresh(ref DataSet src, string table)
		{
			try
			{
				src.Clear();
				return mysqldbAdpter.Fill(src, table);
			}
			catch (Exception ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "Refresh", "C:\\Users\\Rommel JR\\Dropbox\\Wonderland Online Dev Group\\Pserver Core\\CServer\\RCLibrary\\Database\\Database.cs", 226));
			}
			return 0;
		}

		public async Task<DataSet> RefreshAsync()
		{
			DataSet t = new DataSet();
			await mysqldbAdpter.FillAsync(t);
			return t;
		}

		public int Update(DataSet src)
		{
			try
			{
				return mysqldbAdpter.Update(src);
			}
			catch (Exception ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "Update", "C:\\Users\\Rommel JR\\Dropbox\\Wonderland Online Dev Group\\Pserver Core\\CServer\\RCLibrary\\Database\\Database.cs", 241));
			}
			return 0;
		}

		public int Update(DataTable src)
		{
			try
			{
				return mysqldbAdpter.Update(src);
			}
			catch
			{
			}
			return 0;
		}

		public DataTable GetDataTable(string query, params DbParam[] parameters)
		{
			DataTable dataTable = null;
			try
			{
				switch (ServType)
				{
				case DataBaseTypes.Sqlite:
				{
					SQLiteConnection sQLiteConnection = new SQLiteConnection(Connection_String);
					try
					{
						sQLiteConnection.Open();
						SQLiteCommand sQLiteCommand = new SQLiteCommand(sQLiteConnection);
						sQLiteCommand.CommandText = query;
						for (int j = 0; j < parameters.Length; j++)
						{
							DbParam dbParam2 = parameters[j];
							sQLiteCommand.Parameters.AddWithValue(dbParam2.identifier, dbParam2.value);
						}
						SQLiteDataReader sQLiteDataReader = sQLiteCommand.ExecuteReader();
						dataTable = new DataTable();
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
				case DataBaseTypes.MySQl:
				{
					MySqlConnection mySqlConnection = new MySqlConnection(Connection_String);
					try
					{
						mySqlConnection.Open();
						MySqlCommand mySqlCommand = new MySqlCommand(query, mySqlConnection);
						if (parameters != null)
						{
							for (int i = 0; i < parameters.Length; i++)
							{
								DbParam dbParam = parameters[i];
								mySqlCommand.Parameters.AddWithValue(dbParam.identifier, dbParam.value);
							}
						}
						MySqlDataReader mySqlDataReader = mySqlCommand.ExecuteReader();
						dataTable = new DataTable();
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
			}
			catch (Exception ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "GetDataTable", "C:\\Users\\Rommel JR\\Dropbox\\Wonderland Online Dev Group\\Pserver Core\\CServer\\RCLibrary\\Database\\Database.cs", 319));
				dataTable = new DataTable();
			}
			return dataTable;
		}

		public int ExecuteNonQuery(string sql, params DbParam[] parameters)
		{
			int result = 0;
			switch (ServType)
			{
			case DataBaseTypes.Sqlite:
			{
				SQLiteConnection sQLiteConnection = new SQLiteConnection(Connection_String);
				sQLiteConnection.Open();
				SQLiteCommand sQLiteCommand = new SQLiteCommand(sQLiteConnection);
				sQLiteCommand.CommandText = sql;
				if (parameters != null)
				{
					for (int j = 0; j < parameters.Length; j++)
					{
						DbParam dbParam2 = parameters[j];
						sQLiteCommand.Parameters.AddWithValue(dbParam2.identifier, dbParam2.value);
					}
				}
				result = sQLiteCommand.ExecuteNonQuery();
				sQLiteConnection.Close();
				break;
			}
			case DataBaseTypes.MySQl:
			{
				MySqlConnection mySqlConnection = new MySqlConnection(Connection_String);
				mySqlConnection.Open();
				MySqlCommand mySqlCommand = new MySqlCommand(sql, mySqlConnection);
				if (parameters != null)
				{
					for (int i = 0; i < parameters.Length; i++)
					{
						DbParam dbParam = parameters[i];
						mySqlCommand.Parameters.AddWithValue(dbParam.identifier, dbParam.value);
					}
				}
				DebugSystem.Write(DebugItemType.DataBase_Heavy, "Running MYSQL DB Query: " + mySqlCommand.CommandText);
				result = mySqlCommand.ExecuteNonQuery();
				mySqlConnection.Close();
				break;
			}
			}
			return result;
		}

		public int ExecuteNonQuery(string sql)
		{
			int result = 0;
			switch (ServType)
			{
			case DataBaseTypes.Sqlite:
			{
				SQLiteConnection sQLiteConnection = new SQLiteConnection(Connection_String);
				sQLiteConnection.Open();
				SQLiteCommand sQLiteCommand = new SQLiteCommand(sQLiteConnection);
				sQLiteCommand.CommandText = sql;
				result = sQLiteCommand.ExecuteNonQuery();
				sQLiteConnection.Close();
				break;
			}
			case DataBaseTypes.MySQl:
			{
				MySqlConnection mySqlConnection = new MySqlConnection(Connection_String);
				mySqlConnection.Open();
				MySqlCommand mySqlCommand = new MySqlCommand(sql, mySqlConnection);
				DebugSystem.Write(DebugItemType.DataBase_Heavy, "Running MYSQL DB Query: " + mySqlCommand.CommandText);
				result = mySqlCommand.ExecuteNonQuery();
				mySqlConnection.Close();
				break;
			}
			}
			return result;
		}

		public int ExecuteNonQuery(DbCommand command)
		{
			int result = 0;
			switch (ServType)
			{
			case DataBaseTypes.Sqlite:
			{
				SQLiteConnection sQLiteConnection = new SQLiteConnection(Connection_String);
				sQLiteConnection.Open();
				command.Connection = sQLiteConnection;
				result = command.ExecuteNonQuery();
				sQLiteConnection.Close();
				break;
			}
			case DataBaseTypes.MySQl:
			{
				MySqlConnection mySqlConnection = new MySqlConnection(Connection_String);
				mySqlConnection.Open();
				command.Connection = mySqlConnection;
				DebugSystem.Write(DebugItemType.DataBase_Heavy, "Running MYSQL DB Query: " + command.CommandText);
				result = command.ExecuteNonQuery();
				mySqlConnection.Close();
				break;
			}
			}
			return result;
		}

		public string ExecuteScalar(string sql)
		{
			switch (ServType)
			{
			case DataBaseTypes.Sqlite:
			{
				SQLiteConnection sQLiteConnection = new SQLiteConnection(DBFile);
				sQLiteConnection.Open();
				SQLiteCommand sQLiteCommand = new SQLiteCommand(sQLiteConnection);
				sQLiteCommand.CommandText = sql;
				object obj2 = sQLiteCommand.ExecuteScalar();
				sQLiteConnection.Close();
				if (obj2 != null)
				{
					return obj2.ToString();
				}
				break;
			}
			case DataBaseTypes.MySQl:
			{
				MySqlConnection mySqlConnection = new MySqlConnection(Connection_String);
				mySqlConnection.Open();
				MySqlCommand mySqlCommand = new MySqlCommand(sql, mySqlConnection);
				object obj = mySqlCommand.ExecuteScalar();
				mySqlConnection.Close();
				if (obj != null)
				{
					return obj.ToString();
				}
				break;
			}
			}
			return "";
		}

		public void Update(string tableName, Dictionary<string, object> data, string where, params DbParam[] parameters)
		{
			lock (mlock)
			{
				string text = "";
				if (data.Count >= 1)
				{
					foreach (KeyValuePair<string, object> datum in data)
					{
						try
						{
							text += string.Format(" {0} = '{1}',", datum.Key.ToString(), datum.Value.ToString());
						}
						catch (Exception ex)
						{
							DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "Update", "C:\\Users\\Rommel JR\\Dropbox\\Wonderland Online Dev Group\\Pserver Core\\CServer\\RCLibrary\\Database\\Database.cs", 495));
						}
					}
					text = text.Substring(0, text.Length - 1);
				}
				ExecuteNonQuery(string.Format("update {0} set {1} where {2};", tableName, text, where), parameters);
			}
		}

		public void Update(string sql, params DbParam[] parameters)
		{
			lock (mlock)
			{
				ExecuteNonQuery(sql, parameters);
			}
		}

		public void Delete(string tableName, string where, KeyValuePair<string, string>[] parameters = null)
		{
			lock (mlock)
			{
				ExecuteNonQuery(string.Format("delete from {0} where {1};", tableName, where, parameters));
			}
		}

		public void Insert(string tableName, Dictionary<string, object> data)
		{
			lock (mlock)
			{
				string text = "";
				string text2 = "";
				foreach (KeyValuePair<string, object> datum in data)
				{
					text += string.Format(" {0},", datum.Key.ToString());
					text2 += string.Format(" '{0}',", datum.Value);
				}
				text = text.Substring(0, text.Length - 1);
				text2 = text2.Substring(0, text2.Length - 1);
				ExecuteNonQuery(string.Format("insert into {0}({1}) values({2});", tableName, text, text2));
			}
		}

		public void PreparedQuery(string query, List<CMDParameter[]> prepparams)
		{
			lock (mlock)
			{
				switch (ServType)
				{
				case DataBaseTypes.Sqlite:
				{
					SQLiteConnection sQLiteConnection = new SQLiteConnection(Connection_String);
					sQLiteConnection.Open();
					SQLiteCommand sQLiteCommand = new SQLiteCommand(sQLiteConnection);
					sQLiteCommand.CommandText = query;
					for (int l = 0; l < prepparams.Count; l++)
					{
						if (l == 0)
						{
							for (int m = 0; m < prepparams[l].Count(); m++)
							{
								MySqlParameter mySqlParameter2 = new MySqlParameter(prepparams[l][m].identifier, (MySqlDbType)prepparams[l][m].DBType, prepparams[l][m].size);
								mySqlParameter2.Value = prepparams[l][m].value;
								sQLiteCommand.Parameters.Add(mySqlParameter2);
							}
							sQLiteCommand.Prepare();
							sQLiteCommand.ExecuteNonQuery();
						}
						else
						{
							for (int n = 0; n < prepparams[l].Count(); n++)
							{
								sQLiteCommand.Parameters[prepparams[l][n].identifier].Value = prepparams[l][n].value;
							}
							sQLiteCommand.ExecuteNonQuery();
						}
					}
					sQLiteConnection.Close();
					break;
				}
				case DataBaseTypes.MySQl:
				{
					MySqlConnection mySqlConnection = new MySqlConnection(Connection_String);
					mySqlConnection.Open();
					MySqlCommand mySqlCommand = new MySqlCommand(query, mySqlConnection);
					for (int i = 0; i < prepparams.Count; i++)
					{
						if (i == 0)
						{
							for (int j = 0; j < prepparams[i].Count(); j++)
							{
								MySqlParameter mySqlParameter = new MySqlParameter(prepparams[i][j].identifier, (MySqlDbType)prepparams[i][j].DBType, prepparams[i][j].size);
								mySqlParameter.Value = prepparams[i][j].value;
								mySqlCommand.Parameters.Add(mySqlParameter);
							}
							mySqlCommand.Prepare();
							mySqlCommand.ExecuteNonQuery();
						}
						else
						{
							for (int k = 0; k < prepparams[i].Count(); k++)
							{
								mySqlCommand.Parameters[prepparams[i][k].identifier].Value = prepparams[i][k].value;
							}
							DebugSystem.Write(DebugItemType.DataBase_Heavy, "Running MYSQL DB Query: " + mySqlCommand.CommandText);
							mySqlCommand.ExecuteNonQuery();
						}
					}
					mySqlConnection.Close();
					break;
				}
				}
			}
		}

		public bool ClearDB()
		{
			lock (mlock)
			{
				DataTable dataTable = new DataTable();
				switch (ServType)
				{
				case DataBaseTypes.Sqlite:
					try
					{
						dataTable = GetDataTable("select NAME from SQLITE_MASTER where type='table' order by NAME;");
					}
					catch (Exception)
					{
						return false;
					}
					break;
				}
				if (dataTable == null)
				{
					return false;
				}
				foreach (DataRow row in dataTable.Rows)
				{
					ClearTable(row["NAME"].ToString());
				}
				return true;
			}
		}

		public bool ClearTable(string table)
		{
			lock (mlock)
			{
				try
				{
					ExecuteNonQuery(string.Format("delete from {0};", table));
					return true;
				}
				catch (Exception)
				{
					return false;
				}
			}
		}

		public virtual bool VerifyPassword(string check, string with)
		{
			return check == with;
		}

		public virtual bool VerifySaltedPassword(string password, string salt, string with)
		{
			return false;
		}

		public string hashMD5(string wert)
		{
			byte[] bytes = Encoding.UTF8.GetBytes(wert);
			byte[] array = MD5.Create().ComputeHash(bytes);
			return BitConverter.ToString(array).Replace("-", "").ToLower();
		}
	}
}
