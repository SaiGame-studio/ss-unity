using System.IO;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditorInternal;
using System;

namespace SaiGame.Services
{
    [CustomEditor(typeof(SaiServer))]
    public class SaiServerEditor : Editor
    {
        // Raised during Full Reset so optional modules (for example Ads) can reset their own objects
        // without SaiServer depending on them.
        public static event Action<SaiServer> FullResetting;

        // Raised at the end of Service References so optional modules can list their own objects.
        public static event Action<SaiServer> ServiceReferencesDrawing;

        private bool showServiceReferences = false;
        private bool showServerTime = false;
        private bool showDebugSettings = false;
        private const string ENV_EXAMPLE_PATH = "Assets/SaiGame/env.example.txt";
        // Relative to the project root (Unity's working directory).
        private const string BUILD_ENV_EXAMPLE_PATH = "Assets/SaiGame/env.build.example.txt";
        private const float CREATE_ENV_BUTTON_WIDTH = 110f;
        private string displayedEnvEndpoint;
        private string displayedEnvGameId;

        private void OnEnable() => EditorApplication.update += RefreshEndpointPreview;

        private void OnDisable() => EditorApplication.update -= RefreshEndpointPreview;

        private void RefreshEndpointPreview()
        {
            if (Application.isPlaying) return;
            if (EnvLoader.EditorEndpoint != displayedEnvEndpoint || EnvLoader.EditorGameId != displayedEnvGameId) Repaint();
        }

        private void DrawGameName(SaiServer saiServer)
        {
            PublicGameInfoLookup.Update(saiServer);
            EditorGUILayout.BeginHorizontal();
            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.TextField(
                    new GUIContent("Game Name", "Read only. The game name the server returns for this Game Id (public game info)."),
                    PublicGameInfoLookup.GameName);
            }
            using (new EditorGUI.DisabledScope(PublicGameInfoLookup.IsLoading || string.IsNullOrEmpty(saiServer.GameId)))
            {
                if (GUILayout.Button("Refresh", EditorStyles.miniButton, GUILayout.Width(PublicGameInfoLookup.RefreshButtonWidth)))
                    PublicGameInfoLookup.Refresh(saiServer);
            }
            EditorGUILayout.EndHorizontal();
            PublicGameInfoLookup.DrawStatus();
        }

        public override void OnInspectorGUI()
        {
            EnvLoader.SyncEditorGameId((SaiServer)this.target);
            this.serializedObject.Update();

            EditorGUILayout.Space(5);

            GUIStyle versionStyle = new GUIStyle(EditorStyles.boldLabel)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 12
            };

            GUIStyle packageStyle = new GUIStyle(EditorStyles.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 10,
                fontStyle = FontStyle.Italic
            };

            EditorGUILayout.LabelField(SaiServer.PACKAGE_NAME, packageStyle);
            EditorGUILayout.LabelField($"v{SaiServer.PACKAGE_VERSION}", versionStyle);

