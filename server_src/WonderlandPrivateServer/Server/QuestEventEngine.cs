using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using DataFiles;
using Game;
using Game.Code;
using Game.Maps;
using Network;
using Wonderland_Private_Server.ActionCodes;

namespace Server
{
	public static partial class QuestEventEngine
	{
		public sealed class EvBranch
		{
			public EvSub Head;
			public List<EvSub> Conditions = new List<EvSub>();
			public List<EvSubSub> Actions;

			private static bool IsChoiceCondition(EvSub cond)
			{
				return cond != null && cond.words != null && cond.words.Length >= 2
					&& cond.words[0] > 0 && cond.words[0] < 1000
					&& cond.words[1] >= 30 && cond.words[1] <= 45;
			}

			private EvSub FindChoiceCondition()
			{
				if (Conditions != null)
				{
					for (int i = 0; i < Conditions.Count; i++)
					{
						if (IsChoiceCondition(Conditions[i]))
						{
							return Conditions[i];
						}
					}
				}
				if (IsChoiceCondition(Head))
				{
					return Head;
				}
				return null;
			}

			public bool IsChoiceBranch
			{
				get
				{
					return FindChoiceCondition() != null;
				}
			}

			public ushort ChoiceGroupId
			{
				get
				{
					EvSub choice = FindChoiceCondition();
					if (choice != null) return choice.words[0];
					return (Head != null && Head.words != null && Head.words.Length >= 1) ? Head.words[0] : (ushort)0;
				}
			}

			public byte ChoiceByte
			{
				get
				{
					EvSub choice = FindChoiceCondition();
					if (choice != null) return (byte)choice.words[1];
					return (Head != null && Head.words != null && Head.words.Length >= 2) ? (byte)Head.words[1] : (byte)0;
				}
			}
		}

		public enum QuestWaitState
		{
			None = 0,
			LockAck = 1,
			Dialog = 2,
			Menu = 3,
			WarpResume = 4,
			Battle = 5,
			MiniGame = 6
		}

		public sealed class EventSession
		{
			public ushort MapId;
			public ushort ClickId;
			public EvNpc Npc;
			public EvEvent Event;
			public List<EvBranch> Branches;
			public EvBranch ActiveBranch;
			public int ActionIndex;
			public ushort PendingMenuGroupId;
			public QuestWaitState WaitState;
			public bool EventLockSent;
			public byte MiniGameType;
			public int MiniGameResult = -1;
			public bool IgnoreNextMenuCloseAck;
			public bool ShowedInteraction;
			public bool MutatedState;
			public int ChainDepth;
			public ushort BattleGroupId;
			public uint BattleFlags;
			public List<EvBattleAlly> BattleAllies;
			public bool BattleNoFlee;
			public bool BattleMustLose;
			public bool BattleIsBoss;
			public DateTime UpdatedAt;

			public bool WaitingDialog
			{
				get { return WaitState == QuestWaitState.Dialog || WaitState == QuestWaitState.LockAck; }
				set
				{
					if (value) SetWaitState(QuestWaitState.Dialog);
					else if (WaitState == QuestWaitState.Dialog) ClearWaitState();
				}
			}

			public bool WaitingMenu
			{
				get { return WaitState == QuestWaitState.Menu; }
				set
				{
					if (value) SetWaitState(QuestWaitState.Menu);
					else if (WaitState == QuestWaitState.Menu) ClearWaitState();
				}
			}

			public bool WaitingLockAck
			{
				get { return WaitState == QuestWaitState.LockAck; }
				set
				{
					if (value) SetWaitState(QuestWaitState.LockAck);
					else if (WaitState == QuestWaitState.LockAck) ClearWaitState();
				}
			}

			public bool WaitingWarpResume
			{
				get { return WaitState == QuestWaitState.WarpResume; }
				set
				{
					if (value) SetWaitState(QuestWaitState.WarpResume);
					else if (WaitState == QuestWaitState.WarpResume) ClearWaitState();
				}
			}

			public bool WaitingBattle
			{
				get { return WaitState == QuestWaitState.Battle; }
				set
				{
					if (value) SetWaitState(QuestWaitState.Battle);
					else if (WaitState == QuestWaitState.Battle) ClearWaitState();
				}
			}

			public bool WaitingMiniGame
			{
				get { return WaitState == QuestWaitState.MiniGame; }
				set
				{
					if (value) SetWaitState(QuestWaitState.MiniGame);
					else if (WaitState == QuestWaitState.MiniGame) ClearWaitState();
				}
			}

			public void SetWaitState(QuestWaitState state)
			{
				WaitState = state;
				IgnoreNextMenuCloseAck = false;
				if (state != QuestWaitState.Menu)
				{
					PendingMenuGroupId = 0;
				}
				UpdatedAt = DateTime.Now;
			}

			public void SetWaitState(QuestWaitState state, ushort menuGroupId)
			{
				WaitState = state;
				IgnoreNextMenuCloseAck = false;
				PendingMenuGroupId = (state == QuestWaitState.Menu) ? menuGroupId : (ushort)0;
				UpdatedAt = DateTime.Now;
			}

			public void ClearWaitState()
			{
				WaitState = QuestWaitState.None;
				PendingMenuGroupId = 0;
				IgnoreNextMenuCloseAck = false;
				UpdatedAt = DateTime.Now;
			}

			public void ArmIgnoreNextMenuCloseAckIfInteractive()
			{
				IgnoreNextMenuCloseAck = (WaitState == QuestWaitState.Dialog || WaitState == QuestWaitState.Menu);
			}

			public bool ConsumeIgnoreNextMenuCloseAck()
			{
				if (!IgnoreNextMenuCloseAck)
				{
					return false;
				}
				IgnoreNextMenuCloseAck = false;
				if (WaitState == QuestWaitState.Dialog || WaitState == QuestWaitState.Menu)
				{
					UpdatedAt = DateTime.Now;
					return true;
				}
				return false;
			}
		}

		private class PendingPreEventCutscene
		{
			public ushort MapId;
			public EvEvent Event;
			public EvSubSub Action;
			public uint StyId;
		}

		public sealed class QuestCheckpoint
		{
			public DateTime Timestamp;
			public ushort MapId;
			public ushort X;
			public ushort Y;
			public string Label;
			public Dictionary<ushort, int> FlagSnapshot;
			public List<ushort> CompanionNpcIds;
			public Dictionary<ushort, PetData> RemovedPets = new Dictionary<ushort, PetData>();
			public Dictionary<ushort, int> ItemDeltas = new Dictionary<ushort, int>();
		}

		private const int MaxCheckpointsPerPlayer = 10;
		private static readonly ConcurrentDictionary<uint, List<QuestCheckpoint>> _checkpoints = new ConcurrentDictionary<uint, List<QuestCheckpoint>>();
		private static readonly ConcurrentDictionary<uint, EventSession> _sessions = new ConcurrentDictionary<uint, EventSession>();
		private static readonly ConcurrentDictionary<uint, PendingPreEventCutscene> _pendingPreEventCutscenes = new ConcurrentDictionary<uint, PendingPreEventCutscene>();
		private static readonly ConcurrentDictionary<string, byte> _propStates = new ConcurrentDictionary<string, byte>();
		private static readonly ConcurrentDictionary<uint, Dictionary<int, int>> _dungeonVars = new ConcurrentDictionary<uint, Dictionary<int, int>>();
		private static readonly ConcurrentDictionary<uint, uint> _lastSceneEffects = new ConcurrentDictionary<uint, uint>();
		public static int MaxGatherCooldownMinutes = 5;
		private static readonly ConcurrentDictionary<string, DateTime> _gatherCooldowns = new ConcurrentDictionary<string, DateTime>();
		private static readonly Random _gatherRng = new Random();

		public static bool IsGatherMarkId(ushort markId)
		{
			return markId >= 11008 && markId <= 11043;
		}

