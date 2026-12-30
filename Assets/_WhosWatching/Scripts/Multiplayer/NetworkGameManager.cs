using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Networking.Transport.Relay;
using Unity.Services.Core;
using Unity.Services.Authentication;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;
using UnityEngine;
using UnityEngine.InputSystem;

namespace WhosWatching
{
    // Online & LAN session manager with console-quality title screen, lobby, settings, and how-to-play.
    public sealed class NetworkGameManager : MonoBehaviour
    {
        public NetworkManager Network;
        public Camera MenuCamera;
        public GazeSystem Gaze;
        public string Status = "Offline";
        public CharacterId SelectedCharacter;
        public string PlayerName = "Player";
        Vector2 lobbyScroll, settingsScroll, htpScroll;
        string address = "127.0.0.1", port = "7777";
        string friendAddress = "";
        readonly Dictionary<ulong, double> reservations = new();
        bool connecting, stopping, isPreparingRelay;
        double deadline;
        public static NetworkGameManager Instance { get; private set; }

        // Online Relay & Dedicated Server state
        string relayJoinCode = "";
        string inputRelayCode = "";
        bool usingRelay = false;

        // Play flow: one decision per page.
        enum PartyMode { None, Lan, Online, Solo }
        enum RoomAction { None, Create, Join }
        PartyMode partyMode = PartyMode.None;
        RoomAction roomAction = RoomAction.None;
        string[] lanAddresses;

        // Solo practice: a local-only host (loopback, no other clients) filled with bots.
        bool soloMode, soloFilled;
        int soloSize;
        bool changingMode;
        internal MatchMode SelectedMode { get; private set; } = MatchMode.Arena;
        public bool SoloMode => soloMode;

        // Team naming (leader only, in the lobby)
        string teamNameDraft = "";
        TeamId draftTeam = TeamId.None;
        TeamId savedNameAppliedFor = TeamId.None;
        const string KeyTeamName = "WW.TeamName";

        // 0=Title, 1=Lobby, 2=Settings, 3=HowToPlay
        int screen = 0;
        bool pauseSettingsOpen;
        int settingsTab; // 0=Graphics, 1=Audio, 2=Controls

