using Shared;

namespace Royale2D
{
    // A weapon's hit zones for every way it can be aimed, built from the same sprite data the attack itself uses
    public class BotHitZones
    {
        // Keeps aim slightly inside the true hit area, so a target drifting a little before the hit lands still gets hit
        const int AimMargin = 2;

        public readonly BotHitZone[] zones;

        BotHitZones(BotHitZone[] zones)
        {
            this.zones = zones;
        }

        // Melee: one zone per hitbox with the tag in the attack's character sprites. Not unioned, since a swing is an arc and the union's
        // bounding box has corners no frame's hitbox actually reaches, so bots would swing at targets standing there and miss
        public static BotHitZones FromSpriteHitboxes(string charSpriteBase, string tag)
        {
            List<BotHitZone> zones = [];
            List<IntRect> hitboxes = [];
            foreach (BotAimDir dir in BotAimDir.Cardinals)
            {
                hitboxes.Clear();
                GetHitboxes(GetDirSpriteName(charSpriteBase, dir), tag, dir, hitboxes);
                foreach (IntRect hitbox in hitboxes)
                {
                    zones.Add(BotHitZone.FromBox(dir, ToTargetBox(hitbox)));
                }
            }
            return Build(charSpriteBase, zones);
        }

        // A projectile spawned at the attack sprite's POI that flies straight in the facing direction
        public static BotHitZones FromProjectile(string charSpriteBase, string projSpriteBase, int range)
        {
            List<BotHitZone> zones = [];
            foreach (BotAimDir dir in BotAimDir.Cardinals)
            {
                string projSpriteName = Assets.sprites.ContainsKey(GetDirSpriteName(projSpriteBase, dir)) ? GetDirSpriteName(projSpriteBase, dir) : projSpriteBase;
                if (TryGetFirstPOI(GetDirSpriteName(charSpriteBase, dir), dir, out IntPoint spawnPos) &&
                    TryGetHitboxUnion(projSpriteName, null, dir, out IntRect projHitbox))
                {
                    zones.Add(BotHitZone.FromBox(dir, ToTargetBox(Sweep(projHitbox, spawnPos, dir, range)), projHitbox.AddXY(spawnPos.x, spawnPos.y)));
                }
            }
            return Build(charSpriteBase, zones);
        }

        // A hitbox spawned at a fixed offset from the attacker in the facing direction
        public static BotHitZones FromSpawnedHitbox(Func<Direction, IntPoint> getOffset, string spriteName)
        {
            List<BotHitZone> zones = [];
            foreach (BotAimDir dir in BotAimDir.Cardinals)
            {
                if (TryGetHitboxUnion(spriteName, null, BotAimDir.Right, out IntRect hitbox))
                {
                    IntPoint offset = getOffset(dir.ToDirection());
                    zones.Add(BotHitZone.FromBox(dir, ToTargetBox(hitbox.AddXY(offset.x, offset.y))));
                }
            }
            return Build(spriteName, zones);
        }

        // Everything around the attacker's pos regardless of facing. A box can't be round, so the weapon checks the actual radius itself
        public static BotHitZones FromRadius(int radius)
        {
            List<BotHitZone> zones = [];
            foreach (BotAimDir dir in BotAimDir.Cardinals)
            {
                zones.Add(BotHitZone.FromBox(dir, new IntRect(-radius, -radius, radius, radius)));
            }
            return new BotHitZones(zones.ToArray());
        }

        // Thrown from the attacker's pos in any of 8 directions
        public static BotHitZones FromThrown(string spriteName, int range)
        {
            List<BotHitZone> zones = [];
            if (TryGetHitboxUnion(spriteName, null, BotAimDir.Right, out IntRect hitbox))
            {
                foreach (BotAimDir dir in BotAimDir.Cardinals)
                {
                    zones.Add(BotHitZone.FromBox(dir, ToTargetBox(Sweep(hitbox, IntPoint.Zero, dir, range))));
                }

                // Diagonal lanes can't be boxes. Approximate both hitboxes as squares, which is close for small ones
                int hurtHalfSize = (Character.DamagableRect.w + Character.DamagableRect.h) / 4;
                int reach = (Math.Max(hitbox.w, hitbox.h) / 2) + hurtHalfSize - AimMargin;
                foreach (BotAimDir dir in BotAimDir.Diagonals)
                {
                    zones.Add(BotHitZone.FromLane(dir, -reach, range + reach, reach));
                }
            }
            return Build(spriteName, zones);
        }

