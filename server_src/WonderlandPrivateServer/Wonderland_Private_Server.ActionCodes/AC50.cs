using System;
using System.IO;
using Game;
using Network;
using Network.ActionCodes;
using Server;

namespace Wonderland_Private_Server.ActionCodes
{
	public class AC50 : AC
	{
		public override int ID
		{
			get { return 50; }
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
						string.Format("[{0}] RECV AC50 sub={1} pkt={2}\r\n", DateTime.Now.ToString("HH:mm:ss"), sub, r.ToString())
					);
				}
				catch
				{
				}

				if (sub == 1)
				{
					// Client battle command: srcX, srcY, dstX, dstY, skillID
					byte srcX = r.Unpack8();
					byte srcY = r.Unpack8();
					byte dstX = r.Unpack8();
					byte dstY = r.Unpack8();
					ushort skillId = r.Unpack16();
					BattleManager.OnPlayerAction(p, srcX, srcY, dstX, dstY, skillId);
				}
				else if (sub == 2)
				{
					// In-battle item use (verified aLogin.exe 0x006C7E52..0x006C80F8)
					byte srcX = r.Unpack8();
					byte srcY = r.Unpack8();
					byte dstX = r.Unpack8();
					byte dstY = r.Unpack8();
					ushort itemId = r.Unpack16();
					byte invSlot = 0;
					try
					{
						r.Unpack8();
						r.Unpack8();
						invSlot = r.Unpack8();
					}
					catch
					{
						invSlot = 0;
					}
					BattleManager.OnPlayerUseItem(p, srcX, srcY, dstX, dstY, itemId, invSlot);
				}
				else if (sub == 6)
				{
					BattleManager.OnClientAnimDone(p);
				}
			}
			catch (Exception ex)
			{
				try
				{
					File.AppendAllText(
						System.ServerLog.LogPath("_battle_debug.log"),
						string.Format("[{0}] AC50 EX: {1}\r\n{2}\r\n", DateTime.Now.ToString("HH:mm:ss"), ex.Message, ex.StackTrace)
					);
				}
				catch
				{
				}
			}
		}
	}
}
