using System;
using System.Collections.Generic;
using System.Data;
using Game;
using RCLibrary.Core;

namespace DataBase
{
	public sealed partial class CharacterDataBase : RCLibrary.Core.DataBase
	{
		private bool _charStateSchemaReady;
		private readonly object _charStateSchemaLock = new object();

		private void EnsureCharStateSchemaOnce()
		{
			if (_charStateSchemaReady) return;
			lock (_charStateSchemaLock)
			{
				if (_charStateSchemaReady) return;
				EnsureCharStateTable();
				_charStateSchemaReady = true;
			}
		}

		public bool SaveCharState(uint charID, string stateKey, string stateVal)
		{
			if (charID == 0 || string.IsNullOrEmpty(stateKey)) return false;
			if (stateVal == null) stateVal = string.Empty;
			try
			{
				EnsureCharStateSchemaOnce();
				bool isMy = (ServType == DataBaseTypes.MySQl);
				string sql = isMy
					? "INSERT INTO charstate (charID, stateKey, stateVal) VALUES (@cid, @k, @v) ON DUPLICATE KEY UPDATE stateVal = @v;"
					: "INSERT OR REPLACE INTO charstate (charID, stateKey, stateVal) VALUES (@cid, @k, @v);";
				ExecuteNonQuery(sql,
					new DbParam("@cid", charID),
					new DbParam("@k", stateKey),
					new DbParam("@v", stateVal));
				return true;
			}
			catch
			{
				return false;
			}
		}

		public bool DeleteCharState(uint charID, string stateKey)
		{
			if (charID == 0 || string.IsNullOrEmpty(stateKey)) return false;
			try
			{
				EnsureCharStateSchemaOnce();
				ExecuteNonQuery("DELETE FROM charstate WHERE charID = @cid AND stateKey = @k;",
					new DbParam("@cid", charID),
					new DbParam("@k", stateKey));
				return true;
			}
			catch
			{
				return false;
			}
		}

		public Dictionary<string, string> LoadCharStates(uint charID)
		{
			Dictionary<string, string> result = new Dictionary<string, string>(StringComparer.Ordinal);
			if (charID == 0) return result;
			try
			{
				EnsureCharStateSchemaOnce();
				DataTable dt = GetDataTable("SELECT stateKey, stateVal FROM charstate WHERE charID = @cid;",
					new DbParam("@cid", charID));
				if (dt != null && dt.Rows.Count > 0)
				{
					for (int i = 0; i < dt.Rows.Count; i++)
					{
						DataRow row = dt.Rows[i];
						string key = (row["stateKey"] != null && row["stateKey"] != DBNull.Value) ? row["stateKey"].ToString() : null;
						string val = (row["stateVal"] != null && row["stateVal"] != DBNull.Value) ? row["stateVal"].ToString() : string.Empty;
						if (!string.IsNullOrEmpty(key))
						{
							result[key] = val;
						}
					}
				}
			}
			catch
			{
			}
			return result;
		}

		public bool SaveSavedWarp(uint charID, ushort mapId, ushort x, ushort y)
		{
			if (charID == 0) return false;
			if (mapId == 0)
			{
				return DeleteCharState(charID, "saved_warp");
			}
			return SaveCharState(charID, "saved_warp", string.Format("{0},{1},{2}", mapId, x, y));
		}

		public void LoadSavedWarp(uint charID, Player t)
		{
			if (charID == 0 || t == null) return;
			t.SavedWarpMapId = 0;
			t.SavedWarpX = 0;
			t.SavedWarpY = 0;
			Dictionary<string, string> states = LoadCharStates(charID);
			string raw;
			if (states == null || !states.TryGetValue("saved_warp", out raw) || string.IsNullOrEmpty(raw))
			{
				return;
			}
			string[] parts = raw.Split(',');
			if (parts.Length >= 3)
			{
				ushort mapId, x, y;
				if (ushort.TryParse(parts[0], out mapId) && mapId > 0
					&& ushort.TryParse(parts[1], out x)
					&& ushort.TryParse(parts[2], out y))
				{
					t.SavedWarpMapId = mapId;
					t.SavedWarpX = x;
					t.SavedWarpY = y;
				}
			}
		}
	}
}
