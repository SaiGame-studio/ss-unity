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

        private Matchmaking matchmaking;
        private string modeKey = "";
        private string inviteCode = "";
        private string gameplayRegion = "";
        private string buildGroup = "";

        private void OnEnable()
        {
            this.matchmaking = (Matchmaking)target;
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EditorGUILayout.PropertyField(serializedObject.FindProperty("autoSyncOnLogin"), new GUIContent("auto sync on login"));
            serializedObject.ApplyModifiedProperties();

            this.DrawSetupGuide();

            MatchmakingSyncResponse state = this.matchmaking.CurrentState;
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("current state", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("state", state != null ? state.state : "-");
            EditorGUILayout.LabelField("party", state?.party != null ? state.party.party_id : "-");
            EditorGUILayout.LabelField("members", state?.party?.members != null ? state.party.members.Length.ToString() : "0");
            EditorGUILayout.LabelField("ticket", string.IsNullOrEmpty(state?.ticket_id) ? "-" : state.ticket_id);
            EditorGUILayout.LabelField("match", string.IsNullOrEmpty(state?.match_id) ? "-" : $"{state.match_id} (seat {state.seat}, team {(string.IsNullOrEmpty(state.team) ? "-" : state.team)})");
            EditorGUILayout.LabelField("invite code", string.IsNullOrEmpty(this.matchmaking.LastInviteCode) ? "-" : this.matchmaking.LastInviteCode);

            if (!Application.isPlaying) return;

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("sync", EditorStyles.boldLabel);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button(this.matchmaking.IsSyncing ? "stop sync" : "start sync"))
            {
                if (this.matchmaking.IsSyncing) this.matchmaking.StopSync();
                else this.matchmaking.StartSync();
            }
            if (GUILayout.Button("sync once")) this.matchmaking.Sync();
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("party", EditorStyles.boldLabel);
            this.modeKey = EditorGUILayout.TextField("mode key", this.modeKey);
            this.inviteCode = EditorGUILayout.TextField("invite code", this.inviteCode);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("create party")) this.matchmaking.CreateParty(this.modeKey, _ => this.matchmaking.Sync());
            if (GUILayout.Button("join party")) this.matchmaking.JoinParty(this.inviteCode, _ => this.matchmaking.Sync());
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("ready")) this.matchmaking.SetReady(true);
            if (GUILayout.Button("not ready")) this.matchmaking.SetReady(false);
            if (GUILayout.Button("leave")) this.matchmaking.LeaveParty();
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("search", EditorStyles.boldLabel);
            this.gameplayRegion = EditorGUILayout.TextField("gameplay region", this.gameplayRegion);
            this.buildGroup = EditorGUILayout.TextField("build group", this.buildGroup);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("start search")) this.matchmaking.StartSearch(this.gameplayRegion, this.buildGroup);
            if (GUILayout.Button("quick play")) this.matchmaking.QuickPlay(this.modeKey, this.gameplayRegion, this.buildGroup);
            if (GUILayout.Button("cancel search")) this.matchmaking.CancelSearch();
            EditorGUILayout.EndHorizontal();
            if (GUILayout.Button("start private match")) this.matchmaking.StartPrivateMatch();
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
                if (GUILayout.Button("open matchmaking settings", GUILayout.ExpandWidth(false)))
                    Application.OpenURL(string.Format(StudioMatchmakingUrl, gameId.ToString("D")));
            }
            EditorGUILayout.LabelField("step 2. follow the matchmaking guide", EditorStyles.boldLabel);
            if (GUILayout.Button("open matchmaking guide", GUILayout.ExpandWidth(false)))
                Application.OpenURL(GuideUrl);
        }
    }
}
