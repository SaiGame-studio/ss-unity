using System;

namespace SaiGame.Services
{
    /// <summary>A pending invite to a forming party, sent by its leader with this player's personal code.</summary>
    [Serializable]
    public class MatchmakingInvite
    {
        public string party_id;
        public string leader_profile_id;
        public string mode_key;
        /// <summary>The invite stops working at this time unless the leader sends it again.</summary>
        public string expires_at;
    }
}
