using Game;

namespace Plugin
{
	public interface Mob : InteractableObj
	{
		void Walk();

		bool canAttack(Player p);
	}
}
