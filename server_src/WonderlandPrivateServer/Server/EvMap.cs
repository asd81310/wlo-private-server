using System.Collections.Generic;

namespace Server
{
	public class EvBattleGroup
	{
		public ushort groupId;

		public List<ushort> mobNpcIds = new List<ushort>();
	}

	public class EvMap
	{
		public Dictionary<ushort, EvNpc> npcs = new Dictionary<ushort, EvNpc>();

		public Dictionary<ushort, EvNpc> doors = new Dictionary<ushort, EvNpc>();

		public Dictionary<ushort, EvEvent> events = new Dictionary<ushort, EvEvent>();

		public List<EvEvent> preEvents = new List<EvEvent>();

		public List<EvGroundItem> groundItems = new List<EvGroundItem>();

		public List<EvShopGroup> shops = new List<EvShopGroup>();

		public Dictionary<ushort, EvBattleGroup> battleGroups = new Dictionary<ushort, EvBattleGroup>();
	}
}
