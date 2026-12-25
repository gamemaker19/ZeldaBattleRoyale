using Lidgren.Network;
using Shared;
using System.Collections.Concurrent;
using System.Drawing;
using System.Net;
using System.Text;

namespace Royale2D
{
    public static class Extensions
    {
        public static string TrimEndDigits(this string input)
        {
            if (string.IsNullOrEmpty(input))
                return input;

            int index = input.Length;

            // Find the first non-digit character from the end
            while (index > 0 && char.IsDigit(input[index - 1]))
            {
                index--;
            }

            // Return the substring without the trailing digits
            return input.Substring(0, index);
        }

        public static void StableSort<T>(this List<T> list, Comparison<T> comparison)
        {
            for (int i = 1; i < list.Count; i++)
            {
                T item = list[i];
                int j = i - 1;

                while (j >= 0 && comparison(list[j], item) > 0)
                {
                    list[j + 1] = list[j];
                    j--;
                }

                list[j + 1] = item;
            }
        }

        // List<T>.Sort(IComparer<T>) allocates a Comparison<T> delegate internally. Our custom heap sort helper avoids that.
        public static void SortNoAlloc<T>(this List<T> list, IComparer<T> comparer)
        {
            int count = list.Count;
            for (int i = count / 2 - 1; i >= 0; i--)
            {
                SiftDown(list, comparer, i, count);
            }

            for (int end = count - 1; end > 0; end--)
            {
                Swap(list, 0, end);
                SiftDown(list, comparer, 0, end);
            }
        }

        private static void SiftDown<T>(List<T> list, IComparer<T> comparer, int root, int count)
        {
            while (true)
            {
                int child = root * 2 + 1;
                if (child >= count) return;

                int swap = root;
                if (comparer.Compare(list[swap], list[child]) < 0)
                {
                    swap = child;
                }

                int rightChild = child + 1;
                if (rightChild < count && comparer.Compare(list[swap], list[rightChild]) < 0)
                {
                    swap = rightChild;
                }

                if (swap == root) return;

                Swap(list, root, swap);
                root = swap;
            }
        }

        private static void Swap<T>(List<T> list, int firstIndex, int secondIndex)
        {
            T temp = list[firstIndex];
            list[firstIndex] = list[secondIndex];
            list[secondIndex] = temp;
        }

        public static T GetRandomElement<T>(this List<T> list, NetcodeSafeRng rng)
        {
            return list[rng.RandomRange(0, list.Count - 1)];
        }

        public static Rectangle AddXY(this Rectangle rectangle, int x, int y)
        {
            return new Rectangle(rectangle.X + x, rectangle.Y + y, rectangle.Width, rectangle.Height);
        }

        public static int IntMultFrac(this int intVal, int numerator, int denominator)
        {
            return (intVal * numerator) / denominator;
        }

        public static bool IsValidIpAddress(this string ipAddressString)
        {
            if (string.IsNullOrEmpty(ipAddressString)) return false;
            return IPAddress.TryParse(ipAddressString, out _);
        }

        public static void RemoveItem<T>(this ConcurrentBag<T> bag, T itemToRemove)
        {
            // Temporary collection to hold items that are not being removed
            ConcurrentBag<T> tempBag = new ConcurrentBag<T>();

            // Flag to indicate if the item was removed
            bool itemRemoved = false;

            while (bag.TryTake(out var item))
            {
                if (!itemRemoved && EqualityComparer<T>.Default.Equals(item, itemToRemove))
                {
                    // If the item matches the one to remove, do not add it to tempBag
                    itemRemoved = true; // Ensure only one instance is removed
                }
                else
                {
                    // Otherwise, transfer the item to tempBag
                    tempBag.Add(item);
                }
            }

            // Replace the original bag's contents with those in tempBag
            foreach (T remainingItem in tempBag)
            {
                bag.Add(remainingItem);
            }
        }

        public static StringBuilder Format(
            this StringBuilder stringBuilder,
            int value,
            ReadOnlySpan<char> format)
        {
            stringBuilder.Clear();
            return stringBuilder.AppendFormatted(value, format);
        }

        public static StringBuilder Format(
            this StringBuilder stringBuilder,
            string? format,
            int value)
        {
            Span<char> buffer = stackalloc char[32];
            if (!value.TryFormat(buffer, out int charsWritten, provider: System.Globalization.CultureInfo.InvariantCulture))
            {
                throw new InvalidOperationException("Could not format integer.");
            }
            return stringBuilder.Format(format, buffer[..charsWritten]);
        }

        // Replaces each {0} in format with value
        public static StringBuilder Format(
            this StringBuilder stringBuilder,
            string? format,
            ReadOnlySpan<char> value)
        {
            stringBuilder.Clear();
            if (format == null)
            {
                return stringBuilder;
            }

            const string placeholder = "{0}";
            int searchStart = 0;
            while (true)
            {
                int placeholderIndex = format.IndexOf(placeholder, searchStart, StringComparison.Ordinal);
                if (placeholderIndex < 0)
                {
                    stringBuilder.Append(format.AsSpan(searchStart));
                    return stringBuilder;
                }

                stringBuilder.Append(format.AsSpan(searchStart, placeholderIndex - searchStart));
                stringBuilder.Append(value);
                searchStart = placeholderIndex + placeholder.Length;
            }
        }

