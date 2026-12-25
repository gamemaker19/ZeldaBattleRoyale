using Shared;

namespace Royale2D
{
    public class Inventory
    {
        public const string ItemBreakSound = "shatter";
        const int ItemBreakAlertFrames = 5 * 60;
        public const int MoonPearlFramesPerQuantity = 60;
        public const int MoonPearlModeMaxQuantity = 99;
        const int HeartPiecesPerContainer = 4;
        // The slots you can select. The passive slot sits after them in items, so anything that goes over every held item still sees it
        public const int ActiveSlotCount = 5;
        public const int PassiveSlotIndex = ActiveSlotCount;

        // HasItem() below is read from ThreadedBotWorkScheduler's worker thread (via AI pathfinding callbacks) while
        // this list can be concurrently mutated on the main thread. That's currently safe only because every
        // mutation is an indexer reassignment (items[i] = x), which can't tear (InventoryItem is a class), and
        // HasItem() walks it by index. It must not use foreach: even items[i] = x bumps List<T>'s version, which
        // makes a running enumerator throw InvalidOperationException on the worker. If a future change ever calls
        // Add/Remove/Insert/Clear on this list (e.g. a new ability granting an extra inventory slot), that
        // assumption breaks too. Don't add structural mutations here without also addressing that.
        public List<InventoryItem?> items = [null, null, null, null, null, null];
        public int selectedItemIndex;
        public bool hasPassiveSlot;
        public int? passiveSlotUnlockFrameNum;
        bool claimedTriforceHeal;
        bool triforceBoostsActive;
        int triforceHealthBoost;
        public const int HeartContainerHealth = 4;
        // The max health held heart containers add, up to the max hearts cap
        int heartContainerHealth;
        int peakHeartContainerHealth;
        public Character character;
        public int itemGetTime;
        public int itemGetSpriteIndex;
        // The held item the item get anim is for, so it stops once that item leaves the inventory. Null for immediate items
        InventoryItem? itemGetItem;
        // Storm frames toward the next moon pearl quantity spent, shared across pearls
        public int moonPearlFrames;
        int moonPearlProtectedFrameNum = -1;
        int? lastMoonPearlWarningFrameNum;
        const int MoonPearlWarningCooldownFrames = 15 * 60;
        // At the first, the pearl warns once and shows over its holder's head. At the second, it warns again and beeps like low health
        public const int MoonPearlLowSeconds = 30;
        public const int MoonPearlCriticalSeconds = 10;

        public bool isMoonPearlProtecting => moonPearlProtectedFrameNum == character.world.frameNum;

        public InventoryItem? selectedItem => items[selectedItemIndex];
        public InventoryItem? passiveItem => items[PassiveSlotIndex];

        public Inventory(Character character)
        {
            this.character = character;
            hasPassiveSlot = character.world.match.settings.gameModeSettings.spawnWithPassiveSlot;
            if (Debug.main != null)
            {
                items = Debug.main.GetDebugItems();
                hasPassiveSlot |= Debug.main.passiveItemSlot || passiveItem != null;
            }
        }

        public void Update()
        {
            TryRevertTriforceBoosts();
            SyncHeartContainerHealth();

            if (itemGetTime > 0)
            {
                itemGetTime++;
                if (itemGetTime > 60 || character.charState is DeathState || (itemGetItem != null && !items.Contains(itemGetItem)))
                {
                    StopItemGet();
                }
            }

            if (character.input.TryGetPressedSwapItemSlots(out int swapSlotA, out int swapSlotB))
            {
                TrySwapSlots(swapSlotA, swapSlotB);
                return;
            }

            if (TrySelectItemFromInput())
            {
                return;
            }

            if (character.input.IsPressed(Control.ItemLeft))
            {
                Helpers.DecCycle(ref selectedItemIndex, ActiveSlotCount);
            }
            else if (character.input.IsPressed(Control.ItemRight))
            {
                Helpers.IncCycle(ref selectedItemIndex, ActiveSlotCount);
            }
        }

        // Why these two slots can't be swapped, or null if they can. The inventory menu checks it too, to explain a refused swap
        public string? GetSwapSlotsError(int slotA, int slotB)
        {
            if (slotA == slotB || slotA < 0 || slotB < 0 || slotA > PassiveSlotIndex || slotB > PassiveSlotIndex) return "Can't swap those slots";
            if (slotA != PassiveSlotIndex && slotB != PassiveSlotIndex) return null;

            if (!hasPassiveSlot) return "No extra slot";
            return null;
        }

        // The selected item stays selected when it moves to another active slot
        void TrySwapSlots(int slotA, int slotB)
        {
            if (GetSwapSlotsError(slotA, slotB) != null) return;

            // Two indexer writes, so a bot pathfinding worker reading this list (see items) can briefly see the item in both slots or neither.
            // Only humans swap, from the inventory menu, so that's only a bot taken over character, and at worst one query sees it half done
            (items[slotA], items[slotB]) = (items[slotB], items[slotA]);
            if (selectedItemIndex == slotA && slotB < ActiveSlotCount) selectedItemIndex = slotB;
            else if (selectedItemIndex == slotB && slotA < ActiveSlotCount) selectedItemIndex = slotA;
        }

