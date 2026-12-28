using System.IO;
using Prophetie.AssetViewer;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.UI;
using Unity.XR.CoreUtils;
#if ENABLE_PICO_XR_SDK || PICO_XR_SDK
using ByteDance.PICO.XR;
#endif

namespace Prophetie.AssetViewer.Editor
{
    /// <summary>
    /// Builds Assets/Scenes/AssetViewer.unity from primitives and project scripts,
    /// so the scene does not depend on hand-authored asset GUIDs.
    /// </summary>
    public static class PicoAssetViewerSceneBuilder
    {
        const string ScenePath = "Assets/Scenes/AssetViewer.unity";
        const string ConfigPath = "Assets/Settings/AssetViewerConfig.asset";

        [MenuItem("Prophétie/Build Asset Viewer Scene")]
        public static void Build()
        {
            Directory.CreateDirectory("Assets/Scenes");
            Directory.CreateDirectory("Assets/Settings");

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            AssetViewerConfig config = LoadOrCreateConfig();

            GameObject cyclorama = CreateCyclorama(config);
            Camera camera = CreateXrOrigin();
            CreateInteractionRig();
            CreatePedestal(out Transform pedestal, out Transform content);

            GameObject systems = new GameObject("Viewer Systems");
            TurntableRig turntable = systems.AddComponent<TurntableRig>();
            turntable.Configure(config, pedestal, content);

            XRGrabInteractable grab = content.gameObject.AddComponent<XRGrabInteractable>();
            Rigidbody body = content.gameObject.GetComponent<Rigidbody>();
            if (body == null)
                body = content.gameObject.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            grab.movementType = XRBaseInteractable.MovementType.Instantaneous;

            TwoHandedAssetManipulator manipulator = content.gameObject.AddComponent<TwoHandedAssetManipulator>();
            manipulator.Configure(config, turntable, content);

            LineRenderer[] edges = CreateWireframe(config);
            TextMesh readout = CreateReadout();
            ScaleRulerOverlay ruler = systems.AddComponent<ScaleRulerOverlay>();
            ruler.Configure(config, content, readout, edges);

            Light key = CreateLight("Key Light", new Vector3(1.6f, 2.4f, -1.4f));
            Light fill = CreateLight("Fill Light", new Vector3(-1.8f, 1.6f, -1.2f));
            Light rim = CreateLight("Rim Light", new Vector3(0.2f, 2.2f, 1.8f));
            StudioLightingRig lighting = systems.AddComponent<StudioLightingRig>();
            lighting.Configure(config, key, fill, rim, pedestal);

            PicoPassthroughController passthrough = systems.AddComponent<PicoPassthroughController>();
            passthrough.Configure(config, camera, cyclorama);

            RuntimeAssetCatalog catalog = systems.AddComponent<RuntimeAssetCatalog>();
            catalog.Configure(config, content, turntable, ruler);

            CreateHud(config, manipulator, turntable, ruler, lighting, passthrough, catalog);

            EditorSceneManager.SaveScene(scene, ScenePath);
            AddSceneToBuildSettings(ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log("[Asset Viewer] Built " + ScenePath);
        }

        static AssetViewerConfig LoadOrCreateConfig()
        {
            AssetViewerConfig config = AssetDatabase.LoadAssetAtPath<AssetViewerConfig>(ConfigPath);
            if (config != null)
                return config;
            config = ScriptableObject.CreateInstance<AssetViewerConfig>();
            AssetDatabase.CreateAsset(config, ConfigPath);
            return config;
        }

        static Camera CreateXrOrigin()
        {
            GameObject root = new GameObject("XR Origin");
            XROrigin origin = root.AddComponent<XROrigin>();

            GameObject offset = new GameObject("Camera Offset");
            offset.transform.SetParent(root.transform, false);

            GameObject cameraObject = new GameObject("Main Camera");
            cameraObject.tag = "MainCamera";
            cameraObject.transform.SetParent(offset.transform, false);
            cameraObject.transform.localPosition = new Vector3(0f, 1.6f, 0f);
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.08f, 0.09f, 0.11f, 1f);
            camera.nearClipPlane = 0.05f;
            cameraObject.AddComponent<AudioListener>();

            origin.Camera = camera;
            origin.CameraFloorOffsetObject = offset;
            origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor;

#if ENABLE_PICO_XR_SDK || PICO_XR_SDK
            if (Object.FindFirstObjectByType<PXR_Manager>() == null)
                root.AddComponent<PXR_Manager>();
#endif
            root.transform.position = new Vector3(0f, 0f, -1.6f);
            return camera;
        }


