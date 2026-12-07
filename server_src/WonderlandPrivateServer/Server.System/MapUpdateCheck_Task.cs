using System;

namespace Server.System
{
	public class MapUpdateCheck_Task : taskItem
	{
		public MapUpdateCheck_Task(TimeSpan src)
			: base("Map Update", src)
		{
			systemTask = true;
		}

		protected override void TaskWrk()
		{
			if (cGlobal.Update_System != null)
			{
				DebugSystem.Write(DebugItemType.Info_Heavy, "Checking for Map Updates");
				cGlobal.Update_System.CheckForUpdates_Map();
			}
		}
	}
}
