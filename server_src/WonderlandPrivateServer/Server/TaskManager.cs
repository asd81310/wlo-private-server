using System;
using System.ComponentModel;
using System.Linq;

namespace Server
{
	public class TaskManager
	{
		public BindingList<taskItem> TaskItems;

		public TaskManager()
		{
			TaskItems = new BindingList<taskItem>();
		}

		public void CreateTask(taskItem Task)
		{
			DebugSystem.Write(DebugItemType.Info_Heavy, "Creating new Task - " + Task.TaskName + " with interval -" + Task.Interval);
			if (TaskItems.Count((taskItem c) => c.TaskName == Task.TaskName) == 0)
			{
				TaskItems.Add(Task);
			}
		}

		public void ChangeInterval(string name, TimeSpan src)
		{
		}

		public void EndTask(string name)
		{
			DebugSystem.Write(DebugItemType.Info_Heavy, "Ending Task - " + name);
			if (TaskItems.Count((taskItem c) => c.TaskName == name) > 0)
			{
				TaskItems.Remove(TaskItems.Single((taskItem c) => c.TaskName == name));
			}
		}

		public void onUpdateTick()
		{
			for (int i = 0; i < TaskItems.Count; i++)
			{
				if (!TaskItems[i].SystemTask && TaskItems[i].EndofLife <= DateTime.Now)
				{
					EndTask(TaskItems[i].TaskName);
				}
			}
			foreach (taskItem taskItem in TaskItems)
			{
				taskItem.onRefresh();
			}
		}

		public void onUpdateGuiTick()
		{
			foreach (taskItem taskItem in TaskItems)
			{
				taskItem.onRefreshGui();
			}
		}
	}
}
