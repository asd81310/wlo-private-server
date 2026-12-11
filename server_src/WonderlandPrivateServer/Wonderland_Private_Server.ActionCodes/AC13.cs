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
			if (r == null || p == null) return;
			try
			{
				byte sub = p.Unpack8();
				switch (sub)
				{
				case 1:
				{
					uint targetId = p.Unpack32();
					Player target = (cGlobal.gCharacterDataBase != null) ? cGlobal.gCharacterDataBase.GetOnlinePlayer(targetId) : null;
					string msg;
					PartyManager.Invite(r, target, out msg);
					break;
				}
				case 3:
				{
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
					uint targetId = (p.GetPtr() + 4 <= p.Count) ? p.Unpack32() : r.CharID;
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
					uint newLeaderId = p.Unpack32();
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
