using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using DataBase;
using DataFiles;
using Game;
using Game.Code;
using Server;
using Wonderland_Private_Server.ActionCodes;

static partial class Phase4Tests
{
	private static Type GetGlobalType()
	{
		Type t = typeof(AC75).Assembly.GetType("System.cGlobal");
		Assert(t != null, "Resolve internal System.cGlobal via reflection");
		return t;
	}

	private static object GetGlobalField(string fieldName)
	{
		Type t = GetGlobalType();
		FieldInfo fi = t.GetField(fieldName, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
		Assert(fi != null, "System.cGlobal." + fieldName + " exists");
		return fi.GetValue(null);
	}

	private static void SetGlobalField(string fieldName, object value)
	{
		Type t = GetGlobalType();
		FieldInfo fi = t.GetField(fieldName, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
		Assert(fi != null, "System.cGlobal." + fieldName + " exists");
		fi.SetValue(null, value);
	}

	private static void InjectTestUser(Player p, uint charId, int initialIm)
	{
		User acc = new User();
		acc.DataBaseID = charId - 10000u;
		acc.UserName = "gm_test_" + charId;
		acc.IM = initialIm;
		p.Slot = 1;
		FieldInfo fi = typeof(Player).GetField("m_useracc", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
		Assert(fi != null, "Player.m_useracc exists");
		fi.SetValue(p, acc);
	}

	private static int CountBagItem(Player p, ushort itemId)
	{
		int total = 0;
		if (p == null || p.Inv == null) return 0;
		for (byte s = 1; s <= 50; s++)
		{
			InvItem cell = p.Inv[s];
			if (cell != null && cell.ItemID == itemId && cell.Ammt > 0)
			{
				total += cell.Ammt;
			}
		}
		return total;
	}

	private static bool HasPacketPrefix(List<byte[]> pkts, byte ac, byte sub)
	{
		if (pkts == null) return false;
		for (int i = 0; i < pkts.Count; i++)
		{
			byte[] b = pkts[i];
			if (b != null && b.Length >= 6 && b[4] == ac && b[5] == sub)
			{
				return true;
			}
		}
		return false;
	}

	/// <summary>T105: /api/characters 與 /api/character 正確回傳線上角色狀態與 JSON 格式</summary>
	public static void T105_GmWeb_CharactersListAndDetail(Phase4Ctx c)
	{
		object prevCdb = GetGlobalField("gCharacterDataBase");
		object prevUdb = GetGlobalField("gUserDataBase");
		try
		{
			SetGlobalField("gCharacterDataBase", c.Cdb);
			SetGlobalField("gUserDataBase", null);

			InjectTestUser(c.P1, c.Cid1, 1234);
			c.P1.SetGold(56789);
			c.P1.LoginMap = 12000;

			GmApiResponse listResp = GmWebServer.HandleApiRequest("GET", "/api/characters", null);
			Assert(listResp != null && listResp.StatusCode == 200, "GET /api/characters status 200");
			Assert(listResp.Body.IndexOf("\"ok\":true", StringComparison.Ordinal) >= 0, "List response ok=true");
			Assert(listResp.Body.IndexOf("\"charId\":" + c.Cid1, StringComparison.Ordinal) >= 0, "List includes P1 charId");
			Assert(listResp.Body.IndexOf("\"online\":true", StringComparison.Ordinal) >= 0, "List marks online=true");
			int idxOnline = listResp.Body.IndexOf("\"online\":true", StringComparison.Ordinal);
			int idxOffline = listResp.Body.IndexOf("\"online\":false", StringComparison.Ordinal);
			if (idxOffline >= 0)
			{
				Assert(idxOnline < idxOffline, "Online characters pinned before offline characters");
			}

			GmApiResponse detResp = GmWebServer.HandleApiRequest("GET", "/api/character?charId=" + c.Cid1, null);
			Assert(detResp != null && detResp.StatusCode == 200, "GET /api/character status 200");
			Assert(detResp.Body.IndexOf("\"ok\":true", StringComparison.Ordinal) >= 0, "Detail ok=true");
			Assert(detResp.Body.IndexOf("\"gold\":56789", StringComparison.Ordinal) >= 0, "Detail returns live gold");
			Assert(detResp.Body.IndexOf("\"im\":1234", StringComparison.Ordinal) >= 0, "Detail returns live IM");
			Assert(detResp.Body.IndexOf("\"bag\":[", StringComparison.Ordinal) >= 0, "Detail contains bag array");
			Assert(detResp.Body.IndexOf("\"pets\":[", StringComparison.Ordinal) >= 0, "Detail contains pets array");
			Assert(detResp.Body.IndexOf("\"skills\":[", StringComparison.Ordinal) >= 0, "Detail contains skills array");
			Assert(detResp.Body.IndexOf("\"quests\":[", StringComparison.Ordinal) >= 0, "Detail contains quests array");
		}
		finally
		{
			SetGlobalField("gCharacterDataBase", prevCdb);
			SetGlobalField("gUserDataBase", prevUdb);
		}
	}

	/// <summary>T106: /api/char/points (IM+金幣同步封包)、/api/char/stats、/api/char/quick (heal/peace_ramen_on)</summary>
	public static void T106_GmWeb_PointsStatsAndQuickActions(Phase4Ctx c)
	{
		object prevCdb = GetGlobalField("gCharacterDataBase");
		object prevUdb = GetGlobalField("gUserDataBase");
		try
		{
			SetGlobalField("gCharacterDataBase", c.Cdb);
			SetGlobalField("gUserDataBase", null);

			InjectTestUser(c.P1, c.Cid1, 500);
			c.P1.SetGold(1000);
			DrainOutgoingPackets(c.P1);

			// 1. Points: update IM & Gold
			string ptsBody = "{\"charId\":" + c.Cid1 + ",\"im\":8888,\"gold\":250000}";
			GmApiResponse ptsResp = GmWebServer.HandleApiRequest("POST", "/api/char/points", ptsBody);
			Assert(ptsResp.StatusCode == 200, "POST /api/char/points status 200");
			Assert(c.P1.UserAcc.IM == 8888, "UserAcc.IM updated to 8888");
			Assert(c.P1.Gold == 250000u, "Player.Gold updated to 250000");

			List<byte[]> pkts = DrainOutgoingPackets(c.P1);
			Assert(HasPacketPrefix(pkts, 26, 4), "SendGold emitted AC 26,4");
			Assert(HasPacketPrefix(pkts, 75, 3) || HasPacketPrefix(pkts, 75, 9), "AC75.SendBalance emitted AC 75,3/9");

			// 2. Stats: level, str, con, skillPoints, reborn, job
			string stBody = "{\"charId\":" + c.Cid1 + ",\"level\":50,\"str\":120,\"con\":80,\"skillPoints\":33,\"reborn\":true,\"job\":2}";
			GmApiResponse stResp = GmWebServer.HandleApiRequest("POST", "/api/char/stats", stBody);
			Assert(stResp.StatusCode == 200, "POST /api/char/stats status 200");
			Assert(c.P1.Level == 50, "Player.Level updated to 50");
			Assert(c.P1.Str == 120 && c.P1.Con == 80, "Player base stats updated");
			Assert(c.P1.SkillPoints == 33, "Player.SkillPoints updated");
			Assert(c.P1.Reborn && c.P1.Job == RebornJob.Warrior, "Player reborn & job updated");

			// 3. Quick: heal & peace_ramen_on
			c.P1.CurHP = 1;
			c.P1.CurSP = 1;
			GmApiResponse healResp = GmWebServer.HandleApiRequest("POST", "/api/char/quick", "{\"charId\":" + c.Cid1 + ",\"action\":\"heal\"}");
			Assert(healResp.StatusCode == 200, "Quick heal status 200");
			Assert(c.P1.CurHP == c.P1.FullHP && c.P1.CurSP == c.P1.FullSP, "Heal restored full HP/SP");

			GmApiResponse ramenResp = GmWebServer.HandleApiRequest("POST", "/api/char/quick", "{\"charId\":" + c.Cid1 + ",\"action\":\"peace_ramen_on\",\"minutes\":45}");
			Assert(ramenResp.StatusCode == 200, "Quick peace_ramen_on status 200");
			Assert(c.P1.IsPeaceRamenActive(), "PeaceRamen is active");
		}
		finally
		{
			SetGlobalField("gCharacterDataBase", prevCdb);
			SetGlobalField("gUserDataBase", prevUdb);
		}
	}

	/// <summary>T107: /api/search/items、/api/char/give-item、/api/char/bag-delete</summary>
	public static void T107_GmWeb_ItemSearchGiveAndBagDelete(Phase4Ctx c)
	{
		object prevCdb = GetGlobalField("gCharacterDataBase");
		try
		{
			SetGlobalField("gCharacterDataBase", c.Cdb);

			ushort targetItemId = 10093;
			if (ItemDatLoader.Get(targetItemId) == null)
			{
				foreach (ItemPriceInfo it in ItemDatLoader.GetAll())
				{
					if (it != null && it.ItemID > 0) { targetItemId = it.ItemID; break; }
				}
			}

			GmApiResponse srResp = GmWebServer.HandleApiRequest("GET", "/api/search/items?q=" + targetItemId + "&limit=10", null);
			Assert(srResp.StatusCode == 200, "GET /api/search/items status 200");
			Assert(srResp.Body.IndexOf("\"itemId\":" + targetItemId, StringComparison.Ordinal) >= 0, "Search items returned targetItemId");

			// Give item
			GmApiResponse giveResp = GmWebServer.HandleApiRequest("POST", "/api/char/give-item",
				"{\"charId\":" + c.Cid1 + ",\"itemId\":" + targetItemId + ",\"qty\":2}");
			Assert(giveResp.StatusCode == 200, "POST /api/char/give-item status 200");
			Assert(CountBagItem(c.P1, targetItemId) >= 2, "Player inventory received targetItemId x2");

			// Find first occupied slot and delete it
			byte occupiedSlot = 0;
			for (byte s = 1; s <= 50; s++)
			{
				if (c.P1.Inv[s] != null && c.P1.Inv[s].ItemID == targetItemId) { occupiedSlot = s; break; }
			}
			Assert(occupiedSlot > 0, "Found occupied bag slot");

			GmApiResponse delOne = GmWebServer.HandleApiRequest("POST", "/api/char/bag-delete",
				"{\"charId\":" + c.Cid1 + ",\"slot\":" + occupiedSlot + "}");
			Assert(delOne.StatusCode == 200, "POST /api/char/bag-delete single slot status 200");
			Assert(c.P1.Inv[occupiedSlot] == null || c.P1.Inv[occupiedSlot].ItemID == 0, "Deleted bag slot is now empty");

			// Give again then clear all (slot=0)
			GmWebServer.HandleApiRequest("POST", "/api/char/give-item",
				"{\"charId\":" + c.Cid1 + ",\"itemId\":" + targetItemId + ",\"qty\":1}");
			GmApiResponse delAll = GmWebServer.HandleApiRequest("POST", "/api/char/bag-delete",
				"{\"charId\":" + c.Cid1 + ",\"slot\":0}");
			Assert(delAll.StatusCode == 200, "POST /api/char/bag-delete clear all status 200");
			Assert(CountBagItem(c.P1, targetItemId) == 0, "Clear all removed all items");
		}
		finally
		{
			SetGlobalField("gCharacterDataBase", prevCdb);
		}
	}

	/// <summary>T108: 夥伴召喚（含變體人寵自動配專武）、友好度/原地轉生、技能與任務旗標</summary>
	public static void T108_GmWeb_PetSkillAndQuestManagement(Phase4Ctx c)
	{
		object prevCdb = GetGlobalField("gCharacterDataBase");
		try
		{
			SetGlobalField("gCharacterDataBase", c.Cdb);

			// 1. Summon variant human companion 17999 (帝國蘿卡 -> auto-equips 10093 帝國銀彎刀)
			GmApiResponse addPetResp = GmWebServer.HandleApiRequest("POST", "/api/char/pet/add",
				"{\"charId\":" + c.Cid1 + ",\"npcId\":17999,\"level\":30}");
			Assert(addPetResp.StatusCode == 200, "POST /api/char/pet/add status 200");
			PetData pet = c.P1.GetPet(1);
			Assert(pet != null && pet.NpcID == 17999, "Pet slot 1 has NpcID 17999");
			bool hasWeapon10093 = false;
			for (int eq = 0; eq < 6; eq++)
			{
				if (pet.GetEquipId(eq) == 10093) { hasWeapon10093 = true; break; }
			}
			Assert(hasWeapon10093, "Variant companion auto-equipped exclusive weapon 10093");

			// 2. Update pet amity + in-place rebirth to 31082 (帝國蘿卡(轉生))
			GmApiResponse updPetResp = GmWebServer.HandleApiRequest("POST", "/api/char/pet/update",
				"{\"charId\":" + c.Cid1 + ",\"slot\":1,\"amity\":100,\"rebornNpcId\":31082}");
			Assert(updPetResp.StatusCode == 200, "POST /api/char/pet/update rebirth status 200");
			Assert(pet.Amity == 100, "Pet amity updated to 100");
			Assert(pet.NpcID == 31082 && pet.Reborn, "Pet reborn in-place to 31082");

			// 3. Skill set
			ushort testSkillId = 10001;
			foreach (SkillInfo si in SkillDatLoader.GetAll())
			{
				if (si != null && si.SkillID > 0) { testSkillId = si.SkillID; break; }
			}
			GmApiResponse skResp = GmWebServer.HandleApiRequest("POST", "/api/char/skill/set",
				"{\"charId\":" + c.Cid1 + ",\"skillId\":" + testSkillId + ",\"level\":10}");
			Assert(skResp.StatusCode == 200, "POST /api/char/skill/set status 200");
			Assert(c.P1.GetSkillLevel(testSkillId) == 10, "Player learned skill at level 10");

			// 4. Quest flag set & delete
			GmApiResponse qSet = GmWebServer.HandleApiRequest("POST", "/api/char/quest/set",
				"{\"charId\":" + c.Cid1 + ",\"questId\":45001,\"value\":7}");
			Assert(qSet.StatusCode == 200, "POST /api/char/quest/set status 200");
			Assert(c.P1.GetQuestFlag(45001) == 7, "Quest flag 45001 set to 7");

			GmApiResponse qDel = GmWebServer.HandleApiRequest("POST", "/api/char/quest/set",
				"{\"charId\":" + c.Cid1 + ",\"questId\":45001,\"value\":0}");
			Assert(qDel.StatusCode == 200, "POST /api/char/quest/set value=0 status 200");
			Assert(c.P1.GetQuestFlag(45001) == 0, "Quest flag 45001 cleared to 0");
		}
		finally
		{
			SetGlobalField("gCharacterDataBase", prevCdb);
		}
	}

	/// <summary>T109: AC75 商城動態熱重載（暫存檔不污染 mall.csv）與 MallBoxHelper 自訂禮包熱重載</summary>
	public static void T109_GmWeb_MallCatalogAndCustomBoxHotReload(Phase4Ctx c)
	{
		object prevCdb = GetGlobalField("gCharacterDataBase");
		List<MallCatalogEntry> origMall = AC75.GetMallCatalogSnapshot();
		string origMallPath = AC75.CatalogCsvPath;
		List<CustomBoxEntry> origBoxes = MallBoxHelper.GetCustomBoxesSnapshot();
		string origBoxPath = MallBoxHelper.CustomBoxesCsvPath;

		string tmpMall = Path.Combine(Path.GetTempPath(), "wlo_test_mall_" + Guid.NewGuid().ToString("N") + ".csv");
		string tmpBox = Path.Combine(Path.GetTempPath(), "wlo_test_boxes_" + Guid.NewGuid().ToString("N") + ".csv");
		try
		{
			SetGlobalField("gCharacterDataBase", c.Cdb);

			// 1. Hot-reload mall catalog to temp file
			string escMall = tmpMall.Replace("\\", "\\\\");
			string mallJson = "{\"csvPath\":\"" + escMall + "\",\"items\":[" +
				"{\"itemId\":31001,\"name\":\"GM測試商品\",\"count\":5,\"cost\":99,\"discount\":80,\"tag\":1,\"category\":3,\"order\":1}" +
				"]}";
			GmApiResponse saveMall = GmWebServer.HandleApiRequest("POST", "/api/mall/save", mallJson);
			Assert(saveMall.StatusCode == 200, "POST /api/mall/save status 200");
			Assert(File.Exists(tmpMall), "Temp mall.csv written");

			GmApiResponse getMall = GmWebServer.HandleApiRequest("GET", "/api/mall/catalog", null);
			Assert(getMall.StatusCode == 200, "GET /api/mall/catalog status 200");
			Assert(getMall.Body.IndexOf("\"itemId\":31001", StringComparison.Ordinal) >= 0 &&
				getMall.Body.IndexOf("\"cost\":99", StringComparison.Ordinal) >= 0,
				"Hot-reloaded mall catalog contains 31001 at cost 99");

			// 2. Hot-reload custom box override to temp file (pick real valid item IDs from Item.dat)
			ushort boxItemId = 0;
			ushort rewardItemId = 10093;
			foreach (ItemPriceInfo it in ItemDatLoader.GetAll())
			{
				if (it == null || it.ItemID == 0) continue;
				if (boxItemId == 0 && MallBoxHelper.IsBoxItem(it.ItemID))
				{
					boxItemId = it.ItemID;
				}
				if (boxItemId != 0 && rewardItemId != 0 && ItemDatLoader.Get(rewardItemId) != null)
				{
					break;
				}
			}
			if (boxItemId == 0)
			{
				foreach (ItemPriceInfo it in ItemDatLoader.GetAll())
				{
					if (it != null && it.ItemID > 0 && it.WearAt == 0) { boxItemId = it.ItemID; break; }
				}
			}
			if (ItemDatLoader.Get(rewardItemId) == null || rewardItemId == boxItemId)
			{
				foreach (ItemPriceInfo it in ItemDatLoader.GetAll())
				{
					if (it != null && it.ItemID > 0 && it.ItemID != boxItemId) { rewardItemId = it.ItemID; break; }
				}
			}
			Assert(boxItemId > 0 && rewardItemId > 0, "Resolved valid boxItemId and rewardItemId from Item.dat");

			string escBox = tmpBox.Replace("\\", "\\\\");
			string boxJson = "{\"csvPath\":\"" + escBox + "\",\"entries\":[" +
				"{\"boxItemId\":" + boxItemId + ",\"mode\":\"fixed\",\"rewardItemId\":" + rewardItemId + ",\"qty\":3,\"weight\":0}" +
				"]}";
			GmApiResponse saveBox = GmWebServer.HandleApiRequest("POST", "/api/mall/custom-boxes/save", boxJson);
			Assert(saveBox.StatusCode == 200, "POST /api/mall/custom-boxes/save status 200");
			Assert(File.Exists(tmpBox), "Temp custom_boxes.csv written");

			List<KeyValuePair<ushort, byte>> preview = MallBoxHelper.GetPreviewRewards(boxItemId);
			Assert(preview != null && preview.Count == 1 && preview[0].Key == rewardItemId && preview[0].Value == 3,
				"GetPreviewRewards reflects custom box override");

			// Add box to player's inventory and open via TryOpenBox(player, slot, boxItemId)
			int addedBox = c.P1.Inv.AddItem(boxItemId, 1);
			Assert(addedBox == 1, "Added boxItemId to player inventory");
			byte boxSlot = 0;
			Assert(c.P1.Inv.ContainsItem(boxItemId, out boxSlot) && boxSlot > 0, "Located box slot in inventory");

			bool opened = MallBoxHelper.TryOpenBox(c.P1, boxSlot, boxItemId);
			Assert(opened, "TryOpenBox succeeded with custom override");
			Assert(CountBagItem(c.P1, rewardItemId) >= 3, "Player bag contains custom reward x3");
		}
		finally
		{
			try
			{
				if (!string.IsNullOrEmpty(origMallPath) && File.Exists(origMallPath))
				{
					AC75.LoadCatalog(origMallPath);
				}
				else
				{
					string restoreMall = Path.Combine(Path.GetTempPath(), "wlo_restore_mall_" + Guid.NewGuid().ToString("N") + ".csv");
					AC75.SaveAndReloadCatalog(origMall, restoreMall);
					if (File.Exists(restoreMall)) File.Delete(restoreMall);
				}
			}
			catch { }
			try
			{
				if (!string.IsNullOrEmpty(origBoxPath) && File.Exists(origBoxPath))
				{
					MallBoxHelper.LoadCustomBoxes(origBoxPath);
				}
				else
				{
					string restoreBox = Path.Combine(Path.GetTempPath(), "wlo_restore_box_" + Guid.NewGuid().ToString("N") + ".csv");
					MallBoxHelper.SaveAndReloadCustomBoxes(origBoxes, restoreBox);
					if (File.Exists(restoreBox)) File.Delete(restoreBox);
				}
			}
			catch { }
			try { if (File.Exists(tmpMall)) File.Delete(tmpMall); } catch { }
			try { if (File.Exists(tmpBox)) File.Delete(tmpBox); } catch { }
			SetGlobalField("gCharacterDataBase", prevCdb);
		}
	}

	/// <summary>T161: /api/wiki/items 裝備查詢與 +1..+9 / ＋１..＋９ 強化變體合併驗證</summary>
	public static void T161_GmWeb_WikiItemsApiAndDeduplication(Phase4Ctx c)
	{
		string docsDir = GmWebServer.ResolveDocsDataDir();
		Assert(!string.IsNullOrEmpty(docsDir), "ResolveDocsDataDir locates docs/data");

		GmApiResponse skyResp = GmWebServer.HandleApiRequest(
			"GET",
			"/api/wiki/items?cat=1&q=" + Uri.EscapeDataString("天空之刃"),
			null);
		Assert(skyResp != null && skyResp.StatusCode == 200, "GET /api/wiki/items?cat=1&q=天空之刃 status 200");
		Assert(skyResp.Body.IndexOf("\"ok\":true", StringComparison.Ordinal) >= 0, "Wiki items ok=true");
		Assert(skyResp.Body.IndexOf("\"name\":\"天空之刃\"", StringComparison.Ordinal) >= 0, "Merged base item 天空之刃 present");
		Assert(skyResp.Body.IndexOf("\"plusVariants\":\"+1..+4", StringComparison.Ordinal) >= 0, "Merged item includes plusVariants metadata");
		Assert(skyResp.Body.IndexOf("\"name\":\"天空之刃+2\"", StringComparison.Ordinal) < 0, "Duplicate 天空之刃+2 removed");
		Assert(skyResp.Body.IndexOf("\"name\":\"天空之刃+3\"", StringComparison.Ordinal) < 0, "Duplicate 天空之刃+3 removed");
		Assert(skyResp.Body.IndexOf("\"name\":\"天空之刃+4\"", StringComparison.Ordinal) < 0, "Duplicate 天空之刃+4 removed");

		GmApiResponse allEqResp = GmWebServer.HandleApiRequest("GET", "/api/wiki/items?cat=1&limit=500&offset=0", null);
		Assert(allEqResp != null && allEqResp.StatusCode == 200, "GET /api/wiki/items?cat=1&limit=500 status 200");
		MatchCollection plusDupMatches = Regex.Matches(allEqResp.Body, "\"name\":\"[^\"]*[\\+＋][2-9２-９]\"");
		Assert(plusDupMatches.Count == 0, "No standalone +2..+9 / ＋２..＋９ equipment entries remain in cat=1");
	}

	/// <summary>T162: /api/wiki/quests 關鍵字查詢（克蘭村）與 limit/offset 分頁驗證</summary>
	public static void T162_GmWeb_WikiQuestsApiSearchAndPaging(Phase4Ctx c)
	{
		string qEnc = Uri.EscapeDataString("克蘭村");
		GmApiResponse page1 = GmWebServer.HandleApiRequest("GET", "/api/wiki/quests?part=1&q=" + qEnc + "&limit=5&offset=0", null);
		Assert(page1 != null && page1.StatusCode == 200, "GET /api/wiki/quests page 1 status 200");
		Assert(page1.Body.IndexOf("\"ok\":true", StringComparison.Ordinal) >= 0, "Wiki quests page 1 ok=true");
		Assert(page1.Body.IndexOf("克蘭村", StringComparison.Ordinal) >= 0, "Page 1 contains 克蘭村 quest results");
		Assert(page1.Body.IndexOf("\"primaryMapId\":12", StringComparison.Ordinal) >= 0, "Page 1 includes valid primaryMapId");

		Match totalMatch = Regex.Match(page1.Body, "\"total\":(\\d+)");
		Assert(totalMatch.Success, "Response includes total count");
		int total = int.Parse(totalMatch.Groups[1].Value);
		Assert(total > 5, "克蘭村 has more than 5 quest entries for paging test");

		GmApiResponse page2 = GmWebServer.HandleApiRequest("GET", "/api/wiki/quests?part=1&q=" + qEnc + "&limit=5&offset=5", null);
		Assert(page2 != null && page2.StatusCode == 200, "GET /api/wiki/quests page 2 status 200");
		Assert(page2.Body.IndexOf("\"ok\":true", StringComparison.Ordinal) >= 0, "Wiki quests page 2 ok=true");
		Assert(page2.Body.IndexOf("\"offset\":5", StringComparison.Ordinal) >= 0, "Page 2 reflects offset=5");
		Assert(!string.Equals(page1.Body, page2.Body, StringComparison.Ordinal), "Page 1 and Page 2 return distinct slices");
	}
}
