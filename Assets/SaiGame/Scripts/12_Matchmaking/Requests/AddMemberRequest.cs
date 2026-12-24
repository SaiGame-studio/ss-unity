using System;

namespace SaiGame.Services
{
    /// <summary>Body of add-member: the leader's party and the personal code of the player to add.</summary>
    [Serializable]
    public class AddMemberRequest
    {
        public string party_id;
        public long roster_revision;
        public string player_code;
    }
}
