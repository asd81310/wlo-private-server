using System;

namespace Server.Task
{
	public class Application_UpdateTask : taskItem
	{
		public Application_UpdateTask(TimeSpan src)
			: base("Updating Application", src)
		{
		}

		protected override void TaskWrk()
		{
		}
	}
}
