namespace Royale2D
{
    public class SwordSwingState : CharState
    {
        FdPoint clangVel = FdPoint.Zero;

        // Extra room around the swing, since a bot standing right at its edge gets clipped
        const int BotDangerMargin = 6;

        // Resolved once on creation so damage, sound, beam and sprite all agree. The item key swings that specific sword,
        // the attack key swings the best sword owned. Null when swinging without a sword, which hides the sword and its hitboxes and punches instead
        public SwordSwingState(Character character, ItemType? specificSword = null) : base(character)
        {
            baseSpriteName = "char_sword";
            softCollidable = true;
            swungSword = specificSword ?? GetSwordForLevel(character.inventory.SwordLevel());
            enterVoiceSound = "attack";
            damagerType = swungSword == null ? DamagerType.fist : GetSwordDamagerType(swungSword);
        }

        public static ItemType? GetSwordForLevel(int level)
        {
            return level switch
            {
                1 => ItemType.sword1,
                2 => ItemType.sword2,
                3 => ItemType.sword3,
                4 => ItemType.sword4,
                _ => null,
            };
        }

        public static DamagerType? GetSwordDamagerType(ItemType? sword)
        {
            return sword switch
            {
                ItemType.sword1 => DamagerType.sword1,
                ItemType.sword2 => DamagerType.sword2,
                ItemType.sword3 => DamagerType.sword3,
                ItemType.sword4 => DamagerType.sword4,
                _ => null,
            };
        }

        public static DamagerType? GetSwordSpinDamagerType(ItemType? sword)
        {
            return sword switch
            {
                ItemType.sword1 => DamagerType.spinAttack1,
                ItemType.sword2 => DamagerType.spinAttack2,
                ItemType.sword3 => DamagerType.spinAttack3,
                ItemType.sword4 => DamagerType.spinAttack4,
                _ => null,
            };
        }

        public static DamagerType? GetSwordHurricaneSpinDamagerType(ItemType? sword)
        {
            return sword switch
            {
                ItemType.sword1 => DamagerType.hurricaneSpin1,
                ItemType.sword2 => DamagerType.hurricaneSpin2,
                ItemType.sword3 => DamagerType.hurricaneSpin3,
                ItemType.sword4 => DamagerType.hurricaneSpin4,
                _ => null,
            };
        }

        public static int GetSwordLevel(ItemType sword)
        {
            return sword switch
            {
                ItemType.sword2 => 2,
                ItemType.sword3 => 3,
                ItemType.sword4 => 4,
                _ => 1,
            };
        }

        public override void Update()
        {
            base.Update();

            if (character.frameIndex == 4 && !once)
            {
                once = true;
                Point offset = Point.Zero;
                Point origin = Point.Zero;
                float chargeDist = 30;
                string sparkleSprite = "sword_swing_sparkle";
                if (character.dir == Direction.Up)
                {
                    origin = character.pos.ToFloatPoint();
                    offset.y = -chargeDist;
                }
                else if (character.dir == Direction.Down)
                {
                    origin = character.pos.ToFloatPoint();
                    offset.y = chargeDist;
                }
                else if (character.dir == Direction.Left)
                {
                    origin = character.pos.ToFloatPoint();
                    offset.x = -chargeDist;
                }
                else if (character.dir == Direction.Right)
                {
                    origin = character.pos.ToFloatPoint();
                    offset.x = chargeDist;
                }

                if (swungSword is ItemType.sword2 or ItemType.sword3 or ItemType.sword4)
                {
                    Anim sparkle = new Anim(character, (origin + offset).ToFdPoint(), sparkleSprite);
                    //sparkle.dirRotation = true;
                    //sparkle.dir = character.dir;
                    // A beam reflected by someone else's shield is theirs now, so it no longer counts as this character's beam
                    Projectile? beam = character.swordBeam;
                    bool beamOut = beam != null && !beam.isDestroyed && beam.GetComponent<ShieldableComponent>()?.owner == character;
                    if (character.health.IsMax() && !beamOut)
                    {
                        character.PlaySound("sword beam");
                        DamagerType beamDamagerType = damagerType switch
                        {
                            DamagerType.sword3 => DamagerType.swordBeam3,
                            DamagerType.sword4 => DamagerType.swordBeam4,
                            _ => DamagerType.swordBeam2,
                        };
                        character.swordBeam = Projectiles.CreateSwordBeamProj(character, beamDamagerType);
                    }
                }
            }

            if (character.IsAnimOver())
            {
                if (input.IsHeld(useControl) && swungSword != null)
                {
                    character.ChangeState(new SpinAttackChargeState(character, swungSword) { useControl = useControl });
                }
                else
                {
                    character.ChangeState(new IdleState(character));
                }
            }
        }

        // Everywhere a whole swing facing dir can hit, relative to the swinger's pos. A null sword is a punch
        public static IntRect? GetSwingHitboxUnion(ItemType? sword, Direction dir)
        {
            return BotHitZones.GetDirHitboxUnion("char_sword", GetHitboxTag(sword), dir);
        }

        // The sword sprites' hitbox tag for this sword
        public static string GetHitboxTag(ItemType? sword)
        {
            return sword switch
            {
                ItemType.sword1 => "sword1",
                ItemType.sword2 => "sword2",
                ItemType.sword3 => "sword3",
                ItemType.sword4 => "sword4",
                _ => "fist",
            };
        }

        // Everywhere the whole swing can hit from its first frame, not just where the sword is this frame
        public override void AddBotDanger(BotDangerZones botDangerZones)
        {
            if (damagerType is not DamagerType type) return;
            if (GetSwingHitboxUnion(swungSword, character.directionComponent.direction) is not IntRect rect) return;

            IntPoint pos = character.pos.ToIntPoint();
            botDangerZones.AddMelee(BotDangerZones.Expand(rect.AddXY(pos.x, pos.y), BotDangerMargin), character, type);

            if (Debug.main?.lingeringSwordDangerZones == true && !debugLingerAdded && !character.IsBotOrTakeover())
            {
                debugLingerAdded = true;
                botDangerZones.AddDebugLingering(BotDangerZones.Expand(rect.AddXY(pos.x, pos.y), BotDangerMargin), character, type);
            }
        }
        bool debugLingerAdded;

        public override void OnActorCollision(ActorCollision collision)
        {
            base.OnActorCollision(collision);

            if (clangVel.IsNonZero()) return;

            if (collision.IsMeleeBlock())
            {
                clangVel = StartMeleeBlock(collision) * 2;
                character.ResetComponent(new VelComponent(character, clangVel, isCharPush: true), out character.velComponent);
            }
        }

        public override void OnEnter()
        {
            base.OnEnter();
            string? sound = swungSword switch
            {
                ItemType.sword1 => "sword1",
                ItemType.sword2 => "sword2",
                ItemType.sword3 => "sword3",
                ItemType.sword4 => "sword4",
                _ => null,
            };
            if (sound != null) character.PlaySound(sound);
            character.burnableComponent.OnSwordSwing();
            character.AddSwingFatigue();
            // Used for e2e scenario tests
            if (Debug.main != null) Debug.main.swordSwingCount++;
        }

        public override void OnExit()
        {
            base.OnExit();
            character.ResetComponent(new VelComponent(character), out character.velComponent);
            character.StartSwingCooldown();
        }

        public override bool CanChangeFrom(CharState oldState)
        {
            return oldState is IdleState && character.IsSwingReady();
        }
    }
}