            EditorGUILayout.Space(5);
            EditorGUILayout.LabelField("", GUI.skin.horizontalSlider);
            EditorGUILayout.Space(5);

            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.PropertyField(this.serializedObject.FindProperty("m_Script"));
            }

            EditorGUILayout.Space(5);
            EditorGUILayout.LabelField("Server Configuration", EditorStyles.boldLabel);
            SaiServer endpointTarget = (SaiServer)this.target;
            this.displayedEnvEndpoint = Application.isPlaying ? "" : EnvLoader.EditorEndpoint;
            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.TextField(
                    new GUIContent("Server Endpoint", "Effective server URL. In Edit Mode, previews the endpoint that will be used with the current .env settings."),
                    EnvLoader.GetEditorBaseUrl(endpointTarget));
            }

            if (!string.IsNullOrEmpty(this.displayedEnvEndpoint))
            {
                string source = EnvAutoLoader.LoadEnvOnPlay && endpointTarget.EnvOverrideServerEndpoint
                    ? "Using SERVER_ENDPOINT from .env."
                    : $".env: {this.displayedEnvEndpoint} (override off)";
                EditorGUILayout.LabelField(source, EditorStyles.wordWrappedMiniLabel);
            }

            EditorGUILayout.Space(5);
            this.showServerTime = EditorGUILayout.Foldout(this.showServerTime, "Server Time", true);
            if (this.showServerTime)
            {
                EditorGUI.indentLevel++;
                using (new EditorGUI.DisabledScope(true))
                {
                    EditorGUILayout.PropertyField(this.serializedObject.FindProperty("serverTime"), new GUIContent("Server Time"));
                    EditorGUILayout.PropertyField(this.serializedObject.FindProperty("serverTimestamp"), new GUIContent("Unix Timestamp"));
                    EditorGUILayout.PropertyField(this.serializedObject.FindProperty("serverTimezone"), new GUIContent("Timezone"));
                    EditorGUILayout.PropertyField(this.serializedObject.FindProperty("serverTimeError"), new GUIContent("Last Error"));
                }
                EditorGUI.indentLevel--;
            }

            // Service References foldout
            EditorGUILayout.Space(2);
            this.showServiceReferences = EditorGUILayout.Foldout(this.showServiceReferences, "Service References", true);
            if (this.showServiceReferences)
            {
                EditorGUI.indentLevel++;

                // ── Root (SaiServer) ────────────────────────────────────────
                EditorGUILayout.LabelField("Root Object", EditorStyles.miniBoldLabel);
                EditorGUILayout.PropertyField(this.serializedObject.FindProperty("saiAuth"),              new GUIContent("Sai Auth"));
                EditorGUILayout.PropertyField(this.serializedObject.FindProperty("googleBackendLogin"),   new GUIContent("Google Backend Login"));
                EditorGUILayout.PropertyField(this.serializedObject.FindProperty("gamerProgress"),        new GUIContent("Gamer Progress"));
                EditorGUILayout.PropertyField(this.serializedObject.FindProperty("mailbox"),              new GUIContent("Mailbox"));
                EditorGUILayout.PropertyField(this.serializedObject.FindProperty("playerEvent"),          new GUIContent("Player Event"));
                EditorGUILayout.PropertyField(this.serializedObject.FindProperty("leaderboard"),          new GUIContent("Leaderboard"));

                // ── Item child ───────────────────────────────────────────────
                EditorGUILayout.Space(2);
                EditorGUILayout.LabelField("Item Child Object", EditorStyles.miniBoldLabel);
                EditorGUILayout.PropertyField(this.serializedObject.FindProperty("itemDefinitions"),       new GUIContent("Item Definitions"));
                EditorGUILayout.PropertyField(this.serializedObject.FindProperty("playerItem"),           new GUIContent("Player Item"));
                EditorGUILayout.PropertyField(this.serializedObject.FindProperty("playerContainer"),      new GUIContent("Player Container"));
                EditorGUILayout.PropertyField(this.serializedObject.FindProperty("itemGenerator"),        new GUIContent("Item Generator"));
                EditorGUILayout.PropertyField(this.serializedObject.FindProperty("equipmentSlotManager"), new GUIContent("Equipment Slot"));
                EditorGUILayout.PropertyField(this.serializedObject.FindProperty("itemTag"),              new GUIContent("Item Tag"));
                EditorGUILayout.PropertyField(this.serializedObject.FindProperty("itemPreset"),           new GUIContent("Item Preset"));
                EditorGUILayout.PropertyField(this.serializedObject.FindProperty("itemAddDeduct"),        new GUIContent("Item Add Deduct"));
                EditorGUILayout.PropertyField(this.serializedObject.FindProperty("itemCrafting"),         new GUIContent("Player Crafting"));
                EditorGUILayout.PropertyField(this.serializedObject.FindProperty("itemMove"),              new GUIContent("Item Move"));
                EditorGUILayout.PropertyField(this.serializedObject.FindProperty("itemSwap"),              new GUIContent("Item Swap"));
                EditorGUILayout.PropertyField(this.serializedObject.FindProperty("shop"),                 new GUIContent("Shop"));

                // ── Quest child ──────────────────────────────────────────────
                EditorGUILayout.Space(2);
                EditorGUILayout.LabelField("Quest Child Object", EditorStyles.miniBoldLabel);
                EditorGUILayout.PropertyField(this.serializedObject.FindProperty("questProgressor"),      new GUIContent("Quest Progressor"));
                EditorGUILayout.PropertyField(this.serializedObject.FindProperty("questHistory"),         new GUIContent("Quest History"));
                EditorGUILayout.PropertyField(this.serializedObject.FindProperty("chainQuest"),           new GUIContent("Chain Quest"));
                EditorGUILayout.PropertyField(this.serializedObject.FindProperty("dailyQuest"),           new GUIContent("Daily Quest"));

                // ── Battle child ─────────────────────────────────────────────
                EditorGUILayout.Space(2);
                EditorGUILayout.LabelField("Battle Child Object", EditorStyles.miniBoldLabel);
                EditorGUILayout.PropertyField(this.serializedObject.FindProperty("battleSessions"),       new GUIContent("Battle Sessions"));
                EditorGUILayout.PropertyField(this.serializedObject.FindProperty("battleScript"),         new GUIContent("Battle Script"));

                // ── Steam child ──────────────────────────────────────────────
                EditorGUILayout.Space(2);
                EditorGUILayout.LabelField("Steam Child Object", EditorStyles.miniBoldLabel);
                EditorGUILayout.PropertyField(this.serializedObject.FindProperty("steamLink"),            new GUIContent("Steam Link"));
                EditorGUILayout.PropertyField(this.serializedObject.FindProperty("steamLogin"),           new GUIContent("Steam Login"));
                EditorGUILayout.PropertyField(this.serializedObject.FindProperty("steamAchievements"),    new GUIContent("Steam Achievements"));

                // ── Optional modules (for example Ads) ───────────────────────
                ServiceReferencesDrawing?.Invoke((SaiServer)this.target);

                EditorGUI.indentLevel--;
            }

            // Debug Settings foldout
            EditorGUILayout.Space(5);
            this.showDebugSettings = EditorGUILayout.Foldout(this.showDebugSettings, "Debug Settings", true);
            if (this.showDebugSettings)
            {
                EditorGUI.indentLevel++;
                EditorGUILayout.PropertyField(this.serializedObject.FindProperty("showButtonsLog"), new GUIContent("Show Buttons Log"));
                EditorGUILayout.PropertyField(this.serializedObject.FindProperty("showCallbackLog"), new GUIContent("Show Callback Log"));
                EditorGUILayout.PropertyField(this.serializedObject.FindProperty("showDebugLog"), new GUIContent("Show Debug Log"));
                EditorGUILayout.PropertyField(this.serializedObject.FindProperty("showUrlRequest"), new GUIContent("Show Url Request"));
                EditorGUILayout.PropertyField(this.serializedObject.FindProperty("showJsonRequest"), new GUIContent("Show Json Request"));
                EditorGUILayout.PropertyField(this.serializedObject.FindProperty("showJsonResponse"), new GUIContent("Show Json Response"));
                EditorGUI.indentLevel--;
            }

            EditorGUILayout.Space(5);
            EditorGUILayout.PropertyField(this.serializedObject.FindProperty("gameId"), new GUIContent("Game Id"));

            this.serializedObject.ApplyModifiedProperties();

            SaiServer saiServer = (SaiServer)target;
            this.displayedEnvGameId = Application.isPlaying ? "" : EnvLoader.EditorGameId;
            if (!string.IsNullOrEmpty(this.displayedEnvGameId))
            {
                string source = EnvAutoLoader.LoadEnvOnPlay && saiServer.EnvOverrideGameId
                    ? $"Using GAME_ID from .env: {this.displayedEnvGameId}"
                    : $".env GAME_ID: {this.displayedEnvGameId} (override off)";
                EditorGUILayout.LabelField(source, EditorStyles.wordWrappedMiniLabel);
            }
            this.DrawGameName(saiServer);

            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("Environment", EditorStyles.boldLabel);

            bool envExists = EnvLoader.EnvFileExists();
            EditorGUILayout.BeginHorizontal();
            GUI.enabled = envExists;
            bool current = EnvAutoLoader.LoadEnvOnPlay;
            bool updated = EditorGUILayout.Toggle(
                new GUIContent(
                    "Load .env on Play",
                    "When checked, GAME_ID / USERNAME / PASSWORD / SERVER_ENDPOINT are applied from .env automatically when entering Play mode. " +
                    "Credentials are written to PlayerPrefs only — never saved to the scene file."),
                current);
            if (updated != current)
            {
                EnvAutoLoader.LoadEnvOnPlay = updated;
            }

            GUI.enabled = true;
            if (envExists)
            {
                if (GUILayout.Button(
                    new GUIContent("Open .env", "Opens .env at the project root in the external script editor."),
                    EditorStyles.miniButton,
                    GUILayout.Width(CREATE_ENV_BUTTON_WIDTH)))
                {
                    InternalEditorUtility.OpenFileAtLineExternal(EnvLoader.EnvFilePath, 1);
                }
            }
            else if (GUILayout.Button(
                new GUIContent("Create .env", "Creates .env at the project root from env.example.txt."),
                EditorStyles.miniButton,
                GUILayout.Width(CREATE_ENV_BUTTON_WIDTH)))
            {
                this.CreateEnvFileFromExample(ENV_EXAMPLE_PATH, EnvLoader.EnvFilePath);
            }
            EditorGUILayout.EndHorizontal();

            EditorGUI.indentLevel++;
            GUI.enabled = false;
            EditorGUILayout.Toggle(
                new GUIContent(
                    ".env found",
                    "Read only. Checked when a .env file exists at the project root. " +
                    "If missing, click \"Create .env\" or copy env.example.txt from the SaiGame folder to the project root as .env."),
                envExists);

            GUI.enabled = envExists && EnvAutoLoader.LoadEnvOnPlay;
            this.serializedObject.Update();
            bool overrodeGameId = saiServer.EnvOverrideGameId;
            EditorGUILayout.PropertyField(
                this.serializedObject.FindProperty("envOverrideServerEndpoint"),
                new GUIContent(
                    "Override server endpoint",
                    "When checked, the Inspector previews SERVER_ENDPOINT from .env and applies it when entering Play mode. " +
                    "The override lasts for the play session only and is never saved to the scene."));
            EditorGUILayout.PropertyField(
                this.serializedObject.FindProperty("envOverrideGameId"),
                new GUIContent(
                    "Override game id",
                    "When checked, GAME_ID from .env replaces the Game Id in Edit Mode and when entering Play mode."));
            EditorGUILayout.PropertyField(
                this.serializedObject.FindProperty("envOverrideCredentials"),
                new GUIContent(
                    "Override credentials",
                    "When checked, SaiAuth uses USERNAME / PASSWORD from .env in Edit Mode and applies them when entering Play mode. " +
                    "They are never saved to the scene."));
            this.serializedObject.ApplyModifiedProperties();
            if (overrodeGameId && !saiServer.EnvOverrideGameId)
                EnvLoader.ClearEditorGameId(saiServer);
            EditorGUI.indentLevel--;
            GUI.enabled = true;

            EditorGUILayout.Space(5);
            bool buildEnvExists = EnvLoader.BuildEnvFileExists();
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("Load .env.build on build", EditorStyles.boldLabel);
            GUI.enabled = !buildEnvExists;
            if (GUILayout.Button(
                new GUIContent("Create .env.build", "Creates .env.build at the project root from env.build.example.txt in the SaiGame folder. Disabled when .env.build already exists."),
                EditorStyles.miniButton,
                GUILayout.Width(CREATE_ENV_BUTTON_WIDTH)))
            {
                this.CreateEnvFileFromExample(BUILD_ENV_EXAMPLE_PATH, EnvLoader.BuildEnvFilePath);
            }
            GUI.enabled = true;
            EditorGUILayout.EndHorizontal();

            EditorGUI.indentLevel++;
            GUI.enabled = false;
            EditorGUILayout.Toggle(
                new GUIContent(
                    ".env.build found",
                    "Read only. Checked when a .env.build file exists at the project root. " +
                    "If missing, click \"Create .env.build\" or copy env.build.example.txt from the SaiGame folder to the project root as .env.build."),
                buildEnvExists);
            GUI.enabled = true;
            this.serializedObject.Update();
            EditorGUILayout.PropertyField(
                this.serializedObject.FindProperty("buildEnvOverrideGameId"),
                new GUIContent(
                    "Override game id",
                    "When checked, GAME_ID from .env.build replaces the Game Id in the built player. " +
                    "Only the built copy of the scene is changed; the scene asset is never modified."));
            this.serializedObject.ApplyModifiedProperties();
            EditorGUI.indentLevel--;

            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("Service Actions", EditorStyles.boldLabel);

            EditorGUILayout.Space(4);
            EditorGUILayout.BeginHorizontal();
            GUI.backgroundColor = new Color(1f, 0.65f, 0.2f);
            if (GUILayout.Button("Full Reset", GUILayout.Height(28)))
            {
                if (saiServer != null)
                {
                    bool confirmed = EditorUtility.DisplayDialog(
                        "Warning: Full Reset",
                        "All settings in every Sai Server class on this object and its child objects " +
                        "(SaiServer, SaiAuth, Shop, Mailbox, Quest, Item, Battle, ...) will be reset to their default configuration.\n\n" +
                        "Values you set in the Inspector (Game Id, auto-load options, limits, references, ...) will be lost.\n\n" +
                        "Optional modules are reset too: Ads Manager App Keys are cleared and its UnityAds objects are deleted.\n\n" +
                        "Do you want to continue?",
                        "Reset All",
                        "Cancel");
                    if (!confirmed)
                        Debug.Log("[SaiServer] Full Reset cancelled by user.");

                    if (confirmed)
                    {
                        SaiBehaviour[] hierarchyComponents = saiServer.GetComponentsInChildren<SaiBehaviour>(true);
                        Undo.RecordObjects(hierarchyComponents, "SaiServer Full Reset");

                        int resetCount = 0;
                        int totalCount = hierarchyComponents.Length;

                        for (int i = 0; i < hierarchyComponents.Length; i++)
                        {
                            SaiBehaviour component = hierarchyComponents[i];
                            if (component == null)
                            {
                                continue;
                            }

                            bool hookInvoked = saiServer.ManualInvokeResetHooks(component);
                            bool serializedReset = this.ResetComponentSerializedFieldsToDefaults(component);
                            if (hookInvoked || serializedReset)
                            {
                                resetCount++;
                            }

                            EditorUtility.SetDirty(component);
                        }

                        for (int i = 0; i < hierarchyComponents.Length; i++)
                        {
                            SaiBehaviour component = hierarchyComponents[i];
                            if (component == null) continue;

                            saiServer.ManualInvokeLoadComponents(component);
                            EditorUtility.SetDirty(component);
                        }

                        FullResetting?.Invoke(saiServer);

                        EditorSceneManager.MarkSceneDirty(saiServer.gameObject.scene);
                        EditorUtility.DisplayDialog("Full Reset Complete", $"Reset executed on {resetCount}/{totalCount} SaiBehaviour component(s).", "OK");
                    }
                }
            }
            GUI.backgroundColor = Color.white;
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(5);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Test Connection", GUILayout.Height(25)))
            {
                if (saiServer != null)
                {
                    saiServer.TestConnection(success =>
                    {
                        if (success)
                        {
                            if (SaiServer.Instance == null || SaiServer.Instance.ShowDebug)
                                Debug.Log("✓ Connection test <color=#00FF88><b>passed</b></color>!");
                        }
                        else
                        {
                            if (SaiServer.Instance == null || SaiServer.Instance.ShowDebug)
                                Debug.LogError("✗ Connection test failed!");
                        }
                    });
                }
            }

            if (GUILayout.Button("Show Service Info", GUILayout.Height(25)))
            {
                if (saiServer != null)
                {
                    if (SaiServer.Instance == null || SaiServer.Instance.ShowDebug)
                    {
                        Debug.Log("<color=#FFCC00><b>[SaiServer] ► Show Service Info</b></color>");
                        bool hasUser = saiServer.CurrentUser != null && !string.IsNullOrEmpty(saiServer.CurrentUser.username);
                        string userInfo = hasUser ? $"User: {saiServer.CurrentUser.username}" : "No user";
                        Debug.Log($"Base URL: {EnvLoader.GetEditorBaseUrl(saiServer)}, Authenticated: {saiServer.IsAuthenticated}, {userInfo}");
                    }
                }
            }
            EditorGUILayout.EndHorizontal();
        }

        private void CreateEnvFileFromExample(string exampleRelativePath, string destPath)
        {
            string sourcePath = Path.GetFullPath(exampleRelativePath);
            string sourceName = Path.GetFileName(sourcePath);
            string destName = Path.GetFileName(destPath);

            if (!File.Exists(sourcePath))
            {
                EditorUtility.DisplayDialog($"{sourceName} Not Found", $"{sourceName} was not found at:\n{sourcePath}", "OK");
                return;
            }

            if (File.Exists(destPath))
            {
                Debug.LogWarning($"[SaiServer] {destName} already exists at {destPath} — Create {destName} was cancelled.");
                EditorUtility.DisplayDialog(
                    $"{destName} Already Exists",
                    $"{destName} already exists at:\n{destPath}\n\nIt was not created or overwritten. " +
                    $"Copy the keys you need from {sourceName} into the existing {destName} instead.",
                    "OK");
                return;
            }

            File.Copy(sourcePath, destPath, overwrite: false);
            EditorUtility.DisplayDialog($"{destName} Created", $"{destName} created at project root from {sourceName}.", "OK");
        }

        private bool ResetComponentSerializedFieldsToDefaults(Component targetComponent)
        {
            if (targetComponent == null)
            {
                return false;
            }

            Type componentType = targetComponent.GetType();
            GameObject tempObject = new GameObject($"__TempReset_{componentType.Name}");
            tempObject.hideFlags = HideFlags.HideAndDontSave;

            try
            {
                Component tempComponent = tempObject.AddComponent(componentType);
                if (tempComponent == null)
                {
                    return false;
                }

                EditorUtility.CopySerialized(tempComponent, targetComponent);
                return true;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (tempObject != null)
                {
                    DestroyImmediate(tempObject);
                }
            }
        }
    }
}
