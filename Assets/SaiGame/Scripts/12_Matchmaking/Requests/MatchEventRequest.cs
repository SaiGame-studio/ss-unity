using System;

namespace SaiGame.Services
{
    /// <summary>
    /// Body of POST /matches/events. Every seat that saw the event sends the same event_key
    /// and content; a different content for the same key is stored as its own row.
    /// </summary>
    [Serializable]
    public class MatchEventRequest
    {
        public string match_id, event_key, event_type, data;
    }
}
