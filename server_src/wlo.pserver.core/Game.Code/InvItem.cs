namespace Game.Code
{
	public class InvItem : Item
	{
		public int SpaceLeft
		{
			get
			{
				if (base.Stackable && base.Charge == 0)
				{
					return 50 - base.Ammt;
				}
				return 0;
			}
		}
	}
}
