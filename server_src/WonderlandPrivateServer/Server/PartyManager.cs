using System;
using System.Collections.Generic;
using System.Text;
using Game;
using Game.Maps;
using Network;

namespace Server
{
	public sealed class PartyGroup
	{
		public uint LeaderId;
		public readonly List<uint> Members = new List<uint>();
	}

	public static class PartyManager
	{
		private static readonly object _sync = new object();
		private static readonly Dictionary<uint, PartyGroup> _byMember = new Dictionary<uint, PartyGroup>();
		private static readonly Dictionary<uint, uint> _pendingInvites = new Dictionary<uint, uint>(); // targetId -> leaderId

		private static Player GetOnline(uint charId)
		{
			if (charId == 0 || cGlobal.gCharacterDataBase == null) return null;
			return cGlobal.gCharacterDataBase.GetOnlinePlayer(charId);
		}

		private static void SendNotice(Player p, string msg)
		{
			if (p == null || string.IsNullOrEmpty(msg)) return;
			try
			{
				SendPacket pkt = new SendPacket(17652);
				pkt.Pack8(2);
				pkt.Pack8(2);
				pkt.Pack32(p.CharID);
				byte[] bytes = Encoding.GetEncoding(950).GetBytes(msg);
				if (bytes.Length > 0) pkt.PackArray(bytes);
				p.Send(pkt);
			}
			catch
			{
			}
		}

		private static void SendToMembers(uint[] memberIds, SendPacket pkt)
		{
			if (memberIds == null || pkt == null) return;
			for (int i = 0; i < memberIds.Length; i++)
			{
				Player m = GetOnline(memberIds[i]);
				if (m != null)
				{
					m.Send(pkt);
				}
			}
		}

		private static void SendToParty(PartyGroup grp, SendPacket pkt)
		{
			if (grp == null || pkt == null) return;
			uint[] members;
			lock (_sync)
			{
				members = grp.Members.ToArray();
			}
			SendToMembers(members, pkt);
		}

		public static PartyGroup GetParty(uint charId)
		{
			lock (_sync)
			{
				PartyGroup grp;
				return _byMember.TryGetValue(charId, out grp) ? grp : null;
			}
		}

		public static List<uint> GetPartyMembers(uint charId)
		{
			lock (_sync)
			{
				PartyGroup grp;
				if (!_byMember.TryGetValue(charId, out grp) || grp == null)
				{
					return new List<uint>();
				}
				return new List<uint>(grp.Members);
			}
		}

		public static bool IsLeader(uint charId)
		{
			lock (_sync)
			{
				PartyGroup grp;
				return _byMember.TryGetValue(charId, out grp) && grp != null && grp.LeaderId == charId;
			}
		}

		public static bool Invite(Player leader, Player target, out string msg)
		{
			msg = "";
			if (leader == null || target == null || leader.CharID == 0 || target.CharID == 0)
			{
				msg = "找不到目標玩家";
				return false;
			}
			if (leader.CharID == target.CharID)
			{
				msg = "無法邀請自己";
				return false;
			}
			if (BattleManager.IsInBattle(leader.CharID) || BattleManager.IsInBattle(target.CharID))
			{
				msg = "戰鬥中無法組隊";
				return false;
			}
			lock (_sync)
			{
				PartyGroup targetGrp;
				if (_byMember.TryGetValue(target.CharID, out targetGrp) && targetGrp != null)
				{
					msg = target.CharName + " 已經在隊伍中";
					return false;
				}
				PartyGroup leaderGrp;
				if (_byMember.TryGetValue(leader.CharID, out leaderGrp) && leaderGrp != null)
				{
					if (leaderGrp.LeaderId != leader.CharID)
					{
						msg = "只有隊長可以邀請成員";
						return false;
					}
					if (leaderGrp.Members.Count >= 4)
					{
						msg = "隊伍人數已達上限 (4人)";
						return false;
					}
				}
				_pendingInvites[target.CharID] = leader.CharID;
			}

			SendPacket inv = new SendPacket(17652);
			inv.Pack8(13);
			inv.Pack8(1);
			inv.Pack32(leader.CharID);
			target.Send(inv);
			SendNotice(target, string.Format("[組隊] {0} 邀請你加入隊伍（輸入 :party accept 接受）", leader.CharName));
			msg = "已發送組隊邀請給 " + target.CharName;
			return true;
		}

