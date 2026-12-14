using System;
using System.Collections.Concurrent;
using Game;
using Network;

namespace Server
{
	public sealed class RemoteSession
	{
		public uint CharId;
		public byte[] ConfigBytes;
		public DateTime StartedAtUtc;
		public DateTime LastTickUtc;
	}

	public static class RemoteControlManager
	{
		public const int DefaultFreeSeconds = 3600;
		public const int MaxRemoteSeconds = 86400;
		public const int ExtensionClockAddSeconds = 3600;
		public const int TimeCloakAddSeconds = 1800;

		private static readonly ConcurrentDictionary<uint, RemoteSession> _sessions = new ConcurrentDictionary<uint, RemoteSession>();

		public static bool IsRemoteActive(uint charId)
		{
			return charId > 0 && _sessions.ContainsKey(charId);
		}

		public static void ClearPlayer(uint charId)
		{
			if (charId == 0)
			{
				return;
			}
			RemoteSession removed;
			_sessions.TryRemove(charId, out removed);
		}

		public static byte[] GetSavedConfig(uint charId)
		{
			if (charId == 0)
			{
				return null;
			}
			RemoteSession session;
			if (_sessions.TryGetValue(charId, out session) && session != null && session.ConfigBytes != null)
			{
				byte[] copy = new byte[session.ConfigBytes.Length];
				Buffer.BlockCopy(session.ConfigBytes, 0, copy, 0, session.ConfigBytes.Length);
				return copy;
			}
			return null;
		}

		public static bool StartRemote(Player p, byte[] configBytes)
		{
			if (p == null || p.CharID == 0)
			{
				return false;
			}
			if (p.RemoteRemainingSec <= 0)
			{
				RemoteSession stale;
				_sessions.TryRemove(p.CharID, out stale);
				SendChatNotice(p, "[遙控器] 遙控器剩餘時間不足，請使用延時鐘補充時間！");
				p.Send(Tools.FromFormat("bb", 23, 79));
				return false;
			}

			byte[] cfg = new byte[0];
			if (configBytes != null && configBytes.Length > 0)
			{
				cfg = new byte[configBytes.Length];
				Buffer.BlockCopy(configBytes, 0, cfg, 0, configBytes.Length);
			}

			DateTime nowUtc = DateTime.UtcNow;
			RemoteSession session = new RemoteSession();
			session.CharId = p.CharID;
			session.ConfigBytes = cfg;
			session.StartedAtUtc = nowUtc;
			session.LastTickUtc = nowUtc;
			_sessions[p.CharID] = session;

			int remMins = (int)Math.Ceiling(p.RemoteRemainingSec / 60.0);
			SendChatNotice(p, string.Format("[遙控器] 自動遙控器已啟動，剩餘時間約 {0} 分鐘（{1} 秒）。", remMins, p.RemoteRemainingSec));
			return true;
		}

		public static void StopRemote(Player p, bool sendClientClose)
		{
			if (p == null)
			{
				return;
			}
			RemoteSession removed;
			bool wasActive = (p.CharID > 0) && _sessions.TryRemove(p.CharID, out removed);
			if (sendClientClose)
			{
				p.Send(Tools.FromFormat("bb", 23, 79));
			}
			if (wasActive)
			{
				if (sendClientClose)
				{
					SendChatNotice(p, "[遙控器] 遙控器剩餘時間已用盡，已自動關閉遙控器。");
				}
				else
				{
					SendChatNotice(p, "[遙控器] 已停止自動遙控器。");
				}
			}
		}

		public static bool TickRemote(Player p, int elapsedSec)
		{
			if (p == null || p.CharID == 0 || elapsedSec <= 0)
			{
				return false;
			}
			if (p.RemoteCloakRemSec > 0)
			{
				p.RemoteCloakRemSec = Math.Max(0, p.RemoteCloakRemSec - elapsedSec);
			}
			RemoteSession session;
			if (!_sessions.TryGetValue(p.CharID, out session) || session == null)
			{
				return false;
			}
			int nextSec = p.RemoteRemainingSec - elapsedSec;
			if (nextSec <= 0)
			{
				p.RemoteRemainingSec = 0;
				StopRemote(p, true);
				return false;
			}
			p.RemoteRemainingSec = nextSec;
			session.LastTickUtc = DateTime.UtcNow;
			return true;
		}

		public static int AddRemoteSeconds(Player p, int addSec)
		{
			if (p == null)
			{
				return 0;
			}
			if (addSec <= 0)
			{
				return p.RemoteRemainingSec;
			}
			long cur = (p.RemoteRemainingSec > 0) ? (long)p.RemoteRemainingSec : 0L;
			long total = cur + (long)addSec;
			if (total > MaxRemoteSeconds)
			{
				total = MaxRemoteSeconds;
			}
			p.RemoteRemainingSec = (int)total;
			return p.RemoteRemainingSec;
		}

		public static int AddCloakSeconds(Player p, int addSec)
		{
			if (p == null)
			{
				return 0;
			}
			if (addSec <= 0)
			{
				return p.RemoteCloakRemSec;
			}
			long cur = (p.RemoteCloakRemSec > 0) ? (long)p.RemoteCloakRemSec : 0L;
			long total = cur + (long)addSec;
			if (total > MaxRemoteSeconds)
			{
				total = MaxRemoteSeconds;
			}
			p.RemoteCloakRemSec = (int)total;
			return p.RemoteCloakRemSec;
		}

		public static void RecordExpGain(Player p, long exp)
		{
			if (p == null || !p.ExpStopwatchActive || exp <= 0L)
			{
				return;
			}
			p.ExpStopwatchGained += exp;
		}

		public static string GetExpStopwatchReport(Player p)
		{
			if (p == null)
			{
				return "[經驗碼錶] 無有效角色狀態。";
			}
			if (!p.ExpStopwatchActive || p.ExpStopwatchStartUtc == DateTime.MinValue)
			{
				return "[經驗碼錶] 尚未啟動經驗碼錶。";
			}
			double elapsedSec = (DateTime.UtcNow - p.ExpStopwatchStartUtc).TotalSeconds;
			if (elapsedSec < 1.0)
			{
				elapsedSec = 1.0;
			}
			long expPerHour = (long)(p.ExpStopwatchGained * 3600.0 / elapsedSec);
			int totalSec = (int)elapsedSec;
			int mins = totalSec / 60;
			int secs = totalSec % 60;
			return string.Format("[經驗碼錶] 已計時 {0} 分 {1} 秒，累計獲得 {2} 經驗（約 {3} 經驗/小時）。",
				mins, secs, p.ExpStopwatchGained, expPerHour);
		}

		private static void SendChatNotice(Player p, string msg)
		{
			if (p == null || string.IsNullOrEmpty(msg))
			{
				return;
			}
			try
			{
				SendPacket sp = new SendPacket(17652);
				sp.Pack8(2);
				sp.Pack8(2);
				sp.Pack32(0);
				byte[] bytes = global::System.Text.Encoding.GetEncoding(950).GetBytes(msg);
				if (bytes.Length > 0)
				{
					sp.PackArray(bytes);
				}
				p.Send(sp);
			}
			catch
			{
			}
		}
	}
}
