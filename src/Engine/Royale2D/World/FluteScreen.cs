using Shared;

namespace Royale2D
{
    // Every character has one of these
    public class FluteScreenData
    {
        public int dropI;
        public int dropJ;
        public bool isInFluteScreen;
        public int remainingTime;
        public int fluteBirdXDir = 1;
        public int zoomStepCooldown;
        public SpriteInstance fluteBirdSpriteInstance = new SpriteInstance("flute_bird") { frameSpeed = Fd.Point5 };
        // Where the character gets dropped off, set on leaving the flute screen
        public WorldSection? landingSection;
        public FdPoint landingPos;
    }

    public class FluteScreen : BigMinimapScreen
    {
        const int AutoLandTime = 30 * 60;
        // Main section px a storm-pushed cursor is kept inside the safe zone's edge
        const int StormEdgeMarginPx = 8;
        const int StormCenterLandingSearchTiles = 16;

        protected override bool allowsFluteOnlyDropTiles => true;

        public FluteScreen(World world, Storm storm) : base(world, storm, world.minimapSpriteData, "flute_screen")
        {
        }

        public void Enter(Character character)
        {
            FluteScreenData fluteScreenData = character.fluteScreenData;
            fluteScreenData.isInFluteScreen = true;
            fluteScreenData.remainingTime = AutoLandTime;
            // hideMap is local only UI state, so this doesn't affect the simulation
            if (character.IsSpecChar()) HUD.hideMap = true;
            if (!TryGetRawMapCoords(character.section, character.pos.y.intVal / 8, character.pos.x.intVal / 8, out fluteScreenData.dropI, out fluteScreenData.dropJ))
            {
                fluteScreenData.dropI = gridHeight / 2;
                fluteScreenData.dropJ = gridWidth / 2;
            }
        }

        public void Update()
        {
            for (int i = 0; i < characters.Count; i++)
            {
                Character character = characters[i];
                FluteScreenData fluteScreenData = character.fluteScreenData;

                if (!fluteScreenData.isInFluteScreen)
                {
                    continue;
                }

                fluteScreenData.fluteBirdSpriteInstance.Update();

                fluteScreenData.remainingTime--;
                // Inputs stop once the win is presented, which would leave a winner stuck here until the timer runs out and stall the win.
                // Bots don't pick a spot, so they land right away too, near the storm center if there's one to go to
                if (fluteScreenData.remainingTime <= 0 || world.gameMode.IsOver() || character.IsBotOrTakeover())
                {
                    if (character.IsBotOrTakeover() && TryGetStormCenterLandingTile(out int centerI, out int centerJ))
                    {
                        fluteScreenData.dropI = centerI;
                        fluteScreenData.dropJ = centerJ;
                    }
                    Land(character);
                    continue;
                }

                if (!TryPushCursorOutOfStorm(fluteScreenData))
                {
                    Land(character);
                    continue;
                }

                // Zoomed, it steps a tile at a time at the same average px per frame as the other zoomed cursors. A fresh press steps that
                // axis right away so quick taps always move, and restarts the step timer
                int stepX = 2;
                int stepY = 2;
                if (character.input.IsHeld(ZoomControl))
                {
                    bool pressedX = character.input.IsPressed(Control.Left) || character.input.IsPressed(Control.Right);
                    bool pressedY = character.input.IsPressed(Control.Up) || character.input.IsPressed(Control.Down);
                    bool timerStep = fluteScreenData.zoomStepCooldown <= 0;
                    stepX = pressedX || timerStep ? 1 : 0;
                    stepY = pressedY || timerStep ? 1 : 0;
                    if (pressedX || pressedY || timerStep) fluteScreenData.zoomStepCooldown = 8 / ZoomedCursorSpeedPx;
                    fluteScreenData.zoomStepCooldown--;
                }

                // Each axis is checked on its own, so the cursor can slide along the storm's edge
                int dropJ = fluteScreenData.dropJ;
                if (character.input.IsHeld(Control.Left))
                {
                    dropJ = Math.Max(dropJ - stepX, 0);
                    fluteScreenData.fluteBirdXDir = -1;
                }
                else if (character.input.IsHeld(Control.Right))
                {
                    dropJ = Math.Min(dropJ + stepX, gridWidth - 1);
                    fluteScreenData.fluteBirdXDir = 1;
                }
                if (!IsCursorInStorm(fluteScreenData.dropI, dropJ)) fluteScreenData.dropJ = dropJ;

                int dropI = fluteScreenData.dropI;
                if (character.input.IsHeld(Control.Up))
                {
                    dropI = Math.Max(dropI - stepY, 0);
                }
                else if (character.input.IsHeld(Control.Down))
                {
                    dropI = Math.Min(dropI + stepY, gridHeight - 1);
                }
                if (!IsCursorInStorm(dropI, fluteScreenData.dropJ)) fluteScreenData.dropI = dropI;

                if (character.input.IsPressed(Control.Action) && CanLand(fluteScreenData.dropI, fluteScreenData.dropJ))
                {
                    Land(character);
                }
            }
        }

        public bool TryGetStormCenterLandingTile(out int i, out int j)
        {
            i = j = 0;
            if (!world.storm.hasPathingTargetStormCenter) return false;
            FdPoint center = world.storm.GetPathingTargetStormCenter();
            if (!TryGetDroppableTileWithin(center.y.intVal / 8, center.x.intVal / 8, StormCenterLandingSearchTiles, out i, out j)) return false;
            // The closest droppable tile to a small late circle's center can be outside it
            FdPoint pos = GetCursorPos(i, j);
            Storm storm = world.storm;
            return !storm.IsPosInStorm(pos, world.mainSection) && (storm.isBattleBusPhase || !storm.IsPosOutsideNextSafeZone(pos, world.mainSection));
        }

