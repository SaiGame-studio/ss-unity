using System;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace SaiGame.Services
{
    /// <summary>
    /// Match events API, attached next to Matchmaking. Players report what they saw happen in
    /// the current match. The event content's slug is the event key, so every seat that types
    /// the same content reports the same event, and the server stores it once with the seats
    /// that sent it. Events never change the match.
    /// API path: POST /api/v1/player/games/{game_id}/multiplayer/matches/events.
    /// </summary>
    [RequireComponent(typeof(Matchmaking))]
    public class MatchEvents : SaiBehaviour
    {
        public const int MaxEventKeyLength = 128;
        /// <summary>Event content is one line of at most this many characters.</summary>
        public const int MaxEventContentLength = 50;

        private static readonly char[] LineBreaks = { '\r', '\n' };

        [SerializeField] protected Matchmaking matchmaking;

        [Header("Event")]
        [Tooltip("Event type: 1-64 of a-z 0-9 _, for example kill.")]
        [SerializeField] protected string eventType = "custom";
        [Tooltip("What happened, one line of at most 50 characters, for example \"A kill B\". Its slug becomes the event key and the text is sent as data.")]
        [SerializeField] protected string eventContent = "";

        [Header("Last Sent")]
        [SerializeField] protected MatchEventResponse lastEvent;

        public string EventType => this.eventType;
        public string EventContent => this.eventContent;
        /// <summary>The event key the current content would be sent with.</summary>
        public string EventKey => ToEventKey(this.eventContent);
        /// <summary>The last event the server stored for this player, with the seats that sent it.</summary>
        public MatchEventResponse LastEvent => this.lastEvent;

        protected override void LoadComponents()
        {
            base.LoadComponents();
            if (this.matchmaking == null) this.matchmaking = GetComponent<Matchmaking>();
        }

        /// <summary>Sends the event typed in the eventType and eventContent fields.</summary>
        public void SendEvent(Action<MatchEventResponse> onSuccess = null, Action<string> onError = null)
        {
            this.SubmitEvent(this.eventType, this.eventContent, onSuccess, onError);
        }

        /// <summary>
        /// Reports an event this player saw in the current match. Every seat that saw it should
        /// send the same type and content; the content's slug is the event key.
        /// </summary>
        public void SubmitEvent(string type, string content, Action<MatchEventResponse> onSuccess = null, Action<string> onError = null)
        {
            string matchId = this.matchmaking.CurrentState?.match_id;
            if (string.IsNullOrEmpty(matchId))
            {
                Matchmaking.Fail(nameof(SubmitEvent), "precondition", "No current match. Sync first.", onError);
                return;
            }
            string key = ToEventKey(content);
            if (key.Length == 0)
            {
                Matchmaking.Fail(nameof(SubmitEvent), "precondition", "Event content needs at least one letter or digit.", onError);
                return;
            }
            if (content.Length > MaxEventContentLength || content.IndexOfAny(LineBreaks) >= 0)
            {
                Matchmaking.Fail(nameof(SubmitEvent), "precondition", $"Event content must be one line of at most {MaxEventContentLength} characters.", onError);
                return;
            }
            int generation = this.matchmaking.SessionGeneration;
            var request = new MatchEventRequest { match_id = matchId, event_key = key, event_type = type, data = content };
            this.matchmaking.Request("POST", "/matches/events", JsonUtility.ToJson(request), json =>
            {
                if (generation != this.matchmaking.SessionGeneration) return;
                this.lastEvent = JsonUtility.FromJson<MatchEventResponse>(json);
                onSuccess?.Invoke(this.lastEvent);
            }, onError);
        }

        /// <summary>Makes text valid event content: line breaks become spaces, cut to MaxEventContentLength.</summary>
        public static string ToEventContent(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string line = text.Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ');
            return line.Length > MaxEventContentLength ? line.Substring(0, MaxEventContentLength) : line;
        }

        /// <summary>
        /// Slugs event content into an event key: accents removed, lowercase a-z and 0-9, every
        /// other run of characters one dash, at most 128 characters. "A kill B" becomes "a-kill-b".
        /// </summary>
        public static string ToEventKey(string content)
        {
            if (string.IsNullOrEmpty(content)) return "";
            var key = new StringBuilder(Math.Min(content.Length, MaxEventKeyLength));
            bool dash = false;
            foreach (char raw in content.Normalize(NormalizationForm.FormD))
            {
                if (CharUnicodeInfo.GetUnicodeCategory(raw) == UnicodeCategory.NonSpacingMark) continue;
                char c = raw == 'đ' || raw == 'Đ' ? 'd' : char.ToLowerInvariant(raw);
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9'))
                {
                    if (dash && key.Length > 0) key.Append('-');
                    dash = false;
                    key.Append(c);
                    if (key.Length >= MaxEventKeyLength) break;
                }
                else dash = true;
            }
            if (key.Length > MaxEventKeyLength) key.Length = MaxEventKeyLength;
            return key.ToString().TrimEnd('-');
        }
    }
}
