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
		private const int Recv1MinPayloadBytes = 18;
		private const int MaxInitialStatSum = 50;

		public override int ID
		{
			get
			{
				return 9;
			}
		}

		public static bool IsValidCharName(string name)
		{
			if (string.IsNullOrWhiteSpace(name))
			{
				return false;
			}
			for (int i = 0; i < name.Length; i++)
			{
				if (char.IsControl(name[i]))
				{
					return false;
				}
			}
			int byteLen = Encoding.GetEncoding(950).GetByteCount(name);
			return byteLen >= 4 && byteLen <= 14;
		}

		public static bool IsValidCreateStats(ushort body, byte element, byte str, byte agi, byte wis, byte intl, byte con)
		{
			if (body < (ushort)BodyStyle.Small_Male || body > (ushort)BodyStyle.Big_Female)
			{
				return false;
			}
			if (element < (byte)Affinity.Earth || element > (byte)Affinity.Wind)
			{
				return false;
			}
			if (str < 1 || agi < 1 || wis < 1 || intl < 1 || con < 1)
			{
				return false;
			}
			int total = (int)str + (int)agi + (int)wis + (int)intl + (int)con;
			if (total > MaxInitialStatSum)
			{
				return false;
			}
			return true;
		}

		private static void SafeUnlockName(string name)
		{
			if (string.IsNullOrEmpty(name) || cGlobal.gCharacterDataBase == null)
			{
				return;
			}
			try
			{
				cGlobal.gCharacterDataBase.unLockName(name);
			}
			catch
			{
			}
		}

		public override void ProcessPkt(Player r, RecievePacket p)
		{
			if (r == null || p == null || p.Buffer == null || p.GetPtr() >= p.Buffer.Length)
			{
				return;
			}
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
			if (tp == null || tp.UserAcc == null || tp.UserAcc.DataBaseID == 0u || e == null || e.Buffer == null || tp.Eqs == null || tp.Settings == null)
			{
				return;
			}
			try
			{
				try { File.AppendAllText(System.ServerLog.LogPath("_ac09_debug.log"), "[" + DateTime.Now.ToString("HH:mm:ss") + "] Recv1 start Slot=" + tp.Slot + " CharID=" + tp.CharID + " DBID=" + tp.UserAcc.DataBaseID + "\r\n"); } catch { }
				if ((tp.Slot != 1 && tp.Slot != 2) || !IsValidCharName(tp.CharName))
				{
					SafeUnlockName(tp.CharName);
					tp.Send(Tools.FromFormat("bb", 0, 30));
					return;
				}
				if (e.Buffer.Length - e.GetPtr() < Recv1MinPayloadBytes)
				{
					SafeUnlockName(tp.CharName);
					tp.Send(Tools.FromFormat("bb", 0, 30));
					return;
				}
				ushort bodyRaw = e.Unpack16();
				ushort headRaw = e.Unpack16();
				ushort hairColor = e.Unpack16();
				ushort skinColor = e.Unpack16();
				ushort clothingColor = e.Unpack16();
				ushort eyeColor = e.Unpack16();
				byte elemRaw = e.Unpack8();
				byte str = e.Unpack8();
				byte agi = e.Unpack8();
				byte wis = e.Unpack8();
				byte intl = e.Unpack8();
				byte con = e.Unpack8();
				if (!IsValidCreateStats(bodyRaw, elemRaw, str, agi, wis, intl, con))
				{
					SafeUnlockName(tp.CharName);
					tp.Send(Tools.FromFormat("bb", 0, 30));
					return;
				}
				string newCipher = null;
				if (string.IsNullOrEmpty(tp.UserAcc.Cipher))
				{
					if (e.GetPtr() >= e.Buffer.Length)
					{
						SafeUnlockName(tp.CharName);
						tp.Send(Tools.FromFormat("bb", 0, 30));
						return;
					}
					int cipherByteLen = e.Buffer[e.GetPtr()];
					if (e.GetPtr() + 1 + cipherByteLen > e.Buffer.Length)
					{
						SafeUnlockName(tp.CharName);
						tp.Send(Tools.FromFormat("bb", 0, 30));
						return;
					}
					string cipher = e.UnpackString();
					if (string.IsNullOrWhiteSpace(cipher) || cipher.Length < 6 || cipher.Length > 14)
					{
						SafeUnlockName(tp.CharName);
						tp.Send(Tools.FromFormat("bb", 0, 30));
						return;
					}
					newCipher = cipher;
				}
				tp.Eqs.Body = (BodyStyle)bodyRaw;
				tp.Eqs.Head = (byte)headRaw;
				tp.HairColor = hairColor;
				tp.SkinColor = skinColor;
				tp.ClothingColor = clothingColor;
				tp.EyeColor = eyeColor;
				tp.Eqs.Element = (Affinity)elemRaw;
				tp.Eqs.Str = str;
				tp.Eqs.Agi = agi;
				tp.Eqs.Wis = wis;
				tp.Eqs.Int = intl;
				tp.Eqs.Con = con;
				if (newCipher != null)
				{
					tp.UserAcc.Cipher = newCipher;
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
				if (cGlobal.gCharacterDataBase != null && cGlobal.gCharacterDataBase.WriteNewPlayer(tp.CharID, tp))
				{
					try { File.AppendAllText(System.ServerLog.LogPath("_ac09_debug.log"), "[" + DateTime.Now.ToString("HH:mm:ss") + "] WriteNewPlayer OK CharID=" + tp.CharID + " Slot=" + tp.Slot + " DBID=" + tp.UserAcc.DataBaseID + "\r\n"); } catch { }
					if (cGlobal.gUserDataBase != null)
					{
						cGlobal.gUserDataBase.Update_Player_ID(tp.UserAcc.DataBaseID, tp.CharID, tp.Slot);
						try { File.AppendAllText(System.ServerLog.LogPath("_ac09_debug.log"), "[" + DateTime.Now.ToString("HH:mm:ss") + "] Update_Player_ID OK\r\n"); } catch { }
						cGlobal.gUserDataBase.UpdateUser(tp.UserAcc.DataBaseID, tp.UserAcc.Cipher);
						try { File.AppendAllText(System.ServerLog.LogPath("_ac09_debug.log"), "[" + DateTime.Now.ToString("HH:mm:ss") + "] UpdateUser OK, OnLogin call\r\n"); } catch { }
					}
					if (cGlobal.gWorld != null)
					{
						cGlobal.gWorld.OnLogin(tp);
					}
					try { File.AppendAllText(System.ServerLog.LogPath("_ac09_debug.log"), "[" + DateTime.Now.ToString("HH:mm:ss") + "] OnLogin done\r\n"); } catch { }
					return;
				}
				SafeUnlockName(tp.CharName);
				throw new Exception("unable to write player");
			}
			catch (Exception ex)
			{
				SafeUnlockName(tp.CharName);
				try { File.AppendAllText(System.ServerLog.LogPath("_ac09_debug.log"), string.Concat("[", DateTime.Now.ToString("HH:mm:ss"), "] RECV1 ERR: ", ex, "\r\n")); } catch { }
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "Recv1", "d:\\Wonderland-Private-Server-Develop\\Src\\Network\\ActionCodes\\AC09.cs", 96));
				try { tp.Send(Tools.FromFormat("bb", 0, 30)); } catch { }
			}
		}

		private void Recv2(Player tp, RecievePacket e)
		{
			if (tp == null || tp.UserAcc == null || tp.UserAcc.DataBaseID == 0u || e == null || e.Buffer == null)
			{
				return;
			}
			try
			{
				if (!string.IsNullOrEmpty(tp.CharName))
				{
					SafeUnlockName(tp.CharName);
					tp.CharName = "";
				}
				if (e.GetPtr() >= e.Buffer.Length)
				{
					tp.Send(Tools.FromFormat("bbb", 9, 3, 1));
					return;
				}
				string text = e.UnpackStringN();
				if (!IsValidCharName(text) || cGlobal.gCharacterDataBase == null || !cGlobal.gCharacterDataBase.LockName(tp.UserAcc.DataBaseID, text))
				{
					tp.Send(Tools.FromFormat("bbb", 9, 3, 1));
				}
				else
				{
					tp.CharName = text;
					tp.Send(Tools.FromFormat("bbb", 9, 3, 0));
				}
			}
			catch (Exception ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "Recv2", "AC09.cs", 215));
				try { tp.Send(Tools.FromFormat("bbb", 9, 3, 1)); } catch { }
			}
		}
	}
}
