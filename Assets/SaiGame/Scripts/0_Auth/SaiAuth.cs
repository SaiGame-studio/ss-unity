using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Serialization;

namespace SaiGame.Services
{
    [DefaultExecutionOrder(-99)]
    public class SaiAuth : SaiBehaviour
    {
        // Events for other classes to listen to
        public event Action<LoginResponse> OnLoginSuccess;
        public event Action<string> OnLoginFailure;
        public event Action<RegisterResponse> OnRegisterSuccess;
        public event Action<string> OnRegisterFailure;
        public event Action<LoginResponse> OnRefreshTokenSuccess;
        public event Action<string> OnRefreshTokenFailure;
        public event Action<UserData> OnGetProfileSuccess;
        public event Action<string> OnGetProfileFailure;
        public event Action OnLogoutSuccess;
        public event Action<string> OnLogoutFailure;


        [Header("Authentication Data")]
        [SerializeField] protected string accessToken;
        [SerializeField] protected string refreshToken;
        [SerializeField] protected int expiresIn;
        [SerializeField] protected UserData userData;
        [SerializeField] protected float loginTime;

        [SerializeField] protected bool autoLogin = false;
        [Tooltip("Save tokens in PlayerPrefs and restore the session on startup without a password.")]
        [SerializeField] private bool persistTokens = true;

        [SerializeField] protected bool autoRefreshToken = true;
        [Tooltip("Minutes before the access token expires at which it is refreshed automatically.")]
        [FormerlySerializedAs("refreshBeforeExpire")]
        [SerializeField] protected int refreshBeforeExpireMinutes = 5;

        [SerializeField] protected string username = "";
        [SerializeField] protected string password = "";

        [SerializeField] protected string registerEmail = "";
        [SerializeField] protected string registerUsername = "";
        [SerializeField] protected string registerPassword = "";

        public bool HasAccessToken => !string.IsNullOrEmpty(accessToken);
        // Unity instantiates serialized classes as empty objects, so a null check is not enough.
        private bool HasUserData => this.userData != null && !string.IsNullOrEmpty(this.userData.id);
        // Valid = present, not past the expires_in deadline, and its JWT exp claim not reached.
        private bool IsAccessTokenValid => this.HasAccessToken
                                           && this.GetTokenRemainingSeconds() > 0
                                           && !JwtExpiry.IsExpired(this.accessToken);
        public bool HasValidAccessToken => this.IsAccessTokenValid;
        // A refresh token with this many seconds or less left is treated as expired and never used.
        private const double RefreshTokenMinRemainingSeconds = 10 * 60;
        // SaiServer request errors include the HTTP status in this form.
        private const string UnauthorizedResponseMarker = "Response Code: 401";
        public bool HasValidRefreshToken => !JwtExpiry.IsExpiringWithin(this.refreshToken, RefreshTokenMinRemainingSeconds);
        public bool IsAuthenticated => this.IsAccessTokenValid && this.HasUserData;
        public string AccessToken => accessToken;
        public string RefreshToken => refreshToken;
        public int ExpiresIn => expiresIn;
        public UserData CurrentUser => this.HasUserData ? this.userData : null;

        private string NormalizeInput(string value)
        {
            return string.IsNullOrEmpty(value) ? string.Empty : value.Trim();
        }

        private Coroutine tokenExpirationChecker;
        private long tokenExpiresAt;
        private LoginResponse pendingTwoFactorChallenge;
        private DateTime twoFactorExpiresAt;
        public bool RequiresTwoFactor => this.pendingTwoFactorChallenge != null;
        internal bool IsRestoringSession { get; private set; }

        public void VerifyTwoFactor(string code, Action<LoginResponse> onSuccess = null, Action<string> onError = null)
        {
            string error = null;
            if (SaiServer.Instance == null)
                error = "SaiServer not found!";
            else if (!this.RequiresTwoFactor)
                error = "No pending 2FA challenge. Please login first.";
            else if (DateTime.UtcNow >= this.twoFactorExpiresAt)
            {
                this.pendingTwoFactorChallenge = null;
                error = "The 2FA challenge expired. Please login again.";
            }
            else if (string.IsNullOrWhiteSpace(code))
                error = "Enter an Authenticator code to complete login.";

            if (error != null)
            {
                OnLoginFailure?.Invoke(error);
                onError?.Invoke(error);
                return;
            }

            var request = new TwoFactorLoginRequest
            {
                user_id = this.pendingTwoFactorChallenge.user_id,
                challenge_token = this.pendingTwoFactorChallenge.challenge_token,
                code = code.Trim()
            };
            StartCoroutine(this.AuthenticateCoroutine("/api/v1/auth/2fa/verify", JsonUtility.ToJson(request),
                this.username, this.password, onSuccess, onError));
        }

