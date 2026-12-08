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
			if (b == 2)
			{
				Recv2(r, p);
			}
		}

		private void Recv1(Player p, RecievePacket r)
		{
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
						if (array.Length >= 4 && array[1] == "set")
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
							}
						}
						break;
					}
					catch
					{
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
