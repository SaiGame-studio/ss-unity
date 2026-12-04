using System;
using System.Collections;
using UnityEngine;

namespace SaiGame.Services
{
    [DefaultExecutionOrder(-99)]
    public class GamerProgress : SaiBehaviour
    {
        public const string TwoFactorStatusEndpoint = "/api/v1/auth/2fa/status";

        // Events for other classes to listen to
        public event Action<GamerProgressData> OnCreateProgressSuccess;
        public event Action<string> OnCreateProgressFailure;
        public event Action<GamerProgressData> OnGetProgressSuccess;
        public event Action<string> OnGetProgressFailure;
        public event Action OnDeleteProgressSuccess;
        public event Action<string> OnDeleteProgressFailure;

        [Header("Auto Load Settings")]
        [SerializeField] protected bool autoLoadOnLogin = false;

        [Header("Current Progress Data")]
        [SerializeField] protected GamerProgressData currentProgress;
        [SerializeField, Tooltip("True only after progress data has been successfully created or loaded for this session.")]
        private bool isDataLoaded;

        [Header("Update Delta Values")]
        [SerializeField] protected int experienceDelta = 0;
        [SerializeField] protected int goldDelta = 0;
        [SerializeField][TextArea(3, 10)] protected string gameData = "{}";

        public GamerProgressData CurrentProgress => currentProgress;
        public bool IsDataLoaded => isDataLoaded && HasProgress;
        public bool HasProgress => currentProgress != null && !string.IsNullOrEmpty(currentProgress.id);

        private TwoFactorStatusResponse twoFactorStatus;
        private string twoFactorStatusToken;

        // Result of CheckTwoFactorStatus for the current session; null until checked. UI hint only, the server still enforces 2FA.
        public TwoFactorStatusResponse TwoFactorStatus => SaiServer.Instance != null
            && SaiServer.Instance.IsAuthenticated && SaiServer.Instance.AccessToken == twoFactorStatusToken
            ? twoFactorStatus : null;
        public bool IsTwoFactorStatusChecked => TwoFactorStatus != null;
        // The server always asks for a code to clear progress when 2FA is enabled, even right after a 2FA login.
        public bool RequiresTwoFactorToClear => TwoFactorStatus != null && TwoFactorStatus.enabled;

        // True when progress is loaded, 2FA status was checked, and a code is given if the server requires one.
        public bool CanClearProgress(string twoFactorCode)
        {
            return IsDataLoaded && IsTwoFactorStatusChecked
                && (!RequiresTwoFactorToClear || !string.IsNullOrWhiteSpace(twoFactorCode));
        }

        protected override void Awake()
        {
            this.isDataLoaded = false;
            base.Awake();
        }

        protected override void LoadComponents()
        {
            base.LoadComponents();
            this.RegisterLoginListener();
            this.RegisterLogoutListener();
        }

        protected virtual void RegisterLoginListener()
        {
            if (SaiServer.Instance == null) return;

            if (SaiServer.Instance.SaiAuth != null)
            {
                SaiServer.Instance.SaiAuth.OnLoginSuccess -= HandleLoginSuccess;
                SaiServer.Instance.SaiAuth.OnLoginSuccess += HandleLoginSuccess;
            }
            if (SaiServer.Instance.GoogleBackendLogin != null)
            {
                SaiServer.Instance.GoogleBackendLogin.OnLoginSuccess -= HandleLoginSuccess;
                SaiServer.Instance.GoogleBackendLogin.OnLoginSuccess += HandleLoginSuccess;
            }
        }

        protected virtual void RegisterLogoutListener()
        {
            if (SaiServer.Instance?.SaiAuth == null) return;

            SaiServer.Instance.SaiAuth.OnLogoutSuccess -= HandleLogoutSuccess;
            SaiServer.Instance.SaiAuth.OnLogoutSuccess += HandleLogoutSuccess;
        }

        protected virtual void OnDestroy()
        {
            if (SaiServer.Instance?.SaiAuth != null)
            {
                SaiServer.Instance.SaiAuth.OnLoginSuccess -= HandleLoginSuccess;
                SaiServer.Instance.SaiAuth.OnLogoutSuccess -= HandleLogoutSuccess;
            }
            if (SaiServer.Instance?.GoogleBackendLogin != null)
            {
                SaiServer.Instance.GoogleBackendLogin.OnLoginSuccess -= HandleLoginSuccess;
            }
        }

