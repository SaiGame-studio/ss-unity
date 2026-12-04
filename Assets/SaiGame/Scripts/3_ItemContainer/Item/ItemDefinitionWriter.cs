using System;
using System.Globalization;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;

namespace SaiGame.Services
{
    /// <summary>
    /// Creates and updates item definitions of the .env GAME_ID with USERNAME and PASSWORD from the project's .env file.
    /// The item APIs need a studio session, so this signs that account in as a studio client and
    /// keeps the studio token in memory only. SaiAuth is not used.
    /// Works in Edit mode and Play mode inside the Unity Editor; a built player gets an error instead.
    /// </summary>
    public class ItemDefinitionWriter : SaiBehaviour
    {
        public const string STUDIO_CLIENT_ID = "sai-server";
        private const string EDITOR_ONLY_ERROR = "ItemDefinitionWriter works only in the Unity Editor.";
        private const string TWO_FACTOR_REQUIRED = "TWO_FACTOR_REQUIRED";
        private const int REQUEST_TIMEOUT_SECONDS = 30;
        private const int MAX_RATE_LIMIT_RETRIES = 5;
        private const string PERMISSION_CREATE = "items:create";
        private const string PERMISSION_UPDATE = "items:update";

        /// <summary>Edit mode only: resolves the server URL and Game Id the way Play mode will (.env included). Set by the editor.</summary>
        public static Func<SaiServer, string> EditModeBaseUrlResolver;
        /// <summary>Read GAME_ID / USERNAME / PASSWORD from .env. Set by the editor.</summary>
        public static Func<string> EnvGameIdReader;
        public static Func<string> EnvUsernameReader;
        public static Func<string> EnvPasswordReader;

        [Header("Test Item")]
        [SerializeField] private ItemDefinitionInput testInput = new ItemDefinitionInput();
        [Tooltip("ID returned by Create. Update sends to this ID.")]
        [SerializeField] private string testItemDefUuid = "";

        [NonSerialized] private string studioAccessToken = "";
        [NonSerialized] private string studioUsername = "";
        [NonSerialized] private string pendingChallengeToken = "";
        [NonSerialized] private bool permissionsChecked;
        [NonSerialized] private string permissionsGameId = "";
        [NonSerialized] private bool canCreate;
        [NonSerialized] private bool canUpdate;
#if UNITY_EDITOR
        [NonSerialized] private string studioRefreshToken = "";
        [NonSerialized] private string pendingUserId = "";
        [NonSerialized] private string pendingUsername = "";
#endif

        /// <summary>GAME_ID from .env, or empty: the game that items are created and updated in.</summary>
        public string EnvGameId => EnvGameIdReader?.Invoke() ?? "";
        public bool HasGameId => !string.IsNullOrEmpty(this.EnvGameId);
        /// <summary>USERNAME from .env, or empty.</summary>
        public string EnvUsername => EnvUsernameReader?.Invoke() ?? "";
        public bool HasUsername => !string.IsNullOrEmpty(this.EnvUsername);
        public bool HasPassword => !string.IsNullOrEmpty(EnvPasswordReader?.Invoke());
        /// <summary>True when a studio token exists for the USERNAME currently in .env.</summary>
        public bool HasStudioToken => !string.IsNullOrEmpty(this.studioAccessToken) &&
                                      this.EnvUsername == this.studioUsername;
        /// <summary>True once the studio token's permissions on this game were read from the server.</summary>
        public bool PermissionsChecked => this.HasStudioToken && this.permissionsChecked && this.permissionsGameId == this.EnvGameId;
        /// <summary>items:create on this game. False until PermissionsChecked.</summary>
        public bool CanCreate => this.PermissionsChecked && this.canCreate;
        /// <summary>items:update on this game. False until PermissionsChecked.</summary>
        public bool CanUpdate => this.PermissionsChecked && this.canUpdate;
        /// <summary>True when the studio sign-in waits for an authenticator code. Call VerifyTwoFactor.</summary>
        public bool IsTwoFactorPending => !string.IsNullOrEmpty(this.pendingChallengeToken);
        public ItemDefinitionInput TestInput => this.testInput;
        public string TestItemDefUuid => this.testItemDefUuid;

