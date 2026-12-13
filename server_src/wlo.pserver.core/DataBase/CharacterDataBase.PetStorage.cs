using System;
using System.Data;
using System.Data.Common;
using Game;
using RCLibrary.Core;

namespace DataBase
{
	public sealed partial class CharacterDataBase : RCLibrary.Core.DataBase
	{
		public const int PetStorageMaxSlots = 10;

		private bool _petStorageSchemaReady;
		private readonly object _petStorageSchemaLock = new object();

		public void EnsurePetStorageTableOnce()
		{
			if (_petStorageSchemaReady) return;
			lock (_petStorageSchemaLock)
			{
				if (_petStorageSchemaReady) return;
				try
				{
					string sql = (ServType == DataBaseTypes.MySQl)
						? "CREATE TABLE IF NOT EXISTS charpetstorage (charID INT NOT NULL, slot TINYINT UNSIGNED NOT NULL, npcID INT UNSIGNED NOT NULL, name VARCHAR(32) NOT NULL DEFAULT '', level TINYINT UNSIGNED NOT NULL DEFAULT 1, totalExp BIGINT NOT NULL DEFAULT 0, curHP INT NOT NULL DEFAULT 100, curSP INT NOT NULL DEFAULT 50, str SMALLINT UNSIGNED NOT NULL DEFAULT 1, con SMALLINT UNSIGNED NOT NULL DEFAULT 1, intel SMALLINT UNSIGNED NOT NULL DEFAULT 1, wis SMALLINT UNSIGNED NOT NULL DEFAULT 1, agi SMALLINT UNSIGNED NOT NULL DEFAULT 1, element TINYINT UNSIGNED NOT NULL DEFAULT 0, amity TINYINT UNSIGNED NOT NULL DEFAULT 60, equips VARCHAR(128) NOT NULL DEFAULT '', potential TINYINT UNSIGNED NOT NULL DEFAULT 0, skillPoints SMALLINT UNSIGNED NOT NULL DEFAULT 0, reborn TINYINT UNSIGNED NOT NULL DEFAULT 0, job TINYINT UNSIGNED NOT NULL DEFAULT 0, skills VARCHAR(128) NOT NULL DEFAULT '', PRIMARY KEY (charID, slot)) ENGINE=InnoDB DEFAULT CHARSET=utf8;"
						: "CREATE TABLE IF NOT EXISTS charpetstorage (charID INTEGER NOT NULL, slot INTEGER NOT NULL, npcID INTEGER NOT NULL, name TEXT NOT NULL DEFAULT '', level INTEGER NOT NULL DEFAULT 1, totalExp INTEGER NOT NULL DEFAULT 0, curHP INTEGER NOT NULL DEFAULT 100, curSP INTEGER NOT NULL DEFAULT 50, str INTEGER NOT NULL DEFAULT 1, con INTEGER NOT NULL DEFAULT 1, intel INTEGER NOT NULL DEFAULT 1, wis INTEGER NOT NULL DEFAULT 1, agi INTEGER NOT NULL DEFAULT 1, element INTEGER NOT NULL DEFAULT 0, amity INTEGER NOT NULL DEFAULT 60, equips TEXT NOT NULL DEFAULT '', potential INTEGER NOT NULL DEFAULT 0, skillPoints INTEGER NOT NULL DEFAULT 0, reborn INTEGER NOT NULL DEFAULT 0, job INTEGER NOT NULL DEFAULT 0, skills TEXT NOT NULL DEFAULT '', PRIMARY KEY (charID, slot));";
					ExecuteNonQuery(sql);
					_petStorageSchemaReady = true;
				}
				catch
				{
				}
			}
		}

