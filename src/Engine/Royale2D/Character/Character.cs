using SFML.Audio;
using SFML.Graphics;
using Shared;

namespace Royale2D
{
    public class Character : Actor
    {
        public CharState charState;
        public byte playerId;
        public Inventory inventory;
        public Stat health;
        public int startMaxHealth;
        // The spawn items the match gave this character, which a respawn gives again
        public List<Shared.SpawnItem> givenSpawnItems = [];
        public Stat magic;
        public Stat rupees;
        public Stat arrows;
        public int kills;
        // Fake deaths that respawn included
        public int deaths;
        public int place;
        // One per boomerang/cane item, so each held item has its own out in the world
        public List<Boomerang> boomerangs = new();
        public Projectile? swordBeam;
        public List<Bomb> plantedBombs = new();
        public List<LandMine> landMines = new();
        public List<CaneBlock> caneBlocks = new();
        public bool magicCapeOn;
        int footstepTime = 0;
        // Always hidden, since the crystal drop actor draws in its place (see CrystalBreakState)
        public const string CrystalDrawboxTag = "crystal";
        public List<string> tagsToHide = ["sword1", "sword2", "sword3", "sword4", "fist", "shield1", "shield2", "shield3", "arrow", "arrow2", "hook", "green", "blue", "red", "green2", "blue2", "red2", "green3", "blue3", "red3", "heartPiece", "fish", "cookedFish", "dirt", CrystalDrawboxTag];
        public BattleBusData battleBusData = new BattleBusData();
        public FluteScreenData fluteScreenData = new FluteScreenData();
        public CharMusic charMusic;
        public InputMoveData lastMoveData;
        // This frame's forced movement (knockback, shoves, recoil), which slides along walls like input movement does
        public FdPoint pushMoveAmount;
        public readonly Bot bot;
        // Never Mixed
        public Shared.BotDifficulty botDifficulty = Shared.BotDifficulty.Hard;
        // Field items the last chest opened left on the ground: a big chest's two, or a small chest's item that didn't fit
        public readonly List<FieldItem> lastChestDroppedFieldItems = [];
        // Chests opened in a row while unarmed. Resets whenever armed, so tossing a weapon starts it over
        public int chestsWithoutWeapon;
        public bool boughtFortune;
        // Moon pearl mode: index of the first pearl the fortune revealed, in MoonPearlSpawner's drop order
        public int fortunePearlStartIndex;
        public bool isSquadLead;
        public VoiceCommand? lastVoiceCommand;
        public int? lastVoiceCommandFrame;
        public int voiceBubbleFramesLeft;
        int entranceFrameCooldown;
        int lowHpSoundCooldown;
        FdPoint lastNonPitPos;
        FdPoint blockPushVel;
        int blockPushFrames;
        readonly Collider wallCollider;
        static readonly IntRect WallRect = IntRect.CreateWHCentered(0, 3, 16, 16);
        // How far below pos the feet are drawn
        public const int SpriteFeetY = 12;
        // From pos to the center of the wall collider
        public static readonly IntPoint CenterOffset = new((WallRect.x1 + WallRect.x2) / 2, (WallRect.y1 + WallRect.y2) / 2);
        public bool botTakeover;
        public void ToggleBotTakeover()
        {
            botTakeover = !botTakeover;
            // So the takeover bot never resumes a stale BN from a previous session, and releases what it reserved when turned off
            bot.DropBehaviorNode();
        }

        public static readonly IntRect DamagableRect = IntRect.CreateWHCentered(0, 1, 10, 14);

        public readonly ColliderComponent colliderComponent;
        public readonly DirectionComponent directionComponent;
        public readonly ShadowComponent shadowComponent;
        public readonly WadeComponent wadeComponent;
        public readonly ShakeComponent shakeComponent;
        public readonly CameraShakeComponent cameraShakeComponent;
        public readonly BunnyComponent bunnyComponent;
        public readonly BurnableComponent burnableComponent;
        public readonly PoofComponent poofComponent;
        public readonly DamagableComponent damagableComponent;
        public readonly ParentComponent parentComponent;

        public VelComponent velComponent;
        public DamagerComponent damagerComponent;
        public ZComponent zComponent;

        public InventoryItem? selectedItem => inventory.selectedItem;
        public SyncedInputReader input;
        public SyncedPlayerData player;
        public readonly Skin skin;
        public int alliance => player.alliance;
        public BryanaRing? bryanaRing
        {
            get
            {
                foreach (Actor child in parentComponent.children)
                {
                    if (child is BryanaRing bryanaRing)
                    {
                        return bryanaRing;
                    }
                }
                return null;
            }
        }

        public void RemoveBryanaRing()
        {
            if (bryanaRing is BryanaRing ring) parentComponent.RemoveChild(ring, true);
        }

        public Direction dir => directionComponent.direction;
        public Fd speed => ApplyWeight(Fd.New(1, 50));
        public Fd diagonalSpeed => ApplyWeight(Fd.New(1, 10));

        // Slows a speed by how heavy the inventory is, see PlaytestFlags.NoRollWeightSpeedPercents
        public Fd ApplyWeight(Fd baseSpeed)
        {
            if (!world.match.settings.gameModeSettings.disableRoll) return baseSpeed;
            return baseSpeed * PlaytestFlags.NoRollWeightSpeedPercents[inventory.GetWeightLevel()] / 100;
        }

        public Character(WorldSection section, byte playerId) : base(section, FdPoint.Zero)
        {
            this.playerId = playerId;
            player = section.world.match.players.First(p => p.id == playerId);
            skin = Assets.GetCharacterSkin(section.world.monoSkinName ?? player.skin);
            botTakeover = Debug.main?.autoBotTakeover == true && !player.isBot;

            var mainCollider = new Collider(WallRect, isMultiSprite: true, isWallCollider: true);
            var damagableCollider = new Collider(DamagableRect, isMultiSprite: true, isDamagable: true);
            wallCollider = mainCollider;
            colliderComponent = AddComponent(new ColliderComponent(this, [mainCollider, damagableCollider]));
            // The spin sprites' all-around boxes are the only global hitboxes character sprites have
            colliderComponent.includeCurrentSpriteGlobalHitboxes = PlaytestFlags.SpinAttackSurroundHitbox;
            colliderComponent.ChangeMoveStrategy(new CharMoveStrategy(colliderComponent, this));
            directionComponent = AddComponent(new DirectionComponent(this, Direction.Down));
            shadowComponent = AddComponent(new ShadowComponent(this, ShadowType.Large, 8));
            wadeComponent = AddComponent(new WadeComponent(this));
            zComponent = AddComponent(new ZComponent(this));
            shakeComponent = AddComponent(new ShakeComponent(this, playerId), true);
            cameraShakeComponent = AddComponent(new CameraShakeComponent(this));
            poofComponent = AddComponent(new PoofComponent(this));
            burnableComponent = AddComponent(new BurnableComponent(this));
            bunnyComponent = AddComponent(new BunnyComponent(this, poofComponent, "char_bunny_idle"));
            damagableComponent = AddComponent(new DamagableComponent(this));
            parentComponent = AddComponent(new ParentComponent(this));
            velComponent = AddComponent(new VelComponent(this));
            damagerComponent = AddComponent(new DamagerComponent(this, DamagerType.sword1, null), true);

            inventory = new Inventory(this);
            Shared.GameModeSettings gameModeSettings =section.world.match.settings.gameModeSettings;
            startMaxHealth = gameModeSettings.GetClampedStartHearts() * 4;
            health = new Stat(StatType.Health, this, startValue: startMaxHealth, maxValue: startMaxHealth, addCooldown: 10, addIncAmount: 2, maxValueCap: gameModeSettings.GetClampedMaxHearts() * 4);
            magic = new Stat(StatType.Magic, this, startValue: Debug.main?.startMagic ?? 32, maxValue: 32, addCooldown: 3);
            rupees = new Stat(StatType.Rupee, this, startValue: Debug.main?.startRupees ?? 0, maxValue: 999, addCooldown: 1, countdownDisplayOnly: true);
            arrows = new Stat(StatType.Arrow, this, startValue: Debug.main?.startArrows ?? 0, maxValue: 99, addCooldown: 0);

            charState = new UninitializedState(this);

            // Disable collider component in uninitialized state or battle bus will lag with lots of players
            if (!section.world.SkipsBattleBus())
                colliderComponent.disabled = true;

            charMusic = new CharMusic(this, section.defaultMusicName);

            bot = new Bot(this, isSmart: false);
        }

