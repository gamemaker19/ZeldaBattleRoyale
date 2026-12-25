using Lidgren.Network;
using System.Collections.Concurrent;

namespace Royale2D
{
    public static class NetcodeExtensions
    {
        // Null until the first ping comes back, while Lidgren's round trip time is -1, which a ushort cast would wrap to a huge ping
        public static ushort? GetUshortPing(this NetConnection netConnection, bool oneWayEstimate)
        {
            if (netConnection.AverageRoundtripTime < 0) return null;
            return (ushort)Math.Min(ushort.MaxValue, Math.Round(netConnection.AverageRoundtripTime * 1000 * (oneWayEstimate ? 0.5f : 1f)));
        }

        public static void RemoveItem<T>(this ConcurrentBag<T> bag, T itemToRemove)
        {
            ConcurrentBag<T> tempBag = new ConcurrentBag<T>();
            bool itemRemoved = false;

            while (bag.TryTake(out T? item))
            {
                if (!itemRemoved && item != null && item.Equals(itemToRemove))
                {
                    itemRemoved = true;
                }
                else if (item != null)
                {
                    tempBag.Add(item);
                }
            }

            foreach (T remainingItem in tempBag)
            {
                bag.Add(remainingItem);
            }
        }
    }
}
