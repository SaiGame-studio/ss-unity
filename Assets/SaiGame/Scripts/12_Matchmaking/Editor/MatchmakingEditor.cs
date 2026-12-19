using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace SaiGame.Services
{
    [CustomEditor(typeof(Matchmaking))]
    public class MatchmakingEditor : Editor
    {
        private const string StudioMatchmakingUrl = "https://server.saigame.studio/games/{0}?tab=matchmaking";
        private const string GuideUrl = "https://server.saigame.studio/tutorials/guides/matchmaking-modes";

        private static readonly Color SyncColor = new Color(0.4f, 0.8f, 1f);
        private static readonly Color SyncOnceColor = new Color(0.5f, 0.7f, 1f);
        private static readonly Color CreateColor = new Color(0.4f, 1f, 0.6f);
        private static readonly Color JoinColor = new Color(0.4f, 0.9f, 0.6f);
        private static readonly Color ReadyColor = new Color(0.4f, 1f, 0.6f);
        private static readonly Color NotReadyColor = new Color(1f, 0.82f, 0.2f);
        private static readonly Color StopColor = new Color(1f, 0.45f, 0.45f);
        private static readonly Color SearchColor = new Color(1f, 0.85f, 0.2f);

        private Matchmaking matchmaking;
        private string modeKey = "";
        private string inviteCode = "";
        // Room codes typed next to private rooms in the room list, by room ID.
        private readonly Dictionary<string, string> roomCodes = new Dictionary<string, string>();
        private string memberCode = "";
        private string actionStatus = "No action yet";
        private bool? actionSucceeded;
        private string gameplayRegion = "";
        private string buildGroup = "";
        private int styleTab;
        // matching_style of each enabled mode, from GET /modes; drives the Pooling/Room tab.
        private readonly Dictionary<string, string> modeStyles = new Dictionary<string, string>();
        private MatchmakingMode[] modes;
        private string modesStatus = "Not loaded";
        private MatchmakingRoom[] rooms;
        private string roomsStatus = "Not loaded";

        private static readonly string[] StyleTabs = { "Pooling", "Room" };

        private void OnEnable()
        {
            this.matchmaking = (Matchmaking)target;
        }

        public override bool RequiresConstantRepaint() => Application.isPlaying;

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EditorGUILayout.PropertyField(serializedObject.FindProperty("autoSyncOnGamerProgressLoaded"), new GUIContent("auto sync", "Start sync once GamerProgress is loaded."));
            serializedObject.ApplyModifiedProperties();

            this.DrawSetupGuide();

            MatchmakingSyncResponse state = this.matchmaking.CurrentState;
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("current state", EditorStyles.boldLabel);
            this.DrawLoginStatus();
            this.DrawGamerProgressStatus();
            this.DrawSyncStatus();
            this.DrawActionStatus();
            EditorGUILayout.LabelField("state", OrDash(state?.state));
            EditorGUILayout.LabelField("party", OrDash(state?.party?.party_id));
            this.DrawMembers();
            EditorGUILayout.LabelField("ticket", string.IsNullOrEmpty(state?.ticket_id) ? "-" : state.ticket_id);
            EditorGUILayout.LabelField("match", OrDash(state?.match_id));
            bool hasMatch = !string.IsNullOrEmpty(state?.match_id);
            // Seat, team and the three match buttons always show on one indented line under the match id,
            // then the player count. Start Match works for the room leader before the match exists;
            // Finish Match and Leave Match need a match.
            bool canStartRoom = this.styleTab == 1 && this.IsSelfLeader() && !hasMatch;
            EditorGUI.indentLevel++;
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField($"seat {OrDash(hasMatch ? state.seat : null)}, team {OrDash(hasMatch ? state.team : null)}");
            using (new EditorGUI.DisabledScope(!Application.isPlaying))
            {
                using (new EditorGUI.DisabledScope(!canStartRoom))
                    if (MiniColorButton("Start Match", ReadyColor))
                        this.matchmaking.StartRoom(this.Done<MatchmakingSyncResponse>("Start match", true), this.Failed("Start match"));
                using (new EditorGUI.DisabledScope(!hasMatch))
                {
                    if (MiniColorButton("Finish Match", ReadyColor))
                        this.matchmaking.FinishMatch(log => this.SetAction(FinishText(log), true), this.Failed("Finish match"));
                    if (MiniColorButton("Leave Match", StopColor))
                        this.matchmaking.LeaveMatch(this.Done<MatchActionLogResponse>("Leave match"), this.Failed("Leave match"));
                }
            }
            EditorGUILayout.EndHorizontal();
            MatchActionLogResponse log = this.matchmaking.LastMatchLog;
            EditorGUILayout.LabelField(hasMatch && log != null && log.match_id == state.match_id ? MatchSizeText(log) : "players -, teams -");
            EditorGUI.indentLevel--;
            this.DrawInviteCode();
            this.DrawPlayerCode();
            this.DrawPendingInvites();

            // Buttons stay visible; they call the server, so they only work in Play mode.
            bool canCall = Application.isPlaying;

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("sync", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(!canCall))
            {
                EditorGUILayout.BeginHorizontal();
                bool syncing = this.matchmaking.IsSyncing;
                if (ColorButton(syncing ? "Stop Sync" : "Auto Sync", syncing ? StopColor : SyncColor))
                {
                    if (syncing) this.matchmaking.StopSync();
                    else this.matchmaking.StartSync();
                }
                if (ColorButton("Sync Once", SyncOnceColor)) this.matchmaking.Sync();
                if (ColorButton("Load Modes", SyncOnceColor, this.CanLoadModes)) this.LoadModes();
                EditorGUILayout.EndHorizontal();
            }

            EditorGUILayout.Space();
            this.DrawModes();

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("matching style", EditorStyles.boldLabel);
            // A party belongs to one mode: while in a party, its mode key comes from the server and cannot be edited.
            string partyModeKey = this.matchmaking.CurrentState?.party?.mode_key;
            if (this.HasParty && !string.IsNullOrEmpty(partyModeKey))
            {
                this.modeKey = partyModeKey;
                using (new EditorGUI.DisabledScope(true))
                    EditorGUILayout.TextField("mode key", this.modeKey);
            }
            else
            {
                this.modeKey = EditorGUILayout.TextField("mode key", this.modeKey);
            }
            // The tab follows the mode's matching style when it is known; otherwise it can be picked by hand.
            // Sync sends the party's mode, so its style is known without Load Modes.
            MatchmakingMode syncedMode = this.matchmaking.CurrentState?.mode;
            string style = null;
            bool styleKnown = this.HasParty && syncedMode != null && syncedMode.mode_key == this.modeKey
                && !string.IsNullOrEmpty(syncedMode.matching_style);
            if (styleKnown) style = syncedMode.matching_style;
            else styleKnown = this.modeStyles.TryGetValue(this.modeKey ?? "", out style);
            if (styleKnown) this.styleTab = style == "room" ? 1 : 0;
            EditorGUILayout.LabelField("mode style", styleKnown
                ? StyleTabs[this.styleTab]
                : (this.HasModeKey ? $"Unknown ({this.modesStatus})" : "-"), EditorStyles.boldLabel);
            if (!this.HasModeKey)
                EditorGUILayout.LabelField("Enter a mode key to create a party or room.", EditorStyles.miniLabel);
            using (new EditorGUI.DisabledScope(styleKnown))
                this.styleTab = GUILayout.Toolbar(this.styleTab, StyleTabs);
            if (!styleKnown && this.HasModeKey)
                EditorGUILayout.LabelField("Pick the tab by hand, or Load Modes.", EditorStyles.miniLabel);
            if (this.styleTab == 0) this.DrawPooling(canCall);
            else this.DrawRoom(canCall);
        }

        /// <summary>Pooling: a party (alone, or friends who joined by invite code) joins the pool and the server pairs it.</summary>
        private void DrawPooling(bool canCall)
        {
            EditorGUILayout.LabelField("Players or parties wait in a pool; the server pairs them and keeps each party on one team.", EditorStyles.miniLabel);
            // The server only queues a region and build group the mode lists; start from its first ones.
            MatchmakingMode poolMode = this.FindMode();
            if (string.IsNullOrEmpty(this.gameplayRegion) && poolMode?.regions != null && poolMode.regions.Length > 0)
                this.gameplayRegion = poolMode.regions[0];
            if (string.IsNullOrEmpty(this.buildGroup) && poolMode?.build_groups != null && poolMode.build_groups.Length > 0)
                this.buildGroup = poolMode.build_groups[0];
            this.gameplayRegion = EditorGUILayout.TextField("gameplay region", this.gameplayRegion);
            this.buildGroup = EditorGUILayout.TextField("build group", this.buildGroup);
            using (new EditorGUI.DisabledScope(!canCall))
            {
                EditorGUILayout.Space(2);
                EditorGUILayout.LabelField("find match as party", EditorStyles.boldLabel);
                EditorGUILayout.LabelField("allowed party size", this.PartySizeText());
                EditorGUILayout.BeginHorizontal();
                if (ColorButton("Create Party", CreateColor, this.HasModeKey)) this.matchmaking.CreateParty(this.modeKey, this.Done<CreatePartyResponse>("Create party", true), this.Failed("Create party"));
                if (ColorButton("Leave Party", StopColor, this.HasParty)) this.matchmaking.LeaveParty(this.Done<MatchmakingSyncResponse>("Leave party"), this.Failed("Leave party"));
                EditorGUILayout.EndHorizontal();
            }
            // Friends join the leader's party with its invite code when the mode allows parties larger than 1.
            // Rotating the code is the Rotate button on the invite code row.
            EditorGUILayout.BeginHorizontal();
            this.inviteCode = EditorGUILayout.TextField("party code", this.inviteCode);
            using (new EditorGUI.DisabledScope(!canCall))
            {
                if (ColorButton("Join Party", JoinColor, !string.IsNullOrWhiteSpace(this.inviteCode), GUILayout.Width(90))) this.matchmaking.JoinParty(this.inviteCode, this.Done<MatchmakingParty>("Join party", true), this.Failed("Join party"));
            }
            EditorGUILayout.EndHorizontal();
            this.DrawAddMemberByCode(canCall);
            using (new EditorGUI.DisabledScope(!canCall))
            {
                // Ready and Unready are on the local player's member line.
                EditorGUILayout.Space(4);
                EditorGUI.DrawRect(EditorGUILayout.GetControlRect(false, 1), new Color(0.5f, 0.5f, 0.5f, 0.5f));
                EditorGUILayout.Space(4);
                EditorGUILayout.BeginHorizontal();
                if (ColorButton("Queue in Pool", SearchColor, this.HasParty)) this.matchmaking.StartSearch(this.gameplayRegion, this.buildGroup, this.Done<MatchmakingSyncResponse>("Queue in pool"), this.Failed("Queue in pool"));
                if (ColorButton("Leave Pool", StopColor, this.HasTicket)) this.matchmaking.CancelSearch(this.Done<MatchmakingSyncResponse>("Leave pool"), this.Failed("Leave pool"));
                EditorGUILayout.EndHorizontal();
            }
        }

        /// <summary>Room: players open or join rooms; the leader starts the match once every other member is ready. No search.</summary>
        private void DrawRoom(bool canCall)
        {
            EditorGUILayout.LabelField("Players join a room; the leader starts it once every other member is ready.", EditorStyles.miniLabel);
            using (new EditorGUI.DisabledScope(!canCall))
            {
                EditorGUILayout.Space(2);
                EditorGUILayout.LabelField("open or find a room", EditorStyles.boldLabel);
                EditorGUILayout.BeginHorizontal();
                if (ColorButton("Create Room", CreateColor, this.HasModeKey)) this.matchmaking.CreateParty(this.modeKey, this.Done<CreatePartyResponse>("Create party", true), this.Failed("Create party"));
                if (ColorButton("List Rooms", SyncOnceColor, this.HasModeKey)) this.LoadRooms();
                EditorGUILayout.EndHorizontal();
            }
            this.DrawAddMemberByCode(canCall);
            // Room codes are typed next to private rooms in the room list.
            this.DrawRoomList(canCall);
        }

        /// <summary>The leader invites a player with that player's personal code, even one kicked before; the player joins after accepting.</summary>
        private void DrawAddMemberByCode(bool canCall)
        {
            EditorGUILayout.BeginHorizontal();
            this.memberCode = EditorGUILayout.TextField("member player code", this.memberCode);
            using (new EditorGUI.DisabledScope(!canCall))
            {
                if (ColorButton("Add Member", JoinColor, this.HasParty && !string.IsNullOrWhiteSpace(this.memberCode), GUILayout.Width(90)))
                    this.matchmaking.AddMemberByCode(this.memberCode, this.Done<MatchmakingSyncResponse>("Add member"), this.Failed("Add member"));
            }
            EditorGUILayout.EndHorizontal();
        }

        private void DrawRoomList(bool canCall)
        {
            if (this.rooms == null || this.rooms.Length == 0)
            {
                EditorGUILayout.LabelField("open rooms", this.roomsStatus);
                return;
            }
            EditorGUILayout.LabelField("open rooms", this.roomsStatus);
            EditorGUI.indentLevel++;
            foreach (MatchmakingRoom room in this.rooms)
            {
                EditorGUILayout.BeginHorizontal();
                string players = $"{room.players}/{room.max_players} players";
                if (room.state == "assigned") players += ", in match";
                if (room.@private) players += ", private";
                EditorGUILayout.LabelField($"{room.room_id}", players);
                // A private room is joined from the list with its room code, typed on its own line.
                string code = null;
                if (room.@private)
                {
                    this.roomCodes.TryGetValue(room.room_id, out code);
                    code = EditorGUILayout.TextField(code ?? "", GUILayout.Width(90));
                    this.roomCodes[room.room_id] = code;
                }
                using (new EditorGUI.DisabledScope(!canCall || (room.@private && string.IsNullOrWhiteSpace(code))))
                {
                    if (GUILayout.Button("Join", EditorStyles.miniButton, GUILayout.Width(60)))
                        this.matchmaking.JoinRoom(room.room_id, this.Done<MatchmakingParty>("Join room", true), this.Failed("Join room"),
                            roomCode: code);
                }
                EditorGUILayout.EndHorizontal();
            }
            EditorGUI.indentLevel--;
        }

        private void LoadRooms()
        {
            this.roomsStatus = "Loading...";
            this.matchmaking.ListRooms(this.modeKey, response =>
            {
                this.rooms = response?.rooms;
                int count = this.rooms?.Length ?? 0;
                this.roomsStatus = count == 0 ? $"No open rooms ({DateTime.Now:HH:mm:ss})" : $"{count} open ({DateTime.Now:HH:mm:ss})";
                this.Repaint();
            }, error =>
            {
                this.rooms = null;
                this.roomsStatus = $"Failed: {error}";
                this.Repaint();
            });
        }

        private static readonly Color SyncOkTextColor = new Color(0.4f, 1f, 0.6f);
        private static readonly Color SyncFailedTextColor = new Color(1f, 0.45f, 0.45f);

        /// <summary>Every matchmaking call needs a logged-in player.</summary>
        private void DrawLoginStatus()
        {
            SaiServer server = this.matchmaking.GetComponentInParent<SaiServer>();
            SaiAuth saiAuth = server != null
                ? (server.SaiAuth != null ? server.SaiAuth : server.GetComponentInChildren<SaiAuth>(true))
                : null;
            bool ready = Application.isPlaying && server != null && server.IsAuthenticated;
            DrawCondition("login", ready ? "Logged in" : "Not logged in", ready, saiAuth, "Show SaiAuth");
        }

        /// <summary>SaiServer blocks player calls until GamerProgress is loaded.</summary>
        private void DrawGamerProgressStatus()
        {
            SaiServer server = this.matchmaking.GetComponentInParent<SaiServer>();
            GamerProgress gamerProgress = server != null
                ? (server.GamerProgress != null ? server.GamerProgress : server.GetComponentInChildren<GamerProgress>(true))
                : null;
            bool ready = Application.isPlaying && gamerProgress != null && gamerProgress.IsDataLoaded;
            DrawCondition("gamer progress", ready ? "Ready" : "Not ready", ready, gamerProgress, "Show GamerProgress");
        }

        /// <summary>A green or red condition row; when it is not met, a small button selects the component that fixes it.</summary>
        private static void DrawCondition(string label, string value, bool ready, Component component, string buttonLabel)
        {
            GUIStyle style = new GUIStyle(EditorStyles.label);
            style.normal.textColor = ready ? SyncOkTextColor : SyncFailedTextColor;
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(label, value, style);
            if (!ready)
            {
                using (new EditorGUI.DisabledScope(component == null))
                {
                    if (GUILayout.Button(buttonLabel, EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
                        ShowComponent(component);
                }
            }
            EditorGUILayout.EndHorizontal();
        }

        /// <summary>Always shown, whatever the result, so a sync never looks like it did nothing.</summary>
        private void DrawSyncStatus()
        {
            string status = Application.isPlaying ? this.matchmaking.SyncStatus : "Not synced (enter Play mode and log in)";
            GUIStyle style = new GUIStyle(EditorStyles.label) { wordWrap = true };
            bool? succeeded = Application.isPlaying ? this.matchmaking.SyncSucceeded : null;
            if (succeeded == true) style.normal.textColor = SyncOkTextColor;
            else if (succeeded == false) style.normal.textColor = SyncFailedTextColor;
            // The row shows how long ago the server last answered; red once a seat would be lost.
            float seconds = Application.isPlaying ? this.matchmaking.SecondsSinceLastSync : -1f;
            GUIStyle agoStyle = new GUIStyle(EditorStyles.label);
            if (seconds >= 0f) agoStyle.normal.textColor = seconds < SeatConnectionTimeoutSeconds ? SyncOkTextColor : SyncFailedTextColor;
            EditorGUILayout.LabelField("sync status", seconds < 0f ? "-" : $"{Mathf.FloorToInt(seconds)} seconds ago", agoStyle);
            // Selectable so part of the text can be copied; wraps long errors.
            EditorGUILayout.SelectableLabel(status, style, GUILayout.Height(style.CalcHeight(new GUIContent(status), EditorGUIUtility.currentViewWidth - 40)));
        }

        // The server marks a seated player disconnected after this long without a request.
        private const float SeatConnectionTimeoutSeconds = 30f;

        /// <summary>The result of the last button pressed, so a refused call (for example a wrong region) is visible here.</summary>
        private void DrawActionStatus()
        {
            GUIStyle style = new GUIStyle(EditorStyles.label) { wordWrap = true };
            if (this.actionSucceeded == true) style.normal.textColor = SyncOkTextColor;
            else if (this.actionSucceeded == false) style.normal.textColor = SyncFailedTextColor;
            // Label and result on one row, like the other fields; the result wraps and stays selectable.
            float valueWidth = Mathf.Max(60f, EditorGUIUtility.currentViewWidth - EditorGUIUtility.labelWidth - 40f);
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.PrefixLabel("last action");
            EditorGUILayout.SelectableLabel(this.actionStatus, style,
                GUILayout.Height(style.CalcHeight(new GUIContent(this.actionStatus), valueWidth)));
            EditorGUILayout.EndHorizontal();
        }

        /// <summary>Success callback of a button: records the result and optionally syncs.</summary>
        private Action<T> Done<T>(string action, bool syncAfter = false) => _ =>
        {
            this.SetAction($"{action}: OK ({DateTime.Now:HH:mm:ss})", true);
            if (syncAfter) this.matchmaking.Sync();
        };

        /// <summary>Error callback of a button: records the server's or the SDK's reason.</summary>
        private Action<string> Failed(string action) => error =>
            this.SetAction($"{action} failed ({DateTime.Now:HH:mm:ss}): {error}", false);

        /// <summary>The finish vote result: completed, or which seats have confirmed so far.</summary>
        /// <summary>Players still seated out of the seats the match can hold, and the match's teams.</summary>
        private static string MatchSizeText(MatchActionLogResponse log)
        {
            int seated = log.player_count - (log.left_seats?.Length ?? 0);
            int capacity = Mathf.Max(log.seat_capacity, log.player_count);
            string teams = log.team_setup == "neutral" ? "no teams" : log.team_setup == "coop" ? "1 team (coop)" : $"{log.team_count} teams";
            return $"players {seated}/{capacity}, {teams}";
        }

        private static string FinishText(MatchActionLogResponse log)
        {
            string time = DateTime.Now.ToString("HH:mm:ss");
            if (log != null && log.state != "in_progress") return $"Finish match: OK, match {log.state} ({time})";
            string seats = log?.finish_seats != null && log.finish_seats.Length > 0 ? string.Join(", ", log.finish_seats) : "-";
            return $"Finish match: voted, waiting for the other players (confirmed seats: {seats}) ({time})";
        }

        private void SetAction(string status, bool succeeded)
        {
            this.actionStatus = status;
            this.actionSucceeded = succeeded;
            this.Repaint();
        }

        /// <summary>Selects the component's object and collapses every other component there, so only this one is open.</summary>
        private static void ShowComponent(Component component)
        {
            foreach (Component other in component.GetComponents<Component>())
            {
                if (other != null)
                    UnityEditorInternal.InternalEditorUtility.SetIsInspectorExpanded(other, other == component);
            }
            Selection.activeObject = component.gameObject;
            EditorGUIUtility.PingObject(component.gameObject);
            ActiveEditorTracker.sharedTracker.ForceRebuild();
        }

        private const float RoleColumnWidth = 60f;
        private const float StatusColumnWidth = 70f;

        /// <summary>Draws Matchmaking.Members: one row per member as role, status, then profile id.</summary>
        /// <summary>True when the local player is the leader of the current party or room.</summary>
        private bool IsSelfLeader()
        {
            IReadOnlyList<MatchmakingMemberStatus> members = this.matchmaking.Members;
            SaiServer server = this.matchmaking.GetComponentInParent<SaiServer>();
            string selfId = server != null && server.GamerProgress != null ? server.GamerProgress.CurrentProgress?.id : null;
            if (members == null || string.IsNullOrEmpty(selfId)) return false;
            for (int i = 0; i < members.Count; i++)
                if (members[i].profile_id == selfId) return members[i].IsLeader;
            return false;
        }

        private void DrawMembers()
        {
            IReadOnlyList<MatchmakingMemberStatus> members = this.matchmaking.Members;
            int total = members?.Count ?? 0;
            int readyCount = 0;
            for (int i = 0; i < total; i++)
                if (members[i].IsReady) readyCount++;
            EditorGUILayout.LabelField("ready", $"{readyCount}/{total}");
            EditorGUILayout.LabelField("members", total.ToString());
            if (total > 0) this.DrawMemberRows(members);
        }

        /// <summary>Two lines per member: role, status and id, then the leader's actions on that member.</summary>
        private void DrawMemberRows(IReadOnlyList<MatchmakingMemberStatus> members)
        {
            int total = members.Count;

            SaiServer server = this.matchmaking.GetComponentInParent<SaiServer>();
            string selfId = server != null && server.GamerProgress != null ? server.GamerProgress.CurrentProgress?.id : null;
            GUIStyle readyStyle = new GUIStyle(EditorStyles.label);
            readyStyle.normal.textColor = SyncOkTextColor;
            GUIStyle notReadyStyle = new GUIStyle(EditorStyles.label);
            notReadyStyle.normal.textColor = SyncFailedTextColor;

            EditorGUI.indentLevel++;
            for (int i = 0; i < total; i++)
            {
                MatchmakingMemberStatus member = members[i];
                bool isSelf = !string.IsNullOrEmpty(selfId) && member.profile_id == selfId;
                string id = member.profile_id;
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.LabelField(member.IsLeader ? "Leader" : "Member", GUILayout.Width(RoleColumnWidth + EditorGUI.indentLevel * 15f));
                EditorGUILayout.LabelField(member.IsReady ? "Ready" : "Not ready", member.IsReady ? readyStyle : notReadyStyle,
                    GUILayout.Width(StatusColumnWidth));
                EditorGUILayout.SelectableLabel(id, GUILayout.Height(EditorGUIUtility.singleLineHeight));
                EditorGUILayout.EndHorizontal();

                // Line 2: "You" on the local player's line, then Kick and Transfer Leader on every line.
                // They stay enabled for any caller and target so the server's leader and self checks can be tested.
                EditorGUILayout.BeginHorizontal();
                GUILayout.Space((EditorGUI.indentLevel + 1) * 15f);
                if (isSelf)
                    GUILayout.Label("You", EditorStyles.boldLabel, GUILayout.ExpandWidth(false));
                string target = member.profile_id;
                if (MiniColorButton("Kick", StopColor))
                    this.matchmaking.RemoveMember(target, this.Done<MatchmakingSyncResponse>("Kick", true), this.Failed("Kick"));
                if (MiniColorButton("Transfer Leader", NotReadyColor))
                    this.matchmaking.TransferLeader(target, this.Done<MatchmakingSyncResponse>("Transfer leader", true), this.Failed("Transfer leader"));
                if (isSelf)
                {
                    // A small vertical separator, then the local player's own readiness.
                    GUILayout.Space(4);
                    Rect line = GUILayoutUtility.GetRect(1, EditorGUIUtility.singleLineHeight, GUILayout.Width(1));
                    EditorGUI.DrawRect(line, new Color(0.5f, 0.5f, 0.5f, 0.5f));
                    GUILayout.Space(4);
                    using (new EditorGUI.DisabledScope(!Application.isPlaying))
                    {
                        if (MiniColorButton("Ready", ReadyColor)) this.matchmaking.SetReady(true, this.Done<MatchmakingSyncResponse>("Ready"), this.Failed("Ready"));
                        if (MiniColorButton("Unready", NotReadyColor)) this.matchmaking.SetReady(false, this.Done<MatchmakingSyncResponse>("Unready"), this.Failed("Unready"));
                        // In the Pooling tab, the same Leave Party as above the party code sits with the player's own actions.
                        if (this.styleTab == 0 && MiniColorButton("Leave Party", StopColor))
                            this.matchmaking.LeaveParty(this.Done<MatchmakingSyncResponse>("Leave party"), this.Failed("Leave party"));
                        // In the Room tab, leaving the room sits with the player's own actions.
                        if (this.styleTab == 1 && MiniColorButton("Leave Room", StopColor))
                            this.matchmaking.LeaveParty(this.Done<MatchmakingSyncResponse>("Leave room"), this.Failed("Leave room"));
                        // The room leader switches the room between public and private (code only).
                        bool isPrivate = this.matchmaking.CurrentState?.party?.@private ?? false;
                        if (this.styleTab == 1 && member.IsLeader && MiniColorButton(isPrivate ? "Make Public" : "Make Private", JoinColor))
                            this.matchmaking.SetRoomPrivate(!isPrivate, this.Done<MatchmakingSyncResponse>(isPrivate ? "Make room public" : "Make room private", true),
                                this.Failed(isPrivate ? "Make room public" : "Make room private"));
                    }
                }
                GUILayout.FlexibleSpace();
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.Space(2);
            }
            EditorGUI.indentLevel--;
        }

        /// <summary>GET /modes needs a logged-in player with GamerProgress loaded.</summary>
        private bool CanLoadModes
        {
            get
            {
                SaiServer server = this.matchmaking.GetComponentInParent<SaiServer>();
                return Application.isPlaying && server != null && server.IsAuthenticated
                    && server.GamerProgress != null && server.GamerProgress.IsDataLoaded;
            }
        }

        /// <summary>Enabled modes, fetched only when Load Modes is clicked. Use copies a mode key into the field.</summary>
        private void DrawModes()
        {
            // Load Modes sits on the sync row above.
            EditorGUILayout.LabelField("modes", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("status", this.modesStatus);
            if (this.modes == null || this.modes.Length == 0) return;

            bool locked = this.HasParty;
            EditorGUI.indentLevel++;
            foreach (MatchmakingMode mode in this.modes)
            {
                if (mode == null || string.IsNullOrEmpty(mode.mode_key)) continue;
                string style = mode.matching_style == "room" ? StyleTabs[1] : StyleTabs[0];
                string name = string.IsNullOrEmpty(mode.mode_name) ? mode.mode_key : $"{mode.mode_name} ({mode.mode_key})";
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.LabelField(name, $"{style} · {mode.player_count} players");
                // A party is tied to its mode, so the key cannot change while in one.
                using (new EditorGUI.DisabledScope(locked || mode.mode_key == this.modeKey))
                {
                    if (GUILayout.Button("Use", EditorStyles.miniButton, GUILayout.Width(50)))
                    {
                        this.modeKey = mode.mode_key;
                        GUI.FocusControl(null);
                    }
                }
                EditorGUILayout.EndHorizontal();
            }
            EditorGUI.indentLevel--;
        }

        private void LoadModes()
        {
            this.modesStatus = "Loading...";
            this.matchmaking.GetModes(response =>
            {
                this.modes = response?.modes;
                this.modeStyles.Clear();
                if (this.modes != null)
                    foreach (MatchmakingMode mode in this.modes)
                        if (mode != null && !string.IsNullOrEmpty(mode.mode_key)) this.modeStyles[mode.mode_key] = mode.matching_style;
                this.modesStatus = $"{this.modeStyles.Count} enabled modes ({DateTime.Now:HH:mm:ss})";
                this.Repaint();
            }, error =>
            {
                this.modesStatus = $"Failed: {error}";
                this.Repaint();
            });
        }

        /// <summary>The mode for the mode key: from sync while in its party, otherwise from Load Modes.</summary>
        private MatchmakingMode FindMode()
        {
            MatchmakingMode synced = this.matchmaking.CurrentState?.mode;
            if (synced != null && synced.mode_key == this.modeKey) return synced;
            if (this.modes == null) return null;
            foreach (MatchmakingMode mode in this.modes)
                if (mode != null && mode.mode_key == this.modeKey) return mode;
            return null;
        }

        /// <summary>The roster size Queue in Pool accepts (min_party_size to max_party_size of the mode).</summary>
        private string PartySizeText()
        {
            if (!this.HasModeKey) return "-";
            MatchmakingMode mode = this.FindMode();
            if (mode == null) return $"Unknown ({this.modesStatus})";
            string range = mode.min_party_size == mode.max_party_size
                ? $"{mode.max_party_size}"
                : $"{mode.min_party_size} - {mode.max_party_size}";
            return mode.max_party_size == 1 ? $"{range} player" : $"{range} players";
        }

        /// <summary>The last invite code with a small Copy button, so it can be sent to friends.</summary>
        private void DrawInviteCode()
        {
            string code = this.matchmaking.LastInviteCode;
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("invite code", OrDash(code));
            // Same action as the Rotate Code button below.
            using (new EditorGUI.DisabledScope(!Application.isPlaying || !this.HasParty))
            {
                if (MiniColorButton("Rotate", NotReadyColor)) this.matchmaking.RotateInviteCode(this.Done<string>("Rotate invite code"), this.Failed("Rotate invite code"));
            }
            using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(code)))
            {
                if (GUILayout.Button("Copy", EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
                    EditorGUIUtility.systemCopyBuffer = code;
            }
            EditorGUILayout.EndHorizontal();
        }

        /// <summary>This player's personal code, loaded only with the Get button, with a small Copy button.</summary>
        private void DrawPlayerCode()
        {
            string code = this.matchmaking.PlayerCode;
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("my player code", OrDash(code));
            using (new EditorGUI.DisabledScope(!Application.isPlaying))
            {
                if (MiniColorButton("Get", SyncOnceColor)) this.matchmaking.GetPlayerCode(this.Done<string>("Get player code"), this.Failed("Get player code"));
                if (MiniColorButton("Rotate", NotReadyColor)) this.matchmaking.RotatePlayerCode(this.Done<string>("Rotate player code"), this.Failed("Rotate player code"));
            }
            using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(code)))
            {
                if (GUILayout.Button("Copy", EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
                    EditorGUIUtility.systemCopyBuffer = code;
            }
            EditorGUILayout.EndHorizontal();
        }

        private static string OrDash(string value) => string.IsNullOrEmpty(value) ? "-" : value;

        /// <summary>Ready, leave, search and code rotation act on the current party (Matchmaking.TryParty).</summary>
        private bool HasParty => !string.IsNullOrEmpty(this.matchmaking.CurrentState?.party?.party_id);

        /// <summary>Cancel Search needs the active ticket from the latest sync.</summary>
        private bool HasTicket => !string.IsNullOrEmpty(this.matchmaking.CurrentState?.ticket_id);

        /// <summary>Calls that start a party or room, or list rooms, need the mode they belong to.</summary>
        private bool HasModeKey => !string.IsNullOrWhiteSpace(this.modeKey);

        /// <summary>
        /// Invites sent to this player with their player code. Always shown; with no invite the row
        /// and its buttons are disabled. The list comes from sync, so keep Auto Sync on or press Sync Once.
        /// </summary>
        private void DrawPendingInvites()
        {
            MatchmakingInvite[] invites = Application.isPlaying ? this.matchmaking.CurrentState?.invites : null;
            int count = invites?.Length ?? 0;
            EditorGUILayout.LabelField("pending invites", count.ToString());
            EditorGUI.indentLevel++;
            if (count == 0)
            {
                using (new EditorGUI.DisabledScope(true))
                    this.DrawInviteRow("-", "no invite", null);
            }
            else
            {
                foreach (MatchmakingInvite invite in invites)
                {
                    if (invite == null) continue;
                    string until = DateTime.TryParse(invite.expires_at, out DateTime expires) ? $", until {expires.ToLocalTime():HH:mm:ss}" : "";
                    this.DrawInviteRow(OrDash(invite.mode_key), $"leader {OrDash(invite.leader_profile_id)}{until}", invite.party_id);
                }
            }
            EditorGUI.indentLevel--;
        }

        private void DrawInviteRow(string label, string details, string partyId)
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(label, details);
            if (MiniColorButton("Accept", ReadyColor) && partyId != null)
                this.matchmaking.AcceptInvite(partyId, this.Done<MatchmakingSyncResponse>("Accept invite"), this.Failed("Accept invite"));
            if (MiniColorButton("Decline", StopColor) && partyId != null)
                this.matchmaking.DeclineInvite(partyId, this.Done<MatchmakingSyncResponse>("Decline invite"), this.Failed("Decline invite"));
            EditorGUILayout.EndHorizontal();
        }

        private static bool MiniColorButton(string label, Color color)
        {
            Color previous = GUI.backgroundColor;
            GUI.backgroundColor = color;
            bool clicked = GUILayout.Button(label, EditorStyles.miniButton, GUILayout.ExpandWidth(false));
            GUI.backgroundColor = previous;
            return clicked;
        }

        private static bool ColorButton(string label, Color color, bool enabled = true, params GUILayoutOption[] options)
        {
            using (new EditorGUI.DisabledScope(!enabled))
            {
                Color previous = GUI.backgroundColor;
                GUI.backgroundColor = color;
                bool clicked = GUILayout.Button(label, options);
                GUI.backgroundColor = previous;
                return clicked;
            }
        }

        private void DrawSetupGuide()
        {
            SaiServer server = this.matchmaking.GetComponentInParent<SaiServer>();
            if (server == null || !Guid.TryParse(server.GameId, out Guid gameId)) gameId = Guid.Empty;

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("step 1. create a matchmaking mode in Sai Server", EditorStyles.boldLabel);
            // Disabled without a game ID because the link must open that game's settings.
            using (new EditorGUI.DisabledScope(gameId == Guid.Empty))
            {
                if (GUILayout.Button("Open Matchmaking Settings", GUILayout.ExpandWidth(false)))
                    Application.OpenURL(string.Format(StudioMatchmakingUrl, gameId.ToString("D")));
            }
            EditorGUILayout.LabelField("step 2. follow the matchmaking guide", EditorStyles.boldLabel);
            if (GUILayout.Button("Open Matchmaking Guide", GUILayout.ExpandWidth(false)))
                Application.OpenURL(GuideUrl);
        }
    }
}
