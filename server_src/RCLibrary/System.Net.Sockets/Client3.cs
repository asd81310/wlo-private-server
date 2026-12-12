using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using RCLibrary.Core.Networking;

namespace System.Net.Sockets
{
	public class Client3 : IDisposable
	{
		private IPEndPoint m_ipaddr;

		private IPEndPoint m_cipaddr;

		private Stopwatch m_dcTimer;

		private Socket m_Socket;

		private readonly object m_Lock;

		private IncomingPacket m_UnfinishedPacket;

		public ConcurrentQueue<IPacket> m_IncomingPackets;

		private ConcurrentQueue<OutgoingPacket> m_OutgoingPackets;

		private ManualResetEvent cansend;

		private ManualResetEvent sendblock = new ManualResetEvent(true);

		private bool _reuseSock = false;

		private volatile bool _disconnecting = false;

		private volatile bool m_Disconnected = true;

		private volatile bool is_recieving = false;

		private volatile bool is_sending = false;

		private bool dcevent_sent = false;

		private int _disconnectingFlag = 0;

		private int _dcEventSentFlag = 0;

		protected byte xor = 173;

		public Action onConnectionLost;

		public Action<IPacket> onPacketRecved;

		private Thread _thrd;

		public bool ReuseSocket
		{
			get
			{
				lock (m_Lock)
				{
					return _reuseSock;
				}
			}
			set
			{
				lock (m_Lock)
				{
					_reuseSock = value;
				}
			}
		}

		public IPAddress IPAddr
		{
			get
			{
				return (m_ipaddr != null) ? m_ipaddr.Address.MapToIPv4() : null;
			}
		}

		public Client3()
		{
			m_Lock = new object();
			cansend = new ManualResetEvent(false);
			m_Socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
			m_Socket.LingerState = new LingerOption(false, 0);
			m_Socket.NoDelay = true;
			m_Socket.Ttl = 42;
			m_Socket.SendTimeout = 1000;
			m_Socket.ReceiveTimeout = 1000;
			m_cipaddr = m_Socket.LocalEndPoint as IPEndPoint;
			m_UnfinishedPacket = new IncomingPacket();
			m_IncomingPackets = new ConcurrentQueue<IPacket>();
			m_OutgoingPackets = new ConcurrentQueue<OutgoingPacket>();
			m_dcTimer = new Stopwatch();
			m_Disconnected = false;
			_disconnecting = false;
			_disconnectingFlag = 0;
			_dcEventSentFlag = 0;
			if (m_Socket != null)
			{
				SetTimer();
				_thrd = new Thread(RecvProc);
				_thrd.IsBackground = true;
				_thrd.Start(null);
			}
		}

		public Client3(Socket sock = null)
		{
			m_Lock = new object();
			cansend = new ManualResetEvent(false);
			m_Socket = sock;
			if (m_Socket == null)
			{
				m_Socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
			}
			m_Socket.LingerState = new LingerOption(false, 0);
			m_Socket.NoDelay = true;
			m_Socket.Ttl = 42;
			m_Socket.SendTimeout = 1000;
			m_Socket.ReceiveTimeout = 1000;
			if (sock != null)
			{
				m_ipaddr = sock.RemoteEndPoint as IPEndPoint;
				m_cipaddr = sock.LocalEndPoint as IPEndPoint;
			}
			m_UnfinishedPacket = new IncomingPacket();
			m_IncomingPackets = new ConcurrentQueue<IPacket>();
			m_OutgoingPackets = new ConcurrentQueue<OutgoingPacket>();
			m_dcTimer = new Stopwatch();
			m_Disconnected = false;
			_disconnecting = false;
			_disconnectingFlag = 0;
			_dcEventSentFlag = 0;
			if (m_Socket != null)
			{
				SetTimer();
				_thrd = new Thread(RecvProc);
				_thrd.IsBackground = true;
				_thrd.Start(null);
			}
		}

		public void Dispose()
		{
			if (!isDisconnected())
			{
				Disconnect();
			}
			m_OutgoingPackets = new ConcurrentQueue<OutgoingPacket>();
			m_IncomingPackets = new ConcurrentQueue<IPacket>();
			m_UnfinishedPacket = new IncomingPacket();
			m_ipaddr = null;
		}

		private void FireConnectionLostOnce()
		{
			if (Interlocked.Exchange(ref _dcEventSentFlag, 1) == 0)
			{
				dcevent_sent = true;
				Action handler = onConnectionLost;
				if (handler != null)
				{
					handler();
				}
			}
		}