        // Snaps a cursor the storm has reached (or that started in it) to just inside the safe zone, toward its center.
        // False if there's no safe zone left to push it into
        bool TryPushCursorOutOfStorm(FluteScreenData fluteScreenData)
        {
            if (!IsCursorInStorm(fluteScreenData.dropI, fluteScreenData.dropJ)) return true;

            StormCircle safeZone = world.storm.currentStormCircle;
            if (safeZone.radius <= StormEdgeMarginPx) return false;

            FdPoint cursorPos = GetCursorPos(fluteScreenData.dropI, fluteScreenData.dropJ);
            FdPoint pushedPos = safeZone.center + safeZone.center.DirToNormalized(cursorPos) * (safeZone.radius - StormEdgeMarginPx);
            fluteScreenData.dropJ = Math.Clamp(pushedPos.x.intVal / 8, 0, gridWidth - 1);
            fluteScreenData.dropI = Math.Clamp(pushedPos.y.intVal / 8, 0, gridHeight - 1);
            return true;
        }

        // Always false in moon pearl mode, whose storm covers everything but isn't avoided by anything
        bool IsCursorInStorm(int i, int j)
        {
            return world.storm.IsPosInStorm(GetCursorPos(i, j), world.mainSection);
        }

        static FdPoint GetCursorPos(int i, int j)
        {
            return new FdPoint(j * 8 + 4, i * 8 + 4);
        }

        // Lands at the cursor, or back where the character was picked up if the cursor isn't droppable
        void Land(Character character)
        {
            FluteScreenData fluteScreenData = character.fluteScreenData;
            fluteScreenData.isInFluteScreen = false;

            if (TryGetDroppableTile(fluteScreenData.dropI, fluteScreenData.dropJ, out int dropI, out int dropJ) &&
                TryGetLandingSectionAndGridCoords(dropI, dropJ, out WorldSection section, out int sectionI, out int sectionJ))
            {
                fluteScreenData.dropI = dropI;
                fluteScreenData.dropJ = dropJ;
                fluteScreenData.landingSection = section;
                fluteScreenData.landingPos = character.GetDropLandingPos(sectionI, sectionJ);
            }
            else
            {
                fluteScreenData.landingSection = character.section;
                fluteScreenData.landingPos = character.pos;
            }
        }

        System.Text.StringBuilder autoLandTextSb = new();
        readonly NoAllocList<MinimapMarker> playerMarkers = new();
        public void Render(Drawer drawer)
        {
            world.RenderMinimap(drawer);

            using var playerMarkersContext = playerMarkers.Use();
            List<MinimapMarker> markers = playerMarkersContext.list;
            AddPlayerMarkers(markers);
            minimap.Render(drawer, Game.ClassicOffsetX, 0, "map_player", markers, drawTrackedItems: true);

            FluteScreenData fluteScreenData = world.specCharacter.fluteScreenData;
            if (!fluteScreenData.isInFluteScreen) return;

            Point minimapPos = GetScreenPos(new Point(fluteScreenData.dropJ * 8, fluteScreenData.dropI * 8));
            float x = minimapPos.x;
            float y = minimapPos.y;

            fluteScreenData.fluteBirdSpriteInstance.Render(drawer, x, y, default, xDir: fluteScreenData.fluteBirdXDir);

            if (CanLand(fluteScreenData.dropI, fluteScreenData.dropJ))
            {
                Assets.GetSprite("map_good").Render(drawer, x + 1, y + 1, 0);
            }
            else
            {
                Assets.GetSprite("map_bad").Render(drawer, x + 1, y + 1, 0);
            }

            RenderTilePreviewIfHeld(drawer, new Point(fluteScreenData.dropJ * 8, fluteScreenData.dropI * 8), ZoomControl);

            drawer.DrawText("Select Landing Spot", Game.HalfScreenW, 0, AlignX.Center);
            int remainingSeconds = (fluteScreenData.remainingTime + 59) / 60;
            drawer.DrawText(autoLandTextSb.Clear().Append("Seconds before auto-land: ").AppendFormatted(remainingSeconds), Game.HalfScreenW, Game.ScreenH - 8, AlignX.Center, AlignY.Bottom, fontType: FontType.Small);
            drawer.DrawText(Game.input.GetInputText($"{Control.Action}: Select, {ZoomText}"), Game.HalfScreenW, Game.ScreenH, AlignX.Center, AlignY.Bottom, fontType: FontType.Small);
        }

        // Allies always, so teams can land together. Moon pearl mode shows every enemy so players can hunt each other down, same as the HUD minimap
        void AddPlayerMarkers(List<MinimapMarker> markers)
        {
            markers.Clear();
            bool showEnemies = world.AreEnemiesOnMinimap();
            if (!showEnemies && !world.match.settings.isTeams) return;

            Character specCharacter = world.specCharacter;
            // Enemies first, so allies' dots draw over them
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < characters.Count; i++)
                {
                    Character other = characters[i];
                    if (other == specCharacter || !other.IsAlive() || other.IsRespawning()) continue;

                    bool isAlly = world.match.settings.isTeams && other.alliance == specCharacter.alliance;
                    if (isAlly != (pass == 1)) continue;
                    if (!isAlly && (!showEnemies || other.IsHiddenInBush())) continue;
                    markers.Add(new MinimapMarker(other.GetOverworldPos().ToFloatPoint(), isAlly ? Colors.AllyColor : SFML.Graphics.Color.Red));
                }
            }
        }
    }
}
