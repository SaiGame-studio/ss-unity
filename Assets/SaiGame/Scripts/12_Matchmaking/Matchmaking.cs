using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.Serialization;

namespace SaiGame.Services
{
    /// <summary>
    /// Party formation, public search and private matches over REST polling.
    /// HTTP matches poll the ordered public action log. API paths start with
    /// /api/v1/player/games/{game_id}/multiplayer.
    /// </summary>
    [DefaultExecutionOrder(-99)]
    public class Matchmaking : SaiBehaviour
    {
        public const string HttpTransport = "http";
        /// <summary>Raised with each polled page of the current HTTP match's action log.</summary>
        public event Action<MatchActionLogResponse> OnMatchActions;
        private string actionMatch;
        private long lastSeq;
        // Seats that had left the current match at the last poll; a change triggers one sync.
        private int knownLeftSeats;
        private MatchActionLogResponse lastMatchLog;
        private int sessionGeneration;

        // The server marks a seated player disconnected after 30 s without a request
        // (SeatConnectionTimeout). A stuck request (InFlightTimeoutMs) plus the longest
        // backoff must stay well below it, so a polling player never loses the seat.
        private const int MaxBackoffMs = 8000;
        private const int InFlightTimeoutMs = 10000;
        private const int FirstPollJitterMs = 1000;

        /// <summary>Raised whenever sync returns a new state version.</summary>
        public event Action<MatchmakingSyncResponse> OnStateChanged;
        public event Action<string> OnRequestFailure;

        [Header("Sync Loop")]
        [Tooltip("Start polling sync automatically once GamerProgress is loaded (fetched or created).")]
        [FormerlySerializedAs("autoSyncOnLogin")]
        [SerializeField] protected bool autoSyncOnGamerProgressLoaded = false;

        [Header("Current State")]
        [SerializeField] protected MatchmakingSyncResponse currentState;
        [SerializeField] protected string lastInviteCode;
        [Tooltip("This player's reusable personal code for this game. A party leader types it to add this player.")]
        [SerializeField] protected string playerCode;
        [Tooltip("Members of the current party: role, ready status and profile id. Rebuilt after every state change.")]
        [SerializeField] protected List<MatchmakingMemberStatus> members = new List<MatchmakingMemberStatus>();

        // Unity creates serialized class fields itself, so currentState is never null: this marks a real server state.
        private bool hasState;
        private string syncStatus = "Not synced";
        private bool? syncSucceeded;

        private Coroutine syncLoop;
        private bool syncInFlight;
        // Identifies the latest loop request; a response to an older one (timed out) is ignored.
        private int inFlightToken;
        private float inFlightSince;
        private int failedPolls;
        // Unity stops coroutines when the component is disabled; the loop restarts on enable.
        private bool resumeSyncOnEnable;
        // Tracks the last server answer and sends sync from a background thread while the player loop is paused.
        private readonly MatchmakingKeepAlive keepAlive = new MatchmakingKeepAlive();

        public MatchmakingSyncResponse CurrentState => this.currentState;
        /// <summary>Changes on every sign-in session; a reply from an older session is dropped.</summary>
        internal int SessionGeneration => this.sessionGeneration;
        public string LastInviteCode => this.lastInviteCode;
        /// <summary>The latest action log page of the current match, or null before the first poll.</summary>
        public MatchActionLogResponse LastMatchLog => this.lastMatchLog;
        /// <summary>This player's personal code, loaded by GetPlayerCode. Empty until then.</summary>
        public string PlayerCode => this.playerCode;
        /// <summary>Members of the current party (leader first, then join order). Empty without a party.</summary>
        public IReadOnlyList<MatchmakingMemberStatus> Members => this.members;
        public bool IsSyncing => this.syncLoop != null;
        /// <summary>Seconds since the server last answered a sync or action poll, or -1 before the first answer.</summary>
        public float SecondsSinceLastSync => this.keepAlive.SecondsSinceReply;
        /// <summary>Result of the latest sync: in progress, succeeded with the state, or failed with the reason.</summary>
        public string SyncStatus => this.syncStatus;
        /// <summary>True after a successful sync, false after a failed one, null before the first result.</summary>
        public bool? SyncSucceeded => this.syncSucceeded;