        // Something carried, thrown from the carrier's pos in the facing direction until it lands range away. Thrown down, it can't hurt
        // until it's clear of the carrier
        public static BotHitZones FromLiftedThrow(IntRect hitbox, int range)
        {
            List<BotHitZone> zones = [];
            foreach (BotAimDir dir in BotAimDir.Cardinals)
            {
                int start = dir.y > 0 ? LiftableComponent.DownThrowDamagerDelayDistance : 0;
                zones.Add(BotHitZone.FromBox(dir, ToTargetBox(Sweep(hitbox, new IntPoint(0, start), dir, Math.Max(0, range - start)))));
            }
            return new BotHitZones(zones.ToArray());
        }

        // The user's own body run straight ahead up to range, i.e. a roll into someone
        public static BotHitZones FromBodyCharge(int range)
        {
            List<BotHitZone> zones = [];
            foreach (BotAimDir dir in BotAimDir.Cardinals)
            {
                zones.Add(BotHitZone.FromBox(dir, ToTargetBox(Sweep(Character.DamagableRect, IntPoint.Zero, dir, range))));
            }
            return new BotHitZones(zones.ToArray());
        }

        static BotHitZones Build(string sourceName, List<BotHitZone> zones)
        {
            if (zones.Count == 0)
            {
                Logger.LogRelease($"Bot hit zones: no hitbox data found for {sourceName}, bots won't use it");
            }
            return new BotHitZones(zones.ToArray());
        }

        // Left uses the right sprite flipped, same as the game
        static string GetDirSpriteName(string spriteBase, BotAimDir dir)
        {
            return DirectionComponent.GetSpriteName(dir.ToDirection() == Direction.Left ? Direction.Right : dir.ToDirection(), spriteBase, false);
        }

        // Every hitbox with tag in every frame of charSpriteBase facing dir, relative to the actor's pos. Left uses the right sprite flipped. Null if there are none
        public static IntRect? GetDirHitboxUnion(string charSpriteBase, string tag, Direction dir)
        {
            if (!dirHitboxUnions.TryGetValue((charSpriteBase, tag, dir), out IntRect? union))
            {
                BotAimDir aimDir = BotAimDir.FromDirection(dir);
                union = TryGetHitboxUnion(GetDirSpriteName(charSpriteBase, aimDir), tag, aimDir, out IntRect built) ? built : null;
                dirHitboxUnions[(charSpriteBase, tag, dir)] = union;
            }
            return union;
        }

        // Built on first use, since they read sprite data that isn't loaded yet when this class initializes
        static readonly Dictionary<(string charSpriteBase, string tag, Direction dir), IntRect?> dirHitboxUnions = [];

        // Every hitbox with tag in every frame of all 4 directional sprites of charSpriteBase, relative to the actor's pos. Null if there are none
        public static IntRect? GetAllDirsHitboxUnion(string charSpriteBase, string tag)
        {
            IntRect? union = null;
            foreach (BotAimDir dir in BotAimDir.Cardinals)
            {
                // Each direction has its own sprite, left included, so none are flipped
                if (TryGetHitboxUnion(DirectionComponent.GetSpriteName(dir.ToDirection(), charSpriteBase, true), tag, BotAimDir.Right, out IntRect dirUnion))
                {
                    union = union is IntRect u ? new IntRect(Math.Min(u.x1, dirUnion.x1), Math.Min(u.y1, dirUnion.y1), Math.Max(u.x2, dirUnion.x2), Math.Max(u.y2, dirUnion.y2)) : dirUnion;
                }
            }
            return union;
        }

