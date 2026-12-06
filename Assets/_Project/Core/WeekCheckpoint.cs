using System;
using System.Collections.Generic;
using Dormitory7.Data;
using Dormitory7.Features.Cooking;
using Dormitory7.Interaction;
using Dormitory7.Player;
using UnityEngine;

namespace Dormitory7.Core
{
    [Serializable]
    internal sealed class WeekCheckpoint
    {
        private const string PreferenceKey = "Dorm7_MorningCheckpoint";
        private const int FormatVersion = 1;

        public int version;
        public int day;
        public float energy;
        public float respect;
        public float trash;
        public int reprimands;
        public int strength;
        public int stamina;
        public float gymBuffRemaining;
        public int bribesUsed;
        public int lastArmWrestleDay;
        public int completedQuestCount;
        public string[] completedWeeklyQuestIds;
        public int activeSlot;
        public SavedItem[] slots;
        public SavedItem carried;
        public string[] consumedSceneItems;

        internal void Write()
        {
            version = FormatVersion;
            PlayerPrefs.SetString(PreferenceKey, JsonUtility.ToJson(this));
            PlayerPrefs.Save();
        }

        internal static WeekCheckpoint Read(int daysInWeek)
        {
            string json = PlayerPrefs.GetString(PreferenceKey);
            if (string.IsNullOrEmpty(json)) return null;

            try
            {
                var checkpoint = JsonUtility.FromJson<WeekCheckpoint>(json);
                if (checkpoint != null && checkpoint.version == FormatVersion &&
                    checkpoint.day >= 2 && checkpoint.day <= daysInWeek &&
                    checkpoint.slots?.Length == QuickInventory.SlotCount &&
                    checkpoint.completedWeeklyQuestIds != null && checkpoint.consumedSceneItems != null &&
                    float.IsFinite(checkpoint.energy) && float.IsFinite(checkpoint.respect) &&
                    float.IsFinite(checkpoint.trash) && float.IsFinite(checkpoint.gymBuffRemaining))
                    return checkpoint;
            }
            catch (ArgumentException exception)
            {
                Debug.LogWarning($"Dorm7 checkpoint could not be read: {exception.Message}");
            }
            return null;
        }

        internal static void Clear()
        {
            if (!PlayerPrefs.HasKey(PreferenceKey)) return;
            PlayerPrefs.DeleteKey(PreferenceKey);
            PlayerPrefs.Save();
        }
    }

    [Serializable]
    internal sealed class SavedItem
    {
        public string itemId;
        public string sceneKey;
        public Vector3 scale;
        public float coolingRemaining;
        public DishState dish;
        public float cookingTime;
        public bool flipped;
        public bool cockroachDish;
        public string owner;
    }

    internal sealed class SceneCheckpointItems
    {
        private readonly Dictionary<string, WorldItem> _sceneItems = new Dictionary<string, WorldItem>();
        private readonly Dictionary<WorldItem, string> _sceneKeys = new Dictionary<WorldItem, string>();

        internal SceneCheckpointItems()
        {
            foreach (var item in UnityEngine.Object.FindObjectsByType<WorldItem>(FindObjectsInactive.Include))
            {
                if (item.Definition == null) continue;
                string key = "";
                for (Transform node = item.transform; node != null; node = node.parent)
                    key = "/" + node.name + "#" + node.GetSiblingIndex() + key;
                if (_sceneItems.TryAdd(key, item))
                    _sceneKeys.Add(item, key);
            }
        }

        internal string GetKey(WorldItem item) => _sceneKeys.GetValueOrDefault(item);

        internal WorldItem Find(string key) =>
            string.IsNullOrEmpty(key) ? null : _sceneItems.GetValueOrDefault(key);

        internal string[] CaptureConsumed()
        {
            var consumed = new List<string>();
            foreach (var entry in _sceneItems)
                if (entry.Value == null)
                    consumed.Add(entry.Key);
            return consumed.ToArray();
        }

        internal void RestoreConsumed(string[] consumed)
        {
            foreach (string key in consumed)
            {
                WorldItem item = Find(key);
                if (item == null) continue;
                item.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(item.gameObject);
                _sceneItems[key] = null;
            }
        }
    }
}
