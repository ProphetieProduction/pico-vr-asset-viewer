using UnityEngine;
using UnityEngine.UI;

namespace Prophetie.AssetViewer
{
    /// <summary>
    /// World-space English HUD for scale presets, lighting, passthrough,
    /// wireframe bounds, catalog cycling, and mesh stats.
    /// </summary>
    public sealed class ViewerHudController : MonoBehaviour
    {
        [SerializeField] AssetViewerConfig config;
        [SerializeField] TwoHandedAssetManipulator manipulator;
        [SerializeField] TurntableRig turntable;
        [SerializeField] ScaleRulerOverlay ruler;
        [SerializeField] StudioLightingRig lighting;
        [SerializeField] PicoPassthroughController passthrough;
        [SerializeField] RuntimeAssetCatalog catalog;
        [SerializeField] Text statusText;
        [SerializeField] Text scaleText;
        [SerializeField] Text lightingText;
        [SerializeField] Text passthroughText;

        int presetIndex;

        public void Configure(
            AssetViewerConfig viewerConfig,
            TwoHandedAssetManipulator assetManipulator,
            TurntableRig rig,
            ScaleRulerOverlay overlay,
            StudioLightingRig lightingRig,
            PicoPassthroughController passthroughController,
            RuntimeAssetCatalog assetCatalog,
            Text status,
            Text scale,
            Text lightingLabel,
            Text passthroughLabel)
        {
            config = viewerConfig;
            manipulator = assetManipulator;
            turntable = rig;
            ruler = overlay;
            lighting = lightingRig;
            passthrough = passthroughController;
            catalog = assetCatalog;
            statusText = status;
            scaleText = scale;
            lightingText = lightingLabel;
            passthroughText = passthroughLabel;
            presetIndex = config != null ? config.IndexOfTrueScale() : 3;
            RefreshLabels();
        }

        void Start()
        {
            presetIndex = config != null ? config.IndexOfTrueScale() : 3;
            RefreshLabels();
        }

        void LateUpdate()
        {
            if (statusText == null)
                return;
            string catalogStatus = catalog != null ? catalog.Status : "Catalog unavailable";
            string stats = string.Empty;
            if (ruler != null)
            {
                ScaleRulerOverlay.MeshStats meshStats = ruler.Stats;
                stats = "  |  " + meshStats.triangles + " tris";
            }
            statusText.text = catalogStatus + stats;
        }

        public void ApplyNextScalePreset()
        {
            float[] presets = config != null ? config.ResolvedScalePresets : AssetViewerConfig.DefaultScalePresets;
            presetIndex = (presetIndex + 1) % presets.Length;
            ApplyCurrentPreset(presets);
        }

        public void ApplyPreviousScalePreset()
        {
            float[] presets = config != null ? config.ResolvedScalePresets : AssetViewerConfig.DefaultScalePresets;
            presetIndex = (presetIndex - 1 + presets.Length) % presets.Length;
            ApplyCurrentPreset(presets);
        }

        public void ApplyTrueScale()
        {
            if (manipulator != null)
                manipulator.ResetToTrueScale();
            presetIndex = config != null ? config.IndexOfTrueScale() : 3;
            RefreshLabels();
        }

        void ApplyCurrentPreset(float[] presets)
        {
            if (manipulator != null)
                manipulator.ApplyScalePreset(presets[presetIndex]);
            RefreshLabels();
        }

        public void CycleLighting()
        {
            if (lighting != null)
                lighting.CyclePreset();
            RefreshLabels();
        }

        public void TogglePassthrough()
        {
            if (passthrough != null)
                passthrough.TogglePassthrough();
            RefreshLabels();
        }

        public void ToggleWireframe()
        {
            if (ruler != null)
                ruler.ToggleVisible();
            RefreshLabels();
        }

        public void ToggleTurntable()
        {
            if (turntable != null)
                turntable.ToggleSpin();
        }

        public void ResetTurntable()
        {
            if (turntable != null)
                turntable.ResetYaw();
            if (turntable != null)
                turntable.GroundContentOnPedestal();
        }

        public void NextAsset()
        {
            if (catalog != null)
                catalog.ShowNext();
        }

        public void PreviousAsset()
        {
            if (catalog != null)
                catalog.ShowPrevious();
        }

        void RefreshLabels()
        {
            float[] presets = config != null ? config.ResolvedScalePresets : AssetViewerConfig.DefaultScalePresets;
            presetIndex = Mathf.Clamp(presetIndex, 0, presets.Length - 1);
            if (scaleText != null)
                scaleText.text = "Scale " + presets[presetIndex].ToString("0.##") + "x";
            if (lightingText != null)
                lightingText.text = lighting != null ? lighting.PresetLabel() : "Neutral Studio";
            if (passthroughText != null)
                passthroughText.text = passthrough != null && passthrough.IsPassthrough ? "Passthrough On" : "Studio Room";
        }
    }
}
