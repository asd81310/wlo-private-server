using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using Game;
using RCLibrary.Core;

namespace DataBase
{
	public sealed partial class CharacterDataBase : RCLibrary.Core.DataBase
	{
		private bool _petsSchemaReady;
		private readonly object _petsSchemaLock = new object();

		private void EnsurePetsSchemaOnce()
		{
			if (_petsSchemaReady) return;
			lock (_petsSchemaLock)
			{
				if (_petsSchemaReady) return;
				try
				{
					EnsurePetsTable();
					_petsSchemaReady = true;
				}
				catch
				{
				}
			}
		}

		public bool SavePets(uint charID, List<PetData> pets)
		{
			if (charID == 0) return false;
			try
			{
				EnsurePetsSchemaOnce();
				RunInTransaction(delegate(DbConnection conn, DbTransaction tx)
				{
					ExecuteNonQueryInTx(conn, tx, "DELETE FROM charpets WHERE charID = @cid;", new DbParam("@cid", charID));
					if (pets != null)
					{
						for (int i = 0; i < pets.Count; i++)
						{
							PetData pet = pets[i];
							if (pet == null || pet.NpcID == 0) continue;
							ExecuteNonQueryInTx(conn, tx,
								"INSERT INTO charpets (charID, slot, npcID, name, level, totalExp, curHP, curSP, str, con, intel, wis, agi, element, amity, isActive, equips, potential, skillPoints, reborn, job, skills) VALUES(@cid,@slot,@nid,@nm,@lv,@exp,@hp,@sp,@str,@con,@int,@wis,@agi,@elem,@am,@act,@eq,@pot,@sp2,@reb,@job,@sk);",
								new DbParam("@cid", charID),
								new DbParam("@slot", pet.Slot),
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
								new DbParam("@act", pet.IsActive ? 1 : 0),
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

		public List<PetData> LoadPets(uint charID)
		{
			List<PetData> result = new List<PetData>();
			if (charID == 0) return result;
			try
			{
				DataTable pdt = GetDataTable("SELECT * FROM charpets WHERE charID = @cid ORDER BY slot ASC", new DbParam("@cid", charID));
				if (pdt != null && pdt.Rows.Count > 0)
				{
					for (int i = 0; i < pdt.Rows.Count; i++)
					{
						PetData pet = new PetData();
						byte.TryParse(pdt.Rows[i]["slot"].ToString(), out pet.Slot);
						ushort.TryParse(pdt.Rows[i]["npcID"].ToString(), out pet.NpcID);
						pet.Name = pdt.Rows[i]["name"] != DBNull.Value ? pdt.Rows[i]["name"].ToString() : "";
						byte.TryParse(pdt.Rows[i]["level"].ToString(), out pet.Level);
						long.TryParse(pdt.Rows[i]["totalExp"].ToString(), out pet.TotalExp);
						int.TryParse(pdt.Rows[i]["curHP"].ToString(), out pet.CurHP);
						int.TryParse(pdt.Rows[i]["curSP"].ToString(), out pet.CurSP);
						ushort.TryParse(pdt.Rows[i]["str"].ToString(), out pet.Str);
						ushort.TryParse(pdt.Rows[i]["con"].ToString(), out pet.Con);
						ushort.TryParse(pdt.Rows[i]["intel"].ToString(), out pet.Int);
						ushort.TryParse(pdt.Rows[i]["wis"].ToString(), out pet.Wis);
						ushort.TryParse(pdt.Rows[i]["agi"].ToString(), out pet.Agi);
						byte elemByte = 0;
						byte.TryParse(pdt.Rows[i]["element"].ToString(), out elemByte);
						pet.Element = (elemByte >= 1 && elemByte <= 4) ? (Affinity)elemByte : Affinity.Normal;
						byte.TryParse(pdt.Rows[i]["amity"].ToString(), out pet.Amity);
						byte actByte = 0;
						byte.TryParse(pdt.Rows[i]["isActive"].ToString(), out actByte);
						pet.IsActive = (actByte != 0);
						if (pdt.Columns.Contains("equips") && pdt.Rows[i]["equips"] != DBNull.Value)
						{
							pet.DeserializeEquips(pdt.Rows[i]["equips"].ToString());
						}
						if (pdt.Columns.Contains("potential") && pdt.Rows[i]["potential"] != DBNull.Value)
						{
							byte.TryParse(pdt.Rows[i]["potential"].ToString(), out pet.Potential);
						}
						if (pdt.Columns.Contains("skillPoints") && pdt.Rows[i]["skillPoints"] != DBNull.Value)
						{
							ushort.TryParse(pdt.Rows[i]["skillPoints"].ToString(), out pet.SkillPoints);
						}
						if (pdt.Columns.Contains("reborn") && pdt.Rows[i]["reborn"] != DBNull.Value)
						{
							byte rebByte = 0;
							byte.TryParse(pdt.Rows[i]["reborn"].ToString(), out rebByte);
							pet.Reborn = (rebByte != 0);
						}
						if (pdt.Columns.Contains("job") && pdt.Rows[i]["job"] != DBNull.Value)
						{
							byte.TryParse(pdt.Rows[i]["job"].ToString(), out pet.Job);
						}
						if (pdt.Columns.Contains("skills") && pdt.Rows[i]["skills"] != DBNull.Value)
						{
							pet.DeserializeSkills(pdt.Rows[i]["skills"].ToString());
						}
						if (pet.NpcID > 0)
						{
							result.Add(pet);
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
