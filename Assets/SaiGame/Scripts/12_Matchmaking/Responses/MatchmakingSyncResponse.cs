using System;

namespace SaiGame.Services
{
    /// <summary>Response of POST /sync and of every party, ticket or match command.</summary>
    [Serializable]
    public class MatchmakingSyncResponse
    {
        public int player_count;
        public string team_setup;
        public string seat;
        public string game_rule;
        public string client_transport;
        public string state;
        public long version;
        public MatchmakingParty party;
        /// <summary>Current version of the party's mode. Empty (no mode_key) without a party or on older servers.</summary>
        public MatchmakingMode mode;
        public string ticket_id;
        public string match_id;
        public string team;
        public int poll_after_ms;
        public bool unchanged;
        /// <summary>Pending party invites; only sent while this player is in no party.</summary>
        public MatchmakingInvite[] invites;
    }
}
