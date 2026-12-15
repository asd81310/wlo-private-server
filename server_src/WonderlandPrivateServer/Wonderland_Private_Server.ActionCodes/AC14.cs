using System;
using System.Collections.Generic;
using Game;
using Network;
using Network.ActionCodes;

namespace Wonderland_Private_Server.ActionCodes
{
	public class AC14 : AC
	{
		public const int MaxFriends = 50;

		public override int ID
		{
			get { return 14; }
		}

		private static bool IsPlayerConnected(Player p)
		{
			if (p == null) return false;
			try
			{
				return !p.isDisconnected();
			}
			catch
			{
				return false;
			}
		}

		public override void ProcessPkt(Player r, RecievePacket p)
		{
			if (r == null || p == null) return;
			try
			{
				if (p.GetPtr() >= p.Count) return;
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
					TryAddFriend(r, targetId);
					break;
				}
				case 4:
				{
					if (p.GetPtr() + 4 > p.Count) break;
					uint targetId = p.Unpack32();
					TryRemoveFriend(r, targetId);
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

		public static bool TryAddFriend(Player r, uint targetId)
		{
			if (r == null || r.CharID == 0) return false;
			if (targetId == 0 || targetId == r.CharID) return false;
			if (r.HasFriend(targetId)) return false;
			List<uint> snap = r.GetFriendsSnapshot();
			if (snap != null && snap.Count >= MaxFriends) return false;
			if (!r.AddFriend(targetId)) return false;
			SendFriendEntry(r, targetId);
			return true;
		}

		public static bool TryRemoveFriend(Player r, uint targetId)
		{
			if (r == null || r.CharID == 0) return false;
			if (targetId == 0 || targetId == r.CharID) return false;
			if (!r.HasFriend(targetId)) return false;
			if (!r.RemoveFriend(targetId)) return false;
			if (IsPlayerConnected(r))
			{
				SendPacket del = new SendPacket(17652);
				del.Pack8(14);
				del.Pack8(4);
				del.Pack32(targetId);
				r.Send(del);
			}
			return true;
		}

		public static void SendFriendListOnLogin(Player p)
		{
			if (p == null) return;
			List<uint> list = p.GetFriendsSnapshot();
			if (list == null) return;
			int sent = 0;
			for (int i = 0; i < list.Count && sent < MaxFriends; i++)
			{
				uint fid = list[i];
				if (fid == 0 || fid == p.CharID) continue;
				try
				{
					SendFriendEntry(p, fid);
				}
				catch
				{
				}
				sent++;
			}
		}

		public static void SendFriendEntry(Player p, uint friendCharId)
		{
			SendFriendEntry(p, friendCharId, -1);
		}

		public static void SendFriendEntry(Player p, uint friendCharId, int onlineOverride)
		{
			if (p == null || friendCharId == 0 || friendCharId == p.CharID) return;
			Player online = (cGlobal.gCharacterDataBase != null) ? cGlobal.gCharacterDataBase.GetOnlinePlayer(friendCharId) : null;
			SendFriendEntryInternal(p, friendCharId, online, onlineOverride);
		}

		private static void SendFriendEntryInternal(Player p, uint friendCharId, Player friendObj, int onlineOverride)
		{
			if (p == null || friendCharId == 0 || friendCharId == p.CharID) return;
			if (!IsPlayerConnected(p)) return;
			string name = (friendObj != null && !string.IsNullOrEmpty(friendObj.CharName)) ? friendObj.CharName : ("ID:" + friendCharId);
			byte lv = (friendObj != null) ? friendObj.Level : (byte)1;
			byte elem = (friendObj != null) ? (byte)friendObj.Element : (byte)0;
			byte body = (friendObj != null) ? (byte)friendObj.Body : (byte)1;
			byte head = (friendObj != null) ? friendObj.Head : (byte)1;
			byte isOnline = (onlineOverride >= 0)
				? (byte)((onlineOverride > 0) ? 1 : 0)
				: (byte)(IsPlayerConnected(friendObj) ? 1 : 0);

			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(14);
			pkt.Pack8(8);
			pkt.Pack32(friendCharId);
			pkt.Pack8(isOnline);
			pkt.PackString(name);
			pkt.Pack8(lv);
			pkt.Pack8(elem);
			byte reborn = (friendObj != null && friendObj.Reborn) ? (byte)1 : (byte)0;
			byte job = (friendObj != null) ? (byte)friendObj.Job : (byte)0;
			ushort hairColor = (friendObj != null) ? friendObj.HairColor : (ushort)0;
			ushort skinColor = (friendObj != null) ? friendObj.SkinColor : (ushort)0;
			ushort clothingColor = (friendObj != null) ? friendObj.ClothingColor : (ushort)0;
			ushort eyeColor = (friendObj != null) ? friendObj.EyeColor : (ushort)0;
			pkt.Pack8(body);
			pkt.Pack8(head);
			pkt.Pack8(reborn);
			pkt.Pack8(job);
			pkt.Pack16(hairColor);
			pkt.Pack16(skinColor);
			pkt.Pack16(clothingColor);
			pkt.Pack16(eyeColor);
			p.Send(pkt);
		}

		public static void NotifyOnlineStatus(Player p, bool online)
		{
			if (p == null || p.CharID == 0 || cGlobal.gCharacterDataBase == null) return;
			List<Player> all = cGlobal.gCharacterDataBase.GetAllOnlinePlayers();
			if (all == null) return;
			bool selfConnected = online && IsPlayerConnected(p);
			for (int i = 0; i < all.Count; i++)
			{
				Player other = all[i];
				if (other == null || other.CharID == 0 || other.CharID == p.CharID) continue;
				if (!IsPlayerConnected(other)) continue;
				if (other.HasFriend(p.CharID))
				{
					try
					{
						SendFriendEntryInternal(other, p.CharID, p, online ? 1 : 0);
					}
					catch
					{
					}
				}
				if (selfConnected && p.HasFriend(other.CharID))
				{
					try
					{
						SendFriendEntryInternal(p, other.CharID, other, 1);
					}
					catch
					{
					}
				}
			}
		}
	}
}
