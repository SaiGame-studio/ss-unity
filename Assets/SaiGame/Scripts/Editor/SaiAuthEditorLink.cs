using System;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace SaiGame.Services
{
    /// <summary>
    /// Login status rows and the "Open SaiAuth" button shared by the inspectors that use the SaiAuth login
    /// (definition writers, LuaScriptWriter).
    /// </summary>
    public static class SaiAuthEditorLink
    {
        private const string OK_MARK = "<color=#3FCF5A>✔</color>";
        private const string MISSING_MARK = "<color=#E05050>✘</color>";
        private const float BUTTON_HEIGHT = 22f;
        private const float BUTTON_WIDTH = 110f;

        private static GUIStyle statusStyle;

        /// <summary>The SaiAuth of the open scene: the SaiServer one, else the first one found.</summary>
        public static SaiAuth FindSaiAuth()
        {
            if (SaiServer.Instance != null && SaiServer.Instance.SaiAuth != null)
                return SaiServer.Instance.SaiAuth;
            return UnityEngine.Object.FindFirstObjectByType<SaiAuth>();
        }

        /// <summary>The "play mode" and "SaiAuth login" rows, with the "Open SaiAuth" button on their right.</summary>
        public static void DrawLoginStatus()
        {
            DrawWithOpenButton(() =>
            {
                DrawStatus("play mode", Application.isPlaying);
                DrawStatus("SaiAuth login", Application.isPlaying && SaiServer.Instance != null && SaiServer.Instance.IsAuthenticated);
            });
        }

        /// <summary>Draws the status rows, with the "Open SaiAuth" button right-aligned and centered beside them.</summary>
        public static void DrawWithOpenButton(Action drawRows)
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.BeginVertical();
            drawRows();
            EditorGUILayout.EndVertical();
            EditorGUILayout.BeginVertical(GUILayout.Width(BUTTON_WIDTH));
            GUILayout.FlexibleSpace();
            DrawOpenButton();
            GUILayout.FlexibleSpace();
            EditorGUILayout.EndVertical();
            EditorGUILayout.EndHorizontal();
        }

        public static void DrawStatus(string label, bool ok)
        {
            if (statusStyle == null)
                statusStyle = new GUIStyle(EditorStyles.label) { richText = true };
            EditorGUILayout.LabelField(label, ok ? OK_MARK : MISSING_MARK, statusStyle);
        }

        /// <summary>Selects the SaiAuth GameObject with only SaiAuth expanded in the Inspector.</summary>
        public static void DrawOpenButton()
        {
            SaiAuth saiAuth = FindSaiAuth();
            using (new EditorGUI.DisabledScope(saiAuth == null))
            {
                GUIContent content = new GUIContent("Open SaiAuth",
                    saiAuth == null ? "No SaiAuth in the open scene." : "Select SaiAuth to log in or enter the 2FA code.");
                if (GUILayout.Button(content, GUILayout.Width(BUTTON_WIDTH), GUILayout.Height(BUTTON_HEIGHT)))
                    Open(saiAuth);
            }
        }

        private static void Open(SaiAuth saiAuth)
        {
            foreach (Component other in saiAuth.GetComponents<Component>())
            {
                if (other != null)
                    InternalEditorUtility.SetIsInspectorExpanded(other, other == saiAuth);
            }
            Selection.activeObject = saiAuth.gameObject;
            EditorGUIUtility.PingObject(saiAuth);
            ActiveEditorTracker.sharedTracker.ForceRebuild();
        }
    }
}
