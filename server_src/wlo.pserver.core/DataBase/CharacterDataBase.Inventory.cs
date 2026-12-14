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
		private const byte MaxInventorySlot = 50;
		private const byte MaxEquipmentSlot = 6;
		private volatile bool _inventoryChargeColumnEnsured;
		private readonly object _inventoryChargeColumnLock = new object();

		private void EnsureInventoryChargeColumnOnce()
		{
			if (_inventoryChargeColumnEnsured) return;
			lock (_inventoryChargeColumnLock)
			{
				if (_inventoryChargeColumnEnsured) return;
				try
				{
					EnsureInventoryChargeColumn();
				}
				catch
				{
				}
				_inventoryChargeColumnEnsured = true;
			}
		}

		private void ClearCharacterEquipment(Character character)
		{
			if (character == null) return;
			for (byte b = 1; b <= MaxEquipmentSlot; b++)
			{
				if (character[b] != null)
				{
					character[b].Clear();
				}
			}
		}

		private void LoadCharacterEquipment(uint charID, Character character)
		{
			if (charID == 0 || character == null || ItemDat == null) return;
			DataTable dataTable = GetDataTable("SELECT * FROM inventory where charID = @cid AND storID = 1", new DbParam("@cid", charID));
			if (dataTable == null || dataTable.Rows.Count == 0) return;

			foreach (DataRow erow in dataTable.Rows)
			{
				try
				{
					ushort itemId;
					byte pos;
					if (!TryGetUShort(dataTable, erow, "itemID", out itemId) || itemId == 0) continue;
					if (!TryGetByte(dataTable, erow, "pos", out pos) || pos < 1 || pos > MaxEquipmentSlot) continue;
					if (character[pos] == null) continue;

					PhxItemInfo eqInfo = ItemDat.GetItemByID(itemId);
					if (eqInfo == null || eqInfo.ItemID == 0) continue;

					byte dmgVal;
					ushort sockVal;
					byte bombVal;
					ushort sewVal;
					byte forgeVal;
					TryGetByte(dataTable, erow, "dmg", out dmgVal);
					TryGetUShort(dataTable, erow, "socketID", out sockVal);
					TryGetByte(dataTable, erow, "bombID", out bombVal);
					TryGetUShort(dataTable, erow, "sewID", out sewVal);
					TryGetByte(dataTable, erow, "forge", out forgeVal);

					character[pos].CopyFrom(eqInfo);
					character[pos].Ammt = 1;
					character[pos].Damage = dmgVal;
					character[pos].SocketID = sockVal;
					character[pos].BombID = bombVal;
					character[pos].SewID = sewVal;
					character[pos].Forge = forgeVal;
				}
				catch
				{
				}
			}
		}

		private void InsertInventoryItemsInTx(DbConnection conn, DbTransaction tx, uint charID, byte storID, Dictionary<byte, uint[]> items)
		{
			if (charID == 0 || items == null || items.Count == 0) return;
			byte maxSlot;
			if (storID == 1)
			{
				maxSlot = MaxEquipmentSlot;
			}
			else if (storID == 0 || storID == 2)
			{
				maxSlot = MaxInventorySlot;
			}
			else
			{
				return;
			}

			const string insertSql = "INSERT INTO inventory (invIdx,charID,storID,itemID,dmg,qty,pos,socketID,bombID,sewID,forge,charge) VALUES(@idx,@cid,@stor,@iid,@dmg,@qty,@pos,@sock,@bomb,@sew,@forge,@charge);";
			foreach (KeyValuePair<byte, uint[]> entry in items)
			{
				if (entry.Key < 1 || entry.Key > maxSlot) continue;
				uint[] vals = entry.Value;
				if (vals == null || vals.Length < 8 || vals[0] == 0u) continue;
				if (vals[3] < 1u || vals[3] > (uint)maxSlot) continue;
				uint chargeVal = (vals.Length > 8) ? vals[8] : 0u;

				ExecuteNonQueryInTx(conn, tx,
					insertSql,
					new DbParam("@idx", entry.Key),
					new DbParam("@cid", charID),
					new DbParam("@stor", storID),
					new DbParam("@iid", vals[0]),
					new DbParam("@dmg", vals[1]),
					new DbParam("@qty", vals[2]),
					new DbParam("@pos", vals[3]),
					new DbParam("@sock", vals[4]),
					new DbParam("@bomb", vals[5]),
					new DbParam("@sew", vals[6]),
					new DbParam("@forge", vals[7]),
					new DbParam("@charge", chargeVal));
			}
		}

		private void SaveNewPlayerInventoryAndEquipment(uint charID, Player player)
		{
			if (charID == 0 || player == null) return;
			EnsureInventoryChargeColumnOnce();
			try
			{
				RunInTransaction(delegate(DbConnection conn, DbTransaction tx)
				{
					ExecuteNonQueryInTx(conn, tx, "DELETE FROM inventory WHERE charID = @cid;", new DbParam("@cid", charID));
					if (player.Inv != null)
					{
						InsertInventoryItemsInTx(conn, tx, charID, 0, player.Inv.InventoryDBData);
					}
					InsertInventoryItemsInTx(conn, tx, charID, 1, player.EqData);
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
			if (charID == 0) return;
			EnsureInventoryChargeColumnOnce();
			try
			{
				RunInTransaction(delegate(DbConnection conn, DbTransaction tx)
				{
					ExecuteNonQueryInTx(conn, tx, "DELETE FROM inventory WHERE charID = @cid AND storID = @stor;",
						new DbParam("@cid", charID),
						new DbParam("@stor", storID));
					InsertInventoryItemsInTx(conn, tx, charID, storID, items);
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
			if (charID == 0 || player == null) return;
			Dictionary<byte, uint[]> invData = (player.Inv != null) ? player.Inv.InventoryDBData : null;
			SaveInventoryPartition(charID, 0, invData, "[INV]");
		}

		private void SavePlayerEquipment(uint charID, Player player)
		{
			if (charID == 0 || player == null) return;
			SaveInventoryPartition(charID, 1, player.EqData, "[EQ]");
		}

		private void SavePlayerStorage(uint charID, Player player)
		{
			if (charID == 0 || player == null) return;
			Dictionary<byte, uint[]> storData = (player.Storage != null) ? player.Storage.InventoryDBData : null;
			SaveInventoryPartition(charID, 2, storData, "[STOR]");
		}
	}
}
