using Shared;

namespace Royale2D
{
    public class FieldItem : Actor
    {
        public const int RecentlyTossedPickupIgnoreFrames = 10 * 60;
        public static readonly Fd UpgradeZoneTossPower = Fd.New(1, 50);
        const int UpgradeZoneReturnFrames = 60;
        static readonly Fd LaunchStartZ = Fd.New(0, 10);
        const int LaunchZVel = 1;
        public const int JostleMinOverlapPercent = 50;
        public const int JostleDist = 24;
        const int MaxJostleDist = 48;
        // Searched this far around the bonker's body, plus the extra reach the way it was going, i.e. 4 tiles deep into the wall
        const int JostleSearchMargin = 16;
        const int JostleSearchExtraReach = 16;
        static readonly Fd JostleZVel = Fd.New(1, 50);
        static readonly NoAllocList<ColliderComponent> jostleColliderComponents = new(8);
        static readonly NoAllocList<TileCollision> jostleTileCollisions = new(8);

        public InventoryItem inventoryItem;
        public ZComponent zComponent;
        public ColliderComponent colliderComponent;
        VelComponent velComponent;
        FieldItemMoveStrategy moveStrategy;
        Character? lastTossedBy;
        int lastTossedFrame = int.MinValue;
        public bool wasTossed => lastTossedBy != null;
        QuantityComponent? quantityComponent;
        int moonPearlStormFrames;
        FdPoint? upgradeZoneTossVel;
        int upgradeZoneFramesLeft;
        public bool isJostling;
        bool jostleBounced;

        public FieldItem(WorldSection section, FdPoint pos, InventoryItem inventoryItem, FdPoint velDir, bool launchUp, Fd extraStartZ = default)
            : base(section, pos, "field_item")
        {
            colliderComponent = AddComponent(new ColliderComponent(this, false, false));
            colliderComponent.disableActorCollisionChecks = true;
            AddComponent(new ShadowComponent(this, ShadowType.Small, useCurrentFrameHeight: true));
            AddComponent(new WadeComponent(this));
            if (inventoryItem.item.usesQuantity && (inventoryItem.quantity > 1 || inventoryItem.item.showSingleQuantity))
            {
                quantityComponent = AddComponent(new QuantityComponent(this, inventoryItem.quantity));
            }

            if (launchUp || velDir.IsNonZero())
            {
                // zComponent.SetParabolicMotion(velDir, Fd.New(1), Fd.New(1), Fd.New(0, 10));
                // zComponent.SetLaunchUpMotion(Fd.New(1), Fd.New(10));
                zComponent = AddComponent(new ZComponent(this, startZ: LaunchStartZ + extraStartZ, zVel: LaunchZVel, useGravity: true, playLandSound: false));
            }
            else
            {
                zComponent = AddComponent(new ZComponent(this, playLandSound: false));

                // Not while it's being tossed, only after landing
                if (PlaytestFlags.FieldItemsDrawBelowActors) zLayerOffset = ZIndex.LayerOffsetActorBelow;
            }
            // Added even at rest, since a jostle can launch it later. After the z component, so it stops moving the frame it lands
            velComponent = AddComponent(new VelComponent(this, velDir));

            moveStrategy = new FieldItemMoveStrategy(colliderComponent, this);
            colliderComponent.ChangeMoveStrategy(moveStrategy);
            zComponent.useZForWallCollisions = false;
            zComponent.slidesDownSlopes = true;

            this.inventoryItem = inventoryItem;
            world.masterSwordTracker.OnFieldItemCreated(this);
            world.moonPearlTracker.OnFieldItemCreated(this);
            world.triforceTracker.OnFieldItemCreated(this);
            world.compassTracker.OnFieldItemCreated(this);
            frameSpeed = 0;
            ChangeFrameIndex(inventoryItem.item.spriteIndex);
        }

        // extraStartZ is added on top of the usual small launch height, i.e. loot from someone who died mid-air
        public FieldItem(Actor creator, FdPoint pos, InventoryItem inventoryItem, FdPoint velDir, bool launchUp, Fd extraStartZ = default)
            : this(creator.section, pos, inventoryItem, velDir, launchUp, extraStartZ)
        {
        }

        public override void Update()
        {
            if (upgradeZoneFramesLeft > 0) UpdateInUpgradeZone();
            else base.Update();
            if (inventoryItem.itemType == ItemType.moonPearl) UpdateMoonPearlStormDrain();
        }

