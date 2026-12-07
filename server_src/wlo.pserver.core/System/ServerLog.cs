using System.IO;

namespace System
{
	public static class ServerLog
	{
		private static readonly string _logDir;

		static ServerLog()
		{
			_logDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs");
			try
			{
				if (!Directory.Exists(_logDir))
				{
					Directory.CreateDirectory(_logDir);
				}
			}
			catch
			{
			}
		}

		public static string LogDir
		{
			get { return _logDir; }
		}

		public static string LogPath(string fileName)
		{
			return Path.Combine(_logDir, fileName);
		}
	}
}
