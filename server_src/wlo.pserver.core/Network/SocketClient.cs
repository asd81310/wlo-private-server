using System.Net.Sockets;
using RCLibrary.Core.Networking;

namespace Network
{
	public class SocketClient : Client3
	{
		public SocketClient()
		{
		}

		public SocketClient(Socket sock = null)
			: base(sock)
		{
		}

		public override void SendPacket(IPacket p)
		{
			base.SendPacket(p);
		}
	}
}
