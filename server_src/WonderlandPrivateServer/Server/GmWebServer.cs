using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using DataBase;
using DataFiles;
using Game;
using Game.Code;
using Game.Maps;
using Network;
using RCLibrary.Core;
using Wonderland_Private_Server.ActionCodes;

namespace Server
{
	public sealed class GmApiResponse
	{
		public int StatusCode;
		public string ContentType;
		public string Body;

		public static GmApiResponse Json(int statusCode, string json)
		{
			return new GmApiResponse
			{
				StatusCode = statusCode,
				ContentType = "application/json; charset=utf-8",
				Body = json ?? "{}"
			};
		}

		public static GmApiResponse Html(int statusCode, string html)
		{
			return new GmApiResponse
			{
				StatusCode = statusCode,
				ContentType = "text/html; charset=utf-8",
				Body = html ?? ""
			};
		}

		public static GmApiResponse Ok(string json)
		{
			return Json(200, json);
		}

		public static GmApiResponse Error(int statusCode, string message)
		{
			StringBuilder sb = new StringBuilder();
			sb.Append("{\"ok\":false,\"error\":");
			GmWebServer.AppendJsonString(sb, message ?? "Unknown error");
			sb.Append("}");
			return Json(statusCode, sb.ToString());
		}
	}

	public static class GmWebServer
	{
		private const int MaxRequestBytes = 2 * 1024 * 1024;
		private const int SocketTimeoutMs = 5000;

		private static readonly object _lifecycleLock = new object();
		private static TcpListener _listener;
		private static Thread _acceptThread;
		private static volatile bool _running;
		private static int _port = 8088;

		public static bool IsRunning
		{
			get { return _running; }
		}

		public static int Port
		{
			get { return _port; }
		}

		public static void Start(int port = 8088)
		{
			if (port <= 0 || port > 65535)
			{
				port = 8088;
			}
			lock (_lifecycleLock)
			{
				if (_running)
				{
					return;
				}
				_port = port;
				_listener = new TcpListener(IPAddress.Loopback, _port);
				_listener.Start();
				_running = true;
				_acceptThread = new Thread(AcceptLoop);
				_acceptThread.Name = "GM Web Server Loop";
				_acceptThread.IsBackground = true;
				_acceptThread.Start();
			}
		}

		public static void Stop()
		{
			TcpListener listenerToStop = null;
			Thread threadToJoin = null;
			lock (_lifecycleLock)
			{
				if (!_running && _listener == null)
				{
					return;
				}
				_running = false;
				listenerToStop = _listener;
				_listener = null;
				threadToJoin = _acceptThread;
				_acceptThread = null;
			}
			if (listenerToStop != null)
			{
				try { listenerToStop.Stop(); } catch { }
			}
			if (threadToJoin != null && threadToJoin.IsAlive && threadToJoin != Thread.CurrentThread)
			{
				try { threadToJoin.Join(1500); } catch { }
			}
		}

		private static void AcceptLoop()
		{
			while (_running)
			{
				TcpListener active = _listener;
				if (active == null)
				{
					break;
				}
				try
				{
					TcpClient client = active.AcceptTcpClient();
					if (!_running)
					{
						try { client.Close(); } catch { }
						break;
					}
					ThreadPool.QueueUserWorkItem(HandleClientWork, client);
				}
				catch (SocketException)
				{
					if (!_running) break;
					Thread.Sleep(25);
				}
				catch (ObjectDisposedException)
				{
					break;
				}
				catch
				{
					if (!_running) break;
					Thread.Sleep(50);
				}
			}
		}

		private static void HandleClientWork(object state)
		{
			TcpClient client = state as TcpClient;
			if (client == null) return;
			try
			{
				client.ReceiveTimeout = SocketTimeoutMs;
				client.SendTimeout = SocketTimeoutMs;
				using (NetworkStream stream = client.GetStream())
				{
					string method;
					string pathAndQuery;
					string body;
					if (!TryReadHttpRequest(stream, out method, out pathAndQuery, out body))
					{
						return;
					}
					GmApiResponse resp;
					if (string.Equals(method, "OPTIONS", StringComparison.OrdinalIgnoreCase))
					{
						resp = new GmApiResponse
						{
							StatusCode = 204,
							ContentType = "text/plain; charset=utf-8",
							Body = ""
						};
					}
					else
					{
						resp = HandleApiRequest(method, pathAndQuery, body);
					}
					WriteHttpResponse(stream, resp);
				}
			}
			catch
			{
			}
			finally
			{
				try { client.Close(); } catch { }
			}
		}

		private static bool TryReadHttpRequest(NetworkStream stream, out string method, out string pathAndQuery, out string body)
		{
			method = "GET";
			pathAndQuery = "/";
			body = "";

			MemoryStream ms = new MemoryStream();
			byte[] buf = new byte[4096];
			int headerEnd = -1;
			while (ms.Length < MaxRequestBytes)
			{
				int read = stream.Read(buf, 0, buf.Length);
				if (read <= 0)
				{
					break;
				}
				ms.Write(buf, 0, read);
				headerEnd = FindHeaderEnd(ms.GetBuffer(), (int)ms.Length);
				if (headerEnd >= 0)
				{
					break;
				}
			}
			if (headerEnd < 0)
			{
				return false;
			}

			byte[] all = ms.GetBuffer();
			int totalLen = (int)ms.Length;
			string headerText = Encoding.ASCII.GetString(all, 0, headerEnd);
			string[] lines = headerText.Split(new string[] { "\r\n" }, StringSplitOptions.None);
			if (lines.Length == 0)
			{
				return false;
			}
			string[] reqParts = lines[0].Split(' ');
			if (reqParts.Length < 2)
			{
				return false;
			}
			method = reqParts[0].Trim().ToUpperInvariant();
			pathAndQuery = reqParts[1].Trim();

			int contentLength = 0;
			for (int i = 1; i < lines.Length; i++)
			{
				int colon = lines[i].IndexOf(':');
				if (colon <= 0) continue;
				string k = lines[i].Substring(0, colon).Trim();
				if (string.Equals(k, "Content-Length", StringComparison.OrdinalIgnoreCase))
				{
					int parsedLen;
					if (int.TryParse(lines[i].Substring(colon + 1).Trim(), out parsedLen) && parsedLen > 0)
					{
						contentLength = Math.Min(parsedLen, MaxRequestBytes);
					}
				}
			}

			int bodyStart = headerEnd + 4;
			int alreadyHave = totalLen - bodyStart;
			if (contentLength > 0)
			{
				while (alreadyHave < contentLength && ms.Length < MaxRequestBytes)
				{
					int need = Math.Min(buf.Length, contentLength - alreadyHave);
					int read = stream.Read(buf, 0, need);
					if (read <= 0) break;
					ms.Write(buf, 0, read);
					alreadyHave += read;
				}
				byte[] finalBuf = ms.GetBuffer();
				int bodyBytes = Math.Min(contentLength, (int)ms.Length - bodyStart);
				if (bodyBytes > 0)
				{
					body = Encoding.UTF8.GetString(finalBuf, bodyStart, bodyBytes);
				}
			}
			return true;
		}

		private static int FindHeaderEnd(byte[] buffer, int length)
		{
			for (int i = 0; i <= length - 4; i++)
			{
				if (buffer[i] == 13 && buffer[i + 1] == 10 && buffer[i + 2] == 13 && buffer[i + 3] == 10)
				{
					return i;
				}
			}
			return -1;
		}

		private static void WriteHttpResponse(NetworkStream stream, GmApiResponse resp)
		{
			if (resp == null)
			{
				resp = GmApiResponse.Error(500, "Empty response");
			}
			string reason = GetReasonPhrase(resp.StatusCode);
			byte[] bodyBytes = Encoding.UTF8.GetBytes(resp.Body ?? "");
			string headers = string.Format(
				"HTTP/1.1 {0} {1}\r\nContent-Type: {2}\r\nContent-Length: {3}\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n",
				resp.StatusCode,
				reason,
				string.IsNullOrEmpty(resp.ContentType) ? "application/json; charset=utf-8" : resp.ContentType,
				bodyBytes.Length);
			byte[] headBytes = Encoding.ASCII.GetBytes(headers);
			stream.Write(headBytes, 0, headBytes.Length);
			if (bodyBytes.Length > 0)
			{
				stream.Write(bodyBytes, 0, bodyBytes.Length);
			}
			stream.Flush();
		}

		private static string GetReasonPhrase(int code)
		{
			switch (code)
			{
				case 200: return "OK";
				case 204: return "No Content";
				case 400: return "Bad Request";
				case 404: return "Not Found";
				case 405: return "Method Not Allowed";
				case 500: return "Internal Server Error";
				default: return "OK";
			}
		}

		public static GmApiResponse HandleApiRequest(string method, string pathAndQuery, string bodyJson)
		{
			try
			{
				string m = string.IsNullOrEmpty(method) ? "GET" : method.Trim().ToUpperInvariant();
				string raw = string.IsNullOrEmpty(pathAndQuery) ? "/" : pathAndQuery.Trim();
				string path = raw;
				string queryStr = "";
				int qIdx = raw.IndexOf('?');
				if (qIdx >= 0)
				{
					path = raw.Substring(0, qIdx);
					queryStr = raw.Substring(qIdx + 1);
				}
				Dictionary<string, string> query = ParseQueryString(queryStr);

				if (m == "GET" && (path == "/" || path == "/index.html"))
				{
					return ServeGmPanelHtml();
				}

				if (m == "GET" && path == "/api/characters")
				{
					return HandleGetCharacters();
				}
				if (m == "GET" && path == "/api/character")
				{
					return HandleGetCharacter(query);
				}
				if (m == "POST" && path == "/api/char/points")
				{
					return HandleCharPoints(bodyJson);
				}
				if (m == "POST" && path == "/api/char/stats")
				{
					return HandleCharStats(bodyJson);
				}
				if (m == "POST" && path == "/api/char/quick")
				{
					return HandleCharQuick(bodyJson);
				}
				if (m == "GET" && path == "/api/search/items")
				{
					return HandleSearchItems(query);
				}
				if (m == "POST" && path == "/api/char/give-item")
				{
					return HandleGiveItem(bodyJson);
				}
				if (m == "POST" && path == "/api/char/bag-delete")
				{
					return HandleBagDelete(bodyJson);
				}
				if (m == "GET" && path == "/api/search/maps")
				{
					return HandleSearchMaps(query);
				}
				if (m == "POST" && (path == "/api/char/teleport" || path == "/api/char/warp"))
				{
					return HandleTeleport(bodyJson);
				}
				if (m == "GET" && path == "/api/search/npcs")
				{
					return HandleSearchNpcs(query);
				}
				if (m == "POST" && path == "/api/char/pet/add")
				{
					return HandlePetAdd(bodyJson);
				}
				if (m == "POST" && path == "/api/char/pet/update")
				{
					return HandlePetUpdate(bodyJson);
				}
				if (m == "GET" && path == "/api/search/skills")
				{
					return HandleSearchSkills(query);
				}
				if (m == "POST" && path == "/api/char/skill/set")
				{
					return HandleSkillSet(bodyJson);
				}
				if (m == "POST" && path == "/api/char/quest/set")
				{
					return HandleQuestSet(bodyJson);
				}
				if (m == "GET" && path == "/api/mall/catalog")
				{
					return HandleGetMallCatalog();
				}
				if (m == "POST" && path == "/api/mall/save")
				{
					return HandleSaveMallCatalog(bodyJson);
				}
				if (m == "GET" && path == "/api/mall/daily")
				{
					return HandleGetDailyMall();
				}
				if (m == "POST" && path == "/api/mall/daily/reroll")
				{
					return HandleRerollDailyMall();
				}
				if (m == "GET" && path == "/api/mall/custom-boxes")
				{
					return HandleGetCustomBoxes();
				}
				if (m == "POST" && path == "/api/mall/custom-boxes/save")
				{
					return HandleSaveCustomBoxes(bodyJson);
				}
				if (m == "GET" && path == "/api/wiki/items")
				{
					return HandleWikiItems(query);
				}
				if (m == "GET" && path == "/api/wiki/quests")
				{
					return HandleWikiQuests(query);
				}

				return GmApiResponse.Error(404, "找不到 API 路由: " + m + " " + path);
			}
			catch (Exception ex)
			{
				return GmApiResponse.Error(500, "伺服器內部錯誤: " + ex.Message);
			}
		}

