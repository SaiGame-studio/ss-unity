using System;

namespace SaiGame.Services
{
    /// <summary>One current party member.</summary>
    [Serializable]
    public class MatchmakingPartyMember
    {
        public string profile_id;
        public bool ready;
        public string joined_at;
    }
}
