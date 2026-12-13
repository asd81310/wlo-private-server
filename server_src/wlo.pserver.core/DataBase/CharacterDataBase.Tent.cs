using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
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
								"INSERT INTO chartentitems (charID, slotIdx, itemID, x, y, z, rotate, floor, parentSlot) VALUES(@cid, @idx, @iid, @x, @y, @z, @rot, @fl, @ps);",
								new DbParam("@cid", charID),
								new DbParam("@idx", ti.index),
								new DbParam("@iid", ti.ItemID),
								new DbParam("@x", ti.tentX),
								new DbParam("@y", ti.tentY),
								new DbParam("@z", ti.tentZ),
								new DbParam("@rot", ti.rotate),
								new DbParam("@fl", ti.floor),
								new DbParam("@ps", ti.parentSlot));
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
	}
}
