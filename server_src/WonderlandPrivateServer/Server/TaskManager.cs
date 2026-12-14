using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text;

namespace Server
{
	public class TaskManager
	{
		public static bool AlwaysAllowScheduledEvents = true;

		private static readonly object _eventToggleLock = new object();

		private static readonly string[] OrderedEventKeys = new string[]
		{
			"12houses",
			"20stage",
			"dragonboat",
			"summer",
			"halloween",
			"christmas",
			"lantern",
			"ghost"
		};

		private static readonly Dictionary<string, string> EventDisplayNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
		{
			{ "12houses", "黃金十二宮" },
			{ "20stage", "勇闖20關" },
			{ "dragonboat", "端午" },
			{ "summer", "夏日" },
			{ "halloween", "萬聖" },
			{ "christmas", "聖誕" },
			{ "lantern", "元宵" },
			{ "ghost", "中元" }
		};

		private static readonly Dictionary<string, bool> EventToggleStates = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase)
		{
			{ "12houses", true },
			{ "20stage", true },
			{ "dragonboat", false },
			{ "summer", false },
			{ "halloween", false },
			{ "christmas", false },
			{ "lantern", false },
			{ "ghost", false }
		};

		public static bool IsEventEnabled(string key)
		{
			if (string.IsNullOrWhiteSpace(key))
			{
				return false;
			}
			string norm = key.Trim();
			lock (_eventToggleLock)
			{
				bool enabled;
				if (EventToggleStates.TryGetValue(norm, out enabled))
				{
					return enabled;
				}
			}
			return false;
		}

		public static bool SetEventEnabled(string key, bool enabled)
		{
			if (string.IsNullOrWhiteSpace(key))
			{
				return false;
			}
			string norm = key.Trim();
			lock (_eventToggleLock)
			{
				if (!EventToggleStates.ContainsKey(norm))
				{
					return false;
				}
				EventToggleStates[norm] = enabled;
				return true;
			}
		}

		public static string GetEventStatusSummary()
		{
			StringBuilder sb = new StringBuilder();
			lock (_eventToggleLock)
			{
				for (int i = 0; i < OrderedEventKeys.Length; i++)
				{
					string k = OrderedEventKeys[i];
					string label;
					if (!EventDisplayNames.TryGetValue(k, out label))
					{
						label = k;
					}
					bool on;
					EventToggleStates.TryGetValue(k, out on);
					if (i > 0)
					{
						sb.Append(", ");
					}
					sb.Append(k);
					sb.Append("(");
					sb.Append(label);
					sb.Append(")=");
					sb.Append(on ? "ON" : "OFF");
				}
			}
			return sb.ToString();
		}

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
