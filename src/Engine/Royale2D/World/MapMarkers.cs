using Color = SFML.Graphics.Color;

namespace Royale2D
{
    public readonly struct MapMarker
    {
        public readonly byte playerId;
        public readonly byte markerId;
        // Overworld (main section) pixel coords
        public readonly Point pos;
        // Only set for own markers
        public readonly int colorIndex;

        public MapMarker(byte playerId, byte markerId, Point pos, int colorIndex = 0)
        {
            this.playerId = playerId;
            this.markerId = markerId;
            this.pos = pos;
            this.colorIndex = colorIndex;
        }
    }

    // Markers placed on the full screen map, shared with allies over the network. Local UI only, never part of the simulation
    public class MapMarkers
    {
        public const int MaxMarkersPerPlayer = 3;
        // One per own marker so their nav arrows can be told apart. Kept clear of the ally green
        static readonly Color[] OwnColors = [Color.Yellow, Color.Cyan, Color.Magenta];
        static readonly Color AllyColor = Color.Green;
        // Glowing like the crystal drop landing spots, outlined in the marker's color so markers can be told apart
        const int GroundOutlineThickness = 1;
        const int GroundRadius = 7 - GroundOutlineThickness;
        const float GroundMinAlpha = 0.1f;
        const float GroundMaxAlpha = 0.3f;
        const float GroundGlowSpeed = 4;
        const float GroundOutlineAlphaScale = 3;

        readonly World world;
        // Oldest first, per player
        readonly List<MapMarker> markers = [];
        byte nextMarkerId;

        public IReadOnlyList<MapMarker> allMarkers => markers;

        Match match => world.match;

        public MapMarkers(World world)
        {
            this.world = world;
        }

        public void PlaceOwnMarker(Point pos)
        {
            if (GetMarkerCount(match.mainPlayerId) >= MaxMarkersPerPlayer)
            {
                RemoveOwnMarker(GetOldestMarker(match.mainPlayerId));
            }

            var marker = new MapMarker(match.mainPlayerId, nextMarkerId++, pos, GetFreeOwnColorIndex());
            markers.Add(marker);
            SendToAllies(marker, remove: false);
        }

        public bool IsOwn(MapMarker marker)
        {
            return marker.playerId == match.mainPlayerId;
        }

        public Color GetColor(MapMarker marker)
        {
            return IsOwn(marker) ? OwnColors[marker.colorIndex] : AllyColor;
        }

        int GetFreeOwnColorIndex()
        {
            for (int colorIndex = 0; colorIndex < OwnColors.Length; colorIndex++)
            {
                bool used = false;
                for (int i = 0; i < markers.Count; i++)
                {
                    if (IsOwn(markers[i]) && markers[i].colorIndex == colorIndex) used = true;
                }
                if (!used) return colorIndex;
            }
            return 0;
        }

        // The own marker closest to pos within maxDist overworld pixels, if any
        public bool TryGetOwnMarkerNear(Point pos, float maxDist, out MapMarker nearest)
        {
            nearest = default;
            float nearestDist = maxDist;
            bool found = false;
            for (int i = 0; i < markers.Count; i++)
            {
                if (markers[i].playerId != match.mainPlayerId) continue;
                float dist = markers[i].pos.DistanceTo(pos);
                if (dist <= nearestDist)
                {
                    nearest = markers[i];
                    nearestDist = dist;
                    found = true;
                }
            }
            return found;
        }

        public void RemoveOwnMarker(MapMarker marker)
        {
            if (RemoveMarker(marker.playerId, marker.markerId))
            {
                SendToAllies(marker, remove: true);
            }
        }

        public void OnNetworkMessage(ServerToClientMapMarkerUM message)
        {
            if (message.remove)
            {
                RemoveMarker(message.senderPlayerId, message.markerId);
                return;
            }

            // Senders remove their oldest before going over the cap, this only guards against a bad sender
            if (GetMarkerCount(message.senderPlayerId) >= MaxMarkersPerPlayer)
            {
                MapMarker oldest = GetOldestMarker(message.senderPlayerId);
                RemoveMarker(oldest.playerId, oldest.markerId);
            }
            markers.Add(new MapMarker(message.senderPlayerId, message.markerId, new Point(message.x, message.y)));
        }

