using Shared;
using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace Royale2D
{
    public class HUD
    {
        const string DesyncDetectedText = "DESYNC DETECTED!";
        const string ReplayDesyncDetectedText = "REPLAY DESYNC DETECTED";
        const string EndOfReplayText = "END OF REPLAY";
        const string WaitingForPlayersText = "Waiting for players...";
        const string HostPausedText = "HOST PAUSED MATCH.";
        const string BotTakeoverText = "Bot takeover active";
        const string ReplayPausedText = "PAUSED";
        // Ends left of the bottom right minimap/clock
        const int ReplayBarX1 = 24;
        const int ReplayBarX2 = 168;
        const int ReplayBarY = 218;
        const int ReplayBarKnobRadius = 3;
        // The time and hotkeys row above the bar
        const int ReplayBarTextY = ReplayBarY - 7;
        // Raises the kill feed in replays so its bottom row clears the replay bar and its text row
        const int ReplayKillFeedOffsetY = -20;
        // Raises the kill feed on the big minimap screens so its bottom row clears their controls text at the screen bottom
        const int BigMinimapKillFeedOffsetY = -10;
        static readonly string ReplayHotkeysText = $"{Control.MenuSelectTertiary}: Pause  {Control.ItemLeft}/{Control.ItemRight}: Speed  {Control.MenuBack}: Hide";
        // Rebuilt only when the shown second changes, rather than every frame
        int replayTimeTextSeconds = -1;
        string replayTimeText = "";
        // Brief input stalls are routine, only show the text once a wait is long enough to be noticeable
        const int WaitingForPlayersTextMinUpdates = 30;
        // How long the protecting moon pearl shows its flash sprite after each quantity it spends
        const int MoonPearlFlashFrames = 2;
        static readonly SFML.Graphics.Color TextBackdropColor = new(0, 0, 0, 128);
        const int KillFeedBoxPadding = 1;
        const int KillFeedBoxBorder = 1;
        const int AlertBandPadding = 2;
        static readonly SFML.Graphics.Color MagicFillColor = new(33, 198, 41);
        const int PassiveSlotBlinkFrames = 120;
        const int PassiveSlotBlinkInterval = 15;
        static readonly SFML.Graphics.Color DumbBotMinimapColor = new(255, 130, 200);
        // Screen bounds of the victory image's visible art plus up to 3 lines of match over text under it
        // Relative to the classic area the victory image is centered in
        const int VictoryBlockLeft = 46;
        const int VictoryBlockRight = 207;
        const int VictoryBlockTop = 127;
        const int VictoryBlockBottom = 205;
        // Raised, it sits under the top HUD row in the space the alerts would use, which are always empty for the winner
        const int VictoryRaisedOffsetY = -87;
        // Generous screen-space box around a character's render pos, covering its head and held items
        static readonly IntRect CharacterScreenBox = new IntRect(-10, -22, 10, 12);
        const string MatchOverLeaveText = Control.MenuBack + ": Leave match";
        const string HostMatchOverText = MatchOverLeaveText + "\n" + Control.MenuSelectPrimary + ": Create new match";
        const string SaveReplayMatchOverText = MatchOverLeaveText + "\n" + Control.MenuSelectSecondary + ": Save replay";
        const string HostSaveReplayMatchOverText = HostMatchOverText + "\n" + Control.MenuSelectSecondary + ": Save replay";

        public Character character;
        public List<KillFeedEntry> killFeed = [];
        public TextSource alert1;
        public int alert1Time;
        public TextSource alert2;
        public int alert2Time;
        // Null when the map has no minimaps
        public Minimap? minimap;
        public Storm storm;
        readonly NoAllocList<MinimapMarker> minimapPlayerMarkers = new();
        readonly NavMarkers navMarkers;
        readonly ItemHelpBox itemHelpBox = new();

        public static bool hideMap;       // Not synced so making static and set to default value in constructor

        public World world => character.world;
        Gui gui;

        Div[] chatFeedDivs;
        Div[] killFeedDivs;
        Div chatInputDiv;
        Node matchOverTextNode;
        Node killFeedNode;
        Node aliveTextNode;
        Node deathsNode;
        Node deathsTextNode;
        // In teams, a dot per character on your team (you included) under the players left, grayed out once they're out
        const int TeamDotsOffsetY = 5;
        const int TeamDotSpacing = 4;
        // Drawn after the minimap and other HUD draws outside the gui, so the dialog box covers them
        Node textBoxImageNode;
        Node textBoxNode;
        bool victoryRaised;
        bool victoryPlacementChosen;
        // How many alert lines, starting from alert1, get a backdrop band this frame
        int alertBandLineCount;
        // A bar under alert1 while it shows SetHoldToUseAlert's text. Any other alert1 clears it
        int holdToUseFrames;
        int holdToUseTotalFrames;
        bool showHoldToUseBar;
        const float HoldToUseBarWidth = 16;
        const float HoldToUseBarHeight = 3;
        static readonly SFML.Graphics.Color HoldToUseFillColor = new(0xf8, 0xf8, 0xf8);

        readonly StringBuilder clockTextSb = new();
        readonly StringBuilder charKillsSb = new();
        readonly StringBuilder charDeathsSb = new();
        readonly StringBuilder charsAliveSb = new();
        readonly StringBuilder rupeesSb = new();
        readonly StringBuilder arrowsSb = new();
        readonly StringBuilder alert1TextSb = new();
        readonly StringBuilder winningPlayersTextSb = new();
        readonly StringBuilder alert2TextSb = new();
        readonly StringBuilder itemQuantitySb = new();

        public HUD(Character character, Storm storm)
        {
            this.character = character;
            this.storm = storm;
            navMarkers = new NavMarkers(world);
            if (world.HasInGameMap())
            {
                MinimapSpriteData minimapSmall = world.minimapSmallSpriteData;
                minimap = new Minimap(
                    mapWidth: world.mainSection.pixelWidth,
                    mapHeight: world.mainSection.pixelHeight,
                    minimapWidth: 75,
                    minimapHeight: 75,
                    startX: minimapSmall.scaledTopLeftX,
                    startY: minimapSmall.scaledTopLeftY,
                    endX: minimapSmall.scaledBottomRightX,
                    endY: minimapSmall.scaledBottomRightY,
                    storm,
                    "minimap_storm");
            }
            hideMap = true;
            SetGui(HudLayouts.current!.gui);
        }

        // Again when the HUD Layout option changes mid match
        [MemberNotNull(nameof(gui), nameof(chatFeedDivs), nameof(killFeedDivs), nameof(chatInputDiv), nameof(matchOverTextNode), nameof(killFeedNode),
            nameof(aliveTextNode), nameof(deathsNode), nameof(deathsTextNode), nameof(textBoxImageNode), nameof(textBoxNode))]
        void SetGui(Gui gui)
        {
            this.gui = gui;
            chatFeedDivs = [
                (Div)gui.GetNodeById("chatfeed1"),
                (Div)gui.GetNodeById("chatfeed2"),
                (Div)gui.GetNodeById("chatfeed3"),
                (Div)gui.GetNodeById("chatfeed4"),
                (Div)gui.GetNodeById("chatfeed5")
            ];
            killFeedDivs = [
                (Div)gui.GetNodeById("killfeed1"),
                (Div)gui.GetNodeById("killfeed2"),
                (Div)gui.GetNodeById("killfeed3"),
                (Div)gui.GetNodeById("killfeed4"),
                (Div)gui.GetNodeById("killfeed5")
            ];
            chatInputDiv = (Div)gui.GetNodeById("chatinput");
            matchOverTextNode = gui.GetNodeById("match-over-text");
            killFeedNode = gui.GetNodeById("killfeed");
            aliveTextNode = gui.GetNodeById("alive-text");
            deathsNode = gui.GetNodeById("deaths");
            deathsTextNode = gui.GetNodeById("deaths-text");
            textBoxImageNode = gui.GetNodeById("text-box-image");
            textBoxNode = gui.GetNodeById("text-box");
            textBoxImageNode.renderSeparately = true;
            textBoxNode.renderSeparately = true;
        }

        // Only on world steps: alerts are mostly refreshed by world code, so ticking them while online play is stalled makes them flash
        public void UpdateAlertTimers()
        {
            Helpers.DecClampZero(ref alert1Time);
            Helpers.DecClampZero(ref alert2Time);
        }

        public void Update()
        {
            for (int i = killFeed.Count - 1; i >= 0; i--)
            {
                KillFeedEntry entry = killFeed[i];
                entry.time++;
                if (entry.time > 600 && Debug.main?.pinFeeds != true)
                {
                    killFeed.RemoveAt(i);
                }
            }

            world.match.chatFeed.Update();
        }

        // Draw calls are layered in call order, so everything below is listed back to front
        public void Render(Drawer drawer)
        {
            // Hidden while in a fullscreen minimap ui: the battle bus storm drop, or the flute screen unless free look is showing the world instead
            bool inFluteScreen = character.fluteScreenData.isInFluteScreen && !world.freeLookEnabled;
            bool inFullscreenMap = world.fullscreenMap?.isOpen == true;
            bool showGameplayHud = character.charState is not UninitializedState && !inFluteScreen && !inFullscreenMap;
            bool showCharacterStats = showGameplayHud && !world.freeLookEnabled;

            if (gui != HudLayouts.current!.gui) SetGui(HudLayouts.current.gui);
            // Right anchored and centered nodes follow the screen width
            gui.rootDiv.width = Game.ScreenW;

            // Done here rather than in Update/RenderUpdate since those don't run while paused, which would freeze HUD text like fps and spectate info
            UpdateGuiNodes(showGameplayHud);

            if (showGameplayHud)
            {
                navMarkers.Render(drawer, character);
            }

            // Under the gui so panels like the dialog box cover them
            RenderChatFeed(drawer);
            RenderKillFeed(drawer);
            RenderAlertBand(drawer);

            gui.Render(drawer);
            RenderHoldToUseBar(drawer);
            RenderTeamDots(drawer);

            if (showCharacterStats)
            {
                RenderHearts(drawer);
                RenderMagicFill(drawer);
                RenderItems(drawer);
            }

            if (showGameplayHud && IsMapShown() && minimap != null)
            {
                RenderMinimap(drawer, minimap);
            }

            textBoxImageNode.Render(drawer);
            textBoxNode.Render(drawer);

            RenderReplayBar(drawer);
            RenderVictoryIfWinner(drawer);
            RenderChatInputIfActive(drawer);
            if (world.voiceCommandMenu.active) world.voiceCommandMenu.Render(drawer, chatInputDiv.GetPos());
            RenderCenteredStatusText(drawer);
            itemHelpBox.Render(drawer, character);
        }

        #region gui node state

        // Only sets gui node text/visibility, all actual drawing happens in gui.Render
        void UpdateGuiNodes(bool showGameplayHud)
        {
            gui.SetNodeText("fps-text", Game.GetCornerText() is StringBuilder cornerText ? cornerText : default(TextSource));
            bool showOverLeave = world.gameMode.ShowOverLeave() || HudMocks.current is HudMock.Won or HudMock.Lost;
            gui.SetNodeText("match-over-text", showOverLeave && world.match is not ReplayMatch ? Game.input.GetInputText(HudMocks.isActive ? HostSaveReplayMatchOverText : GetMatchOverText()) : default(TextSource));
            UpdateVictoryPlacement();
            // The gui is shared across matches, so this resets it outside replays too
            killFeedNode.runtimeOffsetY = world.match.worldHost is ReplayWorldHost { overlayHidden: false } ? ReplayKillFeedOffsetY
                : world.IsBigMinimapScreenShown() ? BigMinimapKillFeedOffsetY
                : 0;
            UpdateAlertNodes();

            if (!showGameplayHud)
            {
                SetCharacterHudHidden(true);
                return;
            }

            SetCharacterHudHidden(world.freeLookEnabled, hideMapAndClock: !world.freeLookEnabled);
            // Moon pearl mode's storm never moves, so there's nothing to count down to
            if (world.IsMoonPearlMode())
            {
                gui.SetNodesHidden("clock", true);
                gui.SetNodesHidden("clock-text", true);
            }

            bool mockStats = HudMocks.isActive;
            gui.SetNodeText("clock-text", storm.GetStormDisplayTime(clockTextSb));
            gui.SetNodeText("kills-text", charKillsSb.Format(mockStats ? 99 : character.kills, "00"));
            gui.SetNodeText("alive-text", charsAliveSb.Format(mockStats ? 99 : world.gameMode.GetCharactersLeft(), "00"));
            UpdateDeathsText(mockStats);
            gui.SetNodeText("rupees-text", rupeesSb.Format(mockStats ? 999 : character.rupees.displayValue, "000"));
            gui.SetNodeText("arrows-text", arrowsSb.Format(mockStats ? 99 : character.arrows.value, "00"));
            gui.SetNodeSprite("clock", storm.isStormWait && !storm.isStormDone ? "hud_clock" : "hud_storm");

            DialogState? dialog = character.IsMainChar() ? character.charState as DialogState : null;
            gui.GetNodeById("text-box").hidden = dialog == null;
            gui.GetNodeById("text-box-image").hidden = dialog == null;
            if (dialog != null)
            {
                gui.SetNodeText("line1", dialog.line1);
                gui.SetNodeText("line2", dialog.line2);
                gui.SetNodeText("line3", dialog.line3);
            }

            // Without a minimap, the clock always sits in the bottom right like when the map is hidden
            bool showMap = minimap != null && IsMapShown();
            gui.GetNodeById("map-hidden").hidden = showMap;
            gui.GetNodeById("map-shown").hidden = !showMap;
        }

        void UpdateAlertNodes()
        {
            gui.SetNodeText("alert3", default(TextSource));
            alertBandLineCount = 0;
            showHoldToUseBar = false;

            switch (HudMocks.current)
            {
                case HudMock.Playing:
                    gui.SetNodeText("alert1", HudMocks.Alert1Text);
                    gui.SetNodeText("alert2", HudMocks.Alert2Text);
                    return;
                case HudMock.Won:
                    gui.SetNodeText("alert1", default(TextSource));
                    gui.SetNodeText("alert2", default(TextSource));
                    return;
                case HudMock.Lost:
                    SetLostAlertNodes(HudMocks.GetOther(world, character), HudMocks.Place);
                    return;
            }

            if (world.gameMode.IsOver())
            {
                if (!world.gameMode.IsWinPresented())
                {
                    gui.SetNodeText("alert1", default(TextSource));
                    gui.SetNodeText("alert2", default(TextSource));
                }
                else if (!world.gameMode.IsWinner(world.mainCharacter))
                {
                    SetLostAlertNodes(world.gameMode.winners.Count > 0 ? world.gameMode.winners[0] : null, world.mainCharacter?.place);
                }
            }
            else if (character.IsAlive() && character == world.mainCharacter)
            {
                gui.SetNodeText("alert1", alert1Time > 0 ? alert1 : default);
                gui.SetNodeText("alert2", alert2Time > 0 ? alert2 : default);
                showHoldToUseBar = alert1Time > 0 && holdToUseTotalFrames > 0;
            }
            else if (!world.startedSpecAfterDeath)
            {
                gui.SetNodeText("alert1", world.gameMode.IsPlaceSettled(character)
                    ? (TextSource)alert1TextSb.ConcatPlaceText("You placed ", character.place)
                    : "Your team is still in the match");
                alertBandLineCount = 1;
                if (world.match is OfflineMatch)
                {
                    gui.SetNodeText("alert2", Game.input.GetInputText(MatchOverLeaveText));
                    gui.SetNodeText("alert3", Game.input.GetInputText($"{Control.MenuSelectPrimary}: Spectate"));
                }
                else
                {
                    gui.SetNodeText("alert2", Game.input.GetInputText($"{Control.MenuSelectPrimary}: Spectate"));
                }
            }
            else if (world.match.worldHost is ReplayWorldHost { overlayHidden: true })
            {
                gui.SetNodeText("alert1", default(TextSource));
                gui.SetNodeText("alert2", default(TextSource));
            }
            else
            {
                bool hideHelpText = Options.main.hideSpectateHelpText;
                if (world.freeLookEnabled)
                {
                    gui.SetNodeText("alert1", "Free looking");
                    gui.SetNodeText("alert2", hideHelpText ? default(TextSource) : Game.input.GetInputText($"{Control.MenuSelectPrimary}: Stop free look"));
                }
                else
                {
                    gui.SetNodeText("alert1", alert1TextSb.Concat("Spectating ", world.specCharacter.player.displayName));
                    if (hideHelpText)
                    {
                        gui.SetNodeText("alert2", default(TextSource));
                    }
                    else if (world.CanEnterFreeLook() && world.CanChangeZoom())
                    {
                        gui.SetNodeText("alert2", Game.input.GetInputText($"</>: change, {Control.Up}/{Control.Down}: zoom, {Control.MenuSelectPrimary}: Free look"));
                    }
                    else if (world.CanEnterFreeLook())
                    {
                        gui.SetNodeText("alert2", Game.input.GetInputText($"</>: change, {Control.MenuSelectPrimary}: Free look"));
                    }
                    else
                    {
                        gui.SetNodeText("alert2", world.HasOtherSpecCandidate() ? Game.input.GetInputText("</>: change") : default(TextSource));
                    }
                }
            }
        }

        // The viewer's place is null when they're a spectator with no character
        void SetLostAlertNodes(Character? winner, int? viewerPlace)
        {
            gui.SetNodeText("alert1", GetWinningPlayersText(winner));
            gui.SetNodeText("alert2", viewerPlace is int place ? alert2TextSb.ConcatPlaceText("You placed ", place) : default(TextSource));
            alertBandLineCount = viewerPlace == null ? 1 : 2;
        }

        const int WinTextMargin = 8;

        StringBuilder GetWinningPlayersText(Character? winner)
        {
            winningPlayersTextSb.Clear();

            if (winner == null)
            {
                return winningPlayersTextSb.Append(" wins!");
            }

            if (!world.match.settings.isTeams)
            {
                return winningPlayersTextSb.Append(winner.player.displayName).Append(" wins!");
            }

            int winningAlliance = winner.alliance;
            int winningPlayerCount = 0;
            for (int i = 0; i < world.characters.Count; i++)
            {
                Character character = world.characters[i];
                if (character.alliance != winningAlliance)
                {
                    continue;
                }

                winningPlayerCount++;
            }

            int winningPlayerIndex = 0;
            for (int i = 0; i < world.characters.Count; i++)
            {
                Character character = world.characters[i];
                if (character.alliance != winningAlliance)
                {
                    continue;
                }

                if (winningPlayerIndex > 0)
                {
                    winningPlayersTextSb.Append(winningPlayerIndex == winningPlayerCount - 1 ? " and " : ", ");
                }

                winningPlayersTextSb.Append(character.player.displayName);
                winningPlayerIndex++;
            }

            winningPlayersTextSb.Append(winningPlayerCount == 1 ? " wins!" : " win!");

            if (BitmapFont.FromFontType(FontType.Small).GetTextWidth(winningPlayersTextSb) > Game.ScreenW - WinTextMargin * 2)
            {
                winningPlayersTextSb.Clear().Append(winner.player.displayName).Append("'s team wins!");
            }
            return winningPlayersTextSb;
        }

        string GetMatchOverText()
        {
            bool canHostCreateNewMatch = world.CanHostCreateNewMatch();
            bool canSaveReplay = world.ShouldShowEndOfMatchSaveReplayOption();
            if (canHostCreateNewMatch && canSaveReplay)
            {
                return HostSaveReplayMatchOverText;
            }
            if (canHostCreateNewMatch)
            {
                return HostMatchOverText;
            }
            if (canSaveReplay)
            {
                return SaveReplayMatchOverText;
            }

            return MatchOverLeaveText;
        }

        // Lined up with the players left, and shown whenever it is
        void RenderTeamDots(Drawer drawer)
        {
            if (!world.match.settings.isTeams || aliveTextNode.hidden) return;

            Point pos = aliveTextNode.GetPos();
            float x = pos.x;
            x = RenderTeamDotsWhere(drawer, Assets.GetSprite("hud_team_dot"), x, pos.y + TeamDotsOffsetY, competing: true);
            RenderTeamDotsWhere(drawer, Assets.GetSprite("hud_team_dot_disabled"), x, pos.y + TeamDotsOffsetY, competing: false);
        }

        // Returns the x after the last dot drawn
        float RenderTeamDotsWhere(Drawer drawer, Sprite dotSprite, float x, float y, bool competing)
        {
            foreach (Character other in world.characters)
            {
                if (!other.IsAlliedWith(character) || other.IsCompeting() != competing) continue;
                dotSprite.Render(drawer, x, y, 0);
                x += TeamDotSpacing;
            }
            return x;
        }

        // Only with "Respawn if Bots Remain", where you can die more than once. Resets the shared gui outside it too
        void UpdateDeathsText(bool mockStats)
        {
            bool showDeaths = world.IsRespawnIfBotsRemainOn() || mockStats;
            deathsNode.hidden = !showDeaths || aliveTextNode.hidden;
            deathsTextNode.hidden = deathsNode.hidden;
            if (deathsNode.hidden) return;
            gui.SetNodeText("deaths-text", charDeathsSb.Format(mockStats ? 99 : character.deaths, "00"));
        }

        // Needed to hide gameplay HUD properly because gui nodes are rendered unless explicitly hidden
        void SetCharacterHudHidden(bool hidden, bool hideMapAndClock = true)
        {
            if (hideMapAndClock)
            {
                gui.SetNodesHidden("clock", hidden);
                gui.SetNodesHidden("clock-text", hidden);
            }
            gui.GetNodeById("health-magic").hidden = hidden;
            gui.GetNodeById("inventory").hidden = hidden;
            gui.GetNodeById("kills").hidden = hidden;
            gui.GetNodeById("kills-text").hidden = hidden;
            gui.GetNodeById("alive").hidden = hidden;
            aliveTextNode.hidden = hidden;
            deathsNode.hidden = hidden;
            deathsTextNode.hidden = hidden;
            gui.GetNodeById("rupees").hidden = hidden;
            gui.GetNodeById("rupees-text").hidden = hidden;
            gui.GetNodeById("arrows").hidden = hidden;
            gui.GetNodeById("arrows-text").hidden = hidden;
            gui.GetNodeById("text-box").hidden = hidden;
            gui.GetNodeById("text-box-image").hidden = hidden;
            gui.GetNodeById("line1").hidden = hidden;
            gui.GetNodeById("line2").hidden = hidden;
            gui.GetNodeById("line3").hidden = hidden;
            gui.GetNodeById("magic-meter").hidden = hidden;
            if (hideMapAndClock)
            {
                gui.GetNodeById("map-hidden").hidden = hidden;
                gui.GetNodeById("map-shown").hidden = hidden;
                gui.GetNodeById("map").hidden = hidden;
            }

            using var heartContext = gui.UseNodesById("heart");
            List<Node> hearts = heartContext.list;
            for (int i = 0; i < hearts.Count; i++)
            {
                hearts[i].hidden = hidden;
            }

            for (int i = 0; i < Inventory.ActiveSlotCount; i++)
            {
                // The selected slot's raised box would leave this one's inner edge peeking through
                gui.GetNodeById(StringConcatCache.Get("item", i + 1)).hidden = hidden || character.inventory.selectedItemIndex == i;
            }
            gui.GetNodeById("item6").hidden = hidden || !IsPassiveSlotShown();
        }

        #endregion

        #region draw layers

        // Feeds fill from the bottom slot, so the newest entry is always lowest and older ones move up
        static Div GetFeedSlot(Div[] slots, int entryCount, int entryIndex)
        {
            return slots[slots.Length - entryCount + entryIndex];
        }

        void RenderChatFeed(Drawer drawer)
        {
            List<ChatFeedEntry> chatFeed = world.match.chatFeed.entries;
            for (int i = 0; i < chatFeed.Count; i++)
            {
                Point pos = GetFeedSlot(chatFeedDivs, chatFeed.Count, i).GetPos();
                drawer.DrawText(chatFeed[i].text, pos.x, pos.y, AlignX.Left, fontType: FontType.Small, letterSpacing: -1);
            }
        }

        void RenderKillFeed(Drawer drawer)
        {
            // All boxes before any entry, since a box's border can reach into the neighboring rows
            int charHeight = BitmapFont.FromFontType(FontType.Small).charHeight;
            for (int i = 0; i < killFeed.Count; i++)
            {
                if (!killFeed[i].Involves(world.mainCharacter)) continue;

                Point pos = GetFeedSlot(killFeedDivs, killFeed.Count, i).GetPos();
                float x = pos.x - KillFeedBoxPadding;
                float y = pos.y - (charHeight / 2) - KillFeedBoxPadding;
                float w = killFeed[i].GetWidth() + (KillFeedBoxPadding * 2);
                float h = charHeight + (KillFeedBoxPadding * 2);
                // Outline thickness draws outside the rect
                drawer.DrawRectWH(x, y, w, h, true, TextBackdropColor, KillFeedBoxBorder, outlineColor: SFML.Graphics.Color.White);
            }

            for (int i = 0; i < killFeed.Count; i++)
            {
                killFeed[i].Render(drawer, GetFeedSlot(killFeedDivs, killFeed.Count, i).GetPos());
            }
        }

        void RenderAlertBand(Drawer drawer)
        {
            if (alertBandLineCount == 0) return;

            float top = gui.GetNodeById("alert1").GetPos().y - AlertBandPadding;
            Node lastLine = gui.GetNodeById(StringConcatCache.Get("alert", alertBandLineCount));
            float bottom = lastLine.GetPos().y + lastLine.height + AlertBandPadding;
            drawer.DrawRect(0, top, Game.ScreenW, bottom, true, TextBackdropColor, 0);
        }

        // Styled like the status meter's bars, filling rightward. Fits in the gap between alert1 and alert2
        void RenderHoldToUseBar(Drawer drawer)
        {
            if (!showHoldToUseBar) return;

            Node alert1Node = gui.GetNodeById("alert1");
            Point pos = alert1Node.GetPos();
            float x = MathF.Round(pos.x - HoldToUseBarWidth / 2);
            float y = pos.y + alert1Node.height + 1;
            drawer.DrawRectWH(x, y, HoldToUseBarWidth, HoldToUseBarHeight, true, StatusMeterRenderer.BackgroundColor, 0);
            float fillWidth = MathF.Ceiling((HoldToUseBarWidth - 2) * holdToUseFrames / holdToUseTotalFrames);
            drawer.DrawRectWH(x + 1, y + 1, fillWidth, 1, true, HoldToUseFillColor, 0);
        }

        // The gui's heart nodes stay hidden and only serve as layout positions
        void RenderHearts(Drawer drawer)
        {
            using var heartContext = gui.UseNodesById("heart");
            List<Node> hearts = heartContext.list;
            bool mockStats = HudMocks.isActive;
            int maxHealth = mockStats ? hearts.Count * 4 : character.health.maxValue;
            int health = mockStats ? maxHealth - 6 : character.health.value;

            for (int i = 0; i < hearts.Count; i++)
            {
                ImageNode heart = (ImageNode)hearts[i];

                int heartNum = i + 1;   // One-indexed for simplicity
                if (heartNum > maxHealth / 4) break;

                // Frame 0 = full, 1 = half, 2 = empty
                int frame = 0;
                bool isHealthWholeNumber = health % 4 == 0;
                if (heartNum > MyMath.Ceil(health / 4f))
                {
                    frame = 2;
                }
                else if (heartNum == MyMath.Ceil(health / 4f) && !isHealthWholeNumber)
                {
                    frame = 1;
                }

                Assets.GetSprite(heart.spriteName).Render(drawer, heart.GetPos(), frame);
            }
        }

        // Must come after gui.Render since the meter's background sprite is opaque
        void RenderMagicFill(Drawer drawer)
        {
            Point magicPos = gui.GetNodeById("magic-meter").GetPos().AddXY(3, 3);
            float magicFraction = HudMocks.isActive ? 0.5f : (float)character.magic.value / character.magic.maxValue;
            float magicW = 82 * magicFraction;
            drawer.DrawRectWH(magicPos.x, magicPos.y, magicW, 6, true, MagicFillColor, thickness: 0);
        }

        // Blinks in and out for a moment after being unlocked
        bool IsPassiveSlotShown()
        {
            Inventory inventory = character.inventory;
            if (!inventory.hasPassiveSlot) return false;
            if (inventory.passiveSlotUnlockFrameNum is not int unlockFrameNum) return true;

            int framesSinceUnlock = world.frameNum - unlockFrameNum;
            return framesSinceUnlock >= PassiveSlotBlinkFrames || (framesSinceUnlock / PassiveSlotBlinkInterval) % 2 == 0;
        }

        // The hud_item frame for an inventory item, which some items swap depending on their state
        public static int GetItemSpriteIndex(Character character, InventoryItem item)
        {
            if (character.arrows.value == 0 && item.itemType == ItemType.bow) return 15;
            if (character.arrows.value == 0 && item.itemType == ItemType.silverBow) return 57;
            if ((item.birdActive || PlaytestFlags.FlutePriming == FlutePrimeMode.Never) && item.itemType == ItemType.flute) return 58;
            if (item.compassPointsToLoot && item.itemType == ItemType.compass) return 71;
            // Flashes as each second of storm protection ticks off
            if (item.itemType == ItemType.moonPearl && character.inventory.isMoonPearlProtecting && character.inventory.moonPearlFrames < MoonPearlFlashFrames) return 59;
            return item.item.hudSpriteIndex;
        }

        void RenderItems(Drawer drawer)
        {
            Sprite itemSprite = Assets.GetSprite("hud_item");

            for (int i = 0; i < character.inventory.items.Count; i++)
            {
                if (i == Inventory.PassiveSlotIndex && !IsPassiveSlotShown()) continue;

                InventoryItem? item = character.inventory.items[i];
                Node itemNode = gui.GetNodeById(StringConcatCache.Get("item", i + 1));
                bool isSelected = character.inventory.selectedItemIndex == i;
                Point itemPos = itemNode.GetPos();
                if (isSelected) itemPos = itemPos.AddXY(0, -1);
                Point itemCenter = itemPos.AddXY(11, 11);

                if (item != null)
                {
                    itemSprite.Render(drawer, itemCenter, GetItemSpriteIndex(character, item));
                }

                if (isSelected)
                {
                    Sprite selectedBoxSprite = Assets.GetSprite("hud_item_box_selected");
                    int frameIndex = Math.Clamp(Options.main.selectedItemBoxStyle - 1, 0, selectedBoxSprite.frames.Count - 1);
                    selectedBoxSprite.Render(drawer, itemCenter, frameIndex);
                }

                if (item != null && item.item.usesQuantity)
                {
                    drawer.DrawText(itemQuantitySb.Clear().AppendFormatted(item.quantity), itemPos.x + 18, itemPos.y + 12, AlignX.Right, fontType: FontType.Small, letterSpacing: -1);
                }
            }

            if (IsPassiveSlotShown())
            {
                DrawPassiveSlotDivider(drawer, gui.GetNodeById("item1").GetPos());
            }
        }

        // The divider between the passive slot and the active ones, left of the first active slot's box
        public static void DrawPassiveSlotDivider(Drawer drawer, Point firstActiveBoxPos)
        {
            drawer.DrawRectWH(firstActiveBoxPos.x - 10, firstActiveBoxPos.y + 2, 3, 18, true, SFML.Graphics.Color.Black, thickness: 0);
            drawer.DrawRectWH(firstActiveBoxPos.x - 9, firstActiveBoxPos.y + 1, 1, 20, true, SFML.Graphics.Color.Black, thickness: 0);
            drawer.DrawRectWH(firstActiveBoxPos.x - 9, firstActiveBoxPos.y + 2, 1, 18, true, SFML.Graphics.Color.White, thickness: 0);
        }

        void RenderMinimap(Drawer drawer, Minimap minimap)
        {
            Point mapPos = gui.GetNodeById("map").GetPos();
            world.minimapSmallSpriteData.Render(drawer, mapPos.x - 5, mapPos.y - 5);

            using var markerContext = minimapPlayerMarkers.Use();
            List<MinimapMarker> markers = markerContext.list;
            UpdateMinimapPlayerMarkers(markers);
            Rect? freeLookViewRect = world.freeLookEnabled ? GetFreeLookOverworldViewRect() : null;
            minimap.Render(drawer, (int)mapPos.x - 80, (int)mapPos.y - 80, "map_player", markers, freeLookViewRect, drawTrackedItems: true, magicMirrorPos: GetMagicMirrorMinimapPos());
        }

        // Where the magic mirror would warp to, shown while it's the selected item
        Point? GetMagicMirrorMinimapPos()
        {
            if (character.inventory.selectedItem?.itemType != ItemType.magicMirror) return null;
            if (!MagicMirrorState.TryGetWarpDestination(character, out WorldSection? section, out FdPoint pos)) return null;
            return section.GetMainSectionPos(pos).ToFloatPoint();
        }

        void RenderVictoryIfWinner(Drawer drawer)
        {
            if (IsVictoryShown())
            {
                drawer.DrawTexture("victory", Game.ClassicOffsetX, victoryRaised ? VictoryRaisedOffsetY : 0);
            }
        }

        // Main character, not the spectated one, so dead players watching the winner don't see a victory they didn't earn
        bool IsVictoryShown() => world.gameMode.IsPresentedWinner(world.mainCharacter) || HudMocks.current is HudMock.Playing or HudMock.Won;

        bool IsMapShown() => !hideMap || HudMocks.isActive;

        // Raises the victory image and match over text if they'd cover the main character when first shown, then keeps that spot
        // for the rest of the match so it never flickers between the two. Raised, the text stays right under the image
        void UpdateVictoryPlacement()
        {
            if (!IsVictoryShown())
            {
                victoryRaised = false;
                victoryPlacementChosen = false;
            }
            else if (!victoryPlacementChosen)
            {
                victoryRaised = CharacterOverlapsVictoryBlock();
                victoryPlacementChosen = true;
            }

            matchOverTextNode.runtimeOffsetY = victoryRaised ? VictoryRaisedOffsetY : 0;
        }

        bool CharacterOverlapsVictoryBlock()
        {
            Character? mainCharacter = world.mainCharacter;
            if (mainCharacter == null || mainCharacter.section != world.camera.section) return false;

            Camera camera = world.camera;
            Point screenPos = camera.WorldToScreen(mainCharacter.GetRenderFloatPos());
            float screenX = screenPos.x - Game.ClassicOffsetX;
            float screenY = screenPos.y;
            float zoom = camera.zoom;
            return screenX + CharacterScreenBox.x2 / zoom >= VictoryBlockLeft && screenX + CharacterScreenBox.x1 / zoom <= VictoryBlockRight
                && screenY + CharacterScreenBox.y2 / zoom >= VictoryBlockTop && screenY + CharacterScreenBox.y1 / zoom <= VictoryBlockBottom;
        }

        void RenderReplayBar(Drawer drawer)
        {
            if (world.match.worldHost is not ReplayWorldHost { overlayHidden: false } replayHost) return;

            float progress = replayHost.maxRecordedFrameCount == 0 ? 1 : Math.Clamp((float)replayHost.frameNum / replayHost.maxRecordedFrameCount, 0, 1);
            float knobX = MathF.Round(ReplayBarX1 + (ReplayBarX2 - ReplayBarX1) * progress);
            drawer.DrawLine(ReplayBarX1, ReplayBarY, ReplayBarX2, ReplayBarY, SFML.Graphics.Color.White, 1);
            drawer.DrawCircle(knobX, ReplayBarY, ReplayBarKnobRadius, true, SFML.Graphics.Color.White, 1, outlineColor: SFML.Graphics.Color.Black);
            drawer.DrawText(replayHost.playbackSpeedText, ReplayBarX1 - 4, ReplayBarY, AlignX.Right, AlignY.Middle, FontType.Small);

            // Seconds of match time, which runs at 60 frames a second whatever the playback speed
            int seconds = replayHost.frameNum / 60;
            if (seconds != replayTimeTextSeconds)
            {
                replayTimeTextSeconds = seconds;
                replayTimeText = $"{seconds / 60}:{seconds % 60:00}";
            }
            drawer.DrawText(replayTimeText, ReplayBarX1, ReplayBarTextY, AlignX.Left, AlignY.Middle, FontType.Small);
            drawer.DrawText(Game.input.GetInputText(ReplayHotkeysText), ReplayBarX2, ReplayBarTextY, AlignX.Right, AlignY.Middle, FontType.Small, letterSpacing: -1);
        }

        void RenderChatInputIfActive(Drawer drawer)
        {
            if (world.chatInput.active)
            {
                world.chatInput.Render(drawer, chatInputDiv.GetPos());
            }
        }

        // Names who this client is missing inputs from. A stall spreads, so the player actually lagging usually sees everyone
        // else, while everyone else sees them. Rebuilt only when the names change
        readonly List<string> waitedOnNames = new();
        readonly List<string> shownWaitedOnNames = new();
        bool shownWaitingForRelayServer;
        string waitingText = WaitingForPlayersText;
        const int WaitingTextMaxWidth = 230;

        string GetWaitingText(InputSyncer inputSyncer)
        {
            bool waitingForRelayServer = inputSyncer.isWaitingForRelayServer;
            inputSyncer.GetWaitedOnPlayerNames(waitedOnNames);
            if (waitingForRelayServer == shownWaitingForRelayServer && waitedOnNames.SequenceEqual(shownWaitedOnNames)) return waitingText;

            shownWaitingForRelayServer = waitingForRelayServer;
            shownWaitedOnNames.Clear();
            shownWaitedOnNames.AddRange(waitedOnNames);
            waitingText = BuildWaitingText(waitingForRelayServer, waitedOnNames);
            return waitingText;
        }

        static string BuildWaitingText(bool waitingForRelayServer, List<string> waitedOnNames)
        {
            string text = waitingForRelayServer ? "Waiting for the server..."
                : waitedOnNames.Count == 0 ? WaitingForPlayersText
                : waitedOnNames.Count == 1 ? $"Waiting for {waitedOnNames[0]}..."
                : waitedOnNames.Count == 2 ? $"Waiting for {waitedOnNames[0]} and {waitedOnNames[1]}..."
                : $"Waiting for {waitedOnNames.Count} players...";
            return string.Join("\n", BitmapFont.FromFontType(FontType.Normal).WrapText(text, WaitingTextMaxWidth));
        }

        void RenderCenteredStatusText(Drawer drawer)
        {
            if (HudMocks.current == HudMock.Playing)
            {
                drawer.DrawText(BuildWaitingText(false, HudMocks.GetOtherNames(world, character, 2)), Game.HalfScreenW, Game.HalfScreenH, AlignX.Center, AlignY.Middle, color: SFML.Graphics.Color.White);
            }
            else if (world.match is OnlineMatch { isPaused: true })
            {
                drawer.DrawText(HostPausedText, Game.HalfScreenW, Game.HalfScreenH, AlignX.Center, AlignY.Middle, color: SFML.Graphics.Color.White);
            }
            else if (world.match is OnlineMatch { onlineWorldHost.inputSyncer: { } inputSyncer } && inputSyncer.consecutiveWaitingForPlayersUpdates >= WaitingForPlayersTextMinUpdates)
            {
                drawer.DrawText(GetWaitingText(inputSyncer), Game.HalfScreenW, Game.HalfScreenH, AlignX.Center, AlignY.Middle, color: SFML.Graphics.Color.White);
            }
            else if (world.match is OnlineMatch { desyncDetected: true })
            {
                drawer.DrawText(DesyncDetectedText, Game.HalfScreenW, Game.HalfScreenH, AlignX.Center, AlignY.Middle, color: SFML.Graphics.Color.Red);
            }
            else if (world.match is ReplayMatch { desyncDetected: true })
            {
                drawer.DrawText(ReplayDesyncDetectedText, Game.HalfScreenW, Game.HalfScreenH, AlignX.Center, AlignY.Middle, color: SFML.Graphics.Color.Red);
            }
            else if (world.match is ReplayMatch { isAtEnd: true, worldHost: ReplayWorldHost { overlayHidden: false } })
            {
                drawer.DrawText(EndOfReplayText, Game.HalfScreenW, Game.HalfScreenH, AlignX.Center, AlignY.Middle, color: SFML.Graphics.Color.White);
            }
            else if (world.match.worldHost is ReplayWorldHost { viewerPaused: true, overlayHidden: false })
            {
                drawer.DrawText(ReplayPausedText, Game.HalfScreenW, Game.HalfScreenH, AlignX.Center, AlignY.Middle, color: SFML.Graphics.Color.White);
            }
            else if (world.GetCountdownText() is string countdownText)
            {
                drawer.DrawText(countdownText, Game.HalfScreenW, Game.HalfScreenH, AlignX.Center, AlignY.Middle, color: SFML.Graphics.Color.White);
            }
            else if (world.mainCharacter?.charState is RespawnState respawnState)
            {
                drawer.DrawText(respawnState.GetCountdownText(), Game.HalfScreenW, Game.HalfScreenH, AlignX.Center, AlignY.Middle, color: SFML.Graphics.Color.White);
            }
            else if (world.mainCharacter?.botTakeover == true && world.mainCharacter.IsCompeting())
            {
                drawer.DrawText(BotTakeoverText, Game.HalfScreenW, Game.HalfScreenH, AlignX.Center, AlignY.Middle, color: SFML.Graphics.Color.White);
            }
        }

        #endregion

        // Match events like the master sword being claimed, which the chat log lists too
        public void AddEventEntry(string text, Character? subject = null, bool isExternal = false)
        {
            AddKillFeedEntry(new KillFeedEntry(text, subject));
            world.match.AddEventToChatLog(text, isExternal);
        }

        public void AddKillFeedEntry(KillFeedEntry entry)
        {
            killFeed.Add(entry);
            if (killFeed.Count > 5)
            {
                killFeed.RemoveAt(0);
            }
        }

        public void UpdateMinimapPlayerMarkers(List<MinimapMarker> markers)
        {
            markers.Clear();

            bool freeLook = world.freeLookEnabled;
            bool showAllCharacters = Debug.main?.showAllMinimapDots == true;
            // Moon pearl mode can show every enemy so players can hunt each other down. Only the debug option tells dumb bots apart
            bool showEnemies = showAllCharacters || world.AreEnemiesOnMinimap();
            // No character is attached while free looking, so there's no "you are here" dot, only the others
            if (freeLook && !showEnemies)
            {
                return;
            }

            // Enemies first, so allies' dots draw over them
            for (int pass = 0; pass < 2 && (world.match.settings.isTeams || showEnemies); pass++)
            {
                for (int i = 0; i < world.characters.Count; i++)
                {
                    Character other = world.characters[i];
                    if ((other == character && !freeLook) || !other.IsAlive() || other.IsRespawning())
                    {
                        continue;
                    }

                    bool isAlly = world.match.settings.isTeams && other.alliance == character.alliance;
                    if (isAlly != (pass == 1)) continue;
                    if (!isAlly && (!showEnemies || (other.IsHiddenInBush() && !showAllCharacters)))
                    {
                        continue;
                    }

                    SFML.Graphics.Color color = isAlly ? Colors.AllyColor
                        : showAllCharacters && other.IsBotOrTakeover() && !other.bot.isSmart ? DumbBotMinimapColor
                        : SFML.Graphics.Color.Red;
                    markers.Add(new MinimapMarker(other.GetOverworldPos().ToFloatPoint(), color));
                }
            }

            if (!freeLook)
            {
                SFML.Graphics.Color color = world.IsSpectatingTeammate() ? Colors.AllyColor : SFML.Graphics.Color.White;
                markers.Add(new MinimapMarker(character.GetOverworldPos().ToFloatPoint(), color, isSelf: true));
            }
        }

        // Converts both corners rather than the center so scaled indoor sections map to the right overworld size
        Rect GetFreeLookOverworldViewRect()
        {
            WorldSection section = world.freeLookSection;
            Camera camera = world.camera;
            FdPoint topLeft = section.GetMainSectionPos(world.freeLookPos.AddXY(-camera.halfViewW, -camera.halfViewH).ToFdPoint());
            FdPoint botRight = section.GetMainSectionPos(world.freeLookPos.AddXY(camera.halfViewW, camera.halfViewH).ToFdPoint());
            return new Rect(topLeft.x.floatVal, topLeft.y.floatVal, botRight.x.floatVal, botRight.y.floatVal);
        }

        public const int DefaultAlertFrames = 300;

        public void SetAlert1(TextSource alert, int time = DefaultAlertFrames)
        {
            alert1 = alert;
            alert1Time = time;
            holdToUseTotalFrames = 0;
        }

        // Refreshed every frame of the hold, so it clears as soon as the hold ends
        public void SetHoldToUseAlert(int frames, int totalFrames)
        {
            SetAlert1("Consuming...", 2);
            holdToUseFrames = frames;
            holdToUseTotalFrames = totalFrames;
        }

        public void SetAlert2(TextSource alert, int time = DefaultAlertFrames)
        {
            alert2 = alert;
            alert2Time = time;
        }

        public void ToggleMap()
        {
            if (hideMap) Game.PlaySound("map on");
            else Game.PlaySound("map off");
            hideMap = !hideMap;
        }
    }
}
