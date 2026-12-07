namespace Game.Code
{
	public class InvItem : Item
	{
		public int SpaceLeft
		{
			get
			{
				if (base.Stackable)
				{
					return 50 - base.Ammt;
				}
				return 0;
			}
		}
	}
}
