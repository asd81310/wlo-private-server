using System;
using System.IO;
using System.Text;
using Game;
using Game.Code;
using RCLibrary.Core.Networking;

namespace Network.ActionCodes
{
	public class AC09 : AC
	{
		public override int ID
		{
			get
			{
				return 9;
			}
		}

		public override void ProcessPkt(Player r, RecievePacket p)
		{
			switch (p.Unpack8())
			{
			case 1:
				Recv1(ref r, p);
				break;
			case 2:
				Recv2(r, p);
				break;
				default:
					PacketTrace.Unhandled(r, p, "AC09 switch has no case for this sub");
					break;
			}
		}

		private void Recv1(ref Player tp, RecievePacket e)
		{
			try
			{
				try { File.AppendAllText(System.ServerLog.LogPath("_ac09_debug.log"), "[" + DateTime.Now.ToString("HH:mm:ss") + "] Recv1 start Slot=" + tp.Slot + " CharID=" + tp.CharID + " DBID=" + tp.UserAcc.DataBaseID + "\r\n"); } catch { }
				tp.Eqs.Body = (BodyStyle)e.Unpack16();
				tp.Eqs.Head = (byte)e.Unpack16();
				tp.HairColor = e.Unpack16();
				tp.SkinColor = e.Unpack16();
				tp.ClothingColor = e.Unpack16();
				tp.EyeColor = e.Unpack16();
				tp.Eqs.Element = (Affinity)e.Unpack8();
				tp.Eqs.Str = e.Unpack8();
				tp.Eqs.Agi = e.Unpack8();
				tp.Eqs.Wis = e.Unpack8();
				tp.Eqs.Int = e.Unpack8();
				tp.Eqs.Con = e.Unpack8();
				if (string.IsNullOrEmpty(tp.UserAcc.Cipher))
				{
					string cipher = e.UnpackString();
					if (cipher.Length < 6 || cipher.Length > 14)
					{
						cGlobal.gCharacterDataBase.unLockName(tp.CharName);
						tp.Send(Tools.FromFormat("bb", 0, 30));
						return;
					}
					tp.UserAcc.Cipher = cipher;
				}
				tp.SetBeginnerOutfit();
				tp.FillHP();
				tp.FillSP();
				tp.Settings.ChannelCode = ChannelCodeType.localchannel | ChannelCodeType.whisperchannel | ChannelCodeType.teamchannel | ChannelCodeType.guildchannel | ChannelCodeType.worldchannel;
				tp.Settings.TRADABLE = true;
				tp.Settings.PKABLE = false;
				tp.Settings.JOINABLE = true;
				tp.Eqs.TotalExp = 6L;
				tp.LoginMap = 10001;
				tp.CurX = 674;
				tp.CurY = 1067;
				tp.SetGold(10000);
				try { File.AppendAllText(System.ServerLog.LogPath("_ac09_debug.log"), "[" + DateTime.Now.ToString("HH:mm:ss") + "] Recv1 parsed, WriteNewPlayer call\r\n"); } catch { }
				if (cGlobal.gCharacterDataBase.WriteNewPlayer(tp.CharID, tp))
				{
					try { File.AppendAllText(System.ServerLog.LogPath("_ac09_debug.log"), "[" + DateTime.Now.ToString("HH:mm:ss") + "] WriteNewPlayer OK CharID=" + tp.CharID + " Slot=" + tp.Slot + " DBID=" + tp.UserAcc.DataBaseID + "\r\n"); } catch { }
					cGlobal.gUserDataBase.Update_Player_ID(tp.UserAcc.DataBaseID, tp.CharID, tp.Slot);
					try { File.AppendAllText(System.ServerLog.LogPath("_ac09_debug.log"), "[" + DateTime.Now.ToString("HH:mm:ss") + "] Update_Player_ID OK\r\n"); } catch { }
					cGlobal.gUserDataBase.UpdateUser(tp.UserAcc.DataBaseID, tp.UserAcc.Cipher);
					try { File.AppendAllText(System.ServerLog.LogPath("_ac09_debug.log"), "[" + DateTime.Now.ToString("HH:mm:ss") + "] UpdateUser OK, OnLogin call\r\n"); } catch { }
					cGlobal.gWorld.OnLogin(tp);
					try { File.AppendAllText(System.ServerLog.LogPath("_ac09_debug.log"), "[" + DateTime.Now.ToString("HH:mm:ss") + "] OnLogin done\r\n"); } catch { }
					return;
				}
				cGlobal.gCharacterDataBase.unLockName(tp.CharName);
				throw new Exception("unable to write player");
			}
			catch (Exception ex)
			{
				cGlobal.gCharacterDataBase.unLockName(tp.CharName);
				try { File.AppendAllText(System.ServerLog.LogPath("_ac09_debug.log"), string.Concat("[", DateTime.Now.ToString("HH:mm:ss"), "] RECV1 ERR: ", ex, "\r\n")); } catch { }
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "Recv1", "d:\\Wonderland-Private-Server-Develop\\Src\\Network\\ActionCodes\\AC09.cs", 96));
				tp.Send(Tools.FromFormat("bb", 0, 30));
			}
		}

		private void Recv2(Player tp, RecievePacket e)
		{
			if (!string.IsNullOrEmpty(tp.CharName))
			{
				cGlobal.gCharacterDataBase.unLockName(tp.CharName);
				tp.CharName = "";
			}
			string text = e.UnpackStringN();
			int byteLen = string.IsNullOrEmpty(text) ? 0 : Encoding.GetEncoding(950).GetByteCount(text);
			if (byteLen < 4 || byteLen > 14 || !cGlobal.gCharacterDataBase.LockName(tp.UserAcc.DataBaseID, text))
			{
				tp.Send(Tools.FromFormat("bbb", 9, 3, 1));
			}
			else
			{
				tp.CharName = text;
				tp.Send(Tools.FromFormat("bbb", 9, 3, 0));
			}
		}
	}
}
