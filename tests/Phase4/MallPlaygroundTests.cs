using System;
using System.Collections.Generic;
using System.Reflection;
using DataBase;
using DataFiles;
using Game;
using Game.Code;
using Network;
using Server;
using Wonderland_Private_Server.ActionCodes;

// Domain: Mall (AC75) & Playground Mini-Games (AC57 / AC71)
static partial class Phase4Tests
{
	public static void T33_World_MallAndPlayground(Phase4Ctx c)
	{
		Console.WriteLine("[Test 33] Item Mall (AC75) & Playground Mini-Games (AC57 / AC71)");
		Player p1 = c.P1;
		for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();

		UserDataBase udb = new UserDataBase();
		TestEnv.ConfigureDb(udb);
		Type cGlobalType = typeof(AC75).Assembly.GetType("System.cGlobal");
		FieldInfo fiUdb = cGlobalType.GetField("gUserDataBase", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
		object prevUdb = fiUdb.GetValue(null);
		fiUdb.SetValue(null, udb);
		try
		{
			uint testUid = 0u;
			string[] udOut = null;
			bool gotUser = udb.GetUserData("phase4_mall_test", "pw", out testUid, out udOut);
			Assert(gotUser && testUid > 0u, "UserDataBase.GetUserData created/fetched phase4_mall_test uid=" + testUid);
			Assert(udb.UpdateUser(testUid, null, 500), "Set phase4_mall_test IM=500 in DB");
			if (p1.UserAcc == null)
			{
				FieldInfo fiUa = typeof(Player).GetField("m_useracc", BindingFlags.Instance | BindingFlags.NonPublic);
				fiUa.SetValue(p1, new User());
			}
			p1.UserAcc.DataBaseID = testUid;
			p1.UserAcc.UserName = "phase4_mall_test";
			p1.UserAcc.IM = 500;

			// 1. AC75 CatalogPacket wire format: 75, 1, count(2) + N * 10B with non-zero Order
			MethodInfo miCat = typeof(AC75).GetMethod("CatalogPacket", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
			SendPacket catPkt = (SendPacket)miCat.Invoke(null, null);
			byte[] catBuf = catPkt.Buffer;
			Assert(catBuf.Length >= 8 && catBuf[4] == 75 && catBuf[5] == 1, "AC75.CatalogPacket header == 75,1");
			ushort catCount = BitConverter.ToUInt16(catBuf, 6);
			Assert(catCount >= 90 && catCount == AC75.CatalogCount && catBuf.Length == 8 + catCount * 10,
				"AC75.CatalogPacket exact 10B/item stride from mall.csv (count=" + catCount + ", len=" + catBuf.Length + ")");
			for (int idx = 0; idx < catCount; idx++)
			{
				ushort iid = BitConverter.ToUInt16(catBuf, 8 + idx * 10);
				ushort order = BitConverter.ToUInt16(catBuf, 8 + idx * 10 + 8);
				Assert(order > 0, "Catalog item #" + idx + " has non-zero Order=" + order);
				DataFiles.PhxItemInfo info = c.ItemDat.GetItemByID(iid);
				Assert(info != null && info.ItemID == iid, "Catalog item #" + idx + " ItemID=" + iid + " exists in Item.Dat");
			}

			// 2. AC75 Buy 1x pack of 34007 (遊樂代幣, Count=10, Cost=50, Cat=3, Order=339)
			AC75 ac75 = new AC75();
			DrainOutgoingPackets(p1);
			byte[] buyRaw = new byte[15];
			buyRaw[0] = 244; buyRaw[1] = 68; buyRaw[2] = 11; buyRaw[3] = 0;
			buyRaw[4] = 75; buyRaw[5] = 1; buyRaw[6] = 1; // 1 row
			buyRaw[7] = (byte)(34007 & 0xFF); buyRaw[8] = (byte)(34007 >> 8);
			buyRaw[9] = 3; // category
			buyRaw[10] = 1; // qty
			buyRaw[11] = (byte)(339 & 0xFF); buyRaw[12] = (byte)(339 >> 8);
			RecievePacket buyPkt1 = new RecievePacket(buyRaw);
			buyPkt1.Unpack8(); // consume AC byte (75) as dispatcher does
			ac75.ProcessPkt(p1, buyPkt1);
			Assert(p1.UserAcc.IM == 450, "AC75 buy deducted IM from 500 to 450 (got " + p1.UserAcc.IM + ")");
			uint verifyUid = 0u;
			string[] verifyUd = null;
			udb.GetUserData("phase4_mall_test", "pw", out verifyUid, out verifyUd);
			int dbIm = 0;
			if (verifyUd != null && verifyUd.Length > 2) int.TryParse(verifyUd[2], out dbIm);
			Assert(dbIm == 450, "MariaDB users.IM persisted as 450 (got " + dbIm + ")");

			int tokenCount = 0;
			for (byte s = 1; s <= 50; s++)
				if (p1.Inv[s].ItemID == 34007) tokenCount += p1.Inv[s].Ammt;
			Assert(tokenCount == 10, "AC75 granted 10x 遊樂代幣 (34007), got " + tokenCount);

			List<byte[]> buyOut = DrainOutgoingPackets(p1);
			bool sawReceipt = false;
			for (int i = 0; i < buyOut.Count; i++)
			{
				byte[] b = buyOut[i];
				if (b.Length >= 13 && b[4] == 75 && b[5] == 4 && BitConverter.ToUInt16(b, 6) == 34007 && b[12] == 1)
					sawReceipt = true;
			}
			Assert(sawReceipt, "AC75 buy emitted RECV 75,4 receipt with success=1");

			// 3. AC75 insufficient IM rejects without deducting
			p1.UserAcc.IM = 10;
			udb.UpdateUser(testUid, null, 10);
			DrainOutgoingPackets(p1);
			RecievePacket buyPkt2 = new RecievePacket(buyRaw);
			buyPkt2.Unpack8();
			ac75.ProcessPkt(p1, buyPkt2);
			Assert(p1.UserAcc.IM == 10, "AC75 insufficient IM did not deduct (IM=10)");
			List<byte[]> failOut = DrainOutgoingPackets(p1);
			bool sawFailReceipt = false;
			for (int i = 0; i < failOut.Count; i++)
			{
				byte[] b = failOut[i];
				if (b.Length >= 13 && b[4] == 75 && b[5] == 4 && b[12] == 0) sawFailReceipt = true;
			}
			Assert(sawFailReceipt, "AC75 insufficient IM emitted RECV 75,4 with success=0");

			// Restore IM for Playground tests
			p1.UserAcc.IM = 500;
			udb.UpdateUser(testUid, null, 500);

			// 4. Playground Map 11094 click=2 (轉蛋機) -> QuestEventEngine emits AC 57, 1, 6, 10000, 1
			GenericMap gm11094 = new GenericMap(11094);
			p1.CurMap = gm11094;
			EvNpc npc11094_2 = EveEventLoader.GetNpc(11094, 2);
			Assert(npc11094_2 != null, "EveEventLoader.GetNpc(11094, 2) loaded 轉蛋機");
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 11094, 2, npc11094_2), "StartNpcInteraction(11094, 2) succeeded");
			List<byte[]> gachaOpenOut = DrainOutgoingPackets(p1);
			bool saw57_1 = false;
			for (int i = 0; i < gachaOpenOut.Count; i++)
			{
				byte[] b = gachaOpenOut[i];
				if (b.Length >= 10 && b[4] == 57 && b[5] == 1 && b[6] == 6 && BitConverter.ToUInt16(b, 7) == 10000 && b[9] == 1)
					saw57_1 = true;
			}
			Assert(saw57_1, "Map 11094 click=2 emitted S->C AC 57,1,6,10000,1");

			// 5. AC71 Gacha (sub 6, payMode=1 IM -> cost 15) & Slot (sub 8, payMode=2 Token -> cost 1x 34007)
			AC71 ac71 = new AC71();
			RecievePacket gachaPkt = new RecievePacket(new byte[] { 244, 68, 3, 0, 71, 6, 1 });
			gachaPkt.Unpack8();
			ac71.ProcessPkt(p1, gachaPkt);
			Assert(p1.UserAcc.IM == 485, "AC71 Gacha payMode=1 deducted 15 IM (500 -> 485, got " + p1.UserAcc.IM + ")");
			List<byte[]> gachaPlayOut = DrainOutgoingPackets(p1);
			bool saw71_6_1 = false;
			for (int i = 0; i < gachaPlayOut.Count; i++)
			{
				byte[] b = gachaPlayOut[i];
				if (b.Length >= 9 && b[4] == 71 && b[5] == 6 && b[6] == 1 && b[7] >= 1 && b[7] <= 10)
					saw71_6_1 = true;
			}
			Assert(saw71_6_1, "AC71 Gacha emitted S->C 71,6,1,prizeIdx(1..10),0");

			RecievePacket slotPkt = new RecievePacket(new byte[] { 244, 68, 3, 0, 71, 8, 2 });
			slotPkt.Unpack8();
			ac71.ProcessPkt(p1, slotPkt);
			int tokensAfter = 0;
			for (byte s = 1; s <= 50; s++)
				if (p1.Inv[s].ItemID == 34007) tokensAfter += p1.Inv[s].Ammt;
			Assert(tokensAfter == 9, "AC71 Slot payMode=2 deducted 1x 34007 (10 -> 9, got " + tokensAfter + ")");
			List<byte[]> slotPlayOut = DrainOutgoingPackets(p1);
			bool saw71_8_1 = false;
			for (int i = 0; i < slotPlayOut.Count; i++)
			{
				byte[] b = slotPlayOut[i];
				if (b.Length >= 12 && b[4] == 71 && b[5] == 8 && b[6] == 1 && b[7] <= 10)
					saw71_8_1 = true;
			}
			Assert(saw71_8_1, "AC71 Slot emitted S->C 71,8,1,prizeIdx,r1,r2,r3,0");

			// 6. AC57 sub 1,0 and sub 2 (close mini-game) emit 57,2 and 20,8
			AC57 ac57 = new AC57();
			DrainOutgoingPackets(p1);
			RecievePacket closePkt1 = new RecievePacket(new byte[] { 244, 68, 3, 0, 57, 1, 0 });
			closePkt1.Unpack8();
			ac57.ProcessPkt(p1, closePkt1);
			List<byte[]> closeOut1 = DrainOutgoingPackets(p1);
			bool saw57_2_sub1 = false, saw20_8_sub1 = false;
			for (int i = 0; i < closeOut1.Count; i++)
			{
				byte[] b = closeOut1[i];
				if (b.Length >= 6 && b[4] == 57 && b[5] == 2) saw57_2_sub1 = true;
				if (b.Length >= 6 && b[4] == 20 && b[5] == 8) saw20_8_sub1 = true;
			}
			Assert(saw57_2_sub1 && saw20_8_sub1, "AC57 sub 1,0 emitted S->C 57,2 and 20,8");

			RecievePacket closePkt = new RecievePacket(new byte[] { 244, 68, 2, 0, 57, 2 });
			closePkt.Unpack8();
			ac57.ProcessPkt(p1, closePkt);
			List<byte[]> closeOut = DrainOutgoingPackets(p1);
			bool saw57_2 = false, saw20_8 = false;
			for (int i = 0; i < closeOut.Count; i++)
			{
				byte[] b = closeOut[i];
				if (b.Length >= 6 && b[4] == 57 && b[5] == 2) saw57_2 = true;
				if (b.Length >= 6 && b[4] == 20 && b[5] == 8) saw20_8 = true;
			}
			Assert(saw57_2 && saw20_8, "AC57 sub 2 emitted S->C 57,2 and 20,8");
		}
		finally
		{
			fiUdb.SetValue(null, prevUdb);
		}
	}

	public static void T35_World_MallBoxesAndLuckyBags(Phase4Ctx c)
	{
		// 1. Every reward ItemID in MallBoxHelper must exist in Item.Dat
		foreach (ushort rid in MallBoxHelper.GetAllRewardItemIds())
		{
			PhxItemInfo info = c.ItemDat.GetItemByID(rid);
			Assert(info != null && info.ItemID == rid, "Item.Dat has MallBox reward item " + rid);
		}

		Player p1 = c.P1;
		ClearBag(p1);

		// 2. Open 26018 (功夫裝禮盒) via C->S AC 23, 15 -> consumes 26018, grants 21213 (功夫裝)
		p1.Inv.AddItem(26018, 1);
		byte slot26018 = FindSlot(p1, 26018);
		Assert(slot26018 > 0, "26018 added to inventory");
		DrainOutgoingPackets(p1);
		p1.Inv.onItemUsed(slot26018, 0, 1);
		Assert(CountItem(p1, 26018) == 0, "26018 consumed after onItemUsed");
		Assert(CountItem(p1, 21213) == 1, "21213 (功夫裝) granted from 26018");
		List<byte[]> out1 = DrainOutgoingPackets(p1);
		bool saw23_15 = false;
		for (int i = 0; i < out1.Count; i++)
		{
			byte[] b = out1[i];
			if (b.Length >= 6 && b[4] == 23 && b[5] == 15) saw23_15 = true;
		}
		Assert(saw23_15, "AC 23,15 sound ack emitted on box open");

		// 3. Open 35100 (練功組合包) via AC 23, 15 -> grants 34181, 34101, 34193
		p1.Inv.AddItem(35100, 1);
		byte slot35100 = FindSlot(p1, 35100);
		Assert(slot35100 > 0, "35100 added to inventory");
		p1.Inv.onItemUsed(slot35100, 0, 1);
		Assert(CountItem(p1, 35100) == 0, "35100 consumed");
		Assert(CountItem(p1, 34181) >= 1 && CountItem(p1, 34101) >= 1 && CountItem(p1, 34193) >= 1,
			"35100 granted 34181 + 34101 + 34193");

		// 4. Open 34172 (七彩寵物蛋) via C->S AC 23, 75 -> consumes 34172, grants valid pet ticket
		ClearBag(p1);
		p1.Inv.AddItem(34172, 1);
		byte slotEgg = FindSlot(p1, 34172);
		Assert(slotEgg > 0, "34172 added to inventory");
		AC23 ac23 = new AC23();
		RecievePacket pktEgg = new RecievePacket(new byte[] { 244, 68, 4, 0, 23, 75, slotEgg, 0 });
		pktEgg.Unpack8();
		ac23.ProcessPkt(p1, pktEgg);
		Assert(CountItem(p1, 34172) == 0, "34172 consumed via AC 23,75");
		bool gotTicket = false;
		for (byte s = 1; s <= 50; s++)
		{
			ushort iid = p1.Inv[s].ItemID;
			if (iid >= 30193 && iid <= 30296) { gotTicket = true; break; }
		}
		Assert(gotTicket, "34172 granted a valid pet exchange ticket");

		// 5. Open 34015 (琉璃石袋) via AC 23, 75 -> grants one of 33040..33043
		ClearBag(p1);
		p1.Inv.AddItem(34015, 1);
		byte slotPouch = FindSlot(p1, 34015);
		RecievePacket pktPouch = new RecievePacket(new byte[] { 244, 68, 4, 0, 23, 75, slotPouch, 0 });
		pktPouch.Unpack8();
		ac23.ProcessPkt(p1, pktPouch);
		Assert(CountItem(p1, 34015) == 0, "34015 consumed via AC 23,75");
		int stoneTotal = CountItem(p1, 33040) + CountItem(p1, 33041) + CountItem(p1, 33042) + CountItem(p1, 33043);
		Assert(stoneTotal == 1, "34015 granted one 琉璃 (33040..33043)");

		// 6. Verify ALL Mall boxes/bags/packs + 34141 + 4 featured lucky bags + 56479 雪女福袋 open cleanly
		ushort[] allBags = new ushort[]
		{
			26001, 26002, 26008, 26012, 26016, 26017, 26018, 26019,
			35100, 35103, 35105, 35106, 35107, 35108, 35109, 35110,
			34015, 34171, 34172, 34192, 34193, 34199, 34201, 34229, 34248, 34141,
			34297, 34346, 34367, 34296, 56479
		};
		for (int bi = 0; bi < allBags.Length; bi++)
		{
			ushort bagId = allBags[bi];
			ClearBag(p1);
			p1.Inv.AddItem(bagId, 1);
			byte bs = FindSlot(p1, bagId);
			Assert(bs > 0, "Added bag " + bagId);
			if (bagId < 27000 || (bagId >= 35000 && bagId < 40000))
			{
				p1.Inv.onItemUsed(bs, 0, 1);
			}
			else if (bagId == 34297 || bagId == 34346 || bagId == 34367 || bagId == 34296 || bagId == 56479)
			{
				RecievePacket bp = new RecievePacket(new byte[] { 244, 68, 4, 0, 23, 128, bs, 0 });
				bp.Unpack8();
				ac23.ProcessPkt(p1, bp);
			}
			else
			{
				RecievePacket bp = new RecievePacket(new byte[] { 244, 68, 4, 0, 23, 75, bs, 0 });
				bp.Unpack8();
				ac23.ProcessPkt(p1, bp);
			}
			Assert(CountItem(p1, bagId) == 0, "Bag " + bagId + " consumed on open");
			Assert(p1.Inv.unFilledCount < 50, "Bag " + bagId + " granted reward item");
		}

		// 7. Full-bag rejection: 35100 needs 2 extra slots; with only 1 empty slot it must not consume
		ClearBag(p1);
		p1.Inv.AddItem(35100, 1);
		for (int k = 0; k < 48; k++) p1.Inv.AddItem((ushort)(10001 + k), 1);
		Assert(p1.Inv.unFilledCount == 1, "Setup 1 empty slot left, got " + p1.Inv.unFilledCount);
		byte fullPackSlot = FindSlot(p1, 35100);
		p1.Inv.onItemUsed(fullPackSlot, 0, 1);
		Assert(CountItem(p1, 35100) == 1, "35100 not consumed when bag space insufficient");

		// 8. Two-pass stacking sync: 34172 (qty=5) at slot 15 with empty slots 1..14 -> AddItem stacks onto slot 15
		ClearBag(p1);
		InvItem eggStack = new InvItem();
		eggStack.CopyFrom(c.ItemDat.GetItemByID(34172));
		eggStack.Ammt = 5;
		p1.Inv.AddItem(eggStack, 15, false);
		p1.Inv.AddItem(34172, 10);
		Assert(p1.Inv[15].ItemID == 34172 && p1.Inv[15].Ammt == 15 && p1.Inv[1].ItemID == 0,
			"Two-pass AddItem stacked 34172 onto slot 15 (slot15=" + p1.Inv[15].Ammt + ", slot1=" + p1.Inv[1].ItemID + ")");

		// 9. AC 23,75 must NOT fall through to TryUseExchangeTicket on 30203 (水牛兌換卷)
		ClearBag(p1);
		p1.Inv.AddItem(30203, 1);
		RecievePacket pNoFall = new RecievePacket(new byte[] { 244, 68, 4, 0, 23, 75, 1, 0 });
		pNoFall.Unpack8();
		ac23.ProcessPkt(p1, pNoFall);
		Assert(CountItem(p1, 30203) == 1 && !p1.HasPet(17224),
			"AC 23,75 did not redeem 30203 水牛兌換卷");
	}

	public static void T36_World_MallUpgrade(Phase4Ctx c)
	{
		Console.WriteLine("[Test 36] Mall Equipment Upgrade & Forge (AC 75,3 -> 75,6)");
		Player p1 = c.P1;
		ClearBag(p1);

		UserDataBase udb = new UserDataBase();
		TestEnv.ConfigureDb(udb);
		Type cGlobalType = typeof(AC75).Assembly.GetType("System.cGlobal");
		FieldInfo fiUdb = cGlobalType.GetField("gUserDataBase", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
		object prevUdb = fiUdb.GetValue(null);
		fiUdb.SetValue(null, udb);
		try
		{
			uint testUid = 0u;
			string[] udOut = null;
			udb.GetUserData("phase4_mall_test", "pw", out testUid, out udOut);
			udb.UpdateUser(testUid, null, 100);
			if (p1.UserAcc == null)
			{
				FieldInfo fiUa = typeof(Player).GetField("m_useracc", BindingFlags.Instance | BindingFlags.NonPublic);
				fiUa.SetValue(p1, new User());
			}
			p1.UserAcc.DataBaseID = testUid;
			p1.UserAcc.UserName = "phase4_mall_test";
			p1.UserAcc.IM = 100;

			AC75 ac75 = new AC75();

			// 1. Upgrade 21213 (功夫裝) without 30101 -> emits 75,6,5
			p1.Inv.AddItem((ushort)21213, 1);
			byte eqSlot = FindSlot(p1, 21213);
			DrainOutgoingPackets(p1);
			RecievePacket upFailPkt = new RecievePacket(new byte[] { 244, 68, 3, 0, 75, 3, eqSlot });
			upFailPkt.Unpack8();
			ac75.ProcessPkt(p1, upFailPkt);
			List<byte[]> failOut = DrainOutgoingPackets(p1);
			bool saw75_6_5 = false;
			for (int i = 0; i < failOut.Count; i++)
			{
				byte[] b = failOut[i];
				if (b.Length >= 7 && b[4] == 75 && b[5] == 6 && b[6] == 5) saw75_6_5 = true;
			}
			Assert(saw75_6_5 && CountItem(p1, 21213) == 1, "AC 75,3 without 30101 emitted 75,6,5 and kept 21213");

			// 2. Upgrade 21213 with 30101 -> consumes both, grants 21214 (功夫裝+1), emits 75,6,6
			p1.Inv.AddItem((ushort)30101, 1);
			DrainOutgoingPackets(p1);
			RecievePacket upOkPkt = new RecievePacket(new byte[] { 244, 68, 3, 0, 75, 3, eqSlot });
			upOkPkt.Unpack8();
			ac75.ProcessPkt(p1, upOkPkt);
			List<byte[]> okOut = DrainOutgoingPackets(p1);
			bool saw75_6_6 = false;
			for (int i = 0; i < okOut.Count; i++)
			{
				byte[] b = okOut[i];
				if (b.Length >= 7 && b[4] == 75 && b[5] == 6 && b[6] == 6) saw75_6_6 = true;
			}
			Assert(saw75_6_6 && CountItem(p1, 21213) == 0 && CountItem(p1, 30101) == 0 && CountItem(p1, 21214) == 1,
				"AC 75,3 with 30101 upgraded 21213 -> 21214 and emitted 75,6,6");

			// 3. Normal equipment Mall Forge: 22166 (雪白貓耳) deducts 10 IM, Forge=1, emits 75,6,1,slot,1,0
			p1.Inv.AddItem((ushort)22166, 1);
			byte catSlot = FindSlot(p1, 22166);
			DrainOutgoingPackets(p1);
			RecievePacket forgePkt = new RecievePacket(new byte[] { 244, 68, 3, 0, 75, 3, catSlot });
			forgePkt.Unpack8();
			ac75.ProcessPkt(p1, forgePkt);
			List<byte[]> forgeOut = DrainOutgoingPackets(p1);
			bool saw75_6_1 = false;
			for (int i = 0; i < forgeOut.Count; i++)
			{
				byte[] b = forgeOut[i];
				if (b.Length >= 10 && b[4] == 75 && b[5] == 6 && b[6] == 1 && b[7] == catSlot && b[8] == 1)
					saw75_6_1 = true;
			}
			Assert(saw75_6_1 && p1.Inv[catSlot].Forge == 1 && p1.UserAcc.IM == 90,
				"AC 75,3 forged 22166 to Forge=1, IM=90, emitted 75,6,1");

			// 4. Mall Forge past +10: Forge=10 -> Forge=11
			p1.Inv[catSlot].Forge = 10;
			DrainOutgoingPackets(p1);
			RecievePacket forge11 = new RecievePacket(new byte[] { 244, 68, 3, 0, 75, 3, catSlot });
			forge11.Unpack8();
			ac75.ProcessPkt(p1, forge11);
			Assert(p1.Inv[catSlot].Forge == 11 && p1.UserAcc.IM == 80,
				"AC 75,3 forged 22166 past +10 to Forge=11, IM=80");
		}
		finally
		{
			fiUdb.SetValue(null, prevUdb);
		}
	}

	public static void T37_World_ExchangeTickets(Phase4Ctx c)
	{
		Console.WriteLine("[Test 37] Pet & Item Exchange Tickets (AC 23,96)");
		Player p1 = c.P1;
		ClearBag(p1);
		AC23 ac23 = new AC23();

		// 1. Verify all 26 Rainbow Pet Egg tickets resolve ExclusiveNpcID > 0 and PetHelper.CreateByNpcId != null
		ushort[] eggTickets = new ushort[]
		{
			30240, 30241, 30242, 30243, 30193, 30194, 30195, 30196, 30197, 30198,
			30199, 30200, 30201, 30202, 30203, 30204, 30232, 30233, 30234, 30235,
			30236, 30237, 30244, 30238, 30239, 30296
		};
		for (int i = 0; i < eggTickets.Length; i++)
		{
			ItemPriceInfo ti = ItemDatLoader.Get(eggTickets[i]);
			Assert(ti != null && ti.ExclusiveNpcID > 0, "Ticket " + eggTickets[i] + " has ExclusiveNpcID > 0");
			PetData pd = PetHelper.CreateByNpcId(ti.ExclusiveNpcID);
			Assert(pd != null, "PetHelper.CreateByNpcId(" + ti.ExclusiveNpcID + ") succeeded for ticket " + eggTickets[i]);
		}

		// Clear any existing pets on p1
		for (int slotIdx = 1; slotIdx <= 4; slotIdx++)
		{
			PetData existing = p1.GetPet((byte)slotIdx);
			if (existing != null) p1.RemovePetByNpcId(existing.NpcID, false);
		}

		// 2. Use 30198 (獅子兌換卷, ExclusiveNpcID=17219) via C->S AC 23, 96 -> consumes ticket & adds pet 17219
		p1.Inv.AddItem((ushort)30198, 1);
		byte s30198 = FindSlot(p1, 30198);
		Assert(s30198 > 0, "30198 added to bag");
		RecievePacket pLion = new RecievePacket(new byte[] { 244, 68, 3, 0, 23, 96, s30198 });
		pLion.Unpack8();
		ac23.ProcessPkt(p1, pLion);
		Assert(CountItem(p1, 30198) == 0 && p1.HasPet(17219),
			"AC 23,96 consumed 30198 and recruited pet 17219");

		// 3. Duplicate pet protection: second 30198 must NOT be consumed
		p1.Inv.AddItem((ushort)30198, 1);
		byte sDup = FindSlot(p1, 30198);
		RecievePacket pDup = new RecievePacket(new byte[] { 244, 68, 3, 0, 23, 96, sDup });
		pDup.Unpack8();
		ac23.ProcessPkt(p1, pDup);
		Assert(CountItem(p1, 30198) == 1, "Duplicate pet ticket 30198 not consumed");
		ClearBag(p1);

		// 4. Full pet slots protection: fill slots 2..4, then try 30196 (斑馬兌換卷, 17217)
		p1.AddPet(PetHelper.CreateByNpcId(17214), false);
		p1.AddPet(PetHelper.CreateByNpcId(17215), false);
		p1.AddPet(PetHelper.CreateByNpcId(17216), false);
		Assert(p1.FreePetSlots == 0, "All 4 pet slots full");
		p1.Inv.AddItem((ushort)30196, 1);
		byte sZebra = FindSlot(p1, 30196);
		RecievePacket pZebra = new RecievePacket(new byte[] { 244, 68, 3, 0, 23, 96, sZebra });
		pZebra.Unpack8();
		ac23.ProcessPkt(p1, pZebra);
		Assert(CountItem(p1, 30196) == 1 && !p1.HasPet(17217), "Full pet slots rejected 30196 without consuming");

		// 5. Vehicle/Item exchange ticket: 30045 (獨木舟兌換卷) -> consumes 30045 and adds 48003 (獨木舟)
		ClearBag(p1);
		p1.Inv.AddItem((ushort)30045, 1);
		byte sCanoe = FindSlot(p1, 30045);
		RecievePacket pCanoe = new RecievePacket(new byte[] { 244, 68, 3, 0, 23, 96, sCanoe });
		pCanoe.Unpack8();
		ac23.ProcessPkt(p1, pCanoe);
		Assert(CountItem(p1, 30045) == 0 && CountItem(p1, 48003) == 1,
			"AC 23,96 exchanged 30045 -> 48003 (獨木舟)");

		// 6. Verify 雪女兌換卷 (30521, excl=31148) creates 雪女 via PetHelper
		ItemPriceInfo snowInfo = ItemDatLoader.Get(30521);
		Assert(snowInfo != null && snowInfo.ExclusiveNpcID == 31148, "30521 雪女兌換卷 has ExclusiveNpcID=31148");
		PetData snowPet = PetHelper.CreateByNpcId(31148);
		Assert(snowPet != null, "PetHelper.CreateByNpcId(31148) created 雪女");
	}

	public static void T38_World_MallFunctionalItems(Phase4Ctx c)
	{
		Console.WriteLine("[Test 38] Mall Functional Items (AC 23,89 Teleport, EXP, Amity, Repair, Canisters)");
		Player p1 = c.P1;
		ClearBag(p1);
		AC23 ac23 = new AC23();

		// 1. 神行卷軸 (34163) via AC 23, 89, destId, slot, mode (real client wire order: 23,89,13,17,1) -> Damage 0->1
		p1.Inv.AddItem((ushort)34163, 1);
		byte sScroll = FindSlot(p1, 34163);
		RecievePacket tp1 = new RecievePacket(new byte[] { 244, 68, 5, 0, 23, 89, 13, sScroll, 1 });
		tp1.Unpack8();
		ac23.ProcessPkt(p1, tp1);
		Assert(p1.Inv[sScroll].ItemID == 34163 && p1.Inv[sScroll].Damage == 1,
			"AC 23,89 consumed 1 charge of 34163 神行卷軸 (Damage=" + p1.Inv[sScroll].Damage + ")");

		// 2. 竹蜻蜓 (34169) via AC 23, 89, destId, slot, mode (real client wire order: 23,89,2,38,2 -> 加爾喀達 12300) -> consumed
		p1.Inv.AddItem((ushort)34169, 1);
		byte sCop = FindSlot(p1, 34169);
		DrainOutgoingPackets(p1);
		RecievePacket tp2 = new RecievePacket(new byte[] { 244, 68, 5, 0, 23, 89, 2, sCop, 2 });
		tp2.Unpack8();
		ac23.ProcessPkt(p1, tp2);
		Assert(CountItem(p1, 34169) == 0, "AC 23,89 consumed 34169 竹蜻蜓");
		List<byte[]> tp2Out = DrainOutgoingPackets(p1);
		string expectedIndia = System.Text.Encoding.GetEncoding(950).GetString(System.Text.Encoding.GetEncoding(950).GetBytes("加爾喀達"));
		bool sawIndiaNotice = tp2Out.Exists(delegate(byte[] b)
		{
			if (b.Length < 10 || b[4] != 2 || b[5] != 2) return false;
			string msg = System.Text.Encoding.GetEncoding(950).GetString(b, 10, b.Length - 10);
			return msg.IndexOf(expectedIndia, StringComparison.Ordinal) >= 0;
		});
		Assert(sawIndiaNotice, "AC 23,89 destId=2 resolved to 加爾喀達 (12300), not 威靈村 (12050)");

		// 2b. Verify all 40 client destinations @ aLogin.exe 0x8a7c18 are mapped accurately
		FieldInfo fiTowns = typeof(MallBoxHelper).GetField("_teleportTowns", BindingFlags.NonPublic | BindingFlags.Static);
		Assert(fiTowns != null, "Found MallBoxHelper._teleportTowns via reflection");
		System.Collections.IDictionary townsDict = (System.Collections.IDictionary)fiTowns.GetValue(null);
		Assert(townsDict != null && townsDict.Count == 40, "MallBoxHelper._teleportTowns has 40 entries (got " + (townsDict != null ? townsDict.Count : -1) + ")");
		Action<byte, ushort, string> assertTown = delegate(byte id, ushort mapId, string label)
		{
			Assert(townsDict.Contains(id), "Teleport destId=" + id + " exists");
			object entry = townsDict[id];
			ushort actualMap = (ushort)entry.GetType().GetField("MapID").GetValue(entry);
			Assert(actualMap == mapId, "Teleport destId=" + id + " (" + label + ") -> MapID=" + actualMap + " (expected " + mapId + ")");
		};
		assertTown(1, 12100, "中國漁村");
		assertTown(2, 12300, "加爾喀達");
		assertTown(13, 60002, "南島");
		assertTown(14, 60000, "北島");
		assertTown(39, 12110, "長安");
		assertTown(40, 12905, "凝視之森");

		// 3. 2倍經驗聖水 (34146) -> GetActiveExpMultiplier() == 2.0
		p1.Inv.AddItem((ushort)34146, 1);
		byte sPot = FindSlot(p1, 34146);
		p1.Inv.onItemUsed(sPot, 0, 1);
		Assert(CountItem(p1, 34146) == 0 && p1.GetActiveExpMultiplier() == 2.0,
			"34146 activated 2.0x EXP boost");

		// 4. 1%經驗膠囊 (34136) -> TotalExp increases
		long oldExp = p1.TotalExp;
		p1.Inv.AddItem((ushort)34136, 1);
		byte sCap = FindSlot(p1, 34136);
		p1.Inv.onItemUsed(sCap, 0, 1);
		Assert(CountItem(p1, 34136) == 0 && p1.TotalExp > oldExp,
			"34136 granted EXP (" + oldExp + " -> " + p1.TotalExp + ")");

		// 5. 超滿足果凍 (34121) -> active pet Amity increases
		PetData pet = PetHelper.CreateByNpcId(17219);
		p1.AddPet(pet, false);
		p1.SetActivePet(pet.Slot, false);
		pet.Amity = 50;
		p1.Inv.AddItem((ushort)34121, 1);
		byte sJelly = FindSlot(p1, 34121);
		p1.Inv.onItemUsed(sJelly, 0, 1);
		Assert(CountItem(p1, 34121) == 0 && pet.Amity == 70,
			"34121 increased active pet Amity 50 -> " + pet.Amity);

		// 6. 萬用接著劑 (34105) -> repairs equipped Damage=5 -> 0
		p1[1].CopyFrom(c.ItemDat.GetItemByID(22166));
		p1[1].Damage = 5;
		p1.Inv.AddItem((ushort)34105, 1);
		byte sGlue = FindSlot(p1, 34105);
		p1.Inv.onItemUsed(sGlue, 0, 1);
		Assert(CountItem(p1, 34105) == 0 && p1[1].Damage == 0,
			"34105 repaired equipped item Damage 5 -> 0");

		// 7. 高級補血罐 (34337, MaxCharge=20000) -> restores HP to FullHP and deducts actual used charge
		p1.CurHP = 10;
		p1.Inv.AddItem((ushort)34337, 1);
		byte sCan = FindSlot(p1, 34337);
		int usedCan = Math.Min(p1.FullHP - 10, 20000);
		int remCan = 20000 - usedCan;
		p1.Inv.onItemUsed(sCan, 0, 1);
		Assert(((remCan > 0) ? (CountItem(p1, 34337) == 1 && p1.Inv[sCan].Charge == remCan) : (CountItem(p1, 34337) == 0)) && p1.CurHP == 10 + usedCan,
			"34337 restored HP to " + p1.CurHP + " (remCharge=" + p1.Inv[sCan].Charge + ", expected=" + remCan + ")");
	}

	public static void T39_World_ClientStackableSync(Phase4Ctx c)
	{
		Console.WriteLine("[Test 39] Client IsStackable Sync & Slot 50 Exchange/Move");
		Player p1 = c.P1;
		ClearBag(p1);
		for (int slotIdx = 1; slotIdx <= 4; slotIdx++)
		{
			PetData existing = p1.GetPet((byte)slotIdx);
			if (existing != null) p1.RemovePetByNpcId(existing.NpcID, false);
		}

		// 1. Verify non-stackable items matching patched aLogin.exe FUN_007e5758
		ushort[] nonStackable = new ushort[]
		{
			34160, 34163, 34164, 34168, 34180,
			34017, 34022, 34106, 34152, 34155, 39074, 37242
		};
		for (int i = 0; i < nonStackable.Length; i++)
		{
			Item it = new Item(c.ItemDat.GetItemByID(nonStackable[i]));
			Assert(!it.Stackable, "Item " + nonStackable[i] + " must be non-stackable");
		}

		// 2. Verify stackable items (including patched repair tools & HP/SP canisters)
		ushort[] stackable = new ushort[]
		{
			30241, 34172, 34297, 34133,
			34104, 34105, 34335, 34336, 34337, 34338, 34340, 34298, 34299
		};
		for (int i = 0; i < stackable.Length; i++)
		{
			Item it = new Item(c.ItemDat.GetItemByID(stackable[i]));
			Assert(it.Stackable, "Item " + stackable[i] + " must be stackable");
		}

		// 3. Adding two 34337 (高級補血罐) or 34105 (萬用接著劑) stacks into 1 slot; two 34163 occupy 2 slots
		p1.Inv.AddItem((ushort)34337, 1);
		p1.Inv.AddItem((ushort)34337, 1);
		Assert(p1.Inv[1].ItemID == 34337 && p1.Inv[1].Ammt == 2 && p1.Inv[2].ItemID == 0,
			"Two 34337 canisters stack into slot 1 (Ammt=2)");
		p1.Inv.AddItem((ushort)34105, 1);
		p1.Inv.AddItem((ushort)34105, 1);
		Assert(p1.Inv[2].ItemID == 34105 && p1.Inv[2].Ammt == 2 && p1.Inv[3].ItemID == 0,
			"Two 34105 repair glues stack into slot 2 (Ammt=2)");
		p1.Inv.AddItem((ushort)34163, 1);
		p1.Inv.AddItem((ushort)34163, 1);
		Assert(p1.Inv[3].ItemID == 34163 && p1.Inv[4].ItemID == 34163 && p1.Inv[3].Ammt == 1 && p1.Inv[4].Ammt == 1,
			"Two 34163 teleport scrolls occupy 2 separate slots (no stack)");

		// 4. Put 30241 (霧丸兌換卷) in slot 50 -> move 50 -> 40 -> 50 -> use via AC 23, 96
		ClearBag(p1);
		InvItem kirisame = new InvItem();
		kirisame.CopyFrom(c.ItemDat.GetItemByID(30241));
		kirisame.Ammt = 1;
		p1.Inv.AddItem(kirisame, 50, false);
		Assert(p1.Inv[50].ItemID == 30241, "30241 placed in slot 50");

		AC23 ac23 = new AC23();
		RecievePacket mv1 = new RecievePacket(new byte[] { 244, 68, 5, 0, 23, 10, 50, 1, 40 });
		p1.Inv.ProcessSocket(mv1);
		Assert(p1.Inv[50].ItemID == 0 && p1.Inv[40].ItemID == 30241, "Moved 30241 from slot 50 to slot 40");

		RecievePacket mv2 = new RecievePacket(new byte[] { 244, 68, 5, 0, 23, 10, 40, 1, 50 });
		p1.Inv.ProcessSocket(mv2);
		Assert(p1.Inv[40].ItemID == 0 && p1.Inv[50].ItemID == 30241, "Moved 30241 back from slot 40 to slot 50");

		RecievePacket use50 = new RecievePacket(new byte[] { 244, 68, 3, 0, 23, 96, 50 });
		use50.Unpack8();
		ac23.ProcessPkt(p1, use50);
		Assert(p1.Inv[50].ItemID == 0 && p1.HasPet(12141),
			"AC 23,96 on slot 50 consumed 30241 and recruited 霧丸 (12141)");
	}

	public static void T40_World_PetSaddleUnequip(Phase4Ctx c)
	{
		Console.WriteLine("[Test 40] Pet Saddle Unequip (multi-cell Parent slot fallback)");
		Player p1 = c.P1;
		ClearBag(p1);
		for (int slotIdx = 1; slotIdx <= 4; slotIdx++)
		{
			PetData existing = p1.GetPet((byte)slotIdx);
			if (existing != null) p1.RemovePetByNpcId(existing.NpcID, false);
		}

		PetData rhino = PetHelper.CreateByNpcId(17216);
		rhino.EquipIds[5] = 25535; // 猛擊馬鞍 in eqSlot=6
		p1.AddPet(rhino, false);

		// Place 1x2 item (39074) at slot 28 -> slot 33 has ItemID==0 && Parent==28
		InvItem hg = new InvItem();
		hg.CopyFrom(c.ItemDat.GetItemByID(39074));
		hg.Ammt = 1;
		p1.Inv.AddItem(hg, 28, false);
		Assert(p1.Inv[28].ItemID == 39074 && p1.Inv[33].ItemID == 0 && p1.Inv[33].Parent == 28,
			"Slot 33 is occupied as child cell of 1x2 item at slot 28");

		bool ok = AC23.ProcessPetUnequip(p1, rhino.Slot, 6, 33);
		Assert(ok && rhino.EquipIds[5] == 0 && p1.Inv[33].ItemID == 0 && CountItem(p1, 25535) == 1,
			"Unequipped 25535 saddle from rhino into free slot without touching child slot 33");
	}

	public static void T41_World_PotentialPillAndBagFullSafety(Phase4Ctx c)
	{
		Console.WriteLine("[Test 41] Potential Pills (AC 23,126) & Bag-Full AC 23,15 Unlock Safety");
		Player p1 = c.P1;
		ClearBag(p1);
		p1.Potential = 0;
		AC23 ac23 = new AC23();

		// 1. 34269 潛能激發丸 at Potential=0 -> 100% succeeds (Potential=1, all 5 stats +1), emits AC 23,213 and AC 23,15
		ushort baseStr = p1.Str;
		ushort baseCon = p1.Con;
		ushort baseInt = p1.Int;
		ushort baseWis = p1.Wis;
		ushort baseAgi = p1.Agi;
		p1.Inv.AddItem((ushort)34269, 1);
		byte s1 = FindSlot(p1, 34269);
		DrainOutgoingPackets(p1);
		RecievePacket pStim = new RecievePacket(new byte[] { 244, 68, 4, 0, 23, 126, s1, 0 });
		pStim.Unpack8();
		ac23.ProcessPkt(p1, pStim);
		Assert(p1.Potential == 1 &&
			p1.Str == (ushort)(baseStr + 1) && p1.Con == (ushort)(baseCon + 1) &&
			p1.Int == (ushort)(baseInt + 1) && p1.Wis == (ushort)(baseWis + 1) &&
			p1.Agi == (ushort)(baseAgi + 1) && CountItem(p1, 34269) == 0,
			"34269 increased Potential 0 -> 1 and added +1 to all 5 stats");
		List<byte[]> pkts1 = DrainOutgoingPackets(p1);
		bool sawPot213 = false, sawUnlock15 = false;
		for (int i = 0; i < pkts1.Count; i++)
		{
			byte[] d = pkts1[i];
			if (d.Length >= 9 && d[4] == 23 && d[5] == 213 && d[6] == 1 && d[7] == 0 && d[8] == 1) sawPot213 = true;
			if (d.Length >= 6 && d[4] == 23 && d[5] == 15) sawUnlock15 = true;
		}
		Assert(sawPot213 && sawUnlock15, "AC 23,126 emitted AC 23,213 (Potential UI sync) and AC 23,15 unlock");

		// 2. 34350 潛能絕對丸 -> Potential 1 -> 2, all 5 stats +2 total
		p1.Inv.AddItem((ushort)34350, 1);
		byte sAbs = FindSlot(p1, 34350);
		RecievePacket pAbs = new RecievePacket(new byte[] { 244, 68, 4, 0, 23, 126, sAbs, 0 });
		pAbs.Unpack8();
		ac23.ProcessPkt(p1, pAbs);
		Assert(p1.Potential == 2 &&
			p1.Str == (ushort)(baseStr + 2) && p1.Con == (ushort)(baseCon + 2) &&
			p1.Int == (ushort)(baseInt + 2) && p1.Wis == (ushort)(baseWis + 2) &&
			p1.Agi == (ushort)(baseAgi + 2) && CountItem(p1, 34350) == 0,
			"34350 increased Potential 1 -> 2 and added +1 to all 5 stats");

		// 3. 34351 潛能還原丸 -> Potential 2 -> 0, all 5 stats reverted to baseline
		p1.Inv.AddItem((ushort)34351, 1);
		byte sRes = FindSlot(p1, 34351);
		RecievePacket pRes = new RecievePacket(new byte[] { 244, 68, 4, 0, 23, 126, sRes, 0 });
		pRes.Unpack8();
		ac23.ProcessPkt(p1, pRes);
		Assert(p1.Potential == 0 &&
			p1.Str == baseStr && p1.Con == baseCon &&
			p1.Int == baseInt && p1.Wis == baseWis &&
			p1.Agi == baseAgi && CountItem(p1, 34351) == 0,
			"34351 reset Potential 2 -> 0 and reverted all 5 stats");

		// 3b. Pet Potential Pill (target=1) + Pet Stat Allocation via AC08
		for (int slotIdx = 1; slotIdx <= 4; slotIdx++)
		{
			PetData existing = p1.GetPet((byte)slotIdx);
			if (existing != null) p1.RemovePetByNpcId(existing.NpcID, false);
		}
		PetData pet = PetHelper.CreateByNpcId(17216);
		p1.AddPet(pet, false);
		ushort petBaseStr = pet.Str;
		ushort petBaseCon = pet.Con;
		p1.Inv.AddItem((ushort)34269, 1);
		byte sPetPill = FindSlot(p1, 34269);
		DrainOutgoingPackets(p1);
		RecievePacket pPetPill = new RecievePacket(new byte[] { 244, 68, 4, 0, 23, 126, sPetPill, pet.Slot });
		pPetPill.Unpack8();
		ac23.ProcessPkt(p1, pPetPill);
		Assert(pet.Potential == 1 && pet.Str == (ushort)(petBaseStr + 1) && pet.Con == (ushort)(petBaseCon + 1) && CountItem(p1, 34269) == 0,
			"Pet 34269 increased pet Potential 0 -> 1 and added +1 to all 5 pet stats");
		List<byte[]> petPotPkts = DrainOutgoingPackets(p1);
		bool sawPetPot213 = false;
		for (int i = 0; i < petPotPkts.Count; i++)
		{
			byte[] d = petPotPkts[i];
			if (d.Length >= 9 && d[4] == 23 && d[5] == 213 && d[6] == 1 && d[7] == pet.Slot && d[8] == 1) sawPetPot213 = true;
		}
		Assert(sawPetPot213, "Pet AC 23,126 emitted AC 23,213 with pet.Slot and new potential");

		pet.SkillPoints = 1;
		AC08 ac08 = new AC08();
		RecievePacket pAllocPet = new RecievePacket(new byte[] { 244, 68, 10, 0, 8, 1, pet.Slot, 1, 28, 1, 0, 0, 0 });
		pAllocPet.Unpack8();
		ac08.ProcessPkt(p1, pAllocPet);
		Assert(pet.Str == (ushort)(petBaseStr + 2) && pet.SkillPoints == 0,
			"AC 8,1 allocated 1 POINT into pet.Str");

		// 4. 34289 潛能祝福丸 at Potential=0 -> rejected without consuming, still emits AC 23,15
		p1.Inv.AddItem((ushort)34289, 1);
		byte sBless = FindSlot(p1, 34289);
		DrainOutgoingPackets(p1);
		RecievePacket pBless = new RecievePacket(new byte[] { 244, 68, 4, 0, 23, 126, sBless, 0 });
		pBless.Unpack8();
		ac23.ProcessPkt(p1, pBless);
		Assert(CountItem(p1, 34289) == 1 && p1.Potential == 0, "34289 rejected at Potential=0 without consuming");
		List<byte[]> pkts2 = DrainOutgoingPackets(p1);
		bool blessUnlock = false;
		for (int i = 0; i < pkts2.Count; i++)
			if (pkts2[i].Length >= 6 && pkts2[i][4] == 23 && pkts2[i][5] == 15) blessUnlock = true;
		Assert(blessUnlock, "Rejected 34289 still emitted AC 23,15 unlock");

		// 5. Bag full (50/50 non-stackable fillers + 34297x2 in slot 50) -> opening 34297 must reject safely & emit AC 23,15
		ClearBag(p1);
		for (byte slot = 1; slot <= 49; slot++)
		{
			p1.Inv.AddItem((ushort)34163, 1);
		}
		InvItem bag2 = new InvItem();
		bag2.CopyFrom(c.ItemDat.GetItemByID(34297));
		bag2.Ammt = 2;
		p1.Inv.AddItem(bag2, 50, false);
		Assert(p1.Inv.unFilledCount == 0 && p1.Inv[50].Ammt == 2, "Bag is 50/50 full with 34297x2 at slot 50");

		DrainOutgoingPackets(p1);
		RecievePacket pBag = new RecievePacket(new byte[] { 244, 68, 4, 0, 23, 128, 50, 0 });
		pBag.Unpack8();
		ac23.ProcessPkt(p1, pBag);
		Assert(p1.Inv[50].ItemID == 34297 && p1.Inv[50].Ammt == 2, "Full bag did not consume 34297");
		List<byte[]> pkts3 = DrainOutgoingPackets(p1);
		bool bagUnlock = false;
		for (int i = 0; i < pkts3.Count; i++)
			if (pkts3[i].Length >= 6 && pkts3[i][4] == 23 && pkts3[i][5] == 15) bagUnlock = true;
		Assert(bagUnlock, "Full-bag 34297 still emitted AC 23,15 unlock");
	}

	public static void T42_World_PetSaddleRidingBonuses(Phase4Ctx c)
	{
		Console.WriteLine("[Test 42] Pet Saddle Riding Bonuses & Live Equip/Unequip Sync");
		Player p1 = c.P1;
		ClearBag(p1);
		for (int slotIdx = 1; slotIdx <= 4; slotIdx++)
		{
			PetData existing = p1.GetPet((byte)slotIdx);
			if (existing != null) p1.RemovePetByNpcId(existing.NpcID, false);
		}

		PetData rhino = PetHelper.CreateByNpcId(17216);
		rhino.Level = 50;
		rhino.Str = 60;
		rhino.Con = 50;
		rhino.Int = 40;
		rhino.Wis = 30;
		rhino.Agi = 45;
		p1.AddPet(rhino, false);

		int baseAtk = p1.FullAtk;
		int baseMatk = p1.FullMatk;
		int baseSpd = p1.FullSpd;
		int baseHp = p1.FullHP;
		int baseDef = p1.FullDef;
		int baseMdef = p1.FullMdef;

		// 1. 25535 猛擊馬鞍 -> +RawAtk / 3
		p1.Inv.AddItem((ushort)25535, 1);
		Assert(AC23.ProcessPetEquip(p1, rhino.Slot, FindSlot(p1, 25535)), "Equipped 25535");
		Assert(p1.FullAtk == baseAtk, "Unmounted player gets no saddle bonus");
		p1.MountPet(rhino.Slot, true);
		Assert(p1.FullAtk == baseAtk + rhino.RawAtk / 3, "Mounted 25535 adds RawAtk/3 (" + (rhino.RawAtk / 3) + ")");
		p1.DismountPet(true);
		Assert(p1.FullAtk == baseAtk, "Dismounted clears 25535 bonus");

		// 2. Test remaining saddles while mounted, and live unequip sync
		ushort[] saddleIds = new ushort[] { 25208, 25536, 25641, 25539, 25625, 25540 };
		p1.MountPet(rhino.Slot, true);
		for (int i = 0; i < saddleIds.Length; i++)
		{
			ushort sid = saddleIds[i];
			p1.Inv.AddItem(sid, 1);
			byte bs = FindSlot(p1, sid);
			Assert(AC23.ProcessPetEquip(p1, rhino.Slot, bs), "Equipped saddle " + sid + " while mounted");
			if (sid == 25208) Assert(p1.FullSpd == baseSpd + rhino.RawSpd / 3, "25208 敏捷馬鞍 +RawSpd/3");
			if (sid == 25536) Assert(p1.FullMatk == baseMatk + rhino.RawMatk / 3, "25536 睿智馬鞍 +RawMatk/3");
			if (sid == 25641) Assert(p1.FullHP == baseHp + rhino.RawHP / 3, "25641 體力馬鞍 +RawHP/3");
			if (sid == 25539) Assert(p1.FullDef == baseDef + rhino.RawDef / 5, "25539 防禦馬鞍 +RawDef/5");
			if (sid == 25625) Assert(p1.FullMdef == baseMdef + rhino.RawMdef / 5, "25625 魔防馬鞍 +RawMdef/5");
			if (sid == 25540) Assert(p1.FullSpd == Math.Max(1, baseSpd - rhino.RawSpd / 3), "25540 降敏馬鞍 -RawSpd/3");
		}
		Assert(AC23.ProcessPetUnequip(p1, rhino.Slot, 6, 49), "Unequipped saddle while mounted");
		Assert(p1.FullSpd == baseSpd && p1.FullAtk == baseAtk, "Live unequip while mounted cleared saddle bonuses");
		p1.DismountPet(true);
	}

	public static void T43_World_LuckyBagPreviewAndPotentialMall(Phase4Ctx c)
	{
		Console.WriteLine("[Test 43] Lucky Bag Right-Click Preview (AC 91) & Potential Pills in Mall");
		Player p1 = c.P1;

		// 1. Verify Mall catalog has 34269, 34289, 34350, 34351
		string mallText = System.IO.File.ReadAllText(System.IO.Path.Combine(TestEnv.SrvDir, "data\\mall.csv"));
		Assert(mallText.IndexOf("34269,", StringComparison.Ordinal) >= 0 &&
			mallText.IndexOf("34289,", StringComparison.Ordinal) >= 0 &&
			mallText.IndexOf("34350,", StringComparison.Ordinal) >= 0 &&
			mallText.IndexOf("34351,", StringComparison.Ordinal) >= 0,
			"mall.csv includes all 4 Potential Pills");

		// 2. Verify MallBoxHelper.GetPreviewRewards(56479 雪女福袋) has 11 items including 30521
		List<KeyValuePair<ushort, byte>> rewards = MallBoxHelper.GetPreviewRewards(56479);
		Assert(rewards.Count == 11, "56479 雪女福袋 has 11 preview rewards");

		// 3. Send C->S AC 91, 1, 56479, 0 -> verify S->C AC 91, 2 payload (len = 4 + 5 + 3*11 = 42)
		DrainOutgoingPackets(p1);
		AC91 ac91 = new AC91();
		RecievePacket req = new RecievePacket(new byte[] { 244, 68, 5, 0, 91, 1, 0x9F, 0xDC, 0 });
		req.Unpack8();
		ac91.ProcessPkt(p1, req);
		List<byte[]> pkts = DrainOutgoingPackets(p1);
		Assert(pkts.Count == 1 && pkts[0].Length == 42 && pkts[0][4] == 91 && pkts[0][5] == 2 && pkts[0][8] == MallBoxHelper.CustomBoxesVersion,
			"AC 91,1 emitted valid AC 91,2 preview packet (len=42)");
		ushort respBagId = (ushort)(pkts[0][6] | (pkts[0][7] << 8));
		Assert(respBagId == 56479, "AC 91,2 response bagItemId == 56479");
	}

	public static void T44_World_PetSlotCompactionOnRemoveAndLoad(Phase4Ctx c)
	{
		Console.WriteLine("[Test 44] Pet Slot Compaction on RemovePet & LoadPets");
		Player p1 = c.P1;
		for (int slotIdx = 1; slotIdx <= 4; slotIdx++)
		{
			PetData existing = p1.GetPet((byte)slotIdx);
			if (existing != null) p1.RemovePetByNpcId(existing.NpcID, false);
		}

		PetData pMonkey = PetHelper.CreateByNpcId(17162);
		PetData pLoka = PetHelper.CreateByNpcId(14162);
		PetData pGryphon = PetHelper.CreateByNpcId(30105);
		PetData pWarhorse = PetHelper.CreateByNpcId(17287);
		p1.AddPet(pMonkey, false);
		p1.AddPet(pLoka, false);
		p1.AddPet(pGryphon, false);
		p1.AddPet(pWarhorse, false);
		p1.SetActivePet(2, false);
		p1.MountPet(4, false);

		// Remove slot 1 -> sparse-slot model: only slot 1 cleared; slots 2..4, active=2, mounted=4 stay in place
		Assert(p1.RemovePet(1, false), "Removed pet in slot 1");
		Assert(p1.GetPet(1) == null, "Slot 1 is now null (no left-compaction)");
		Assert(p1.GetPet(2) == pLoka && pLoka.Slot == 2, "Loka remained in slot 2");
		Assert(p1.GetPet(3) == pGryphon && pGryphon.Slot == 3, "Gryphon remained in slot 3");
		Assert(p1.GetPet(4) == pWarhorse && pWarhorse.Slot == 4, "Warhorse remained in slot 4");
		Assert(p1.ActivePetSlot == 2 && p1.MountedPetSlot == 4,
			"ActivePetSlot remained 2 and MountedPetSlot remained 4");

		// LoadPets with sparse DB slots (2, 3, 4) -> compacted to (1, 2, 3)
		PetData s2 = PetHelper.CreateByNpcId(14162); s2.Slot = 2; s2.IsActive = true;
		PetData s3 = PetHelper.CreateByNpcId(30105); s3.Slot = 3;
		PetData s4 = PetHelper.CreateByNpcId(17287); s4.Slot = 4;
		p1.LoadPets(new PetData[] { s2, s3, s4 });
		Assert(p1.GetPet(1) == s2 && s2.Slot == 1 && p1.ActivePetSlot == 1, "Sparse LoadPets compacted slot 2->1");
		Assert(p1.GetPet(2) == s3 && s3.Slot == 2 && p1.GetPet(3) == s4 && s4.Slot == 3, "Sparse LoadPets compacted slots 3->2, 4->3");
	}

	private static void ClearBag(Player p)
	{
		for (byte s = 1; s <= 50; s++) p.Inv[s].Clear();
	}

	public static void T51_World_TrainingIslandPassSpawnLand(Phase4Ctx c)
	{
		Player p1 = c.P1;
		Console.WriteLine("[Test 51] 練功島招待卷 (34181) spawns on walkable land 13050 (1945, 958), not sea (1000, 1000)");
		Type cgType = typeof(WorldServer).Assembly.GetType("System.cGlobal");
		FieldInfo gWorldF = cgType.GetField("gWorld", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
		object prevWorld = gWorldF.GetValue(null);
		WorldServer ws = (WorldServer)global::System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(WorldServer));
		FieldInfo mlF = typeof(WorldServer).GetField("MapList", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		if (mlF != null) mlF.SetValue(ws, new global::System.Collections.Concurrent.ConcurrentDictionary<ushort, GameMap>());
		gWorldF.SetValue(null, ws);
		try
		{
			GameMap m12000 = ws.GetMap(12000);
			m12000.Warp_In(TeleportType.Login, p1, new Game.Maps.WarpData { DstMap = 12000, DstX_Axis = 1634, DstY_Axis = 1526 }, 0);
			p1.Inv.AddItem(34181, 1);
			byte slot = FindSlot(p1, 34181);
			Assert(slot > 0, "Added 34181 to bag slot " + slot);
			Assert(MallBoxHelper.TryUseFunctionalItem(p1, slot, 0), "TryUseFunctionalItem(34181) succeeded");
			Assert(p1.CurMap != null && p1.CurMap.MapID == 13050 && p1.CurX == 1945 && p1.CurY == 958,
				"34181 warped to 13050 (1945, 958) (got map=" + (p1.CurMap != null ? p1.CurMap.MapID : 0) + " x=" + p1.CurX + " y=" + p1.CurY + ")");
		}
		finally
		{
			gWorldF.SetValue(null, prevWorld);
		}
	}

	private static byte FindSlot(Player p, ushort itemId)
	{
		for (byte s = 1; s <= 50; s++)
			if (p.Inv[s].ItemID == itemId) return s;
		return 0;
	}

	private static int CountItem(Player p, ushort itemId)
	{
		int total = 0;
		for (byte s = 1; s <= 50; s++)
			if (p.Inv[s].ItemID == itemId) total += p.Inv[s].Ammt;
		return total;
	}

	private static byte[] BuildAC75BuyBytes(byte rows, ushort itemId, byte cat, byte qty, ushort order)
	{
		byte[] raw = new byte[7 + rows * 6];
		ushort bodyLen = (ushort)(raw.Length - 4);
		raw[0] = 244;
		raw[1] = 68;
		raw[2] = (byte)(bodyLen & 0xFF);
		raw[3] = (byte)(bodyLen >> 8);
		raw[4] = 75;
		raw[5] = 1;
		raw[6] = rows;
		for (int i = 0; i < rows; i++)
		{
			int off = 7 + i * 6;
			raw[off] = (byte)(itemId & 0xFF);
			raw[off + 1] = (byte)(itemId >> 8);
			raw[off + 2] = cat;
			raw[off + 3] = qty;
			raw[off + 4] = (byte)(order & 0xFF);
			raw[off + 5] = (byte)(order >> 8);
		}
		return raw;
	}

	private static void DispatchRawAC75(AC75 ac75, Player p, byte[] raw)
	{
		RecievePacket rp = new RecievePacket(raw);
		rp.Unpack8();
		ac75.ProcessPkt(p, rp);
	}

	private static void DispatchRawAC71(AC71 ac71, Player p, byte[] raw)
	{
		RecievePacket rp = new RecievePacket(raw);
		rp.Unpack8();
		ac71.ProcessPkt(p, rp);
	}

	private static void DispatchRawAC91(AC91 ac91, Player p, byte[] raw)
	{
		RecievePacket rp = new RecievePacket(raw);
		rp.Unpack8();
		ac91.ProcessPkt(p, rp);
	}

	private static bool HasAC75Receipt(List<byte[]> pkts, byte expectedSuccess)
	{
		if (pkts == null) return false;
		for (int i = 0; i < pkts.Count; i++)
		{
			byte[] b = pkts[i];
			if (b != null && b.Length >= 13 && b[4] == 75 && b[5] == 4 && b[12] == expectedSuccess)
				return true;
		}
		return false;
	}

	private static bool HasAC71Reply(List<byte[]> pkts, byte sub, byte code)
	{
		if (pkts == null) return false;
		for (int i = 0; i < pkts.Count; i++)
		{
			byte[] b = pkts[i];
			if (b != null && b.Length >= 7 && b[4] == 71 && b[5] == sub && b[6] == code)
				return true;
		}
		return false;
	}

	public static void T67_Mall_AC75AndAC71BoundsAndRollbackSafety(Phase4Ctx c)
	{
		Console.WriteLine("[Test 67] Mall (AC75), Playground (AC71) & Lucky Bag Preview (AC91) Bounds, Battle/Trade & Rollback Safety");
		Player p1 = c.P1;
		Player p2 = c.P2;
		uint cid1 = c.Cid1;
		uint cid2 = c.Cid2;
		ClearBag(p1);
		ClearBag(p2);

		UserDataBase udb = new UserDataBase();
		TestEnv.ConfigureDb(udb);
		Type cGlobalType = typeof(AC75).Assembly.GetType("System.cGlobal");
		FieldInfo fiUdb = cGlobalType.GetField("gUserDataBase", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
		object prevUdb = fiUdb.GetValue(null);
		fiUdb.SetValue(null, udb);

		FieldInfo fiUa = typeof(Player).GetField("m_useracc", BindingFlags.Instance | BindingFlags.NonPublic);
		FieldInfo fiInv = typeof(Player).GetField("m_inv", BindingFlags.Instance | BindingFlags.NonPublic);
		object prevUa = fiUa.GetValue(p1);
		byte prevSlot = p1.Slot;

		User testUsr = new User();
		testUsr.DataBaseID = cid1 - 10000u;
		testUsr.UserName = "phase4_t67_mall";
		testUsr.IM = 500;
		fiUa.SetValue(p1, testUsr);
		p1.Slot = 1;
		Assert(p1.CharID == cid1, "67.0 Injected User preserves p1.CharID == cid1 (" + p1.CharID + ")");

		AC75 ac75 = new AC75();
		AC71 ac71 = new AC71();
		AC91 ac91 = new AC91();

		try
		{
			// 67a. AC75 null & truncated packets safety
			ac75.ProcessPkt(null, null);
			ac75.ProcessPkt(p1, null);

			DrainOutgoingPackets(p1);
			DispatchRawAC75(ac75, p1, new byte[] { 244, 68, 1, 0, 75 }); // missing sub
			Assert(p1.UserAcc.IM == 500, "67a AC75 missing sub did not throw or change IM");

			DrainOutgoingPackets(p1);
			DispatchRawAC75(ac75, p1, new byte[] { 244, 68, 2, 0, 75, 1 }); // missing rows
			Assert(HasPacket(DrainOutgoingPackets(p1), 20, 8) && p1.UserAcc.IM == 500,
				"67a AC75 truncated buy (missing rows) unlocked with 20,8 and kept IM=500");

			DrainOutgoingPackets(p1);
			DispatchRawAC75(ac75, p1, new byte[] { 244, 68, 6, 0, 75, 1, 1, 0xD7, 0x84, 3 }); // truncated row (<6B)
			Assert(HasPacket(DrainOutgoingPackets(p1), 20, 8) && p1.UserAcc.IM == 500,
				"67a AC75 truncated buy row (<6B) unlocked with 20,8 and kept IM=500");

			DrainOutgoingPackets(p1);
			DispatchRawAC75(ac75, p1, new byte[] { 244, 68, 3, 0, 75, 1, 0 }); // rows=0
			DispatchRawAC75(ac75, p1, new byte[] { 244, 68, 3, 0, 75, 1, 8 }); // rows=8 (>7)
			Assert(HasPacket(DrainOutgoingPackets(p1), 20, 8) && p1.UserAcc.IM == 500,
				"67a AC75 invalid rows (0 and 8) rejected cleanly");

			// UserAcc == null & Inv == null guards
			byte[] validBuy34007 = BuildAC75BuyBytes(1, 34007, 3, 1, 339);
			fiUa.SetValue(p1, null);
			try
			{
				DrainOutgoingPackets(p1);
				DispatchRawAC75(ac75, p1, validBuy34007);
				Assert(HasPacket(DrainOutgoingPackets(p1), 20, 8) && CountItem(p1, 34007) == 0,
					"67a AC75 buy with UserAcc==null rejected cleanly without adding items");
			}
			finally
			{
				fiUa.SetValue(p1, testUsr);
			}

			if (fiInv != null)
			{
				object savedInv = fiInv.GetValue(p1);
				fiInv.SetValue(p1, null);
				try
				{
					DrainOutgoingPackets(p1);
					DispatchRawAC75(ac75, p1, validBuy34007);
					Assert(HasPacket(DrainOutgoingPackets(p1), 20, 8) && p1.UserAcc.IM == 500,
						"67a AC75 buy with Inv==null rejected cleanly without deducting IM");
				}
				finally
				{
					fiInv.SetValue(p1, savedInv);
				}
			}

			// 67b. AC75 zero quantity, over-limit quantity (>50), overflow & insufficient IM / non-negative IM
			DrainOutgoingPackets(p1);
			DispatchRawAC75(ac75, p1, BuildAC75BuyBytes(1, 34007, 3, 0, 339));
			Assert(HasAC75Receipt(DrainOutgoingPackets(p1), 0) && p1.UserAcc.IM == 500 && CountItem(p1, 34007) == 0,
				"67b AC75 qty=0 rejected with 75,4 success=0 and IM unchanged");

			DrainOutgoingPackets(p1);
			DispatchRawAC75(ac75, p1, BuildAC75BuyBytes(1, 34007, 3, 51, 339));
			Assert(HasAC75Receipt(DrainOutgoingPackets(p1), 0) && p1.UserAcc.IM == 500 && CountItem(p1, 34007) == 0,
				"67b AC75 qty=51 (>50 cap) rejected with 75,4 success=0 and IM unchanged");

			DrainOutgoingPackets(p1);
			DispatchRawAC75(ac75, p1, BuildAC75BuyBytes(1, 34007, 3, 255, 339));
			Assert(HasAC75Receipt(DrainOutgoingPackets(p1), 0) && p1.UserAcc.IM == 500 && CountItem(p1, 34007) == 0,
				"67b AC75 qty=255 rejected with 75,4 success=0 and IM unchanged");

			// Large multi-row total (7 rows x qty 50 x cost 285 = 99,750 IM) computed in long -> rejected on IM=500
			DrainOutgoingPackets(p1);
			DispatchRawAC75(ac75, p1, BuildAC75BuyBytes(7, 35103, 3, 50, 338));
			Assert(HasAC75Receipt(DrainOutgoingPackets(p1), 0) && p1.UserAcc.IM == 500 && CountItem(p1, 35103) == 0,
				"67b AC75 large multi-row total (99,750 IM) rejected without overflow or deduction");

			// Insufficient IM (49 < 50) & IM=0 never becomes negative
			p1.UserAcc.IM = 49;
			DrainOutgoingPackets(p1);
			DispatchRawAC75(ac75, p1, validBuy34007);
			Assert(HasAC75Receipt(DrainOutgoingPackets(p1), 0) && p1.UserAcc.IM == 49 && CountItem(p1, 34007) == 0,
				"67b AC75 insufficient IM (49 < 50) rejected without going negative");

			MethodInfo miDeduct = typeof(AC75).GetMethod("DeductIM", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
			if (miDeduct != null)
			{
				bool negCostOk = (bool)miDeduct.Invoke(null, new object[] { p1, -1 });
				Assert(!negCostOk && p1.UserAcc.IM == 49, "67b AC75.DeductIM rejected negative cost");
			}
			p1.UserAcc.IM = 500;

			// 67c. AC75 In-Battle & In-Trade guards
			List<NpcInfo> mobs67 = new List<NpcInfo>();
			NpcInfo m67 = NpcDatLoader.Get(17003);
			if (m67 == null) { m67 = new NpcInfo { NpcID = 17003, Name = "Slime", Level = 1, HP = 40, SP = 10 }; }
			mobs67.Add(m67);
			Assert(BattleManager.StartWildBattle(p1, mobs67, 140), "67c Started battle for AC75/AC71 in-battle guard");
			try
			{
				Assert(BattleManager.IsInBattle(p1.CharID), "67c BattleManager.IsInBattle(p1.CharID) is true");
				DrainOutgoingPackets(p1);
				DispatchRawAC75(ac75, p1, validBuy34007);
				List<byte[]> batBuyOut = DrainOutgoingPackets(p1);
				Assert(HasAC75Receipt(batBuyOut, 0) && HasPacket(batBuyOut, 20, 8) && p1.UserAcc.IM == 500 && CountItem(p1, 34007) == 0,
					"67c AC75 buy blocked in battle without deducting IM");

				// AC71 blocked in battle (both token and IM) with 71,sub,2 unlock
				p1.Inv.AddItem(AC71.PlaygroundTokenItemId, 3);
				DrainOutgoingPackets(p1);
				DispatchRawAC71(ac71, p1, new byte[] { 244, 68, 3, 0, 71, 6, 2 });
				Assert(HasAC71Reply(DrainOutgoingPackets(p1), 6, 2) && CountItem(p1, 34007) == 3 && p1.UserAcc.IM == 500,
					"67c AC71 gacha (token) blocked in battle with 71,6,2 unlock");

				DrainOutgoingPackets(p1);
				DispatchRawAC71(ac71, p1, new byte[] { 244, 68, 3, 0, 71, 6, 1 });
				Assert(HasAC71Reply(DrainOutgoingPackets(p1), 6, 2) && CountItem(p1, 34007) == 3 && p1.UserAcc.IM == 500,
					"67c AC71 gacha (IM) blocked in battle with 71,6,2 unlock");
			}
			finally
			{
				BattleManager.ForceClear(cid1);
			}

			ClearBag(p1);
			p1.Inv.AddItem(AC71.PlaygroundTokenItemId, 3);
			string tradeMsg;
			Assert(TradeManager.RequestTrade(p1, p2, out tradeMsg) && TradeManager.IsInTrade(p1.CharID),
				"67c Opened trade session for AC75/AC71 in-trade guard");
			try
			{
				DrainOutgoingPackets(p1);
				DispatchRawAC75(ac75, p1, validBuy34007);
				List<byte[]> trdBuyOut = DrainOutgoingPackets(p1);
				Assert(HasAC75Receipt(trdBuyOut, 0) && HasPacket(trdBuyOut, 20, 8) && p1.UserAcc.IM == 500 && CountItem(p1, 34007) == 3,
					"67c AC75 buy blocked in trade without deducting IM");

				DrainOutgoingPackets(p1);
				DispatchRawAC71(ac71, p1, new byte[] { 244, 68, 3, 0, 71, 6, 2 });
				Assert(HasAC71Reply(DrainOutgoingPackets(p1), 6, 2) && CountItem(p1, 34007) == 3 && p1.UserAcc.IM == 500,
					"67c AC71 gacha (token) blocked in trade with 71,6,2 unlock");

				DrainOutgoingPackets(p1);
				DispatchRawAC71(ac71, p1, new byte[] { 244, 68, 3, 0, 71, 6, 1 });
				Assert(HasAC71Reply(DrainOutgoingPackets(p1), 6, 2) && CountItem(p1, 34007) == 3 && p1.UserAcc.IM == 500,
					"67c AC71 gacha (IM) blocked in trade with 71,6,2 unlock");
			}
			finally
			{
				TradeManager.CancelTrade(p1);
				TradeManager.OnPlayerDisconnect(cid1);
				TradeManager.OnPlayerDisconnect(cid2);
			}

			// 67d. AC75 Full Bag (50/50) & Insufficient Partial Space -> MUST NOT deduct IM
			ClearBag(p1);
			for (byte s = 1; s <= 50; s++) p1.Inv.AddItem((ushort)34163, 1);
			Assert(p1.Inv.unFilledCount == 0, "67d Bag filled 50/50 with non-stackable 34163");
			DrainOutgoingPackets(p1);
			DispatchRawAC75(ac75, p1, validBuy34007);
			Assert(HasAC75Receipt(DrainOutgoingPackets(p1), 0) && p1.UserAcc.IM == 500 && CountItem(p1, 34007) == 0,
				"67d AC75 full bag rejected without deducting IM");

			// 1 free slot left, try buying 2x non-stackable 34163 (needs 2 slots) -> rejected cleanly with no partial add
			p1.Inv[50].Clear();
			Assert(p1.Inv.unFilledCount == 1, "67d Bag has exactly 1 free slot");
			DrainOutgoingPackets(p1);
			DispatchRawAC75(ac75, p1, BuildAC75BuyBytes(1, 34163, 3, 2, 308));
			Assert(HasAC75Receipt(DrainOutgoingPackets(p1), 0) && p1.UserAcc.IM == 500 && p1.Inv[50].ItemID == 0,
				"67d AC75 insufficient slots for 2x non-stackable rejected with no IM deduction and no partial item");

			// 67e. AC71 truncated packets, insufficient token 34007, full-bag no-deduct & unlock packets
			ac71.ProcessPkt(null, null);
			ac71.ProcessPkt(p1, null);

			ClearBag(p1);
			DrainOutgoingPackets(p1);
			DispatchRawAC71(ac71, p1, new byte[] { 244, 68, 1, 0, 71 }); // missing sub
			Assert(HasPacket(DrainOutgoingPackets(p1), 20, 8) && p1.UserAcc.IM == 500,
				"67e AC71 missing sub unlocked with 20,8 and kept IM=500");

			DrainOutgoingPackets(p1);
			DispatchRawAC71(ac71, p1, new byte[] { 244, 68, 2, 0, 71, 6 }); // truncated missing payMode
			Assert(HasAC71Reply(DrainOutgoingPackets(p1), 6, 2) && p1.UserAcc.IM == 500,
				"67e AC71 truncated (missing payMode) rejected with 71,6,2 unlock and kept IM=500");

			DrainOutgoingPackets(p1);
			DispatchRawAC71(ac71, p1, new byte[] { 244, 68, 3, 0, 71, 6, 99 }); // invalid payMode
			Assert(HasAC71Reply(DrainOutgoingPackets(p1), 6, 2) && p1.UserAcc.IM == 500,
				"67e AC71 invalid payMode=99 rejected with 71,6,2 unlock");

			DrainOutgoingPackets(p1);
			DispatchRawAC71(ac71, p1, new byte[] { 244, 68, 3, 0, 71, 99, 1 }); // unknown sub
			Assert(HasPacket(DrainOutgoingPackets(p1), 20, 8) && p1.UserAcc.IM == 500,
				"67e AC71 unknown sub=99 unlocked with 20,8");

			// Insufficient token 34007 (0 tokens)
			DrainOutgoingPackets(p1);
			DispatchRawAC71(ac71, p1, new byte[] { 244, 68, 3, 0, 71, 6, 2 });
			Assert(HasAC71Reply(DrainOutgoingPackets(p1), 6, 2) && CountItem(p1, 34007) == 0 && p1.UserAcc.IM == 500,
				"67e AC71 insufficient token 34007 rejected with 71,6,2 unlock");

			// Full bag (49x 34163 + slot 50 has full stack 34007x50) -> none of the 5 machines may deduct 34007 or IM
			ClearBag(p1);
			for (byte s = 1; s <= 49; s++) p1.Inv.AddItem((ushort)34163, 1);
			p1.Inv.AddItem(AC71.PlaygroundTokenItemId, 50);
			Assert(p1.Inv.unFilledCount == 0 && CountItem(p1, 34007) == 50,
				"67e Bag full 50/50 with full stack 50x token 34007 in slot 50");

			byte[] machines = new byte[] { 6, 22, 7, 8, 9 };
			for (int mi = 0; mi < machines.Length; mi++)
			{
				byte msub = machines[mi];
				DrainOutgoingPackets(p1);
				DispatchRawAC71(ac71, p1, new byte[] { 244, 68, 3, 0, 71, msub, 2 });
				Assert(HasAC71Reply(DrainOutgoingPackets(p1), msub, 2) && CountItem(p1, 34007) == 50,
					"67e AC71 sub=" + msub + " full bag did not deduct 34007 and emitted 71," + msub + ",2");
			}

			DrainOutgoingPackets(p1);
			DispatchRawAC71(ac71, p1, new byte[] { 244, 68, 3, 0, 71, 6, 1 });
			Assert(HasAC71Reply(DrainOutgoingPackets(p1), 6, 2) && p1.UserAcc.IM == 500,
				"67e AC71 full bag payMode=1 did not deduct IM and emitted 71,6,2");

			// 67f. AC91 null, truncated & unknown itemId safety
			ac91.ProcessPkt(null, null);
			ac91.ProcessPkt(p1, null);
			Assert(!AC91.SendPreview(null, 56479), "67f AC91.SendPreview(null, 56479) returned false");
			Assert(!AC91.SendPreview(p1, 0), "67f AC91.SendPreview(p1, 0) returned false");
			Assert(!AC91.SendPreview(p1, 65535), "67f AC91.SendPreview(p1, 65535) returned false");
			Assert(!AC91.SendPreview(p1, 34007), "67f AC91.SendPreview(p1, 34007 non-bag) returned false");

			DrainOutgoingPackets(p1);
			DispatchRawAC91(ac91, p1, new byte[] { 244, 68, 1, 0, 91 }); // missing sub
			DispatchRawAC91(ac91, p1, new byte[] { 244, 68, 2, 0, 91, 1 }); // missing bagItemId
			DispatchRawAC91(ac91, p1, new byte[] { 244, 68, 3, 0, 91, 1, 0x9F }); // 1-byte truncated bagItemId
			DispatchRawAC91(ac91, p1, new byte[] { 244, 68, 5, 0, 91, 1, 0, 0, 0 }); // bagItemId=0
			DispatchRawAC91(ac91, p1, new byte[] { 244, 68, 5, 0, 91, 1, 0xFF, 0xFF, 0 }); // unknown bagItemId=65535
			DispatchRawAC91(ac91, p1, new byte[] { 244, 68, 5, 0, 91, 99, 0x9F, 0xDC, 0 }); // unknown sub=99
			Assert(DrainOutgoingPackets(p1).Count == 0, "67f AC91 truncated/unknown/invalid inputs emitted 0 packets and did not throw");
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			TradeManager.OnPlayerDisconnect(cid1);
			TradeManager.OnPlayerDisconnect(cid2);
			fiUa.SetValue(p1, prevUa);
			p1.Slot = prevSlot;
			fiUdb.SetValue(null, prevUdb);
		}
	}

	public static void T73_Mall_BoxHelperBattleTradeAndFullPetSlotSafety(Phase4Ctx c)
	{
		Console.WriteLine("[Test 73] MallBoxHelper Battle/Trade Guards, Full Pet Slot & Bag Safety");
		Player p1 = c.P1;
		Player p2 = c.P2;
		uint cid1 = c.Cid1;
		uint cid2 = c.Cid2;
		ClearBag(p1);
		ClearBag(p2);
		for (int slotIdx = 1; slotIdx <= 4; slotIdx++)
		{
			PetData existing = p1.GetPet((byte)slotIdx);
			if (existing != null) p1.RemovePetByNpcId(existing.NpcID, false);
		}
		p1.Potential = 0;

		try
		{
			// 73a. Null & invalid slot safety
			Assert(!MallBoxHelper.TryOpenBox(null, 1, 0), "73a TryOpenBox(null) returns false");
			Assert(!MallBoxHelper.TryUseExchangeTicket(null, 1, 0), "73a TryUseExchangeTicket(null) returns false");
			Assert(!MallBoxHelper.TryUseTeleportScroll(null, 1, 1), "73a TryUseTeleportScroll(null) returns false");
			Assert(!MallBoxHelper.TryUsePotentialPill(null, 1, 0), "73a TryUsePotentialPill(null) returns false");
			Assert(!MallBoxHelper.TryUseFunctionalItem(null, 1, 0), "73a TryUseFunctionalItem(null) returns false");
			Assert(!MallBoxHelper.TryOpenBox(p1, 0, 0) && !MallBoxHelper.TryOpenBox(p1, 51, 0), "73a TryOpenBox out-of-range slot returns false");
			Assert(!MallBoxHelper.TryUseExchangeTicket(p1, 0, 0) && !MallBoxHelper.TryUseExchangeTicket(p1, 51, 0), "73a TryUseExchangeTicket out-of-range slot returns false");
			Assert(!MallBoxHelper.TryUseTeleportScroll(p1, 0, 1) && !MallBoxHelper.TryUseTeleportScroll(p1, 51, 1), "73a TryUseTeleportScroll out-of-range slot returns false");
			Assert(!MallBoxHelper.TryUsePotentialPill(p1, 0, 0) && !MallBoxHelper.TryUsePotentialPill(p1, 51, 0), "73a TryUsePotentialPill out-of-range slot returns false");

			// Seed test items in p1 inventory
			p1.Inv.AddItem((ushort)26018, 1); // 功夫裝禮盒 (fixed box)
			p1.Inv.AddItem((ushort)34297, 1); // 幽冥戰馬福袋 (random bag)
			p1.Inv.AddItem((ushort)30198, 1); // 獅子兌換卷 (pet ticket, excl=17219)
			p1.Inv.AddItem((ushort)34163, 1); // 神行卷軸
			p1.Inv.AddItem((ushort)34169, 1); // 竹蜻蜓
			p1.Inv.AddItem((ushort)34269, 1); // 潛能激發丸
			p1.Inv.AddItem((ushort)34181, 1); // 練功島招待卷

			byte sBox = FindSlot(p1, 26018);
			byte sBag = FindSlot(p1, 34297);
			byte sTicket = FindSlot(p1, 30198);
			byte sScroll = FindSlot(p1, 34163);
			byte sCop = FindSlot(p1, 34169);
			byte sPill = FindSlot(p1, 34269);
			byte sPass = FindSlot(p1, 34181);

			ushort baseStr = p1.Str;
			ushort baseCon = p1.Con;
			ushort baseInt = p1.Int;
			ushort baseWis = p1.Wis;
			ushort baseAgi = p1.Agi;

			// 73b. Battle state blocks TryOpenBox, TryUseExchangeTicket, TryUseTeleportScroll, TryUsePotentialPill, TryUseFunctionalItem
			List<NpcInfo> mobs73 = new List<NpcInfo>();
			NpcInfo m73 = NpcDatLoader.Get(17003);
			if (m73 == null) { m73 = new NpcInfo { NpcID = 17003, Name = "Slime", Level = 1, HP = 40, SP = 10 }; }
			mobs73.Add(m73);
			Assert(BattleManager.StartWildBattle(p1, mobs73, 140), "73b Started battle for MallBoxHelper in-battle guard");
			try
			{
				Assert(BattleManager.IsInBattle(p1.CharID), "73b BattleManager.IsInBattle(p1.CharID) is true");

				DrainOutgoingPackets(p1);
				Assert(MallBoxHelper.TryOpenBox(p1, sBox, 0, false), "73b TryOpenBox(26018) handled in battle");
				Assert(CountItem(p1, 26018) == 1 && CountItem(p1, 21213) == 0 && HasPacket(DrainOutgoingPackets(p1), 23, 15),
					"73b Battle blocked fixed box 26018 without consuming and emitted AC 23,15");

				DrainOutgoingPackets(p1);
				Assert(MallBoxHelper.TryOpenBox(p1, sBag, 0, false), "73b TryOpenBox(34297) handled in battle");
				Assert(CountItem(p1, 34297) == 1 && HasPacket(DrainOutgoingPackets(p1), 23, 15),
					"73b Battle blocked lucky bag 34297 without consuming and emitted AC 23,15");

				DrainOutgoingPackets(p1);
				Assert(MallBoxHelper.TryUseExchangeTicket(p1, sTicket, 0), "73b TryUseExchangeTicket(30198) handled in battle");
				Assert(CountItem(p1, 30198) == 1 && !p1.HasPet(17219) && HasPacket(DrainOutgoingPackets(p1), 23, 15),
					"73b Battle blocked pet ticket 30198 without consuming and emitted AC 23,15");

				DrainOutgoingPackets(p1);
				Assert(MallBoxHelper.TryUseTeleportScroll(p1, sScroll, 1), "73b TryUseTeleportScroll(34163) handled in battle");
				Assert(p1.Inv[sScroll].ItemID == 34163 && p1.Inv[sScroll].Damage == 0 && HasPacket(DrainOutgoingPackets(p1), 23, 15),
					"73b Battle blocked 34163 without consuming charge and emitted AC 23,15");

				DrainOutgoingPackets(p1);
				Assert(MallBoxHelper.TryUseTeleportScroll(p1, sCop, 2), "73b TryUseTeleportScroll(34169) handled in battle");
				Assert(CountItem(p1, 34169) == 1 && HasPacket(DrainOutgoingPackets(p1), 23, 15),
					"73b Battle blocked 34169 without consuming and emitted AC 23,15");

				DrainOutgoingPackets(p1);
				Assert(MallBoxHelper.TryUsePotentialPill(p1, sPill, 0), "73b TryUsePotentialPill(34269) handled in battle");
				Assert(CountItem(p1, 34269) == 1 && p1.Potential == 0 &&
					p1.Str == baseStr && p1.Con == baseCon && p1.Int == baseInt && p1.Wis == baseWis && p1.Agi == baseAgi &&
					HasPacket(DrainOutgoingPackets(p1), 23, 15),
					"73b Battle blocked potential pill 34269 without consuming or mutating stats and emitted AC 23,15");

				DrainOutgoingPackets(p1);
				Assert(MallBoxHelper.TryUseFunctionalItem(p1, sPass, 0), "73b TryUseFunctionalItem(34181) handled in battle");
				Assert(CountItem(p1, 34181) == 1 && HasPacket(DrainOutgoingPackets(p1), 23, 15),
					"73b Battle blocked 34181 without consuming and emitted AC 23,15");
			}
			finally
			{
				BattleManager.ForceClear(cid1);
			}

			// 73c. Trade state blocks TryOpenBox, TryUseExchangeTicket, TryUseTeleportScroll, TryUsePotentialPill, TryUseFunctionalItem
			string tradeMsg;
			Assert(TradeManager.RequestTrade(p1, p2, out tradeMsg) && TradeManager.IsInTrade(p1.CharID),
				"73c Opened trade session for MallBoxHelper in-trade guard");
			try
			{
				DrainOutgoingPackets(p1);
				Assert(MallBoxHelper.TryOpenBox(p1, sBox, 0, false), "73c TryOpenBox(26018) handled in trade");
				Assert(CountItem(p1, 26018) == 1 && CountItem(p1, 21213) == 0 && HasPacket(DrainOutgoingPackets(p1), 23, 15),
					"73c Trade blocked fixed box 26018 without consuming and emitted AC 23,15");

				DrainOutgoingPackets(p1);
				Assert(MallBoxHelper.TryUseExchangeTicket(p1, sTicket, 0), "73c TryUseExchangeTicket(30198) handled in trade");
				Assert(CountItem(p1, 30198) == 1 && !p1.HasPet(17219) && HasPacket(DrainOutgoingPackets(p1), 23, 15),
					"73c Trade blocked pet ticket 30198 without consuming and emitted AC 23,15");

				DrainOutgoingPackets(p1);
				Assert(MallBoxHelper.TryUseTeleportScroll(p1, sScroll, 1), "73c TryUseTeleportScroll(34163) handled in trade");
				Assert(p1.Inv[sScroll].ItemID == 34163 && p1.Inv[sScroll].Damage == 0 && HasPacket(DrainOutgoingPackets(p1), 23, 15),
					"73c Trade blocked 34163 without consuming charge and emitted AC 23,15");

				DrainOutgoingPackets(p1);
				Assert(MallBoxHelper.TryUsePotentialPill(p1, sPill, 0), "73c TryUsePotentialPill(34269) handled in trade");
				Assert(CountItem(p1, 34269) == 1 && p1.Potential == 0 && HasPacket(DrainOutgoingPackets(p1), 23, 15),
					"73c Trade blocked potential pill 34269 without consuming and emitted AC 23,15");

				DrainOutgoingPackets(p1);
				Assert(MallBoxHelper.TryUseFunctionalItem(p1, sPass, 0), "73c TryUseFunctionalItem(34181) handled in trade");
				Assert(CountItem(p1, 34181) == 1 && HasPacket(DrainOutgoingPackets(p1), 23, 15),
					"73c Trade blocked 34181 without consuming and emitted AC 23,15");
			}
			finally
			{
				TradeManager.CancelTrade(p1);
				TradeManager.OnPlayerDisconnect(cid1);
				TradeManager.OnPlayerDisconnect(cid2);
			}

			// 73d. Full 4 pet slots (PetCount >= 4) blocks pet exchange ticket without consuming & emits AC 23,15
			p1.AddPet(PetHelper.CreateByNpcId(17214), false);
			p1.AddPet(PetHelper.CreateByNpcId(17215), false);
			p1.AddPet(PetHelper.CreateByNpcId(17216), false);
			p1.AddPet(PetHelper.CreateByNpcId(17219), false);
			Assert(p1.PetCount == 4 && p1.FreePetSlots == 0, "73d Filled all 4 pet slots");
			p1.Inv.AddItem((ushort)30196, 1); // 斑馬兌換卷 (excl=17217)
			byte sZebra = FindSlot(p1, 30196);
			DrainOutgoingPackets(p1);
			Assert(MallBoxHelper.TryUseExchangeTicket(p1, sZebra, 0), "73d TryUseExchangeTicket(30196) handled when pet slots full");
			Assert(CountItem(p1, 30196) == 1 && !p1.HasPet(17217) && p1.PetCount == 4 && HasPacket(DrainOutgoingPackets(p1), 23, 15),
				"73d Full 4 pet slots rejected 30196 without consuming and emitted AC 23,15");

			// 73e. Compatibility with T41 (Potential Pill normal flow after battle/trade) & T43 (GetPreviewRewards)
			DrainOutgoingPackets(p1);
			Assert(MallBoxHelper.TryUsePotentialPill(p1, sPill, 0), "73e TryUsePotentialPill(34269) succeeded outside battle/trade");
			Assert(CountItem(p1, 34269) == 0 && p1.Potential == 1 &&
				p1.Str == (ushort)(baseStr + 1) && p1.Con == (ushort)(baseCon + 1) &&
				p1.Int == (ushort)(baseInt + 1) && p1.Wis == (ushort)(baseWis + 1) &&
				p1.Agi == (ushort)(baseAgi + 1),
				"73e T41 compat: 34269 incremented Potential 0->1 and all 5 stats +1");
			List<byte[]> potOut = DrainOutgoingPackets(p1);
			bool saw213 = false;
			for (int i = 0; i < potOut.Count; i++)
			{
				byte[] d = potOut[i];
				if (d != null && d.Length >= 9 && d[4] == 23 && d[5] == 213 && d[6] == 1 && d[7] == 0 && d[8] == 1) saw213 = true;
			}
			Assert(saw213 && HasPacket(potOut, 23, 15), "73e T41 compat: emitted AC 23,213 and AC 23,15");
			Assert(MallBoxHelper.GetPreviewRewards(56479).Count == 11, "73e T43 compat: 56479 preview still returns 11 rewards");

			// 73f. Full-bag multi-reward box safety & invalid teleport destination unlock
			ClearBag(p1);
			for (byte s = 1; s <= 49; s++) p1.Inv.AddItem((ushort)34163, 1);
			p1.Inv.AddItem((ushort)35100, 1); // 3-reward combo pack at slot 50
			Assert(p1.Inv.unFilledCount == 0 && p1.Inv[50].ItemID == 35100, "73f Bag 50/50 full with 35100 in slot 50");
			DrainOutgoingPackets(p1);
			Assert(MallBoxHelper.TryOpenBox(p1, 50, 0, false), "73f TryOpenBox(35100) handled on full bag");
			Assert(p1.Inv[50].ItemID == 35100 && p1.Inv[50].Ammt == 1 && HasPacket(DrainOutgoingPackets(p1), 23, 15),
				"73f Full bag rejected 35100 without consuming and emitted AC 23,15");

			DrainOutgoingPackets(p1);
			Assert(MallBoxHelper.TryUseTeleportScroll(p1, 1, 99), "73f Invalid destId=99 handled");
			Assert(p1.Inv[1].ItemID == 34163 && p1.Inv[1].Damage == 0 && HasPacket(DrainOutgoingPackets(p1), 23, 15),
				"73f Invalid destId=99 did not consume charge and emitted AC 23,15");
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			TradeManager.OnPlayerDisconnect(cid1);
			TradeManager.OnPlayerDisconnect(cid2);
		}
	}

	private static bool HasAC75Balance(List<byte[]> pkts, byte sub, uint expectedIm)
	{
		if (pkts == null) return false;
		for (int i = 0; i < pkts.Count; i++)
		{
			byte[] b = pkts[i];
			if (b != null && b.Length >= 10 && b[4] == 75 && b[5] == sub && BitConverter.ToUInt32(b, 6) == expectedIm)
				return true;
		}
		return false;
	}

	private static bool HasAC23AddItem(List<byte[]> pkts, ushort expectedItemId, byte expectedQty)
	{
		if (pkts == null) return false;
		for (int i = 0; i < pkts.Count; i++)
		{
			byte[] b = pkts[i];
			if (b != null && b.Length >= 9 && b[4] == 23 && b[5] == 6
				&& BitConverter.ToUInt16(b, 6) == expectedItemId && b[8] == expectedQty)
				return true;
		}
		return false;
	}

	private static bool HasAC23Remove(List<byte[]> pkts, byte expectedQty)
	{
		if (pkts == null) return false;
		for (int i = 0; i < pkts.Count; i++)
		{
			byte[] b = pkts[i];
			if (b != null && b.Length >= 8 && b[4] == 23 && b[5] == 9 && b[7] == expectedQty)
				return true;
		}
		return false;
	}

	public static void T88_Mall_PlaygroundItemDisplayAndAllMachines(Phase4Ctx c)
	{
		Console.WriteLine("[Test 88] Playground AC71 All Machines: Item.dat Pools, Display/Bag Consistency, IM/Token Sync & Guards");
		Player p1 = c.P1;
		Player p2 = c.P2;
		uint cid1 = c.Cid1;
		uint cid2 = c.Cid2;
		ClearBag(p1);
		ClearBag(p2);

		// 88a. Verify ALL configured prize IDs exist in Item.dat & ItemDatLoader, and invalid IDs fall back safely
		ushort[] allPrizes = AC71.GetAllConfiguredPrizeItemIds();
		Assert(allPrizes != null && allPrizes.Length >= 40, "88a GetAllConfiguredPrizeItemIds returned " + (allPrizes != null ? allPrizes.Length : 0) + " items");
		for (int i = 0; i < allPrizes.Length; i++)
		{
			ushort pid = allPrizes[i];
			PhxItemInfo phx = c.ItemDat.GetItemByID(pid);
			Assert(phx != null && phx.ItemID == pid, "88a Item.dat contains playground prize ItemID=" + pid);
			ItemPriceInfo datInfo = ItemDatLoader.Get(pid);
			Assert(datInfo != null && datInfo.ItemID == pid, "88a ItemDatLoader.Get(" + pid + ") resolved");
			Assert(AC71.IsValidDatItem(pid), "88a AC71.IsValidDatItem(" + pid + ") == true");
		}
		Assert(AC71.Gacha1Prizes.Length == 11 && AC71.Gacha1Prizes[0] == 0 && AC71.Gacha1Prizes[1] == 32162 && AC71.Gacha1Prizes[10] == 22166,
			"88a Gacha1Prizes matches aLogin.exe 0x8a0c54");
		Assert(AC71.Gacha2Prizes.Length == 11 && AC71.Gacha2Prizes[0] == 0 && AC71.Gacha2Prizes[1] == 32162 && AC71.Gacha2Prizes[10] == 22115,
			"88a Gacha2Prizes matches aLogin.exe 0x8a0c80");
		Assert(AC71.Slot1Prizes.Length == 11 && AC71.Slot1Prizes[0] == 30063 && AC71.Slot1Prizes[1] == 61044 && AC71.Slot1Prizes[10] == 61026,
			"88a Slot1Prizes matches aLogin.exe 0x8a0cac");
		Assert(AC71.FlipCardPrizes.Length > 0 && AC71.PokePrizes.Length > 0,
			"88a FlipCardPrizes and PokePrizes populated and validated in GetAllConfiguredPrizeItemIds");
		Assert(!AC71.IsValidDatItem(0) && !AC71.IsValidDatItem(65534), "88a Invalid ItemIDs (0, 65534) rejected by IsValidDatItem");
		Assert(AC71.ResolveSafePrizeItemId(65534) == AC71.FallbackPrizeItemId && AC71.FallbackPrizeItemId == 32162,
			"88a Invalid ItemID falls back to 32162 (披薩)");

		// Slot1 reel -> prizeIdx mapping verification
		for (byte sym = 1; sym <= 8; sym++)
		{
			Assert(AC71.ComputeSlotPrizeIndex(sym, sym, sym) == sym, "88a Slot1 3x sym=" + sym + " -> prizeIdx=" + sym);
		}
		Assert(AC71.ComputeSlotPrizeIndex(1, 8, 8) == 9, "88a Slot1 (1,8,8) -> prizeIdx=9 (紫彩鑽)");
		Assert(AC71.ComputeSlotPrizeIndex(1, 2, 8) == 10, "88a Slot1 (1,2,8) -> prizeIdx=10 (紅彩鑽)");
		Assert(AC71.ComputeSlotPrizeIndex(1, 2, 3) == 0, "88a Slot1 (1,2,3) -> prizeIdx=0 (彩票)");

		UserDataBase udb = new UserDataBase();
		TestEnv.ConfigureDb(udb);
		Type cGlobalType = typeof(AC75).Assembly.GetType("System.cGlobal");
		FieldInfo fiUdb = cGlobalType.GetField("gUserDataBase", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
		object prevUdb = fiUdb.GetValue(null);
		fiUdb.SetValue(null, udb);

		FieldInfo fiUa = typeof(Player).GetField("m_useracc", BindingFlags.Instance | BindingFlags.NonPublic);
		object prevUa = fiUa.GetValue(p1);
		byte prevSlot = p1.Slot;

		User testUsr = new User();
		testUsr.DataBaseID = cid1 - 10000u;
		testUsr.UserName = "phase4_t88_playground";
		testUsr.IM = 500;
		fiUa.SetValue(p1, testUsr);
		p1.Slot = 1;
		Assert(p1.CharID == cid1, "88.0 Injected UserAcc preserves p1.CharID == cid1");

		AC71 ac71 = new AC71();

		try
		{
			// 88b. Gacha1 (sub=6, payMode=1 IM -> -15, 75,3 & 75,9 balance sync, 100% prizeIdx <-> bag match)
			ClearBag(p1);
			DrainOutgoingPackets(p1);
			DispatchRawAC71(ac71, p1, new byte[] { 244, 68, 3, 0, 71, 6, 1 });
			Assert(p1.UserAcc.IM == 485, "88b Gacha1 payMode=1 deducted 15 IM (500 -> 485)");
			List<byte[]> g1Out = DrainOutgoingPackets(p1);
			byte g1Idx = 0;
			bool g1ExtraZero = false;
			for (int i = 0; i < g1Out.Count; i++)
			{
				byte[] b = g1Out[i];
				if (b != null && b.Length == 9 && b[4] == 71 && b[5] == 6 && b[6] == 1)
				{
					g1Idx = b[7];
					g1ExtraZero = (b[8] == 0);
				}
			}
			Assert(g1Idx >= 1 && g1Idx <= 10 && g1ExtraZero, "88b Gacha1 emitted 71,6,1,prizeIdx(1..10),0");
			ushort g1ExpectedItem = AC71.Gacha1Prizes[g1Idx];
			Assert(CountItem(p1, g1ExpectedItem) == 1 && HasAC23AddItem(g1Out, g1ExpectedItem, 1),
				"88b Gacha1 inventory item & AC 23,6 match prizeIdx=" + g1Idx + " (itemId=" + g1ExpectedItem + ")");
			Assert(HasAC75Balance(g1Out, 3, 485u) && HasAC75Balance(g1Out, 9, 485u),
				"88b Gacha1 payMode=1 emitted AC 75,3 and 75,9 with IM=485");

			// 88b2. Gacha2 (sub=22, payMode=2 Token 34007 -> -1, AC 23,9 sync, 100% prizeIdx <-> bag match)
			ClearBag(p1);
			p1.Inv.AddItem(AC71.PlaygroundTokenItemId, 5);
			DrainOutgoingPackets(p1);
			DispatchRawAC71(ac71, p1, new byte[] { 244, 68, 3, 0, 71, 22, 2 });
			Assert(CountItem(p1, AC71.PlaygroundTokenItemId) == 4 && p1.UserAcc.IM == 485,
				"88b2 Gacha2 payMode=2 deducted 1x 34007 (5 -> 4) without touching IM");
			List<byte[]> g2Out = DrainOutgoingPackets(p1);
			byte g2Idx = 0;
			bool g2ExtraZero = false;
			for (int i = 0; i < g2Out.Count; i++)
			{
				byte[] b = g2Out[i];
				if (b != null && b.Length == 9 && b[4] == 71 && b[5] == 22 && b[6] == 1)
				{
					g2Idx = b[7];
					g2ExtraZero = (b[8] == 0);
				}
			}
			Assert(g2Idx >= 1 && g2Idx <= 10 && g2ExtraZero, "88b2 Gacha2 emitted 71,22,1,prizeIdx(1..10),0");
			ushort g2ExpectedItem = AC71.Gacha2Prizes[g2Idx];
			Assert(CountItem(p1, g2ExpectedItem) == 1 && HasAC23AddItem(g2Out, g2ExpectedItem, 1) && HasAC23Remove(g2Out, 1),
				"88b2 Gacha2 inventory item, AC 23,6 & AC 23,9 match prizeIdx=" + g2Idx + " (itemId=" + g2ExpectedItem + ")");

			// 88c. Slot1 (sub=8, payMode=1 IM -> -10, 71,8,1,prizeIdx,r1,r2,r3,0 matches bag & ComputeSlotPrizeIndex)
			ClearBag(p1);
			DrainOutgoingPackets(p1);
			DispatchRawAC71(ac71, p1, new byte[] { 244, 68, 3, 0, 71, 8, 1 });
			Assert(p1.UserAcc.IM == 475, "88c Slot1 payMode=1 deducted 10 IM (485 -> 475)");
			List<byte[]> slotOut = DrainOutgoingPackets(p1);
			bool sawSlot = false;
			byte slotIdx = 255, r1 = 0, r2 = 0, r3 = 0, slotExtra = 255;
			for (int i = 0; i < slotOut.Count; i++)
			{
				byte[] b = slotOut[i];
				if (b != null && b.Length == 12 && b[4] == 71 && b[5] == 8 && b[6] == 1)
				{
					sawSlot = true;
					slotIdx = b[7];
					r1 = b[8];
					r2 = b[9];
					r3 = b[10];
					slotExtra = b[11];
				}
			}
			Assert(sawSlot && slotIdx <= 10 && r1 >= 1 && r1 <= 8 && r2 >= 1 && r2 <= 8 && r3 >= 1 && r3 <= 8 && slotExtra == 0,
				"88c Slot1 emitted valid 71,8,1,prizeIdx,r1,r2,r3,0");
			Assert(slotIdx == AC71.ComputeSlotPrizeIndex(r1, r2, r3), "88c Slot1 prizeIdx matches reel1..3");
			ushort slotExpectedItem = AC71.Slot1Prizes[slotIdx];
			Assert(CountItem(p1, slotExpectedItem) == 1 && HasAC23AddItem(slotOut, slotExpectedItem, 1),
				"88c Slot1 inventory item & AC 23,6 match Slot1Prizes[" + slotIdx + "]=" + slotExpectedItem);
			Assert(HasAC75Balance(slotOut, 3, 475u) && HasAC75Balance(slotOut, 9, 475u),
				"88c Slot1 payMode=1 emitted AC 75,3 and 75,9 with IM=475");

			// 88d. Claw (sub=7) & Boxing (sub=9): 71,7,1 + 71,7,3,itemId(4),qty(1) and 71,9,1 + 71,9,4,itemId(4),qty(1)
			ClearBag(p1);
			DrainOutgoingPackets(p1);
			DispatchRawAC71(ac71, p1, new byte[] { 244, 68, 3, 0, 71, 7, 1 });
			Assert(p1.UserAcc.IM == 465, "88d Claw payMode=1 deducted 10 IM (475 -> 465)");
			List<byte[]> clawOut = DrainOutgoingPackets(p1);
			bool sawClawStart = HasAC71Reply(clawOut, 7, 1);
			uint clawItemId = 0u;
			byte clawQty = 0;
			for (int i = 0; i < clawOut.Count; i++)
			{
				byte[] b = clawOut[i];
				if (b != null && b.Length == 12 && b[4] == 71 && b[5] == 7 && b[6] == 3)
				{
					clawItemId = BitConverter.ToUInt32(b, 7);
					clawQty = b[11];
				}
			}
			Assert(sawClawStart && clawItemId > 0u && clawItemId <= 65535u && clawQty == 1,
				"88d Claw emitted 71,7,1 and 71,7,3,itemId(4),qty(1) (itemId=" + clawItemId + ")");
			Assert(AC71.IsValidDatItem((ushort)clawItemId) && CountItem(p1, (ushort)clawItemId) == 1 && HasAC23AddItem(clawOut, (ushort)clawItemId, 1),
				"88d Claw prize item exists in Item.dat and matches inventory & AC 23,6");
			Assert(HasAC75Balance(clawOut, 3, 465u) && HasAC75Balance(clawOut, 9, 465u),
				"88d Claw payMode=1 emitted AC 75,3 and 75,9 with IM=465");

			ClearBag(p1);
			DrainOutgoingPackets(p1);
			DispatchRawAC71(ac71, p1, new byte[] { 244, 68, 3, 0, 71, 9, 1 });
			Assert(p1.UserAcc.IM == 455, "88d Boxing payMode=1 deducted 10 IM (465 -> 455)");
			List<byte[]> boxOut = DrainOutgoingPackets(p1);
			bool sawBoxStart = HasAC71Reply(boxOut, 9, 1);
			uint boxItemId = 0u;
			byte boxQty = 0;
			for (int i = 0; i < boxOut.Count; i++)
			{
				byte[] b = boxOut[i];
				if (b != null && b.Length == 12 && b[4] == 71 && b[5] == 9 && b[6] == 4)
				{
					boxItemId = BitConverter.ToUInt32(b, 7);
					boxQty = b[11];
				}
			}
			Assert(sawBoxStart && boxItemId > 0u && boxItemId <= 65535u && boxQty == 1,
				"88d Boxing emitted 71,9,1 and 71,9,4,itemId(4),qty(1) (itemId=" + boxItemId + ")");
			Assert(AC71.IsValidDatItem((ushort)boxItemId) && CountItem(p1, (ushort)boxItemId) == 1 && HasAC23AddItem(boxOut, (ushort)boxItemId, 1),
				"88d Boxing prize item exists in Item.dat and matches inventory & AC 23,6");
			Assert(HasAC75Balance(boxOut, 3, 455u) && HasAC75Balance(boxOut, 9, 455u),
				"88d Boxing payMode=1 emitted AC 75,3 and 75,9 with IM=455");

			// 88d2. Boxing payMode=2 Token sync (handles edge case where Boxing rolls 34007 itself)
			ClearBag(p1);
			p1.Inv.AddItem(AC71.PlaygroundTokenItemId, 5);
			DrainOutgoingPackets(p1);
			DispatchRawAC71(ac71, p1, new byte[] { 244, 68, 3, 0, 71, 9, 2 });
			List<byte[]> boxTokOut = DrainOutgoingPackets(p1);
			uint boxTokItem = 0u;
			for (int i = 0; i < boxTokOut.Count; i++)
			{
				byte[] b = boxTokOut[i];
				if (b != null && b.Length == 12 && b[4] == 71 && b[5] == 9 && b[6] == 4)
					boxTokItem = BitConverter.ToUInt32(b, 7);
			}
			int expectedTokensAfterBox = (boxTokItem == AC71.PlaygroundTokenItemId) ? 5 : 4;
			Assert(boxTokItem > 0u && HasAC23Remove(boxTokOut, 1) && CountItem(p1, AC71.PlaygroundTokenItemId) == expectedTokensAfterBox,
				"88d2 Boxing payMode=2 emitted AC 23,9 and updated tokens cleanly (prize=" + boxTokItem + ")");

			// 88e. Remaining jump-table stub machines (sub=10,11,12,14,19,21) -> safe 71,sub,2 unlock without deducting
			//      (sub=16 Flip-Card and sub=20 Poke are now fully implemented and covered in T90)
			//      and client default-ignored slots (sub=13,15,17,18) -> 20,8 unlock without deducting
			byte[] marioSubs = new byte[] { 11, 12, 14 };
			int imBeforeMario = p1.UserAcc.IM;
			for (int i = 0; i < marioSubs.Length; i++)
			{
				byte msub = marioSubs[i];
				ClearBag(p1);
				DrainOutgoingPackets(p1);
				DispatchRawAC71(ac71, p1, new byte[] { 244, 68, 3, 0, 71, msub, 1 });
				List<byte[]> mOut1 = DrainOutgoingPackets(p1);
				Assert(HasAC71Reply(mOut1, msub, 1) && (HasAC71Reply(mOut1, msub, 3) || HasAC71Reply(mOut1, msub, 4)),
					"88e AC71 Mario sub=" + msub + " (with payload) emitted 71," + msub + ",1 + 3|4");

				DrainOutgoingPackets(p1);
				DispatchRawAC71(ac71, p1, new byte[] { 244, 68, 2, 0, 71, msub });
				List<byte[]> mOut2 = DrainOutgoingPackets(p1);
				Assert(HasAC71Reply(mOut2, msub, 1) && (HasAC71Reply(mOut2, msub, 3) || HasAC71Reply(mOut2, msub, 4)),
					"88e AC71 Mario sub=" + msub + " (2-byte packet) emitted 71," + msub + ",1 + 3|4");
			}
			p1.UserAcc.IM = imBeforeMario;
			udb.UpdateUser(p1.UserAcc.DataBaseID, null, imBeforeMario);
			ClearBag(p1);

			byte[] ignoredSubs = new byte[] { 13, 15, 17, 18 };
			for (int i = 0; i < ignoredSubs.Length; i++)
			{
				byte isub = ignoredSubs[i];
				DrainOutgoingPackets(p1);
				DispatchRawAC71(ac71, p1, new byte[] { 244, 68, 3, 0, 71, isub, 1 });
				Assert(HasPacket(DrainOutgoingPackets(p1), 20, 8) && p1.UserAcc.IM == 455,
					"88e AC71 non-AC71/ignored sub=" + isub + " safely unlocked with 20,8 without deducting IM");
			}

			// 88f. RefundPayment (IM & Token), Full-bag IM guard, Battle & Trade guards across all 7 implemented machines
			ClearBag(p1);
			DrainOutgoingPackets(p1);
			AC71.RefundPayment(p1, 1, 15, 0);
			List<byte[]> refundImOut = DrainOutgoingPackets(p1);
			Assert(p1.UserAcc.IM == 470 && HasAC75Balance(refundImOut, 3, 470u) && HasAC75Balance(refundImOut, 9, 470u),
				"88f RefundPayment(IM=15) restored IM 455 -> 470 and synced 75,3 & 75,9");

			DrainOutgoingPackets(p1);
			AC71.RefundPayment(p1, 2, 0, 1);
			List<byte[]> refundTokOut = DrainOutgoingPackets(p1);
			Assert(CountItem(p1, AC71.PlaygroundTokenItemId) == 1 && HasAC23AddItem(refundTokOut, AC71.PlaygroundTokenItemId, 1),
				"88f RefundPayment(Token=1) restored 1x 34007 and emitted AC 23,6");

			// Full bag (50/50 non-stackable 34163) blocks all 7 machines on payMode=1 without deducting IM
			ClearBag(p1);
			for (byte s = 1; s <= 50; s++) p1.Inv.AddItem((ushort)34163, 1);
			Assert(p1.Inv.unFilledCount == 0, "88f Bag 50/50 full");
			byte[] implSubs = new byte[] { 6, 7, 8, 9, 16, 20, 22 };
			for (int i = 0; i < implSubs.Length; i++)
			{
				byte msub = implSubs[i];
				DrainOutgoingPackets(p1);
				DispatchRawAC71(ac71, p1, new byte[] { 244, 68, 3, 0, 71, msub, 1 });
				Assert(HasAC71Reply(DrainOutgoingPackets(p1), msub, 2) && p1.UserAcc.IM == 470,
					"88f Full bag blocked sub=" + msub + " payMode=1 without deducting IM");
			}

			// In-Battle guard across all 5 machines
			ClearBag(p1);
			p1.Inv.AddItem(AC71.PlaygroundTokenItemId, 5);
			List<NpcInfo> mobs88 = new List<NpcInfo>();
			NpcInfo m88 = NpcDatLoader.Get(17003);
			if (m88 == null) { m88 = new NpcInfo { NpcID = 17003, Name = "Slime", Level = 1, HP = 40, SP = 10 }; }
			mobs88.Add(m88);
			Assert(BattleManager.StartWildBattle(p1, mobs88, 140), "88f Started battle for in-battle guard");
			try
			{
				for (int i = 0; i < implSubs.Length; i++)
				{
					byte msub = implSubs[i];
					DrainOutgoingPackets(p1);
					DispatchRawAC71(ac71, p1, new byte[] { 244, 68, 3, 0, 71, msub, 1 });
					Assert(HasAC71Reply(DrainOutgoingPackets(p1), msub, 2) && p1.UserAcc.IM == 470 && CountItem(p1, AC71.PlaygroundTokenItemId) == 5,
						"88f Battle blocked sub=" + msub + " with 71," + msub + ",2");
				}
			}
			finally
			{
				BattleManager.ForceClear(cid1);
			}

			// In-Trade guard across all 5 machines
			string tradeMsg88;
			Assert(TradeManager.RequestTrade(p1, p2, out tradeMsg88) && TradeManager.IsInTrade(p1.CharID),
				"88f Opened trade for in-trade guard");
			try
			{
				for (int i = 0; i < implSubs.Length; i++)
				{
					byte msub = implSubs[i];
					DrainOutgoingPackets(p1);
					DispatchRawAC71(ac71, p1, new byte[] { 244, 68, 3, 0, 71, msub, 2 });
					Assert(HasAC71Reply(DrainOutgoingPackets(p1), msub, 2) && p1.UserAcc.IM == 470 && CountItem(p1, AC71.PlaygroundTokenItemId) == 5,
						"88f Trade blocked sub=" + msub + " with 71," + msub + ",2");
				}
			}
			finally
			{
				TradeManager.CancelTrade(p1);
				TradeManager.OnPlayerDisconnect(cid1);
				TradeManager.OnPlayerDisconnect(cid2);
			}
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			TradeManager.OnPlayerDisconnect(cid1);
			TradeManager.OnPlayerDisconnect(cid2);
			fiUa.SetValue(p1, prevUa);
			p1.Slot = prevSlot;
			fiUdb.SetValue(null, prevUdb);
		}
	}

	private static void DispatchRawAC57(AC57 ac57, Player p, byte[] raw)
	{
		RecievePacket pkt = new RecievePacket(raw);
		if (raw != null && raw.Length > 4) pkt.Unpack8();
		ac57.ProcessPkt(p, pkt);
	}

	public static void T90_Mall_FlipCardAndPokeFullFlow(Phase4Ctx c)
	{
		Console.WriteLine("[Test 90] Playground Flip-Card (Map 11094 click=9 -> 57,1,16 + AC71/16 + AC57/9) & Poke (AC71/20) Full Flow");
		Player p1 = c.P1;
		Player p2 = c.P2;
		uint cid1 = c.Cid1;
		uint cid2 = c.Cid2;
		ClearBag(p1);
		ClearBag(p2);

		UserDataBase udb = new UserDataBase();
		TestEnv.ConfigureDb(udb);
		Type cGlobalType = typeof(AC75).Assembly.GetType("System.cGlobal");
		FieldInfo fiUdb = cGlobalType.GetField("gUserDataBase", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
		object prevUdb = fiUdb.GetValue(null);
		fiUdb.SetValue(null, udb);

		FieldInfo fiUa = typeof(Player).GetField("m_useracc", BindingFlags.Instance | BindingFlags.NonPublic);
		object prevUa = fiUa.GetValue(p1);
		byte prevSlot = p1.Slot;
		IMap prevMap = p1.CurMap;

		User testUsr = new User();
		testUsr.DataBaseID = cid1 - 10000u;
		testUsr.UserName = "phase4_t90_playground";
		testUsr.IM = 500;
		fiUa.SetValue(p1, testUsr);
		p1.Slot = 1;
		Assert(p1.CharID == cid1, "90.0 Injected UserAcc preserves p1.CharID == cid1");

		AC71 ac71 = new AC71();
		AC57 ac57 = new AC57();

		try
		{
			QuestEventEngine.ClearPlayerState(cid1);

			// 90a. Map 11094 click=9 (ev=30) redirects d1=12 -> machineType=16 (Flip-Card) instead of 12 (Slot)
			GenericMap gm11094 = new GenericMap(11094);
			p1.CurMap = gm11094;
			EvNpc npc11094_9 = EveEventLoader.GetNpc(11094, 9);
			Assert(npc11094_9 != null, "90a EveEventLoader.GetNpc(11094, 9) loaded 翻翻樂");
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, 11094, 9, npc11094_9),
				"90a StartNpcInteraction(11094, 9) succeeded");
			List<byte[]> openOut = DrainOutgoingPackets(p1);
			bool saw57_1_16 = false;
			bool saw57_1_12 = false;
			for (int i = 0; i < openOut.Count; i++)
			{
				byte[] b = openOut[i];
				if (b != null && b.Length >= 10 && b[4] == 57 && b[5] == 1)
				{
					if (b[6] == 16) saw57_1_16 = true;
					if (b[6] == 12) saw57_1_12 = true;
				}
			}
			Assert(saw57_1_16 && !saw57_1_12,
				"90a Map 11094 click=9 emitted S->C 57,1,16 (Flip-Card) and NOT 57,1,12 (Slot)");

			// 90b. Flip-Card full 4-flip round (payMode=1 IM -> -10, 57,9,6 -> 4x 57,9,3 + duplicate/OOB guards -> 57,9,4 + 71,16,4)
			ClearBag(p1);
			DrainOutgoingPackets(p1);
			DispatchRawAC71(ac71, p1, new byte[] { 244, 68, 3, 0, 71, 16, 1 });
			Assert(p1.UserAcc.IM == 490, "90b FlipCard payMode=1 deducted 10 IM (500 -> 490, got " + p1.UserAcc.IM + ")");
			List<byte[]> flipStartOut = DrainOutgoingPackets(p1);
			bool saw57_9_6 = false;
			for (int i = 0; i < flipStartOut.Count; i++)
			{
				byte[] b = flipStartOut[i];
				if (b != null && b.Length == 7 && b[4] == 57 && b[5] == 9 && b[6] == 6) saw57_9_6 = true;
			}
			Assert(saw57_9_6, "90b AC 71,16,1 emitted S->C 57,9,6 (board start/reset)");
			Assert(HasAC75Balance(flipStartOut, 3, 490u) && HasAC75Balance(flipStartOut, 9, 490u),
				"90b AC 71,16,1 emitted AC 75,3 and 75,9 balance sync (IM=490)");

			// action=1 while session active safely re-emits 57,9,6
			DrainOutgoingPackets(p1);
			DispatchRawAC57(ac57, p1, new byte[] { 244, 68, 3, 0, 57, 9, 1 });
			List<byte[]> resetActOut = DrainOutgoingPackets(p1);
			Assert(resetActOut.Exists(delegate(byte[] b) { return b != null && b.Length == 7 && b[4] == 57 && b[5] == 9 && b[6] == 6; }),
				"90b AC 57,9,1 with active session emitted S->C 57,9,6");

			// Out-of-bounds cardIdx=0 and cardIdx=9 safely rejected with AC 20,8 unlock (no AC 57,9 flip emitted)
			DrainOutgoingPackets(p1);
			DispatchRawAC57(ac57, p1, new byte[] { 244, 68, 4, 0, 57, 9, 3, 0 });
			DispatchRawAC57(ac57, p1, new byte[] { 244, 68, 4, 0, 57, 9, 3, 9 });
			List<byte[]> oobFlipOut = DrainOutgoingPackets(p1);
			Assert(!oobFlipOut.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 57 && b[5] == 9; })
				&& oobFlipOut.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 20 && b[5] == 8; }),
				"90b OOB cardIdx=0 and cardIdx=9 rejected with AC 20,8 unlock and no flip packet");

			// Flip cards 1, 2, 3, 4 (with duplicate flip on card 1 after flip #1)
			byte[] flippedIcons = new byte[5];
			byte[] revealedBoard = null;
			uint flipPrizeId = 0u;
			byte flipPrizeQty = 0;

			for (byte step = 1; step <= 4; step++)
			{
				DrainOutgoingPackets(p1);
				DispatchRawAC57(ac57, p1, new byte[] { 244, 68, 4, 0, 57, 9, 3, step });
				List<byte[]> stepOut = DrainOutgoingPackets(p1);

				bool sawFlipReply = false;
				for (int i = 0; i < stepOut.Count; i++)
				{
					byte[] b = stepOut[i];
					if (b != null && b.Length == 10 && b[4] == 57 && b[5] == 9 && b[6] == 3)
					{
						Assert(b[7] == step && b[8] >= 1 && b[8] <= 4 && b[9] == step,
							"90b Flip #" + step + " payload valid: idx=" + b[7] + " icon=" + b[8] + " count=" + b[9]);
						flippedIcons[step] = b[8];
						sawFlipReply = true;
					}
					else if (b != null && b.Length == 15 && b[4] == 57 && b[5] == 9 && b[6] == 4)
					{
						revealedBoard = new byte[8];
						Buffer.BlockCopy(b, 7, revealedBoard, 0, 8);
					}
					else if (b != null && b.Length == 12 && b[4] == 71 && b[5] == 16 && b[6] == 4)
					{
						flipPrizeId = BitConverter.ToUInt32(b, 7);
						flipPrizeQty = b[11];
					}
				}
				Assert(sawFlipReply, "90b Flip #" + step + " emitted S->C 57,9,3,cardIdx,iconId,flipCount");

				if (step == 1)
				{
					// Duplicate flip on cardIdx=1 must not flip card and must send AC 20,8 unlock
					DrainOutgoingPackets(p1);
					DispatchRawAC57(ac57, p1, new byte[] { 244, 68, 4, 0, 57, 9, 3, 1 });
					List<byte[]> dupOut = DrainOutgoingPackets(p1);
					bool dupHas57_9 = dupOut.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 57 && b[5] == 9; });
					Assert(!dupHas57_9 && HasAC20Unlock8(dupOut), "90b Duplicate flip on cardIdx=1 safely ignored with AC 20,8 unlock");
				}

				bool expectFinish = (step == 4) || (step == 2 && flippedIcons[1] == flippedIcons[2]);
				if (!expectFinish)
				{
					Assert(revealedBoard == null && flipPrizeId == 0u,
						"90b Flip #" + step + " did not prematurely end round");
				}
				else
				{
					Assert(revealedBoard != null, "90b Flip #" + step + " emitted S->C 57,9,4 full 8-card board");
					int[] iconCounts = new int[5];
					for (int k = 0; k < 8; k++)
					{
						Assert(revealedBoard[k] >= 1 && revealedBoard[k] <= 4,
							"90b Revealed board[" + k + "] in 1..4");
						iconCounts[revealedBoard[k]]++;
					}
					for (int ic = 1; ic <= 4; ic++)
					{
						Assert(iconCounts[ic] == 2, "90b Revealed board has exact pair count=2 for icon " + ic);
					}
					for (int k = 1; k <= step; k++)
					{
						Assert(revealedBoard[k - 1] == flippedIcons[k],
							"90b Revealed board[" + (k - 1) + "] matches flipped icon #" + k);
					}
					Assert(flipPrizeId > 0u && flipPrizeId <= 65535u && flipPrizeQty == 1,
						"90b Flip #" + step + " emitted S->C 71,16,4,itemId(4),qty(1) (itemId=" + flipPrizeId + ")");
					Assert(AC71.IsValidDatItem((ushort)flipPrizeId)
						&& CountItem(p1, (ushort)flipPrizeId) == 1
						&& HasAC23AddItem(stepOut, (ushort)flipPrizeId, 1),
						"90b FlipCard prize exists in Item.dat and matches inventory & AC 23,6");
					break;
				}
			}

			// Session cleared after flip #4 -> subsequent 57,9,3,5 safely emits 20,8
			DrainOutgoingPackets(p1);
			DispatchRawAC57(ac57, p1, new byte[] { 244, 68, 4, 0, 57, 9, 3, 5 });
			Assert(HasPacket(DrainOutgoingPackets(p1), 20, 8),
				"90b Post-round AC 57,9,3 safely emitted 20,8 after session cleanup");

			// 90b2. FlipCard payMode=2 (Token 34007) + AC 57 close clears session
			ClearBag(p1);
			p1.Inv.AddItem(AC71.PlaygroundTokenItemId, 3);
			DrainOutgoingPackets(p1);
			DispatchRawAC71(ac71, p1, new byte[] { 244, 68, 3, 0, 71, 16, 2 });
			List<byte[]> flipTokOut = DrainOutgoingPackets(p1);
			Assert(CountItem(p1, AC71.PlaygroundTokenItemId) == 2 && HasAC23Remove(flipTokOut, 1)
				&& flipTokOut.Exists(delegate(byte[] b) { return b != null && b.Length == 7 && b[4] == 57 && b[5] == 9 && b[6] == 6; }),
				"90b2 FlipCard payMode=2 deducted 1x 34007 and emitted S->C 57,9,6");
			DispatchRawAC57(ac57, p1, new byte[] { 244, 68, 2, 0, 57, 2 });
			DrainOutgoingPackets(p1);
			DispatchRawAC57(ac57, p1, new byte[] { 244, 68, 4, 0, 57, 9, 3, 1 });
			Assert(HasPacket(DrainOutgoingPackets(p1), 20, 8),
				"90b2 AC 57 close cleared active FlipCardSession");

			// 90c. Poke (AC 71, 20): payMode=1 (IM), payMode=2 (Token), full-bag, battle & trade guards
			ClearBag(p1);
			DrainOutgoingPackets(p1);
			DispatchRawAC71(ac71, p1, new byte[] { 244, 68, 3, 0, 71, 20, 1 });
			Assert(p1.UserAcc.IM == 480, "90c Poke payMode=1 deducted 10 IM (490 -> 480, got " + p1.UserAcc.IM + ")");
			List<byte[]> pokeImOut = DrainOutgoingPackets(p1);
			uint pokeImItem = 0u;
			byte pokeImQty = 0;
			for (int i = 0; i < pokeImOut.Count; i++)
			{
				byte[] b = pokeImOut[i];
				if (b != null && b.Length == 12 && b[4] == 71 && b[5] == 20 && b[6] == 3)
				{
					pokeImItem = BitConverter.ToUInt32(b, 7);
					pokeImQty = b[11];
				}
			}
			Assert(pokeImItem > 0u && pokeImItem <= 65535u && pokeImQty == 1,
				"90c Poke payMode=1 emitted S->C 71,20,3,itemId(4),qty(1) (itemId=" + pokeImItem + ")");
			Assert(AC71.IsValidDatItem((ushort)pokeImItem)
				&& CountItem(p1, (ushort)pokeImItem) == 1
				&& HasAC23AddItem(pokeImOut, (ushort)pokeImItem, 1),
				"90c Poke payMode=1 prize exists in Item.dat and matches inventory & AC 23,6");
			Assert(HasAC75Balance(pokeImOut, 3, 480u) && HasAC75Balance(pokeImOut, 9, 480u),
				"90c Poke payMode=1 emitted AC 75,3 and 75,9 balance sync (IM=480)");

			// Poke payMode=2 (Token 34007)
			ClearBag(p1);
			p1.Inv.AddItem(AC71.PlaygroundTokenItemId, 5);
			DrainOutgoingPackets(p1);
			DispatchRawAC71(ac71, p1, new byte[] { 244, 68, 3, 0, 71, 20, 2 });
			List<byte[]> pokeTokOut = DrainOutgoingPackets(p1);
			uint pokeTokItem = 0u;
			byte pokeTokQty = 0;
			for (int i = 0; i < pokeTokOut.Count; i++)
			{
				byte[] b = pokeTokOut[i];
				if (b != null && b.Length == 12 && b[4] == 71 && b[5] == 20 && b[6] == 3)
				{
					pokeTokItem = BitConverter.ToUInt32(b, 7);
					pokeTokQty = b[11];
				}
			}
			int expectedTokensAfterPoke = (pokeTokItem == AC71.PlaygroundTokenItemId) ? 5 : 4;
			Assert(pokeTokItem > 0u && pokeTokItem <= 65535u && pokeTokQty == 1 && p1.UserAcc.IM == 480,
				"90c Poke payMode=2 emitted S->C 71,20,3,itemId(4),qty(1) without touching IM (itemId=" + pokeTokItem + ")");
			Assert(HasAC23Remove(pokeTokOut, 1)
				&& CountItem(p1, AC71.PlaygroundTokenItemId) == expectedTokensAfterPoke
				&& CountItem(p1, (ushort)pokeTokItem) >= 1
				&& HasAC23AddItem(pokeTokOut, (ushort)pokeTokItem, 1),
				"90c Poke payMode=2 deducted 1x 34007 and granted matching prize item");

			// Poke full-bag guard -> 71,20,2 without deducting IM
			ClearBag(p1);
			for (byte s = 1; s <= 50; s++) p1.Inv.AddItem((ushort)34163, 1);
			Assert(p1.Inv.unFilledCount == 0, "90c Bag 50/50 full for Poke guard");
			DrainOutgoingPackets(p1);
			DispatchRawAC71(ac71, p1, new byte[] { 244, 68, 3, 0, 71, 20, 1 });
			List<byte[]> pokeFullOut = DrainOutgoingPackets(p1);
			Assert(HasAC71Reply(pokeFullOut, 20, 2) && HasAC75Balance(pokeFullOut, 3, 480u) && p1.UserAcc.IM == 480,
				"90c Full bag blocked Poke with 71,20,2 + balance sync without deducting IM");

			// Poke in-battle guard -> 71,20,2 without deducting IM
			ClearBag(p1);
			p1.Inv.AddItem(AC71.PlaygroundTokenItemId, 5);
			List<NpcInfo> mobs90 = new List<NpcInfo>();
			NpcInfo m90 = NpcDatLoader.Get(17003);
			if (m90 == null) { m90 = new NpcInfo { NpcID = 17003, Name = "Slime", Level = 1, HP = 40, SP = 10 }; }
			mobs90.Add(m90);
			Assert(BattleManager.StartWildBattle(p1, mobs90, 140), "90c Started battle for Poke in-battle guard");
			try
			{
				DrainOutgoingPackets(p1);
				DispatchRawAC71(ac71, p1, new byte[] { 244, 68, 3, 0, 71, 20, 1 });
				Assert(HasAC71Reply(DrainOutgoingPackets(p1), 20, 2) && p1.UserAcc.IM == 480,
					"90c Battle blocked Poke with 71,20,2 without deducting IM");
			}
			finally
			{
				BattleManager.ForceClear(cid1);
			}

			// Poke in-trade guard -> 71,20,2 without deducting tokens
			p1.CurMap = c.Map;
			p2.CurMap = c.Map;
			string tradeMsg90;
			Assert(TradeManager.RequestTrade(p1, p2, out tradeMsg90) && TradeManager.IsInTrade(p1.CharID),
				"90c Opened trade for Poke in-trade guard");
			try
			{
				DrainOutgoingPackets(p1);
				DispatchRawAC71(ac71, p1, new byte[] { 244, 68, 3, 0, 71, 20, 2 });
				Assert(HasAC71Reply(DrainOutgoingPackets(p1), 20, 2) && CountItem(p1, AC71.PlaygroundTokenItemId) == 5,
					"90c Trade blocked Poke with 71,20,2 without deducting tokens");
			}
			finally
			{
				TradeManager.CancelTrade(p1);
				TradeManager.OnPlayerDisconnect(cid1);
				TradeManager.OnPlayerDisconnect(cid2);
			}
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			TradeManager.OnPlayerDisconnect(cid1);
			TradeManager.OnPlayerDisconnect(cid2);
			QuestEventEngine.ClearPlayerState(cid1);
			p1.CurMap = prevMap;
			fiUa.SetValue(p1, prevUa);
			p1.Slot = prevSlot;
			fiUdb.SetValue(null, prevUdb);
		}
	}
	private static bool HasAC23Unlock15(List<byte[]> pkts)
	{
		if (pkts == null) return false;
		for (int i = 0; i < pkts.Count; i++)
		{
			byte[] b = pkts[i];
			if (b != null && b.Length >= 6 && b[4] == 23 && b[5] == 15) return true;
		}
		return false;
	}

	private static bool HasAC26Gold(List<byte[]> pkts, uint expectedGold)
	{
		if (pkts == null) return false;
		for (int i = 0; i < pkts.Count; i++)
		{
			byte[] b = pkts[i];
			if (b != null && b.Length >= 10 && b[4] == 26 && b[5] == 4)
			{
				uint g = (uint)(b[6] | (b[7] << 8) | (b[8] << 16) | (b[9] << 24));
				if (g == expectedGold) return true;
			}
		}
		return false;
	}

	private static bool HasAC15PetAdd(List<byte[]> pkts, ushort expectedNpcId)
	{
		if (pkts == null) return false;
		for (int i = 0; i < pkts.Count; i++)
		{
			byte[] b = pkts[i];
			if (b != null && b.Length >= 12 && b[4] == 15 && b[5] == 1)
			{
				ushort npcId = (ushort)(b[10] | (b[11] << 8));
				if (npcId == expectedNpcId) return true;
			}
		}
		return false;
	}

	private static void ClearAllPets(Player p)
	{
		for (int s = 1; s <= 4; s++)
		{
			PetData existing = p.GetPet((byte)s);
			if (existing != null) p.RemovePetByNpcId(existing.NpcID, false);
		}
	}

	public static void T96_Mall_VariantCompanionTicketsAndDefaultEquips(Phase4Ctx c)
	{
		Console.WriteLine("[Test 96] Variant Companion Exchange Tickets (30452/30458) & Default Exclusive Weapons");
		Player p1 = c.P1;
		ClearBag(p1);
		ClearAllPets(p1);
		AC23 ac23 = new AC23();

		// 1. 30452 (帝國蘿卡兌換卷) via AC 23,96 -> recruits 17999 and auto-equips 10093 (帝國銀彎刀)
		p1.Inv.AddItem((ushort)30452, 1);
		byte sLoca = FindSlot(p1, 30452);
		Assert(sLoca > 0, "96a Added 30452 to bag");
		DrainOutgoingPackets(p1);
		RecievePacket pLoca = new RecievePacket(new byte[] { 244, 68, 3, 0, 23, 96, sLoca });
		pLoca.Unpack8();
		ac23.ProcessPkt(p1, pLoca);
		List<byte[]> outLoca = DrainOutgoingPackets(p1);
		Assert(CountItem(p1, 30452) == 0 && p1.HasPet(17999) && HasAC23Unlock15(outLoca),
			"96a AC 23,96 consumed 30452, recruited 17999, emitted 23,15");
		PetData impLoca = p1.GetPet(1);
		Assert(impLoca != null && impLoca.NpcID == 17999 && impLoca.EquipIds != null && impLoca.EquipIds[2] == 10093,
			"96a 17999 Imperial Loca auto-equipped 10093 (got " + (impLoca != null && impLoca.EquipIds != null ? impLoca.EquipIds[2] : 0) + ")");

		// 2. Duplicate summon blocked without consuming ticket
		p1.Inv.AddItem((ushort)30452, 1);
		byte sDup = FindSlot(p1, 30452);
		DrainOutgoingPackets(p1);
		RecievePacket pDup = new RecievePacket(new byte[] { 244, 68, 3, 0, 23, 96, sDup });
		pDup.Unpack8();
		ac23.ProcessPkt(p1, pDup);
		Assert(CountItem(p1, 30452) == 1 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
			"96b Duplicate 30452 rejected without consuming and emitted 23,15");
		ClearBag(p1);

		// 3. 30458 (影弗雷德兌換卷) via AC 23,15 (onItemUsed) -> recruits 12217 and auto-equips 11159 (黯影魔劍)
		p1.Inv.AddItem((ushort)30458, 1);
		byte sFred = FindSlot(p1, 30458);
		Assert(sFred > 0, "96c Added 30458 to bag");
		DrainOutgoingPackets(p1);
		p1.Inv.onItemUsed(sFred, 0, 1);
		Assert(CountItem(p1, 30458) == 0 && p1.HasPet(12217) && HasAC23Unlock15(DrainOutgoingPackets(p1)),
			"96c AC 23,15 consumed 30458, recruited 12217, emitted 23,15");
		PetData shFred = p1.GetPet(2);
		Assert(shFred != null && shFred.NpcID == 12217 && shFred.EquipIds != null && shFred.EquipIds[2] == 11159,
			"96c 12217 Shadow Fred auto-equipped 11159 (got " + (shFred != null && shFred.EquipIds != null ? shFred.EquipIds[2] : 0) + ")");

		// 4. Verify 12218 Shadow Fred Reborn weapon mapping (11160)
		byte rebSlot;
		ushort rebItem;
		Assert(PetHelper.TryGetDefaultEquip(12218, out rebSlot, out rebItem) && rebSlot == 3 && rebItem == 11160,
			"96d PetHelper.TryGetDefaultEquip(12218) returned slot=3, item=11160");

		// 5. Full pet slots guard (fill slots 3 & 4, then try 30521 雪女兌換卷)
		p1.AddPet(PetHelper.CreateByNpcId(17214), false);
		p1.AddPet(PetHelper.CreateByNpcId(17215), false);
		Assert(p1.FreePetSlots == 0, "96e All 4 pet slots occupied");
		p1.Inv.AddItem((ushort)30521, 1);
		byte sSnow = FindSlot(p1, 30521);
		DrainOutgoingPackets(p1);
		RecievePacket pSnow = new RecievePacket(new byte[] { 244, 68, 3, 0, 23, 96, sSnow });
		pSnow.Unpack8();
		ac23.ProcessPkt(p1, pSnow);
		Assert(CountItem(p1, 30521) == 1 && !p1.HasPet(31148) && HasAC23Unlock15(DrainOutgoingPackets(p1)),
			"96e Full pet slots rejected 30521 without consuming and emitted 23,15");
	}

	public static void T97_Mall_SpecialExchangeTicketsAndType40Cards(Phase4Ctx c)
	{
		Console.WriteLine("[Test 97] 8 Special Exchange Tickets (30049/34005/etc.) & Type 40 Exchange Cards");
		Player p1 = c.P1;
		ClearBag(p1);
		AC23 ac23 = new AC23();

		// 1. 4 fixed special overrides: 30049->48006, 30756->48077, 30812->48079, 30437->55047
		ushort[] specialTickets = new ushort[] { 30049, 30756, 30812, 30437 };
		ushort[] expectedTargets = new ushort[] { 48006, 48077, 48079, 55047 };
		for (int i = 0; i < specialTickets.Length; i++)
		{
			ClearBag(p1);
			p1.Inv.AddItem(specialTickets[i], 1);
			byte s = FindSlot(p1, specialTickets[i]);
			Assert(s > 0, "97a Added special ticket " + specialTickets[i]);
			DrainOutgoingPackets(p1);
			RecievePacket pkt = new RecievePacket(new byte[] { 244, 68, 3, 0, 23, 96, s });
			pkt.Unpack8();
			ac23.ProcessPkt(p1, pkt);
			Assert(CountItem(p1, specialTickets[i]) == 0 && CountItem(p1, expectedTargets[i]) == 1 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
				"97a Ticket " + specialTickets[i] + " exchanged to " + expectedTargets[i]);
		}

		// 2. 34005 (飄幣兌換卷) -> +10000 Gold + AC 26,4 sync + overflow guard
		ClearBag(p1);
		p1.SetGold(5000);
		p1.Inv.AddItem((ushort)34005, 1);
		byte sGold = FindSlot(p1, 34005);
		DrainOutgoingPackets(p1);
		RecievePacket pGold = new RecievePacket(new byte[] { 244, 68, 3, 0, 23, 96, sGold });
		pGold.Unpack8();
		ac23.ProcessPkt(p1, pGold);
		List<byte[]> goldOut = DrainOutgoingPackets(p1);
		Assert(CountItem(p1, 34005) == 0 && p1.Gold == 15000u && HasAC26Gold(goldOut, 15000u) && HasAC23Unlock15(goldOut),
			"97b 34005 granted 10000 gold (5000->15000) with AC 26,4 and AC 23,15");

		// Overflow guard: near MaxGold must not consume 34005
		p1.SetGold((int)(Player.MaxGold - 500u));
		p1.Inv.AddItem((ushort)34005, 1);
		byte sGoldCap = FindSlot(p1, 34005);
		DrainOutgoingPackets(p1);
		RecievePacket pGoldCap = new RecievePacket(new byte[] { 244, 68, 3, 0, 23, 96, sGoldCap });
		pGoldCap.Unpack8();
		ac23.ProcessPkt(p1, pGoldCap);
		Assert(CountItem(p1, 34005) == 1 && p1.Gold == Player.MaxGold - 500u && HasAC23Unlock15(DrainOutgoingPackets(p1)),
			"97b 34005 near MaxGold rejected without consuming");

		// 3. Generic tickets 30002, 30029, 30030
		ushort[] genTickets = new ushort[] { 30002, 30029, 30030 };
		for (int i = 0; i < genTickets.Length; i++)
		{
			ClearBag(p1);
			p1.Inv.AddItem(genTickets[i], 1);
			byte s = FindSlot(p1, genTickets[i]);
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(s, 0, 1);
			Assert(CountItem(p1, genTickets[i]) == 0 && p1.Inv.unFilledCount < 50 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
				"97c Generic ticket " + genTickets[i] + " redeemed cleanly");
		}

		// 4. Type 40 Exchange Card (50001) via AC 23,96 and full-bag guard
		ushort cardId = 50001;
		ItemPriceInfo cardInfo = ItemDatLoader.Get(cardId);
		if (cardInfo == null || cardInfo.Type != 40)
		{
			foreach (ItemPriceInfo it in ItemDatLoader.GetAll())
			{
				if (it != null && it.Type == 40 && it.ExclusiveNpcID == 0)
				{
					cardId = it.ItemID;
					break;
				}
			}
		}
		ClearBag(p1);
		p1.Inv.AddItem(cardId, 1);
		byte sCard = FindSlot(p1, cardId);
		Assert(sCard > 0, "97d Added Type 40 card " + cardId);
		DrainOutgoingPackets(p1);
		RecievePacket pCard = new RecievePacket(new byte[] { 244, 68, 3, 0, 23, 96, sCard });
		pCard.Unpack8();
		ac23.ProcessPkt(p1, pCard);
		Assert(CountItem(p1, cardId) == 0 && p1.Inv.unFilledCount < 50 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
			"97d Type 40 card " + cardId + " redeemed via AC 23,96");

		// Full-bag guard: 49 non-stackable items + stack of 2 cards in slot 50 -> cannot fit new item
		ClearBag(p1);
		for (int k = 0; k < 49; k++) p1.Inv.AddItem((ushort)34163, 1);
		p1.Inv.AddItem(cardId, 2);
		Assert(p1.Inv.unFilledCount == 0, "97e Bag 50/50 full");
		byte sFullCard = FindSlot(p1, cardId);
		DrainOutgoingPackets(p1);
		RecievePacket pFullCard = new RecievePacket(new byte[] { 244, 68, 3, 0, 23, 96, sFullCard });
		pFullCard.Unpack8();
		ac23.ProcessPkt(p1, pFullCard);
		Assert(CountItem(p1, cardId) == 2 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
			"97e Full bag rejected Type 40 card " + cardId + " without consuming");
	}

	public static void T98_Mall_CompanionRebirthPills(Phase4Ctx c)
	{
		Console.WriteLine("[Test 98] 20 Companion Rebirth Pills (34421/34427/34500) & Guards");
		Player p1 = c.P1;
		ClearBag(p1);
		ClearAllPets(p1);

		ushort[] all20Pills = new ushort[]
		{
			34421, 34427, 34428, 34486, 34500, 34590, 34604, 34621, 34632, 34633,
			34660, 34670, 34678, 34691, 34704, 34706, 34712, 34732, 34744, 34760
		};
		for (int i = 0; i < all20Pills.Length; i++)
		{
			Assert(MallBoxHelper.IsKnownFunctionalItem(all20Pills[i]),
				"98a IsKnownFunctionalItem recognizes rebirth pill " + all20Pills[i]);
		}

		// 1. Missing companion guard: 34421 without 17999 must not consume
		p1.Inv.AddItem((ushort)34421, 1);
		byte sPill = FindSlot(p1, 34421);
		DrainOutgoingPackets(p1);
		p1.Inv.onItemUsed(sPill, 0, 1);
		Assert(CountItem(p1, 34421) == 1 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
			"98b 34421 rejected without matching companion and emitted 23,15");

		// 2. Reborn 17999 (帝國蘿卡) -> 31082 + weapon upgrade 10093 -> 10094
		PetData impLoca = PetHelper.CreateByNpcId(17999);
		Assert(impLoca != null && p1.AddPet(impLoca, false), "98c Added 17999 Imperial Loca");
		p1.SetActivePet(impLoca.Slot, false);
		DrainOutgoingPackets(p1);
		p1.Inv.onItemUsed(sPill, 0, 1);
		List<byte[]> rebOut = DrainOutgoingPackets(p1);
		Assert(CountItem(p1, 34421) == 0 && impLoca.NpcID == 31082 && impLoca.Reborn,
			"98c 34421 consumed and transformed 17999 -> 31082 (Reborn=true)");
		Assert(impLoca.EquipIds != null && impLoca.EquipIds[2] == 10094 && impLoca.CurHP == impLoca.FullHP,
			"98c 31082 weapon upgraded 10093 -> 10094 and HP restored");
		Assert(HasAC15PetAdd(rebOut, 31082) && HasAC23Unlock15(rebOut),
			"98c Emitted AC 15,1 pet sync for 31082 and AC 23,15 unlock");

		// 3. Already-reborn guard: second 34421 must not consume
		p1.Inv.AddItem((ushort)34421, 1);
		byte sPill2 = FindSlot(p1, 34421);
		DrainOutgoingPackets(p1);
		p1.Inv.onItemUsed(sPill2, 0, 1);
		Assert(CountItem(p1, 34421) == 1 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
			"98d Already-reborn 31082 rejected second 34421 without consuming");

		// 4. [A-08] Lv.100 gate on 19 rebirth pills (34427..34760): Lv.99 rejected without consuming, Lv.100 succeeds
		ClearBag(p1);
		PetData shFred = PetHelper.CreateByNpcId(12217);
		PetData snow = PetHelper.CreateByNpcId(31148);
		Assert(shFred != null && p1.AddPet(shFred, false) && snow != null && p1.AddPet(snow, false),
			"98e Added 12217 and 31148");
		shFred.Level = 99;
		p1.Inv.AddItem((ushort)34427, 1);
		DrainOutgoingPackets(p1);
		p1.Inv.onItemUsed(FindSlot(p1, 34427), 0, 1);
		Assert(CountItem(p1, 34427) == 1 && shFred.NpcID == 12217 && !shFred.Reborn && HasAC23Unlock15(DrainOutgoingPackets(p1)),
			"98e [A-08] 34427 rejected Lv.99 companion without consuming");
		shFred.Level = 100;
		snow.Level = 100;
		p1.Inv.AddItem((ushort)34500, 1);
		p1.Inv.onItemUsed(FindSlot(p1, 34427), 0, 1);
		p1.Inv.onItemUsed(FindSlot(p1, 34500), 0, 1);
		Assert(CountItem(p1, 34427) == 0 && shFred.NpcID == 12218 && shFred.Reborn && shFred.EquipIds[2] == 11160,
			"98e 34427 transformed Lv.100 12217 -> 12218 with weapon 11160");
		Assert(CountItem(p1, 34500) == 0 && snow.NpcID == 31153 && snow.Reborn,
			"98e 34500 transformed Lv.100 31148 -> 31153");

		// 5. Custom weapon preservation: do not overwrite player's custom weapon on rebirth
		ClearAllPets(p1);
		ClearBag(p1);
		PetData shFredCustom = PetHelper.CreateByNpcId(12217);
		shFredCustom.Level = 100;
		shFredCustom.EquipIds[2] = 11101; // 天空之刃
		Assert(p1.AddPet(shFredCustom, false), "98f Added Lv.100 12217 with custom weapon 11101");
		p1.Inv.AddItem((ushort)34427, 1);
		p1.Inv.onItemUsed(FindSlot(p1, 34427), 0, 1);
		Assert(shFredCustom.NpcID == 12218 && shFredCustom.Reborn && shFredCustom.EquipIds[2] == 11101,
			"98f Rebirth preserved player's custom weapon 11101");
	}

	public static void T99_Mall_DynamicBoxesType26And41(Phase4Ctx c)
	{
		Console.WriteLine("[Test 99] Dynamic Type 17/26/41 Boxes & Lucky Bags via AC 23,15 and 23,75/128");
		Player p1 = c.P1;
		ClearBag(p1);
		AC23 ac23 = new AC23();

		// 1. 55618 (帝國蘿卡福袋): preview resolves jackpot 34421, opens via AC 23,128 & AC 23,15
		ItemPriceInfo locaBagInfo = ItemDatLoader.Get(55618);
		Assert(locaBagInfo != null && MallBoxHelper.IsDynamicBoxItem(locaBagInfo),
			"99a 55618 recognized as dynamic box item");
		List<KeyValuePair<ushort, byte>> locaPreview = MallBoxHelper.GetPreviewRewards(55618);
		bool hasPillJackpot = false;
		for (int i = 0; i < locaPreview.Count; i++)
		{
			if (locaPreview[i].Key == 34421) { hasPillJackpot = true; break; }
		}
		Assert(hasPillJackpot, "99a 55618 dynamic pool includes jackpot 34421 (帝國蘿卡轉生丹)");

		p1.Inv.AddItem((ushort)55618, 1);
		byte s55618 = FindSlot(p1, 55618);
		DrainOutgoingPackets(p1);
		RecievePacket p55618 = new RecievePacket(new byte[] { 244, 68, 4, 0, 23, 128, s55618, 0 });
		p55618.Unpack8();
		ac23.ProcessPkt(p1, p55618);
		Assert(CountItem(p1, 55618) == 0 && p1.Inv.unFilledCount < 50 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
			"99a 55618 opened via AC 23,128");

		ClearBag(p1);
		p1.Inv.AddItem((ushort)55618, 1);
		DrainOutgoingPackets(p1);
		p1.Inv.onItemUsed(FindSlot(p1, 55618), 0, 1);
		Assert(CountItem(p1, 55618) == 0 && p1.Inv.unFilledCount < 50 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
			"99a 55618 opened via AC 23,15");

		// 2. 55005 (鍛造卷驚喜包) via AC 23,75 & 35000 (400元禮盒) via AC 23,15 and AC 23,75
		ushort[] dynBoxes = new ushort[] { 55005, 35000 };
		for (int i = 0; i < dynBoxes.Length; i++)
		{
			ushort bid = dynBoxes[i];
			ClearBag(p1);
			p1.Inv.AddItem(bid, 1);
			byte bs = FindSlot(p1, bid);
			Assert(bs > 0, "99b Added dynamic box " + bid);
			DrainOutgoingPackets(p1);
			RecievePacket bp = new RecievePacket(new byte[] { 244, 68, 4, 0, 23, 75, bs, 0 });
			bp.Unpack8();
			ac23.ProcessPkt(p1, bp);
			Assert(CountItem(p1, bid) == 0 && p1.Inv.unFilledCount < 50 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
				"99b Dynamic box " + bid + " opened via AC 23,75");

			ClearBag(p1);
			p1.Inv.AddItem(bid, 1);
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(FindSlot(p1, bid), 0, 1);
			Assert(CountItem(p1, bid) == 0 && p1.Inv.unFilledCount < 50 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
				"99b Dynamic box " + bid + " opened via AC 23,15");
		}

		// 3. Full-bag rejection: 49 non-stackable items + stack of 2x 55618 in slot 50 -> must not consume
		ClearBag(p1);
		for (int k = 0; k < 49; k++) p1.Inv.AddItem((ushort)34163, 1);
		p1.Inv.AddItem((ushort)55618, 2);
		Assert(p1.Inv.unFilledCount == 0, "99c Bag 50/50 full");
		byte sFull = FindSlot(p1, 55618);
		DrainOutgoingPackets(p1);
		RecievePacket pFull = new RecievePacket(new byte[] { 244, 68, 4, 0, 23, 128, sFull, 0 });
		pFull.Unpack8();
		ac23.ProcessPkt(p1, pFull);
		Assert(CountItem(p1, 55618) == 2 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
			"99c Full bag rejected 55618 without consuming");

		// 4. Non-box item (30203 水牛兌換卷) still blocked on AC 23,75 and AC 23,128
		ClearBag(p1);
		p1.Inv.AddItem((ushort)30203, 1);
		RecievePacket pNonBox = new RecievePacket(new byte[] { 244, 68, 4, 0, 23, 128, 1, 0 });
		pNonBox.Unpack8();
		ac23.ProcessPkt(p1, pNonBox);
		Assert(CountItem(p1, 30203) == 1 && !p1.HasPet(17224),
			"99d Non-box ticket 30203 still rejected by AC 23,128");
	}

	public static void T100_Mall_FixedAndRandomBagsNoRegression(Phase4Ctx c)
	{
		Console.WriteLine("[Test 100] Existing _fixedBoxes (26001) & _randomBags (34193/56479) Zero Regression");
		Player p1 = c.P1;
		ClearBag(p1);
		AC23 ac23 = new AC23();

		// 1. Fixed box 26001 (天空之刃禮盒) -> 11101 (天空之刃)
		p1.Inv.AddItem((ushort)26001, 1);
		DrainOutgoingPackets(p1);
		p1.Inv.onItemUsed(FindSlot(p1, 26001), 0, 1);
		Assert(CountItem(p1, 26001) == 0 && CountItem(p1, 11101) == 1 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
			"100a 26001 granted exact fixed reward 11101");

		// 2. Random bag 34193 (聖水福袋) via AC 23,75
		ClearBag(p1);
		p1.Inv.AddItem((ushort)34193, 1);
		byte s34193 = FindSlot(p1, 34193);
		DrainOutgoingPackets(p1);
		RecievePacket p34193 = new RecievePacket(new byte[] { 244, 68, 4, 0, 23, 75, s34193, 0 });
		p34193.Unpack8();
		ac23.ProcessPkt(p1, p34193);
		Assert(CountItem(p1, 34193) == 0 && p1.Inv.unFilledCount < 50 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
			"100b 34193 opened cleanly via AC 23,75");

		// 3. Random bag 56479 (雪女福袋) preview count == 11 & opens via AC 23,128
		Assert(MallBoxHelper.GetPreviewRewards(56479).Count == 11,
			"100c 56479 preview count remains 11");
		ClearBag(p1);
		p1.Inv.AddItem((ushort)56479, 1);
		byte s56479 = FindSlot(p1, 56479);
		DrainOutgoingPackets(p1);
		RecievePacket p56479 = new RecievePacket(new byte[] { 244, 68, 4, 0, 23, 128, s56479, 0 });
		p56479.Unpack8();
		ac23.ProcessPkt(p1, p56479);
		Assert(CountItem(p1, 56479) == 0 && p1.Inv.unFilledCount < 50 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
			"100c 56479 opened cleanly via AC 23,128");
	}


	private static bool HasAC20Unlock8(List<byte[]> pkts)
	{
		for (int i = 0; i < pkts.Count; i++)
		{
			if (pkts[i] != null && pkts[i].Length >= 6 && pkts[i][4] == 20 && pkts[i][5] == 8)
				return true;
		}
		return false;
	}

	private static ushort ReadPlayerBaseStat(Player p, byte statId)
	{
		List<long[]> stats = p.Stat_toSave;
		for (int i = 0; i < stats.Count; i++)
		{
			if (stats[i][0] == statId)
			{
				return (ushort)stats[i][1];
			}
		}
		return 0;
	}

	public static void T101_Mall_StatResetScrollsPlayerAndPet(Phase4Ctx c)
	{
		Console.WriteLine("[Test 101] Stat Reset Scrolls (34089/34122 Player, 34137/34139 Active Pet)");
		Player p1 = c.P1;
		ClearBag(p1);
		ClearAllPets(p1);

		Assert(MallBoxHelper.IsKnownFunctionalItem(34089) &&
			MallBoxHelper.IsKnownFunctionalItem(34122) &&
			MallBoxHelper.IsKnownFunctionalItem(34137) &&
			MallBoxHelper.IsKnownFunctionalItem(34139),
			"101a All 4 stat reset scrolls registered in IsKnownFunctionalItem");

		// 1. [A-09] Player stat reset (34122 遺忘之卷): official spec reclaims 1 point from highest base stat into SkillPoints
		p1.Potential = 0;
		p1.SkillPoints = 0;
		p1.SetBaseStat((byte)28, (ushort)20); // STR = 20
		p1.SetBaseStat((byte)29, (ushort)1);  // CON = 1
		p1.SetBaseStat((byte)27, (ushort)1);  // INT = 1
		p1.SetBaseStat((byte)33, (ushort)1);  // WIS = 1
		p1.SetBaseStat((byte)30, (ushort)1);  // AGI = 1

		p1.Inv.AddItem((ushort)34122, 1);
		DrainOutgoingPackets(p1);
		p1.Inv.onItemUsed(FindSlot(p1, 34122), 0, 1);
		Assert(CountItem(p1, 34122) == 0 && ReadPlayerBaseStat(p1, 28) == 19 && p1.SkillPoints == 1 &&
			HasAC23Unlock15(DrainOutgoingPackets(p1)),
			"101b [A-09] 34122 reclaimed 1 STR (20->19) into SkillPoints=1 and unlocked AC 23,15");

		// 2. Player guard: no reclaimable points (all at floor 1) -> do not consume 34089
		p1.SetBaseStat((byte)28, (ushort)1);
		p1.Inv.AddItem((ushort)34089, 1);
		DrainOutgoingPackets(p1);
		p1.Inv.onItemUsed(FindSlot(p1, 34089), 0, 1);
		Assert(CountItem(p1, 34089) == 1 && p1.SkillPoints == 1 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
			"101c 34089 did not consume when player has no reclaimable stat points");

		// 3. Pet scroll guard: no active pet -> 34137 and 34139 do not consume
		ClearBag(p1);
		p1.Inv.AddItem((ushort)34137, 1);
		p1.Inv.AddItem((ushort)34139, 1);
		DrainOutgoingPackets(p1);
		p1.Inv.onItemUsed(FindSlot(p1, 34137), 0, 1);
		p1.Inv.onItemUsed(FindSlot(p1, 34139), 0, 1);
		Assert(CountItem(p1, 34137) == 1 && CountItem(p1, 34139) == 1 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
			"101d 34137/34139 did not consume without an active pet");

		// 4. [A-09] Active pet Lv.20 gate + 34137 (highest -> random weaker) and 34139 (lowest non-main -> main)
		PetData pet = PetHelper.CreateByNpcId(14162);
		Assert(pet != null && p1.AddPet(pet, false), "101e Added companion 14162");
		p1.SetActivePet(pet.Slot, false);
		pet.Potential = 0;
		pet.Str = 20; pet.Con = 5; pet.Int = 3; pet.Wis = 4; pet.Agi = 6;
		pet.Level = 19;
		DrainOutgoingPackets(p1);
		p1.Inv.onItemUsed(FindSlot(p1, 34137), 0, 1);
		Assert(CountItem(p1, 34137) == 1 && pet.Str == 20 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
			"101e [A-09] 34137 rejected Lv.19 pet without consuming");
		pet.Level = 20;
		int totalBefore = (int)pet.Str + (int)pet.Con + (int)pet.Int + (int)pet.Wis + (int)pet.Agi;

		DrainOutgoingPackets(p1);
		p1.Inv.onItemUsed(FindSlot(p1, 34137), 0, 1);
		int totalAfter34137 = (int)pet.Str + (int)pet.Con + (int)pet.Int + (int)pet.Wis + (int)pet.Agi;
		Assert(CountItem(p1, 34137) == 0 && pet.Str == 15 && totalAfter34137 == totalBefore &&
			HasAC23Unlock15(DrainOutgoingPackets(p1)),
			"101e 34137 moved 5 pts from highest stat (STR 20->15) to weaker stat conserving total");

		// Reset stats cleanly for deterministic 34139 verification: STR=20 (main), INT=2 (lowest non-main > 1)
		pet.Str = 20; pet.Con = 5; pet.Int = 2; pet.Wis = 4; pet.Agi = 6;
		DrainOutgoingPackets(p1);
		p1.Inv.onItemUsed(FindSlot(p1, 34139), 0, 1);
		Assert(CountItem(p1, 34139) == 0 && pet.Str == 21 && pet.Int == 1 &&
			HasAC23Unlock15(DrainOutgoingPackets(p1)),
			"101f 34139 moved 1 pt from lowest non-main (INT 2->1) to main stat (STR 20->21)");

		// Guard: all non-main stats at 1 -> 34139 must not consume
		pet.Con = 1; pet.Int = 1; pet.Wis = 1; pet.Agi = 1;
		p1.Inv.AddItem((ushort)34139, 1);
		DrainOutgoingPackets(p1);
		p1.Inv.onItemUsed(FindSlot(p1, 34139), 0, 1);
		Assert(CountItem(p1, 34139) == 1 && pet.Str == 21 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
			"101g 34139 did not consume when all non-main stats are at floor 1");
	}

	public static void T102_Mall_CompanionSnacksRiceballsAndJellies(Phase4Ctx c)
	{
		Console.WriteLine("[Test 102] Companion Snacks (27003/27016), Exclusive Riceballs (34208) & Jellies (34098)");
		Player p1 = c.P1;
		ClearBag(p1);
		ClearAllPets(p1);

		Assert(MallBoxHelper.IsKnownFunctionalItem(27003) &&
			MallBoxHelper.IsKnownFunctionalItem(27016) &&
			MallBoxHelper.IsKnownFunctionalItem(34208) &&
			MallBoxHelper.IsKnownFunctionalItem(34098),
			"102a Snacks, exclusive riceballs, and jellies registered in IsKnownFunctionalItem");

		// 1. Missing companion guard: 27003 (蘿卡香水) must not consume; [A-11] 34208 (蘿卡飯糰) is a transform riceball (works without companion)
		p1.Inv.AddItem((ushort)27003, 1);
		p1.Inv.AddItem((ushort)34208, 1);
		DrainOutgoingPackets(p1);
		p1.Inv.onItemUsed(FindSlot(p1, 27003), 0, 1);
		Assert(CountItem(p1, 27003) == 1 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
			"102b 27003 did not consume when required companion is absent");
		DrainOutgoingPackets(p1);
		p1.Inv.onItemUsed(FindSlot(p1, 34208), 0, 1);
		Assert(CountItem(p1, 34208) == 0 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
			"102b [A-11] 34208 functioned as transform riceball without requiring companion");

		// 2. Add 蘿卡 (14162, active) & 弗雷德 (12095, standby)
		PetData loca = PetHelper.CreateByNpcId(14162);
		PetData fred = PetHelper.CreateByNpcId(12095);
		Assert(loca != null && fred != null && p1.AddPet(loca, false) && p1.AddPet(fred, false),
			"102c Added 蘿卡(14162) and 弗雷德(12095)");
		p1.SetActivePet(loca.Slot, false);
		loca.Amity = 60; loca.Str = 15; loca.Int = 5; loca.CurHP = 10;
		fred.Amity = 50; fred.Str = 20; fred.Int = 10;

		// 3. Use 27003 (蘿卡香水) -> 蘿卡 Amity +5, STR +1, HP full
		DrainOutgoingPackets(p1);
		p1.Inv.onItemUsed(FindSlot(p1, 27003), 0, 1);
		Assert(CountItem(p1, 27003) == 0 && loca.Amity == 65 && loca.Str == 16 && loca.SnackCount == 1 && loca.CurHP == loca.FullHP &&
			HasAC23Unlock15(DrainOutgoingPackets(p1)),
			"102d 27003 boosted active 蘿卡 Amity 60->65, STR 15->16, SnackCount=1, and restored HP");

		// 4. Use 27016 (神力魔豆 -> 12095 弗雷德 in standby slot) -> scans slots 1..4
		p1.Inv.AddItem((ushort)27016, 1);
		DrainOutgoingPackets(p1);
		p1.Inv.onItemUsed(FindSlot(p1, 27016), 0, 1);
		Assert(CountItem(p1, 27016) == 0 && fred.Amity == 55 && fred.Str == 21 &&
			HasAC23Unlock15(DrainOutgoingPackets(p1)),
			"102e 27016 found standby 弗雷德 and boosted Amity 50->55, STR 20->21");

		// 5. General riceball 34070 (主人御飯糰) -> Amity +10 (65->75)
		p1.Inv.AddItem((ushort)34070, 1);
		DrainOutgoingPackets(p1);
		p1.Inv.onItemUsed(FindSlot(p1, 34070), 0, 1);
		Assert(CountItem(p1, 34070) == 0 && loca.Amity == 75 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
			"102f 34070 boosted active companion Amity 65->75");

		// 6. General jelly 34098 (大滿足果凍) -> active pet Amity +10 (75->85)
		p1.Inv.AddItem((ushort)34098, 1);
		DrainOutgoingPackets(p1);
		p1.Inv.onItemUsed(FindSlot(p1, 34098), 0, 1);
		Assert(CountItem(p1, 34098) == 0 && loca.Amity == 85 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
			"102g 34098 boosted active pet Amity 75->85");

		// 7. Amity == 100 guard: neither 34098 nor 34361 may consume
		loca.Amity = 100;
		p1.Inv.AddItem((ushort)34098, 1);
		p1.Inv.AddItem((ushort)34361, 1);
		DrainOutgoingPackets(p1);
		p1.Inv.onItemUsed(FindSlot(p1, 34098), 0, 1);
		p1.Inv.onItemUsed(FindSlot(p1, 34361), 0, 1);
		Assert(CountItem(p1, 34098) == 1 && CountItem(p1, 34361) == 1 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
			"102h 34098 and 34361 did not consume when pet Amity is already 100");

		// 8. Companion snack 1200 cap + DB round-trip persistence
		loca.SnackCount = 1199;
		ushort strBeforeCap = loca.Str;
		p1.Inv.AddItem((ushort)27003, 2);
		DrainOutgoingPackets(p1);
		p1.Inv.onItemUsed(FindSlot(p1, 27003), 0, 1);
		Assert(loca.SnackCount == 1200 && loca.Str == (ushort)(strBeforeCap + 1) && CountItem(p1, 27003) == 1 &&
			HasAC23Unlock15(DrainOutgoingPackets(p1)),
			"102i 27003 succeeded at SnackCount 1199->1200 and left 1 scroll");

		DrainOutgoingPackets(p1);
		p1.Inv.onItemUsed(FindSlot(p1, 27003), 0, 1);
		Assert(loca.SnackCount == 1200 && loca.Str == (ushort)(strBeforeCap + 1) && CountItem(p1, 27003) == 1 &&
			HasAC23Unlock15(DrainOutgoingPackets(p1)),
			"102i 27003 rejected at SnackCount=1200 without consuming");

		c.Cdb.EnsurePetsTable();
		Assert(c.Cdb.SavePets(c.Cid1, p1.GetPetsSnapshot()), "102i SavePets persisted SnackCount");
		List<PetData> loadedPets = c.Cdb.LoadPets(c.Cid1);
		PetData reloadedLoca = loadedPets.Find(delegate(PetData pd) { return pd != null && pd.NpcID == 14162; });
		Assert(reloadedLoca != null && reloadedLoca.SnackCount == 1200,
			"102i LoadPets restored SnackCount=1200 from MariaDB");
	}

	public static void T103_Mall_HighTierExpCapsulesStatuesAndHpSpPotions(Phase4Ctx c)
	{
		Console.WriteLine("[Test 103] High-Tier EXP Capsules (34061/34437), Statues (34087/34191) & HP/SP Potions (34281/34282/34330)");
		Player p1 = c.P1;
		ClearBag(p1);

		// 1. 34061 (5% EXP capsule)
		long expBeforePct = p1.TotalExp;
		p1.Inv.AddItem((ushort)34061, 1);
		DrainOutgoingPackets(p1);
		p1.Inv.onItemUsed(FindSlot(p1, 34061), 0, 1);
		Assert(CountItem(p1, 34061) == 0 && p1.TotalExp > expBeforePct && HasAC23Unlock15(DrainOutgoingPackets(p1)),
			"103a 34061 (5% EXP) consumed and increased TotalExp (" + expBeforePct + " -> " + p1.TotalExp + ")");

		// 2. 34437 (+50,000 fixed EXP capsule)
		long expBeforeFixed = p1.TotalExp;
		p1.Inv.AddItem((ushort)34437, 1);
		DrainOutgoingPackets(p1);
		p1.Inv.onItemUsed(FindSlot(p1, 34437), 0, 1);
		Assert(CountItem(p1, 34437) == 0 && p1.TotalExp >= expBeforeFixed + 50000L && HasAC23Unlock15(DrainOutgoingPackets(p1)),
			"103b 34437 (+50,000 EXP) consumed and granted 50,000 EXP");

		// 3. [A-12] 34087 (泥菩薩) removed from EXP boost; 34191 (金菩薩像) official 2.0x 8h
		p1.ExpBoostMultiplier = 1.0;
		p1.ExpBoostUntil = DateTime.MinValue;
		p1.Inv.AddItem((ushort)34087, 1);
		DrainOutgoingPackets(p1);
		p1.Inv.onItemUsed(FindSlot(p1, 34087), 0, 1);
		Assert(Math.Abs(p1.GetActiveExpMultiplier() - 1.0) < 0.01 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
			"103c [A-12] 34087 no longer activates EXP boost");

		p1.Inv.AddItem((ushort)34191, 1);
		DrainOutgoingPackets(p1);
		p1.Inv.onItemUsed(FindSlot(p1, 34191), 0, 1);
		Assert(CountItem(p1, 34191) == 0 && Math.Abs(p1.GetActiveExpMultiplier() - 2.0) < 0.01 &&
			p1.ExpBoostUntil > DateTime.Now.AddHours(7.5) && p1.ExpBoostUntil <= DateTime.Now.AddHours(8.5) &&
			HasAC23Unlock15(DrainOutgoingPackets(p1)),
			"103d [A-12] 34191 activated 2.0x EXP boost for official 8h duration");

		// 4. HP potions (34281 full-HP guard, 34330 injured restore)
		p1.CurHP = p1.FullHP;
		p1.Inv.AddItem((ushort)34281, 1);
		DrainOutgoingPackets(p1);
		p1.Inv.onItemUsed(FindSlot(p1, 34281), 0, 1);
		Assert(CountItem(p1, 34281) == 1 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
			"103e 34281 did not consume when HP is full");

		p1.CurHP = 1;
		p1.Inv.AddItem((ushort)34330, 1);
		byte s34330 = FindSlot(p1, 34330);
		int used34330 = Math.Min(p1.FullHP - 1, 5000);
		int rem34330 = 5000 - used34330;
		DrainOutgoingPackets(p1);
		p1.Inv.onItemUsed(s34330, 0, 1);
		Assert(((rem34330 > 0) ? (CountItem(p1, 34330) == 1 && p1.Inv[s34330].Charge == rem34330) : (CountItem(p1, 34330) == 0)) && p1.CurHP == 1 + used34330 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
			"103f 34330 restored HP up to FullHP with remaining Charge=" + rem34330);

		// 5. SP potions (34282 full-SP guard + low-SP restore)
		p1.CurSP = p1.FullSP;
		p1.Inv.AddItem((ushort)34282, 1);
		byte s34282 = FindSlot(p1, 34282);
		DrainOutgoingPackets(p1);
		p1.Inv.onItemUsed(s34282, 0, 1);
		Assert(CountItem(p1, 34282) == 1 && p1.Inv[s34282].Charge == 0 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
			"103g 34282 did not consume when SP is full");

		p1.CurSP = 0;
		int used34282 = Math.Min(p1.FullSP, 10000);
		int rem34282 = 10000 - used34282;
		DrainOutgoingPackets(p1);
		p1.Inv.onItemUsed(s34282, 0, 1);
		Assert(((rem34282 > 0) ? (CountItem(p1, 34282) == 1 && p1.Inv[s34282].Charge == rem34282) : (CountItem(p1, 34282) == 0)) && p1.CurSP == used34282 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
			"103h 34282 restored SP up to FullSP with remaining Charge=" + rem34282);
	}

	public static void T104_Mall_PeaceRamenMemoryChipAndSatelliteLocator(Phase4Ctx c)
	{
		Console.WriteLine("[Test 104] Peace Ramen (34073), Memory Chip (37257), Satellite Locator (34006) & Escape Button (34164)");
		Player p1 = c.P1;
		ClearBag(p1);
		IMap prevMap = p1.CurMap;

		try
		{
			// 1. [A-15] Peace Ramen (34073): official 1-minute buff, stacks/extends, blocks BattleManager.OnStep encounters
			Assert(!p1.IsPeaceRamenActive(), "104a Peace Ramen initially inactive");
			p1.Inv.AddItem((ushort)34073, 2);
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(FindSlot(p1, 34073), 0, 1);
			DateTime firstUntil = p1.PeaceRamenUntilUtc;
			Assert(CountItem(p1, 34073) == 1 && p1.IsPeaceRamenActive() &&
				firstUntil > DateTime.UtcNow.AddSeconds(30) && firstUntil <= DateTime.UtcNow.AddMinutes(2) &&
				HasAC23Unlock15(DrainOutgoingPackets(p1)),
				"104a [A-15] 34073 activated official 1-minute no-encounter buff");

			p1.Inv.onItemUsed(FindSlot(p1, 34073), 0, 1);
			Assert(CountItem(p1, 34073) == 0 && p1.PeaceRamenUntilUtc >= firstUntil.AddSeconds(50),
				"104b [A-15] Second 34073 extended PeaceRamenUntilUtc by 1 minute");

			p1.CurMap = new GenericMap(11000);
			for (int step = 0; step < 30; step++)
			{
				BattleManager.OnStep(p1);
			}
			Assert(!BattleManager.IsInBattle(p1.CharID),
				"104c Peace Ramen prevented random wild encounter across 30 steps");

			// 2. Satellite Locator (34006) before Memory Chip -> must not consume
			p1.SavedWarpMapId = 0;
			p1.Inv.AddItem((ushort)34006, 1);
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(FindSlot(p1, 34006), 0, 1);
			Assert(CountItem(p1, 34006) == 1 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
				"104d 34006 did not consume before any coordinates were saved");

			// 3. Memory Chip (37257) records current map & coords
			p1.CurMap = new GenericMap(12050);
			p1.CurX = 1234;
			p1.CurY = 567;
			p1.Inv.AddItem((ushort)37257, 1);
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(FindSlot(p1, 37257), 0, 1);
			Assert(CountItem(p1, 37257) == 0 && p1.SavedWarpMapId == 12050 && p1.SavedWarpX == 1234 && p1.SavedWarpY == 567 &&
				HasAC23Unlock15(DrainOutgoingPackets(p1)),
				"104e 37257 recorded (Map=12050, X=1234, Y=567)");

			// 4. Satellite Locator (34006) after recording -> consumes and safely emits AC 20,8 + AC 23,15 when gWorld==null
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(FindSlot(p1, 34006), 0, 1);
			List<byte[]> locPkts = DrainOutgoingPackets(p1);
			Assert(CountItem(p1, 34006) == 0 && HasAC20Unlock8(locPkts) && HasAC23Unlock15(locPkts),
				"104f 34006 consumed and safely triggered teleport (AC 20,8 + AC 23,15)");

			// 5. [A-03] Escape Button (34164) outside battle -> 125-use Damage tracking (Damage=1, stays in bag until 125)
			p1.Inv.AddItem((ushort)34164, 1);
			byte sEsc = FindSlot(p1, 34164);
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(sEsc, 0, 1);
			List<byte[]> escPkts = DrainOutgoingPackets(p1);
			Assert(CountItem(p1, 34164) == 1 && p1.Inv[sEsc].Damage == 1 && HasAC20Unlock8(escPkts) && HasAC23Unlock15(escPkts),
				"104g [A-03] 34164 non-battle teleport incremented Damage to 1/125 and emitted AC 20,8 + AC 23,15");
		}
		finally
		{
			p1.CurMap = prevMap;
			p1.PeaceRamenUntilUtc = DateTime.MinValue;
			p1.SavedWarpMapId = 0;
			BattleManager.ForceClear(p1.CharID);
		}
	}

	public static void T121_Mall_VehicleRepairWrenchBagAndFuel(Phase4Ctx c)
	{
		Console.WriteLine("[Test 121] D2-01 Vehicle Repair Wrench (34104) Repairs Bag Vehicle Durability & Fuel");
		Player p1 = c.P1;
		ClearBag(p1);
		try
		{
			for (byte e = 1; e <= 6; e++)
			{
				if (p1[e] != null) p1[e].Damage = 0;
			}

			// 121a. Damaged bag vehicle (48003) with no damaged equips -> 34104 repairs damage to 0 and consumes 1 wrench
			p1.Inv.AddItem((ushort)48003, 1);
			byte vehSlot = FindSlot(p1, 48003);
			Assert(vehSlot >= 1 && vehSlot <= 50, "121a Added vehicle 48003 to bag slot " + vehSlot);
			p1.Inv[vehSlot].Damage = 65;

			p1.Inv.AddItem((ushort)34104, 2);
			byte wrenchSlot = FindSlot(p1, 34104);
			Assert(wrenchSlot >= 1 && wrenchSlot <= 50, "121a Added 2x 34104 repair wrench to bag");

			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(wrenchSlot, 0, 1);
			List<byte[]> repairPkts = DrainOutgoingPackets(p1);
			Assert(p1.Inv[vehSlot].Damage == 0, "121a Bag vehicle Damage reset to 0 after 34104");
			Assert(CountItem(p1, 34104) == 1, "121a Consumed exactly 1x 34104 wrench");
			Assert(HasAC23Unlock15(repairPkts), "121a Emitted AC 23,15 unlock");
			Assert(repairPkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 15 && b[5] == 14; }),
				"121a Emitted AC 15,14 vehicle durability update");

			// 121b. Mounted vehicle with consumed fuel (VehicleFuelTicks > 0) -> 34104 resets fuel and consumes 1 wrench
			Assert(p1.MountVehicle(48003, false, vehSlot), "121b Mounted vehicle 48003");
			PropertyInfo piFuelTicks = typeof(Player).GetProperty("VehicleFuelTicks", BindingFlags.Public | BindingFlags.Instance);
			piFuelTicks.SetValue(p1, 4200u, null);
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(FindSlot(p1, 34104), 0, 1);
			List<byte[]> fuelPkts = DrainOutgoingPackets(p1);
			Assert(p1.VehicleFuelTicks == 0u, "121b Mounted vehicle VehicleFuelTicks reset to 0");
			Assert(CountItem(p1, 34104) == 0, "121b Consumed second 34104 wrench for fuel reset");
			Assert(HasAC23Unlock15(fuelPkts), "121b Emitted AC 23,15 unlock after fuel reset");

			// 121c. Nothing damaged & fuel full -> 34104 does not consume
			p1.Inv.AddItem((ushort)34104, 1);
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(FindSlot(p1, 34104), 0, 1);
			Assert(CountItem(p1, 34104) == 1 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
				"121c 34104 not consumed when equips/vehicles undamaged and fuel full");
		}
		finally
		{
			if (p1.ActiveVehicleId != 0) p1.DismountVehicle(false);
			ClearBag(p1);
		}
	}

	public static void T122_Mall_MultiJackpotLuckyBagPreview(Phase4Ctx c)
	{
		Console.WriteLine("[Test 122] D5-01 Multi-Jackpot Lucky Bag Description Parsing & Preview");

		// 122a. 56607 長槍福袋 must include BOTH 12175 天使長槍 and 12176 精靈長槍
		List<KeyValuePair<ushort, byte>> spearPreview = MallBoxHelper.GetPreviewRewards(56607);
		Assert(spearPreview != null && spearPreview.Count > 0, "122a 56607 preview rewards non-empty");
		bool has12175 = false;
		bool has12176 = false;
		for (int i = 0; i < spearPreview.Count; i++)
		{
			if (spearPreview[i].Key == 12175) has12175 = true;
			if (spearPreview[i].Key == 12176) has12176 = true;
		}
		Assert(has12175 && has12176,
			"122a 56607 長槍福袋 preview includes BOTH 12175 天使長槍 and 12176 精靈長槍");

		// 122b. 55823 闇羽翼服福袋 must skip generic '道具' and include 闇羽翼服
		ushort darkWingArmorId = ItemDatLoader.FindByName("闇羽翼服");
		Assert(darkWingArmorId > 0, "122b Resolved 闇羽翼服 itemId=" + darkWingArmorId);
		List<KeyValuePair<ushort, byte>> darkWingPreview = MallBoxHelper.GetPreviewRewards(55823);
		Assert(darkWingPreview != null && darkWingPreview.Count > 0, "122b 55823 preview rewards non-empty");
		bool hasDarkWing = false;
		for (int i = 0; i < darkWingPreview.Count; i++)
		{
			if (darkWingPreview[i].Key == darkWingArmorId) hasDarkWing = true;
		}
		Assert(hasDarkWing, "122b 55823 闇羽翼服福袋 preview skipped generic word and includes 闇羽翼服 (" + darkWingArmorId + ")");
	}

	public static void T123_Mall_VipDiscountCardAndAC91PreviewVersion(Phase4Ctx c)
	{
		Console.WriteLine("[Test 123] D5-02 VIP Discount Card Half-Price NPC Buy & D5-03 AC91 Dynamic Version");
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		PhxItemDat itemDat = c.ItemDat;
		IMap prevMap = p1.CurMap;
		ClearBag(p1);

		// Discover a real NPC shop item with BuyPrice >= 20 so half-price is distinct
		ushort shopMapId = 0;
		ushort shopGroupId = 0;
		ushort shopItemId = 0;
		uint buyPrice = 0;
		FieldInfo mapsFi = typeof(EveEventLoader).GetField("_maps", BindingFlags.Static | BindingFlags.NonPublic);
		Dictionary<ushort, EvMap> eveMaps = (mapsFi != null) ? (Dictionary<ushort, EvMap>)mapsFi.GetValue(null) : null;
		if (eveMaps != null)
		{
			foreach (KeyValuePair<ushort, EvMap> kv in eveMaps)
			{
				EvMap evMap = kv.Value;
				if (evMap == null || evMap.shops == null) continue;
				for (int si = 0; si < evMap.shops.Count && shopItemId == 0; si++)
				{
					EvShopGroup sg = evMap.shops[si];
					if (sg == null || sg.kind < 2 || sg.clickId == 0 || sg.items == null) continue;
					foreach (KeyValuePair<byte, ushort> ikv in sg.items)
					{
						ushort iid = ikv.Value;
						if (iid == 0) continue;
						PhxItemInfo phx = itemDat.GetItemByID(iid);
						ItemPriceInfo pi = ItemDatLoader.Get(iid);
						Item chk = (phx != null && phx.ItemID == iid) ? new Item(phx) : null;
						if (chk != null && chk.Stackable && pi != null && pi.BuyPrice >= 20 && pi.BuyPrice <= 50000)
						{
							shopMapId = kv.Key;
							shopGroupId = sg.clickId;
							shopItemId = iid;
							buyPrice = pi.BuyPrice;
							break;
						}
					}
				}
				if (shopItemId != 0) break;
			}
		}
		Assert(shopItemId != 0 && buyPrice >= 20, "123a Found real NPC shop item with BuyPrice >= 20");

		List<CustomBoxEntry> origBoxes = MallBoxHelper.GetCustomBoxesSnapshot();
		string origCsvPath = MallBoxHelper.CustomBoxesCsvPath;
		string tmpCsvPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "wlo_t123_custom_boxes.csv");

		try
		{
			// 123a. D5-02: Holding 25196 折扣VIP卡 in bag halves NPC buy totalCost
			AC27 ac27 = new AC27();
			p1.CurMap = new GenericMap(shopMapId);
			FieldInfo lastShopGroupFi = typeof(AC20).GetField("_lastShopGroupId", BindingFlags.Static | BindingFlags.NonPublic);
			object shopGroupDict = lastShopGroupFi.GetValue(null);
			shopGroupDict.GetType().GetProperty("Item").SetValue(shopGroupDict, shopGroupId, new object[] { cid1 });

			p1.Inv.AddItem((ushort)25196, 1);
			uint startGold = buyPrice * 4u + 1000u;
			p1.SetGold((int)startGold);
			byte idLo = (byte)(shopItemId & 0xFF);
			byte idHi = (byte)((shopItemId >> 8) & 0xFF);

			DrainOutgoingPackets(p1);
			DispatchAC27(ac27, p1, new byte[] { 244, 68, 6, 0, 27, 1, 1, idLo, idHi, 2 });
			List<byte[]> vipBuyPkts = DrainOutgoingPackets(p1);
			uint expectedHalf = (uint)Math.Max(1L, ((long)buyPrice * 2L) / 2L);
			Assert(FindAC27Reply(vipBuyPkts, 1) == 0, "123a VIP buy returned AC 27,1,0");
			Assert(p1.Gold == startGold - expectedHalf,
				"123a VIP discount card (25196) deducted half price (" + expectedHalf + " instead of " + (buyPrice * 2u) + ")");

			// 123b. D5-03: Updating custom boxes increments MallBoxHelper.CustomBoxesVersion & AC91 preview packet version byte
			byte verBefore = MallBoxHelper.CustomBoxesVersion;
			DrainOutgoingPackets(p1);
			Assert(AC91.SendPreview(p1, 56479), "123b AC91.SendPreview(56479) succeeded before update");
			List<byte[]> prevPkts1 = DrainOutgoingPackets(p1);
			byte[] p91Before = prevPkts1.Find(delegate(byte[] b) { return b.Length >= 9 && b[4] == 91 && b[5] == 2; });
			Assert(p91Before != null && p91Before[8] == verBefore, "123b AC91 packet emitted version=" + verBefore);

			List<CustomBoxEntry> nextBoxes = new List<CustomBoxEntry>(origBoxes);
			nextBoxes.Add(new CustomBoxEntry { BoxItemID = 56479, Mode = "fixed", RewardItemID = 34007, Qty = 1, Weight = 0 });
			Assert(MallBoxHelper.SaveAndReloadCustomBoxes(nextBoxes, tmpCsvPath), "123b SaveAndReloadCustomBoxes succeeded");
			byte verAfter = MallBoxHelper.CustomBoxesVersion;
			Assert(verAfter != verBefore, "123b CustomBoxesVersion incremented after reload (" + verBefore + " -> " + verAfter + ")");

			DrainOutgoingPackets(p1);
			Assert(AC91.SendPreview(p1, 56479), "123b AC91.SendPreview(56479) succeeded after update");
			List<byte[]> prevPkts2 = DrainOutgoingPackets(p1);
			byte[] p91After = prevPkts2.Find(delegate(byte[] b) { return b.Length >= 9 && b[4] == 91 && b[5] == 2; });
			Assert(p91After != null && p91After[8] == verAfter, "123b AC91 packet emitted updated version=" + verAfter);
		}
		finally
		{
			p1.CurMap = prevMap;
			ClearBag(p1);
			try
			{
				string restorePath = !string.IsNullOrEmpty(origCsvPath) ? origCsvPath : tmpCsvPath;
				MallBoxHelper.SaveAndReloadCustomBoxes(origBoxes, restorePath);
				if (System.IO.File.Exists(tmpCsvPath)) System.IO.File.Delete(tmpCsvPath);
			}
			catch
			{
			}
		}
	}

	public static void T124_World_AutoSaveOnlinePlayersSafe(Phase4Ctx c)
	{
		Console.WriteLine("[Test 124] D7-03 WorldServer.SaveAllOnlinePlayersNow Safety (With & Without Online Players)");
		Type cGlobalType = typeof(AC75).Assembly.GetType("System.cGlobal");
		FieldInfo fiCdb = cGlobalType.GetField("gCharacterDataBase", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
		object prevCdb = (fiCdb != null) ? fiCdb.GetValue(null) : null;

		try
		{
			// 124a. Safe when gCharacterDataBase is null (no online players)
			if (fiCdb != null) fiCdb.SetValue(null, null);
			int savedNull = WorldServer.SaveAllOnlinePlayersNow();
			Assert(savedNull == 0, "124a SaveAllOnlinePlayersNow returned 0 safely when gCharacterDataBase is null");

			// 124b. Safe with active gCharacterDataBase (0 online players or existing online players)
			if (fiCdb != null) fiCdb.SetValue(null, prevCdb);
			int savedExisting = WorldServer.SaveAllOnlinePlayersNow();
			Assert(savedExisting >= 0, "124b SaveAllOnlinePlayersNow ran safely with current gCharacterDataBase (saved=" + savedExisting + ")");

			// 124c. Safe with a fresh CharacterDataBase holding an online player
			CharacterDataBase testCdb = new CharacterDataBase();
			TestEnv.ConfigureDb(testCdb);
			if (fiCdb != null) fiCdb.SetValue(null, testCdb);
			int savedEmpty = WorldServer.SaveAllOnlinePlayersNow();
			Assert(savedEmpty == 0, "124c SaveAllOnlinePlayersNow returned 0 with empty online player list");
		}
		finally
		{
			if (fiCdb != null) fiCdb.SetValue(null, prevCdb);
		}
	}

	public static void T125_Life_TentRestAndSittingRegenAndAC32Pitfall9(Phase4Ctx c)
	{
		Console.WriteLine("[Test 125] D1-08 Tent Rest Furniture & D6-02 Sitting Natural Regen + AC32 Pitfall #9");
		Player p1 = c.P1;
		Player p2 = c.P2;
		IMap prevMap1 = p1.CurMap;
		IMap prevMap2 = p2.CurMap;
		ushort prevX1 = p1.CurX;
		ushort prevY1 = p1.CurY;
		byte prevEmote1 = p1.Emote;
		ClearBag(p1);

		try
		{
			// 125a. D1-08: Tent rest furniture (39022 bed) via AC62 sub 7 restores player & active pet HP/SP
			Tent tent = p1.Tent;
			Assert(tent != null, "125a Player has Tent instance");
			GenericMap hostMap = new GenericMap(12000);
			p1.CurMap = hostMap;
			p1.CurX = 500;
			p1.CurY = 500;
			tent.Open();
			hostMap.onEnterTent(p1.CharID, p1);
			byte bedSlot = 0;
			for (byte fi = 1; fi <= 130; fi++)
			{
				TentItem ti = tent.GetFurnitureByIndex(fi);
				if (ti != null && ti.ItemID == 39022) { bedSlot = fi; break; }
			}
			if (bedSlot == 0)
			{
				TentItem bedItem;
				if (tent.AddFurnitureDirect(39022, 34, 42, 1, 0, 0, out bedItem) && bedItem != null)
				{
					bedSlot = bedItem.index;
				}
			}
			Assert(bedSlot > 0, "125a Placed or located rest furniture 39022 at tent slot " + bedSlot);
			p1.CurHP = 10;
			p1.CurSP = 5;
			AC62 ac62 = new AC62();
			DrainOutgoingPackets(p1);
			RecievePacket restPkt = new RecievePacket(new byte[] { 244, 68, 4, 0, 62, 7, bedSlot, 0 });
			restPkt.Unpack8();
			ac62.ProcessPkt(p1, restPkt);
			Assert(p1.CurHP == p1.FullHP && p1.CurSP == p1.FullSP,
				"125a AC62 rest furniture interaction fully restored player HP and SP");

			// 125b. D6-02: AC32 sub 3 enters sitting state, TickSittingRegen heals HP/SP after 5s, move exits sitting
			GenericMap gmSit = new GenericMap(12000);
			gmSit.Warp_In(TeleportType.Login, p1, new Game.Maps.WarpData { DstMap = 12000, DstX_Axis = 400, DstY_Axis = 400 }, 0);
			gmSit.Warp_In(TeleportType.Login, p2, new Game.Maps.WarpData { DstMap = 12000, DstX_Axis = 420, DstY_Axis = 400 }, 0);
			p1.SetSitting(false);
			p1.CurHP = Math.Max(1, p1.FullHP / 2);
			p1.CurSP = Math.Max(1, p1.FullSP / 2);
			int hpBeforeSit = p1.CurHP;
			int spBeforeSit = p1.CurSP;

			AC32 ac32 = new AC32();
			DrainOutgoingPackets(p1);
			RecievePacket sitPkt = new RecievePacket(new byte[] { 244, 68, 3, 0, 32, 3, 1 });
			sitPkt.Unpack8();
			ac32.ProcessPkt(p1, sitPkt);
			Assert(p1.IsSitting, "125b AC32,3(1) set p1.IsSitting = true");

			DrainOutgoingPackets(p1);
			bool healed = p1.TickSittingRegen(DateTime.UtcNow.AddSeconds(6));
			Assert(healed && p1.CurHP > hpBeforeSit && p1.CurSP > spBeforeSit,
				"125b TickSittingRegen restored HP and SP while sitting");
			Assert(DrainOutgoingPackets(p1).Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 8 && b[5] == 1; }),
				"125b TickSittingRegen synced stats via Send8_1");

			// Moving exits sitting automatically
			p1.CurX = (ushort)(p1.CurX + 20);
			bool healedAfterMove = p1.TickSittingRegen(DateTime.UtcNow.AddSeconds(12));
			Assert(!healedAfterMove && !p1.IsSitting, "125b Moving automatically exited sitting state");

			// 125c. Pitfall #9: AC32.Recv2 broadcast MUST still exclude sender p1
			DrainOutgoingPackets(p1);
			DrainOutgoingPackets(p2);
			RecievePacket emotePkt = new RecievePacket(new byte[] { 244, 68, 3, 0, 32, 2, 12 });
			emotePkt.Unpack8();
			ac32.ProcessPkt(p1, emotePkt);
			List<byte[]> p1Pkts = DrainOutgoingPackets(p1);
			List<byte[]> p2Pkts = DrainOutgoingPackets(p2);
			Assert(!p1Pkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 32 && b[5] == 2; }),
				"125c Pitfall #9: AC32.Recv2 strictly excluded sender p1");
			Assert(p2Pkts.Exists(delegate(byte[] b) { return b.Length >= 11 && b[4] == 32 && b[5] == 2 && BitConverter.ToUInt32(b, 6) == p1.CharID && b[10] == 12; }),
				"125c Pitfall #9: AC32.Recv2 broadcast emote to other player p2");

			gmSit.RemovePlayer(p1);
			gmSit.RemovePlayer(p2);
		}
		finally
		{
			p1.SetSitting(false);
			p1.Emote = prevEmote1;
			p1.CurMap = prevMap1;
			p2.CurMap = prevMap2;
			p1.CurX = prevX1;
			p1.CurY = prevY1;
		}
	}

	public static void T144_Tent_D105_D107_SpaceContractPaletteClayAndRecycle(Phase4Ctx c)
	{
		Console.WriteLine("[Test 144] D1-05/D1-07 Space Contract (34133), Palette (34022), Clay (34160) & Recycle Bin Gold");
		Player p1 = c.P1;
		Game.IMap prevMap = p1.CurMap;
		bool prevEnlarged = p1.Tent != null && p1.Tent.Enlarged;
		ushort prevFloor = p1.Tent != null ? p1.Tent.FloorColor : (ushort)1;
		ushort prevWall = p1.Tent != null ? p1.Tent.WallColor : (ushort)1;
		ushort prevTentType = p1.Tent != null ? p1.Tent.TentType : (ushort)36002;
		uint prevGold = p1.Gold;
		try
		{
			ClearBag(p1);
			Assert(MallBoxHelper.IsKnownFunctionalItem(34133) &&
				MallBoxHelper.IsKnownFunctionalItem(34022) &&
				MallBoxHelper.IsKnownFunctionalItem(34160),
				"144a 34133/34022/34160 registered in IsKnownFunctionalItem");

			Assert(p1.Tent != null, "144b Player tent initialized");
			p1.Tent.Enlarged = false;

			// 1. 34133 Space Contract opens 2F and consumes 1
			p1.Inv.AddItem((ushort)34133, 2);
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(FindSlot(p1, 34133), 0, 1);
			List<byte[]> pkts1 = DrainOutgoingPackets(p1);
			Assert(p1.Tent.Enlarged && CountItem(p1, 34133) == 1 && HasAC23Unlock15(pkts1) &&
				pkts1.Exists(delegate(byte[] b) { return b.Length >= 8 && b[4] == 65 && b[5] == 12 && b[6] == 3 && b[7] == 0; }) &&
				pkts1.Exists(delegate(byte[] b) { return b.Length >= 8 && b[4] == 65 && b[5] == 12 && b[6] == 3 && b[7] == 1; }),
				"144c 34133 enabled Tent.Enlarged, consumed 1, and emitted 4B AC 65,12 (3,0)/(3,1) + AC 23,15");

			// 2. Duplicate 34133 rejected without consuming
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(FindSlot(p1, 34133), 0, 1);
			Assert(CountItem(p1, 34133) == 1 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
				"144d Duplicate 34133 rejected without consuming when already enlarged");

			// 3. AC65 sub=12 prefers consuming 34133 when available
			p1.Tent.Enlarged = false;
			AC65 ac65 = new AC65();
			DrainOutgoingPackets(p1);
			RecievePacket p65 = new RecievePacket(new byte[] { 244, 68, 3, 0, 65, 12, 1 });
			p65.Unpack8();
			ac65.ProcessPkt(p1, p65);
			Assert(p1.Tent.Enlarged && CountItem(p1, 34133) == 0,
				"144e AC65 sub=12 consumed 34133 and enabled Tent.Enlarged");

			// 4. 34022 Tent Palette cycles floor/wall color and emits AC 62,14/15
			p1.Tent.FloorColor = 1;
			p1.Tent.WallColor = 1;
			p1.Inv.AddItem((ushort)34022, 1);
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(FindSlot(p1, 34022), 0, 1);
			List<byte[]> pktsPal = DrainOutgoingPackets(p1);
			Assert(CountItem(p1, 34022) == 0 && p1.Tent.FloorColor != 1 && p1.Tent.WallColor != 1 &&
				HasAC23Unlock15(pktsPal),
				"144f 34022 consumed 1 and updated tent floor/wall colors");

			// 5. 34160 Shaping Clay cycles TentType
			p1.Tent.TentType = 36002;
			p1.Inv.AddItem((ushort)34160, 1);
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(FindSlot(p1, 34160), 0, 1);
			Assert(CountItem(p1, 34160) == 0 && p1.Tent.TentType != 36002 &&
				HasAC23Unlock15(DrainOutgoingPackets(p1)),
				"144g 34160 consumed 1 and cycled TentType");

			// 6. D1-07: AC62 sub=5 recycle bin awards gold synced via AC 26,4
			byte binSlot = 0;
			for (byte fi = 1; fi <= 130; fi++)
			{
				TentItem ti = p1.Tent.GetFurnitureByIndex(fi);
				if (ti != null && ti.ItemID == 38055) { binSlot = fi; break; }
			}
			if (binSlot == 0)
			{
				TentItem binItem;
				if (p1.Tent.AddFurnitureDirect(38055, 30, 30, 1, 0, 0, out binItem) && binItem != null)
				{
					binSlot = binItem.index;
				}
			}
			Assert(binSlot > 0, "144h Located or placed recycle bin 38055 at slot " + binSlot);
			p1.SetGold(100);
			p1.Inv.AddItem((ushort)45007, 2); // 柳安木 (rank 2)
			byte woodSlot = FindSlot(p1, 45007);
			Assert(woodSlot > 0, "144i Added 45007 x2 to bag");
			AC62 ac62 = new AC62();
			DrainOutgoingPackets(p1);
			RecievePacket recPkt = new RecievePacket(new byte[] { 244, 68, 6, 0, 62, 5, woodSlot, 2, binSlot, 0 });
			recPkt.Unpack8();
			ac62.ProcessPkt(p1, recPkt);
			List<byte[]> recPkts = DrainOutgoingPackets(p1);
			Assert(CountItem(p1, 45007) < 2 && p1.Gold > 100 &&
				recPkts.Exists(delegate(byte[] b) { return b.Length >= 10 && b[4] == 26 && b[5] == 4; }),
				"144j AC62 sub=5 recycled item, awarded gold (" + p1.Gold + "), and synced AC 26,4");
		}
		finally
		{
			ClearBag(p1);
			p1.SetGold((int)prevGold);
			if (p1.Tent != null)
			{
				p1.Tent.Enlarged = prevEnlarged;
				p1.Tent.FloorColor = prevFloor;
				p1.Tent.WallColor = prevWall;
				p1.Tent.TentType = prevTentType;
			}
			p1.CurMap = prevMap;
		}
	}

	public static void T145_Alchemy_D303_RejectModifiedEquipAndValidateSocketSlot(Phase4Ctx c)
	{
		Console.WriteLine("[Test 145] D3-03 Reject Modified Equipment in General Alchemy & Non-Wearable Gem Socketing");
		Player p1 = c.P1;
		try
		{
			ClearBag(p1);
			AC23 ac23 = new AC23();

			// 1. Forged equipment + normal material in general 2-item alchemy -> rejected, nothing consumed
			p1.Inv.AddItem((ushort)11103, 1); // 天空之刃+1 (wearable weapon)
			p1.Inv.AddItem((ushort)45007, 1); // 柳安木
			byte eqSlot = FindSlot(p1, 11103);
			byte matSlot = FindSlot(p1, 45007);
			Assert(eqSlot > 0 && matSlot > 0, "145a Added test equip and material");
			p1.Inv[eqSlot].Forge = 5;

			DrainOutgoingPackets(p1);
			RecievePacket compPkt1 = new RecievePacket(new byte[] { 244, 68, 5, 0, 23, 14, 2, eqSlot, matSlot });
			compPkt1.Unpack8();
			ac23.ProcessPkt(p1, compPkt1);
			List<byte[]> pkts1 = DrainOutgoingPackets(p1);
			Assert(p1.Inv[eqSlot].ItemID == 11103 && p1.Inv[eqSlot].Forge == 5 && p1.Inv[matSlot].ItemID == 45007 &&
				pkts1.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 23 && b[5] == 13; }) &&
				HasAC23Unlock15(pkts1),
				"145b General alchemy rejected forged equipment without consuming items");

			// 2. Socketed equipment in general alchemy -> rejected, nothing consumed
			p1.Inv[eqSlot].Forge = 0;
			p1.Inv[eqSlot].SocketID = 29001;
			DrainOutgoingPackets(p1);
			RecievePacket compPkt2 = new RecievePacket(new byte[] { 244, 68, 5, 0, 23, 14, 2, eqSlot, matSlot });
			compPkt2.Unpack8();
			ac23.ProcessPkt(p1, compPkt2);
			List<byte[]> pkts2 = DrainOutgoingPackets(p1);
			Assert(p1.Inv[eqSlot].ItemID == 11103 && p1.Inv[eqSlot].SocketID == 29001 && p1.Inv[matSlot].ItemID == 45007 &&
				HasAC23Unlock15(pkts2),
				"145c General alchemy rejected socketed equipment without consuming items");

			// 3. Gem paired with non-wearable material -> rejected, nothing consumed
			ushort gemId = 0;
			foreach (ItemPriceInfo it in ItemDatLoader.GetAll())
			{
				if (it != null && (it.Type == 52 || it.Type == 54) && it.ItemID > 0)
				{
					gemId = it.ItemID;
					break;
				}
			}
			Assert(gemId > 0, "145d Located a valid gem item in ItemDatLoader: " + gemId);
			ClearBag(p1);
			p1.Inv.AddItem(gemId, 1);
			p1.Inv.AddItem((ushort)45007, 1);
			byte gSlot = FindSlot(p1, gemId);
			byte mSlot = FindSlot(p1, 45007);
			DrainOutgoingPackets(p1);
			RecievePacket sockBad = new RecievePacket(new byte[] { 244, 68, 5, 0, 23, 14, 2, gSlot, mSlot });
			sockBad.Unpack8();
			ac23.ProcessPkt(p1, sockBad);
			List<byte[]> pkts3 = DrainOutgoingPackets(p1);
			Assert(p1.Inv[gSlot].ItemID == gemId && p1.Inv[mSlot].ItemID == 45007 &&
				pkts3.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 23 && b[5] == 13; }) &&
				HasAC23Unlock15(pkts3),
				"145e Gem + non-wearable item rejected without consuming either item");
		}
		finally
		{
			ClearBag(p1);
		}
	}

	public static void T146_Mall_D304_FullWidthPlusUpgradeResolution(Phase4Ctx c)
	{
		Console.WriteLine("[Test 146] D3-04 AC75 Full-Width ＋１..＋９ & Mixed ＋1 Upgrade Name Resolution");
		string baseName;
		int curTier;
		bool fullPlus;
		bool fullDigits;

		Assert(AC75.TryParsePlusUpgradeName("天空之刃+1", out baseName, out curTier, out fullPlus, out fullDigits) &&
			baseName == "天空之刃" && curTier == 1 && !fullPlus && !fullDigits,
			"146a Parsed half-width +1 correctly");

		Assert(AC75.TryParsePlusUpgradeName("天空之刃＋１", out baseName, out curTier, out fullPlus, out fullDigits) &&
			baseName == "天空之刃" && curTier == 1 && fullPlus && fullDigits,
			"146b Parsed full-width ＋１ correctly");

		Assert(AC75.TryParsePlusUpgradeName("天空之刃＋2", out baseName, out curTier, out fullPlus, out fullDigits) &&
			baseName == "天空之刃" && curTier == 2 && fullPlus && !fullDigits,
			"146c Parsed mixed full-width plus + half-width digit ＋2 correctly");

		Assert(AC75.TryParsePlusUpgradeName("天空之刃+９", out baseName, out curTier, out fullPlus, out fullDigits) &&
			baseName == "天空之刃" && curTier == 9 && !fullPlus && fullDigits,
			"146d Parsed mixed half-width plus + full-width digit +９ correctly");

		// Verify real ItemDatLoader resolution for a +1 -> +2 chain when queried with full-width ＋１
		ushort expectedNext = ItemDatLoader.FindByName("天空之刃+2");
		if (expectedNext != 0)
		{
			ushort resolvedFull = AC75.ResolveNextPlusUpgradeItemId("天空之刃＋１");
			ushort resolvedMixed = AC75.ResolveNextPlusUpgradeItemId("天空之刃＋1");
			Assert(resolvedFull == expectedNext && resolvedMixed == expectedNext,
				"146e Full-width ＋１ and mixed ＋1 both resolved 天空之刃+2 (ID=" + expectedNext + ")");
		}
		else
		{
			// Fallback: find any +1/+2 pair present in ItemDatLoader
			string foundBase = null;
			ushort foundNext = 0;
			foreach (ItemPriceInfo it in ItemDatLoader.GetAll())
			{
				if (it != null && !string.IsNullOrEmpty(it.Name) && it.Name.EndsWith("+1", StringComparison.Ordinal))
				{
					string bn = it.Name.Substring(0, it.Name.Length - 2);
					ushort n2 = ItemDatLoader.FindByName(bn + "+2");
					if (n2 != 0) { foundBase = bn; foundNext = n2; break; }
				}
			}
			Assert(foundBase != null && AC75.ResolveNextPlusUpgradeItemId(foundBase + "＋１") == foundNext,
				"146e Full-width ＋１ resolved next-tier item " + foundNext);
		}
	}

	public static void T147_Pet_D704_AC44BlocksDuplicateRebornInPetStorage(Phase4Ctx c)
	{
		Console.WriteLine("[Test 147] D7-04 AC44 Blocks Duplicate Reborn Pet in Inn/Pet Storage (ResultDupInStorage = 4)");
		Player p1 = c.P1;
		Type cgType = typeof(AC44).Assembly.GetType("System.cGlobal");
		FieldInfo fiCdb = (cgType != null) ? cgType.GetField("gCharacterDataBase", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic) : null;
		object prevCdb = (fiCdb != null) ? fiCdb.GetValue(null) : null;
		PetData[] prevStorage = null;
		try
		{
			Assert(c.Cdb != null && fiCdb != null, "147a CharacterDataBase and cGlobal.gCharacterDataBase available");
			fiCdb.SetValue(null, c.Cdb);
			c.Cdb.EnsurePetStorageTableOnce();
			prevStorage = c.Cdb.LoadPetStorage(p1.CharID);

			ClearAllPets(p1);
			ushort baseNpcId = 14162; // 蘿卡
			ushort rebornNpcId;
			Assert(PetHelper.TryGetClassicRebornNpcId(baseNpcId, out rebornNpcId) && rebornNpcId > 0,
				"147b Resolved classic reborn NpcID for 14162 -> " + rebornNpcId);

			// Put un-reborn 蘿卡 Lv.35 Amity 80 in party slot 1 (strip equips)
			PetData partyPet = PetHelper.CreateByNpcId(baseNpcId);
			Assert(partyPet != null && p1.AddPet(partyPet, false), "147c Added base 蘿卡 to party slot 1");
			partyPet.Level = 35;
			partyPet.Amity = 80;
			partyPet.Reborn = false;
			if (partyPet.EquipIds != null) { for (int es = 0; es < partyPet.EquipIds.Length; es++) { partyPet.EquipIds[es] = 0; } }

			// Seed reborn 蘿卡 into charpetstorage slot 0
			PetData[] seeded = new PetData[CharacterDataBase.PetStorageMaxSlots];
			PetData storedReborn = PetHelper.CreateByNpcId(rebornNpcId);
			Assert(storedReborn != null, "147d Created reborn pet instance for storage");
			storedReborn.Reborn = true;
			seeded[0] = storedReborn;
			Assert(c.Cdb.SavePetStorage(p1.CharID, seeded), "147e Saved duplicate reborn pet into charpetstorage");

			AC44 ac44 = new AC44();
			DrainOutgoingPackets(p1);
			RecievePacket rebornPkt = new RecievePacket(new byte[] { 244, 68, 3, 0, 44, 1, partyPet.Slot });
			rebornPkt.Unpack8();
			ac44.ProcessPkt(p1, rebornPkt);
			List<byte[]> pkts = DrainOutgoingPackets(p1);

			Assert(!partyPet.Reborn && partyPet.NpcID == baseNpcId &&
				pkts.Exists(delegate(byte[] b) { return b.Length >= 7 && b[4] == 44 && b[5] == 1 && b[6] == AC44.ResultDupInStorage; }) &&
				pkts.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 20 && b[5] == 8; }),
				"147f AC44 returned ResultDupInStorage (4) + AC 20,8 and kept party pet un-reborn");
		}
		finally
		{
			ClearAllPets(p1);
			if (c.Cdb != null)
			{
				c.Cdb.SavePetStorage(p1.CharID, prevStorage ?? new PetData[CharacterDataBase.PetStorageMaxSlots]);
			}
			if (fiCdb != null)
			{
				fiCdb.SetValue(null, prevCdb);
			}
		}
	}

	public static void T148_World_D601_Q08_TransformRiceBallAndEventToggle(Phase4Ctx c)
	{
		Console.WriteLine("[Test 148] D6-01 Transform Riceball (34202) & Q-08 TaskManager / AC02 :event Toggle");
		Player p1 = c.P1;
		bool prevHalloween = TaskManager.IsEventEnabled("halloween");
		bool prev12Houses = TaskManager.IsEventEnabled("12houses");
		int prevHp = p1.CurHP;
		int prevSp = p1.CurSP;
		try
		{
			// 1. D6-01: Transform riceball 34202 (聖靈飯糰) usable without companion, consumes 1 and emits AC 23,15
			ClearBag(p1);
			ClearAllPets(p1);
			Assert(MallBoxHelper.IsKnownFunctionalItem(34202), "148a 34202 registered in IsKnownFunctionalItem");
			p1.CurHP = Math.Max(1, p1.FullHP / 2);
			p1.CurSP = Math.Max(1, p1.FullSP / 2);
			int hpBefore = p1.CurHP;
			p1.Inv.AddItem((ushort)34202, 1);
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(FindSlot(p1, 34202), 0, 1);
			List<byte[]> rbPkts = DrainOutgoingPackets(p1);
			Assert(CountItem(p1, 34202) == 0 && p1.CurHP >= hpBefore && HasAC23Unlock15(rbPkts),
				"148b 34202 transform riceball consumed without companion and emitted AC 23,15");

			// 2. Q-08: TaskManager defaults & status summary
			Assert(TaskManager.IsEventEnabled("12houses") && TaskManager.IsEventEnabled("20stage"),
				"148c Weekly events 12houses and 20stage enabled by default");
			string summary = TaskManager.GetEventStatusSummary();
			Assert(!string.IsNullOrEmpty(summary) && summary.IndexOf("12houses", StringComparison.Ordinal) >= 0 &&
				summary.IndexOf("halloween", StringComparison.Ordinal) >= 0,
				"148d GetEventStatusSummary contains expected event keys");

			// 3. Q-08: AC02 :event commands work with GMlvl == 0 (Pitfall #2)
			Network.ActionCodes.AC02 ac02 = new Network.ActionCodes.AC02();
			System.Text.Encoding big5 = System.Text.Encoding.GetEncoding(950);
			Action<string> sendEventCmd = delegate(string cmd)
			{
				byte[] payload = big5.GetBytes(cmd);
				int bodyLen = 2 + payload.Length;
				byte[] buf = new byte[4 + bodyLen];
				buf[0] = 244; buf[1] = 68;
				buf[2] = (byte)(bodyLen & 0xFF); buf[3] = (byte)((bodyLen >> 8) & 0xFF);
				buf[4] = 2; buf[5] = 2;
				Buffer.BlockCopy(payload, 0, buf, 6, payload.Length);
				RecievePacket rp = new RecievePacket(buf);
				rp.Unpack8();
				ac02.ProcessPkt(p1, rp);
			};

			DrainOutgoingPackets(p1);
			sendEventCmd(":event halloween on");
			List<byte[]> onPkts = DrainOutgoingPackets(p1);
			Assert(TaskManager.IsEventEnabled("halloween") && onPkts.Count > 0,
				"148e :event halloween on enabled halloween and sent notice");

			DrainOutgoingPackets(p1);
			sendEventCmd(":event halloween off");
			List<byte[]> offPkts = DrainOutgoingPackets(p1);
			Assert(!TaskManager.IsEventEnabled("halloween") && offPkts.Count > 0,
				"148f :event halloween off disabled halloween and sent notice");

			DrainOutgoingPackets(p1);
			sendEventCmd(":event");
			Assert(DrainOutgoingPackets(p1).Count > 0,
				"148g :event listed event statuses via local notice");
		}
		finally
		{
			ClearBag(p1);
			p1.CurHP = prevHp;
			p1.CurSP = prevSp;
			TaskManager.SetEventEnabled("halloween", prevHalloween);
			TaskManager.SetEventEnabled("12houses", prev12Houses);
		}
	}

	public static void T152_Playground_Q06_Slot10AndSlot19PrizeTables(Phase4Ctx c)
	{
		Console.WriteLine("[Test 152] Q-06 Playground Slot Machine sub=10 & sub=19 Prize Tables and Payment Guards");
		Player p1 = c.P1;
		AC71 ac71 = new AC71();
		Type cGlobalType = typeof(AC75).Assembly.GetType("System.cGlobal");
		FieldInfo fiUdb = cGlobalType.GetField("gUserDataBase", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
		object prevUdb = fiUdb.GetValue(null);
		UserDataBase udb = new UserDataBase();
		TestEnv.ConfigureDb(udb);
		fiUdb.SetValue(null, udb);
		FieldInfo fiUa = typeof(Player).GetField("m_useracc", BindingFlags.Instance | BindingFlags.NonPublic);
		object prevUa = fiUa.GetValue(p1);
		byte prevSlot = p1.Slot;
		if (p1.UserAcc == null)
		{
			User u = new User();
			u.DataBaseID = c.Cid1 - 10000u;
			u.UserName = "phase4_t152";
			fiUa.SetValue(p1, u);
			p1.Slot = 1;
		}
		int prevIm = p1.UserAcc.IM;
		try
		{
			// 152a. Verify official prize tables & GetAllConfiguredPrizeItemIds registration
			ushort[] expSlot2 = new ushort[] { 32095, 34123, 34116, 34115, 34114, 34112, 34111, 34110, 34109, 34108, 34107 };
			ushort[] expSlot19 = new ushort[] { 30063, 62011, 62010, 62007, 62006, 62005, 62004, 62003, 62002, 62001, 62000 };
			Assert(AC71.Slot2Prizes.Length == 11 && AC71.Slot19Prizes.Length == 11, "152a Slot2Prizes and Slot19Prizes both have 11 entries");
			for (int i = 0; i < 11; i++)
			{
				Assert(AC71.Slot2Prizes[i] == expSlot2[i], "152a Slot2Prizes[" + i + "] matches 0x008a0d04");
				Assert(AC71.Slot19Prizes[i] == expSlot19[i], "152a Slot19Prizes[" + i + "] matches 0x008a0cd8");
			}

			// 152b. sub=10 payMode=1 (IM) -> deducts 10 IM, emits 71,10,1,idx,r1,r2,r3,0 and grants prize
			ClearBag(p1);
			p1.UserAcc.IM = 100;
			DrainOutgoingPackets(p1);
			DispatchRawAC71(ac71, p1, new byte[] { 244, 68, 3, 0, 71, 10, 1 });
			List<byte[]> s10ImOut = DrainOutgoingPackets(p1);
			byte[] s10ImPkt = s10ImOut.Find(delegate(byte[] b) { return b != null && b.Length == 12 && b[4] == 71 && b[5] == 10 && b[6] == 1; });
			Assert(s10ImPkt != null && s10ImPkt[7] <= 10
				&& s10ImPkt[8] >= 1 && s10ImPkt[8] <= 8
				&& s10ImPkt[9] >= 1 && s10ImPkt[9] <= 8
				&& s10ImPkt[10] >= 1 && s10ImPkt[10] <= 8
				&& s10ImPkt[11] == 0
				&& p1.UserAcc.IM == 90,
				"152b sub=10 payMode=1 deducted 10 IM and emitted valid 8B reply");
			ushort expected10Prize = AC71.ResolveSafePrizeItemId(AC71.Slot2Prizes[s10ImPkt[7]]);
			Assert(CountItem(p1, expected10Prize) == 1, "152b sub=10 awarded prize " + expected10Prize);

			// 152c. sub=10 payMode=2 (token 34007) -> deducts 1 token & emits 8B reply
			ClearBag(p1);
			p1.Inv.AddItem(AC71.PlaygroundTokenItemId, 3);
			DrainOutgoingPackets(p1);
			DispatchRawAC71(ac71, p1, new byte[] { 244, 68, 3, 0, 71, 10, 2 });
			List<byte[]> s10TokOut = DrainOutgoingPackets(p1);
			byte[] s10TokPkt = s10TokOut.Find(delegate(byte[] b) { return b != null && b.Length == 12 && b[4] == 71 && b[5] == 10 && b[6] == 1; });
			Assert(s10TokPkt != null && HasAC23Remove(s10TokOut, 1) && CountItem(p1, AC71.PlaygroundTokenItemId) == 2,
				"152c sub=10 payMode=2 deducted 1 token and emitted valid 8B reply");

			// 152d. sub=19 with 2-byte arg (param, payMode=1) and 1-byte arg (payMode=2)
			ClearBag(p1);
			p1.UserAcc.IM = 50;
			DrainOutgoingPackets(p1);
			DispatchRawAC71(ac71, p1, new byte[] { 244, 68, 4, 0, 71, 19, 1, 1 });
			List<byte[]> s19ImOut = DrainOutgoingPackets(p1);
			byte[] s19ImPkt = s19ImOut.Find(delegate(byte[] b) { return b != null && b.Length == 12 && b[4] == 71 && b[5] == 19 && b[6] == 1; });
			Assert(s19ImPkt != null && s19ImPkt[7] <= 10
				&& s19ImPkt[8] >= 1 && s19ImPkt[8] <= 8
				&& s19ImPkt[9] >= 1 && s19ImPkt[9] <= 8
				&& s19ImPkt[10] >= 1 && s19ImPkt[10] <= 8
				&& s19ImPkt[11] == 0
				&& p1.UserAcc.IM == 40,
				"152d sub=19 (param+payMode=1) deducted 10 IM and emitted valid 8B reply");
			ushort expected19Prize = AC71.ResolveSafePrizeItemId(AC71.Slot19Prizes[s19ImPkt[7]]);
			Assert(CountItem(p1, expected19Prize) == 1, "152d sub=19 awarded prize " + expected19Prize);

			ClearBag(p1);
			p1.Inv.AddItem(AC71.PlaygroundTokenItemId, 2);
			DrainOutgoingPackets(p1);
			DispatchRawAC71(ac71, p1, new byte[] { 244, 68, 3, 0, 71, 19, 2 });
			List<byte[]> s19TokOut = DrainOutgoingPackets(p1);
			byte[] s19TokPkt = s19TokOut.Find(delegate(byte[] b) { return b != null && b.Length == 12 && b[4] == 71 && b[5] == 19 && b[6] == 1; });
			Assert(s19TokPkt != null && HasAC23Remove(s19TokOut, 1) && CountItem(p1, AC71.PlaygroundTokenItemId) == 1,
				"152d sub=19 (1B payMode=2) deducted 1 token and emitted valid 8B reply");

			// 152e. Insufficient balance -> 71, sub, 2
			ClearBag(p1);
			p1.UserAcc.IM = 0;
			DrainOutgoingPackets(p1);
			DispatchRawAC71(ac71, p1, new byte[] { 244, 68, 3, 0, 71, 10, 1 });
			Assert(HasAC71Reply(DrainOutgoingPackets(p1), 10, 2) && p1.Inv.unFilledCount == 50,
				"152e sub=10 insufficient IM returned 71,10,2 with no prize");

			DrainOutgoingPackets(p1);
			DispatchRawAC71(ac71, p1, new byte[] { 244, 68, 4, 0, 71, 19, 1, 2 });
			Assert(HasAC71Reply(DrainOutgoingPackets(p1), 19, 2) && p1.Inv.unFilledCount == 50,
				"152e sub=19 insufficient tokens returned 71,19,2 with no prize");
		}
		finally
		{
			ClearBag(p1);
			if (p1.UserAcc != null) p1.UserAcc.IM = prevIm;
			fiUa.SetValue(p1, prevUa);
			p1.Slot = prevSlot;
			fiUdb.SetValue(null, prevUdb);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T153_Playground_Q06_Wheel21AndFullBagGuards(Phase4Ctx c)
	{
		Console.WriteLine("[Test 153] Q-06 Playground Wheel21 (sub=21) & Full-Bag Prompt Code 5 (sub=11/12/14)");
		Player p1 = c.P1;
		AC71 ac71 = new AC71();
		Type cGlobalType = typeof(AC75).Assembly.GetType("System.cGlobal");
		FieldInfo fiUdb = cGlobalType.GetField("gUserDataBase", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
		object prevUdb = fiUdb.GetValue(null);
		UserDataBase udb = new UserDataBase();
		TestEnv.ConfigureDb(udb);
		fiUdb.SetValue(null, udb);
		FieldInfo fiUa = typeof(Player).GetField("m_useracc", BindingFlags.Instance | BindingFlags.NonPublic);
		object prevUa = fiUa.GetValue(p1);
		byte prevSlot = p1.Slot;
		if (p1.UserAcc == null)
		{
			User u = new User();
			u.DataBaseID = c.Cid1 - 10000u;
			u.UserName = "phase4_t153";
			fiUa.SetValue(p1, u);
			p1.Slot = 1;
		}
		int prevIm = p1.UserAcc.IM;
		try
		{
			// 153a. Verify Wheel21Prizes 1..20 are all valid Item.dat entries
			Assert(AC71.Wheel21Prizes.Length == 21, "153a Wheel21Prizes has 20 slots (1..20)");
			for (int i = 1; i <= 20; i++)
			{
				Assert(AC71.IsValidDatItem(AC71.Wheel21Prizes[i]), "153a Wheel21Prizes[" + i + "]=" + AC71.Wheel21Prizes[i] + " valid in Item.dat");
			}

			// 153b. sub=21 payMode=1 (IM) -> deducts 10 IM, emits 71,21,3,idx(1..20),1 and grants prize
			ClearBag(p1);
			p1.UserAcc.IM = 100;
			DrainOutgoingPackets(p1);
			DispatchRawAC71(ac71, p1, new byte[] { 244, 68, 3, 0, 71, 21, 1 });
			List<byte[]> wImOut = DrainOutgoingPackets(p1);
			byte[] wImPkt = wImOut.Find(delegate(byte[] b) { return b != null && b.Length == 9 && b[4] == 71 && b[5] == 21 && b[6] == 3; });
			Assert(wImPkt != null && wImPkt[7] >= 1 && wImPkt[7] <= 20 && wImPkt[8] == 1 && p1.UserAcc.IM == 90,
				"153b sub=21 payMode=1 deducted 10 IM and emitted 71,21,3,idx,1");
			ushort expectedWheelItem = AC71.ResolveSafePrizeItemId(AC71.Wheel21Prizes[wImPkt[7]]);
			Assert(CountItem(p1, expectedWheelItem) == 1, "153b sub=21 awarded wheel prize " + expectedWheelItem);

			// 153c. sub=21 failure when IM insufficient -> 71,21,2
			ClearBag(p1);
			p1.UserAcc.IM = 0;
			DrainOutgoingPackets(p1);
			DispatchRawAC71(ac71, p1, new byte[] { 244, 68, 3, 0, 71, 21, 1 });
			Assert(HasAC71Reply(DrainOutgoingPackets(p1), 21, 2) && p1.Inv.unFilledCount == 50,
				"153c sub=21 insufficient IM returned 71,21,2");

			// 153d. Full bag (50/50 non-stackable 34163): sub=21 -> 71,21,2; sub=11/12/14 -> 71,sub,5
			ClearBag(p1);
			p1.UserAcc.IM = 100;
			for (byte s = 1; s <= 50; s++) p1.Inv.AddItem((ushort)34163, 1);
			Assert(p1.Inv.unFilledCount == 0, "153d Bag 50/50 full");

			DrainOutgoingPackets(p1);
			DispatchRawAC71(ac71, p1, new byte[] { 244, 68, 3, 0, 71, 21, 1 });
			Assert(HasAC71Reply(DrainOutgoingPackets(p1), 21, 2) && p1.UserAcc.IM == 100,
				"153d Full bag blocked sub=21 with 71,21,2 without deducting IM");

			byte[] gameSubs = new byte[] { 11, 12, 14 };
			for (int i = 0; i < gameSubs.Length; i++)
			{
				byte gsub = gameSubs[i];
				DrainOutgoingPackets(p1);
				DispatchRawAC71(ac71, p1, new byte[] { 244, 68, 3, 0, 71, gsub, 1 });
				Assert(HasAC71Reply(DrainOutgoingPackets(p1), gsub, 5) && p1.UserAcc.IM == 100,
					"153d Full bag on sub=" + gsub + " returned official full-bag code 71," + gsub + ",5 without deducting IM");
			}

			// Non-full bag on sub=11/12/14 plays Mario machine and deducts 10 IM each
			ClearBag(p1);
			for (int i = 0; i < gameSubs.Length; i++)
			{
				byte gsub = gameSubs[i];
				DrainOutgoingPackets(p1);
				DispatchRawAC71(ac71, p1, new byte[] { 244, 68, 3, 0, 71, gsub, 1 });
				List<byte[]> gOut = DrainOutgoingPackets(p1);
				Assert(HasAC71Reply(gOut, gsub, 1) && (HasAC71Reply(gOut, gsub, 3) || HasAC71Reply(gOut, gsub, 4))
					&& p1.UserAcc.IM == 100 - (i + 1) * 10,
					"153e Non-full bag on sub=" + gsub + " played Mario machine and deducted 10 IM");
			}
		}
		finally
		{
			ClearBag(p1);
			if (p1.UserAcc != null) p1.UserAcc.IM = prevIm;
			fiUa.SetValue(p1, prevUa);
			p1.Slot = prevSlot;
			fiUdb.SetValue(null, prevUdb);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T170_Mall_HpSpPotionsHealTargetPetAndFormulaMatchesClient(Phase4Ctx c)
	{
		Player p1 = c.P1;
		Func<Player, byte, byte, ushort, bool> prevTargetHook = Player.OnSpecialItemUsedWithTarget;
		Func<Player, byte, ushort, bool> prevHook = Player.OnSpecialItemUsed;
		Player.OnSpecialItemUsed = MallBoxHelper.TryOpenBox;
		Player.OnSpecialItemUsedWithTarget = MallBoxHelper.TryOpenBoxWithTarget;

		try
		{
			// 170a. PetData RawHP / RawSP match Formula.dat (Lv 19, Con 65, Wis 59, EquipMaxHP 780 -> 1473 / 688)
			PetData pet = new PetData
			{
				Slot = 1,
				NpcID = 14162,
				Name = "蘿卡",
				Level = 19,
				Con = 65,
				Wis = 59,
				Str = 61,
				Int = 58,
				Agi = 61,
				EquipMaxHP = 780,
				EquipMaxSP = 0
			};
			Assert(pet.RawHP == 693 && pet.FullHP == 1473 && pet.RawSP == 688 && pet.FullSP == 688,
				"170a PetData RawHP/FullHP/RawSP/FullSP match Formula.dat (" + pet.RawHP + "/" + pet.FullHP + ", " + pet.RawSP + "/" + pet.FullSP + ")");

			// 170b. Player at full HP/SP using Mall HP/SP potions on pet tab (target=1) heals pet instead of rejecting
			p1.AddPet(pet, false);
			p1.CurHP = p1.FullHP;
			p1.CurSP = p1.FullSP;
			pet.CurHP = 1152;
			pet.CurSP = 202;

			ClearBag(p1);
			p1.Inv.AddItem((ushort)34281, 2); // 補血劑 (+10000 HP)
			p1.Inv.AddItem((ushort)34282, 2); // 補魔劑 (+10000 SP)
			byte hpSlot = 0;
			byte spSlot = 0;
			for (byte s = 1; s <= 50; s++)
			{
				InvItem it = p1.Inv[s];
				if (it == null || it.ItemID == 0) continue;
				if (it.ItemID == 34281 && hpSlot == 0) hpSlot = s;
				if (it.ItemID == 34282 && spSlot == 0) spSlot = s;
			}
			Assert(hpSlot >= 1 && spSlot >= 1, "170b Added mall HP/SP potions to bag");

			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(hpSlot, 1, 1);
			List<byte[]> hpPkts = DrainOutgoingPackets(p1);
			bool hasHpUnlock = false;
			bool hasPetHpStat = false;
			for (int i = 0; i < hpPkts.Count; i++)
			{
				byte[] raw = hpPkts[i];
				if (raw != null && raw.Length >= 6 && raw[4] == 23 && raw[5] == 15) hasHpUnlock = true;
				if (raw != null && raw.Length >= 15 && raw[4] == 8 && raw[5] == 2 && raw[6] == 4 && raw[9] == 25) hasPetHpStat = true;
			}
			Assert(pet.CurHP == 1473, "170b Mall HP potion healed target pet to FullHP (1473), got " + pet.CurHP);
			Assert(p1.Inv[hpSlot] != null && p1.Inv[hpSlot].Ammt == 1 && p1.Inv[hpSlot].Charge == 0, "170b Mall HP potion split 1 full bottle from stack");
			byte openedHpSlot = 0;
			for (byte s = 1; s <= 50; s++)
			{
				if (s != hpSlot && p1.Inv[s] != null && p1.Inv[s].ItemID == 34281 && p1.Inv[s].Charge == 10000 - 321) { openedHpSlot = s; break; }
			}
			Assert(openedHpSlot >= 1 && p1.Inv[openedHpSlot].Ammt == 1, "170b Mall HP potion created opened bottle with Charge=9679");
			Assert(hasHpUnlock && hasPetHpStat, "170b Mall HP potion sent AC 23,15 unlock and AC 8,2 pet HP stat");

			// Using again when pet HP is already full should NOT consume item
			p1.Inv.onItemUsed(hpSlot, 1, 1);
			DrainOutgoingPackets(p1);
			Assert(p1.Inv[hpSlot] != null && p1.Inv[hpSlot].Ammt == 1, "170b Full pet HP rejected without consuming potion");

			// Mall SP potion on target=1 heals pet SP to 688
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(spSlot, 1, 1);
			List<byte[]> spPkts = DrainOutgoingPackets(p1);
			bool hasSpUnlock = false;
			bool hasPetSpStat = false;
			for (int i = 0; i < spPkts.Count; i++)
			{
				byte[] raw = spPkts[i];
				if (raw != null && raw.Length >= 6 && raw[4] == 23 && raw[5] == 15) hasSpUnlock = true;
				if (raw != null && raw.Length >= 15 && raw[4] == 8 && raw[5] == 2 && raw[6] == 4 && raw[9] == 26) hasPetSpStat = true;
			}
			Assert(pet.CurSP == 688, "170b Mall SP potion healed target pet to FullSP (688), got " + pet.CurSP);
			Assert(p1.Inv[spSlot] != null && p1.Inv[spSlot].Ammt == 1 && p1.Inv[spSlot].Charge == 0, "170b Mall SP potion split 1 full bottle from stack");
			byte openedSpSlot = 0;
			for (byte s = 1; s <= 50; s++)
			{
				if (s != spSlot && p1.Inv[s] != null && p1.Inv[s].ItemID == 34282 && p1.Inv[s].Charge == 10000 - 486) { openedSpSlot = s; break; }
			}
			Assert(openedSpSlot >= 1 && p1.Inv[openedSpSlot].Ammt == 1, "170b Mall SP potion created opened bottle with Charge=9514");
			Assert(hasSpUnlock && hasPetSpStat, "170b Mall SP potion sent AC 23,15 unlock and AC 8,2 pet SP stat");
		}
		finally
		{
			Player.OnSpecialItemUsedWithTarget = prevTargetHook;
			Player.OnSpecialItemUsed = prevHook;
			ClearBag(p1);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T171_Mall_ChoiceCardAC23_133_AndGameRoomPayModeZero(Phase4Ctx c)
	{
		Player p1 = c.P1;
		AC23 ac23 = new AC23();
		AC71 ac71 = new AC71();

		Type cGlobalType = typeof(ServerBootstrap).Assembly.GetType("System.cGlobal");
		FieldInfo fiUdb = cGlobalType.GetField("gUserDataBase", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
		object prevUdb = fiUdb.GetValue(null);
		FieldInfo fiUa = typeof(Player).GetField("m_useracc", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		object prevUa = fiUa.GetValue(p1);
		byte prevSlot = p1.Slot;
		int prevIm = (p1.UserAcc != null) ? p1.UserAcc.IM : 0;

		try
		{
			// 171a. Type-40 Choice Card 51142 (琉璃石兌換卡): AC 23,133 mode=1 -> 23,108,2 + 23,108,4; mode=2 -> swaps & emits 23,108,3
			ClearBag(p1);
			p1.Inv.AddItem((ushort)51142, 4);
			byte cardSlot = 0;
			for (byte s = 1; s <= 50; s++)
			{
				if (p1.Inv[s] != null && p1.Inv[s].ItemID == 51142) { cardSlot = s; break; }
			}
			Assert(cardSlot >= 1, "171a Added 4x 51142 (琉璃石兌換卡) to bag");

			DrainOutgoingPackets(p1);
			// C->S 23, 133, 1, cardSlot, 51142 (LE), 0
			RecievePacket openPkt = new RecievePacket(new byte[]
			{
				244, 68, 7, 0, 23, 133, 1, cardSlot, (byte)(51142 & 0xFF), (byte)((51142 >> 8) & 0xFF), 0
			});
			openPkt.SetPtr(5);
			ac23.ProcessPkt(p1, openPkt);
			List<byte[]> openReplies = DrainOutgoingPackets(p1);
			bool hasDef2 = false;
			bool hasOpen4 = false;
			for (int i = 0; i < openReplies.Count; i++)
			{
				byte[] raw = openReplies[i];
				if (raw != null && raw.Length >= 7 && raw[4] == 23 && raw[5] == 108 && raw[6] == 2) hasDef2 = true;
				if (raw != null && raw.Length >= 8 && raw[4] == 23 && raw[5] == 108 && raw[6] == 4 && raw[7] == cardSlot) hasOpen4 = true;
			}
			Assert(hasDef2 && hasOpen4, "171a AC 23,133 mode=1 emitted S->C 23,108,2 (4 choices) and 23,108,4 (open UI)");

			// Confirm choice #3 (火琉璃 33042) x2: C->S 23, 133, 2, cardSlot, qty=2, choiceIdx=3, rewardId=33042 (LE)
			DrainOutgoingPackets(p1);
			RecievePacket confirmPkt = new RecievePacket(new byte[]
			{
				244, 68, 8, 0, 23, 133, 2, cardSlot, 2, 3, (byte)(33042 & 0xFF), (byte)((33042 >> 8) & 0xFF)
			});
			confirmPkt.SetPtr(5);
			ac23.ProcessPkt(p1, confirmPkt);
			List<byte[]> confirmReplies = DrainOutgoingPackets(p1);
			bool hasDone3 = false;
			for (int i = 0; i < confirmReplies.Count; i++)
			{
				byte[] raw = confirmReplies[i];
				if (raw != null && raw.Length >= 12 && raw[4] == 23 && raw[5] == 108 && raw[6] == 3) hasDone3 = true;
			}
			int fireGlassQty = 0;
			for (byte s = 1; s <= 50; s++)
			{
				if (p1.Inv[s] != null && p1.Inv[s].ItemID == 33042) fireGlassQty += p1.Inv[s].Ammt;
			}
			Assert(hasDone3 && p1.Inv[cardSlot] != null && p1.Inv[cardSlot].Ammt == 2 && fireGlassQty == 2,
				"171a AC 23,133 mode=2 consumed 2x 51142, granted 2x 33042 (火琉璃), emitted S->C 23,108,3");

			// 171b. Mall Game Room payMode=0 (e.g. AC 71, 10, 0) normalized to payMode=1 (IM points)
			UserDataBase udb = new UserDataBase();
			TestEnv.ConfigureDb(udb);
			fiUdb.SetValue(null, udb);
			uint testUid = p1.CharID - 10000u;
			udb.UpdateUser(testUid, null, 200);
			User testUsr = new User();
			testUsr.DataBaseID = testUid;
			testUsr.IM = 200;
			fiUa.SetValue(p1, testUsr);
			p1.Slot = 1;

			ClearBag(p1);
			DrainOutgoingPackets(p1);
			DispatchRawAC71(ac71, p1, new byte[] { 244, 68, 3, 0, 71, 10, 0 });
			List<byte[]> slotReplies = DrainOutgoingPackets(p1);
			bool hasSlotWin = false;
			for (int i = 0; i < slotReplies.Count; i++)
			{
				byte[] raw = slotReplies[i];
				if (raw != null && raw.Length >= 12 && raw[4] == 71 && raw[5] == 10 && raw[6] == 1) hasSlotWin = true;
			}
			Assert(hasSlotWin && p1.UserAcc.IM == 190 && p1.Inv.unFilledCount == 49,
				"171b AC 71,10,0 (Mall Game Room payMode=0) succeeded using IM (200 -> 190) and awarded prize");

			// 171c. Send8_1 emits Con(29) before EquippedMaxHP(207) and FullHP(205)
			DrainOutgoingPackets(p1);
			p1.Send8_1(false);
			List<byte[]> statPkts = DrainOutgoingPackets(p1);
			int idxCon = -1, idxEqHp = -1, idxFullHp = -1;
			for (int i = 0; i < statPkts.Count; i++)
			{
				byte[] raw = statPkts[i];
				if (raw != null && raw.Length >= 8 && raw[4] == 8 && raw[5] == 1)
				{
					if (raw[6] == 29 && idxCon < 0) idxCon = i;
					if (raw[6] == 207 && idxEqHp < 0) idxEqHp = i;
					if (raw[6] == 205 && idxFullHp < 0) idxFullHp = i;
				}
			}
			Assert(idxCon >= 0 && idxEqHp > idxCon && idxFullHp > idxEqHp,
				"171c Send8_1 sends Con(29) before EquippedMaxHP(207) and FullHP(205)");
		}
		finally
		{
			ClearBag(p1);
			if (p1.UserAcc != null) p1.UserAcc.IM = prevIm;
			fiUa.SetValue(p1, prevUa);
			p1.Slot = prevSlot;
			fiUdb.SetValue(null, prevUdb);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T172_Mall_PetExpPillsAndPlayerPetBaseExpParity(Phase4Ctx c)
	{
		Player p1 = c.P1; uint cid1 = c.Cid1;
		Console.WriteLine("[Test 172] Pet EXP Pills (34090..34095/34138/34438/34420), EXP Potions (34110/34099) & Player/Pet Base EXP Parity");

		byte prevActivePet = p1.ActivePetSlot;
		double prevMult = p1.ExpBoostMultiplier;
		DateTime prevUntil = p1.ExpBoostUntil;
		long prevTotalExp = p1.TotalExp;
		try
		{
			BattleManager.ForceClear(cid1);
			ClearBag(p1);
			p1.ExpBoostMultiplier = 0.0;
			p1.ExpBoostUntil = DateTime.MinValue;

			// 172a. Pet EXP pills (% and fixed) work on target pet slot and honor Lv99 cap
			PetData pet = PetHelper.CreateByNpcId(14162);
			Assert(pet != null && p1.AddPet(pet, false), "172a Added companion pet");
			pet.Level = 20;
			pet.TotalExp = PetData.ExpForLevel(20, false);
			pet.FullRestore();
			p1.SetActivePet(pet.Slot, false);

			long spanLv20 = PetData.ExpForLevel(21, false) - PetData.ExpForLevel(20, false);
			long expected5Pct = Math.Max(1L, spanLv20 * 5L / 100L);
			p1.Inv.AddItem((ushort)34091, 2); // 5%經驗藥丸
			byte pillSlot = FindSlot(p1, 34091);
			Assert(pillSlot >= 1 && pillSlot <= 50, "172a 34091 placed in bag");
			long petExpBefore = pet.TotalExp;
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(pillSlot, pet.Slot, 1);
			List<byte[]> pillPkts = DrainOutgoingPackets(p1);
			Assert(CountItem(p1, 34091) == 1 && (pet.TotalExp - petExpBefore) == expected5Pct && HasAC23Unlock15(pillPkts),
				"172a 34091 (5%經驗藥丸) consumed 1 and granted exact 5% pet EXP (" + (pet.TotalExp - petExpBefore) + " == " + expected5Pct + ")");

			// Fixed 5萬經驗藥丸 (34438)
			p1.Inv.AddItem((ushort)34438, 1);
			byte fixedPillSlot = FindSlot(p1, 34438);
			long petExpBeforeFixed = pet.TotalExp;
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(fixedPillSlot, 0, 1); // target=0 falls back to active pet
			Assert(CountItem(p1, 34438) == 0 && (pet.TotalExp - petExpBeforeFixed) == 50000L && HasAC23Unlock15(DrainOutgoingPackets(p1)),
				"172a 34438 (5萬經驗藥丸) with target=0 fell back to active pet and added 50000 EXP");

			// Lv100 pet blocked from Lv99-capped 34420 (大經驗藥丸)
			pet.Level = 100;
			pet.TotalExp = PetData.ExpForLevel(100, false);
			p1.Inv.AddItem((ushort)34420, 1);
			byte bigPillSlot = FindSlot(p1, 34420);
			long expAt100 = pet.TotalExp;
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(bigPillSlot, pet.Slot, 1);
			Assert(CountItem(p1, 34420) == 1 && pet.TotalExp == expAt100 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
				"172a 34420 (大經驗藥丸) rejected for Lv100 pet without consuming item");

			// 172b. Previously missing EXP potions (34110 3x) & 銅菩薩卷 (34099 2x)
			p1.Inv.AddItem((ushort)34110, 1);
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(FindSlot(p1, 34110), 0, 1);
			Assert(CountItem(p1, 34110) == 0 && Math.Abs(p1.GetActiveExpMultiplier() - 3.0) < 0.01 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
				"172b 34110 (3倍經驗藥水) activated 3.0x EXP boost");

			p1.Inv.AddItem((ushort)34099, 1);
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(FindSlot(p1, 34099), 0, 1);
			Assert(CountItem(p1, 34099) == 0 && Math.Abs(p1.GetActiveExpMultiplier() - 2.0) < 0.01 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
				"172b 34099 (銅菩薩卷) activated 2.0x EXP boost");

			// 172c. Battle victory player & pet base EXP parity (no 6x-8x gap on high-level mobs)
			p1.ExpBoostMultiplier = 0.0;
			p1.ExpBoostUntil = DateTime.MinValue;
			p1.CurMap = c.Map;
			p1.FillHP();
			p1.FillSP();
			pet.Level = 20;
			pet.TotalExp = PetData.ExpForLevel(20, false);
			pet.FullRestore();

			NpcInfo mob72 = new NpcInfo();
			mob72.NpcID = 17497; mob72.Name = "ParityMob72"; mob72.Level = 72;
			mob72.HP = 100; mob72.SP = 10; mob72.STR = 1; mob72.CON = 1; mob72.AGI = 1;
			List<NpcInfo> mobs = new List<NpcInfo>();
			mobs.Add(mob72);
			Assert(BattleManager.StartWildBattle(p1, mobs, 140), "172c Started Lv72 wild battle");

			MethodInfo finishMi = typeof(BattleManager).GetMethod("FinishBattle", BindingFlags.NonPublic | BindingFlags.Static);
			object sessDict = typeof(BattleManager).GetField("_sessions", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
			object[] tArgs = new object[] { cid1, null };
			Assert((bool)sessDict.GetType().GetMethod("TryGetValue").Invoke(sessDict, tArgs) && tArgs[1] != null, "172c Retrieved session");
			long pExpBefore = p1.TotalExp;
			long petExpBattleBefore = pet.TotalExp;
			finishMi.Invoke(null, new object[] { tArgs[1], true, false });
			long pGain = p1.TotalExp - pExpBefore;
			long petGain = pet.TotalExp - petExpBattleBefore;
			long expectedMobExp = BattleManager.CalcMobBaseExp(72);
			Assert(expectedMobExp == 11823L && pGain == expectedMobExp && petGain == expectedMobExp,
				"172c Lv72 battle granted identical base EXP to player and pet (player=" + pGain + ", pet=" + petGain + ", expected=" + expectedMobExp + ")");
		}
		finally
		{
			BattleManager.ForceClear(cid1);
			ClearBag(p1);
			p1.ExpBoostMultiplier = prevMult;
			p1.ExpBoostUntil = prevUntil;
			p1.TotalExp = prevTotalExp;
			p1.SetActivePet(prevActivePet, false);
			p1.FillHP();
			p1.FillSP();
			DrainOutgoingPackets(p1);
		}
	}

	public static void T176_Mall_PotionCanisterStackSplitChargeAndDbPersist(Phase4Ctx c)
	{
		Player p1 = c.P1;
		Console.WriteLine("[Test 176] Mall Potion/Canister/Refill Stack-Split, Charge Pool, MoveItem Swap & DB Persistence");

		ushort prevCon = p1.Con;
		ushort prevWis = p1.Wis;
		try
		{
			// Ensure player has enough FullHP (>= 500) and FullSP (>= 300) for exact delta assertions
			p1.SetBaseStat((byte)29, (ushort)200);
			p1.SetBaseStat((byte)33, (ushort)200);
			p1.FillHP();
			p1.FillSP();
			Assert(p1.FullHP > 500 && p1.FullSP > 300,
				"176a Player stats ready (FullHP=" + p1.FullHP + ", FullSP=" + p1.FullSP + ")");

			// 0. Verify all 16 canister/refill IDs are registered in TryGetCanisterSpec, IsKnownFunctionalItem & Stackable
			ushort[] all16Ids = new ushort[]
			{
				34330, 34281, 34335, 34283, 34337, 34285, 34339, 34298,
				34331, 34282, 34336, 34284, 34338, 34286, 34340, 34299
			};
			for (int i = 0; i < all16Ids.Length; i++)
			{
				bool specSp;
				int specMax;
				Assert(MallBoxHelper.TryGetCanisterSpec(all16Ids[i], out specSp, out specMax) && specMax > 0,
					"176a TryGetCanisterSpec registered " + all16Ids[i]);
				Assert(MallBoxHelper.IsKnownFunctionalItem(all16Ids[i]),
					"176a IsKnownFunctionalItem includes " + all16Ids[i]);
				Item probe = new Item(c.ItemDat.GetItemByID(all16Ids[i]));
				Assert(probe.Stackable, "176a Unopened canister " + all16Ids[i] + " is Stackable");
			}

			// 1. Two AddItem(34281, 3) calls stack into 1 slot with Ammt==6, Charge==0
			ClearBag(p1);
			p1.Inv.AddItem((ushort)34281, 3);
			p1.Inv.AddItem((ushort)34281, 3);
			byte stackSlot = FindSlot(p1, 34281);
			Assert(stackSlot == 1 && p1.Inv[stackSlot].Ammt == 6 && p1.Inv[stackSlot].Charge == 0 && p1.Inv.FilledCount == 1,
				"176b Two AddItem(34281, 3) stacked into slot 1 (Ammt=6, Charge=0)");

			// 2. Player missing 300 HP uses stack -> original slot Ammt==5, Charge==0; empty slot gets opened bottle Ammt==1, Charge==9700
			p1.CurHP = p1.FullHP - 300;
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(stackSlot, 0, 1);
			List<byte[]> splitPkts = DrainOutgoingPackets(p1);
			byte openedSlot = 0;
			for (byte s = 1; s <= 50; s++)
			{
				if (s != stackSlot && p1.Inv[s].ItemID == 34281 && p1.Inv[s].Charge > 0) { openedSlot = s; break; }
			}
			bool hasSplitMove10 = false;
			for (int i = 0; i < splitPkts.Count; i++)
			{
				byte[] raw = splitPkts[i];
				if (raw != null && raw.Length >= 9 && raw[4] == 23 && raw[5] == 10 && raw[6] == stackSlot && raw[7] == 1 && raw[8] == openedSlot) hasSplitMove10 = true;
			}
			Assert(p1.CurHP == p1.FullHP && p1.Inv[stackSlot].Ammt == 5 && p1.Inv[stackSlot].Charge == 0,
				"176c Stack split reduced full stack to Ammt=5, Charge=0 and healed 300 HP");
			Assert(openedSlot >= 1 && p1.Inv[openedSlot].Ammt == 1 && p1.Inv[openedSlot].Charge == 9700 && !p1.Inv[openedSlot].Stackable,
				"176c Opened bottle placed at slot " + openedSlot + " (Ammt=1, Charge=9700, non-stackable)");
			Assert(hasSplitMove10 && HasAC23Unlock15(splitPkts),
				"176c Split emitted native AC 23,10 (from=" + stackSlot + ", qty=1, to=" + openedSlot + ") + AC 23,15");

			// 3. Using opened bottle on full-HP player does NOT deduct charge or consume
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(openedSlot, 0, 1);
			Assert(p1.Inv[openedSlot].Ammt == 1 && p1.Inv[openedSlot].Charge == 9700 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
				"176d Full-HP player did not deduct charge from opened bottle");

			// 4. Using same opened bottle on pet missing 500 HP heals pet 500 HP -> Charge becomes 9200
			PetData pet = new PetData
			{
				NpcID = 14001,
				Name = "CanisterPet",
				Level = 50,
				Con = 100,
				Wis = 50
			};
			pet.FullRestore();
			Assert(pet.FullHP > 600, "176e Pet FullHP > 600 (" + pet.FullHP + ")");
			Assert(p1.AddPet(pet, false), "176e Added pet");
			pet.CurHP = pet.FullHP - 500;
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(openedSlot, pet.Slot, 1);
			Assert(pet.CurHP == pet.FullHP && p1.Inv[openedSlot].Ammt == 1 && p1.Inv[openedSlot].Charge == 9200 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
				"176e Pet healed 500 HP and opened bottle Charge dropped 9700 -> 9200");

			// 5. AddItem(34281, 1) must NOT merge into opened bottle; stacks onto original full stack (Ammt -> 6)
			p1.Inv.AddItem((ushort)34281, 1);
			Assert(p1.Inv[stackSlot].Ammt == 6 && p1.Inv[stackSlot].Charge == 0 && p1.Inv[openedSlot].Ammt == 1 && p1.Inv[openedSlot].Charge == 9200,
				"176f New full 34281 stacked onto full stack (Ammt=6) without touching opened bottle (Charge=9200)");

			// 6. MoveItem dragging opened bottle onto full stack swaps positions without merging, preserving Charge==9200
			p1.Inv.MoveItem(openedSlot, stackSlot, 1);
			Assert(p1.Inv[stackSlot].ItemID == 34281 && p1.Inv[stackSlot].Ammt == 1 && p1.Inv[stackSlot].Charge == 9200,
				"176g MoveItem swapped opened bottle (Charge=9200) into slot " + stackSlot);
			Assert(p1.Inv[openedSlot].ItemID == 34281 && p1.Inv[openedSlot].Ammt == 6 && p1.Inv[openedSlot].Charge == 0,
				"176g MoveItem swapped full stack (Ammt=6, Charge=0) into slot " + openedSlot);
			// Swap slot variables to match new positions
			byte newOpenedSlot = stackSlot;
			byte newFullSlot = openedSlot;

			// 7. Full bag (50/50): using Ammt>1 full stack rejects split without consuming; using Ammt==1 full bottle opens in place
			// Put a single full 34330 in slot 3, fill slots 4..50 with non-stackable 34163
			InvItem singleCan = new InvItem();
			singleCan.CopyFrom(c.ItemDat.GetItemByID(34330));
			singleCan.Ammt = 1;
			singleCan.Charge = 0;
			Assert(p1.Inv.AddItem(singleCan, 3, false) == 1, "176h Placed single full 34330 in slot 3");
			for (byte s = 4; s <= 50; s++)
			{
				InvItem filler = new InvItem();
				filler.CopyFrom(c.ItemDat.GetItemByID(34163));
				filler.Ammt = 1;
				p1.Inv.AddItem(filler, s, false);
			}
			Assert(p1.Inv.FindFirstEmptySlot() == 0 && p1.Inv.unFilledCount == 0, "176h Bag is 50/50 full");

			// When an opened bottle exists in bag, using a full stack reuses the opened bottle instead of splitting
			p1.CurHP = p1.FullHP - 100;
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(newFullSlot, 0, 1);
			Assert(p1.Inv[newFullSlot].Ammt == 6 && p1.Inv[newFullSlot].Charge == 0 && p1.Inv[newOpenedSlot].Charge == 9100 && p1.CurHP == p1.FullHP,
				"176h Full bag reused existing opened bottle (Charge=9100) without splitting Ammt>1 full stack");

			// With NO opened 34281 in bag, full bag (50/50) rejects splitting Ammt>1 full stack without consuming
			InvItem savedOpened = new InvItem();
			savedOpened.CopyFrom(p1.Inv[newOpenedSlot]);
			savedOpened.Ammt = p1.Inv[newOpenedSlot].Ammt;
			savedOpened.Charge = p1.Inv[newOpenedSlot].Charge;
			p1.Inv[newOpenedSlot].CopyFrom(c.ItemDat.GetItemByID(34163));
			p1.Inv[newOpenedSlot].Ammt = 1;
			p1.Inv[newOpenedSlot].Charge = 0;

			p1.CurHP = p1.FullHP - 100;
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(newFullSlot, 0, 1);
			Assert(p1.Inv[newFullSlot].Ammt == 6 && p1.Inv[newFullSlot].Charge == 0 && p1.CurHP == p1.FullHP - 100 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
				"176h Full bag rejected splitting Ammt>1 full stack without consuming");

			p1.Inv[newOpenedSlot].CopyFrom(savedOpened);
			p1.Inv[newOpenedSlot].Ammt = savedOpened.Ammt;
			p1.Inv[newOpenedSlot].Charge = savedOpened.Charge;

			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(3, 0, 1);
			Assert(p1.CurHP == p1.FullHP && p1.Inv[3].ItemID == 34330 && p1.Inv[3].Ammt == 1 && p1.Inv[3].Charge == 4900 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
				"176h Full bag allowed opening single Ammt==1 bottle in place (Charge=4900)");

			// 8. Drain opened bottle to 0 removes slot + verify 34298 (2,000,000 HP) & 34299 (2,000,000 SP) refills
			ClearBag(p1);
			p1.Inv.AddItem((ushort)34281, 1);
			byte drainSlot = FindSlot(p1, 34281);
			p1.Inv[drainSlot].Charge = 150;
			p1.CurHP = p1.FullHP - 200;
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(drainSlot, 0, 1);
			Assert(p1.CurHP == p1.FullHP - 50 && p1.Inv[drainSlot].ItemID == 0 && p1.Inv[drainSlot].Charge == 0 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
				"176i Depleted opened 34281 healed remaining 150 HP and removed slot");

			p1.Inv.AddItem((ushort)34298, 1);
			byte refillHpSlot = FindSlot(p1, 34298);
			p1.CurHP = p1.FullHP - 200;
			p1.Inv.onItemUsed(refillHpSlot, 0, 1);
			Assert(p1.CurHP == p1.FullHP && p1.Inv[refillHpSlot].Ammt == 1 && p1.Inv[refillHpSlot].Charge == 1999800,
				"176i 34298 (2M HP refill) opened in place with Charge=1999800");
			p1.Inv[refillHpSlot].Charge = 100;
			p1.CurHP = p1.FullHP - 200;
			p1.Inv.onItemUsed(refillHpSlot, 0, 1);
			Assert(p1.CurHP == p1.FullHP - 100 && p1.Inv[refillHpSlot].ItemID == 0,
				"176i 34298 removed cleanly when depleted to 0");

			p1.Inv.AddItem((ushort)34299, 1);
			byte refillSpSlot = FindSlot(p1, 34299);
			p1.CurSP = p1.FullSP - 100;
			p1.Inv.onItemUsed(refillSpSlot, 0, 1);
			Assert(p1.CurSP == p1.FullSP && p1.Inv[refillSpSlot].Ammt == 1 && p1.Inv[refillSpSlot].Charge == 1999900,
				"176i 34299 (2M SP refill) opened in place with Charge=1999900");
			p1.Inv[refillSpSlot].Charge = 50;
			p1.CurSP = p1.FullSP - 100;
			p1.Inv.onItemUsed(refillSpSlot, 0, 1);
			Assert(p1.CurSP == p1.FullSP - 50 && p1.Inv[refillSpSlot].ItemID == 0,
				"176i 34299 removed cleanly when depleted to 0");

			// 9. DB persistence round-trip (WritePlayer -> LoadFinalData) restores Charge > 0 and Charge == 0 accurately
			c.Cdb.EnsureInventoryChargeColumn();
			c.Cdb.EnsureInventoryChargeColumn();
			ClearBag(p1);
			p1.Inv.AddItem((ushort)34281, 4); // slot 1: full stack Charge==0
			InvItem dbOpened1 = new InvItem();
			dbOpened1.CopyFrom(c.ItemDat.GetItemByID(34281));
			dbOpened1.Ammt = 1;
			dbOpened1.Charge = 7654;
			Assert(p1.Inv.AddItem(dbOpened1, 2, false) == 1, "176j Placed opened 34281 (Charge=7654) in slot 2");
			InvItem dbOpened2 = new InvItem();
			dbOpened2.CopyFrom(c.ItemDat.GetItemByID(34298));
			dbOpened2.Ammt = 1;
			dbOpened2.Charge = 1999123;
			Assert(p1.Inv.AddItem(dbOpened2, 3, false) == 1, "176j Placed opened 34298 (Charge=1999123) in slot 3");

			Assert(c.Cdb.WritePlayer(c.Cid1, p1, true), "176j WritePlayer persisted inventory with Charge column");
			Player pReload = CreateTestPlayer(c.Cid1, p1.CharName, c.ItemDat);
			c.Gdb.LoadFinalData(pReload);
			Assert(pReload.Inv[1].ItemID == 34281 && pReload.Inv[1].Ammt == 4 && pReload.Inv[1].Charge == 0,
				"176j Reloaded full stack slot 1 (Ammt=4, Charge=0)");
			Assert(pReload.Inv[2].ItemID == 34281 && pReload.Inv[2].Ammt == 1 && pReload.Inv[2].Charge == 7654,
				"176j Reloaded opened 34281 slot 2 (Ammt=1, Charge=7654)");
			Assert(pReload.Inv[3].ItemID == 34298 && pReload.Inv[3].Ammt == 1 && pReload.Inv[3].Charge == 1999123,
				"176j Reloaded opened 34298 slot 3 (Ammt=1, Charge=1999123)");

			// Verify post-reload stacking protection
			pReload.Inv.AddItem((ushort)34281, 1);
			Assert(pReload.Inv[1].Ammt == 5 && pReload.Inv[1].Charge == 0 && pReload.Inv[2].Ammt == 1 && pReload.Inv[2].Charge == 7654,
				"176j Post-reload AddItem stacked onto full stack (slot 1) without merging into opened bottle (slot 2)");
		}
		finally
		{
			ClearBag(p1);
			p1.SetBaseStat((byte)29, prevCon);
			p1.SetBaseStat((byte)33, prevWis);
			p1.FillHP();
			p1.FillSP();
			DrainOutgoingPackets(p1);
		}
	}

	public static void T177_Mall_Batch1_TargetRoutingAndUnlockGuards(Phase4Ctx c)
	{
		Player p1 = c.P1;
		Console.WriteLine("[Test 177] Batch 1: Target Routing (B-03/B-04) & Unlock/Battle/Trade Guards (D-01/D-02/D-03)");
		Func<Player, byte, byte, ushort, bool> prevTargetHook = Player.OnSpecialItemUsedWithTarget;
		Func<Player, byte, ushort, bool> prevHook = Player.OnSpecialItemUsed;
		Func<uint, bool> prevBattleChecker = Player.IsInBattleChecker;
		Func<uint, bool> prevTradeChecker = Player.IsInTradeChecker;
		ushort prevPotential = p1.Potential;
		int prevHp = p1.CurHP;
		int prevSp = p1.CurSP;
		byte prevActivePet = p1.ActivePetSlot;

		Player.OnSpecialItemUsed = MallBoxHelper.TryOpenBox;
		Player.OnSpecialItemUsedWithTarget = MallBoxHelper.TryOpenBoxWithTarget;
		Player.IsInBattleChecker = null;
		Player.IsInTradeChecker = null;

		try
		{
			ClearBag(p1);
			for (byte eqs = 1; eqs <= 6; eqs++) p1.Eqs[eqs].Clear();
			p1.RemovePetByNpcId(14162, false);
			p1.RemovePetByNpcId(14081, false);

			// 177a. [B-03] Potential pills (34269 / 34351) via AC 23,15 target pet without mutating player Potential
			p1.Potential = 3;
			PetData pet1 = new PetData
			{
				Slot = 1,
				NpcID = 14162,
				Name = "蘿卡",
				Level = 20,
				Potential = 0,
				Str = 40,
				Con = 20,
				Int = 20,
				Wis = 20,
				Agi = 20
			};
			p1.AddPet(pet1, false);
			p1.SetActivePet(pet1.Slot, false);

			p1.Inv.AddItem((ushort)34269, 1);
			p1.Inv.AddItem((ushort)34351, 1);
			byte s34269 = FindSlot(p1, 34269);
			byte s34351 = FindSlot(p1, 34351);
			Assert(s34269 >= 1 && s34351 >= 1, "177a Added 34269 and 34351 to bag");

			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(s34269, pet1.Slot, 1);
			Assert(pet1.Potential == 1 && p1.Potential == 3 && CountItem(p1, 34269) == 0 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
				"177a [B-03] 34269 via onItemUsed(useTarget=pet1.Slot) raised pet1.Potential 0->1 and left player Potential=3 untouched");

			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(s34351, pet1.Slot, 1);
			Assert(pet1.Potential == 0 && p1.Potential == 3 && CountItem(p1, 34351) == 0 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
				"177a [B-03] 34351 via onItemUsed(useTarget=pet1.Slot) reset pet1.Potential 1->0 and left player Potential=3 untouched");

			// 177b. [B-04] 34137 / 34139 prioritize useTarget (non-active slot 2 pet) over active slot 1 pet
			pet1.Str = 40; pet1.Con = 20; pet1.Int = 20; pet1.Wis = 20; pet1.Agi = 20;
			PetData pet2 = new PetData
			{
				Slot = 2,
				NpcID = 14081,
				Name = "妮絲",
				Level = 20,
				Potential = 0,
				Str = 50,
				Con = 15,
				Int = 12,
				Wis = 18,
				Agi = 20
			};
			p1.AddPet(pet2, false);
			Assert(p1.ActivePetSlot == pet1.Slot && pet2.Slot != p1.ActivePetSlot, "177b pet1 is active, pet2 is non-active slot 2");

			p1.Inv.AddItem((ushort)34137, 1);
			p1.Inv.AddItem((ushort)34139, 1);
			byte s34137 = FindSlot(p1, 34137);
			byte s34139 = FindSlot(p1, 34139);

			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(s34137, pet2.Slot, 1);
			int pet2SumAfter34137 = pet2.Str + pet2.Con + pet2.Int + pet2.Wis + pet2.Agi;
			Assert(pet2.Str == 45 && pet2SumAfter34137 == 115
				&& pet1.Str == 40 && pet1.Con == 20 && pet1.Int == 20 && pet1.Wis == 20 && pet1.Agi == 20
				&& CountItem(p1, 34137) == 0 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
				"177b [B-04] 34137 targeted non-active pet2 (STR 50->45) without touching active pet1");

			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(s34139, pet2.Slot, 1);
			int pet2SumAfter34139 = pet2.Str + pet2.Con + pet2.Int + pet2.Wis + pet2.Agi;
			Assert(pet2.Str == 46 && pet2SumAfter34139 == 115
				&& pet1.Str == 40 && pet1.Con == 20 && pet1.Int == 20 && pet1.Wis == 20 && pet1.Agi == 20
				&& CountItem(p1, 34139) == 0 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
				"177b [B-04] 34139 targeted non-active pet2 (STR 45->46) without touching active pet1");

			// 177c. [D-01] Full-bag unequip failure emits AC 23,15 unlock
			ClearBag(p1);
			Item wornEq = new Item(c.ItemDat.GetItemByID(10002));
			p1.Eqs.Wear(wornEq);
			for (byte s = 1; s <= 50; s++)
			{
				InvItem filler = new InvItem();
				filler.CopyFrom(c.ItemDat.GetItemByID(34163));
				filler.Ammt = 1;
				p1.Inv.AddItem(filler, s, false);
			}
			DrainOutgoingPackets(p1);
			{
				RecievePacket rpUnwear = new RecievePacket(new byte[] { 244, 68, 4, 0, 23, 12, 3, 1 });
				rpUnwear.Unpack8();
				p1.Eqs.ProcessSocket(p1, rpUnwear);
			}
			Assert(p1[3].ItemID == 10002 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
				"177c [D-01] Full-bag player unequip emitted AC 23,15 unlock and preserved worn item");

			// 177d. [D-02] IsInBattleChecker & IsInTradeChecker intercept EquipManager & Inventory with AC 23,15 unlock
			ClearBag(p1);
			p1.Inv.AddItem((ushort)34163, 2);
			byte itemSlot = FindSlot(p1, 34163);

			Player.IsInBattleChecker = delegate(uint cid) { return cid == p1.CharID; };
			Assert(p1.IsInActiveBattle(), "177d IsInActiveBattle() true via IsInBattleChecker");
			DrainOutgoingPackets(p1);
			{
				RecievePacket rpEq = new RecievePacket(new byte[] { 244, 68, 4, 0, 23, 12, 3, 5 });
				rpEq.Unpack8();
				p1.Eqs.ProcessSocket(p1, rpEq);
			}
			Assert(p1[3].ItemID == 10002 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
				"177d [D-02] IsInBattleChecker blocked EquipManager AC 23,12 with AC 23,15 unlock");

			DrainOutgoingPackets(p1);
			{
				RecievePacket rpDrop = new RecievePacket(new byte[] { 244, 68, 5, 0, 23, 3, itemSlot, 1, 0 });
				rpDrop.Unpack8();
				p1.Inv.ProcessSocket(rpDrop);
			}
			Assert(CountItem(p1, 34163) == 2 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
				"177d [D-02] IsInBattleChecker blocked Inventory AC 23,3 drop with AC 23,15 unlock");

			Player.IsInBattleChecker = null;
			Player.IsInTradeChecker = delegate(uint cid) { return cid == p1.CharID; };
			Assert(p1.IsInActiveTrade(), "177d IsInActiveTrade() true via IsInTradeChecker");
			DrainOutgoingPackets(p1);
			{
				RecievePacket rpMove = new RecievePacket(new byte[] { 244, 68, 5, 0, 23, 10, itemSlot, 1, 5 });
				rpMove.Unpack8();
				p1.Inv.ProcessSocket(rpMove);
			}
			Assert(p1.Inv[itemSlot].ItemID == 34163 && p1.Inv[5].ItemID == 0 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
				"177d [D-02] IsInTradeChecker blocked Inventory AC 23,10 move with AC 23,15 unlock");
			Player.IsInTradeChecker = null;

			// 177e. [D-03] Inventory.onItemUsed early return (non-consumable) & AC23 GuardDropItem/GuardUseItem 3B guard emit AC 23,15
			ClearBag(p1);
			p1.CurHP = p1.FullHP;
			p1.CurSP = p1.FullSP;
			p1.Inv.AddItem((ushort)10003, 1);
			byte eqBagSlot = FindSlot(p1, 10003);
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(eqBagSlot, 0, 1);
			Assert(CountItem(p1, 10003) == 1 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
				"177e [D-03] Inventory.onItemUsed on non-consumable emitted AC 23,15 unlock without consuming");

			Wonderland_Private_Server.ActionCodes.AC23 ac23 = new Wonderland_Private_Server.ActionCodes.AC23();
			DrainOutgoingPackets(p1);
			{
				RecievePacket rpTruncUse = new RecievePacket(new byte[] { 244, 68, 3, 0, 23, 15, eqBagSlot });
				rpTruncUse.Unpack8();
				ac23.ProcessPkt(p1, rpTruncUse);
				Assert(rpTruncUse.Buffer[4] == 0, "177e [D-03] AC23 GuardUseItem suppressed truncated 1B payload");
			}
			Assert(HasAC23Unlock15(DrainOutgoingPackets(p1)),
				"177e [D-03] AC23 GuardUseItem emitted AC 23,15 unlock on truncated payload");

			DrainOutgoingPackets(p1);
			{
				RecievePacket rpTruncDrop = new RecievePacket(new byte[] { 244, 68, 4, 0, 23, 3, eqBagSlot, 1 });
				rpTruncDrop.Unpack8();
				ac23.ProcessPkt(p1, rpTruncDrop);
				Assert(rpTruncDrop.Buffer[4] == 0, "177e [D-03] AC23 GuardDropItem suppressed truncated 2B payload");
			}
			Assert(HasAC23Unlock15(DrainOutgoingPackets(p1)),
				"177e [D-03] AC23 GuardDropItem emitted AC 23,15 unlock on truncated payload");
		}
		finally
		{
			Player.OnSpecialItemUsedWithTarget = prevTargetHook;
			Player.OnSpecialItemUsed = prevHook;
			Player.IsInBattleChecker = prevBattleChecker;
			Player.IsInTradeChecker = prevTradeChecker;
			ClearBag(p1);
			for (byte eqs = 1; eqs <= 6; eqs++) p1.Eqs[eqs].Clear();
			p1.RemovePetByNpcId(14162, false);
			p1.RemovePetByNpcId(14081, false);
			p1.Potential = prevPotential;
			p1.CurHP = prevHp;
			p1.CurSP = prevSp;
			if (prevActivePet >= 1 && prevActivePet <= 4 && p1.GetPet(prevActivePet) != null)
			{
				p1.SetActivePet(prevActivePet, false);
			}
			DrainOutgoingPackets(p1);
		}
	}

	public static void T181_Mall_Batch3_RestoreBox34198MultiUseAndNewItems(Phase4Ctx c)
	{
		Console.WriteLine("[Test 181] Batch 3: 34198 RestoreBox, Multi-Use 34168/34180, New Mall/Pool Items, 34170 Weapon Sew & Pet Repair");
		Player p1 = c.P1;
		ClearBag(p1);
		ClearAllPets(p1);
		MallBoxHelper.ClearPlayerState(p1.CharID);
		DateTime prevExpUntil = p1.ExpBoostUntil;
		double prevExpMult = p1.ExpBoostMultiplier;
		IMap prevMap = p1.CurMap;

		try
		{
			// 181a. [A-01] 34198 還原寶盒 must NOT be hijacked by IsDynamicBoxItem
			ItemPriceInfo info34198 = ItemDatLoader.Get(34198);
			Assert(MallBoxHelper.IsKnownFunctionalItem(34198) && (info34198 == null || !MallBoxHelper.IsDynamicBoxItem(info34198)),
				"181a [A-01] 34198 is functional and excluded from IsDynamicBoxItem");

			// 181b. [A-02] 7 newly implemented mall items
			ushort[] mall7 = new ushort[] { 34194, 34196, 34233, 25604, 34175, 34176, 34177 };
			for (int i = 0; i < mall7.Length; i++)
			{
				Assert(MallBoxHelper.IsKnownFunctionalItem(mall7[i]), "181b [A-02] IsKnownFunctionalItem recognizes " + mall7[i]);
			}

			// 34194 包裝盒: empty bag guard -> no consume; with packable item -> packs and consumes
			p1.Inv.AddItem((ushort)34194, 1);
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(FindSlot(p1, 34194), 0, 1);
			Assert(CountItem(p1, 34194) == 1 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
				"181b [A-02] 34194 did not consume when no packable item exists");
			p1.Inv.AddItem((ushort)11101, 1);
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(FindSlot(p1, 34194), 0, 1);
			Assert(CountItem(p1, 34194) == 0 && CountItem(p1, 11101) == 0 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
				"181b [A-02] 34194 packaged 11101 and consumed");

			// 34196 離婚印章: unmarried guard -> no consume; with marriage flag -> clears & consumes
			p1.SetQuestFlag(MallBoxHelper.MarriageQuestFlagId, 0);
			p1.Inv.AddItem((ushort)34196, 1);
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(FindSlot(p1, 34196), 0, 1);
			Assert(CountItem(p1, 34196) == 1 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
				"181b [A-02] 34196 did not consume when unmarried");
			p1.SetQuestFlag(MallBoxHelper.MarriageQuestFlagId, 1);
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(FindSlot(p1, 34196), 0, 1);
			Assert(CountItem(p1, 34196) == 0 && p1.GetQuestFlag(MallBoxHelper.MarriageQuestFlagId) == 0 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
				"181b [A-02] 34196 cleared marriage flag and consumed");

			// 34233 愛情花束: boosts active companion Amity +5
			PetData loca = PetHelper.CreateByNpcId(14162);
			Assert(loca != null && p1.AddPet(loca, false), "181b Added 蘿卡 for 34233");
			p1.SetActivePet(loca.Slot, false);
			loca.Amity = 60;
			p1.Inv.AddItem((ushort)34233, 1);
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(FindSlot(p1, 34233), 0, 1);
			Assert(CountItem(p1, 34233) == 0 && loca.Amity == 65 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
				"181b [A-02] 34233 boosted active pet Amity 60->65");

			// 25604 快遞噴射器 & 34175/34176/34177 女僕裝
			p1.Inv.AddItem((ushort)25604, 1);
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(FindSlot(p1, 25604), 0, 1);
			Assert(CountItem(p1, 25604) == 0 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
				"181b [A-02] 25604 consumed and triggered fast recall");

			p1.Inv.AddItem((ushort)34175, 1);
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(FindSlot(p1, 34175), 0, 1);
			Assert(CountItem(p1, 34175) == 0 && MallBoxHelper.GetActiveMaidCostume(p1.CharID) == 34175 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
				"181b [A-02] 34175 applied maid costume and unlocked AC 23,15");

			// 181c. [A-03] 34168 時光斗篷 (5 uses, instant tent queue) & 34180 經驗碼錶 (25 uses, pause/resume)
			ClearBag(p1);
			MallBoxHelper.SetTentCraftingQueue(p1.CharID, 0);
			p1.Inv.AddItem((ushort)34168, 1);
			byte sCloak = FindSlot(p1, 34168);
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(sCloak, 0, 1);
			Assert(CountItem(p1, 34168) == 1 && p1.Inv[sCloak].Damage == 0 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
				"181c [A-03] 34168 did not consume when no active tent crafting queue");
			MallBoxHelper.SetTentCraftingQueue(p1.CharID, 1);
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(sCloak, 0, 1);
			Assert(CountItem(p1, 34168) == 1 && p1.Inv[sCloak].Damage == 1 && MallBoxHelper.GetTentCraftingQueue(p1.CharID) == 0,
				"181c [A-03] 34168 completed tent queue and incremented Damage 0->1/5");
			p1.Inv[sCloak].Damage = 4;
			MallBoxHelper.SetTentCraftingQueue(p1.CharID, 1);
			p1.Inv.onItemUsed(sCloak, 0, 1);
			Assert(CountItem(p1, 34168) == 0, "181c [A-03] 34168 removed on 5th use");

			// 34180 經驗碼錶
			p1.ExpBoostMultiplier = 2.0;
			p1.ExpBoostUntil = DateTime.Now.AddMinutes(30);
			p1.Inv.AddItem((ushort)34180, 1);
			byte sWatch = FindSlot(p1, 34180);
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(sWatch, 0, 1);
			Assert(MallBoxHelper.HasPausedExpBoost(p1.CharID) && p1.ExpBoostUntil == DateTime.MinValue && CountItem(p1, 34180) == 1 && p1.Inv[sWatch].Damage == 0,
				"181c [A-03] 34180 paused EXP boost without consuming charge yet");
			p1.Inv.onItemUsed(sWatch, 0, 1);
			Assert(!MallBoxHelper.HasPausedExpBoost(p1.CharID) && p1.ExpBoostUntil > DateTime.Now.AddMinutes(25) && CountItem(p1, 34180) == 1 && p1.Inv[sWatch].Damage == 1,
				"181c [A-03] 34180 resumed EXP boost and incremented Damage 0->1/25");

			// 34166 延時鐘 & 34165 勝利金牌 outside battle -> rejected without consuming
			p1.Inv.AddItem((ushort)34166, 1);
			p1.Inv.AddItem((ushort)34165, 1);
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(FindSlot(p1, 34166), 0, 1);
			p1.Inv.onItemUsed(FindSlot(p1, 34165), 0, 1);
			Assert(CountItem(p1, 34166) == 1 && CountItem(p1, 34165) == 1 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
				"181c [A-03/A-04] 34166 and 34165 rejected outside battle without consuming");

			// 181d. [A-04] 34270 空間膠囊, 30334 紫金寶箱鑰匙, 34029/34026 夢守丸/丹
			ClearBag(p1);
			p1.Inv.AddItem((ushort)48003, 1);
			p1.Inv.AddItem((ushort)34270, 2);
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(FindSlot(p1, 34270), 0, 1);
			Assert(CountItem(p1, 48003) == 0 && MallBoxHelper.GetStoredCapsuleVehicle(p1.CharID) == 48003 && CountItem(p1, 34270) == 1,
				"181d [A-04] 34270 stored vehicle 48003 into capsule");
			p1.Inv.onItemUsed(FindSlot(p1, 34270), 0, 1);
			Assert(CountItem(p1, 48003) == 1 && MallBoxHelper.GetStoredCapsuleVehicle(p1.CharID) == 0 && CountItem(p1, 34270) == 1,
				"181d [A-04] 34270 released vehicle 48003 back to bag without consuming another capsule");

			ClearBag(p1);
			p1.Inv.AddItem((ushort)30334, 1);
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(FindSlot(p1, 30334), 0, 1);
			Assert(CountItem(p1, 30334) == 0 && p1.Inv.unFilledCount < 50 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
				"181d [A-04] 30334 opened high-tier reward cleanly");

			p1.Inv.AddItem((ushort)34029, 1);
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(FindSlot(p1, 34029), 0, 1);
			Assert(CountItem(p1, 34029) == 0 && MallBoxHelper.HasDreamGuard(p1.CharID),
				"181d [A-04] 34029 activated 3h DreamGuard");

			// 181e. [A-07] 34170 武器鑄模 official weapon appearance sewing via AC23 triple compound
			ClearBag(p1);
			p1.Inv.AddItem((ushort)11101, 1);
			p1.Inv.AddItem((ushort)11102, 1);
			p1.Inv.AddItem((ushort)34170, 1);
			byte sW1 = FindSlot(p1, 11101);
			byte sW2 = FindSlot(p1, 11102);
			byte sMold = FindSlot(p1, 34170);
			AC23 ac23 = new AC23();
			DrainOutgoingPackets(p1);
			RecievePacket rpMold = new RecievePacket(new byte[] { 244, 68, 6, 0, 23, 14, 3, sW1, sW2, sMold });
			rpMold.Unpack8();
			ac23.ProcessPkt(p1, rpMold);
			ItemPriceInfo w1Info = ItemDatLoader.Get(11101);
			ItemPriceInfo w2Info = ItemDatLoader.Get(11102);
			if (w1Info != null && w2Info != null && w1Info.WearAt == 3 && w2Info.WearAt == 3 && w1Info.Type == w2Info.Type)
			{
				Assert(p1.Inv[sW1].SewID == 11102 && CountItem(p1, 34170) == 0,
					"181e [A-07] 34170 sewed weapon appearance 11102 onto 11101");
			}

			// 181g. Desynced legacy player potential (e.g. Lv13 Potential=12 with stats 86/56/17/17/20) resets safely via AC 23,130 without wiping base stats
			ClearBag(p1);
			p1.TotalExp = 40000L; // ~Lv13
			p1.Potential = 12;
			p1.SetBaseStat((byte)28, (ushort)86); p1.SetBaseStat((byte)29, (ushort)56); p1.SetBaseStat((byte)27, (ushort)17); p1.SetBaseStat((byte)33, (ushort)17); p1.SetBaseStat((byte)30, (ushort)20);
			p1.Inv.AddItem((ushort)34351, 1);
			byte sPotReset = FindSlot(p1, 34351);
			DrainOutgoingPackets(p1);
			RecievePacket rpPot130 = new RecievePacket(new byte[] { 244, 68, 4, 0, 23, 130, sPotReset, 0 });
			rpPot130.Unpack8();
			ac23.ProcessPkt(p1, rpPot130);
			Assert(p1.Potential == 0 && p1.Int == 5 && p1.Wis == 5 && p1.Agi == 8 && p1.Str == 74 && p1.Con == 44 && CountItem(p1, 34351) == 0,
				"181g 34351 via AC 23,130 safely inferred legacy +12 bonus instead of -48 wipe (INT=" + p1.Int + ", WIS=" + p1.Wis + ", AGI=" + p1.Agi + ")");

			// 181f. [B-08] 34105 萬用接著劑 repairs pet equipment damage
			ClearBag(p1);
			loca.EquipIds[2] = 11101;
			loca.EquipDamages[2] = 50;
			p1.Inv.AddItem((ushort)34105, 1);
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(FindSlot(p1, 34105), 0, 1);
			Assert(CountItem(p1, 34105) == 0 && loca.EquipDamages[2] == 0 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
				"181f [B-08] 34105 repaired damaged pet equipment (50->0)");
		}
		finally
		{
			MallBoxHelper.ClearPlayerState(p1.CharID);
			p1.SetQuestFlag(MallBoxHelper.MarriageQuestFlagId, 0);
			p1.ExpBoostUntil = prevExpUntil;
			p1.ExpBoostMultiplier = prevExpMult;
			p1.CurMap = prevMap;
			ClearBag(p1);
			ClearAllPets(p1);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T182_Mall_Batch3_TaskVariantsAC71AC75AndGuards(Phase4Ctx c)
	{
		Console.WriteLine("[Test 182] Batch 3: [A-13] Task Variants, [A-04] 34152 Unsocket, [A-10] 34246 Forge, [D-07] AC75, [D-09/E-06] AC71");
		Player p1 = c.P1;
		ClearBag(p1);
		ClearAllPets(p1);
		MallBoxHelper.ClearPlayerState(p1.CharID);
		Func<uint, bool> prevBattleChecker = Player.IsInBattleChecker;
		Func<uint, bool> prevTradeChecker = Player.IsInTradeChecker;
		FieldInfo fiUa = typeof(Player).GetField("m_useracc", BindingFlags.Instance | BindingFlags.NonPublic);
		object prevUa = fiUa.GetValue(p1);
		byte prevSlot = p1.Slot;
		int prevIM = (p1.UserAcc != null) ? p1.UserAcc.IM : 0;
		IMap prevMap = p1.CurMap;

		try
		{
			// 182a. [A-13] 34103/34125 Clovers (2x drop), 34024 Seafood Peace Ramen, 34445 Permanent STR pill
			Assert(Math.Abs(MallBoxHelper.GetCloverDropMultiplier(p1.CharID) - 1.0) < 0.01, "182a Clover multiplier initially 1");
			p1.Inv.AddItem((ushort)34125, 1);
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(FindSlot(p1, 34125), 0, 1);
			Assert(CountItem(p1, 34125) == 0 && Math.Abs(MallBoxHelper.GetCloverDropMultiplier(p1.CharID) - 2.0) < 0.01,
				"182a [A-13] 34125 activated 2x drop clover multiplier");

			p1.PeaceRamenUntilUtc = DateTime.MinValue;
			p1.Inv.AddItem((ushort)34024, 1);
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(FindSlot(p1, 34024), 0, 1);
			Assert(CountItem(p1, 34024) == 0 && p1.IsPeaceRamenActive(),
				"182a [A-13] 34024 Seafood Peace Ramen activated PeaceRamen");

			p1.SetBaseStat((byte)28, (ushort)20);
			p1.Inv.AddItem((ushort)34445, 1);
			DrainOutgoingPackets(p1);
			p1.Inv.onItemUsed(FindSlot(p1, 34445), 0, 1);
			Assert(CountItem(p1, 34445) == 0 && ReadPlayerBaseStat(p1, 28) == 21,
				"182a [A-13] 34445 permanently increased STR 20->21");

			// 182b. [A-04] 34152 拆卸鉗子 & [A-10] 34246 權天使鍛造卷 recognized by AC23
			ClearBag(p1);
			p1.Inv.AddItem((ushort)11101, 1);
			byte sEq = FindSlot(p1, 11101);
			p1.Inv[sEq].SocketID = 36001;
			p1.Inv.AddItem((ushort)34152, 1);
			byte sPlier = FindSlot(p1, 34152);
			AC23 ac23 = new AC23();
			DrainOutgoingPackets(p1);
			RecievePacket rpUnsocket = new RecievePacket(new byte[] { 244, 68, 5, 0, 23, 14, 2, sEq, sPlier });
			rpUnsocket.Unpack8();
			ac23.ProcessPkt(p1, rpUnsocket);
			Assert(p1.Inv[sEq].SocketID == 0 && CountItem(p1, 34152) == 0,
				"182b [A-04] 34152 unsocketed gem from equipment");

			// 182c. [D-07] AC75 multi-item cart failure sends 75,4 (result=0) for ALL rows
			ClearBag(p1);
			User tempUa = new User();
			tempUa.DataBaseID = c.Cid1 - 10000u;
			tempUa.IM = 0; // force insufficient IM
			fiUa.SetValue(p1, tempUa);
			p1.Slot = 1;
			AC75 ac75 = new AC75();
			DrainOutgoingPackets(p1);
			// sub=1, count=2, each row is 6 bytes: ItemID(2) + Category(1) + Qty(1) + Order(2)
			RecievePacket rpCart = new RecievePacket(new byte[] {
				244, 68, 15, 0, 75, 1, 2,
				(byte)(34163 & 0xFF), (byte)(34163 >> 8), 0, 1, 0, 0,
				(byte)(34164 & 0xFF), (byte)(34164 >> 8), 0, 1, 0, 0
			});
			rpCart.Unpack8();
			ac75.ProcessPkt(p1, rpCart);
			List<byte[]> cartOut = DrainOutgoingPackets(p1);
			int failReceipts = 0;
			for (int i = 0; i < cartOut.Count; i++)
			{
				byte[] raw = cartOut[i];
				if (raw != null && raw.Length >= 13 && raw[4] == 75 && raw[5] == 4 && raw[12] == 0)
					failReceipts++;
			}
			Assert(failReceipts == 2, "182c [D-07] AC75 sent 2 failure receipts (75,4 result=0) for 2-item failed cart (got " + failReceipts + ")");

			// 182d. [A-13/D-09/E-06] AC71 accepts 34008 Joy Token, blocks duplicate flip start & blocks in battle
			ClearBag(p1);
			p1.Inv.AddItem((ushort)34008, 2);
			AC71 ac71 = new AC71();
			AC57 ac57 = new AC57();
			// Ensure no leftover flip session
			DispatchRawAC57(ac57, p1, new byte[] { 244, 68, 3, 0, 57, 9, 4 });
			DrainOutgoingPackets(p1);
			// sub=16 (Flip Card), payMode=2 (token)
			RecievePacket rpFlip1 = new RecievePacket(new byte[] { 244, 68, 3, 0, 71, 16, 2 });
			rpFlip1.Unpack8();
			ac71.ProcessPkt(p1, rpFlip1);
			Assert(CountItem(p1, 34008) == 1, "182d [A-13] AC71 flip start deducted 1x 34008 Joy Token");

			// Duplicate flip start must NOT deduct another token and must emit 71,16,2
			DrainOutgoingPackets(p1);
			RecievePacket rpFlipDup = new RecievePacket(new byte[] { 244, 68, 3, 0, 71, 16, 2 });
			rpFlipDup.Unpack8();
			ac71.ProcessPkt(p1, rpFlipDup);
			List<byte[]> dupStartOut = DrainOutgoingPackets(p1);
			bool has71_16_2 = dupStartOut.Exists(delegate(byte[] b) { return b != null && b.Length >= 7 && b[4] == 71 && b[5] == 16 && b[6] == 2; });
			Assert(CountItem(p1, 34008) == 1 && has71_16_2,
				"182d [E-06] AC71 blocked duplicate flip start without double-charging and sent 71,16,2");

			// Invalid cardIdx (>= 9) via AC 57,9,3 must emit AC 20,8 unlock
			DrainOutgoingPackets(p1);
			DispatchRawAC57(ac57, p1, new byte[] { 244, 68, 4, 0, 57, 9, 3, 99 });
			Assert(HasAC20Unlock8(DrainOutgoingPackets(p1)),
				"182d [D-09] AC57/AC71 invalid cardIdx emitted AC 20,8 unlock");

			// Busy battle guard blocks flip card action with AC 20,8
			p1.MyBattle = new Game.Battle.BattleScene(BattleRole.Defending, null);
			DrainOutgoingPackets(p1);
			DispatchRawAC57(ac57, p1, new byte[] { 244, 68, 4, 0, 57, 9, 3, 1 });
			Assert(HasAC20Unlock8(DrainOutgoingPackets(p1)),
				"182d [D-04] AC57/AC71 blocked flip action during active battle with AC 20,8");
			p1.MyBattle = null;

			// Finish session cleanly (close via AC 57,9,4)
			DispatchRawAC57(ac57, p1, new byte[] { 244, 68, 3, 0, 57, 9, 4 });
		}
		finally
		{
			Player.IsInBattleChecker = prevBattleChecker;
			Player.IsInTradeChecker = prevTradeChecker;
			p1.MyBattle = null;
			MallBoxHelper.ClearPlayerState(p1.CharID);
			fiUa.SetValue(p1, prevUa);
			p1.Slot = prevSlot;
			if (p1.UserAcc != null) p1.UserAcc.IM = prevIM;
			p1.CurMap = prevMap;
			p1.PeaceRamenUntilUtc = DateTime.MinValue;
			ClearBag(p1);
			ClearAllPets(p1);
			DrainOutgoingPackets(p1);
		}
	}
	public static void T189_Mall_MissingFunctionalItems_34487_34477_30522_34083_34153(Phase4Ctx c)
	{
		Console.WriteLine("[Test 189] Missing Functional Items: 34487 RebornPill, 34477 SaddleForgePill, 30522 RenameEraser, 34083 LanternRiddle, 34153 Firework");
		Player p1 = c.P1;
		ClearBag(p1);
		ClearAllPets(p1);
		try
		{
			// 189a. 34487 小青龍轉生丹: registered as functional item & emits AC 23,15 unlock
			Assert(MallBoxHelper.IsKnownFunctionalItem(34487), "189a 34487 is registered in IsKnownFunctionalItem");
			p1.Inv.AddItem((ushort)34487, 1);
			byte slot34487 = FindSlot(p1, 34487);
			Assert(slot34487 >= 1, "189a 34487 added to bag");
			DrainOutgoingPackets(p1);
			bool handled34487 = MallBoxHelper.TryUseFunctionalItem(p1, slot34487, 34487, 0);
			List<byte[]> pkts34487 = DrainOutgoingPackets(p1);
			Assert(handled34487 && HasAC23Unlock15(pkts34487), "189a 34487 handled cleanly and emitted AC 23,15 unlock");
			ClearBag(p1);

			// 189b. 34477 馬鞍強化丸: +1 forge, live mounted saddle bonus refresh, cap 200 guard
			Assert(MallBoxHelper.IsKnownFunctionalItem(34477), "189b 34477 is registered in IsKnownFunctionalItem");
			PetData mountPet = new PetData();
			mountPet.NpcID = 17001;
			mountPet.Name = "SaddlePet";
			mountPet.Level = 50;
			mountPet.Str = 90;
			mountPet.Con = 50;
			mountPet.Agi = 50;
			mountPet.EnsureArrays();
			mountPet.CurHP = mountPet.FullHP;
			mountPet.CurSP = mountPet.FullSP;
			mountPet.EquipIds[5] = 25535; // 猛擊馬鞍 (+33.3% ATK)
			mountPet.EquipDamages[5] = 0;
			mountPet.EquipForges[5] = 0;
			Assert(p1.AddPet(mountPet, false), "189b Added mount pet");
			Assert(p1.MountPet(mountPet.Slot, false), "189b Mounted pet");
			int atkBeforeForge = p1.FullAtk;

			p1.Inv.AddItem((ushort)34477, 2);
			byte slot34477 = FindSlot(p1, 34477);
			Assert(slot34477 >= 1, "189b 34477 added to bag");
			DrainOutgoingPackets(p1);
			bool handled34477 = MallBoxHelper.TryUseFunctionalItem(p1, slot34477, 34477, mountPet.Slot);
			List<byte[]> pkts34477 = DrainOutgoingPackets(p1);
			Assert(handled34477 && HasAC23Unlock15(pkts34477), "189b 34477 used and emitted AC 23,15");
			Assert(mountPet.EquipForges[5] == 1 && CountItem(p1, 34477) == 1,
				"189b 34477 incremented saddle forge 0->1 and consumed 1");
			Assert(p1.FullAtk > atkBeforeForge,
				"189b Mounted saddle ATK refreshed immediately (" + atkBeforeForge + " -> " + p1.FullAtk + ")");

			// Cap 200 guard
			mountPet.EquipForges[5] = 200;
			byte slot34477Cap = FindSlot(p1, 34477);
			DrainOutgoingPackets(p1);
			bool handledCap = MallBoxHelper.TryUseFunctionalItem(p1, slot34477Cap, 34477, mountPet.Slot);
			List<byte[]> pktsCap = DrainOutgoingPackets(p1);
			Assert(handledCap && HasAC23Unlock15(pktsCap) && mountPet.EquipForges[5] == 200 && CountItem(p1, 34477) == 1,
				"189b 34477 blocked at forge cap 200 without consuming item");
			p1.DismountPet(false);
			ClearBag(p1);

			// 189c. 30522 更名橡皮擦: safe notice & AC 23,15 unlock without consuming
			Assert(MallBoxHelper.IsKnownFunctionalItem(30522), "189c 30522 is registered in IsKnownFunctionalItem");
			p1.Inv.AddItem((ushort)30522, 1);
			byte slot30522 = FindSlot(p1, 30522);
			DrainOutgoingPackets(p1);
			bool handled30522 = MallBoxHelper.TryUseFunctionalItem(p1, slot30522, 30522, 0);
			List<byte[]> pkts30522 = DrainOutgoingPackets(p1);
			Assert(handled30522 && HasAC23Unlock15(pkts30522) && CountItem(p1, 30522) == 1,
				"189c 30522 emitted AC 23,15 without consuming item");
			ClearBag(p1);

			// 189d. 34083 燈謎籤: consumes 1, grants valid festival reward, emits AC 23,15
			Assert(MallBoxHelper.IsKnownFunctionalItem(34083), "189d 34083 is registered in IsKnownFunctionalItem");
			p1.Inv.AddItem((ushort)34083, 1);
			byte slot34083 = FindSlot(p1, 34083);
			DrainOutgoingPackets(p1);
			bool handled34083 = MallBoxHelper.TryUseFunctionalItem(p1, slot34083, 34083, 0);
			List<byte[]> pkts34083 = DrainOutgoingPackets(p1);
			bool gotFestivalPrize = false;
			for (byte s = 1; s <= 50; s++)
			{
				if (p1.Inv[s].ItemID != 0 && p1.Inv[s].ItemID != 34083 && p1.Inv[s].Ammt > 0)
				{
					gotFestivalPrize = true;
					break;
				}
			}
			Assert(handled34083 && HasAC23Unlock15(pkts34083) && CountItem(p1, 34083) == 0 && gotFestivalPrize,
				"189d 34083 consumed 1, granted festival prize, and emitted AC 23,15");
			ClearBag(p1);

			// 189e. 34153 沖天炮 (sub=143/144 煙火): consumes 1 and emits AC 23,15
			Assert(MallBoxHelper.IsKnownFunctionalItem(34153), "189e 34153 is registered in IsKnownFunctionalItem");
			p1.Inv.AddItem((ushort)34153, 1);
			byte slot34153 = FindSlot(p1, 34153);
			DrainOutgoingPackets(p1);
			bool handled34153 = MallBoxHelper.TryUseFunctionalItem(p1, slot34153, 34153, 0);
			List<byte[]> pkts34153 = DrainOutgoingPackets(p1);
			Assert(handled34153 && HasAC23Unlock15(pkts34153) && CountItem(p1, 34153) == 0,
				"189e 34153 consumed 1 and emitted AC 23,15");
		}
		finally
		{
			p1.DismountPet(false);
			ClearBag(p1);
			ClearAllPets(p1);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T190_Playground_AC71MarioMachines11_12_14(Phase4Ctx c)
	{
		Console.WriteLine("[Test 190] AC71 Mario Machines (sub=11/12/14): Prize Pools, IM/Token Play, Full-Bag (71,sub,5) & Insufficient Balance (71,sub,2)");
		Player p1 = c.P1;
		ClearBag(p1);

		// 1. Verify all 3 Mario prize tables (11 entries each) & Item.dat validity
		ushort[] expMario1 = new ushort[] { 32095, 34123, 34116, 34115, 34114, 34112, 34111, 34110, 34109, 34108, 34107 };
		ushort[] expMario2 = new ushort[] { 30063, 61044, 61039, 61037, 61035, 61033, 61032, 61031, 61030, 61028, 61026 };
		ushort[] expMario3 = new ushort[] { 30063, 62009, 34152, 21159, 24125, 23132, 34020, 34015, 34016, 32162, 33019 };
		Assert(AC71.Mario1Prizes.Length == 11 && AC71.Mario2Prizes.Length == 11 && AC71.Mario3Prizes.Length == 11,
			"190a Mario1Prizes/Mario2Prizes/Mario3Prizes all have 11 entries");
		List<ushort> allConfigured = new List<ushort>(AC71.GetAllConfiguredPrizeItemIds());
		for (int i = 0; i < 11; i++)
		{
			Assert(AC71.Mario1Prizes[i] == expMario1[i] && AC71.IsValidDatItem(AC71.Mario1Prizes[i]) && allConfigured.Contains(AC71.Mario1Prizes[i]),
				"190a Mario1Prizes[" + i + "]=" + AC71.Mario1Prizes[i] + " valid and configured");
			Assert(AC71.Mario2Prizes[i] == expMario2[i] && AC71.IsValidDatItem(AC71.Mario2Prizes[i]) && allConfigured.Contains(AC71.Mario2Prizes[i]),
				"190a Mario2Prizes[" + i + "]=" + AC71.Mario2Prizes[i] + " valid and configured");
			Assert(AC71.Mario3Prizes[i] == expMario3[i] && AC71.IsValidDatItem(AC71.Mario3Prizes[i]) && allConfigured.Contains(AC71.Mario3Prizes[i]),
				"190a Mario3Prizes[" + i + "]=" + AC71.Mario3Prizes[i] + " valid and configured");
		}

		UserDataBase udb = new UserDataBase();
		TestEnv.ConfigureDb(udb);
		Type cGlobalType = typeof(AC75).Assembly.GetType("System.cGlobal");
		FieldInfo fiUdb = cGlobalType.GetField("gUserDataBase", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
		object prevUdb = fiUdb.GetValue(null);
		fiUdb.SetValue(null, udb);

		FieldInfo fiUa = typeof(Player).GetField("m_useracc", BindingFlags.Instance | BindingFlags.NonPublic);
		object prevUa = fiUa.GetValue(p1);
		byte prevSlot = p1.Slot;
		int prevIm = (p1.UserAcc != null) ? p1.UserAcc.IM : 0;

		try
		{
			uint testUid = 0u;
			string[] udOut = null;
			udb.GetUserData("phase4_mall_test", "pw", out testUid, out udOut);
			udb.UpdateUser(testUid, null, 200);
			User ua = new User();
			ua.DataBaseID = testUid;
			ua.UserName = "phase4_mall_test";
			ua.IM = 200;
			fiUa.SetValue(p1, ua);
			p1.Slot = 1;

			AC71 ac71 = new AC71();
			AC75 ac75 = new AC75();
			byte[] subs = new byte[] { 11, 12, 14 };
			ushort[][] tables = new ushort[][] { AC71.Mario1Prizes, AC71.Mario2Prizes, AC71.Mario3Prizes };

			for (int idx = 0; idx < subs.Length; idx++)
			{
				byte msub = subs[idx];
				ushort[] tbl = tables[idx];

				// 2. Mall Game Room open (AC 75,4) emits 57,1,sub,10000,1
				DrainOutgoingPackets(p1);
				RecievePacket openRoom = new RecievePacket(new byte[] { 244, 68, 3, 0, 75, 4, msub });
				openRoom.Unpack8();
				ac75.ProcessPkt(p1, openRoom);
				List<byte[]> roomOut = DrainOutgoingPackets(p1);
				Assert(roomOut.Exists(delegate(byte[] b) { return b.Length >= 10 && b[4] == 57 && b[5] == 1 && b[6] == msub; }),
					"190b AC75,4 opened Game Room Mario sub=" + msub);

				// 3. Play with IM (payMode=1)
				ClearBag(p1);
				int imBefore = p1.UserAcc.IM;
				DrainOutgoingPackets(p1);
				DispatchRawAC71(ac71, p1, new byte[] { 244, 68, 3, 0, 71, msub, 1 });
				List<byte[]> imOut = DrainOutgoingPackets(p1);
				Assert(p1.UserAcc.IM == imBefore - 10 && HasAC71Reply(imOut, msub, 1),
					"190c Mario sub=" + msub + " payMode=1 deducted 10 IM and emitted 71," + msub + ",1");
				byte[] resPkt = null;
				for (int pi = 0; pi < imOut.Count; pi++)
				{
					byte[] b = imOut[pi];
					if (b != null && b.Length >= 12 && b[4] == 71 && b[5] == msub && (b[6] == 3 || b[6] == 4))
					{
						resPkt = b;
						break;
					}
				}
				Assert(resPkt != null, "190c Mario sub=" + msub + " emitted result packet sub2=3|4");
				byte prizeIdx = resPkt[7];
				byte r1 = resPkt[8], r2 = resPkt[9], r3 = resPkt[10];
				Assert(prizeIdx <= 10 && r1 >= 1 && r1 <= 8 && r2 >= 1 && r2 <= 8 && r3 >= 1 && r3 <= 8,
					"190c Mario sub=" + msub + " valid prizeIdx=" + prizeIdx + " reels=" + r1 + "," + r2 + "," + r3);
				if (prizeIdx >= 1 && prizeIdx <= 3)
				{
					Assert(resPkt[6] == 4 && resPkt.Length == 13 && resPkt[11] == 1 && resPkt[12] == 1,
						"190c Mario sub=" + msub + " jackpot prizeIdx=" + prizeIdx + " emitted 9-byte payload 71,sub,4");
				}
				else
				{
					Assert(resPkt[6] == 3 && resPkt.Length == 12 && resPkt[11] == 1,
						"190c Mario sub=" + msub + " normal prizeIdx=" + prizeIdx + " emitted 8-byte payload 71,sub,3");
				}
				ushort expectedPrize = AC71.ResolveSafePrizeItemId(tbl[prizeIdx]);
				Assert(CountItem(p1, expectedPrize) == 1, "190c Mario sub=" + msub + " granted prize " + expectedPrize);

				// 4. Play with Token (payMode=2)
				ClearBag(p1);
				p1.Inv.AddItem(AC71.PlaygroundTokenItemId, 2);
				DrainOutgoingPackets(p1);
				DispatchRawAC71(ac71, p1, new byte[] { 244, 68, 3, 0, 71, msub, 2 });
				List<byte[]> tokOut = DrainOutgoingPackets(p1);
				Assert(HasAC71Reply(tokOut, msub, 1) && (HasAC71Reply(tokOut, msub, 3) || HasAC71Reply(tokOut, msub, 4)),
					"190d Mario sub=" + msub + " payMode=2 succeeded");

				// 5. Full bag -> 71,sub,5 without deducting IM
				ClearBag(p1);
				for (byte s = 1; s <= 50; s++) p1.Inv.AddItem((ushort)34163, 1);
				int imBeforeFull = p1.UserAcc.IM;
				DrainOutgoingPackets(p1);
				DispatchRawAC71(ac71, p1, new byte[] { 244, 68, 3, 0, 71, msub, 1 });
				Assert(HasAC71Reply(DrainOutgoingPackets(p1), msub, 5) && p1.UserAcc.IM == imBeforeFull,
					"190e Mario sub=" + msub + " full bag emitted 71," + msub + ",5 without deducting IM");
			}

			// 6. Insufficient IM (IM=5) & Insufficient Token -> 71,sub,2
			ClearBag(p1);
			p1.UserAcc.IM = 5;
			udb.UpdateUser(testUid, null, 5);
			for (int idx = 0; idx < subs.Length; idx++)
			{
				byte msub = subs[idx];
				DrainOutgoingPackets(p1);
				DispatchRawAC71(ac71, p1, new byte[] { 244, 68, 3, 0, 71, msub, 1 });
				Assert(HasAC71Reply(DrainOutgoingPackets(p1), msub, 2) && p1.UserAcc.IM == 5,
					"190f Mario sub=" + msub + " insufficient IM emitted 71," + msub + ",2");

				DrainOutgoingPackets(p1);
				DispatchRawAC71(ac71, p1, new byte[] { 244, 68, 3, 0, 71, msub, 2 });
				Assert(HasAC71Reply(DrainOutgoingPackets(p1), msub, 2),
					"190f Mario sub=" + msub + " insufficient token emitted 71," + msub + ",2");
			}
		}
		finally
		{
			ClearBag(p1);
			if (p1.UserAcc != null) p1.UserAcc.IM = prevIm;
			fiUa.SetValue(p1, prevUa);
			p1.Slot = prevSlot;
			fiUdb.SetValue(null, prevUdb);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T191_World_AC80PointShopUpgradeAndAC86LostFound(Phase4Ctx c)
	{
		Console.WriteLine("[Test 191] AC80 Convenience Store (d1=13) & Level-Up Service (d1=21/23) + AC86 Lost & Found (d1=24)");
		Player p1 = c.P1;
		ClearBag(p1);
		ClearAllPets(p1);

		UserDataBase udb = new UserDataBase();
		TestEnv.ConfigureDb(udb);
		Type cGlobalType = typeof(AC75).Assembly.GetType("System.cGlobal");
		FieldInfo fiUdb = cGlobalType.GetField("gUserDataBase", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
		object prevUdb = fiUdb.GetValue(null);
		fiUdb.SetValue(null, udb);

		FieldInfo fiUa = typeof(Player).GetField("m_useracc", BindingFlags.Instance | BindingFlags.NonPublic);
		object prevUa = fiUa.GetValue(p1);
		byte prevSlot = p1.Slot;
		int prevIm = (p1.UserAcc != null) ? p1.UserAcc.IM : 0;
		long prevExp = p1.TotalExp;

		FieldInfo fiMaps = typeof(EveEventLoader).GetField("_maps", BindingFlags.Static | BindingFlags.NonPublic);
		Dictionary<ushort, EvMap> mapsDict = (Dictionary<ushort, EvMap>)fiMaps.GetValue(null);
		MethodInfo miOpenShop = typeof(AC20).GetMethod("OpenShop", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
		const ushort testMapId = 65491;

		try
		{
			uint testUid = 0u;
			string[] udOut = null;
			udb.GetUserData("phase4_mall_test", "pw", out testUid, out udOut);
			udb.UpdateUser(testUid, null, 200);
			User ua = new User();
			ua.DataBaseID = testUid;
			ua.UserName = "phase4_mall_test";
			ua.IM = 200;
			fiUa.SetValue(p1, ua);
			p1.Slot = 1;

			// 1. Setup synthetic map 65491 with d1=13 convenience store shelf (34023 @ 30, 34025 @ 60, 34029 @ 10)
			EvMap testMap = new EvMap();
			EvEvent evShop13 = new EvEvent { clickID = 1 };
			EvSub sub13 = new EvSub { subIndex = 1 };
			sub13.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 7, d1 = 13, d2 = 1, d3 = 34023, d4 = (ushort)(30 << 8) });
			sub13.items.Add(new EvSubSub { subsubIndex = 2, dialogPtr = 7, d1 = 13, d2 = 1, d3 = 34025, d4 = (ushort)(60 << 8) });
			sub13.items.Add(new EvSubSub { subsubIndex = 3, dialogPtr = 7, d1 = 13, d2 = 1, d3 = 34029, d4 = (ushort)(10 << 8) });
			sub13.items.Add(new EvSubSub { subsubIndex = 4, dialogPtr = 7, d1 = 13, d2 = 2, d3 = 0, d4 = 0 });
			evShop13.subs.Add(sub13);
			testMap.events[1] = evShop13;
			mapsDict[testMapId] = testMap;

			EvNpc shelfNpc = new EvNpc { clickId = 1, npcId = 9991 };
			shelfNpc.ev.Add(1);
			DrainOutgoingPackets(p1);
			Assert(QuestEventEngine.StartNpcInteraction(p1, testMapId, 1, shelfNpc), "191a Started d1=13 convenience store interaction");
			List<byte[]> open13Out = DrainOutgoingPackets(p1);
			Assert(open13Out.Exists(delegate(byte[] b) { return b.Length >= 28 && b[4] == 80 && b[5] == 1 && b[6] == 3; })
				&& HasAC20Unlock8(open13Out),
				"191a d1=13 emitted S->C 80,1,3,[7B*3] + AC 20,8");

			// 2. C->S 80, 1: buy 2x idx 0 (34023 @ 30 = 60) + 1x idx 2 (34029 @ 10 = 10) -> total 70 IM
			AC80 ac80 = new AC80();
			DrainOutgoingPackets(p1);
			RecievePacket buyReq = new RecievePacket(new byte[] { 244, 68, 6, 0, 80, 1, 2, 0, 1, 2 });
			buyReq.Unpack8();
			ac80.ProcessPkt(p1, buyReq);
			List<byte[]> buyOut = DrainOutgoingPackets(p1);
			Assert(p1.UserAcc.IM == 130 && CountItem(p1, 34023) == 2 && CountItem(p1, 34029) == 1,
				"191b AC80,1 deducted 70 IM (200->130) and granted 2x 34023 + 1x 34029");
			bool saw80_3_a = buyOut.Exists(delegate(byte[] b) { return b.Length >= 13 && b[4] == 80 && b[5] == 3 && BitConverter.ToUInt16(b, 6) == 34023 && BitConverter.ToUInt32(b, 8) == 60u && b[12] == 2; });
			bool saw80_3_b = buyOut.Exists(delegate(byte[] b) { return b.Length >= 13 && b[4] == 80 && b[5] == 3 && BitConverter.ToUInt16(b, 6) == 34029 && BitConverter.ToUInt32(b, 8) == 10u && b[12] == 1; });
			Assert(saw80_3_a && saw80_3_b && HasAC75Balance(buyOut, 3, 130u),
				"191b AC80,1 emitted 80,3 receipts and synced AC 75 balance=130");

			// 3. Insufficient IM on C->S 80,1 -> 80,2
			p1.UserAcc.IM = 5;
			udb.UpdateUser(testUid, null, 5);
			DrainOutgoingPackets(p1);
			RecievePacket buyFail = new RecievePacket(new byte[] { 244, 68, 4, 0, 80, 1, 1, 0 });
			buyFail.Unpack8();
			ac80.ProcessPkt(p1, buyFail);
			Assert(DrainOutgoingPackets(p1).Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 80 && b[5] == 2; }) && p1.UserAcc.IM == 5,
				"191c AC80,1 insufficient IM emitted 80,2 without deducting");

			// 4. Player Level-Up Service (d1=21, Lv.10..99, 50 IM)
			p1.UserAcc.IM = 200;
			udb.UpdateUser(testUid, null, 200);
			long expToLv10 = 6L;
			byte reb = BitConverter.GetBytes(p1.Reborn)[0];
			for (int lv = 1; lv < 10; lv++) expToLv10 += p1.CalcMaxExp(reb, lv);
			p1.TotalExp = expToLv10;
			Assert(p1.Level == 10, "191d Setup player at Lv.10 (got " + p1.Level + ")");

			DrainOutgoingPackets(p1);
			miOpenShop.Invoke(null, new object[] { p1, new EvSubSub { dialogPtr = 7, d1 = 21 } });
			List<byte[]> upOpenOut = DrainOutgoingPackets(p1);
			Assert(upOpenOut.Exists(delegate(byte[] b) { return b.Length >= 13 && b[4] == 80 && b[5] == 4 && BitConverter.ToUInt16(b, 6) == 11 && BitConverter.ToUInt32(b, 8) == 50u; })
				&& HasAC20Unlock8(upOpenOut),
				"191d OpenShop d1=21 emitted S->C 80,4 (targetLv=11, cost=50) + 20,8");

			DrainOutgoingPackets(p1);
			RecievePacket upPlayerConfirm = new RecievePacket(new byte[] { 244, 68, 2, 0, 80, 2 });
			upPlayerConfirm.Unpack8();
			ac80.ProcessPkt(p1, upPlayerConfirm);
			List<byte[]> upPlayerOut = DrainOutgoingPackets(p1);
			Assert(p1.Level == 11 && p1.UserAcc.IM == 150
				&& upPlayerOut.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 80 && b[5] == 5; })
				&& upPlayerOut.Exists(delegate(byte[] b) { return b.Length >= 10 && b[4] == 80 && b[5] == 6 && BitConverter.ToUInt32(b, 6) == 50u; })
				&& HasAC20Unlock8(upPlayerOut),
				"191d AC80,2 leveled player 10->11, deducted 50 IM, emitted 80,5 + 80,6 + 20,8");

			// Player threshold guard (Lv < 10 rejected with 80,7 + 20,8)
			p1.TotalExp = 6L;
			Assert(p1.Level == 1, "Setup player Lv.1 for threshold guard");
			DrainOutgoingPackets(p1);
			RecievePacket upPlayerReject = new RecievePacket(new byte[] { 244, 68, 2, 0, 80, 2 });
			upPlayerReject.Unpack8();
			ac80.ProcessPkt(p1, upPlayerReject);
			List<byte[]> upRejectOut = DrainOutgoingPackets(p1);
			Assert(p1.Level == 1 && p1.UserAcc.IM == 150
				&& upRejectOut.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 80 && b[5] == 7; })
				&& HasAC20Unlock8(upRejectOut),
				"191d AC80,2 rejected Lv.1 (<10) with 80,7 + 20,8 without deducting IM");

			// 5. Pet Level-Up Service (d1=23, Lv.10..49 & petLv < playerLv, 30 IM)
			long expToLv15 = 6L;
			for (int lv = 1; lv < 15; lv++) expToLv15 += p1.CalcMaxExp(reb, lv);
			p1.TotalExp = expToLv15;
			PetData pet = PetHelper.CreateByNpcId(17219);
			pet.Level = 10;
			pet.TotalExp = PetData.ExpForLevel(10, pet.Reborn);
			p1.AddPet(pet, false);
			p1.SetActivePet(pet.Slot, false);

			DrainOutgoingPackets(p1);
			miOpenShop.Invoke(null, new object[] { p1, new EvSubSub { dialogPtr = 7, d1 = 23 } });
			List<byte[]> petOpenOut = DrainOutgoingPackets(p1);
			Assert(petOpenOut.Exists(delegate(byte[] b) { return b.Length >= 13 && b[4] == 80 && b[5] == 4 && BitConverter.ToUInt16(b, 6) == 11 && BitConverter.ToUInt32(b, 8) == 30u; })
				&& HasAC20Unlock8(petOpenOut),
				"191e OpenShop d1=23 emitted S->C 80,4 (targetLv=11, cost=30) + 20,8");

			DrainOutgoingPackets(p1);
			RecievePacket upPetConfirm = new RecievePacket(new byte[] { 244, 68, 2, 0, 80, 3 });
			upPetConfirm.Unpack8();
			ac80.ProcessPkt(p1, upPetConfirm);
			List<byte[]> upPetOut = DrainOutgoingPackets(p1);
			Assert(pet.Level == 11 && p1.UserAcc.IM == 120
				&& upPetOut.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 80 && b[5] == 5; })
				&& upPetOut.Exists(delegate(byte[] b) { return b.Length >= 10 && b[4] == 80 && b[5] == 6 && BitConverter.ToUInt32(b, 6) == 30u; })
				&& HasAC20Unlock8(upPetOut),
				"191e AC80,3 leveled active pet 10->11, deducted 30 IM, emitted 80,5 + 80,6 + 20,8");

			// Pet threshold guard (pet.Level >= player.Level rejected with 80,7 + 20,8)
			pet.Level = 15;
			DrainOutgoingPackets(p1);
			RecievePacket upPetReject = new RecievePacket(new byte[] { 244, 68, 2, 0, 80, 3 });
			upPetReject.Unpack8();
			ac80.ProcessPkt(p1, upPetReject);
			List<byte[]> upPetRejectOut = DrainOutgoingPackets(p1);
			Assert(pet.Level == 15 && p1.UserAcc.IM == 120
				&& upPetRejectOut.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 80 && b[5] == 7; })
				&& HasAC20Unlock8(upPetRejectOut),
				"191e AC80,3 rejected petLv >= playerLv with 80,7 + 20,8");

			// 6. AC86 Lost & Found (d1=24 & C->S 86,1 / 86,2)
			DrainOutgoingPackets(p1);
			miOpenShop.Invoke(null, new object[] { p1, new EvSubSub { dialogPtr = 7, d1 = 24 } });
			List<byte[]> lfOpenOut = DrainOutgoingPackets(p1);
			Assert(lfOpenOut.Exists(delegate(byte[] b) { return b.Length >= 7 && b[4] == 86 && b[5] == 3 && b[6] == 2; })
				&& HasAC20Unlock8(lfOpenOut),
				"191f OpenShop d1=24 emitted S->C 86,3,2 + AC 20,8");

			AC86 ac86 = new AC86();
			for (byte sub = 1; sub <= 2; sub++)
			{
				DrainOutgoingPackets(p1);
				RecievePacket lfReq = new RecievePacket(new byte[] { 244, 68, 2, 0, 86, sub });
				lfReq.Unpack8();
				ac86.ProcessPkt(p1, lfReq);
				List<byte[]> lfOut = DrainOutgoingPackets(p1);
				Assert(lfOut.Exists(delegate(byte[] b) { return b.Length >= 7 && b[4] == 86 && b[5] == 3 && b[6] == 2; })
					&& HasAC20Unlock8(lfOut),
					"191f C->S AC86 sub=" + sub + " emitted S->C 86,3,2 + AC 20,8");
			}
		}
		finally
		{
			mapsDict.Remove(testMapId);
			QuestEventEngine.ClearPlayerState(c.Cid1);
			AC80.CleanupPlayer(c.Cid1);
			ClearAllPets(p1);
			ClearBag(p1);
			p1.TotalExp = prevExp;
			if (p1.UserAcc != null) p1.UserAcc.IM = prevIm;
			fiUa.SetValue(p1, prevUa);
			p1.Slot = prevSlot;
			fiUdb.SetValue(null, prevUdb);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T194_Mall_CustomUiAC23Subcodes(Phase4Ctx c)
	{
		Player p1 = c.P1;
		Console.WriteLine("  [T194] Custom-UI AC 23 subcodes 84 (repair), 86 (pliers+143), 107 (34166), 114 (riceball), 135 (rebirth+211), 137 (34556)...");
		Wonderland_Private_Server.ActionCodes.AC23 ac23 = new Wonderland_Private_Server.ActionCodes.AC23();
		try
		{
			ClearBag(p1);
			ClearAllPets(p1);
			p1.DismountVehicle(false);

			// 1. AC 23, 84 (0x54): Repair Wrench (34104) / Universal Glue (34105) repairs damaged bag item in targetSlot
			Assert(p1.Inv.AddItem((ushort)11101, 1) > 0 && p1.Inv.AddItem((ushort)34105, 1) > 0, "194a Added 11101 & 34105");
			byte eqSlot = FindSlot(p1, 11101);
			byte glueSlot = FindSlot(p1, 34105);
			p1.Inv[eqSlot].Damage = 45;
			DrainOutgoingPackets(p1);
			{
				byte lo = (byte)(11101 & 0xFF);
				byte hi = (byte)((11101 >> 8) & 0xFF);
				RecievePacket rp = new RecievePacket(new byte[] { 244, 68, 6, 0, 23, 84, lo, hi, eqSlot, glueSlot });
				rp.Unpack8();
				ac23.ProcessPkt(p1, rp);
			}
			List<byte[]> repairOut = DrainOutgoingPackets(p1);
			byte repairedSlot = FindSlot(p1, 11101);
			Assert(repairedSlot >= 1 && p1.Inv[repairedSlot].Damage == 0 && CountItem(p1, 34105) == 0,
				"194a AC 23,84 consumed 34105 and repaired 11101 Damage 45->0");
			Assert(repairOut.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 23 && b[5] == 15; }),
				"194a AC 23,84 emitted AC 23,15 unlock");

			// 2. AC 23, 86 (0x56): Pliers (34152/34155) unsocket gem & emit S->C AC 23, 143 (0x8F)
			// 2a. 34155 (small pliers) rejects Rank > 25 gem (61049 幽影彩鑽 Rank=30)
			p1.Inv[repairedSlot].SocketID = 61049;
			Assert(p1.Inv.AddItem((ushort)34155, 1) > 0 && p1.Inv.AddItem((ushort)34152, 1) > 0, "194b Added 34155 & 34152");
			byte smallPlierSlot = FindSlot(p1, 34155);
			byte fullPlierSlot = FindSlot(p1, 34152);
			DrainOutgoingPackets(p1);
			{
				RecievePacket rpSmall = new RecievePacket(new byte[] { 244, 68, 5, 0, 23, 86, repairedSlot, smallPlierSlot, 2 });
				rpSmall.Unpack8();
				ac23.ProcessPkt(p1, rpSmall);
			}
			Assert(p1.Inv[repairedSlot].SocketID == 61049 && CountItem(p1, 34155) == 1,
				"194b AC 23,86 rejected 34155 on Rank>25 gem without consuming plier");

			// 2b. 34152 (full pliers) unsockets 61049, returns gem, clears SocketID, emits S->C AC 23, 143
			DrainOutgoingPackets(p1);
			{
				RecievePacket rpFull = new RecievePacket(new byte[] { 244, 68, 5, 0, 23, 86, repairedSlot, fullPlierSlot, 1 });
				rpFull.Unpack8();
				ac23.ProcessPkt(p1, rpFull);
			}
			List<byte[]> plierOut = DrainOutgoingPackets(p1);
			Assert(p1.Inv[repairedSlot].SocketID == 0 && CountItem(p1, 61049) == 1 && CountItem(p1, 34152) == 0,
				"194b AC 23,86 consumed 34152, returned gem 61049, cleared SocketID");
			Assert(plierOut.Exists(delegate(byte[] b) { return b.Length >= 13 && b[4] == 23 && b[5] == 143 && b[7] == 1 && b[8] == repairedSlot; }),
				"194b AC 23,86 emitted S->C AC 23,143 in-place unsocket packet");

			// 3. AC 23, 114 (0x72): Transform Riceball (34202)
			Assert(p1.Inv.AddItem((ushort)34202, 1) > 0, "194c Added 34202 聖靈飯糰");
			byte riceSlot = FindSlot(p1, 34202);
			DrainOutgoingPackets(p1);
			{
				RecievePacket rpRice = new RecievePacket(new byte[] { 244, 68, 4, 0, 23, 114, 1, riceSlot });
				rpRice.Unpack8();
				ac23.ProcessPkt(p1, rpRice);
			}
			List<byte[]> riceOut = DrainOutgoingPackets(p1);
			Assert(CountItem(p1, 34202) == 0, "194c AC 23,114 consumed 34202 transform riceball");
			Assert(riceOut.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 23 && b[5] == 15; }),
				"194c AC 23,114 emitted AC 23,15 unlock");

			// 4. AC 23, 135 (0x87): Companion Rebirth Pill (34421 帝國蘿卡轉生丹) + S->C AC 23, 211, 10 lock clear
			PetData impLoca = PetHelper.CreateByNpcId(17999);
			Assert(impLoca != null && p1.AddPet(impLoca, false), "194d Added 17999 Imperial Loca");
			p1.SetActivePet(impLoca.Slot, false);
			Assert(p1.Inv.AddItem((ushort)34421, 1) > 0, "194d Added 34421");
			byte pillSlot = FindSlot(p1, 34421);
			DrainOutgoingPackets(p1);
			{
				RecievePacket rpReb = new RecievePacket(new byte[] { 244, 68, 6, 0, 23, 135, pillSlot, 1, impLoca.Slot, 0 });
				rpReb.Unpack8();
				ac23.ProcessPkt(p1, rpReb);
			}
			List<byte[]> rebOut = DrainOutgoingPackets(p1);
			Assert(CountItem(p1, 34421) == 0 && impLoca.NpcID == 31082 && impLoca.Reborn,
				"194d AC 23,135 transformed 17999 -> 31082 (Reborn=true)");
			Assert(rebOut.Exists(delegate(byte[] b) { return b.Length >= 7 && b[4] == 23 && b[5] == 211 && b[6] == 10; }),
				"194d AC 23,135 emitted S->C AC 23,211,10 to unlock client 0x1f bag slot");

			// 5. AC 23, 107 (0x6B): Battle Delay Clock (34166 延時鐘) in battle extends RoundDeadline +20s
			Assert(p1.Inv.AddItem((ushort)34166, 1) > 0, "194e Added 34166");
			List<DataFiles.NpcInfo> wildMobs = new List<DataFiles.NpcInfo>();
			wildMobs.Add(NpcDatLoader.Get(17000));
			BattleManager.StartWildBattle(p1, wildMobs, 10003);
			Assert(BattleManager.IsInBattle(p1.CharID), "194e Entered battle for AC 23,107 test");
			DrainOutgoingPackets(p1);
			{
				RecievePacket rpClk = new RecievePacket(new byte[] { 244, 68, 3, 0, 23, 107, 1 });
				rpClk.Unpack8();
				ac23.ProcessPkt(p1, rpClk);
			}
			List<byte[]> clkOut = DrainOutgoingPackets(p1);
			Assert(CountItem(p1, 34166) == 0, "194e AC 23,107 consumed 34166 in battle");
			Assert(clkOut.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 23 && b[5] == 15; }),
				"194e AC 23,107 emitted AC 23,15 unlock");
			BattleManager.ForceClear(p1.CharID);

			// 6. AC 23, 137 (0x89): Furniture Capsule (34556) safely rejects non-capsulable furniture & unlocks
			Assert(p1.Inv.AddItem((ushort)34556, 1) > 0 && p1.Inv.AddItem((ushort)38007, 1) > 0, "194f Added 34556 & 38007");
			byte fcSlot = FindSlot(p1, 34556);
			byte fnSlot = FindSlot(p1, 38007);
			DrainOutgoingPackets(p1);
			{
				RecievePacket rpFc = new RecievePacket(new byte[] { 244, 68, 4, 0, 23, 137, fcSlot, fnSlot });
				rpFc.Unpack8();
				ac23.ProcessPkt(p1, rpFc);
			}
			List<byte[]> fcOut = DrainOutgoingPackets(p1);
			Assert(CountItem(p1, 34556) == 1 && CountItem(p1, 38007) == 1,
				"194f AC 23,137 rejected non-capsulable furniture without consuming");
			Assert(fcOut.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 23 && b[5] == 15; }),
				"194f AC 23,137 emitted AC 23,15 unlock");
		}
		finally
		{
			BattleManager.ForceClear(p1.CharID);
			ClearAllPets(p1);
			ClearBag(p1);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T203_Mall_CompanionJoinStartsAtLevel1(Phase4Ctx c)
	{
		Console.WriteLine("[T203] Companion join via exchange ticket / quest starts at Lv.1 with scaled stats");
		Player p1 = c.P1;
		ClearAllPets(p1);
		ClearBag(p1);
		DrainOutgoingPackets(p1);

		try
		{
			// 203a. High-level Npc.dat pet exchange ticket (30802 歌亞娜兌換卷 -> NpcID=31208, Npc.dat Lv=155, Sum=465)
			NpcInfo geyanaInfo = NpcDatLoader.Get(31208);
			Assert(geyanaInfo != null && geyanaInfo.Level >= 100, "203a Npc.dat 31208 has high showcase level (" + (geyanaInfo != null ? geyanaInfo.Level : 0) + ")");
			Assert(p1.Inv.AddItem((ushort)30802, 1) > 0, "203a Added 30802 歌亞娜兌換卷");
			byte s1 = FindSlot(p1, 30802);
			Assert(MallBoxHelper.TryUseExchangeTicket(p1, s1, 30802), "203a TryUseExchangeTicket(30802) succeeded");
			Assert(CountItem(p1, 30802) == 0 && p1.HasPet(31208), "203a Ticket consumed and pet 31208 joined");
			PetData geyana = p1.GetPet(1);
			int gSum = (geyana != null) ? (geyana.Str + geyana.Con + geyana.Int + geyana.Wis + geyana.Agi) : 0;
			Assert(geyana != null && geyana.Level == 1 && geyana.TotalExp == 0L,
				"203a Redeemed 31208 starts at Lv.1 TotalExp=0 (got Lv=" + (geyana != null ? geyana.Level : 0) + ")");
			Assert(gSum == 8 && geyana.Str >= 2 && geyana.Agi >= 2 && geyana.Int >= 1 && geyana.Wis >= 1 && geyana.Con >= 1,
				"203a Redeemed 31208 Lv.1 stats scaled to sum=8 preserving STR/AGI archetype (got " + gSum + ")");
			Assert(geyana.FullHP > 20 && geyana.FullHP < 200 && geyana.CurHP == geyana.FullHP,
				"203a Redeemed 31208 FullHP is Lv.1-appropriate (" + geyana.FullHP + ")");

			// 203b. Quest companion join (dp=3, d1=1, d2=12095 弗雷德, Npc.dat Lv=79) keeps official Npc.dat starting level & stats
			System.Reflection.FieldInfo mapsField = typeof(EveEventLoader).GetField("_maps",
				System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
			Dictionary<ushort, EvMap> mapsDict = (mapsField != null)
				? (mapsField.GetValue(null) as Dictionary<ushort, EvMap>) : null;
			Assert(mapsDict != null, "203b Accessed EveEventLoader._maps");
			EvMap synMap = new EvMap();
			EvEvent synEv = new EvEvent { clickID = 1, ubyte1 = 1 };
			EvSub synSub = new EvSub { subIndex = 1, words = new ushort[6] { 0, 0, 0, 0, 0, (ushort)(1 << 8) } };
			synSub.items.Add(new EvSubSub { subsubIndex = 1, dialogPtr = 3, d1 = 1, d2 = 12095, d3 = 0, d4 = 0 });
			synEv.subs.Add(synSub);
			synMap.events[1] = synEv;
			EvNpc synNpc = new EvNpc { clickId = 1, npcId = 12095 };
			synNpc.ev.Add((byte)1);
			mapsDict[65203] = synMap;
			try
			{
				QuestEventEngine.ClearSession(p1.CharID);
				Assert(QuestEventEngine.StartNpcInteraction(p1, 65203, 1, synNpc), "203b StartNpcInteraction ran cleanly");
				Assert(p1.HasPet(12095), "203b Quest dp=3,d1=1 recruited Fred (12095)");
				PetData fred = p1.GetPet(2);
				int fSum = (fred != null) ? (fred.Str + fred.Con + fred.Int + fred.Wis + fred.Agi) : 0;
				Assert(fred != null && fred.Level == 79 && fSum == 237,
					"203b Quest-recruited Fred preserves official Npc.dat Lv.79 / sum=237 (got Lv=" + (fred != null ? fred.Level : 0) + " sum=" + fSum + ")");
				Assert(fred != null && fred.EquipIds[2] == 11109, "203b Fred retains starter weapon 11109");
			}
			finally
			{
				QuestEventEngine.ClearSession(p1.CharID);
				mapsDict.Remove(65203);
			}

			// 203c. Explicit overrideLevel scales stats proportionally for arbitrary levels; default (0) preserves Npc.dat
			PetData g50 = PetHelper.CreateByNpcId(31208, 50);
			int g50Sum = (g50 != null) ? (g50.Str + g50.Con + g50.Int + g50.Wis + g50.Agi) : 0;
			Assert(g50 != null && g50.Level == 50 && g50Sum == 150 && g50.Str > g50.Int,
				"203c CreateByNpcId(31208, 50) scales sum to 150 preserving STR > INT (got sum=" + g50Sum + " STR=" + (g50 != null ? g50.Str : 0) + " INT=" + (g50 != null ? g50.Int : 0) + ")");

			PetData lokaRaw = PetHelper.CreateByNpcId(14162);
			Assert(lokaRaw != null && lokaRaw.Level == 12 && (lokaRaw.Str + lokaRaw.Con + lokaRaw.Int + lokaRaw.Wis + lokaRaw.Agi) == 36,
				"203c CreateByNpcId(14162) without override preserves Npc.dat Lv.12 / sum=36");
		}
		finally
		{
			ClearAllPets(p1);
			ClearBag(p1);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T210_Mall_SaddleEnhancePillAC23_136(Phase4Ctx c)
	{
		Console.WriteLine("[T210] C->S AC 23,136 (0x88) Saddle Enhancement Pill (34477): enhance, mounted ATK refresh, reject list, +80 cap, battle guard & DB round-trip");
		Player p1 = c.P1;
		AC23 ac23 = new AC23();
		ClearBag(p1);
		ClearAllPets(p1);
		p1.DismountPet(false);
		p1.DismountVehicle(false);
		DrainOutgoingPackets(p1);

		try
		{
			// 1a. Equip 25535 (猛擊馬鞍) on pet & add 34477 x3; send C->S AC 23, 136, bagSlot, petSlot
			PetData pet = new PetData();
			pet.NpcID = 17001;
			pet.Name = "SaddleEnhancePet";
			pet.Level = 100;
			pet.Str = 300;
			pet.Con = 60;
			pet.Agi = 60;
			pet.EnsureArrays();
			pet.CurHP = pet.FullHP;
			pet.CurSP = pet.FullSP;
			pet.EquipIds[5] = 25535;
			pet.EquipDamages[5] = 0;
			pet.EquipForges[5] = 0;
			Assert(p1.AddPet(pet, false), "210a Added mount pet with 25535 saddle");
			Assert(p1.Inv.AddItem((ushort)34477, 3) > 0, "210a Added 34477 x3 to bag");
			byte pillSlot = FindSlot(p1, 34477);
			Assert(pillSlot >= 1 && CountItem(p1, 34477) == 3, "210a Found 34477 x3 at bag slot " + pillSlot);

			DrainOutgoingPackets(p1);
			{
				RecievePacket rp1 = new RecievePacket(new byte[] { 244, 68, 4, 0, 23, 136, pillSlot, pet.Slot });
				rp1.Unpack8();
				ac23.ProcessPkt(p1, rp1);
			}
			List<byte[]> out1 = DrainOutgoingPackets(p1);
			Assert(CountItem(p1, 34477) == 2 && pet.EquipForges[5] == 1,
				"210a AC 23,136 consumed 1 pill (rem=2) and incremented EquipForges[5] 0->1");
			Assert(out1.Exists(delegate(byte[] b) {
				return b.Length >= 28 && b[4] == 23 && b[5] == 24 && b[6] == pet.Slot &&
					(ushort)(b[7] | (b[8] << 8)) == 25535 && b[22] == 0 && b[26] == 1;
			}), "210a AC 23,136 emitted AC 23,24 EquipLogin with saddleEnhance byte [26]==1");
			Assert(HasAC23Unlock15(out1), "210a AC 23,136 emitted AC 23,15 unlock");

			// 1b. While mounted, send AC 23, 136 again: forge 1->2, FullAtk increases, AC 8,1 emitted
			Assert(p1.MountPet(pet.Slot, false), "210b Mounted pet");
			int atkBefore = p1.FullAtk;
			pillSlot = FindSlot(p1, 34477);
			DrainOutgoingPackets(p1);
			{
				RecievePacket rp2 = new RecievePacket(new byte[] { 244, 68, 4, 0, 23, 136, pillSlot, pet.Slot });
				rp2.Unpack8();
				ac23.ProcessPkt(p1, rp2);
			}
			List<byte[]> out2 = DrainOutgoingPackets(p1);
			Assert(CountItem(p1, 34477) == 1 && pet.EquipForges[5] == 2,
				"210b Mounted AC 23,136 consumed 1 pill (rem=1) and incremented EquipForges[5] 1->2");
			Assert(p1.FullAtk > atkBefore,
				"210b Mounted player FullAtk increased (" + atkBefore + " -> " + p1.FullAtk + ")");
			Assert(out2.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 8 && b[5] == 1; }),
				"210b Mounted AC 23,136 emitted AC 8,1 stat sync");
			Assert(out2.Exists(delegate(byte[] b) {
				return b.Length >= 28 && b[4] == 23 && b[5] == 24 && b[6] == pet.Slot &&
					(ushort)(b[7] | (b[8] << 8)) == 25535 && b[22] == 0 && b[26] == 2;
			}), "210b Mounted AC 23,136 emitted AC 23,24 with saddleEnhance byte [26]==2");
			Assert(HasAC23Unlock15(out2), "210b Mounted AC 23,136 emitted AC 23,15 unlock");
			p1.DismountPet(false);

			// 2. Non-enhanceable saddles (25214 舒適馬鞍 & 25540 降敏馬鞍): rejected without consuming pill, AC 23,15 emitted
			ushort[] nonEnhanceable = new ushort[] { 25214, 25540 };
			for (int i = 0; i < nonEnhanceable.Length; i++)
			{
				pet.EquipIds[5] = nonEnhanceable[i];
				pet.EquipForges[5] = 0;
				pillSlot = FindSlot(p1, 34477);
				DrainOutgoingPackets(p1);
				RecievePacket rpRej = new RecievePacket(new byte[] { 244, 68, 4, 0, 23, 136, pillSlot, pet.Slot });
				rpRej.Unpack8();
				ac23.ProcessPkt(p1, rpRej);
				List<byte[]> outRej = DrainOutgoingPackets(p1);
				Assert(CountItem(p1, 34477) == 1 && pet.EquipForges[5] == 0 && HasAC23Unlock15(outRej),
					"210c Non-enhanceable saddle " + nonEnhanceable[i] + " rejected without consuming 34477 and emitted AC 23,15");
			}

			// 3. Cap +200 guard: +80->+81 now succeeds, while +200 is blocked without consuming pill and emits AC 23,15
			pet.EquipIds[5] = 25535;
			pet.EquipForges[5] = 80;
			p1.Inv.AddItem((ushort)34477, 1); // keep 1 pill remaining after +80->+81 for downstream steps
			pillSlot = FindSlot(p1, 34477);
			DrainOutgoingPackets(p1);
			{
				RecievePacket rp81 = new RecievePacket(new byte[] { 244, 68, 4, 0, 23, 136, pillSlot, pet.Slot });
				rp81.Unpack8();
				ac23.ProcessPkt(p1, rp81);
			}
			List<byte[]> out81 = DrainOutgoingPackets(p1);
			Assert(CountItem(p1, 34477) == 1 && pet.EquipForges[5] == 81 && HasAC23Unlock15(out81),
				"210d Saddle enhanced cleanly past old +80 cap (80->81) and emitted AC 23,15");

			pet.EquipForges[5] = 200;
			pillSlot = FindSlot(p1, 34477);
			DrainOutgoingPackets(p1);
			{
				RecievePacket rpCap = new RecievePacket(new byte[] { 244, 68, 4, 0, 23, 136, pillSlot, pet.Slot });
				rpCap.Unpack8();
				ac23.ProcessPkt(p1, rpCap);
			}
			List<byte[]> outCap = DrainOutgoingPackets(p1);
			Assert(CountItem(p1, 34477) == 1 && pet.EquipForges[5] == 200 && HasAC23Unlock15(outCap),
				"210d Saddle at cap +200 blocked without consuming 34477 and emitted AC 23,15");

			// 4. In-battle guard: blocked without consuming pill, emits AC 23,15
			pet.EquipForges[5] = 5;
			List<NpcInfo> wildMobs = new List<NpcInfo>();
			wildMobs.Add(NpcDatLoader.Get(17000));
			BattleManager.StartWildBattle(p1, wildMobs, 10003);
			Assert(BattleManager.IsInBattle(p1.CharID), "210e Entered battle for AC 23,136 guard test");
			pillSlot = FindSlot(p1, 34477);
			DrainOutgoingPackets(p1);
			{
				RecievePacket rpBat = new RecievePacket(new byte[] { 244, 68, 4, 0, 23, 136, pillSlot, pet.Slot });
				rpBat.Unpack8();
				ac23.ProcessPkt(p1, rpBat);
			}
			List<byte[]> outBat = DrainOutgoingPackets(p1);
			Assert(CountItem(p1, 34477) == 1 && pet.EquipForges[5] == 5 && HasAC23Unlock15(outBat),
				"210e In-battle AC 23,136 blocked without consuming 34477 and emitted AC 23,15");
			BattleManager.ForceClear(p1.CharID);

			// 5. Unequip & re-equip saddle + DB reload preserves EquipForges[5]
			pillSlot = FindSlot(p1, 34477);
			DrainOutgoingPackets(p1);
			{
				RecievePacket rpPost = new RecievePacket(new byte[] { 244, 68, 4, 0, 23, 136, pillSlot, pet.Slot });
				rpPost.Unpack8();
				ac23.ProcessPkt(p1, rpPost);
			}
			DrainOutgoingPackets(p1);
			Assert(CountItem(p1, 34477) == 0 && pet.EquipForges[5] == 6,
				"210f Post-battle AC 23,136 consumed last pill and enhanced EquipForges[5] 5->6");

			Assert(AC23.ProcessPetUnequip(p1, pet.Slot, 6, 10), "210f Unequipped enhanced saddle to bag");
			byte saddleBagSlot = FindSlot(p1, 25535);
			Assert(pet.EquipIds[5] == 0 && saddleBagSlot >= 1 && p1.Inv[saddleBagSlot].Forge == 6,
				"210f Unequipped 25535 in bag retained Forge=6");

			Assert(AC23.ProcessPetEquip(p1, pet.Slot, saddleBagSlot), "210f Re-equipped enhanced saddle onto pet");
			Assert(pet.EquipIds[5] == 25535 && pet.EquipForges[5] == 6,
				"210f Re-equipped pet saddle retained EquipForges[5]=6");

			List<PetData> dbPets = c.Cdb.LoadPets(c.Cid1);
			Assert(dbPets != null && dbPets.Count == 1 && dbPets[0].EquipIds != null &&
				dbPets[0].EquipIds[5] == 25535 && dbPets[0].EquipForges != null && dbPets[0].EquipForges[5] == 6,
				"210f DB LoadPets preserved saddle 25535 and EquipForges[5]=6");
		}
		finally
		{
			BattleManager.ForceClear(p1.CharID);
			p1.DismountPet(false);
			ClearAllPets(p1);
			ClearBag(p1);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T212_Mall_AuditGapAC23SubcodesAndType26Boxes(Phase4Ctx c)
	{
		Console.WriteLine("[T212] Layer-2 audit gap AC 23 / AC 62 subcodes (74/76/82/91/92-94/105/109/112/120/134/181 & 62,34/50) + battle guard");
		Player p1 = c.P1;
		AC23 ac23 = new AC23();
		AC62 ac62 = new AC62();
		ushort prevFloor = (p1.Tent != null) ? p1.Tent.FloorColor : (ushort)1;
		ushort prevWall = (p1.Tent != null) ? p1.Tent.WallColor : (ushort)1;
		ushort prevTentType = (p1.Tent != null) ? p1.Tent.TentType : (ushort)36002;
		int prevRemoteSec = p1.RemoteRemainingSec;
		BattleManager.ForceClear(p1.CharID);
		RemoteControlManager.ClearPlayer(p1.CharID);
		ClearAllPets(p1);
		ClearBag(p1);
		DrainOutgoingPackets(p1);

		try
		{
			// 212a. AC 23, 120 (1B bagSlot) Type=26 packs (35100, 35107) & AC 23, 74 (1B bagSlot) 34078 糖果袋
			Assert(p1.Inv.AddItem((ushort)35100, 1) > 0, "212a Added 35100 練功組合包");
			byte s35100 = FindSlot(p1, 35100);
			DrainOutgoingPackets(p1);
			{
				RecievePacket rp = new RecievePacket(new byte[] { 244, 68, 3, 0, 23, 120, s35100 });
				rp.Unpack8();
				ac23.ProcessPkt(p1, rp);
			}
			List<byte[]> out35100 = DrainOutgoingPackets(p1);
			Assert(CountItem(p1, 35100) == 0 && CountItem(p1, 34181) >= 1 && CountItem(p1, 34101) >= 1 && CountItem(p1, 34193) >= 1,
				"212a AC 23,120 (1B slot) opened 35100 and granted 34181/34101/34193");
			Assert(HasAC23Unlock15(out35100), "212a AC 23,120 (35100) emitted AC 23,15 unlock");

			ClearBag(p1);
			Assert(p1.Inv.AddItem((ushort)35107, 1) > 0, "212a Added 35107 女僕衣著包");
			byte s35107 = FindSlot(p1, 35107);
			DrainOutgoingPackets(p1);
			{
				RecievePacket rp = new RecievePacket(new byte[] { 244, 68, 3, 0, 23, 120, s35107 });
				rp.Unpack8();
				ac23.ProcessPkt(p1, rp);
			}
			List<byte[]> out35107 = DrainOutgoingPackets(p1);
			Assert(CountItem(p1, 35107) == 0 && CountItem(p1, 34177) >= 1 && CountItem(p1, 34176) >= 1 && CountItem(p1, 34175) >= 1,
				"212a AC 23,120 (1B slot) opened 35107 and granted 34177/34176/34175");
			Assert(HasAC23Unlock15(out35107), "212a AC 23,120 (35107) emitted AC 23,15 unlock");

			ClearBag(p1);
			Assert(p1.Inv.AddItem((ushort)34078, 1) > 0, "212a Added 34078 糖果袋");
			byte s34078 = FindSlot(p1, 34078);
			DrainOutgoingPackets(p1);
			{
				RecievePacket rp = new RecievePacket(new byte[] { 244, 68, 3, 0, 23, 74, s34078 });
				rp.Unpack8();
				ac23.ProcessPkt(p1, rp);
			}
			List<byte[]> out34078 = DrainOutgoingPackets(p1);
			int candyReward = CountItem(p1, 33054) + CountItem(p1, 34121) + CountItem(p1, 34119) + CountItem(p1, 34120);
			Assert(CountItem(p1, 34078) == 0 && candyReward >= 1,
				"212a AC 23,74 (1B slot) opened 34078 and granted candy/jelly reward");
			Assert(HasAC23Unlock15(out34078), "212a AC 23,74 emitted AC 23,15 unlock");

			// 212b. AC 23, 105 mode=2 (34198 還原寶盒) & mode=1 (34167 針線包)
			ClearBag(p1);
			Assert(p1.Inv.AddItem((ushort)34198, 2) > 0, "212b Added 34198 x2");
			Assert(p1.Inv.AddItem((ushort)21213, 1) > 0, "212b Added 21213 equip");
			byte boxSlot = FindSlot(p1, 34198);
			byte eqSlot = FindSlot(p1, 21213);
			p1.Inv[eqSlot].Forge = 5;
			p1.Inv[eqSlot].SocketID = 61044;
			p1.Inv[eqSlot].SewID = 10002;
			p1.Inv[eqSlot].Damage = 10;
			DrainOutgoingPackets(p1);
			{
				RecievePacket rp = new RecievePacket(new byte[] { 244, 68, 5, 0, 23, 105, 2, boxSlot, eqSlot });
				rp.Unpack8();
				ac23.ProcessPkt(p1, rp);
			}
			List<byte[]> outRestore = DrainOutgoingPackets(p1);
			byte eqSlotAfter = FindSlot(p1, 21213);
			Assert(CountItem(p1, 34198) == 1 && eqSlotAfter >= 1 &&
				p1.Inv[eqSlotAfter].Forge == 0 && p1.Inv[eqSlotAfter].SocketID == 0 &&
				p1.Inv[eqSlotAfter].BombID == 0 && p1.Inv[eqSlotAfter].SewID == 0 && p1.Inv[eqSlotAfter].Damage == 0,
				"212b AC 23,105 mode=2 consumed 1x 34198 and cleared Forge/SocketID/BombID/SewID/Damage to 0");
			Assert(outRestore.Exists(delegate(byte[] b) { return b.Length >= 6 && b[4] == 23 && b[5] == 6; }),
				"212b AC 23,105 mode=2 emitted AC 23,6 slot refresh");
			Assert(HasAC23Unlock15(outRestore), "212b AC 23,105 mode=2 emitted AC 23,15 unlock");

			// Clean equipment rejected without consuming 34198
			boxSlot = FindSlot(p1, 34198);
			DrainOutgoingPackets(p1);
			{
				RecievePacket rp = new RecievePacket(new byte[] { 244, 68, 5, 0, 23, 105, 2, eqSlotAfter, boxSlot });
				rp.Unpack8();
				ac23.ProcessPkt(p1, rp);
			}
			List<byte[]> outCleanRej = DrainOutgoingPackets(p1);
			Assert(CountItem(p1, 34198) == 1 && HasAC23Unlock15(outCleanRej),
				"212b AC 23,105 mode=2 rejected clean equipment without consuming 34198 and emitted AC 23,15");

			// mode=1 sewing kit (34167) with two body armors (21213 + 21174)
			ClearBag(p1);
			Assert(p1.Inv.AddItem((ushort)21213, 1) > 0 && p1.Inv.AddItem((ushort)21174, 1) > 0 && p1.Inv.AddItem((ushort)34167, 1) > 0,
				"212b Added 21213, 21174, 34167 for mode=1 sew");
			byte sBase = FindSlot(p1, 21213);
			byte sLook = FindSlot(p1, 21174);
			byte sKit = FindSlot(p1, 34167);
			DrainOutgoingPackets(p1);
			{
				RecievePacket rp = new RecievePacket(new byte[] { 244, 68, 6, 0, 23, 105, 1, sBase, sLook, sKit });
				rp.Unpack8();
				ac23.ProcessPkt(p1, rp);
			}
			List<byte[]> outSew = DrainOutgoingPackets(p1);
			byte sBaseAfter = FindSlot(p1, 21213);
			Assert(CountItem(p1, 34167) == 0 && CountItem(p1, 21174) == 0 && sBaseAfter >= 1 && p1.Inv[sBaseAfter].SewID == 21174,
				"212b AC 23,105 mode=1 sewed 21174 look onto 21213 and consumed 34167 + 21174");
			Assert(HasAC23Unlock15(outSew), "212b AC 23,105 mode=1 emitted AC 23,15 unlock");

			// 212c. AC 23, 109 (34169 竹蜻蜓) missing target safely keeps item & emits AC 23,15
			ClearBag(p1);
			Assert(p1.Inv.AddItem((ushort)34169, 1) > 0, "212c Added 34169 竹蜻蜓");
			DrainOutgoingPackets(p1);
			{
				byte[] nameBytes = System.Text.Encoding.ASCII.GetBytes("NoSuchTargetPlayer999");
				byte[] raw = new byte[6 + 1 + nameBytes.Length];
				raw[0] = 244; raw[1] = 68;
				ushort plen = (ushort)(2 + 1 + nameBytes.Length);
				raw[2] = (byte)(plen & 0xFF); raw[3] = (byte)((plen >> 8) & 0xFF);
				raw[4] = 23; raw[5] = 109;
				raw[6] = (byte)nameBytes.Length;
				Buffer.BlockCopy(nameBytes, 0, raw, 7, nameBytes.Length);
				RecievePacket rp = new RecievePacket(raw);
				rp.Unpack8();
				ac23.ProcessPkt(p1, rp);
			}
			List<byte[]> outCop = DrainOutgoingPackets(p1);
			Assert(CountItem(p1, 34169) == 1 && HasAC23Unlock15(outCop),
				"212c AC 23,109 unknown target kept 34169 unconsumed and emitted AC 23,15");

			// 212d. AC 23, 94 / 92 / 93 (34022 帳篷調色盤 & 34160 造型黏土)
			ClearBag(p1);
			Assert(p1.Inv.AddItem((ushort)34022, 2) > 0 && p1.Inv.AddItem((ushort)34160, 2) > 0,
				"212d Added 34022 x2 and 34160 x2");
			byte sPal = FindSlot(p1, 34022);
			DrainOutgoingPackets(p1);
			{
				RecievePacket rp = new RecievePacket(new byte[] { 244, 68, 4, 0, 23, 94, sPal, 1 });
				rp.Unpack8();
				ac23.ProcessPkt(p1, rp);
			}
			List<byte[]> out94Pal = DrainOutgoingPackets(p1);
			Assert(CountItem(p1, 34022) == 1 && HasAC23Unlock15(out94Pal),
				"212d AC 23,94 mode=1 processed 34022 and emitted AC 23,15");

			sPal = FindSlot(p1, 34022);
			DrainOutgoingPackets(p1);
			{
				RecievePacket rp = new RecievePacket(new byte[] { 244, 68, 6, 0, 23, 92, sPal, 3, (byte)(34022 & 0xFF), (byte)((34022 >> 8) & 0xFF) });
				rp.Unpack8();
				ac23.ProcessPkt(p1, rp);
			}
			List<byte[]> out92Pal = DrainOutgoingPackets(p1);
			Assert(CountItem(p1, 34022) == 0 && HasAC23Unlock15(out92Pal),
				"212d AC 23,92 applied 34022 color and emitted AC 23,15");

			byte sClay = FindSlot(p1, 34160);
			DrainOutgoingPackets(p1);
			{
				RecievePacket rp = new RecievePacket(new byte[] { 244, 68, 4, 0, 23, 94, sClay, 2 });
				rp.Unpack8();
				ac23.ProcessPkt(p1, rp);
			}
			List<byte[]> out94Clay = DrainOutgoingPackets(p1);
			Assert(CountItem(p1, 34160) == 1 && HasAC23Unlock15(out94Clay),
				"212d AC 23,94 mode=2 processed 34160 and emitted AC 23,15");

			sClay = FindSlot(p1, 34160);
			DrainOutgoingPackets(p1);
			{
				RecievePacket rp = new RecievePacket(new byte[] { 244, 68, 6, 0, 23, 93, sClay, 3, (byte)(34160 & 0xFF), (byte)((34160 >> 8) & 0xFF) });
				rp.Unpack8();
				ac23.ProcessPkt(p1, rp);
			}
			List<byte[]> out93Clay = DrainOutgoingPackets(p1);
			Assert(CountItem(p1, 34160) == 0 && HasAC23Unlock15(out93Clay),
				"212d AC 23,93 applied 34160 tent type and emitted AC 23,15");

			// 212e. AC 23,76 / 23,82 / 23,112 / 62,34 / 23,91 / 23,134 / 23,181 / 62,50 + battle guard
			ClearBag(p1);
			// 23, 76: 34058 遙控器
			p1.RemoteRemainingSec = 600;
			Assert(p1.Inv.AddItem((ushort)34058, 1) > 0, "212e Added 34058 遙控器");
			byte sRem = FindSlot(p1, 34058);
			DrainOutgoingPackets(p1);
			{
				RecievePacket rp = new RecievePacket(new byte[] { 244, 68, 3, 0, 23, 76, sRem });
				rp.Unpack8();
				ac23.ProcessPkt(p1, rp);
			}
			List<byte[]> out76 = DrainOutgoingPackets(p1);
			Assert(RemoteControlManager.IsRemoteActive(p1.CharID) && CountItem(p1, 34058) == 1 && HasAC23Unlock15(out76),
				"212e AC 23,76 activated remote control without consuming 34058 and emitted AC 23,15");
			RemoteControlManager.ClearPlayer(p1.CharID);

			// 23, 82: alternate item use (35108 傢俱組合包)
			Assert(p1.Inv.AddItem((ushort)35108, 1) > 0, "212e Added 35108 for AC 23,82");
			byte sAlt = FindSlot(p1, 35108);
			DrainOutgoingPackets(p1);
			{
				RecievePacket rp = new RecievePacket(new byte[] { 244, 68, 6, 0, 23, 82, sAlt, 1, 0, 0 });
				rp.Unpack8();
				ac23.ProcessPkt(p1, rp);
			}
			List<byte[]> out82 = DrainOutgoingPackets(p1);
			Assert(CountItem(p1, 35108) == 0 && CountItem(p1, 39091) >= 1 && CountItem(p1, 39083) >= 1 && HasAC23Unlock15(out82),
				"212e AC 23,82 opened 35108 via alternate use and emitted AC 23,15");

			// 23, 112 & 62, 34: 34194 包裝盒 (safe non-consume) & 34059 轉蛋 (open box)
			ClearBag(p1);
			Assert(p1.Inv.AddItem((ushort)34194, 1) > 0 && p1.Inv.AddItem((ushort)34059, 1) > 0,
				"212e Added 34194 & 34059");
			byte sPack = FindSlot(p1, 34194);
			byte sGacha = FindSlot(p1, 34059);
			DrainOutgoingPackets(p1);
			{
				RecievePacket rp = new RecievePacket(new byte[] { 244, 68, 5, 0, 23, 112, 1, sPack, sGacha });
				rp.Unpack8();
				ac23.ProcessPkt(p1, rp);
			}
			List<byte[]> out112 = DrainOutgoingPackets(p1);
			Assert(CountItem(p1, 34194) == 1 && HasAC23Unlock15(out112),
				"212e AC 23,112 safely kept 34194 unconsumed and emitted AC 23,15");

			DrainOutgoingPackets(p1);
			{
				RecievePacket rp = new RecievePacket(new byte[] { 244, 68, 3, 0, 62, 34, sPack });
				rp.Unpack8();
				ac62.ProcessPkt(p1, rp);
			}
			List<byte[]> out62_34p = DrainOutgoingPackets(p1);
			Assert(CountItem(p1, 34194) == 1 && HasAC23Unlock15(out62_34p),
				"212e AC 62,34 (34194) safely kept 34194 unconsumed and emitted AC 23,15");

			DrainOutgoingPackets(p1);
			{
				RecievePacket rp = new RecievePacket(new byte[] { 244, 68, 3, 0, 62, 34, sGacha });
				rp.Unpack8();
				ac62.ProcessPkt(p1, rp);
			}
			List<byte[]> out62_34g = DrainOutgoingPackets(p1);
			int gachaReward = CountItem(p1, 34146) + CountItem(p1, 34101) + CountItem(p1, 34137) + CountItem(p1, 34105) + CountItem(p1, 34269);
			Assert(CountItem(p1, 34059) == 0 && gachaReward >= 1 && HasAC23Unlock15(out62_34g),
				"212e AC 62,34 (34059) opened gacha, granted reward, and emitted AC 23,15");

			// 23, 91: 34017 狗骨頭 (0B payload)
			ClearBag(p1);
			Assert(p1.Inv.AddItem((ushort)34017, 1) > 0, "212e Added 34017 狗骨頭");
			PetData bonePet = new PetData();
			bonePet.NpcID = 17001;
			bonePet.Name = "BoneTestPet";
			bonePet.Level = 10;
			bonePet.Con = 20;
			bonePet.Amity = 60;
			bonePet.EnsureArrays();
			bonePet.CurHP = 1;
			Assert(p1.AddPet(bonePet, false), "212e Added pet for 34017");
			p1.SetActivePet(bonePet.Slot, false);
			DrainOutgoingPackets(p1);
			{
				RecievePacket rp = new RecievePacket(new byte[] { 244, 68, 2, 0, 23, 91 });
				rp.Unpack8();
				ac23.ProcessPkt(p1, rp);
			}
			List<byte[]> out91 = DrainOutgoingPackets(p1);
			Assert(CountItem(p1, 34017) == 0 && bonePet.CurHP == bonePet.FullHP && bonePet.Amity == 62 && HasAC23Unlock15(out91),
				"212e AC 23,91 consumed 34017, restored pet HP, Amity 60->62, and emitted AC 23,15");

			// 23, 134 (34399 燃料儲存罐), 23, 181, 62, 50 (34106 超級手提包)
			Assert(p1.Inv.AddItem((ushort)34399, 1) > 0, "212e Added 34399 燃料儲存罐");
			byte sFuel = FindSlot(p1, 34399);
			DrainOutgoingPackets(p1);
			{
				RecievePacket rp = new RecievePacket(new byte[] { 244, 68, 4, 0, 23, 134, 1, sFuel });
				rp.Unpack8();
				ac23.ProcessPkt(p1, rp);
			}
			List<byte[]> out134 = DrainOutgoingPackets(p1);
			Assert(CountItem(p1, 34399) == 1 && HasAC23Unlock15(out134),
				"212e AC 23,134 safely kept 34399 unconsumed and emitted AC 23,15");

			DrainOutgoingPackets(p1);
			{
				RecievePacket rp = new RecievePacket(new byte[] { 244, 68, 3, 0, 23, 181, sFuel });
				rp.Unpack8();
				ac23.ProcessPkt(p1, rp);
			}
			List<byte[]> out181 = DrainOutgoingPackets(p1);
			Assert(CountItem(p1, 34399) == 1 && HasAC23Unlock15(out181),
				"212e AC 23,181 safely unlocked with AC 23,15");

			DrainOutgoingPackets(p1);
			{
				RecievePacket rp = new RecievePacket(new byte[] { 244, 68, 2, 0, 62, 50 });
				rp.Unpack8();
				ac62.ProcessPkt(p1, rp);
			}
			List<byte[]> out62_50 = DrainOutgoingPackets(p1);
			Assert(HasAC23Unlock15(out62_50), "212e AC 62,50 emitted AC 23,15 unlock");

			// In-battle IsPlayerBusy guard for all new AC 23 & AC 62 bag subcodes
			ClearBag(p1);
			Assert(p1.Inv.AddItem((ushort)35100, 1) > 0 && p1.Inv.AddItem((ushort)34078, 1) > 0 &&
				p1.Inv.AddItem((ushort)34059, 1) > 0 && p1.Inv.AddItem((ushort)34017, 1) > 0,
				"212e Added items for battle guard test");
			byte bs35100 = FindSlot(p1, 35100);
			byte bs34078 = FindSlot(p1, 34078);
			byte bs34059 = FindSlot(p1, 34059);
			List<NpcInfo> wildMobs = new List<NpcInfo>();
			wildMobs.Add(NpcDatLoader.Get(17000));
			BattleManager.StartWildBattle(p1, wildMobs, 10003);
			Assert(BattleManager.IsInBattle(p1.CharID), "212e Entered battle for busy guard verification");

			byte[][] battleAc23Pkts = new byte[][]
			{
				new byte[] { 244, 68, 3, 0, 23, 120, bs35100 },
				new byte[] { 244, 68, 3, 0, 23, 74, bs34078 },
				new byte[] { 244, 68, 5, 0, 23, 105, 2, bs35100, bs34078 },
				new byte[] { 244, 68, 2, 0, 23, 109 },
				new byte[] { 244, 68, 4, 0, 23, 94, bs35100, 1 },
				new byte[] { 244, 68, 4, 0, 23, 92, bs35100, 1 },
				new byte[] { 244, 68, 4, 0, 23, 93, bs35100, 1 },
				new byte[] { 244, 68, 3, 0, 23, 76, bs35100 },
				new byte[] { 244, 68, 6, 0, 23, 82, bs35100, 1, 0, 0 },
				new byte[] { 244, 68, 5, 0, 23, 112, 1, bs35100, bs34078 },
				new byte[] { 244, 68, 2, 0, 23, 91 },
				new byte[] { 244, 68, 4, 0, 23, 134, 1, bs35100 },
				new byte[] { 244, 68, 3, 0, 23, 181, bs35100 }
			};
			for (int bi = 0; bi < battleAc23Pkts.Length; bi++)
			{
				DrainOutgoingPackets(p1);
				RecievePacket rp = new RecievePacket(battleAc23Pkts[bi]);
				rp.Unpack8();
				ac23.ProcessPkt(p1, rp);
				List<byte[]> bout = DrainOutgoingPackets(p1);
				Assert(HasAC23Unlock15(bout), "212e In-battle AC 23," + battleAc23Pkts[bi][5] + " blocked and emitted AC 23,15");
			}

			byte[][] battleAc62Pkts = new byte[][]
			{
				new byte[] { 244, 68, 3, 0, 62, 34, bs34059 },
				new byte[] { 244, 68, 2, 0, 62, 50 }
			};
			for (int bi = 0; bi < battleAc62Pkts.Length; bi++)
			{
				DrainOutgoingPackets(p1);
				RecievePacket rp = new RecievePacket(battleAc62Pkts[bi]);
				rp.Unpack8();
				ac62.ProcessPkt(p1, rp);
				List<byte[]> bout = DrainOutgoingPackets(p1);
				Assert(HasAC23Unlock15(bout), "212e In-battle AC 62," + battleAc62Pkts[bi][5] + " blocked and emitted AC 23,15");
			}
			Assert(CountItem(p1, 35100) == 1 && CountItem(p1, 34078) == 1 && CountItem(p1, 34059) == 1 && CountItem(p1, 34017) == 1,
				"212e In-battle guard consumed zero items across all new subcodes");
		}
		finally
		{
			BattleManager.ForceClear(p1.CharID);
			RemoteControlManager.ClearPlayer(p1.CharID);
			p1.RemoteRemainingSec = prevRemoteSec;
			if (p1.Tent != null)
			{
				p1.Tent.FloorColor = prevFloor;
				p1.Tent.WallColor = prevWall;
				p1.Tent.TentType = prevTentType;
			}
			ClearAllPets(p1);
			ClearBag(p1);
			DrainOutgoingPackets(p1);
		}
	}

	public static void T275_MallBox_AC23_AuditFixes_34477_34269_34017_SnackCap(Phase4Ctx c)
	{
		Console.WriteLine("[T275] MallBoxHelper & AC23 Audit Regression (34477 non-enhanceable saddle, 34269 pet dirty persist, 34017 full-cap guard, Type==20 snack cap)");
		Player p1 = c.P1;
		AC23 ac23 = new AC23();
		Action<uint, Player> prevDirty = Player.OnPlayerDirty;
		int dirtyCalls = 0;
		uint lastDirtyCharId = 0u;
		try
		{
			ClearBag(p1);
			ClearAllPets(p1);

			// 275a. 34477 via MallBoxHelper.TryUseFunctionalItem rejects non-enhanceable saddles (25214/25540) without consuming
			PetData pet = new PetData();
			pet.NpcID = 17001;
			pet.Name = "AuditSaddlePet";
			pet.Level = 50;
			pet.Str = 60;
			pet.Con = 40;
			pet.Agi = 40;
			pet.EnsureArrays();
			pet.CurHP = pet.FullHP;
			pet.CurSP = pet.FullSP;
			Assert(p1.AddPet(pet, false), "275a Added test pet");
			p1.SetActivePet(pet.Slot, false);

			ushort[] nonEnhanceable = new ushort[] { 25214, 25540 };
			Assert(p1.Inv.AddItem((ushort)34477, 1) == 1, "275a Added 34477 x1");
			for (int i = 0; i < nonEnhanceable.Length; i++)
			{
				pet.EquipIds[5] = nonEnhanceable[i];
				pet.EquipForges[5] = 0;
				byte slot34477 = FindSlot(p1, 34477);
				Assert(slot34477 >= 1, "275a Located 34477 in bag");
				DrainOutgoingPackets(p1);
				bool handled = MallBoxHelper.TryUseFunctionalItem(p1, slot34477, 34477, pet.Slot);
				List<byte[]> outPkts = DrainOutgoingPackets(p1);
				Assert(handled && HasAC23Unlock15(outPkts) && CountItem(p1, 34477) == 1 && pet.EquipForges[5] == 0,
					"275a TryUseFunctionalItem(34477) rejected non-enhanceable saddle " + nonEnhanceable[i] + " without consuming");
			}
			ClearBag(p1);

			// 275b. 34269 / 34350 pet Potential pill persists player inventory via OnPlayerDirty and respects Potential=12 cap
			Player.OnPlayerDirty = delegate(uint cid, Player pl)
			{
				dirtyCalls++;
				lastDirtyCharId = cid;
				if (prevDirty != null) prevDirty(cid, pl);
			};
			pet.Potential = 0;
			Assert(p1.Inv.AddItem((ushort)34269, 1) == 1, "275b Added 34269 x1");
			byte s34269 = FindSlot(p1, 34269);
			dirtyCalls = 0;
			lastDirtyCharId = 0u;
			DrainOutgoingPackets(p1);
			Assert(MallBoxHelper.TryUsePotentialPill(p1, s34269, pet.Slot), "275b TryUsePotentialPill(34269) handled");
			List<byte[]> outPot = DrainOutgoingPackets(p1);
			Assert(pet.Potential == 1 && CountItem(p1, 34269) == 0 && HasAC23Unlock15(outPot),
				"275b 34269 raised pet Potential 0->1 and consumed pill");
			Assert(dirtyCalls >= 1 && lastDirtyCharId == p1.CharID,
				"275b Pet potential pill triggered Player.OnPlayerDirty for inventory persistence");

			// Potential cap 12 guard: 34350 must NOT be consumed
			pet.Potential = 12;
			Assert(p1.Inv.AddItem((ushort)34350, 1) == 1, "275b Added 34350 x1");
			byte s34350 = FindSlot(p1, 34350);
			DrainOutgoingPackets(p1);
			Assert(MallBoxHelper.TryUsePotentialPill(p1, s34350, pet.Slot), "275b TryUsePotentialPill(34350) handled at cap 12");
			Assert(pet.Potential == 12 && CountItem(p1, 34350) == 1 && HasAC23Unlock15(DrainOutgoingPackets(p1)),
				"275b 34350 rejected at pet Potential=12 without consuming");
			ClearBag(p1);

			// 275c. AC 23, 91 (34017 狗骨頭): do not consume when CurHP == FullHP and Amity == MaxAmity (100)
			pet.CurHP = pet.FullHP;
			pet.Amity = PetData.MaxAmity;
			Assert(p1.Inv.AddItem((ushort)34017, 1) == 1, "275c Added 34017 x1");
			DrainOutgoingPackets(p1);
			RecievePacket pktBoneFull = new RecievePacket(new byte[] { 244, 68, 2, 0, 23, 91 });
			pktBoneFull.Unpack8();
			ac23.ProcessPkt(p1, pktBoneFull);
			Assert(CountItem(p1, 34017) == 1 && pet.Amity == PetData.MaxAmity && HasAC23Unlock15(DrainOutgoingPackets(p1)),
				"275c AC 23,91 did not consume 34017 when pet CurHP==FullHP and Amity==100");

			// When Amity < 100 (even with FullHP), 34017 is consumed and raises Amity to 100
			pet.Amity = 99;
			DrainOutgoingPackets(p1);
			RecievePacket pktBoneUse = new RecievePacket(new byte[] { 244, 68, 2, 0, 23, 91 });
			pktBoneUse.Unpack8();
			ac23.ProcessPkt(p1, pktBoneUse);
			Assert(CountItem(p1, 34017) == 0 && pet.Amity == PetData.MaxAmity && HasAC23Unlock15(DrainOutgoingPackets(p1)),
				"275c AC 23,91 consumed 34017 when Amity=99 and raised Amity to 100");
			ClearBag(p1);

			// 275d. Type == 20 companion snack (27025) respects SnackCount cap 1200 without consuming
			ItemPriceInfo snackInfo = ItemDatLoader.Get(27025);
			if (snackInfo != null && snackInfo.ExclusiveNpcID > 0)
			{
				pet.NpcID = snackInfo.ExclusiveNpcID;
			}
			pet.SnackCount = PetData.MaxCompanionSnackCount;
			ushort strBeforeSnack = pet.Str;
			ushort intBeforeSnack = pet.Int;
			Assert(p1.Inv.AddItem((ushort)27025, 1) == 1, "275d Added 27025 x1");
			byte s27025 = FindSlot(p1, 27025);
			DrainOutgoingPackets(p1);
			bool handledSnack = MallBoxHelper.TryUseFunctionalItem(p1, s27025, 27025, pet.Slot);
			Assert(handledSnack && CountItem(p1, 27025) == 1 && pet.SnackCount == PetData.MaxCompanionSnackCount
				&& pet.Str == strBeforeSnack && pet.Int == intBeforeSnack && HasAC23Unlock15(DrainOutgoingPackets(p1)),
				"275d Companion snack 27025 blocked at SnackCount=1200 without consuming");
		}
		finally
		{
			Player.OnPlayerDirty = prevDirty;
			ClearAllPets(p1);
			ClearBag(p1);
			DrainOutgoingPackets(p1);
		}
		Console.WriteLine("  [PASS] T275_MallBox_AC23_AuditFixes_34477_34269_34017_SnackCap");
	}

	public static void T279_MallBox_SavedWarpMemoryChipDbRoundTrip(Phase4Ctx c)
	{
		Console.WriteLine("[T279] SavedWarp (37257 Memory Chip / 34006 Satellite Locator) DB Persistence via charstate");
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		CharacterDataBase cdb = c.Cdb;
		IMap prevMap = p1.CurMap;
		ushort prevX = p1.CurX;
		ushort prevY = p1.CurY;
		try
		{
			ClearBag(p1);
			p1.CurMap = new GenericMap(12000);
			p1.CurX = 640;
			p1.CurY = 480;
			p1.SavedWarpMapId = 0;
			p1.SavedWarpX = 0;
			p1.SavedWarpY = 0;

			Assert(p1.Inv.AddItem((ushort)37257, 1) == 1, "T279 Added 37257 x1");
			byte s37257 = FindSlot(p1, 37257);
			DrainOutgoingPackets(p1);
			Assert(MallBoxHelper.TryUseFunctionalItem(p1, s37257, 37257, 0), "T279 Used 37257 Memory Chip");
			Assert(p1.SavedWarpMapId == 12000 && p1.SavedWarpX == 640 && p1.SavedWarpY == 480,
				"T279 Recorded SavedWarp (12000, 640, 480)");

			Assert(cdb.WritePlayer(cid1, p1), "T279 WritePlayer persisted SavedWarp");

			p1.SavedWarpMapId = 0;
			p1.SavedWarpX = 0;
			p1.SavedWarpY = 0;
			cdb.LoadSavedWarp(cid1, p1);
			Assert(p1.SavedWarpMapId == 12000 && p1.SavedWarpX == 640 && p1.SavedWarpY == 480,
				"T279 LoadSavedWarp restored (12000, 640, 480) from MariaDB charstate");

			// Clear and verify deletion from charstate
			p1.SavedWarpMapId = 0;
			p1.SavedWarpX = 0;
			p1.SavedWarpY = 0;
			Assert(cdb.WritePlayer(cid1, p1), "T279 WritePlayer deleted empty SavedWarp");
			p1.SavedWarpMapId = 12345;
			cdb.LoadSavedWarp(cid1, p1);
			Assert(p1.SavedWarpMapId == 0 && p1.SavedWarpX == 0 && p1.SavedWarpY == 0,
				"T279 Cleared SavedWarp deleted cleanly from MariaDB charstate");
		}
		finally
		{
			p1.CurMap = prevMap;
			p1.CurX = prevX;
			p1.CurY = prevY;
			p1.SavedWarpMapId = 0;
			p1.SavedWarpX = 0;
			p1.SavedWarpY = 0;
			cdb.SaveSavedWarp(cid1, 0, 0, 0);
			ClearBag(p1);
			DrainOutgoingPackets(p1);
		}
		Console.WriteLine("  [PASS] T279_MallBox_SavedWarpMemoryChipDbRoundTrip");
	}

	public static void T281_Mall_DailyLuckyBagsRotationAndPurchase(Phase4Ctx c)
	{
		Console.WriteLine("[T281] Daily Mall 10 Random Lucky Bags Rotation, Pricing, Purchase & Persistence");
		Player p1 = c.P1;
		uint cid1 = c.Cid1;
		ClearBag(p1);

		string origDataDir = DailyMallManager.DataDir;
		string tmpDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "wlo_t280_daily_" + Guid.NewGuid().ToString("N"));
		System.IO.Directory.CreateDirectory(tmpDir);

		UserDataBase udb = new UserDataBase();
		TestEnv.ConfigureDb(udb);
		Type cGlobalType = typeof(AC75).Assembly.GetType("System.cGlobal");
		FieldInfo fiUdb = cGlobalType.GetField("gUserDataBase", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
		object prevUdb = fiUdb.GetValue(null);
		fiUdb.SetValue(null, udb);

		FieldInfo fiUa = typeof(Player).GetField("m_useracc", BindingFlags.Instance | BindingFlags.NonPublic);
		object prevUa = fiUa.GetValue(p1);
		byte prevSlot = p1.Slot;

		User testUsr = new User();
		testUsr.DataBaseID = cid1 - 10000u;
		testUsr.UserName = "phase4_t280_daily";
		testUsr.IM = 500;
		fiUa.SetValue(p1, testUsr);
		p1.Slot = 1;

		try
		{
			Assert(p1.CharID == cid1, "T280 Injected User preserves p1.CharID == cid1 (" + p1.CharID + ")");

			// 1. Candidate pool excludes permanent mall.csv items, only includes *福袋 with resolved jackpots
			HashSet<ushort> permIds = AC75.GetPermanentCatalogItemIds();
			List<ushort> pool = DailyMallManager.BuildCandidatePool();
			Assert(pool != null && pool.Count >= DailyMallManager.DailySlotCount,
				"T280 Candidate pool has >= 10 lucky bags (pool=" + (pool != null ? pool.Count : 0) + ")");

			bool sawTier49 = false, sawTier39 = false, sawTier29 = false;
			for (int i = 0; i < pool.Count; i++)
			{
				ushort bid = pool[i];
				Assert(!permIds.Contains(bid), "T280 Pool excludes permanent catalog item " + bid);
				ItemPriceInfo info = ItemDatLoader.Get(bid);
				Assert(info != null && !string.IsNullOrEmpty(info.Name) && info.Name.Trim().EndsWith("福袋", StringComparison.Ordinal),
					"T280 Pool item " + bid + " ends with 福袋");
				Assert(MallBoxHelper.IsBoxItem(bid), "T280 Pool item " + bid + " is box item");
				ushort[] jps = MallBoxHelper.GetResolvedJackpotItemIds(bid);
				Assert(jps != null && jps.Length > 0, "T280 Pool item " + bid + " has resolved jackpots");
				ushort tierPrice = DailyMallManager.DeterminePrice(bid, jps);
				Assert(tierPrice == 49 || tierPrice == 39 || tierPrice == 29,
					"T280 Pool item " + bid + " tiered price is 49/39/29 (got " + tierPrice + ")");
				if (tierPrice == 49) sawTier49 = true;
				else if (tierPrice == 39) sawTier39 = true;
				else if (tierPrice == 29) sawTier29 = true;
			}
			Assert(sawTier49 && sawTier39 && sawTier29,
				"T280 Auto tiered pricing covers all 3 tiers (49=" + sawTier49 + ", 39=" + sawTier39 + ", 29=" + sawTier29 + ")");

			// 2. Initialize for a fixed date -> 10 unique daily bags persisted to daily_mall_state.csv
			DateTime day1 = new DateTime(2026, 12, 22, 10, 0, 0);
			int initCount = DailyMallManager.Initialize(tmpDir, day1);
			Assert(initCount == DailyMallManager.DailySlotCount, "T280 Initialize drew 10 daily lucky bags (got " + initCount + ")");
			DailyMallManager.DailyMallSnapshot snap1 = DailyMallManager.GetSnapshot();
			Assert(snap1 != null && snap1.Items != null && snap1.Items.Count == 10 && snap1.DateKey == "2026-12-22" && snap1.RollIndex == 0,
				"T280 Snapshot matches 2026-12-22 roll=0 count=10");

			HashSet<ushort> day1Ids = new HashSet<ushort>();
			for (int i = 0; i < snap1.Items.Count; i++)
			{
				DailyMallManager.DailyLuckyBagEntry e = snap1.Items[i];
				Assert(day1Ids.Add(e.ItemID), "T280 No duplicate ItemID in daily batch: " + e.ItemID);
				Assert(e.Order == (ushort)(i + 1), "T280 Order is 1..10 (got " + e.Order + ")");
				Assert(e.Cost == 49 || e.Cost == 39 || e.Cost == 29, "T280 Daily item cost is 49/39/29");
				Assert(!permIds.Contains(e.ItemID), "T280 Daily item not in permanent catalog: " + e.ItemID);
			}

			// 3. AC75.CatalogPacket contains daily 10 (Tag=2, Category=3, Order=1..10) + permanent; GetMallCatalogSnapshot excludes daily
			List<MallCatalogEntry> permSnap = AC75.GetMallCatalogSnapshot();
			Assert(permSnap != null && permSnap.Count > 0, "T280 Permanent catalog snapshot non-empty");
			for (int i = 0; i < permSnap.Count; i++)
			{
				Assert(!day1Ids.Contains(permSnap[i].ItemID),
					"T280 AC75.GetMallCatalogSnapshot does not contain temporary daily bag " + permSnap[i].ItemID);
			}

			MethodInfo miCat = typeof(AC75).GetMethod("CatalogPacket", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
			SendPacket catPkt = (SendPacket)miCat.Invoke(null, null);
			byte[] catBuf = catPkt.Buffer;
			ushort catCount = BitConverter.ToUInt16(catBuf, 6);
			Assert(catCount == permSnap.Count + 10 && catCount == AC75.CatalogCount && catBuf.Length == 8 + catCount * 10,
				"T280 CatalogPacket count == permanent(" + permSnap.Count + ") + daily(10), got " + catCount);
			for (int idx = 0; idx < 10; idx++)
			{
				int off = 8 + idx * 10;
				ushort iid = BitConverter.ToUInt16(catBuf, off);
				byte cnt = catBuf[off + 2];
				ushort cost = BitConverter.ToUInt16(catBuf, off + 3);
				byte disc = catBuf[off + 5];
				byte tag = catBuf[off + 6];
				byte cat = catBuf[off + 7];
				ushort order = BitConverter.ToUInt16(catBuf, off + 8);
				Assert(iid == snap1.Items[idx].ItemID && cnt == 1 && cost == snap1.Items[idx].Cost &&
					disc == 0 && tag == 2 && cat == 3 && order == (ushort)(idx + 1),
					"T280 CatalogPacket daily slot #" + (idx + 1) + " wire fields exact (id=" + iid + ", tag=" + tag + ", cat=" + cat + ", order=" + order + ")");
			}

			// 4. Buy one of today's daily lucky bags via AC75, verify IM deduction, bag placement & MallBoxHelper open
			DailyMallManager.DailyLuckyBagEntry targetBag = snap1.Items[0];
			AC75 ac75 = new AC75();
			DrainOutgoingPackets(p1);
			byte[] buyBytes = BuildAC75BuyBytes(1, targetBag.ItemID, 3, 1, targetBag.Order);
			DispatchRawAC75(ac75, p1, buyBytes);
			int expectedIm = 500 - targetBag.Cost;
			Assert(p1.UserAcc.IM == expectedIm,
				"T280 AC75 buy deducted IM from 500 to " + expectedIm + " (got " + p1.UserAcc.IM + ")");
			Assert(HasAC75Receipt(DrainOutgoingPackets(p1), 1), "T280 AC75 buy emitted RECV 75,4 success=1");
			Assert(CountItem(p1, targetBag.ItemID) == 1, "T280 Bought daily bag " + targetBag.ItemID + " in inventory");

			byte bagSlot = FindSlot(p1, targetBag.ItemID);
			Assert(bagSlot >= 1 && bagSlot <= 50, "T280 Located daily bag in slot " + bagSlot);
			DrainOutgoingPackets(p1);
			bool opened = MallBoxHelper.TryOpenBox(p1, bagSlot, targetBag.ItemID);
			Assert(opened, "T280 MallBoxHelper.TryOpenBox succeeded on daily bag " + targetBag.ItemID);
			Assert(CountItem(p1, targetBag.ItemID) == 0, "T280 Daily bag consumed after opening");
			Assert(p1.Inv.unFilledCount < 50, "T280 Opening daily bag granted reward into inventory");

			// 5. ForceReroll(false) switches batch & persists; same-day Initialize restores exact batch; Tick(tomorrow) rotates
			DailyMallManager.DailyMallSnapshot snapReroll = DailyMallManager.ForceReroll(false);
			Assert(snapReroll != null && snapReroll.Items != null && snapReroll.Items.Count == 10 && snapReroll.RollIndex == 1,
				"T280 ForceReroll(false) incremented RollIndex to 1 with 10 items");
			int overlapCount = 0;
			for (int i = 0; i < snapReroll.Items.Count; i++)
			{
				if (day1Ids.Contains(snapReroll.Items[i].ItemID)) overlapCount++;
			}
			if (pool.Count >= 20)
			{
				Assert(overlapCount == 0, "T280 ForceReroll avoided previous 10 items when pool >= 20 (overlap=" + overlapCount + ")");
			}
			string statePath = System.IO.Path.Combine(tmpDir, DailyMallManager.StateFileName);
			Assert(System.IO.File.Exists(statePath), "T280 daily_mall_state.csv persisted to temp dir");

			// Re-initialize on same day -> must restore exact rerolled batch
			int restoredCount = DailyMallManager.Initialize(tmpDir, day1.AddHours(2));
			Assert(restoredCount == 10, "T280 Same-day re-Initialize restored 10 items");
			DailyMallManager.DailyMallSnapshot snapRestored = DailyMallManager.GetSnapshot();
			Assert(snapRestored.RollIndex == 1 && snapRestored.DateKey == "2026-12-22",
				"T280 Same-day re-Initialize preserved RollIndex=1");
			for (int i = 0; i < 10; i++)
			{
				Assert(snapRestored.Items[i].ItemID == snapReroll.Items[i].ItemID && snapRestored.Items[i].Cost == snapReroll.Items[i].Cost,
					"T280 Same-day re-Initialize restored exact item #" + (i + 1));
			}

			// Tick on same day -> no rotation
			Assert(!DailyMallManager.Tick(day1.AddHours(3)), "T280 Tick on same day did not rotate");

			// Tick on next day -> auto-rotates to 2026-12-23 with RollIndex == 0
			DateTime day2 = day1.AddDays(1);
			Assert(DailyMallManager.Tick(day2), "T280 Tick(tomorrow) triggered cross-day rotation");
			DailyMallManager.DailyMallSnapshot snapDay2 = DailyMallManager.GetSnapshot();
			Assert(snapDay2.DateKey == "2026-12-23" && snapDay2.RollIndex == 0 && snapDay2.Items.Count == 10,
				"T280 Cross-day rotation updated DateKey=2026-12-23, RollIndex=0, count=10");

			// Verify GM Web API GET /api/mall/daily
			GmApiResponse dailyResp = GmWebServer.HandleApiRequest("GET", "/api/mall/daily", null);
			Assert(dailyResp.StatusCode == 200 &&
				dailyResp.Body.IndexOf("\"date\":\"2026-12-23\"", StringComparison.Ordinal) >= 0 &&
				dailyResp.Body.IndexOf("\"items\":[", StringComparison.Ordinal) >= 0,
				"T281 GET /api/mall/daily returned 200 with rotated date and items");
		}
		finally
		{
			fiUa.SetValue(p1, prevUa);
			p1.Slot = prevSlot;
			fiUdb.SetValue(null, prevUdb);
			try
			{
				if (!string.IsNullOrEmpty(origDataDir))
				{
					DailyMallManager.Initialize(origDataDir, DateTime.Now);
				}
				else
				{
					AC75.SetDailyCatalog(null);
				}
			}
			catch
			{
				AC75.SetDailyCatalog(null);
			}
			try
			{
				if (System.IO.Directory.Exists(tmpDir))
				{
					System.IO.Directory.Delete(tmpDir, true);
				}
			}
			catch
			{
			}
			ClearBag(p1);
			DrainOutgoingPackets(p1);
		}
		Console.WriteLine("  [PASS] T281_Mall_DailyLuckyBagsRotationAndPurchase");
	}

	public static void T282_Item_CanisterReusesExistingOpenedSlot(Phase4Ctx c)
	{
		Console.WriteLine("[T282] HP/SP Canister Auto-Use Reuses Existing Opened Slot (lowest positive Charge)");
		Player p1 = c.P1;
		int origSp = p1.CurSP;
		ClearBag(p1);
		DrainOutgoingPackets(p1);

		try
		{
			PhxItemInfo canInfo = new PhxItemInfo { ItemID = 34340 }; // 強效補魔罐 (max 30000)

			// Slot 7: unopened stack x10 (Charge = 0)
			InvItem unopened = new InvItem();
			unopened.CopyFrom(canInfo);
			unopened.Ammt = 10;
			unopened.Charge = 0;
			p1.Inv.AddItem(unopened, 7, false);

			// Slot 20: opened canister with higher charge (25000)
			InvItem openedHigh = new InvItem();
			openedHigh.CopyFrom(canInfo);
			openedHigh.Ammt = 1;
			openedHigh.Charge = 25000;
			p1.Inv.AddItem(openedHigh, 20, false);

			// Slot 25: opened canister with lowest positive charge (between 1x and 2x FullSP so 2nd use depletes it)
			int fullSp = p1.FullSP;
			Assert(fullSp > 1, "T282 Player FullSP must be > 1");
			int initLowCharge = fullSp + (fullSp / 2);
			InvItem openedLow = new InvItem();
			openedLow.CopyFrom(canInfo);
			openedLow.Ammt = 1;
			openedLow.Charge = initLowCharge;
			p1.Inv.AddItem(openedLow, 25, false);

			// 1. Trigger use targeting unopened slot 7 -> must redirect to slot 25
			int need1 = fullSp;
			p1.CurSP = 0;
			DrainOutgoingPackets(p1);

			Assert(MallBoxHelper.TryUseFunctionalItem(p1, 7, 34340, 0), "T282 First use via slot 7 handled");
			Assert(p1.Inv[7] != null && p1.Inv[7].ItemID == 34340 && p1.Inv[7].Ammt == 10 && p1.Inv[7].Charge == 0,
				"T282 Unopened stack in slot 7 remained untouched (10, Charge=0)");
			Assert(p1.Inv[20] != null && p1.Inv[20].ItemID == 34340 && p1.Inv[20].Charge == 25000,
				"T282 Higher-charge slot 20 remained untouched (Charge=25000)");
			Assert(p1.Inv[25] != null && p1.Inv[25].ItemID == 34340 && p1.Inv[25].Charge == (initLowCharge - need1),
				"T282 Lowest-charge slot 25 consumed " + need1 + " -> " + (initLowCharge - need1));

			List<byte[]> out1 = DrainOutgoingPackets(p1);
			bool gotSync25 = out1.Exists(delegate(byte[] b)
			{
				return b.Length >= 8 && b[4] == 23 && b[5] == 208 && b[6] == 3 && b[7] == 25;
			});
			Assert(gotSync25, "T282 Emitted AC 23,208,3 targeting redirected slot 25");

			// 2. Drain again exceeding remaining charge of slot 25 -> must deplete & remove slot 25 without opening slot 7
			p1.CurSP = 0;
			DrainOutgoingPackets(p1);

			Assert(MallBoxHelper.TryUseFunctionalItem(p1, 7, 34340, 0), "T282 Second use via slot 7 handled");
			Assert(p1.Inv[25] == null || p1.Inv[25].ItemID == 0, "T282 Depleted slot 25 was removed");
			Assert(p1.Inv[7] != null && p1.Inv[7].ItemID == 34340 && p1.Inv[7].Ammt == 10 && p1.Inv[7].Charge == 0,
				"T282 Unopened stack in slot 7 still untouched after slot 25 depleted");
			Assert(p1.Inv[20] != null && p1.Inv[20].ItemID == 34340 && p1.Inv[20].Charge == 25000,
				"T282 Slot 20 still untouched after slot 25 depleted");
		}
		finally
		{
			ClearBag(p1);
			p1.CurSP = Math.Min(p1.FullSP, origSp);
			DrainOutgoingPackets(p1);
		}
		Console.WriteLine("  [PASS] T282_Item_CanisterReusesExistingOpenedSlot");
	}
}
