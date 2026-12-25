using System.Net;
using System.Net.Sockets;

namespace Royale2D
{
    public class TcpMessageConnection
    {
        const int WriteTimeoutMs = 5000;

        readonly TcpClient client;
        readonly NetworkStream stream;
        readonly object writeLock = new object();

        // Read once up front, since the socket's endpoint throws once it's closed
        public readonly string remoteIp;

        public TcpMessageConnection(TcpClient client)
        {
            this.client = client;
            stream = client.GetStream();
            stream.WriteTimeout = WriteTimeoutMs;
            remoteIp = GetRemoteIp(client);
        }

        // The relay's listener is dual stack, so IPv4 clients show up as IPv4-mapped IPv6 addresses
        static string GetRemoteIp(TcpClient client)
        {
            if (client.Client.RemoteEndPoint is not IPEndPoint endPoint) return "";
            IPAddress address = endPoint.Address.IsIPv4MappedToIPv6 ? endPoint.Address.MapToIPv4() : endPoint.Address;
            return address.ToString();
        }

        public void SetReadTimeout(int milliseconds)
        {
            stream.ReadTimeout = milliseconds;
        }

        public string Read()
        {
            return TcpFraming.Read(stream);
        }

        // Replies can come from a match thread while the connection's own thread is running, so writes are serialized
        public void Send(string message)
        {
            lock (writeLock)
            {
                TcpFraming.Write(stream, message);
            }
        }

        public void Close()
        {
            client.Close();
        }
    }
}
