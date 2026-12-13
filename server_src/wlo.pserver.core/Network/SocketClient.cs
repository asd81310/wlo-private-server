using System;
using System.Net.Sockets;
using System.Threading;
using RCLibrary.Core.Networking;

namespace Network
{
	public class SocketClient : Client3, IDisposable
	{
		public const byte PacketMagic0 = 244;

		public const byte PacketMagic1 = 68;

		public const ushort PacketMagic = 17652;

		public const int PacketHeaderSize = 4;

		public const int MaxPacketPayloadLength = 16384;

		public const int MaxPacketFrameLength = PacketHeaderSize + MaxPacketPayloadLength;

		private int _disconnectGuard;

		private int _disposeGuard;

		public SocketClient()
		{
		}

		public SocketClient(Socket sock = null)
			: base(sock)
		{
		}

		public static bool TryValidateFrameHeader(byte[] buffer, int offset, int count, out int payloadLength, out int frameLength)
		{
			payloadLength = 0;
			frameLength = 0;
			if (buffer == null || offset < 0 || count < PacketHeaderSize || offset > buffer.Length - count)
			{
				return false;
			}
			if (buffer[offset] != PacketMagic0 || buffer[offset + 1] != PacketMagic1)
			{
				return false;
			}
			int len = buffer[offset + 2] | (buffer[offset + 3] << 8);
			if (len <= 0 || len > MaxPacketPayloadLength)
			{
				return false;
			}
			payloadLength = len;
			frameLength = PacketHeaderSize + len;
			return true;
		}

		public static bool TryExtractPacket(byte[] recvBuffer, ref int bufferedBytes, out byte[] packet, out bool protocolError)
		{
			packet = null;
			protocolError = false;
			if (recvBuffer == null || bufferedBytes < 0 || bufferedBytes > recvBuffer.Length)
			{
				bufferedBytes = 0;
				protocolError = true;
				return false;
			}
			if (bufferedBytes < PacketHeaderSize)
			{
				return false;
			}
			if (recvBuffer[0] != PacketMagic0 || recvBuffer[1] != PacketMagic1)
			{
				bufferedBytes = 0;
				protocolError = true;
				return false;
			}
			int payloadLen = recvBuffer[2] | (recvBuffer[3] << 8);
			if (payloadLen <= 0 || payloadLen > MaxPacketPayloadLength)
			{
				bufferedBytes = 0;
				protocolError = true;
				return false;
			}
			int frameLen = PacketHeaderSize + payloadLen;
			if (bufferedBytes < frameLen)
			{
				return false;
			}
			packet = new byte[frameLen];
			Buffer.BlockCopy(recvBuffer, 0, packet, 0, frameLen);
			int remaining = bufferedBytes - frameLen;
			if (remaining > 0)
			{
				Buffer.BlockCopy(recvBuffer, frameLen, recvBuffer, 0, remaining);
				bufferedBytes = remaining;
			}
			else
			{
				bufferedBytes = 0;
			}
			return true;
		}

		public new bool isDisconnected()
		{
			if (Interlocked.CompareExchange(ref _disconnectGuard, 0, 0) != 0 ||
				Interlocked.CompareExchange(ref _disposeGuard, 0, 0) != 0)
			{
				return true;
			}
			try
			{
				return base.isDisconnected();
			}
			catch (ObjectDisposedException)
			{
				return true;
			}
			catch
			{
				return true;
			}
		}

		public new string SockAddress()
		{
			try
			{
				return base.SockAddress();
			}
			catch
			{
				return null;
			}
		}

		public new string LocalPort()
		{
			try
			{
				return base.LocalPort();
			}
			catch
			{
				return null;
			}
		}

		public override void SendPacket(IPacket p)
		{
			if (p == null)
			{
				return;
			}
			byte[] buf = p.Buffer;
			if (buf == null || buf.Length <= 0)
			{
				return;
			}
			if (Interlocked.CompareExchange(ref _disconnectGuard, 0, 0) != 0 ||
				Interlocked.CompareExchange(ref _disposeGuard, 0, 0) != 0)
			{
				return;
			}
			try
			{
				base.SendPacket(p);
			}
			catch (ObjectDisposedException)
			{
			}
			catch (NullReferenceException)
			{
			}
			catch (SocketException)
			{
			}
			catch (Exception ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "SocketClient.SendPacket", "SocketClient.cs", 0));
			}
		}

		public override void SendPacket(IPacket p, PacketFlags pFlags)
		{
			if (p == null)
			{
				return;
			}
			byte[] buf = p.Buffer;
			if (buf == null || buf.Length <= 0)
			{
				return;
			}
			if (Interlocked.CompareExchange(ref _disconnectGuard, 0, 0) != 0 ||
				Interlocked.CompareExchange(ref _disposeGuard, 0, 0) != 0)
			{
				return;
			}
			p.Flags = pFlags;
			SendPacket(p);
		}

		public new void Disconnect()
		{
			if (Interlocked.Exchange(ref _disconnectGuard, 1) != 0)
			{
				return;
			}
			try
			{
				base.Disconnect();
			}
			catch (ObjectDisposedException)
			{
			}
			catch (SocketException)
			{
			}
			catch (NullReferenceException)
			{
			}
			catch (Exception ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "SocketClient.Disconnect", "SocketClient.cs", 0));
			}
		}

		public new void Dispose()
		{
			if (Interlocked.Exchange(ref _disposeGuard, 1) != 0)
			{
				return;
			}
			Disconnect();
			try
			{
				base.Dispose();
			}
			catch (ObjectDisposedException)
			{
			}
			catch (SocketException)
			{
			}
			catch (NullReferenceException)
			{
			}
			catch (Exception ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "SocketClient.Dispose", "SocketClient.cs", 0));
			}
		}
	}
}
