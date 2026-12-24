using System;
using System.Collections.Generic;
using Game;
using Game.Code;

namespace Server
{
	public static partial class QuestEventEngine
	{
		public static List<EvBranch> ParseBranches(EvEvent ev)
		{
			List<EvBranch> result = new List<EvBranch>();
			if (ev == null || ev.subs == null || ev.subs.Count == 0)
			{
				return result;
			}
			for (int i = 0; i < ev.subs.Count; i++)
			{
				EvSub sub = ev.subs[i];
				if (sub == null || sub.items == null || sub.items.Count == 0)
				{
					continue;
				}
				EvBranch branch = new EvBranch();
				branch.Head = sub;
				branch.Actions = sub.items;
				branch.Conditions.Add(sub);

				int condCount = (sub.words != null && sub.words.Length >= 6) ? (sub.words[5] >> 8) : 1;
				if (condCount < 1) condCount = 1;
				int extra = 0;
				while (extra < condCount - 1 && i + 1 < ev.subs.Count)
				{
					EvSub next = ev.subs[i + 1];
					if (next == null || (next.items != null && next.items.Count > 0))
					{
						break;
					}
					branch.Conditions.Add(next);
					i++;
					extra++;
				}
				result.Add(branch);
			}
			return result;
		}

		private static bool CompareOp(int actual, int op, int target)
		{
			switch (op)
			{
				case 1: return actual < target;
				case 2: return actual > target;
				case 3: return actual <= target;
				case 4: return actual >= target;
				case 5: return actual == target;
				case 6: return actual != target;
				default: return target == 0 ? (actual != 0) : (actual == target);
			}
		}

		private static int CountInventoryItem(Player p, ushort itemId)
		{
			if (p == null || p.Inv == null || itemId == 0) return 0;
			int total = 0;
			for (byte slot = 1; slot <= 50; slot++)
			{
				InvItem item = p.Inv[slot];
				if (item != null && item.ItemID == itemId && item.Ammt > 0)
				{
					total += item.Ammt;
				}
			}
			return total;
		}

		private static ushort SafeMapId(Player p)
		{
			if (p == null || p.CurMap == null) return 0;
			uint id = p.CurMap.MapID;
			return (id > 0u && id <= (uint)ushort.MaxValue) ? (ushort)id : (ushort)0;
		}

		public static bool EvaluateCondition(Player p, EvSub cond)
		{
			return EvaluateCondition(p, cond, SafeMapId(p), true);
		}

