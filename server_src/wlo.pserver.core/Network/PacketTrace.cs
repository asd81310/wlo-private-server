using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Game;

namespace Network
{
	/// <summary>
	/// Protocol-discovery helper (see docs/05_dev-and-test-playbook.md "Protocol-First SOP").
	/// 1. [FIRST-SEEN]  logs the first packet of every (AC, sub) pair per server run to logs\_packet_firstseen.log
	///                  (handler=NO-HANDLER when no AC class exists) -> click an unimplemented UI button and read the raw bytes.
	/// 2. [UNHANDLED]   PacketTrace.Unhandled(...) is called by AC base class / switch defaults -> logs\_unhandled.log.
	/// 3. Hex trace     C-&gt;S and S-&gt;C hex for selected players -> logs\_packet_trace.log,
	///                  enabled by creating "trace.cfg" next to the server exe (hot reloaded every 2s, no restart needed):
	///                      *                 trace every player
	///                      Alex1 / 1010005   trace by character name or CharID (one per line)
	///                      ac=62,23          only these AC numbers
	///                      exclude=6,20      skip these AC numbers (default exclude: 6 = movement)
	///                  Delete the file (or empty it) to turn tracing off.
	/// All hex dumps start at the AC byte (header 2B + length 2B stripped): "AC sub payload...".
	/// </summary>
	public static class PacketTrace
	{
		private static readonly object _lock = new object();
		private static readonly HashSet<int> _seen = new HashSet<int>();
		private static readonly string _cfgPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "trace.cfg");
		private static DateTime _nextCheck = DateTime.MinValue;
		private static DateTime _cfgStamp = DateTime.MinValue;
		private static bool _all;
		private static HashSet<string> _who = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		private static HashSet<int> _acInclude = new HashSet<int>();
		private static HashSet<int> _acExclude = new HashSet<int>();
		private static bool _traceOn;

		/// <summary>True when trace.cfg currently enables tracing for at least one player.</summary>
		public static bool TraceEnabled
		{
			get
			{
				Refresh();
				return _traceOn;
			}
		}

		/// <summary>Forget which (AC,sub) pairs were already reported by FIRST-SEEN (used by tests).</summary>
		public static void ResetFirstSeen()
		{
			lock (_lock)
			{
				_seen.Clear();
			}
		}

		/// <summary>Called for every C-&gt;S packet right after the AC class lookup.</summary>
		public static void OnRecv(Player p, byte[] buf, string handlerName)
		{
			try
			{
				if (buf == null || buf.Length < 5) return;
				int ac = buf[4];
				int sub = buf.Length > 5 ? buf[5] : -1;
				int key = (ac << 9) | (sub & 0x1FF);
				bool first;
				lock (_lock)
				{
					first = _seen.Add(key);
				}
				if (first && ac != 6)
				{
					Write("_packet_firstseen.log", string.Format("[{0}] [FIRST-SEEN] AC={1} sub={2} len={3} handler={4} char={5} | {6}",
						DateTime.Now.ToString("HH:mm:ss"), ac, sub, buf.Length - 4, handlerName ?? "NO-HANDLER", Who(p), Hex(buf)));
				}
				if (handlerName == null && ac != 6)
				{
					Write("_unhandled.log", string.Format("[{0}] [UNHANDLED] AC={1} sub={2} len={3} reason=no AC class char={4} | {5}",
						DateTime.Now.ToString("HH:mm:ss"), ac, sub, buf.Length - 4, Who(p), Hex(buf)));
				}
				Trace(p, "C>S", ac, buf);
			}
			catch
			{
			}
		}

		/// <summary>Called for every S-&gt;C packet just before it is written to the socket.</summary>
		public static void OnSend(Player p, byte[] buf)
		{
			try
			{
				if (buf == null || buf.Length < 5) return;
				Refresh();
				if (!_traceOn) return;
				Trace(p, "S>C", buf[4], buf);
			}
			catch
			{
			}
		}

