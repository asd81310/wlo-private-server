using System.Collections.Concurrent;
using System.Linq;
using System.Threading;
using Game;
using Plugin;

namespace Server
{
	public class MapSystem
	{
		private PluginManager pluginList;

		protected ConcurrentDictionary<ushort, GameMap> MapList = new ConcurrentDictionary<ushort, GameMap>();

		public MapSystem(PluginManager src)
		{
			pluginList = src;
			MapList.Clear();
			new Thread(MapThrd)
			{
				Name = "MapSystemThread"
			}.Init();
		}

		~MapSystem()
		{
		}

		private void MapThrd()
		{
			while (true)
			{
				Thread.Sleep(250);
				bool flag = true;
			}
		}

		protected virtual GameMap GetMap(ushort ID)
		{
			if (pluginList != null && pluginList.MapList.Count((GameMap c) => c.MapID == ID) == 1)
			{
				return pluginList.MapList.Single((GameMap c) => c.MapID == ID).Copy<GameMap>();
			}
			return null;
		}
	}
}
