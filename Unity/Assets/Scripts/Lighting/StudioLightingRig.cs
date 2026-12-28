using UnityEngine;
using UnityEngine.XR;

namespace Prophetie.AssetViewer
{
    public enum StudioLightingPreset
    {
        NeutralStudio = 0,
        DramaticRim = 1,
        LowLightInspection = 2
    }

    /// <summary>
    /// Three real-time lighting looks for inspecting a model, plus key-light
    /// orbit driven by the left thumbstick.
    /// </summary>
    public sealed class StudioLightingRig : MonoBehaviour
    {
        [SerializeField] AssetViewerConfig config;
        [SerializeField] Light keyLight;
        [SerializeField] Light fillLight;
        [SerializeField] Light rimLight;
        [SerializeField] Transform orbitPivot;

        StudioLightingPreset preset = StudioLightingPreset.NeutralStudio;
        float orbitYaw = 35f;
        float orbitPitch = 42f;

        public StudioLightingPreset Preset => preset;

        public void Configure(AssetViewerConfig viewerConfig, Light key, Light fill, Light rim, Transform pivot)
        {
            config = viewerConfig;
            keyLight = key;
            fillLight = fill;
            rimLight = rim;
            orbitPivot = pivot;
            ApplyPreset(preset);
        }

        void Awake()
        {
            if (orbitPivot == null)
                orbitPivot = transform;
            ApplyPreset(preset);
        }

        void Update()
        {
            InputDevice device = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
            if (!device.isValid)
                return;
            if (!device.TryGetFeatureValue(CommonUsages.primary2DAxis, out Vector2 axis))
                return;

            float deadzone = config != null ? config.thumbstickDeadzone : 0.18f;
            if (axis.sqrMagnitude < deadzone * deadzone)
                return;

            orbitYaw += axis.x * 70f * Time.deltaTime;
            orbitPitch = Mathf.Clamp(orbitPitch - axis.y * 45f * Time.deltaTime, 8f, 80f);
            ApplyOrbit();
        }

        public void ApplyPreset(StudioLightingPreset next)
        {
            preset = next;
            switch (preset)
            {
                case StudioLightingPreset.DramaticRim:
                    SetLight(keyLight, new Color(1f, 0.93f, 0.84f), 0.55f, true);
                    SetLight(fillLight, new Color(0.35f, 0.42f, 0.55f), 0.12f, false);
                    SetLight(rimLight, new Color(0.75f, 0.86f, 1f), 1.8f, false);
                    RenderSettings.ambientLight = new Color(0.04f, 0.045f, 0.06f);
                    break;
                case StudioLightingPreset.LowLightInspection:
                    SetLight(keyLight, new Color(0.72f, 0.78f, 0.9f), 0.28f, true);
                    SetLight(fillLight, new Color(0.25f, 0.28f, 0.34f), 0.08f, false);
                    SetLight(rimLight, new Color(0.45f, 0.5f, 0.62f), 0.2f, false);
                    RenderSettings.ambientLight = new Color(0.015f, 0.016f, 0.02f);
                    break;
                default:
                    SetLight(keyLight, new Color(1f, 0.98f, 0.94f), 1.15f, true);
                    SetLight(fillLight, new Color(0.78f, 0.84f, 0.95f), 0.45f, false);
                    SetLight(rimLight, new Color(0.9f, 0.93f, 1f), 0.35f, false);
                    RenderSettings.ambientLight = new Color(0.18f, 0.19f, 0.21f);
                    break;
            }
            ApplyOrbit();
        }

        public void CyclePreset()
        {
            int next = ((int)preset + 1) % 3;
            ApplyPreset((StudioLightingPreset)next);
        }

        public string PresetLabel()
        {
            switch (preset)
            {
                case StudioLightingPreset.DramaticRim:
                    return "Dramatic Rim";
                case StudioLightingPreset.LowLightInspection:
                    return "Low-Light Inspection";
                default:
                    return "Neutral Studio";
            }
        }

        void ApplyOrbit()
        {
            if (keyLight == null)
                return;
            Transform pivot = orbitPivot != null ? orbitPivot : transform;
            Quaternion orbit = Quaternion.Euler(orbitPitch, orbitYaw, 0f);
            keyLight.transform.SetPositionAndRotation(
                pivot.position + orbit * new Vector3(0f, 0f, -2.2f),
                orbit);
        }

        static void SetLight(Light light, Color color, float intensity, bool shadows)
        {
            if (light == null)
                return;
            light.color = color;
            light.intensity = intensity;
            light.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            light.type = LightType.Directional;
        }
    }
}
