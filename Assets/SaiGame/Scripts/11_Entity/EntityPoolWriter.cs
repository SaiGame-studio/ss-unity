using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;

namespace SaiGame.Services
{
    /// <summary>
    /// Creates and updates entity pools, with their entries, of the .env GAME_ID with USERNAME and PASSWORD
    /// from the project's .env file. The studio token lives in StudioSession and is shared with
    /// ItemDefinitionWriter and EntityDefinitionWriter, so a login or logout from any of them applies to all.
    /// Works in Edit mode and Play mode inside the Unity Editor; a built player gets an error instead.
    /// </summary>
    public class EntityPoolWriter : SaiBehaviour
    {
        private const string PERMISSION_MANAGE = "entity:manage";
        private const long HTTP_CONFLICT = 409;

        [Header("Test Pool")]
        [SerializeField] private EntityPoolInput testInput = new EntityPoolInput();
        [Tooltip("ID returned by Create. Update sends to this ID.")]
        [SerializeField] private string testPoolUuid = "";

        /// <summary>GAME_ID from .env, or empty: the game that pools are created and updated in.</summary>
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
        public EntityPoolInput TestInput => this.testInput;
        public string TestPoolUuid => this.testPoolUuid;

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

        /// <summary>
        /// POST /api/v1/games/{game_id}/entity-pools, then PATCH for metadata and is_active when they are set.
        /// Creates the pool only, without entries. Call AddEntry with the returned id afterwards.
        /// When onExisting is set and the pool_key already exists (409), the existing pool is read back with its
        /// entries and passed to onExisting instead of onError. Nothing is changed on that pool.
        /// </summary>
        public void Create(EntityPoolInput input, Action<EntityPoolData> onSuccess, Action<string> onError,
            Action<EntityPoolData> onExisting = null)
        {
#if UNITY_EDITOR
            _ = this.ReportCreate(this.CreateAsync(input, onExisting != null), onSuccess, onError, onExisting);
#else
            onError?.Invoke(StudioSession.EDITOR_ONLY_ERROR);
#endif
        }

        /// <summary>
        /// GET /api/v1/games/{game_id}/entity-definitions: every entity definition of the game, in one response
        /// (the server does not page this list). Only id, entity_key, entity_type, name, rarity and is_active are filled.
        /// </summary>
        public void ListEntityDefinitions(Action<List<EntityDefinitionData>> onSuccess, Action<string> onError)
        {
#if UNITY_EDITOR
            _ = this.Report(this.ListEntityDefinitionsAsync(), onSuccess, onError);
#else
            onError?.Invoke(StudioSession.EDITOR_ONLY_ERROR);
#endif
        }

        /// <summary>
        /// POST /api/v1/games/{game_id}/entity-pools/{poolUuid}/entries with one entity definition,
        /// then reads the pool back with its entries. Keeps the pool's other entries.
        /// </summary>
        public void AddEntry(string poolUuid, string entityDefinitionId, int weight, Action<EntityPoolData> onSuccess, Action<string> onError)
        {
#if UNITY_EDITOR
            if (string.IsNullOrWhiteSpace(poolUuid) || string.IsNullOrWhiteSpace(entityDefinitionId))
            {
                onError?.Invoke("Entity pool ID and entity definition ID are required.");
                return;
            }
            _ = this.Report(this.AddEntryAsync(poolUuid.Trim(), entityDefinitionId.Trim(), weight), onSuccess, onError);
#else
            onError?.Invoke(StudioSession.EDITOR_ONLY_ERROR);
#endif
        }

        /// <summary>
        /// DELETE /api/v1/games/{game_id}/entity-pools/{poolUuid}/entries/{entryId}, then reads the pool back.
        /// entryId is the entry's own id (EntityPoolEntryData.id), not the entity definition id.
        /// </summary>
        public void RemoveEntry(string poolUuid, string entryId, Action<EntityPoolData> onSuccess, Action<string> onError)
        {
#if UNITY_EDITOR
            if (string.IsNullOrWhiteSpace(poolUuid) || string.IsNullOrWhiteSpace(entryId))
            {
                onError?.Invoke("Entity pool ID and entry ID are required.");
                return;
            }
            _ = this.Report(this.RemoveEntryAsync(poolUuid.Trim(), entryId.Trim()), onSuccess, onError);
#else
            onError?.Invoke(StudioSession.EDITOR_ONLY_ERROR);
#endif
        }

