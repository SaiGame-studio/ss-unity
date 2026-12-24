using System;

namespace SaiGame.Services
{
    /// <summary>Body of remove-member and transfer-leader.</summary>
    [Serializable]
    public class PartyTargetRequest
    {
        public string party_id;
        public long roster_revision;
        public string profile_id;
    }
}
