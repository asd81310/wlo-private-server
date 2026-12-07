using System.Collections.Generic;

namespace Server
{
	public class EvNpc
	{
		public ushort clickId;

		public ushort npcId;

		public uint x;

		public uint y;

		public List<byte> ev = new List<byte>();
	}
}
