using System.Windows.Forms;

namespace Wonderland_Private_Server.Src.Debugging
{
	public static class Debug
	{
		private static RichTextBox rtfbox;

		private static TextBox txtbox;

		public static void Initialize(ref TextBox src)
		{
			txtbox = src;
		}

		public static void Initialize(ref RichTextBox src)
		{
			rtfbox = src;
		}
	}
}
