using System;

namespace Server.Task
{
	public class Application_Update_Warning : taskItem
	{
		public Application_Update_Warning(TimeSpan src)
			: base("Application Update Notification", src)
		{
		}

		protected override void TaskWrk()
		{
		}
	}
}