        void Awake()
        {
            Instance = this;
            PlayerName = NetworkPlayer.CleanName(PlayerPrefs.GetString("WW.PlayerName", "Player"));
            if (!Gaze) Gaze = GetComponent<GazeSystem>();
            Application.runInBackground = true;
            Time.fixedDeltaTime = 1f / 30;
            GameSettings.Initialize();
            soloSize = Mathf.Clamp(PlayerPrefs.GetInt("WW.SoloFormat", 0) + 1, 1, 3);
            if (!GetComponent<BotManager>()) gameObject.AddComponent<BotManager>();
            if (!FindAnyObjectByType<ObjectiveGuidance>())
            {
                var go = new GameObject("ObjectiveGuidanceManager");
                go.AddComponent<ObjectiveGuidance>();
            }
            Network.ConnectionApprovalCallback += Approve;
            Network.OnClientConnectedCallback += Connected;
            Network.OnClientDisconnectCallback += Disconnected;

        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        static bool RunningProbe => SmokeProbe.Active || GazeProbe.Active || ScreenGazeProbe.Active ||
            JumpProbe.Active || ArenaProbe.Active || AppearanceProbe.Active;
#endif

        void Start()
        {
            // Netcode and its transport must finish Awake before starting a server.
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            // Each acceptance probe starts its own host or client after scene load.
            if (RunningProbe) return;
#endif
            string[] args = Environment.GetCommandLineArgs();
            if (Array.IndexOf(args, "-batchmode") >= 0 || Array.IndexOf(args, "-server") >= 0)
            {
                StartDedicatedServer();
            }
        }

        void OnDestroy()
        {
            if (Network != null)
            {
                Network.ConnectionApprovalCallback -= Approve;
                Network.OnClientConnectedCallback -= Connected;
                Network.OnClientDisconnectCallback -= Disconnected;
            }
            if (Instance == this) Instance = null;
        }

        public int OccupiedSeats()
        {
            Prune();
            int occupied = Network.ConnectedClientsIds.Count + (BotManager.Instance ? BotManager.Instance.BotCount : 0);
            foreach (var id in reservations.Keys)
                if (!Network.ConnectedClients.ContainsKey(id)) occupied++;
            return occupied;
        }
        void Approve(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
        {
            int occupied = OccupiedSeats();
            if (soloMode && request.ClientNetworkId != NetworkManager.ServerClientId)
            {
                response.Approved = false; response.CreatePlayerObject = false; response.Pending = false;
                response.Reason = "That is a solo practice session.";
                return;
            }
            string rejection = SessionRules.Reject(request.Payload, occupied, !TeamLobby.Instance || !TeamLobby.Instance.IsSpawned || !TeamLobby.Instance.Playing.Value,
                TeamLobby.Instance && TeamLobby.Instance.IsSpawned ? TeamLobby.Instance.Capacity : SessionRules.Capacity);
            response.Approved = rejection == null;
            response.CreatePlayerObject = response.Approved;
            response.Pending = false;
            response.Reason = rejection ?? "";
            if (response.Approved)
            {
                reservations[request.ClientNetworkId] = Time.realtimeSinceStartupAsDouble + 10;
                response.Position = new Vector3((occupied % 2 == 0 ? -1 : 1) * 3, 1.1f, (occupied / 2) * 3);
            }
        }

        void Prune()
        {
            var expired = new List<ulong>();
            foreach (var pair in reservations)
                if (pair.Value <= Time.realtimeSinceStartupAsDouble) expired.Add(pair.Key);
            foreach (var id in expired) reservations.Remove(id);
        }

        void Connected(ulong id)
        {
            reservations.Remove(id);
            if (id == Network.LocalClientId)
            {
                connecting = false;
                if (usingRelay && !string.IsNullOrEmpty(relayJoinCode))
                {
                    Status = $"Online Room Ready! Code: {relayJoinCode}";
                }
                else
                {
                    Status = "Connected — choose your character and ready up";
                }
            }
            Debug.Log($"WW_CONNECTED id={id}");
        }

        void Disconnected(ulong id)
        {
            reservations.Remove(id);
            Debug.Log($"WW_DISCONNECTED id={id}");
            if (stopping) return;
            if (!Network.IsServer || id == Network.LocalClientId)
            {
                if (string.IsNullOrEmpty(Network.DisconnectReason))
                {
                    Status = usingRelay ? "Disconnected from online room." : "Disconnected from session.";
                }
                else
                {
                    Status = Network.DisconnectReason;
                }
                Stop(false);
            }
        }

        public void StartSession(bool host, string ip = null, string portText = null)
        {
            if (Network.IsListening || Network.ShutdownInProgress || connecting || stopping || isPreparingRelay) return;
            PlayerPrefs.Save();
            usingRelay = false;
            relayJoinCode = "";
            address = ip ?? address; port = portText ?? port;
            if (!SessionRules.Endpoint(address, port, out var number))
            { Status = "Enter a valid IP/domain and port 1–65535."; return; }
            try
            {
                string listenAddress = host ? "0.0.0.0" : null;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (host && RunningProbe) listenAddress = "127.0.0.1";
#endif
                Network.GetComponent<UnityTransport>().SetConnectionData(address, number, listenAddress);
                Network.NetworkConfig.ConnectionData = SessionRules.Payload;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (Array.IndexOf(Environment.GetCommandLineArgs(), "-wwBadToken") >= 0)
                    Network.NetworkConfig.ConnectionData = new byte[] { 0 };
#endif
                connecting = true; deadline = Time.realtimeSinceStartupAsDouble + 12;
                Status = host ? "Hosting Server..." : "Connecting to Server...";
                bool started = host ? Network.StartHost() : Network.StartClient();
                if (!started) { Status = "Could not start transport. Check port availability."; Stop(false); }
            }
            catch (Exception ex) { Status = "Connection failed: " + ex.Message; Stop(false); }
        }

        // Solo practice: host on loopback only, so nobody else can join and no internet is needed.
        public void StartSolo()
        {
            if (Network.IsListening || Network.ShutdownInProgress || connecting || stopping || isPreparingRelay) return;
            PlayerPrefs.SetInt("WW.SoloFormat", soloSize - 1);
            PlayerPrefs.Save();
            usingRelay = false; relayJoinCode = "";
            soloMode = true; soloFilled = false;
            Network.NetworkConfig.ConnectionData = SessionRules.Payload;
            var transport = Network.GetComponent<UnityTransport>();
            for (ushort p = 7790; p < 7796; p++)
            {
                try
                {
                    transport.SetConnectionData("127.0.0.1", p, "127.0.0.1");
                    connecting = true; deadline = Time.realtimeSinceStartupAsDouble + 12;
                    Status = "Starting solo practice...";
                    if (Network.StartHost()) return;
                    connecting = false;
                }
                catch (Exception ex) { Debug.LogWarning($"Solo host on port {p} failed: {ex.Message}"); connecting = false; }
                if (Network.ShutdownInProgress) break; // a failed start is still cleaning up; don't stack retries
            }
            Status = "Could not start solo practice (local ports busy).";
            Stop(false);
        }

        public async void StartRelayHost()
        {
            if (Network.IsListening || Network.ShutdownInProgress || connecting || stopping || isPreparingRelay) return;
            PlayerPrefs.Save();
            isPreparingRelay = true;
            usingRelay = true;
            Status = "Connecting to Unity Gaming Services...";
            try
            {
                if (UnityServices.State != ServicesInitializationState.Initialized)
                {
                    await UnityServices.InitializeAsync();
                }
                if (!AuthenticationService.Instance.IsSignedIn)
                {
                    Status = "Signing in anonymously...";
                    await AuthenticationService.Instance.SignInAnonymouslyAsync();
                }
                Status = "Creating online room...";
                // 3 client slots (host + 3 = 4 players max)
                Allocation allocation = await RelayService.Instance.CreateAllocationAsync(SessionRules.MaxCapacity - 1);
                relayJoinCode = await RelayService.Instance.GetJoinCodeAsync(allocation.AllocationId);
                Debug.Log($"[Who's Watching] Relay Join Code Created: {relayJoinCode}");

                var transport = Network.GetComponent<UnityTransport>();
                var relayServerData = RelayData(allocation.ServerEndpoints, allocation.AllocationIdBytes, allocation.ConnectionData, allocation.ConnectionData, allocation.Key);
                transport.SetRelayServerData(relayServerData);

                Network.NetworkConfig.ConnectionData = SessionRules.Payload;
                connecting = true;
                deadline = Time.realtimeSinceStartupAsDouble + 25.0;
                Status = $"Online Room Ready! Code: {relayJoinCode}";
                bool started = Network.StartHost();
                if (!started)
                {
                    Status = "Failed to start Relay Host. Check internet connection.";
                    Stop(false);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("StartRelayHost exception: " + ex.Message);
                Status = "Relay error: " + ex.Message;
                connecting = false;
                usingRelay = false;
            }
            finally
            {
                isPreparingRelay = false;
            }
        }

        public async void StartRelayClient(string code = null)
        {
            if (Network.IsListening || Network.ShutdownInProgress || connecting || stopping || isPreparingRelay) return;
            PlayerPrefs.Save();
            string targetCode = (code ?? inputRelayCode).Trim().ToUpperInvariant();
            if (string.IsNullOrEmpty(targetCode) || targetCode.Length < 6)
            {
                Status = "Please enter a valid 6-character room code.";
                return;
            }
            isPreparingRelay = true;
            usingRelay = true;
            Status = "Connecting to Unity Gaming Services...";
            try
            {
                if (UnityServices.State != ServicesInitializationState.Initialized)
                {
                    await UnityServices.InitializeAsync();
                }
                if (!AuthenticationService.Instance.IsSignedIn)
                {
                    Status = "Signing in anonymously...";
                    await AuthenticationService.Instance.SignInAnonymouslyAsync();
                }
                Status = $"Finding room {targetCode}...";
                JoinAllocation joinAlloc = await RelayService.Instance.JoinAllocationAsync(targetCode);

                var transport = Network.GetComponent<UnityTransport>();
                var relayServerData = RelayData(joinAlloc.ServerEndpoints, joinAlloc.AllocationIdBytes, joinAlloc.ConnectionData, joinAlloc.HostConnectionData, joinAlloc.Key);
                transport.SetRelayServerData(relayServerData);

                Network.NetworkConfig.ConnectionData = SessionRules.Payload;
                connecting = true;
                deadline = Time.realtimeSinceStartupAsDouble + 25.0;
                relayJoinCode = targetCode;
                Status = $"Joining Room {targetCode}...";
                bool started = Network.StartClient();
                if (!started)
                {
                    Status = "Failed to connect to room. Check code & retry.";
                    Stop(false);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("StartRelayClient exception: " + ex.Message);
                Status = "Relay error: " + ex.Message;
                connecting = false;
                usingRelay = false;
            }
            finally
            {
                isPreparingRelay = false;
            }
        }

        // Builds Relay transport data from an allocation's "udp" endpoint. Uses the explicit constructor that
        // exists in every Unity Transport version (the Allocation overload was removed in newer Transport).
        static RelayServerData RelayData(List<RelayServerEndpoint> endpoints, byte[] allocationId, byte[] connectionData, byte[] hostConnectionData, byte[] key)
        {
            RelayServerEndpoint endpoint = null;
            foreach (var e in endpoints) if (e.ConnectionType == "udp") { endpoint = e; break; }
            if (endpoint == null) throw new InvalidOperationException("Relay allocation has no udp endpoint.");
            return new RelayServerData(endpoint.Host, (ushort)endpoint.Port, allocationId, connectionData, hostConnectionData, key, endpoint.Secure);
        }

        public void StartDedicatedServer(ushort serverPort = 7777)
        {
            try
            {
                usingRelay = false;
                relayJoinCode = "";
                Network.GetComponent<UnityTransport>().SetConnectionData("0.0.0.0", serverPort);
                Network.NetworkConfig.ConnectionData = SessionRules.Payload;
                Debug.Log($"[Who's Watching] Dedicated Server starting on 0.0.0.0:{serverPort}");
                bool ok = Network.StartServer();
                Status = ok ? $"Dedicated Server running on port {serverPort}" : "Failed to start server.";
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                Status = "Server error: " + ex.Message;
            }
        }

        public void Stop(bool user = true)
        {
            if (user)
            {
                Status = "Left session.";
                usingRelay = false;
                relayJoinCode = "";
            }
            connecting = false;
            changingMode = false;
            stopping = true;
            isPreparingRelay = false;
            soloMode = false; soloFilled = false;
            pauseSettingsOpen = false;
            // CRITICAL: NEVER kick the player to the main title screen (screen 0) on disconnect or error.
            // Keep them on the lobby screen (screen 1) so they can see the error, room code, or retry.
            if (screen != 0) screen = 1;
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
            if (Network != null && !Network.ShutdownInProgress && Network.IsListening)
                Network.Shutdown();
        }

        void Update()
        {
            if (connecting && Time.realtimeSinceStartupAsDouble >= deadline) { Status = "Connection timed out."; Stop(false); }
            if (stopping && !Network.IsListening && !Network.ShutdownInProgress) { stopping = false; reservations.Clear(); }
            if (MenuCamera) MenuCamera.gameObject.SetActive(!Network.IsConnectedClient || !TeamLobby.GameplayAllowed);
            var local = Network.LocalClient?.PlayerObject?.GetComponent<NetworkPlayer>();
            if (local && local.View) local.View.gameObject.SetActive(TeamLobby.GameplayAllowed);

            // A leader's last custom team name is applied once when they lead a team that has none yet.
            if (local && TeamLobby.Instance && TeamLobby.Instance.IsSpawned && TeamLobby.Instance.InLobby && TeamLobby.Instance.IsLeader(local))
            {
                TeamId t = local.Team.Value;
                string saved = PlayerPrefs.GetString(KeyTeamName, "");
                if (savedNameAppliedFor != t && (t == TeamId.A || t == TeamId.B))
                {
                    savedNameAppliedFor = t;
                    if (saved.Length > 0 && TeamLobby.Instance.CustomName(t).Length == 0) local.SetTeamNameRpc(saved);
                }
            }
            else if (!Network.IsListening) savedNameAppliedFor = TeamId.None;

            // Solo: fill the teams with bots once the lobby exists; the lone human is always ready.
            if (soloMode && Network.IsServer && local && TeamLobby.Instance && TeamLobby.Instance.IsSpawned && TeamLobby.Instance.InLobby)
            {
                if (!soloFilled && BotManager.Instance) { soloFilled = true; BotManager.Instance.FillSolo(local, soloSize); }
                if (!local.Ready.Value) local.Ready.Value = true;
            }

            // Escape steps back one page when not in an active match
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                var lobby = TeamLobby.Instance;
                bool inMatch = lobby && lobby.IsSpawned && lobby.Playing.Value;
                if (!inMatch && screen != 0)
                {
                    if (changingMode) changingMode = false;
                    else if (screen == 1 && (Network.IsListening || connecting)) Stop();
                    else if (screen == 1) StepBack();
                    else screen = 0;
                }
            }
        }

        bool InSession => Network.IsListening || connecting || stopping;

        void StepBack()
        {
            if (isPreparingRelay) return;
            if (Status != "Offline") Status = "Offline";
            if (roomAction != RoomAction.None) roomAction = RoomAction.None;
            else if (partyMode != PartyMode.None) partyMode = PartyMode.None;
            else screen = 0;
        }

        static string[] FindLanAddresses()
        {
            var preferred = new List<string>();
            var others = new List<string>();
            try
            {
                foreach (var ni in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Loopback) continue;
                    var props = ni.GetIPProperties();
                    bool hasGateway = props.GatewayAddresses.Count > 0;
                    foreach (var ua in props.UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) continue;
                        string ip = ua.Address.ToString();
                        if (ip.StartsWith("127.") || ip.StartsWith("169.254.")) continue;
                        (hasGateway ? preferred : others).Add(ip);
                    }
                }
            }
            catch (Exception ex) { Debug.LogWarning("LAN address lookup failed: " + ex.Message); }
            preferred.AddRange(others);
            return preferred.Count > 0 ? preferred.ToArray() : new[] { "127.0.0.1" };
        }

        // ═══════════════════════════════════════════════════
        //  OnGUI
        // ═══════════════════════════════════════════════════
        void OnGUI()
        {
            using (GameUI.Begin())
            {
                GUI.depth = -10;
                var lobby = TeamLobby.Instance;
                var local = Network.LocalClient?.PlayerObject?.GetComponent<NetworkPlayer>();

                // ── IN-MATCH: pause menu ──
                if (lobby && lobby.IsSpawned && lobby.Playing.Value)
                {
                    DrawPauseMenu(lobby, local);
                    return;
                }

                // ── PRE-GAME SCREENS ──
                switch (screen)
                {
                    case 0:
                        if (InSession) DrawLobby(lobby, local);
                        else DrawTitle();
                        break;
                    case 1: DrawLobby(lobby, local); break;
                    case 2: DrawSettings(); break;
                    case 3: DrawHowToPlay(); break;
                }
            }
        }

        // ═══════════════════════════════════════════════════
        //  TITLE SCREEN  (matches reference image exactly 100%)
        //  - Displays exact title artwork
        //  - Interactive buttons with glowing hover pulse
        //  - Click "START GAME" -> opens Lobby
        //  - Click "SETTINGS"   -> opens Settings
        //  - Click "HOW TO PLAY"-> opens How To Play
        // ═══════════════════════════════════════════════════
        void DrawTitle()
        {
            float W = GameUI.Width, H = GameUI.Height;
            DrawMenuBackdrop(0f);

            if (!GameUI.TitleScreenTexture)
            {
                // Fallback if the artwork is missing: logo + tagline
                GameUI.DrawLogo(new Rect(W * 0.5f - 260, H * 0.08f, 520, 150), true);
                GUI.Label(new Rect(0, H * 0.08f + 158, W, 26), "WATCH YOUR BACK. STEAL THEIR STACK.", GameUI.Subtitle);
            }

            // Soft shade along the bottom so the buttons read clearly over the bright floor
            for (int i = 0; i < 8; i++)
                GameUI.Fill(new Rect(0, H - 190 + i * 24, W, 24), new Color(0.01f, 0.02f, 0.06f, 0.06f * (i + 1)), false);

            // Three sprite buttons, sized from each sprite's own aspect ratio
            Texture2D[] tex = { GameUI.BtnStartTexture, GameUI.BtnSettingsTexture, GameUI.BtnHowTexture };
            string[] fallback = { "START GAME", "SETTINGS", "HOW TO PLAY" };
            Color[] glow = { new(0.2f, 0.7f, 1f), new(1f, 0.45f, 0.2f), new(0.6f, 0.85f, 1f) };
            float bh = 104, gap = 34, total = 0;
            var widths = new float[3];
            for (int i = 0; i < 3; i++)
            {
                widths[i] = tex[i] ? bh * tex[i].width / tex[i].height : 250;
                total += widths[i] + (i > 0 ? gap : 0);
            }
            float bx = W * 0.5f - total * 0.5f, by = H - bh - 44;
            for (int i = 0; i < 3; i++)
            {
                if (GameUI.DrawTitleButton(new Rect(bx, by, widths[i], bh), tex[i], glow[i], fallback[i]))
                    OpenScreen(i + 1);
                bx += widths[i] + gap;
            }

            // Keyboard navigation shortcuts
            if (Keyboard.current != null)
            {
                if (Keyboard.current.enterKey.wasPressedThisFrame || Keyboard.current.spaceKey.wasPressedThisFrame)
                    OpenScreen(1);
            }
        }

        void OpenScreen(int target)
        {
            if (target == 1 && !InSession && !isPreparingRelay)
            {
                // Always start the play flow from the first choice
                partyMode = PartyMode.None;
                roomAction = RoomAction.None;
                if (Status != "Offline") Status = "Offline";
            }
            screen = target;
        }

        // Full-screen title artwork, cover-fitted (no stretching) with an optional dark tint.
        void DrawMenuBackdrop(float tint)
        {
            float W = GameUI.Width, H = GameUI.Height;
            var bg = GameUI.TitleScreenTexture;
            if (bg)
            {
                float aspect = bg.width / (float)bg.height;
                Rect r = W / H > aspect
                    ? new Rect(0, (H - W / aspect) * 0.5f, W, W / aspect)
                    : new Rect((W - H * aspect) * 0.5f, 0, H * aspect, H);
                GUI.DrawTexture(r, bg, ScaleMode.StretchToFill);
            }
            else GameUI.Fill(new Rect(0, 0, W, H), new Color(0.02f, 0.03f, 0.08f), false);
            if (tint > 0) GameUI.Fill(new Rect(0, 0, W, H), new Color(0.01f, 0.02f, 0.05f, tint), false);
        }

        // ═══════════════════════════════════════════════════
        //  LOBBY / PLAY
        // ═══════════════════════════════════════════════════
        void DrawLobby(TeamLobby lobby, NetworkPlayer local)
        {
            float W = GameUI.Width, H = GameUI.Height;

            // Before a session exists: the step-by-step play flow (one decision per page)
            if (!InSession)
            {
                DrawPlayFlow();
                return;
            }

            if (changingMode && Network.IsServer && lobby && lobby.InLobby)
            {
                DrawMenuBackdrop(.72f);
                if (GameUI.ChunkyButton(new Rect(28,20,140,52), "<  BACK", GameUI.ChunkySteel,18)) changingMode = false;
                DrawModeChoice(W, lobby);
                return;
            }

            // 1. Live 3D Scene Backdrop: Subtle cinematic vignette so 3D arena is fully visible
            GameUI.Fill(new Rect(0, 0, W, H), new Color(0.015f, 0.025f, 0.05f, 0.65f), false);

            // 2. Top Header Bar:
            // Back button in top-left
            if (GameUI.ModernButton(new Rect(28, 16, 120, 42), "<  BACK", GameUI.PanelLight))
                Stop();

            // Clean centered logo at top center
            GameUI.DrawLogo(new Rect(W * 0.5f - 150, 2, 300, 70), false);

            // Top-right status badge
            bool showRoom = !string.IsNullOrEmpty(relayJoinCode);
            float statW = showRoom ? 280 : 180;
            float statH = 38;
            Rect rStat = new Rect(W - statW - 28, 18, statW, statH);
            GameUI.Fill(new Rect(rStat.x + 2, rStat.y + 2, rStat.width, rStat.height), new Color(0, 0, 0, 0.45f), false);
            GameUI.Fill(rStat, new Color(0.02f, 0.04f, 0.08f, 0.88f), false);
            GameUI.Fill(new Rect(rStat.x, rStat.y, 3, rStat.height), GameUI.Mint, false);
            GameUI.Fill(new Rect(rStat.x + 14, rStat.y + 14, 10, 10), GameUI.Mint, false);
            var statStyle = new GUIStyle(GameUI.BoldLabel) { fontSize = 12, alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Overflow };
            statStyle.normal.textColor = GameUI.Cream;
            if (showRoom)
            {
                GUI.Label(new Rect(rStat.x + 32, rStat.y + 9, rStat.width - 110, 20), $"ROOM: {relayJoinCode}", statStyle);
                if (GameUI.ModernButton(new Rect(rStat.xMax - 75, rStat.y + 4, 70, 30), "COPY", GameUI.Mint))
                {
                    GUIUtility.systemCopyBuffer = relayJoinCode;
                    Status = $"Room code {relayJoinCode} copied to clipboard!";
                }
            }
            else
            {
                GUI.Label(new Rect(rStat.x + 32, rStat.y + 9, rStat.width - 36, 20), soloMode ? "SOLO PRACTICE" : usingRelay ? "ONLINE PARTY" : "LAN PARTY", statStyle);
            }

            // 3. Two Main Modern Glass Cards (Left: Session / Crew, Right: Objectives & Roster)
            float totalW = 1040;
            float colGap = 26;
            float colW = (totalW - colGap) * 0.5f;
            float leftX = W * 0.5f - totalW * 0.5f;
            float rightX = leftX + colW + colGap;
            float panelY = 74;
            float panelH = H - panelY - 48;

            DrawConnectedPanels(lobby, local, leftX, colW, rightX, colW, panelY, panelH);

            // 4. Bottom Controls Strip
            float footerY = H - 32;
            GameUI.Fill(new Rect(W * 0.5f - 380, footerY, 760, 24), new Color(0.02f, 0.03f, 0.06f, 0.85f), false);
            GUI.Label(new Rect(0, footerY + 2, W, 20),
                lobby && lobby.Mode.Value != MatchMode.Arena
                    ? "[F] PICK UP    [Q] DROP    [E] SUBMIT    [R] SNATCH    [CLICK] PUNCH"
                    : "[WASD] MOVE    [SPACE] JUMP    [F] PICK UP    [E] WORK    [CLICK] PUNCH",
                GameUI.Center);
        }

        // ═══════════════════════════════════════════════════
        //  PLAY FLOW — one decision per page
        void DrawPlayFlow()
        {
            float W = GameUI.Width, H = GameUI.Height;
            DrawMenuBackdrop(0.62f);

            if (GameUI.ChunkyButton(new Rect(28, 20, 140, 52), "<  BACK", GameUI.ChunkySteel, 18, !isPreparingRelay))
                StepBack();

            int step = partyMode == PartyMode.None ? 1 : roomAction == RoomAction.None ? 2 : 3;
            DrawStepTracker(W * 0.5f, 84, step);

            switch (step)
            {
                case 1: DrawPartyChoice(W, H); break;
                case 2: DrawModeChoice(W, null); break;
                case 3 when partyMode == PartyMode.Solo: DrawSoloSetup(W, H); break;
                default: DrawRoomDetails(W, H); break;
            }

            GUI.Label(new Rect(0, H - 30, W, 20), "[ESC] GO BACK", GameUI.Tagline);
        }

        void DrawStepTracker(float centerX, float y, int step)
        {
            string[] labels = { "1  PLAY WITH", "2  GAME MODE", partyMode == PartyMode.Solo ? "3  YOUR TEAM" : "3  YOUR ROOM" };
            float pillW = 210, pillH = 44, gap = 36; // pillH ≥ 2 × chunky 9-slice border
            float x = centerX - (pillW * 3 + gap * 2) * 0.5f;
            var style = new GUIStyle(GameUI.Center) { fontSize = 14, fontStyle = FontStyle.Bold };
            for (int i = 0; i < 3; i++)
            {
                Rect r = new Rect(x + i * (pillW + gap), y, pillW, pillH);
                bool current = i + 1 == step, done = i + 1 < step;
                GameUI.ChunkyBox(r, current ? GameUI.ChunkyBlue : done ? GameUI.ChunkyTeal : GameUI.ChunkyDark);
                GameUI.OutlinedLabel(new Rect(r.x, r.y - 2, r.width, r.height), labels[i], style,
                    current || done ? Color.white : GameUI.Muted, GameUI.TextOutline, 1.5f);
                if (i < 2)
                    GUI.Label(new Rect(r.xMax, y, gap, pillH), "›", new GUIStyle(GameUI.Display) { fontSize = 26 });
            }
        }

        void DrawFlowHeading(float W, float y, string title, string subtitle)
        {
            var ts = new GUIStyle(GameUI.Display) { fontSize = 38 };
            GameUI.OutlinedLabel(new Rect(0, y, W, 50), title, ts, Color.white, GameUI.TextOutline, 3f);
            GUI.Label(new Rect(0, y + 50, W, 26), subtitle, new GUIStyle(GameUI.Subtitle) { fontSize = 17, fontStyle = FontStyle.Normal });
        }

        void DrawPartyChoice(float W, float H)
        {
            DrawFlowHeading(W, 140, "HOW DO YOU WANT TO PLAY?", "Practice alone against bots, or pick where your friends are.");
            float cw = 370, ch = 264, gap = 26;
            float x = W * 0.5f - cw * 1.5f - gap, y = 246;
            if (GameUI.ChoiceCard(new Rect(x, y, cw, ch), "JUST ME", "SOLO PRACTICE",
                    "Play a full match against bots.\n\nLearn the mechanics at your own pace. No internet needed.", GameUI.ChunkyTeal))
                partyMode = PartyMode.Solo;
            if (GameUI.ChoiceCard(new Rect(x + cw + gap, y, cw, ch), "SAME PLACE", "LAN PARTY",
                    "Everyone is on the same Wi-Fi or local network.\n\nFastest connection. No internet needed.", GameUI.ChunkyOrange))
                partyMode = PartyMode.Lan;
            if (GameUI.ChoiceCard(new Rect(x + (cw + gap) * 2, y, cw, ch), "ANYWHERE", "ONLINE PARTY",
                    "Play with friends over the internet.\n\nShare a short room code. No IP addresses.", GameUI.ChunkyBlue))
                partyMode = PartyMode.Online;
        }

        string ModeName => SelectedMode == MatchMode.ColorRush ? "COLOR RUSH" :
            SelectedMode == MatchMode.CrateWars ? "CRATE WARS" : "ARENA";

        void DrawModeChoice(float width, TeamLobby lobby)
        {
            bool friends = !lobby && partyMode != PartyMode.Solo;
            DrawFlowHeading(width, 140, "WHAT DO YOU WANT TO PLAY?",
                friends ? "Pick a game to host, or join a friend below." : "Pick the way you want to win.");
            const float w = 370, gap = 26;
            float x = width * .5f - w * 1.5f - gap;
            void Card(int index, MatchMode mode, string goal, string name, string description, Color art)
            {
                if (!GameUI.ChoiceCard(new Rect(x + index*(w+gap),246,w,264),goal,name,description,art)) return;
                if (lobby && !lobby.SelectMode(mode)) return;
                SelectedMode = mode;
                if (mode != MatchMode.Arena) soloSize = Mathf.Max(2, soloSize);
                if (lobby)
                {
                    changingMode = false;
                    if (soloMode && mode != MatchMode.Arena && !lobby.Balanced)
                    {
                        soloSize = lobby.TeamSize.Value;
                        soloFilled = false;
                    }
                }
                else roomAction = RoomAction.Create;
            }
            Card(0, MatchMode.Arena, "REACH THE CROWN", "ARENA",
                "Stack crates at your checkpoints. Slow down the other team and race to the crown.", GameUI.ChunkyTeal);
            Card(1, MatchMode.ColorRush, "BEAT THE CLOCK", "COLOR RUSH",
                "Grab your color or steal theirs. Bring crates to the glowing spot before time runs out.", GameUI.ChunkyBlue);
            Card(2, MatchMode.CrateWars, "MAKE EACH ONE COUNT", "CRATE WARS",
                "Anyone can grab a crate. Some are worth more. Score the most before they run out!", GameUI.ChunkyOrange);
            if (friends && GameUI.ChunkyButton(new Rect(width*.5f-200,546,400,64), "JOIN A FRIEND", GameUI.ChunkySteel,23))
                roomAction = RoomAction.Join;
        }

        void DrawSoloSetup(float W, float H)
        {
            DrawFlowHeading(W, 136, ModeName, "Choose your team size and how tough the bots are.");
            float pw = 640, ph = 300;
            float px = W * 0.5f - pw * 0.5f, py = 222;
            GameUI.ChunkyBox(new Rect(px, py, pw, ph), GameUI.ChunkyDark);
            float cx = px + 40, cw = pw - 80, cy = py + 26;

            GUI.Label(new Rect(cx, cy, cw, 20), "YOUR NAME", GameUI.Overline); cy += 24;
            string newName = GameUI.ChunkyField(new Rect(cx, cy, cw, 46), PlayerName, 20);
            if (newName != PlayerName)
            {
                PlayerName = newName;
                PlayerPrefs.SetString("WW.PlayerName", NetworkPlayer.CleanName(newName));
            }
            cy += 60;

            GUI.Label(new Rect(cx, cy, cw, 20), "MATCH SIZE", GameUI.Overline); cy += 24;
            int first = SelectedMode == MatchMode.Arena ? 1 : 2;
            float buttonWidth = (cw + 14) / (4 - first) - 14;
            for (int size = first; size <= 3; size++)
                if (GameUI.ChunkyButton(new Rect(cx + (size-first)*(buttonWidth+14),cy,buttonWidth,46),
                    $"{size} v {size}", soloSize == size ? GameUI.ChunkyBlue : GameUI.ChunkySteel, 18))
                    soloSize = size;
            cy += 62;

            GUI.Label(new Rect(cx, cy, cw, 20), "BOT DIFFICULTY", GameUI.Overline); cy += 24;
            var bots = BotManager.Instance;
            float third = (cw - 28) / 3f;
            for (int i = 0; i < 3; i++)
            {
                var d = (BotDifficulty)i;
                bool on = bots && bots.Difficulty == d;
                if (GameUI.ChunkyButton(new Rect(cx + i * (third + 14), cy, third, 46), BotManager.Label(d), on ? GameUI.ChunkyOrange : GameUI.ChunkySteel, 18) && bots)
                    bots.Difficulty = d;
            }
            cy += 56;

            if (!string.IsNullOrEmpty(Status) && Status != "Offline" && Status != "Left session.")
                GUI.Label(new Rect(cx, py + ph - 26, cw, 22), Status, GameUI.BoldLabel);

            bool busy = connecting;
            if (GameUI.ChunkyButton(new Rect(px + 60, py + ph + 22, pw - 120, 70), busy ? "STARTING..." : "START PRACTICE", GameUI.ChunkyTeal, 28, !busy))
                StartSolo();
            if (Keyboard.current != null && !busy && (Keyboard.current.enterKey.wasPressedThisFrame || Keyboard.current.numpadEnterKey.wasPressedThisFrame))
                StartSolo();
        }

        void DrawRoomDetails(float W, float H)
        {
            bool lan = partyMode == PartyMode.Lan, create = roomAction == RoomAction.Create;
            string title = create ? (lan ? "CREATE A LAN ROOM" : "CREATE AN ONLINE ROOM")
                                  : (lan ? "JOIN A LAN ROOM" : "JOIN AN ONLINE ROOM");
            DrawFlowHeading(W, 136, title, create ? ModeName + "  /  Enter your name to host." : "Enter your name and where to join.");

            float pw = 640, ph = 300;
            float px = W * 0.5f - pw * 0.5f, py = 222;
            GameUI.ChunkyBox(new Rect(px, py, pw, ph), GameUI.ChunkyDark);
            float cx = px + 40, cw = pw - 80, cy = py + 30;

            // Your name (shared by every path)
            GUI.Label(new Rect(cx, cy, cw, 20), "YOUR NAME", GameUI.Overline); cy += 24;
            string newName = GameUI.ChunkyField(new Rect(cx, cy, cw, 50), PlayerName, 20);
            if (newName != PlayerName)
            {
                PlayerName = newName;
                PlayerPrefs.SetString("WW.PlayerName", NetworkPlayer.CleanName(newName));
            }
            cy += 70;

            bool busy = isPreparingRelay;
            string goLabel;
            Action go;

            if (lan && create)
            {
                lanAddresses ??= FindLanAddresses();
                GUI.Label(new Rect(cx, cy, cw, 20), "FRIENDS JOIN WITH THIS ADDRESS", GameUI.Overline); cy += 24;
                Rect box = new Rect(cx, cy, cw, 62);
                GameUI.ChunkyBox(box, new Color(0.05f, 0.16f, 0.30f, 0.95f));
                var addr = new GUIStyle(GameUI.Display) { fontSize = 26 };
                GameUI.OutlinedLabel(new Rect(box.x, box.y - 2, box.width, box.height),
                    $"{lanAddresses[0]}:{port}", addr, GameUI.Mint, GameUI.TextOutline, 2f);
                cy += 70;
                GUI.Label(new Rect(cx, cy, cw, 20), "Share this with friends on the same Wi-Fi.", GameUI.Small);
                cy += 34;
                goLabel = "CREATE LAN ROOM";
                go = () => StartSession(true);
            }
            else if (lan)
            {
                GUI.Label(new Rect(cx, cy, cw, 20), "YOUR FRIEND'S ROOM ADDRESS", GameUI.Overline); cy += 24;
                friendAddress = GameUI.ChunkyField(new Rect(cx, cy, cw, 50), friendAddress, 64, 20);
                cy += 58;
                GUI.Label(new Rect(cx, cy, cw, 18), "Paste the address shown in your friend's room.", GameUI.Small);
                cy += 46;
                goLabel = "JOIN FRIEND";
                go = () =>
                {
                    var parts = friendAddress.Trim().Split(':');
                    string roomPort = parts.Length == 2 ? parts[1].Trim() : "7777";
                    if (parts.Length > 2 || !SessionRules.Endpoint(parts[0].Trim(), roomPort, out _))
                    {
                        Status = "Check the room address with your friend.";
                        return;
                    }
                    StartSession(false, parts[0].Trim(), roomPort);
                };
            }
            else if (create)
            {
                Rect info = new Rect(cx, cy, cw, 96);
                GameUI.ChunkyBox(info, new Color(0.05f, 0.16f, 0.30f, 0.95f));
                var infoStyle = new GUIStyle(GameUI.Subtitle) { fontSize = 17, wordWrap = true };
                GUI.Label(new Rect(info.x + 24, info.y + 8, info.width - 48, info.height - 16),
                    "We'll make a private room and give you a 6-character ROOM CODE.\nSend it to your friends so they can join.", infoStyle);
                cy += 128;
                goLabel = busy ? "CREATING ROOM..." : "CREATE ONLINE ROOM";
                go = () => StartRelayHost();
            }
            else
            {
                GUI.Label(new Rect(cx, cy, cw, 20), "ROOM CODE  (ask the host for it)", GameUI.Overline); cy += 24;
                float pasteW = 130;
                inputRelayCode = GameUI.ChunkyField(new Rect(cx, cy, cw - pasteW - 12, 56), inputRelayCode, 8, 28, TextAnchor.MiddleCenter).ToUpperInvariant();
                if (GameUI.ChunkyButton(new Rect(cx + cw - pasteW, cy, pasteW, 56), "PASTE", GameUI.ChunkySteel, 18))
                {
                    string clip = (GUIUtility.systemCopyBuffer ?? "").Trim().ToUpperInvariant();
                    if (clip.Length > 0) inputRelayCode = clip.Length > 8 ? clip.Substring(0, 8) : clip;
                }
                cy += 104;
                goLabel = busy ? "JOINING..." : "JOIN ROOM";
                go = () => StartRelayClient(inputRelayCode);
            }

            // Status / errors from the last attempt
            if (!string.IsNullOrEmpty(Status) && Status != "Offline" && Status != "Left session.")
            {
                GameUI.Fill(new Rect(cx, cy - 14, cw, 26), new Color(0.9f, 0.35f, 0.1f, 0.22f), false);
                GameUI.Fill(new Rect(cx, cy - 14, 3, 26), GameUI.HotOrange, false);
                GUI.Label(new Rect(cx + 10, cy - 11, cw - 20, 22), Status, GameUI.BoldLabel);
            }

            // One big, obvious action button
            if (GameUI.ChunkyButton(new Rect(px + 60, py + ph + 22, pw - 120, 70), goLabel, create ? GameUI.ChunkyBlue : GameUI.ChunkyTeal, 28, !busy))
                go();

            if (Keyboard.current != null && !busy && (Keyboard.current.enterKey.wasPressedThisFrame || Keyboard.current.numpadEnterKey.wasPressedThisFrame))
                go();
        }

        void DrawConnectedPanels(TeamLobby lobby, NetworkPlayer local, float lx, float lw, float rx, float rw, float py, float ph)
        {
            // ── LEFT PANEL: READY ROOM ──
            GameUI.ModernPanel(new Rect(lx, py, lw, ph), GameUI.HotOrange);

            float cx = lx + 24;
            float cw = lw - 48;
            float cy = py + 16;

            GUI.Label(new Rect(cx, cy, cw, 26), "READY ROOM", GameUI.Heading);
            GUI.Label(new Rect(cx, cy + 24, cw, 20),
                connecting ? "Connecting to host session..." : "Pick your character, choose a side, then hit READY!", GameUI.Small);
            cy += 48;

            if (!string.IsNullOrEmpty(relayJoinCode))
            {
                Rect rCodeBanner = new Rect(cx, cy, cw, 62);
                GameUI.Fill(rCodeBanner, new Color(0.02f, 0.10f, 0.18f, 0.95f), false);
                GameUI.Fill(new Rect(rCodeBanner.x, rCodeBanner.y, 5, rCodeBanner.height), GameUI.Mint, false);
                var codeStyle = new GUIStyle(GameUI.Heading) { fontSize = 20, alignment = TextAnchor.MiddleLeft, fontStyle = FontStyle.Bold };
                codeStyle.normal.textColor = GameUI.Mint;
                GUI.Label(new Rect(rCodeBanner.x + 16, rCodeBanner.y + 7, cw - 145, 26), $"ROOM CODE:  {relayJoinCode}", codeStyle);
                var subStyle = new GUIStyle(GameUI.Small) { fontSize = 11, alignment = TextAnchor.MiddleLeft };
                subStyle.normal.textColor = GameUI.Cream;
                GUI.Label(new Rect(rCodeBanner.x + 16, rCodeBanner.y + 35, cw - 145, 20), "Share this code with teammates to join worldwide!", subStyle);
                if (GameUI.ModernButton(new Rect(rCodeBanner.xMax - 130, rCodeBanner.y + 11, 120, 40), "COPY CODE", GameUI.Mint))
                {
                    GUIUtility.systemCopyBuffer = relayJoinCode;
                    Status = $"Room code {relayJoinCode} copied to clipboard!";
                }
                cy += 72;
            }
            else if (!usingRelay && Network.IsServer && !soloMode)
            {
                // LAN host: show the address friends should type into JOIN ROOM
                lanAddresses ??= FindLanAddresses();
                string lanAddr = $"{lanAddresses[0]}:{port}";
                Rect rLan = new Rect(cx, cy, cw, 62);
                GameUI.Fill(rLan, new Color(0.18f, 0.08f, 0.02f, 0.95f), false);
                GameUI.Fill(new Rect(rLan.x, rLan.y, 5, rLan.height), GameUI.HotOrange, false);
                var lanStyle = new GUIStyle(GameUI.Heading) { fontSize = 17, alignment = TextAnchor.MiddleLeft, fontStyle = FontStyle.Bold };
                lanStyle.normal.textColor = GameUI.HotOrange;
                GUI.Label(new Rect(rLan.x + 16, rLan.y + 7, cw - 145, 26), $"LAN    {lanAddr}", lanStyle);
                var lanSub = new GUIStyle(GameUI.Small) { fontSize = 11, alignment = TextAnchor.MiddleLeft };
                lanSub.normal.textColor = GameUI.Cream;
                GUI.Label(new Rect(rLan.x + 16, rLan.y + 35, cw - 145, 20), "Choose LAN Party, then Join a Friend.", lanSub);
                if (GameUI.ModernButton(new Rect(rLan.xMax - 130, rLan.y + 11, 120, 40), "COPY", GameUI.HotOrange))
                {
                    GUIUtility.systemCopyBuffer = lanAddr;
                    Status = $"Address {lanAddresses[0]} copied to clipboard!";
                }
                cy += 72;
            }

            if (!string.IsNullOrEmpty(Status) && Status != "Offline")
            {
                GameUI.Fill(new Rect(cx, cy, cw, 26), new Color(0.9f, 0.35f, 0.1f, 0.22f), false);
                GameUI.Fill(new Rect(cx, cy, 3, 26), GameUI.HotOrange, false);
                GUI.Label(new Rect(cx + 8, cy + 3, cw - 16, 20), Status, GameUI.BoldLabel);
                cy += 32;
            }

            // Character choice in ready room
            GUI.Label(new Rect(cx, cy, cw, 20), "YOUR CHARACTER", GameUI.Overline);
            cy += 24;
            float btnCharW = (cw - 14) * 0.5f;
            var curChar = local ? local.Character.Value : SelectedCharacter;

            if (GameUI.CharacterCard(new Rect(cx, cy, btnCharW, 58), "DEVIL (SPEEDY)", "+Speed & Agility", GameUI.HotOrange, curChar == CharacterId.Devil))
            {
                SelectedCharacter = CharacterId.Devil;
                if (local) local.SelectCharacterRpc(SelectedCharacter);
            }

            if (GameUI.CharacterCard(new Rect(cx + btnCharW + 14, cy, btnCharW, 58), "GHOST (FLOATY)", "+Floaty High Jump", GameUI.Mint, curChar == CharacterId.Ghost))
            {
                SelectedCharacter = CharacterId.Ghost;
                if (local) local.SelectCharacterRpc(SelectedCharacter);
            }
            cy += 68;

            if (local && lobby && lobby.InLobby)
            {
                // Team Selection
                GUI.Label(new Rect(cx, cy, cw, 20), "PICK YOUR SIDE", GameUI.Overline);
                cy += 24;
                float teamW = (cw - 14) * 0.5f;
                foreach (var team in new[] { TeamId.A, TeamId.B })
                {
                    int cnt = lobby.Count(team);
                    bool hasSpace = TeamLobby.HasTeamSpace(team, cnt, lobby.TeamSize.Value);
                    bool isMyTeam = local.Team.Value == team;
                    Rect rTeam = new Rect(team == TeamId.A ? cx : cx + teamW + 14, cy, teamW, 44);

                    Color tColor = lobby.Color(team);
                    string marker = isMyTeam ? "★ " : "";
                    if (GameUI.ModernButton(rTeam, $"{marker}{team} / {ArenaGameplay.Fit(lobby.Name(team).ToUpperInvariant(), 10)}  ({cnt}/{lobby.TeamSize.Value})", isMyTeam ? tColor : GameUI.PanelLight, isMyTeam))
                    {
                        // A full side can still be joined by taking a bot's seat.
                        if (!isMyTeam && (hasSpace || BotOn(team))) local.SelectTeamRpc(team);
                    }
                }
                cy += 54;

                // Color selector
                GUI.Label(new Rect(cx, cy, cw, 20),
                    lobby.FixedColors ? "COLOR RUSH   /   A BLUE     B RED" :
                    lobby.IsLeader(local) ? "TEAM LEADER — PICK CREW COLOUR" : "Leader picks team colour", GameUI.Small);
                cy += 24;
                float chipW = (cw - 30) / 6f;
                for (byte i = 0; i < (lobby.FixedColors ? 2 : TeamPalette.Count); i++)
                {
                    Rect rChip = new Rect(cx + i * (chipW + 6), cy, chipW, 28);
                    bool isCur = lobby.Index(local.Team.Value) == i;
                    bool canPick = !lobby.FixedColors && lobby.IsLeader(local) && i != lobby.Index(local.Team.Value == TeamId.A ? TeamId.B : TeamId.A);
                    Color c = lobby.FixedColors ? lobby.Color(i == 0 ? TeamId.A : TeamId.B) : TeamPalette.Color(i);

                    GameUI.Fill(rChip, c, false);
                    if (isCur)
                    {
                        GameUI.Fill(new Rect(rChip.x - 2, rChip.y - 2, rChip.width + 4, 2), Color.white, false);
                        GameUI.Fill(new Rect(rChip.x - 2, rChip.yMax, rChip.width + 4, 2), Color.white, false);
                        GameUI.Fill(new Rect(rChip.x - 2, rChip.y - 2, 2, rChip.height + 4), Color.white, false);
                        GameUI.Fill(new Rect(rChip.xMax, rChip.y - 2, 2, rChip.height + 4), Color.white, false);
                    }
                    if (canPick)
                    {
                        var oldBg = GUI.backgroundColor; GUI.backgroundColor = Color.clear;
                        if (GUI.Button(rChip, GUIContent.none, GUIStyle.none)) local.SelectColorRpc(i);
                        GUI.backgroundColor = oldBg;
                    }
                }
                cy += 38;

                // Team name: leader edits, everyone else sees it.
                DrawTeamNameRow(lobby, local, cx, cy, cw);
                cy += 42;

                // Ready Button (solo: the lone human is always ready)
                if (!soloMode)
                {
                    bool isReady = local.Ready.Value;
                    Rect rReady = new Rect(cx, cy, cw, 48);
                    if (GameUI.ModernButton(rReady, isReady ? "✔  READY! (CLICK TO CANCEL)" : "★  I'M READY!",
                        isReady ? GameUI.Mint : GameUI.HotOrange))
                    {
                        local.SetReadyRpc(!isReady);
                    }
                    cy += 54;
                }

                // Start Match Button (Server)
                if (Network.IsServer)
                {
                    GUI.enabled = lobby.CanStart;
                    Rect rStart = new Rect(cx, cy, cw, 46);
                    if (GameUI.ModernButton(rStart, soloMode ? "▶  START PRACTICE!" : "▶  START MATCH!", GameUI.Gold))
                    {
                        lobby.StartGame();
                    }
                    GUI.enabled = true;
                    cy += 52;
                }
            }

            // Leave Button
            Rect rLeave = new Rect(cx, py + ph - 54, cw, 40);
            if (GameUI.ModernButton(rLeave, connecting ? "CANCEL CONNECTION" : "LEAVE LOBBY", GameUI.Coral))
            {
                Stop();
            }

            // ── RIGHT PANEL: MATCH BRIEFING & ROSTER ──
            GameUI.ModernPanel(new Rect(rx, py, rw, ph), GameUI.Mint);

            float rcx = rx + 22;
            float rcw = rw - 44;
            float rcy = py + 18;

            if (lobby && lobby.IsSpawned)
            {
                var mapRect = new Rect(rcx, rcy, (rcw-110)*.5f, 38);
                string mapTitle = ArenaLayout.Title(lobby.Map.Value);
                if (Network.IsServer && lobby.Mode.Value != MatchMode.Arena)
                {
                    if (GameUI.ModernButton(mapRect, mapTitle + " >", GameUI.PanelLight)) lobby.SelectMap(lobby.NextMap);
                }
                else GUI.Label(mapRect, mapTitle, GameUI.Overline);
                var modeRect = new Rect(mapRect.xMax + 8, rcy, mapRect.width, 38);
                var sizeRect = new Rect(rcx + rcw - 94, rcy, 94, 38);
                int size = lobby.TeamSize.Value;
                string format = $"{size}v{size}";
                if (!Network.IsServer) GUI.Label(sizeRect, format, GameUI.Heading);
                else if (GameUI.ModernButton(sizeRect, format + " >", GameUI.Gold) &&
                    !lobby.SelectSize(size == 2 ? 3 : 2)) Status = "Remove extra players before reducing team size.";
                if (Network.IsServer)
                {
                    if (GameUI.ModernButton(modeRect, lobby.ModeTitle + "   >", GameUI.Mint))
                        changingMode = true;
                }
                else GUI.Label(modeRect, lobby.ModeTitle, GameUI.Heading);
            }
            rcy += 48;

            // Roster section
            GUI.Label(new Rect(rcx, rcy, rcw, 18), lobby && lobby.Mode.Value != MatchMode.Arena && !lobby.Balanced ? "FILL BOTH TEAMS TO START" : "PLAYERS IN ROOM", GameUI.Overline);
            rcy += 22;

            if (Gaze && Network.IsConnectedClient)
            {
                foreach (var p in Gaze.Players)
                {
                    Rect rPlayer = new Rect(rcx, rcy, rcw, 32);
                    Color tCol = lobby ? lobby.Color(p.Team.Value) : GameUI.Mint;
                    GameUI.Fill(rPlayer, new Color(0.04f, 0.07f, 0.12f, 0.85f), false);
                    GameUI.Fill(new Rect(rPlayer.x, rPlayer.y, 4, rPlayer.height), tCol, false);

                    string readyIcon = p.Bot ? "BOT" : p.Ready.Value ? "✔ READY" : "WAITING";
                    Color readyCol = p.Bot ? GameUI.Gold : p.Ready.Value ? GameUI.Mint : GameUI.Muted;

                    var pStyle = new GUIStyle(GameUI.BoldLabel);
                    pStyle.normal.textColor = Color.white;
                    GUI.Label(new Rect(rPlayer.x + 12, rPlayer.y + 6, rPlayer.width - 100, 20),
                        $"{p.DisplayName.Value}  ·  {(lobby ? ArenaGameplay.Fit(lobby.Name(p.Team.Value), 14) : "")}", pStyle);

                    var rStyle = new GUIStyle(GameUI.Small);
                    rStyle.normal.textColor = readyCol;
                    rStyle.alignment = TextAnchor.MiddleRight;
                    bool canKick = p.Bot && Network.IsServer && lobby && lobby.InLobby && BotManager.Instance;
                    GUI.Label(new Rect(rPlayer.xMax - (canKick ? 126 : 90), rPlayer.y + 6, 80, 20), readyIcon, rStyle);
                    if (canKick && GameUI.ModernButton(new Rect(rPlayer.xMax - 40, rPlayer.y + 3, 34, 26), "✕", GameUI.Coral))
                        BotManager.Instance.RemoveBot(p);

                    rcy += 38;
                }
            }

            // Bots (host only, in the lobby): fill empty seats and set difficulty.
            if (Network.IsServer && lobby && lobby.InLobby && BotManager.Instance)
            {
                var bots = BotManager.Instance;
                rcy += 4;
                GUI.Label(new Rect(rcx, rcy, rcw, 18), "PRACTICE BOTS", GameUI.Overline);
                rcy += 22;
                float bw = (rcw - 16) / 3f;
                if (GameUI.ModernButton(new Rect(rcx, rcy, bw, 34), "AI  " + BotManager.Label(bots.Difficulty), GameUI.PanelLight))
                    bots.Difficulty = (BotDifficulty)(((int)bots.Difficulty + 1) % 3);
                foreach (var team in new[] { TeamId.A, TeamId.B })
                {
                    Rect rAdd = new Rect(rcx + (bw + 8) * (team == TeamId.A ? 1 : 2), rcy, bw, 34);
                    bool can = bots.CanAdd(team);
                    GUI.enabled = can;
                    if (GameUI.ModernButton(rAdd, $"+ BOT  {team}", can ? lobby.Color(team) : GameUI.PanelLight))
                        bots.AddBot(team);
                    GUI.enabled = true;
                }
                rcy += 44;
            }

            if (lobby && lobby.FiniteSupply)
            {
                DrawStepCard(new Rect(rcx, rcy + 10, rcw, 44), "01", "CONTEST NEUTRAL CRATES", "Both teams can pick up any crate with F.", GameUI.Mint);
                DrawStepCard(new Rect(rcx, rcy + 60, rcw, 44), "02", "GUARD THE SUPPLY", "Hold R to steal. Expired crates are gone.", GameUI.Gold);
                DrawStepCard(new Rect(rcx, rcy + 110, rcw, 44), "03", "BANK THE VALUE", "Hold E at the lit zone. Most points wins.", GameUI.HotOrange);
                return;
            }
            if (lobby && lobby.FixedColors)
            {
                DrawStepCard(new Rect(rcx, rcy + 10, rcw, 44), "01", "COLLECT YOUR COLOR", "Press F near a matching crate.", GameUI.Mint);
                DrawStepCard(new Rect(rcx, rcy + 60, rcw, 44), "02", "STEAL A CRATE", "Face a rival and hold R to change its color.", GameUI.Gold);
                DrawStepCard(new Rect(rcx, rcy + 110, rcw, 44), "03", "SCORE AT THE LIT ZONE", "Hold E to submit. Most points wins.", GameUI.HotOrange);
                return;
            }
            // Quick rules
            rcy += 10;
            GUI.Label(new Rect(rcx, rcy, rcw, 18), "CORE OBJECTIVES", GameUI.Overline);
            rcy += 22;
            DrawStepCard(new Rect(rcx, rcy, rcw, 44), "01", "WATCH & BOOST", "Watch a teammate to speed them up!", GameUI.Mint);
            rcy += 50;
            DrawStepCard(new Rect(rcx, rcy, rcw, 44), "02", "DELIVER & BUILD", "Pick up [F], hold [E] at station.", GameUI.Gold);
            rcy += 50;
            DrawStepCard(new Rect(rcx, rcy, rcw, 44), "03", "CLAIM THE CROWN", "First team to crown WINS!", GameUI.HotOrange);
        }

        bool BotOn(TeamId team) { foreach (var p in Gaze.Players) if (p && p.Bot && p.Team.Value == team) return true; return false; }

        void DrawTeamNameRow(TeamLobby lobby, NetworkPlayer local, float cx, float cy, float cw)
        {
            TeamId team = local.Team.Value;
            if (team != TeamId.A && team != TeamId.B) return;
            if (!lobby.IsLeader(local))
            {
                GUI.Label(new Rect(cx, cy + 6, cw, 22), $"TEAM NAME:  {lobby.Name(team).ToUpperInvariant()}   (leader names the team)", GameUI.Small);
                return;
            }
            if (draftTeam != team) { draftTeam = team; teamNameDraft = lobby.CustomName(team); }
            float setW = 70, rndW = 90, gap = 8;
            float fw = cw - setW - rndW - gap * 2;
            Rect field = new Rect(cx, cy, fw, 34);
            GUI.SetNextControlName("TeamNameField");
            teamNameDraft = GUI.TextField(field, teamNameDraft ?? "", TeamLobby.MaxTeamName, GameUI.ModernInput);
            if (string.IsNullOrEmpty(teamNameDraft) && GUI.GetNameOfFocusedControl() != "TeamNameField")
                GUI.Label(new Rect(field.x + 10, field.y + 7, field.width - 20, 20), $"Name your team ({lobby.Name(team)})", GameUI.Small);
            bool apply = GameUI.ModernButton(new Rect(field.xMax + gap, cy, setW, 34), "SET", lobby.Color(team));
            if (GameUI.ModernButton(new Rect(field.xMax + gap * 2 + setW, cy, rndW, 34), "RANDOM", GameUI.PanelLight))
            {
                string other = lobby.Name(team == TeamId.A ? TeamId.B : TeamId.A);
                for (int i = 0; i < 8; i++)
                {
                    teamNameDraft = TeamLobby.RandomNames[UnityEngine.Random.Range(0, TeamLobby.RandomNames.Length)];
                    if (TeamLobby.NameAllowed(teamNameDraft, other)) break;
                }
                apply = true;
            }
            var e = Event.current;
            if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) &&
                GUI.GetNameOfFocusedControl() == "TeamNameField") { apply = true; e.Use(); }
            if (apply)
            {
                string clean = TeamLobby.CleanTeamName(teamNameDraft);
                string other = lobby.Name(team == TeamId.A ? TeamId.B : TeamId.A);
                if (clean.Length > 0 && !TeamLobby.NameAllowed(clean, other)) Status = "That name is taken by the other team.";
                else
                {
                    teamNameDraft = clean;
                    local.SetTeamNameRpc(clean);
                    PlayerPrefs.SetString(KeyTeamName, clean);
                    Status = clean.Length > 0 ? $"Team name set: {clean}" : "Team name reset to default.";
                }
            }
        }

