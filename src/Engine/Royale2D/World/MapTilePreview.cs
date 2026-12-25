using SFML.Graphics;
using SFML.System;
using Shared;

namespace Royale2D
{
    // A 1:1 window of the main section's tiles (or the child section drawn there) around a map spot, drawn in screen space over the big minimap screens. Tiles only, no actors
    public class MapTilePreview : Drawable
    {
        const int TileSize = 8;
        const int Cols = 15;
        const int Rows = 11;
        const int Width = Cols * TileSize;
        const int Height = Rows * TileSize;
        const float TexCoordInsetOutputPixels = 0.1f;

        readonly World world;
        readonly Texture atlas;
        readonly Vertex[] vertices;
        readonly int maxLayerCount;
        readonly WorldSection[,] cellSections = new WorldSection[Rows, Cols];
        int quadCount;
        float texCoordInset;

        public MapTilePreview(World world)
        {
            this.world = world;
            atlas = world.mainSection.layers[0].tileGrid[0, 0].texture;
            maxLayerCount = world.sections.Where(s => s == world.mainSection || s.mainSectionChildPos != null).Max(s => s.layers.Count);
            vertices = new Vertex[maxLayerCount * Rows * Cols * 4];
        }

        // Centered on screenPos (where the spot shows on the minimap), clamped to stay on screen
        public void Render(Drawer drawer, Point mapPos, Point screenPos)
        {
            int x1 = Math.Clamp((int)MathF.Round(screenPos.x) - Width / 2, 1, Game.ScreenW - Width - 1);
            int y1 = Math.Clamp((int)MathF.Round(screenPos.y) - Height / 2, 1, Game.ScreenH - Height - 1);
            drawer.DrawRect(x1, y1, x1 + Width, y1 + Height, true, Color.Black, 1, Color.White);

            float outputPixelsPerScreenPixel = Game.highFidelity ? Game.GetLetterboxScale() : 1;
            texCoordInset = TexCoordInsetOutputPixels / MathF.Max(outputPixelsPerScreenPixel, 1);

            int cursorI = MyMath.Floor(mapPos.y / TileSize);
            int cursorJ = MyMath.Floor(mapPos.x / TileSize);
            int topI = cursorI - Rows / 2;
            int leftJ = cursorJ - Cols / 2;
            bool animateTiles = !Options.main.disableTileAnimations;

            WorldSection mainSection = world.mainSection;
            for (int row = 0; row < Rows; row++)
            {
                int i = topI + row;
                for (int col = 0; col < Cols; col++)
                {
                    int j = leftJ + col;
                    bool inMain = i >= 0 && i < mainSection.gridHeight && j >= 0 && j < mainSection.gridWidth;
                    cellSections[row, col] = inMain ? world.GetMainOrChildSectionAt(i, j) : mainSection;
                }
            }

            quadCount = 0;
            for (int layerIndex = 0; layerIndex < maxLayerCount; layerIndex++)
            {
                for (int row = 0; row < Rows; row++)
                {
                    for (int col = 0; col < Cols; col++)
                    {
                        WorldSection section = cellSections[row, col];
                        if (layerIndex >= section.layers.Count) continue;
                        TileData[,] tileGrid = section.layers[layerIndex].tileGrid;
                        int i = topI + row;
                        int j = leftJ + col;
                        if (section.mainSectionChildPos is GridCoords childPos)
                        {
                            i -= childPos.i;
                            j -= childPos.j;
                        }
                        if (i < 0 || i >= tileGrid.GetLength(0) || j < 0 || j >= tileGrid.GetLength(1)) continue;
                        TileData renderTile = animateTiles ? tileGrid[i, j].GetRenderTile() : tileGrid[i, j];
                        if (renderTile.isTransparent) continue;
                        AddQuad(x1 + col * TileSize, y1 + row * TileSize, renderTile.imageTopLeftPos.x, renderTile.imageTopLeftPos.y);
                    }
                }
            }
            if (quadCount > 0) drawer.DrawDrawable(this);

            float cursorX = x1 + (Cols / 2) * TileSize;
            float cursorY = y1 + (Rows / 2) * TileSize;
            drawer.DrawRect(cursorX - 1, cursorY - 1, cursorX + TileSize + 1, cursorY + TileSize + 1, false, Color.Black, 1);
            drawer.DrawRect(cursorX, cursorY, cursorX + TileSize, cursorY + TileSize, false, Color.White, 1);
        }

        void AddQuad(float x, float y, float tx, float ty)
        {
            int v = quadCount * 4;
            float tx1 = tx + texCoordInset;
            float ty1 = ty + texCoordInset;
            float tx2 = tx + TileSize - texCoordInset;
            float ty2 = ty + TileSize - texCoordInset;
            vertices[v] = new Vertex(new Vector2f(x, y), new Vector2f(tx1, ty1));
            vertices[v + 1] = new Vertex(new Vector2f(x, y + TileSize), new Vector2f(tx1, ty2));
            vertices[v + 2] = new Vertex(new Vector2f(x + TileSize, y + TileSize), new Vector2f(tx2, ty2));
            vertices[v + 3] = new Vertex(new Vector2f(x + TileSize, y), new Vector2f(tx2, ty1));
            quadCount++;
        }

        public void Draw(RenderTarget target, RenderStates states)
        {
            states.Texture = atlas;
            target.Draw(vertices, 0, (uint)quadCount * 4, PrimitiveType.Quads, states);
        }
    }
}
