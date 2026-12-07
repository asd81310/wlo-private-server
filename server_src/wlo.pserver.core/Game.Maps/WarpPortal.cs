namespace Game.Maps
{
	public class WarpPortal : MapObject
	{
		public int DstID;

		public int x;

		public int y;

		public AccessFlags accessBy;

		public bool Enter(ref Player src)
		{
			return true;
		}
	}
}
