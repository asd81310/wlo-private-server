using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Data.SQLite;
using System.IO;
using System.Linq;
using System.Reflection;
using DataFiles;
using Game;
using Game.Bots;
using Game.Code;
using MySql.Data.MySqlClient;
using Network;
using RCLibrary.Core;
using RCLibrary.Core.Networking;

namespace DataBase
{
	public sealed partial class CharacterDataBase : RCLibrary.Core.DataBase
	{
		private const string DBServer = "CharacterDataBase";

		private ConcurrentDictionary<int, Character> Characters_Online;

		private List<CharacterDataRequest> CacheCharacters;

		private readonly object _nameLock = new object();

		private readonly object _onlineLifecycleLock = new object();

		private List<string> client_requested_names = new List<string>();

		private ConcurrentDictionary<int, Character> Cache = new ConcurrentDictionary<int, Character>();

		private Dictionary<string, uint> CharNames = new Dictionary<string, uint>();

		private volatile bool _recordPointColsEnsured;

		private volatile bool _bankGoldColEnsured;

		public PhxItemDat ItemDat { private get; set; }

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

		public CharacterDataBase()
		{
			Characters_Online = new ConcurrentDictionary<int, Character>();
			CacheCharacters = new List<CharacterDataRequest>();
			DebugSystem.Write("[Init] - Configuring restricted Names");
			Setup();
		}

		private DbConnection OpenManagedConnection()
		{
			if (ServType == DataBaseTypes.Sqlite)
			{
				SQLiteConnection conn = new SQLiteConnection(string.Format("Data Source={0};Version=3;", DBFile));
				conn.Open();
				return conn;
			}
			if (ServType == DataBaseTypes.MySQl)
			{
				MySqlConnection conn = new MySqlConnection(string.Format("Server = {0}; Port = {1}; Database = {2}; Uid = {3}; Pwd = {4}", ServerIP, Port, DB, User, Pass));
				conn.Open();
				return conn;
			}
			return null;
		}

		private int ExecuteNonQueryInTx(DbConnection conn, DbTransaction tx, string sql, params DbParam[] parameters)
		{
			if (conn == null)
			{
				return ExecuteNonQuery(sql, parameters);
			}
			using (DbCommand cmd = conn.CreateCommand())
			{
				if (tx != null)
				{
					cmd.Transaction = tx;
				}
				cmd.CommandText = sql;
				if (parameters != null)
				{
					for (int i = 0; i < parameters.Length; i++)
					{
						DbParameter p = cmd.CreateParameter();
						p.ParameterName = parameters[i].identifier;
						p.Value = (object)parameters[i].value ?? DBNull.Value;
						cmd.Parameters.Add(p);
					}
				}
				return cmd.ExecuteNonQuery();
			}
		}

		private void RunInTransaction(Action<DbConnection, DbTransaction> work)
		{
			DbConnection conn = OpenManagedConnection();
			if (conn == null)
			{
				work(null, null);
				return;
			}
			try
			{
				if (ServType == DataBaseTypes.MySQl)
				{
					ExecuteNonQueryInTx(conn, null, "START TRANSACTION;");
					try
					{
						work(conn, null);
						ExecuteNonQueryInTx(conn, null, "COMMIT;");
					}
					catch
					{
						try { ExecuteNonQueryInTx(conn, null, "ROLLBACK;"); } catch { }
						throw;
					}
				}
				else
				{
					using (DbTransaction tx = conn.BeginTransaction())
					{
						try
						{
							work(conn, tx);
							tx.Commit();
						}
						catch
						{
							try { tx.Rollback(); } catch { }
							throw;
						}
					}
				}
			}
			finally
			{
				try { conn.Close(); } catch { }
				conn.Dispose();
			}
		}

