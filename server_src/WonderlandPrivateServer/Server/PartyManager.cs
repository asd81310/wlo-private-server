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
		public const int MaxPartySize = 4;

		private static readonly object _sync = new object();
		private static readonly Dictionary<uint, PartyGroup> _byMember = new Dictionary<uint, PartyGroup>();
		private static readonly Dictionary<uint, uint> _pendingInvites = new Dictionary<uint, uint>(); // targetId -> leaderId

		private static Player GetOnline(uint charId)
		{
			if (charId == 0 || cGlobal.gCharacterDataBase == null) return null;
			return cGlobal.gCharacterDataBase.GetOnlinePlayer(charId);
		}

		private static bool IsOnlineAndConnected(Player p)
		{
			if (p == null || p.CharID == 0 || p.isDisconnected()) return false;
			if (cGlobal.gCharacterDataBase != null && GetOnline(p.CharID) == null) return false;
			return true;
		}

		private static bool IsOnlineAndConnected(uint charId)
		{
			if (charId == 0) return false;
			if (cGlobal.gCharacterDataBase == null) return true;
			Player p = GetOnline(charId);
			return p != null && !p.isDisconnected();
		}

		private static bool IsSameMap(Player a, Player b)
		{
			if (a == null || b == null || a.CurMap == null || b.CurMap == null) return false;
			if (object.ReferenceEquals(a.CurMap, b.CurMap)) return true;
			return a.CurMap.MapID > 0 && a.CurMap.MapID == b.CurMap.MapID;
		}

		private static bool AnyMemberInBattleLocked(PartyGroup grp)
		{
			if (grp == null) return false;
			for (int i = 0; i < grp.Members.Count; i++)
			{
				if (BattleManager.IsInBattle(grp.Members[i])) return true;
			}
			return false;
		}

		private static void ClearPendingInvitesFromLeaderLocked(uint leaderId)
		{
			if (leaderId == 0 || _pendingInvites.Count == 0) return;
			List<uint> staleTargets = new List<uint>();
			foreach (KeyValuePair<uint, uint> kv in _pendingInvites)
			{
				if (kv.Value == leaderId)
				{
					staleTargets.Add(kv.Key);
				}
			}
			for (int i = 0; i < staleTargets.Count; i++)
			{
				_pendingInvites.Remove(staleTargets[i]);
			}
		}

		private static uint SelectNextLeaderLocked(PartyGroup grp)
		{
			if (grp == null || grp.Members.Count == 0) return 0;
			for (int i = 0; i < grp.Members.Count; i++)
			{
				if (IsOnlineAndConnected(grp.Members[i]))
				{
					return grp.Members[i];
				}
			}
			return grp.Members[0];
		}

		private static void SendNotice(Player p, string msg)
		{
			if (p == null || p.isDisconnected() || string.IsNullOrEmpty(msg)) return;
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
				if (m != null && !m.isDisconnected())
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
			if (!IsOnlineAndConnected(leader) || !IsOnlineAndConnected(target))
			{
				msg = "目標玩家已離線";
				return false;
			}
			if (!IsSameMap(leader, target))
			{
				msg = "必須在同一地圖才能邀請組隊";
				return false;
			}
			lock (_sync)
			{
				if (BattleManager.IsInBattle(leader.CharID) || BattleManager.IsInBattle(target.CharID))
				{
					msg = "戰鬥中無法組隊";
					return false;
				}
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
					if (AnyMemberInBattleLocked(leaderGrp))
					{
						msg = "隊伍戰鬥中無法邀請新成員";
						return false;
					}
					if (leaderGrp.Members.Count >= MaxPartySize)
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
			if (target == null || target.CharID == 0 || !IsOnlineAndConnected(target))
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
				if (BattleManager.IsInBattle(target.CharID) || BattleManager.IsInBattle(resolvedLeader))
				{
					msg = "戰鬥中無法加入隊伍";
					return false;
				}

				Player leaderPlayer = GetOnline(resolvedLeader);
				if (leaderPlayer == null || leaderPlayer.isDisconnected())
				{
					_pendingInvites.Remove(target.CharID);
					msg = "隊長已離線";
					return false;
				}
				if (!IsSameMap(leaderPlayer, target))
				{
					_pendingInvites.Remove(target.CharID);
					msg = "與隊長不在同一地圖，無法加入隊伍";
					return false;
				}
				if (_byMember.ContainsKey(target.CharID))
				{
					_pendingInvites.Remove(target.CharID);
					msg = "你已經在隊伍中";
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
				else
				{
					if (grp.LeaderId != resolvedLeader)
					{
						_pendingInvites.Remove(target.CharID);
						msg = "對方已不再是隊長";
						return false;
					}
					if (AnyMemberInBattleLocked(grp))
					{
						msg = "隊伍戰鬥中無法加入";
						return false;
					}
					if (grp.Members.Count >= MaxPartySize)
					{
						_pendingInvites.Remove(target.CharID);
						msg = "隊伍人數已滿";
						return false;
					}
					if (grp.Members.Contains(target.CharID))
					{
						_pendingInvites.Remove(target.CharID);
						msg = "你已經在隊伍中";
						return false;
					}
				}

				_pendingInvites.Remove(target.CharID);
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
			if (target == null || target.CharID == 0) return;
			uint notifyLeaderId = 0;
			lock (_sync)
			{
				uint pending = 0;
				if (_pendingInvites.TryGetValue(target.CharID, out pending))
				{
					if (leaderId == 0 || pending == leaderId)
					{
						_pendingInvites.Remove(target.CharID);
						notifyLeaderId = pending;
					}
				}
			}
			if (notifyLeaderId > 0)
			{
				Player lp = GetOnline(notifyLeaderId);
				if (lp != null && !lp.isDisconnected()) SendNotice(lp, "[組隊] " + target.CharName + " 拒絕了你的組隊邀請");
			}
		}

		public static bool Leave(Player p)
		{
			if (p == null || p.CharID == 0) return false;
			if (BattleManager.IsInBattle(p.CharID)) return false;
			return RemoveMemberInternal(p.CharID, false);
		}

		public static bool Kick(Player leader, uint targetId)
		{
			if (leader == null || leader.CharID == 0 || targetId == 0 || leader.CharID == targetId) return false;
			List<uint> notifyIds = new List<uint>();
			uint newLeaderId = 0;
			bool disbanded = false;
			lock (_sync)
			{
				if (BattleManager.IsInBattle(leader.CharID) || BattleManager.IsInBattle(targetId))
				{
					return false;
				}
				PartyGroup grp;
				if (!_byMember.TryGetValue(leader.CharID, out grp) || grp == null || grp.LeaderId != leader.CharID)
				{
					return false;
				}
				if (AnyMemberInBattleLocked(grp))
				{
					return false;
				}
				if (!grp.Members.Contains(targetId))
				{
					return false;
				}
				if (!RemoveMemberLocked(targetId, notifyIds, out newLeaderId, out disbanded))
				{
					return false;
				}
			}
			SendRemovalNotifications(targetId, notifyIds, newLeaderId, disbanded);
			return true;
		}

		public static bool TransferLeader(Player leader, uint newLeaderId)
		{
			if (leader == null || leader.CharID == 0 || newLeaderId == 0 || leader.CharID == newLeaderId) return false;
			uint[] memberSnapshot = null;
			lock (_sync)
			{
				if (BattleManager.IsInBattle(leader.CharID) || BattleManager.IsInBattle(newLeaderId))
				{
					return false;
				}
				PartyGroup grp;
				if (!_byMember.TryGetValue(leader.CharID, out grp) || grp == null || grp.LeaderId != leader.CharID)
				{
					return false;
				}
				if (AnyMemberInBattleLocked(grp))
				{
					return false;
				}
				if (!grp.Members.Contains(newLeaderId))
				{
					return false;
				}
				if (!IsOnlineAndConnected(newLeaderId))
				{
					return false;
				}
				grp.LeaderId = newLeaderId;
				ClearPendingInvitesFromLeaderLocked(leader.CharID);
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
			List<uint> notifyIds = new List<uint>();
			uint newLeaderId = 0;
			bool disbanded = false;
			bool removed = false;
			lock (_sync)
			{
				_pendingInvites.Remove(charId);
				ClearPendingInvitesFromLeaderLocked(charId);
				removed = RemoveMemberLocked(charId, notifyIds, out newLeaderId, out disbanded);
			}
			if (removed)
			{
				SendRemovalNotifications(charId, notifyIds, newLeaderId, disbanded);
			}
		}

		private static bool RemoveMemberLocked(uint charId, List<uint> notifyIds, out uint newLeaderId, out bool disbanded)
		{
			newLeaderId = 0;
			disbanded = false;
			PartyGroup grp;
			if (!_byMember.TryGetValue(charId, out grp) || grp == null)
			{
				return false;
			}
			notifyIds.AddRange(grp.Members);
			grp.Members.Remove(charId);
			_byMember.Remove(charId);

			if (grp.LeaderId == charId)
			{
				ClearPendingInvitesFromLeaderLocked(charId);
			}

			if (grp.Members.Count <= 1)
			{
				disbanded = true;
				for (int i = 0; i < grp.Members.Count; i++)
				{
					uint remainId = grp.Members[i];
					_byMember.Remove(remainId);
					ClearPendingInvitesFromLeaderLocked(remainId);
				}
				grp.Members.Clear();
			}
			else if (grp.LeaderId == charId)
			{
				grp.LeaderId = SelectNextLeaderLocked(grp);
				newLeaderId = grp.LeaderId;
			}
			return true;
		}

		private static SendPacket BuildPartyLeavePacket(uint targetCharId)
		{
			SendPacket leavePkt = new SendPacket(17652);
			leavePkt.Pack8(13);
			leavePkt.Pack8(4);
			leavePkt.Pack32(targetCharId);
			return leavePkt;
		}

		private static void SendRemovalNotifications(uint charId, List<uint> notifyIds, uint newLeaderId, bool disbanded)
		{
			SendPacket leavePkt = BuildPartyLeavePacket(charId);
			for (int i = 0; i < notifyIds.Count; i++)
			{
				Player m = GetOnline(notifyIds[i]);
				if (m != null && !m.isDisconnected()) m.Send(leavePkt);
			}
			if (disbanded)
			{
				for (int j = 0; j < notifyIds.Count; j++)
				{
					uint remainId = notifyIds[j];
					if (remainId == charId) continue;
					SendPacket remPkt = BuildPartyLeavePacket(remainId);
					for (int i = 0; i < notifyIds.Count; i++)
					{
						Player m = GetOnline(notifyIds[i]);
						if (m != null && !m.isDisconnected()) m.Send(remPkt);
					}
				}
			}
			else if (newLeaderId > 0)
			{
				SendPacket leadPkt = new SendPacket(17652);
				leadPkt.Pack8(13);
				leadPkt.Pack8(12);
				leadPkt.Pack32(newLeaderId);
				for (int i = 0; i < notifyIds.Count; i++)
				{
					if (notifyIds[i] == charId) continue;
					Player m = GetOnline(notifyIds[i]);
					if (m != null && !m.isDisconnected()) m.Send(leadPkt);
				}
			}
		}

		private static bool RemoveMemberInternal(uint charId, bool allowInBattle)
		{
			List<uint> notifyIds = new List<uint>();
			uint newLeaderId = 0;
			bool disbanded = false;
			lock (_sync)
			{
				if (!allowInBattle && BattleManager.IsInBattle(charId))
				{
					return false;
				}
				if (!RemoveMemberLocked(charId, notifyIds, out newLeaderId, out disbanded))
				{
					return false;
				}
			}
			SendRemovalNotifications(charId, notifyIds, newLeaderId, disbanded);
			return true;
		}

		public static void OnLeaderWarped(Player leader, ushort dstMap, ushort dstX, ushort dstY)
		{
			if (leader == null || leader.CurMap == null || leader.isDisconnected()) return;
			uint[] members = null;
			lock (_sync)
			{
				PartyGroup grp;
				if (!_byMember.TryGetValue(leader.CharID, out grp) || grp == null) return;
				if (grp.LeaderId != leader.CharID || grp.Members.Count <= 1) return;
				members = grp.Members.ToArray();
			}

			ushort prevMap = (leader.PrevMap != null) ? leader.PrevMap.DstMap : (ushort)0;
			List<Player> warpedMembers = new List<Player>();
			for (int i = 0; i < members.Length; i++)
			{
				uint mId = members[i];
				if (mId == leader.CharID) continue;
				Player m = GetOnline(mId);
				if (m == null || m.CurMap == null || m.isDisconnected()) continue;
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
				for (int j = 0; j < warpedMembers.Count; j++)
				{
					Player target = warpedMembers[j];
					if (target != null && !target.isDisconnected())
					{
						target.Send(joinPkt);
					}
				}
			}
		}
	}
}