        public override void AddBotDanger(BotDangerZones botDangerZones)
        {
            charState.AddBotDanger(botDangerZones);
            // Not while they can't swing, or bots can't know they're there. A bunny's melee tier is 0
            if (charState is FrozenState or StunState or SleepState || BotTargeter.IsSwimming(this)) return;
            if (!IsAlive() || IsRespawning() || IsHiddenInBush() || magicCapeOn) return;
            int meleeTier = BotWeapons.GetMeleeTier(this);
            if (meleeTier >= BotDangerZones.MeleeThreatOutmatchTiers) botDangerZones.AddMeleeThreat(this, meleeTier);
        }

        public override void PreUpdate()
        {
            base.PreUpdate();
            lastMoveData = new InputMoveData();
            pushMoveAmount = FdPoint.Zero;
        }

        public override void Update()
        {
            if (entranceFrameCooldown > 0) entranceFrameCooldown--;

            charMusic.Update();
            if (IsSpecChar())
            {
                // Free look plays music zones at the camera rather than following the last spectated character, but still lets a
                // storm warning overlay end, since a leftover overlay keeps the base music at half volume
                if (!world.freeLookEnabled) charMusic.UpdateSpecChar();
                else
                {
                    charMusic.UpdateFreeLookMusic();
                    MusicManager.main.ChangeOverlayMusic(charMusic.GetOverlayMusicToPlay());
                }
            }

            if (charState is UninitializedState) return;

            base.Update();
            UpdateVoiceCommand();

            if (!IsAlive() || IsRespawning())
            {
                magicCapeOn = false;
                chestsWithoutWeapon = 0;
                ranIntoCactus = false;
                // The respawn countdown still runs
                if (IsRespawning()) charState.Update();
                return;
            }

            // Keeps counting down in states that can't be nudged, so a paused push expires instead of resuming late
            if (blockPushFrames > 0)
            {
                blockPushFrames--;
                if (charState.softCollidable) PushMove(blockPushVel);
            }

            if (magicCapeOn)
            {
                magic.DeductAtRate(15);
                if (magic.value <= 0)
                {
                    TakeOffCape();
                }
            }
            if (bryanaRing != null)
            {
                magic.DeductAtRate(15);
                if (magic.value <= 0)
                {
                    parentComponent.RemoveChild(bryanaRing, true);
                }
            }

            health.Update();
            // A low moon pearl shares the low health beep, so the two never play over each other
            if ((health.value <= 4 || inventory.IsMoonPearlCritical()) && !charState.noLowHpSound)
            {
                if (lowHpSoundCooldown == 0)
                {
                    PlaySoundIfMain("low hp");
                    lowHpSoundCooldown = 60;
                }
                lowHpSoundCooldown--;
            }
            else
            {
                lowHpSoundCooldown = 0;
            }
            magic.Update();
            rupees.Update();
            arrows.Update();
            UpdateHealGlow();
            inventory.Update();
            if (chestsWithoutWeapon > 0 && inventory.HasAttackingWeapon()) chestsWithoutWeapon = 0;

            InputMoveData? moveData = charState.MoveCode();
            if (moveData != null)
            {
                lastMoveData = moveData.Value;
                MoveCode(moveData.Value);
            }

            if (bedExit != null) UpdateBedExit(moveData != null);
            UpdatePitPull();
            UpdateSpikes();
            UpdateCactus();

            if (charState.canTransitionToWinState && world.gameMode.IsPresentedWinner(this))
            {
                ChangeState(new WinState(this));
            }

            charState.Update();
        }

        public override void RenderUpdate()
        {
            if (charState is UninitializedState) return;
            base.RenderUpdate();
            charState.RenderUpdate();
        }

        public override void Render(Drawer drawer)
        {
            if (charState is UninitializedState) return;

            if (magicCapeOn)
            {
                RenderCaped(drawer);
                return;
            }

            base.Render(drawer);
            charState.Render(drawer);
            AllianceIndicatorRenderer.Render(drawer, this);
            MiniHealthRenderer.Render(drawer, this);
            VoiceBubbleRenderer.Render(drawer, this);
            RollMeterRenderer.Render(drawer, this);
            StatusMeterRenderer.Render(drawer, this);

            inventory.Render(drawer);
            world.triforceTracker.RenderAboveHolder(drawer, this);
            world.masterSwordTracker.RenderAboveHolder(drawer, this);
            world.moonPearlTracker.RenderAboveHolder(drawer, this);

            if (Debug.main?.showBotSelectedItem == true && player.isBot && selectedItem != null)
            {
                Point renderPos = GetRenderFloatPos();
                Assets.GetSprite("hud_item").Render(drawer, renderPos.x, renderPos.y - 32, HUD.GetItemSpriteIndex(this, selectedItem), ZIndex.FxGlobalAbove);
            }

            if (Debug.main?.showHitboxes == true)
            {
                FdPoint centerPos = GetCenterPos();
                drawer.DrawPixel(pos.x.intVal, pos.y.intVal, SFML.Graphics.Color.Blue, ZIndex.UIGlobal);
                drawer.DrawPixel(centerPos.x.intVal, centerPos.y.intVal, SFML.Graphics.Color.Red, ZIndex.UIGlobal);

                //collisionsInFrame.ForEach(collision => collision.DrawDebugData(drawer));
            }

            // var firstPOI = GetFirstPOI();
            // drawer.DrawPixel(firstPOI.x, firstPOI.y, SFML.Graphics.Color.Red, ZIndex.UIGlobal);
        }

        // The body is hidden from everyone, but world effects on it like burning and wading still show to all, so it's fair.
        // The shadow shows only to allies of whoever the camera follows, so spectators see what that player would
        void RenderCaped(Drawer drawer)
        {
            if (!IsBlinkedOut())
            {
                if (!shadowComponent.disabled && IsAlliedWith(world.specCharacter)) shadowComponent.Render(drawer);
                if (!burnableComponent.disabled) burnableComponent.Render(drawer);
                if (!wadeComponent.disabled) wadeComponent.Render(drawer);
            }
            poofComponent.Render(drawer);
            AllianceIndicatorRenderer.Render(drawer, this);
            RollMeterRenderer.Render(drawer, this);
            StatusMeterRenderer.Render(drawer, this);
            MiniHealthRenderer.Render(drawer, this);
            VoiceBubbleRenderer.Render(drawer, this);
        }

        public void ToggleCape()
        {
            magicCapeOn = !magicCapeOn;
            if (magicCapeOn) poofComponent.Poof();
            else poofComponent.Unpoof();
        }

        // Invuln on uncloaking, which also blocks attacking, so a caped player can't get an instant hit off and can't be hit as they appear
        public void TakeOffCape()
        {
            if (!magicCapeOn) return;
            ToggleCape();
            damagableComponent.StartAttackPreventingInvuln(DamagableComponent.RevealInvulnFrames);
        }

        public override void OnPositionChanged(FdPoint oldPos, FdPoint newPos)
        {
            if (!colliderComponent.disabled && charState is not HookshotState { IsPulling: true })
            {
                // Runs every frame, not just on moves. Frozen or stunned in the water stays so until it ends (into a swim, see ChangeState)
                if (colliderComponent.IsInTileWithTag(TileTag.Water) && charState is not LedgeJumpState and not FrozenState { inWater: true } and not StunState { inWater: true })
                {
                    if (CanSwim())
                    {
                        ChangeState(new SwimState(this));
                    }
                    else
                    {
                        ChangeState(new SwimJumpState(this, lastLandPos, false, jumpFromPos: oldPos));
                    }
                }
                // Waterfall slopes needn't be water, so a fall down them stays a swim
                else if (charState is SwimState { fallingDownWaterfall: false })
                {
                    ChangeState(new IdleState(this));
                }

                // Only fully dry spots, like pits, so respawning from the water isn't at its edge where a nudge puts them right back in.
                // Updated after the water check above, so a swim jump started there gets the spot from before this frame
                if (!IsTouchingAnyWaterTile()) lastLandPos = newPos;

                Entrance? entrance = world.entranceSystem.GetCollidingEntrance(this);
                if (entrance != null && !entrance.fall && entranceFrameCooldown == 0)
                {
                    entranceFrameCooldown = 3;
                    entrance.Enter(this);
                }
            }
        }

        // Held rather than pressed, so a direction already down when a stun or hurt ends counts instead of seeming stuck
        void UpdateBedExit(bool canMove)
        {
            if (!bedExit!.IsCharacterInBed(this))
            {
                bedExit = null;
                return;
            }
            if (canMove && bedExit.TryHopOutFromInput(this, useHeld: true))
            {
                bedExit = null;
            }
        }

