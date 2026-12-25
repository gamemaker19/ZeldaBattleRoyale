using SFML.Graphics.Glsl;
using Color = SFML.Graphics.Color;

namespace Royale2D
{
    // Fills a sprite's shape with one color. Drawer is deferred and applies shader uniforms at draw time, so each color needs its own cached ShaderInstance
    public static class SilhouetteShader
    {
        public const string ShaderName = "silhouette";
        static readonly Dictionary<uint, ShaderInstance?> cache = new Dictionary<uint, ShaderInstance?>();

        // Null if shaders are unsupported
        public static ShaderInstance? Get(Color color)
        {
            uint key = color.ToInteger();
            if (cache.TryGetValue(key, out ShaderInstance? shaderInstance))
            {
                return shaderInstance;
            }

            shaderInstance = Assets.CreateShaderInstance(ShaderName);
            shaderInstance?.SetUniform("color", new Vec4(color));
            cache[key] = shaderInstance;
            return shaderInstance;
        }
    }
}