        /// <summary>GET /api/v1/games/{game_id}/entity-pools/{poolUuid}, with its entries. Use EntityPoolInput.FromData to edit the pool fields.</summary>
        public void GetById(string poolUuid, Action<EntityPoolData> onSuccess, Action<string> onError)
        {
#if UNITY_EDITOR
            if (string.IsNullOrWhiteSpace(poolUuid))
            {
                onError?.Invoke("Entity pool ID is required.");
                return;
            }
            _ = this.Report(this.GetAsync(poolUuid.Trim()), onSuccess, onError);
#else
            onError?.Invoke(StudioSession.EDITOR_ONLY_ERROR);
#endif
        }

        /// <summary>
        /// PATCH /api/v1/games/{game_id}/entity-pools/{poolUuid} with every field of input except pool_key.
        /// Entries are not changed here: use AddEntry and RemoveEntry.
        /// </summary>
        public void UpdateById(string poolUuid, EntityPoolInput input, Action<EntityPoolData> onSuccess, Action<string> onError)
        {
#if UNITY_EDITOR
            if (string.IsNullOrWhiteSpace(poolUuid))
            {
                onError?.Invoke("Entity pool ID is required.");
                return;
            }
            _ = this.Report(this.UpdateAsync(poolUuid.Trim(), input), onSuccess, onError);
#else
            onError?.Invoke(StudioSession.EDITOR_ONLY_ERROR);
#endif
        }

        /// <summary>Forgets the shared studio token kept in memory (also signs the other definition writers out).</summary>
        public void Logout()
        {
            StudioSession.Logout();
        }

#if UNITY_EDITOR
        private async Task Report<T>(Task<(T, string)> work, Action<T> onSuccess, Action<string> onError)
        {
            T value = default;
            string error;
            try
            {
                (value, error) = await work;
            }
            catch (Exception exception)
            {
                error = exception.Message;
            }

            if (error == null)
                onSuccess?.Invoke(value);
            else
                onError?.Invoke(error);
        }

        private async Task ReportCreate(Task<(EntityPoolData, string, bool)> work, Action<EntityPoolData> onSuccess,
            Action<string> onError, Action<EntityPoolData> onExisting)
        {
            EntityPoolData pool = null;
            string error;
            bool existing = false;
            try
            {
                (pool, error, existing) = await work;
            }
            catch (Exception exception)
            {
                error = exception.Message;
            }

            if (error != null)
                onError?.Invoke(error);
            else if (existing)
                onExisting?.Invoke(pool);
            else
                onSuccess?.Invoke(pool);
        }

        /// <summary>Returns the pool, or an error. existing is true when the pool_key was taken and the pool returned is the one that has it.</summary>
        private async Task<(EntityPoolData pool, string error, bool existing)> CreateAsync(EntityPoolInput input, bool loadExisting)
        {
            (EntityPoolData pool, string error, bool conflict) = await this.CreateNewAsync(input);
            if (!conflict || !loadExisting)
                return (pool, error, false);

            (pool, error) = await this.FindByKeyAsync(input.pool_key);
            return (pool, error, error == null);
        }

