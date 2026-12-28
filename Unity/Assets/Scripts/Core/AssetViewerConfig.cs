using UnityEngine;

namespace Prophetie.AssetViewer
{
    /// <summary>
    /// Shared tuning for the viewer: scale presets, turntable motion, scale limits,
    /// and the default studio or passthrough presentation.
    /// </summary>
    [CreateAssetMenu(fileName = "AssetViewerConfig", menuName = "Prophetie/Asset Viewer Config")]
    public sealed class AssetViewerConfig : ScriptableObject
    {
        public static readonly float[] DefaultScalePresets = { 0.1f, 0.25f, 0.5f, 1f, 2f };

        [Header("Scale")]
        [Tooltip("Display scale presets. 1.0 is true real-world meter scale.")]
        public float[] scalePresets = { 0.1f, 0.25f, 0.5f, 1f, 2f };

        [Min(0.01f)] public float minScale = 0.05f;
        [Min(0.01f)] public float maxScale = 4f;

        [Tooltip("When a pinch scale lands within this fraction of 1.0, snap to exact true scale.")]
        [Range(0.01f, 0.25f)] public float trueScaleSnapWindow = 0.06f;

        [Header("Turntable")]
        [Tooltip("Idle yaw speed in degrees per second.")]
        public float turntableDegreesPerSecond = 18f;

        [Tooltip("Extra yaw speed applied by a fully deflected thumbstick, in degrees per second.")]
        public float thumbstickDegreesPerSecond = 90f;

        [Range(0f, 0.95f)] public float thumbstickDeadzone = 0.18f;

        [Tooltip("Seconds for yaw speed to ease toward its target.")]
        [Min(0.01f)] public float turntableSmoothTime = 0.18f;

        public bool turntableSpinsOnStart = true;

        [Header("Bounds")]
        [Tooltip("Largest displayed extent, in meters, before a preset is clamped by the viewer.")]
        [Min(0.1f)] public float maxDisplayedExtentMeters = 3f;

        [Min(0.001f)] public float wireframeWidthMeters = 0.004f;

        [Header("Presentation")]
        public bool startInPassthrough;
        public Color studioBackground = new Color(0.08f, 0.09f, 0.11f, 1f);
        public Color wireframeColor = new Color(0.35f, 0.85f, 1f, 1f);

        [Header("Catalog")]
        [Tooltip("Folder name under Application.persistentDataPath that holds local .obj and .glb files.")]
        public string catalogFolderName = "Catalog";

        public float[] ResolvedScalePresets
        {
            get
            {
                if (scalePresets == null || scalePresets.Length == 0)
                    return DefaultScalePresets;
                return scalePresets;
            }
        }

        public float ClampScale(float scale)
        {
            return Mathf.Clamp(scale, minScale, Mathf.Max(minScale, maxScale));
        }

        public float SnapToTrueScale(float scale)
        {
            if (Mathf.Abs(scale - 1f) <= trueScaleSnapWindow)
                return 1f;
            return ClampScale(scale);
        }

        public int IndexOfTrueScale()
        {
            float[] presets = ResolvedScalePresets;
            for (int i = 0; i < presets.Length; i++)
            {
                if (Mathf.Approximately(presets[i], 1f))
                    return i;
            }
            return 0;
        }

        void OnValidate()
        {
            if (maxScale < minScale)
                maxScale = minScale;
            if (scalePresets == null || scalePresets.Length == 0)
                scalePresets = (float[])DefaultScalePresets.Clone();
        }
    }
}
