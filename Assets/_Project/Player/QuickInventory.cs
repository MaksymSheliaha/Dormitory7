using System;
using Dormitory7.Core;
using Dormitory7.Data;
using Dormitory7.Features.Cooking;
using Dormitory7.Interaction;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Dormitory7.Player
{
    public class QuickInventory : MonoBehaviour
    {
        public const int SlotCount = 4;

        [SerializeField] private BalanceConfig balanceConfig;
        [SerializeField] private Transform cameraTransform;
        [SerializeField] private Transform smallHandAnchor;
        [SerializeField] private Transform twoHandAnchor;
        [SerializeField] private Transform holsterRoot;
        [SerializeField] private DormStatsManager statsManager;
        [SerializeField] private Material fallbackUrpItemMaterial;

        private readonly WorldItem[] _slots = new WorldItem[SlotCount];
        private int _activeSlotIndex;
        private WorldItem _carriedTwoHandedItem;

        private InputAction _slot1Action;
        private InputAction _slot2Action;
        private InputAction _slot3Action;
        private InputAction _slot4Action;
        private InputAction _scrollAction;
        private InputAction _dropAction;
        private InputAction _throwAction;
        private InputAction _useAction;

        private float _swingAnimTimer;
        private Vector3 _smallAnchorRestPos;
        private WorldItem _workingTool;
        private Pose _toolRestPose;
        private Vector3 _toolHead;
        private Vector3 _toolShaft;
        private Vector3 _strokeTarget;
        private int _strokeFrame = -1;
        private float _strokeTime;
        private float _strokeWeight;
        private bool _isHoldingUse;
        private WorldItem _heldUseItem;
        private bool _inputLocked;

        public int ActiveSlotIndex => _activeSlotIndex;
        public bool IsCarryingTwoHanded => _carriedTwoHandedItem != null;
        public WorldItem CarriedTwoHandedItem => _carriedTwoHandedItem;
        public BalanceConfig Config => balanceConfig;
        public Transform CameraTransform => cameraTransform;

        public event Action OnInventoryChanged;
        public event Action<WorldItem> OnItemUseStarted;
        public event Action<WorldItem, float> OnItemUseHeld;
        public event Action<WorldItem> OnItemUseReleased;
        public event Action<string> OnInventoryNotification;

        public void SetInputLocked(bool locked)
        {
            _inputLocked = locked;
            if (locked)
                ReleaseUseIfHolding();
        }

        private void Awake()
        {
            if (balanceConfig == null)
                balanceConfig = ScriptableObject.CreateInstance<BalanceConfig>();
            if (statsManager == null)
                statsManager = FindAnyObjectByType<DormStatsManager>();
            if (cameraTransform == null && Camera.main != null)
                cameraTransform = Camera.main.transform;

            if (smallHandAnchor != null)
                _smallAnchorRestPos = smallHandAnchor.localPosition;

            SetupInputActions();
        }

        private void SetupInputActions()
        {
            _slot1Action = new InputAction("Slot1", InputActionType.Button, "<Keyboard>/1");
            _slot2Action = new InputAction("Slot2", InputActionType.Button, "<Keyboard>/2");
            _slot3Action = new InputAction("Slot3", InputActionType.Button, "<Keyboard>/3");
            _slot4Action = new InputAction("Slot4", InputActionType.Button, "<Keyboard>/4");

            _scrollAction = new InputAction("SlotScroll", InputActionType.Value, "<Mouse>/scroll");

            _dropAction = new InputAction("Drop", InputActionType.Button);
            _dropAction.AddBinding("<Keyboard>/g");
            _dropAction.AddBinding("<Gamepad>/buttonNorth");

            _throwAction = new InputAction("Throw", InputActionType.Button);
            _throwAction.AddBinding("<Mouse>/rightButton");
            _throwAction.AddBinding("<Gamepad>/leftTrigger");

            _useAction = new InputAction("UseItem", InputActionType.Button);
            _useAction.AddBinding("<Mouse>/leftButton");
            _useAction.AddBinding("<Gamepad>/rightTrigger");
        }

        private void OnEnable()
        {
            _slot1Action?.Enable();
            _slot2Action?.Enable();
            _slot3Action?.Enable();
            _slot4Action?.Enable();
            _scrollAction?.Enable();
            _dropAction?.Enable();
            _throwAction?.Enable();
            _useAction?.Enable();
        }

        private void OnDisable()
        {
            ReleaseUseIfHolding();
            ResetToolStroke();
            _slot1Action?.Disable();
            _slot2Action?.Disable();
            _slot3Action?.Disable();
            _slot4Action?.Disable();
            _scrollAction?.Disable();
            _dropAction?.Disable();
            _throwAction?.Disable();
            _useAction?.Disable();
        }

        private void OnDestroy()
        {
            _slot1Action?.Dispose();
            _slot2Action?.Dispose();
            _slot3Action?.Dispose();
            _slot4Action?.Dispose();
            _scrollAction?.Dispose();
            _dropAction?.Dispose();
            _throwAction?.Dispose();
            _useAction?.Dispose();
        }

        private float _uiResumeInputGuard;

        private void Update()
        {
            if (GameStateManager.Instance != null && GameStateManager.Instance.CurrentState != GameState.Playing)
            {
                _uiResumeInputGuard = 0.16f;
                ReleaseUseIfHolding();
                return;
            }

            if (_uiResumeInputGuard > 0f)
            {
                _uiResumeInputGuard -= Time.unscaledDeltaTime;
                UpdateHandSwingAnimation();
                return;
            }

            if (_inputLocked)
            {
                ReleaseUseIfHolding();
                UpdateHandSwingAnimation();
                return;
            }

            HandleSlotSelection();

            if (_dropAction.WasPressedThisFrame())
            {
                ReleaseUseIfHolding();
                DropActiveOrCarriedItem();
            }

            if (_throwAction.WasPressedThisFrame())
            {
                ReleaseUseIfHolding();
                ThrowActiveOrCarriedItem();
            }

            HandleUseInput();
            UpdateHandSwingAnimation();
        }

        public void PlayMopStroke(Vector3 target)
        {
            if (!_inputLocked && HasActiveItemWithId("mop"))
                RequestToolStroke(target);
        }

        public void PlayPlungerStroke(Vector3 target)
        {
            if (HasActiveItemWithId("plunger"))
                RequestToolStroke(target);
        }

        private void RequestToolStroke(Vector3 target)
        {
            WorldItem tool = GetActiveWorldItem();
            if (_workingTool != tool)
            {
                ResetToolStroke();

                // These two collider sections are fitted to the imported head and shaft.
                var sections = tool.GetComponents<BoxCollider>();
                if (sections.Length != 2) return;
                BoxCollider head = sections[0].center.y < sections[1].center.y ? sections[0] : sections[1];
                BoxCollider shaft = head == sections[0] ? sections[1] : sections[0];
                _toolHead = head.center - Vector3.up * (head.size.y * 0.5f);
                _toolShaft = shaft.center;
                _toolRestPose = new Pose(tool.transform.localPosition, tool.transform.localRotation);
                _workingTool = tool;
            }

            _strokeFrame = Time.frameCount;
            _strokeTarget = target;
        }

        private void LateUpdate()
        {
            if (_workingTool == null || cameraTransform == null) return;
            var gameState = GameStateManager.Instance;
            if (_workingTool != GetActiveWorldItem() || (gameState != null && gameState.CurrentState != GameState.Playing))
            {
                ResetToolStroke();
                return;
            }

            bool active = _strokeFrame == Time.frameCount;
            _strokeWeight = Mathf.MoveTowards(_strokeWeight, active ? 1f : 0f, Time.deltaTime * 9f);
            if (_strokeWeight == 0f)
            {
                ResetToolStroke();
                return;
            }

            _strokeTime += Time.deltaTime;
            Transform tool = _workingTool.transform;
            Transform anchor = tool.parent;
            bool mop = _workingTool.Definition.itemId == "mop";
            Vector3 forward = Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up).normalized;
            if (forward.sqrMagnitude < 0.001f) forward = transform.forward;
            Vector3 across = Vector3.Cross(Vector3.up, forward);
            Vector3 contact = _strokeTarget - cameraTransform.position;
            Vector3 tip = cameraTransform.position + Vector3.ClampMagnitude(contact, mop ? 1.80f : 1.62f);
            float ahead = Vector3.Dot(tip - cameraTransform.position, forward);
            tip += forward * Mathf.Max(0f, 0.42f - ahead);
            float stroke = Mathf.Sin(_strokeTime * 2f * Mathf.PI * (mop ? 1.65f : 2.7f));
            tip += mop ? across * (0.16f * stroke) : Vector3.up * (0.065f + 0.05f * stroke);
            Vector3 shaftDirection = (Vector3.up - forward * (mop ? 0.85f : 0.42f)).normalized;

            Vector3 localTip = Vector3.Scale(_toolHead, tool.lossyScale);
            Vector3 localShaft = Vector3.Scale(_toolShaft - _toolHead, tool.lossyScale);
            Quaternion restRotation = anchor.rotation * _toolRestPose.rotation;
            Quaternion aimedRotation = Quaternion.FromToRotation(restRotation * localShaft, shaftDirection) * restRotation;
            Quaternion rotation = Quaternion.Slerp(restRotation, aimedRotation, _strokeWeight);
            Vector3 restTip = anchor.TransformPoint(_toolRestPose.position) + restRotation * localTip;
            tool.SetPositionAndRotation(Vector3.Lerp(restTip, tip, _strokeWeight) - rotation * localTip, rotation);
        }

        private void ResetToolStroke()
        {
            if (_workingTool != null)
                _workingTool.transform.SetLocalPositionAndRotation(_toolRestPose.position, _toolRestPose.rotation);
            _workingTool = null;
            _strokeFrame = -1;
            _strokeTime = 0f;
            _strokeWeight = 0f;
        }

        public bool TryEquipSmallTool(string itemId)
        {
            if (IsCarryingTwoHanded) return false;
            for (int i = 0; i < SlotCount; i++)
            {
                if (GetSlotItemDefinition(i)?.itemId != itemId) continue;
                SelectSlot(i);
                return true;
            }
            return false;
        }

        private void HandleUseInput()
        {
            if (_useAction.WasPressedThisFrame())
            {
                UseActiveItem();
            }
            else if (_isHoldingUse && _useAction.IsPressed())
            {
                WorldItem current = GetActiveWorldItem();
                if (current == null || current != _heldUseItem)
                {
                    ReleaseUseIfHolding();
                }
                else
                {
                    OnItemUseHeld?.Invoke(current, Time.deltaTime);
                }
            }
            else if (_isHoldingUse && !_useAction.IsPressed())
            {
                ReleaseUseIfHolding();
            }
        }

        private void ReleaseUseIfHolding()
        {
            if (!_isHoldingUse) return;
            WorldItem released = _heldUseItem;
            _isHoldingUse = false;
            _heldUseItem = null;
            OnItemUseReleased?.Invoke(released);
        }

        private void HandleSlotSelection()
        {
            if (_slot1Action.WasPressedThisFrame()) SelectSlot(0);
            else if (_slot2Action.WasPressedThisFrame()) SelectSlot(1);
            else if (_slot3Action.WasPressedThisFrame()) SelectSlot(2);
            else if (_slot4Action.WasPressedThisFrame()) SelectSlot(3);

            float scrollY = _scrollAction.ReadValue<Vector2>().y;
            if (Mathf.Abs(scrollY) > 0.1f)
            {
                int dir = scrollY > 0f ? -1 : 1;
                int next = (_activeSlotIndex + dir + SlotCount) % SlotCount;
                SelectSlot(next);
            }
        }

        public void SelectSlot(int index)
        {
            if (index < 0 || index >= SlotCount) return;
            if (_activeSlotIndex == index) return;

            ReleaseUseIfHolding();
            _activeSlotIndex = index;
            RefreshHeldVisuals();
            OnInventoryChanged?.Invoke();
        }

        public bool HasFreeSmallSlot() => FindFreeSlotIndex() >= 0;

        public bool HasItemWithId(string itemId)
        {
            if (string.IsNullOrEmpty(itemId)) return false;
            if (_carriedTwoHandedItem != null && _carriedTwoHandedItem.Definition != null && _carriedTwoHandedItem.Definition.itemId == itemId)
                return true;
            for (int i = 0; i < SlotCount; i++)
            {
                if (_slots[i] != null && _slots[i].Definition != null && _slots[i].Definition.itemId == itemId)
                    return true;
            }
            return false;
        }

        public bool HasActiveItemWithId(string itemId)
        {
            var def = GetActiveItemDefinition();
            return def != null && def.itemId == itemId;
        }

        public ItemDefinition GetSlotItemDefinition(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= SlotCount) return null;
            return _slots[slotIndex] != null ? _slots[slotIndex].Definition : null;
        }

        public WorldItem GetActiveWorldItem()
        {
            if (_carriedTwoHandedItem != null) return _carriedTwoHandedItem;
            return _slots[_activeSlotIndex];
        }

        public ItemDefinition GetActiveItemDefinition()
        {
            var item = GetActiveWorldItem();
            return item != null ? item.Definition : null;
        }

        public bool TryPickUp(WorldItem item)
        {
            if (item == null || item.Definition == null) return false;

            if (item.Definition.carryType == ItemCarryType.TwoHandedCarry)
            {
                if (_carriedTwoHandedItem != null)
                    return false;

                ReleaseUseIfHolding();
                _carriedTwoHandedItem = item;
                _carriedTwoHandedItem.OnItemCooled += HandleCarriedItemCooled;
                RefreshHeldVisuals();
                OnInventoryChanged?.Invoke();
                return true;
            }

            if (_carriedTwoHandedItem != null)
                return false;

            int targetSlot = _slots[_activeSlotIndex] == null ? _activeSlotIndex : FindFreeSlotIndex();
            if (targetSlot < 0)
                return false;

            _slots[targetSlot] = item;
            RefreshHeldVisuals();
            OnInventoryChanged?.Invoke();
            return true;
        }

        public bool TrySpawnAndAddItem(ItemDefinition def, Vector3 visualScale)
        {
            if (def == null) return false;
            if (def.carryType == ItemCarryType.TwoHandedCarry && _carriedTwoHandedItem != null) return false;
            if (def.carryType == ItemCarryType.SmallInventory && (_carriedTwoHandedItem != null || !HasFreeSmallSlot())) return false;

            return TryPickUp(CreateWorldItem(def, visualScale));
        }

        private WorldItem CreateWorldItem(ItemDefinition def, Vector3 visualScale)
        {
            GameObject go;
            if (def.worldPrefab != null)
            {
                go = Instantiate(def.worldPrefab);
            }
            else
            {
                go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.transform.localScale = visualScale;
                var rend = go.GetComponent<Renderer>();
                if (rend != null && fallbackUrpItemMaterial != null)
                    rend.sharedMaterial = fallbackUrpItemMaterial;
                var rb = go.AddComponent<Rigidbody>();
                rb.mass = Mathf.Max(0.2f, def.physicsMass);
                go.AddComponent<WorldItem>();
            }

            go.name = $"WorldItem_{def.itemId}";
            var worldItem = go.GetComponent<WorldItem>() ?? go.AddComponent<WorldItem>();
            worldItem.Initialize(def);
            return worldItem;
        }

        internal void CaptureCheckpoint(WeekCheckpoint checkpoint, SceneCheckpointItems sceneItems)
        {
            checkpoint.activeSlot = _activeSlotIndex;
            checkpoint.slots = new SavedItem[SlotCount];
            for (int i = 0; i < SlotCount; i++)
                checkpoint.slots[i] = CaptureItem(_slots[i], sceneItems);
            checkpoint.carried = CaptureItem(_carriedTwoHandedItem, sceneItems);
        }

        private static SavedItem CaptureItem(WorldItem item, SceneCheckpointItems sceneItems)
        {
            if (item == null || item.Definition == null) return null;

            var saved = new SavedItem
            {
                itemId = item.Definition.itemId,
                sceneKey = sceneItems.GetKey(item),
                scale = item.transform.localScale,
                coolingRemaining = item.RemainingCoolingTime
            };
            if (item.TryGetComponent(out FryingPanState pan))
                pan.CaptureCheckpoint(saved);
            return saved;
        }

        internal void RestoreCheckpoint(WeekCheckpoint checkpoint, SceneCheckpointItems sceneItems, CheckpointItemCatalog catalog)
        {
            _activeSlotIndex = Mathf.Clamp(checkpoint.activeSlot, 0, SlotCount - 1);
            for (int i = 0; i < SlotCount; i++)
                _slots[i] = RestoreItem(checkpoint.slots[i], sceneItems, catalog);

            _carriedTwoHandedItem = RestoreItem(checkpoint.carried, sceneItems, catalog);
            if (_carriedTwoHandedItem != null)
                _carriedTwoHandedItem.OnItemCooled += HandleCarriedItemCooled;
            RefreshHeldVisuals();
            OnInventoryChanged?.Invoke();
        }

        private WorldItem RestoreItem(SavedItem saved, SceneCheckpointItems sceneItems, CheckpointItemCatalog catalog)
        {
            if (saved == null || string.IsNullOrEmpty(saved.itemId)) return null;
            WorldItem item = sceneItems.Find(saved.sceneKey);
            ItemDefinition def = catalog.Find(saved.itemId);
            if (def == null)
            {
                Debug.LogWarning($"Dorm7 checkpoint item definition missing: {saved.itemId}");
                return null;
            }

            if (item == null)
                item = CreateWorldItem(def, saved.scale);
            else
                item.Initialize(def);

            item.transform.localScale = saved.scale;
            item.RestoreCoolingTime(saved.coolingRemaining);
            if (item.TryGetComponent(out FryingPanState pan))
                pan.RestoreCheckpoint(saved);
            return item;
        }

        public WorldItem DetachActiveItemForWorld()
        {
            ResetToolStroke();
            ReleaseUseIfHolding();
            WorldItem item = null;
            if (_carriedTwoHandedItem != null)
            {
                item = _carriedTwoHandedItem;
                _carriedTwoHandedItem.OnItemCooled -= HandleCarriedItemCooled;
                _carriedTwoHandedItem = null;
            }
            else if (_slots[_activeSlotIndex] != null)
            {
                item = _slots[_activeSlotIndex];
                _slots[_activeSlotIndex] = null;
            }

            if (item != null)
            {
                RefreshHeldVisuals();
                OnInventoryChanged?.Invoke();
            }
            return item;
        }

        public bool TryConsumeActiveItem()
        {
            WorldItem item = DetachActiveItemForWorld();
            if (item == null) return false;
            Destroy(item.gameObject);
            return true;
        }

        public bool TryConsumeItemById(string itemId)
        {
            if (string.IsNullOrEmpty(itemId)) return false;

            if (_carriedTwoHandedItem != null && _carriedTwoHandedItem.Definition != null && _carriedTwoHandedItem.Definition.itemId == itemId)
                return TryConsumeActiveItem();

            if (_slots[_activeSlotIndex] != null && _slots[_activeSlotIndex].Definition != null && _slots[_activeSlotIndex].Definition.itemId == itemId)
            {
                WorldItem active = _slots[_activeSlotIndex];
                _slots[_activeSlotIndex] = null;
                Destroy(active.gameObject);
                RefreshHeldVisuals();
                OnInventoryChanged?.Invoke();
                return true;
            }

            for (int i = 0; i < SlotCount; i++)
            {
                if (_slots[i] != null && _slots[i].Definition != null && _slots[i].Definition.itemId == itemId)
                {
                    WorldItem found = _slots[i];
                    _slots[i] = null;
                    Destroy(found.gameObject);
                    RefreshHeldVisuals();
                    OnInventoryChanged?.Invoke();
                    return true;
                }
            }
            return false;
        }

        private void HandleCarriedItemCooled(WorldItem item, ItemDefinition cooledDef)
        {
            if (item != _carriedTwoHandedItem) return;
            item.OnItemCooled -= HandleCarriedItemCooled;

            if (cooledDef != null && cooledDef.carryType == ItemCarryType.SmallInventory)
            {
                int freeSlot = _slots[_activeSlotIndex] == null ? _activeSlotIndex : FindFreeSlotIndex();
                if (freeSlot >= 0)
                {
                    _carriedTwoHandedItem = null;
                    _slots[freeSlot] = item;
                    SelectSlot(freeSlot);
                    RefreshHeldVisuals();
                    OnInventoryNotification?.Invoke($"{cooledDef.displayName} охолола й переміщена у слот {freeSlot + 1}.");
                }
                else
                {
                    OnInventoryNotification?.Invoke($"{cooledDef.displayName} охолола! Звільніть слот, щоб прибрати її.");
                }
                OnInventoryChanged?.Invoke();
            }
        }

        public bool DropActiveOrCarriedItem() => ReleaseCurrentItem(isThrow: false);
        public bool ThrowActiveOrCarriedItem() => ReleaseCurrentItem(isThrow: true);

        private bool ReleaseCurrentItem(bool isThrow)
        {
            WorldItem item = DetachActiveItemForWorld();
            if (item == null) return false;

            Transform origin = cameraTransform != null ? cameraTransform : transform;
            Vector3 spawnPos;
            Quaternion spawnRot;
            Vector3 linearVel;
            Vector3 angularVel;

            if (isThrow)
            {
                float spawnDist = balanceConfig.dropForwardOffset;
                if (TryRaycastNonPlayer(origin.position, origin.forward, spawnDist + 0.25f, out RaycastHit wallHit))
                    spawnDist = Mathf.Max(0.35f, wallHit.distance - 0.25f);

                spawnPos = origin.position + origin.forward * spawnDist;
                spawnRot = Quaternion.LookRotation(origin.forward, Vector3.up);
                float mult = item.Definition != null ? Mathf.Max(0.35f, item.Definition.throwForceMultiplier) : 1f;
                linearVel = origin.forward * (balanceConfig.baseThrowForce * mult) + Vector3.up * balanceConfig.throwUpwardBoost;
                angularVel = origin.right * 4.5f;
            }
            else
            {
                float groundClearance = GetUprightGroundClearance(item);
                spawnRot = Quaternion.Euler(0f, origin.eulerAngles.y, 0f);
                linearVel = Vector3.zero;
                angularVel = Vector3.zero;

                if (TryRaycastNonPlayer(origin.position, origin.forward, balanceConfig.interactDistance, out RaycastHit surfaceHit))
                {
                    var drawer = surfaceHit.collider != null ? surfaceHit.collider.GetComponentInParent<CabinetInteractable>() : null;
                    if (drawer != null && drawer.Mode == CabinetInteractable.MotionMode.SlideDrawer && drawer.IsOpen &&
                        drawer.TryClampDropPosition(surfaceHit.point, groundClearance, out Vector3 drawerDropPos))
                    {
                        spawnPos = drawerDropPos;
                    }
                    else if (surfaceHit.normal.y >= 0.65f)
                    {
                        spawnPos = surfaceHit.point + Vector3.up * (groundClearance + 0.015f);
                    }
                    else
                    {
                        float dropDist = Mathf.Min(0.8f, balanceConfig.dropForwardOffset);
                        if (TryRaycastNonPlayer(origin.position, origin.forward, dropDist + 0.25f, out RaycastHit obstacleHit))
                            dropDist = Mathf.Max(0.35f, obstacleHit.distance - 0.25f);

                        spawnPos = origin.position + origin.forward * dropDist - Vector3.up * 0.2f;
                        linearVel = origin.forward * 0.25f;
                    }
                }
                else
                {
                    float dropDist = Mathf.Min(0.8f, balanceConfig.dropForwardOffset);
                    if (TryRaycastNonPlayer(origin.position, origin.forward, dropDist + 0.25f, out RaycastHit obstacleHit))
                        dropDist = Mathf.Max(0.35f, obstacleHit.distance - 0.25f);

                    spawnPos = origin.position + origin.forward * dropDist - Vector3.up * 0.2f;
                    linearVel = origin.forward * 0.25f;
                }
            }

            item.ReleaseToWorld(spawnPos, spawnRot, linearVel, angularVel);
            return true;
        }

        private bool TryRaycastNonPlayer(Vector3 origin, Vector3 direction, float maxDistance, out RaycastHit closestHit)
        {
            RaycastHit[] hits = Physics.RaycastAll(origin, direction, maxDistance, ~0, QueryTriggerInteraction.Ignore);
            closestHit = default;
            if (hits == null || hits.Length == 0) return false;

            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i].collider == null) continue;
                if (hits[i].collider.transform.IsChildOf(transform)) continue;
                closestHit = hits[i];
                return true;
            }
            return false;
        }

        private static float GetUprightGroundClearance(WorldItem item)
        {
            if (item.UprightGroundClearance >= 0f)
                return item.UprightGroundClearance;

            var renderers = item.GetComponentsInChildren<Renderer>(true);
            if (renderers != null && renderers.Length > 0)
            {
                Bounds combined = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++)
                    combined.Encapsulate(renderers[i].bounds);
                if (combined.extents.y > 0.01f)
                    return combined.extents.y;
            }
            return Mathf.Max(0.06f, item.transform.lossyScale.y * 0.5f);
        }

        public bool UseActiveItem()
        {
            WorldItem active = GetActiveWorldItem();
            if (active == null || active.Definition == null)
                return false;

            _swingAnimTimer = 0.18f;

            // Consumable food / coffee / energy drink / Mivina restores Energy right away
            if (active.Definition.HasTag(ItemTag.Food) && active.Definition.energyRestore > 0f && statsManager != null)
            {
                float restore = active.Definition.energyRestore;
                string itemName = active.Definition.displayName;
                bool givesGymBuff = active.Definition.itemId == "coffee" || active.Definition.itemId == "energy_drink";

                statsManager.ModifyEnergy(restore);
                if (givesGymBuff)
                    statsManager.ApplyGymBuff(balanceConfig.gymBuffDurationSeconds);

                TryConsumeActiveItem();

                string buffMsg = givesGymBuff ? " + БАФ КАЧАЛКИ (90с)!" : "";
                OnInventoryNotification?.Invoke($"Вжито: {itemName} (+{Mathf.RoundToInt(restore)}% Енергії){buffMsg}");
                return true;
            }

            _isHoldingUse = true;
            _heldUseItem = active;
            OnItemUseStarted?.Invoke(active);
            return true;
        }

        private void RefreshHeldVisuals()
        {
            ResetToolStroke();
            for (int i = 0; i < SlotCount; i++)
            {
                WorldItem slotItem = _slots[i];
                if (slotItem == null) continue;

                bool showInRightHand = _carriedTwoHandedItem == null && i == _activeSlotIndex;
                if (showInRightHand && smallHandAnchor != null)
                {
                    slotItem.gameObject.SetActive(true);
                    slotItem.SetPlayerHeldState(smallHandAnchor);
                }
                else
                {
                    slotItem.SetHeldState(holsterRoot != null ? holsterRoot : transform, Vector3.zero, Vector3.zero);
                    slotItem.gameObject.SetActive(false);
                }
            }

            if (_carriedTwoHandedItem != null && twoHandAnchor != null)
            {
                _carriedTwoHandedItem.gameObject.SetActive(true);
                _carriedTwoHandedItem.SetPlayerHeldState(twoHandAnchor);
            }
        }

        private void UpdateHandSwingAnimation()
        {
            if (smallHandAnchor == null) return;
            if (_swingAnimTimer > 0f)
            {
                _swingAnimTimer = Mathf.Max(0f, _swingAnimTimer - Time.deltaTime);
                float t = Mathf.Sin((_swingAnimTimer / 0.18f) * Mathf.PI);
                smallHandAnchor.localPosition = _smallAnchorRestPos + new Vector3(-0.06f * t, -0.04f * t, 0.16f * t);
            }
            else
            {
                smallHandAnchor.localPosition = _smallAnchorRestPos;
            }
        }

        private int FindFreeSlotIndex()
        {
            for (int i = 0; i < SlotCount; i++)
            {
                if (_slots[i] == null)
                    return i;
            }
            return -1;
        }
    }
}
