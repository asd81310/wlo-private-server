using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Game;
using Game.Code;
using Network;
using Network.ActionCodes;
using Server;

namespace Wonderland_Private_Server.ActionCodes
{
	/// <summary>
	/// AC 74 (0x4A) - Satellite Locator (34006 / 34195 / 34373, aLogin.exe FUN_007e9390 -> UI 0x0052fed4).
	/// C-&gt;S 74, 1/2, targetNameString : Locate online target player by character name.
	/// C-&gt;S 74, 3, paramByte          : Auxiliary UI parameter / mode update.
	/// C-&gt;S 74, 4                     : Confirm / close / locate action.
	/// Always emits S-&gt;C AC 23, 15 unlock on all exit paths and never mis-consumes the locator item.
	/// </summary>
	public class AC74 : AC
	{
		public override int ID
		{
			get { return 74; }
		}

		private static bool HasBytes(RecievePacket p, int needed)
		{
			return p != null && p.Buffer != null && needed >= 0 && (p.GetPtr() + needed) <= p.Count && (p.GetPtr() + needed) <= p.Buffer.Length;
		}

		private static bool IsPlayerBusy(Player r)
		{
			if (r == null) return true;
			if (r.MyBattle != null) return true;
			if (r.CharID > 0 && BattleManager.IsInBattle(r.CharID)) return true;
			if (r.CharID > 0 && TradeManager.IsInTrade(r.CharID)) return true;
			return false;
		}

		private static bool IsPlayerDisconnectedSafe(Player p)
		{
			if (p == null) return true;
			try
			{
				return p.isDisconnected();
			}
			catch
			{
				return false;
			}
		}

		private static byte FindLocatorSlot(Player r)
		{
			if (r == null || r.Inv == null) return 0;
			for (byte s = 1; s <= 50; s++)
			{
				InvItem cand = r.Inv[s];
				if (cand != null && cand.Ammt > 0 &&
					(cand.ItemID == 34006 || cand.ItemID == 34195 || cand.ItemID == 34373))
				{
					return s;
				}
			}
			return 0;
		}

		private static string SafeReadTargetName(RecievePacket p)
		{
			if (p == null || p.Buffer == null) return "";
			int ptr = p.GetPtr();
			int maxLen = Math.Min(p.Count, p.Buffer.Length);
			int rem = (ptr >= 0 && ptr <= maxLen) ? (maxLen - ptr) : 0;
			if (rem <= 0) return "";

			int strOffset = ptr;
			int strLen = rem;
			if (rem >= 2 && p.Buffer[ptr] == (byte)(rem - 1))
			{
				strOffset = ptr + 1;
				strLen = rem - 1;
			}
			string text;
			try
			{
				text = Encoding.GetEncoding(950).GetString(p.Buffer, strOffset, strLen);
			}
			catch
			{
				text = Encoding.ASCII.GetString(p.Buffer, strOffset, strLen);
			}
			p.SetPtr(maxLen);
			return (text != null) ? text.Trim('\0', ' ', '\r', '\n', '\t') : "";
		}

		private static string FormatRawHex(RecievePacket p)
		{
			if (p == null || p.Buffer == null || p.Buffer.Length == 0) return "";
			int len = Math.Min(p.Count, p.Buffer.Length);
			if (len <= 0) return "";
			return BitConverter.ToString(p.Buffer, 0, len);
		}

		private static void Log(string msg)
		{
			try
			{
				File.AppendAllText(global::System.ServerLog.LogPath("_ac74_debug.log"), msg + "\r\n");
			}
			catch
			{
			}
		}

		private static void SendUnlock15(Player r)
		{
			if (r != null)
			{
				r.Send(Tools.FromFormat("bb", 23, 15));
			}
		}

		private static void SendChatNotice(Player r, string msg)
		{
			if (r == null || string.IsNullOrEmpty(msg)) return;
			try
			{
				SendPacket sp = new SendPacket(17652);
				sp.Pack8(2);
				sp.Pack8(2);
				sp.Pack32(0);
				byte[] bytes = Encoding.GetEncoding(950).GetBytes(msg);
				if (bytes.Length > 0) sp.PackArray(bytes);
				r.Send(sp);
			}
			catch
			{
			}
		}

