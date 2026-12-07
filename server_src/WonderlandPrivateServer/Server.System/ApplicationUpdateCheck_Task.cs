using System;

namespace Server.System
{
	public class ApplicationUpdateCheck_Task : taskItem
	{
		public ApplicationUpdateCheck_Task(TimeSpan src)
			: base("Application Update", src)
		{
			systemTask = true;
		}

		protected override void TaskWrk()
		{
			if (cGlobal.Update_System != null)
			{
				DebugSystem.Write(DebugItemType.Info_Heavy, "Checking for Application Update");
				cGlobal.Update_System.CheckForUpdates_Application();
			}
		}
	}
}