        public static StringBuilder AppendFormatted(
            this StringBuilder stringBuilder,
            int value)
        {
            Span<char> buffer = stackalloc char[32];

            if (!value.TryFormat(buffer, out int charsWritten, provider: System.Globalization.CultureInfo.InvariantCulture))
            {
                throw new InvalidOperationException("Could not format integer.");
            }

            stringBuilder.Append(buffer[..charsWritten]);
            return stringBuilder;
        }

        public static StringBuilder AppendFormatted(
            this StringBuilder stringBuilder,
            int value,
            ReadOnlySpan<char> format)
        {
            Span<char> buffer = stackalloc char[32];

            if (!value.TryFormat(buffer, out int charsWritten, format, System.Globalization.CultureInfo.InvariantCulture))
            {
                throw new InvalidOperationException("Could not format integer.");
            }

            stringBuilder.Append(buffer[..charsWritten]);
            return stringBuilder;
        }

        public static StringBuilder AppendFormatted(
            this StringBuilder stringBuilder,
            float value,
            ReadOnlySpan<char> format)
        {
            Span<char> buffer = stackalloc char[64];

            if (!value.TryFormat(buffer, out int charsWritten, format))
            {
                throw new InvalidOperationException("Could not format float.");
            }

            stringBuilder.Append(buffer[..charsWritten]);
            return stringBuilder;
        }

        public static StringBuilder Concat(
            this StringBuilder stringBuilder,
            string? value1,
            string? value2)
        {
            stringBuilder.Clear();
            stringBuilder.Append(value1);
            stringBuilder.Append(value2);
            return stringBuilder;
        }

        public static StringBuilder Concat(
            this StringBuilder stringBuilder,
            string? value1,
            string? value2,
            string? value3)
        {
            stringBuilder.Clear();
            stringBuilder.Append(value1);
            stringBuilder.Append(value2);
            stringBuilder.Append(value3);
            return stringBuilder;
        }

        public static StringBuilder ConcatPlaceText(
            this StringBuilder stringBuilder,
            string? prefix,
            int place)
        {
            stringBuilder.Clear();
            stringBuilder.Append(prefix);
            stringBuilder.AppendPlaceText(place);
            return stringBuilder;
        }

        public static StringBuilder AppendPlaceText(
            this StringBuilder stringBuilder,
            int place)
        {
            if (place <= 0)
            {
                stringBuilder.Append('0');
                stringBuilder.Append("th");
                return stringBuilder;
            }

            stringBuilder.AppendFormatted(place);

            int lastDigit = place % 10;
            int lastTwoDigits = place % 100;
            if (lastTwoDigits >= 11 && lastTwoDigits <= 13)
            {
                stringBuilder.Append("th");
                return stringBuilder;
            }

            switch (lastDigit)
            {
                case 1:
                    stringBuilder.Append("st");
                    break;
                case 2:
                    stringBuilder.Append("nd");
                    break;
                case 3:
                    stringBuilder.Append("rd");
                    break;
                default:
                    stringBuilder.Append("th");
                    break;
            }

            return stringBuilder;
        }

        /*
        public static NetConnection? ConnectWaitSuccess(this NetPeer peer, string ip, int port, float timeoutInSeconds, out string errorMessage)
        {
            errorMessage = "";
            NetConnection connection = peer.Connect(ip, port);
            int iterations = 0;

            while (connection.Status != NetConnectionStatus.Connected)
            {
                NetIncomingMessage? im;
                while ((im = peer.ReadMessage()) != null)
                {
                    peer.Recycle(im);
                }
                Thread.Sleep(100);
                iterations++;
                if (iterations > timeoutInSeconds * 10)
                {
                    connection.Disconnect("UDP Timeout");
                    errorMessage = "UDP Timeout";
                    return null;
                }
            }
            return connection;
        }

        public static NetConnection? ConnectWaitSuccess(this NetPeer peer, string ip, int port, float timeoutInSeconds, out string errorMessage)
        {
            errorMessage = "";
            NetConnection connection = peer.Connect(ip, port);
            Stopwatch stopwatch = Stopwatch.StartNew();

            while (connection.Status != NetConnectionStatus.Connected)
            {
                NetIncomingMessage? im;
                while ((im = peer.ReadMessage()) != null)
                {
                    if (im.MessageType == NetIncomingMessageType.StatusChanged)
                    {
                        NetConnectionStatus status = (NetConnectionStatus)im.ReadByte();
                        if (status == NetConnectionStatus.Disconnected)
                        {
                            errorMessage = "Disconnected";
                            return null;
                        }
                    }
                    peer.Recycle(im);
                }

                if (stopwatch.Elapsed.TotalSeconds > timeoutInSeconds)
                {
                    connection.Disconnect("UDP Timeout");
                    errorMessage = "UDP Timeout";
                    return null;
                }

                Thread.Sleep(100);
            }

            return connection;
        }
        */
    }
}