		private void RecvProc(object src)
		{
			is_recieving = (is_sending = true);
			while (!_disconnecting && !m_Disconnected)
			{
				Thread.Sleep(3);
				if (_disconnecting || m_Disconnected)
				{
					break;
				}
				if (!RecvOnce())
				{
					is_recieving = (is_sending = false);
					FireConnectionLostOnce();
					Disconnect();
					return;
				}
				if (_disconnecting || m_Disconnected)
				{
					break;
				}
				if (!SendOnce())
				{
					is_recieving = (is_sending = false);
					FireConnectionLostOnce();
					Disconnect();
					return;
				}
			}
		}

		private bool RecvOnce()
		{
			bool bRet = (is_recieving = true);
			if (m_Socket == null)
			{
				return false;
			}
			try
			{
				ushort size = m_UnfinishedPacket.HowMuch();
				if (size == 0)
				{
					m_UnfinishedPacket = new IncomingPacket();
					size = m_UnfinishedPacket.HowMuch();
				}
				byte[] buffer = new byte[size];
				int received = m_Socket.Receive(buffer, size, SocketFlags.None);
				if (received <= 0)
				{
					bRet = false;
				}
				else
				{
					if (!m_UnfinishedPacket.InData(buffer, (ushort)received, xor))
					{
						bRet = false;
					}
					IPacket packet;
					IPacket p = (packet = m_UnfinishedPacket.GetPacket());
					if (packet != null)
					{
						if (onPacketRecved == null)
						{
							m_IncomingPackets.Enqueue(p);
						}
						else
						{
							while (m_IncomingPackets.Count > 0)
							{
								IPacket g;
								if (m_IncomingPackets.TryDequeue(out g))
								{
									onPacketRecved(g as Packet);
								}
								g = null;
							}
							onPacketRecved(p);
						}
						m_UnfinishedPacket = new IncomingPacket();
					}
					if (bRet)
					{
						SetTimer();
					}
				}
			}
			catch (ObjectDisposedException)
			{
				bRet = false;
			}
			catch (SocketException ex3)
			{
				SocketException ex = ex3;
				if (ex.SocketErrorCode == SocketError.TimedOut || ex.SocketErrorCode == SocketError.Interrupted)
				{
					bRet = true;
				}
				else if (ex.SocketErrorCode != SocketError.WouldBlock)
				{
					bRet = false;
				}
			}
			catch (Exception ex4)
			{
				Exception e = ex4;
				DebugSystem.Write(new ExceptionData(e, ExceptionSeverity.Error, "RecvProc", "C:\\Users\\Rommel JR\\Dropbox\\Wonderland Online Dev Group\\Pserver Core\\CServer\\RCLibrary\\Networking\\Sockets\\Client3.cs", 183));
				bRet = false;
			}
			return bRet;
		}

		private bool SendOnce()
		{
			bool flag = (is_sending = true);
			if (m_Socket == null)
			{
				return false;
			}
			if (m_OutgoingPackets.Count > 0)
			{
				try
				{
					OutgoingPacket result;
					if (m_OutgoingPackets.TryPeek(out result))
					{
						while (!result.IsDone())
						{
							byte[] next = result.GetNextSet();
							if (next == null || next.Length == 0)
							{
								break;
							}
							int sent;
							lock (m_Lock)
							{
								sent = m_Socket.Send(next, SocketFlags.None);
							}
							if (sent <= 0)
							{
								flag = false;
								break;
							}
							result.ReportBytesSent((ushort)sent);
						}
						if (result.IsDone())
						{
							if (result.GetFlags() == PacketFlags.Disconnect)
							{
								flag = false;
							}
							m_OutgoingPackets.TryDequeue(out result);
						}
					}
				}
				catch (ObjectDisposedException)
				{
					flag = false;
				}
				catch (SocketException ex2)
				{
					if (ex2.SocketErrorCode == SocketError.TimedOut || ex2.SocketErrorCode == SocketError.Interrupted)
					{
						flag = true;
					}
					else if (ex2.SocketErrorCode != SocketError.WouldBlock)
					{
						flag = false;
					}
				}
				catch (Exception ex3)
				{
					flag = false;
					DebugSystem.Write(new ExceptionData(ex3, ExceptionSeverity.Error, "SendProc", "C:\\Users\\Rommel JR\\Dropbox\\Wonderland Online Dev Group\\Pserver Core\\CServer\\RCLibrary\\Networking\\Sockets\\Client3.cs", 243));
				}
			}
			return flag;
		}

