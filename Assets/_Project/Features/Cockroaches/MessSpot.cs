using System;
using Dormitory7.Core;
using Dormitory7.Data;
using Dormitory7.Interaction;
using Dormitory7.UI;
using UnityEngine;

namespace Dormitory7.Features.Cockroaches
{
    public enum MessType
    {
        Puddle = 0,
        TrashPile = 1
    }

    public class MessSpot : MonoBehaviour, IHoldInteractable
    {
        public static event Action<MessSpot> OnAnyMessCleaned;

        [SerializeField] private BalanceConfig balanceConfig;
        [SerializeField] private MessType messType = MessType.Puddle;

        public bool IsCleaned { get; private set; }
        public float CleanProgress { get; private set; }
        public MessType Type => messType;

        private DormStatsManager _stats;
        private Vector3 _initialScale;
        private Vector3 _surfaceCenter;

        public float HoldDuration => balanceConfig != null ? Mathf.Max(0.5f, balanceConfig.cleanHoldSeconds) : 1.8f;

        private void Awake()
        {
            if (balanceConfig == null)
                balanceConfig = ScriptableObject.CreateInstance<BalanceConfig>();
            _initialScale = transform.localScale;
            var mesh = GetComponent<MeshFilter>()?.sharedMesh;
            if (mesh != null)
                _surfaceCenter = mesh.bounds.center;
        }

        private void Start()
        {
            _stats = FindAnyObjectByType<DormStatsManager>();
        }

        private void Update()
        {
            if (IsCleaned || _stats == null || balanceConfig == null) return;
            if (GameStateManager.Instance != null && GameStateManager.Instance.CurrentState != GameState.Playing)
                return;

            _stats.ModifyTrash((balanceConfig.messTrashPerMinute / 60f) * Time.deltaTime);
        }

        public bool ApplyMopCleaning(float deltaTime)
        {
            if (IsCleaned) return false;
            float duration = HoldDuration;
            CleanProgress = Mathf.Clamp01(CleanProgress + deltaTime / duration);
            UpdatePuddleScale();

            if (CleanProgress >= 1f)
            {
                CompleteCleaning();
                return true;
            }
            return false;
        }

        private void CompleteCleaning()
        {
            if (IsCleaned) return;
            IsCleaned = true;

            float reduction = balanceConfig != null ? balanceConfig.cleanTrashReduction : 5f;
            if (_stats != null)
                _stats.ModifyTrash(-reduction);

            string label = messType == MessType.Puddle ? "Калюжу витерто" : "Бруд витерто";
            HudController.Instance?.ShowToast($"{label}! (-{Mathf.RoundToInt(reduction)}% Трешу)");
            OnAnyMessCleaned?.Invoke(this);
            gameObject.SetActive(false);
        }

        public string GetPrompt(PlayerContext context)
        {
            if (IsCleaned) return "";
            string noun = messType == MessType.Puddle ? "калюжу" : "бруд";
            string subject = messType == MessType.Puddle ? "Калюжа" : "Бруд";
            bool hasMop = context.Inventory != null && context.Inventory.HasActiveItemWithId("mop");
            return hasMop
                ? $"[Утрим. ЛКМ або E] Прибрати {noun} шваброю"
                : $"{subject} — візьміть швабру, щоб прибрати";
        }

        public bool CanInteract(PlayerContext context)
        {
            if (IsCleaned || context.Inventory == null) return false;
            return context.Inventory.HasActiveItemWithId("mop");
        }

        public void OnHoldStart(PlayerContext context) { }

        public void OnHoldProgress(PlayerContext context, float normalizedProgress)
        {
            CleanProgress = Mathf.Max(CleanProgress, normalizedProgress);
            UpdatePuddleScale();
            if (CleanProgress < 1f)
                context.Inventory?.PlayMopStroke(GetMopTarget(context.CameraTransform));
        }

        public Vector3 GetMopTarget(Transform camera)
        {
            Vector3 surface = transform.TransformPoint(_surfaceCenter);
            if (camera == null) return surface;

            var ray = new Ray(camera.position, camera.forward);
            if (new Plane(Vector3.up, surface).Raycast(ray, out float distance))
            {
                Vector3 aimed = ray.GetPoint(distance);
                return surface + Vector3.ClampMagnitude(aimed - surface, 0.28f);
            }

            return surface;
        }

        private void UpdatePuddleScale()
        {
            float scaleFactor = Mathf.Lerp(1f, 0.25f, CleanProgress);
            transform.localScale = new Vector3(_initialScale.x * scaleFactor, _initialScale.y, _initialScale.z * scaleFactor);
        }

        public void OnHoldCancel(PlayerContext context) { }

        public void Interact(PlayerContext context)
        {
            CompleteCleaning();
        }
    }
}
