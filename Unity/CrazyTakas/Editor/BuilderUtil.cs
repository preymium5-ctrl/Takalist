using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Object = UnityEngine.Object;

namespace CrazyTakas.EditorTools
{
    /// <summary>Shared helpers for the scene builder: materials, model spawning, lights, volumes, meshes.</summary>
    public static class BuilderUtil
    {
        public const string Root = "Assets/CrazyTakas";
        public const string Gen = Root + "/Generated";
        public static readonly Dictionary<string, Material> Mats = new Dictionary<string, Material>();

        // ------------------------------------------------------------------ folders / assets
        public static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        public static T Load<T>(string path) where T : Object => AssetDatabase.LoadAssetAtPath<T>(path);

        public static void SaveAsset(Object obj, string path)
        {
            if (AssetDatabase.LoadAssetAtPath<Object>(path) != null) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(obj, path);
        }

        // ------------------------------------------------------------------ materials
        public class MatDef
        {
            public Color color = Color.white;
            public float smooth = 0.4f, metal = 0f;
            public string texSet;                 // Poly Haven id
            public string texFolder = "Textures"; // Textures | Models
            public Texture2D baseMap, normalMap, maskMap, emissiveMap;
            public bool transparent, doubleSided;
            public float alphaClip = -1f;
            public Color emission = Color.black;
            public Vector2 tiling = Vector2.one;
        }

        public static Material MakeMat(string name, MatDef d)
        {
            EnsureFolder(Gen + "/Materials");
            string path = $"{Gen}/Materials/{name}.mat";
            var shader = Shader.Find("HDRP/Lit");
            var mat = Load<Material>(path);
            if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, path); }
            else mat.shader = shader;

            if (d.texSet != null)
            {
                string dir = $"{Root}/PolyHaven/{d.texFolder}/{d.texSet}/{d.texSet}";
                d.baseMap = d.baseMap ?? Load<Texture2D>(dir + "_diff.jpg") ?? Load<Texture2D>(dir + "_diffa.png");
                d.normalMap = d.normalMap ?? Load<Texture2D>(dir + "_nor.jpg");
                d.maskMap = d.maskMap ?? Load<Texture2D>(dir + "_mask.png");
                d.emissiveMap = d.emissiveMap ?? Load<Texture2D>(dir + "_emit.jpg");
                if (d.baseMap == null) Debug.LogWarning($"[CrazyTakas] texture set '{d.texSet}' not found at {dir}");
            }

            mat.SetColor("_BaseColor", d.color);
            mat.SetFloat("_Smoothness", d.smooth);
            mat.SetFloat("_Metallic", d.metal);
            mat.SetTexture("_BaseColorMap", d.baseMap);
            mat.SetTextureScale("_BaseColorMap", d.tiling);
            mat.SetTexture("_NormalMap", d.normalMap);
            mat.SetFloat("_NormalScale", 1f);
            mat.SetTexture("_MaskMap", d.maskMap);
            if (d.maskMap != null)
            {
                mat.SetFloat("_SmoothnessRemapMin", 0f);
                mat.SetFloat("_SmoothnessRemapMax", Mathf.Max(0.5f, d.smooth + 0.3f));
                mat.SetFloat("_MetallicRemapMin", 0f);
                mat.SetFloat("_MetallicRemapMax", Mathf.Max(d.metal, 1f));
                mat.SetFloat("_AORemapMin", 0f);
                mat.SetFloat("_AORemapMax", 1f);
            }
            mat.SetFloat("_UseEmissiveIntensity", 0f);
            if (d.emissiveMap != null) mat.SetTexture("_EmissiveColorMap", d.emissiveMap);
            mat.SetColor("_EmissiveColor", d.emission);

            mat.SetFloat("_SurfaceType", d.transparent ? 1f : 0f);
            mat.SetFloat("_BlendMode", 0f);
            mat.SetFloat("_AlphaCutoffEnable", d.alphaClip >= 0f ? 1f : 0f);
            mat.SetFloat("_AlphaCutoff", Mathf.Max(0f, d.alphaClip));
            mat.SetFloat("_DoubleSidedEnable", d.doubleSided ? 1f : 0f);
            mat.enableInstancing = true;

