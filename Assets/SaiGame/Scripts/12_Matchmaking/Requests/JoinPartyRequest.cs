using System;

namespace SaiGame.Services
{
    /// <summary>Body of POST /parties/join.</summary>
    [Serializable]
    public class JoinPartyRequest
    {
        public string request_id;
        public string invite_code;
    }
}
