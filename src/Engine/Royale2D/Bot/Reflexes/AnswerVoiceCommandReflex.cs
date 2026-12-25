namespace Royale2D
{
    // Drops what a nearby teammate asks for with a needs voice command, if the bot can spare it. Only the closest bot teammate that can
    // answers. Bots then leave the drop for the teammate a while (see FieldItem.IsRecentTossBotsLeave) before going for it themselves
    public class AnswerVoiceCommandReflex : BotReflex
    {
        const int AnswerWindowFrames = 3 * 60;
        const int AnswerRange = 96;
        static readonly ItemType[] HealingItems = [ItemType.redPotion, ItemType.bluePotion, ItemType.bottledFairy, ItemType.bottledCookedFish, ItemType.bottledFish];
        static readonly ItemType[] MagicItems = [ItemType.greenPotion, ItemType.bluePotion];

        public AnswerVoiceCommandReflex(Bot bot) : base(bot)
        {
        }

        public override bool TryAddInputs(BehaviorInputs inputs)
        {
            if (inputs.pressed.Count > 0 || !CanAnswerNow(character)) return false;

            foreach (Character requester in world.characters)
            {
                if (!IsUnansweredNeed(requester, out VoiceCommandType need, out int commandFrame)) continue;
                if (!TryGetDrop(character, need, out string control, out int arg) || !IsClosestAnswerer(requester, need)) continue;

                requester.bot.answeredVoiceCommandFrame = commandFrame;
                bot.botInputs.PressWithArg(control, arg);
                bot.BotLog($"Answering {requester.player.name}'s \"{requester.lastVoiceCommand!.text}\" with {control} {arg}");
                return true;
            }
            return false;
        }

        bool IsUnansweredNeed(Character requester, out VoiceCommandType need, out int commandFrame)
        {
            need = default;
            commandFrame = 0;
            if (requester == character || !requester.IsAlive() || !requester.IsAlliedWith(character)) return false;
            if (requester.lastVoiceCommand is not { group: VoiceCommandGroup.Needs } command || requester.lastVoiceCommandFrame is not int frame) return false;
            if (world.frameNum - frame >= AnswerWindowFrames || requester.bot.answeredVoiceCommandFrame == frame) return false;

            need = command.type;
            commandFrame = frame;
            return IsInRange(requester, character);
        }

        bool IsClosestAnswerer(Character requester, VoiceCommandType need)
        {
            Fd distance = requester.pos.DistanceTo(character.pos);
            foreach (Character other in world.characters)
            {
                if (other == character || other == requester || !other.IsBotOrTakeover() || !other.IsAlive() || !other.IsAlliedWith(requester) || !CanAnswerNow(other)) continue;
                if (!IsInRange(requester, other) || !TryGetDrop(other, need, out _, out _)) continue;
                if (requester.pos.DistanceTo(other.pos) < distance) return false;
            }
            return true;
        }

        // Also checked for the other bots, so a busy closer bot doesn't keep a free one from answering
        static bool CanAnswerNow(Character giver)
        {
            return giver.charState is IdleState && giver.bot.behaviorNode is not BattleBusBN && !giver.bot.isSuspended;
        }

        static bool IsInRange(Character requester, Character giver)
        {
            return requester.section == giver.section && requester.pos.DistanceTo(giver.pos) <= AnswerRange;
        }

        // Half of a bot's arrows or rupees, or the item itself. Weapons only when it has another one to keep
        static bool TryGetDrop(Character giver, VoiceCommandType need, out string control, out int arg)
        {
            control = "";
            arg = 1;
            int slot = -1;
            switch (need)
            {
                case VoiceCommandType.NeedArrows:
                    control = Control.DropArrows;
                    arg = Math.Min(giver.arrows.value / 2, SyncedInputReader.MaxSpecialActionArg);
                    return arg > 0;
                case VoiceCommandType.NeedRupees:
                    control = Control.DropRupees;
                    arg = Math.Min(giver.rupees.value / 2, SyncedInputReader.MaxSpecialActionArg);
                    return arg > 0;
                case VoiceCommandType.NeedHealing:
                    slot = GetFirstSlot(giver, HealingItems);
                    break;
                case VoiceCommandType.NeedMagic:
                    slot = GetFirstSlot(giver, MagicItems);
                    break;
                case VoiceCommandType.NeedWeapon:
                    slot = GetSpareWeaponSlot(giver);
                    break;
                case VoiceCommandType.NeedHeartPiece:
                    slot = giver.inventory.GetFirstItemSlot(ItemType.heartPiece);
                    break;
            }

            if (slot == -1 || giver.inventory.IsActive(giver.inventory.items[slot]!)) return false;
            control = Control.DropItemControls[slot];
            return true;
        }

        static int GetFirstSlot(Character giver, ItemType[] itemTypes)
        {
            foreach (ItemType itemType in itemTypes)
            {
                int slot = giver.inventory.GetFirstItemSlot(itemType);
                if (slot != -1) return slot;
            }
            return -1;
        }

        // The least valuable of two or more weapons, never the only melee weapon. Bombs and bees only back up other attacks, so they don't count
        static int GetSpareWeaponSlot(Character giver)
        {
            int weaponCount = 0;
            int meleeCount = 0;
            List<InventoryItem?> items = giver.inventory.items;
            foreach (InventoryItem? item in items)
            {
                if (item == null || !IsGivableWeapon(item.itemType)) continue;
                weaponCount++;
                if (BotItemInfos.Get(item.itemType).isReservedMelee) meleeCount++;
            }
            if (weaponCount < 2) return -1;

            int spareSlot = -1;
            int spareValue = int.MaxValue;
            for (int slot = 0; slot < items.Count; slot++)
            {
                if (items[slot] is not InventoryItem item || !IsGivableWeapon(item.itemType)) continue;

                BotItemInfo info = BotItemInfos.Get(item.itemType);
                if (info.isReservedMelee && meleeCount <= 1) continue;
                int value = info.GetValue(giver);
                if (!info.neverEvict && value < spareValue)
                {
                    spareSlot = slot;
                    spareValue = value;
                }
            }
            return spareSlot;
        }

        static bool IsGivableWeapon(ItemType itemType)
        {
            return BotWeapons.Get(itemType) is { role: not BotWeaponRole.Summon } && itemType is not ItemType.bombs and not ItemType.superBomb;
        }
    }
}
