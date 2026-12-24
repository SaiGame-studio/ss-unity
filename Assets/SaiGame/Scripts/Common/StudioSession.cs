using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace SaiGame.Services
{
    /// <summary>
    /// Authorized requests shared by the writers (ItemDefinitionWriter, EntityDefinitionWriter, EntityPoolWriter).
    /// Uses the access token of the SaiAuth login on SaiServer, so the writers work only in Play mode after
    /// logging in with SaiAuth, on the SaiServer game. The writers have no login of their own.
    /// Works only inside the Unity Editor; a built player gets an error instead.
    /// </summary>
    public static class StudioSession
    {
        public const string EDITOR_ONLY_ERROR = "Definition writers work only in the Unity Editor.";
        public const string NOT_PLAYING_ERROR = "Enter Play mode and log in with SaiAuth first.";
        public const string NOT_LOGGED_IN_ERROR = "Log in with SaiAuth first.";
        public const string TWO_FACTOR_PENDING_ERROR = "Enter the SaiAuth 2FA code first: studio members with 2FA must verify it to sign in to the game.";
        private const int REQUEST_TIMEOUT_SECONDS = 30;
        private const int MAX_RATE_LIMIT_RETRIES = 5;

        /// <summary>Raised when the permissions change.</summary>
        public static event Action Changed;

        private static bool permissionsChecked;
        private static string permissionsKey = "";
        private static readonly HashSet<string> permissions = new HashSet<string>();

        /// <summary>The SaiServer game ID in Play mode, or empty: the game that definitions are written to.</summary>
        public static string GameId => Application.isPlaying && SaiServer.Instance != null ? SaiServer.Instance.GameId : "";
        public static bool HasGameId => !string.IsNullOrEmpty(GameId);
        /// <summary>True in Play mode once SaiAuth is logged in.</summary>
        public static bool IsLoggedIn => Application.isPlaying && SaiServer.Instance != null && SaiServer.Instance.IsAuthenticated;
        /// <summary>True once the SaiAuth user's permissions on the SaiServer game were read from the server.</summary>
        public static bool PermissionsChecked => IsLoggedIn && permissionsChecked && permissionsKey == CurrentPermissionsKey();

        /// <summary>True when the permission was granted on the SaiServer game. False until PermissionsChecked.</summary>
        public static bool HasPermission(string permission)
        {
            return PermissionsChecked && permissions.Contains(permission);
        }

        /// <summary>Permissions belong to one user on one game.</summary>
        private static string CurrentPermissionsKey()
        {
            UserData user = SaiServer.Instance != null && SaiServer.Instance.SaiAuth != null ? SaiServer.Instance.SaiAuth.CurrentUser : null;
            return user == null ? "" : $"{user.id}/{GameId}";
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
        /// Reads permissions for the SaiServer game when needed, then sends a request with the SaiAuth access token.
        /// When requiredPermission is set and the permissions are known, a missing permission returns an error without a call.
        /// Retries on 429. Returns the result, or an error.
        /// </summary>
        public static async Task<(HttpResult, string)> SendAuthorizedAsync(string method, string endpoint, string body, string requiredPermission = null)
        {
            string stateError = CheckState();
            if (stateError != null)
                return (default, stateError);

            if (permissionsKey != CurrentPermissionsKey())
                await LoadPermissionsAsync();

            if (!string.IsNullOrEmpty(requiredPermission) && PermissionsChecked && !permissions.Contains(requiredPermission))
                return (default, $"No permission: this account does not have {requiredPermission} on this game.");

            HttpResult result;
            int rateLimitRetries = 0;
            while (true)
            {
                result = await SendAsync(method, endpoint, body);

                if (result.Status == 429 && rateLimitRetries < MAX_RATE_LIMIT_RETRIES)
                {
                    rateLimitRetries++;
                    await Task.Delay(TimeSpan.FromSeconds(ParseRetryAfter(result.RetryAfter)));
                    continue;
                }

                break;
            }

            return IsSuccess(result) ? (result, null) : (result, DescribeError(result));
        }

        /// <summary>Returns an error when the writers cannot send yet, or null.</summary>
        private static string CheckState()
        {
            if (!Application.isPlaying)
                return NOT_PLAYING_ERROR;
            if (SaiServer.Instance == null)
                return "SaiServer not found in the open scene.";
            if (!HasGameId)
                return "Set the game ID on SaiServer first.";
            if (!IsLoggedIn)
                return SaiServer.Instance.SaiAuth != null && SaiServer.Instance.SaiAuth.RequiresTwoFactor
                    ? TWO_FACTOR_PENDING_ERROR
                    : NOT_LOGGED_IN_ERROR;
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
            permissionsKey = CurrentPermissionsKey();

            HttpResult result = await SendAsync("GET", $"/api/v1/games/{GameId}/permissions/me", null);
            if (result.Status == 403)
                permissionsChecked = true;
            else if (IsSuccess(result))
            {
                try
                {
                    SaiJson granted = SaiJson.Parse(result.Body)["data"]?["permissions"];
                    if (granted != null && granted.Kind == SaiJsonKind.Array)
                    {
                        foreach (SaiJson permission in granted.Items)
                            permissions.Add(permission.AsString);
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

        private static async Task<HttpResult> SendAsync(string method, string endpoint, string body)
        {
            SaiServer server = SaiServer.Instance;
            string url = server.BaseUrl + endpoint;

            using (UnityWebRequest request = new UnityWebRequest(url, method))
            {
                if (body != null)
                    request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
                request.downloadHandler = new DownloadHandlerBuffer();
                request.timeout = REQUEST_TIMEOUT_SECONDS;
                if (Uri.TryCreate(url, UriKind.Absolute, out Uri uri) && uri.IsLoopback)
                    request.certificateHandler = new AllowAllCertificateHandler();

                request.SetRequestHeader("Content-Type", "application/json");
                request.SetRequestHeader(SaiServer.CLIENT_ID_HEADER, server.GameId);
                request.SetRequestHeader(SaiServer.CLIENT_VERSION_HEADER, $"{SaiServer.CLIENT_NAME}/{SaiServer.PACKAGE_VERSION}");
                request.SetRequestHeader("Authorization", $"Bearer {server.AccessToken}");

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
                SaiJson json = SaiJson.ParseObject(result.Body);
                string error = json["error"]?.AsString;
                string detail = json["message"]?.AsString;
                string code = json["message_code"]?.AsString;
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
