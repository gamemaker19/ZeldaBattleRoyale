namespace Royale2D
{
    public struct PotentialAction
    {
        // Simplify bot code by letting it lift bushes out of the way that aren't exactly aligned. Half a bush, so any bush a bot touches
        // while facing it counts, i.e. when its path lines it up on the bush's edge
        // This can be improved to not be so high, as high values can make it lift bushes at unbelievable angles/offsets,
        // but then causes bots getting stuck waltzing back and forth besides a bush, which would take more investigation
        const int BotTileClumpCenterOffsetLeeway = 8;
        // Simplify bot code by letting it pick up a field item it's standing on, whichever way it faces. Bots walk to the item's center,
        // which can leave it under or just behind them. Half of the pickup area CollectFieldItemPA uses
        public const int BotFieldItemOverlapLeeway = CollectFieldItemPA.PickupFacingTolerance / 2;

        const int PickupPriorityBonus = 10;
        const int ErrorPriorityPenalty = 100;

        readonly Character character;
        readonly LiftTileClumpPA? liftTileClumpPA;
        readonly LiftActorPA? liftActorPA;
        readonly OpenChestPA? openChestPA;
        readonly CollectFieldItemPA? collectFieldItemPA;
        readonly BuyItemPA? buyItemPA;
        readonly StartDialogPA? startDialogPA;
        readonly PullMasterSwordPA? pullMasterSwordPA;
        readonly SleepPA? sleepPA;
        readonly TakePortalPA? takePortalPA;
        readonly BreakCrystalPA? breakCrystalPA;

        PotentialAction(Character character)
        {
            this.character = character;
            liftTileClumpPA = null;
            liftActorPA = null;
            openChestPA = null;
            collectFieldItemPA = null;
            buyItemPA = null;
            startDialogPA = null;
            pullMasterSwordPA = null;
            sleepPA = null;
            takePortalPA = null;
            breakCrystalPA = null;
        }

        public PotentialAction(Character character, LiftTileClumpPA action) : this(character)
        {
            liftTileClumpPA = action;
        }

        public PotentialAction(Character character, LiftActorPA action) : this(character)
        {
            liftActorPA = action;
        }

        public PotentialAction(Character character, OpenChestPA action) : this(character)
        {
            openChestPA = action;
        }

        public PotentialAction(Character character, CollectFieldItemPA action) : this(character)
        {
            collectFieldItemPA = action;
        }

        public PotentialAction(Character character, BuyItemPA action) : this(character)
        {
            buyItemPA = action;
        }

        public PotentialAction(Character character, StartDialogPA action) : this(character)
        {
            startDialogPA = action;
        }

        public PotentialAction(Character character, PullMasterSwordPA action) : this(character)
        {
            pullMasterSwordPA = action;
        }

        public PotentialAction(Character character, SleepPA action) : this(character)
        {
            sleepPA = action;
        }

        public PotentialAction(Character character, TakePortalPA action) : this(character)
        {
            takePortalPA = action;
        }

        public PotentialAction(Character character, BreakCrystalPA action) : this(character)
        {
            breakCrystalPA = action;
        }

        public bool IsLiftTileClump()
        {
            return liftTileClumpPA != null;
        }

        public bool IsSleep()
        {
            return sleepPA != null;
        }

        public bool IsLiftCaneBlock()
        {
            return liftActorPA is LiftActorPA liftActor && liftActor.liftableComponent?.actor is CaneBlock;
        }

        // Lower = higher priority, null = action not allowed
        Fd? GetPriority()
        {
            if (liftTileClumpPA is LiftTileClumpPA liftTileClump) return liftTileClump.GetPriority(character);
            if (liftActorPA is LiftActorPA liftActor) return liftActor.GetPriority(character);
            if (openChestPA is OpenChestPA openChest) return openChest.GetPriority(character);
            // Pickups beat everything else in reach, i.e. a bush the item lies against. Ones that would error still sink below the rest
            if (collectFieldItemPA is CollectFieldItemPA collectFieldItem) return collectFieldItem.GetPriority(character) - PickupPriorityBonus;
            if (buyItemPA is BuyItemPA buyItem) return buyItem.GetPriority(character);
            if (startDialogPA is StartDialogPA startDialog) return startDialog.GetPriority(character);
            if (pullMasterSwordPA is PullMasterSwordPA pullMasterSword) return pullMasterSword.GetPriority(character);
            if (sleepPA is SleepPA sleep) return sleep.GetPriority(character);
            if (takePortalPA is TakePortalPA takePortal) return takePortal.GetPriority(character);
            if (breakCrystalPA is BreakCrystalPA breakCrystal) return breakCrystal.GetPriority(character);
            return null;
        }

        // Reason this exists is we want there to be actions that are actionable but result in error for user friendliness and those should be very low pri
        public Fd? GetPriorityExternal()
        {
            Fd? priority = GetPriority();
            if (priority == null) return null;
            if (GetErrorText() != "")
            {
                return priority + ErrorPriorityPenalty;
            }
            return priority;
        }

        void Execute()
        {
            if (liftTileClumpPA is LiftTileClumpPA liftTileClump) liftTileClump.Execute(character);
            else if (liftActorPA is LiftActorPA liftActor) liftActor.Execute(character);
            else if (openChestPA is OpenChestPA openChest) openChest.Execute(character);
            else if (collectFieldItemPA is CollectFieldItemPA collectFieldItem) collectFieldItem.Execute(character);
            else if (buyItemPA is BuyItemPA buyItem) buyItem.Execute(character);
            else if (startDialogPA is StartDialogPA startDialog) startDialog.Execute(character);
            else if (pullMasterSwordPA is PullMasterSwordPA pullMasterSword) pullMasterSword.Execute(character);
            else if (sleepPA is SleepPA sleep) sleep.Execute(character);
            else if (takePortalPA is TakePortalPA takePortal) takePortal.Execute(character);
            else if (breakCrystalPA is BreakCrystalPA breakCrystal) breakCrystal.Execute(character);
        }

        public void ExecuteExternal()
        {
            string errorText = GetErrorText();
            if (errorText == "")
            {
                Execute();
            }
            else if (character.IsMainChar())
            {
                character.world.hud.SetAlert1(errorText);
                Game.PlaySound("error");
            }
        }

        public bool HasError()
        {
            return GetErrorText() != "";
        }

        public string GetDisplayTextExternal()
        {
            if (GetErrorText() == "")
            {
                return GetDisplayText();
            }
            return "";
        }

        string GetDisplayText()
        {
            if (openChestPA is OpenChestPA openChest) return openChest.GetDisplayText(character);
            if (collectFieldItemPA is CollectFieldItemPA collectFieldItem) return collectFieldItem.GetDisplayText();
            if (buyItemPA is BuyItemPA buyItem) return buyItem.GetDisplayText();
            if (startDialogPA is StartDialogPA startDialog) return startDialog.GetDisplayText();
            if (pullMasterSwordPA is PullMasterSwordPA pullMasterSword) return pullMasterSword.GetDisplayText();
            if (sleepPA is SleepPA sleep) return sleep.GetDisplayText();
            if (takePortalPA is TakePortalPA takePortal) return takePortal.GetDisplayText();
            if (breakCrystalPA is BreakCrystalPA breakCrystal) return breakCrystal.GetDisplayText();
            return "";
        }

        string GetErrorText()
        {
            if (openChestPA is OpenChestPA openChest) return openChest.GetErrorText(character);
            if (collectFieldItemPA is CollectFieldItemPA collectFieldItem) return collectFieldItem.GetErrorText(character);
            if (buyItemPA is BuyItemPA buyItem) return buyItem.GetErrorText(character);
            if (pullMasterSwordPA is PullMasterSwordPA pullMasterSword) return pullMasterSword.GetErrorText(character);
            return "";
        }

        public FieldItem? GetCollectingFieldItem()
        {
            return collectFieldItemPA?.GetFieldItem();
        }

        public TileClumpInstance? GetLiftingTileClumpInstance()
        {
            return liftTileClumpPA?.nullableTileClumpInstance;
        }

        public bool IsTakingPortal(MirrorPortal portal)
        {
            return takePortalPA is TakePortalPA takePortal && takePortal.portal == portal;
        }

        public bool IsBreakingCrystal(CrystalDrop crystal)
        {
            return breakCrystalPA is BreakCrystalPA breakCrystal && breakCrystal.IsFor(crystal);
        }

        public bool IsCollectingFieldItem(FieldItem fieldItem)
        {
            return collectFieldItemPA is CollectFieldItemPA collectFieldItem
                && collectFieldItem.IsFor(fieldItem);
        }

        public static Fd? GetTileClumpPriority(Character character, TileClumpInstance? nullableTileClumpInstance, bool botLeeway = true)
        {
            if (nullableTileClumpInstance == null) return null;
            TileClumpInstance tileClumpInstance = nullableTileClumpInstance.Value;
            return GetCenteredPriority(character, tileClumpInstance.GetCenterPos(), tileClumpInstance.GetPixelWidth(), tileClumpInstance.GetPixelHeight(), botLeeway);
        }

        // Null unless the character's center is within half the target's size of its center, across the way they face, so just
        // touching its edge isn't enough
        public static Fd? GetCenteredPriority(Character character, IntRect targetRect, bool botLeeway = true)
        {
            return GetCenteredPriority(character, targetRect.GetCenter().ToFdPoint(), targetRect.w, targetRect.h, botLeeway);
        }

        static Fd? GetCenteredPriority(Character character, FdPoint targetCenterPos, int pixelWidth, int pixelHeight, bool botLeeway)
        {
            FdPoint characterCenterPos = character.GetCenterPos();
            int distFromCenter;
            // Fractional, so the best lined up of several clumps in reach wins. Integer division made them all tie at 0, and the first
            // collision found won, i.e. a bush far off to the side over the one right in front
            if (character.dir == Direction.Up || character.dir == Direction.Down)
            {
                distFromCenter = Math.Abs((targetCenterPos.x - characterCenterPos.x).intVal);
                int centerOffsetThreshold = GetTileClumpCenterOffsetThreshold(character, pixelWidth, botLeeway);
                if (distFromCenter > centerOffsetThreshold) return null;
                return Fd.New(distFromCenter) / centerOffsetThreshold;
            }
            else
            {
                distFromCenter = Math.Abs((targetCenterPos.y - characterCenterPos.y).intVal);
                int centerOffsetThreshold = GetTileClumpCenterOffsetThreshold(character, pixelHeight, botLeeway);
                if (distFromCenter > centerOffsetThreshold) return null;
                return Fd.New(distFromCenter) / centerOffsetThreshold;
            }
        }

        static int GetTileClumpCenterOffsetThreshold(Character character, int pixelSize, bool botLeeway)
        {
            int threshold = pixelSize / 2;
            if (botLeeway && character.IsBotOrTakeover())
            {
                threshold += BotTileClumpCenterOffsetLeeway;
            }

            return threshold;
        }
    }

    public struct LiftTileClumpPA
    {
        public TileClumpInstance? nullableTileClumpInstance;

        public LiftTileClumpPA(Character character, TileCollision collision)
        {
            nullableTileClumpInstance = collision.other.GetTileClumpInstance(TileClumpTags.Liftable);
        }

        public Fd? GetPriority(Character character)
        {
            if (nullableTileClumpInstance != null && !CanLift(character, nullableTileClumpInstance.Value.tileClump)) return null;
            return PotentialAction.GetTileClumpPriority(character, nullableTileClumpInstance);
        }

        public static bool CanLift(Character character, TileClump tileClump)
        {
            if (character.bunnyComponent.isBunny) return false;
            if (tileClump.HasTag(TileClumpTags.Sign) && character.dir == Direction.Up) return false;
            if (tileClump.HasTag(TileClumpTags.LiftableGlove1) && !character.inventory.HasGlove()) return false;
            if (tileClump.HasTag(TileClumpTags.LiftableGlove2) && !character.inventory.HasItem(ItemType.titansMitt)) return false;
            return true;
        }

        public void Execute(Character character)
        {
            if (nullableTileClumpInstance == null) return;
            TileClumpInstance tileClumpInstance = nullableTileClumpInstance.Value;
            TileClump tileClump = tileClumpInstance.tileClump;

            /*
            string? overrideTransformClumpName = null;
            TileInstance? topLeftTileInstance = character.baseLayer.GetTileInstance(tileClumpInstance.i1, tileClumpInstance.j1);
            if (topLeftTileInstance?.tileData?.tags == "reveal")
            {
                overrideTransformClumpName = tileClump.transformClumpName2;
            }
            */

            if (tileClump.isHeavy)
            {
                character.ChangeState(new LiftHeavyState(character, tileClumpInstance, tileClump));
                return;
            }

            // Checked before the lift removes the clump, which puts its fire out
            bool isBurning = character.baseLayer.GetTileFire(tileClumpInstance) != null;

            if (!character.baseLayer.TransformTileClump(tileClumpInstance))
            {
                character.section.TryCreateTileClumpPickup(tileClumpInstance, character.GetCenterPos());
            }

            LiftedTile liftedTile = new LiftedTile(character, tileClumpInstance.GetCenterPos(), tileClump, isBurning);
            character.ChangeState(new LiftState(character, liftedTile.liftableComponent));
        }
    }

    public struct SleepPA
    {
        readonly TileClumpInstance? nullableBed;

        public SleepPA(Character character, TileCollision collision)
        {
            nullableBed = collision.other.GetTileClumpInstance(TileClumpTags.Bed);
        }

        public Fd? GetPriority(Character character)
        {
            if (nullableBed is not TileClumpInstance bed) return null;
            if (character.bunnyComponent.isBunny || SleepState.IsBedOccupied(character, bed)) return null;
            // So a bot pressing action at something beside a bed doesn't fall asleep at full health
            if (character.IsBotOrTakeover() && character.health.value >= character.health.maxValue) return null;
            // No bot leeway, so a bot lined up with a chest or pot beside a bed doesn't get the bed. SeekBedBN lines up well within this
            return PotentialAction.GetTileClumpPriority(character, nullableBed, botLeeway: false);
        }

        public string GetDisplayText()
        {
            return "sleep";
        }

        public void Execute(Character character)
        {
            if (nullableBed is not TileClumpInstance bed) return;
            character.ChangeState(new BedHopState(character, bed, SleepState.GetSleepPos(bed), hopIn: true));
        }
    }

    public struct LiftActorPA
    {
        public LiftableComponent? liftableComponent;

        public LiftActorPA(Character character, ActorCollision collision)
        {
            liftableComponent = null;
            if (collision.other.actor.GetComponent<LiftableComponent>() is LiftableComponent lc && lc.CanBeLifted())
            {
                liftableComponent = lc;
            }
        }

        public Fd? GetPriority(Character character)
        {
            if (liftableComponent == null || character.bunnyComponent.isBunny) return null;
            if (liftableComponent.needsGlove && !character.inventory.HasGlove()) return null;
            return liftableComponent.actor.pos.DistanceTo(character.pos) / 16;
        }

        public void Execute(Character character)
        {
            if (liftableComponent == null) return;
            character.ChangeState(new LiftState(character, liftableComponent));
        }
    }

    public struct OpenChestPA
    {
        public TileClumpInstance? nullableTileClumpInstance;

        public OpenChestPA(Character character, TileCollision collision)
        {
            nullableTileClumpInstance = collision.other.GetTileClumpInstance(TileClumpTags.Chest);
        }

        const int GamblingGameCost = 20;
        const int HighStakesGamblingGameCost = 100;
        static readonly string GamblingGameDisplayText = $"open chest ({GamblingGameCost} rupees)";
        static readonly string HighStakesGamblingGameDisplayText = $"open chest ({HighStakesGamblingGameCost} rupees)";

        public bool IsGamblingGame(Character character)
        {
            return character.section.gamblingGameType != GamblingGameType.None;
        }

        // 0 if this chest isn't a gambling game
        int GetGamblingGameCost(Character character)
        {
            return GetGamblingGameCost(character.section.gamblingGameType);
        }

        public static int GetGamblingGameCost(GamblingGameType gamblingGameType)
        {
            return gamblingGameType switch
            {
                GamblingGameType.Normal => GamblingGameCost,
                GamblingGameType.HighStakes => HighStakesGamblingGameCost,
                _ => 0
            };
        }

        public Fd? GetPriority(Character character)
        {
            if (character.dir != Direction.Up) return null;
            return PotentialAction.GetTileClumpPriority(character, nullableTileClumpInstance);
        }

        public string GetDisplayText(Character character)
        {
            int cost = GetGamblingGameCost(character);
            if (cost == HighStakesGamblingGameCost) return HighStakesGamblingGameDisplayText;
            if (cost == GamblingGameCost) return GamblingGameDisplayText;
            return "";
        }

        public string GetErrorText(Character character)
        {
            if (IsGamblingGame(character) && character.rupees.value < GetGamblingGameCost(character))
            {
                return "Not enough rupees";
            }
            return "";
        }

        public void Execute(Character character)
        {
            if (nullableTileClumpInstance == null) return;
            TileClumpInstance tileClumpInstance = nullableTileClumpInstance.Value;
            WorldSectionLayer chestLayer = character.baseLayer;

            character.PlaySound("chest open");

            chestLayer.TransformTileClump(tileClumpInstance);

            if (IsGamblingGame(character))
            {
                character.rupees.DeductOverTime(GetGamblingGameCost(character));

                TileData[,] tileGrid = chestLayer.tileGrid;
                for (int i = 0; i < tileGrid.GetLength(0); i++)
                {
                    for (int j = 0; j < tileGrid.GetLength(1); j++)
                    {
                        TileInstance? tileInstance = chestLayer.GetTileInstance(i, j);
                        if (tileInstance != null)
                        {
                            TileClumpInstance? tileClumpInstance2 = tileInstance.Value.GetTileClumpInstanceFromTag(TileClumpTags.Chest);
                            if (tileClumpInstance2 != null)
                            {
                                chestLayer.TransformTileClump(tileClumpInstance2.Value);
                            }
                        }
                    }
                }

                InventoryItem inventoryItem;
                InventoryItem? debugInventoryItem = ItemRarityChart.TryCreateDebugChestItem();
                if (debugInventoryItem != null)
                {
                    inventoryItem = debugInventoryItem;
                }
                else
                {
                    bool highStakes = character.section.gamblingGameType == GamblingGameType.HighStakes;
                    int rand = character.rng.RandomRange(0, 2);
                    if (rand == 0) inventoryItem = new InventoryItem(ItemType.greenRupee);
                    else if (rand == 1) inventoryItem = new InventoryItem(highStakes ? ItemType.rupees100 : ItemType.rupees20);
                    else inventoryItem = new InventoryItem(highStakes ? ItemType.rupees300 : ItemType.rupees50);
                }

                character.inventory.CollectItem(inventoryItem);

                return;
            }
            else
            {
                ItemRarityChart chart = character.world.itemRarityChart;
                character.lastChestDroppedFieldItems.Clear();
                if (IsBigChest(tileClumpInstance))
                {
                    FdPoint itemPos = tileClumpInstance.GetCenterPos().AddXY(0, 6);
                    character.lastChestDroppedFieldItems.Add(CreateChestFieldItem(chestLayer, itemPos.AddXY(-8, 0), chart.CreateChestItem(character, rareOrHigher: true)));
                    character.lastChestDroppedFieldItems.Add(CreateChestFieldItem(chestLayer, itemPos.AddXY(8, 0), chart.CreateChestItem(character, rareOrHigher: false)));
                    return;
                }

                InventoryItem inventoryItem = chart.CreateChestItem(character, rareOrHigher: false);
                // Read before collecting, which can use up its quantity or turn a heart piece into a heart container
                Item foundItem = inventoryItem.item;
                int startQuantity = inventoryItem.quantity;
                bool collected = character.inventory.CollectItem(inventoryItem);
                // Only part of a stack may fit, i.e. 3 of 10 bombs, with the rest dropped
                int collectedQuantity = collected ? startQuantity : startQuantity - inventoryItem.quantity;
                if (collectedQuantity > 0)
                {
                    AlertFound(character, GetFoundName(character.world, foundItem, collectedQuantity));
                }
                if (!collected)
                {
                    character.lastChestDroppedFieldItems.Add(CreateChestFieldItem(chestLayer, tileClumpInstance.GetCenterPos(), inventoryItem));
                }
            }
        }

        // On the second alert line, so a pick up prompt for something nearby doesn't hide it
        static void AlertFound(Character character, string foundName)
        {
            if (character.IsMainChar()) character.world.hud.SetAlert2("Found " + foundName, 180);
        }

        // Quantities that aren't already in the name, i.e. 10 Bombs. A moon pearl's quantity is its time left, so it's left out
        static string GetFoundName(World world, Item item, int quantity)
        {
            string name = CollectFieldItemPA.GetItemName(world, item);
            bool showQuantity = item.usesQuantity && quantity > 1 && item.itemType != ItemType.moonPearl;
            return showQuantity ? $"{quantity} {name}" : name;
        }

        FieldItem CreateChestFieldItem(WorldSectionLayer chestLayer, FdPoint pos, InventoryItem inventoryItem)
        {
            return new FieldItem(chestLayer.section, pos, inventoryItem, FdPoint.Zero, true);
        }

        bool IsBigChest(TileClumpInstance tileClumpInstance)
        {
            return tileClumpInstance.tileClump.name.StartsWith("ChestBig");
        }
    }

    public struct CollectFieldItemPA
    {
        public const int PickupFacingTolerance = 16;
        public const int PickupBehindLeeway = 3;

        FieldItem? fieldItem;

        public CollectFieldItemPA(Character character, ActorCollision collision)
        {
            this.fieldItem = null;
            if (collision.mine.collider.isWallCollider && collision.other.actor is FieldItem fieldItem)
            {
                this.fieldItem = fieldItem;
            }
        }

        public Fd? GetPriority(Character character)
        {
            if (fieldItem == null) return null;
            if (ShouldIgnoreRecentlyTossedFieldItem(character)) return null;
            if (!fieldItem.zComponent.HasLanded()) return null;
            if (!character.IsFacingAndCloseToPos(fieldItem.pos, PickupFacingTolerance, PickupFacingTolerance, PickupBehindLeeway) &&!IsBotStandingOnFieldItem(character, fieldItem)) return null;
            return fieldItem.pos.DistanceTo(character.pos) / 16;
        }

        static bool IsBotStandingOnFieldItem(Character character, FieldItem fieldItem)
        {
            if (!character.IsBotOrTakeover()) return false;

            FdPoint delta = character.pos.DirTo(fieldItem.pos);
            return delta.x.abs <= PotentialAction.BotFieldItemOverlapLeeway && delta.y.abs <= PotentialAction.BotFieldItemOverlapLeeway;
        }

        public void Execute(Character character)
        {
            if (fieldItem == null) return;
            if (ShouldIgnoreRecentlyTossedFieldItem(character)) return;
            character.inventory.TossToMakeRoomIfSwapping(fieldItem.inventoryItem.itemType);
            if (character.inventory.HasRoomFor(fieldItem.inventoryItem.itemType))
            {
                if (character.inventory.CollectItem(fieldItem.inventoryItem))
                {
                    fieldItem.DestroySelf();
                }
                else fieldItem.SyncQuantity();
            }
        }

        bool ShouldIgnoreRecentlyTossedFieldItem(Character character)
        {
            return fieldItem != null
                && character.IsBotOrTakeover()
                && fieldItem.IsRecentTossBotsLeave(character);
        }

        public string GetDisplayText()
        {
            if (fieldItem?.inventoryItem?.item is not Item item) return "";
            string name = GetItemName(fieldItem.world, item);
            return name == "" ? "" : "pick up " + name;
        }

        public static string GetItemName(World world, Item item)
        {
            // With a pedestal, tempered and golden swords are master sword upgrades
            if (!world.IsMasterSwordRandomized())
            {
                if (item.itemType == ItemType.sword3) return "Master Sword (Lv2)";
                if (item.itemType == ItemType.sword4) return "Master Sword (Lv3)";
            }
            return item.name;
        }

        public string GetErrorText(Character character)
        {
            if (fieldItem == null || character.inventory.HasRoomFor(fieldItem.inventoryItem.itemType) || character.inventory.GetSwapWhenFullSlot(fieldItem.inventoryItem.itemType) != -1)
            {
                return "";
            }

            if (character.inventory.IsSingleStackFull(fieldItem.inventoryItem.itemType))
            {
                return fieldItem.inventoryItem.itemType == ItemType.moonPearl ? "Moon Pearl is full" : "Heart Pieces are full";
            }
            return "Need empty slot";
        }

        public bool IsFor(FieldItem otherFieldItem)
        {
            return fieldItem == otherFieldItem;
        }

        public FieldItem? GetFieldItem()
        {
            return fieldItem;
        }
    }

    public struct BuyItemPA
    {
        ShopItem? shopItem;
        IntRect shopItemRect;

        public BuyItemPA(Character character, ActorCollision collision)
        {
            this.shopItem = null;
            shopItemRect = default;
            if (collision.mine.collider.isWallCollider && collision.other.actor is ShopItem shopItem)
            {
                this.shopItem = shopItem;
                shopItemRect = collision.other.colliderComponent.GetColliderBoundingRect();
            }
        }

        public Fd? GetPriority(Character character)
        {
            if (shopItem == null) return null;
            if (PotentialAction.GetCenteredPriority(character, shopItemRect) == null) return null;
            return shopItem.pos.DistanceTo(character.pos) / 16;
        }

        public void Execute(Character character)
        {
            if (shopItem == null) return;

            int bottleSlot = shopItem.item.itemToBecome == ItemType.emptyBottle ? character.inventory.GetFirstItemSlot(ItemType.emptyBottle) : -1;
            if (bottleSlot == -1) character.inventory.TossToMakeRoomIfSwapping(shopItem.itemType);
            var boughtItem = new InventoryItem(shopItem.itemType);
            boughtItem.bundledArrows = boughtItem.item.chestArrows;
            int startQuantity = boughtItem.quantity;
            bool collected = character.inventory.CollectItem(boughtItem, bottleSlot);
            // Only part of a stack may fit, i.e. topping off bombs, so it's paid for and the rest is tossed out like the salesman does
            if (collected || boughtItem.quantity < startQuantity)
            {
                character.rupees.DeductOverTime(shopItem.price);
                if (!collected)
                {
                    character.PlaySound("throw");
                    new FieldItem(character, shopItem.pos, boughtItem, Helpers.DirToFdVec(character.dir) * -1, true);
                }
            }
        }

        public string GetDisplayText()
        {
            if (shopItem != null)
            {
                return $"buy {shopItem.item.name} ({shopItem.price} rupees)";
            }
            return "";
        }

        public string GetErrorText(Character character)
        {
            if (character.rupees.value < shopItem?.price)
            {
                return "Not enough rupees";
            }
            else if (shopItem?.item?.itemToBecome == ItemType.emptyBottle)
            {
                if (!character.inventory.HasItem(ItemType.emptyBottle))
                {
                    return "Need empty bottle";
                }
            }
            else if (shopItem != null && !character.inventory.HasRoomFor(shopItem.itemType) && character.inventory.GetSwapWhenFullSlot(shopItem.itemType) == -1)
            {
                return "Need empty slot";
            }
            return "";
        }
    }

    public struct StartDialogPA
    {
        public Dialog? dialog;
        public TileClumpInstance? signTileClumpInstance;
        public FdPoint dialogSourcePos;
        public DialogSourceComponent? dialogSourceComponent;
        public bool isSign;
        IntRect dialogSourceRect;

        public StartDialogPA(Character character, ActorCollision actorCollision)
        {
            dialog = null;
            signTileClumpInstance = null;
            dialogSourcePos = default;
            dialogSourceComponent = null;
            isSign = false;
            dialogSourceRect = default;
            if (actorCollision.other.actor.GetComponent<DialogSourceComponent>() is DialogSourceComponent dsc)
            {
                dialog = dsc.dialog;
                dialogSourceComponent = dsc;
                dialogSourcePos = dsc.actor.pos;
                dialogSourceRect = actorCollision.other.colliderComponent.GetColliderBoundingRect();
            }
        }

        public StartDialogPA(Character character, TileCollision tileCollision)
        {
            dialog = null;
            signTileClumpInstance = null;
            dialogSourcePos = default;
            dialogSourceComponent = null;
            isSign = false;
            dialogSourceRect = default;
            if (tileCollision.other.GetTileClumpInstance(TileClumpTags.Sign) is TileClumpInstance tci && character.dir == Direction.Up)
            {
                signTileClumpInstance = tci;
                dialogSourcePos = tci.GetCenterPos();
                isSign = true;
            }
        }

        public Fd? GetPriority(Character character)
        {
            if (dialog == null && signTileClumpInstance == null) return null;
            if (dialogSourceComponent?.actor is Npc { role: NpcRole.shootingGallery } && character.section.shootingGallery?.isRunning == true) return null;
            if (dialogSourceComponent?.actor is Npc { isTalkable: false }) return null;
            if (signTileClumpInstance != null && PotentialAction.GetTileClumpPriority(character, signTileClumpInstance, botLeeway: false) == null) return null;
            if (dialogSourceComponent != null && PotentialAction.GetCenteredPriority(character, dialogSourceRect) == null) return null;
            return dialogSourcePos.DistanceTo(character.pos) / 16;
        }

        public void Execute(Character character)
        {
            Dialog? dialogToStart = dialog;
            if (dialogToStart == null)
            {
                if (signTileClumpInstance == null) return;
                dialogToStart = new Dialog(character.world.tips.GetTip(signTileClumpInstance.Value).ToArray());
            }

            character.ChangeState(new DialogState(character, dialogToStart, dialogSourceComponent));
        }

        public string GetDisplayText()
        {
            return isSign ? "read" : "talk";
        }
    }

    public struct TakePortalPA
    {
        // Anything else in reach wins, so a bot pressing for a bush, chest or pickup next to a portal doesn't warp away by mistake
        const int PriorityPenalty = 50;

        public MirrorPortal? portal;

        public TakePortalPA(Character character, ActorCollision actorCollision)
        {
            portal = actorCollision.other.actor as MirrorPortal;
        }

        public Fd? GetPriority(Character character)
        {
            if (portal == null || portal.isDestroyed) return null;
            return portal.pos.DistanceTo(character.pos) / 16 + PriorityPenalty;
        }

        public void Execute(Character character)
        {
            if (portal == null) return;
            character.ChangeState(new MagicMirrorState(character, portal));
        }

        public string GetDisplayText()
        {
            return "take portal";
        }
    }

    public struct BreakCrystalPA
    {
        CrystalDrop? crystal;

        public BreakCrystalPA(Character character, ActorCollision actorCollision)
        {
            crystal = actorCollision.other.actor as CrystalDrop;
        }

        public Fd? GetPriority(Character character)
        {
            if (crystal == null || !crystal.CanBeBroken() || character.bunnyComponent.isBunny) return null;
            return crystal.pos.DistanceTo(character.pos) / 16;
        }

        public void Execute(Character character)
        {
            if (crystal == null) return;
            character.ChangeState(new CrystalBreakState(character, crystal));
        }

        public string GetDisplayText()
        {
            return "activate Crystal";
        }

        public bool IsFor(CrystalDrop otherCrystal)
        {
            return crystal == otherCrystal;
        }
    }

    public struct PullMasterSwordPA
    {
        MasterSwordPedestal? msw;

        public PullMasterSwordPA(Character character, ActorCollision actorCollision)
        {
            this.msw = null;
            if (actorCollision.other.actor is MasterSwordPedestal msw && msw.IsInPullRange(character))
            {
                this.msw = msw;
            }
        }

        public Fd? GetPriority(Character character)
        {
            if (msw == null || msw.isPulling || msw.isPulled || character.bunnyComponent.isBunny) return null;
            return msw.pos.DistanceTo(character.pos) / 16;
        }

        public void Execute(Character character)
        {
            if (msw == null) return;
            character.ChangeState(new MasterSwordPullState(character, msw));
        }

        public string GetDisplayText()
        {
            return "claim Master Sword";
        }

        public string GetErrorText(Character character)
        {
            if (!character.inventory.HasRoomFor(ItemType.sword2))
            {
                return "Need empty slot";
            }
            return "";
        }
    }
}
