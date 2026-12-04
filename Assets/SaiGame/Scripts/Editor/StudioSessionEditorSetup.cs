using UnityEditor;

namespace SaiGame.Services
{
    /// <summary>Gives StudioSession the .env readers and the Edit mode server URL used by the definition writers.</summary>
    internal static class StudioSessionEditorSetup
    {
        [InitializeOnLoadMethod]
        private static void RegisterEditModeResolvers()
        {
            StudioSession.EditModeBaseUrlResolver = EnvLoader.GetEditorBaseUrl;
            StudioSession.EnvGameIdReader = () => EnvLoader.EditorGameId;
            StudioSession.EnvUsernameReader = EnvLoader.ReadUsername;
            StudioSession.EnvPasswordReader = EnvLoader.ReadPassword;
        }
    }
}
