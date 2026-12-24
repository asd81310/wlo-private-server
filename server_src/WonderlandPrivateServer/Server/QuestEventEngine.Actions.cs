using System;
using System.Collections.Generic;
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
		private static readonly Dictionary<ushort, byte> _supplementalStarRewards = new Dictionary<ushort, byte>
		{
			{ 13033, 1 }, // 被搶劫的祖孫倆 (北島 克蘭村 12002 EV#5/7)
			{ 10023, 1 }, // 小紅帽的故事 (北島 60001 EV#9)
			{ 13021, 1 }, // 山豬入夢記 (北島 克蘭村 12000 EV#17)
			{ 50021, 1 }, // 克蘭村玩家被煮湯事件 (北島 克蘭村 12000 EV#28)
			{ 13007, 2 }, // 尋找勇氣之石 (南島 基督村 11004 EV#8)
			{ 13025, 2 }, // 大教堂的異教徒 (南島 基督村 11015 EV#8)
			{ 13087, 2 }, // 小蘭的命運 (司徒華島 11077 EV#7/12)
			{ 14107, 1 }, // 大老鷹抓小貓咪 (南島 11198 EV#2/4)
			{ 12001, 1 }, // 小至的荷包蛋 (中國漁村 12100 EV#15)
			{ 13037, 1 }, // 瑪雅鬥球比賽 (瑪雅部落 12150 EV#14)
			{ 14003, 1 }, // 夏威夷躲避球 (夏威夷大島 60008 EV#16)
			{ 13063, 1 }, // 私奔的公主 (京都 12251 EV#5)
			{ 15083, 1 }, // 被遺忘的公主 (馬丘比丘 12656 EV#2)
			{ 16039, 1 }, // 米希亞的指示 (京都 12866 EV#2..6)
			{ 20021, 1 }, // 火星歷險 (火星 11164 EV#2)
			{ 40027, 1 }  // 拯救藍星人 (30014 EV#1)
		};

		public static byte GetSupplementalStarReward(ushort flagId)
		{
			byte qty;
			return _supplementalStarRewards.TryGetValue(flagId, out qty) ? qty : (byte)0;
		}

		public static int DecodeSigned24(ushort d4, uint dw1)
		{
			int hi16 = (short)(dw1 & 0xFFFFu);
			int lo8 = (d4 >> 8) & 0xFF;
			return (hi16 << 8) | lo8;
		}

		private static bool BranchGrantsItem(List<EvSubSub> actions, ushort itemId)
		{
			if (actions == null || itemId == 0) return false;
			for (int i = 0; i < actions.Count; i++)
			{
				EvSubSub a = actions[i];
				if (a == null) continue;
				if (a.dialogPtr == 1 && a.d1 == 1 && (a.d2 == 1 || a.d2 == 7) && a.d3 == itemId)
				{
					int delta = ((short)a.d4) >> 8;
					if (a.d2 == 1 && delta == 0) delta = 1;
					if (delta > 0) return true;
				}
				else if (a.dialogPtr == 1 && (a.d1 == 10 || a.d1 == 11) && a.d2 == itemId)
				{
					return true;
				}
			}
			return false;
		}

		private static void RemoveInventoryItem(Player p, ushort itemId, int qtyToRemove)
		{
			if (p == null || p.Inv == null || itemId == 0 || qtyToRemove <= 0) return;
			int rem = qtyToRemove;
			for (byte slot = 1; slot <= 50 && rem > 0; slot++)
			{
				InvItem item = p.Inv[slot];
				if (item != null && item.ItemID == itemId && item.Ammt > 0)
				{
					byte take = (byte)Math.Min(rem, (int)item.Ammt);
					p.Inv.RemoveItem(slot, take, true);
					rem -= take;
				}
			}
		}

		private static bool ApplyNpcVisualAction(Player p, ushort mapId, EvSubSub ss, string logPrefix)
		{
			if (p == null || ss == null || ss.dialogPtr != 2 || ss.d1 == 0)
			{
				return false;
			}
			if (ss.d2 == 4)
			{
				// Verified via aLogin.exe RECV AC 22, 8 (0x00834dec): null-safe NPC pose/anim, fire-and-forget.
				p.Send(Tools.FromFormat("bbWb", 22, 8, ss.d1, (byte)ss.d3));
				Log(string.Format("{0}Pose map={1} click={2} action={3}", logPrefix, mapId, ss.d1, (byte)ss.d3));
				return true;
			}
			if (ss.d2 == 7)
			{
				// Verified via aLogin.exe RECV AC 22, 9 (0x00837a60): null-safe NPC pose/anim with paramByte, fire-and-forget.
				byte paramByte = (byte)((ss.d4 >> 8) & 0xFF);
				p.Send(Tools.FromFormat("bbWbb", 22, 9, ss.d1, (byte)ss.d3, paramByte));
				Log(string.Format("{0}PoseParam map={1} click={2} action={3} param={4}", logPrefix, mapId, ss.d1, (byte)ss.d3, paramByte));
				return true;
			}
			if (ss.d2 == 8)
			{
				// Verified via aLogin.exe RECV AC 22, 7 (0x00834d54): null-safe NPC emote bubble, fire-and-forget.
				p.Send(Tools.FromFormat("bbWb", 22, 7, ss.d1, (byte)ss.d3));
				Log(string.Format("{0}Emote map={1} click={2} emote={3}", logPrefix, mapId, ss.d1, (byte)ss.d3));
				return true;
			}
			return false;
		}

		private static bool IsBuyStoreGroup(ushort mapId, ushort groupId)
		{
			if (groupId == 0) return false;
			List<EvShopGroup> mapShops = EveEventLoader.GetShops(mapId);
			if (mapShops == null) return false;
			for (int i = 0; i < mapShops.Count; i++)
			{
				EvShopGroup sg = mapShops[i];
				if (sg != null && sg.clickId == groupId && sg.kind >= 2)
				{
					return true;
				}
			}
			return false;
		}

		private static void UpdateShopTracking(Player p, ushort mapId, ushort groupId)
		{
			if (p == null) return;
			AC20._lastShopGroupId[p.CharID] = groupId;
			List<EvShopGroup> mapShops = EveEventLoader.GetShops(mapId);
			if (mapShops != null)
			{
				for (int i = 0; i < mapShops.Count; i++)
				{
					EvShopGroup sg = mapShops[i];
					if (sg != null && sg.clickId == groupId && sg.kind >= 2)
					{
						AC20._lastShopKind[p.CharID] = sg.kind;
						break;
					}
				}
			}
		}

		private static void MarkPlayerDirty(Player p)
		{
			if (p != null && Player.OnPlayerDirty != null && p.CharID > 0)
			{
				try { Player.OnPlayerDirty(p.CharID, p); } catch { }
			}
		}

		private static void RecordUnlockIfNeeded(Player p, EventSession session)
		{
			if (p == null || session == null || session.Event == null || p.CharID == 0) return;
			ushort evId = session.Event.clickID;
			if (!p.HasUnlock(session.MapId, evId))
			{
				p.AddUnlock(session.MapId, evId);
				if (cGlobal.gCharacterDataBase != null)
				{
					try { cGlobal.gCharacterDataBase.SaveUnlock(p.CharID, session.MapId, evId); }
					catch (Exception ex) { Log("SaveUnlock error: " + ex.Message); }
				}
			}
		}

		private static void SendQuestChatNotice(Player p, string msg)
		{
			if (p == null || string.IsNullOrEmpty(msg)) return;
			try
			{
				SendPacket sp = new SendPacket(17652);
				sp.Pack8(2);
				sp.Pack8(2);
				sp.Pack32(0);
				byte[] bytes = global::System.Text.Encoding.GetEncoding(950).GetBytes(msg);
				if (bytes.Length > 0) sp.PackArray(bytes);
				p.Send(sp);
			}
			catch
			{
			}
		}

		private static bool IsWeightedRandomGroupAction(ushort mapId, EvSubSub a)
		{
			if (a == null) return false;
			ushort gid = (ushort)((a.dw1 >> 24) & 0xFFu);
			if (gid == 0) return false;
			EvActionGroup grp = EveEventLoader.GetActionGroup(mapId, gid);
			return grp != null && grp.Mode == 3;
		}

		private static bool IsItemGrantAction(EvSubSub a)
		{
			if (a == null) return false;
			if (a.dialogPtr == 1 && a.d1 == 1 && (a.d2 == 1 || a.d2 == 7) && a.d3 > 0)
			{
				int delta = ((short)a.d4) >> 8;
				if (a.d2 == 1 && delta == 0) delta = 1;
				return delta > 0;
			}
			if (a.dialogPtr == 1 && (a.d1 == 10 || a.d1 == 11) && a.d2 > 0)
			{
				return true;
			}
			return false;
		}

		private static EvSubSub PickWeightedRandomAction(List<EvSubSub> groupRun, EvActionGroup actionGroup)
		{
			if (groupRun == null || groupRun.Count == 0) return null;
			if (groupRun.Count == 1) return groupRun[0];

			Dictionary<ushort, EvSubSub> bySubSubIndex = new Dictionary<ushort, EvSubSub>();
			for (int i = 0; i < groupRun.Count; i++)
			{
				EvSubSub act = groupRun[i];
				if (act != null && !bySubSubIndex.ContainsKey(act.subsubIndex))
				{
					bySubSubIndex[act.subsubIndex] = act;
				}
			}

			List<EvSubSub> candidates = new List<EvSubSub>();
			List<int> weights = new List<int>();
			int totalWeight = 0;

			if (actionGroup != null && actionGroup.Items != null)
			{
				for (int i = 0; i < actionGroup.Items.Count; i++)
				{
					EvActionGroupItem item = actionGroup.Items[i];
					if (item == null || item.Weight == 0) continue;
					EvSubSub matched;
					if (bySubSubIndex.TryGetValue(item.ItemIndex, out matched) && matched != null)
					{
						candidates.Add(matched);
						weights.Add(item.Weight);
						totalWeight += item.Weight;
					}
				}
			}

			if (candidates.Count > 0 && totalWeight > 0)
			{
				int roll;
				lock (_gatherRng)
				{
					roll = _gatherRng.Next(totalWeight);
				}
				int acc = 0;
				for (int i = 0; i < candidates.Count; i++)
				{
					acc += weights[i];
					if (roll < acc)
					{
						return candidates[i];
					}
				}
				return candidates[candidates.Count - 1];
			}

			lock (_gatherRng)
			{
				return groupRun[_gatherRng.Next(groupRun.Count)];
			}
		}

		private static Dictionary<ushort, int> CollectPendingRewardItems(Player p, ushort mapId, List<EvSubSub> actions, int startIndex)
		{
			Dictionary<ushort, int> rewards = new Dictionary<ushort, int>();
			if (p == null || actions == null) return rewards;
			bool hasExplicitStar = BranchGrantsItem(actions, 30025);
			for (int i = startIndex; i < actions.Count; i++)
			{
				EvSubSub a = actions[i];
				if (a == null) continue;
				if (a.dialogPtr == 4 || a.dialogPtr == 7) break;
				if (a.dialogPtr == 1 && a.d1 == 3) break;
				if (a.dialogPtr == 1 && a.d1 == 4 && a.d2 > 0) break;
				if (a.dialogPtr == 2 && a.d2 == 6 && a.d3 > 0) break;
				if (IsWeightedRandomGroupAction(mapId, a)) continue;
				if (a.dialogPtr == 1 && a.d1 == 1)
				{
					if (a.d2 == 1 || a.d2 == 7)
					{
						int delta = ((short)a.d4) >> 8;
						if (a.d2 == 1 && delta == 0) delta = 1;
						if (delta > 0 && a.d3 > 0)
						{
							int qty = Math.Min(255, delta);
							int cur;
							rewards[a.d3] = rewards.TryGetValue(a.d3, out cur) ? (cur + qty) : qty;
						}
					}
				}
				else if (a.dialogPtr == 1 && (a.d1 == 10 || a.d1 == 11) && a.d2 > 0)
				{
					int qty = ((short)a.d4) >> 8;
					if (qty <= 0) qty = 1;
					qty = Math.Min(255, qty);
					int cur;
					rewards[a.d2] = rewards.TryGetValue(a.d2, out cur) ? (cur + qty) : qty;
				}
				else if (a.dialogPtr == 5 && !hasExplicitStar)
				{
					int newVal = 0;
					if (a.d2 == 2) newVal = 0;
					else if (a.d2 == 1)
					{
						if ((a.d1 % 2 == 1))
						{
							// Odd Mark.dat flags are 1-bit completion flags (0/1), never cumulative counters.
							newVal = (a.d4 == 0) ? 0 : 1;
						}
						else
						{
							int step = ((short)a.d4) >> 8;
							if (step == 0) step = 1;
							long sum = (long)p.GetQuestFlag(a.d1) + (long)step;
							newVal = (sum < 0) ? 0 : ((sum > int.MaxValue) ? int.MaxValue : (int)sum);
						}
					}
					else if (a.d2 == 3)
					{
						int curVal = p.GetQuestFlag(a.d1);
						if (a.d3 >= 1 && a.d3 <= 30)
						{
							int mask = 1 << (a.d3 - 1);
							int bitVal = ((short)a.d4) >> 8;
							newVal = (bitVal != 0) ? (curVal | mask) : (curVal & ~mask);
						}
						else
						{
							newVal = curVal;
						}
					}
					else newVal = (a.d3 > 0) ? a.d3 : 1;
					if (p.GetQuestFlag(a.d1) == 0 && newVal > 0)
					{
						byte bonusStars = GetSupplementalStarReward(a.d1);
						if (bonusStars > 0)
						{
							int cur;
							rewards[30025] = rewards.TryGetValue(30025, out cur) ? (cur + bonusStars) : (int)bonusStars;
						}
					}
				}
			}
			return rewards;
		}

		private static bool HasRandomPoolRewardInSegment(ushort mapId, List<EvSubSub> actions, int startIndex)
		{
			if (actions == null) return false;
			for (int i = startIndex; i < actions.Count; i++)
			{
				EvSubSub a = actions[i];
				if (a == null) continue;
				if (a.dialogPtr == 4 || a.dialogPtr == 7) break;
				if (a.dialogPtr == 1 && a.d1 == 3) break;
				if (a.dialogPtr == 1 && a.d1 == 4 && a.d2 > 0) break;
				if (a.dialogPtr == 2 && a.d2 == 6 && a.d3 > 0) break;
				if (a.dialogPtr == 1 && a.d1 == 1 && a.d2 == 6) return true;
				if (a.dialogPtr == 1 && a.d1 == 8 && a.d2 == 1 && a.d3 > 0) return true;
				if (IsWeightedRandomGroupAction(mapId, a) && IsItemGrantAction(a)) return true;
			}
			return false;
		}

		internal static void ApplyQuestFlagAction(Player p, EvSubSub ss, string logPrefix, out int prevVal, out int newVal)
		{
			prevVal = 0;
			newVal = 0;
			if (p == null || ss == null) return;
			if (ss.d2 == 2)
			{
				newVal = 0;
			}
			else if (ss.d2 == 1)
			{
				if ((ss.d1 % 2 == 1))
				{
					// Odd Mark.dat flags are 1-bit completion flags (0/1), never cumulative counters.
					newVal = (ss.d4 == 0) ? 0 : 1;
				}
				else
				{
					int step = ((short)ss.d4) >> 8;
					if (step == 0) step = 1;
					long sum = (long)p.GetQuestFlag(ss.d1) + (long)step;
					if (sum < 0) newVal = 0;
					else if (sum > int.MaxValue) newVal = int.MaxValue;
					else newVal = (int)sum;
				}
			}
			else if (ss.d2 == 3)
			{
				int curVal = p.GetQuestFlag(ss.d1);
				if (ss.d3 >= 1 && ss.d3 <= 30)
				{
					int mask = 1 << (ss.d3 - 1);
					int bitVal = ((short)ss.d4) >> 8;
					newVal = (bitVal != 0) ? (curVal | mask) : (curVal & ~mask);
				}
				else
				{
					newVal = curVal;
				}
			}
			else
			{
				newVal = (ss.d3 > 0) ? ss.d3 : 1;
			}
			prevVal = p.GetQuestFlag(ss.d1);
			if (prevVal != newVal)
			{
				ushort cpMap = (p.CurMap != null && p.CurMap.MapID > 0 && p.CurMap.MapID <= ushort.MaxValue) ? (ushort)p.CurMap.MapID : (ushort)0;
				RecordCheckpointIfNeeded(p, cpMap, string.Format("{0} flag={1}", logPrefix, ss.d1));
			}
			p.SetQuestFlag(ss.d1, newVal);
			if (cGlobal.gCharacterDataBase != null && p.CharID > 0)
			{
				try { cGlobal.gCharacterDataBase.SaveQuestFlag(p.CharID, ss.d1, newVal); }
				catch (Exception dbEx) { Log("SaveQuestFlag error: " + dbEx.Message); }
			}
			Log(string.Format("{0} char={1} flag={2} d2={3} d4={4} -> val={5}", logPrefix, p.CharID, ss.d1, ss.d2, ss.d4, newVal));
		}

		private static bool HasSinglePetAnywhere(Player p, ushort npcId)
		{
			if (p == null || npcId == 0) return false;
			if (p.HasPet(npcId)) return true;
			if (p.Tent != null && p.Tent.HasStoredPet(npcId)) return true;
			if (p.CharID > 0 && Wonderland_Private_Server.ActionCodes.AC31.HasStoredPet(p.CharID, npcId)) return true;
			return false;
		}

		internal static bool OwnsPetAnywhere(Player p, ushort npcId)
		{
			if (p == null || npcId == 0) return false;
			if (HasSinglePetAnywhere(p, npcId)) return true;
			ushort rebornNpcId;
			if (PetHelper.TryGetClassicRebornNpcId(npcId, out rebornNpcId) && rebornNpcId > 0)
			{
				if (HasSinglePetAnywhere(p, rebornNpcId)) return true;
			}
			return false;
		}

		internal static bool ApplyCompanionAction(Player p, ushort mapId, EvSubSub ss, string logPrefix)
		{
			if (p == null || ss == null) return false;
			if ((ss.d1 == 1 || ss.d1 == 3) && ss.d2 > 0)
			{
				if (!OwnsPetAnywhere(p, ss.d2) && p.FreePetSlots > 0)
				{
					RecordCheckpointIfNeeded(p, mapId, string.Format("{0}Join npc={1}", logPrefix, ss.d2));
					// Official WLO: story/quest companions join at their Npc.dat starting level (e.g. Loka Lv.12, Niss Lv.10, Fred Lv.79)
					PetData pet = PetHelper.CreateByNpcId(ss.d2);
					if (pet != null && p.AddPet(pet, true))
					{
						if (p.ActivePetSlot == 0)
						{
							p.SetActivePet(pet.Slot, true);
						}
						Log(string.Format("{0}Join map={1} d1={2} npc={3} slot={4}", logPrefix, mapId, ss.d1, ss.d2, pet.Slot));
						return true;
					}
				}
				return false;
			}
			if ((ss.d1 == 2 || ss.d1 == 4) && ss.d2 > 0)
			{
				PetData leavingPet = p.GetPetByNpcId(ss.d2);
				if (leavingPet != null)
				{
					RecordCheckpointIfNeeded(p, mapId, string.Format("{0}Leave npc={1}", logPrefix, ss.d2));
				}
				byte leavingSlot = (leavingPet != null) ? leavingPet.Slot : (byte)0;
				bool removed = p.RemovePetByNpcId(ss.d2, true);
				if (removed && leavingPet != null)
				{
					RecordRemovedPetInCheckpoint(p.CharID, leavingPet);
				}
				Log(string.Format("{0}Leave map={1} d1={2} npc={3} slot={4} ok={5}", logPrefix, mapId, ss.d1, ss.d2, leavingSlot, removed));
				return removed;
			}
			if (ss.d1 == 5 && ss.d2 > 0)
			{
				int delta = ((short)ss.d4) >> 8;
				if (delta == 0) delta = 1;
				p.AdjustPetAmity(ss.d2, delta);
				Log(string.Format("{0}Amity map={1} npc={2} delta={3}", logPrefix, mapId, ss.d2, delta));
				return false;
			}
			Log(string.Format("{0}Other dp=3 d1={1} d2={2} d3={3} d4={4}", logPrefix, ss.d1, ss.d2, ss.d3, ss.d4));
			return false;
		}

		internal static void ApplyItemGrantOrTakeAction(Player p, ushort mapId, EvSubSub ss, string logPrefix)
		{
			if (p == null || ss == null || p.Inv == null) return;
			int delta = ((short)ss.d4) >> 8;
			if (ss.d2 == 1 && delta == 0) delta = 1;
			if (delta > 0 && ss.d3 > 0)
			{
				RecordCheckpointIfNeeded(p, mapId, string.Format("{0}Give item={1}", logPrefix, ss.d3));
				byte qty = (byte)Math.Min(255, delta);
				int added = p.Inv.AddItem(ss.d3, qty);
				if (added > 0)
				{
					MarkPlayerDirty(p);
					RecordQuestItemDelta(p.CharID, ss.d3, added);
				}
				if (added < qty)
				{
					Log(string.Format("[WARN] {0}Give partial/failed char={1} map={2} d2={3} item={4} qty={5} added={6}",
						logPrefix, p.CharID, mapId, ss.d2, ss.d3, qty, added));
				}
				Log(string.Format("{0}Give char={1} map={2} d2={3} item={4} qty={5} added={6}",
					logPrefix, p.CharID, mapId, ss.d2, ss.d3, qty, added));
			}
			else if (delta < 0 && ss.d3 > 0)
			{
				RecordCheckpointIfNeeded(p, mapId, string.Format("{0}Take item={1}", logPrefix, ss.d3));
				int take = -delta;
				RemoveInventoryItem(p, ss.d3, take);
				RecordQuestItemDelta(p.CharID, ss.d3, -take);
				MarkPlayerDirty(p);
				Log(string.Format("{0}Take char={1} map={2} d2={3} item={4} qty={5}",
					logPrefix, p.CharID, mapId, ss.d2, ss.d3, take));
			}
		}

		internal static bool ApplyDisguiseAction(Player p, ushort mapId, ushort clickId, EvSubSub ss, string logPrefix)
		{
			if (p == null || ss == null) return false;
			bool mutated = false;
			if (ss.d1 == 2 && ss.d2 > 0)
			{
				p.SetTransformNpc(ss.d2, true);
				mutated = true;
				NpcInfo disqNpc = NpcDatLoader.Get(ss.d2);
				string disqName = (disqNpc != null && !string.IsNullOrEmpty(disqNpc.Name)) ? disqNpc.Name : ss.d2.ToString();
				SendQuestChatNotice(p, string.Format("[任務] 外觀變身為：{0}（輸入 :解除變身 可隨時還原）", disqName));
			}
			else if (ss.d1 == 3)
			{
				p.SetTransformNpc(0, true);
				mutated = true;
				SendQuestChatNotice(p, "[任務] 已解除外觀變身。");
			}
			Log(string.Format("{0} dp=12 char={1} map={2} click={3} d1={4} d2={5} d3={6} d4={7}",
				logPrefix, p.CharID, mapId, clickId, ss.d1, ss.d2, ss.d3, ss.d4));
			return mutated;
		}

		internal static bool ApplyDungeonVarAction(Player p, ushort mapId, EvSubSub ss, ushort clickId)
		{
			if (p == null || ss == null) return false;
			// Verified across 1,107 eve.Emg maps (935 entries): d1=varId, d2=1(inc)/2(reset)/3(set), d4=step<<8
			int varId = (int)ss.d1;
			if (ss.d2 == 1)
			{
				int step = ((short)ss.d4) >> 8;
				if (step == 0) step = 1;
				int nextVal = IncrementDungeonVar(p.CharID, mapId, varId, step);
				Log(string.Format("DungeonVar inc char={0} map={1} var={2} step={3} -> {4}", p.CharID, mapId, varId, step, nextVal));
				return true;
			}
			if (ss.d2 == 2)
			{
				SetDungeonVar(p.CharID, mapId, varId, 0);
				Log(string.Format("DungeonVar reset char={0} map={1} var={2} -> 0", p.CharID, mapId, varId));
				return true;
			}
			if (ss.d2 == 3)
			{
				int d4Val = ((short)ss.d4) >> 8;
				int setVal = (ss.d3 > 0) ? (int)ss.d3 : (d4Val != 0 ? d4Val : 1);
				SetDungeonVar(p.CharID, mapId, varId, setVal);
				Log(string.Format("DungeonVar set char={0} map={1} var={2} val={3}", p.CharID, mapId, varId, setVal));
				return true;
			}
			Log(string.Format("DungeonVar unknown sub dp=17 d1={0} map={1} click={2} d2={3} d3={4} d4={5} dw1={6}",
				ss.d1, mapId, clickId, ss.d2, ss.d3, ss.d4, ss.dw1));
			return false;
		}

		private static bool IsBranchPurelyNonInteractive(EvBranch branch)
		{
			if (branch == null || branch.Actions == null || branch.Actions.Count == 0)
			{
				return false;
			}
			for (int i = 0; i < branch.Actions.Count; i++)
			{
				EvSubSub ss = branch.Actions[i];
				if (ss == null) continue;
				if (ss.dialogPtr == 4 || ss.dialogPtr == 6 || ss.dialogPtr == 7 || ss.dialogPtr == 8 || ss.dialogPtr == 9)
				{
					return false;
				}
				if (ss.dialogPtr == 1 && (ss.d1 == 2 || ss.d1 == 4))
				{
					return false;
				}
				if (ss.dialogPtr == 2 && (ss.d2 == 1 || ss.d2 == 6 || ss.d2 == 9 || ss.d2 == 10))
				{
					return false;
				}
				if (ss.dialogPtr == 10 && ss.d1 == 2)
				{
					return false;
				}
			}
			return true;
		}

		private static bool IsSameEventQuestStepContinuation(Player p, EvBranch prevBranch, EvBranch nextBranch)
		{
			if (p == null || prevBranch == null || prevBranch.Actions == null || nextBranch == null || nextBranch.Conditions == null)
			{
				return false;
			}
			HashSet<ushort> mutatedEvenFlags = new HashSet<ushort>();
			HashSet<ushort> closedOrCompletedEvenFlags = new HashSet<ushort>();
			for (int i = 0; i < prevBranch.Actions.Count; i++)
			{
				EvSubSub act = prevBranch.Actions[i];
				if (act == null || act.dialogPtr != 5) continue;
				if (act.d2 == 1 && (act.d1 % 2 == 0))
				{
					mutatedEvenFlags.Add(act.d1);
				}
				else if (act.d2 == 2 && (act.d1 % 2 == 0))
				{
					closedOrCompletedEvenFlags.Add(act.d1);
				}
				else if (act.d2 == 1 && (act.d1 % 2 == 1) && act.d4 != 0 && act.d1 > 0)
				{
					closedOrCompletedEvenFlags.Add((ushort)(act.d1 - 1));
				}
			}
			if (mutatedEvenFlags.Count == 0)
			{
				return false;
			}
			bool nextHasItemCond = false;
			for (int i = 0; i < nextBranch.Conditions.Count; i++)
			{
				EvSub cond = nextBranch.Conditions[i];
				if (cond != null && cond.words != null && cond.words.Length >= 2 && cond.words[0] == 1 && cond.words[1] == 1)
				{
					nextHasItemCond = true;
					break;
				}
			}
			foreach (ushort flagId in mutatedEvenFlags)
			{
				if (closedOrCompletedEvenFlags.Contains(flagId)) continue;
				int curVal = p.GetQuestFlag(flagId);
				if (curVal <= 0) continue;
				if (curVal == 1 && nextHasItemCond) continue;
				for (int i = 0; i < nextBranch.Conditions.Count; i++)
				{
					EvSub cond = nextBranch.Conditions[i];
					if (cond == null || cond.words == null || cond.words.Length < 4) continue;
					ushort[] w = cond.words;
					if (w[0] == flagId && w[1] == 1 && (w[3] & 0xFF) == 5 && ((w[3] >> 8) & 0xFF) == curVal)
					{
						return true;
					}
				}
			}
			return false;
		}

		private static bool EnsureEventLockBeforeInteractive(Player p, EventSession session, int rollbackIndex)
		{
			if (p == null || session == null || session.EventLockSent)
			{
				return false;
			}
			session.ActionIndex = (rollbackIndex >= 0) ? rollbackIndex : Math.Max(0, session.ActionIndex - 1);
			session.EventLockSent = true;
			session.SetWaitState(QuestWaitState.LockAck);
			session.ShowedInteraction = true;
			p.Send(Tools.FromFormat("bb", 20, 7));
			AC32._lastDialog[p.CharID] = DateTime.Now;
			Log(string.Format("EventLockSent char={0} map={1} click={2} actionIdx={3}",
				p.CharID, session.MapId, session.ClickId, session.ActionIndex));
			return true;
		}

		private static void AdvanceSession(Player p, EventSession session)
		{
			if (p == null) return;
			if (session == null || session.ActiveBranch == null || session.ActiveBranch.Actions == null)
			{
				SafeUnlockDialog(p);
				return;
			}

			try
			{
			if (session.ActionIndex < 0) session.ActionIndex = 0;
			List<EvSubSub> actions = session.ActiveBranch.Actions;
			if (p.Inv != null && session.ActionIndex < actions.Count)
			{
				Dictionary<ushort, int> pendingRewards = CollectPendingRewardItems(p, session.MapId, actions, session.ActionIndex);
				if (pendingRewards.Count > 0 && !p.Inv.CanAddBatch(pendingRewards))
				{
					Log(string.Format("[WARN] RewardBagFull char={0} map={1} click={2} rewardTypes={3} -> abort before side effects",
						p.CharID, session.MapId, session.ClickId, pendingRewards.Count));
					SendQuestChatNotice(p, "[任務] 背包空間不足，請先清理背包後再領取任務獎勵！");
					SafeUnlockDialog(p);
					return;
				}
				if (HasRandomPoolRewardInSegment(session.MapId, actions, session.ActionIndex) && p.Inv.FindFirstEmptySlot() == 0)
				{
					Log(string.Format("[WARN] RandomPoolBagFull char={0} map={1} click={2} -> abort before side effects",
						p.CharID, session.MapId, session.ClickId));
					SendQuestChatNotice(p, "[任務] 背包空間不足，請先清出至少 1 格後再試！");
					SafeUnlockDialog(p);
					return;
				}
			}
			while (session.ActionIndex < actions.Count)
			{
				int actionStartIndex = session.ActionIndex;
				EvSubSub ss = actions[session.ActionIndex];
				session.ActionIndex++;
				if (ss == null) continue;

				ushort actionGroupId = (ushort)((ss.dw1 >> 24) & 0xFFu);
				if (actionGroupId > 0)
				{
					EvActionGroup actionGroup = EveEventLoader.GetActionGroup(session.MapId, actionGroupId);
					if (actionGroup != null && actionGroup.Mode == 3)
					{
						List<EvSubSub> groupRun = new List<EvSubSub>();
						groupRun.Add(ss);
						while (session.ActionIndex < actions.Count)
						{
							EvSubSub nextAct = actions[session.ActionIndex];
							if (nextAct == null)
							{
								session.ActionIndex++;
								continue;
							}
							ushort nextGid = (ushort)((nextAct.dw1 >> 24) & 0xFFu);
							if (nextGid == actionGroupId)
							{
								groupRun.Add(nextAct);
								session.ActionIndex++;
							}
							else
							{
								break;
							}
						}
						ss = PickWeightedRandomAction(groupRun, actionGroup);
						if (ss == null) continue;
						Log(string.Format("ActionGroupWeightedPick char={0} map={1} click={2} gid={3} pool={4} chosenSubSub={5}",
							p.CharID, session.MapId, session.ClickId, actionGroupId, groupRun.Count, ss.subsubIndex));
					}
				}

				if (ss.dialogPtr == 5)
				{
					int prevVal;
					int newVal;
					ApplyQuestFlagAction(p, ss, "Flag", out prevVal, out newVal);
					session.MutatedState = true;
					RecordUnlockIfNeeded(p, session);
					if (prevVal == 0 && newVal > 0 && p.Inv != null)
					{
						byte bonusStars = GetSupplementalStarReward(ss.d1);
						if (bonusStars > 0 && !BranchGrantsItem(actions, 30025))
						{
							int addedStars = p.Inv.AddItem(30025, bonusStars);
							if (addedStars > 0) MarkPlayerDirty(p);
							if (addedStars < bonusStars)
							{
								Log(string.Format("[WARN] BonusStar partial/failed char={0} flag={1} qty={2} added={3}", p.CharID, ss.d1, bonusStars, addedStars));
							}
							Log(string.Format("BonusStar char={0} flag={1} qty={2} added={3}", p.CharID, ss.d1, bonusStars, addedStars));
						}
					}
					continue;
				}

				if (ss.dialogPtr == 1 && ss.d1 == 1)
				{
					if (ss.d2 == 1 || ss.d2 == 7)
					{
						ApplyItemGrantOrTakeAction(p, session.MapId, ss, "QuestItem");
						int deltaCheck = ((short)ss.d4) >> 8;
						if (ss.d2 == 1 && deltaCheck == 0) deltaCheck = 1;
						if (deltaCheck > 0 && ss.d3 > 0 && p.Inv != null)
						{
							session.MutatedState = true;
							RecordUnlockIfNeeded(p, session);
						}
					}
					else if (ss.d2 == 2)
					{
						int val = DecodeSigned24(ss.d4, ss.dw1);
						if (val > 0)
						{
							p.AddGold(val);
							p.SendGold();
							MarkPlayerDirty(p);
							session.MutatedState = true;
						}
						else if (val < 0)
						{
							long take = -(long)val;
							if ((long)p.Gold <= take)
							{
								p.SetGold(0);
							}
							else
							{
								p.TakeGold((int)take);
							}
							p.SendGold();
							MarkPlayerDirty(p);
							session.MutatedState = true;
						}
						Log(string.Format("QuestGold char={0} map={1} click={2} delta={3} gold={4}",
							p.CharID, session.MapId, session.ClickId, val, p.Gold));
					}
					else if (ss.d2 == 5)
					{
						int exp = DecodeSigned24(ss.d4, ss.dw1);
						if (exp > 0)
						{
							byte beforeLv = p.Level;
							long beforeExp = p.TotalExp;
							p.GainExpAndSync((long)exp);
							if (p.Level > beforeLv || p.TotalExp > beforeExp)
							{
								session.MutatedState = true;
								RecordUnlockIfNeeded(p, session);
								SendQuestChatNotice(p, string.Format("[任務] 獲得經驗值 {0}！", exp));
								if (Player.OnPlayerDirty != null && p.CharID > 0)
								{
									try { Player.OnPlayerDirty(p.CharID, p); } catch { }
								}
							}
						}
						Log(string.Format("QuestExp char={0} map={1} click={2} exp={3} lv={4}",
							p.CharID, session.MapId, session.ClickId, exp, p.Level));
					}
					else if (ss.d2 == 6)
					{
						int tier = Math.Max(1, ((short)ss.d4) >> 8);
						ushort matchingSkillId;
						ushort[] pool = ResolveGatherPool(ss.d3, tier, out matchingSkillId);
						if (pool == null || pool.Length == 0)
						{
							Log(string.Format("GatherNodeGrantSkip char={0} map={1} click={2} resType={3} tier={4}",
								p.CharID, session.MapId, session.ClickId, ss.d3, tier));
							continue;
						}
						ushort itemId;
						int baseQty;
						lock (_gatherRng)
						{
							itemId = pool[_gatherRng.Next(pool.Length)];
							baseQty = _gatherRng.Next(1, 3);
						}
						int qty = baseQty;
						bool hasLifeSkill = (matchingSkillId > 0 && p.HasSkill(matchingSkillId));
						if (hasLifeSkill)
						{
							int skillLv = p.GetSkillLevel(matchingSkillId);
							int bonus = Math.Min(3, 1 + skillLv / 4);
							qty = Math.Min(5, qty + bonus);
						}
						Dictionary<ushort, int> checkReq = new Dictionary<ushort, int>();
						checkReq[itemId] = qty;
						if (p.Inv == null || !p.Inv.CanAddBatch(checkReq))
						{
							SendQuestChatNotice(p, "[採集] 背包空間不足！");
							Log(string.Format("GatherBagFull char={0} map={1} click={2} item={3} qty={4}",
								p.CharID, session.MapId, session.ClickId, itemId, qty));
							SafeUnlockDialog(p);
							return;
						}
						int added = p.Inv.AddItem(itemId, (byte)qty);
						if (added > 0)
						{
							session.MutatedState = true;
							RecordUnlockIfNeeded(p, session);
							if (hasLifeSkill)
							{
								ushort unlockedSkillId;
								p.AddSkillExp(matchingSkillId, (uint)(10 * added), SkillDatLoader.CumulativeExpForLevel, ResolveGatherSkillMaxLevel, SkillDatLoader.GetUpgradeSkill, out unlockedSkillId);
							}
							ItemPriceInfo gInfo = ItemDatLoader.Get(itemId);
							string gName = (gInfo != null && !string.IsNullOrEmpty(gInfo.Name)) ? gInfo.Name : itemId.ToString();
							SendQuestChatNotice(p, string.Format("[採集] 獲得 {0} x{1}！", gName, added));
							if (Player.OnPlayerDirty != null && p.CharID > 0)
							{
								try { Player.OnPlayerDirty(p.CharID, p); } catch { }
							}
						}
						Log(string.Format("GatherNodeGrant char={0} map={1} click={2} resType={3} tier={4} item={5} qty={6} added={7}",
							p.CharID, session.MapId, session.ClickId, ss.d3, tier, itemId, qty, added));
					}
					else
					{
						Log(string.Format("QuestActionDp1D1Skip char={0} map={1} click={2} d2={3} d3={4} d4={5} dw1={6}",
							p.CharID, session.MapId, session.ClickId, ss.d2, ss.d3, ss.d4, ss.dw1));
					}
					continue;
				}

				if (ss.dialogPtr == 1 && ss.d1 == 4)
				{
					if (ss.d2 > 0)
					{
						SendPacket menuPkt = (session.Event != null) ? AC20.BuildDialog(session.Event, ss) : null;
						if (menuPkt == null)
						{
							Log(string.Format("PlayerMenuSkip (null pkt/event) map={0} click={1} group={2}", session.MapId, session.ClickId, ss.d2));
							continue;
						}
						if (EnsureEventLockBeforeInteractive(p, session, actionStartIndex))
						{
							return;
						}
						UpdateShopTracking(p, session.MapId, ss.d2);
						p.Send(menuPkt);
						AC32._lastDialog[p.CharID] = DateTime.Now;
						if (IsBuyStoreGroup(session.MapId, ss.d2))
						{
							ClearSession(p.CharID);
						}
						else
						{
							session.SetWaitState(QuestWaitState.Menu, ss.d2);
						}
						session.ShowedInteraction = true;
						Log(string.Format("PlayerMenu map={0} click={1} group={2}", session.MapId, session.ClickId, ss.d2));
						return;
					}
					p.RestoreFullHpSpAndSync(false);
					Log(string.Format("FullHeal char={0}", p.CharID));
					continue;
				}

				if (ss.dialogPtr == 1 && ss.d1 == 5)
				{
					ushort recMap = (p.CurMap != null && !(p.CurMap is Tent) && p.CurMap.MapID > 0 && p.CurMap.MapID <= ushort.MaxValue)
						? (ushort)p.CurMap.MapID
						: session.MapId;
					if (recMap > 0)
					{
						p.SetRecordPoint(recMap, p.CurX, p.CurY);
						session.MutatedState = true;
						if (cGlobal.gCharacterDataBase != null && p.CharID > 0)
						{
							try { cGlobal.gCharacterDataBase.UpdateRecordPoint(p.CharID, recMap, p.CurX, p.CurY); }
							catch (Exception dbEx) { Log("UpdateRecordPoint error: " + dbEx.Message); }
						}
						if (Player.OnPlayerDirty != null && p.CharID > 0)
						{
							try { Player.OnPlayerDirty(p.CharID, p); } catch { }
						}
						Log(string.Format("SetRecordPoint char={0} map={1} x={2} y={3}", p.CharID, recMap, p.CurX, p.CurY));
					}
					else
					{
						Log(string.Format("SetRecordPointSkip char={0} map=0", p.CharID));
					}
					continue;
				}

				if (ss.dialogPtr == 1 && ss.d1 == 8)
				{
					if (ss.d2 == 1 && ss.d3 > 0)
					{
						List<ushort> lotteryPool = new List<ushort>();
						lotteryPool.Add(ss.d3);
						while (session.ActionIndex < actions.Count)
						{
							EvSubSub next = actions[session.ActionIndex];
							if (next == null)
							{
								session.ActionIndex++;
								continue;
							}
							if (next.dialogPtr == 1 && next.d1 == 8 && next.d2 == 1 && next.d3 > 0)
							{
								lotteryPool.Add(next.d3);
								session.ActionIndex++;
							}
							else
							{
								break;
							}
						}
						ushort chosenId;
						lock (_gatherRng)
						{
							chosenId = lotteryPool[_gatherRng.Next(lotteryPool.Count)];
						}
						Dictionary<ushort, int> checkLot = new Dictionary<ushort, int>();
						checkLot[chosenId] = 1;
						if (p.Inv == null || !p.Inv.CanAddBatch(checkLot))
						{
							SendQuestChatNotice(p, "[摸彩] 背包空間不足，請先清出至少 1 格再抽獎！");
							Log(string.Format("ShrineLotteryBagFull char={0} map={1} click={2} poolCount={3} chosen={4}",
								p.CharID, session.MapId, session.ClickId, lotteryPool.Count, chosenId));
							SafeUnlockDialog(p);
							return;
						}
						int added = p.Inv.AddItem(chosenId, 1);
						if (added > 0)
						{
							session.MutatedState = true;
							RecordUnlockIfNeeded(p, session);
							ItemPriceInfo lotInfo = ItemDatLoader.Get(chosenId);
							string lotName = (lotInfo != null && !string.IsNullOrEmpty(lotInfo.Name)) ? lotInfo.Name : chosenId.ToString();
							SendQuestChatNotice(p, string.Format("[摸彩] 恭喜抽中：{0}！", lotName));
							if (Player.OnPlayerDirty != null && p.CharID > 0)
							{
								try { Player.OnPlayerDirty(p.CharID, p); } catch { }
							}
						}
						Log(string.Format("ShrineLottery char={0} map={1} click={2} poolCount={3} chosen={4} added={5}",
							p.CharID, session.MapId, session.ClickId, lotteryPool.Count, chosenId, added));
					}
					else if (ss.d2 == 2)
					{
						int val = (ss.d4 >> 8) & 0xFF;
						SetPlayerTempVar(p.CharID, val);
						session.MutatedState = true;
						Log(string.Format("PlayerTempVar char={0} map={1} click={2} val={3}",
							p.CharID, session.MapId, session.ClickId, val));
					}
					else
					{
						Log(string.Format("QuestActionDp1D8Skip char={0} map={1} click={2} d2={3} d3={4} d4={5}",
							p.CharID, session.MapId, session.ClickId, ss.d2, ss.d3, ss.d4));
					}
					continue;
				}

				if (ss.dialogPtr == 1 && (ss.d1 == 10 || ss.d1 == 11) && ss.d2 > 0 && p.Inv != null)
				{
					int qty = ((short)ss.d4) >> 8;
					if (qty <= 0) qty = 1;
					qty = Math.Min(255, qty);
					RecordCheckpointIfNeeded(p, session.MapId, string.Format("GiveEquip item={0}", ss.d2));
					int added = p.Inv.AddItem(ss.d2, (byte)qty);
					if (added > 0)
					{
						session.MutatedState = true;
						MarkPlayerDirty(p);
						RecordQuestItemDelta(p.CharID, ss.d2, added);
					}
					if (added < qty)
					{
						Log(string.Format("[WARN] GiveEquip partial/failed char={0} d1={1} item={2} qty={3} added={4}", p.CharID, ss.d1, ss.d2, qty, added));
					}
					RecordUnlockIfNeeded(p, session);
					Log(string.Format("GiveEquip char={0} d1={1} item={2} qty={3} added={4}", p.CharID, ss.d1, ss.d2, qty, added));
					continue;
				}

				if (ss.dialogPtr == 1 && ss.d1 == 3)
				{
					GameMap gm = p.CurMap as GameMap;
					WarpData eveWarp = EveWarpLoader.GetWarp(session.MapId, ss.d2);
					bool hasDirectPortal = (gm != null && ss.d2 <= 255 && gm.HasPortal((byte)ss.d2));
					if (gm != null && (eveWarp != null || hasDirectPortal))
					{
						int resumeIdx = session.ActionIndex;
						while (resumeIdx < actions.Count)
						{
							EvSubSub nextAct = actions[resumeIdx];
							if (nextAct == null || (nextAct.dialogPtr == 1 && nextAct.d1 == 3))
							{
								resumeIdx++;
								continue;
							}
							break;
						}
						bool hasPostWarpActions = (resumeIdx < actions.Count);
						byte pid = (ss.d2 <= 255) ? (byte)ss.d2 : (byte)0;

						if (hasPostWarpActions)
						{
							ushort dstMap = (eveWarp != null && eveWarp.DstMap > 0) ? eveWarp.DstMap : session.MapId;
							session.MapId = dstMap;
							session.ActionIndex = resumeIdx;
							session.EventLockSent = true;
							session.ShowedInteraction = true;
							session.SetWaitState(QuestWaitState.WarpResume);
							bool warped = (eveWarp != null)
								? gm.Teleport(TeleportType.CmD, p, pid, eveWarp)
								: gm.Teleport(TeleportType.Regular, p, pid, null);
							if (warped)
							{
								AC23._lastTeleport[p.CharID] = DateTime.Now;
								if (p.CurMap != null && p.CurMap.MapID > 0 && p.CurMap.MapID <= ushort.MaxValue)
								{
									session.MapId = (ushort)p.CurMap.MapID;
								}
							}
							else
							{
								session.ClearWaitState();
								ClearSession(p.CharID);
								p.Send(Tools.FromFormat("bb", 20, 8));
							}
							Log(string.Format("QuestWarp(Resume) map={0} portal={1} dst={2} resumeIdx={3} ok={4}",
								session.MapId, ss.d2, eveWarp != null ? eveWarp.DstMap : (ushort)0, resumeIdx, warped));
							return;
						}

						p.Send(Tools.FromFormat("bb", 20, 8));
						AC32._lastDialog[p.CharID] = DateTime.Now;
						bool warpedSimple = (eveWarp != null)
							? gm.Teleport(TeleportType.CmD, p, pid, eveWarp)
							: gm.Teleport(TeleportType.Regular, p, pid, null);
						if (warpedSimple)
						{
							AC23._lastTeleport[p.CharID] = DateTime.Now;
						}
						Log(string.Format("QuestWarp map={0} portal={1} dst={2} ok={3}",
							session.MapId, ss.d2, eveWarp != null ? eveWarp.DstMap : (ushort)0, warpedSimple));
						session.ShowedInteraction = true;
						ClearSession(p.CharID);
						return;
					}
					Log(string.Format("WarpSkip map={0} portal={1}", session.MapId, ss.d2));
					continue;
				}

				if (ss.dialogPtr == 4)
				{
					session.SetWaitState(QuestWaitState.Battle);
					session.ShowedInteraction = true;
					session.BattleGroupId = ss.d2;
					session.BattleFlags = 0u;
					session.BattleAllies = null;
					session.BattleNoFlee = false;
					session.BattleMustLose = false;
					session.BattleIsBoss = false;
					EvBattleGroupEx bgEx = (ss.d2 > 0) ? EveEventLoader.GetBattleGroupEx(session.MapId, ss.d2) : null;
					if (bgEx != null)
					{
						session.BattleFlags = bgEx.Flags;
						session.BattleNoFlee = bgEx.NoFlee;
						session.BattleMustLose = bgEx.MustLose;
						session.BattleIsBoss = bgEx.IsBossFlag;
						if (bgEx.Allies != null && bgEx.Allies.Count > 0)
						{
							session.BattleAllies = new List<EvBattleAlly>(bgEx.Allies);
						}
					}
					session.UpdatedAt = DateTime.Now;
					int allyCount = (session.BattleAllies != null) ? session.BattleAllies.Count : 0;
					Log(string.Format("StartBattle map={0} click={1} npc={2} grp={3} flags=0x{4:X8} allies={5} noFlee={6} mustLose={7} boss={8}",
						session.MapId, session.ClickId, session.Npc != null ? session.Npc.npcId : (ushort)0,
						ss.d2, session.BattleFlags, allyCount, session.BattleNoFlee, session.BattleMustLose, session.BattleIsBoss));
					AC20.StartEventBattle(p, session.MapId, session.Npc, ss.d2, OnBattleResult);
					if (!BattleManager.IsInBattle(p.CharID))
					{
						Log(string.Format("StartBattle failed to enter battle char={0} map={1} click={2} -> 20,8", p.CharID, session.MapId, session.ClickId));
						SafeUnlockDialog(p);
					}
					return;
				}

				if (ss.dialogPtr == 7)
				{
					if (ss.d1 == 13)
					{
						List<Wonderland_Private_Server.ActionCodes.AC80.PointShopItem> pointItems =
							new List<Wonderland_Private_Server.ActionCodes.AC80.PointShopItem>();
						if (ss.d2 == 1 && ss.d3 > 0)
						{
							pointItems.Add(new Wonderland_Private_Server.ActionCodes.AC80.PointShopItem(ss.d3, (uint)(ss.d4 >> 8), 0));
						}
						bool foundOpen = (ss.d2 == 2);
						while (!foundOpen && session.ActionIndex < actions.Count)
						{
							EvSubSub next = actions[session.ActionIndex];
							if (next == null)
							{
								session.ActionIndex++;
								continue;
							}
							if (next.dialogPtr == 7 && next.d1 == 13)
							{
								session.ActionIndex++;
								if (next.d2 == 1 && next.d3 > 0)
								{
									pointItems.Add(new Wonderland_Private_Server.ActionCodes.AC80.PointShopItem(next.d3, (uint)(next.d4 >> 8), 0));
								}
								else if (next.d2 == 2)
								{
									foundOpen = true;
									break;
								}
							}
							else
							{
								break;
							}
						}
						session.ShowedInteraction = true;
						ClearSession(p.CharID);
						Wonderland_Private_Server.ActionCodes.AC80.SendPointShopOpen(p, pointItems);
						AC32._lastDialog[p.CharID] = DateTime.Now;
						return;
					}
					session.ShowedInteraction = true;
					ClearSession(p.CharID);
					AC20.OpenShop(p, ss);
					AC32._lastDialog[p.CharID] = DateTime.Now;
					return;
				}

				if (ss.dialogPtr == 2 && ss.d2 == 6 && ss.d3 > 0)
				{
					SendPacket menuPkt = (session.Event != null) ? AC20.BuildDialog(session.Event, ss) : null;
					if (menuPkt == null)
					{
						Log(string.Format("NpcMenuSkip (null pkt/event) map={0} click={1} group={2}", session.MapId, session.ClickId, ss.d3));
						continue;
					}
					if (EnsureEventLockBeforeInteractive(p, session, actionStartIndex))
					{
						return;
					}
					UpdateShopTracking(p, session.MapId, ss.d3);
					p.Send(menuPkt);
					AC32._lastDialog[p.CharID] = DateTime.Now;
					if (IsBuyStoreGroup(session.MapId, ss.d3))
					{
						ClearSession(p.CharID);
					}
					else
					{
						session.SetWaitState(QuestWaitState.Menu, ss.d3);
					}
					session.ShowedInteraction = true;
					return;
				}

				if (ss.dialogPtr == 3)
				{
					if (ApplyCompanionAction(p, session.MapId, ss, "Companion"))
					{
						session.MutatedState = true;
					}
					continue;
				}

				if (ss.dialogPtr == 10)
				{
					if (ss.d1 == 1)
					{
						// Verified across all 67 eve.Emg occurrences (100% followed by cutscene/flag/warp actions, e.g. 12052 ev=6 SUB#12):
						// cutscene/event transition cue (NOT warehouse open; warehouse uses OpenShop d1=9). Continue to following actions.
						Log(string.Format("CutsceneCue dp=10 d1=1 char={0} map={1} click={2} d2={3}",
							p.CharID, session.MapId, session.ClickId, ss.d2));
						continue;
					}
					if (ss.d1 == 6)
					{
						Log(string.Format("DungeonExit dp=10 d1=6 char={0} map={1} click={2} d2={3}",
							p.CharID, session.MapId, session.ClickId, ss.d2));
						if (session.MapId >= 30000)
						{
							ClearDungeonVars(p.CharID);
						}
						GameMap exitGm = p.CurMap as GameMap;
						if (cGlobal.gWorld != null && exitGm != null)
						{
							WarpData wd = new WarpData();
							if (p.RecordMap != null && p.RecordMap.DstMap > 0)
							{
								wd.DstMap = p.RecordMap.DstMap;
								wd.DstX_Axis = (p.RecordMap.DstX_Axis > 0) ? p.RecordMap.DstX_Axis : (ushort)1000;
								wd.DstY_Axis = (p.RecordMap.DstY_Axis > 0) ? p.RecordMap.DstY_Axis : (ushort)1000;
							}
							else
							{
								wd.DstMap = 12000;
								wd.DstX_Axis = 1000;
								wd.DstY_Axis = 1000;
							}
							p.Send(Tools.FromFormat("bb", 20, 8));
							AC32._lastDialog[p.CharID] = DateTime.Now;
							bool warped = exitGm.Teleport(TeleportType.CmD, p, 0, wd);
							if (warped)
							{
								AC23._lastTeleport[p.CharID] = DateTime.Now;
							}
							session.ShowedInteraction = true;
							ClearSession(p.CharID);
							return;
						}
						continue;
					}
					Log(string.Format("QuestAction dp=10 d1={0} d2={1}", ss.d1, ss.d2));
					continue;
				}

				if (ss.dialogPtr == 14)
				{
					// Verified across 1,107 eve.Emg maps (60/60 = 100% Mark.dat): gather cooldown timer mark (NOT a skill)
					// High byte of d4 is an unsigned byte (e.g. 180 = 0xB4 -> 0xB400); do NOT sign-extend via (short).
					int rawMins = (ss.d4 >> 8) & 0xFF;
					if (ss.d1 > 0)
					{
						SetGatherCooldown(p.CharID, ss.d1, rawMins);
					}
					Log(string.Format("GatherCooldownMark char={0} map={1} click={2} mark={3} d2={4} mins={5}",
						p.CharID, session.MapId, session.ClickId, ss.d1, ss.d2, rawMins));
					continue;
				}

				if (ss.dialogPtr == 9)
				{
					if (ss.d1 >= 1 && ss.d1 <= 22)
					{
						byte eveMiniGameType = (byte)ss.d1;
						bool isQuestMiniGame = (ss.d1 >= 1 && ss.d1 <= 5) || HasMiniGameResultBranchForType(session.Branches, eveMiniGameType);
						byte clientMachineType = eveMiniGameType;
						if (ss.d1 == 13)
						{
							// Old eve.Emg password-lock / number-memory quests (7 events incl. map 11186 ev=2)
							// encode d1=13 (TLuckey coin-catching in this client) instead of 15 (TSport_MemoryGame).
							clientMachineType = 15;
						}
						else if (isQuestMiniGame && ss.d1 == 10)
						{
							// Old eve.Emg wish/elf/prayer quests (12450/12647/60011) encode d1=10 (Slot2 in this client)
							// instead of 13 (TLuckey coin-catching). Guarded by isQuestMiniGame so playground Slot2 keeps 10.
							clientMachineType = 13;
						}
						else if (isQuestMiniGame && ss.d1 == 14)
						{
							// Old eve.Emg barbarian defense quest (12120 ev=7) encodes d1=14 (playground machine)
							// instead of 2 (TSport_scotd). Guarded by isQuestMiniGame so playground keeps 14.
							clientMachineType = 2;
						}
						else if (session.MapId == 11094 && session.ClickId == 9 && ss.d1 == 12)
						{
							// Old eve.Emg on Map 11094 click=9 (ev=30) encodes d1=12 (slot machine)
							// instead of 16 (Flip-Card [0x008b4f9c]); redirect only this machine.
							clientMachineType = 16;
						}
						else if (session.MapId == 11094 && session.ClickId == 11 && ss.d1 == 15)
						{
							// Old eve.Emg on Map 11094 click=11 (ev=8, 3rd machine from left: Diamond Slot 2)
							// encodes d1=15 (number-memory minigame in this client) instead of 10 (Slot2 [0x008b4768]).
							clientMachineType = 10;
						}
						byte prevMachine = 0;
						bool closedPrev = false;
						if (p.CharID > 0 && AC57.HasActiveMiniGame(p.CharID, out prevMachine))
						{
							// FUN_007b07b0 checks singleton PTR_DAT_008bXXXX == 0 (e.g. case 6/22 share 0x008b4be0,
							// and switching machines without prior close leaves stale UI alive). Emit S->C 57,2
							// (FUN_007af538) first so the client releases the active mini-game singleton cleanly.
							AC71.ClearFlipCardSession(p.CharID);
							p.Send(Tools.FromFormat("bb", 57, 2));
							closedPrev = true;
						}
						if (clientMachineType == 1)
						{
							p.Send(Tools.FromFormat("bbbWbb", 57, 1, clientMachineType, ss.d2, (byte)ss.d3, (byte)ss.d4));
						}
						else
						{
							p.Send(Tools.FromFormat("bbbWb", 57, 1, clientMachineType, ss.d2, (byte)ss.d3));
						}
						if (p.CharID > 0)
						{
							AC57.TrackMiniGameOpen(p.CharID, clientMachineType);
						}
						ushort evId = (session.Event != null) ? session.Event.clickID : (ushort)0;
						if (isQuestMiniGame)
						{
							session.SetWaitState(QuestWaitState.MiniGame);
							session.MiniGameType = eveMiniGameType;
							session.MiniGameResult = -1;
							session.ShowedInteraction = true;
							AC32._lastDialog[p.CharID] = DateTime.Now;
							Log(string.Format(
								"OpenQuestMiniGame char={0} map={1} click={2} ev={3} eveType={4} clientType={5} param={6} flag={7} d4={8} closedPrev={9}",
								p.CharID, session.MapId, session.ClickId, evId, eveMiniGameType, clientMachineType, ss.d2, ss.d3, ss.d4,
								closedPrev ? prevMachine.ToString() : "0"));
							return;
						}
						session.ShowedInteraction = true;
						string openMsg = string.Format(
							"OpenMiniGame char={0} map={1} click={2} ev={3} type={4} param={5} flag={6} d4={7} closedPrev={8}",
							p.CharID, session.MapId, session.ClickId, evId, clientMachineType, ss.d2, ss.d3, ss.d4,
							closedPrev ? prevMachine.ToString() : "0");
						Log(openMsg);
						AC57.LogPlayground(openMsg);
						ClearSession(p.CharID);
						AC32._lastDialog[p.CharID] = DateTime.Now;
						return;
					}
					Log(string.Format("Skip dp=9 d1={0} d2={1} d3={2} d4={3} map={4} click={5}",
						ss.d1, ss.d2, ss.d3, ss.d4, session.MapId, session.ClickId));
					continue;
				}

				if (ss.dialogPtr == 2 && ss.d2 == 5)
				{
					byte propState = (byte)((ss.d4 >> 8) & 0xFF);
					ushort targetClick = (ss.d1 > 0) ? ss.d1 : session.ClickId;
					SetPropState(p, session.MapId, targetClick, propState);
					SendPropState(p, targetClick, propState);
					session.MutatedState = true;
					if (propState != 0)
					{
						RecordUnlockIfNeeded(p, session);
					}
					Log(string.Format("PropState map={0} click={1} state={2}", session.MapId, targetClick, propState));
					continue;
				}

				if (ss.dialogPtr == 2 && (ss.d2 == 2 || ss.d2 == 3) && ss.d1 > 0)
				{
					bool show = (ss.d2 == 3);
					ushort sec = (((short)ss.d4 >> 8) < 0 || ss.d3 == 0) ? (ushort)0xFFFF : ss.d3;
					SendPropVisibility(p, ss.d1, show, sec);
					Log(string.Format("PropVis map={0} click={1} show={2} sec={3}", session.MapId, ss.d1, show, sec));
					continue;
				}

				if (ss.dialogPtr == 2 && ss.d2 == 9)
				{
					if (ss.d1 > 0 && ss.d3 >= 1 && ss.d3 <= 3 && session.Event != null)
					{
						SendPacket movePkt = AC20.BuildDialog(session.Event, ss);
						if (movePkt != null)
						{
							if (EnsureEventLockBeforeInteractive(p, session, actionStartIndex))
							{
								return;
							}
							p.Send(movePkt);
							session.SetWaitState(QuestWaitState.Dialog);
							session.ShowedInteraction = true;
							AC32._lastDialog[p.CharID] = DateTime.Now;
							Log(string.Format("NpcCutsceneMove char={0} map={1} click={2} targetNpc={3} sub={4} wp={5}",
								p.CharID, session.MapId, session.ClickId, ss.d1, ss.d3, (ss.d4 >> 8) & 0xFF));
							return;
						}
					}
					Log(string.Format("NpcCutsceneMoveSkip char={0} map={1} click={2} d1={3} d3={4} d4={5}",
						p.CharID, session.MapId, session.ClickId, ss.d1, ss.d3, ss.d4));
					continue;
				}

				if (ss.dialogPtr == 2 && (ss.d2 == 4 || ss.d2 == 7 || ss.d2 == 8))
				{
					ApplyNpcVisualAction(p, session.MapId, ss, "NpcVisual");
					continue;
				}

				if (ss.dialogPtr == 2 && ss.d2 == 10)
				{
					bool validFace = (ss.d1 >= 1 && ss.d1 <= 255 && ss.d3 >= 1 && ss.d3 <= 3 && session.Event != null);
					if (validFace && ss.d3 == 2)
					{
						// Prevent client null-deref in FUN_006f9558 case 0xb when target NPC pointer is missing.
						validFace = (ss.dw2 >= 1 && ss.dw2 <= ushort.MaxValue && EveEventLoader.GetNpc(session.MapId, (ushort)ss.dw2) != null);
					}
					else if (validFace && ss.d3 == 3)
					{
						validFace = (ss.dw2 >= 1 && ss.dw2 <= 8);
					}
					if (validFace)
					{
						SendPacket facePkt = AC20.BuildDialog(session.Event, ss);
						if (facePkt != null)
						{
							if (EnsureEventLockBeforeInteractive(p, session, actionStartIndex))
							{
								return;
							}
							p.Send(facePkt);
							session.SetWaitState(QuestWaitState.Dialog);
							session.ShowedInteraction = true;
							AC32._lastDialog[p.CharID] = DateTime.Now;
							Log(string.Format("NpcCutsceneFace char={0} map={1} click={2} targetNpc={3} sub={4} param={5}",
								p.CharID, session.MapId, session.ClickId, ss.d1, ss.d3, ss.dw2));
							return;
						}
					}
					Log(string.Format("NpcCutsceneFaceSkip char={0} map={1} click={2} d1={3} d3={4} dw2={5}",
						p.CharID, session.MapId, session.ClickId, ss.d1, ss.d3, ss.dw2));
					continue;
				}

				if (ss.dialogPtr == 2 && ss.d2 == 11)
				{
					Log(string.Format("NpcCutsceneDp2D11Skip char={0} map={1} click={2} d1={3} d3={4} d4={5}",
						p.CharID, session.MapId, session.ClickId, ss.d1, ss.d3, ss.d4));
					continue;
				}

				if (ss.dialogPtr == 2 && (ss.d3 < 100 || ss.d4 != 0))
				{
					continue;
				}

				if (ss.dialogPtr == 8)
				{
					uint styId = ((uint)(ss.d4 >> 8)) | (ss.dw1 << 8);
					if (ss.d1 < 1 || ss.d1 > 4 || styId == 0)
					{
						continue;
					}
					SendPacket styPkt = AC20.BuildDialog(session.Event, ss);
					if (styPkt != null)
					{
						if (EnsureEventLockBeforeInteractive(p, session, actionStartIndex))
						{
							return;
						}
						p.Send(styPkt);
						session.SetWaitState(QuestWaitState.Dialog);
						session.ShowedInteraction = true;
						AC32._lastDialog[p.CharID] = DateTime.Now;
						Log(string.Format("StoryCutscene map={0} click={1} mode={2} sty={3}", session.MapId, session.ClickId, ss.d1, styId));
						return;
					}
					continue;
				}

				if (ss.dialogPtr == 1 && ss.d1 == 6)
				{
					// Verified across 1,107 eve.Emg maps (65 entries): cutscene move/facing NPC (safe visual no-op)
					Log(string.Format("CutsceneMoveSkip dp=1,d1=6 char={0} map={1} click={2} d2={3} d3={4} d4={5} dw1={6}",
						p.CharID, session.MapId, session.ClickId, ss.d2, ss.d3, ss.d4, ss.dw1));
					continue;
				}

				if (ss.dialogPtr == 1 && ss.d1 == 7)
				{
					// Verified across 1,107 eve.Emg maps (372 entries): protagonist emote/pose cue (safe visual no-op)
					Log(string.Format("CutsceneEmoteSkip dp=1,d1=7 char={0} map={1} click={2} d2={3} d3={4} d4={5}",
						p.CharID, session.MapId, session.ClickId, ss.d2, ss.d3, ss.d4));
					continue;
				}

				if (ss.dialogPtr == 17)
				{
					if (ApplyDungeonVarAction(p, session.MapId, ss, session.ClickId))
					{
						session.MutatedState = true;
					}
					continue;
				}

				if (ss.dialogPtr == 18)
				{
					// Verified across 30000+ dungeon PRE events (214 entries): d1=1, d2=varId(1..8), d3=target NpcID/MarkID, d4>>8=goalCount
					Log(string.Format("DungeonObjectiveMeta char={0} map={1} click={2} d1={3} var={4} target={5} goal={6}",
						p.CharID, session.MapId, session.ClickId, ss.d1, ss.d2, ss.d3, ((short)ss.d4) >> 8));
					continue;
				}

				if (ss.dialogPtr == 11)
				{
					// Verified across 1,107 eve.Emg maps (40/40 = 100% Skill.dat): GiveSkill (d1=SkillID, d2=1, d4=256)
					if (ss.d1 > 0)
					{
						p.SetSkill(ss.d1, 1, true);
						session.MutatedState = true;
						RecordUnlockIfNeeded(p, session);
						SkillInfo sk = SkillDatLoader.Get(ss.d1);
						if (sk != null && !string.IsNullOrEmpty(sk.Name))
						{
							SendQuestChatNotice(p, string.Format("[任務] 習得技能：{0}！", sk.Name));
						}
						Log(string.Format("GiveSkill char={0} map={1} skill={2}", p.CharID, session.MapId, ss.d1));
					}
					else
					{
						Log(string.Format("GiveSkillSkip char={0} map={1} d1=0 d2={2}", p.CharID, session.MapId, ss.d2));
					}
					continue;
				}

				if (ss.dialogPtr == 12)
				{
					// Verified across 1,107 eve.Emg maps (37 entries): appearance disguise/transform (d1=2,d2=NpcID; d1=3 clear; d1=1,d2=13 hide)
					if (ApplyDisguiseAction(p, session.MapId, session.ClickId, ss, "AppearanceDisguise"))
					{
						session.MutatedState = true;
					}
					continue;
				}

				if (ss.dialogPtr == 13)
				{
					// Verified across 1,107 eve.Emg maps (857 entries): preload/cutscene trigger (safe visual no-op)
					Log(string.Format("CutsceneTriggerSkip dp=13 char={0} map={1} click={2} d1={3} d2={4} d3={5} d4={6} dw1={7}",
						p.CharID, session.MapId, session.ClickId, ss.d1, ss.d2, ss.d3, ss.d4, ss.dw1));
					continue;
				}

				if (ss.dialogPtr == 15)
				{
					// Verified across 1,107 eve.Emg maps (48 entries): cutscene SFX/VFX cue (recorded safely without unverified client opcode)
					if (p.CharID > 0)
					{
						uint packedFx = (((uint)ss.d1) << 16) | (uint)ss.d2;
						_lastSceneEffects[p.CharID] = packedFx;
					}
					Log(string.Format("ActionDp15SceneEffect char={0} map={1} click={2} type={3} fxId={4} d3={5}",
						p.CharID, session.MapId, session.ClickId, ss.d1, ss.d2, ss.d3));
					continue;
				}

				if (ss.dialogPtr == 16)
				{
					// Verified across 1,107 eve.Emg maps (38 entries, siege maps 10065/10066/10068): siege control code (safe no-op)
					Log(string.Format("SiegeControlSkip dp=16 char={0} map={1} click={2} d1={3} d2={4} d3={5} d4={6}",
						p.CharID, session.MapId, session.ClickId, ss.d1, ss.d2, ss.d3, ss.d4));
					continue;
				}

				if (ss.dialogPtr == 1 && (ss.d1 != 2 || ss.d2 < 100))
				{
					continue;
				}

				if ((ss.dialogPtr == 1 || ss.dialogPtr == 2) && session.Event != null)
				{
					SendPacket dlgPkt = AC20.BuildDialog(session.Event, ss);
					if (dlgPkt != null)
					{
						if (EnsureEventLockBeforeInteractive(p, session, actionStartIndex))
						{
							return;
						}
						p.Send(dlgPkt);
						session.SetWaitState(QuestWaitState.Dialog);
						session.ShowedInteraction = true;
						AC32._lastDialog[p.CharID] = DateTime.Now;
						return;
					}
				}
			}

			if (session.MutatedState && session.ChainDepth < 8)
			{
				int curIdx = (session.Branches != null && session.ActiveBranch != null)
					? session.Branches.IndexOf(session.ActiveBranch)
					: -1;
				EvBranch chained = (curIdx >= 0)
					? FindMatchingClickBranch(p, session.Branches, curIdx + 1, session.MiniGameType, session.MiniGameResult, session.MapId)
					: null;
				bool allowChain = !session.ShowedInteraction
					|| IsBranchPurelyNonInteractive(chained)
					|| IsSameEventQuestStepContinuation(p, session.ActiveBranch, chained);
				if (allowChain && chained != null && chained != session.ActiveBranch && chained.Actions != null && chained.Actions.Count > 0)
				{
					session.ActiveBranch = chained;
					session.ActionIndex = 0;
					session.MutatedState = false;
					session.ChainDepth++;
					Log(string.Format("ChainBranch map={0} click={1} ev={2} -> sub=#{3}",
						session.MapId, session.ClickId,
						session.Event != null ? session.Event.clickID : (ushort)0,
						chained.Head != null ? chained.Head.subIndex : 0));
					AdvanceSession(p, session);
					return;
				}
			}

			if (session.MutatedState && session.Npc != null && BranchHasPropIntactCondition(session.ActiveBranch, session.ClickId) && !EventHasExplicitPropStateAction(session.Event, session.ClickId))
			{
				NpcInfo npcInfo = NpcDatLoader.Get(session.Npc.npcId);
				if (npcInfo != null && IsStatefulPropType(npcInfo.Type))
				{
					SetPropState(p, session.MapId, session.ClickId, 1);
					SendPropState(p, session.ClickId, 1);
					RecordUnlockIfNeeded(p, session);
					Log(string.Format("AutoPropBreak map={0} click={1} state=1", session.MapId, session.ClickId));
				}
			}

			SafeUnlockDialog(p);
			}
			catch (Exception ex)
			{
				Log(string.Format("AdvanceSession error char={0} map={1} click={2}: {3}",
					p.CharID, session.MapId, session.ClickId, ex.Message));
				SafeUnlockDialog(p);
			}
		}

		private static bool EventHasExplicitPropStateAction(EvEvent ev, ushort clickId)
		{
			if (ev == null || ev.subs == null || clickId == 0) return false;
			for (int i = 0; i < ev.subs.Count; i++)
			{
				EvSub sub = ev.subs[i];
				if (sub == null || sub.items == null) continue;
				for (int j = 0; j < sub.items.Count; j++)
				{
					EvSubSub act = sub.items[j];
					if (act != null && act.dialogPtr == 2 && act.d2 == 5 && (act.d1 == clickId || act.d1 == 0))
					{
						return true;
					}
				}
			}
			return false;
		}
	}
}
