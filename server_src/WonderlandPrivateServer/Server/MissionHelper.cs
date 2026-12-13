using System;
using System.Collections.Generic;
using DataFiles;
using Game;
using Network;
using Network.Packets;

namespace Server
{
	public static class MissionHelper
	{
		public static void OnQuestFlagChanged(Player p, ushort flagId, int oldVal, int newVal)
		{
			if (p == null || flagId == 0 || oldVal == newVal || !MarkDatLoader.Loaded) return;
			MarkInfo info = MarkDatLoader.Get(flagId);
			if (info == null) return;

			if (info.BitIndex == 0)
			{
				int clampedOld = ClampProgress(oldVal);
				int clampedNew = ClampProgress(newVal);
				if (clampedOld == clampedNew) return;

				if (clampedNew == 0)
				{
					SafeSend(p, MissionPackets.Clear(flagId));
				}
				else if (clampedNew > clampedOld)
				{
					byte delta = (byte)(clampedNew - clampedOld);
					SafeSend(p, MissionPackets.ProgressAdd(flagId, delta));
				}
				else
				{
					byte delta = (byte)(clampedOld - clampedNew);
					SafeSend(p, MissionPackets.ProgressSub(flagId, delta));
				}
			}
			else
			{
				bool oldSet = oldVal > 0;
				bool newSet = newVal > 0;
				if (oldSet == newSet) return;

				byte bitVal = (byte)(newSet ? 1 : 0);
				SafeSend(p, MissionPackets.SetBit(info.BitIndex, bitVal));
			}
		}

		public static void SendAllMissionsOnLogin(Player p)
		{
			if (p == null || !MarkDatLoader.Loaded) return;
			List<KeyValuePair<ushort, int>> flags = GetQuestFlagsSafe(p);
			if (flags == null || flags.Count == 0) return;

			flags.Sort(delegate(KeyValuePair<ushort, int> a, KeyValuePair<ushort, int> b)
			{
				return a.Key.CompareTo(b.Key);
			});

			List<KeyValuePair<ushort, byte>> ongoing = new List<KeyValuePair<ushort, byte>>();
			HashSet<ushort> seenOngoing = new HashSet<ushort>();
			byte[] bitBytes = new byte[MissionPackets.MaxCompletedBitBytes + 1];
			bool hasBits = false;

			for (int i = 0; i < flags.Count; i++)
			{
				ushort flagId = flags[i].Key;
				int val = flags[i].Value;
				if (flagId == 0 || val <= 0) continue;

				MarkInfo info = MarkDatLoader.Get(flagId);
				if (info == null) continue;

				if (info.BitIndex == 0)
				{
					if (ongoing.Count < MissionPackets.MaxOngoingSlots && seenOngoing.Add(flagId))
					{
						ongoing.Add(new KeyValuePair<ushort, byte>(flagId, (byte)ClampProgress(val)));
					}
				}
				else
				{
					int byteIdx;
					byte bitMask;
					if (MissionPackets.TryGetBitPosition(info.BitIndex, out byteIdx, out bitMask))
					{
						bitBytes[byteIdx] |= bitMask;
						hasBits = true;
					}
				}
			}

			if (ongoing.Count > 0)
			{
				SendPacket ongoingPkt = MissionPackets.SyncOngoing(ongoing);
				if (ongoingPkt != null && ongoingPkt.Buffer != null && ongoingPkt.Buffer.Length > 6)
				{
					SafeSend(p, ongoingPkt);
				}
			}

			if (hasBits)
			{
				SendPacket bitsPkt = MissionPackets.SyncCompletedBits(bitBytes);
				if (bitsPkt != null && bitsPkt.Buffer != null && bitsPkt.Buffer.Length > 6)
				{
					SafeSend(p, bitsPkt);
				}
			}
		}

		private static int ClampProgress(int val)
		{
			if (val <= 0) return 0;
			if (val >= 255) return 255;
			return val;
		}

		private static List<KeyValuePair<ushort, int>> GetQuestFlagsSafe(Player p)
		{
			if (p == null) return null;
			try
			{
				return p.GetQuestFlagsSnapshot();
			}
			catch
			{
				return null;
			}
		}

		private static void SafeSend(Player p, SendPacket pkt)
		{
			if (p == null || pkt == null) return;
			try
			{
				p.Send(pkt);
			}
			catch
			{
			}
		}
	}
}
