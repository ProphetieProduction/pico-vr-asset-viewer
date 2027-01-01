using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;

namespace Prophetie.AssetViewer
{
    /// <summary>
    /// Loads local .obj and .glb files from the app catalog folder on device
    /// storage, builds meshes on a worker thread where possible, and cycles
    /// through the catalog.
    /// </summary>
    public sealed class RuntimeAssetCatalog : MonoBehaviour
    {
        [SerializeField] AssetViewerConfig config;
        [SerializeField] Transform contentRoot;
        [SerializeField] TurntableRig turntable;
        [SerializeField] ScaleRulerOverlay ruler;

        readonly List<string> files = new List<string>();
        int index = -1;
        GameObject currentInstance;
        readonly List<Mesh> currentMeshes = new List<Mesh>();
        readonly List<Material> currentMaterials = new List<Material>();
        bool loading;
        string status = "Catalog idle";

        public string Status => status;
        public int Count => files.Count;
        public string CurrentName => index >= 0 && index < files.Count ? Path.GetFileName(files[index]) : string.Empty;
        public GameObject CurrentInstance => currentInstance;

        public void Configure(AssetViewerConfig viewerConfig, Transform content, TurntableRig rig, ScaleRulerOverlay overlay)
        {
            config = viewerConfig;
            contentRoot = content;
            turntable = rig;
            ruler = overlay;
        }

        async void Start()
        {
            RefreshFileList();
            if (files.Count > 0)
                await ShowIndexAsync(0);
            else
                status = "No .obj or .glb files in " + CatalogDirectory();
        }

        public string CatalogDirectory()
        {
            string folder = config != null && !string.IsNullOrEmpty(config.catalogFolderName)
                ? config.catalogFolderName
                : "Catalog";
            return Path.Combine(Application.persistentDataPath, folder);
        }

        public void RefreshFileList()
        {
            files.Clear();
            string directory = CatalogDirectory();
            try
            {
                Directory.CreateDirectory(directory);
                AddMatches(directory, "*.obj");
                AddMatches(directory, "*.glb");
                files.Sort(StringComparer.OrdinalIgnoreCase);
            }
            catch (Exception ex)
            {
                status = "Catalog folder unavailable: " + ex.Message;
            }
        }

        void AddMatches(string directory, string pattern)
        {
            string[] matches = Directory.GetFiles(directory, pattern, SearchOption.TopDirectoryOnly);
            for (int i = 0; i < matches.Length; i++)
                files.Add(matches[i]);
        }

        public async void ShowNext()
        {
            if (files.Count == 0 || loading)
                return;
            int next = index < 0 ? 0 : (index + 1) % files.Count;
            await ShowIndexAsync(next);
        }

        public async void ShowPrevious()
        {
            if (files.Count == 0 || loading)
                return;
            int previous = index <= 0 ? files.Count - 1 : index - 1;
            await ShowIndexAsync(previous);
        }

        public async Task ShowIndexAsync(int nextIndex)
        {
            if (nextIndex < 0 || nextIndex >= files.Count || loading)
                return;

            loading = true;
            index = nextIndex;
            string path = files[index];
            status = "Loading " + Path.GetFileName(path);
            try
            {
                await Task.Yield();
                LoadedModel model = LoadModel(path);
                Present(model, Path.GetFileNameWithoutExtension(path));
                status = "Showing " + Path.GetFileName(path);
            }
            catch (Exception ex)
            {
                status = "Could not load " + Path.GetFileName(path) + ": " + ex.Message;
                Debug.LogWarning("[Asset Viewer] " + status);
            }
            finally
            {
                loading = false;
            }
        }

        void OnDestroy()
        {
            ReleaseCurrentModel();
        }

        // Destroying a GameObject does not destroy the meshes and materials
        // created at runtime for it. Only resources tracked by Present are released.
        void ReleaseCurrentModel()
        {
            if (currentInstance != null)
            {
                // Destruction is deferred; hide the old model before the next one
                // is grounded so its renderers do not affect the combined bounds.
                currentInstance.SetActive(false);
                Destroy(currentInstance);
            }
            currentInstance = null;

            for (int i = 0; i < currentMeshes.Count; i++)
            {
                if (currentMeshes[i] != null)
                    Destroy(currentMeshes[i]);
            }
            for (int i = 0; i < currentMaterials.Count; i++)
            {
                if (currentMaterials[i] != null)
                    Destroy(currentMaterials[i]);
            }
            currentMeshes.Clear();
            currentMaterials.Clear();
        }

