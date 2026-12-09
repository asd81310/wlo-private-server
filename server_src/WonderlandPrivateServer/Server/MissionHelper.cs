using System;
using System.Collections.Generic;
using DataFiles;
using Game;
using Network;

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
						p.Send(Tools.FromFormat("bbW", 24, 4, flagId));
					}
				}
				else if (newVal > oldVal)
				{
					int baseVal = Math.Max(0, oldVal);
					byte delta = (byte)Math.Min(255, newVal - baseVal);
					if (delta > 0)
					{
						p.Send(Tools.FromFormat("bbWb", 24, 1, flagId, delta));
					}
				}
				else if (newVal < oldVal)
				{
					byte delta = (byte)Math.Min(255, oldVal - newVal);
					if (delta > 0)
					{
						p.Send(Tools.FromFormat("bbWb", 24, 2, flagId, delta));
					}
				}
			}
			else
			{
				byte bitVal = (byte)(newVal > 0 ? 1 : 0);
				p.Send(Tools.FromFormat("bbWb", 24, 5, info.BitIndex, bitVal));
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
				SendPacket pkt6 = new SendPacket(17652);
				pkt6.Pack8(24);
				pkt6.Pack8(6);
				for (int i = 0; i < ongoing.Count; i++)
				{
					pkt6.Pack8((byte)(i + 1));
					pkt6.Pack16(ongoing[i].Key);
					pkt6.Pack8(ongoing[i].Value);
				}
				p.Send(pkt6);
			}

			if (hasBits)
			{
				SendPacket pkt7 = new SendPacket(17652);
				pkt7.Pack8(24);
				pkt7.Pack8(7);
				for (int b = 1; b <= 255; b++)
				{
					if (bitBytes[b] != 0)
					{
						pkt7.Pack8((byte)b);
						pkt7.Pack8(bitBytes[b]);
					}
				}
				p.Send(pkt7);
			}
		}
	}
}
