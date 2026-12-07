using DataBase;

namespace Plugin
{
	public interface PluginHost
	{
		UserDataBase gUserDataBase { get; }

		CharacterDataBase gCharacterDataBase { get; }

		GameDataBase gGameDataBase { get; }

		WorldServerHost GameWorld { get; }

		MapHost gMapManager { get; }
	}
}
