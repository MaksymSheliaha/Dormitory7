using Dormitory7.Audio;
using UnityEngine;

namespace Dormitory7.Interaction
{
    public sealed class ShowerInteractable : MonoBehaviour, IInteractable
    {
        private const float PuddleGrowSpeed = 0.045f;
        private const float PuddleDrainSpeed = 0.065f;
        private const float MaxPuddleDiameter = 1.45f;

        [SerializeField] private bool waterRunning;
        [SerializeField, Tooltip("Place this at the center of the open pipe end. The water stream starts exactly here.")]
        private Transform waterOutlet;

        private LineRenderer _waterStream;
        private AudioSource _waterAudio;
        private Transform _puddleTransform;
        private Renderer _puddleRenderer;
        private Material _waterMaterial;
        private MaterialPropertyBlock _puddleProperties;
        private Vector3 _streamStart;
        private Vector3 _streamEnd;
        private float _puddleAmount;

        private void Awake()
        {
            CreateWaterVisuals();
            CreateWaterAudio();
            SetWaterRunning(waterRunning);
        }

        private void Update()
        {
            if (_waterStream != null && waterRunning)
                UpdateWaterStream();

            float target = waterRunning ? 1f : 0f;
            float speed = waterRunning ? PuddleGrowSpeed : PuddleDrainSpeed;
            _puddleAmount = Mathf.MoveTowards(_puddleAmount, target, speed * Time.deltaTime);
            UpdatePuddle();
        }

        private void OnDisable()
        {
            if (_waterStream != null)
                _waterStream.enabled = false;
            if (_waterAudio != null && _waterAudio.isPlaying)
                _waterAudio.Stop();
            if (_puddleTransform != null)
                _puddleTransform.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            if (_waterMaterial != null)
                Destroy(_waterMaterial);
        }

        public string GetPrompt(PlayerContext context)
        {
            return waterRunning ? "[E] Вимкнути воду" : "[E] Увімкнути воду";
        }

        public bool CanInteract(PlayerContext context) => true;

        public void Interact(PlayerContext context)
        {
            SetWaterRunning(!waterRunning);
        }

        private void SetWaterRunning(bool isRunning)
        {
            waterRunning = isRunning;
            if (_waterStream != null)
                _waterStream.enabled = isRunning;

            if (_waterAudio == null)
                return;

            if (_waterAudio.clip == null && AudioManager.Instance != null)
                _waterAudio.clip = AudioManager.Instance.LoopPipeWaterJet;

            if (isRunning && _waterAudio.clip != null)
            {
                if (!_waterAudio.isPlaying)
                    _waterAudio.Play();
            }
            else if (!isRunning && _waterAudio.isPlaying)
            {
                _waterAudio.Stop();
            }
        }

        private void CreateWaterVisuals()
        {
            Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
                return;

            Bounds showerBounds = renderers[0].bounds;
            for (int index = 1; index < renderers.Length; index++)
                showerBounds.Encapsulate(renderers[index].bounds);

            Vector3 outlet;
            if (waterOutlet != null)
            {
                outlet = waterOutlet.position;
            }
            else
            {
                float horizontalReach =
                    Mathf.Abs(transform.right.x) * showerBounds.extents.x +
                    Mathf.Abs(transform.right.z) * showerBounds.extents.z;
                float outletHeightInset = Mathf.Max(0.045f, showerBounds.size.y * 0.07f);
                outlet = new Vector3(
                    showerBounds.center.x,
                    showerBounds.max.y - outletHeightInset,
                    showerBounds.center.z);
                outlet += transform.right * horizontalReach * 0.9f;
                outlet.y = showerBounds.max.y - outletHeightInset;
            }
            _streamStart = outlet;
            _streamEnd = new Vector3(_streamStart.x, FindFloorY(_streamStart, showerBounds, transform) + 0.009f, _streamStart.z);

            var streamObject = new GameObject("WaterStream");
            streamObject.transform.SetParent(transform.parent, true);
            _waterStream = streamObject.AddComponent<LineRenderer>();
            _waterStream.useWorldSpace = true;
            _waterStream.positionCount = 6;
            _waterStream.startWidth = 0.042f;
            _waterStream.endWidth = 0.032f;
            _waterStream.numCapVertices = 4;
            _waterStream.numCornerVertices = 3;
            _waterStream.textureMode = LineTextureMode.Stretch;
            _waterStream.alignment = LineAlignment.View;
            _waterStream.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _waterStream.receiveShadows = false;
            Color streamColor = new Color(0.64f, 0.84f, 1f, 0.88f);
            _waterStream.startColor = streamColor;
            _waterStream.endColor = new Color(0.7f, 0.9f, 1f, 0.64f);
            _waterMaterial = CreateWaterMaterial(streamColor);
            if (_waterMaterial != null)
                _waterStream.sharedMaterial = _waterMaterial;
            _waterStream.enabled = false;

            var puddleObject = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            puddleObject.name = "ShowerPuddle";
            puddleObject.transform.SetParent(transform.parent, true);
            _puddleTransform = puddleObject.transform;
            _puddleTransform.position = new Vector3(_streamEnd.x, _streamEnd.y - 0.005f, _streamEnd.z);
            _puddleTransform.localScale = new Vector3(0.12f, 0.008f, 0.12f);
            Collider puddleCollider = puddleObject.GetComponent<Collider>();
            if (puddleCollider != null)
                Destroy(puddleCollider);
            _puddleRenderer = puddleObject.GetComponent<Renderer>();
            _puddleRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _puddleRenderer.receiveShadows = false;
            if (_waterMaterial != null)
                _puddleRenderer.sharedMaterial = _waterMaterial;
            _puddleProperties = new MaterialPropertyBlock();
            _puddleTransform.gameObject.SetActive(false);

            UpdateWaterStream();
        }

