using System;

namespace SaiGame.Services
{
    /// <summary>An entry of an entity pool returned by the entity pool APIs.</summary>
    [Serializable]
    public class EntityPoolEntryData
    {
        public string id;
        public string entity_definition_id;
        public int weight;
        public string entity_key;
        public string entity_type;
        public string entity_name;
    }
}
