using System;
using Game;
using Network;
using Network.ActionCodes;
using Server;

namespace Wonderland_Private_Server.ActionCodes
{
	public class AC13 : AC
	{
		public override int ID
		{
			get { return 13; }
		}

		public override void ProcessPkt(Player r, RecievePacket p)
		{
			if (r == null || r.CharID == 0 || p == null || p.Buffer == null) return;
			try
			{
				if (p.GetPtr() + 1 > p.Count) return;
				byte sub = p.Unpack8();
				switch (sub)
				{
				case 1:
				{
					if (p.GetPtr() + 4 > p.Count) return;
					uint targetId = p.Unpack32();
					if (targetId == 0) return;
					Player target = (cGlobal.gCharacterDataBase != null) ? cGlobal.gCharacterDataBase.GetOnlinePlayer(targetId) : null;
					string msg;
					PartyManager.Invite(r, target, out msg);
					break;
				}
				case 3:
				{
					if (p.GetPtr() + 5 > p.Count) return;
					byte resp = p.Unpack8();
					uint leaderId = p.Unpack32();
					if (resp == 1)
					{
						string msg;
						PartyManager.AcceptInvite(r, leaderId, out msg);
					}
					else
					{
						PartyManager.DeclineInvite(r, leaderId);
					}
					break;
				}
				case 4:
				{
					uint targetId;
					if (p.GetPtr() == p.Count)
					{
						targetId = r.CharID;
					}
					else if (p.GetPtr() + 4 <= p.Count)
					{
						targetId = p.Unpack32();
					}
					else
					{
						return;
					}
					if (!PartyManager.IsLeader(r.CharID) || targetId == r.CharID || targetId == 0)
					{
						PartyManager.Leave(r);
					}
					else
					{
						PartyManager.Kick(r, targetId);
					}
					break;
				}
				case 5:
				{
					if (p.GetPtr() + 4 > p.Count) return;
					uint newLeaderId = p.Unpack32();
					if (newLeaderId == 0) return;
					PartyManager.TransferLeader(r, newLeaderId);
					break;
				}
				case 10:
				{
					PartyManager.Leave(r);
					break;
				}
					default:
						PacketTrace.Unhandled(r, p, "AC13 switch has no case for this sub");
						break;
				}
			}
			catch
			{
			}
		}
	}
}
