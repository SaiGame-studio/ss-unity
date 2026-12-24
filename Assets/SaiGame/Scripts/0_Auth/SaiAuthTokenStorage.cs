using System;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace SaiGame.Services
{
    /// <summary>
    /// Stores the login session in PlayerPrefs. PlayerPrefs are per machine and product, so
    /// ParrelSync clone editors would share one session; in the Editor each clone project
    /// (marked by ParrelSync's ".clone" file in its project folder) uses its own keys.
    /// The original project and player builds keep the plain keys.
    /// </summary>
    internal static class SaiAuthTokenStorage
    {
        private const string BaseSessionKey = "SaiAuth.Session";
        private const string BaseExpiresAtKey = "SaiAuth.ExpiresAtUtcTicks";
        // ParrelSync writes this file into the root folder of every clone project.
        private const string CloneMarkerFile = ".clone";

        private static string keySuffix;

        private static string SessionKey => BaseSessionKey + KeySuffix;
        private static string ExpiresAtKey => BaseExpiresAtKey + KeySuffix;

        /// <summary>Empty, or "." and the clone project folder name in a ParrelSync clone editor.</summary>
        private static string KeySuffix
        {
            get
            {
                if (keySuffix != null) return keySuffix;
                keySuffix = string.Empty;
#if UNITY_EDITOR
                string projectFolder = Path.GetDirectoryName(Application.dataPath);
                if (!string.IsNullOrEmpty(projectFolder) && File.Exists(Path.Combine(projectFolder, CloneMarkerFile)))
                    keySuffix = "." + Path.GetFileName(projectFolder);
#endif
                return keySuffix;
            }
        }

        public static void Save(LoginResponse session, long expiresAt)
        {
            PlayerPrefs.SetString(SessionKey, JsonUtility.ToJson(session));
            PlayerPrefs.SetString(ExpiresAtKey, expiresAt.ToString(CultureInfo.InvariantCulture));
            PlayerPrefs.Save();
        }

        public static bool TryLoad(out LoginResponse session, out long expiresAt)
        {
            session = null;
            expiresAt = 0;
            string json = PlayerPrefs.GetString(SessionKey, string.Empty);
            if (string.IsNullOrEmpty(json)) return false;

            try
            {
                session = JsonUtility.FromJson<LoginResponse>(json);
            }
            catch (ArgumentException)
            {
                Clear();
                return false;
            }

            if (session == null || string.IsNullOrEmpty(session.refresh_token))
            {
                Clear();
                return false;
            }

            // Missing or invalid expiry requires refreshing instead of trusting the access token.
            if (!long.TryParse(PlayerPrefs.GetString(ExpiresAtKey, string.Empty),
                    NumberStyles.Integer, CultureInfo.InvariantCulture, out expiresAt)
                || expiresAt < DateTime.MinValue.Ticks || expiresAt > DateTime.MaxValue.Ticks)
                expiresAt = 0;

            return true;
        }

        public static void Clear()
        {
            PlayerPrefs.DeleteKey(SessionKey);
            PlayerPrefs.DeleteKey(ExpiresAtKey);
            PlayerPrefs.Save();
        }
    }
}