        private static string BasePath => $"/api/v1/player/games/{SaiServer.Instance.GameId}/multiplayer";

        protected override void LoadComponents()
        {
            base.LoadComponents();
            GamerProgress gamerProgress = SaiServer.Instance?.GamerProgress;
            if (gamerProgress != null)
            {
                gamerProgress.OnGetProgressSuccess -= this.HandleGamerProgressLoaded;
                gamerProgress.OnGetProgressSuccess += this.HandleGamerProgressLoaded;
                gamerProgress.OnCreateProgressSuccess -= this.HandleGamerProgressLoaded;
                gamerProgress.OnCreateProgressSuccess += this.HandleGamerProgressLoaded;
            }
            if (SaiServer.Instance?.SaiAuth == null) return;
            SaiServer.Instance.SaiAuth.OnLoginSuccess -= this.HandleLoginSuccess;
            SaiServer.Instance.SaiAuth.OnLoginSuccess += this.HandleLoginSuccess;
            SaiServer.Instance.SaiAuth.OnLogoutSuccess -= this.HandleLogoutSuccess;
            SaiServer.Instance.SaiAuth.OnLogoutSuccess += this.HandleLogoutSuccess;
        }

        protected virtual void OnEnable()
        {
            if (!this.resumeSyncOnEnable) return;
            this.resumeSyncOnEnable = false;
            this.StartSync();
        }

        protected virtual void OnDisable()
        {
            if (this.syncLoop == null) return;
            // The coroutine is already dead; clear it so IsSyncing and StartSync stay truthful.
            this.syncLoop = null;
            this.syncInFlight = false;
            this.resumeSyncOnEnable = true;
        }

        protected virtual void OnDestroy()
        {
            this.keepAlive.Dispose();
            GamerProgress gamerProgress = SaiServer.Instance?.GamerProgress;
            if (gamerProgress != null)
            {
                gamerProgress.OnGetProgressSuccess -= this.HandleGamerProgressLoaded;
                gamerProgress.OnCreateProgressSuccess -= this.HandleGamerProgressLoaded;
            }
            if (SaiServer.Instance?.SaiAuth == null) return;
            SaiServer.Instance.SaiAuth.OnLoginSuccess -= this.HandleLoginSuccess;
            SaiServer.Instance.SaiAuth.OnLogoutSuccess -= this.HandleLogoutSuccess;
        }

        /// <summary>Kept as an override point. Auto sync now waits for GamerProgress, because the server rejects player calls before it is loaded.</summary>
        protected virtual void HandleLoginSuccess(LoginResponse response)
        {
        }

        protected virtual void HandleGamerProgressLoaded(GamerProgressData data)
        {
            if (this.autoSyncOnGamerProgressLoaded) this.StartSync();
        }

        protected virtual void HandleLogoutSuccess()
        {
            this.StopSync();
            this.sessionGeneration++;
            this.actionMatch = null;
            this.lastMatchLog = null;
            this.lastSeq = 0;
            this.currentState = null;
            this.hasState = false;
            this.keepAlive.ResetReply();
            this.lastInviteCode = null;
            this.playerCode = null;
            this.members.Clear();
            this.SetSyncStatus("Not synced", null);
        }

        // ── Sync loop ───────────────────────────────────────────────────────────

        /// <summary>
        /// Starts polling. Sync runs first after a random delay, keeps one request in
        /// flight, honors poll_after_ms and backs off with jitter on failure. Call it
        /// on app start before creating a party or ticket so an existing assignment is
        /// recovered.
        /// </summary>
        public void StartSync()
        {
            if (this.syncLoop != null) return;
            if (!this.isActiveAndEnabled)
            {
                this.resumeSyncOnEnable = true;
                return;
            }
            this.syncLoop = StartCoroutine(this.SyncLoop());
            this.keepAlive.Start();
            LogInfo(nameof(StartSync), "sync loop started");
        }

