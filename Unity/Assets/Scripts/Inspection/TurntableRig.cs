using UnityEngine;
using UnityEngine.XR;

namespace Prophetie.AssetViewer
{
    /// <summary>
    /// Rotates the inspection pedestal around yaw, lets the right thumbstick
    /// drive speed, and seats the inspected mesh on the pedestal using the
    /// combined renderer bounds.
    /// </summary>
    public sealed class TurntableRig : MonoBehaviour
    {
        [SerializeField] AssetViewerConfig config;
        [SerializeField] Transform pedestal;
        [SerializeField] Transform contentRoot;

        float currentSpeed;
        float speedVelocity;
        float targetUserSpeed;
        bool spinning = true;
        bool pausedByGrab;

        public Transform ContentRoot => contentRoot != null ? contentRoot : transform;
        public Transform Pedestal => pedestal != null ? pedestal : transform;
        public bool IsSpinning => spinning && !pausedByGrab;

        public void Configure(AssetViewerConfig viewerConfig, Transform pedestalTransform, Transform content)
        {
            config = viewerConfig;
            pedestal = pedestalTransform;
            contentRoot = content;
            spinning = config == null || config.turntableSpinsOnStart;
        }

        void Awake()
        {
            if (pedestal == null)
                pedestal = transform;
            if (contentRoot == null)
                contentRoot = transform;
            if (config != null)
                spinning = config.turntableSpinsOnStart;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            ReadThumbstick();

            float idle = 0f;
            if (spinning && !pausedByGrab)
                idle = config != null ? config.turntableDegreesPerSecond : 18f;

            float target = idle + targetUserSpeed;
            float smooth = config != null ? config.turntableSmoothTime : 0.18f;
            currentSpeed = Mathf.SmoothDamp(currentSpeed, target, ref speedVelocity, smooth, Mathf.Infinity, dt);

            if (Mathf.Abs(currentSpeed) > 0.01f)
                Pedestal.Rotate(0f, currentSpeed * dt, 0f, Space.World);
        }

        void ReadThumbstick()
        {
            targetUserSpeed = 0f;
            InputDevice device = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            if (!device.isValid)
                return;
            if (!device.TryGetFeatureValue(CommonUsages.primary2DAxis, out Vector2 axis))
                return;

            float deadzone = config != null ? config.thumbstickDeadzone : 0.18f;
            if (Mathf.Abs(axis.x) < deadzone)
                return;

            float signed = Mathf.Sign(axis.x) * Mathf.InverseLerp(deadzone, 1f, Mathf.Abs(axis.x));
            float maxSpeed = config != null ? config.thumbstickDegreesPerSecond : 90f;
            targetUserSpeed = signed * maxSpeed;
        }

        public void SetPausedByGrab(bool paused)
        {
            pausedByGrab = paused;
        }

        public void ToggleSpin()
        {
            spinning = !spinning;
        }

        public void SetSpinning(bool value)
        {
            spinning = value;
        }

        public void ResetYaw()
        {
            Pedestal.rotation = Quaternion.identity;
            currentSpeed = 0f;
            speedVelocity = 0f;
        }

        /// <summary>
        /// Moves the content so the combined renderer bounds sit on the pedestal top,
        /// centered on the pedestal axis. Does not change scale.
        /// </summary>
        public void GroundContentOnPedestal()
        {
            Transform content = ContentRoot;
            if (!TryGetCombinedBounds(content, out Bounds bounds))
                return;

            float pedestalTop = Pedestal.position.y;
            Renderer pedestalRenderer = Pedestal.GetComponent<Renderer>();
            if (pedestalRenderer != null)
                pedestalTop = pedestalRenderer.bounds.max.y;

            Vector3 delta = new Vector3(
                Pedestal.position.x - bounds.center.x,
                pedestalTop - bounds.min.y,
                Pedestal.position.z - bounds.center.z);
            content.position += delta;
        }

        public static bool TryGetCombinedBounds(Transform root, out Bounds bounds)
        {
            bounds = new Bounds();
            if (root == null)
                return false;

            Renderer[] renderers = root.GetComponentsInChildren<Renderer>();
            bool any = false;
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null || !renderer.enabled)
                    continue;
                if (renderer is LineRenderer)
                    continue;
                if (!any)
                {
                    bounds = renderer.bounds;
                    any = true;
                }
                else
                {
                    bounds.Encapsulate(renderer.bounds);
                }
            }
            return any;
        }
    }
}