        bool TrySelectItemFromInput()
        {
            if (character.input.IsPressed(Control.SelectItem1)) return TrySelectItemIndex(0);
            if (character.input.IsPressed(Control.SelectItem2)) return TrySelectItemIndex(1);
            if (character.input.IsPressed(Control.SelectItem3)) return TrySelectItemIndex(2);
            if (character.input.IsPressed(Control.SelectItem4)) return TrySelectItemIndex(3);
            if (character.input.IsPressed(Control.SelectItem5)) return TrySelectItemIndex(4);
            return false;
        }

        bool TrySelectItemIndex(int itemIndex)
        {
            if (itemIndex >= ActiveSlotCount)
            {
                return false;
            }

            selectedItemIndex = itemIndex;
            return true;
        }

        public void Render(Drawer drawer)
        {
            if (itemGetTime > 0)
            {
                float offsetY = itemGetTime > 30 ? 0.5f : (itemGetTime / 60f);
                FdPoint charPos = character.GetRenderPos();
                Assets.GetSprite("field_item").Render(drawer, charPos.x.floatVal, charPos.y.floatVal - 5 - offsetY * 24, itemGetSpriteIndex, ZIndex.UIGlobal);
            }
        }

        public bool CollectItem(InventoryItem inventoryItem, int overwriteSlot = -1)
        {
            if (IsSingleStackFull(inventoryItem.itemType)) return false;
            if (TryAbsorbMoonPearl(inventoryItem))
            {
                return inventoryItem.quantity == 0;
            }

            bool collected = false;
            bool alreadyAnimed = false;
            if (inventoryItem.item.usesQuantity)
            {
                // Without a free slot for the heart container, pieces only stack up to the 4 that combine, so it takes their slot and
                // the rest stay on the ground
                bool isHeartPiece = inventoryItem.itemType == ItemType.heartPiece;
                int stackLimit = isHeartPiece && GetCollectSlot(ItemType.heartContainer) == -1 ? HeartPiecesPerContainer : int.MaxValue;
                int firstIndex = -1;
                for (int i = 0; i < items.Count; i++)
                {
                    InventoryItem? item = items[i];
                    if (item != null && item.item == inventoryItem.item && !IsMaxed(item))
                    {
                        int loop = 0;
                        while (!IsMaxed(item) && item.quantity < stackLimit && inventoryItem.quantity > 0)
                        {
                            loop++; if (loop > 10000) { throw new Exception("INFINITE LOOP IN CHARACTER COLLECT"); }
                            if (firstIndex == -1) firstIndex = i;
                            item.quantity++;
                            inventoryItem.quantity--;
                        }
                    }
                }

                InventoryItem? firstIndexItem = items.SafeGet(firstIndex);
                collected = inventoryItem.quantity == 0;
                if (isHeartPiece && firstIndexItem != null && firstIndexItem.quantity >= HeartPiecesPerContainer && !AreHeartPiecesCapped())
                {
                    firstIndexItem.quantity -= HeartPiecesPerContainer;
                    if (firstIndexItem.quantity == 0) items[firstIndex] = null;

                    var heartContainer = new InventoryItem(ItemType.heartContainer);
                    // Assembling one always heals a heart, so it's done here instead of by the container's own peak check
                    peakHeartContainerHealth = Math.Max(peakHeartContainerHealth, GetHeartContainerHealth(CountHeartContainers() + 1));
                    AddItem(heartContainer, ClaimCollectSlot(ItemType.heartContainer));
                    character.health.AddOverTime(HeartContainerHealth);
                    StartItemGet(heartContainer, heartContainer);
                    alreadyAnimed = true;
                }
                else if (firstIndex != -1)
                {
                    StartItemGet(inventoryItem, items[firstIndex]);
                    alreadyAnimed = true;
                }

            }

            // What didn't fit on a single stack item's only stack stays where it was
            if (IsSingleStack(inventoryItem.itemType) && GetFirstItemSlot(inventoryItem.itemType) != -1) return collected;

            // Only claimed when it'll be placed there, since claiming can move a passive item to make room
            bool placesInSlot = overwriteSlot < 0 && !inventoryItem.item.immediate && !collected;
            int slot = placesInSlot ? ClaimCollectSlot(inventoryItem.itemType) : GetCollectSlot(inventoryItem.itemType);
            if (overwriteSlot >= 0)
            {
                slot = overwriteSlot;
                items[slot] = null;
            }
            if (slot == -1 && !inventoryItem.item.immediate)
            {
                return collected;
            }

            if (inventoryItem.item.immediate || items[slot] == null)
            {
                if (!alreadyAnimed)
                {
                    AddItem(inventoryItem, slot);
                    StartItemGet(inventoryItem, inventoryItem.item.immediate ? null : inventoryItem);
                    collected = true;
                }
                // What didn't fit in the topped up stack, i.e. 7 of 10 bombs onto 7/10 with a free slot. Topping it up already animated
                else if (!collected && !inventoryItem.item.immediate && inventoryItem.quantity > 0)
                {
                    AddItem(inventoryItem, slot);
                    collected = true;
                }
            }

            return collected;
        }

