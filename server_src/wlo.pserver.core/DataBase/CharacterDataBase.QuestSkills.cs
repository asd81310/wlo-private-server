using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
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
			return SaveSkill(charID, skillID, level, 0u);
		}

		public bool SaveSkill(uint charID, ushort skillID, byte level, uint exp)
		{
			if (charID == 0 || skillID == 0) return false;
			try
			{
				RunInTransaction(delegate(DbConnection conn, DbTransaction tx)
				{
					ExecuteNonQueryInTx(conn, tx, "DELETE FROM charskills WHERE charID = @cid AND skillID = @sid;",
						new DbParam("@cid", charID), new DbParam("@sid", skillID));
					if (level > 0)
					{
						ExecuteNonQueryInTx(conn, tx, "INSERT INTO charskills (charID, skillID, level, exp) VALUES(@cid, @sid, @lv, @exp);",
							new DbParam("@cid", charID), new DbParam("@sid", skillID), new DbParam("@lv", level), new DbParam("@exp", exp));
					}
				});
				return true;
			}
			catch
			{
				return false;
			}
		}

		public Dictionary<ushort, uint> LoadSkillExps(uint charID)
		{
			Dictionary<ushort, uint> result = new Dictionary<ushort, uint>();
			if (charID == 0) return result;
			try
			{
				DataTable sdt = GetDataTable("SELECT skillID, exp FROM charskills WHERE charID = @cid", new DbParam("@cid", charID));
				if (sdt != null && sdt.Rows.Count > 0)
				{
					for (int i = 0; i < sdt.Rows.Count; i++)
					{
						try
						{
							DataRow row = sdt.Rows[i];
							ushort sid;
							if (!TryGetUShort(sdt, row, "skillID", out sid) || sid == 0) continue;
							uint exp;
							TryGetUInt(sdt, row, "exp", out exp);
							result[sid] = exp;
						}
						catch
						{
						}
					}
				}
			}
			catch
			{
			}
			return result;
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
						try
						{
							DataRow row = sdt.Rows[i];
							ushort sid;
							byte lv;
							if (!TryGetUShort(sdt, row, "skillID", out sid) || sid == 0) continue;
							if (!TryGetByte(sdt, row, "level", out lv) || lv == 0) continue;
							result[sid] = lv;
						}
						catch
						{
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
				RunInTransaction(delegate(DbConnection conn, DbTransaction tx)
				{
					ExecuteNonQueryInTx(conn, tx, "DELETE FROM charquest WHERE charID = @cid AND quest_started = @qid;",
						new DbParam("@cid", charID), new DbParam("@qid", flagId));
					if (val != 0)
					{
						ExecuteNonQueryInTx(conn, tx, "INSERT INTO charquest (charID, quest_started, quest_pos) VALUES(@cid, @qid, @qpos);",
							new DbParam("@cid", charID), new DbParam("@qid", flagId), new DbParam("@qpos", val));
					}
				});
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
				RunInTransaction(delegate(DbConnection conn, DbTransaction tx)
				{
					ExecuteNonQueryInTx(conn, tx, "DELETE FROM charunlocks WHERE charID = @cid AND maploc = @map AND clickID = @click;",
						new DbParam("@cid", charID), new DbParam("@map", mapId), new DbParam("@click", clickId));
					ExecuteNonQueryInTx(conn, tx, "INSERT INTO charunlocks (charID, maploc, clickID) VALUES(@cid, @map, @click);",
						new DbParam("@cid", charID), new DbParam("@map", mapId), new DbParam("@click", clickId));
				});
			}
			catch
			{
			}
		}
	}
}