        private void OnDrawGizmosSelected()
        {
            if (waterOutlet == null)
                return;

            Gizmos.color = new Color(0.2f, 0.9f, 1f, 1f);
            Gizmos.DrawSphere(waterOutlet.position, 0.025f);
            Gizmos.DrawLine(waterOutlet.position, waterOutlet.position + Vector3.down * 0.22f);
        }

        private void UpdateWaterStream()
        {
            if (_waterStream == null)
                return;

            float sway = Mathf.Sin(Time.time * 4.2f) * 0.006f;
            float length = _streamStart.y - _streamEnd.y;
            var points = new Vector3[_waterStream.positionCount];
            for (int index = 0; index < points.Length; index++)
            {
                float t = index / (float)(points.Length - 1);
                float envelope = Mathf.Sin(t * Mathf.PI);
                points[index] = Vector3.Lerp(_streamStart, _streamEnd, t) +
                                new Vector3(sway * envelope, 0f, Mathf.Sin(Time.time * 3f + t * 2f) * 0.004f * envelope);
                points[index].y = _streamStart.y - length * t;
            }
            _waterStream.SetPositions(points);
        }

        private void UpdatePuddle()
        {
            if (_puddleTransform == null)
                return;

            bool visible = _puddleAmount > 0.001f;
            if (_puddleTransform.gameObject.activeSelf != visible)
                _puddleTransform.gameObject.SetActive(visible);
            if (!visible)
                return;

            float diameter = Mathf.Lerp(0.16f, MaxPuddleDiameter, Mathf.Sqrt(_puddleAmount));
            _puddleTransform.position = new Vector3(_streamEnd.x, _streamEnd.y - 0.005f, _streamEnd.z);
            _puddleTransform.localScale = new Vector3(diameter, 0.008f, diameter);

            if (_puddleRenderer != null)
            {
                Color color = new Color(0.38f, 0.72f, 0.9f, Mathf.Lerp(0.16f, 0.58f, _puddleAmount));
                _puddleRenderer.GetPropertyBlock(_puddleProperties);
                _puddleProperties.SetColor("_BaseColor", color);
                _puddleProperties.SetColor("_Color", color);
                _puddleRenderer.SetPropertyBlock(_puddleProperties);
            }
        }

        private static float FindFloorY(Vector3 outlet, Bounds showerBounds, Transform showerRoot)
        {
            Vector3 origin = outlet + Vector3.up * 0.2f;
            RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, 12f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (first, second) => first.distance.CompareTo(second.distance));
            foreach (RaycastHit hit in hits)
            {
                if (hit.collider != null && !hit.collider.transform.IsChildOf(showerRoot))
                    return hit.point.y;
            }

            return showerBounds.min.y - 1.8f;
        }

        private static Material CreateWaterMaterial(Color color)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
                shader = Shader.Find("Sprites/Default");
            if (shader == null)
                return null;

            var material = new Material(shader);
            material.name = "Runtime_ShowerWater";
            if (material.HasProperty("_Surface"))
                material.SetFloat("_Surface", 1f);
            if (material.HasProperty("_Blend"))
                material.SetFloat("_Blend", 0f);
            if (material.HasProperty("_SrcBlend"))
                material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (material.HasProperty("_DstBlend"))
                material.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (material.HasProperty("_ZWrite"))
                material.SetFloat("_ZWrite", 0f);
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color"))
                material.SetColor("_Color", color);
            material.SetOverrideTag("RenderType", "Transparent");
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.DisableKeyword("_SURFACE_TYPE_OPAQUE");
            return material;
        }

        private void CreateWaterAudio()
        {
            _waterAudio = gameObject.AddComponent<AudioSource>();
            _waterAudio.playOnAwake = false;
            _waterAudio.loop = true;
            _waterAudio.spatialBlend = 1f;
            _waterAudio.rolloffMode = AudioRolloffMode.Logarithmic;
            _waterAudio.minDistance = 1.2f;
            _waterAudio.maxDistance = 12f;
            _waterAudio.volume = 0.45f;
            if (AudioManager.Instance != null)
                _waterAudio.clip = AudioManager.Instance.LoopPipeWaterJet;
        }
    }
}
