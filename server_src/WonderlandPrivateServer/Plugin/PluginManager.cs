using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using DataBase;
using Game;
using Network.ActionCodes;

namespace Plugin
{
	public class PluginManager : PluginHost
	{
		private readonly object mylock = new object();

		private readonly HashAlgorithm SHA1 = new SHA1Managed();

		private Dictionary<string, string> waitlist = new Dictionary<string, string>();

		public BindingList<AC> AcList = new BindingList<AC>();

		public BindingList<GameMap> MapList = new BindingList<GameMap>();

		private FileSystemWatcher folderwatch = new FileSystemWatcher();

		public GameDataBase gGameDataBase
		{
			get
			{
				return cGlobal.gGameDataBase;
			}
		}

		public CharacterDataBase gCharacterDataBase
		{
			get
			{
				return cGlobal.gCharacterDataBase;
			}
		}

		public UserDataBase gUserDataBase
		{
			get
			{
				return cGlobal.gUserDataBase;
			}
		}

		public WorldServerHost GameWorld
		{
			get
			{
				return cGlobal.gWorld;
			}
		}

		public MapHost gMapManager
		{
			get
			{
				return cGlobal.gWorld;
			}
		}

		public void Intialize()
		{
			string currentDirectory = Environment.CurrentDirectory;
			string path = Path.Combine(currentDirectory, "Maps");
			if (!Directory.Exists(path))
			{
				Directory.CreateDirectory(path);
			}
			folderwatch.Path = path;
			folderwatch.Filter = "*.dll";
			folderwatch.NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Attributes | NotifyFilters.Size | NotifyFilters.LastWrite | NotifyFilters.CreationTime;
			folderwatch.IncludeSubdirectories = true;
			folderwatch.EnableRaisingEvents = true;
			folderwatch.Deleted += folderwatch_Deleted;
			folderwatch.Created += folderwatch_Created;
			folderwatch.Changed += folderwatch_Changed;
			DebugSystem.Write("[PluginSystem][Info] - Scanning for Maps");
			ScanFolder();
		}

		private void folderwatch_Changed(object sender, FileSystemEventArgs e)
		{
			try
			{
				FileInfo fileInfo = new FileInfo(e.FullPath);
				Assembly assembly = Assembly.Load(File.ReadAllBytes(e.FullPath));
				Type[] types = assembly.GetTypes();
				if (types.Count((Type c) => typeof(GameMap).IsAssignableFrom(c)) <= 0)
				{
					return;
				}
				for (int i = 0; i < MapList.Count; i++)
				{
					if (MapList[i].FileID == fileInfo.Name && fileInfo.LastWriteTime > MapList[i].Lastwrite)
					{
						MapList[i] = (GameMap)Activator.CreateInstance(assembly.GetType(types.Single((Type c) => typeof(GameMap).IsAssignableFrom(c)).ToString()), this, new FileInfo(e.FullPath));
						DebugSystem.Write("[PluginSystem][Info] - Map " + MapList[i].MapID + " has been updated");
						break;
					}
				}
			}
			catch (Exception)
			{
			}
		}

		private void folderwatch_Created(object sender, FileSystemEventArgs e)
		{
			try
			{
				FileInfo file = new FileInfo(e.FullPath);
				Assembly assembly = Assembly.Load(File.ReadAllBytes(e.FullPath));
				Type[] types = assembly.GetTypes();
				if (types.Count((Type c) => typeof(GameMap).IsAssignableFrom(c)) > 0)
				{
					Type type = types.Single((Type c) => typeof(GameMap).IsAssignableFrom(c) && c.IsPublic);
					GameMap gameMap = (GameMap)Activator.CreateInstance(assembly.GetType(type.ToString()), this, new FileInfo(e.FullPath));
					if (MapList.Count((GameMap c) => c.FileID == file.Name) == 0)
					{
						MapList.Add(gameMap);
						DebugSystem.Write("[PluginSystem][Info] - Map " + gameMap.MapID + " has been loaded into the server");
					}
				}
			}
			catch
			{
			}
		}

		private void folderwatch_Deleted(object sender, FileSystemEventArgs e)
		{
			try
			{
				FileInfo o = new FileInfo(e.FullPath);
				if (MapList.Count((GameMap c) => c.FileID == o.Name) <= 0)
				{
					return;
				}
				lock (mylock)
				{
					GameMap gameMap = MapList.Single((GameMap c) => c.FileID == o.Name);
					MapList.Remove(gameMap);
					DebugSystem.Write("[PluginSystem][Info] - Map " + gameMap.MapID + " has been unloaded");
				}
			}
			catch
			{
			}
		}

		public void ScanFolder()
		{
			foreach (FileInfo item in new DirectoryInfo(folderwatch.Path).EnumerateFiles("*.dll", SearchOption.AllDirectories))
			{
				try
				{
					FileInfo file = new FileInfo(item.FullName);
					Assembly assembly = Assembly.Load(File.ReadAllBytes(item.FullName));
					Type[] types = assembly.GetTypes();
					if (types.Count((Type c) => typeof(GameMap).IsAssignableFrom(c)) > 0)
					{
						Type type = types.Single((Type c) => typeof(GameMap).IsAssignableFrom(c) && c.IsPublic);
						GameMap gameMap = (GameMap)Activator.CreateInstance(assembly.GetType(type.ToString()), this, item);
						if (MapList.Count((GameMap c) => c.FileID == file.Name) == 0)
						{
							MapList.Add(gameMap);
							DebugSystem.Write("[PluginSystem][Info] - Map " + gameMap.MapID + " has been loaded into the server");
						}
					}
				}
				catch
				{
				}
			}
			DebugSystem.Write("[PluginSystem][Info] - Found " + MapList.Count + " Maps");
		}

		public void Kill()
		{
			folderwatch.EnableRaisingEvents = false;
		}
	}
}
