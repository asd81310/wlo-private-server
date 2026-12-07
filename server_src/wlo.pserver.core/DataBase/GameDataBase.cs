using System;
using System.Data;
using System.IO;
using DataFiles;
using Game;
using Game.Code;
using MySql.Data.MySqlClient;
using RCLibrary.Core;

namespace DataBase
{
	public class GameDataBase : RCLibrary.Core.DataBase
	{
		private const string DBServer = "GameDataBase";

		public PhxItemDat ItemDat { private get; set; }

		public void VerifySetup()
		{
			MySqlCommand mySqlCommand = null;
			MySqlDataReader mySqlDataReader = null;
			DataTable dataTable = null;
		}

		public void LoadFinalData(Player c)
		{
			if (c == null) return;
			DataTable dataTable = GetDataTable("SELECT * FROM inventory WHERE charID = @cid", new DbParam("@cid", c.CharID));
			try
			{
				File.AppendAllText(System.ServerLog.LogPath("_loadfinal_debug.log"), "[LOAD] " + DateTime.Now.ToString("HH:mm:ss") + " rows=" + (dataTable != null ? dataTable.Rows.Count : 0) + "\r\n");
			}
			catch
			{
			}
			if (dataTable != null && dataTable.Rows.Count > 0)
			{
				for (int i = 0; i < dataTable.Rows.Count; i++)
				{
					ushort num = 0;
					ushort.TryParse(dataTable.Rows[i]["itemID"].ToString(), out num);
					uint storId = 0u;
					uint.TryParse(dataTable.Rows[i]["storID"].ToString(), out storId);
					byte slotPos = 0;
					byte.TryParse(dataTable.Rows[i]["pos"].ToString(), out slotPos);
					if (num == 0 || slotPos < 1 || slotPos > 50) continue;

					PhxItemInfo info = ItemDat.GetItemByID(num);
					if (info == null || info.ItemID == 0) continue;

					switch (storId)
					{
					case 0u:
						try
						{
							InvItem invItem = new InvItem();
							invItem.CopyFrom(info);
							byte qtyVal = 1;
							byte.TryParse(dataTable.Rows[i]["qty"].ToString(), out qtyVal);
							byte dmgVal = 0;
							byte.TryParse(dataTable.Rows[i]["dmg"].ToString(), out dmgVal);
							invItem.Ammt = qtyVal;
							invItem.Damage = dmgVal;
							c.Inv[slotPos].CopyFrom(invItem);
						}
						catch (Exception ex)
						{
							try
							{
								File.AppendAllText(System.ServerLog.LogPath("_loadfinal_debug.log"), string.Concat("[LOAD] ERR slot=", dataTable.Rows[i]["pos"], " id=", num, " ", ex, "\r\n"));
							}
							catch
							{
							}
						}
						break;
					case 2u:
						try
						{
							InvItem invItem = new InvItem();
							invItem.CopyFrom(info);
							byte qtyVal = 1;
							byte.TryParse(dataTable.Rows[i]["qty"].ToString(), out qtyVal);
							byte dmgVal = 0;
							byte.TryParse(dataTable.Rows[i]["dmg"].ToString(), out dmgVal);
							invItem.Ammt = qtyVal;
							invItem.Damage = dmgVal;
							c.Storage[slotPos].CopyFrom(invItem);
						}
						catch (Exception ex)
						{
							try
							{
								File.AppendAllText(System.ServerLog.LogPath("_loadfinal_debug.log"), string.Concat("[LOAD] STOR ERR slot=", dataTable.Rows[i]["pos"], " id=", num, " ", ex, "\r\n"));
							}
							catch
							{
							}
						}
						break;
					}
				}
			}
			c.Inv.RebuildOccupancy();
			c.Storage.RebuildOccupancy();
			dataTable = GetDataTable("SELECT Settings FROM charactersextdata WHERE charID = @cid", new DbParam("@cid", c.CharID));
			if (dataTable != null && dataTable.Rows.Count > 0 && dataTable.Rows[0]["Settings"] != DBNull.Value)
			{
				c.Settings.Load(dataTable.Rows[0]["Settings"].ToString());
			}
		}

		public ushort GetBattleBG(ushort map)
		{
			return 140;
		}
	}
}
