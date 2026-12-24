using System;

namespace SaiGame.Services
{
    /// <summary>Response of POST /parties. invite_code is empty on a retried request.</summary>
    [Serializable]
    public class CreatePartyResponse
    {
        public MatchmakingParty party;
        public string invite_code;
    }
}
