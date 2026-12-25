namespace Royale2D
{
    // Gameplay and design switches kept working both ways until playtesting decides what ships. New ones go here too, so they're easy to round up
    public static partial class PlaytestFlags
    {
        #region general balance

        // Like LTTP, the Byrna ring hurts enemies it touches
        public static readonly bool BryanaRingDamagesEnemies = true;

        // Whether resting cane blocks also stop the creator's and allies' projectiles
        public static readonly bool CaneBlockBlocksAlliedProjectiles = false;

        // Bombos spirals flames out before its explosions (see BombosState.explosionDelayFrames)
        public static readonly bool BombosFlameSpiral = false;

        // Master sword kills to reach level 2, by starting players (bots included): 1-20, 21-40, ... 81+. Kept in sync with the website's swords page
        public static readonly int[] MasterSwordLevel2KillsChart = [2, 3, 4, 5, 6];

        // Level 3 takes this many times level 2's kills on top of them
        public static readonly int MasterSwordLevel3KillsMultiplier = 2;

        // Attack stops drinking a potion early, keeping only what it refilled so far. Stopping during the start anim keeps the potion
        public static readonly bool PotionCancelable = true;

        // Drinking a potion first holds the full bottle up for a second (char_potion_start) before the drink and refill start
        public static readonly bool PotionStartAnim = true;

        // Frames a bow charge can be held before the arrow fires on its own. Charging takes 60
        public static readonly int BowChargeMaxHoldFrames = 60 * 5;

        // Seconds from a crystal drop's announcement to it landing, by crystal drop rate
        public static readonly int CrystalDropWarningSecondsLow = 60;
        public static readonly int CrystalDropWarningSecondsNormal = 45;
        public static readonly int CrystalDropWarningSecondsHigh = 30;

        // Spin attacks also hit with LTTP's big box all around the spinner for the whole spin, as well as the sword's own hitboxes. Game-accurate, but
        // hard to dodge in pvp
        public static readonly bool SpinAttackSurroundHitbox = false;

        // Pressing a direction early in an item use (bow, boomerang, rods, hookshot, shield) turns the character that way
        public static readonly PivotMode Pivot = PivotMode.Off;

        #endregion

        #region roll

        // Rolling or pegasus dashing into a frozen enemy shatters them
        public static readonly bool RollAndDashShatterFrozen = true;

        #endregion

        #region pickups

        // Collecting a moon pearl while holding one takes only what tops the held one up, leaving the rest. Off = the rest is discarded
        public static readonly bool MoonPearlPickupsNeedRoom = true;

        // A held moon pearl with at least this many seconds left can't pick up another, so pearls aren't spam collected for tiny top ups
        public static readonly int MoonPearlPickupMaxHeld = 96;

        #endregion

        #region UI

        // Ally outlines on non-character actors (see RelationRendering)
        public static readonly bool RelationOutlines = true;

        // Under-roof silhouettes colored by relation. Off = every silhouette is the neutral blue
        public static readonly bool RelationSilhouetteColors = false;

        // Gladiator shows master sword holders, over their heads and on the minimap, like other modes do. The triforce is always shown
        public static readonly bool GladiatorRevealsMasterSword = false;

        // The compass's arrow on the screen edge only shows while it's the selected item. Its minimap reveals don't need it selected
        public static readonly bool CompassNavNeedsSelected = true;

        // Moon pearl mode shows enemies on the minimaps once this many players or fewer are left
        public static readonly int MoonPearlEnemiesOnMinimapPlayersLeft = 100;

        // Field items (swords, bows, etc) and heart, rupee, arrow and magic pickups on the ground always draw under characters and other actors,
        // to cut clutter. Off = they sort in front or behind by where they meet the ground, like other actors
        // Downside: small skins can hide below field items
        public static readonly bool FieldItemsDrawBelowActors = true;
        public static readonly bool CollectablesDrawBelowActors = true;

        #endregion
    }

    public enum PivotMode
    {
        Off,
        AnyDirection,
        TurnAroundOnly,
    }
}
