namespace Royale2D
{
    // Gates periodic bot checks relative to when the gated work last ACTUALLY FINISHED, not on a fixed absolute frame
    // schedule. The old BotTimer used an absolute (frameNum + priority) % frames schedule, which can alias: a bot
    // that can't check every frame (Bot.GetBehaviorNode() runs every other frame at best, and async work on
    // ThreadedBotWorkScheduler's worker thread takes a variable number of frames) can keep landing just past its
    // window and miss it indefinitely. That froze every bot when BotTimer gated Chest/GetMasterSword/MoveToSquadLead/
    // MoveToStormCenter eligibility and MoveBN's shortcut check, and later stopped a bot from targeting any item after
    // its first pickup (CollectItemBN), so every check uses this now. Anchoring the cooldown to completion guarantees
    // the next attempt is always exactly `frames` after the last one actually finished, regardless of how long that
    // took - no aliasing possible.
    public class BotCooldown
    {
        readonly Bot bot;
        readonly int frames;
        int? lastCheckedFrame;

        public BotCooldown(Bot bot, int frames)
        {
            if (frames <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(frames), "Frames must be greater than 0.");
            }

            this.bot = bot;
            this.frames = frames;
        }

        public bool IsReady()
        {
            return lastCheckedFrame == null || bot.updateFrame - lastCheckedFrame.Value >= frames;
        }

        // Call once the gated work has fully resolved (success or failure) - not when it's dispatched - so the
        // next IsReady() window is anchored to actual completion time rather than a fixed schedule.
        public void MarkChecked()
        {
            lastCheckedFrame = bot.updateFrame;
        }

        public void MakeReady()
        {
            lastCheckedFrame = null;
        }
    }
}
