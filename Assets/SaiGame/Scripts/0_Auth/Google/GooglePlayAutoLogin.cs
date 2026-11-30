using System;
using UnityEngine;
#if UNITY_ANDROID && !UNITY_EDITOR && SAI_GOOGLE_PLAY_GAMES
using System.Collections;
using System.Collections.Generic;
using GooglePlayGames;
using GooglePlayGames.BasicApi;
#endif

namespace SaiGame.Services
{
    /// <summary>
    /// Signs in to SaiAuth with Google Play Games on Android.
    /// </summary>
    /// <remarks>
    /// Import and configure the Google Play Games for Unity plugin and attach this component to the SaiServer GameObject.
    /// Paste the Play Console Android resources and the web client ID into the plugin's Android setup.
    /// Use this component's Inspector to highlight an existing Android build profile or create one.
    /// The build profile and scripting define steps prefer the active Android build profile.
    /// Use Add to Profile to add SAI_GOOGLE_PLAY_GAMES, then switch to the profile in Build Profiles if needed and build.
    /// Remove the define from the build profile and rebuild to turn off this flow.
    /// The Web Client ID in Unity must match GOOGLE_PLAY_OAUTH_CLIENT_ID on the SaiAuth backend.
    /// Set GOOGLE_PLAY_OAUTH_CLIENT_SECRET on the backend only.
    /// </remarks>
    [DisallowMultipleComponent]
    public sealed class GooglePlayAutoLogin : SaiBehaviour
    {
        internal const string LoginEndpoint = "/api/v1/auth/google-play";
        private const string ServerRequired = "GOOGLE_PLAY_SAI_SERVER_REQUIRED";

        public event Action<LoginResponse> OnLoginSuccess;
        public event Action<string> OnLoginFailure;
        public bool IsLoggingIn => loginFlow != null;

        private Coroutine loginFlow;
        private SaiServer attachedServer;
        private bool HasActiveServer => attachedServer != null && attachedServer.isActiveAndEnabled
                                        && attachedServer == SaiServer.Instance;

        protected override void LoadComponents()
        {
            base.LoadComponents();
            this.TryGetComponent(out attachedServer);
        }

        protected override void Start()
        {
            base.Start();
#if UNITY_ANDROID && !UNITY_EDITOR && SAI_GOOGLE_PLAY_GAMES
            BeginLogin(automatic: true);
#endif
        }

        public void StartLogin()
        {
            BeginLogin(automatic: false);
        }

        private void BeginLogin(bool automatic)
        {
            if (IsLoggingIn || !isActiveAndEnabled) return;
            if (!HasActiveServer)
            {
                Complete(null, ServerRequired);
                return;
            }

#if UNITY_ANDROID && !UNITY_EDITOR && SAI_GOOGLE_PLAY_GAMES
            loginFlow = StartCoroutine(Login(automatic));
#else
            Complete(null, "GOOGLE_PLAY_UNAVAILABLE");
#endif
        }

        private void OnDisable()
        {
            if (loginFlow == null) return;
            StopCoroutine(loginFlow);
            loginFlow = null;
        }

        private void Complete(LoginResponse login, string error)
        {
            loginFlow = null;
            if (login != null)
                OnLoginSuccess?.Invoke(login);
            else
                OnLoginFailure?.Invoke(error);
        }

#if UNITY_ANDROID && !UNITY_EDITOR && SAI_GOOGLE_PLAY_GAMES
        private const float PlatformTimeoutSeconds = 120f;
        private const string AuthRequired = "GOOGLE_PLAY_SAI_AUTH_REQUIRED";

