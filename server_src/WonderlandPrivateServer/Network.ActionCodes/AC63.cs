using System;
using System.IO;
using System.Text;
using Game;

namespace Network.ActionCodes
{
	public class AC63 : AC
	{
		public const int MinCredentialLength = 4;
		public const int MaxCredentialLength = 14;

		public override int ID
		{
			get
			{
				return 63;
			}
		}

		public static bool IsValidCredential(string value)
		{
			if (string.IsNullOrWhiteSpace(value))
			{
				return false;
			}
			if (value.Length < MinCredentialLength || value.Length > MaxCredentialLength)
			{
				return false;
			}
			for (int i = 0; i < value.Length; i++)
			{
				if (char.IsControl(value[i]) || char.IsWhiteSpace(value[i]))
				{
					return false;
				}
			}
			int byteLen = Encoding.GetEncoding(950).GetByteCount(value);
			return byteLen >= MinCredentialLength && byteLen <= MaxCredentialLength;
		}

		private static bool TryUnpackString(RecievePacket r, out string value)
		{
			value = null;
			if (r == null || r.Buffer == null || r.GetPtr() >= r.Buffer.Length)
			{
				return false;
			}
			int len = r.Buffer[r.GetPtr()];
			if (r.GetPtr() + 1 + len > r.Buffer.Length)
			{
				return false;
			}
			value = r.UnpackString();
			return true;
		}

		public override void ProcessPkt(Player p, RecievePacket r)
		{
			if (p == null || r == null || r.Buffer == null || r.GetPtr() >= r.Buffer.Length)
			{
				return;
			}
			switch (r.Unpack8())
			{
			case 0:
				Recv0(ref p, r);
				break;
			case 2:
				Recv2(ref p, r);
				break;
			case 4:
				Recv4(ref p, r);
				break;
			case 1:
			case 3:
				break;
			default:
				PacketTrace.Unhandled(p, r, "AC63 switch has no case for this sub");
				break;
			}
		}

