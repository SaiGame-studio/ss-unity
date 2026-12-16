using System;

namespace SaiGame.Services
{
    [Serializable]
    public class MatchPublicMove
    {
        public long turn;
        public string team, action, public_data;
    }
}
