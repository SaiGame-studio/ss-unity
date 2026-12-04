using UnityEditor;
using UnityEngine;

namespace SaiGame.Services
{
    [CustomEditor(typeof(ItemDefinitionWriter))]
    public class ItemDefinitionWriterEditor : Editor
    {
        private const string GUIDE_URL = "https://server.saigame.studio/tutorials/tips/item-definition-writer";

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

        [InitializeOnLoadMethod]
        private static void RegisterEditModeResolvers()
        {
            ItemDefinitionWriter.EditModeBaseUrlResolver = EnvLoader.GetEditorBaseUrl;
            ItemDefinitionWriter.EnvGameIdReader = () => EnvLoader.EditorGameId;
            ItemDefinitionWriter.EnvUsernameReader = EnvLoader.ReadUsername;
            ItemDefinitionWriter.EnvPasswordReader = EnvLoader.ReadPassword;
        }

        public override void OnInspectorGUI()
        {
            this.serializedObject.Update();
            ItemDefinitionWriter writer = (ItemDefinitionWriter)this.target;

            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("How to mass create item definitions from Unity", EditorStyles.boldLabel);
            if (ColorButton("Open guide", GuideColor, GUILayout.Width(GUIDE_BUTTON_WIDTH)))
                Application.OpenURL(GUIDE_URL);
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.Space();

            this.DrawLogin(writer);
            EditorGUILayout.Space();
            this.DrawTestItem(writer);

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

        private void DrawLogin(ItemDefinitionWriter writer)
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

        private void DrawTestItem(ItemDefinitionWriter writer)
        {
            EditorGUILayout.LabelField("Test item", EditorStyles.boldLabel);
            SerializedProperty input = this.serializedObject.FindProperty("testInput");
            SerializedProperty itemDefUuid = this.serializedObject.FindProperty("testItemDefUuid");
            EditorGUILayout.PropertyField(input, new GUIContent("Item definition input"), true);
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.PropertyField(itemDefUuid, new GUIContent("Item definition ID"));
            using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(itemDefUuid.stringValue) ||
                                               !writer.HasGameId || !writer.HasUsername || !writer.HasPassword))
            {
                if (ColorButton("Load", ReadColor, GUILayout.Width(VERIFY_BUTTON_WIDTH)))
                {
                    this.serializedObject.ApplyModifiedProperties();
                    writer.GetById(writer.TestItemDefUuid, item =>
                    {
                        SerializedObject updated = new SerializedObject(writer);
                        SerializedProperty loadedInput = updated.FindProperty("testInput");
                        loadedInput.boxedValue = ItemDefinitionInput.FromData(item);
                        loadedInput.isExpanded = true;
                        updated.ApplyModifiedProperties();
                        SetSuccess($"Loaded {item.item_code} ({item.id})", this);
                    }, this.HandleError);
                }
            }
            EditorGUILayout.EndHorizontal();

            GUILayoutOption halfWidth = GUILayout.Width((EditorGUIUtility.currentViewWidth - ACTION_ROW_MARGIN) / 2f);
            EditorGUILayout.BeginHorizontal();
            using (new EditorGUI.DisabledScope(!writer.HasGameId || !writer.HasUsername || !writer.HasPassword))
            {
                bool createDenied = writer.PermissionsChecked && !writer.CanCreate;
                bool updateDenied = writer.PermissionsChecked && !writer.CanUpdate;
                using (new EditorGUI.DisabledScope(createDenied))
                {
                    if (ColorButton("Create", ConfirmColor, halfWidth))
                    {
                        this.serializedObject.ApplyModifiedProperties();
                        writer.Create(writer.TestInput, item =>
                        {
                            SerializedObject updated = new SerializedObject(writer);
                            updated.FindProperty("testItemDefUuid").stringValue = item.id;
                            updated.ApplyModifiedProperties();
                            SetSuccess($"Created {item.item_code} ({item.id})", this);
                        }, this.HandleError);
                    }
                }
                using (new EditorGUI.DisabledScope(updateDenied || string.IsNullOrEmpty(itemDefUuid.stringValue)))
                {
                    if (ColorButton("Update by ID", UpdateColor, halfWidth))
                    {
                        this.serializedObject.ApplyModifiedProperties();
                        writer.UpdateById(writer.TestItemDefUuid, writer.TestInput,
                            item => SetSuccess($"Updated {item.item_code} ({item.id})", this),
                            this.HandleError);
                    }
                }
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            if (ColorButton("Fill Test Data", TestDataColor, halfWidth))
                FillTestData(input);
            if (ColorButton("Clean Test Data", DangerColor, halfWidth))
                input.boxedValue = new ItemDefinitionInput();
            EditorGUILayout.EndHorizontal();
        }

        /// <summary>Fills the test input with a valid stackable item. The item_code carries a timestamp so Create does not hit 409.</summary>
        private static void FillTestData(SerializedProperty input)
        {
            string stamp = System.DateTime.Now.ToString("yyyyMMddHHmmss");
            input.FindPropertyRelative("item_code").stringValue = $"test_item_{stamp}";
            input.FindPropertyRelative("name").stringValue = $"Test Item {stamp}";
            input.FindPropertyRelative("description").stringValue = "Created by ItemDefinitionWriter test data.";
            input.FindPropertyRelative("category").stringValue = "consumable";
            input.FindPropertyRelative("rarity").stringValue = "common";
            input.FindPropertyRelative("base_stats").stringValue = "{\"heal\": 10}";
            input.FindPropertyRelative("metadata").stringValue = "{\"source\": \"unity_test\"}";
            input.FindPropertyRelative("is_stackable").boolValue = true;
            input.FindPropertyRelative("max_stack_size").intValue = 99;
            input.FindPropertyRelative("max_owned_quantity").intValue = 0;
            input.FindPropertyRelative("grid_width").intValue = 1;
            input.FindPropertyRelative("grid_height").intValue = 1;
            input.isExpanded = true;
        }

        /// <summary>Studio token row; a warning follows the tick when the account lacks items:create or items:update.</summary>
        private static void DrawStudioTokenStatus(ItemDefinitionWriter writer)
        {
            bool noPermission = writer.PermissionsChecked && (!writer.CanCreate || !writer.CanUpdate);
            if (!noPermission)
            {
                DrawStatus("Studio access token", writer.HasStudioToken);
                return;
            }

            string missing = !writer.CanCreate && !writer.CanUpdate ? "items:create and items:update"
                : !writer.CanCreate ? "items:create" : "items:update";
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("Studio access token", OK_MARK, GetStatusStyle(), GUILayout.Width(EditorGUIUtility.labelWidth + STATUS_MARK_WIDTH));
            GUIContent warning = EditorGUIUtility.IconContent("console.warnicon.sml");
            warning.text = " no permission";
            warning.tooltip = $"This account has no {missing} on this game. Use a studio member with item permissions.";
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
            Debug.LogError($"[ItemDefinitionWriter] {error}", this.target);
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
