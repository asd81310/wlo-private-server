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
			if (r == null || p == null) return;
			byte sub = p.Unpack8();
			if (sub == 1 && p.GetPtr() + 2 <= p.Count)
			{
				ushort bagItemId = p.Unpack16();
				if (p.GetPtr() < p.Count)
				{
					p.Unpack8(); // cachedVer
				}
				SendPreview(r, bagItemId);
			}
		}

		public static bool SendPreview(Player r, ushort bagItemId)
		{
			if (r == null || bagItemId == 0) return false;
			List<KeyValuePair<ushort, byte>> rewards = MallBoxHelper.GetPreviewRewards(bagItemId);
			if (rewards == null || rewards.Count == 0) return false;

			int count = Math.Min(rewards.Count, 255);
			SendPacket sp = new SendPacket(17652);
			sp.Pack8(91);
			sp.Pack8(2);
			sp.Pack16(bagItemId);
			sp.Pack8(1); // version = 1
			for (int i = 0; i < count; i++)
			{
				sp.Pack16(rewards[i].Key);
				sp.Pack8((rewards[i].Value > 0) ? rewards[i].Value : (byte)1);
			}
			r.Send(sp);
			return true;
		}
	}
}
