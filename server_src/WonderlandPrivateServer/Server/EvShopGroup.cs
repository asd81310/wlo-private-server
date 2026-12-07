using System.Collections.Generic;

namespace Server
{
	public class EvShopGroup
	{
		public ushort clickId;

		public byte kind;

		public Dictionary<byte, ushort> items = new Dictionary<byte, ushort>();
	}
}
