using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Game;
using log4net;

namespace Network.ActionCodes
{
	public class AC
	{
		protected readonly ILog log = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

		private static readonly object mlock = new object();

		private static Dictionary<int, AC> AcList = new Dictionary<int, AC>(100);

		public virtual int ID
		{
			get
			{
				return 0;
			}
		}

		public virtual void ProcessPkt(Player c, RecievePacket p)
		{
			byte? b = p.B;
			PacketTrace.Unhandled(c, p, "AC base ProcessPkt (handler class does not override)");
			DebugSystem.Write("Action Code " + p.A + "," + p.B + "has not been coded");
		}

		public static AC GetAction(int ID)
		{
			if (AcList.ContainsKey(ID))
			{
				return AcList[ID];
			}
			lock (mlock)
			{
				AC aC = null;
				if (aC == null)
				{
					foreach (Type item in from c in Assembly.GetEntryAssembly().GetTypes()
						where c.IsClass && !c.IsAbstract && c.IsPublic && c.IsSubclassOf(typeof(AC))
						select c)
					{
						AC aC2 = null;
						try
						{
							aC2 = Activator.CreateInstance(item) as AC;
							if (aC2.ID == ID)
							{
								AcList.Add(aC2.ID, aC2);
								return aC2;
							}
						}
						catch
						{
							DebugSystem.Write(new ExceptionData(ExceptionSeverity.Warning, "failed to load AC " + aC2.ID, "GetAction", "d:\\Wonderland-Private-Server-Develop\\wlo.pserver.core\\Network\\ActionCodes\\AC.cs", 54));
							aC2 = null;
						}
					}
				}
				return aC;
			}
		}
	}
}
