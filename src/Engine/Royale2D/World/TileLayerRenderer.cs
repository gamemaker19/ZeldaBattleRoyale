using SFML.Graphics;
using SFML.System;
using Shared;

namespace Royale2D
{
    // Rebuilds one quad per visible non-transparent tile every frame, straight from the tileset atlas, so tile transforms and animations need no extra bookkeeping
    public class TileLayerRenderer
    {
        const int TileSize = 8;
        // Pulls texcoords slightly inside each tile, so imprecise GPUs rounding at tile edges under a sub-pixel camera don't sample neighboring atlas tiles (color bleeding seams).
        // Measured in output pixels, since in high fidelity a fixed texel inset would get magnified into visibly narrower edge texels
        const float TexCoordInsetOutputPixels = 0.1f;
        float texCoordInset;

        public TileData[,] tileGrid;
        public int layerIndex;

        // Drawn past the section edges wherever the view goes past them (screen shake, sections smaller than the view) so it doesn't reveal black
        TileData? backgroundTile;
        readonly TileQuads tileQuads;
        readonly TileQuads backgroundQuads;

        public TileLayerRenderer(TileData[,] tileGrid, int layerIndex, bool isBaseLayer)
        {
            this.tileGrid = tileGrid;
            this.layerIndex = layerIndex;
            if (isBaseLayer) backgroundTile = FindBackgroundTile(tileGrid);

            int maxVisibleRows = Math.Min(MyMath.DivideRoundUp(Game.ScreenH, TileSize) + 1, tileGrid.GetLength(0));
            int maxVisibleCols = Math.Min(MyMath.DivideRoundUp(Game.ScreenW, TileSize) + 1, tileGrid.GetLength(1));
            // Assumes the map's tileset was packed into a single atlas
            Texture atlas = tileGrid[0, 0].texture;
            tileQuads = new TileQuads(atlas, maxVisibleRows * maxVisibleCols);
            backgroundQuads = new TileQuads(atlas, 0);
        }

        // Prefers a corner tile, which in small rooms is usually wall filler that blends in when tiled past the edge
        static TileData? FindBackgroundTile(TileData[,] tileGrid)
        {
            int lastI = tileGrid.GetLength(0) - 1;
            int lastJ = tileGrid.GetLength(1) - 1;
            TileData[] corners = [tileGrid[0, 0], tileGrid[0, lastJ], tileGrid[lastI, 0], tileGrid[lastI, lastJ]];
            foreach (TileData corner in corners)
            {
                if (!corner.isTransparent) return corner;
            }

            for (int i = 0; i <= lastI; i++)
            {
                for (int j = 0; j <= lastJ; j++)
                {
                    bool isEdge = i == 0 || i == lastI || j == 0 || j == lastJ;
                    if (isEdge && !tileGrid[i, j].isTransparent) return tileGrid[i, j];
                }
            }
            return null;
        }

