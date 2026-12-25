using SFML.Window;

namespace Royale2D
{
    public enum KillFeedMock
    {
        None,
        // One of each entry kind: kill by another player, verb, suffix, self-kill suffix and event text
        Mixed,
        // Every damager as a kill between two bots, 5 at a time. Period shows the next 5
        AllDamagers,
    }

    // Everything a player could see on the HUD at once at a moment of the match, to check new HUD drawing for overlaps. Every moment has a full
    // chat feed, the minimap, the widest stats and half hearts and magic. Slash cycles through them
    public enum HudMock
    {
        None,
        // Two alert lines, the online waiting text and the victory image
        Playing,
        // The victory image and the longest match over text
        Won,
        // The winner and placement band, and the longest match over text
        Lost,
    }

    // Sample data the HUD shows for a HudMock
    public static class HudMocks
    {
        public const int Place = 12;
        public const string Alert1Text = "WARNING: moon pearl breaks in 10 seconds.";
        public const string Alert2Text = "Found the Cane of Byrna";
        public static HudMock current => Debug.main?.hudMock ?? HudMock.None;
        public static bool isActive => current != HudMock.None;

        // Someone other than the viewer to name in mock text, or the viewer if they're alone
        public static Character GetOther(World world, Character viewer, int index = 0)
        {
            List<Character> others = world.characters.Where(c => c != viewer).ToList();
            return others.Count == 0 ? viewer : others[index % others.Count];
        }

        public static List<string> GetOtherNames(World world, Character viewer, int count)
        {
            return Enumerable.Range(0, count).Select(i => GetOther(world, viewer, i).player.name).ToList();
        }
    }

    public partial class Debug
    {
        // Killfeed and chat feed entries never expire
        public bool pinFeeds;
        // Fills the killfeed with sample entries once the world has other characters. Pair with pinFeeds to keep them up
        public KillFeedMock killFeedMock;
        // Every living character shows the ally triangle, and the viewer the self one
        public bool showAllAllianceIndicators;
        // The HUD moment to start on. Slash moves to the next
        public HudMock hudMock;

        World? killFeedMockWorld;
        int killFeedMockPage;
        World? chatFeedMockWorld;

        void UpdateHudMocks(World world)
        {
            UpdateKillFeedMock(world);

            if (hudMock == HudMock.None) return;
            if (Game.input.IsKeyPressed(Keyboard.Key.Slash))
            {
                hudMock = (HudMock)((int)hudMock % (Enum.GetValues<HudMock>().Length - 1) + 1);
            }

            if (chatFeedMockWorld != world && world.mainCharacter != null)
            {
                chatFeedMockWorld = world;
                FillChatFeedMock(world, world.mainCharacter);
            }
        }

        static void FillChatFeedMock(World world, Character me)
        {
            ChatFeed chatFeed = world.match.chatFeed;
            chatFeed.entries.Clear();
            string longName = new('W', Presets.MaxNameLength);
            chatFeed.Add(new ChatFeedEntry(HudMocks.GetOther(world, me).player.name + ": gg"));
            chatFeed.Add(new ChatFeedEntry(me.player.name + ": anyone near the castle?"));
            chatFeed.Add(new ChatFeedEntry("[V] T-" + HudMocks.GetOther(world, me, 1).player.name + ": Need help!"));
            chatFeed.Add(new ChatFeedEntry(longName + ": " + new string('W', ChatInput.MaxLength)));
            chatFeed.Add(new ChatFeedEntry("T-" + longName + ": " + new string('W', ChatInput.MaxLength)));
        }

        void UpdateKillFeedMock(World world)
        {
            if (killFeedMock == KillFeedMock.None) return;

            if (killFeedMockWorld != world)
            {
                if (world.mainCharacter == null || world.characters.Count < 2) return;
                killFeedMockWorld = world;
                killFeedMockPage = 0;
                FillKillFeedMock(world);
            }
            else if (killFeedMock == KillFeedMock.AllDamagers && Game.input.IsKeyPressed(Keyboard.Key.Period))
            {
                killFeedMockPage++;
                FillKillFeedMock(world);
            }
        }

        void FillKillFeedMock(World world)
        {
            Character me = world.mainCharacter!;
            List<Character> others = world.characters.Where(c => c != me).ToList();
            Character other1 = others[0];
            Character other2 = others.Count > 1 ? others[1] : me;

            HUD hud = world.hud;
            hud.killFeed.Clear();
            if (killFeedMock == KillFeedMock.Mixed)
            {
                hud.AddKillFeedEntry(new KillFeedEntry(DamagerType.sword1, me, other1));
                hud.AddKillFeedEntry(new KillFeedEntry(DamagerType.rollShatter, other2, other1));
                hud.AddKillFeedEntry(new KillFeedEntry(DamagerType.water, other1, null));
                hud.AddKillFeedEntry(new KillFeedEntry(DamagerType.cuccoSwarm, other2, other2));
                hud.AddKillFeedEntry(new KillFeedEntry(other1.player.name + " claimed the Master Sword", other1));
            }
            else
            {
                DamagerType[] damagerTypes = Damagers.damagers.Keys.ToArray();
                int pageCount = (damagerTypes.Length + 4) / 5;
                int start = (killFeedMockPage % pageCount) * 5;
                for (int i = start; i < Math.Min(start + 5, damagerTypes.Length); i++)
                {
                    hud.AddKillFeedEntry(new KillFeedEntry(damagerTypes[i], other2, other1));
                }
                debugString1 = $"Killfeed damagers page {(killFeedMockPage % pageCount) + 1}/{pageCount} (Period for next)";
            }
        }
    }
}
