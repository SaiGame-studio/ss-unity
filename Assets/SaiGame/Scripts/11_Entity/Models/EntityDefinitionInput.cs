using System;
using UnityEngine;

namespace SaiGame.Services
{
    /// <summary>Fields sent to the create and update entity definition APIs.</summary>
    [Serializable]
    public class EntityDefinitionInput
    {
        [Tooltip("Unique in the game. Sent on create only; the server does not change it on update.")]
        public string entity_key;
        [Tooltip("A value from GET /api/v1/entity-definitions/types: enemy, room, relic, defense_unit, boss, npc, other")]
        public string entity_type;
        public string name;
        [Tooltip("Empty is not sent")]
        public string description;
        [Tooltip("Empty is not sent")]
        public string icon_url;
        [Tooltip("common, uncommon, rare, epic, legendary, set_item, mythic or Unique. Empty is not sent.")]
        public string rarity;
        [Tooltip("JSON object, e.g. {\"hp\": 100}. Empty is not sent. Replaces the whole object on update.")]
        [TextArea(1, 6)] public string stats;
        [Tooltip("JSON array of effects, each with a unique \"id\". Empty is not sent. Replaces the whole array on update.")]
        [TextArea(1, 6)] public string abilities;
        [Tooltip("JSON object. Empty is not sent. Replaces the whole object on update.")]
        [TextArea(1, 6)] public string metadata;
        [Tooltip("Sent on update only")]
        public bool is_active = true;

        /// <summary>Copies a loaded entity definition into an input, ready to edit and send to UpdateById.</summary>
        public static EntityDefinitionInput FromData(EntityDefinitionData data)
        {
            if (data == null)
                return null;

            return new EntityDefinitionInput
            {
                entity_key = data.entity_key,
                entity_type = data.entity_type,
                name = data.name,
                description = data.description,
                icon_url = data.icon_url,
                rarity = data.rarity,
                stats = data.stats,
                abilities = data.abilities,
                metadata = data.metadata,
                is_active = data.is_active,
            };
        }
    }
}
