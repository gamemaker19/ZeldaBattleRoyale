using Shared;

namespace Royale2D
{
    // Opened by the big map key. Local UI only: it takes the local player's gameplay inputs away while open, but never touches the simulation
    public class FullscreenMap : BigMinimapScreen
    {
        const float CursorSpeedMinimapPx = 1.5f;
        // How close the cursor has to be to one of your markers to remove it instead of placing one
        const float RemoveRadiusMinimapPx = 6;
        const string ExitText = $"Press {Control.Menu} or {Control.BigMap} to exit full screen map";
        const string ControlsText = $"{Control.Action}: Place/remove marker, {ZoomText}";

        public bool isOpen;
        // Overworld (main section) pixel coords
        Point cursorPos;
        readonly NoAllocList<MinimapMarker> playerMarkers = new();

        public FullscreenMap(World world, Storm storm) : base(world, storm, world.minimapSpriteData, "fullscreen_map")
        {
        }

        // Where this can't open (i.e. free look, match over), the map key still toggles the regular minimap
        public void UpdateInput(bool canToggleMinimap, bool canOpen)
        {
            if (!canOpen) isOpen = false;
            if (Menu.current != null) return;
            if (!canOpen)
            {
                if (canToggleMinimap && Game.input.IsPressed(Control.Map)) world.hud.ToggleMap();
                return;
            }

            if (isOpen)
            {
                // The menu key also closes it, from World since that key is handled there
                if (Game.input.IsPressed(Control.BigMap)) Close();
                else UpdateCursorAndMarkers();
                return;
            }

            if (Game.input.IsPressed(Control.BigMap)) Open();
            else if (Game.input.IsPressed(Control.Map)) world.hud.ToggleMap();
        }

        public void Open()
        {
            isOpen = true;
            cursorPos = world.specCharacter.GetOverworldPos().ToFloatPoint();
            Game.PlaySound("map");
        }

        public void Close()
        {
            isOpen = false;
            Game.PlaySound("map");
        }

        void UpdateCursorAndMarkers()
        {
            float speed = CursorSpeedMinimapPx * minimap.mapPxPerMinimapPx;
            if (Game.input.IsHeld(ZoomControl)) speed = MathF.Min(speed, ZoomedCursorSpeedPx);
            float dx = 0;
            float dy = 0;
            if (Game.input.IsHeld(Control.Left)) dx -= speed;
            if (Game.input.IsHeld(Control.Right)) dx += speed;
            if (Game.input.IsHeld(Control.Up)) dy -= speed;
            if (Game.input.IsHeld(Control.Down)) dy += speed;
            cursorPos = new Point(
                Math.Clamp(cursorPos.x + dx, 0, world.mainSection.pixelWidth - 1),
                Math.Clamp(cursorPos.y + dy, 0, world.mainSection.pixelHeight - 1));

            if (Game.input.IsPressed(Control.Action))
            {
                if (world.mapMarkers.TryGetOwnMarkerNear(cursorPos, RemoveRadiusMinimapPx * minimap.mapPxPerMinimapPx, out MapMarker marker))
                {
                    world.mapMarkers.RemoveOwnMarker(marker);
                }
                else
                {
                    world.mapMarkers.PlaceOwnMarker(cursorPos);
                }
            }
        }

        public void Render(Drawer drawer)
        {
            world.RenderMinimap(drawer);

            using var playerMarkersContext = playerMarkers.Use();
            List<MinimapMarker> markers = playerMarkersContext.list;
            world.hud.UpdateMinimapPlayerMarkers(markers);
            minimap.Render(drawer, Game.ClassicOffsetX, 0, "map_player", markers, drawTrackedItems: true);

            Point cursorMinimapPos = GetScreenPos(cursorPos);
            Assets.GetSprite("map_cursor").Render(drawer, MathF.Round(cursorMinimapPos.x), MathF.Round(cursorMinimapPos.y), 0);
            RenderTilePreviewIfHeld(drawer, cursorPos, ZoomControl);

            drawer.DrawText(Game.input.GetInputText(ExitText), Game.HalfScreenW, 0, AlignX.Center, fontType: FontType.Small);
            drawer.DrawText(Game.input.GetInputText(ControlsText), Game.HalfScreenW, Game.ScreenH, AlignX.Center, AlignY.Bottom, fontType: FontType.Small);
        }
    }
}