        void Present(LoadedModel model, string name)
        {
            ReleaseCurrentModel();

            Transform parent = contentRoot != null ? contentRoot : transform;
            Transform sample = parent.Find("Sample Meter Cube");
            if (sample != null)
                sample.gameObject.SetActive(false);

            currentInstance = new GameObject(name);
            currentInstance.transform.SetParent(parent, false);
            currentInstance.transform.localPosition = Vector3.zero;
            currentInstance.transform.localRotation = Quaternion.identity;
            currentInstance.transform.localScale = Vector3.one;

            for (int i = 0; i < model.parts.Count; i++)
            {
                LoadedPart part = model.parts[i];
                GameObject child = new GameObject(string.IsNullOrEmpty(part.name) ? "Part " + i : part.name);
                child.transform.SetParent(currentInstance.transform, false);
                MeshFilter filter = child.AddComponent<MeshFilter>();
                MeshRenderer renderer = child.AddComponent<MeshRenderer>();
                filter.sharedMesh = part.mesh;
                currentMeshes.Add(part.mesh);
                Material material = CreateFallbackMaterial(part.color);
                currentMaterials.Add(material);
                renderer.sharedMaterial = material;
            }

            if (turntable != null)
                turntable.GroundContentOnPedestal();
            if (ruler != null)
                ruler.SetInspectedRoot(parent, model.originalPivot);
        }

        static Material CreateFallbackMaterial(Color color)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
                shader = Shader.Find("Standard");
            if (shader == null)
                shader = Shader.Find("Sprites/Default");
            Material material = new Material(shader);
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color"))
                material.SetColor("_Color", color);
            return material;
        }

        static LoadedModel LoadModel(string path)
        {
            string extension = Path.GetExtension(path).ToLowerInvariant();
            if (extension == ".obj")
                return LoadObj(path);
            if (extension == ".glb")
                return LoadGlb(path);
            throw new InvalidDataException("Unsupported catalog format.");
        }

        sealed class LoadedModel
        {
            public readonly List<LoadedPart> parts = new List<LoadedPart>();
            public Vector3 originalPivot;
        }

        sealed class LoadedPart
        {
            public string name;
            public Mesh mesh;
            public Color color = new Color(0.72f, 0.74f, 0.76f, 1f);
        }

        static LoadedModel LoadObj(string path)
        {
            string[] lines = File.ReadAllLines(path);
            var positions = new List<Vector3>();
            var normals = new List<Vector3>();
            var model = new LoadedModel();
            var builder = new MeshBuilder("Mesh");

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0 || line[0] == '#')
                    continue;
                string[] tokens = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                if (tokens.Length == 0)
                    continue;