        /// <summary>Signs the .env USERNAME and PASSWORD in as a studio client. Create and UpdateById do this on their own when needed.</summary>
        public void Login(Action onSuccess, Action onTwoFactorRequired, Action<string> onError)
        {
#if UNITY_EDITOR
            _ = this.LoginAndReport(onSuccess, onTwoFactorRequired, onError);
#else
            onError?.Invoke(EDITOR_ONLY_ERROR);
#endif
        }

        /// <summary>Completes a studio sign-in that needs an authenticator code.</summary>
        public void VerifyTwoFactor(string code, Action onSuccess, Action<string> onError)
        {
#if UNITY_EDITOR
            _ = this.VerifyTwoFactorAndReport(code, onSuccess, onError);
#else
            onError?.Invoke(EDITOR_ONLY_ERROR);
#endif
        }

        /// <summary>POST /api/v1/games/{game_id}/items. Save the returned id to update this item later.</summary>
        public void Create(ItemDefinitionInput input, Action<ItemDefinitionData> onSuccess, Action<string> onError)
        {
#if UNITY_EDITOR
            _ = this.SendItemAndReport("POST", null, input, onSuccess, onError);
#else
            onError?.Invoke(EDITOR_ONLY_ERROR);
#endif
        }

        /// <summary>GET /api/v1/games/{game_id}/items/{itemDefUuid}. Use ItemDefinitionInput.FromData to edit the result.</summary>
        public void GetById(string itemDefUuid, Action<ItemDefinitionData> onSuccess, Action<string> onError)
        {
#if UNITY_EDITOR
            if (string.IsNullOrWhiteSpace(itemDefUuid))
            {
                onError?.Invoke("Item definition ID is required.");
                return;
            }
            _ = this.SendItemAndReport("GET", itemDefUuid.Trim(), null, onSuccess, onError);
#else
            onError?.Invoke(EDITOR_ONLY_ERROR);
#endif
        }

        /// <summary>PATCH /api/v1/games/{game_id}/items/{itemDefUuid} with every field of input.</summary>
        public void UpdateById(string itemDefUuid, ItemDefinitionInput input, Action<ItemDefinitionData> onSuccess, Action<string> onError)
        {
#if UNITY_EDITOR
            if (string.IsNullOrWhiteSpace(itemDefUuid))
            {
                onError?.Invoke("Item definition ID is required.");
                return;
            }
            _ = this.SendItemAndReport("PATCH", itemDefUuid.Trim(), input, onSuccess, onError);
#else
            onError?.Invoke(EDITOR_ONLY_ERROR);
#endif
        }

        /// <summary>Forgets the studio token kept in memory.</summary>
        public void Logout()
        {
            this.studioAccessToken = "";
            this.studioUsername = "";
            this.pendingChallengeToken = "";
            this.permissionsChecked = false;
            this.canCreate = false;
            this.canUpdate = false;
#if UNITY_EDITOR
            this.studioRefreshToken = "";
            this.pendingUserId = "";
            this.pendingUsername = "";
#endif
        }

#if UNITY_EDITOR
        private struct HttpResult
        {
            public long Status;
            public string Body;
            public string RetryAfter;
            public string NetworkError;
        }

        private async Task LoginAndReport(Action onSuccess, Action onTwoFactorRequired, Action<string> onError)
        {
            string error = await this.LoginAsync();
            if (error == null)
                onSuccess?.Invoke();
            else if (this.IsTwoFactorPending)
                onTwoFactorRequired?.Invoke();
            else
                onError?.Invoke(error);
        }

        private async Task VerifyTwoFactorAndReport(string code, Action onSuccess, Action<string> onError)
        {
            string error = await this.VerifyTwoFactorAsync(code);
            if (error == null)
                onSuccess?.Invoke();
            else
                onError?.Invoke(error);
        }

