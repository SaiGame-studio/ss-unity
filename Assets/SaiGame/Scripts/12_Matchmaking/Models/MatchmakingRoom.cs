using System;

namespace SaiGame.Services
{
    /// <summary>One room of a room-style mode that still has a free seat, forming or running.</summary>
    [Serializable]
    public class MatchmakingRoom
    {
        public string room_id;
        public string mode_key;
        public string leader_profile_id;
        public int players;
        public int max_players;
        /// <summary>"forming" before the match starts, "assigned" while a running match still takes players.</summary>
        public string state;
        /// <summary>A private room needs its room code to join; pass it to JoinRoom.</summary>
        public bool @private;
        public string created_at;
    }
}