		public static bool IsGatherCooldownActive(uint charId, ushort markId)
		{
			if (charId == 0 || markId == 0 || MaxGatherCooldownMinutes <= 0) return false;
			string key = charId + ":" + markId;
			DateTime expiresUtc;
			if (!_gatherCooldowns.TryGetValue(key, out expiresUtc))
			{
				return false;
			}
			if (DateTime.UtcNow < expiresUtc)
			{
				return true;
			}
			DateTime dummy;
			_gatherCooldowns.TryRemove(key, out dummy);
			return false;
		}

		public static void SetGatherCooldown(uint charId, ushort markId, int rawMinutes)
		{
			if (charId == 0 || markId == 0) return;
			string key = charId + ":" + markId;
			if (MaxGatherCooldownMinutes <= 0)
			{
				DateTime dummy;
				_gatherCooldowns.TryRemove(key, out dummy);
				return;
			}
			if (rawMinutes <= 0) return;
			int mins = Math.Min(rawMinutes, MaxGatherCooldownMinutes);
			_gatherCooldowns[key] = DateTime.UtcNow.AddMinutes(mins);
		}

		public static void ClearGatherCooldowns(uint charId)
		{
			if (charId == 0) return;
			string prefix = charId + ":";
			foreach (string key in _gatherCooldowns.Keys)
			{
				if (key != null && key.StartsWith(prefix, StringComparison.Ordinal))
				{
					DateTime dummy;
					_gatherCooldowns.TryRemove(key, out dummy);
				}
			}
		}

		private static byte ResolveGatherSkillMaxLevel(ushort skillId)
		{
			byte maxLv = SkillDatLoader.GetMaxLevel(skillId);
			return (maxLv > 0) ? maxLv : (byte)10;
		}

		public static ushort[] ResolveGatherPool(ushort resType, int tier, out ushort matchingSkillId)
		{
			switch (resType)
			{
				case 1:
					matchingSkillId = 15983;
					if (tier <= 1) return new ushort[] { 40008, 40012, 40014, 40007, 40011 };
					if (tier == 2) return new ushort[] { 40011, 40012, 40013, 40015, 40009, 40010 };
					return new ushort[] { 40016, 40013, 40015, 40027 };
				case 2:
					matchingSkillId = 15984;
					if (tier <= 1) return new ushort[] { 45005, 45001 };
					if (tier == 2) return new ushort[] { 45007, 45003, 45005 };
					return new ushort[] { 45006, 45002, 45008, 45004 };
				case 3:
					matchingSkillId = 15983;
					if (tier <= 1) return new ushort[] { 44001, 44004, 44005 };
					if (tier == 2) return new ushort[] { 42043, 44005, 42064 };
					if (tier == 3) return new ushort[] { 44002, 44006, 42043 };
					return new ushort[] { 44003, 44007, 42038 };
				case 4:
					matchingSkillId = 15985;
					return new ushort[] { 43001, 43002, 43003, 43004, 42043 };
				case 5:
					matchingSkillId = 15985;
					if (tier <= 1) return new ushort[] { 42008, 42038, 42024, 42028 };
					if (tier == 2) return new ushort[] { 42014, 42033, 42024, 42028 };
					if (tier == 3) return new ushort[] { 42020, 42014, 42058, 42056 };
					if (tier == 4) return new ushort[] { 42001, 42020, 42057 };
					return new ushort[] { 42005, 42054, 42055 };
				case 6:
					matchingSkillId = 15983;
					return new ushort[] { 47001, 47007 };
				case 7:
					matchingSkillId = 15983;
					if (tier <= 1) return new ushort[] { 60002, 60001 };
					return new ushort[] { 60002 };
				case 8:
					matchingSkillId = 15985;
					if (tier <= 1) return new ushort[] { 42050, 42051, 42058 };
					if (tier == 2) return new ushort[] { 42049, 42050, 42051 };
					return new ushort[] { 42049, 42047, 42048 };
				default:
					matchingSkillId = 0;
					return new ushort[0];
			}
		}

		public static bool TryGetLastSceneEffect(uint charId, out ushort effectType, out ushort effectId)
		{
			effectType = 0;
			effectId = 0;
			if (charId == 0) return false;
			uint packed;
			if (!_lastSceneEffects.TryGetValue(charId, out packed))
			{
				return false;
			}
			effectType = (ushort)((packed >> 16) & 0xFFFFu);
			effectId = (ushort)(packed & 0xFFFFu);
			return true;
		}

		public static bool GetActiveBattleContext(uint charId, out ushort groupId, out uint flags, out List<EvBattleAlly> allies)
		{
			groupId = 0;
			flags = 0u;
			allies = null;
			if (charId == 0) return false;
			EventSession session;
			if (!_sessions.TryGetValue(charId, out session) || session == null || session.WaitState != QuestWaitState.Battle)
			{
				return false;
			}
			groupId = session.BattleGroupId;
			flags = session.BattleFlags;
			allies = (session.BattleAllies != null) ? new List<EvBattleAlly>(session.BattleAllies) : new List<EvBattleAlly>();
			return true;
		}

		private static readonly ConcurrentDictionary<uint, int> _playerTempVars = new ConcurrentDictionary<uint, int>();

		public static int GetPlayerTempVar(uint charId)
		{
			if (charId == 0) return 0;
			int val;
			return _playerTempVars.TryGetValue(charId, out val) ? val : 0;
		}

		public static void SetPlayerTempVar(uint charId, int val)
		{
			if (charId == 0) return;
			_playerTempVars[charId] = val;
		}

		private static int MakeDungeonVarKey(ushort mapId, int varId)
		{
			return (((int)mapId) << 16) | (varId & 0xFFFF);
		}

		public static bool TryGetDungeonVar(uint charId, ushort mapId, int varId, out int value)
		{
			value = 0;
			if (charId == 0) return false;
			Dictionary<int, int> vars;
			if (!_dungeonVars.TryGetValue(charId, out vars) || vars == null)
			{
				return false;
			}
			lock (vars)
			{
				return vars.TryGetValue(MakeDungeonVarKey(mapId, varId), out value);
			}
		}

		public static int GetDungeonVar(uint charId, ushort mapId, int varId)
		{
			int val;
			return TryGetDungeonVar(charId, mapId, varId, out val) ? val : 0;
		}

		public static void SetDungeonVar(uint charId, ushort mapId, int varId, int value)
		{
			if (charId == 0) return;
			Dictionary<int, int> vars = _dungeonVars.GetOrAdd(charId, delegate(uint k) { return new Dictionary<int, int>(); });
			lock (vars)
			{
				vars[MakeDungeonVarKey(mapId, varId)] = value;
			}
		}

		public static int IncrementDungeonVar(uint charId, ushort mapId, int varId, int delta = 1)
		{
			if (charId == 0) return 0;
			Dictionary<int, int> vars = _dungeonVars.GetOrAdd(charId, delegate(uint k) { return new Dictionary<int, int>(); });
			lock (vars)
			{
				int key = MakeDungeonVarKey(mapId, varId);
				int cur;
				vars.TryGetValue(key, out cur);
				long sum = (long)cur + (long)delta;
				int next;
				if (sum < 0L) next = 0;
				else if (sum > (long)int.MaxValue) next = int.MaxValue;
				else next = (int)sum;
				vars[key] = next;
				return next;
			}
		}

		public static void ClearDungeonVars(uint charId)
		{
			if (charId == 0) return;
			Dictionary<int, int> removed;
			_dungeonVars.TryRemove(charId, out removed);
		}

		private static void Log(string msg)
		{
			try
			{
				File.AppendAllText(global::System.ServerLog.LogPath("_quest_debug.log"),
					string.Format("[{0}] {1}\r\n", DateTime.Now.ToString("HH:mm:ss"), msg));
			}
			catch
			{
			}
		}

		public static void ClearSession(uint charId)
		{
			EventSession removed;
			if (_sessions.TryRemove(charId, out removed) && removed != null)
			{
				removed.ClearWaitState();
			}
		}

