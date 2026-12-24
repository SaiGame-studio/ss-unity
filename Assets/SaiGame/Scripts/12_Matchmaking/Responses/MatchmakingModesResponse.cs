using System;

namespace SaiGame.Services
{
    /// <summary>Response of GET /modes.</summary>
    [Serializable]
    public class MatchmakingModesResponse
    {
        public MatchmakingMode[] modes;
    }
}