		public static bool EvaluateCondition(Player p, EvSub cond, ushort mapId, bool evalPropState)
		{
			if (p == null || cond == null || cond.words == null || cond.words.Length < 4)
			{
				return false;
			}
			try
			{
				ushort w0 = cond.words[0];
				ushort w1 = cond.words[1];
				ushort w2 = cond.words[2];
				ushort w3 = cond.words[3];
				int op = w3 & 0xFF;
				int target = (w3 >> 8) & 0xFF;

				if (w0 == 0 || (w0 < 1000 && w1 >= 30 && w1 <= 45))
				{
					return true;
				}

				// Verified across eve.Emg: w0=1, w1=3, w2=0 has 266 prop-state checks (op=5/6, target<=1)
				// and 66 player-level checks (target>1 or op not in {5,6}, e.g. map 12050 ev 61).
				if (w0 == 1 && w1 == 3 && w2 == 0 && op != 0 && (target > 1 || (op != 5 && op != 6)))
				{
					return CompareOp((int)p.Level, op, target);
				}

				// Pitfall #4: MUST include w0 == 1 and w0 == 2 for breakable quest props (e.g. map 12002 clickId=1 jar)
				if (w0 < 1000 && w1 == 3)
				{
					if (!evalPropState) return true;
					int propVal = (int)GetPropState(p, mapId, w0);
					return CompareOp(propVal, op, target);
				}

				if (w0 >= 1000)
				{
					// Q-03: Golden 12 Houses (MarkID 50359) solo always-on override
					if (w0 == 50359 && TaskManager.AlwaysAllowScheduledEvents)
					{
						if (w1 == 2)
						{
							return false;
						}
						if (w1 == 1 || w1 == 5)
						{
							int effectiveVal = p.GetQuestFlag(w0);
							if (effectiveVal == 0) effectiveVal = 1;
							return CompareOp(effectiveVal, op, target);
						}
						return true;
					}
					if (IsGatherMarkId(w0) && w2 == 0 && w3 == 0 && (w1 == 1 || w1 == 2))
					{
						bool onCd = IsGatherCooldownActive(p.CharID, w0);
						return (w1 == 1) ? onCd : !onCd;
					}
					if (w1 == 2)
					{
						return !p.HasQuestFlag(w0);
					}
					if (w1 == 1 || w1 == 5)
					{
						int curVal = p.GetQuestFlag(w0);
						// In eve.Emg, w1=1/5 with op=1(<) or op=3(<=) and target>0 tests an ACTIVE quest flag (1..target-1);
						// unset flags (curVal==0) are matched via w1=2 (!HasQuestFlag) or op=5,target=0 (curVal==0).
						if ((op == 1 || op == 3) && target > 0 && curVal == 0)
						{
							return false;
						}
						return CompareOp(curVal, op, target);
					}
					return true;
				}

				// Verified across 30000+ dungeon maps: w0=1..999, w1=1, w2=0, op!=0 checks DungeonVar(w0) (default 0)
				if (mapId >= 30000 && w0 >= 1 && w0 <= 999 && w1 == 1 && w2 == 0 && op != 0)
				{
					int varVal = GetDungeonVar(p.CharID, mapId, (int)w0);
					return CompareOp(varVal, op, target);
				}

				if (w0 == 1)
				{
					if (w1 == 0 && w2 == 0)
					{
						if (op == 0) return true;
						int freeSlots = (p.Inv != null) ? p.Inv.unFilledCount : 0;
						return CompareOp(freeSlots, op, target);
					}
					if (w1 == 1)
					{
						if (w2 >= 10000)
						{
							int count = CountInventoryItem(p, w2);
							return CompareOp(count, op, target);
						}
						// Q-02: explicit player level requirement when w2 < 10000
						if (op != 0 && target > 0)
						{
							return CompareOp((int)p.Level, op, target);
						}
						if (w2 > 0 && w2 <= 255 && op == 0)
						{
							return (int)p.Level >= (int)w2;
						}
						return true;
					}
					if (w1 == 2)
					{
						if (op == 0) return true;
						int goldTarget = target | ((cond.words.Length >= 5 ? (int)cond.words[4] : 0) << 8);
						int curGold = (p.Gold > (uint)int.MaxValue) ? int.MaxValue : (int)p.Gold;
						return CompareOp(curGold, op, goldTarget);
					}
					if (w1 == 4 && w2 >= 10000)
					{
						bool hasVeh = (p.ActiveVehicleId == w2) || (CountInventoryItem(p, w2) > 0);
						if (op == 6) return !hasVeh;
						if (op == 5 || op == 0) return hasVeh;
						return CompareOp(hasVeh ? 1 : 0, op, target);
					}
					if (w1 == 5)
					{
						if (w2 >= 10000)
						{
							// Q-02: equipped specific item check
							bool isEquipped = (p.Eqs != null) && p.Eqs.IsEquipped(w2);
							if (op == 6) return !isEquipped;
							if (op == 5 || op == 0) return isEquipped;
							return CompareOp(isEquipped ? 1 : 0, op, target);
						}
						if (op == 0) return true;
						int tempVal = GetPlayerTempVar(p.CharID);
						return CompareOp(tempVal, op, target);
					}
					if (w1 == 6)
					{
						// Q-02: player reborn status check
						int rebornVal = p.Reborn ? 1 : 0;
						if (op == 0)
						{
							return p.Reborn;
						}
						return CompareOp(rebornVal, op, target);
					}
					if (w1 == 7)
					{
						// Q-02: player gold requirement check
						int curGold = (p.Gold > (uint)int.MaxValue) ? int.MaxValue : (int)p.Gold;
						if (w2 > 0)
						{
							if (op == 0) return p.Gold >= (uint)w2;
							return CompareOp(curGold, op, (int)w2);
						}
						if (op != 0 && target > 0)
						{
							return CompareOp(curGold, op, target);
						}
						return true;
					}
					if (w1 == 8)
					{
						// Q-02: player gender check (1=Male, 2=Female)
						int gender = 0;
						if (p.Body == BodyStyle.Small_Male || p.Body == BodyStyle.Big_Male) gender = 1;
						else if (p.Body == BodyStyle.Small_Female || p.Body == BodyStyle.Big_Female) gender = 2;
						if (op == 0)
						{
							return (w2 == 0) ? true : (gender == (int)w2);
						}
						int cmpTarget = (target > 0) ? target : (int)w2;
						return CompareOp(gender, op, cmpTarget);
					}
					if (w1 == 9)
					{
						// Q-02: player element affinity check (1=Earth, 2=Water, 3=Fire, 4=Wind)
						int elem = (int)p.Element;
						if (op == 0)
						{
							return (w2 == 0) ? true : (elem == (int)w2);
						}
						int cmpTarget = (target > 0) ? target : (int)w2;
						return CompareOp(elem, op, cmpTarget);
					}
					if (w1 == 10)
					{
						// Q-02: player reborn job check
						int jobVal = (int)p.Job;
						if (op == 0)
						{
							return (w2 == 0) ? (jobVal > 0) : (jobVal == (int)w2);
						}
						int cmpTarget = (target > 0) ? target : (int)w2;
						return CompareOp(jobVal, op, cmpTarget);
					}
					return true;
				}

				if (w0 == 2)
				{
					if (w1 == 5)
					{
						if (op == 0) return true;
						int freeTeamSlots = p.FreePetSlots;
						return CompareOp(freeTeamSlots, op, target);
					}
					if (w1 == 1)
					{
						if (w2 >= 10000)
						{
							bool hasPet = p.HasPet(w2);
							if (op == 0) return hasPet;
							return CompareOp(hasPet ? 1 : 0, op, target);
						}
						if (op == 0) return true;
						return CompareOp(p.PetCount, op, target);
					}
					if (w1 == 2)
					{
						if (w2 >= 10000)
						{
							bool notHasPet = !OwnsPetAnywhere(p, w2);
							if (op == 0) return notHasPet;
							return CompareOp(notHasPet ? 1 : 0, op, target);
						}
						if (op == 0) return true;
						int hasActive = (p.GetActivePet() != null) ? 1 : 0;
						return CompareOp(hasActive, op, target);
					}
					if (w1 == 6)
					{
						if (op == 0) return true;
						if (w2 == 0)
						{
							// eve.Emg (2,6): active pet NpcID comparison (val16 = ((w4 & 0xFF) << 8) | target, op=5 == / op=6 !=)
							int targetNpcId = target | ((cond.words.Length >= 5 ? (int)cond.words[4] : 0) << 8);
							PetData activePet = p.GetActivePet();
							int activeNpcId = (activePet != null) ? (int)activePet.NpcID : 0;
							return CompareOp(activeNpcId, op, targetNpcId);
						}
						PetData targetPet6 = p.GetPetByNpcId(w2);
						int amity6 = (targetPet6 != null) ? (int)targetPet6.Amity : 0;
						return CompareOp(amity6, op, target);
					}
					if (w1 == 7)
					{
						// eve.Emg (2,7): companion amity comparison (e.g. w2=14242 op=2 target=79, w2=12148 op=4 target=90)
						if (op == 0) return true;
						PetData targetPet = (w2 >= 10000) ? p.GetPetByNpcId(w2) : p.GetActivePet();
						int amity = (targetPet != null) ? (int)targetPet.Amity : 0;
						return CompareOp(amity, op, target);
					}
					if (w1 == 4 && w2 >= 10000)
					{
						bool notHasPet4 = !OwnsPetAnywhere(p, w2);
						if (op == 0) return notHasPet4;
						return CompareOp(notHasPet4 ? 1 : 0, op, target);
					}
					if (w1 == 8 && w2 > 0)
					{
						bool hasPet8 = p.HasPet(w2);
						if (op == 0) return hasPet8;
						return CompareOp(hasPet8 ? 1 : 0, op, target);
					}
					if (w1 == 10 && w2 >= 10000)
					{
						PetData tp = p.GetPetByNpcId(w2);
						if (tp == null) return false;
						if (op == 0) return true;
						return CompareOp((int)tp.Level, op, target);
					}
					if (w1 == 11)
					{
						PetData ap = p.GetActivePet();
						if (ap == null) return false;
						if (op == 0) return true;
						return CompareOp((int)ap.Level, op, target);
					}
					if (w1 >= 10000 && w2 == 0 && (op == 5 || op == 6))
					{
						bool isEq = (p.Eqs != null) && p.Eqs.IsEquipped(w1);
						return (op == 6) ? !isEq : isEq;
					}
					if (w1 >= 1000 && w2 == 0 && w3 == 0)
					{
						return (p.Inv != null && p.Inv.unFilledCount >= 1);
					}
					if (w1 == 9)
					{
						if (w2 >= 10000)
						{
							// Verified across 147 eve.Emg entries (e.g. 12052 ev=9 Nise 14081, 11016 ev=3 Robinson 12178):
							// (2, 9, NpcID) checks that the companion is NOT owned anywhere (party, tent furniture, or pet storage)
							bool notHasComp = !OwnsPetAnywhere(p, w2);
							if (op == 0) return notHasComp;
							return CompareOp(notHasComp ? 1 : 0, op, target);
						}
						if (op == 0) return true;
						int hasActive = (p.GetActivePet() != null) ? 1 : 0;
						return CompareOp(hasActive, op, target);
					}
					return true;
				}

				// Q-01: dungeon counter condition (w0=3..999, w1!=3). Uninitialized falls back to true.
				if (w0 >= 3 && w0 <= 999 && w1 != 3)
				{
					int varVal;
					if (!TryGetDungeonVar(p.CharID, mapId, (int)w0, out varVal))
					{
						return true;
					}
					return CompareOp(varVal, op, target);
				}

				return true;
			}
			catch (Exception ex)
			{
				Log("EvaluateCondition error: " + ex.Message);
				return false;
			}
		}

