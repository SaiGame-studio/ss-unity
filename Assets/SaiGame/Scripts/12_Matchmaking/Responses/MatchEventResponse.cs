using System;

namespace SaiGame.Services
{
    /// <summary>
    /// One stored content of a match event key and the seats that sent it. Events never
    /// change the match; they are kept for deciding results later.
    /// </summary>
    [Serializable]
    public class MatchEventResponse
    {
        public string event_id, match_id, event_key, event_type, data, proposed_by, proposed_team, created_at;
        /// <summary>Seats that sent this exact content, the proposer first.</summary>
        public string[] approved_by;
    }
}
