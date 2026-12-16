using System;

namespace SaiGame.Services
{
    /// <summary>Body of leave and rotate-code: the party and roster revision the client expects.</summary>
    [Serializable]
    public class PartyRefRequest
    {
        public string party_id;
        public long roster_revision;
    }
}