		public bool SavePetStorage(uint charID, PetData[] storage)
		{
			if (charID == 0) return false;
			try
			{
				EnsurePetStorageTableOnce();
				RunInTransaction(delegate(DbConnection conn, DbTransaction tx)
				{
					ExecuteNonQueryInTx(conn, tx, "DELETE FROM charpetstorage WHERE charID = @cid;", new DbParam("@cid", charID));
					if (storage != null)
					{
						int maxLen = Math.Min(storage.Length, PetStorageMaxSlots);
						for (int i = 0; i < maxLen; i++)
						{
							PetData pet = storage[i];
							if (pet == null || pet.NpcID == 0) continue;
							byte storageSlot = (byte)(i + 1);
							ExecuteNonQueryInTx(conn, tx,
								"INSERT INTO charpetstorage (charID, slot, npcID, name, level, totalExp, curHP, curSP, str, con, intel, wis, agi, element, amity, equips, potential, skillPoints, reborn, job, skills) VALUES(@cid,@slot,@nid,@nm,@lv,@exp,@hp,@sp,@str,@con,@int,@wis,@agi,@elem,@am,@eq,@pot,@sp2,@reb,@job,@sk);",
								new DbParam("@cid", charID),
								new DbParam("@slot", storageSlot),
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
								new DbParam("@eq", pet.SerializeEquips()),
								new DbParam("@pot", pet.Potential),
								new DbParam("@sp2", pet.SkillPoints),
								new DbParam("@reb", pet.Reborn ? 1 : 0),
								new DbParam("@job", pet.Job),
								new DbParam("@sk", pet.SerializeSkills()));
						}
					}
				});
				return true;
			}
			catch
			{
				return false;
			}
		}

		public PetData[] LoadPetStorage(uint charID)
		{
			PetData[] result = new PetData[PetStorageMaxSlots];
			if (charID == 0) return result;
			try
			{
				EnsurePetStorageTableOnce();
				DataTable pdt = GetDataTable("SELECT * FROM charpetstorage WHERE charID = @cid ORDER BY slot ASC", new DbParam("@cid", charID));
				if (pdt != null && pdt.Rows.Count > 0)
				{
					for (int i = 0; i < pdt.Rows.Count; i++)
					{
						DataRow row = pdt.Rows[i];
						byte slot = 0;
						byte.TryParse(row["slot"].ToString(), out slot);
						if (slot < 1 || slot > PetStorageMaxSlots) continue;

						PetData pet = new PetData();
						pet.Slot = slot;
						pet.IsActive = false;
						ushort.TryParse(row["npcID"].ToString(), out pet.NpcID);
						pet.Name = row["name"] != DBNull.Value ? row["name"].ToString() : "";
						byte.TryParse(row["level"].ToString(), out pet.Level);
						long.TryParse(row["totalExp"].ToString(), out pet.TotalExp);
						int.TryParse(row["curHP"].ToString(), out pet.CurHP);
						int.TryParse(row["curSP"].ToString(), out pet.CurSP);
						ushort.TryParse(row["str"].ToString(), out pet.Str);
						ushort.TryParse(row["con"].ToString(), out pet.Con);
						ushort.TryParse(row["intel"].ToString(), out pet.Int);
						ushort.TryParse(row["wis"].ToString(), out pet.Wis);
						ushort.TryParse(row["agi"].ToString(), out pet.Agi);
						byte elemByte = 0;
						byte.TryParse(row["element"].ToString(), out elemByte);
						pet.Element = (elemByte >= 1 && elemByte <= 4) ? (Affinity)elemByte : Affinity.Normal;
						byte.TryParse(row["amity"].ToString(), out pet.Amity);
						if (pdt.Columns.Contains("equips") && row["equips"] != DBNull.Value)
						{
							pet.DeserializeEquips(row["equips"].ToString());
						}
						if (pdt.Columns.Contains("potential") && row["potential"] != DBNull.Value)
						{
							byte.TryParse(row["potential"].ToString(), out pet.Potential);
						}
						if (pdt.Columns.Contains("skillPoints") && row["skillPoints"] != DBNull.Value)
						{
							ushort.TryParse(row["skillPoints"].ToString(), out pet.SkillPoints);
						}
						if (pdt.Columns.Contains("reborn") && row["reborn"] != DBNull.Value)
						{
							byte rebByte = 0;
							byte.TryParse(row["reborn"].ToString(), out rebByte);
							pet.Reborn = (rebByte != 0);
						}
						if (pdt.Columns.Contains("job") && row["job"] != DBNull.Value)
						{
							byte.TryParse(row["job"].ToString(), out pet.Job);
						}
						if (pdt.Columns.Contains("skills") && row["skills"] != DBNull.Value)
						{
							pet.DeserializeSkills(row["skills"].ToString());
						}
						if (pet.NpcID > 0)
						{
							result[slot - 1] = pet;
						}
					}
				}
			}
			catch
			{
			}
			return result;
		}
	}
}
