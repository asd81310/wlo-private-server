using System.Linq;
using RCLibrary.Core.Networking;

namespace Network
{
	public class RecievePacket : Packet
	{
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
	}
}
