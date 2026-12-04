using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;

namespace SaiGame.Services
{
    /// <summary>
    /// Studio sign-in shared by the writers (ItemDefinitionWriter, EntityDefinitionWriter, EntityPoolWriter).
    /// Signs the .env USERNAME and PASSWORD in as a studio client and keeps the studio token in memory only,
    /// so a login, 2FA verify or logout from any writer applies to all of them. SaiAuth is not used.
    /// Works in Edit mode and Play mode inside the Unity Editor; a built player gets an error instead.
    /// </summary>
    public static class StudioSession
    {
        public const string STUDIO_CLIENT_ID = "sai-server";
        public const string EDITOR_ONLY_ERROR = "Definition writers work only in the Unity Editor.";
        private const string TWO_FACTOR_REQUIRED = "TWO_FACTOR_REQUIRED";
        private const int REQUEST_TIMEOUT_SECONDS = 30;
        private const int MAX_RATE_LIMIT_RETRIES = 5;

        /// <summary>Edit mode only: resolves the server URL the way Play mode will (.env included). Set by the editor.</summary>
        public static Func<SaiServer, string> EditModeBaseUrlResolver;
        /// <summary>Read GAME_ID / USERNAME / PASSWORD from .env. Set by the editor.</summary>
        public static Func<string> EnvGameIdReader;
        public static Func<string> EnvUsernameReader;
        public static Func<string> EnvPasswordReader;

        /// <summary>Raised when the token, the pending 2FA state or the permissions change.</summary>
        public static event Action Changed;

        private static string accessToken = "";
        private static string username = "";
        private static string pendingChallengeToken = "";
        private static bool permissionsChecked;
        private static string permissionsGameId = "";
        private static readonly HashSet<string> permissions = new HashSet<string>();
#if UNITY_EDITOR
        private static string refreshToken = "";
        private static string pendingUserId = "";
        private static string pendingUsername = "";
#endif

        /// <summary>GAME_ID from .env, or empty.</summary>
        public static string EnvGameId => EnvGameIdReader?.Invoke() ?? "";
        public static bool HasGameId => !string.IsNullOrEmpty(EnvGameId);
        /// <summary>USERNAME from .env, or empty.</summary>
        public static string EnvUsername => EnvUsernameReader?.Invoke() ?? "";
        public static bool HasUsername => !string.IsNullOrEmpty(EnvUsername);
        public static bool HasPassword => !string.IsNullOrEmpty(EnvPasswordReader?.Invoke());
        /// <summary>True when a studio token exists for the USERNAME currently in .env.</summary>
        public static bool HasStudioToken => !string.IsNullOrEmpty(accessToken) && EnvUsername == username;
        /// <summary>True once the studio token's permissions on the .env game were read from the server.</summary>
        public static bool PermissionsChecked => HasStudioToken && permissionsChecked && permissionsGameId == EnvGameId;
        /// <summary>True when the studio sign-in waits for an authenticator code. Call VerifyTwoFactor.</summary>
        public static bool IsTwoFactorPending => !string.IsNullOrEmpty(pendingChallengeToken);

        /// <summary>True when the permission was granted on the .env game. False until PermissionsChecked.</summary>
        public static bool HasPermission(string permission)
        {
            return PermissionsChecked && permissions.Contains(permission);
        }

        /// <summary>Signs the .env USERNAME and PASSWORD in as a studio client.</summary>
        public static void Login(Action onSuccess, Action onTwoFactorRequired, Action<string> onError)
        {
#if UNITY_EDITOR
            _ = LoginAndReport(onSuccess, onTwoFactorRequired, onError);
#else
            onError?.Invoke(EDITOR_ONLY_ERROR);
#endif
        }

        /// <summary>Completes a studio sign-in that needs an authenticator code.</summary>
        public static void VerifyTwoFactor(string code, Action onSuccess, Action<string> onError)
        {
#if UNITY_EDITOR
            _ = VerifyTwoFactorAndReport(code, onSuccess, onError);
#else
            onError?.Invoke(EDITOR_ONLY_ERROR);
#endif
        }

        /// <summary>Forgets the studio token kept in memory.</summary>
        public static void Logout()
        {
            accessToken = "";
            username = "";
            pendingChallengeToken = "";
            permissionsChecked = false;
            permissions.Clear();
#if UNITY_EDITOR
            refreshToken = "";
            pendingUserId = "";
            pendingUsername = "";
#endif
            Changed?.Invoke();
        }

#if UNITY_EDITOR
        public struct HttpResult
        {
            public long Status;
            public string Body;
            public string RetryAfter;
            public string NetworkError;
        }

        /// <summary>
        /// Signs in when needed, reads permissions for the .env game, then sends an authorized request.
        /// When requiredPermission is set and the permissions are known, a missing permission returns an error without a call.
        /// Retries on 429 and refreshes or signs in again once on 401. Returns the result, or an error.
        /// </summary>
        public static async Task<(HttpResult, string)> SendAuthorizedAsync(string method, string endpoint, string body, string requiredPermission = null)
        {
            if (!HasStudioToken)
            {
                string loginError = await LoginAsync();
                if (loginError != null)
                    return (default, loginError);
            }

            if (permissionsGameId != EnvGameId)
                await LoadPermissionsAsync();

            if (!string.IsNullOrEmpty(requiredPermission) && PermissionsChecked && !permissions.Contains(requiredPermission))
                return (default, $"No permission: this account does not have {requiredPermission} on this game.");

            HttpResult result;
            bool refreshed = false;
            int rateLimitRetries = 0;
            while (true)
            {
                result = await SendAsync(method, endpoint, body, true);

                if (result.Status == 429 && rateLimitRetries < MAX_RATE_LIMIT_RETRIES)
                {
                    rateLimitRetries++;
                    await Task.Delay(TimeSpan.FromSeconds(ParseRetryAfter(result.RetryAfter)));
                    continue;
                }

                if (result.Status == 401 && !refreshed)
                {
                    refreshed = true;
                    if (await RefreshAsync() || await LoginAsync() == null)
                        continue;
                }

                break;
            }

            return IsSuccess(result) ? (result, null) : (result, DescribeError(result));
        }