            ResetKeywords(mat);
            EditorUtility.SetDirty(mat);
            Mats[name] = mat;
            return mat;
        }

        /// <summary>HDRP needs its keywords/render states recomputed after script edits.</summary>
        public static void ResetKeywords(Material mat)
        {
            try
            {
                var t = FindType("UnityEditor.Rendering.HighDefinition.HDShaderUtils");
                var m = t?.GetMethod("ResetMaterialKeywords", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(Material) }, null);
                if (m != null) { m.Invoke(null, new object[] { mat }); return; }
            }
            catch (Exception e) { Debug.LogWarning("[CrazyTakas] ResetMaterialKeywords failed: " + e.Message); }
            // fallback: the obvious keywords
            SetKw(mat, "_NORMALMAP", mat.GetTexture("_NormalMap") != null);
            SetKw(mat, "_MASKMAP", mat.GetTexture("_MaskMap") != null);
            SetKw(mat, "_EMISSIVE_COLOR_MAP", mat.GetTexture("_EmissiveColorMap") != null);
            SetKw(mat, "_SURFACE_TYPE_TRANSPARENT", mat.GetFloat("_SurfaceType") > 0.5f);
            SetKw(mat, "_ALPHATEST_ON", mat.GetFloat("_AlphaCutoffEnable") > 0.5f);
            SetKw(mat, "_DOUBLESIDED_ON", mat.GetFloat("_DoubleSidedEnable") > 0.5f);
            if (mat.GetFloat("_SurfaceType") > 0.5f) mat.renderQueue = (int)RenderQueue.Transparent;
        }

        static void SetKw(Material m, string k, bool on) { if (on) m.EnableKeyword(k); else m.DisableKeyword(k); }

        public static Type FindType(string fullName)
        {
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            {
                var t = a.GetType(fullName, false);
                if (t != null) return t;
            }
            return null;
        }

        public static string CleanMatName(string n)
        {
            if (string.IsNullOrEmpty(n)) return "";
            n = n.Replace(" (Instance)", "");
            int dot = n.LastIndexOf('.');
            if (dot > 0 && int.TryParse(n.Substring(dot + 1), out _)) n = n.Substring(0, dot);
            return n;
        }

        public static void ApplyMaterials(GameObject go, Material fallback)
        {
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                var sm = r.sharedMaterials;
                for (int i = 0; i < sm.Length; i++)
                {
                    string n = CleanMatName(sm[i] ? sm[i].name : "");
                    if (Mats.TryGetValue(n, out var m)) sm[i] = m;
                    else if (fallback != null) sm[i] = fallback;
                }
                r.sharedMaterials = sm;
            }
        }

        // ------------------------------------------------------------------ model spawning
        public static GameObject Spawn(string assetPath, Transform parent, Vector3 pos, float yaw, float size,
            bool byHeight = true, Material fallback = null, string name = null, bool place = true)
        {
            var prefab = Load<GameObject>(assetPath);
            GameObject go;
            if (prefab == null)
            {
                Debug.LogWarning("[CrazyTakas] missing model " + assetPath + " - using a placeholder box");
                go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.DestroyImmediate(go.GetComponent<Collider>());
                go.transform.SetParent(parent, false);
                go.GetComponent<Renderer>().sharedMaterial = fallback;
            }
            else
            {
                go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
                ApplyMaterials(go, fallback);
            }
            if (name != null) go.name = name;
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(0, yaw, 0);
            if (place) Fit(go, pos, size, byHeight);
            return go;
        }

        /// <summary>Scales the object so its height (or largest side) is `size` metres, standing on `pos`.</summary>
        public static void Fit(GameObject go, Vector3 pos, float size, bool byHeight)
        {
            if (!WorldBounds(go, out var b)) return;
            if (size > 0f)
            {
                float cur = byHeight ? b.size.y : Mathf.Max(b.size.x, b.size.y, b.size.z);
                if (cur > 1e-4f) go.transform.localScale *= size / cur;
                WorldBounds(go, out b);
            }
            go.transform.position += new Vector3(pos.x - b.center.x, pos.y - b.min.y, pos.z - b.center.z);
        }

        public static bool WorldBounds(GameObject go, out Bounds b)
        {
            b = default;
            bool has = false;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer) continue;
                if (!has) { b = r.bounds; has = true; } else b.Encapsulate(r.bounds);
            }
            return has;
        }

        public static Bounds LocalBounds(Transform root)
        {
            bool has = false;
            Bounds b = new Bounds(Vector3.zero, Vector3.one * 0.2f);
            Matrix4x4 w2l = root.worldToLocalMatrix;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                Bounds lb;
                Matrix4x4 m;
                var mf = r.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null) { lb = mf.sharedMesh.bounds; m = w2l * r.transform.localToWorldMatrix; }
                else { lb = r.bounds; m = w2l; }
                for (int i = 0; i < 8; i++)
                {
                    var c = lb.center + Vector3.Scale(lb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var p = m.MultiplyPoint3x4(c);
                    if (!has) { b = new Bounds(p, Vector3.zero); has = true; } else b.Encapsulate(p);
                }
            }
            return b;
        }

        public static BoxCollider AddBox(GameObject go, bool trigger = false, float grow = 0f)
        {
            var b = LocalBounds(go.transform);
            var bc = go.AddComponent<BoxCollider>();
            bc.center = b.center;
            Vector3 s = go.transform.lossyScale;
            Vector3 g = new Vector3(grow / Mathf.Max(1e-4f, s.x), grow / Mathf.Max(1e-4f, s.y), grow / Mathf.Max(1e-4f, s.z));
            bc.size = b.size + g;
            bc.isTrigger = trigger;
            return bc;
        }

        public static void AddMeshColliders(GameObject go)
        {
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null || mf.GetComponent<Collider>() != null) continue;
                var mc = mf.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = mf.sharedMesh;
            }
        }

        public static GameObject Empty(string name, Transform parent, Vector3 pos, Quaternion? rot = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = rot ?? Quaternion.identity;
            return go;
        }

        public static GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale, Material mat,
            Quaternion? rot = null, bool keepCollider = false)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = rot ?? Quaternion.identity;
            Vector3 ps = parent ? parent.lossyScale : Vector3.one; // world-size scale even under scaled parents
            go.transform.localScale = new Vector3(scale.x / Mathf.Max(1e-5f, ps.x), scale.y / Mathf.Max(1e-5f, ps.y), scale.z / Mathf.Max(1e-5f, ps.z));
            if (!keepCollider) Object.DestroyImmediate(go.GetComponent<Collider>());
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        // ------------------------------------------------------------------ lights
        public static Light MakeLight(string name, Transform parent, LightType type, Vector3 pos, Quaternion rot,
            Color color, float intensity, float range, float spotAngle = 60f, bool shadows = false)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos, rot);
            var l = go.AddComponent<Light>();
            l.type = type;
            if (go.GetComponent<HDAdditionalLightData>() == null) go.AddComponent<HDAdditionalLightData>();
            l.color = color;
            l.range = range;
            if (type == LightType.Spot) { l.spotAngle = spotAngle; l.innerSpotAngle = spotAngle * 0.55f; }
            SetLightUnit(l, type == LightType.Directional ? "Lux" : "Lumen");
            l.intensity = intensity;
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            return l;
        }

        /// <summary>Unity 6 stores the unit on the Light; older HDRP versions on HDAdditionalLightData.</summary>
        static void SetLightUnit(Light l, string unit)
        {
            try
            {
                var p = typeof(Light).GetProperty("lightUnit", BindingFlags.Public | BindingFlags.Instance);
                if (p != null && p.CanWrite) { p.SetValue(l, Enum.Parse(p.PropertyType, unit)); return; }
                var hd = l.GetComponent<HDAdditionalLightData>();
                var hp = hd ? hd.GetType().GetProperty("lightUnit", BindingFlags.Public | BindingFlags.Instance) : null;
                if (hp != null && hp.CanWrite) hp.SetValue(hd, Enum.Parse(hp.PropertyType, unit));
            }
            catch (Exception e) { Debug.LogWarning("[CrazyTakas] could not set light unit: " + e.Message); }
        }

        // ------------------------------------------------------------------ volumes (reflection keeps this robust across HDRP versions)
        public static VolumeProfile MakeProfile(string name)
        {
            EnsureFolder(Gen);
            string path = $"{Gen}/{name}.asset";
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            SaveAsset(profile, path);
            return profile;
        }

        public static void Comp(VolumeProfile p, string typeName, params (string field, object value)[] sets)
        {
            var t = FindType("UnityEngine.Rendering.HighDefinition." + typeName);
            if (t == null) { Debug.LogWarning("[CrazyTakas] volume component not found: " + typeName); return; }
            VolumeComponent c = null;
            foreach (var x in p.components) if (x.GetType() == t) c = x;
            if (c == null)
            {
                c = p.Add(t, false);
                c.name = typeName;
                c.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
                AssetDatabase.AddObjectToAsset(c, p);
            }
            c.active = true;
            foreach (var (f, v) in sets)
            {
                var fi = t.GetField(f, BindingFlags.Public | BindingFlags.Instance);
                if (fi == null) { Debug.LogWarning($"[CrazyTakas] {typeName}.{f} not found"); continue; }
                if (!(fi.GetValue(c) is VolumeParameter param)) continue;
                Type vt = param.GetType();
                while (vt != null && !(vt.IsGenericType && vt.GetGenericTypeDefinition() == typeof(VolumeParameter<>))) vt = vt.BaseType;
                if (vt == null) continue;
                Type valType = vt.GetGenericArguments()[0];
                object val = v;
                try
                {
                    if (valType.IsEnum && v is string s) val = Enum.Parse(valType, s);
                    else if (valType.IsEnum && v is int i) val = Enum.ToObject(valType, i);
                    else if (valType == typeof(float) && v is int ii) val = (float)ii;
                    else if (valType == typeof(int) && v is float ff) val = (int)ff;
                    param.overrideState = true;
                    vt.GetProperty("value").SetValue(param, val);
                }
                catch (Exception e) { Debug.LogWarning($"[CrazyTakas] {typeName}.{f}: {e.Message}"); }
            }
            EditorUtility.SetDirty(c);
            EditorUtility.SetDirty(p);
        }

        // ------------------------------------------------------------------ mesh building (world-space UVs, so textures tile at real size)
        public class MB
        {
            public readonly List<Vector3> v = new List<Vector3>();
            public readonly List<Vector3> n = new List<Vector3>();
            public readonly List<Vector2> uv = new List<Vector2>();
            public readonly List<int> t = new List<int>();
            public float uvScale;
            public MB(float metresPerTile) { uvScale = 1f / metresPerTile; }

            void Face(Vector3 c, Vector3 normal, Vector3 up, float hu, float hv)
            {
                Vector3 u = Vector3.Cross(normal, up);
                int i = v.Count;
                Vector3[] p = { c - u * hu - up * hv, c - u * hu + up * hv, c + u * hu + up * hv, c + u * hu - up * hv };
                foreach (var q in p)
                {
                    v.Add(q);
                    n.Add(normal);
                    uv.Add(new Vector2(Vector3.Dot(q, u), Vector3.Dot(q, up)) * uvScale);
                }
                t.Add(i); t.Add(i + 1); t.Add(i + 2);
                t.Add(i); t.Add(i + 2); t.Add(i + 3);
            }

            /// <summary>Axis-aligned box from min/max corners.</summary>
            public void Box(Vector3 min, Vector3 max, bool top = true, bool bottom = true)
            {
                Vector3 c = (min + max) * 0.5f, h = (max - min) * 0.5f;
                if (h.x <= 0.0005f || h.y <= 0.0005f || h.z <= 0.0005f) return;
                Face(c + new Vector3(h.x, 0, 0), Vector3.right, Vector3.up, h.z, h.y);
                Face(c - new Vector3(h.x, 0, 0), Vector3.left, Vector3.up, h.z, h.y);
                Face(c + new Vector3(0, 0, h.z), Vector3.forward, Vector3.up, h.x, h.y);
                Face(c - new Vector3(0, 0, h.z), Vector3.back, Vector3.up, h.x, h.y);
                if (top) Face(c + new Vector3(0, h.y, 0), Vector3.up, Vector3.forward, h.x, h.z);
                if (bottom) Face(c - new Vector3(0, h.y, 0), Vector3.down, Vector3.forward, h.x, h.z);
            }

            /// <summary>Single upward-facing quad strip piece (for roads).</summary>
            public void QuadUp(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                int i = v.Count;
                foreach (var q in new[] { a, b, c, d })
                {
                    v.Add(q);
                    n.Add(Vector3.up);
                    uv.Add(new Vector2(q.x, q.z) * uvScale);
                }
                // a->b->c->d must be clockwise seen from above
                t.Add(i); t.Add(i + 1); t.Add(i + 2);
                t.Add(i); t.Add(i + 2); t.Add(i + 3);
            }

            public Mesh ToMesh(string name)
            {
                var m = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                m.SetVertices(v);
                m.SetNormals(n);
                m.SetUVs(0, uv);
                m.SetTriangles(t, 0);
                m.RecalculateBounds();
                m.RecalculateTangents();
                return m;
            }
        }

        /// <summary>Saves the mesh as an asset and creates a static object (with MeshCollider) for it.</summary>
        public static GameObject MeshObject(string name, Transform parent, MB mb, Material mat, string sceneTag, bool collider = true)
        {
            if (mb.v.Count == 0) return null;
            EnsureFolder(Gen + "/Meshes");
            var mesh = mb.ToMesh(name);
            SaveAsset(mesh, $"{Gen}/Meshes/{sceneTag}_{name}.asset");
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            if (collider) go.AddComponent<MeshCollider>().sharedMesh = mesh;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
            return go;
        }
    }
}
