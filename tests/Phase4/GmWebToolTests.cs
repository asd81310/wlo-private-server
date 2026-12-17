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
		Assert(skyResp.Body.IndexOf("\"plusVariants\":\"+1..+", StringComparison.Ordinal) >= 0, "Merged item includes plusVariants metadata");
		Assert(skyResp.Body.IndexOf("ATK+10", StringComparison.Ordinal) >= 0, "天空之刃 includes real ATK+10 stat");
		Assert(skyResp.Body.IndexOf("爆擊+24%", StringComparison.Ordinal) >= 0, "天空之刃 includes real 爆擊+24% stat");
		Assert(skyResp.Body.IndexOf("\"name\":\"天空之刃+2\"", StringComparison.Ordinal) < 0, "Duplicate 天空之刃+2 removed");
		Assert(skyResp.Body.IndexOf("\"name\":\"天空之刃+3\"", StringComparison.Ordinal) < 0, "Duplicate 天空之刃+3 removed");
		Assert(skyResp.Body.IndexOf("\"name\":\"天空之刃+4\"", StringComparison.Ordinal) < 0, "Duplicate 天空之刃+4 removed");

		GmApiResponse broochResp = GmWebServer.HandleApiRequest(
			"GET",
			"/api/wiki/items?cat=1&q=" + Uri.EscapeDataString("友達胸針"),
			null);
		Assert(broochResp != null && broochResp.StatusCode == 200, "GET /api/wiki/items?cat=1&q=友達胸針 status 200");
		Assert(broochResp.Body.IndexOf("\"name\":\"友達胸針\"", StringComparison.Ordinal) >= 0, "Merged base item 友達胸針 present");
		Assert(broochResp.Body.IndexOf("\"plusVariants\":\"+1..+", StringComparison.Ordinal) >= 0, "友達胸針 includes plusVariants metadata");
		Assert(broochResp.Body.IndexOf("\"petGear\":true", StringComparison.Ordinal) >= 0, "友達胸針 flagged petGear=true");
		Assert(broochResp.Body.IndexOf("\"name\":\"友達胸針+10\"", StringComparison.Ordinal) < 0, "Duplicate 友達胸針+10 removed");

		GmApiResponse allEqResp = GmWebServer.HandleApiRequest("GET", "/api/wiki/items?cat=1&limit=500&offset=0", null);
		Assert(allEqResp != null && allEqResp.StatusCode == 200, "GET /api/wiki/items?cat=1&limit=500 status 200");
		MatchCollection plusDupMatches = Regex.Matches(allEqResp.Body, "\"name\":\"[^\"]*[\\+＋][2-9２-９]\"");
		Assert(plusDupMatches.Count == 0, "No standalone +2..+9 / ＋２..＋９ equipment entries remain in cat=1");
		Assert(allEqResp.Body.IndexOf("\"name\":\"天空之刃+4\"", StringComparison.Ordinal) < 0, "No standalone 天空之刃+4 in cat=1");
		Assert(allEqResp.Body.IndexOf("\"name\":\"友達胸針+10\"", StringComparison.Ordinal) < 0, "No standalone 友達胸針+10 in cat=1");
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

	private static int ParseTotalFromJson(string body)
	{
		Match m = Regex.Match(body ?? "", "\"total\":(\\d+)");
		return m.Success ? int.Parse(m.Groups[1].Value) : -1;
	}

	/// <summary>T173: /api/wiki/quests 雜項預設隱藏 (includeMisc=0/1) 與同任務多階段 Mark 合併驗證</summary>
	public static void T173_GmWeb_WikiQuestsMiscFilteringAndMarkMerge(Phase4Ctx c)
	{
		// 1. Default (includeMisc=0) hides gathering, minigames, chests, and expired festivals
		string[] miscQueries = new string[]
		{
			"採集11042礦物",
			"採集澳洲11047原油",
			"採集用時間標記",
			"打地鼠",
			"木箱一",
			"97農曆新年"
		};
		for (int i = 0; i < miscQueries.Length; i++)
		{
			string qEnc = Uri.EscapeDataString(miscQueries[i]);
			GmApiResponse defResp = GmWebServer.HandleApiRequest("GET", "/api/wiki/quests?q=" + qEnc, null);
			Assert(defResp != null && defResp.StatusCode == 200, "Default query status 200 for " + miscQueries[i]);
			Assert(ParseTotalFromJson(defResp.Body) == 0, "Default includeMisc=0 hides misc item: " + miscQueries[i]);

			GmApiResponse miscResp = GmWebServer.HandleApiRequest("GET", "/api/wiki/quests?includeMisc=1&q=" + qEnc, null);
			Assert(miscResp != null && miscResp.StatusCode == 200, "includeMisc=1 query status 200 for " + miscQueries[i]);
			Assert(ParseTotalFromJson(miscResp.Body) >= 1, "includeMisc=1 exposes misc item: " + miscQueries[i]);
			Assert(miscResp.Body.IndexOf("\"isMisc\":true", StringComparison.Ordinal) >= 0, "Misc item flagged isMisc=true: " + miscQueries[i]);
		}

		// 2. Merged multi-stage quests appear only once with consolidated markIds
		GmApiResponse stResp = GmWebServer.HandleApiRequest("GET", "/api/wiki/quests?q=" + Uri.EscapeDataString("司徒華的警告"), null);
		Assert(stResp != null && stResp.StatusCode == 200, "Query 司徒華的警告 status 200");
		Assert(ParseTotalFromJson(stResp.Body) == 1, "司徒華的警告 merged into 1 entry");
		Assert(stResp.Body.IndexOf("\"markIds\":[10020,10021]", StringComparison.Ordinal) >= 0, "司徒華的警告 has markIds [10020,10021]");

		GmApiResponse slResp = GmWebServer.HandleApiRequest("GET", "/api/wiki/quests?q=" + Uri.EscapeDataString("聖靈守護者"), null);
		Assert(slResp != null && slResp.StatusCode == 200, "Query 聖靈守護者 status 200");
		Assert(ParseTotalFromJson(slResp.Body) == 1, "聖靈守護者 merged into 1 entry");
		Assert(slResp.Body.IndexOf("\"markIds\":[10024,10025]", StringComparison.Ordinal) >= 0, "聖靈守護者 has markIds [10024,10025]");

		GmApiResponse frogResp = GmWebServer.HandleApiRequest("GET", "/api/wiki/quests?q=" + Uri.EscapeDataString("青蛙王子"), null);
		Assert(frogResp != null && frogResp.StatusCode == 200, "Query 青蛙王子 status 200");
		Assert(ParseTotalFromJson(frogResp.Body) == 1, "青蛙王子 merged into 1 entry");
		Assert(frogResp.Body.IndexOf("\"markIds\":[10030,10031,10032]", StringComparison.Ordinal) >= 0, "青蛙王子 has markIds [10030,10031,10032]");
	}

	/// <summary>T174: /api/wiki/quests 兩層分頁 (6 大分頁 + 子地區) 篩選與新手開局進度排序驗證</summary>
	public static void T174_GmWeb_WikiQuestsTwoLevelTabsAndProgressOrder(Phase4Ctx c)
	{
		string[] majors = new string[]
		{
			"starter_islands",
			"east_se_asia",
			"sea_americas",
			"europe_mideast",
			"endgame",
			"systems"
		};
		for (int i = 0; i < majors.Length; i++)
		{
			GmApiResponse r = GmWebServer.HandleApiRequest("GET", "/api/wiki/quests?major=" + majors[i], null);
			Assert(r != null && r.StatusCode == 200, "GET major=" + majors[i] + " status 200");
			Assert(ParseTotalFromJson(r.Body) > 0, "Major tab has quests: " + majors[i]);
			Assert(r.Body.IndexOf("\"majorCounts\":{", StringComparison.Ordinal) >= 0, "Response includes majorCounts");
			Assert(r.Body.IndexOf("\"subCounts\":{", StringComparison.Ordinal) >= 0, "Response includes subCounts");
		}

		// Verify newly covered global sub-regions
		string[,] subChecks = new string[,]
		{
			{ "east_se_asia", "korea", "仁川" },
			{ "europe_mideast", "france", "棟雷米" },
			{ "europe_mideast", "uk", "康沃爾" },
			{ "europe_mideast", "persia", "波斯" },
			{ "sea_americas", "antarctica", "企鵝村" }
		};
		for (int i = 0; i < subChecks.GetLength(0); i++)
		{
			string maj = subChecks[i, 0];
			string sub = subChecks[i, 1];
			string expected = subChecks[i, 2];
			GmApiResponse sr = GmWebServer.HandleApiRequest("GET", "/api/wiki/quests?major=" + maj + "&sub=" + sub, null);
			Assert(sr != null && sr.StatusCode == 200, "GET sub=" + sub + " status 200");
			Assert(ParseTotalFromJson(sr.Body) > 0, "Sub tab has quests: " + maj + "/" + sub);
			Assert(sr.Body.IndexOf(expected, StringComparison.Ordinal) >= 0, "Sub tab " + sub + " contains " + expected);
		}

		// Verify starter_islands / boat_beach progression ordering (starter boat/island first, not 11038 or 12150)
		GmApiResponse bb = GmWebServer.HandleApiRequest("GET", "/api/wiki/quests?major=starter_islands&sub=boat_beach&page=1&pageSize=10", null);
		Assert(bb != null && bb.StatusCode == 200, "GET starter_islands/boat_beach status 200");
		Assert(ParseTotalFromJson(bb.Body) > 0, "starter_islands/boat_beach has formal quests");
		Match firstMap = Regex.Match(bb.Body, "\"primaryMapId\":(\\d+)");
		Assert(firstMap.Success, "First boat_beach quest includes primaryMapId");
		int firstMapId = int.Parse(firstMap.Groups[1].Value);
		Assert(firstMapId >= 10001 && firstMapId <= 10006, "First boat_beach quest is starter yacht/island (10001..10006), got " + firstMapId);
		Assert(firstMapId != 11038 && firstMapId != 12150, "First boat_beach quest is not 11038 or 12150");
	}

	/// <summary>T175: /api/wiki/quests 整合 charId 即時任務狀態 (not_started/in_progress/done) 與 hideDone=1 後端篩選驗證</summary>
	public static void T175_GmWeb_WikiQuestsCharStatusAndHideDone(Phase4Ctx c)
	{
		object prevCdb = GetGlobalField("gCharacterDataBase");
		try
		{
			SetGlobalField("gCharacterDataBase", c.Cdb);
			string qEnc = Uri.EscapeDataString("司徒華的警告");

			// 1. Not started
			c.P1.SetQuestFlag(10020, 0);
			c.P1.SetQuestFlag(10021, 0);
			GmApiResponse r0 = GmWebServer.HandleApiRequest("GET", "/api/wiki/quests?charId=" + c.Cid1 + "&q=" + qEnc, null);
			Assert(r0 != null && r0.StatusCode == 200, "charId query (not_started) status 200");
			Assert(r0.Body.IndexOf("\"status\":\"not_started\"", StringComparison.Ordinal) >= 0, "Status is not_started before flags set");

			// Baseline count in starter_islands/christ with hideDone=1
			GmApiResponse christBefore = GmWebServer.HandleApiRequest("GET", "/api/wiki/quests?major=starter_islands&sub=christ&charId=" + c.Cid1 + "&hideDone=1", null);
			int totalBefore = ParseTotalFromJson(christBefore.Body);
			Assert(totalBefore > 0, "starter_islands/christ has undone quests before completion");

			// 2. In progress (progressMarkId = 10020)
			c.P1.SetQuestFlag(10020, 1);
			GmApiResponse r1 = GmWebServer.HandleApiRequest("GET", "/api/wiki/quests?charId=" + c.Cid1 + "&q=" + qEnc, null);
			Assert(r1 != null && r1.StatusCode == 200, "charId query (in_progress) status 200");
			Assert(r1.Body.IndexOf("\"status\":\"in_progress\"", StringComparison.Ordinal) >= 0, "Status is in_progress when progressMarkId=10020 > 0");

			// 3. Done (doneMarkId = 10021)
			c.P1.SetQuestFlag(10021, 1);
			GmApiResponse r2 = GmWebServer.HandleApiRequest("GET", "/api/wiki/quests?charId=" + c.Cid1 + "&q=" + qEnc, null);
			Assert(r2 != null && r2.StatusCode == 200, "charId query (done) status 200");
			Assert(r2.Body.IndexOf("\"status\":\"done\"", StringComparison.Ordinal) >= 0, "Status is done when doneMarkId=10021 > 0");

			// 4. hideDone=1 filters out done quest and decrements total
			GmApiResponse rHidden = GmWebServer.HandleApiRequest("GET", "/api/wiki/quests?charId=" + c.Cid1 + "&hideDone=1&q=" + qEnc, null);
			Assert(rHidden != null && rHidden.StatusCode == 200, "hideDone=1 query status 200");
			Assert(ParseTotalFromJson(rHidden.Body) == 0, "hideDone=1 filters out completed 司徒華的警告");

			GmApiResponse christAfter = GmWebServer.HandleApiRequest("GET", "/api/wiki/quests?major=starter_islands&sub=christ&charId=" + c.Cid1 + "&hideDone=1", null);
			int totalAfter = ParseTotalFromJson(christAfter.Body);
			Assert(totalAfter == totalBefore - 1, "hideDone=1 decremented starter_islands/christ total by 1");
		}
		finally
		{
			SetGlobalField("gCharacterDataBase", prevCdb);
		}
	}

	public static void T186_GmWeb_Batch4_LiveSyncAndACBusyGuards(Phase4Ctx c)
	{
		Console.WriteLine("[Test 186] Batch 4 Send_5_3 Real Stats (C-01), GmWebServer Sync (C-04), Trade/AC14 Extras (C-08/C-10) & AC Busy Guards (D-04/D-08/D-09)");
		object prevCdb = GetGlobalField("gCharacterDataBase");
		SetGlobalField("gCharacterDataBase", c.Cdb);
		Player p1 = c.P1;
		Player p2 = c.P2;
		uint cid1 = c.Cid1;
		uint cid2 = c.Cid2;

		try
		{
			c.Cdb.OnCharacterJoin(p1);
			c.Cdb.OnCharacterJoin(p2);

			// 1. [C-01] Character.Send_5_3() encodes real FullAtk/FullDef/FullMatk/FullMdef/FullSpd & SkillPoints
			p1.SkillPoints = 7;
			DrainOutgoingPackets(p1);
			p1.Send_5_3();
			List<byte[]> s53Pkts = DrainOutgoingPackets(p1);
			byte[] p53 = s53Pkts.Find(delegate(byte[] b) { return b != null && b.Length >= 75 && b[4] == 5 && b[5] == 3; });
			Assert(p53 != null, "T186 [C-01] Send_5_3 emitted AC 5,3 packet");
			int atkInPkt = BitConverter.ToInt32(p53, 38);
			int defInPkt = BitConverter.ToInt32(p53, 42);
			Assert(atkInPkt == p1.FullAtk && defInPkt == p1.FullDef,
				"T186 [C-01] Send_5_3 emitted real FullAtk=" + p1.FullAtk + " and FullDef=" + p1.FullDef + " (got " + atkInPkt + "/" + defInPkt + ")");

			// 2. [C-04] GmWebServer /api/char/stats: reborn/job -> Send_5_3 BEFORE Send8_1(true), potential -> AC 23,213
			DrainOutgoingPackets(p1);
			GmApiResponse rStats = GmWebServer.HandleApiRequest("POST", "/api/char/stats",
				"{\"charId\":" + cid1 + ",\"reborn\":true,\"job\":1,\"potential\":9}");
			Assert(rStats != null && rStats.StatusCode == 200, "T186 [C-04] /api/char/stats returned 200");
			List<byte[]> gmStatPkts = DrainOutgoingPackets(p1);
			int i53 = gmStatPkts.FindIndex(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 5 && b[5] == 3; });
			int i81 = gmStatPkts.FindIndex(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 8 && b[5] == 1; });
			bool sawPot = gmStatPkts.Exists(delegate(byte[] b) { return b != null && b.Length >= 9 && b[4] == 23 && b[5] == 213 && b[8] == 9; });
			Assert(i53 >= 0 && i81 > i53 && sawPot,
				"T186 [C-04] /api/char/stats emitted 5,3 before 8,1 and 23,213 potential=9");

			// 3. [C-04] GmWebServer /api/char/quest/set emits AC 24 sync packet
			DrainOutgoingPackets(p1);
			GmApiResponse rQuest = GmWebServer.HandleApiRequest("POST", "/api/char/quest/set",
				"{\"charId\":" + cid1 + ",\"questId\":10020,\"value\":1}");
			Assert(rQuest != null && rQuest.StatusCode == 200, "T186 [C-04] /api/char/quest/set returned 200");
			List<byte[]> gmQuestPkts = DrainOutgoingPackets(p1);
			bool sawAc24 = gmQuestPkts.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 24; });
			Assert(sawAc24, "T186 [C-04] /api/char/quest/set emitted AC 24 sync packet");

			// 4. [C-08] TradeManager.LockOffer AC 25,3 encodes SocketID, Forge, BombID, SewID
			p1.Inv.RemoveAll(true);
			InvItem tradeItem = new InvItem();
			PhxItemInfo ti22166 = c.ItemDat.GetItemByID(22166);
			tradeItem.CopyFrom(ti22166 ?? new PhxItemInfo { ItemID = 22166 });
			tradeItem.Ammt = 1;
			tradeItem.Damage = 4;
			tradeItem.SocketID = 61044;
			tradeItem.Forge = 8;
			tradeItem.BombID = 2;
			tradeItem.SewID = 22991;
			p1.Inv.AddItem(tradeItem, 1, false);
			string tmsg;
			TradeManager.CancelTrade(p1);
			TradeManager.CancelTrade(p2);
			Assert(TradeManager.RequestTrade(p1, p2, out tmsg), "T186 [C-08] RequestTrade succeeded");
			DrainOutgoingPackets(p2);
			List<TradeOfferItem> offerList = new List<TradeOfferItem>();
			TradeOfferItem oi = new TradeOfferItem();
			oi.InvSlot = 1;
			oi.Qty = 1;
			offerList.Add(oi);
			Assert(TradeManager.SubmitOffer(p1, 0u, offerList, out tmsg), "T186 [C-08] SubmitOffer succeeded");
			List<byte[]> tPkts = DrainOutgoingPackets(p2);
			byte[] p253 = tPkts.Find(delegate(byte[] b) { return b != null && b.Length >= 40 && b[4] == 25 && b[5] == 3; });
			Assert(p253 != null
				&& BitConverter.ToUInt16(p253, 22) == 61044
				&& p253[32] == 8 && p253[33] == 2
				&& BitConverter.ToUInt16(p253, 34) == 22991,
				"T186 [C-08] AC 25,3 trade preview encoded SocketID=61044, Forge=8, BombID=2, SewID=22991");

			// 5. [D-04] AC29, AC27, AC31, AC62, AC64, AC65 all blocked with unlock packets while in active trade
			// p1 is currently in active trade with p2!
			AC29 ac29 = new AC29();
			DrainOutgoingPackets(p1);
			Network.RecievePacket rp29 = new Network.RecievePacket(new byte[] { 244, 68, 6, 0, 29, 1, 10, 0, 0, 0 });
			rp29.Unpack8();
			ac29.ProcessPkt(p1, rp29);
			List<byte[]> out29 = DrainOutgoingPackets(p1);
			Assert(out29.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 29 && b[5] == 7; }),
				"T186 [D-04] AC29 blocked in active trade and sent 29,7 unlock");

			AC31 ac31 = new AC31();
			DrainOutgoingPackets(p1);
			Network.RecievePacket rp31 = new Network.RecievePacket(new byte[] { 244, 68, 2, 0, 31, 1 });
			rp31.Unpack8();
			ac31.ProcessPkt(p1, rp31);
			List<byte[]> out31 = DrainOutgoingPackets(p1);
			Assert(out31.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 31 && b[5] == 8; }),
				"T186 [D-04] AC31 blocked in active trade and sent 31,8 unlock");

			AC62 ac62 = new AC62();
			DrainOutgoingPackets(p1);
			Network.RecievePacket rp62 = new Network.RecievePacket(new byte[] { 244, 68, 2, 0, 62, 1 });
			rp62.Unpack8();
			ac62.ProcessPkt(p1, rp62);
			List<byte[]> out62 = DrainOutgoingPackets(p1);
			Assert(out62.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 20 && b[5] == 8; }),
				"T186 [D-04] AC62 blocked in active trade and sent 20,8 unlock");

			AC64 ac64 = new AC64();
			DrainOutgoingPackets(p1);
			Network.RecievePacket rp64 = new Network.RecievePacket(new byte[] { 244, 68, 2, 0, 64, 1 });
			rp64.Unpack8();
			ac64.ProcessPkt(p1, rp64);
			List<byte[]> out64 = DrainOutgoingPackets(p1);
			Assert(out64.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 64 && b[5] == 11; }),
				"T186 [D-04] AC64 blocked in active trade and sent 64,11 unlock");

			AC65 ac65 = new AC65();
			DrainOutgoingPackets(p1);
			Network.RecievePacket rp65 = new Network.RecievePacket(new byte[] { 244, 68, 2, 0, 65, 3 });
			rp65.Unpack8();
			ac65.ProcessPkt(p1, rp65);
			List<byte[]> out65 = DrainOutgoingPackets(p1);
			Assert(out65.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 20 && b[5] == 8; }),
				"T186 [D-04] AC65 blocked in active trade and sent 20,8 unlock");

			TradeManager.CancelTrade(p1);

			// 6. [D-09] AC27 unknown subcode sends AC 20,8 unlock
			AC27 ac27 = new AC27();
			DrainOutgoingPackets(p1);
			Network.RecievePacket rp27Bad = new Network.RecievePacket(new byte[] { 244, 68, 2, 0, 27, 99 });
			rp27Bad.Unpack8();
			ac27.ProcessPkt(p1, rp27Bad);
			List<byte[]> out27 = DrainOutgoingPackets(p1);
			Assert(out27.Exists(delegate(byte[] b) { return b != null && b.Length >= 6 && b[4] == 20 && b[5] == 8; }),
				"T186 [D-09] AC27 unknown subcode sent 20,8 unlock");

			// 7. [C-10] AC14.SendFriendEntry emits real appearance fields
			p2.Reborn = true;
			p2.Job = RebornJob.Killer;
			p2.HairColor = 1234;
			p2.SkinColor = 2345;
			p2.ClothingColor = 3456;
			p2.EyeColor = 4567;
			DrainOutgoingPackets(p1);
			AC14.SendFriendEntry(p1, cid2, 1);
			List<byte[]> fPkts = DrainOutgoingPackets(p1);
			byte[] p148 = fPkts.Find(delegate(byte[] b) { return b != null && b.Length >= 20 && b[4] == 14 && b[5] == 8; });
			Assert(p148 != null, "T186 [C-10] AC14.SendFriendEntry emitted AC 14,8");
			int nameLen = p148[11];
			int appOff = 12 + nameLen + 4; // lv, elem, body, head
			Assert(p148.Length >= appOff + 10
				&& p148[appOff] == 1 && p148[appOff + 1] == (byte)RebornJob.Killer
				&& BitConverter.ToUInt16(p148, appOff + 2) == 1234
				&& BitConverter.ToUInt16(p148, appOff + 4) == 2345
				&& BitConverter.ToUInt16(p148, appOff + 6) == 3456
				&& BitConverter.ToUInt16(p148, appOff + 8) == 4567,
				"T186 [C-10] AC 14,8 encoded real Reborn, Job, and 4 color shorts");

			// 8. [D-09] AC15 sub=6 pet rename emits 15,6 sync packet
			PetData renPet = PetHelper.CreateByNpcId(14162);
			renPet.Slot = 1;
			p1.RemovePet(1, false);
			p1.AddPet(renPet, false);
			DrainOutgoingPackets(p1);
			AC15 ac15 = new AC15();
			Network.RecievePacket rp15Ren = new Network.RecievePacket(new byte[] { 244, 68, 6, 0, 15, 6, 1, (byte)'B', (byte)'o', (byte)'b' });
			rp15Ren.Unpack8();
			ac15.ProcessPkt(p1, rp15Ren);
			List<byte[]> out15 = DrainOutgoingPackets(p1);
			Assert(out15.Exists(delegate(byte[] b) { return b != null && b.Length >= 7 && b[4] == 15 && b[5] == 6 && b[6] == 1; }),
				"T186 [D-09] AC15 sub=6 emitted 15,6 rename sync packet");
		}
		finally
		{
			TradeManager.CancelTrade(p1);
			TradeManager.CancelTrade(p2);
			p1.Inv.RemoveAll(true);
			SetGlobalField("gCharacterDataBase", prevCdb);
		}
	}

	/// <summary>T209: /api/wiki/items 兩層分類分頁 (6 大類 + sub)、裝備數值、寶石/爆擊鑽與關鍵字搜尋驗證</summary>
	public static void T209_GmWeb_WikiItemsTwoLevelTabsStatsAndGems(Phase4Ctx c)
	{
		// 1. cat=1&sub=weapon returns only sub="weapon" plus valid catCounts & subCounts
		GmApiResponse wpnResp = GmWebServer.HandleApiRequest("GET", "/api/wiki/items?cat=1&sub=weapon&limit=50", null);
		Assert(wpnResp != null && wpnResp.StatusCode == 200, "T209 GET cat=1&sub=weapon status 200");
		Assert(wpnResp.Body.IndexOf("\"ok\":true", StringComparison.Ordinal) >= 0, "T209 cat=1&sub=weapon ok=true");
		Assert(ParseTotalFromJson(wpnResp.Body) > 0, "T209 cat=1&sub=weapon has items");
		Assert(wpnResp.Body.IndexOf("\"catCounts\":{", StringComparison.Ordinal) >= 0, "T209 response includes catCounts");
		Assert(wpnResp.Body.IndexOf("\"6\":", StringComparison.Ordinal) >= 0, "T209 catCounts includes cat 6");
		Assert(wpnResp.Body.IndexOf("\"subCounts\":{", StringComparison.Ordinal) >= 0, "T209 response includes subCounts");
		Assert(wpnResp.Body.IndexOf("\"pet_gear\":", StringComparison.Ordinal) >= 0, "T209 cat=1 subCounts includes pet_gear");

		MatchCollection wpnSubs = Regex.Matches(wpnResp.Body, "\"sub\":\"([^\"]+)\"");
		Assert(wpnSubs.Count > 0, "T209 cat=1&sub=weapon returned items with sub field");
		for (int i = 0; i < wpnSubs.Count; i++)
		{
			Assert(string.Equals(wpnSubs[i].Groups[1].Value, "weapon", StringComparison.Ordinal),
				"T209 cat=1&sub=weapon only returns sub=weapon, got " + wpnSubs[i].Groups[1].Value);
		}

		// 2. All other cat=1 sub-tabs (head/body/hand/foot/special/pet_gear) return items and counts
		string[] eqSubs = new string[] { "head", "body", "hand", "foot", "special", "pet_gear" };
		for (int i = 0; i < eqSubs.Length; i++)
		{
			string sub = eqSubs[i];
			GmApiResponse sr = GmWebServer.HandleApiRequest("GET", "/api/wiki/items?cat=1&sub=" + sub + "&limit=20", null);
			Assert(sr != null && sr.StatusCode == 200, "T209 GET cat=1&sub=" + sub + " status 200");
			Assert(ParseTotalFromJson(sr.Body) > 0, "T209 cat=1&sub=" + sub + " has items");
			Assert(sr.Body.IndexOf("\"catCounts\":{", StringComparison.Ordinal) >= 0, "T209 cat=1&sub=" + sub + " has catCounts");
			Assert(sr.Body.IndexOf("\"subCounts\":{", StringComparison.Ordinal) >= 0, "T209 cat=1&sub=" + sub + " has subCounts");
			if (sub == "pet_gear")
			{
				Assert(sr.Body.IndexOf("\"petGear\":true", StringComparison.Ordinal) >= 0, "T209 pet_gear items have petGear=true");
				Assert(sr.Body.IndexOf("\"petGear\":false", StringComparison.Ordinal) < 0, "T209 pet_gear excludes petGear=false");
			}
		}

		// 3. cat=6&sub=gem_stat contains 61019 冥王魔晶石 (+40) and 61022 龍血結晶 (+70)
		GmApiResponse gemStatResp = GmWebServer.HandleApiRequest("GET", "/api/wiki/items?cat=6&sub=gem_stat&limit=200", null);
		Assert(gemStatResp != null && gemStatResp.StatusCode == 200, "T209 GET cat=6&sub=gem_stat status 200");
		Assert(gemStatResp.Body.IndexOf("\"id\":61019", StringComparison.Ordinal) >= 0
			&& gemStatResp.Body.IndexOf("冥王魔晶石", StringComparison.Ordinal) >= 0
			&& gemStatResp.Body.IndexOf("鑲嵌全屬+40", StringComparison.Ordinal) >= 0,
			"T209 cat=6&sub=gem_stat includes 61019 冥王魔晶石 with 鑲嵌全屬+40");
		Assert(gemStatResp.Body.IndexOf("\"id\":61022", StringComparison.Ordinal) >= 0
			&& gemStatResp.Body.IndexOf("龍血結晶", StringComparison.Ordinal) >= 0
			&& gemStatResp.Body.IndexOf("鑲嵌全屬+70", StringComparison.Ordinal) >= 0,
			"T209 cat=6&sub=gem_stat includes 61022 龍血結晶 with 鑲嵌全屬+70");

		// 4. cat=6&sub=gem_crit contains all 12 crit diamonds (62000 8%爆擊鑽 .. 62011 32%爆擊鑽)
		GmApiResponse gemCritResp = GmWebServer.HandleApiRequest("GET", "/api/wiki/items?cat=6&sub=gem_crit&limit=50", null);
		Assert(gemCritResp != null && gemCritResp.StatusCode == 200, "T209 GET cat=6&sub=gem_crit status 200");
		Assert(ParseTotalFromJson(gemCritResp.Body) == 12, "T209 cat=6&sub=gem_crit has 12 crit diamonds");
		Assert(gemCritResp.Body.IndexOf("\"id\":62000", StringComparison.Ordinal) >= 0
			&& gemCritResp.Body.IndexOf("8%爆擊鑽", StringComparison.Ordinal) >= 0,
			"T209 gem_crit includes 62000 8%爆擊鑽");
		Assert(gemCritResp.Body.IndexOf("\"id\":62011", StringComparison.Ordinal) >= 0
			&& gemCritResp.Body.IndexOf("32%爆擊鑽", StringComparison.Ordinal) >= 0,
			"T209 gem_crit includes 62011 32%爆擊鑽");
		Assert(gemCritResp.Body.IndexOf("鑲嵌爆擊+", StringComparison.Ordinal) >= 0, "T209 gem_crit includes 鑲嵌爆擊+ stats");

		// 5. Keyword searches: 爆擊鑽, 魔晶石, 蘿卡香水, and stat-keyword search (鑲嵌全屬)
		GmApiResponse qCrit = GmWebServer.HandleApiRequest("GET", "/api/wiki/items?q=" + Uri.EscapeDataString("爆擊鑽"), null);
		Assert(qCrit != null && qCrit.StatusCode == 200 && ParseTotalFromJson(qCrit.Body) >= 12, "T209 search q=爆擊鑽 returns >=12 items");
		Assert(qCrit.Body.IndexOf("32%爆擊鑽", StringComparison.Ordinal) >= 0 && qCrit.Body.IndexOf("鑲嵌爆擊+32%", StringComparison.Ordinal) >= 0,
			"T209 search q=爆擊鑽 hits 32%爆擊鑽 with stats");

		GmApiResponse qGem = GmWebServer.HandleApiRequest("GET", "/api/wiki/items?q=" + Uri.EscapeDataString("魔晶石"), null);
		Assert(qGem != null && qGem.StatusCode == 200 && ParseTotalFromJson(qGem.Body) > 0, "T209 search q=魔晶石 returns items");
		Assert(qGem.Body.IndexOf("冥王魔晶石", StringComparison.Ordinal) >= 0 && qGem.Body.IndexOf("鑲嵌全屬+40", StringComparison.Ordinal) >= 0,
			"T209 search q=魔晶石 hits 冥王魔晶石 with stats");

		GmApiResponse qPerfume = GmWebServer.HandleApiRequest("GET", "/api/wiki/items?q=" + Uri.EscapeDataString("蘿卡香水"), null);
		Assert(qPerfume != null && qPerfume.StatusCode == 200 && ParseTotalFromJson(qPerfume.Body) >= 1, "T209 search q=蘿卡香水 returns items");
		Assert(qPerfume.Body.IndexOf("\"id\":27003", StringComparison.Ordinal) >= 0
			&& qPerfume.Body.IndexOf("蘿卡香水", StringComparison.Ordinal) >= 0
			&& qPerfume.Body.IndexOf("福袋／禮盒：商城福袋", StringComparison.Ordinal) >= 0,
			"T209 search q=蘿卡香水 hits 27003 with boxes source");

		GmApiResponse qStat = GmWebServer.HandleApiRequest("GET", "/api/wiki/items?q=" + Uri.EscapeDataString("鑲嵌全屬"), null);
		Assert(qStat != null && qStat.StatusCode == 200 && ParseTotalFromJson(qStat.Body) > 0, "T209 search by stats keyword q=鑲嵌全屬 succeeds");
		Assert(qStat.Body.IndexOf("冥王魔晶石", StringComparison.Ordinal) >= 0, "T209 search q=鑲嵌全屬 hits 冥王魔晶石");
	}
}

