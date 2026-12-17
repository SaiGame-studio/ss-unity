using System;

namespace SaiGame.Services
{
    /// <summary>A party snapshot visible to its members.</summary>
    [Serializable]
    public class MatchmakingParty
    {
        public string party_id;
        public string leader_profile_id;
        public string mode_key;
        public long roster_revision;
        public string state;
        public string invite_expires_at;
        /// <summary>A private room stays in the room list but is joined only with its room code.</summary>
        public bool @private;
        public MatchmakingPartyMember[] members;
    }
}
