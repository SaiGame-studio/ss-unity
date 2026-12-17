using System;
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
        private static readonly Color QuickPlayColor = Color.cyan;

        private Matchmaking matchmaking;
        private string modeKey = "";
        private string inviteCode = "";
        private string gameplayRegion = "";
        private string buildGroup = "";

        private void OnEnable()
        {
            this.matchmaking = (Matchmaking)target;
        }

        public override bool RequiresConstantRepaint() => Application.isPlaying;

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EditorGUILayout.PropertyField(serializedObject.FindProperty("autoSyncOnLogin"), new GUIContent("auto sync on login"));
            serializedObject.ApplyModifiedProperties();

            this.DrawSetupGuide();

            MatchmakingSyncResponse state = this.matchmaking.CurrentState;
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("current state", EditorStyles.boldLabel);
            this.DrawGamerProgressStatus();
            this.DrawSyncStatus();
            EditorGUILayout.LabelField("state", OrDash(state?.state));
            EditorGUILayout.LabelField("party", OrDash(state?.party?.party_id));
            EditorGUILayout.LabelField("members", state?.party?.members != null ? state.party.members.Length.ToString() : "0");
            EditorGUILayout.LabelField("ticket", string.IsNullOrEmpty(state?.ticket_id) ? "-" : state.ticket_id);
            EditorGUILayout.LabelField("match", string.IsNullOrEmpty(state?.match_id) ? "-" : $"{state.match_id} (seat {state.seat}, team {(string.IsNullOrEmpty(state.team) ? "-" : state.team)})");
            EditorGUILayout.LabelField("invite code", string.IsNullOrEmpty(this.matchmaking.LastInviteCode) ? "-" : this.matchmaking.LastInviteCode);

            // Buttons stay visible; they call the server, so they only work in Play mode.
            bool canCall = Application.isPlaying;

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("sync", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(!canCall))
            {
                EditorGUILayout.BeginHorizontal();
                bool syncing = this.matchmaking.IsSyncing;
                if (ColorButton(syncing ? "Stop Sync" : "Start Sync", syncing ? StopColor : SyncColor))
                {
                    if (syncing) this.matchmaking.StopSync();
                    else this.matchmaking.StartSync();
                }
                if (ColorButton("Sync Once", SyncOnceColor)) this.matchmaking.Sync();
                EditorGUILayout.EndHorizontal();
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("party", EditorStyles.boldLabel);
            this.modeKey = EditorGUILayout.TextField("mode key", this.modeKey);
            this.inviteCode = EditorGUILayout.TextField("invite code", this.inviteCode);
            using (new EditorGUI.DisabledScope(!canCall))
            {
                EditorGUILayout.BeginHorizontal();
                if (ColorButton("Create Party", CreateColor)) this.matchmaking.CreateParty(this.modeKey, _ => this.matchmaking.Sync());
                if (ColorButton("Join Party", JoinColor)) this.matchmaking.JoinParty(this.inviteCode, _ => this.matchmaking.Sync());
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.BeginHorizontal();
                if (ColorButton("Ready", ReadyColor)) this.matchmaking.SetReady(true);
                if (ColorButton("Not Ready", NotReadyColor)) this.matchmaking.SetReady(false);
                if (ColorButton("Leave Party", StopColor)) this.matchmaking.LeaveParty();
                EditorGUILayout.EndHorizontal();
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("search", EditorStyles.boldLabel);
            this.gameplayRegion = EditorGUILayout.TextField("gameplay region", this.gameplayRegion);
            this.buildGroup = EditorGUILayout.TextField("build group", this.buildGroup);
            using (new EditorGUI.DisabledScope(!canCall))
            {
                EditorGUILayout.BeginHorizontal();
                if (ColorButton("Start Search", SearchColor)) this.matchmaking.StartSearch(this.gameplayRegion, this.buildGroup);
                if (ColorButton("Quick Play", QuickPlayColor)) this.matchmaking.QuickPlay(this.modeKey, this.gameplayRegion, this.buildGroup);
                if (ColorButton("Cancel Search", StopColor)) this.matchmaking.CancelSearch();
                EditorGUILayout.EndHorizontal();
            }
        }

        private static readonly Color SyncOkTextColor = new Color(0.4f, 1f, 0.6f);
        private static readonly Color SyncFailedTextColor = new Color(1f, 0.45f, 0.45f);

        /// <summary>SaiServer blocks player calls until GamerProgress is loaded, so show that first.</summary>
        private void DrawGamerProgressStatus()
        {
            SaiServer server = this.matchmaking.GetComponentInParent<SaiServer>();
            GamerProgress gamerProgress = server != null
                ? (server.GamerProgress != null ? server.GamerProgress : server.GetComponentInChildren<GamerProgress>(true))
                : null;
            bool ready = Application.isPlaying && gamerProgress != null && gamerProgress.IsDataLoaded;

            GUIStyle style = new GUIStyle(EditorStyles.label);
            style.normal.textColor = ready ? SyncOkTextColor : SyncFailedTextColor;
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("gamer progress", ready ? "Ready" : "Not ready", style);
            if (!ready)
            {
                using (new EditorGUI.DisabledScope(gamerProgress == null))
                {
                    if (GUILayout.Button("Show GamerProgress", EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
                    {
                        // GamerProgress sits on the SaiServer root with other services: expand it so it is easy to find.
                        UnityEditorInternal.InternalEditorUtility.SetIsInspectorExpanded(gamerProgress, true);
                        Selection.activeObject = gamerProgress.gameObject;
                        EditorGUIUtility.PingObject(gamerProgress.gameObject);
                    }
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
            EditorGUILayout.LabelField("sync status", status, style);
        }

        private static string OrDash(string value) => string.IsNullOrEmpty(value) ? "-" : value;

        private static bool ColorButton(string label, Color color)
        {
            Color previous = GUI.backgroundColor;
            GUI.backgroundColor = color;
            bool clicked = GUILayout.Button(label);
            GUI.backgroundColor = previous;
            return clicked;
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
