using Shared;

namespace Royale2D
{
    public class NavMeshNode
    {
        public int id;
        public GridCoords coords;
        public List<NavMeshNode> neighbors = [];
        public NavMeshNodeType type;
        public string? entranceName;
        public GridCoords? chestCoords;
        public string mapSectionName;
        public WorldSection? mapSection;
        // Only meaningful for NavMeshNodeType.Chest nodes. Set by ChestBN.OnEnter/OnExit so bots
        // searching for a chest to target can skip ones another bot is already approaching.
        public Character? chestReservedBy;
        // For Fairy and BigFairy nodes, the map's fairies at that fountain. Set once on load and never changed, so pathfinding can read it
        public List<Actor> fairyActors = [];

        public NavMeshNode(NavMeshNodeModel model, WorldSection? mapSection)
        {
            id = model.id;
            coords = new GridCoords(model.coords);
            type = model.type;
            entranceName = model.type == NavMeshNodeType.Entrance ? model.entranceName : null;
            chestCoords = model.type == NavMeshNodeType.Chest && model.chestCoords != null ? new GridCoords(model.chestCoords.Value) : null;
            mapSectionName = model.mapSection!;
            this.mapSection = mapSection;
        }
    }

    public class NavMesh
    {
        // Don't change these after creation or multithreaded pathfinding could throw
        public List<NavMeshNode> nodes = [];
        public Dictionary<int, NavMeshNode> idToNode = [];
        // Fountain nodes with fairies linked, see World.InitFairyNodeActors
        public List<NavMeshNode> fairyNodes = [];
        public Dictionary<int, List<NavMeshLinkBlockingTileClumpModel>> blockingTileClumpsByLink = [];
        public Dictionary<int, List<GridCoords>> tilePathsByLink = [];

        public NavMesh()
        {
        }

        // Length of a node path in pixels, not counting the hops between sections or whirlpool jumps
        public static int GetPathPixels(List<NavMeshNode> path)
        {
            int pixels = 0;
            for (int i = 1; i < path.Count; i++)
            {
                if (path[i].mapSection == path[i - 1].mapSection && !NavMeshNodeTypes.IsWhirlpoolJump(path[i - 1].type, path[i].type))
                {
                    pixels += path[i].coords.ToNavMeshNodeFdPoint().DistanceTo(path[i - 1].coords.ToNavMeshNodeFdPoint()).intVal;
                }
            }
            return pixels;
        }

        public NavMesh(NavMeshModel model, IEnumerable<WorldSection> sections)
        {
            blockingTileClumpsByLink = model.blockingTileClumpsByLink ?? [];
            if (model.tilePathsByLink != null)
            {
                foreach ((int linkKey, List<Shared.GridCoords> tilePath) in model.tilePathsByLink)
                {
                    tilePathsByLink[linkKey] = tilePath.ConvertAll(coords => new GridCoords(coords));
                }
            }
            Dictionary<string, WorldSection> sectionNameToSection = sections.ToDictionary(section => section.name);

            foreach (NavMeshNodeModel nodeModel in model.nodes)
            {
                if (idToNode.ContainsKey(nodeModel.id))
                {
                    throw new Exception($"Nav mesh has duplicate node id {nodeModel.id}.");
                }

                if (!nodeModel.mapSection.IsSet())
                {
                    throw new Exception($"Nav mesh node {nodeModel.id} is missing a map section.");
                }

                if (!sectionNameToSection.TryGetValue(nodeModel.mapSection, out WorldSection? section))
                {
                    throw new Exception($"Nav mesh node {nodeModel.id} references unknown map section \"{nodeModel.mapSection}\".");
                }

                NavMeshNode node = new(nodeModel, section);
                idToNode.Add(node.id, node);
                nodes.Add(node);
            }

            foreach (NavMeshNodeModel nodeModel in model.nodes)
            {
                NavMeshNode node = idToNode[nodeModel.id];
                foreach (int neighborId in nodeModel.neighbors)
                {
                    if (!idToNode.TryGetValue(neighborId, out NavMeshNode? neighbor))
                    {
                        throw new Exception($"Nav mesh node {nodeModel.id} references unknown neighbor node {neighborId}.");
                    }

                    node.neighbors.Add(neighbor);
                }
            }
        }

        public bool TryGetTilePath(NavMeshNode from, NavMeshNode to, out List<GridCoords>? tilePath)
        {
            return tilePathsByLink.TryGetValue(NavMeshModel.GetLinkKey(from.id, to.id), out tilePath) && tilePath.Count > 0;
        }

        public static NavMesh FromWorkspace(MapWorkspace workspace, IEnumerable<WorldSection> sections)
        {
            if (!ExportedFile.Exists(workspace.navMeshFilePath))
            {
                return new NavMesh();
            }

            NavMeshModel model = ExportedFile.DeserializeJson<NavMeshModel>(workspace.navMeshFilePath);
            return new NavMesh(model, sections);
        }
    }

}
