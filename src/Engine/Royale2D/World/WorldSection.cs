using Shared;

using System.Collections.Concurrent;

namespace Royale2D
{
    public enum GamblingGameType
    {
        None,
        Normal,
        HighStakes
    }

    public class WorldSection
    {
        public List<WorldSectionLayer> layers = [];
        public List<Actor> actors = [];
        public ColliderGrid colliderGrid;
        public List<CameraShakeComponent> cameraShakeComponents = [];
        public List<FxLayer> fxLayers = [];
        public World world;
        public string name;

        private readonly Dictionary<int, NavMeshNode> gridCoordsToNavMeshNode = [];
        // This is used to self-correct bots from using invalid ledges and getting stuck
        readonly ConcurrentDictionary<GridCoords, bool> taintedLedgeCoords = [];
        readonly NoAllocList<Actor> actorsToUpdate = new();
        readonly NoAllocList<Actor> actorsForGridUpdate = new();

        // Only made once a bot asks, so sections and clients without bots don't track danger
        BotDangerZones? _botDangerZones;
        public BotDangerZones botDangerZones => _botDangerZones ??= new BotDangerZones();

        private List<Particle>? _particleEffects;
        public List<Particle> particleEffects
        {
            get
            {
                if (_particleEffects == null) _particleEffects = new List<Particle>();
                return _particleEffects;
            }
        }

        // All gameplay (collision, tile tags, clumps, pathfinding) runs on the base layer. Layers above/below it are render-only
        public int baseLayerIndex;
        public WorldSectionLayer baseLayer => layers[baseLayerIndex];
        public TileData[,] baseTileGrid => baseLayer.tileGrid;

        public int gridWidth;
        public int gridHeight;
        public int pixelWidth => gridWidth * 8;
        public int pixelHeight => gridHeight * 8;

        public List<PixelZone> musicChangeZones = new List<PixelZone>();
        public List<NoScrollZone> noScrollZones = new List<NoScrollZone>();
        public List<UpgradeZone> upgradeZones = [];
        public GridRect? indoorMappingToMain;
        public string defaultMusicName;
        public bool hearsMasterSwordPullMusic;
        public bool allowsFlute;
        public bool blackPastEdges;
        public bool isLightWorld;
        public DropData dropData;
        public bool hasNonEntranceOrChestNavMeshNodes;
        public GamblingGameType gamblingGameType;
        public ShootingGallery? shootingGallery;
        public Dictionary<InstanceModel, ShopWare> randomShopWares = new(ReferenceEqualityComparer.Instance);
        // In map order, which is the order players are assigned to them
        public List<SpawnPoint> spawnPoints = [];
        public Cucco? swarmingCucco;    // Only one cucco swarm per section at a time
        public List<Bee> bees = [];
        public readonly List<CaneBlock> caneBlocks = [];
        // Sparkling spots hiding a chest item, as the top left tiles of their dig blocks. See DigSpotPlacer
        public readonly List<GridCoords> digSpots = [];
        const int DigSpotSparkleInterval = 80;
        const int DigSpotSparkleSpread = 1;
        // Every layer's, in placement order so anything shaking several at once rolls the shared RNG the same on every client. See TreePlacer
        public readonly List<ShakableTree> shakableTrees = [];
        // Sparkling trees still holding a chest item
        public readonly List<ShakableTree> itemTrees = [];

        // Alternatively to mapSection.indoorMappingToMain being set, this can be used for areas like death mountain and lost woods in overworld for simplification.
        // They have the same exact dimensions, but are just offset, and this is the offset position with respect to main overworld map section
        public GridCoords? mainSectionChildPos;