        public void Render(Drawer drawer, SFML.Graphics.View view, WorldSectionLayer worldSectionLayer)
        {
            Rect viewRect = Rect.CreateWH(view.Center.X - view.Size.X / 2, view.Center.Y - view.Size.Y / 2, view.Size.X, view.Size.Y);

            int rows = tileGrid.GetLength(0);
            int cols = tileGrid.GetLength(1);
            GridRect cameraGridRect = new GridRect(
                MyMath.Floor(viewRect.y1 / TileSize),
                MyMath.Floor(viewRect.x1 / TileSize),
                MyMath.Floor(viewRect.y2 / TileSize),
                MyMath.Floor(viewRect.x2 / TileSize)
            );

            // Only fills past the section edges when the view actually goes past them
            bool viewExceedsGrid = cameraGridRect.i1 < 0 || cameraGridRect.j1 < 0 || cameraGridRect.i2 >= rows || cameraGridRect.j2 >= cols;
            bool drawBackground = backgroundTile != null && viewExceedsGrid;
            if (!drawBackground)
            {
                cameraGridRect.i1 = MyMath.ClampMin0(cameraGridRect.i1);
                cameraGridRect.j1 = MyMath.ClampMin0(cameraGridRect.j1);
                cameraGridRect.i2 = MyMath.ClampMax(cameraGridRect.i2, rows - 1);
                cameraGridRect.j2 = MyMath.ClampMax(cameraGridRect.j2, cols - 1);
            }

            tileQuads.Clear();
            backgroundQuads.Clear();
            if (cameraGridRect.i1 > cameraGridRect.i2 || cameraGridRect.j1 > cameraGridRect.j2) return;

            float canvasW = drawer.renderTexture.Size.X;
            float outputWidth = Game.highFidelity ? canvasW * Game.GetLetterboxScale() : canvasW;
            float outputPixelsPerWorldUnit = outputWidth / view.Size.X;
            texCoordInset = TexCoordInsetOutputPixels / MathF.Max(outputPixelsPerWorldUnit, 1);

            bool showHitboxes = Debug.main?.showHitboxes == true;
            // Checked per render rather than at world load so toggling the option applies instantly
            bool animateTiles = !Options.main.disableTileAnimations;

            for (int i = cameraGridRect.i1; i <= cameraGridRect.i2; i++)
            {
                for (int j = cameraGridRect.j1; j <= cameraGridRect.j2; j++)
                {
                    bool inGrid = i >= 0 && i < rows && j >= 0 && j < cols;
                    TileData tileData = inGrid ? tileGrid[i, j] : backgroundTile!;

                    if (showHitboxes && inGrid)
                    {
                        new TileInstance(worldSectionLayer, tileData, i, j).Render(drawer);
                    }

                    TileData renderTile = animateTiles ? tileData.GetRenderTile() : tileData;
                    if (renderTile.isTransparent) continue;

                    AddQuad(inGrid ? tileQuads : backgroundQuads, j * TileSize, i * TileSize, renderTile.imageTopLeftPos.x, renderTile.imageTopLeftPos.y);
                }
            }

            if (tileQuads.count > 0)
            {
                drawer.DrawDrawable(tileQuads, ZIndex.FromLayerIndex(layerIndex, ZIndex.LayerOffsetTile));
            }
            if (backgroundQuads.count > 0)
            {
                // A layer up, so it covers anything going past the section edges like the walls and ceilings of the layer above do
                drawer.DrawDrawable(backgroundQuads, ZIndex.FromLayerIndex(layerIndex + 1, ZIndex.LayerOffsetTile));
            }
        }

        void AddQuad(TileQuads quads, float x, float y, float tx, float ty)
        {
            float tx1 = tx + texCoordInset;
            float ty1 = ty + texCoordInset;
            float tx2 = tx + TileSize - texCoordInset;
            float ty2 = ty + TileSize - texCoordInset;
            quads.Add(
                new Vertex(new Vector2f(x, y), new Vector2f(tx1, ty1)),
                new Vertex(new Vector2f(x, y + TileSize), new Vector2f(tx1, ty2)),
                new Vertex(new Vector2f(x + TileSize, y + TileSize), new Vector2f(tx2, ty2)),
                new Vertex(new Vector2f(x + TileSize, y), new Vector2f(tx2, ty1))
            );
        }

        class TileQuads(Texture atlas, int initialCapacity) : Drawable
        {
            Vertex[] vertices = new Vertex[initialCapacity * 4];
            public int count;

            public void Clear()
            {
                count = 0;
            }

            public void Add(Vertex topLeft, Vertex bottomLeft, Vertex bottomRight, Vertex topRight)
            {
                int v = count * 4;
                if (v == vertices.Length)
                {
                    Array.Resize(ref vertices, Math.Max(vertices.Length * 2, 1024));
                }
                vertices[v] = topLeft;
                vertices[v + 1] = bottomLeft;
                vertices[v + 2] = bottomRight;
                vertices[v + 3] = topRight;
                count++;
            }

            public void Draw(RenderTarget target, RenderStates states)
            {
                states.Texture = atlas;
                target.Draw(vertices, 0, (uint)count * 4, PrimitiveType.Quads, states);
            }
        }
    }
}
