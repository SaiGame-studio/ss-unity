using System.Collections.Generic;
using System.Globalization;

namespace SaiGame.Services
{
    /// <summary>
    /// Private room settings a room creator may change, only when the mode owner allows
    /// them. Leave a value null to keep the mode default.
    /// </summary>
    public class MatchmakingRoomSettings
    {
        public int? MaxPlayers;
        public bool? AllowShortHanded;
        public int? MinPlayersToStart;
        public int? ReconnectGraceSeconds;

        /// <summary>Builds the JSON object with only the values that were set.</summary>
        public string ToJson()
        {
            List<string> parts = new List<string>();
            if (this.MaxPlayers.HasValue) parts.Add($"\"max_players\":{this.MaxPlayers.Value.ToString(CultureInfo.InvariantCulture)}");
            if (this.AllowShortHanded.HasValue) parts.Add($"\"allow_short_handed\":{(this.AllowShortHanded.Value ? "true" : "false")}");
            if (this.MinPlayersToStart.HasValue) parts.Add($"\"min_players_to_start\":{this.MinPlayersToStart.Value.ToString(CultureInfo.InvariantCulture)}");
            if (this.ReconnectGraceSeconds.HasValue) parts.Add($"\"reconnect_grace_seconds\":{this.ReconnectGraceSeconds.Value.ToString(CultureInfo.InvariantCulture)}");
            return "{" + string.Join(",", parts) + "}";
        }
    }
}
