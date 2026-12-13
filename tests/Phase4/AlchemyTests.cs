using System;
using System.Collections.Generic;
using System.IO;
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

		// 4. Equip socketed+forged 10002 via AC 23,11 -> check stats & _23_11Data (20B/equip)
		p1.ProcessSocket(p1, new RecievePacket(new byte[] { 244, 68, 3, 0, 23, 11, 1 }));
		Assert(p1[3].ItemID == 10002 && p1[3].SocketID == 61044 && p1[3].Forge == 1,
			"Equipped 10002 preserved SocketID=61044 & Forge=1");
		// Base 10002: ATK+1, DEF+1 (2 positive stats -> Forge+1 adds +1 ATK, +1 DEF); 61044 (+50 split 2 ways): +25 ATK, +25 DEF -> Total ATK=27, DEF=27
		Assert(p1[3].ATK == 27 && p1[3].DEF == 27,
			"Equipped 10002 ATK==27, DEF==27 (got ATK=" + p1[3].ATK + ", DEF=" + p1[3].DEF + ")");

		byte[] ac23_11 = p1._23_11Data;
		Assert(ac23_11.Length == 6 + 20, "_23_11Data 1 equip len == 26 (got " + ac23_11.Length + ")");
		Assert(ac23_11[6 + 3 + 12] == 1, "_23_11Data encodes Forge=1 at obj[12] (+15, right before SewID)");
		ushort eqWireSock = BitConverter.ToUInt16(ac23_11, 6 + 5);
		Assert(eqWireSock == 61044, "_23_11Data encodes SocketID=61044 at +5..+6 (got " + eqWireSock + ")");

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
			ac23.ProcessPkt(p1, makeAc23Pkt(89, new byte[] { 4, 16, 1 }));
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
			ac23.ProcessPkt(p1, makeAc23Pkt(89, new byte[] { 4, 16, 1 }));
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
}