		public static bool EvaluateBranchConditions(Player p, EvBranch branch)
		{
			return EvaluateBranchConditions(p, branch, SafeMapId(p), true);
		}

		public static bool EvaluateBranchConditions(Player p, EvBranch branch, ushort mapId, bool evalPropState)
		{
			if (p == null || branch == null || branch.Conditions == null) return false;
			for (int i = 0; i < branch.Conditions.Count; i++)
			{
				if (!EvaluateCondition(p, branch.Conditions[i], mapId, evalPropState))
				{
					return false;
				}
			}
			return true;
		}

		public static bool HasBattleSubStep(List<EvBranch> branches)
		{
			if (branches == null) return false;
			for (int i = 0; i < branches.Count; i++)
			{
				EvBranch b = branches[i];
				if (b == null || b.Actions == null) continue;
				for (int j = 0; j < b.Actions.Count; j++)
				{
					if (b.Actions[j] != null && b.Actions[j].dialogPtr == 4)
					{
						return true;
					}
				}
			}
			return false;
		}

		public static bool IsBattleResultBranch(EvBranch b, out bool isWin)
		{
			isWin = false;
			if (b == null || b.Head == null || b.Head.words == null || b.Head.words.Length < 4)
			{
				return false;
			}
			ushort w0 = b.Head.words[0];
			ushort w1 = b.Head.words[1];
			ushort w2 = b.Head.words[2];
			ushort w3 = b.Head.words[3];
			if (w0 >= 1 && w0 < 1000 && (w1 == 1 || w1 == 2) && w2 == 0 && w3 == 0)
			{
				isWin = (w1 == 1);
				return true;
			}
			return false;
		}