        public bool HasGlove()
        {
            return HasItem(ItemType.powerGlove) || HasItem(ItemType.titansMitt);
        }

        public int GloveLevel()
        {
            if (HasItem(ItemType.titansMitt)) return 2;
            if (HasItem(ItemType.powerGlove)) return 1;
            return 0;
        }

        public bool CanCollectWithoutEmptySlot(InventoryItem inventoryItem)
        {
            return CanCollectWithoutEmptySlot(inventoryItem.itemType);
        }

        public bool CanCollectWithoutEmptySlot(ItemType itemType)
        {
            return Items.items[itemType].immediate
                || (itemType == ItemType.moonPearl && GetFirstItemSlot(ItemType.moonPearl) != -1 && !IsSingleStackFull(itemType))
                || CanStackExistingItem(itemType);
        }

        // A full (or nearly full, see MoonPearlPickupMaxHeld) held pearl, or a full heart piece stack, can't take another, which stays on the ground instead of being wasted.
        // Neither goes in a second slot
        public bool IsSingleStackFull(ItemType itemType)
        {
            if (!IsSingleStack(itemType)) return false;
            int slot = GetFirstItemSlot(itemType);
            if (slot == -1) return false;
            if (itemType == ItemType.moonPearl && items[slot]!.quantity >= PlaytestFlags.MoonPearlPickupMaxHeld) return true;
            return IsMaxed(items[slot]!);
        }

        bool IsSingleStack(ItemType itemType)
        {
            return itemType == ItemType.moonPearl || (itemType == ItemType.heartPiece && AreHeartPiecesCapped());
        }

        // With heart containers switched off, heart pieces never combine into one, and stack only up to the 4 that would have
        bool AreHeartPiecesCapped()
        {
            return IsSwitchedOff(ItemType.heartContainer);
        }

        public void UnlockPassiveSlot()
        {
            hasPassiveSlot = true;
            passiveSlotUnlockFrameNum = character.world.frameNum;
        }

        public bool IsPassiveSlotOpenFor(ItemType itemType)
        {
            return hasPassiveSlot && passiveItem == null && Items.items[itemType].isPassive;
        }

        // Collecting a moon pearl while holding one tops the held one up to its max, so pearls can't be hoarded in extra slots. The rest
        // is discarded, or with MoonPearlPickupsNeedRoom left in the collected pearl
        bool TryAbsorbMoonPearl(InventoryItem inventoryItem)
        {
            if (inventoryItem.itemType != ItemType.moonPearl) return false;
            int slot = GetFirstItemSlot(ItemType.moonPearl);
            if (slot == -1) return false;

            InventoryItem heldPearl = items[slot]!;
            int taken = Math.Clamp(GetMaxQuantity(ItemType.moonPearl) - heldPearl.quantity, 0, inventoryItem.quantity);
            heldPearl.quantity += taken;
            inventoryItem.quantity = PlaytestFlags.MoonPearlPickupsNeedRoom ? inventoryItem.quantity - taken : 0;
            StartItemGet(inventoryItem, heldPearl);
            return true;
        }

        void StartItemGet(InventoryItem collectedItem, InventoryItem? heldItem)
        {
            itemGetSpriteIndex = collectedItem.item.spriteIndex;
            itemGetTime = 1;
            itemGetItem = heldItem;
            character.PlaySound("item get 1");
        }

        public void StopItemGet()
        {
            itemGetTime = 0;
            itemGetItem = null;
        }

        bool CanStackExistingItem(ItemType itemType)
        {
            if (!Items.items[itemType].usesQuantity)
            {
                return false;
            }

            for (int i = 0; i < items.Count; i++)
            {
                InventoryItem? item = items[i];
                if (item != null && item.itemType == itemType && !IsMaxed(item))
                {
                    return true;
                }
            }

            return false;
        }

        // Moon pearl mode's pearls are the only storm protection, so they stack higher than usual (even more in training). The spawn pearl can start past this
        public int GetMaxQuantity(ItemType itemType)
        {
            if (itemType == ItemType.moonPearl && character.world.IsMoonPearlMode())
            {
                return character.world.training != null ? TrainingMode.MoonPearlSeconds : MoonPearlModeMaxQuantity;
            }
            if (itemType == ItemType.heartPiece && AreHeartPiecesCapped()) return HeartPiecesPerContainer;
            return Items.items[itemType].maxQuantity;
        }

        bool IsMaxed(InventoryItem item)
        {
            return item.quantity >= GetMaxQuantity(item.itemType);
        }

