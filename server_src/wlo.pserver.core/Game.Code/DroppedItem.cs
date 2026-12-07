using System;

namespace Game.Code
{
	public class DroppedItem : Item
	{
		public bool NonExpirable;

		private bool Expired;

		private DateTime dropped;

		public DateTime Expires;

		public ushort X = 0;

		public ushort Y = 0;
	}
}
