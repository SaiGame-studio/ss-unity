using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
#if UNITY_6000_0_OR_NEWER
using System.Reflection;
using UnityEditor.Build.Profile;
#endif

namespace SaiGame.Services
{
    [CustomEditor(typeof(GooglePlayAutoLogin))]
    [CanEditMultipleObjects]
    public sealed class GooglePlayAutoLoginEditor : Editor
    {
        private const string GooglePlayDefine = "SAI_GOOGLE_PLAY_GAMES";
        private const string StudioGooglePlayUrl = "https://server.saigame.studio/games/{0}?tab=google-play";
        private const string PluginSetupGuideUrl = "https://developer.android.com/games/pgs/unity/unity-start";
        private const string AndroidProfileName = "Android Google Play Games";
        private const string AndroidProfilePath = "Assets/Settings/Build Profiles/" + AndroidProfileName + ".asset";
        private const string PluginScriptName = "PlayGamesPlatform";
        private const string AndroidSetupMenuPath = "Window/Google Play Games/Setup/Android setup...";
        private const string PlayConsoleAppsUrl = "https://play.google.com/console/u/0/developers/app-list";
        private const string AndroidResourcesPath = "Game dashboard > Grow users > Play Games Services > " +
            "Setup and management > Configuration > Get resources > Android (XML)";
        private const string WebClientIdNote =
            "Use the same Web Client ID here and in the game's Sai Server settings.";
        private const string CloudCredentialsUrl = "https://console.cloud.google.com/apis/credentials";
        private const string PluginMissingText = "Google Play Games plugin not installed";
        private const string PluginInstalledText = "Google Play Games plugin installed";
        private const string WarningIconName = "console.warnicon.sml";
        private const string CheckIconName = "TestPassed";
        // Icons cannot load during type initialization, so these are created on first draw.
        private static GUIContent pluginMissingLabel;
        private static GUIContent pluginInstalledLabel;
        private static readonly GUIContent AutoSignInLabel = new GUIContent(
            "Automatic sign-in configured");
        // Steps 1 and 3 cannot be verified from the Editor, so only steps 2, 4 and 5 are checked.
        private const string AutoSignInNote = "Checked automatically when steps 2, 4 and 5 below are done.";

        private bool hasPlugin;
#if UNITY_6000_0_OR_NEWER
        private BuildProfile existingAndroidProfile;
        private BuildProfile highlightedAndroidProfile;
#endif

        private void OnEnable()
        {
            RefreshProjectState();
            EditorApplication.projectChanged += RefreshProjectState;
        }

        private void OnDisable()
        {
            EditorApplication.projectChanged -= RefreshProjectState;
        }

        private void RefreshProjectState()
        {
            hasPlugin = IsPluginInstalled();
#if UNITY_6000_0_OR_NEWER
            RefreshExistingAndroidProfile();
#endif
            Repaint();
        }

        // The plugin compiles PlayGamesPlatform only for Android, so look for its script asset instead of its type.
        private static bool IsPluginInstalled()
        {
            return AssetDatabase.FindAssets($"{PluginScriptName} t:{nameof(MonoScript)}")
                .Select(AssetDatabase.GUIDToAssetPath)
                .Any(path => path.EndsWith("/" + PluginScriptName + ".cs", StringComparison.Ordinal));
        }