        /// <summary>conflict is true when the POST returned 409: the pool_key already exists in this game.</summary>
        private async Task<(EntityPoolData pool, string error, bool conflict)> CreateNewAsync(EntityPoolInput input)
        {
            string error = this.CheckReady(true, input, out string gameId);
            if (error != null)
                return (null, error, false);
            if (!TryBuildMetadata(input, out JObject metadata, out error))
                return (null, error, false);

            JObject createBody = new JObject
            {
                ["pool_key"] = input.pool_key ?? "",
                ["name"] = input.name ?? "",
            };
            if (!string.IsNullOrWhiteSpace(input.description))
                createBody["description"] = input.description;

            string poolsEndpoint = $"/api/v1/games/{gameId}/entity-pools";
            (StudioSession.HttpResult result, string createError) =
                await StudioSession.SendAuthorizedAsync("POST", poolsEndpoint, ToJson(createBody), PERMISSION_MANAGE);
            if (createError != null)
                return (null, createError, result.Status == HTTP_CONFLICT);

            string poolId = (string)JObject.Parse(result.Body)["id"];
            if (string.IsNullOrEmpty(poolId))
                return (null, "Response has no entity pool.", false);
            string poolEndpoint = PoolEndpoint(gameId, poolId);

            if (metadata != null || !input.is_active)
            {
                JObject patchBody = new JObject { ["is_active"] = input.is_active };
                if (metadata != null)
                    patchBody["metadata"] = metadata;
                (_, error) = await StudioSession.SendAuthorizedAsync("PATCH", poolEndpoint, ToJson(patchBody), PERMISSION_MANAGE);
                if (error != null)
                    return (null, CreatedButFailed(poolId, "metadata", error), false);
            }

            (EntityPoolData pool, string readError) = await this.ReadAsync(poolEndpoint);
            return readError != null ? (null, CreatedButFailed(poolId, "reading it back", readError), false) : (pool, null, false);
        }

        /// <summary>GET /api/v1/games/{game_id}/entity-pools lists every pool of the game; finds the one with poolKey, then reads it with its entries.</summary>
        private async Task<(EntityPoolData, string)> FindByKeyAsync(string poolKey)
        {
            string gameId = this.EnvGameId;
            (StudioSession.HttpResult result, string error) =
                await StudioSession.SendAuthorizedAsync("GET", $"/api/v1/games/{gameId}/entity-pools", null);
            if (error != null)
                return (null, $"pool_key {poolKey} already exists, but reading the pools failed: {error}");

            foreach (JToken pool in JArray.Parse(result.Body))
            {
                if ((string)pool["pool_key"] == poolKey)
                    return await this.ReadAsync(PoolEndpoint(gameId, (string)pool["id"]));
            }
            return (null, $"pool_key {poolKey} already exists, but no pool with it was found.");
        }

        private async Task<(List<EntityDefinitionData>, string)> ListEntityDefinitionsAsync()
        {
            string error = this.CheckReady(false, null, out string gameId);
            if (error != null)
                return (null, error);

            (StudioSession.HttpResult result, string listError) =
                await StudioSession.SendAuthorizedAsync("GET", $"/api/v1/games/{gameId}/entity-definitions", null);
            if (listError != null)
                return (null, listError);

            List<EntityDefinitionData> definitions = new List<EntityDefinitionData>();
            foreach (JToken json in JArray.Parse(result.Body))
            {
                definitions.Add(new EntityDefinitionData
                {
                    id = (string)json["id"],
                    entity_key = (string)json["entity_key"],
                    entity_type = (string)json["entity_type"],
                    name = (string)json["name"],
                    rarity = (string)json["rarity"],
                    is_active = (bool?)json["is_active"] ?? false,
                });
            }
            return (definitions, null);
        }

        private async Task<(EntityPoolData, string)> AddEntryAsync(string poolUuid, string entityDefinitionId, int weight)
        {
            string error = this.CheckReady(false, null, out string gameId);
            if (error != null)
                return (null, error);

            string poolEndpoint = PoolEndpoint(gameId, poolUuid);
            JObject body = new JObject { ["entity_definition_id"] = entityDefinitionId, ["weight"] = weight };
            (_, error) = await StudioSession.SendAuthorizedAsync("POST", poolEndpoint + "/entries", ToJson(body), PERMISSION_MANAGE);
            if (error != null)
                return (null, error);
            return await this.ReadAsync(poolEndpoint);
        }

        private async Task<(EntityPoolData, string)> RemoveEntryAsync(string poolUuid, string entryId)
        {
            string error = this.CheckReady(false, null, out string gameId);
            if (error != null)
                return (null, error);

            string poolEndpoint = PoolEndpoint(gameId, poolUuid);
            (_, error) = await StudioSession.SendAuthorizedAsync("DELETE",
                poolEndpoint + "/entries/" + UnityWebRequest.EscapeURL(entryId), null, PERMISSION_MANAGE);
            if (error != null)
                return (null, error);
            return await this.ReadAsync(poolEndpoint);
        }