        static void CreateInteractionRig()
        {
            GameObject manager = new GameObject("XR Interaction Manager");
            manager.AddComponent<XRInteractionManager>();

            GameObject eventSystem = new GameObject("Event System");
            eventSystem.AddComponent<EventSystem>();
            eventSystem.AddComponent<XRUIInputModule>();

            CreateController("Left Controller", new Vector3(-0.25f, 1.2f, -1.25f));
            CreateController("Right Controller", new Vector3(0.25f, 1.2f, -1.25f));
        }

        static void CreateController(string name, Vector3 position)
        {
            GameObject controller = new GameObject(name);
            controller.transform.position = position;
            GameObject origin = GameObject.Find("XR Origin");
            if (origin != null)
                controller.transform.SetParent(origin.transform, true);

            XRRayInteractor ray = controller.AddComponent<XRRayInteractor>();
            ray.lineType = XRRayInteractor.LineType.StraightLine;

            bool left = name.StartsWith("Left");
            string hand = left ? "{LeftHand}" : "{RightHand}";
            TrackedPoseDriver driver = controller.AddComponent<TrackedPoseDriver>();
            driver.positionInput = new InputActionProperty(new InputAction(
                name + " Position",
                binding: "<XRController>" + hand + "/devicePosition"));
            driver.rotationInput = new InputActionProperty(new InputAction(
                name + " Rotation",
                binding: "<XRController>" + hand + "/deviceRotation"));
        }

        static void CreatePedestal(out Transform pedestal, out Transform content)
        {
            GameObject pedestalObject = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pedestalObject.name = "Inspection Pedestal";
            pedestalObject.transform.position = new Vector3(0f, 0.45f, 0f);
            pedestalObject.transform.localScale = new Vector3(0.7f, 0.45f, 0.7f);
            pedestal = pedestalObject.transform;

            GameObject turntableRoot = new GameObject("Turntable");
            turntableRoot.transform.position = new Vector3(0f, 0.9f, 0f);

            GameObject contentObject = new GameObject("Inspected Asset");
            contentObject.transform.SetParent(turntableRoot.transform, false);
            BoxCollider grabCollider = contentObject.AddComponent<BoxCollider>();
            grabCollider.size = new Vector3(0.6f, 0.6f, 0.6f);
            grabCollider.center = new Vector3(0f, 0.2f, 0f);
            content = contentObject.transform;
            pedestal = turntableRoot.transform;

            GameObject sample = GameObject.CreatePrimitive(PrimitiveType.Cube);
            sample.name = "Sample Meter Cube";
            sample.transform.SetParent(content, false);
            sample.transform.localScale = Vector3.one * 0.25f;
            sample.transform.localPosition = new Vector3(0f, 0.125f, 0f);
        }

