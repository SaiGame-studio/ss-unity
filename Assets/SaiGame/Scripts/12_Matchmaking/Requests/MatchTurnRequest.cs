using System;

namespace SaiGame.Services
{
    [Serializable]
    public class MatchTurnRequest
    {
        public string match_id, command, request_id, action, public_data;
        public long turn, after;
    }
}