        // Held pearls all drain at once in the storm so hoarding them can't stretch out storm camping. Without this, a camper
        // could drop their spare pearls in the storm and pick each one up as the last runs out, getting around that limit
        void UpdateMoonPearlStormDrain()
        {
            if (!world.storm.IsPosUnderStormEffect(pos, section)) return;

            moonPearlStormFrames++;
            if (moonPearlStormFrames < Inventory.MoonPearlFramesPerQuantity) return;

            moonPearlStormFrames = 0;
            inventoryItem.quantity--;
            if (inventoryItem.quantity <= 0)
            {
                DestroySelf("somaria_break", Inventory.ItemBreakSound);
                return;
            }

            SyncQuantity();
        }

        // After its quantity changes on the ground, i.e. only part of the stack was picked up
        public void SyncQuantity()
        {
            if (quantityComponent == null) return;
            quantityComponent.SetQuantity(inventoryItem.quantity);
            quantityComponent.disabled = inventoryItem.quantity <= 1 && !inventoryItem.item.showSingleQuantity;
        }

        public void MarkTossedBy(Character character)
        {
            lastTossedBy = character;
            lastTossedFrame = world.frameNum;
        }

        public bool IsRecentTossBotsLeave(Character bot)
        {
            return IsRecentTossBotsLeave(lastTossedBy, lastTossedFrame, bot);
        }

        // Bots leave their own and their bot teammates' tosses for a while, so a drop for a teammate who asked for it (a voice
        // command) stays theirs to pick up. Bots dropping what they've got no use for shouldn't pick it straight back up either
        public static bool IsRecentTossBotsLeave(Character? tosser, int tossedFrame, Character bot)
        {
            if (tosser == null || bot.world.frameNum - tossedFrame >= RecentlyTossedPickupIgnoreFrames) return false;
            return tosser == bot || (tosser.IsAlliedWith(bot) && tosser.IsBotOrTakeover());
        }

        public void MarkTossedIntoUpgradeZone(FdPoint tossVel)
        {
            upgradeZoneTossVel = tossVel;
        }

        // For when it gets stopped on the way in, so it lands like any other item
        public void CancelUpgradeZoneToss()
        {
            upgradeZoneTossVel = null;
        }

        // Hides as this same item, so whatever tracks it keeps following it. Its launch state goes on now since that also keeps it from counting as landed
        public override bool TryInterceptLand()
        {
            if (upgradeZoneTossVel == null) return false;

            PlayUpgradeZoneSplash();
            visible = false;
            colliderComponent.disabled = true;
            velComponent.vel = FdPoint.Zero;
            zComponent.z = LaunchStartZ;
            zComponent.zVel = LaunchZVel;
            upgradeZoneFramesLeft = UpgradeZoneReturnFrames;
            return true;
        }

        void UpdateInUpgradeZone()
        {
            upgradeZoneFramesLeft--;
            if (upgradeZoneFramesLeft > 0) return;

            visible = true;
            colliderComponent.disabled = false;
            PlayUpgradeZoneSplash();
            velComponent.vel = upgradeZoneTossVel!.Value * -1;
            upgradeZoneTossVel = null;

            Character tosser = lastTossedBy!;
            ItemType? upgradedType = inventoryItem.item.upgradeZoneItem;
            if (upgradedType is ItemType type && Items.IsSwitchedOff(world.match.settings.gameModeSettings, type)) upgradedType = null;
            if (upgradedType != null)
            {
                ChangeItemType(upgradedType.Value);
                world.masterSwordTracker.OnItemUpgraded(inventoryItem);
            }
            else
            {
                MarkTossedBy(tosser);
            }
            tosser.PlaySoundIfMain(upgradedType != null ? "secret" : "error");
        }

        public override bool TryPowderTransform()
        {
            if (inventoryItem.item.powderItem is not ItemType powderItem) return false;
            if (Items.IsSwitchedOff(world.match.settings.gameModeSettings, powderItem)) return false;

            ChangeItemType(powderItem);
            return true;
        }

        public void TryCook()
        {
            if (inventoryItem.itemType != ItemType.bottledFish) return;
            if (Items.IsSwitchedOff(world.match.settings.gameModeSettings, ItemType.bottledCookedFish)) return;

            ChangeItemType(ItemType.bottledCookedFish);
        }

        // Bots can want it now, even if they got rid of it or wrote it off as the old item
        void ChangeItemType(ItemType itemType)
        {
            inventoryItem.itemType = itemType;
            ChangeFrameIndex(inventoryItem.item.spriteIndex);

            // On its way into an upgrade zone, the tosser is still needed for when it comes back
            if (upgradeZoneTossVel == null) lastTossedBy = null;
            ClearUnpickupableForBots();
        }

