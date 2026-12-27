using Lidgren.Network;
using Shared;

namespace Royale2D
{
    public static class UdpHelper
    {
        // Every message starts with its id and payload length. Peer input messages also have their recipients and sender in between, so the
        // relay server can forward them without deserializing them (see TryReadPeerInputHeader)
        const int HeaderBytes = sizeof(byte) + sizeof(ushort);
        const int PeerInputSenderBytes = sizeof(byte);

        // Returns null, after logging it in debug, if a peer input message is malformed. Peer inputs from other players reach here unchecked,
        // since the relay server forwards them without deserializing them, so a bad one is dropped like a lost packet. Any other message
        // still throws, since only peer inputs are forwarded unchecked, so failing to read anything else is a bug
        public static IUdpMessage? TryGet(NetIncomingMessage im)
        {
            if (im.LengthBytes == 0 || im.PeekByte() != UdpMessageId.PeerToPeerInput)
            {
                return Get(im);
            }

            try
            {
                return Get(im);
            }
            catch (Exception ex)
            {
                Logger.Log($"Dropped a malformed UDP message from {im.SenderEndPoint}: {ex.Message}");
                return null;
            }
        }

        public static IUdpMessage Get(NetIncomingMessage im)
        {
            byte udpMessageId = im.ReadByte();
            PeerInputRecipients? peerInputRecipients = null;
            byte peerInputSenderId = 0;
            if (udpMessageId == UdpMessageId.PeerToPeerInput)
            {
                peerInputRecipients = new PeerInputRecipients();
                peerInputRecipients.Read(im);
                peerInputSenderId = im.ReadByte();
            }
            ReadOnlySpan<byte> bytes = ReadPayload(im, im.ReadUInt16());

            if (udpMessageId == UdpMessageId.MatchSync)
            {
                return NetcodeSerialization.Deserialize<ServerToClientMatchSyncUM>(bytes);
            }
            else if (udpMessageId == UdpMessageId.PeerToPeerInput)
            {
                PeerToPeerInputUM peerInput = NetcodeSerialization.Deserialize<PeerToPeerInputUM>(bytes);
                peerInput.recipients = peerInputRecipients!;
                peerInput.senderId = peerInputSenderId;
                peerInput.Decode();
                return peerInput;
            }
            else if (udpMessageId == UdpMessageId.ClientToServerDcFrames)
            {
                return NetcodeSerialization.Deserialize<ClientToServerDcFramesUM>(bytes);
            }
            else if (udpMessageId == UdpMessageId.ServerToClientDcFrames)
            {
                return NetcodeSerialization.Deserialize<ServerToClientDcFramesUM>(bytes);
            }
            else if (udpMessageId == UdpMessageId.ClientToServerDesyncDetect)
            {
                return NetcodeSerialization.Deserialize<ClientToServerDesyncDetectUM>(bytes);
            }
            else if (udpMessageId == UdpMessageId.ClientToServerTextMessage)
            {
                return NetcodeSerialization.Deserialize<ClientToServerTextMessageUM>(bytes);
            }
            else if (udpMessageId == UdpMessageId.ServerToClientTextMessage)
            {
                return NetcodeSerialization.Deserialize<ServerToClientTextMessageUM>(bytes);
            }
            else if (udpMessageId == UdpMessageId.ClientToServerSetPaused)
            {
                return NetcodeSerialization.Deserialize<ClientToServerSetPausedUM>(bytes);
            }
            else if (udpMessageId == UdpMessageId.ClientToServerMapMarker)
            {
                return NetcodeSerialization.Deserialize<ClientToServerMapMarkerUM>(bytes);
            }
            else if (udpMessageId == UdpMessageId.ServerToClientMapMarker)
            {
                return NetcodeSerialization.Deserialize<ServerToClientMapMarkerUM>(bytes);
            }
            else if (udpMessageId == UdpMessageId.ClientToServerHostCommand)
            {
                return NetcodeSerialization.Deserialize<ClientToServerHostCommandUM>(bytes);
            }
            else if (udpMessageId == UdpMessageId.ServerToClientJoinAccepted)
            {
                return NetcodeSerialization.Deserialize<ServerToClientJoinAcceptedUM>(bytes);
            }
            else if (udpMessageId == UdpMessageId.ServerToClientRequestReply)
            {
                return NetcodeSerialization.Deserialize<ServerToClientRequestReplyUM>(bytes);
            }
            else if (udpMessageId == UdpMessageId.ClientToServerStartMatch)
            {
                return NetcodeSerialization.Deserialize<ClientToServerStartMatchUM>(bytes);
            }
            else if (udpMessageId == UdpMessageId.ClientToServerChangeAlliance)
            {
                return NetcodeSerialization.Deserialize<ClientToServerChangeAllianceUM>(bytes);
            }
            else if (udpMessageId == UdpMessageId.ClientToServerChangeMatchSettings)
            {
                return NetcodeSerialization.Deserialize<ClientToServerChangeMatchSettingsUM>(bytes);
            }
            else if (udpMessageId == UdpMessageId.ClientToServerSetSpawnItems)
            {
                return NetcodeSerialization.Deserialize<ClientToServerSetSpawnItemsUM>(bytes);
            }

            throw new Exception("Udp message id not found");
        }

        // The payload is read in place, so it's only valid until the message is recycled
        static ReadOnlySpan<byte> ReadPayload(NetIncomingMessage im, ushort payloadLength)
        {
            if (payloadLength > im.LengthBytes - im.PositionInBytes)
            {
                throw new Exception($"UDP message payload of {payloadLength} bytes is longer than the rest of the message");
            }
            return new ReadOnlySpan<byte>(im.Data, im.PositionInBytes, payloadLength);
        }