        // Per axis, so diagonal pull (~1.06) stays below diagonal walk speed and can still be walked out of
        static readonly Fd PitPullSpeed = Fd.New(0, 75);
        static readonly Fd PitFallThreshold = Fd.New(1);

        // The damager's cooldown only counts down while on spikes, so stepping off and back on can't dodge or reset a tick
        void UpdateSpikes()
        {
            if (colliderComponent.disabled || colliderComponent.disableWallCollider || charState is LedgeJumpState || IsDying()) return;
            if (!zComponent.HasLanded()) return;
            if (!colliderComponent.IsInTileWithTag(TileTag.Spikes)) return;
            damagableComponent.ApplyDamage(Damagers.damagers[DamagerType.spikes], null, null);
        }

        const int CactusDamageCooldown = 60;
        // Set by last frame's move, which runs after Update
        bool ranIntoCactus;
        int lastCactusDamageFrame = -CactusDamageCooldown;

        // The cooldown is in world time, so a brief bump (i.e. a bonk) hurts as long as the last cactus hit was a while ago
        void UpdateCactus()
        {
            bool touched = ranIntoCactus;
            ranIntoCactus = false;
            if (!touched || world.frameNum - lastCactusDamageFrame < CactusDamageCooldown) return;
            if (colliderComponent.disabled || colliderComponent.disableWallCollider || charState is LedgeJumpState || IsDying()) return;
            if (damagableComponent.ApplyDamage(Damagers.damagers[DamagerType.cactus], null, null)) lastCactusDamageFrame = world.frameNum;
        }

        // Pits pull the character toward the center of the nearest 2x2 pit block and only drop them once they reach it,
        // or are entirely over pit. In a big pit the nearest block changes while walking, so its center may never be reached.
        // A roll is fast enough to skim past the center, so it drops right away, like rolling into water
        void UpdatePitPull()
        {
            if (colliderComponent.disabled || colliderComponent.disableWallCollider || charState is LedgeJumpState || IsDying()) return;

            if (!colliderComponent.IsInTileWithTag(TileTag.Pit))
            {
                // Only record fully clear positions, otherwise respawning at the pit's edge can immediately get pulled back in.
                // Water spots too for non-swimmers, i.e. mid swim jump, or they'd respawn in the water
                if (!IsTouchingAnyPitTile() && (CanSwim() || !IsTouchingAnyWaterTile())) lastNonPitPos = pos;
                return;
            }

            FdPoint colliderCenter = GetCenterPos();
            FdPoint? fallPoint = GetNearestPitFallPoint(colliderCenter);
            if (fallPoint == null) return;

            FdPoint toFallPoint = fallPoint.Value - colliderCenter;
            bool isRolling = charState is RollState { isRecovering: false };
            if (isRolling || IsFullyOverPit() || (toFallPoint.x.abs <= PitFallThreshold && toFallPoint.y.abs <= PitFallThreshold))
            {
                if (isRolling) pos += toFallPoint;
                Entrance? entrance = world.entranceSystem.GetCollidingEntrance(this);
                if (entrance != null && entrance.fall) ChangeState(new FallState(this, entrance));
                else ChangeState(new PitFallState(this, lastNonPitPos));
                return;
            }

            IncPos(new FdPoint(
                Fd.Clamp(toFallPoint.x, -PitPullSpeed, PitPullSpeed),
                Fd.Clamp(toFallPoint.y, -PitPullSpeed, PitPullSpeed)
            ));
        }

        bool IsTouchingAnyPitTile() => IsTouchingAnyTile(static tile => tile.hasPitTag);

        bool IsFullyOverPit() => !IsTouchingAnyTile(static tile => !tile.hasPitTag);

        bool IsTouchingAnyWaterTile() => IsTouchingAnyTile(static tile => tile.hasWaterTag);

        bool IsTouchingAnyTile(Func<TileData, bool> predicate)
        {
            TileData[,] tileGrid = baseLayer.tileGrid;
            IntRect rect = wallCollider.GetActorWorldShape(this).GetRect();
            int i1 = Math.Max(rect.y1 / 8, 0);
            int j1 = Math.Max(rect.x1 / 8, 0);
            int i2 = Math.Min((rect.y2 - 1) / 8, tileGrid.GetLength(0) - 1);
            int j2 = Math.Min((rect.x2 - 1) / 8, tileGrid.GetLength(1) - 1);
            for (int i = i1; i <= i2; i++)
            {
                for (int j = j1; j <= j2; j++)
                {
                    if (predicate(tileGrid[i, j])) return true;
                }
            }
            return false;
        }

        // Center of the nearest 2x2 block of pit tiles that includes a tile within one tile of the one under the collider center
        FdPoint? GetNearestPitFallPoint(FdPoint colliderCenter)
        {
            TileData[,] tileGrid = baseLayer.tileGrid;
            int rows = tileGrid.GetLength(0);
            int cols = tileGrid.GetLength(1);
            int centerX = colliderCenter.x.intVal;
            int centerY = colliderCenter.y.intVal;
            int ci = centerY / 8;
            int cj = centerX / 8;

            FdPoint? best = null;
            int bestDistSq = int.MaxValue;
            for (int i = Math.Max(ci - 2, 0); i <= Math.Min(ci + 1, rows - 2); i++)
            {
                for (int j = Math.Max(cj - 2, 0); j <= Math.Min(cj + 1, cols - 2); j++)
                {
                    if (!tileGrid[i, j].hasPitTag || !tileGrid[i, j + 1].hasPitTag || !tileGrid[i + 1, j].hasPitTag || !tileGrid[i + 1, j + 1].hasPitTag) continue;

                    int pointX = (j + 1) * 8;
                    int pointY = (i + 1) * 8;
                    int distSq = ((pointX - centerX) * (pointX - centerX)) + ((pointY - centerY) * (pointY - centerY));
                    if (distSq < bestDistSq)
                    {
                        bestDistSq = distSq;
                        best = FdPoint.FromXY(pointX, pointY);
                    }
                }
            }
            return best;
        }

        // Center of the wall collider
        public FdPoint GetCenterPos()
        {
            return pos.AddXY(CenterOffset.x, CenterOffset.y);
        }

        public GridCoords GetGridCoords()
        {
            IntShape wallColliderShape = wallCollider.GetActorWorldShape(this);
            if (wallColliderShape.IsRect())
            {
                IntRect wallColliderRect = wallColliderShape.GetRect();
                int x = wallColliderRect.x1;
                int y = wallColliderRect.y1;
                return new GridCoords((y + 4) / 8, (x + 4) / 8);
            }

            // This should never happen... consider asserting
            return new GridCoords((pos.y.intVal - 4) / 8, (pos.x.intVal - 4) / 8);
        }

        public FdPoint GetDropLandingPos(int i, int j)
        {
            IntRect wallColliderRect = wallCollider.shape.GetRect();
            return new FdPoint((j * 8) - wallColliderRect.x1, (i * 8) - wallColliderRect.y1);
        }

        public override void GetDrawboxTagsToHide(List<string> output)
        {
            output.Clear();
            output.AddRange(tagsToHide);

            if (!IsDying())
            {
                int swordLevel = charState.swungSword is ItemType swungSword ? SwordSwingState.GetSwordLevel(swungSword) : inventory.SwordLevel();
                if (charState is Emote1State emote1State && emote1State.HidesSword()) swordLevel = 0;
                switch (swordLevel)
                {
                    case 1: output.Remove("sword1"); break;
                    case 2: output.Remove("sword2"); break;
                    case 3: output.Remove("sword3"); break;
                    case 4: output.Remove("sword4"); break;
                }
                if (charState is SwordSwingState { swungSword: null }) output.Remove("fist");
                // Ledge jumps freeze the state they came from's sprite, so they keep its nocked arrow
                CharState arrowState = charState is LedgeJumpState ljs ? ljs.prevState : charState;
                if (arrowState is BowChargeState bowChargeState) output.Remove(bowChargeState.isSilver ? "arrow2" : "arrow");

                int shieldLevel = charState.heldShield is ItemType heldShield ? UseShieldState.GetShieldLevel(heldShield) : inventory.ShieldLevel();
                switch (shieldLevel)
                {
                    case 1: output.Remove("shield1"); break;
                    case 2: output.Remove("shield2"); break;
                    case 3: output.Remove("shield3"); break;
                }
            }
        }

        // Skins, mail palettes and outlines only apply to the character spritesheet, not other sprites a character can draw
        bool IsDrawingCharacterSheet()
        {
            Texture? frameTexture = spriteInstance.GetCurrentFrame().texture ?? sprite.texture;
            return frameTexture == Assets.defaultSkin.texture;
        }

