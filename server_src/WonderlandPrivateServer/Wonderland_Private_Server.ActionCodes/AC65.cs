using System;
using Game;
using Game.Code;
using Network;
using Network.ActionCodes;

namespace Wonderland_Private_Server.ActionCodes
{
	public class AC65 : AC
	{
		public override int ID
		{
			get { return 65; }
		}

		public override void ProcessPkt(Player r, RecievePacket p)
		{
			if (r == null || p == null) return;
			try
			{
				byte sub = p.Unpack8();
				switch (sub)
				{
				case 1:
				{
					uint ownerId = p.Unpack32();
					GameMap gm = r.CurMap as GameMap;
					if (gm != null)
					{
						gm.onEnterTent(ownerId, r);
					}
					break;
				}
				case 3:
				{
					if (r.Tent != null)
					{
						if (r.Tent.IsClosed)
						{
							r.Tent.Open();
						}
					}
					break;
				}
				case 2:
				case 4:
				{
					if (r.CurMap is Tent)
					{
						Tent curTent = (Tent)r.CurMap;
						if (curTent.Owner == r)
						{
							curTent.Close();
						}
						else
						{
							curTent.Exit(r);
						}
					}
					else if (r.Tent != null && !r.Tent.IsClosed)
					{
						r.Tent.Close();
					}
					break;
				}
				case 5:
				{
					if (r.CurMap is Tent)
					{
						((Tent)r.CurMap).Exit(r);
					}
					else if (r.Tent != null)
					{
						r.Tent.Exit(r);
					}
					break;
				}
				case 14:
				{
					if (r.Tent != null)
					{
						bool locked = (p.Count >= 3) ? (p.Unpack8() != 0) : !r.Tent.Locked;
						r.Tent.SetLocked(locked);
					}
					break;
				}
				default:
					PacketTrace.Unhandled(r, p, "AC65 switch has no case for this sub");
					break;
				}
			}
			catch
			{
			}
		}
	}
}
