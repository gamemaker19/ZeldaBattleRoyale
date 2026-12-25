using Shared;

namespace Royale2D
{
    // A faulted Task/ValueTask (a genuine exception from the underlying computation) throws on `.Result`/`await`,
    // so every poll site that manually reads a completed task's result must go through these helpers instead of
    // accessing .Result/.GetAwaiter().GetResult() directly. A fault goes to Bot.OnTaskFaulted, which throws in debug builds and in release
    // throttles it and treats it as "no result". Cancelled is treated as no result too, defensively, though ThreadedBotWorkScheduler never cancels.
    public static class BotTaskExtensions
    {
        public static bool TryGetResult<T>(this Task<T> completedTask, Bot bot, out T result)
        {
            if (completedTask.Status == TaskStatus.RanToCompletion)
            {
                result = completedTask.Result;
                return true;
            }

            LogIfFaulted(bot, completedTask.Status, completedTask.Exception);
            result = default!;
            return false;
        }

        public static bool TryGetResult<T>(this ValueTask<T> completedTask, Bot bot, out T result)
        {
            if (completedTask.IsCompletedSuccessfully)
            {
                result = completedTask.Result;
                return true;
            }

            if (completedTask.IsFaulted)
            {
                // Accessing .Result on a faulted ValueTask throws; AsTask() on an already-completed ValueTask just
                // returns its underlying Task without allocating, so this is safe/cheap to inspect here.
                LogIfFaulted(bot, TaskStatus.Faulted, completedTask.AsTask().Exception);
            }

            result = default!;
            return false;
        }

        // For a completed Task with no result to extract - observes/logs a fault instead of letting
        // GetAwaiter().GetResult() throw.
        public static void ObserveResult(this Task completedTask, Bot bot)
        {
            LogIfFaulted(bot, completedTask.Status, completedTask.Exception);
        }

        static void LogIfFaulted(Bot bot, TaskStatus status, AggregateException? exception)
        {
            if (status != TaskStatus.Faulted)
            {
                return;
            }

            Exception? fault = exception?.InnerException ?? exception;
            if (fault != null) bot.OnTaskFaulted(fault);
        }
    }
}
