using System;
using System.Collections.Generic;
using System.IO;
using Game;

namespace DataFiles
{
	public sealed class CraftMaterialReq
	{
		public ushort ItemID;
		public byte Qty;
	}

	public sealed class Compound2Recipe
	{
		public ushort RecordIndex;
		public ushort OutputItemID;
		public byte Category;
		public ushort ToolItemID;
		public byte OutputQty;
		public byte MaterialCount;
		public ushort BuildTimeMinutes;
		public List<CraftMaterialReq> Materials = new List<CraftMaterialReq>();
	}

	public static class Compound2DatLoader
	{
		private const int RecordBytes = 65;

		private static Dictionary<ushort, Compound2Recipe> _byOutput = new Dictionary<ushort, Compound2Recipe>();
		private static Dictionary<ushort, Compound2Recipe> _byIndex = new Dictionary<ushort, Compound2Recipe>();
		private static List<Compound2Recipe> _all = new List<Compound2Recipe>();

		public static bool Loaded { get; private set; }

		public static int Count
		{
			get { return _all.Count; }
		}

		private static ushort DecodeWord(byte[] data, int off)
		{
			ushort raw = (ushort)(data[off] | (data[off + 1] << 8));
			return (ushort)(((raw ^ 0xFBBC) - 3) & 0xFFFF);
		}

		private static byte DecodeByte(byte raw)
		{
			return (byte)(((raw ^ 0xD3) - 3) & 0xFF);
		}

		public static bool Load(string filename)
		{
			if (string.IsNullOrEmpty(filename) || !File.Exists(filename))
			{
				return false;
			}
			try
			{
				byte[] data = File.ReadAllBytes(filename);
				if (data.Length < RecordBytes * 2 || data.Length % RecordBytes != 0)
				{
					return false;
				}
				Dictionary<ushort, Compound2Recipe> byOut = new Dictionary<ushort, Compound2Recipe>();
				Dictionary<ushort, Compound2Recipe> byIdx = new Dictionary<ushort, Compound2Recipe>();
				List<Compound2Recipe> all = new List<Compound2Recipe>();
				for (int off = RecordBytes; off + RecordBytes <= data.Length; off += RecordBytes)
				{
					ushort outId = DecodeWord(data, off);
					if (outId == 0) continue;

					Compound2Recipe rec = new Compound2Recipe();
					rec.RecordIndex = (ushort)(off / RecordBytes);
					rec.OutputItemID = outId;
					rec.Category = DecodeByte(data[off + 4]);
					rec.ToolItemID = DecodeWord(data, off + 5);
					byte oqty = DecodeByte(data[off + 7]);
					rec.OutputQty = (oqty == 0) ? (byte)1 : oqty;
					rec.MaterialCount = DecodeByte(data[off + 26]);
					rec.BuildTimeMinutes = DecodeWord(data, off + 27);

					for (int m = 0; m < 5; m++)
					{
						ushort matId = DecodeWord(data, off + 11 + m * 3);
						byte matQty = DecodeByte(data[off + 13 + m * 3]);
						if (matId > 0 && matQty > 0)
						{
							CraftMaterialReq req = new CraftMaterialReq();
							req.ItemID = matId;
							req.Qty = matQty;
							rec.Materials.Add(req);
						}
					}
					if (rec.Materials.Count == 0) continue;
					all.Add(rec);
					byIdx[rec.RecordIndex] = rec;
					if (!byOut.ContainsKey(outId))
					{
						byOut[outId] = rec;
					}
				}
				_byOutput = byOut;
				_byIndex = byIdx;
				_all = all;
				Loaded = true;
				return true;
			}
			catch
			{
				return false;
			}
		}

		public static Compound2Recipe GetByOutput(ushort outputItemId)
		{
			Compound2Recipe rec;
			return _byOutput.TryGetValue(outputItemId, out rec) ? rec : null;
		}

		public static Compound2Recipe GetByIndex(ushort recordIndex)
		{
			Compound2Recipe rec;
			return _byIndex.TryGetValue(recordIndex, out rec) ? rec : null;
		}

		public static List<Compound2Recipe> GetByTool(ushort toolItemId)
		{
			List<Compound2Recipe> list = new List<Compound2Recipe>();
			for (int i = 0; i < _all.Count; i++)
			{
				if (_all[i].ToolItemID == toolItemId)
				{
					list.Add(_all[i]);
				}
			}
			return list;
		}

		public static List<Compound2Recipe> GetAll()
		{
			return new List<Compound2Recipe>(_all);
		}

