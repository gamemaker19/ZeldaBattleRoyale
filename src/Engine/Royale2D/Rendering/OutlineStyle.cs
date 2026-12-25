using Color = SFML.Graphics.Color;

namespace Royale2D
{
    // Always get styles via Get(), which caches them
    public class OutlineStyle
    {
        static readonly Dictionary<uint, OutlineStyle?> cache = new Dictionary<uint, OutlineStyle?>();

        public ShaderInstance shaderInstance;
        public float thickness;

        OutlineStyle(ShaderInstance shaderInstance, float thickness)
        {
            this.shaderInstance = shaderInstance;
            this.thickness = thickness;
        }

        // Returns null if shaders are unsupported, in which case the outline is simply not drawn
        public static OutlineStyle? Get(Color color)
        {
            uint key = color.ToInteger();
            if (cache.TryGetValue(key, out OutlineStyle? style))
            {
                return style;
            }

            ShaderInstance? shaderInstance = SilhouetteShader.Get(color);
            if (shaderInstance != null)
            {
                style = new OutlineStyle(shaderInstance, 1);
            }

            cache[key] = style;
            return style;
        }
    }
}
