using System.Net;
using System.Security.Cryptography;
using Lidgren.Network;
using Shared;

namespace Royale2D
{
    // Lists open matches and introduces joiners to their hosts. Players then connect straight to the host, so no match traffic comes through here.
    // Runs on one thread
    public class MasterServer
    {
        // Over three missed keepalives
        const double MatchTimeoutSeconds = 35;
        const int MaxMatches = 5000;
        const int MaxMatchesPerIp = 20;
        const int MaxMessagesPerIpPerSecond = 100;
        const int MaxIdLength = 64;

        class HostedMatch
        {
            public int matchId;
            public string hostToken = "";
            public string backCompatId = "";
            public string matchName = "";
            public int playerCount;
            public bool isOpen;
            public bool isPrivate;
            public IPEndPoint endPoint = null!;
            public IPEndPoint? localEndPoint;
            public ulong confirmKey;
            public bool confirmed;
            public double lastSeenTime;
        }

        readonly NetPeer peer;
        readonly Dictionary<string, HostedMatch> matchesByToken = new();
        readonly Dictionary<int, HostedMatch> matchesById = new();
        readonly Dictionary<IPAddress, int> messageCounts = new();
        double nextSecondTime;
        volatile bool stopped;

        public MasterServer()
        {
            var config = new NetPeerConfiguration("master_server");
            config.Port = MasterServerProtocol.UdpPort;
            config.MaximumTransmissionUnit = NetcodeConfig.MaxUdpPacketBytes;
            config.EnableMessageType(NetIncomingMessageType.UnconnectedData);
            peer = new NetPeer(config);
            peer.Start();
        }

        public void Stop()
        {
            stopped = true;
        }

        public void Run()
        {
            while (!stopped)
            {
                NetIncomingMessage? im;
                while ((im = peer.ReadMessage()) != null)
                {
                    try
                    {
                        if (im.MessageType == NetIncomingMessageType.UnconnectedData && im.SenderEndPoint != null) OnMessage(im, im.SenderEndPoint);
                    }
                    catch (Exception ex)
                    {
                        Logger.LogRelease("Exception when handling a message: " + ex);
                    }
                    peer.Recycle(im);
                }

                if (NetTime.Now >= nextSecondTime)
                {
                    nextSecondTime = NetTime.Now + 1;
                    messageCounts.Clear();
                    RemoveTimedOutMatches();
                }
                peer.MessageReceivedEvent.WaitOne(100);
            }
            peer.Shutdown("Server shutdown.");
        }

        void OnMessage(NetIncomingMessage im, IPEndPoint senderEndPoint)
        {
            int messageCount = messageCounts.GetValueOrDefault(senderEndPoint.Address) + 1;
            // Copied since Lidgren may reuse its own
            var sender = new IPEndPoint(new IPAddress(senderEndPoint.Address.GetAddressBytes()), senderEndPoint.Port);
            messageCounts[sender.Address] = messageCount;
            if (messageCount > MaxMessagesPerIpPerSecond) return;

            switch (MasterServerProtocol.TryRead(im))
            {
                case MasterRegister register: OnRegister(register, sender); break;
                case MasterUnregister unregister: OnUnregister(unregister, sender); break;
                case MasterListRequest listRequest: OnListRequest(listRequest, sender, im.LengthBytes); break;
                case MasterJoinRequest joinRequest: OnJoinRequest(joinRequest, sender); break;
            }
        }

        void OnRegister(MasterRegister register, IPEndPoint sender)
        {
            if (string.IsNullOrEmpty(register.hostToken) || register.hostToken.Length > MaxIdLength || (register.backCompatId ?? "").Length > MaxIdLength) return;

            if (!matchesByToken.TryGetValue(register.hostToken, out HostedMatch? match))
            {
                if (matchesById.Count >= MaxMatches || matchesById.Values.Count(m => m.endPoint.Address.Equals(sender.Address)) >= MaxMatchesPerIp)
                {
                    MasterServerProtocol.Send(peer, sender, new MasterRegisterReply { error = "The master server is full. Try again later." });
                    return;
                }

                match = new HostedMatch { hostToken = register.hostToken, matchId = GetFreeMatchId(register.matchId, register.isPrivate) };
                matchesByToken[match.hostToken] = match;
                matchesById[match.matchId] = match;
            }

            // The host has to echo a key sent to its address, or anyone could list a match at someone else's
            if (!sender.Equals(match.endPoint))
            {
                match.endPoint = sender;
                match.confirmed = false;
                match.confirmKey = BitConverter.ToUInt64(RandomNumberGenerator.GetBytes(sizeof(ulong))) | 1;
            }
            else if (!match.confirmed && register.confirmKey == match.confirmKey)
            {
                match.confirmed = true;
                Logger.LogRelease($"Match {match.matchId} registered from {sender}");
            }

            match.backCompatId = register.backCompatId ?? "";
            match.matchName = MatchSettings.SanitizeMatchName(register.matchName);
            match.playerCount = register.playerCount;
            match.isOpen = register.isOpen;
            match.isPrivate = register.isPrivate;
            match.localEndPoint = MasterServerProtocol.TryParseEndPoint(register.localIpv4, register.localPort);
            match.lastSeenTime = NetTime.Now;
            MasterServerProtocol.Send(peer, sender, new MasterRegisterReply { matchId = match.matchId, confirmKey = match.confirmKey, confirmed = match.confirmed });
        }

