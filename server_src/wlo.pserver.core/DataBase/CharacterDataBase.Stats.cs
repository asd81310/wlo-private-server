using System;
using System.Collections.Generic;
using System.Data;
using Game;
using MySql.Data.MySqlClient;
using RCLibrary.Core;

namespace DataBase
{
	public sealed partial class CharacterDataBase : RCLibrary.Core.DataBase
	{
		private volatile bool _recordPointColsEnsured;

		private volatile bool _bankGoldColEnsured;

		private void EnsureRecordPointColumnsOnce()
		{
			if (_recordPointColsEnsured) return;
			try
			{
				EnsureRecordPointColumns();
				_recordPointColsEnsured = true;
			}
			catch
			{
			}
		}

		private void EnsureBankGoldColumnOnce()
		{
			if (_bankGoldColEnsured) return;
			try
			{
				EnsureBankGoldColumn();
				_bankGoldColEnsured = true;
			}
			catch
			{
			}
		}

		private static void ExtractRecordPoint(Game.Maps.WarpData rec, out ushort recMap, out ushort recX, out ushort recY)
		{
			recMap = (rec != null) ? rec.DstMap : (ushort)0;
			recX = (rec != null) ? rec.DstX_Axis : (ushort)0;
			recY = (rec != null) ? rec.DstY_Axis : (ushort)0;
		}

		private static void LoadPlayerRecordPointAndBankGold(DataTable dataTable, DataRow row0, Player t)
		{
			if (dataTable.Columns.Contains("record_map") && row0["record_map"] != DBNull.Value)
			{
				ushort recMap = 0; ushort.TryParse(row0["record_map"].ToString(), out recMap);
				ushort recX = 0;
				ushort recY = 0;
				if (dataTable.Columns.Contains("record_x") && row0["record_x"] != DBNull.Value)
				{
					ushort.TryParse(row0["record_x"].ToString(), out recX);
				}
				if (dataTable.Columns.Contains("record_y") && row0["record_y"] != DBNull.Value)
				{
					ushort.TryParse(row0["record_y"].ToString(), out recY);
				}
				if (recMap != 0)
				{
					t.SetRecordPoint(recMap, recX, recY);
				}
				else
				{
					t.RecordMap = null;
				}
			}
			if (dataTable.Columns.Contains("bankGold") && row0["bankGold"] != DBNull.Value)
			{
				uint bankGoldVal = 0u;
				uint.TryParse(row0["bankGold"].ToString(), out bankGoldVal);
				t.BankGold = bankGoldVal;
			}
			else
			{
				t.BankGold = 0u;
			}
		}

		private void LoadCharacterStats(uint charID, Character character, bool restrictBaseStats)
		{
			if (charID == 0 || character == null) return;
			DataTable dataTable = GetDataTable("SELECT * FROM stats where charID = @cid", new DbParam("@cid", charID));
			if (dataTable != null && dataTable.Rows.Count > 0)
			{
				bool potLoaded = false;
				foreach (DataRow dataRow in dataTable.Rows)
				{
					if (!potLoaded && dataRow["potential"] != DBNull.Value)
					{
						ushort pot = 0;
						if (ushort.TryParse(dataRow["potential"].ToString(), out pot))
						{
							character.Potential = pot;
							potLoaded = true;
						}
					}
					long num = 0;
					long.TryParse(dataRow["statID"].ToString(), out num);
					if (num == 25L)
					{
						int hpVal = 0; int.TryParse(dataRow["StatusUp"].ToString(), out hpVal);
						character.CurHP = hpVal;
					}
					else if (num == 26L)
					{
						ushort spVal = 0; ushort.TryParse(dataRow["StatusUp"].ToString(), out spVal);
						character.CurSP = spVal;
					}
					else if (num == 38L)
					{
						ushort ptVal = 0; ushort.TryParse(dataRow["StatusUp"].ToString(), out ptVal);
						character.SkillPoints = ptVal;
					}
					else if (num == 36L)
					{
						long expVal = 0; long.TryParse(dataRow["StatusUp"].ToString(), out expVal);
						character.TotalExp = Math.Max(0L, expVal);
					}
					else if (!restrictBaseStats || num == 27L || num == 28L || num == 29L || num == 30L || num == 33L)
					{
						ushort statVal = 0;
						ushort.TryParse(dataRow["StatusUp"].ToString(), out statVal);
						character.SetBaseStat((byte)num, statVal);
					}
				}
			}
		}

