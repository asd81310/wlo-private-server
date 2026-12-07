using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Gui.Update;
using GupdtSrv;
using Octokit;

namespace Server.System
{
	public class UpdateSystem
	{
		public Version AppVer;

		private gitClient GitClient;

		private WebClient webclient;

		private Release LatestVer;

		public Form MainFrm { internal get; set; }

		public FlowLayoutPanel AppUpdtPanel { internal get; set; }

		public FlowLayoutPanel MapUpdtPanel { internal get; set; }

		public UpdateSystem()
		{
			string location = Assembly.GetExecutingAssembly().Location;
			string fileVersion = FileVersionInfo.GetVersionInfo(location).FileVersion;
			AppVer = string.IsNullOrEmpty(fileVersion) ? new Version(1, 0, 0, 0) : new Version(fileVersion);
			DebugSystem.Write("[Init] - Local mode: remote Git update checks disabled.");
		}

		public void CheckForUpdates_Map()
		{
		}

		public void CheckForUpdates_Application()
		{
		}

		private void GitClient_onNewUpdate(string repo, Release latest, List<Release> listofupdates)
		{
			if (repo == null || !(repo == "Wonderland-Private-Server"))
			{
				return;
			}
			MainFrm.BeginInvoke((Action)delegate
			{
				AppUpdtPanel.SuspendLayout();
				AppUpdtPanel.Controls.Clear();
				LatestVer = latest;
				foreach (Release item in from c in listofupdates
					where c.TagName != null
					orderby new Version(c.TagName) descending
					select c)
				{
					AppUpdtPanel.Controls.Add(new GitUpdateItem(AppVer, item));
				}
				AppUpdtPanel.ResumeLayout();
				AppUpdtPanel.Refresh();
			});
		}

		private void client_infopipe(object sender, string e)
		{
			DebugSystem.Write(DebugItemType.Info_Heavy, "GitUpdate: " + e);
		}

		private void client_onError(object sender, Exception e)
		{
			DebugSystem.Write(new ExceptionData(e, ExceptionSeverity.Error, "client_onError", "d:\\Wonderland-Private-Server-Develop\\Src\\Server\\System\\UpdateSystem.cs", 162));
		}
	}
}
