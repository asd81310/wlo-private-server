using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Game;

namespace Wonderland_Private_Server.UI
{
	public class ShutDown_Dialog : Form
	{
		private bool isupdating;

		private ManualResetEvent block = new ManualResetEvent(false);

		private string dispMsg = "";

		private int perct = 0;

		private int maxperct = 100;

		private IContainer components = null;

		private ProgressBar progressBar1;

		private Label label1;

		private System.Windows.Forms.Timer timer1;

		public ShutDown_Dialog()
		{
			InitializeComponent();
			timer1.Start();
		}

		private async void ShutDown_Dialog_Load(object sender, EventArgs e)
		{
			dispMsg = "Preparing to Shutdown";
			Task task = new Task(delegate
			{
				int num = 0;
				dispMsg = "Saving Settings";
				cGlobal.SrvSettings.SaveSettings(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData) + "\\PServer\\Config.settings.wlo");
				dispMsg = "Stopping Tcp Listener";
				cGlobal.gLoginServer.Kill();
				dispMsg = "Disconnecting and saving Player info Remaining..";
				if (cGlobal.gCharacterDataBase != null)
				{
					List<Player> onlinePlayers = cGlobal.gCharacterDataBase.GetAllOnlinePlayers();
					for (int i = 0; i < onlinePlayers.Count; i++)
					{
						Player pl = onlinePlayers[i];
						if (pl == null) continue;
						try { cGlobal.gCharacterDataBase.OnCharacterLeave(pl); } catch { }
						try { pl.Disconnect(); } catch { }
					}
				}
				dispMsg = "Shutting Down Server";
				cGlobal.gWorld.Kill();
				perct += 10;
				perct = 100;
				dispMsg = "Server Shutdown Completed..";
				Thread.Sleep(1500);
				Invoke((Action)delegate
				{
					Close();
				});
			});
			task.Start();
		}

		private void timer1_Tick(object sender, EventArgs e)
		{
			label1.Text = dispMsg;
			progressBar1.Maximum = maxperct;
			progressBar1.Value = perct;
		}

		private void ShutDown_Dialog_FormClosing(object sender, FormClosingEventArgs e)
		{
			timer1.Stop();
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing && components != null)
			{
				components.Dispose();
			}
			base.Dispose(disposing);
		}

		private void InitializeComponent()
		{
			this.components = new System.ComponentModel.Container();
			this.progressBar1 = new System.Windows.Forms.ProgressBar();
			this.label1 = new System.Windows.Forms.Label();
			this.timer1 = new System.Windows.Forms.Timer(this.components);
			base.SuspendLayout();
			this.progressBar1.Location = new System.Drawing.Point(1, 23);
			this.progressBar1.Name = "progressBar1";
			this.progressBar1.Size = new System.Drawing.Size(444, 23);
			this.progressBar1.TabIndex = 0;
			this.label1.AutoSize = true;
			this.label1.BackColor = System.Drawing.Color.Transparent;
			this.label1.Font = new System.Drawing.Font("Microsoft Sans Serif", 8.25f, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, 0);
			this.label1.ForeColor = System.Drawing.Color.White;
			this.label1.Location = new System.Drawing.Point(-2, 7);
			this.label1.Name = "label1";
			this.label1.Size = new System.Drawing.Size(41, 13);
			this.label1.TabIndex = 1;
			this.label1.Text = "label1";
			this.timer1.Enabled = true;
			this.timer1.Interval = 1;
			this.timer1.Tick += new System.EventHandler(timer1_Tick);
			base.AutoScaleDimensions = new System.Drawing.SizeF(6f, 13f);
			base.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
			this.BackColor = System.Drawing.SystemColors.ActiveCaptionText;
			base.ClientSize = new System.Drawing.Size(447, 48);
			base.Controls.Add(this.label1);
			base.Controls.Add(this.progressBar1);
			base.FormBorderStyle = System.Windows.Forms.FormBorderStyle.None;
			base.Name = "ShutDown_Dialog";
			base.StartPosition = System.Windows.Forms.FormStartPosition.Manual;
			this.Text = "ShutDown_Dialog";
			base.TopMost = true;
			base.FormClosing += new System.Windows.Forms.FormClosingEventHandler(ShutDown_Dialog_FormClosing);
			base.Load += new System.EventHandler(ShutDown_Dialog_Load);
			base.ResumeLayout(false);
			base.PerformLayout();
		}
	}
}
