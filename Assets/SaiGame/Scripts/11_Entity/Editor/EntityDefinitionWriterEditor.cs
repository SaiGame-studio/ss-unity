using UnityEditor;
using UnityEngine;

namespace SaiGame.Services
{
    [CustomEditor(typeof(EntityDefinitionWriter))]
    public class EntityDefinitionWriterEditor : Editor
    {
        private const string GUIDE_URL = "https://server.saigame.studio/tutorials/lua-guides/entity-definition-writer";

        private const float VERIFY_BUTTON_WIDTH = 70f;
        private const float GUIDE_BUTTON_WIDTH = 90f;
        private const float STATUS_MARK_WIDTH = 20f;
        private const float ACTION_ROW_MARGIN = 30f;
        private const string OK_MARK = "<color=#3FCF5A>✔</color>";
        private const string MISSING_MARK = "<color=#E05050>✘</color>";

        private static readonly Color GuideColor = new Color(0.55f, 0.75f, 1f);
        private static readonly Color NeutralColor = new Color(0.8f, 0.8f, 0.8f);
        private static readonly Color ConfirmColor = new Color(0.45f, 0.9f, 0.5f);
        private static readonly Color DangerColor = new Color(1f, 0.5f, 0.5f);
        private static readonly Color ReadColor = new Color(0.45f, 0.85f, 1f);
        private static readonly Color UpdateColor = new Color(1f, 0.8f, 0.35f);
        private static readonly Color TestDataColor = new Color(0.8f, 0.6f, 1f);

        private static string twoFactorCode = "";
        private static string lastResult = "";
        private static MessageType lastResultType = MessageType.None;
        private static bool lastResultSuccess;
        private static GUIStyle successStyle;
        private static GUIStyle statusStyle;

        private void OnEnable()
        {
            StudioSession.Changed += this.Repaint;
        }

        private void OnDisable()
        {
            StudioSession.Changed -= this.Repaint;
        }

        public override void OnInspectorGUI()
        {
            this.serializedObject.Update();
            EntityDefinitionWriter writer = (EntityDefinitionWriter)this.target;

            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("How to mass create entity definitions from Unity", EditorStyles.boldLabel);
            if (ColorButton("Open guide", GuideColor, GUILayout.Width(GUIDE_BUTTON_WIDTH)))
                Application.OpenURL(GUIDE_URL);
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.Space();

            this.DrawLogin(writer);
            EditorGUILayout.Space();
            this.DrawTestEntity(writer);

            if (!string.IsNullOrEmpty(lastResult))
            {
                if (lastResultSuccess)
                    EditorGUILayout.LabelField($"{OK_MARK}  {lastResult}", GetSuccessStyle());
                else if (lastResultType == MessageType.Info)
                {
                    GUIContent info = new GUIContent(EditorGUIUtility.IconContent("console.infoicon.sml")) { text = "  " + lastResult };
                    EditorGUILayout.LabelField(info, GetSuccessStyle());
                }
                else
                    EditorGUILayout.HelpBox(lastResult, lastResultType);
            }

            this.serializedObject.ApplyModifiedProperties();
        }

