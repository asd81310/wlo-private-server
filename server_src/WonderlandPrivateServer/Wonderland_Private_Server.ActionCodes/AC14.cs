using System;
using System.Collections.Generic;
using Game;
using Network;
using Network.ActionCodes;

namespace Wonderland_Private_Server.ActionCodes
{
	public class AC14 : AC
	{
		public override int ID
		{
			get { return 14; }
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
				case 5:
					SendFriendListOnLogin(r);
					break;
				case 2:
				case 3:
				{
					if (p.GetPtr() + 4 > p.Count) break;
					uint targetId = p.Unpack32();
					if (targetId == 0 || targetId == r.CharID) break;
					if (r.AddFriend(targetId))
					{
						SendFriendEntry(r, targetId);
					}
					break;
				}
				case 4:
				{
					if (p.GetPtr() + 4 > p.Count) break;
					uint targetId = p.Unpack32();
					if (targetId == 0 || targetId == r.CharID) break;
					if (r.RemoveFriend(targetId))
					{
						SendPacket del = new SendPacket(17652);
						del.Pack8(14);
						del.Pack8(4);
						del.Pack32(targetId);
						r.Send(del);
					}
					break;
				}
					default:
						PacketTrace.Unhandled(r, p, "AC14 switch has no case for this sub");
						break;
				}
			}
			catch
			{
			}
		}

		public static void SendFriendListOnLogin(Player p)
		{
			if (p == null) return;
			List<uint> list = p.GetFriendsSnapshot();
			for (int i = 0; i < list.Count; i++)
			{
				SendFriendEntry(p, list[i]);
			}
		}

		public static void SendFriendEntry(Player p, uint friendCharId)
		{
			SendFriendEntry(p, friendCharId, -1);
		}

		public static void SendFriendEntry(Player p, uint friendCharId, int onlineOverride)
		{
			if (p == null || friendCharId == 0) return;
			Player online = (cGlobal.gCharacterDataBase != null) ? cGlobal.gCharacterDataBase.GetOnlinePlayer(friendCharId) : null;
			string name = (online != null && !string.IsNullOrEmpty(online.CharName)) ? online.CharName : ("ID:" + friendCharId);
			byte lv = (online != null) ? online.Level : (byte)1;
			byte elem = (online != null) ? (byte)online.Element : (byte)0;
			byte body = (online != null) ? (byte)online.Body : (byte)1;
			byte head = (online != null) ? online.Head : (byte)1;
			byte isOnline = (onlineOverride >= 0)
				? (byte)((onlineOverride > 0) ? 1 : 0)
				: (byte)((online != null && !online.isDisconnected()) ? 1 : 0);

			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(14);
			pkt.Pack8(8);
			pkt.Pack32(friendCharId);
			pkt.Pack8(isOnline);
			pkt.PackString(name);
			pkt.Pack8(lv);
			pkt.Pack8(elem);
			pkt.Pack8(body);
			pkt.Pack8(head);
			pkt.Pack8(0);
			pkt.Pack8(0);
			pkt.Pack32(0u);
			pkt.Pack32(0u);
			p.Send(pkt);
		}

		public static void NotifyOnlineStatus(Player p, bool online)
		{
			if (p == null || p.CharID == 0 || cGlobal.gCharacterDataBase == null) return;
			List<Player> all = cGlobal.gCharacterDataBase.GetAllOnlinePlayers();
			for (int i = 0; i < all.Count; i++)
			{
				Player other = all[i];
				if (other == null || other.CharID == p.CharID) continue;
				if (other.HasFriend(p.CharID))
				{
					SendFriendEntry(other, p.CharID, online ? 1 : 0);
				}
			}
		}
	}
}
