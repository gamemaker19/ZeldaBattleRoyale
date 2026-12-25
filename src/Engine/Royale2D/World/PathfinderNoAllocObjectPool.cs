using Pathfinding;
using Shared;

namespace Royale2D
{
    public class PathfinderNoAllocObjectPool
    {
        readonly object pathfinderNoAllocCachePoolLock = new();
        readonly List<TilePathfinderNoAllocCache> pathfinderNoAllocCachePool = [];
        readonly object nodePathfinderNoAllocCachePoolLock = new();
        readonly List<NodePathfinderNoAllocCache> nodePathfinderNoAllocCachePool = [];

        public TilePathfinderNoAllocCache BorrowPathfinderNoAllocCache()
        {
            lock (pathfinderNoAllocCachePoolLock)
            {
                for (int i = 0; i < pathfinderNoAllocCachePool.Count; i++)
                {
                    TilePathfinderNoAllocCache noAllocCache = pathfinderNoAllocCachePool[i];
                    if (!noAllocCache.isReadyToFreeToPool)
                    {
                        continue;
                    }

                    noAllocCache.isReadyToFreeToPool = false;
                    return noAllocCache;
                }

                TilePathfinderNoAllocCache newNoAllocCache = new();
                newNoAllocCache.isReadyToFreeToPool = false;
                pathfinderNoAllocCachePool.Add(newNoAllocCache);
                return newNoAllocCache;
            }
        }

        public NodePathfinderNoAllocCache BorrowNodePathfinderNoAllocCache()
        {
            lock (nodePathfinderNoAllocCachePoolLock)
            {
                for (int i = 0; i < nodePathfinderNoAllocCachePool.Count; i++)
                {
                    NodePathfinderNoAllocCache noAllocCache = nodePathfinderNoAllocCachePool[i];
                    if (!noAllocCache.isReadyToFreeToPool)
                    {
                        continue;
                    }

                    noAllocCache.isReadyToFreeToPool = false;
                    return noAllocCache;
                }

                NodePathfinderNoAllocCache newNoAllocCache = new();
                newNoAllocCache.isReadyToFreeToPool = false;
                nodePathfinderNoAllocCachePool.Add(newNoAllocCache);
                return newNoAllocCache;
            }
        }
    }
}