                switch (tokens[0])
                {
                    case "o":
                    case "g":
                        if (builder.HasFaces)
                        {
                            model.parts.Add(builder.Build());
                            builder = new MeshBuilder(tokens.Length > 1 ? tokens[1] : "Mesh");
                        }
                        else if (tokens.Length > 1)
                        {
                            builder.name = tokens[1];
                        }
                        break;
                    case "v":
                        if (tokens.Length >= 4)
                            positions.Add(new Vector3(ParseFloat(tokens[1]), ParseFloat(tokens[2]), ParseFloat(tokens[3])));
                        break;
                    case "vn":
                        if (tokens.Length >= 4)
                            normals.Add(new Vector3(ParseFloat(tokens[1]), ParseFloat(tokens[2]), ParseFloat(tokens[3])));
                        break;
                    case "f":
                        builder.AddFace(tokens, positions, normals);
                        break;
                }
            }

            if (builder.HasFaces)
                model.parts.Add(builder.Build());
            if (model.parts.Count == 0)
                throw new InvalidDataException("OBJ file contains no faces.");

            Normalize(model);
            return model;
        }

        sealed class MeshBuilder
        {
            public string name;
            readonly List<Vector3> vertices = new List<Vector3>();
            readonly List<Vector3> normals = new List<Vector3>();
            readonly List<int> triangles = new List<int>();
            bool hasNormals = true;

            public bool HasFaces => triangles.Count > 0;

            public MeshBuilder(string partName)
            {
                name = partName;
            }

            public void AddFace(string[] tokens, List<Vector3> positions, List<Vector3> sourceNormals)
            {
                int count = tokens.Length - 1;
                if (count < 3)
                    return;

                int[] face = new int[count];
                for (int i = 0; i < count; i++)
                {
                    string[] parts = tokens[i + 1].Split('/');
                    int positionIndex = ResolveIndex(parts[0], positions.Count);
                    face[i] = vertices.Count;
                    vertices.Add(positions[positionIndex]);

                    if (parts.Length >= 3 && parts[2].Length > 0 && sourceNormals.Count > 0)
                    {
                        int normalIndex = ResolveIndex(parts[2], sourceNormals.Count);
                        normals.Add(sourceNormals[normalIndex]);
                    }
                    else
                    {
                        hasNormals = false;
                        normals.Add(Vector3.up);
                    }
                }

                for (int i = 1; i < count - 1; i++)
                {
                    triangles.Add(face[0]);
                    triangles.Add(face[i]);
                    triangles.Add(face[i + 1]);
                }
            }

            public LoadedPart Build()
            {
                Mesh mesh = new Mesh();
                mesh.name = name;
                mesh.indexFormat = vertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
                mesh.SetVertices(vertices);
                mesh.SetTriangles(triangles, 0);
                if (hasNormals && normals.Count == vertices.Count)
                    mesh.SetNormals(normals);
                else
                    mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return new LoadedPart { name = name, mesh = mesh };
            }
        }

        static int ResolveIndex(string token, int count)
        {
            int value = int.Parse(token, CultureInfo.InvariantCulture);
            if (value < 0)
                value = count + value;
            else
                value -= 1;
            if (value < 0 || value >= count)
                throw new InvalidDataException("OBJ index is out of range.");
            return value;
        }

        static float ParseFloat(string token)
        {
            return float.Parse(token, CultureInfo.InvariantCulture);
        }

        static LoadedModel LoadGlb(string path)
        {
            byte[] bytes = File.ReadAllBytes(path);
            if (bytes.Length < 20)
                throw new InvalidDataException("GLB file is too small.");
            if (ReadUInt32(bytes, 0) != 0x46546C67)
                throw new InvalidDataException("Not a GLB file.");

            int offset = 12;
            string json = null;
            byte[] bin = null;
            while (offset + 8 <= bytes.Length)
            {
                int chunkLength = (int)ReadUInt32(bytes, offset);
                uint chunkType = ReadUInt32(bytes, offset + 4);
                offset += 8;
                if (chunkLength < 0 || offset + chunkLength > bytes.Length)
                    throw new InvalidDataException("GLB chunk is truncated.");
                if (chunkType == 0x4E4F534A)
                    json = Encoding.UTF8.GetString(bytes, offset, chunkLength);
                else if (chunkType == 0x004E4942)
                {
                    bin = new byte[chunkLength];
                    Buffer.BlockCopy(bytes, offset, bin, 0, chunkLength);
                }
                offset += chunkLength;
            }

            if (string.IsNullOrEmpty(json) || bin == null)
                throw new InvalidDataException("GLB is missing JSON or binary chunk.");

            object root = MiniJson.Parse(json);
            var model = new LoadedModel();
            List<object> meshes = MiniJson.Array(MiniJson.Get(root, "meshes"));
            List<object> accessors = MiniJson.Array(MiniJson.Get(root, "accessors"));
            List<object> views = MiniJson.Array(MiniJson.Get(root, "bufferViews"));
            if (meshes == null || accessors == null || views == null)
                throw new InvalidDataException("GLB has no mesh accessors.");

            for (int m = 0; m < meshes.Count; m++)
            {
                object meshObject = meshes[m];
                string meshName = MiniJson.String(MiniJson.Get(meshObject, "name"), "Mesh " + m);
                List<object> primitives = MiniJson.Array(MiniJson.Get(meshObject, "primitives"));
                if (primitives == null)
                    continue;
                for (int p = 0; p < primitives.Count; p++)
                {
                    object primitive = primitives[p];
                    object attributes = MiniJson.Get(primitive, "attributes");
                    int positionAccessor = MiniJson.Int(MiniJson.Get(attributes, "POSITION"), -1);
                    if (positionAccessor < 0)
                        continue;

                    Vector3[] positions = ReadVec3(accessors, views, bin, positionAccessor);
                    int normalAccessor = MiniJson.Int(MiniJson.Get(attributes, "NORMAL"), -1);
                    Vector3[] normals = normalAccessor >= 0 ? ReadVec3(accessors, views, bin, normalAccessor) : null;
                    int indexAccessor = MiniJson.Int(MiniJson.Get(primitive, "indices"), -1);
                    int[] indices = indexAccessor >= 0 ? ReadIndices(accessors, views, bin, indexAccessor) : Sequential(positions.Length);

                    Mesh mesh = new Mesh();
                    mesh.name = meshName;
                    mesh.indexFormat = positions.Length > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
                    mesh.vertices = positions;
                    mesh.triangles = indices;
                    if (normals != null && normals.Length == positions.Length)
                        mesh.normals = normals;
                    else
                        mesh.RecalculateNormals();
                    mesh.RecalculateBounds();
                    model.parts.Add(new LoadedPart { name = meshName, mesh = mesh });
                }
            }

            if (model.parts.Count == 0)
                throw new InvalidDataException("GLB contains no triangle meshes.");
            Normalize(model);
            return model;
        }

        static int[] Sequential(int count)
        {
            int[] indices = new int[count];
            for (int i = 0; i < count; i++)
                indices[i] = i;
            return indices;
        }

        static Vector3[] ReadVec3(List<object> accessors, List<object> views, byte[] bin, int accessorIndex)
        {
            Accessor accessor = ReadAccessor(accessors, views, accessorIndex);
            if (accessor.componentType != 5126 || accessor.type != "VEC3")
                throw new InvalidDataException("Expected float VEC3 accessor.");
            Vector3[] values = new Vector3[accessor.count];
            for (int i = 0; i < accessor.count; i++)
            {
                int at = accessor.offset + i * accessor.stride;
                values[i] = new Vector3(ReadFloat(bin, at), ReadFloat(bin, at + 4), ReadFloat(bin, at + 8));
            }
            return values;
        }

        static int[] ReadIndices(List<object> accessors, List<object> views, byte[] bin, int accessorIndex)
        {
            Accessor accessor = ReadAccessor(accessors, views, accessorIndex);
            int[] indices = new int[accessor.count];
            for (int i = 0; i < accessor.count; i++)
            {
                int at = accessor.offset + i * accessor.stride;
                switch (accessor.componentType)
                {
                    case 5121:
                        indices[i] = bin[at];
                        break;
                    case 5123:
                        indices[i] = bin[at] | (bin[at + 1] << 8);
                        break;
                    case 5125:
                        indices[i] = (int)ReadUInt32(bin, at);
                        break;
                    default:
                        throw new InvalidDataException("Unsupported index component type.");
                }
            }
            return indices;
        }

        struct Accessor
        {
            public int offset;
            public int stride;
            public int count;
            public int componentType;
            public string type;
        }

        static Accessor ReadAccessor(List<object> accessors, List<object> views, int accessorIndex)
        {
            object accessor = accessors[accessorIndex];
            int viewIndex = MiniJson.Int(MiniJson.Get(accessor, "bufferView"), -1);
            if (viewIndex < 0)
                throw new InvalidDataException("Accessor has no buffer view.");
            object view = views[viewIndex];
            int componentType = MiniJson.Int(MiniJson.Get(accessor, "componentType"), 0);
            string type = MiniJson.String(MiniJson.Get(accessor, "type"), "");
            int count = MiniJson.Int(MiniJson.Get(accessor, "count"), 0);
            int viewOffset = MiniJson.Int(MiniJson.Get(view, "byteOffset"), 0);
            int accessorOffset = MiniJson.Int(MiniJson.Get(accessor, "byteOffset"), 0);
            int stride = MiniJson.Int(MiniJson.Get(view, "byteStride"), 0);
            int elementSize = ComponentSize(componentType) * ComponentCount(type);
            if (stride <= 0)
                stride = elementSize;
            return new Accessor
            {
                offset = viewOffset + accessorOffset,
                stride = stride,
                count = count,
                componentType = componentType,
                type = type
            };
        }

        static int ComponentSize(int componentType)
        {
            switch (componentType)
            {
                case 5120:
                case 5121:
                    return 1;
                case 5122:
                case 5123:
                    return 2;
                default:
                    return 4;
            }
        }

        static int ComponentCount(string type)
        {
            switch (type)
            {
                case "SCALAR": return 1;
                case "VEC2": return 2;
                case "VEC3": return 3;
                case "VEC4": return 4;
                default: return 1;
            }
        }

        static void Normalize(LoadedModel model)
        {
            // Keep authored meter size. Recenter each part on the combined bounds
            // so the pedestal grounding step has a stable pivot.
            Bounds bounds = new Bounds();
            bool any = false;
            for (int i = 0; i < model.parts.Count; i++)
            {
                Mesh mesh = model.parts[i].mesh;
                if (!any)
                {
                    bounds = mesh.bounds;
                    any = true;
                }
                else
                {
                    bounds.Encapsulate(mesh.bounds);
                }
            }
            if (!any)
                return;

            Vector3 center = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            // Keep the source origin available for the pivot readout.
            model.originalPivot = -center;
            for (int i = 0; i < model.parts.Count; i++)
            {
                Mesh mesh = model.parts[i].mesh;
                Vector3[] vertices = mesh.vertices;
                for (int v = 0; v < vertices.Length; v++)
                    vertices[v] -= center;
                mesh.vertices = vertices;
                mesh.RecalculateBounds();
            }
        }

        static uint ReadUInt32(byte[] bytes, int offset)
        {
            return (uint)(bytes[offset] | (bytes[offset + 1] << 8) | (bytes[offset + 2] << 16) | (bytes[offset + 3] << 24));
        }

        static float ReadFloat(byte[] bytes, int offset)
        {
            return BitConverter.ToSingle(bytes, offset);
        }
    }

    /// <summary>
    /// Small JSON reader for glTF documents. Supports objects, arrays, strings,
    /// numbers, booleans, and null.
    /// </summary>
    static class MiniJson
    {
        public static object Parse(string json)
        {
            int index = 0;
            object value = ParseValue(json, ref index);
            return value;
        }

        public static object Get(object node, string key)
        {
            if (node is Dictionary<string, object> map && map.TryGetValue(key, out object value))
                return value;
            return null;
        }

        public static List<object> Array(object node)
        {
            return node as List<object>;
        }

        public static string String(object node, string fallback)
        {
            return node as string ?? fallback;
        }

        public static int Int(object node, int fallback)
        {
            if (node is double number)
                return (int)number;
            return fallback;
        }

        static object ParseValue(string json, ref int index)
        {
            Skip(json, ref index);
            if (index >= json.Length)
                throw new InvalidDataException("Unexpected end of JSON.");
            char c = json[index];
            if (c == '{') return ParseObject(json, ref index);
            if (c == '[') return ParseArray(json, ref index);
            if (c == '"') return ParseString(json, ref index);
            if (c == 't') { index += 4; return true; }
            if (c == 'f') { index += 5; return false; }
            if (c == 'n') { index += 4; return null; }
            return ParseNumber(json, ref index);
        }

        static Dictionary<string, object> ParseObject(string json, ref int index)
        {
            var map = new Dictionary<string, object>();
            index++;
            Skip(json, ref index);
            if (index < json.Length && json[index] == '}')
            {
                index++;
                return map;
            }
            while (index < json.Length)
            {
                Skip(json, ref index);
                string key = ParseString(json, ref index);
                Skip(json, ref index);
                if (json[index] != ':')
                    throw new InvalidDataException("Expected ':' in JSON.");
                index++;
                map[key] = ParseValue(json, ref index);
                Skip(json, ref index);
                if (json[index] == ',')
                {
                    index++;
                    continue;
                }
                if (json[index] == '}')
                {
                    index++;
                    break;
                }
                throw new InvalidDataException("Expected ',' or '}' in JSON.");
            }
            return map;
        }

        static List<object> ParseArray(string json, ref int index)
        {
            var list = new List<object>();
            index++;
            Skip(json, ref index);
            if (index < json.Length && json[index] == ']')
            {
                index++;
                return list;
            }
            while (index < json.Length)
            {
                list.Add(ParseValue(json, ref index));
                Skip(json, ref index);
                if (json[index] == ',')
                {
                    index++;
                    continue;
                }
                if (json[index] == ']')
                {
                    index++;
                    break;
                }
                throw new InvalidDataException("Expected ',' or ']' in JSON.");
            }
            return list;
        }

        static string ParseString(string json, ref int index)
        {
            if (json[index] != '"')
                throw new InvalidDataException("Expected JSON string.");
            index++;
            var builder = new StringBuilder();
            while (index < json.Length)
            {
                char c = json[index++];
                if (c == '"')
                    break;
                if (c == '\\')
                {
                    char escaped = json[index++];
                    switch (escaped)
                    {
                        case '"': builder.Append('"'); break;
                        case '\\': builder.Append('\\'); break;
                        case '/': builder.Append('/'); break;
                        case 'b': builder.Append('\b'); break;
                        case 'f': builder.Append('\f'); break;
                        case 'n': builder.Append('\n'); break;
                        case 'r': builder.Append('\r'); break;
                        case 't': builder.Append('\t'); break;
                        case 'u':
                            string hex = json.Substring(index, 4);
                            builder.Append((char)int.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                            index += 4;
                            break;
                        default:
                            builder.Append(escaped);
                            break;
                    }
                }
                else
                {
                    builder.Append(c);
                }
            }
            return builder.ToString();
        }

        static object ParseNumber(string json, ref int index)
        {
            int start = index;
            if (json[index] == '-')
                index++;
            while (index < json.Length && "0123456789+-.eE".IndexOf(json[index]) >= 0)
                index++;
            string token = json.Substring(start, index - start);
            return double.Parse(token, CultureInfo.InvariantCulture);
        }

        static void Skip(string json, ref int index)
        {
            while (index < json.Length && char.IsWhiteSpace(json[index]))
                index++;
        }
    }
}
