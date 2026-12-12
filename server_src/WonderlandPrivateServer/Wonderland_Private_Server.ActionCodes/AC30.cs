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
			if (p == null || p.Inv == null || p.Storage == null)
			{
				return;
			}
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
					SendStorageUnlock(p);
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
				}
				catch
				{
				}
				SendStorageUnlock(p);
				return;
			}
			try
			{
				File.AppendAllText(System.ServerLog.LogPath("_ac30_debug.log"), "[ac30 ok]\r\n");
			}
			catch
			{
			}
			SendStorageSnapshot(p);
			if (global::System.cGlobal.gCharacterDataBase != null && p.CharID > 0)
			{
				try
				{
					global::System.cGlobal.gCharacterDataBase.WritePlayer(p.CharID, p);
				}
				catch
				{
				}
			}
		}

		private int CalcStorageCapacity(Player p, Item item)
		{
			if (item == null || item.ItemID == 0)
			{
				return 0;
			}
			int cap = 0;
			if (item.Stackable)
			{
				for (byte b = 1; b < 51; b++)
				{
					if (p.Storage[b].ItemID == item.ItemID && p.Storage[b].Ammt < 50)
					{
						cap += 50 - p.Storage[b].Ammt;
					}
				}
			}
			for (byte b = 1; b < 51; b++)
			{
				if (p.Storage[b].ItemID == 0)
				{
					cap += item.Stackable ? 50 : 1;
				}
			}
			return cap;
		}

		private void TransferBagToStorage(Player p, byte bagSlot)
		{
			if (p == null || p.Inv == null || p.Storage == null || bagSlot < 1 || bagSlot > 50) return;
			InvItem rawBag = p.Inv[bagSlot];
			if (rawBag != null && rawBag.ItemID == 0 && rawBag.Parent >= 1 && rawBag.Parent <= 50)
			{
				bagSlot = rawBag.Parent;
			}
			InvItem bagItem = p.Inv[bagSlot];
			if (bagItem == null || bagItem.ItemID == 0 || bagItem.Ammt == 0)
			{
				return;
			}
			int canFit = CalcStorageCapacity(p, bagItem);
			if (canFit <= 0)
			{
				Log("[ac30] transfer bag->stor rejected: storage full");
				return;
			}
			byte toMove = (byte)Math.Min((int)bagItem.Ammt, canFit);
			Log("[ac30] transfer bag->stor slot=" + bagSlot + " invID=" + bagItem.ItemID + " ammt=" + toMove);
			InvItem invItem = p.Inv.RemoveItem(bagSlot, toMove, true);
			if (invItem == null || invItem.ItemID == 0)
			{
				Log("[ac30] transfer FAILED null");
			}
			else
			{
				AddToStorage(p, invItem, invItem.Ammt);
			}
		}

		private void TransferStorageToBag(Player p, byte storSlot)
		{
			if (storSlot < 1 || storSlot > 50) return;
			byte b = (byte)((p.Storage[storSlot].ItemID != 0) ? p.Storage[storSlot].Ammt : 0);
			Log("[ac30] transfer stor->bag slot=" + storSlot + " storID=" + p.Storage[storSlot].ItemID + " ammt=" + b);
			if (b == 0)
			{
				return;
			}
			InvItem invItem = p.Storage.RemoveItem(storSlot, b, false);
			if (invItem == null || invItem.ItemID == 0)
			{
				Log("[ac30] withdraw FAILED null");
				return;
			}
			int placed = p.Inv.AddItem(invItem, 0, true);
			if (placed < b)
			{
				byte left = (byte)(b - placed);
				invItem.Ammt = left;
				if (p.Storage[storSlot].ItemID == 0)
				{
					p.Storage[storSlot].CopyFrom(invItem);
				}
				else
				{
					AddToStorage(p, invItem, left);
				}
			}
		}

		private void MoveInStorage(Player p, byte from, byte to)
		{
			if (from < 1 || from > 50 || to < 1 || to > 50 || from == to)
			{
				return;
			}
			if (p.Storage[from].ItemID == 0 || p.Storage[from].Ammt == 0)
			{
				return;
			}
			if (p.Storage[from].Stackable && p.Storage[to].ItemID == p.Storage[from].ItemID)
			{
				int num = Math.Min((int)p.Storage[from].Ammt, 50 - p.Storage[to].Ammt);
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
			else if (p.Storage[to].ItemID == 0)
			{
				p.Storage[to].CopyFrom(p.Storage[from]);
				p.Storage[from].Clear();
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
			if (p == null || p.Inv == null || p.Storage == null || storSlot < 1 || storSlot > 50 || bagSlot < 1 || bagSlot > 50) return;
			InvItem rawBag = p.Inv[bagSlot];
			if (rawBag != null && rawBag.ItemID == 0 && rawBag.Parent >= 1 && rawBag.Parent <= 50)
			{
				bagSlot = rawBag.Parent;
			}
			InvItem bagItem = p.Inv[bagSlot];
			if (bagItem == null || bagItem.ItemID == 0 || bagItem.Ammt == 0)
			{
				return;
			}
			InvItem dst = p.Storage[storSlot];
			if (dst == null) return;
			if (dst.ItemID == 0)
			{
				byte toMove = bagItem.Ammt;
				InvItem removed = p.Inv.RemoveItem(bagSlot, toMove, true);
				if (removed != null && removed.ItemID != 0)
				{
					dst.CopyFrom(removed);
				}
			}
			else if (bagItem.Stackable && dst.ItemID == bagItem.ItemID && dst.Ammt < 50)
			{
				int space = 50 - dst.Ammt;
				byte toMove = (byte)Math.Min((int)bagItem.Ammt, space);
				if (toMove > 0)
				{
					InvItem removed = p.Inv.RemoveItem(bagSlot, toMove, true);
					if (removed != null && removed.ItemID != 0)
					{
						dst.Ammt += removed.Ammt;
					}
				}
			}
		}

		private void WithdrawToSlot(Player p, byte bagSlot, byte storSlot)
		{
			if (bagSlot < 1 || bagSlot > 50 || storSlot < 1 || storSlot > 50) return;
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
			// Auto-place (at = 0) so server placement matches client 23,6 auto-placement without slot desync
			int placed = p.Inv.AddItem(invItem, 0, true);
			if (placed < b)
			{
				byte left = (byte)(b - placed);
				invItem.Ammt = left;
				if (p.Storage[storSlot].ItemID == 0)
				{
					p.Storage[storSlot].CopyFrom(invItem);
				}
				else
				{
					AddToStorage(p, invItem, left);
				}
			}
		}

		private void AddToStorage(Player p, InvItem item, byte ammt)
		{
			if (item == null || item.ItemID == 0 || ammt == 0)
			{
				return;
			}
			int num = 0;
			if (item.Stackable)
			{
				for (byte b = 1; b < 51; b++)
				{
					if (p.Storage[b].ItemID == item.ItemID && p.Storage[b].Ammt < 50)
					{
						int num2 = Math.Min((int)ammt, 50 - p.Storage[b].Ammt);
						p.Storage[b].Ammt += (byte)num2;
						ammt -= (byte)num2;
						num += num2;
						if (ammt == 0)
						{
							break;
						}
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
						byte put = item.Stackable ? Math.Min(ammt, (byte)50) : (byte)1;
						p.Storage[b].Ammt = put;
						ammt -= put;
						num += put;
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
				item.Ammt = ammt;
				p.Inv.AddItem(item, 0, true);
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
				p.Send(Tools.FromFormat("bbbbbb", 35, 12, 152, 152, 1, 0));
				p.Send(Tools.FromFormat("bb", 20, 8));
			}
			catch
			{
			}
		}

		private static void SendStorageUnlock(Player p)
		{
			if (p == null) return;
			try
			{
				p.Send(Tools.FromFormat("bb", 30, 6));
				p.Send(Tools.FromFormat("bb", 30, 7));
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
						nVal[8] = (byte)(p.Storage[b].SocketID & 0xFF);
						nVal[9] = (byte)(p.Storage[b].SocketID >> 8);
						nVal[18] = p.Storage[b].Forge;
						nVal[19] = p.Storage[b].BombID;
						nVal[20] = (byte)(p.Storage[b].SewID & 0xFF);
						nVal[21] = (byte)(p.Storage[b].SewID >> 8);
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
