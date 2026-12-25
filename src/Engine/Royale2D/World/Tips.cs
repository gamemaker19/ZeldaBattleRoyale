using Shared;

namespace Royale2D
{
    public class Tips
    {
        readonly NetcodeSafeRng rng;
        readonly List<List<string>> tips;
        readonly Dictionary<string, List<string>> tileClumpKeyToTip = new Dictionary<string, List<string>>();

        public Tips(World world, NetcodeSafeRng rng, List<List<string>> mapTips)
        {
            this.rng = rng;
            tips = Debug.main?.forceTips ?? [.. generalTips, .. conditionalTips.Where(ct => ct.applies(world)).Select(ct => ct.tip), .. mapTips];
        }

        public List<string> GetTip(TileClumpInstance tci)
        {
            string key = tci.GetKey();
            if (!tileClumpKeyToTip.ContainsKey(key))
            {
                tileClumpKeyToTip[key] = tips.GetRandomElement(rng);
            }
            return tileClumpKeyToTip[key];
        }

        public List<string> GetRandomTip()
        {
            return tips.GetRandomElement(rng);
        }

        // Read from the Book of Mudora, the ad refills no magic and this one refills all of it. Declared before generalTips, which
        // would otherwise get them as null
        public static readonly List<string> MorshuAdTip = [ "Lamp oil, rope, bombs? You want it?", "It's yours, my friend, as long as you have enough rubies!\n-Ad sponsored by Morshu"];
        public static readonly List<string> FullMagicTip = [ "Occasionally, reading a Book of Mudora page will refill ALL your magic. TA-DA!"];