        private async Task SendItemAndReport(string method, string itemDefUuid, ItemDefinitionInput input, Action<ItemDefinitionData> onSuccess, Action<string> onError)
        {
            ItemDefinitionData definition = null;
            string error;
            try
            {
                (definition, error) = await this.SendItemAsync(method, itemDefUuid, input);
            }
            catch (Exception exception)
            {
                error = exception.Message;
            }

            if (error == null)
                onSuccess?.Invoke(definition);
            else
                onError?.Invoke(error);
        }

        private async Task<string> LoginAsync()
        {
            this.Logout();
            if (SaiServer.Instance == null)
                return "SaiServer not found in the open scene.";
            if (!this.HasUsername || !this.HasPassword)
                return "Set USERNAME and PASSWORD in .env first.";

            string username = this.EnvUsername;
            string body = JsonUtility.ToJson(new LoginRequest { username = username, password = EnvPasswordReader() });
            HttpResult result = await this.SendAsync("POST", "/api/v1/auth/login", body, false);
            if (!IsSuccess(result))
                return "Login failed. " + DescribeError(result);

            LoginResponse response = JsonUtility.FromJson<LoginResponse>(result.Body);
            if (response != null && (response.message_code == TWO_FACTOR_REQUIRED || !string.IsNullOrEmpty(response.challenge_token)))
            {
                this.pendingUserId = response.user_id;
                this.pendingChallengeToken = response.challenge_token;
                this.pendingUsername = username;
                return $"{TWO_FACTOR_REQUIRED}: call VerifyTwoFactor(code), then call this again.";
            }

            return await this.FinishLoginAsync(response, username);
        }

        private async Task<string> VerifyTwoFactorAsync(string code)
        {
            if (!this.IsTwoFactorPending)
                return "No two-factor login is pending.";
            if (string.IsNullOrWhiteSpace(code))
                return "Authenticator code is required.";

            string body = JsonUtility.ToJson(new TwoFactorLoginRequest
            {
                user_id = this.pendingUserId,
                challenge_token = this.pendingChallengeToken,
                code = code.Trim(),
            });
            HttpResult result = await this.SendAsync("POST", "/api/v1/auth/2fa/verify", body, false);
            if (!IsSuccess(result))
                return DescribeError(result);

            string username = this.pendingUsername;
            this.pendingUserId = "";
            this.pendingChallengeToken = "";
            this.pendingUsername = "";
            return await this.FinishLoginAsync(JsonUtility.FromJson<LoginResponse>(result.Body), username);
        }

        /// <summary>Keeps the studio tokens in memory and reads their item permissions. Returns an error, or null on success.</summary>
        private async Task<string> FinishLoginAsync(LoginResponse response, string username)
        {
            if (response == null || string.IsNullOrEmpty(response.access_token))
                return "Login response has no access token.";

            this.studioAccessToken = response.access_token;
            this.studioRefreshToken = response.refresh_token ?? "";
            this.studioUsername = username;
            await this.LoadPermissionsAsync();
            return null;
        }

        /// <summary>
        /// GET /api/v1/games/{game_id}/permissions/me. Accounts that are not studio members get
        /// 403 STUDIO_MEMBER_REQUIRED, which means no item permissions.
        /// </summary>
        private async Task LoadPermissionsAsync()
        {
            this.permissionsChecked = false;
            this.canCreate = false;
            this.canUpdate = false;

            string gameId = this.EnvGameId;
            this.permissionsGameId = gameId;
            if (string.IsNullOrEmpty(gameId))
                return;

            HttpResult result = await this.SendAsync("GET", $"/api/v1/games/{gameId}/permissions/me", null, true);
            if (result.Status == 403)
            {
                this.permissionsChecked = true;
                return;
            }
            if (!IsSuccess(result))
                return;

            try
            {
                JArray permissions = JObject.Parse(result.Body)["data"]?["permissions"] as JArray;
                if (permissions != null)
                {
                    foreach (JToken permission in permissions)
                    {
                        string name = (string)permission;
                        if (name == PERMISSION_CREATE) this.canCreate = true;
                        if (name == PERMISSION_UPDATE) this.canUpdate = true;
                    }
                }
                this.permissionsChecked = true;
            }
            catch (Exception)
            {
                // Unknown response: leave permissions unchecked so calls still reach the server.
            }
        }

