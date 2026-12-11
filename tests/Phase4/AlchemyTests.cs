using System;
using System.Collections.Generic;
using Game;
using Game.Code;
using Network;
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
}
