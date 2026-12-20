#define DEBUG
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace Server
{
	public class EvBattleAlly
	{
		public ushort NpcID;

		// In eve.Emg sec[8], each 3-byte ally entry is (u16 npcId, u8 gridPos/param).
		public byte GridPos;

		public byte Level
		{
			get { return GridPos; }
			set { GridPos = value; }
		}
	}

	public class EvBattleGroupEx : EvBattleGroup
	{
		// 4-byte battle flags from eve.Emg sec[8] (+34):
		// byte0 (0x000000FF): battle category (1=normal/wild, 2=quest/event, 3=major boss/trial)
		// byte1 (0x0000FF00): background/scene param
		// byte3 (0xFF000000): special battle flags (0x01=NoFlee/arena)
		public const uint FlagNoFlee = 0x01000000u;
		public const uint FlagMustLose = 0x02000000u;
		public const uint FlagBoss = 0x04000000u;

		public List<EvBattleAlly> Allies = new List<EvBattleAlly>();

		public uint Flags;

		public byte TrailingByte;

		public byte BattleCategory
		{
			get { return (byte)(Flags & 0xFFu); }
		}

		public static bool IsNoFleeFlags(uint flags)
		{
			return (flags & FlagNoFlee) != 0u;
		}

		public static bool IsMustLoseFlags(uint flags)
		{
			return (flags & FlagMustLose) != 0u;
		}

		public static bool IsBossFlags(uint flags)
		{
			return (flags & FlagBoss) != 0u || (flags & 0xFFu) == 3u;
		}

		public bool NoFlee
		{
			get { return IsNoFleeFlags(Flags); }
		}

		public bool MustLose
		{
			get { return IsMustLoseFlags(Flags); }
		}

		public bool IsBossFlag
		{
			get { return IsBossFlags(Flags); }
		}
	}

	public class EvActionGroupItem
	{
		public ushort ItemIndex;

		public byte Weight;
	}

	public class EvActionGroup
	{
		public ushort GroupId;

		public byte Mode;

		public ushort EventId;

		public ushort SubIndex;

		public List<EvActionGroupItem> Items = new List<EvActionGroupItem>();
	}

	public static class EveEventLoader
	{
		private class MapEntry
		{
			public ushort mapID;

			public uint dataptr;

			public ushort datalen;
		}

		private static Dictionary<ushort, EvMap> _maps = new Dictionary<ushort, EvMap>();

		private static Dictionary<ushort, Dictionary<ushort, EvActionGroup>> _actionGroups = new Dictionary<ushort, Dictionary<ushort, EvActionGroup>>();

		public static bool Loaded { get; private set; }

		public static int MapCount
		{
			get
			{
				Dictionary<ushort, EvMap> maps = _maps;
				return (maps != null) ? maps.Count : 0;
			}
		}

		public static bool Load(string filename)
		{
			if (string.IsNullOrEmpty(filename) || !File.Exists(filename))
			{
				return false;
			}
			Dictionary<ushort, EvMap> dictionary = new Dictionary<ushort, EvMap>();
			Dictionary<ushort, Dictionary<ushort, EvActionGroup>> actionGroupsDict = new Dictionary<ushort, Dictionary<ushort, EvActionGroup>>();
			try
			{
				byte[] d = File.ReadAllBytes(filename);
				if (d == null || d.Length < 12)
				{
					return false;
				}
				int num = 8;
				uint num2 = U32(d, num);
				num += 4;
				if (num2 == 0 || (long)num2 * 10L > (long)(d.Length - num))
				{
					return false;
				}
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
						long mapEnd = (long)item.dataptr + (long)item.datalen;
						if (item.datalen < 44 || mapEnd > d.Length)
						{
							dictionary[item.mapID] = evMap;
							continue;
						}
						int num4 = (int)(mapEnd - 44L);
						if (num4 < 0 || num4 + 40 > d.Length)
						{
							dictionary[item.mapID] = evMap;
							continue;
						}
						uint npcOff = U32(d, num4);
						uint doorOff = U32(d, num4 + 4);
						uint num5 = U32(d, num4 + 12);
						uint eventOff = U32(d, num4 + 16);
						uint actionGroupOff = U32(d, num4 + 20);
						uint num6 = U32(d, num4 + 28);
						uint battleOff = U32(d, num4 + 32);
						uint preOff = U32(d, num4 + 36);
						long p = (long)item.dataptr + (long)npcOff;
						if (p >= 0 && p + 2L <= d.Length)
						{
							LoadNpcs(d, (int)p, evMap);
						}
						if (doorOff != 0)
						{
							long doorPos = (long)item.dataptr + (long)doorOff;
							if (doorPos >= 0 && doorPos + 2L <= d.Length)
							{
								LoadDoors(d, (int)doorPos, evMap);
							}
						}
						if (num5 != 0)
						{
							long groundPos = (long)item.dataptr + (long)num5;
							if (groundPos >= 0 && groundPos + 2L <= d.Length)
							{
								LoadGroundItems(d, (int)groundPos, evMap);
							}
						}
						long p2 = (long)item.dataptr + (long)eventOff;
						if (p2 >= 0 && p2 + 2L <= d.Length)
						{
							LoadEvents(d, (int)p2, evMap);
						}
						if (actionGroupOff != 0)
						{
							long actionGroupPos = (long)item.dataptr + (long)actionGroupOff;
							if (actionGroupPos >= 0 && actionGroupPos + 2L <= d.Length)
							{
								Dictionary<ushort, EvActionGroup> mapGroups = LoadActionGroups(d, (int)actionGroupPos);
								if (mapGroups != null && mapGroups.Count > 0)
								{
									actionGroupsDict[item.mapID] = mapGroups;
								}
							}
						}
						if (num6 != 0)
						{
							long shopPos = (long)item.dataptr + (long)num6;
							if (shopPos >= 0 && shopPos + 2L <= d.Length)
							{
								LoadShops(d, (int)shopPos, evMap);
							}
						}
						if (battleOff != 0)
						{
							long battlePos = (long)item.dataptr + (long)battleOff;
							if (battlePos >= 0 && battlePos + 2L <= d.Length)
							{
								LoadBattleGroups(d, (int)battlePos, evMap);
							}
						}
						if (preOff != 0)
						{
							long prePos = (long)item.dataptr + (long)preOff;
							if (prePos >= 0 && prePos + 2L <= d.Length)
							{
								LoadPreEvents(d, (int)prePos, evMap);
							}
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
			_actionGroups = actionGroupsDict;
			Loaded = true;
			return true;
		}

		private static void LoadNpcs(byte[] d, int p, EvMap m)
		{
			if (d == null || m == null || p < 0 || p + 2 > d.Length) return;
			int num = U16(d, p);
			p += 2;
			for (int i = 0; i < num; i++)
			{
				if (p + 32 > d.Length) break;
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
				if (p + num2 + 1 > d.Length) break;
				for (int j = 0; j < num2; j++)
				{
					evNpc.ev.Add(d[p + j]);
				}
				p += num2;
				int num3 = d[p];
				p++;
				if (p + num3 + 9 > d.Length) break;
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
				if (p + num4 * 12 + 14 > d.Length) break;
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
				if (p + num5 * 92 + 8 > d.Length) break;
				p += num5 * 92;
				p += 8;
				m.npcs[evNpc.clickId] = evNpc;
			}
		}

		private static void LoadDoors(byte[] d, int p, EvMap m)
		{
			if (d == null || m == null || p < 0 || p + 2 > d.Length) return;
			int count = U16(d, p);
			p += 2;
			for (int i = 0; i < count; i++)
			{
				if (p + 32 > d.Length) break;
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
				if (p + evCount + 1 > d.Length) break;
				for (int j = 0; j < evCount; j++)
				{
					door.ev.Add(d[p + j]);
				}
				p += evCount;
				int extraCount = d[p];
				p++;
				if (p + extraCount + 18 > d.Length) break;
				p += extraCount;
				p += 18;
				m.doors[door.clickId] = door;
			}
		}

		private static void LoadGroundItems(byte[] d, int p, EvMap m)
		{
			if (d == null || m == null || p < 0 || p + 2 > d.Length) return;
			int num = U16(d, p);
			p += 2;
			for (int i = 0; i < num; i++)
			{
				if (p + 32 > d.Length) break;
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
				if (p + num2 + 1 > d.Length) break;
				p += num2;
				int num3 = d[p];
				p++;
				if (p + num3 + 12 > d.Length) break;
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
			if (d == null || p < 0 || p + 2 > d.Length) return list;
			int num = U16(d, p);
			p += 2;
			for (int i = 0; i < num; i++)
			{
				if (p + 24 > d.Length) break;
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
					if (p + 23 > d.Length) break;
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
						if (p + 22 > d.Length) break;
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

		private static Dictionary<ushort, EvActionGroup> LoadActionGroups(byte[] d, int p)
		{
			Dictionary<ushort, EvActionGroup> groups = new Dictionary<ushort, EvActionGroup>();
			if (d == null || p < 0 || p + 2 > d.Length) return groups;
			int count = U16(d, p);
			p += 2;
			for (int i = 0; i < count; i++)
			{
				if (p + 29 > d.Length) break;
				EvActionGroup grp = new EvActionGroup();
				grp.GroupId = U16(d, p);
				p += 2;
				p += 20; // name (u8 len + 19B Big5)
				grp.Mode = d[p];
				p++;
				grp.EventId = U16(d, p);
				p += 2;
				grp.SubIndex = U16(d, p);
				p += 2;
				int itemCount = U16(d, p);
				p += 2;
				if (p + itemCount * 3 > d.Length) break;
				for (int j = 0; j < itemCount; j++)
				{
					EvActionGroupItem agi = new EvActionGroupItem();
					agi.ItemIndex = U16(d, p);
					p += 2;
					agi.Weight = d[p];
					p++;
					grp.Items.Add(agi);
				}
				if (grp.GroupId > 0)
				{
					groups[grp.GroupId] = grp;
				}
			}
			return groups;
		}

		private static void LoadShops(byte[] d, int p, EvMap m)
		{
			if (d == null || m == null || p < 0 || p + 2 > d.Length) return;
			int num = U16(d, p);
			p += 2;
			for (int i = 0; i < num; i++)
			{
				if (p + 26 > d.Length) break;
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
					if (p + 5 > d.Length) break;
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
			if (d == null || m == null || p < 0 || p + 2 > d.Length) return;
			int gcnt = U16(d, p);
			p += 2;
			for (int i = 0; i < gcnt; i++)
			{
				if (p + 39 > d.Length) break;
				EvBattleGroupEx bg = new EvBattleGroupEx();
				bg.groupId = U16(d, p);
				p += 2;
				p += 20; // name
				p += 12; // unk12
				bg.Flags = U32(d, p);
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
				if (p + acnt * 3 + 1 > d.Length) break;
				for (int j = 0; j < acnt; j++)
				{
					ushort allyId = U16(d, p);
					byte allyParam = d[p + 2];
					p += 3; // allyNpcId(2) + gridPos/param(1)
					if (allyId > 0)
					{
						EvBattleAlly ally = new EvBattleAlly();
						ally.NpcID = allyId;
						ally.GridPos = allyParam;
						bg.Allies.Add(ally);
					}
				}
				bg.TrailingByte = d[p];
				p += 1; // trailing byte
				if (bg.groupId > 0)
				{
					m.battleGroups[bg.groupId] = bg;
				}
			}
		}

		public static EvMap GetMap(ushort mapID)
		{
			if (!Loaded || mapID == 0)
			{
				return null;
			}
			Dictionary<ushort, EvMap> maps = _maps;
			if (maps == null)
			{
				return null;
			}
			EvMap value;
			return maps.TryGetValue(mapID, out value) ? value : null;
		}

		public static EvNpc GetNpc(ushort mapID, ushort clickId)
		{
			if (clickId == 0)
			{
				return null;
			}
			EvMap map = GetMap(mapID);
			if (map == null || map.npcs == null)
			{
				return null;
			}
			EvNpc value;
			return map.npcs.TryGetValue(clickId, out value) ? value : null;
		}

		public static EvNpc GetDoor(ushort mapID, ushort clickId)
		{
			if (clickId == 0)
			{
				return null;
			}
			EvMap map = GetMap(mapID);
			if (map == null || map.doors == null)
			{
				return null;
			}
			EvNpc value;
			return map.doors.TryGetValue(clickId, out value) ? value : null;
		}

		public static EvEvent GetEvent(ushort mapID, ushort clickID)
		{
			if (clickID == 0)
			{
				return null;
			}
			EvMap map = GetMap(mapID);
			if (map == null || map.events == null)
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
			if (groupId == 0)
			{
				return null;
			}
			EvMap map = GetMap(mapID);
			if (map == null || map.battleGroups == null)
			{
				return null;
			}
			EvBattleGroup bg;
			return map.battleGroups.TryGetValue(groupId, out bg) ? bg : null;
		}

		public static EvBattleGroupEx GetBattleGroupEx(ushort mapID, ushort groupId)
		{
			return GetBattleGroup(mapID, groupId) as EvBattleGroupEx;
		}

		public static EvActionGroup GetActionGroup(ushort mapID, ushort groupId)
		{
			if (!Loaded || mapID == 0 || groupId == 0)
			{
				return null;
			}
			Dictionary<ushort, Dictionary<ushort, EvActionGroup>> allGroups = _actionGroups;
			if (allGroups == null)
			{
				return null;
			}
			Dictionary<ushort, EvActionGroup> mapGroups;
			if (!allGroups.TryGetValue(mapID, out mapGroups) || mapGroups == null)
			{
				return null;
			}
			EvActionGroup grp;
			return mapGroups.TryGetValue(groupId, out grp) ? grp : null;
		}

		public static List<ushort> GetAllMapIds()
		{
			List<ushort> ids = new List<ushort>();
			if (!Loaded)
			{
				return ids;
			}
			Dictionary<ushort, EvMap> maps = _maps;
			if (maps == null)
			{
				return ids;
			}
			foreach (ushort mapId in maps.Keys)
			{
				ids.Add(mapId);
			}
			return ids;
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
