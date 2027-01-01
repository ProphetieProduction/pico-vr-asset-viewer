using UnityEngine;

namespace Prophetie.AssetViewer
{
    /// <summary>
    /// Measures the inspected asset in world space and draws a metric bounding
    /// wireframe with an English readout of size, pivot offset and mesh complexity.
    /// </summary>
    public sealed class ScaleRulerOverlay : MonoBehaviour
    {
        [SerializeField] AssetViewerConfig config;
        [SerializeField] Transform inspectedRoot;
        [SerializeField] TextMesh readout;
        [SerializeField] LineRenderer[] edges;

        bool visible = true;
        MeshStats stats;
        // The catalog moves loaded vertices to the bounds' bottom-center.
        // This records where the original pivot lies in the inspected root.
        Vector3 originalPivot = Vector3.zero;
        LineRenderer pivotMarker;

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
            SetInspectedRoot(root, Vector3.zero);
        }

        public void SetInspectedRoot(Transform root, Vector3 pivot)
        {
            inspectedRoot = root;
            originalPivot = pivot;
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
            // Showing the wireframe restores the marker on the next LateUpdate,
            // only if a mesh is loaded.
            if (!visible && pivotMarker != null)
                pivotMarker.enabled = false;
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
                if (pivotMarker != null)
                    pivotMarker.enabled = false;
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

            DrawPivotMarker(bounds);

            if (readout != null)
            {
                readout.transform.position = new Vector3(bounds.center.x, bounds.max.y + 0.06f, bounds.min.z);
                if (Camera.main != null)
                    readout.transform.rotation = Quaternion.LookRotation(readout.transform.position - Camera.main.transform.position);
            }
        }

        void DrawPivotMarker(Bounds bounds)
        {
            if (pivotMarker == null)
            {
                LineRenderer source = null;
                for (int i = 0; i < edges.Length; i++)
                {
                    if (edges[i] != null)
                    {
                        source = edges[i];
                        break;
                    }
                }
                if (source == null)
                    return;

                GameObject marker = new GameObject("Pivot Marker");
                marker.transform.SetParent(transform, false);
                marker.layer = source.gameObject.layer;
                pivotMarker = marker.AddComponent<LineRenderer>();
                pivotMarker.sharedMaterial = source.sharedMaterial;
                pivotMarker.useWorldSpace = true;
                pivotMarker.positionCount = 8;
                pivotMarker.shadowCastingMode = source.shadowCastingMode;
                pivotMarker.startColor = Color.magenta;
                pivotMarker.endColor = Color.magenta;
                ApplyPivotMarkerWidth();
            }

            Vector3 pivot = inspectedRoot.TransformPoint(originalPivot);
            float length = Mathf.Clamp(bounds.size.magnitude * 0.05f, 0.015f, 0.06f);
            Vector3 x = inspectedRoot.right * length;
            Vector3 y = inspectedRoot.up * length;
            Vector3 z = inspectedRoot.forward * length;
            pivotMarker.SetPosition(0, pivot - x);
            pivotMarker.SetPosition(1, pivot + x);
            pivotMarker.SetPosition(2, pivot);
            pivotMarker.SetPosition(3, pivot - y);
            pivotMarker.SetPosition(4, pivot + y);
            pivotMarker.SetPosition(5, pivot);
            pivotMarker.SetPosition(6, pivot - z);
            pivotMarker.SetPosition(7, pivot + z);
            pivotMarker.enabled = visible;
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

            if (TryGetModelBounds(inspectedRoot, out Bounds modelBounds))
            {
                Vector3 bottom = new Vector3(modelBounds.center.x, modelBounds.min.y, modelBounds.center.z);
                readout.text +=
                    "\nPivot to bottom (1:1)   " + FormatOffset(bottom - originalPivot) +
                    "\nPivot to center (1:1)   " + FormatOffset(modelBounds.center - originalPivot);
            }
        }

        /// <summary>
        /// Inspected root coordinates are authored meters at 1:1. Building the
        /// bounds there keeps the pivot offset independent of user scale and rotation.
        /// </summary>
        static bool TryGetModelBounds(Transform root, out Bounds result)
        {
            result = new Bounds();
            bool any = false;
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>();
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null || !renderer.enabled || renderer is LineRenderer)
                    continue;

                MeshFilter filter = renderer is SkinnedMeshRenderer ? null : renderer.GetComponent<MeshFilter>();
                bool useMesh = filter != null && filter.sharedMesh != null;
                Bounds source = useMesh ? filter.sharedMesh.bounds : renderer.bounds;
                Vector3 min = source.min;
                Vector3 max = source.max;
                for (int corner = 0; corner < 8; corner++)
                {
                    Vector3 point = new Vector3(
                        (corner & 1) == 0 ? min.x : max.x,
                        (corner & 2) == 0 ? min.y : max.y,
                        (corner & 4) == 0 ? min.z : max.z);
                    if (useMesh)
                        point = renderer.transform.TransformPoint(point);
                    point = root.InverseTransformPoint(point);
                    if (!any)
                    {
                        result = new Bounds(point, Vector3.zero);
                        any = true;
                    }
                    else
                        result.Encapsulate(point);
                }
            }
            return any;
        }

        static string FormatOffset(Vector3 offset)
        {
            return "X " + FormatAxis(offset.x) + "   Y " + FormatAxis(offset.y) +
                "   Z " + FormatAxis(offset.z) + " m";
        }

        static string FormatAxis(float meters)
        {
            if (Mathf.Abs(meters) < 0.0005f)
                meters = 0f;
            return meters.ToString("0.000");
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
            ApplyPivotMarkerWidth();
        }

        void ApplyPivotMarkerWidth()
        {
            if (pivotMarker == null)
                return;
            float width = config != null ? config.wireframeWidthMeters : 0.004f;
            pivotMarker.startWidth = width;
            pivotMarker.endWidth = width;
        }
    }
}