        public WorldSection(World world, MapSectionModel mapSection)
        {
            this.world = world;
            this.name = mapSection.name;

            isLightWorld = world.map.name == "lightworld";

            if (mapSection.isHighStakesGamblingGame) gamblingGameType = GamblingGameType.HighStakes;
            else if (mapSection.isGamblingGame) gamblingGameType = GamblingGameType.Normal;

            defaultMusicName = Assets.GetMapMusicName(mapSection.defaultMusicName ?? "");
            hearsMasterSwordPullMusic = mapSection.hearsMasterSwordPullMusic;
            allowsFlute = mapSection.allowsFlute;
            blackPastEdges = mapSection.blackPastEdges;
            mainSectionChildPos = mapSection.mainSectionChildPos != null ? new GridCoords(mapSection.mainSectionChildPos.Value) : null;
            dropData = mapSection.dropData?.Normalized() ?? DropData.New();

            mapSection.AssertValidBaseLayerIndex();
            baseLayerIndex = mapSection.baseLayerIndex;
            for (int i = 0; i < mapSection.layers.Count; i++)
            {
                layers.Add(new WorldSectionLayer(i, this, mapSection.layers[i]));
            }

            foreach (ZoneModel zone in mapSection.zones)
            {
                switch (zone.zoneType)
                {
                    case ZoneType.MusicChange:
                        var musicChangeZone = new PixelZone(new Zone(zone));
                        musicChangeZone.name = Assets.GetMapMusicName(musicChangeZone.name);
                        musicChangeZones.Add(musicChangeZone);
                        break;
                    case ZoneType.NoScroll:
                        noScrollZones.Add(new NoScrollZone(zone));
                        break;
                    case ZoneType.Upgrade:
                        upgradeZones.Add(new UpgradeZone(zone));
                        break;
                }
            }

            gridHeight = layers[0].tileGrid.GetLength(0);
            gridWidth = layers[0].tileGrid.GetLength(1);

            colliderGrid = new ColliderGrid(this);

            // Rolled for the whole shop at once and handed out left to right, so slots are ordered by tier
            List<InstanceModel> randomShopSlots = mapSection.instances.Where(ShopWares.IsRandomShopItem).OrderBy(i => i.pos.x).ThenBy(i => i.pos.y).ToList();
            if (randomShopSlots.Count > 0)
            {
                List<ShopWare> wares = world.shopWares.GetRandomWares(world.match.netcodeSafeRng, randomShopSlots.Count);
                for (int i = 0; i < wares.Count; i++)
                {
                    randomShopWares[randomShopSlots[i]] = wares[i];
                }
            }

            var actors = new List<Actor>();
            foreach (InstanceModel instance in mapSection.instances)
            {
                if (instance.instanceType == InstanceType.SpawnPoint)
                {
                    spawnPoints.Add(new SpawnPoint(instance.name, new FdPoint(instance.pos.x, instance.pos.y), Helpers.ParseDirection(instance.properties)));
                    continue;
                }

                Actor? actor = Actor.CreateFromInstance(this, instance);
                if (actor != null)
                {
                    actors.Add(actor);
                }
            }

            LinkWhirlpools(actors);
            baseLayer.InvalidateCharacterBlockingActorTileCoordsCache();

            if (IsWoods())
            {
                // With no pedestal the woods start how they look once the master sword is pulled
                if (world.IsMasterSwordInPedestal()) fxLayers.Add(new WoodsFogFxLayer("woods_fog"));
                else if (name != "woods_grove") fxLayers.Add(new WoodsShadowFxLayer(startShown: true));
            }
            else if (world.IsDarkWorld() && name == "woods")
            {
                fxLayers.Add(new WoodsFogFxLayer("woods_fog_dw"));
            }
            else if (isLightWorld && name == "mountain")
            {
                fxLayers.Add(new MountainFxLayer("mountain_ground"));
            }
            else if (world.IsDarkWorld() && name == "mountain")
            {
                fxLayers.Add(new MountainFxLayer("mountain_ground_dw"));
            }
            else if (isLightWorld && name == "bridge_underside")
            {
                fxLayers.Add(new StaticOverlayFxLayer("bridge_shadow"));
            }
        }

