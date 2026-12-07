using System.Collections.Generic;

namespace Server
{
	public class EvEvent
	{
		public ushort clickID;

		public byte ubyte1;

		public List<EvSub> subs = new List<EvSub>();
	}
}
