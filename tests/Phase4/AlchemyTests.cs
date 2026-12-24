using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using DataFiles;
using Game;
using Game.Code;
using Network;
using Server;
using Wonderland_Private_Server.ActionCodes;

// Domain: Alchemy (AC 23,14), Diamond Socketing, Equipment Forging & Un-socketing
static partial class Phase4Tests
{
	public static void T34_World_AlchemySocketAndForge(Phase4Ctx c)
	{
		Console.WriteLine("[Test 34] Alchemy Compound (23,14), Diamond Socketing, Forging & DB Persistence");
		Player p1 = c.P1;
		for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
		for (byte e = 1; e <= 6; e++) p1[e].Clear();

		AC23 ac23 = new AC23();

		// 1. Raw C->S AC 23, 14, 2, slot1, slot2 (10002 + 10002 -> must NOT swallow slot1!)
		p1.Inv.AddItem((ushort)10002, 1); // slot 1
		p1.Inv.AddItem((ushort)10002, 1); // slot 2
		DrainOutgoingPackets(p1);
		RecievePacket compPkt = new RecievePacket(new byte[] { 244, 68, 5, 0, 23, 14, 2, 1, 2 });
		compPkt.Unpack8();
		ac23.ProcessPkt(p1, compPkt);
		Assert(p1.Inv[1].ItemID != 10002 && p1.Inv[2].ItemID == 0,
			"AC 23,14,2,1,2 consumed both inputs and synthesized output (slot1=" + p1.Inv[1].ItemID + ")");
		List<byte[]> compOut = DrainOutgoingPackets(p1);
		bool saw23_13 = false;
		for (int i = 0; i < compOut.Count; i++)
		{
			byte[] b = compOut[i];
			if (b.Length >= 10 && b[4] == 23 && b[5] == 13) saw23_13 = true;
		}
		Assert(saw23_13, "AC 23,14 emitted S->C 23,13 compound result");

		// 2. Diamond Socketing: 10002 (Wear_At=3 hand, base ATK+1, DEF+1) + 61044 (擎光彩鑽 Rank=25 -> +50 total = +25 ATK, +25 DEF)
		for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
		p1.Inv.AddItem((ushort)10002, 1); // slot 1
		p1.Inv.AddItem((ushort)61044, 1); // slot 2
		DrainOutgoingPackets(p1);
		RecievePacket sockPkt = new RecievePacket(new byte[] { 244, 68, 5, 0, 23, 14, 2, 1, 2 });
		sockPkt.Unpack8();
		ac23.ProcessPkt(p1, sockPkt);
		Assert(p1.Inv[1].ItemID == 10002 && p1.Inv[1].SocketID == 61044,
			"10002 socketed with 61044 (SocketID=" + p1.Inv[1].SocketID + ")");
		Assert(p1.Inv[2].ItemID == 0, "61044 diamond consumed after socketing");

		// Verify GetAC23_5 encodes SocketID=61044 at +13..+14 (relative to item record start)
		byte[] ac23_5 = p1.Inv.GetAC23_5();
		Assert(ac23_5.Length == 6 + 31, "GetAC23_5 1 item len == 37 (got " + ac23_5.Length + ")");
		ushort wireSock = BitConverter.ToUInt16(ac23_5, 6 + 13);
		Assert(wireSock == 61044, "GetAC23_5 encodes SocketID=61044 at +13..+14 (got " + wireSock + ")");

		// Duplicate socket must reject without consuming second diamond
		p1.Inv.AddItem((ushort)61026, 1); // slot 2
		RecievePacket dupSock = new RecievePacket(new byte[] { 244, 68, 5, 0, 23, 14, 2, 1, 2 });
		dupSock.Unpack8();
		ac23.ProcessPkt(p1, dupSock);
		Assert(p1.Inv[1].SocketID == 61044 && p1.Inv[2].ItemID == 61026,
			"Duplicate socket rejected without consuming 61026");
		p1.Inv[2].Clear();

		// 3. Equipment Forging: 10002 + 34238 (熾天使鍛造卷, 100% -> Forge=1 -> +2 ATK, +2 DEF)
		p1.Inv.AddItem((ushort)34238, 1); // slot 2
		RecievePacket forgePkt = new RecievePacket(new byte[] { 244, 68, 5, 0, 23, 14, 2, 1, 2 });
		forgePkt.Unpack8();
		ac23.ProcessPkt(p1, forgePkt);
		Assert(p1.Inv[1].Forge == 1 && p1.Inv[2].ItemID == 0,
			"34238 forged 10002 to +1 (Forge=" + p1.Inv[1].Forge + ") and consumed scroll");

		// 4. Equip socketed+forged 10002 via AC 23,11 -> check stats & _23_11Data (21B/equip per FUN_007f659c)
		p1.ProcessSocket(p1, new RecievePacket(new byte[] { 244, 68, 3, 0, 23, 11, 1 }));
		Assert(p1[3].ItemID == 10002 && p1[3].SocketID == 61044 && p1[3].Forge == 1,
			"Equipped 10002 preserved SocketID=61044 & Forge=1");
		// Base 10002: ATK+1, DEF+1 (2 positive stats -> Forge+1 adds +1 ATK, +1 DEF); 61044 (+50 split 2 ways): +25 ATK, +25 DEF -> Total ATK=27, DEF=27
		Assert(p1[3].ATK == 27 && p1[3].DEF == 27,
			"Equipped 10002 ATK==27, DEF==27 (got ATK=" + p1[3].ATK + ", DEF=" + p1[3].DEF + ")");

		byte[] ac23_11 = p1._23_11Data;
		Assert(ac23_11.Length == 6 + 21, "_23_11Data 1 equip len == 27 (got " + ac23_11.Length + ")");
		Assert(ac23_11[6 + 3 + 12] == 1, "_23_11Data encodes Forge=1 at obj[12] (+15, right before SewID)");
		ushort eqWireSock = BitConverter.ToUInt16(ac23_11, 6 + 5);
		Assert(eqWireSock == 61044, "_23_11Data encodes SocketID=61044 at +5..+6 (got " + eqWireSock + ")");

		// Verify multi-equip stride (21B/item) so slots after the first do not shift Forge/SocketID
		Item armEq = new Item(c.ItemDat.GetItemByID(23401));
		armEq.Forge = 200;
		armEq.SocketID = 61049;
		p1.Wear(4, armEq);
		byte[] ac23_11Multi = p1._23_11Data;
		Assert(ac23_11Multi.Length == 6 + 21 * 2, "_23_11Data 2 equips len == 48 (got " + ac23_11Multi.Length + ")");
		int secondOff = 6 + 21;
		Assert(BitConverter.ToUInt16(ac23_11Multi, secondOff) == 23401, "_23_11Data 2nd equip ItemID==23401 at +21");
		Assert(BitConverter.ToUInt16(ac23_11Multi, secondOff + 5) == 61049, "_23_11Data 2nd equip SocketID==61049 at +26");
		Assert(ac23_11Multi[secondOff + 3 + 12] == 200, "_23_11Data 2nd equip Forge==200 at +36");
		p1.unWear(4);

		// 5. MariaDB WritePlayer + LoadFinalData + storID=1 DB check round-trip for both equipped & bagged items
		p1.Inv.AddItem((ushort)10002, 1); // slot 1 in bag
		p1.Inv[1].SocketID = 61026;
		p1.Inv[1].Forge = 3;
		c.Cdb.WritePlayer(c.Cid1, p1);

		Player reloaded = CreateTestPlayer(c.Cid1, "TestLeader", c.ItemDat);
		c.Gdb.LoadFinalData(reloaded);
		Assert(reloaded.Inv[1].ItemID == 10002 && reloaded.Inv[1].SocketID == 61026 && reloaded.Inv[1].Forge == 3,
			"MariaDB round-trip preserved bagged SocketID=61026 & Forge=3");
		System.Data.DataTable eqTbl = c.Cdb.GetDataTable("SELECT socketID, forge FROM inventory WHERE charID=" + c.Cid1 + " AND storID=1 AND pos=3");
		Assert(eqTbl != null && eqTbl.Rows.Count == 1
			&& Convert.ToInt32(eqTbl.Rows[0]["socketID"]) == 61044
			&& Convert.ToInt32(eqTbl.Rows[0]["forge"]) == 1,
			"MariaDB inventory(storID=1) persisted equipped SocketID=61044 & Forge=1");

		// 6. Un-socketing: 34155 (拆卸小鉗子) removes 61026 from bagged 10002 and returns it to bag
		p1.Inv.AddItem((ushort)34155, 1); // slot 2
		RecievePacket unsockPkt = new RecievePacket(new byte[] { 244, 68, 5, 0, 23, 14, 2, 1, 2 });
		unsockPkt.Unpack8();
		ac23.ProcessPkt(p1, unsockPkt);
		Assert(p1.Inv[1].SocketID == 0 && p1.Inv[2].ItemID == 61026,
			"34155 un-socketed 10002 (SocketID=0) and returned 61026 to bag");

		// 7. Regression: gemSlot < eqSlot (61033 in slot 1, 22166 雪白貓耳 in slot 2) must sync slot to 1 and allow equip
		for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();
		p1[1].Clear();
		p1.Inv.AddItem((ushort)61033, 1); // slot 1
		p1.Inv.AddItem((ushort)22166, 1); // slot 2
		RecievePacket catSockPkt = new RecievePacket(new byte[] { 244, 68, 5, 0, 23, 14, 2, 1, 2 });
		catSockPkt.Unpack8();
		ac23.ProcessPkt(p1, catSockPkt);
		Assert(p1.Inv[1].ItemID == 22166 && p1.Inv[1].SocketID == 61033 && p1.Inv[2].ItemID == 0,
			"Socketing gem(1)+22166(2) moved 22166 to slot 1 on server (slot1=" + p1.Inv[1].ItemID + ")");
		p1.ProcessSocket(p1, new RecievePacket(new byte[] { 244, 68, 3, 0, 23, 11, 1 }));
		Assert(p1[1].ItemID == 22166 && p1[1].SocketID == 61033,
			"Equipped socketed 22166 from slot 1 into Head (slot1=" + p1[1].ItemID + ", sock=" + p1[1].SocketID + ")");

		// 8. Unequip fallback: put dummy item in slot 1, unequip Head (AC 23,12,1,1) -> 22166 must land in slot 2
		p1.Inv.AddItem((ushort)10001, 1); // slot 1
		p1.ProcessSocket(p1, new RecievePacket(new byte[] { 244, 68, 4, 0, 23, 12, 1, 1 }));
		Assert(p1[1].ItemID == 0 && p1.Inv[2].ItemID == 22166 && p1.Inv[2].SocketID == 61033,
			"Unequip Head with occupied slot 1 fell back to slot 2 (head=" + p1[1].ItemID + ", slot2=" + p1.Inv[2].ItemID + ")");

		// 9. Forging past +10 with 34238 (熾天使鍛造卷, 100%): Forge=10 -> Forge=11
		p1.Inv[2].Forge = 10;
		p1.Inv.AddItem((ushort)34238, 1); // slot 3
		RecievePacket forge11Pkt = new RecievePacket(new byte[] { 244, 68, 5, 0, 23, 14, 2, 2, 3 });
		forge11Pkt.Unpack8();
		ac23.ProcessPkt(p1, forge11Pkt);
		Assert(p1.Inv[2].ItemID == 22166 && p1.Inv[2].Forge == 11 && p1.Inv[3].ItemID == 0,
			"34238 forged 22166 past +10 to +11 (Forge=" + p1.Inv[2].Forge + ")");
	}

