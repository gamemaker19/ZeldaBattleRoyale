using Pathfinding;

namespace Royale2D
{
    // Picks which bots go for a dropped legendary item: the master sword when the minimap shows it (not randomized), and triforces found on
    // the map. Only a handful per drop, so the whole lobby doesn't converge, picked at random with closer bots more likely. Smart bots come
    // from a few screens away, dumb ones only from about a screen. A dumb bot that picks one up becomes smart, since legendary holders always
    // are (see BotPrioritizer). A chaser that dies, gives up or stops wanting it is replaced. Bot state, only meaningful on the bot input owner
    public class LegendaryDropChase
    {
        const int MinChasers = 2;
        const int MaxChasers = 4;
        // In main section pixels
        const int SmartChaseRange = 960;
        const int DumbChaseRange = 320;
        // So refilling doesn't pull in a new chaser every frame a candidate turns up
        const int RefillFrames = 120;

        class Chase
        {
            public FieldItem item = null!;
            public FdPoint landedPos;
            public GridCoords pickupCoords;
            public NavMeshNode node = null!;
            public int targetChasers;
            public int lastRefillFrame = int.MinValue / 2;
            public readonly List<Character> chasers = [];
            // Bots that gave up on this drop, never picked for it again
            public readonly HashSet<Character> quitters = [];
        }

        readonly World world;
        readonly List<Chase> chases = [];
        readonly List<FieldItem> droppedItems = [];
        readonly List<(Character character, int weight)> candidates = [];
        int lastRefreshFrame = -1;

        public LegendaryDropChase(World world)
        {
            this.world = world;
        }

        // The drop this character is chasing, if any. Main thread only
        public (FieldItem item, GridCoords pickupCoords, NavMeshNode node)? GetChaseFor(Character character)
        {
            Refresh();
            foreach (Chase chase in chases)
            {
                if (chase.chasers.Contains(character)) return (chase.item, chase.pickupCoords, chase.node);
            }
            return null;
        }

        public void Leave(Character character, FieldItem item)
        {
            foreach (Chase chase in chases)
            {
                if (chase.item != item) continue;
                chase.chasers.Remove(character);
                chase.quitters.Add(character);
            }
        }

        void Refresh()
        {
            if (lastRefreshFrame == world.frameNum) return;
            lastRefreshFrame = world.frameNum;

            CollectDroppedItems();
            for (int i = chases.Count - 1; i >= 0; i--)
            {
                if (!droppedItems.Contains(chases[i].item)) chases.RemoveAt(i);
            }
            foreach (FieldItem item in droppedItems)
            {
                // Still flying from the drop
                if (!item.zComponent.HasLanded()) continue;

                Chase? chase = FindChase(item);
                // Where it lies now, again if it was nudged since
                if (chase == null || chase.landedPos != item.pos)
                {
                    if (!TryGetPickupSpot(item, out GridCoords pickupCoords, out NavMeshNode? node))
                    {
                        if (chase != null) chases.Remove(chase);
                        continue;
                    }
                    if (chase == null)
                    {
                        chase = new Chase { item = item, targetChasers = Random.Shared.Next(MinChasers, MaxChasers + 1) };
                        chases.Add(chase);
                    }
                    chase.landedPos = item.pos;
                    chase.pickupCoords = pickupCoords;
                    chase.node = node!;
                }

                for (int i = chase.chasers.Count - 1; i >= 0; i--)
                {
                    Character c = chase.chasers[i];
                    if (!c.IsAlive() || c.isDestroyed || !Wants(c, item)) chase.chasers.RemoveAt(i);
                }
                if (chase.chasers.Count < chase.targetChasers && world.frameNum - chase.lastRefillFrame >= RefillFrames)
                {
                    chase.lastRefillFrame = world.frameNum;
                    Refill(chase);
                }
            }
        }

        Chase? FindChase(FieldItem item)
        {
            foreach (Chase chase in chases)
            {
                if (chase.item == item) return chase;
            }
            return null;
        }

        void CollectDroppedItems()
        {
            droppedItems.Clear();
            MasterSwordTracker masterSwordTracker = world.masterSwordTracker;
            if (!world.IsMasterSwordRandomized() && masterSwordTracker.fieldItem is FieldItem { isDestroyed: false } sword && sword.inventoryItem == masterSwordTracker.item)
            {
                droppedItems.Add(sword);
            }
            foreach (FieldItem triforce in world.triforceTracker.GetFieldItems())
            {
                if (!triforce.isDestroyed && triforce.inventoryItem.foundOnMap) droppedItems.Add(triforce);
            }
        }

        // Weighted by how far inside its range each candidate is, so closer bots are more likely but not certain
        void Refill(Chase chase)
        {
            candidates.Clear();
            FdPoint itemPos = chase.item.section.GetMainSectionPos(chase.item.pos);
            foreach (Character character in world.characters)
            {
                if (!character.IsBotOrTakeover() || !character.IsAlive() || character.isDestroyed || chase.quitters.Contains(character)) continue;
                if (IsChasingAny(character) || !Wants(character, chase.item)) continue;

                int range = character.bot.isSmart ? SmartChaseRange : DumbChaseRange;
                int distance = character.GetOverworldPos().DistanceTo(itemPos).intVal;
                if (distance <= range) candidates.Add((character, range - distance + 1));
            }

            while (chase.chasers.Count < chase.targetChasers && candidates.Count > 0)
            {
                int totalWeight = 0;
                foreach ((_, int weight) in candidates) totalWeight += weight;
                int roll = Random.Shared.Next(totalWeight);
                int pick = 0;
                while (roll >= candidates[pick].weight)
                {
                    roll -= candidates[pick].weight;
                    pick++;
                }

                Character chaser = candidates[pick].character;
                candidates.RemoveAt(pick);
                chase.chasers.Add(chaser);
                chaser.bot.BotLog($"Picked to go for the dropped {chase.item.inventoryItem.itemType} at {BotItemTargeter.DescribePickup(chase.item)} in {chase.item.section.name}");
            }
        }

        bool IsChasingAny(Character character)
        {
            foreach (Chase chase in chases)
            {
                if (chase.chasers.Contains(character)) return true;
            }
            return false;
        }

        static bool Wants(Character character, FieldItem item)
        {
            // Squad followers get pulled back to their lead on the way (MoveToSquadLeadBN comes first), so one would hold a slot without getting there
            if (GetMasterSwordBNEligibility.IsSquadFollower(character)) return false;
            Bot bot = character.bot;
            return !bot.unpickupableFieldItems.Contains(item) && bot.inventoryManager.CanCollect(item.inventoryItem) && !bot.inventoryManager.IsRedundant(item.inventoryItem);
        }

        // Like World.InitPlacedFieldItems, but for wherever it landed
        bool TryGetPickupSpot(FieldItem item, out GridCoords pickupCoords, out NavMeshNode? node)
        {
            node = null;
            pickupCoords = default;
            TilePathfinder pathfinder = new(World.IsDefaultTilePathable, null, null);
            FdPoint renderPos = item.GetRenderPos();
            GridCoords itemTile = new(renderPos.y.intVal / 8, renderPos.x.intVal / 8);
            if (BotItemTargeter.GetWalkableFootprintOver(pathfinder, item.section.baseLayer.tileGrid, itemTile) is not GridCoords coords) return false;

            pickupCoords = coords;
            node = item.section.baseLayer.FindClosestNode(pathfinder, coords, Bot.FindClosestNodeToCharacterMaxVisitedTiles);
            return node != null;
        }
    }
}