        void LinkWhirlpools(List<Actor> actors)
        {
            foreach (IGrouping<string, Whirlpool> pair in actors.OfType<Whirlpool>().GroupBy(w => w.pairName))
            {
                List<Whirlpool> whirlpools = pair.ToList();
                if (whirlpools.Count != 2)
                {
                    throw new Exception($"Section {name} has {whirlpools.Count} {InstanceType.Whirlpool} instances named \"{pair.Key}\", needs exactly 2.");
                }
                whirlpools[0].partner = whirlpools[1];
                whirlpools[1].partner = whirlpools[0];
            }
        }

        public bool IsWoods()
        {
            return isLightWorld && (name == "woods" || name == "woods_grove");
        }

        public void InitNavMeshNodeCache(IEnumerable<NavMeshNode> nodes)
        {
            gridCoordsToNavMeshNode.Clear();
            hasNonEntranceOrChestNavMeshNodes = false;
            foreach (NavMeshNode node in nodes)
            {
                if (node.type == NavMeshNodeType.Default)
                {
                    hasNonEntranceOrChestNavMeshNodes = true;
                }

                if (!IsInBounds(node.coords))
                {
                    throw new Exception($"Nav mesh node {node.id} is outside map section bounds at {node.coords}.");
                }

                int key = node.coords.GetHashCode();
                gridCoordsToNavMeshNode[key] = node;
            }
        }

        public bool TryGetCachedNavMeshNode(Func<NavMeshNode, bool> predicate, GridCoords coords, out NavMeshNode? node)
        {
            node = null;
            int key = coords.GetHashCode();
            if (!gridCoordsToNavMeshNode.TryGetValue(key, out NavMeshNode? candidate))
            {
                return false;
            }

            if (!predicate(candidate))
            {
                return false;
            }

            node = candidate;
            return true;
        }

        public bool TaintLedge(TileInstance ledge)
        {
            return taintedLedgeCoords.TryAdd(new GridCoords(ledge.i, ledge.j), true);
        }

