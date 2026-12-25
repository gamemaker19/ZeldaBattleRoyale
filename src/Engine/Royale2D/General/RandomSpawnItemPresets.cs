namespace Royale2D
{
    // Curated loadouts for gladiator's Randomized spawn item mode and bots' player choice picks, one picked at random for each player from the pool for the
    // rarity limit. Each pool sticks to items at or under its limit in the rarity chart
    public static class RandomSpawnItemPresets
    {
        static readonly List<ItemType[]> veryCommonPresets =
        [
            [ItemType.sword1, ItemType.shield1, ItemType.boomerang, ItemType.lamp, ItemType.powerGlove],
            [ItemType.sword1, ItemType.shield1, ItemType.boomerang, ItemType.boomerang, ItemType.lamp],
            [ItemType.sword1, ItemType.boomerang, ItemType.boomerang, ItemType.lamp, ItemType.powerGlove],
        ];

        static readonly List<ItemType[]> commonPresets =
        [
            [ItemType.sword1, ItemType.bow, ItemType.arrows10, ItemType.shield1, ItemType.bottledBee],
            [ItemType.sword1, ItemType.bombs, ItemType.boomerang, ItemType.powder, ItemType.greenPotion],
            [ItemType.sword1, ItemType.bow, ItemType.lamp, ItemType.bottledBee, ItemType.greenPotion],
            [ItemType.bow, ItemType.arrows10, ItemType.lamp, ItemType.bombs, ItemType.bottledBee],
            [ItemType.sword1, ItemType.shield1, ItemType.bow, ItemType.arrows10, ItemType.boomerang],
            [ItemType.sword1, ItemType.shield1, ItemType.lamp, ItemType.powder, ItemType.greenPotion],
            [ItemType.sword1, ItemType.shield1, ItemType.bombs, ItemType.boomerang, ItemType.lamp],
            [ItemType.sword1, ItemType.bow, ItemType.arrows10, ItemType.boomerang, ItemType.bombs],
            [ItemType.sword1, ItemType.shield1, ItemType.boomerang, ItemType.powder, ItemType.bottledBee],
            [ItemType.sword1, ItemType.boomerang, ItemType.bombs, ItemType.bottledBee, ItemType.bottledBee],
            [ItemType.bow, ItemType.arrows10, ItemType.arrows10, ItemType.boomerang, ItemType.lamp],
        ];

        static readonly List<ItemType[]> uncommonPresets =
        [
            [ItemType.sword2, ItemType.shield2, ItemType.magicBoomerang, ItemType.firerod, ItemType.redPotion],
            [ItemType.sword2, ItemType.hammer, ItemType.hookshot, ItemType.icerod, ItemType.redPotion],
            [ItemType.sword2, ItemType.shield2, ItemType.cape, ItemType.caneOfSomaria, ItemType.redPotion],
            [ItemType.bow, ItemType.arrows30, ItemType.magicBoomerang, ItemType.firerod, ItemType.redPotion],
            [ItemType.hammer, ItemType.magicBoomerang, ItemType.icerod, ItemType.bombs, ItemType.redPotion],
            [ItemType.sword2, ItemType.shield2, ItemType.hookshot, ItemType.bombs, ItemType.redPotion],
            [ItemType.sword2, ItemType.bow, ItemType.arrows30, ItemType.magicBoomerang, ItemType.redPotion],
            [ItemType.sword2, ItemType.magicBoomerang, ItemType.icerod, ItemType.bombs, ItemType.redPotion],
            [ItemType.sword2, ItemType.shield2, ItemType.lamp, ItemType.powder, ItemType.redPotion],
            [ItemType.sword2, ItemType.firerod, ItemType.caneOfSomaria, ItemType.greenPotion, ItemType.redPotion],
            [ItemType.sword2, ItemType.hammer, ItemType.bombs, ItemType.cape, ItemType.redPotion],
            [ItemType.hammer, ItemType.shield2, ItemType.firerod, ItemType.icerod, ItemType.greenPotion],
            [ItemType.hammer, ItemType.shield2, ItemType.bow, ItemType.arrows30, ItemType.redPotion],
        ];

        static readonly List<ItemType[]> rarePresets =
        [
            [ItemType.sword3, ItemType.blueMail, ItemType.shield2, ItemType.ether, ItemType.bluePotion],
            [ItemType.sword3, ItemType.pegasusBoots, ItemType.magicBoomerang, ItemType.quake, ItemType.bluePotion],
            [ItemType.silverBow, ItemType.arrows30, ItemType.firerod, ItemType.icerod, ItemType.bluePotion],
            [ItemType.sword3, ItemType.blueMail, ItemType.hammer, ItemType.superBomb, ItemType.bluePotion],
            [ItemType.sword3, ItemType.blueMail, ItemType.greenPendant, ItemType.magicBoomerang, ItemType.bluePotion],
            [ItemType.sword3, ItemType.silverBow, ItemType.arrows30, ItemType.shield2, ItemType.bluePotion],
            [ItemType.sword3, ItemType.hammer, ItemType.ether, ItemType.superBomb, ItemType.bluePotion],
            [ItemType.sword3, ItemType.greenPendant, ItemType.firerod, ItemType.quake, ItemType.bluePotion],
            [ItemType.sword3, ItemType.pegasusBoots, ItemType.greenPendant, ItemType.shield2, ItemType.bluePotion],
            [ItemType.sword3, ItemType.blueMail, ItemType.icerod, ItemType.bombs, ItemType.bluePotion],
            [ItemType.sword3, ItemType.blueMail, ItemType.hookshot, ItemType.redPotion, ItemType.bluePotion],
            [ItemType.hammer, ItemType.silverBow, ItemType.arrows30, ItemType.hookshot, ItemType.bluePotion],
        ];

        static readonly List<ItemType[]> veryRarePresets =
        [
            [ItemType.sword4, ItemType.magicBoomerang, ItemType.shield3, ItemType.caneOfBryana, ItemType.bluePotion],
            [ItemType.sword4, ItemType.redMail, ItemType.shield3, ItemType.caneOfBryana, ItemType.bottledFairy],
            [ItemType.sword4, ItemType.magicBoomerang, ItemType.redMail, ItemType.caneOfBryana, ItemType.bluePotion],
            [ItemType.sword4, ItemType.heartContainer, ItemType.heartContainer, ItemType.heartContainer, ItemType.heartContainer],
            [ItemType.sword4, ItemType.heartContainer, ItemType.heartContainer, ItemType.heartContainer, ItemType.bottledFairy],
            [ItemType.sword4, ItemType.heartContainer, ItemType.heartContainer, ItemType.redMail, ItemType.bottledFairy],
            [ItemType.silverBow, ItemType.arrows30, ItemType.magicBoomerang, ItemType.firerod, ItemType.bottledFairy],
            [ItemType.sword4, ItemType.bombos, ItemType.caneOfBryana, ItemType.bluePotion, ItemType.ether],
            [ItemType.sword4, ItemType.silverBow, ItemType.bottledFairy, ItemType.magicBoomerang, ItemType.heartContainer],
            [ItemType.sword4, ItemType.redMail, ItemType.shield3, ItemType.greenPendant, ItemType.bottledFairy],
            [ItemType.sword4, ItemType.redMail, ItemType.redPendant, ItemType.greenPendant, ItemType.bluePotion],
            [ItemType.sword4, ItemType.redMail, ItemType.pegasusBoots, ItemType.greenPendant, ItemType.bluePotion],
            [ItemType.sword4, ItemType.redMail, ItemType.silverBow, ItemType.arrows30, ItemType.bottledFairy],
            [ItemType.sword4, ItemType.redMail, ItemType.hookshot, ItemType.bombos, ItemType.bluePotion],
            [ItemType.sword4, ItemType.redMail, ItemType.hammer, ItemType.ether, ItemType.bottledFairy],
            [ItemType.sword4, ItemType.redMail, ItemType.caneOfBryana, ItemType.superBomb, ItemType.bottledFairy],
            [ItemType.sword4, ItemType.redMail, ItemType.cape, ItemType.heartContainer, ItemType.bottledFairy],
            [ItemType.sword4, ItemType.redMail, ItemType.magicMirror, ItemType.heartContainer, ItemType.bottledFairy],
            [ItemType.sword4, ItemType.redMail, ItemType.heartContainer, ItemType.bluePotion, ItemType.bottledFairy],
            [ItemType.sword4, ItemType.shield3, ItemType.magicBoomerang, ItemType.firerod, ItemType.bottledFairy],
            [ItemType.hammer, ItemType.silverBow, ItemType.arrows30, ItemType.shield3, ItemType.bottledFairy],
        ];

        public static List<ItemType[]> GetPresets(Shared.RarityLimit rarityLimit)
        {
            return rarityLimit switch
            {
                Shared.RarityLimit.VeryCommon => veryCommonPresets,
                Shared.RarityLimit.Common => commonPresets,
                Shared.RarityLimit.Uncommon => uncommonPresets,
                Shared.RarityLimit.Rare => rarePresets,
                _ => veryRarePresets,
            };
        }
    }
}
