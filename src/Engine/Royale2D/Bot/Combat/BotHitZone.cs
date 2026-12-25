namespace Royale2D
{
    // Where a target's pos must be, relative to the attacker's pos, for one attack aimed one way to hit it.
    // Stored along the aim's own axes (along it, and across it) so cardinal and diagonal aims share the same math.
    // Diagonal axes aren't normalized, so their bounds are scaled by sqrt(2) to stay in integers
    public readonly struct BotHitZone
    {
        public readonly BotAimDir dir;
        readonly int alongMin;
        readonly int alongMax;
        readonly int acrossMin;
        readonly int acrossMax;
        // For projectiles, the projectile's hitbox where it spawns, in attacker-local coords. Line of sight sweeps it, since its full
        // width hits walls, not just a line through the target
        public readonly IntRect? projectileSpawnBox;

        BotHitZone(BotAimDir dir, int alongMin, int alongMax, int acrossMin, int acrossMax, IntRect? projectileSpawnBox = null)
        {
            this.dir = dir;
            this.alongMin = alongMin;
            this.alongMax = alongMax;
            this.acrossMin = acrossMin;
            this.acrossMax = acrossMax;
            this.projectileSpawnBox = projectileSpawnBox;
        }

        // box is in attacker-local coords, and must already account for the target's hurtbox
        public static BotHitZone FromBox(BotAimDir dir, IntRect box, IntRect? projectileSpawnBox = null)
        {
            int alongMin = int.MaxValue, alongMax = int.MinValue, acrossMin = int.MaxValue, acrossMax = int.MinValue;
            Span<IntPoint> corners = [new(box.x1, box.y1), new(box.x2, box.y1), new(box.x1, box.y2), new(box.x2, box.y2)];
            foreach (IntPoint corner in corners)
            {
                int along = Along(dir, corner);
                int across = Across(dir, corner);
                alongMin = Math.Min(alongMin, along);
                alongMax = Math.Max(alongMax, along);
                acrossMin = Math.Min(acrossMin, across);
                acrossMax = Math.Max(acrossMax, across);
            }
            return new BotHitZone(dir, alongMin, alongMax, acrossMin, acrossMax, projectileSpawnBox);
        }

        // A straight lane from the attacker's pos, in true pixels. Used for diagonals, which a box can't describe
        public static BotHitZone FromLane(BotAimDir dir, int start, int end, int halfWidth)
        {
            return new BotHitZone(dir, Scale(dir, start), Scale(dir, end), -Scale(dir, halfWidth), Scale(dir, halfWidth));
        }

        public bool Contains(IntPoint rel)
        {
            int along = Along(dir, rel);
            int across = Across(dir, rel);
            return along >= alongMin && along <= alongMax && across >= acrossMin && across <= acrossMax;
        }

        // How far the attacker has to move to bring the target into the zone
        public IntPoint GetCorrection(IntPoint rel)
        {
            int along = Along(dir, rel);
            int across = Across(dir, rel);
            int alongOff = along - Math.Clamp(along, alongMin, alongMax);
            int acrossOff = across - Math.Clamp(across, acrossMin, acrossMax);
            return FromAxes(alongOff, acrossOff);
        }

        // How far outside the zone rel is, along plus across, in the zone's own axes. Unlike GetCorrection it isn't rounded, so any
        // step toward the zone makes it smaller
        public int GetOffsetSize(IntPoint rel)
        {
            int along = Along(dir, rel);
            int across = Across(dir, rel);
            return Math.Abs(along - Math.Clamp(along, alongMin, alongMax)) + Math.Abs(across - Math.Clamp(across, acrossMin, acrossMax));
        }

        public void GetCorners(Span<IntPoint> corners)
        {
            corners[0] = FromAxes(alongMin, acrossMin);
            corners[1] = FromAxes(alongMax, acrossMin);
            corners[2] = FromAxes(alongMax, acrossMax);
            corners[3] = FromAxes(alongMin, acrossMax);
        }

        IntPoint FromAxes(int along, int across)
        {
            // Inverse of Along/Across. The divide undoes the unnormalized diagonal axes, rounding away from 0 so a small offset never vanishes
            int lengthSq = (dir.x * dir.x) + (dir.y * dir.y);
            int x = (along * dir.x) - (across * dir.y);
            int y = (along * dir.y) + (across * dir.x);
            return new IntPoint(DivAwayFromZero(x, lengthSq), DivAwayFromZero(y, lengthSq));
        }

        static int Along(BotAimDir dir, IntPoint p) => (p.x * dir.x) + (p.y * dir.y);
        static int Across(BotAimDir dir, IntPoint p) => (p.y * dir.x) - (p.x * dir.y);
        static int Scale(BotAimDir dir, int pixels) => dir.isDiagonal ? pixels * 1414 / 1000 : pixels;
        static int DivAwayFromZero(int value, int divisor) => (value + (Math.Sign(value) * (divisor - 1))) / divisor;
    }
}