        // For the relay server: reads a peer input message's header into recipients and returns true, or returns false without reading
        // anything for any other message. Throws if the header is malformed. Forward it with ForwardPeerInput
        public static bool TryReadPeerInputHeader(NetIncomingMessage im, PeerInputRecipients recipients, out ushort payloadLength)
        {
            payloadLength = 0;
            if (im.LengthBytes == 0 || im.PeekByte() != UdpMessageId.PeerToPeerInput) return false;

            im.ReadByte();
            recipients.Read(im);
            // The sender's claimed id, which the relay server replaces when forwarding
            im.ReadByte();
            payloadLength = im.ReadUInt16();
            ReadPayload(im, payloadLength);
            return true;
        }

        // Sends the recipient at recipientIndex the payload as is, with only its own entry of recipients and senderId as the sender
        public static void ForwardPeerInput(NetPeer peer, NetConnection recipient, NetIncomingMessage im, PeerInputRecipients recipients, int recipientIndex,
            byte senderId, ushort payloadLength)
        {
            NetOutgoingMessage om = peer.CreateMessage(HeaderBytes + PeerInputSenderBytes + recipients.GetWriteByteSize(recipientIndex) + payloadLength);
            om.Write(UdpMessageId.PeerToPeerInput);
            recipients.Write(om, recipientIndex);
            om.Write(senderId);
            om.Write(payloadLength);
            om.Write(ReadPayload(im, payloadLength));
            peer.SendMessage(om, recipient, PeerToPeerInputUM.DeliveryMethod);
        }

        // Generic so protobuf-net serializes the concrete message type, see NetcodeSerialization
        public static void Send<T>(NetPeer peer, NetConnection recipient, T udpMessage) where T : IUdpMessage
        {
            NetOutgoingMessage om = peer.CreateMessage();
            WriteMessage(om, udpMessage);
            peer.SendMessage(om, recipient, udpMessage.netDeliveryMethod);
        }

        public static void SendSerialized(NetPeer peer, NetConnection recipient, IUdpMessage udpMessage, byte[] payloadBytes)
        {
            NetOutgoingMessage om = peer.CreateMessage();
            WriteSerializedMessage(om, udpMessage, payloadBytes);
            peer.SendMessage(om, recipient, udpMessage.netDeliveryMethod);
        }

        public static void Send<T>(NetClient client, T udpMessage) where T : IUdpMessage
        {
            NetOutgoingMessage om = client.CreateMessage();
            WriteMessage(om, udpMessage);
            client.SendMessage(om, udpMessage.netDeliveryMethod);
        }

        public static void SendSerialized(NetClient client, IUdpMessage udpMessage, byte[] payloadBytes)
        {
            NetOutgoingMessage om = client.CreateMessage();
            WriteSerializedMessage(om, udpMessage, payloadBytes);
            client.SendMessage(om, udpMessage.netDeliveryMethod);
        }

        public static void Send<T>(NetServer server, T udpMessage) where T : IUdpMessage
        {
            NetOutgoingMessage om = server.CreateMessage();
            WriteMessage(om, udpMessage);

            foreach (NetConnection connection in server.Connections)
            {
                if (!connection.RemoteEndPoint.Equals(server.Configuration.LocalAddress))
                {
                    server.SendMessage(om, connection, udpMessage.netDeliveryMethod);
                }
            }
        }

        static void WriteMessage<T>(NetOutgoingMessage om, T udpMessage) where T : IUdpMessage
        {
            byte[] bytes = NetcodeSerialization.Serialize(udpMessage);
            WriteSerializedMessage(om, udpMessage, bytes);
        }

        static void WriteSerializedMessage(NetOutgoingMessage om, IUdpMessage udpMessage, byte[] payloadBytes)
        {
            om.Write(udpMessage.id);
            if (udpMessage is PeerToPeerInputUM peerInput)
            {
                peerInput.recipients.Write(om);
                om.Write(peerInput.senderId);
            }
            ValidateUdpMessageSize(udpMessage, GetPacketByteSize(udpMessage, payloadBytes));
            om.Write((ushort)payloadBytes.Length);
            om.Write(payloadBytes);
        }

        public static byte[] SerializePayload<T>(T udpMessage) where T : IUdpMessage
        {
            return NetcodeSerialization.Serialize(udpMessage);
        }

        public static int GetPacketByteSize(IUdpMessage udpMessage, byte[] payloadBytes)
        {
            return HeaderBytes + (udpMessage is PeerToPeerInputUM peerInput ? PeerInputSenderBytes + peerInput.recipients.GetWriteByteSize() : 0) + payloadBytes.Length;
        }

        static void ValidateUdpMessageSize(IUdpMessage udpMessage, int packetByteSize)
        {
            // These carry the match settings and every player, so they're expected to be large. They're reliable, so Lidgren can fragment them
            if (udpMessage is ServerToClientMatchSyncUM or ServerToClientJoinAcceptedUM or ClientToServerChangeMatchSettingsUM) return;

            if (packetByteSize > NetcodeConfig.UdpPacketWarningBytes)
            {
                Logger.Log($"Warning: UDP message {udpMessage.GetType().Name} is {packetByteSize} bytes, over warning threshold {NetcodeConfig.UdpPacketWarningBytes} bytes.");
            }

#if DEBUG
            if (udpMessage is not PeerToPeerInputUM && packetByteSize > NetcodeConfig.MaxUdpPacketBytes)
            {
                throw new Exception($"UDP message {udpMessage.GetType().Name} is {packetByteSize} bytes, over MTU {NetcodeConfig.MaxUdpPacketBytes} bytes.");
            }
#endif
        }
    }
}
