using System;

namespace SaiGame.Services
{
    /// <summary>Body of POST /parties/join when joining a room from the room list.</summary>
    [Serializable]
    public class JoinRoomRequest
    {
        public string request_id;
        public string room_id;
    }
}