        protected override void LoadComponents()
        {
            base.LoadComponents();
        }

        protected override void ResetValue()
        {
            base.ResetValue();
        }

        protected override void Start()
        {
            if (this.TryRestoreSession()) return;
            if (this.autoLogin) this.AutoLogin();
        }

        private bool TryRestoreSession()
        {
            if (!this.persistTokens || SaiServer.Instance == null) return false;
            if (!SaiAuthTokenStorage.TryLoad(out LoginResponse session, out long expiresAt)) return false;

            // A refresh token that is expired or has 10 minutes or less left is never used: drop it instead of sending it.
            if (JwtExpiry.IsExpiringWithin(session.refresh_token, RefreshTokenMinRemainingSeconds))
            {
                SaiAuthTokenStorage.Clear();
                if (SaiServer.Instance.ShowDebug)
                    Debug.LogWarning("<color=#00FFFF>[SaiAuth] Saved refresh token expired or expires within 10 minutes — session cleared, falling back to login.</color>");
                return false;
            }

            // Only tokens are persisted. User data is never restored from storage.
            this.accessToken = session.access_token;
            this.refreshToken = session.refresh_token;
            this.expiresIn = session.expires_in;
            this.userData = null;
            this.tokenExpiresAt = expiresAt;
            this.loginTime = Time.time - (float)(this.expiresIn - this.GetTokenRemainingSeconds());

            // Without auto login, tokens are only loaded: no API call, and the user is not logged in.
            if (!this.autoLogin) return true;

            // Always refresh on restore instead of reusing the saved access token: a session revoked
            // while the game was closed (Steam unlink, password or 2FA change) is caught here once.
            this.accessToken = string.Empty;
            this.IsRestoringSession = true;
            this.RefreshAuthToken(
                _ => this.LoadProfileAfterRestore(),
                error =>
                {
                    // The server rejected the saved session: drop it so it is never sent again.
                    // Network errors keep the tokens for the next launch.
                    if (error != null && error.Contains(UnauthorizedResponseMarker))
                    {
                        if (SaiServer.Instance != null && SaiServer.Instance.ShowDebug)
                            Debug.LogWarning("<color=#00FFFF>[SaiAuth] Saved session was revoked — session cleared, falling back to login.</color>");
                        this.ClearAuthData();
                    }
                    this.IsRestoringSession = false;
                    this.OnLoginFailure?.Invoke(error);
                });

            return true;
        }

        private void LoadProfileAfterRestore()
        {
            this.GetMyProfile(
                user =>
                {
                    this.IsRestoringSession = false;
                    this.OnLoginSuccess?.Invoke(new LoginResponse
                    {
                        access_token = this.accessToken,
                        refresh_token = this.refreshToken,
                        expires_in = this.expiresIn,
                        user = user
                    });
                },
                error =>
                {
                    this.IsRestoringSession = false;
                    this.OnLoginFailure?.Invoke(error);
                });
        }

        private double GetTokenRemainingSeconds()
        {
            return (this.tokenExpiresAt - DateTime.UtcNow.Ticks) / (double)TimeSpan.TicksPerSecond;
        }

        private void SaveTokens()
        {
            if (!this.persistTokens) return;
            SaiAuthTokenStorage.Save(new LoginResponse
            {
                access_token = this.accessToken,
                refresh_token = this.refreshToken,
                expires_in = this.expiresIn
            }, this.tokenExpiresAt);
        }

        public void AutoLogin()
        {
            if (SaiServer.Instance != null && SaiServer.Instance.ShowButtonsLog)
                Debug.Log("<color=#00FFFF><b>[SaiAuth] ► Auto Login</b></color>", gameObject);

            if (string.IsNullOrEmpty(this.username) || string.IsNullOrEmpty(this.password))
            {
                if (SaiServer.Instance != null && SaiServer.Instance.ShowDebug)
                    Debug.LogWarning("<color=#00FFFF>[SaiAuth] Auto-login skipped: missing username or password</color>");
                return;
            }

            this.Login(this.username, this.password,
                response =>
                {
                    if (SaiServer.Instance != null && SaiServer.Instance.ShowDebug)
                        Debug.Log($"<color=#00FFFF>[SaiAuth] Auto-login successful! Welcome {response.user.username}</color>");
                },
                error =>
                {
                    if (SaiServer.Instance != null && SaiServer.Instance.ShowDebug)
                        Debug.LogWarning($"<color=#00FFFF>[SaiAuth] Auto-login failed: {error}</color>");
                }
            );
        }

