using System;
using System.ComponentModel;
using System.Threading;
using System.Windows.Forms;

namespace Server
{
	public class taskItem : INotifyPropertyChanged
	{
		private bool update;

		protected string taskname;

		private TimeSpan interval;

		public DateTime Createdat;

		public DateTime EndofLife;

		protected DateTime RanAt;

		protected DateTime nextExec;

		protected DateTime guidelay;

		protected string status;

		protected bool systemTask;

		private Thread tskwrk;

		[Browsable(false)]
		public bool SystemTask
		{
			get
			{
				return systemTask;
			}
		}

		public string TaskName
		{
			get
			{
				return taskname;
			}
			set
			{
				taskname = value;
			}
		}

		public string Interval
		{
			get
			{
				return string.Format("Every {0}", TimeStringFormat(interval));
			}
		}

		public string LastExecution
		{
			get
			{
				if (RanAt == default(DateTime))
				{
					return "Did not Run";
				}
				return RanAt.ToShortTimeString();
			}
		}

		public string NextExecution
		{
			get
			{
				return string.Format("{0}", TimeStringFormat(TimeDifference(DateTime.Now, nextExec)));
			}
		}

		public string Status
		{
			get
			{
				return status;
			}
			set
			{
				status = value;
			}
		}

		public event PropertyChangedEventHandler PropertyChanged;

		public taskItem(string name, TimeSpan time = default(TimeSpan))
		{
			Createdat = DateTime.Now;
			taskname = name;
			if (time == default(TimeSpan))
			{
				interval = new TimeSpan(0, 0, 30);
			}
			else
			{
				interval = time;
			}
			nextExec = DateTime.Now.Add(interval);
		}

		public void onRefreshGui()
		{
			if (guidelay < DateTime.Now)
			{
				guidelay = DateTime.Now.AddSeconds(1.0);
				if (this.PropertyChanged != null)
				{
					this.PropertyChanged(this, new PropertyChangedEventArgs("Interval"));
					this.PropertyChanged(this, new PropertyChangedEventArgs("LastExecution"));
					this.PropertyChanged(this, new PropertyChangedEventArgs("NextExecution"));
					this.PropertyChanged(this, new PropertyChangedEventArgs("Status"));
				}
			}
		}

		public virtual void onRetry()
		{
			if (tskwrk != null)
			{
				MessageBox.Show("Task already Running");
				return;
			}
			nextExec = default(DateTime);
			RanAt = DateTime.Now;
			tskwrk = new Thread(TaskWrk);
			tskwrk.Name = taskname;
			tskwrk.Init();
		}

		public virtual void onCancel()
		{
			if (tskwrk == null)
			{
				MessageBox.Show("Task not running");
			}
			else if (tskwrk.IsAlive)
			{
				tskwrk.Abort();
			}
		}

		public virtual void onRefresh()
		{
			if (update)
			{
				return;
			}
			update = true;
			if (nextExec <= DateTime.Now && tskwrk == null)
			{
				RanAt = DateTime.Now;
				tskwrk = new Thread(TaskWrk);
				tskwrk.Name = taskname;
				tskwrk.Init();
				status = "Running";
			}
			else if (tskwrk != null)
			{
				if (tskwrk.ThreadState == ThreadState.AbortRequested || tskwrk.ThreadState == ThreadState.StopRequested || tskwrk.ThreadState == ThreadState.Aborted)
				{
					status = "Cancelled";
					tskwrk = null;
					nextExec = DateTime.Now.Add(interval);
				}
				else if (tskwrk.ThreadState == ThreadState.Running)
				{
					status = "Running";
				}
				else if (tskwrk.ThreadState == ThreadState.Stopped)
				{
					status = "Completed";
					tskwrk = null;
					nextExec = DateTime.Now.Add(interval);
				}
			}
			update = false;
		}

		private TimeSpan TimeDifference(DateTime old, DateTime cur)
		{
			return cur - old;
		}

		private string TimeStringFormat(TimeSpan src)
		{
			return string.Format("{0}{1}{2}{3}{4}{5}{6}{7}", (src.Hours > 0) ? src.Hours.ToString() : "", (src.Hours > 0) ? "h" : "", (src.Minutes > 0 && src.Hours > 0) ? ":" : "", (src.Minutes > 0) ? src.Minutes.ToString() : "", (src.Minutes > 0) ? "m" : "", (src.Seconds > 0 && src.Minutes > 0) ? ":" : "", (src.Seconds > 0) ? src.Seconds.ToString() : "", (src.Seconds > 0) ? "s" : "");
		}

		protected virtual void TaskWrk()
		{
		}
	}
}