        void ClearUnpickupableForBots()
        {
            foreach (Character character in world.characters)
            {
                character.bot.unpickupableFieldItems.Remove(this);
            }
        }

        void PlayUpgradeZoneSplash()
        {
            new Anim(this, pos, colliderComponent.GetTileVariantSpriteName(TileTag.Water, "splash_object"), new AnimOptions { soundName = "walk water" });
        }

        // A roll or dash bonking a wall knocks loose items stuck in the walls around the bonker, so ones dropped at a spot no one can reach can be got.
        // The area is around the whole body, not the hit tile, since a body hitting two wall tiles only reports one and the area was off center
        public static void JostleStuckItems(Character character, IntPoint hitDir)
        {
            using var colliderComponentsContext = jostleColliderComponents.Use();
            List<ColliderComponent> colliderComponents = colliderComponentsContext.list;
            IntRect body = character.colliderComponent.GetWallColliderBoundingRect();
            var area = new IntRect(
                body.x1 - JostleSearchMargin + Math.Min(hitDir.x, 0) * JostleSearchExtraReach,
                body.y1 - JostleSearchMargin + Math.Min(hitDir.y, 0) * JostleSearchExtraReach,
                body.x2 + JostleSearchMargin + Math.Max(hitDir.x, 0) * JostleSearchExtraReach,
                body.y2 + JostleSearchMargin + Math.Max(hitDir.y, 0) * JostleSearchExtraReach);
            character.section.colliderGrid.GetColliderComponents(colliderComponents, area, character.section);
            foreach (ColliderComponent colliderComponent in colliderComponents)
            {
                if (colliderComponent.actor is not FieldItem fieldItem || fieldItem.baseLayer != character.baseLayer) continue;
                if (!fieldItem.colliderComponent.GetWallColliderBoundingRect().Overlaps(area)) continue;
                fieldItem.TryJostle(hitDir);
            }
        }

        // Hops the way the wall was hit, or back out toward the bonker, who just stood there, if no hop that way gets it clear.
        // Items only partly in a wall are left alone
        void TryJostle(IntPoint hitDir)
        {
            if (isDestroyed || !visible || colliderComponent.disabled || zComponent.useGravity || !zComponent.HasLanded()) return;
            if (GetWallOverlapPercent() < JostleMinOverlapPercent) return;

            FdPoint hopDir = hitDir.ToFdPoint().Normalized();
            bool startsInSolidWall = IsInSolidWall();
            if (startsInSolidWall) hopDir *= -1;
            int? clearHopDist = GetClearHopDist(hopDir, startsInSolidWall);
            if (clearHopDist == null && !startsInSolidWall)
            {
                hopDir *= -1;
                clearHopDist = GetClearHopDist(hopDir, false);
            }
            if (clearHopDist is not int hopDist) return;
            FdPoint hopOffset = hopDir * hopDist;

            // Z updates before vel, so the landing frame doesn't move it
            velComponent.vel = hopOffset / (GetJostleAirFrames() - 1);
            zComponent.useGravity = true;
            zComponent.zVel = JostleZVel;
            zLayerOffset = ZIndex.LayerOffsetActor;
            isJostling = true;
            jostleBounced = startsInSolidWall;
        }

        // Hops further to clear a clump it would stay stuck in, since a normal hop is only as long as a big chest is tall. Null if none clears
        int? GetClearHopDist(FdPoint hopDir, bool bounced)
        {
            for (int hopDist = JostleDist; hopDist <= MaxJostleDist; hopDist += 8)
            {
                if (!IsInStuckClumpAt(GetJostleLandingOffset(hopDir, hopDist, bounced))) return hopDist;
            }
            return null;
        }

        // Traces the hop a pixel at a time with the same wall rules as the move strategy, since a wall partway along bounces it back
        // (or stops it, once bounced) to land somewhere other than hopDist along hopDir
        FdPoint GetJostleLandingOffset(FdPoint hopDir, int hopDist, bool bounced)
        {
            using var tileCollisionsContext = jostleTileCollisions.Use();
            List<TileCollision> tileCollisions = tileCollisionsContext.list;
            FdPoint step = hopDir;
            FdPoint offset = FdPoint.Zero;
            for (int i = 0; i < hopDist; i++)
            {
                moveStrategy.GetNewWallCollisions(tileCollisions, offset, step);
                if (tileCollisions.Count > 0)
                {
                    if (bounced) break;
                    step *= -1;
                    bounced = true;
                    continue;
                }
                offset += step;
            }
            return offset;
        }