        public override OutlineStyle? GetOutlineStyle()
        {
            int mailLevel = inventory.MailLevel();
            if (mailLevel == 0 || !IsDrawingCharacterSheet()) return null;

            return OutlineStyle.Get(mailLevel == 2 ? Colors.RedMailOutline : Colors.BlueMailOutline);
        }

        public override Character? GetOwnerCharacter()
        {
            return this;
        }

        public override Texture? GetOverrideTexture()
        {
            return IsDrawingCharacterSheet() ? skin.texture : null;
        }

        public override ShaderInstance? GetPaletteShaderInstance()
        {
            int mailLevel = inventory.MailLevel();
            // Bunny fur shares the hand slot's color
            int gloveLevel = bunnyComponent.isBunny ? 0 : inventory.GloveLevel();
            if ((mailLevel == 0 && gloveLevel == 0) || !IsDrawingCharacterSheet()) return null;

            return skin.GetPaletteShaderInstance(mailLevel, gloveLevel);
        }

        // Until we explicitly need multiple shaders, stick with only one now, since it's not simple to support (SFML only supports one shader per draw call)
        // Stuff like outlines can be "faked" by drawing character with offset and filled shader 4-8 times around
        public override ShaderInstance? GetShaderInstance()
        {
            ShaderInstance? baseShaderInstance = base.GetShaderInstance();
            if (baseShaderInstance != null)
            {
                return baseShaderInstance;
            }

            if (charState is FrozenState)
            {
                return Assets.GetShaderInstance("frozen");
            }
            // Alternates per rendered frame, not per step, so the flash still shows when several steps run per rendered frame
            if (charState is EtherState etherState && etherState.IsFlashing() && Game.frameCount % 2 == 0)
            {
                return Assets.GetShaderInstance("invert");
            }
            return null;
        }

        // Throbs while health or magic refills. Each pulse is about as long as the life refill and heart sounds (~0.28s)
        const int HealGlowPulseFrames = 16;
        const int HealGlowMaxAlpha = 160;
        // Alpha is snapped to a few levels, since each color needs its own cached silhouette shader instance
        const int HealGlowAlphaSteps = 8;
        int healGlowFrame = -1;
        Color healGlowColor;
        // Small heals (a heart piece, a bed's tick) can start and finish within one stat update, before IsChanging could ever see them
        bool healthGainedThisFrame;
        bool magicGainedThisFrame;

        public void OnStatGained(StatType statType)
        {
            if (statType == StatType.Health) healthGainedThisFrame = true;
            else if (statType == StatType.Magic) magicGainedThisFrame = true;
        }

        void UpdateHealGlow()
        {
            bool healingHealth = health.IsHealGlowing() || healthGainedThisFrame;
            bool healingMagic = magic.IsHealGlowing() || magicGainedThisFrame;
            healthGainedThisFrame = false;
            magicGainedThisFrame = false;

            if (healGlowFrame >= 0 && ++healGlowFrame >= HealGlowPulseFrames) healGlowFrame = -1;
            if (IsDying())
            {
                healGlowFrame = -1;
                return;
            }

            if (healingHealth && healingMagic) StartHealGlowPulse(Colors.HealBothGlow);
            else if (healingHealth) StartHealGlowPulse(Colors.HealHealthGlow);
            else if (healingMagic) StartHealGlowPulse(Colors.HealMagicGlow);
        }

        // A pulse in progress keeps its color, so a heal that ends or starts mid-pulse doesn't change it partway
        void StartHealGlowPulse(Color color)
        {
            if (healGlowFrame >= 0) return;
            healGlowFrame = 0;
            healGlowColor = color;
        }

        static readonly Color RollIntangibleFlashColor = new(255, 255, 255, 56);

        public override ShaderInstance? GetOverlayShaderInstance()
        {
            if (charState is RollState rollState && rollState.IsIntangibleFlashing()) return SilhouetteShader.Get(RollIntangibleFlashColor);
            if (healGlowFrame < 0) return null;
            float intensity = MathF.Sin(MathF.PI * healGlowFrame / HealGlowPulseFrames);
            int step = (int)MathF.Round(intensity * HealGlowAlphaSteps);
            if (step <= 0) return null;
            Color color = healGlowColor;
            color.A = (byte)(HealGlowMaxAlpha * step / HealGlowAlphaSteps);
            return SilhouetteShader.Get(color);
        }

        public BlockDir GetSwordBlockDir()
        {
            return ToWorldBlockDir(sprite.blockDirs.sword);
        }

        public BlockDir GetShieldBlockDir()
        {
            return ToWorldBlockDir(sprite.blockDirs.shield);
        }

        BlockDir ToWorldBlockDir(BlockDir spriteDir)
        {
            if (spriteDir == BlockDir.Facing)
            {
                return dir switch
                {
                    Direction.Up => BlockDir.Up,
                    Direction.Left => BlockDir.Left,
                    Direction.Right => BlockDir.Right,
                    _ => BlockDir.Down,
                };
            }
            if (xDir == -1 && spriteDir is BlockDir.Left or BlockDir.Right) return BlockDirTable.Opposite(spriteDir);
            return spriteDir;
        }

        // Whether an attack travelling this way (i.e. a projectile's velocity) hits the front of the shield. It counts as coming from
        // whichever cardinal dir it's closest to, or either one on an exact diagonal
        public bool ShieldBlocksTravel(FdPoint vel)
        {
            return GetShieldBlockDir() switch
            {
                BlockDir.Any => true,
                BlockDir.Down => vel.y < 0 && vel.x.abs <= vel.y.abs,
                BlockDir.Up => vel.y > 0 && vel.x.abs <= vel.y.abs,
                BlockDir.Left => vel.x > 0 && vel.y.abs <= vel.x.abs,
                BlockDir.Right => vel.x < 0 && vel.y.abs <= vel.x.abs,
                _ => false,
            };
        }

        // Timed shove from a melee block, on top of whatever movement the current state does
        public void StartBlockPush(FdPoint pushVel, int frames)
        {
            blockPushVel = pushVel;
            blockPushFrames = frames;
        }

        // Movement the character didn't choose, i.e. knockback or recoil. Unlike a plain IncPos, CharMoveStrategy nudges it along walls
        // and around corners like walking. Doesn't count toward ledge jumps or switch the sprite to its _move variant
        public void PushMove(FdPoint amount)
        {
            if (amount.IsZero()) return;
            pushMoveAmount += amount;
            IncPos(amount);
        }

        public override void OnActorCollision(ActorCollision collision)
        {
            base.OnActorCollision(collision);
            charState.OnActorCollision(collision);

            // Pickup-like interactions only use the body's wall collider, so swords and other attack hitboxes can't trigger them
            if (!collision.mine.collider.isWallCollider) return;

            if (!charState.banPickups && collision.other.actor.GetComponent<CollectableComponent>() is CollectableComponent cc
                && !(IsBotOrTakeover() && collision.other.actor is Collectable collectable && collectable.IsRecentTossBotsLeave(this)))
            {
                cc.Collect(this);
            }

            if (collision.other.actor is BigFairy bigFairy)
            {
                bigFairy.Heal(this);
            }

            // Picked up only once the state change succeeds (it fails for bunnies), otherwise the bird would fly off showing a character it doesn't have
            if (charState is IdleState && collision.other.actor is FluteBird fluteBird && fluteBird.carriedChar == null &&
                ChangeState(new FluteBirdState(this, fluteBird)))
            {
                fluteBird.PickupChar(this);
            }
        }

        public override void OnTileCollision(TileCollision collision)
        {
            base.OnTileCollision(collision);
            charState.OnTileCollision(collision);

            TileInstance tileInstance = collision.other.tileInstance;
            if (tileInstance.tileData.HasTag(TileTag.Cactus)) ranIntoCactus = true;
            TileClumpInstance? tileClumpInstance = tileInstance.GetTileClumpInstanceFromTag(TileClumpTags.Door);
            if (tileClumpInstance != null && IsFacingAndCloseToTileClump(tileClumpInstance.Value, GetDoorOpenMaxDistFromCenter(tileClumpInstance.Value)))
            {
                OpenDoor(tileClumpInstance.Value);
            }
        }

        int GetDoorOpenMaxDistFromCenter(TileClumpInstance tileClumpInstance)
        {
            const int DoorOpenMaxDistFromCenterX = 8;
            const int DoorOpenMaxDistFromCenterY = 4;
            const int BotDoorInteractionPadding = 4;
            bool facingVertically = dir == Direction.Up || dir == Direction.Down;

            if (IsBotOrTakeover())
            {
                int doorSize = facingVertically ? tileClumpInstance.GetPixelWidth() : tileClumpInstance.GetPixelHeight();
                return doorSize / 2 + BotDoorInteractionPadding;
            }
            return facingVertically ? DoorOpenMaxDistFromCenterX : DoorOpenMaxDistFromCenterY;
        }

