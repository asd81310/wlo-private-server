using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using Game;
using Plugin;

namespace Server
{
	public class MapSystem
	{
		private PluginManager pluginList;

		private object _mapLock = new object();

		private volatile bool _stopMapThread;

		protected ConcurrentDictionary<ushort, GameMap> MapList = new ConcurrentDictionary<ushort, GameMap>();

		public MapSystem(PluginManager src)
		{
			pluginList = src;
			_stopMapThread = false;
			ConcurrentDictionary<ushort, GameMap> maps = EnsureMapDictionary(ref MapList);
			maps.Clear();
			Thread mapThread = new Thread(MapThrd);
			mapThread.Name = "MapSystemThread";
			mapThread.IsBackground = true;
			mapThread.Init();
		}

		~MapSystem()
		{
		}

		protected object EnsureMapLock()
		{
			if (_mapLock == null)
			{
				Interlocked.CompareExchange(ref _mapLock, new object(), null);
			}
			return _mapLock;
		}

		protected static ConcurrentDictionary<ushort, GameMap> EnsureMapDictionary(ref ConcurrentDictionary<ushort, GameMap> mapDict)
		{
			if (mapDict == null)
			{
				Interlocked.CompareExchange(ref mapDict, new ConcurrentDictionary<ushort, GameMap>(), null);
			}
			return mapDict;
		}

		protected void StopMapThread()
		{
			_stopMapThread = true;
		}

		private void MapThrd()
		{
			while (!_stopMapThread)
			{
				Thread.Sleep(250);
			}
		}

		protected GameMap ResolvePluginMap(ushort ID)
		{
			if (ID == 0 || pluginList == null || pluginList.MapList == null)
			{
				return null;
			}
			try
			{
				GameMap[] snapshot;
				lock (pluginList.MapList)
				{
					int count = pluginList.MapList.Count;
					snapshot = new GameMap[count];
					for (int i = 0; i < count; i++)
					{
						snapshot[i] = pluginList.MapList[i];
					}
				}
				GameMap matched = null;
				int matches = 0;
				for (int i = 0; i < snapshot.Length; i++)
				{
					GameMap candidate = snapshot[i];
					if (candidate != null && candidate.MapID == ID)
					{
						matched = candidate;
						matches++;
						if (matches > 1)
						{
							return null;
						}
					}
				}
				if (matches == 1 && matched != null)
				{
					return matched.Copy<GameMap>();
				}
			}
			catch (Exception ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "ResolvePluginMap", "MapSystem.cs", 0));
			}
			return null;
		}

		public virtual GameMap GetMap(ushort ID)
		{
			if (ID == 0)
			{
				return null;
			}
			ConcurrentDictionary<ushort, GameMap> maps = EnsureMapDictionary(ref MapList);
			GameMap existing;
			if (maps.TryGetValue(ID, out existing) && existing != null)
			{
				return existing;
			}
			lock (EnsureMapLock())
			{
				if (maps.TryGetValue(ID, out existing) && existing != null)
				{
					return existing;
				}
				GameMap created = ResolvePluginMap(ID);
				if (created == null)
				{
					created = new GenericMap(ID);
				}
				maps[ID] = created;
				return created;
			}
		}

		public virtual GameMap[] GetMapsSnapshot()
		{
			ConcurrentDictionary<ushort, GameMap> maps = EnsureMapDictionary(ref MapList);
			List<GameMap> snapshot = new List<GameMap>();
			foreach (GameMap map in maps.Values)
			{
				if (map != null)
				{
					snapshot.Add(map);
				}
			}
			return snapshot.ToArray();
		}

		public void TickMobWandering()
		{
			GameMap[] snapshot = GetMapsSnapshot();
			if (snapshot == null || snapshot.Length == 0)
			{
				return;
			}
			for (int i = 0; i < snapshot.Length; i++)
			{
				GenericMap gen = snapshot[i] as GenericMap;
				if (gen == null)
				{
					continue;
				}
				try
				{
					gen.TickMobWandering();
				}
				catch (Exception ex)
				{
					DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "TickMobWandering", "MapSystem.cs", 0));
				}
			}
		}
	}
}