        protected virtual void HandleLoginSuccess(LoginResponse response)
        {
            this.isDataLoaded = false;
            this.twoFactorStatus = null;
            this.currentProgress = null;
            if (!autoLoadOnLogin) return;

            if (SaiServer.Instance != null && SaiServer.Instance.ShowDebug)
                Debug.Log("Auto-loading progress after successful login...");

            GetProgress(
                progress =>
                {
                    if (SaiServer.Instance != null && SaiServer.Instance.ShowDebug)
                        Debug.Log($"Progress auto-loaded: Level {progress.level}, XP {progress.experience}, Gold {progress.gold}");
                },
                error =>
                {
                    if (SaiServer.Instance != null && SaiServer.Instance.ShowDebug)
                        Debug.LogWarning($"Auto-load progress failed: {error}");
                }
            );
        }

        protected virtual void HandleLogoutSuccess()
        {
            if (SaiServer.Instance != null && SaiServer.Instance.ShowDebug)
                Debug.Log("[GamerProgress] Logout successful, clearing progress data...");

            ClearLocalProgress();

            if (SaiServer.Instance != null && SaiServer.Instance.ShowDebug)
                Debug.Log("[GamerProgress] Progress data cleared successfully");
        }

        private string ExtractGameDataFromJson(string jsonResponse)
        {
            int dataIndex = jsonResponse.IndexOf("\"game_data\"");
            if (dataIndex == -1) return "{}";

            int colonIndex = jsonResponse.IndexOf(':', dataIndex);
            if (colonIndex == -1) return "{}";

            int startIndex = colonIndex + 1;
            while (startIndex < jsonResponse.Length && char.IsWhiteSpace(jsonResponse[startIndex]))
                startIndex++;

            if (startIndex >= jsonResponse.Length) return "{}";

            char firstChar = jsonResponse[startIndex];
            int endIndex = startIndex;

            if (firstChar == '{')
            {
                int braceCount = 1;
                endIndex++;
                while (endIndex < jsonResponse.Length && braceCount > 0)
                {
                    if (jsonResponse[endIndex] == '{') braceCount++;
                    else if (jsonResponse[endIndex] == '}') braceCount--;
                    endIndex++;
                }
                return jsonResponse.Substring(startIndex, endIndex - startIndex);
            }
            else if (firstChar == '"')
            {
                endIndex++;
                while (endIndex < jsonResponse.Length && jsonResponse[endIndex] != '"')
                {
                    if (jsonResponse[endIndex] == '\\') endIndex++;
                    endIndex++;
                }
                endIndex++;
                return jsonResponse.Substring(startIndex, endIndex - startIndex);
            }

            return "{}";
        }

        private string FormatJsonString(string jsonString)
        {
            if (string.IsNullOrEmpty(jsonString) || jsonString == "{}") return "{}";

            try
            {
                int indent = 0;
                System.Text.StringBuilder formatted = new System.Text.StringBuilder();
                bool inString = false;
                bool escaped = false;

                foreach (char c in jsonString)
                {
                    if (escaped)
                    {
                        formatted.Append(c);
                        escaped = false;
                        continue;
                    }

                    if (c == '\\' && inString)
                    {
                        formatted.Append(c);
                        escaped = true;
                        continue;
                    }

                    if (c == '\"')
                    {
                        inString = !inString;
                        formatted.Append(c);
                        continue;
                    }

                    if (inString)
                    {
                        formatted.Append(c);
                        continue;
                    }

                    switch (c)
                    {
                        case '{':
                        case '[':
                            formatted.Append(c);
                            formatted.Append("\n");
                            indent++;
                            formatted.Append(new string(' ', indent * 2));
                            break;
                        case '}':
                        case ']':
                            formatted.Append("\n");
                            indent--;
                            formatted.Append(new string(' ', indent * 2));
                            formatted.Append(c);
                            break;
                        case ',':
                            formatted.Append(c);
                            formatted.Append("\n");
                            formatted.Append(new string(' ', indent * 2));
                            break;
                        case ':':
                            formatted.Append(c);
                            formatted.Append(' ');
                            break;
                        default:
                            if (!char.IsWhiteSpace(c))
                                formatted.Append(c);
                            break;
                    }
                }

                return formatted.ToString();
            }
            catch (System.Exception)
            {
                return jsonString;
            }
        }

