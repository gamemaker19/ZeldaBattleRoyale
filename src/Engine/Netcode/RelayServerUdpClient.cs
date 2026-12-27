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
        public Action<IUdpMessage> receiveCallback = _ => { };
        public Action<string> disconnectCallback = _ => { };
        Stopwatch heartbeatStopwatch;
        int lastRequestId;
        // Finds the host through a master server. Null when its address is already known
        readonly HostIntroducer? introducer;

        // Read while blocking on a reply, and kept for UpdateReceive, since dropping them would lose reliable messages
        readonly List<IUdpMessage> deferredMessages = new();
        string? deferredDisconnectReason;

        // How long Connect waits to be let into the match before giving up
        readonly float connectTimeoutSeconds;
        readonly float requestTimeoutSeconds;

        public RelayServerUdpClient(string relayServerIp, int relayServerUdpPort, float connectTimeoutSeconds, float requestTimeoutSeconds, HostIntroducer? introducer = null)
        {
            this.introducer = introducer;
            this.relayServerIp = relayServerIp;
            this.relayServerUdpPort = relayServerUdpPort;
            this.connectTimeoutSeconds = connectTimeoutSeconds;
            this.requestTimeoutSeconds = requestTimeoutSeconds;

            NetPeerConfiguration config = new NetPeerConfiguration(Versions.BackCompatId);
            config.MaximumConnections = NetcodeConfig.MaxConnections;
            config.MaximumTransmissionUnit = NetcodeConfig.MaxUdpPacketBytes;
            config.AutoFlushSendQueue = false;
            config.PingInterval = NetcodeConfig.PingIntervalSeconds;
            config.ConnectionTimeout = NetcodeConfig.RelayConnectionTimeoutSeconds;
            config.AcceptIncomingConnections = true;
            if (introducer != null)
            {
                config.EnableMessageType(NetIncomingMessageType.UnconnectedData);
                config.EnableMessageType(NetIncomingMessageType.NatIntroductionSuccess);
            }
            // A lost handshake packet only costs one short attempt
            config.ResendHandshakeInterval = 1;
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

        // Connects and joins the match in one step. Blocks, and throws if it couldn't join
        public ServerToClientJoinAcceptedUM Connect(PlayerRequestData playerRequestData)
        {
            if (introducer != null) FindHost(introducer);

            NetOutgoingMessage hailMessage = client.CreateMessage(NetcodeSerialization.SerializeBase64(playerRequestData));
            try
            {
                client.Connect(relayServerIp, relayServerUdpPort, hailMessage);
            }
            catch (Exception ex)
            {
                throw new Exception(RelayErrorMessages.ForAddressFailure(ex, relayServerIp), ex);
            }

            ServerToClientJoinAcceptedUM? joinAccepted = WaitForMessage<ServerToClientJoinAcceptedUM>(_ => true, connectTimeoutSeconds, out bool connected);
            return joinAccepted ?? throw new Exception(RelayErrorMessages.ForConnectFailure(deferredDisconnectReason, connected, relayServerIp, relayServerUdpPort, introducer != null));
        }

        // Has the master server introduce this socket to the host, then waits for Lidgren to punch through to it
        void FindHost(HostIntroducer introducer)
        {
            bool introduced = false;
            Stopwatch stopwatch = Stopwatch.StartNew();
            while (stopwatch.Elapsed.TotalSeconds < (introduced ? connectTimeoutSeconds : requestTimeoutSeconds))
            {
                introducer.Update(client);
                NetIncomingMessage? im;
                while ((im = client.ReadMessage()) != null)
                {
                    if (im.MessageType == NetIncomingMessageType.NatIntroductionSuccess && im.SenderEndPoint != null && im.ReadString() == introducer.token)
                    {
                        relayServerIp = im.SenderEndPoint.Address.ToString();
                        relayServerUdpPort = im.SenderEndPoint.Port;
                        Logger.LogRelease($"Punched through to the host at {im.SenderEndPoint}");
                        client.Recycle(im);
                        return;
                    }

                    IMasterMessage? message = im.MessageType == NetIncomingMessageType.UnconnectedData && introducer.masterEndPoint.Equals(im.SenderEndPoint)
                        ? MasterServerProtocol.TryRead(im) : null;
                    client.Recycle(im);
                    if (message is not MasterJoinReply reply) continue;

                    if (!string.IsNullOrEmpty(reply.error)) throw new Exception(reply.error);
                    introduced = true;
                }
                Thread.Sleep(5);
            }
            throw new Exception(introduced ? RelayErrorMessages.PunchFailedError : MasterServerClient.NoResponseError);
        }

        // Blocks until the relay server answers, which freezes the game for that long, so it's only for menus. Throws if the request was refused
        // or not answered. It could still have gone through in the latter case
        public void SendRequest<T>(T request) where T : IRequestUM
        {
            if (client.ConnectionStatus != NetConnectionStatus.Connected) throw new Exception("Not connected to the server.");

            int requestId = ++lastRequestId;
            request.requestId = requestId;
            UdpHelper.Send(client, request);
            client.FlushSendQueue();

            ServerToClientRequestReplyUM? reply = WaitForMessage<ServerToClientRequestReplyUM>(r => r.requestId == requestId, requestTimeoutSeconds, out _);
            if (reply == null)
            {
                throw new Exception(deferredDisconnectReason != null ? "Lost connection to the server." : "The server took too long to respond.");
            }
            if (!string.IsNullOrEmpty(reply.errorMessage)) throw new Exception(reply.errorMessage);
        }

        // Returns null if it timed out or the connection closed first
        T? WaitForMessage<T>(Predicate<T> isWanted, float timeoutSeconds, out bool connected) where T : class, IUdpMessage
        {
            connected = false;
            Stopwatch stopwatch = Stopwatch.StartNew();
            while (deferredDisconnectReason == null && stopwatch.Elapsed.TotalSeconds < timeoutSeconds)
            {
                T? wanted = null;
                NetIncomingMessage? im;
                while (wanted == null && (im = client.ReadMessage()) != null)
                {
                    if (im.MessageType == NetIncomingMessageType.Data)
                    {
                        IUdpMessage? udpMessage = UdpHelper.TryGet(im);
                        if (udpMessage is T message && isWanted(message)) wanted = message;
                        else if (udpMessage != null) deferredMessages.Add(udpMessage);
                    }
                    else if (im.MessageType == NetIncomingMessageType.StatusChanged)
                    {
                        NetConnectionStatus status = (NetConnectionStatus)im.ReadByte();
                        if (status == NetConnectionStatus.Connected) connected = true;
                        else if (status == NetConnectionStatus.Disconnected) deferredDisconnectReason = im.ReadString();
                    }
                    client.Recycle(im);
                }

                if (wanted != null) return wanted;
                Thread.Sleep(1);
            }
            return null;
        }

        public HostIntroducer? CreateIntroducerForOtherSocket() => introducer?.CreateForOtherSocket();

        public void UpdateSend()
        {
            client.FlushSendQueue();
        }

        public void UpdateReceive()
        {
            heartbeatStopwatch.Start(); // Start here instead of constructor to avoid building up a potentially huge value at first and tripping up IsLagging()
            if (deferredMessages.Count > 0)
            {
                foreach (IUdpMessage udpMessage in deferredMessages)
                {
                    receiveCallback.Invoke(udpMessage);
                }
                deferredMessages.Clear();
            }

            if (deferredDisconnectReason != null)
            {
                string reason = deferredDisconnectReason;
                deferredDisconnectReason = null;
                OnDisconnected(reason);
                return;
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
                            OnDisconnected(im.ReadString());
                        }
                        break;
                    default:
                        break;
                }
                heartbeatStopwatch.Restart();
                client.Recycle(im);
            }
        }

        void OnDisconnected(string reason)
        {
            if (!MatchDisconnectMessages.IsIntentionalDisconnect(reason))
            {
                Logger.LogRelease("Disconnected from relay server. Reason: " + reason);
            }
            disconnectCallback.Invoke(reason);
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
