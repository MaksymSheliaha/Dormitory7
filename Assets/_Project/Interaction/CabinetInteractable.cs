using System;
using UnityEngine;

namespace Dormitory7.Interaction
{
    public class CabinetInteractable : MonoBehaviour, IInteractable
    {
        public event Action<CabinetInteractable, bool> OnCabinetToggled;
        public enum MotionMode
        {
            SlideDrawer = 0,
            SwingDoor = 1
        }

        [SerializeField] private Transform movingPart;
        [SerializeField] private string cabinetLabel = "тумбочку";
        [SerializeField] private MotionMode motionMode = MotionMode.SlideDrawer;
        [SerializeField] private Vector3 openLocalOffset = new Vector3(0f, 0f, 0.38f);
        [SerializeField] private float openYAngle = 95f;
        [SerializeField] private float moveSpeed = 7f;

        private bool _isOpen;
        private Vector3 _closedLocalPos;
        private Quaternion _closedLocalRot;
        private Quaternion _openLocalRot;

        public bool IsOpen => _isOpen;
        public MotionMode Mode => motionMode;

        private void Awake()
        {
            if (movingPart == null)
                movingPart = transform;

            _closedLocalPos = movingPart.localPosition;
            _closedLocalRot = movingPart.localRotation;
            _openLocalRot = _closedLocalRot * Quaternion.Euler(0f, openYAngle, 0f);
        }

        private void Update()
        {
            if (movingPart == null) return;

            if (motionMode == MotionMode.SlideDrawer)
            {
                Vector3 prevWorldPos = movingPart.position;
                Vector3 target = _isOpen ? _closedLocalPos + openLocalOffset : _closedLocalPos;
                movingPart.localPosition = Vector3.Lerp(movingPart.localPosition, target, Time.deltaTime * moveSpeed);

                Vector3 deltaWorld = movingPart.position - prevWorldPos;
                bool isMoving = (movingPart.localPosition - target).sqrMagnitude > 0.000025f;
                CarryAndContainDrawerItems(prevWorldPos, deltaWorld, isMoving);
            }
            else
            {
                Quaternion target = _isOpen ? _openLocalRot : _closedLocalRot;
                movingPart.localRotation = Quaternion.Slerp(movingPart.localRotation, target, Time.deltaTime * moveSpeed);
            }
        }

        /// <summary>
        /// Computes a safe world drop position inside an open sliding drawer cavity so items
        /// never spawn intersecting the side walls or fall through the thin drawer bottom.
        /// </summary>
        public bool TryClampDropPosition(Vector3 hitWorldPoint, float itemHalfHeight, out Vector3 safeWorldPos)
        {
            safeWorldPos = hitWorldPoint;
            if (movingPart == null || motionMode != MotionMode.SlideDrawer || !_isOpen)
                return false;

            Vector3 local = movingPart.InverseTransformPoint(hitWorldPoint);
            local.x = Mathf.Clamp(local.x, -0.34f, 0.34f);
            local.z = Mathf.Clamp(local.z, -0.34f, 0.34f);

            // Drawer_Bottom top surface is at local y = -0.36 in Drawer's local space
            float scaleY = Mathf.Max(0.05f, Mathf.Abs(movingPart.lossyScale.y));
            float halfHeightLocal = Mathf.Clamp(itemHalfHeight / scaleY, 0.08f, 0.42f);
            local.y = -0.36f + halfHeightLocal + 0.03f;

            safeWorldPos = movingPart.TransformPoint(local);
            return true;
        }

        private void CarryAndContainDrawerItems(Vector3 prevWorldPos, Vector3 deltaWorld, bool isMoving)
        {
            var items = WorldItem.AllWorldItems;
            if (items == null || items.Count == 0) return;

            for (int i = 0; i < items.Count; i++)
            {
                WorldItem item = items[i];
                if (item == null || item.IsHeld || !item.gameObject.activeInHierarchy) continue;

                // Evaluate item position relative to the drawer's previous position
                // Strictly below the drawer top rim (+0.50) so items resting on top of the nightstand are never affected
                Vector3 localPrev = movingPart.InverseTransformPoint(item.transform.position + deltaWorld);
                bool insideCavity =
                    Mathf.Abs(localPrev.x) <= 0.44f &&
                    Mathf.Abs(localPrev.z) <= 0.44f &&
                    localPrev.y >= -0.46f &&
                    localPrev.y <= 0.44f;

                if (!insideCavity) continue;

                if (deltaWorld.sqrMagnitude > 1e-10f)
                {
                    item.transform.position += deltaWorld;
                }

                // Keep resting items safely above the drawer floor and within inner walls while sliding/closed
                Vector3 localNow = movingPart.InverseTransformPoint(item.transform.position);
                bool clamped = false;
                if (localNow.y < -0.34f)
                {
                    localNow.y = -0.34f;
                    clamped = true;
                }

                if (isMoving || !_isOpen)
                {
                    float cx = Mathf.Clamp(localNow.x, -0.36f, 0.36f);
                    float cz = Mathf.Clamp(localNow.z, -0.36f, 0.36f);
                    if (!Mathf.Approximately(cx, localNow.x) || !Mathf.Approximately(cz, localNow.z))
                    {
                        localNow.x = cx;
                        localNow.z = cz;
                        clamped = true;
                    }
                }

                if (clamped)
                    item.transform.position = movingPart.TransformPoint(localNow);

                Rigidbody rb = item.Body;
                if (rb != null && !rb.isKinematic)
                {
                    if (isMoving || !_isOpen)
                    {
                        Vector3 v = rb.linearVelocity;
                        v.x *= 0.2f;
                        v.z *= 0.2f;
                        if (v.y < 0f && localNow.y <= -0.33f) v.y = 0f;
                        rb.linearVelocity = v;
                    }
                    else if (clamped && rb.linearVelocity.y < 0f)
                    {
                        Vector3 v = rb.linearVelocity;
                        v.y = 0f;
                        rb.linearVelocity = v;
                    }
                }
            }
        }

        public string GetPrompt(PlayerContext context)
        {
            return _isOpen ? $"[E] Закрити {cabinetLabel}" : $"[E] Відкрити {cabinetLabel}";
        }

        public bool CanInteract(PlayerContext context) => true;

        public void Interact(PlayerContext context)
        {
            _isOpen = !_isOpen;
            OnCabinetToggled?.Invoke(this, _isOpen);
        }
    }
}