        public override void OnInspectorGUI()
        {
            bool allOnServers = true;
            foreach (UnityEngine.Object inspected in targets)
            {
                if (!((GooglePlayAutoLogin)inspected).TryGetComponent<SaiServer>(out _))
                {
                    allOnServers = false;
                    break;
                }
            }

#if UNITY_6000_0_OR_NEWER
            var androidProfile = GetTargetAndroidProfile();
            bool hasDefine = androidProfile?.scriptingDefines?.Contains(GooglePlayDefine) == true;
#else
            const bool hasDefine = false;
#endif
            SaiServer server = GetSelectedServer();
            EnvLoader.SyncEditorGameId(server);
            DrawStatus(allOnServers && hasPlugin && hasDefine);

            if (!allOnServers)
                EditorGUILayout.HelpBox("Attach this component to the same GameObject as SaiServer.", MessageType.Warning);

            DrawServerSetup(server);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("step 2. set up the Google Play Games plugin", EditorStyles.boldLabel);
            if (GUILayout.Button("Open Plugin Setup Guide", GUILayout.ExpandWidth(false)))
                Application.OpenURL(PluginSetupGuideUrl);
            DrawPluginStatus(hasPlugin);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("step 3. configure the plugin for Android", EditorStyles.boldLabel);
            if (GUILayout.Button("Get Android Resources", GUILayout.ExpandWidth(false)))
                Application.OpenURL(PlayConsoleAppsUrl);
            EditorGUILayout.LabelField(AndroidResourcesPath, EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.Space();
            if (GUILayout.Button("Get Web Client ID", GUILayout.ExpandWidth(false)))
                Application.OpenURL(CloudCredentialsUrl);
            EditorGUILayout.LabelField(WebClientIdNote, EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.Space();
            using (new EditorGUI.DisabledScope(!hasPlugin))
            {
                if (GUILayout.Button("Open Android Setup", GUILayout.ExpandWidth(false)))
                    EditorApplication.delayCall += OpenAndroidSetup;
            }
            if (!hasPlugin)
                DrawPluginStatus(false);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("step 4. find or create an Android build profile", EditorStyles.boldLabel);
#if UNITY_6000_0_OR_NEWER
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
            {
                string profileButton = androidProfile != null ? "Highlight Android Build Profile" : "Create Android Build Profile";
                if (GUILayout.Button(profileButton, GUILayout.ExpandWidth(false)))
                    EditorApplication.delayCall += FindOrCreateAndroidBuildProfile;
            }
#else
            EditorGUILayout.HelpBox("Build profiles require Unity 6 or later.", MessageType.Warning);
#endif

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("step 5. add the scripting define", EditorStyles.boldLabel);
#if UNITY_6000_0_OR_NEWER
            if (androidProfile != null)
                EditorGUILayout.LabelField($"Using {androidProfile.name}", EditorStyles.wordWrappedLabel);

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.SelectableLabel(GooglePlayDefine, EditorStyles.textField,
                    GUILayout.Height(EditorGUIUtility.singleLineHeight));
                using (new EditorGUI.DisabledScope(!hasPlugin || androidProfile == null || hasDefine ||
                                                   EditorApplication.isPlayingOrWillChangePlaymode))
                {
                    if (GUILayout.Button(hasDefine ? "Added" : "Add to Profile", GUILayout.ExpandWidth(false)))
                        EditorApplication.delayCall += () => AddGooglePlayDefine(androidProfile);
                }
            }
#endif

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("step 6. build and test on Android", EditorStyles.boldLabel);
        }

        private SaiServer GetSelectedServer()
        {
            if (targets.Length != 1) return null;
            ((GooglePlayAutoLogin)target).TryGetComponent(out SaiServer server);
            return server;
        }

        private void DrawServerSetup(SaiServer server)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("step 1. configure Google Play Games in Sai Server", EditorStyles.boldLabel);
            // Always drawn; disabled without a game ID because the link must open that game's settings.
            if (server == null || !Guid.TryParse(server.GameId, out Guid gameId))
                gameId = Guid.Empty;
            using (new EditorGUI.DisabledScope(gameId == Guid.Empty))
            {
                if (GUILayout.Button("Open Google Play Games Settings", GUILayout.ExpandWidth(false)))
                    Application.OpenURL(string.Format(StudioGooglePlayUrl, gameId.ToString("D")));
            }
        }

        private static void DrawPluginStatus(bool isInstalled)
        {
            GUIContent label = isInstalled
                ? (pluginInstalledLabel ??= new GUIContent(PluginInstalledText, EditorGUIUtility.IconContent(CheckIconName).image))
                : (pluginMissingLabel ??= new GUIContent(PluginMissingText, EditorGUIUtility.IconContent(WarningIconName).image));
            EditorGUILayout.LabelField(label, EditorStyles.wordWrappedMiniLabel);
        }

#if UNITY_6000_0_OR_NEWER
        private void RefreshExistingAndroidProfile()
        {
            existingAndroidProfile = AssetDatabase.LoadAssetAtPath<BuildProfile>(AndroidProfilePath);
            if (!IsProjectAndroidProfile(existingAndroidProfile))
            {
                existingAndroidProfile = AssetDatabase.FindAssets($"t:{typeof(BuildProfile).FullName}", new[] { "Assets" })
                    .Select(AssetDatabase.GUIDToAssetPath)
                    .OrderBy(path => path, StringComparer.Ordinal)
                    .Select(AssetDatabase.LoadAssetAtPath<BuildProfile>)
                    .FirstOrDefault(IsProjectAndroidProfile);
            }
        }

        private BuildProfile GetTargetAndroidProfile()
        {
            var activeProfile = BuildProfile.GetActiveBuildProfile();
            if (IsProjectAndroidProfile(activeProfile))
                return activeProfile;

            return IsProjectAndroidProfile(highlightedAndroidProfile) ? highlightedAndroidProfile : existingAndroidProfile;
        }

        private static bool IsProjectAndroidProfile(BuildProfile profile)
        {
            if (profile == null || AssetDatabase.GetAssetPath(profile)?.StartsWith("Assets/", StringComparison.Ordinal) != true)
                return false;

            using var serializedProfile = new SerializedObject(profile);
            return serializedProfile.FindProperty("m_BuildTarget")?.intValue == (int)BuildTarget.Android;
        }

        private void HighlightAndroidProfile(BuildProfile profile)
        {
            highlightedAndroidProfile = profile;
            OpenBuildProfiles(profile);
            Repaint();
        }

