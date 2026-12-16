using System;

namespace SaiGame.Services
{
    /// <summary>Response of POST /parties/current/rotate-code.</summary>
    [Serializable]
    public class InviteCodeResponse
    {
        public string invite_code;
    }
}
