using System;
using System.ComponentModel;
using System.Linq;

namespace Server
{
	public class TaskManager
	{
		public static bool AlwaysAllowScheduledEvents = true;

		private readonly object _taskLock = new object();

		public BindingList<taskItem> TaskItems;

		public TaskManager()
		{
			TaskItems = new BindingList<taskItem>();
		}

		public void CreateTask(taskItem Task)
		{
			if (Task == null) return;
			DebugSystem.Write(DebugItemType.Info_Heavy, "Creating new Task - " + Task.TaskName + " with interval -" + Task.Interval);
			lock (_taskLock)
			{
				if (TaskItems.Count((taskItem c) => c.TaskName == Task.TaskName) == 0)
				{
					TaskItems.Add(Task);
				}
			}
		}

		public void ChangeInterval(string name, TimeSpan src)
		{
		}

		public void EndTask(string name)
		{
			DebugSystem.Write(DebugItemType.Info_Heavy, "Ending Task - " + name);
			lock (_taskLock)
			{
				for (int i = TaskItems.Count - 1; i >= 0; i--)
				{
					if (TaskItems[i].TaskName == name)
					{
						TaskItems.RemoveAt(i);
						break;
					}
				}
			}
		}

		public void onUpdateTick()
		{
			taskItem[] snapshot;
			lock (_taskLock)
			{
				for (int i = TaskItems.Count - 1; i >= 0; i--)
				{
					if (!TaskItems[i].SystemTask && TaskItems[i].EndofLife <= DateTime.Now)
					{
						TaskItems.RemoveAt(i);
					}
				}
				snapshot = TaskItems.ToArray();
			}
			for (int i = 0; i < snapshot.Length; i++)
			{
				snapshot[i].onRefresh();
			}
		}

		public void onUpdateGuiTick()
		{
			taskItem[] snapshot;
			lock (_taskLock)
			{
				snapshot = TaskItems.ToArray();
			}
			for (int i = 0; i < snapshot.Length; i++)
			{
				snapshot[i].onRefreshGui();
			}
		}
	}
}
