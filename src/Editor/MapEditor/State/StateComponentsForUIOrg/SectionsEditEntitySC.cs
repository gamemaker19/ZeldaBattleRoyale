using Editor;
using Shared;
using System.Drawing;
using System.Windows.Input;

namespace MapEditor;

// Contains state component code related to the "Edit Entities" editor mode.
// This mode is used for CRUD on non-tile "entities" (instances, zones, etc).
// Stuff here will NOT be applicable to the scratch canvas.
public partial class SectionsSC
{
    const float NavMeshNodeRadius = 6;
    const float NavMeshNodeAnchorRadius = 3;
    static Instance? lastCopiedInstance;
    public Zone? selectedZone => selectedMapSection.selectedZone;
    public Instance? selectedInstance => selectedMapSection.selectedInstance;

    public void AddEditEntityModeHotkeys(HotkeyManager hotkeyManager)
    {
        hotkeyManager.AddHotkeys([
            new HotkeyConfig(Key.A, ToggleAddInstanceMode),
            new HotkeyConfig(Key.S, AddZoneFromSelectionCommit),
            new HotkeyConfig(Key.D, DeleteSelectionCommit),
            new HotkeyConfig(Key.W, AddNavMeshNodeFromSelectionCommit),
            new HotkeyConfig(Key.E, DeleteSelectedNavMeshNodesCommit),
            new HotkeyConfig(Key.C, ConnectSelectedNavMeshNodesCommit),
            new HotkeyConfig(Key.X, DisconnectSelectedNavMeshNodesCommit),
            new HotkeyConfig(Key.V, ConnectSelectedNavMeshNodesOneWayCommit),
            new HotkeyConfig(Key.M, ToggleSnapToNavMeshNodes),
            new HotkeyConfig(Key.Escape, () => canvas.ChangeToDefaultTool()),
            new HotkeyConfig(Key.C, HotkeyModifier.Control, () => CopyInstance(false)),
            new HotkeyConfig(Key.X, HotkeyModifier.Control, () => CopyInstance(true)),
            new HotkeyConfig(Key.V, HotkeyModifier.Control, () => PasteInstance()),
        ], MapEditorMode.EditEntity);
    }

    public void ToggleSnapToNavMeshNodes()
    {
        state.snapToNavMeshNodes = !state.snapToNavMeshNodes;
        Prompt.ShowMessage($"Snap to nav mesh nodes toggled {(state.snapToNavMeshNodes ? "on" : "off")}.");
    }

    public void AddNavMeshNodeFromSelectionCommit()
    {
        if (isScratch || selectedTileCoords.Count != 1) return;

        MapSection mapSection = selectedMapSection;
        GridCoords coords = selectedTileCoords[0];
        if (mapSection.navMesh.HasNodeAt(coords)) return;

        DirtyRedraw(() =>
        {
            NavMesh before = mapSection.navMesh.Clone();

            mapSection.navMesh.AddNode(coords);
            state.showNavMesh = true;
            RefreshSelectedNavMeshDisplay();

            NavMesh after = mapSection.navMesh.Clone();
            undoManager?.AddUndoNode(
                () => mapSection.navMesh.ReplaceFrom(before),
                () => mapSection.navMesh.ReplaceFrom(after),
                null);
        });
    }

    public void DeleteSelectedNavMeshNodesCommit()
    {
        if (isScratch || selectedTileCoords.Count == 0) return;

        HashSet<GridCoords> coordsToRemove = new(selectedTileCoords);
        MapSection mapSection = selectedMapSection;
        if (!mapSection.navMesh.nodes.Any(node => coordsToRemove.Contains(node.coords))) return;

        DirtyRedraw(() =>
        {
            NavMesh before = mapSection.navMesh.Clone();

            mapSection.navMesh.RemoveNodesAt(coordsToRemove);
            RefreshSelectedNavMeshDisplay();

            NavMesh after = mapSection.navMesh.Clone();
            undoManager?.AddUndoNode(
                () => mapSection.navMesh.ReplaceFrom(before),
                () => mapSection.navMesh.ReplaceFrom(after),
                null);
        });
    }

