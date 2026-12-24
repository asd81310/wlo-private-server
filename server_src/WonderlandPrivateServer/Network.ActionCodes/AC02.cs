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
		public const int MaxChatBytes = 255;
		public const int MaxNoticeBytes = 512;
		public const int MaxImGrant = 1000000;

		private static readonly Encoding Big5 = Encoding.GetEncoding(950);

		public override int ID
		{
			get
			{
				return 2;
			}
		}

		private static bool IsPlayerConnected(Player p)
		{
			if (p == null) return false;
			try
			{
				return !p.isDisconnected();
			}
			catch
			{
				return false;
			}
		}

		private static bool TryReadChatMessage(RecievePacket r, out string msg, out bool tooLong)
		{
			msg = "";
			tooLong = false;
			if (r == null || r.Buffer == null)
			{
				return false;
			}
			int totalLen = Math.Min(r.Count, r.Buffer.Length);
			int ptr = r.GetPtr();
			if (ptr < 0 || ptr >= totalLen)
			{
				return false;
			}
			int byteLen = totalLen - ptr;
			if (byteLen > MaxChatBytes)
			{
				tooLong = true;
				r.SetPtr(totalLen);
				return false;
			}
			string raw = Big5.GetString(r.Buffer, ptr, byteLen);
			r.SetPtr(totalLen);
			if (string.IsNullOrEmpty(raw))
			{
				return false;
			}
			if (raw.IndexOf('\0') >= 0)
			{
				raw = raw.Replace("\0", "");
			}
			if (string.IsNullOrWhiteSpace(raw))
			{
				return false;
			}
			msg = raw;
			return true;
		}

		private static byte[] EncodeSafeBytes(string msg, int maxBytes)
		{
			if (string.IsNullOrEmpty(msg) || maxBytes <= 0)
			{
				return new byte[0];
			}
			byte[] bytes = Big5.GetBytes(msg);
			if (bytes.Length <= maxBytes)
			{
				return bytes;
			}
			int len = msg.Length;
			while (len > 0)
			{
				len--;
				string sub = msg.Substring(0, len);
				if (Big5.GetByteCount(sub) <= maxBytes)
				{
					return Big5.GetBytes(sub);
				}
			}
			return new byte[0];
		}

		private static SendPacket BuildChannelPacket(byte subCode, uint senderCharId, byte[] msgBytes)
		{
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(2);
			pkt.Pack8(subCode);
			pkt.Pack32(senderCharId);
			if (msgBytes != null && msgBytes.Length > 0)
			{
				pkt.PackArray(msgBytes);
			}
			return pkt;
		}

		public override void ProcessPkt(Player r, RecievePacket p)
		{
			if (r == null || p == null || p.Buffer == null)
			{
				return;
			}
			try
			{
				int totalLen = Math.Min(p.Count, p.Buffer.Length);
				int ptr = p.GetPtr();
				if (ptr < 0 || ptr >= totalLen)
				{
					return;
				}
				byte b = p.Unpack8();
				switch (b)
				{
				case 1:
					Recv1(r, p);
					break;
				case 2:
					Recv2(r, p);
					break;
				case 3:
					Recv3(r, p);
					break;
				case 5:
					Recv5(r, p);
					break;
				default:
					PacketTrace.Unhandled(r, p, "AC02 switch has no case for this sub");
					break;
				}
			}
			catch (Exception ex)
			{
				log.Error(ex.Message, ex);
			}
		}

		private void Recv1(Player p, RecievePacket r)
		{
			try
			{
				if (p == null || r == null || r.Buffer == null) return;
				int totalLen = Math.Min(r.Count, r.Buffer.Length);
				if (r.GetPtr() < 0 || r.GetPtr() + 4 > totalLen) return;
				uint targetId = r.Unpack32();
				string msg;
				bool tooLong;
				if (!TryReadChatMessage(r, out msg, out tooLong))
				{
					if (tooLong)
					{
						SendLocalNotice(p, "[密語] 訊息過長（上限 " + MaxChatBytes + " 位元組）");
					}
					return;
				}
				if (targetId == 0)
				{
					SendLocalNotice(p, "[密語] 無效的密語對象");
					return;
				}
				Player target = (cGlobal.gCharacterDataBase != null) ? cGlobal.gCharacterDataBase.GetOnlinePlayer(targetId) : null;
				if (!IsPlayerConnected(target))
				{
					SendLocalNotice(p, "[密語] 對方目前不在線上");
					return;
				}
				byte[] msgBytes = EncodeSafeBytes(msg, MaxChatBytes);
				if (msgBytes.Length == 0) return;
				target.Send(BuildChannelPacket(1, p.CharID, msgBytes));
			}
			catch
			{
			}
		}

		private void Recv3(Player p, RecievePacket r)
		{
			try
			{
				if (p == null || r == null || r.Buffer == null) return;
				string msg;
				bool tooLong;
				if (!TryReadChatMessage(r, out msg, out tooLong))
				{
					if (tooLong)
					{
						SendLocalNotice(p, "[隊伍] 訊息過長（上限 " + MaxChatBytes + " 位元組）");
					}
					return;
				}
				List<uint> members = Server.PartyManager.GetPartyMembers(p.CharID);
				if (members == null || members.Count == 0)
				{
					SendLocalNotice(p, "[隊伍] 目前未在隊伍中");
					return;
				}
				if (cGlobal.gCharacterDataBase == null) return;
				byte[] msgBytes = EncodeSafeBytes(msg, MaxChatBytes);
				if (msgBytes.Length == 0) return;
				SendPacket pkt = BuildChannelPacket(3, p.CharID, msgBytes);
				for (int i = 0; i < members.Count; i++)
				{
					uint mid = members[i];
					if (mid == 0 || mid == p.CharID) continue;
					Player member = cGlobal.gCharacterDataBase.GetOnlinePlayer(mid);
					if (IsPlayerConnected(member))
					{
						member.Send(pkt);
					}
				}
			}
			catch
			{
			}
		}

		private void Recv5(Player p, RecievePacket r)
		{
			try
			{
				if (p == null || r == null || r.Buffer == null) return;
				string msg;
				bool tooLong;
				if (!TryReadChatMessage(r, out msg, out tooLong))
				{
					if (tooLong)
					{
						SendLocalNotice(p, "[全頻] 訊息過長（上限 " + MaxChatBytes + " 位元組）");
					}
					return;
				}
				if (cGlobal.gCharacterDataBase == null) return;
				List<Player> online = cGlobal.gCharacterDataBase.GetAllOnlinePlayers();
				if (online == null || online.Count == 0) return;
				byte[] msgBytes = EncodeSafeBytes(msg, MaxChatBytes);
				if (msgBytes.Length == 0) return;
				SendPacket pkt = BuildChannelPacket(5, p.CharID, msgBytes);
				for (int i = 0; i < online.Count; i++)
				{
					Player target = online[i];
					if (target == null || target.CharID == p.CharID || !IsPlayerConnected(target)) continue;
					target.Send(pkt);
				}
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

		private static void BroadcastMapChat(Player p, string text)
		{
			if (p == null || p.CurMap == null || string.IsNullOrWhiteSpace(text))
			{
				return;
			}
			byte[] msgBytes = EncodeSafeBytes(text, MaxChatBytes);
			if (msgBytes.Length == 0)
			{
				return;
			}
			p.CurMap.Broadcast(BuildChannelPacket(2, p.CharID, msgBytes), "Ex", p.CharID);
		}

		private void Recv2(Player p, RecievePacket r)
		{
			try
			{
				if (p == null || r == null || r.Buffer == null) return;
				string text;
				bool tooLong;
				if (!TryReadChatMessage(r, out text, out tooLong))
				{
					if (tooLong)
					{
						SendLocalNotice(p, "[系統] 訊息過長（上限 " + MaxChatBytes + " 位元組）");
					}
					return;
				}
				string trimmed = text.Trim();
				if (trimmed.Length == 0)
				{
					return;
				}
				if (!trimmed.StartsWith(":"))
				{
					BroadcastMapChat(p, text);
					return;
				}
				string[] array = trimmed.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
				if (array.Length < 1)
				{
					return;
				}
				switch (array[0].ToLowerInvariant())
				{
				case ":item":
				{
					if (p.Inv == null)
					{
						SendLocalNotice(p, "[物品] 背包尚未就緒");
						break;
					}
					if (array.Length < 3 || !string.Equals(array[1], "add", StringComparison.OrdinalIgnoreCase))
					{
						SendLocalNotice(p, "[物品] 用法: :item add <itemId> [qty]");
						break;
					}
					ushort itemId = 0;
					if (!ushort.TryParse(array[2], out itemId) || itemId == 0)
					{
						SendLocalNotice(p, "[物品] 無效的物品 ID (須為 1..65535)");
						break;
					}
					byte amt = 1;
					if (array.Length >= 4)
					{
						if (!byte.TryParse(array[3], out amt) || amt == 0)
						{
							SendLocalNotice(p, "[物品] 無效的數量 (須為 1..255)");
							break;
						}
					}
					if (itemId == 34076)
					{
						bool has34076 = p.Inv.ContainsItem(34076) || (p.Eqs != null && p.Eqs.IsEquipped(34076));
						if (!has34076)
						{
							p.Inv.AddItem(itemId, amt);
						}
					}
					else
					{
						int added = p.Inv.AddItem(itemId, amt);
						if (added <= 0)
						{
							SendLocalNotice(p, "[物品] 無法發放物品 ID=" + itemId + "（無效 ID 或背包空間不足）");
						}
					}
					break;
				}
				case ":qback":
				case ":任務回溯":
				{
					int stepsBack = 1;
					if (array.Length >= 2)
					{
						int parsedSteps;
						if (int.TryParse(array[1], out parsedSteps) && parsedSteps >= 1)
						{
							stepsBack = parsedSteps;
						}
					}
					string qMsg;
					Server.QuestEventEngine.RollbackLastQuestCheckpoint(p, stepsBack, out qMsg);
					SendLocalNotice(p, qMsg);
					break;
				}
				case ":qlist":
				case ":任務紀錄":
				{
					SendLocalNotice(p, Server.QuestEventEngine.FormatCheckpoints(p));
					break;
				}
				case ":sort":
				case ":整理":
				{
					if (p.Inv == null)
					{
						SendLocalNotice(p, "[整理] 背包尚未就緒");
						break;
					}
					if (p.IsInActiveBattle() || (p.CharID > 0 && Server.BattleManager.IsInBattle(p.CharID)))
					{
						SendLocalNotice(p, "[整理] 戰鬥中無法整理道具欄");
						break;
					}
					if (p.IsInActiveTrade() || (p.CharID > 0 && Server.TradeManager.IsInTrade(p.CharID)))
					{
						SendLocalNotice(p, "[整理] 交易中無法整理道具欄");
						break;
					}
					if (p.ActiveVehicleId != 0)
					{
						SendLocalNotice(p, "[整理] 騎乘載具中無法整理道具欄，請先下載具再試");
						break;
					}
					int mergedStacks;
					int totalItems;
					string failReason;
					if (p.Inv.SortAndSync(out mergedStacks, out totalItems, out failReason))
					{
						if (totalItems > 0 && cGlobal.gCharacterDataBase != null && p.CharID > 0)
						{
							try { cGlobal.gCharacterDataBase.WritePlayer(p.CharID, p); } catch { }
						}
						if (totalItems == 0)
						{
							SendLocalNotice(p, "[整理] 道具欄目前為空，無需整理");
						}
						else
						{
							SendLocalNotice(p, string.Format("[整理] 道具欄整理完成（共 {0} 項，合併 {1} 組堆疊）", totalItems, mergedStacks));
						}
					}
					else
					{
						SendLocalNotice(p, "[整理] " + failReason);
					}
					break;
				}
				case ":warp":
					try
					{
						if (array.Length < 4)
						{
							SendLocalNotice(p, "[傳送] 用法: :warp <mapId> <x> <y>");
							break;
						}
						ushort dstMap = 0;
						ushort dstX = 0;
						ushort dstY = 0;
						if (!ushort.TryParse(array[1], out dstMap) || dstMap == 0 ||
							!ushort.TryParse(array[2], out dstX) ||
							!ushort.TryParse(array[3], out dstY))
						{
							SendLocalNotice(p, "[傳送] 無效的地圖或座標參數 (mapId 須為 1..65535，x/y 須為 0..65535)");
							break;
						}
						if (p.CurMap == null)
						{
							SendLocalNotice(p, "[傳送] 目前不在地圖中，無法傳送");
							break;
						}
						WarpData warpData = new WarpData();
						warpData.DstMap = dstMap;
						warpData.DstX_Axis = dstX;
						warpData.DstY_Axis = dstY;
						p.CurMap.Teleport(TeleportType.CmD, p, 0, warpData);
						break;
					}
					catch
					{
						SendLocalNotice(p, "[系統] :warp 指令執行失敗");
						break;
					}
				case ":battle":
					try
					{
						List<DataFiles.NpcInfo> mobs = new List<DataFiles.NpcInfo>();
						if (array.Length > 1)
						{
							ushort npcId = 0;
							if (!ushort.TryParse(array[1], out npcId) || npcId == 0)
							{
								SendLocalNotice(p, "[戰鬥] 用法: :battle [npcId 1..65535]");
								break;
							}
							DataFiles.NpcInfo one = DataFiles.NpcDatLoader.Get(npcId);
							if (one == null)
							{
								SendLocalNotice(p, "[戰鬥] 找不到怪物 NpcID=" + npcId);
								break;
							}
							mobs.Add(one);
						}
						if (mobs.Count == 0)
						{
							ushort mapId = (ushort)(p.CurMap != null ? p.CurMap.MapID : 10001u);
							mobs = DataFiles.NpcDatLoader.PickWildMobs(mapId, p.Level, new Random());
						}
						if (mobs == null || mobs.Count == 0)
						{
							SendLocalNotice(p, "[戰鬥] 此地圖找不到可用怪物");
							break;
						}
						Server.BattleManager.StartWildBattle(p, mobs, 140);
						break;
					}
					catch
					{
						SendLocalNotice(p, "[系統] :battle 指令格式錯誤");
						break;
					}
				case ":btest":
					try
					{
						int v = 1;
						if (array.Length > 1)
						{
							if (!int.TryParse(array[1], out v) || v < 0)
							{
								SendLocalNotice(p, "[系統] 用法: :btest [variant >= 0]");
								break;
							}
						}
						List<DataFiles.NpcInfo> mobs = new List<DataFiles.NpcInfo>();
						DataFiles.NpcInfo jelly = DataFiles.NpcDatLoader.Get(17001) ?? DataFiles.NpcDatLoader.Get(11001);
						if (jelly != null) mobs.Add(jelly);
						Server.BattleManager.StartWildBattleVariant(p, mobs, 140, v);
						break;
					}
					catch
					{
						SendLocalNotice(p, "[系統] :btest 指令格式錯誤");
						break;
					}
				case ":bround":
					try
					{
						int rm = 1;
						if (array.Length > 1)
						{
							if (!int.TryParse(array[1], out rm) || rm < 0)
							{
								SendLocalNotice(p, "[系統] 用法: :bround [mode >= 0]");
								break;
							}
						}
						Server.BattleManager.TestRoundMode(p, rm);
						break;
					}
					catch
					{
						SendLocalNotice(p, "[系統] :bround 指令格式錯誤");
						break;
					}
				case ":rtest":
					try
					{
						int rm = 1;
						if (array.Length > 1)
						{
							if (!int.TryParse(array[1], out rm) || rm < 0)
							{
								SendLocalNotice(p, "[系統] 用法: :rtest [mode >= 0]");
								break;
							}
						}
						Server.BattleManager.TestRoundPacket(p, rm);
						break;
					}
					catch
					{
						SendLocalNotice(p, "[系統] :rtest 指令格式錯誤");
						break;
					}
				case ":mtest":
					try
					{
						int mv = 1;
						ushort cid = 13;
						if (array.Length > 1)
						{
							if (!int.TryParse(array[1], out mv) || mv < 1 || mv > 4)
							{
								SendLocalNotice(p, "[系統] 用法: :mtest [1..4] [clickId]");
								break;
							}
						}
						if (array.Length > 2)
						{
							if (!ushort.TryParse(array[2], out cid) || cid == 0)
							{
								SendLocalNotice(p, "[系統] 用法: :mtest [1..4] [clickId 1..65535]");
								break;
							}
						}
						ushort tx = (ushort)Math.Max(40, p.CurX - 60);
						ushort ty = (ushort)Math.Max(40, p.CurY - 40);
						SendPacket mp = new SendPacket(17652);
						if (mv == 1) { mp.Pack8(22); mp.Pack8(1); mp.Pack16(cid); mp.Pack8(2); mp.Pack16(tx); mp.Pack16(ty); }
						else if (mv == 2) { mp.Pack8(22); mp.Pack8(2); mp.Pack16(cid); mp.Pack16(tx); mp.Pack16(ty); }
						else if (mv == 3) { mp.Pack8(22); mp.Pack8(2); mp.Pack16(cid); mp.Pack8(2); mp.Pack16(tx); mp.Pack16(ty); }
						else { mp.Pack8(22); mp.Pack8(1); mp.Pack8((byte)cid); mp.Pack8(2); mp.Pack16(tx); mp.Pack16(ty); }
						p.Send(mp);
						break;
					}
					catch
					{
						SendLocalNotice(p, "[系統] :mtest 指令格式錯誤");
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
							int count = (qfs != null) ? qfs.Count : 0;
							StringBuilder sb = new StringBuilder("[任務旗標] ");
							int max = Math.Min(15, count);
							for (int qi = 0; qi < max; qi++) sb.AppendFormat("{0}={1} ", qfs[qi].Key, qfs[qi].Value);
							sb.AppendFormat("(共 {0} 個)", count);
							SendLocalNotice(p, sb.ToString());
						}
						else if (sub == "set")
						{
							ushort qFlag = 0;
							int qVal = 0;
							if (array.Length < 4 || !ushort.TryParse(array[2], out qFlag) || qFlag == 0 || !int.TryParse(array[3], out qVal))
							{
								SendLocalNotice(p, "[任務] 用法: :quest set <flagId 1..65535> <val>");
								break;
							}
							p.SetQuestFlag(qFlag, qVal);
							if (cGlobal.gCharacterDataBase != null && p.CharID > 0)
							{
								cGlobal.gCharacterDataBase.SaveQuestFlag(p.CharID, qFlag, qVal);
							}
							SendLocalNotice(p, string.Format("[任務旗標] 已設定 {0} = {1}", qFlag, qVal));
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
							if (snap == null || snap.Count == 0)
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
						else if (subCmd == "add")
						{
							ushort sid = 0;
							byte lv = 1;
							if (array.Length < 3 || !ushort.TryParse(array[2], out sid) || sid == 0)
							{
								SendLocalNotice(p, "[系統] 用法: :skill add <id 1..65535> [lv 1..255]");
								break;
							}
							if (array.Length >= 4)
							{
								if (!byte.TryParse(array[3], out lv) || lv == 0)
								{
									SendLocalNotice(p, "[系統] 技能等級須為 1..255");
									break;
								}
							}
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
							if (starters != null)
							{
								for (int si = 0; si < starters.Length; si++)
								{
									p.SetSkill(starters[si], 1, true);
								}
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
							if (starters != null)
							{
								for (int si = 0; si < starters.Length; si++)
								{
									p.SetSkill(starters[si], 1, false);
								}
							}
							List<ushort> unlocked = DataFiles.SkillDatLoader.GetUnlockableSkillsByStats(
								p.Element, p.Str, p.Con, p.Int, p.Wis, p.Agi, p.HasSkill);
							if (unlocked != null)
							{
								for (int ui = 0; ui < unlocked.Count; ui++)
								{
									p.SetSkill(unlocked[ui], 1, false);
								}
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
							if (snap == null || snap.Count == 0)
							{
								SendLocalNotice(p, "[系統] 目前沒有任何夥伴/寵物");
							}
							else
							{
								StringBuilder sb = new StringBuilder("[寵物] ");
								for (int pi = 0; pi < snap.Count; pi++)
								{
									PetData pt = snap[pi];
									if (pt == null) continue;
									sb.AppendFormat("[{0}]{1}({2}) Lv.{3} HP {4}/{5}{6} ",
										pt.Slot, pt.Name, pt.NpcID, pt.Level, pt.CurHP, pt.FullHP, pt.IsActive ? "[出戰]" : "");
								}
								SendLocalNotice(p, sb.ToString().TrimEnd());
							}
						}
						else if (subCmd == "add")
						{
							ushort npcId = 0;
							if (array.Length < 3 || !ushort.TryParse(array[2], out npcId) || npcId == 0)
							{
								SendLocalNotice(p, "[系統] 用法: :pet add <npcId 1..65535> [level 1..199]");
								break;
							}
							byte petLv = 0;
							if (array.Length >= 4)
							{
								byte parsedLv;
								if (byte.TryParse(array[3], out parsedLv) && parsedLv >= 1 && parsedLv <= PetData.MaxLevel)
								{
									petLv = parsedLv;
								}
							}
							PetData pt = Server.PetHelper.CreateByNpcId(npcId, petLv);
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
						else if (subCmd == "active")
						{
							byte slot = 0;
							if (array.Length < 3 || !byte.TryParse(array[2], out slot) || slot < 1 || slot > 4)
							{
								SendLocalNotice(p, "[系統] 用法: :pet active <slot 1..4>");
								break;
							}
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
						else if (subCmd == "del")
						{
							if (Server.BattleManager.IsInBattle(p.CharID))
							{
								SendLocalNotice(p, "[系統] 戰鬥中無法放生夥伴");
								break;
							}
							byte slot = 0;
							if (array.Length < 3 || !byte.TryParse(array[2], out slot) || slot < 1 || slot > 4)
							{
								SendLocalNotice(p, "[系統] 用法: :pet del <slot 1..4>");
								break;
							}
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
						ushort id1 = 0;
						ushort id2 = 0;
						if (array.Length < 3 || !ushort.TryParse(array[1], out id1) || id1 == 0 || !ushort.TryParse(array[2], out id2) || id2 == 0)
						{
							SendLocalNotice(p, "[系統] 用法: :compound <itemId1> <itemId2>");
							break;
						}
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
						if (p.Tent == null)
						{
							SendLocalNotice(p, "[帳篷] 帳篷尚未就緒");
							break;
						}
						if (sub == "open")
						{
							p.Tent.Open();
							SendLocalNotice(p, "[帳篷] 已開啟帳篷");
						}
						else if (sub == "enter")
						{
							GameMap gm = p.CurMap as GameMap;
							if (gm == null)
							{
								SendLocalNotice(p, "[帳篷] 目前不在可進入帳篷的地圖");
								break;
							}
							if (p.Tent.IsClosed) p.Tent.Open();
							gm.onEnterTent(p.CharID, p);
						}
						else if (sub == "close")
						{
							p.Tent.Close();
							SendLocalNotice(p, "[帳篷] 已收起帳篷");
						}
						else if (sub == "exit")
						{
							Game.Code.Tent tentMap = p.CurMap as Game.Code.Tent;
							if (tentMap != null)
							{
								tentMap.Exit(p);
							}
							else
							{
								SendLocalNotice(p, "[帳篷] 目前不在帳篷內");
							}
						}
						else if (sub == "lock")
						{
							p.Tent.SetLocked(!p.Tent.Locked);
							SendLocalNotice(p, "[帳篷] 上鎖狀態: " + (p.Tent.Locked ? "已上鎖" : "已解鎖"));
						}
						else if (sub == "floor")
						{
							ushort floorId = 0;
							if (array.Length < 3 || !ushort.TryParse(array[2], out floorId))
							{
								SendLocalNotice(p, "[帳篷] 用法: :tent floor <id 0..65535>");
								break;
							}
							p.Tent.SetFloorColor(floorId);
							SendLocalNotice(p, "[帳篷] 已更換地板顏色");
						}
						else if (sub == "wall")
						{
							ushort wallId = 0;
							if (array.Length < 3 || !ushort.TryParse(array[2], out wallId))
							{
								SendLocalNotice(p, "[帳篷] 用法: :tent wall <id 0..65535>");
								break;
							}
							p.Tent.SetWallColor(wallId);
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
							ushort toolId = 0;
							if (array.Length >= 3)
							{
								if (!ushort.TryParse(array[2], out toolId))
								{
									SendLocalNotice(p, "[工作台] 無效的工具 ID (須為 0..65535)");
									break;
								}
							}
							List<DataFiles.Compound2Recipe> recs = (toolId > 0) ? DataFiles.Compound2DatLoader.GetByTool(toolId) : DataFiles.Compound2DatLoader.GetAll();
							int count = (recs != null) ? recs.Count : 0;
							StringBuilder sb = new StringBuilder("[工作台配方] ");
							int max = Math.Min(8, count);
							for (int ri = 0; ri < max; ri++)
							{
								DataFiles.ItemPriceInfo oi = DataFiles.ItemDatLoader.Get(recs[ri].OutputItemID);
								sb.AppendFormat("{0}({1}) ", oi != null ? oi.Name : "", recs[ri].OutputItemID);
							}
							sb.AppendFormat("(共 {0} 筆)", count);
							SendLocalNotice(p, sb.ToString());
						}
						else
						{
							ushort outId = 0;
							int qty = 1;
							if (!ushort.TryParse(array[1], out outId) || outId == 0)
							{
								SendLocalNotice(p, "[工作台] 無效的成品物品 ID (須為 1..65535)");
								break;
							}
							if (array.Length >= 3)
							{
								if (!int.TryParse(array[2], out qty) || qty <= 0 || qty > 99)
								{
									SendLocalNotice(p, "[工作台] 無效的製作數量 (須為 1..99)");
									break;
								}
							}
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
						else if (sub == "add")
						{
							if (p.Inv == null)
							{
								SendLocalNotice(p, "[交通工具] 背包尚未就緒");
								break;
							}
							ushort vid = 0;
							if (array.Length < 3 || !ushort.TryParse(array[2], out vid) || vid == 0)
							{
								SendLocalNotice(p, "[交通工具] 用法: :vehicle add <id 1..65535>");
								break;
							}
							int added = p.Inv.AddItem(vid, 1);
							SendLocalNotice(p, added > 0 ? "[交通工具] 已發放載具 " + vid : "[交通工具] 背包空間不足或無效 ID");
						}
						else if (sub == "ride")
						{
							ushort vid = 0;
							if (array.Length < 3 || !ushort.TryParse(array[2], out vid) || vid == 0)
							{
								SendLocalNotice(p, "[交通工具] 用法: :vehicle ride <id 1..65535>");
								break;
							}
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
							if (ms == null || ms.Count == 0)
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
						else if (sub == "kick")
						{
							uint tid = 0;
							if (array.Length < 3 || !uint.TryParse(array[2], out tid) || tid == 0)
							{
								SendLocalNotice(p, "[組隊] 用法: :party kick <charId>");
								break;
							}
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
						else if (sub == "gold")
						{
							uint goldAmt = 0;
							if (array.Length < 3 || !uint.TryParse(array[2], out goldAmt))
							{
								SendLocalNotice(p, "[交易] 用法: :trade gold <amt>");
								break;
							}
							Server.TradeManager.SetOfferGold(p, goldAmt, out msg);
							SendLocalNotice(p, "[交易] " + msg);
						}
						else if (sub == "item")
						{
							byte slot = 0;
							byte qty = 0;
							if (array.Length < 4 || !byte.TryParse(array[2], out slot) || slot < 1 || slot > 50 || !byte.TryParse(array[3], out qty) || qty == 0)
							{
								SendLocalNotice(p, "[交易] 用法: :trade item <slot 1..50> <qty 1..255>");
								break;
							}
							Server.TradeManager.SetOfferItem(p, slot, qty, out msg);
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
							if (fs == null || fs.Count == 0)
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
						else if (sub == "add")
						{
							if (array.Length < 3)
							{
								SendLocalNotice(p, "[好友] 用法: :friend add <name/id>");
								break;
							}
							Player tgt = ResolvePlayerArg(array[2]);
							uint fid = 0;
							if (tgt != null)
							{
								fid = tgt.CharID;
							}
							else if (!uint.TryParse(array[2], out fid) || fid == 0)
							{
								SendLocalNotice(p, "[好友] 找不到線上玩家或無效的角色 ID");
								break;
							}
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
						else if (sub == "del")
						{
							uint fid = 0;
							if (array.Length < 3 || !uint.TryParse(array[2], out fid) || fid == 0)
							{
								SendLocalNotice(p, "[好友] 用法: :friend del <id>");
								break;
							}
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
				case ":untransform":
				case ":解除變身":
					if (p.TransformNpcId != 0)
					{
						p.SetTransformNpc(0, true);
						SendLocalNotice(p, "[變身] 已恢復原本外觀！");
					}
					else
					{
						SendLocalNotice(p, "[變身] 目前未處於變身狀態。");
					}
					break;
				case ":transform":
				case ":變身":
					if (array.Length >= 2)
					{
						ushort trNpcId;
						if (ushort.TryParse(array[1], out trNpcId))
						{
							p.SetTransformNpc(trNpcId, true);
							if (trNpcId == 0)
							{
								SendLocalNotice(p, "[變身] 已恢復原本外觀！");
							}
							else
							{
								DataFiles.NpcInfo trInfo = DataFiles.NpcDatLoader.Get(trNpcId);
								string trName = (trInfo != null && !string.IsNullOrEmpty(trInfo.Name)) ? trInfo.Name : trNpcId.ToString();
								SendLocalNotice(p, string.Format("[變身] 外觀變身為：{0} ({1})（輸入 :解除變身 可還原）", trName, trNpcId));
							}
							break;
						}
					}
					SendLocalNotice(p, "[變身] 用法: :變身 <NpcID>（輸入 0 解除變身）");
					break;
				case ":resetpot":
				case ":潛能還原":
					try
					{
						if (p.Inv == null)
						{
							SendLocalNotice(p, "[潛能] 背包尚未初始化");
							break;
						}
						byte potSlot = 0;
						for (byte s = 1; s <= 50; s++)
						{
							Game.Code.InvItem cand = p.Inv[s];
							if (cand != null && cand.ItemID == 34351 && cand.Ammt > 0)
							{
								potSlot = s;
								break;
							}
						}
						if (potSlot == 0)
						{
							SendLocalNotice(p, "[潛能] 背包中需要持有 潛能還原丸(34351) 才能還原主角潛能！");
							break;
						}
						byte targetIdx = 0;
						if (array.Length >= 2)
						{
							byte parsedTarget;
							if (byte.TryParse(array[1], out parsedTarget) && parsedTarget <= 4)
							{
								targetIdx = parsedTarget;
							}
						}
						Server.MallBoxHelper.TryUsePotentialPill(p, potSlot, targetIdx);
						break;
					}
					catch
					{
						SendLocalNotice(p, "[系統] :resetpot 執行失敗");
						break;
					}
				case ":reborn":
					try
					{
						byte jid = 0;
						if (array.Length < 2 || !byte.TryParse(array[1], out jid) || jid < 1 || jid > 6)
						{
							SendLocalNotice(p, "[轉生] 用法: :reborn <jobId 1..6> (1=殺手 2=武士 3=騎士 4=智者 5=牧師 6=先知)");
							break;
						}
						RebornJob targetJob = (RebornJob)jid;
						if (p.PerformReborn(targetJob))
						{
							SendLocalNotice(p, "[轉生] 轉生成功！職業=" + targetJob.ToString() + "，獲得額外 50 點屬性點");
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
							int parsed = 0;
							if (!int.TryParse(array[1], out parsed) || parsed <= 0 || parsed > MaxImGrant)
							{
								SendLocalNotice(p, "[商城] 用法: :im <點數 1.." + MaxImGrant + "> (預設 1000)");
								break;
							}
							amount = parsed;
						}
						if (Wonderland_Private_Server.ActionCodes.AC75.AddIM(p, amount))
						{
							int bal = (p.UserAcc != null) ? p.UserAcc.IM : 0;
							SendLocalNotice(p, "[商城] 點數已更新 (+" + amount + ")，目前點數: " + bal);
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
				case ":mallroll":
					try
					{
						Server.DailyMallManager.DailyMallSnapshot snap = Server.DailyMallManager.ForceReroll(true);
						int count = (snap != null && snap.Items != null) ? snap.Items.Count : 0;
						SendLocalNotice(p, string.Format("[每日福袋] 已重抽今日限定福袋 ({0}, 第 {1} 次重抽, 共 {2} 款, 候選池 {3} 款):",
							(snap != null ? snap.DateKey : ""), (snap != null ? snap.RollIndex : 0), count, (snap != null ? snap.PoolCount : 0)));
						if (count > 0)
						{
							for (int start = 0; start < count; start += 5)
							{
								StringBuilder sb = new StringBuilder("[每日福袋] ");
								int end = Math.Min(count, start + 5);
								for (int idx = start; idx < end; idx++)
								{
									Server.DailyMallManager.DailyLuckyBagEntry item = snap.Items[idx];
									if (idx > start) sb.Append(" / ");
									sb.AppendFormat("{0}.{1}({2}IM)", item.Order, item.Name, item.Cost);
								}
								SendLocalNotice(p, sb.ToString());
							}
						}
						break;
					}
					catch
					{
						SendLocalNotice(p, "[系統] :mallroll 指令執行失敗");
						break;
					}
				case ":dailybag":
					try
					{
						Server.DailyMallManager.DailyMallSnapshot snap = Server.DailyMallManager.GetSnapshot();
						int count = (snap != null && snap.Items != null) ? snap.Items.Count : 0;
						if (count == 0)
						{
							SendLocalNotice(p, "[每日福袋] 目前尚未產生今日隨機福袋清單");
							break;
						}
						SendLocalNotice(p, string.Format("[每日福袋] {0} 今日限定隨機福袋 (第 {1} 次重抽, 共 {2} 款):",
							snap.DateKey, snap.RollIndex, count));
						for (int start = 0; start < count; start += 4)
						{
							StringBuilder sb = new StringBuilder("[每日福袋] ");
							int end = Math.Min(count, start + 4);
							for (int idx = start; idx < end; idx++)
							{
								Server.DailyMallManager.DailyLuckyBagEntry item = snap.Items[idx];
								if (idx > start) sb.Append(" / ");
								sb.AppendFormat("#{0} {1}({2}IM)", item.ItemID, item.Name, item.Cost);
							}
							SendLocalNotice(p, sb.ToString());
						}
						break;
					}
					catch
					{
						SendLocalNotice(p, "[系統] :dailybag 指令執行失敗");
						break;
					}
				case ":event":
					try
					{
						if (array.Length == 1 ||
							string.Equals(array[1], "list", StringComparison.OrdinalIgnoreCase) ||
							string.Equals(array[1], "status", StringComparison.OrdinalIgnoreCase))
						{
							SendLocalNotice(p, "[活動] " + Server.TaskManager.GetEventStatusSummary());
							break;
						}
						if (array.Length >= 3)
						{
							string evtKey = array[1].Trim().ToLowerInvariant();
							string mode = array[2].Trim().ToLowerInvariant();
							bool enable;
							if (mode == "on" || mode == "1" || mode == "true")
							{
								enable = true;
							}
							else if (mode == "off" || mode == "0" || mode == "false")
							{
								enable = false;
							}
							else
							{
								SendLocalNotice(p, "[活動] 用法: :event | :event <name> on|off");
								break;
							}
							if (Server.TaskManager.SetEventEnabled(evtKey, enable))
							{
								SendLocalNotice(p, "[活動] 已將活動 " + evtKey + " 設為 " + (enable ? "ON" : "OFF"));
							}
							else
							{
								SendLocalNotice(p, "[活動] 未知活動名稱: " + evtKey + "。可用列表: " + Server.TaskManager.GetEventStatusSummary());
							}
							break;
						}
						SendLocalNotice(p, "[活動] 用法: :event | :event <name> on|off");
						break;
					}
					catch
					{
						SendLocalNotice(p, "[系統] :event 指令格式錯誤");
						break;
					}
				default:
					BroadcastMapChat(p, text);
					break;
				}
			}
			catch (Exception ex)
			{
				log.Error(ex.Message, ex);
			}
		}

		private static void SendLocalNotice(Player p, string msg)
		{
			if (p == null || !IsPlayerConnected(p)) return;
			try
			{
				byte[] bytes = EncodeSafeBytes(msg ?? "", MaxNoticeBytes);
				p.Send(BuildChannelPacket(2, p.CharID, bytes));
			}
			catch
			{
			}
		}
	}
}
