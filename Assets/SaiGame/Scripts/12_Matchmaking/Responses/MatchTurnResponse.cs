using System;

namespace SaiGame.Services
{
    [Serializable]
    public class MatchTurnResponse
    {
        public string match_id, state, team, current_team, finish_team, expires_at;
        public long next_turn;
        public MatchPublicMove[] moves;
        public bool has_more;
    }
}
