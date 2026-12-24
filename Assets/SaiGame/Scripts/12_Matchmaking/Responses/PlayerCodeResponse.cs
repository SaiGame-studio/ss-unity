using System;

namespace SaiGame.Services
{
    /// <summary>Response of GET /player-code and POST /player-code/rotate: the caller's personal code.</summary>
    [Serializable]
    public class PlayerCodeResponse
    {
        public string player_code;
    }
}