        protected virtual void OnDestroy()
        {
            StopTokenExpirationCheck();
        }

        private void StartTokenExpirationCheck()
        {
            this.StopTokenExpirationCheck();
            if (this.autoRefreshToken && this.HasAccessToken)
            {
                tokenExpirationChecker = StartCoroutine(CheckTokenExpiration());
            }
        }

        private void StopTokenExpirationCheck()
        {
            if (tokenExpirationChecker != null)
            {
                StopCoroutine(tokenExpirationChecker);
                tokenExpirationChecker = null;
            }
        }

        private IEnumerator CheckTokenExpiration()
        {
            int failures = 0;
            while (this.HasAccessToken)
            {
                double timeUntilExpire = this.GetTokenRemainingSeconds();

                // Never refresh earlier than half of the token lifetime, so short-lived tokens do not refresh in a loop.
                double refreshThreshold = Math.Min(this.refreshBeforeExpireMinutes * 60d, this.expiresIn / 2d);

                if (timeUntilExpire <= refreshThreshold)
                {
                    if (SaiServer.Instance != null && SaiServer.Instance.ShowDebug)
                        Debug.Log($"Auto-refreshing token... (expires in {timeUntilExpire:F1}s)");

                    bool done = false;
                    string failure = null;
                    RefreshAuthToken(
                        response =>
                        {
                            done = true;
                            if (SaiServer.Instance != null && SaiServer.Instance.ShowDebug)
                                Debug.Log("Token auto-refreshed successfully!");
                        },
                        error =>
                        {
                            failure = error ?? "unknown error";
                            done = true;
                            if (SaiServer.Instance != null && SaiServer.Instance.ShowDebug)
                                Debug.LogError($"Auto-refresh failed: {error}");
                        }
                    );
                    while (!done) yield return null;

                    // A successful refresh restarts this check through SetLoginData.
                    if (failure == null || !IsRetryableRefreshFailure(failure)) yield break;

                    // A network error or server outage must not end the session: retry with backoff,
                    // otherwise the access token expires and every authenticated call stops.
                    failures++;
                    yield return new WaitForSecondsRealtime(Math.Min(MaxRefreshRetrySeconds, 1 << Math.Min(failures, 5)));
                    continue;
                }

                yield return new WaitForSecondsRealtime(1f);
            }
        }

        private const int MaxRefreshRetrySeconds = 30;

        // Network failures (no response), rate limits and server errors are retried;
        // a rejected refresh token (4xx) or a local precondition failure is not.
        private static bool IsRetryableRefreshFailure(string error) =>
            error.Contains("Response Code: 0") || error.Contains("Response Code: 429") || error.Contains("Response Code: 5");

        public void Register(string email, string username, string password, System.Action<RegisterResponse> onSuccess = null, System.Action<string> onError = null)
        {
            if (SaiServer.Instance != null && SaiServer.Instance.ShowButtonsLog)
                Debug.Log("<color=#66AAFF><b>[SaiAuth] ► Register</b></color>", gameObject);
            if (SaiServer.Instance == null)
            {
                onError?.Invoke("SaiServer not found!");
                return;
            }

            string normalizedEmail = this.NormalizeInput(email);
            string normalizedPassword = this.NormalizeInput(password);

            StartCoroutine(RegisterCoroutine(normalizedEmail, username, normalizedPassword, onSuccess, onError));
        }

