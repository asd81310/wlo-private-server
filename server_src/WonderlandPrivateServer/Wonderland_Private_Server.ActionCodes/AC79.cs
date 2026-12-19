using System;
using System.IO;
using System.Linq;
using System.Text;
using DataFiles;
using Game;
using Game.Code;
using Network;
using Network.ActionCodes;
using Server;

namespace Wonderland_Private_Server.ActionCodes
{
	/// <summary>
	/// AC 79 (0x4f) - Player Reborn Job Selection &amp; Mirror Job Change (人物轉職／入職與轉職魔鏡換職).
	/// Verified from client_re/ac_handlers/AC79.txt &amp; docs/02_opcode-index.md:
	/// - S-&gt;C sub=1 (0x006e23df -&gt; FUN_00835c94): "bb", 79, 1 -&gt; Opens player job change UI based on STR vs INT
	/// - S-&gt;C sub=2 (0x006e23f2 -&gt; FUN_0059ec40): "bbb", 79, 2, code(1) -&gt; code=1 shows "物品欄不足無法完成加入職業"
	/// - C-&gt;S sub=1 (0x006cee03): "bbb", 79, 1, jobId(1) -&gt; Initial reborn / job selection (RebornJob 1..6)
	/// - C-&gt;S sub=2 (0x006ceeab): "bbbbb", 79, 2, jobId(1), mirrorSlot(1), extra(1) -&gt; Reborn job change via Mirror item
	/// </summary>
	public class AC79 : AC
	{
		static AC79()
		{
			if (Player.OnRebornCompleted == null)
			{
				Player.OnRebornCompleted = delegate(Player p, RebornJob job, bool isInitialReborn)
				{
					GrantRebornJobSkillsAndGoddess(p, job, false);
				};
			}
		}

		public override int ID
		{
			get
			{
				return 79;
			}
		}

		public override void ProcessPkt(Player p, RecievePacket r)
		{
			if (p == null || r == null || r.Buffer == null)
			{
				return;
			}
			if (r.GetPtr() >= r.Count)
			{
				LogDebug(string.Format("C->S AC79 empty payload CharID={0} len={1}", p.CharID, r.Count));
				SendUnlock(p);
				return;
			}
			if (IsBlockedByState(p))
			{
				LogDebug(string.Format("C->S AC79 blocked (battle/trade) CharID={0}", p.CharID));
				SendChatNotice(p, "[轉職] 戰鬥或交易中無法進行轉職操作");
				SendUnlock(p);
				return;
			}

			byte sub = r.Unpack8();
			switch (sub)
			{
				case 1:
				{
					if (r.GetPtr() + 1 > r.Count)
					{
						LogDebug(string.Format("C->S AC79 sub=1 truncated CharID={0} len={1}", p.CharID, r.Count));
						SendUnlock(p);
						return;
					}
					byte jobId = r.Unpack8();
					HandleInitialReborn(p, jobId);
					return;
				}
				case 2:
				{
					if (r.GetPtr() + 3 > r.Count)
					{
						LogDebug(string.Format("C->S AC79 sub=2 truncated CharID={0} len={1}", p.CharID, r.Count));
						SendUnlock(p);
						return;
					}
					byte jobId = r.Unpack8();
					byte mirrorSlot = r.Unpack8();
					byte extra = r.Unpack8();
					HandleMirrorJobChange(p, jobId, mirrorSlot, extra);
					return;
				}
				default:
				{
					byte[] raw = r.Buffer.ToArray();
					LogDebug(string.Format("C->S AC79 unknown sub={0} CharID={1} raw={2} -> 20,8", sub, p.CharID, BitConverter.ToString(raw)));
					PacketTrace.Unhandled(p, r, "AC79 unknown subcode");
					SendUnlock(p);
					return;
				}
			}
		}

