using System;
using System.Collections.Generic;

namespace Network.Packets
{
	/// <summary>Typed S->C packet builders for AC 24 (Mission Notebook / Quest Flags).</summary>
	public static class MissionPackets
	{
		/// <summary>Client ongoing mission array capacity at player+0x2393 (1-based slots 1..200).</summary>
		public const int MaxOngoingSlots = 200;

		/// <summary>Client completed bit array byte capacity at player+0x25ef (1-based byteIdx 1..255).</summary>
		public const int MaxCompletedBitBytes = 255;

		/// <summary>Maximum 1-based BitIndex representable in 255 bitmask bytes (255 * 8 = 2040).</summary>
		public const int MaxBitIndex = MaxCompletedBitBytes * 8;

		public static bool TryGetBitPosition(ushort bitIndex, out int byteIdx, out byte bitMask)
		{
			if (bitIndex == 0 || bitIndex > MaxBitIndex)
			{
				byteIdx = 0;
				bitMask = 0;
				return false;
			}
			byteIdx = (bitIndex + 7) / 8;
			bitMask = (byte)(1 << ((bitIndex - 1) % 8));
			return true;
		}

		public static SendPacket ProgressAdd(ushort flagId, byte delta)
		{
			if (flagId == 0 || delta == 0) return null;
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(24);
			pkt.Pack8(1);
			pkt.Pack16(flagId);
			pkt.Pack8(delta);
			return pkt;
		}

		public static SendPacket ProgressSub(ushort flagId, byte delta)
		{
			if (flagId == 0 || delta == 0) return null;
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(24);
			pkt.Pack8(2);
			pkt.Pack16(flagId);
			pkt.Pack8(delta);
			return pkt;
		}

		public static SendPacket Clear(ushort flagId)
		{
			if (flagId == 0) return null;
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(24);
			pkt.Pack8(4);
			pkt.Pack16(flagId);
			return pkt;
		}

		public static SendPacket SetBit(ushort bitIndex, byte bitVal)
		{
			if (bitIndex == 0 || bitIndex > MaxBitIndex) return null;
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(24);
			pkt.Pack8(5);
			pkt.Pack16(bitIndex);
			pkt.Pack8((byte)(bitVal != 0 ? 1 : 0));
			return pkt;
		}

		public static SendPacket SyncOngoing(List<KeyValuePair<ushort, byte>> ongoing)
		{
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(24);
			pkt.Pack8(6);
			if (ongoing != null && ongoing.Count > 0)
			{
				HashSet<ushort> seen = new HashSet<ushort>();
				int slot = 0;
				for (int i = 0; i < ongoing.Count && slot < MaxOngoingSlots; i++)
				{
					KeyValuePair<ushort, byte> entry = ongoing[i];
					if (entry.Key == 0 || entry.Value == 0) continue;
					if (!seen.Add(entry.Key)) continue;
					slot++;
					pkt.Pack8((byte)slot);
					pkt.Pack16(entry.Key);
					pkt.Pack8(entry.Value);
				}
			}
			return pkt;
		}

		public static SendPacket SyncCompletedBits(byte[] bitBytes)
		{
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(24);
			pkt.Pack8(7);
			if (bitBytes != null && bitBytes.Length > 1)
			{
				int max = Math.Min(MaxCompletedBitBytes, bitBytes.Length - 1);
				for (int b = 1; b <= max; b++)
				{
					byte mask = bitBytes[b];
					if (mask != 0)
					{
						pkt.Pack8((byte)b);
						pkt.Pack8(mask);
					}
				}
			}
			return pkt;
		}
	}
}
