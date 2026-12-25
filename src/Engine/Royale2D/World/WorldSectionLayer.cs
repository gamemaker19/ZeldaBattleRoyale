using Pathfinding;
using Shared;

using System.Collections.Concurrent;

namespace Royale2D
{
    public class WorldSectionLayer
    {
        public int layerIndex;
        public WorldSection section;
        public Dictionary<int, TileData> tileDatas => section.world.tileDatas;
        public Dictionary<string, TileClump> tileClumps => section.world.tileClumps;

        public ConcurrentDictionary<int, TileClumpInstance> tileClumpInstanceCache;

        public ConcurrentDictionary<int, bool> characterBlockingActorTileCoordsCache = [];

        public TileData[,] tileGrid;

        // By the clump's top left tile. Only looked up, never enumerated
        readonly Dictionary<int, TileFire> tileFires = [];
        // By the clump's top left tile. See TreePlacer
        public readonly Dictionary<int, ShakableTree> shakableTrees = [];

        // Cached instead of allocating a fresh `_ => true` lambda on every FindClosestNode(Async) call that doesn't
        // pass its own predicate (the common case).
        static readonly Func<NavMeshNode, bool> AlwaysTruePredicate = static _ => true;

        public TileLayerRenderer tileLayerRenderer;

        public WorldSectionLayer(int layerIndex, WorldSection section, MapSectionLayerModel mapSectionLayer)
        {
            this.layerIndex = layerIndex;
            this.section = section;

            tileGrid = new TileData[mapSectionLayer.tileGrid.GetLength(0), mapSectionLayer.tileGrid.GetLength(1)];
            for (int i = 0; i < mapSectionLayer.tileGrid.GetLength(0); i++)
            {
                for (int j = 0; j < mapSectionLayer.tileGrid.GetLength(1); j++)
                {
                    int tileId = mapSectionLayer.tileGrid[i, j];
                    tileGrid[i, j] = section.world.tileDatas[tileId];
                }
            }

            tileClumpInstanceCache = CreateTileClumpInstanceCache(tileClumps.Values.ToList());

            tileLayerRenderer = new TileLayerRenderer(tileGrid, layerIndex, layerIndex == section.baseLayerIndex && !section.blackPastEdges);
        }

        // Engine code can use this to generate a tile clump cache on map load. Key is GridCoords ToString() representation.
        // If this ends up being too slow to load, can do it on export, though this does increase export complexity and file size
        public ConcurrentDictionary<int, TileClumpInstance> CreateTileClumpInstanceCache(List<TileClump> tileClumps)
        {
            var cache = new ConcurrentDictionary<int, TileClumpInstance>();
            for (int i = 0; i < tileGrid.GetLength(0); i++)
            {
                for (int j = 0; j < tileGrid.GetLength(1); j++)
                {
                    foreach (TileClump clump in tileClumps)
                    {
                        if (clump.CheckIfClumpMatches(tileGrid, i, j))
                        {
                            for (int k = i; k < i + clump.rows; k++)
                            {
                                for (int l = j; l < j + clump.cols; l++)
                                {
                                    cache[Helpers.GetIJHashCode(k, l)] = new TileClumpInstance(clump, i, j);
                                }
                            }
                            break;
                        }
                    }
                }
            }
            return cache;
        }

        public void Update()
        {
        }

        public void Render(Drawer drawer, SFML.Graphics.View view)
        {
            tileLayerRenderer.Render(drawer, view, this);
        }

        public TileInstance? GetTileInstance(int i, int j)
        {
            if (!tileGrid.InRange(i, j)) return null;

            return new TileInstance(this, tileGrid[i, j], i, j);
        }

        public TileClumpInstance? GetTileClumpInstance(GridCoords coords)
        {
            return tileClumpInstanceCache.TryGetValue(coords.GetHashCode(), out TileClumpInstance tileClumpInstance)
                ? tileClumpInstance
                : null;
        }

        public TileClumpInstance? GetTileClumpAt(FdPoint pos, string tileClumpTag)
        {
            return GetTileInstance(pos.y.intVal / 8, pos.x.intVal / 8)?.GetTileClumpInstanceFromTag(tileClumpTag);
        }

        public bool IsTileClumpStillThere(TileClumpInstance clump)
        {
            return GetTileClumpInstance(new GridCoords(clump.i1, clump.j1)) is TileClumpInstance current
                && current.tileClump == clump.tileClump && current.i1 == clump.i1 && current.j1 == clump.j1;
        }

