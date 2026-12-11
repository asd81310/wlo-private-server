using System.Linq;
using System.Text;
using RCLibrary.Core.Networking;

namespace Network
{
	public class RecievePacket : Packet
	{
		private static readonly Encoding Big5 = Encoding.GetEncoding(950);
		public byte A
		{
			get
			{
				return base[4];
			}
		}

		public byte? B
		{
			get
			{
				if (Buffer.Count() > 5)
				{
					return base[5];
				}
				return null;
			}
		}

		public RecievePacket(byte[] init, int initLength = -1)
			: base(init, initLength)
		{
			SetPtr();
		}

		public RecievePacket(IPacket src)
			: base(src.Buffer.ToArray())
		{
			SetPtr();
		}

		public RecievePacket()
		{
		}

		public new void SetPtr(int ptr = 4)
		{
			base.SetPtr(ptr);
		}

		public new string UnpackString()
		{
			string result = "";
			int num = Unpack8();
			int ptr = GetPtr();
			if (num > 0 && ptr + num <= m_buffer.Length)
			{
				result = Big5.GetString(m_buffer, ptr, num);
			}
			int nextPtr = ptr + num;
			if (nextPtr > m_buffer.Length)
			{
				nextPtr = m_buffer.Length;
			}
			SetPtr(nextPtr);
			return result;
		}

		public new string UnpackStringN()
		{
			string result = "";
			int ptr = GetPtr();
			if (ptr < m_buffer.Length)
			{
				int byteLen = m_buffer.Length - ptr;
				result = Big5.GetString(m_buffer, ptr, byteLen);
				SetPtr(ptr + byteLen);
			}
			return result;
		}
	}
}
