using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.IO;
using Game;
using MySql.Data.MySqlClient;
using RCLibrary.Core;

namespace DataBase
{
	public sealed partial class CharacterDataBase : RCLibrary.Core.DataBase
	{
		private volatile bool _recordPointColsEnsured;

		private volatile bool _bankGoldColEnsured;

		private volatile bool _statsStatusUpEnsured;

		private readonly object _statsSchemaLock = new object();

		private static bool TryGetColumnString(DataTable table, DataRow row, string colName, out string value)
		{
			value = null;
			if (table == null || row == null || string.IsNullOrEmpty(colName)) return false;
			if (!table.Columns.Contains(colName)) return false;
			object raw = row[colName];
			if (raw == null || raw == DBNull.Value) return false;
			value = raw.ToString();
			return value != null;
		}

		private static bool TryGetByte(DataTable table, DataRow row, string colName, out byte value)
		{
			value = 0;
			string s;
			if (!TryGetColumnString(table, row, colName, out s)) return false;
			return byte.TryParse(s, out value);
		}

		private static bool TryGetUShort(DataTable table, DataRow row, string colName, out ushort value)
		{
			value = 0;
			string s;
			if (!TryGetColumnString(table, row, colName, out s)) return false;
			return ushort.TryParse(s, out value);
		}

		private static bool TryGetInt(DataTable table, DataRow row, string colName, out int value)
		{
			value = 0;
			string s;
			if (!TryGetColumnString(table, row, colName, out s)) return false;
			return int.TryParse(s, out value);
		}

		private static bool TryGetUInt(DataTable table, DataRow row, string colName, out uint value)
		{
			value = 0u;
			string s;
			if (!TryGetColumnString(table, row, colName, out s)) return false;
			return uint.TryParse(s, out value);
		}

		private static bool TryGetLong(DataTable table, DataRow row, string colName, out long value)
		{
			value = 0L;
			string s;
			if (!TryGetColumnString(table, row, colName, out s)) return false;
			return long.TryParse(s, out value);
		}

		private void EnsureRecordPointColumnsOnce()
		{
			if (_recordPointColsEnsured) return;
			lock (_statsSchemaLock)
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
		}

		private void EnsureBankGoldColumnOnce()
		{
			if (_bankGoldColEnsured) return;
			lock (_statsSchemaLock)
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
		}

		private void EnsureStatsStatusUpBigIntOnce()
		{
			if (_statsStatusUpEnsured) return;
			lock (_statsSchemaLock)
			{
				if (_statsStatusUpEnsured) return;
				try
				{
					EnsureStatsStatusUpBigInt();
					_statsStatusUpEnsured = true;
				}
				catch
				{
				}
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
			if (dataTable == null || row0 == null || t == null) return;
			if (dataTable.Columns.Contains("record_map"))
			{
				ushort recMap;
				if (TryGetUShort(dataTable, row0, "record_map", out recMap) && recMap != 0)
				{
					ushort recX;
					ushort recY;
					TryGetUShort(dataTable, row0, "record_x", out recX);
					TryGetUShort(dataTable, row0, "record_y", out recY);
					t.SetRecordPoint(recMap, recX, recY);
				}
				else
				{
					t.RecordMap = null;
				}
			}
			uint bankGoldVal;
			if (TryGetUInt(dataTable, row0, "bankGold", out bankGoldVal))
			{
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
			if (dataTable == null || dataTable.Rows.Count == 0) return;

			bool potLoaded = false;
			foreach (DataRow dataRow in dataTable.Rows)
			{
				try
				{
					if (!potLoaded)
					{
						ushort pot;
						if (TryGetUShort(dataTable, dataRow, "potential", out pot))
						{
							character.Potential = pot;
							potLoaded = true;
						}
					}

					long statId;
					if (!TryGetLong(dataTable, dataRow, "statID", out statId)) continue;

					if (statId == 25L)
					{
						int hpVal;
						if (TryGetInt(dataTable, dataRow, "StatusUp", out hpVal))
						{
							character.CurHP = Math.Max(0, hpVal);
						}
					}
					else if (statId == 26L)
					{
						ushort spVal;
						if (TryGetUShort(dataTable, dataRow, "StatusUp", out spVal))
						{
							character.CurSP = spVal;
						}
					}
					else if (statId == 38L)
					{
						ushort ptVal;
						if (TryGetUShort(dataTable, dataRow, "StatusUp", out ptVal))
						{
							character.SkillPoints = ptVal;
						}
					}
					else if (statId == 36L)
					{
						long expVal;
						if (TryGetLong(dataTable, dataRow, "StatusUp", out expVal))
						{
							character.TotalExp = Math.Max(0L, expVal);
						}
					}
					else if (statId >= 1L && statId <= 255L && (!restrictBaseStats || statId == 27L || statId == 28L || statId == 29L || statId == 30L || statId == 33L))
					{
						ushort statVal;
						if (TryGetUShort(dataTable, dataRow, "StatusUp", out statVal))
						{
							character.SetBaseStat((byte)statId, statVal);
						}
					}
				}
				catch
				{
				}
			}
		}

		private void SaveStatsInTransaction(uint charID, Player player)
		{
			if (charID == 0 || player == null) return;
			EnsureStatsStatusUpBigIntOnce();
			List<long[]> stats = player.Stat_toSave;
			if (stats == null || stats.Count == 0) return;

			RunInTransaction(delegate(DbConnection conn, DbTransaction tx)
			{
				for (int i = 0; i < stats.Count; i++)
				{
					long[] item = stats[i];
					if (item == null || item.Length < 2) continue;
					ExecuteNonQueryInTx(conn, tx,
						"DELETE FROM stats WHERE charID = @cid AND statID = @sid;",
						new DbParam("@cid", charID),
						new DbParam("@sid", item[0]));
					ExecuteNonQueryInTx(conn, tx,
						"INSERT INTO stats (statIdx,charID,statID,StatusUp,potential) VALUES(0,@cid,@sid,@val,@pot);",
						new DbParam("@cid", charID),
						new DbParam("@sid", item[0]),
						new DbParam("@val", item[1]),
						new DbParam("@pot", player.Potential));
				}
			});
		}

		private void SaveNewPlayerStats(uint charID, Player player)
		{
			if (charID == 0 || player == null) return;
			try
			{
				SaveStatsInTransaction(charID, player);
			}
			catch (MySqlException ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "WriteNewPlayer", "d:\\Wonderland-Private-Server-Develop\\wlo.pserver.core\\DataBase\\CharacterDataBase.cs", 1125));
				throw;
			}
		}

		private void SavePlayerStats(uint charID, Player player)
		{
			if (charID == 0 || player == null) return;
			try
			{
				SaveStatsInTransaction(charID, player);
			}
			catch (Exception ex)
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_writeplayer_debug.log"), string.Concat("[STATS] ", DateTime.Now.ToString("HH:mm:ss"), " ", ex, "\r\n"));
				}
				catch
				{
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
