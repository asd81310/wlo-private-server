using DataFiles;

namespace Wonderland_Private_Server.Code.Objects
{
	public class TentItem
	{
		private PhxItemInfo data;

		public PhxItemInfo Data
		{
			get
			{
				return data ?? new PhxItemInfo();
			}
			private set
			{
				data = value;
			}
		}

		public uint TentX { get; set; }

		public uint TentY { get; set; }

		public uint TentZ { get; set; }

		public byte Rotation { get; set; }

		public byte Floor { get; set; }

		public TentItem(PhxItemInfo src)
		{
			Data = src;
		}
	}
}
