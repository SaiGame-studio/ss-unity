using System;

namespace SaiGame.Services
{
    /// <summary>Body of PUT /parties/current/ready.</summary>
    [Serializable]
    public class PartyReadyRequest
    {
        public string party_id;
        public long roster_revision;
        public bool ready;
    }
}