        public void OpenDoor(TileClumpInstance tileClumpInstance)
        {
            PlaySound("door open");
            baseLayer.TransformTileClump(tileClumpInstance);
        }

        public bool IsFacingAndCloseToTileClump(TileClumpInstance tileClumpInstance, int? maxDistFromCenterOverride = null)
        {
            FdPoint tileClumpCenterPos = tileClumpInstance.GetCenterPos();
            FdPoint centerPos = GetCenterPos();

            if (dir == Direction.Up || dir == Direction.Down)
            {
                int distFromCenter = Math.Abs((tileClumpCenterPos.x - centerPos.x).intVal);
                int maxDistFromCenter = maxDistFromCenterOverride ?? tileClumpInstance.GetPixelWidth() / 2;
                if (distFromCenter <= maxDistFromCenter)
                {
                    if (dir == Direction.Up) return tileClumpCenterPos.y < centerPos.y;
                    else return tileClumpCenterPos.y > centerPos.y;
                }
            }
            else
            {
                int distFromCenter = Math.Abs((tileClumpCenterPos.y - centerPos.y).intVal);
                int maxDistFromCenter = maxDistFromCenterOverride ?? tileClumpInstance.GetPixelHeight() / 2;
                if (distFromCenter <= maxDistFromCenter)
                {
                    if (dir == Direction.Left) return tileClumpCenterPos.x < centerPos.x;
                    else return tileClumpCenterPos.x > centerPos.x;
                }
            }

            return false;
        }

        // behindLeeway: how many px past the character's pos (behind it, along the facing axis) centerPos can be and still count as faced
        public bool IsFacingAndCloseToPos(FdPoint centerPos, int pixelWidth, int pixelHeight, int behindLeeway)
        {
            int distFromCenter;
            if (dir == Direction.Up || dir == Direction.Down)
            {
                distFromCenter = Math.Abs((centerPos.x - pos.x).intVal);
                int overrideThreshold = pixelWidth / 2;
                
                if (distFromCenter <= overrideThreshold)
                {
                    if (dir == Direction.Up) return centerPos.y <= pos.y + behindLeeway;
                    else return centerPos.y >= pos.y - behindLeeway;
                }
            }
            else
            {
                distFromCenter = Math.Abs((centerPos.y - pos.y).intVal);
                int overrideThreshold = pixelHeight / 2;
                
                if (distFromCenter <= overrideThreshold)
                {
                    if (dir == Direction.Left) return centerPos.x <= pos.x + behindLeeway;
                    else return centerPos.x >= pos.x - behindLeeway;
                }
            }

            return false;
        }

        public void MoveCode(InputMoveData moveData)
        {
            FdPoint moveAmount = moveData.moveAmount;

            string footstepSound = "";
            RollState? rollState = charState as RollState;
            if (moveAmount.IsNonZero() && charState is not SwimState && rollState?.playedFootstep != true)
            {
                if (moveAmount.y != 0 && colliderComponent.IsInTileWithTag(TileTag.Stair))
                {
                    footstepSound = "walk stair";
                }
                else if (colliderComponent.IsInTileWithTag(TileTag.ShallowWater))
                {
                    footstepSound = "walk water";
                }
                else if (colliderComponent.IsInTileWithTag(TileTag.TallGrass))
                {
                    footstepSound = "walk grass";
                }

                if (footstepSound != "" && rollState != null)
                {
                    rollState.playedFootstep = true;
                    PlaySound(footstepSound);
                }
                else if (footstepSound != "")
                {
                    int dashFootstepTime = footstepSound == "walk grass" ? 7 : 4;
                    int maxFootstepTime = charState is DashState ? dashFootstepTime : 15;
                    footstepTime = Math.Min(footstepTime, maxFootstepTime) - 1;
                    if (footstepTime <= 0)
                    {
                        footstepTime = maxFootstepTime;
                        PlaySound(footstepSound);
                    }
                }
            }
            else if (footstepTime > 0)
            {
                footstepTime--;
            }

            if (Debug.main != null)
            {
                moveAmount *= Debug.main.GetCharSpeedModifier(this);
            }

            if (!moveAmount.IsZero())
            {
                IncPos(moveData.moveAmount);
            }
        }

        public override bool IsVisible()
        {
            if (!charState.visible) return false;
            return base.IsVisible();
        }

        public override bool IsBlinkedOut()
        {
            // Same flicker as hurt invuln, see DamagableComponent.BlinksActorOut
            if (charState is WhirlpoolState && Game.frameCount / 2 % 2 != 0) return true;
            return base.IsBlinkedOut();
        }

        public void ChangeMapSection(Entrance startEntrance, Entrance endEntrance)
        {
            FdPoint charOffsetFromEntrance = FdPoint.Zero;
            if (startEntrance.useOffset && !startEntrance.centerExit)
            {
                charOffsetFromEntrance = startEntrance.pos.DirTo(pos);
                if (startEntrance.enterDir == Direction.Left || startEntrance.enterDir == Direction.Right) charOffsetFromEntrance.x = 0;
                if (startEntrance.enterDir == Direction.Up || startEntrance.enterDir == Direction.Down) charOffsetFromEntrance.y = 0;
            }

            WorldSection startSection = section;
            FdPoint startPos = pos;
            WorldSection endSection = world.sections.First(section => section.name == endEntrance.sectionName);
            MoveToSection(endSection, endEntrance.pos + GetEntranceExitOffset(endEntrance).ToFdPoint() + charOffsetFromEntrance);

            for (int i = 0; i < startSection.bees.Count && !startEntrance.fall; i++)
            {
                startSection.bees[i].TryFollowOwnerThroughEntrance(this, startPos, section, pos);
            }

            charMusic.baseMusicName = section.defaultMusicName;

            // Fall entrances start it on landing instead (see LandState)
            if (!startEntrance.fall)
            {
                // Don't let attacks persist when transitioning to new map section, including ones started on the very frame of crossing
                // Otherwise someone could barge through with an attack already going and hit whoever's on the other side with no time to react
                if (charState is DashChargeState or DashState or SwordSwingState or SpinAttackChargeState or SpinAttackState or PokeState
                    or BowChargeState or BowState or HammerState or FireRodState or IceRodState or LampState or MagicPowderState
                    or BoomerangState or HookshotState)
                {
                    ChangeState(new IdleState(this));
                }
                StartEntranceInvuln();
            }
        }

        // Brings carried children along. Callers handle music
        public void MoveToSection(WorldSection newSection, FdPoint newPos)
        {
            WorldSection oldSection = section;

            oldSection.RemoveActor(this);
            section = newSection;

            pos = newPos;
            section.AddActor(this);

            foreach (Actor child in parentComponent.children)
            {
                oldSection.RemoveActor(child);
                section.AddActor(child);
                child.pos = parentComponent.GetChildPosition(child);
            }

            // Left behind, it would keep homing in on this character's new position from the old section
            DestroyBoomerangs();
            lastNonPitPos = newPos;
            // A whirlpool exit is deep water: respawning there from a swim jump (i.e. turned bunny) would land back in it, invulnerable, forever
            if (newSection != oldSection || !IsTouchingAnyWaterTile()) lastLandPos = newPos;
        }

        public void DestroyBoomerangs()
        {
            for (int i = 0; i < boomerangs.Count; i++)
            {
                boomerangs[i].DestroySelf();
            }
            boomerangs.Clear();
        }

        public Boomerang? GetBoomerang(InventoryItem item)
        {
            for (int i = 0; i < boomerangs.Count; i++)
            {
                if (boomerangs[i].item == item && !boomerangs[i].isDestroyed) return boomerangs[i];
            }
            return null;
        }

        public CaneBlock? GetCaneBlock(InventoryItem item)
        {
            for (int i = 0; i < caneBlocks.Count; i++)
            {
                if (caneBlocks[i].item == item && !caneBlocks[i].isDestroyed) return caneBlocks[i];
            }
            return null;
        }

        public void AddCaneBlock(CaneBlock caneBlock)
        {
            caneBlocks.RemoveAll(static block => block.isDestroyed);
            caneBlocks.Add(caneBlock);
        }

        public void SplitCaneBlock(InventoryItem item)
        {
            GetCaneBlock(item)?.Split();
        }

        public void BreakCaneBlock(InventoryItem item)
        {
            GetCaneBlock(item)?.Break();
        }

