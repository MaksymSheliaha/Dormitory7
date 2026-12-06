using UnityEngine;

namespace Dormitory7.Data
{
    internal sealed class CheckpointItemCatalog : ScriptableObject
    {
        [SerializeField] private ItemDefinition[] items = System.Array.Empty<ItemDefinition>();

        internal ItemDefinition Find(string itemId)
        {
            foreach (ItemDefinition item in items)
                if (item != null && item.itemId == itemId)
                    return item;
            return null;
        }
    }
}