        private IEnumerator RegisterCoroutine(string email, string username, string password, System.Action<RegisterResponse> onSuccess, System.Action<string> onError)
        {
            string endpoint = "/api/v1/auth/register";

            RegisterRequest registerRequest = new RegisterRequest
            {
                email = email,
                username = username,
                password = password
            };

            string jsonData = JsonUtility.ToJson(registerRequest);

            yield return SaiServer.Instance.PostRequest(endpoint, jsonData,
                response =>
                {
                    try
                    {
                        RegisterResponse registerResponse = JsonUtility.FromJson<RegisterResponse>(response);

                        if (SaiServer.Instance != null && SaiServer.Instance.ShowDebug)
                            Debug.Log($"Registration successful! User: {registerResponse.user.username} ({registerResponse.user.email})");

                        OnRegisterSuccess?.Invoke(registerResponse);
                        if (SaiServer.Instance != null && SaiServer.Instance.ShowCallbackLog)
                            Debug.Log("<color=#66CCFF>[SaiAuth] Register</color> → <b><color=#00FF88>onSuccess</color></b> callback | SaiAuth.cs › RegisterCoroutine");
                        onSuccess?.Invoke(registerResponse);
                    }
                    catch (System.Exception e)
                    {
                        string errorMsg = $"Parse register response error: {e.Message}";
                        OnRegisterFailure?.Invoke(errorMsg);
                        if (SaiServer.Instance != null && SaiServer.Instance.ShowCallbackLog)
                            Debug.LogWarning($"<color=#66CCFF>[SaiAuth] Register</color> → <b><color=#FF4444>onError</color></b> callback (parse) | SaiAuth.cs › RegisterCoroutine | {errorMsg}");
                        onError?.Invoke(errorMsg);
                    }
                },
                error =>
                {
                    OnRegisterFailure?.Invoke(error);
                    if (SaiServer.Instance != null && SaiServer.Instance.ShowCallbackLog)
                        Debug.LogWarning($"<color=#66CCFF>[SaiAuth] Register</color> → <b><color=#FF4444>onError</color></b> callback (network) | SaiAuth.cs › RegisterCoroutine | {error}");
                    onError?.Invoke(error);
                }
            );
        }

        public void Login(string username, string password, System.Action<LoginResponse> onSuccess = null, System.Action<string> onError = null)
        {
            if (SaiServer.Instance != null && SaiServer.Instance.ShowButtonsLog)
                Debug.Log("<color=#00FF88><b>[SaiAuth] ► Login</b></color>", gameObject);
            if (SaiServer.Instance == null)
            {
                onError?.Invoke("SaiServer not found!");
                return;
            }

            string normalizedUsername = this.NormalizeInput(username);
            string normalizedPassword = this.NormalizeInput(password);

            this.pendingTwoFactorChallenge = null;
            StartCoroutine(LoginCoroutine(normalizedUsername, normalizedPassword, onSuccess, onError));
        }

        private IEnumerator LoginCoroutine(string username, string password, System.Action<LoginResponse> onSuccess, System.Action<string> onError)
        {
            string endpoint = "/api/v1/auth/login";

            LoginRequest loginRequest = new LoginRequest
            {
                username = username,
                password = password
            };

            string jsonData = JsonUtility.ToJson(loginRequest);

            yield return this.AuthenticateCoroutine(endpoint, jsonData, username, password, onSuccess, onError);
        }

        internal IEnumerator LoginWithGooglePlay(string jsonData, Action<LoginResponse> onSuccess, Action<string> onError)
        {
            return this.AuthenticateCoroutine(GooglePlayAutoLogin.LoginEndpoint, jsonData, null, null,
                onSuccess, onError, isGooglePlay: true);
        }