    // Only manual nodes, since autogen ones get regenerated and would snap back
    public NavMeshNode? GetDraggableNavMeshNodeAtMouse()
    {
        if (isScratch || state.selectedMode != MapEditorMode.EditEntity || !state.showNavMesh) return null;

        NavMeshNode? closestNode = null;
        float closestDistSq = NavMeshNodeRadius * NavMeshNodeRadius;
        foreach (NavMeshNode node in selectedMapSection.navMesh.nodes)
        {
            (float x, float y) = GetNavMeshNodeCenter(node.coords);
            float dx = mouseXInt - x;
            float dy = mouseYInt - y;
            float distSq = (dx * dx) + (dy * dy);
            if (distSq <= closestDistSq)
            {
                closestNode = node;
                closestDistSq = distSq;
            }
        }

        return closestNode;
    }

    public bool CanMoveNavMeshNodeTo(NavMeshNode node, GridCoords newCoords)
    {
        return !node.coords.Equals(newCoords) && InBounds(newCoords) && !selectedMapSection.navMesh.HasNodeAt(newCoords);
    }

    public void MoveNavMeshNodeCommit(NavMeshNode node, GridCoords newCoords)
    {
        if (isScratch || !CanMoveNavMeshNodeTo(node, newCoords)) return;

        MapSection mapSection = selectedMapSection;
        DirtyRedraw(() =>
        {
            NavMesh before = mapSection.navMesh.Clone();

            mapSection.navMesh.MoveNode(node, newCoords);
            selectedTileCoords.Replace([newCoords]);
            RefreshSelectedNavMeshDisplay();

            NavMesh after = mapSection.navMesh.Clone();
            undoManager?.AddUndoNode(
                () => mapSection.navMesh.ReplaceFrom(before),
                () => mapSection.navMesh.ReplaceFrom(after),
                null);
        });
    }

    public void DrawNavMeshNodeDragPreview(Drawer drawer, NavMeshNode node, GridCoords targetCoords)
    {
        float thickness = 2.0f / zoom;
        Color color = CanMoveNavMeshNodeTo(node, targetCoords) ? GetNavMeshNodeColor(node) : Color.Red;
        color = Color.FromArgb(160, color);

        (float anchorX, float anchorY) = GetNavMeshNodeAnchor(targetCoords);
        foreach (NavMeshNode otherNode in selectedMapSection.navMesh.AllNodes)
        {
            if (otherNode == node || (!node.neighbors.Contains(otherNode) && !otherNode.neighbors.Contains(node))) continue;

            (float otherX, float otherY) = GetNavMeshNodeAnchor(otherNode.coords);
            drawer.DrawLine(anchorX, anchorY, otherX, otherY, color, thickness);
        }

        (float x, float y) = GetNavMeshNodeCenter(targetCoords);
        drawer.DrawCircle(x, y, NavMeshNodeRadius, null, color, thickness);
        drawer.DrawCircle(anchorX, anchorY, NavMeshNodeAnchorRadius, color);
    }

    public void ConnectSelectedNavMeshNodesCommit()
    {
        ChangeSelectedNavMeshNodeConnectionCommit(true);
    }

    public void DisconnectSelectedNavMeshNodesCommit()
    {
        ChangeSelectedNavMeshNodeConnectionCommit(false);
    }

    public void ConnectSelectedNavMeshNodesOneWayCommit()
    {
        if (isScratch || selectedTileCoords.Count != 2) return;

        MapSection mapSection = selectedMapSection;
        List<NavMeshNode> selectedNodes = GetSelectedNavMeshNodesInSelectionOrder(mapSection);
        if (selectedNodes.Count != 2) return;

        bool willChange = !selectedNodes[0].neighbors.Contains(selectedNodes[1]);
        if (!willChange) return;

        DirtyRedraw(() =>
        {
            NavMesh before = mapSection.navMesh.Clone();

            mapSection.navMesh.ConnectOneWay(selectedNodes[0], selectedNodes[1]);
            RefreshSelectedNavMeshDisplay();

            NavMesh after = mapSection.navMesh.Clone();
            undoManager?.AddUndoNode(
                () => mapSection.navMesh.ReplaceFrom(before),
                () => mapSection.navMesh.ReplaceFrom(after),
                null);
        });
    }

