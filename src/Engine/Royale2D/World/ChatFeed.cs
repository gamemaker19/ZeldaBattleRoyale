namespace Royale2D
{
    // The last few chat messages, which fade after a while. Owned by the match rather than the HUD so the lobby shows it too,
    // and lobby messages carry into the match
    public class ChatFeed
    {
        public const int MaxEntries = 5;
        const int ExpireFrames = 600;

        public readonly List<ChatFeedEntry> entries = new();

        public void Add(ChatFeedEntry entry)
        {
            entries.Add(entry);
            if (entries.Count > MaxEntries)
            {
                entries.RemoveAt(0);
            }
        }

        // Called by whatever is showing the feed, so it doesn't expire while nothing shows it
        public void Update()
        {
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                ChatFeedEntry entry = entries[i];
                entry.time++;
                if (entry.time > ExpireFrames && Debug.main?.pinFeeds != true)
                {
                    entries.RemoveAt(i);
                }
            }
        }
    }
}