        /// <summary>Stops polling, for example after connecting to the game session.</summary>
        public void StopSync()
        {
            this.resumeSyncOnEnable = false;
            this.keepAlive.Stop();
            if (this.syncLoop == null) return;
            StopCoroutine(this.syncLoop);
            this.syncLoop = null;
            this.syncInFlight = false;
            LogInfo(nameof(StopSync), "sync loop stopped");
        }

        private IEnumerator SyncLoop()
        {
            yield return new WaitForSecondsRealtime(UnityEngine.Random.Range(0, FirstPollJitterMs) / 1000f);
            while (true)
            {
                int waitMs = this.currentState != null && this.currentState.poll_after_ms > 0 ? this.currentState.poll_after_ms : 10000;
                this.UpdateKeepAliveRequest();
                if (!this.syncInFlight)
                {
                    if (this.currentState?.state == "in_progress" && this.currentState.client_transport == HttpTransport)
                        this.PollActions(this.currentState.match_id);
                    else this.Sync();
                }
                while (this.syncInFlight && Time.realtimeSinceStartup - this.inFlightSince < InFlightTimeoutMs / 1000f) yield return null;
                if (this.syncInFlight)
                {
                    // A stuck request must not silence the player: drop it and poll again after a backoff.
                    this.inFlightToken++;
                    this.syncInFlight = false;
                    this.failedPolls++;
                    this.SetSyncStatus($"Sync timed out at {DateTime.Now:HH:mm:ss}", false);
                }
                if (this.failedPolls > 0)
                {
                    int backoff = Math.Min(MaxBackoffMs, 1000 * (1 << Math.Min(this.failedPolls, 5)));
                    waitMs = backoff / 2 + UnityEngine.Random.Range(0, backoff / 2);
                }
                yield return new WaitForSecondsRealtime(waitMs / 1000f);
            }
        }

        /// <summary>Reads the caller's current party, ticket or match once.</summary>
        public void Sync(Action<MatchmakingSyncResponse> onSuccess = null, Action<string> onError = null)
        {
            long known = this.hasState ? this.currentState.version : -1;
            string body = known >= 0 ? JsonUtility.ToJson(new MatchmakingSyncRequest { known_version = known }) : "";
            int token = this.BeginInFlight();
            this.SetSyncStatus("Syncing...", this.syncSucceeded);
            int generation = this.sessionGeneration;
            this.Send("POST", "/sync", body,
                state =>
                {
                    if (generation != this.sessionGeneration) return;
                    this.keepAlive.MarkReply();
                    if (token != this.inFlightToken)
                    {
                        onSuccess?.Invoke(this.currentState);
                        return;
                    }
                    this.syncInFlight = false;
                    this.failedPolls = 0;
                    this.ApplyState(state);
                    string change = state.unchanged ? "unchanged" : "updated";
                    this.SetSyncStatus($"Synced at {DateTime.Now:HH:mm:ss}: {this.currentState.state} (version {this.currentState.version}, {change})", true);
                    onSuccess?.Invoke(this.currentState);
                },
                error =>
                {
                    if (token == this.inFlightToken)
                    {
                        this.syncInFlight = false;
                        this.failedPolls++;
                        this.SetSyncStatus($"Sync failed at {DateTime.Now:HH:mm:ss}: {error}", false);
                    }
                    onError?.Invoke(error);
                });
        }

        /// <summary>Gives the keep-alive thread the current URL, token and known version.</summary>
        private void UpdateKeepAliveRequest()
        {
            SaiServer server = SaiServer.Instance;
            if (server == null) return;
            string token = server.HasValidAccessToken ? server.AccessToken : "";
            string body = this.hasState ? JsonUtility.ToJson(new MatchmakingSyncRequest { known_version = this.currentState.version }) : "";
            this.keepAlive.SetRequest($"{server.BaseUrl}{BasePath}/sync", token, body, server.GameId);
        }

