using System.Collections.Generic;
using System.Linq;
using System.Text;
using Network;
using RCLibrary.Core.Networking;

namespace System
{
	public static class Tools
	{
		private static readonly Encoding Big5 = Encoding.GetEncoding(950);

		public class PacketBuilder
		{
			private List<byte> tmp;

			private ushort? header;

			public void Begin(ushort? header = 17652)
			{
				this.header = header;
				tmp = new List<byte>();
			}

			public void Add(IPacket pkt)
			{
				if (pkt != null && pkt.Buffer != null && pkt.Buffer.Length > 0)
				{
					tmp.AddRange(pkt.Buffer);
				}
			}

			public void Add(object src)
			{
				if (src == null)
				{
					return;
				}
				if (src is IPacket)
				{
					Add((IPacket)src);
				}
				else if (src is byte)
				{
					tmp.Add((byte)src);
				}
				else if (src is ushort)
				{
					tmp.AddRange(BitConverter.GetBytes((ushort)src));
				}
				else if (src is uint)
				{
					tmp.AddRange(BitConverter.GetBytes((uint)src));
				}
				else if (src is ulong)
				{
					tmp.AddRange(BitConverter.GetBytes((ulong)src));
				}
				else if (src is long)
				{
					tmp.AddRange(BitConverter.GetBytes((long)src));
				}
				else if (src is int)
				{
					tmp.AddRange(BitConverter.GetBytes((int)src));
				}
				else if (src is short)
				{
					tmp.AddRange(BitConverter.GetBytes((short)src));
				}
				else if (src is bool)
				{
					tmp.Add((byte)(((bool)src) ? 1 : 0));
				}
				else if (src is byte[])
				{
					tmp.AddRange((byte[])src);
				}
				else if (src is string)
				{
					Add((string)src, false);
				}
			}

			public void Add(string obj, bool nullstring = false)
			{
				byte[] bytes = string.IsNullOrEmpty(obj) ? new byte[0] : Big5.GetBytes(obj);
				int len = Math.Min(255, bytes.Length);
				if (!nullstring)
				{
					tmp.Add((byte)len);
				}
				for (int i = 0; i < len; i++)
				{
					tmp.Add(bytes[i]);
				}
			}

			public void Add(byte[] obj)
			{
				if (obj != null && obj.Length > 0)
				{
					tmp.AddRange(obj);
				}
			}

			public void Add(IEnumerable<byte> obj)
			{
				if (obj != null)
				{
					tmp.AddRange(obj);
				}
			}

			public byte[] End()
			{
				try
				{
					if (header.HasValue)
					{
						tmp.InsertRange(0, BitConverter.GetBytes((ushort)tmp.Count));
						tmp.InsertRange(0, BitConverter.GetBytes(header.Value));
						return tmp.ToArray();
					}
					return tmp.ToArray();
				}
				finally
				{
					tmp = null;
				}
			}
		}

		public static SendPacket FromFormat(string packetFormat, params object[] list)
		{
			SendPacket sendPacket = new SendPacket(17652);
			sendPacket.PackArray(FromFormatToArray(packetFormat, list));
			return sendPacket;
		}

		public static byte[] FromFormatToArray(string packetFormat, params object[] list)
		{
			List<byte> buf = new List<byte>(32);
			int num = 0;
			for (int i = 0; i < packetFormat.Length; i++)
			{
				if (num >= list.Length)
				{
					break;
				}
				switch (packetFormat[i])
				{
				case 'D':
					buf.AddRange(BitConverter.GetBytes(Convert.ToUInt32(list[num])));
					break;
				case 'd':
				{
					long v = Convert.ToInt64(list[num]);
					if (v >= 0 && v <= uint.MaxValue)
					{
						buf.AddRange(BitConverter.GetBytes((uint)v));
					}
					else
					{
						buf.AddRange(BitConverter.GetBytes((int)v));
					}
					break;
				}
				case 'W':
					buf.AddRange(BitConverter.GetBytes(Convert.ToUInt16(list[num])));
					break;
				case 'w':
				{
					int v = Convert.ToInt32(list[num]);
					if (v >= 0 && v <= ushort.MaxValue)
					{
						buf.AddRange(BitConverter.GetBytes((ushort)v));
					}
					else
					{
						buf.AddRange(BitConverter.GetBytes((short)v));
					}
					break;
				}
				case 'B':
				case 'b':
					buf.Add(Convert.ToByte(list[num]));
					break;
				case 'L':
					buf.AddRange(BitConverter.GetBytes(Convert.ToUInt64(list[num])));
					break;
				case 'l':
					buf.AddRange(BitConverter.GetBytes(Convert.ToInt64(list[num])));
					break;
				case 'S':
				case 's':
				{
					string text = Convert.ToString(list[num]) ?? "";
					byte[] bytes = Big5.GetBytes(text);
					int len = Math.Min(255, bytes.Length);
					buf.Add((byte)len);
					for (int j = 0; j < len; j++)
					{
						buf.Add(bytes[j]);
					}
					break;
				}
				}
				num++;
			}
			return buf.ToArray();
		}
	}
}
