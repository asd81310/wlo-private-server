using System;
using System.Collections.Generic;
using Game;
using Network;
using Network.ActionCodes;
using Server;

namespace Wonderland_Private_Server.ActionCodes
{
	public class AC91 : AC
	{
		public override int ID
		{
			get { return 91; }
		}

		public override void ProcessPkt(Player r, RecievePacket p)
		{
			if (r == null || p == null || p.Buffer == null || p.GetPtr() >= p.Count) return;
			byte sub = p.Unpack8();
			if (sub == 1)
			{
				if (p.GetPtr() + 2 > p.Count) return;
				ushort bagItemId = p.Unpack16();
				if (p.GetPtr() < p.Count)
				{
					p.Unpack8(); // cachedVer
				}
				SendPreview(r, bagItemId);
				return;
			}
			PacketTrace.Unhandled(r, p, "AC91 unhandled sub");
		}

		public static bool SendPreview(Player r, ushort bagItemId)
		{
			if (r == null || bagItemId == 0) return false;
			List<KeyValuePair<ushort, byte>> rewards = null;
			try
			{
				rewards = MallBoxHelper.GetPreviewRewards(bagItemId);
			}
			catch
			{
				rewards = null;
			}
			if (rewards == null || rewards.Count == 0) return false;

			List<KeyValuePair<ushort, byte>> valid = new List<KeyValuePair<ushort, byte>>();
			for (int i = 0; i < rewards.Count && valid.Count < 255; i++)
			{
				if (rewards[i].Key == 0) continue;
				byte qty = (rewards[i].Value > 0) ? rewards[i].Value : (byte)1;
				valid.Add(new KeyValuePair<ushort, byte>(rewards[i].Key, qty));
			}
			if (valid.Count == 0) return false;

			SendPacket sp = new SendPacket(17652);
			sp.Pack8(91);
			sp.Pack8(2);
			sp.Pack16(bagItemId);
			sp.Pack8(MallBoxHelper.CustomBoxesVersion);
			for (int i = 0; i < valid.Count; i++)
			{
				sp.Pack16(valid[i].Key);
				sp.Pack8(valid[i].Value);
			}
			r.Send(sp);
			return true;
		}
	}
}