        static GameObject CreateCyclorama(AssetViewerConfig config)
        {
            GameObject room = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            room.name = "Studio Cyclorama";
            room.transform.position = new Vector3(0f, 1.2f, 0f);
            room.transform.localScale = Vector3.one * 12f;
            Collider collider = room.GetComponent<Collider>();
            if (collider != null)
                Object.DestroyImmediate(collider);

            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
                shader = Shader.Find("Unlit/Color");
            Material material = new Material(shader != null ? shader : Shader.Find("Standard"));
            Color background = config != null ? config.studioBackground : new Color(0.08f, 0.09f, 0.11f, 1f);
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", background);
            if (material.HasProperty("_Color"))
                material.SetColor("_Color", background);
            material.name = "StudioCyclorama";
            SaveAsset(material, "Assets/Settings/StudioCyclorama.mat");
            room.GetComponent<MeshRenderer>().sharedMaterial = material;

            // Render the inside of the sphere.
            MeshFilter filter = room.GetComponent<MeshFilter>();
            Mesh mesh = Object.Instantiate(filter.sharedMesh);
            mesh.name = "StudioCycloramaInside";
            int[] triangles = mesh.triangles;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int swap = triangles[i];
                triangles[i] = triangles[i + 1];
                triangles[i + 1] = swap;
            }
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            SaveAsset(mesh, "Assets/Settings/StudioCycloramaInside.asset");
            filter.sharedMesh = mesh;
            return room;
        }

        static LineRenderer[] CreateWireframe(AssetViewerConfig config)
        {
            GameObject root = new GameObject("Bounds Wireframe");
            LineRenderer[] edges = new LineRenderer[12];
            Shader shader = Shader.Find("Sprites/Default");
            Material material = new Material(shader != null ? shader : Shader.Find("Unlit/Color"));
            material.name = "BoundsWireframe";
            SaveAsset(material, "Assets/Settings/BoundsWireframe.mat");
            Color color = config != null ? config.wireframeColor : Color.cyan;
            float width = config != null ? config.wireframeWidthMeters : 0.004f;

            for (int i = 0; i < edges.Length; i++)
            {
                GameObject edge = new GameObject("Edge " + i);
                edge.transform.SetParent(root.transform, false);
                LineRenderer line = edge.AddComponent<LineRenderer>();
                line.sharedMaterial = material;
                line.startColor = color;
                line.endColor = color;
                line.startWidth = width;
                line.endWidth = width;
                line.positionCount = 2;
                line.useWorldSpace = true;
                line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                edges[i] = line;
            }
            return edges;
        }

        static TextMesh CreateReadout()
        {
            GameObject label = new GameObject("Metric Readout");
            TextMesh text = label.AddComponent<TextMesh>();
            text.text = "W 0.000 m";
            text.characterSize = 0.02f;
            text.fontSize = 48;
            text.anchor = TextAnchor.LowerCenter;
            text.alignment = TextAlignment.Center;
            text.color = Color.white;
            return text;
        }

        static Light CreateLight(string name, Vector3 position)
        {
            GameObject lightObject = new GameObject(name);
            lightObject.transform.position = position;
            lightObject.transform.LookAt(new Vector3(0f, 1f, 0f));
            Light light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            return light;
        }

