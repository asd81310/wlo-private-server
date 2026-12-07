using Game.Maps;
using Network;

namespace Game
{
	public interface IMap
	{
		uint MapID { get; set; }

		MapType Type { get; }

		void Broadcast(SendPacket pkt);

		void Broadcast(SendPacket pkt, string parameter, params object[] To);

		bool Teleport(TeleportType teletype, Player sender, byte portalID, WarpData warp = null);

		bool TryResolvePortal(byte portalID, out WarpData wd);
	}
}
