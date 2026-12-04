using System;
using System.Collections.Generic;

namespace SaiGame.Services
{
    /// <summary>An entity pool returned by the entity pool APIs.</summary>
    [Serializable]
    public class EntityPoolData
    {
        public string id;
        public string game_id;
        public string pool_key;
        public string name;
        public string description;
        // Raw JSON object string
        public string metadata;
        public bool is_active;
        public List<EntityPoolEntryData> entries = new List<EntityPoolEntryData>();
    }
}