		private void Recv0(ref Player p, RecievePacket r)
		{
			if (p == null)
			{
				return;
			}
			try
			{
				File.AppendAllText(System.ServerLog.LogPath("_ac63_debug.log"), "[" + DateTime.Now.ToString("HH:mm:ss") + "] Recv0 logout, name='" + p.CharName + "' slot=" + p.Slot + "\r\n");
			}
			catch
			{
			}
			try
			{
				if (!string.IsNullOrEmpty(p.CharName) && cGlobal.gCharacterDataBase != null)
				{
					cGlobal.gCharacterDataBase.unLockName(p.CharName);
				}
			}
			catch (Exception ex)
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac63_debug.log"), "[" + DateTime.Now.ToString("HH:mm:ss") + "] unLockName EX: " + ex.Message + "\r\n");
				}
				catch
				{
				}
			}
			try { Server.QuestEventEngine.ClearPlayerState(p.CharID); } catch { }
			try
			{
				Server.BattleManager.ForceClear(p.CharID);
			}
			catch
			{
			}
			try { Server.PartyManager.OnPlayerDisconnect(p.CharID); } catch { }
			try { Server.TradeManager.OnPlayerDisconnect(p.CharID); } catch { }
			try { if (p.Tent != null) p.Tent.Close(); } catch { }
			try { Wonderland_Private_Server.ActionCodes.AC14.NotifyOnlineStatus(p, false); } catch { }
			try
			{
				GameMap gm = p.CurMap as GameMap;
				if (gm != null)
				{
					gm.RemovePlayer(p);
				}
			}
			catch
			{
			}
			try
			{
				if (cGlobal.gCharacterDataBase != null)
				{
					cGlobal.gCharacterDataBase.OnCharacterLeave(p);
				}
			}
			catch (Exception ex)
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac63_debug.log"), "[" + DateTime.Now.ToString("HH:mm:ss") + "] OnCharacterLeave EX: " + ex.Message + "\r\n");
				}
				catch
				{
				}
			}
			try { p.Clear(); } catch { }
			p.Slot = 0;
			if (p.UserAcc != null)
			{
				p.UserAcc.UserName = "";
				p.UserAcc.DataBaseID = 0u;
				p.UserAcc.GMlvl = 0;
			}
			try
			{
				p.Send(Tools.FromFormat("bb", 63, 3));
			}
			catch (Exception ex)
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac63_debug.log"), "[" + DateTime.Now.ToString("HH:mm:ss") + "] send EX: " + ex.Message + "\r\n");
				}
				catch
				{
				}
			}
			try
			{
				File.AppendAllText(System.ServerLog.LogPath("_ac63_debug.log"), "[" + DateTime.Now.ToString("HH:mm:ss") + "] Recv0 done\r\n");
			}
			catch
			{
			}
		}

		private void Recv3(ref Player p, RecievePacket r)
		{
		}

		private void Recv2(ref Player p, RecievePacket e)
		{
			if (p == null || e == null || e.Buffer == null || e.GetPtr() >= e.Buffer.Length)
			{
				return;
			}
			try
			{
				byte b = e.Unpack8();
				if (b < 1 || b > 2 || p.UserAcc == null || p.UserAcc.DataBaseID == 0u || cGlobal.gCharacterDataBase == null)
				{
					p.Send(Tools.FromFormat("bb", 0, 32));
					return;
				}
				p.Slot = b;
				if (!cGlobal.gCharacterDataBase.GetCharacterData((p.Slot == 1) ? p.UserAcc.Character1ID : p.UserAcc.Character2ID, ref p))
				{
					SendPacket sendPacket = new SendPacket(17652);
					sendPacket.Pack8(1);
					sendPacket.Pack8(3);
					sendPacket.PackBool(!string.IsNullOrEmpty(p.UserAcc.Cipher));
					p.Send(sendPacket);
				}
				else
				{
					SendPacket sendPacket = new SendPacket(17652);
					sendPacket.Pack8(63);
					sendPacket.Pack8(2);
					sendPacket.Pack32(p.UserAcc.UserID);
					p.Send(sendPacket);
					if (cGlobal.gWorld != null)
					{
						cGlobal.gWorld.OnLogin(p);
					}
				}
			}
			catch (Exception ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "Recv2", "d:\\Wonderland-Private-Server-Develop\\Src\\Network\\ActionCodes\\AC63.cs", 119));
				try { p.Send(Tools.FromFormat("bb", 0, 32)); } catch { }
			}
		}

		private void Recv4(ref Player p, RecievePacket r)
		{
			if (p == null || r == null || r.Buffer == null)
			{
				return;
			}
			try
			{
				int num = 0;
				ushort num2 = 0;
				string text = null;
				string text2 = null;
				string[] userData = null;
				byte b = 0;
				byte b2 = 0;

				if (r.Buffer.Length - r.GetPtr() < 2)
				{
					num = 1;
				}
				else
				{
					num2 = r.Unpack16();
					if (!TryUnpackString(r, out text) || !TryUnpackString(r, out text2))
					{
						num = 1;
					}
					else if (r.Buffer.Length - r.GetPtr() < 2)
					{
						num = 4;
					}
					else
					{
						b = r.Unpack8();
						b2 = r.Unpack8();
						char[] array = new char[20];
						if (b > 20 || r.GetPtr() + b > r.Buffer.Length)
						{
							num = 4;
						}
						else
						{
							Array.Copy(r.Buffer, r.GetPtr(), array, 0, b);
							for (int i = 0; i < b; i++)
							{
								array[i] = (char)((byte)array[i] ^ b2);
							}
							r.SetPtr(r.GetPtr() + b);
						}
					}
				}

				if (num == 0 && !IsValidCredential(text))
				{
					num = 1;
				}
				else if (num == 0 && !IsValidCredential(text2))
				{
					num = 1;
				}
				else if (num == 0 && num2 < 1096)
				{
					num = 3;
				}
				else if (num == 0 && (b < 2 || b > 15))
				{
					num = 4;
				}

				if (num == 0)
				{
					text = text.ToLower();
					uint userID = 0u;
					if (p.UserAcc == null || cGlobal.gUserDataBase == null)
					{
						num = 1;
					}
					else if (cGlobal.gUserDataBase.GetUserData(text, text2, out userID, out userData))
					{
						if ((p.UserAcc.DataBaseID = userID) != 0)
						{
							if (cGlobal.gLoginServer != null && cGlobal.gLoginServer.IsOnline(p.UserAcc.UserID))
							{
								num = 2;
							}
							else if (userData != null && userData.Length >= 3)
							{
								p.UserAcc.UserName = userData[0] ?? "";
								p.UserAcc.Cipher = userData[1] ?? "";
								int imVal = 0;
								if (!string.IsNullOrEmpty(userData[2]))
								{
									int.TryParse(userData[2], out imVal);
								}
								p.UserAcc.IM = imVal;
								int gmVal = 0;
								if (userData.Length > 3 && !string.IsNullOrEmpty(userData[3]))
								{
									int.TryParse(userData[3], out gmVal);
								}
								p.UserAcc.GMlvl = (gmVal < 0) ? 0 : gmVal;
							}
							else
							{
								num = 1;
							}
						}
						else
						{
							num = 1;
						}
					}
					else
					{
						num = 1;
					}
				}
				switch (num)
				{
				case 0:
				{
					SendPacket sendPacket = new SendPacket(17652);
					sendPacket.Pack8(63);
					sendPacket.Pack8(2);
					sendPacket.Pack32(p.UserAcc.UserID);
					p.Send(sendPacket);
					sendPacket = new SendPacket(17652);
					sendPacket.Pack8(63);
					sendPacket.Pack8(1);
					if (cGlobal.gCharacterDataBase != null)
					{
						var c1 = cGlobal.gCharacterDataBase.GetCharacterData(p.UserAcc.Character1ID).ToArray();
						if (c1 != null) sendPacket.PackArray(c1);
						var c2 = cGlobal.gCharacterDataBase.GetCharacterData(p.UserAcc.Character2ID).ToArray();
						if (c2 != null) sendPacket.PackArray(c2);
					}
					p.Send(sendPacket);
					p.Send(Tools.FromFormat("bb", 35, 11));
					break;
				}
				case 1:
					p.Send(Tools.FromFormat("bb", 63, 2));
					p.Send(Tools.FromFormat("bb", 1, 6));
					break;
				case 2:
					p.Send(Tools.FromFormat("bb", 63, 2));
					p.Send(Tools.FromFormat("bb", 0, 19));
					if (cGlobal.gLoginServer != null && p.UserAcc != null)
					{
						cGlobal.gLoginServer.Disconnect(p.UserAcc.UserID);
					}
					break;
				case 3:
				{
					SendPacket src = new SendPacket(17652);
					p.Send(Tools.FromFormat("bb", 0, 17));
					p.Send(src);
					break;
				}
				case 4:
				{
					SendPacket src = new SendPacket(17652);
					p.Send(Tools.FromFormat("bb", 0, 65));
					p.Send(src);
					break;
				}
				case 5:
				{
					SendPacket src = new SendPacket(17652);
					p.Send(Tools.FromFormat("bb", 1, 7));
					p.Send(src);
					break;
				}
				case 6:
				{
					SendPacket src = new SendPacket(17652);
					p.Send(Tools.FromFormat("bb", 0, 79));
					p.Send(src);
					break;
				}
				}
			}
			catch (Exception ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "Recv4", "d:\\Wonderland-Private-Server-Develop\\Src\\Network\\ActionCodes\\AC63.cs", 303));
				try
				{
					p.Send(Tools.FromFormat("bb", 63, 2));
					p.Send(Tools.FromFormat("bb", 1, 6));
				}
				catch
				{
				}
			}
		}

		private void Send_SingleByte_AC(ref Player player, byte ac, byte subac, object byteval)
		{
		}

		private void Send_SingleByte_AC(ref Player player, byte ac, object byteval)
		{
		}

		private void Send_57(string text, ref Player o)
		{
		}

		private void Send_24_5(Player player, byte value)
		{
		}

		private void Send_70_1(ref Player player, byte value, string name, ushort id)
		{
		}

		private void Send_23_140(ref Player player, byte val, double t)
		{
		}

		private void Send_25_44(ref Player player, byte val, double v)
		{
		}

		private void Send_5_13(ref Player player, byte value, ushort wVal)
		{
		}

		private void Send_5_24(ref Player player, byte Val, ushort wVal)
		{
		}
	}
}
