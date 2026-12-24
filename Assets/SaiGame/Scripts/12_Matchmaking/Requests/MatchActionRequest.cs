using System;

namespace SaiGame.Services
{
    /// <summary>Body of POST /matches/actions. command is poll, append, finish or leave.</summary>
    [Serializable]
    public class MatchActionRequest
    {
        public string match_id, command, request_id, action, public_data;
        public long seq, after;
    }
}
