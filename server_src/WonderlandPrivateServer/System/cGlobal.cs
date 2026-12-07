using System.Diagnostics;
using System.Reflection;
using DataBase;
using DataFiles;
using Server;
using Server.Config;
using Server.System;

namespace System
{
	internal static class cGlobal
	{
		public static bool Run;

		public static Settings SrvSettings;

		public static CharacterDataBase gCharacterDataBase;

		public static UserDataBase gUserDataBase;

		public static GameDataBase gGameDataBase;

		public static PhxItemDat ItemDatManager;

		public static LoginServer gLoginServer;

		public static WorldServer gWorld;

		public static TaskManager ApplicationTasks;

		public static UpdateSystem Update_System;

		public static string SrvVersion
		{
			get
			{
				return new Version(FileVersionInfo.GetVersionInfo(Assembly.GetExecutingAssembly().Location).FileVersion).ToString();
			}
		}
	}
}