		private static void HandleInitialReborn(Player p, byte jobId)
		{
			if (!IsValidPlayerJob(jobId))
			{
				LogDebug(string.Format("C->S AC79 sub=1 invalid jobId={0} CharID={1}", jobId, p.CharID));
				SendChatNotice(p, "[轉職] 無效的職業選擇");
				SendUnlock(p);
				return;
			}

			bool wasReborn = p.Reborn;
			RebornJob targetJob = (RebornJob)jobId;
			if (!p.PerformReborn(targetJob))
			{
				LogDebug(string.Format("C->S AC79 sub=1 PerformReborn FAILED CharID={0} job={1} reborn={2}", p.CharID, targetJob, p.Reborn));
				SendChatNotice(p, p.Reborn
					? "[轉職] 已經轉生過，如需更換職業請使用轉職魔鏡"
					: "[轉職] 無法完成轉職");
				SendUnlock(p);
				return;
			}

			// Grant reborn job-exclusive skills + elemental goddess skill (idempotent via AddSkill)
			int grantedSkills = GrantRebornJobSkillsAndGoddess(p, targetJob, true);

			// Initial reborn (!wasReborn): grant corresponding job cloak if present in Item.dat and bag has space
			if (!wasReborn)
			{
				TryGrantInitialRebornCloak(p, targetJob);
			}

			// Persist again if additional skills were granted after PerformReborn
			if (grantedSkills > 0)
			{
				PersistPlayer(p);
			}
			// PerformReborn already syncs Send_5_3(), Send8_1(true) and triggers Player.OnPlayerDirty.
			// Fallback to direct DB persistence only when OnPlayerDirty is not wired.
			if (Player.OnPlayerDirty == null && global::System.cGlobal.gCharacterDataBase != null && p.CharID > 0)
			{
				try
				{
					global::System.cGlobal.gCharacterDataBase.WritePlayer(p.CharID, p);
				}
				catch
				{
				}
			}

			LogDebug(string.Format("C->S AC79 sub=1 OK CharID={0} job={1} sp={2}", p.CharID, targetJob, p.SkillPoints));
			SendChatNotice(p, string.Format("[轉職] 轉生成功！職業={0}，獲得額外 50 點屬性點", GetJobDisplayName(targetJob)));
			SendUnlock(p);
		}

		private static void HandleMirrorJobChange(Player p, byte jobId, byte mirrorSlot, byte extra)
		{
			if (!p.Reborn)
			{
				LogDebug(string.Format("C->S AC79 sub=2 REJECTED not reborn CharID={0} jobId={1} slot={2} extra={3}", p.CharID, jobId, mirrorSlot, extra));
				SendChatNotice(p, "[轉職] 尚未轉生，無法使用轉職魔鏡換職");
				SendUnlock(p);
				return;
			}

			if (!IsValidPlayerJob(jobId))
			{
				LogDebug(string.Format("C->S AC79 sub=2 REJECTED invalid jobId={0} CharID={1} slot={2}", jobId, p.CharID, mirrorSlot));
				SendChatNotice(p, "[轉職] 無效的目標職業");
				SendUnlock(p);
				return;
			}

			RebornJob targetJob = (RebornJob)jobId;
			if (p.Job == targetJob)
			{
				LogDebug(string.Format("C->S AC79 sub=2 REJECTED same job={0} CharID={1} slot={2}", targetJob, p.CharID, mirrorSlot));
				SendChatNotice(p, "[轉職] 目前已經是該職業，無需更換");
				SendUnlock(p);
				return;
			}

			if (mirrorSlot < 1 || mirrorSlot > 50 || p.Inv == null)
			{
				LogDebug(string.Format("C->S AC79 sub=2 REJECTED invalid slot={0} CharID={1}", mirrorSlot, p.CharID));
				SendChatNotice(p, "[轉職] 無效的轉職魔鏡背包格位");
				SendUnlock(p);
				return;
			}

			byte actualSlot = mirrorSlot;
			InvItem cell = p.Inv[actualSlot];
			if (cell != null && cell.ItemID == 0 && cell.Parent >= 1 && cell.Parent <= 50)
			{
				actualSlot = cell.Parent;
				cell = p.Inv[actualSlot];
			}
			if (cell == null || cell.ItemID == 0 || cell.Ammt == 0)
			{
				LogDebug(string.Format("C->S AC79 sub=2 REJECTED empty slot={0} CharID={1}", mirrorSlot, p.CharID));
				SendChatNotice(p, "[轉職] 指定背包格位沒有轉職魔鏡");
				SendUnlock(p);
				return;
			}

			ushort consumedItemId = cell.ItemID;
			InvItem removed = p.Inv.RemoveItem(actualSlot, 1);
			if (removed == null || removed.ItemID == 0 || removed.Ammt == 0)
			{
				LogDebug(string.Format("C->S AC79 sub=2 REJECTED RemoveItem failed slot={0} CharID={1}", actualSlot, p.CharID));
				SendChatNotice(p, "[轉職] 無法消耗轉職魔鏡");
				SendUnlock(p);
				return;
			}

			RebornJob oldJob = p.Job;
			p.Job = targetJob;
			if (p.CurHP > p.FullHP)
			{
				p.CurHP = p.FullHP;
			}
			if (p.CurSP > p.FullSP)
			{
				p.CurSP = p.FullSP;
			}

			// Grant new job's exclusive skills + goddess skill (without overwriting existing skills)
			GrantRebornJobSkillsAndGoddess(p, targetJob, false);

			p.Send_5_3();
			p.Send8_1(true);
			PersistPlayer(p);

			LogDebug(string.Format("C->S AC79 sub=2 OK CharID={0} {1}->{2} slot={3} itemId={4} extra={5}",
				p.CharID, oldJob, targetJob, actualSlot, consumedItemId, extra));
			SendChatNotice(p, string.Format("[轉職] 轉職魔鏡換職成功！職業已變更為 {0}", GetJobDisplayName(targetJob)));
			SendUnlock(p);
		}