        public void AddItem(InventoryItem inventoryItem, int slot, bool instant = false)
        {
            if (inventoryItem.bundledArrows > 0)
            {
                character.arrows.AddImmediate(inventoryItem.bundledArrows);
                inventoryItem.bundledArrows = 0;
            }

            if (inventoryItem.itemType == ItemType.triforce) GrantTriforceBoosts(instant);
            inventoryItem.compassPointsToLoot = false;

            if (inventoryItem.item.immediate)
            {
                ApplyImmediateItem(inventoryItem, instant);
                return;
            }

            items[slot] = inventoryItem;
            if (inventoryItem.itemType == ItemType.heartContainer) CollectHeartContainer(inventoryItem, instant);
        }

        // Only heals the container's first holder, and only when it raises max health past the most the containers ever gave this
        // life, so tossing one and picking it back up, or looting someone else's, can't heal
        void CollectHeartContainer(InventoryItem heartContainer, bool instant)
        {
            int prevPeak = peakHeartContainerHealth;
            SyncHeartContainerHealth();
            bool firstHolder = !heartContainer.lootClaimed;
            heartContainer.lootClaimed = true;
            if (firstHolder && peakHeartContainerHealth > prevPeak)
            {
                AddToStat(character.health, peakHeartContainerHealth - prevPeak, instant);
            }
        }

        // Each held container adds a heart of max health, and losing one takes it back off
        void SyncHeartContainerHealth()
        {
            int target = GetHeartContainerHealth(CountHeartContainers());
            int change = target - heartContainerHealth;
            if (change == 0) return;
            heartContainerHealth = target;
            peakHeartContainerHealth = Math.Max(peakHeartContainerHealth, target);

            Stat health = character.health;
            // The triforce holds max health at the cap, so its boost covers whatever the containers don't
            if (triforceBoostsActive) triforceHealthBoost -= change;
            else health.maxValue += change;
            if (health.value > health.maxValue) health.value = health.maxValue;
        }

        int GetHeartContainerHealth(int heartContainers)
        {
            return Math.Min(heartContainers * HeartContainerHealth, GetMaxHeartContainerHealth());
        }

        int GetMaxHeartContainerHealth()
        {
            return Math.Max(0, character.health.maxValueCap - character.startMaxHealth);
        }

