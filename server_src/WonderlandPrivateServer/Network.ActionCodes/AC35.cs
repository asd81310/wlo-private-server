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

		private static bool HasRemaining(RecievePacket r, int bytes)
		{
			if (r == null || r.Buffer == null || bytes < 0) return false;
			int ptr = r.GetPtr();
			return ptr >= 0 && ptr <= r.Buffer.Length && (r.Buffer.Length - ptr) >= bytes;
		}

		private static bool TryUnpackString(RecievePacket r, out string value)
		{
			value = null;
			if (!HasRemaining(r, 1)) return false;
			int ptr = r.GetPtr();
			byte len = r.Buffer[ptr];
			if (!HasRemaining(r, 1 + len)) return false;
			value = r.UnpackString();
			return true;
		}

		private static void SendUnlock(Player p)
		{
			if (p == null) return;
			try
			{
				p.Send(Tools.FromFormat("bb", 20, 8));
			}
			catch
			{
			}
		}

		private static void SendDeleteFail(Player p, byte slot)
		{
			if (p == null) return;
			try
			{
				p.Send(Tools.FromFormat("bbbb", 35, 2, 3, slot));
			}
			catch
			{
			}
			SendUnlock(p);
		}

		private static void SafeLog(string line)
		{
			try
			{
				File.AppendAllText(System.ServerLog.LogPath("_ac35_debug.log"), line);
			}
			catch
			{
			}
		}

		public override void ProcessPkt(Player p, RecievePacket r)
		{
			if (p == null) return;
			if (r == null || r.Buffer == null || !HasRemaining(r, 1))
			{
				SendUnlock(p);
				return;
			}
			try
			{
				SafeLog(string.Format("[{0}] ProcessPkt AC35\r\n", DateTime.Now.ToString("HH:mm:ss")));
				byte b = r.Unpack8();
				if (b == 2)
				{
					Recv2(ref p, r);
				}
				else
				{
					PacketTrace.Unhandled(p, r, "AC35 switch has no case for this sub");
					SendUnlock(p);
				}
			}
			catch (Exception ex)
			{
				SafeLog(string.Format("[{0}] ProcessPkt EX: {1}\r\n{2}\r\n", DateTime.Now.ToString("HH:mm:ss"), ex.Message, ex.StackTrace));
				SendUnlock(p);
			}
		}

		private void Recv2(ref Player p, RecievePacket e)
		{
			if (p == null) return;
			byte b = 0;
			if (!HasRemaining(e, 1))
			{
				SendDeleteFail(p, b);
				return;
			}
			b = e.Unpack8();
			if (b != 1 && b != 2)
			{
				SafeLog(string.Format("[{0}] Recv2 invalid slot={1} -> fail frame\r\n", DateTime.Now.ToString("HH:mm:ss"), b));
				SendDeleteFail(p, b);
				return;
			}
			string text;
			string text2;
			if (!TryUnpackString(e, out text) || !TryUnpackString(e, out text2))
			{
				SafeLog(string.Format("[{0}] Recv2 truncated credentials slot={1} -> fail frame\r\n", DateTime.Now.ToString("HH:mm:ss"), b));
				SendDeleteFail(p, b);
				return;
			}
			try
			{
				uint uidChk = 0u;
				string[] udChk = null;
				bool pwOk = (p.UserAcc != null && cGlobal.gUserDataBase != null && !string.IsNullOrEmpty(p.UserAcc.UserName)
					&& cGlobal.gUserDataBase.GetUserData(p.UserAcc.UserName, text, out uidChk, out udChk)
					&& uidChk == p.UserAcc.DataBaseID);
				bool cipherOk = (p.UserAcc != null && !string.IsNullOrEmpty(p.UserAcc.Cipher) && p.UserAcc.Cipher == text2);
				SafeLog(string.Format("[{0}] Recv2 slot={1} uid={2} pwOk={3} cipherOk={4}\r\n",
					DateTime.Now.ToString("HH:mm:ss"), b, (p.UserAcc != null ? p.UserAcc.DataBaseID : 0u), pwOk, cipherOk));
				if (pwOk && cipherOk && cGlobal.gCharacterDataBase != null)
				{
					uint num = ((b == 1) ? p.UserAcc.Character1ID : p.UserAcc.Character2ID);
					if (num == 0u)
					{
						SafeLog(string.Format("[{0}] Recv2 empty slot={1} charID=0 -> fail frame\r\n", DateTime.Now.ToString("HH:mm:ss"), b));
						SendDeleteFail(p, b);
						return;
					}
					SafeLog(string.Format("[{0}] deleting charID={1}\r\n", DateTime.Now.ToString("HH:mm:ss"), num));
					cGlobal.gCharacterDataBase.DeleteCharacter(num);
					SafeLog(string.Format("[{0}] DeleteCharacter OK, sending success frames\r\n", DateTime.Now.ToString("HH:mm:ss")));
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
					SafeLog(string.Format("[{0}] success frames sent\r\n", DateTime.Now.ToString("HH:mm:ss")));
				}
				else
				{
					SafeLog(string.Format("[{0}] delete rejected (pwOk={1} cipherOk={2}) -> fail frame\r\n", DateTime.Now.ToString("HH:mm:ss"), pwOk, cipherOk));
					SendDeleteFail(p, b);
				}
			}
			catch (Exception ex)
			{
				SafeLog(string.Format("[{0}] Recv2 EX: {1}\r\n{2}\r\n", DateTime.Now.ToString("HH:mm:ss"), ex.Message, ex.StackTrace));
				SendDeleteFail(p, b);
			}
		}

		private void Send_24_5(Player player, byte value)
		{
			if (player == null) return;
			player.Send(Tools.FromFormat("bbWb", 24, 5, (ushort)value, (byte)0));
		}
	}
}
