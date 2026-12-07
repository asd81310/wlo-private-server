using System.Collections.Generic;
using System.Linq;
using System.Text;
using Network;

namespace System
{
	public static class Tools
	{
		public class PacketBuilder
		{
			private List<byte> tmp;

			private ushort? header;

			public void Begin(ushort? header = 17652)
			{
				this.header = header;
				tmp = new List<byte>();
			}

			public void Add(object src)
			{
				if (src is byte)
				{
					tmp.AddRange(BitConverter.GetBytes((byte)src).Take(1).ToArray());
				}
				else if (src is ushort)
				{
					tmp.AddRange(BitConverter.GetBytes((ushort)src).Take(2).ToArray());
				}
				else if (src is uint)
				{
					tmp.AddRange(BitConverter.GetBytes((uint)src).Take(4).ToArray());
				}
				else if (src is ulong)
				{
					tmp.AddRange(BitConverter.GetBytes((ulong)src).Take(8).ToArray());
				}
				else if (src is long)
				{
					tmp.AddRange(BitConverter.GetBytes((long)src).Take(8).ToArray());
				}
				else if (src is int)
				{
					tmp.AddRange(BitConverter.GetBytes((int)src).Take(4).ToArray());
				}
				else if (src is short)
				{
					tmp.AddRange(BitConverter.GetBytes((short)src).Take(2).ToArray());
				}
				else if (src is bool)
				{
					tmp.AddRange(BitConverter.GetBytes((bool)src).Take(1).ToArray());
				}
			}

			public void Add(string obj, bool nullstring = false)
			{
				if (obj != null)
				{
					if (!nullstring)
					{
						tmp.Add((byte)obj.Length);
					}
					tmp.AddRange(Encoding.ASCII.GetBytes(obj));
				}
			}

			public void Add(byte[] obj)
			{
				tmp.AddRange(obj);
			}

			public void Add(IEnumerable<byte> obj)
			{
				tmp.AddRange(obj.ToArray());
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
			IEnumerable<byte> enumerable = new byte[0];
			int num = 0;
			int num2 = 0;
			for (int i = 0; i < packetFormat.Length; i++)
			{
				switch (packetFormat[i])
				{
				case 'D':
					enumerable = enumerable.Concat(BitConverter.GetBytes(Convert.ToUInt32(list[num])));
					num2 += 4;
					break;
				case 'd':
					enumerable = enumerable.Concat(BitConverter.GetBytes(Convert.ToInt32(list[num])));
					num2 += 4;
					break;
				case 'W':
					enumerable = enumerable.Concat(BitConverter.GetBytes(Convert.ToUInt16(list[num])));
					num2 += 2;
					break;
				case 'w':
					enumerable = enumerable.Concat(BitConverter.GetBytes(Convert.ToInt16(list[num])));
					num2 += 2;
					break;
				case 'B':
				{
					List<byte> list2 = enumerable.ToList();
					list2.Add(Convert.ToByte(list[num]));
					enumerable = list2;
					num2++;
					break;
				}
				case 'b':
				{
					List<byte> list2 = enumerable.ToList();
					list2.Add(Convert.ToByte(list[num]));
					enumerable = list2;
					num2++;
					break;
				}
				case 'L':
					enumerable = enumerable.Concat(BitConverter.GetBytes(Convert.ToUInt64(list[num])));
					num2 += 8;
					break;
				case 'l':
					enumerable = enumerable.Concat(BitConverter.GetBytes(Convert.ToInt64(list[num])));
					num2 += 8;
					break;
				case 'S':
				case 's':
				{
					string text = Convert.ToString(list[num]);
					List<byte> list2 = enumerable.ToList();
					list2.Add((byte)text.Length);
					list2.AddRange(Encoding.ASCII.GetBytes(text));
					enumerable = list2;
					num2 += text.Length + 1;
					break;
				}
				}
				num++;
			}
			SendPacket sendPacket = new SendPacket(17652);
			sendPacket.PackArray(enumerable.ToArray());
			return sendPacket;
		}

		public static byte[] FromFormatToArray(string packetFormat, params object[] list)
		{
			IEnumerable<byte> enumerable = new byte[0];
			int num = 0;
			int num2 = 0;
			for (int i = 0; i < packetFormat.Length; i++)
			{
				switch (packetFormat[i])
				{
				case 'D':
					enumerable = enumerable.Concat(BitConverter.GetBytes(Convert.ToUInt32(list[num])));
					num2 += 4;
					break;
				case 'd':
					enumerable = enumerable.Concat(BitConverter.GetBytes(Convert.ToInt32(list[num])));
					num2 += 4;
					break;
				case 'W':
					enumerable = enumerable.Concat(BitConverter.GetBytes(Convert.ToUInt16(list[num])));
					num2 += 2;
					break;
				case 'w':
					enumerable = enumerable.Concat(BitConverter.GetBytes(Convert.ToInt16(list[num])));
					num2 += 2;
					break;
				case 'B':
				{
					List<byte> list2 = enumerable.ToList();
					list2.Add(Convert.ToByte(list[num]));
					enumerable = list2;
					num2++;
					break;
				}
				case 'b':
				{
					List<byte> list2 = enumerable.ToList();
					list2.Add(Convert.ToByte(list[num]));
					enumerable = list2;
					num2++;
					break;
				}
				case 'L':
					enumerable = enumerable.Concat(BitConverter.GetBytes(Convert.ToUInt64(list[num])));
					num2 += 8;
					break;
				case 'l':
					enumerable = enumerable.Concat(BitConverter.GetBytes(Convert.ToInt64(list[num])));
					num2 += 8;
					break;
				case 'S':
				case 's':
				{
					string text = Convert.ToString(list[num]);
					List<byte> list2 = enumerable.ToList();
					list2.Add((byte)text.Length);
					list2.AddRange(Encoding.ASCII.GetBytes(text));
					enumerable = list2;
					num2 += text.Length + 1;
					break;
				}
				}
				num++;
			}
			return enumerable.ToArray();
		}
	}
}
