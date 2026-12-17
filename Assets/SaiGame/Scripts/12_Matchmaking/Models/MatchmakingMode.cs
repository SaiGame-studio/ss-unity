using System;

namespace SaiGame.Services
{
    /// <summary>One owner-configured matchmaking mode.</summary>
    [Serializable]
    public class MatchmakingMode
    {
        public int player_count;
        public string team_setup;
        public string game_rule;
        public string client_transport;
        public string mode_key;
        public int rules_version;
        public bool enabled;
        public bool private_enabled;
        public bool public_enabled;
        public int team_count;
        public int team_size;
        public int min_party_size;
        public int max_party_size;
        public bool solo_fill;
        public int private_min_players;
        public int private_max_players;
        public bool allow_short_handed;
        public int min_players_to_start;
        public int reconnect_grace_seconds;
        public int max_wait_seconds;
        public string[] regions;
        public string[] build_groups;
        public bool player_room_settings_enabled;
        public string[] player_overridable;
    }
}