    private void ChangeSelectedNavMeshNodeConnectionCommit(bool connect)
    {
        if (isScratch || selectedTileCoords.Count == 0) return;

        MapSection mapSection = selectedMapSection;
        List<NavMeshNode> selectedNodes = mapSection.navMesh.GetNodesAt(new HashSet<GridCoords>(selectedTileCoords));
        if (selectedNodes.Count != 2) return;
        if (connect && IsDefaultToAutogenConnection(selectedNodes[0], selectedNodes[1])) return;

        bool willChange = connect
            ? !selectedNodes[0].neighbors.Contains(selectedNodes[1]) || !selectedNodes[1].neighbors.Contains(selectedNodes[0])
            : selectedNodes[0].neighbors.Contains(selectedNodes[1]) || selectedNodes[1].neighbors.Contains(selectedNodes[0]);
        if (!willChange) return;

        DirtyRedraw(() =>
        {
            NavMesh before = mapSection.navMesh.Clone();

            if (connect)
            {
                mapSection.navMesh.Connect(selectedNodes[0], selectedNodes[1]);
            }
            else
            {
                mapSection.navMesh.Disconnect(selectedNodes[0], selectedNodes[1]);
            }
            RefreshSelectedNavMeshDisplay();

            NavMesh after = mapSection.navMesh.Clone();
            undoManager?.AddUndoNode(
                () => mapSection.navMesh.ReplaceFrom(before),
                () => mapSection.navMesh.ReplaceFrom(after),
                null);
        });
    }

    private List<NavMeshNode> GetSelectedNavMeshNodesInSelectionOrder(MapSection mapSection)
    {
        List<NavMeshNode> selectedNodes = [];
        foreach (GridCoords selectedTileCoord in selectedTileCoords)
        {
            selectedNodes.AddRange(mapSection.navMesh.AllNodes.Where(node => node.coords.Equals(selectedTileCoord)));
        }

        return selectedNodes;
    }

    public void RefreshSelectedNavMeshDisplay()
    {
        QueueOnPropertyChanged(nameof(showSelectedNavMeshNodeProperties));
        QueueOnPropertyChanged(nameof(selectedNavMeshNodePropertiesText));
        QueueOnPropertyChanged(nameof(showSelectedNavMeshConnectionData));
        QueueOnPropertyChanged(nameof(selectedNavMeshConnectionDataText));
    }

    public bool showSelectedNavMeshNodeProperties => GetSelectedNavMeshNodesForDisplay().Count == 1;
    public string selectedNavMeshNodePropertiesText
    {
        get
        {
            List<NavMeshNode> selectedNodes = GetSelectedNavMeshNodesForDisplay();
            if (selectedNodes.Count != 1) return "";

            NavMeshNode node = selectedNodes[0];
            return
                $"Id: {GetNavMeshNodeId(node)}\n" +
                $"Type: {node.type}\n" +
                $"Coords: {FormatGridCoords(node.coords)}\n" +
                $"Map Section: {selectedMapSection.name}\n" +
                $"Entrance: {node.entranceName ?? ""}\n" +
                $"Chest Coords: {FormatNullableGridCoords(node.chestCoords)}\n" +
                $"Outgoing Links: {node.neighbors.Count}\n" +
                $"Incoming Links: {GetIncomingNavMeshLinkCount(node)}";
        }
    }

    public bool showSelectedNavMeshConnectionData
    {
        get
        {
            List<NavMeshNode> selectedNodes = GetSelectedNavMeshNodesForDisplay();
            return selectedNodes.Count == 2 && HasNavMeshConnection(selectedNodes[0], selectedNodes[1]);
        }
    }

    public string selectedNavMeshConnectionDataText
    {
        get
        {
            List<NavMeshNode> selectedNodes = GetSelectedNavMeshNodesForDisplay();
            if (selectedNodes.Count != 2) return "";

            NavMeshNode fromNode = selectedNodes[0];
            NavMeshNode toNode = selectedNodes[1];
            bool forward = fromNode.neighbors.Contains(toNode);
            bool reverse = toNode.neighbors.Contains(fromNode);
            if (!forward && !reverse) return "";

            string blockingTileClumpsText = GetConnectionBlockingTileClumpsText(fromNode, toNode, forward, reverse);
            return
                $"From Id: {GetNavMeshNodeId(fromNode)}\n" +
                $"From Coords: {FormatGridCoords(fromNode.coords)}\n" +
                $"To Id: {GetNavMeshNodeId(toNode)}\n" +
                $"To Coords: {FormatGridCoords(toNode.coords)}\n" +
                $"Forward Link: {FormatBool(forward)}\n" +
                $"Reverse Link: {FormatBool(reverse)}\n" +
                $"Direction: {GetConnectionDirectionText(forward, reverse)}" +
                blockingTileClumpsText;
        }
    }

