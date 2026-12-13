using System;
using System.IO;
using Game;

namespace Network.ActionCodes
{
	public class AC63 : AC
	{
		public override int ID
		{
			get
			{
				return 63;
			}
		}

		public override void ProcessPkt(Player p, RecievePacket r)
		{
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
			}
		}

		private void Recv0(ref Player p, RecievePacket r)
		{
			try
			{
				File.AppendAllText(System.ServerLog.LogPath("_ac63_debug.log"), "[" + DateTime.Now.ToString("HH:mm:ss") + "] Recv0 logout, name='" + p.CharName + "' slot=" + p.Slot + "\r\n");
			}
			catch
			{
			}
			try
			{
				if (!string.IsNullOrEmpty(p.CharName))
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
				cGlobal.gCharacterDataBase.OnCharacterLeave(p);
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
			p.UserAcc.UserName = "";
			p.UserAcc.DataBaseID = 0u;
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
			try
			{
				byte b = e.Unpack8();
				if (b < 1 || b > 2)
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
					cGlobal.gWorld.OnLogin(p);
				}
			}
			catch (Exception ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "Recv2", "d:\\Wonderland-Private-Server-Develop\\Src\\Network\\ActionCodes\\AC63.cs", 119));
				throw;
			}
		}

		private void Recv4(ref Player p, RecievePacket r)
		{
			try
			{
				int num = 0;
				ushort num2 = r.Unpack16();
				string text = r.UnpackString();
				string text2 = r.UnpackString();
				text = text.ToLower();
				string[] userData = null;
				byte b = r.Unpack8();
				byte b2 = r.Unpack8();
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
				if (num == 0 && (text.Length < 4 || text.Length > 14))
				{
					num = 1;
				}
				else if (num == 0 && (text2.Length < 4 || text2.Length > 14))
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
					uint userID = 0u;
					if (cGlobal.gUserDataBase.GetUserData(text, text2, out userID, out userData))
					{
						if ((p.UserAcc.DataBaseID = userID) != 0)
						{
							if (cGlobal.gLoginServer.IsOnline(p.UserAcc.UserID))
							{
								num = 2;
							}
							else if (userData != null)
							{
								p.UserAcc.UserName = userData[0];
								p.UserAcc.Cipher = userData[1];
								int imVal = 0;
								int.TryParse(userData[2], out imVal);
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
					var c1 = cGlobal.gCharacterDataBase.GetCharacterData(p.UserAcc.Character1ID).ToArray();
					if (c1 != null) sendPacket.PackArray(c1);
					var c2 = cGlobal.gCharacterDataBase.GetCharacterData(p.UserAcc.Character2ID).ToArray();
					if (c2 != null) sendPacket.PackArray(c2);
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
					cGlobal.gLoginServer.Disconnect(p.UserAcc.UserID);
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
			catch (Exception)
			{
				throw;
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
