using System;
using Dormitory7.Audio;
using Dormitory7.Core;
using Dormitory7.Data;
using Dormitory7.Features.Quests;
using Dormitory7.Interaction;
using Dormitory7.NPC;
using Dormitory7.Player;
using Dormitory7.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Dormitory7.Features.Repairs
{
    public enum HazardType
    {
        PipeBurst = 0,
        CloggedToilet = 1,
        ElectricalPanelTrip = 2
    }

    public enum HazardState
    {
        Working = 0,
        Broken = 1,
        Repairing = 2,
        Repaired = 3,
        TemporarilyPatched = 4
    }

    public class RepairableHazard : MonoBehaviour, IInteractable
    {
        [SerializeField] private BalanceConfig balanceConfig;
        [SerializeField] private HazardType hazardType = HazardType.PipeBurst;
        [SerializeField] private bool startBroken = true;
        [SerializeField] private GameObject brokenEffectVisual;
        [SerializeField] private Transform toiletFill;
        [SerializeField] private Transform toiletSpill;
        [SerializeField] private GameObject tempTapeVisual;
        [SerializeField] private Light[] affectedLights;

        public HazardType Type => hazardType;
        public bool HasToiletOverflowVisual => brokenEffectVisual != null && toiletFill != null && toiletSpill != null;
        public HazardState State { get; private set; } = HazardState.Working;
        public float RepairProgress { get; private set; }
        public float TempPatchRemaining { get; private set; }
        public bool IsBroken => State == HazardState.Broken || State == HazardState.Repairing;
        public bool IsYeastFoamSabotaged { get; private set; }

        public static event Action<RepairableHazard, bool> OnAnyHazardRepaired;

        public static bool TryCreateAdditionalToiletHazard(
            Transform toilet,
            RepairableHazard visualTemplate,
            BalanceConfig config,
            out RepairableHazard hazard)
        {
            hazard = null;
            if (toilet == null || visualTemplate == null ||
                !visualTemplate.HasToiletOverflowVisual ||
                toilet.GetComponent<RepairableHazard>() != null)
                return false;

            Transform sourceVisual = visualTemplate.brokenEffectVisual.transform;
            bool hasTargetBounds = TryGetLocalRendererBounds(toilet, null, out Bounds targetBounds);
            bool hasSourceBounds = TryGetLocalRendererBounds(
                visualTemplate.transform,
                visualTemplate.brokenEffectVisual.transform,
                out Bounds sourceBounds);
            float sizeMultiplier = 1f;
            if (hasTargetBounds && hasSourceBounds)
            {
                float targetWidth = Mathf.Max(targetBounds.size.x, targetBounds.size.z);
                float sourceWidth = Mathf.Max(sourceBounds.size.x, sourceBounds.size.z);
                if (sourceWidth > 0.001f)
                    sizeMultiplier = Mathf.Clamp(targetWidth / sourceWidth, 0.35f, 3f);
            }

            var overflowVisual = Instantiate(visualTemplate.brokenEffectVisual, toilet, false);
            overflowVisual.name = "ToiletOverflowVisual";
            overflowVisual.transform.localPosition = hasTargetBounds ? targetBounds.center : sourceVisual.localPosition;
            overflowVisual.transform.localRotation = sourceVisual.localRotation;
            overflowVisual.transform.localScale = sourceVisual.localScale * sizeMultiplier;

            Transform fill = overflowVisual.transform.Find("BowlFill");
            Transform spill = overflowVisual.transform.Find("RimSpill");
            if (fill == null || spill == null)
            {
                Destroy(overflowVisual);
                return false;
            }

            if (hasTargetBounds && hasSourceBounds)
            {
                Vector3 sourceFillPosition = visualTemplate.transform.InverseTransformPoint(visualTemplate.toiletFill.position);
                Vector3 sourceSpillPosition = visualTemplate.transform.InverseTransformPoint(visualTemplate.toiletSpill.position);
                fill.position = toilet.TransformPoint(MapBoundsPosition(sourceFillPosition, sourceBounds, targetBounds));
                spill.position = toilet.TransformPoint(MapBoundsPosition(sourceSpillPosition, sourceBounds, targetBounds));
            }

            hazard = toilet.gameObject.AddComponent<RepairableHazard>();
            hazard.ConfigureAdditionalToilet(config, overflowVisual, fill, spill);
            return true;
        }

        private DormStatsManager _stats;
        private PlayerContext _activeRepairCtx;
        private bool _isTemporaryTapeRepair;
        private float _qteCursor;
        private float _qteDir = 1f;
        private float[] _originalLightIntensities;
        private AudioSource _hazardLoopAudio;
        private float _holdSfxCooldown;
        private Vector3 _toiletFillRest;
        private Vector3 _toiletSpillScale;
        private float _toiletWaterLevel;
        private Renderer[] _toiletWater;
        private MaterialPropertyBlock _toiletWaterColor;
        private bool _runtimeConfigured;

        private InputAction _qteHitAction;
        private InputAction _qteCancelAction;

        private void ConfigureAdditionalToilet(
            BalanceConfig config,
            GameObject overflowVisual,
            Transform fill,
            Transform spill)
        {
            balanceConfig = config != null ? config : balanceConfig;
            hazardType = HazardType.CloggedToilet;
            startBroken = false;
            brokenEffectVisual = overflowVisual;
            toiletFill = fill;
            toiletSpill = spill;

            _toiletFillRest = toiletFill.localPosition;
            _toiletSpillScale = toiletSpill.localScale;
            _toiletWater = brokenEffectVisual.GetComponentsInChildren<Renderer>(true);
            _toiletWaterColor = new MaterialPropertyBlock();
            _runtimeConfigured = true;
            SetState(HazardState.Working);
        }

        private static Vector3 MapBoundsPosition(Vector3 position, Bounds sourceBounds, Bounds targetBounds)
        {
            return new Vector3(
                MapBoundsCoordinate(position.x, sourceBounds.min.x, sourceBounds.size.x, targetBounds.min.x, targetBounds.size.x),
                MapBoundsCoordinate(position.y, sourceBounds.min.y, sourceBounds.size.y, targetBounds.min.y, targetBounds.size.y),
                MapBoundsCoordinate(position.z, sourceBounds.min.z, sourceBounds.size.z, targetBounds.min.z, targetBounds.size.z));
        }

        private static float MapBoundsCoordinate(float value, float sourceMin, float sourceSize, float targetMin, float targetSize)
        {
            if (sourceSize <= 0.001f)
                return targetMin + targetSize * 0.5f;

            float normalizedPosition = (value - sourceMin) / sourceSize;
            normalizedPosition = Mathf.Clamp(normalizedPosition, -0.25f, 1.25f);
            return targetMin + normalizedPosition * targetSize;
        }

        private static bool TryGetLocalRendererBounds(Transform root, Transform excludedRoot, out Bounds bounds)
        {
            bounds = default;
            if (root == null) return false;

            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            bool foundRenderer = false;
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null ||
                    (excludedRoot != null && (renderer.transform == excludedRoot || renderer.transform.IsChildOf(excludedRoot))))
                    continue;

                Bounds worldBounds = renderer.bounds;
                Vector3 min = worldBounds.min;
                Vector3 max = worldBounds.max;
                for (int corner = 0; corner < 8; corner++)
                {
                    Vector3 worldCorner = new Vector3(
                        (corner & 1) == 0 ? min.x : max.x,
                        (corner & 2) == 0 ? min.y : max.y,
                        (corner & 4) == 0 ? min.z : max.z);
                    Vector3 localCorner = root.InverseTransformPoint(worldCorner);
                    if (!foundRenderer)
                    {
                        bounds = new Bounds(localCorner, Vector3.zero);
                        foundRenderer = true;
                    }
                    else
                    {
                        bounds.Encapsulate(localCorner);
                    }
                }
            }

            return foundRenderer;
        }

        private void Awake()
        {
            if (balanceConfig == null)
                balanceConfig = ScriptableObject.CreateInstance<BalanceConfig>();

            if (toiletFill != null && toiletSpill != null)
            {
                _toiletFillRest = toiletFill.localPosition;
                _toiletSpillScale = toiletSpill.localScale;
                _toiletWater = brokenEffectVisual.GetComponentsInChildren<Renderer>(true);
                _toiletWaterColor = new MaterialPropertyBlock();
            }

            _qteHitAction = new InputAction("RepairHit", InputActionType.Button);
            _qteHitAction.AddBinding("<Mouse>/leftButton");
            _qteHitAction.AddBinding("<Keyboard>/space");
            _qteHitAction.AddBinding("<Gamepad>/buttonSouth");

            _qteCancelAction = new InputAction("RepairCancel", InputActionType.Button);
            _qteCancelAction.AddBinding("<Keyboard>/q");
            _qteCancelAction.AddBinding("<Gamepad>/buttonEast");
        }

        private void OnDestroy()
        {
            _qteHitAction?.Dispose();
            _qteCancelAction?.Dispose();
        }

        private void Start()
        {
            _stats = FindAnyObjectByType<DormStatsManager>();

            if (affectedLights != null && affectedLights.Length > 0)
            {
                _originalLightIntensities = new float[affectedLights.Length];
                for (int i = 0; i < affectedLights.Length; i++)
                    _originalLightIntensities[i] = affectedLights[i] != null ? affectedLights[i].intensity : 5.5f;
            }

            if (!_runtimeConfigured)
            {
                if (startBroken)
                    TriggerBreakdown(silent: true);
                else
                    SetState(HazardState.Working);
            }

            EnsureHazardAudioSource();
            UpdateHazardLoopAudio();
        }

        private void EnsureHazardAudioSource()
        {
            if (_hazardLoopAudio != null) return;
            _hazardLoopAudio = GetComponent<AudioSource>();
            if (_hazardLoopAudio == null)
            {
                _hazardLoopAudio = gameObject.AddComponent<AudioSource>();
                _hazardLoopAudio.spatialBlend = 1f;
                _hazardLoopAudio.rolloffMode = AudioRolloffMode.Logarithmic;
                _hazardLoopAudio.minDistance = 1.4f;
                _hazardLoopAudio.maxDistance = 14f;
                _hazardLoopAudio.loop = true;
                _hazardLoopAudio.playOnAwake = false;
                _hazardLoopAudio.volume = 0.45f;
            }
            if (_hazardLoopAudio.clip == null && AudioManager.Instance != null)
            {
                _hazardLoopAudio.clip = hazardType switch
                {
                    HazardType.PipeBurst => AudioManager.Instance.LoopPipeWaterJet,
                    HazardType.ElectricalPanelTrip => AudioManager.Instance.LoopElectricBuzz,
                    _ => AudioManager.Instance.AmbWaterDrip
                };
            }
        }

        private void UpdateHazardLoopAudio()
        {
            EnsureHazardAudioSource();
            if (_hazardLoopAudio == null) return;
            bool shouldPlay = State == HazardState.Broken || State == HazardState.Repairing;
            if (shouldPlay && _hazardLoopAudio.clip != null)
            {
                if (!_hazardLoopAudio.isPlaying) _hazardLoopAudio.Play();
            }
            else if (!shouldPlay && _hazardLoopAudio.isPlaying)
            {
                _hazardLoopAudio.Stop();
            }
        }

        private void Update()
        {
            if (GameStateManager.Instance != null && GameStateManager.Instance.CurrentState != GameState.Playing)
                return;

            if (State == HazardState.Broken || State == HazardState.Repairing)
            {
                if (_stats != null && balanceConfig != null)
                {
                    float perMin = hazardType switch
                    {
                        HazardType.PipeBurst => balanceConfig.pipeBurstTrashPerMinute,
                        HazardType.CloggedToilet => balanceConfig.cloggedToiletTrashPerMinute,
                        HazardType.ElectricalPanelTrip => balanceConfig.electricalTripTrashPerMinute,
                        _ => 2.0f
                    };
                    _stats.ModifyTrash((perMin / 60f) * Time.deltaTime);
                }

                AnimateBrokenVisual();
            }

            if (State == HazardState.TemporarilyPatched)
            {
                TempPatchRemaining -= Time.deltaTime;
                if (TempPatchRemaining <= 0f)
                {
                    TriggerBreakdown(silent: false);
                    HudController.Instance?.ShowToast("Синя ізолента не витримала! Трубу знову прорвало — потрібен Гайковий ключ!");
                }
            }

            if (State == HazardState.Repairing)
            {
                UpdateRepairQte();
            }

            if (toiletFill != null && brokenEffectVisual.activeSelf)
                AnimateToiletOverflow();
        }

        public void TriggerBreakdown(bool silent = false)
        {
            IsYeastFoamSabotaged = false;
            RepairProgress = 0f;
            TempPatchRemaining = 0f;
            SetState(HazardState.Broken);
            if (!silent)
                HudController.Instance?.ShowToast($"АВАРІЯ: {GetHazardDisplayName()}! Рівень Трешу зростає.");
        }

        public void TriggerYeastFoamSabotage()
        {
            if (hazardType != HazardType.CloggedToilet) return;

            IsYeastFoamSabotaged = true;
            RepairProgress = 0f;
            TempPatchRemaining = 0f;
            SetState(HazardState.Broken);

            // Visual foamy swell on OverflowVisual
            if (brokenEffectVisual != null && toiletFill == null)
            {
                brokenEffectVisual.transform.localScale = new Vector3(1.55f, 2.2f, 1.55f);
                var rend = brokenEffectVisual.GetComponentInChildren<Renderer>(true);
                if (rend != null)
                {
                    var mpb = new MaterialPropertyBlock();
                    rend.GetPropertyBlock(mpb);
                    mpb.SetColor("_BaseColor", new Color(0.96f, 0.94f, 0.84f, 0.92f));
                    rend.SetPropertyBlock(mpb);
                }
            }

            float trashSpike = balanceConfig != null ? balanceConfig.yeastSabotageTrashSpike : 8f;
            _stats?.ModifyTrash(trashSpike);

            // Divert Komendant Zinaida Petrivna straight to this toilet wing!
            var komendant = FindAnyObjectByType<KomendantAI>();
            komendant?.NotifyDisturbance(transform.position, "пінний саботаж дріжджами в туалеті");

            QuestManager.Instance?.AddChatMessage(
                "ЧАТ ПОВЕРХУ (ПІНА!)",
                "Хтось кинув пачку дріжджів в унітаз! Піна лізе на підлогу, Зіна біжить туди!",
                isAlert: true);

            AudioManager.Instance?.PlayWrenchRepair(transform.position);
            HudController.Instance?.ShowToast(
                $"САБОТАЖ ДРІЖДЖАМИ! Пінна аварія відволікла Зінаїду Петрівну в це крило (+{Mathf.RoundToInt(trashSpike)}% Трешу)!");
        }

        private void OnCollisionEnter(Collision collision)
        {
            TryConsumeThrownYeast(collision?.collider);
        }

        private void OnTriggerEnter(Collider other)
        {
            TryConsumeThrownYeast(other);
        }

        private void TryConsumeThrownYeast(Collider col)
        {
            if (hazardType != HazardType.CloggedToilet || IsYeastFoamSabotaged || col == null) return;
            var item = col.GetComponentInParent<WorldItem>();
            if (item == null || item.IsHeld || item.Definition == null) return;
            if (item.Definition.itemId != "yeast") return;

            Destroy(item.gameObject);
            TriggerYeastFoamSabotage();
        }

        private void SetState(HazardState newState)
        {
            State = newState;
            bool showBroken = newState == HazardState.Broken || newState == HazardState.Repairing;
            if (toiletFill != null)
            {
                if (newState == HazardState.Broken)
                    _toiletWaterLevel = 1f;
                brokenEffectVisual.SetActive(showBroken || _toiletWaterLevel > 0f);
                UpdateToiletWaterColor();
                UpdateToiletWaterSurface();
            }
            else if (brokenEffectVisual != null)
                brokenEffectVisual.SetActive(showBroken);

            if (tempTapeVisual != null)
                tempTapeVisual.SetActive(newState == HazardState.TemporarilyPatched);

            UpdateAffectedLights(dimmed: showBroken && hazardType == HazardType.ElectricalPanelTrip);
            UpdateHazardLoopAudio();
        }

        private void UpdateAffectedLights(bool dimmed)
        {
            if (affectedLights == null || _originalLightIntensities == null) return;
            for (int i = 0; i < affectedLights.Length; i++)
            {
                if (affectedLights[i] == null) continue;
                affectedLights[i].intensity = dimmed ? _originalLightIntensities[i] * 0.42f : _originalLightIntensities[i];
            }
        }

        private void AnimateBrokenVisual()
        {
            if (brokenEffectVisual == null || toiletFill != null) return;
            float pulse = 0.85f + 0.25f * Mathf.Sin(Time.time * 12f);
            brokenEffectVisual.transform.localScale = Vector3.one * pulse;
        }

        private void AnimateToiletOverflow()
        {
            float target = IsBroken ? 1f - RepairProgress : 0f;
            if (State == HazardState.Broken) target = 1f;
            _toiletWaterLevel = Mathf.MoveTowards(_toiletWaterLevel, target, Time.deltaTime * 1.8f);
            UpdateToiletWaterSurface();
            if (!IsBroken && _toiletWaterLevel == 0f)
                brokenEffectVisual.SetActive(false);
        }

        private void UpdateToiletWaterSurface()
        {
            toiletFill.localPosition = _toiletFillRest - Vector3.up * (0.09f * (1f - _toiletWaterLevel));
            float spillAmount = Mathf.InverseLerp(0.65f, 1f, _toiletWaterLevel);
            toiletSpill.gameObject.SetActive(spillAmount > 0f);
            toiletSpill.localScale = _toiletSpillScale * Mathf.Max(0.01f, spillAmount);
        }

        private void UpdateToiletWaterColor()
        {
            foreach (var water in _toiletWater)
            {
                var color = IsYeastFoamSabotaged ? new Color(0.73f, 0.65f, 0.48f) : water.sharedMaterial.color;
                water.GetPropertyBlock(_toiletWaterColor);
                _toiletWaterColor.SetColor("_BaseColor", color);
                water.SetPropertyBlock(_toiletWaterColor);
            }
        }

        public string GetHazardDisplayName()
        {
            return hazardType switch
            {
                HazardType.PipeBurst => "Прорив труби в умивальнику",
                HazardType.CloggedToilet => "Забитий туалет",
                HazardType.ElectricalPanelTrip => "Вибитий електрощиток",
                _ => "Побутова аварія"
            };
        }

        public string GetPrompt(PlayerContext context)
        {
            bool holdingYeast = hazardType == HazardType.CloggedToilet &&
                                context.Inventory != null &&
                                context.Inventory.HasActiveItemWithId("yeast");

            if (State == HazardState.Working || State == HazardState.Repaired)
            {
                if (holdingYeast)
                    return "[E] Закинути Дріжджі в унітаз (пінний саботаж: відволікає Зіну, +Треш!)";
                return $"{GetHazardDisplayName()} — справно";
            }

            if (State == HazardState.TemporarilyPatched)
            {
                bool hasWrench = context.Inventory != null && context.Inventory.HasItemWithId("wrench");
                return hasWrench
                    ? $"[E] Капітально закрутити трубу ключем (ізолента тримає ще {Mathf.CeilToInt(TempPatchRemaining)}с)"
                    : $"Тимчасово замотано ізолентою ({Mathf.CeilToInt(TempPatchRemaining)}с) — знайдіть Гайковий ключ";
            }

            if (State == HazardState.Repairing)
                return "Ремонт у процесі...";

            return hazardType switch
            {
                HazardType.PipeBurst => GetPipePrompt(context),
                HazardType.CloggedToilet when context.IsCarryingTwoHanded => "Звільніть руки, щоб скористатися вантузом",
                HazardType.CloggedToilet => HasTool(context, "plunger")
                    ? "[E] Прочистити унітаз вантузом (QTE)"
                    : "Унітаз забитий! Знайдіть Вантуз.",
                HazardType.ElectricalPanelTrip => "[E] Перезапустити електрощиток (QTE)",
                _ => "[E] Відремонтувати"
            };
        }

        private string GetPipePrompt(PlayerContext context)
        {
            if (HasTool(context, "wrench"))
                return "[E] Полагодити трубу Гайковим ключем надовго (QTE)";
            if (HasTool(context, "blue_tape"))
                return "[E] Тимчасово замотати трубу Синьою ізолентою (QTE)";
            return "Прорив труби! Потрібна Синя ізолента (тимчасово) або Гайковий ключ (надовго).";
        }

        private static bool HasTool(PlayerContext context, string itemId)
        {
            return context.Inventory != null && context.Inventory.HasItemWithId(itemId);
        }

        public bool CanInteract(PlayerContext context)
        {
            if (State == HazardState.Repairing)
                return false;

            if (State == HazardState.Working || State == HazardState.Repaired)
            {
                return hazardType == HazardType.CloggedToilet &&
                       context.Inventory != null &&
                       context.Inventory.HasActiveItemWithId("yeast");
            }

            if (State == HazardState.TemporarilyPatched)
                return hazardType == HazardType.PipeBurst && HasTool(context, "wrench");

            return hazardType switch
            {
                HazardType.PipeBurst => HasTool(context, "wrench") || HasTool(context, "blue_tape"),
                HazardType.CloggedToilet => !context.IsCarryingTwoHanded && HasTool(context, "plunger"),
                HazardType.ElectricalPanelTrip => true,
                _ => false
            };
        }

        public void Interact(PlayerContext context)
        {
            if (!CanInteract(context)) return;

            if ((State == HazardState.Working || State == HazardState.Repaired) &&
                hazardType == HazardType.CloggedToilet &&
                context.Inventory != null &&
                context.Inventory.HasActiveItemWithId("yeast"))
            {
                if (context.Inventory.TryConsumeActiveItem())
                    TriggerYeastFoamSabotage();
                return;
            }

            bool useTempTape = hazardType == HazardType.PipeBurst && !HasTool(context, "wrench") && HasTool(context, "blue_tape");
            BeginRepairQte(context, useTempTape);
        }

        public void BeginRepairQte(PlayerContext context, bool temporaryTape)
        {
            if (hazardType == HazardType.CloggedToilet && context.Inventory != null &&
                !context.Inventory.TryEquipSmallTool("plunger"))
                return;
            _activeRepairCtx = context;
            _isTemporaryTapeRepair = temporaryTape;
            RepairProgress = 0f;
            _holdSfxCooldown = 0f;
            _qteCursor = 0.1f;
            _qteDir = 1f;

            SetState(HazardState.Repairing);
            _activeRepairCtx.Controller?.SetMovementLocked(true);
            _activeRepairCtx.Inventory?.SetInputLocked(true);
            GameStateManager.Instance?.RegisterActiveQte(CancelRepairQte);

            _qteHitAction.Enable();
            _qteCancelAction.Enable();
            PushHudQte();
        }

        private void UpdateRepairQte()
        {
            if (hazardType == HazardType.CloggedToilet)
            {
                var mouth = toiletFill != null ? toiletFill.parent : transform;
                _activeRepairCtx.Inventory?.PlayPlungerStroke(mouth.position);
            }
            float strengthMult = _stats != null ? _stats.StrengthSpeedMultiplier : 1f;

            // Oscillate timing needle
            _qteCursor += _qteDir * 1.15f * Time.deltaTime;
            if (_qteCursor >= 1f) { _qteCursor = 1f; _qteDir = -1f; }
            else if (_qteCursor <= 0f) { _qteCursor = 0f; _qteDir = 1f; }

            if (_qteCancelAction.WasPressedThisFrame())
            {
                CancelRepairQte();
                return;
            }

            if (_qteHitAction.WasPressedThisFrame())
            {
                bool inSweetSpot = _qteCursor >= 0.32f && _qteCursor <= 0.68f;
                ApplyQteHit(inSweetSpot);
            }
            else if (_qteHitAction.IsPressed())
            {
                // Holding LMB/Space also steadily turns the wrench / winds tape (scaled by Strength!)
                float rate = (balanceConfig != null ? balanceConfig.repairBaseProgressSpeed : 0.28f) * strengthMult;
                AdvanceRepairProgress(rate * Time.deltaTime);
                _holdSfxCooldown -= Time.deltaTime;
                if (_holdSfxCooldown <= 0f)
                {
                    _holdSfxCooldown = 0.55f;
                    if (_isTemporaryTapeRepair) AudioManager.Instance?.PlayTapeWind(transform.position);
                    else AudioManager.Instance?.PlayWrenchRepair(transform.position);
                }
            }

            if (State == HazardState.Repairing)
                PushHudQte();
        }

        public void ApplyQteHit(bool inSweetSpot)
        {
            if (State != HazardState.Repairing) return;
            if (_isTemporaryTapeRepair) AudioManager.Instance?.PlayTapeWind(transform.position);
            else AudioManager.Instance?.PlayWrenchRepair(transform.position);
            float strengthMult = _stats != null ? _stats.StrengthSpeedMultiplier : 1f;
            float gain = (inSweetSpot ? 0.34f : 0.10f) * strengthMult;
            AdvanceRepairProgress(gain);
        }

        private void AdvanceRepairProgress(float amount)
        {
            RepairProgress = Mathf.Clamp01(RepairProgress + amount);
            if (RepairProgress >= 1f)
                CompleteRepair();
        }

        private void CompleteRepair()
        {
            EndRepairLocks();

            if (_stats != null && balanceConfig != null)
            {
                _stats.ModifyEnergy(-balanceConfig.repairEnergyCost);
                _stats.ModifyTrash(-balanceConfig.repairTrashRelief);
            }

            if (_isTemporaryTapeRepair)
            {
                TempPatchRemaining = balanceConfig != null ? balanceConfig.tempTapePatchSeconds : 55f;
                SetState(HazardState.TemporarilyPatched);
                OnAnyHazardRepaired?.Invoke(this, false);
                HudController.Instance?.ShowToast($"Трубу тимчасово замотано ізолентою ({Mathf.RoundToInt(TempPatchRemaining)}с)! Знайдіть ключ.");
            }
            else
            {
                IsYeastFoamSabotaged = false;
                if (brokenEffectVisual != null)
                    brokenEffectVisual.transform.localScale = Vector3.one;
                SetState(HazardState.Repaired);
                OnAnyHazardRepaired?.Invoke(this, true);
                HudController.Instance?.ShowToast($"{GetHazardDisplayName()} — ВІДРЕМОНТОВАНО надовго! (-Треш)");
            }
        }

        public void CancelRepairQte()
        {
            if (State != HazardState.Repairing) return;
            EndRepairLocks();
            SetState(HazardState.Broken);
        }

        private void EndRepairLocks()
        {
            GameStateManager.Instance?.UnregisterActiveQte(CancelRepairQte);
            _qteHitAction.Disable();
            _qteCancelAction.Disable();
            _activeRepairCtx.Controller?.SetMovementLocked(false);
            _activeRepairCtx.Inventory?.SetInputLocked(false);
            HudController.Instance?.HideQte();
        }

        private void PushHudQte()
        {
            string modeLabel = _isTemporaryTapeRepair ? "Тимчасове намотування ізоленти" : $"Ремонт: {GetHazardDisplayName()}";
            int str = _stats != null ? _stats.Strength : 1;
            HudController.Instance?.ShowQte(new QteDisplayState
            {
                Title = modeLabel,
                Instruction = $"[ЛКМ / Space] у зеленій зоні або утримуйте (Сила {str}/5) • [Esc] Скасувати",
                ProgressNormalized = RepairProgress,
                ShowTimingBar = true,
                TimingCursor = _qteCursor,
                SweetSpotMin = 0.32f,
                SweetSpotMax = 0.68f,
                ShowBalanceBar = false
            });
        }
    }
}