    private List<NavMeshNode> GetSelectedNavMeshNodesForDisplay()
    {
        if (isScratch || state.selectedMode != MapEditorMode.EditEntity) return [];

        return GetSelectedNavMeshNodesInSelectionOrder(selectedMapSection);
    }

    private bool HasNavMeshConnection(NavMeshNode node1, NavMeshNode node2)
    {
        return node1.neighbors.Contains(node2) || node2.neighbors.Contains(node1);
    }

    private int GetNavMeshNodeId(NavMeshNode targetNode)
    {
        int id = 0;
        foreach (NavMeshNode node in selectedMapSection.navMesh.AllNodes)
        {
            if (ReferenceEquals(node, targetNode)) return id;

            id++;
        }

        return -1;
    }

    private int GetIncomingNavMeshLinkCount(NavMeshNode targetNode)
    {
        int count = 0;
        foreach (NavMeshNode node in selectedMapSection.navMesh.AllNodes)
        {
            if (node.neighbors.Contains(targetNode))
            {
                count++;
            }
        }

        return count;
    }

    private string GetConnectionBlockingTileClumpsText(NavMeshNode fromNode, NavMeshNode toNode, bool forward, bool reverse)
    {
        string text = "";
        if (forward)
        {
            text += FormatConnectionBlockingTileClumps("\nForward Blocking Clumps", fromNode, toNode);
        }
        if (reverse)
        {
            text += FormatConnectionBlockingTileClumps("\nReverse Blocking Clumps", toNode, fromNode);
        }

        return text;
    }

    private string FormatConnectionBlockingTileClumps(string label, NavMeshNode startNode, NavMeshNode endNode)
    {
        int startNodeId = GetNavMeshNodeId(startNode);
        int endNodeId = GetNavMeshNodeId(endNode);
        int linkKey = NavMeshModel.GetLinkKey(startNodeId, endNodeId);
        if (!selectedMapSection.navMesh.blockingTileClumpsByLink.TryGetValue(linkKey, out List<NavMeshLinkBlockingTileClumpModel>? blockingTileClumps)
            || blockingTileClumps.Count == 0)
        {
            return "";
        }

        return label + ": " + string.Join("; ", blockingTileClumps.Select(FormatBlockingTileClump));
    }

    private static string FormatBlockingTileClump(NavMeshLinkBlockingTileClumpModel blockingTileClump)
    {
        return $"{blockingTileClump.tileClumpName} at {FormatGridCoords(blockingTileClump.topLeftCoords)}";
    }

    private static string FormatGridCoords(GridCoords coords)
    {
        return $"i:{coords.i}, j:{coords.j}";
    }

    private static string FormatNullableGridCoords(GridCoords? coords)
    {
        return coords == null ? "" : FormatGridCoords(coords.Value);
    }

    private static string FormatBool(bool value)
    {
        return value ? "Yes" : "No";
    }

    private static string GetConnectionDirectionText(bool forward, bool reverse)
    {
        if (forward && reverse) return "Two-way";
        if (forward) return "Selected order";
        return "Reverse selected order";
    }

    private static bool IsDefaultToAutogenConnection(NavMeshNode node1, NavMeshNode node2)
    {
        return node1.type == NavMeshNodeType.Default ^ node2.type == NavMeshNodeType.Default;
    }

    public void PlaceInstanceCommit(int placeX, int placeY)
    {
        DirtyRedraw(() =>
        {
            EntranceData? entranceData = null;
            if (state.selectedInstanceType == InstanceTypes.Entrance.name)
            {
                string defaultDir = EntranceData.Down;
                if (!string.IsNullOrEmpty(selectedMapSection.defaultEntranceDir))
                {
                    defaultDir = selectedMapSection.defaultEntranceDir;
                }
                else if (State.ShouldEntrancesFaceUp(selectedMapSection.entrances.Count + 1))
                {
                    defaultDir = EntranceData.Up;
                }
                entranceData = new EntranceData(defaultDir, "", "");
            }

            var instance = Instance.New(context, state.selectedInstanceType, "", new MyPoint(placeX, placeY), state.selectedInstanceType, entranceData);
            selectedMapSection.instances.Add(instance);
            selectedMapSection.selectedInstance = instance;
            state.showEntities = true;
        });
    }

