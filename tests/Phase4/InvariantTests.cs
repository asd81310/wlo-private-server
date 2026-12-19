#pragma warning disable 168
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using DataBase;
using DataFiles;
using Game;
using Game.Code;
using Server;
using Wonderland_Private_Server.ActionCodes;

// Domain: Invariants (use dev.ps1 -Suite 4 -TestFilter Invariant)
static partial class Phase4Tests
{
	private static PetData MakeInvariantPet(ushort npcId, string name)
	{
		PetData pet = new PetData();
		pet.NpcID = npcId;
		pet.Name = name;
		pet.Level = 20;
		pet.Str = 20;
		pet.Con = 20;
		pet.Int = 20;
		pet.Wis = 20;
		pet.Agi = 20;
		pet.Amity = 60;
		pet.EnsureArrays();
		pet.CurHP = pet.FullHP;
		pet.CurSP = pet.FullSP;
		return pet;
	}

	private static PhxItemInfo MakeInvariantItemInfo(ushort id, eItemType type, byte w, byte h, byte equipPos, ushort lv, byte rank)
	{
		PhxItemInfo info = new PhxItemInfo();
		info.ItemID = id;
		info.ItemType = (byte)type;
		info.cellwidth = w;
		info.cellheight = h;
		info.Equippos = equipPos;
		info.level = lv;
		info.rank = rank;
		return info;
	}

	private static void ApplyPetPacketsToMirror(List<byte[]> pkts, ushort[] mirror, uint ownerCharId)
	{
		if (pkts == null) return;
		for (int i = 0; i < pkts.Count; i++)
		{
			byte[] b = pkts[i];
			if (b == null || b.Length < 6) continue;
			if (b[4] == 15 && b[5] == 1 && b.Length >= 12)
			{
				// PetPackets.Add: b[6..9] = ownerCharId, b[10..11] = npcId (low 16 bits of Pack32)
				uint pktOwner = (uint)(b[6] | (b[7] << 8) | (b[8] << 16) | (b[9] << 24));
				if (pktOwner != ownerCharId) continue;
				ushort npcId = (ushort)(b[10] | (b[11] << 8));
				int placed = 0;
				for (int s = 1; s <= 4; s++)
				{
					if (mirror[s] == 0)
					{
						mirror[s] = npcId;
						placed = s;
						break;
					}
				}
				Assert(placed >= 1 && placed <= 4, "T222 AC 15,1 received when client mirror 1..4 had no empty slot (npcId=" + npcId + ")");
			}
			else if (b[4] == 15 && b[5] == 2 && b.Length >= 11)
			{
				// PetPackets.Remove: b[6..9] = ownerCharId, b[10] = slot (1..4)
				uint pktOwner = (uint)(b[6] | (b[7] << 8) | (b[8] << 16) | (b[9] << 24));
				if (pktOwner != ownerCharId) continue;
				byte slot = b[10];
				Assert(slot >= 1 && slot <= 4, "T222 AC 15,2 slot out of range: " + slot);
				mirror[slot] = 0;
			}
		}
	}

	private static void AssertPetMirrorMatchesServer(Player p, ushort[] mirror, string label)
	{
		for (byte s = 1; s <= 4; s++)
		{
			PetData pet = p.GetPet(s);
			ushort srvNpcId = (pet != null) ? pet.NpcID : (ushort)0;
			Assert(srvNpcId == mirror[s],
				label + " slot " + s + " mismatch: server=" + srvNpcId + " clientMirror=" + mirror[s]);
			if (pet != null)
			{
				Assert(pet.Slot == s,
					label + " slot " + s + " pet.Slot inconsistent: " + pet.Slot);
			}
		}
	}

