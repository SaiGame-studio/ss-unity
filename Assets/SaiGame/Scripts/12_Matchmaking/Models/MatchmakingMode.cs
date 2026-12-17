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
        /// <summary>Label only: "system" or "lua_script".</summary>
        public string match_controller;
        /// <summary>"pool": search and get paired. "room": create a room or join one from ListRooms.</summary>
        public string matching_style;
        /// <summary>Room style only: JoinParty with an invite code works when true. Pooling never uses codes.</summary>
        public bool allow_room_code;
        /// <summary>When true, LeaveMatch also takes the player out of their party. False keeps the party together.</summary>
        public bool leave_match_leaves_party;
        /// <summary>When true, players may take empty seats of a running match until a finish vote starts.</summary>
        public bool allow_join_in_progress;
        public string mode_key;
        /// <summary>Display name set by the studio; it may change at any time, unlike mode_key.</summary>
        public string mode_name;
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