    public void ToggleAddInstanceMode()
    {
        if (canvas.tool is not PlaceInstanceTool)
        {
            ChangeTool(new PlaceInstanceTool(DrawPreviewInstance()));
        }
    }

    public void AddZoneFromSelectionCommit()
    {
        if (!state.canAddZoneToSelection) return;

        DirtyRedraw(() =>
        {
            (int minI, int maxI, int minJ, int maxJ) = GetMinMaxSelectionIJs();

            var zoneRect = new GridRect(minI, minJ, maxI, maxJ);
            string zoneName = state.selectedCreateZoneType.ToString();

            var zone = Zone.New(context, zoneName, state.selectedCreateZoneType, zoneRect, TS);
            selectedMapSection.zones.Add(zone);
            selectedMapSection.selectedZone = zone;
            selectedTileCoords.Clear();
            state.showEntities = true;
        });
    }

    private int GetNextId(List<int> ids)
    {
        ids = ids.Distinct().ToList();
        ids.Sort();
        for (int i = 0; i < ids.Count - 1; i++)
        {
            if (ids[i] + 1 != ids[i + 1])
            {
                return ids[i] + 1;
            }
        }
        if (ids.Count > 0) return ids[ids.Count - 1] + 1;
        return 1;
    }

    public void SetIndoorMappingFromSelectionCommit()
    {
        if (selectedInstance is not Entrance entrance) return;
        if (selectedTileCoords.Count == 0)
        {
            Prompt.ShowError("Select the cells to map first.");
            return;
        }

        DirtyRedraw(() =>
        {
            (int minI, int maxI, int minJ, int maxJ) = GetMinMaxSelectionIJs();
            entrance.indoorMappingRect = new GridRectSC(context, minI, minJ, maxI, maxJ);
            selectedTileCoords.Clear();
        });
    }

    public void ClearIndoorMappingCommit()
    {
        if (selectedInstance is not Entrance entrance) return;
        DirtyRedraw(() => entrance.indoorMappingRect = null);
    }

    public bool MoveSelectedEntityCommit(int incX, int incY)
    {
        if (selectedZone == null && selectedInstance == null)
        {
            return false;
        }

        DirtyRedraw(() =>
        {
            if (selectedZone != null)
            {
                if (Helpers.ShiftHeld())
                {
                    selectedZone.Inc(0, 0, incX, incY);
                }
                else if (Helpers.ControlHeld())
                {
                    selectedZone.Inc(incX, incY, incX, incY);
                }
                else
                {
                    selectedZone.Inc(incX, incY, 0, 0);
                }
            }
            else if (selectedInstance != null)
            {
                if (Helpers.ShiftHeld())
                {
                    selectedInstance.pos.x += incX * (TS / 2);
                    selectedInstance.pos.y += incY * (TS / 2);
                }
                else
                {
                    selectedInstance.pos.x += incX * TS;
                    selectedInstance.pos.y += incY * TS;
                }
            }
        });

        return true;
    }

    public void CopyInstance(bool cut)
    {
        if (selectedInstance != null)
        {
            lastCopiedInstance = selectedInstance;
            if (cut)
            {
                DeleteSelectedInstanceCommit();
            }
        }
    }

    public void PasteInstance()
    {
        if (lastCopiedInstance != null)
        {
            DirtyRedraw(() =>
            {
                Instance newInstance = Instance.New(context, lastCopiedInstance.ToModel());
                if (newInstance is Entrance entrance)
                {
                    entrance.indoorMappingRect = null;
                }
                newInstance.pos.x = (mouseXInt / TS) * TS;
                newInstance.pos.y = (mouseYInt / TS) * TS;
                selectedMapSection.instances.Add(newInstance);
                selectedMapSection.selectedInstance = newInstance;
            });
        }
    }

