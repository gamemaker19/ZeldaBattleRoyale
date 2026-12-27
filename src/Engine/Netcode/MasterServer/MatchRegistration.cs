using System.Net;
using Lidgren.Network;
using Shared;

namespace Royale2D
{
    // Keeps the host's match registered with a master server. Lidgren punches towards the joiners it introduces by itself. Outlives restarts,
    // so a restarted match keeps its id. Everything runs on the match thread, except waiting and unregistering
    public class MatchRegistration
    {
        // Well under the 30 seconds or so routers keep an idle UDP mapping open
        const double KeepAliveSeconds = 10;
        const double RetrySeconds = 1;
        const double LostContactSeconds = 35;

        readonly IPEndPoint masterEndPoint;
        readonly string localIpv4;
        readonly string hostToken = Guid.NewGuid().ToString();
        readonly ManualResetEventSlim answered = new(false);
        volatile string error = "";
        volatile int _matchId;
        public int matchId => _matchId;

        ulong confirmKey;
        bool confirmed;
        double nextSendTime;
        double lastSendTime = double.MinValue;
        double lastReplyTime;
        (string, int, bool, bool) sentInfo;

        public MatchRegistration(IPEndPoint masterEndPoint, string localIpv4)
        {
            this.masterEndPoint = masterEndPoint;
            this.localIpv4 = localIpv4;
        }

        // Blocks until the master server lists the match, or throws why it couldn't
        public void WaitUntilRegistered(float timeoutSeconds)
        {
            if (!answered.Wait(TimeSpan.FromSeconds(timeoutSeconds))) throw new Exception(MasterServerClient.NoResponseError);
            if (error != "") throw new Exception(error);
        }

        public void Update(RelayServerMatch match)
        {
            double now = NetTime.Now;
            if (confirmed && now - lastReplyTime > LostContactSeconds)
            {
                match.Log("Lost contact with the master server. The match isn't listed until it's back.", true);
                confirmed = false;
            }

            var info = (match.settings.matchName, match.players.Count, match.canJoin, match.settings.isPrivate);
            bool infoChanged = info != sentInfo && now - lastSendTime >= RetrySeconds;
            if (now < nextSendTime && !infoChanged) return;

            sentInfo = info;
            lastSendTime = now;
            nextSendTime = now + (confirmed ? KeepAliveSeconds : RetrySeconds);
            MasterServerProtocol.Send(match.server, masterEndPoint, new MasterRegister
            {
                backCompatId = Versions.BackCompatId,
                hostToken = hostToken,
                confirmKey = confirmKey,
                matchId = matchId,
                matchName = info.matchName,
                playerCount = info.Count,
                isOpen = info.canJoin,
                isPrivate = info.isPrivate,
                localIpv4 = localIpv4,
                localPort = match.server.Port
            });
        }

        public void OnUnconnectedMessage(NetIncomingMessage im, RelayServerMatch match)
        {
            if (!masterEndPoint.Equals(im.SenderEndPoint)) return;
            if (MasterServerProtocol.TryRead(im) is MasterRegisterReply reply) OnRegisterReply(reply, match);
        }

        void OnRegisterReply(MasterRegisterReply reply, RelayServerMatch match)
        {
            lastReplyTime = NetTime.Now;
            if (!string.IsNullOrEmpty(reply.error))
            {
                error = reply.error;
                confirmed = false;
                nextSendTime = NetTime.Now + KeepAliveSeconds;
                answered.Set();
                return;
            }

            _matchId = reply.matchId;
            match.settings.matchId = reply.matchId;
            confirmKey = reply.confirmKey;
            if (reply.confirmed)
            {
                if (!confirmed) match.Log("Registered with the master server as match " + reply.matchId, true);
                confirmed = true;
                error = "";
                answered.Set();
            }
            else
            {
                confirmed = false;
                nextSendTime = 0;
            }
        }

        // Best effort, since the master server drops matches it stops hearing from anyway
        public void Unregister(NetServer server)
        {
            MasterServerProtocol.Send(server, masterEndPoint, new MasterUnregister { hostToken = hostToken });
        }
    }
}
