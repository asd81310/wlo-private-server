using System;
using System.Collections.Generic;
using System.IO;
using DataFiles;
using Game;
using Network;
using Network.ActionCodes;

namespace Wonderland_Private_Server.ActionCodes
{
	public class AC75 : AC
	{
		private class MallItem
		{
			public ushort ItemID;

			public byte Count;

			public ushort Cost;

			public byte Category;

			public ushort Order;
		}

		private static readonly MallItem[] MallItems = new MallItem[4]
		{
			new MallItem
			{
				ItemID = 16401,
				Count = 1,
				Cost = 10,
				Category = 4,
				Order = 10
			},
			new MallItem
			{
				ItemID = 18368,
				Count = 1,
				Cost = 20,
				Category = 4,
				Order = 20
			},
			new MallItem
			{
				ItemID = 20400,
				Count = 1,
				Cost = 30,
				Category = 4,
				Order = 30
			},
			new MallItem
			{
				ItemID = 23529,
				Count = 1,
				Cost = 40,
				Category = 4,
				Order = 40
			}
		};

		public override int ID
		{
			get
			{
				return 75;
			}
		}

		public override void ProcessPkt(Player r, RecievePacket p)
		{
			byte b = p.Unpack8();
			try
			{
				File.AppendAllText(System.ServerLog.LogPath("_ac75_debug.log"), string.Format("[{0}] AC75 sub={1}\r\n", DateTime.Now.ToString("HH:mm:ss"), b));
			}
			catch
			{
			}
			switch (b)
			{
			case 1:
			case 5:
				Buy(r, p);
				return;
			case 2:
				SendCatalogAndBalance(r);
				return;
			case 3:
				SendBalance(r);
				return;
				default:
					PacketTrace.Unhandled(r, p, "AC75 switch has no case for this sub");
					break;
			}
			r.Send(Tools.FromFormat("bb", 20, 8));
		}

		internal static SendPacket CatalogPacket()
		{
			SendPacket sendPacket = new SendPacket(17652);
			sendPacket.Pack8(75);
			sendPacket.Pack8(1);
			sendPacket.Pack16((ushort)MallItems.Length);
			MallItem[] mallItems = MallItems;
			foreach (MallItem mallItem in mallItems)
			{
				sendPacket.Pack16(mallItem.ItemID);
				sendPacket.Pack16(mallItem.Cost);
				sendPacket.Pack8(0);
				sendPacket.Pack8(3);
				sendPacket.Pack8(mallItem.Count);
				sendPacket.Pack8(0);
				sendPacket.Pack16(0);
			}
			return sendPacket;
		}

		internal static SendPacket BalancePacket(byte sub, int points)
		{
			SendPacket sendPacket = new SendPacket(17652);
			sendPacket.Pack8(75);
			sendPacket.Pack8(sub);
			sendPacket.Pack32((uint)Math.Max(0, points));
			sendPacket.Pack32(0u);
			sendPacket.Pack16(0);
			sendPacket.Pack8(0);
			return sendPacket;
		}

		internal static void SendCatalogAndBalance(Player r)
		{
			r.Send(CatalogPacket());
			r.Send(Tools.FromFormat("bbb", 75, 7, 1));
			SendBalance(r);
		}

		internal static void SendBalance(Player r)
		{
			int num = 0;
			try
			{
				num = ((r.UserAcc != null) ? r.UserAcc.IM : 0);
			}
			catch
			{
				num = 0;
			}
			r.Send(BalancePacket(3, num));
			r.Send(BalancePacket(9, num));
		}

