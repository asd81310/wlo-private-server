using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Data.SQLite;
using System.Globalization;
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

		public PhxItemDat ItemDat { private get; set; }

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
			string[] tables = new string[] { "characters", "stats", "inventory", "charactersextdata", "chartent", "chartentitems", "chartentstorage", "charquest", "charunlocks", "charskills", "charpets", "charpetstorage", "charstate" };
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

				LoadCharacterStats(charID, character, false);
				LoadCharacterEquipment(charID, character);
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
			ClearCharacterEquipment(t);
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
				LoadPlayerRecordPointAndBankGold(dataTable, row0, t);
				LoadPlayerTimedBuffs(dataTable, row0, t);
				LoadSavedWarp(charID, t);

				LoadCharacterStats(charID, t, true);
				LoadCharacterEquipment(charID, t);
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
			EnsureTimedBuffColumnsOnce();
			string safeName = player.CharName ?? "";
			string safeNick = player.NickName ?? "";
			ushort recMap;
			ushort recX;
			ushort recY;
			ExtractRecordPoint(player.RecordMap, out recMap, out recX, out recY);
			double expBoostMult;
			int expBoostRemSec;
			int peaceRamenRemSec;
			ExtractTimedBuffs(player, out expBoostMult, out expBoostRemSec, out peaceRamenRemSec);
			int remoteRemSec = (player.RemoteRemainingSec > 0) ? player.RemoteRemainingSec : 0;
			int remoteCloakRemSec = (player.RemoteCloakRemSec > 0) ? player.RemoteCloakRemSec : 0;
			try
			{
				ExecuteNonQuery(
					"INSERT INTO characters (charID, slot, head, body, name, name_clean, nickname, location_map, location_x, location_y, record_map, record_x, record_y, haircolor, skincolor, clothingcolor, eyecolor, gold, bankGold, element, rebirth, job, online, exp_boost_mult, exp_boost_rem_sec, peace_ramen_rem_sec, remote_rem_sec, remote_cloak_rem_sec) " +
					"VALUES (@cid, @slot, @head, @body, @name, @name_clean, @nick, @map, @x, @y, @rmap, @rx, @ry, @hc, @sc, @cc, @ec, @gold, @bankGold, @elem, @reb, @job, @online, @ebm, @ebr, @prr, @rrm, @rcr);",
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
					new DbParam("@online", BitConverter.GetBytes(false)[0]),
					new DbParam("@ebm", expBoostMult.ToString(CultureInfo.InvariantCulture)),
					new DbParam("@ebr", expBoostRemSec),
					new DbParam("@prr", peaceRamenRemSec),
					new DbParam("@rrm", remoteRemSec),
					new DbParam("@rcr", remoteCloakRemSec));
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
			SaveNewPlayerStats(charID, player);
			SaveNewPlayerInventoryAndEquipment(charID, player);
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
			EnsureTimedBuffColumnsOnce();
			ushort recMap;
			ushort recX;
			ushort recY;
			ExtractRecordPoint(player.RecordMap, out recMap, out recX, out recY);
			double expBoostMult;
			int expBoostRemSec;
			int peaceRamenRemSec;
			ExtractTimedBuffs(player, out expBoostMult, out expBoostRemSec, out peaceRamenRemSec);
			int remoteRemSec = (player.RemoteRemainingSec > 0) ? player.RemoteRemainingSec : 0;
			int remoteCloakRemSec = (player.RemoteCloakRemSec > 0) ? player.RemoteCloakRemSec : 0;
			ExecuteNonQuery(
				"UPDATE characters SET head = @head, body = @body, nickname = @nick, location_map = @map, location_x = @x, location_y = @y, " +
				"record_map = @rmap, record_x = @rx, record_y = @ry, " +
				"haircolor = @hc, skincolor = @sc, clothingcolor = @cc, eyecolor = @ec, gold = @gold, bankGold = @bankGold, element = @elem, rebirth = @reb, job = @job, online = @online, " +
				"exp_boost_mult = @ebm, exp_boost_rem_sec = @ebr, peace_ramen_rem_sec = @prr, remote_rem_sec = @rrm, remote_cloak_rem_sec = @rcr " +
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
				new DbParam("@ebm", expBoostMult.ToString(CultureInfo.InvariantCulture)),
				new DbParam("@ebr", expBoostRemSec),
				new DbParam("@prr", peaceRamenRemSec),
				new DbParam("@rrm", remoteRemSec),
				new DbParam("@rcr", remoteCloakRemSec),
				new DbParam("@cid", charID));

			SavePlayerInventory(charID, player);
			SavePlayerStats(charID, player);
			SavePlayerEquipment(charID, player);
			SavePlayerStorage(charID, player);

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

			try
			{
				SaveSavedWarp(charID, player.SavedWarpMapId, player.SavedWarpX, player.SavedWarpY);
			}
			catch (Exception ex)
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_writeplayer_debug.log"), string.Concat("[SAVEDWARP] ", DateTime.Now.ToString("HH:mm:ss"), " ", ex, "\r\n"));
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

		public static Action<Player> OnSessionEvicted;

		public void FlushAndReplaceOnline(Player newPlayer)
		{
			FlushAndReplaceOnline(newPlayer, OnSessionEvicted);
		}

		public void FlushAndReplaceOnline(Player newPlayer, Action<Player> onEvicted)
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
				if (onEvicted != null)
				{
					try
					{
						onEvicted(existingPlayer);
					}
					catch
					{
					}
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

		private bool _timedBuffColsEnsured;
		private readonly object _timedBuffSchemaLock = new object();

		private void EnsureTimedBuffColumnsOnce()
		{
			if (_timedBuffColsEnsured) return;
			lock (_timedBuffSchemaLock)
			{
				if (_timedBuffColsEnsured) return;
				try
				{
					EnsureTimedBuffColumns();
					_timedBuffColsEnsured = true;
				}
				catch
				{
				}
			}
		}

		private static void ExtractTimedBuffs(Player player, out double expBoostMult, out int expBoostRemSec, out int peaceRamenRemSec)
		{
			expBoostMult = 0.0;
			expBoostRemSec = 0;
			peaceRamenRemSec = 0;
			if (player == null) return;

			DateTime nowLocal = DateTime.Now;
			if (player.ExpBoostMultiplier > 0.0 && player.ExpBoostUntil > nowLocal)
			{
				double remExp = (player.ExpBoostUntil - nowLocal).TotalSeconds;
				if (remExp > 0.0)
				{
					expBoostMult = player.ExpBoostMultiplier;
					expBoostRemSec = (remExp > (double)int.MaxValue) ? int.MaxValue : (int)Math.Ceiling(remExp);
				}
			}

			DateTime nowUtc = DateTime.UtcNow;
			if (player.PeaceRamenUntilUtc > nowUtc)
			{
				double remPeace = (player.PeaceRamenUntilUtc - nowUtc).TotalSeconds;
				if (remPeace > 0.0)
				{
					peaceRamenRemSec = (remPeace > (double)int.MaxValue) ? int.MaxValue : (int)Math.Ceiling(remPeace);
				}
			}
		}

		public static void LoadPlayerTimedBuffs(DataTable dataTable, DataRow row0, Player t)
		{
			if (dataTable == null || row0 == null || t == null) return;
			t.ExpBoostMultiplier = 0.0;
			t.ExpBoostUntil = DateTime.MinValue;
			t.PeaceRamenUntilUtc = DateTime.MinValue;

			double multVal = 0.0;
			if (dataTable.Columns.Contains("exp_boost_mult") && row0["exp_boost_mult"] != DBNull.Value)
			{
				string s = row0["exp_boost_mult"].ToString();
				if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out multVal))
				{
					double.TryParse(s, out multVal);
				}
			}

			int expRemSec = 0;
			if (dataTable.Columns.Contains("exp_boost_rem_sec") && row0["exp_boost_rem_sec"] != DBNull.Value)
			{
				int.TryParse(row0["exp_boost_rem_sec"].ToString(), out expRemSec);
			}

			if (multVal > 0.0 && expRemSec > 0)
			{
				t.ExpBoostMultiplier = multVal;
				t.ExpBoostUntil = DateTime.Now.AddSeconds(expRemSec);
			}

			int peaceRemSec = 0;
			if (dataTable.Columns.Contains("peace_ramen_rem_sec") && row0["peace_ramen_rem_sec"] != DBNull.Value)
			{
				int.TryParse(row0["peace_ramen_rem_sec"].ToString(), out peaceRemSec);
			}

			if (peaceRemSec > 0)
			{
				t.PeaceRamenUntilUtc = DateTime.UtcNow.AddSeconds(peaceRemSec);
			}

			if (dataTable.Columns.Contains("remote_rem_sec"))
			{
				int remoteRemSec = 3600;
				if (row0["remote_rem_sec"] != DBNull.Value && int.TryParse(row0["remote_rem_sec"].ToString(), out remoteRemSec))
				{
					t.RemoteRemainingSec = (remoteRemSec > 0) ? remoteRemSec : 0;
				}
				else
				{
					t.RemoteRemainingSec = 3600;
				}
			}

			if (dataTable.Columns.Contains("remote_cloak_rem_sec"))
			{
				int remoteCloakRemSec = 0;
				if (row0["remote_cloak_rem_sec"] != DBNull.Value)
				{
					int.TryParse(row0["remote_cloak_rem_sec"].ToString(), out remoteCloakRemSec);
				}
				t.RemoteCloakRemSec = (remoteCloakRemSec > 0) ? remoteCloakRemSec : 0;
			}
		}

		public bool LoadTimedBuffs(uint charID, Player t)
		{
			if (charID == 0 || t == null) return false;
			try
			{
				EnsureTimedBuffColumnsOnce();
				DataTable dt = GetDataTable(
					"SELECT exp_boost_mult, exp_boost_rem_sec, peace_ramen_rem_sec, remote_rem_sec, remote_cloak_rem_sec FROM characters WHERE charID = @cid",
					new DbParam("@cid", charID));
				if (dt == null || dt.Rows.Count == 0) return false;
				LoadPlayerTimedBuffs(dt, dt.Rows[0], t);
				return true;
			}
			catch
			{
				return false;
			}
		}
	}
}