		private void SaveNewPlayerStats(uint charID, Player player)
		{
			DataTable dataTable = null;
			foreach (long[] item in player.Stat_toSave)
			{
				try
				{
					dataTable = GetDataTable(string.Format("SELECT * FROM {0} where {1}", "stats", "charID = '" + charID + "' AND statID = '" + item[0] + "'"));
				}
				catch (MySqlException ex)
				{
					DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "WriteNewPlayer", "d:\\Wonderland-Private-Server-Develop\\wlo.pserver.core\\DataBase\\CharacterDataBase.cs", 1108));
				}
				Dictionary<string, object> dictionary2 = new Dictionary<string, object>();
				dictionary2.Add("statIdx", "0");
				dictionary2.Add("charID", charID.ToString());
				dictionary2.Add("statID", item[0].ToString());
				dictionary2.Add("StatusUp", item[1].ToString());
				dictionary2.Add("potential", player.Potential.ToString());
				if (dataTable == null || dataTable.Rows.Count == 0)
				{
					try
					{
						Insert("stats", dictionary2);
					}
					catch (MySqlException ex)
					{
						DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "WriteNewPlayer", "d:\\Wonderland-Private-Server-Develop\\wlo.pserver.core\\DataBase\\CharacterDataBase.cs", 1125));
						throw;
					}
					continue;
				}
				try
				{
					Update("stats", dictionary2, "charID = '" + charID + "' AND statID = '" + item[0] + "';");
				}
				catch (MySqlException ex)
				{
					DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "WriteNewPlayer", "d:\\Wonderland-Private-Server-Develop\\wlo.pserver.core\\DataBase\\CharacterDataBase.cs", 1130));
					throw;
				}
			}
		}

		private void SavePlayerStats(uint charID, Player player)
		{
			foreach (long[] item in player.Stat_toSave)
			{
				DataTable stDt = GetDataTable("SELECT statID FROM stats WHERE charID = @cid AND statID = @sid", new DbParam("@cid", charID), new DbParam("@sid", item[0]));
				if (stDt == null || stDt.Rows.Count == 0)
				{
					ExecuteNonQuery("INSERT INTO stats (statIdx,charID,statID,StatusUp,potential) VALUES(0,@cid,@sid,@val,@pot);",
						new DbParam("@cid", charID), new DbParam("@sid", item[0]), new DbParam("@val", item[1]), new DbParam("@pot", player.Potential));
				}
				else
				{
					ExecuteNonQuery("UPDATE stats SET StatusUp = @val, potential = @pot WHERE charID = @cid AND statID = @sid;",
						new DbParam("@cid", charID), new DbParam("@sid", item[0]), new DbParam("@val", item[1]), new DbParam("@pot", player.Potential));
				}
			}
		}

		public void UpdateRecordPoint(uint charID, ushort mapID, ushort x, ushort y)
		{
			if (charID == 0) return;
			try
			{
				EnsureRecordPointColumnsOnce();
				ExecuteNonQuery("UPDATE characters SET record_map = @rmap, record_x = @rx, record_y = @ry WHERE charID = @cid;",
					new DbParam("@rmap", mapID), new DbParam("@rx", x), new DbParam("@ry", y), new DbParam("@cid", charID));
			}
			catch (Exception ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "UpdateRecordPoint", "CharacterDataBase.cs", 0));
			}
		}

		public void UpdateBankGold(uint charID, uint bankGold)
		{
			if (charID == 0) return;
			try
			{
				EnsureBankGoldColumnOnce();
				ExecuteNonQuery("UPDATE characters SET bankGold = @bankGold WHERE charID = @cid;",
					new DbParam("@bankGold", bankGold), new DbParam("@cid", charID));
			}
			catch (Exception ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "UpdateBankGold", "CharacterDataBase.cs", 0));
			}
		}
	}
}