        // Whether anything opaque on the top layer (i.e. a roof or tree canopy) would hide a footprintTiles x footprintTiles area from its top left tile
        public bool IsCoveredByTopLayer(int i, int j, int footprintTiles)
        {
            int topLayerIndex = layers.Count - 1;
            if (topLayerIndex <= baseLayerIndex)
            {
                return false;
            }

            TileData[,] topTileGrid = layers[topLayerIndex].tileGrid;
            for (int di = 0; di < footprintTiles; di++)
            {
                for (int dj = 0; dj < footprintTiles; dj++)
                {
                    int tileI = i + di;
                    int tileJ = j + dj;
                    if (tileI < 0 || tileI >= gridHeight || tileJ < 0 || tileJ >= gridWidth)
                    {
                        continue;
                    }

                    TileData tile = topTileGrid[tileI, tileJ];
                    if (tile.id != 0 && !tile.isTransparent)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        public bool IsLedgeTainted(GridCoords coords)
        {
            return taintedLedgeCoords.ContainsKey(coords);
        }

        private bool IsInBounds(GridCoords coords)
        {
            return coords.i >= 0 && coords.i < gridHeight && coords.j >= 0 && coords.j < gridWidth;
        }

        public bool IsInUpgradeZone(IntRect rect, Direction direction)
        {
            foreach (UpgradeZone upgradeZone in upgradeZones)
            {
                if (upgradeZone.direction == direction && upgradeZone.rect.Overlaps(rect)) return true;
            }
            return false;
        }

        public void Update()
        {
            using var actorsForGridUpdateContext = actorsForGridUpdate.Use();
            List<Actor> actorsForGridUpdateResults = actorsForGridUpdateContext.list;
            using var actorsToUpdateContext = actorsToUpdate.Use();
            List<Actor> actorsToUpdateResults = actorsToUpdateContext.list;
            foreach (WorldSectionLayer layer in layers)
            {
                layer.Update();
            }

            foreach (FxLayer fxLayer in fxLayers)
            {
                fxLayer.Update();
            }

            shootingGallery?.Update();

            // Game logic
            FillActorSnapshot(actorsToUpdateResults);
            for (int i = 0; i < actorsToUpdateResults.Count; i++)
            {
                Actor actor = actorsToUpdateResults[i];
                FdPoint lastPos = actor.pos;
                actor.PreUpdate();
                actor.Update();
                actor.RenderUpdate();
                actor.PostUpdate();
                actor.deltaPos = actor.pos - lastPos;
                actor.OnPositionChanged(lastPos, actor.pos);
                if (_botDangerZones != null && !actor.isDestroyed)
                {
                    // A character's state, so each attack is its own source
                    _botDangerZones.BeginSource(actor is Character character ? character.charState : actor);
                    actor.AddBotDanger(_botDangerZones);
                }
            }
            _botDangerZones?.Publish();
            UpdateParticles();
            UpdateDigSpotSparkles();
            UpdateItemTreeSparkles();

            // FYI we only update the actor grid after its Update() step has run for simplicity.
            // Limitations: any changes in hitboxes (pos, sprite, etc) in actor.Update() will not be reflected until next frame, or in a subsequent actor on the same frame
            // ALWAYS keep this limitation in mind. If these limitations present problems in future, come up with different solution.
            cameraShakeComponents.Clear();
            FillActorSnapshot(actorsForGridUpdateResults);
            for (int i = 0; i < actorsForGridUpdateResults.Count; i++)
            {
                Actor actor = actorsForGridUpdateResults[i];
                if (actor is Anim) continue;    // for perf
                if (actor.GetComponent<ColliderComponent>() is ColliderComponent cc)
                {
                    colliderGrid.UpdateInGrid(cc, this);
                }
                if (actor.GetComponent<CameraShakeComponent>() is CameraShakeComponent csc)
                {
                    cameraShakeComponents.Add(csc);
                }
            }
        }

        public void Render(Drawer drawer)
        {
            foreach (FxLayer fxLayer in fxLayers)
            {
                if (!fxLayer.isForeground) fxLayer.Render(drawer);
            }

            if (!DevConsole.disableTiles)
            {
                int layerLimit = DevConsole.renderOnlyLayer1 ? 1 : DevConsole.renderOnlyLayer2 ? 2 : layers.Count;
                for (int layerIndex = 0; layerIndex < layers.Count && layerIndex < layerLimit; layerIndex++)
                {
                    layers[layerIndex].Render(drawer, world.camera.view);
                }
            }

            if (!DevConsole.disableActors)
            {
                int actorCount = actors.Count;
                for (int actorIndex = 0; actorIndex < actorCount; actorIndex++)
                {
                    RenderActorIfVisible(actors[actorIndex], drawer);
                }
            }

            if (!DevConsole.disableParticles)
            {
                if (_particleEffects != null)
                {
                    int particleEffectCount = _particleEffects.Count;
                    for (int particleIndex = 0; particleIndex < particleEffectCount; particleIndex++)
                    {
                        _particleEffects[particleIndex].Render(drawer);
                    }
                }
            }

            world.moonPearlSpawner?.RenderLandingSpots(drawer, this);
            world.crystalDropSpawner?.RenderLandingSpots(drawer, this);
            world.mapMarkers.RenderGroundMarkers(drawer, this);

            if (!DevConsole.disableStorm)
            {
                world.storm.Render(drawer, this, world.camera.view);
            }

            foreach (FxLayer fxLayer in fxLayers)
            {
                if (fxLayer.isForeground) fxLayer.Render(drawer);
            }

            if (Options.main.showBotDebugText)
            {
                BotDebugTextRenderer.Render(drawer, this, spectatedOnly: Debug.main?.botDebugTextMode == BotDebugTextMode.Spectated);
            }
            else
            {
                BotDebugTextRenderer.RenderThrottledLongIcons(drawer, this);
            }

            Debug.main?.RenderToWorld(drawer, this, colliderGrid);
        }

        public void AddActor(Actor actor)
        {
            // Should never add a destroyed actor, this could happen if transitioning sections
            if (actor.isDestroyed) return;

            actor.section = this;
            actors.Add(actor);
            if (actor is Bee bee) bees.Add(bee);
            if (actor is CaneBlock caneBlock) caneBlocks.Add(caneBlock);
        }

        private void FillActorSnapshot(List<Actor> output)
        {
            output.Clear();
            for (int i = 0; i < actors.Count; i++)
            {
                output.Add(actors[i]);
            }
        }

        // Cosmetic, so only spots the local camera can see spawn anything. Runs once per step so the rate doesn't depend on frame rate
        void UpdateDigSpotSparkles()
        {
            Camera camera = world.camera;
            if (digSpots.Count == 0 || camera.section != this || !camera.enabled) return;

            Point cameraPos = camera.pos;
            for (int n = 0; n < digSpots.Count; n++)
            {
                // Staggered so nearby spots don't twinkle in unison
                if ((world.frameNum + (n * 3)) % DigSpotSparkleInterval != 0) continue;

                FdPoint center = ShovelState.GetDigBlockCenter(digSpots[n]);
                Point centerPoint = center.ToFloatPoint();
                if (MathF.Abs(centerPoint.x - cameraPos.x) > camera.halfViewW + DigSpotSparkleSpread) continue;
                if (MathF.Abs(centerPoint.y - cameraPos.y) > camera.halfViewH + DigSpotSparkleSpread) continue;

                int offsetX = Helpers.RandomRange(-DigSpotSparkleSpread, DigSpotSparkleSpread);
                int offsetY = Helpers.RandomRange(-DigSpotSparkleSpread, DigSpotSparkleSpread);
                SparkleParticle sparkle = SparkleParticle.Spawn(this, center.AddXY(offsetX, offsetY), "sword_sparkle");
                sparkle.zIndex = new ZIndex(baseLayerIndex, ZIndex.LayerOffsetGroundFx, int.MinValue, 0);
            }
        }

        // Cosmetic and local camera only, like dig spot sparkles. Drawn over everything so the canopy can't hide them
        void UpdateItemTreeSparkles()
        {
            Camera camera = world.camera;
            if (itemTrees.Count == 0 || camera.section != this || !camera.enabled) return;

            Point cameraPos = camera.pos;
            for (int n = 0; n < itemTrees.Count; n++)
            {
                if ((world.frameNum + (n * 3)) % DigSpotSparkleInterval != 0) continue;

                FdPoint pos = itemTrees[n].GetSparklePos();
                Point point = pos.ToFloatPoint();
                if (MathF.Abs(point.x - cameraPos.x) > camera.halfViewW || MathF.Abs(point.y - cameraPos.y) > camera.halfViewH) continue;

                SparkleParticle sparkle = SparkleParticle.Spawn(this, pos, "sword_sparkle");
                sparkle.zIndex = new ZIndex(layers.Count - 1, ZIndex.LayerOffsetEverythingAbove, int.MinValue, 0);
            }
        }

        private void UpdateParticles()
        {
            if (_particleEffects == null) return;
            for (int i = _particleEffects.Count - 1; i >= 0; i--)
            {
                Particle particle = _particleEffects[i];
                particle.Update();
                if (particle.isDestroyed)
                {
                    _particleEffects.RemoveAt(i);
                    world.particlePool.Return(particle);
                }
            }
        }

        private static void RenderActorIfVisible(Actor actor, Drawer drawer)
        {
            if (actor.IsVisible())
            {
                actor.Render(drawer);
            }
            // Allies still see where a bush hider is
            else if (actor is Character character && character.IsHiddenInBush())
            {
                AllianceIndicatorRenderer.Render(drawer, character);
            }
        }

        public void RemoveActor(Actor actor)
        {
            if (actor.GetComponent<ColliderComponent>() is ColliderComponent cc)
            {
                colliderGrid.RemoveFromGrid(cc);
            }

            if (actor.GetComponent<CameraShakeComponent>() is CameraShakeComponent csc)
            {
                cameraShakeComponents.Remove(csc);
            }

            actors.Remove(actor);
            if (actor is Bee bee) bees.Remove(bee);
            if (actor is CaneBlock caneBlock) caneBlocks.Remove(caneBlock);
        }

        public GridRect MapGridRectToMain(GridRect gridRect)
        {
            GridRect mapping = indoorMappingToMain!.Value;
            int rows = mapping.i2 - mapping.i1 + 1;
            int cols = mapping.j2 - mapping.j1 + 1;
            int i1 = mapping.i1 + (gridRect.i1 * rows / gridHeight);
            int j1 = mapping.j1 + (gridRect.j1 * cols / gridWidth);
            int i2 = mapping.i1 + ((gridRect.i2 + 1) * rows / gridHeight) - 1;
            int j2 = mapping.j1 + ((gridRect.j2 + 1) * cols / gridWidth) - 1;
            return new GridRect(i1, j1, Math.Max(i1, i2), Math.Max(j1, j2));
        }

        // Can also think of this as "GetOverworldPos(Point insideStructurePos)"
        public FdPoint GetMainSectionPos(FdPoint nonMainSectionPos)
        {
            if (mainSectionChildPos != null)
            {
                return nonMainSectionPos.AddXY(mainSectionChildPos.Value.j * 8, mainSectionChildPos.Value.i * 8);
            }

            if (indoorMappingToMain == null)
            {
                return nonMainSectionPos;
            }
            
            IntRect overworldRect = indoorMappingToMain.Value.GetIntRect();

            Fd xScale = Fd.New(overworldRect.w) / pixelWidth;
            Fd yScale = Fd.New(overworldRect.h) / pixelHeight;

            Fd adjustedX = overworldRect.x1 + (nonMainSectionPos.x * xScale);
            Fd adjustedY = overworldRect.y1 + (nonMainSectionPos.y * yScale);

            return new FdPoint(adjustedX, adjustedY);
        }

        // initDir: which way wandering pickups (fairies) first move
        public Actor? CreateRandomPickup(FdPoint pos, bool bounceUp, TileClump? tileClump = null, FdPoint? initDir = null, int? nothingPercent = null)
        {
            PickupType? pickupType = world.pickupRarityChart.GetRandomPickupType(world.match.netcodeSafeRng, tileClump, nothingPercent);
            if (pickupType == null) return null;
            return CreatePickup(pickupType.Value, pos, bounceUp, initDir);
        }

        // Wandering pickups first move away from transformerPos, if any, so they aren't immediately collected
        public Actor? TryCreateTileClumpPickup(TileClumpInstance tileClumpInstance, FdPoint? transformerPos)
        {
            if (!PickupRarityChart.HasTileClumpNothingPercent(tileClumpInstance.tileClump)) return null;
            FdPoint pos = tileClumpInstance.GetCenterPos().AddXY(0, -2);
            FdPoint? initDir = tileClumpInstance.GetCenterPos() - transformerPos;
            return CreateRandomPickup(pos, true, tileClumpInstance.tileClump, initDir);
        }

        public Actor CreatePickup(PickupType pickupType, FdPoint pos, bool bounceUp, FdPoint? initDir = null)
        {
            switch (pickupType)
            {
                case PickupType.greenRupee: return Collectables.CreateGreenRupee(this, pos, bounceUp);
                case PickupType.blueRupee: return Collectables.CreateBlueRupee(this, pos, bounceUp);
                case PickupType.redRupee: return Collectables.CreateRedRupee(this, pos, bounceUp);
                case PickupType.arrows: return Collectables.CreateArrow(this, pos, bounceUp, PickupRarityChart.GetRandomArrowAmount(world.match.netcodeSafeRng));
                case PickupType.heart: return Collectables.CreateHeart(this, pos, bounceUp);
                case PickupType.smallMagic: return Collectables.CreateSmallMagic(this, pos, bounceUp);
                case PickupType.largeMagic: return Collectables.CreateLargeMagic(this, pos, bounceUp);
                case PickupType.fairy: return new Fairy(this, pos, true, initDir);
                case PickupType.bee: return new Bee(this, pos, null, initDir);
                default: throw new Exception($"WorldSection: unhandled pickup {pickupType}");
            }
        }
    }
}