        static void CreateHud(
            AssetViewerConfig config,
            TwoHandedAssetManipulator manipulator,
            TurntableRig turntable,
            ScaleRulerOverlay ruler,
            StudioLightingRig lighting,
            PicoPassthroughController passthrough,
            RuntimeAssetCatalog catalog)
        {
            GameObject canvasObject = new GameObject("Viewer HUD");
            canvasObject.transform.position = new Vector3(0.55f, 1.15f, -0.55f);
            canvasObject.transform.rotation = Quaternion.Euler(0f, -25f, 0f);
            Canvas canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvasObject.AddComponent<CanvasScaler>();
            canvasObject.AddComponent<GraphicRaycaster>();
            RectTransform canvasRect = canvasObject.GetComponent<RectTransform>();
            canvasRect.sizeDelta = new Vector2(640f, 420f);
            canvasObject.transform.localScale = Vector3.one * 0.0012f;

            ViewerHudController hud = canvasObject.AddComponent<ViewerHudController>();

            Text title = CreateLabel(canvasObject.transform, "Title", "PICO VR Asset Viewer", new Vector2(0f, 170f), 32);
            Text status = CreateLabel(canvasObject.transform, "Status", "Catalog idle", new Vector2(0f, 125f), 20);
            Text scale = CreateLabel(canvasObject.transform, "Scale", "Scale 1x", new Vector2(0f, 85f), 22);
            Text lightingLabel = CreateLabel(canvasObject.transform, "Lighting", "Neutral Studio", new Vector2(0f, 50f), 22);
            Text passthroughLabel = CreateLabel(canvasObject.transform, "Passthrough", "Studio Room", new Vector2(0f, 15f), 22);
            _ = title;

            hud.Configure(config, manipulator, turntable, ruler, lighting, passthrough, catalog, status, scale, lightingLabel, passthroughLabel);

            CreateButton(canvasObject.transform, "Previous Scale", new Vector2(-150f, -40f), hud.ApplyPreviousScalePreset);
            CreateButton(canvasObject.transform, "Next Scale", new Vector2(150f, -40f), hud.ApplyNextScalePreset);
            CreateButton(canvasObject.transform, "True Scale 1:1", new Vector2(0f, -40f), hud.ApplyTrueScale);
            CreateButton(canvasObject.transform, "Lighting", new Vector2(-150f, -100f), hud.CycleLighting);
            CreateButton(canvasObject.transform, "Passthrough", new Vector2(150f, -100f), hud.TogglePassthrough);
            CreateButton(canvasObject.transform, "Wireframe", new Vector2(0f, -100f), hud.ToggleWireframe);
            CreateButton(canvasObject.transform, "Previous Asset", new Vector2(-150f, -160f), hud.PreviousAsset);
            CreateButton(canvasObject.transform, "Next Asset", new Vector2(150f, -160f), hud.NextAsset);
            CreateButton(canvasObject.transform, "Reset Turntable", new Vector2(0f, -160f), hud.ResetTurntable);
        }

        static Text CreateLabel(Transform parent, string name, string value, Vector2 position, int size)
        {
            GameObject label = new GameObject(name);
            label.transform.SetParent(parent, false);
            Text text = label.AddComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.text = value;
            text.fontSize = size;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = Color.white;
            RectTransform rect = text.rectTransform;
            rect.sizeDelta = new Vector2(600f, 40f);
            rect.anchoredPosition = position;
            return text;
        }

        static void CreateButton(Transform parent, string label, Vector2 position, UnityAction action)
        {
            GameObject buttonObject = new GameObject(label);
            buttonObject.transform.SetParent(parent, false);
            Image image = buttonObject.AddComponent<Image>();
            image.color = new Color(0.16f, 0.2f, 0.26f, 0.95f);
            Button button = buttonObject.AddComponent<Button>();
            RectTransform rect = buttonObject.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(180f, 46f);
            rect.anchoredPosition = position;

            GameObject textObject = new GameObject("Label");
            textObject.transform.SetParent(buttonObject.transform, false);
            Text text = textObject.AddComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.text = label;
            text.fontSize = 20;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = Color.white;
            RectTransform textRect = text.rectTransform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;

            UnityEventTools.AddPersistentListener(button.onClick, action);
        }


        static void SaveAsset(Object asset, string path)
        {
            Object existing = AssetDatabase.LoadAssetAtPath<Object>(path);
            if (existing != null)
                AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(asset, path);
        }

        static void AddSceneToBuildSettings(string scenePath)
        {
            EditorBuildSettingsScene[] scenes = EditorBuildSettings.scenes;
            for (int i = 0; i < scenes.Length; i++)
            {
                if (scenes[i].path == scenePath)
                    return;
            }
            var next = new EditorBuildSettingsScene[scenes.Length + 1];
            scenes.CopyTo(next, 0);
            next[scenes.Length] = new EditorBuildSettingsScene(scenePath, true);
            EditorBuildSettings.scenes = next;
        }
    }
}
