using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using Shared;

namespace Royale2D
{
    public class TcpMessageServer
    {
        // A new connection must send a valid message promptly, so silent or non-protocol connections don't hold a thread forever
        const int FirstMessageTimeoutMs = 10000;

        readonly TcpListener listener;
        readonly Action<TcpMessageConnection, string> onMessage;
        readonly ConcurrentDictionary<TcpMessageConnection, bool> connections = new ConcurrentDictionary<TcpMessageConnection, bool>();
        volatile bool stopped;

        // onMessage runs on the connection's own thread, one message at a time per connection. If it throws, that connection is closed.
        public TcpMessageServer(int port, Action<TcpMessageConnection, string> onMessage)
        {
            this.onMessage = onMessage;
            listener = CreateListener(port);
            listener.Start();
            new Thread(AcceptLoop) { IsBackground = true, Name = "TcpMessageServer accept" }.Start();
        }

        static TcpListener CreateListener(int port)
        {
            if (!Socket.OSSupportsIPv6)
            {
                return new TcpListener(IPAddress.Any, port);
            }

            TcpListener dualStackListener = new TcpListener(IPAddress.IPv6Any, port);
            dualStackListener.Server.DualMode = true;
            return dualStackListener;
        }

        public void Stop()
        {
            stopped = true;
            listener.Stop();
            foreach (TcpMessageConnection connection in connections.Keys)
            {
                connection.Close();
            }
        }

        void AcceptLoop()
        {
            bool isFailing = false;
            while (!stopped)
            {
                TcpClient? client = null;
                try
                {
                    client = listener.AcceptTcpClient();
                    TcpClient acceptedClient = client;
                    new Thread(() => ServeConnection(acceptedClient)) { IsBackground = true, Name = "TcpMessageServer connection" }.Start();
                    isFailing = false;
                }
                catch (Exception ex)
                {
                    client?.Close();
                    if (stopped) return;

                    // Keeps trying, or no one could connect again until a restart. Only the first failure in a row is logged
                    if (!isFailing) Logger.LogRelease($"Failed to accept a TCP connection, retrying: {ex}");
                    isFailing = true;
                    Thread.Sleep(100);
                }
            }
        }

        void ServeConnection(TcpClient client)
        {
            TcpMessageConnection? connection = null;
            try
            {
                client.NoDelay = true;
                client.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);
                client.Client.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveTime, 60);
                client.Client.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveInterval, 10);

                connection = new TcpMessageConnection(client);
                connections[connection] = true;
                connection.SetReadTimeout(FirstMessageTimeoutMs);
                while (!stopped)
                {
                    string message = connection.Read();
                    connection.SetReadTimeout(Timeout.Infinite);
                    onMessage(connection, message);
                }
            }
            catch (Exception)
            {
                // Connection closed, timed out, or sent something that isn't a valid message. Nothing to report either way.
            }
            finally
            {
                if (connection != null)
                {
                    connections.TryRemove(connection, out _);
                }
                client.Close();
            }
        }
    }
}
