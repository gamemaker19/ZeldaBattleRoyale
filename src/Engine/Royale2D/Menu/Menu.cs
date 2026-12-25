namespace Royale2D
{
    public abstract class Menu
    {
        public int cursorY;
        public int ySpacing = 20;
        public List<MenuOption> menuOptions = new List<MenuOption>();
        // If set, only this many options are drawn at once and the list scrolls to keep the cursor in view. 0 draws them all
        public int maxVisibleOptions;
        int optionsScrollOffset;
        public bool areOptionsReadOnly;
        public string title = "";
        public string topLine = "";
        public string footer { get; private set; } = "";
        public Menu? prevMenu;
        public string backgroundTextureName = "";
        public bool inGame;
        public SpriteInstance fairyCursor;

        public Drawer drawer => Game.menuDrawer;

        public int cursorXOff = 14;
        public int cursorYOffset = 6;
        public MenuPos startPos = new MenuPos(50, 50);
        public MenuPos topLinePos = new MenuPos(Game.HalfClassicScreenW, 50);

        public Gui? gui;

        public static Menu? current;
        // The in-game menu control leaves the menu alone on these frames, so when it shares a button with a menu's own
        // control (i.e. start on restart match), the menu's action wins instead of the control closing where it just went
        public static bool changedThisUpdate;
        public int time;
        const int TemporaryFooterFrameCount = 120;
        string defaultFooter = "";
        int temporaryFooterEndFrame;

        // Fixed at creation (along with the background, which has a taller footer area) so the layout never shifts. The text can
        // still be one or two lines at any time; one line is centered in the two-line space
        public readonly bool twoLineFooter;
        bool isFooterOneLine = true;
        const int TitleY = 19;
        const int OneLineFooterY = 220;
        // Where the first line goes; the second follows a line below
        const int TwoLineFooterY = 213;
        // DrawText's middle alignment only centers the first line, so one line is pushed down to center it in the two-line space
        const int TwoLineFooterOneLineOffsetY = 3;

        // The main action's prompt, in a box resting on the footer border, which is in a different spot on each background
        string startPrompt = "";
        int startPromptBlinkStartTime;
        const int StartBoxX1 = 22;
        const int StartBoxX2 = 236;
        const int StartBoxHeight = 7;
        const int OneLineFooterBorderY = 213;
        const int TwoLineFooterBorderY = 206;
        const int InGameTwoLineFooterBorderY = 207;
        static readonly SFML.Graphics.Color StartBoxColor = new SFML.Graphics.Color(48, 48, 48);
        static ShaderInstance? boxTextShader;

        // The highlighted option's help text, in a box like the start prompt's, stacked above it when both show
        const int HelpBoxMaxLines = 3;
        // 7 pixel tall text with a pixel between lines, and a pixel of padding above and below
        const int HelpBoxLineHeight = 8;
        const int HelpBoxHeight = HelpBoxMaxLines * HelpBoxLineHeight + 1;
        const int HelpBoxTextPaddingX = 3;
        // Wrapped once per help text rather than every frame
        string wrappedHelpText = "";
        BitmapFont? wrappedHelpFont;
        List<string> helpLines = [];

        // Save/discard menus save on back and discard (after confirming, if changed) on tertiary
        public static string DiscardBackFooter => $"{Control.MenuSelectTertiary}: Discard";
        public static string SaveDiscardFooter => $"{Control.MenuBack}: Save+Back, {DiscardBackFooter}";
        bool hasSaveDiscard;
        Func<bool>? hasModelChanges;
        Action? discardModelChanges;
        // In-game, the menu control normally closes whatever menu is open. Menus with unsaved changes block that
        public bool blocksMenuClose;
        // Whether reopening the in-game menu can come back here (see InGameMenuMemory). Not for one-off prompts like confirmations
        public virtual bool isRestorable => !hasSaveDiscard;

        public Menu(Menu? prevMenu = null, bool inGame = false, bool twoLineFooter = false)
        {
            this.prevMenu = prevMenu;
            this.inGame = inGame || prevMenu?.inGame == true;
            this.twoLineFooter = twoLineFooter;
            backgroundTextureName = (this.inGame ? "in_game_menu" : "secondary_menu") + (twoLineFooter ? "_bigfooter" : "");
            fairyCursor = new SpriteInstance("cursor");
        }

        public void SetTopLine(string text, int startPosYOffset = 10)
        {
            topLine = text;
            topLinePos.y = startPos.y;
            startPos.y += startPosYOffset;
        }

        // Empty hides the box
        public void SetStartPrompt(string text)
        {
            startPrompt = text;
        }

        // The font's black outline is baked into its texture, so it takes a shader to remove it from text drawn on the gray boxes
        static ShaderInstance? GetBoxTextShader()
        {
            if (boxTextShader != null) return boxTextShader;
            boxTextShader = Assets.CreateShaderInstance("replacecolor");
            boxTextShader?.SetUniform("origColor", new SFML.Graphics.Glsl.Vec4(SFML.Graphics.Color.Black));
            boxTextShader?.SetUniform("replaceColor", new SFML.Graphics.Glsl.Vec4(SFML.Graphics.Color.Transparent));
            return boxTextShader;
        }

        int GetFooterBorderY()
        {
            return !twoLineFooter ? OneLineFooterBorderY : inGame ? InGameTwoLineFooterBorderY : TwoLineFooterBorderY;
        }

        void RenderStartPrompt()
        {
            int footerBorderY = GetFooterBorderY();
            int boxY = footerBorderY - StartBoxHeight;
            drawer.DrawRect(StartBoxX1, boxY, StartBoxX2, footerBorderY, true, StartBoxColor, 0);
            // Blinks to stand out. Whenever the menu is switched to, it starts hidden and blinks in sooner than its usual hidden time to draw attention
            const int IntroHiddenFrames = 10;
            int blinkTime = time - startPromptBlinkStartTime;
            if (blinkTime < IntroHiddenFrames || (blinkTime - IntroHiddenFrames) % 90 >= 60) return;
            drawer.DrawText(Game.input.GetInputText(startPrompt).ToUpperInvariant(), (StartBoxX1 + StartBoxX2) / 2, boxY + (StartBoxHeight / 2),
                alignX: AlignX.Center, alignY: AlignY.Middle, fontType: FontType.Small, shaderInstance: GetBoxTextShader());
        }

        // The highlighted option's by default. Menus that draw their own options (i.e. the item picker) override it
        protected virtual string GetHelpText()
        {
            if (areOptionsReadOnly || cursorY < 0 || cursorY >= menuOptions.Count) return "";
            return menuOptions[cursorY].helpText;
        }

        void RenderHelpBox(string helpText)
        {
            BitmapFont helpFont = BitmapFont.FromFontType(FontType.Small);
            if (helpText != wrappedHelpText || helpFont != wrappedHelpFont)
            {
                wrappedHelpText = helpText;
                wrappedHelpFont = helpFont;
                helpLines = helpFont.WrapText(helpText, StartBoxX2 - StartBoxX1 - (HelpBoxTextPaddingX * 2));
            }

            // A pixel gap keeps it from merging with the start box, which is the same color
            int boxBottomY = GetFooterBorderY() - (startPrompt != "" ? StartBoxHeight + 1 : 0);
            int boxY = boxBottomY - HelpBoxHeight;
            drawer.DrawRect(StartBoxX1, boxY, StartBoxX2, boxBottomY, true, StartBoxColor, 0);

            int lineCount = Math.Min(helpLines.Count, HelpBoxMaxLines);
            // Fewer lines are centered vertically in the box
            int firstLineY = boxY + 1 + ((HelpBoxMaxLines - lineCount) * HelpBoxLineHeight / 2);
            for (int i = 0; i < lineCount; i++)
            {
                drawer.DrawText(helpLines[i], (StartBoxX1 + StartBoxX2) / 2, firstLineY + (i * HelpBoxLineHeight),
                    alignX: AlignX.Center, fontType: FontType.Small, shaderInstance: GetBoxTextShader());
            }
        }

        void SetFooterText(string text)
        {
            bool isTwoLines = text.Contains('\n');
            if (isTwoLines && !twoLineFooter)
            {
                throw new InvalidOperationException($"Two-line footer in a menu not created with twoLineFooter: {text}");
            }

            footer = text;
            isFooterOneLine = !isTwoLines;
        }

        public void SetDefaultFooter(string text)
        {
            defaultFooter = text;
            ShowFooter(text);
        }

        public void ShowFooter(string text)
        {
            SetFooterText(text);
            temporaryFooterEndFrame = 0;
        }

        public void RestoreFooter()
        {
            SetFooterText(defaultFooter);
            temporaryFooterEndFrame = 0;
        }

        public void ShowTemporaryFooter(string text)
        {
            SetFooterText(text);
            temporaryFooterEndFrame = time + TemporaryFooterFrameCount;
        }

        public void ShowTemporaryFooterError(string text)
        {
            Game.PlaySound("error");
            ShowTemporaryFooter(text);
        }

        public void SetSmallMenuOptionsText()
        {
            foreach (MenuOption menuOption in menuOptions)
            {
                menuOption.fontType = FontType.Small;
            }

            ySpacing = 8;
            cursorYOffset = 2;
        }

        // Spreads the options evenly down the space between their start and the help box. Short menus stop at a max spacing instead of filling it
        protected void SpreadOptionsToFillScreen()
        {
            const int maxSpacing = 12;
            if (menuOptions.Count == 0) return;
            int bottomY = GetFooterBorderY() - HelpBoxHeight - (startPrompt != "" ? StartBoxHeight : 0);
            ySpacing = Math.Clamp((bottomY - startPos.y) / menuOptions.Count, ySpacing, maxSpacing);
        }

        void MoveCursorY(int delta, string control)
        {
            // Menus without standard options (i.e. the skins grid) drive cursorY themselves
            if (menuOptions.Count == 0) return;
            int newCursorY = WrapIndex(cursorY, delta, menuOptions.Count, control);
            if (newCursorY != cursorY)
            {
                cursorY = newCursorY;
                Game.PlaySound("cursor");
            }
        }

        void ScrollCursorIntoView()
        {
            if (maxVisibleOptions <= 0) return;
            if (cursorY < optionsScrollOffset) optionsScrollOffset = cursorY;
            else if (cursorY >= optionsScrollOffset + maxVisibleOptions) optionsScrollOffset = cursorY - maxVisibleOptions + 1;
            optionsScrollOffset = Math.Clamp(optionsScrollOffset, 0, Math.Max(0, menuOptions.Count - maxVisibleOptions));
        }

        // Blinking up/down triangles showing there's more content to scroll to in that direction
        protected void DrawScrollCarets(int x, int upCaretY, int downCaretY, bool showUp, bool showDown)
        {
            if (time % 60 >= 30) return;

            if (showUp)
            {
                drawer.DrawPolygon(
                    [
                        new IntPoint(x - 4, upCaretY + 2),
                        new IntPoint(x + 4, upCaretY + 2),
                        new IntPoint(x, upCaretY - 2)
                    ],
                    SFML.Graphics.Color.White,
                    fill: true);
            }

            if (showDown)
            {
                drawer.DrawPolygon(
                    [
                        new IntPoint(x - 4, downCaretY - 2),
                        new IntPoint(x + 4, downCaretY - 2),
                        new IntPoint(x, downCaretY + 2)
                    ],
                    SFML.Graphics.Color.White,
                    fill: true);
            }
        }

        // Moves index by delta, wrapping around past either end of a list of the given count. Held repeats of the
        // control stop at the ends instead, so holding through a list doesn't fly past the end and loop around
        public static int WrapIndex(int index, int delta, int count, string control)
        {
            if (count <= 0) return 0;
            if (Game.input.IsRepeatPressed(control)) return Math.Clamp(index + delta, 0, count - 1);
            return ((index + delta) % count + count) % count;
        }

        public virtual void Update()
        {
            fairyCursor.Update();

            if (!areOptionsReadOnly)
            {
                if (Game.input.IsPressed(Control.MenuDown))
                {
                    MoveCursorY(1, Control.MenuDown);
                }
                else if (Game.input.IsPressed(Control.MenuUp))
                {
                    MoveCursorY(-1, Control.MenuUp);
                }
            }
            // Every frame rather than only on cursor moves, so menus that set cursorY or change options directly still scroll correctly
            ScrollCursorIntoView();

            if (Game.input.IsPressed(Control.MenuBack) && prevMenu != null)
            {
                OnBack();
                ChangeMenu(prevMenu);
            }
            else if (hasSaveDiscard && Game.input.IsPressed(Control.MenuSelectTertiary) && prevMenu != null)
            {
                DiscardAndGoBack();
            }

            if (menuOptions.Count > 0)
            {
                for (int i = 0; i < menuOptions.Count; i++)
                {
                    if (i == cursorY)
                    {
                        menuOptions[i].Update();
                        menuOptions[i].active = true;
                    }
                    else
                    {
                        menuOptions[i].time = 0;
                        menuOptions[i].active = false;
                    }
                }
            }

            UpdateTemporaryFooter();

            time++;
        }

        public virtual void Render()
        {
            if (backgroundTextureName != "")
            {
                drawer.DrawTexture(backgroundTextureName, 0, 0);
            }

            int visibleOptionCount = maxVisibleOptions > 0 ? Math.Min(maxVisibleOptions, menuOptions.Count - optionsScrollOffset) : menuOptions.Count;
            for (int i = 0; i < visibleOptionCount; i++)
            {
                menuOptions[optionsScrollOffset + i].Render(drawer, startPos.x, startPos.y + (i * ySpacing));
            }

            if (maxVisibleOptions > 0)
            {
                DrawScrollCarets(
                    Game.HalfClassicScreenW,
                    startPos.y - 5,
                    startPos.y + (maxVisibleOptions * ySpacing) + 2,
                    optionsScrollOffset > 0,
                    optionsScrollOffset + maxVisibleOptions < menuOptions.Count);
            }

            if (title != "") drawer.DrawText(title, Game.HalfClassicScreenW, TitleY, alignX: AlignX.Center, alignY: AlignY.Middle);
            if (topLine != "") drawer.DrawText(topLine, topLinePos.x, topLinePos.y, alignX: AlignX.Center, alignY: AlignY.Middle, fontType: FontType.Small);
            if (footer != "")
            {
                int footerY = !twoLineFooter ? OneLineFooterY
                    : isFooterOneLine ? TwoLineFooterY + TwoLineFooterOneLineOffsetY
                    : TwoLineFooterY;
                drawer.DrawText(Game.input.GetInputText(footer), Game.HalfClassicScreenW, footerY, alignX: AlignX.Center, alignY: AlignY.Middle, fontType: FontType.Small,
                    lineSpacing: 0);
            }
            if (startPrompt != "") RenderStartPrompt();
            string helpText = GetHelpText();
            if (helpText != "") RenderHelpBox(helpText);

            if (menuOptions.Count > 0 && !areOptionsReadOnly)
            {
                fairyCursor.Render(drawer, startPos.x - cursorXOff, startPos.y + ((cursorY - optionsScrollOffset) * ySpacing) + cursorYOffset, ZIndex.UIGlobal);
            }
        }

        public static void ChangeMenu(Menu? newMenu)
        {
            Menu? oldMenu = current;
            current = newMenu;
            if (oldMenu != newMenu)
            {
                oldMenu?.OnLeave();
                if (newMenu != null) newMenu.startPromptBlinkStartTime = newMenu.time;
            }
            Game.input.RestartRepeatDelay();
            if (newMenu is MainMenu)
            {
                MusicManager.main.PlayMainMenuMusic();
            }
        }

        public virtual void OnBack()
        {
        }

        // Whenever this stops being the current menu for any reason, including a submenu opening over it or the match ending under it
        protected virtual void OnLeave()
        {
        }

        protected void EnableSaveDiscard()
        {
            hasSaveDiscard = true;
            blocksMenuClose = true;
        }

        // For a model the menu edits in place: snapshots it now, so back keeps the edits and discard restores the snapshot.
        // Menus that persist the model (i.e. to a file) do that in OnBack
        protected void EnableSaveDiscard<T>(T model) where T : Shared.ISnapshotModel<T>
        {
            T snapshot = model.Clone();
            hasModelChanges = () => !model.ValueEquals(snapshot);
            discardModelChanges = () => model.CopyFrom(snapshot);
            EnableSaveDiscard();
        }

        protected virtual bool HasChanges()
        {
            return hasModelChanges?.Invoke() ?? false;
        }

        protected virtual void OnDiscard()
        {
            discardModelChanges?.Invoke();
        }

        void DiscardAndGoBack()
        {
            if (!HasChanges())
            {
                ChangeMenu(prevMenu);
                return;
            }

            ConfirmationMenu confirmationMenu = new ConfirmationMenu(this, () =>
            {
                OnDiscard();
                ChangeMenu(prevMenu);
            }, "Discard changes?");
            confirmationMenu.blocksMenuClose = true;
            ChangeMenu(confirmationMenu);
        }

        void UpdateTemporaryFooter()
        {
            if (temporaryFooterEndFrame > 0 && time >= temporaryFooterEndFrame)
            {
                RestoreFooter();
            }
        }
    }

    public class MenuPos
    {
        public int x;
        public int y;

        public MenuPos(int x, int y)
        {
            this.x = x;
            this.y = y;
        }
    }
}
