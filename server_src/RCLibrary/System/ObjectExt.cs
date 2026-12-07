using System.Reflection;
using log4net;

namespace System
{
	public static class ObjectExt
	{
		private static readonly ILog logger = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

		public static void LogInfo(this object src, string info)
		{
			logger.Info(info);
			DebugSystem.Write(info);
		}
	}
}
