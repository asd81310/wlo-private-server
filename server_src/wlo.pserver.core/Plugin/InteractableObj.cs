using Game;

namespace Plugin
{
	public interface InteractableObj
	{
		InteractableObjType ObjType { get; }

		ushort[] MapLoc { get; }

		ushort clickID { get; }

		bool isVisible { get; }

		void Interact(ref Player p, int? answer = null);
	}
}
