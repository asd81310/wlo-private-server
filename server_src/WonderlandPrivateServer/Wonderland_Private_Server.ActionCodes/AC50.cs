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

		private static bool HasRemaining(RecievePacket r, int needed)
		{
			if (r == null || r.Buffer == null || needed < 0)
			{
				return false;
			}
			int ptr = r.GetPtr();
			return ptr >= 0 && ptr <= r.Count && (r.Count - ptr) >= needed;
		}

		public override void ProcessPkt(Player p, RecievePacket r)
		{
			if (p == null || r == null || r.Buffer == null || r.GetPtr() < 0 || r.GetPtr() >= r.Count)
			{
				return;
			}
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

				if (!BattleManager.IsInBattle(p.CharID))
				{
					return;
				}

				if (sub == 1)
				{
					// Client battle command: srcX(1), srcY(1), dstX(1), dstY(1), skillID(2)
					if (!HasRemaining(r, 6))
					{
						return;
					}
					byte srcX = r.Unpack8();
					byte srcY = r.Unpack8();
					byte dstX = r.Unpack8();
					byte dstY = r.Unpack8();
					ushort skillId = r.Unpack16();
					BattleManager.OnPlayerAction(p, srcX, srcY, dstX, dstY, skillId);
				}
				else if (sub == 2)
				{
					// In-battle item use (verified aLogin.exe 0x006C7E52..0x006C80F8):
					// srcX(1), srcY(1), dstX(1), dstY(1), itemId(2) + optional [unk1(1), unk2(1), invSlot(1)]
					if (!HasRemaining(r, 6))
					{
						return;
					}
					byte srcX = r.Unpack8();
					byte srcY = r.Unpack8();
					byte dstX = r.Unpack8();
					byte dstY = r.Unpack8();
					ushort itemId = r.Unpack16();
					if (itemId == 0)
					{
						return;
					}
					byte invSlot = 0;
					int extraBytes = r.Count - r.GetPtr();
					if (extraBytes > 0)
					{
						if (extraBytes < 3)
						{
							return;
						}
						r.Unpack8();
						r.Unpack8();
						invSlot = r.Unpack8();
						if (invSlot < 1 || invSlot > 50)
						{
							return;
						}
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
