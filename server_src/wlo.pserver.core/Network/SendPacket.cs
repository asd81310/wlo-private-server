using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using RCLibrary.Core.Networking;

namespace Network
{
	public class SendPacket : Packet
	{
		private static readonly Encoding Big5 = Encoding.GetEncoding(950);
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
			if (string.IsNullOrEmpty(strVal))
			{
				return;
			}
			byte[] bytes = Big5.GetBytes(strVal);
			CopyToBuffer(bytes, bytes.Length);
			BitConverter.GetBytes((ushort)(m_buffer.Length - 4)).CopyTo(m_buffer, 2);
		}

		public override void PackDouble(double nVal)
		{
			base.PackDouble(nVal);
			BitConverter.GetBytes((ushort)(m_buffer.Length - 4)).CopyTo(m_buffer, 2);
		}

		public override void PackString(string strVal)
		{
			byte[] bytes = string.IsNullOrEmpty(strVal) ? new byte[0] : Big5.GetBytes(strVal);
			int len = bytes.Length > 255 ? 255 : bytes.Length;
			Pack8((byte)len);
			if (len > 0)
			{
				CopyToBuffer(bytes, len);
				BitConverter.GetBytes((ushort)(m_buffer.Length - 4)).CopyTo(m_buffer, 2);
			}
		}
	}
}
