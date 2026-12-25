namespace Royale2D
{
    // The term "monster" for npcs doesn't mean they're a "bad guy"/"enemy" - they just render with a monster-like sprite
    // like the Dark World shopkeepers in ALTTP, visually corrupted by the Dark World's powers, yet still friendly/non-hostile
    public readonly record struct NpcStormForm(bool isMonster, bool isUsable);

    public class Npc : Actor
    {
        public NpcRole role;
        public int price;
        // What an itemSalesman sells
        public ItemType? saleItemType;
        // Keeps its form and can still be talked to inside the storm
        public bool isStormImmune;
        public bool isTalkable => GetStormForm().isUsable;

        // Whether an NPC is a monster, and whether it's still usable (an unusable monster draws sweat). First match wins:
        // 1. Storm immune: never a monster, always usable
        // 2. Moon pearl mode, or a natively dark map (one that hides its storm in moon pearl mode, i.e. the Dark World): always a
        //    monster, always usable. Moon pearl mode's storm covers everything and can't be escaped, so it can't make NPCs unusable
        // 3. Covered by the storm: a monster, unusable
        // 4. Otherwise: normal, usable
        public static NpcStormForm GetStormForm(bool isMoonPearlMode, bool hideStormInMoonPearlMode, bool isCoveredByStorm, bool isStormImmune)
        {
            if (isStormImmune) return new NpcStormForm(isMonster: false, isUsable: true);
            if (isMoonPearlMode || hideStormInMoonPearlMode) return new NpcStormForm(isMonster: true, isUsable: true);
            return new NpcStormForm(isMonster: isCoveredByStorm, isUsable: !isCoveredByStorm);
        }

        public NpcStormForm GetStormForm()
        {
            World world = section.world;
            return GetStormForm(world.IsMoonPearlMode(), world.map.mapModel.hideStormInMoonPearlMode, world.storm.IsPosUnderStormEffect(pos, section), isStormImmune);
        }

        // Npcs with no role only have a price if they run their section's gambling game. Item salesmen get theirs from the map instead
        public static int GetPrice(NpcRole role, WorldSection section)
        {
            return role switch
            {
                NpcRole.fortuneTeller => 100,
                NpcRole.itemSlotFairy => 100,
                NpcRole.smithy => 100,
                NpcRole.shootingGallery => ShootingGallery.Price,
                _ => OpenChestPA.GetGamblingGameCost(section.gamblingGameType)
            };
        }

        // What it says instead of its offer when the character can't take it, so it can still be talked to
        public string? GetUnavailableOfferText(Character character)
        {
            Inventory inventory = character.inventory;
            switch (role)
            {
                case NpcRole.fortuneTeller when character.boughtFortune:
                    return "Your fortune has already been told today. Yeehah ha hah!";
                // Moon pearls keep falling, but the Twilight spot it reveals is no secret once it's the next or a past circle
                case NpcRole.fortuneTeller when !section.world.IsMoonPearlMode() && (section.world.storm.stormPhase >= DialogState.FortuneRevealedStormPhase
                    || section.world.storm.GetScheduledStormCircle(DialogState.FortuneRevealedStormPhase) == null):
                    return "The Twilight has already revealed where it will shrink. I have no fortune left to tell you.";
                case NpcRole.itemSlotFairy when inventory.hasPassiveSlot:
                    return "I have already granted you an extra item slot. Good luck, hero..";
                case NpcRole.smithy when !inventory.CanUpgradeSword():
                    if (Items.IsSwitchedOff(section.world.match.settings.gameModeSettings, ItemType.sword3))
                        return "We're busy and can't upgrade your Master Sword today. Sorry.";
                    if (inventory.HasItem(ItemType.sword3) || inventory.HasItem(ItemType.sword4))
                        return "Your sword is already as strong as we can make it!";
                    return $"We can upgrade your Master Sword, if you had one, for {price} rupees.";
                case NpcRole.shootingGallery when !inventory.HasBow():
                    return "You need a bow to play! Come back when you have one.";
                default:
                    return null;
            }
        }

        public Npc(WorldSection section, FdPoint pos, string spriteName, Dialog dialog, NpcRole role, bool stormImmune, string stormSpriteName, int price, ItemType? saleItemType) :
            base(section, pos, Assets.GetMapSpriteName(spriteName))
        {
            this.role = role;
            this.price = price;
            this.saleItemType = saleItemType;
            if (role == NpcRole.shootingGallery) section.shootingGallery ??= new ShootingGallery(section);
            // These roles sell things that have to stay reachable, so they don't rely on the map setting it
            isStormImmune = stormImmune || role is NpcRole.fortuneTeller or NpcRole.itemSlotFairy;
            AddComponent(new DialogSourceComponent(this, dialog));
            AddComponent(new ColliderComponent(this));
            var poofComponent = AddComponent(new PoofComponent(this));
            AddComponent(new BunnyComponent(this, poofComponent, Assets.GetMapSpriteName(stormSpriteName)));
        }
    }
}
