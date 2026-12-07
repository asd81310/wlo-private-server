using System;
using Game;
using Game.Maps;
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
					try
					{
						num2 = ushort.Parse(array[2]);
					}
					catch
					{
					}
					if (num > 2)
					{
						try
						{
							amt = byte.Parse(array[3]);
						}
						catch
						{
						}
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
				default:
				{
					PacketBuilder packetBuilder = new PacketBuilder();
					packetBuilder.Begin(17652);
					packetBuilder.Add((byte)2);
					packetBuilder.Add((byte)2);
					packetBuilder.Add(p.CharID);
					packetBuilder.Add(text, true);
					p.CurMap.Broadcast(new SendPacket(packetBuilder.End()), "Ex", p.CharID);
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
