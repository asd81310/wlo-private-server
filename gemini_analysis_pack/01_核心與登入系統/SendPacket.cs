using System;
using System.Collections.Generic;
using System.Linq;
using RCLibrary.Core.Networking;

namespace Network
{
	public class SendPacket : Packet
	{
		public SendPacket(byte[] init, int initLength = -1)
			: base(init, initLength)
		{
		}

		public SendPacket(IPacket src)
			: base(src.Buffer.ToArray())
		{
		}

		public SendPacket(ushort header = 17652)
		{
			m_buffer = new byte[0];
			CopyToBuffer(BitConverter.GetBytes(header), 2);
			CopyToBuffer(new byte[2], 2);
		}

		public override void Pack16(ushort nVal)
		{
			base.Pack16(nVal);
			BitConverter.GetBytes((ushort)(m_buffer.Length - 4)).CopyTo(m_buffer, 2);
		}

		public override void Pack32(uint nVal)
		{
			base.Pack32(nVal);
			BitConverter.GetBytes((ushort)(m_buffer.Length - 4)).CopyTo(m_buffer, 2);
		}

		public override void Pack64(ulong nVal)
		{
			base.Pack64(nVal);
			BitConverter.GetBytes((ushort)(m_buffer.Length - 4)).CopyTo(m_buffer, 2);
		}

		public override void Pack8(byte nVal)
		{
			base.Pack8(nVal);
			BitConverter.GetBytes((ushort)(m_buffer.Length - 4)).CopyTo(m_buffer, 2);
		}

		public override void PackArray(byte[] nVal)
		{
			base.PackArray(nVal);
			BitConverter.GetBytes((ushort)(m_buffer.Length - 4)).CopyTo(m_buffer, 2);
		}

		public override void PackArray(IEnumerable<byte> nVal)
		{
			base.PackArray(nVal);
			BitConverter.GetBytes((ushort)(m_buffer.Length - 4)).CopyTo(m_buffer, 2);
		}

		public override void PackBool(bool val)
		{
			base.PackBool(val);
			BitConverter.GetBytes((ushort)(m_buffer.Length - 4)).CopyTo(m_buffer, 2);
		}

		public override void PackStringN(string strVal)
		{
			base.PackStringN(strVal);
			BitConverter.GetBytes((ushort)(m_buffer.Length - 4)).CopyTo(m_buffer, 2);
		}

		public override void PackDouble(double nVal)
		{
			base.PackDouble(nVal);
			BitConverter.GetBytes((ushort)(m_buffer.Length - 4)).CopyTo(m_buffer, 2);
		}

		public override void PackString(string strVal)
		{
			base.PackString(strVal);
			BitConverter.GetBytes((ushort)(m_buffer.Length - 4)).CopyTo(m_buffer, 2);
		}
	}
}
