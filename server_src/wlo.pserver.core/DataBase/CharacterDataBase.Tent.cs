using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using DataFiles;
using Game.Code;
using RCLibrary.Core;

namespace DataBase
{
	public sealed partial class CharacterDataBase : RCLibrary.Core.DataBase
	{
		private const byte MaxTentFloor = 1;

		private bool _tentSchemaReady;
		private string _tentWall2Col = "floor2wallpaperr";
		private readonly object _tentSchemaLock = new object();

		private string EnsureTentSchemaOnce()
		{
			if (_tentSchemaReady) return _tentWall2Col;
			lock (_tentSchemaLock)
			{
				if (_tentSchemaReady) return _tentWall2Col;
				string wall2Col = "floor2wallpaperr";
				try
				{
					DataTable schema = GetDataTable("SELECT * FROM chartent WHERE 1=0");
					if (schema != null)
					{
						if (schema.Columns.Contains("floor2wallpaper") && !schema.Columns.Contains("floor2wallpaperr"))
						{
							wall2Col = "floor2wallpaper";
						}
						EnsureTentItemsTable();
						_tentWall2Col = wall2Col;
						_tentSchemaReady = true;
					}
				}
				catch
				{
				}
				return _tentWall2Col;
			}
		}

		public bool SaveTent(uint charID, Tent tent)
		{
			if (charID == 0 || tent == null) return false;
			try
			{
				string wall2Col = EnsureTentSchemaOnce();
				List<TentItem> items = tent.GetItemsSnapshot();
				RunInTransaction(delegate(DbConnection conn, DbTransaction tx)
				{
					int rows = ExecuteNonQueryInTx(conn, tx,
						"UPDATE chartent SET locked = @lk, enlarged = @en, tenttype = @tt, floor1Color = @fc1, floor1wallpaper = @wc1, floor2Color = @fc2, " + wall2Col + " = @wc2 WHERE charID = @cid;",
						new DbParam("@lk", tent.Locked ? 1 : 0),
						new DbParam("@en", tent.Enlarged ? 1 : 0),
						new DbParam("@tt", (int)tent.TentType),
						new DbParam("@fc1", (int)tent.FloorColor),
						new DbParam("@wc1", (int)tent.WallColor),
						new DbParam("@fc2", (int)tent.Floor2Color),
						new DbParam("@wc2", (int)tent.Wall2Color),
						new DbParam("@cid", charID));
					if (rows == 0)
					{
						ExecuteNonQueryInTx(conn, tx,
							"INSERT INTO chartent (charID, locked, enlarged, tenttype, floor1Color, floor1wallpaper, floor2Color, " + wall2Col + ") VALUES(@cid, @lk, @en, @tt, @fc1, @wc1, @fc2, @wc2);",
							new DbParam("@cid", charID),
							new DbParam("@lk", tent.Locked ? 1 : 0),
							new DbParam("@en", tent.Enlarged ? 1 : 0),
							new DbParam("@tt", (int)tent.TentType),
							new DbParam("@fc1", (int)tent.FloorColor),
							new DbParam("@wc1", (int)tent.WallColor),
							new DbParam("@fc2", (int)tent.Floor2Color),
							new DbParam("@wc2", (int)tent.Wall2Color));
					}
					ExecuteNonQueryInTx(conn, tx, "DELETE FROM chartentitems WHERE charID = @cid;", new DbParam("@cid", charID));
					if (items != null)
					{
						for (int i = 0; i < items.Count; i++)
						{
							TentItem ti = items[i];
							if (ti == null || ti.ItemID == 0 || ti.floor > MaxTentFloor) continue;
							ExecuteNonQueryInTx(conn, tx,
								"INSERT INTO chartentitems (charID, slotIdx, itemID, x, y, z, rotate, floor, parentSlot, damage) VALUES(@cid, @idx, @iid, @x, @y, @z, @rot, @fl, @ps, @dmg);",
								new DbParam("@cid", charID),
								new DbParam("@idx", ti.index),
								new DbParam("@iid", ti.ItemID),
								new DbParam("@x", ti.tentX),
								new DbParam("@y", ti.tentY),
								new DbParam("@z", ti.tentZ),
								new DbParam("@rot", ti.rotate),
								new DbParam("@fl", ti.floor),
								new DbParam("@ps", ti.parentSlot),
								new DbParam("@dmg", ti.Damage));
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

		public bool LoadTent(uint charID, Tent tent)
		{
			if (charID == 0 || tent == null) return false;
			try
			{
				EnsureTentSchemaOnce();
				DataTable tdt = GetDataTable("SELECT * FROM chartent WHERE charID = @cid", new DbParam("@cid", charID));
				if (tdt != null && tdt.Rows.Count > 0)
				{
					DataRow tr = tdt.Rows[0];
					int lk = 0; int.TryParse(tr["locked"].ToString(), out lk); tent.Locked = (lk != 0);
					int en = 0; int.TryParse(tr["enlarged"].ToString(), out en); tent.Enlarged = (en != 0);
					if (tdt.Columns.Contains("tenttype") && tr["tenttype"] != DBNull.Value)
					{
						ushort tt = 0;
						if (ushort.TryParse(tr["tenttype"].ToString(), out tt) && tt > 0) tent.TentType = tt;
					}
					ushort fc1 = 39062; ushort.TryParse(tr["floor1Color"].ToString(), out fc1); if (fc1 > 0) tent.FloorColor = fc1;
					ushort wc1 = 39064; ushort.TryParse(tr["floor1wallpaper"].ToString(), out wc1); if (wc1 > 0) tent.WallColor = wc1;
					ushort fc2 = 39062; ushort.TryParse(tr["floor2Color"].ToString(), out fc2); if (fc2 > 0) tent.Floor2Color = fc2;
					string w2c = tdt.Columns.Contains("floor2wallpaperr") ? "floor2wallpaperr" : (tdt.Columns.Contains("floor2wallpaper") ? "floor2wallpaper" : null);
					if (w2c != null && tr[w2c] != DBNull.Value)
					{
						ushort wc2 = 39064; ushort.TryParse(tr[w2c].ToString(), out wc2); if (wc2 > 0) tent.Wall2Color = wc2;
					}
				}

				DataTable tidt = GetDataTable(
					"SELECT slotIdx, itemID, x, y, z, rotate, floor, parentSlot, damage FROM chartentitems WHERE charID = @cid ORDER BY slotIdx ASC",
					new DbParam("@cid", charID));
				if (tidt == null)
				{
					tidt = GetDataTable(
						"SELECT slotIdx, itemID, x, y, z, rotate, floor, parentSlot FROM chartentitems WHERE charID = @cid ORDER BY slotIdx ASC",
						new DbParam("@cid", charID));
				}
				if (tidt == null)
				{
					tidt = GetDataTable(
						"SELECT slotIdx, itemID, x, y, z, rotate, floor FROM chartentitems WHERE charID = @cid ORDER BY slotIdx ASC",
						new DbParam("@cid", charID));
				}

				List<TentItem> tiList = new List<TentItem>();
				if (tidt != null && tidt.Rows.Count > 0)
				{
					bool hasParentCol = tidt.Columns.Contains("parentSlot");
					bool hasDamageCol = tidt.Columns.Contains("damage");
					for (int i = 0; i < tidt.Rows.Count; i++)
					{
						DataRow row = tidt.Rows[i];
						TentItem ti = new TentItem();
						byte.TryParse(row["slotIdx"].ToString(), out ti.index);
						ushort iid = 0;
						ushort.TryParse(row["itemID"].ToString(), out iid);
						PhxItemInfo tInfo = (ItemDat != null) ? ItemDat.GetItemByID(iid) : null;
						if ((tInfo == null || tInfo.ItemID == 0) && Item.ItemResolver != null)
						{
							tInfo = Item.ItemResolver(iid);
						}
						if (tInfo == null || tInfo.ItemID == 0)
						{
							tInfo = new PhxItemInfo();
							tInfo.ItemID = iid;
						}
						ti.CopyFrom(tInfo);
						ushort.TryParse(row["x"].ToString(), out ti.tentX);
						ushort.TryParse(row["y"].ToString(), out ti.tentY);
						ushort.TryParse(row["z"].ToString(), out ti.tentZ);
						byte.TryParse(row["rotate"].ToString(), out ti.rotate);
						byte.TryParse(row["floor"].ToString(), out ti.floor);
						if (hasParentCol && row["parentSlot"] != DBNull.Value)
						{
							byte.TryParse(row["parentSlot"].ToString(), out ti.parentSlot);
						}
						if (hasDamageCol && row["damage"] != DBNull.Value)
						{
							int dmgVal = 0;
							if (int.TryParse(row["damage"].ToString(), out dmgVal))
							{
								if (dmgVal < 0) dmgVal = 0;
								if (dmgVal > 255) dmgVal = 255;
								ti.Damage = (byte)dmgVal;
							}
						}
						if (ti.ItemID > 0)
						{
							tiList.Add(ti);
						}
					}
				}
				tent.LoadItems(tiList);
				return true;
			}
			catch
			{
				return false;
			}
		}
	}
}
