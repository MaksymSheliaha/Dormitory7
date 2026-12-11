using System;
using System.Collections.Generic;
using Dormitory7.Core;
using Dormitory7.Data;
using UnityEngine;

namespace Dormitory7.Features.Repairs
{
    public class HazardDirector : MonoBehaviour
    {
        [SerializeField] private BalanceConfig balanceConfig;
        [SerializeField] private DayTimeController dayTimeController;
        [SerializeField] private List<RepairableHazard> hazards = new List<RepairableHazard>();

        public int HazardsTriggeredToday { get; private set; }
        public int DailyHazardQuota { get; private set; } = 1;

        public event Action<RepairableHazard> OnHazardTriggered;

        private float _nextHazardTimer = 70f;

        private void Awake()
        {
            if (hazards == null)
                hazards = new List<RepairableHazard>();

            if (dayTimeController == null)
                dayTimeController = FindAnyObjectByType<DayTimeController>();
            if (balanceConfig == null)
            {
                var stats = FindAnyObjectByType<DormStatsManager>();
                balanceConfig = stats != null && stats.Config != null
                    ? stats.Config
                    : ScriptableObject.CreateInstance<BalanceConfig>();
            }

            SetupAdditionalToiletHazards();
            RegisterSceneHazards();
        }

        private void OnEnable()
        {
            if (dayTimeController != null)
                dayTimeController.OnDayAdvanced += HandleDayAdvanced;
        }

        private void OnDisable()
        {
            if (dayTimeController != null)
                dayTimeController.OnDayAdvanced -= HandleDayAdvanced;
        }

        private void Start()
        {
            int day = dayTimeController != null ? dayTimeController.CurrentDay : 1;
            ConfigureForDay(day);
        }

        private void HandleDayAdvanced(int newDay, string _)
        {
            ConfigureForDay(newDay);
        }

        public void ConfigureForDay(int day)
        {
            HazardsTriggeredToday = 0;

            // Day 1: 1 scheduled random hazard, Day 2-3: 1-2, Day 4: 2, Day 5 (Friday Climax): 3
            DailyHazardQuota = day switch
            {
                <= 1 => 1,
                2 => 2,
                3 => 2,
                4 => 2,
                _ => 3
            };

            _nextHazardTimer = ComputeHazardIntervalSeconds(day) * 0.55f;

            // On Friday Climax (Day 5), immediately kick off a fresh hazard if fewer than 2 are broken
            if (day >= 5 && CountBrokenHazards() < 2)
                TriggerRandomWorkingHazard();
        }

        public float ComputeHazardIntervalSeconds(int day)
        {
            float baseInterval = balanceConfig != null ? balanceConfig.baseHazardIntervalSeconds : 110f;
            float dayScale = Mathf.Max(0.45f, 1f - (Mathf.Clamp(day, 1, 5) - 1) * 0.12f);
            if (day >= 5 && balanceConfig != null)
                dayScale *= balanceConfig.fridayHazardIntervalMultiplier;
            return Mathf.Max(22f, baseInterval * dayScale);
        }

        private void Update()
        {
            if (GameStateManager.Instance != null && GameStateManager.Instance.CurrentState != GameState.Playing)
                return;
            if (HazardsTriggeredToday >= DailyHazardQuota)
                return;

            _nextHazardTimer -= Time.deltaTime;
            if (_nextHazardTimer <= 0f)
            {
                int day = dayTimeController != null ? dayTimeController.CurrentDay : 1;
                _nextHazardTimer = ComputeHazardIntervalSeconds(day);
                TriggerRandomWorkingHazard();
            }
        }

        public RepairableHazard TriggerRandomWorkingHazard()
        {
            RegisterSceneHazards();

            var candidates = new List<RepairableHazard>();
            for (int i = 0; i < hazards.Count; i++)
            {
                var h = hazards[i];
                if (h != null && !h.IsBroken)
                    candidates.Add(h);
            }

            if (candidates.Count == 0)
                return null;

            RepairableHazard chosen = candidates[UnityEngine.Random.Range(0, candidates.Count)];
            chosen.TriggerBreakdown(silent: false);
            HazardsTriggeredToday++;
            OnHazardTriggered?.Invoke(chosen);
            return chosen;
        }

        public int CountBrokenHazards()
        {
            RegisterSceneHazards();

            int count = 0;
            for (int i = 0; i < hazards.Count; i++)
            {
                if (hazards[i] != null && hazards[i].IsBroken)
                    count++;
            }
            return count;
        }

        private void RegisterSceneHazards()
        {
            // Treat the inspector list as a seed, not an allow-list. A partial list
            // must not exclude additional toilet bowls or other scene hazards.
            var sceneHazards = FindObjectsByType<RepairableHazard>();
            for (int i = 0; i < sceneHazards.Length; i++)
            {
                var hazard = sceneHazards[i];
                if (hazard != null && !hazards.Contains(hazard))
                    hazards.Add(hazard);
            }
        }

        private void SetupAdditionalToiletHazards()
        {
            const string toiletNamePrefix = "GenoaToilet_Stall";
            RepairableHazard visualTemplate = null;
            RepairableHazard[] existingHazards = FindObjectsByType<RepairableHazard>();
            for (int i = 0; i < existingHazards.Length; i++)
            {
                var candidate = existingHazards[i];
                if (candidate != null && candidate.Type == HazardType.CloggedToilet && candidate.HasToiletOverflowVisual)
                {
                    visualTemplate = candidate;
                    break;
                }
            }

            if (visualTemplate == null)
                return;

            Transform[] sceneTransforms = FindObjectsByType<Transform>();
            for (int i = 0; i < sceneTransforms.Length; i++)
            {
                Transform toilet = sceneTransforms[i];
                if (toilet == null ||
                    !toilet.name.StartsWith(toiletNamePrefix, StringComparison.OrdinalIgnoreCase) ||
                    (toilet.parent != null && toilet.parent.name.StartsWith(toiletNamePrefix, StringComparison.OrdinalIgnoreCase)) ||
                    toilet.GetComponentInParent<RepairableHazard>() != null)
                    continue;

                Renderer[] renderers = toilet.GetComponentsInChildren<Renderer>(true);
                if (renderers.Length == 0 ||
                    !RepairableHazard.TryCreateAdditionalToiletHazard(toilet, visualTemplate, balanceConfig, out _))
                    continue;

                AddToiletSabotageCollider(toilet, renderers);
            }
        }

        private static void AddToiletSabotageCollider(Transform toilet, Renderer[] renderers)
        {
            bool foundRenderer = false;
            Bounds worldBounds = default;
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null) continue;

                if (!foundRenderer)
                {
                    worldBounds = renderer.bounds;
                    foundRenderer = true;
                }
                else
                {
                    worldBounds.Encapsulate(renderer.bounds);
                }
            }

            if (!foundRenderer) return;

            Vector3 min = worldBounds.min;
            Vector3 max = worldBounds.max;
            Bounds localBounds = new Bounds(toilet.InverseTransformPoint(min), Vector3.zero);
            for (int corner = 1; corner < 8; corner++)
            {
                Vector3 worldCorner = new Vector3(
                    (corner & 1) == 0 ? min.x : max.x,
                    (corner & 2) == 0 ? min.y : max.y,
                    (corner & 4) == 0 ? min.z : max.z);
                localBounds.Encapsulate(toilet.InverseTransformPoint(worldCorner));
            }

            var trigger = toilet.gameObject.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.center = localBounds.center;
            trigger.size = localBounds.size * 1.05f;
        }

    }
}