        static bool TryGetHitboxUnion(string spriteName, string? tag, BotAimDir dir, out IntRect union)
        {
            union = default;
            if (!Assets.sprites.TryGetValue(spriteName, out Sprite? sprite))
            {
                return false;
            }

            bool found = false;
            foreach (Hitbox hitbox in sprite.hitboxes)
            {
                AddToUnion(hitbox, tag, ref union, ref found);
            }
            foreach (Frame frame in sprite.frames)
            {
                foreach (Hitbox hitbox in frame.hitboxes)
                {
                    AddToUnion(hitbox, tag, ref union, ref found);
                }
            }

            if (found && dir.ToDirection() == Direction.Left)
            {
                union = new IntRect(-union.x2, union.y1, -union.x1, union.y2);
            }
            return found;
        }

        static void GetHitboxes(string spriteName, string tag, BotAimDir dir, List<IntRect> results)
        {
            if (!Assets.sprites.TryGetValue(spriteName, out Sprite? sprite))
            {
                return;
            }

            foreach (Hitbox hitbox in sprite.hitboxes)
            {
                AddHitbox(hitbox, tag, dir, results);
            }
            foreach (Frame frame in sprite.frames)
            {
                foreach (Hitbox hitbox in frame.hitboxes)
                {
                    AddHitbox(hitbox, tag, dir, results);
                }
            }
        }

        static void AddHitbox(Hitbox hitbox, string tag, BotAimDir dir, List<IntRect> results)
        {
            if (hitbox.tags != tag)
            {
                return;
            }

            IntRect rect = hitbox.rect;
            results.Add(dir.ToDirection() == Direction.Left ? new IntRect(-rect.x2, rect.y1, -rect.x1, rect.y2) : rect);
        }

        static void AddToUnion(Hitbox hitbox, string? tag, ref IntRect union, ref bool found)
        {
            if (tag != null && hitbox.tags != tag)
            {
                return;
            }

            IntRect rect = hitbox.rect;
            union = found
                ? new IntRect(Math.Min(union.x1, rect.x1), Math.Min(union.y1, rect.y1), Math.Max(union.x2, rect.x2), Math.Max(union.y2, rect.y2))
                : rect;
            found = true;
        }

        static bool TryGetFirstPOI(string spriteName, BotAimDir dir, out IntPoint poiPos)
        {
            poiPos = default;
            if (!Assets.sprites.TryGetValue(spriteName, out Sprite? sprite))
            {
                return false;
            }

            foreach (Frame frame in sprite.frames)
            {
                if (frame.POIs.Count > 0)
                {
                    POI poi = frame.POIs[0];
                    poiPos = new IntPoint(dir.ToDirection() == Direction.Left ? -poi.x : poi.x, poi.y);
                    return true;
                }
            }
            return false;
        }

        // The area a hitbox covers moving from start to range pixels further in dir
        static IntRect Sweep(IntRect hitbox, IntPoint start, BotAimDir dir, int range)
        {
            IntRect from = hitbox.AddXY(start.x, start.y);
            IntRect to = from.AddXY(dir.x * range, dir.y * range);
            return new IntRect(Math.Min(from.x1, to.x1), Math.Min(from.y1, to.y1), Math.Max(from.x2, to.x2), Math.Max(from.y2, to.y2));
        }

        // Turns an attack hitbox into the box of target positions whose hurtbox overlaps it, minus the aim margin
        static IntRect ToTargetBox(IntRect hitbox)
        {
            IntRect hurtbox = Character.DamagableRect;
            return new IntRect(
                hitbox.x1 - hurtbox.x2 + AimMargin,
                hitbox.y1 - hurtbox.y2 + AimMargin,
                hitbox.x2 - hurtbox.x1 - AimMargin,
                hitbox.y2 - hurtbox.y1 - AimMargin);
        }
    }
}
