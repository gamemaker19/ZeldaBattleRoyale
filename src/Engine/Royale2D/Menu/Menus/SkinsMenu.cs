using SFML.Window;
using Color = SFML.Graphics.Color;

namespace Royale2D
{
    public class SkinsMenu : Menu
    {
        public int cursorX;
        public new int cursorY;
        // A null cell is an empty slot at the end of the last page
        public List<List<List<Skin?>>> skinGridPages = new List<List<List<Skin?>>>();
        public int skinGridPageIndex;
        public List<List<Skin?>> skinGrid => skinGridPages[skinGridPageIndex];
        public Skin cursorSkin => skinGridPages[skinGridPageIndex][cursorY][cursorX]!;

        public const int gridW = 20;
        public const int gridH = 24;
        public int gridRowCount;
        public int gridColCount;

        public MenuPos skinNamePos = new MenuPos(Game.HalfClassicScreenW, 43);
        public MenuPos leftArrowPos = new MenuPos(9, 114);
        public MenuPos rightArrowPos = new MenuPos(Game.ClassicScreenW - 9, 114);
        public SpriteInstance skinSprite;

        // Saved to options when leaving the menu (select or back)
        string selectedSkinName;
        HashSet<string> favoriteSkins;
        // Only kept while the menu is open. Matched against display names, ignoring case
        public string filterPrefix = "";
        public string filterContains = "";

        public SkinsMenu(Menu prevMenu) : base(prevMenu, twoLineFooter: true)
        {
            title = "SKINS";
            SetDefaultFooter($"{Control.MenuSelectPrimary}: Select, {Control.MenuSelectSecondary}: Favorite, {Control.MenuSelectTertiary}: Sort/Filter,\n" +
                $"{Control.MenuLeftBumper}/{Control.MenuRightBumper}: Prev/Next Page, {Control.MenuBack}: Back");

            gridRowCount = 6;
            gridColCount = 10;
            selectedSkinName = Options.main.skin;
            favoriteSkins = new HashSet<string>(Options.main.favoriteSkins);

            ApplySort();

            startPos = new MenuPos(29, 60);

            skinSprite = new SpriteInstance("char_idle_down");
        }

        // Rebuilds the grid in the current sort order and moves the cursor to the selected skin's page. Favorites only move to the front
        // here (on open or after a sort change), so toggling one doesn't reshuffle the grid under the cursor
        public void ApplySort()
        {
            bool isFiltering = filterPrefix != "" || filterContains != "";
            title = isFiltering ? "FILTERED SKINS" : "SKINS";
            List<string> order = GetSkinOrder();
            PopulateSkinGridPages(order);
            MoveCursorToSkin(selectedSkinName);
            if (isFiltering && !MatchesFilter(Assets.GetSkin(order[0]))) ShowTemporaryFooterError("No skins match the filter.");
        }

        bool MatchesFilter(Skin skin)
        {
            return skin.displayName.StartsWith(filterPrefix, StringComparison.OrdinalIgnoreCase)
                && skin.displayName.Contains(filterContains, StringComparison.OrdinalIgnoreCase);
        }

        // The default skin first, then favorites, then everything else, each in the current sort order. The default skin is left out of
        // a filter it doesn't match, unless nothing matches, so the grid is never empty
        List<string> GetSkinOrder()
        {
            List<Skin> favorites = [];
            List<Skin> others = [];
            foreach (string skinName in Assets.skins)
            {
                Skin skin = Assets.GetSkin(skinName);
                if (skin.isDefault || !MatchesFilter(skin)) continue;
                if (favoriteSkins.Contains(skinName)) favorites.Add(skin);
                else others.Add(skin);
            }

            Comparison<Skin> comparison = Options.main.skinSort switch
            {
                SkinSort.Tag => CompareByTag,
                SkinSort.Voices => CompareByVoices,
                _ => CompareByName,
            };
            favorites.Sort(comparison);
            others.Sort(comparison);

            List<string> order = [];
            if (MatchesFilter(Assets.GetSkin(Assets.DefaultSkinName)) || (favorites.Count == 0 && others.Count == 0)) order.Add(Assets.DefaultSkinName);
            order.AddRange(favorites.Select(skin => skin.name));
            order.AddRange(others.Select(skin => skin.name));
            return order;
        }

        static int CompareByName(Skin a, Skin b)
        {
            return StringComparer.OrdinalIgnoreCase.Compare(a.displayName, b.displayName);
        }

        // Untagged skins go last
        static int CompareByTag(Skin a, Skin b)
        {
            if (a.primaryTag == null || b.primaryTag == null)
            {
                if (a.primaryTag != b.primaryTag) return a.primaryTag == null ? 1 : -1;
            }
            else
            {
                int tagComparison = StringComparer.OrdinalIgnoreCase.Compare(a.primaryTag, b.primaryTag);
                if (tagComparison != 0) return tagComparison;
            }

            return CompareByName(a, b);
        }