		public static bool AcceptInvite(Player target, uint leaderId, out string msg)
		{
			msg = "";
			if (target == null || target.CharID == 0)
			{
				msg = "玩家無效";
				return false;
			}
			uint[] memberSnapshot = null;
			uint leaderSnapshot = 0;
			uint resolvedLeader = leaderId;
			lock (_sync)
			{
				uint pendingLeader = 0;
				if (!_pendingInvites.TryGetValue(target.CharID, out pendingLeader))
				{
					msg = "目前沒有待處理的組隊邀請";
					return false;
				}
				if (resolvedLeader == 0) resolvedLeader = pendingLeader;
				if (resolvedLeader != pendingLeader)
				{
					msg = "組隊邀請已過期";
					return false;
				}
				_pendingInvites.Remove(target.CharID);

				if (_byMember.ContainsKey(target.CharID))
				{
					msg = "你已經在隊伍中";
					return false;
				}
				if (GetOnline(resolvedLeader) == null)
				{
					msg = "隊長已離線";
					return false;
				}

				PartyGroup grp;
				if (!_byMember.TryGetValue(resolvedLeader, out grp) || grp == null)
				{
					grp = new PartyGroup();
					grp.LeaderId = resolvedLeader;
					grp.Members.Add(resolvedLeader);
					_byMember[resolvedLeader] = grp;
				}
				else if (grp.LeaderId != resolvedLeader)
				{
					msg = "對方已不再是隊長";
					return false;
				}
				if (grp.Members.Count >= 4)
				{
					msg = "隊伍人數已滿";
					return false;
				}
				grp.Members.Add(target.CharID);
				_byMember[target.CharID] = grp;
				memberSnapshot = grp.Members.ToArray();
				leaderSnapshot = grp.LeaderId;
			}

			for (int i = 0; i < memberSnapshot.Length; i++)
			{
				uint mId = memberSnapshot[i];
				if (mId == leaderSnapshot) continue;
				SendPacket joinPkt = new SendPacket(17652);
				joinPkt.Pack8(13);
				joinPkt.Pack8(5);
				joinPkt.Pack32(leaderSnapshot);
				joinPkt.Pack32(mId);
				SendToMembers(memberSnapshot, joinPkt);
			}
			msg = "已加入隊伍";
			return true;
		}

		public static void DeclineInvite(Player target, uint leaderId)
		{
			if (target == null) return;
			uint pending = 0;
			lock (_sync)
			{
				if (_pendingInvites.TryGetValue(target.CharID, out pending))
				{
					if (leaderId == 0 || pending == leaderId)
					{
						_pendingInvites.Remove(target.CharID);
					}
				}
			}
			if (pending > 0)
			{
				Player lp = GetOnline(pending);
				if (lp != null) SendNotice(lp, "[組隊] " + target.CharName + " 拒絕了你的組隊邀請");
			}
		}

		public static bool Leave(Player p)
		{
			if (p == null || p.CharID == 0) return false;
			return RemoveMemberInternal(p.CharID);
		}

		public static bool Kick(Player leader, uint targetId)
		{
			if (leader == null || targetId == 0) return false;
			lock (_sync)
			{
				PartyGroup grp;
				if (!_byMember.TryGetValue(leader.CharID, out grp) || grp == null || grp.LeaderId != leader.CharID)
				{
					return false;
				}
				if (!grp.Members.Contains(targetId))
				{
					return false;
				}
			}
			return RemoveMemberInternal(targetId);
		}

		public static bool TransferLeader(Player leader, uint newLeaderId)
		{
			if (leader == null || newLeaderId == 0 || leader.CharID == newLeaderId) return false;
			uint[] memberSnapshot = null;
			lock (_sync)
			{
				PartyGroup grp;
				if (!_byMember.TryGetValue(leader.CharID, out grp) || grp == null || grp.LeaderId != leader.CharID)
				{
					return false;
				}
				if (!grp.Members.Contains(newLeaderId))
				{
					return false;
				}
				grp.LeaderId = newLeaderId;
				memberSnapshot = grp.Members.ToArray();
			}
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(13);
			pkt.Pack8(12);
			pkt.Pack32(newLeaderId);
			SendToMembers(memberSnapshot, pkt);
			return true;
		}

