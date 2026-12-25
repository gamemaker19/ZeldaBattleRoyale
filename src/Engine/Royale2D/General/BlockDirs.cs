namespace Royale2D
{
    public enum BlockDir { None, Facing, Up, Down, Left, Right, Any }

    // Which way a sprite's sword and shield face, for sword clashes and shield blocks. Dirs are sprite-local: a _right sprite
    // flipped to face left has Left/Right swapped at runtime (see Character.GetSwordBlockDir)
    public struct BlockDirs
    {
        public BlockDir sword;  // Melee only
        public BlockDir shield; // Melee and projectiles

        public BlockDirs(BlockDir sword, BlockDir shield)
        {
            this.sword = sword;
            this.shield = shield;
        }
    }

    // Keyed by full sprite name. Could move into sprite data and the editor later
    public static class BlockDirTable
    {
        // Unlisted sprites can't clash with their sword, and hold their shield facing forward
        public static readonly BlockDirs Default = new(BlockDir.None, BlockDir.Facing);

        // Sword sprites hold the shield to the side: left when swinging down, right when swinging up, and out of the way when swinging right
        static readonly Dictionary<string, BlockDirs> rows = new()
        {
            ["char_sword_down"] = new(BlockDir.Down, BlockDir.Left),
            ["char_sword_up"] = new(BlockDir.Up, BlockDir.Right),
            ["char_sword_right"] = new(BlockDir.Right, BlockDir.None),

            ["char_poke_down"] = new(BlockDir.Down, BlockDir.Left),
            ["char_poke_up"] = new(BlockDir.Up, BlockDir.Right),
            ["char_poke_right"] = new(BlockDir.Right, BlockDir.None),

            ["char_spin_charge_down"] = new(BlockDir.Down, BlockDir.Left),
            ["char_spin_charge_up"] = new(BlockDir.Up, BlockDir.Right),
            ["char_spin_charge_right"] = new(BlockDir.Right, BlockDir.None),

            ["char_spin_down"] = new(BlockDir.Any, BlockDir.None),
            ["char_spin_up"] = new(BlockDir.Any, BlockDir.None),
            ["char_spin_right"] = new(BlockDir.Any, BlockDir.None),
            ["char_spin_left"] = new(BlockDir.Any, BlockDir.None),

            ["char_dash_down"] = new(BlockDir.Down, BlockDir.Facing),
            ["char_dash_up"] = new(BlockDir.Up, BlockDir.Facing),
            ["char_dash_right"] = new(BlockDir.Right, BlockDir.Facing),
        };

        // _move sprites use their base sprite's row unless they have their own
        public static BlockDirs Get(string spriteName)
        {
            if (rows.TryGetValue(spriteName, out BlockDirs blockDirs)) return blockDirs;
            if (spriteName.EndsWith("_move") && rows.TryGetValue(spriteName[..^"_move".Length], out blockDirs)) return blockDirs;
            return Default;
        }

        // Takes world space dirs
        public static bool FaceEachOther(BlockDir a, BlockDir b)
        {
            if (a == BlockDir.None || b == BlockDir.None) return false;
            if (a == BlockDir.Any || b == BlockDir.Any) return true;
            return a == Opposite(b);
        }

        public static BlockDir Opposite(BlockDir dir)
        {
            return dir switch
            {
                BlockDir.Up => BlockDir.Down,
                BlockDir.Down => BlockDir.Up,
                BlockDir.Left => BlockDir.Right,
                BlockDir.Right => BlockDir.Left,
                _ => dir,
            };
        }
    }
}
