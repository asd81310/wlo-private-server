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
			DataTable dataTable = null;
			dataTable = GetDataTable("SELECT * FROM inventory where charID = '" + c.CharID + "'");
			try
			{
				File.AppendAllText(System.ServerLog.LogPath("_loadfinal_debug.log"), "[LOAD] " + DateTime.Now.ToString("HH:mm:ss") + " rows=" + dataTable.Rows.Count + "\r\n");
			}
			catch
			{
			}
			if (dataTable.Rows.Count > 0)
			{
				for (int i = 0; i < dataTable.Rows.Count; i++)
				{
					ushort num = ushort.Parse(dataTable.Rows[i]["itemID"].ToString());
					switch (uint.Parse(dataTable.Rows[i]["storID"].ToString()))
					{
					case 0u:
						if (num == 0)
						{
							break;
						}
						try
						{
							InvItem invItem = new InvItem();
							invItem.CopyFrom(ItemDat.GetItemByID(num));
							invItem.Ammt = byte.Parse(dataTable.Rows[i]["qty"].ToString());
							invItem.Damage = byte.Parse(dataTable.Rows[i]["dmg"].ToString());
							c.Inv[byte.Parse(dataTable.Rows[i]["pos"].ToString())].CopyFrom(invItem);
							try
							{
								File.AppendAllText(System.ServerLog.LogPath("_loadfinal_debug.log"), string.Concat("[LOAD] ok slot=", dataTable.Rows[i]["pos"], " id=", num, " qty=", dataTable.Rows[i]["qty"], "\r\n"));
							}
							catch
							{
							}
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
						if (num == 0)
						{
							break;
						}
						try
						{
							InvItem invItem = new InvItem();
							invItem.CopyFrom(ItemDat.GetItemByID(num));
							invItem.Ammt = byte.Parse(dataTable.Rows[i]["qty"].ToString());
							invItem.Damage = byte.Parse(dataTable.Rows[i]["dmg"].ToString());
							c.Storage[byte.Parse(dataTable.Rows[i]["pos"].ToString())].CopyFrom(invItem);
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
			dataTable = null;
			dataTable = null;
			dataTable = GetDataTable("SELECT * FROM charactersextdata where charID = '" + c.CharID + "'");
			if (dataTable.Rows.Count > 0)
			{
			}
			dataTable = GetDataTable("SELECT * FROM charactersextdata where charID = '" + c.CharID + "'");
			if (dataTable.Rows.Count > 0)
			{
				c.Settings.Load(dataTable.Rows[0]["Settings"].ToString());
			}
			dataTable = null;
		}

		public ushort GetBattleBG(ushort map)
		{
			return 140;
		}
	}
}
