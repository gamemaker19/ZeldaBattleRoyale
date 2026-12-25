using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.ExceptionServices;
using Pathfinding;

namespace Royale2D
{
    public class ThreadedBotWorkScheduler : IBotWorkScheduler
    {
        // Never every core, or the OS, input, audio and anything else running starve. ProcessorCount counts logical cores, so with
        // hyperthreading there's less real headroom than it looks. More workers make bots react faster, not the game run faster
        public static int GetWorkerCount(BotPathfindingThreads threads)
        {
            int count = Debug.main?.pathfindingThreadCount ?? threads switch
            {
                BotPathfindingThreads.High => Environment.ProcessorCount - 2,
                BotPathfindingThreads.Normal => Environment.ProcessorCount / 2,
                _ => 1,
            };
            return Math.Max(1, count);
        }

        // Smart bots' work always runs before everyone else's, but only up to HighPriorityBurstSize in a row -
        // after that, one normal item is guaranteed a turn even if more high-priority work is waiting.
        const int HighPriorityBurstSize = 4;
        // How much each high-priority item's wait moves highPriorityWaitMs
        const double WaitSmoothing = 0.05;

        readonly record struct QueuedAction(Action action, long enqueuedTimestamp);

        readonly object actionsLock = new();
        readonly SemaphoreSlim actionAvailableSemaphore = new(0);
        readonly List<QueuedAction> highPriorityActions = [];
        readonly List<QueuedAction> normalActions = [];
        int highPriorityRunSinceNormal;
        double smoothedHighPriorityWaitMs;
        readonly Thread?[] threads;
        volatile bool stopping;
        // Exceptions thrown by actions on a worker thread, rethrown on the main thread in Update() so they crash
        // through the normal CrashHandler path with their original stack trace instead of disappearing into a task
        readonly ConcurrentQueue<ExceptionDispatchInfo> workerExceptions = new();

        public ThreadedBotWorkScheduler(int workerCount)
        {
            threads = new Thread?[workerCount];
        }

        // How long smart bots' pathfinding waits in the queue before a worker picks it up, smoothed. Long waits mean more smart bots
        // than the workers keep up with, so they act on stale paths
        public float highPriorityWaitMs
        {
            get
            {
                lock (actionsLock)
                {
                    return (float)smoothedHighPriorityWaitMs;
                }
            }
        }

        public int QueueSize
        {
            get
            {
                lock (actionsLock)
                {
                    return highPriorityActions.Count + normalActions.Count;
                }
            }
        }

        public void Start()
        {
            if (threads[0] != null)
            {
                return;
            }

            for (int i = 0; i < threads.Length; i++)
            {
                Thread thread = new(Work);
                thread.IsBackground = true;
                thread.Name = nameof(ThreadedBotWorkScheduler);
                threads[i] = thread;
                thread.Start();
            }
        }

        // Bounded, best-effort join, not a hard guarantee the worker has fully stopped. Never blocks the caller
        // (e.g. Match.Leave() on the main thread) for long: worker threads are background threads (can't block
        // process exit), and each match creates its own scheduler/World, so nothing needs to wait on a previous
        // match's worker thread actually finishing before the caller proceeds.
        const int StopJoinTimeoutMs = 50;

        public void Stop()
        {
            stopping = true;
            actionAvailableSemaphore.Release(threads.Length);

            Thread currentThread = Thread.CurrentThread;
            for (int i = 0; i < threads.Length; i++)
            {
                Thread? thread = threads[i];
                if (thread != null && currentThread != thread)
                {
                    thread.Join(StopJoinTimeoutMs);
                }
            }
        }

        public void Update()
        {
            if (workerExceptions.TryDequeue(out ExceptionDispatchInfo? workerException))
            {
                workerException.Throw();
            }
        }

        // Runs action on the worker thread. The returned task completes once action has finished executing. Queued work always runs,
        // even if the bot has moved on from what asked for it, like ImmediateBotWorkScheduler: a skipped query would look just like
        // one that found nothing, and callers would act on that false result.
        // If action throws, the task still resolves, and the exception is rethrown on the main thread in Update().
        // noAllocCache is the cache the caller borrowed for action. action returns it to the pool when it runs, so if it never
        // runs because the scheduler is stopping, it's returned here, or it would stay marked in use forever.
        public Task RunAsync(Bot bot, IPathfinderNoAllocCache noAllocCache, Action action)
        {
            TaskCompletionSource tcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (actionsLock)
            {
                if (stopping)
                {
                    noAllocCache.Invalidate();
                    tcs.SetResult();
                    return tcs.Task;
                }

                AddActionToQueue(bot, () =>
                {
                    try
                    {
                        action.Invoke();
                        tcs.SetResult();
                    }
                    catch (Exception ex)
                    {
                        workerExceptions.Enqueue(ExceptionDispatchInfo.Capture(ex));
                        tcs.SetResult();
                    }
                });
                actionAvailableSemaphore.Release();
            }

            return tcs.Task;
        }

        // Runs action on the worker thread. The returned task completes with action's result once it has finished executing.
        // If action throws, the task resolves with default(T) and the exception is rethrown on the main thread in Update().
        // See RunAsync above.
        public Task<T> RunAsync<T>(Bot bot, IPathfinderNoAllocCache noAllocCache, Func<T> action)
        {
            TaskCompletionSource<T> tcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (actionsLock)
            {
                if (stopping)
                {
                    noAllocCache.Invalidate();
                    tcs.SetResult(default!);
                    return tcs.Task;
                }

                AddActionToQueue(bot, () =>
                {
                    try
                    {
                        tcs.SetResult(action.Invoke());
                    }
                    catch (Exception ex)
                    {
                        workerExceptions.Enqueue(ExceptionDispatchInfo.Capture(ex));
                        tcs.SetResult(default!);
                    }
                });
                actionAvailableSemaphore.Release();
            }

            return tcs.Task;
        }

        void AddActionToQueue(Bot bot, Action action)
        {
            QueuedAction queuedAction = new(action, Stopwatch.GetTimestamp());
            if (bot.isSmart)
            {
                highPriorityActions.Add(queuedAction);
            }
            else
            {
                normalActions.Add(queuedAction);
            }
        }

        void Work()
        {
            while (!stopping)
            {
                Action? action = TakeNextAction();
                if (action == null)
                {
                    actionAvailableSemaphore.Wait();
                    continue;
                }

                action.Invoke();
            }
        }

        Action? TakeNextAction()
        {
            lock (actionsLock)
            {
                bool takeNormal = normalActions.Count > 0 && (highPriorityActions.Count == 0 || highPriorityRunSinceNormal >= HighPriorityBurstSize);
                if (takeNormal)
                {
                    highPriorityRunSinceNormal = 0;
                    return Dequeue(normalActions).action;
                }

                if (highPriorityActions.Count > 0)
                {
                    highPriorityRunSinceNormal++;
                    QueuedAction queuedAction = Dequeue(highPriorityActions);
                    double waitMs = Stopwatch.GetElapsedTime(queuedAction.enqueuedTimestamp).TotalMilliseconds;
                    smoothedHighPriorityWaitMs += (waitMs - smoothedHighPriorityWaitMs) * WaitSmoothing;
                    return queuedAction.action;
                }

                return null;
            }
        }

        static QueuedAction Dequeue(List<QueuedAction> queue)
        {
            QueuedAction queuedAction = queue[0];
            queue.RemoveAt(0);
            return queuedAction;
        }
    }
}