        // Private ids are random and above where public ones count up to, so private matches are hard to find by guessing
        int GetFreeMatchId(int requestedId, bool isPrivate)
        {
            (int min, int max) = isPrivate ? (NetcodeConfig.MinPrivateMatchId, NetcodeConfig.MaxPrivateMatchId) : (1, NetcodeConfig.MinPrivateMatchId - 1);
            if (requestedId >= min && requestedId <= max && !matchesById.ContainsKey(requestedId)) return requestedId;

            int id = min;
            // MaxMatches is well under either range, so there's always a free one
            do id = isPrivate ? Random.Shared.Next(min, max + 1) : id + (matchesById.ContainsKey(id) ? 1 : 0);
            while (matchesById.ContainsKey(id));
            return id;
        }

        void OnUnregister(MasterUnregister unregister, IPEndPoint sender)
        {
            if (matchesByToken.TryGetValue(unregister.hostToken ?? "", out HostedMatch? match)) RemoveMatch(match, "closed by its host");
        }

        void OnListRequest(MasterListRequest request, IPEndPoint sender, int requestBytes)
        {
            List<HostedMatch> openMatches = matchesById.Values.Where(m => m.confirmed && m.isOpen && !m.isPrivate && m.backCompatId == request.backCompatId)
                .OrderBy(m => m.matchId).ToList();
            var reply = new MasterListReply { offset = request.offset, totalCount = openMatches.Count };
            for (int i = Math.Max(0, request.offset); i < openMatches.Count; i++)
            {
                HostedMatch match = openMatches[i];
                reply.matches.Add(new OpenMatchInfo { matchId = match.matchId, matchName = match.matchName, playerCount = match.playerCount });
                if (MasterServerProtocol.GetMessageBytes(reply) > requestBytes)
                {
                    reply.matches.RemoveAt(reply.matches.Count - 1);
                    break;
                }
            }
            if (MasterServerProtocol.GetMessageBytes(reply) <= requestBytes) MasterServerProtocol.Send(peer, sender, reply);
        }

        // Also answered for matches that already started, since players' direct connection sockets are introduced then. The host itself
        // refuses anyone who can't join
        void OnJoinRequest(MasterJoinRequest request, IPEndPoint sender)
        {
            if (string.IsNullOrEmpty(request.token) || request.token.Length > MaxIdLength) return;

            if (!matchesById.TryGetValue(request.matchId, out HostedMatch? match) || !match.confirmed)
            {
                MasterServerProtocol.Send(peer, sender, new MasterJoinReply { error = "Match not found. It may have ended, or the match ID is wrong." });
                return;
            }
            if (match.backCompatId != request.backCompatId)
            {
                MasterServerProtocol.Send(peer, sender, new MasterJoinReply { error = "You and the host are on incompatible game versions." });
                return;
            }

            // Both sides punch towards the local and public addresses, and the joiner uses whichever gets through. Local ones only help on the same
            // network, and are whatever the joiner claims, so otherwise they'd let anyone make a host send packets to an address of their choice
            IPEndPoint? joinerLocal = MasterServerProtocol.TryParseEndPoint(request.localIpv4, request.localPort);
            bool useLocal = match.endPoint.Address.Equals(sender.Address) && match.localEndPoint != null && joinerLocal != null;
            peer.Introduce(useLocal ? match.localEndPoint! : match.endPoint, match.endPoint, useLocal ? joinerLocal! : sender, sender, request.token);
            MasterServerProtocol.Send(peer, sender, new MasterJoinReply());
        }

        void RemoveTimedOutMatches()
        {
            foreach (HostedMatch match in matchesById.Values.Where(m => NetTime.Now - m.lastSeenTime > MatchTimeoutSeconds).ToList())
            {
                RemoveMatch(match, "timed out");
            }
        }

        void RemoveMatch(HostedMatch match, string reason)
        {
            matchesByToken.Remove(match.hostToken);
            matchesById.Remove(match.matchId);
            if (match.confirmed) Logger.LogRelease($"Match {match.matchId} removed: {reason}");
        }
    }
}