        private IEnumerator AuthenticateCoroutine(string endpoint, string jsonData, string username, string password,
            Action<LoginResponse> onSuccess, Action<string> onError, bool isGooglePlay = false)
        {
            yield return SaiServer.Instance.PostRequest(endpoint, jsonData,
                response =>
                {
                    if (isGooglePlay && (this.IsAuthenticated || this.RequiresTwoFactor))
                    {
                        onError?.Invoke("GOOGLE_PLAY_LOGIN_SUPERSEDED");
                        return;
                    }

                    try
                    {
                        LoginResponse loginResponse = JsonUtility.FromJson<LoginResponse>(response);
                        string loginError = null;
                        if (loginResponse != null &&
                            (loginResponse.message_code == "TWO_FACTOR_REQUIRED" ||
                             !string.IsNullOrWhiteSpace(loginResponse.challenge_token)))
                        {
                            this.pendingTwoFactorChallenge = loginResponse;
                            this.twoFactorExpiresAt = DateTime.UtcNow.AddSeconds(Math.Max(0, loginResponse.expires_in));
                            if (!isGooglePlay)
                            {
                                this.username = username;
                                this.password = password;
                            }
                            loginError = "TWO_FACTOR_REQUIRED: Authenticator verification is required. Submit a 2FA code to complete login.";
                        }
                        else if (loginResponse == null || string.IsNullOrWhiteSpace(loginResponse.access_token) ||
                                 (isGooglePlay && (string.IsNullOrWhiteSpace(loginResponse.refresh_token) ||
                                                   loginResponse.expires_in <= 0 || string.IsNullOrWhiteSpace(loginResponse.user?.id))))
                        {
                            loginError = "Login failed: the server response did not include an access token.";
                        }

                        if (loginError != null)
                        {
                            OnLoginFailure?.Invoke(loginError);
                            if (SaiServer.Instance != null && SaiServer.Instance.ShowCallbackLog)
                                Debug.LogWarning($"[SaiAuth] Login onError callback | {loginError}");
                            onError?.Invoke(loginError);
                            return;
                        }

                        SaiServer.Instance.SetLoginData(loginResponse.access_token, loginResponse.refresh_token, loginResponse.expires_in, loginResponse.user);
                        this.pendingTwoFactorChallenge = null;

                        if (!isGooglePlay)
                        {
                            this.username = username;
                            this.password = password;
                        }

                        OnLoginSuccess?.Invoke(loginResponse);
                        if (SaiServer.Instance != null && SaiServer.Instance.ShowCallbackLog)
                            Debug.Log("<color=#66CCFF>[SaiAuth] Login</color> → <b><color=#00FF88>onSuccess</color></b> callback | SaiAuth.cs › LoginCoroutine");
                        onSuccess?.Invoke(loginResponse);
                    }
                    catch (System.Exception e)
                    {
                        string errorMsg = $"Parse login response error: {e.Message}";
                        OnLoginFailure?.Invoke(errorMsg);
                        if (SaiServer.Instance != null && SaiServer.Instance.ShowCallbackLog)
                            Debug.LogWarning($"<color=#66CCFF>[SaiAuth] Login</color> → <b><color=#FF4444>onError</color></b> callback (parse) | SaiAuth.cs › LoginCoroutine | {errorMsg}");
                        onError?.Invoke(errorMsg);
                    }
                },
                error =>
                {
                    OnLoginFailure?.Invoke(error);
                    if (SaiServer.Instance != null && SaiServer.Instance.ShowCallbackLog)
                        Debug.LogWarning($"<color=#66CCFF>[SaiAuth] Login</color> → <b><color=#FF4444>onError</color></b> callback (network) | SaiAuth.cs › LoginCoroutine | {error}");
                    onError?.Invoke(error);
                }
            );
        }

        public void RefreshAuthToken(System.Action<LoginResponse> onSuccess = null, System.Action<string> onError = null)
        {
            if (SaiServer.Instance != null && SaiServer.Instance.ShowButtonsLog)
                Debug.Log("<color=#66CCFF><b>[SaiAuth] ► Refresh Token</b></color>", gameObject);
            if (SaiServer.Instance == null)
            {
                onError?.Invoke("SaiServer not found!");
                return;
            }

            if (string.IsNullOrEmpty(this.refreshToken))
            {
                onError?.Invoke("No refresh token available! Please login first.");
                return;
            }

            if (!this.HasValidRefreshToken)
            {
                const string expiredMsg = "Refresh token expired or expires within 10 minutes! Please login again.";
                if (SaiServer.Instance != null && SaiServer.Instance.ShowDebug)
                    Debug.LogWarning($"<color=#00FFFF>[SaiAuth] {expiredMsg} Session cleared without calling the server.</color>");
                this.ClearAuthData();
                OnRefreshTokenFailure?.Invoke(expiredMsg);
                onError?.Invoke(expiredMsg);
                return;
            }

            StartCoroutine(RefreshTokenCoroutine(onSuccess, onError));
        }

