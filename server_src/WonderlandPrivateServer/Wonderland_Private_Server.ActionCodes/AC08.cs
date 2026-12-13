using System;
using System.Collections.Generic;
using System.IO;
using Game;
using Network;
using Network.ActionCodes;
using Server;

namespace Wonderland_Private_Server.ActionCodes
{
	public class AC08 : AC
	{
		public override int ID
		{
			get
			{
				return 8;
			}
		}

		public override void ProcessPkt(Player r, RecievePacket p)
		{
			if (r == null || p == null)
			{
				return;
			}
			if (p.GetPtr() + 1 > p.Count)
			{
				return;
			}
			byte sub = p.Unpack8();
			switch (sub)
			{
			case 1:
				Recv1(r, p);
				break;
				default:
					PacketTrace.Unhandled(r, p, "AC08 switch has no case for this sub");
					break;
			}
		}

		private void Recv1(Player p, RecievePacket r)
		{
			if (p == null || r == null)
			{
				return;
			}
			try
			{
				if (r.GetPtr() + 2 > r.Count)
				{
					return;
				}
				byte target = r.Unpack8();
				byte count = r.Unpack8();
				if (target > 4 || count < 1 || count > 5)
				{
					return;
				}
				if (r.GetPtr() + (int)count * 5 > r.Count)
				{
					return;
				}
				Dictionary<byte, ushort> deltas = new Dictionary<byte, ushort>(count);
				for (int i = 0; i < count; i++)
				{
					byte statId = r.Unpack8();
					uint addPts = r.Unpack32();
					if ((statId != 27 && statId != 28 && statId != 29 && statId != 30 && statId != 33)
						|| addPts == 0 || addPts > 30000 || deltas.ContainsKey(statId))
					{
						return;
					}
					deltas.Add(statId, (ushort)addPts);
				}
				if (target >= 1 && target <= 4)
				{
					if (p.MyBattle != null || BattleManager.IsInBattle(p.CharID))
					{
						return;
					}
					PetData pet = p.GetPet(target);
					long totalAdd = 0L;
					foreach (KeyValuePair<byte, ushort> kv in deltas) totalAdd += (long)kv.Value;
					if (pet == null || totalAdd <= 0L || totalAdd > (long)pet.SkillPoints)
					{
						Log(string.Format("[{0}] Recv1 pet char={1} slot={2} rejected, curPts={3}",
							DateTime.Now.ToString("HH:mm:ss"), p.CharID, target, (pet != null) ? pet.SkillPoints : 0));
						return;
					}
					foreach (KeyValuePair<byte, ushort> kv in deltas)
					{
						int curVal = 0;
						switch (kv.Key)
						{
							case 28: curVal = pet.Str; break;
							case 29: curVal = pet.Con; break;
							case 27: curVal = pet.Int; break;
							case 33: curVal = pet.Wis; break;
							case 30: curVal = pet.Agi; break;
						}
						if ((long)curVal + (long)kv.Value > 30000L)
						{
							Log(string.Format("[{0}] Recv1 pet char={1} slot={2} overflow rejected stat={3} cur={4} add={5}",
								DateTime.Now.ToString("HH:mm:ss"), p.CharID, target, kv.Key, curVal, kv.Value));
							return;
						}
					}
					pet.SkillPoints = (ushort)(pet.SkillPoints - (ushort)totalAdd);
					foreach (KeyValuePair<byte, ushort> kv in deltas)
					{
						switch (kv.Key)
						{
							case 28: pet.Str = (ushort)(pet.Str + kv.Value); break;
							case 29: pet.Con = (ushort)(pet.Con + kv.Value); break;
							case 27: pet.Int = (ushort)(pet.Int + kv.Value); break;
							case 33: pet.Wis = (ushort)(pet.Wis + kv.Value); break;
							case 30: pet.Agi = (ushort)(pet.Agi + kv.Value); break;
						}
					}
					p.SendPetAllStats(pet);
					p.SavePetsNow();
					if (p.MountedPetSlot == target)
					{
						p.RecalcMountedSaddleBonuses(true);
					}
					Log(string.Format("[{0}] Recv1 pet char={1} slot={2} alloc ok, remPts={3}",
						DateTime.Now.ToString("HH:mm:ss"), p.CharID, target, pet.SkillPoints));
					return;
				}
				if (p.AllocateStatPoints(deltas))
				{
					p.Send8_1(false);
					if (DataFiles.SkillDatLoader.Loaded)
					{
						List<ushort> newSkills = DataFiles.SkillDatLoader.GetUnlockableSkillsByStats(
							p.Element, p.Str, p.Con, p.Int, p.Wis, p.Agi, p.HasSkill);
						for (int si = 0; si < newSkills.Count; si++)
						{
							p.SetSkill(newSkills[si], 1, true);
						}
					}
					if (Player.OnPlayerDirty != null && p.CharID > 0)
					{
						try { Player.OnPlayerDirty(p.CharID, p); } catch { }
					}
					Log(string.Format("[{0}] Recv1 char={1} alloc ok, remPts={2}",
						DateTime.Now.ToString("HH:mm:ss"), p.CharID, p.SkillPoints));
				}
				else
				{
					Log(string.Format("[{0}] Recv1 char={1} alloc rejected, curPts={2}",
						DateTime.Now.ToString("HH:mm:ss"), p.CharID, p.SkillPoints));
				}
			}
			catch (Exception ex)
			{
				Log(string.Format("[{0}] Recv1 EX: {1}", DateTime.Now.ToString("HH:mm:ss"), ex.Message));
			}
		}

		private static void Log(string s)
		{
			try
			{
				File.AppendAllText(System.ServerLog.LogPath("_ac08_debug.log"), s + "\r\n");
			}
			catch
			{
			}
		}
	}
}
