using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Lidgren.Network;
using Shared;

namespace Royale2D
{
    public static class MasterServerClient
    {
        const int ListRequestBytes = 1000;
        const double RetrySeconds = 0.5;
        // Far past any real list, so a broken master server can't keep the loop going
        const int MaxListedMatches = 1000;

        // Blocks on DNS
        public static IPEndPoint Resolve(string host)
        {
            try
            {
                IPAddress address = IPAddress.TryParse(host, out IPAddress? parsed) ? parsed
                    : Dns.GetHostAddresses(host).First(a => a.AddressFamily == AddressFamily.InterNetwork);
                return new IPEndPoint(address, MasterServerProtocol.UdpPort);
            }
            catch (Exception ex)
            {
                Logger.LogRelease($"Couldn't resolve master server {host}: {ex}");
                throw new Exception("Couldn't find that server address.", ex);
            }
        }

        // The open matches for this game version, sorted by id. Blocks, and throws if the master server doesn't answer
        public static List<OpenMatchInfo> GetOpenMatches(string host, float timeoutSeconds)
        {
            IPEndPoint masterEndPoint = Resolve(host);
            var config = new NetPeerConfiguration(Versions.BackCompatId);
            config.EnableMessageType(NetIncomingMessageType.UnconnectedData);
            var peer = new NetPeer(config);
            peer.Start();
            try
            {
                var matches = new List<OpenMatchInfo>();
                while (true)
                {
                    MasterListReply reply = RequestList(peer, masterEndPoint, matches.Count, timeoutSeconds);
                    matches.AddRange(reply.matches);
                    if (reply.matches.Count == 0 || matches.Count >= Math.Min(reply.totalCount, MaxListedMatches)) break;
                }
                // The list can shift between requests
                return matches.DistinctBy(m => m.matchId).OrderBy(m => m.matchId).ToList();
            }
            finally
            {
                peer.Shutdown("done");
            }
        }

        static MasterListReply RequestList(NetPeer peer, IPEndPoint masterEndPoint, int offset, float timeoutSeconds)
        {
            Stopwatch stopwatch = Stopwatch.StartNew();
            double nextSendTime = 0;
            while (stopwatch.Elapsed.TotalSeconds < timeoutSeconds)
            {
                if (stopwatch.Elapsed.TotalSeconds >= nextSendTime)
                {
                    nextSendTime = stopwatch.Elapsed.TotalSeconds + RetrySeconds;
                    MasterServerProtocol.Send(peer, masterEndPoint, new MasterListRequest { backCompatId = Versions.BackCompatId, offset = offset }, ListRequestBytes);
                }

                NetIncomingMessage? im;
                while ((im = peer.ReadMessage()) != null)
                {
                    IMasterMessage? message = im.MessageType == NetIncomingMessageType.UnconnectedData && masterEndPoint.Equals(im.SenderEndPoint) ? MasterServerProtocol.TryRead(im) : null;
                    peer.Recycle(im);
                    if (message is MasterListReply reply && reply.offset == offset) return reply;
                }
                Thread.Sleep(5);
            }
            throw new Exception(NoResponseError);
        }

        public static string NoResponseError => $"No response from the master server. Check the address, and that it allows UDP port {MasterServerProtocol.UdpPort}.";
    }

    // Asks the master server to introduce one of this player's sockets to a match's host, so the host's router lets it in.
    // Each socket needs its own
    public class HostIntroducer
    {
        const double RetrySeconds = 0.5;

        public readonly IPEndPoint masterEndPoint;
        readonly int matchId;
        readonly string localIpv4;
        public readonly string token = Guid.NewGuid().ToString();
        double nextRequestTime;

        public HostIntroducer(IPEndPoint masterEndPoint, int matchId, string localIpv4)
        {
            this.masterEndPoint = masterEndPoint;
            this.matchId = matchId;
            this.localIpv4 = localIpv4;
        }

        public HostIntroducer CreateForOtherSocket() => new HostIntroducer(masterEndPoint, matchId, localIpv4);

        // Call repeatedly until the socket gets through to the host
        public void Update(NetPeer peer)
        {
            if (NetTime.Now < nextRequestTime) return;
            nextRequestTime = NetTime.Now + RetrySeconds;
            MasterServerProtocol.Send(peer, masterEndPoint, new MasterJoinRequest
            {
                backCompatId = Versions.BackCompatId,
                matchId = matchId,
                localIpv4 = localIpv4,
                localPort = peer.Port,
                token = token
            });
        }
    }
}