        /// <summary>Marks a loop request as in flight and returns its token.</summary>
        private int BeginInFlight()
        {
            this.syncInFlight = true;
            this.inFlightSince = Time.realtimeSinceStartup;
            return ++this.inFlightToken;
        }

        // ── Modes and party ─────────────────────────────────────────────────────

        public void GetModes(Action<MatchmakingModesResponse> onSuccess, Action<string> onError = null)
        {
            this.Request("GET", "/modes", null, json => onSuccess?.Invoke(JsonUtility.FromJson<MatchmakingModesResponse>(json)), onError);
        }

        /// <summary>Creates a party. Pass the same requestId when retrying.</summary>
        public void CreateParty(string modeKey, Action<CreatePartyResponse> onSuccess = null, Action<string> onError = null, string requestId = null)
        {
            string body = JsonUtility.ToJson(new CreatePartyRequest { request_id = requestId ?? MatchmakingRequestId.New(), mode_key = modeKey });
            this.Request("POST", "/parties", body, json =>
            {
                CreatePartyResponse created = JsonUtility.FromJson<CreatePartyResponse>(json);
                if (!string.IsNullOrEmpty(created.invite_code)) this.lastInviteCode = created.invite_code;
                onSuccess?.Invoke(created);
            }, onError);
        }

        public void JoinParty(string inviteCode, Action<MatchmakingParty> onSuccess = null, Action<string> onError = null, string requestId = null)
        {
            string body = JsonUtility.ToJson(new JoinPartyRequest { request_id = requestId ?? MatchmakingRequestId.New(), invite_code = inviteCode });
            this.Request("POST", "/parties/join", body, json => onSuccess?.Invoke(JsonUtility.FromJson<MatchmakingParty>(json)), onError);
        }

        /// <summary>Lists open rooms of a room-style mode (newest first, at most 50).</summary>
        public void ListRooms(string modeKey, Action<MatchmakingRoomsResponse> onSuccess, Action<string> onError = null)
        {
            this.Request("GET", "/rooms?mode_key=" + Uri.EscapeDataString(modeKey ?? ""), null,
                json => onSuccess?.Invoke(JsonUtility.FromJson<MatchmakingRoomsResponse>(json)), onError);
        }

        /// <summary>Joins a room picked from ListRooms. Pass the same requestId when retrying.</summary>
        /// <summary>Joins a room from the room list. A private room also needs its room code.</summary>
        public void JoinRoom(string roomId, Action<MatchmakingParty> onSuccess = null, Action<string> onError = null, string requestId = null,
            string roomCode = null)
        {
            string body = JsonUtility.ToJson(new JoinRoomRequest { request_id = requestId ?? MatchmakingRequestId.New(), room_id = roomId,
                invite_code = roomCode?.Trim() ?? "" });
            this.Request("POST", "/parties/join", body, json => onSuccess?.Invoke(JsonUtility.FromJson<MatchmakingParty>(json)), onError);
        }

        public void SetReady(bool ready, Action<MatchmakingSyncResponse> onSuccess = null, Action<string> onError = null)
        {
            if (!this.TryParty(onError, out MatchmakingParty party)) return;
            this.Send("PUT", "/parties/current/ready", JsonUtility.ToJson(new PartyReadyRequest
            { party_id = party.party_id, roster_revision = party.roster_revision, ready = ready }), this.Applied(onSuccess), onError);
        }

        /// <summary>
        /// Room leader only: starts the room's match once every other member is ready and the room
        /// has enough players. Ready alone never starts a room; call this to start, automatically if the game wants.
        /// </summary>
        public void StartRoom(Action<MatchmakingSyncResponse> onSuccess = null, Action<string> onError = null)
        {
            if (!this.TryParty(onError, out MatchmakingParty party)) return;
            this.Send("POST", "/parties/current/start", this.PartyRef(party), this.Applied(onSuccess), onError);
        }

        public void LeaveParty(Action<MatchmakingSyncResponse> onSuccess = null, Action<string> onError = null)
        {
            if (!this.TryParty(onError, out MatchmakingParty party)) return;
            this.Send("POST", "/parties/current/leave", this.PartyRef(party), this.Applied(onSuccess), onError);
        }

