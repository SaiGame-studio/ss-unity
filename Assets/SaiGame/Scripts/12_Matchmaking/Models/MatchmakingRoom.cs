using System;

namespace SaiGame.Services
{
    /// <summary>One open room of a room-style mode that still has a free seat.</summary>
    [Serializable]
    public class MatchmakingRoom
    {
        public string room_id;
        public string mode_key;
        public string leader_profile_id;
        public int players;
        public int max_players;
        public string created_at;
    }
}
