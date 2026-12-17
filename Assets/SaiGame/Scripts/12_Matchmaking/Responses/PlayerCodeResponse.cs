using System;

namespace SaiGame.Services
{
    /// <summary>Response of GET /player-code: the caller's reusable personal code.</summary>
    [Serializable]
    public class PlayerCodeResponse
    {
        public string player_code;
    }
}