		public static uint GetMiniGameTypeMask(List<EvBranch> branches)
		{
			uint mask = 0u;
			if (branches == null) return mask;
			for (int i = 0; i < branches.Count; i++)
			{
				EvBranch b = branches[i];
				if (b == null || b.Actions == null) continue;
				for (int j = 0; j < b.Actions.Count; j++)
				{
					EvSubSub act = b.Actions[j];
					if (act != null && act.dialogPtr == 9 && act.d1 >= 1 && act.d1 <= 22)
					{
						mask |= (1u << (act.d1 - 1));
					}
				}
			}
			return mask;
		}

		internal static bool HasMiniGameResultBranchForType(List<EvBranch> branches, byte miniGameType)
		{
			if (branches == null || miniGameType < 1 || miniGameType > 22)
			{
				return false;
			}
			uint typeBit = 1u << (miniGameType - 1);
			for (int i = 0; i < branches.Count; i++)
			{
				if (IsMiniGameResultBranch(branches[i], typeBit))
				{
					return true;
				}
			}
			return false;
		}

		private static bool IsMiniGameResultCondition(EvBranch b, int condIdx, uint mgMask)
		{
			if (mgMask == 0u || b == null || b.Conditions == null || condIdx < 0 || condIdx >= b.Conditions.Count)
			{
				return false;
			}
			EvSub cond = b.Conditions[condIdx];
			if (cond == null || cond.words == null || cond.words.Length < 4)
			{
				return false;
			}
			ushort w0 = cond.words[0];
			ushort w1 = cond.words[1];
			ushort w2 = cond.words[2];
			if (w0 < 1 || w0 > 22 || w1 != 0 || w2 != 0)
			{
				return false;
			}
			if ((mgMask & (1u << (w0 - 1))) == 0u)
			{
				return false;
			}
			if (w0 == 1 && condIdx != 0)
			{
				return false;
			}
			return true;
		}