        public void TryShakeTree(TileClumpInstance clump, Character character, bool allowItem)
        {
            shakableTrees.GetValueOrDefault(Helpers.GetIJHashCode(clump.i1, clump.j1))?.Shake(character, allowItem);
        }

        public TileFire? GetTileFire(TileClumpInstance clump)
        {
            return tileFires.GetValueOrDefault(Helpers.GetIJHashCode(clump.i1, clump.j1));
        }

        // spreadDistance is how many clumps it is from where the fire started
        public TileFire? TryIgniteTileClump(TileClumpInstance clump, Character arsonist, int spreadDistance = 0)
        {
            int key = Helpers.GetIJHashCode(clump.i1, clump.j1);
            if (!clump.tileClump.HasTag(TileClumpTags.Flammable) || tileFires.ContainsKey(key)) return null;

            var fire = new TileFire(this, clump, arsonist, spreadDistance);
            tileFires[key] = fire;
            return fire;
        }

        public void RemoveTileFire(TileClumpInstance clump)
        {
            tileFires.Remove(Helpers.GetIJHashCode(clump.i1, clump.j1));
        }

        public bool IsTileOccupiedByCharacterBlockingActor(GridCoords coords)
        {
            return characterBlockingActorTileCoordsCache.ContainsKey(coords.GetHashCode());
        }

        public void InvalidateCharacterBlockingActorTileCoordsCache()
        {
            ConcurrentDictionary<int, bool> characterBlockingActorTileCoords = [];
            List<Collider> characterBlockingActorWallColliders = [];
            List<GridCoords> characterBlockingActorGridCoords = [];

            for (int i = 0; i < section.actors.Count; i++)
            {
                Actor actor = section.actors[i];
                if (!IsCharacterBlockingActor(actor) || actor.isDestroyed)
                {
                    continue;
                }

                if (actor.GetComponent<ColliderComponent>() is not ColliderComponent colliderComponent || colliderComponent.disabled)
                {
                    continue;
                }

                characterBlockingActorWallColliders.Clear();
                colliderComponent.GetWallColliders(characterBlockingActorWallColliders);
                for (int j = 0; j < characterBlockingActorWallColliders.Count; j++)
                {
                    Collider collider = characterBlockingActorWallColliders[j];
                    IntShape actorShape = collider.GetActorWorldShape(actor);
                    if (!actorShape.IsRect())
                    {
                        continue;
                    }

                    characterBlockingActorGridCoords.Clear();
                    Helpers.GetOverlappingGridCoords(characterBlockingActorGridCoords, tileGrid, actorShape.GetRect(), 8);
                    for (int k = 0; k < characterBlockingActorGridCoords.Count; k++)
                    {
                        characterBlockingActorTileCoords.TryAdd(characterBlockingActorGridCoords[k].GetHashCode(), true);
                    }
                }
            }

            characterBlockingActorTileCoordsCache = characterBlockingActorTileCoords;
        }

        bool IsCharacterBlockingActor(Actor actor)
        {
            return actor is Npc || actor is ShopItem;
        }

        // Breaks it with the break anim and a drop, which moves away from creator. With a damagerType, anyone hiding inside is caught in it
        public void BreakTileClump(TileClumpInstance clump, Actor creator, DamagerType? damagerType = null, Character? attacker = null)
        {
            Character? hider = damagerType != null && clump.tileClump.HasTag(TileClumpTags.Bush) ? BushHideState.GetHider(this, clump) : null;
            if (!TransformTileClumpWithAnim(clump, creator))
            {
                section.TryCreateTileClumpPickup(clump, creator.pos);
            }

            // After the transform, since a bush that's still there protects them
            if (hider != null)
            {
                FdPoint recoilUnitVec = creator.pos == hider.pos ? FdPoint.Zero : creator.pos.DirToNormalized(hider.pos);
                hider.damagableComponent.ApplyDamage(Damagers.damagers[damagerType!.Value], attacker, null, recoilUnitVec);
            }
        }

        // Returns true if the transform revealed an entrance (see TransformTileClump)
        public bool TransformTileClumpWithAnim(TileClumpInstance tileClumpInstance, Actor creator, string? overrideTransformClumpName = null)
        {
            TileClump tileClump = tileClumpInstance.tileClump;
            if (tileClump.rows > 2)
            {
                Anim.CreateBreakGrid(creator, tileClumpInstance.GetCenterPos(), tileClump.GetBreakSpriteName(), tileClump.breakSound);
            }
            else
            {
                new Anim(creator, tileClumpInstance.GetCenterPos(), tileClump.GetBreakSpriteName(), new AnimOptions { soundName = tileClump.breakSound });
            }
            return TransformTileClump(tileClumpInstance, overrideTransformClumpName);
        }

