using System;
using System.Text;
using Game;
using Game.Maps;
using Network;
using RCLibrary.Core.Networking;

namespace Network.ActionCodes
{
	public class AC02 : AC
	{
		public override int ID
		{
			get
			{
				return 2;
			}
		}

		public override void ProcessPkt(Player r, RecievePacket p)
		{
			byte b = p.Unpack8();
			if (b == 2)
			{
				Recv2(r, p);
			}
		}

		private void Recv1(Player p, RecievePacket r)
		{
		}

		private void Recv2(Player p, RecievePacket r)
		{
			try
			{
				string text = r.UnpackStringN();
				string[] array = text.Split(' ');
				if (array.Length < 1)
				{
					return;
				}
				switch (array[0])
				{
				case ":item":
				{
					if (array.Length < 2)
					{
						break;
					}
					string text2 = array[1];
					if (text2 == null || !(text2 == "add"))
					{
						break;
					}
					byte amt = 1;
					int num = array.Length;
					ushort num2 = 0;
					if (num <= 2)
					{
						break;
					}
					ushort.TryParse(array[2], out num2);
					if (num2 == 0)
					{
						break;
					}
					if (num > 3)
					{
						byte.TryParse(array[3], out amt);
						if (amt == 0) amt = 1;
					}
					ushort num3 = num2;
					if (num3 == 34076)
					{
						if (!p.Inv.ContainsItem(34076) && !p.Eqs.IsEquipped(34076))
						{
							p.Inv.AddItem(num2, amt);
						}
					}
					else
					{
						p.Inv.AddItem(num2, amt);
					}
					break;
				}
				case ":warp":
					try
					{
						WarpData warpData = new WarpData();
						warpData.DstMap = ushort.Parse(array[1]);
						warpData.DstX_Axis = ushort.Parse(array[2]);
						warpData.DstY_Axis = ushort.Parse(array[3]);
						p.CurMap.Teleport(TeleportType.CmD, p, 0, warpData);
						break;
					}
					catch
					{
						break;
					}
				case ":battle":
					try
					{
						System.Collections.Generic.List<DataFiles.NpcInfo> mobs = new System.Collections.Generic.List<DataFiles.NpcInfo>();
						if (array.Length > 1)
						{
							ushort npcId = ushort.Parse(array[1]);
							DataFiles.NpcInfo one = DataFiles.NpcDatLoader.Get(npcId);
							if (one != null)
							{
								mobs.Add(one);
							}
						}
						if (mobs.Count == 0)
						{
							ushort mapId = (ushort)(p.CurMap != null ? p.CurMap.MapID : 10001u);
							mobs = DataFiles.NpcDatLoader.PickWildMobs(mapId, p.Level, new Random());
						}
						Server.BattleManager.StartWildBattle(p, mobs, 140);
						break;
					}
					catch
					{
						break;
					}
				case ":btest":
					try
					{
						int v = (array.Length > 1) ? int.Parse(array[1]) : 1;
						System.Collections.Generic.List<DataFiles.NpcInfo> mobs = new System.Collections.Generic.List<DataFiles.NpcInfo>();
						DataFiles.NpcInfo jelly = DataFiles.NpcDatLoader.Get(17001) ?? DataFiles.NpcDatLoader.Get(11001);
						if (jelly != null) mobs.Add(jelly);
						Server.BattleManager.StartWildBattleVariant(p, mobs, 140, v);
						break;
					}
					catch
					{
						break;
					}
				case ":bround":
					try
					{
						int rm = (array.Length > 1) ? int.Parse(array[1]) : 1;
						Server.BattleManager.TestRoundMode(p, rm);
						break;
					}
					catch
					{
						break;
					}
				case ":rtest":
					try
					{
						int rm = (array.Length > 1) ? int.Parse(array[1]) : 1;
						Server.BattleManager.TestRoundPacket(p, rm);
						break;
					}
					catch
					{
						break;
					}
				case ":mtest":
					try
					{
						int mv = (array.Length > 1) ? int.Parse(array[1]) : 1;
						ushort cid = (array.Length > 2) ? ushort.Parse(array[2]) : (ushort)13;
						ushort tx = (ushort)Math.Max(40, p.CurX - 60);
						ushort ty = (ushort)Math.Max(40, p.CurY - 40);
						Network.SendPacket mp = new Network.SendPacket(17652);
						if (mv == 1) { mp.Pack8(22); mp.Pack8(1); mp.Pack16(cid); mp.Pack8(2); mp.Pack16(tx); mp.Pack16(ty); }
						else if (mv == 2) { mp.Pack8(22); mp.Pack8(2); mp.Pack16(cid); mp.Pack16(tx); mp.Pack16(ty); }
						else if (mv == 3) { mp.Pack8(22); mp.Pack8(2); mp.Pack16(cid); mp.Pack8(2); mp.Pack16(tx); mp.Pack16(ty); }
						else { mp.Pack8(22); mp.Pack8(1); mp.Pack8((byte)cid); mp.Pack8(2); mp.Pack16(tx); mp.Pack16(ty); }
						p.Send(mp);
						break;
					}
					catch
					{
						break;
					}
				case ":heal":
					p.FillHP();
					p.FillSP();
					p.Send8_1(false);
					break;
				case ":quest":
					try
					{
						if (array.Length >= 4 && array[1] == "set")
						{
							ushort qFlag = 0;
							int qVal = 0;
							ushort.TryParse(array[2], out qFlag);
							int.TryParse(array[3], out qVal);
							if (qFlag > 0)
							{
								p.SetQuestFlag(qFlag, qVal);
								if (cGlobal.gCharacterDataBase != null && p.CharID > 0)
								{
									cGlobal.gCharacterDataBase.SaveQuestFlag(p.CharID, qFlag, qVal);
								}
							}
						}
						break;
					}
					catch
					{
						break;
					}
				default:
				{
					if (p.CurMap == null) break;
					SendPacket chatPkt = new SendPacket(17652);
					chatPkt.Pack8(2);
					chatPkt.Pack8(2);
					chatPkt.Pack32(p.CharID);
					byte[] msgBytes = Encoding.GetEncoding(950).GetBytes(text ?? "");
					if (msgBytes.Length > 0) chatPkt.PackArray(msgBytes);
					p.CurMap.Broadcast(chatPkt, "Ex", p.CharID);
					break;
				}
				}
			}
			catch (Exception ex)
			{
				log.Error(ex.Message, ex);
			}
		}
	}
}
