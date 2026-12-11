using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using Game;
using Network;
using RCLibrary.Core.Networking;

namespace Server
{
	public class LoginServer : TcpServer
	{
		private TcpListener listener;

		private readonly object _clientListLock = new object();

		private List<LoginClient> ClientList;

		public int Count
		{
			get
			{
				lock (_clientListLock)
				{
					return ClientList.Count;
				}
			}
		}

		public event EventHandler<Player> OnNewPlayer;

		public LoginServer()
		{
			ClientList = new List<LoginClient>();
		}

		public override void ListenThread()
		{
			bool flag = true;
			try
			{
				m_Socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
				m_Socket.Bind(new IPEndPoint(0L, 6414));
				m_Socket.Blocking = true;
				DebugSystem.Write("Server bound to port " + 6414 + " successfully.");
				m_Socket.Listen(40);
				DebugSystem.Write("Now listening for clients on Port " + 6414 + ".");
				while (flag && m_ThreadHandle.ThreadState != ThreadState.AbortRequested)
				{
					try
					{
						m_bKeepAlive = flag;
						SocketClient socketClient = new SocketClient(m_Socket.Accept());
						socketClient.SetBlock(false);
						bool flag2 = false;
						Player newPlayer = null;
						DebugSystem.Write(string.Format("New client [{0}] connected from Port " + 6414 + ".", socketClient.SockAddress()));
						lock (_clientListLock)
						{
							ClientList.RemoveAll(delegate(LoginClient c) { return c == null || c.Count == 0; });
							foreach (LoginClient client in ClientList)
							{
								if (object.Equals(client.SrcIP, socketClient.IPAddr))
								{
									newPlayer = client.AddSock(socketClient);
									flag2 = true;
									break;
								}
							}
							if (!flag2)
							{
								LoginClient loginClient = new LoginClient();
								newPlayer = loginClient.AddSock(socketClient);
								if (newPlayer != null)
								{
									ClientList.Add(loginClient);
								}
							}
						}
						if (newPlayer == null)
						{
							socketClient.Disconnect();
							continue;
						}
						EventHandler<Player> handler = this.OnNewPlayer;
						if (handler != null)
						{
							handler(this, newPlayer);
						}
					}
					catch (SocketException ex)
					{
						if (ex.ErrorCode != 10035)
						{
							DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "ListenThread", "d:\\Wonderland-Private-Server-Develop\\Src\\Server\\LoginServer.cs", 89));
						}
					}
					catch (Exception ex2)
					{
						DebugSystem.Write(new ExceptionData(ex2, ExceptionSeverity.Error, "ListenThread", "d:\\Wonderland-Private-Server-Develop\\Src\\Server\\LoginServer.cs", 93));
					}
					lock (m_Lock)
					{
						flag = m_bKeepAlive;
					}
					Thread.Sleep(1);
				}
			}
			catch (SocketException ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "ListenThread", "d:\\Wonderland-Private-Server-Develop\\Src\\Server\\LoginServer.cs", 105));
			}
			flag = false;
			try
			{
				m_Socket.Shutdown(SocketShutdown.Both);
				m_Socket.Close();
			}
			catch (Exception ex2)
			{
				DebugSystem.Write(new ExceptionData(ex2, ExceptionSeverity.Error, "ListenThread", "d:\\Wonderland-Private-Server-Develop\\Src\\Server\\LoginServer.cs", 116));
			}
			m_Socket = null;
		}

		public bool IsOnline(string name)
		{
			LoginClient[] snapshot;
			lock (_clientListLock)
			{
				snapshot = ClientList.ToArray();
			}
			int num = 0;
			foreach (LoginClient client in snapshot)
			{
				if (client == null) continue;
				foreach (Player value in client.Values)
				{
					if (value != null && value.UserAcc != null && value.UserAcc.UserName == name)
					{
						num++;
					}
				}
			}
			return num > 1;
		}

		public bool IsOnline(uint userID)
		{
			LoginClient[] snapshot;
			lock (_clientListLock)
			{
				snapshot = ClientList.ToArray();
			}
			int num = 0;
			foreach (LoginClient client in snapshot)
			{
				if (client == null) continue;
				foreach (Player value in client.Values)
				{
					if (value != null && value.UserAcc != null && value.UserAcc.UserID == userID)
					{
						num++;
					}
				}
			}
			return num > 1;
		}

		public void Disconnect(uint userID)
		{
			LoginClient[] snapshot;
			lock (_clientListLock)
			{
				snapshot = ClientList.ToArray();
			}
			foreach (LoginClient client in snapshot)
			{
				if (client == null) continue;
				foreach (Player value in client.Values)
				{
					if (value != null && value.UserAcc != null && value.UserAcc.UserID == userID)
					{
						value.Disconnect();
					}
				}
			}
		}
	}
}