		public static bool IsMiniGameResultBranch(EvBranch b, uint mgMask)
		{
			if (mgMask == 0u || b == null || b.Conditions == null)
			{
				return false;
			}
			for (int i = 0; i < b.Conditions.Count; i++)
			{
				if (IsMiniGameResultCondition(b, i, mgMask))
				{
					return true;
				}
			}
			return false;
		}

		private static bool EvaluateMiniGameResultCondition(EvSub cond, int result)
		{
			if (cond == null || cond.words == null || cond.words.Length < 4)
			{
				return false;
			}
			ushort w3 = cond.words[3];
			int op = w3 & 0xFF;
			int target = (w3 >> 8) & 0xFF;
			return (op == 0) ? (result == 0) : CompareOp(result, op, target);
		}

		public static EvBranch FindMatchingMiniGameResultBranch(Player p, List<EvBranch> branches, ushort mapId, byte miniGameType, int result)
		{
			if (p == null || branches == null || miniGameType < 1 || miniGameType > 22)
			{
				return null;
			}
			uint typeBit = 1u << (miniGameType - 1);
			for (int i = 0; i < branches.Count; i++)
			{
				EvBranch b = branches[i];
				if (b == null || b.IsChoiceBranch || b.Conditions == null || b.Conditions.Count == 0)
				{
					continue;
				}
				if (!IsMiniGameResultBranch(b, typeBit))
				{
					continue;
				}
				bool condOk = true;
				for (int c = 0; c < b.Conditions.Count; c++)
				{
					EvSub cond = b.Conditions[c];
					if (IsMiniGameResultCondition(b, c, typeBit))
					{
						if (!EvaluateMiniGameResultCondition(cond, result))
						{
							condOk = false;
							break;
						}
					}
					else if (!EvaluateCondition(p, cond, mapId, true))
					{
						condOk = false;
						break;
					}
				}
				if (condOk)
				{
					return b;
				}
			}
			return null;
		}

		public static EvBranch FindMatchingClickBranch(Player p, List<EvBranch> branches)
		{
			return FindMatchingClickBranch(p, branches, 0, 0, -1);
		}

		public static EvBranch FindMatchingClickBranch(Player p, List<EvBranch> branches, int startIndex)
		{
			return FindMatchingClickBranch(p, branches, startIndex, 0, -1);
		}

		private static bool IsPureStateSetupBranch(EvBranch b)
		{
			if (b == null || b.Actions == null || b.Actions.Count == 0) return false;
			bool hasMutation = false;
			for (int i = 0; i < b.Actions.Count; i++)
			{
				EvSubSub ss = b.Actions[i];
				if (ss == null) continue;
				// Interactive or terminating actions: dialog, menu, battle, shop, cutscene, minigame, warp
				if (ss.dialogPtr == 4 || ss.dialogPtr == 7 || ss.dialogPtr == 8 || ss.dialogPtr == 9) return false;
				if (ss.dialogPtr == 1 && (ss.d1 == 2 || ss.d1 == 3)) return false;
				if (ss.dialogPtr == 2 && (ss.d2 == 1 || ss.d2 == 6)) return false;
				if (ss.dialogPtr == 5 || ss.dialogPtr == 17 || ss.dialogPtr == 14) hasMutation = true;
			}
			return hasMutation;
		}

