using System;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;

namespace SaiGame.Services
{
    /// <summary>
    /// Creates and updates item definitions of the .env GAME_ID with USERNAME and PASSWORD from the project's .env file.
    /// The item APIs need a studio session; the studio token lives in StudioSession and is shared with
    /// EntityDefinitionWriter, so a login or logout from either one applies to both. SaiAuth is not used.
    /// Works in Edit mode and Play mode inside the Unity Editor; a built player gets an error instead.
    /// </summary>
    public class ItemDefinitionWriter : SaiBehaviour
    {
        public const string STUDIO_CLIENT_ID = StudioSession.STUDIO_CLIENT_ID;
        private const string PERMISSION_CREATE = "items:create";
        private const string PERMISSION_UPDATE = "items:update";

        /// <summary>Edit mode only: resolves the server URL the way Play mode will (.env included). Forwards to StudioSession.</summary>
        public static Func<SaiServer, string> EditModeBaseUrlResolver
        {
            get => StudioSession.EditModeBaseUrlResolver;
            set => StudioSession.EditModeBaseUrlResolver = value;
        }
        /// <summary>Read GAME_ID / USERNAME / PASSWORD from .env. Forward to StudioSession.</summary>
        public static Func<string> EnvGameIdReader
        {
            get => StudioSession.EnvGameIdReader;
            set => StudioSession.EnvGameIdReader = value;
        }
        public static Func<string> EnvUsernameReader
        {
            get => StudioSession.EnvUsernameReader;
            set => StudioSession.EnvUsernameReader = value;
        }
        public static Func<string> EnvPasswordReader
        {
            get => StudioSession.EnvPasswordReader;
            set => StudioSession.EnvPasswordReader = value;
        }

        [Header("Test Item")]
        [SerializeField] private ItemDefinitionInput testInput = new ItemDefinitionInput();
        [Tooltip("ID returned by Create. Update sends to this ID.")]
        [SerializeField] private string testItemDefUuid = "";

        /// <summary>GAME_ID from .env, or empty: the game that items are created and updated in.</summary>
        public string EnvGameId => StudioSession.EnvGameId;
        public bool HasGameId => StudioSession.HasGameId;
        /// <summary>USERNAME from .env, or empty.</summary>
        public string EnvUsername => StudioSession.EnvUsername;
        public bool HasUsername => StudioSession.HasUsername;
        public bool HasPassword => StudioSession.HasPassword;
        /// <summary>True when a studio token exists for the USERNAME currently in .env.</summary>
        public bool HasStudioToken => StudioSession.HasStudioToken;
        /// <summary>True once the studio token's permissions on this game were read from the server.</summary>
        public bool PermissionsChecked => StudioSession.PermissionsChecked;
        /// <summary>items:create on this game. False until PermissionsChecked.</summary>
        public bool CanCreate => StudioSession.HasPermission(PERMISSION_CREATE);
        /// <summary>items:update on this game. False until PermissionsChecked.</summary>
        public bool CanUpdate => StudioSession.HasPermission(PERMISSION_UPDATE);
        /// <summary>True when the studio sign-in waits for an authenticator code. Call VerifyTwoFactor.</summary>
        public bool IsTwoFactorPending => StudioSession.IsTwoFactorPending;
        public ItemDefinitionInput TestInput => this.testInput;
        public string TestItemDefUuid => this.testItemDefUuid;

        /// <summary>Signs the .env USERNAME and PASSWORD in as a studio client. Create and UpdateById do this on their own when needed.</summary>
        public void Login(Action onSuccess, Action onTwoFactorRequired, Action<string> onError)
        {
            StudioSession.Login(onSuccess, onTwoFactorRequired, onError);
        }

        /// <summary>Completes a studio sign-in that needs an authenticator code.</summary>
        public void VerifyTwoFactor(string code, Action onSuccess, Action<string> onError)
        {
            StudioSession.VerifyTwoFactor(code, onSuccess, onError);
        }

        /// <summary>POST /api/v1/games/{game_id}/items. Save the returned id to update this item later.</summary>
        public void Create(ItemDefinitionInput input, Action<ItemDefinitionData> onSuccess, Action<string> onError)
        {
#if UNITY_EDITOR
            _ = this.SendItemAndReport("POST", null, input, onSuccess, onError);
#else
            onError?.Invoke(StudioSession.EDITOR_ONLY_ERROR);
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
            onError?.Invoke(StudioSession.EDITOR_ONLY_ERROR);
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
            onError?.Invoke(StudioSession.EDITOR_ONLY_ERROR);
#endif
        }

        /// <summary>Forgets the shared studio token kept in memory (also signs EntityDefinitionWriter out).</summary>
        public void Logout()
        {
            StudioSession.Logout();
        }

#if UNITY_EDITOR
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

            string endpoint = $"/api/v1/games/{gameId}/items";
            if (!string.IsNullOrEmpty(itemDefUuid))
                endpoint += "/" + UnityWebRequest.EscapeURL(itemDefUuid);

            string requiredPermission = isRead ? null : string.IsNullOrEmpty(itemDefUuid) ? PERMISSION_CREATE : PERMISSION_UPDATE;
            (StudioSession.HttpResult result, string error) = await StudioSession.SendAuthorizedAsync(method, endpoint, body, requiredPermission);
            if (error != null)
                return (null, error);

            ItemDefinitionData definition = ParseItem(result.Body);
            if (definition == null || string.IsNullOrEmpty(definition.id))
                return (null, "Response has no item definition.");

            if (SaiServer.Instance.ItemDefinitions != null)
                SaiServer.Instance.ItemDefinitions.Cache(definition);
            return (definition, null);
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
#endif
    }
}