		private static int CountItem(Player p, ushort itemId)
		{
			if (p == null || p.Inv == null || itemId == 0) return 0;
			int total = 0;
			for (byte slot = 1; slot <= 50; slot++)
			{
				if (p.Inv[slot] != null && p.Inv[slot].ItemID == itemId && p.Inv[slot].Ammt > 0)
				{
					total += p.Inv[slot].Ammt;
				}
			}
			return total;
		}

		private static void ConsumeItem(Player p, ushort itemId, int qty, List<Game.Code.InvItem> removedOut)
		{
			if (p == null || p.Inv == null || itemId == 0 || qty <= 0) return;
			int rem = qty;
			for (byte slot = 1; slot <= 50 && rem > 0; slot++)
			{
				if (p.Inv[slot] != null && p.Inv[slot].ItemID == itemId && p.Inv[slot].Ammt > 0)
				{
					byte take = (byte)Math.Min(rem, (int)p.Inv[slot].Ammt);
					Game.Code.InvItem removed = p.Inv.RemoveItem(slot, take, true);
					if (removed != null && removed.ItemID > 0)
					{
						if (removedOut != null) removedOut.Add(removed);
						rem -= removed.Ammt;
					}
					else
					{
						rem -= take;
					}
				}
			}
		}

		public static bool TryCraft(Player p, ushort outputItemId, int batchQty, bool requireTool, out string message)
		{
			message = "";
			if (p == null || p.Inv == null)
			{
				message = "玩家狀態無效";
				return false;
			}
			if (batchQty <= 0) batchQty = 1;
			Compound2Recipe rec = GetByOutput(outputItemId);
			if (rec == null)
			{
				message = "找不到該物品的製作配方 (" + outputItemId + ")";
				return false;
			}
			if (requireTool && rec.ToolItemID > 0)
			{
				bool hasInTent = (p.Tent != null && p.Tent.HasItem(rec.ToolItemID));
				bool hasInBag = p.Inv.ContainsItem(rec.ToolItemID);
				if (!hasInTent && !hasInBag)
				{
					ItemPriceInfo toolInfo = ItemDatLoader.Get(rec.ToolItemID);
					string tName = (toolInfo != null && !string.IsNullOrEmpty(toolInfo.Name)) ? toolInfo.Name : rec.ToolItemID.ToString();
					message = "缺少工作台/工具: " + tName + " (" + rec.ToolItemID + ")";
					return false;
				}
			}
			for (int i = 0; i < rec.Materials.Count; i++)
			{
				CraftMaterialReq req = rec.Materials[i];
				int need = req.Qty * batchQty;
				int have = CountItem(p, req.ItemID);
				if (have < need)
				{
					ItemPriceInfo mi = ItemDatLoader.Get(req.ItemID);
					string mName = (mi != null && !string.IsNullOrEmpty(mi.Name)) ? mi.Name : req.ItemID.ToString();
					message = string.Format("材料不足: {0}({1}) 需要 {2}，目前 {3}", mName, req.ItemID, need, have);
					return false;
				}
			}
			if (p.Inv.unFilledCount <= 0)
			{
				message = "背包空間不足";
				return false;
			}

			List<Game.Code.InvItem> consumed = new List<Game.Code.InvItem>();
			for (int i = 0; i < rec.Materials.Count; i++)
			{
				ConsumeItem(p, rec.Materials[i].ItemID, rec.Materials[i].Qty * batchQty, consumed);
			}
			int expectedOut = rec.OutputQty * batchQty;
			int totalOut = expectedOut;
			int added = 0;
			while (totalOut > 0)
			{
				byte chunk = (byte)Math.Min(255, totalOut);
				int a = p.Inv.AddItem(rec.OutputItemID, chunk);
				if (a <= 0) break;
				added += a;
				totalOut -= a;
			}
			if (added < expectedOut)
			{
				if (added > 0)
				{
					ConsumeItem(p, rec.OutputItemID, added, null);
				}
				for (int i = 0; i < consumed.Count; i++)
				{
					p.Inv.AddItem(consumed[i], 0, true);
				}
				message = "背包空間不足，無法放入成品";
				return false;
			}
			if (Player.OnPlayerDirty != null && p.CharID > 0)
			{
				try { Player.OnPlayerDirty(p.CharID, p); } catch { }
			}
			ItemPriceInfo outInfo = ItemDatLoader.Get(rec.OutputItemID);
			string outName = (outInfo != null && !string.IsNullOrEmpty(outInfo.Name)) ? outInfo.Name : rec.OutputItemID.ToString();
			message = string.Format("製作完成: {0}({1}) x{2}", outName, rec.OutputItemID, added);
			return true;
		}
	}
}
