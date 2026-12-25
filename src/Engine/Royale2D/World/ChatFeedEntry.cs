namespace Royale2D
{
    public class ChatFeedEntry
    {
        public int time;
        public int frameNumber;
        public string text;
        // A kill feed event listed in the chat log, not a chat message. See Match.AddEventToChatLog
        public bool isEvent;
        // An event the simulation doesn't produce, i.e. a player leaving, so replays have to record it
        public bool isExternalEvent;

        public ChatFeedEntry(string text)
        {
            this.text = text;
        }

        public ChatFeedEntry(string text, int frameNumber)
        {
            this.text = text;
            this.frameNumber = frameNumber;
        }
    }
}
