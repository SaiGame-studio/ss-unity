using System;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;

namespace SaiGame.Services
{
    /// <summary>
    /// Creates and updates entity definitions of the .env GAME_ID with USERNAME and PASSWORD from the project's .env file.
    /// The entity APIs need a studio session; the studio token lives in StudioSession and is shared with
    /// ItemDefinitionWriter, so a login or logout from either one applies to both. SaiAuth is not used.
    /// Works in Edit mode and Play mode inside the Unity Editor; a built player gets an error instead.
    /// </summary>
    public class EntityDefinitionWriter : SaiBehaviour
    {
        private const string PERMISSION_MANAGE = "entity:manage";

        [Header("Test Entity")]
        [SerializeField] private EntityDefinitionInput testInput = new EntityDefinitionInput();
        [Tooltip("ID returned by Create. Update sends to this ID.")]
        [SerializeField] private string testEntityDefUuid = "";

        /// <summary>GAME_ID from .env, or empty: the game that entities are created and updated in.</summary>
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
        /// <summary>entity:manage on this game (create and update). False until PermissionsChecked.</summary>
        public bool CanManage => StudioSession.HasPermission(PERMISSION_MANAGE);
        /// <summary>True when the studio sign-in waits for an authenticator code. Call VerifyTwoFactor.</summary>
        public bool IsTwoFactorPending => StudioSession.IsTwoFactorPending;
        public EntityDefinitionInput TestInput => this.testInput;
        public string TestEntityDefUuid => this.testEntityDefUuid;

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

        /// <summary>POST /api/v1/games/{game_id}/entity-definitions. Save the returned id to update this entity later.</summary>
        public void Create(EntityDefinitionInput input, Action<EntityDefinitionData> onSuccess, Action<string> onError)
        {
#if UNITY_EDITOR
            _ = this.SendEntityAndReport("POST", null, input, onSuccess, onError);
#else
            onError?.Invoke(StudioSession.EDITOR_ONLY_ERROR);
#endif
        }

        /// <summary>GET /api/v1/games/{game_id}/entity-definitions/{entityDefUuid}. Use EntityDefinitionInput.FromData to edit the result.</summary>
        public void GetById(string entityDefUuid, Action<EntityDefinitionData> onSuccess, Action<string> onError)
        {
#if UNITY_EDITOR
            if (string.IsNullOrWhiteSpace(entityDefUuid))
            {
                onError?.Invoke("Entity definition ID is required.");
                return;
            }
            _ = this.SendEntityAndReport("GET", entityDefUuid.Trim(), null, onSuccess, onError);
#else
            onError?.Invoke(StudioSession.EDITOR_ONLY_ERROR);
#endif
        }

        /// <summary>PATCH /api/v1/games/{game_id}/entity-definitions/{entityDefUuid} with every field of input except entity_key.</summary>
        public void UpdateById(string entityDefUuid, EntityDefinitionInput input, Action<EntityDefinitionData> onSuccess, Action<string> onError)
        {
#if UNITY_EDITOR
            if (string.IsNullOrWhiteSpace(entityDefUuid))
            {
                onError?.Invoke("Entity definition ID is required.");
                return;
            }
            _ = this.SendEntityAndReport("PATCH", entityDefUuid.Trim(), input, onSuccess, onError);
#else
            onError?.Invoke(StudioSession.EDITOR_ONLY_ERROR);
#endif
        }

        /// <summary>Forgets the shared studio token kept in memory (also signs ItemDefinitionWriter out).</summary>
        public void Logout()
        {
            StudioSession.Logout();
        }

#if UNITY_EDITOR
        private async Task SendEntityAndReport(string method, string entityDefUuid, EntityDefinitionInput input, Action<EntityDefinitionData> onSuccess, Action<string> onError)
        {
            EntityDefinitionData definition = null;
            string error;
            try
            {
                (definition, error) = await this.SendEntityAsync(method, entityDefUuid, input);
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

        private async Task<(EntityDefinitionData, string)> SendEntityAsync(string method, string entityDefUuid, EntityDefinitionInput input)
        {
            bool isRead = method == "GET";
            if (input == null && !isRead)
                return (null, "Entity definition input is required.");
            if (SaiServer.Instance == null)
                return (null, "SaiServer not found in the open scene.");

            string gameId = this.EnvGameId;
            if (string.IsNullOrEmpty(gameId))
                return (null, "Set GAME_ID in .env first.");

            string body = null;
            try
            {
                if (!isRead)
                    body = BuildEntityJson(input, string.IsNullOrEmpty(entityDefUuid));
            }
            catch (Exception exception)
            {
                return (null, $"Invalid stats, abilities or metadata JSON: {exception.Message}");
            }

            string endpoint = $"/api/v1/games/{gameId}/entity-definitions";
            if (!string.IsNullOrEmpty(entityDefUuid))
                endpoint += "/" + UnityWebRequest.EscapeURL(entityDefUuid);

            (StudioSession.HttpResult result, string error) =
                await StudioSession.SendAuthorizedAsync(method, endpoint, body, isRead ? null : PERMISSION_MANAGE);
            if (error != null)
                return (null, error);

            EntityDefinitionData definition = ParseEntity(result.Body);
            if (definition == null || string.IsNullOrEmpty(definition.id))
                return (null, "Response has no entity definition.");
            return (definition, null);
        }

        /// <summary>Create sends entity_key; update sends is_active instead. Empty optional fields are not sent.</summary>
        private static string BuildEntityJson(EntityDefinitionInput input, bool isCreate)
        {
            JObject json = new JObject
            {
                ["entity_type"] = input.entity_type ?? "",
                ["name"] = input.name ?? "",
            };
            if (isCreate)
                json["entity_key"] = input.entity_key ?? "";
            else
                json["is_active"] = input.is_active;
            if (!string.IsNullOrWhiteSpace(input.description))
                json["description"] = input.description;
            if (!string.IsNullOrWhiteSpace(input.icon_url))
                json["icon_url"] = input.icon_url;
            if (!string.IsNullOrWhiteSpace(input.rarity))
                json["rarity"] = input.rarity;
            if (!string.IsNullOrWhiteSpace(input.stats))
                json["stats"] = JObject.Parse(input.stats);
            if (!string.IsNullOrWhiteSpace(input.abilities))
                json["abilities"] = JArray.Parse(input.abilities);
            if (!string.IsNullOrWhiteSpace(input.metadata))
                json["metadata"] = JObject.Parse(input.metadata);
            return json.ToString(Newtonsoft.Json.Formatting.None);
        }

        /// <summary>The entity APIs return the definition object itself, with stats, abilities and metadata as JSON.</summary>
        private static EntityDefinitionData ParseEntity(string body)
        {
            JObject json = JObject.Parse(body);
            return new EntityDefinitionData
            {
                id = (string)json["id"],
                game_id = (string)json["game_id"],
                entity_key = (string)json["entity_key"],
                entity_type = (string)json["entity_type"],
                name = (string)json["name"],
                description = (string)json["description"],
                icon_url = (string)json["icon_url"],
                rarity = (string)json["rarity"],
                stats = JsonOrEmpty(json["stats"]),
                abilities = JsonOrEmpty(json["abilities"]),
                metadata = JsonOrEmpty(json["metadata"]),
                is_active = (bool?)json["is_active"] ?? false,
            };
        }

        private static string JsonOrEmpty(JToken token)
        {
            return token == null || token.Type == JTokenType.Null ? "" : token.ToString(Newtonsoft.Json.Formatting.None);
        }
#endif
    }
}
