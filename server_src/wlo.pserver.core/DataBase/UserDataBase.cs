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

		public VerifyPassType PassVerification;

		private List<User> GOnlineUsers;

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
			if (user == 0)
			{
				return false;
			}
			string key = "";
			switch (slot)
			{
			case 1:
				key = CharacterID1_Ref;
				break;
			case 2:
				key = CharacterID2_Ref;
				break;
			}
			Dictionary<string, string> dictionary = new Dictionary<string, string>();
			dictionary.Add(key, id.ToString());
			return true;
		}

		public bool GetUserData(string user, string pass, out uint userID, out string[] userData)
		{
			userID = 0u;
			userData = null;
			DataRow[] array = new DataRow[0];
			DataTable dataTable = GetDataTable("SELECT * FROM " + TableName + " WHERE " + Username_Ref + " = @id", new DbParam("@id", user));
			if (dataTable.Rows.Count > 0)
			{
				array = new DataRow[dataTable.Rows.Count];
				dataTable.Rows.CopyTo(array, 0);
				switch (PassVerification)
				{
				case VerifyPassType.None:
					if (VerifyPassword(pass, array[0][Password_Ref].ToString()))
					{
						string text = "";
						if (array[0][Char_Delete_Code_Ref] != DBNull.Value)
						{
							text = array[0][Char_Delete_Code_Ref].ToString();
						}
						uint.TryParse(array[0][DataBaseID_Ref].ToString(), out userID);
						userData = new string[3]
						{
							array[0][Username_Ref].ToString(),
							text,
							(array[0][IM_Ref].ToString() == "") ? "0" : array[0][IM_Ref].ToString()
						};
						return true;
					}
					break;
				case VerifyPassType.IPBoard_3x:
					if (VerifySaltedPassword(pass, array[0]["members_pass_salt"].ToString(), array[0][Password_Ref].ToString()))
					{
						string text = "";
						if (array[0][Char_Delete_Code_Ref] != DBNull.Value)
						{
							text = array[0][Char_Delete_Code_Ref].ToString();
						}
						uint.TryParse(array[0][DataBaseID_Ref].ToString(), out userID);
						userData = new string[3]
						{
							array[0][Username_Ref].ToString(),
							text,
							(array[0][IM_Ref].ToString() == "") ? "0" : array[0][IM_Ref].ToString()
						};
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
			DataRow[] array = new DataRow[0];
			try
			{
				dataTable = GetDataTable("SELECT * FROM " + TableName + " where " + DataBaseID_Ref + " = '" + user + "'");
			}
			catch (MySqlException ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "GetIMPoints", "d:\\Wonderland-Private-Server-Develop\\wlo.pserver.core\\DataBase\\UserDataBase.cs", 138));
				return 0;
			}
			if (dataTable.Rows.Count > 0)
			{
				array = new DataRow[dataTable.Rows.Count];
				dataTable.Rows.CopyTo(array, 0);
				return int.Parse(array[0][IM_Ref].ToString());
			}
			return 0;
		}

		public bool UpdateUser(uint user, string delete = null, object im = null, object char1 = null, object char2 = null)
		{
			if (user == 0)
			{
				return false;
			}
			Dictionary<string, string> dictionary = new Dictionary<string, string>();
			if (delete != null)
			{
				dictionary.Add(Char_Delete_Code_Ref, delete);
			}
			if (im != null)
			{
				dictionary.Add(IM_Ref, im.ToString());
			}
			if (char1 != null)
			{
				dictionary.Add(CharacterID1_Ref, char1.ToString());
			}
			if (char2 != null)
			{
				dictionary.Add(CharacterID2_Ref, char2.ToString());
			}
			return true;
		}

		public bool OnLogin(User usr)
		{
			return true;
		}

		public void OnLogOff(User usr)
		{
		}
	}
}
