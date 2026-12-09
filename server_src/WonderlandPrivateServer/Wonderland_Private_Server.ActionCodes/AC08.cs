using System;
using System.Collections.Generic;
using System.IO;
using Game;
using Network;
using Network.ActionCodes;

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
			try
			{
				byte target = r.Unpack8();
				byte count = r.Unpack8();
				if (target != 0 || count < 1 || count > 5)
				{
					return;
				}
				if (r.GetPtr() + count * 5 > r.Count)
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
