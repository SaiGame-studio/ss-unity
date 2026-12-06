using System;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;

namespace SaiGame.Services
{
    /// <summary>
    /// Creates and updates item definitions of the SaiServer game.
    /// Uses the SaiAuth login through StudioSession: enter Play mode and log in with SaiAuth first.
    /// Works only inside the Unity Editor; a built player gets an error instead.
    /// </summary>
    public class ItemDefinitionWriter : SaiBehaviour
    {
        private const string PERMISSION_CREATE = "items:create";
        private const string PERMISSION_UPDATE = "items:update";

        [Header("Test Item")]
        [SerializeField] private ItemDefinitionInput testInput = new ItemDefinitionInput();
        [Tooltip("ID returned by Create. Update sends to this ID.")]
        [SerializeField] private string testItemDefUuid = "";

        /// <summary>The SaiServer game ID in Play mode, or empty: the game that items are created and updated in.</summary>
        public string GameId => StudioSession.GameId;
        public bool HasGameId => StudioSession.HasGameId;
        /// <summary>True in Play mode once SaiAuth is logged in.</summary>
        public bool IsLoggedIn => StudioSession.IsLoggedIn;
        /// <summary>True once the SaiAuth user's permissions on this game were read from the server.</summary>
        public bool PermissionsChecked => StudioSession.PermissionsChecked;
        /// <summary>items:create on this game. False until PermissionsChecked.</summary>
        public bool CanCreate => StudioSession.HasPermission(PERMISSION_CREATE);
        /// <summary>items:update on this game. False until PermissionsChecked.</summary>
        public bool CanUpdate => StudioSession.HasPermission(PERMISSION_UPDATE);
        public ItemDefinitionInput TestInput => this.testInput;
        public string TestItemDefUuid => this.testItemDefUuid;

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

            string gameId = this.GameId;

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
