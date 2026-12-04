using System;
using UnityEngine;

namespace SaiGame.Services
{
    /// <summary>Fields sent to the create and update item definition APIs.</summary>
    [Serializable]
    public class ItemDefinitionInput
    {
        public string item_code;
        public string name;
        public string description;
        [Tooltip("A value from GET /api/v1/items/categories, e.g. weapon")]
        public string category;
        [Tooltip("A value from GET /api/v1/items/rarities, e.g. common")]
        public string rarity;
        [Tooltip("JSON object, e.g. {\"attack\": 10}. Empty is not sent. Replaces the whole object on update.")]
        [TextArea(1, 6)] public string base_stats;
        [Tooltip("JSON object. Empty is not sent. Replaces the whole object on update.")]
        [TextArea(1, 6)] public string metadata;
        public bool is_stackable;
        [Tooltip("0 is not sent")]
        public int max_stack_size;
        [Tooltip("0 is not sent")]
        public int max_owned_quantity;
        public int grid_width = 1;
        public int grid_height = 1;

        /// <summary>Copies a loaded item definition into an input, ready to edit and send to UpdateById.</summary>
        public static ItemDefinitionInput FromData(ItemDefinitionData data)
        {
            if (data == null)
                return null;

            return new ItemDefinitionInput
            {
                item_code = data.item_code,
                name = data.name,
                description = data.description,
                category = data.category,
                rarity = data.rarity,
                base_stats = data.base_stats,
                metadata = data.metadata,
                is_stackable = data.is_stackable,
                max_stack_size = data.max_stack_size,
                max_owned_quantity = data.max_owned_quantity,
                grid_width = data.grid_width,
                grid_height = data.grid_height,
            };
        }
    }
}
