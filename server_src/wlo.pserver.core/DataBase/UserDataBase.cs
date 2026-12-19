using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using Game;
using Game.Code;
using MySql.Data.MySqlClient;
using RCLibrary.Core;

namespace DataBase
{
	public sealed class UserDataBase : RCLibrary.Core.DataBase
	{
		private readonly object mylock = new object();

		public string TableName = "user";

		public string Username_Ref = "username";

		public string Password_Ref = "password";

		public string DataBaseID_Ref = "userID";

		public string CharacterID1_Ref = "character1ID";

		public string CharacterID2_Ref = "character2ID";

		public string IM_Ref = "IM";

		public string Char_Delete_Code_Ref = "char_delete_code";

		public string GMlvl_Ref = "gm";

		private static readonly string[] GMlvlColumnCandidates = new string[]
		{
			"gmlvl",
			"gm",
			"gm_lvl",
			"gm_level",
			"gmlevel"
		};

		public VerifyPassType PassVerification;

		private List<User> GOnlineUsers = new List<User>();

		private bool shutdown = false;

		public int Count()
		{
			return GOnlineUsers.Count;
		}

		public bool isLoggedin(string user)
		{
			bool flag = GOnlineUsers.Count((User c) => c.UserName == user) > 0;
			DebugSystem.Write(DebugItemType.Info_Heavy, "Checking if User '{0}' is Online... [Resp]: {1}", DebugItemType.Info_Heavy, user, flag);
			return flag;
		}

		public override bool VerifyPassword(string check, string with)
		{
			return base.VerifyPassword(check, with);
		}

		public override bool VerifySaltedPassword(string password, string salt, string with)
		{
			return hashMD5(hashMD5(salt) + hashMD5(password)) == with;
		}

