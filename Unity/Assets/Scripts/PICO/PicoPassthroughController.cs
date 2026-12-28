using UnityEngine;
#if ENABLE_PICO_XR_SDK || PICO_XR_SDK
using ByteDance.PICO.XR;
using ByteDance.PICO.OpenXR;
#endif

namespace Prophetie.AssetViewer
{
    /// <summary>
    /// Switches between the opaque studio cyclorama and live passthrough.
    /// Uses the PICO XR video see-through flag when the SDK is present, and
    /// falls back to a transparent camera clear when it is not.
    /// </summary>
    public sealed class PicoPassthroughController : MonoBehaviour
    {
        [SerializeField] AssetViewerConfig config;
        [SerializeField] Camera viewerCamera;
        [SerializeField] GameObject studioCyclorama;

        bool passthrough;
        bool pausedByFocusLoss;
        bool audioWasPaused;
        CameraClearFlags studioClearFlags;
        Color studioBackground;

        public bool IsPassthrough => passthrough;

        public void Configure(AssetViewerConfig viewerConfig, Camera camera, GameObject cyclorama)
        {
            config = viewerConfig;
            viewerCamera = camera;
            studioCyclorama = cyclorama;
        }

        void Awake()
        {
            if (viewerCamera == null)
                viewerCamera = Camera.main;
            if (viewerCamera != null)
            {
                studioClearFlags = viewerCamera.clearFlags;
                studioBackground = viewerCamera.backgroundColor;
            }
        }

        void OnEnable()
        {
#if ENABLE_PICO_XR_SDK || PICO_XR_SDK
            PXR_Plugin.System.FocusStateLost += OnFocusLost;
            PXR_Plugin.System.FocusStateAcquired += OnFocusAcquired;
#endif
        }

        void OnDisable()
        {
#if ENABLE_PICO_XR_SDK || PICO_XR_SDK
            PXR_Plugin.System.FocusStateLost -= OnFocusLost;
            PXR_Plugin.System.FocusStateAcquired -= OnFocusAcquired;
#endif
        }

        void Start()
        {
            bool startPassthrough = config != null && config.startInPassthrough;
            SetPassthrough(startPassthrough);
        }

        void OnApplicationPause(bool pauseStatus)
        {
            if (pauseStatus)
                OnFocusLost();
            else
                OnFocusAcquired();
        }

        void OnApplicationFocus(bool hasFocus)
        {
            if (hasFocus)
                OnFocusAcquired();
            else
                OnFocusLost();
        }

        public void TogglePassthrough()
        {
            SetPassthrough(!passthrough);
        }

        public void SetPassthrough(bool enabled)
        {
            passthrough = enabled;
            ApplyPresentation();
        }

        void ApplyPresentation()
        {
            if (studioCyclorama != null)
                studioCyclorama.SetActive(!passthrough);

            if (viewerCamera != null)
            {
                if (passthrough)
                {
                    viewerCamera.clearFlags = CameraClearFlags.SolidColor;
                    viewerCamera.backgroundColor = new Color(0f, 0f, 0f, 0f);
                }
                else
                {
                    viewerCamera.clearFlags = studioClearFlags == 0 ? CameraClearFlags.SolidColor : studioClearFlags;
                    Color background = config != null ? config.studioBackground : studioBackground;
                    background.a = 1f;
                    viewerCamera.backgroundColor = background;
                }
            }

            ApplySeeThrough(passthrough && !pausedByFocusLoss);
        }

        void ApplySeeThrough(bool enabled)
        {
#if ENABLE_PICO_XR_SDK || PICO_XR_SDK
            PXR_Manager.EnableVideoSeeThrough = enabled;
            if (PassthroughFeature.isExtensionEnable)
                PassthroughFeature.EnableVideoSeeThrough = enabled;
#else
            _ = enabled;
#endif
        }

        void OnFocusLost()
        {
            if (pausedByFocusLoss)
                return;
            pausedByFocusLoss = true;
            audioWasPaused = AudioListener.pause;
            AudioListener.pause = true;
            ApplySeeThrough(false);
        }

        void OnFocusAcquired()
        {
            if (!pausedByFocusLoss)
                return;
            pausedByFocusLoss = false;
            AudioListener.pause = audioWasPaused;
            ApplyPresentation();
        }
    }
}
