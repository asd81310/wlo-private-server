#define DEBUG
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace Server
{
	public static class EveEventLoader
	{
		private class MapEntry
		{
			public ushort mapID;

			public uint dataptr;

			public ushort datalen;
		}

		private static Dictionary<ushort, EvMap> _maps = new Dictionary<ushort, EvMap>();

		public static bool Loaded { get; private set; }

		public static int MapCount
		{
			get
			{
				return _maps.Count;
			}
		}

		public static bool Load(string filename)
		{
			Dictionary<ushort, EvMap> dictionary = new Dictionary<ushort, EvMap>();
			try
			{
				byte[] d = File.ReadAllBytes(filename);
				int num = 8;
				uint num2 = U32(d, num);
				num += 4;
				List<MapEntry> list = new List<MapEntry>((int)num2);
				for (int i = 0; i < num2; i++)
				{
					ushort mapID = U16(d, num);
					num += 2;
					ushort num3 = U16(d, num);
					num += 2;
					uint dataptr = U32(d, num);
					num += 4;
					ushort datalen = U16(d, num);
					num += 2;
					list.Add(new MapEntry
					{
						mapID = mapID,
						dataptr = dataptr,
						datalen = datalen
					});
				}
				foreach (MapEntry item in list)
				{
					EvMap evMap = new EvMap();
					try
					{
						int num4 = (int)(item.dataptr + item.datalen - 44);
						int p = (int)(item.dataptr + U32(d, num4));
						int doorOff = (int)U32(d, num4 + 4);
						int num5 = (int)U32(d, num4 + 12);
						int p2 = (int)(item.dataptr + U32(d, num4 + 16));
						int num6 = (int)U32(d, num4 + 28);
						int battleOff = (int)U32(d, num4 + 32);
						int preOff = (int)U32(d, num4 + 36);
						LoadNpcs(d, p, evMap);
						if (doorOff != 0)
						{
							LoadDoors(d, (int)item.dataptr + doorOff, evMap);
						}
						if (num5 != 0)
						{
							LoadGroundItems(d, (int)item.dataptr + num5, evMap);
						}
						LoadEvents(d, p2, evMap);
						if (num6 != 0)
						{
							LoadShops(d, (int)item.dataptr + num6, evMap);
						}
						if (battleOff != 0)
						{
							LoadBattleGroups(d, (int)item.dataptr + battleOff, evMap);
						}
						if (preOff != 0)
						{
							LoadPreEvents(d, (int)item.dataptr + preOff, evMap);
						}
					}
					catch
					{
					}
					dictionary[item.mapID] = evMap;
				}
			}
			catch (Exception ex)
			{
				Debug.WriteLine("EveEventLoader load failed: " + ex.Message);
				return false;
			}
			_maps = dictionary;
			Loaded = true;
			return true;
		}

		private static void LoadNpcs(byte[] d, int p, EvMap m)
		{
			int num = U16(d, p);
			p += 2;
			for (int i = 0; i < num; i++)
			{
				EvNpc evNpc = new EvNpc();
				evNpc.clickId = U16(d, p);
				p += 2;
				p += 20;
				evNpc.bType = d[p];
				p++;
				evNpc.x = U32(d, p);
				p += 4;
				evNpc.y = U32(d, p);
				p += 4;
				int num2 = d[p];
				p++;
				for (int j = 0; j < num2; j++)
				{
					evNpc.ev.Add(d[p + j]);
				}
				p += num2;
				int num3 = d[p];
				p++;
				p += num3;
				p++;
				evNpc.npcId = U16(d, p);
				p += 4;
				p++; // initial facing direction
				evNpc.moveType = d[p];
				p++;
				p++;
				int num4 = d[p];
				p++;
				p += num4 * 12;
				p++;
				p++;
				evNpc.walkRangeX = U32(d, p);
				p += 4;
				evNpc.walkRangeY = U32(d, p);
				p += 4;
				p++;
				p++;
				p++;
				int num5 = d[p];
				p++;
				p += num5 * 92;
				p += 8;
				m.npcs[evNpc.clickId] = evNpc;
			}
		}

		private static void LoadDoors(byte[] d, int p, EvMap m)
		{
			int count = U16(d, p);
			p += 2;
			for (int i = 0; i < count; i++)
			{
				EvNpc door = new EvNpc();
				door.clickId = U16(d, p);
				p += 2;
				p += 20; // name
				p++;     // type
				door.x = U32(d, p);
				p += 4;
				door.y = U32(d, p);
				p += 4;
				int evCount = d[p];
				p++;
				for (int j = 0; j < evCount; j++)
				{
					door.ev.Add(d[p + j]);
				}
				p += evCount;
				int extraCount = d[p];
				p++;
				p += extraCount;
				p += 18;
				m.doors[door.clickId] = door;
			}
		}

		private static void LoadGroundItems(byte[] d, int p, EvMap m)
		{
			int num = U16(d, p);
			p += 2;
			for (int i = 0; i < num; i++)
			{
				EvGroundItem evGroundItem = new EvGroundItem();
				evGroundItem.clickId = U16(d, p);
				p += 2;
				p++;
				p += 19;
				p++;
				evGroundItem.x = U32(d, p);
				p += 4;
				evGroundItem.y = U32(d, p);
				p += 4;
				int num2 = d[p];
				p++;
				p += num2;
				int num3 = d[p];
				p++;
				p += num3;
				p++;
				evGroundItem.itemID = U32(d, p);
				p += 4;
				p += 3;
				evGroundItem.respawn = U16(d, p);
				p += 2;
				p += 2;
				m.groundItems.Add(evGroundItem);
			}
		}

		private static List<EvEvent> ParseEventList(byte[] d, int p)
		{
			List<EvEvent> list = new List<EvEvent>();
			int num = U16(d, p);
			p += 2;
			for (int i = 0; i < num; i++)
			{
				EvEvent evEvent = new EvEvent();
				evEvent.clickID = U16(d, p);
				p += 2;
				evEvent.ubyte1 = d[p];
				p++;
				p += 20;
				int num2 = d[p];
				p++;
				for (int j = 0; j < num2; j++)
				{
					EvSub evSub = new EvSub();
					evSub.subIndex = d[p];
					p++;
					p++;
					for (int k = 0; k < 6; k++)
					{
						evSub.words[k] = U16(d, p);
						p += 2;
					}
					evSub.dwords[0] = U32(d, p);
					p += 4;
					evSub.dwords[1] = U32(d, p);
					p += 4;
					int num3 = d[p];
					p++;
					for (int l = 0; l < num3; l++)
					{
						EvSubSub evSubSub = new EvSubSub();
						evSubSub.subsubIndex = d[p];
						p++;
						evSubSub.dialogPtr = d[p];
						p++;
						evSubSub.d1 = U16(d, p);
						p += 2;
						evSubSub.d2 = U16(d, p);
						p += 2;
						evSubSub.d3 = U16(d, p);
						p += 2;
						evSubSub.d4 = U16(d, p);
						p += 2;
						evSubSub.dw1 = U32(d, p);
						p += 4;
						evSubSub.dw2 = U32(d, p);
						p += 4;
						evSubSub.dw3 = U32(d, p);
						p += 4;
						evSub.items.Add(evSubSub);
					}
					evEvent.subs.Add(evSub);
				}
				list.Add(evEvent);
			}
			return list;
		}

		private static void LoadEvents(byte[] d, int p, EvMap m)
		{
			List<EvEvent> list = ParseEventList(d, p);
			for (int i = 0; i < list.Count; i++)
			{
				m.events[list[i].clickID] = list[i];
			}
		}

		private static void LoadPreEvents(byte[] d, int p, EvMap m)
		{
			List<EvEvent> list = ParseEventList(d, p);
			for (int i = 0; i < list.Count; i++)
			{
				m.preEvents.Add(list[i]);
			}
		}

		private static void LoadShops(byte[] d, int p, EvMap m)
		{
			int num = U16(d, p);
			p += 2;
			for (int i = 0; i < num; i++)
			{
				EvShopGroup evShopGroup = new EvShopGroup();
				evShopGroup.clickId = U16(d, p);
				p += 2;
				p += 20;
				evShopGroup.kind = d[p];
				p++;
				p += 2;
				int num2 = d[p];
				p++;
				for (int j = 0; j < num2; j++)
				{
					byte b = d[p];
					p++;
					ushort num3 = U16(d, p);
					p += 2;
					p += 2;
					if (b != 0 && num3 != 0 && !evShopGroup.items.ContainsKey(b))
					{
						evShopGroup.items[b] = num3;
					}
				}
				m.shops.Add(evShopGroup);
			}
		}

		private static void LoadBattleGroups(byte[] d, int p, EvMap m)
		{
			if (p < 0 || p + 2 > d.Length) return;
			int gcnt = U16(d, p);
			p += 2;
			for (int i = 0; i < gcnt; i++)
			{
				if (p + 39 > d.Length) break;
				EvBattleGroup bg = new EvBattleGroup();
				bg.groupId = U16(d, p);
				p += 2;
				p += 20; // name
				p += 12; // unk12
				p += 4;  // flags
				int mcnt = d[p];
				p++;
				for (int j = 0; j < mcnt; j++)
				{
					if (p + 3 > d.Length) break;
					ushort mobId = U16(d, p);
					p += 3; // mobId(2) + gridPos(1)
					if (mobId > 0)
					{
						bg.mobNpcIds.Add(mobId);
					}
				}
				if (p + 1 > d.Length) break;
				int acnt = d[p];
				p++;
				p += acnt * 3;
				if (p + 1 > d.Length) break;
				p += 1; // trailing byte
				if (bg.groupId > 0)
				{
					m.battleGroups[bg.groupId] = bg;
				}
			}
		}

		public static EvMap GetMap(ushort mapID)
		{
			EvMap value;
			return _maps.TryGetValue(mapID, out value) ? value : null;
		}

		public static EvNpc GetNpc(ushort mapID, ushort clickId)
		{
			EvMap map = GetMap(mapID);
			if (map == null)
			{
				return null;
			}
			EvNpc value;
			return map.npcs.TryGetValue(clickId, out value) ? value : null;
		}

		public static EvNpc GetDoor(ushort mapID, ushort clickId)
		{
			EvMap map = GetMap(mapID);
			if (map == null)
			{
				return null;
			}
			EvNpc value;
			return map.doors.TryGetValue(clickId, out value) ? value : null;
		}

		public static EvEvent GetEvent(ushort mapID, ushort clickID)
		{
			EvMap map = GetMap(mapID);
			if (map == null)
			{
				return null;
			}
			EvEvent value;
			return map.events.TryGetValue(clickID, out value) ? value : null;
		}

		public static List<EvGroundItem> GetGroundItems(ushort mapID)
		{
			EvMap map = GetMap(mapID);
			if (map == null)
			{
				return null;
			}
			return map.groundItems;
		}

		public static List<EvShopGroup> GetShops(ushort mapID)
		{
			EvMap map = GetMap(mapID);
			if (map == null)
			{
				return null;
			}
			return map.shops;
		}

		public static List<EvEvent> GetPreEvents(ushort mapID)
		{
			EvMap map = GetMap(mapID);
			if (map == null)
			{
				return null;
			}
			return map.preEvents;
		}

		public static EvBattleGroup GetBattleGroup(ushort mapID, ushort groupId)
		{
			EvMap map = GetMap(mapID);
			if (map == null || map.battleGroups == null)
			{
				return null;
			}
			EvBattleGroup bg;
			return map.battleGroups.TryGetValue(groupId, out bg) ? bg : null;
		}

		private static ushort U16(byte[] d, int p)
		{
			return (ushort)(d[p] | (d[p + 1] << 8));
		}

		private static uint U32(byte[] d, int p)
		{
			return (uint)(d[p] | (d[p + 1] << 8) | (d[p + 2] << 16) | (uint)(d[p + 3] << 24));
		}
	}
}
