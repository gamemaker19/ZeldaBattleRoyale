namespace Royale2D
{
    // Every character has one of these
    public class BattleBusData
    {
        public Fd dropIFd;
        public Fd dropJFd;
        public int dropI => dropIFd.intVal;
        public int dropJ => dropJFd.intVal;
        public int droppingTime;
        public bool dropped;
        // Where the character landed, null until then
        public WorldSection? dropSection;
        public FdPoint dropPos;
        public SpriteInstance fallSpriteInstance = new SpriteInstance("char_fall");
    }

    public class BattleBusScreen : BigMinimapScreen
    {
        public int remainingTime = (Debug.main?.battleBusMaxTime ?? 30) * 60;
        public bool mainPlayerDropped;
        public int immediateDropGuard;
        public LandingHeatmap landingHeatmap;

        public BattleBusScreen(World world, Storm storm) : base(world, storm, world.minimapSpriteData, "battle_bus_screen")
        {
            landingHeatmap = new LandingHeatmap(world);

            foreach (Character character in characters)
            {
                character.battleBusData.dropIFd = gridHeight / 2;
                character.battleBusData.dropJFd = gridWidth / 2;

                if (Debug.main?.skipBattleBus == true)
                {
                    character.battleBusData.dropped = true;
                }
            }
        }

        public void Update()
        {
            remainingTime--;
            if (remainingTime < 0) remainingTime = 0;

            for (int i = 0; i < characters.Count; i++)
            {
                Character character = characters[i];
                BattleBusData battleBusData = character.battleBusData;

                if (battleBusData.dropped)
                {
                    continue;
                }

                // Characters on the bus don't update, so their storm drain is done here. Otherwise dropping late would bank pearl time
                if (world.IsMoonPearlMode()) character.inventory.TryDrainMoonPearl();

                if (battleBusData.droppingTime > 0)
                {
                    battleBusData.fallSpriteInstance.Update();
                    battleBusData.droppingTime++;
                    if (battleBusData.droppingTime > 90)
                    {
                        battleBusData.dropped = true;
                        int dropI = battleBusData.dropI;
                        int dropJ = battleBusData.dropJ;
                        if (!TryGetLandingSectionAndGridCoords(dropI, dropJ, out WorldSection section, out dropI, out dropJ))
                        {
                            MoveToNearestDroppableTile(battleBusData);
                            dropI = battleBusData.dropI;
                            dropJ = battleBusData.dropJ;
                            TryGetLandingSectionAndGridCoords(dropI, dropJ, out section, out dropI, out dropJ);
                        }
                        if (character.section != section)
                        {
                            character.section.RemoveActor(character);
                            section.AddActor(character);
                            character.charMusic.baseMusicName = section.defaultMusicName;
                        }
                        character.pos = character.GetDropLandingPos(dropI, dropJ);
                        battleBusData.dropSection = section;
                        battleBusData.dropPos = character.pos;
                        character.ChangeState(new LandState(character));
                        if (character == world.mainCharacter) world.training?.OnMainCharacterLanded(battleBusData.dropI, battleBusData.dropJ);
                    }
                    continue;
                }

                // Training bots only drop with the main character (see StartDropping), and there's no time limit
                if (world.training != null)
                {
                    if (character.player.isBot) continue;
                }
                else if (remainingTime <= 0)
                {
                    if (!TrySnapToDroppableTile(battleBusData))
                    {
                        MoveToNearestDroppableTile(battleBusData);
                    }
                    StartDropping(character);
                    continue;
                }

                // The minimap is scaled uniformly to fit its longer side, so this keeps on-screen speed the same on both axes
                Fd cursorSpeed = Fd.New(Math.Max(world.mainSection.pixelWidth, world.mainSection.pixelHeight)) / 2048;
                Fd zoomedCursorSpeed = Fd.New(ZoomedCursorSpeedPx) / 8;
                if (character.input.IsHeld(ZoomControl) && cursorSpeed > zoomedCursorSpeed) cursorSpeed = zoomedCursorSpeed;

                if (character.input.IsHeld(Control.Left))
                {
                    battleBusData.dropJFd -= cursorSpeed;
                    if (battleBusData.dropJFd < 0) battleBusData.dropJFd = 0;
                }
                else if (character.input.IsHeld(Control.Right))
                {
                    battleBusData.dropJFd += cursorSpeed;
                    if (battleBusData.dropJFd >= gridWidth) battleBusData.dropJFd = gridWidth - 1;
                }

                if (character.input.IsHeld(Control.Up))
                {
                    battleBusData.dropIFd -= cursorSpeed;
                    if (battleBusData.dropIFd < 0) battleBusData.dropIFd = 0;
                }
                else if (character.input.IsHeld(Control.Down))
                {
                    battleBusData.dropIFd += cursorSpeed;
                    if (battleBusData.dropIFd >= gridHeight) battleBusData.dropIFd = gridHeight - 1;
                }

                if (immediateDropGuard > 5 && character.input.IsPressed(Control.Action))
                {
                    // Bots drop from anywhere, snapping to the nearest droppable tile, so they don't need precise cursor steering
                    if (character.IsBotOrTakeover())
                    {
                        MoveToNearestDroppableTile(battleBusData);
                        StartDropping(character);
                    }
                    else if (TrySnapToDroppableTile(battleBusData))
                    {
                        StartDropping(character);
                    }
                }
            }

            // Stops IsPressed and drop from being detected immediately from previous menu press if match loads quickly
            immediateDropGuard++;
        }

        // Below this, bots crammed into the safe zone fight and path all at once, which can freeze weak machines
        const int MinSafeDropTilesPerBot = 200;
        // Lazy, since the storm doesn't move during the battle bus phase
        bool? botsAvoidStorm;

        // Bots stay out of the storm (i.e. a match starting on a later circle), unless the safe zone has too little room for them all
        public bool CanBotLand(int i, int j)
        {
            if (!TryGetDroppableTile(i, j, out int dropI, out int dropJ)) return false;
            return !world.storm.IsGridCoordsInStorm(new GridCoords(dropI, dropJ), world.mainSection) || !BotsAvoidStorm();
        }

        // The tiles bots pick landing spots from, max exclusive: the safe circle's bounds when they avoid the storm, so they don't
        // waste most of their picks on it and end up scanning onto its edge, else the whole map
        public (int minI, int maxI, int minJ, int maxJ) GetBotLandingBounds()
        {
            (int minI, int maxI, int minJ, int maxJ) bounds = GetSafeCircleBounds();
            bool coversMap = bounds.minI == 0 && bounds.maxI == gridHeight && bounds.minJ == 0 && bounds.maxJ == gridWidth;
            return !coversMap && BotsAvoidStorm() ? bounds : (0, gridHeight, 0, gridWidth);
        }

        bool BotsAvoidStorm()
        {
            botsAvoidStorm ??= HasRoomOutsideStormForBots();
            return botsAvoidStorm.Value;
        }

        (int minI, int maxI, int minJ, int maxJ) GetSafeCircleBounds()
        {
            StormCircle circle = world.storm.currentStormCircle;
            int radiusTiles = circle.radius.intVal / 8 + 1;
            int centerI = circle.center.y.intVal / 8;
            int centerJ = circle.center.x.intVal / 8;
            return (Math.Max(0, centerI - radiusTiles), Math.Min(gridHeight, centerI + radiusTiles + 1),
                Math.Max(0, centerJ - radiusTiles), Math.Min(gridWidth, centerJ + radiusTiles + 1));
        }

        bool HasRoomOutsideStormForBots()
        {
            if (world.storm.currentStormCircle.radius <= 0) return false;
            if (Debug.main?.botsAlwaysLandInSafeZone == true) return true;

            int botCount = 0;
            foreach (Character character in characters)
            {
                if (character.IsBotOrTakeover()) botCount++;
            }
            // Stops counting once there's enough room, so a big safe zone doesn't scan all of it
            int neededTiles = Math.Max(1, botCount * MinSafeDropTilesPerBot);
            int safeTiles = 0;
            (int minI, int maxI, int minJ, int maxJ) = GetSafeCircleBounds();
            for (int i = minI; i < maxI; i++)
            {
                for (int j = minJ; j < maxJ; j++)
                {
                    if (CanDropAt(i, j) && !world.storm.IsGridCoordsInStorm(new GridCoords(i, j), world.mainSection) && ++safeTiles >= neededTiles) return true;
                }
            }
            return false;
        }

        void StartDropping(Character character)
        {
            character.battleBusData.droppingTime = 1;
            // World sounds are muted while the camera is disabled on this screen, so play it globally
            if (character == world.specCharacter) Game.PlaySound("char falls");
            if (world.training != null && character == world.mainCharacter) DropTrainingBots(character.battleBusData);
        }

        // In tiles, so the bot doesn't land on top of the main character
        const int TrainingBotDropOffsetTiles = 3;

        // Training bots have no AI to start, so they drop along with the main character, just to its right
        void DropTrainingBots(BattleBusData mainBattleBusData)
        {
            for (int i = 0; i < characters.Count; i++)
            {
                Character character = characters[i];
                BattleBusData battleBusData = character.battleBusData;
                if (!character.player.isBot || battleBusData.dropped || battleBusData.droppingTime > 0) continue;

                battleBusData.dropIFd = mainBattleBusData.dropIFd;
                battleBusData.dropJFd = mainBattleBusData.dropJFd + TrainingBotDropOffsetTiles;
                if (battleBusData.dropJFd >= gridWidth) battleBusData.dropJFd = gridWidth - 1;
                if (!TrySnapToDroppableTile(battleBusData)) MoveToNearestDroppableTile(battleBusData);
                StartDropping(character);
            }
        }

        System.Text.StringBuilder autoDropTextSb = new();
        public void Render(Drawer drawer)
        {
            world.RenderMinimap(drawer);

            minimap.Render(drawer, Game.ClassicOffsetX, 0, drawTrackedItems: true);
            if (Debug.main?.showLandingHeatmap == true) RenderLandingHeatmap(drawer);

            bool drawControls = false;
            Sprite playerMapSprite = Assets.GetSprite("char_map_dungeon");

            for (int i = 0; i < characters.Count; i++)
            {
                Character character = characters[i];
                if (character == world.specCharacter)
                {
                    continue;
                }

                RenderBattleBusIcon(drawer, character, playerMapSprite, ref drawControls);
            }

            RenderBattleBusIcon(drawer, world.specCharacter, playerMapSprite, ref drawControls);

            if (drawControls)
            {
                BattleBusData specBattleBusData = world.specCharacter.battleBusData;
                RenderTilePreviewIfHeld(drawer, new Point(specBattleBusData.dropJFd.floatVal * 8, specBattleBusData.dropIFd.floatVal * 8), ZoomControl);
                drawer.DrawText("Select Landing Zone", Game.HalfScreenW, 0, AlignX.Center);
                if (world.training == null)
                {
                    drawer.DrawText(autoDropTextSb.Clear().Append("Seconds before auto-drop: ").AppendFormatted(remainingTime / 60), Game.HalfScreenW, Game.ScreenH - 8, AlignX.Center, AlignY.Bottom, fontType: FontType.Small);
                }
                drawer.DrawText(Game.input.GetInputText($"{Control.Action}: Select, {ZoomText}"), Game.HalfScreenW, Game.ScreenH, AlignX.Center, AlignY.Bottom, fontType: FontType.Small);

                if (Debug.main?.showLandingHeatmap == true)
                {
                    BattleBusData specData = world.specCharacter.battleBusData;
                    float weight = landingHeatmap.GetWeight(specData.dropI, specData.dropJ);
                    drawer.DrawText(landingWeightTextSb.Clear().Append("Bot land weight: ").AppendFormatted(weight, "0.00"), Game.ClassicOffsetX, 8, fontType: FontType.Small);
                }
            }
        }

        System.Text.StringBuilder landingWeightTextSb = new();

        // Tint per heatmap cell, clear at 1x, red up to the max weight and blue down to the min
        void RenderLandingHeatmap(Drawer drawer)
        {
            const int cellPixels = LandingHeatmap.CellTiles * 8;
            for (int row = 0; row < landingHeatmap.cellRows; row++)
            {
                for (int col = 0; col < landingHeatmap.cellCols; col++)
                {
                    float weight = landingHeatmap.GetCellWeight(row, col);
                    bool isLow = weight < 1;
                    float t = isLow ? (1 - weight) / (1 - LandingHeatmap.MinWeight) : (weight - 1) / (LandingHeatmap.MaxWeight - 1);
                    if (t < 0.02f) continue;

                    Point topLeft = GetScreenPos(new Point(col * cellPixels, row * cellPixels));
                    Point bottomRight = GetScreenPos(new Point((col + 1) * cellPixels, (row + 1) * cellPixels));
                    SFML.Graphics.Color color = isLow ? new SFML.Graphics.Color(0, 0, 255, (byte)(t * 160)) : new SFML.Graphics.Color(255, 0, 0, (byte)(t * 160));
                    drawer.DrawRect(topLeft.x, topLeft.y, bottomRight.x, bottomRight.y, true, color, 0);
                }
            }
        }

        void RenderBattleBusIcon(Drawer drawer, Character character, Sprite playerMapSprite, ref bool drawControls)
        {
            BattleBusData battleBusData = character.battleBusData;

            Point minimapPos = GetScreenPos(new Point(battleBusData.dropJFd.floatVal * 8, battleBusData.dropIFd.floatVal * 8));
            float x = minimapPos.x;
            float y = minimapPos.y;
            var skinTexture = character.skin.texture;

            if (character == world.specCharacter && battleBusData.droppingTime == 0 && !battleBusData.dropped)
            {
                playerMapSprite.Render(drawer, x, y, 0, overrideTexture: skinTexture);
                if (world.mainCharacter == null)
                {
                    return;
                }

                drawControls = true;
                if (CanLand(battleBusData.dropI, battleBusData.dropJ))
                {
                    Assets.GetSprite("map_good").Render(drawer, x + 1, y + 1, 0);
                }
                else
                {
                    Assets.GetSprite("map_bad").Render(drawer, x + 1, y + 1, 0);
                }
            }
            else if (ShouldDrawTeammateIcon(character))
            {
                playerMapSprite.Render(drawer, x, y, 0, overrideTexture: skinTexture);
            }
            else if (battleBusData.droppingTime > 0 && !battleBusData.dropped)
            {
                battleBusData.fallSpriteInstance.Render(drawer, x, y, default, overrideTexture: skinTexture);
            }
        }

        bool ShouldDrawTeammateIcon(Character character)
        {
            return world.match.settings.isTeams
                && character != world.specCharacter
                && character.alliance == world.specCharacter.alliance
                && character.battleBusData.droppingTime == 0
                && !character.battleBusData.dropped
                && !character.player.disconnected;
        }
    }
}