        // Tips true on any map. Map specific ones go in map.json. Each string is one dialog page and must fit on it: after any change,
        // run node src/Engine/build/check_tips.js
        static readonly List<List<string>> generalTips =
        [
            [ "The mirror shield will reflect all energy-based projectiles back at the user!" ],
            [ "Unlike the Red and Mirror Shield, the Blue Shield can't block energy-based projectiles." ],
            [ "Flippers are required in your inventory to swim in deep water." ],
            [ "Catch a fairy with the Bug Catching Net to revive on death.", "You will need an empty bottle and the net in your inventory." ],
            [ "A Great Fairy fully restores your health and magic, but only once." ],
            [ "Skins provide no advantage in gameplay and are purely cosmetic." ],
            [ "Use rupees in-game to buy items from shops." ],
            [ "The Twilight deals damage over time, and also turns you into a helpless form." ],
            [ "The Moon Pearl shields you from the Twilight, but wears out while inside it." ],
            [ "You can set enemies on fire with the Lamp, Fire Rod and Bombos.", "Enemies on fire take damage over time." ],
            [ "When on fire, roll, swing your sword, or touch water to put it out!" ],
            [ "Collect 4 pieces of heart in your inventory to get an extra heart container." ],
            [ "Hold the ITEM key to eat heart pieces in your inventory, healing half a heart per piece.", "But you will lose the heart piece forever." ],
            [ "Use shields in your inventory by holding the ITEM key to hold up your shield and strafe." ],
            [ "The Super Bomb can blow apart rocks and certain cracked walls that regular bombs can't." ],
            [ "Your own bombs can damage you. Watch out!" ],
            [ "The Lamp and Fire Rod will thaw frozen allies and enemies alike." ],
            [ "Frozen enemies can be damaged with the Hammer, Bombs, rocks, and rolls/dashes." ],
            [ "Head to a Fairy Fountain when battle has made you weary." ],
            [ "Certain Great Fairies can upgrade your items, or even grant an extra item slot!" ],
            [ "You can sleep in beds by pressing the ACTION key next to one to slowly heal." ],
            [ "With a Magic Mirror selected, check the minimap to see where you will warp to." ],
            [ "Pound planted bombs with the Hammer in soft ground to create land mines.", "Land mines explode shortly after being stepped on." ],
            [ "You can hide in bushes by running into them for a short period." ],
            [ "The Bombos, Ether and Quake spells are powerful, but leave you vulnerable." ],
            [ "Spray Magic Powder on certain items or pickups to turn them into other things." ],
            [ "You can start bushfires by using the Lamp on bushes or tall grass." ],
            [ "The Cane of Somaria's blocks can be lifted and thrown, or split into projectiles." ],
            [ "You can lift a Super Bomb if you have a Power Glove or Titan's Mitt." ],
            [ "The Ether medallion freezes for twice as long as the Ice Rod." ],
            [ "Black rocks deal a lot of damage when thrown at foes." ],
            [ "Touch whirlpools when swimming to warp to different parts of the map." ],
            [ "Sparkling spots on the ground indicate buried treasure, which you dig up with the Shovel." ],
            [ "The Hookshot can latch on to trees, fences and other things for a speed boost." ],
            [ "Activate the Flute as soon as you get it by playing it once and dodging the bird.", "The next call will be much faster." ],
            [ "Red-colored items are usually higher tier than the same blue-colored ones." ],
            [ "Check your Inventory menu to see what each of your items do." ],
            [ "Hold the Item Help key (default H on keyboard) to see what items do." ],
            [ "You need an empty bottle to buy potions or capture fairies and bees with a net." ],
            [ "Press the BIG MAP key (default M on keyboard) to open the big map.", "You can also place nav markers on the big map." ],
            [ "The Magic Mirror breaks after one use. Warp wisely." ],
            [ "Mails help protect against the high damage of Master Sword swings." ],
            [ "Mails cannot reduce damage below half a heart." ],
            [ "If you don't have a sword, the ATTACK key will swing your fist instead.", "Punches knock back foes briefly without dealing damage." ],
            [ "A bee can still be swatted with your fist if you don't have a sword." ],
            [ "Bottled bees work best on enemies without a sword, or transformed foes." ],
            [ "A bee unleashed from a bottle follows you around and stings nearby enemies encountered." ],
            [ "Throw a flaming bush or Cucco at an enemy to burn them.", "Don't hold it too long though, or you'll burn your hands, unless protected with gloves." ],
            [ "Allies and enemies alike can take Magic Mirror portals to reach the teleported user." ],
            [ "Stun enemies and follow up with a sword swing for a quick combo." ],
            [ "You can toss rupees and arrows in the Inventory menu (press UP key to select them.)" ],
            [ "Stick together in team modes and coordinate attacks." ],
            [ "In team modes, drop items, rupees and arrows for allies that need them the most." ],
            [ "A Cane of Somaria block is great for blocking projectiles." ],
            [ "The Hurricane Spin is great for cutting lots of grass quickly for pickups." ],
            [ "The Quake, Ether and Bombos indicate the range of the spell with a glowing circle." ],
            [ "Land mines can be defused safely by stepping on them and quickly walking back." ],
            [ "Pegasus boots can outrun the blast of land mines without risk." ],
            [ "Plant land mines in chokepoints and in chains to slow down enemies." ],
            [ "Toss items in pits or deep water to deny them to enemies." ],
            [ "The concussive force of Bombs and Hammer strikes go straight through shields." ],
            [ "Use the Cane of Bryana to protect you as you activate slow abilities." ],
            [ "Rock piles can be destroyed by dashing into them with Pegasus Boots, or with a Super Bomb." ],
            [ "Run from wild bees to avoid getting stung, or swat them with your sword quickly." ],
            [ "Shovels can dig up pickups and even fairies in any soft earth patch on the ground." ],
            [ "Gang up against wielders of legendary items to take them down quickly." ],
            [ "Save and watch replays of your own matches to improve and see your mistakes." ],
            [ "The Item Switch can disable certain items you find overpowered or uncompetitive." ],
            [ "Gladiator mode is great for quick combat practice for standard Battle Royale." ],
            [ "The Hammer deals high damage but has shorter range than swords." ],
            [ "Crossing narrow paths makes you vulnerable. Carry a shield for more protection." ],
            [ "Bring a Cucco to the final circle and attack it for a chance of a chicken dinner." ],
            [ "Engaging in fights is risky in a Battle Royale. You only get one life." ],
            [ "Spamming your sword tires you out, making swings slower for a brief period." ],
            [ "Cut bush and grass, and lift pots and rocks, to farm for supplies." ],
            [ "The extra item slot can't be selected, so it's best for passive items like gloves." ],
            [ "Items stuck in walls, rocks or chests can be knocked loose by rolling or dashing into them." ],
            [ "Use Pegasus Boots and Hurricane Spin to quickly cut swaths of grass and bushes."],
            [ "Use spin attacks to quickly cut grass and bushes surrounding you."],
            [ "Gang up on Master Sword and Triforce wielders to take them down quickly."],
            [ "Bots will gang up on you if you wield the Master Sword or Triforce. Beware!"],
            [ "Exit an in-game sub-menu with the MENU key and press it again to quickly go back to it." ],
            [ "Hold the ATTACK key on the big map screen to see where you'll land."],
            [ "Set the Compass as a spawn item in Custom Settings to learn chest locations faster."],
            [ "Eat fish, it's good for you!"],
            [ "If you have a net and a bottle, you can go fishing.", "Toss things into water and catch the fish that sometimes jumps out."],
            [ "Tossing more valuable items into water increases the chances of getting a fish."],
            [ "Sparkling trees have items. Use Pegasus Boots or Quake to knock them down." ],
            [ "A gambling game is best played when you have everything to gain, and nothing to lose."],
            MorshuAdTip,
            FullMagicTip
        ];

