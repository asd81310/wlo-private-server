using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.IO;
using DataFiles;
using Game;
using MySql.Data.MySqlClient;
using RCLibrary.Core;

namespace DataBase
{
	public sealed partial class CharacterDataBase : RCLibrary.Core.DataBase
	{
		private void ClearCharacterEquipment(Character character)
		{
			if (character == null) return;
			for (byte b = 1; b <= 6; b++)
			{
				if (character[b] != null)
				{
					character[b].Clear();
				}
			}
		}

		private void LoadCharacterEquipment(uint charID, Character character)
		{
			if (charID == 0 || character == null) return;
			DataTable dataTable = GetDataTable("SELECT * FROM inventory where charID = @cid AND storID = 1", new DbParam("@cid", charID));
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
		}

		private static string BuildInventoryValuesClause(uint charID, byte storID, Dictionary<byte, uint[]> items)
		{
			if (items == null) return "";
			string text = "";
			foreach (KeyValuePair<byte, uint[]> entry in items)
			{
				text += string.Format("('{0}','{1}','{2}','{3}','{4}','{5}','{6}','{7}','{8}','{9}','{10}'),",
					entry.Key, charID, storID, entry.Value[0], entry.Value[1], entry.Value[2], entry.Value[3], entry.Value[4], entry.Value[5], entry.Value[6], entry.Value[7]);
			}
			if (text.Length > 0)
			{
				text = text.Substring(0, text.Length - 1) + ";";
			}
			return text;
		}

		private void SaveNewPlayerInventoryAndEquipment(uint charID, Player player)
		{
			try
			{
				RunInTransaction(delegate(DbConnection conn, DbTransaction tx)
				{
					ExecuteNonQueryInTx(conn, tx, "DELETE FROM inventory WHERE charID = @cid;", new DbParam("@cid", charID));
					if (player.Inv != null && player.Inv.InventoryDBData != null)
					{
						string text = BuildInventoryValuesClause(charID, 0, player.Inv.InventoryDBData);
						if (text.Length > 0)
						{
							ExecuteNonQueryInTx(conn, tx, string.Format("INSERT INTO inventory (invIdx,charID,storID,itemID,dmg,qty,pos,socketID,bombID,sewID,forge) VALUES {0}", text));
						}
					}
					if (player.EqData != null)
					{
						string text = BuildInventoryValuesClause(charID, 1, player.EqData);
						if (text.Length > 0)
						{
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
		}

		private void SaveInventoryPartition(uint charID, byte storID, Dictionary<byte, uint[]> items, string logTag)
		{
			try
			{
				RunInTransaction(delegate(DbConnection conn, DbTransaction tx)
				{
					ExecuteNonQueryInTx(conn, tx, "DELETE FROM inventory WHERE charID = @cid AND storID = " + storID + ";", new DbParam("@cid", charID));
					if (items != null)
					{
						string insertSql = "INSERT INTO inventory (invIdx,charID,storID,itemID,dmg,qty,pos,socketID,bombID,sewID,forge) VALUES(@idx,@cid," + storID + ",@iid,@dmg,@qty,@pos,@sock,@bomb,@sew,@forge);";
						foreach (KeyValuePair<byte, uint[]> entry in items)
						{
							if (entry.Value[0] != 0)
							{
								ExecuteNonQueryInTx(conn, tx,
									insertSql,
									new DbParam("@idx", entry.Key),
									new DbParam("@cid", charID),
									new DbParam("@iid", entry.Value[0]),
									new DbParam("@dmg", entry.Value[1]),
									new DbParam("@qty", entry.Value[2]),
									new DbParam("@pos", entry.Value[3]),
									new DbParam("@sock", entry.Value[4]),
									new DbParam("@bomb", entry.Value[5]),
									new DbParam("@sew", entry.Value[6]),
									new DbParam("@forge", entry.Value[7]));
							}
						}
					}
				});
			}
			catch (Exception ex)
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_writeplayer_debug.log"), string.Concat(logTag, " ", DateTime.Now.ToString("HH:mm:ss"), " ", ex, "\r\n"));
				}
				catch
				{
				}
			}
		}

		private void SavePlayerInventory(uint charID, Player player)
		{
			Dictionary<byte, uint[]> invData = (player.Inv != null) ? player.Inv.InventoryDBData : null;
			SaveInventoryPartition(charID, 0, invData, "[INV]");
		}

		private void SavePlayerEquipment(uint charID, Player player)
		{
			SaveInventoryPartition(charID, 1, player.EqData, "[EQ]");
		}

		private void SavePlayerStorage(uint charID, Player player)
		{
			Dictionary<byte, uint[]> storData = (player.Storage != null) ? player.Storage.InventoryDBData : null;
			SaveInventoryPartition(charID, 2, storData, "[STOR]");
		}
	}
}