	public static void T68_Alchemy_AC23BoundsBattleGuardAndSocketForgeSafety(Phase4Ctx c)
	{
		Console.WriteLine("[Test 68] AC23 Bounds, Truncated Packets, Duplicate Slots, Battle/Trade Guards, Full-Bag Unsocket & Parent Resolution");
		Player p1 = c.P1;
		Player p2 = c.P2;
		AC23 ac23 = new AC23();

		Func<byte, byte[], RecievePacket> makeAc23Pkt = delegate(byte subCode, byte[] payload)
		{
			int dataLen = (payload != null) ? payload.Length : 0;
			ushort bodyLen = (ushort)(2 + dataLen);
			byte[] raw = new byte[4 + bodyLen];
			raw[0] = 244;
			raw[1] = 68;
			raw[2] = (byte)(bodyLen & 0xFF);
			raw[3] = (byte)(bodyLen >> 8);
			raw[4] = 23;
			raw[5] = subCode;
			for (int i = 0; i < dataLen; i++)
			{
				raw[6 + i] = payload[i];
			}
			RecievePacket rp = new RecievePacket(raw);
			rp.Unpack8();
			return rp;
		};

		Func<List<byte[]>, bool> hasUnlock15 = delegate(List<byte[]> pkts)
		{
			return pkts.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 23 && b[5] == 15; });
		};

		Func<List<byte[]>, bool> hasCompound13 = delegate(List<byte[]> pkts)
		{
			return pkts.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 23 && b[5] == 13; });
		};

		try
		{
			p1.Inv.RemoveAll(true);
			for (byte e = 1; e <= 6; e++) p1[e].Clear();

			// 1. Null & truncated packet bounds safety
			ac23.ProcessPkt(null, null);
			ac23.ProcessPkt(p1, null);

			p1.Inv.AddItem((ushort)10002, 1); // slot 1
			p1.Inv.AddItem((ushort)41001, 5); // slot 2

			DrainOutgoingPackets(p1);
			RecievePacket truncHdr = new RecievePacket(new byte[] { 244, 68, 1, 0, 23 });
			truncHdr.Unpack8();
			ac23.ProcessPkt(p1, truncHdr);
			Assert(hasUnlock15(DrainOutgoingPackets(p1)), "Truncated AC23 header (<6B) safely emitted AC 23,15");

			DrainOutgoingPackets(p1);
			ac23.ProcessPkt(p1, makeAc23Pkt(3, new byte[] { 2 }));
			Assert(hasUnlock15(DrainOutgoingPackets(p1)), "Truncated sub=3 (missing qty) safely emitted AC 23,15");

			DrainOutgoingPackets(p1);
			ac23.ProcessPkt(p1, makeAc23Pkt(14, new byte[0]));
			List<byte[]> trunc14Empty = DrainOutgoingPackets(p1);
			Assert(hasCompound13(trunc14Empty) && hasUnlock15(trunc14Empty), "Empty sub=14 emitted AC 23,13 + AC 23,15");

			DrainOutgoingPackets(p1);
			ac23.ProcessPkt(p1, makeAc23Pkt(14, new byte[] { 2, 1 }));
			List<byte[]> trunc14Short = DrainOutgoingPackets(p1);
			Assert(hasCompound13(trunc14Short) && hasUnlock15(trunc14Short), "Truncated sub=14 (cnt=2, 1 slot) rejected with AC 23,13 + AC 23,15");

			DrainOutgoingPackets(p1);
			ac23.ProcessPkt(p1, makeAc23Pkt(14, new byte[] { 1, 1 }));
			Assert(hasCompound13(DrainOutgoingPackets(p1)), "Illegal sub=14 material count (cnt=1) rejected");

			DrainOutgoingPackets(p1);
			ac23.ProcessPkt(p1, makeAc23Pkt(15, new byte[0]));
			Assert(hasUnlock15(DrainOutgoingPackets(p1)), "Truncated sub=15 emitted AC 23,15");

			DrainOutgoingPackets(p1);
			ac23.ProcessPkt(p1, makeAc23Pkt(75, new byte[0]));
			Assert(hasUnlock15(DrainOutgoingPackets(p1)), "Truncated sub=75 emitted AC 23,15");

			DrainOutgoingPackets(p1);
			ac23.ProcessPkt(p1, makeAc23Pkt(89, new byte[] { 1 }));
			Assert(hasUnlock15(DrainOutgoingPackets(p1)), "Truncated sub=89 (missing destId) emitted AC 23,15");

			DrainOutgoingPackets(p1);
			ac23.ProcessPkt(p1, makeAc23Pkt(96, new byte[0]));
			Assert(hasUnlock15(DrainOutgoingPackets(p1)), "Truncated sub=96 emitted AC 23,15");

			DrainOutgoingPackets(p1);
			ac23.ProcessPkt(p1, makeAc23Pkt(126, new byte[0]));
			Assert(hasUnlock15(DrainOutgoingPackets(p1)), "Truncated sub=126 emitted AC 23,15");

			Assert(p1.Inv[1].ItemID == 10002 && p1.Inv[2].ItemID == 41001 && p1.Inv[2].Ammt == 5,
				"All truncated AC23 packets left inventory intact");

			// 2. Duplicate slot alchemy interception (wire + direct API + Parent-resolved duplicate)
			p1.Inv.RemoveAll(true);
			p1.Inv.AddItem((ushort)10002, 1); // slot 1
			p1.Inv.AddItem((ushort)10002, 1); // slot 2

			DrainOutgoingPackets(p1);
			ac23.ProcessPkt(p1, makeAc23Pkt(14, new byte[] { 2, 1, 1 }));
			List<byte[]> dupSame = DrainOutgoingPackets(p1);
			Assert(hasCompound13(dupSame) && hasUnlock15(dupSame) && p1.Inv[1].ItemID == 10002 && p1.Inv[2].ItemID == 10002,
				"Duplicate slot [1, 1] rejected without consuming items");

			DrainOutgoingPackets(p1);
			ac23.ProcessPkt(p1, makeAc23Pkt(14, new byte[] { 3, 1, 1, 2 }));
			List<byte[]> dupTriple = DrainOutgoingPackets(p1);
			Assert(hasCompound13(dupTriple) && hasUnlock15(dupTriple) && p1.Inv[1].ItemID == 10002 && p1.Inv[2].ItemID == 10002,
				"Duplicate slot [1, 1, 2] rejected instead of silently deduplicating to [1, 2]");

			List<byte> dupDirect = new List<byte>();
			dupDirect.Add(1);
			dupDirect.Add(1);
			Assert(!AC23.ProcessCompound(p1, dupDirect) && p1.Inv[1].ItemID == 10002,
				"Direct ProcessCompound([1, 1]) returned false without consuming slot 1");

			// Multi-cell child slot pointing to slot 1 -> [1, 6] is a duplicate of anchor 1
			p1.Inv[6].Clear();
			p1.Inv[6].Parent = 1;
			DrainOutgoingPackets(p1);
			ac23.ProcessPkt(p1, makeAc23Pkt(14, new byte[] { 2, 1, 6 }));
			Assert(hasCompound13(DrainOutgoingPackets(p1)) && p1.Inv[1].ItemID == 10002,
				"Parent+child duplicate [1, 6(Parent=1)] rejected without consuming slot 1");

			// 3. Multi-cell Parent anchor resolution on socketing (sub 14) & potential pill (sub 126)
			p1.Inv.RemoveAll(true);
			p1.Inv.AddItem((ushort)10002, 1); // slot 1
			p1.Inv.AddItem((ushort)61044, 1); // slot 2
			p1.Inv[6].Clear();
			p1.Inv[6].Parent = 1;
			DrainOutgoingPackets(p1);
			ac23.ProcessPkt(p1, makeAc23Pkt(14, new byte[] { 2, 6, 2 }));
			Assert(p1.Inv[1].ItemID == 10002 && p1.Inv[1].SocketID == 61044 && p1.Inv[2].ItemID == 0,
				"Multi-cell child slot 6 (Parent=1) resolved to anchor 1 and socketed 61044 onto 10002");

			p1.Potential = 0;
			p1.Inv.AddItem((ushort)34269, 1); // slot 2
			p1.Inv[7].Clear();
			p1.Inv[7].Parent = 2;
			DrainOutgoingPackets(p1);
			ac23.ProcessPkt(p1, makeAc23Pkt(126, new byte[] { 7, 0 }));
			Assert(p1.Potential == 1 && p1.Inv[2].ItemID == 0,
				"AC 23,126 resolved child slot 7 (Parent=2) and delegated to MallBoxHelper.TryUsePotentialPill");

			// 4. Full-bag unsocketing (34155) anti-gem-loss safety
			p1.Inv.RemoveAll(true);
			PhxItemInfo eqInfo = c.ItemDat.GetItemByID(10002);
			PhxItemInfo plierInfo = c.ItemDat.GetItemByID(34155);
			PhxItemInfo appleInfo = c.ItemDat.GetItemByID(41001);
			Assert(eqInfo != null && plierInfo != null && appleInfo != null, "Item.dat has 10002, 34155, 41001");

			InvItem sockEq = new InvItem();
			sockEq.CopyFrom(eqInfo);
			sockEq.Ammt = 1;
			sockEq.SocketID = 61044;
			p1.Inv[1].CopyFrom(sockEq);

			InvItem plier = new InvItem();
			plier.CopyFrom(plierInfo);
			plier.Ammt = 2;
			p1.Inv[2].CopyFrom(plier);

			for (byte s = 3; s <= 50; s++)
			{
				InvItem fill = new InvItem();
				fill.CopyFrom(appleInfo);
				fill.Ammt = 50;
				p1.Inv[s].CopyFrom(fill);
			}

			DrainOutgoingPackets(p1);
			ac23.ProcessPkt(p1, makeAc23Pkt(14, new byte[] { 2, 1, 2 }));
			List<byte[]> fullUnsock = DrainOutgoingPackets(p1);
			Assert(hasCompound13(fullUnsock) && hasUnlock15(fullUnsock), "Full-bag 34155 unsocket emitted AC 23,13 + AC 23,15");
			Assert(p1.Inv[1].ItemID == 10002 && p1.Inv[1].SocketID == 61044 && p1.Inv[2].ItemID == 34155 && p1.Inv[2].Ammt == 2,
				"Full-bag 34155 unsocket preserved SocketID=61044 and did not consume plier");

			// 5. Battle guard & Trade guard across drop (3), compound/forge (14), use (15), lucky bag (75), teleport (89), potential pill (126)
			p1.Inv.RemoveAll(true);
			p1.Inv.AddItem((ushort)10002, 1); // slot 1
			p1.Inv.AddItem((ushort)34238, 1); // slot 2
			p1.Inv.AddItem((ushort)34172, 1); // slot 3
			p1.Inv.AddItem((ushort)34163, 1); // slot 4
			p1.Inv.AddItem((ushort)41001, 5); // slot 5
			p1.Inv.AddItem((ushort)26018, 1); // slot 6
			p1.Inv.AddItem((ushort)34269, 1); // slot 7

			NpcInfo guardMob = new NpcInfo();
			guardMob.NpcID = 17001;
			guardMob.Name = "AC23GuardMob";
			guardMob.Level = 1;
			guardMob.HP = 500;
			guardMob.SP = 10;
			guardMob.STR = 1;
			guardMob.CON = 1;
			guardMob.AGI = 1;
			List<NpcInfo> mobList = new List<NpcInfo>();
			mobList.Add(guardMob);
			Assert(BattleManager.StartWildBattle(p1, mobList, 140), "Started battle for AC23 battle guard");

			DrainOutgoingPackets(p1);
			RecievePacket bDropPkt = makeAc23Pkt(3, new byte[] { 5, 1, 1 });
			ac23.ProcessPkt(p1, bDropPkt);
			p1.Inv.ProcessSocket(bDropPkt);
			Assert(hasUnlock15(DrainOutgoingPackets(p1)) && p1.Inv[5].ItemID == 41001 && p1.Inv[5].Ammt == 5,
				"Battle-guarded AC 23,3 drop blocked downstream Inventory drop and emitted AC 23,15");

			DrainOutgoingPackets(p1);
			ac23.ProcessPkt(p1, makeAc23Pkt(14, new byte[] { 2, 1, 2 }));
			List<byte[]> battleForge = DrainOutgoingPackets(p1);
			Assert(hasCompound13(battleForge) && hasUnlock15(battleForge) && p1.Inv[1].Forge == 0 && p1.Inv[2].ItemID == 34238,
				"Battle-guarded AC 23,14 forge blocked and emitted AC 23,13 + AC 23,15");

			DrainOutgoingPackets(p1);
			RecievePacket bUsePkt = makeAc23Pkt(15, new byte[] { 6, 1, 0 });
			ac23.ProcessPkt(p1, bUsePkt);
			p1.Inv.ProcessSocket(bUsePkt);
			Assert(hasUnlock15(DrainOutgoingPackets(p1)) && p1.Inv[6].ItemID == 26018,
				"Battle-guarded AC 23,15 box open blocked and emitted AC 23,15");

			DrainOutgoingPackets(p1);
			ac23.ProcessPkt(p1, makeAc23Pkt(75, new byte[] { 3, 0 }));
			Assert(hasUnlock15(DrainOutgoingPackets(p1)) && p1.Inv[3].ItemID == 34172,
				"Battle-guarded AC 23,75 lucky bag blocked and emitted AC 23,15");

			DrainOutgoingPackets(p1);
			ac23.ProcessPkt(p1, makeAc23Pkt(89, new byte[] { 16, 4, 1 }));
			Assert(hasUnlock15(DrainOutgoingPackets(p1)) && p1.Inv[4].ItemID == 34163 && p1.Inv[4].Damage == 0,
				"Battle-guarded AC 23,89 teleport scroll blocked and emitted AC 23,15");

			DrainOutgoingPackets(p1);
			ac23.ProcessPkt(p1, makeAc23Pkt(126, new byte[] { 7, 0 }));
			Assert(hasUnlock15(DrainOutgoingPackets(p1)) && p1.Inv[7].ItemID == 34269,
				"Battle-guarded AC 23,126 potential pill blocked and emitted AC 23,15");

			BattleManager.ForceClear(c.Cid1);
			Assert(!BattleManager.IsInBattle(c.Cid1), "Cleared battle state");

			string tradeMsg;
			Assert(TradeManager.RequestTrade(p1, p2, out tradeMsg) && TradeManager.IsInTrade(c.Cid1),
				"Started trade for AC23 trade guard");

			DrainOutgoingPackets(p1);
			RecievePacket tDropPkt = makeAc23Pkt(3, new byte[] { 5, 1, 1 });
			ac23.ProcessPkt(p1, tDropPkt);
			p1.Inv.ProcessSocket(tDropPkt);
			Assert(hasUnlock15(DrainOutgoingPackets(p1)) && p1.Inv[5].ItemID == 41001 && p1.Inv[5].Ammt == 5,
				"Trade-guarded AC 23,3 drop blocked and emitted AC 23,15");

			DrainOutgoingPackets(p1);
			ac23.ProcessPkt(p1, makeAc23Pkt(14, new byte[] { 2, 1, 2 }));
			List<byte[]> tradeForge = DrainOutgoingPackets(p1);
			Assert(hasCompound13(tradeForge) && hasUnlock15(tradeForge) && p1.Inv[1].Forge == 0 && p1.Inv[2].ItemID == 34238,
				"Trade-guarded AC 23,14 forge blocked and emitted AC 23,13 + AC 23,15");

			DrainOutgoingPackets(p1);
			RecievePacket tUsePkt = makeAc23Pkt(15, new byte[] { 6, 1, 0 });
			ac23.ProcessPkt(p1, tUsePkt);
			p1.Inv.ProcessSocket(tUsePkt);
			Assert(hasUnlock15(DrainOutgoingPackets(p1)) && p1.Inv[6].ItemID == 26018,
				"Trade-guarded AC 23,15 box open blocked and emitted AC 23,15");

			DrainOutgoingPackets(p1);
			ac23.ProcessPkt(p1, makeAc23Pkt(75, new byte[] { 3, 0 }));
			Assert(hasUnlock15(DrainOutgoingPackets(p1)) && p1.Inv[3].ItemID == 34172,
				"Trade-guarded AC 23,75 lucky bag blocked and emitted AC 23,15");

			DrainOutgoingPackets(p1);
			ac23.ProcessPkt(p1, makeAc23Pkt(89, new byte[] { 16, 4, 1 }));
			Assert(hasUnlock15(DrainOutgoingPackets(p1)) && p1.Inv[4].ItemID == 34163 && p1.Inv[4].Damage == 0,
				"Trade-guarded AC 23,89 teleport scroll blocked and emitted AC 23,15");

			TradeManager.CancelTrade(p1);
			Assert(!TradeManager.IsInTrade(c.Cid1), "Cleared trade state");

			// 6. Mounted vehicle capsule (48061 -> 48044) cannot be consumed by alchemy (MatchesVehicleItem / ResolveVehicleIdFunc)
			if (Player.ResolveVehicleIdFunc == null || Player.ResolveVehicleIdFunc(48061) != 48044)
			{
				TrafficDatLoader.Load(Path.Combine(SrvDir, "Data", "TrafficSetting.txt"));
				Player.ResolveVehicleIdFunc = TrafficDatLoader.ResolveVehicleId;
			}
			Assert(Player.ResolveVehicleIdFunc != null && Player.ResolveVehicleIdFunc(48061) == 48044,
				"Capsule 48061 resolves to vehicle 48044 via ResolveVehicleIdFunc");

			p1.Inv.RemoveAll(true);
			PhxItemInfo capInfo = c.ItemDat.GetItemByID(48061);
			if (capInfo == null) { capInfo = new PhxItemInfo(); capInfo.ItemID = 48061; }
			InvItem cap = new InvItem();
			cap.CopyFrom(capInfo);
			cap.Ammt = 1;
			Assert(p1.Inv.AddItem(cap, 1, false) == 1, "Placed vehicle capsule 48061 in slot 1");
			p1.Inv.AddItem((ushort)10002, 1); // slot 2
			Assert(p1.MountVehicle(48044, true, 1), "Mounted vehicle 48044 from capsule 48061 at slot 1");

			DrainOutgoingPackets(p1);
			ac23.ProcessPkt(p1, makeAc23Pkt(14, new byte[] { 2, 1, 2 }));
			List<byte[]> vehComp = DrainOutgoingPackets(p1);
			Assert(hasCompound13(vehComp) && hasUnlock15(vehComp) && p1.Inv[1].ItemID == 48061 && p1.ActiveVehicleId == 48044,
				"Alchemy rejected mounted vehicle capsule 48061 via MatchesVehicleItem/ResolveVehicleIdFunc");
		}
		finally
		{
			if (p1.ActiveVehicleId != 0) p1.DismountVehicle(false);
			BattleManager.ForceClear(c.Cid1);
			TradeManager.CancelTrade(p1);
		}
	}

	public static void T91_Alchemy_CompoundablePoolFilter(Phase4Ctx c)
	{
		Console.WriteLine("[Test 91] ItemDatLoader Compoundable Pool Filtering (Unreleased / NonCompoundable / Exclusive / Rank0)");

		// 1. Real Item.dat compoundable pool verification
		List<ItemPriceInfo> realPool = ItemDatLoader.GetCompoundableByTypeAndRankRange(1, 1, 50);
		Assert(realPool != null && realPool.Count > 0, "Real Item.dat Type=1 compoundable pool non-empty (" + (realPool != null ? realPool.Count : 0) + ")");
		for (int i = 0; i < realPool.Count; i++)
		{
			ItemPriceInfo it = realPool[i];
			Assert(it != null && !it.IsUnreleased && !it.IsNonCompoundable && (it.ItemFlags & ItemDatLoader.FlagNonCompoundable) == 0 && it.ExclusiveNpcID == 0 && it.Rank >= 1 && it.Rank <= 50,
				"Real pool item " + (it != null ? it.ItemID : 0) + " satisfies all compoundable constraints");
		}
		Assert(ItemDatLoader.GetCompoundableByTypeAndRankRange(1, 0, 0).Count == 0 && ItemDatLoader.GetCompoundableByTypeAndRankRange(1, 10, 5).Count == 0,
			"GetCompoundableByTypeAndRankRange rejects rank 0 and invalid ranges");

		// 2. Synthetic filter verification (IsUnreleased, IsNonCompoundable, ItemFlags bit3, ExclusiveNpcID, Rank=0, 未開 name, valid default mock)
		FieldInfo itemsField = typeof(ItemDatLoader).GetField("_items", BindingFlags.Static | BindingFlags.NonPublic);
		Assert(itemsField != null, "Reflected ItemDatLoader._items");
		Dictionary<ushort, ItemPriceInfo> dict = itemsField.GetValue(null) as Dictionary<ushort, ItemPriceInfo>;
		Assert(dict != null, "ItemDatLoader._items dictionary is non-null");

		ushort[] tempIds = new ushort[] { 65401, 65402, 65403, 65404, 65405, 65406, 65407 };
		try
		{
			ItemPriceInfo pUnreleased = new ItemPriceInfo();
			pUnreleased.ItemID = 65401; pUnreleased.Type = 240; pUnreleased.Rank = 5; pUnreleased.Name = "UnreleasedItem"; pUnreleased.IsUnreleased = true;

			ItemPriceInfo pNonComp = new ItemPriceInfo();
			pNonComp.ItemID = 65402; pNonComp.Type = 240; pNonComp.Rank = 5; pNonComp.Name = "NonCompItem"; pNonComp.IsNonCompoundable = true;

			ItemPriceInfo pFlagBit3 = new ItemPriceInfo();
			pFlagBit3.ItemID = 65403; pFlagBit3.Type = 240; pFlagBit3.Rank = 5; pFlagBit3.Name = "FlagBit3Item"; pFlagBit3.ItemFlags = ItemDatLoader.FlagNonCompoundable;

			ItemPriceInfo pExclusive = new ItemPriceInfo();
			pExclusive.ItemID = 65404; pExclusive.Type = 240; pExclusive.Rank = 5; pExclusive.Name = "ExclusiveItem"; pExclusive.ExclusiveNpcID = 14162;

			ItemPriceInfo pRank0 = new ItemPriceInfo();
			pRank0.ItemID = 65405; pRank0.Type = 240; pRank0.Rank = 0; pRank0.Name = "RankZeroItem";

			ItemPriceInfo pUnopenedName = new ItemPriceInfo();
			pUnopenedName.ItemID = 65406; pUnopenedName.Type = 240; pUnopenedName.Rank = 5; pUnopenedName.Name = "測試道具(未開)";

			ItemPriceInfo pValidMock = new ItemPriceInfo();
			pValidMock.ItemID = 65407; pValidMock.Type = 240; pValidMock.Rank = 5; pValidMock.Name = "合法模擬合成物";

			dict[65401] = pUnreleased;
			dict[65402] = pNonComp;
			dict[65403] = pFlagBit3;
			dict[65404] = pExclusive;
			dict[65405] = pRank0;
			dict[65406] = pUnopenedName;
			dict[65407] = pValidMock;

			List<ItemPriceInfo> filtered = ItemDatLoader.GetCompoundableByTypeAndRankRange(240, 1, 10);
			Assert(filtered.Count == 1 && filtered[0].ItemID == 65407,
				"GetCompoundableByTypeAndRankRange(240, 1, 10) kept only valid mock 65407 (got count=" + filtered.Count + ")");

			// 3. Repeated TryCompound outputs must always pass IsCompoundableOutput
			ItemPriceInfo mat10002 = ItemDatLoader.Get(10002);
			Assert(mat10002 != null, "Item 10002 loaded");
			List<ItemPriceInfo> pair = new List<ItemPriceInfo>();
			pair.Add(mat10002);
			pair.Add(mat10002);
			for (int seed = 1; seed <= 30; seed++)
			{
				CompoundResult res;
				Assert(CompoundDatLoader.TryCompound(pair, null, new Random(seed), out res) && res.ResultItemId > 0,
					"TryCompound seed=" + seed + " succeeded -> " + (res != null ? res.ResultItemId : 0));
				ItemPriceInfo outInfo = ItemDatLoader.Get(res.ResultItemId);
				Assert(ItemDatLoader.IsCompoundableOutput(outInfo),
					"TryCompound output " + res.ResultItemId + " passes IsCompoundableOutput");
			}
		}
		finally
		{
			for (int i = 0; i < tempIds.Length; i++) dict.Remove(tempIds[i]);
		}
	}

	public static void T92_Alchemy_CatalystBookValidationAndBonus(Phase4Ctx c)
	{
		Console.WriteLine("[Test 92] Alchemy Catalyst Books (34009~34012): Bonus, Consumption & Anti-Abuse Rejects");
		Player p1 = c.P1;
		p1.Inv.RemoveAll(true);

		// 1. Book tier & formula checks
		Assert(CompoundDatLoader.GetAlchemyBookTier(34009) == 1 && CompoundDatLoader.GetAlchemyBookTier(34010) == 2 &&
			CompoundDatLoader.GetAlchemyBookTier(34011) == 3 && CompoundDatLoader.GetAlchemyBookTier(34012) == 4 &&
			CompoundDatLoader.GetAlchemyBookTier(10002) == 0,
			"GetAlchemyBookTier maps 34009..34012 to 1..4");
		Assert(CompoundDatLoader.ComputeMaxAllowedRank(1, 9, 4) - CompoundDatLoader.ComputeMaxAllowedRank(1, 9, 0) == 16,
			"Book 4 raises MaxAllowedRank by +16 (+bookTier * 4)");
		Assert(CompoundDatLoader.ComputeDowngradeFailPct(0, 0, 3, 2) == 0 && CompoundDatLoader.ComputeDowngradeFailPct(0, 0, 4, 2) == 0,
			"Book 3 and Book 4 eliminate downgrade failure rate (0%)");

		Func<List<byte[]>, bool> hasCompound13 = delegate(List<byte[]> pkts)
		{
			return pkts.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 23 && b[5] == 13; });
		};
		Func<List<byte[]>, bool> hasUnlock15 = delegate(List<byte[]> pkts)
		{
			return pkts.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 23 && b[5] == 15; });
		};

		// 2. Reject 2 books + 2 materials without consuming anything
		p1.Inv.AddItem((ushort)34009, 1); // slot 1
		p1.Inv.AddItem((ushort)34010, 1); // slot 2
		p1.Inv.AddItem((ushort)10002, 1); // slot 3
		p1.Inv.AddItem((ushort)10002, 1); // slot 4
		DrainOutgoingPackets(p1);
		List<byte> twoBooks = new List<byte>();
		twoBooks.Add(1); twoBooks.Add(2); twoBooks.Add(3); twoBooks.Add(4);
		Assert(!AC23.ProcessCompound(p1, twoBooks, new Random(11)), "2 books rejected by ProcessCompound");
		List<byte[]> twoBookPkts = DrainOutgoingPackets(p1);
		Assert(hasCompound13(twoBookPkts) && hasUnlock15(twoBookPkts), "2 books emitted AC 23,13 + AC 23,15");
		Assert(p1.Inv[1].ItemID == 34009 && p1.Inv[2].ItemID == 34010 && p1.Inv[3].ItemID == 10002 && p1.Inv[4].ItemID == 10002,
			"2 books rejection preserved all 4 slots");

		// 3. Reject 1 book + 1 normal material (insufficient materials) without consuming anything
		p1.Inv.RemoveAll(true);
		p1.Inv.AddItem((ushort)34009, 1); // slot 1
		p1.Inv.AddItem((ushort)10002, 1); // slot 2
		DrainOutgoingPackets(p1);
		List<byte> oneBookOneMat = new List<byte>();
		oneBookOneMat.Add(1); oneBookOneMat.Add(2);
		Assert(!AC23.ProcessCompound(p1, oneBookOneMat, new Random(11)), "1 book + 1 material rejected");
		List<byte[]> insuffPkts = DrainOutgoingPackets(p1);
		Assert(hasCompound13(insuffPkts) && hasUnlock15(insuffPkts), "1 book + 1 material emitted AC 23,13 + AC 23,15");
		Assert(p1.Inv[1].ItemID == 34009 && p1.Inv[2].ItemID == 10002, "1 book + 1 material rejection preserved both slots");

		// 4. Valid 1 book + 2 normal materials consumes book & materials and produces output
		p1.Inv.AddItem((ushort)10002, 1); // slot 3
		DrainOutgoingPackets(p1);
		List<byte> validWithBook = new List<byte>();
		validWithBook.Add(1); validWithBook.Add(2); validWithBook.Add(3);
		Assert(AC23.ProcessCompound(p1, validWithBook, new Random(42)), "1 book + 2 materials compounded successfully");
		List<byte[]> okPkts = DrainOutgoingPackets(p1);
		bool sawFull23_13 = okPkts.Exists(delegate(byte[] b) { return b != null && b.Length >= 10 && b[4] == 23 && b[5] == 13; });
		Assert(sawFull23_13, "Valid book compound emitted full S->C AC 23,13");
		Assert(p1.Inv[1].ItemID != 34009 && p1.Inv[2].ItemID == 0 && p1.Inv[3].ItemID == 0,
			"Catalyst book 34009 and both materials consumed (slot1=" + p1.Inv[1].ItemID + ")");
	}

	public static void T93_Alchemy_MultiMaterialCombinationMatching(Phase4Ctx c)
	{
		Console.WriteLine("[Test 93] 4~5 Material Combination Matching When Leading Slots Have No Rule");
		Player p1 = c.P1;
		p1.Inv.RemoveAll(true);

		FieldInfo itemsField = typeof(ItemDatLoader).GetField("_items", BindingFlags.Static | BindingFlags.NonPublic);
		Assert(itemsField != null, "Reflected ItemDatLoader._items");
		Dictionary<ushort, ItemPriceInfo> dict = itemsField.GetValue(null) as Dictionary<ushort, ItemPriceInfo>;
		Assert(dict != null, "ItemDatLoader._items dictionary is non-null");

		ushort[] tempIds = new ushort[] { 65411, 65412, 65413 };
		try
		{
			ItemPriceInfo u1 = new ItemPriceInfo();
			u1.ItemID = 65411; u1.Type = 248; u1.Rank = 2; u1.Name = "UnmatchedMatA";
			ItemPriceInfo u2 = new ItemPriceInfo();
			u2.ItemID = 65412; u2.Type = 249; u2.Rank = 2; u2.Name = "UnmatchedMatB";
			ItemPriceInfo u3 = new ItemPriceInfo();
			u3.ItemID = 65413; u3.Type = 247; u3.Rank = 2; u3.Name = "UnmatchedMatC";
			dict[65411] = u1;
			dict[65412] = u2;
			dict[65413] = u3;

			ItemPriceInfo mat10002 = ItemDatLoader.Get(10002);
			Assert(mat10002 != null, "Item 10002 loaded");

			// Unmatched pair alone must fail
			List<ItemPriceInfo> badPair = new List<ItemPriceInfo>();
			badPair.Add(u1); badPair.Add(u2);
			CompoundResult badRes;
			Assert(!CompoundDatLoader.TryCompound(badPair, null, new Random(1), out badRes) && badRes.FailureReason == "NO_RULE_MATCH",
				"Unmatched pair (Type 248 + 249) returns NO_RULE_MATCH");

			// 5-item input: first 3 unmatched (248, 249, 247), last 2 valid (10002 + 10002) -> must match!
			List<ItemPriceInfo> fiveInputs = new List<ItemPriceInfo>();
			fiveInputs.Add(u1);
			fiveInputs.Add(u2);
			fiveInputs.Add(u3);
			fiveInputs.Add(mat10002);
			fiveInputs.Add(mat10002);
			CompoundResult fiveRes;
			Assert(CompoundDatLoader.TryCompound(fiveInputs, null, new Random(99), out fiveRes) && fiveRes.ResultItemId > 0 && fiveRes.MaterialCount == 5,
				"5-material TryCompound matched trailing pair (result=" + (fiveRes != null ? fiveRes.ResultItemId : 0) + ")");

			// Verify multi-material bonus reduces downgrade failure rate
			int fail3 = CompoundDatLoader.ComputeDowngradeFailPct(0, 0, 0, 3);
			int fail4 = CompoundDatLoader.ComputeDowngradeFailPct(0, 0, 0, 4);
			int fail5 = CompoundDatLoader.ComputeDowngradeFailPct(0, 0, 0, 5);
			Assert(fail5 < fail4 && fail4 < fail3,
				"Multi-material bonus lowers downgrade fail% (3m=" + fail3 + "%, 4m=" + fail4 + "%, 5m=" + fail5 + "%)");

			// End-to-end AC23.ProcessCompound with 4 slots where slots 1..2 are unmatched and 3..4 match
			PhxItemInfo fakePhx1 = new PhxItemInfo(); fakePhx1.ItemID = 65411;
			PhxItemInfo fakePhx2 = new PhxItemInfo(); fakePhx2.ItemID = 65412;
			InvItem inv1 = new InvItem(); inv1.CopyFrom(fakePhx1); inv1.Ammt = 1;
			InvItem inv2 = new InvItem(); inv2.CopyFrom(fakePhx2); inv2.Ammt = 1;
			p1.Inv[1].CopyFrom(inv1);
			p1.Inv[2].CopyFrom(inv2);
			p1.Inv.AddItem((ushort)10002, 1); // slot 3
			p1.Inv.AddItem((ushort)10002, 1); // slot 4

			List<byte> fourSlots = new List<byte>();
			fourSlots.Add(1); fourSlots.Add(2); fourSlots.Add(3); fourSlots.Add(4);
			Assert(AC23.ProcessCompound(p1, fourSlots, new Random(101)), "ProcessCompound matched 4-slot bag input with trailing valid pair");
			Assert(p1.Inv[1].ItemID != 65411 && p1.Inv[2].ItemID == 0 && p1.Inv[3].ItemID == 0 && p1.Inv[4].ItemID == 0,
				"All 4 slots consumed and output placed in bag (slot1=" + p1.Inv[1].ItemID + ")");
		}
		finally
		{
			for (int i = 0; i < tempIds.Length; i++) dict.Remove(tempIds[i]);
		}
	}

	public static void T94_Alchemy_SkillTierMaxRankDowngradeAndExp(Phase4Ctx c)
	{
		Console.WriteLine("[Test 94] Alchemy Skills (15997/15998/15999): Rank Cap, Anti-Downgrade & Skill EXP");
		Player p1 = c.P1;
		p1.Inv.RemoveAll(true);

		// 1. Verify rank cap formula across all tiers
		Assert(CompoundDatLoader.ComputeMaxAllowedRank(0, 0, 0) == 10, "Unlearned maxRank == 10");
		Assert(CompoundDatLoader.ComputeMaxAllowedRank(1, 1, 0) == 14 && CompoundDatLoader.ComputeMaxAllowedRank(1, 30, 0) == 24,
			"Basic 15997 maxRank Lv1=14, Lv30=24");
		Assert(CompoundDatLoader.ComputeMaxAllowedRank(2, 1, 0) == 22 && CompoundDatLoader.ComputeMaxAllowedRank(2, 30, 0) == 32,
			"Mid 15998 maxRank Lv1=22, Lv30=32");
		Assert(CompoundDatLoader.ComputeMaxAllowedRank(3, 1, 0) == 30 && CompoundDatLoader.ComputeMaxAllowedRank(3, 30, 0) == 45,
			"High 15999 maxRank Lv1=30, Lv30=45");

		// 2. Verify high-rank inputs never breach MaxAllowedRank for unlearned player (no widen-to-255 bug)
		ItemPriceInfo hiMat = new ItemPriceInfo();
		hiMat.ItemID = 65419; hiMat.Type = 1; hiMat.Rank = 35; hiMat.Name = "HighRankInput";
		List<ItemPriceInfo> hiPair = new List<ItemPriceInfo>();
		hiPair.Add(hiMat); hiPair.Add(hiMat);
		CompoundContext unlearnedCtx = new CompoundContext();
		unlearnedCtx.AlchemyTier = 0;
		unlearnedCtx.AlchemySkillLevel = 0;
		int downgradeHits = 0;
		for (int seed = 1; seed <= 40; seed++)
		{
			CompoundResult res;
			Assert(CompoundDatLoader.TryCompound(hiPair, unlearnedCtx, new Random(seed), out res) && res.ResultItemId > 0,
				"Unlearned high-rank input seed=" + seed + " returned valid capped item");
			Assert(res.ResultRank <= 10 && res.MaxAllowedRank == 10,
				"Unlearned output rank " + res.ResultRank + " strictly <= MaxAllowedRank 10");
			if (res.Outcome == CompoundOutcome.Downgrade) downgradeHits++;
		}
		Assert(downgradeHits > 0, "Unlearned player experienced deterministic downgrade outcomes (" + downgradeHits + "/40)");

		// 3. Verify Book 3 prevents all downgrades across 40 deterministic seeds
		CompoundContext book3Ctx = new CompoundContext();
		book3Ctx.AlchemyTier = 0;
		book3Ctx.BookTier = 3;
		for (int seed = 1; seed <= 40; seed++)
		{
			CompoundResult res;
			Assert(CompoundDatLoader.TryCompound(hiPair, book3Ctx, new Random(seed), out res) && res.Outcome != CompoundOutcome.Downgrade,
				"Book 3 prevented downgrade on seed=" + seed);
			Assert(res.ResultRank <= 22 && res.MaxAllowedRank == 22,
				"Unlearned + Book 3 output rank " + res.ResultRank + " <= 22");
		}

		// 4. Verify AC23.ProcessCompound awards skill EXP to 15997 and prefers higher learned tier 15998
		Assert(p1.LearnSkill(CompoundDatLoader.SkillIdBasicAlchemy, 1, false), "Learned Basic Alchemy 15997 Lv1");
		Assert(p1.GetSkillExp(CompoundDatLoader.SkillIdBasicAlchemy) == 0u, "Initial 15997 EXP == 0");

		p1.Inv.AddItem((ushort)34011, 1); // slot 1: Book 3 (0% downgrade -> guaranteed EXP gain)
		p1.Inv.AddItem((ushort)10002, 1); // slot 2
		p1.Inv.AddItem((ushort)10002, 1); // slot 3
		DrainOutgoingPackets(p1);
		List<byte> slots1 = new List<byte>();
		slots1.Add(1); slots1.Add(2); slots1.Add(3);
		Assert(AC23.ProcessCompound(p1, slots1, new Random(77)), "ProcessCompound with 15997 + Book 3 succeeded");
		uint exp15997 = p1.GetSkillExp(CompoundDatLoader.SkillIdBasicAlchemy);
		Assert(exp15997 >= 5u, "Basic Alchemy 15997 gained skill EXP (got " + exp15997 + ")");
		List<byte[]> expPkts = DrainOutgoingPackets(p1);
		bool saw8_1_111 = expPkts.Exists(delegate(byte[] b) { return b != null && b.Length >= 8 && b[4] == 8 && b[5] == 1 && b[6] == 111; });
		Assert(saw8_1_111, "ProcessCompound emitted AC 8,1 statId=111 skill EXP sync packet");

		// Learn Mid Alchemy 15998 -> next compound should award EXP to 15998 (highest learned tier)
		Assert(p1.LearnSkill(CompoundDatLoader.SkillIdMidAlchemy, 1, false), "Learned Mid Alchemy 15998 Lv1");
		p1.Inv.RemoveAll(true);
		p1.Inv.AddItem((ushort)34011, 1); // slot 1
		p1.Inv.AddItem((ushort)10002, 1); // slot 2
		p1.Inv.AddItem((ushort)10002, 1); // slot 3
		Assert(AC23.ProcessCompound(p1, slots1, new Random(88)), "ProcessCompound with 15998 + Book 3 succeeded");
		Assert(p1.GetSkillExp(CompoundDatLoader.SkillIdMidAlchemy) >= 5u && p1.GetSkillExp(CompoundDatLoader.SkillIdBasicAlchemy) == exp15997,
			"Higher tier Mid Alchemy 15998 received EXP (" + p1.GetSkillExp(CompoundDatLoader.SkillIdMidAlchemy) + ") while 15997 stayed " + exp15997);
	}

	public static void T95_Alchemy_SpecialPairsUnbrokenAndFullBagRollbackWithBook(Phase4Ctx c)
	{
		Console.WriteLine("[Test 95] Special Pairs (Socket/Unsocket/Forge) Unbroken & Full-Bag Rollback Preserves Book + Materials");
		Player p1 = c.P1;
		p1.Inv.RemoveAll(true);

		// 1. Special pairs remain prioritized and functional
		p1.Inv.AddItem((ushort)10002, 1); // slot 1
		p1.Inv.AddItem((ushort)61044, 1); // slot 2
		List<byte> pair12 = new List<byte>();
		pair12.Add(1); pair12.Add(2);
		Assert(AC23.ProcessCompound(p1, pair12), "Gem socketing 10002 + 61044 succeeded");
		Assert(p1.Inv[1].ItemID == 10002 && p1.Inv[1].SocketID == 61044 && p1.Inv[2].ItemID == 0,
			"Socketed 61044 onto 10002");

		p1.Inv.AddItem((ushort)34155, 1); // slot 2
		Assert(AC23.ProcessCompound(p1, pair12), "Gem unsocketing 10002 + 34155 succeeded");
		Assert(p1.Inv[1].ItemID == 10002 && p1.Inv[1].SocketID == 0 && p1.Inv[2].ItemID == 61044,
			"Unsocketed 61044 back to bag");

		p1.Inv[2].Clear();
		p1.Inv.AddItem((ushort)34238, 1); // slot 2 (100% forge scroll)
		Assert(AC23.ProcessCompound(p1, pair12), "Forging 10002 + 34238 succeeded");
		Assert(p1.Inv[1].ItemID == 10002 && p1.Inv[1].Forge == 1 && p1.Inv[2].ItemID == 0,
			"Forged 10002 to +1");

		// 2. Full-bag alchemy with catalyst book (no slot freed -> rejected without losing book or materials)
		p1.Inv.RemoveAll(true);
		PhxItemInfo bookInfo = c.ItemDat.GetItemByID(34009);
		PhxItemInfo matInfo = c.ItemDat.GetItemByID(10002);
		PhxItemInfo fillInfo = c.ItemDat.GetItemByID(41001);
		Assert(bookInfo != null && matInfo != null && fillInfo != null, "Item.dat has 34009, 10002, 41001");

		InvItem bSlot = new InvItem(); bSlot.CopyFrom(bookInfo); bSlot.Ammt = 2;
		InvItem mSlot1 = new InvItem(); mSlot1.CopyFrom(matInfo); mSlot1.Ammt = 2;
		InvItem mSlot2 = new InvItem(); mSlot2.CopyFrom(matInfo); mSlot2.Ammt = 2;
		p1.Inv[1].CopyFrom(bSlot);
		p1.Inv[2].CopyFrom(mSlot1);
		p1.Inv[3].CopyFrom(mSlot2);
		for (byte s = 4; s <= 50; s++)
		{
			InvItem f = new InvItem();
			f.CopyFrom(fillInfo);
			f.Ammt = 50;
			p1.Inv[s].CopyFrom(f);
		}

		DrainOutgoingPackets(p1);
		List<byte> fullSlots = new List<byte>();
		fullSlots.Add(1); fullSlots.Add(2); fullSlots.Add(3);
		Assert(!AC23.ProcessCompound(p1, fullSlots, new Random(42)), "Full-bag compound with book safely rejected");
		List<byte[]> fullPkts = DrainOutgoingPackets(p1);
		bool sawReject13 = fullPkts.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 23 && b[5] == 13; });
		Assert(sawReject13, "Full-bag compound emitted AC 23,13 reject");
		Assert(p1.Inv[1].ItemID == 34009 && p1.Inv[1].Ammt == 2 &&
			p1.Inv[2].ItemID == 10002 && p1.Inv[2].Ammt == 2 &&
			p1.Inv[3].ItemID == 10002 && p1.Inv[3].Ammt == 2,
			"Full-bag rejection preserved catalyst book 34009 and all materials intact");
	}

	public static void T110_Pet_EquipForgeAndSocketPreservedAndApplied(Phase4Ctx c)
	{
		Console.WriteLine("[Test 110] Pet Equipment Forge & Socket Bonus Calculation, Unequip Preservation & DB Serialization");
		Player p1 = c.P1;
		p1.Inv.RemoveAll(true);
		for (byte s = 1; s <= 4; s++)
		{
			PetData oldPet = p1.GetPet(s);
			if (oldPet != null) p1.RemovePetByNpcId(oldPet.NpcID, false);
		}

		PetData pet = PetHelper.CreateByNpcId(14081); // Niss (no starter equip)
		Assert(pet != null && p1.AddPet(pet, false), "110a Created Niss with no starter equip");
		int baseAtk = pet.FullAtk;
		int baseSpd = pet.FullSpd;

		// 1. Place 22166 雪白貓耳 (ATK+30, SPD+20) forged +10 and socketed with 61044 in bag slot 1
		p1.Inv.AddItem((ushort)22166, 1);
		p1.Inv[1].Forge = 10;
		p1.Inv[1].SocketID = 61044;

		Assert(AC23.ProcessPetEquip(p1, pet.Slot, 1), "110b Equipped forged 22166 (+10) onto pet");
		Assert(pet.EquipIds[0] == 22166 && pet.EquipForges[0] == 10 && pet.EquipSockets[0] == 61044,
			"110b PetData stored EquipIds=22166, EquipForges=10, EquipSockets=61044");
		// 22166 has 2 positive stats (ATK+30, SPD+20) -> Forge +10 adds +10 to each (plus gem bonus)
		Assert(pet.FullAtk >= baseAtk + 40 && pet.FullSpd >= baseSpd + 30,
			"110b Pet FullAtk (" + pet.FullAtk + " vs base " + baseAtk + ") & FullSpd (" + pet.FullSpd + " vs base " + baseSpd + ") include +10 Forge bonus");

		// 2. SerializeEquips / DeserializeEquips round-trip preserves Forge & Socket
		string ser = pet.SerializeEquips();
		PetData loaded = new PetData();
		loaded.DeserializeEquips(ser);
		Assert(loaded.EquipIds[0] == 22166 && loaded.EquipForges[0] == 10 && loaded.EquipSockets[0] == 61044,
			"110c SerializeEquips/DeserializeEquips preserved Forge=10 & Socket=61044 (" + ser + ")");

		// 3. EquipLogin packet carries Forge=10 and SocketID=61044
		DrainOutgoingPackets(p1);
		p1.SendPetEquipLogin(pet.Slot, 22166, 0, 10, 0, 61044, 0);
		List<byte[]> eqPkts = DrainOutgoingPackets(p1);
		byte[] rawEq = (eqPkts.Count > 0) ? eqPkts[0] : null;
		Assert(rawEq != null && rawEq.Length >= 27 && rawEq[4] == 23 && rawEq[5] == 24 && rawEq[22] == 10 &&
			(ushort)(rawEq[12] | (rawEq[13] << 8)) == 61044,
			"110c AC 23,24 EquipLogin packet encodes Forge=10 and SocketID=61044");

		// 4. Unequipping back to bag preserves Forge=10 & SocketID=61044 and removes bonus from pet
		Assert(AC23.ProcessPetUnequip(p1, pet.Slot, 1, 1), "110d Unequipped 22166 back to bag slot 1");
		Assert(p1.Inv[1].ItemID == 22166 && p1.Inv[1].Forge == 10 && p1.Inv[1].SocketID == 61044,
			"110d Unequipped bag item preserved Forge=10 & SocketID=61044");
		Assert(pet.FullAtk == baseAtk && pet.FullSpd == baseSpd,
			"110d Pet stats returned to exact base values after unequip");
	}

	public static void T227_Alchemy_ChaosCrystalDualLayerAC23_127(Phase4Ctx c)
	{
		Console.WriteLine("[T227] Chaos Crystal Dual-Layer (BombID 1..16 + SocketID Coexistence, AC 23,127)");
		Player p1 = c.P1;
		AC23 ac23 = new AC23();
		for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();

		// 1. Put 10002 (ATK+1, DEF+1) in slot 1 with SocketID=61044 (+50 split -> +25 ATK, +25 DEF)
		Assert(p1.Inv.AddItem((ushort)10002, 1) > 0, "227a Added 10002");
		p1.Inv[1].SocketID = 61044;
		// Put 61080 (真混沌結晶, 100% +1 stage) in slot 2
		Assert(p1.Inv.AddItem((ushort)61080, 1) > 0, "227a Added 61080");
		DrainOutgoingPackets(p1);

		RecievePacket pkt = new RecievePacket(new byte[] { 244, 68, 4, 0, 23, 127, 1, 2 });
		pkt.Unpack8();
		ac23.ProcessPkt(p1, pkt);
		Assert(p1.Inv[1].SocketID == 61044 && p1.Inv[1].BombID == 1 && p1.Inv[2].ItemID == 0,
			"227b AC 23,127 with 61080 upgraded BombID 0->1 while preserving SocketID=61044");

		// 2. Equip and confirm BOTH SocketID (+25/+25) and BombID=1 (+3/+3) stack!
		Item eqItem = new Item(p1.Inv[1]);
		p1.Wear(3, eqItem);
		Assert(p1[3].ATK == 1 + 25 + 3 && p1[3].DEF == 1 + 25 + 3,
			"227c Equipped 10002 stacks SocketID (+25/+25) and BombID=1 (+3/+3) -> ATK=" + p1[3].ATK + " DEF=" + p1[3].DEF);

		// 3. Verify AC 23,11 encodes BombID=1 at +16 (obj[13])
		byte[] ac23_11 = p1._23_11Data;
		Assert(ac23_11[6 + 3 + 13] == 1, "227c AC 23,11 encodes BombID=1 at obj[13]");
		p1.unWear(3);

		// 4. Verify 61078 (stage crystal) is rejected from direct normal socketing
		p1.Inv[1].SocketID = 0;
		p1.Inv[2].Clear();
		Assert(p1.Inv.AddItem((ushort)61078, 1) > 0, "227d Added 61078 stage crystal");
		RecievePacket badSock = new RecievePacket(new byte[] { 244, 68, 5, 0, 23, 14, 2, 1, 2 });
		badSock.Unpack8();
		ac23.ProcessPkt(p1, badSock);
		Assert(p1.Inv[1].SocketID == 0 && p1.Inv[2].ItemID == 61078,
			"227d Direct normal socketing rejected stage crystal 61078 without consuming it");

		// 5. Verify BombID capped at 16 (+96 total -> +48/+48 on 10002)
		p1.Inv[1].BombID = 16;
		Equip maxEq = new Equip();
		maxEq.CopyFrom(c.ItemDat.GetItemByID(10002));
		maxEq.BombID = 16;
		Assert(maxEq.ATK == 1 + 48 && maxEq.DEF == 1 + 48,
			"227e BombID=16 adds +96 total (+48/+48 on 10002) -> ATK=" + maxEq.ATK + " DEF=" + maxEq.DEF);

		// 6. Verify tiered rates
		Assert(AC23.GetChaosSuccessRatePct(0, 61080) == 100
			&& AC23.GetChaosSuccessRatePct(0, 61062) == 70
			&& AC23.GetChaosSuccessRatePct(5, 61079) == 50
			&& AC23.GetChaosSuccessRatePct(10, 61062) == 30,
			"227f Tiered Chaos Crystal success rates (70%/50%/30%, 61080=100%)");
	}

	public static void T229_Alchemy_LimitMagicStoneDualLayer(Phase4Ctx c)
	{
		Console.WriteLine("[T229] Limit Magic Stone Dual-Layer (61081..61083, BombID 17..32, +102..+192, AC 23,127)");
		Player p1 = c.P1;
		AC23 ac23 = new AC23();
		for (byte s = 1; s <= 50; s++) p1.Inv[s].Clear();

		// 1. Setup 10002 (ATK+1, DEF+1) in slot 1 with SocketID=61044 (+25 ATK, +25 DEF)
		Assert(p1.Inv.AddItem((ushort)10002, 1) > 0, "229a Added 10002");
		p1.Inv[1].SocketID = 61044;
		p1.Inv[1].BombID = 15;

		// 2. BombID < 16 must reject 61081/61082/61083 without consuming item
		ushort[] limitIds = new ushort[] { 61081, 61082, 61083 };
		for (int i = 0; i < limitIds.Length; i++)
		{
			p1.Inv[2].Clear();
			Assert(p1.Inv.AddItem(limitIds[i], 1) > 0, "229b Added " + limitIds[i]);
			DrainOutgoingPackets(p1);
			RecievePacket rej = new RecievePacket(new byte[] { 244, 68, 4, 0, 23, 127, 1, 2 });
			rej.Unpack8();
			ac23.ProcessPkt(p1, rej);
			Assert(p1.Inv[1].BombID == 15 && p1.Inv[2].ItemID == limitIds[i] && p1.Inv[2].Ammt == 1,
				"229b BombID=15 rejected " + limitIds[i] + " without consuming it");
		}

		// 3. BombID == 16 must reject 61062/61079/61080 without consuming item
		p1.Inv[1].BombID = 16;
		ushort[] chaosIds = new ushort[] { 61062, 61079, 61080 };
		for (int i = 0; i < chaosIds.Length; i++)
		{
			p1.Inv[2].Clear();
			Assert(p1.Inv.AddItem(chaosIds[i], 1) > 0, "229c Added " + chaosIds[i]);
			DrainOutgoingPackets(p1);
			RecievePacket rej = new RecievePacket(new byte[] { 244, 68, 4, 0, 23, 127, 1, 2 });
			rej.Unpack8();
			ac23.ProcessPkt(p1, rej);
			Assert(p1.Inv[1].BombID == 16 && p1.Inv[2].ItemID == chaosIds[i] && p1.Inv[2].Ammt == 1,
				"229c BombID=16 rejected " + chaosIds[i] + " without consuming it");
		}

		// 4. BombID == 16 with 61081 (first Limit Magic Stone) is guaranteed 100% success (16 -> 17)
		p1.Inv[2].Clear();
		Assert(p1.Inv.AddItem((ushort)61081, 1) > 0, "229d Added 61081");
		DrainOutgoingPackets(p1);
		RecievePacket firstLim = new RecievePacket(new byte[] { 244, 68, 4, 0, 23, 127, 1, 2 });
		firstLim.Unpack8();
		ac23.ProcessPkt(p1, firstLim);
		Assert(p1.Inv[1].BombID == 17 && p1.Inv[1].SocketID == 61044 && p1.Inv[2].ItemID == 0,
			"229d First 61081 at BombID=16 succeeded 100% -> BombID=17 while preserving SocketID=61044");

		// 5. Upgrade from 17 -> 32 consecutively using 61083 (100% success)
		for (int target = 18; target <= 32; target++)
		{
			p1.Inv[2].Clear();
			Assert(p1.Inv.AddItem((ushort)61083, 1) > 0, "229e Added 61083 for stage " + target);
			RecievePacket up = new RecievePacket(new byte[] { 244, 68, 4, 0, 23, 127, 1, 2 });
			up.Unpack8();
			ac23.ProcessPkt(p1, up);
			Assert(p1.Inv[1].BombID == (byte)target && p1.Inv[2].ItemID == 0,
				"229e 61083 upgraded BombID to " + target);
		}

		// 6. BombID == 32 rejects further 61083 without consuming it
		p1.Inv[2].Clear();
		Assert(p1.Inv.AddItem((ushort)61083, 1) > 0, "229f Added 61083 at cap");
		RecievePacket atCap = new RecievePacket(new byte[] { 244, 68, 4, 0, 23, 127, 1, 2 });
		atCap.Unpack8();
		ac23.ProcessPkt(p1, atCap);
		Assert(p1.Inv[1].BombID == 32 && p1.Inv[2].ItemID == 61083 && p1.Inv[2].Ammt == 1,
			"229f BombID=32 rejected 61083 without consuming it");

		// 7. Verify BombID=32 adds +192 total (+96/+96 on 10002) and stacks independently with SocketID=61044 (+25/+25)
		Equip maxEq = new Equip();
		maxEq.CopyFrom(c.ItemDat.GetItemByID(10002));
		maxEq.SocketID = 61044;
		maxEq.BombID = 32;
		Assert(maxEq.ATK == 1 + 25 + 96 && maxEq.DEF == 1 + 25 + 96,
			"229g BombID=32 (+96/+96) stacks independently with SocketID=61044 (+25/+25) -> ATK=" + maxEq.ATK + " DEF=" + maxEq.DEF);

		// 8. Verify 61081 failure downgrades at most to 16 (never below 16)
		bool saw61081DowngradeTo16 = false;
		for (int trial = 0; trial < 40; trial++)
		{
			p1.Inv[1].BombID = 17;
			p1.Inv[2].Clear();
			Assert(p1.Inv.AddItem((ushort)61081, 1) > 0, "229h Added 61081 trial " + trial);
			RecievePacket pFail = new RecievePacket(new byte[] { 244, 68, 4, 0, 23, 127, 1, 2 });
			pFail.Unpack8();
			ac23.ProcessPkt(p1, pFail);
			Assert(p1.Inv[1].BombID >= 16 && p1.Inv[1].BombID <= 18,
				"229h 61081 at BombID=17 never drops below 16 (got " + p1.Inv[1].BombID + ")");
			if (p1.Inv[1].BombID == 16)
			{
				saw61081DowngradeTo16 = true;
				break;
			}
		}
		Assert(saw61081DowngradeTo16, "229h Observed 61081 failure downgrade 17->16");

		// 9. Verify 61082 failure never downgrades
		bool saw61082KeepStage = false;
		for (int trial = 0; trial < 30; trial++)
		{
			p1.Inv[1].BombID = 27; // 20% success, 80% fail
			p1.Inv[2].Clear();
			Assert(p1.Inv.AddItem((ushort)61082, 1) > 0, "229i Added 61082 trial " + trial);
			RecievePacket pShadow = new RecievePacket(new byte[] { 244, 68, 4, 0, 23, 127, 1, 2 });
			pShadow.Unpack8();
			ac23.ProcessPkt(p1, pShadow);
			Assert(p1.Inv[1].BombID >= 27 && p1.Inv[1].BombID <= 28,
				"229i 61082 at BombID=27 never downgrades (got " + p1.Inv[1].BombID + ")");
			if (p1.Inv[1].BombID == 27)
			{
				saw61082KeepStage = true;
				break;
			}
		}
		Assert(saw61082KeepStage, "229i Observed 61082 failure keeping stage 27");

		// 10. Verify 61084..61099 cannot be directly socketed as normal gems
		p1.Inv[1].SocketID = 0;
		ushort[] limitStageSamples = new ushort[] { 61084, 61099 };
		for (int i = 0; i < limitStageSamples.Length; i++)
		{
			p1.Inv[2].Clear();
			Assert(p1.Inv.AddItem(limitStageSamples[i], 1) > 0, "229j Added stage sample " + limitStageSamples[i]);
			RecievePacket badSock = new RecievePacket(new byte[] { 244, 68, 5, 0, 23, 14, 2, 1, 2 });
			badSock.Unpack8();
			ac23.ProcessPkt(p1, badSock);
			Assert(p1.Inv[1].SocketID == 0 && p1.Inv[2].ItemID == limitStageSamples[i],
				"229j Direct normal socketing rejected " + limitStageSamples[i] + " without consuming it");
		}

		// 11. Verify tiered rates & stage/enhancer display names
		Assert(AC23.GetChaosSuccessRatePct(16, 61081) == 100
			&& AC23.GetChaosSuccessRatePct(16, 61082) == 100
			&& AC23.GetChaosSuccessRatePct(17, 61081) == 50
			&& AC23.GetChaosSuccessRatePct(21, 61082) == 50
			&& AC23.GetChaosSuccessRatePct(22, 61081) == 35
			&& AC23.GetChaosSuccessRatePct(26, 61082) == 35
			&& AC23.GetChaosSuccessRatePct(27, 61081) == 20
			&& AC23.GetChaosSuccessRatePct(31, 61082) == 20
			&& AC23.GetChaosSuccessRatePct(31, 61083) == 100,
			"229k Tiered Limit Magic Stone success rates (100%/50%/35%/20%, 61083=100%)");
		Assert(AC23.GetChaosStageName(17) == "晨星魔導石"
			&& AC23.GetChaosStageName(32) == "恆彩魔導石"
			&& AC23.GetChaosEnhancerName(61081, "測試用") == "極限魔導石"
			&& AC23.GetChaosEnhancerName(61082, "") == "影極限魔導石"
			&& AC23.GetChaosEnhancerName(61083, "測試用") == "真極限魔導石",
			"229l Limit Magic Stone stage & enhancer display name fallbacks");
	}

	public static void T243_AC23_UnsocketSaddleAndRebirthAudit(Phase4Ctx c)
	{
		Console.WriteLine("[T243] AC23 Unified Unsocket (34155 Rank<=25), Pet Saddle Stats & Rebirth Unlock");
		Player p1 = c.P1;
		AC23 ac23 = new AC23();
		ClearBag(p1);

		// (a) Both AC 23,14 and AC 23,86 enforce 34155 Rank <= 25 symmetrically on high-rank diamond (61049)
		{
			PhxItemInfo eqInfo = c.ItemDat.GetItemByID(10002) ?? new PhxItemInfo { ItemID = 10002, cellwidth = 1, cellheight = 1, Equippos = 3 };
			p1.Inv[1].CopyFrom(eqInfo);
			p1.Inv[1].Ammt = 1;
			p1.Inv[1].SocketID = 61049; // Rank > 25
			Assert(p1.Inv.AddItem(34155, 1) > 0, "T243a Added 34155 small plier");
			byte plierSlot = 0;
			Assert(p1.Inv.ContainsItem(34155, out plierSlot), "T243a Found 34155 at slot " + plierSlot);

			// Entry 1: AC 23,14 compound
			DrainOutgoingPackets(p1);
			RecievePacket p14 = MakeClientPacket(new byte[] { 23, 14, 2, 1, plierSlot });
			p14.Unpack8();
			ac23.ProcessPkt(p1, p14);
			List<byte[]> out14 = DrainOutgoingPackets(p1);
			Assert(p1.Inv[1].SocketID == 61049 && p1.Inv[plierSlot].ItemID == 34155,
				"T243a AC 23,14 rejected 34155 on Rank>25 diamond 61049 without consuming plier");
			Assert(CountUnlock23_15(out14) == 1, "T243a AC 23,14 emitted 1x AC 23,15 unlock");

			// Entry 2: AC 23,86 UI unsocket
			DrainOutgoingPackets(p1);
			RecievePacket p86 = MakeClientPacket(new byte[] { 23, 86, 1, plierSlot, 0 });
			p86.Unpack8();
			ac23.ProcessPkt(p1, p86);
			List<byte[]> out86 = DrainOutgoingPackets(p1);
			Assert(p1.Inv[1].SocketID == 61049 && p1.Inv[plierSlot].ItemID == 34155,
				"T243a AC 23,86 rejected 34155 on Rank>25 diamond 61049 without consuming plier");
			Assert(CountUnlock23_15(out86) == 1, "T243a AC 23,86 emitted 1x AC 23,15 unlock");
			ClearBag(p1);
		}

		// (b) AC 23,136 ProcessEnhancePetSaddle emits SendPetAllStats (AC 8,2,4)
		{
			PetData pet = new PetData();
			pet.NpcID = 17001;
			pet.Level = 50;
			pet.Slot = 1;
			pet.EnsureArrays();
			pet.EquipIds[5] = 25535;
			pet.EquipForges[5] = 0;
			p1.RemovePet(1, false);
			Assert(p1.AddPet(pet, false), "T243b Added pet with saddle 25535");
			PhxItemInfo pillInfo = c.ItemDat.GetItemByID(34477) ?? new PhxItemInfo { ItemID = 34477, cellwidth = 1, cellheight = 1 };
			p1.Inv[1].CopyFrom(pillInfo);
			p1.Inv[1].Ammt = 1;
			DrainOutgoingPackets(p1);
			Assert(AC23.ProcessEnhancePetSaddle(p1, 1, 1), "T243b ProcessEnhancePetSaddle succeeded");
			List<byte[]> sadOut = DrainOutgoingPackets(p1);
			bool sawPetStat = false;
			for (int i = 0; i < sadOut.Count; i++)
			{
				byte[] b = sadOut[i];
				if (b != null && b.Length >= 7 && b[4] == 8 && b[5] == 2 && b[6] == 4) sawPetStat = true;
			}
			Assert(sawPetStat, "T243b ProcessEnhancePetSaddle emitted SendPetAllStats (AC 8,2,4)");
			p1.RemovePet(1, false);
			ClearBag(p1);
		}

		// (c) AC 23,135 RecvCompanionRebirthPill guarantees AC 23,211,10 unlock on rejection
		{
			DrainOutgoingPackets(p1);
			RecievePacket p135 = MakeClientPacket(new byte[] { 23, 135, 1, 1 });
			p135.Unpack8();
			ac23.ProcessPkt(p1, p135);
			List<byte[]> out135 = DrainOutgoingPackets(p1);
			bool saw23_211_10 = false;
			for (int i = 0; i < out135.Count; i++)
			{
				byte[] b = out135[i];
				if (b != null && b.Length >= 7 && b[4] == 23 && b[5] == 211 && b[6] == 10) saw23_211_10 = true;
			}
			Assert(saw23_211_10, "T243c AC 23,135 emitted AC 23,211,10 unlock on rejected slot");
		}

		Console.WriteLine("  [PASS] T243_AC23_UnsocketSaddleAndRebirthAudit");
	}
}
