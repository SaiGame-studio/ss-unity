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
        public MatchmakingPartyMember[] members;
    }
}