        // Returns true if the transform revealed an entrance, in which case callers shouldn't spawn a tile clump pickup
        public bool TransformTileClump(TileClumpInstance tileClumpInstance, string? overrideTransformClumpName = null)
        {
            string transformClumpName = overrideTransformClumpName ?? tileClumpInstance.tileClump.transformClumpName;
            bool revealEntrance = overrideTransformClumpName == null
                && tileClumpInstance.tileClump.transformClumpName2 != ""
                && tileClumps.ContainsKey(tileClumpInstance.tileClump.transformClumpName2)
                && TileClumpOverlapsEntrance(tileClumpInstance);

            if (revealEntrance)
            {
                transformClumpName = tileClumpInstance.tileClump.transformClumpName2;
            }

            if (!tileClumps.ContainsKey(transformClumpName)) return false;

            WorldSectionLayer? layerAbove = section.layers.SafeGet(layerIndex + 1);

            TileClump newTileClump = tileClumps[transformClumpName];
            var newTileClumpInstance = new TileClumpInstance(newTileClump, tileClumpInstance.i1, tileClumpInstance.j1);
            for (int i = tileClumpInstance.i1; i <= tileClumpInstance.i2; i++)
            {
                for (int j = tileClumpInstance.j1; j <= tileClumpInstance.j2; j++)
                {
                    bool isSubsection = tileClumpInstance.tileClump.subsections.Any(ss => ss.cells.Any(c => c.i == i - tileClumpInstance.i1 && c.j == j - tileClumpInstance.j1));
                    int newTileId = newTileClump.tileIds[i - tileClumpInstance.i1, j - tileClumpInstance.j1];
                    if (isSubsection && layerAbove != null)
                    {
                        layerAbove.TransformTile(i, j, newTileId, newTileClumpInstance);
                    }

                    TransformTile(i, j, newTileId, newTileClumpInstance);
                }
            }

            if (revealEntrance)
            {
                new SoundActor(section, tileClumpInstance.GetCenterPos(), "secret");
            }

            return revealEntrance;
        }

        public bool TileClumpOverlapsEntrance(TileClumpInstance tileClumpInstance)
        {
            if (!section.world.entranceSystem.sectionNameToEntrances.TryGetValue(section.name, out List<Entrance>? entrances))
            {
                return false;
            }

            IntRect tileClumpRect = IntRect.CreateWH(
                tileClumpInstance.j1 * 8,
                tileClumpInstance.i1 * 8,
                tileClumpInstance.GetPixelWidth(),
                tileClumpInstance.GetPixelHeight());

            foreach (Entrance entrance in entrances)
            {
                if (tileClumpRect.Overlaps(entrance.worldRect))
                {
                    return true;
                }
            }

            return false;
        }

        public void TransformTile(int i, int j, int newTileId, TileClumpInstance newTileClumpInstance)
        {
            tileGrid[i, j] = tileDatas[newTileId];
            tileClumpInstanceCache[Helpers.GetIJHashCode(i, j)] = newTileClumpInstance;
        }

        public async ValueTask<NavMeshNode?> FindClosestNodeAsync(Bot bot, TilePathfinder pathfinder, string debugIdentifier, GridCoords coords, int maxVisitedTiles, Func<NavMeshNode, bool>? predicate = null)
        {
            NavMeshNode? closestNode = null;
            await pathfinder.With(section.world.pathfinderNoAllocObjectPool.BorrowPathfinderNoAllocCache()).FindNearestTileAsync(bot, debugIdentifier, section.name, tileGrid, coords, candidateCoords =>
            {
                return section.TryGetCachedNavMeshNode(predicate ?? AlwaysTruePredicate, candidateCoords, out closestNode);
            }, maxVisitedTiles);

            return closestNode;
        }

        // Synchronous sibling for callers without an AI instance (e.g. one-time world init, before the bot work scheduler starts).
        public NavMeshNode? FindClosestNode(TilePathfinder pathfinder, GridCoords coords, int maxVisitedTiles, Func<NavMeshNode, bool>? predicate = null)
        {
            NavMeshNode? closestNode = null;
            pathfinder.With(section.world.pathfinderNoAllocObjectPool.BorrowPathfinderNoAllocCache()).FindNearestTile(tileGrid, coords, candidateCoords =>
            {
                return section.TryGetCachedNavMeshNode(predicate ?? AlwaysTruePredicate, candidateCoords, out closestNode);
            }, maxVisitedTiles);

            return closestNode;
        }
    }
}