        public void BreakCaneBlocks()
        {
            for (int i = 0; i < caneBlocks.Count; i++)
            {
                caneBlocks[i].Break();
            }
            caneBlocks.Clear();
        }

        // Measured from the last time it was granted, so hopping back and forth between entrances can't chain it
        public const int EntranceInvulnCooldownFrames = 2 * 60;
        int lastEntranceInvulnFrame = -EntranceInvulnCooldownFrames;

        // Invuln after changing map sections, so campers at the other side of an entrance can't get a cheap shot in before you can react
        public void StartEntranceInvuln()
        {
            // Attacking stays blocked during the cooldown, or hopping back through would allow an instant hit on arrival
            if (world.frameNum - lastEntranceInvulnFrame < EntranceInvulnCooldownFrames)
            {
                damagableComponent.PreventAttack(DamagableComponent.RevealInvulnFrames);
                return;
            }
            lastEntranceInvulnFrame = world.frameNum;
            damagableComponent.StartAttackPreventingInvuln(DamagableComponent.RevealInvulnFrames);
        }

        // Prevents attacking so pits/water can't be exploited for invuln frames at the cost of only low damage
        public void StartHazardRespawnInvuln()
        {
            damagableComponent.StartAttackPreventingInvuln(60);
        }

        // Covers the sword and boots too, not just the selected item
        public bool CanUseItems()
        {
            return !bunnyComponent.isBunny && !damagableComponent.preventAttack;
        }

        public bool CanUseItem(ItemType itemType)
        {
            return Items.items[itemType].usableAsBunny ? !damagableComponent.preventAttack : CanUseItems();
        }

        // Button mashing tires the character out: past the first few, each swing right after the last adds to the wait before the next, up to
        // a cap. Slower swings, like walking through grass cutting it, never add any and wear it off, as does time spent past the wait
        const int RapidSwingFrames = 8;
        const int FreeSwings = 2;
        const int SwingCooldownPerFatigue = 1;
        const int MaxSwingCooldown = 10;
        const int MaxSwingFatigue = FreeSwings + (MaxSwingCooldown / SwingCooldownPerFatigue);
        const int SwingFatigueRecoveryFrames = 10;
        int swingFatigue;
        int swingReadyFrame;

        public bool IsSwingReady()
        {
            return world.frameNum >= swingReadyFrame;
        }

        public void AddSwingFatigue()
        {
            int framesSinceReady = world.frameNum - swingReadyFrame;
            if (framesSinceReady < RapidSwingFrames)
            {
                swingFatigue = Math.Min(swingFatigue + 1, MaxSwingFatigue);
            }
            else
            {
                int recovered = Math.Max(framesSinceReady / SwingFatigueRecoveryFrames, 1);
                swingFatigue = Math.Max(swingFatigue - recovered, 0);
            }
        }

        public void StartSwingCooldown()
        {
            swingReadyFrame = world.frameNum + (Math.Max(swingFatigue - FreeSwings, 0) * SwingCooldownPerFatigue);
        }

        // Px between the wall collider and the entrance rect after exiting
        const int EntranceExitClearance = 2;

        // Offset from the wall collider's actual bounds, since it isn't centered on pos. A flat offset spawned the character on or inside the entrance bounds
        IntPoint GetEntranceExitOffset(Entrance entrance)
        {
            if (entrance.land) return IntPoint.Zero;

            IntRect entranceRect = IntRect.CreateWHCentered(0, 0, entrance.worldRect.w, entrance.worldRect.h);
            IntRect colliderRect = wallCollider.shape.GetRect();
            return entrance.enterDir switch
            {
                Direction.Up => new IntPoint(0, entranceRect.y1 - colliderRect.y2 - EntranceExitClearance),
                Direction.Down => new IntPoint(0, entranceRect.y2 - colliderRect.y1 + EntranceExitClearance),
                Direction.Left => new IntPoint(entranceRect.x1 - colliderRect.x2 - EntranceExitClearance, 0),
                Direction.Right => new IntPoint(entranceRect.x2 - colliderRect.x1 + EntranceExitClearance, 0),
                _ => IntPoint.Zero,
            };
        }

        public void ChangeSectionDebug(string sectionName, FdPoint pos)
        {
            this.pos = pos;

            if (section.name == sectionName) return;
            section.RemoveActor(this);
            section = world.sections.First(section => section.name == sectionName);
            section.AddActor(this);
        }

        public void AddErrorText(string errorText)
        {
            if (this == world.mainCharacter)
            {
                world.hud.SetAlert1(errorText, 180);
                Game.PlaySound("error");
            }
        }

        public bool ChangeState(CharState newState)
        {
            // Nothing stands on deep water. A state that ends there (a thaw, a stun, the hurt from a shattered freeze) goes back to
            // swimming, or bounces back to land like walking in without flippers
            if (newState is IdleState && IsOnDeepWater())
            {
                bool wasInWater = charState is FrozenState { inWater: true } or StunState { inWater: true };
                newState = CanSwim() ? new SwimState(this, splash: !wasInWater) : new SwimJumpState(this, lastLandPos, true);
            }

            CharState oldState = charState;
            string changeToError = newState.GetChangeToError();
            if (changeToError != "")
            {
                AddErrorText(changeToError);
                return false;
            }

            if (!oldState.CanChangeTo(newState))
            {
                return false;
            }

            if (!newState.canEnterAsBunny && bunnyComponent.bunnyTime > 0)
            {
                return false;
            }

            if (newState.statusEffect && world.frameNum - statusEffectExitFrame < StatusEffectCooldown)
            {
                return false;
            }

            if (oldState == null || newState.CanChangeFrom(oldState))
            {
                charState.newState = newState;
                // A ledge jump suspends the state it came from rather than exiting it. The jump either resumes it on landing,
                // or runs its OnExit itself if it ends some other way (see LedgeJumpState.OnExit)
                bool suspending = newState is LedgeJumpState ljs && ljs.prevState == charState;
                if (!suspending)
                {
                    charState.OnExit();
                }
                charState = newState;
                directionComponent.SetDisableFlipX(charState.disableFlipX);
                baseSpriteName = charState.baseSpriteName;
                // In some cases like ledge jump transition to prev state, the state we change to already exists.
                // Detect with time and don't run OnEnter() again since that should only run once
                if (charState.time == 0)
                {
                    charState.OnEnter();
                    if (charState.enterVoiceSound != "") PlayVoice(charState.enterVoiceSound);
                }
                if (charState.bunnyImmune)
                {
                    bunnyComponent.Unbunnify();
                }
                if (charState.immuneToBurn)
                {
                    burnableComponent.Extinguish();
                }
                if (magicCapeOn && !charState.keepsCape)
                {
                    ToggleCape();
                    // A bonk is short enough to attack right out of otherwise
                    if (charState is BonkState) damagableComponent.PreventAttack(DamagableComponent.RevealInvulnFrames);
                }
                return true;
            }

            return false;
        }

        static readonly int BlueMailDamageReduction = Damager.GetDamageFromStr("0.5");
        static readonly int RedMailDamageReduction = Damager.GetDamageFromStr("1");
        static readonly int MinMailReducedDamage = Damager.GetDamageFromStr("0.5");
        static readonly int FairyReviveHealth = Damager.GetDamageFromStr("0.5");
        // The least the HUD can show, and what all damage goes in steps of
        static readonly int OneShotProtectionHealth = Damager.GetDamageFromStr("0.5");
        int fairyRevivedFrame = -1;
        const int FairyReviveStaggerFrames = 12;
        const int StatusEffectCooldown = 15;
        public int statusEffectExitFrame = -StatusEffectCooldown;
        // Long enough ago that a character's first roll is fully rested
        public int rollExitFrame = int.MinValue / 2;
        public int rollFatigue;
        // Roll has been held since the last roll started, so holding it keeps rolling
        public bool rollHeldSinceRoll;
        public int whirlpoolExitFrame = -Whirlpool.ReentryCooldownFrames;
        public BedExit? bedExit;

        // Mail never blocks a hit entirely: damage can't go below 0.5, and hits already that weak are unchanged
        int GetMailReducedDamage(int damage)
        {
            int reduction = inventory.MailLevel() switch
            {
                2 => RedMailDamageReduction,
                1 => BlueMailDamageReduction,
                _ => 0,
            };
            return Math.Max(damage - reduction, Math.Min(damage, MinMailReducedDamage));
        }

        public int GetFinalDamage(int damage)
        {
            if (Debug.main?.oneShotKill == true) return 100;
            return GetMailReducedDamage(damage);
        }