        private static async Task LoginAndReport(Action onSuccess, Action onTwoFactorRequired, Action<string> onError)
        {
            string error = await LoginAsync();
            if (error == null)
                onSuccess?.Invoke();
            else if (IsTwoFactorPending)
                onTwoFactorRequired?.Invoke();
            else
                onError?.Invoke(error);
        }

        private static async Task VerifyTwoFactorAndReport(string code, Action onSuccess, Action<string> onError)
        {
            string error = await VerifyTwoFactorAsync(code);
            if (error == null)
                onSuccess?.Invoke();
            else
                onError?.Invoke(error);
        }

        private static async Task<string> LoginAsync()
        {
            Logout();
            if (SaiServer.Instance == null)
                return "SaiServer not found in the open scene.";
            if (!HasUsername || !HasPassword)
                return "Set USERNAME and PASSWORD in .env first.";

            string user = EnvUsername;
            string body = JsonUtility.ToJson(new LoginRequest { username = user, password = EnvPasswordReader() });
            HttpResult result = await SendAsync("POST", "/api/v1/auth/login", body, false);
            if (!IsSuccess(result))
                return "Login failed. " + DescribeError(result);

            LoginResponse response = JsonUtility.FromJson<LoginResponse>(result.Body);
            if (response != null && (response.message_code == TWO_FACTOR_REQUIRED || !string.IsNullOrEmpty(response.challenge_token)))
            {
                pendingUserId = response.user_id;
                pendingChallengeToken = response.challenge_token;
                pendingUsername = user;
                Changed?.Invoke();
                return $"{TWO_FACTOR_REQUIRED}: call VerifyTwoFactor(code), then call this again.";
            }

            return await FinishLoginAsync(response, user);
        }

        private static async Task<string> VerifyTwoFactorAsync(string code)
        {
            if (!IsTwoFactorPending)
                return "No two-factor login is pending.";
            if (string.IsNullOrWhiteSpace(code))
                return "Authenticator code is required.";

            string body = JsonUtility.ToJson(new TwoFactorLoginRequest
            {
                user_id = pendingUserId,
                challenge_token = pendingChallengeToken,
                code = code.Trim(),
            });
            HttpResult result = await SendAsync("POST", "/api/v1/auth/2fa/verify", body, false);
            if (!IsSuccess(result))
                return DescribeError(result);

            string user = pendingUsername;
            pendingUserId = "";
            pendingChallengeToken = "";
            pendingUsername = "";
            return await FinishLoginAsync(JsonUtility.FromJson<LoginResponse>(result.Body), user);
        }

        /// <summary>Keeps the studio tokens in memory and reads their permissions. Returns an error, or null on success.</summary>
        private static async Task<string> FinishLoginAsync(LoginResponse response, string user)
        {
            if (response == null || string.IsNullOrEmpty(response.access_token))
                return "Login response has no access token.";

            accessToken = response.access_token;
            refreshToken = response.refresh_token ?? "";
            username = user;
            await LoadPermissionsAsync();
            return null;
        }

        /// <summary>
        /// GET /api/v1/games/{game_id}/permissions/me. Accounts that are not studio members get
        /// 403 STUDIO_MEMBER_REQUIRED, which means no permissions.
        /// </summary>
        private static async Task LoadPermissionsAsync()
        {
            permissionsChecked = false;
            permissions.Clear();

            string gameId = EnvGameId;
            permissionsGameId = gameId;
            if (string.IsNullOrEmpty(gameId))
            {
                Changed?.Invoke();
                return;
            }

            HttpResult result = await SendAsync("GET", $"/api/v1/games/{gameId}/permissions/me", null, true);
            if (result.Status == 403)
                permissionsChecked = true;
            else if (IsSuccess(result))
            {
                try
                {
                    if (JObject.Parse(result.Body)["data"]?["permissions"] is JArray granted)
                    {
                        foreach (JToken permission in granted)
                            permissions.Add((string)permission);
                    }
                    permissionsChecked = true;
                }
                catch (Exception)
                {
                    // Unknown response: leave permissions unchecked so calls still reach the server.
                }
            }
            Changed?.Invoke();
        }

        private static async Task<bool> RefreshAsync()
        {
            if (string.IsNullOrEmpty(refreshToken))
                return false;

            string body = JsonUtility.ToJson(new RefreshTokenRequest { refresh_token = refreshToken });
            HttpResult result = await SendAsync("POST", "/api/v1/auth/refresh", body, false);
            LoginResponse response = IsSuccess(result) ? JsonUtility.FromJson<LoginResponse>(result.Body) : null;
            if (response == null || string.IsNullOrEmpty(response.access_token))
                return false;

            accessToken = response.access_token;
            if (!string.IsNullOrEmpty(response.refresh_token))
                refreshToken = response.refresh_token;
            return true;
        }

        private static async Task<HttpResult> SendAsync(string method, string endpoint, string body, bool authorized)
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
                    request.SetRequestHeader("Authorization", $"Bearer {accessToken}");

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
