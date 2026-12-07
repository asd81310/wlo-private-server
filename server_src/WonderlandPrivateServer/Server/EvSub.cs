using System.Collections.Generic;

namespace Server
{
	public class EvSub
	{
		public byte subIndex;

		public ushort[] words = new ushort[6];

		public uint[] dwords = new uint[2];

		public List<EvSubSub> items = new List<EvSubSub>();
	}
}