    public void DeleteSelectionCommit()
    {
        if (selectedInstance != null)
        {
            DeleteSelectedInstanceCommit();
        }
        else if (selectedZone != null)
        {
            DeleteSelectedZoneCommit();
        }
    }

    public void DeleteSelectedInstanceCommit()
    {
        if (selectedInstance == null) return;
        DirtyRedraw(() =>
        {
            selectedMapSection.instances.Remove(selectedInstance);
            selectedMapSection.selectedInstance = null;
        });
    }

    public void DeleteSelectedZoneCommit()
    {
        if (selectedZone == null) return;
        DirtyRedraw(() =>
        {
            selectedMapSection.zones.Remove(selectedZone);
            selectedMapSection.selectedZone = null;
        });
    }

    public void SelectInstanceOrZoneCommit()
    {
        if (!state.showEntities) return;

        RedrawWithUndo(() =>
        {
            (Instance? selectedInstance, Zone? selectedZone) = GetSelections();
            if (selectedInstance != null && selectedMapSection.selectedInstance != selectedInstance)
            {
                selectedMapSection.selectedInstance = selectedInstance;
            }
            else if (selectedZone != null && selectedMapSection.selectedZone != selectedZone)
            {
                selectedMapSection.selectedZone = selectedZone;
            }
            else
            {
                selectedMapSection.selectedInstance = null;
                selectedMapSection.selectedZone = null;
            }
        });
    }

    private (Instance?, Zone?) GetSelections()
    {
        Instance? bestInstance = null;
        foreach (Instance instance in selectedMapSection.instances)
        {
            MyRect rect = instance.GetPositionalRect();
            //var dragRect = new Rect(this.dragLeftX, this.dragTopY, this.dragRightX, this.dragBotY);
            MyRect dragRect = new MyRect(mouseXInt, mouseYInt, mouseXInt + 1, mouseYInt + 1);
            if (rect.Overlaps(dragRect))
            {
                bestInstance = instance;
                break;
            }
        }

        if (bestInstance != null)
        {
            return (bestInstance, null);
        }

        int smallestArea = int.MaxValue;
        Zone? bestZone = null;
        foreach (Zone zone in selectedMapSection.zones)
        {
            MyRect rect = zone.GetRect(TS);
            //var dragRect = new Rect(this.dragLeftX, this.dragTopY, this.dragRightX, this.dragBotY);
            var dragRect = new MyRect(mouseXInt, mouseYInt, mouseXInt + 1, mouseYInt + 1);
            if (rect.Overlaps(dragRect))
            {
                int area = rect.area;
                if (area < smallestArea)
                {
                    bestZone = zone;
                    smallestArea = area;
                }
            }
        }

        return (null, bestZone);
    }

    public void DrawInstancesAndZones(Drawer drawer)
    {
        foreach (Zone zone in selectedMapSection.zones)
        {
            if (!RectInBounds(zone.GetRect(TS))) continue;
            zone.Draw(drawer, TS);
        }

        EntranceLinkData? linkData = null;

        foreach (Instance instance in selectedMapSection.instances)
        {
            // Checked apart from the entrance's own bounds since the rect can be on screen when the entrance isn't
            if (instance is Entrance entrance && entrance.GetIndoorMappingDrawRect(TS) is MyRect mappingRect && RectInBounds(mappingRect))
            {
                linkData ??= GetEntranceLinkData();
                entrance.DrawIndoorMappingRect(drawer, TS, linkData.GetLinkedSectionName(entrance.GetEntranceId(), selectedMapSection.name));
            }

            var rect = instance.GetPositionalRect();
            if (!RectInBounds(rect)) continue;
            instance.Draw(drawer);
        }

        if (selectedInstance != null)
        {
            drawer.DrawRect(selectedInstance.GetPositionalRect(), null, Color.Yellow, 2.0f / zoom);
        }

        if (selectedZone != null)
        {
            MyRect rect = selectedZone.GetRect(TS);
            MyRect rect2 = new MyRect(rect.x1 - 2, rect.y1 - 2, rect.x2 + 2, rect.y2 + 2);
            drawer.DrawRect(rect2, null, Color.FromArgb(128, 0, 255, 0), 2.0f / zoom, offX: -0.5f, offY: -0.5f);
        }
    }

