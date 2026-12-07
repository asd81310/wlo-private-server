using System;
using System.IO;
using Game;
using Network;
using Network.ActionCodes;
using Server;

namespace Wonderland_Private_Server.ActionCodes
{
	public class AC11 : AC
	{
		public override int ID
		{
			get { return 11; }
		}

		public override void ProcessPkt(Player p, RecievePacket r)
		{
			try
			{
				byte sub = r.Unpack8();
				try
				{
					File.AppendAllText(
						System.ServerLog.LogPath("_battle_debug.log"),
						string.Format("[{0}] RECV AC11 sub={1} pkt={2}\r\n", DateTime.Now.ToString("HH:mm:ss"), sub, r.ToString())
					);
				}
				catch
				{
				}

				if (sub == 1 || sub == 10)
				{
					BattleManager.OnClientAnimDone(p);
				}
				else if (sub == 2)
				{
					// Client attack/PK click on map monster: sub=2, kind(1B), npcId(4B), clickId(2B)
					byte kind = r.Unpack8();
					uint targetId = r.Unpack32();
					if (kind == 3 && targetId > 0 && targetId <= 65535)
					{
						DataFiles.NpcInfo mob = DataFiles.NpcDatLoader.Get((ushort)targetId);
						if (mob != null)
						{
							System.Collections.Generic.List<DataFiles.NpcInfo> mobs = new System.Collections.Generic.List<DataFiles.NpcInfo>();
							int cnt = new Random().Next(1, 4);
							for (int i = 0; i < cnt; i++) mobs.Add(mob);
							BattleManager.StartWildBattle(p, mobs, 140);
						}
					}
				}
			}
			catch (Exception ex)
			{
				try
				{
					File.AppendAllText(
						System.ServerLog.LogPath("_battle_debug.log"),
						string.Format("[{0}] AC11 EX: {1}\r\n{2}\r\n", DateTime.Now.ToString("HH:mm:ss"), ex.Message, ex.StackTrace)
					);
				}
				catch
				{
				}
			}
		}
	}
}
