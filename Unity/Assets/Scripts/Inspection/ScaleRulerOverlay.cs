using UnityEngine;

namespace Prophetie.AssetViewer
{
    /// <summary>
    /// Measures the inspected asset in world space and draws a metric bounding
    /// wireframe with an English readout of size and mesh complexity.
    /// </summary>
    public sealed class ScaleRulerOverlay : MonoBehaviour
    {
        [SerializeField] AssetViewerConfig config;
        [SerializeField] Transform inspectedRoot;
        [SerializeField] TextMesh readout;
        [SerializeField] LineRenderer[] edges;

        bool visible = true;
        MeshStats stats;

        public struct MeshStats
        {
            public int vertices;
            public int triangles;
            public int submeshes;
            public Vector3 sizeMeters;
        }

        public MeshStats Stats => stats;
        public bool IsVisible => visible;

        public void Configure(AssetViewerConfig viewerConfig, Transform root, TextMesh label, LineRenderer[] wireEdges)
        {
            config = viewerConfig;
            inspectedRoot = root;
            readout = label;
            edges = wireEdges;
            ApplyStyle();
        }

        public void SetInspectedRoot(Transform root)
        {
            inspectedRoot = root;
        }

        public void SetVisible(bool value)
        {
            visible = value;
            if (edges != null)
            {
                for (int i = 0; i < edges.Length; i++)
                {
                    if (edges[i] != null)
                        edges[i].enabled = visible;
                }
            }
            if (readout != null)
                readout.gameObject.SetActive(visible);
        }

        public void ToggleVisible()
        {
            SetVisible(!visible);
        }

        void LateUpdate()
        {
            if (inspectedRoot == null)
                return;
            if (!TurntableRig.TryGetCombinedBounds(inspectedRoot, out Bounds bounds))
            {
                stats = default;
                if (readout != null)
                    readout.text = "No mesh loaded";
                return;
            }

            stats.sizeMeters = bounds.size;
            CountMesh(inspectedRoot, out stats.vertices, out stats.triangles, out stats.submeshes);
            if (visible)
                DrawWireframe(bounds);
            UpdateReadout();
        }

        void DrawWireframe(Bounds bounds)
        {
            if (edges == null || edges.Length < 12)
                return;

            Vector3 min = bounds.min;
            Vector3 max = bounds.max;
            Vector3[] c = new Vector3[8];
            c[0] = new Vector3(min.x, min.y, min.z);
            c[1] = new Vector3(max.x, min.y, min.z);
            c[2] = new Vector3(max.x, min.y, max.z);
            c[3] = new Vector3(min.x, min.y, max.z);
            c[4] = new Vector3(min.x, max.y, min.z);
            c[5] = new Vector3(max.x, max.y, min.z);
            c[6] = new Vector3(max.x, max.y, max.z);
            c[7] = new Vector3(min.x, max.y, max.z);

            int[,] pairs =
            {
                { 0, 1 }, { 1, 2 }, { 2, 3 }, { 3, 0 },
                { 4, 5 }, { 5, 6 }, { 6, 7 }, { 7, 4 },
                { 0, 4 }, { 1, 5 }, { 2, 6 }, { 3, 7 }
            };

            for (int i = 0; i < 12; i++)
            {
                LineRenderer line = edges[i];
                if (line == null)
                    continue;
                line.positionCount = 2;
                line.useWorldSpace = true;
                line.SetPosition(0, c[pairs[i, 0]]);
                line.SetPosition(1, c[pairs[i, 1]]);
            }

            if (readout != null)
            {
                readout.transform.position = new Vector3(bounds.center.x, bounds.max.y + 0.06f, bounds.min.z);
                if (Camera.main != null)
                    readout.transform.rotation = Quaternion.LookRotation(readout.transform.position - Camera.main.transform.position);
            }
        }

        void UpdateReadout()
        {
            if (readout == null)
                return;

            Vector3 size = stats.sizeMeters;
            readout.text =
                "W " + FormatLength(size.x) + "\n" +
                "H " + FormatLength(size.y) + "\n" +
                "D " + FormatLength(size.z) + "\n" +
                "Tris " + stats.triangles + "   Verts " + stats.vertices + "   Submeshes " + stats.submeshes;
        }

        public static string FormatLength(float meters)
        {
            float centimeters = meters * 100f;
            return meters.ToString("0.000") + " m  (" + centimeters.ToString("0.0") + " cm)";
        }

        static void CountMesh(Transform root, out int vertices, out int triangles, out int submeshes)
        {
            vertices = 0;
            triangles = 0;
            submeshes = 0;

            MeshFilter[] filters = root.GetComponentsInChildren<MeshFilter>();
            for (int i = 0; i < filters.Length; i++)
                Accumulate(filters[i] != null ? filters[i].sharedMesh : null, ref vertices, ref triangles, ref submeshes);

            SkinnedMeshRenderer[] skins = root.GetComponentsInChildren<SkinnedMeshRenderer>();
            for (int i = 0; i < skins.Length; i++)
                Accumulate(skins[i] != null ? skins[i].sharedMesh : null, ref vertices, ref triangles, ref submeshes);
        }

        static void Accumulate(Mesh mesh, ref int vertices, ref int triangles, ref int submeshes)
        {
            if (mesh == null)
                return;
            vertices += mesh.vertexCount;
            submeshes += mesh.subMeshCount;
            for (int s = 0; s < mesh.subMeshCount; s++)
                triangles += (int)mesh.GetIndexCount(s) / 3;
        }

        void ApplyStyle()
        {
            if (edges == null)
                return;
            float width = config != null ? config.wireframeWidthMeters : 0.004f;
            Color color = config != null ? config.wireframeColor : Color.cyan;
            for (int i = 0; i < edges.Length; i++)
            {
                if (edges[i] == null)
                    continue;
                edges[i].startWidth = width;
                edges[i].endWidth = width;
                edges[i].startColor = color;
                edges[i].endColor = color;
            }
        }
    }
}
