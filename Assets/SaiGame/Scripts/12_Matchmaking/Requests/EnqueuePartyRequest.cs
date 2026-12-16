using System;

namespace SaiGame.Services
{
    /// <summary>Body of POST /tickets for a ready party.</summary>
    [Serializable]
    public class EnqueuePartyRequest
    {
        public string request_id;
        public string party_id;
        public long roster_revision;
        public string gameplay_region;
        public string build_group;
    }
}
