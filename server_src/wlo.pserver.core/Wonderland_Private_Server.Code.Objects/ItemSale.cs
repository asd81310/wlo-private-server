namespace Wonderland_Private_Server.Code.Objects
{
	public class ItemSale
	{
		public uint PlayerID { get; set; }

		public ushort ItemID { get; set; }

		public byte Pos { get; set; }

		public byte Tool { get; set; }

		public byte qnt { get; set; }

		public byte PosInv { get; set; }

		public uint Price { get; set; }
	}
}
