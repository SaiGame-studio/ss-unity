using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace SaiGame.Services
{
    /// <summary>
    /// Creates and updates entity pools, with their entries, of the SaiServer game.
    /// Uses the SaiAuth login through StudioSession: enter Play mode and log in with SaiAuth first.
    /// Works only inside the Unity Editor; a built player gets an error instead.
    /// </summary>
    public class EntityPoolWriter : SaiBehaviour
    {
        private const string PERMISSION_MANAGE = "entity:manage";
        private const long HTTP_CONFLICT = 409;

        [Header("Test Pool")]
        [SerializeField] private EntityPoolInput testInput = new EntityPoolInput();
        [Tooltip("ID returned by Create. Update sends to this ID.")]
        [SerializeField] private string testPoolUuid = "";

        /// <summary>The SaiServer game ID in Play mode, or empty: the game that pools are created and updated in.</summary>
        public string GameId => StudioSession.GameId;
        public bool HasGameId => StudioSession.HasGameId;
        /// <summary>True in Play mode once SaiAuth is logged in.</summary>
        public bool IsLoggedIn => StudioSession.IsLoggedIn;
        /// <summary>True once the SaiAuth user's permissions on this game were read from the server.</summary>
        public bool PermissionsChecked => StudioSession.PermissionsChecked;
        /// <summary>entity:manage on this game (create and update). False until PermissionsChecked.</summary>
        public bool CanManage => StudioSession.HasPermission(PERMISSION_MANAGE);
        public EntityPoolInput TestInput => this.testInput;
        public string TestPoolUuid => this.testPoolUuid;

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
            if (!TryBuildMetadata(input, out SaiJson metadata, out error))
                return (null, error, false);

            SaiJson createBody = SaiJson.NewObject();
            createBody["pool_key"] = input.pool_key ?? "";
            createBody["name"] = input.name ?? "";
            if (!string.IsNullOrWhiteSpace(input.description))
                createBody["description"] = input.description;

            string poolsEndpoint = $"/api/v1/games/{gameId}/entity-pools";
            (StudioSession.HttpResult result, string createError) =
                await StudioSession.SendAuthorizedAsync("POST", poolsEndpoint, ToJson(createBody), PERMISSION_MANAGE);
            if (createError != null)
                return (null, createError, result.Status == HTTP_CONFLICT);

            string poolId = SaiJson.ParseObject(result.Body)["id"]?.AsString;
            if (string.IsNullOrEmpty(poolId))
                return (null, "Response has no entity pool.", false);
            string poolEndpoint = PoolEndpoint(gameId, poolId);

            if (metadata != null || !input.is_active)
            {
                SaiJson patchBody = SaiJson.NewObject();
                patchBody["is_active"] = input.is_active;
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
            string gameId = this.GameId;
            (StudioSession.HttpResult result, string error) =
                await StudioSession.SendAuthorizedAsync("GET", $"/api/v1/games/{gameId}/entity-pools", null);
            if (error != null)
                return (null, $"pool_key {poolKey} already exists, but reading the pools failed: {error}");

            foreach (SaiJson pool in SaiJson.ParseArray(result.Body).Items)
            {
                if (pool["pool_key"]?.AsString == poolKey)
                    return await this.ReadAsync(PoolEndpoint(gameId, pool["id"]?.AsString));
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
            foreach (SaiJson json in SaiJson.ParseArray(result.Body).Items)
            {
                definitions.Add(new EntityDefinitionData
                {
                    id = json["id"]?.AsString,
                    entity_key = json["entity_key"]?.AsString,
                    entity_type = json["entity_type"]?.AsString,
                    name = json["name"]?.AsString,
                    rarity = json["rarity"]?.AsString,
                    is_active = json["is_active"]?.AsBool ?? false,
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
            SaiJson body = SaiJson.NewObject();
            body["entity_definition_id"] = entityDefinitionId;
            body["weight"] = weight;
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
            if (!TryBuildMetadata(input, out SaiJson metadata, out error))
                return (null, error);

            SaiJson patchBody = SaiJson.NewObject();
            patchBody["name"] = input.name ?? "";
            patchBody["description"] = input.description ?? "";
            patchBody["is_active"] = input.is_active;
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
            gameId = this.GameId;
            if (isWrite && input == null)
                return "Entity pool input is required.";
            if (SaiServer.Instance == null)
                return "SaiServer not found in the open scene.";
            return null;
        }

        private static bool TryBuildMetadata(EntityPoolInput input, out SaiJson metadata, out string error)
        {
            metadata = null;
            error = null;
            try
            {
                if (!string.IsNullOrWhiteSpace(input.metadata))
                    metadata = SaiJson.ParseObject(input.metadata);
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

        private static string ToJson(SaiJson json)
        {
            return json.ToJson();
        }

        /// <summary>GET returns the pool object itself with an entries array; metadata stays as raw JSON.</summary>
        private static EntityPoolData ParsePool(string body)
        {
            SaiJson json = SaiJson.ParseObject(body);
            EntityPoolData pool = new EntityPoolData
            {
                id = json["id"]?.AsString,
                game_id = json["game_id"]?.AsString,
                pool_key = json["pool_key"]?.AsString,
                name = json["name"]?.AsString,
                description = json["description"]?.AsString,
                metadata = json["metadata"] == null || json["metadata"].IsNull
                    ? ""
                    : json["metadata"].ToJson(),
                is_active = json["is_active"]?.AsBool ?? false,
            };
            SaiJson entries = json["entries"];
            if (entries != null && entries.Kind == SaiJsonKind.Array)
            {
                foreach (SaiJson entry in entries.Items)
                {
                    pool.entries.Add(new EntityPoolEntryData
                    {
                        id = entry["id"]?.AsString,
                        entity_definition_id = entry["entity_definition_id"]?.AsString,
                        weight = entry["weight"]?.AsInt ?? 0,
                        entity_key = entry["entity_key"]?.AsString,
                        entity_type = entry["entity_type"]?.AsString,
                        entity_name = entry["entity_name"]?.AsString,
                    });
                }
            }
            return pool;
        }
#endif
    }
}