		internal static int GetBranchSpecificity(EvBranch b)
		{
			if (b == null || b.Conditions == null || b.Conditions.Count == 0) return 0;
			int score = 0;
			for (int i = 0; i < b.Conditions.Count; i++)
			{
				EvSub cond = b.Conditions[i];
				if (cond == null || cond.words == null || cond.words.Length < 4) continue;
				ushort w0 = cond.words[0];
				ushort w1 = cond.words[1];
				if (w0 == 0 || (w0 < 1000 && w1 >= 30 && w1 <= 45)) continue;
				score++;
			}
			return score;
		}

		private static bool BranchHasMenuAction(EvBranch b)
		{
			if (b == null || b.Actions == null) return false;
			for (int i = 0; i < b.Actions.Count; i++)
			{
				EvSubSub ss = b.Actions[i];
				if (ss == null) continue;
				if (ss.dialogPtr == 1 && ss.d1 == 4) return true;
				if (ss.dialogPtr == 2 && ss.d2 == 6 && ss.d3 > 0) return true;
			}
			return false;
		}

		internal static EvBranch FindMatchingClickBranch(Player p, List<EvBranch> branches, int startIndex, byte activeMiniGameType, int activeMiniGameResult, ushort mapId = 0)
		{
			if (p == null || branches == null) return null;
			if (startIndex < 0) startIndex = 0;
			bool hasBattle = HasBattleSubStep(branches);
			uint mgMask = GetMiniGameTypeMask(branches);
			if (mapId == 0) mapId = SafeMapId(p);
			EvBranch bestMatch = null;
			int bestScore = -1;
			bool bestMatchHasMenu = false;
			bool sawChoiceAfterMenuMatch = false;
			for (int i = startIndex; i < branches.Count; i++)
			{
				EvBranch b = branches[i];
				if (b == null) continue;
				if (b.IsChoiceBranch)
				{
					if (bestMatchHasMenu)
					{
						sawChoiceAfterMenuMatch = true;
					}
					continue;
				}
				if (hasBattle)
				{
					bool dummyWin;
					if (IsBattleResultBranch(b, out dummyWin)) continue;
				}
				if (mgMask != 0 && IsMiniGameResultBranch(b, mgMask))
				{
					if (activeMiniGameResult < 0)
					{
						continue;
					}
					bool condOk = true;
					if (b.Conditions == null || b.Conditions.Count == 0)
					{
						condOk = false;
					}
					else
					{
						for (int c = 0; c < b.Conditions.Count; c++)
						{
							EvSub cond = b.Conditions[c];
							if (IsMiniGameResultCondition(b, c, mgMask))
							{
								if (cond.words[0] != activeMiniGameType || !EvaluateMiniGameResultCondition(cond, activeMiniGameResult))
								{
									condOk = false;
									break;
								}
							}
							else if (!EvaluateCondition(p, cond, mapId, true))
							{
								condOk = false;
								break;
							}
						}
					}
					if (condOk)
					{
						int score = GetBranchSpecificity(b);
						if (bestMatch == null || score > bestScore)
						{
							bestMatch = b;
							bestScore = score;
							bestMatchHasMenu = BranchHasMenuAction(b);
							sawChoiceAfterMenuMatch = false;
						}
					}
					continue;
				}
				if (EvaluateBranchConditions(p, b, mapId, true))
				{
					if (bestMatchHasMenu && sawChoiceAfterMenuMatch && IsBranchPurelyNonInteractive(b))
					{
						continue;
					}
					// Pure state-setup prefixes (e.g. resetting a stale quiz flag before chaining to the dialog branch)
					// must execute in top-to-bottom order rather than being skipped by a later interactive branch.
					if (bestMatch == null && IsPureStateSetupBranch(b))
					{
						return b;
					}
					int score = GetBranchSpecificity(b);
					if (bestMatch == null || score > bestScore)
					{
						bestMatch = b;
						bestScore = score;
						bestMatchHasMenu = BranchHasMenuAction(b);
						sawChoiceAfterMenuMatch = false;
					}
				}
			}
			return bestMatch;
		}