		private static void SafeUnlockDialog(Player p)
		{
			if (p == null) return;
			try
			{
				ClearSession(p.CharID);
				p.Send(Tools.FromFormat("bb", 20, 8));
				AC32._lastDialog[p.CharID] = DateTime.Now;
			}
			catch (Exception ex)
			{
				Log("SafeUnlockDialog error: " + ex.Message);
			}
		}

		private static void SafeUnlockDialogPreservingBattle(Player p)
		{
			if (p == null) return;
			try
			{
				EventSession existing;
				if (_sessions.TryGetValue(p.CharID, out existing) && existing != null && existing.WaitState != QuestWaitState.Battle)
				{
					ClearSession(p.CharID);
				}
				p.Send(Tools.FromFormat("bb", 20, 8));
				AC32._lastDialog[p.CharID] = DateTime.Now;
			}
			catch (Exception ex)
			{
				Log("SafeUnlockDialogPreservingBattle error: " + ex.Message);
			}
		}

		public static void ClearPlayerState(uint charId)
		{
			ClearSession(charId);
			ClearDungeonVars(charId);
			ClearGatherCooldowns(charId);
			List<QuestCheckpoint> dummyCheckpoints;
			_checkpoints.TryRemove(charId, out dummyCheckpoints);
			uint dummyFx;
			_lastSceneEffects.TryRemove(charId, out dummyFx);
			int dummyTempVar;
			_playerTempVars.TryRemove(charId, out dummyTempVar);
			PendingPreEventCutscene dummyPreCutscene;
			_pendingPreEventCutscenes.TryRemove(charId, out dummyPreCutscene);
			string prefix = charId + ":";
			foreach (string key in _propStates.Keys)
			{
				if (key != null && key.StartsWith(prefix, StringComparison.Ordinal))
				{
					byte dummy;
					_propStates.TryRemove(key, out dummy);
				}
			}
			try
			{
				ushort dGroup;
				AC20._lastShopGroupId.TryRemove(charId, out dGroup);
				byte dKind;
				AC20._lastShopKind.TryRemove(charId, out dKind);
				DateTime dDt;
				AC32._lastDialog.TryRemove(charId, out dDt);
				AC57.ClearActiveMiniGame(charId);
				AC71.ClearFlipCardSession(charId);
			}
			catch
			{
			}
		}

		// Matches aLogin.exe FUN_00872bcc (0x00872bcc): Npc.Type 6, 9, 10 use server-controlled +0x11f frame state
		public static bool IsStatefulPropType(byte npcType)
		{
			return npcType == 6 || npcType == 9 || npcType == 10;
		}

		private static string PropStateKey(uint charId, ushort mapId, ushort clickId)
		{
			return charId + ":" + mapId + ":" + clickId;
		}

		public static void SetPropState(Player p, ushort mapId, ushort clickId, byte state)
		{
			if (p == null || p.CharID == 0 || clickId == 0) return;
			_propStates[PropStateKey(p.CharID, mapId, clickId)] = state;
		}

		public static void SendPropState(Player p, ushort clickId, byte state)
		{
			if (p == null || clickId == 0) return;
			// RECV AC=22, sub=1 (0x007fbc60): sets npc[clickId]+0x11f = state and plays smash SFX if 0->1
			p.Send(Tools.FromFormat("bbWb", 22, 1, clickId, state));
		}

		public static void SendPropVisibility(Player p, ushort clickId, bool show, ushort seconds)
		{
			if (p == null || clickId == 0) return;
			// RECV AC=22, sub=10 (hide: 0x006d94f9) / sub=11 (show: 0x006d957d)
			p.Send(Tools.FromFormat("bbWW", 22, show ? (byte)11 : (byte)10, clickId, seconds));
		}

		public static byte GetPropState(Player p, ushort mapId, ushort clickId)
		{
			if (p == null || mapId == 0 || clickId == 0) return 0;
			byte cached;
			if (p.CharID != 0 && _propStates.TryGetValue(PropStateKey(p.CharID, mapId, clickId), out cached))
			{
				return cached;
			}
			EvNpc npc = EveEventLoader.GetNpc(mapId, clickId);
			if (npc == null || npc.ev == null) return 0;

			for (int i = 0; i < npc.ev.Count; i++)
			{
				EvEvent ev = EveEventLoader.GetEvent(mapId, npc.ev[i]);
				if (ev == null || ev.subs == null) continue;
				List<EvBranch> branches = ParseBranches(ev);
				bool hasExplicitBreakAction = false;
				bool anyExplicitBreakReady = false;
				bool hasPropIntactCond = false;

				for (int bIdx = 0; bIdx < branches.Count; bIdx++)
				{
					EvBranch b = branches[bIdx];
					if (b == null || b.IsChoiceBranch) continue;

					if (BranchHasPropIntactCondition(b, clickId))
					{
						hasPropIntactCond = true;
					}

					bool setsBroken = false;
					if (b.Actions != null)
					{
						for (int aIdx = 0; aIdx < b.Actions.Count; aIdx++)
						{
							EvSubSub act = b.Actions[aIdx];
							if (act != null && act.dialogPtr == 2 && act.d2 == 5
								&& (act.d1 == clickId || act.d1 == 0) && (((short)act.d4) >> 8) == 1)
							{
								setsBroken = true;
								break;
							}
						}
					}
					if (setsBroken)
					{
						hasExplicitBreakAction = true;
						if (EvaluateBranchConditions(p, b, mapId, false))
						{
							anyExplicitBreakReady = true;
						}
					}
				}

				if (hasExplicitBreakAction)
				{
					if (!anyExplicitBreakReady && p.HasUnlock(mapId, ev.clickID))
					{
						return 1;
					}
				}
				else if (hasPropIntactCond && p.HasUnlock(mapId, ev.clickID))
				{
					return 1;
				}
			}
			return 0;
		}

		public static void SendInitialPropStates(Player p, ushort mapId)
		{
			if (p == null || mapId == 0) return;
			try
			{
				EvMap evMap = EveEventLoader.GetMap(mapId);
				if (evMap == null || evMap.npcs == null) return;
				foreach (EvNpc npc in evMap.npcs.Values)
				{
					if (npc == null || npc.clickId == 0) continue;
					NpcInfo info = NpcDatLoader.Get(npc.npcId);
					if (info == null || !IsStatefulPropType(info.Type)) continue;
					byte state = GetPropState(p, mapId, npc.clickId);
					SendPropState(p, npc.clickId, state);
				}
			}
			catch (Exception ex)
			{
				Log(string.Format("SendInitialPropStates error map={0}: {1}", mapId, ex.Message));
			}
		}

		private static bool SendPreEventCutscene(Player p, PendingPreEventCutscene pending)
		{
			if (p == null || pending == null || pending.Event == null || pending.Action == null) return false;
			SendPacket styPkt = AC20.BuildDialog(pending.Event, pending.Action);
			if (styPkt == null) return false;
			p.Send(styPkt);
			EventSession sess = new EventSession();
			sess.MapId = pending.MapId;
			sess.ClickId = 0;
			sess.Event = pending.Event;
			sess.ActiveBranch = new EvBranch { Actions = new List<EvSubSub>() };
			sess.ActionIndex = 0;
			// Teleport fade-in flush already locked the client via AC 20,7; direct map entry sends styPkt immediately.
			sess.EventLockSent = true;
			sess.ShowedInteraction = true;
			sess.SetWaitState(QuestWaitState.Dialog);
			_sessions[p.CharID] = sess;
			AC32._lastDialog[p.CharID] = DateTime.Now;
			Log(string.Format("PreEventStoryCutscene char={0} map={1} mode={2} sty={3}", p.CharID, pending.MapId, pending.Action.d1, pending.StyId));
			return true;
		}

		public static bool HasPendingPostWarpWork(uint charId)
		{
			if (charId == 0) return false;
			if (_pendingPreEventCutscenes.ContainsKey(charId)) return true;
			EventSession session;
			return _sessions.TryGetValue(charId, out session) && session != null && session.WaitState == QuestWaitState.WarpResume;
		}

