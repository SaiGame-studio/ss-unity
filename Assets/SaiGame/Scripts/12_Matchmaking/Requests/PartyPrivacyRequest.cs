using System;

namespace SaiGame.Services
{
    /// <summary>Makes the leader's room private (joined only with its room code) or public.</summary>
    [Serializable]
    public class PartyPrivacyRequest
    {
        public string party_id;
        public long roster_revision;
        public bool @private;
    }
}
