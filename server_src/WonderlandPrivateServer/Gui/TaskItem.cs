using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;

namespace Gui
{
	public class TaskItem : UserControl
	{
		private IContainer components = null;

		public TaskItem()
		{
			InitializeComponent();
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
			base.SuspendLayout();
			base.AutoScaleDimensions = new System.Drawing.SizeF(6f, 13f);
			base.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
			this.AutoSize = true;
			base.AutoSizeMode = System.Windows.Forms.AutoSizeMode.GrowAndShrink;
			this.MaximumSize = new System.Drawing.Size(150, 0);
			this.MinimumSize = new System.Drawing.Size(350, 100);
			base.Name = "TaskItem";
			base.Size = new System.Drawing.Size(350, 100);
			base.ResumeLayout(false);
		}
	}
}