        void DrawStepCard(Rect r, string num, string title, string desc, Color accent)
        {
            GameUI.Fill(new Rect(r.x + 2, r.y + 3, r.width, r.height), new Color(0, 0, 0, 0.40f), false);
            GameUI.Fill(r, new Color(0.04f, 0.07f, 0.12f, 0.90f), false);

            float bw = 46, bh = r.height;
            GameUI.Fill(new Rect(r.x, r.y, bw, bh), new Color(accent.r * 0.22f, accent.g * 0.22f, accent.b * 0.22f, 0.95f), false);
            GameUI.Fill(new Rect(r.x, r.y, 3, bh), accent, false);

            var badgeStyle = new GUIStyle(GameUI.Center)
            {
                fontSize = 17,
                fontStyle = FontStyle.Bold,
                clipping = TextClipping.Overflow
            };
            badgeStyle.normal.textColor = accent;
            GUI.Label(new Rect(r.x, r.y, bw, bh), num, badgeStyle);

            var titleStyle = new GUIStyle(GameUI.BoldLabel)
            {
                fontSize = 14,
                clipping = TextClipping.Overflow
            };
            titleStyle.normal.textColor = GameUI.Cream;
            GUI.Label(new Rect(r.x + bw + 14, r.y + 8, r.width - bw - 20, 22), title, titleStyle);

            var descStyle = new GUIStyle(GameUI.Small)
            {
                fontSize = 12,
                clipping = TextClipping.Overflow
            };
            descStyle.normal.textColor = GameUI.Muted;
            GUI.Label(new Rect(r.x + bw + 14, r.y + 30, r.width - bw - 20, 20), desc, descStyle);
        }