		public static bool TryFlushPendingPreEventCutscene(Player p)
		{
			if (p == null) return false;
			PendingPreEventCutscene pending;
			if (!_pendingPreEventCutscenes.TryRemove(p.CharID, out pending) || pending == null)
			{
				return false;
			}
			return SendPreEventCutscene(p, pending);
		}

		public static bool TryResumeAfterWarp(Player p)
		{
			if (p == null) return false;
			EventSession session;
			if (!_sessions.TryGetValue(p.CharID, out session) || session == null || session.WaitState != QuestWaitState.WarpResume)
			{
				return false;
			}
			session.ClearWaitState();
			// GameMap.SendMapInfo sends AC 20,8 during Warp_In, clearing client +0x710b before AC 12,1 arrives.
			// Reset EventLockSent so post-warp interactive actions cleanly re-lock via AC 20,7 -> AC 20,6 -> AC 20,1.
			session.EventLockSent = false;
			if (p.CurMap != null && p.CurMap.MapID > 0 && p.CurMap.MapID <= ushort.MaxValue)
			{
				session.MapId = (ushort)p.CurMap.MapID;
			}
			Log(string.Format("ResumeAfterWarp char={0} map={1} click={2} actionIdx={3}",
				p.CharID, session.MapId, session.ClickId, session.ActionIndex));
			AdvanceSession(p, session);
			return true;
		}

		private static bool BranchHasCheckpointMutation(EvBranch b)
		{
			if (b == null || b.Actions == null) return false;
			for (int i = 0; i < b.Actions.Count; i++)
			{
				EvSubSub a = b.Actions[i];
				if (a != null && (a.dialogPtr == 5 || a.dialogPtr == 3))
				{
					return true;
				}
			}
			return false;
		}

		public static void RecordCheckpointIfNeeded(Player p, ushort mapId, string label)
		{
			if (p == null || p.CharID == 0) return;
			List<QuestCheckpoint> list = _checkpoints.GetOrAdd(p.CharID, delegate(uint k) { return new List<QuestCheckpoint>(); });
			lock (list)
			{
				DateTime now = DateTime.UtcNow;
				if (list.Count > 0)
				{
					QuestCheckpoint last = list[list.Count - 1];
					if (last != null && (now - last.Timestamp).TotalSeconds < 2.0)
					{
						return;
					}
				}
				Dictionary<ushort, int> flagSnap = new Dictionary<ushort, int>();
				List<KeyValuePair<ushort, int>> curFlags = p.GetQuestFlagsSnapshot();
				if (curFlags != null)
				{
					for (int i = 0; i < curFlags.Count; i++)
					{
						if (curFlags[i].Value != 0)
						{
							flagSnap[curFlags[i].Key] = curFlags[i].Value;
						}
					}
				}
				List<ushort> companions = new List<ushort>();
				List<PetData> pets = p.GetPetsSnapshot();
				if (pets != null)
				{
					for (int i = 0; i < pets.Count; i++)
					{
						if (pets[i] != null && pets[i].NpcID > 0 && !companions.Contains(pets[i].NpcID))
						{
							companions.Add(pets[i].NpcID);
						}
					}
				}
				ushort snapMap = mapId;
				if (snapMap == 0 && p.CurMap != null && p.CurMap.MapID > 0 && p.CurMap.MapID <= ushort.MaxValue)
				{
					snapMap = (ushort)p.CurMap.MapID;
				}
				QuestCheckpoint cp = new QuestCheckpoint();
				cp.Timestamp = now;
				cp.MapId = snapMap;
				cp.X = p.CurX;
				cp.Y = p.CurY;
				cp.Label = string.IsNullOrEmpty(label) ? ("map=" + snapMap) : label;
				cp.FlagSnapshot = flagSnap;
				cp.CompanionNpcIds = companions;
				list.Add(cp);
				while (list.Count > MaxCheckpointsPerPlayer)
				{
					list.RemoveAt(0);
				}
			}
		}

		internal static void RecordRemovedPetInCheckpoint(uint charId, PetData pet)
		{
			if (charId == 0 || pet == null || pet.NpcID == 0) return;
			List<QuestCheckpoint> list;
			if (!_checkpoints.TryGetValue(charId, out list) || list == null) return;
			lock (list)
			{
				if (list.Count == 0) return;
				QuestCheckpoint latest = list[list.Count - 1];
				if (latest.RemovedPets == null) latest.RemovedPets = new Dictionary<ushort, PetData>();
				if (!latest.RemovedPets.ContainsKey(pet.NpcID))
				{
					latest.RemovedPets[pet.NpcID] = pet;
				}
			}
		}

		internal static void RecordQuestItemDelta(uint charId, ushort itemId, int delta)
		{
			if (charId == 0 || itemId == 0 || delta == 0) return;
			List<QuestCheckpoint> list;
			if (!_checkpoints.TryGetValue(charId, out list) || list == null) return;
			lock (list)
			{
				if (list.Count == 0) return;
				QuestCheckpoint latest = list[list.Count - 1];
				if (latest.ItemDeltas == null) latest.ItemDeltas = new Dictionary<ushort, int>();
				int cur;
				latest.ItemDeltas.TryGetValue(itemId, out cur);
				latest.ItemDeltas[itemId] = cur + delta;
			}
		}

