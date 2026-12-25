using Color = SFML.Graphics.Color;

namespace Royale2D
{
    public static class Colors
    {
        public static Color DebugRed = new Color(255, 0, 0, 128);
        public static Color DebugBlue = new Color(0, 0, 255, 128);
        public static Color DebugYellow = new Color(255, 255, 0, 128);
        public static Color DebugGreen = new Color(0, 255, 0, 128);
        public static Color DebugPurple = new Color(255, 0, 255, 128);
        public static Color DebugOrange = new Color(255, 128, 0, 128);
        public static Color DebugAllyDanger = new Color(180, 255, 0, 64);
        public static Color DebugAllyDangerOutline = new Color(180, 255, 0, 200);
        public static Color DebugEnemyDanger = new Color(255, 0, 110, 64);
        public static Color DebugEnemyDangerOutline = new Color(255, 0, 110, 200);

        public static Color StormColor = new Color(252, 186, 3, 84);
        public static Color AllyColor = new Color(0, 255, 180, 220);
        public static Color SelfIndicatorColor = new Color(255, 255, 255, 220);

        public static Color NeutralUnderLayerReveal = new Color(0, 0, 255, 128);
        public static Color AllyUnderLayerReveal = new Color(0, 255, 180, 128);
        public static Color EnemyUnderLayerReveal = new Color(255, 0, 0, 128);

        // Covers a frozen character when the frozen shader isn't available
        public static Color FrozenFallback = new Color(0, 160, 255, 120);

        public static Color BlueMailOutline = new Color(64, 128, 255);
        public static Color RedMailOutline = new Color(240, 48, 48);

        public static Color HealHealthGlow = new Color(255, 170, 200);
        public static Color HealMagicGlow = new Color(170, 255, 170);
        public static Color HealBothGlow = new Color(170, 210, 255);

        // Menu options whose settings differ from the defaults
        public static Color ModifiedSetting = new Color(255, 255, 128);
    }
}
