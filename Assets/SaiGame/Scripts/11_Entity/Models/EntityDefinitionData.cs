using System;

namespace SaiGame.Services
{
    /// <summary>An entity definition returned by the entity definition APIs.</summary>
    [Serializable]
    public class EntityDefinitionData
    {
        public string id;
        public string game_id;
        public string entity_key;
        public string entity_type;
        public string name;
        public string description;
        public string icon_url;
        public string rarity;
        // Raw JSON object string
        public string stats;
        // Raw JSON array string
        public string abilities;
        // Raw JSON object string
        public string metadata;
        public bool is_active;
    }
}
