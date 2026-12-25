using System;
using System.Collections.Generic;
using System.Threading;

namespace Shared
{
    // Borrow with using and keep the context alive until every reader has finished.
    public sealed class NoAllocList<T>
    {
        // Created on first use, since many owners (i.e. an actor's collider that never moves) never use theirs
        List<T>? list;
        readonly int capacity;
        int inUse;

        public NoAllocList(int capacity = 0)
        {
            this.capacity = capacity;
        }

        public Context Use() => new Context(this);

        void Release()
        {
            Volatile.Write(ref inUse, 0);
        }

        public readonly struct Context : IDisposable
        {
            readonly NoAllocList<T> owner;
            public List<T> list => owner.list!;

            public Context(NoAllocList<T> owner)
            {
                if (Interlocked.CompareExchange(ref owner.inUse, 1, 0) != 0)
                {
                    throw new InvalidOperationException($"NoAllocList<{typeof(T).Name}> is already in use.");
                }
                owner.list ??= new List<T>(owner.capacity);
                owner.list.Clear();
                this.owner = owner;
            }

            public void Dispose() => owner.Release();
        }
    }
}
