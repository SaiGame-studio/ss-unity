using System;

namespace SaiGame.Services
{
    /// <summary>Body of POST /sync.</summary>
    [Serializable]
    public class MatchmakingSyncRequest
    {
        public long known_version;
    }
}
