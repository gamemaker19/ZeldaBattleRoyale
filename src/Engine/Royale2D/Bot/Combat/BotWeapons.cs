namespace Royale2D
{
    // Every attack bots know how to use. Adding a weapon for bots should only take an entry here
    public static class BotWeapons
    {
        // Shorter than the projectile's actual range so shots still reach a target that's moving away
        const int ShotRange = Projectiles.DefaultRange - 32;
        // Byrna's cast is long enough that a target any closer could reach the bot and interrupt it, and any further isn't a threat yet
        const int BryanaMinRange = 64;
        public const int BryanaMaxRange = 128;

        // Built on first use, since they read sprite data that isn't loaded yet when this class initializes
        static readonly Lazy<BotHitZones>[] swordZones =
        [
            new(() => BotHitZones.FromSpriteHitboxes("char_sword", "sword1")),
            new(() => BotHitZones.FromSpriteHitboxes("char_sword", "sword2")),
            new(() => BotHitZones.FromSpriteHitboxes("char_sword", "sword3")),
            new(() => BotHitZones.FromSpriteHitboxes("char_sword", "sword4")),
        ];
        static readonly Lazy<BotHitZones> hammerZones = new(() => BotHitZones.FromSpriteHitboxes("char_hammer", "hammer"));
        static readonly Lazy<BotHitZones> lampZones = new(() => BotHitZones.FromSpawnedHitbox(LampState.GetFlameOffset, "lamp_flame"));
        static readonly Lazy<BotHitZones> bowZones = new(() => BotHitZones.FromProjectile("char_bow", "arrow", ShotRange));
        static readonly Lazy<BotHitZones> silverBowZones = new(() => BotHitZones.FromProjectile("char_bow", "arrow_silver", ShotRange));
        static readonly Lazy<BotHitZones> fireRodZones = new(() => BotHitZones.FromProjectile("char_firerod", "fire_rod_proj", ShotRange));
        static readonly Lazy<BotHitZones> boomerangZones = new(() => BotHitZones.FromThrown("boomerang_throw", Boomerang.GetMaxTravelDistance(false)));
        static readonly Lazy<BotHitZones> magicBoomerangZones = new(() => BotHitZones.FromThrown("boomerang_throw_red", Boomerang.GetMaxTravelDistance(true)));
        static readonly Lazy<BotHitZones> iceRodZones = new(() => BotHitZones.FromProjectile("char_icerod", "ice_rod_proj", ShotRange));
        // The spray doesn't move, so it only covers where it's spawned
        static readonly Lazy<BotHitZones> powderZones = new(() => BotHitZones.FromProjectile("char_powder", "magic_powder_spray", 0));
        // The block appears at the cane's POI, then splits into shots that fly the same way as the bot faces (and the 3 other ways, ignored here)
        static readonly Lazy<BotHitZones> somariaZones = new(() => BotHitZones.FromProjectile("char_cane", "somaria_proj", ShotRange));
        static readonly BotHitZones quakeZones = BotHitZones.FromRadius(QuakeState.Radius);
        static readonly BotHitZones bombosZones = BotHitZones.FromRadius(BombosState.ExplosionRadius);
        static readonly BotHitZones etherZones = BotHitZones.FromRadius(EtherState.MaxBallRadius);
        static readonly BotHitZones bryanaZones = BotHitZones.FromRadius(BryanaMaxRange);
        static readonly BotHitZones beeZones = BotHitZones.FromRadius(Bee.AggroRange);
        static readonly Lazy<BotHitZones> bombZones = new(() => BotHitZones.FromSpawnedHitbox(Bomb.GetPlantOffset, "bomb_explosion"));
        static readonly Lazy<BotHitZones> superBombZones = new(() => BotHitZones.FromSpawnedHitbox(Bomb.GetPlantOffset, "super_bomb_explosion"));
        static readonly Lazy<BotHitZones> hookshotZones = new(() => BotHitZones.FromProjectile("char_hookshot", "hookshot_hook", HookshotHook.MaxReach));

        public static readonly BotWeapon sword = new(null, BotWeaponRole.Melee, GetSwordZones, canUseOn: (user, _) => user.IsSwingReady());
        // Something the bot happened to lift, while ClearBlockingStateReflex has it hold onto it. Not an item, so not in all
        public static readonly BotWeapon lifted = new(null, BotWeaponRole.Ranged, GetLiftedZones, needsLineOfSight: true, canUseOn: (user, _) => user.charState is LiftState { isCarrying: true });
        // Bushes and pots are about this size
        static readonly IntRect liftedHitbox = new(-7, -7, 7, 7);
        // By range, which depends on what's carried. Main thread only
        static readonly Dictionary<int, BotHitZones> liftedZonesByRange = [];
        // Rolling into a frozen target shatters it (see FrozenState.TryShatterByCollision). Not an item, so not in all
        public static readonly BotWeapon roll = new(null, BotWeaponRole.Melee, GetRollZones, usedOnFrozen: true, canUseOn: CanRollShatter);
        // By range, which depends on the user's speed. Main thread only
        static readonly Dictionary<int, BotHitZones> rollZonesByRange = [];

        public static readonly List<BotWeapon> all =
        [
            new(ItemType.bottledBee, BotWeaponRole.Summon, _ => beeZones, canUseOn: CanReleaseBee),
            new(ItemType.caneOfBryana, BotWeaponRole.Defense, _ => bryanaZones, magicCost: CaneOfBryanaState.MagicCost, canUseOn: CanCastBryana),
            sword,
            new(ItemType.hammer, BotWeaponRole.Melee, _ => hammerZones.Value, usedOnFrozen: true),
            new(ItemType.lamp, BotWeaponRole.Melee, _ => lampZones.Value, magicCost: LampState.MagicCost),
            new(ItemType.bombs, BotWeaponRole.Melee, _ => bombZones.Value, usedOnFrozen: true, onlyAlongsideOtherAttack: true, canUseOn: CanBomb),
            new(ItemType.superBomb, BotWeaponRole.Melee, _ => superBombZones.Value, usedOnFrozen: true, onlyAlongsideOtherAttack: true, canUseOn: CanSuperBomb),
            new(ItemType.bow, BotWeaponRole.Ranged, _ => bowZones.Value, needsLineOfSight: true, usesArrows: true),
            new(ItemType.silverBow, BotWeaponRole.Ranged, _ => silverBowZones.Value, needsLineOfSight: true, usesArrows: true),
            new(ItemType.firerod, BotWeaponRole.Ranged, _ => fireRodZones.Value, needsLineOfSight: true, magicCost: FireRodState.MagicCost),
            new(ItemType.caneOfSomaria, BotWeaponRole.Ranged, _ => somariaZones.Value, needsLineOfSight: true, magicCost: CaneOfSomariaState.MagicCost, getMagicCost: CaneOfSomariaState.GetMagicCost),
            new(ItemType.bombos, BotWeaponRole.Ranged, _ => bombosZones, magicCost: BombosState.MagicCost, needsSword: true, canUseOn: (user, target) => IsInRadius(user, target, BombosState.ExplosionRadius)),
            new(ItemType.quake, BotWeaponRole.Ranged, _ => quakeZones, magicCost: QuakeState.MagicCost, needsSword: true, canUseOn: (user, target) => CanBunnify(user, target) && IsInRadius(user, target, QuakeState.Radius)),
            new(ItemType.ether, BotWeaponRole.Ranged, _ => etherZones, magicCost: EtherState.MagicCost, needsSword: true, canUseOn: (user, target) => IsInRadius(user, target, EtherState.MaxBallRadius)),
            new(ItemType.boomerang, BotWeaponRole.Stun, _ => boomerangZones.Value, needsLineOfSight: true, canUseOn: CanStun, holdsAimDuring: IsThrowingBoomerang),
            new(ItemType.magicBoomerang, BotWeaponRole.Stun, _ => magicBoomerangZones.Value, needsLineOfSight: true, canUseOn: CanStun, holdsAimDuring: IsThrowingBoomerang),
            new(ItemType.icerod, BotWeaponRole.Stun, _ => iceRodZones.Value, needsLineOfSight: true, magicCost: IceRodState.MagicCost),
            new(ItemType.powder, BotWeaponRole.Stun, _ => powderZones.Value, magicCost: MagicPowderState.MagicCost, canUseOn: CanBunnify),
            new(ItemType.hookshot, BotWeaponRole.Stun, _ => hookshotZones.Value, needsLineOfSight: true, canUseOn: CanHookshotStun),
        ];

        static readonly BotWeapon?[] byItemType = BuildByItemType();

        // Null if bots don't use the item as a weapon. Swords are used through the equipped sword, not their item
        public static BotWeapon? Get(ItemType itemType)
        {
            return byItemType[(int)itemType];
        }

        static BotWeapon?[] BuildByItemType()
        {
            BotWeapon?[] table = new BotWeapon?[Enum.GetValues<ItemType>().Length];
            foreach (BotWeapon weapon in all)
            {
                if (weapon.itemType != null)
                {
                    table[(int)weapon.itemType.Value] = weapon;
                }
            }
            return table;
        }

        // How strong a character's best melee weapon is: sword4 > sword3 > sword2 = hammer > sword1 = lamp > none
        public static int GetMeleeTier(Character character)
        {
            if (character.bunnyComponent.isBunny) return 0;
            int tier = character.inventory.SwordLevel();
            if (character.inventory.HasItem(ItemType.hammer)) tier = Math.Max(tier, 2);
            if (character.inventory.HasItem(ItemType.lamp) && character.magic.value >= LampState.MagicCost) tier = Math.Max(tier, 1);
            return tier;
        }

        static BotHitZones GetSwordZones(Character user)
        {
            return swordZones[Math.Clamp(user.inventory.SwordLevel(), 1, swordZones.Length) - 1].Value;
        }

        // Flies until it falls from where it's held to the ground, like LiftableComponent.Throw. A little short, so it still reaches a target moving away
        static BotHitZones GetLiftedZones(Character user)
        {
            int range = 0;
            if (user.charState is LiftState liftState)
            {
                LiftableComponent liftable = liftState.liftedActorComponent;
                Fd z = user.pos.y - liftState.liftedActor.pos.y;
                Fd zVel = liftable.throwSpeedUp;
                int frames = 0;
                while ((zVel > 0 || z > 0) && frames < 300)
                {
                    zVel += ZComponent.Gravity;
                    z += zVel;
                    frames++;
                }
                range = Math.Max(0, (liftable.throwSpeedForward * frames).intVal - 8);
            }

            if (!liftedZonesByRange.TryGetValue(range, out BotHitZones? zones))
            {
                zones = BotHitZones.FromLiftedThrow(liftedHitbox, range);
                liftedZonesByRange[range] = zones;
            }
            return zones;
        }

        static BotHitZones GetRollZones(Character user)
        {
            int range = RollState.GetAxisDistance(user, false).intVal;
            if (!rollZonesByRange.TryGetValue(range, out BotHitZones? zones))
            {
                zones = BotHitZones.FromBodyCharge(range);
                rollZonesByRange[range] = zones;
            }
            return zones;
        }

        // Not on an ice block in the water, which the roll would end up in, or across a pit, which a roll always falls into
        static bool CanRollShatter(Character user, Character target)
        {
            return PlaytestFlags.RollAndDashShatterFrozen && target.charState is FrozenState { inWater: false } && RollState.IsOffCooldown(user)
                && BotAimer.CanSlide(user, (target.pos - user.pos).ToIntPoint());
        }

        // Pointless on an already stunned target. Bots keep to one boomerang out at a time
        static bool CanStun(Character user, Character target)
        {
            return target.charState is not StunState && !user.boomerangs.Exists(static b => !b.isDestroyed);
        }

        // Only on a frozen target, which can't walk off before it blows, when there's no hammer to shatter it with. One at a time
        static bool CanBomb(Character user, Character target)
        {
            return target.charState is FrozenState && !user.inventory.HasItem(ItemType.hammer) && !Bomb.HasUnexplodedBomb(user);
        }

        // Its long fuse needs the target to stay frozen until it blows
        static bool CanSuperBomb(Character user, Character target)
        {
            return CanBomb(user, target) && target.charState is FrozenState frozen && frozen.framesLeft > Bomb.SuperDetonateFrames;
        }

        // Pressing it again with the ring up would take it off
        static bool CanCastBryana(Character user, Character target)
        {
            if (user.bryanaRing != null) return false;
            Fd distance = user.pos.DistanceTo(target.pos);
            return distance >= BryanaMinRange && distance <= BryanaMaxRange;
        }

        // Medallions hit everyone within their radius
        static bool IsInRadius(Character user, Character target, int radius)
        {
            return user.pos.DistanceTo(target.pos) <= radius;
        }

        // Close enough that the bee goes for the target once it's done priming
        static bool CanReleaseBee(Character user, Character target)
        {
            return user.pos.DistanceTo(target.pos) <= Bee.AggroRange;
        }

        static bool CanHookshotStun(Character user, Character target)
        {
            return target.charState is not StunState;
        }

        static bool CanBunnify(Character user, Character target)
        {
            return !target.bunnyComponent.isBunny;
        }

        static bool IsThrowingBoomerang(CharState state)
        {
            return state is BoomerangState;
        }
    }
}
