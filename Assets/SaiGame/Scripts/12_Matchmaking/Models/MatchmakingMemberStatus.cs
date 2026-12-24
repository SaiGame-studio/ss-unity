using System;

namespace SaiGame.Services
{
    /// <summary>One party member as shown to the game: role, ready status, then profile id. Rebuilt on every state change.</summary>
    [Serializable]
    public class MatchmakingMemberStatus
    {
        public const string RoleLeader = "leader";
        public const string RoleMember = "member";
        public const string StatusReady = "ready";
        public const string StatusNotReady = "not_ready";

        public string role;
        public string status;
        public string profile_id;

        public bool IsLeader => this.role == RoleLeader;
        public bool IsReady => this.status == StatusReady;
    }
}
