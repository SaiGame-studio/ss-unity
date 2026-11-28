using System.Linq;
using UnityEditor;
using UnityEngine;
#if UNITY_6000_0_OR_NEWER
using System;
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
        private const string AndroidProfileName = "Android Google Play Games";
        private const string AndroidProfilePath = "Assets/Settings/Build Profiles/" + AndroidProfileName + ".asset";
        private static readonly GUIContent AutoSignInLabel = new GUIContent(
            "automatic sign-in configured");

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
            var androidProfile = AssetDatabase.LoadAssetAtPath<BuildProfile>(AndroidProfilePath);
            bool hasDefine = androidProfile?.scriptingDefines?.Contains(GooglePlayDefine) == true;
#else
            const bool hasDefine = false;
#endif
            DrawStatus(allOnServers && hasDefine);

            if (!allOnServers)
                EditorGUILayout.HelpBox("Attach this component to the same GameObject as SaiServer.", MessageType.Warning);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Configure the Google Play Games plugin before enabling sign-in.",
                EditorStyles.wordWrappedLabel);
            EditorGUILayout.Space();

            EditorGUILayout.LabelField("step 1. create an Android build profile", EditorStyles.boldLabel);
#if UNITY_6000_0_OR_NEWER
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
            {
                if (GUILayout.Button("Create Android Build Profile", GUILayout.ExpandWidth(false)))
                    EditorApplication.delayCall += CreateAndroidBuildProfile;
            }
#else
            EditorGUILayout.HelpBox("Build profiles require Unity 6 or later.", MessageType.Warning);
#endif

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("step 2. add the scripting define", EditorStyles.boldLabel);
#if UNITY_6000_0_OR_NEWER
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.SelectableLabel(GooglePlayDefine, EditorStyles.textField,
                    GUILayout.Height(EditorGUIUtility.singleLineHeight));
                using (new EditorGUI.DisabledScope(androidProfile == null || hasDefine ||
                                                   EditorApplication.isPlayingOrWillChangePlaymode))
                {
                    if (GUILayout.Button(hasDefine ? "Added" : "Add to Profile", GUILayout.ExpandWidth(false)))
                        EditorApplication.delayCall += AddGooglePlayDefine;
                }
            }
#endif

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("step 3. build with the Android profile", EditorStyles.boldLabel);
            if (GUILayout.Button("Open Build Profiles", GUILayout.ExpandWidth(false)))
                EditorApplication.delayCall += BuildPlayerWindow.ShowBuildPlayerWindow;

            EditorGUILayout.LabelField(
                $"Select {AndroidProfileName}, click Switch Profile if needed, and build.",
                EditorStyles.wordWrappedLabel);
        }

#if UNITY_6000_0_OR_NEWER
        private static void AddGooglePlayDefine()
        {
            var profile = AssetDatabase.LoadAssetAtPath<BuildProfile>(AndroidProfilePath);
            if (profile == null)
                return;

            using var serializedProfile = new SerializedObject(profile);
            if (serializedProfile.FindProperty("m_BuildTarget")?.intValue != (int)BuildTarget.Android)
            {
                EditorUtility.DisplayDialog("Add Scripting Define", $"The asset at {AndroidProfilePath} must be an Android build profile.", "OK");
                return;
            }

            string[] defines = profile.scriptingDefines ?? Array.Empty<string>();
            if (defines.Contains(GooglePlayDefine))
                return;

            Undo.RecordObject(profile, "Add Google Play Games Scripting Define");
            var definesSection = serializedProfile.FindProperty("m_HasScriptingDefines");
            if (definesSection != null)
            {
                definesSection.boolValue = true;
                serializedProfile.ApplyModifiedPropertiesWithoutUndo();
            }
            profile.scriptingDefines = defines.Append(GooglePlayDefine).ToArray();
            AssetDatabase.SaveAssetIfDirty(profile);
        }

        private static void CreateAndroidBuildProfile()
        {
            const string dialogTitle = "Create Android Build Profile";
            UnityEngine.Object existingAsset = AssetDatabase.LoadMainAssetAtPath(AndroidProfilePath);
            if (existingAsset != null)
            {
                if (existingAsset is BuildProfile existingProfile &&
                    new SerializedObject(existingProfile).FindProperty("m_BuildTarget")?.intValue == (int)BuildTarget.Android)
                    EditorGUIUtility.PingObject(existingProfile);
                else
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
                    EditorGUIUtility.PingObject(profile);
            }
            catch (TargetInvocationException exception)
            {
                Debug.LogException(exception.InnerException ?? exception);
                EditorUtility.DisplayDialog(dialogTitle, "Unity could not create the Android build profile. See the Console.", "OK");
            }
        }
#endif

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
        }
    }
}
