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
				uint uidChk = 0u;
				string[] udChk = null;
				bool pwOk = (p.UserAcc != null && !string.IsNullOrEmpty(p.UserAcc.UserName)
					&& cGlobal.gUserDataBase.GetUserData(p.UserAcc.UserName, text, out uidChk, out udChk)
					&& uidChk == p.UserAcc.DataBaseID);
				bool cipherOk = (p.UserAcc != null && !string.IsNullOrEmpty(p.UserAcc.Cipher) && p.UserAcc.Cipher == text2);
				File.AppendAllText(System.ServerLog.LogPath("_ac35_debug.log"),
					string.Format("[{0}] Recv2 slot={1} uid={2} pwOk={3} cipherOk={4}\r\n",
						DateTime.Now.ToString("HH:mm:ss"), b, (p.UserAcc != null ? p.UserAcc.DataBaseID : 0u), pwOk, cipherOk));
				if (pwOk && cipherOk)
				{
					uint num = ((b == 1) ? p.UserAcc.Character1ID : p.UserAcc.Character2ID);
					File.AppendAllText(System.ServerLog.LogPath("_ac35_debug.log"), string.Format("[{0}] deleting charID={1}\r\n", DateTime.Now.ToString("HH:mm:ss"), num));
					cGlobal.gCharacterDataBase.DeleteCharacter(num);
					File.AppendAllText(System.ServerLog.LogPath("_ac35_debug.log"), string.Format("[{0}] DeleteCharacter OK, sending success frames\r\n", DateTime.Now.ToString("HH:mm:ss")));
					cGlobal.gUserDataBase.Update_Player_ID(p.UserAcc.DataBaseID, 0u, b);
					if (cGlobal.gCharacterDataBase.GetCharacterData(p.UserAcc.Character1ID) == null && cGlobal.gCharacterDataBase.GetCharacterData(p.UserAcc.Character2ID) == null)
					{
						p.UserAcc.Cipher = "";
						cGlobal.gUserDataBase.UpdateUser(p.UserAcc.DataBaseID, "");
					}
					p.Send(Tools.FromFormat("bbWb", 24, 5, (ushort)53, (byte)0));
					p.Send(Tools.FromFormat("bbWb", 24, 5, (ushort)52, (byte)0));
					p.Send(Tools.FromFormat("bbWb", 24, 5, (ushort)54, (byte)0));
					p.Send(Tools.FromFormat("bbWb", 24, 5, (ushort)183, (byte)0));
					p.Send(Tools.FromFormat("bb", 20, 8));
					p.Send(Tools.FromFormat("bbbb", 35, 2, 1, b));
					File.AppendAllText(System.ServerLog.LogPath("_ac35_debug.log"), string.Format("[{0}] success frames sent\r\n", DateTime.Now.ToString("HH:mm:ss")));
				}
				else
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac35_debug.log"), string.Format("[{0}] delete rejected (pwOk={1} cipherOk={2}) -> fail frame\r\n", DateTime.Now.ToString("HH:mm:ss"), pwOk, cipherOk));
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
			player.Send(Tools.FromFormat("bbWb", 24, 5, (ushort)value, (byte)0));
		}
	}
}