    public void DrawNavMesh(Drawer drawer)
    {
        float thickness = 2.0f / zoom;
        float radius = NavMeshNodeRadius;
        float anchorRadius = NavMeshNodeAnchorRadius;
        Dictionary<NavMeshNode, int> nodeToId = [];

        List<NavMeshNode> navMeshNodes = selectedMapSection.navMesh.AllNodes.ToList();

        for (int i = 0; i < navMeshNodes.Count; i++)
        {
            nodeToId[navMeshNodes[i]] = i;
        }

        foreach (NavMeshNode node in navMeshNodes)
        {
            (float x, float y) = GetNavMeshNodeAnchor(node);
            foreach (NavMeshNode neighbor in node.neighbors)
            {
                if (!nodeToId.TryGetValue(neighbor, out int neighborId)) continue;

                (float neighborX, float neighborY) = GetNavMeshNodeAnchor(neighbor);
                bool isOneWay = !neighbor.neighbors.Contains(node);
                if (!isOneWay && nodeToId[node] > neighborId) continue;

                Color color = GetNavMeshConnectionColor(node, neighbor);
                drawer.DrawLine(x, y, neighborX, neighborY, color, thickness);
                if (isOneWay)
                {
                    DrawNavMeshArrowHead(drawer, x, y, neighborX, neighborY, color, thickness);
                }
            }
        }

        foreach (NavMeshNode node in navMeshNodes)
        {
            (float x, float y) = GetNavMeshNodeCenter(node);
            if (!RectInBounds(MyRect.CreateWH((int)(x - radius), (int)(y - radius), (int)(radius * 2), (int)(radius * 2)))) continue;

            Color color = GetNavMeshNodeColor(node);
            drawer.DrawCircle(x, y, radius, null, color, thickness);

            (float anchorX, float anchorY) = GetNavMeshNodeAnchor(node);
            drawer.DrawCircle(anchorX, anchorY, anchorRadius, color);
        }
    }

    private static Color GetNavMeshNodeColor(NavMeshNode node)
    {
        return node.type == NavMeshNodeType.Default ? Color.Yellow : Color.Orange;
    }

    private static Color GetNavMeshConnectionColor(NavMeshNode node1, NavMeshNode node2)
    {
        return node1.type == NavMeshNodeType.Default && node2.type == NavMeshNodeType.Default
            ? Color.Yellow
            : Color.Orange;
    }

    private void DrawNavMeshArrowHead(Drawer drawer, float startX, float startY, float endX, float endY, Color color, float thickness)
    {
        double angle = Math.Atan2(endY - startY, endX - startX);
        double arrowAngle = Math.PI / 6;
        float arrowLength = 10;

        DrawNavMeshArrowHeadLine(drawer, endX, endY, angle + Math.PI - arrowAngle, arrowLength, color, thickness);
        DrawNavMeshArrowHeadLine(drawer, endX, endY, angle + Math.PI + arrowAngle, arrowLength, color, thickness);
    }

    private void DrawNavMeshArrowHeadLine(Drawer drawer, float endX, float endY, double angle, float arrowLength, Color color, float thickness)
    {
        float x = endX + (float)Math.Cos(angle) * arrowLength;
        float y = endY + (float)Math.Sin(angle) * arrowLength;
        drawer.DrawLine(endX, endY, x, y, color, thickness);
    }

    private (float x, float y) GetNavMeshNodeCenter(NavMeshNode node) => GetNavMeshNodeCenter(node.coords);

    private (float x, float y) GetNavMeshNodeCenter(GridCoords coords)
    {
        return (coords.j * TS + (TS / 2.0f), coords.i * TS + (TS / 2.0f));
    }

    private (float x, float y) GetNavMeshNodeAnchor(NavMeshNode node) => GetNavMeshNodeAnchor(node.coords);

    private (float x, float y) GetNavMeshNodeAnchor(GridCoords coords)
    {
        return ((coords.j + 1) * TS, (coords.i + 1) * TS);
    }

    public Drawer DrawPreviewInstance()
    {
        Drawer iconDrawer = InstanceTypes.GetInstanceTypeObj(state.selectedInstanceType).drawer;
        var drawer = new BitmapDrawer(iconDrawer.width, iconDrawer.height);
        drawer.DrawImage(iconDrawer, 0, 0, alpha: 0.5f);
        return drawer;
    }
}
