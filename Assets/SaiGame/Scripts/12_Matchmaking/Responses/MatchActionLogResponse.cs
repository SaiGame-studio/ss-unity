using System;

namespace SaiGame.Services
{
    /// <summary>
    /// The caller's view of an HTTP match and one page of its action log. The server
    /// orders actions but never decides whose turn it is; the game applies its own rules.
    /// </summary>
    [Serializable]
    public class MatchActionLogResponse
    {
        public string match_id, state, game_rule, team_setup, seat, team, expires_at;
        public int player_count;
        public long next_seq;
        public string finish_seat, finish_team;
        public string[] finish_seats;
        /// <summary>Seats that left the match while it is still in progress.</summary>
        public string[] left_seats;
        /// <summary>Seats whose players went quiet and are inside their reconnect window.</summary>
        public string[] disconnected_seats;
        public MatchAction[] actions;
        public bool has_more;
    }
}
