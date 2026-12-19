using System;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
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
        /// <summary>Event type is 1 to this many of a-z 0-9 _.</summary>
        public const int MaxEventTypeLength = 20;
        /// <summary>Event content is one line of at most this many characters.</summary>
        public const int MaxEventContentLength = 50;
        /// <summary>The only event type match rewards read.</summary>
        public const string RewardEventType = "game_reward";
        /// <summary>Reward content prefix: add the winning seat letters, for example "winners-AC".</summary>
        public const string WinnersPrefix = "winners-";
        /// <summary>Reward content prefix: add the losing seat letters, for example "losers-BD".</summary>
        public const string LosersPrefix = "losers-";

        private static readonly char[] LineBreaks = { '\r', '\n' };
        private static readonly Regex EventTypePattern = new Regex("^[a-z0-9_]{1," + MaxEventTypeLength + "}$");

        [SerializeField] protected Matchmaking matchmaking;

        [Header("Event")]
        [Tooltip("Event type: 1-20 of a-z 0-9 _. Match rewards read only game_reward.")]
        [SerializeField] protected string eventType = RewardEventType;
        [Tooltip("What happened, one line of at most 50 characters. For match rewards: winners- or losers- followed by seat letters, for example \"winners-AC\". Its slug becomes the event key and the text is sent as data.")]
        [SerializeField] protected string eventContent = WinnersPrefix;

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
            if (string.IsNullOrEmpty(type) || !EventTypePattern.IsMatch(type))
            {
                Matchmaking.Fail(nameof(SubmitEvent), "precondition", $"Event type must be 1-{MaxEventTypeLength} of a-z 0-9 _.", onError);
                return;
            }
            content ??= "";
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

        /// <summary>Makes text a valid event type: lowercase, other characters become _, cut to MaxEventTypeLength.</summary>
        public static string ToEventType(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var type = new StringBuilder(Math.Min(text.Length, MaxEventTypeLength));
            foreach (char raw in text.ToLowerInvariant())
            {
                if (type.Length >= MaxEventTypeLength) break;
                type.Append((raw >= 'a' && raw <= 'z') || (raw >= '0' && raw <= '9') || raw == '_' ? raw : '_');
            }
            return type.ToString();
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