        private async Task<bool> RefreshAsync()
        {
            if (string.IsNullOrEmpty(this.studioRefreshToken))
                return false;

            string body = JsonUtility.ToJson(new RefreshTokenRequest { refresh_token = this.studioRefreshToken });
            HttpResult result = await this.SendAsync("POST", "/api/v1/auth/refresh", body, false);
            LoginResponse response = IsSuccess(result) ? JsonUtility.FromJson<LoginResponse>(result.Body) : null;
            if (response == null || string.IsNullOrEmpty(response.access_token))
                return false;

            this.studioAccessToken = response.access_token;
            if (!string.IsNullOrEmpty(response.refresh_token))
                this.studioRefreshToken = response.refresh_token;
            return true;
        }

        private async Task<(ItemDefinitionData, string)> SendItemAsync(string method, string itemDefUuid, ItemDefinitionInput input)
        {
            bool isRead = method == "GET";
            if (input == null && !isRead)
                return (null, "Item definition input is required.");
            if (SaiServer.Instance == null)
                return (null, "SaiServer not found in the open scene.");

            string gameId = this.EnvGameId;
            if (string.IsNullOrEmpty(gameId))
                return (null, "Set GAME_ID in .env first.");

            string body = null;
            try
            {
                if (!isRead)
                    body = BuildItemJson(input);
            }
            catch (Exception exception)
            {
                return (null, $"Invalid base_stats or metadata JSON: {exception.Message}");
            }

            if (!this.HasStudioToken)
            {
                string loginError = await this.LoginAsync();
                if (loginError != null)
                    return (null, loginError);
            }

            if (this.permissionsGameId != gameId)
                await this.LoadPermissionsAsync();

            bool isCreate = string.IsNullOrEmpty(itemDefUuid);
            if (!isRead && this.permissionsChecked && (isCreate ? !this.canCreate : !this.canUpdate))
                return (null, $"No permission: this account does not have {(isCreate ? PERMISSION_CREATE : PERMISSION_UPDATE)} on this game.");

            string endpoint = $"/api/v1/games/{gameId}/items";
            if (!string.IsNullOrEmpty(itemDefUuid))
                endpoint += "/" + UnityWebRequest.EscapeURL(itemDefUuid);

            HttpResult result = default;
            bool refreshed = false;
            int rateLimitRetries = 0;
            while (true)
            {
                result = await this.SendAsync(method, endpoint, body, true);

                if (result.Status == 429 && rateLimitRetries < MAX_RATE_LIMIT_RETRIES)
                {
                    rateLimitRetries++;
                    await Task.Delay(TimeSpan.FromSeconds(ParseRetryAfter(result.RetryAfter)));
                    continue;
                }

                if (result.Status == 401 && !refreshed)
                {
                    refreshed = true;
                    if (await this.RefreshAsync() || await this.LoginAsync() == null)
                        continue;
                }

                break;
            }

            if (!IsSuccess(result))
                return (null, DescribeError(result));

            ItemDefinitionData definition = ParseItem(result.Body);
            if (definition == null || string.IsNullOrEmpty(definition.id))
                return (null, "Response has no item definition.");

            if (SaiServer.Instance.ItemDefinitions != null)
                SaiServer.Instance.ItemDefinitions.Cache(definition);
            return (definition, null);
        }