        public void RemoveMember(string profileId, Action<MatchmakingSyncResponse> onSuccess = null, Action<string> onError = null)
        {
            if (!this.TryParty(onError, out MatchmakingParty party)) return;
            this.Send("POST", "/parties/current/remove-member", this.Target(party, profileId), this.Applied(onSuccess), onError);
        }

        public void TransferLeader(string profileId, Action<MatchmakingSyncResponse> onSuccess = null, Action<string> onError = null)
        {
            if (!this.TryParty(onError, out MatchmakingParty party)) return;
            this.Send("POST", "/parties/current/transfer-leader", this.Target(party, profileId), this.Applied(onSuccess), onError);
        }

        /// <summary>Room leader only: a private room stays listed but is joined only with its room code.</summary>
        public void SetRoomPrivate(bool isPrivate, Action<MatchmakingSyncResponse> onSuccess = null, Action<string> onError = null)
        {
            if (!this.TryParty(onError, out MatchmakingParty party)) return;
            this.Send("POST", "/parties/current/privacy", JsonUtility.ToJson(new PartyPrivacyRequest
            { party_id = party.party_id, roster_revision = party.roster_revision, @private = isPrivate }), this.Applied(onSuccess), onError);
        }

        public void RotateInviteCode(Action<string> onSuccess = null, Action<string> onError = null)
        {
            if (!this.TryParty(onError, out MatchmakingParty party)) return;
            this.Request("POST", "/parties/current/rotate-code", this.PartyRef(party), json =>
            {
                this.lastInviteCode = JsonUtility.FromJson<InviteCodeResponse>(json).invite_code;
                onSuccess?.Invoke(this.lastInviteCode);
            }, onError);
        }

        /// <summary>Loads this player's reusable personal code, creating it on first use. Share it so a leader can add you.</summary>
        public void GetPlayerCode(Action<string> onSuccess = null, Action<string> onError = null)
        {
            this.Request("GET", "/player-code", null, json =>
            {
                this.playerCode = JsonUtility.FromJson<PlayerCodeResponse>(json).player_code;
                onSuccess?.Invoke(this.playerCode);
            }, onError);
        }

        /// <summary>Replaces this player's personal code; the old code stops working at once.</summary>
        public void RotatePlayerCode(Action<string> onSuccess = null, Action<string> onError = null)
        {
            this.Request("POST", "/player-code/rotate", null, json =>
            {
                this.playerCode = JsonUtility.FromJson<PlayerCodeResponse>(json).player_code;
                onSuccess?.Invoke(this.playerCode);
            }, onError);
        }

        /// <summary>
        /// Leader only: invites the player who owns a personal code. The player joins only after
        /// calling AcceptInvite; a player who is in any party, searching or playing is refused
        /// with PLAYER_UNAVAILABLE. The invite expires after two minutes; sending it again restarts it.
        /// </summary>
        public void AddMemberByCode(string playerCode, Action<MatchmakingSyncResponse> onSuccess = null, Action<string> onError = null)
        {
            if (!this.TryParty(onError, out MatchmakingParty party)) return;
            this.Send("POST", "/parties/current/add-member", JsonUtility.ToJson(new AddMemberRequest
            { party_id = party.party_id, roster_revision = party.roster_revision, player_code = playerCode?.Trim() }), this.Applied(onSuccess), onError);
        }

        /// <summary>
        /// Joins the party that invited this player. Pending invites arrive in the sync state's
        /// invites while this player is in no party. Accepting drops the player's other invites.
        /// </summary>
        public void AcceptInvite(string partyId, Action<MatchmakingSyncResponse> onSuccess = null, Action<string> onError = null)
        {
            this.Send("POST", "/parties/invites/accept", JsonUtility.ToJson(new PartyInviteRequest { party_id = partyId }),
                this.Applied(onSuccess), onError);
        }

