using System;
using System.Collections.Generic;
using System.Text;
using Game;
using Game.Maps;
using Network;
using RCLibrary.Core.Networking;

namespace Network.ActionCodes
{
	public class AC02 : AC
	{
		public override int ID
		{
			get
			{
				return 2;
			}
		}

		public override void ProcessPkt(Player r, RecievePacket p)
		{
			byte b = p.Unpack8();
			if (b == 1)
			{
				Recv1(r, p);
			}
			else if (b == 2)
			{
				Recv2(r, p);
			}
		}

		private void Recv1(Player p, RecievePacket r)
		{
			try
			{
				if (p == null || r == null || r.GetPtr() + 4 > r.Count) return;
				uint targetId = r.Unpack32();
				string msg = r.UnpackStringN();
				if (string.IsNullOrEmpty(msg)) return;
				Player target = (cGlobal.gCharacterDataBase != null) ? cGlobal.gCharacterDataBase.GetOnlinePlayer(targetId) : null;
				if (target == null || target.isDisconnected())
				{
					SendLocalNotice(p, "[密語] 對方目前不在線上");
					return;
				}
				byte[] msgBytes = Encoding.GetEncoding(950).GetBytes(msg);
				SendPacket pkt = new SendPacket(17652);
				pkt.Pack8(2);
				pkt.Pack8(1);
				pkt.Pack32(p.CharID);
				if (msgBytes.Length > 0) pkt.PackArray(msgBytes);
				target.Send(pkt);
			}
			catch
			{
			}
		}

		private static Player ResolvePlayerArg(string arg)
		{
			if (string.IsNullOrEmpty(arg) || cGlobal.gCharacterDataBase == null) return null;
			uint id = 0;
			if (uint.TryParse(arg, out id) && id > 0)
			{
				return cGlobal.gCharacterDataBase.GetOnlinePlayer(id);
			}
			return cGlobal.gCharacterDataBase.GetOnlinePlayerByName(arg);
		}