		public static bool RollbackLastQuestCheckpoint(Player p, int stepsBack, out string message)
		{
			message = "";
			if (p == null || p.CharID == 0)
			{
				message = "[任務回溯] 角色尚未就緒。";
				return false;
			}
			if (stepsBack < 1) stepsBack = 1;

			QuestCheckpoint cp = null;
			Dictionary<ushort, PetData> backedUpPets = new Dictionary<ushort, PetData>();
			Dictionary<ushort, int> netItemDeltas = new Dictionary<ushort, int>();
			List<QuestCheckpoint> list;
			if (!_checkpoints.TryGetValue(p.CharID, out list) || list == null)
			{
				message = "[任務回溯] 目前沒有可用的任務快照紀錄。";
				return false;
			}
			lock (list)
			{
				if (list.Count == 0)
				{
					message = "[任務回溯] 目前沒有可用的任務快照紀錄。";
					return false;
				}
				int idx = list.Count - stepsBack;
				if (idx < 0) idx = 0;
				cp = list[idx];
				// Merge RemovedPets (earliest backup per NpcID wins) and ItemDeltas across all rolled-back checkpoints
				for (int i = idx; i < list.Count; i++)
				{
					QuestCheckpoint stepCp = list[i];
					if (stepCp == null) continue;
					if (stepCp.RemovedPets != null)
					{
						foreach (KeyValuePair<ushort, PetData> kv in stepCp.RemovedPets)
						{
							if (kv.Value != null && !backedUpPets.ContainsKey(kv.Key))
							{
								backedUpPets[kv.Key] = kv.Value;
							}
						}
					}
					if (stepCp.ItemDeltas != null)
					{
						foreach (KeyValuePair<ushort, int> kv in stepCp.ItemDeltas)
						{
							if (kv.Key == 0 || kv.Value == 0) continue;
							int cur;
							netItemDeltas.TryGetValue(kv.Key, out cur);
							netItemDeltas[kv.Key] = cur + kv.Value;
						}
					}
				}
				list.RemoveRange(idx, list.Count - idx);
			}

			SafeUnlockDialog(p);

			Dictionary<ushort, int> targetFlags = (cp.FlagSnapshot != null) ? cp.FlagSnapshot : new Dictionary<ushort, int>();
			Dictionary<ushort, int> currentFlags = new Dictionary<ushort, int>();
			List<KeyValuePair<ushort, int>> curList = p.GetQuestFlagsSnapshot();
			if (curList != null)
			{
				for (int i = 0; i < curList.Count; i++)
				{
					currentFlags[curList[i].Key] = curList[i].Value;
				}
			}
			HashSet<ushort> allFlagIds = new HashSet<ushort>(currentFlags.Keys);
			foreach (ushort k in targetFlags.Keys)
			{
				allFlagIds.Add(k);
			}
			int flagsRestored = 0;
			foreach (ushort flagId in allFlagIds)
			{
				int curVal;
				currentFlags.TryGetValue(flagId, out curVal);
				int targetVal;
				targetFlags.TryGetValue(flagId, out targetVal);
				if (curVal != targetVal)
				{
					p.SetQuestFlag(flagId, targetVal);
					if (cGlobal.gCharacterDataBase != null && p.CharID > 0)
					{
						try { cGlobal.gCharacterDataBase.SaveQuestFlag(p.CharID, flagId, targetVal); }
						catch (Exception dbEx) { Log("Rollback SaveQuestFlag error: " + dbEx.Message); }
					}
					flagsRestored++;
				}
			}

			int petsRestored = 0;
			if (cp.CompanionNpcIds != null)
			{
				for (int i = 0; i < cp.CompanionNpcIds.Count; i++)
				{
					ushort npcId = cp.CompanionNpcIds[i];
					if (npcId == 0 || p.HasPet(npcId)) continue;
					if (p.FreePetSlots <= 0) break;
					PetData pet;
					if (!backedUpPets.TryGetValue(npcId, out pet) || pet == null)
					{
						pet = PetHelper.CreateByNpcId(npcId);
					}
					if (pet != null && p.AddPet(pet, true))
					{
						if (p.ActivePetSlot == 0)
						{
							p.SetActivePet(pet.Slot, true);
						}
						petsRestored++;
					}
				}
			}

			int itemsAdjusted = 0;
			if (p.Inv != null && netItemDeltas.Count > 0)
			{
				bool invDirty = false;
				foreach (KeyValuePair<ushort, int> kv in netItemDeltas)
				{
					if (kv.Key == 0 || kv.Value == 0) continue;
					if (kv.Value < 0)
					{
						// Quest took items -> restore them
						byte qty = (byte)Math.Min(255, -kv.Value);
						int added = p.Inv.AddItem(kv.Key, qty);
						if (added > 0)
						{
							invDirty = true;
							itemsAdjusted++;
						}
					}
					else
					{
						// Quest granted items -> reclaim them
						RemoveInventoryItem(p, kv.Key, kv.Value);
						invDirty = true;
						itemsAdjusted++;
					}
				}
				if (invDirty) MarkPlayerDirty(p);
			}

			bool warpedBack = false;
			if (cp.MapId > 0 && p.CurMap is GameMap && cGlobal.gWorld != null && p.CurMap.MapID != (uint)cp.MapId)
			{
				WarpData wd = new WarpData();
				wd.DstMap = cp.MapId;
				wd.DstX_Axis = cp.X;
				wd.DstY_Axis = cp.Y;
				warpedBack = ((GameMap)p.CurMap).Teleport(TeleportType.CmD, p, 0, wd);
				if (warpedBack)
				{
					AC23._lastTeleport[p.CharID] = DateTime.Now;
				}
			}

			Log(string.Format("RollbackCheckpoint char={0} steps={1} label={2} map={3}({4},{5}) flags={6} pets={7} items={8} warped={9}",
				p.CharID, stepsBack, cp.Label, cp.MapId, cp.X, cp.Y, flagsRestored, petsRestored, itemsAdjusted, warpedBack));
			message = string.Format("[任務回溯] 已還原至快照「{0}」（還原旗標 {1} 筆、補回夥伴 {2} 隻、還原道具 {3} 項，目標地圖 {4}）。",
				cp.Label, flagsRestored, petsRestored, itemsAdjusted, cp.MapId);
			return true;
		}

		public static string FormatCheckpoints(Player p)
		{
			if (p == null || p.CharID == 0) return "[任務紀錄] 角色尚未就緒。";
			List<QuestCheckpoint> list;
			if (!_checkpoints.TryGetValue(p.CharID, out list) || list == null)
			{
				return "[任務紀錄] 目前沒有任何任務快照。";
			}
			lock (list)
			{
				if (list.Count == 0)
				{
					return "[任務紀錄] 目前沒有任何任務快照。";
				}
				global::System.Text.StringBuilder sb = new global::System.Text.StringBuilder();
				sb.Append(string.Format("[任務紀錄] 共 {0} 筆快照（由新到舊）：", list.Count));
				for (int i = list.Count - 1, step = 1; i >= 0; i--, step++)
				{
					QuestCheckpoint cp = list[i];
					sb.Append(string.Format(" #{0}[{1}] map={2} ({3},{4}) {5}",
						step,
						cp.Timestamp.ToLocalTime().ToString("HH:mm:ss"),
						cp.MapId, cp.X, cp.Y, cp.Label));
				}
				return sb.ToString();
			}
		}

		public static void ApplyPreEvents(Player p, ushort mapId)
		{
			if (p == null || mapId == 0) return;
			try
			{
				List<EvEvent> preEvents = EveEventLoader.GetPreEvents(mapId);
				if (preEvents == null || preEvents.Count == 0) return;

				for (int i = 0; i < preEvents.Count; i++)
				{
					try
					{
						EvEvent ev = preEvents[i];
						if (ev == null || ev.subs == null) continue;
						List<EvBranch> branches = ParseBranches(ev);
						for (int bIdx = 0; bIdx < branches.Count; bIdx++)
						{
							EvBranch b = branches[bIdx];
							if (b == null || b.IsChoiceBranch || b.Actions == null) continue;
							if (!EvaluateBranchConditions(p, b, mapId, true)) continue;

							for (int aIdx = 0; aIdx < b.Actions.Count; aIdx++)
							{
								EvSubSub ss = b.Actions[aIdx];
								if (ss == null) continue;
								if (ss.dialogPtr == 2 && (ss.d2 == 2 || ss.d2 == 3) && ss.d1 > 0)
								{
									bool show = (ss.d2 == 3);
									ushort sec = (((short)ss.d4 >> 8) < 0 || ss.d3 == 0) ? (ushort)0xFFFF : ss.d3;
									SendPropVisibility(p, ss.d1, show, sec);
								}
								else if (ss.dialogPtr == 2 && ss.d2 == 5 && ss.d1 > 0)
								{
									byte propState = (byte)((ss.d4 >> 8) & 0xFF);
									SetPropState(p, mapId, ss.d1, propState);
									SendPropState(p, ss.d1, propState);
								}
								else if (ss.dialogPtr == 2 && (ss.d2 == 4 || ss.d2 == 7 || ss.d2 == 8) && ss.d1 > 0)
								{
									ApplyNpcVisualAction(p, mapId, ss, "PreEventNpcVisual");
								}
								else if (ss.dialogPtr == 5)
								{
									int prevVal;
									int newVal;
									ApplyQuestFlagAction(p, ss, "PreEventFlag", out prevVal, out newVal);
								}
								else if (ss.dialogPtr == 3)
								{
									ApplyCompanionAction(p, mapId, ss, "PreEventCompanion");
								}
								else if (ss.dialogPtr == 17)
								{
									ApplyDungeonVarAction(p, mapId, ss, 0);
								}
								else if (ss.dialogPtr == 12)
								{
									ApplyDisguiseAction(p, mapId, 0, ss, "PreEventDisguise");
								}
								else if (ss.dialogPtr == 1 && ss.d1 == 1 && (ss.d2 == 1 || ss.d2 == 7))
								{
									ApplyItemGrantOrTakeAction(p, mapId, ss, "PreEventItem");
								}
								else if (ss.dialogPtr == 1 && ss.d1 == 3)
								{
									GameMap gm = p.CurMap as GameMap;
									if (gm != null && cGlobal.gWorld != null)
									{
										WarpData eveWarp = EveWarpLoader.GetWarp(mapId, ss.d2);
										bool hasDirectPortal = (ss.d2 <= 255 && gm.HasPortal((byte)ss.d2));
										if (eveWarp != null || hasDirectPortal)
										{
											byte pid = (ss.d2 <= 255) ? (byte)ss.d2 : (byte)0;
											bool warped = (eveWarp != null)
												? gm.Teleport(TeleportType.CmD, p, pid, eveWarp)
												: gm.Teleport(TeleportType.Regular, p, pid, null);
											if (warped)
											{
												AC23._lastTeleport[p.CharID] = DateTime.Now;
											}
											Log(string.Format("PreEventWarp char={0} map={1} portal={2} dst={3} ok={4}",
												p.CharID, mapId, ss.d2, eveWarp != null ? eveWarp.DstMap : (ushort)0, warped));
											if (warped) return;
										}
									}
								}
								else if (ss.dialogPtr == 8)
								{
									uint styId = ((uint)(ss.d4 >> 8)) | (ss.dw1 << 8);
									if (ss.d1 >= 1 && ss.d1 <= 4 && styId > 0)
									{
										PendingPreEventCutscene pending = new PendingPreEventCutscene
										{
											MapId = mapId,
											Event = ev,
											Action = ss,
											StyId = styId
										};
										bool isWarping = (p.Flags != null && p.Flags.HasFlag(PlayerFlag.Warping));
										if (isWarping)
										{
											_pendingPreEventCutscenes[p.CharID] = pending;
											Log(string.Format("PreEventCutsceneQueued char={0} map={1} mode={2} sty={3}", p.CharID, mapId, ss.d1, styId));
										}
										else
										{
											SendPreEventCutscene(p, pending);
										}
									}
								}
							}
						}
					}
					catch (Exception evEx)
					{
						Log(string.Format("ApplyPreEvents item error map={0} idx={1}: {2}", mapId, i, evEx.Message));
					}
				}
			}
			catch (Exception ex)
			{
				Log(string.Format("ApplyPreEvents error map={0}: {1}", mapId, ex.Message));
			}
		}

