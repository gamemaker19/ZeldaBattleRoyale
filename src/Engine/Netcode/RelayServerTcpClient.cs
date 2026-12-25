using System.Net.Sockets;

namespace Royale2D
{
    public class RelayServerTcpClient
    {
        readonly string relayServerIp;
        readonly TimeSpan timeout;
        // Null after a failed request, until the next request reconnects
        TcpMessageConnection? connection;
        bool disconnected;

        public RelayServerTcpClient(string relayServerIp, float tcpTimeoutSeconds)
        {
            this.relayServerIp = relayServerIp;
            timeout = TimeSpan.FromSeconds(tcpTimeoutSeconds);
            connection = Connect();
        }

        TcpMessageConnection Connect()
        {
            TcpClient tcpClient = new TcpClient { NoDelay = true };
            try
            {
                tcpClient.ConnectAsync(relayServerIp, RelayServer.baseTcpPort).WaitAsync(timeout).GetAwaiter().GetResult();
            }
            catch (Exception e)
            {
                tcpClient.Dispose();
                throw new Exception(RelayErrorMessages.ForTcpConnectFailure(e, relayServerIp), e);
            }

            TcpMessageConnection newConnection = new TcpMessageConnection(tcpClient);
            newConnection.SetReadTimeout((int)timeout.TotalMilliseconds);
            return newConnection;
        }

        private TcpResponse<TResponse> SendTcpRequestNoThrow<TResponse>(ITcpRequest request)
        {
            if (disconnected)
            {
                return new TcpResponse<TResponse>("Not connected to the server.");
            }

            // Requests are stateless on the server (they carry the match and player ids), so a fresh connection can pick up where a failed one left off
            if (connection == null)
            {
                try
                {
                    connection = Connect();
                }
                catch (Exception e)
                {
                    return new TcpResponse<TResponse>(e.Message);
                }
            }

            string reply;
            try
            {
                connection.Send(request.tcpMessageId + NetcodeSerialization.SerializeBase64(request));
                reply = connection.Read();
            }
            catch (Exception e)
            {
                // A failed or timed out request leaves the connection in an unknown state, and a late reply would be misread as the answer to the next request
                CloseConnection();
                return new TcpResponse<TResponse>(RelayErrorMessages.ForTcpRequestFailure(e));
            }

            try
            {
                return NetcodeSerialization.DeserializeBase64<TcpResponse<TResponse>>(reply);
            }
            catch
            {
                CloseConnection();
                return new TcpResponse<TResponse>("The server sent a response this game couldn't read. Make sure you and the server are on the same game version.");
            }
        }

        // This is currently synchronous, which means it freezes the application until it succeeds. This is not the best UI experience but it makes the code far simpler and less bug prone
        // and since it's only called in pre and post-match menus, it should never interrupt actual gameplay
        // Anyone calling this must try/catch for any exceptions and do any cleanup in the catch block as necessary
        // Callers should assume that this could even throw for "soft failures", i.e. the request is received and succeeds service-side, but client still sees an error
        // In a world of flaky networks, this could definitely be a possibility (i.e. client timeout)
        // If this ever goes async, thread safety must be considered in RelayServer (overlapping requests on one connection).
        public TResponse SendTcpRequest<TResponse>(ITcpRequest request)
        {
            TcpResponse<TResponse> tcpResponse = SendTcpRequestNoThrow<TResponse>(request);
            if (!string.IsNullOrEmpty(tcpResponse.errorMessage))
            {
                throw new Exception(tcpResponse.errorMessage);
            }
            if (tcpResponse.value == null)
            {
                throw new Exception("The server sent an empty response.");
            }

            return tcpResponse.value;
        }

        void CloseConnection()
        {
            connection?.Close();
            connection = null;
        }

        public void Disconnect(string reason)
        {
            if (!disconnected)
            {
                disconnected = true;
                CloseConnection();
            }
        }
    }
}
