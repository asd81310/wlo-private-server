using System;
using System.Collections.Concurrent;
using System.Net;
using Game;

namespace Network
{
	internal class LoginClient : ConcurrentDictionary<SocketClient, Player>
	{
		public IPAddress SrcIP { get; private set; }

		public Player AddSock(SocketClient src)
		{
			if (base.Count == 0)
			{
				SrcIP = src.IPAddr;
			}
			src.onConnectionLost = delegate
			{
				RemSock(src);
			};
			Player player = new Player(src, cGlobal.ItemDatManager);
			if (TryAdd(src, player))
			{
				return player;
			}
			return null;
		}

		private void RemSock(SocketClient src)
		{
			Player value;
			TryRemove(src, out value);
			DebugSystem.Write("Client " + src.SockAddress() + " has disconnected");
		}

		public void TerminateAll()
		{
		}
	}
}