        public int CountHeartContainers()
        {
            int count = 0;
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i]?.itemType == ItemType.heartContainer) count++;
            }
            return count;
        }

        // Whether another heart container would raise max health, i.e. the held ones haven't reached the max hearts cap
        public bool CanGainHeartContainerHealth()
        {
            int heartContainers = CountHeartContainers();
            return GetHeartContainerHealth(heartContainers + 1) > GetHeartContainerHealth(heartContainers);
        }

        public bool WouldHealFromHeartContainer(InventoryItem heartContainer)
        {
            return !heartContainer.lootClaimed && GetHeartContainerHealth(CountHeartContainers() + 1) > peakHeartContainerHealth;
        }

        // Holds more than the max hearts cap uses, so tossing one costs nothing
        public bool HasSurplusHeartContainers()
        {
            return CountHeartContainers() * HeartContainerHealth > GetMaxHeartContainerHealth();
        }

        // The max health boost lasts while holding it, and its full health and magic refill comes once per player, so tossing it
        // and picking it back up gives nothing more
        public void GrantTriforceBoosts(bool instant)
        {
            if (triforceBoostsActive) return;
            triforceBoostsActive = true;

            triforceHealthBoost = Math.Max(0, character.health.maxValueCap - character.health.maxValue);
            character.health.IncreaseMaxValue(triforceHealthBoost);

            // Counts as every heart container up to the cap, so none heal after it
            peakHeartContainerHealth = GetMaxHeartContainerHealth();

            if (claimedTriforceHeal) return;
            claimedTriforceHeal = true;
            int missingHealth = character.health.maxValue - character.health.value;
            if (missingHealth > 0) AddToStat(character.health, missingHealth, instant);
            int missingMagic = character.magic.maxValue - character.magic.value;
            if (missingMagic > 0) AddToStat(character.magic, missingMagic, instant);
        }

        // Losing it takes back its max health
        void TryRevertTriforceBoosts()
        {
            if (!triforceBoostsActive || HasTriforce()) return;
            triforceBoostsActive = false;

            Stat health = character.health;
            health.maxValue -= triforceHealthBoost;
            if (health.value > health.maxValue) health.value = health.maxValue;
            triforceHealthBoost = 0;
        }

        static void AddToStat(Stat stat, int amount, bool instant)
        {
            if (instant) stat.AddImmediate(amount);
            else stat.AddOverTime(amount);
        }

        // Instant skips the count up / heal animation, i.e. for spawn items granted at match start
        public void ApplyImmediateItem(InventoryItem inventoryItem, bool instant)
        {
            void Add(Stat stat, int amount) => AddToStat(stat, amount, instant);

            if (inventoryItem.itemType == ItemType.arrows10) character.arrows.AddImmediate(10);
            if (inventoryItem.itemType == ItemType.arrows30) character.arrows.AddImmediate(30);
            if (inventoryItem.itemType == ItemType.greenRupee) Add(character.rupees, 1);
            if (inventoryItem.itemType == ItemType.blueRupee) Add(character.rupees, 5);
            if (inventoryItem.itemType == ItemType.redRupee) Add(character.rupees, 20);
            if (inventoryItem.itemType == ItemType.rupees20) Add(character.rupees, 20);
            if (inventoryItem.itemType == ItemType.rupees50) Add(character.rupees, 50);
            if (inventoryItem.itemType == ItemType.rupees100) Add(character.rupees, 100);
            if (inventoryItem.itemType == ItemType.rupees300) Add(character.rupees, 300);
        }

        public void DropSelectedItem(int slot)
        {
            if (items[slot] == null) return;
            InventoryItem inventoryItem = items[slot]!;
            if (IsActive(inventoryItem)) return;

            character.BreakCaneBlock(inventoryItem);
            TossItem(inventoryItem);
            items[slot] = null;
        }

        // Tosses quantity of a stack. Items without a quantity, or quantity covering the whole stack, are tossed whole
        public void DropItemQuantity(int slot, int quantity)
        {
            InventoryItem? inventoryItem = items[slot];
            if (inventoryItem == null || quantity <= 0) return;
            if (!inventoryItem.item.usesQuantity || quantity >= inventoryItem.quantity)
            {
                DropSelectedItem(slot);
                return;
            }
            if (IsActive(inventoryItem)) return;

            inventoryItem.quantity -= quantity;
            TossItem(new InventoryItem(inventoryItem.itemType, quantity));
        }

        void TossItem(InventoryItem inventoryItem)
        {
            FdPoint pos = character.GetCenterPos();
            FdPoint vel = Helpers.DirToFdVec(character.dir);
            // By collider, since one hugging a fountain's edge keeps its center a whole tile away from it
            bool intoUpgradeZone = character.section.IsInUpgradeZone(character.colliderComponent.GetWallColliderBoundingRect(), character.dir);
            if (intoUpgradeZone) vel *= FieldItem.UpgradeZoneTossPower;

            FieldItem fieldItem = new FieldItem(character, pos, inventoryItem, vel, true);
            fieldItem.MarkTossedBy(character);
            if (intoUpgradeZone) fieldItem.MarkTossedIntoUpgradeZone(vel);

            character.PlaySound("throw");
        }

        // Items whose effect is still out in the world, which can't be tossed until it ends
        public bool IsActive(InventoryItem inventoryItem)
        {
            return inventoryItem.itemType switch
            {
                ItemType.caneOfBryana => character.bryanaRing != null,
                ItemType.cape => character.magicCapeOn,
                ItemType.boomerang or ItemType.magicBoomerang => character.GetBoomerang(inventoryItem) != null,
                _ => false,
            };
        }

        // Indexer writes only, so bot pathfinding workers reading items stay safe (see items)
        public void Empty()
        {
            for (int i = 0; i < items.Count; i++)
            {
                items[i] = null;
            }
            character.rupees.Empty();
            character.arrows.Empty();
        }

        // After Empty, so a respawn starts from the match start's max health, with only its spawn items' heart containers on top
        public void ResetForRespawn()
        {
            TryRevertTriforceBoosts();
            heartContainerHealth = 0;
            peakHeartContainerHealth = 0;
            moonPearlFrames = 0;
            character.health.maxValue = character.startMaxHealth;
        }

        public void DropRupees(int amount)
        {
            if (amount <= 0 || amount > character.rupees.value) return;
            character.rupees.DeductImmediate(amount);
            Collectables.CreateRupeeLoot(character, character.GetCenterPos(), Helpers.DirToFdVec(character.dir), amount).MarkTossedBy(character);
            character.PlaySound("throw");
        }

        public void DropArrows(int amount)
        {
            if (amount <= 0 || amount > character.arrows.value) return;
            character.arrows.DeductImmediate(amount);
            Collectables.CreateArrowLoot(character, character.GetCenterPos(), Helpers.DirToFdVec(character.dir), amount).MarkTossedBy(character);
            character.PlaySound("throw");
        }

        // How heavy the held items are, from 0 to 4: the average of their weights over the active slots
        public int GetWeightLevel()
        {
            int weight = 0;
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i] is InventoryItem item) weight += GetItemWeight(item.itemType);
            }
            return Math.Min(weight / ActiveSlotCount, MaxItemWeight);
        }

        const int MaxItemWeight = 4;

        // By rarity, so a full inventory of one rarity is at its weight level
        int GetItemWeight(ItemType itemType)
        {
            if (itemType == ItemType.triforce) return MaxItemWeight;

            ItemFrequency frequency = ItemRarityChart.GetFrequency(character.world.match.settings.gameModeSettings, itemType);
            if (frequency is ItemFrequency.Off or ItemFrequency.SpawnOnly) frequency = ItemRarityChart.GetDefaultFrequency(itemType);
            return frequency switch
            {
                ItemFrequency.Common => 1,
                ItemFrequency.Uncommon => 2,
                ItemFrequency.Rare => 3,
                ItemFrequency.VeryRare => MaxItemWeight,
                _ => 0
            };
        }

        public bool HasItem(ItemType itemType)
        {
            if (HasNaturally(itemType)) return true;
            if (itemType == ItemType.sword1 && Debug.main?.sword == 1) return true;
            if (itemType == ItemType.sword2 && Debug.main?.sword == 2) return true;
            if (itemType == ItemType.sword3 && Debug.main?.sword == 3) return true;
            if (itemType == ItemType.sword4 && Debug.main?.sword == 4) return true;

            for (int i = 0; i < items.Count; i++)
            {
                if (items[i]?.itemType == itemType) return true;
            }
            return false;
        }

        public bool HasBow() => HasItem(ItemType.bow) || HasItem(ItemType.silverBow);

        // Whether this item's effect comes from the triforce, without needing the item itself
        public bool HasNaturally(ItemType itemType)
        {
            return IsEverythingItem(itemType) && HasEverything();
        }

        bool HasEverything()
        {
            return Debug.main?.hasEverything == true || HasTriforce();
        }

        public bool HasTriforce()
        {
            return GetFirstItemSlot(ItemType.triforce) != -1;
        }

        // The moon pearl is left out on purpose, so the triforce doesn't also shield from the storm
        static bool IsEverythingItem(ItemType itemType)
        {
            return itemType is ItemType.flippers or ItemType.pegasusBoots
                or ItemType.powerGlove or ItemType.titansMitt
                or ItemType.blueMail or ItemType.redMail
                or ItemType.greenPendant or ItemType.bluePendant or ItemType.redPendant;
        }

        // Spends a frame of storm protection, where each quantity lasts a second. Every pearl drains at once so hoarding them can't
        // stretch out storm camping. Pearls break once they run out. False if there's none
        public bool TryDrainMoonPearl()
        {
            if (GetFirstItemSlot(ItemType.moonPearl) == -1) return false;

            moonPearlProtectedFrameNum = character.world.frameNum;
            // The countdown freezes once the match is won, like the storm
            if (character.world.gameMode.IsOver()) return true;
            moonPearlFrames++;
            if (moonPearlFrames >= MoonPearlFramesPerQuantity)
            {
                moonPearlFrames = 0;
                int secondsLeft = 0;
                for (int i = 0; i < items.Count; i++)
                {
                    InventoryItem? moonPearl = items[i];
                    if (moonPearl?.itemType != ItemType.moonPearl) continue;

                    moonPearl.quantity--;
                    if (moonPearl.quantity <= 0)
                    {
                        BreakItem(i);
                    }
                    secondsLeft = Math.Max(secondsLeft, moonPearl.quantity);
                }
                TryWarnMoonPearlLow(secondsLeft);
            }
            return true;
        }

        // Does nothing without a pearl, and never lowers one that has more left
        public void RefillMoonPearl(int seconds)
        {
            int slot = GetFirstItemSlot(ItemType.moonPearl);
            if (slot == -1 || items[slot]!.quantity >= seconds) return;
            items[slot]!.quantity = seconds;
            moonPearlFrames = 0;
        }

        // Seconds of storm protection left. The fullest pearl's, since every pearl drains at once
        public int GetMoonPearlSeconds()
        {
            int seconds = 0;
            foreach (InventoryItem? item in items)
            {
                if (item?.itemType == ItemType.moonPearl) seconds = Math.Max(seconds, item.quantity);
            }
            return seconds;
        }

        public bool IsMoonPearlCritical()
        {
            if (!character.world.IsMoonPearlMode()) return false;
            int slot = GetFirstItemSlot(ItemType.moonPearl);
            return slot != -1 && items[slot]!.quantity <= MoonPearlCriticalSeconds;
        }

        void TryWarnMoonPearlLow(int secondsLeft)
        {
            if (secondsLeft != MoonPearlLowSeconds && secondsLeft != MoonPearlCriticalSeconds) return;
            // Cooldown so topping up energy then draining back to a threshold doesn't warn again right away
            if (lastMoonPearlWarningFrameNum != null && character.world.frameNum - lastMoonPearlWarningFrameNum.Value < MoonPearlWarningCooldownFrames) return;

            lastMoonPearlWarningFrameNum = character.world.frameNum;
            character.charMusic.SetWarningMusic();
            if (character.IsMainChar())
            {
                character.world.hud.SetAlert1($"WARNING: moon pearl breaks in {secondsLeft} seconds.");
            }
        }

        // Removes a single-use item once it's spent, with a sound and an alert
        public void BreakItem(InventoryItem inventoryItem)
        {
            int slot = items.IndexOf(inventoryItem);
            if (slot != -1) BreakItem(slot);
        }

        public void BreakItem(int slot)
        {
            InventoryItem? inventoryItem = items[slot];
            if (inventoryItem == null) return;

            items[slot] = null;
            character.PlaySound(ItemBreakSound);
            if (character.IsMainChar())
            {
                character.world.hud.SetAlert1($"Your {inventoryItem.item.name.ToLowerInvariant()} broke!", ItemBreakAlertFrames);
            }
        }

        // Holds something that can deal damage right now, i.e. with the arrows or magic it needs. Uses the same weapons as bots,
        // but unlike theirs, counts what a bunny holds
        public bool HasAttackingWeapon()
        {
            if (SwordLevel() > 0) return true;
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i] is InventoryItem item && BotWeapons.Get(item.itemType) is BotWeapon weapon && weapon.dealsDamage && weapon.CanUse(character))
                {
                    return true;
                }
            }
            return false;
        }

        public bool HasSword()
        {
            return HasItem(ItemType.sword1) || HasItem(ItemType.sword2) || HasItem(ItemType.sword3) || HasItem(ItemType.sword4);
        }

        // One pass rather than HasItem per level, since it's checked for every collider query and render. Swords and shields aren't
        // everything items, so slots are the only other way to have one
        public int SwordLevel()
        {
            if (Debug.main?.sword != null) return Debug.main.sword.Value;
            int level = 0;
            for (int i = 0; i < items.Count; i++)
            {
                level = Math.Max(level, items[i]?.itemType switch
                {
                    ItemType.sword1 => 1,
                    ItemType.sword2 => 2,
                    ItemType.sword3 => 3,
                    ItemType.sword4 => 4,
                    _ => 0,
                });
            }
            return level;
        }

        public bool HasShield()
        {
            return HasItem(ItemType.shield1) || HasItem(ItemType.shield2) || HasItem(ItemType.shield3);
        }

        public int ShieldLevel()
        {
            if (Debug.main?.shield != null) return Debug.main.shield.Value;
            int level = 0;
            for (int i = 0; i < items.Count; i++)
            {
                level = Math.Max(level, items[i]?.itemType switch
                {
                    ItemType.shield1 => 1,
                    ItemType.shield2 => 2,
                    ItemType.shield3 => 3,
                    _ => 0,
                });
            }
            return level;
        }

        // 0 = green (default), 1 = blue, 2 = red
        public int MailLevel()
        {
            if (HasItem(ItemType.redMail)) return 2;
            if (HasItem(ItemType.blueMail)) return 1;
            return 0;
        }

        public int GetEmptySlot()
        {
            for (int i = 0; i < ActiveSlotCount; i++)
            {
                if (items[i] == null)
                {
                    return i;
                }
            }
            return -1;
        }

        // Where a new item of this type goes, or -1 if there's no room. Place it with ClaimCollectSlot, which can move one item to make room.
        // The passive slot takes anything, but passive items get it first, since anything else in it can't be selected
        public int GetCollectSlot(ItemType itemType)
        {
            if (IsPassiveSlotOpenFor(itemType) || CanUnstashPassiveSlotFor(itemType)) return PassiveSlotIndex;
            int emptySlot = GetEmptySlot();
            if (emptySlot != -1) return emptySlot;
            int shiftSlot = GetPassiveShiftSlot();
            if (shiftSlot != -1) return shiftSlot;
            // Bots can't swap a stashed item back out to use it
            return hasPassiveSlot && passiveItem == null && !character.IsBotOrTakeover() ? PassiveSlotIndex : -1;
        }

        // A passive item takes the passive slot from a non-passive one there, which moves to an empty active slot
        bool CanUnstashPassiveSlotFor(ItemType itemType)
        {
            return Items.items[itemType].isPassive && passiveItem != null && !passiveItem.item.isPassive && GetEmptySlot() != -1;
        }

        // With every active slot full but the passive slot open, the first active slot holding a passive item, which moves to the
        // passive slot to make room. -1 if there's none
        public int GetPassiveShiftSlot()
        {
            if (!hasPassiveSlot || passiveItem != null) return -1;
            for (int i = 0; i < ActiveSlotCount; i++)
            {
                if (items[i] == null) return -1;
            }
            for (int i = 0; i < ActiveSlotCount; i++)
            {
                if (items[i]!.item.isPassive) return i;
            }
            return -1;
        }

        public int ClaimCollectSlot(ItemType itemType)
        {
            int slot = GetCollectSlot(itemType);
            if (slot == -1 || items[slot] == null) return slot;

            int moveTo = slot == PassiveSlotIndex ? GetEmptySlot() : PassiveSlotIndex;
            items[moveTo] = items[slot];
            items[slot] = null;
            return slot;
        }

        public bool HasRoomFor(ItemType itemType)
        {
            if (IsSingleStackFull(itemType)) return false;
            return CanCollectWithoutEmptySlot(itemType) || GetCollectSlot(itemType) != -1;
        }

        // With the player's Swap When Full option, the selected slot to toss so a field item pickup or shop buy of itemType has room, or -1
        public int GetSwapWhenFullSlot(ItemType itemType)
        {
            if (!character.player.swapItemsWhenFull || character.IsBotOrTakeover() || HasRoomFor(itemType) || IsSingleStackFull(itemType)) return -1;
            if (selectedItem is not InventoryItem selected || selected.itemType == itemType || IsActive(selected)) return -1;
            // Can't toss these while swimming, see CharState.UpdateToss
            if (character.charState is SwimState && IsNeededToSwim(selected.itemType)) return -1;
            return selectedItemIndex;
        }

        // Tossing it while swimming would drown the swimmer: flippers, or the moon pearl in the storm, which would turn them bunny
        public bool IsNeededToSwim(ItemType itemType)
        {
            return itemType == ItemType.flippers || (itemType == ItemType.moonPearl && character.bunnyComponent.IsUnderStormEffect());
        }

        public void TossToMakeRoomIfSwapping(ItemType itemType)
        {
            int slot = GetSwapWhenFullSlot(itemType);
            if (slot != -1) DropSelectedItem(slot);
        }

        public int GetFirstItemSlot(ItemType itemType)
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i]?.itemType == itemType)
                {
                    return i;
                }
            }
            return -1;
        }

        // Leaves out the passive slot, which can't be selected
        public int GetFirstSelectableItemSlot(ItemType itemType)
        {
            for (int i = 0; i < ActiveSlotCount; i++)
            {
                if (items[i]?.itemType == itemType) return i;
            }
            return -1;
        }

        public bool HasEmptySlot()
        {
            return GetEmptySlot() != -1;
        }

        public bool TransformFirstItem(ItemType from, ItemType to)
        {
            int index = items.FindIndex(i => i?.item.itemType == from);
            if (index == -1) return false;
            // i.e. a used bottled fairy just disappears with empty bottles switched off
            items[index] = IsSwitchedOff(to) ? null : new InventoryItem(to);
            return true;
        }

        public bool UseUpItem(InventoryItem item)
        {
            int index = items.IndexOf(item);
            if (index == -1 || item.item.itemToBecome is not ItemType becomes) return false;
            items[index] = IsSwitchedOff(becomes) ? null : new InventoryItem(becomes);
            return true;
        }

        bool IsSwitchedOff(ItemType itemType) => Items.IsSwitchedOff(character.world.match.settings.gameModeSettings, itemType);

        // Shows the use error if there is one. Also checked when a hold to use starts, so a use that would fail doesn't make the player hold first
        public bool IsSelectedItemUseBlocked()
        {
            if (selectedItem?.item.useAction == null) return true;
            // Checked up front, not left to the item's state change failing, since some items are consumed or act without changing state
            if (!character.CanUseItem(selectedItem.itemType)) return true;
            string? useError = selectedItem.item.getUseError?.Invoke(character);
            // An empty error blocks the use silently
            if (useError != null)
            {
                if (useError != "") character.AddErrorText(useError);
                return true;
            }
            return false;
        }

        public void UseSelectedItem(string useControl)
        {
            if (IsSelectedItemUseBlocked() || selectedItem?.item.useAction is not Action<Character> useAction) return;
            // No item use straight out of invisibility, so the press just uncloaks
            if (character.magicCapeOn && selectedItem.itemType != ItemType.cape)
            {
                character.TakeOffCape();
                return;
            }

            if (selectedItem.item.usesQuantity) selectedItem.quantity--;
            CharState prevState = character.charState;
            useAction.Invoke(character);
            if (character.charState != prevState)
            {
                character.charState.useControl = useControl;
            }

            if (character.charState is PotionState potionState && potionState.unusedPotion == selectedItem)
            {
                // Used up once the drink starts
            }
            else if (selectedItem.item.itemToBecome is ItemType becomes)
            {
                items[selectedItemIndex] = IsSwitchedOff(becomes) ? null : new InventoryItem(becomes);
            }
            else if (selectedItem.quantity == 0)
            {
                items[selectedItemIndex] = null;
            }
        }

        public bool CanUpgradeSword()
        {
            return GetFirstItemSlot(ItemType.sword2) != -1 && !HasItem(ItemType.sword3) && !HasItem(ItemType.sword4)
                && !Items.IsSwitchedOff(character.world.match.settings.gameModeSettings, ItemType.sword3);
        }

        public void UpgradeSword()
        {
            InventoryItem sword = items[GetFirstItemSlot(ItemType.sword2)]!;
            sword.itemType = ItemType.sword3;
            character.world.masterSwordTracker.OnItemUpgraded(sword);
            StartItemGet(sword, sword);
        }

        public DamagerType? GetSwordDashDamagerType()
        {
            if (HasItem(ItemType.sword4)) return DamagerType.dashAttack4;
            if (HasItem(ItemType.sword3)) return DamagerType.dashAttack3;
            if (HasItem(ItemType.sword2)) return DamagerType.dashAttack2;
            if (HasItem(ItemType.sword1)) return DamagerType.dashAttack1;
            return null;
        }
    }
}
