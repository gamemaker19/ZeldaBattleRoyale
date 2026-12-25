using System.Net;
using Shared;

namespace Royale2D
{
    public class InternetServerInfo
    {
        public string host;
        public string displayName;

        public InternetServerInfo(string host, string displayName)
        {
            this.host = host;
            this.displayName = displayName;
        }
    }

    public class InternetServersMenu : Menu
    {
        const string ServersFileName = "servers.txt";
        const string SelfHostedText = "\n\nInternet option requires self hosted servers.";

        static FilePath ServersFile => PathConstants.gameOutputFolderPath.AppendFile(ServersFileName);

        const string DefaultServersFileText = """
            # This file represents servers that you can connect to if Internet option is chosen
            # Each line is the ip or host/domain name followed by , followed by display name
            # No commas in display name
            # Example 1 - internet server
            # 1.2.3.4,Bobs Server
            # Example 2 - localhost, this can be used for testing locally
            # localhost,Local Server

            """;

        // Waits for the save location choice so the file lands in the chosen folder
        public static void CreateDefaultServersFileIfMissing()
        {
            if (!PathConstants.isGameOutputFolderChosen) return;

            try
            {
                ServersFile.CreateIfNotExists(DefaultServersFileText);
            }
            catch (Exception ex)
            {
                Logger.LogRelease("Could not create the default " + ServersFileName + ": " + ex.Message);
            }
        }

        public InternetServersMenu(Menu prevMenu, List<InternetServerInfo> servers) : base(prevMenu)
        {
            title = "INTERNET";
            SetTopLine("Choose a server");
            SetDefaultFooter($"^/`: Choose, {Control.MenuSelectPrimary}: Select, {Control.MenuBack}: Back");

            for (int i = 0; i < servers.Count; i++)
            {
                menuOptions.Add(CreateServerMenuOption(servers[i], i));
            }
            cursorY = Math.Clamp(Options.main.lastInternetServerIndex, 0, menuOptions.Count - 1);
        }

        public static Menu CreateFromServersIni(Menu prevMenu)
        {
            try
            {
                if (!ServersFile.Exists())
                {
                    return new MessageMenu(prevMenu, "INTERNET", "", ServersFileName + " not found." + SelfHostedText);
                }

                string text = File.ReadAllText(ServersFile.fullPath);
                if (string.IsNullOrWhiteSpace(text))
                {
                    return new MessageMenu(prevMenu, "INTERNET", "", ServersFileName + " is empty.\nPopulate it and try again." + SelfHostedText);
                }

                List<InternetServerInfo> servers = ParseServers(text);
                if (servers.Count == 0)
                {
                    return new MessageMenu(prevMenu, "INTERNET", "", "No servers in " + ServersFileName + ".\nAdd one and try again." + SelfHostedText);
                }
                if (servers.Count == 1)
                {
                    Options.main.lastInternetServerIndex = 0;
                    return CreateOrJoinMenu(prevMenu, servers[0]);
                }

                return new InternetServersMenu(prevMenu, servers);
            }
            catch
            {
                return new MessageMenu(prevMenu, "INTERNET", "", ServersFileName + " is invalid.");
            }
        }

        static List<InternetServerInfo> ParseServers(string text)
        {
            List<InternetServerInfo> servers = new List<InternetServerInfo>();
            string[] lines = text.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (i == lines.Length - 1 && line.Length == 0)
                {
                    continue;
                }
                if (line.StartsWith("#"))
                {
                    continue;
                }

                string[] pieces = line.Split(',');
                if (pieces.Length != 2)
                {
                    throw new Exception();
                }

                string host = pieces[0].Trim();
                string displayName = pieces[1].Trim();
                if (host.Length == 0 || displayName.Length == 0 || !IsValidHost(host))
                {
                    throw new Exception();
                }

                servers.Add(new InternetServerInfo(host, displayName));
            }

            return servers;
        }

        static bool IsValidHost(string host)
        {
            if (IPAddress.TryParse(host, out _))
            {
                return true;
            }

            return Uri.CheckHostName(host) == UriHostNameType.Dns;
        }

        static Menu CreateOrJoinMenu(Menu prevMenu, InternetServerInfo server)
        {
            RelayServerTcpClient? client = null;
            try
            {
                client = new RelayServerTcpClient(server.host, Options.main.GetTcpTimeoutSeconds());
                client.SendTcpRequest<bool>(new PingRequest());
                return new CreateOrJoinInternetMenu(prevMenu, server);
            }
            catch (Exception e)
            {
                return new MessageMenu(prevMenu, "INTERNET", "", e.Message);
            }
            finally
            {
                client?.Disconnect("Finished server connection check.");
            }
        }

        Menu CreateOrJoinMenu(InternetServerInfo server, int serverIndex)
        {
            Options.main.lastInternetServerIndex = serverIndex;
            return CreateOrJoinMenu(this, server);
        }

        MenuOption CreateServerMenuOption(InternetServerInfo server, int serverIndex)
        {
            return new TransitionMenuOption(server.displayName, () => CreateOrJoinMenu(server, serverIndex));
        }
    }
}
