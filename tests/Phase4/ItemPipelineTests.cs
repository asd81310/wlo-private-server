using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using DataBase;
using DataFiles;
using Game;
using Game.Code;
using Network;
using Server;
using Wonderland_Private_Server.ActionCodes;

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

	private static void DispatchAC23(AC23 ac23, Player p, byte[] payload)
	{
		byte[] buf = new byte[4 + payload.Length];
		buf[0] = 244;
		buf[1] = 68;
		buf[2] = (byte)(payload.Length & 0xFF);
		buf[3] = (byte)((payload.Length >> 8) & 0xFF);
		Buffer.BlockCopy(payload, 0, buf, 4, payload.Length);
		RecievePacket rp = new RecievePacket(buf);
		rp.Unpack8(); // consume AC=23
		ac23.ProcessPkt(p, rp);
	}

	public static void T228_ItemPipeline_StatResetScrollsAC23_83_85(Phase4Ctx c)
	{
		Console.WriteLine("[T228] Stat Reset Scrolls Unified Pipeline (AC 23,83 / 23,85 / 23,15)");
		Player p1 = c.P1;
		AC23 ac23 = new AC23();
		Player.OnSpecialItemUsed = MallBoxHelper.TryOpenBox;
		Player.OnSpecialItemUsedWithTarget = MallBoxHelper.TryOpenBoxWithTarget;

		// (a) AC 23, 83: Player explicit minusStat -> SkillPoints +1, HP/SP clamp, floor guard, single AC 23,15 unlock
		{
			ClearBag(p1);
			ClearAllPets(p1);
			p1.Potential = 2; // minBase = 1 + 2 = 3
			p1.SkillPoints = 0;
			p1.SetBaseStat((byte)28, (ushort)30); // STR=30 (highest)
			p1.SetBaseStat((byte)29, (ushort)12); // CON=12
			p1.SetBaseStat((byte)27, (ushort)5);  // INT=5
			p1.SetBaseStat((byte)33, (ushort)5);  // WIS=5
			p1.SetBaseStat((byte)30, (ushort)10); // AGI=10

			// Target AGI (minusStat=5) with targetSlot=0 -> must decrement AGI (10->9), NOT highest STR
			Assert(p1.Inv.AddItem((ushort)34122, 2) == 2, "228a Added 2x 34122");
			byte s34122 = FindSlot(p1, 34122);
			DrainOutgoingPackets(p1);
			DispatchAC23(ac23, p1, new byte[] { 23, 83, s34122, 1, 0, 5 });
			int u1 = CountUnlock23_15(DrainOutgoingPackets(p1));
			Assert(u1 == 1 && ReadPlayerBaseStat(p1, 30) == 9 && ReadPlayerBaseStat(p1, 28) == 30 && p1.SkillPoints == 1 && CountItem(p1, 34122) == 1,
				"228a AC 23,83 decremented explicit AGI (10->9) into SkillPoints=1 with single AC 23,15 unlock");

			// Target CON (minusStat=2) with targetSlot=5 (client player slot alias) and full HP -> HP clamped to new FullHP
			p1.CurHP = p1.FullHP;
			int fullHpBefore = p1.FullHP;
			DrainOutgoingPackets(p1);
			DispatchAC23(ac23, p1, new byte[] { 23, 83, s34122, 1, 5, 2 });
			int u2 = CountUnlock23_15(DrainOutgoingPackets(p1));
			Assert(u2 == 1 && ReadPlayerBaseStat(p1, 29) == 11 && p1.SkillPoints == 2 && p1.FullHP < fullHpBefore && p1.CurHP == p1.FullHP && CountItem(p1, 34122) == 0,
				"228a AC 23,83 targetSlot=5 decremented CON (12->11), clamped CurHP to new FullHP, and unlocked");

			// Floor guard: set INT=3 (== minBase for Potential=2) -> reject 34089 without consuming
			p1.SetBaseStat((byte)27, (ushort)3);
			Assert(p1.Inv.AddItem((ushort)34089, 1) == 1, "228a Added 34089");
			byte s34089 = FindSlot(p1, 34089);
			DrainOutgoingPackets(p1);
			DispatchAC23(ac23, p1, new byte[] { 23, 83, s34089, 1, 0, 3 });
			int u3 = CountUnlock23_15(DrainOutgoingPackets(p1));
			Assert(u3 == 1 && ReadPlayerBaseStat(p1, 27) == 3 && p1.SkillPoints == 2 && CountItem(p1, 34089) == 1,
				"228a AC 23,83 rejected stat at Potential floor (3) without consuming 34089");

			// Short packet guard (< 4 remaining bytes) -> unlocks without consuming
			DrainOutgoingPackets(p1);
			DispatchAC23(ac23, p1, new byte[] { 23, 83, s34089, 1, 0 });
			int uShort = CountUnlock23_15(DrainOutgoingPackets(p1));
			Assert(uShort == 1 && CountItem(p1, 34089) == 1,
				"228a Short AC 23,83 packet emitted single AC 23,15 unlock without consuming");
		}

		// (b) AC 23, 85: Pet explicit minusStat & plusStat (live-log format [23, 85, bagSlot, 1, targetSlot, 5, 1])
		{
			ClearBag(p1);
			ClearAllPets(p1);

			PetData pet1 = PetHelper.CreateByNpcId(14162);
			Assert(pet1 != null && p1.AddPet(pet1, false), "228b Added active pet1 (slot 1)");
			p1.SetActivePet(pet1.Slot, false);
			pet1.Level = 30; pet1.Potential = 0;
			pet1.Str = 25; pet1.Con = 15; pet1.Int = 10; pet1.Wis = 10; pet1.Agi = 20;

			PetData pet2 = PetHelper.CreateByNpcId(17287); // mountable warhorse in slot 2
			Assert(pet2 != null && p1.AddPet(pet2, false), "228b Added mountable pet2 (slot 2)");
			pet2.Level = 30; pet2.Potential = 1; // minBase = 1 + 1 = 2
			pet2.Str = 40; pet2.Con = 20; pet2.Int = 10; pet2.Wis = 10; pet2.Agi = 30;
			Type cgType = typeof(AC23).Assembly.GetType("System.cGlobal");
			object itemMgrObj = null;
			if (cgType != null)
			{
				PropertyInfo piMgr = cgType.GetProperty("ItemDatManager", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
				if (piMgr != null) itemMgrObj = piMgr.GetValue(null, null);
				else
				{
					FieldInfo fiMgr = cgType.GetField("ItemDatManager", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
					if (fiMgr != null) itemMgrObj = fiMgr.GetValue(null);
				}
			}
			PetHelper.RecalcPetEquipBonuses(pet2, itemMgrObj as PhxItemDat);

			// Equip 25208 敏捷馬鞍 on pet2 and mount pet2 to verify saddle & equip bonus recalc
			Assert(p1.Inv.AddItem((ushort)25208, 1) == 1, "228b Added 25208 saddle");
			Assert(AC23.ProcessPetEquip(p1, pet2.Slot, FindSlot(p1, 25208)), "228b Equipped 25208 on pet2");
			int basePlayerSpd = p1.FullSpd;
			Assert(p1.MountPet(pet2.Slot, false), "228b Mounted pet2");
			Assert(p1.FullSpd == basePlayerSpd + pet2.RawSpd / 3, "228b Saddle bonus applied before reset");

			// Live sample shape: [23, 85, bagSlot, 1, targetSlot=2, minusStat=5(AGI), plusStat=1(STR)]
			Assert(p1.Inv.AddItem((ushort)34139, 2) == 2, "228b Added 2x 34139");
			byte s34139 = FindSlot(p1, 34139);
			DrainOutgoingPackets(p1);
			DispatchAC23(ac23, p1, new byte[] { 23, 85, s34139, 1, pet2.Slot, 5, 1 });
			int uPet = CountUnlock23_15(DrainOutgoingPackets(p1));
			Assert(uPet == 1 && pet2.Agi == 29 && pet2.Str == 41 && pet1.Agi == 20 && pet1.Str == 25 && CountItem(p1, 34139) == 1,
				"228b AC 23,85 moved pet2 AGI(30->29) to STR(40->41) without touching active pet1");
			Assert(p1.FullSpd == basePlayerSpd + pet2.RawSpd / 3,
				"228b Mounted pet2 saddle bonus recalculated after AC 23,85 stat change");

			// Pet CON -1 -> CurHP clamped to new FullHP
			pet2.CurHP = pet2.FullHP;
			int petFullHpBefore = pet2.FullHP;
			DrainOutgoingPackets(p1);
			DispatchAC23(ac23, p1, new byte[] { 23, 85, s34139, 1, pet2.Slot, 2, 1 });
			int uPetCon = CountUnlock23_15(DrainOutgoingPackets(p1));
			Assert(uPetCon == 1 && pet2.Con == 19 && pet2.Str == 42 && pet2.FullHP < petFullHpBefore && pet2.CurHP == pet2.FullHP && CountItem(p1, 34139) == 0,
				"228b AC 23,85 pet CON -1 clamped pet2.CurHP to new FullHP");

			// Pet floor guard (Potential=1 -> minBase=2): set pet2.Agi = 2, try minusStat=5 -> reject without consuming
			pet2.Agi = 2;
			Assert(p1.Inv.AddItem((ushort)34514, 1) == 1, "228b Added 34514");
			byte s34514 = FindSlot(p1, 34514);
			DrainOutgoingPackets(p1);
			DispatchAC23(ac23, p1, new byte[] { 23, 85, s34514, 1, pet2.Slot, 5, 1 });
			int uFloor = CountUnlock23_15(DrainOutgoingPackets(p1));
			Assert(uFloor == 1 && pet2.Agi == 2 && pet2.Str == 42 && CountItem(p1, 34514) == 1,
				"228b AC 23,85 rejected pet stat at Potential floor (2) without consuming 34514");

			// Same-stat guard (minusStat == plusStat == 1) -> reject without consuming
			DrainOutgoingPackets(p1);
			DispatchAC23(ac23, p1, new byte[] { 23, 85, s34514, 1, pet2.Slot, 1, 1 });
			int uSame = CountUnlock23_15(DrainOutgoingPackets(p1));
			Assert(uSame == 1 && pet2.Str == 42 && CountItem(p1, 34514) == 1,
				"228b AC 23,85 rejected identical minusStat==plusStat without consuming 34514");

			// 34137 遺忘寵卷: 5 pts per use, clamped to available points above Potential floor (minBase=2)
			pet2.Agi = 12;
			pet2.Str = 42;
			Assert(p1.Inv.AddItem((ushort)34137, 2) == 2, "228b Added 2x 34137");
			byte s34137 = FindSlot(p1, 34137);
			DrainOutgoingPackets(p1);
			DispatchAC23(ac23, p1, new byte[] { 23, 85, s34137, 1, pet2.Slot, 5, 1 });
			int u34137a = CountUnlock23_15(DrainOutgoingPackets(p1));
			Assert(u34137a == 1 && pet2.Agi == 7 && pet2.Str == 47 && CountItem(p1, 34137) == 1,
				"228b AC 23,85 34137 moved 5 pts AGI(12->7) to STR(42->47)");

			pet2.Agi = 4; // only 2 pts above floor (2)
			DrainOutgoingPackets(p1);
			DispatchAC23(ac23, p1, new byte[] { 23, 85, s34137, 1, pet2.Slot, 5, 1 });
			int u34137b = CountUnlock23_15(DrainOutgoingPackets(p1));
			Assert(u34137b == 1 && pet2.Agi == 2 && pet2.Str == 49 && CountItem(p1, 34137) == 0,
				"228b AC 23,85 34137 clamped to 2 pts AGI(4->2) to STR(47->49) at Potential floor");

			p1.DismountPet(false);
		}

		// (c) AC 23, 85: Player explicit minusStat & plusStat (-1/+1 transfer)
		{
			ClearBag(p1);
			p1.Potential = 0;
			p1.SkillPoints = 3;
			p1.SetBaseStat((byte)28, (ushort)15); // STR
			p1.SetBaseStat((byte)30, (ushort)20); // AGI
			Assert(p1.Inv.AddItem((ushort)34122, 1) == 1, "228c Added 34122");
			byte s34122 = FindSlot(p1, 34122);
			DrainOutgoingPackets(p1);
			DispatchAC23(ac23, p1, new byte[] { 23, 85, s34122, 1, 0, 5, 1 });
			int uPl = CountUnlock23_15(DrainOutgoingPackets(p1));
			Assert(uPl == 1 && ReadPlayerBaseStat(p1, 30) == 19 && ReadPlayerBaseStat(p1, 28) == 16 && p1.SkillPoints == 3 && CountItem(p1, 34122) == 0,
				"228c AC 23,85 player scroll transferred AGI(20->19) to STR(15->16) with SkillPoints unchanged");
		}

		// (d) AC 23, 15 legacy auto-pick compatibility (player 34122 & pet 34137/34139)
		{
			ClearBag(p1);
			ClearAllPets(p1);
			p1.Potential = 0;
			p1.SkillPoints = 0;
			p1.SetBaseStat((byte)28, (ushort)25); // STR highest
			p1.SetBaseStat((byte)29, (ushort)5);
			p1.SetBaseStat((byte)27, (ushort)5);
			p1.SetBaseStat((byte)33, (ushort)5);
			p1.SetBaseStat((byte)30, (ushort)5);

			Assert(p1.Inv.AddItem((ushort)34122, 1) == 1, "228d Added 34122 for AC 23,15 compat");
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(FindSlot(p1, 34122), 0, 1);
			int u15p = CountUnlock23_15(DrainOutgoingPackets(p1));
			Assert(u15p == 1 && ReadPlayerBaseStat(p1, 28) == 24 && p1.SkillPoints == 1 && CountItem(p1, 34122) == 0,
				"228d AC 23,15 legacy 34122 auto-pick still works with single unlock");

			PetData pet = PetHelper.CreateByNpcId(14162);
			Assert(pet != null && p1.AddPet(pet, false), "228d Added pet");
			p1.SetActivePet(pet.Slot, false);
			pet.Level = 20; pet.Potential = 0;
			pet.Str = 20; pet.Con = 5; pet.Int = 2; pet.Wis = 4; pet.Agi = 6;
			Assert(p1.Inv.AddItem((ushort)34139, 1) == 1, "228d Added 34139 for AC 23,15 compat");
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(FindSlot(p1, 34139), 0, 1);
			int u15pet = CountUnlock23_15(DrainOutgoingPackets(p1));
			Assert(u15pet == 1 && pet.Str == 21 && pet.Int == 1 && CountItem(p1, 34139) == 0,
				"228d AC 23,15 legacy 34139 auto-pick still moves lowest non-main (INT) to main (STR)");
		}

		Console.WriteLine("  [PASS] T228_ItemPipeline_StatResetScrollsAC23_83_85");
	}

	private static ushort ReadBaseStat(Player p, byte statId)
	{
		List<long[]> stats = p.Stat_toSave;
		for (int i = 0; i < stats.Count; i++)
		{
			if (stats[i][0] == statId)
			{
				long v = stats[i][1];
				return (v < 0L) ? (ushort)0 : ((v > 65535L) ? (ushort)65535 : (ushort)v);
			}
		}
		return 0;
	}

	private static bool HasChatNoticeContaining(List<byte[]> pkts, string needle)
	{
		if (pkts == null || string.IsNullOrEmpty(needle)) return false;
		Encoding big5 = Encoding.GetEncoding(950);
		for (int i = 0; i < pkts.Count; i++)
		{
			byte[] b = pkts[i];
			if (b != null && b.Length > 10 && b[4] == 2 && b[5] == 2)
			{
				string msg = big5.GetString(b, 10, b.Length - 10);
				if (msg != null && msg.IndexOf(needle, StringComparison.Ordinal) >= 0)
				{
					return true;
				}
			}
		}
		return false;
	}

	private static RecievePacket MakeClientPacket(byte[] payload)
	{
		int len = (payload != null) ? payload.Length : 0;
		byte[] raw = new byte[4 + len];
		raw[0] = 244;
		raw[1] = 68;
		raw[2] = (byte)(len & 0xFF);
		raw[3] = (byte)((len >> 8) & 0xFF);
		if (len > 0)
		{
			Buffer.BlockCopy(payload, 0, raw, 4, len);
		}
		return new RecievePacket(raw);
	}

	public static void T230_AC184_StatBoostPills(Phase4Ctx c)
	{
		Console.WriteLine("[T230] AC 184, 1 Stat Boost Pills (34445..34450) & Single Unlock");
		Player p1 = c.P1;
		for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
		AC184 ac184 = new AC184();
		Assert(ac184.ID == 184, "T230 AC184.ID == 184");

		// (a) Valid 34445 (ATK/STR boost pill) below cap 200 -> STR +1, consumes 1, single AC 23,15 unlock
		p1.SetBaseStat((byte)28, (ushort)50);
		Assert(p1.Inv.AddItem((ushort)34445, 2) == 2, "T230a Added 34445 x2 to bag");
		byte slot34445 = FindSlot(p1, 34445);
		Assert(slot34445 >= 1 && slot34445 <= 50, "T230a Located 34445 in bag");
		DrainOutgoingPackets(p1);

		RecievePacket pktOk = MakeClientPacket(new byte[] { 184, 1, slot34445 });
		pktOk.Unpack8();
		ac184.ProcessPkt(p1, pktOk);
		List<byte[]> outOk = DrainOutgoingPackets(p1);
		Assert(CountUnlock23_15(outOk) == 1, "T230a Valid AC 184,1 emitted exactly 1 AC 23,15 (got " + CountUnlock23_15(outOk) + ")");
		Assert(ReadBaseStat(p1, (byte)28) == 51, "T230a Base STR increased 50 -> 51 (got " + ReadBaseStat(p1, (byte)28) + ")");
		Assert(p1.Inv[slot34445].Ammt == 1, "T230a Stack decremented 2 -> 1 (got " + p1.Inv[slot34445].Ammt + ")");

		// (b) At cap 200 -> rejected without consuming pill, single AC 23,15 unlock
		p1.SetBaseStat((byte)28, (ushort)200);
		DrainOutgoingPackets(p1);
		RecievePacket pktCap = MakeClientPacket(new byte[] { 184, 1, slot34445 });
		pktCap.Unpack8();
		ac184.ProcessPkt(p1, pktCap);
		List<byte[]> outCap = DrainOutgoingPackets(p1);
		Assert(CountUnlock23_15(outCap) == 1, "T230b At-cap AC 184,1 emitted exactly 1 AC 23,15 (got " + CountUnlock23_15(outCap) + ")");
		Assert(ReadBaseStat(p1, (byte)28) == 200, "T230b Base STR remained 200");
		Assert(p1.Inv[slot34445].Ammt == 1, "T230b At-cap rejected without consuming 34445");

		// (c) Non-boost-pill item in slot, empty slot, out-of-range slot, truncated packet -> not consumed + single AC 23,15
		PhxItemInfo nonPill = new PhxItemInfo();
		nonPill.ItemID = 59905;
		nonPill.ItemType = (byte)eItemType.Wood;
		nonPill.cellwidth = 1;
		nonPill.cellheight = 1;
		p1.Inv[10].Clear();
		p1.Inv[10].CopyFrom(nonPill);
		p1.Inv[10].Ammt = 1;
		DrainOutgoingPackets(p1);
		RecievePacket pktWrongItem = MakeClientPacket(new byte[] { 184, 1, 10 });
		pktWrongItem.Unpack8();
		ac184.ProcessPkt(p1, pktWrongItem);
		List<byte[]> outWrong = DrainOutgoingPackets(p1);
		Assert(CountUnlock23_15(outWrong) == 1, "T230c Non-pill item emitted exactly 1 AC 23,15");
		Assert(p1.Inv[10].ItemID == 59905 && p1.Inv[10].Ammt == 1, "T230c Non-pill item not consumed");

		DrainOutgoingPackets(p1);
		RecievePacket pktOob = MakeClientPacket(new byte[] { 184, 1, 51 });
		pktOob.Unpack8();
		ac184.ProcessPkt(p1, pktOob);
		Assert(CountUnlock23_15(DrainOutgoingPackets(p1)) == 1, "T230c Out-of-range slot emitted exactly 1 AC 23,15");

		DrainOutgoingPackets(p1);
		RecievePacket pktTrunc = MakeClientPacket(new byte[] { 184, 1 });
		pktTrunc.Unpack8();
		ac184.ProcessPkt(p1, pktTrunc);
		Assert(CountUnlock23_15(DrainOutgoingPackets(p1)) == 1, "T230c Truncated AC 184,1 emitted exactly 1 AC 23,15");

		// (d) 34450 random stat boost pill when only AGI (30) is below 200 -> AGI +1, consumes 1, single AC 23,15
		p1.SetBaseStat((byte)28, (ushort)200);
		p1.SetBaseStat((byte)29, (ushort)200);
		p1.SetBaseStat((byte)27, (ushort)200);
		p1.SetBaseStat((byte)33, (ushort)200);
		p1.SetBaseStat((byte)30, (ushort)100);
		Assert(p1.Inv.AddItem((ushort)34450, 1) == 1, "T230d Added 34450 x1 to bag");
		byte slot34450 = FindSlot(p1, 34450);
		DrainOutgoingPackets(p1);
		RecievePacket pkt34450 = MakeClientPacket(new byte[] { 184, 1, slot34450 });
		pkt34450.Unpack8();
		ac184.ProcessPkt(p1, pkt34450);
		List<byte[]> out34450 = DrainOutgoingPackets(p1);
		Assert(CountUnlock23_15(out34450) == 1, "T230d 34450 emitted exactly 1 AC 23,15");
		Assert(ReadBaseStat(p1, (byte)30) == 101, "T230d 34450 boosted only eligible stat AGI 100 -> 101");
		Assert(CountItem(p1, 34450) == 0, "T230d 34450 consumed");

		Console.WriteLine("  [PASS] T230_AC184_StatBoostPills");
	}

	public static void T231_AC74_SatelliteLocator(Phase4Ctx c)
	{
		Console.WriteLine("[T231] AC 74, 1..4 Satellite Locator (34006 / 34195 / 34373) & Single Unlock");
		Player p1 = c.P1;
		Player p2 = c.P2;
		for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
		AC74 ac74 = new AC74();
		Assert(ac74.ID == 74, "T231 AC74.ID == 74");

		c.Map.MapID = 12000u;
		p2.CurMap = c.Map;
		p2.CurX = 512;
		p2.CurY = 640;

		Type globalType = typeof(AC23).Assembly.GetType("System.cGlobal");
		Assert(globalType != null, "T231 Resolved internal System.cGlobal via reflection");
		FieldInfo fiCdb = globalType.GetField("gCharacterDataBase", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
		Assert(fiCdb != null, "T231 Resolved gCharacterDataBase field");
		object prevCdb = fiCdb.GetValue(null);
		try
		{
			fiCdb.SetValue(null, c.Cdb);
			Encoding big5 = Encoding.GetEncoding(950);

			// (a) Without locator in bag -> safe notice + 1x AC 23,15
			{
				byte[] nameBytes = big5.GetBytes("TestMate");
				byte[] payload = new byte[2 + 1 + nameBytes.Length];
				payload[0] = 74;
				payload[1] = 1;
				payload[2] = (byte)nameBytes.Length;
				Buffer.BlockCopy(nameBytes, 0, payload, 3, nameBytes.Length);
				DrainOutgoingPackets(p1);
				RecievePacket pkt = MakeClientPacket(payload);
				pkt.Unpack8();
				ac74.ProcessPkt(p1, pkt);
				List<byte[]> outPkts = DrainOutgoingPackets(p1);
				Assert(CountUnlock23_15(outPkts) == 1, "T231a Missing locator emitted exactly 1 AC 23,15");
				Assert(HasChatNoticeContaining(outPkts, "衛星定位"), "T231a Missing locator sent chat notice");
			}

			// (b) With 34006 in bag + online target "TestMate" -> reports map/coords, does not consume, 1x AC 23,15
			Assert(p1.Inv.AddItem((ushort)34006, 1) == 1, "T231b Added 34006 to bag");
			{
				byte[] nameBytes = big5.GetBytes("TestMate");
				byte[] payload = new byte[2 + 1 + nameBytes.Length];
				payload[0] = 74;
				payload[1] = 1;
				payload[2] = (byte)nameBytes.Length;
				Buffer.BlockCopy(nameBytes, 0, payload, 3, nameBytes.Length);
				DrainOutgoingPackets(p1);
				RecievePacket pkt = MakeClientPacket(payload);
				pkt.Unpack8();
				ac74.ProcessPkt(p1, pkt);
				List<byte[]> outPkts = DrainOutgoingPackets(p1);
				Assert(CountUnlock23_15(outPkts) == 1, "T231b Found target emitted exactly 1 AC 23,15");
				Assert(HasChatNoticeContaining(outPkts, "12000"), "T231b Chat notice included target map 12000");
				Assert(CountItem(p1, 34006) == 1, "T231b Locator 34006 was not mis-consumed");
			}

			// (c) With 34006 in bag + missing target -> safe notice, does not consume, 1x AC 23,15
			{
				byte[] nameBytes = big5.GetBytes("NoSuchPlayer999");
				byte[] payload = new byte[2 + nameBytes.Length]; // raw without length prefix to test tolerant parser
				payload[0] = 74;
				payload[1] = 1;
				Buffer.BlockCopy(nameBytes, 0, payload, 2, nameBytes.Length);
				DrainOutgoingPackets(p1);
				RecievePacket pkt = MakeClientPacket(payload);
				pkt.Unpack8();
				ac74.ProcessPkt(p1, pkt);
				List<byte[]> outPkts = DrainOutgoingPackets(p1);
				Assert(CountUnlock23_15(outPkts) == 1, "T231c Unknown target emitted exactly 1 AC 23,15");
				Assert(HasChatNoticeContaining(outPkts, "找不到"), "T231c Unknown target sent chat notice");
				Assert(CountItem(p1, 34006) == 1, "T231c Locator 34006 not consumed on unknown target");
			}

			// (d) sub=3 and sub=4 -> safe handling without exception + 1x AC 23,15 each
			{
				DrainOutgoingPackets(p1);
				RecievePacket pkt3 = MakeClientPacket(new byte[] { 74, 3, 1 });
				pkt3.Unpack8();
				ac74.ProcessPkt(p1, pkt3);
				Assert(CountUnlock23_15(DrainOutgoingPackets(p1)) == 1, "T231d sub=3 emitted exactly 1 AC 23,15");

				DrainOutgoingPackets(p1);
				RecievePacket pkt4 = MakeClientPacket(new byte[] { 74, 4 });
				pkt4.Unpack8();
				ac74.ProcessPkt(p1, pkt4);
				Assert(CountUnlock23_15(DrainOutgoingPackets(p1)) == 1, "T231d sub=4 emitted exactly 1 AC 23,15");
				Assert(CountItem(p1, 34006) == 1, "T231d Locator 34006 preserved after sub=3/4");
			}
		}
		finally
		{
			fiCdb.SetValue(null, prevCdb);
		}

		Console.WriteLine("  [PASS] T231_AC74_SatelliteLocator");
	}

	public static void T232_AC23_111_SafeGuardUnlock(Phase4Ctx c)
	{
		Console.WriteLine("[T232] AC 23, 111 Safe Consume & AC 23, 15 Unlock");
		Player p1 = c.P1;
		AC23 ac23 = new AC23();

		// (a) Standard 3-byte packet [23, 111, 2]
		DrainOutgoingPackets(p1);
		RecievePacket pkt = MakeClientPacket(new byte[] { 23, 111, 2 });
		pkt.Unpack8();
		ac23.ProcessPkt(p1, pkt);
		List<byte[]> outPkts = DrainOutgoingPackets(p1);
		Assert(CountUnlock23_15(outPkts) == 1, "T232a AC 23,111,2 emitted exactly 1 AC 23,15 (got " + CountUnlock23_15(outPkts) + ")");
		Assert(HasChatNoticeContaining(outPkts, "已取消操作"), "T232a AC 23,111,2 sent friendly cancel notice");

		// (b) Truncated packet [23, 111] (missing paramByte)
		DrainOutgoingPackets(p1);
		RecievePacket pktTrunc = MakeClientPacket(new byte[] { 23, 111 });
		pktTrunc.Unpack8();
		ac23.ProcessPkt(p1, pktTrunc);
		List<byte[]> outTrunc = DrainOutgoingPackets(p1);
		Assert(CountUnlock23_15(outTrunc) == 1, "T232b Truncated AC 23,111 emitted exactly 1 AC 23,15");

		Console.WriteLine("  [PASS] T232_AC23_111_SafeGuardUnlock");
	}

	public static void T240_InventoryEquipMallBox_PacketSyncAudit(Phase4Ctx c)
	{
		Console.WriteLine("[T240] Inventory/EquipManager/MallBoxHelper Packet Sync & Boundary Audit");
		Player p1 = c.P1;
		ClearBag(p1);
		for (byte e = 1; e <= 6; e++) p1[e].Clear();

		// (a) Inventory.SendSlotRefresh preserves mounted vehicle AND original slot index
		{
			PhxItemInfo vehInfo = new PhxItemInfo();
			vehInfo.ItemID = 42001;
			vehInfo.cellwidth = 1;
			vehInfo.cellheight = 1;
			p1.Inv[5].CopyFrom(vehInfo);
			p1.Inv[5].Ammt = 1;
			p1.Inv[5].Forge = 3;
			PropertyInfo piVehId = typeof(Player).GetProperty("ActiveVehicleId");
			PropertyInfo piVehItemId = typeof(Player).GetProperty("ActiveVehicleItemId");
			piVehId.SetValue(p1, (ushort)42001, null);
			piVehItemId.SetValue(p1, (ushort)42001, null);
			DrainOutgoingPackets(p1);
			p1.Inv.SendSlotRefresh(5);
			Assert(p1.ActiveVehicleId == 42001 && p1.ActiveVehicleItemId == 42001,
				"T240a SendSlotRefresh preserved mounted vehicle state");
			Assert(p1.Inv[5].ItemID == 42001 && p1.Inv[5].Forge == 3,
				"T240a SendSlotRefresh kept item in original slot 5 (slot5=" + p1.Inv[5].ItemID + ")");
			piVehId.SetValue(p1, (ushort)0, null);
			piVehItemId.SetValue(p1, (ushort)0, null);
			p1.Inv[5].Clear();
		}

		// (b) Inventory.PackItemTail26 encodes enhanceable saddle Forge in tail[22] vs normal equip in tail[18]
		{
			byte[] saddleTail = Inventory.PackItemTail26(25535, 0, 0, 9, 0, 0);
			Assert(saddleTail.Length == 26 && saddleTail[22] == 9 && saddleTail[18] == 0,
				"T240b PackItemTail26 saddle 25535 placed Forge=9 at tail[22]");
			byte[] normalTail = Inventory.PackItemTail26(10002, 0, 61044, 7, 2, 10005);
			Assert(normalTail.Length == 26 && normalTail[18] == 7 && normalTail[22] == 0 && normalTail[19] == 2
				&& BitConverter.ToUInt16(normalTail, 8) == 61044 && BitConverter.ToUInt16(normalTail, 20) == 10005,
				"T240b PackItemTail26 normal equip packed SocketID/Forge/BombID/SewID");
		}

		// (c) Inventory.ProcessSocket (case 3/15) & EquipManager.ProcessSocket (case 11/12) boundary AC 23,15 unlock
		{
			DrainOutgoingPackets(p1);
			p1.Inv.ProcessSocket(new RecievePacket(new byte[] { 244, 68, 2, 0, 23, 15 }));
			Assert(CountUnlock23_15(DrainOutgoingPackets(p1)) == 1, "T240c Inventory case 15 truncated emitted AC 23,15");

			DrainOutgoingPackets(p1);
			p1.Inv.ProcessSocket(new RecievePacket(new byte[] { 244, 68, 3, 0, 23, 3, 0 }));
			Assert(CountUnlock23_15(DrainOutgoingPackets(p1)) == 1, "T240c Inventory case 3 slot=0 emitted AC 23,15");

			DrainOutgoingPackets(p1);
			p1.ProcessSocket(p1, new RecievePacket(new byte[] { 244, 68, 3, 0, 23, 11, 0 }));
			Assert(CountUnlock23_15(DrainOutgoingPackets(p1)) == 1, "T240c EquipManager case 11 slot=0 emitted AC 23,15");

			DrainOutgoingPackets(p1);
			p1.ProcessSocket(p1, new RecievePacket(new byte[] { 244, 68, 3, 0, 23, 12, 9 }));
			Assert(CountUnlock23_15(DrainOutgoingPackets(p1)) == 1, "T240c EquipManager case 12 oob slot emitted AC 23,15");
		}

		// (d) EquipManager LoadStats CurSP > 65535, TakeGold decrement-before-send, SetBaseStat HP/SP clamp
		{
			List<long[]> st = new List<long[]>();
			st.Add(new long[] { 26L, 70000L });
			p1.LoadStats(st);
			Assert(p1.CurSP == 70000, "T240d LoadStats preserved CurSP=70000 without ushort truncation (got " + p1.CurSP + ")");

			p1.SetGold(500);
			DrainOutgoingPackets(p1);
			Assert(p1.TakeGold(120) && p1.Gold == 380, "T240d TakeGold(120) decremented Gold to 380");
			List<byte[]> goldPkts = DrainOutgoingPackets(p1);
			bool sawGold120 = false;
			for (int i = 0; i < goldPkts.Count; i++)
			{
				byte[] b = goldPkts[i];
				if (b != null && b.Length >= 10 && b[4] == 26 && b[5] == 2 && BitConverter.ToUInt32(b, 6) == 120u) sawGold120 = true;
			}
			Assert(sawGold120, "T240d TakeGold emitted AC 26,2 with deducted amount=120");

			int oldCon = p1.Con;
			p1.SetBaseStat((byte)29, (ushort)50);
			p1.FillHP();
			p1.SetBaseStat((byte)29, (ushort)1);
			Assert(p1.CurHP <= p1.FullHP, "T240d SetBaseStat(Con) clamped CurHP <= FullHP");
			p1.SetBaseStat((byte)29, (ushort)oldCon);
			p1.FillHP();
		}

		// (e) MallBoxHelper 34105 repair equipped item emits AC 23,11 + AC 8,1; 34083 full bag restores ticket
		{
			ClearBag(p1);
			Item eq = new Item(c.ItemDat.GetItemByID(10002));
			eq.Damage = 50;
			p1.Wear(3, eq);
			Assert(p1.Inv.AddItem(34105, 1) > 0, "T240e Added 34105 repair kit");
			byte repSlot = 0;
			Assert(p1.Inv.ContainsItem(34105, out repSlot), "T240e Found 34105 at slot " + repSlot);
			DrainOutgoingPackets(p1);
			Assert(MallBoxHelper.TryOpenBox(p1, repSlot, 34105), "T240e 34105 repair succeeded");
			Assert(p1[3].Damage == 0, "T240e Equipped 10002 Damage reset to 0");
			List<byte[]> repPkts = DrainOutgoingPackets(p1);
			bool saw23_11 = false, saw8_1 = false;
			for (int i = 0; i < repPkts.Count; i++)
			{
				byte[] b = repPkts[i];
				if (b != null && b.Length >= 6 && b[4] == 23 && b[5] == 11) saw23_11 = true;
				if (b != null && b.Length >= 6 && b[4] == 8 && b[5] == 1) saw8_1 = true;
			}
			Assert(saw23_11 && saw8_1, "T240e 34105 equipped repair synced both AC 23,11 and AC 8,1");
			p1[3].Clear();

			// 34083 full bag rollback (stack of 2 so removing 1 does not free a slot)
			ClearBag(p1);
			PhxItemInfo filler = new PhxItemInfo();
			filler.ItemID = 10002;
			filler.cellwidth = 1;
			filler.cellheight = 1;
			for (byte s = 2; s <= 50; s++)
			{
				p1.Inv[s].CopyFrom(filler);
				p1.Inv[s].Ammt = 1;
			}
			PhxItemInfo riddleInfo = c.ItemDat.GetItemByID(34083) ?? new PhxItemInfo { ItemID = 34083, cellwidth = 1, cellheight = 1 };
			p1.Inv[1].CopyFrom(riddleInfo);
			p1.Inv[1].Ammt = 2;
			DrainOutgoingPackets(p1);
			MallBoxHelper.TryOpenBox(p1, 1, 34083);
			Assert(CountItem(p1, 34083) == 2, "T240e 34083 full-bag failure rolled back ticket (count=" + CountItem(p1, 34083) + ")");
			ClearBag(p1);
		}

		Console.WriteLine("  [PASS] T240_InventoryEquipMallBox_PacketSyncAudit");
	}

	public static void T241_PlaygroundMallStore_EconomySyncAudit(Phase4Ctx c)
	{
		Console.WriteLine("[T241] AC71/AC75/AC80 Economy & Packet Sync Audit");
		Player p1 = c.P1;
		ClearBag(p1);

		UserDataBase udb = new UserDataBase();
		TestEnv.ConfigureDb(udb);
		Type cGlobalType = typeof(AC75).Assembly.GetType("System.cGlobal");
		FieldInfo fiUdb = cGlobalType.GetField("gUserDataBase", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
		object prevUdb = fiUdb.GetValue(null);
		FieldInfo fiUa = typeof(Player).GetField("m_useracc", BindingFlags.Instance | BindingFlags.NonPublic);
		object prevUa = fiUa.GetValue(p1);
		byte prevSlot = p1.Slot;
		fiUdb.SetValue(null, udb);
		try
		{
			uint testUid = 0u;
			string[] udOut = null;
			Assert(udb.GetUserData("phase4_t241_test", "pw", out testUid, out udOut) && testUid > 0u, "T241 created test user");
			Assert(udb.UpdateUser(testUid, null, 500), "T241 set IM=500");
			User ua = new User();
			ua.DataBaseID = testUid;
			ua.UserName = "phase4_t241_test";
			ua.IM = 500;
			fiUa.SetValue(p1, ua);
			p1.Slot = 1;

			// (a) AC71.RefundPayment exact token item ID (34008 / 34157)
			ClearBag(p1);
			AC71.RefundPayment(p1, 2, 0, 1, AC71.JoyTokenItemId);
			Assert(CountItem(p1, AC71.JoyTokenItemId) == 1 && CountItem(p1, AC71.PlaygroundTokenItemId) == 0,
				"T241a RefundPayment refunded exact token 34008 instead of 34007");
			AC71.RefundPayment(p1, 2, 0, 1, AC71.ArcadeTokenItemId);
			Assert(CountItem(p1, AC71.ArcadeTokenItemId) == 1,
				"T241a RefundPayment refunded exact token 34157");

			MethodInfo miClearFlip = typeof(AC71).GetMethod("ClearFlipCardSession", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
			MethodInfo miHasFlip = typeof(AC71).GetMethod("HasActiveFlipCardSession", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
			MethodInfo miFlipAct = typeof(AC71).GetMethod("HandleFlipCardAction", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
			MethodInfo miRefundIm = typeof(AC75).GetMethod("RefundImOrLog", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);

			// (b) AC71 FlipCard full-bag finish must NOT emit 57,9,4 before AddItem check
			ClearBag(p1);
			p1.Inv.AddItem(AC71.PlaygroundTokenItemId, 1);
			miClearFlip.Invoke(null, new object[] { p1.CharID });
			AC71 ac71 = new AC71();
			DrainOutgoingPackets(p1);
			RecievePacket startFlip = MakeClientPacket(new byte[] { 71, 16, 2 });
			startFlip.Unpack8();
			ac71.ProcessPkt(p1, startFlip);
			Assert((bool)miHasFlip.Invoke(null, new object[] { p1.CharID }), "T241b FlipCard session started");
			// Fill all 50 bag slots with non-stackable 10002 so prize AddItem fails
			PhxItemInfo eqFiller = c.ItemDat.GetItemByID(10002) ?? new PhxItemInfo { ItemID = 10002, cellwidth = 1, cellheight = 1 };
			for (byte s = 1; s <= 50; s++)
			{
				p1.Inv[s].CopyFrom(eqFiller);
				p1.Inv[s].Ammt = 1;
			}
			DrainOutgoingPackets(p1);
			// Flip 4 cards (1,2,3,4 or matching pair on 1,2) until session finishes
			for (byte ci = 1; ci <= 8 && (bool)miHasFlip.Invoke(null, new object[] { p1.CharID }); ci++)
			{
				miFlipAct.Invoke(null, new object[] { p1, (byte)3, ci, true });
			}
			List<byte[]> flipPkts = DrainOutgoingPackets(p1);
			bool saw57_9_4 = false, saw71_16_2 = false;
			for (int i = 0; i < flipPkts.Count; i++)
			{
				byte[] b = flipPkts[i];
				if (b != null && b.Length >= 7 && b[4] == 57 && b[5] == 9 && b[6] == 4) saw57_9_4 = true;
				if (b != null && b.Length >= 7 && b[4] == 71 && b[5] == 16 && b[6] == 2) saw71_16_2 = true;
			}
			Assert(!saw57_9_4 && saw71_16_2, "T241b FlipCard full-bag finish emitted 71,16,2 without premature 57,9,4 reveal");
			Assert(p1.UserAcc.IM == 500, "T241b FlipCard full-bag finish refunded IM back to 500 (got " + p1.UserAcc.IM + ")");
			ClearBag(p1);

			// (c) AC75.Buy emits single 75,3 / 75,9 balance pair (no duplicate SendBalance) & RefundImOrLog safety
			AC75 ac75 = new AC75();
			List<MallCatalogEntry> catalog = AC75.GetMallCatalogSnapshot();
			MallCatalogEntry firstItem = (catalog != null && catalog.Count > 0) ? catalog[0] : null;
			if (firstItem != null && firstItem.Cost > 0 && firstItem.Cost <= p1.UserAcc.IM)
			{
				DrainOutgoingPackets(p1);
				SendPacket rawBuy = new SendPacket(17652);
				rawBuy.Pack8(75);
				rawBuy.Pack8(1);
				rawBuy.Pack8(1);
				rawBuy.Pack16(firstItem.ItemID);
				rawBuy.Pack8(firstItem.Category);
				rawBuy.Pack8(1);
				rawBuy.Pack16(firstItem.Order);
				RecievePacket buyPkt = new RecievePacket(rawBuy.Buffer);
				buyPkt.Unpack8();
				ac75.ProcessPkt(p1, buyPkt);
				List<byte[]> buyOut = DrainOutgoingPackets(p1);
				int cnt75_3 = 0, cnt75_9 = 0;
				for (int i = 0; i < buyOut.Count; i++)
				{
					byte[] b = buyOut[i];
					if (b != null && b.Length >= 6 && b[4] == 75 && b[5] == 3) cnt75_3++;
					if (b != null && b.Length >= 6 && b[4] == 75 && b[5] == 9) cnt75_9++;
				}
				Assert(cnt75_3 == 1 && cnt75_9 == 1, "T241c AC75.Buy emitted exactly 1x 75,3 and 1x 75,9 (got " + cnt75_3 + "/" + cnt75_9 + ")");
			}
			int imBeforeRefund = p1.UserAcc.IM;
			Assert((bool)miRefundIm.Invoke(null, new object[] { p1, 10, "T241c" }) && p1.UserAcc.IM == imBeforeRefund + 10, "T241c RefundImOrLog restored +10 IM");

			// (d) AC80 sub=3 pet upgrade sends SendPetAllStats & single 75,3/9
			PetData pet = new PetData();
			pet.NpcID = 17001;
			pet.Level = 10;
			pet.Slot = 1;
			p1.RemovePet(1, false);
			Assert(p1.AddPet(pet, false), "T241d Added test pet");
			p1.SetActivePet(1, false);
			if (p1.Level < 30) p1.TotalExp = Math.Max(p1.TotalExp, 500000L);
			DrainOutgoingPackets(p1);
			AC80 ac80 = new AC80();
			RecievePacket petUpPkt = MakeClientPacket(new byte[] { 80, 3 });
			petUpPkt.Unpack8();
			ac80.ProcessPkt(p1, petUpPkt);
			List<byte[]> upOut = DrainOutgoingPackets(p1);
			bool sawPetStat = false;
			int up75_3 = 0;
			for (int i = 0; i < upOut.Count; i++)
			{
				byte[] b = upOut[i];
				if (b != null && b.Length >= 7 && b[4] == 8 && b[5] == 2 && b[6] == 4) sawPetStat = true;
				if (b != null && b.Length >= 6 && b[4] == 75 && b[5] == 3) up75_3++;
			}
			Assert(sawPetStat, "T241d AC80,3 emitted SendPetAllStats (AC 8,2,4)");
			Assert(up75_3 == 1, "T241d AC80,3 emitted exactly 1x 75,3 balance sync (got " + up75_3 + ")");
			p1.SetActivePet(0, false);
			p1.RemovePet(1, false);
		}
		finally
		{
			MethodInfo miClearFlipFin = typeof(AC71).GetMethod("ClearFlipCardSession", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
			if (miClearFlipFin != null) miClearFlipFin.Invoke(null, new object[] { p1.CharID });
			fiUa.SetValue(p1, prevUa);
			p1.Slot = prevSlot;
			fiUdb.SetValue(null, prevUdb);
			ClearBag(p1);
		}

		Console.WriteLine("  [PASS] T241_PlaygroundMallStore_EconomySyncAudit");
	}

	public static void T276_StatCapOver999_AC08_EquipManager_ResetScrolls(Phase4Ctx c)
	{
		Console.WriteLine("[T276] Single-Stat Cap >999 / 2000 / 2048 (AC08, EquipManager, PetPackets, 34089/34137, Mounted Saddle)");
		Player p1 = c.P1;
		AC08 ac08 = new AC08();
		AC23 ac23 = new AC23();
		Player.OnSpecialItemUsed = MallBoxHelper.TryOpenBox;
		Player.OnSpecialItemUsedWithTarget = MallBoxHelper.TryOpenBoxWithTarget;

		ushort origPotential = p1.Potential;
		ushort origSkillPoints = p1.SkillPoints;
		ushort origStr = ReadPlayerBaseStat(p1, 28);
		ushort origCon = ReadPlayerBaseStat(p1, 29);
		ushort origInt = ReadPlayerBaseStat(p1, 27);
		ushort origWis = ReadPlayerBaseStat(p1, 33);
		ushort origAgi = ReadPlayerBaseStat(p1, 30);

		try
		{
			ClearBag(p1);
			ClearAllPets(p1);

			// 276a. AC08 player stat allocation past 999 -> 2000 -> 2048 (Potential 12) without clamp or byte truncation
			p1.Potential = 12;
			p1.SkillPoints = 100;
			p1.SetBaseStat((byte)28, (ushort)1995); // STR=1995
			p1.SetBaseStat((byte)29, (ushort)50);
			p1.SetBaseStat((byte)27, (ushort)50);
			p1.SetBaseStat((byte)33, (ushort)50);
			p1.SetBaseStat((byte)30, (ushort)1000); // AGI=1000
			DrainOutgoingPackets(p1);

			SendPacket rawAllocP = new SendPacket(17652);
			rawAllocP.Pack8(8);
			rawAllocP.Pack8(1);
			rawAllocP.Pack8(0);    // target=0 (player)
			rawAllocP.Pack8(1);    // count=1
			rawAllocP.Pack8(28);   // statId=28 (STR)
			rawAllocP.Pack32(53u); // 1995 + 53 = 2048
			RecievePacket pktAllocP = new RecievePacket(rawAllocP.Buffer);
			pktAllocP.Unpack8();
			ac08.ProcessPkt(p1, pktAllocP);
			List<byte[]> outP = DrainOutgoingPackets(p1);

			Assert(ReadPlayerBaseStat(p1, 28) == 2048 && p1.Str == 2048 && p1.SkillPoints == 47,
				"276a AC08 allocated player STR 1995 -> 2048 without 602/650/999 clamp (got " + p1.Str + ")");
			bool sawStr2048Pkt = false;
			for (int i = 0; i < outP.Count; i++)
			{
				byte[] b = outP[i];
				if (b != null && b.Length >= 12 && b[4] == 8 && b[5] == 1 && b[6] == 28)
				{
					uint v = (uint)(b[8] | (b[9] << 8) | (b[10] << 16) | (b[11] << 24));
					if (v == 2048u) sawStr2048Pkt = true;
				}
			}
			Assert(sawStr2048Pkt, "276a S->C AC 8,1 encoded player STR=2048 as 32-bit uint without truncation");

			// 276b. AC08 pet stat allocation past 999 -> 2048 + S->C AC 8,2 encoding
			PetData pet = PetHelper.CreateByNpcId(17287);
			if (pet == null)
			{
				pet = new PetData();
				pet.NpcID = 17287;
				pet.Name = "HighStatPet";
			}
			pet.Level = 199;
			pet.Potential = 12;
			pet.Str = 1998;
			pet.Con = 1000;
			pet.Int = 500;
			pet.Wis = 500;
			pet.Agi = 1200;
			pet.SkillPoints = 100;
			pet.EnsureArrays();
			Assert(p1.AddPet(pet, false), "276b Added high-stat pet");
			p1.SetActivePet(pet.Slot, false);
			DrainOutgoingPackets(p1);

			SendPacket rawAllocPet = new SendPacket(17652);
			rawAllocPet.Pack8(8);
			rawAllocPet.Pack8(1);
			rawAllocPet.Pack8(pet.Slot); // target=petSlot
			rawAllocPet.Pack8(1);        // count=1
			rawAllocPet.Pack8(28);       // statId=28 (STR)
			rawAllocPet.Pack32(50u);     // 1998 + 50 = 2048
			RecievePacket pktAllocPet = new RecievePacket(rawAllocPet.Buffer);
			pktAllocPet.Unpack8();
			ac08.ProcessPkt(p1, pktAllocPet);
			List<byte[]> outPet = DrainOutgoingPackets(p1);

			Assert(pet.Str == 2048 && pet.SkillPoints == 50,
				"276b AC08 allocated pet STR 1998 -> 2048 without truncation (got " + pet.Str + ")");
			bool sawPetStr2048 = false;
			for (int i = 0; i < outPet.Count; i++)
			{
				byte[] b = outPet[i];
				if (b != null && b.Length >= 15 && b[4] == 8 && b[5] == 2 && b[6] == 4 && b[7] == pet.Slot && b[9] == 28)
				{
					uint v = (uint)(b[11] | (b[12] << 8) | (b[13] << 16) | (b[14] << 24));
					if (v == 2048u) sawPetStr2048 = true;
				}
			}
			Assert(sawPetStr2048, "276b S->C AC 8,2 encoded pet STR=2048 as 32-bit uint without truncation");

			// 276c. Stat reset scrolls 34089 (player) and 34137 (pet, 5 pts) at >999 / 2000+ preserve exact values
			Assert(p1.Inv.AddItem((ushort)34089, 1) == 1, "276c Added 34089 x1");
			byte s34089 = FindSlot(p1, 34089);
			ushort spBefore = p1.SkillPoints;
			DrainOutgoingPackets(p1);
			DispatchAC23(ac23, p1, new byte[] { 23, 83, s34089, 1, 0, 1 }); // minusStat=1 (STR)
			Assert(CountUnlock23_15(DrainOutgoingPackets(p1)) == 1
				&& ReadPlayerBaseStat(p1, 28) == 2047 && p1.SkillPoints == (ushort)(spBefore + 1) && CountItem(p1, 34089) == 0,
				"276c AC 23,83 34089 decremented player STR 2048 -> 2047 cleanly");

			Assert(p1.Inv.AddItem((ushort)34137, 1) == 1, "276c Added 34137 x1");
			byte s34137 = FindSlot(p1, 34137);
			DrainOutgoingPackets(p1);
			DispatchAC23(ac23, p1, new byte[] { 23, 85, s34137, 1, pet.Slot, 1, 5 }); // STR(1) -> AGI(5)
			Assert(CountUnlock23_15(DrainOutgoingPackets(p1)) == 1
				&& pet.Str == 2043 && pet.Agi == 1205 && CountItem(p1, 34137) == 0,
				"276c AC 23,85 34137 moved 5 pts pet STR(2048->2043) to AGI(1200->1205) cleanly");

			// 276d. High-stat mounted saddle bonus (+200 forge 25535 on STR=2043 Lv=199 pet) has no overflow
			pet.EquipIds[5] = 25535;
			pet.EquipForges[5] = 200;
			int atkBeforeMount = p1.FullAtk;
			Assert(p1.MountPet(pet.Slot, false), "276d Mounted high-stat pet");
			p1.RecalcMountedSaddleBonuses(false);
			Assert(p1.FullAtk > atkBeforeMount && p1.FullAtk < 1000000,
				"276d Mounted saddle bonus on high-stat pet computed positively without overflow (" + atkBeforeMount + " -> " + p1.FullAtk + ")");
			p1.DismountPet(false);
		}
		finally
		{
			p1.DismountPet(false);
			p1.Potential = origPotential;
			p1.SkillPoints = origSkillPoints;
			p1.SetBaseStat((byte)28, origStr);
			p1.SetBaseStat((byte)29, origCon);
			p1.SetBaseStat((byte)27, origInt);
			p1.SetBaseStat((byte)33, origWis);
			p1.SetBaseStat((byte)30, origAgi);
			ClearAllPets(p1);
			ClearBag(p1);
			DrainOutgoingPackets(p1);
		}
		Console.WriteLine("  [PASS] T276_StatCapOver999_AC08_EquipManager_ResetScrolls");
	}
}