		private void Recv2(Player p, RecievePacket r)
		{
			try
			{
				string text = r.UnpackStringN();
				string[] array = text.Split(' ');
				if (array.Length < 1)
				{
					return;
				}
				switch (array[0])
				{
				case ":item":
				{
					if (array.Length < 2)
					{
						break;
					}
					string text2 = array[1];
					if (text2 == null || !(text2 == "add"))
					{
						break;
					}
					byte amt = 1;
					int num = array.Length;
					ushort num2 = 0;
					if (num <= 2)
					{
						break;
					}
					ushort.TryParse(array[2], out num2);
					if (num2 == 0)
					{
						break;
					}
					if (num > 3)
					{
						byte.TryParse(array[3], out amt);
						if (amt == 0) amt = 1;
					}
					ushort num3 = num2;
					if (num3 == 34076)
					{
						if (!p.Inv.ContainsItem(34076) && !p.Eqs.IsEquipped(34076))
						{
							p.Inv.AddItem(num2, amt);
						}
					}
					else
					{
						p.Inv.AddItem(num2, amt);
					}
					break;
				}
				case ":warp":
					try
					{
						WarpData warpData = new WarpData();
						warpData.DstMap = ushort.Parse(array[1]);
						warpData.DstX_Axis = ushort.Parse(array[2]);
						warpData.DstY_Axis = ushort.Parse(array[3]);
						p.CurMap.Teleport(TeleportType.CmD, p, 0, warpData);
						break;
					}
					catch
					{
						break;
					}
				case ":battle":
					try
					{
						System.Collections.Generic.List<DataFiles.NpcInfo> mobs = new System.Collections.Generic.List<DataFiles.NpcInfo>();
						if (array.Length > 1)
						{
							ushort npcId = ushort.Parse(array[1]);
							DataFiles.NpcInfo one = DataFiles.NpcDatLoader.Get(npcId);
							if (one != null)
							{
								mobs.Add(one);
							}
						}
						if (mobs.Count == 0)
						{
							ushort mapId = (ushort)(p.CurMap != null ? p.CurMap.MapID : 10001u);
							mobs = DataFiles.NpcDatLoader.PickWildMobs(mapId, p.Level, new Random());
						}
						Server.BattleManager.StartWildBattle(p, mobs, 140);
						break;
					}
					catch
					{
						break;
					}
				case ":btest":
					try
					{
						int v = (array.Length > 1) ? int.Parse(array[1]) : 1;
						System.Collections.Generic.List<DataFiles.NpcInfo> mobs = new System.Collections.Generic.List<DataFiles.NpcInfo>();
						DataFiles.NpcInfo jelly = DataFiles.NpcDatLoader.Get(17001) ?? DataFiles.NpcDatLoader.Get(11001);
						if (jelly != null) mobs.Add(jelly);
						Server.BattleManager.StartWildBattleVariant(p, mobs, 140, v);
						break;
					}
					catch
					{
						break;
					}
				case ":bround":
					try
					{
						int rm = (array.Length > 1) ? int.Parse(array[1]) : 1;
						Server.BattleManager.TestRoundMode(p, rm);
						break;
					}
					catch
					{
						break;
					}
				case ":rtest":
					try
					{
						int rm = (array.Length > 1) ? int.Parse(array[1]) : 1;
						Server.BattleManager.TestRoundPacket(p, rm);
						break;
					}
					catch
					{
						break;
					}
				case ":mtest":
					try
					{
						int mv = (array.Length > 1) ? int.Parse(array[1]) : 1;
						ushort cid = (array.Length > 2) ? ushort.Parse(array[2]) : (ushort)13;
						ushort tx = (ushort)Math.Max(40, p.CurX - 60);
						ushort ty = (ushort)Math.Max(40, p.CurY - 40);
						Network.SendPacket mp = new Network.SendPacket(17652);
						if (mv == 1) { mp.Pack8(22); mp.Pack8(1); mp.Pack16(cid); mp.Pack8(2); mp.Pack16(tx); mp.Pack16(ty); }
						else if (mv == 2) { mp.Pack8(22); mp.Pack8(2); mp.Pack16(cid); mp.Pack16(tx); mp.Pack16(ty); }
						else if (mv == 3) { mp.Pack8(22); mp.Pack8(2); mp.Pack16(cid); mp.Pack8(2); mp.Pack16(tx); mp.Pack16(ty); }
						else { mp.Pack8(22); mp.Pack8(1); mp.Pack8((byte)cid); mp.Pack8(2); mp.Pack16(tx); mp.Pack16(ty); }
						p.Send(mp);
						break;
					}
					catch
					{
						break;
					}
				case ":heal":
					p.FillHP();
					p.FillSP();
					p.Send8_1(false);
					break;
				case ":quest":
					try
					{
						string sub = (array.Length > 1) ? array[1].ToLowerInvariant() : "flags";
						if (sub == "flags")
						{
							List<KeyValuePair<ushort, int>> qfs = p.GetQuestFlagsSnapshot();
							StringBuilder sb = new StringBuilder("[任務旗標] ");
							int max = Math.Min(15, qfs.Count);
							for (int qi = 0; qi < max; qi++) sb.AppendFormat("{0}={1} ", qfs[qi].Key, qfs[qi].Value);
							sb.AppendFormat("(共 {0} 個)", qfs.Count);
							SendLocalNotice(p, sb.ToString());
						}
						else if (array.Length >= 4 && sub == "set")
						{
							ushort qFlag = 0;
							int qVal = 0;
							ushort.TryParse(array[2], out qFlag);
							int.TryParse(array[3], out qVal);
							if (qFlag > 0)
							{
								p.SetQuestFlag(qFlag, qVal);
								if (cGlobal.gCharacterDataBase != null && p.CharID > 0)
								{
									cGlobal.gCharacterDataBase.SaveQuestFlag(p.CharID, qFlag, qVal);
								}
								SendLocalNotice(p, string.Format("[任務旗標] 已設定 {0} = {1}", qFlag, qVal));
							}
						}
						else
						{
							SendLocalNotice(p, "[任務] 用法: :quest [flags | set <flagId> <val>]");
						}
						break;
					}
					catch
					{
						SendLocalNotice(p, "[系統] :quest 指令格式錯誤");
						break;
					}
				case ":delcode":
					try
					{
						string newCode = (array.Length >= 2) ? array[1].Trim() : "";
						if (newCode.Length < 6 || newCode.Length > 14)
						{
							SendLocalNotice(p, "[系統] 用法: :delcode <6~14字元暗碼>");
							break;
						}
						if (p.UserAcc == null || p.UserAcc.DataBaseID == 0 || cGlobal.gUserDataBase == null)
						{
							SendLocalNotice(p, "[系統] 無法更新暗碼 (帳號未就緒)");
							break;
						}
						if (cGlobal.gUserDataBase.UpdateUser(p.UserAcc.DataBaseID, newCode))
						{
							p.UserAcc.Cipher = newCode;
							try
							{
								System.IO.File.AppendAllText(System.ServerLog.LogPath("_ac35_debug.log"),
									string.Format("[{0}] delcode updated uid={1} len={2}\r\n", DateTime.Now.ToString("HH:mm:ss"), p.UserAcc.DataBaseID, newCode.Length));
							}
							catch
							{
							}
							SendLocalNotice(p, "[系統] 角色刪除暗碼已更新");
						}
						else
						{
							SendLocalNotice(p, "[系統] 暗碼寫入資料庫失敗");
						}
						break;
					}
					catch
					{
						SendLocalNotice(p, "[系統] 更新暗碼發生錯誤");
						break;
					}
				case ":skill":
					try
					{
						string subCmd = (array.Length >= 2) ? array[1].Trim().ToLowerInvariant() : "list";
						if (subCmd == "list")
						{
							Dictionary<ushort, byte> snap = p.GetSkillsSnapshot();
							if (snap.Count == 0)
							{
								SendLocalNotice(p, "[系統] 目前尚未學會任何技能");
							}
							else
							{
								StringBuilder sb = new StringBuilder("[技能] ");
								foreach (KeyValuePair<ushort, byte> kv in snap)
								{
									DataFiles.SkillInfo sk = DataFiles.SkillDatLoader.Get(kv.Key);
									string sname = (sk != null && !string.IsNullOrEmpty(sk.Name)) ? sk.Name : kv.Key.ToString();
									sb.AppendFormat("{0}({1}) Lv.{2} ", sname, kv.Key, kv.Value);
								}
								SendLocalNotice(p, sb.ToString().TrimEnd());
							}
						}
						else if (subCmd == "add" && array.Length >= 3)
						{
							ushort sid = ushort.Parse(array[2]);
							byte lv = (array.Length >= 4) ? byte.Parse(array[3]) : (byte)1;
							if (lv == 0) lv = 1;
							DataFiles.SkillInfo sk = DataFiles.SkillDatLoader.Get(sid);
							if (sk == null)
							{
								SendLocalNotice(p, "[系統] 找不到技能 ID=" + sid);
							}
							else
							{
								p.SetSkill(sid, lv, true);
								SendLocalNotice(p, string.Format("[系統] 已學習技能 {0}({1}) Lv.{2}", sk.Name, sid, lv));
							}
						}
						else if (subCmd == "starter")
						{
							ushort[] starters = DataFiles.SkillDatLoader.GetStarterSkills(p.Element);
							for (int si = 0; si < starters.Length; si++)
							{
								p.SetSkill(starters[si], 1, true);
							}
							SendLocalNotice(p, "[系統] 已重新發放本屬性初始技能");
						}
						else if (subCmd == "reset")
						{
							if (cGlobal.gCharacterDataBase != null)
							{
								cGlobal.gCharacterDataBase.DeleteCharacterSkills(p.CharID);
							}
							p.LoadSkills(new Dictionary<ushort, byte>());
							ushort[] starters = DataFiles.SkillDatLoader.GetStarterSkills(p.Element);
							for (int si = 0; si < starters.Length; si++)
							{
								p.SetSkill(starters[si], 1, false);
							}
							List<ushort> unlocked = DataFiles.SkillDatLoader.GetUnlockableSkillsByStats(
								p.Element, p.Str, p.Con, p.Int, p.Wis, p.Agi, p.HasSkill);
							for (int ui = 0; ui < unlocked.Count; ui++)
							{
								p.SetSkill(unlocked[ui], 1, false);
							}
							SendLocalNotice(p, "[系統] 已重置技能表並依屬性點數重發本屬性技能，請重新登入以刷新技能介面");
						}
						else
						{
							SendLocalNotice(p, "[系統] 用法: :skill list | :skill add <id> [lv] | :skill starter | :skill reset");
						}
						break;
					}
					catch
					{
						SendLocalNotice(p, "[系統] :skill 指令格式錯誤");
						break;
					}
				case ":pet":
					try
					{
						string subCmd = (array.Length >= 2) ? array[1].Trim().ToLowerInvariant() : "list";
						if (subCmd == "list")
						{
							List<PetData> snap = p.GetPetsSnapshot();
							if (snap.Count == 0)
							{
								SendLocalNotice(p, "[系統] 目前沒有任何夥伴/寵物");
							}
							else
							{
								StringBuilder sb = new StringBuilder("[寵物] ");
								for (int pi = 0; pi < snap.Count; pi++)
								{
									PetData pt = snap[pi];
									sb.AppendFormat("[{0}]{1}({2}) Lv.{3} HP {4}/{5}{6} ",
										pt.Slot, pt.Name, pt.NpcID, pt.Level, pt.CurHP, pt.FullHP, pt.IsActive ? "[出戰]" : "");
								}
								SendLocalNotice(p, sb.ToString().TrimEnd());
							}
						}
						else if (subCmd == "add" && array.Length >= 3)
						{
							ushort npcId = ushort.Parse(array[2]);
							PetData pt = Server.PetHelper.CreateByNpcId(npcId);
							if (pt == null)
							{
								SendLocalNotice(p, "[系統] 找不到 NpcID=" + npcId);
							}
							else if (!p.AddPet(pt, true))
							{
								SendLocalNotice(p, "[系統] 夥伴欄位已滿 (最多4位)");
							}
							else
							{
								if (p.ActivePetSlot == 0)
								{
									p.SetActivePet(pt.Slot, true);
								}
								SendLocalNotice(p, string.Format("[系統] 已加入夥伴 {0}({1}) 欄位={2}", pt.Name, pt.NpcID, pt.Slot));
							}
						}
						else if (subCmd == "active" && array.Length >= 3)
						{
							byte slot = byte.Parse(array[2]);
							if (p.SetActivePet(slot, true))
							{
								SendLocalNotice(p, "[系統] 已設定出戰夥伴欄位=" + slot);
							}
							else
							{
								SendLocalNotice(p, "[系統] 該欄位沒有夥伴");
							}
						}
						else if (subCmd == "rest")
						{
							p.SetActivePet(0, true);
							SendLocalNotice(p, "[系統] 已收回出戰夥伴");
						}
						else if (subCmd == "del" && array.Length >= 3)
						{
							if (Server.BattleManager.IsInBattle(p.CharID))
							{
								SendLocalNotice(p, "[系統] 戰鬥中無法放生夥伴");
								break;
							}
							byte slot = byte.Parse(array[2]);
							if (p.RemovePet(slot, true))
							{
								SendLocalNotice(p, "[系統] 已放生夥伴欄位=" + slot);
							}
							else
							{
								SendLocalNotice(p, "[系統] 該欄位沒有夥伴");
							}
						}
						else
						{
							SendLocalNotice(p, "[系統] 用法: :pet list | add <npcId> | active <slot> | rest | del <slot>");
						}
						break;
					}
					catch
					{
						SendLocalNotice(p, "[系統] :pet 指令格式錯誤");
						break;
					}
				case ":storage":
					Wonderland_Private_Server.ActionCodes.AC30.SendStorageOpen(p);
					SendLocalNotice(p, "[系統] 已開啟個人倉庫");
					break;
				case ":compound":
				case ":alchemy":
					try
					{
						if (array.Length < 3)
						{
							SendLocalNotice(p, "[系統] 用法: :compound <itemId1> <itemId2>");
							break;
						}
						ushort id1 = ushort.Parse(array[1]);
						ushort id2 = ushort.Parse(array[2]);
						DataFiles.ItemPriceInfo i1 = DataFiles.ItemDatLoader.Get(id1);
						DataFiles.ItemPriceInfo i2 = DataFiles.ItemDatLoader.Get(id2);
						if (i1 == null || i2 == null)
						{
							SendLocalNotice(p, "[系統] 找不到指定物品 ID");
							break;
						}
						List<DataFiles.ItemPriceInfo> list = new List<DataFiles.ItemPriceInfo>();
						list.Add(i1);
						list.Add(i2);
						ushort resId;
						if (DataFiles.CompoundDatLoader.TryCompound(list, new Random(), out resId))
						{
							DataFiles.ItemPriceInfo res = DataFiles.ItemDatLoader.Get(resId);
							SendLocalNotice(p, string.Format("[煉金預覽] {0}+{1} -> {2}({3})", i1.Name, i2.Name, (res != null ? res.Name : ""), resId));
						}
						else
						{
							SendLocalNotice(p, "[煉金預覽] 這組材料無法合成");
						}
						break;
					}
					catch
					{
						SendLocalNotice(p, "[系統] :compound 指令格式錯誤");
						break;
					}
				case ":tent":
					try
					{
						string sub = (array.Length > 1) ? array[1].ToLowerInvariant() : "open";
						if (p.Tent == null) break;
						if (sub == "open")
						{
							p.Tent.Open();
							SendLocalNotice(p, "[帳篷] 已開啟帳篷");
						}
						else if (sub == "enter")
						{
							if (p.Tent.IsClosed) p.Tent.Open();
							GameMap gm = p.CurMap as GameMap;
							if (gm != null) gm.onEnterTent(p.CharID, p);
						}
						else if (sub == "close")
						{
							p.Tent.Close();
							SendLocalNotice(p, "[帳篷] 已收起帳篷");
						}
						else if (sub == "exit")
						{
							if (p.CurMap is Game.Code.Tent)
							{
								((Game.Code.Tent)p.CurMap).Exit(p);
							}
						}
						else if (sub == "lock")
						{
							p.Tent.SetLocked(!p.Tent.Locked);
							SendLocalNotice(p, "[帳篷] 上鎖狀態: " + (p.Tent.Locked ? "已上鎖" : "已解鎖"));
						}
						else if (sub == "floor" && array.Length >= 3)
						{
							p.Tent.SetFloorColor(ushort.Parse(array[2]));
							SendLocalNotice(p, "[帳篷] 已更換地板顏色");
						}
						else if (sub == "wall" && array.Length >= 3)
						{
							p.Tent.SetWallColor(ushort.Parse(array[2]));
							SendLocalNotice(p, "[帳篷] 已更換牆壁樣式");
						}
						else
						{
							SendLocalNotice(p, "[帳篷] 用法: :tent [open|enter|exit|close|lock|floor <id>|wall <id>]");
						}
						break;
					}
					catch
					{
						SendLocalNotice(p, "[系統] :tent 指令格式錯誤");
						break;
					}
				case ":craft":
					try
					{
						if (array.Length < 2)
						{
							SendLocalNotice(p, "[工作台] 用法: :craft list <toolId> | :craft <outputItemId> [qty]");
							break;
						}
						if (array[1].ToLowerInvariant() == "list")
						{
							ushort toolId = (array.Length >= 3) ? ushort.Parse(array[2]) : (ushort)0;
							List<DataFiles.Compound2Recipe> recs = (toolId > 0) ? DataFiles.Compound2DatLoader.GetByTool(toolId) : DataFiles.Compound2DatLoader.GetAll();
							StringBuilder sb = new StringBuilder("[工作台配方] ");
							int max = Math.Min(8, recs.Count);
							for (int ri = 0; ri < max; ri++)
							{
								DataFiles.ItemPriceInfo oi = DataFiles.ItemDatLoader.Get(recs[ri].OutputItemID);
								sb.AppendFormat("{0}({1}) ", oi != null ? oi.Name : "", recs[ri].OutputItemID);
							}
							sb.AppendFormat("(共 {0} 筆)", recs.Count);
							SendLocalNotice(p, sb.ToString());
						}
						else
						{
							ushort outId = ushort.Parse(array[1]);
							int qty = (array.Length >= 3) ? int.Parse(array[2]) : 1;
							string msg;
							DataFiles.Compound2DatLoader.TryCraft(p, outId, qty, false, out msg);
							SendLocalNotice(p, "[工作台] " + msg);
						}
						break;
					}
					catch
					{
						SendLocalNotice(p, "[系統] :craft 指令格式錯誤");
						break;
					}
				case ":vehicle":
					try
					{
						string sub = (array.Length > 1) ? array[1].ToLowerInvariant() : "list";
						if (sub == "list")
						{
							SendLocalNotice(p, "[交通工具] 目前騎乘: " + p.ActiveVehicleId + " (總載具數 " + DataFiles.TrafficDatLoader.Count + ")");
						}
						else if (sub == "add" && array.Length >= 3)
						{
							ushort vid = ushort.Parse(array[2]);
							int added = p.Inv.AddItem(vid, 1);
							SendLocalNotice(p, added > 0 ? "[交通工具] 已發放載具 " + vid : "[交通工具] 背包空間不足");
						}
						else if (sub == "ride" && array.Length >= 3)
						{
							ushort vid = ushort.Parse(array[2]);
							ushort resolved = DataFiles.TrafficDatLoader.ResolveVehicleId(vid);
							if (resolved > 0 && p.MountVehicle(resolved, true))
							{
								SendLocalNotice(p, "[交通工具] 已搭乘載具 " + resolved);
							}
							else
							{
								SendLocalNotice(p, "[交通工具] 無法搭乘 " + vid);
							}
						}
						else if (sub == "off")
						{
							p.DismountVehicle(true);
							SendLocalNotice(p, "[交通工具] 已解除載具");
						}
						else
						{
							SendLocalNotice(p, "[交通工具] 用法: :vehicle [list|add <id>|ride <id>|off]");
						}
						break;
					}
					catch
					{
						SendLocalNotice(p, "[系統] :vehicle 指令格式錯誤");
						break;
					}
				case ":party":
					try
					{
						string sub = (array.Length > 1) ? array[1].ToLowerInvariant() : "list";
						if (sub == "list")
						{
							List<uint> ms = Server.PartyManager.GetPartyMembers(p.CharID);
							if (ms.Count == 0)
							{
								SendLocalNotice(p, "[組隊] 目前未在隊伍中");
							}
							else
							{
								StringBuilder sb = new StringBuilder("[組隊成員] ");
								for (int mi = 0; mi < ms.Count; mi++)
								{
									sb.Append(ms[mi]);
									if (Server.PartyManager.IsLeader(ms[mi])) sb.Append("(隊長)");
									sb.Append(" ");
								}
								SendLocalNotice(p, sb.ToString().TrimEnd());
							}
						}
						else if (sub == "invite" && array.Length >= 3)
						{
							Player tgt = ResolvePlayerArg(array[2]);
							string msg;
							Server.PartyManager.Invite(p, tgt, out msg);
							SendLocalNotice(p, "[組隊] " + msg);
						}
						else if (sub == "accept")
						{
							string msg;
							Server.PartyManager.AcceptInvite(p, 0, out msg);
							SendLocalNotice(p, "[組隊] " + msg);
						}
						else if (sub == "leave")
						{
							Server.PartyManager.Leave(p);
							SendLocalNotice(p, "[組隊] 已離開隊伍");
						}
						else if (sub == "kick" && array.Length >= 3)
						{
							uint tid = uint.Parse(array[2]);
							bool ok = Server.PartyManager.Kick(p, tid);
							SendLocalNotice(p, ok ? "[組隊] 已踢除成員 " + tid : "[組隊] 無法踢除");
						}
						else
						{
							SendLocalNotice(p, "[組隊] 用法: :party [list|invite <name/id>|accept|leave|kick <id>]");
						}
						break;
					}
					catch
					{
						SendLocalNotice(p, "[系統] :party 指令格式錯誤");
						break;
					}
				case ":trade":
					try
					{
						string sub = (array.Length > 1) ? array[1].ToLowerInvariant() : "";
						string msg;
						if (sub == "req" && array.Length >= 3)
						{
							Player tgt = ResolvePlayerArg(array[2]);
							Server.TradeManager.RequestTrade(p, tgt, out msg);
							SendLocalNotice(p, "[交易] " + msg);
						}
						else if (sub == "accept")
						{
							Server.TradeManager.AcceptTrade(p, 0, out msg);
							SendLocalNotice(p, "[交易] " + msg);
						}
						else if (sub == "cancel")
						{
							Server.TradeManager.CancelTrade(p);
						}
						else if (sub == "gold" && array.Length >= 3)
						{
							Server.TradeManager.SetOfferGold(p, uint.Parse(array[2]), out msg);
							SendLocalNotice(p, "[交易] " + msg);
						}
						else if (sub == "item" && array.Length >= 4)
						{
							Server.TradeManager.SetOfferItem(p, byte.Parse(array[2]), byte.Parse(array[3]), out msg);
							SendLocalNotice(p, "[交易] " + msg);
						}
						else if (sub == "confirm")
						{
							Server.TradeManager.ConfirmTrade(p, out msg);
							SendLocalNotice(p, "[交易] " + msg);
						}
						else
						{
							SendLocalNotice(p, "[交易] 用法: :trade [req <name/id>|accept|gold <amt>|item <slot> <qty>|confirm|cancel]");
						}
						break;
					}
					catch
					{
						SendLocalNotice(p, "[系統] :trade 指令格式錯誤");
						break;
					}
				case ":friend":
					try
					{
						string sub = (array.Length > 1) ? array[1].ToLowerInvariant() : "list";
						if (sub == "list")
						{
							List<uint> fs = p.GetFriendsSnapshot();
							if (fs.Count == 0)
							{
								SendLocalNotice(p, "[好友] 目前沒有好友");
							}
							else
							{
								StringBuilder sb = new StringBuilder("[好友名單] ");
								for (int fi = 0; fi < fs.Count; fi++) sb.Append(fs[fi] + " ");
								SendLocalNotice(p, sb.ToString().TrimEnd());
							}
						}
						else if (sub == "add" && array.Length >= 3)
						{
							Player tgt = ResolvePlayerArg(array[2]);
							uint fid = (tgt != null) ? tgt.CharID : uint.Parse(array[2]);
							if (p.AddFriend(fid))
							{
								Wonderland_Private_Server.ActionCodes.AC14.SendFriendEntry(p, fid);
								SendLocalNotice(p, "[好友] 已新增好友 " + fid);
							}
							else
							{
								SendLocalNotice(p, "[好友] 新增失敗");
							}
						}
						else if (sub == "del" && array.Length >= 3)
						{
							uint fid = uint.Parse(array[2]);
							SendLocalNotice(p, p.RemoveFriend(fid) ? "[好友] 已刪除好友 " + fid : "[好友] 找不到該好友");
						}
						else
						{
							SendLocalNotice(p, "[好友] 用法: :friend [list|add <name/id>|del <id>]");
						}
						break;
					}
					catch
					{
						SendLocalNotice(p, "[系統] :friend 指令格式錯誤");
						break;
					}
				case ":reborn":
					try
					{
						if (array.Length < 2)
						{
							SendLocalNotice(p, "[轉生] 用法: :reborn <jobId 1..6> (1=殺手 2=武士 3=騎士 4=智者 5=先知 6=牧師)");
							break;
						}
						byte jid = byte.Parse(array[1]);
						if (jid < 1 || jid > 6)
						{
							SendLocalNotice(p, "[轉生] 職業代碼必須為 1..6");
							break;
						}
						if (p.PerformReborn((RebornJob)jid))
						{
							SendLocalNotice(p, "[轉生] 轉生成功！職業=" + ((RebornJob)jid).ToString() + "，獲得額外 50 點屬性點");
						}
						else
						{
							SendLocalNotice(p, "[轉生] 無法轉生（可能已經轉生過）");
						}
						break;
					}
					catch
					{
						SendLocalNotice(p, "[系統] :reborn 指令格式錯誤");
						break;
					}
				case ":im":
				case ":points":
					try
					{
						int amount = 1000;
						if (array.Length >= 2)
						{
							int parsed;
							if (!int.TryParse(array[1], out parsed))
							{
								SendLocalNotice(p, "[商城] 用法: :im <點數> (預設 1000)");
								break;
							}
							amount = parsed;
						}
						if (Wonderland_Private_Server.ActionCodes.AC75.AddIM(p, amount))
						{
							int bal = (p.UserAcc != null) ? p.UserAcc.IM : 0;
							SendLocalNotice(p, "[商城] 點數已更新 (" + (amount >= 0 ? "+" : "") + amount + ")，目前點數: " + bal);
						}
						else
						{
							SendLocalNotice(p, "[商城] 更新點數失敗（帳號未綁定或資料庫錯誤）");
						}
						break;
					}
					catch
					{
						SendLocalNotice(p, "[系統] :im 指令格式錯誤");
						break;
					}
				default:
				{
					if (p.CurMap == null) break;
					SendPacket chatPkt = new SendPacket(17652);
					chatPkt.Pack8(2);
					chatPkt.Pack8(2);
					chatPkt.Pack32(p.CharID);
					byte[] msgBytes = Encoding.GetEncoding(950).GetBytes(text ?? "");
					if (msgBytes.Length > 0) chatPkt.PackArray(msgBytes);
					p.CurMap.Broadcast(chatPkt, "Ex", p.CharID);
					break;
				}
				}
			}
			catch (Exception ex)
			{
				log.Error(ex.Message, ex);
			}
		}

		private static void SendLocalNotice(Player p, string msg)
		{
			if (p == null) return;
			try
			{
				SendPacket pkt = new SendPacket(17652);
				pkt.Pack8(2);
				pkt.Pack8(2);
				pkt.Pack32(p.CharID);
				byte[] bytes = Encoding.GetEncoding(950).GetBytes(msg ?? "");
				if (bytes.Length > 0) pkt.PackArray(bytes);
				p.Send(pkt);
			}
			catch
			{
			}
		}
	}
}