        private static void OpenBuildProfiles(BuildProfile profile)
        {
            BuildPlayerWindow.ShowBuildPlayerWindow();
            if (profile == null)
                return;

            // Unity uses this callback to select a custom profile in the Build Profiles list.
            var windowType = Type.GetType("UnityEditor.Build.Profile.BuildProfileWindow, UnityEditor.BuildProfileModule");
            var selectProfile = windowType?.GetMethod("OnBuildProfileCreated", BindingFlags.Instance | BindingFlags.NonPublic);
            if (selectProfile == null)
                return;

            var window = Resources.FindObjectsOfTypeAll(windowType).OfType<EditorWindow>().FirstOrDefault();
            if (window == null)
                return;

            window.rootVisualElement.schedule.Execute(() =>
            {
                if (window == null || profile == null)
                    return;

                try
                {
                    selectProfile.Invoke(window, new object[] { profile });
                }
                catch (TargetInvocationException exception)
                {
                    Debug.LogException(exception.InnerException ?? exception);
                }
            });
        }

        private void AddGooglePlayDefine(BuildProfile profile)
        {
            if (!IsProjectAndroidProfile(profile))
            {
                EditorUtility.DisplayDialog("Add Scripting Define", "Find or create an Android build profile in step 4.", "OK");
                return;
            }

            string[] defines = profile.scriptingDefines ?? Array.Empty<string>();
            if (defines.Contains(GooglePlayDefine))
                return;

            Undo.RecordObject(profile, "Add Google Play Games Scripting Define");
            using var serializedProfile = new SerializedObject(profile);
            var definesSection = serializedProfile.FindProperty("m_HasScriptingDefines");
            if (definesSection != null)
            {
                definesSection.boolValue = true;
                serializedProfile.ApplyModifiedPropertiesWithoutUndo();
            }
            profile.scriptingDefines = defines.Append(GooglePlayDefine).ToArray();
            AssetDatabase.SaveAssetIfDirty(profile);
            HighlightAndroidProfile(profile);
        }

        private void FindOrCreateAndroidBuildProfile()
        {
            RefreshExistingAndroidProfile();
            Repaint();
            var targetProfile = GetTargetAndroidProfile();
            if (targetProfile != null)
            {
                HighlightAndroidProfile(targetProfile);
                return;
            }

            const string dialogTitle = "Create Android Build Profile";
            if (AssetDatabase.LoadMainAssetAtPath(AndroidProfilePath) != null)
            {
                EditorUtility.DisplayDialog(dialogTitle, $"Another asset already exists at {AndroidProfilePath}.", "OK");
                return;
            }

            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android))
            {
                EditorUtility.DisplayDialog(dialogTitle, "Install Android Build Support to create this profile.", "OK");
                return;
            }

            // Unity 6.3 uses this internal factory for Add Build Profile in the Platform Browser.
            const BindingFlags factoryFlags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            var platformLookup = typeof(BuildProfile).Assembly.GetType("UnityEditor.Build.Profile.BuildProfileModuleUtil")
                ?.GetMethod("GetPlatformId", factoryFlags);
            var profileFactory = Type.GetType(
                "UnityEditor.Build.Profile.Handlers.BuildProfileDataSource, UnityEditor.BuildProfileModule")
                ?.GetMethod("CreateNewAssetWithName", factoryFlags);
            if (platformLookup == null || profileFactory == null)
            {
                EditorUtility.DisplayDialog(dialogTitle, "Create the Android profile using File > Build Profiles.", "OK");
                return;
            }

            try
            {
                var platformId = (GUID)platformLookup.Invoke(null, new object[] { BuildTarget.Android, StandaloneBuildSubtarget.Player });
                profileFactory.Invoke(null, new object[] { platformId, AndroidProfileName, null, -1, Array.Empty<string>() });
                var profile = AssetDatabase.LoadAssetAtPath<BuildProfile>(AndroidProfilePath);
                if (profile != null)
                    HighlightAndroidProfile(profile);
            }
            catch (TargetInvocationException exception)
            {
                Debug.LogException(exception.InnerException ?? exception);
                EditorUtility.DisplayDialog(dialogTitle, "Unity could not create the Android build profile. See the Console.", "OK");
            }
        }
#endif

        private static void OpenAndroidSetup()
        {
            if (!EditorApplication.ExecuteMenuItem(AndroidSetupMenuPath))
                EditorUtility.DisplayDialog("Android Setup", "Open Window > Google Play Games > Setup > Android setup.", "OK");
        }

        private static void DrawStatus(bool isEnabled)
        {
            const float spacing = 4f;
            Rect row = EditorGUILayout.GetControlRect(false);
            float checkboxWidth = EditorGUIUtility.singleLineHeight;
            float labelWidth = Mathf.Clamp(EditorStyles.label.CalcSize(AutoSignInLabel).x, 0f,
                Mathf.Max(0f, row.width - checkboxWidth - spacing));
            var labelRect = new Rect(row.x, row.y, labelWidth, row.height);
            var checkboxRect = new Rect(labelRect.xMax + spacing, row.y, checkboxWidth, row.height);
            EditorGUI.LabelField(labelRect, AutoSignInLabel);
            using (new EditorGUI.DisabledScope(true))
                EditorGUI.Toggle(checkboxRect, isEnabled);
            EditorGUILayout.LabelField(AutoSignInNote, EditorStyles.wordWrappedMiniLabel);
        }
    }
}