		public override void ProcessPkt(Player r, RecievePacket p)
		{
			if (r == null)
			{
				return;
			}
			if (!HasBytes(p, 1))
			{
				SendUnlock15(r);
				return;
			}
			try
			{
				byte sub = p.Unpack8();
				Log(string.Format("[{0}] AC74 char={1} sub={2} raw={3}",
					DateTime.Now.ToString("HH:mm:ss"), r.CharID, sub, FormatRawHex(p)));

				if (IsPlayerBusy(r))
				{
					SendChatNotice(r, "[衛星定位] 戰鬥或交易中無法使用衛星定位器。");
					SendUnlock15(r);
					return;
				}

				switch (sub)
				{
					case 1:
					case 2:
						RecvLocateTarget(r, p, sub);
						break;
					case 3:
						RecvParamAction(r, p);
						break;
					case 4:
						RecvConfirmOrClose(r, p);
						break;
					default:
						PacketTrace.Unhandled(r, p, "AC74 unhandled sub=" + sub);
						SendUnlock15(r);
						break;
				}
			}
			catch (Exception ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "ProcessPkt", "AC74.cs", 0));
				SendUnlock15(r);
			}
		}

		private static void RecvLocateTarget(Player r, RecievePacket p, byte sub)
		{
			string targetName = SafeReadTargetName(p);
			byte locatorSlot = FindLocatorSlot(r);
			if (locatorSlot == 0)
			{
				SendChatNotice(r, "[衛星定位] 背包中找不到衛星定位器／定位儀！");
				SendUnlock15(r);
				return;
			}

			Player targetPlayer = null;
			int otherOnlineCount = 0;
			if (global::System.cGlobal.gCharacterDataBase != null)
			{
				List<Player> online = null;
				try
				{
					online = global::System.cGlobal.gCharacterDataBase.GetAllOnlinePlayers();
				}
				catch (Exception ex)
				{
					DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Warning, "RecvLocateTarget.GetAllOnlinePlayers", "AC74.cs", 0));
				}
				if (online != null)
				{
					for (int i = 0; i < online.Count; i++)
					{
						Player cand = online[i];
						if (cand == null || cand.CharID == r.CharID || IsPlayerDisconnectedSafe(cand))
						{
							continue;
						}
						otherOnlineCount++;
						if (!string.IsNullOrEmpty(targetName) && !string.IsNullOrEmpty(cand.CharName) &&
							string.Equals(cand.CharName.Trim(), targetName, StringComparison.OrdinalIgnoreCase))
						{
							targetPlayer = cand;
							break;
						}
					}
				}
			}

			if (targetPlayer != null)
			{
				uint mapId = (targetPlayer.CurMap != null) ? targetPlayer.CurMap.MapID : 0u;
				if (mapId > 0u)
				{
					SendChatNotice(r, string.Format("[衛星定位] 目標「{0}」位於地圖 {1}（座標 {2}, {3}）。",
						targetPlayer.CharName, mapId, targetPlayer.CurX, targetPlayer.CurY));
				}
				else
				{
					SendChatNotice(r, string.Format("[衛星定位] 目標「{0}」目前線上，但無法取得所在座標（座標 {1}, {2}）。",
						targetPlayer.CharName, targetPlayer.CurX, targetPlayer.CurY));
				}
			}
			else if (otherOnlineCount == 0)
			{
				SendChatNotice(r, "[衛星定位] 目前無其他線上目標，無法定位（未消耗道具）。");
			}
			else
			{
				SendChatNotice(r, string.Format("[衛星定位] 找不到線上玩家「{0}」（未消耗道具）。",
					string.IsNullOrEmpty(targetName) ? "(未指定)" : targetName));
			}

			SendUnlock15(r);
		}

		private static void RecvParamAction(Player r, RecievePacket p)
		{
			byte paramByte = HasBytes(p, 1) ? p.Unpack8() : (byte)0;
			Log(string.Format("[{0}] AC74 sub=3 char={1} param={2}",
				DateTime.Now.ToString("HH:mm:ss"), r.CharID, paramByte));
			SendUnlock15(r);
		}

		private static void RecvConfirmOrClose(Player r, RecievePacket p)
		{
			byte locatorSlot = FindLocatorSlot(r);
			if (locatorSlot == 0)
			{
				SendChatNotice(r, "[衛星定位] 背包中找不到衛星定位器／定位儀！");
			}
			SendUnlock15(r);
		}
	}
}