        void StepCard(float x, float y, float w, string num, string title, string desc, Color accent)
        {
            GameUI.Fill(new Rect(x, y, 36, 36), new Color(accent.r, accent.g, accent.b, 0.15f), false);
            GameUI.Fill(new Rect(x, y, 4, 36), accent, false);
            GUI.Label(new Rect(x, y, 36, 36), num, GameUI.Step);
            GUI.Label(new Rect(x + 44, y + 1, w - 48, 20), title, GameUI.BoldLabel);
            GUI.Label(new Rect(x + 44, y + 22, w - 48, 34), desc, GameUI.Small);
        }

        // ═══════════════════════════════════════════════════
        //  SETTINGS
        // ═══════════════════════════════════════════════════
        void DrawSettings()
        {
            float W = GameUI.Width, H = GameUI.Height;
            GameUI.Fill(new Rect(0, 0, W, H), new Color(0.015f, 0.025f, 0.05f, 0.70f), false);

            if (GameUI.ModernButton(new Rect(28, 16, 120, 42), "<  BACK", GameUI.PanelLight)) screen = 0;
            GameUI.DrawLogo(new Rect(W * 0.5f - 150, 2, 300, 70), false);

            float pw = 900, ph = H - 110;
            float px = W * 0.5f - pw * 0.5f, py = 74;
            GameUI.ModernPanel(new Rect(px, py, pw, ph), GameUI.Gold);

            // ── Sub-tabs ──
            float tw = 160, th = 42, tsx = px + 24, tsy = py + 16;
            if (GameUI.ModernButton(new Rect(tsx, tsy, tw, th), "GRAPHICS", settingsTab == 0 ? GameUI.Gold : GameUI.PanelLight, settingsTab == 0)) settingsTab = 0;
            if (GameUI.ModernButton(new Rect(tsx + tw + 10, tsy, tw, th), "AUDIO", settingsTab == 1 ? GameUI.Mint : GameUI.PanelLight, settingsTab == 1)) settingsTab = 1;
            if (GameUI.ModernButton(new Rect(tsx + (tw + 10) * 2, tsy, tw, th), "CONTROLS", settingsTab == 2 ? GameUI.NeonBlue : GameUI.PanelLight, settingsTab == 2)) settingsTab = 2;

            float cw = pw - 56;
            float ctx = px + 28, cty = py + 72, cth = ph - 130;

            GUILayout.BeginArea(new Rect(ctx, cty, cw, cth));
            settingsScroll = GUILayout.BeginScrollView(settingsScroll);

            if (settingsTab == 0) DrawGraphicsSettings(cw);
            else if (settingsTab == 1) DrawAudioSettings(cw);
            else DrawControlsSettings(cw);

            GUILayout.Space(20);
            GUILayout.BeginHorizontal();
            if (GameUI.Button("APPLY & SAVE", GameUI.Mint, GUILayout.Height(46), GUILayout.Width(220))) GameSettings.ApplyAllSettings();
            GUILayout.Space(12);
            if (GameUI.Button("RESTORE DEFAULTS", GameUI.Coral, GUILayout.Height(46), GUILayout.Width(220))) GameSettings.RestoreDefaults();
            GUILayout.EndHorizontal();

            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        void DrawGraphicsSettings(float w)
        {
            GUILayout.Label("GRAPHICS CONFIGURATION", GameUI.Heading);
            GUILayout.Label("Resolution, display mode, and rendering quality.", GameUI.Small);
            GUILayout.Space(14);

            string[] resNames = new string[GameSettings.AvailableResolutions?.Length ?? 1];
            for (int i = 0; i < resNames.Length; i++)
            {
                if (GameSettings.AvailableResolutions != null && i < GameSettings.AvailableResolutions.Length)
                { var r = GameSettings.AvailableResolutions[i]; resNames[i] = $"{r.width} x {r.height}"; }
                else resNames[i] = $"{Screen.width} x {Screen.height}";
            }
            Rect rr = GUILayoutUtility.GetRect(w, 42);
            GameUI.CycleButton(rr, "Resolution", resNames, GameSettings.SelectedResolutionIndex, out int nr);
            if (nr != GameSettings.SelectedResolutionIndex) { GameSettings.SelectedResolutionIndex = nr; GameSettings.ApplyGraphics(); }

            GUILayout.Space(6);
            int cm = GameSettings.DisplayMode == FullScreenMode.ExclusiveFullScreen ? 0 :
                     GameSettings.DisplayMode == FullScreenMode.FullScreenWindow ? 1 : 2;
            Rect mr = GUILayoutUtility.GetRect(w, 42);
            GameUI.CycleButton(mr, "Display Mode", new[] { "Exclusive FS", "Borderless", "Windowed" }, cm, out int nm);
            if (nm != cm)
            {
                GameSettings.DisplayMode = nm == 0 ? FullScreenMode.ExclusiveFullScreen :
                                           nm == 1 ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
                GameSettings.ApplyGraphics();
            }

            GUILayout.Space(6);
            Rect qr = GUILayoutUtility.GetRect(w, 42);
            GameUI.CycleButton(qr, "Quality", QualitySettings.names, GameSettings.QualityLevel, out int nq);
            if (nq != GameSettings.QualityLevel) { GameSettings.QualityLevel = nq; GameSettings.ApplyGraphics(); }

            GUILayout.Space(6);
            Rect vr = GUILayoutUtility.GetRect(w, 38);
            bool nv = GameUI.Toggle(vr, "VSync", GameSettings.VSync);
            if (nv != GameSettings.VSync) { GameSettings.VSync = nv; GameSettings.ApplyGraphics(); }

            GUILayout.Space(10);
            DrawScreenFXSettings(w);
        }

        // Gaze screen effects: shared by the main and the in-match settings.
        static void DrawScreenFXSettings(float w)
        {
            Rect fr = GUILayoutUtility.GetRect(w, 42);
            GameUI.CycleButton(fr, "Screen Effects", GameSettings.ScreenFXNames, GameSettings.ScreenFX, out int nfx);
            if (nfx != GameSettings.ScreenFX) { GameSettings.ScreenFX = nfx; GameSettings.SaveSettings(); }
            GUILayout.Space(6);
            Rect cr = GUILayoutUtility.GetRect(w, 38);
            bool ncb = GameUI.Toggle(cr, "Colour-blind effects (blue / orange)", GameSettings.ColorBlindFX);
            if (ncb != GameSettings.ColorBlindFX) { GameSettings.ColorBlindFX = ncb; GameSettings.SaveSettings(); }
        }

        void DrawAudioSettings(float w)
        {
            GUILayout.Label("AUDIO CONFIGURATION", GameUI.Heading);
            GUILayout.Label("Adjust volume levels for sound effects and music.", GameUI.Small);
            GUILayout.Space(14);

            Rect sm = GUILayoutUtility.GetRect(w, 40);
            GameUI.Slider(sm, "Master Volume", GameSettings.MasterVolume, 0f, 1f, out float nmv);
            if (Mathf.Abs(nmv - GameSettings.MasterVolume) > 0.001f) { GameSettings.MasterVolume = nmv; GameSettings.ApplyAudio(); }

            GUILayout.Space(6);
            Rect mu = GUILayoutUtility.GetRect(w, 40);
            GameUI.Slider(mu, "Music Volume", GameSettings.MusicVolume, 0f, 1f, out float nmu);
            if (Mathf.Abs(nmu - GameSettings.MusicVolume) > 0.001f) { GameSettings.MusicVolume = nmu; GameSettings.ApplyAudio(); }

            GUILayout.Space(6);
            Rect sf = GUILayoutUtility.GetRect(w, 40);
            GameUI.Slider(sf, "SFX Volume", GameSettings.SFXVolume, 0f, 1f, out float nsf);
            if (Mathf.Abs(nsf - GameSettings.SFXVolume) > 0.001f) { GameSettings.SFXVolume = nsf; GameSettings.ApplyAudio(); }
        }

        void DrawControlsSettings(float w)
        {
            GUILayout.Label("CONTROLS & MOUSE", GameUI.Heading);
            GUILayout.Label("Fine-tune mouse sensitivity and review full combat controls.", GameUI.Small);
            GUILayout.Space(14);

            Rect sr = GUILayoutUtility.GetRect(w, 42);
            GameUI.Slider(sr, "Mouse Sensitivity", GameSettings.MouseSensitivity, 0.02f, 0.50f, out float ns);
            if (Mathf.Abs(ns - GameSettings.MouseSensitivity) > 0.001f) { GameSettings.MouseSensitivity = ns; GameSettings.SaveSettings(); }

            GUILayout.Space(8);
            Rect ir = GUILayoutUtility.GetRect(w, 40);
            bool ni = GameUI.Toggle(ir, "Invert Look Y", GameSettings.InvertY);
            if (ni != GameSettings.InvertY) { GameSettings.InvertY = ni; GameSettings.SaveSettings(); }

            GUILayout.Space(18);
            GameUI.SectionHeader("KEYBOARD & MOUSE BINDINGS", GameUI.NeonBlue, w);

            string[][] keys = {
                new[]{ "[W A S D]",      "Move Forward / Back / Strafe" },
                new[]{ "[SPACE]",        "Jump / High Leap" },
                new[]{ "[F]",            "Pick Up / Carry Energy Crate" },
                new[]{ "[Q]",            "Return Carried Crate To Base" },
                new[]{ "[E] Hold",       "Charge Base Station / Sabotage Enemy Base" },
                new[]{ "[L-CLICK]",      "Punch Knockback (Knocks crate from rivals)" },
                new[]{ "[H]",            "Toggle HUD Mode (Full Tactical / Minimal)" },
                new[]{ "[ESC]",          "Pause Menu / Unlock Cursor" },
            };

            foreach (var k in keys)
            {
                Rect kr = GUILayoutUtility.GetRect(w, 38);
                GameUI.Fill(new Rect(kr.x, kr.y + 2, kr.width, kr.height - 4), new Color(0.035f, 0.06f, 0.10f, 0.85f), false);
                GameUI.Fill(new Rect(kr.x, kr.y + 2, 3, kr.height - 4), GameUI.NeonBlue, false);

                var keyBadgeStyle = new GUIStyle(GameUI.BoldLabel)
                {
                    fontSize = 14,
                    clipping = TextClipping.Overflow,
                    alignment = TextAnchor.MiddleLeft
                };
                keyBadgeStyle.normal.textColor = GameUI.Gold;
                GUI.Label(new Rect(kr.x + 16, kr.y + 2, 160, kr.height - 4), k[0], keyBadgeStyle);

                var keyDescStyle = new GUIStyle(GameUI.Small)
                {
                    fontSize = 13,
                    clipping = TextClipping.Overflow,
                    alignment = TextAnchor.MiddleLeft
                };
                keyDescStyle.normal.textColor = GameUI.Cream;
                GUI.Label(new Rect(kr.x + 180, kr.y + 2, kr.width - 195, kr.height - 4), k[1], keyDescStyle);
                GUILayout.Space(4);
            }
        }

        // ═══════════════════════════════════════════════════
        //  HOW TO PLAY
        // ═══════════════════════════════════════════════════
        void DrawHowToPlay()
        {
            float W = GameUI.Width, H = GameUI.Height;
            GameUI.Fill(new Rect(0, 0, W, H), new Color(0.015f, 0.025f, 0.05f, 0.70f), false);

            if (GameUI.ModernButton(new Rect(28, 16, 120, 42), "<  BACK", GameUI.PanelLight)) screen = 0;
            GameUI.DrawLogo(new Rect(W * 0.5f - 150, 2, 300, 70), false);

            float pw = 900, ph = H - 110;
            float px = W * 0.5f - pw * 0.5f, py = 74;
            GameUI.ModernPanel(new Rect(px, py, pw, ph), GameUI.Mint);

            float cw = pw - 56;
            GUILayout.BeginArea(new Rect(px + 28, py + 20, cw, ph - 40));
            htpScroll = GUILayout.BeginScrollView(htpScroll);

            GUILayout.Label("HOW TO PLAY & WIN", GameUI.Heading);
            GUILayout.Label("A fast-paced LAN arena of speed, sabotage, and staring.", GameUI.Small);
            GUILayout.Space(14);

            DrawHowToPlaySection(cw, "1. THE GAZE SYSTEM", GameUI.Mint, new[] {
                "• ALLY BOOST — Look at your teammate to grant a massive 1.8x movement speed boost!",
                "• RIVAL STARE — Keep eyes on enemies to slow their sprint and track their moves.",
                "• Line of sight is essential — looking away cancels the speed boost instantly."
            });

            DrawHowToPlaySection(cw, "2. SUPPLY CRATES & BASE STATIONS", GameUI.Gold, new[] {
                "• Approach team energy crates and press [F] to hoist and carry them.",
                "• Haul crates to your team's base stations and HOLD [E] to charge and build.",
                "• Each team must charge 2 base stations to unlock the center crown forcefield."
            });

            DrawHowToPlaySection(cw, "3. INFILTRATION & SABOTAGE", GameUI.Coral, new[] {
                "• Sneak across the arena to enemy base stations and HOLD [E] to dismantle their power!",
                "• Sabotaged crates are kicked back out to the dispenser, setting rivals back.",
                "• In sudden-death overtime, a successful sabotage wins the match on the spot!"
            });

            DrawHowToPlaySection(cw, "4. RACE TO THE GOLDEN CROWN", GameUI.HotOrange, new[] {
                "• Once both base stations are fully powered, the arena center crown unlocks.",
                "• Sprint into the center platform — first player to reach the crown WINS!",
                "• If time expires with bases tied, sudden-death overtime begins immediately."
            });

            DrawHowToPlaySection(cw, "5. COMBAT & DEFENSE", GameUI.NeonBlue, new[] {
                "• [LEFT CLICK] to punch — a direct hit knocks opponents back and forces them to drop crates!",
                "• Punching has a short cooldown, so time your strikes carefully during pursuits.",
                "• Press [Q] to voluntarily drop your crate if you need to sprint or defend yourself."
            });

            GUILayout.Space(16);
            if (GameUI.Button("<  BACK TO MENU", GameUI.Mint, GUILayout.Height(46), GUILayout.Width(220))) screen = 0;

            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        void DrawHowToPlaySection(float w, string title, Color accent, string[] bullets)
        {
            float cardH = 30 + bullets.Length * 24;
            Rect r = GUILayoutUtility.GetRect(w, cardH);
            GameUI.Fill(new Rect(r.x, r.y, r.width, r.height), new Color(0.03f, 0.05f, 0.09f, 0.85f), false);
            GameUI.Fill(new Rect(r.x, r.y, 3, r.height), accent, false);

            var titleStyle = new GUIStyle(GameUI.BoldLabel)
            {
                fontSize = 15,
                clipping = TextClipping.Overflow,
                alignment = TextAnchor.MiddleLeft
            };
            titleStyle.normal.textColor = accent;
            GUI.Label(new Rect(r.x + 14, r.y + 6, r.width - 24, 20), title, titleStyle);

            float by = r.y + 28;
            var bulletStyle = new GUIStyle(GameUI.Small)
            {
                fontSize = 13,
                clipping = TextClipping.Overflow,
                alignment = TextAnchor.MiddleLeft
            };
            bulletStyle.normal.textColor = GameUI.Cream;

            foreach (var b in bullets)
            {
                GUI.Label(new Rect(r.x + 16, by, r.width - 28, 20), b, bulletStyle);
                by += 24;
            }
            GUILayout.Space(10);
        }

        // ═══════════════════════════════════════════════════
        //  PAUSE MENU (in-match)
        // ═══════════════════════════════════════════════════
        void DrawPauseMenu(TeamLobby lobby, NetworkPlayer local)
        {
            if (ArenaGameplay.Instance && ArenaGameplay.Instance.Finished.Value) return;
            if (Cursor.lockState == CursorLockMode.Locked) return;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (ArenaProbe.CaptureHud) return;
#endif

            GameUI.Fill(new Rect(0, 0, GameUI.Width, GameUI.Height), new Color(0.01f, 0.02f, 0.04f, 0.55f), false);

            if (pauseSettingsOpen) { DrawPauseSettings(); return; }

            float mw = 340, mh = soloMode && Network.IsServer ? 450 : 400;
            Rect mr = new Rect(GameUI.Width * 0.5f - mw * 0.5f, GameUI.Height * 0.5f - mh * 0.5f, mw, mh);
            GameUI.Card(mr);
            GameUI.Fill(new Rect(mr.x, mr.y, mr.width, 4), GameUI.Mint, false);

            GameUI.DrawLogo(new Rect(mr.x + 18, mr.y + 10, mw - 36, 48));

            GUILayout.BeginArea(new Rect(mr.x + 22, mr.y + 66, mw - 44, mh - 82));
            GUILayout.Label("MATCH PAUSED", GameUI.Heading);
            GUILayout.Space(6);

            if (GameUI.Button("RESUME", GameUI.Mint, GUILayout.Height(44)))
            { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
            GUILayout.Space(4);
            if (GameUI.Button("SETTINGS", GameUI.Gold, GUILayout.Height(44))) pauseSettingsOpen = true;
            GUILayout.Space(4);
            GameUI.HudChoice();
            GUILayout.Space(8);
            GUILayout.Label("[H] toggle HUD  \u2022  Click arena to resume", GameUI.Small);
            GUILayout.Space(8);

            if (Network.IsServer && soloMode && GameUI.Button("RESTART MATCH", GameUI.Mint, GUILayout.Height(42)))
            { lobby.RestartMatch(); Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
            if (Network.IsServer && GameUI.Button("BACK TO LOBBY", GameUI.Gold, GUILayout.Height(42)))
                lobby.ReturnToLobby();
            if (GameUI.Button("LEAVE MATCH", GameUI.Coral, GUILayout.Height(42))) Stop();
            GUILayout.EndArea();
        }

        void DrawPauseSettings()
        {
            float mw = 620, mh = 480;
            Rect r = new Rect(GameUI.Width * 0.5f - mw * 0.5f, GameUI.Height * 0.5f - mh * 0.5f, mw, mh);
            GameUI.Card(r);
            GameUI.Fill(new Rect(r.x, r.y, r.width, 4), GameUI.Gold, false);

            float w = r.width - 48;
            GUILayout.BeginArea(new Rect(r.x + 24, r.y + 16, w, r.height - 32));
            settingsScroll = GUILayout.BeginScrollView(settingsScroll);

            GUILayout.Label("IN-GAME SETTINGS", GameUI.Heading);
            GUILayout.Space(8);

            GameUI.SectionHeader("AUDIO", GameUI.Mint, w);
            Rect sm = GUILayoutUtility.GetRect(w, 32);
            GameUI.Slider(sm, "Master Volume", GameSettings.MasterVolume, 0f, 1f, out float nmv);
            if (Mathf.Abs(nmv - GameSettings.MasterVolume) > 0.001f) { GameSettings.MasterVolume = nmv; GameSettings.ApplyAudio(); }

            Rect mu = GUILayoutUtility.GetRect(w, 32);
            GameUI.Slider(mu, "Music Volume", GameSettings.MusicVolume, 0f, 1f, out float nmu);
            if (Mathf.Abs(nmu - GameSettings.MusicVolume) > 0.001f) { GameSettings.MusicVolume = nmu; GameSettings.ApplyAudio(); }

            Rect sf = GUILayoutUtility.GetRect(w, 32);
            GameUI.Slider(sf, "SFX Volume", GameSettings.SFXVolume, 0f, 1f, out float nsf);
            if (Mathf.Abs(nsf - GameSettings.SFXVolume) > 0.001f) { GameSettings.SFXVolume = nsf; GameSettings.ApplyAudio(); }

            GUILayout.Space(8);
            GameUI.SectionHeader("CONTROLS", GameUI.NeonBlue, w);
            Rect sr = GUILayoutUtility.GetRect(w, 32);
            GameUI.Slider(sr, "Mouse Sensitivity", GameSettings.MouseSensitivity, 0.02f, 0.50f, out float ns);
            if (Mathf.Abs(ns - GameSettings.MouseSensitivity) > 0.001f) { GameSettings.MouseSensitivity = ns; GameSettings.SaveSettings(); }

            Rect ir = GUILayoutUtility.GetRect(w, 32);
            bool ni = GameUI.Toggle(ir, "Invert Y", GameSettings.InvertY);
            if (ni != GameSettings.InvertY) { GameSettings.InvertY = ni; GameSettings.SaveSettings(); }

            GUILayout.Space(8);
            GameUI.SectionHeader("SCREEN EFFECTS", GameUI.Mint, w);
            DrawScreenFXSettings(w);

            GUILayout.Space(14);
            if (GameUI.Button("CLOSE & RESUME", GameUI.Gold, GUILayout.Height(44)))
            { GameSettings.SaveSettings(); pauseSettingsOpen = false; }

            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        // ═══════════════════════════════════════════════════
        //  CHARACTER CHOICE widget
        // ═══════════════════════════════════════════════════
        void DrawCharacterChoice(NetworkPlayer player)
        {
            GameUI.SectionHeader("YOUR IDENTITY", GameUI.Gold, 500);
            GUILayout.Label("PLAYER NAME", GameUI.Small);
            GUI.backgroundColor = GameUI.PanelLight;
            string next = GUILayout.TextField(PlayerName, 16);
            GUI.backgroundColor = Color.white;
            if (next != PlayerName)
            {
                PlayerName = next;
                PlayerPrefs.SetString("WW.PlayerName", NetworkPlayer.CleanName(next));
                if (player) player.SetDisplayNameRpc(next);
            }
            GUILayout.Space(6);
            GUILayout.Label("CHOOSE YOUR CHARACTER", GameUI.BoldLabel);
            var sel = player ? player.Character.Value : SelectedCharacter;
            int idx = (int)sel;
            GUILayout.BeginHorizontal();
            if (GameUI.Button((idx == 0 ? "\u25B6 " : "") + "DEVIL (SPEEDY)", idx == 0 ? GameUI.HotOrange : GameUI.PanelLight, GUILayout.Height(44))) idx = 0;
            if (GameUI.Button((idx == 1 ? "\u25B6 " : "") + "GHOST (FLOATY)", idx == 1 ? GameUI.NeonBlue : GameUI.PanelLight, GUILayout.Height(44))) idx = 1;
            GUILayout.EndHorizontal();
            if (idx != (int)sel)
            {
                SelectedCharacter = (CharacterId)idx;
                if (player) player.SelectCharacterRpc(SelectedCharacter);
            }
        }
    }
}