		private static bool IsValidPlayerJob(byte jobId)
		{
			return jobId >= 1 && jobId <= 6;
		}

		private static bool IsBlockedByState(Player p)
		{
			if (p == null)
			{
				return true;
			}
			if (p.MyBattle != null || BattleManager.IsInBattle(p.CharID))
			{
				return true;
			}
			if (TradeManager.IsInTrade(p.CharID))
			{
				return true;
			}
			return false;
		}

		private static void PersistPlayer(Player p)
		{
			if (p == null || p.CharID == 0u)
			{
				return;
			}
			if (Player.OnPlayerDirty != null)
			{
				try
				{
					Player.OnPlayerDirty(p.CharID, p);
				}
				catch
				{
				}
				return;
			}
			if (global::System.cGlobal.gCharacterDataBase != null)
			{
				try
				{
					global::System.cGlobal.gCharacterDataBase.WritePlayer(p.CharID, p);
				}
				catch
				{
				}
			}
		}

		private static string GetJobDisplayName(RebornJob job)
		{
			switch (job)
			{
				case RebornJob.Killer:
					return "殺手 (Killer)";
				case RebornJob.Warrior:
					return "武士 (Warrior)";
				case RebornJob.Knight:
					return "騎士 (Knight)";
				case RebornJob.Wit:
					return "智者 (Wit)";
				case RebornJob.Priest:
					return "牧師 (Priest)";
				case RebornJob.Seer:
					return "先知 (Seer)";
				default:
					return job.ToString();
			}
		}

		private static void SendChatNotice(Player p, string msg)
		{
			if (p == null || string.IsNullOrEmpty(msg))
			{
				return;
			}
			try
			{
				SendPacket sp = new SendPacket(17652);
				sp.Pack8(2);
				sp.Pack8(2);
				sp.Pack32(0);
				byte[] bytes = Encoding.GetEncoding(950).GetBytes(msg);
				if (bytes.Length > 0)
				{
					sp.PackArray(bytes);
				}
				p.Send(sp);
			}
			catch
			{
			}
		}

		private static void SendUnlock(Player p)
		{
			if (p == null)
			{
				return;
			}
			p.Send(Tools.FromFormat("bb", 20, 8));
		}

		private static void LogDebug(string msg)
		{
			try
			{
				File.AppendAllText(global::System.ServerLog.LogPath("_ac79_debug.log"),
					string.Format("[{0}] {1}\r\n", DateTime.Now.ToString("HH:mm:ss"), msg));
			}
			catch
			{
			}
		}

		/// <summary>
		/// Opens the Player Reborn Job Selection UI (FUN_00835c94) via verified S-&gt;C 79,1 and unlocks NPC dialog via 20,8.
		/// </summary>
		public static void SendJobChangeOpen(Player p)
		{
			if (p == null)
			{
				return;
			}
			p.Send(Tools.FromFormat("bb", 79, 1));
			p.Send(Tools.FromFormat("bb", 20, 8));
		}

		/// <summary>
		/// Sends Player Job Change failure notification (FUN_0059ec40) via verified S-&gt;C 79,2,code.
		/// code = 1 displays "物品欄不足無法完成加入職業".
		/// </summary>
		public static void SendJobChangeFail(Player p, byte code)
		{
			if (p == null)
			{
				return;
			}
			p.Send(Tools.FromFormat("bbb", 79, 2, code));
		}

