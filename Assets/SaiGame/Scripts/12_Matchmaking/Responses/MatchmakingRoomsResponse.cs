using System;

namespace SaiGame.Services
{
    /// <summary>Response of GET /rooms.</summary>
    [Serializable]
    public class MatchmakingRoomsResponse
    {
        public MatchmakingRoom[] rooms;
    }
}