		public static void OnPlayerDisconnect(uint charId)
		{
			if (charId == 0) return;
			lock (_sync)
			{
				_pendingInvites.Remove(charId);
				List<uint> staleTargets = new List<uint>();
				foreach (KeyValuePair<uint, uint> kv in _pendingInvites)
				{
					if (kv.Value == charId)
					{
						staleTargets.Add(kv.Key);
					}
				}
				for (int i = 0; i < staleTargets.Count; i++)
				{
					_pendingInvites.Remove(staleTargets[i]);
				}
			}
			RemoveMemberInternal(charId);
		}

		private static bool RemoveMemberInternal(uint charId)
		{
			List<uint> notifyIds = new List<uint>();
			uint newLeaderId = 0;
			bool disbanded = false;
			lock (_sync)
			{
				PartyGroup grp;
				if (!_byMember.TryGetValue(charId, out grp) || grp == null)
				{
					return false;
				}
				notifyIds.AddRange(grp.Members);
				grp.Members.Remove(charId);
				_byMember.Remove(charId);

				if (grp.Members.Count <= 1)
				{
					disbanded = true;
					for (int i = 0; i < grp.Members.Count; i++)
					{
						_byMember.Remove(grp.Members[i]);
					}
					grp.Members.Clear();
				}
				else if (grp.LeaderId == charId)
				{
					grp.LeaderId = grp.Members[0];
					newLeaderId = grp.LeaderId;
				}
			}

			SendPacket leavePkt = new SendPacket(17652);
			leavePkt.Pack8(13);
			leavePkt.Pack8(4);
			leavePkt.Pack32(charId);
			for (int i = 0; i < notifyIds.Count; i++)
			{
				Player m = GetOnline(notifyIds[i]);
				if (m != null) m.Send(leavePkt);
			}
			if (!disbanded && newLeaderId > 0)
			{
				SendPacket leadPkt = new SendPacket(17652);
				leadPkt.Pack8(13);
				leadPkt.Pack8(12);
				leadPkt.Pack32(newLeaderId);
				for (int i = 0; i < notifyIds.Count; i++)
				{
					if (notifyIds[i] == charId) continue;
					Player m = GetOnline(notifyIds[i]);
					if (m != null) m.Send(leadPkt);
				}
			}
			return true;
		}

		public static void OnLeaderWarped(Player leader, ushort dstMap, ushort dstX, ushort dstY)
		{
			if (leader == null || leader.CurMap == null) return;
			List<uint> members = GetPartyMembers(leader.CharID);
			if (members.Count <= 1) return;
			if (!IsLeader(leader.CharID)) return;

			ushort prevMap = (leader.PrevMap != null) ? leader.PrevMap.DstMap : (ushort)0;
			List<Player> warpedMembers = new List<Player>();
			for (int i = 0; i < members.Count; i++)
			{
				uint mId = members[i];
				if (mId == leader.CharID) continue;
				Player m = GetOnline(mId);
				if (m == null || m.CurMap == null) continue;
				if (BattleManager.IsInBattle(m.CharID)) continue;
				if (prevMap == 0 || m.CurMap.MapID == prevMap)
				{
					WarpData wd = new WarpData();
					wd.DstMap = dstMap;
					wd.DstX_Axis = dstX;
					wd.DstY_Axis = dstY;
					m.CurMap.Teleport(TeleportType.CmD, m, 0, wd);
					warpedMembers.Add(m);
				}
			}
			for (int i = 0; i < warpedMembers.Count; i++)
			{
				SendPacket joinPkt = new SendPacket(17652);
				joinPkt.Pack8(13);
				joinPkt.Pack8(5);
				joinPkt.Pack32(leader.CharID);
				joinPkt.Pack32(warpedMembers[i].CharID);
				leader.Send(joinPkt);
				warpedMembers[i].Send(joinPkt);
			}
		}
	}
}