		/// <summary>
		/// Grants the reborn job's exclusive skills and matching elemental goddess skill to the player
		/// via AddSkill(id, 1) without overwriting already-learned skills, and syncs AC 5,3 when requested.
		/// </summary>
		public static int GrantRebornJobSkillsAndGoddess(Player p, RebornJob targetJob, bool syncClient)
		{
			if (p == null || targetJob == RebornJob.none || targetJob == RebornJob.NissRB)
			{
				return 0;
			}
			int added = 0;
			ushort[] jobSkills = SkillDatLoader.GetRebornJobSkills(targetJob);
			if (jobSkills != null)
			{
				for (int i = 0; i < jobSkills.Length; i++)
				{
					ushort sid = jobSkills[i];
					if (sid != 0 && SkillDatLoader.Get(sid) != null && p.AddSkill(sid, 1, false))
					{
						added++;
					}
				}
			}
			ushort[] goddessSkills = SkillDatLoader.GetGoddessSkills(p.Element);
			if (goddessSkills != null && goddessSkills.Length > 0)
			{
				for (int i = 0; i < goddessSkills.Length; i++)
				{
					ushort gid = goddessSkills[i];
					if (gid != 0 && SkillDatLoader.Get(gid) != null && p.AddSkill(gid, 1, false))
					{
						added++;
					}
				}
			}
			else
			{
				ushort goddessSkill = SkillDatLoader.GetGoddessSkill(p.Element);
				if (goddessSkill != 0 && SkillDatLoader.Get(goddessSkill) != null && p.AddSkill(goddessSkill, 1, false))
				{
					added++;
				}
			}
			ushort dragonSoulSkill = SkillDatLoader.GetDragonSoulSkill(p.Element);
			if (dragonSoulSkill != 0 && SkillDatLoader.Get(dragonSoulSkill) != null && p.AddSkill(dragonSoulSkill, 1, false))
			{
				added++;
			}
			if (SkillDatLoader.Get(25147) != null && p.AddSkill(25147, 1, false))
			{
				added++;
			}
			if (added > 0 && syncClient)
			{
				p.Send_5_3();
				p.Send8_1(false);
			}
			if (added > 0)
			{
				LogDebug(string.Format("Reborn skills granted CharID={0} job={1} elem={2} added={3}",
					p.CharID, targetJob, p.Element, added));
			}
			return added;
		}

		/// <summary>
		/// Resolves the initial reborn cloak ItemID for a given reborn job using Item.dat.
		/// Returns 0 if no matching cloak exists in ItemDatLoader.
		/// </summary>
		public static ushort ResolveRebornJobCloakId(RebornJob job)
		{
			string cloakName = null;
			ushort fallbackId = 0;
			switch (job)
			{
				case RebornJob.Killer:
					cloakName = "殺手披風";
					fallbackId = 25231;
					break;
				case RebornJob.Warrior:
					cloakName = "武士披風";
					break;
				case RebornJob.Knight:
					cloakName = "騎士披風";
					break;
				case RebornJob.Wit:
					cloakName = "智者披風";
					break;
				case RebornJob.Priest:
					cloakName = "牧師披風";
					break;
				case RebornJob.Seer:
					cloakName = "先知披風";
					break;
				default:
					return 0;
			}
			if (!string.IsNullOrEmpty(cloakName))
			{
				ushort byName = ItemDatLoader.FindByName(cloakName);
				if (byName != 0 && ItemDatLoader.Get(byName) != null)
				{
					return byName;
				}
			}
			if (fallbackId != 0 && ItemDatLoader.Get(fallbackId) != null)
			{
				return fallbackId;
			}
			return 0;
		}

		private static void TryGrantInitialRebornCloak(Player p, RebornJob targetJob)
		{
			if (p == null) return;
			ushort cloakId = ResolveRebornJobCloakId(targetJob);
			if (cloakId == 0 || ItemDatLoader.Get(cloakId) == null)
			{
				return;
			}
			if (p.Inv == null)
			{
				SendChatNotice(p, "[轉職] 背包空間不足，未能發放職業披風");
				return;
			}
			try
			{
				PhxItemInfo info = (global::System.cGlobal.ItemDatManager != null)
					? global::System.cGlobal.ItemDatManager.GetItemByID(cloakId)
					: null;
				if (info == null)
				{
					info = new PhxItemInfo();
					info.ItemID = cloakId;
				}
				InvItem cloakItem = new InvItem();
				cloakItem.CopyFrom(info);
				cloakItem.Ammt = 1;
				int placed = p.Inv.AddItem(cloakItem, 0, true);
				if (placed <= 0)
				{
					LogDebug(string.Format("Initial reborn cloak skipped (bag full) CharID={0} job={1} cloakId={2}",
						p.CharID, targetJob, cloakId));
					SendChatNotice(p, "[轉職] 背包空間不足，未能發放職業披風");
				}
				else
				{
					LogDebug(string.Format("Initial reborn cloak granted CharID={0} job={1} cloakId={2}",
						p.CharID, targetJob, cloakId));
				}
			}
			catch
			{
				SendChatNotice(p, "[轉職] 背包空間不足，未能發放職業披風");
			}
		}
	}
}