		private static bool HasExplicitEmptyChoiceSub(EvEvent ev, ushort groupId, byte choiceByte)
		{
			if (ev == null || ev.subs == null || groupId == 0) return false;
			for (int i = 0; i < ev.subs.Count; i++)
			{
				EvSub sub = ev.subs[i];
				if (sub == null || sub.words == null || sub.words.Length < 3) continue;
				if (sub.words[0] == groupId && sub.words[1] == (ushort)choiceByte && sub.words[2] == 0)
				{
					if (sub.items == null || sub.items.Count == 0)
					{
						return true;
					}
				}
			}
			return false;
		}

		public static EvBranch FindMatchingBattleResultBranch(Player p, List<EvBranch> branches, bool won)
		{
			return FindMatchingBattleResultBranch(p, branches, won, 0);
		}

		public static EvBranch FindMatchingBattleResultBranch(Player p, List<EvBranch> branches, bool won, int startIndex)
		{
			if (p == null || branches == null) return null;
			EvBranch bestMatch = null;
			int bestScore = -1;
			int begin = (startIndex > 0) ? startIndex : 0;
			for (int i = begin; i < branches.Count; i++)
			{
				EvBranch b = branches[i];
				bool isWin;
				if (!IsBattleResultBranch(b, out isWin) || isWin != won) continue;
				bool condOk = true;
				if (b.Conditions != null)
				{
					for (int c = 1; c < b.Conditions.Count; c++)
					{
						if (!EvaluateCondition(p, b.Conditions[c]))
						{
							condOk = false;
							break;
						}
					}
				}
				if (condOk)
				{
					int score = GetBranchSpecificity(b);
					if (bestMatch == null || score > bestScore)
					{
						bestMatch = b;
						bestScore = score;
					}
					bool startsNextBattle = false;
					if (b.Actions != null)
					{
						for (int a = 0; a < b.Actions.Count; a++)
						{
							EvSubSub act = b.Actions[a];
							if (act != null && act.dialogPtr == 4)
							{
								startsNextBattle = true;
								break;
							}
						}
					}
					if (startsNextBattle)
					{
						// Stop before later battle stages so subsequent [1,1]/[1,2] branches
						// belonging to that next battle cannot shadow the current result branch.
						break;
					}
				}
			}
			return bestMatch;
		}

		public static EvBranch FindMatchingChoiceBranch(Player p, List<EvBranch> branches, ushort menuGroupId, byte choiceByte)
		{
			return FindMatchingChoiceBranch(p, branches, menuGroupId, choiceByte, false);
		}

		internal static EvBranch FindMatchingChoiceBranch(Player p, List<EvBranch> branches, ushort menuGroupId, byte choiceByte, bool exactGroupOnly)
		{
			if (p == null || branches == null) return null;
			EvBranch exactBest = null;
			int exactBestScore = -1;
			EvBranch fallback = null;
			int fallbackBestScore = -1;
			for (int i = 0; i < branches.Count; i++)
			{
				EvBranch b = branches[i];
				if (b == null || !b.IsChoiceBranch || b.ChoiceByte != choiceByte) continue;
				if (!EvaluateBranchConditions(p, b)) continue;
				int score = GetBranchSpecificity(b);
				if (menuGroupId != 0 && b.ChoiceGroupId == menuGroupId)
				{
					if (exactBest == null || score > exactBestScore)
					{
						exactBest = b;
						exactBestScore = score;
					}
				}
				else if (!exactGroupOnly && (fallback == null || score > fallbackBestScore))
				{
					fallback = b;
					fallbackBestScore = score;
				}
			}
			return exactGroupOnly ? exactBest : (exactBest ?? fallback);
		}

		private static bool BranchHasPropIntactCondition(EvBranch b, ushort clickId)
		{
			if (b == null || b.Conditions == null || clickId == 0) return false;
			for (int c = 0; c < b.Conditions.Count; c++)
			{
				EvSub cond = b.Conditions[c];
				if (cond == null || cond.words == null || cond.words.Length < 4) continue;
				if (cond.words[0] == clickId && cond.words[1] == 3)
				{
					int op = cond.words[3] & 0xFF;
					int target = cond.words[3] >> 8;
					if (op == 5 && target == 0) return true;
				}
			}
			return false;
		}
	}
}
