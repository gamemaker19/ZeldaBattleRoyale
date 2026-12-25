namespace Royale2D
{
    // The playtest flags that matter most to decide on
    public static partial class PlaytestFlags
    {
        #region general balance

        // A fairy revive empties every bottled fairy at once, each healing in full, with the fairies coming out one after another
        // Set it to true to prevent cheesy 4-bottle fairy stats and never dying, which can be frustrating to fight.
        // Set it to false for game accuracy and expectation from players coming from ALTTP/Zelda in general.
        public static readonly bool ReviveUsesAllFairies = true;

        // Using a bottled fairy roots the character in place for half a second. A fairy revive doesn't
        // Set it to true to ensure using a fairy to heal is punishable by the opponent taking it, or being vulnerable
        // Set it to false to make it feel better/more responsive to the user
        public static readonly bool FairyReleaseLock = true;

        // Attack cancels a master sword pull until the fifth note of the jingle, when the pull anim starts moving
        // Set it to true to make pulling it feel more fair and forgiving to players if enemies are nearby
        // Set it to false to make pulling a commitment, not clutter UI, and nerf MS in general
        public static readonly bool MasterSwordPullCancelable = true;

        // Frames the pulled master sword is still held up before the character can move again. Was 240. 154 = ends with the jingle, 70 = cuts off its quiet tail
        // Set it to 240 for most game accuracy/flavor (and nerf MS in general), 70 for most responsiveness/forgivingness, and 154 for a middle ground
        public static readonly int MasterSwordPullEndHoldFrames = 197;

        // The pendant of courage stops hurt and punch flinches altogether. Off = it halves how long they last, so also how far they knock back
        // Set it to true if it's too ineffective for "rare" rank without hurt immunity, and false if the hurt immunity is too oppressive
        public static readonly bool PendantOfCourageBlocksFlinch = false;

        // Drinking a potion refills health slower than other heals, so drinking mid-fight is a bigger commitment
        // Set it to true if healing isn't punishable enough in the midst of battle
        public static readonly bool SlowPotionHeal = true;

        // Holding the item key to eat a heart piece or bottled fish roots the character in place with the food held up (char_consume).
        // Off = they can walk around while eating, with no anim
        // Set it to true to make quick healing in battle more punishable, and make battles more decisive and less frustrating for an aggressor
        // False to make things feel more responsive for the victim and to increase odds of survival. Note that Fortnite generally makes healing very vulnerable/slow
        public static readonly bool ConsumeAnim = true;

        // Frames the item key has to be held to eat a heart piece or bottled fish
        public static readonly int ConsumeFrames = 30;

        // Seconds a Hurricane Spin takes to drain a full magic meter. Was 8
        // Set it to 8 if Hurricane Spin is too weak/counterable
        public static readonly int HurricaneSpinFullMeterSeconds = 6;

        // A Hurricane Spin cuts through every bush in its way. Off = it bounces off the ones the sword hasn't swept over yet
        // Set it to true to make it feel smoother and better for farming bushes (also consistent with pegasus boots which plow right thru)
        // Set it to false if bushes should be some cover from it, or if it's too good at farming or chasing
        public static readonly bool HurricaneSpinCutsThroughBushes = true;

        // Pixels a boomerang or hookshot stun knocks the victim back. Was 30. 0 = no knockback, 15 = half
        // Set it to 0 if it's hard to reach stunned players quickly. Set it to 30 if easily getting hit when stunned is frustrating
        public static readonly int StunKnockbackDist = 20;

        // How much a spin attack deals compared to the sword's slash. Fighter's sword spins deal 1 heart either way
        // Double makes charging a spin worth the risk of being hit out of it, but a tempered or golden sword spin can be brutal, especially if cornered or in hurricane spin
        // PlusHalfHeart keeps spins a small bonus, but is less game accurate (though sword damage values in general aren't, either) and makes a spin even less worthwile
        // If hurricane spin is a problem specifically, that could get the reduction only, at the cost of inconsistency
        public static readonly ChargedDamageMode SpinAttackDamage = ChargedDamageMode.Double;

        // How much each hit of a hurricane spin deals compared to the sword's slash, separate from SpinAttackDamage
        // PlusHalfHeart tones down its repeated hits if they're oppressive, at the cost of it no longer matching a normal spin
        public static readonly ChargedDamageMode HurricaneSpinDamage = ChargedDamageMode.Double;

        // How much a charged arrow deals compared to a normal one. Charged wooden arrows deal 1 heart either way
        // Double makes charging worth standing still for, but charged silver arrows can be brutal from range
        // PlusHalfHeart keeps charging a small bonus, mostly for the faster shot
        // For consistency, ideally should match SpinAttackDamage
        public static readonly ChargedDamageMode ChargedArrowDamage = ChargedDamageMode.Double;

        // BotW-style one shot protection: a hit that would kill from full health leaves half a heart instead. Off in matches that start with 1 heart
        // Set it to true if dying from full health to one big hit, i.e. a golden sword spin, feels unfair
        public static readonly bool OneShotProtection = true;

        // When the flute plays its long song instead of the short one to call the bird
        // The long song makes it harder to spam constantly flying away, not fighting and buying time, but can feel slow and tedious to use
        // Making it short every time or always after first long call might not be that imbalanced, if hijacking it is relatively easy
        public static readonly FlutePrimeMode FlutePriming = FlutePrimeMode.EveryPickup;

        // Magic powder turns a fighter's sword on the ground into a fighter's shield, and back. A flag since fewer swords lying around could be
        // frustrating for players who can't find a weapon, but on the flip side, magic powder has more use and can give holders more sword oppertunities
        public static readonly bool PowderSwapsSwordAndShield = true;

        #endregion

        #region roll

        // Roll fatigue is a hidden counter, updated each time a roll starts. A roll started within RollRapidFrames of the cooldown running out
        // adds 1. A later one takes off 1, plus 1 more per RollFatigueRecoveryFrames waited past that
        public static readonly int RollRapidFrames = 30;
        public static readonly int RollFatigueRecoveryFrames = 30;

        // Most invulnerable ticks a roll can have at each fatigue (the last entry covers any higher fatigue), trimmed evenly off both ends
        // of the phase's window. Rolls last 20 ticks, so 20 = no limit, 0 = fully hittable. This is what makes spam rolling in a fight risky,
        // while rolling to get around, with no one to dodge, costs nothing
        public static readonly int[] RollFatigueMaxIntangibleTicks = [20, 8, 0];

        // A roll's phase is the inventory weight level (0-4, the average rarity of the active slots), plus its fatigue past the first 2,
        // capped at the last one. So weight sets where a rested character starts, and rapid rolls move it further
        public static readonly RollPhase[] RollPhases =
        [
            new()
            {
                cooldownFrames = 10,
                startSpeedPercents = [50, 75, 100, 100],
                endSpeedPercents = [100, 100, 75, 50],
                vulnerableTicksStart = 0,
                vulnerableTicksEnd = 2,
                recoveryFrames = 1,
            },
            new()
            {
                cooldownFrames = 15,
                startSpeedPercents = [50, 75, 100, 100],
                endSpeedPercents = [100, 100, 75, 50],
                vulnerableTicksStart = 1,
                vulnerableTicksEnd = 3,
                recoveryFrames = 1,
            },
            new()
            {
                cooldownFrames = 20,
                startSpeedPercents = [50, 75, 100, 100],
                endSpeedPercents = [100, 75, 50, 25],
                vulnerableTicksStart = 2,
                vulnerableTicksEnd = 4,
                recoveryFrames = 1,
            },
            new()
            {
                cooldownFrames = 25,
                startSpeedPercents = [50, 75, 100, 100],
                endSpeedPercents = [100, 75, 50, 25],
                vulnerableTicksStart = 3,
                vulnerableTicksEnd = 4,
                recoveryFrames = 1,
            },
            new()
            {
                cooldownFrames = 30,
                startSpeedPercents = [50, 75, 100, 100],
                endSpeedPercents = [100, 75, 50, 25],
                vulnerableTicksStart = 4,
                vulnerableTicksEnd = 4,
                recoveryFrames = 1,
            },
        ];

        // With Roll off, weight slows walking, dashing and swimming instead of rolls: percent of normal speed at each weight level, the
        // same levels as the roll phases a rested character starts in. All 100 = no effect
        // Use this if master sword and high inventory holders are oppressive in late game
        // Don't use this if preferring game accuracy (nothing slowed walk speed in the OG game)
        public static readonly int[] NoRollWeightSpeedPercents = [100, 100, 100, 100, 100];

        // Rolling doesn't dodge these, even while intangible. Bombs include land mines, and a character's own bombs hit them too
        // Make these true if dodging them makes the attack useless. If bombos is true, then bombs should be true too if consistency is valued
        // Make them false for roll consistency, a player may not understand why they couldn't dodge one of these and may die a frustrating death.
        // 
        public static readonly bool BombBlastsHitRolling = true;
        public static readonly bool SuperBombBlastsHitRolling = true;
        public static readonly bool EtherHitsRolling = true;
        public static readonly bool BombosBlastsHitRolling = true;

        // Percent of medium and hard bots that spam rolls in fights, every time the cooldown allows and they have no attack to make that frame.
        // Easy bots never do. More of a personality than a skill, to demonstrate how annoying it would feel to fight a roll spammer,
        // since spamming soon leaves their rolls fully hittable (see roll fatigue)
        public static readonly int MediumBotCombatRollSpamPercent = 15;
        public static readonly int HardBotCombatRollSpamPercent = 30;

        // With Roll and Action on the same input, moving forward over a field item rolls instead of picking it up. Standing still still picks up
        // Requires playtesting in lategame big loot drops to see the verdict
        public static readonly bool RollOverFieldItems = true;

        #endregion

        #region pickups

        // No rupee, arrow, heart or magic pickup fades away. Off = only loot, from a crystal, a death or a toss, stays
        // NOTE: crystal drops currently don't fade. Decide if we should change that too...
        // false = more game accurate, can help with perf by preventing lingering actors
        // true = more balanced in the sense of allowing underdogs to make a comeback, preventing snowballing, and making supplies easier to come by
        public static readonly bool PickupsNeverFade = false;

        // Pickups of a full resource stay on the ground. Rupees and arrows take only what fits, leaving the rest. Chest and shop items aren't pickups, so they're unaffected
        // true = more balanced in the sense of allowing underdogs to make a comeback, preventing snowballing/hoarding through denial, and making supplies easier to come by
        // false = makes snowballing/MS worse, but more game accurate
        public static readonly bool HealthPickupsNeedRoom = true;
        public static readonly bool MagicPickupsNeedRoom = true;
        public static readonly bool RupeePickupsNeedRoom = true;
        public static readonly bool ArrowPickupsNeedRoom = true;

        #endregion

        #region UI

        // Everyone sees the health and magic of enemies holding a revealed master sword or the triforce, like with the Pendant of Wisdom. Still hidden in bushes and under the magic cape
        // Set it to true to make ganging up on a holder more inviting, since their progress shows, and to help nerf MS and triforce in general
        // Set it to false for less clutter, which is hard for new players to understand, and to keep the Pendant of Wisdom more useful
        public static readonly bool RevealLegendaryHolderHealth = false;

        // Default of the Skin Voices option, for players without it in their options file yet
        // Set it to true to make players amused or LOL on occasion. (Only a few skins support it so the odds of running into it are low for any one match)
        // Set it to false to avoid annoying or surprising users and to match the SNES 16-bit tone
        // A middle ground option could be to apply it only to the player's skin
        public static readonly bool SkinVoicesOnByDefault = true;

        // Default of the option to toss the selected item when picking up or buying one with no room, for players without it in their options file yet
        // Set it to true for more fluid item swapping, especially in late game with big loot piles. Fortnite does this
        // Set it to false to avoid downside: roll bind/pegasus boots conflicts, auto-drop can lead to accidents like tossing away something to an inaccessible location/state, etc
        public static readonly bool SwapItemsWhenFullOnByDefault = true;

        #endregion
    }

    public class RollPhase
    {
        // From when the recovery ends
        public int cooldownFrames;
        // Percent of the roll's full speed on each of its first ticks, and on each of its last ticks (the last entry is the roll's very last
        // tick). Full speed in between. Empty = no slowdown
        public int[] startSpeedPercents = [];
        public int[] endSpeedPercents = [];
        // Ticks at the start and end of the roll that can be hit. Every tick between them is intangible
        public int vulnerableTicksStart;
        public int vulnerableTicksEnd;
        // Frames a finished roll leaves the character standing still, unable to act and open to hits. 0 = none
        public int recoveryFrames;
    }

    public enum ChargedDamageMode
    {
        // Twice the uncharged attack's damage
        Double,
        // The uncharged attack's damage plus half a heart
        PlusHalfHeart,
    }

    // Which flute songs are the long one rather than the short one. Either song calls the bird when it ends
    public enum FlutePrimeMode
    {
        // The first song, and the first after each time the bird carries you. A bird that misses leaves the next song short
        EveryPickup,
        // Only the flute's first song, like LTTP
        Once,
        // None, every song is short
        Never,
    }
}
