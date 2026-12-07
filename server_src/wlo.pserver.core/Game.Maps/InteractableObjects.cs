using System;
using Game.Maps.Code;

namespace Game.Maps
{
	public class InteractableObjects : MapObject
	{
		public virtual void Interact(Player src)
		{
			throw new NotImplementedException();
		}

		public virtual void Interact(Player src, byte? answer = null)
		{
			throw new NotImplementedException();
		}

		public virtual void Interact(Player src, byte? answer = null, params ShoppingCart[] items)
		{
			throw new NotImplementedException();
		}
	}
}