	private static void AssertInventorySlotIntegrity(Player p, string label)
	{
		for (byte s = 1; s <= 50; s++)
		{
			InvItem it = p.Inv[s];
			Assert(!(it.Ammt == 0 && it.ItemID != 0),
				label + " slot " + s + " has Ammt==0 && ItemID==" + it.ItemID);
			if (it.ItemID != 0)
			{
				Assert(it.Parent == 0,
					label + " primary slot " + s + " (ItemID=" + it.ItemID + ") has non-zero Parent=" + it.Parent);
				Assert(it.Ammt > 0,
					label + " primary slot " + s + " (ItemID=" + it.ItemID + ") has Ammt=" + it.Ammt);
			}
			if (it.Parent != 0)
			{
				Assert(it.Parent >= 1 && it.Parent <= 50,
					label + " slot " + s + " has out-of-range Parent=" + it.Parent);
				InvItem parentItem = p.Inv[it.Parent];
				Assert(parentItem.ItemID != 0 && parentItem.Parent == 0,
					label + " slot " + s + " has orphan Parent=" + it.Parent + " (parent ItemID=" + parentItem.ItemID + ", parent Parent=" + parentItem.Parent + ")");
			}
		}
	}

	private static Dictionary<ushort, int> SnapshotItemTotals(Player p)
	{
		Dictionary<ushort, int> totals = new Dictionary<ushort, int>();
		for (byte s = 1; s <= 50; s++)
		{
			InvItem it = p.Inv[s];
			if (it.ItemID != 0 && it.Ammt > 0)
			{
				int cur;
				if (!totals.TryGetValue(it.ItemID, out cur)) cur = 0;
				totals[it.ItemID] = cur + (int)it.Ammt;
			}
		}
		return totals;
	}

	private static void AssertItemTotalsEqual(Dictionary<ushort, int> before, Dictionary<ushort, int> after, string label)
	{
		Assert(before.Count == after.Count,
			label + " distinct ItemID count changed: before=" + before.Count + " after=" + after.Count);
		foreach (KeyValuePair<ushort, int> kv in before)
		{
			int afterQty;
			bool exists = after.TryGetValue(kv.Key, out afterQty);
			Assert(exists && afterQty == kv.Value,
				label + " ItemID " + kv.Key + " total mismatch: before=" + kv.Value + " after=" + (exists ? afterQty : -1));
		}
	}

