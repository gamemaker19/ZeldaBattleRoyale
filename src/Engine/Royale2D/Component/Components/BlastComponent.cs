using Shared;

namespace Royale2D
{
    // Applies an explosion to the tiles its hitbox covers, once as it goes off. What it can do comes from its damager. Needs a ColliderComponent on the actor
    public class BlastComponent : Component
    {
        readonly DamagerType damagerType;
        readonly Character attacker;
        readonly NoAllocList<TileInstance> tilesTouching = new();
        bool done;

        Damager damager => Damagers.damagers[damagerType];

        public BlastComponent(Actor actor, DamagerType damagerType, Character attacker) : base(actor)
        {
            this.damagerType = damagerType;
            this.attacker = attacker;
        }

        public override void Update()
        {
            base.Update();
            if (done) return;
            done = true;

            using var tilesTouchingContext = tilesTouching.Use();
            List<TileInstance> tilesTouchingResults = tilesTouchingContext.list;
            actor.GetComponent<ColliderComponent>()!.GetTilesTouching(tilesTouchingResults);

            WorldSectionLayer layer = actor.baseLayer;
            for (int i = 0; i < tilesTouchingResults.Count; i++)
            {
                TileInstance tile = tilesTouchingResults[i];
                if (layer.GetTileClumpInstance(new GridCoords(tile.i, tile.j)) is not TileClumpInstance clump) continue;

                if (CanBreakWall(clump.tileClump))
                {
                    layer.TransformTileClump(clump);
                    actor.PlaySound("secret");
                }
                else if (CanBreak(clump.tileClump))
                {
                    layer.BreakTileClump(clump, actor, damagerType, attacker);
                }
            }
        }

        bool CanBreakWall(TileClump clump)
        {
            if (damager.breaksCrackedWalls && clump.HasTag(TileClumpTags.CrackedWall)) return true;
            return damager.isSuperBlast && clump.HasTag(TileClumpTags.SuperCrackedWall);
        }

        bool CanBreak(TileClump clump)
        {
            if (clump.HasTag(TileClumpTags.Bush) || clump.HasTag(TileClumpTags.Pot)) return true;
            return damager.isSuperBlast && (clump.HasTag(TileClumpTags.Rock) || clump.HasTag(TileClumpTags.RockPile));
        }
    }
}