        static int CompareByVoices(Skin a, Skin b)
        {
            if (a.voices.isEmpty != b.voices.isEmpty) return a.voices.isEmpty ? 1 : -1;
            return CompareByName(a, b);
        }

        public void PopulateSkinGridPages(List<string> skins)
        {
            int totalPages = (int)Math.Ceiling((double)skins.Count / (gridRowCount * gridColCount));
            skinGridPages = new List<List<List<Skin?>>>(totalPages);

            for (int pageIndex = 0; pageIndex < totalPages; pageIndex++)
            {
                List<List<Skin?>> gridPage = new List<List<Skin?>>(gridRowCount);
                for (int row = 0; row < gridRowCount; row++)
                {
                    int startIndex = pageIndex * gridRowCount * gridColCount + row * gridColCount;
                    List<Skin?> gridRow = new List<Skin?>(gridColCount);
                    for (int col = 0; col < gridColCount; col++)
                    {
                        int currentIndex = startIndex + col;
                        if (currentIndex < skins.Count)
                        {
                            gridRow.Add(Assets.GetSkin(skins[currentIndex]));
                        }
                        else
                        {
                            gridRow.Add(null);
                        }
                    }

                    gridPage.Add(gridRow);
                }

                skinGridPages.Add(gridPage);
            }
        }

        // Falls back to the default skin (always first) if the skin isn't listed, i.e. its folder was removed
        void MoveCursorToSkin(string skinName)
        {
            skinGridPageIndex = 0;
            cursorX = 0;
            cursorY = 0;
            for (int page = 0; page < skinGridPages.Count; page++)
            {
                for (int row = 0; row < gridRowCount; row++)
                {
                    for (int col = 0; col < gridColCount; col++)
                    {
                        if (skinGridPages[page][row][col]?.name == skinName)
                        {
                            skinGridPageIndex = page;
                            cursorY = row;
                            cursorX = col;
                            return;
                        }
                    }
                }
            }
        }

        public override void Update()
        {
            base.Update();

            int prevPageIndex = skinGridPageIndex;
            int prevCursorX = cursorX;
            int prevCursorY = cursorY;
            UpdateInput();
            if (skinGridPageIndex != prevPageIndex || cursorX != prevCursorX || cursorY != prevCursorY)
            {
                Game.PlaySound("cursor");
            }
        }

        void UpdateInput()
        {
            if (Game.input.IsPressed(Control.MenuLeft))
            {
                if (cursorX > 0)
                {
                    cursorX--;
                }
                else if (skinGridPageIndex > 0)
                {
                    skinGridPageIndex--;
                    cursorX = skinGrid[cursorY].Count - 1;
                }
            }
            else if (Game.input.IsPressed(Control.MenuRight))
            {
                if (cursorX < skinGrid[cursorY].Count - 1)
                {
                    cursorX++;
                    MoveOutOfEmptySlot(Direction.Left);
                }
                else if (skinGridPageIndex < skinGridPages.Count - 1)
                {
                    skinGridPageIndex++;
                    cursorX = 0;
                    MoveOutOfEmptySlot(Direction.Up);
                }
            }
            else if (Game.input.IsPressed(Control.MenuUp))
            {
                cursorY = WrapIndex(cursorY, -1, skinGrid.Count, Control.MenuUp);
                MoveOutOfEmptySlot(Direction.Left);
            }
            else if (Game.input.IsPressed(Control.MenuDown))
            {
                cursorY = WrapIndex(cursorY, 1, skinGrid.Count, Control.MenuDown);
                MoveOutOfEmptySlot(Direction.Left);
            }
            else if (Game.input.IsPressed(Control.MenuLeftBumper))
            {
                if (skinGridPageIndex > 0)
                {
                    skinGridPageIndex--;
                    cursorX = skinGrid[cursorY].Count - 1;
                }
                else
                {
                    cursorX = 0;
                }
            }
            else if (Game.input.IsPressed(Control.MenuRightBumper))
            {
                if (skinGridPageIndex < skinGridPages.Count - 1)
                {
                    skinGridPageIndex++;
                    cursorX = 0;
                    MoveOutOfEmptySlot(Direction.Up);
                }
                else
                {
                    cursorX = skinGrid[cursorY].Count - 1;
                    MoveOutOfEmptySlot(Direction.Left);
                }
            }
            else if (Game.input.IsPressed(Control.MenuSelectPrimary))
            {
                selectedSkinName = cursorSkin.name;
                OnBack();
                ChangeMenu(prevMenu);
            }
            else if (Game.input.IsPressed(Control.MenuSelectSecondary) && !cursorSkin.isDefault)
            {
                if (!favoriteSkins.Remove(cursorSkin.name))
                {
                    favoriteSkins.Add(cursorSkin.name);
                }
            }
            else if (Game.input.IsPressed(Control.MenuSelectTertiary))
            {
                ChangeMenu(new SkinSortMenu(this));
            }
            else if (Debug.main != null && !cursorSkin.isDefault &&
                (Game.input.IsKeyPressed(Keyboard.Key.LShift) || Game.input.IsKeyPressed(Keyboard.Key.RShift)))
            {
                RejectedSkins.Toggle(cursorSkin.name);
            }
        }