		/// <summary>A handler received an AC/sub it has no implementation for.</summary>
		public static void Unhandled(Player p, RecievePacket pkt, string where)
		{
			try
			{
				if (pkt == null) return;
				byte[] buf = pkt.Buffer;
				if (buf == null || buf.Length < 5) return;
				Write("_unhandled.log", string.Format("[{0}] [UNHANDLED] AC={1} sub={2} len={3} reason={4} char={5} | {6}",
					DateTime.Now.ToString("HH:mm:ss"), buf[4], buf.Length > 5 ? (int)buf[5] : -1, buf.Length - 4, where, Who(p), Hex(buf)));
			}
			catch
			{
			}
		}

		private static void Trace(Player p, string dir, int ac, byte[] buf)
		{
			Refresh();
			if (!_traceOn) return;
			if (!_all && !Matches(p)) return;
			if (_acInclude.Count > 0)
			{
				if (!_acInclude.Contains(ac)) return;
			}
			else if (_acExclude.Contains(ac))
			{
				return;
			}
			Write("_packet_trace.log", string.Format("[{0}] {1} {2} AC={3} sub={4} len={5} | {6}",
				DateTime.Now.ToString("HH:mm:ss.fff"), dir, Who(p), ac, buf.Length > 5 ? (int)buf[5] : -1, buf.Length - 4, Hex(buf)));
		}

		private static bool Matches(Player p)
		{
			if (p == null) return false;
			string name = p.CharName;
			if (!string.IsNullOrEmpty(name) && _who.Contains(name)) return true;
			return p.CharID != 0 && _who.Contains(p.CharID.ToString());
		}

		private static string Who(Player p)
		{
			if (p == null) return "?";
			return string.Format("{0}({1})", p.CharName ?? "-", p.CharID);
		}

		private static string Hex(byte[] buf)
		{
			StringBuilder sb = new StringBuilder((buf.Length - 4) * 3);
			for (int i = 4; i < buf.Length; i++)
			{
				if (i > 4) sb.Append(' ');
				sb.Append(buf[i].ToString("x2"));
			}
			return sb.ToString();
		}

		private static void Write(string file, string line)
		{
			lock (_lock)
			{
				try
				{
					File.AppendAllText(ServerLog.LogPath(file), line + "\r\n");
				}
				catch
				{
				}
			}
		}

		private static void Refresh()
		{
			DateTime now = DateTime.UtcNow;
			if (now < _nextCheck) return;
			_nextCheck = now.AddSeconds(2);
			try
			{
				if (!File.Exists(_cfgPath))
				{
					if (_traceOn || _cfgStamp != DateTime.MinValue) ApplyConfig(null);
					_cfgStamp = DateTime.MinValue;
					return;
				}
				DateTime stamp = File.GetLastWriteTimeUtc(_cfgPath);
				if (stamp == _cfgStamp) return;
				_cfgStamp = stamp;
				ApplyConfig(File.ReadAllLines(_cfgPath));
			}
			catch
			{
			}
		}

		/// <summary>Parses trace.cfg lines (public for tests).</summary>
		public static void ApplyConfig(string[] lines)
		{
			bool all = false;
			HashSet<string> who = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			HashSet<int> inc = new HashSet<int>();
			HashSet<int> exc = new HashSet<int>();
			bool excSet = false;
			if (lines != null)
			{
				for (int i = 0; i < lines.Length; i++)
				{
					string s = (lines[i] ?? "").Trim();
					if (s.Length == 0 || s.StartsWith("#")) continue;
					if (s == "*") { all = true; continue; }
					if (s.StartsWith("ac=", StringComparison.OrdinalIgnoreCase)) { ParseInts(s.Substring(3), inc); continue; }
					if (s.StartsWith("exclude=", StringComparison.OrdinalIgnoreCase)) { ParseInts(s.Substring(8), exc); excSet = true; continue; }
					who.Add(s);
				}
			}
			if (!excSet) exc.Add(6);
			_all = all;
			_who = who;
			_acInclude = inc;
			_acExclude = exc;
			_traceOn = all || who.Count > 0;
			_nextCheck = DateTime.UtcNow.AddSeconds(2);
		}

		private static void ParseInts(string csv, HashSet<int> into)
		{
			string[] parts = csv.Split(new char[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries);
			for (int i = 0; i < parts.Length; i++)
			{
				int v;
				if (int.TryParse(parts[i], out v)) into.Add(v);
			}
		}
	}
}