        public void RemovePlayerMarkers(byte playerId)
        {
            markers.RemoveAll(marker => marker.playerId == playerId);
        }

        // Blinks every half second. Real time rather than frames, so it keeps blinking while paused and at any frame rate
        public void RenderMinimapIcons(Minimap minimap, bool useBigIcons)
        {
            if ((long)(Game.time * 2) % 2 == 1) return;
            string spriteName = useBigIcons ? "map_marker_big" : "map_marker";
            for (int i = 0; i < markers.Count; i++)
            {
                minimap.DrawSpriteOnMinimap(spriteName, markers[i].pos, GetColor(markers[i]));
            }
        }

        // A glowing upside down triangle (so it isn't mistaken for a triforce) on the ground at each marker, matching its minimap icon, own and allies'. Markers are overworld positions, so only in the main section
        public void RenderGroundMarkers(Drawer drawer, WorldSection renderedSection)
        {
            if (renderedSection != world.mainSection || markers.Count == 0) return;

            float glow = 0.5f + 0.5f * MathF.Sin((float)Game.time * GroundGlowSpeed);
            float alpha = GroundMinAlpha + (GroundMaxAlpha - GroundMinAlpha) * glow;
            ZIndex zIndex = new ZIndex(renderedSection.baseLayerIndex, ZIndex.LayerOffsetGroundFx, int.MinValue, 0);
            for (int i = 0; i < markers.Count; i++)
            {
                Color color = GetColor(markers[i]);
                Color fillColor = new(color.R, color.G, color.B, (byte)(alpha * 255));
                Color outlineColor = new(color.R, color.G, color.B, (byte)(Math.Min(1, alpha * GroundOutlineAlphaScale) * 255));
                drawer.DrawPolygon(GetGroundTrianglePoints(i, markers[i].pos), fillColor, true, zIndex, outlineColor, GroundOutlineThickness);
            }
        }

        // One reused list per marker, since the drawer reads them when the frame is drawn rather than right away
        readonly List<List<Point>> groundTrianglePoints = [];
        List<Point> GetGroundTrianglePoints(int index, Point pos)
        {
            while (groundTrianglePoints.Count <= index) groundTrianglePoints.Add([new Point(0, 0), new Point(0, 0), new Point(0, 0)]);
            List<Point> points = groundTrianglePoints[index];
            float halfWidth = GroundRadius * MathF.Sqrt(3) / 2;
            points[0] = new Point(pos.x - halfWidth, pos.y - GroundRadius / 2f);
            points[1] = new Point(pos.x + halfWidth, pos.y - GroundRadius / 2f);
            points[2] = new Point(pos.x, pos.y + GroundRadius);
            return points;
        }

        bool RemoveMarker(byte playerId, byte markerId)
        {
            for (int i = 0; i < markers.Count; i++)
            {
                if (markers[i].playerId == playerId && markers[i].markerId == markerId)
                {
                    markers.RemoveAt(i);
                    return true;
                }
            }
            return false;
        }

        int GetMarkerCount(byte playerId)
        {
            int count = 0;
            for (int i = 0; i < markers.Count; i++)
            {
                if (markers[i].playerId == playerId) count++;
            }
            return count;
        }

        MapMarker GetOldestMarker(byte playerId)
        {
            for (int i = 0; i < markers.Count; i++)
            {
                if (markers[i].playerId == playerId) return markers[i];
            }
            throw new Exception($"Player {playerId} has no map markers");
        }

        void SendToAllies(MapMarker marker, bool remove)
        {
            if (match is not OnlineMatch onlineMatch) return;
            List<byte> allyPlayerIds = match.GetAllyHumanPlayerIds();
            if (allyPlayerIds.Count == 0) return;

            var message = new ClientToServerMapMarkerUM(match.mainPlayerId, allyPlayerIds, marker.markerId, remove, (int)marker.pos.x, (int)marker.pos.y);
            UdpHelper.Send(onlineMatch.matchUdpClient.client, message);
        }
    }
}