        // A solid tile of a clump it would stay stuck in, i.e. a chest, tree or rock needing a glove. Only bushes, pots and other
        // clumps anyone can lift are fine, since lifting them frees it
        bool IsInStuckClumpAt(FdPoint offset)
        {
            IntRect rect = colliderComponent.GetWallColliderBoundingRect().AddXY(offset.x.intVal, offset.y.intVal);
            for (int i = rect.y1 / 8; i <= (rect.y2 - 1) / 8; i++)
            {
                for (int j = rect.x1 / 8; j <= (rect.x2 - 1) / 8; j++)
                {
                    if (baseLayer.GetTileClumpInstance(new GridCoords(i, j)) is not TileClumpInstance clump) continue;
                    if (baseLayer.GetTileInstance(i, j) is not TileInstance tile || tile.collider == null || tile.IsLedge()) continue;
                    TileClump tileClump = clump.tileClump;
                    bool liftableByAnyone = tileClump.HasTag(TileClumpTags.Liftable) && !tileClump.HasTag(TileClumpTags.LiftableGlove1) && !tileClump.HasTag(TileClumpTags.LiftableGlove2);
                    if (!liftableByAnyone) return true;
                }
            }
            return false;
        }

        // Unlike GetWallOverlapPercent, leaves out tiles projectiles fly over, like the hop does
        bool IsInSolidWall()
        {
            using var tileCollisionsContext = jostleTileCollisions.Use();
            List<TileCollision> tileCollisions = tileCollisionsContext.list;
            colliderComponent.GetMainTileCollisions(tileCollisions, FdPoint.Zero);
            foreach (TileCollision tileCollision in tileCollisions)
            {
                if (!tileCollision.other.tileInstance.IsLedge()) return true;
            }
            return false;
        }

        // Called by the move strategy when the hop runs into a wall it wasn't already in. Bounces back once, then stops
        public void OnJostleHitWall()
        {
            if (jostleBounced) velComponent.vel = FdPoint.Zero;
            else velComponent.vel *= -1;
            jostleBounced = true;
        }

        // Share of the wall collider inside walls. Counts tiles projectiles fly over (i.e. rocks, chests) too, which field items otherwise move
        // through and can come to rest in
        public int GetWallOverlapPercent()
        {
            IntRect rect = colliderComponent.GetWallColliderBoundingRect();
            if (rect.area <= 0) return 0;

            using var tileCollisionsContext = jostleTileCollisions.Use();
            List<TileCollision> tileCollisions = tileCollisionsContext.list;
            bool ignoreProjFlyOverTiles = colliderComponent.ignoreProjFlyOverTiles;
            colliderComponent.ignoreProjFlyOverTiles = false;
            colliderComponent.GetMainTileCollisions(tileCollisions, FdPoint.Zero);
            colliderComponent.ignoreProjFlyOverTiles = ignoreProjFlyOverTiles;

            int overlapArea = 0;
            foreach (TileCollision tileCollision in tileCollisions)
            {
                if (tileCollision.other.tileInstance.IsLedge()) continue;
                IntShape tileShape = tileCollision.other.GetWorldShape();
                overlapArea += tileShape.IsRect() ? MySpatial.GetIntersectArea(rect, tileShape.GetRect()) : GetIrtOverlapArea(rect, tileShape.GetIrt());
            }
            return overlapArea * 100 / rect.area;
        }

        // Pixel by pixel, a close enough count for diagonal tiles
        static int GetIrtOverlapArea(IntRect rect, IntIrt irt)
        {
            if (MySpatial.GetIntersectionRect(rect, irt.GetBoundingRect()) is not IntRect overlapRect) return 0;
            int area = 0;
            for (int y = overlapRect.y1; y < overlapRect.y2; y++)
            {
                for (int x = overlapRect.x1; x < overlapRect.x2; x++)
                {
                    if (MySpatial.RectIntersectsIrt(new IntRect(x, y, x + 1, y + 1), irt)) area++;
                }
            }
            return area;
        }

        static int GetJostleAirFrames()
        {
            Fd z = default;
            Fd zVel = JostleZVel;
            int frames = 0;
            do
            {
                zVel += ZComponent.Gravity;
                z += zVel;
                frames++;
            } while (z > 0);
            return frames;
        }

        public override void OnLand()
        {
            base.OnLand();
            // Knocked loose, so bots that wrote it off as out of reach can try again
            if (isJostling) ClearUnpickupableForBots();
            isJostling = false;
            if (PlaytestFlags.FieldItemsDrawBelowActors) zLayerOffset = ZIndex.LayerOffsetActorBelow;
        }

        protected override int GetRenderSortY()
        {
            return GetGroundRenderSortY();
        }
    }
}