        public override void OnBack()
        {
            bool favoritesChanged = !favoriteSkins.SetEquals(Options.main.favoriteSkins);
            if (selectedSkinName == Options.main.skin && !favoritesChanged)
            {
                return;
            }

            Options.main.skin = selectedSkinName;
            if (favoritesChanged)
            {
                Options.main.favoriteSkins = favoriteSkins.ToList();
            }
            Options.main.SaveToFile();
        }

        public void MoveOutOfEmptySlot(Direction moveDir)
        {
            while (skinGridPages[skinGridPageIndex][cursorY][cursorX] == null)
            {
                if (moveDir == Direction.Left)
                {
                    if (cursorX > 0)
                    {
                        cursorX--;
                    }
                    else
                    {
                        cursorY--;
                        cursorX = skinGrid[cursorY].Count - 1;
                    }
                }
                else if (moveDir == Direction.Up)
                {
                    if (cursorY > 0)
                    {
                        cursorY--;
                    }
                }
            }
        }

        public override void Render()
        {
            base.Render();
            for (int y = 0; y < gridRowCount; y++)
            {
                for (int x = 0; x < gridColCount; x++)
                {
                    Skin? skin = skinGridPages[skinGridPageIndex][y][x];
                    if (skin == null) continue;

                    float cellX = startPos.x + x * gridW;
                    float cellY = startPos.y + y * gridH;
                    skinSprite.Render(
                        drawer,
                        cellX + gridW / 2,
                        cellY + gridH / 2,
                        ZIndex.UIGlobal,
                        tagsToHide: MainMenu.skinDrawTagsToHide,
                        overrideTexture: skin.previewTexture,
                        overrideSourceRect: skin.GetPreviewSourceRect(skinSprite.sprite.name));

                    if (favoriteSkins.Contains(skin.name))
                    {
                        DrawFavoriteMarker(cellX, cellY);
                    }

                    if (!skin.voices.isEmpty && Options.main.skinVoices)
                    {
                        DrawSoundMarker(cellX, cellY);
                    }

                    if (skin.name == selectedSkinName)
                    {
                        drawer.DrawRectWH(cellX, cellY, gridW, gridH, false, Color.Green, 1);
                    }

                    if (Debug.main != null && RejectedSkins.IsRejected(skin.name))
                    {
                        drawer.DrawLine(cellX, cellY, cellX + gridW, cellY + gridH, Color.Red, 1);
                        drawer.DrawLine(cellX + gridW, cellY, cellX, cellY + gridH, Color.Red, 1);
                    }
                }
            }
            drawer.DrawText(cursorSkin.displayName, skinNamePos.x, skinNamePos.y, AlignX.Center);

            // Drawn after the green selected box so it shows on top when they overlap
            drawer.DrawRectWH(startPos.x + cursorX * gridW, startPos.y + cursorY * gridH, gridW, gridH, false, Color.White, 1);

            if (time % 60 < 30)
            {
                if (skinGridPageIndex > 0)
                    drawer.DrawText("<", leftArrowPos.x, leftArrowPos.y, AlignX.Center);
                if (skinGridPageIndex < skinGridPages.Count - 1)
                    drawer.DrawText(">", rightArrowPos.x, rightArrowPos.y, AlignX.Center);
            }
        }

        // Above the skin sprites, which draw at UIGlobal
        static readonly Color SoundMarkerColor = new Color(192, 192, 192);
        static readonly Color SoundMarkerBorderColor = new Color(128, 128, 128);
        static readonly ZIndex FavoriteMarkerZIndex =ZIndex.FromLayerIndex(ZIndex.LayerIndexUIGlobal, ZIndex.LayerOffsetEverythingAbove);

        // A small triangle in the cell's top right corner
        void DrawSoundMarker(float cellX, float cellY)
        {
            const string Marker = "s";
            BitmapFont font = BitmapFont.FromFontType(FontType.Small);
            float right = cellX + gridW - 3;
            float bottom = cellY + gridH - 2;
            float w = font.GetTextWidth(Marker);
            float h = font.charHeight;
            // Outline thickness draws outside the rect
            drawer.DrawRectWH(right - w, bottom - h, w, h, true, Color.Black, 1, outlineColor: SoundMarkerBorderColor, zIndex: FavoriteMarkerZIndex);
            drawer.DrawText(Marker, right, bottom, AlignX.Right, AlignY.Bottom, FontType.Small, FavoriteMarkerZIndex, color: SoundMarkerColor);
        }

        void DrawFavoriteMarker(float cellX, float cellY)
        {
            int right = (int)cellX + gridW - 1;
            int top = (int)cellY + 1;
            drawer.DrawPolygon(
                [
                    new IntPoint(right - 5, top),
                    new IntPoint(right, top),
                    new IntPoint(right, top + 5)
                ],
                Color.Yellow,
                fill: true,
                FavoriteMarkerZIndex);
        }
    }
}