		public IPacket GetIncomingPacket()
		{
			IPacket result = null;
			if (m_IncomingPackets.Count > 0)
			{
				m_IncomingPackets.TryDequeue(out result);
			}
			return result;
		}

		public Socket GetSocket()
		{
			return m_Socket;
		}

		public string SockAddress()
		{
			return (m_ipaddr != null) ? string.Concat(m_ipaddr.Address.MapToIPv4(), ":", m_ipaddr.Port) : null;
		}

		public string LocalPort()
		{
			return (m_ipaddr != null) ? m_Socket.LocalEndPoint.ToString().Split(':')[1] : null;
		}

		public bool isDisconnected()
		{
			try
			{
				return m_Disconnected || !is_recieving || !is_sending || m_Socket == null;
			}
			catch
			{
				return true;
			}
		}

		private void SetTimer()
		{
			m_dcTimer.Restart();
		}

		public TimeSpan Elapsed()
		{
			return m_dcTimer.Elapsed;
		}

		public bool Connect(string ip, int port)
		{
			m_dcTimer.Reset();
			bool result = false;
			try
			{
				if (isDisconnected())
				{
					m_Socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
					dcevent_sent = false;
					Interlocked.Exchange(ref _dcEventSentFlag, 0);
					Interlocked.Exchange(ref _disconnectingFlag, 0);
					_disconnecting = false;
					m_Disconnected = false;
					m_Socket.Blocking = true;
					m_Socket.LingerState = new LingerOption(false, 0);
					m_Socket.NoDelay = true;
					m_Socket.Ttl = 42;
					m_Socket.ReceiveTimeout = 1000;
					m_Socket.SendTimeout = 1000;
					lock (m_Lock)
					{
						m_Socket.Connect(IPAddress.Parse(ip), port);
					}
					if (m_Socket != null && m_Socket.Connected)
					{
						m_dcTimer.Start();
						is_recieving = (is_sending = true);
						m_ipaddr = m_Socket.RemoteEndPoint as IPEndPoint;
						m_cipaddr = m_Socket.LocalEndPoint as IPEndPoint;
						result = m_Socket.Connected;
						_thrd = new Thread(RecvProc);
						_thrd.IsBackground = true;
						_thrd.Start(null);
					}
					else
					{
						m_Disconnected = true;
					}
				}
			}
			catch (Exception ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "Connect", "C:\\Users\\Rommel JR\\Dropbox\\Wonderland Online Dev Group\\Pserver Core\\CServer\\RCLibrary\\Networking\\Sockets\\Client3.cs", 353));
				m_Disconnected = true;
				return false;
			}
			Thread.Sleep(3);
			return result;
		}

		public void Disconnect()
		{
			if (Interlocked.Exchange(ref _disconnectingFlag, 1) != 0)
			{
				return;
			}
			_disconnecting = true;
			m_Disconnected = true;
			is_recieving = false;
			is_sending = false;
			if (m_Socket != null && m_Socket.Connected)
			{
				try
				{
					lock (m_Lock)
					{
						m_Socket.Shutdown(SocketShutdown.Both);
					}
					lock (m_Lock)
					{
						m_Socket.BeginDisconnect(_reuseSock, Disconnected, m_Socket).AsyncWaitHandle.WaitOne(1000);
					}
				}
				catch
				{
					Disconnected(null);
				}
			}
			else
			{
				Disconnected(null);
			}
			Thread thrd = _thrd;
			if (thrd != null && thrd != Thread.CurrentThread && thrd.IsAlive)
			{
				try
				{
					thrd.Join(2000);
				}
				catch
				{
				}
			}
		}

		private void Disconnected(IAsyncResult src)
		{
			m_Disconnected = true;
			try
			{
				lock (m_Lock)
				{
					if (m_Socket != null)
					{
						m_Socket.Close();
					}
				}
			}
			catch
			{
			}
			m_IncomingPackets = new ConcurrentQueue<IPacket>();
			m_OutgoingPackets = new ConcurrentQueue<OutgoingPacket>();
			m_UnfinishedPacket = new IncomingPacket();
			FireConnectionLostOnce();
		}

		public virtual void SendPacket(IPacket p)
		{
			m_OutgoingPackets.Enqueue(new OutgoingPacket(p, (p != null) ? p.Flags : PacketFlags.None, xor));
		}

		public virtual void SendPacket(IPacket p, PacketFlags pFlags)
		{
			p.Flags = pFlags;
			SendPacket(p);
		}

		public void SetBlock(bool enable_SocketBlocking)
		{
			m_Socket.Blocking = enable_SocketBlocking;
		}
	}
}
