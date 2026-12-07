using System;
using System.IO;
using Game;

namespace Network.ActionCodes
{
	public class AC35 : AC
	{
		public override int ID
		{
			get
			{
				return 35;
			}
		}

		public override void ProcessPkt(Player p, RecievePacket r)
		{
			try
			{
				File.AppendAllText(System.ServerLog.LogPath("_ac35_debug.log"), string.Format("[{0}] ProcessPkt AC35\r\n", DateTime.Now.ToString("HH:mm:ss")));
				byte b = r.Unpack8();
				byte b2 = b;
				if (b2 == 2)
				{
					Recv2(ref p, r);
				}
			}
			catch (Exception ex)
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac35_debug.log"), string.Format("[{0}] ProcessPkt EX: {1}\r\n{2}\r\n", DateTime.Now.ToString("HH:mm:ss"), ex.Message, ex.StackTrace));
				}
				catch
				{
				}
			}
		}

		private void Recv2(ref Player p, RecievePacket e)
		{
			byte b = e.Unpack8();
			string text = e.UnpackString();
			string text2 = e.UnpackString();
			try
			{
				File.AppendAllText(System.ServerLog.LogPath("_ac35_debug.log"), string.Format("[{0}] Recv2 slot={1} uknw='{2}' pw='{3}' Cipher='{4}'\r\n", DateTime.Now.ToString("HH:mm:ss"), b, text, text2, p.UserAcc.Cipher));
				if (p.UserAcc.Cipher == text2)
				{
					uint num = ((b == 1) ? p.UserAcc.Character1ID : p.UserAcc.Character2ID);
					File.AppendAllText(System.ServerLog.LogPath("_ac35_debug.log"), string.Format("[{0}] deleting charID={1}\r\n", DateTime.Now.ToString("HH:mm:ss"), num));
					cGlobal.gCharacterDataBase.DeleteCharacter(num);
					File.AppendAllText(System.ServerLog.LogPath("_ac35_debug.log"), string.Format("[{0}] DeleteCharacter OK, sending success frames\r\n", DateTime.Now.ToString("HH:mm:ss")));
					cGlobal.gUserDataBase.Update_Player_ID(p.UserAcc.DataBaseID, 0u, b);
					if (cGlobal.gCharacterDataBase.GetCharacterData(p.UserAcc.Character1ID) == null && cGlobal.gCharacterDataBase.GetCharacterData(p.UserAcc.Character2ID) == null)
					{
						p.UserAcc.Cipher = "";
					}
					p.Send(Tools.FromFormat("bbbb", 24, 5, 53, 0));
					p.Send(Tools.FromFormat("bbbb", 24, 5, 52, 0));
					p.Send(Tools.FromFormat("bbbb", 24, 5, 54, 0));
					p.Send(Tools.FromFormat("bbbb", 24, 5, 183, 0));
					p.Send(Tools.FromFormat("bb", 20, 8));
					p.Send(Tools.FromFormat("bbbb", 35, 2, 1, b));
					File.AppendAllText(System.ServerLog.LogPath("_ac35_debug.log"), string.Format("[{0}] success frames sent\r\n", DateTime.Now.ToString("HH:mm:ss")));
				}
				else
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac35_debug.log"), string.Format("[{0}] cipher mismatch -> fail frame\r\n", DateTime.Now.ToString("HH:mm:ss")));
					p.Send(Tools.FromFormat("bbbb", 35, 2, 3, b));
				}
			}
			catch (Exception ex)
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac35_debug.log"), string.Format("[{0}] Recv2 EX: {1}\r\n{2}\r\n", DateTime.Now.ToString("HH:mm:ss"), ex.Message, ex.StackTrace));
				}
				catch
				{
				}
				try
				{
					p.Send(Tools.FromFormat("bbbb", 35, 2, 3, b));
				}
				catch
				{
				}
			}
		}

		private void Send_24_5(Player player, byte value)
		{
			player.Send(Tools.FromFormat("bbbb", 24, 5, value, 0));
		}
	}
}
