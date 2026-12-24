using System;

namespace SaiGame.Services
{
    /// <summary>Body of POST /tickets for solo quick play.</summary>
    [Serializable]
    public class QuickPlayRequest
    {
        public string request_id;
        public string mode_key;
        public string gameplay_region;
        public string build_group;
    }
}
