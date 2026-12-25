namespace Royale2D
{
    // Where things in a section are about to hurt, for bots to get out of the way. Actors add to it as they update, and it's published after all of them have,
    // so readers always see the last whole frame. The published zones are never changed after, so pathfinding threads can read them too
    public class BotDangerZones
    {
        // A circle zone has a radius, and rect is its bounding box.
        // ignoredWhileFightingAttacker is for spells a bot fighting the caster should push through rather than run from.
        // sourceId is the same for every zone of one source (i.e. one sword swing or bomb) for as long as it lasts.
        // melee is the attacker's own sword (swings, spins, dashes), the only danger a bot committing to break a stalemate pushes through.
        // meleeThreatTier is set on the box kept around a character with a strong melee weapon, see AddMeleeThreat
        public readonly record struct Zone(IntRect rect, Character? attacker, DamagerType damagerType, bool shieldable, bool energyBased, int radius = 0,
            bool ignoredWhileFightingAttacker = false, int sourceId = 0, bool melee = false, int meleeThreatTier = 0);

        // Bots outmatched by this many melee tiers or more keep out of the attacker's reach
        public const int MeleeThreatOutmatchTiers = 2;
        const int MeleeThreatHalfSize = 40;
        const int MeleeThreatRerollFrames = 4 * 60;

        // Bots notice an attacker's danger by their difficulty's dodge chance, picked per source so it's either dodged for its whole life or not at all.
        // No difficulty dodges everything, or a player could just spam their sword and keep bots away forever, a standstill
        const uint DodgeChanceSeedSalt = 0x5D0D6E;
        const uint MeleeThreatChanceSeedSalt = 0x3E1EE7;
        const int SweepMargin = 2;
        const int WallProbeStepPixels = 4;

        static readonly Zone[] Empty = [];

        readonly List<Zone> pending = [];
        volatile Zone[] published = Empty;

        // Sources get ids in the order they first add danger, and keep them while they add it every frame. Actors update in a deterministic
        // order, so the ids are netcode safe
        Dictionary<object, int> sourceIds = [];
        Dictionary<object, int> lastFrameSourceIds = [];
        int nextSourceId = 1;
        int currentSourceId;

        public void BeginSource(object source)
        {
            if (!sourceIds.TryGetValue(source, out currentSourceId))
            {
                if (!lastFrameSourceIds.TryGetValue(source, out currentSourceId)) currentSourceId = nextSourceId++;
                sourceIds[source] = currentSourceId;
            }
        }

        public void Add(IntRect rect, Character? attacker, DamagerType damagerType, bool shieldable = false, bool energyBased = false)
        {
            pending.Add(new Zone(rect, attacker, damagerType, shieldable, energyBased, sourceId: currentSourceId));
        }

        public void AddMelee(IntRect rect, Character attacker, DamagerType damagerType)
        {
            pending.Add(new Zone(rect, attacker, damagerType, false, false, sourceId: currentSourceId, melee: true));
        }

        // Always there, not just while swinging. Only bots outmatched by MeleeThreatOutmatchTiers count it, by difficulty, see IsMeleeThreatTo
        public void AddMeleeThreat(Character attacker, int tier)
        {
            IntPoint center = attacker.GetCenterPos().ToIntPoint();
            IntRect rect = new(center.x - MeleeThreatHalfSize, center.y - MeleeThreatHalfSize, center.x + MeleeThreatHalfSize, center.y + MeleeThreatHalfSize);
            pending.Add(new Zone(rect, attacker, DamagerType.sword4, false, false, sourceId: currentSourceId, meleeThreatTier: tier));
        }

        public void AddDebugLingering(IntRect rect, Character? attacker, DamagerType damagerType)
        {
            debugLingering.Add(new Zone(rect, attacker, damagerType, false, false, sourceId: currentSourceId));
        }

        public void Add(IntRect rect, DamagerComponent damagerComponent)
        {
            ShieldableComponent? shieldable = damagerComponent.actor.GetComponent<ShieldableComponent>();
            // Shields block by the direction of travel, so they don't stop stationary hazards like the lamp's flame
            bool canBeBlocked = shieldable != null && !shieldable.velComponent.vel.IsZero();
            Add(rect, damagerComponent.attacker, damagerComponent.damagerType, canBeBlocked, shieldable?.energyBased == true);
        }

        public static IntRect Expand(IntRect rect, int margin)
        {
            return new IntRect(rect.x1 - margin, rect.y1 - margin, rect.x2 + margin, rect.y2 + margin);
        }

        // The whole radius of a medallion around its caster, for as long as it's being cast
        public void AddMedallion(Character caster, int radius, DamagerType damagerType)
        {
            IntPoint center = caster.pos.ToIntPoint();
            IntRect rect = new(center.x - radius, center.y - radius, center.x + radius, center.y + radius);
            pending.Add(new Zone(rect, caster, damagerType, false, false, radius, ignoredWhileFightingAttacker: true, sourceId: currentSourceId));
        }

        // The center of a circle zone that would hurt character with its center at centerPos, if any
        public FdPoint? GetDangerousCircleCenter(Character character, FdPoint centerPos)
        {
            Zone[] zones = published;
            IntRect hurtbox = GetHurtbox(character, centerPos);
            bool hasBryanaRing = character.bryanaRing != null;
            for (int i = 0; i < zones.Length; i++)
            {
                if (zones[i].radius > 0 && Overlaps(zones[i], hurtbox) && IsDangerTo(zones[i], character, hasBryanaRing, false))
                {
                    return zones[i].rect.GetCenter().ToFdPoint();
                }
            }
            return null;
        }

        // The area actor's hitbox sweeps over moving distance pixels along vel. If stopsAtWalls, it's cut short at the first wall. Ledges never stop it
        public static IntRect GetSweptRect(Actor actor, IntRect hitbox, FdPoint vel, int distance, bool stopsAtWalls)
        {
            IntRect end = hitbox;
            if (!vel.IsZero() && distance > 0)
            {
                FdPoint dir = vel.Normalized();
                if (stopsAtWalls)
                {
                    for (int probe = WallProbeStepPixels; probe <= distance; probe += WallProbeStepPixels)
                    {
                        FdPoint point = actor.pos + (dir * probe);
                        TileInstance? tile = actor.baseLayer.GetTileInstance(point.y.intVal / 8, point.x.intVal / 8);
                        if (tile?.collider != null && !tile.Value.IsLedge())
                        {
                            distance = probe;
                            break;
                        }
                    }
                }
                end = hitbox.Clone((dir.x * distance).intVal, (dir.y * distance).intVal);
            }

            return new IntRect(
                Math.Min(hitbox.x1, end.x1) - SweepMargin,
                Math.Min(hitbox.y1, end.y1) - SweepMargin,
                Math.Max(hitbox.x2, end.x2) + SweepMargin,
                Math.Max(hitbox.y2, end.y2) + SweepMargin);
        }

        // Debug only: zones that stay forever, see Debug.lingeringSwordDangerZones
        public readonly List<Zone> debugLingering = [];

        // The last whole frame's zones, for debug rendering
        public Zone[] GetPublished() => published;

        public void Publish()
        {
            if (debugLingering.Count > 0) pending.AddRange(debugLingering);
            published = pending.Count == 0 ? Empty : pending.ToArray();
            pending.Clear();
            (lastFrameSourceIds, sourceIds) = (sourceIds, lastFrameSourceIds);
            sourceIds.Clear();
            currentSourceId = 0;
        }

        // Whether character would be hurt with its center at centerPos. forDetour is for picking a way around danger, where melee threat
        // boxes always count, see IsMeleeThreatTo
        public bool IsInDanger(Character character, FdPoint centerPos, bool forDetour = false)
        {
            Zone[] zones = published;
            if (zones.Length == 0) return false;

            IntRect hurtbox = GetHurtbox(character, centerPos);
            bool hasBryanaRing = character.bryanaRing != null;
            for (int i = 0; i < zones.Length; i++)
            {
                if (Overlaps(zones[i], hurtbox) && IsDangerTo(zones[i], character, hasBryanaRing, forDetour))
                {
                    return true;
                }
            }
            return false;
        }

        // Whether character keeps out of attacker's melee threat box right now, so it shouldn't go in to swing at them either
        public bool IsKeptOutBy(Character character, Character attacker)
        {
            Zone[] zones = published;
            for (int i = 0; i < zones.Length; i++)
            {
                if (zones[i].meleeThreatTier > 0 && zones[i].attacker == attacker && IsMeleeThreatTo(zones[i], character, false)) return true;
            }
            return false;
        }

        static IntRect GetHurtbox(Character character, FdPoint centerPos)
        {
            FdPoint pos = centerPos + (character.pos - character.GetCenterPos());
            return Character.DamagableRect.Clone(pos.x.intVal, pos.y.intVal);
        }

        // For a circle, whether the point of the hurtbox closest to its center is within its radius
        static bool Overlaps(Zone zone, IntRect hurtbox)
        {
            if (!zone.rect.Overlaps(hurtbox)) return false;
            if (zone.radius == 0) return true;

            IntPoint center = zone.rect.GetCenter();
            long dx = Math.Clamp(center.x, hurtbox.x1, hurtbox.x2) - center.x;
            long dy = Math.Clamp(center.y, hurtbox.y1, hurtbox.y2) - center.y;
            return (dx * dx) + (dy * dy) <= (long)zone.radius * zone.radius;
        }

        static bool IsNoticed(Zone zone, Character character)
        {
            int chancePercent = Debug.main?.forceBotDodgeChancePercent ?? BotDifficulties.GetDodgeChancePercent(character.botDifficulty);
            return RollChance((uint)zone.sourceId, character, DodgeChanceSeedSalt, chancePercent);
        }

        // A hash rather than an rng draw, so it's the same every time it's asked for the same key and needs no state. Seeded so each match picks differently
        static bool RollChance(uint key, Character character, uint salt, int chancePercent)
        {
            if (chancePercent <= 0) return false;
            if (chancePercent >= 100) return true;

            uint seed = (uint)character.world.match.settings.rngSeed ^ salt;
            uint hash = unchecked((key * 2654435761u) ^ ((uint)character.playerId * 2246822519u) ^ (seed * 3266489917u));
            hash ^= hash >> 15;
            hash = unchecked(hash * 2246822519u);
            hash ^= hash >> 13;
            return hash % 100 < chancePercent;
        }

        // Mirrors what can actually hurt character, so bots don't dodge what can't. hasBryanaRing is looked up once by the caller, since the
        // ring is found by searching the character's children
        static bool IsDangerTo(Zone zone, Character character, bool hasBryanaRing, bool forDetour)
        {
            // Like Character.CanReceiveHitNow, the ring blocks everything but environment damage
            if (hasBryanaRing && !Character.IsEnvironmentDamage(zone.damagerType)) return false;
            if (zone.meleeThreatTier > 0) return IsMeleeThreatTo(zone, character, forDetour);
            if (zone.attacker == character) return Damagers.damagers[zone.damagerType].selfDamage;
            if (zone.attacker != null && zone.attacker.IsAlliedWith(character)) return false;
            // Can also run on pathfinding threads, where the BN read is a benign race. A bot committing to break a stalemate pushes through
            // the target's sword, but still dodges their bombs and shots, which it can't trade blows with
            if (zone.attacker != null && character.bot?.GetCombatBN() is CombatBN combatBN && combatBN.target == zone.attacker
                && (zone.ignoredWhileFightingAttacker || (zone.melee && combatBN.IsCommitting())))
            {
                return false;
            }
            // Shields are assumed to be raised the right way in time. Blue blocks only non energy-based, red and mirror block all. Not while
            // charging a spin, whose facing is locked so the shield can't turn. Read on pathfinding threads too, a benign race like the BN read
            if (zone.shieldable && !character.bunnyComponent.isBunny && character.charState is not SpinAttackChargeState)
            {
                int shieldLevel = character.inventory.ShieldLevel();
                if (shieldLevel >= 2 || (shieldLevel == 1 && !zone.energyBased)) return false;
            }
            // Only other characters' attacks, so even easy bots stay clear of their own bombs and of environment hazards. Burning grass has
            // an attacker (whoever lit it) but sits in plain sight rather than being swung at the bot. Last, as it's the priciest check
            return zone.attacker == null || zone.damagerType == DamagerType.bushfire || IsNoticed(zone, character);
        }

        // A bot fighting the attacker with nothing but melee has to get close anyway. One with no melee weapon is tier 0, which every box
        // outmatches. Rolled per attacker and their tier, again every MeleeThreatRerollFrames of bot time, so a medium bot alternates between
        // keeping out and going in rather than flickering frame to frame.
        // Only the bot's own target's box makes it wait or pushes it out. Anyone else's it goes around if it can and otherwise walks through,
        // so someone standing on a narrow path doesn't stall it. A bot cornered in one fights back for a while, see Bot.IgnoreMeleeThreats.
        // Reads inventories and the BN on pathfinding threads too, a benign race like the rest
        static bool IsMeleeThreatTo(Zone zone, Character character, bool forDetour)
        {
            if (zone.attacker == null || zone.attacker == character || zone.attacker.IsAlliedWith(character)) return false;
            // Dodging out of it mid-attack would break the attack's held inputs, i.e. a boomerang's aim or a spin charge
            if (character.charState is not IdleState) return false;
            if (character.bot is not Bot bot || bot.AreMeleeThreatsIgnored()) return false;
            CombatBN? combatBN = bot.GetCombatBN();
            if (!forDetour && combatBN?.target != zone.attacker) return false;
            if (zone.meleeThreatTier < BotWeapons.GetMeleeTier(character) + MeleeThreatOutmatchTiers) return false;
            if (combatBN != null && combatBN.target == zone.attacker && !combatBN.hasNonMeleeWeapon) return false;
            uint period = (uint)(bot.updateFrame / MeleeThreatRerollFrames);
            uint key = unchecked((((uint)zone.attacker.playerId * 8) + (uint)zone.meleeThreatTier) ^ (period * 2654435769u));
            return RollChance(key, character, MeleeThreatChanceSeedSalt, BotDifficulties.GetMeleeThreatAvoidChancePercent(character.botDifficulty));
        }
    }
}
