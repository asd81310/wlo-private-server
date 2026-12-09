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
			if (p == null || !MarkDatLoader.Loaded) return;
			MarkInfo info = MarkDatLoader.Get(flagId);
			if (info == null) return;

			if (info.BitIndex == 0)
			{
				if (newVal <= 0)
				{
					if (oldVal > 0)
					{
						p.Send(MissionPackets.Clear(flagId));
					}
				}
				else if (newVal > oldVal)
				{
					int baseVal = Math.Max(0, oldVal);
					byte delta = (byte)Math.Min(255, newVal - baseVal);
					if (delta > 0)
					{
						p.Send(MissionPackets.ProgressAdd(flagId, delta));
					}
				}
				else if (newVal < oldVal)
				{
					byte delta = (byte)Math.Min(255, oldVal - newVal);
					if (delta > 0)
					{
						p.Send(MissionPackets.ProgressSub(flagId, delta));
					}
				}
			}
			else
			{
				byte bitVal = (byte)(newVal > 0 ? 1 : 0);
				p.Send(MissionPackets.SetBit(info.BitIndex, bitVal));
			}
		}

		public static void SendAllMissionsOnLogin(Player p)
		{
			if (p == null || !MarkDatLoader.Loaded) return;
			List<KeyValuePair<ushort, int>> flags = p.GetQuestFlagsSnapshot();
			if (flags == null || flags.Count == 0) return;

			List<KeyValuePair<ushort, byte>> ongoing = new List<KeyValuePair<ushort, byte>>();
			byte[] bitBytes = new byte[256];
			bool hasBits = false;

			for (int i = 0; i < flags.Count; i++)
			{
				ushort flagId = flags[i].Key;
				int val = flags[i].Value;
				if (val <= 0) continue;

				MarkInfo info = MarkDatLoader.Get(flagId);
				if (info == null) continue;

				if (info.BitIndex == 0)
				{
					if (ongoing.Count < 200)
					{
						ongoing.Add(new KeyValuePair<ushort, byte>(flagId, (byte)Math.Min(255, val)));
					}
				}
				else
				{
					int byteIdx = (info.BitIndex + 7) / 8;
					int bitPos = (info.BitIndex - 1) % 8;
					if (byteIdx >= 1 && byteIdx <= 255)
					{
						bitBytes[byteIdx] |= (byte)(1 << bitPos);
						hasBits = true;
					}
				}
			}

			if (ongoing.Count > 0)
			{
				p.Send(MissionPackets.SyncOngoing(ongoing));
			}

			if (hasBits)
			{
				p.Send(MissionPackets.SyncCompletedBits(bitBytes));
			}
		}
	}
}