		public static bool StartDoorInteraction(Player p, ushort mapId, ushort doorId)
		{
			if (p == null) return false;
			try
			{
				if (BattleManager.IsInBattle(p.CharID))
				{
					Log(string.Format("StartDoor blocked (in battle) char={0} map={1} door={2}", p.CharID, mapId, doorId));
					SafeUnlockDialogPreservingBattle(p);
					return false;
				}
				if (HasActiveSession(p.CharID))
				{
					Log(string.Format("StartDoor blocked (active session) char={0} map={1} door={2}", p.CharID, mapId, doorId));
					return false;
				}
				if (mapId == 0 || doorId == 0)
				{
					SafeUnlockDialog(p);
					return false;
				}
				EvNpc door = EveEventLoader.GetDoor(mapId, doorId);
				if (door == null || door.ev == null || door.ev.Count == 0)
				{
					Log(string.Format("StartDoor map={0} door={1} -> door/ev missing -> 20,8", mapId, doorId));
					SafeUnlockDialog(p);
					return false;
				}
				return StartNpcInteraction(p, mapId, doorId, door);
			}
			catch (Exception ex)
			{
				Log(string.Format("StartDoor error char={0} map={1} door={2}: {3}", p.CharID, mapId, doorId, ex.Message));
				SafeUnlockDialog(p);
				return false;
			}
		}

		public static bool StartNpcInteraction(Player p, ushort mapId, ushort clickId, EvNpc npc)
		{
			if (p == null) return false;
			try
			{
				if (BattleManager.IsInBattle(p.CharID))
				{
					Log(string.Format("Start blocked (in battle) char={0} map={1} click={2}", p.CharID, mapId, clickId));
					SafeUnlockDialogPreservingBattle(p);
					return false;
				}
				EventSession prevSession;
				if (_sessions.TryGetValue(p.CharID, out prevSession) && prevSession != null && prevSession.WaitState == QuestWaitState.MiniGame)
				{
					byte prevMiniType;
					if (AC57.HasActiveMiniGame(p.CharID, out prevMiniType))
					{
						AC57.ClearActiveMiniGame(p.CharID);
					}
				}
				if (npc == null || npc.ev == null || npc.ev.Count == 0)
				{
					Log(string.Format("Start map={0} click={1} -> npc/ev missing -> 20,8", mapId, clickId));
					SafeUnlockDialog(p);
					return false;
				}

				EvEvent chosenEvent = null;
				List<EvBranch> chosenBranches = null;
				EvBranch chosenBranch = null;

				for (int i = 0; i < npc.ev.Count; i++)
				{
					EvEvent ev = EveEventLoader.GetEvent(mapId, npc.ev[i]);
					if (ev == null || ev.subs == null || ev.subs.Count == 0)
					{
						continue;
					}
					List<EvBranch> branches = ParseBranches(ev);
					EvBranch match = FindMatchingClickBranch(p, branches, 0, 0, -1, mapId);
					if (match != null)
					{
						chosenEvent = ev;
						chosenBranches = branches;
						chosenBranch = match;
						break;
					}
				}

				if (chosenBranch == null || chosenBranch.Actions == null || chosenBranch.Actions.Count == 0)
				{
					Log(string.Format("Start map={0} click={1} npc={2} -> no matching branch (evCount={3})", mapId, clickId, npc.npcId, npc.ev.Count));
					SafeUnlockDialog(p);
					return true;
				}

				EventSession session = new EventSession();
				session.MapId = mapId;
				session.ClickId = clickId;
				session.Npc = npc;
				session.Event = chosenEvent;
				session.Branches = chosenBranches;
				session.ActiveBranch = chosenBranch;
				session.ActionIndex = 0;
				session.ClearWaitState();
				_sessions[p.CharID] = session;

				Log(string.Format("Start map={0} click={1} ev={2} branchSub=#{3} actions={4}",
					mapId, clickId,
					chosenEvent != null ? chosenEvent.clickID : (ushort)0,
					chosenBranch.Head != null ? chosenBranch.Head.subIndex : 0,
					chosenBranch.Actions.Count));

				if (BranchHasCheckpointMutation(chosenBranch))
				{
					RecordCheckpointIfNeeded(p, mapId, string.Format("map={0} ev={1}", mapId, chosenEvent != null ? chosenEvent.clickID : (ushort)0));
				}

				AdvanceSession(p, session);
				return true;
			}
			catch (Exception ex)
			{
				Log(string.Format("StartNpcInteraction error char={0} map={1} click={2}: {3}", p.CharID, mapId, clickId, ex.Message));
				SafeUnlockDialog(p);
				return false;
			}
		}

		public static bool OnDialogNext(Player p)
		{
			if (p == null) return false;
			try
			{
				EventSession session;
				if (!_sessions.TryGetValue(p.CharID, out session) || session == null)
				{
					SafeUnlockDialog(p);
					return false;
				}
				if (session.WaitState == QuestWaitState.Battle
					|| session.WaitState == QuestWaitState.MiniGame
					|| session.WaitState == QuestWaitState.WarpResume)
				{
					return false;
				}
				if (session.WaitState == QuestWaitState.LockAck)
				{
					session.ClearWaitState();
					AdvanceSession(p, session);
					return true;
				}
				if (session.ConsumeIgnoreNextMenuCloseAck())
				{
					Log(string.Format("OnDialogNext ignored menu-close ACK char={0} map={1} click={2} waitState={3} pendingGroup={4}",
						p.CharID, session.MapId, session.ClickId, session.WaitState, session.PendingMenuGroupId));
					return true;
				}
				if (session.WaitState != QuestWaitState.Dialog)
				{
					Log(string.Format("OnDialogNext invalid state char={0} waitState={1} -> 20,8", p.CharID, session.WaitState));
					SafeUnlockDialog(p);
					return false;
				}
				session.ClearWaitState();
				AdvanceSession(p, session);
				return true;
			}
			catch (Exception ex)
			{
				Log(string.Format("OnDialogNext error char={0}: {1}", p.CharID, ex.Message));
				SafeUnlockDialog(p);
				return false;
			}
		}

		public static QuestWaitState GetSessionWaitState(uint charId)
		{
			EventSession session;
			return (_sessions.TryGetValue(charId, out session) && session != null) ? session.WaitState : QuestWaitState.None;
		}

