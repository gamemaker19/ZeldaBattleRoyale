using Shared;

namespace Royale2D
{
    public class Bomb : Actor
    {
        const int MaxPlanted = 2;
        const int PlantDistance = 12;
        const int SuperFuseFrames = 72;
        const int SuperSlowFlashRounds = 4;
        const int SuperFlashRounds = 8;
        // Flash rounds of the 14 frame anim, the slow ones at half speed
        const int SuperFlashFrames = 168;
        public const int SuperDetonateFrames = SuperFuseFrames + SuperFlashFrames;
        // Extra room around the blast for bots, so one dodging to its exact edge doesn't get clipped
        public const int BotDangerMargin = 8;
        // How many frames of the owner's movement a following super bomb trails behind
        const int FollowDelayMoves = 12;
        // Above walking speed, so it closes the gap from where it was planted to the owner's path
        static readonly Fd FollowSpeed = Fd.New(2);

        public Character owner;
        public bool isSuper;
        int superFrames;
        // Ring buffer of the owner's recent positions, null when not following
        FdPoint[]? ownerPath;
        int ownerPathMoves;
        FdPoint lastOwnerPos;
        FdPoint followTarget;
        public ZComponent zComponent;
        public VelComponent velComponent;
        public ColliderComponent colliderComponent;
        public LiftableComponent liftableComponent;

        string explosionSpriteName => isSuper ? "super_bomb_explosion" : "bomb_explosion";
        DamagerType damagerType => isSuper ? DamagerType.superBomb : DamagerType.bomb;

        public Bomb(Character owner, FdPoint pos, bool isSuper = false) : base(owner, pos, isSuper ? "super_bomb_flash" : "bomb")
        {
            colliderComponent = AddComponent(new ColliderComponent(this));
            AddComponent(new ShadowComponent(this, ShadowType.Large));
            AddComponent(new WadeComponent(this));
            zComponent = AddComponent(new ZComponent(this, bounce: true, playLandSound: true));
            velComponent = AddComponent(new VelComponent(this));
            liftableComponent = AddComponent(new LiftableComponent(this, zComponent, velComponent, colliderComponent, Fd.New(1, 50), 1, false, false));
            liftableComponent.needsGlove = isSuper;
            this.owner = owner;
            this.isSuper = isSuper;
            // Holds the first frame until it starts flashing
            if (isSuper) frameSpeed = 0;
        }

        public override Character? GetOwnerCharacter()
        {
            return owner;
        }

        // Only a bomb resting on ground that takes a land mine, and not about to blow, can be hammered in. The hammerer owns the mine
        public void TryHammerIntoLandMine(Character hammerer)
        {
            if (isSuper || isDestroyed || IsFlashing() || !liftableComponent.CanBeLifted() || zComponent.z > 0) return;
            // Matches where ShadowComponent draws the bomb's shadow
            FdPoint shadowPos = pos + new FdPoint(0, (Fd)sprite.frames[0].rect.h / 2);
            if (LandMine.GetPlacePos(baseLayer, shadowPos) is not FdPoint minePos) return;
            DestroySelf(() =>
            {
                LandMine.Place(this, hammerer, minePos);
            });
        }

        public override void Update()
        {
            base.Update();
            if (isSuper)
            {
                UpdateFollow();
                if (isDestroyed) return;
                superFrames++;
                if (superFrames == SuperFuseFrames)
                {
                    frameSpeed = Fd.New(0, 50);
                    spriteInstance.currentFrameTime = 0;
                }
                else if (loopCount >= SuperFlashRounds) Explode();
                else if (frameSpeed > 0 && loopCount >= SuperSlowFlashRounds) frameSpeed = 1;
            }
            else if (spriteName == "bomb" && elapsedFrames > 90)
            {
                baseSpriteName = "bomb_flash";
            }
            else if (spriteName == "bomb_flash" && IsAnimOver())
            {
                Explode();
            }
        }

        void StartFollowing()
        {
            ownerPath = new FdPoint[FollowDelayMoves];
            lastOwnerPos = owner.GetCenterPos();
            followTarget = pos;
            // Planting doesn't check for walls, and a bomb planted into one would otherwise be stuck there
            colliderComponent.ChangeMoveStrategy(new NormalMoveStrategy(colliderComponent) { allowEscapingWall = true, wallEscapeScale = 1 });
        }

