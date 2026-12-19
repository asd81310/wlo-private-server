using System;
using Game;

namespace Network.Packets
{
	/// <summary>Typed S->C packet builders for Pet / Companion packets (AC 15, AC 8, AC 23, AC 19).</summary>
	public static class PetPackets
	{
		public static SendPacket Add(uint ownerCharId, PetData pet)
		{
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(15);
			pkt.Pack8(1);
			pkt.Pack32(ownerCharId);
			pkt.Pack32(pet.NpcID);
			pkt.Pack8(1); // 1 = normal companion mode (0 = quest NPC red-name mode)
			pkt.Pack16(pet.Str);
			pkt.Pack16(pet.Con);
			pkt.Pack16(pet.Int);
			pkt.Pack16(pet.Wis);
			pkt.Pack16(pet.Agi);
			pkt.Pack8(pet.Level);
			pkt.Pack32((uint)Math.Min(uint.MaxValue, Math.Max(0L, pet.TotalExp)));
			pkt.Pack8((pet.SkillLvs != null && pet.SkillLvs.Length > 0) ? pet.SkillLvs[0] : (byte)1);
			pkt.Pack32((pet.SkillExps != null && pet.SkillExps.Length > 0) ? pet.SkillExps[0] : 0u);
			pkt.Pack8((pet.SkillLvs != null && pet.SkillLvs.Length > 1) ? pet.SkillLvs[1] : (byte)1);
			pkt.Pack32((pet.SkillExps != null && pet.SkillExps.Length > 1) ? pet.SkillExps[1] : 0u);
			pkt.Pack8((pet.SkillLvs != null && pet.SkillLvs.Length > 2) ? pet.SkillLvs[2] : (byte)1);
			pkt.Pack32((pet.SkillExps != null && pet.SkillExps.Length > 2) ? pet.SkillExps[2] : 0u);
			pkt.Pack8(pet.Amity);
			pkt.Pack16(0);
			pkt.Pack8(0);
			pkt.Pack8((byte)(pet.Reborn ? 1 : 0));
			pkt.Pack8(pet.Job);
			pkt.Pack8(0);
			pkt.Pack8(0);
			pkt.Pack8(0);
			pkt.Pack16(0);
			return pkt;
		}

		public static SendPacket Remove(uint ownerCharId, byte slot)
		{
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(15);
			pkt.Pack8(2);
			pkt.Pack32(ownerCharId);
			pkt.Pack8(slot);
			return pkt;
		}

		public static SendPacket Stat(byte slot, byte statId, int val, int param4 = 0)
		{
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(8);
			pkt.Pack8(2);
			pkt.Pack8(4);
			pkt.Pack16((ushort)slot);
			pkt.Pack8(statId);
			pkt.Pack8(1);
			pkt.Pack32((uint)val);
			pkt.Pack32((uint)param4);
			return pkt;
		}

		public static SendPacket EquipLogin(byte petSlot, ushort itemId, byte damage)
		{
			return EquipLogin(petSlot, itemId, damage, 0, 0, 0, 0);
		}

		private static bool IsEnhanceableSaddleItem(ushort itemId)
		{
			return itemId == 25208 || itemId == 25535 || itemId == 25536 ||
				itemId == 25539 || itemId == 25625 || itemId == 25641;
		}

		public static SendPacket EquipLogin(byte petSlot, ushort itemId, byte damage, byte forge, byte bombId, ushort socketId, ushort sewId)
		{
			// Verified against aLogin.exe RECV AC 23,24 (0x006d9bda -> FUN_0082b908 -> FUN_0082a388, 28B total):
			// [4]=23, [5]=24, [6]=petSlot, [7..8]=itemId(+4), [9]=damage(+6), [10..11]=0(+7,+8), [12..13]=socketId(+0xc),
			// [14..21]=0(8B, +0x10..+0x14), [22]=equipForge(+0x18), [23]=bombId(+0x19), [24..25]=sewId(+0x1a),
			// [26]=saddleEnhance(+0x1c, 0..200 for 34477), [27]=0(+0x1d)
			bool isSaddle = IsEnhanceableSaddleItem(itemId);
			byte equipForge = isSaddle ? (byte)0 : forge;
			byte saddleEnhance = isSaddle ? forge : (byte)0;
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(23);
			pkt.Pack8(24);
			pkt.Pack8(petSlot);
			pkt.Pack16(itemId);
			pkt.Pack8(damage);
			pkt.Pack16(0);
			pkt.Pack16(socketId);
			pkt.PackArray(new byte[8]);
			pkt.Pack8(equipForge);
			pkt.Pack8(bombId);
			pkt.Pack16(sewId);
			pkt.Pack8(saddleEnhance);
			pkt.Pack8(0);
			return pkt;
		}

		public static SendPacket EquipAck(byte petSlot, byte bagSlot)
		{
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(23);
			pkt.Pack8(23);
			pkt.Pack8(petSlot);
			pkt.Pack8(bagSlot);
			return pkt;
		}

		public static SendPacket UnequipAck(byte petSlot, byte eqSlot, byte bagSlot)
		{
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(23);
			pkt.Pack8(22);
			pkt.Pack8(petSlot);
			pkt.Pack8(eqSlot);
			pkt.Pack8(bagSlot);
			return pkt;
		}

		public static SendPacket ActivePet(uint npcId)
		{
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(19);
			pkt.Pack8(1);
			pkt.Pack32(npcId);
			return pkt;
		}
	}
}
