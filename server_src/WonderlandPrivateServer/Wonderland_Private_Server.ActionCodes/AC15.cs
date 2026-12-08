using System;
using System.IO;
using Game;
using Network;
using Network.ActionCodes;
using Server;

namespace Wonderland_Private_Server.ActionCodes
{
	public class AC15 : AC
	{
		public override int ID
		{
			get { return 15; }
		}

		public override void ProcessPkt(Player p, RecievePacket r)
		{
			if (p == null || r == null) return;
			try
			{
				byte sub = r.Unpack8();
				try
				{
					File.AppendAllText(
						System.ServerLog.LogPath("_pet_debug.log"),
						string.Format("[{0}] RECV AC15 char={1} sub={2} pkt={3}\r\n", DateTime.Now.ToString("HH:mm:ss"), p.CharID, sub, r.ToString()));
				}
				catch
				{
				}

				if (sub == 2)
				{
					// Client release pet (verified send_ac15_subs.asm L2-38: AC=15, sub=2, slot)
					byte slot = r.Unpack8();
					if (!BattleManager.IsInBattle(p.CharID) && slot >= 1 && slot <= 4)
					{
						p.RemovePet(slot, true);
					}
				}
				else if (sub == 11)
				{
					// Client mount pet (send15[11]: AC=15, sub=11, slot, npcId)
					byte slot = r.Unpack8();
					if (!BattleManager.IsInBattle(p.CharID) && slot >= 1 && slot <= 4)
					{
						p.MountPet(slot, true);
					}
				}
				else if (sub == 12)
				{
					// Client dismount pet (send15[12]: AC=15, sub=12)
					if (!BattleManager.IsInBattle(p.CharID))
					{
						p.DismountPet(true);
					}
				}
			}
			catch
			{
			}
		}
	}
}
