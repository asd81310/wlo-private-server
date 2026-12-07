using System;
using Game.Maps.Code;

namespace Game.Maps
{
	public class QuestNpc : InteractableObjects
	{
		public virtual string Name
		{
			get
			{
				return "";
			}
		}

		public virtual void EvaluateQuestData(Player src)
		{
		}

		public new virtual void Interact(Player src)
		{
			throw new NotImplementedException();
		}

		public new virtual void Interact(Player src, byte? answer = null)
		{
			throw new NotImplementedException();
		}

		public new virtual void Interact(Player src, byte? answer = null, params ShoppingCart[] items)
		{
			throw new NotImplementedException();
		}
	}
}