        // Only in matches they're true for. Conditions must only read synced settings that are fixed for the match, never local options or
        // players, since every client must build the same list (a Book of Mudora tip can change gameplay)
        // Usually only for tips whose whole point is something a setting turns off. Ones that just mention it and are still useful without it,
        // i.e. rolling as one of several ways to put out fire, can stay in generalTips. Use judgement
        static readonly (Func<World, bool> applies, List<string> tip)[] conditionalTips =
        [
            (CanTriforceSpawnOnMap, [ "Legend speaks of a Golden Power hidden somewhere in the land." ]),
            (world => world.IsMasterSwordInPedestal(), [ "The Master Sword wielder is visible to all players on the map." ]),
            (MasterSwordGrows, [ "The Master Sword grows in power as it defeats foes." ]),
            (MasterSwordGrows, [ "Dropping the Master Sword will reset its kills for upgrading to the next level." ]),
            (world => !world.match.settings.gameModeSettings.disableBowCharge, [ "You can charge bow shots like with how you'd charge a spin attack.", "Charged shots move faster and deal more damage." ]),
            (world => !world.IsMoonPearlMode() && !world.map.mapModel.hideStormInMoonPearlMode, [ "Most NPCs, when covered by the Twilight, transform and can't be spoken to." ]),
            (world => world.IsMoonPearlMode(), [ "The more faded a Moon Pearl's map icon, the less energy it has left." ]),
            (world => world.IsMoonPearlMode(), [ "Pink circles on the ground indicate where Moon Pearls will drop." ]),
            (world => world.IsMoonPearlMode(), [ "Defeating enemies can yield Moon Pearl energy too." ]),
            (world => world.IsMoonPearlMode(), [ "Nav indicators point to nearby Moon Pearls." ]),
            (world => world.IsMoonPearlMode(), [ "Picking up a Moon Pearl tops yours up to 99 at most. Any extra is left on the ground." ]),
            (world => world.IsMoonPearlMode(), [ "Pick up Moon Pearls to deny them to approaching enemies." ]),
            (world => world.IsMoonPearlMode(), [ "Enemies are visible on the minimap in Moon Pearl Mode.", "Make sure they won't beat you to a drop spot." ]),
            (CanRoll, [ "Rolling is great for both escaping opponents and chasing them down." ]),
            (CanRoll, [ "Some trees hold pickups in their branches which you can roll into to knock down." ]),
            (CanRoll, [ "You can hold the ROLL key to continuously roll, but this tires you out faster."]),
            (CanRoll, [ "Repeated rolls tire you out, making future rolls slower and less effective."]),
            (CanRoll, [ "The more powerful items you carry, the greater your roll cooldown." ]),
        ];

        static bool CanRoll(World world) => !world.match.settings.gameModeSettings.disableRoll;

        static bool MasterSwordGrows(World world)
        {
            return world.IsMasterSwordInPedestal() && world.match.settings.gameModeSettings.masterSwordUpgrade != MasterSwordUpgrade.Disabled;
        }

        // In chests, not just as a spawn item
        static bool CanTriforceSpawnOnMap(World world)
        {
            ItemFrequency frequency = ItemRarityChart.GetFrequency(world.match.settings.gameModeSettings, ItemType.triforce);
            return frequency != ItemFrequency.Off && frequency != ItemFrequency.SpawnOnly;
        }
    }
}