        private async Task<(EntityPoolData, string)> UpdateAsync(string poolUuid, EntityPoolInput input)
        {
            string error = this.CheckReady(true, input, out string gameId);
            if (error != null)
                return (null, error);
            if (!TryBuildMetadata(input, out JObject metadata, out error))
                return (null, error);

            JObject patchBody = new JObject
            {
                ["name"] = input.name ?? "",
                ["description"] = input.description ?? "",
                ["is_active"] = input.is_active,
            };
            if (metadata != null)
                patchBody["metadata"] = metadata;

            string poolEndpoint = PoolEndpoint(gameId, poolUuid);
            (_, error) = await StudioSession.SendAuthorizedAsync("PATCH", poolEndpoint, ToJson(patchBody), PERMISSION_MANAGE);
            if (error != null)
                return (null, error);

            return await this.ReadAsync(poolEndpoint);
        }

        private async Task<(EntityPoolData, string)> GetAsync(string poolUuid)
        {
            string error = this.CheckReady(false, null, out string gameId);
            if (error != null)
                return (null, error);
            return await this.ReadAsync(PoolEndpoint(gameId, poolUuid));
        }

        private async Task<(EntityPoolData, string)> ReadAsync(string poolEndpoint)
        {
            (StudioSession.HttpResult result, string error) = await StudioSession.SendAuthorizedAsync("GET", poolEndpoint, null);
            if (error != null)
                return (null, error);

            EntityPoolData pool = ParsePool(result.Body);
            if (pool == null || string.IsNullOrEmpty(pool.id))
                return (null, "Response has no entity pool.");
            return (pool, null);
        }

        /// <summary>Returns an error when the call cannot start.</summary>
        private string CheckReady(bool isWrite, EntityPoolInput input, out string gameId)
        {
            gameId = this.EnvGameId;
            if (isWrite && input == null)
                return "Entity pool input is required.";
            if (SaiServer.Instance == null)
                return "SaiServer not found in the open scene.";
            if (string.IsNullOrEmpty(gameId))
                return "Set GAME_ID in .env first.";
            return null;
        }

        private static bool TryBuildMetadata(EntityPoolInput input, out JObject metadata, out string error)
        {
            metadata = null;
            error = null;
            try
            {
                if (!string.IsNullOrWhiteSpace(input.metadata))
                    metadata = JObject.Parse(input.metadata);
                return true;
            }
            catch (Exception exception)
            {
                error = $"Invalid metadata JSON: {exception.Message}";
                return false;
            }
        }

        private static string PoolEndpoint(string gameId, string poolUuid)
        {
            return $"/api/v1/games/{gameId}/entity-pools/{UnityWebRequest.EscapeURL(poolUuid)}";
        }

        private static string CreatedButFailed(string poolId, string step, string error)
        {
            return $"Pool {poolId} was created, but {step} failed: {error} Save this ID and use UpdateById.";
        }

        private static string ToJson(JObject json)
        {
            return json.ToString(Newtonsoft.Json.Formatting.None);
        }

        /// <summary>GET returns the pool object itself with an entries array; metadata stays as raw JSON.</summary>
        private static EntityPoolData ParsePool(string body)
        {
            JObject json = JObject.Parse(body);
            EntityPoolData pool = new EntityPoolData
            {
                id = (string)json["id"],
                game_id = (string)json["game_id"],
                pool_key = (string)json["pool_key"],
                name = (string)json["name"],
                description = (string)json["description"],
                metadata = json["metadata"] == null || json["metadata"].Type == JTokenType.Null
                    ? ""
                    : json["metadata"].ToString(Newtonsoft.Json.Formatting.None),
                is_active = (bool?)json["is_active"] ?? false,
            };
            if (json["entries"] is JArray entries)
            {
                foreach (JToken entry in entries)
                {
                    pool.entries.Add(new EntityPoolEntryData
                    {
                        id = (string)entry["id"],
                        entity_definition_id = (string)entry["entity_definition_id"],
                        weight = (int?)entry["weight"] ?? 0,
                        entity_key = (string)entry["entity_key"],
                        entity_type = (string)entry["entity_type"],
                        entity_name = (string)entry["entity_name"],
                    });
                }
            }
            return pool;
        }
#endif
    }
}