        /// <summary>Declines one party invite. Declining an expired invite also succeeds.</summary>
        public void DeclineInvite(string partyId, Action<MatchmakingSyncResponse> onSuccess = null, Action<string> onError = null)
        {
            this.Send("POST", "/parties/invites/decline", JsonUtility.ToJson(new PartyInviteRequest { party_id = partyId }),
                this.Applied(onSuccess), onError);
        }

        // ── Search and private matches ──────────────────────────────────────────

        /// <summary>Starts a public search for the leader's ready party.</summary>
        public void StartSearch(string gameplayRegion, string buildGroup, Action<MatchmakingSyncResponse> onSuccess = null,
            Action<string> onError = null, string requestId = null)
        {
            if (!this.TryParty(onError, out MatchmakingParty party)) return;
            this.Send("POST", "/tickets", JsonUtility.ToJson(new EnqueuePartyRequest
            {
                request_id = requestId ?? MatchmakingRequestId.New(), party_id = party.party_id,
                roster_revision = party.roster_revision, gameplay_region = gameplayRegion, build_group = buildGroup
            }), this.Applied(onSuccess), onError);
        }

        /// <summary>Solo quick play: the server creates or reuses a party of one and queues it.</summary>
        public void QuickPlay(string modeKey, string gameplayRegion, string buildGroup, Action<MatchmakingSyncResponse> onSuccess = null,
            Action<string> onError = null, string requestId = null)
        {
            this.Send("POST", "/tickets", JsonUtility.ToJson(new QuickPlayRequest
            {
                request_id = requestId ?? MatchmakingRequestId.New(), mode_key = modeKey,
                gameplay_region = gameplayRegion, build_group = buildGroup
            }), this.Applied(onSuccess), onError);
        }

        /// <summary>Cancels the current search for the whole party. Repeating it is safe.</summary>
        public void CancelSearch(Action<MatchmakingSyncResponse> onSuccess = null, Action<string> onError = null)
        {
            if (this.currentState == null || string.IsNullOrEmpty(this.currentState.ticket_id))
            {
                Fail(nameof(CancelSearch), "precondition", "No active search. Sync first.", onError);
                return;
            }
            this.Send("DELETE", "/tickets/" + this.currentState.ticket_id, null, this.Applied(onSuccess), onError);
        }

        // ── Helpers ─────────────────────────────────────────────────────────────

        private bool TryParty(Action<string> onError, out MatchmakingParty party, [CallerMemberName] string action = "")
        {
            party = this.currentState?.party;
            if (party != null && !string.IsNullOrEmpty(party.party_id)) return true;
            Fail(action, "precondition", "No current party. Sync first.", onError);
            return false;
        }

        private string PartyRef(MatchmakingParty party) =>
            JsonUtility.ToJson(new PartyRefRequest { party_id = party.party_id, roster_revision = party.roster_revision });

        private string Target(MatchmakingParty party, string profileId) =>
            JsonUtility.ToJson(new PartyTargetRequest { party_id = party.party_id, roster_revision = party.roster_revision, profile_id = profileId });

        private Action<MatchmakingSyncResponse> Applied(Action<MatchmakingSyncResponse> onSuccess) => state =>
        {
            this.ApplyState(state);
            onSuccess?.Invoke(this.currentState);
        };

        private void ApplyState(MatchmakingSyncResponse state)
        {
            if (state.unchanged && this.hasState)
            {
                this.currentState.poll_after_ms = state.poll_after_ms;
                return;
            }
            this.currentState = state;
            this.hasState = true;
            this.RebuildMembers();
            this.OnStateChanged?.Invoke(state);
        }

