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
						EnsureTentStorageTable();
						EnsureCharStateTable();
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
				Dictionary<byte, Dictionary<byte, InvItem>> cabinets = tent.GetCabinetSnapshot();
				string displayState = tent.SerializeDisplayPlatforms();
				string petsState = tent.SerializePetFurniture();
				string bgmState = tent.SerializeBgm();
				bool isMy = (ServType == DataBaseTypes.MySQl);
				string stateUpsertSql = isMy
					? "INSERT INTO charstate (charID, stateKey, stateVal) VALUES (@cid, @k, @v) ON DUPLICATE KEY UPDATE stateVal = @v;"
					: "INSERT OR REPLACE INTO charstate (charID, stateKey, stateVal) VALUES (@cid, @k, @v);";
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
					ExecuteNonQueryInTx(conn, tx, "DELETE FROM chartentstorage WHERE charID = @cid;", new DbParam("@cid", charID));
					if (cabinets != null)
					{
						foreach (KeyValuePair<byte, Dictionary<byte, InvItem>> cabEntry in cabinets)
						{
							byte fSlot = cabEntry.Key;
							Dictionary<byte, InvItem> cabItems = cabEntry.Value;
							if (!Tent.IsValidCabinetStorageKey(fSlot) || cabItems == null) continue;
							foreach (KeyValuePair<byte, InvItem> slotEntry in cabItems)
							{
								byte cSlot = slotEntry.Key;
								InvItem it = slotEntry.Value;
								if (cSlot == 0 || cSlot > Tent.CabinetSlotCount || it == null || it.ItemID == 0 || it.Ammt == 0) continue;
								ExecuteNonQueryInTx(conn, tx,
									"INSERT INTO chartentstorage (charID, furnSlot, cabSlot, itemID, qty, damage, forge, socketID, bombID, sewID, charge) VALUES(@cid, @fs, @cs, @iid, @qty, @dmg, @fg, @sock, @bomb, @sew, @chg);",
									new DbParam("@cid", charID),
									new DbParam("@fs", fSlot),
									new DbParam("@cs", cSlot),
									new DbParam("@iid", it.ItemID),
									new DbParam("@qty", it.Ammt),
									new DbParam("@dmg", it.Damage),
									new DbParam("@fg", it.Forge),
									new DbParam("@sock", it.SocketID),
									new DbParam("@bomb", it.BombID),
									new DbParam("@sew", it.SewID),
									new DbParam("@chg", it.Charge));
							}
						}
					}
					SaveTentCharStateInTx(conn, tx, stateUpsertSql, charID, "tent_display", displayState);
					SaveTentCharStateInTx(conn, tx, stateUpsertSql, charID, "tent_pets", petsState);
					SaveTentCharStateInTx(conn, tx, stateUpsertSql, charID, "tent_bgm", bgmState);
				});
				return true;
			}
			catch
			{
				return false;
			}
		}

		private void SaveTentCharStateInTx(DbConnection conn, DbTransaction tx, string upsertSql, uint charID, string key, string val)
		{
			if (string.IsNullOrEmpty(val))
			{
				ExecuteNonQueryInTx(conn, tx,
					"DELETE FROM charstate WHERE charID = @cid AND stateKey = @k;",
					new DbParam("@cid", charID),
					new DbParam("@k", key));
			}
			else
			{
				ExecuteNonQueryInTx(conn, tx,
					upsertSql,
					new DbParam("@cid", charID),
					new DbParam("@k", key),
					new DbParam("@v", val));
			}
		}

		public bool LoadTent(uint charID, Tent tent)
		{
			if (charID == 0 || tent == null) return false;
			try
			{
				tent.ResetToDefaults();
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

				Dictionary<byte, Dictionary<byte, InvItem>> cabMap = new Dictionary<byte, Dictionary<byte, InvItem>>();
				DataTable csdt = GetDataTable(
					"SELECT furnSlot, cabSlot, itemID, qty, damage, forge, socketID, bombID, sewID, charge FROM chartentstorage WHERE charID = @cid ORDER BY furnSlot ASC, cabSlot ASC",
					new DbParam("@cid", charID));
				if (csdt == null)
				{
					csdt = GetDataTable(
						"SELECT furnSlot, cabSlot, itemID, qty, damage, forge, socketID, bombID, sewID FROM chartentstorage WHERE charID = @cid ORDER BY furnSlot ASC, cabSlot ASC",
						new DbParam("@cid", charID));
				}
				if (csdt != null && csdt.Rows.Count > 0)
				{
					bool hasChargeCol = csdt.Columns.Contains("charge");
					for (int i = 0; i < csdt.Rows.Count; i++)
					{
						DataRow row = csdt.Rows[i];
						byte fSlot = 0; byte.TryParse(row["furnSlot"].ToString(), out fSlot);
						byte cSlot = 0; byte.TryParse(row["cabSlot"].ToString(), out cSlot);
						ushort iid = 0; ushort.TryParse(row["itemID"].ToString(), out iid);
						byte qtyVal = 0; byte.TryParse(row["qty"].ToString(), out qtyVal);
						if (!Tent.IsValidCabinetStorageKey(fSlot) || cSlot < 1 || cSlot > Tent.CabinetSlotCount || iid == 0 || qtyVal == 0) continue;

						PhxItemInfo cInfo = (ItemDat != null) ? ItemDat.GetItemByID(iid) : null;
						if ((cInfo == null || cInfo.ItemID == 0) && Item.ItemResolver != null)
						{
							cInfo = Item.ItemResolver(iid);
						}
						if (cInfo == null || cInfo.ItemID == 0)
						{
							cInfo = new PhxItemInfo();
							cInfo.ItemID = iid;
						}
						InvItem ci = new InvItem();
						ci.CopyFrom(cInfo);
						ci.Ammt = qtyVal;
						byte dmgVal = 0; byte.TryParse(row["damage"].ToString(), out dmgVal);
						byte fgVal = 0; byte.TryParse(row["forge"].ToString(), out fgVal);
						ushort sockVal = 0; ushort.TryParse(row["socketID"].ToString(), out sockVal);
						byte bombVal = 0; byte.TryParse(row["bombID"].ToString(), out bombVal);
						ushort sewVal = 0; ushort.TryParse(row["sewID"].ToString(), out sewVal);
						ci.Damage = dmgVal;
						ci.Forge = fgVal;
						ci.SocketID = sockVal;
						ci.BombID = bombVal;
						ci.SewID = sewVal;
						if (hasChargeCol && row["charge"] != DBNull.Value)
						{
							int chgVal = 0;
							if (int.TryParse(row["charge"].ToString(), out chgVal) && chgVal > 0)
							{
								ci.Charge = chgVal;
							}
						}

						Dictionary<byte, InvItem> cabSlots;
						if (!cabMap.TryGetValue(fSlot, out cabSlots))
						{
							cabSlots = new Dictionary<byte, InvItem>();
							cabMap[fSlot] = cabSlots;
						}
						cabSlots[cSlot] = ci;
					}
				}
				tent.LoadCabinetItems(cabMap);
				try
				{
					DataTable sdt = GetDataTable(
						"SELECT stateKey, stateVal FROM charstate WHERE charID = @cid AND stateKey IN ('tent_display', 'tent_pets', 'tent_bgm')",
						new DbParam("@cid", charID));
					if (sdt != null && sdt.Rows.Count > 0)
					{
						for (int i = 0; i < sdt.Rows.Count; i++)
						{
							DataRow srow = sdt.Rows[i];
							string sk = (srow["stateKey"] != null && srow["stateKey"] != DBNull.Value) ? srow["stateKey"].ToString() : null;
							string sv = (srow["stateVal"] != null && srow["stateVal"] != DBNull.Value) ? srow["stateVal"].ToString() : "";
							if (string.Equals(sk, "tent_display", StringComparison.OrdinalIgnoreCase))
							{
								tent.DeserializeDisplayPlatforms(sv);
							}
							else if (string.Equals(sk, "tent_pets", StringComparison.OrdinalIgnoreCase))
							{
								tent.DeserializePetFurniture(sv);
							}
							else if (string.Equals(sk, "tent_bgm", StringComparison.OrdinalIgnoreCase))
							{
								tent.DeserializeBgm(sv);
							}
						}
					}
				}
				catch
				{
				}
				return true;
			}
			catch
			{
				return false;
			}
		}
	}
}
