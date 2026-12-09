using System;
using System.Collections.Generic;

namespace Network.Packets
{
	/// <summary>Typed S->C packet builders for AC 24 (Mission Notebook / Quest Flags).</summary>
	public static class MissionPackets
	{
		public static SendPacket ProgressAdd(ushort flagId, byte delta)
		{
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(24);
			pkt.Pack8(1);
			pkt.Pack16(flagId);
			pkt.Pack8(delta);
			return pkt;
		}

		public static SendPacket ProgressSub(ushort flagId, byte delta)
		{
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(24);
			pkt.Pack8(2);
			pkt.Pack16(flagId);
			pkt.Pack8(delta);
			return pkt;
		}

		public static SendPacket Clear(ushort flagId)
		{
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(24);
			pkt.Pack8(4);
			pkt.Pack16(flagId);
			return pkt;
		}

		public static SendPacket SetBit(ushort bitIndex, byte bitVal)
		{
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(24);
			pkt.Pack8(5);
			pkt.Pack16(bitIndex);
			pkt.Pack8(bitVal);
			return pkt;
		}

		public static SendPacket SyncOngoing(List<KeyValuePair<ushort, byte>> ongoing)
		{
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(24);
			pkt.Pack8(6);
			if (ongoing != null)
			{
				for (int i = 0; i < ongoing.Count; i++)
				{
					pkt.Pack8((byte)(i + 1));
					pkt.Pack16(ongoing[i].Key);
					pkt.Pack8(ongoing[i].Value);
				}
			}
			return pkt;
		}

		public static SendPacket SyncCompletedBits(byte[] bitBytes)
		{
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(24);
			pkt.Pack8(7);
			if (bitBytes != null)
			{
				int max = Math.Min(255, bitBytes.Length - 1);
				for (int b = 1; b <= max; b++)
				{
					if (bitBytes[b] != 0)
					{
						pkt.Pack8((byte)b);
						pkt.Pack8(bitBytes[b]);
					}
				}
			}
			return pkt;
		}
	}
}