        bool CanKeepFollowing()
        {
            // The owner's colliders are off for hops, hookshot pulls, flute bird rides, bushes and the like, whose paths a bomb on the ground shouldn't take
            return owner.input.IsHeld(Control.Item)
                && owner.section == section
                && !owner.IsDying()
                && !owner.colliderComponent.disabled
                && !owner.colliderComponent.disableWallCollider
                && !owner.IsOnDeepWater()
                && !owner.colliderComponent.IsInTileWithTag(TileTag.Pit)
                && liftableComponent.CanBeLifted()
                && zComponent.z <= 0;
        }

        // Follows like a tagalong: only the owner's movement advances it, and it stays put until they've moved for the full delay
        void UpdateFollow()
        {
            if (ownerPath == null) return;
            if (!CanKeepFollowing())
            {
                ownerPath = null;
                // Safe to overwrite: lifting stops the follow here before a throw can set a different strategy
                colliderComponent.ChangeMoveStrategy(new NormalMoveStrategy(colliderComponent));
                return;
            }

            FdPoint ownerPos = owner.GetCenterPos();
            if (ownerPos != lastOwnerPos)
            {
                lastOwnerPos = ownerPos;
                int pathIndex = ownerPathMoves % FollowDelayMoves;
                if (ownerPathMoves >= FollowDelayMoves) followTarget = ownerPath[pathIndex];
                ownerPath[pathIndex] = ownerPos;
                ownerPathMoves++;
            }

            Fd distance = pos.DistanceTo(followTarget);
            if (distance > 0)
            {
                ChangePos(distance <= FollowSpeed ? followTarget : pos + pos.DirToNormalized(followTarget) * FollowSpeed);
                zComponent.CheckGroundHazards();
            }
        }

        void Explode()
        {
            DestroySelf(() =>
            {
                BombExplosion explosion = new BombExplosion(this, owner, GetRenderPos(), damagerType, explosionSpriteName);
                explosion.renderFxAbove = isSuper;
            });
        }

        bool IsFlashing()
        {
            return isSuper ? superFrames >= SuperFuseFrames : spriteName == "bomb_flash";
        }

        // Where it will blow up, once it starts flashing. Bombs hurt their owner too
        public override void AddBotDanger(BotDangerZones botDangerZones)
        {
            if (!IsFlashing()) return;

            IntRect blastRect = Assets.GetSprite(explosionSpriteName).hitboxes[0].rect;
            botDangerZones.Add(BotDangerZones.Expand(blastRect.Clone(pos.x.intVal, pos.y.intVal), BotDangerMargin), owner, damagerType);
        }

        // From the planting character's pos
        public static IntPoint GetPlantOffset(Direction dir)
        {
            FdPoint offset = Character.CenterOffset.ToFdPoint() + (Helpers.DirToFdVec(dir) * PlantDistance);
            return offset.ToIntPoint();
        }

        public static void OnUseBomb(Character character)
        {
            Plant(character, false);
        }

        // Shares the planted limit with normal bombs
        public static void OnUseSuperBomb(Character character)
        {
            Plant(character, true);
        }

        static void Plant(Character character, bool isSuper)
        {
            FdPoint pos = character.GetCenterPos() + character.directionComponent.ForwardFdVec(PlantDistance);
            Bomb bomb = new Bomb(character, pos, isSuper);
            if (isSuper) bomb.StartFollowing();
            character.plantedBombs.Add(bomb);
            character.PlaySound("bomb place");
        }

        // Normal bombs first, then super bombs if that's all there is
        public static int GetFirstBombSlot(Inventory inventory)
        {
            int slot = inventory.GetFirstSelectableItemSlot(ItemType.bombs);
            return slot >= 0 ? slot : inventory.GetFirstSelectableItemSlot(ItemType.superBomb);
        }

        public static bool HasAnyBombs(Inventory inventory)
        {
            return GetFirstBombSlot(inventory) >= 0;
        }

        public static bool HasUnexplodedBomb(Character character)
        {
            for (int i = 0; i < character.plantedBombs.Count; i++)
            {
                if (!character.plantedBombs[i].isDestroyed) return true;
            }
            return false;
        }

        public static string? GetBombUseError(Character character)
        {
            character.plantedBombs.RemoveAll(bomb => bomb.isDestroyed);
            if (character.plantedBombs.Count >= MaxPlanted) return "";
            return null;
        }
    }
}
