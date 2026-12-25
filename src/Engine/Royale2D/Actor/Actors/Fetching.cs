namespace Royale2D
{
    // When a hookshot hook or boomerang on its way out grabs an item it touches, which turns it back toward its owner
    public static class Fetching
    {
        const int PathProbeStepPixels = 4;
        const int MinFetchDist = 24;

        // Not items closer than MinFetchDist to the owner, since those can just be walked to. Not while an enemy is in the way of the rest
        // of the throw either, so a grab doesn't turn it back short of a hit. It's asked on every frame an item is touched, so once the
        // enemy steps out of the way it grabs again. fetcher is the hook or boomerang, vel its way out and distance how much further it goes
        public static bool CanFetch(Character owner, Actor fetcher, DamagerComponent damagerComponent, Actor fetchable, FdPoint vel, int distance)
        {
            if (owner.pos.DistanceTo(fetchable.pos) < MinFetchDist) return false;
            return !IsEnemyInPath(owner, fetcher, damagerComponent.damager, vel, distance);
        }

        static bool IsEnemyInPath(Character owner, Actor fetcher, Damager damager, FdPoint vel, int distance)
        {
            if (vel.IsZero() || distance <= 0) return false;
            FdPoint dir = vel.Normalized();
            distance = GetDistanceToWall(fetcher, dir, distance);
            IntRect hitbox = fetcher.GetComponent<ColliderComponent>()!.GetColliderBoundingRect();

            foreach (Character enemy in owner.world.characters)
            {
                if (enemy == owner || enemy.section != fetcher.section || !enemy.IsAlive() || enemy.IsAlliedWith(owner) || !enemy.CanReceiveHitNow(damager)) continue;

                IntRect enemyRect = enemy.colliderComponent.GetColliderBoundingRect();
                for (int probe = 0; probe <= distance; probe += PathProbeStepPixels)
                {
                    FdPoint offset = dir * probe;
                    if (hitbox.Clone(offset.x.intVal, offset.y.intVal).Overlaps(enemyRect)) return true;
                }
            }
            return false;
        }

        // Walls turn both back, ledges don't
        static int GetDistanceToWall(Actor fetcher, FdPoint dir, int distance)
        {
            for (int probe = PathProbeStepPixels; probe <= distance; probe += PathProbeStepPixels)
            {
                FdPoint point = fetcher.pos + (dir * probe);
                TileInstance? tile = fetcher.baseLayer.GetTileInstance(point.y.intVal / 8, point.x.intVal / 8);
                if (tile?.collider != null && !tile.Value.IsLedge()) return probe;
            }
            return distance;
        }
    }
}
