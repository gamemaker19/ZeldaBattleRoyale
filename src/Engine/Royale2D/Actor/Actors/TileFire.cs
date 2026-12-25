namespace Royale2D
{
    // A burning bush or tall grass clump, which spreads to the flammable clumps touching its sides or corners and then burns away.
    // Only grass can be walked into. Bushes are solid, so they only burn a character hiding inside, see BushHideState
    public class TileFire : Actor
    {
        const int SpreadFrames = 120;
        const int BurnOutFrames = 180;
        // How many clumps out from the one first lit the fire can crawl before it stops
        const int MaxSpreadDistance = 1;
        // Shrinks the hitbox in from the clump's edges on each side, so grazing a burning clump is safe
        const int HitboxInset = 3;

        public readonly Character arsonist;
        readonly WorldSectionLayer layer;
        readonly TileClumpInstance clump;
        readonly ColliderComponent? colliderComponent;
        readonly DamagerComponent? damagerComponent;
        readonly int spreadDistance;
        // The tall grass this fire will spread to, which bots treat as burning already so they don't walk into it right before it lights
        readonly List<TileClumpInstance>? spreadTargets;
        int burnFrames;

        public TileFire(WorldSectionLayer layer, TileClumpInstance clump, Character arsonist, int spreadDistance) : base(layer.section, clump.GetCenterPos(), "flame_burn")
        {
            this.layer = layer;
            this.clump = clump;
            this.arsonist = arsonist;
            this.spreadDistance = spreadDistance;

            if (clump.tileClump.HasTag(TileClumpTags.TallGrass))
            {
                colliderComponent = AddComponent(new ColliderComponent(this, isDamager: true, hitboxOverride: GetHitbox(clump)));
                damagerComponent = AddComponent(new DamagerComponent(this, DamagerType.bushfire, arsonist));
            }

            if (spreadDistance < MaxSpreadDistance)
            {
                spreadTargets = [];
                VisitNeighbors(ignite: false);
            }
        }

        // Neutral no matter who lit it
        public override Character? GetOwnerCharacter()
        {
            return null;
        }

        static IntRect GetHitbox(TileClumpInstance clump)
        {
            int halfW = (clump.GetPixelWidth() / 2) - HitboxInset;
            int halfH = (clump.GetPixelHeight() / 2) - HitboxInset;
            return new IntRect(-halfW, -halfH, halfW, halfH);
        }

        // Whether lighting this clump would burn the character right away. Characters can't light grass they're standing in. Bushes can't be touched
        public static bool WouldHit(TileClumpInstance clump, Character character)
        {
            if (!clump.tileClump.HasTag(TileClumpTags.TallGrass)) return false;
            IntPoint center = clump.GetCenterPos().ToIntPoint();
            IntRect hurtbox = Character.DamagableRect.Clone(character.pos.x.intVal, character.pos.y.intVal);
            return GetHitbox(clump).Clone(center.x, center.y).Overlaps(hurtbox);
        }

        // This fire can no longer hit them
        public void Spare(Character character)
        {
            damagerComponent?.AddMeleeBlocker(character);
        }

        public override void AddBotDanger(BotDangerZones botDangerZones)
        {
            if (colliderComponent != null && damagerComponent != null)
            {
                botDangerZones.Add(colliderComponent.GetColliderBoundingRect(), damagerComponent);
            }

            // Once spread, the neighbors that caught add their own danger, from the frame after, since they missed this frame's actor update
            if (spreadTargets == null || burnFrames > SpreadFrames) return;
            for (int i = 0; i < spreadTargets.Count; i++)
            {
                TileClumpInstance target = spreadTargets[i];
                if (!layer.IsTileClumpStillThere(target)) continue;
                IntPoint center = target.GetCenterPos().ToIntPoint();
                botDangerZones.Add(GetHitbox(target).Clone(center.x, center.y), arsonist, DamagerType.bushfire);
            }
        }

        public override void Update()
        {
            base.Update();

            // Cut or lifted while burning
            if (!layer.IsTileClumpStillThere(clump))
            {
                Extinguish();
                return;
            }

            burnFrames++;
            if (burnFrames == SpreadFrames) Spread();
            if (burnFrames >= BurnOutFrames)
            {
                if (!layer.TransformTileClump(clump))
                {
                    section.TryCreateTileClumpPickup(clump, null);
                }
                Extinguish();
            }
        }

        void Spread()
        {
            if (spreadDistance >= MaxSpreadDistance) return;
            VisitNeighbors(ignite: true);
        }

        // Checks every tile along each side and the 4 diagonal corners, since a neighbor may be offset from this clump. Igniting, or collecting the
        // tall grass neighbors into spreadTargets
        void VisitNeighbors(bool ignite)
        {
            VisitNeighbor(clump.i1 - 1, clump.j1 - 1, ignite);
            VisitNeighbor(clump.i1 - 1, clump.j2 + 1, ignite);
            VisitNeighbor(clump.i2 + 1, clump.j1 - 1, ignite);
            VisitNeighbor(clump.i2 + 1, clump.j2 + 1, ignite);
            for (int i = clump.i1; i <= clump.i2; i++)
            {
                VisitNeighbor(i, clump.j1 - 1, ignite);
                VisitNeighbor(i, clump.j2 + 1, ignite);
            }
            for (int j = clump.j1; j <= clump.j2; j++)
            {
                VisitNeighbor(clump.i1 - 1, j, ignite);
                VisitNeighbor(clump.i2 + 1, j, ignite);
            }
        }

        void VisitNeighbor(int i, int j, bool ignite)
        {
            if (layer.GetTileClumpInstance(new GridCoords(i, j)) is not TileClumpInstance neighbor) return;
            if (ignite)
            {
                layer.TryIgniteTileClump(neighbor, arsonist, spreadDistance + 1);
                return;
            }

            if (spreadTargets == null || !neighbor.tileClump.HasTag(TileClumpTags.Flammable) || !neighbor.tileClump.HasTag(TileClumpTags.TallGrass)) return;
            // A clump wider than one tile borders this one along several of the tiles checked
            for (int k = 0; k < spreadTargets.Count; k++)
            {
                if (spreadTargets[k].i1 == neighbor.i1 && spreadTargets[k].j1 == neighbor.j1) return;
            }
            spreadTargets.Add(neighbor);
        }

        void Extinguish()
        {
            layer.RemoveTileFire(clump);
            DestroySelf();
        }
    }
}
