using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SaiGame.Services
{
    /// <summary>
    /// Reads .env file from project root and applies values to SaiServer / SaiAuth serialized fields.
    /// Supported keys: GAME_ID, USERNAME, PASSWORD, SERVER_ENDPOINT, LUA_SCRIPT_FOLDER.
    /// Also parses .env.build, which BuildEnvSceneProcessor applies to player builds.
    /// </summary>
    public static class EnvLoader
    {
        public const string KEY_GAME_ID = "GAME_ID";
        public const string KEY_USERNAME = "USERNAME";
        public const string KEY_PASSWORD = "PASSWORD";
        public const string KEY_SERVER_ENDPOINT = "SERVER_ENDPOINT";
        public const string KEY_LUA_SCRIPT_FOLDER = "LUA_SCRIPT_FOLDER";

        public const string ENV_FILE_NAME = ".env";
        public const string BUILD_ENV_FILE_NAME = ".env.build";

        private const double EndpointPreviewRefreshSeconds = 1;
        private static double nextEndpointPreviewRefresh;
        private static string editorEndpoint = "";
        private static string editorGameId = "";
        private static string editorUsername;
        private static string editorPassword;
        private static string editorLuaScriptFolder = "";

        public static string EnvFilePath => ProjectRootFile(ENV_FILE_NAME);

        public static string BuildEnvFilePath => ProjectRootFile(BUILD_ENV_FILE_NAME);

        private static string ProjectRootFile(string fileName) =>
            Path.Combine(Path.GetDirectoryName(Application.dataPath), fileName);

        /// <summary>
        /// Parses the .env file and returns a key-value dictionary.
        /// Lines starting with '#' and empty lines are ignored.
        /// </summary>
        public static Dictionary<string, string> Load() => LoadFile(EnvFilePath);

        /// <summary>
        /// Parses the .env.build file (values applied to player builds).
        /// Returns an empty dictionary when the file does not exist.
        /// </summary>
        public static Dictionary<string, string> LoadBuild() => LoadFile(BuildEnvFilePath);

        private static Dictionary<string, string> LoadFile(string path)
        {
            var result = new Dictionary<string, string>();

            if (!File.Exists(path))
            {
                return result;
            }

            foreach (string line in File.ReadAllLines(path))
            {
                string trimmed = line.Trim();
                if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith("#"))
                {
                    continue;
                }

                int separatorIndex = trimmed.IndexOf('=');
                if (separatorIndex <= 0)
                {
                    continue;
                }

                string key = trimmed.Substring(0, separatorIndex).Trim();
                string value = trimmed.Substring(separatorIndex + 1).Trim();
                result[key] = value;
            }

            return result;
        }

        public static bool EnvFileExists() => File.Exists(EnvFilePath);

        public static bool BuildEnvFileExists() => File.Exists(BuildEnvFilePath);

        internal static string EditorEndpoint
        {
            get
            {
                RefreshEditorPreview();
                return editorEndpoint;
            }
        }

        internal static string EditorGameId
        {
            get
            {
                RefreshEditorPreview();
                return editorGameId;
            }
        }

        /// <summary>
        /// Makes LuaScriptWriter use .env LUA_SCRIPT_FOLDER whenever it is set,
        /// independent of "Load .env on Play".
        /// </summary>
        [InitializeOnLoadMethod]
        private static void RegisterLuaScriptFolder()
        {
            LuaScriptWriter.ScriptFolderOverride = () =>
            {
                RefreshEditorPreview();
                return editorLuaScriptFolder;
            };
        }

        private static void RefreshEditorPreview()
        {
            double now = EditorApplication.timeSinceStartup;
            if (now < nextEndpointPreviewRefresh) return;

            nextEndpointPreviewRefresh = now + EndpointPreviewRefreshSeconds;
            try
            {
                Dictionary<string, string> env = Load();
                editorEndpoint = env.TryGetValue(KEY_SERVER_ENDPOINT, out string endpoint)
                    ? endpoint.TrimEnd('/')
                    : "";
                editorGameId = env.TryGetValue(KEY_GAME_ID, out string gameId) ? gameId.Trim() : "";
                editorUsername = env.TryGetValue(KEY_USERNAME, out string username) ? username : null;
                editorPassword = env.TryGetValue(KEY_PASSWORD, out string password) ? password : null;
                editorLuaScriptFolder = env.TryGetValue(KEY_LUA_SCRIPT_FOLDER, out string luaScriptFolder)
                    ? luaScriptFolder.Trim('"')
                    : "";
            }
            catch (IOException)
            {
                // Retry on the next refresh if the file is being saved.
            }
            catch (System.UnauthorizedAccessException)
            {
                editorEndpoint = "";
                editorGameId = "";
                editorUsername = null;
                editorPassword = null;
            }
        }

        /// <summary>
        /// True in Edit Mode when "Load .env on Play" and SaiServer "Override credentials" are on and .env exists,
        /// so SaiAuth shows and uses .env USERNAME / PASSWORD without saving them to the scene.
        /// </summary>
        internal static bool UsesEditorCredentials(SaiServer server)
        {
            return server != null && !Application.isPlaying && EnvAutoLoader.LoadEnvOnPlay &&
                   server.EnvOverrideCredentials && EnvFileExists();
        }

        /// <summary>.env USERNAME when <see cref="UsesEditorCredentials"/> is true; null otherwise.</summary>
        internal static string GetEditorUsername(SaiServer server)
        {
            if (!UsesEditorCredentials(server)) return null;
            RefreshEditorPreview();
            return editorUsername ?? "";
        }

        /// <summary>.env PASSWORD when <see cref="UsesEditorCredentials"/> is true; null otherwise.</summary>
        internal static string GetEditorPassword(SaiServer server)
        {
            if (!UsesEditorCredentials(server)) return null;
            RefreshEditorPreview();
            return editorPassword ?? "";
        }

        /// <summary>
        /// In Edit Mode, writes .env GAME_ID into SaiServer's Game Id when "Load .env on Play" and
        /// "Override game id" are on, so Inspector links and lookups use the Game Id Play Mode will use.
        /// </summary>
        internal static void SyncEditorGameId(SaiServer server)
        {
            if (server == null || Application.isPlaying || !EnvAutoLoader.LoadEnvOnPlay || !server.EnvOverrideGameId)
                return;

            string gameId = EditorGameId;
            if (string.IsNullOrEmpty(gameId) || gameId == server.GameId) return;

            SetSerializedGameId(server, gameId);
        }

        /// <summary>
        /// Clears SaiServer's Game Id when it holds .env GAME_ID, after "Override game id" is turned off.
        /// A Game Id typed by hand (different from .env) is kept.
        /// </summary>
        internal static void ClearEditorGameId(SaiServer server)
        {
            if (server == null || Application.isPlaying) return;

            string gameId = EditorGameId;
            if (string.IsNullOrEmpty(gameId) || gameId != server.GameId) return;

            SetSerializedGameId(server, "");
        }

        private static void SetSerializedGameId(SaiServer server, string gameId)
        {
            var serverSO = new SerializedObject(server);
            SerializedProperty gameIdProp = serverSO.FindProperty("gameId");
            if (gameIdProp == null) return;
            gameIdProp.stringValue = gameId;
            serverSO.ApplyModifiedProperties();
        }

        internal static string GetEditorBaseUrl(SaiServer server)
        {
            if (!Application.isPlaying && EnvAutoLoader.LoadEnvOnPlay && server.EnvOverrideServerEndpoint)
            {
                string endpoint = EditorEndpoint;
                if (!string.IsNullOrEmpty(endpoint)) return endpoint;
            }

            return server.BaseUrl;
        }

        /// <summary>
        /// Applies GAME_ID to SaiServer and USERNAME / PASSWORD to SaiAuth.
        /// Returns the number of fields that were applied.
        /// </summary>
        public static int ApplyToSaiServer(SaiServer saiServer)
        {
            if (saiServer == null)
            {
                return 0;
            }

            Dictionary<string, string> env = Load();
            if (env.Count == 0)
            {
                return 0;
            }

            int applied = 0;

            // Apply GAME_ID
            if (env.TryGetValue(KEY_GAME_ID, out string gameId))
            {
                SerializedObject serverSO = new SerializedObject(saiServer);
                SerializedProperty gameIdProp = serverSO.FindProperty("gameId");
                if (gameIdProp != null)
                {
                    gameIdProp.stringValue = gameId;
                    serverSO.ApplyModifiedProperties();
                    EditorUtility.SetDirty(saiServer);
                    applied++;
                }
            }

            if (applied > 0)
            {
                EditorSceneManager.MarkSceneDirty(saiServer.gameObject.scene);
            }

            return applied;
        }

        /// <summary>
        /// Applies .env values to live runtime instances using reflection.
        /// Safe to call from RuntimeInitializeOnLoadMethod (AfterSceneLoad).
        /// USERNAME / PASSWORD are written to PlayerPrefs only — never left in serialized fields.
        /// GAME_ID is applied only when SaiServer.EnvOverrideGameId is on;
        /// SERVER_ENDPOINT only when SaiServer.EnvOverrideServerEndpoint is on;
        /// USERNAME / PASSWORD only when SaiServer.EnvOverrideCredentials is on.
        /// </summary>
        public static int ApplyAtRuntime(SaiServer saiServer)
        {
            if (saiServer == null) return 0;

            Dictionary<string, string> env = Load();
            if (env.Count == 0) return 0;

            int applied = 0;

            if (saiServer.EnvOverrideGameId && env.TryGetValue(KEY_GAME_ID, out string gameId))
            {
                FieldInfo field = FindField(saiServer.GetType(), "gameId");
                if (field != null)
                {
                    field.SetValue(saiServer, gameId);
                    applied++;
                }
            }

            if (saiServer.EnvOverrideServerEndpoint
                && env.TryGetValue(KEY_SERVER_ENDPOINT, out string serverEndpoint)
                && !string.IsNullOrWhiteSpace(serverEndpoint))
            {
                saiServer.SetServerEndpointOverride(serverEndpoint);
                Debug.Log($"[EnvLoader] Server endpoint overridden from .env: {saiServer.BaseUrl}");
                applied++;
            }

            bool hasUsername = saiServer.EnvOverrideCredentials && env.ContainsKey(KEY_USERNAME);
            bool hasPassword = saiServer.EnvOverrideCredentials && env.ContainsKey(KEY_PASSWORD);

            if (hasUsername || hasPassword)
            {
                SaiAuth saiAuth = saiServer.GetComponent<SaiAuth>();
                if (saiAuth != null)
                {
                    FieldInfo usernameField = FindField(typeof(SaiAuth), "username");
                    FieldInfo passwordField = FindField(typeof(SaiAuth), "password");

                    if (hasUsername && usernameField != null)
                    {
                        usernameField.SetValue(saiAuth, env[KEY_USERNAME]);
                        applied++;
                    }

                    if (hasPassword && passwordField != null)
                    {
                        passwordField.SetValue(saiAuth, env[KEY_PASSWORD]);
                        applied++;
                    }
                }
            }

            return applied;
        }

        private static FieldInfo FindField(System.Type type, string fieldName)
        {
            while (type != null)
            {
                FieldInfo field = type.GetField(
                    fieldName,
                    BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly);
                if (field != null) return field;
                type = type.BaseType;
            }
            return null;
        }
    }
}
