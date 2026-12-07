using System;
using System.IO;
using System.Linq;
using Game;
using Game.Code;
using Network;
using Network.ActionCodes;

namespace Wonderland_Private_Server.ActionCodes
{
	public class AC30 : AC
	{
		public override int ID
		{
			get
			{
				return 30;
			}
		}

		public override void ProcessPkt(Player p, RecievePacket r)
		{
			try
			{
				byte[] array = r.Buffer.ToArray();
				byte b = (byte)((array.Length > 5) ? array[5] : 0);
				byte[] array2 = new byte[0];
				if (array.Length > 6)
				{
					array2 = new byte[array.Length - 6];
					Array.Copy(array, 6, array2, 0, array2.Length);
				}
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac30_debug.log"), "[ac30] sub=" + b + " data=" + BitConverter.ToString(array2) + "\r\n");
				}
				catch
				{
				}
				switch (b)
				{
				default:
					return;
				case 1:
				{
					byte[] array3 = array2;
					foreach (byte b2 in array3)
					{
						if (b2 >= 1 && b2 <= 50)
						{
							TransferStorageToBag(p, b2);
						}
					}
					break;
				}
				case 2:
				{
					byte[] array3 = array2;
					foreach (byte b2 in array3)
					{
						if (b2 >= 1 && b2 <= 50)
						{
							TransferBagToStorage(p, b2);
						}
					}
					break;
				}
				case 3:
					if (array2.Length >= 2 && array2[0] >= 1 && array2[0] <= 50 && array2[1] >= 1 && array2[1] <= 50 && array2[0] != array2[1])
					{
						MoveInStorage(p, array2[0], array2[1]);
					}
					break;
				case 4:
					if (array2.Length >= 2 && array2[0] >= 1 && array2[0] <= 50 && array2[1] >= 1 && array2[1] <= 50)
					{
						DepositToSlot(p, array2[0], array2[1]);
					}
					break;
				case 5:
					if (array2.Length >= 2 && array2[0] >= 1 && array2[0] <= 50 && array2[1] >= 1 && array2[1] <= 50)
					{
						WithdrawToSlot(p, array2[0], array2[1]);
					}
					break;
				}
			}
			catch (Exception ex)
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac30_debug.log"), string.Concat("[ac30 catch] ", DateTime.Now.ToString("HH:mm:ss"), " ", ex, "\r\n"));
					return;
				}
				catch
				{
					return;
				}
			}
			try
			{
				File.AppendAllText(System.ServerLog.LogPath("_ac30_debug.log"), "[ac30 ok]\r\n");
			}
			catch
			{
			}
			SendStorageSnapshot(p);
		}

		private void TransferBagToStorage(Player p, byte bagSlot)
		{
			byte b = (byte)((p.Inv[bagSlot].ItemID != 0) ? p.Inv[bagSlot].Ammt : 0);
			Log("[ac30] transfer bag->stor slot=" + bagSlot + " invID=" + p.Inv[bagSlot].ItemID + " ammt=" + b);
			if (b != 0)
			{
				InvItem invItem = p.Inv.RemoveItem(bagSlot, b);
				if (invItem == null || invItem.ItemID == 0)
				{
					Log("[ac30] transfer FAILED null");
				}
				else
				{
					AddToStorage(p, invItem, b);
				}
			}
		}

		private void TransferStorageToBag(Player p, byte storSlot)
		{
			byte b = (byte)((p.Storage[storSlot].ItemID != 0) ? p.Storage[storSlot].Ammt : 0);
			Log("[ac30] transfer stor->bag slot=" + storSlot + " storID=" + p.Storage[storSlot].ItemID + " ammt=" + b);
			if (b != 0)
			{
				InvItem invItem = p.Storage.RemoveItem(storSlot, b, false);
				if (invItem == null || invItem.ItemID == 0)
				{
					Log("[ac30] withdraw FAILED null");
				}
				else
				{
					p.Inv.AddItem(invItem, 0);
				}
			}
		}

		private void MoveInStorage(Player p, byte from, byte to)
		{
			if (p.Storage[from].ItemID == 0)
			{
				return;
			}
			if (p.Storage[to].ItemID == p.Storage[from].ItemID)
			{
				int num = Math.Min(p.Storage[from].Ammt, 50 - p.Storage[to].Ammt);
				if (num > 0)
				{
					p.Storage[to].Ammt += (byte)num;
					p.Storage[from].Ammt -= (byte)num;
					if (p.Storage[from].Ammt == 0)
					{
						p.Storage[from].Clear();
					}
				}
			}
			else
			{
				InvItem invItem = new InvItem();
				invItem.CopyFrom(p.Storage[from]);
				p.Storage[from].CopyFrom(p.Storage[to]);
				p.Storage[to].CopyFrom(invItem);
			}
		}

		private void DepositToSlot(Player p, byte storSlot, byte bagSlot)
		{
			byte b = (byte)((p.Inv[bagSlot].ItemID != 0) ? p.Inv[bagSlot].Ammt : 0);
			if (b == 0)
			{
				return;
			}
			InvItem invItem = p.Inv.RemoveItem(bagSlot, b);
			if (invItem == null || invItem.ItemID == 0)
			{
				return;
			}
			if (p.Storage[storSlot].ItemID == 0)
			{
				p.Storage[storSlot].CopyFrom(invItem);
			}
			else if (p.Storage[storSlot].ItemID == invItem.ItemID)
			{
				int num = Math.Min(b, 50 - p.Storage[storSlot].Ammt);
				p.Storage[storSlot].Ammt += (byte)num;
				if (num < b)
				{
					p.Inv.AddItem(invItem, 0);
				}
			}
		}

		private void WithdrawToSlot(Player p, byte bagSlot, byte storSlot)
		{
			byte b = (byte)((p.Storage[storSlot].ItemID != 0) ? p.Storage[storSlot].Ammt : 0);
			if (b == 0)
			{
				return;
			}
			InvItem invItem = p.Storage.RemoveItem(storSlot, b, false);
			if (invItem == null || invItem.ItemID == 0)
			{
				return;
			}
			if (p.Inv[bagSlot].ItemID == 0 || p.Inv[bagSlot].ItemID == invItem.ItemID)
			{
				p.Inv.AddItem(invItem, bagSlot);
				return;
			}
			int num = p.Inv.AddItem(invItem, 0);
			if (num <= 0)
			{
				AddToStorage(p, invItem, b);
			}
		}

		private void AddToStorage(Player p, InvItem item, byte ammt)
		{
			int num = 0;
			for (byte b = 1; b < 51; b++)
			{
				if (p.Storage[b].ItemID == item.ItemID && p.Storage[b].Ammt < 50)
				{
					int num2 = Math.Min(ammt, 50 - p.Storage[b].Ammt);
					p.Storage[b].Ammt += (byte)num2;
					ammt -= (byte)num2;
					num += num2;
					if (ammt == 0)
					{
						break;
					}
				}
			}
			if (ammt > 0)
			{
				for (byte b = 1; b < 51; b++)
				{
					if (p.Storage[b].ItemID == 0)
					{
						p.Storage[b].CopyFrom(item);
						p.Storage[b].Ammt = Math.Min(ammt, (byte)50);
						ammt -= p.Storage[b].Ammt;
						num += p.Storage[b].Ammt;
						if (ammt == 0)
						{
							break;
						}
					}
				}
			}
			Log("[ac30] AddToStorage placed=" + num + " left=" + ammt);
			if (ammt > 0)
			{
				p.Inv.AddItem(item, 0);
			}
		}

		private void Log(string s)
		{
			try
			{
				File.AppendAllText(System.ServerLog.LogPath("_ac30_debug.log"), s + "\r\n");
			}
			catch
			{
			}
		}

		public static void SendStorageOpen(Player p)
		{
			try
			{
				p.Send(Tools.FromFormat("bb", 30, 8));
				SendStorageItems(p);
				p.Send(Tools.FromFormat("bb", 29, 6));
				p.Send(Tools.FromFormat("bb", 20, 9));
				p.Send(Tools.FromFormat("bbbbbb", 35, 12, 152, 152, 1, 0, 0));
				p.Send(Tools.FromFormat("bb", 20, 8));
			}
			catch
			{
			}
		}

		public static void SendStorageSnapshot(Player p)
		{
			try
			{
				p.Send(Tools.FromFormat("bb", 30, 8));
				SendStorageItems(p);
				p.Send(Tools.FromFormat("bb", 30, 6));
				p.Send(Tools.FromFormat("bb", 30, 7));
			}
			catch
			{
			}
		}

		private static void SendStorageItems(Player p)
		{
			try
			{
				SendPacket sendPacket = new SendPacket(17652);
				sendPacket.Pack8(30);
				sendPacket.Pack8(1);
				for (byte b = 1; b < 51; b++)
				{
					if (p.Storage[b].ItemID != 0)
					{
						sendPacket.Pack8(b);
						sendPacket.Pack16(p.Storage[b].ItemID);
						sendPacket.Pack8(p.Storage[b].Ammt);
						sendPacket.Pack8(p.Storage[b].Damage);
						byte[] nVal = new byte[26];
						sendPacket.PackArray(nVal);
					}
				}
				p.Send(sendPacket);
			}
			catch
			{
			}
		}
	}
}
