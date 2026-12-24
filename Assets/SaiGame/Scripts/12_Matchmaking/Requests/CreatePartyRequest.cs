using System;

namespace SaiGame.Services
{
    /// <summary>Body of POST /parties.</summary>
    [Serializable]
    public class CreatePartyRequest
    {
        public string request_id;
        public string mode_key;
    }
}