        public void CreateProgress(System.Action<GamerProgressData> onSuccess = null, System.Action<string> onError = null)
        {
            if (SaiServer.Instance != null && SaiServer.Instance.ShowButtonsLog)
                Debug.Log("<color=#00FFFF><b>[GamerProgress] ► Create Progress</b></color>", gameObject);
            if (SaiServer.Instance == null)
            {
                onError?.Invoke("SaiServer not found!");
                return;
            }

            if (!SaiServer.Instance.IsAuthenticated)
            {
                onError?.Invoke("Not authenticated! Please login first.");
                return;
            }

            StartCoroutine(CreateProgressCoroutine(onSuccess, onError));
        }

        private IEnumerator CreateProgressCoroutine(System.Action<GamerProgressData> onSuccess, System.Action<string> onError)
        {
            string gameId = SaiServer.Instance.GameId;
            string endpoint = $"/api/v1/games/{gameId}/gamer-progress";

            string userId = SaiServer.Instance.CurrentUser?.id ?? "";

            // Ensure game_data is valid JSON
            string gameDataJson = string.IsNullOrEmpty(this.gameData) ? "{}" : this.gameData;

            // Manually construct JSON to avoid escaping game_data
            string jsonData = $@"{{
    ""user_id"": ""{userId}"",
    ""game_id"": ""{gameId}"",
    ""experience"": 0,
    ""gold"": 0,
    ""game_data"": {gameDataJson}
}}";

