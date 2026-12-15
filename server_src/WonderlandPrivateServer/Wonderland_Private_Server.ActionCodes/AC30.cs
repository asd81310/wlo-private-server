using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Game;
using Game.Code;
using Network;
using Network.ActionCodes;
using Server;

namespace Wonderland_Private_Server.ActionCodes
{
	public class AC30 : AC
	{
		private const byte MaxStack = 50;

		public override int ID
		{
			get
			{
				return 30;
			}
		}

		private static bool IsPlayerBusy(Player p)
		{
			if (p == null) return true;
			if (p.MyBattle != null) return true;
			if (p.CharID > 0 && BattleManager.IsInBattle(p.CharID)) return true;
			if (p.CharID > 0 && TradeManager.IsInTrade(p.CharID)) return true;
			return false;
		}

		private static byte ResolveAnchorSlot(Inventory inv, byte slot)
		{
			if (inv == null || slot < 1 || slot > 50)
			{
				return 0;
			}
			InvItem raw = inv[slot];
			if (raw == null)
			{
				return 0;
			}
			if (raw.ItemID == 0 && raw.Parent >= 1 && raw.Parent <= 50)
			{
				slot = raw.Parent;
			}
			return slot;
		}

		private static bool MatchesActiveVehicleBagSlot(Player p, byte bagSlot)
		{
			if (p == null || p.ActiveVehicleId == 0 || bagSlot < 1 || bagSlot > 50)
			{
				return false;
			}
			if (p.MatchesVehicleItem(bagSlot, p.ActiveVehicleId))
			{
				return true;
			}
			return p.ActiveVehicleItemId != 0 && p.MatchesVehicleItem(bagSlot, p.ActiveVehicleItemId);
		}

		private static bool IsMountedVehicleBagSlot(Player p, byte bagSlot)
		{
			if (!MatchesActiveVehicleBagSlot(p, bagSlot))
			{
				return false;
			}
			if (p.ActiveVehicleSlot == bagSlot)
			{
				return true;
			}
			if (p.ActiveVehicleSlot >= 1 && p.ActiveVehicleSlot <= 50 && MatchesActiveVehicleBagSlot(p, p.ActiveVehicleSlot))
			{
				return false;
			}
			return true;
		}

		private static void ClearStorageSlot(Inventory storage, byte slot)
		{
			if (storage == null || slot < 1 || slot > 50)
			{
				return;
			}
			InvItem anchor = storage[slot];
			if (anchor != null)
			{
				anchor.Clear();
			}
			for (byte k = 1; k < 51; k++)
			{
				InvItem child = storage[k];
				if (child != null && child.ItemID == 0 && child.Parent == slot)
				{
					child.Clear();
				}
			}
		}

