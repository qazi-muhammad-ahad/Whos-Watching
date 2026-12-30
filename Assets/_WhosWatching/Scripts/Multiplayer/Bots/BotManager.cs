using System.Linq;
using Unity.Netcode;
using UnityEngine;

namespace WhosWatching
{
    // Server-side owner of practice bots: spawning, naming, team filling and removal.
    // Bots are ordinary NetworkPlayer objects, so every client sees and collides with them normally.
    public sealed class BotManager : MonoBehaviour
    {
        public static BotManager Instance { get; private set; }
        const string KeyDifficulty = "WW.BotDifficulty";
        static readonly string[] BotNames = { "Ember", "Wisp", "Cinder", "Shade", "Murk", "Gloom", "Pip", "Hex" };

        BotDifficulty difficulty;
        public BotDifficulty Difficulty
        {
            get => difficulty;
            set { difficulty = value; PlayerPrefs.SetInt(KeyDifficulty, (int)value); }
        }

        NetworkGameManager Session => NetworkGameManager.Instance;
        bool IsServer => Session && Session.Network && Session.Network.IsServer;

        void Awake()
        {
            Instance = this;
            difficulty = (BotDifficulty)Mathf.Clamp(PlayerPrefs.GetInt(KeyDifficulty, (int)BotDifficulty.Normal), 0, 2);
        }
        void OnDestroy() { if (Instance == this) Instance = null; }

        public int BotCount => Session && Session.Gaze ? Session.Gaze.Players.Count(p => p && p.Bot) : 0;
        public int BotsOn(TeamId team) => Session.Gaze.Players.Count(p => p && p.Bot && p.Team.Value == team);

        public bool CanAdd(TeamId team)
        {
            var lobby = TeamLobby.Instance;
            return IsServer && lobby && lobby.InLobby && (team == TeamId.A || team == TeamId.B) &&
                   TeamLobby.HasTeamSpace(team, lobby.Count(team), lobby.TeamSize.Value) && Session.OccupiedSeats() < lobby.Capacity;
        }

        public NetworkPlayer AddBot(TeamId team)
        {
            if (!CanAdd(team)) return null;
            var prefab = Session.Network.NetworkConfig.PlayerPrefab;
            if (!prefab) { Debug.LogWarning("[Bots] No player prefab configured."); return null; }

            var arena = ArenaGameplay.Instance;
            var anchor = arena ? (team == TeamId.B ? arena.SpawnB : arena.SpawnA) : null;
            Vector3 position = anchor ? anchor.position : Vector3.up * 2;
            Quaternion rotation = anchor ? Quaternion.Euler(0, anchor.eulerAngles.y, 0) : Quaternion.identity;

            var go = Instantiate(prefab, position, rotation);
            go.name = "Bot " + NextName();
            var player = go.GetComponent<NetworkPlayer>();
            player.PrepareBot(go.name, Random.value < 0.5f ? CharacterId.Devil : CharacterId.Ghost);
            go.GetComponent<NetworkObject>().Spawn(true);
            Session.Gaze.SetTeam(player, team); // also respawns at the team base
            go.AddComponent<BotBrain>().Init(player);
            if (arena) BotNav.Ensure(arena);
            return player;
        }

        public bool RemoveBot(NetworkPlayer bot)
        {
            if (!IsServer || !bot || !bot.Bot || !bot.IsSpawned) return false;
            if (ArenaGameplay.Instance && ArenaGameplay.Instance.IsSpawned) ArenaGameplay.Instance.Release(bot);
            bot.NetworkObject.Despawn(true);
            return true;
        }

        public bool RemoveBot(TeamId team)
        {
            var bot = Session.Gaze.Players.Where(p => p && p.Bot && p.Team.Value == team).OrderByDescending(p => p.PlayerKey).FirstOrDefault();
            return RemoveBot(bot);
        }

        public void RemoveAll()
        {
            if (!IsServer) return;
            foreach (var bot in Session.Gaze.Players.Where(p => p && p.Bot).ToList()) RemoveBot(bot);
        }

        // Solo practice: the human keeps their team; fill to 1v1 or 2v2 with bots.
        public void FillSolo(NetworkPlayer human, int perTeam)
        {
            if (!IsServer || !human) return;
            TeamId mine = human.Team.Value == TeamId.B ? TeamId.B : TeamId.A;
            TeamId theirs = mine == TeamId.A ? TeamId.B : TeamId.A;
            var lobby = TeamLobby.Instance;
            perTeam = Mathf.Clamp(perTeam, lobby.Mode.Value == MatchMode.Arena ? 1 : 2, 3);
            if (!lobby.SelectSize(Mathf.Max(2, perTeam))) return;
            while (lobby.Count(theirs) < perTeam && AddBot(theirs)) { }
            while (lobby.Count(mine) < perTeam && AddBot(mine)) { }
            // Shrinking from 2v2 to 1v1 removes the extra bots.
            while (lobby.Count(theirs) > perTeam && RemoveBot(theirs)) { }
            while (lobby.Count(mine) > perTeam && RemoveBot(mine)) { }
        }

        string NextName()
        {
            var used = Session.Gaze.Players.Where(p => p).Select(p => p.DisplayName.Value.ToString()).ToHashSet();
            foreach (var n in BotNames.OrderBy(_ => Random.value))
                if (!used.Contains("Bot " + n)) return n;
            return BotNames[Random.Range(0, BotNames.Length)] + Random.Range(2, 9);
        }

        public static string Label(BotDifficulty d) => d switch
        {
            BotDifficulty.Easy => "EASY",
            BotDifficulty.Hard => "HARD",
            _ => "NORMAL"
        };
    }
}