	private static IDictionary GetStaticDict(Type ownerType, string fieldName)
	{
		FieldInfo fi = ownerType.GetField(fieldName, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
		Assert(fi != null, "T224 reflection missing field " + ownerType.Name + "." + fieldName);
		IDictionary dict = fi.GetValue(null) as IDictionary;
		Assert(dict != null, "T224 field " + ownerType.Name + "." + fieldName + " is not IDictionary");
		return dict;
	}

	public static void T222_Invariant_PetSparseSlotMirror(Phase4Ctx c)
	{
		Console.WriteLine("[T222] Invariant: Pet Sparse 4-Slot Packet Mirror (40-step seeded sequence + Login Compaction)");
		const uint cid = 99222u;
		CleanupAll(c.Cdb, cid);
		Player p = CreateTestPlayer(cid, "T222PetMirror", c.ItemDat);
		try
		{
			DrainOutgoingPackets(p);
			ushort[] mirror = new ushort[5]; // 1..4 client mirror
			Random rng = new Random(20260419);
			ushort nextNpcId = 21001;

			for (int step = 1; step <= 40; step++)
			{
				List<byte> occupied = new List<byte>();
				for (byte s = 1; s <= 4; s++)
				{
					if (p.GetPet(s) != null) occupied.Add(s);
				}

				int op;
				if (occupied.Count == 0)
				{
					op = 0; // AddPet
				}
				else if (occupied.Count == 4)
				{
					// Choose among RemovePet (1), ReplacePetInSlot+Refresh (2), RefreshRebornPetClient (3)
					op = 1 + rng.Next(3);
				}
				else
				{
					op = rng.Next(4);
				}

				if (op == 0)
				{
					ushort npcId = nextNpcId++;
					PetData pet = MakeInvariantPet(npcId, "P" + npcId);
					bool added = p.AddPet(pet, true);
					Assert(added, "T222 step " + step + " AddPet succeeded");
				}
				else if (op == 1)
				{
					byte slot = occupied[rng.Next(occupied.Count)];
					bool removed = p.RemovePet(slot, true);
					Assert(removed, "T222 step " + step + " RemovePet(" + slot + ", true) succeeded");
				}
				else if (op == 2)
				{
					byte slot = occupied[rng.Next(occupied.Count)];
					ushort npcId = nextNpcId++;
					PetData replacement = MakeInvariantPet(npcId, "R" + npcId);
					bool replaced = p.ReplacePetInSlot(slot, replacement);
					Assert(replaced, "T222 step " + step + " ReplacePetInSlot(" + slot + ") succeeded");
					// ReplacePetInSlot updates server state only; RefreshRebornPetClient syncs AC 15,2 -> AC 15,1
					p.RefreshRebornPetClient(replacement);
				}
				else
				{
					byte slot = occupied[rng.Next(occupied.Count)];
					PetData existing = p.GetPet(slot);
					Assert(existing != null, "T222 step " + step + " existing pet at slot " + slot);
					p.RefreshRebornPetClient(existing);
				}

				List<byte[]> pkts = DrainOutgoingPackets(p);
				ApplyPetPacketsToMirror(pkts, mirror, cid);
				AssertPetMirrorMatchesServer(p, mirror, "T222 step " + step + " op=" + op);
			}

			// Force a sparse gap (e.g. slots 2 and 4 occupied, 1 and 3 empty) and verify CompactPetSlotsForLogin -> 1..N
			for (byte s = 1; s <= 4; s++)
			{
				if (p.GetPet(s) != null) p.RemovePet(s, true);
			}
			ApplyPetPacketsToMirror(DrainOutgoingPackets(p), mirror, cid);
			AssertPetMirrorMatchesServer(p, mirror, "T222 pre-compact clear");

			PetData c1 = MakeInvariantPet(25001, "C1");
			PetData c2 = MakeInvariantPet(25002, "C2");
			PetData c3 = MakeInvariantPet(25003, "C3");
			PetData c4 = MakeInvariantPet(25004, "C4");
			Assert(p.AddPet(c1, true) && p.AddPet(c2, true) && p.AddPet(c3, true) && p.AddPet(c4, true),
				"T222 seeded 4 pets before gap creation");
			Assert(p.RemovePet(1, true) && p.RemovePet(3, true),
				"T222 removed slots 1 and 3 to create sparse layout [_, 25002, _, 25004]");
			ApplyPetPacketsToMirror(DrainOutgoingPackets(p), mirror, cid);
			AssertPetMirrorMatchesServer(p, mirror, "T222 sparse [_, 25002, _, 25004]");

			bool compacted = p.CompactPetSlotsForLogin();
			Assert(compacted, "T222 CompactPetSlotsForLogin reported changes on sparse layout");
			Assert(p.GetPet(1) != null && p.GetPet(1).NpcID == 25002 && p.GetPet(1).Slot == 1,
				"T222 compacted slot 1 == 25002");
			Assert(p.GetPet(2) != null && p.GetPet(2).NpcID == 25004 && p.GetPet(2).Slot == 2,
				"T222 compacted slot 2 == 25004");
			Assert(p.GetPet(3) == null && p.GetPet(4) == null,
				"T222 compacted slots 3..4 are empty");
			Assert(!p.CompactPetSlotsForLogin(), "T222 CompactPetSlotsForLogin is idempotent on dense 1..N layout");
		}
		finally
		{
			CleanupAll(c.Cdb, cid);
		}
	}

	public static void T223_Invariant_InventorySortAndSlotIntegrity(Phase4Ctx c)
	{
		Console.WriteLine("[T223] Invariant: Inventory Add/Remove/SortAndSync Slot Integrity, Count Conservation & AC 23,9->23,5 Order");
		const uint cid = 99223u;
		CleanupAll(c.Cdb, cid);
		Player p = CreateTestPlayer(cid, "T223InvSort", c.ItemDat);
		try
		{
			for (byte s = 1; s <= 50; s++) p.Inv[s].Clear();
			p.Inv.RebuildOccupancy();

			PhxItemInfo stackFoodA = MakeInvariantItemInfo(59201, eItemType.Prepared_Food, 1, 1, 0, 1, 1);
			PhxItemInfo stackFoodB = MakeInvariantItemInfo(59202, eItemType.Prepared_Food, 1, 1, 0, 1, 1);
			PhxItemInfo stackMat   = MakeInvariantItemInfo(59203, eItemType.Wood, 1, 1, 0, 1, 1);
			PhxItemInfo eqHead     = MakeInvariantItemInfo(59210, eItemType.Head_Item, 1, 1, 1, 40, 8);
			PhxItemInfo eqBody     = MakeInvariantItemInfo(59211, eItemType.Body_Item, 1, 1, 2, 50, 10);
			PhxItemInfo bigVeh     = MakeInvariantItemInfo(59220, eItemType.Vehicle, 2, 2, 0, 1, 1);

			PhxItemInfo[] pool = new PhxItemInfo[] { stackFoodA, stackFoodB, stackMat, eqHead, eqBody };
			Random rng = new Random(20260420);

			// Place scrambled multi-stack + non-stackable + 2x2 items at high slots first so first sort definitely mutates layout
			Item iFoodA1 = new Item(); iFoodA1.CopyFrom(stackFoodA); iFoodA1.Ammt = 20;
			Item iFoodA2 = new Item(); iFoodA2.CopyFrom(stackFoodA); iFoodA2.Ammt = 35;
			Item iFoodB1 = new Item(); iFoodB1.CopyFrom(stackFoodB); iFoodB1.Ammt = 12;
			Item iFoodB2 = new Item(); iFoodB2.CopyFrom(stackFoodB); iFoodB2.Ammt = 18;
			Item iEq1    = new Item(); iEq1.CopyFrom(eqHead);        iEq1.Ammt = 1; iEq1.Damage = 3;
			Item iEq2    = new Item(); iEq2.CopyFrom(eqBody);        iEq2.Ammt = 1; iEq2.Forge = 2;
			Item iVeh    = new Item(); iVeh.CopyFrom(bigVeh);        iVeh.Ammt = 1;

			Assert(p.Inv.AddItem(iFoodA1, 15, false) > 0, "T223 seed slot 15");
			Assert(p.Inv.AddItem(iFoodA2, 28, false) > 0, "T223 seed slot 28");
			Assert(p.Inv.AddItem(iFoodB1, 18, false) > 0, "T223 seed slot 18");
			Assert(p.Inv.AddItem(iFoodB2, 33, false) > 0, "T223 seed slot 33");
			Assert(p.Inv.AddItem(iEq1, 22, false) > 0,    "T223 seed slot 22");
			Assert(p.Inv.AddItem(iEq2, 24, false) > 0,    "T223 seed slot 24");
			Assert(p.Inv.AddItem(iVeh, 31, false) > 0,    "T223 seed 2x2 at slot 31");
			p.Inv.RebuildOccupancy();
			AssertInventorySlotIntegrity(p, "T223 initial seed");

			int observedSyncSorts = 0;

			for (int round = 1; round <= 6; round++)
			{
				// Perform deterministic AddItem / RemoveItem mutations before each SortAndSync
				if (round > 1)
				{
					for (int op = 0; op < 6; op++)
					{
						if (rng.Next(2) == 0)
						{
							PhxItemInfo info = pool[rng.Next(pool.Length)];
							Item addIt = new Item();
							addIt.CopyFrom(info);
							bool isEquip = (info.ItemType == (byte)eItemType.Head_Item || info.ItemType == (byte)eItemType.Body_Item);
							addIt.Ammt = isEquip ? (byte)1 : (byte)(1 + rng.Next(25));
							// Pick a random high empty slot when possible so sort has real work to do
							byte targetSlot = (byte)(16 + rng.Next(30));
							if (p.Inv[targetSlot].ItemID == 0 && p.Inv[targetSlot].Parent == 0)
							{
								p.Inv.AddItem(addIt, targetSlot, false);
							}
							else
							{
								p.Inv.AddItem(addIt, 0, false);
							}
						}
						else
						{
							List<byte> occupied = new List<byte>();
							for (byte s = 1; s <= 50; s++)
							{
								if (p.Inv[s].ItemID != 0 && p.Inv[s].Ammt > 0) occupied.Add(s);
							}
							if (occupied.Count > 2)
							{
								byte remSlot = occupied[rng.Next(occupied.Count)];
								byte curAmt = p.Inv[remSlot].Ammt;
								byte remAmt = (curAmt > 1) ? (byte)(1 + rng.Next(curAmt)) : (byte)1;
								p.Inv.RemoveItem(remSlot, remAmt, false);
							}
						}
						AssertInventorySlotIntegrity(p, "T223 round " + round + " mut " + op);
					}
				}

				Dictionary<ushort, int> totalsBefore = SnapshotItemTotals(p);
				HashSet<byte> oldPrimarySlots = new HashSet<byte>();
				for (byte s = 1; s <= 50; s++)
				{
					if (p.Inv[s].ItemID != 0) oldPrimarySlots.Add(s);
				}

				DrainOutgoingPackets(p);
				int mergedStacks;
				int totalItems;
				string failReason;
				bool ok = p.Inv.SortAndSync(out mergedStacks, out totalItems, out failReason);
				Assert(ok, "T223 round " + round + " SortAndSync failed: " + failReason);

				// (a) No Ammt==0 && ItemID!=0 and no orphan Parent
				AssertInventorySlotIntegrity(p, "T223 round " + round + " post-sort");

				// (b) Total quantity per ItemID conserved across SortAndSync
				Dictionary<ushort, int> totalsAfter = SnapshotItemTotals(p);
				AssertItemTotalsEqual(totalsBefore, totalsAfter, "T223 round " + round);

				// (c) Packet order: all old primary slot AC 23,9 clears strictly precede AC 23,5
				List<byte[]> pkts = DrainOutgoingPackets(p);
				int lastClearIdx = -1;
				int firstSyncIdx = -1;
				HashSet<byte> clearedSlots = new HashSet<byte>();
				for (int i = 0; i < pkts.Count; i++)
				{
					byte[] b = pkts[i];
					if (b == null || b.Length < 6) continue;
					if (b[4] == 23 && b[5] == 9 && b.Length >= 8)
					{
						clearedSlots.Add(b[6]);
						lastClearIdx = i;
					}
					else if (b[4] == 23 && b[5] == 5 && firstSyncIdx < 0)
					{
						firstSyncIdx = i;
					}
				}
				if (firstSyncIdx >= 0)
				{
					observedSyncSorts++;
					Assert(lastClearIdx >= 0 && firstSyncIdx > lastClearIdx,
						"T223 round " + round + " AC 23,5 (idx=" + firstSyncIdx + ") must follow all AC 23,9 (lastIdx=" + lastClearIdx + ")");
					foreach (byte oldSlot in oldPrimarySlots)
					{
						Assert(clearedSlots.Contains(oldSlot),
							"T223 round " + round + " missing AC 23,9 clear for old slot " + oldSlot);
					}
				}
			}

			Assert(observedSyncSorts >= 1, "T223 expected at least one SortAndSync that emitted AC 23,9 -> AC 23,5");
		}
		finally
		{
			CleanupAll(c.Cdb, cid);
		}
	}

	public static void T224_Invariant_GainExpAndSyncAndSessionCleanup(Phase4Ctx c)
	{
		Console.WriteLine("[T224] Invariant: Player.GainExpAndSync emits AC 8,1 & WorldServer.CleanupPlayerSession clears AC20/32/57/80 state");
		const uint cid = 99224u;
		CleanupAll(c.Cdb, cid);
		Player p = CreateTestPlayer(cid, "T224SyncClean", c.ItemDat);
		try
		{
			// (a) GainExpAndSync(500) must increase TotalExp and emit AC 8,1
			long expBefore = p.TotalExp;
			DrainOutgoingPackets(p);
			p.GainExpAndSync(500L);
			List<byte[]> expPkts = DrainOutgoingPackets(p);
			Assert(p.TotalExp >= expBefore + 500L,
				"T224a GainExpAndSync(500) increased TotalExp (before=" + expBefore + ", after=" + p.TotalExp + ")");
			bool hasAc8_1 = false;
			for (int i = 0; i < expPkts.Count; i++)
			{
				byte[] b = expPkts[i];
				if (b != null && b.Length >= 6 && b[4] == 8 && b[5] == 1)
				{
					hasAc8_1 = true;
					break;
				}
			}
			Assert(hasAc8_1, "T224a GainExpAndSync(500) emitted AC 8,1 packet");

			// (b) Seed session state in AC20, AC32, AC57, AC80 and verify WorldServer.CleanupPlayerSession clears all of them
			IDictionary ac20LastClick     = GetStaticDict(typeof(AC20), "_lastClick");
			IDictionary ac20LastShopKind  = GetStaticDict(typeof(AC20), "_lastShopKind");
			IDictionary ac20LastShopGroup = GetStaticDict(typeof(AC20), "_lastShopGroupId");
			IDictionary ac20LastBuyWin    = GetStaticDict(typeof(AC20), "_lastBuyWindow");
			IDictionary ac20LastSellWin   = GetStaticDict(typeof(AC20), "_lastSellWindow");
			IDictionary ac32LastDialog    = GetStaticDict(typeof(AC32), "_lastDialog");
			IDictionary ac57ActiveMini    = GetStaticDict(typeof(AC57), "_activeMiniGames");
			IDictionary ac80ShopSess      = GetStaticDict(typeof(AC80), "_pointShopSessions");
			IDictionary ac80PendingShop   = GetStaticDict(typeof(AC80), "_pendingPointShopItems");
			IDictionary ac80UpgradeSess   = GetStaticDict(typeof(AC80), "_upgradeSessions");

			ac20LastClick[cid] = 42;
			ac20LastShopKind[cid] = (byte)1;
			ac20LastShopGroup[cid] = (ushort)100;
			ac20LastBuyWin[cid] = DateTime.UtcNow;
			ac20LastSellWin[cid] = DateTime.UtcNow;
			ac32LastDialog[cid] = DateTime.UtcNow;
			ac57ActiveMini[cid] = (byte)1;
			AC80.AddPendingPointShopItem(cid, 34001, 50u, 0);
			ac80ShopSess[cid] = new List<AC80.PointShopItem>();
			Type upgradeType = typeof(AC80).GetNestedType("UpgradeConfirmSession", BindingFlags.NonPublic);
			Assert(upgradeType != null, "T224b AC80.UpgradeConfirmSession nested type found");
			ac80UpgradeSess[cid] = Activator.CreateInstance(upgradeType, true);

			Assert(ac20LastClick.Contains(cid) && ac20LastShopKind.Contains(cid) &&
				ac20LastShopGroup.Contains(cid) && ac20LastBuyWin.Contains(cid) && ac20LastSellWin.Contains(cid),
				"T224b AC20 session dicts populated before cleanup");
			Assert(ac32LastDialog.Contains(cid), "T224b AC32._lastDialog populated before cleanup");
			Assert(ac57ActiveMini.Contains(cid), "T224b AC57._activeMiniGames populated before cleanup");
			Assert(ac80ShopSess.Contains(cid) && ac80PendingShop.Contains(cid) && ac80UpgradeSess.Contains(cid),
				"T224b AC80 session dicts populated before cleanup");

			WorldServer.CleanupPlayerSession(p, false, false);

			Assert(!ac20LastClick.Contains(cid),     "T224b AC20._lastClick cleared");
			Assert(!ac20LastShopKind.Contains(cid),  "T224b AC20._lastShopKind cleared");
			Assert(!ac20LastShopGroup.Contains(cid), "T224b AC20._lastShopGroupId cleared");
			Assert(!ac20LastBuyWin.Contains(cid),    "T224b AC20._lastBuyWindow cleared");
			Assert(!ac20LastSellWin.Contains(cid),   "T224b AC20._lastSellWindow cleared");
			Assert(!ac32LastDialog.Contains(cid),    "T224b AC32._lastDialog cleared");
			Assert(!ac57ActiveMini.Contains(cid),    "T224b AC57._activeMiniGames cleared");
			Assert(!ac80ShopSess.Contains(cid),      "T224b AC80._pointShopSessions cleared");
			Assert(!ac80PendingShop.Contains(cid),   "T224b AC80._pendingPointShopItems cleared");
			Assert(!ac80UpgradeSess.Contains(cid),   "T224b AC80._upgradeSessions cleared");
		}
		finally
		{
			WorldServer.CleanupPlayerSession(p, false, false);
			CleanupAll(c.Cdb, cid);
		}
	}
}