        private IEnumerator RefreshTokenCoroutine(System.Action<LoginResponse> onSuccess, System.Action<string> onError)
        {
            string endpoint = "/api/v1/auth/refresh";

            RefreshTokenRequest refreshRequest = new RefreshTokenRequest
            {
                refresh_token = this.refreshToken
            };

            string jsonData = JsonUtility.ToJson(refreshRequest);

            yield return SaiServer.Instance.PostRequest(endpoint, jsonData,
                response =>
                {
                    try
                    {
                        LoginResponse loginResponse = JsonUtility.FromJson<LoginResponse>(response);
                        bool wasLoggedIn = this.HasUserData;
                        SaiServer.Instance.SetLoginData(loginResponse.access_token, loginResponse.refresh_token, loginResponse.expires_in, loginResponse.user ?? this.userData);

                        // Only reload user data for an already logged-in session.
                        if (wasLoggedIn)
                        {
                            GetMyProfile(
                                userData =>
                                {
                                    if (SaiServer.Instance != null && SaiServer.Instance.ShowDebug)
                                        Debug.Log($"User data refreshed after token refresh: {userData.username}");
                                },
                                error =>
                                {
                                    if (SaiServer.Instance != null && SaiServer.Instance.ShowDebug)
                                        Debug.LogWarning($"Failed to refresh user data after token refresh: {error}");
                                }
                            );
                        }

                        OnRefreshTokenSuccess?.Invoke(loginResponse);
                        if (SaiServer.Instance != null && SaiServer.Instance.ShowCallbackLog)
                            Debug.Log("<color=#66CCFF>[SaiAuth] RefreshToken</color> → <b><color=#00FF88>onSuccess</color></b> callback | SaiAuth.cs › RefreshTokenCoroutine");
                        onSuccess?.Invoke(loginResponse);
                    }
                    catch (System.Exception e)
                    {
                        string errorMsg = $"Parse refresh token response error: {e.Message}";
                        OnRefreshTokenFailure?.Invoke(errorMsg);
                        if (SaiServer.Instance != null && SaiServer.Instance.ShowCallbackLog)
                            Debug.LogWarning($"<color=#66CCFF>[SaiAuth] RefreshToken</color> → <b><color=#FF4444>onError</color></b> callback (parse) | SaiAuth.cs › RefreshTokenCoroutine | {errorMsg}");
                        onError?.Invoke(errorMsg);
                    }
                },
                error =>
                {
                    OnRefreshTokenFailure?.Invoke(error);
                    if (SaiServer.Instance != null && SaiServer.Instance.ShowCallbackLog)
                        Debug.LogWarning($"<color=#66CCFF>[SaiAuth] RefreshToken</color> → <b><color=#FF4444>onError</color></b> callback (network) | SaiAuth.cs › RefreshTokenCoroutine | {error}");
                    onError?.Invoke(error);
                }
            );
        }

        public void Logout()
        {
            if (SaiServer.Instance != null && SaiServer.Instance.ShowButtonsLog)
                Debug.Log("<color=#FF9944><b>[SaiAuth] ► Logout</b></color>", gameObject);
            StartCoroutine(LogoutCoroutine());
        }

        private IEnumerator LogoutCoroutine()
        {
            if (SaiServer.Instance != null && SaiServer.Instance.HasValidAccessToken)
            {
                yield return StartCoroutine(SaiServer.Instance.PostRequest("/api/v1/auth/logout", "{}",
                    response =>
                    {
                        // Logout successful from server
                        ClearAuthData();
                        OnLogoutSuccess?.Invoke();
                    },
                    error =>
                    {
                        // Even if server logout fails, clear local data
                        ClearAuthData();
                        OnLogoutFailure?.Invoke(error);
                    }
                ));
            }
            else
            {
                // No authentication, just clear local data
                ClearAuthData();
                OnLogoutSuccess?.Invoke();
            }
        }

        private void ClearAuthData()
        {
            this.pendingTwoFactorChallenge = null;
            StopTokenExpirationCheck();
            SaiAuthTokenStorage.Clear();

            if (SaiServer.Instance != null)
            {
                SaiServer.Instance.SetLoginData("", "", 0, null);
            }

            this.accessToken = "";
            this.refreshToken = "";
            this.expiresIn = 0;
            this.userData = null;
            this.loginTime = 0;
            this.tokenExpiresAt = 0;
        }

        public void GetMyProfile(System.Action<UserData> onSuccess = null, System.Action<string> onError = null)
        {
            if (SaiServer.Instance != null && SaiServer.Instance.ShowButtonsLog)
                Debug.Log("<color=#AAFFAA><b>[SaiAuth] ► Get Me</b></color>", gameObject);
            if (SaiServer.Instance == null || !SaiServer.Instance.HasValidAccessToken)
            {
                onError?.Invoke("No valid access token! Please login first.");
                return;
            }

            StartCoroutine(GetMyProfileCoroutine(onSuccess, onError));
        }

