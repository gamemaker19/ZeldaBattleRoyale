using Shared;

namespace Royale2D
{
    public class EntranceSystem
    {
        public const string MasterSwordProperty = "masterSword";
        public const string CenterExitProperty = "centerExit";

        public List<Entrance> entrances = new();
        public Dictionary<string, List<Entrance>> sectionNameToEntrances = new();
        readonly NoAllocList<Collider> wallColliders = new();

        public EntranceSystem(List<MapSectionModel> mapSections)
        {
            foreach (MapSectionModel section in mapSections)
            {
                sectionNameToEntrances[section.name] = new();
            }

            foreach (MapSectionModel section in mapSections)
            {
                foreach (InstanceModel instance in section.instances)
                {
                    Entrance? entrance = CreateEntrance(instance, section.name);
                    if (entrance != null)
                    {
                        entrances.Add(entrance);
                        sectionNameToEntrances[section.name].Add(entrance);
                    }
                }
            }

            // Link the entrances
            for (int i = 0; i < entrances.Count; i++)
            {
                for (int j = i + 1; j < entrances.Count; j++)
                {
                    Entrance myEntrance = entrances[i];
                    Entrance otherEntrance = entrances[j];
                    
                    if (myEntrance.entranceId == otherEntrance.entranceId)
                    {
                        if (myEntrance.sectionName == otherEntrance.sectionName)
                        {
                            throw new Exception("Duplicate entrance id " + myEntrance.entranceId + " found in map section " + myEntrance.sectionName);
                        }
                        else if (myEntrance.linkedEntrance != null || otherEntrance.linkedEntrance != null)
                        {
                            throw new Exception("First check for entrances jutting into other map sections. Entrance id " + myEntrance.entranceId + " used more than twice. Last use found in " + myEntrance.sectionName + ", position " + myEntrance.pos.x + "," + myEntrance.pos.y);
                        }
                        else
                        {
                            myEntrance.linkedEntrance = otherEntrance;
                            otherEntrance.linkedEntrance = myEntrance;
                        }
                    }
                }
            }

            foreach (Entrance entrance in entrances)
            {
                // if (entrance.linkedEntrance == null) throw new Exception("Entrance id " + entrance.entranceId + " in " + entrance.sectionName + " does not have a matching pair");
            }
        }

        public Entrance? CreateEntrance(InstanceModel instance, string sectionName)
        {
            int x = instance.pos.x;
            int y = instance.pos.y;

            IntPoint createPos = new IntPoint(x, y);

            if (instance.instanceType == InstanceType.Entrance)
            {
                Direction dir = Direction.Down;
                string dirStr = instance.entranceData!.direction;
                if (dirStr == "up") dir = Direction.Up;
                if (dirStr == "down") dir = Direction.Down;
                if (dirStr == "left") dir = Direction.Left;
                if (dirStr == "right") dir = Direction.Right;

                int width = 16;
                if (instance.entranceData.width.IsSet()) width = int.Parse(instance.entranceData!.width);

                int height = 16;
                if (instance.entranceData.height.IsSet()) height = int.Parse(instance.entranceData!.height);

                Entrance entrance = new Entrance(instance.name, sectionName, createPos, dir, dirStr == "fall", dirStr == "land", width, height);
                string[] properties = (instance.properties ?? "").Split([',', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                entrance.leadsToMasterSword = properties.Contains(MasterSwordProperty);
                entrance.centerExit = properties.Contains(CenterExitProperty);
                if (instance.entranceData.indoorMappingRect != null)
                {
                    entrance.indoorMappingRect = new GridRect(instance.entranceData.indoorMappingRect.Value);
                }
                return entrance;
            }

            return null;
        }

        public Entrance GetEntranceBySectionAndId(string sectionName, string entranceId)
        {
            foreach (Entrance entrance in entrances)
            {
                if (entrance.sectionName == sectionName && entrance.entranceId == entranceId)
                {
                    return entrance;
                }
            }
            throw new Exception("Entrance not found: " + sectionName + " " + entranceId);
        }

        public Entrance? GetCollidingEntrance(Character character) => GetCollidingEntrance(character.colliderComponent);

        public Entrance? GetCollidingEntrance(ColliderComponent colliderComponent)
        {
            Actor actor = colliderComponent.actor;
            using var wallCollidersContext = wallColliders.Use();
            List<Collider> wallCollidersResults = wallCollidersContext.list;
            colliderComponent.GetWallColliders(wallCollidersResults);
            Collider? wallCollider = wallCollidersResults.FirstOrDefault();
            if (wallCollider != null)
            {
                IntShape colliderShape = wallCollider.GetActorWorldShape(actor);
                if (colliderShape.IsRect())
                {
                    IntRect colliderRect = colliderShape.GetRect();
                    foreach (Entrance entrance in sectionNameToEntrances[actor.section.name])
                    {
                        if (colliderRect.Overlaps(entrance.worldRect))
                        {
                            return entrance;
                        }
                    }
                }
            }
            return null;
        }

        public List<Entrance> GetEntrancePath(string startMapSection, string endMapSection)
        {
            if (!sectionNameToEntrances.ContainsKey(startMapSection))
            {
                throw new Exception("Start map section not found: " + startMapSection);
            }
            if (!sectionNameToEntrances.ContainsKey(endMapSection))
            {
                throw new Exception("End map section not found: " + endMapSection);
            }
            if (startMapSection == endMapSection)
            {
                return [];
            }

            Queue<(string sectionName, List<Entrance> path)> queue = new();
            HashSet<string> visitedSections = [startMapSection];
            queue.Enqueue((startMapSection, []));

            while (queue.Count > 0)
            {
                (string sectionName, List<Entrance> path) = queue.Dequeue();
                foreach (Entrance entrance in sectionNameToEntrances[sectionName])
                {
                    if (entrance.linkedEntrance == null)
                    {
                        continue;
                    }

                    string nextSectionName = entrance.linkedEntrance.sectionName;
                    if (!visitedSections.Add(nextSectionName))
                    {
                        continue;
                    }

                    List<Entrance> nextPath = [..path, entrance];
                    if (nextSectionName == endMapSection)
                    {
                        return nextPath;
                    }

                    queue.Enqueue((nextSectionName, nextPath));
                }
            }

            throw new Exception("No entrance path found from " + startMapSection + " to " + endMapSection);
        }
    }
}
