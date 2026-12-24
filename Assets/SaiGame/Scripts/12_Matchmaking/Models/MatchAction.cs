using System;

namespace SaiGame.Services
{
    /// <summary>One stored entry of a match action log.</summary>
    [Serializable]
    public class MatchAction
    {
        public long seq;
        public string seat, team, action, public_data;
    }
}