		public override void ProcessPkt(Player p, RecievePacket r)
		{
			if (p == null || r == null)
			{
				return;
			}
			if (p.Inv == null || p.Storage == null)
			{
				SendStorageUnlock(p);
				return;
			}
			if (IsPlayerBusy(p))
			{
				Log("[ac30] rejected: player in battle or trade charID=" + p.CharID);
				SendStorageUnlock(p);
				return;
			}
			bool changed = false;
			try
			{
				if (r.Buffer == null)
				{
					SendStorageUnlock(p);
					return;
				}
				byte[] array = r.Buffer.ToArray();
				if (array.Length < 6)
				{
					Log("[ac30] rejected: truncated packet len=" + array.Length);
					SendStorageUnlock(p);
					return;
				}
				byte b = array[5];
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
					Log("[ac30] rejected: unknown sub=" + b);
					SendStorageUnlock(p);
					return;
				case 1:
				{
					if (array2.Length == 0)
					{
						Log("[ac30] rejected: sub=1 empty payload");
						SendStorageUnlock(p);
						return;
					}
					HashSet<byte> seen = new HashSet<byte>();
					for (int i = 0; i < array2.Length; i++)
					{
						byte rawSlot = array2[i];
						if (rawSlot < 1 || rawSlot > 50)
						{
							continue;
						}
						byte anchor = ResolveAnchorSlot(p.Storage, rawSlot);
						if (anchor >= 1 && anchor <= 50 && seen.Add(anchor))
						{
							if (TransferStorageToBag(p, anchor))
							{
								changed = true;
							}
						}
					}
					break;
				}
				case 2:
				{
					if (array2.Length == 0)
					{
						Log("[ac30] rejected: sub=2 empty payload");
						SendStorageUnlock(p);
						return;
					}
					HashSet<byte> seen = new HashSet<byte>();
					for (int i = 0; i < array2.Length; i++)
					{
						byte rawSlot = array2[i];
						if (rawSlot < 1 || rawSlot > 50)
						{
							continue;
						}
						byte anchor = ResolveAnchorSlot(p.Inv, rawSlot);
						if (anchor >= 1 && anchor <= 50 && seen.Add(anchor))
						{
							if (TransferBagToStorage(p, anchor))
							{
								changed = true;
							}
						}
					}
					break;
				}
				case 3:
					if (array2.Length < 2 || array2[0] < 1 || array2[0] > 50 || array2[1] < 1 || array2[1] > 50 || array2[0] == array2[1])
					{
						Log("[ac30] rejected: sub=3 invalid args");
						SendStorageUnlock(p);
						return;
					}
					changed = MoveInStorage(p, array2[0], array2[1]);
					break;
				case 4:
					if (array2.Length < 2 || array2[0] < 1 || array2[0] > 50 || array2[1] < 1 || array2[1] > 50)
					{
						Log("[ac30] rejected: sub=4 invalid args");
						SendStorageUnlock(p);
						return;
					}
					changed = DepositToSlot(p, array2[0], array2[1]);
					break;
				case 5:
					if (array2.Length < 2 || array2[0] < 1 || array2[0] > 50 || array2[1] < 1 || array2[1] > 50)
					{
						Log("[ac30] rejected: sub=5 invalid args");
						SendStorageUnlock(p);
						return;
					}
					changed = WithdrawToSlot(p, array2[0], array2[1]);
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
			if (changed && global::System.cGlobal.gCharacterDataBase != null && p.CharID > 0)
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
			if (p == null || p.Storage == null || item == null || item.ItemID == 0)
			{
				return 0;
			}
			int cap = 0;
			if (item.Stackable && item.Charge == 0)
			{
				for (byte b = 1; b < 51; b++)
				{
					InvItem slotItem = p.Storage[b];
					if (slotItem != null && slotItem.ItemID == item.ItemID && slotItem.Charge == 0 && slotItem.Ammt < MaxStack)
					{
						cap += MaxStack - slotItem.Ammt;
					}
				}
			}
			for (byte b = 1; b < 51; b++)
			{
				InvItem slotItem = p.Storage[b];
				if (slotItem != null && slotItem.ItemID == 0)
				{
					cap += item.Stackable ? (int)MaxStack : 1;
				}
			}
			return cap;
		}

		private bool TransferBagToStorage(Player p, byte bagSlot)
		{
			if (p == null || p.Inv == null || p.Storage == null || bagSlot < 1 || bagSlot > 50)
			{
				return false;
			}
			bagSlot = ResolveAnchorSlot(p.Inv, bagSlot);
			if (bagSlot < 1 || bagSlot > 50)
			{
				return false;
			}
			InvItem bagItem = p.Inv[bagSlot];
			if (bagItem == null || bagItem.ItemID == 0 || bagItem.Ammt == 0)
			{
				return false;
			}
			int canFit = CalcStorageCapacity(p, bagItem);
			if (canFit <= 0)
			{
				Log("[ac30] transfer bag->stor rejected: storage full");
				return false;
			}
			byte maxPerMove = bagItem.Stackable ? MaxStack : (byte)1;
			byte toMove = (byte)Math.Min(Math.Min((int)bagItem.Ammt, (int)maxPerMove), canFit);
			if (toMove == 0)
			{
				return false;
			}
			if (toMove >= bagItem.Ammt && IsMountedVehicleBagSlot(p, bagSlot))
			{
				Log("[ac30] transfer bag->stor dismounting active vehicle slot=" + bagSlot + " itemID=" + bagItem.ItemID);
				p.DismountVehicle(true, bagSlot);
			}
			Log("[ac30] transfer bag->stor slot=" + bagSlot + " invID=" + bagItem.ItemID + " ammt=" + toMove);
			InvItem invItem = p.Inv.RemoveItem(bagSlot, toMove, true);
			if (invItem == null || invItem.ItemID == 0 || invItem.Ammt == 0)
			{
				Log("[ac30] transfer FAILED null");
				return false;
			}
			return AddToStorage(p, invItem, invItem.Ammt) > 0;
		}

		private bool TransferStorageToBag(Player p, byte storSlot)
		{
			if (p == null || p.Inv == null || p.Storage == null || storSlot < 1 || storSlot > 50)
			{
				return false;
			}
			storSlot = ResolveAnchorSlot(p.Storage, storSlot);
			if (storSlot < 1 || storSlot > 50)
			{
				return false;
			}
			InvItem storItem = p.Storage[storSlot];
			if (storItem == null || storItem.ItemID == 0 || storItem.Ammt == 0)
			{
				return false;
			}
			byte toWithdraw = storItem.Stackable ? Math.Min(storItem.Ammt, MaxStack) : (byte)1;
			Log("[ac30] transfer stor->bag slot=" + storSlot + " storID=" + storItem.ItemID + " ammt=" + toWithdraw);
			if (toWithdraw == 0)
			{
				return false;
			}
			InvItem invItem = p.Storage.RemoveItem(storSlot, toWithdraw, false);
			if (invItem == null || invItem.ItemID == 0 || invItem.Ammt == 0)
			{
				Log("[ac30] withdraw FAILED null");
				return false;
			}
			byte removedAmt = invItem.Ammt;
			int placed = p.Inv.AddItem(invItem, 0, true);
			if (placed < removedAmt)
			{
				byte left = (byte)(removedAmt - placed);
				invItem.Ammt = left;
				invItem.Parent = 0;
				InvItem curSlot = p.Storage[storSlot];
				if (curSlot != null && curSlot.ItemID == 0)
				{
					curSlot.CopyFrom(invItem);
					curSlot.Parent = 0;
				}
				else if (curSlot != null && curSlot.ItemID == invItem.ItemID && invItem.Stackable && invItem.Charge == 0 && curSlot.Charge == 0 && (int)curSlot.Ammt + (int)left <= 255)
				{
					curSlot.Ammt = (byte)(curSlot.Ammt + left);
				}
				else
				{
					AddToStorage(p, invItem, left);
				}
			}
			return placed > 0;
		}

		private bool MoveInStorage(Player p, byte from, byte to)
		{
			if (p == null || p.Storage == null || from < 1 || from > 50 || to < 1 || to > 50 || from == to)
			{
				return false;
			}
			from = ResolveAnchorSlot(p.Storage, from);
			if (from < 1 || from > 50 || from == to)
			{
				return false;
			}
			InvItem src = p.Storage[from];
			InvItem dst = p.Storage[to];
			if (src == null || dst == null || src.ItemID == 0 || src.Ammt == 0)
			{
				return false;
			}
			if (src.Stackable && src.Charge == 0 && dst.Charge == 0 && dst.ItemID == src.ItemID)
			{
				int space = (int)MaxStack - (int)dst.Ammt;
				if (space <= 0)
				{
					return false;
				}
				int num = Math.Min((int)src.Ammt, space);
				if (num <= 0)
				{
					return false;
				}
				dst.Ammt += (byte)num;
				src.Ammt -= (byte)num;
				if (src.Ammt == 0)
				{
					ClearStorageSlot(p.Storage, from);
				}
				return true;
			}
			if (dst.ItemID == 0)
			{
				dst.CopyFrom(src);
				dst.Parent = 0;
				ClearStorageSlot(p.Storage, from);
				return true;
			}
			InvItem invItem = new InvItem();
			invItem.CopyFrom(src);
			invItem.Parent = 0;
			src.CopyFrom(dst);
			src.Parent = 0;
			dst.CopyFrom(invItem);
			dst.Parent = 0;
			return true;
		}

		private bool DepositToSlot(Player p, byte storSlot, byte bagSlot)
		{
			if (p == null || p.Inv == null || p.Storage == null || storSlot < 1 || storSlot > 50 || bagSlot < 1 || bagSlot > 50)
			{
				return false;
			}
			bagSlot = ResolveAnchorSlot(p.Inv, bagSlot);
			if (bagSlot < 1 || bagSlot > 50)
			{
				return false;
			}
			InvItem bagItem = p.Inv[bagSlot];
			if (bagItem == null || bagItem.ItemID == 0 || bagItem.Ammt == 0)
			{
				return false;
			}
			InvItem dst = p.Storage[storSlot];
			if (dst == null)
			{
				return false;
			}
			if (dst.ItemID == 0)
			{
				byte maxPerSlot = bagItem.Stackable ? MaxStack : (byte)1;
				byte toMove = Math.Min(bagItem.Ammt, maxPerSlot);
				if (toMove == 0)
				{
					return false;
				}
				if (toMove >= bagItem.Ammt && IsMountedVehicleBagSlot(p, bagSlot))
				{
					Log("[ac30] deposit->slot dismounting active vehicle slot=" + bagSlot + " itemID=" + bagItem.ItemID);
					p.DismountVehicle(true, bagSlot);
				}
				InvItem removed = p.Inv.RemoveItem(bagSlot, toMove, true);
				if (removed != null && removed.ItemID != 0 && removed.Ammt > 0)
				{
					dst.CopyFrom(removed);
					dst.Parent = 0;
					return true;
				}
				return false;
			}
			if (bagItem.Stackable && bagItem.Charge == 0 && dst.Charge == 0 && dst.ItemID == bagItem.ItemID && dst.Ammt < MaxStack)
			{
				int space = (int)MaxStack - (int)dst.Ammt;
				byte toMove = (byte)Math.Min((int)bagItem.Ammt, space);
				if (toMove > 0)
				{
					if (toMove >= bagItem.Ammt && IsMountedVehicleBagSlot(p, bagSlot))
					{
						Log("[ac30] deposit->stack dismounting active vehicle slot=" + bagSlot + " itemID=" + bagItem.ItemID);
						p.DismountVehicle(true, bagSlot);
					}
					InvItem removed = p.Inv.RemoveItem(bagSlot, toMove, true);
					if (removed != null && removed.ItemID != 0 && removed.Ammt > 0)
					{
						dst.Ammt += removed.Ammt;
						return true;
					}
				}
			}
			return false;
		}

		private bool WithdrawToSlot(Player p, byte bagSlot, byte storSlot)
		{
			if (p == null || p.Inv == null || p.Storage == null || bagSlot < 1 || bagSlot > 50 || storSlot < 1 || storSlot > 50)
			{
				return false;
			}
			// Auto-place (at = 0) so server placement matches client 23,6 auto-placement without slot desync
			return TransferStorageToBag(p, storSlot);
		}

		private int AddToStorage(Player p, InvItem item, byte ammt)
		{
			if (p == null || p.Storage == null || item == null || item.ItemID == 0 || ammt == 0)
			{
				return 0;
			}
			int num = 0;
			if (item.Stackable && item.Charge == 0)
			{
				for (byte b = 1; b < 51; b++)
				{
					InvItem slotItem = p.Storage[b];
					if (slotItem != null && slotItem.ItemID == item.ItemID && slotItem.Charge == 0 && slotItem.Ammt < MaxStack)
					{
						int num2 = Math.Min((int)ammt, (int)MaxStack - (int)slotItem.Ammt);
						slotItem.Ammt += (byte)num2;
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
					InvItem slotItem = p.Storage[b];
					if (slotItem != null && slotItem.ItemID == 0)
					{
						slotItem.CopyFrom(item);
						slotItem.Parent = 0;
						byte put = item.Stackable ? Math.Min(ammt, MaxStack) : (byte)1;
						slotItem.Ammt = put;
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
			if (ammt > 0 && p.Inv != null)
			{
				item.Ammt = ammt;
				item.Parent = 0;
				p.Inv.AddItem(item, 0, true);
			}
			return num;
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
			if (p == null)
			{
				return;
			}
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
			if (p == null)
			{
				return;
			}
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
			if (p == null || p.Storage == null)
			{
				return;
			}
			try
			{
				SendPacket sendPacket = new SendPacket(17652);
				sendPacket.Pack8(30);
				sendPacket.Pack8(1);
				for (byte b = 1; b < 51; b++)
				{
					InvItem item = p.Storage[b];
					if (item != null && item.ItemID != 0 && item.Ammt > 0)
					{
						sendPacket.Pack8(b);
						sendPacket.Pack16(item.ItemID);
						sendPacket.Pack8(item.Ammt);
						sendPacket.Pack8(item.Damage);
						byte[] nVal = new byte[26];
						uint canUsed = Game.Code.Inventory.GetCanisterUsedAmount(item.ItemID, item.Charge);
						if (canUsed > 0u)
						{
							nVal[2] = (byte)(canUsed & 0xFF);
							nVal[3] = (byte)((canUsed >> 8) & 0xFF);
							nVal[4] = (byte)((canUsed >> 16) & 0xFF);
							nVal[5] = (byte)((canUsed >> 24) & 0xFF);
						}
						nVal[8] = (byte)(item.SocketID & 0xFF);
						nVal[9] = (byte)(item.SocketID >> 8);
						nVal[18] = item.Forge;
						nVal[19] = item.BombID;
						nVal[20] = (byte)(item.SewID & 0xFF);
						nVal[21] = (byte)(item.SewID >> 8);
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
