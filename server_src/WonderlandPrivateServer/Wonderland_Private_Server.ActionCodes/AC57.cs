using System;
using System.Collections.Concurrent;
using System.IO;
using System.Text;
using Game;
using Network;
using Network.ActionCodes;
using Server;

namespace Wonderland_Private_Server.ActionCodes
{
	public class AC57 : AC
	{
		private static readonly ConcurrentDictionary<uint, byte> _activeMiniGames = new ConcurrentDictionary<uint, byte>();

		internal static bool HasActiveMiniGame(uint charId, out byte machineType)
		{
			machineType = 0;
			if (charId == 0)
			{
				return false;
			}
			return _activeMiniGames.TryGetValue(charId, out machineType) && machineType > 0;
		}

		internal static void TrackMiniGameOpen(uint charId, byte machineType)
		{
			if (charId == 0 || machineType == 0)
			{
				return;
			}
			_activeMiniGames[charId] = machineType;
		}

		internal static void ClearActiveMiniGame(uint charId)
		{
			if (charId == 0)
			{
				return;
			}
			byte removed;
			_activeMiniGames.TryRemove(charId, out removed);
			AC71.ClearFlipCardSession(charId);
		}

		internal static void LogPlayground(string line)
		{
			if (string.IsNullOrEmpty(line))
			{
				return;
			}
			try
			{
				File.AppendAllText(System.ServerLog.LogPath("_playground_debug.log"),
					string.Format("[{0}] {1}\r\n", DateTime.Now.ToString("HH:mm:ss"), line));
			}
			catch
			{
			}
		}

		private static bool HasRemaining(RecievePacket p, int bytes)
		{
			if (p == null || p.Buffer == null || bytes < 0)
			{
				return false;
			}
			int bound = Math.Min(p.Buffer.Length, p.Count);
			int ptr = p.GetPtr();
			return ptr >= 0 && ptr <= bound && (bound - ptr) >= bytes;
		}

		private static string FormatHex(RecievePacket p)
		{
			if (p == null || p.Buffer == null || p.Buffer.Length == 0)
			{
				return string.Empty;
			}
			int start = (p.Buffer.Length > 4) ? 4 : 0;
			int end = (p.Count > start && p.Count <= p.Buffer.Length) ? p.Count : p.Buffer.Length;
			StringBuilder sb = new StringBuilder((end - start) * 3);
			for (int i = start; i < end; i++)
			{
				if (i > start)
				{
					sb.Append(' ');
				}
				sb.Append(p.Buffer[i].ToString("X2"));
			}
			return sb.ToString();
		}

		public override int ID
		{
			get
			{
				return 57;
			}
		}

		public override void ProcessPkt(Player r, RecievePacket p)
		{
			if (r == null || !HasRemaining(p, 1))
			{
				return;
			}
			try
			{
				byte sub = p.Unpack8();
				string hex = FormatHex(p);
				byte activeType = 0;
				HasActiveMiniGame(r.CharID, out activeType);

				if (sub == 0 || sub == 1 || sub == 2)
				{
					byte closeFlag = 0;
					bool hasFlag = false;
					if (sub == 1 && HasRemaining(p, 1))
					{
						closeFlag = p.Unpack8();
						hasFlag = true;
					}
					bool isQuestMiniGame = (activeType >= 1 && activeType <= 22) && QuestEventEngine.IsWaitingMiniGame(r.CharID);
					LogPlayground(string.Format("AC57 close char={0} sub={1} active={2} flag={3} quest={4} hex={5}",
						r.CharID, sub, activeType, hasFlag ? closeFlag.ToString() : "-", isQuestMiniGame ? "1" : "0", hex));
					ClearActiveMiniGame(r.CharID);
					r.Send(Tools.FromFormat("bb", 57, 2));
					if (isQuestMiniGame)
					{
						byte result = (sub == 1 && hasFlag) ? closeFlag : (byte)0;
						QuestEventEngine.OnMiniGameResult(r, result);
						return;
					}
					r.Send(Tools.FromFormat("bb", 20, 8));
					return;
				}

				if (sub == 9)
				{
					LogPlayground(string.Format("AC57 flipcard char={0} active={1} hex={2}",
						r.CharID, activeType, hex));
					if (!HasRemaining(p, 1))
					{
						r.Send(Tools.FromFormat("bb", 20, 8));
						return;
					}
					byte action = p.Unpack8();
					byte cardIdx = 0;
					bool hasCardIdx = false;
					if (HasRemaining(p, 1))
					{
						cardIdx = p.Unpack8();
						hasCardIdx = true;
					}
					AC71.HandleFlipCardAction(r, action, cardIdx, hasCardIdx);
					return;
				}

				if (sub >= 3 && sub <= 12)
				{
					LogPlayground(string.Format("AC57 minigame-op char={0} sub={1} active={2} hex={3}",
						r.CharID, sub, activeType, hex));
					PacketTrace.Unhandled(r, p, "AC57 minigame sub=" + sub);
					r.Send(Tools.FromFormat("bb", 20, 8));
					return;
				}

				LogPlayground(string.Format("AC57 unknown char={0} sub={1} active={2} hex={3}",
					r.CharID, sub, activeType, hex));
				PacketTrace.Unhandled(r, p, "AC57 unhandled sub");
				r.Send(Tools.FromFormat("bb", 20, 8));
			}
			catch (Exception ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "ProcessPkt", "AC57.cs", 0));
				r.Send(Tools.FromFormat("bb", 20, 8));
			}
		}
	}
}
