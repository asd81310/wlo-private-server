using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Game;
using Network;
using Network.ActionCodes;

namespace Wonderland_Private_Server.ActionCodes
{
	/// <summary>
	/// AC 40 (0x28) - F1~F8 hotbar bindings persistence and login restore.
	/// Client SEND @ 0x006c6f52: 40, 1, kind(1), id(2 LE), page(1), slot(1)
	///   kind=1 item, kind=2 skill; kind=0 or id=0 clears (page, slot).
	/// Client RECV @ 0x006e0494 -> RE_00673f5c: 40, 1, [kind(1), id(2 LE), page(1), slot(1)] * N.
	/// Must be sent on login AFTER skills (5,3), pets, inventory (23,5), and equipment (23,11).
	/// </summary>
	public class AC40 : AC
	{
		public const string StateKeyHotkeys = "hotkeys";
		public const byte MinPage = 1;
		public const byte MaxPage = 10;
		public const byte MinSlot = 1;
		public const byte MaxSlot = 8;
		public const int MaxEntries = 80;

		public sealed class HotkeyEntry
		{
			public byte Kind;
			public ushort Id;
			public byte Page;
			public byte Slot;
		}

		private static readonly object _cacheLock = new object();
		private static readonly Dictionary<uint, Dictionary<ushort, HotkeyEntry>> _hotkeysByChar = new Dictionary<uint, Dictionary<ushort, HotkeyEntry>>();

		public override int ID
		{
			get { return 40; }
		}

		private static ushort MakeKey(byte page, byte slot)
		{
			return (ushort)(((int)page << 8) | (int)slot);
		}

		private static bool HasRemaining(RecievePacket p, int bytes)
		{
			if (p == null || p.Buffer == null || bytes < 0)
			{
				return false;
			}
			int len = p.Buffer.Length;
			int ptr = p.GetPtr();
			return ptr >= 0 && ptr <= len && ptr <= p.Count && (len - ptr) >= bytes;
		}