        /// <summary>
        /// Leaves the current match on purpose and frees this player's seat. When the mode's
        /// leave_match_leaves_party is on, the server also takes the player out of their party; otherwise
        /// they stay in it until the party returns to forming. Then sync refreshes the state.
        /// </summary>
        public void LeaveMatch(Action<MatchActionLogResponse> onSuccess = null, Action<string> onError = null)
        {
            string matchId = this.currentState?.match_id;
            if (string.IsNullOrEmpty(matchId))
            {
                Fail(nameof(LeaveMatch), "precondition", "No current match. Sync first.", onError);
                return;
            }
            // JsonUtility emits empty strings for unset fields, and the server cannot parse "" as a request ID.
            var leave = new MatchActionRequest { command = "leave", match_id = matchId, request_id = MatchmakingRequestId.New() };
            this.SubmitAction(leave, log =>
            {
                this.Sync();
                onSuccess?.Invoke(log);
            }, onError);
        }

        /// <summary>
        /// Votes to finish the current match. The match completes once every player still in it has
        /// voted; until then the response lists the seats that confirmed (finish_seats). A finish vote
        /// must carry the log's next sequence number, so this polls first and votes with it.
        /// </summary>
        public void FinishMatch(Action<MatchActionLogResponse> onSuccess = null, Action<string> onError = null)
        {
            string matchId = this.currentState?.match_id;
            if (string.IsNullOrEmpty(matchId))
            {
                Fail(nameof(FinishMatch), "precondition", "No current match. Sync first.", onError);
                return;
            }
            // JsonUtility emits empty strings for unset fields, and the server cannot parse "" as a request ID.
            var poll = new MatchActionRequest { command = "poll", match_id = matchId, after = this.lastSeq, request_id = MatchmakingRequestId.New() };
            this.SubmitAction(poll, page =>
            {
                var finish = new MatchActionRequest { command = "finish", match_id = matchId, seq = page.next_seq, request_id = MatchmakingRequestId.New() };
                this.SubmitAction(finish, log =>
                {
                    this.Sync();
                    onSuccess?.Invoke(log);
                }, onError);
            }, onError);
        }

        /// <summary>
        /// Polls, appends to or votes to finish the match action log. Reuse this request and its
        /// UUIDv7 on retry. Only send data every player may see.
        /// </summary>
        public void SubmitAction(MatchActionRequest request, Action<MatchActionLogResponse> onSuccess, Action<string> onError = null)
        {
            int generation = this.sessionGeneration;
            this.Request("POST", "/matches/actions", JsonUtility.ToJson(request), json =>
            {
                if (generation == this.sessionGeneration)
                    onSuccess?.Invoke(JsonUtility.FromJson<MatchActionLogResponse>(json));
            }, onError);
        }

        private void PollActions(string matchId)
        {
            if (this.actionMatch != matchId)
            {
                this.actionMatch = matchId;
                this.lastSeq = 0;
                this.knownLeftSeats = 0;
                this.lastMatchLog = null;
            }
            int token = this.BeginInFlight();
            // JsonUtility emits empty strings for unset fields. A valid ID keeps poll requests portable.
            var poll = new MatchActionRequest { command = "poll", match_id = matchId, after = this.lastSeq,
                request_id = MatchmakingRequestId.New() };
            this.SubmitAction(poll, page =>
            {
                this.keepAlive.MarkReply();
                if (token != this.inFlightToken) return;
                this.syncInFlight = false;
                this.failedPolls = 0;
                if (this.currentState?.match_id != matchId) return;
                this.lastMatchLog = page;
                this.OnMatchActions?.Invoke(page);
                if (page.actions != null && page.actions.Length > 0)
                    this.lastSeq = page.actions[page.actions.Length - 1].seq;
                // A player who leaves the match also leaves their party: sync once so the roster updates.
                int left = page.left_seats?.Length ?? 0;
                bool someoneLeft = left != this.knownLeftSeats;
                this.knownLeftSeats = left;
                if (page.has_more) this.PollActions(matchId);
                else if (page.state != "in_progress" || someoneLeft) this.Sync();
            }, error =>
            {
                if (token != this.inFlightToken) return;
                this.syncInFlight = false;
                this.failedPolls++;
                if (error != null && error.Contains("MATCH_ACTION_LOG_NOT_FOUND")) this.Sync();
            });
        }