		public static bool HasActiveSession(uint charId)
		{
			EventSession session;
			return _sessions.TryGetValue(charId, out session) && session != null
				&& session.WaitState != QuestWaitState.None;
		}

		public static bool GetSessionState(uint charId, out bool waitingDialog, out bool waitingMenu, out int actionIndex)
		{
			EventSession session;
			if (_sessions.TryGetValue(charId, out session) && session != null)
			{
				waitingDialog = session.WaitingDialog;
				waitingMenu = session.WaitingMenu;
				actionIndex = session.ActionIndex;
				return true;
			}
			waitingDialog = false;
			waitingMenu = false;
			actionIndex = 0;
			return false;
		}

		private static bool TryResolveChoiceBranch(
			Player p,
			EventSession session,
			ushort groupId,
			byte choiceByte,
			out EvEvent matchedEvent,
			out List<EvBranch> matchedBranches,
			out EvBranch matchedBranch)
		{
			matchedEvent = session.Event;
			matchedBranches = session.Branches;
			matchedBranch = null;

			ushort currentEvId = (session.Event != null) ? session.Event.clickID : (ushort)0;

			// Pass 1: exact menuGroupId match (active event first, then sibling events on the same NPC/door).
			if (groupId != 0)
			{
				EvBranch exact = FindMatchingChoiceBranch(p, session.Branches, groupId, choiceByte, true);
				if (exact != null)
				{
					matchedBranch = exact;
					return true;
				}
				if (session.Npc != null && session.Npc.ev != null)
				{
					for (int i = 0; i < session.Npc.ev.Count; i++)
					{
						ushort evId = session.Npc.ev[i];
						if (evId == currentEvId) continue;
						EvEvent sibling = EveEventLoader.GetEvent(session.MapId, evId);
						if (sibling == null || sibling.subs == null || sibling.subs.Count == 0) continue;
						List<EvBranch> sibBranches = ParseBranches(sibling);
						exact = FindMatchingChoiceBranch(p, sibBranches, groupId, choiceByte, true);
						if (exact != null)
						{
							matchedEvent = sibling;
							matchedBranches = sibBranches;
							matchedBranch = exact;
							return true;
						}
					}
				}
			}

			// Pass 2: fallback any ChoiceGroupId matching choiceByte (active event first, then sibling events).
			EvBranch fallback = FindMatchingChoiceBranch(p, session.Branches, groupId, choiceByte, false);
			if (fallback != null)
			{
				matchedBranch = fallback;
				return true;
			}
			if (session.Npc != null && session.Npc.ev != null)
			{
				for (int i = 0; i < session.Npc.ev.Count; i++)
				{
					ushort evId = session.Npc.ev[i];
					if (evId == currentEvId) continue;
					EvEvent sibling = EveEventLoader.GetEvent(session.MapId, evId);
					if (sibling == null || sibling.subs == null || sibling.subs.Count == 0) continue;
					List<EvBranch> sibBranches = ParseBranches(sibling);
					fallback = FindMatchingChoiceBranch(p, sibBranches, groupId, choiceByte, false);
					if (fallback != null)
					{
						matchedEvent = sibling;
						matchedBranches = sibBranches;
						matchedBranch = fallback;
						return true;
					}
				}
			}
			return false;
		}

		private static bool TryResolveSiblingBattleResultBranch(
			Player p,
			EventSession session,
			bool won,
			out EvEvent matchedEvent,
			out List<EvBranch> matchedBranches,
			out EvBranch matchedBranch)
		{
			matchedEvent = session.Event;
			matchedBranches = session.Branches;
			matchedBranch = null;
			if (session.Npc == null || session.Npc.ev == null) return false;
			ushort currentEvId = (session.Event != null) ? session.Event.clickID : (ushort)0;
			for (int i = 0; i < session.Npc.ev.Count; i++)
			{
				ushort evId = session.Npc.ev[i];
				if (evId == currentEvId) continue;
				EvEvent sibling = EveEventLoader.GetEvent(session.MapId, evId);
				if (sibling == null || sibling.subs == null || sibling.subs.Count == 0) continue;
				List<EvBranch> sibBranches = ParseBranches(sibling);
				EvBranch found = FindMatchingBattleResultBranch(p, sibBranches, won);
				if (found == null && session.BattleMustLose && won)
				{
					found = FindMatchingBattleResultBranch(p, sibBranches, false);
				}
				if (found != null)
				{
					matchedEvent = sibling;
					matchedBranches = sibBranches;
					matchedBranch = found;
					return true;
				}
			}
			return false;
		}

		private static bool TryResolveSiblingMiniGameResultBranch(
			Player p,
			EventSession session,
			int result,
			out EvEvent matchedEvent,
			out List<EvBranch> matchedBranches,
			out EvBranch matchedBranch)
		{
			matchedEvent = session.Event;
			matchedBranches = session.Branches;
			matchedBranch = null;
			if (session.Npc == null || session.Npc.ev == null) return false;
			ushort currentEvId = (session.Event != null) ? session.Event.clickID : (ushort)0;
			for (int i = 0; i < session.Npc.ev.Count; i++)
			{
				ushort evId = session.Npc.ev[i];
				if (evId == currentEvId) continue;
				EvEvent sibling = EveEventLoader.GetEvent(session.MapId, evId);
				if (sibling == null || sibling.subs == null || sibling.subs.Count == 0) continue;
				List<EvBranch> sibBranches = ParseBranches(sibling);
				EvBranch found = FindMatchingMiniGameResultBranch(p, sibBranches, session.MapId, session.MiniGameType, result);
				if (found != null)
				{
					matchedEvent = sibling;
					matchedBranches = sibBranches;
					matchedBranch = found;
					return true;
				}
			}
			return false;
		}

		public static bool OnMenuChoice(Player p, byte choiceByte)
		{
			if (p == null) return false;
			try
			{
				EventSession session;
				if (!_sessions.TryGetValue(p.CharID, out session) || session == null)
				{
					SafeUnlockDialog(p);
					return false;
				}
				if (session.WaitState == QuestWaitState.Battle
					|| session.WaitState == QuestWaitState.MiniGame
					|| session.WaitState == QuestWaitState.WarpResume)
				{
					return false;
				}
				if (session.WaitState == QuestWaitState.Dialog && choiceByte == 40)
				{
					return OnDialogNext(p);
				}
				if (session.WaitState != QuestWaitState.Menu)
				{
					Log(string.Format("OnMenuChoice invalid state char={0} choice={1} waitState={2} -> 20,8",
						p.CharID, choiceByte, session.WaitState));
					SafeUnlockDialog(p);
					return false;
				}

				ushort groupId = session.PendingMenuGroupId;
				if (groupId == 0)
				{
					AC20._lastShopGroupId.TryGetValue(p.CharID, out groupId);
				}

				EvEvent matchedEvent;
				List<EvBranch> matchedBranches;
				EvBranch nextBranch;
				if (TryResolveChoiceBranch(p, session, groupId, choiceByte, out matchedEvent, out matchedBranches, out nextBranch)
					&& matchedEvent != null && matchedEvent != session.Event)
				{
					session.Event = matchedEvent;
					session.Branches = matchedBranches;
				}
				if (nextBranch == null || nextBranch.Actions == null || nextBranch.Actions.Count == 0)
				{
					// Quiz / partial-choice menus (e.g. map 12000 ev 16 group 11) only declare a SUB for the
					// correct option; unlisted options (30..39, excluding 40=Close/Cancel) fall through to the
					// first matching flag-gated branch after this menu group (unless an explicit 0-action SUB exists).
					if (choiceByte >= 30 && choiceByte <= 39 && !HasExplicitEmptyChoiceSub(session.Event, groupId, choiceByte) && session.Branches != null)
					{
						int lastChoiceIdx = -1;
						for (int bi = 0; bi < session.Branches.Count; bi++)
						{
							EvBranch cb = session.Branches[bi];
							if (cb != null && cb.IsChoiceBranch && cb.ChoiceGroupId == groupId)
							{
								lastChoiceIdx = bi;
							}
						}
						if (lastChoiceIdx >= 0)
						{
							EvBranch fallthrough = FindMatchingClickBranch(p, session.Branches, lastChoiceIdx + 1);
							if (fallthrough != null && fallthrough.Actions != null && fallthrough.Actions.Count > 0 &&
								fallthrough.Head != null && fallthrough.Head.words != null && fallthrough.Head.words.Length >= 1 &&
								fallthrough.Head.words[0] >= 1000)
							{
								nextBranch = fallthrough;
							}
						}
					}
				}
				if (nextBranch == null || nextBranch.Actions == null || nextBranch.Actions.Count == 0)
				{
					Log(string.Format("Choice map={0} click={1} group={2} choice={3} -> no branch match -> 20,8",
						session.MapId, session.ClickId, groupId, choiceByte));
					SafeUnlockDialog(p);
					return true;
				}

				session.ActiveBranch = nextBranch;
				session.ActionIndex = 0;
				session.ClearWaitState();
				session.ShowedInteraction = false;
				session.MutatedState = false;
				session.ChainDepth = 0;

				Log(string.Format("Choice map={0} click={1} group={2} choice={3} -> branchSub=#{4} actions={5}",
					session.MapId, session.ClickId, groupId, choiceByte,
					nextBranch.Head != null ? nextBranch.Head.subIndex : 0,
					nextBranch.Actions.Count));

				AdvanceSession(p, session);
				session.ArmIgnoreNextMenuCloseAckIfInteractive();
				return true;
			}
			catch (Exception ex)
			{
				Log(string.Format("OnMenuChoice error char={0} choice={1}: {2}", p.CharID, choiceByte, ex.Message));
				SafeUnlockDialog(p);
				return false;
			}
		}

