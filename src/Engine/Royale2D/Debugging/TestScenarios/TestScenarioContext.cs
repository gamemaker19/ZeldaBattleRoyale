namespace Royale2D
{
    // What a scenario's setup and check work with, plus helpers any suite can use. Lives for the whole match, across scenario resets
    public class TestScenarioContext
    {
        public readonly World world;
        public readonly Debug debug;
        public readonly Character mainCharacter;
        // World frames since the main character's bot takeover turned on for this run
        public int elapsedFrames;
        public bool timedOut;

        // Tiles scenarios placed, with what they replaced, so the next reset puts the map back. See PlaceTileClump
        readonly List<PlacedTile> placedTiles = [];
        readonly record struct PlacedTile(WorldSectionLayer layer, int i, int j, TileData oldTile, TileClumpInstance? oldClumpInstance);

        public TestScenarioContext(World world, Debug debug, Character mainCharacter)
        {
            this.world = world;
            this.debug = debug;
            this.mainCharacter = mainCharacter;
        }

        public void Teleport(Character character, string debugSpotCsv)
        {
            Debug.ParseDebugSpot(debugSpotCsv, out string sectionName, out IntPoint pos);
            character.ChangeSectionDebug(sectionName, pos.ToFdPoint());
        }

        public void SetInventory(Character character, List<ItemType?> items) => Debug.SetDebugInventory(character, items);

        // Back to a plain idle state, clearing anything a previous scenario left on it
        public void ResetCharacter(Character character)
        {
            character.ChangeState(new IdleState(character));
            character.directionComponent.Change(Direction.Down);
            character.damagableComponent.ClearInvuln();
            character.burnableComponent.Extinguish();
            character.DestroyBoomerangs();
        }

        public List<Character> GetOtherLivingCharacters()
        {
            return world.characters.Where(character => character != mainCharacter && character.IsAlive() && !character.isDestroyed).ToList();
        }

        public List<FieldItem> GetFieldItems()
        {
            List<FieldItem> fieldItems = [];
            foreach (WorldSection section in world.sections)
            {
                foreach (Actor actor in section.actors)
                {
                    if (actor is FieldItem fieldItem && !fieldItem.isDestroyed) fieldItems.Add(fieldItem);
                }
            }
            return fieldItems;
        }

        public void DestroyFieldItems()
        {
            foreach (FieldItem fieldItem in GetFieldItems())
            {
                fieldItem.DestroySelf();
            }
        }

        // Places one of the map's tile clumps (by name) with its top left tile at i1, j1 on the section's base layer. Tile rendering, collision and
        // pathfinding all read the tile grid live, so it takes effect at once. Recorded so the next reset puts back what was there
        public void PlaceTileClump(WorldSection section, string clumpName, int i1, int j1)
        {
            WorldSectionLayer layer = section.baseLayer;
            TileClump clump = layer.tileClumps[clumpName];
            TileClumpInstance clumpInstance = new(clump, i1, j1);
            for (int k = 0; k < clump.rows; k++)
            {
                for (int l = 0; l < clump.cols; l++)
                {
                    int i = i1 + k;
                    int j = j1 + l;
                    TileClumpInstance? oldClumpInstance = layer.tileClumpInstanceCache.TryGetValue(Helpers.GetIJHashCode(i, j), out TileClumpInstance old) ? old : null;
                    placedTiles.Add(new PlacedTile(layer, i, j, layer.tileGrid[i, j], oldClumpInstance));
                    layer.TransformTile(i, j, clump.tileIds[k, l], clumpInstance);
                }
            }
        }

        // Places a single tile by id at i, j on the section's base layer, outside of any tile clump. Recorded like PlaceTileClump
        public void PlaceTile(WorldSection section, int tileId, int i, int j)
        {
            WorldSectionLayer layer = section.baseLayer;
            int hash = Helpers.GetIJHashCode(i, j);
            TileClumpInstance? oldClumpInstance = layer.tileClumpInstanceCache.TryRemove(hash, out TileClumpInstance old) ? old : null;
            placedTiles.Add(new PlacedTile(layer, i, j, layer.tileGrid[i, j], oldClumpInstance));
            layer.tileGrid[i, j] = layer.tileDatas[tileId];
        }

        public void RestorePlacedTiles()
        {
            // In reverse, so a tile placed more than once ends up with what was there before the first placement
            for (int n = placedTiles.Count - 1; n >= 0; n--)
            {
                PlacedTile placedTile = placedTiles[n];
                WorldSectionLayer layer = placedTile.layer;
                layer.tileGrid[placedTile.i, placedTile.j] = placedTile.oldTile;

                int hash = Helpers.GetIJHashCode(placedTile.i, placedTile.j);
                if (placedTile.oldClumpInstance is TileClumpInstance oldClumpInstance) layer.tileClumpInstanceCache[hash] = oldClumpInstance;
                else layer.tileClumpInstanceCache.TryRemove(hash, out _);
            }
            placedTiles.Clear();
        }
    }
}