        private IEnumerator Login(bool automatic)
        {
            // Let SaiAuth.Start begin restoring the saved session first.
            yield return null;
            if (!HasActiveServer)
            {
                Complete(null, ServerRequired);
                yield break;
            }
            SaiAuth auth = attachedServer.SaiAuth;

            while (HasActiveServer && auth != null && auth.IsRestoringSession)
                yield return null;

            if (!HasActiveServer || auth == null)
            {
                Complete(null, auth == null ? AuthRequired : ServerRequired);
                yield break;
            }

            if (auth.IsAuthenticated || auth.RequiresTwoFactor ||
                (automatic && auth.GetAutoLogin() && !string.IsNullOrEmpty(auth.GetUsername()) && !string.IsNullOrEmpty(auth.GetPassword())))
            {
                loginFlow = null;
                yield break;
            }

            if (!Uri.TryCreate(attachedServer.BaseUrl, UriKind.Absolute, out Uri baseUri) || baseUri.Scheme != Uri.UriSchemeHttps)
            {
                Complete(null, "GOOGLE_PLAY_HTTPS_REQUIRED");
                yield break;
            }
            if (!Guid.TryParse(attachedServer.GameId, out Guid gameId) || gameId == Guid.Empty)
            {
                Complete(null, "GOOGLE_PLAY_GAME_REQUIRED");
                yield break;
            }

            SignInStatus? signInStatus = null;
            PlayGamesPlatform platform;
            try
            {
                platform = PlayGamesPlatform.Instance;
                if (automatic)
                    platform.Authenticate(status => signInStatus = status);
                else
                    platform.ManuallyAuthenticate(status => signInStatus = status);
            }
            catch (AndroidJavaException)
            {
                Complete(null, "GOOGLE_PLAY_CONFIGURATION_REQUIRED");
                yield break;
            }

            double deadline = Time.realtimeSinceStartupAsDouble + PlatformTimeoutSeconds;
            while (HasActiveServer && !signInStatus.HasValue && Time.realtimeSinceStartupAsDouble < deadline)
                yield return null;

            if (!HasActiveServer)
            {
                Complete(null, ServerRequired);
                yield break;
            }

            if (signInStatus != SignInStatus.Success)
            {
                Complete(null, signInStatus.HasValue ? $"GOOGLE_PLAY_SIGN_IN_FAILED: {signInStatus}" : "GOOGLE_PLAY_TIMEOUT");
                yield break;
            }

            string code = null;
            bool receivedCode = false;
            try
            {
                var scopes = new List<AuthScope> { AuthScope.OPEN_ID, AuthScope.EMAIL, AuthScope.PROFILE };
                platform.RequestServerSideAccess(false, scopes, response =>
                {
                    code = response?.GetAuthCode();
                    receivedCode = true;
                });
            }
            catch (Exception exception) when (exception is InvalidOperationException || exception is AndroidJavaException)
            {
                Complete(null, "GOOGLE_PLAY_CONFIGURATION_REQUIRED");
                yield break;
            }

            deadline = Time.realtimeSinceStartupAsDouble + PlatformTimeoutSeconds;
            while (HasActiveServer && !receivedCode && Time.realtimeSinceStartupAsDouble < deadline)
                yield return null;

            if (!HasActiveServer || auth == null)
            {
                Complete(null, auth == null ? AuthRequired : ServerRequired);
                yield break;
            }

            if (string.IsNullOrWhiteSpace(code))
            {
                Complete(null, receivedCode ? "GOOGLE_PLAY_AUTH_CODE_REQUIRED" : "GOOGLE_PLAY_TIMEOUT");
                yield break;
            }

            if (auth.IsAuthenticated || auth.RequiresTwoFactor)
            {
                loginFlow = null;
                yield break;
            }

            LoginResponse login = null;
            string error = null;
            string body = JsonUtility.ToJson(new ServerAuthCode { auth_code = code });
            yield return auth.LoginWithGooglePlay(body, response => login = response, reason => error = reason);
            Complete(login, error ?? "GOOGLE_PLAY_LOGIN_FAILED");
        }

        [Serializable]
        private sealed class ServerAuthCode
        {
            public string auth_code;
        }
#endif
    }
}
