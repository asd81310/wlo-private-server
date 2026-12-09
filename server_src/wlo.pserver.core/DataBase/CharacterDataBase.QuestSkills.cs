using System.Collections.Generic;
using System.Data;
using RCLibrary.Core;

namespace DataBase
{
	public sealed partial class CharacterDataBase : RCLibrary.Core.DataBase
	{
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
	}
}