		public static void OnBattleResult(Player p, bool won)
		{
			if (p == null) return;
			try
			{
				EventSession session;
				if (!_sessions.TryGetValue(p.CharID, out session) || session == null)
				{
					return;
				}
				if (session.WaitState != QuestWaitState.Battle)
				{
					return;
				}
				session.ClearWaitState();
				session.EventLockSent = false;

				int curIdx = (session.Branches != null && session.ActiveBranch != null)
					? session.Branches.IndexOf(session.ActiveBranch)
					: -1;
				int searchStart = (curIdx >= 0) ? (curIdx + 1) : 0;
				EvBranch resultBranch = FindMatchingBattleResultBranch(p, session.Branches, won, searchStart);
				if (resultBranch == null && !won && searchStart > 0)
				{
					// Fallback for shared defeat branch declared before the current battle stage.
					resultBranch = FindMatchingBattleResultBranch(p, session.Branches, false, 0);
				}
				if (resultBranch == null && session.BattleMustLose && won)
				{
					// MustLose scripted battle: if solo player wins and no win branch exists, route cleanly to defeat branch
					resultBranch = FindMatchingBattleResultBranch(p, session.Branches, false, searchStart);
					if (resultBranch == null && searchStart > 0)
					{
						resultBranch = FindMatchingBattleResultBranch(p, session.Branches, false, 0);
					}
				}
				if (resultBranch == null)
				{
					EvEvent sibEvent;
					List<EvBranch> sibBranches;
					EvBranch sibBranch;
					if (TryResolveSiblingBattleResultBranch(p, session, won, out sibEvent, out sibBranches, out sibBranch))
					{
						session.Event = sibEvent;
						session.Branches = sibBranches;
						resultBranch = sibBranch;
					}
				}
				if (resultBranch == null || resultBranch.Actions == null || resultBranch.Actions.Count == 0)
				{
					if (won && session.ActiveBranch != null && session.ActiveBranch.Actions != null
						&& session.ActionIndex < session.ActiveBranch.Actions.Count)
					{
						int resumeIdx = session.ActionIndex;
						while (resumeIdx < session.ActiveBranch.Actions.Count)
						{
							EvSubSub nextAct = session.ActiveBranch.Actions[resumeIdx];
							if (nextAct == null || nextAct.dialogPtr == 4)
							{
								resumeIdx++;
								continue;
							}
							break;
						}
						if (resumeIdx < session.ActiveBranch.Actions.Count)
						{
							session.ActionIndex = resumeIdx;
							session.ClearWaitState();
							session.EventLockSent = false;
							Log(string.Format("BattleResult(SameBranchResume) map={0} click={1} grp={2} won=True -> resumeIdx={3}/{4}",
								session.MapId, session.ClickId, session.BattleGroupId, resumeIdx, session.ActiveBranch.Actions.Count));
							AdvanceSession(p, session);
							return;
						}
					}
					Log(string.Format("BattleResult map={0} click={1} grp={2} flags=0x{3:X8} won={4} -> no matching branch",
						session.MapId, session.ClickId, session.BattleGroupId, session.BattleFlags, won));
					ClearSession(p.CharID);
					return;
				}

				session.ActiveBranch = resultBranch;
				session.ActionIndex = 0;
				Log(string.Format("BattleResult map={0} click={1} grp={2} flags=0x{3:X8} mustLose={4} won={5} -> branchSub=#{6} actions={7}",
					session.MapId, session.ClickId, session.BattleGroupId, session.BattleFlags, session.BattleMustLose, won,
					resultBranch.Head != null ? resultBranch.Head.subIndex : 0,
					resultBranch.Actions.Count));

				AdvanceSession(p, session);
			}
			catch (Exception ex)
			{
				Log(string.Format("OnBattleResult error char={0}: {1}", p.CharID, ex.Message));
				SafeUnlockDialog(p);
			}
		}

		public static bool IsWaitingMiniGame(uint charId)
		{
			EventSession session;
			return _sessions.TryGetValue(charId, out session) && session != null && session.WaitState == QuestWaitState.MiniGame;
		}

		public static void OnMiniGameResult(Player p, byte result)
		{
			if (p == null) return;
			try
			{
				EventSession session;
				if (!_sessions.TryGetValue(p.CharID, out session) || session == null || session.WaitState != QuestWaitState.MiniGame)
				{
					SafeUnlockDialog(p);
					return;
				}
				session.ClearWaitState();
				session.MiniGameResult = (int)result;
				session.ShowedInteraction = false;
				session.MutatedState = false;
				session.ChainDepth = 0;

				EvBranch resultBranch = FindMatchingMiniGameResultBranch(p, session.Branches, session.MapId, session.MiniGameType, (int)result);
				if (resultBranch == null)
				{
					EvEvent sibEvent;
					List<EvBranch> sibBranches;
					EvBranch sibBranch;
					if (TryResolveSiblingMiniGameResultBranch(p, session, (int)result, out sibEvent, out sibBranches, out sibBranch))
					{
						session.Event = sibEvent;
						session.Branches = sibBranches;
						resultBranch = sibBranch;
					}
				}
				if (resultBranch == null || resultBranch.Actions == null || resultBranch.Actions.Count == 0)
				{
					Log(string.Format("MiniGameResult map={0} click={1} type={2} result={3} -> no matching branch -> 20,8",
						session.MapId, session.ClickId, session.MiniGameType, result));
					SafeUnlockDialog(p);
					return;
				}

				session.ActiveBranch = resultBranch;
				session.ActionIndex = 0;
				Log(string.Format("MiniGameResult map={0} click={1} type={2} result={3} -> branchSub=#{4} actions={5}",
					session.MapId, session.ClickId, session.MiniGameType, result,
					resultBranch.Head != null ? resultBranch.Head.subIndex : 0,
					resultBranch.Actions.Count));

				AdvanceSession(p, session);
				session.ArmIgnoreNextMenuCloseAckIfInteractive();
			}
			catch (Exception ex)
			{
				Log(string.Format("OnMiniGameResult error char={0}: {1}", p.CharID, ex.Message));
				SafeUnlockDialog(p);
			}
		}
	}
}