        // damage is the final damage, after mail
        public int GetHealthAfterHit(int healthBefore, int damage, DamagerType damagerType)
        {
            int healthAfter = Math.Max(healthBefore - damage, 0);
            // Starting with 1 heart is a sudden death setup, where one hit is meant to kill
            bool isSuddenDeath = startMaxHealth <= Damager.GetDamageFromStr("1");
            if (PlaytestFlags.OneShotProtection && !isSuddenDeath && healthAfter == 0 && healthBefore == health.maxValue && damagerType != DamagerType.debugKill && Debug.main?.oneShotKill != true)
            {
                return OneShotProtectionHealth;
            }
            return healthAfter;
        }

        // State-dependent checks, run both when a hit is queued and again when it resolves, since the state may have changed in between
        public bool CanReceiveHitNow(Damager damager)
        {
            if (IsDying()) return false;
            if (charState.IsIntangibleTo(damager)) return false;
            if (BlocksHit(damager)) return false;
            if (bryanaRing != null && !IsEnvironmentDamage(damager.damagerType)) return false;
            // Area attacks like quake find characters without colliders, so this has to be checked here too
            if (charState is BushHideState hiding && !IsEnvironmentDamage(damager.damagerType) && !hiding.CanBeHitBy(damager)) return false;
            return true;
        }

        public bool IsHiddenInBush() => charState is BushHideState;

        // Asleep, hopping in or out, or knocked out of sleep and left standing in it
        public TileClumpInstance? GetBed()
        {
            if (charState is SleepState sleeping) return sleeping.bed;
            if (charState is BedHopState hopping) return hopping.bed;
            return bedExit?.bed;
        }

        // Unlike intangibility, attacks don't pass through but get blocked like a shield would, see ActorCollision.IsBodyBlock and ShieldableComponent
        public bool BlocksHit(Damager damager)
        {
            if (!charState.blocksHits || IsEnvironmentDamage(damager.damagerType)) return false;
            if (charState is FrozenState && (damager.hitFrozen || damager.meltsFrozen)) return false;
            return true;
        }

        public bool IsMeltedBy(Damager damager) => charState is FrozenState && damager.meltsFrozen;

        // Protections against attacks, like the Bryana ring, still let these hurt
        public static bool IsEnvironmentDamage(DamagerType damagerType)
        {
            return damagerType is DamagerType.pit or DamagerType.water or DamagerType.storm or DamagerType.stormBunnifier or DamagerType.debugKill;
        }

        // Pits/water always deal their set damage, ignoring invuln and mail, so they can't be used to get invuln frames for free
        public static bool IsHazardDamage(DamagerType damagerType)
        {
            return damagerType is DamagerType.pit or DamagerType.water;
        }

        // Called by DamageResolver at the end of the frame for every queued hit that wasn't blocked by a tiebreak
        public void ApplyPendingHit(PendingHit hit)
        {
            if (!CanReceiveHitNow(hit.damager)) return;

            // Checked again here, since a hit queued before a same-frame freeze still melts it
            if (hit.melts || IsMeltedBy(hit.damager))
            {
                // Already thawed or shattered this frame means there's nothing left to melt
                if (charState is FrozenState)
                {
                    ChangeState(new IdleState(this));
                    damagableComponent.meltGraceTime = DamagableComponent.MeltGraceFrames;
                }
                return;
            }

            (charState as IdleState)?.InterruptHoldToUse();
            if (charState is ConsumeState) ChangeState(new IdleState(this));

            Damager damager = hit.damager;
            Character? attacker = hit.attacker;
            FdPoint recoilUnitVec = hit.recoilUnitVec;
            damagableComponent.lastAttacker = attacker ?? damagableComponent.lastAttacker;
            if (!IsHazardDamage(damager.damagerType)) damager.damage = GetFinalDamage(damager.damage);

            if (damager.damage > 0)
            {
                if (attacker != null && attacker != this) damagableComponent.lastHitByEnemyFrame = world.frameNum;
                health.DeductImmediate(health.value - GetHealthAfterHit(health.value, damager.damage, damager.damagerType));
                if (charState is FrozenState fs && damager.hitFrozen)
                {
                    fs.shatter = true;
                    // Knocked back like any hurt, so they can't counter right as they're freed. The pendant of courage holds them in place if it blocks flinches
                    if (PlaytestFlags.PendantOfCourageBlocksFlinch && inventory.HasItem(ItemType.greenPendant)) recoilUnitVec = FdPoint.Zero;
                }
                if (health.value <= 0)
                {
                    if (Debug.main?.unkillable == true)
                    {
                        health.value = health.maxValue;
                        OnHurt(damager.flinch, recoilUnitVec);
                    }
                    // Further killing blows in the same frame clamp too, since hits queued this frame skipped the invuln check
                    else if (fairyRevivedFrame == world.frameNum || TryUseFairy())
                    {
                        health.value = FairyReviveHealth;
                        OnHurt(damager.flinch, recoilUnitVec);
                        // Even for killers that don't flinch, like the storm
                        damagableComponent.hurtInvulnTime = 60;
                    }
                    else
                    {
                        health.value = 0;
                        Die(damager.damagerType);
                    }
                }
                else
                {
                    OnHurt(damager.flinch, recoilUnitVec);
                }
            }

            if (damager.burnTime > 0)
            {
                burnableComponent.Burn(damager.burnTime, damager.damagerType, attacker);
            }
            else if (damager.bunnyTime > 0)
            {
                bunnyComponent.Bunnify(damager.bunnyTime, attacker);
            }
            // Can't restart a stun in progress, or repeated boomerang or hookshot hits (which do no damage, so grant no invuln) could stun
            // someone indefinitely. Quake restarts its own stun separately
            else if (damager.stun && charState is not StunState)
            {
                ChangeState(new StunState(this, recoilUnitVec));
            }
            else if (damager.freezeTime > 0)
            {
                ChangeState(new FrozenState(this, damager.freezeTime));
            }
            else if (damager.knockback && !HasSuperArmor())
            {
                PlaySound("enemy hit");
                ChangeState(new PunchedState(this, recoilUnitVec));
            }
        }

        void OnHurt(bool flinch, FdPoint recoilUnitVec)
        {
            PlayVoice("hurt");
            if (!flinch) return;
            damagableComponent.hurtInvulnTime = 60;
            if (!HasSuperArmor())
            {
                ChangeState(new HurtState(this, recoilUnitVec));
            }
        }

        public bool CanFairyRevive()
        {
            return inventory.HasItem(ItemType.bottledFairy);
        }

        // A killing blow leaves the character at half a heart instead, then heals them like a fairy pickup without locking input
        bool TryUseFairy()
        {
            if (!inventory.TransformFirstItem(ItemType.bottledFairy, ItemType.emptyBottle)) return false;
            int fairyCount = 1;
            if (PlaytestFlags.ReviveUsesAllFairies)
            {
                while (inventory.TransformFirstItem(ItemType.bottledFairy, ItemType.emptyBottle)) fairyCount++;
            }
            fairyRevivedFrame = world.frameNum;
            PlaySound("fairy");
            // The bottles all empty now, but the fairies come out one after another
            for (int i = 0; i < fairyCount; i++)
            {
                new FairyReviveAnim(this, i * FairyReviveStaggerFrames);
            }
            // Ended now, since its exit cancels any refill in progress, including this one
            if (charState is PotionState) ChangeState(new IdleState(this));
            health.value = FairyReviveHealth;
            health.AddOverTime(Fairy.HealthGain * fairyCount);
            return true;
        }

        public void Collect(CollectableComponent cc)
        {
            if (cc.healthGain == -1) health.FillMax();
            else if (cc.healthGain > 0)
            {
                // A recovery heart heals its heart at once. A fairy's bigger heal refills over time
                if (cc.actor is Fairy)
                {
                    PlaySound("fairy");
                    health.AddOverTime(cc.healthGain);
                }
                else
                {
                    PlaySound("heart");
                    health.AddImmediate(cc.healthGain);
                }
            }

            if (cc.magicGain == -1) magic.FillMax();
            else if (cc.magicGain > 0) magic.AddOverTime(cc.magicGain);

            if (cc.rupeeGain == -1) rupees.FillMax();
            else if (cc.rupeeGain > 0)
            {
                int taken = GetAmountTaken(rupees, cc.rupeeGain, PlaytestFlags.RupeePickupsNeedRoom);
                rupees.AddOverTime(taken);
                cc.rupeeGain -= taken;
            }

            if (cc.arrowGain > 0)
            {
                PlaySound("heart");
                int taken = GetAmountTaken(arrows, cc.arrowGain, PlaytestFlags.ArrowPickupsNeedRoom);
                arrows.AddImmediate(taken);
                cc.arrowGain -= taken;
            }
        }

