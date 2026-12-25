namespace Royale2D
{
    // End-to-end scenarios for bot field item pickup, drop and upgrade logic. See TestScenarioRunner for how to run them.
    // None of them spawn bots: the main character's bot takeover is what's tested.
    // The takeover bot is forced into CollectItemBN only (GetMasterSwordBN only for the master sword scenarios), see InventoryScenario.
    // Starting inventory slots are listed in slot order, null is an empty slot. Stackable items (i.e. heartPiece) start with a quantity of 99, except moonPearl which starts maxed at 10.
    // Each scenario checks its expected end state a few seconds after takeover turns on.
    // The storm is frozen in every scenario so it never closes in on the test areas.
    public class BotInventoryTestScenarios : TestScenarioSuite
    {
        const string StartPos = "479,46,main";
        const string MasterSwordStartPos = "29,21,woods";
        const int FieldItemGridColumns = 5;
        const int FieldItemGridSpacing = 20;
        const int FieldItemGridOffsetX = 24;
        const int FieldItemGridOffsetY = -30;
        const int DefaultAssertSeconds = 5;
        const int MasterSwordAssertSeconds = 20;

        // Max health when the current scenario started, for heart container checks
        int startMaxHealth;

        public override string name => "botinventory";

        public override List<Func<TestScenario>> GetScenarios() =>
        [
            TestBotHeartPieceFullInventory,
            TestBotHeartPiecePriority,
            TestBotHeartPieceStackAndConvert,
            TestBotReservedSlotsBlockGeneralItem,
            TestBotNoMeleeFullInventory,
            TestBotNoMeleeFullInventoryHammer,
            TestBotEvictLowestValue,
            TestBotHeartAndMeleeNeverEvicted,
            TestBotUpgradeSwordWithFreeSlots,
            TestBotUpgradeSwordSkipTier,
            TestBotUpgradeKeepsHeartPieceSlotOpen,
            TestBotUpgradeAllLines,
            TestBotUselessItems,
            TestBotDuplicateNeverTossesAnything,
            TestBotIgnoredItems,
            TestBotCollectablesWithFullInventory,
            TestBotFullInventoryMixedPile,
            TestBotLampFullMagicReplacesLowValueItem,
            TestBotLampNoMagicFullInventory,
            TestBotLampNeverTossesSword,
            TestBotMasterSwordFullInventory,
            TestBotMasterSwordUpgradeFromSword1,
            TestBotMasterSwordAlreadyHasBetterSword,
            TestBotItemInsideBigRock,
            TestBotItemsAtBigRockEdges,
            TestBotItemInOpenedSmallChest,
            TestBotChestBehindSmallRocks,
        ];

        public override void ConfigureMatch(Debug debug)
        {
            debug.quickStartType = QuickStartType.Offline;
            debug.cpuCount = 0;
            debug.autoBotTakeover = false;
            debug.botUpdatesDisabled = false;
            debug.freezeStorm = true;
            // Pathfinding runs synchronously, so a path takes the same number of world frames at any frame rate, i.e. while auto run fast forwards
            debug.singleThreadedPathfinding = true;
            debug.SetQuickStartFromCsv(StartPos);
        }

        public override void ResetWorld(TestScenarioContext ctx)
        {
            ctx.DestroyFieldItems();

            // Put the master sword back in case a previous scenario pulled it. The woods fog it cleared stays cleared
            if (ctx.world.masterSwordPedestal is MasterSwordPedestal masterSword)
            {
                masterSword.puller = null;
                masterSword.isPulled = false;
                masterSword.visible = true;
            }
            // Made a rusher directly, so it goes for the sword even if the match rolled no rushers
            ctx.world.masterSwordRushers.Clear();
            ctx.world.masterSwordRushers.Add(ctx.mainCharacter);
        }

        // What a scenario should look like once the bot has settled. Item lists are compared ignoring order, and null skips that check
        class BotInventoryExpectation
        {
            // Every item type in the character's inventory
            public ItemType[]? inventory;
            // Every field item left in the world, including ones the bot tossed
            public ItemType[]? fieldItems;
            // Item types the bot must never target with CollectItemBN, checked every frame rather than only at the end
            public ItemType[]? neverTargeted;
            // Returns a failure message, or null on success
            public Func<TestScenarioContext, string?>? extraCheck;
            public int assertSeconds = DefaultAssertSeconds;
        }

        TestScenario InventoryScenario(
            List<ItemType?> startItems,
            Action<TestScenarioContext> spawnFieldItems,
            BotInventoryExpectation expectation,
            string startPos = StartPos,
            int? startMagic = null,
            ForceBehaviorNode forceBehaviorNode = ForceBehaviorNode.CollectItem)
        {
            // Item types from neverTargeted that the bot went for at some point this run
            HashSet<ItemType> forbiddenTargetsHit = [];

            return new TestScenario(
                setup: ctx =>
                {
                    // The takeover bot only ever runs this BN, so combat, chests, storm etc. can't interfere with the result
                    ctx.debug.forceBehaviorNode = forceBehaviorNode;

                    Character chr = ctx.mainCharacter;
                    ctx.SetInventory(chr, startItems);
                    chr.health.value = chr.health.maxValue;
                    chr.magic.value = startMagic ?? chr.magic.maxValue;
                    startMaxHealth = chr.health.maxValue;
                    ctx.Teleport(chr, startPos);
                    spawnFieldItems(ctx);
                },
                check: ctx =>
                {
                    Character chr = ctx.mainCharacter;
                    if (expectation.neverTargeted != null
                        && chr.bot.behaviorNode is CollectItemBN collectItemBN
                        && collectItemBN.target is FieldItem targetedItem
                        && expectation.neverTargeted.Contains(targetedItem.inventoryItem.itemType))
                    {
                        forbiddenTargetsHit.Add(targetedItem.inventoryItem.itemType);
                    }

                    if (!ctx.timedOut) return TestScenarioStatus.Pending;
                    return TestScenarioStatus.FromFailures(GetFailures(ctx, expectation, forbiddenTargetsHit));
                },
                timeoutSeconds: expectation.assertSeconds);
        }

        // The master sword is only in the woods, away from the wide open test area, so these don't spawn field items.
        // The pull (and tossing a slot for it) is GetMasterSwordBN's job, not CollectItemBN's, so that's the BN forced here
        TestScenario MasterSwordScenario(List<ItemType?> startItems, BotInventoryExpectation expectation)
        {
            expectation.assertSeconds = MasterSwordAssertSeconds;
            return InventoryScenario(startItems, _ => { }, expectation, MasterSwordStartPos, forceBehaviorNode: ForceBehaviorNode.GetMasterSword);
        }

        static List<string> GetFailures(TestScenarioContext ctx, BotInventoryExpectation expectation, HashSet<ItemType> forbiddenTargetsHit)
        {
            List<string> failures = [];

            if (expectation.inventory != null)
            {
                AddItemTypesMismatch(failures, "inventory", expectation.inventory, GetInventoryItemTypes(ctx.mainCharacter));
            }

            if (expectation.fieldItems != null)
            {
                AddItemTypesMismatch(failures, "field items", expectation.fieldItems, GetFieldItemTypes(ctx));
            }

            if (forbiddenTargetsHit.Count > 0)
            {
                failures.Add($"targeted [{string.Join(", ", forbiddenTargetsHit.Order())}], which it should never go for");
            }

            if (expectation.extraCheck?.Invoke(ctx) is string extraFailure)
            {
                failures.Add(extraFailure);
            }

            return failures;
        }

        static void AddItemTypesMismatch(List<string> failures, string label, ItemType[] expected, List<ItemType> actual)
        {
            List<ItemType> expectedSorted = expected.Order().ToList();
            List<ItemType> actualSorted = actual.Order().ToList();
            if (!expectedSorted.SequenceEqual(actualSorted))
            {
                failures.Add($"{label} expected [{string.Join(", ", expectedSorted)}] but was [{string.Join(", ", actualSorted)}]");
            }
        }

        static List<ItemType> GetInventoryItemTypes(Character chr)
        {
            List<ItemType> itemTypes = [];
            foreach (InventoryItem? item in chr.inventory.items)
            {
                if (item != null) itemTypes.Add(item.itemType);
            }
            return itemTypes;
        }

        static List<ItemType> GetFieldItemTypes(TestScenarioContext ctx)
        {
            return ctx.GetFieldItems().Select(fieldItem => fieldItem.inventoryItem.itemType).ToList();
        }

        string? ExpectMaxHealthIncrease(Character chr, int increase)
        {
            int expected = startMaxHealth + increase;
            return chr.health.maxValue == expected ? null : $"max health expected {expected} but was {chr.health.maxValue}";
        }

        static string? ExpectInventoryContains(Character chr, bool fullInventory, params ItemType[] itemTypes)
        {
            List<ItemType> inventory = GetInventoryItemTypes(chr);
            string inventoryText = string.Join(", ", inventory.Order());
            if (fullInventory && inventory.Count != Inventory.ActiveSlotCount)
            {
                return $"inventory expected to be full but was [{inventoryText}]";
            }

            List<ItemType> missing = itemTypes.Where(itemType => !inventory.Contains(itemType)).ToList();
            return missing.Count == 0 ? null : $"inventory missing [{string.Join(", ", missing)}], was [{inventoryText}]";
        }

        static string? ExpectFieldItemCount(TestScenarioContext ctx, int count)
        {
            List<ItemType> fieldItems = GetFieldItemTypes(ctx);
            return fieldItems.Count == count ? null : $"field item count expected {count} but was {fieldItems.Count} [{string.Join(", ", fieldItems.Order())}]";
        }

        static string? ExpectMasterSwordPulled(TestScenarioContext ctx, bool pulled)
        {
            bool isPulled = ctx.world.masterSwordPedestal?.isPulled == true;
            return isPulled == pulled ? null : $"master sword isPulled expected {pulled} but was {isPulled}";
        }

        #region scenarios

        // Expect: tosses the lowest value item (shield1), then picks up the heart piece
        public TestScenario TestBotHeartPieceFullInventory()
        {
            return InventoryScenario(
                [ItemType.sword1, ItemType.bow, ItemType.redMail, ItemType.titansMitt, ItemType.shield1],
                ctx => SpawnFieldItemGrid(ctx, ItemType.heartPiece),
                new()
                {
                    inventory = [ItemType.sword1, ItemType.bow, ItemType.redMail, ItemType.titansMitt, ItemType.heartPiece],
                    fieldItems = [ItemType.shield1],
                });
        }

        // Expect: heart piece first (reserved slot bonus), then sword3 (kept alongside sword1, with room to spare), then bow and redMail into free slots
        public TestScenario TestBotHeartPiecePriority()
        {
            return InventoryScenario(
                [ItemType.sword1, null, null, null, null],
                ctx => SpawnFieldItemGrid(ctx, ItemType.bow, ItemType.redMail, ItemType.sword3, ItemType.heartPiece),
                new()
                {
                    inventory = [ItemType.heartPiece, ItemType.sword1, ItemType.sword3, ItemType.bow, ItemType.redMail],
                    fieldItems = [],
                });
        }

        // Expect: first piece takes the free slot, the next 3 stack with no tosses, the 4th converts to a heart container that takes the pieces' slot
        public TestScenario TestBotHeartPieceStackAndConvert()
        {
            return InventoryScenario(
                [ItemType.sword1, ItemType.bow, ItemType.redMail, ItemType.titansMitt, null],
                ctx => SpawnFieldItemGrid(ctx, ItemType.heartPiece, ItemType.heartPiece, ItemType.heartPiece, ItemType.heartPiece),
                new()
                {
                    inventory = [ItemType.sword1, ItemType.bow, ItemType.redMail, ItemType.titansMitt, ItemType.heartContainer],
                    fieldItems = [],
                    extraCheck = ctx => ExpectMaxHealthIncrease(ctx.mainCharacter, 4),
                });
        }

        // Expect: sword1 first (fills the melee reservation, so it takes the free slot), but not the lamp (30 at full magic): it needs its own slot
        // plus one kept open for the unfilled heart slot, so two tosses, and only shield1 (20) can go, since titansMitt is the last glove. flippers
        // (ignored) is never picked up
        public TestScenario TestBotReservedSlotsBlockGeneralItem()
        {
            return InventoryScenario(
                [ItemType.bow, ItemType.redMail, ItemType.titansMitt, ItemType.shield1, null],
                ctx => SpawnFieldItemGrid(ctx, ItemType.sword1, ItemType.lamp, ItemType.flippers),
                new()
                {
                    inventory = [ItemType.bow, ItemType.redMail, ItemType.titansMitt, ItemType.shield1, ItemType.sword1],
                    fieldItems = [ItemType.lamp, ItemType.flippers],
                });
        }

        // Expect: no melee weapon and a full inventory, so the lowest value item (shield1) is tossed to make room for sword1 even though it's low value
        public TestScenario TestBotNoMeleeFullInventory()
        {
            return InventoryScenario(
                [ItemType.bow, ItemType.redMail, ItemType.titansMitt, ItemType.shield1, ItemType.heartPiece],
                ctx => SpawnFieldItemGrid(ctx, ItemType.sword1),
                new()
                {
                    inventory = [ItemType.bow, ItemType.redMail, ItemType.titansMitt, ItemType.sword1, ItemType.heartPiece],
                    fieldItems = [ItemType.shield1],
                });
        }

        // Expect: same as above but the hammer counts as the melee weapon
        public TestScenario TestBotNoMeleeFullInventoryHammer()
        {
            return InventoryScenario(
                [ItemType.bow, ItemType.redMail, ItemType.titansMitt, ItemType.shield1, ItemType.heartPiece],
                ctx => SpawnFieldItemGrid(ctx, ItemType.hammer),
                new()
                {
                    inventory = [ItemType.bow, ItemType.redMail, ItemType.titansMitt, ItemType.hammer, ItemType.heartPiece],
                    fieldItems = [ItemType.shield1],
                });
        }

        // Expect: shield1 (20, lowest value evictable) is tossed for the lamp (30 at full magic). flippers (ignored) is never picked up. The heart piece slot and sword2 are never tossed
        public TestScenario TestBotEvictLowestValue()
        {
            return InventoryScenario(
                [ItemType.sword2, ItemType.heartPiece, ItemType.bow, ItemType.redMail, ItemType.shield1],
                ctx => SpawnFieldItemGrid(ctx, ItemType.lamp, ItemType.flippers),
                new()
                {
                    inventory = [ItemType.sword2, ItemType.heartPiece, ItemType.bow, ItemType.redMail, ItemType.lamp],
                    fieldItems = [ItemType.shield1, ItemType.flippers],
                });
        }

        // Expect: shield3 (40) is tossed for the bow, not sword1 (25, lowest value overall but the last melee weapon) and not the heart piece slot.
        // Both fillers are redMail (50) since it's the only valued item above shield3 that isn't in the bow's line
        public TestScenario TestBotHeartAndMeleeNeverEvicted()
        {
            return InventoryScenario(
                [ItemType.heartPiece, ItemType.sword1, ItemType.redMail, ItemType.redMail, ItemType.shield3],
                ctx => SpawnFieldItemGrid(ctx, ItemType.bow),
                new()
                {
                    inventory = [ItemType.heartPiece, ItemType.sword1, ItemType.redMail, ItemType.redMail, ItemType.bow],
                    fieldItems = [ItemType.shield3],
                });
        }

        // Expect: sword2 is kept alongside sword1, since there are free slots
        public TestScenario TestBotUpgradeSwordWithFreeSlots()
        {
            return InventoryScenario(
                [ItemType.sword1, ItemType.bow, null, null, null],
                ctx => SpawnFieldItemGrid(ctx, ItemType.sword2),
                new()
                {
                    inventory = [ItemType.sword1, ItemType.sword2, ItemType.bow],
                    fieldItems = [],
                });
        }

        // Expect: sword3 is kept alongside sword1, skipping a tier
        public TestScenario TestBotUpgradeSwordSkipTier()
        {
            return InventoryScenario(
                [ItemType.sword1, null, null, null, null],
                ctx => SpawnFieldItemGrid(ctx, ItemType.sword3),
                new()
                {
                    inventory = [ItemType.sword1, ItemType.sword3],
                    fieldItems = [],
                });
        }

        // Expect: sword1 is tossed for sword2, since keeping both would take the last free slot, which is held for the heart piece
        public TestScenario TestBotUpgradeKeepsHeartPieceSlotOpen()
        {
            return InventoryScenario(
                [ItemType.sword1, ItemType.bow, ItemType.redMail, ItemType.titansMitt, null],
                ctx => SpawnFieldItemGrid(ctx, ItemType.sword2),
                new()
                {
                    inventory = [ItemType.sword2, ItemType.bow, ItemType.redMail, ItemType.titansMitt],
                    fieldItems = [ItemType.sword1],
                });
        }

        // Expect: shield1, blueMail, bow and powerGlove are each tossed for their upgrade
        public TestScenario TestBotUpgradeAllLines()
        {
            return InventoryScenario(
                [ItemType.shield1, ItemType.blueMail, ItemType.bow, ItemType.powerGlove, null],
                ctx => SpawnFieldItemGrid(ctx, ItemType.shield3, ItemType.redMail, ItemType.silverBow, ItemType.titansMitt),
                new()
                {
                    inventory = [ItemType.shield3, ItemType.redMail, ItemType.silverBow, ItemType.titansMitt],
                    fieldItems = [ItemType.shield1, ItemType.blueMail, ItemType.bow, ItemType.powerGlove],
                });
        }

        // Expect: nothing is picked up. Everything here is a duplicate or a lower tier, and the only free slot is reserved for the heart piece
        public TestScenario TestBotUselessItems()
        {
            return InventoryScenario(
                [ItemType.sword3, ItemType.bow, ItemType.shield2, ItemType.blueMail, null],
                ctx => SpawnFieldItemGrid(ctx, ItemType.sword1, ItemType.sword2, ItemType.bow, ItemType.shield1, ItemType.blueMail),
                new()
                {
                    inventory = [ItemType.sword3, ItemType.bow, ItemType.shield2, ItemType.blueMail],
                    fieldItems = [ItemType.sword1, ItemType.sword2, ItemType.bow, ItemType.shield1, ItemType.blueMail],
                });
        }

        // Expect: nothing is tossed. The inventory is full, and a copy is never worth tossing anything for.
        public TestScenario TestBotDuplicateNeverTossesAnything()
        {
            return InventoryScenario(
                [ItemType.sword2, ItemType.heartPiece, ItemType.bow, ItemType.hammer, ItemType.flippers],
                ctx => SpawnFieldItemGrid(ctx, ItemType.bow, ItemType.hammer, ItemType.sword1),
                new()
                {
                    inventory = [ItemType.sword2, ItemType.heartPiece, ItemType.bow, ItemType.hammer, ItemType.flippers],
                    fieldItems = [ItemType.bow, ItemType.hammer, ItemType.sword1],
                });
        }

        // Expect: only redMail (control item) is picked up, and the items bots ignore are left alone.
        // Uses the pendants as stand-ins, since they're unlikely to ever be used by bots. Which other items bots ignore changes too often to pin down here
        public TestScenario TestBotIgnoredItems()
        {
            ItemType[] ignoredItems = [ItemType.bluePendant, ItemType.redPendant];
            return InventoryScenario(
                [null, null, null, null, null],
                ctx => SpawnFieldItemGrid(ctx, [ItemType.redMail, .. ignoredItems]),
                new()
                {
                    inventory = [ItemType.redMail],
                    fieldItems = ignoredItems,
                });
        }

        // Expect: everything is collected with no tosses, even though the inventory is full
        public TestScenario TestBotCollectablesWithFullInventory()
        {
            return InventoryScenario(
                [ItemType.sword1, ItemType.bow, ItemType.firerod, ItemType.hookshot, ItemType.shield1],
                ctx => SpawnFieldItemGrid(ctx,
                    ItemType.arrows10, ItemType.arrows30,
                    ItemType.greenRupee, ItemType.blueRupee, ItemType.redRupee,
                    ItemType.rupees20, ItemType.rupees50, ItemType.rupees100, ItemType.rupees300),
                new()
                {
                    inventory = [ItemType.sword1, ItemType.bow, ItemType.firerod, ItemType.hookshot, ItemType.shield1],
                    fieldItems = [],
                    // 10 items to walk to, and the cheapest rupees are always targeted last
                    assertSeconds = 10,
                });
        }

        // Expect: settles into a good inventory (sword2, a heart piece, best of the rest) with no toss and re-pickup loops
        // The assertion only pins down sword2, the heart piece and silverBow (the most valuable non-reserved item), and that the inventory is full
        public TestScenario TestBotFullInventoryMixedPile()
        {
            return InventoryScenario(
                [ItemType.sword1, ItemType.hookshot, ItemType.moonPearl, ItemType.flippers, ItemType.shield1],
                ctx => SpawnFieldItemGrid(ctx,
                    ItemType.sword2, ItemType.bow, ItemType.silverBow, ItemType.firerod, ItemType.icerod,
                    ItemType.hammer, ItemType.shield2, ItemType.blueMail, ItemType.heartPiece, ItemType.pegasusBoots),
                new()
                {
                    extraCheck = ctx => ExpectInventoryContains(ctx.mainCharacter, fullInventory: true, ItemType.sword2, ItemType.heartPiece, ItemType.silverBow),
                    // 5 toss and pickup swaps at about a second each
                    assertSeconds = 10,
                });
        }

        // Expect: with full magic the lamp is worth 30, so shield1 (20) is tossed for it
        public TestScenario TestBotLampFullMagicReplacesLowValueItem()
        {
            return InventoryScenario(
                [ItemType.sword2, ItemType.heartPiece, ItemType.shield1, ItemType.redMail, ItemType.silverBow],
                ctx => SpawnFieldItemGrid(ctx, ItemType.lamp),
                new()
                {
                    inventory = [ItemType.sword2, ItemType.heartPiece, ItemType.lamp, ItemType.redMail, ItemType.silverBow],
                    fieldItems = [ItemType.shield1],
                });
        }

        // Expect: with no magic the lamp is worth nothing, so nothing is tossed for it and it isn't picked up
        public TestScenario TestBotLampNoMagicFullInventory()
        {
            return InventoryScenario(
                [ItemType.sword2, ItemType.heartPiece, ItemType.moonPearl, ItemType.flippers, ItemType.pegasusBoots],
                ctx => SpawnFieldItemGrid(ctx, ItemType.lamp),
                new()
                {
                    inventory = [ItemType.sword2, ItemType.heartPiece, ItemType.moonPearl, ItemType.flippers, ItemType.pegasusBoots],
                    fieldItems = [ItemType.lamp],
                },
                startMagic: 0);
        }

        // Expect: the lamp isn't picked up. The only items it could replace are sword1 (25, not the last melee weapon since the hammer is held) and worth-more items
        public TestScenario TestBotLampNeverTossesSword()
        {
            return InventoryScenario(
                [ItemType.sword1, ItemType.hammer, ItemType.bow, ItemType.heartPiece, ItemType.shield3],
                ctx => SpawnFieldItemGrid(ctx, ItemType.lamp),
                new()
                {
                    inventory = [ItemType.sword1, ItemType.hammer, ItemType.bow, ItemType.heartPiece, ItemType.shield3],
                    fieldItems = [ItemType.lamp],
                });
        }

        // Expect: shield1 (lowest value evictable) is tossed, then the master sword is pulled
        public TestScenario TestBotMasterSwordFullInventory()
        {
            return MasterSwordScenario(
                [ItemType.bow, ItemType.redMail, ItemType.titansMitt, ItemType.shield1, ItemType.heartPiece],
                new()
                {
                    inventory = [ItemType.bow, ItemType.redMail, ItemType.titansMitt, ItemType.sword2, ItemType.heartPiece],
                    fieldItems = [ItemType.shield1],
                    extraCheck = ctx => ExpectMasterSwordPulled(ctx, true),
                });
        }

        // Expect: the master sword is pulled and kept alongside sword1, since there are free slots
        public TestScenario TestBotMasterSwordUpgradeFromSword1()
        {
            return MasterSwordScenario(
                [ItemType.sword1, ItemType.bow, null, null, null],
                new()
                {
                    inventory = [ItemType.sword1, ItemType.sword2, ItemType.bow],
                    fieldItems = [],
                    extraCheck = ctx => ExpectMasterSwordPulled(ctx, true),
                });
        }

        // Expect: the bot doesn't go for the master sword at all, since it can't collect it
        public TestScenario TestBotMasterSwordAlreadyHasBetterSword()
        {
            return MasterSwordScenario(
                [ItemType.sword3, ItemType.bow, null, null, null],
                new()
                {
                    inventory = [ItemType.sword3, ItemType.bow],
                    fieldItems = [],
                    extraCheck = ctx => ExpectMasterSwordPulled(ctx, false),
                });
        }

        // Expect: silverBow sits in the middle of a big rock (RockGrayBig, 4x4 tiles) with no walkable spot close enough to pick it up from,
        // so the bot never goes for it, even though it's the most valuable item around. The bot has no titansMitt, so it can't lift the rock.
        // redMail is a reachable control item, to show the bot is collecting at all
        public TestScenario TestBotItemInsideBigRock()
        {
            return InventoryScenario(
                [ItemType.sword1, null, null, null, null],
                ctx =>
                {
                    SpawnItemInBigRock(ctx, ItemType.silverBow, BigRockSize / 2, BigRockSize / 2);
                    SpawnFieldItemGrid(ctx, ItemType.redMail);
                },
                new()
                {
                    inventory = [ItemType.sword1, ItemType.redMail],
                    fieldItems = [ItemType.silverBow],
                    neverTargeted = [ItemType.silverBow],
                });
        }

        // TWEAK: how far from a big rock's center an item can be while the bot can still stand next to the rock and pick it up
        const int BigRockEdgeItemOffsetFromCenter = 5;

        // One big rock per direction, each with a different item nudged BigRockEdgeItemOffsetFromCenter pixels from its center toward that side
        // (diagonals nudge on both axes). Items are collectables, since 8 slot items wouldn't fit in the inventory
        static readonly (string name, int dx, int dy, ItemType itemType)[] bigRockEdgeCases =
        [
            ("up", 0, -1, ItemType.greenRupee),
            ("down", 0, 1, ItemType.blueRupee),
            ("left", -1, 0, ItemType.redRupee),
            ("right", 1, 0, ItemType.arrows10),
            ("up left", -1, -1, ItemType.rupees20),
            ("up right", 1, -1, ItemType.rupees50),
            ("down left", -1, 1, ItemType.rupees100),
            ("down right", 1, 1, ItemType.rupees300),
        ];

        // Expect: every item is picked up. Each sits inside a big rock, but close enough to an edge that the bot can stand next to the rock and reach it.
        // Rocks are 2 rows of 4 with the character in the open corridor between the rows, all within the bot's screen sized pickup scan area
        public TestScenario TestBotItemsAtBigRockEdges()
        {
            return InventoryScenario(
                [ItemType.sword1, null, null, null, null],
                ctx =>
                {
                    FdPoint charPos = ctx.mainCharacter.pos;
                    int charI = charPos.y.intVal / 8;
                    int charJ = charPos.x.intVal / 8;
                    for (int n = 0; n < bigRockEdgeCases.Length; n++)
                    {
                        (_, int dx, int dy, ItemType itemType) = bigRockEdgeCases[n];
                        // 3 open tiles between neighboring rocks, and a 5 tile corridor between the rows
                        int rockI = n < 4 ? charI - 6 : charI + 3;
                        int rockJ = charJ - 14 + ((n % 4) * 7);
                        int offset = BigRockEdgeItemOffsetFromCenter;
                        PlaceBigRockWithItem(ctx, rockI, rockJ, itemType, (BigRockSize / 2) + (dx * offset), (BigRockSize / 2) + (dy * offset));
                    }
                },
                new()
                {
                    inventory = [ItemType.sword1],
                    fieldItems = [],
                    extraCheck = ctx =>
                    {
                        List<ItemType> leftBehind = GetFieldItemTypes(ctx);
                        List<string> directions = bigRockEdgeCases.Where(c => leftBehind.Contains(c.itemType)).Select(c => c.name).ToList();
                        return directions.Count == 0 ? null : $"not picked up from the [{string.Join(", ", directions)}] edge";
                    },
                    assertSeconds = 15,
                });
        }

        // Expect: a heart piece in the middle of an opened small chest, placed the way a chest drops its item when opened with a full inventory, is
        // picked up. The inventory is full, like it would be then, so shield1 (lowest value) is tossed to make room
        public TestScenario TestBotItemInOpenedSmallChest()
        {
            return InventoryScenario(
                [ItemType.sword1, ItemType.bow, ItemType.redMail, ItemType.titansMitt, ItemType.shield1],
                ctx =>
                {
                    FdPoint charPos = ctx.mainCharacter.pos;
                    PlaceOpenedSmallChestWithItem(ctx, (charPos.y.intVal / 8) - 1, (charPos.x.intVal / 8) + 4, ItemType.heartPiece);
                },
                new()
                {
                    inventory = [ItemType.sword1, ItemType.bow, ItemType.redMail, ItemType.titansMitt, ItemType.heartPiece],
                    fieldItems = [ItemType.shield1],
                });
        }

        // The lightworld chest at main 168,118 with small gray rocks left of it and below it, where a bot stood pushing into the rocks instead
        // of lifting them (bot stuck run seed 3003, CPU 34). Placed fresh each run, since lifted rocks and the opened chest would otherwise stay
        const int RockChestI = 168;
        const int RockChestJ = 118;

        // Expect: with a power glove, the bot lifts the rocks in its way and opens the chest (ChestBN forced). The net, which bots ignore,
        // lie against the first rock: picking an item up outranks lifting, so the bot has to pick them up to get the lift
        public TestScenario TestBotChestBehindSmallRocks()
        {
            return InventoryScenario(
                [ItemType.sword1, ItemType.powerGlove, null, null, null],
                ctx =>
                {
                    WorldSection section = ctx.mainCharacter.section;
                    ctx.PlaceTileClump(section, "ChestSmall", RockChestI, RockChestJ);
                    ctx.PlaceTileClump(section, "RockGraySmall", RockChestI, RockChestJ - 2);
                    ctx.PlaceTileClump(section, "RockGraySmall", RockChestI + 2, RockChestJ - 2);
                    ctx.PlaceTileClump(section, "RockGraySmall", RockChestI + 2, RockChestJ);
                    new FieldItem(section, new FdPoint(((RockChestJ - 2) * 8) - 3, (RockChestI + 3) * 8), new InventoryItem(ItemType.net), FdPoint.Zero, false);
                },
                new()
                {
                    extraCheck = ctx =>
                    {
                        // By name, since the bot moves on to other chests, possibly in other sections, once this one's open
                        WorldSectionLayer layer = ctx.world.sections.First(section => section.name == "main").baseLayer;
                        string? name = layer.GetTileClumpInstance(new GridCoords(RockChestI, RockChestJ))?.tileClump.name;
                        return name == "ChestSmallOpen" ? null : $"chest not opened (clump at the chest is {name ?? "none"})";
                    },
                    assertSeconds = 15,
                },
                startPos: $"{RockChestI + 2},{RockChestJ - 5},main",
                forceBehaviorNode: ForceBehaviorNode.Chest);
        }

        #endregion

        // Places an opened small chest with its top left tile at chestI, chestJ, and drops an item into it the same way opening a chest with a full
        // inventory does (see the chest PotentialAction): at the chest's center, launched up so it lands in place
        static void PlaceOpenedSmallChestWithItem(TestScenarioContext ctx, int chestI, int chestJ, ItemType itemType)
        {
            const string OpenedSmallChestClumpName = "ChestSmallOpen";
            WorldSection section = ctx.mainCharacter.section;
            ctx.PlaceTileClump(section, OpenedSmallChestClumpName, chestI, chestJ);
            TileClumpInstance chest = new(section.baseLayer.tileClumps[OpenedSmallChestClumpName], chestI, chestJ);
            new FieldItem(section, chest.GetCenterPos(), new InventoryItem(itemType), FdPoint.Zero, true);
        }

        const string BigRockClumpName = "RockGrayBig";
        const int BigRockSize = 32;

        // Places a big rock left of the character, clear of the field item grid on its right and the path to it, and an item at the given
        // pixel offset from the rock's top left corner
        static void SpawnItemInBigRock(TestScenarioContext ctx, ItemType itemType, int itemOffsetX, int itemOffsetY)
        {
            FdPoint charPos = ctx.mainCharacter.pos;
            int rockI = (charPos.y.intVal / 8) - 2;
            int rockJ = (charPos.x.intVal / 8) - 8;
            PlaceBigRockWithItem(ctx, rockI, rockJ, itemType, itemOffsetX, itemOffsetY);
        }

        // Places a big rock with its top left tile at rockI, rockJ, and an item at the given pixel offset from the rock's top left corner
        static void PlaceBigRockWithItem(TestScenarioContext ctx, int rockI, int rockJ, ItemType itemType, int itemOffsetX, int itemOffsetY)
        {
            WorldSection section = ctx.mainCharacter.section;
            ctx.PlaceTileClump(section, BigRockClumpName, rockI, rockJ);
            new FieldItem(section, new FdPoint((rockJ * 8) + itemOffsetX, (rockI * 8) + itemOffsetY), new InventoryItem(itemType), FdPoint.Zero, false);
        }

        // Lays items out in rows to the right of the character, in the order given and inside the bot's pickup scan area
        static void SpawnFieldItemGrid(TestScenarioContext ctx, params ItemType[] itemTypes)
        {
            Character chr = ctx.mainCharacter;
            for (int i = 0; i < itemTypes.Length; i++)
            {
                int column = i % FieldItemGridColumns;
                int row = i / FieldItemGridColumns;
                FdPoint itemPos = chr.pos.AddXY(
                    FieldItemGridOffsetX + (column * FieldItemGridSpacing),
                    FieldItemGridOffsetY + (row * FieldItemGridSpacing));
                new FieldItem(chr.section, itemPos, new InventoryItem(itemTypes[i]), FdPoint.Zero, false);
            }
        }
    }
}