        private void DrawLogin(EntityDefinitionWriter writer)
        {
            EditorGUILayout.LabelField("Login", EditorStyles.boldLabel);

            DrawStatus(".env GAME_ID", writer.HasGameId);
            DrawStatus(".env USERNAME", writer.HasUsername);
            DrawStatus(".env PASSWORD", writer.HasPassword);
            DrawStudioTokenStatus(writer);

            EditorGUILayout.BeginHorizontal();
            using (new EditorGUI.DisabledScope(!EnvLoader.EnvFileExists()))
            {
                if (ColorButton("Open .env", NeutralColor))
                    UnityEditorInternal.InternalEditorUtility.OpenFileAtLineExternal(EnvLoader.EnvFilePath, 1);
            }
            using (new EditorGUI.DisabledScope(!writer.HasUsername || !writer.HasPassword))
            {
                if (ColorButton("Login", ConfirmColor))
                {
                    writer.Login(
                        () => SetSuccess("Logged in. Studio access token ready.", this),
                        () => SetResult("", MessageType.None, this),
                        this.HandleError);
                }
            }
            using (new EditorGUI.DisabledScope(!writer.HasStudioToken))
            {
                if (ColorButton("Logout", DangerColor))
                {
                    writer.Logout();
                    SetResult("Studio access token cleared.", MessageType.Info, this);
                }
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            twoFactorCode = EditorGUILayout.TextField("Authenticator code", twoFactorCode);
            using (new EditorGUI.DisabledScope(!writer.IsTwoFactorPending))
            {
                if (ColorButton("Verify", ConfirmColor, GUILayout.Width(VERIFY_BUTTON_WIDTH)))
                {
                    writer.VerifyTwoFactor(twoFactorCode,
                        () => SetSuccess("Logged in. Studio access token ready.", this),
                        this.HandleError);
                    twoFactorCode = "";
                }
            }
            EditorGUILayout.EndHorizontal();

            if (writer.IsTwoFactorPending)
            {
                GUIContent prompt = new GUIContent(EditorGUIUtility.IconContent("console.warnicon.sml")) { text = "  Enter the authenticator code." };
                EditorGUILayout.LabelField(prompt, GetSuccessStyle());
            }
        }

        private void DrawTestEntity(EntityDefinitionWriter writer)
        {
            EditorGUILayout.LabelField("Test entity", EditorStyles.boldLabel);
            SerializedProperty input = this.serializedObject.FindProperty("testInput");
            SerializedProperty entityDefUuid = this.serializedObject.FindProperty("testEntityDefUuid");
            EditorGUILayout.PropertyField(input, new GUIContent("Entity definition input"), true);
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.PropertyField(entityDefUuid, new GUIContent("Entity definition ID"));
            using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(entityDefUuid.stringValue) ||
                                               !writer.HasGameId || !writer.HasUsername || !writer.HasPassword))
            {
                if (ColorButton("Load", ReadColor, GUILayout.Width(VERIFY_BUTTON_WIDTH)))
                {
                    this.serializedObject.ApplyModifiedProperties();
                    writer.GetById(writer.TestEntityDefUuid, entity =>
                    {
                        SerializedObject updated = new SerializedObject(writer);
                        SerializedProperty loadedInput = updated.FindProperty("testInput");
                        loadedInput.boxedValue = EntityDefinitionInput.FromData(entity);
                        loadedInput.isExpanded = true;
                        updated.ApplyModifiedProperties();
                        SetSuccess($"Loaded {entity.entity_key} ({entity.id})", this);
                    }, this.HandleError);
                }
            }
            EditorGUILayout.EndHorizontal();