		private void Buy(Player r, RecievePacket p)
		{
			if (r == null || r.UserAcc == null || r.Inv == null)
			{
				return;
			}
			byte b = 0;
			try
			{
				b = p.Unpack8();
			}
			catch
			{
			}
			if (b < 1 || b > 7 || p.GetPtr() + b * 6 > p.Count)
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac75_debug.log"), string.Format("[{0}] buy bad rows={1}\r\n", DateTime.Now.ToString("HH:mm:ss"), b));
				}
				catch
				{
				}
				r.Send(Tools.FromFormat("bb", 20, 8));
				return;
			}
			List<Tuple<MallItem, byte>> list = new List<Tuple<MallItem, byte>>();
			long num = 0L;
			for (int i = 0; i < b; i++)
			{
				ushort num2 = p.Unpack16();
				byte b2 = p.Unpack8();
				byte b3 = p.Unpack8();
				ushort num3 = p.Unpack16();
				MallItem mallItem = null;
				MallItem[] mallItems = MallItems;
				foreach (MallItem mallItem2 in mallItems)
				{
					if (mallItem2.ItemID == num2)
					{
						mallItem = mallItem2;
						break;
					}
				}
				if (mallItem == null || b3 == 0)
				{
					try
					{
						File.AppendAllText(System.ServerLog.LogPath("_ac75_debug.log"), string.Format("[{0}] buy reject unknown item={1} cat={2} qty={3} order={4}\r\n", DateTime.Now.ToString("HH:mm:ss"), num2, b2, b3, num3));
					}
					catch
					{
					}
					Receipt(r, list, false);
					return;
				}
				num += (long)mallItem.Cost * (long)b3;
				list.Add(Tuple.Create(mallItem, b3));
			}
			int num4 = 0;
			try
			{
				num4 = r.UserAcc.IM;
			}
			catch
			{
				num4 = 0;
			}
			if (num4 < num)
			{
				Receipt(r, list, false);
				SendBalance(r);
				return;
			}
			List<KeyValuePair<ushort, int>> batch = new List<KeyValuePair<ushort, int>>(list.Count);
			foreach (Tuple<MallItem, byte> item in list)
			{
				PhxItemInfo phxItemInfo = null;
				try
				{
					phxItemInfo = cGlobal.ItemDatManager.GetItemByID(item.Item1.ItemID);
				}
				catch
				{
					phxItemInfo = null;
				}
				if (phxItemInfo == null || phxItemInfo.ItemID == 0)
				{
					try
					{
						File.AppendAllText(System.ServerLog.LogPath("_ac75_debug.log"), string.Format("[{0}] buy reject missing itemid={1}\r\n", DateTime.Now.ToString("HH:mm:ss"), item.Item1.ItemID));
					}
					catch
					{
					}
					Receipt(r, list, false);
					return;
				}
				int grantCount = Math.Max(1, (int)item.Item1.Count) * (int)item.Item2;
				batch.Add(new KeyValuePair<ushort, int>(item.Item1.ItemID, grantCount));
			}
			if (!r.Inv.CanAddBatch(batch))
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac75_debug.log"), string.Format("[{0}] buy reject insufficient bag space\r\n", DateTime.Now.ToString("HH:mm:ss")));
				}
				catch
				{
				}
				Receipt(r, list, false);
				SendBalance(r);
				return;
			}
			int newIm = num4 - (int)num;
			bool dbOk = false;
			try
			{
				dbOk = cGlobal.gUserDataBase.UpdateUser(r.UserAcc.DataBaseID, null, newIm);
			}
			catch (Exception ex)
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac75_debug.log"), string.Format("[{0}] buy DB update EX {1}\r\n", DateTime.Now.ToString("HH:mm:ss"), ex.Message));
				}
				catch
				{
				}
				dbOk = false;
			}
			if (!dbOk)
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac75_debug.log"), string.Format("[{0}] buy DB update FAIL -> abort without deducting\r\n", DateTime.Now.ToString("HH:mm:ss")));
				}
				catch
				{
				}
				Receipt(r, list, false);
				SendBalance(r);
				return;
			}
			r.UserAcc.IM = newIm;
			try
			{
				File.AppendAllText(System.ServerLog.LogPath("_ac75_debug.log"), string.Format("[{0}] buy deduct im={1} total={2}\r\n", DateTime.Now.ToString("HH:mm:ss"), r.UserAcc.IM, num));
			}
			catch
			{
			}
			foreach (KeyValuePair<ushort, int> grant in batch)
			{
				int rem = grant.Value;
				while (rem > 0)
				{
					byte chunk = (byte)Math.Min(rem, 255);
					r.Inv.AddItem(grant.Key, chunk);
					rem -= chunk;
				}
			}
			Receipt(r, list, true);
			SendBalance(r);
		}

		private void Receipt(Player r, List<Tuple<MallItem, byte>> cart, bool success)
		{
			byte nVal = (byte)(success ? 1u : 0u);
			foreach (Tuple<MallItem, byte> item in cart)
			{
				SendPacket sendPacket = new SendPacket(17652);
				sendPacket.Pack8(75);
				sendPacket.Pack8(4);
				sendPacket.Pack16(item.Item1.ItemID);
				sendPacket.Pack8(item.Item1.Category);
				sendPacket.Pack8(item.Item2);
				sendPacket.Pack16(item.Item1.Order);
				sendPacket.Pack8(nVal);
				r.Send(sendPacket);
			}
		}
	}
}
