using System;
using UnityEngine;

namespace SaiGame.Services
{
    /// <summary>Fields sent to the create and update entity pool APIs. Entries are added and removed one at a time with AddEntry and RemoveEntry.</summary>
    [Serializable]
    public class EntityPoolInput
    {
        [Tooltip("Unique in the game: a lowercase letter, then lowercase letters, digits or _ (64 at most). Sent on create only.")]
        public string pool_key;
        public string name;
        public string description;
        [Tooltip("JSON object of strings, string arrays or nested objects. Empty is not sent. Replaces the whole object.")]
        [TextArea(1, 6)] public string metadata;
        public bool is_active = true;

        /// <summary>Copies a loaded entity pool's fields into an input, ready to edit and send to UpdateById.</summary>
        public static EntityPoolInput FromData(EntityPoolData data)
        {
            if (data == null)
                return null;

            return new EntityPoolInput
            {
                pool_key = data.pool_key,
                name = data.name,
                description = data.description,
                metadata = data.metadata,
                is_active = data.is_active,
            };
        }
    }
}
