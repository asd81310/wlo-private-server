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
		private const byte MaxPartyPetSlot = 4;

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
						bool[] seenSlots = new bool[MaxPartyPetSlot + 1];
						for (int i = 0; i < pets.Count; i++)
						{
							PetData pet = pets[i];
							if (pet == null || pet.NpcID == 0 || pet.Slot < 1 || pet.Slot > MaxPartyPetSlot) continue;
							if (seenSlots[pet.Slot]) continue;
							seenSlots[pet.Slot] = true;

							ExecuteNonQueryInTx(conn, tx,
								"INSERT INTO charpets (charID, slot, npcID, name, level, totalExp, curHP, curSP, str, con, intel, wis, agi, element, amity, isActive, equips, potential, skillPoints, reborn, job, skills, snackCount) VALUES(@cid,@slot,@nid,@nm,@lv,@exp,@hp,@sp,@str,@con,@int,@wis,@agi,@elem,@am,@act,@eq,@pot,@sp2,@reb,@job,@sk,@snc);",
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

		public List<PetData> LoadPets(uint charID)
		{
			List<PetData> result = new List<PetData>();
			if (charID == 0) return result;
			try
			{
				EnsurePetsSchemaOnce();
				DataTable pdt = GetDataTable("SELECT * FROM charpets WHERE charID = @cid ORDER BY slot ASC", new DbParam("@cid", charID));
				if (pdt != null && pdt.Rows.Count > 0)
				{
					bool[] seenSlots = new bool[MaxPartyPetSlot + 1];
					for (int i = 0; i < pdt.Rows.Count; i++)
					{
						try
						{
							DataRow row = pdt.Rows[i];
							byte slot;
							ushort npcId;
							if (!TryGetByte(pdt, row, "slot", out slot) || slot < 1 || slot > MaxPartyPetSlot) continue;
							if (seenSlots[slot]) continue;
							if (!TryGetUShort(pdt, row, "npcID", out npcId) || npcId == 0) continue;

							PetData pet = new PetData();
							pet.Slot = slot;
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

							byte actByte;
							TryGetByte(pdt, row, "isActive", out actByte);
							pet.IsActive = (actByte != 0);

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

							seenSlots[slot] = true;
							result.Add(pet);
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