		private static Dictionary<ushort, HotkeyEntry> ParseSerializedHotkeys(string raw)
		{
			Dictionary<ushort, HotkeyEntry> map = new Dictionary<ushort, HotkeyEntry>();
			if (string.IsNullOrEmpty(raw))
			{
				return map;
			}
			string[] tokens = raw.Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
			for (int i = 0; i < tokens.Length; i++)
			{
				string[] parts = tokens[i].Split(':');
				if (parts.Length != 4)
				{
					continue;
				}
				byte kind;
				ushort id;
				byte page;
				byte slot;
				if (!byte.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out kind)) continue;
				if (!ushort.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out id)) continue;
				if (!byte.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out page)) continue;
				if (!byte.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out slot)) continue;

				if ((kind != 1 && kind != 2) || id == 0) continue;
				if (page < MinPage || page > MaxPage || slot < MinSlot || slot > MaxSlot) continue;

				ushort key = MakeKey(page, slot);
				if (!map.ContainsKey(key) && map.Count >= MaxEntries)
				{
					continue;
				}
				HotkeyEntry entry = new HotkeyEntry();
				entry.Kind = kind;
				entry.Id = id;
				entry.Page = page;
				entry.Slot = slot;
				map[key] = entry;
			}
			return map;
		}

		private static List<HotkeyEntry> GetSortedEntries(Dictionary<ushort, HotkeyEntry> map)
		{
			List<ushort> keys = new List<ushort>(map.Keys);
			keys.Sort();
			List<HotkeyEntry> list = new List<HotkeyEntry>(keys.Count);
			for (int i = 0; i < keys.Count && list.Count < MaxEntries; i++)
			{
				HotkeyEntry entry;
				if (map.TryGetValue(keys[i], out entry) && entry != null && (entry.Kind == 1 || entry.Kind == 2) && entry.Id > 0)
				{
					list.Add(entry);
				}
			}
			return list;
		}

		private static string SerializeHotkeys(List<HotkeyEntry> sorted)
		{
			if (sorted == null || sorted.Count == 0)
			{
				return string.Empty;
			}
			StringBuilder sb = new StringBuilder(sorted.Count * 12);
			for (int i = 0; i < sorted.Count; i++)
			{
				HotkeyEntry e = sorted[i];
				if (i > 0)
				{
					sb.Append(';');
				}
				sb.Append(e.Kind.ToString(CultureInfo.InvariantCulture));
				sb.Append(':');
				sb.Append(e.Id.ToString(CultureInfo.InvariantCulture));
				sb.Append(':');
				sb.Append(e.Page.ToString(CultureInfo.InvariantCulture));
				sb.Append(':');
				sb.Append(e.Slot.ToString(CultureInfo.InvariantCulture));
			}
			return sb.ToString();
		}

		private static void PersistHotkeys(uint charId, string serialized)
		{
			if (charId == 0) return;
			try
			{
				if (global::System.cGlobal.gCharacterDataBase == null) return;
				if (string.IsNullOrEmpty(serialized))
				{
					global::System.cGlobal.gCharacterDataBase.DeleteCharState(charId, StateKeyHotkeys);
				}
				else
				{
					global::System.cGlobal.gCharacterDataBase.SaveCharState(charId, StateKeyHotkeys, serialized);
				}
			}
			catch
			{
			}
		}

		public static void RestoreCharStates(uint charId, Dictionary<string, string> states)
		{
			if (charId == 0) return;
			string raw = null;
			if (states != null)
			{
				states.TryGetValue(StateKeyHotkeys, out raw);
			}
			Dictionary<ushort, HotkeyEntry> parsed = ParseSerializedHotkeys(raw);
			lock (_cacheLock)
			{
				_hotkeysByChar[charId] = parsed;
			}
		}

		public static void ReloadPlayerStateFromDb(uint charId)
		{
			if (charId == 0) return;
			Dictionary<string, string> states = null;
			try
			{
				if (global::System.cGlobal.gCharacterDataBase != null)
				{
					states = global::System.cGlobal.gCharacterDataBase.LoadCharStates(charId);
				}
			}
			catch
			{
				states = null;
			}
			RestoreCharStates(charId, states);
		}

		public static void CleanupPlayer(uint charId)
		{
			if (charId == 0) return;
			lock (_cacheLock)
			{
				_hotkeysByChar.Remove(charId);
			}
		}

		public static bool HasCachedHotkeys(uint charId)
		{
			if (charId == 0) return false;
			lock (_cacheLock)
			{
				return _hotkeysByChar.ContainsKey(charId);
			}
		}

		private static void EnsureLoaded(uint charId)
		{
			if (charId == 0) return;
			bool exists;
			lock (_cacheLock)
			{
				exists = _hotkeysByChar.ContainsKey(charId);
			}
			if (!exists)
			{
				ReloadPlayerStateFromDb(charId);
			}
		}

		public static SendPacket BuildHotkeysPacket(uint charId)
		{
			if (charId == 0)
			{
				return null;
			}
			EnsureLoaded(charId);
			List<HotkeyEntry> sorted;
			lock (_cacheLock)
			{
				Dictionary<ushort, HotkeyEntry> map;
				if (!_hotkeysByChar.TryGetValue(charId, out map) || map == null || map.Count == 0)
				{
					return null;
				}
				sorted = GetSortedEntries(map);
			}
			if (sorted.Count == 0)
			{
				return null;
			}
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(40);
			pkt.Pack8(1);
			for (int i = 0; i < sorted.Count; i++)
			{
				HotkeyEntry e = sorted[i];
				pkt.Pack8(e.Kind);
				pkt.Pack16(e.Id);
				pkt.Pack8(e.Page);
				pkt.Pack8(e.Slot);
			}
			return pkt;
		}

		public static void SendHotkeysOnLogin(Player r)
		{
			if (r == null || r.CharID == 0)
			{
				return;
			}
			SendPacket pkt = BuildHotkeysPacket(r.CharID);
			if (pkt != null)
			{
				r.Send(pkt);
			}
		}

		public override void ProcessPkt(Player r, RecievePacket p)
		{
			if (r == null || r.CharID == 0 || !HasRemaining(p, 1))
			{
				return;
			}
			try
			{
				byte sub = p.Unpack8();
				if (sub != 1)
				{
					PacketTrace.Unhandled(r, p, "AC40 unhandled sub=" + sub);
					return;
				}
				if (!HasRemaining(p, 5))
				{
					return;
				}
				byte kind = p.Unpack8();
				ushort id = p.Unpack16();
				byte page = p.Unpack8();
				byte slot = p.Unpack8();

				if (kind > 2 || page < MinPage || page > MaxPage || slot < MinSlot || slot > MaxSlot)
				{
					return;
				}

				uint charId = r.CharID;
				EnsureLoaded(charId);

				string serialized;
				lock (_cacheLock)
				{
					Dictionary<ushort, HotkeyEntry> map;
					if (!_hotkeysByChar.TryGetValue(charId, out map) || map == null)
					{
						map = new Dictionary<ushort, HotkeyEntry>();
						_hotkeysByChar[charId] = map;
					}
					ushort key = MakeKey(page, slot);
					if (kind == 0 || id == 0)
					{
						map.Remove(key);
					}
					else
					{
						if (!map.ContainsKey(key) && map.Count >= MaxEntries)
						{
							return;
						}
						HotkeyEntry entry = new HotkeyEntry();
						entry.Kind = kind;
						entry.Id = id;
						entry.Page = page;
						entry.Slot = slot;
						map[key] = entry;
					}
					List<HotkeyEntry> sorted = GetSortedEntries(map);
					serialized = SerializeHotkeys(sorted);
				}

				PersistHotkeys(charId, serialized);
			}
			catch (Exception ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "ProcessPkt", "AC40.cs", 0));
			}
		}
	}
}
