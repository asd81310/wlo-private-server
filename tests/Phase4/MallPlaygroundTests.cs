using System;
using System.Collections.Generic;
using System.Reflection;
using DataBase;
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
			Assert(catCount == 46 && catBuf.Length == 8 + catCount * 10,
				"AC75.CatalogPacket exact 10B/item stride (count=" + catCount + ", len=" + catBuf.Length + ")");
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
}
