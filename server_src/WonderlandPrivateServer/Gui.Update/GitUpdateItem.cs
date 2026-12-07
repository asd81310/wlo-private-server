using System;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;
using Octokit;
using Wonderland_Private_Server.Properties;

namespace Gui.Update
{
	public class GitUpdateItem : UserControl
	{
		private IContainer components = null;

		private System.Windows.Forms.Label label1;

		private Button button1;

		private PictureBox pictureBox1;

		private TextBox textBox1;

		public GitUpdateItem(Version curver, Release gitrelease)
		{
			InitializeComponent();
			textBox1.Text = gitrelease.Body;
			label1.Text = string.Format("{0} - {1}", gitrelease.TagName, gitrelease.PublishedAt.HasValue ? gitrelease.PublishedAt.Value.UtcDateTime.ToShortDateString() : "TBA");
			if (gitrelease.Prerelease)
			{
				pictureBox1.Visible = false;
				button1.Visible = false;
			}
			else if (curver < new Version((gitrelease.TagName.Split('.').Length < 4) ? (gitrelease.TagName + ".0") : gitrelease.TagName))
			{
				pictureBox1.Visible = false;
			}
			else if (curver > new Version((gitrelease.TagName.Split('.').Length < 4) ? (gitrelease.TagName + ".0") : gitrelease.TagName))
			{
				pictureBox1.Visible = false;
				button1.Visible = false;
			}
			else if (curver == new Version((gitrelease.TagName.Split('.').Length < 4) ? (gitrelease.TagName + ".0") : gitrelease.TagName))
			{
				button1.Visible = false;
			}
		}

		private void GitUpdateItem_Load(object sender, EventArgs e)
		{
		}

		private void button1_Click(object sender, EventArgs e)
		{
			MessageBox.Show("Not coded yet!!!");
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
			this.label1 = new System.Windows.Forms.Label();
			this.textBox1 = new System.Windows.Forms.TextBox();
			this.pictureBox1 = new System.Windows.Forms.PictureBox();
			this.button1 = new System.Windows.Forms.Button();
			((System.ComponentModel.ISupportInitialize)this.pictureBox1).BeginInit();
			base.SuspendLayout();
			this.label1.AutoSize = true;
			this.label1.Font = new System.Drawing.Font("Microsoft Sans Serif", 11f, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, 0);
			this.label1.Location = new System.Drawing.Point(3, 5);
			this.label1.Name = "label1";
			this.label1.Size = new System.Drawing.Size(52, 18);
			this.label1.TabIndex = 0;
			this.label1.Text = "label1";
			this.textBox1.Location = new System.Drawing.Point(0, 30);
			this.textBox1.Multiline = true;
			this.textBox1.Name = "textBox1";
			this.textBox1.ScrollBars = System.Windows.Forms.ScrollBars.Vertical;
			this.textBox1.Size = new System.Drawing.Size(357, 52);
			this.textBox1.TabIndex = 3;
			this.pictureBox1.Image = Wonderland_Private_Server.Properties.Resources.checkmark_24_48;
			this.pictureBox1.Location = new System.Drawing.Point(261, 3);
			this.pictureBox1.Name = "pictureBox1";
			this.pictureBox1.Size = new System.Drawing.Size(23, 25);
			this.pictureBox1.SizeMode = System.Windows.Forms.PictureBoxSizeMode.StretchImage;
			this.pictureBox1.TabIndex = 2;
			this.pictureBox1.TabStop = false;
			this.button1.BackgroundImageLayout = System.Windows.Forms.ImageLayout.Stretch;
			this.button1.FlatStyle = System.Windows.Forms.FlatStyle.Flat;
			this.button1.Image = Wonderland_Private_Server.Properties.Resources.install_button;
			this.button1.Location = new System.Drawing.Point(290, 3);
			this.button1.Name = "button1";
			this.button1.Size = new System.Drawing.Size(67, 25);
			this.button1.TabIndex = 1;
			this.button1.UseVisualStyleBackColor = true;
			this.button1.Click += new System.EventHandler(button1_Click);
			base.AutoScaleDimensions = new System.Drawing.SizeF(6f, 13f);
			base.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
			base.Controls.Add(this.textBox1);
			base.Controls.Add(this.pictureBox1);
			base.Controls.Add(this.button1);
			base.Controls.Add(this.label1);
			base.Name = "GitUpdateItem";
			base.Size = new System.Drawing.Size(360, 82);
			base.Load += new System.EventHandler(GitUpdateItem_Load);
			((System.ComponentModel.ISupportInitialize)this.pictureBox1).EndInit();
			base.ResumeLayout(false);
			base.PerformLayout();
		}
	}
}