		private static GmApiResponse ServeGmPanelHtml()
		{
			string[] candidates = new string[]
			{
				Path.Combine(Path.Combine(Environment.CurrentDirectory, "data"), "gm_panel.html"),
				Path.Combine(Path.Combine(Environment.CurrentDirectory, "Data"), "gm_panel.html"),
				Path.Combine(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data"), "gm_panel.html"),
				Path.Combine(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Data"), "gm_panel.html"),
				Path.Combine(Environment.CurrentDirectory, "..\\server_src\\data\\gm_panel.html"),
				Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..\\server_src\\data\\gm_panel.html")
			};
			for (int i = 0; i < candidates.Length; i++)
			{
				try
				{
					string full = Path.GetFullPath(candidates[i]);
					if (File.Exists(full))
					{
						string html = File.ReadAllText(full, Encoding.UTF8);
						return GmApiResponse.Html(200, html);
					}
				}
				catch
				{
				}
			}
			string fallback = "<!DOCTYPE html><html lang=\"zh-Hant\"><head><meta charset=\"utf-8\"><title>WLO GM 後台</title></head>" +
				"<body style=\"background:#111827;color:#f3f4f6;font-family:sans-serif;padding:32px;\">" +
				"<h2>找不到前端頁面 data/gm_panel.html</h2>" +
				"<p>請將 <code>server_src/data/gm_panel.html</code> 複製至伺服器執行目錄的 <code>data/gm_panel.html</code>，或執行 <code>server_src/build.ps1 -Deploy</code>。</p>" +
				"<p>API 端點仍可正常運作（例如 <a style=\"color:#60a5fa\" href=\"/api/characters\">/api/characters</a>）。</p>" +
				"</body></html>";
			return GmApiResponse.Html(404, fallback);
		}

		// =========================================================================
		// 1. Characters List & Detail
		// =========================================================================

		private static GmApiResponse HandleGetCharacters()
		{
			StringBuilder sb = new StringBuilder();
			sb.Append("{\"ok\":true,\"characters\":[");
			HashSet<uint> onlineIds = new HashSet<uint>();
			bool first = true;

			CharacterDataBase cdb = global::System.cGlobal.gCharacterDataBase;
			UserDataBase udb = global::System.cGlobal.gUserDataBase;

			// Online players first (pinned at top)
			if (cdb != null)
			{
				List<Player> online = null;
				try { online = cdb.GetAllOnlinePlayers(); } catch { online = null; }
				if (online != null)
				{
					for (int i = 0; i < online.Count; i++)
					{
						Player p = online[i];
						if (p == null || p.CharID == 0 || IsDisconnectedSafe(p)) continue;
						if (!onlineIds.Add(p.CharID)) continue;
						if (!first) sb.Append(',');
						first = false;
						AppendOnlineCharSummary(sb, p);
					}
				}
			}

			// Offline characters from MariaDB characters + user
			if (cdb != null)
			{
				try
				{
					Dictionary<uint, UserBrief> userByChar = LoadUserMapByChar(udb);
					DataTable dt = cdb.GetDataTable("SELECT charID, name, location_map, location_x, location_y, gold FROM characters ORDER BY charID ASC");
					if (dt != null && dt.Rows.Count > 0)
					{
						for (int i = 0; i < dt.Rows.Count; i++)
						{
							DataRow row = dt.Rows[i];
							uint cid = ReadUInt(row, "charID");
							if (cid == 0 || onlineIds.Contains(cid)) continue;
							string cname = ReadStr(row, "name");
							ushort mapId = (ushort)ReadUInt(row, "location_map");
							ushort x = (ushort)ReadUInt(row, "location_x");
							ushort y = (ushort)ReadUInt(row, "location_y");
							uint gold = ReadUInt(row, "gold");

							UserBrief ub;
							uint uid = 0u;
							string uname = "";
							int im = 0;
							if (userByChar.TryGetValue(cid, out ub) && ub != null)
							{
								uid = ub.UserID;
								uname = ub.Username ?? "";
								im = ub.IM;
							}

							if (!first) sb.Append(',');
							first = false;
							sb.Append('{');
							AppendKV(sb, "charId", cid, true);
							AppendKV(sb, "userId", uid, false);
							AppendKVStr(sb, "username", uname, false);
							AppendKVStr(sb, "name", cname, false);
							AppendKVBool(sb, "online", false, false);
							AppendKV(sb, "level", 0, false);
							AppendKV(sb, "mapId", mapId, false);
							AppendKVStr(sb, "mapName", SceneDataLoader.GetName(mapId), false);
							AppendKV(sb, "x", x, false);
							AppendKV(sb, "y", y, false);
							AppendKV(sb, "gold", gold, false);
							AppendKV(sb, "im", im, false);
							AppendKV(sb, "curHp", 0, false);
							AppendKV(sb, "fullHp", 0, false);
							AppendKV(sb, "curSp", 0, false);
							AppendKV(sb, "fullSp", 0, false);
							AppendKVBool(sb, "inBattle", false, false);
							sb.Append('}');
						}
					}
				}
				catch
				{
				}
			}

			sb.Append("]}");
			return GmApiResponse.Ok(sb.ToString());
		}

		private static void AppendOnlineCharSummary(StringBuilder sb, Player p)
		{
			uint uid = (p.UserAcc != null) ? p.UserAcc.DataBaseID : 0u;
			string uname = (p.UserAcc != null && p.UserAcc.UserName != null) ? p.UserAcc.UserName : "";
			ushort mapId = GetPlayerMapId(p);
			bool inBattle = (p.MyBattle != null) || BattleManager.IsInBattle(p.CharID);

			sb.Append('{');
			AppendKV(sb, "charId", p.CharID, true);
			AppendKV(sb, "userId", uid, false);
			AppendKVStr(sb, "username", uname, false);
			AppendKVStr(sb, "name", p.CharName ?? "", false);
			AppendKVBool(sb, "online", true, false);
			AppendKV(sb, "level", p.Level, false);
			AppendKV(sb, "mapId", mapId, false);
			AppendKVStr(sb, "mapName", SceneDataLoader.GetName(mapId), false);
			AppendKV(sb, "x", p.CurX, false);
			AppendKV(sb, "y", p.CurY, false);
			AppendKV(sb, "gold", p.Gold, false);
			AppendKV(sb, "im", p.IM, false);
			AppendKV(sb, "curHp", p.CurHP, false);
			AppendKV(sb, "fullHp", p.FullHP, false);
			AppendKV(sb, "curSp", p.CurSP, false);
			AppendKV(sb, "fullSp", p.FullSP, false);
			AppendKVBool(sb, "inBattle", inBattle, false);
			sb.Append('}');
		}

		private static GmApiResponse HandleGetCharacter(Dictionary<string, string> query)
		{
			uint charId = ParseUIntQuery(query, "charId", 0u);
			if (charId == 0)
			{
				return GmApiResponse.Error(400, "請提供有效的 charId");
			}
			CharacterDataBase cdb = global::System.cGlobal.gCharacterDataBase;
			UserDataBase udb = global::System.cGlobal.gUserDataBase;

			Player p = (cdb != null) ? GetOnlinePlayerSafe(cdb, charId) : null;
			if (p != null)
			{
				StringBuilder sb = new StringBuilder();
				sb.Append("{\"ok\":true,\"character\":{");
				uint uid = (p.UserAcc != null) ? p.UserAcc.DataBaseID : 0u;
				string uname = (p.UserAcc != null && p.UserAcc.UserName != null) ? p.UserAcc.UserName : "";
				ushort mapId = GetPlayerMapId(p);
				bool inBattle = (p.MyBattle != null) || BattleManager.IsInBattle(p.CharID);
				int peaceMin = 0;
				if (p.IsPeaceRamenActive())
				{
					peaceMin = (int)Math.Ceiling((p.PeaceRamenUntilUtc - DateTime.UtcNow).TotalMinutes);
					if (peaceMin < 1) peaceMin = 1;
				}

				AppendKV(sb, "charId", p.CharID, true);
				AppendKV(sb, "userId", uid, false);
				AppendKVStr(sb, "username", uname, false);
				AppendKVStr(sb, "name", p.CharName ?? "", false);
				AppendKVBool(sb, "online", true, false);
				AppendKV(sb, "level", p.Level, false);
				AppendKV(sb, "totalExp", p.TotalExp, false);
				AppendKV(sb, "mapId", mapId, false);
				AppendKVStr(sb, "mapName", SceneDataLoader.GetName(mapId), false);
				AppendKV(sb, "x", p.CurX, false);
				AppendKV(sb, "y", p.CurY, false);
				AppendKV(sb, "gold", p.Gold, false);
				AppendKV(sb, "im", p.IM, false);
				AppendKV(sb, "curHp", p.CurHP, false);
				AppendKV(sb, "fullHp", p.FullHP, false);
				AppendKV(sb, "curSp", p.CurSP, false);
				AppendKV(sb, "fullSp", p.FullSP, false);
				AppendKVBool(sb, "inBattle", inBattle, false);
				AppendKV(sb, "str", p.Str, false);
				AppendKV(sb, "con", p.Con, false);
				AppendKV(sb, "int", p.Int, false);
				AppendKV(sb, "wis", p.Wis, false);
				AppendKV(sb, "agi", p.Agi, false);
				AppendKV(sb, "skillPoints", p.SkillPoints, false);
				AppendKV(sb, "potential", p.Potential, false);
				AppendKVBool(sb, "reborn", p.Reborn, false);
				AppendKV(sb, "job", (byte)p.Job, false);
				AppendKV(sb, "peaceRamenMin", peaceMin, false);

				// Bag 1..50
				sb.Append(",\"bag\":[");
				bool firstBag = true;
				if (p.Inv != null)
				{
					for (byte s = 1; s <= 50; s++)
					{
						InvItem cell = p.Inv[s];
						if (cell == null || cell.ItemID == 0 || cell.Ammt == 0) continue;
						ItemPriceInfo info = ItemDatLoader.Get(cell.ItemID);
						string iname = (info != null && !string.IsNullOrEmpty(info.Name)) ? info.Name.Trim() : ("Item " + cell.ItemID);
						if (!firstBag) sb.Append(',');
						firstBag = false;
						sb.Append('{');
						AppendKV(sb, "slot", s, true);
						AppendKV(sb, "itemId", cell.ItemID, false);
						AppendKVStr(sb, "name", iname, false);
						AppendKV(sb, "qty", cell.Ammt, false);
						AppendKV(sb, "forge", cell.Forge, false);
						AppendKV(sb, "wearAt", (byte)cell.Wear_At, false);
						AppendKV(sb, "type", (info != null) ? info.Type : (byte)0, false);
						sb.Append('}');
					}
				}
				sb.Append(']');

				// Pets 1..4
				sb.Append(",\"pets\":[");
				List<PetData> pets = p.GetPetsSnapshot();
				if (pets != null)
				{
					bool firstPet = true;
					for (int i = 0; i < pets.Count; i++)
					{
						PetData pt = pets[i];
						if (pt == null || pt.NpcID == 0) continue;
						if (!firstPet) sb.Append(',');
						firstPet = false;
						sb.Append('{');
						AppendKV(sb, "slot", pt.Slot, true);
						AppendKV(sb, "npcId", pt.NpcID, false);
						AppendKVStr(sb, "name", pt.Name ?? "", false);
						AppendKV(sb, "level", pt.Level, false);
						AppendKV(sb, "amity", pt.Amity, false);
						AppendKV(sb, "curHp", pt.CurHP, false);
						AppendKV(sb, "fullHp", pt.FullHP, false);
						AppendKV(sb, "curSp", pt.CurSP, false);
						AppendKV(sb, "fullSp", pt.FullSP, false);
						AppendKV(sb, "str", pt.Str, false);
						AppendKV(sb, "con", pt.Con, false);
						AppendKV(sb, "int", pt.Int, false);
						AppendKV(sb, "wis", pt.Wis, false);
						AppendKV(sb, "agi", pt.Agi, false);
						AppendKVBool(sb, "reborn", pt.Reborn, false);
						AppendKVBool(sb, "isActive", pt.IsActive || (p.ActivePetSlot == pt.Slot), false);
						sb.Append(",\"equipIds\":[");
						for (int eq = 0; eq < 6; eq++)
						{
							if (eq > 0) sb.Append(',');
							sb.Append(pt.GetEquipId(eq));
						}
						sb.Append("]}");
					}
				}
				sb.Append(']');

				// Skills
				sb.Append(",\"skills\":[");
				Dictionary<ushort, byte> skills = p.GetSkillsSnapshot();
				if (skills != null)
				{
					List<KeyValuePair<ushort, byte>> skList = new List<KeyValuePair<ushort, byte>>(skills);
					skList.Sort(delegate(KeyValuePair<ushort, byte> a, KeyValuePair<ushort, byte> b) { return a.Key.CompareTo(b.Key); });
					for (int i = 0; i < skList.Count; i++)
					{
						SkillInfo si = SkillDatLoader.Get(skList[i].Key);
						string sname = (si != null && !string.IsNullOrEmpty(si.Name)) ? si.Name.Trim() : ("Skill " + skList[i].Key);
						if (i > 0) sb.Append(',');
						sb.Append('{');
						AppendKV(sb, "skillId", skList[i].Key, true);
						AppendKVStr(sb, "name", sname, false);
						AppendKV(sb, "level", skList[i].Value, false);
						sb.Append('}');
					}
				}
				sb.Append(']');

				// Quest flags
				sb.Append(",\"quests\":[");
				List<KeyValuePair<ushort, int>> qfs = p.GetQuestFlagsSnapshot();
				if (qfs != null)
				{
					qfs.Sort(delegate(KeyValuePair<ushort, int> a, KeyValuePair<ushort, int> b) { return a.Key.CompareTo(b.Key); });
					for (int i = 0; i < qfs.Count; i++)
					{
						if (i > 0) sb.Append(',');
						sb.Append('{');
						AppendKV(sb, "questId", qfs[i].Key, true);
						AppendKV(sb, "value", qfs[i].Value, false);
						sb.Append('}');
					}
				}
				sb.Append("]}}");
				return GmApiResponse.Ok(sb.ToString());
			}

			// Offline fallback from DB
			if (cdb != null)
			{
				try
				{
					DataTable dt = cdb.GetDataTable("SELECT charID, name, location_map, location_x, location_y, gold, rebirth, job FROM characters WHERE charID = @cid",
						new DbParam("@cid", charId));
					if (dt != null && dt.Rows.Count > 0)
					{
						DataRow row = dt.Rows[0];
						Dictionary<uint, UserBrief> userMap = LoadUserMapByChar(udb);
						UserBrief ub;
						uint uid = 0u;
						string uname = "";
						int im = 0;
						if (userMap.TryGetValue(charId, out ub) && ub != null)
						{
							uid = ub.UserID;
							uname = ub.Username ?? "";
							im = ub.IM;
						}
						ushort mapId = (ushort)ReadUInt(row, "location_map");
						StringBuilder sb = new StringBuilder();
						sb.Append("{\"ok\":true,\"character\":{");
						AppendKV(sb, "charId", charId, true);
						AppendKV(sb, "userId", uid, false);
						AppendKVStr(sb, "username", uname, false);
						AppendKVStr(sb, "name", ReadStr(row, "name"), false);
						AppendKVBool(sb, "online", false, false);
						AppendKV(sb, "level", 0, false);
						AppendKV(sb, "totalExp", 0, false);
						AppendKV(sb, "mapId", mapId, false);
						AppendKVStr(sb, "mapName", SceneDataLoader.GetName(mapId), false);
						AppendKV(sb, "x", ReadUInt(row, "location_x"), false);
						AppendKV(sb, "y", ReadUInt(row, "location_y"), false);
						AppendKV(sb, "gold", ReadUInt(row, "gold"), false);
						AppendKV(sb, "im", im, false);
						AppendKV(sb, "curHp", 0, false);
						AppendKV(sb, "fullHp", 0, false);
						AppendKV(sb, "curSp", 0, false);
						AppendKV(sb, "fullSp", 0, false);
						AppendKVBool(sb, "inBattle", false, false);
						AppendKV(sb, "str", 0, false);
						AppendKV(sb, "con", 0, false);
						AppendKV(sb, "int", 0, false);
						AppendKV(sb, "wis", 0, false);
						AppendKV(sb, "agi", 0, false);
						AppendKV(sb, "skillPoints", 0, false);
						AppendKV(sb, "potential", 0, false);
						AppendKVBool(sb, "reborn", ReadUInt(row, "rebirth") > 0u, false);
						AppendKV(sb, "job", ReadUInt(row, "job"), false);
						AppendKV(sb, "peaceRamenMin", 0, false);
						sb.Append(",\"bag\":[],\"pets\":[],\"skills\":[],\"quests\":[]}}");
						return GmApiResponse.Ok(sb.ToString());
					}
				}
				catch
				{
				}
			}

			return GmApiResponse.Error(404, "找不到角色 charId=" + charId);
		}

		// =========================================================================
		// 2. Tab 1 - Points (IM & Gold), Stats, Quick Actions
		// =========================================================================

		private static GmApiResponse HandleCharPoints(string bodyJson)
		{
			Dictionary<string, object> obj = ParseJsonObject(bodyJson);
			if (obj == null) return GmApiResponse.Error(400, "JSON 格式錯誤");

			uint charId = GetUInt(obj, "charId", 0u);
			if (charId == 0) return GmApiResponse.Error(400, "請提供有效的 charId");

			bool hasIm = obj.ContainsKey("im");
			bool hasAddIm = obj.ContainsKey("addIm");
			bool hasGold = obj.ContainsKey("gold");
			bool hasAddGold = obj.ContainsKey("addGold");
			if (!hasIm && !hasAddIm && !hasGold && !hasAddGold)
			{
				return GmApiResponse.Error(400, "請提供 im、addIm、gold 或 addGold");
			}

			CharacterDataBase cdb = global::System.cGlobal.gCharacterDataBase;
			UserDataBase udb = global::System.cGlobal.gUserDataBase;
			Player p = (cdb != null) ? GetOnlinePlayerSafe(cdb, charId) : null;

			int finalIm = 0;
			uint finalGold = 0u;
			bool isOnline = (p != null);

			if (isOnline)
			{
				if (hasIm || hasAddIm)
				{
					if (p.UserAcc == null)
					{
						return GmApiResponse.Error(400, "線上角色尚未綁定帳號 (UserAcc 為空)，無法修改 IM 點數");
					}
					long targetIm = hasIm ? GetLong(obj, "im", p.UserAcc.IM) : ((long)p.UserAcc.IM + GetLong(obj, "addIm", 0L));
					if (targetIm < 0L) targetIm = 0L;
					if (targetIm > 2000000000L) targetIm = 2000000000L;
					int newIm = (int)targetIm;
					if (udb != null && p.UserAcc.DataBaseID > 0u)
					{
						udb.UpdateUser(p.UserAcc.DataBaseID, null, newIm);
					}
					p.UserAcc.IM = newIm;
					AC75.SendBalance(p);
				}
				finalIm = p.IM;

				if (hasGold || hasAddGold)
				{
					long targetGold = hasGold ? GetLong(obj, "gold", (long)p.Gold) : ((long)p.Gold + GetLong(obj, "addGold", 0L));
					if (targetGold < 0L) targetGold = 0L;
					if (targetGold > (long)Player.MaxGold) targetGold = (long)Player.MaxGold;
					p.SetGold((int)targetGold);
					p.SendGold();
					SavePlayerSafe(p);
				}
				finalGold = p.Gold;
			}
			else
			{
				// Offline character DB update
				if (cdb == null && udb == null)
				{
					return GmApiResponse.Error(400, "資料庫尚未連線，無法修改離線角色");
				}
				if (hasIm || hasAddIm)
				{
					if (udb == null)
					{
						return GmApiResponse.Error(400, "UserDataBase 尚未連線，無法修改離線 IM 點數");
					}
					Dictionary<uint, UserBrief> userMap = LoadUserMapByChar(udb);
					UserBrief ub;
					if (!userMap.TryGetValue(charId, out ub) || ub == null || ub.UserID == 0u)
					{
						return GmApiResponse.Error(404, "找不到對應帳號，無法修改離線 IM 點數");
					}
					long targetIm = hasIm ? GetLong(obj, "im", ub.IM) : ((long)ub.IM + GetLong(obj, "addIm", 0L));
					if (targetIm < 0L) targetIm = 0L;
					if (targetIm > 2000000000L) targetIm = 2000000000L;
					finalIm = (int)targetIm;
					if (!udb.UpdateUser(ub.UserID, null, finalIm))
					{
						return GmApiResponse.Error(500, "寫入離線帳號 IM 點數失敗");
					}
				}
				if (hasGold || hasAddGold)
				{
					if (cdb == null)
					{
						return GmApiResponse.Error(400, "CharacterDataBase 尚未連線，無法修改離線金幣");
					}
					DataTable dt = cdb.GetDataTable("SELECT gold FROM characters WHERE charID = @cid", new DbParam("@cid", charId));
					if (dt == null || dt.Rows.Count == 0)
					{
						return GmApiResponse.Error(404, "找不到離線角色 charId=" + charId);
					}
					long curGold = (long)ReadUInt(dt.Rows[0], "gold");
					long targetGold = hasGold ? GetLong(obj, "gold", curGold) : (curGold + GetLong(obj, "addGold", 0L));
					if (targetGold < 0L) targetGold = 0L;
					if (targetGold > (long)Player.MaxGold) targetGold = (long)Player.MaxGold;
					finalGold = (uint)targetGold;
					cdb.ExecuteNonQuery("UPDATE characters SET gold = @g WHERE charID = @cid",
						new DbParam("@g", finalGold), new DbParam("@cid", charId));
				}
			}

			StringBuilder sb = new StringBuilder();
			sb.Append("{\"ok\":true");
			AppendKV(sb, "charId", charId, false);
			AppendKVBool(sb, "online", isOnline, false);
			AppendKV(sb, "im", finalIm, false);
			AppendKV(sb, "gold", finalGold, false);
			sb.Append('}');
			return GmApiResponse.Ok(sb.ToString());
		}

		private static GmApiResponse HandleCharStats(string bodyJson)
		{
			Dictionary<string, object> obj = ParseJsonObject(bodyJson);
			if (obj == null) return GmApiResponse.Error(400, "JSON 格式錯誤");

			Player p;
			GmApiResponse err = RequireOnlinePlayer(obj, out p);
			if (err != null) return err;

			if (obj.ContainsKey("reborn"))
			{
				p.Reborn = GetBool(obj, "reborn", p.Reborn);
			}
			if (obj.ContainsKey("job"))
			{
				int jobVal = ClampInt(GetInt(obj, "job", (int)p.Job), 0, 6);
				p.Job = (RebornJob)jobVal;
			}
			if (obj.ContainsKey("level"))
			{
				int targetLv = ClampInt(GetInt(obj, "level", p.Level), 1, (int)Player.MaxLevel);
				byte reb = (byte)(p.Reborn ? 1 : 0);
				long total = 6L;
				for (int lv = 1; lv < targetLv; lv++)
				{
					total += p.CalcMaxExp(reb, lv);
				}
				p.TotalExp = total;
			}
			if (obj.ContainsKey("addExp"))
			{
				long addExp = GetLong(obj, "addExp", 0L);
				if (addExp > 0L)
				{
					p.GainExp(addExp);
				}
			}
			if (obj.ContainsKey("str")) p.Str = (ushort)ClampInt(GetInt(obj, "str", p.Str), 1, 9999);
			if (obj.ContainsKey("con")) p.Con = (ushort)ClampInt(GetInt(obj, "con", p.Con), 1, 9999);
			if (obj.ContainsKey("int")) p.Int = (ushort)ClampInt(GetInt(obj, "int", p.Int), 1, 9999);
			if (obj.ContainsKey("wis")) p.Wis = (ushort)ClampInt(GetInt(obj, "wis", p.Wis), 1, 9999);
			if (obj.ContainsKey("agi")) p.Agi = (ushort)ClampInt(GetInt(obj, "agi", p.Agi), 1, 9999);
			if (obj.ContainsKey("skillPoints")) p.SkillPoints = (ushort)ClampInt(GetInt(obj, "skillPoints", p.SkillPoints), 0, ushort.MaxValue);
			if (obj.ContainsKey("potential")) p.Potential = (ushort)ClampInt(GetInt(obj, "potential", p.Potential), 0, ushort.MaxValue);

			if (p.CurHP > p.FullHP) p.CurHP = p.FullHP;
			if (p.CurSP > p.FullSP) p.CurSP = p.FullSP;

			bool rebornOrJobChanged = obj.ContainsKey("reborn") || obj.ContainsKey("job");
			bool levelChanged = obj.ContainsKey("level") || obj.ContainsKey("addExp");
			bool potentialChanged = obj.ContainsKey("potential");
			if (rebornOrJobChanged)
			{
				p.Send_5_3();
				p.Send8_1(true);
			}
			else
			{
				p.Send8_1(levelChanged);
			}
			if (potentialChanged)
			{
				SendPacket potPkt = new SendPacket(17652);
				potPkt.Pack8(23);
				potPkt.Pack8(213);
				potPkt.Pack8(1);
				potPkt.Pack8(0);
				potPkt.Pack8((byte)Math.Min(255, (int)p.Potential));
				p.Send(potPkt);
			}
			SavePlayerSafe(p);

			StringBuilder sb = new StringBuilder();
			sb.Append("{\"ok\":true");
			AppendKV(sb, "level", p.Level, false);
			AppendKV(sb, "totalExp", p.TotalExp, false);
			AppendKV(sb, "str", p.Str, false);
			AppendKV(sb, "con", p.Con, false);
			AppendKV(sb, "int", p.Int, false);
			AppendKV(sb, "wis", p.Wis, false);
			AppendKV(sb, "agi", p.Agi, false);
			AppendKV(sb, "skillPoints", p.SkillPoints, false);
			AppendKV(sb, "potential", p.Potential, false);
			AppendKVBool(sb, "reborn", p.Reborn, false);
			AppendKV(sb, "job", (byte)p.Job, false);
			sb.Append('}');
			return GmApiResponse.Ok(sb.ToString());
		}

		private static GmApiResponse HandleCharQuick(string bodyJson)
		{
			Dictionary<string, object> obj = ParseJsonObject(bodyJson);
			if (obj == null) return GmApiResponse.Error(400, "JSON 格式錯誤");

			Player p;
			GmApiResponse err = RequireOnlinePlayer(obj, out p);
			if (err != null) return err;

			string action = GetString(obj, "action", "").Trim().ToLowerInvariant();
			string msg = "";

			switch (action)
			{
				case "heal":
					p.FillHP();
					p.FillSP();
					p.Send8_1(false);
					List<PetData> pets = p.GetPetsSnapshot();
					if (pets != null)
					{
						for (int i = 0; i < pets.Count; i++)
						{
							if (pets[i] == null) continue;
							pets[i].CurHP = pets[i].FullHP;
							pets[i].CurSP = pets[i].FullSP;
							p.SendPetAllStats(pets[i]);
						}
						p.SavePetsNow();
					}
					msg = "已將角色與夥伴血魔補滿";
					break;

				case "unstuck":
					if (BattleManager.IsInBattle(p.CharID) || p.MyBattle != null)
					{
						BattleManager.ForceClear(p.CharID);
					}
					QuestEventEngine.ClearPlayerState(p.CharID);
					if (global::System.cGlobal.gWorld != null)
					{
						TeleportPlayerSafe(p, 12000, 1000, 1000);
						msg = "已解除卡點並傳送至威靈村 (12000)";
					}
					else
					{
						msg = "已清除事件與戰鬥狀態（WorldServer 未啟動，未執行傳送）";
					}
					SavePlayerSafe(p);
					break;

				case "escape_battle":
					BattleManager.ForceClear(p.CharID);
					msg = "已強制脫離戰鬥";
					break;

				case "peace_ramen_on":
					int mins = ClampInt(GetInt(obj, "minutes", 60), 1, 1440);
					p.PeaceRamenUntilUtc = DateTime.UtcNow.AddMinutes(mins);
					msg = "已開啟和平拉麵免遇敵 (" + mins + " 分鐘)";
					break;

				case "peace_ramen_off":
					p.PeaceRamenUntilUtc = DateTime.MinValue;
					msg = "已關閉和平拉麵效果";
					break;

				case "save":
					SavePlayerSafe(p);
					p.SavePetsNow();
					msg = "已強制存檔角色與夥伴資料";
					break;

				default:
					return GmApiResponse.Error(400, "未知的快捷動作: " + action);
			}

			int peaceMin = p.IsPeaceRamenActive()
				? Math.Max(1, (int)Math.Ceiling((p.PeaceRamenUntilUtc - DateTime.UtcNow).TotalMinutes))
				: 0;

			StringBuilder sb = new StringBuilder();
			sb.Append("{\"ok\":true");
			AppendKVStr(sb, "action", action, false);
			AppendKVStr(sb, "message", msg, false);
			AppendKV(sb, "curHp", p.CurHP, false);
			AppendKV(sb, "fullHp", p.FullHP, false);
			AppendKV(sb, "curSp", p.CurSP, false);
			AppendKV(sb, "fullSp", p.FullSP, false);
			AppendKV(sb, "peaceRamenMin", peaceMin, false);
			sb.Append('}');
			return GmApiResponse.Ok(sb.ToString());
		}

		// =========================================================================
		// 3. Tab 2 - Item Search, Give Item, Bag Delete
		// =========================================================================

		private static GmApiResponse HandleSearchItems(Dictionary<string, string> query)
		{
			string q = GetQuery(query, "q", "").Trim();
			string typeFilter = GetQuery(query, "type", "all").Trim().ToLowerInvariant();
			int limit = ClampInt(ParseIntQuery(query, "limit", 60), 1, 200);

			ushort exactId = 0;
			bool isNumeric = ushort.TryParse(q, out exactId) && exactId > 0;

			ICollection<ItemPriceInfo> all = ItemDatLoader.GetAll();
			List<ItemPriceInfo> exactMatches = new List<ItemPriceInfo>();
			List<ItemPriceInfo> matches = new List<ItemPriceInfo>();

			if (all != null)
			{
				foreach (ItemPriceInfo info in all)
				{
					if (info == null || info.ItemID == 0) continue;
					if (!MatchesItemTypeFilter(info, typeFilter)) continue;

					string name = (info.Name != null) ? info.Name.Trim() : "";
					if (q.Length > 0)
					{
						if (isNumeric)
						{
							if (info.ItemID == exactId)
							{
								exactMatches.Add(info);
								continue;
							}
							if (info.ItemID.ToString().IndexOf(q, StringComparison.Ordinal) < 0 &&
								name.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0)
							{
								continue;
							}
						}
						else
						{
							if (name.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 &&
								info.ItemID.ToString().IndexOf(q, StringComparison.Ordinal) < 0)
							{
								continue;
							}
						}
					}
					matches.Add(info);
				}
			}

			matches.Sort(delegate(ItemPriceInfo a, ItemPriceInfo b) { return a.ItemID.CompareTo(b.ItemID); });
			List<ItemPriceInfo> finalList = new List<ItemPriceInfo>(limit);
			for (int i = 0; i < exactMatches.Count && finalList.Count < limit; i++) finalList.Add(exactMatches[i]);
			for (int i = 0; i < matches.Count && finalList.Count < limit; i++) finalList.Add(matches[i]);

			StringBuilder sb = new StringBuilder();
			sb.Append("{\"ok\":true,\"items\":[");
			for (int i = 0; i < finalList.Count; i++)
			{
				ItemPriceInfo it = finalList[i];
				if (i > 0) sb.Append(',');
				sb.Append('{');
				AppendKV(sb, "itemId", it.ItemID, true);
				AppendKVStr(sb, "name", (it.Name != null) ? it.Name.Trim() : "", false);
				AppendKV(sb, "type", it.Type, false);
				AppendKV(sb, "wearAt", it.WearAt, false);
				AppendKV(sb, "rank", it.Rank, false);
				AppendKV(sb, "buyPrice", it.BuyPrice, false);
				AppendKV(sb, "sellPrice", it.SellPrice, false);
				AppendKVStr(sb, "desc", (it.Description != null) ? it.Description.Trim() : "", false);
				sb.Append('}');
			}
			sb.Append("]}");
			return GmApiResponse.Ok(sb.ToString());
		}

		private static bool MatchesItemTypeFilter(ItemPriceInfo info, string filter)
		{
			if (string.IsNullOrEmpty(filter) || filter == "all") return true;
			string name = (info.Name != null) ? info.Name.Trim() : "";
			switch (filter)
			{
				case "equip":
					return info.WearAt >= 1 && info.WearAt <= 6;
				case "material":
					return info.WearAt == 0 && (info.Type >= 28 && info.Type <= 34 || info.Type == 38 || info.Type == 39);
				case "box":
					return MallBoxHelper.IsBoxItem(info.ItemID) ||
						name.EndsWith("禮盒", StringComparison.Ordinal) ||
						name.EndsWith("福袋", StringComparison.Ordinal) ||
						name.EndsWith("寶盒", StringComparison.Ordinal) ||
						name.EndsWith("組合包", StringComparison.Ordinal) ||
						name.EndsWith("驚喜包", StringComparison.Ordinal);
				case "ticket":
					return name.IndexOf("兌換卷", StringComparison.Ordinal) >= 0 ||
						name.IndexOf("兌換券", StringComparison.Ordinal) >= 0 ||
						name.IndexOf("兌換卡", StringComparison.Ordinal) >= 0 ||
						name.IndexOf("召喚卡", StringComparison.Ordinal) >= 0 ||
						name.IndexOf("招待卷", StringComparison.Ordinal) >= 0;
				case "rebirth":
					return name.IndexOf("轉生丹", StringComparison.Ordinal) >= 0;
				case "consumable":
					return info.WearAt == 0 && (info.Type == 1 || info.Type == 2 || info.Type == 18 ||
						(info.Type >= 20 && info.Type <= 25) || info.Type == 40);
				case "furniture":
					return info.Type == 35 || info.Type == 36 || info.Type == 37 ||
						(info.ItemID >= 39000 && info.ItemID <= 39999);
				default:
					return true;
			}
		}

		private static GmApiResponse HandleGiveItem(string bodyJson)
		{
			Dictionary<string, object> obj = ParseJsonObject(bodyJson);
			if (obj == null) return GmApiResponse.Error(400, "JSON 格式錯誤");

			Player p;
			GmApiResponse err = RequireOnlinePlayer(obj, out p);
			if (err != null) return err;

			if (p.Inv == null) return GmApiResponse.Error(400, "角色背包尚未就緒");

			ushort itemId = GetUShort(obj, "itemId", 0);
			int qty = ClampInt(GetInt(obj, "qty", 1), 1, 50);
			if (itemId == 0) return GmApiResponse.Error(400, "請提供有效的 itemId");

			ItemPriceInfo info = ItemDatLoader.Get(itemId);
			if (info == null)
			{
				return GmApiResponse.Error(404, "Item.dat 找不到道具 ID=" + itemId);
			}

			List<KeyValuePair<ushort, int>> batch = new List<KeyValuePair<ushort, int>>(1);
			batch.Add(new KeyValuePair<ushort, int>(itemId, qty));
			if (!p.Inv.CanAddBatch(batch))
			{
				return GmApiResponse.Error(400, "背包空間不足，無法發放 " + info.Name + " x" + qty);
			}

			int placed = p.Inv.AddItem(itemId, (byte)qty);
			if (placed <= 0)
			{
				return GmApiResponse.Error(400, "發放道具失敗（背包已滿或無效物品）");
			}
			SavePlayerSafe(p);

			StringBuilder sb = new StringBuilder();
			sb.Append("{\"ok\":true");
			AppendKV(sb, "itemId", itemId, false);
			AppendKVStr(sb, "name", (info.Name != null) ? info.Name.Trim() : "", false);
			AppendKV(sb, "qty", placed, false);
			sb.Append('}');
			return GmApiResponse.Ok(sb.ToString());
		}

		private static GmApiResponse HandleBagDelete(string bodyJson)
		{
			Dictionary<string, object> obj = ParseJsonObject(bodyJson);
			if (obj == null) return GmApiResponse.Error(400, "JSON 格式錯誤");

			Player p;
			GmApiResponse err = RequireOnlinePlayer(obj, out p);
			if (err != null) return err;

			if (p.Inv == null) return GmApiResponse.Error(400, "角色背包尚未就緒");

			int slotVal = GetInt(obj, "slot", -1);
			if (slotVal < 0 || slotVal > 50)
			{
				return GmApiResponse.Error(400, "slot 須為 0（清空全部）或 1..50");
			}

			int removedSlots = 0;
			if (slotVal == 0)
			{
				for (byte s = 1; s <= 50; s++)
				{
					InvItem cell = p.Inv[s];
					if (cell != null && cell.ItemID > 0 && cell.Ammt > 0)
					{
						p.Inv.RemoveItem(s, cell.Ammt, true);
						removedSlots++;
					}
				}
			}
			else
			{
				byte s = (byte)slotVal;
				InvItem cell = p.Inv[s];
				if (cell != null && cell.ItemID > 0 && cell.Ammt > 0)
				{
					p.Inv.RemoveItem(s, cell.Ammt, true);
					removedSlots = 1;
				}
			}
			SavePlayerSafe(p);

			StringBuilder sb = new StringBuilder();
			sb.Append("{\"ok\":true");
			AppendKV(sb, "slot", slotVal, false);
			AppendKV(sb, "removed", removedSlots, false);
			sb.Append('}');
			return GmApiResponse.Ok(sb.ToString());
		}

		// =========================================================================
		// 4. Tab 3 - Map Search & Teleport
		// =========================================================================

		private static GmApiResponse HandleSearchMaps(Dictionary<string, string> query)
		{
			string q = GetQuery(query, "q", "").Trim();
			int limit = ClampInt(ParseIntQuery(query, "limit", 60), 1, 200);

			ushort exactId = 0;
			bool isNumeric = ushort.TryParse(q, out exactId) && exactId > 0;

			List<KeyValuePair<ushort, string>> all = SceneDataLoader.GetAll();
			List<KeyValuePair<ushort, string>> exact = new List<KeyValuePair<ushort, string>>();
			List<KeyValuePair<ushort, string>> matches = new List<KeyValuePair<ushort, string>>();

			for (int i = 0; i < all.Count; i++)
			{
				ushort mid = all[i].Key;
				string mname = all[i].Value ?? "";
				if (q.Length > 0)
				{
					if (isNumeric && mid == exactId)
					{
						exact.Add(all[i]);
						continue;
					}
					if (mname.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 &&
						mid.ToString().IndexOf(q, StringComparison.Ordinal) < 0)
					{
						continue;
					}
				}
				matches.Add(all[i]);
			}

			List<KeyValuePair<ushort, string>> finalList = new List<KeyValuePair<ushort, string>>(limit);
			for (int i = 0; i < exact.Count && finalList.Count < limit; i++) finalList.Add(exact[i]);
			for (int i = 0; i < matches.Count && finalList.Count < limit; i++) finalList.Add(matches[i]);

			StringBuilder sb = new StringBuilder();
			sb.Append("{\"ok\":true,\"maps\":[");
			for (int i = 0; i < finalList.Count; i++)
			{
				if (i > 0) sb.Append(',');
				sb.Append('{');
				AppendKV(sb, "mapId", finalList[i].Key, true);
				AppendKVStr(sb, "name", finalList[i].Value ?? "", false);
				sb.Append('}');
			}
			sb.Append("]}");
			return GmApiResponse.Ok(sb.ToString());
		}

		private static GmApiResponse HandleTeleport(string bodyJson)
		{
			Dictionary<string, object> obj = ParseJsonObject(bodyJson);
			if (obj == null) return GmApiResponse.Error(400, "JSON 格式錯誤");

			Player p;
			GmApiResponse err = RequireOnlinePlayer(obj, out p);
			if (err != null) return err;

			ushort mapId = GetUShort(obj, "mapId", 0);
			ushort x = GetUShort(obj, "x", 0);
			ushort y = GetUShort(obj, "y", 0);
			if (mapId == 0) return GmApiResponse.Error(400, "請提供有效的 mapId (1..65535)");

			if (x == 0 && y == 0)
			{
				ResolveSafeMapLanding(mapId, out x, out y);
			}

			if (global::System.cGlobal.gWorld == null)
			{
				return GmApiResponse.Error(400, "WorldServer (gWorld) 尚未啟動，無法執行地圖傳送");
			}

			string tpErr;
			if (!TeleportPlayerSafe(p, mapId, x, y, out tpErr))
			{
				return GmApiResponse.Error(400, tpErr);
			}
			SavePlayerSafe(p);

			StringBuilder sb = new StringBuilder();
			sb.Append("{\"ok\":true");
			AppendKV(sb, "mapId", mapId, false);
			AppendKVStr(sb, "mapName", SceneDataLoader.GetName(mapId), false);
			AppendKV(sb, "x", x, false);
			AppendKV(sb, "y", y, false);
			sb.Append('}');
			return GmApiResponse.Ok(sb.ToString());
		}

		private static void ResolveSafeMapLanding(ushort mapId, out ushort x, out ushort y)
		{
			x = 1000;
			y = 1000;
			try
			{
				EvMap evMap = EveEventLoader.GetMap(mapId);
				if (evMap == null) return;
				if (evMap.npcs != null)
				{
					foreach (KeyValuePair<ushort, EvNpc> kv in evMap.npcs)
					{
						EvNpc npc = kv.Value;
						if (npc != null && (npc.x > 0 || npc.y > 0))
						{
							x = (ushort)Math.Min(65535u, npc.x);
							y = (ushort)Math.Min(65535u, npc.y);
							return;
						}
					}
				}
				if (evMap.doors != null)
				{
					foreach (KeyValuePair<ushort, EvNpc> kv in evMap.doors)
					{
						EvNpc door = kv.Value;
						if (door != null && (door.x > 0 || door.y > 0))
						{
							ushort px;
							ushort py;
							NormalizeSourceCoords("door", (int)door.x, (int)door.y, out px, out py);
							if (px > 0 || py > 0)
							{
								x = px;
								y = py;
								return;
							}
						}
					}
				}
			}
			catch
			{
			}
		}

		private static bool TeleportPlayerSafe(Player p, ushort mapId, ushort x, ushort y)
		{
			string dummy;
			return TeleportPlayerSafe(p, mapId, x, y, out dummy);
		}

		private static bool TeleportPlayerSafe(Player p, ushort mapId, ushort x, ushort y, out string error)
		{
			error = null;
			if (p == null)
			{
				error = "無效的角色";
				return false;
			}
			if (global::System.cGlobal.gWorld == null)
			{
				error = "WorldServer 尚未啟動";
				return false;
			}
			WarpData wd = new WarpData();
			wd.DstMap = mapId;
			wd.DstX_Axis = x;
			wd.DstY_Axis = y;

			GameMap curGm = p.CurMap as GameMap;
			if (curGm != null)
			{
				curGm.Teleport(TeleportType.CmD, p, 0, wd);
				return true;
			}
			GameMap dstGm = global::System.cGlobal.gWorld.GetMap(mapId);
			if (dstGm == null)
			{
				error = "無法建立目標地圖 " + mapId;
				return false;
			}
			dstGm.Teleport(TeleportType.CmD, p, 0, wd);
			return true;
		}

		// =========================================================================
		// 5. Tab 4 - NPC Search & Pet Management
		// =========================================================================

		private static GmApiResponse HandleSearchNpcs(Dictionary<string, string> query)
		{
			string q = GetQuery(query, "q", "").Trim();
			int limit = ClampInt(ParseIntQuery(query, "limit", 60), 1, 200);

			ushort exactId = 0;
			bool isNumeric = ushort.TryParse(q, out exactId) && exactId > 0;

			ICollection<NpcInfo> all = NpcDatLoader.GetAll();
			List<NpcInfo> exact = new List<NpcInfo>();
			List<NpcInfo> matches = new List<NpcInfo>();

			if (all != null)
			{
				foreach (NpcInfo info in all)
				{
					if (info == null || info.NpcID == 0) continue;
					string name = (info.Name != null) ? info.Name.Trim() : "";
					if (q.Length > 0)
					{
						if (isNumeric && info.NpcID == exactId)
						{
							exact.Add(info);
							continue;
						}
						if (name.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 &&
							info.NpcID.ToString().IndexOf(q, StringComparison.Ordinal) < 0)
						{
							continue;
						}
					}
					matches.Add(info);
				}
			}

			matches.Sort(delegate(NpcInfo a, NpcInfo b) { return a.NpcID.CompareTo(b.NpcID); });
			List<NpcInfo> finalList = new List<NpcInfo>(limit);
			for (int i = 0; i < exact.Count && finalList.Count < limit; i++) finalList.Add(exact[i]);
			for (int i = 0; i < matches.Count && finalList.Count < limit; i++) finalList.Add(matches[i]);

			StringBuilder sb = new StringBuilder();
			sb.Append("{\"ok\":true,\"npcs\":[");
			for (int i = 0; i < finalList.Count; i++)
			{
				NpcInfo n = finalList[i];
				if (i > 0) sb.Append(',');
				sb.Append('{');
				AppendKV(sb, "npcId", n.NpcID, true);
				AppendKVStr(sb, "name", (n.Name != null) ? n.Name.Trim() : "", false);
				AppendKV(sb, "level", n.Level, false);
				AppendKV(sb, "element", n.Element, false);
				AppendKV(sb, "hp", n.HP, false);
				AppendKV(sb, "sp", n.SP, false);
				AppendKV(sb, "str", n.STR, false);
				AppendKV(sb, "con", n.CON, false);
				AppendKV(sb, "int", n.INT, false);
				AppendKV(sb, "wis", n.WIS, false);
				AppendKV(sb, "agi", n.AGI, false);
				sb.Append('}');
			}
			sb.Append("]}");
			return GmApiResponse.Ok(sb.ToString());
		}

		private static GmApiResponse HandlePetAdd(string bodyJson)
		{
			Dictionary<string, object> obj = ParseJsonObject(bodyJson);
			if (obj == null) return GmApiResponse.Error(400, "JSON 格式錯誤");

			Player p;
			GmApiResponse err = RequireOnlinePlayer(obj, out p);
			if (err != null) return err;

			ushort npcId = GetUShort(obj, "npcId", 0);
			byte overrideLv = (byte)ClampInt(GetInt(obj, "level", 0), 0, (int)PetData.MaxLevel);
			if (npcId == 0) return GmApiResponse.Error(400, "請提供有效的 npcId");

			PetData pet = PetHelper.CreateByNpcId(npcId, overrideLv);
			if (pet == null)
			{
				return GmApiResponse.Error(404, "Npc.dat 找不到夥伴 NpcID=" + npcId);
			}
			if (!p.AddPet(pet, true))
			{
				return GmApiResponse.Error(400, "夥伴欄位已滿（最多 4 位）");
			}
			if (p.ActivePetSlot == 0)
			{
				p.SetActivePet(pet.Slot, true);
			}

			StringBuilder sb = new StringBuilder();
			sb.Append("{\"ok\":true");
			AppendKV(sb, "slot", pet.Slot, false);
			AppendKV(sb, "npcId", pet.NpcID, false);
			AppendKVStr(sb, "name", pet.Name ?? "", false);
			AppendKV(sb, "level", pet.Level, false);
			AppendKV(sb, "amity", pet.Amity, false);
			sb.Append(",\"equipIds\":[");
			for (int eq = 0; eq < 6; eq++)
			{
				if (eq > 0) sb.Append(',');
				sb.Append(pet.GetEquipId(eq));
			}
			sb.Append("]}");
			return GmApiResponse.Ok(sb.ToString());
		}

		private static GmApiResponse HandlePetUpdate(string bodyJson)
		{
			Dictionary<string, object> obj = ParseJsonObject(bodyJson);
			if (obj == null) return GmApiResponse.Error(400, "JSON 格式錯誤");

			Player p;
			GmApiResponse err = RequireOnlinePlayer(obj, out p);
			if (err != null) return err;

			int slotInt = GetInt(obj, "slot", 0);
			if (slotInt < 1 || slotInt > 4)
			{
				return GmApiResponse.Error(400, "夥伴欄位 slot 須為 1..4");
			}
			byte slot = (byte)slotInt;

			if (GetBool(obj, "remove", false))
			{
				if (!p.RemovePet(slot, true))
				{
					return GmApiResponse.Error(404, "該欄位沒有夥伴 slot=" + slot);
				}
				return GmApiResponse.Ok("{\"ok\":true,\"slot\":" + slot + ",\"removed\":true}");
			}

			PetData pet = p.GetPet(slot);
			if (pet == null || pet.NpcID == 0)
			{
				return GmApiResponse.Error(404, "該欄位沒有夥伴 slot=" + slot);
			}

			if (obj.ContainsKey("level"))
			{
				byte lv = (byte)ClampInt(GetInt(obj, "level", pet.Level), 1, (int)PetData.MaxLevel);
				pet.Level = lv;
				pet.TotalExp = PetData.ExpForLevel(lv, pet.Reborn);
				pet.CurHP = pet.FullHP;
				pet.CurSP = pet.FullSP;
			}
			if (obj.ContainsKey("amity"))
			{
				pet.Amity = (byte)ClampInt(GetInt(obj, "amity", pet.Amity), 0, (int)PetData.MaxAmity);
				p.SendPetStat(pet.Slot, 34, pet.Amity, 0);
			}
			if (GetBool(obj, "heal", false))
			{
				pet.CurHP = pet.FullHP;
				pet.CurSP = pet.FullSP;
			}
			bool didReborn = false;
			if (obj.ContainsKey("rebornNpcId"))
			{
				ushort rebornNpcId = GetUShort(obj, "rebornNpcId", 0);
				if (rebornNpcId == 0)
				{
					return GmApiResponse.Error(400, "請提供有效的 rebornNpcId");
				}
				if (!PetHelper.RebornPetInPlace(pet, rebornNpcId))
				{
					return GmApiResponse.Error(400, "夥伴原地轉生失敗（找不到 NpcID=" + rebornNpcId + "）");
				}
				p.RefreshRebornPetClient(pet);
				didReborn = true;
			}
			if (GetBool(obj, "setActive", false))
			{
				p.SetActivePet(slot, true);
			}

			if (!didReborn)
			{
				p.SendPetAllStats(pet);
			}
			p.SavePetsNow();

			StringBuilder sb = new StringBuilder();
			sb.Append("{\"ok\":true");
			AppendKV(sb, "slot", pet.Slot, false);
			AppendKV(sb, "npcId", pet.NpcID, false);
			AppendKVStr(sb, "name", pet.Name ?? "", false);
			AppendKV(sb, "level", pet.Level, false);
			AppendKV(sb, "amity", pet.Amity, false);
			AppendKVBool(sb, "reborn", pet.Reborn, false);
			AppendKV(sb, "curHp", pet.CurHP, false);
			AppendKV(sb, "fullHp", pet.FullHP, false);
			AppendKV(sb, "curSp", pet.CurSP, false);
			AppendKV(sb, "fullSp", pet.FullSP, false);
			sb.Append(",\"equipIds\":[");
			for (int eq = 0; eq < 6; eq++)
			{
				if (eq > 0) sb.Append(',');
				sb.Append(pet.GetEquipId(eq));
			}
			sb.Append("]}");
			return GmApiResponse.Ok(sb.ToString());
		}

		// =========================================================================
		// 6. Tab 5 - Skills & Quest Flags
		// =========================================================================

		private static GmApiResponse HandleSearchSkills(Dictionary<string, string> query)
		{
			string q = GetQuery(query, "q", "").Trim();
			int limit = ClampInt(ParseIntQuery(query, "limit", 60), 1, 200);

			ushort exactId = 0;
			bool isNumeric = ushort.TryParse(q, out exactId) && exactId > 0;

			ICollection<SkillInfo> all = SkillDatLoader.GetAll();
			List<SkillInfo> exact = new List<SkillInfo>();
			List<SkillInfo> matches = new List<SkillInfo>();

			if (all != null)
			{
				foreach (SkillInfo info in all)
				{
					if (info == null || info.SkillID == 0) continue;
					string name = (info.Name != null) ? info.Name.Trim() : "";
					if (q.Length > 0)
					{
						if (isNumeric && info.SkillID == exactId)
						{
							exact.Add(info);
							continue;
						}
						if (name.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 &&
							info.SkillID.ToString().IndexOf(q, StringComparison.Ordinal) < 0)
						{
							continue;
						}
					}
					matches.Add(info);
				}
			}

			matches.Sort(delegate(SkillInfo a, SkillInfo b) { return a.SkillID.CompareTo(b.SkillID); });
			List<SkillInfo> finalList = new List<SkillInfo>(limit);
			for (int i = 0; i < exact.Count && finalList.Count < limit; i++) finalList.Add(exact[i]);
			for (int i = 0; i < matches.Count && finalList.Count < limit; i++) finalList.Add(matches[i]);

			StringBuilder sb = new StringBuilder();
			sb.Append("{\"ok\":true,\"skills\":[");
			for (int i = 0; i < finalList.Count; i++)
			{
				SkillInfo sk = finalList[i];
				if (i > 0) sb.Append(',');
				sb.Append('{');
				AppendKV(sb, "skillId", sk.SkillID, true);
				AppendKVStr(sb, "name", (sk.Name != null) ? sk.Name.Trim() : "", false);
				AppendKV(sb, "spCost", sk.SpCost, false);
				AppendKV(sb, "element", sk.ElementRaw, false);
				AppendKV(sb, "maxLevel", sk.MaxLevel, false);
				sb.Append('}');
			}
			sb.Append("]}");
			return GmApiResponse.Ok(sb.ToString());
		}

		private static GmApiResponse HandleSkillSet(string bodyJson)
		{
			Dictionary<string, object> obj = ParseJsonObject(bodyJson);
			if (obj == null) return GmApiResponse.Error(400, "JSON 格式錯誤");

			Player p;
			GmApiResponse err = RequireOnlinePlayer(obj, out p);
			if (err != null) return err;

			ushort skillId = GetUShort(obj, "skillId", 0);
			byte lv = (byte)ClampInt(GetInt(obj, "level", 1), 1, 30);
			if (skillId == 0) return GmApiResponse.Error(400, "請提供有效的 skillId");

			if (!p.SetSkill(skillId, lv, true))
			{
				return GmApiResponse.Error(400, "設定技能失敗 skillId=" + skillId);
			}
			SavePlayerSafe(p);

			SkillInfo si = SkillDatLoader.Get(skillId);
			string sname = (si != null && !string.IsNullOrEmpty(si.Name)) ? si.Name.Trim() : ("Skill " + skillId);

			StringBuilder sb = new StringBuilder();
			sb.Append("{\"ok\":true");
			AppendKV(sb, "skillId", skillId, false);
			AppendKVStr(sb, "name", sname, false);
			AppendKV(sb, "level", lv, false);
			sb.Append('}');
			return GmApiResponse.Ok(sb.ToString());
		}

		private static GmApiResponse HandleQuestSet(string bodyJson)
		{
			Dictionary<string, object> obj = ParseJsonObject(bodyJson);
			if (obj == null) return GmApiResponse.Error(400, "JSON 格式錯誤");

			Player p;
			GmApiResponse err = RequireOnlinePlayer(obj, out p);
			if (err != null) return err;

			ushort questId = GetUShort(obj, "questId", 0);
			int value = GetInt(obj, "value", 0);
			if (questId == 0) return GmApiResponse.Error(400, "請提供有效的 questId");

			int oldVal = p.GetQuestFlag(questId);
			p.SetQuestFlag(questId, value);
			if (global::System.cGlobal.gCharacterDataBase != null && p.CharID > 0)
			{
				global::System.cGlobal.gCharacterDataBase.SaveQuestFlag(p.CharID, questId, value);
			}
			if (MarkDatLoader.Loaded && MarkDatLoader.Get(questId) != null)
			{
				MissionHelper.OnQuestFlagChanged(p, questId, oldVal, value);
			}
			else
			{
				SendPacket qPkt = (value <= 0)
					? Network.Packets.MissionPackets.Clear(questId)
					: Network.Packets.MissionPackets.ProgressAdd(questId, (byte)ClampInt(value, 1, 255));
				if (qPkt != null) p.Send(qPkt);
			}

			StringBuilder sb = new StringBuilder();
			sb.Append("{\"ok\":true");
			AppendKV(sb, "questId", questId, false);
			AppendKV(sb, "value", value, false);
			sb.Append('}');
			return GmApiResponse.Ok(sb.ToString());
		}

		// =========================================================================
		// 7. Tab 6 - Mall Catalog & Custom Boxes Hot-Reload
		// =========================================================================

		private static GmApiResponse HandleGetMallCatalog()
		{
			List<MallCatalogEntry> list = AC75.GetMallCatalogSnapshot();
			StringBuilder sb = new StringBuilder();
			sb.Append("{\"ok\":true,\"items\":[");
			for (int i = 0; i < list.Count; i++)
			{
				MallCatalogEntry e = list[i];
				if (i > 0) sb.Append(',');
				sb.Append('{');
				AppendKV(sb, "itemId", e.ItemID, true);
				AppendKVStr(sb, "name", e.Name ?? "", false);
				AppendKV(sb, "count", e.Count, false);
				AppendKV(sb, "cost", e.Cost, false);
				AppendKV(sb, "discount", e.Discount, false);
				AppendKV(sb, "tag", e.Tag, false);
				AppendKV(sb, "category", e.Category, false);
				AppendKV(sb, "order", e.Order, false);
				sb.Append('}');
			}
			sb.Append("]}");
			return GmApiResponse.Ok(sb.ToString());
		}

		private static GmApiResponse HandleSaveMallCatalog(string bodyJson)
		{
			Dictionary<string, object> obj = ParseJsonObject(bodyJson);
			if (obj == null) return GmApiResponse.Error(400, "JSON 格式錯誤");

			List<object> rawItems = GetArray(obj, "items");
			if (rawItems == null || rawItems.Count == 0)
			{
				return GmApiResponse.Error(400, "商城清單不可為空");
			}

			List<MallCatalogEntry> entries = new List<MallCatalogEntry>(rawItems.Count);
			for (int i = 0; i < rawItems.Count; i++)
			{
				Dictionary<string, object> row = rawItems[i] as Dictionary<string, object>;
				if (row == null) continue;
				ushort itemId = GetUShort(row, "itemId", 0);
				if (itemId == 0) continue;
				entries.Add(new MallCatalogEntry
				{
					ItemID = itemId,
					Name = GetString(row, "name", ""),
					Count = (byte)ClampInt(GetInt(row, "count", 1), 1, 255),
					Cost = GetUShort(row, "cost", 0),
					Discount = (byte)ClampInt(GetInt(row, "discount", 0), 0, 100),
					Tag = (byte)ClampInt(GetInt(row, "tag", 0), 0, 255),
					Category = (byte)ClampInt(GetInt(row, "category", 3), 1, 255),
					Order = GetUShort(row, "order", (ushort)(entries.Count + 1))
				});
			}
			if (entries.Count == 0)
			{
				return GmApiResponse.Error(400, "沒有有效的商城商品項目");
			}

			string csvPath = GetString(obj, "csvPath", null);
			if (!AC75.SaveAndReloadCatalog(entries, csvPath))
			{
				return GmApiResponse.Error(500, "寫入並重載 mall.csv 失敗");
			}

			// Broadcast updated catalog to all online players
			try
			{
				CharacterDataBase cdb = global::System.cGlobal.gCharacterDataBase;
				if (cdb != null)
				{
					List<Player> online = cdb.GetAllOnlinePlayers();
					if (online != null && online.Count > 0)
					{
						SendPacket pkt = AC75.CatalogPacket();
						for (int i = 0; i < online.Count; i++)
						{
							Player pl = online[i];
							if (pl != null && !IsDisconnectedSafe(pl))
							{
								pl.Send(pkt);
							}
						}
					}
				}
			}
			catch
			{
			}

			return GmApiResponse.Ok("{\"ok\":true,\"count\":" + entries.Count + "}");
		}

		private static GmApiResponse HandleGetDailyMall()
		{
			DailyMallManager.DailyMallSnapshot snap = DailyMallManager.GetSnapshot();
			return GmApiResponse.Ok(BuildDailyMallJson(snap));
		}

		private static GmApiResponse HandleRerollDailyMall()
		{
			DailyMallManager.DailyMallSnapshot snap = DailyMallManager.ForceReroll(true);
			return GmApiResponse.Ok(BuildDailyMallJson(snap));
		}

		private static string BuildDailyMallJson(DailyMallManager.DailyMallSnapshot snap)
		{
			StringBuilder sb = new StringBuilder();
			sb.Append("{");
			AppendKVBool(sb, "ok", true, true);
			AppendKVStr(sb, "date", (snap != null && snap.DateKey != null) ? snap.DateKey : "", false);
			AppendKV(sb, "roll", (snap != null) ? snap.RollIndex : 0, false);
			AppendKV(sb, "poolCount", (snap != null) ? snap.PoolCount : 0, false);
			sb.Append(",\"items\":[");
			if (snap != null && snap.Items != null)
			{
				bool firstItem = true;
				for (int i = 0; i < snap.Items.Count; i++)
				{
					DailyMallManager.DailyLuckyBagEntry e = snap.Items[i];
					if (e == null) continue;
					if (!firstItem) sb.Append(',');
					firstItem = false;
					sb.Append('{');
					AppendKV(sb, "itemId", e.ItemID, true);
					AppendKVStr(sb, "name", e.Name ?? "", false);
					AppendKV(sb, "cost", e.Cost, false);
					AppendKV(sb, "order", e.Order, false);
					sb.Append(",\"jackpots\":[");
					if (e.JackpotNames != null)
					{
						for (int j = 0; j < e.JackpotNames.Length; j++)
						{
							if (j > 0) sb.Append(',');
							AppendJsonString(sb, e.JackpotNames[j] ?? "");
						}
					}
					sb.Append("]}");
				}
			}
			sb.Append("]}");
			return sb.ToString();
		}

		private static GmApiResponse HandleGetCustomBoxes()
		{
			List<CustomBoxEntry> list = MallBoxHelper.GetCustomBoxesSnapshot();
			StringBuilder sb = new StringBuilder();
			sb.Append("{\"ok\":true,\"entries\":[");
			for (int i = 0; i < list.Count; i++)
			{
				CustomBoxEntry e = list[i];
				ItemPriceInfo bi = ItemDatLoader.Get(e.BoxItemID);
				ItemPriceInfo ri = ItemDatLoader.Get(e.RewardItemID);
				if (i > 0) sb.Append(',');
				sb.Append('{');
				AppendKV(sb, "boxItemId", e.BoxItemID, true);
				AppendKVStr(sb, "boxName", (bi != null && !string.IsNullOrEmpty(bi.Name)) ? bi.Name.Trim() : "", false);
				AppendKVStr(sb, "mode", e.Mode ?? "fixed", false);
				AppendKV(sb, "rewardItemId", e.RewardItemID, false);
				AppendKVStr(sb, "rewardName", (ri != null && !string.IsNullOrEmpty(ri.Name)) ? ri.Name.Trim() : "", false);
				AppendKV(sb, "qty", e.Qty, false);
				AppendKV(sb, "weight", e.Weight, false);
				sb.Append('}');
			}
			sb.Append("]}");
			return GmApiResponse.Ok(sb.ToString());
		}

		private static GmApiResponse HandleSaveCustomBoxes(string bodyJson)
		{
			Dictionary<string, object> obj = ParseJsonObject(bodyJson);
			if (obj == null) return GmApiResponse.Error(400, "JSON 格式錯誤");

			List<object> rawEntries = GetArray(obj, "entries");
			List<CustomBoxEntry> entries = new List<CustomBoxEntry>();
			if (rawEntries != null)
			{
				for (int i = 0; i < rawEntries.Count; i++)
				{
					Dictionary<string, object> row = rawEntries[i] as Dictionary<string, object>;
					if (row == null) continue;
					ushort boxId = GetUShort(row, "boxItemId", 0);
					ushort rewardId = GetUShort(row, "rewardItemId", 0);
					if (boxId == 0 || rewardId == 0) continue;
					string mode = GetString(row, "mode", "fixed").Trim().ToLowerInvariant();
					if (mode != "fixed" && mode != "random") mode = "fixed";
					byte qty = (byte)ClampInt(GetInt(row, "qty", 1), 1, 255);
					int weight = Math.Max(0, GetInt(row, "weight", mode == "random" ? 100 : 0));
					entries.Add(new CustomBoxEntry
					{
						BoxItemID = boxId,
						Mode = mode,
						RewardItemID = rewardId,
						Qty = qty,
						Weight = weight
					});
				}
			}

			string csvPath = GetString(obj, "csvPath", null);
			if (!MallBoxHelper.SaveAndReloadCustomBoxes(entries, csvPath))
			{
				return GmApiResponse.Error(500, "寫入並重載 custom_boxes.csv 失敗");
			}

			return GmApiResponse.Ok("{\"ok\":true,\"count\":" + entries.Count + "}");
		}

		// =========================================================================
		// Helpers: Online Player, DB Lookup, Save
		// =========================================================================

		private sealed class UserBrief
		{
			public uint UserID;
			public string Username;
			public int IM;
		}

		private static Dictionary<uint, UserBrief> LoadUserMapByChar(UserDataBase udb)
		{
			Dictionary<uint, UserBrief> map = new Dictionary<uint, UserBrief>();
			if (udb == null) return map;
			try
			{
				string sql = string.Format("SELECT {0}, {1}, {2}, {3}, {4} FROM {5}",
					udb.DataBaseID_Ref, udb.Username_Ref, udb.IM_Ref, udb.CharacterID1_Ref, udb.CharacterID2_Ref, udb.TableName);
				DataTable dt = udb.GetDataTable(sql);
				if (dt != null && dt.Rows.Count > 0)
				{
					for (int i = 0; i < dt.Rows.Count; i++)
					{
						DataRow row = dt.Rows[i];
						uint uid = ReadUInt(row, udb.DataBaseID_Ref);
						string uname = ReadStr(row, udb.Username_Ref);
						int im = ReadInt(row, udb.IM_Ref);
						uint c1 = ReadUInt(row, udb.CharacterID1_Ref);
						uint c2 = ReadUInt(row, udb.CharacterID2_Ref);
						UserBrief ub = new UserBrief { UserID = uid, Username = uname, IM = im };
						if (c1 > 0u && !map.ContainsKey(c1)) map[c1] = ub;
						if (c2 > 0u && !map.ContainsKey(c2)) map[c2] = ub;
					}
				}
			}
			catch
			{
			}
			return map;
		}

		private static GmApiResponse RequireOnlinePlayer(Dictionary<string, object> obj, out Player player)
		{
			player = null;
			uint charId = GetUInt(obj, "charId", 0u);
			if (charId == 0)
			{
				return GmApiResponse.Error(400, "請提供有效的 charId");
			}
			CharacterDataBase cdb = global::System.cGlobal.gCharacterDataBase;
			if (cdb == null)
			{
				return GmApiResponse.Error(500, "CharacterDataBase 尚未初始化");
			}
			player = GetOnlinePlayerSafe(cdb, charId);
			if (player == null)
			{
				return GmApiResponse.Error(400, "角色目前不在線上（charId=" + charId + "），此操作需要線上角色");
			}
			return null;
		}

		private static Player GetOnlinePlayerSafe(CharacterDataBase cdb, uint charId)
		{
			if (cdb == null || charId == 0) return null;
			try
			{
				Player p = cdb.GetOnlinePlayer(charId);
				if (p != null && !IsDisconnectedSafe(p))
				{
					return p;
				}
			}
			catch
			{
			}
			return null;
		}

		private static bool IsDisconnectedSafe(Player p)
		{
			if (p == null) return true;
			try { return p.isDisconnected(); }
			catch { return false; }
		}

		private static ushort GetPlayerMapId(Player p)
		{
			if (p == null) return 0;
			if (p.CurMap != null && p.CurMap.MapID > 0u && p.CurMap.MapID <= ushort.MaxValue)
			{
				return (ushort)p.CurMap.MapID;
			}
			return p.LoginMap;
		}

		private static void SavePlayerSafe(Player p)
		{
			if (p == null || p.CharID == 0) return;
			try
			{
				if (Player.OnPlayerDirty != null)
				{
					Player.OnPlayerDirty(p.CharID, p);
				}
				else if (global::System.cGlobal.gCharacterDataBase != null)
				{
					global::System.cGlobal.gCharacterDataBase.WritePlayer(p.CharID, p);
				}
			}
			catch
			{
			}
		}

		private static uint ReadUInt(DataRow row, string col)
		{
			if (row == null || !row.Table.Columns.Contains(col) || row[col] == DBNull.Value) return 0u;
			uint v;
			return uint.TryParse(row[col].ToString().Trim(), out v) ? v : 0u;
		}

		private static int ReadInt(DataRow row, string col)
		{
			if (row == null || !row.Table.Columns.Contains(col) || row[col] == DBNull.Value) return 0;
			int v;
			return int.TryParse(row[col].ToString().Trim(), out v) ? v : 0;
		}

		private static string ReadStr(DataRow row, string col)
		{
			if (row == null || !row.Table.Columns.Contains(col) || row[col] == DBNull.Value) return "";
			return row[col].ToString();
		}

		private static int ClampInt(int val, int min, int max)
		{
			if (val < min) return min;
			if (val > max) return max;
			return val;
		}

		// =========================================================================
		// 7. Wiki Encyclopedia (Items & Quests from docs/data, C# 5)
		// =========================================================================

		private sealed class WikiItemEntry
		{
			public int Id;
			public int Cat;
			public string Category;
			public string Sub;
			public string Name;
			public int Type;
			public int Lv;
			public int Rank;
			public int ReqLv;
			public bool PetGear;
			public int Wear;
			public int Buy;
			public string Stats;
			public string Desc;
			public string SetBonus;
			public string PlusVariants;
			public string Sources;
			public string SearchText;
		}

		private sealed class WikiQuestWaypoint
		{
			public ushort MapId;
			public string MapName;
			public ushort EvId;
			public string Kind;
			public string Label;
			public ushort X;
			public ushort Y;
		}

		private sealed class WikiQuestEntry
		{
			public int Part;
			public string Region;
			public string Major;
			public string Sub;
			public int Order;
			public bool IsMisc;
			public int MarkId;
			public ushort[] MarkIds;
			public int ProgressMarkId;
			public int DoneMarkId;
			public int CompanionNpcId;
			public int BitIndex;
			public string Title;
			public string Desc;
			public string PrimaryMap;
			public int PrimaryMapId;
			public int X;
			public int Y;
			public List<WikiQuestWaypoint> Waypoints;
			public string Npcs;
			public string Requirements;
			public string Rewards;
			public string Battles;
			public string WarpsTo;
			public string Companions;
			public string SearchText;
			public ushort[] PrereqMarkIds;
			public string[] PrereqMarkTitles;
			public string PrereqText;
		}

		private sealed class WikiPartnerStep
		{
			public int Step;
			public string Stage;
			public string StageLabel;
			public int MarkId;
			public int CompanionNpcId;
			public ushort[] PrereqMarkIds;
			public string[] PrereqMarkTitles;
			public string PrereqText;
			public WikiQuestEntry Quest;
		}

		private sealed class WikiPartnerGroup
		{
			public string Id;
			public string Name;
			public int NpcId;
			public int RebornNpcId;
			public List<WikiPartnerStep> Steps;
		}

		private static readonly object _wikiCacheLock = new object();
		private static string _wikiCachedDir;
		private static List<WikiItemEntry> _wikiItemsCache;
		private static List<WikiQuestEntry> _wikiQuestsCache;
		private static List<WikiPartnerGroup> _wikiPartnersCache;

		public static string ResolveDocsDataDir()
		{
			string cwd = Environment.CurrentDirectory ?? "";
			string baseDir = AppDomain.CurrentDomain.BaseDirectory ?? "";
			string[] candidates = new string[]
			{
				Path.Combine(Path.Combine(cwd, "data"), "docs_data"),
				Path.Combine(Path.Combine(baseDir, "data"), "docs_data"),
				Path.Combine(cwd, Path.Combine("..", Path.Combine("docs", "data"))),
				Path.Combine(cwd, Path.Combine("..", Path.Combine("..", Path.Combine("docs", "data")))),
				Path.Combine(baseDir, Path.Combine("..", Path.Combine("docs", "data"))),
				Path.Combine(baseDir, Path.Combine("..", Path.Combine("..", Path.Combine("docs", "data")))),
				Path.Combine(cwd, Path.Combine("docs", "data")),
				Path.Combine(baseDir, Path.Combine("docs", "data"))
			};

			for (int i = 0; i < candidates.Length; i++)
			{
				try
				{
					if (string.IsNullOrEmpty(candidates[i])) continue;
					string full = Path.GetFullPath(candidates[i]);
					if (Directory.Exists(full))
					{
						if (File.Exists(Path.Combine(full, "items_01_equipment.json")) ||
							File.Exists(Path.Combine(full, "quests_part1_starter_north.json")))
						{
							return full;
						}
					}
				}
				catch
				{
				}
			}
			return null;
		}

		private static bool EnsureWikiCacheLoaded(out string docsDir)
		{
			docsDir = ResolveDocsDataDir();
			if (string.IsNullOrEmpty(docsDir))
			{
				return false;
			}
			lock (_wikiCacheLock)
			{
				if (_wikiItemsCache != null && _wikiQuestsCache != null &&
					string.Equals(_wikiCachedDir, docsDir, StringComparison.OrdinalIgnoreCase))
				{
					return true;
				}
				_wikiItemsCache = LoadWikiItemsFromDir(docsDir);
				_wikiQuestsCache = LoadWikiQuestsFromDir(docsDir);
				_wikiPartnersCache = LoadWikiPartnersFromDir(docsDir, _wikiQuestsCache);
				_wikiCachedDir = docsDir;
				return true;
			}
		}

		private static List<WikiItemEntry> LoadWikiItemsFromDir(string docsDir)
		{
			List<WikiItemEntry> list = new List<WikiItemEntry>();
			string[] files = new string[]
			{
				"items_01_equipment.json",
				"items_02_materials.json",
				"items_03_crafting_furniture.json",
				"items_04_consumables_vehicles.json",
				"items_05_mall_playground.json",
				"items_06_gems_enhance.json"
			};
			for (int idx = 0; idx < files.Length; idx++)
			{
				int catNum = idx + 1;
				string fp = Path.Combine(docsDir, files[idx]);
				if (!File.Exists(fp)) continue;
				try
				{
					string json = File.ReadAllText(fp, Encoding.UTF8);
					Dictionary<string, object> root = ParseJsonObject(json);
					if (root == null) continue;
					string catName = GetString(root, "category", "分類 " + catNum);
					List<object> itemsArr = GetArray(root, "items");
					if (itemsArr == null) continue;
					for (int i = 0; i < itemsArr.Count; i++)
					{
						Dictionary<string, object> obj = itemsArr[i] as Dictionary<string, object>;
						if (obj == null) continue;
						WikiItemEntry e = new WikiItemEntry();
						e.Id = GetInt(obj, "id", 0);
						e.Cat = catNum;
						e.Category = catName;
						e.Sub = GetString(obj, "sub", "");
						e.Name = GetString(obj, "name", "");
						e.Type = GetInt(obj, "type", 0);
						e.Lv = GetInt(obj, "lv", 0);
						e.Rank = GetInt(obj, "rank", 0);
						e.ReqLv = GetInt(obj, "reqLv", 0);
						e.PetGear = GetBool(obj, "petGear", false);
						e.Wear = GetInt(obj, "wear", 0);
						e.Buy = GetInt(obj, "buy", 0);
						e.Stats = GetString(obj, "stats", "");
						e.Desc = GetString(obj, "desc", "");
						string setSummary = (e.Id > 0 && e.Id <= ushort.MaxValue) ? Game.Code.EquipmentSetHelper.GetSetSummaryForItem((ushort)e.Id) : "";
						e.SetBonus = setSummary;
						if (!string.IsNullOrEmpty(setSummary))
						{
							e.Desc = string.IsNullOrEmpty(e.Desc) ? setSummary : (e.Desc + " ｜ " + setSummary);
						}
						e.PlusVariants = GetString(obj, "plusVariants", "");
						e.Sources = BuildWikiItemSources(obj);
						e.SearchText = e.Id.ToString(global::System.Globalization.CultureInfo.InvariantCulture) + " " +
							(e.Name ?? "") + " " + (e.Stats ?? "") + " " + (e.Desc ?? "") + " " +
							(e.SetBonus ?? "") + " " + (e.PlusVariants ?? "") + " " + (e.Sources ?? "");
						list.Add(e);
					}
				}
				catch
				{
				}
			}
			return list;
		}

		private static string BuildWikiItemSources(Dictionary<string, object> obj)
		{
			List<string> parts = new List<string>();
			object mallObj;
			if (obj.TryGetValue("mall", out mallObj))
			{
				Dictionary<string, object> md = mallObj as Dictionary<string, object>;
				if (md != null)
				{
					parts.Add("商城 " + GetInt(md, "costIM", 0) + " IM (x" + GetInt(md, "qty", 1) + ")");
				}
			}
			if (GetBool(obj, "ac80", false)) parts.Add("便利商店");

			string shops = JoinJsonStringArray(GetArray(obj, "shops"), "、", 4);
			if (!string.IsNullOrEmpty(shops)) parts.Add("商店：" + shops);

			string arcade = JoinJsonStringArray(GetArray(obj, "arcade"), "、", 4);
			if (!string.IsNullOrEmpty(arcade)) parts.Add("遊樂場：" + arcade);

			string boxes = JoinJsonStringArray(GetArray(obj, "boxes"), "、", 4);
			if (!string.IsNullOrEmpty(boxes)) parts.Add("福袋／禮盒：" + boxes);

			if (GetBool(obj, "partnerWpn", false)) parts.Add("夥伴預設專武");

			string gather = JoinJsonStringArray(GetArray(obj, "gather"), "、", 4);
			if (!string.IsNullOrEmpty(gather)) parts.Add("採集：" + gather);

			object craftObj;
			if (obj.TryGetValue("craft", out craftObj))
			{
				Dictionary<string, object> cd = craftObj as Dictionary<string, object>;
				if (cd != null)
				{
					string tool = GetString(cd, "tool", "");
					string mats = JoinJsonStringArray(GetArray(cd, "mats"), "+", 6);
					parts.Add("製作(" + tool + ")：" + mats);
				}
			}

			if (GetBool(obj, "alchemy", false)) parts.Add("煉金合成");

			string drops = JoinJsonStringArray(GetArray(obj, "drops"), "、", 4);
			if (!string.IsNullOrEmpty(drops)) parts.Add("掉落：" + drops);

			string quests = JoinJsonStringArray(GetArray(obj, "quests"), "、", 4);
			if (!string.IsNullOrEmpty(quests)) parts.Add("任務：" + quests);

			return parts.Count > 0 ? string.Join("；", parts.ToArray()) : "商城／禮盒／系統道具";
		}

		private static List<WikiQuestEntry> LoadWikiQuestsFromDir(string docsDir)
		{
			List<WikiQuestEntry> list = new List<WikiQuestEntry>();
			string[] files = new string[]
			{
				"quests_part1_starter_north.json",
				"quests_part2_south_sea.json",
				"quests_part3_world_dungeons.json",
				"quests_part4_companions_reborn.json"
			};
			for (int idx = 0; idx < files.Length; idx++)
			{
				int partNum = idx + 1;
				string fp = Path.Combine(docsDir, files[idx]);
				if (!File.Exists(fp)) continue;
				try
				{
					string json = File.ReadAllText(fp, Encoding.UTF8);
					Dictionary<string, object> root = ParseJsonObject(json);
					if (root == null) continue;
					string region = GetString(root, "region", "分區 " + partNum);

					List<object> qArr = GetArray(root, "quests");
					if (qArr != null)
					{
						for (int i = 0; i < qArr.Count; i++)
						{
							Dictionary<string, object> obj = qArr[i] as Dictionary<string, object>;
							if (obj == null) continue;
							WikiQuestEntry qe = ParseWikiQuestObject(partNum, region, obj);
							if (qe != null) list.Add(qe);
						}
					}

					List<object> cjArr = GetArray(root, "companionJoins");
					if (cjArr != null)
					{
						for (int i = 0; i < cjArr.Count; i++)
						{
							Dictionary<string, object> obj = cjArr[i] as Dictionary<string, object>;
							if (obj == null) continue;
							WikiQuestEntry qe = ParseWikiCompanionJoin(partNum, region, obj);
							if (qe != null) list.Add(qe);
						}
					}
				}
				catch
				{
				}
			}
			list.Sort(delegate(WikiQuestEntry a, WikiQuestEntry b)
			{
				int cmp = a.Order.CompareTo(b.Order);
				if (cmp != 0) return cmp;
				cmp = a.PrimaryMapId.CompareTo(b.PrimaryMapId);
				if (cmp != 0) return cmp;
				return a.MarkId.CompareTo(b.MarkId);
			});
			return list;
		}

		private static void ParsePrereqMarksArray(List<object> arr, out ushort[] ids, out string[] titles)
		{
			List<ushort> idList = new List<ushort>();
			List<string> titleList = new List<string>();
			if (arr != null)
			{
				for (int i = 0; i < arr.Count; i++)
				{
					Dictionary<string, object> o = arr[i] as Dictionary<string, object>;
					if (o == null) continue;
					int mid = GetInt(o, "markId", 0);
					if (mid <= 0 || mid > 65535) continue;
					string title = GetString(o, "title", "");
					idList.Add((ushort)mid);
					titleList.Add(title);
				}
			}
			ids = idList.ToArray();
			titles = titleList.ToArray();
		}

		private static List<WikiPartnerGroup> LoadWikiPartnersFromDir(string docsDir, List<WikiQuestEntry> quests)
		{
			List<WikiPartnerGroup> result = new List<WikiPartnerGroup>();
			string fp = Path.Combine(docsDir, "partner_quests.json");
			if (!File.Exists(fp) || quests == null) return result;

			Dictionary<int, WikiQuestEntry> byMark = new Dictionary<int, WikiQuestEntry>();
			Dictionary<int, WikiQuestEntry> byCompNpc = new Dictionary<int, WikiQuestEntry>();
			// Pass 1: register primary MarkId for real quests only (CompanionNpcId == 0)
			for (int i = 0; i < quests.Count; i++)
			{
				WikiQuestEntry q = quests[i];
				if (q == null) continue;
				if (q.CompanionNpcId == 0 && q.MarkId > 0 && !byMark.ContainsKey(q.MarkId))
				{
					byMark[q.MarkId] = q;
				}
			}
			// Pass 2: register secondary MarkIds for real quests only, and CompanionNpcId for synthetic join entries
			for (int i = 0; i < quests.Count; i++)
			{
				WikiQuestEntry q = quests[i];
				if (q == null) continue;
				if (q.CompanionNpcId == 0)
				{
					if (q.MarkIds != null)
					{
						for (int m = 0; m < q.MarkIds.Length; m++)
						{
							int mk = q.MarkIds[m];
							if (mk > 0 && !byMark.ContainsKey(mk))
							{
								byMark[mk] = q;
							}
						}
					}
				}
				else if (!byCompNpc.ContainsKey(q.CompanionNpcId))
				{
					byCompNpc[q.CompanionNpcId] = q;
				}
			}

			try
			{
				string json = File.ReadAllText(fp, Encoding.UTF8);
				Dictionary<string, object> root = ParseJsonObject(json);
				if (root == null) return result;

				Dictionary<string, object> qpDict = root.ContainsKey("questPrereqs") ? (root["questPrereqs"] as Dictionary<string, object>) : null;
				if (qpDict != null)
				{
					foreach (KeyValuePair<string, object> kv in qpDict)
					{
						int mkId;
						if (!int.TryParse(kv.Key, out mkId) || mkId <= 0) continue;
						Dictionary<string, object> qpObj = kv.Value as Dictionary<string, object>;
						if (qpObj == null) continue;
						WikiQuestEntry qe;
						if (!byMark.TryGetValue(mkId, out qe) || qe == null) continue;
						ushort[] pIds;
						string[] pTitles;
						ParsePrereqMarksArray(GetArray(qpObj, "prereqMarks"), out pIds, out pTitles);
						qe.PrereqMarkIds = pIds;
						qe.PrereqMarkTitles = pTitles;
						qe.PrereqText = GetString(qpObj, "prereqText", "");
					}
				}

				List<object> pArr = GetArray(root, "partners");
				if (pArr != null)
				{
					for (int i = 0; i < pArr.Count; i++)
					{
						Dictionary<string, object> po = pArr[i] as Dictionary<string, object>;
						if (po == null) continue;
						WikiPartnerGroup grp = new WikiPartnerGroup();
						grp.Id = GetString(po, "id", "");
						grp.Name = GetString(po, "name", "");
						grp.NpcId = GetInt(po, "npcId", 0);
						grp.RebornNpcId = GetInt(po, "rebornNpcId", 0);
						grp.Steps = new List<WikiPartnerStep>();

						List<object> stArr = GetArray(po, "steps");
						if (stArr != null)
						{
							for (int s = 0; s < stArr.Count; s++)
							{
								Dictionary<string, object> so = stArr[s] as Dictionary<string, object>;
								if (so == null) continue;
								int markId = GetInt(so, "markId", 0);
								int compNpcId = GetInt(so, "companionNpcId", 0);
								WikiQuestEntry linked = null;
								if (markId > 0)
								{
									byMark.TryGetValue(markId, out linked);
								}
								if (linked == null && compNpcId > 0)
								{
									byCompNpc.TryGetValue(compNpcId, out linked);
								}
								if (linked == null) continue;

								WikiPartnerStep st = new WikiPartnerStep();
								st.Step = GetInt(so, "step", grp.Steps.Count + 1);
								st.Stage = GetString(so, "stage", "story");
								st.StageLabel = GetString(so, "stageLabel", "② 劇情／好感");
								st.MarkId = markId;
								st.CompanionNpcId = compNpcId;
								ushort[] spIds;
								string[] spTitles;
								ParsePrereqMarksArray(GetArray(so, "prereqMarks"), out spIds, out spTitles);
								st.PrereqMarkIds = spIds;
								st.PrereqMarkTitles = spTitles;
								st.PrereqText = GetString(so, "prereqText", "");
								st.Quest = linked;
								grp.Steps.Add(st);
							}
						}
						if (!string.IsNullOrEmpty(grp.Id) && grp.Steps.Count > 0)
						{
							result.Add(grp);
						}
					}
				}
			}
			catch
			{
			}
			return result;
		}

		private static ushort[] ParseUShortArray(List<object> arr, int fallbackMarkId)
		{
			List<ushort> ids = new List<ushort>();
			if (arr != null)
			{
				for (int i = 0; i < arr.Count; i++)
				{
					if (arr[i] == null) continue;
					int v;
					if (int.TryParse(arr[i].ToString(), out v) && v > 0 && v <= 65535)
					{
						ushort uv = (ushort)v;
						if (!ids.Contains(uv)) ids.Add(uv);
					}
				}
			}
			if (ids.Count == 0 && fallbackMarkId > 0 && fallbackMarkId <= 65535)
			{
				ids.Add((ushort)fallbackMarkId);
			}
			return ids.ToArray();
		}

		private static string JoinMarkIdsForSearch(ushort[] markIds)
		{
			if (markIds == null || markIds.Length == 0) return "";
			StringBuilder sb = new StringBuilder();
			for (int i = 0; i < markIds.Length; i++)
			{
				if (i > 0) sb.Append(' ');
				sb.Append(markIds[i].ToString(CultureInfo.InvariantCulture));
			}
			return sb.ToString();
		}

		private static void NormalizeSourceCoords(string kind, int rawX, int rawY, out ushort px, out ushort py)
		{
			if (rawX <= 0 && rawY <= 0)
			{
				px = 0;
				py = 0;
				return;
			}
			if (string.Equals(kind, "door", StringComparison.OrdinalIgnoreCase) && rawX < 400 && rawY < 400)
			{
				px = (ushort)Math.Min(65535, Math.Max(0, rawX * 20));
				py = (ushort)Math.Min(65535, Math.Max(0, rawY * 20));
				return;
			}
			px = (ushort)Math.Min(65535, Math.Max(0, rawX));
			py = (ushort)Math.Min(65535, Math.Max(0, rawY));
		}

		private static bool CompareFlagOp(int actual, int op, int target)
		{
			switch (op)
			{
				case 0: return actual == target;
				case 1: return actual < target;
				case 2: return actual > target;
				case 3: return actual <= target;
				case 4: return actual >= target;
				case 5: return actual == target;
				case 6: return actual != target;
				default: return false;
			}
		}

		private static int GetOwnedItemCount(Dictionary<ushort, int> ownedItems, ushort itemId)
		{
			if (ownedItems == null || itemId == 0) return 0;
			int v;
			return ownedItems.TryGetValue(itemId, out v) ? v : 0;
		}

		private static bool EvaluateBranchConditions(
			QuestEventEngine.EvBranch br,
			Dictionary<ushort, int> questFlags,
			Dictionary<ushort, int> ownedItems,
			HashSet<ushort> questMarkSet,
			out int matchedQuestConds,
			out bool matchedPositiveQuestCond)
		{
			matchedQuestConds = 0;
			matchedPositiveQuestCond = false;
			if (br == null || br.Conditions == null) return true;

			for (int cIdx = 0; cIdx < br.Conditions.Count; cIdx++)
			{
				EvSub cond = br.Conditions[cIdx];
				if (cond == null || cond.words == null || cond.words.Length < 4) continue;
				ushort w0 = cond.words[0];
				ushort w1 = cond.words[1];
				ushort w2 = cond.words[2];
				ushort w3 = cond.words[3];

				if (w0 == 1 && w1 == 1 && w2 >= 10000)
				{
					int op = w3 & 0xFF;
					int target = (w3 >> 8) & 0xFF;
					int count = GetOwnedItemCount(ownedItems, w2);
					bool itemOk = (op == 0) ? (count > 0) : CompareFlagOp(count, op, target);
					if (!itemOk) return false;
					continue;
				}

				if (w0 < 1000) continue;
				if (w1 != 1 && w1 != 2 && w1 != 5) continue;

				int curVal = GetFlagValue(questFlags, w0);
				bool ok;
				if (w1 == 2)
				{
					ok = (curVal == 0);
				}
				else
				{
					int op = w3 & 0xFF;
					int target = (w3 >> 8) & 0xFF;
					if ((op == 1 || op == 3) && target > 0 && curVal == 0)
					{
						ok = false;
					}
					else
					{
						ok = CompareFlagOp(curVal, op, target);
					}
				}
				if (!ok) return false;
				if (questMarkSet.Contains(w0))
				{
					matchedQuestConds++;
					if (curVal > 0) matchedPositiveQuestCond = true;
				}
			}
			return true;
		}

		private static void InspectBranchFlagMutations(
			QuestEventEngine.EvBranch br,
			HashSet<ushort> questMarkSet,
			ushort startMarkId,
			out bool modifiesQuestFlag,
			out bool setsStartMark)
		{
			modifiesQuestFlag = false;
			setsStartMark = false;
			if (br == null || br.Actions == null) return;
			for (int aIdx = 0; aIdx < br.Actions.Count; aIdx++)
			{
				EvSubSub ss = br.Actions[aIdx];
				if (ss != null && ss.dialogPtr == 5 && questMarkSet.Contains(ss.d1))
				{
					modifiesQuestFlag = true;
					if (startMarkId > 0 && ss.d1 == startMarkId && ss.d2 != 2)
					{
						setsStartMark = true;
					}
				}
			}
		}

		private static bool IsCaveOrDungeonMap(ushort mapId, string mapName)
		{
			string name = !string.IsNullOrEmpty(mapName) ? mapName : SceneDataLoader.GetName(mapId);
			if (string.IsNullOrEmpty(name)) return false;
			string[] keywords = new string[]
			{
				"山洞", "密道", "秘道", "地道", "洞窟", "洞穴",
				"迷宮", "地下", "水道", "墓穴", "遺跡", "巢穴",
				"的窩", "深處", "地底"
			};
			for (int i = 0; i < keywords.Length; i++)
			{
				if (name.IndexOf(keywords[i], StringComparison.Ordinal) >= 0)
				{
					return true;
				}
			}
			return false;
		}

		private static bool TryResolveOutsideEntrance(
			ushort indoorMapId,
			out ushort outMapId,
			out string outMapName,
			out ushort outX,
			out ushort outY,
			out string outLabel)
		{
			outMapId = 0;
			outMapName = "";
			outX = 0;
			outY = 0;
			outLabel = "";
			if (indoorMapId == 0 || !EveWarpLoader.Loaded) return false;

			Queue<KeyValuePair<ushort, int>> queue = new Queue<KeyValuePair<ushort, int>>();
			HashSet<ushort> visited = new HashSet<ushort>();
			visited.Add(indoorMapId);
			queue.Enqueue(new KeyValuePair<ushort, int>(indoorMapId, 0));

			bool hasFallback = false;
			ushort fbMapId = 0;
			string fbMapName = "";
			string fbLabel = "";
			int foundDepth = -1;

			while (queue.Count > 0)
			{
				KeyValuePair<ushort, int> cur = queue.Dequeue();
				if (foundDepth >= 0 && cur.Value > foundDepth) break;

				List<KeyValuePair<ushort, ushort>> incoming = EveWarpLoader.GetIncomingWarps(cur.Key);
				if (incoming == null) continue;
				for (int i = 0; i < incoming.Count; i++)
				{
					ushort srcMap = incoming[i].Key;
					ushort clickId = incoming[i].Value;
					if (srcMap == 0 || visited.Contains(srcMap)) continue;

					string srcName = SceneDataLoader.GetName(srcMap) ?? "";
					if (srcMap >= 12000 && !IsCaveOrDungeonMap(srcMap, srcName))
					{
						EvNpc door = EveEventLoader.GetDoor(srcMap, clickId);
						long px = (door != null) ? ((long)door.x * 20L) : 0L;
						long py = (door != null) ? ((long)door.y * 20L) : 0L;
						if (px <= 40L && py <= 40L)
						{
							// Many cave entrances (e.g. 60003 door #5) use dummy tile (1,1) in eve.Emg.
							// Prefer the return warp from cur.Key back to srcMap for exact landing pixels.
							for (ushort wc = 1; wc <= 40; wc++)
							{
								WarpData retW = EveWarpLoader.GetWarp(cur.Key, wc);
								if (retW != null && retW.DstMap == srcMap && (retW.DstX_Axis > 40 || retW.DstY_Axis > 40))
								{
									px = retW.DstX_Axis;
									py = retW.DstY_Axis;
									break;
								}
							}
						}
						if (px < 0L) px = 0L;
						if (px > 65535L) px = 65535L;
						if (py < 0L) py = 0L;
						if (py > 65535L) py = 65535L;
						string displayName = !string.IsNullOrEmpty(srcName) ? (srcName + "(" + srcMap + ")") : ("#" + srcMap);
						string label = "入口・門點#" + clickId;
						if (px > 0 || py > 0)
						{
							outMapId = srcMap;
							outMapName = displayName;
							outX = (ushort)px;
							outY = (ushort)py;
							outLabel = label;
							return true;
						}
						if (!hasFallback)
						{
							hasFallback = true;
							fbMapId = srcMap;
							fbMapName = displayName;
							fbLabel = label;
							foundDepth = cur.Value;
						}
					}
					else if (cur.Value + 1 < 5)
					{
						visited.Add(srcMap);
						queue.Enqueue(new KeyValuePair<ushort, int>(srcMap, cur.Value + 1));
					}
				}
			}

			if (hasFallback)
			{
				outMapId = fbMapId;
				outMapName = fbMapName;
				outX = 0;
				outY = 0;
				outLabel = fbLabel;
				return true;
			}
			return false;
		}

		private static void ResolveNextQuestWaypoint(
			WikiQuestEntry qe,
			string status,
			bool hasChar,
			Dictionary<ushort, int> questFlags,
			Dictionary<ushort, int> ownedItems,
			out ushort nextMapId,
			out string nextMap,
			out ushort nextX,
			out ushort nextY,
			out string nextLabel,
			out int nextStepIdx)
		{
			nextMapId = (ushort)(qe.PrimaryMapId > 0 && qe.PrimaryMapId <= 65535 ? qe.PrimaryMapId : 0);
			nextMap = qe.PrimaryMap ?? "";
			nextX = (ushort)(qe.X > 0 && qe.X <= 65535 ? qe.X : 0);
			nextY = (ushort)(qe.Y > 0 && qe.Y <= 65535 ? qe.Y : 0);
			nextLabel = "";
			nextStepIdx = -1;

			if (qe.Waypoints == null || qe.Waypoints.Count == 0)
			{
				return;
			}

			// Default to the first NPC waypoint on PrimaryMapId (or first valid waypoint)
			int defaultIdx = 0;
			for (int i = 0; i < qe.Waypoints.Count; i++)
			{
				WikiQuestWaypoint w = qe.Waypoints[i];
				if (w.MapId == qe.PrimaryMapId && w.X == nextX && w.Y == nextY)
				{
					defaultIdx = i;
					break;
				}
			}
			nextStepIdx = defaultIdx;
			WikiQuestWaypoint def = qe.Waypoints[defaultIdx];
			nextMapId = def.MapId;
			nextMap = def.MapName ?? "";
			nextX = def.X;
			nextY = def.Y;
			nextLabel = def.Label ?? "";

			bool skipScoring = (!hasChar || status == "done" || qe.Waypoints.Count <= 1);
			if (!skipScoring)
			{
				HashSet<ushort> questMarkSet = new HashSet<ushort>();
				if (qe.MarkId > 0 && qe.MarkId <= 65535) questMarkSet.Add((ushort)qe.MarkId);
				if (qe.ProgressMarkId > 0 && qe.ProgressMarkId <= 65535) questMarkSet.Add((ushort)qe.ProgressMarkId);
				if (qe.DoneMarkId > 0 && qe.DoneMarkId <= 65535) questMarkSet.Add((ushort)qe.DoneMarkId);
				if (qe.MarkIds != null)
				{
					for (int m = 0; m < qe.MarkIds.Length; m++)
					{
						if (qe.MarkIds[m] > 0) questMarkSet.Add(qe.MarkIds[m]);
					}
				}
				ushort startMarkId = (ushort)(qe.ProgressMarkId > 0 && qe.ProgressMarkId <= 65535
					? qe.ProgressMarkId
					: (qe.MarkId > 0 && qe.MarkId <= 65535 ? qe.MarkId : 0));

				int bestScore = int.MinValue;
				int bestIdx = -1;

				for (int i = 0; i < qe.Waypoints.Count; i++)
			{
				WikiQuestWaypoint w = qe.Waypoints[i];
				if (w.MapId == 0 || w.EvId == 0) continue;
				EvEvent ev = null;
				try { ev = EveEventLoader.GetEvent(w.MapId, w.EvId); } catch { ev = null; }
				if (ev == null) continue;

				List<QuestEventEngine.EvBranch> branches = null;
				try { branches = QuestEventEngine.ParseBranches(ev); } catch { branches = null; }
				if (branches == null || branches.Count == 0) continue;

				int rootCount = 0;
				bool anyRootPassed = false;
				bool modifiesQuestFlag = false;
				bool setsStartMark = false;
				int bestMatchedQuestConds = 0;
				bool bestMatchedPositiveQuestCond = false;

				for (int b = 0; b < branches.Count; b++)
				{
					QuestEventEngine.EvBranch br = branches[b];
					if (br == null || br.IsChoiceBranch) continue;
					rootCount++;
					int mc;
					bool mp;
					if (!EvaluateBranchConditions(br, questFlags, ownedItems, questMarkSet, out mc, out mp))
					{
						continue;
					}
					anyRootPassed = true;
					if (mc > bestMatchedQuestConds) bestMatchedQuestConds = mc;
					if (mp) bestMatchedPositiveQuestCond = true;
					bool modFlag;
					bool setStart;
					InspectBranchFlagMutations(br, questMarkSet, startMarkId, out modFlag, out setStart);
					if (modFlag) modifiesQuestFlag = true;
					if (setStart) setsStartMark = true;
				}

				if (rootCount > 0 && !anyRootPassed) continue;

				// Include passing choice branches (e.g. Yes/No quest giver acceptance or turn-in,
				// or pure-choice sub-events on multi-ev NPCs like 11003 ev=56 結婚登記員)
				bool anyChoicePassed = false;
				for (int b = 0; b < branches.Count; b++)
				{
					QuestEventEngine.EvBranch br = branches[b];
					if (br == null || !br.IsChoiceBranch) continue;
					int mc;
					bool mp;
					if (!EvaluateBranchConditions(br, questFlags, ownedItems, questMarkSet, out mc, out mp))
					{
						continue;
					}
					anyChoicePassed = true;
					if (mc > bestMatchedQuestConds) bestMatchedQuestConds = mc;
					if (mp) bestMatchedPositiveQuestCond = true;
					bool modFlag;
					bool setStart;
					InspectBranchFlagMutations(br, questMarkSet, startMarkId, out modFlag, out setStart);
					if (modFlag) modifiesQuestFlag = true;
					if (setStart) setsStartMark = true;
				}

				if (!anyRootPassed && !anyChoicePassed) continue;

				int score = 100;
				if (status == "not_started")
				{
					if (setsStartMark) score += 1500;
					else if (modifiesQuestFlag) score += 800;
					if (bestMatchedQuestConds > 0) score += 150;
					if (w.MapId == qe.PrimaryMapId) score += 50;
				}
				else if (status == "in_progress")
				{
					if (bestMatchedPositiveQuestCond && modifiesQuestFlag) score += 1500;
					if (bestMatchedPositiveQuestCond) score += 900;
					if (modifiesQuestFlag) score += 500;
				}
				if (string.Equals(w.Kind, "npc", StringComparison.OrdinalIgnoreCase)) score += 20;
				score += 10 * Math.Min(bestMatchedQuestConds, 5);

				if (score > bestScore)
				{
					bestScore = score;
					bestIdx = i;
				}
			}

			if (bestIdx >= 0 && bestIdx < qe.Waypoints.Count)
			{
				WikiQuestWaypoint chosen = qe.Waypoints[bestIdx];
				nextStepIdx = bestIdx;
				nextMapId = chosen.MapId;
				nextMap = chosen.MapName ?? "";
				nextX = chosen.X;
				nextY = chosen.Y;
				nextLabel = chosen.Label ?? "";
			}
			}

			if ((!hasChar || status == "not_started") && nextMapId > 0 && IsCaveOrDungeonMap(nextMapId, nextMap))
			{
				ushort entMapId;
				string entMapName;
				ushort entX;
				ushort entY;
				string entLabel;
				if (TryResolveOutsideEntrance(nextMapId, out entMapId, out entMapName, out entX, out entY, out entLabel))
				{
					nextMapId = entMapId;
					nextMap = entMapName;
					nextX = entX;
					nextY = entY;
					nextLabel = entLabel;
					nextStepIdx = -1;
					for (int i = 0; i < qe.Waypoints.Count; i++)
					{
						if (qe.Waypoints[i].MapId == entMapId)
						{
							nextStepIdx = i;
							if (nextX == 0 && nextY == 0)
							{
								nextX = qe.Waypoints[i].X;
								nextY = qe.Waypoints[i].Y;
							}
							break;
						}
					}
				}
			}
		}

		private static WikiQuestEntry ParseWikiQuestObject(int partNum, string region, Dictionary<string, object> obj)
		{
			WikiQuestEntry qe = new WikiQuestEntry();
			qe.Part = partNum;
			qe.Region = region;
			qe.Major = GetString(obj, "major", "systems");
			qe.Sub = GetString(obj, "sub", "ocean_vehicle_other");
			qe.Order = GetInt(obj, "order", 999999);
			qe.IsMisc = GetBool(obj, "isMisc", false);
			qe.MarkId = GetInt(obj, "markId", 0);
			qe.MarkIds = ParseUShortArray(GetArray(obj, "markIds"), qe.MarkId);
			qe.ProgressMarkId = GetInt(obj, "progressMarkId", 0);
			qe.DoneMarkId = GetInt(obj, "doneMarkId", qe.MarkId);
			qe.CompanionNpcId = GetInt(obj, "companionNpcId", 0);
			qe.BitIndex = GetInt(obj, "bitIndex", 0);
			qe.Title = GetString(obj, "title", "");
			qe.Desc = GetString(obj, "desc", "");
			qe.PrimaryMap = GetString(obj, "primaryMap", "");
			qe.PrimaryMapId = GetInt(obj, "primaryMapId", 0);
			qe.X = GetInt(obj, "x", 0);
			qe.Y = GetInt(obj, "y", 0);
			qe.Waypoints = new List<WikiQuestWaypoint>();

			List<string> npcList = new List<string>();
			List<string> reqList = new List<string>();
			List<string> rewardList = new List<string>();
			List<string> battleList = new List<string>();
			List<string> warpList = new List<string>();
			List<string> compList = new List<string>();
			HashSet<uint> seenWp = new HashSet<uint>();

			List<object> events = GetArray(obj, "events");
			if (events != null)
			{
				for (int i = 0; i < events.Count; i++)
				{
					Dictionary<string, object> ev = events[i] as Dictionary<string, object>;
					if (ev == null) continue;
					int evMapId = GetInt(ev, "mapId", 0);
					int evId = GetInt(ev, "evId", 0);
					string evMap = GetString(ev, "map", "");
					List<object> sources = GetArray(ev, "sources");

					WikiQuestWaypoint bestWp = null;
					bool bestIsNpc = false;
					if (sources != null)
					{
						for (int s = 0; s < sources.Count; s++)
						{
							Dictionary<string, object> so = sources[s] as Dictionary<string, object>;
							if (so == null) continue;
							string skind = GetString(so, "kind", "npc");
							int rawSx = GetInt(so, "x", 0);
							int rawSy = GetInt(so, "y", 0);
							ushort sx;
							ushort sy;
							NormalizeSourceCoords(skind, rawSx, rawSy, out sx, out sy);
							string sname = GetString(so, "name", "");
							int npcId = GetInt(so, "npcId", 0);

							bool isNpc = string.Equals(skind, "npc", StringComparison.OrdinalIgnoreCase);
							if (evMapId > 0 && evMapId <= 65535 && (sx > 0 || sy > 0))
							{
								if (bestWp == null || (!bestIsNpc && isNpc))
								{
									WikiQuestWaypoint cand = new WikiQuestWaypoint();
									cand.MapId = (ushort)evMapId;
									cand.MapName = evMap;
									cand.EvId = (ushort)(evId > 0 && evId <= 65535 ? evId : 0);
									cand.Kind = skind;
									cand.Label = sname;
									cand.X = sx;
									cand.Y = sy;
									bestWp = cand;
									bestIsNpc = isNpc;
								}
							}

							string label = evMap + "・" + sname;
							if (npcId > 0) label += "(NpcID:" + npcId + ", " + sx + "," + sy + ")";
							else label += "(" + sx + "," + sy + ")";
							AddUniqueLimited(npcList, label, 6);
						}
					}

					if (bestWp != null)
					{
						uint wpKey = ((uint)bestWp.MapId << 16) | (uint)bestWp.EvId;
						if (bestWp.EvId == 0 || seenWp.Add(wpKey))
						{
							qe.Waypoints.Add(bestWp);
						}
					}

					CollectUniqueStrings(GetArray(ev, "reqItems"), reqList, "持有：", 8);
					CollectUniqueStrings(GetArray(ev, "takeItems"), reqList, "繳交：", 8);
					CollectUniqueStrings(GetArray(ev, "giveItems"), rewardList, "", 10);
					CollectUniqueStrings(GetArray(ev, "skills"), rewardList, "技能：", 6);
					CollectUniqueStrings(GetArray(ev, "battles"), battleList, "", 6);
					CollectUniqueStrings(GetArray(ev, "warpsTo"), warpList, "", 6);
					CollectUniqueStrings(GetArray(ev, "companions"), compList, "", 6);
				}
			}

			// Recompute qe.X/qe.Y from pixel-normalized waypoints (prefer NPC on PrimaryMapId -> door*20 on PrimaryMapId -> any valid waypoint)
			WikiQuestWaypoint chosenPrimary = null;
			for (int i = 0; i < qe.Waypoints.Count; i++)
			{
				WikiQuestWaypoint w = qe.Waypoints[i];
				if (w.MapId == qe.PrimaryMapId && string.Equals(w.Kind, "npc", StringComparison.OrdinalIgnoreCase) && (w.X > 0 || w.Y > 0))
				{
					chosenPrimary = w;
					break;
				}
			}
			if (chosenPrimary == null)
			{
				for (int i = 0; i < qe.Waypoints.Count; i++)
				{
					WikiQuestWaypoint w = qe.Waypoints[i];
					if (w.MapId == qe.PrimaryMapId && (w.X > 0 || w.Y > 0))
					{
						chosenPrimary = w;
						break;
					}
				}
			}
			if (chosenPrimary == null)
			{
				for (int i = 0; i < qe.Waypoints.Count; i++)
				{
					WikiQuestWaypoint w = qe.Waypoints[i];
					if (w.X > 0 || w.Y > 0)
					{
						chosenPrimary = w;
						if (qe.PrimaryMapId == 0)
						{
							qe.PrimaryMapId = w.MapId;
							qe.PrimaryMap = w.MapName;
						}
						break;
					}
				}
			}
			if (chosenPrimary != null)
			{
				qe.X = chosenPrimary.X;
				qe.Y = chosenPrimary.Y;
			}

			qe.Npcs = string.Join("；", npcList.ToArray());
			qe.Requirements = string.Join("；", reqList.ToArray());
			qe.Rewards = string.Join("、", rewardList.ToArray());
			qe.Battles = string.Join("、", battleList.ToArray());
			qe.WarpsTo = string.Join("、", warpList.ToArray());
			qe.Companions = string.Join("、", compList.ToArray());
			qe.SearchText = JoinMarkIdsForSearch(qe.MarkIds) + " " +
				qe.MarkId.ToString(CultureInfo.InvariantCulture) + " " +
				qe.PrimaryMapId.ToString(CultureInfo.InvariantCulture) + " " +
				(qe.Title ?? "") + " " + (qe.PrimaryMap ?? "") + " " +
				(qe.Npcs ?? "") + " " + (qe.Rewards ?? "") + " " +
				(qe.Companions ?? "") + " " + (qe.Desc ?? "");
			return qe;
		}

		private static WikiQuestEntry ParseWikiCompanionJoin(int partNum, string region, Dictionary<string, object> obj)
		{
			WikiQuestEntry qe = new WikiQuestEntry();
			qe.Part = partNum;
			qe.Region = region;
			qe.Major = GetString(obj, "major", "systems");
			qe.Sub = GetString(obj, "sub", "comp_join");
			qe.Order = GetInt(obj, "order", 615000);
			qe.IsMisc = GetBool(obj, "isMisc", false);
			int petNpcId = GetInt(obj, "petNpcId", 0);
			qe.CompanionNpcId = petNpcId;
			string petName = GetString(obj, "petName", "");
			int evId = GetInt(obj, "evId", 0);
			qe.PrimaryMap = GetString(obj, "map", "");
			qe.PrimaryMapId = GetInt(obj, "mapId", 0);
			qe.X = GetInt(obj, "x", 0);
			qe.Y = GetInt(obj, "y", 0);
			qe.Title = "夥伴入隊：" + petName + " (NpcID:" + petNpcId + ")";

			List<object> marksArr = GetArray(obj, "markIds");
			if (marksArr == null || marksArr.Count == 0)
			{
				marksArr = GetArray(obj, "marks");
			}
			qe.MarkId = GetInt(obj, "markId", 0);
			if (qe.MarkId == 0 && marksArr != null && marksArr.Count > 0)
			{
				int firstMark;
				if (int.TryParse(marksArr[0].ToString(), out firstMark))
				{
					qe.MarkId = firstMark;
				}
			}
			qe.MarkIds = ParseUShortArray(marksArr, qe.MarkId);
			qe.ProgressMarkId = GetInt(obj, "progressMarkId", 0);
			qe.DoneMarkId = GetInt(obj, "doneMarkId", qe.MarkId);
			string marksTxt = JoinJsonStringArray(marksArr, ", ", 8);
			qe.Desc = "觸發事件 ev#" + evId + (string.IsNullOrEmpty(marksTxt) ? "" : ("；關聯 MarkID: " + marksTxt));

			qe.Waypoints = new List<WikiQuestWaypoint>();
			List<string> npcList = new List<string>();
			List<object> sources = GetArray(obj, "sources");
			bool hasNormalizedCoord = false;
			if (sources != null)
			{
				for (int s = 0; s < sources.Count; s++)
				{
					Dictionary<string, object> so = sources[s] as Dictionary<string, object>;
					if (so == null) continue;
					string skind = GetString(so, "kind", "npc");
					ushort sx;
					ushort sy;
					NormalizeSourceCoords(skind, GetInt(so, "x", 0), GetInt(so, "y", 0), out sx, out sy);
					string sname = GetString(so, "name", "");
					if (!hasNormalizedCoord && (sx > 0 || sy > 0))
					{
						qe.X = sx;
						qe.Y = sy;
						hasNormalizedCoord = true;
						if (qe.PrimaryMapId > 0 && qe.PrimaryMapId <= 65535)
						{
							WikiQuestWaypoint wp = new WikiQuestWaypoint();
							wp.MapId = (ushort)qe.PrimaryMapId;
							wp.MapName = qe.PrimaryMap;
							wp.EvId = (ushort)(evId > 0 && evId <= 65535 ? evId : 0);
							wp.Kind = skind;
							wp.Label = sname;
							wp.X = sx;
							wp.Y = sy;
							qe.Waypoints.Add(wp);
						}
					}
					AddUniqueLimited(npcList, qe.PrimaryMap + "・" + sname + "(" + sx + "," + sy + ")", 4);
				}
			}
			qe.Npcs = string.Join("；", npcList.ToArray());
			qe.Requirements = string.IsNullOrEmpty(marksTxt) ? "無特定旗標" : ("關聯旗標：" + marksTxt);
			qe.Rewards = "夥伴加入：" + petName + " (NpcID:" + petNpcId + ")";
			qe.Battles = "";
			qe.WarpsTo = "";
			qe.Companions = petName;
			qe.SearchText = JoinMarkIdsForSearch(qe.MarkIds) + " " +
				qe.PrimaryMapId.ToString(CultureInfo.InvariantCulture) + " " +
				petNpcId.ToString(CultureInfo.InvariantCulture) + " " +
				qe.Title + " " + qe.PrimaryMap + " " + qe.Npcs + " " + qe.Rewards + " " + qe.Desc;
			return qe;
		}

		private static void AddUniqueLimited(List<string> list, string val, int maxCount)
		{
			if (string.IsNullOrEmpty(val) || list.Count >= maxCount) return;
			for (int i = 0; i < list.Count; i++)
			{
				if (string.Equals(list[i], val, StringComparison.Ordinal)) return;
			}
			list.Add(val);
		}

		private static void CollectUniqueStrings(List<object> arr, List<string> target, string prefix, int maxCount)
		{
			if (arr == null) return;
			for (int i = 0; i < arr.Count; i++)
			{
				if (arr[i] == null) continue;
				string s = arr[i].ToString().Trim();
				if (string.IsNullOrEmpty(s)) continue;
				AddUniqueLimited(target, prefix + s, maxCount);
			}
		}

		private static string JoinJsonStringArray(List<object> arr, string sep, int maxItems)
		{
			if (arr == null || arr.Count == 0) return "";
			List<string> tmp = new List<string>();
			int take = Math.Min(arr.Count, maxItems);
			for (int i = 0; i < take; i++)
			{
				if (arr[i] != null)
				{
					string s = arr[i].ToString().Trim();
					if (!string.IsNullOrEmpty(s)) tmp.Add(s);
				}
			}
			string joined = string.Join(sep, tmp.ToArray());
			if (arr.Count > maxItems) joined += " 等" + arr.Count + "項";
			return joined;
		}

		private static GmApiResponse HandleWikiItems(Dictionary<string, string> query)
		{
			string docsDir;
			if (!EnsureWikiCacheLoaded(out docsDir))
			{
				return GmApiResponse.Error(404, "找不到 docs/data 道具百科資料目錄");
			}

			string catRaw = GetQuery(query, "cat", "all").Trim().ToLowerInvariant();
			int filterCat = 0;
			if (catRaw != "all" && !string.IsNullOrEmpty(catRaw))
			{
				int parsedCat;
				if (int.TryParse(catRaw, out parsedCat) && parsedCat >= 1 && parsedCat <= 6)
				{
					filterCat = parsedCat;
				}
			}

			string filterSub = GetQuery(query, "sub", "all").Trim().ToLowerInvariant();
			if (string.IsNullOrEmpty(filterSub)) filterSub = "all";

			string q = GetQuery(query, "q", "").Trim();
			int limit = ClampInt(ParseIntQuery(query, "limit", 100), 1, 500);
			int offset = Math.Max(0, ParseIntQuery(query, "offset", 0));

			List<WikiItemEntry> all = _wikiItemsCache ?? new List<WikiItemEntry>();
			Dictionary<string, int> catCounts = new Dictionary<string, int>(StringComparer.Ordinal);
			catCounts["all"] = 0;
			catCounts["1"] = 0;
			catCounts["2"] = 0;
			catCounts["3"] = 0;
			catCounts["4"] = 0;
			catCounts["5"] = 0;
			catCounts["6"] = 0;

			Dictionary<string, int> subCounts = new Dictionary<string, int>(StringComparer.Ordinal);
			if (filterCat > 0)
			{
				subCounts["all"] = 0;
				if (filterCat == 1)
				{
					subCounts["pet_gear"] = 0;
				}
			}

			List<WikiItemEntry> matched = new List<WikiItemEntry>();
			for (int i = 0; i < all.Count; i++)
			{
				WikiItemEntry it = all[i];
				if (!string.IsNullOrEmpty(q) &&
					it.SearchText.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0)
				{
					continue;
				}

				IncrementCount(catCounts, "all");
				IncrementCount(catCounts, it.Cat.ToString(global::System.Globalization.CultureInfo.InvariantCulture));

				if (filterCat > 0 && it.Cat != filterCat) continue;

				if (filterCat > 0)
				{
					IncrementCount(subCounts, "all");
					if (!string.IsNullOrEmpty(it.Sub))
					{
						IncrementCount(subCounts, it.Sub);
					}
					if (filterCat == 1 && it.PetGear)
					{
						IncrementCount(subCounts, "pet_gear");
					}
				}

				if (filterSub != "all")
				{
					if (filterCat == 1 && filterSub == "pet_gear")
					{
						if (!it.PetGear) continue;
					}
					else if (!string.Equals(it.Sub ?? "", filterSub, StringComparison.OrdinalIgnoreCase))
					{
						continue;
					}
				}

				matched.Add(it);
			}

			int total = matched.Count;
			StringBuilder sb = new StringBuilder();
			sb.Append("{\"ok\":true");
			AppendKV(sb, "total", total, false);
			AppendKV(sb, "limit", limit, false);
			AppendKV(sb, "offset", offset, false);
			sb.Append(",\"catCounts\":");
			AppendCountDictJson(sb, catCounts);
			sb.Append(",\"subCounts\":");
			AppendCountDictJson(sb, subCounts);
			sb.Append(",\"items\":[");
			bool first = true;
			int end = Math.Min(total, offset + limit);
			for (int i = offset; i < end; i++)
			{
				WikiItemEntry it = matched[i];
				if (!first) sb.Append(',');
				first = false;
				sb.Append('{');
				AppendKV(sb, "id", it.Id, true);
				AppendKV(sb, "cat", it.Cat, false);
				AppendKVStr(sb, "category", it.Category, false);
				AppendKVStr(sb, "sub", it.Sub, false);
				AppendKVStr(sb, "name", it.Name, false);
				AppendKV(sb, "type", it.Type, false);
				AppendKV(sb, "lv", it.Lv, false);
				AppendKV(sb, "rank", it.Rank, false);
				AppendKV(sb, "reqLv", it.ReqLv, false);
				AppendKVBool(sb, "petGear", it.PetGear, false);
				AppendKV(sb, "wear", it.Wear, false);
				AppendKV(sb, "buy", it.Buy, false);
				AppendKVStr(sb, "stats", it.Stats, false);
				AppendKVStr(sb, "desc", it.Desc, false);
				AppendKVStr(sb, "setBonus", it.SetBonus, false);
				AppendKVStr(sb, "plusVariants", it.PlusVariants, false);
				AppendKVStr(sb, "sources", it.Sources, false);
				sb.Append('}');
			}
			sb.Append("]}");
			return GmApiResponse.Ok(sb.ToString());
		}

		private static string NormalizeMajorQuery(string raw)
		{
			if (string.IsNullOrEmpty(raw)) return "all";
			string v = raw.Trim().ToLowerInvariant();
			if (v == "all" || v == "0") return "all";
			if (v == "1") return "starter_islands";
			if (v == "2") return "east_se_asia";
			if (v == "3") return "sea_americas";
			if (v == "4") return "europe_mideast";
			if (v == "5") return "endgame";
			if (v == "6") return "systems";
			return v;
		}

		private static bool ParseBoolQuery(Dictionary<string, string> query, string key)
		{
			string raw = GetQuery(query, key, "0").Trim().ToLowerInvariant();
			return raw == "1" || raw == "true" || raw == "yes";
		}

		private static bool LoadCharacterQuestState(uint charId, out Dictionary<ushort, int> questFlags, out HashSet<uint> ownedPets, out Dictionary<ushort, int> ownedItems)
		{
			questFlags = new Dictionary<ushort, int>();
			ownedPets = new HashSet<uint>();
			ownedItems = new Dictionary<ushort, int>();
			if (charId == 0) return false;

			CharacterDataBase cdb = global::System.cGlobal.gCharacterDataBase;
			Player p = (cdb != null) ? GetOnlinePlayerSafe(cdb, charId) : null;
			if (p != null)
			{
				List<KeyValuePair<ushort, int>> qfs = p.GetQuestFlagsSnapshot();
				if (qfs != null)
				{
					for (int i = 0; i < qfs.Count; i++)
					{
						questFlags[qfs[i].Key] = qfs[i].Value;
					}
				}
				List<PetData> pets = p.GetPetsSnapshot();
				if (pets != null)
				{
					for (int i = 0; i < pets.Count; i++)
					{
						if (pets[i] != null && pets[i].NpcID > 0)
						{
							ownedPets.Add(pets[i].NpcID);
						}
					}
				}
				if (p.Inv != null)
				{
					for (byte s = 1; s <= 50; s++)
					{
						InvItem it = p.Inv[s];
						if (it != null && it.ItemID > 0 && it.Ammt > 0)
						{
							int prev;
							if (ownedItems.TryGetValue(it.ItemID, out prev)) ownedItems[it.ItemID] = prev + it.Ammt;
							else ownedItems[it.ItemID] = it.Ammt;
						}
					}
				}
				return true;
			}

			if (cdb != null)
			{
				try
				{
					DataTable cdt = cdb.GetDataTable("SELECT charID FROM characters WHERE charID = @cid",
						new DbParam("@cid", charId));
					if (cdt == null || cdt.Rows.Count == 0) return false;

					DataTable qdt = cdb.GetDataTable("SELECT quest_started, quest_pos FROM charquest WHERE charID = @cid",
						new DbParam("@cid", charId));
					if (qdt != null)
					{
						for (int i = 0; i < qdt.Rows.Count; i++)
						{
							uint qid = ReadUInt(qdt.Rows[i], "quest_started");
							int qpos = (int)ReadUInt(qdt.Rows[i], "quest_pos");
							if (qid > 0 && qid <= 65535)
							{
								questFlags[(ushort)qid] = qpos;
							}
						}
					}

					DataTable pdt = cdb.GetDataTable("SELECT npcID FROM charpets WHERE charID = @cid",
						new DbParam("@cid", charId));
					if (pdt != null)
					{
						for (int i = 0; i < pdt.Rows.Count; i++)
						{
							uint nid = ReadUInt(pdt.Rows[i], "npcID");
							if (nid > 0) ownedPets.Add(nid);
						}
					}

					DataTable psdt = cdb.GetDataTable("SELECT npcID FROM charpetstorage WHERE charID = @cid",
						new DbParam("@cid", charId));
					if (psdt != null)
					{
						for (int i = 0; i < psdt.Rows.Count; i++)
						{
							uint nid = ReadUInt(psdt.Rows[i], "npcID");
							if (nid > 0) ownedPets.Add(nid);
						}
					}

					DataTable idt = cdb.GetDataTable("SELECT itemID, qty FROM inventory WHERE charID = @cid AND storID = 0",
						new DbParam("@cid", charId));
					if (idt != null)
					{
						for (int i = 0; i < idt.Rows.Count; i++)
						{
							uint iid = ReadUInt(idt.Rows[i], "itemID");
							int qty = (int)ReadUInt(idt.Rows[i], "qty");
							if (iid > 0 && iid <= 65535 && qty > 0)
							{
								int prev;
								if (ownedItems.TryGetValue((ushort)iid, out prev)) ownedItems[(ushort)iid] = prev + qty;
								else ownedItems[(ushort)iid] = qty;
							}
						}
					}
					return true;
				}
				catch
				{
				}
			}
			return false;
		}

		private static int GetFlagValue(Dictionary<ushort, int> flags, int markId)
		{
			if (flags == null || markId <= 0 || markId > 65535) return 0;
			int v;
			return flags.TryGetValue((ushort)markId, out v) ? v : 0;
		}

		private static string ComputeQuestStatus(WikiQuestEntry qe, bool hasChar, Dictionary<ushort, int> questFlags, HashSet<uint> ownedPets)
		{
			if (!hasChar) return "unknown";
			if (qe.CompanionNpcId > 0 && ownedPets != null && ownedPets.Contains((uint)qe.CompanionNpcId))
			{
				return "done";
			}
			if (qe.DoneMarkId > 0 && GetFlagValue(questFlags, qe.DoneMarkId) > 0)
			{
				return "done";
			}
			if (qe.DoneMarkId > 0 && (qe.DoneMarkId % 2 == 0) && GetFlagValue(questFlags, qe.DoneMarkId + 1) > 0)
			{
				return "done";
			}
			if (qe.ProgressMarkId > 0 && GetFlagValue(questFlags, qe.ProgressMarkId) > 0)
			{
				return "in_progress";
			}
			if (qe.MarkIds != null)
			{
				for (int i = 0; i < qe.MarkIds.Length; i++)
				{
					if (GetFlagValue(questFlags, qe.MarkIds[i]) > 0)
					{
						return "in_progress";
					}
				}
			}
			return "not_started";
		}

		private static void IncrementCount(Dictionary<string, int> dict, string key)
		{
			if (string.IsNullOrEmpty(key)) return;
			int cur;
			if (dict.TryGetValue(key, out cur)) dict[key] = cur + 1;
			else dict[key] = 1;
		}

		private static void AppendQuestEntryJson(StringBuilder sb, WikiQuestEntry qe, string status, bool hasChar, Dictionary<ushort, int> questFlags, Dictionary<ushort, int> ownedItems)
		{
			AppendQuestEntryJson(sb, qe, status, hasChar, questFlags, ownedItems, null, null, 0, null, null, null, null, null);
		}

		private static void AppendQuestEntryJson(
			StringBuilder sb,
			WikiQuestEntry qe,
			string status,
			bool hasChar,
			Dictionary<ushort, int> questFlags,
			Dictionary<ushort, int> ownedItems,
			string partnerId,
			string partnerName,
			int partnerStep,
			string partnerStage,
			string partnerStageLabel,
			ushort[] overridePrereqIds,
			string[] overridePrereqTitles,
			string overridePrereqText)
		{
			ushort nextMapId;
			string nextMap;
			ushort nextX;
			ushort nextY;
			string nextLabel;
			int nextStepIdx;
			ResolveNextQuestWaypoint(qe, status, hasChar, questFlags, ownedItems, out nextMapId, out nextMap, out nextX, out nextY, out nextLabel, out nextStepIdx);

			ushort[] pIds = (overridePrereqIds != null && overridePrereqIds.Length > 0) ? overridePrereqIds : qe.PrereqMarkIds;
			string[] pTitles = (overridePrereqIds != null && overridePrereqIds.Length > 0) ? overridePrereqTitles : qe.PrereqMarkTitles;
			string pText = !string.IsNullOrEmpty(overridePrereqText) ? overridePrereqText : (qe.PrereqText ?? "");

			sb.Append('{');
			AppendKV(sb, "part", qe.Part, true);
			AppendKVStr(sb, "region", qe.Region, false);
			AppendKVStr(sb, "major", qe.Major, false);
			AppendKVStr(sb, "sub", qe.Sub, false);
			AppendKV(sb, "order", qe.Order, false);
			AppendKVBool(sb, "isMisc", qe.IsMisc, false);
			AppendKVStr(sb, "status", status, false);
			if (partnerStep > 0)
			{
				AppendKVStr(sb, "partnerId", partnerId ?? "", false);
				AppendKVStr(sb, "partnerName", partnerName ?? "", false);
				AppendKV(sb, "partnerStep", partnerStep, false);
				AppendKVStr(sb, "partnerStage", partnerStage ?? "", false);
				AppendKVStr(sb, "partnerStageLabel", partnerStageLabel ?? "", false);
			}
			AppendKV(sb, "markId", qe.MarkId, false);
			sb.Append(",\"markIds\":[");
			if (qe.MarkIds != null)
			{
				for (int m = 0; m < qe.MarkIds.Length; m++)
				{
					if (m > 0) sb.Append(',');
					sb.Append(qe.MarkIds[m]);
				}
			}
			sb.Append(']');
			AppendKV(sb, "progressMarkId", qe.ProgressMarkId, false);
			AppendKV(sb, "doneMarkId", qe.DoneMarkId, false);
			AppendKV(sb, "companionNpcId", qe.CompanionNpcId, false);
			AppendKV(sb, "bitIndex", qe.BitIndex, false);
			AppendKVStr(sb, "title", qe.Title, false);
			AppendKVStr(sb, "desc", qe.Desc, false);
			AppendKVStr(sb, "primaryMap", qe.PrimaryMap, false);
			AppendKV(sb, "primaryMapId", qe.PrimaryMapId, false);
			AppendKV(sb, "x", qe.X, false);
			AppendKV(sb, "y", qe.Y, false);
			AppendKV(sb, "nextMapId", nextMapId, false);
			AppendKVStr(sb, "nextMap", nextMap, false);
			AppendKV(sb, "nextX", nextX, false);
			AppendKV(sb, "nextY", nextY, false);
			AppendKVStr(sb, "nextLabel", nextLabel, false);
			AppendKV(sb, "nextStepIdx", nextStepIdx, false);
			AppendKVStr(sb, "prereqText", pText, false);
			sb.Append(",\"prereqs\":[");
			if (pIds != null && pIds.Length > 0)
			{
				for (int pi = 0; pi < pIds.Length; pi++)
				{
					if (pi > 0) sb.Append(',');
					ushort pmId = pIds[pi];
					string pmTitle = (pTitles != null && pi < pTitles.Length) ? (pTitles[pi] ?? "") : "";
					bool pmDone = hasChar && (GetFlagValue(questFlags, pmId) > 0 || ((pmId % 2 == 0) && GetFlagValue(questFlags, pmId + 1) > 0));
					sb.Append('{');
					AppendKV(sb, "markId", pmId, true);
					AppendKVStr(sb, "title", pmTitle, false);
					AppendKVBool(sb, "done", pmDone, false);
					sb.Append('}');
				}
			}
			sb.Append(']');
			sb.Append(",\"waypoints\":[");
			if (qe.Waypoints != null)
			{
				int wpLimit = Math.Min(qe.Waypoints.Count, 12);
				for (int wIdx = 0; wIdx < wpLimit; wIdx++)
				{
					if (wIdx > 0) sb.Append(',');
					WikiQuestWaypoint wp = qe.Waypoints[wIdx];
					sb.Append('{');
					AppendKV(sb, "mapId", wp.MapId, true);
					AppendKVStr(sb, "map", wp.MapName, false);
					AppendKV(sb, "evId", wp.EvId, false);
					AppendKVStr(sb, "kind", wp.Kind, false);
					AppendKVStr(sb, "label", wp.Label, false);
					AppendKV(sb, "x", wp.X, false);
					AppendKV(sb, "y", wp.Y, false);
					sb.Append('}');
				}
			}
			sb.Append(']');
			AppendKVStr(sb, "npcs", qe.Npcs, false);
			AppendKVStr(sb, "requirements", qe.Requirements, false);
			AppendKVStr(sb, "rewards", qe.Rewards, false);
			AppendKVStr(sb, "battles", qe.Battles, false);
			AppendKVStr(sb, "warpsTo", qe.WarpsTo, false);
			AppendKVStr(sb, "companions", qe.Companions, false);
			sb.Append('}');
		}

		private static void AppendCountDictJson(StringBuilder sb, Dictionary<string, int> dict)
		{
			sb.Append('{');
			bool first = true;
			foreach (KeyValuePair<string, int> kv in dict)
			{
				AppendKV(sb, kv.Key, kv.Value, first);
				first = false;
			}
			sb.Append('}');
		}

		private static GmApiResponse HandleWikiQuests(Dictionary<string, string> query)
		{
			string docsDir;
			if (!EnsureWikiCacheLoaded(out docsDir))
			{
				return GmApiResponse.Error(404, "找不到 docs/data 任務攻略資料目錄");
			}

			string partRaw = GetQuery(query, "part", "all").Trim().ToLowerInvariant();
			int filterPart = 0;
			if (partRaw != "all" && !string.IsNullOrEmpty(partRaw))
			{
				int parsedPart;
				if (int.TryParse(partRaw, out parsedPart) && parsedPart >= 1 && parsedPart <= 4)
				{
					filterPart = parsedPart;
				}
			}

			string filterMajor = NormalizeMajorQuery(GetQuery(query, "major", "all"));
			string filterSub = GetQuery(query, "sub", "all").Trim().ToLowerInvariant();
			if (string.IsNullOrEmpty(filterSub)) filterSub = "all";

			bool includeMisc = ParseBoolQuery(query, "includeMisc");
			bool hideDone = ParseBoolQuery(query, "hideDone");
			uint charId = ParseUIntQuery(query, "charId", 0u);
			string q = GetQuery(query, "q", "").Trim();

			int pageSize;
			if (query != null && query.ContainsKey("pageSize"))
			{
				pageSize = ClampInt(ParseIntQuery(query, "pageSize", 30), 1, 200);
			}
			else if (query != null && query.ContainsKey("limit"))
			{
				pageSize = ClampInt(ParseIntQuery(query, "limit", 30), 1, 200);
			}
			else
			{
				pageSize = 30;
			}

			int page;
			int offset;
			if (query != null && query.ContainsKey("page"))
			{
				page = Math.Max(1, ParseIntQuery(query, "page", 1));
				offset = (page - 1) * pageSize;
			}
			else
			{
				offset = Math.Max(0, ParseIntQuery(query, "offset", 0));
				page = (offset / pageSize) + 1;
			}

			Dictionary<ushort, int> questFlags;
			HashSet<uint> ownedPets;
			Dictionary<ushort, int> ownedItems;
			bool hasChar = LoadCharacterQuestState(charId, out questFlags, out ownedPets, out ownedItems);

			List<WikiQuestEntry> all = _wikiQuestsCache ?? new List<WikiQuestEntry>();
			List<WikiPartnerGroup> partnerGroups = _wikiPartnersCache ?? new List<WikiPartnerGroup>();
			Dictionary<string, int> majorCounts = new Dictionary<string, int>(StringComparer.Ordinal);
			majorCounts["all"] = 0;
			majorCounts["partners"] = 0;
			majorCounts["starter_islands"] = 0;
			majorCounts["east_se_asia"] = 0;
			majorCounts["sea_americas"] = 0;
			majorCounts["europe_mideast"] = 0;
			majorCounts["endgame"] = 0;
			majorCounts["systems"] = 0;

			Dictionary<string, int> subCounts = new Dictionary<string, int>(StringComparer.Ordinal);
			subCounts["all"] = 0;

			// Compute partner step count & tabs metadata
			StringBuilder partnerTabsBuf = new StringBuilder();
			partnerTabsBuf.Append('[');
			bool firstTab = true;
			List<WikiPartnerGroup> matchedPartnerGroups = new List<WikiPartnerGroup>();
			List<WikiPartnerStep> matchedPartnerSteps = new List<WikiPartnerStep>();
			List<string> matchedPartnerStatuses = new List<string>();
			int totalPartnerSteps = 0;
			for (int g = 0; g < partnerGroups.Count; g++)
			{
				WikiPartnerGroup grp = partnerGroups[g];
				if (grp == null || grp.Steps == null) continue;
				int pTotal = 0;
				int pDone = 0;
				int pFiltered = 0;
				for (int s = 0; s < grp.Steps.Count; s++)
				{
					WikiPartnerStep st = grp.Steps[s];
					if (st == null || st.Quest == null) continue;
					string stSearch = (grp.Name ?? "") + " " + (st.StageLabel ?? "") + " " + (st.PrereqText ?? "") + " " + (st.Quest.SearchText ?? "");
					if (!string.IsNullOrEmpty(q) && stSearch.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0)
					{
						continue;
					}
					string stStatus = ComputeQuestStatus(st.Quest, hasChar, questFlags, ownedPets);
					pTotal++;
					if (stStatus == "done") pDone++;
					if (hideDone && hasChar && stStatus == "done") continue;
					pFiltered++;
					totalPartnerSteps++;
					if (filterMajor == "partners")
					{
						IncrementCount(subCounts, "all");
						IncrementCount(subCounts, grp.Id);
						if (filterSub == "all" || string.Equals(filterSub, grp.Id, StringComparison.OrdinalIgnoreCase))
						{
							matchedPartnerGroups.Add(grp);
							matchedPartnerSteps.Add(st);
							matchedPartnerStatuses.Add(stStatus);
						}
					}
				}
				if (filterMajor == "partners")
				{
					if (!firstTab) partnerTabsBuf.Append(',');
					firstTab = false;
					partnerTabsBuf.Append('{');
					AppendKVStr(partnerTabsBuf, "id", grp.Id, true);
					AppendKVStr(partnerTabsBuf, "name", grp.Name, false);
					AppendKV(partnerTabsBuf, "npcId", grp.NpcId, false);
					AppendKV(partnerTabsBuf, "rebornNpcId", grp.RebornNpcId, false);
					AppendKV(partnerTabsBuf, "total", pTotal, false);
					AppendKV(partnerTabsBuf, "done", pDone, false);
					AppendKV(partnerTabsBuf, "filtered", pFiltered, false);
					partnerTabsBuf.Append('}');
				}
			}
			partnerTabsBuf.Append(']');
			majorCounts["partners"] = totalPartnerSteps;

			List<WikiQuestEntry> matched = new List<WikiQuestEntry>();
			List<string> matchedStatuses = new List<string>();

			for (int i = 0; i < all.Count; i++)
			{
				WikiQuestEntry qe = all[i];
				if (!includeMisc && qe.IsMisc) continue;
				if (filterPart > 0 && qe.Part != filterPart) continue;
				if (!string.IsNullOrEmpty(q) &&
					qe.SearchText.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0)
				{
					continue;
				}

				string status = ComputeQuestStatus(qe, hasChar, questFlags, ownedPets);
				if (hideDone && hasChar && status == "done") continue;

				IncrementCount(majorCounts, "all");
				IncrementCount(majorCounts, qe.Major);

				if (filterMajor == "partners") continue;

				if (filterMajor != "all" && !string.Equals(qe.Major, filterMajor, StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}

				IncrementCount(subCounts, "all");
				IncrementCount(subCounts, qe.Sub);

				if (filterSub != "all" && !string.Equals(qe.Sub, filterSub, StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}

				matched.Add(qe);
				matchedStatuses.Add(status);
			}

			int total = (filterMajor == "partners") ? matchedPartnerSteps.Count : matched.Count;
			StringBuilder itemsBuf = new StringBuilder();
			itemsBuf.Append('[');
			bool first = true;
			int end = Math.Min(total, offset + pageSize);
			if (filterMajor == "partners")
			{
				for (int i = offset; i < end; i++)
				{
					if (!first) itemsBuf.Append(',');
					first = false;
					WikiPartnerGroup pg = matchedPartnerGroups[i];
					WikiPartnerStep ps = matchedPartnerSteps[i];
					AppendQuestEntryJson(
						itemsBuf,
						ps.Quest,
						matchedPartnerStatuses[i],
						hasChar,
						questFlags,
						ownedItems,
						pg.Id,
						pg.Name,
						ps.Step,
						ps.Stage,
						ps.StageLabel,
						ps.PrereqMarkIds,
						ps.PrereqMarkTitles,
						ps.PrereqText);
				}
			}
			else
			{
				for (int i = offset; i < end; i++)
				{
					if (!first) itemsBuf.Append(',');
					first = false;
					AppendQuestEntryJson(itemsBuf, matched[i], matchedStatuses[i], hasChar, questFlags, ownedItems);
				}
			}
			itemsBuf.Append(']');
			string itemsJson = itemsBuf.ToString();

			StringBuilder sb = new StringBuilder();
			sb.Append("{\"ok\":true");
			AppendKV(sb, "total", total, false);
			AppendKV(sb, "page", page, false);
			AppendKV(sb, "pageSize", pageSize, false);
			AppendKV(sb, "limit", pageSize, false);
			AppendKV(sb, "offset", offset, false);
			sb.Append(",\"majorCounts\":");
			AppendCountDictJson(sb, majorCounts);
			sb.Append(",\"subCounts\":");
			AppendCountDictJson(sb, subCounts);
			sb.Append(",\"partnerTabs\":");
			sb.Append(partnerTabsBuf.ToString());
			sb.Append(",\"items\":");
			sb.Append(itemsJson);
			sb.Append(",\"quests\":");
			sb.Append(itemsJson);
			sb.Append('}');
			return GmApiResponse.Ok(sb.ToString());
		}

		// =========================================================================
		// Zero-Dependency QueryString & UTF-8 URL Decoder
		// =========================================================================

		private static Dictionary<string, string> ParseQueryString(string qs)
		{
			Dictionary<string, string> dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			if (string.IsNullOrEmpty(qs)) return dict;
			string[] pairs = qs.Split('&');
			for (int i = 0; i < pairs.Length; i++)
			{
				string pair = pairs[i];
				if (string.IsNullOrEmpty(pair)) continue;
				int eq = pair.IndexOf('=');
				string k = (eq >= 0) ? UrlDecodeUtf8(pair.Substring(0, eq)) : UrlDecodeUtf8(pair);
				string v = (eq >= 0) ? UrlDecodeUtf8(pair.Substring(eq + 1)) : "";
				if (!string.IsNullOrEmpty(k))
				{
					dict[k] = v;
				}
			}
			return dict;
		}

		private static string UrlDecodeUtf8(string s)
		{
			if (string.IsNullOrEmpty(s)) return "";
			byte[] bytes = new byte[s.Length * 3 + 4];
			int count = 0;
			for (int i = 0; i < s.Length; i++)
			{
				char ch = s[i];
				if (ch == '+')
				{
					bytes[count++] = (byte)' ';
				}
				else if (ch == '%' && i + 2 < s.Length)
				{
					int hi = HexVal(s[i + 1]);
					int lo = HexVal(s[i + 2]);
					if (hi >= 0 && lo >= 0)
					{
						bytes[count++] = (byte)((hi << 4) | lo);
						i += 2;
						continue;
					}
					bytes[count++] = (byte)'%';
				}
				else if (ch < 128)
				{
					bytes[count++] = (byte)ch;
				}
				else
				{
					byte[] u = Encoding.UTF8.GetBytes(new char[] { ch });
					if (count + u.Length > bytes.Length)
					{
						Array.Resize(ref bytes, Math.Max(bytes.Length * 2, count + u.Length));
					}
					Array.Copy(u, 0, bytes, count, u.Length);
					count += u.Length;
				}
			}
			return Encoding.UTF8.GetString(bytes, 0, count);
		}

		private static int HexVal(char c)
		{
			if (c >= '0' && c <= '9') return c - '0';
			if (c >= 'a' && c <= 'f') return c - 'a' + 10;
			if (c >= 'A' && c <= 'F') return c - 'A' + 10;
			return -1;
		}

		private static string GetQuery(Dictionary<string, string> q, string key, string defVal)
		{
			if (q == null) return defVal;
			string v;
			return q.TryGetValue(key, out v) ? (v ?? defVal) : defVal;
		}

		private static int ParseIntQuery(Dictionary<string, string> q, string key, int defVal)
		{
			string s = GetQuery(q, key, null);
			int v;
			return (!string.IsNullOrEmpty(s) && int.TryParse(s, out v)) ? v : defVal;
		}

		private static uint ParseUIntQuery(Dictionary<string, string> q, string key, uint defVal)
		{
			string s = GetQuery(q, key, null);
			uint v;
			return (!string.IsNullOrEmpty(s) && uint.TryParse(s, out v)) ? v : defVal;
		}

		// =========================================================================
		// Zero-Dependency Strict JSON Writer & Parser (C# 5)
		// =========================================================================

		internal static void AppendJsonString(StringBuilder sb, string s)
		{
			sb.Append('"');
			if (s != null)
			{
				for (int i = 0; i < s.Length; i++)
				{
					char c = s[i];
					switch (c)
					{
						case '"': sb.Append("\\\""); break;
						case '\\': sb.Append("\\\\"); break;
						case '\b': sb.Append("\\b"); break;
						case '\f': sb.Append("\\f"); break;
						case '\n': sb.Append("\\n"); break;
						case '\r': sb.Append("\\r"); break;
						case '\t': sb.Append("\\t"); break;
						default:
							if (c < 0x20)
							{
								sb.Append("\\u");
								sb.Append(((int)c).ToString("x4"));
							}
							else
							{
								sb.Append(c);
							}
							break;
					}
				}
			}
			sb.Append('"');
		}

		private static void AppendKV(StringBuilder sb, string key, long val, bool first)
		{
			if (!first) sb.Append(',');
			AppendJsonString(sb, key);
			sb.Append(':');
			sb.Append(val.ToString(CultureInfo.InvariantCulture));
		}

		private static void AppendKVStr(StringBuilder sb, string key, string val, bool first)
		{
			if (!first) sb.Append(',');
			AppendJsonString(sb, key);
			sb.Append(':');
			AppendJsonString(sb, val ?? "");
		}

		private static void AppendKVBool(StringBuilder sb, string key, bool val, bool first)
		{
			if (!first) sb.Append(',');
			AppendJsonString(sb, key);
			sb.Append(val ? ":true" : ":false");
		}

		private static Dictionary<string, object> ParseJsonObject(string json)
		{
			if (string.IsNullOrEmpty(json)) return null;
			MiniJsonParser parser = new MiniJsonParser(json);
			object root = parser.ParseValue();
			return root as Dictionary<string, object>;
		}

		private static string GetString(Dictionary<string, object> obj, string key, string defVal)
		{
			object v;
			if (obj == null || !obj.TryGetValue(key, out v) || v == null) return defVal;
			return v.ToString();
		}

		private static long GetLong(Dictionary<string, object> obj, string key, long defVal)
		{
			object v;
			if (obj == null || !obj.TryGetValue(key, out v) || v == null) return defVal;
			if (v is long) return (long)v;
			if (v is int) return (int)v;
			if (v is double) return (long)(double)v;
			long parsed;
			return long.TryParse(v.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed) ? parsed : defVal;
		}

		private static int GetInt(Dictionary<string, object> obj, string key, int defVal)
		{
			long v = GetLong(obj, key, defVal);
			if (v < int.MinValue) return int.MinValue;
			if (v > int.MaxValue) return int.MaxValue;
			return (int)v;
		}

		private static uint GetUInt(Dictionary<string, object> obj, string key, uint defVal)
		{
			long v = GetLong(obj, key, -1L);
			if (v < 0L || v > uint.MaxValue) return defVal;
			return (uint)v;
		}

		private static ushort GetUShort(Dictionary<string, object> obj, string key, ushort defVal)
		{
			long v = GetLong(obj, key, -1L);
			if (v < 0L || v > ushort.MaxValue) return defVal;
			return (ushort)v;
		}

		private static bool GetBool(Dictionary<string, object> obj, string key, bool defVal)
		{
			object v;
			if (obj == null || !obj.TryGetValue(key, out v) || v == null) return defVal;
			if (v is bool) return (bool)v;
			if (v is long) return ((long)v) != 0L;
			string s = v.ToString().Trim().ToLowerInvariant();
			if (s == "true" || s == "1") return true;
			if (s == "false" || s == "0") return false;
			return defVal;
		}

		private static List<object> GetArray(Dictionary<string, object> obj, string key)
		{
			object v;
			if (obj == null || !obj.TryGetValue(key, out v)) return null;
			return v as List<object>;
		}

		private sealed class MiniJsonParser
		{
			private readonly string _s;
			private int _pos;

			public MiniJsonParser(string s)
			{
				_s = s ?? "";
				_pos = 0;
			}

			public object ParseValue()
			{
				SkipWs();
				if (_pos >= _s.Length) return null;
				char c = _s[_pos];
				if (c == '{') return ParseObject();
				if (c == '[') return ParseArray();
				if (c == '"') return ParseString();
				if (c == 't' && MatchLiteral("true")) return true;
				if (c == 'f' && MatchLiteral("false")) return false;
				if (c == 'n' && MatchLiteral("null")) return null;
				if (c == '-' || (c >= '0' && c <= '9')) return ParseNumber();
				return null;
			}

			private Dictionary<string, object> ParseObject()
			{
				Dictionary<string, object> dict = new Dictionary<string, object>(StringComparer.Ordinal);
				_pos++; // '{'
				SkipWs();
				if (_pos < _s.Length && _s[_pos] == '}')
				{
					_pos++;
					return dict;
				}
				while (_pos < _s.Length)
				{
					SkipWs();
					if (_pos >= _s.Length || _s[_pos] != '"') break;
					string key = ParseString();
					SkipWs();
					if (_pos >= _s.Length || _s[_pos] != ':') break;
					_pos++;
					object val = ParseValue();
					dict[key] = val;
					SkipWs();
					if (_pos < _s.Length && _s[_pos] == ',')
					{
						_pos++;
						continue;
					}
					if (_pos < _s.Length && _s[_pos] == '}')
					{
						_pos++;
					}
					break;
				}
				return dict;
			}

			private List<object> ParseArray()
			{
				List<object> list = new List<object>();
				_pos++; // '['
				SkipWs();
				if (_pos < _s.Length && _s[_pos] == ']')
				{
					_pos++;
					return list;
				}
				while (_pos < _s.Length)
				{
					object val = ParseValue();
					list.Add(val);
					SkipWs();
					if (_pos < _s.Length && _s[_pos] == ',')
					{
						_pos++;
						continue;
					}
					if (_pos < _s.Length && _s[_pos] == ']')
					{
						_pos++;
					}
					break;
				}
				return list;
			}

			private string ParseString()
			{
				StringBuilder sb = new StringBuilder();
				_pos++; // '"'
				while (_pos < _s.Length)
				{
					char c = _s[_pos++];
					if (c == '"') break;
					if (c == '\\' && _pos < _s.Length)
					{
						char esc = _s[_pos++];
						switch (esc)
						{
							case '"': sb.Append('"'); break;
							case '\\': sb.Append('\\'); break;
							case '/': sb.Append('/'); break;
							case 'b': sb.Append('\b'); break;
							case 'f': sb.Append('\f'); break;
							case 'n': sb.Append('\n'); break;
							case 'r': sb.Append('\r'); break;
							case 't': sb.Append('\t'); break;
							case 'u':
								if (_pos + 4 <= _s.Length)
								{
									string hex = _s.Substring(_pos, 4);
									ushort code;
									if (ushort.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
									{
										sb.Append((char)code);
									}
									_pos += 4;
								}
								break;
							default:
								sb.Append(esc);
								break;
						}
					}
					else
					{
						sb.Append(c);
					}
				}
				return sb.ToString();
			}

			private object ParseNumber()
			{
				int start = _pos;
				bool isFloat = false;
				if (_pos < _s.Length && _s[_pos] == '-') _pos++;
				while (_pos < _s.Length && _s[_pos] >= '0' && _s[_pos] <= '9') _pos++;
				if (_pos < _s.Length && _s[_pos] == '.')
				{
					isFloat = true;
					_pos++;
					while (_pos < _s.Length && _s[_pos] >= '0' && _s[_pos] <= '9') _pos++;
				}
				if (_pos < _s.Length && (_s[_pos] == 'e' || _s[_pos] == 'E'))
				{
					isFloat = true;
					_pos++;
					if (_pos < _s.Length && (_s[_pos] == '+' || _s[_pos] == '-')) _pos++;
					while (_pos < _s.Length && _s[_pos] >= '0' && _s[_pos] <= '9') _pos++;
				}
				string raw = _s.Substring(start, _pos - start);
				if (!isFloat)
				{
					long lv;
					if (long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out lv))
					{
						return lv;
					}
				}
				double dv;
				if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out dv))
				{
					return dv;
				}
				return 0L;
			}

			private bool MatchLiteral(string lit)
			{
				if (_pos + lit.Length > _s.Length) return false;
				if (string.Compare(_s, _pos, lit, 0, lit.Length, StringComparison.Ordinal) == 0)
				{
					_pos += lit.Length;
					return true;
				}
				return false;
			}

			private void SkipWs()
			{
				while (_pos < _s.Length)
				{
					char c = _s[_pos];
					if (c == ' ' || c == '\t' || c == '\r' || c == '\n') _pos++;
					else break;
				}
			}
		}
	}
}
