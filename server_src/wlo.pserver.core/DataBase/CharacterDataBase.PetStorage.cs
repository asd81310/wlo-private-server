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
						? "CREATE TABLE IF NOT EXISTS charpetstorage (charID INT NOT NULL, slot TINYINT UNSIGNED NOT NULL, npcID INT UNSIGNED NOT NULL, name VARCHAR(32) NOT NULL DEFAULT '', level TINYINT UNSIGNED NOT NULL DEFAULT 1, totalExp BIGINT NOT NULL DEFAULT 0, curHP INT NOT NULL DEFAULT 100, curSP INT NOT NULL DEFAULT 50, str SMALLINT UNSIGNED NOT NULL DEFAULT 1, con SMALLINT UNSIGNED NOT NULL DEFAULT 1, intel SMALLINT UNSIGNED NOT NULL DEFAULT 1, wis SMALLINT UNSIGNED NOT NULL DEFAULT 1, agi SMALLINT UNSIGNED NOT NULL DEFAULT 1, element TINYINT UNSIGNED NOT NULL DEFAULT 0, amity TINYINT UNSIGNED NOT NULL DEFAULT 60, equips VARCHAR(512) NOT NULL DEFAULT '', potential TINYINT UNSIGNED NOT NULL DEFAULT 0, skillPoints SMALLINT UNSIGNED NOT NULL DEFAULT 0, reborn TINYINT UNSIGNED NOT NULL DEFAULT 0, job TINYINT UNSIGNED NOT NULL DEFAULT 0, skills VARCHAR(128) NOT NULL DEFAULT '', snackCount SMALLINT UNSIGNED NOT NULL DEFAULT 0, PRIMARY KEY (charID, slot)) ENGINE=InnoDB DEFAULT CHARSET=utf8;"
						: "CREATE TABLE IF NOT EXISTS charpetstorage (charID INTEGER NOT NULL, slot INTEGER NOT NULL, npcID INTEGER NOT NULL, name TEXT NOT NULL DEFAULT '', level INTEGER NOT NULL DEFAULT 1, totalExp INTEGER NOT NULL DEFAULT 0, curHP INTEGER NOT NULL DEFAULT 100, curSP INTEGER NOT NULL DEFAULT 50, str INTEGER NOT NULL DEFAULT 1, con INTEGER NOT NULL DEFAULT 1, intel INTEGER NOT NULL DEFAULT 1, wis INTEGER NOT NULL DEFAULT 1, agi INTEGER NOT NULL DEFAULT 1, element INTEGER NOT NULL DEFAULT 0, amity INTEGER NOT NULL DEFAULT 60, equips TEXT NOT NULL DEFAULT '', potential INTEGER NOT NULL DEFAULT 0, skillPoints INTEGER NOT NULL DEFAULT 0, reborn INTEGER NOT NULL DEFAULT 0, job INTEGER NOT NULL DEFAULT 0, skills TEXT NOT NULL DEFAULT '', snackCount INTEGER NOT NULL DEFAULT 0, PRIMARY KEY (charID, slot));";
					ExecuteNonQuery(sql);
					if (ServType == DataBaseTypes.MySQl)
					{
						SchemaMigrator.RunStep(this, true, "019_charpetstorage_equips_varchar512");
					}
					DataTable existing = GetDataTable("SELECT * FROM charpetstorage LIMIT 1");
					if (existing != null && !existing.Columns.Contains("snackCount"))
					{
						SchemaMigrator.RunStep(this, ServType == DataBaseTypes.MySQl, "023_charpetstorage_snack_count");
					}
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
								"INSERT INTO charpetstorage (charID, slot, npcID, name, level, totalExp, curHP, curSP, str, con, intel, wis, agi, element, amity, equips, potential, skillPoints, reborn, job, skills, snackCount) VALUES(@cid,@slot,@nid,@nm,@lv,@exp,@hp,@sp,@str,@con,@int,@wis,@agi,@elem,@am,@eq,@pot,@sp2,@reb,@job,@sk,@snc);",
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
								new DbParam("@eq", pet.SerializeEquips() ?? ""),
								new DbParam("@pot", pet.Potential),
								new DbParam("@sp2", pet.SkillPoints),
								new DbParam("@reb", pet.Reborn ? 1 : 0),
								new DbParam("@job", pet.Job),
								new DbParam("@sk", pet.SerializeSkills() ?? ""),
								new DbParam("@snc", pet.SnackCount));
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
						try
						{
							DataRow row = pdt.Rows[i];
							byte slot;
							ushort npcId;
							if (!TryGetByte(pdt, row, "slot", out slot) || slot < 1 || slot > PetStorageMaxSlots) continue;
							if (!TryGetUShort(pdt, row, "npcID", out npcId) || npcId == 0) continue;

							PetData pet = new PetData();
							pet.Slot = slot;
							pet.IsActive = false;
							pet.NpcID = npcId;

							string nameVal;
							pet.Name = TryGetColumnString(pdt, row, "name", out nameVal) ? nameVal : "";

							byte lvVal;
							if (TryGetByte(pdt, row, "level", out lvVal) && lvVal > 0)
							{
								pet.Level = lvVal;
							}

							long expVal;
							if (TryGetLong(pdt, row, "totalExp", out expVal))
							{
								pet.TotalExp = Math.Max(0L, expVal);
							}

							int hpVal;
							if (TryGetInt(pdt, row, "curHP", out hpVal))
							{
								pet.CurHP = Math.Max(0, hpVal);
							}

							int spVal;
							if (TryGetInt(pdt, row, "curSP", out spVal))
							{
								pet.CurSP = Math.Max(0, spVal);
							}

							TryGetUShort(pdt, row, "str", out pet.Str);
							TryGetUShort(pdt, row, "con", out pet.Con);
							TryGetUShort(pdt, row, "intel", out pet.Int);
							TryGetUShort(pdt, row, "wis", out pet.Wis);
							TryGetUShort(pdt, row, "agi", out pet.Agi);

							byte elemByte;
							TryGetByte(pdt, row, "element", out elemByte);
							pet.Element = (elemByte >= 1 && elemByte <= 4) ? (Affinity)elemByte : Affinity.Normal;

							byte amityVal;
							if (TryGetByte(pdt, row, "amity", out amityVal))
							{
								pet.Amity = amityVal;
							}

							string eqStr;
							if (TryGetColumnString(pdt, row, "equips", out eqStr))
							{
								pet.DeserializeEquips(eqStr);
							}

							byte potVal;
							if (TryGetByte(pdt, row, "potential", out potVal))
							{
								pet.Potential = potVal;
							}

							ushort spPtsVal;
							if (TryGetUShort(pdt, row, "skillPoints", out spPtsVal))
							{
								pet.SkillPoints = spPtsVal;
							}

							byte rebByte;
							if (TryGetByte(pdt, row, "reborn", out rebByte))
							{
								pet.Reborn = (rebByte != 0);
							}

							byte jobVal;
							if (TryGetByte(pdt, row, "job", out jobVal))
							{
								pet.Job = jobVal;
							}

							string skStr;
							if (TryGetColumnString(pdt, row, "skills", out skStr))
							{
								pet.DeserializeSkills(skStr);
							}

							ushort snackVal;
							if (TryGetUShort(pdt, row, "snackCount", out snackVal))
							{
								pet.SnackCount = snackVal;
							}

							result[slot - 1] = pet;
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
	}
}
