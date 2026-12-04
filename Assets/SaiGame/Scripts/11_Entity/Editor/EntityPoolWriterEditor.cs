using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace SaiGame.Services
{
    [CustomEditor(typeof(EntityPoolWriter))]
    public class EntityPoolWriterEditor : Editor
    {
        private const string GUIDE_URL = "https://server.saigame.studio/tutorials/lua-guides/entity-pool-writer";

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

        private const int ENTITY_PAGE_SIZE = 10;
        private const float PAGE_BUTTON_WIDTH = 80f;
        private const float ROW_BUTTON_WIDTH = 64f;
        private const int DEFAULT_ENTRY_WEIGHT = 100;
        private const int MIN_ENTRY_WEIGHT = 0;
        private const int MAX_ENTRY_WEIGHT = 10000;

        private static List<EntityDefinitionData> entityDefinitions;
        private static EntityPoolData loadedPool;
        private static int entityPage;
        private static int entryWeight = DEFAULT_ENTRY_WEIGHT;
        private static bool requestPending;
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
            EntityPoolWriter writer = (EntityPoolWriter)this.target;

            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("How to mass create entity pools from Unity", EditorStyles.boldLabel);
            if (ColorButton("Open guide", GuideColor, GUILayout.Width(GUIDE_BUTTON_WIDTH)))
                Application.OpenURL(GUIDE_URL);
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.Space();

            this.DrawLogin(writer);
            EditorGUILayout.Space();
            this.DrawTestPool(writer);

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

        private void DrawLogin(EntityPoolWriter writer)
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

        private void DrawTestPool(EntityPoolWriter writer)
        {
            EditorGUILayout.LabelField("Test pool", EditorStyles.boldLabel);
            SerializedProperty input = this.serializedObject.FindProperty("testInput");
            SerializedProperty poolUuid = this.serializedObject.FindProperty("testPoolUuid");
            EditorGUILayout.PropertyField(input, new GUIContent("Entity pool input"), true);
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.PropertyField(poolUuid, new GUIContent("Entity pool ID"));
            using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(poolUuid.stringValue) ||
                                               !writer.HasGameId || !writer.HasUsername || !writer.HasPassword))
            {
                if (ColorButton("Load", ReadColor, GUILayout.Width(VERIFY_BUTTON_WIDTH)))
                {
                    this.serializedObject.ApplyModifiedProperties();
                    writer.GetById(writer.TestPoolUuid, pool =>
                    {
                        ApplyLoadedPool(writer, pool);
                        loadedPool = pool;
                        SetSuccess($"Loaded {pool.pool_key} ({pool.id}), {pool.entries.Count} entries", this);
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
                    writer.Create(writer.TestInput, pool =>
                    {
                        SerializedObject updated = new SerializedObject(writer);
                        updated.FindProperty("testPoolUuid").stringValue = pool.id;
                        updated.ApplyModifiedProperties();
                        loadedPool = pool;
                        SetSuccess($"Created {pool.pool_key} ({pool.id}). Add entities to it below.", this);
                    }, this.HandleError, pool =>
                    {
                        ApplyLoadedPool(writer, pool);
                        loadedPool = pool;
                        SetResult($"{pool.pool_key} already exists. Loaded it ({pool.id}), {pool.entries.Count} entries.", MessageType.Info, this);
                    });
                }
                using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(poolUuid.stringValue)))
                {
                    if (ColorButton("Update by ID", UpdateColor, halfWidth))
                    {
                        this.serializedObject.ApplyModifiedProperties();
                        writer.UpdateById(writer.TestPoolUuid, writer.TestInput, pool =>
                        {
                            loadedPool = pool;
                            SetSuccess($"Updated {pool.pool_key} ({pool.id}), {pool.entries.Count} entries", this);
                        }, this.HandleError);
                    }
                }
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            if (ColorButton("Fill Test Data", TestDataColor, halfWidth))
                FillTestData(input);
            if (ColorButton("Clean Test Data", DangerColor, halfWidth))
                input.boxedValue = new EntityPoolInput();
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space();
            DrawEntries(poolUuid.stringValue);
            EditorGUILayout.Space();
            this.DrawPoolEntities(writer, poolUuid.stringValue);
        }

        /// <summary>
        /// Paged list of the game's entity definitions. Each row adds the entity to the loaded pool,
        /// or removes it when the pool already holds it. The list is read once and paged here.
        /// </summary>
        private void DrawPoolEntities(EntityPoolWriter writer, string poolUuid)
        {
            EditorGUILayout.LabelField("Pool entities", EditorStyles.boldLabel);

            bool canCall = writer.HasGameId && writer.HasUsername && writer.HasPassword;
            EditorGUILayout.BeginHorizontal();
            using (new EditorGUI.DisabledScope(!canCall || requestPending))
            {
                if (ColorButton(entityDefinitions == null ? "Load entities" : "Reload entities", ReadColor))
                {
                    requestPending = true;
                    writer.ListEntityDefinitions(definitions =>
                    {
                        requestPending = false;
                        entityDefinitions = definitions;
                        entityPage = 0;
                        SetSuccess($"Loaded {definitions.Count} entities", this);
                    }, this.HandleRequestError);
                }
            }
            entryWeight = Mathf.Clamp(EditorGUILayout.IntField("weight for add", entryWeight), MIN_ENTRY_WEIGHT, MAX_ENTRY_WEIGHT);
            EditorGUILayout.EndHorizontal();

            bool poolLoaded = loadedPool != null && !string.IsNullOrEmpty(poolUuid) && loadedPool.id == poolUuid;
            if (entityDefinitions == null)
                return;
            if (entityDefinitions.Count == 0)
            {
                EditorGUILayout.LabelField("This game has no entity definitions.", EditorStyles.miniLabel);
                return;
            }

            int pageCount = (entityDefinitions.Count + ENTITY_PAGE_SIZE - 1) / ENTITY_PAGE_SIZE;
            entityPage = Mathf.Clamp(entityPage, 0, pageCount - 1);
            int first = entityPage * ENTITY_PAGE_SIZE;
            int last = Mathf.Min(first + ENTITY_PAGE_SIZE, entityDefinitions.Count);

            for (int i = first; i < last; i++)
                this.DrawEntityRow(writer, poolUuid, entityDefinitions[i], poolLoaded);

            EditorGUILayout.BeginHorizontal();
            using (new EditorGUI.DisabledScope(entityPage == 0))
            {
                if (GUILayout.Button("Previous", GUILayout.Width(PAGE_BUTTON_WIDTH)))
                    entityPage--;
            }
            GUILayout.FlexibleSpace();
            EditorGUILayout.LabelField($"page {entityPage + 1} of {pageCount}, {entityDefinitions.Count} entities",
                EditorStyles.centeredGreyMiniLabel);
            GUILayout.FlexibleSpace();
            using (new EditorGUI.DisabledScope(entityPage >= pageCount - 1))
            {
                if (GUILayout.Button("Next", GUILayout.Width(PAGE_BUTTON_WIDTH)))
                    entityPage++;
            }
            EditorGUILayout.EndHorizontal();
        }

        private void DrawEntityRow(EntityPoolWriter writer, string poolUuid, EntityDefinitionData definition, bool poolLoaded)
        {
            EntityPoolEntryData entry = poolLoaded ? loadedPool.entries.Find(e => e.entity_definition_id == definition.id) : null;

            EditorGUILayout.BeginHorizontal();
            string inPool = entry != null ? $"  · in pool, weight {entry.weight}" : "";
            EditorGUILayout.LabelField(new GUIContent($"{definition.name} ({definition.entity_key}) · {definition.entity_type}{inPool}", definition.id));

            bool canWrite = poolLoaded && !requestPending && (!writer.PermissionsChecked || writer.CanManage);
            using (new EditorGUI.DisabledScope(!canWrite || entry != null))
            {
                if (ColorButton("Add", ConfirmColor, GUILayout.Width(ROW_BUTTON_WIDTH)))
                {
                    requestPending = true;
                    writer.AddEntry(poolUuid, definition.id, entryWeight,
                        pool => this.HandleEntriesChanged(pool, $"Added {definition.entity_key} to {pool.pool_key}"),
                        this.HandleRequestError);
                }
            }
            using (new EditorGUI.DisabledScope(!canWrite || entry == null))
            {
                if (ColorButton("Remove", DangerColor, GUILayout.Width(ROW_BUTTON_WIDTH)))
                {
                    requestPending = true;
                    writer.RemoveEntry(poolUuid, entry.id,
                        pool => this.HandleEntriesChanged(pool, $"Removed {definition.entity_key} from {pool.pool_key}"),
                        this.HandleRequestError);
                }
            }
            EditorGUILayout.EndHorizontal();
        }

        /// <summary>Keeps the loaded pool, and with it the read-only entries list, in step with the server after an add or a remove.</summary>
        private void HandleEntriesChanged(EntityPoolData pool, string message)
        {
            requestPending = false;
            loadedPool = pool;
            SetSuccess($"{message}, {pool.entries.Count} entries", this);
        }

        private void HandleRequestError(string error)
        {
            requestPending = false;
            this.HandleError(error);
        }

        /// <summary>Fills the test input with a valid pool. The pool_key carries a timestamp so Create does not hit 409.</summary>
        private static void FillTestData(SerializedProperty input)
        {
            string stamp = System.DateTime.Now.ToString("yyyyMMddHHmmss");
            input.FindPropertyRelative("pool_key").stringValue = $"test_pool_{stamp}";
            input.FindPropertyRelative("name").stringValue = $"Test Pool {stamp}";
            input.FindPropertyRelative("description").stringValue = "Created by EntityPoolWriter test data.";
            input.FindPropertyRelative("metadata").stringValue = "{\"source\": \"unity_test\"}";
            input.FindPropertyRelative("is_active").boolValue = true;
            input.isExpanded = true;
        }

        /// <summary>Entries of the loaded pool, as last read from the server. Read only: change them under Pool entities.</summary>
        private static void DrawEntries(string poolUuid)
        {
            EditorGUILayout.LabelField("Entries (read only)", EditorStyles.boldLabel);
            if (loadedPool == null || string.IsNullOrEmpty(poolUuid) || loadedPool.id != poolUuid)
            {
                EditorGUILayout.LabelField("Create the pool, or press Load on its ID, to see its entries.", EditorStyles.miniLabel);
                return;
            }
            if (loadedPool.entries.Count == 0)
            {
                EditorGUILayout.LabelField("This pool has no entries.", EditorStyles.miniLabel);
                return;
            }

            EditorGUI.indentLevel++;
            foreach (EntityPoolEntryData entry in loadedPool.entries)
            {
                EditorGUILayout.LabelField(
                    new GUIContent($"{entry.entity_name} ({entry.entity_key}) · {entry.entity_type}", entry.entity_definition_id),
                    new GUIContent($"weight {entry.weight}"));
            }
            EditorGUI.indentLevel--;
        }

        /// <summary>Puts a pool read from the server into Entity pool ID and the test input form.</summary>
        private static void ApplyLoadedPool(EntityPoolWriter writer, EntityPoolData pool)
        {
            SerializedObject updated = new SerializedObject(writer);
            updated.FindProperty("testPoolUuid").stringValue = pool.id;
            SerializedProperty loadedInput = updated.FindProperty("testInput");
            loadedInput.boxedValue = EntityPoolInput.FromData(pool);
            loadedInput.isExpanded = true;
            updated.ApplyModifiedProperties();
        }

        /// <summary>Studio token row; a warning follows the tick when the account lacks entity:manage.</summary>
        private static void DrawStudioTokenStatus(EntityPoolWriter writer)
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
            Debug.LogError($"[EntityPoolWriter] {error}", this.target);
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
