using Network;

namespace Plugin
{
	public interface WorldServerHost
	{
		bool isOnline(uint id);

		void DisconnectPlayer(uint id);

		void Broadcast(SendPacket pkt);

		void Broadcast(SendPacket pkt, uint? directTo = null, bool exclude = false);
	}
}
