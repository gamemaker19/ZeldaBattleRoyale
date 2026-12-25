using ProtoBuf;
using Shared;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace Royale2D
{
    public class Helpers : SharedHelpers
    {
        // m:ss
        public static string FormatFrameTime(int frame)
        {
            int seconds = frame / 60;
            return $"{seconds / 60}:{seconds % 60:00}";
        }

        public static (float x, float y) GetAlignmentOriginFloat(string alignment, float w, float h)
        {
            switch (alignment)
            {
                case Alignment.TopLeft:
                    return (0, 0);
                case Alignment.TopMid:
                    return (MyMath.Floor(w / 2), 0);
                case Alignment.TopRight:
                    return (w, 0);
                case Alignment.MidLeft:
                    return (0, MyMath.Floor(h / 2));
                case Alignment.Center:
                    return (MyMath.Floor(w / 2), MyMath.Floor(h / 2));
                case Alignment.MidRight:
                    return (w, MyMath.Floor(h / 2));
                case Alignment.BotLeft:
                    return (0, h);
                case Alignment.BotMid:
                    return (MyMath.Floor(w / 2), h);
                case Alignment.BotRight:
                    return (w, h);
                default:
                    {
#if DEBUG
                        throw new ArgumentException("Invalid alignment value");
#else
                        return (0, 0);
#endif
                    }
            }
        }

        public static (int x, int y) GetAlignmentOriginInt(string alignment, int w, int h)
        {
            switch (alignment)
            {
                case Alignment.TopLeft:
                    return (0, 0);
                case Alignment.TopMid:
                    return (w / 2, 0);
                case Alignment.TopRight:
                    return (w, 0);
                case Alignment.MidLeft:
                    return (0, h / 2);
                case Alignment.Center:
                    return (w / 2, h / 2);
                case Alignment.MidRight:
                    return (w, h / 2);
                case Alignment.BotLeft:
                    return (0, h);
                case Alignment.BotMid:
                    return (w / 2, h);
                case Alignment.BotRight:
                    return (w, h);
                default:
                    {
#if DEBUG
                        throw new ArgumentException("Invalid alignment value");
#else
                        return (0, 0);
#endif
                    }
            }
        }

        public static string ComputeMd5Hash(byte[] data)
        {
            using (MD5 md5 = MD5.Create())
            {
                byte[] hashBytes = md5.ComputeHash(data);

                // Convert the byte array to a hexadecimal string
                StringBuilder sBuilder = new StringBuilder();
                for (int i = 0; i < hashBytes.Length; i++)
                {
                    sBuilder.Append(hashBytes[i].ToString("x2"));
                }
                return sBuilder.ToString();
            }
        }

        public static FdPoint GetInputNormFdVec(IInputReader inputReader)
        {
            FdPoint move = FdPoint.Zero;
            if (inputReader.IsHeld(Control.Left))
            {
                move.x = -1;
            }
            else if (inputReader.IsHeld(Control.Right))
            {
                move.x = 1;
            }
            if (inputReader.IsHeld(Control.Up))
            {
                move.y = -1;
            }
            else if (inputReader.IsHeld(Control.Down))
            {
                move.y = 1;
            }

            if (move.x != 0 && move.y != 0)
            {
                if (move.x != 0) move.x *= Fd.New(0, 71);
                if (move.y != 0) move.y *= Fd.New(0, 71);
            }

            return move;
        }

        static Random random = new Random();
        // Do NOT use this for gameplay logic, only rendering, or you will get desyncs. Use NetcodeSafety.RandomRange() for gameplay logic
        public static int RandomRange(int start, int end)
        {
            return random.Next(start, end + 1);
        }

        public static IntPoint DirToVec(Direction dir)
        {
            if (dir == Direction.Up) return new IntPoint(0, -1);
            if (dir == Direction.Down) return new IntPoint(0, 1);
            if (dir == Direction.Left) return new IntPoint(-1, 0);
            if (dir == Direction.Right) return new IntPoint(1, 0);
            return new IntPoint(0, 1);
        }

        public static FdPoint DirToFdVec(Direction dir)
        {
            if (dir == Direction.Up) return new FdPoint(0, -1);
            if (dir == Direction.Down) return new FdPoint(0, 1);
            if (dir == Direction.Left) return new FdPoint(-1, 0);
            if (dir == Direction.Right) return new FdPoint(1, 0);
            return new FdPoint(0, 1);
        }

        public static Direction OppositeDir(Direction dir)
        {
            if (dir == Direction.Up) return Direction.Down;
            if (dir == Direction.Down) return Direction.Up;
            if (dir == Direction.Left) return Direction.Right;
            return Direction.Left;
        }

        // From map editor properties, where blank means down
        public static Direction ParseDirection(string? text)
        {
            return text?.Trim() switch
            {
                "up" => Direction.Up,
                "left" => Direction.Left,
                "right" => Direction.Right,
                "down" or "" or null => Direction.Down,
                _ => throw new Exception($"Invalid direction \"{text}\""),
            };
        }

        public static string BoolToYesNo(bool val)
        {
            return val ? "Yes" : "No";
        }

        public static T Deserialize<T>(byte[] bytes)
        {
            using (var stream = new MemoryStream(bytes))
            {
                return Serializer.Deserialize<T>(stream);
            }
        }

        public static byte[] Serialize<T>(T obj)
        {
            using (var stream = new MemoryStream())
            {
                Serializer.Serialize(stream, obj);
                return stream.ToArray();
            }
        }

        public static T DeserializeBase64<T>(string encodedObj)
        {
            return Deserialize<T>(Convert.FromBase64String(encodedObj));
        }

        public static string SerializeBase64<T>(T obj)
        {
            return Convert.ToBase64String(Serialize(obj));
        }


        public static T CloneProtobuf<T>(T obj)
        {
            return Deserialize<T>(Serialize(obj));
        }

        // The address of the adapter used to reach the internet (i.e. ethernet over wifi), empty if that's a VPN tunnel since its ip would confuse LAN players.
        // With no internet route (i.e. a direct cable), falls back to the only LAN adapter address, empty if there are several
        public static string GetLocalIpv4AddressForDisplay()
        {
            string routedIp = GetLocalIpv4Address();
            var lanIps = new List<string>();

            try
            {
                foreach (NetworkInterface networkInterface in NetworkInterface.GetAllNetworkInterfaces())
                {
                    bool isLanAdapter = networkInterface.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211 or NetworkInterfaceType.GigabitEthernet;
                    if (!isLanAdapter || networkInterface.OperationalStatus != OperationalStatus.Up) continue;

                    foreach (UnicastIPAddressInformation address in networkInterface.GetIPProperties().UnicastAddresses)
                    {
                        if (address.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(address.Address))
                        {
                            lanIps.Add(address.Address.ToString());
                        }
                    }
                }
            }
            catch
            {
                return routedIp;
            }

            if (routedIp != "")
            {
                return lanIps.Contains(routedIp) ? routedIp : "";
            }

            return lanIps.Count == 1 ? lanIps[0] : "";
        }

        // Any public addresses work, they're only used to ask the OS which local address it would send from. No packets are sent
        static readonly IPAddress Ipv4SourceProbeAddress = IPAddress.Parse("8.8.8.8");
        static readonly IPAddress Ipv6SourceProbeAddress = IPAddress.Parse("2001:4860:4860::8888");

        // The address this machine uses on its network to reach the internet, empty if there's no IPv4 internet route
        public static string GetLocalIpv4Address()
        {
            try
            {
                using Socket socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                socket.Connect(Ipv4SourceProbeAddress, 53);
                if (socket.LocalEndPoint is IPEndPoint localEndPoint && !IPAddress.IsLoopback(localEndPoint.Address) && !localEndPoint.Address.Equals(IPAddress.Any))
                {
                    return localEndPoint.Address.ToString();
                }
            }
            catch
            {
            }

            return "";
        }

        public static string GetLocalIpv6Address()
        {
            // Machines usually have several public IPv6 addresses and the OS sends from a temporary privacy one, not necessarily the
            // first listed. Advertising that one matters, since peers only accept, and routers only let in, packets from the address they expect
            try
            {
                using Socket socket = new Socket(AddressFamily.InterNetworkV6, SocketType.Dgram, ProtocolType.Udp);
                socket.Connect(Ipv6SourceProbeAddress, 53);
                if (socket.LocalEndPoint is IPEndPoint localEndPoint && IsAdvertisableIpv6Address(localEndPoint.Address))
                {
                    return localEndPoint.Address.ToString();
                }
            }
            catch
            {
                // No IPv6 route to the internet, fall back to the listed addresses below
            }

            try
            {
                foreach (IPAddress ip in Dns.GetHostEntry(Dns.GetHostName()).AddressList)
                {
                    if (IsAdvertisableIpv6Address(ip))
                    {
                        return ip.ToString();
                    }
                }
            }
            catch
            {
                // Some Mac and Linux machines can't resolve their own hostname
            }

            return "";
        }

        static bool IsAdvertisableIpv6Address(IPAddress ip)
        {
            return ip.AddressFamily == AddressFamily.InterNetworkV6 &&
                !IPAddress.IsLoopback(ip) &&
                !ip.IsIPv6LinkLocal &&
                !ip.IsIPv6Multicast &&
                !ip.Equals(IPAddress.IPv6Any);
        }

        public static void Assert(bool condition, string message, bool throwOnFailureInDebug = false)
        {
#if DEBUG
            if (!condition)
            {
                Logger.Log("Assertion failed: " + message);
                if (throwOnFailureInDebug)
                {
                    throw new Exception("Assertion failed: " + message);
                }
                else
                {
                    Debugger.Break();
                }
            }
#endif
        }

        // Blocks until dismissed. Windows and Mac show a popup. Linux just logs, which also prints to the terminal the game is usually run from
        public static void ShowErrorModal(string title, string message)
        {
#if WINDOWS
            WindowsNative.ShowErrorMessageBox(title, message);
#elif MAC
            ShowMacErrorDialog(title, message);
#else
            Logger.LogRelease(title + ": " + message);
#endif
        }

#if MAC
        // osascript ships with every Mac. If it fails, the message goes to the log instead
        static void ShowMacErrorDialog(string title, string message)
        {
            static string Quote(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
            try
            {
                ProcessStartInfo startInfo = new("osascript") { UseShellExecute = false };
                startInfo.ArgumentList.Add("-e");
                startInfo.ArgumentList.Add($"display dialog {Quote(message)} with title {Quote(title)} buttons {{\"OK\"}} default button \"OK\" with icon stop");
                using Process? process = Process.Start(startInfo);
                process?.WaitForExit();
            }
            catch (Exception ex)
            {
                Logger.LogRelease($"Could not show error dialog ({ex.Message}). {title}: {message}");
            }
        }
#endif

        public static void IncCycle(ref int itemIndex, int count)
        {
            itemIndex++;
            if (itemIndex >= count) itemIndex = 0;
        }

        public static void DecCycle(ref int itemIndex, int count)
        {
            itemIndex--;
            if (itemIndex < 0) itemIndex = count - 1;
        }

        public static void IncClamp(ref int itemIndex, int count)
        {
            itemIndex++;
            if (itemIndex >= count) itemIndex = count - 1;
        }

        public static void DecClampZero(ref int itemIndex)
        {
            if (itemIndex > 0)
            {
                itemIndex--;
                if (itemIndex < 0) itemIndex = 0;
            }
        }

        public static string GetPlaceText(int place)
        {
            if (place <= 0) return "0th";
            int lastDigit = place % 10;
            int lastTwoDigits = place % 100;
            if (lastTwoDigits >= 11 && lastTwoDigits <= 13)
            {
                return place + "th";
            }
            switch (lastDigit)
            {
                case 1:
                    return place + "st";
                case 2:
                    return place + "nd";
                case 3:
                    return place + "rd";
                default:
                    return place + "th";
            }
        }

        public static bool AreClose(float v1, float v2, float epsilon)
        {
            return Math.Abs(v1 - v2) < epsilon;
        }

        public static SFML.Graphics.Image ScaleDownImage(SFML.Graphics.Image original, uint newWidth, uint newHeight)
        {
            var scaled = new SFML.Graphics.Image(newWidth, newHeight);

            float xRatio = original.Size.X / (float)newWidth;
            float yRatio = original.Size.Y / (float)newHeight;

            for (uint y = 0; y < newHeight; y++)
            {
                for (uint x = 0; x < newWidth; x++)
                {
                    uint px = (uint)(x * xRatio);
                    uint py = (uint)(y * yRatio);
                    scaled.SetPixel(x, y, original.GetPixel(px, py));
                }
            }

            return scaled;
        }


        // Return all GridCoords that this rectangle covers
        public static void GetOverlappingGridCoords<T>(List<GridCoords> output, T[,] grid, IntRect rect, int cellSize)
        {
            output.Clear();
            var topLeftGridCoords = new GridCoords(MyMath.Floor(rect.y1 / cellSize), MyMath.Floor(rect.x1 / cellSize));
            var botRightGridCoords = new GridCoords(MyMath.Floor(rect.y2 / cellSize), MyMath.Floor(rect.x2 / cellSize));
            for (var i = topLeftGridCoords.i; i <= botRightGridCoords.i; i++)
            {
                for (var j = topLeftGridCoords.j; j <= botRightGridCoords.j; j++)
                {
                    if (grid.InRange(i, j))
                    {
                        output.Add(new GridCoords(i, j));
                    }
                }
            }
        }

        public static void GetOverlappingGridCoords(List<GridCoords> output, int width, int height, IntRect rect, int cellSize)
        {
            output.Clear();
            var topLeftGridCoords = new GridCoords(MyMath.Floor(rect.y1 / cellSize), MyMath.Floor(rect.x1 / cellSize));
            var botRightGridCoords = new GridCoords(MyMath.Floor(rect.y2 / cellSize), MyMath.Floor(rect.x2 / cellSize));
            for (var i = topLeftGridCoords.i; i <= botRightGridCoords.i; i++)
            {
                for (var j = topLeftGridCoords.j; j <= botRightGridCoords.j; j++)
                {
                    if (i >= 0 && j >= 0 && i < height && j < width)
                    {
                        output.Add(new GridCoords(i, j));
                    }
                }
            }
        }

        public static void PruneFrameDictBelow<T>(Dictionary<int, T> frameDict, int frameNumCutoff, bool inclusive)
        {
            foreach (int key in frameDict.Keys.ToList())
            {
                if (key < frameNumCutoff + (inclusive ? 1 : 0))
                {
                    frameDict.Remove(key);
                }
            }
        }

        public static void PruneFrameDictAbove<T>(Dictionary<int, T> frameDict, int frameNumCutoff, bool inclusive)
        {
            foreach (int key in frameDict.Keys.ToList())
            {
                if (key > frameNumCutoff - (inclusive ? 1 : 0))
                {
                    frameDict.Remove(key);
                }
            }
        }

        // Only works for i and j that are in ushort size range. Only designed for map tile grid coords
        public static int GetIJHashCode(int i, int j)
        {
            ushort uI = (ushort)i;
            ushort uJ = (ushort)j;
            return uI << 16 | uJ;
        }
    }
}