            yield return SaiServer.Instance.PostRequest(endpoint, jsonData,
                response =>
                {
                    try
                    {
                        string gameDataJson = ExtractGameDataFromJson(response);

                        // The server returns the progress object itself (201 when created, 200 when it already exists).
                        GamerProgressData progress = JsonUtility.FromJson<GamerProgressData>(response);
                        this.currentProgress = progress;
                        this.isDataLoaded = this.HasProgress;
                        if (!this.isDataLoaded)
                            throw new InvalidOperationException("GamerProgress response does not contain valid progress data.");

                        if (this.currentProgress != null)
                            this.currentProgress.game_data = gameDataJson;

                        OnCreateProgressSuccess?.Invoke(progress);
                        if (SaiServer.Instance != null && SaiServer.Instance.ShowCallbackLog)
                            Debug.Log("<color=#66CCFF>[GamerProgress] CreateProgress</color> → <b><color=#00FF88>onSuccess</color></b> callback | GamerProgress.cs › CreateProgressCoroutine");
                        onSuccess?.Invoke(progress);
                    }
                    catch (System.Exception e)
                    {
                        string errorMsg = $"Parse create progress response error: {e.Message}";
                        OnCreateProgressFailure?.Invoke(errorMsg);
                        if (SaiServer.Instance != null && SaiServer.Instance.ShowCallbackLog)
                            Debug.LogWarning($"<color=#66CCFF>[GamerProgress] CreateProgress</color> → <b><color=#FF4444>onError</color></b> callback (parse) | GamerProgress.cs › CreateProgressCoroutine | {errorMsg}");
                        onError?.Invoke(errorMsg);
                    }
                },
                error =>
                {
                    OnCreateProgressFailure?.Invoke(error);
                    if (SaiServer.Instance != null && SaiServer.Instance.ShowCallbackLog)
                        Debug.LogWarning($"<color=#66CCFF>[GamerProgress] CreateProgress</color> → <b><color=#FF4444>onError</color></b> callback (network) | GamerProgress.cs › CreateProgressCoroutine | {error}");
                    onError?.Invoke(error);
                }
            );
        }

        public void GetProgress(System.Action<GamerProgressData> onSuccess = null, System.Action<string> onError = null)
        {
            if (SaiServer.Instance != null && SaiServer.Instance.ShowButtonsLog)
                Debug.Log("<color=#00FF88><b>[GamerProgress] ► Get Progress</b></color>", gameObject);
            if (SaiServer.Instance == null)
            {
                onError?.Invoke("SaiServer not found!");
                return;
            }

            if (!SaiServer.Instance.IsAuthenticated)
            {
                onError?.Invoke("Not authenticated! Please login first.");
                return;
            }

            StartCoroutine(GetProgressCoroutine(onSuccess, onError));
        }

        private IEnumerator GetProgressCoroutine(System.Action<GamerProgressData> onSuccess, System.Action<string> onError)
        {
            string gameId = SaiServer.Instance.GameId;
            string endpoint = $"/api/v1/games/{gameId}/my-gamer-progress";

            yield return SaiServer.Instance.GetRequest(endpoint,
                response =>
                {
                    try
                    {
                        string gameDataJson = ExtractGameDataFromJson(response);

                        GamerProgressData progress = JsonUtility.FromJson<GamerProgressData>(response);
                        this.currentProgress = progress;
                        this.isDataLoaded = this.HasProgress;
                        if (!this.isDataLoaded)
                            throw new InvalidOperationException("GamerProgress response does not contain valid progress data.");

                        if (this.currentProgress != null)
                        {
                            this.currentProgress.game_data = gameDataJson;

                            if (!string.IsNullOrEmpty(gameDataJson) && gameDataJson != "{}")
                            {
                                this.gameData = FormatJsonString(gameDataJson);
                            }
                        }

                        if (SaiServer.Instance != null && SaiServer.Instance.ShowDebug)
                            Debug.Log($"Progress loaded: Level {progress.level}, XP {progress.experience}, Gold {progress.gold}, Game Data: {progress.game_data}");

                        OnGetProgressSuccess?.Invoke(progress);
                        if (SaiServer.Instance != null && SaiServer.Instance.ShowCallbackLog)
                            Debug.Log("<color=#66CCFF>[GamerProgress] GetProgress</color> → <b><color=#00FF88>onSuccess</color></b> callback | GamerProgress.cs › GetProgressCoroutine");
                        onSuccess?.Invoke(progress);
                    }
                    catch (System.Exception e)
                    {
                        string errorMsg = $"Parse get progress response error: {e.Message}";
                        OnGetProgressFailure?.Invoke(errorMsg);
                        if (SaiServer.Instance != null && SaiServer.Instance.ShowCallbackLog)
                            Debug.LogWarning($"<color=#66CCFF>[GamerProgress] GetProgress</color> → <b><color=#FF4444>onError</color></b> callback (parse) | GamerProgress.cs › GetProgressCoroutine | {errorMsg}");
                        onError?.Invoke(errorMsg);
                    }
                },
                error =>
                {
                    OnGetProgressFailure?.Invoke(error);
                    if (SaiServer.Instance != null && SaiServer.Instance.ShowCallbackLog)
                        Debug.LogWarning($"<color=#66CCFF>[GamerProgress] GetProgress</color> → <b><color=#FF4444>onError</color></b> callback (network) | GamerProgress.cs › GetProgressCoroutine | {error}");
                    onError?.Invoke(error);
                }
            );
        }

        public void UpdateProgress(int experienceDelta, int goldDelta, string newGameData = null, System.Action<GamerProgressData> onSuccess = null, System.Action<string> onError = null)
        {
            if (SaiServer.Instance != null && SaiServer.Instance.ShowButtonsLog)
                Debug.Log("<color=#FFD700><b>[GamerProgress] ► Update Progress</b></color>", gameObject);
            if (!this.IsDataLoaded)
            {
                const string error = "Call GamerProgress.CreateProgress or GamerProgress.GetProgress first and successfully load GamerProgress data before updating progress.";
                Debug.LogError(error, gameObject);
                onError?.Invoke(error);
                return;
            }

            StartCoroutine(UpdateProgressCoroutine(experienceDelta, goldDelta, newGameData, onSuccess, onError));
        }

        private IEnumerator UpdateProgressCoroutine(int experienceDelta, int goldDelta, string newGameData, System.Action<GamerProgressData> onSuccess, System.Action<string> onError)
        {
            string endpoint = $"/api/v1/gamer-progress/{currentProgress.id}";

            // Use provided newGameData, or fallback to Inspector gameData field, or use current progress data, or default to {}
            string gameDataJson = !string.IsNullOrEmpty(newGameData) ? newGameData :
                                  !string.IsNullOrEmpty(this.gameData) ? this.gameData :
                                  !string.IsNullOrEmpty(currentProgress.game_data) ? currentProgress.game_data :
                                  "{}";

            // Manually construct JSON to avoid escaping game_data
            string jsonData = $@"{{
    ""experience_delta"": {experienceDelta},
    ""gold_delta"": {goldDelta},
    ""game_data"": {gameDataJson}
}}";

            if (SaiServer.Instance != null && SaiServer.Instance.ShowDebug)
            {
                Debug.Log($"Updating progress with deltas - XP: +{experienceDelta}, Gold: +{goldDelta}");
                Debug.Log($"Request JSON: {jsonData}");
            }

            yield return SaiServer.Instance.PatchRequest(endpoint, jsonData,
                response =>
                {
                    try
                    {
                        string gameDataJson = ExtractGameDataFromJson(response);

                        GamerProgressData updatedProgress = JsonUtility.FromJson<GamerProgressData>(response);
                        this.currentProgress = updatedProgress;
                        this.isDataLoaded = this.HasProgress;
                        if (!this.isDataLoaded)
                            throw new InvalidOperationException("GamerProgress response does not contain valid progress data.");

                        if (this.currentProgress != null)
                            this.currentProgress.game_data = gameDataJson;

                        if (SaiServer.Instance != null && SaiServer.Instance.ShowDebug)
                            Debug.Log($"Progress updated successfully! New values - Level: {updatedProgress.level}, XP: {updatedProgress.experience}, Gold: {updatedProgress.gold}");

                        if (SaiServer.Instance != null && SaiServer.Instance.ShowCallbackLog)
                            Debug.Log("<color=#66CCFF>[GamerProgress] UpdateProgress</color> → <b><color=#00FF88>onSuccess</color></b> callback | GamerProgress.cs › UpdateProgressCoroutine");
                        onSuccess?.Invoke(updatedProgress);
                    }
                    catch (System.Exception e)
                    {
                        string errorMsg = $"Parse update progress response error: {e.Message}";
                        if (SaiServer.Instance != null && SaiServer.Instance.ShowCallbackLog)
                            Debug.LogWarning($"<color=#66CCFF>[GamerProgress] UpdateProgress</color> → <b><color=#FF4444>onError</color></b> callback (parse) | GamerProgress.cs › UpdateProgressCoroutine | {errorMsg}");
                        onError?.Invoke(errorMsg);
                    }
                },
                error =>
                {
                    if (SaiServer.Instance != null && SaiServer.Instance.ShowCallbackLog)
                        Debug.LogWarning($"<color=#66CCFF>[GamerProgress] UpdateProgress</color> → <b><color=#FF4444>onError</color></b> callback (network) | GamerProgress.cs › UpdateProgressCoroutine | {error}");
                    onError?.Invoke(error);
                }
            );
        }

        public void CheckTwoFactorStatus(Action<TwoFactorStatusResponse> onSuccess = null, Action<string> onError = null)
        {
            if (SaiServer.Instance != null && SaiServer.Instance.ShowButtonsLog)
                Debug.Log("<color=#66E6FF><b>[GamerProgress] ► Check 2FA</b></color>", gameObject);
            if (SaiServer.Instance == null || !SaiServer.Instance.IsAuthenticated)
            {
                onError?.Invoke("Login first before checking 2FA status.");
                return;
            }

            this.twoFactorStatus = null;
            StartCoroutine(CheckTwoFactorStatusCoroutine(SaiServer.Instance.AccessToken, onSuccess, onError));
        }

        private IEnumerator CheckTwoFactorStatusCoroutine(string token, Action<TwoFactorStatusResponse> onSuccess, Action<string> onError)
        {
            string response = null;
            string error = null;
            yield return SaiServer.Instance.GetRequest(TwoFactorStatusEndpoint, value => response = value, value => error = value);

            TwoFactorStatusResponse status = null;
            if (error == null)
            {
                try { status = JsonUtility.FromJson<TwoFactorStatusResponse>(response); }
                catch (Exception) { error = "TWO_FACTOR_INVALID_RESPONSE"; }
            }
            if (SaiServer.Instance == null || !SaiServer.Instance.IsAuthenticated || SaiServer.Instance.AccessToken != token)
                error = "TWO_FACTOR_SESSION_CHANGED";
            if (error != null || status == null)
            {
                onError?.Invoke(error ?? "TWO_FACTOR_INVALID_RESPONSE");
                if (SaiServer.Instance != null && SaiServer.Instance.ShowCallbackLog)
                    Debug.LogWarning($"<color=#66CCFF>[GamerProgress] CheckTwoFactorStatus</color> → <b><color=#FF4444>onError</color></b> callback | GamerProgress.cs › CheckTwoFactorStatusCoroutine | {error}");
                yield break;
            }

            this.twoFactorStatus = status;
            this.twoFactorStatusToken = token;
            onSuccess?.Invoke(status);
            if (SaiServer.Instance != null && SaiServer.Instance.ShowCallbackLog)
                Debug.Log($"<color=#66CCFF>[GamerProgress] CheckTwoFactorStatus</color> → <b><color=#00FF88>onSuccess</color></b> callback | enabled={status.enabled}, verification_required={status.verification_required}");
        }

        public void ClearProgress()
        {
            ClearProgress(null);
        }

        // twoFactorCode is the Authenticator code, required only when the account has 2FA enabled.
        public void ClearProgress(string twoFactorCode)
        {
            if (SaiServer.Instance != null && SaiServer.Instance.ShowButtonsLog)
                Debug.Log("<color=#FF6666><b>[GamerProgress] ► Clear Progress</b></color>", gameObject);
            if (SaiServer.Instance == null)
            {
                ClearLocalProgress();
                Debug.Log("Progress data cleared locally (no service available)");
                return;
            }

            if (!SaiServer.Instance.IsAuthenticated)
            {
                ClearLocalProgress();
                if (SaiServer.Instance != null && SaiServer.Instance.ShowDebug)
                    Debug.Log("Progress data cleared locally (not authenticated)");
                return;
            }

            StartCoroutine(ClearProgressCoroutine(twoFactorCode));
        }

        private IEnumerator ClearProgressCoroutine(string twoFactorCode)
        {
            string gameId = SaiServer.Instance.GameId;
            string endpoint = $"/api/v1/games/{gameId}/my-gamer-progress";
            string code = twoFactorCode?.Trim();
            string jsonData = string.IsNullOrEmpty(code) ? null : JsonUtility.ToJson(new DeleteGamerProgressRequest { code = code });

            yield return SaiServer.Instance.DeleteRequest(endpoint, jsonData,
                response =>
                {
                    ClearLocalProgress();
                    OnDeleteProgressSuccess?.Invoke();
                    if (SaiServer.Instance != null && SaiServer.Instance.ShowCallbackLog)
                        Debug.Log("<color=#66CCFF>[GamerProgress] ClearProgress</color> → <b><color=#00FF88>onSuccess</color></b> callback | GamerProgress.cs › ClearProgressCoroutine");
                },
                error =>
                {
                    // Keep local data so the delete can be retried, e.g. after an invalid 2FA code.
                    OnDeleteProgressFailure?.Invoke(error);
                    if (SaiServer.Instance != null && SaiServer.Instance.ShowCallbackLog)
                        Debug.LogWarning($"<color=#66CCFF>[GamerProgress] ClearProgress</color> → <b><color=#FF4444>onError</color></b> callback (network) | GamerProgress.cs › ClearProgressCoroutine | {error}");
                }
            );
        }

        private void ClearLocalProgress()
        {
            this.isDataLoaded = false;
            this.twoFactorStatus = null;
            this.currentProgress = new GamerProgressData
            {
                id = "",
                user_id = "",
                game_id = "",
                level = 0,
                experience = 0,
                gold = 0,
                game_data = "{}",
                created_at = 0,
                updated_at = 0,
                version = 0
            };
            this.gameData = "{}";
        }

        public void SetGameData(string jsonData)
        {
            if (this.currentProgress != null)
            {
                this.currentProgress.game_data = jsonData;
            }
            else
            {
                this.gameData = jsonData;
            }
        }

        public string GetGameData()
        {
            return this.currentProgress?.game_data ?? this.gameData;
        }
    }
}