        static int GetAmountTaken(Stat stat, int gain, bool needsRoom)
        {
            return needsRoom ? Math.Min(gain, stat.maxValue - stat.GetTargetValue()) : gain;
        }

        // False if every resource the pickup gives is full and its playtest flag leaves full pickups on the ground
        public bool CanCollect(CollectableComponent cc)
        {
            if (cc.healthGain != 0 && HasRoom(health, PlaytestFlags.HealthPickupsNeedRoom)) return true;
            if (cc.magicGain != 0 && HasRoom(magic, PlaytestFlags.MagicPickupsNeedRoom)) return true;
            if (cc.rupeeGain != 0 && HasRoom(rupees, PlaytestFlags.RupeePickupsNeedRoom)) return true;
            if (cc.arrowGain != 0 && HasRoom(arrows, PlaytestFlags.ArrowPickupsNeedRoom)) return true;
            return cc.healthGain == 0 && cc.magicGain == 0 && cc.rupeeGain == 0 && cc.arrowGain == 0;
        }

        static bool HasRoom(Stat stat, bool needsRoom)
        {
            return !needsRoom || stat.GetTargetValue() < stat.maxValue;
        }

        public bool CanSwim()
        {
            return inventory.HasItem(ItemType.flippers) && !bunnyComponent.isBunny;
        }

        // Where a character that can't swim is put back after ending up in deep water
        public FdPoint lastLandPos;
        // World frame this character's melee attack or shield last clanged off another's (see CharState.StartMeleeBlock). Two bots' swords
        // can clang forever without either taking damage, which BotStuckTracker counts as fighting rather than stuck
        public int lastMeleeBlockFrame = -1;

        public bool IsOnDeepWater()
        {
            return colliderComponent != null && !colliderComponent.disabled && colliderComponent.IsInTileWithTag(TileTag.Water);
        }

        public FdPoint GetOverworldPos()
        {
            return section.GetMainSectionPos(pos);
        }

        public bool Die(DamagerType damagerType)
        {
            bool isHazardVanishDeath = IsHazardDamage(damagerType);
            // Credit the last attacker rather than the direct one, since that's null for non-character sources like storm
            Character? killer = damagableComponent.lastAttacker;
            if (WillRespawnOnDeath()) return ChangeState(new RespawnState(this, damagerType, killer, vanish: isHazardVanishDeath));
            return ChangeState(new DieState(this, damagerType, killer, vanish: isHazardVanishDeath));
        }

        // Training respawns everyone, so the match never ends. "Respawn if bots remain" respawns players while any bot is still in the running
        public bool WillRespawnOnDeath()
        {
            if (world.training != null) return true;
            if (!world.IsRespawnIfBotsRemainOn() || player.isBot) return false;
            // Bots killed this frame still count, so who respawns doesn't depend on the order this frame's hits apply in
            return world.AnyBotsCompeting(includeDiedThisFrame: true);
        }

        // A respawning character counts as alive, since it's still in the match. See IsDying to also leave those out
        public bool IsAlive()
        {
            if (charState is DieState ds && ds.state == 1) return false;
            return true;
        }

        // Real deaths and fake ones that respawn
        public bool IsDying()
        {
            return charState is DeathState;
        }

        public bool IsRespawning()
        {
            return charState is RespawnState;
        }

        // Still in the running for the win. Unlike IsAlive, excludes characters that are dying but still visible
        public bool IsCompeting()
        {
            return charState is not DieState;
        }

        // A character's inputs won't matter in match anymore if this returns true. World.Update zeroes its inputs from then on
        public bool NoMoreInputs()
        {
            if (world.gameMode.IsWinPresented())
            {
                return true;
            }

            if (charState is DieState || charState is WinState)
            {
                // Add a small buffer for one-frame state transition corner case (i.e. possibly pressing drop item right when Die state is entered?)
                return charState.time > 3;
            }
            return false;
        }

        public bool IsMainChar()
        {
            return this == world.mainCharacter;
        }

        public bool IsAlliedWith(Character other)
        {
            return alliance == other.alliance;
        }

        public bool IsSpecChar()
        {
            return this == world.specCharacter;
        }

        public bool IsBotOrTakeover()
        {
            return player.isBot || botTakeover;
        }

        // The pendant of courage halves stun, bunny and freeze times
        public int ScaleStatusEffectTime(int frames)
        {
            // Never rounds down to 0, which would leave a bunnify with no time to wear off
            return inventory.HasItem(ItemType.greenPendant) && frames > 1 ? frames / 2 : frames;
        }

        // Unless it blocks flinches altogether, the pendant of courage halves them
        public int ScaleFlinchTime(int frames)
        {
            return !PlaytestFlags.PendantOfCourageBlocksFlinch && inventory.HasItem(ItemType.greenPendant) ? frames / 2 : frames;
        }

        // If it blocks flinches, the pendant of courage grants it outside of being frozen, where the hurt state is what breaks a shattered freeze (without recoil, see ApplyPendingHit)
        public bool HasSuperArmor()
        {
            return charState.superArmor || (PlaytestFlags.PendantOfCourageBlocksFlinch && inventory.HasItem(ItemType.greenPendant) && charState is not FrozenState);
        }

        public bool HasSkinVoice(string voiceName)
        {
            return Options.main.skinVoices && skin.voices.Has(voiceName);
        }

        // The skin's voice, else the default one (only a few have one, i.e. hurt), else none
        SoundBuffer? GetVoice(string voiceName)
        {
            return (HasSkinVoice(voiceName) ? skin.voices.Get(voiceName) : null) ?? Assets.defaultVoices.Get(voiceName);
        }

        // Voices are named after their action, i.e. "hurt". Only one plays at a time, so one with no sound is skipped rather than cutting off the one playing
        public void PlayVoice(string voiceName, float pitch = 1)
        {
            if (GetVoice(voiceName) is SoundBuffer voice) world.soundManager.AddSound(voiceName, this, false, voice: voice, pitch: pitch);
        }

        public void PlaySoundIfMain(string soundName)
        {
            if (IsMainChar()) Game.PlaySound(soundName);
        }

        public const int VoiceCommandCooldownFrames = 120;
        const int VoiceBubbleFrames = 150;

        public bool IsVoiceCommandReady()
        {
            return lastVoiceCommandFrame is not int frame || world.frameNum - frame >= VoiceCommandCooldownFrames;
        }

        // Team modes only. Everyone hears the skin's voice for it if it has one, but only allies see the bubble and chat line
        void UpdateVoiceCommand()
        {
            bool canSpeak = IsAlive() && !IsRespawning();
            if (!canSpeak) voiceBubbleFramesLeft = 0;
            else if (voiceBubbleFramesLeft > 0) voiceBubbleFramesLeft--;

            if (!input.IsPressed(Control.VoiceCommand) || !canSpeak || !world.match.settings.isTeams || !IsVoiceCommandReady()) return;
            if (VoiceCommands.Get(input.GetSpecialActionArg()) is not VoiceCommand command) return;

            lastVoiceCommand = command;
            lastVoiceCommandFrame = world.frameNum;
            voiceBubbleFramesLeft = VoiceBubbleFrames;
            // player.muted arrives asynchronously from the relay server and the option is local, so they may only gate what's heard and shown,
            // never the state above
            if (player.muted || !world.match.ShowsVoiceCommands()) return;
            PlayVoice(command.voiceName);
            world.match.AddVoiceCommandChatEntry(this, command);
        }

        public void EnterFluteScreen()
        {
            // Only reachable through FluteState, which is blocked on maps without a flute screen
            world.fluteScreen!.Enter(this);
        }

        public Point GetCamPos()
        {
            if (charState.camFollowsZ)
            {
                return pos.AddXY(0, -zComponent.z).ToFloatPoint();
            }
            return pos.ToFloatPoint();
        }

        public IInputReader? GetLocalInputSource()
        {
            if (IsBotOrTakeover())
            {
                return bot.botInputs;
            }
            // Block local player gameplay inputs when menu is open or the full screen map is open (typing is blocked by the input capture).
            // Also on the update a menu closed, since the key that closed it (i.e. MenuBack) is still pressed and can share a gameplay key
            else if (IsMainChar() && (Menu.current != null || Menu.changedThisUpdate || world.fullscreenMap?.isOpen == true))
            {
                return null;
            }
            else if (IsMainChar() && Options.main.itemHotkeysUseItem)
            {
                return itemHotkeyUseInput;
            }
            else
            {
                return Game.input;
            }
        }

        static readonly ItemHotkeyUseInputReader itemHotkeyUseInput = new(Game.input);
    }
}