        private void Send(string method, string path, string body, Action<MatchmakingSyncResponse> onSuccess, Action<string> onError,
            [CallerMemberName] string action = "")
        {
            this.Request(method, path, body, json => onSuccess?.Invoke(JsonUtility.FromJson<MatchmakingSyncResponse>(json)), onError, action);
        }

        internal void Request(string method, string path, string body, Action<string> onSuccess, Action<string> onError,
            [CallerMemberName] string action = "")
        {
            if (SaiServer.Instance == null || !SaiServer.Instance.IsAuthenticated)
            {
                Fail(action, "auth", "Not authenticated! Please login first.", onError);
                return;
            }
            Action<string> fail = error =>
            {
                this.OnRequestFailure?.Invoke(error);
                Fail(action, $"network {method} {path}", error, onError);
                // The player already has an active match: load it so the game can rejoin.
                // The roster changed since the last sync (someone joined, left or was removed):
                // load the new party so the next command carries the current roster revision.
                if (path != "/sync" && error != null &&
                    (error.Contains("\"MATCH_ALREADY_ASSIGNED\"") || error.Contains("\"PARTY_ROSTER_CHANGED\""))) this.Sync();
            };
            Action<string> ok = json =>
            {
                try
                {
                    if (SaiServer.Instance != null && SaiServer.Instance.ShowCallbackLog)
                        Debug.Log($"<color=#66CCFF>[Matchmaking] {action}</color> → <b><color=#00FF88>onSuccess</color></b> callback | Matchmaking.cs › {action} | {method} {path}");
                    onSuccess?.Invoke(json);
                }
                catch (Exception e)
                {
                    string parseError = $"Parse matchmaking response error: {e.Message}";
                    this.OnRequestFailure?.Invoke(parseError);
                    Fail(action, "parse", parseError, onError);
                }
            };
            string endpoint = BasePath + path;
            IEnumerator call;
            switch (method)
            {
                case "GET": call = SaiServer.Instance.GetRequest(endpoint, ok, fail); break;
                case "PUT": call = SaiServer.Instance.PutRequest(endpoint, body, ok, fail); break;
                case "DELETE": call = SaiServer.Instance.DeleteRequest(endpoint, ok, fail); break;
                default: call = SaiServer.Instance.PostRequest(endpoint, body ?? "", ok, fail); break;
            }
            StartCoroutine(call);
        }

        private void RebuildMembers()
        {
            this.members.Clear();
            MatchmakingParty party = this.currentState?.party;
            if (party?.members == null) return;
            foreach (MatchmakingPartyMember member in party.members)
            {
                if (member == null) continue;
                bool leader = member.profile_id == party.leader_profile_id;
                MatchmakingMemberStatus row = new MatchmakingMemberStatus
                {
                    role = leader ? MatchmakingMemberStatus.RoleLeader : MatchmakingMemberStatus.RoleMember,
                    status = member.ready ? MatchmakingMemberStatus.StatusReady : MatchmakingMemberStatus.StatusNotReady,
                    profile_id = member.profile_id,
                };
                if (leader) this.members.Insert(0, row);
                else this.members.Add(row);
            }
        }

        private void SetSyncStatus(string status, bool? succeeded)
        {
            this.syncStatus = status;
            this.syncSucceeded = succeeded;
        }

        internal static void Fail(string action, string reason, string error, Action<string> onError)
        {
            if (SaiServer.Instance != null && SaiServer.Instance.ShowCallbackLog)
                Debug.LogWarning($"<color=#66CCFF>[Matchmaking] {action}</color> → <b><color=#FF4444>onError</color></b> callback ({reason}) | Matchmaking.cs › {action} | {error}");
            onError?.Invoke(error);
        }

        private static void LogInfo(string action, string message)
        {
            if (SaiServer.Instance != null && SaiServer.Instance.ShowCallbackLog)
                Debug.Log($"<color=#66CCFF>[Matchmaking] {action}</color> | Matchmaking.cs › {action} | {message}");
        }

        private static string Escape(string value) => value.Replace("\\", "\\\\").Replace("\"", "\\\"");
    }
}