            GUILayoutOption halfWidth = GUILayout.Width((EditorGUIUtility.currentViewWidth - ACTION_ROW_MARGIN) / 2f);
            EditorGUILayout.BeginHorizontal();
            using (new EditorGUI.DisabledScope(!writer.HasGameId || !writer.HasUsername || !writer.HasPassword ||
                                               (writer.PermissionsChecked && !writer.CanManage)))
            {
                if (ColorButton("Create", ConfirmColor, halfWidth))
                {
                    this.serializedObject.ApplyModifiedProperties();
                    writer.Create(writer.TestInput, entity =>
                    {
                        SerializedObject updated = new SerializedObject(writer);
                        updated.FindProperty("testEntityDefUuid").stringValue = entity.id;
                        updated.ApplyModifiedProperties();
                        SetSuccess($"Created {entity.entity_key} ({entity.id})", this);
                    }, this.HandleError);
                }
                using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(entityDefUuid.stringValue)))
                {
                    if (ColorButton("Update by ID", UpdateColor, halfWidth))
                    {
                        this.serializedObject.ApplyModifiedProperties();
                        writer.UpdateById(writer.TestEntityDefUuid, writer.TestInput,
                            entity => SetSuccess($"Updated {entity.entity_key} ({entity.id})", this),
                            this.HandleError);
                    }
                }
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            if (ColorButton("Fill Test Data", TestDataColor, halfWidth))
                FillTestData(input);
            if (ColorButton("Clean Test Data", DangerColor, halfWidth))
                input.boxedValue = new EntityDefinitionInput();
            EditorGUILayout.EndHorizontal();
        }

        /// <summary>Fills the test input with a valid enemy. The entity_key carries a timestamp so Create does not hit 409.</summary>
        private static void FillTestData(SerializedProperty input)
        {
            string stamp = System.DateTime.Now.ToString("yyyyMMddHHmmss");
            input.FindPropertyRelative("entity_key").stringValue = $"test_entity_{stamp}";
            input.FindPropertyRelative("entity_type").stringValue = "enemy";
            input.FindPropertyRelative("name").stringValue = $"Test Entity {stamp}";
            input.FindPropertyRelative("description").stringValue = "Created by EntityDefinitionWriter test data.";
            input.FindPropertyRelative("icon_url").stringValue = "";
            input.FindPropertyRelative("rarity").stringValue = "common";
            input.FindPropertyRelative("stats").stringValue = "{\"hp\": 100, \"attack\": 10}";
            input.FindPropertyRelative("abilities").stringValue = "[{\"id\": \"bite\", \"damage\": 5}]";
            input.FindPropertyRelative("metadata").stringValue = "{\"source\": \"unity_test\"}";
            input.FindPropertyRelative("is_active").boolValue = true;
            input.isExpanded = true;
        }

        /// <summary>Studio token row; a warning follows the tick when the account lacks entity:manage.</summary>
        private static void DrawStudioTokenStatus(EntityDefinitionWriter writer)
        {
            if (!writer.PermissionsChecked || writer.CanManage)
            {
                DrawStatus("Studio access token", writer.HasStudioToken);
                return;
            }

            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("Studio access token", OK_MARK, GetStatusStyle(), GUILayout.Width(EditorGUIUtility.labelWidth + STATUS_MARK_WIDTH));
            GUIContent warning = EditorGUIUtility.IconContent("console.warnicon.sml");
            warning.text = " no permission";
            warning.tooltip = "This account has no entity:manage on this game. Use a studio member with entity permissions.";
            EditorGUILayout.LabelField(warning, EditorStyles.miniLabel);
            EditorGUILayout.EndHorizontal();
        }

        private static GUIStyle GetStatusStyle()
        {
            if (statusStyle == null)
                statusStyle = new GUIStyle(EditorStyles.label) { richText = true };
            return statusStyle;
        }

        private static bool ColorButton(string label, Color color, params GUILayoutOption[] options)
        {
            Color previous = GUI.backgroundColor;
            GUI.backgroundColor = color;
            bool pressed = GUILayout.Button(label, options);
            GUI.backgroundColor = previous;
            return pressed;
        }

        private static void DrawStatus(string label, bool ok)
        {
            EditorGUILayout.LabelField(label, ok ? OK_MARK : MISSING_MARK, GetStatusStyle());
        }

        private void HandleError(string error)
        {
            Debug.LogError($"[EntityDefinitionWriter] {error}", this.target);
            SetResult(error, MessageType.Error, this);
        }

        /// <summary>Shows a success message with a small green check instead of the info icon.</summary>
        private static void SetSuccess(string message, Editor editor)
        {
            SetResult(message, MessageType.None, editor);
            lastResultSuccess = true;
        }

        private static GUIStyle GetSuccessStyle()
        {
            if (successStyle == null)
                successStyle = new GUIStyle(EditorStyles.helpBox) { richText = true, wordWrap = true, fontSize = EditorStyles.label.fontSize };
            return successStyle;
        }

        private static void SetResult(string message, MessageType type, Editor editor = null)
        {
            lastResult = message;
            lastResultType = type;
            lastResultSuccess = false;
            if (editor != null)
                editor.Repaint();
        }
    }
}
