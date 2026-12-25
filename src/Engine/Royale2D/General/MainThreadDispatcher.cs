using System.Collections.Concurrent;
using System.Diagnostics;

namespace Royale2D
{
    // Installed as the main thread's SynchronizationContext so that `await` continuations on work dispatched to
    // another thread (e.g. BotPathfindingQueries via ThreadedBotWorkScheduler) resume on the main thread instead
    // of a thread pool thread, once Drain() is called. This keeps every line of AI code running on the main thread
    // except the literal delegate handed to ThreadedBotWorkScheduler.RunAsync/RunAsync<T>.
    //
    // This also gives those continuations reentrancy safety, not just thread safety: Drain() has exactly one call
    // site (Game.StartGameLoop(), once per simulation step, before Update()), so a continuation can only ever run at that one
    // fixed, known point in the step - never nested inside Character/World update logic, rendering, or another
    // continuation's callback. Calling Drain() from anywhere else, or reentrantly from within a callback it's
    // already running, would break that guarantee - don't add a second call site.
    public class MainThreadDispatcher : SynchronizationContext
    {
        readonly ConcurrentQueue<(SendOrPostCallback callback, object? state)> queue = new();

        public static void InstallOnCurrentThread()
        {
            SetSynchronizationContext(new MainThreadDispatcher());
        }

        public override void Post(SendOrPostCallback d, object? state)
        {
            queue.Enqueue((d, state));
        }

        public override void Send(SendOrPostCallback d, object? state)
        {
            throw new NotSupportedException($"{nameof(MainThreadDispatcher)} does not support synchronous Send; use Post.");
        }

        // Bounds how long Drain() spends per call, not how many items it processes. A fixed item count doesn't
        // actually bound frame-time cost - it depends entirely on how expensive each continuation is. A time
        // budget adapts to actual cost instead: cheap continuations still let hundreds run in one frame if that's
        // what's queued, while a genuinely expensive one can't blow the frame budget. Any excess past the budget
        // stays queued for the next step's Drain() call - smooths a burst over a few steps instead of one
        // stuttering one. Purely an internal pacing detail: callers (just Game.StartGameLoop(), once per step)
        // don't need to know or care this exists.
        const double MaxDrainMillisecondsPerStep = 1.0;

        // Call once per simulation step from the main thread to run continuations queued since the last drain. Each dequeued
        // callback runs synchronously to completion (or to its own next await-on-incomplete-task suspension point)
        // before the next one starts - queued continuations never interleave with each other, even if invoking one
        // causes another to be enqueued and drained within this same call.
        public static void Drain()
        {
            if (Current is not MainThreadDispatcher dispatcher)
            {
                return;
            }

            long startTimestamp = Stopwatch.GetTimestamp();
            while (dispatcher.queue.TryDequeue(out (SendOrPostCallback callback, object? state) item))
            {
                try
                {
                    item.callback.Invoke(item.state);
                }
                catch (Exception ex)
                {
                    // A continuation throwing here (e.g. one left over from a match that was just abandoned) should
                    // never take down the whole frame loop - log and keep draining the rest of the queue.
                    Shared.Logger.Log($"Main thread dispatcher continuation threw: {ex}");
                }

                // Checked after processing at least one item, not before, so Drain() always makes forward progress
                // even if a single item alone happens to exceed the budget.
                if (Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds >= MaxDrainMillisecondsPerStep)
                {
                    return;
                }
            }
        }
    }
}