		public bool LockName(uint dbacc, string name)
		{
			if (string.IsNullOrEmpty(name))
			{
				return false;
			}
			string lower = name.ToLower();
			DataTable dataTable = null;
			try
			{
				dataTable = GetDataTable("SELECT charID FROM characters where name_clean = @myname", new DbParam("@myname", lower));
			}
			catch (MySqlException ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "LockName", "d:\\Wonderland-Private-Server-Develop\\wlo.pserver.core\\DataBase\\CharacterDataBase.cs", 737));
				throw;
			}
			if (dataTable == null || dataTable.Rows.Count > 0)
			{
				return false;
			}
			lock (_nameLock)
			{
				if (client_requested_names.Contains(lower))
				{
					return false;
				}
				if (CharNames.ContainsKey(lower) && CharNames[lower] != dbacc)
				{
					return false;
				}
				client_requested_names.Add(lower);
				return true;
			}
		}

		public void unLockName(string name)
		{
			if (string.IsNullOrEmpty(name)) return;
			lock (_nameLock)
			{
				client_requested_names.Remove(name.ToLower());
			}
		}

		public void DeleteCharacter(uint ID)
		{
			if (ID == 0) return;
			DbParam cidParam = new DbParam("@cid", ID);
			string[] tables = new string[] { "characters", "stats", "inventory", "charactersextdata", "chartent", "chartentitems", "charquest", "charunlocks", "charskills", "charpets" };
			foreach (string tbl in tables)
			{
				try
				{
					ExecuteNonQuery("DELETE FROM " + tbl + " WHERE charID = @cid;", cidParam);
				}
				catch (MySqlException ex)
				{
					DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "DeleteCharacter", "CharacterDataBase.cs", 823));
					if (tbl == "characters" || tbl == "stats" || tbl == "inventory")
					{
						throw;
					}
				}
			}
			if (Cache.ContainsKey((int)ID))
			{
				Character value;
				Cache.TryRemove((int)ID, out value);
			}
		}

		public Character GetCharacterData(uint charID)
		{
			if (charID == 0) return null;
			Character character = new Character();
			DataTable dataTable = null;
			try
			{
				dataTable = GetDataTable("SELECT * FROM characters where charID = @cid", new DbParam("@cid", charID));
			}
			catch (MySqlException ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "GetCharacterData", "d:\\Wonderland-Private-Server-Develop\\wlo.pserver.core\\DataBase\\CharacterDataBase.cs", 853));
				throw;
			}
			if (dataTable != null && dataTable.Rows.Count > 0)
			{
				DataRow row0 = dataTable.Rows[0];
				byte slotVal = 0; byte.TryParse(row0["slot"].ToString(), out slotVal); character.Slot = slotVal;
				uint cidVal = charID; uint.TryParse(row0["charID"].ToString(), out cidVal); character.CharID = cidVal;
				byte headVal = 0; byte.TryParse(row0["head"].ToString(), out headVal); character.Head = headVal;
				uint bodyVal = 0; uint.TryParse(row0["body"].ToString(), out bodyVal); character.Body = (BodyStyle)bodyVal;
				character.CharName = row0["name"].ToString();
				character.NickName = row0["nickname"].ToString();
				ushort mapVal = 10001; ushort.TryParse(row0["location_map"].ToString(), out mapVal); character.LoginMap = mapVal;
				ushort xVal = 0; ushort.TryParse(row0["location_x"].ToString(), out xVal); character.CurX = xVal;
				ushort yVal = 0; ushort.TryParse(row0["location_y"].ToString(), out yVal); character.CurY = yVal;
				ushort hc = 0; ushort.TryParse(row0["haircolor"].ToString(), out hc); character.HairColor = hc;
				ushort sc = 0; ushort.TryParse(row0["skincolor"].ToString(), out sc); character.SkinColor = sc;
				ushort cc = 0; ushort.TryParse(row0["clothingcolor"].ToString(), out cc); character.ClothingColor = cc;
				ushort ec = 0; ushort.TryParse(row0["eyecolor"].ToString(), out ec); character.EyeColor = ec;
				int goldVal = 0; int.TryParse(row0["gold"].ToString(), out goldVal); character.SetGold(goldVal);
				byte elemVal = 0; byte.TryParse(row0["element"].ToString(), out elemVal); character.Element = (Affinity)elemVal;
				byte jobVal = 0; byte.TryParse(row0["job"].ToString(), out jobVal); character.Job = (RebornJob)jobVal;
				if (dataTable.Columns.Contains("rebirth") && row0["rebirth"] != DBNull.Value)
				{
					byte rebVal = 0; byte.TryParse(row0["rebirth"].ToString(), out rebVal); character.Reborn = (rebVal != 0);
				}

				dataTable = GetDataTable("SELECT * FROM stats where charID = @cid", new DbParam("@cid", charID));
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
						else
						{
							ushort statVal = 0;
							ushort.TryParse(dataRow["StatusUp"].ToString(), out statVal);
							character.SetBaseStat((byte)num, statVal);
						}
					}
				}
				dataTable = GetDataTable("SELECT * FROM inventory where charID = @cid AND storID = 1", new DbParam("@cid", charID));
				if (dataTable != null && dataTable.Rows.Count > 0)
				{
					foreach (DataRow erow in dataTable.Rows)
					{
						ushort num2 = 0; ushort.TryParse(erow["itemID"].ToString(), out num2);
						byte pos = 0; byte.TryParse(erow["pos"].ToString(), out pos);
						if (num2 != 0 && pos >= 1 && pos <= 6)
						{
							PhxItemInfo eqInfo = ItemDat.GetItemByID(num2);
							if (eqInfo != null && eqInfo.ItemID != 0)
							{
								byte dmgVal = 0; byte.TryParse(erow["dmg"].ToString(), out dmgVal);
								ushort sockVal = 0; ushort.TryParse(erow["socketID"].ToString(), out sockVal);
								byte bombVal = 0; byte.TryParse(erow["bombID"].ToString(), out bombVal);
								ushort sewVal = 0; ushort.TryParse(erow["sewID"].ToString(), out sewVal);
								byte forgeVal = 0; byte.TryParse(erow["forge"].ToString(), out forgeVal);
								character[pos].CopyFrom(eqInfo);
								character[pos].Ammt = 1;
								character[pos].Damage = dmgVal;
								character[pos].SocketID = sockVal;
								character[pos].BombID = bombVal;
								character[pos].SewID = sewVal;
								character[pos].Forge = forgeVal;
							}
						}
					}
				}
				return character;
			}
			DebugSystem.Write("CharacterDataBaseNo Character Data found for " + charID);
			return null;
		}

		public bool GetCharacterData(uint charID, ref Player t)
		{
			if (charID == 0 || t == null)
			{
				return false;
			}
			for (byte b = 1; b <= 6; b++)
			{
				if (t[b] != null)
				{
					t[b].Clear();
				}
			}
			DataTable dataTable = null;
			try
			{
				dataTable = GetDataTable("SELECT * FROM characters where charID = @cid", new DbParam("@cid", charID));
			}
			catch (MySqlException ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "GetCharacterData", "d:\\Wonderland-Private-Server-Develop\\wlo.pserver.core\\DataBase\\CharacterDataBase.cs", 966));
				throw;
			}
			if (dataTable != null && dataTable.Rows.Count > 0)
			{
				DataRow row0 = dataTable.Rows[0];
				uint cidVal = charID; uint.TryParse(row0["charID"].ToString(), out cidVal); t.CharID = cidVal;
				byte headVal = 0; byte.TryParse(row0["head"].ToString(), out headVal); t.Head = headVal;
				uint bodyVal = 0; uint.TryParse(row0["body"].ToString(), out bodyVal); t.Body = (BodyStyle)bodyVal;
				t.CharName = row0["name"].ToString();
				t.NickName = row0["nickname"].ToString();
				ushort mapVal = 10001; ushort.TryParse(row0["location_map"].ToString(), out mapVal); t.LoginMap = mapVal;
				ushort xVal = 0; ushort.TryParse(row0["location_x"].ToString(), out xVal); t.CurX = xVal;
				ushort yVal = 0; ushort.TryParse(row0["location_y"].ToString(), out yVal); t.CurY = yVal;
				ushort hc = 0; ushort.TryParse(row0["haircolor"].ToString(), out hc); t.HairColor = hc;
				ushort sc = 0; ushort.TryParse(row0["skincolor"].ToString(), out sc); t.SkinColor = sc;
				ushort cc = 0; ushort.TryParse(row0["clothingcolor"].ToString(), out cc); t.ClothingColor = cc;
				ushort ec = 0; ushort.TryParse(row0["eyecolor"].ToString(), out ec); t.EyeColor = ec;
				int goldVal = 0; int.TryParse(row0["gold"].ToString(), out goldVal); t.SetGold(goldVal);
				byte elemVal = 0; byte.TryParse(row0["element"].ToString(), out elemVal); t.Element = (Affinity)elemVal;
				byte jobVal = 0; byte.TryParse(row0["job"].ToString(), out jobVal); t.Job = (RebornJob)jobVal;
				if (dataTable.Columns.Contains("rebirth") && row0["rebirth"] != DBNull.Value)
				{
					byte rebVal = 0; byte.TryParse(row0["rebirth"].ToString(), out rebVal); t.Reborn = (rebVal != 0);
				}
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

				dataTable = GetDataTable("SELECT * FROM stats where charID = @cid", new DbParam("@cid", charID));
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
								t.Potential = pot;
								potLoaded = true;
							}
						}
						long num = 0;
						long.TryParse(dataRow["statID"].ToString(), out num);
						if (num == 25L)
						{
							int hpVal = 0; int.TryParse(dataRow["StatusUp"].ToString(), out hpVal);
							t.CurHP = hpVal;
						}
						else if (num == 26L)
						{
							ushort spVal = 0; ushort.TryParse(dataRow["StatusUp"].ToString(), out spVal);
							t.CurSP = spVal;
						}
						else if (num == 38L)
						{
							ushort ptVal = 0; ushort.TryParse(dataRow["StatusUp"].ToString(), out ptVal);
							t.SkillPoints = ptVal;
						}
						else if (num == 36L)
						{
							long expVal = 0; long.TryParse(dataRow["StatusUp"].ToString(), out expVal);
							t.TotalExp = Math.Max(0L, expVal);
						}
						else if (num == 27L || num == 28L || num == 29L || num == 30L || num == 33L)
						{
							ushort statVal = 0; ushort.TryParse(dataRow["StatusUp"].ToString(), out statVal);
							t.SetBaseStat((byte)num, statVal);
						}
					}
				}
				dataTable = GetDataTable("SELECT * FROM inventory where charID = @cid AND storID = 1", new DbParam("@cid", charID));
				if (dataTable != null && dataTable.Rows.Count > 0)
				{
					foreach (DataRow erow in dataTable.Rows)
					{
						ushort num2 = 0; ushort.TryParse(erow["itemID"].ToString(), out num2);
						byte pos = 0; byte.TryParse(erow["pos"].ToString(), out pos);
						if (num2 != 0 && pos >= 1 && pos <= 6)
						{
							PhxItemInfo eqInfo = ItemDat.GetItemByID(num2);
							if (eqInfo != null && eqInfo.ItemID != 0)
							{
								byte dmgVal = 0; byte.TryParse(erow["dmg"].ToString(), out dmgVal);
								ushort sockVal = 0; ushort.TryParse(erow["socketID"].ToString(), out sockVal);
								byte bombVal = 0; byte.TryParse(erow["bombID"].ToString(), out bombVal);
								ushort sewVal = 0; ushort.TryParse(erow["sewID"].ToString(), out sewVal);
								byte forgeVal = 0; byte.TryParse(erow["forge"].ToString(), out forgeVal);
								t[pos].CopyFrom(eqInfo);
								t[pos].Ammt = 1;
								t[pos].Damage = dmgVal;
								t[pos].SocketID = sockVal;
								t[pos].BombID = bombVal;
								t[pos].SewID = sewVal;
								t[pos].Forge = forgeVal;
							}
						}
					}
				}
				return true;
			}
			DebugSystem.Write("Character not found for " + charID);
			return false;
		}

		public bool WriteNewPlayer(uint charID, Player player)
		{
			if (charID == 0)
			{
				return false;
			}
			DataTable dataTable = null;
			DataRow[] array = new DataRow[0];
			EnsureRecordPointColumnsOnce();
			EnsureBankGoldColumnOnce();
			string safeName = player.CharName ?? "";
			string safeNick = player.NickName ?? "";
			Game.Maps.WarpData rec = player.RecordMap;
			ushort recMap = (rec != null) ? rec.DstMap : (ushort)0;
			ushort recX = (rec != null) ? rec.DstX_Axis : (ushort)0;
			ushort recY = (rec != null) ? rec.DstY_Axis : (ushort)0;
			try
			{
				ExecuteNonQuery(
					"INSERT INTO characters (charID, slot, head, body, name, name_clean, nickname, location_map, location_x, location_y, record_map, record_x, record_y, haircolor, skincolor, clothingcolor, eyecolor, gold, bankGold, element, rebirth, job, online) " +
					"VALUES (@cid, @slot, @head, @body, @name, @name_clean, @nick, @map, @x, @y, @rmap, @rx, @ry, @hc, @sc, @cc, @ec, @gold, @bankGold, @elem, @reb, @job, @online);",
					new DbParam("@cid", player.CharID),
					new DbParam("@slot", player.Slot),
					new DbParam("@head", player.Head),
					new DbParam("@body", (byte)player.Body),
					new DbParam("@name", safeName),
					new DbParam("@name_clean", safeName.ToLower()),
					new DbParam("@nick", safeNick),
					new DbParam("@map", player.LoginMap),
					new DbParam("@x", player.CurX),
					new DbParam("@y", player.CurY),
					new DbParam("@rmap", recMap),
					new DbParam("@rx", recX),
					new DbParam("@ry", recY),
					new DbParam("@hc", player.HairColor),
					new DbParam("@sc", player.SkinColor),
					new DbParam("@cc", player.ClothingColor),
					new DbParam("@ec", player.EyeColor),
					new DbParam("@gold", player.Gold),
					new DbParam("@bankGold", player.BankGold),
					new DbParam("@elem", (byte)player.Element),
					new DbParam("@reb", BitConverter.GetBytes(player.Reborn)[0]),
					new DbParam("@job", (byte)player.Job),
					new DbParam("@online", BitConverter.GetBytes(false)[0]));
			}
			catch (MySqlException ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "WriteNewPlayer", "d:\\Wonderland-Private-Server-Develop\\wlo.pserver.core\\DataBase\\CharacterDataBase.cs", 1075));
				return false;
			}
			try
			{
				dataTable = GetDataTable("SELECT * FROM charactersextdata where charID = @cid", new DbParam("@cid", charID));
			}
			catch (MySqlException ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "WriteNewPlayer", "d:\\Wonderland-Private-Server-Develop\\wlo.pserver.core\\DataBase\\CharacterDataBase.cs", 1082));
				return false;
			}
			Dictionary<string, object> dictionary2 = new Dictionary<string, object>();
			dictionary2.Add("charID", charID.ToString());
			dictionary2.Add("Settings", player.Settings.ToString());
			dictionary2.Add("Friends", "");
			dictionary2.Add("Guild", "0");
			dictionary2.Add("Mail", "");
			if (dataTable == null || dataTable.Rows.Count == 0)
			{
				try
				{
					Insert("charactersextdata", dictionary2);
				}
				catch (MySqlException ex)
				{
					DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "WriteNewPlayer", "d:\\Wonderland-Private-Server-Develop\\wlo.pserver.core\\DataBase\\CharacterDataBase.cs", 1094));
					throw;
				}
			}
			else
			{
				try
				{
					Update("charactersextdata", dictionary2, "charID = '" + charID + "';");
				}
				catch (MySqlException ex)
				{
					DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "WriteNewPlayer", "d:\\Wonderland-Private-Server-Develop\\wlo.pserver.core\\DataBase\\CharacterDataBase.cs", 1099));
					throw;
				}
			}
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
				dictionary2 = new Dictionary<string, object>();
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
			try
			{
				RunInTransaction(delegate(DbConnection conn, DbTransaction tx)
				{
					ExecuteNonQueryInTx(conn, tx, "DELETE FROM inventory WHERE charID = @cid;", new DbParam("@cid", charID));
					if (player.Inv != null && player.Inv.InventoryDBData != null)
					{
						string text = "";
						foreach (KeyValuePair<byte, uint[]> inventoryDBDatum in player.Inv.InventoryDBData)
						{
							text += string.Format("('{0}','{1}','0','{2}','{3}','{4}','{5}','{6}','{7}','{8}','{9}'),", inventoryDBDatum.Key, charID, inventoryDBDatum.Value[0], inventoryDBDatum.Value[1], inventoryDBDatum.Value[2], inventoryDBDatum.Value[3], inventoryDBDatum.Value[4], inventoryDBDatum.Value[5], inventoryDBDatum.Value[6], inventoryDBDatum.Value[7]);
						}
						if (text.Length > 0)
						{
							text = text.Substring(0, text.Length - 1) + ";";
							ExecuteNonQueryInTx(conn, tx, string.Format("INSERT INTO inventory (invIdx,charID,storID,itemID,dmg,qty,pos,socketID,bombID,sewID,forge) VALUES {0}", text));
						}
					}
					if (player.EqData != null)
					{
						string text = "";
						foreach (KeyValuePair<byte, uint[]> eqDatum in player.EqData)
						{
							text += string.Format("('{0}','{1}','1','{2}','{3}','{4}','{5}','{6}','{7}','{8}','{9}'),", eqDatum.Key, charID, eqDatum.Value[0], eqDatum.Value[1], eqDatum.Value[2], eqDatum.Value[3], eqDatum.Value[4], eqDatum.Value[5], eqDatum.Value[6], eqDatum.Value[7]);
						}
						if (text.Length > 0)
						{
							text = text.Substring(0, text.Length - 1) + ";";
							ExecuteNonQueryInTx(conn, tx, string.Format("INSERT INTO inventory (invIdx,charID,storID,itemID,dmg,qty,pos,socketID,bombID,sewID,forge) VALUES {0}", text));
						}
					}
				});
			}
			catch (MySqlException ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "WriteNewPlayer", "d:\\Wonderland-Private-Server-Develop\\wlo.pserver.core\\DataBase\\CharacterDataBase.cs", 1137));
				throw;
			}
			if (Cache.ContainsKey((int)charID))
			{
				Cache[(int)charID] = player;
			}
			return true;
		}

		public bool WritePlayer(uint charID, Player player)
		{
			bool isOffline = !Characters_Online.ContainsKey((int)charID);
			return WritePlayer(charID, player, isOffline);
		}

		public bool WritePlayer(uint charID, Player player, bool isOffline)
		{
			if (charID == 0 || player == null)
			{
				return false;
			}
			ushort saveMap = player.LoginMap;
			ushort saveX = player.CurX;
			ushort saveY = player.CurY;
			if (player.CurMap != null && player.CurMap.Type == MapType.RegularMap)
			{
				saveMap = (ushort)player.CurMap.MapID;
			}
			else if (player.PrevMap != null && player.PrevMap.DstMap != 0)
			{
				saveMap = player.PrevMap.DstMap;
				saveX = player.PrevMap.DstX_Axis;
				saveY = player.PrevMap.DstY_Axis;
			}
			if (Cache.ContainsKey((int)charID))
			{
				Cache[(int)charID] = player;
			}
			EnsureRecordPointColumnsOnce();
			EnsureBankGoldColumnOnce();
			Game.Maps.WarpData saveRec = player.RecordMap;
			ushort recMap = (saveRec != null) ? saveRec.DstMap : (ushort)0;
			ushort recX = (saveRec != null) ? saveRec.DstX_Axis : (ushort)0;
			ushort recY = (saveRec != null) ? saveRec.DstY_Axis : (ushort)0;
			ExecuteNonQuery(
				"UPDATE characters SET head = @head, body = @body, nickname = @nick, location_map = @map, location_x = @x, location_y = @y, " +
				"record_map = @rmap, record_x = @rx, record_y = @ry, " +
				"haircolor = @hc, skincolor = @sc, clothingcolor = @cc, eyecolor = @ec, gold = @gold, bankGold = @bankGold, element = @elem, rebirth = @reb, job = @job, online = @online " +
				"WHERE charID = @cid;",
				new DbParam("@head", player.Head),
				new DbParam("@body", (byte)player.Body),
				new DbParam("@nick", player.NickName ?? ""),
				new DbParam("@map", saveMap),
				new DbParam("@x", saveX),
				new DbParam("@y", saveY),
				new DbParam("@rmap", recMap),
				new DbParam("@rx", recX),
				new DbParam("@ry", recY),
				new DbParam("@hc", player.HairColor),
				new DbParam("@sc", player.SkinColor),
				new DbParam("@cc", player.ClothingColor),
				new DbParam("@ec", player.EyeColor),
				new DbParam("@gold", player.Gold),
				new DbParam("@bankGold", player.BankGold),
				new DbParam("@elem", (byte)player.Element),
				new DbParam("@reb", BitConverter.GetBytes(player.Reborn)[0]),
				new DbParam("@job", (byte)player.Job),
				new DbParam("@online", isOffline ? 0 : 1),
				new DbParam("@cid", charID));

			try
			{
				Dictionary<byte, uint[]> invData = (player.Inv != null) ? player.Inv.InventoryDBData : null;
				RunInTransaction(delegate(DbConnection conn, DbTransaction tx)
				{
					ExecuteNonQueryInTx(conn, tx, "DELETE FROM inventory WHERE charID = @cid AND storID = 0;", new DbParam("@cid", charID));
					if (invData != null)
					{
						foreach (KeyValuePair<byte, uint[]> inventoryDBDatum in invData)
						{
							if (inventoryDBDatum.Value[0] != 0)
							{
								ExecuteNonQueryInTx(conn, tx,
									"INSERT INTO inventory (invIdx,charID,storID,itemID,dmg,qty,pos,socketID,bombID,sewID,forge) VALUES(@idx,@cid,0,@iid,@dmg,@qty,@pos,@sock,@bomb,@sew,@forge);",
									new DbParam("@idx", inventoryDBDatum.Key),
									new DbParam("@cid", charID),
									new DbParam("@iid", inventoryDBDatum.Value[0]),
									new DbParam("@dmg", inventoryDBDatum.Value[1]),
									new DbParam("@qty", inventoryDBDatum.Value[2]),
									new DbParam("@pos", inventoryDBDatum.Value[3]),
									new DbParam("@sock", inventoryDBDatum.Value[4]),
									new DbParam("@bomb", inventoryDBDatum.Value[5]),
									new DbParam("@sew", inventoryDBDatum.Value[6]),
									new DbParam("@forge", inventoryDBDatum.Value[7]));
							}
						}
					}
				});
			}
			catch (Exception ex)
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_writeplayer_debug.log"), string.Concat("[INV] ", DateTime.Now.ToString("HH:mm:ss"), " ", ex, "\r\n"));
				}
				catch
				{
				}
			}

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

			try
			{
				Dictionary<byte, uint[]> eqData = player.EqData;
				RunInTransaction(delegate(DbConnection conn, DbTransaction tx)
				{
					ExecuteNonQueryInTx(conn, tx, "DELETE FROM inventory WHERE charID = @cid AND storID = 1;", new DbParam("@cid", charID));
					if (eqData != null)
					{
						foreach (KeyValuePair<byte, uint[]> eqDatum in eqData)
						{
							if (eqDatum.Value[0] != 0)
							{
								ExecuteNonQueryInTx(conn, tx,
									"INSERT INTO inventory (invIdx,charID,storID,itemID,dmg,qty,pos,socketID,bombID,sewID,forge) VALUES(@idx,@cid,1,@iid,@dmg,@qty,@pos,@sock,@bomb,@sew,@forge);",
									new DbParam("@idx", eqDatum.Key),
									new DbParam("@cid", charID),
									new DbParam("@iid", eqDatum.Value[0]),
									new DbParam("@dmg", eqDatum.Value[1]),
									new DbParam("@qty", eqDatum.Value[2]),
									new DbParam("@pos", eqDatum.Value[3]),
									new DbParam("@sock", eqDatum.Value[4]),
									new DbParam("@bomb", eqDatum.Value[5]),
									new DbParam("@sew", eqDatum.Value[6]),
									new DbParam("@forge", eqDatum.Value[7]));
							}
						}
					}
				});
			}
			catch (Exception ex)
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_writeplayer_debug.log"), string.Concat("[EQ] ", DateTime.Now.ToString("HH:mm:ss"), " ", ex, "\r\n"));
				}
				catch
				{
				}
			}

			try
			{
				Dictionary<byte, uint[]> storData = (player.Storage != null) ? player.Storage.InventoryDBData : null;
				RunInTransaction(delegate(DbConnection conn, DbTransaction tx)
				{
					ExecuteNonQueryInTx(conn, tx, "DELETE FROM inventory WHERE charID = @cid AND storID = 2;", new DbParam("@cid", charID));
					if (storData != null)
					{
						foreach (KeyValuePair<byte, uint[]> inventoryDBDatum2 in storData)
						{
							if (inventoryDBDatum2.Value[0] != 0)
							{
								ExecuteNonQueryInTx(conn, tx,
									"INSERT INTO inventory (invIdx,charID,storID,itemID,dmg,qty,pos,socketID,bombID,sewID,forge) VALUES(@idx,@cid,2,@iid,@dmg,@qty,@pos,@sock,@bomb,@sew,@forge);",
									new DbParam("@idx", inventoryDBDatum2.Key),
									new DbParam("@cid", charID),
									new DbParam("@iid", inventoryDBDatum2.Value[0]),
									new DbParam("@dmg", inventoryDBDatum2.Value[1]),
									new DbParam("@qty", inventoryDBDatum2.Value[2]),
									new DbParam("@pos", inventoryDBDatum2.Value[3]),
									new DbParam("@sock", inventoryDBDatum2.Value[4]),
									new DbParam("@bomb", inventoryDBDatum2.Value[5]),
									new DbParam("@sew", inventoryDBDatum2.Value[6]),
									new DbParam("@forge", inventoryDBDatum2.Value[7]));
							}
						}
					}
				});
			}
			catch (Exception ex)
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_writeplayer_debug.log"), string.Concat("[STOR] ", DateTime.Now.ToString("HH:mm:ss"), " ", ex, "\r\n"));
				}
				catch
				{
				}
			}

			if (Cache.ContainsKey((int)charID))
			{
				Cache[(int)charID] = player;
			}
			try
			{
				string friendsCsv = player.SerializeFriends();
				int extRows = ExecuteNonQuery(
					"UPDATE charactersextdata SET Settings = @set, Friends = @fr WHERE charID = @cid;",
					new DbParam("@set", player.Settings != null ? player.Settings.ToString() : ""),
					new DbParam("@fr", friendsCsv ?? ""),
					new DbParam("@cid", charID));
				if (extRows == 0)
				{
					ExecuteNonQuery(
						"INSERT INTO charactersextdata (charID, Settings, Friends, Guild, Mail) VALUES(@cid, @set, @fr, '0', '');",
						new DbParam("@cid", charID),
						new DbParam("@set", player.Settings != null ? player.Settings.ToString() : ""),
						new DbParam("@fr", friendsCsv ?? ""));
				}
			}
			catch (Exception ex)
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_writeplayer_debug.log"), string.Concat("[EXT] ", DateTime.Now.ToString("HH:mm:ss"), " ", ex, "\r\n"));
				}
				catch
				{
				}
			}

			try
			{
				List<KeyValuePair<ushort, int>> qFlags = player.GetQuestFlagsSnapshot();
				RunInTransaction(delegate(DbConnection conn, DbTransaction tx)
				{
					ExecuteNonQueryInTx(conn, tx, "DELETE FROM charquest WHERE charID = @cid;", new DbParam("@cid", charID));
					for (int qi = 0; qi < qFlags.Count; qi++)
					{
						if (qFlags[qi].Value != 0)
						{
							ExecuteNonQueryInTx(conn, tx,
								"INSERT INTO charquest (charID, quest_started, quest_pos) VALUES(@cid, @qid, @qpos);",
								new DbParam("@cid", charID),
								new DbParam("@qid", qFlags[qi].Key),
								new DbParam("@qpos", qFlags[qi].Value));
						}
					}
				});
			}
			catch (Exception ex)
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_writeplayer_debug.log"), string.Concat("[QUEST] ", DateTime.Now.ToString("HH:mm:ss"), " ", ex, "\r\n"));
				}
				catch
				{
				}
			}

			try
			{
				List<KeyValuePair<ushort, ushort>> unlocks = player.GetUnlocksSnapshot();
				RunInTransaction(delegate(DbConnection conn, DbTransaction tx)
				{
					ExecuteNonQueryInTx(conn, tx, "DELETE FROM charunlocks WHERE charID = @cid;", new DbParam("@cid", charID));
					for (int ui = 0; ui < unlocks.Count; ui++)
					{
						ExecuteNonQueryInTx(conn, tx,
							"INSERT INTO charunlocks (charID, maploc, clickID) VALUES(@cid, @map, @click);",
							new DbParam("@cid", charID),
							new DbParam("@map", unlocks[ui].Key),
							new DbParam("@click", unlocks[ui].Value));
					}
				});
			}
			catch (Exception ex)
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_writeplayer_debug.log"), string.Concat("[UNLOCK] ", DateTime.Now.ToString("HH:mm:ss"), " ", ex, "\r\n"));
				}
				catch
				{
				}
			}

			try
			{
				Dictionary<ushort, byte> skills = player.GetSkillsSnapshot();
				RunInTransaction(delegate(DbConnection conn, DbTransaction tx)
				{
					ExecuteNonQueryInTx(conn, tx, "DELETE FROM charskills WHERE charID = @cid;", new DbParam("@cid", charID));
					foreach (KeyValuePair<ushort, byte> kv in skills)
					{
						if (kv.Key != 0 && kv.Value > 0)
						{
							ExecuteNonQueryInTx(conn, tx,
								"INSERT INTO charskills (charID, skillID, level, exp) VALUES(@cid, @sid, @lv, @exp);",
								new DbParam("@cid", charID),
								new DbParam("@sid", kv.Key),
								new DbParam("@lv", kv.Value),
								new DbParam("@exp", player.GetSkillExp(kv.Key)));
						}
					}
				});
			}
			catch (Exception ex)
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_writeplayer_debug.log"), string.Concat("[SKILLS] ", DateTime.Now.ToString("HH:mm:ss"), " ", ex, "\r\n"));
				}
				catch
				{
				}
			}

			try
			{
				SavePets(charID, player.GetPetsSnapshot());
			}
			catch (Exception ex)
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_writeplayer_debug.log"), string.Concat("[PETS] ", DateTime.Now.ToString("HH:mm:ss"), " ", ex, "\r\n"));
				}
				catch
				{
				}
			}

			try
			{
				if (player.Tent != null)
				{
					SaveTent(charID, player.Tent);
				}
			}
			catch (Exception ex)
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_writeplayer_debug.log"), string.Concat("[TENT] ", DateTime.Now.ToString("HH:mm:ss"), " ", ex, "\r\n"));
				}
				catch
				{
				}
			}
			return true;
		}

		public void UpdatePosition(uint charID, ushort mapID, ushort x, ushort y)
		{
			try
			{
				ExecuteNonQuery("UPDATE characters SET location_map = @map, location_x = @x, location_y = @y WHERE charID = @cid",
					new DbParam("@map", mapID), new DbParam("@x", x), new DbParam("@y", y), new DbParam("@cid", charID));
			}
			catch (Exception ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "UpdatePosition", "d:\\Wonderland-Private-Server-Develop\\wlo.pserver.core\\DataBase\\CharacterDataBase.cs", 1295));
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

		public void SendOnlineCharacters(Player src)
		{
			if (src == null) return;
			foreach (Type item in from c in Assembly.GetExecutingAssembly().GetTypes()
				where c.IsClass && c.IsSubclassOf(typeof(GmBot))
				select c)
			{
				GmBot gmBot = Activator.CreateInstance(item) as GmBot;
				if (gmBot == null) continue;
				SendPacket sendPacket = new SendPacket(17652);
				sendPacket.Pack8(4);
				sendPacket.Pack32(gmBot.CharID);
				sendPacket.Pack8((byte)gmBot.Body);
				sendPacket.Pack8((byte)gmBot.Element);
				sendPacket.Pack8(gmBot.Level);
				sendPacket.Pack16(10019);
				sendPacket.Pack16(722);
				sendPacket.Pack16(995);
				sendPacket.Pack8(0);
				sendPacket.Pack16(gmBot.Head);
				sendPacket.Pack16(gmBot.HairColor);
				sendPacket.Pack16(gmBot.SkinColor);
				sendPacket.Pack16(gmBot.ClothingColor);
				sendPacket.Pack16(gmBot.EyeColor);
				sendPacket.Pack8(gmBot.WornCount);
				sendPacket.PackArray(gmBot.Worn_Equips);
				sendPacket.Pack32(0u);
				sendPacket.Pack8(0);
				sendPacket.PackBool(gmBot.Reborn);
				sendPacket.Pack8((byte)gmBot.Job);
				sendPacket.PackString(gmBot.CharName);
				sendPacket.PackString(gmBot.NickName);
				sendPacket.Pack8(byte.MaxValue);
				src.Send(sendPacket);
			}
			foreach (Character value in Characters_Online.Values)
			{
				if (value == null || value.CurMap == null) continue;
				SendPacket sendPacket = new SendPacket(17652);
				sendPacket.Pack8(4);
				sendPacket.Pack32(value.CharID);
				sendPacket.Pack8((byte)value.Body);
				sendPacket.Pack8((byte)value.Element);
				sendPacket.Pack8(value.Level);
				sendPacket.Pack16((ushort)value.CurMap.MapID);
				sendPacket.Pack16(value.CurX);
				sendPacket.Pack16(value.CurY);
				sendPacket.Pack8(0);
				sendPacket.Pack8(value.Head);
				sendPacket.Pack8(0);
				sendPacket.Pack16(value.HairColor);
				sendPacket.Pack16(value.SkinColor);
				sendPacket.Pack16(value.ClothingColor);
				sendPacket.Pack16(value.EyeColor);
				sendPacket.Pack8(value.WornCount);
				sendPacket.PackArray(value.Worn_Equips);
				sendPacket.Pack32(0u);
				sendPacket.Pack8(0);
				sendPacket.PackBool(value.Reborn);
				sendPacket.Pack8((byte)value.Job);
				sendPacket.PackString(value.CharName);
				sendPacket.PackString(value.NickName);
				sendPacket.Pack8(byte.MaxValue);
				src.Send(sendPacket);
			}
		}

		public Player GetOnlinePlayer(uint charID)
		{
			if (charID == 0) return null;
			Character ch;
			if (Characters_Online.TryGetValue((int)charID, out ch))
			{
				return ch as Player;
			}
			return null;
		}

		public Player GetOnlinePlayerByName(string name)
		{
			if (string.IsNullOrEmpty(name)) return null;
			foreach (Character ch in Characters_Online.Values)
			{
				Player p = ch as Player;
				if (p != null && string.Equals(p.CharName, name, StringComparison.OrdinalIgnoreCase))
				{
					return p;
				}
			}
			return null;
		}

		public List<Player> GetAllOnlinePlayers()
		{
			List<Player> list = new List<Player>();
			foreach (Character ch in Characters_Online.Values)
			{
				Player p = ch as Player;
				if (p != null) list.Add(p);
			}
			return list;
		}

		public void FlushAndReplaceOnline(Player newPlayer)
		{
			if (newPlayer == null || newPlayer.CharID == 0) return;
			Player existingPlayer = null;
			lock (_onlineLifecycleLock)
			{
				Character existing;
				if (Characters_Online.TryGetValue((int)newPlayer.CharID, out existing) && !object.ReferenceEquals(existing, newPlayer))
				{
					Character removed;
					if (Characters_Online.TryRemove((int)newPlayer.CharID, out removed))
					{
						existingPlayer = removed as Player;
					}
				}
			}
			if (existingPlayer != null)
			{
				try
				{
					WritePlayer(existingPlayer.CharID, existingPlayer, true);
				}
				catch (Exception ex)
				{
					DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "FlushAndReplaceOnline", "CharacterDataBase.cs", 0));
				}
				try
				{
					existingPlayer.Disconnect();
				}
				catch
				{
				}
			}
		}

		public void OnCharacterJoin(Player src)
		{
			if (src == null || src.CharID == 0) return;
			lock (_onlineLifecycleLock)
			{
				Characters_Online[(int)src.CharID] = src;
			}
		}

		public void OnCharacterLeave(Player src)
		{
			if (src == null || src.CharID == 0) return;
			bool removedSelf = false;
			lock (_onlineLifecycleLock)
			{
				Character existing;
				if (Characters_Online.TryGetValue((int)src.CharID, out existing) && object.ReferenceEquals(existing, src))
				{
					Character value;
					removedSelf = Characters_Online.TryRemove((int)src.CharID, out value);
				}
			}
			if (!removedSelf)
			{
				return;
			}
			try
			{
				WritePlayer(src.CharID, src, true);
			}
			catch (Exception ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "OnCharacterLeave", "d:\\Wonderland-Private-Server-Develop\\wlo.pserver.core\\DataBase\\CharacterDataBase.cs", 1383));
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_writeplayer_debug.log"), string.Concat("[LEAVE] ", DateTime.Now.ToString("HH:mm:ss"), " ", ex, "\r\n"));
				}
				catch
				{
				}
			}
		}
	}
}
