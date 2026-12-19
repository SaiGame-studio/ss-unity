using System;
using System.Diagnostics;
using System.Net.Http;
using System.Text;
using System.Threading;

namespace SaiGame.Services
{
    /// <summary>
    /// Keeps the player's seat while the Unity player loop is not running: the window lost
    /// focus with Application.runInBackground off, the Editor is paused, or a long frame stalls.
    /// Coroutines stop then, so a background timer sends sync itself once the server has heard
    /// nothing for QuietBeforeSendMs. The main thread refreshes the request data every poll.
    /// WebGL has no threads, and mobile systems suspend a backgrounded app, so neither is covered.
    /// </summary>
    internal sealed class MatchmakingKeepAlive : IDisposable
    {
        private const int CheckIntervalMs = 5000;
        // Below the server's 30 s SeatConnectionTimeout, above the 10 s idle poll.
        private const int QuietBeforeSendMs = 12000;
        private const int RequestTimeoutMs = 8000;

        private static readonly HttpClient Http = CreateClient();
        private static readonly Stopwatch Clock = Stopwatch.StartNew();

        // Clock time (ms) of the last sync or action poll the server answered; -1 before the first.
        // Written by the main thread and the timer thread.
        private long lastReplyMs = -1;
        private Timer timer;
        private int sending;

        // Request snapshot written by the main thread, read by the timer thread.
        private volatile string url;
        private volatile string accessToken;
        private volatile string body;
        private volatile string gameId;

        /// <summary>Seconds since the server last answered a sync or action poll, or -1 before the first answer.</summary>
        public float SecondsSinceReply
        {
            get
            {
                long last = Interlocked.Read(ref this.lastReplyMs);
                return last < 0 ? -1f : (Clock.ElapsedMilliseconds - last) / 1000f;
            }
        }

        public void MarkReply() => Interlocked.Exchange(ref this.lastReplyMs, Clock.ElapsedMilliseconds);

        public void ResetReply() => Interlocked.Exchange(ref this.lastReplyMs, -1);

        /// <summary>Updates what the next background sync sends. Main thread only.</summary>
        public void SetRequest(string syncUrl, string token, string syncBody, string clientGameId)
        {
            this.url = syncUrl;
            this.accessToken = token;
            this.body = syncBody;
            this.gameId = clientGameId;
        }

        public void Start()
        {
#if !UNITY_WEBGL || UNITY_EDITOR
            if (this.timer == null) this.timer = new Timer(_ => this.Tick(), null, CheckIntervalMs, CheckIntervalMs);
#endif
        }

        public void Stop()
        {
            this.timer?.Dispose();
            this.timer = null;
        }

        public void Dispose() => this.Stop();

        private void Tick()
        {
            string target = this.url, token = this.accessToken;
            if (string.IsNullOrEmpty(target) || string.IsNullOrEmpty(token)) return;
            // Nothing to keep before the first answer, and nothing to do while the main loop polls.
            long last = Interlocked.Read(ref this.lastReplyMs);
            if (last < 0 || Clock.ElapsedMilliseconds - last < QuietBeforeSendMs) return;
            if (Interlocked.Exchange(ref this.sending, 1) == 1) return;
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, target)
                {
                    Content = new StringContent(this.body ?? "", Encoding.UTF8, "application/json"),
                };
                request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {token}");
                request.Headers.TryAddWithoutValidation(SaiServer.CLIENT_VERSION_HEADER, $"{SaiServer.CLIENT_NAME}/{SaiServer.PACKAGE_VERSION}");
                if (!string.IsNullOrEmpty(this.gameId)) request.Headers.TryAddWithoutValidation(SaiServer.CLIENT_ID_HEADER, this.gameId);
                using var cancel = new CancellationTokenSource(RequestTimeoutMs);
                using HttpResponseMessage response = Http.SendAsync(request, cancel.Token).GetAwaiter().GetResult();
                if (response.IsSuccessStatusCode) this.MarkReply();
            }
            catch (Exception)
            {
                // Best effort: the main loop reports errors once the player loop runs again.
            }
            finally
            {
                Interlocked.Exchange(ref this.sending, 0);
            }
        }

        private static HttpClient CreateClient()
        {
            // Matches SaiServer: certificate checks are skipped only for loopback (local) servers.
            var handler = new HttpClientHandler
            {
                ServerCertificateCustomValidationCallback = (message, certificate, chain, errors) =>
                    errors == System.Net.Security.SslPolicyErrors.None || (message.RequestUri != null && message.RequestUri.IsLoopback),
            };
            return new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        }
    }
}