        private async Task<HttpResult> SendAsync(string method, string endpoint, string body, bool authorized)
        {
            string url = ResolveBaseUrl(SaiServer.Instance) + endpoint;

            using (UnityWebRequest request = new UnityWebRequest(url, method))
            {
                if (body != null)
                    request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
                request.downloadHandler = new DownloadHandlerBuffer();
                request.timeout = REQUEST_TIMEOUT_SECONDS;
                if (Uri.TryCreate(url, UriKind.Absolute, out Uri uri) && uri.IsLoopback)
                    request.certificateHandler = new AllowAllCertificateHandler();

                request.SetRequestHeader("Content-Type", "application/json");
                request.SetRequestHeader(SaiServer.CLIENT_ID_HEADER, STUDIO_CLIENT_ID);
                request.SetRequestHeader(SaiServer.CLIENT_VERSION_HEADER, $"{SaiServer.CLIENT_NAME}/{SaiServer.PACKAGE_VERSION}");
                if (authorized)
                    request.SetRequestHeader("Authorization", $"Bearer {this.studioAccessToken}");

                TaskCompletionSource<bool> done = new TaskCompletionSource<bool>();
                request.SendWebRequest().completed += _ => done.TrySetResult(true);
                await done.Task;

                bool networkFailed = request.result == UnityWebRequest.Result.ConnectionError ||
                                     request.result == UnityWebRequest.Result.DataProcessingError;
                return new HttpResult
                {
                    Status = request.responseCode,
                    Body = request.downloadHandler?.text ?? "",
                    RetryAfter = request.GetResponseHeader("Retry-After"),
                    NetworkError = networkFailed ? request.error : null,
                };
            }
        }

        private static string ResolveBaseUrl(SaiServer server)
        {
            if (!Application.isPlaying && EditModeBaseUrlResolver != null)
                return EditModeBaseUrlResolver(server);
            return server.BaseUrl;
        }

        private static string BuildItemJson(ItemDefinitionInput input)
        {
            JObject json = new JObject
            {
                ["item_code"] = input.item_code ?? "",
                ["name"] = input.name ?? "",
                ["description"] = input.description ?? "",
                ["category"] = input.category ?? "",
                ["rarity"] = input.rarity ?? "",
                ["is_stackable"] = input.is_stackable,
                ["grid_width"] = input.grid_width,
                ["grid_height"] = input.grid_height,
            };
            if (input.max_stack_size > 0)
                json["max_stack_size"] = input.max_stack_size;
            if (input.max_owned_quantity > 0)
                json["max_owned_quantity"] = input.max_owned_quantity;
            if (!string.IsNullOrWhiteSpace(input.base_stats))
                json["base_stats"] = JObject.Parse(input.base_stats);
            if (!string.IsNullOrWhiteSpace(input.metadata))
                json["metadata"] = JObject.Parse(input.metadata);
            return json.ToString(Newtonsoft.Json.Formatting.None);
        }

        private static ItemDefinitionData ParseItem(string body)
        {
            string itemJson = JObject.Parse(body)["item"]?.ToString(Newtonsoft.Json.Formatting.None);
            if (string.IsNullOrEmpty(itemJson))
                return null;
            return JsonUtility.FromJson<ItemDefinitionData>(InventoryJsonHelper.StringifyObjectFields(itemJson));
        }

        private static bool IsSuccess(HttpResult result)
        {
            return result.NetworkError == null && result.Status >= 200 && result.Status < 300;
        }

        private static string DescribeError(HttpResult result)
        {
            if (result.NetworkError != null)
                return $"Network error: {result.NetworkError}";

            string message = result.Body;
            try
            {
                JObject json = JObject.Parse(result.Body);
                string error = (string)json["error"];
                string detail = (string)json["message"];
                string code = (string)json["message_code"];
                message = string.IsNullOrEmpty(detail) || detail == error ? error : $"{error}: {detail}";
                if (!string.IsNullOrEmpty(code))
                    message = $"{code} {message}";
            }
            catch (Exception)
            {
                // Keep the raw body when it is not JSON.
            }
            return $"HTTP {result.Status}: {message}";
        }

        private static float ParseRetryAfter(string value)
        {
            return float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float seconds) && seconds > 0
                ? seconds
                : 1f;
        }
#endif
    }
}
