using System.Collections.Generic;
using System.Linq;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace WhosWatching
{
    public enum ArenaMapId : byte { Arena, Crossfire, Skybreak, Factory }
    public enum MatchMode : byte { Arena, ColorRush, CrateWars }

    // One scene NetworkObject owns shared choices. Only the server writes them.
    public sealed class TeamLobby : NetworkBehaviour
    {
        public static TeamLobby Instance { get; private set; }
        public NetworkVariable<byte> ColorA = new(0), ColorB = new(1);
        public NetworkVariable<ArenaMapId> Map = new(ArenaMapId.Arena);
        public NetworkVariable<int> TeamSize = new(2);
        public bool Supports(ArenaMapId id) => id == ArenaMapId.Arena || Mode.Value != MatchMode.Arena &&
            (id == ArenaMapId.Factory || id == (TeamSize.Value == 2 ? ArenaMapId.Crossfire : ArenaMapId.Skybreak));
        public bool SelectMap(ArenaMapId id)
        {
            if (!IsServer || !InLobby || !Supports(id)) return false;
            if (Map.Value == id) return true;
            Map.Value = id;
            foreach (var p in NetworkGameManager.Instance.Gaze.Players)
                if (p && !p.Bot) p.Ready.Value = false;
            return true;
        }
        public ArenaMapId NextMap => Map.Value switch {
            ArenaMapId.Arena => TeamSize.Value == 2 ? ArenaMapId.Crossfire : ArenaMapId.Skybreak,
            ArenaMapId.Factory => ArenaMapId.Arena, _ => ArenaMapId.Factory
        };
        public int Capacity => TeamSize.Value * 2;
        public bool Balanced => BalancedWith(Count(TeamId.A), Count(TeamId.B), TeamSize.Value);
        public static bool BalancedWith(int a, int b, int size) =>
            SessionRules.ValidTeamSize(size) && a == size && b == size;
        public bool SelectSize(int size)
        {
            if (!IsServer || !InLobby || !SessionRules.ValidTeamSize(size) ||
                Count(TeamId.A) > size || Count(TeamId.B) > size ||
                NetworkGameManager.Instance.OccupiedSeats() > size * 2) return false;
            if (size == TeamSize.Value) return true;
            TeamSize.Value = size;
            if (!Supports(Map.Value)) Map.Value = ArenaMapId.Arena;
            foreach (var p in NetworkGameManager.Instance.Gaze.Players)
                if (p && !p.Bot) p.Ready.Value = false;
            return true;
        }
        public NetworkVariable<MatchMode> Mode = new(MatchMode.Arena);
        public bool FixedColors => Mode.Value == MatchMode.ColorRush;
        public bool FiniteSupply => Mode.Value == MatchMode.CrateWars;
        public string ModeTitle => FixedColors ? "COLOR RUSH" : FiniteSupply ? "CRATE WARS" : "ARENA";
        public MatchMode NextMode => FixedColors ? MatchMode.CrateWars : FiniteSupply ? MatchMode.Arena : MatchMode.ColorRush;
        public bool SelectMode(MatchMode mode)
        {
            if (!IsServer || !InLobby || (mode != MatchMode.Arena && mode != MatchMode.ColorRush && mode != MatchMode.CrateWars)) return false;
            if (Mode.Value == mode) return true;
            Mode.Value = mode;
            if (!Supports(Map.Value)) Map.Value = ArenaMapId.Arena;
            foreach (var p in NetworkGameManager.Instance.Gaze.Players)
                if (p && !p.Bot) p.Ready.Value = false;
            return true;
        }
        public NetworkVariable<bool> Playing = new(false);
        // Custom team names set by each team leader in the lobby. Empty = default "<Colour> Team".
        // Display only: gameplay always uses TeamId.
        public NetworkVariable<FixedString64Bytes> NameA = new(default), NameB = new(default);
        public const int MaxTeamName = 16;
        public static readonly string[] RandomNames = {
            "Spooky Squad", "Night Owls", "Eye Spies", "Peek-a-Crew", "Ghost Gang", "Stare Bears",
            "Blink Brigade", "Side Eyes", "The Lookouts", "Watch Party", "Glare Bears", "Hex Crew"
        };
        // Hook for a future profanity filter: lower-case words that are refused in team names.
        public static readonly HashSet<string> BlockedWords = new();
        public bool InLobby => IsSpawned && !Playing.Value;
        public static bool GameplayAllowed => Instance && Instance.IsSpawned && (Instance.Playing.Value || ProbeBypass) &&
            (!ArenaGameplay.Instance || !ArenaGameplay.Instance.IsSpawned || !ArenaGameplay.Instance.Finished.Value);
        public static bool ProbeBypass {
            get {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                return SmokeProbe.Active || GazeProbe.Active || ScreenGazeProbe.Active;
#else
                return false;
#endif
            }
        }
        void Awake()
        {
            Instance = this;
            Map.OnValueChanged += (_, id) => { if (ArenaGameplay.Instance) ArenaGameplay.Instance.ApplyLayout(id); };
        }
        public override void OnDestroy() { if (Instance == this) Instance = null; base.OnDestroy(); }
        public override void OnNetworkSpawn()
        {
            if (IsServer) { Mode.Value = NetworkGameManager.Instance ? NetworkGameManager.Instance.SelectedMode : MatchMode.Arena; Map.Value = ArenaMapId.Arena; TeamSize.Value = 2; ColorA.Value = 0; ColorB.Value = 1; Playing.Value = false; NameA.Value = default; NameB.Value = default; }
        }
        public string CustomName(TeamId team) => team == TeamId.B ? NameB.Value.ToString() : team == TeamId.A ? NameA.Value.ToString() : "";
        public string Name(TeamId team)
        {
            if (FixedColors && team != TeamId.None && string.IsNullOrEmpty(CustomName(team)))
                return team == TeamId.A ? "Blue Team" : "Red Team";
            return TeamName(CustomName(team), team, Index(team));
        }
        public static string TeamName(string custom, TeamId team, byte colorIndex)
        {
            if (team != TeamId.A && team != TeamId.B) return "Neutral";
            return string.IsNullOrWhiteSpace(custom) ? TeamPalette.Names[TeamPalette.Valid(colorIndex) ? colorIndex : 0] + " Team" : custom;
        }
        // Same characters as player names; runs of spaces collapse; at most 16 characters; "" if nothing usable.
        public static string CleanTeamName(string value)
        {
            var result = new System.Text.StringBuilder();
            bool space = false;
            foreach (char c in value ?? "")
            {
                if (result.Length >= MaxTeamName) break;
                if (c == ' ' || char.IsWhiteSpace(c)) { space = result.Length > 0; continue; }
                if (!(char.IsLetterOrDigit(c) || c == '_' || c == '-')) continue;
                if (space) { if (result.Length + 1 >= MaxTeamName) break; result.Append(' '); space = false; }
                result.Append(c);
            }
            return result.ToString();
        }
        public static bool NameAllowed(string clean, string otherTeamName)
        {
            if (string.Equals(clean, otherTeamName, System.StringComparison.OrdinalIgnoreCase)) return false;
            foreach (var word in clean.ToLowerInvariant().Split(' ', '_', '-'))
                if (BlockedWords.Contains(word)) return false;
            return true;
        }
        // Leader-only, lobby-only, validated on the server. Empty input resets to the colour default.
        public bool SetTeamName(NetworkPlayer player, string value)
        {
            if (!IsServer || !InLobby || !IsLeader(player)) return false;
            TeamId team = player.Team.Value;
            if (team != TeamId.A && team != TeamId.B) return false;
            string clean = CleanTeamName(value);
            TeamId other = team == TeamId.A ? TeamId.B : TeamId.A;
            if (clean.Length > 0 && !NameAllowed(clean, Name(other))) return false;
            if (clean == CustomName(team)) return true;
            var stored = new FixedString64Bytes(clean);
            if (team == TeamId.A) NameA.Value = stored; else NameB.Value = stored;
            foreach (var p in NetworkGameManager.Instance.Gaze.Players.Where(p => p.Team.Value == team)) p.Ready.Value = false;
            return true;
        }
        public byte Index(TeamId team) => FixedColors ? (byte)(team == TeamId.B ? 1 : 0)
            : team == TeamId.B ? ColorB.Value : ColorA.Value;
        public Color Color(TeamId team) => team == TeamId.None ? TeamPalette.Neutral :
            FixedColors ? (team == TeamId.A ? RushBlue : RushRed) : TeamPalette.Color(Index(team));
        public Color RushBlue = new(0.08f, 0.44f, 1f), RushRed = new(1f, 0.12f, 0.12f);
        public NetworkPlayer Leader(TeamId team) => NetworkGameManager.Instance.Gaze.Players
            .Where(p => p && p.IsSpawned && p.Team.Value == team)
            .OrderBy(p => p.Bot).ThenBy(p => p.OwnerClientId).ThenBy(p => p.PlayerKey).FirstOrDefault(); // humans lead
        public bool IsLeader(NetworkPlayer player) => player && Leader(player.Team.Value) == player;
        public int Count(TeamId team) => NetworkGameManager.Instance.Gaze.Players.Count(p => p && p.IsSpawned && p.Team.Value == team);
        public static bool HasTeamSpace(TeamId team, int count, int size = 2) => SessionRules.ValidTeamSize(size) && (team == TeamId.A || team == TeamId.B) && count < size;
        public bool ChangeTeam(NetworkPlayer player, TeamId team)
        {
            if (!IsServer || !InLobby || !player || !player.IsSpawned ||
                !NetworkGameManager.Instance.Gaze.Players.Contains(player)) return false;
            if (team == player.Team.Value) return true;
            if (!HasTeamSpace(team,Count(team), TeamSize.Value))
            {
                // A human may take a bot's seat: the bot moves to the human's old side.
                var bot = player.Bot ? null : NetworkGameManager.Instance.Gaze.Players.FirstOrDefault(p => p && p.Bot && p.Team.Value == team);
                TeamId old = player.Team.Value;
                if (!bot || (old != TeamId.A && old != TeamId.B)) return false;
                NetworkGameManager.Instance.Gaze.SetTeam(bot, old);
            }
            NetworkGameManager.Instance.Gaze.SetTeam(player,team);
            foreach (var p in NetworkGameManager.Instance.Gaze.Players) p.Ready.Value = false;
            return true;
        }
        // Bots are always ready; at least one human must be present and every human ready.
        public bool CanStart => InLobby && ReadyRoster && NetworkGameManager.Instance.Gaze.Players.All(p => p.Bot || p.Ready.Value);
        public bool CanRematch => IsServer && Playing.Value && ReadyRoster;
        bool ReadyRoster => Supports(Map.Value) &&
            ((Mode.Value == MatchMode.Arena && TeamSize.Value == 2) || Balanced) &&
            NetworkGameManager.Instance.Gaze.Players.Count >= 2 &&
            Leader(TeamId.A) && Leader(TeamId.B) &&
            NetworkGameManager.Instance.Gaze.Players.Any(p => !p.Bot);
        public static bool CanStartWith(int players, bool leaderA, bool leaderB, int humans, int humansReady) =>
            players >= 2 && leaderA && leaderB && humans > 0 && humansReady == humans;
        public bool ChooseColor(NetworkPlayer player, byte index)
        {
            if (!IsServer || !InLobby || FixedColors || !IsLeader(player) ||
                !TeamPalette.CanChoose(index, Index(player.Team.Value == TeamId.A ? TeamId.B : TeamId.A))) return false;
            if (Index(player.Team.Value) == index) return true;
            if (player.Team.Value == TeamId.A) ColorA.Value = index; else ColorB.Value = index;
            foreach (var p in NetworkGameManager.Instance.Gaze.Players.Where(p => p.Team.Value == player.Team.Value)) p.Ready.Value = false;
            return true;
        }
        public void StartGame()
        {
            if (!IsServer || !CanStart) return;
            Playing.Value = true;
            if (ArenaGameplay.Instance) ArenaGameplay.Instance.SpawnEveryone();
            NetworkGameManager.Instance.Gaze.ResetEffects();
        }
        // Solo/practice restart: fresh round without passing through the lobby.
        public void RestartMatch()
        {
            if (!IsServer || !Playing.Value) return;
            if (ArenaGameplay.Instance) ArenaGameplay.Instance.SpawnEveryone();
            NetworkGameManager.Instance.Gaze.ResetEffects();
        }
        public void ReturnToLobby()
        {
            if (!IsServer) return;
            Playing.Value = false;
            if (ArenaGameplay.Instance) ArenaGameplay.Instance.ResetRound();
            foreach (var p in NetworkGameManager.Instance.Gaze.Players) p.Ready.Value = false;
            NetworkGameManager.Instance.Gaze.ResetEffects();
        }
    }
}
