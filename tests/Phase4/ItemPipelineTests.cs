using System;
using System.Collections.Generic;
using System.Reflection;
using DataFiles;
using Game;
using Game.Code;
using Server;

// Domain: Item Use & Single AC 23,15 Unlock Pipeline
static partial class Phase4Tests
{
	private static int CountUnlock23_15(List<byte[]> pkts)
	{
		if (pkts == null) return 0;
		int count = 0;
		for (int i = 0; i < pkts.Count; i++)
		{
			byte[] b = pkts[i];
			if (b != null && b.Length >= 6 && b[4] == 23 && b[5] == 15)
			{
				count++;
			}
		}
		return count;
	}

	public static void T221_ItemPipeline_SingleUnlockGuarantee(Phase4Ctx c)
	{
		Console.WriteLine("[T221] Item Use Pipeline Single AC 23,15 Unlock Guarantee");
		Player p1 = c.P1;
		for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();

		// Ensure standard delegates are wired as in ServerBootstrap
		Player.OnSpecialItemUsed = MallBoxHelper.TryOpenBox;
		Player.OnSpecialItemUsedWithTarget = MallBoxHelper.TryOpenBoxWithTarget;

		// (a) 正常食用 HP/SP 食物 -> 恰好收到 1 次 AC 23,15 且背包數量減 1
		{
			PhxItemInfo foodInfo = new PhxItemInfo();
			foodInfo.ItemID = 59901;
			foodInfo.ItemType = (byte)eItemType.Prepared_Food;
			foodInfo.cellwidth = 1;
			foodInfo.cellheight = 1;
			foodInfo.StatusType = new ushort[] { 25, 26 };
			foodInfo.StatusUp = new int[] { 180, 140 }; // Item.dat StatusUp is +100 offset -> +80 HP, +40 SP

			p1.Inv[1].Clear();
			p1.Inv[1].CopyFrom(foodInfo);
			p1.Inv[1].Ammt = 3;

			p1.CurHP = Math.Max(1, p1.FullHP - 100);
			p1.CurSP = Math.Max(1, p1.FullSP - 60);
			int hpBefore = p1.CurHP;
			int spBefore = p1.CurSP;
			DrainOutgoingPackets(p1);

			p1.Inv.onItemUsed(1, 0, 1);
			List<byte[]> pkts = DrainOutgoingPackets(p1);
			int unlockCount = CountUnlock23_15(pkts);
			Assert(unlockCount == 1, "T221a Normal food use emitted exactly 1 AC 23,15 (got " + unlockCount + ")");
			Assert(p1.Inv[1].Ammt == 2, "T221a Normal food use decremented stack 3 -> 2 (got " + p1.Inv[1].Ammt + ")");
			Assert(p1.CurHP > hpBefore && p1.CurSP > spBefore, "T221a Normal food use restored HP and SP");
		}

		// (b) 滿 HP/SP 拒用食物 -> 恰好收到 1 次 AC 23,15 且背包數量不變
		{
			p1.CurHP = p1.FullHP;
			p1.CurSP = p1.FullSP;
			byte ammtBefore = p1.Inv[1].Ammt;
			DrainOutgoingPackets(p1);

			p1.Inv.onItemUsed(1, 0, 1);
			List<byte[]> pkts = DrainOutgoingPackets(p1);
			int unlockCount = CountUnlock23_15(pkts);
			Assert(unlockCount == 1, "T221b Full HP/SP rejected food emitted exactly 1 AC 23,15 (got " + unlockCount + ")");
			Assert(p1.Inv[1].Ammt == ammtBefore, "T221b Full HP/SP rejected food preserved stack=" + ammtBefore);
		}

		// (c) 使用無效空格或非消耗品 -> 各恰好收到 1 次 AC 23,15
		{
			// Empty slot
			p1.Inv[2].Clear();
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(2, 0, 1);
			int emptyUnlock = CountUnlock23_15(DrainOutgoingPackets(p1));
			Assert(emptyUnlock == 1, "T221c Empty slot emitted exactly 1 AC 23,15 (got " + emptyUnlock + ")");

			// Out-of-range slot 0 and 51
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(0, 0, 1);
			int zeroUnlock = CountUnlock23_15(DrainOutgoingPackets(p1));
			Assert(zeroUnlock == 1, "T221c Slot 0 emitted exactly 1 AC 23,15 (got " + zeroUnlock + ")");

			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(51, 0, 1);
			int oobUnlock = CountUnlock23_15(DrainOutgoingPackets(p1));
			Assert(oobUnlock == 1, "T221c Slot 51 emitted exactly 1 AC 23,15 (got " + oobUnlock + ")");

			// Non-consumable material item
			PhxItemInfo matInfo = new PhxItemInfo();
			matInfo.ItemID = 59902;
			matInfo.ItemType = (byte)eItemType.Wood;
			matInfo.cellwidth = 1;
			matInfo.cellheight = 1;
			p1.Inv[3].Clear();
			p1.Inv[3].CopyFrom(matInfo);
			p1.Inv[3].Ammt = 1;
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(3, 0, 1);
			int nonConsUnlock = CountUnlock23_15(DrainOutgoingPackets(p1));
			Assert(nonConsUnlock == 1, "T221c Non-consumable item emitted exactly 1 AC 23,15 (got " + nonConsUnlock + ")");
			Assert(p1.Inv[3].ItemID == 59902 && p1.Inv[3].Ammt == 1, "T221c Non-consumable item not consumed");
		}

		// (d) 透過 MallBoxHelper.TryOpenBoxWithTarget 與 Inventory.onItemUsed 開啟商城箱（成功 + 滿包失敗）-> 各恰好收到 1 次 AC 23,15
		{
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();

			// Direct TryOpenBoxWithTarget success path: 26018 (功夫裝禮盒 -> 21213)
			Assert(p1.Inv.AddItem(26018, 1) == 1, "T221d Added 26018 to bag");
			byte slot26018 = FindSlot(p1, 26018);
			Assert(slot26018 >= 1 && slot26018 <= 50, "T221d Located 26018 in bag");
			DrainOutgoingPackets(p1);

			bool handledSuccess = MallBoxHelper.TryOpenBoxWithTarget(p1, slot26018, 0, 0);
			int directSuccessUnlock = CountUnlock23_15(DrainOutgoingPackets(p1));
			Assert(handledSuccess, "T221d TryOpenBoxWithTarget(26018) returned true");
			Assert(directSuccessUnlock == 1, "T221d TryOpenBoxWithTarget(26018) emitted exactly 1 AC 23,15 (got " + directSuccessUnlock + ")");
			Assert(CountItem(p1, 26018) == 0 && CountItem(p1, 21213) == 1, "T221d 26018 consumed and granted 21213");

			// Through Inventory.onItemUsed delegation (must NOT double-unlock!)
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			Assert(p1.Inv.AddItem(26018, 1) == 1, "T221d Added second 26018 for onItemUsed delegation test");
			byte slotDelegated = FindSlot(p1, 26018);
			DrainOutgoingPackets(p1);

			p1.Inv.onItemUsed(slotDelegated, 0, 1);
			int delegatedUnlock = CountUnlock23_15(DrainOutgoingPackets(p1));
			Assert(delegatedUnlock == 1, "T221d onItemUsed -> TryOpenBoxWithTarget(26018) emitted exactly 1 AC 23,15 (got " + delegatedUnlock + ")");
			Assert(CountItem(p1, 26018) == 0 && CountItem(p1, 21213) == 1, "T221d Delegated 26018 consumed and granted 21213");

			// Full-bag failure path: fill 49 slots with non-stackable fillers, place 35100 (multi-reward pack) in slot 50
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			for (byte s = 1; s <= 49; s++)
			{
				PhxItemInfo filler = new PhxItemInfo();
				filler.ItemID = (ushort)(59800 + s);
				filler.ItemType = (byte)eItemType.Wood;
				filler.cellwidth = 1;
				filler.cellheight = 1;
				p1.Inv[s].CopyFrom(filler);
				p1.Inv[s].Ammt = 1;
			}
			Assert(p1.Inv.AddItem(35100, 1) == 1, "T221d Added 35100 into last free slot 50");
			byte slot35100 = FindSlot(p1, 35100);
			Assert(slot35100 == 50, "T221d 35100 placed in slot 50");
			DrainOutgoingPackets(p1);

			bool handledFullBag = MallBoxHelper.TryOpenBoxWithTarget(p1, slot35100, 0, 0);
			int fullBagUnlock = CountUnlock23_15(DrainOutgoingPackets(p1));
			Assert(handledFullBag, "T221d Full-bag TryOpenBoxWithTarget(35100) returned true");
			Assert(fullBagUnlock == 1, "T221d Full-bag TryOpenBoxWithTarget(35100) emitted exactly 1 AC 23,15 (got " + fullBagUnlock + ")");
			Assert(CountItem(p1, 35100) == 1, "T221d Full-bag 35100 was not consumed");
		}

		// (e) 帳篷開關路徑保留原有行為（Tent != null 時不送 23,15；Tent == null 時送 1 次 23,15）
		{
			for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
			PhxItemInfo tentInfo = new PhxItemInfo();
			tentInfo.ItemID = 59903;
			tentInfo.ItemType = (byte)eItemType.Tent;
			tentInfo.cellwidth = 1;
			tentInfo.cellheight = 1;
			p1.Inv[1].CopyFrom(tentInfo);
			p1.Inv[1].Ammt = 1;

			Assert(p1.Tent != null, "T221e Test player has Tent instance");
			bool wasClosed = p1.Tent.IsClosed;
			DrainOutgoingPackets(p1);

			// Toggle open (or close) when Tent != null -> 0 AC 23,15
			p1.Inv.onItemUsed(1, 0, 1);
			int tentToggleUnlock1 = CountUnlock23_15(DrainOutgoingPackets(p1));
			Assert(tentToggleUnlock1 == 0, "T221e Tent toggle (Tent != null) emitted 0 AC 23,15 (got " + tentToggleUnlock1 + ")");
			Assert(p1.Tent.IsClosed != wasClosed, "T221e Tent IsClosed toggled (" + wasClosed + " -> " + p1.Tent.IsClosed + ")");

			// Toggle back -> still 0 AC 23,15
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(1, 0, 1);
			int tentToggleUnlock2 = CountUnlock23_15(DrainOutgoingPackets(p1));
			Assert(tentToggleUnlock2 == 0, "T221e Tent second toggle emitted 0 AC 23,15 (got " + tentToggleUnlock2 + ")");
			Assert(p1.Tent.IsClosed == wasClosed, "T221e Tent IsClosed restored to " + wasClosed);

			// Tent == null fallback -> exactly 1 AC 23,15
			FieldInfo fiTent = typeof(Player).GetField("m_tent", BindingFlags.Instance | BindingFlags.NonPublic);
			Assert(fiTent != null, "T221e Located Player.m_tent field via reflection");
			object savedTent = fiTent.GetValue(p1);
			try
			{
				fiTent.SetValue(p1, null);
				DrainOutgoingPackets(p1);
				p1.Inv.onItemUsed(1, 0, 1);
				int nullTentUnlock = CountUnlock23_15(DrainOutgoingPackets(p1));
				Assert(nullTentUnlock == 1, "T221e Tent == null fallback emitted exactly 1 AC 23,15 (got " + nullTentUnlock + ")");
			}
			finally
			{
				fiTent.SetValue(p1, savedTent);
			}
		}

		Console.WriteLine("  [PASS] T221_ItemPipeline_SingleUnlockGuarantee");
	}
}
