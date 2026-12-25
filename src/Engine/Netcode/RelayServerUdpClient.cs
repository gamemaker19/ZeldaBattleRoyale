using Lidgren.Network;
using Shared;
using System.Diagnostics;

namespace Royale2D
{
    public class RelayServerUdpClient
    {
        public NetClient client;

        public string relayServerIp;
        public int relayServerUdpPort;
        public int sendFlushFrames;
        public Action<IUdpMessage> receiveCallback;
        public Action<string> disconnectCallback;
        Stopwatch heartbeatStopwatch;
        readonly List<IUdpMessage> messagesReceivedWhileConnecting = new();

        // How long Connect waits for the UDP handshake before giving up
        readonly float connectTimeoutSeconds;

        public RelayServerUdpClient(string relayServerIp, int relayServerUdpPort, float connectTimeoutSeconds, Action<IUdpMessage> receiveCallback, Action<string> disconnectCallback)
        {
            this.relayServerIp = relayServerIp;
            this.relayServerUdpPort = relayServerUdpPort;
            this.connectTimeoutSeconds = connectTimeoutSeconds;
            this.receiveCallback = receiveCallback;
            this.disconnectCallback = disconnectCallback;

            NetPeerConfiguration config = new NetPeerConfiguration(Versions.BackCompatId);
            config.MaximumConnections = NetcodeConfig.MaxConnections;
            config.MaximumTransmissionUnit = NetcodeConfig.MaxUdpPacketBytes;
            config.AutoFlushSendQueue = false;
            config.PingInterval = NetcodeConfig.PingIntervalSeconds;
            config.ConnectionTimeout = NetcodeConfig.RelayConnectionTimeoutSeconds;
            config.AcceptIncomingConnections = true;
            // Keep resending a lost handshake packet for the whole timeout, rather than Lidgren giving up after its default attempt count
            config.MaximumHandshakeAttempts = Math.Max(config.MaximumHandshakeAttempts, (int)Math.Ceiling(connectTimeoutSeconds / config.ResendHandshakeInterval));
#if DEBUG
            config.SimulatedMinimumLatency = NetcodeConfig.SimulatedMinimumLatency;
            config.SimulatedLoss = NetcodeConfig.SimulatedLoss;
            config.SimulatedDuplicatesChance = NetcodeConfig.SimulatedDuplicatesChance;
#endif
            client = new NetClient(config);
            client.Start();

            heartbeatStopwatch = new Stopwatch();
        }

        public void Connect(int playerId, string joinToken)
        {
            NetOutgoingMessage hailMessage = client.CreateMessage(playerId.ToString() + NetcodeConfig.HailSeparator + joinToken);
            client.Connect(relayServerIp, relayServerUdpPort, hailMessage);

            string? rejectReason = null;
            long timeoutMilliseconds = (long)(connectTimeoutSeconds * 1000);
            Stopwatch connectStopwatch = Stopwatch.StartNew();
            while (connectStopwatch.ElapsedMilliseconds < timeoutMilliseconds && client.ConnectionStatus != NetConnectionStatus.Connected)
            {
                // Reading is needed to finish the handshake. Data that arrives right as it connects is kept for UpdateReceive, since
                // dropping it would lose reliable messages
                NetIncomingMessage? im;
                while ((im = client.ReadMessage()) != null)
                {
                    if (im.MessageType == NetIncomingMessageType.Data)
                    {
                        IUdpMessage? udpMessage = UdpHelper.TryGet(im);
                        if (udpMessage != null) messagesReceivedWhileConnecting.Add(udpMessage);
                    }
                    else if (im.MessageType == NetIncomingMessageType.StatusChanged && (NetConnectionStatus)im.ReadByte() == NetConnectionStatus.Disconnected)
                    {
                        rejectReason = im.ReadString();
                    }
                    client.Recycle(im);
                }

                if (rejectReason != null)
                {
                    break;
                }

                Thread.Sleep(100);
            }

            if (client.ConnectionStatus != NetConnectionStatus.Connected)
            {
                throw new Exception(RelayErrorMessages.ForUdpConnectFailure(rejectReason, relayServerIp, relayServerUdpPort));
            }
        }

        public void UpdateSend()
        {
            client.FlushSendQueue();
        }

        public void UpdateReceive()
        {
            heartbeatStopwatch.Start(); // Start here instead of constructor to avoid building up a potentially huge value at first and tripping up IsLagging()
            if (messagesReceivedWhileConnecting.Count > 0)
            {
                foreach (IUdpMessage udpMessage in messagesReceivedWhileConnecting)
                {
                    receiveCallback.Invoke(udpMessage);
                }
                messagesReceivedWhileConnecting.Clear();
            }

            NetIncomingMessage? im;
            while ((im = client.ReadMessage()) != null)
            {
                // handle incoming message
                switch (im.MessageType)
                {
                    case NetIncomingMessageType.Data:
                        IUdpMessage? udpMessage = UdpHelper.TryGet(im);
                        if (udpMessage != null) receiveCallback.Invoke(udpMessage);
                        break;
                    case NetIncomingMessageType.StatusChanged:
                        NetConnectionStatus status = (NetConnectionStatus)im.ReadByte();
                        if (status == NetConnectionStatus.Disconnected)
                        {
                            string reason = im.ReadString();
                            if (!MatchDisconnectMessages.IsIntentionalDisconnect(reason))
                            {
                                Logger.LogRelease("Disconnected from relay server. Reason: " + reason);
                            }
                            disconnectCallback.Invoke(reason);
                        }
                        break;
                    default:
                        break;
                }
                heartbeatStopwatch.Restart();
                client.Recycle(im);
            }
        }

        public void Disconnect(string reason)
        {
            // Shutdown even if the server dropped us first, since only it closes the socket and stops Lidgren's network thread
            client.Shutdown(reason);
        }

        public bool IsLagging()
        {
            return heartbeatStopwatch.ElapsedMilliseconds > NetcodeConfig.ConnectionLagTimeoutMilliseconds;
        }
    }
}
