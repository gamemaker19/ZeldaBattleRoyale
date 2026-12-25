using SFML.Graphics;
using Shared;

using Color = SFML.Graphics.Color;

namespace Royale2D
{
    // Shows a map's full screen minimap over a menu while the map control is held. A map this client doesn't have has no preview
    public class MapPreview
    {
        static readonly ZIndex BackgroundZIndex = new ZIndex(ZIndex.LayerIndexUIGlobal, ZIndex.LayerOffsetEverythingAbove + 1, 0, 0);
        static readonly ZIndex ImageZIndex = new ZIndex(ZIndex.LayerIndexUIGlobal, ZIndex.LayerOffsetEverythingAbove + 2, 0, 0);
        static readonly string FooterHint = $"{Control.Map}: Map Preview, ";

        string mapName = "";
        MapWorkspace? map;
        Texture? texture;
        MinimapModel? model;
        bool isShown;

        public bool hasPreview => map != null;
        // Goes ahead of a footer's other controls
        public string footerHint => hasPreview ? FooterHint : "";

        // Cheap to call every frame: only does anything when the map changes
        public void SetMap(string mapName)
        {
            if (mapName == this.mapName) return;
            UnloadImage();
            this.mapName = mapName;
            map = Assets.maps.GetValueOrDefault(mapName);
        }

        // The image loads on the first hold, so menus that are never previewed don't pay for it
        public void Update(bool canShow)
        {
            isShown = canShow && map != null && Game.input.IsHeld(Control.Map);
            if (isShown && texture == null)
            {
                texture = Assets.LoadTexture(map!.minimapImageFilePath);
                model = ExportedFile.DeserializeJson<MinimapModel>(map.minimapFilePath);
            }
        }

        public void Render(Drawer drawer)
        {
            if (!isShown || texture == null || model == null) return;
            drawer.DrawRectWH(0, 0, Game.ClassicScreenW, Game.ScreenH, true, Color.Black, 0, zIndex: BackgroundZIndex);
            drawer.DrawTexture(texture, 0, 0, ImageZIndex,
                xScale: model.overrideScaleX == 0 ? 1 : model.overrideScaleX,
                yScale: model.overrideScaleY == 0 ? 1 : model.overrideScaleY);
        }

        // For when the menu is left. The map stays set, so the image just loads again on the next hold
        public void UnloadImage()
        {
            texture?.Dispose();
            texture = null;
            model = null;
            isShown = false;
        }
    }
}