		public bool Update_Player_ID(uint user, uint id, byte slot)
		{
			if (user == 0 || (slot != 1 && slot != 2))
			{
				return false;
			}
			string col = (slot == 1) ? CharacterID1_Ref : CharacterID2_Ref;
			try
			{
				string sql = string.Format("UPDATE {0} SET {1} = @cid WHERE {2} = @uid", TableName, col, DataBaseID_Ref);
				ExecuteNonQuery(sql, new DbParam("@cid", id), new DbParam("@uid", user));
				return true;
			}
			catch (Exception ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "Update_Player_ID", "UserDataBase.cs", 76));
				return false;
			}
		}

		public bool GetUserData(string user, string pass, out uint userID, out string[] userData)
		{
			userID = 0u;
			userData = null;
			if (string.IsNullOrWhiteSpace(user) || string.IsNullOrEmpty(pass))
			{
				return false;
			}
			string normUser = user.Trim().ToLowerInvariant();
			if (normUser.Length == 0)
			{
				return false;
			}

			DataTable dataTable;
			lock (mylock)
			{
				dataTable = GetDataTable("SELECT * FROM " + TableName + " WHERE LOWER(" + Username_Ref + ") = @id", new DbParam("@id", normUser));
				if ((dataTable == null || dataTable.Rows.Count == 0) && PassVerification == VerifyPassType.None)
				{
					try
					{
						string sqlIns = string.Format(
							"INSERT INTO {0} ({1}, {2}, {3}, {4}, {5}, {6}) VALUES (@u, @p, '0', @del, 0, 0);",
							TableName, Username_Ref, Password_Ref, IM_Ref, Char_Delete_Code_Ref, CharacterID1_Ref, CharacterID2_Ref);
						ExecuteNonQuery(sqlIns,
							new DbParam("@u", normUser),
							new DbParam("@p", pass),
							new DbParam("@del", pass));
						dataTable = GetDataTable("SELECT * FROM " + TableName + " WHERE LOWER(" + Username_Ref + ") = @id", new DbParam("@id", normUser));
						DebugSystem.Write(DebugItemType.Info_Heavy, "Auto-registered new account '{0}'", DebugItemType.Info_Heavy, normUser);
					}
					catch (Exception ex)
					{
						DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "GetUserData(AutoRegister)", "UserDataBase.cs", 104));
						return false;
					}
				}
			}

			if (dataTable != null && dataTable.Rows.Count > 0)
			{
				DataRow[] array = new DataRow[dataTable.Rows.Count];
				dataTable.Rows.CopyTo(array, 0);
				switch (PassVerification)
				{
				case VerifyPassType.None:
					if (VerifyPassword(pass, array[0][Password_Ref].ToString()))
					{
						ExtractUserRowData(array[0], out userID, out userData);
						return true;
					}
					break;
				case VerifyPassType.IPBoard_3x:
					if (VerifySaltedPassword(pass, array[0]["members_pass_salt"].ToString(), array[0][Password_Ref].ToString()))
					{
						ExtractUserRowData(array[0], out userID, out userData);
						return true;
					}
					break;
				}
			}
			userID = 0u;
			userData = null;
			return false;
		}

		public int GetIMPoints(uint user)
		{
			DataTable dataTable = null;
			try
			{
				dataTable = GetDataTable("SELECT " + IM_Ref + " FROM " + TableName + " WHERE " + DataBaseID_Ref + " = @uid", new DbParam("@uid", user));
			}
			catch (Exception ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "GetIMPoints", "UserDataBase.cs", 145));
				return 0;
			}
			if (dataTable != null && dataTable.Rows.Count > 0)
			{
				int val = 0;
				if (dataTable.Rows[0][IM_Ref] != DBNull.Value)
				{
					int.TryParse(dataTable.Rows[0][IM_Ref].ToString(), out val);
				}
				return val;
			}
			return 0;
		}

		public bool UpdateUser(uint user, string delete = null, object im = null, object char1 = null, object char2 = null)
		{
			if (user == 0)
			{
				return false;
			}
			List<string> sets = new List<string>();
			List<DbParam> ps = new List<DbParam>();
			if (delete != null)
			{
				sets.Add(Char_Delete_Code_Ref + " = @del");
				ps.Add(new DbParam("@del", delete));
			}
			if (im != null)
			{
				sets.Add(IM_Ref + " = @im");
				ps.Add(new DbParam("@im", im));
			}
			if (char1 != null)
			{
				sets.Add(CharacterID1_Ref + " = @c1");
				ps.Add(new DbParam("@c1", char1));
			}
			if (char2 != null)
			{
				sets.Add(CharacterID2_Ref + " = @c2");
				ps.Add(new DbParam("@c2", char2));
			}
			if (sets.Count == 0)
			{
				return true;
			}
			try
			{
				ps.Add(new DbParam("@uid", user));
				string sql = string.Format("UPDATE {0} SET {1} WHERE {2} = @uid", TableName, string.Join(", ", sets.ToArray()), DataBaseID_Ref);
				ExecuteNonQuery(sql, ps.ToArray());
				return true;
			}
			catch (Exception ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "UpdateUser", "UserDataBase.cs", 190));
				return false;
			}
		}

		private void ExtractUserRowData(DataRow row, out uint userID, out string[] userData)
		{
			userID = 0u;
			string text = "";
			if (row.Table.Columns.Contains(Char_Delete_Code_Ref) && row[Char_Delete_Code_Ref] != DBNull.Value)
			{
				text = row[Char_Delete_Code_Ref].ToString();
			}
			string imText = "0";
			if (row.Table.Columns.Contains(IM_Ref) && row[IM_Ref] != DBNull.Value)
			{
				string rawIm = row[IM_Ref].ToString();
				if (!string.IsNullOrEmpty(rawIm))
				{
					imText = rawIm;
				}
			}
			int gmLvl = ReadGMlvlFromRow(row, GMlvl_Ref);
			uint.TryParse(row[DataBaseID_Ref].ToString(), out userID);
			userData = new string[4]
			{
				row[Username_Ref].ToString(),
				text,
				imText,
				gmLvl.ToString()
			};
		}

		public static int ReadGMlvlFromRow(DataRow row, string preferredColumn = null)
		{
			if (row == null || row.Table == null)
			{
				return 0;
			}
			DataColumnCollection cols = row.Table.Columns;
			string matchedCol = null;
			if (!string.IsNullOrEmpty(preferredColumn) && cols.Contains(preferredColumn))
			{
				matchedCol = preferredColumn;
			}
			else
			{
				for (int i = 0; i < GMlvlColumnCandidates.Length; i++)
				{
					if (cols.Contains(GMlvlColumnCandidates[i]))
					{
						matchedCol = GMlvlColumnCandidates[i];
						break;
					}
				}
			}
			if (matchedCol == null)
			{
				return 0;
			}
			object raw = row[matchedCol];
			if (raw == null || raw == DBNull.Value)
			{
				return 0;
			}
			if (raw is bool)
			{
				return ((bool)raw) ? 1 : 0;
			}
			int parsed = 0;
			if (int.TryParse(raw.ToString().Trim(), out parsed))
			{
				return (parsed < 0) ? 0 : parsed;
			}
			return 0;
		}

		public int GetGMlvl(uint user)
		{
			if (user == 0u)
			{
				return 0;
			}
			DataTable dataTable = null;
			try
			{
				dataTable = GetDataTable("SELECT * FROM " + TableName + " WHERE " + DataBaseID_Ref + " = @uid", new DbParam("@uid", user));
			}
			catch (Exception ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "GetGMlvl", "UserDataBase.cs", 282));
				return 0;
			}
			if (dataTable != null && dataTable.Rows.Count > 0)
			{
				return ReadGMlvlFromRow(dataTable.Rows[0], GMlvl_Ref);
			}
			return 0;
		}

		public int LoadUserGMlvl(User usr)
		{
			if (usr == null)
			{
				return 0;
			}
			if (usr.DataBaseID == 0u)
			{
				usr.GMlvl = 0;
				return 0;
			}
			int lvl = GetGMlvl(usr.DataBaseID);
			usr.GMlvl = lvl;
			return lvl;
		}

		public static void PopulateUser(User usr, uint userID, string[] userData)
		{
			if (usr == null)
			{
				return;
			}
			usr.DataBaseID = userID;
			if (userData == null)
			{
				usr.GMlvl = 0;
				return;
			}
			if (userData.Length > 0)
			{
				usr.UserName = userData[0] ?? "";
			}
			if (userData.Length > 1)
			{
				usr.Cipher = userData[1] ?? "";
			}
			int imVal = 0;
			if (userData.Length > 2 && !string.IsNullOrEmpty(userData[2]))
			{
				int.TryParse(userData[2], out imVal);
			}
			usr.IM = imVal;
			int gmVal = 0;
			if (userData.Length > 3 && !string.IsNullOrEmpty(userData[3]))
			{
				int.TryParse(userData[3], out gmVal);
			}
			usr.GMlvl = (gmVal < 0) ? 0 : gmVal;
		}

		public bool OnLogin(User usr)
		{
			LoadUserGMlvl(usr);
			return true;
		}

		public void OnLogOff(User usr)
		{
		}
	}
}