        private IEnumerator GetMyProfileCoroutine(System.Action<UserData> onSuccess, System.Action<string> onError)
        {
            string endpoint = "/api/v1/auth/me";

            yield return SaiServer.Instance.GetRequest(endpoint,
                response =>
                {
                    try
                    {
                        GetMeResponse meResponse = JsonUtility.FromJson<GetMeResponse>(response);
                        this.userData = meResponse.user;
                        this.SaveTokens();

                        if (SaiServer.Instance != null && SaiServer.Instance.ShowDebug)
                            Debug.Log($"Profile loaded: {userData.username} ({userData.email})");

                        OnGetProfileSuccess?.Invoke(userData);
                        if (SaiServer.Instance != null && SaiServer.Instance.ShowCallbackLog)
                            Debug.Log("<color=#66CCFF>[SaiAuth] GetMyProfile</color> → <b><color=#00FF88>onSuccess</color></b> callback | SaiAuth.cs › GetMyProfileCoroutine");
                        onSuccess?.Invoke(userData);
                    }
                    catch (System.Exception e)
                    {
                        string errorMsg = $"Parse get profile response error: {e.Message}";
                        OnGetProfileFailure?.Invoke(errorMsg);
                        if (SaiServer.Instance != null && SaiServer.Instance.ShowCallbackLog)
                            Debug.LogWarning($"<color=#66CCFF>[SaiAuth] GetMyProfile</color> → <b><color=#FF4444>onError</color></b> callback (parse) | SaiAuth.cs › GetMyProfileCoroutine | {errorMsg}");
                        onError?.Invoke(errorMsg);
                    }
                },
                error =>
                {
                    OnGetProfileFailure?.Invoke(error);
                    if (SaiServer.Instance != null && SaiServer.Instance.ShowCallbackLog)
                        Debug.LogWarning($"<color=#66CCFF>[SaiAuth] GetMyProfile</color> → <b><color=#FF4444>onError</color></b> callback (network) | SaiAuth.cs › GetMyProfileCoroutine | {error}");
                    onError?.Invoke(error);
                }
            );
        }

        public void SetAccessToken(string token)
        {
            this.accessToken = token;
            this.SaveTokens();
        }

        public void SetLoginData(string access, string refresh, int expires, UserData user = null)
        {
            this.StopTokenExpirationCheck();

            this.accessToken = access;
            this.refreshToken = refresh;
            this.expiresIn = expires;
            this.userData = user;
            this.loginTime = string.IsNullOrEmpty(access) ? 0 : Time.time;
            this.tokenExpiresAt = DateTime.UtcNow.AddSeconds(Math.Max(0, expires)).Ticks;

            if (string.IsNullOrEmpty(access) && string.IsNullOrEmpty(refresh))
                SaiAuthTokenStorage.Clear();
            else
                this.SaveTokens();

            this.StartTokenExpirationCheck();
        }

        public void SetAutoLogin(bool auto)
        {
            this.autoLogin = auto;
        }

        public bool GetAutoLogin()
        {
            return this.autoLogin;
        }

#if UNITY_EDITOR
        /// <summary>
        /// Edit Mode only: return the .env USERNAME / PASSWORD when SaiServer "Override credentials" is on,
        /// or null to use the serialized fields. Set by the editor; the values are never saved to the scene.
        /// </summary>
        public static Func<SaiAuth, string> EditModeUsernameResolver;
        public static Func<SaiAuth, string> EditModePasswordResolver;
#endif

        public string GetUsername()
        {
#if UNITY_EDITOR
            string envUsername = !Application.isPlaying ? EditModeUsernameResolver?.Invoke(this) : null;
            if (envUsername != null) return envUsername;
#endif
            return this.username;
        }

        public string GetPassword()
        {
#if UNITY_EDITOR
            string envPassword = !Application.isPlaying ? EditModePasswordResolver?.Invoke(this) : null;
            if (envPassword != null) return envPassword;
#endif
            return this.password;
        }

        public void ManualClearCredentials()
        {
            this.username = string.Empty;
            this.password = string.Empty;
            this.autoLogin = false;
        }

        protected virtual void OnValidate()
        {
            this.username = this.NormalizeInput(this.username);
            this.password = this.NormalizeInput(this.password);
            this.registerEmail = this.NormalizeInput(this.registerEmail);
            this.registerPassword = this.NormalizeInput(this.registerPassword);
        }
    }
}
