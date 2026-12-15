using System;
using System.Collections.Generic;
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
			if (c.Inv != null) c.Inv.RemoveAll(true);
			if (c.Storage != null) c.Storage.RemoveAll(true);
			c.LoadFriends("");
			c.LoadQuestFlags(null);
			c.LoadUnlocks(null);
			c.LoadSkills(null);
			c.LoadSkillExps(null);
			c.LoadPets(null);
			if (c.Tent != null)
			{
				c.Tent.LoadItems(null);
				c.Tent.ClearCabinetStorage();
				c.Tent.DeserializeDisplayPlatforms("");
				c.Tent.DeserializePetFurniture("");
				c.Tent.DeserializeBgm("");
			}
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
							ushort sockVal = 0; ushort.TryParse(dataTable.Rows[i]["socketID"].ToString(), out sockVal);
							byte bombVal = 0; byte.TryParse(dataTable.Rows[i]["bombID"].ToString(), out bombVal);
							ushort sewVal = 0; ushort.TryParse(dataTable.Rows[i]["sewID"].ToString(), out sewVal);
							byte forgeVal = 0; byte.TryParse(dataTable.Rows[i]["forge"].ToString(), out forgeVal);
							invItem.Ammt = qtyVal;
							invItem.Damage = dmgVal;
							invItem.SocketID = sockVal;
							invItem.BombID = bombVal;
							int chargeVal = 0;
							if (dataTable.Columns.Contains("charge") && dataTable.Rows[i]["charge"] != DBNull.Value)
							{
								int.TryParse(dataTable.Rows[i]["charge"].ToString(), out chargeVal);
							}
							if (chargeVal < 0) chargeVal = 0;
							invItem.SewID = sewVal;
							invItem.Forge = forgeVal;
							invItem.Charge = chargeVal;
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
							ushort sockVal = 0; ushort.TryParse(dataTable.Rows[i]["socketID"].ToString(), out sockVal);
							byte bombVal = 0; byte.TryParse(dataTable.Rows[i]["bombID"].ToString(), out bombVal);
							ushort sewVal = 0; ushort.TryParse(dataTable.Rows[i]["sewID"].ToString(), out sewVal);
							byte forgeVal = 0; byte.TryParse(dataTable.Rows[i]["forge"].ToString(), out forgeVal);
							invItem.Ammt = qtyVal;
							invItem.Damage = dmgVal;
							invItem.SocketID = sockVal;
							invItem.BombID = bombVal;
							int chargeVal = 0;
							if (dataTable.Columns.Contains("charge") && dataTable.Rows[i]["charge"] != DBNull.Value)
							{
								int.TryParse(dataTable.Rows[i]["charge"].ToString(), out chargeVal);
							}
							if (chargeVal < 0) chargeVal = 0;
							invItem.SewID = sewVal;
							invItem.Forge = forgeVal;
							invItem.Charge = chargeVal;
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
			dataTable = GetDataTable("SELECT Settings, Friends FROM charactersextdata WHERE charID = @cid", new DbParam("@cid", c.CharID));
			if (dataTable != null && dataTable.Rows.Count > 0)
			{
				if (dataTable.Rows[0]["Settings"] != DBNull.Value)
				{
					c.Settings.Load(dataTable.Rows[0]["Settings"].ToString());
				}
				if (dataTable.Columns.Contains("Friends") && dataTable.Rows[0]["Friends"] != DBNull.Value)
				{
					c.LoadFriends(dataTable.Rows[0]["Friends"].ToString());
				}
			}
			try
			{
				DataTable qdt = GetDataTable("SELECT quest_started, quest_pos FROM charquest WHERE charID = @cid", new DbParam("@cid", c.CharID));
				if (qdt != null && qdt.Rows.Count > 0)
				{
					List<KeyValuePair<ushort, int>> qList = new List<KeyValuePair<ushort, int>>(qdt.Rows.Count);
					for (int i = 0; i < qdt.Rows.Count; i++)
					{
						ushort qid = 0;
						int qpos = 0;
						ushort.TryParse(qdt.Rows[i]["quest_started"].ToString(), out qid);
						int.TryParse(qdt.Rows[i]["quest_pos"].ToString(), out qpos);
						if (qid > 0 && qpos != 0)
						{
							qList.Add(new KeyValuePair<ushort, int>(qid, qpos));
						}
					}
					c.LoadQuestFlags(qList);
				}
			}
			catch
			{
			}
			try
			{
				DataTable udt = GetDataTable("SELECT maploc, clickID FROM charunlocks WHERE charID = @cid", new DbParam("@cid", c.CharID));
				if (udt != null && udt.Rows.Count > 0)
				{
					List<KeyValuePair<ushort, ushort>> uList = new List<KeyValuePair<ushort, ushort>>(udt.Rows.Count);
					for (int i = 0; i < udt.Rows.Count; i++)
					{
						ushort mId = 0;
						ushort cId = 0;
						ushort.TryParse(udt.Rows[i]["maploc"].ToString(), out mId);
						ushort.TryParse(udt.Rows[i]["clickID"].ToString(), out cId);
						if (mId > 0)
						{
							uList.Add(new KeyValuePair<ushort, ushort>(mId, cId));
						}
					}
					c.LoadUnlocks(uList);
				}
			}
			catch
			{
			}
			try
			{
				DataTable sdt = GetDataTable("SELECT skillID, level, exp FROM charskills WHERE charID = @cid", new DbParam("@cid", c.CharID));
				if (sdt != null && sdt.Rows.Count > 0)
				{
					Dictionary<ushort, byte> skMap = new Dictionary<ushort, byte>(sdt.Rows.Count);
					Dictionary<ushort, uint> skExpMap = new Dictionary<ushort, uint>(sdt.Rows.Count);
					for (int i = 0; i < sdt.Rows.Count; i++)
					{
						ushort sid = 0;
						byte lv = 1;
						uint exp = 0u;
						ushort.TryParse(sdt.Rows[i]["skillID"].ToString(), out sid);
						byte.TryParse(sdt.Rows[i]["level"].ToString(), out lv);
						if (sdt.Columns.Contains("exp") && sdt.Rows[i]["exp"] != DBNull.Value)
						{
							uint.TryParse(sdt.Rows[i]["exp"].ToString(), out exp);
						}
						if (sid > 0 && lv > 0)
						{
							skMap[sid] = lv;
							skExpMap[sid] = exp;
						}
					}
					c.LoadSkills(skMap);
					c.LoadSkillExps(skExpMap);
				}
			}
			catch
			{
			}
			try
			{
				DataTable pdt = GetDataTable("SELECT * FROM charpets WHERE charID = @cid ORDER BY slot ASC", new DbParam("@cid", c.CharID));
				if (pdt != null && pdt.Rows.Count > 0)
				{
					List<PetData> petList = new List<PetData>(pdt.Rows.Count);
					for (int i = 0; i < pdt.Rows.Count; i++)
					{
						PetData pet = new PetData();
						byte.TryParse(pdt.Rows[i]["slot"].ToString(), out pet.Slot);
						ushort.TryParse(pdt.Rows[i]["npcID"].ToString(), out pet.NpcID);
						pet.Name = pdt.Rows[i]["name"] != DBNull.Value ? pdt.Rows[i]["name"].ToString() : "";
						byte.TryParse(pdt.Rows[i]["level"].ToString(), out pet.Level);
						long.TryParse(pdt.Rows[i]["totalExp"].ToString(), out pet.TotalExp);
						int.TryParse(pdt.Rows[i]["curHP"].ToString(), out pet.CurHP);
						int.TryParse(pdt.Rows[i]["curSP"].ToString(), out pet.CurSP);
						ushort.TryParse(pdt.Rows[i]["str"].ToString(), out pet.Str);
						ushort.TryParse(pdt.Rows[i]["con"].ToString(), out pet.Con);
						ushort.TryParse(pdt.Rows[i]["intel"].ToString(), out pet.Int);
						ushort.TryParse(pdt.Rows[i]["wis"].ToString(), out pet.Wis);
						ushort.TryParse(pdt.Rows[i]["agi"].ToString(), out pet.Agi);
						byte elemByte = 0;
						byte.TryParse(pdt.Rows[i]["element"].ToString(), out elemByte);
						pet.Element = (elemByte >= 1 && elemByte <= 4) ? (Affinity)elemByte : Affinity.Normal;
						byte.TryParse(pdt.Rows[i]["amity"].ToString(), out pet.Amity);
						byte actByte = 0;
						byte.TryParse(pdt.Rows[i]["isActive"].ToString(), out actByte);
						pet.IsActive = (actByte != 0);
						if (pdt.Columns.Contains("equips") && pdt.Rows[i]["equips"] != DBNull.Value)
						{
							pet.DeserializeEquips(pdt.Rows[i]["equips"].ToString());
						}
						if (pdt.Columns.Contains("potential") && pdt.Rows[i]["potential"] != DBNull.Value)
						{
							byte.TryParse(pdt.Rows[i]["potential"].ToString(), out pet.Potential);
						}
						if (pdt.Columns.Contains("skillPoints") && pdt.Rows[i]["skillPoints"] != DBNull.Value)
						{
							ushort.TryParse(pdt.Rows[i]["skillPoints"].ToString(), out pet.SkillPoints);
						}
						if (pdt.Columns.Contains("reborn") && pdt.Rows[i]["reborn"] != DBNull.Value)
						{
							byte rebByte = 0;
							byte.TryParse(pdt.Rows[i]["reborn"].ToString(), out rebByte);
							pet.Reborn = (rebByte != 0);
						}
						if (pdt.Columns.Contains("job") && pdt.Rows[i]["job"] != DBNull.Value)
						{
							byte.TryParse(pdt.Rows[i]["job"].ToString(), out pet.Job);
						}
						if (pdt.Columns.Contains("skills") && pdt.Rows[i]["skills"] != DBNull.Value)
						{
							pet.DeserializeSkills(pdt.Rows[i]["skills"].ToString());
						}
						if (pet.NpcID > 0)
						{
							petList.Add(pet);
						}
					}
					c.LoadPets(petList);
				}
			}
			catch
			{
			}
			try
			{
				if (c.Tent != null)
				{
					DataTable tdt = GetDataTable("SELECT * FROM chartent WHERE charID = @cid", new DbParam("@cid", c.CharID));
					if (tdt != null && tdt.Rows.Count > 0)
					{
						DataRow tr = tdt.Rows[0];
						int lk = 0; int.TryParse(tr["locked"].ToString(), out lk); c.Tent.Locked = (lk != 0);
						int en = 0; int.TryParse(tr["enlarged"].ToString(), out en); c.Tent.Enlarged = (en != 0);
						if (tr["tenttype"] != DBNull.Value) { ushort tt = 0; if (ushort.TryParse(tr["tenttype"].ToString(), out tt) && tt > 0) c.Tent.TentType = tt; }
						ushort fc1 = 39062; ushort.TryParse(tr["floor1Color"].ToString(), out fc1); if (fc1 > 0) c.Tent.FloorColor = fc1;
						ushort wc1 = 39064; ushort.TryParse(tr["floor1wallpaper"].ToString(), out wc1); if (wc1 > 0) c.Tent.WallColor = wc1;
						ushort fc2 = 39062; ushort.TryParse(tr["floor2Color"].ToString(), out fc2); if (fc2 > 0) c.Tent.Floor2Color = fc2;
						string w2c = tdt.Columns.Contains("floor2wallpaperr") ? "floor2wallpaperr" : (tdt.Columns.Contains("floor2wallpaper") ? "floor2wallpaper" : null);
						if (w2c != null && tr[w2c] != DBNull.Value)
						{
							ushort wc2 = 39064; ushort.TryParse(tr[w2c].ToString(), out wc2); if (wc2 > 0) c.Tent.Wall2Color = wc2;
						}
					}
					DataTable tidt = GetDataTable("SELECT slotIdx, itemID, x, y, z, rotate, floor, parentSlot, damage FROM chartentitems WHERE charID = @cid ORDER BY slotIdx ASC", new DbParam("@cid", c.CharID));
					if (tidt == null)
					{
						tidt = GetDataTable("SELECT slotIdx, itemID, x, y, z, rotate, floor, parentSlot FROM chartentitems WHERE charID = @cid ORDER BY slotIdx ASC", new DbParam("@cid", c.CharID));
					}
					if (tidt == null)
					{
						tidt = GetDataTable("SELECT slotIdx, itemID, x, y, z, rotate, floor FROM chartentitems WHERE charID = @cid ORDER BY slotIdx ASC", new DbParam("@cid", c.CharID));
					}
					if (tidt != null && tidt.Rows.Count > 0)
					{
						bool hasParentCol = tidt.Columns.Contains("parentSlot");
						bool hasDamageCol = tidt.Columns.Contains("damage");
						List<TentItem> tiList = new List<TentItem>(tidt.Rows.Count);
						for (int i = 0; i < tidt.Rows.Count; i++)
						{
							TentItem ti = new TentItem();
							byte.TryParse(tidt.Rows[i]["slotIdx"].ToString(), out ti.index);
							ushort iid = 0;
							ushort.TryParse(tidt.Rows[i]["itemID"].ToString(), out iid);
							PhxItemInfo tInfo = (ItemDat != null) ? ItemDat.GetItemByID(iid) : null;
							if (tInfo == null || tInfo.ItemID == 0)
							{
								tInfo = new PhxItemInfo();
								tInfo.ItemID = iid;
							}
							ti.CopyFrom(tInfo);
							ushort.TryParse(tidt.Rows[i]["x"].ToString(), out ti.tentX);
							ushort.TryParse(tidt.Rows[i]["y"].ToString(), out ti.tentY);
							ushort.TryParse(tidt.Rows[i]["z"].ToString(), out ti.tentZ);
							byte.TryParse(tidt.Rows[i]["rotate"].ToString(), out ti.rotate);
							byte.TryParse(tidt.Rows[i]["floor"].ToString(), out ti.floor);
							if (hasParentCol && tidt.Rows[i]["parentSlot"] != DBNull.Value)
							{
								byte.TryParse(tidt.Rows[i]["parentSlot"].ToString(), out ti.parentSlot);
							}
							if (hasDamageCol && tidt.Rows[i]["damage"] != DBNull.Value)
							{
								byte dmg = 0;
								byte.TryParse(tidt.Rows[i]["damage"].ToString(), out dmg);
								ti.Damage = dmg;
							}
							if (ti.ItemID > 0) tiList.Add(ti);
						}
						c.Tent.LoadItems(tiList);
					}
					try
					{
						DataTable csdt = GetDataTable("SELECT * FROM chartentstorage WHERE charID = @cid ORDER BY furnSlot ASC, cabSlot ASC", new DbParam("@cid", c.CharID));
						Dictionary<byte, Dictionary<byte, InvItem>> cabMap = new Dictionary<byte, Dictionary<byte, InvItem>>();
						if (csdt != null && csdt.Rows.Count > 0)
						{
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
								if (csdt.Columns.Contains("charge") && row["charge"] != DBNull.Value)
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
						c.Tent.LoadCabinetItems(cabMap);
					}
					catch
					{
					}
				}
			}
			catch
			{
			}
			try
			{
				if (c != null && c.CharID > 0)
				{
					Dictionary<string, string> loadedStates = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
					DataTable stateTbl = GetDataTable("SELECT stateKey, stateVal FROM charstate WHERE charID = @cid;", new DbParam("@cid", c.CharID));
					if (stateTbl != null)
					{
						for (int si = 0; si < stateTbl.Rows.Count; si++)
						{
							DataRow srow = stateTbl.Rows[si];
							string sk = (srow["stateKey"] != null && srow["stateKey"] != DBNull.Value) ? srow["stateKey"].ToString() : null;
							if (string.IsNullOrEmpty(sk)) continue;
							string sv = (srow["stateVal"] != null && srow["stateVal"] != DBNull.Value) ? srow["stateVal"].ToString() : "";
							loadedStates[sk] = sv;
						}
					}
					if (c.Tent != null)
					{
						string tentVal;
						if (loadedStates.TryGetValue("tent_display", out tentVal))
						{
							c.Tent.DeserializeDisplayPlatforms(tentVal);
						}
						if (loadedStates.TryGetValue("tent_pets", out tentVal))
						{
							c.Tent.DeserializePetFurniture(tentVal);
						}
						if (loadedStates.TryGetValue("tent_bgm", out tentVal))
						{
							c.Tent.DeserializeBgm(tentVal);
						}
					}
					if (Player.OnCharStatesLoaded != null)
					{
						Player.OnCharStatesLoaded(c.CharID, loadedStates);
					}
				}
			}
			catch
			{
			}
		}

		public ushort GetBattleBG(ushort map)
		{
			return 140;
		}
	}
}
