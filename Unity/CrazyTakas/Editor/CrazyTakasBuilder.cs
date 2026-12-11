using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using static CrazyTakas.EditorTools.BuilderUtil;

namespace CrazyTakas.EditorTools
{
    /// <summary>
    /// Menu "Crazy Takas / Build Game": sets up importers, creates HDRP materials and builds
    /// the Intro (snowy woods drive) and Mansion (gameplay) scenes, then adds them to Build Settings.
    /// </summary>
    public static partial class CrazyTakasBuilder
    {
        public const string IntroPath = Root + "/Scenes/Intro.unity";
        public const string MansionPath = Root + "/Scenes/Mansion.unity";
        const string M = Root + "/Models/";
        const string PH = Root + "/PolyHaven/Models/";

        [MenuItem("Crazy Takas/Build Game (materials + both scenes)", priority = 0)]
        public static void BuildAll()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (Shader.Find("HDRP/Lit") == null)
            {
                EditorUtility.DisplayDialog("Crazy Takas", "HDRP/Lit shader not found.\nCreate the project from the \"3D (HDRP)\" template (see README).", "OK");
                return;
            }
            try
            {
                Random.InitState(1337);
                EditorUtility.DisplayProgressBar("Crazy Takas", "Configuring importers...", 0.05f);
                EnsureFolder(Gen);
                EnsureFolder(Root + "/Scenes");
                ConfigureImporters();
                EditorUtility.DisplayProgressBar("Crazy Takas", "Creating HDRP materials...", 0.25f);
                BuildMaterials();
                AssetDatabase.SaveAssets();
                EditorUtility.DisplayProgressBar("Crazy Takas", "Building the Intro scene...", 0.45f);
                BuildIntroScene();
                EditorUtility.DisplayProgressBar("Crazy Takas", "Building the Mansion scene...", 0.7f);
                BuildMansionScene();
                EditorBuildSettings.scenes = new[]
                {
                    new EditorBuildSettingsScene(IntroPath, true),
                    new EditorBuildSettingsScene(MansionPath, true),
                };
                AssetDatabase.SaveAssets();
                EditorSceneManager.OpenScene(IntroPath);
            }
            finally { EditorUtility.ClearProgressBar(); }
            EditorUtility.DisplayDialog("Crazy Takas", "Done!\n\nThe Intro and Mansion scenes are in Assets/CrazyTakas/Scenes.\nPress Play in the Intro scene.", "Let's go");
        }

        [MenuItem("Crazy Takas/Rebuild Intro scene only", priority = 20)]
        public static void IntroOnly() { ConfigureImporters(); BuildMaterials(); BuildIntroScene(); }

        [MenuItem("Crazy Takas/Rebuild Mansion scene only", priority = 21)]
        public static void MansionOnly() { ConfigureImporters(); BuildMaterials(); BuildMansionScene(); }

        // ================================================================== importers
        static void ConfigureImporters()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { Root }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!(AssetImporter.GetAtPath(path) is ModelImporter mi)) continue;
                bool takas = path.EndsWith("CrazyTakas.fbx");
                bool ch = false;
                void S<T>(T cur, T want, System.Action<T> set) { if (!Equals(cur, want)) { set(want); ch = true; } }
                S(mi.bakeAxisConversion, true, v => mi.bakeAxisConversion = v);
                S(mi.isReadable, true, v => mi.isReadable = v);          // runtime NavMesh + mesh colliders
                S(mi.importAnimation, false, v => mi.importAnimation = v);
                S(mi.importCameras, false, v => mi.importCameras = v);
                S(mi.importLights, false, v => mi.importLights = v);
                S(mi.animationType, takas ? ModelImporterAnimationType.Generic : ModelImporterAnimationType.None, v => mi.animationType = v);
                if (takas) S(mi.optimizeGameObjects, false, v => mi.optimizeGameObjects = v);
                if (ch) mi.SaveAndReimport();
            }

            foreach (var guid in AssetDatabase.FindAssets("t:Texture", new[] { Root }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!(AssetImporter.GetAtPath(path) is TextureImporter ti)) continue;
                string n = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
                bool ch = false;
                if (path.EndsWith(".hdr"))
                {
                    if (ti.textureShape != TextureImporterShape.TextureCube) { ti.textureShape = TextureImporterShape.TextureCube; ch = true; }
                    if (ti.maxTextureSize < 4096) { ti.maxTextureSize = 4096; ch = true; }
                }
                else if (n.EndsWith("_nor") || n.EndsWith("_normal"))
                {
                    if (ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; ch = true; }
                }
                else if (n.EndsWith("_mask"))
                {
                    if (ti.sRGBTexture) { ti.sRGBTexture = false; ch = true; }
                }
                if (n.StartsWith("takas_") && ti.maxTextureSize < 4096) { ti.maxTextureSize = 4096; ch = true; }
                if (n.EndsWith("_diffa") && !ti.alphaIsTransparency) { ti.alphaIsTransparency = true; ch = true; }
                if (ti.anisoLevel < 4 && path.Contains("/Textures/")) { ti.anisoLevel = 4; ch = true; }
                if (ch) ti.SaveAndReimport();
            }
        }

        // ================================================================== materials
        static MatDef D(Color c, float smooth, float metal = 0f, string set = null, Vector2? tiling = null) =>
            new MatDef { color = c, smooth = smooth, metal = metal, texSet = set, tiling = tiling ?? Vector2.one };

        static Color C(float r, float g, float b, float a = 1f) => new Color(r, g, b, a);

        static void BuildMaterials()
        {
            Mats.Clear();
            // ---- mansion exterior (Blender material names)
            MakeMat("Man_Wall", D(C(0.55f, 0.52f, 0.5f), 0.3f, 0, "painted_plaster_wall"));
            MakeMat("Man_Trim", D(C(0.6f, 0.55f, 0.5f), 0.35f, 0, "dark_wooden_planks"));
            MakeMat("Man_Roof", D(C(0.75f, 0.75f, 0.8f), 0.4f, 0, "roof_slates_02"));
            MakeMat("Man_Snow", D(C(0.95f, 0.97f, 1f), 0.5f, 0, "snow_02"));
            MakeMat("Man_Stone", D(C(0.8f, 0.8f, 0.8f), 0.3f, 0, "rustic_stone_wall"));
            MakeMat("Man_Door", D(C(0.5f, 0.42f, 0.38f), 0.35f, 0, "dark_wooden_planks"));
            MakeMat("Man_Iron", D(C(0.7f, 0.65f, 0.6f), 0.4f, 0.6f, "rusty_metal_02"));
            MakeMat("Man_WindowDark", D(C(0.02f, 0.025f, 0.035f), 0.95f));
            MakeMat("Man_WindowLit", new MatDef { color = C(0.9f, 0.6f, 0.3f), smooth = 0.9f, emission = C(1f, 0.55f, 0.22f) * 6f });

            // ---- car
            MakeMat("Car_Paint", D(C(0.22f, 0.03f, 0.03f), 0.75f, 0.55f));
            MakeMat("Car_Glass", new MatDef { color = C(0.05f, 0.07f, 0.09f, 0.25f), smooth = 0.97f, transparent = true });
            MakeMat("Car_Rubber", D(C(0.02f, 0.02f, 0.02f), 0.25f));
            MakeMat("Car_Chrome", D(C(0.85f, 0.85f, 0.88f), 0.9f, 1f));
            MakeMat("Car_Dash", D(C(0.03f, 0.03f, 0.035f), 0.5f));
            MakeMat("Car_Seat", D(C(0.12f, 0.08f, 0.06f), 0.35f));
            MakeMat("Car_Headlamp", new MatDef { color = C(1, 1, 1), smooth = 0.95f, emission = C(1f, 0.95f, 0.85f) * 40f });
            MakeMat("Car_Taillamp", new MatDef { color = C(0.6f, 0.02f, 0.02f), smooth = 0.9f, emission = C(1f, 0.02f, 0.01f) * 10f });
            MakeMat("Car_Gauge", new MatDef { color = C(0.1f, 0.2f, 0.2f), smooth = 0.8f, emission = C(0.2f, 0.9f, 0.8f) * 3f });

            // ---- key, trees
            MakeMat("Key_Brass", D(C(0.78f, 0.6f, 0.26f), 0.75f, 1f));
            MakeMat("Key_Tag", D(C(0.45f, 0.08f, 0.06f), 0.3f));
            MakeMat("Tree_Bark", D(C(0.7f, 0.65f, 0.6f), 0.2f, 0, "knotted_pine_bark"));
            var needles = D(C(0.035f, 0.075f, 0.045f), 0.2f); needles.doubleSided = true;
            MakeMat("Tree_Needles", needles);
            MakeMat("Tree_Snow", D(C(0.95f, 0.97f, 1f), 0.45f, 0, "snow_02"));

            // ---- Crazy Takas
            var body = D(Color.white, 0.5f);
            body.baseMap = Load<Texture2D>(M + "Textures/Takas_BaseColor.png");
            body.normalMap = Load<Texture2D>(M + "Textures/Takas_Normal.png");
            body.maskMap = Load<Texture2D>(M + "Textures/Takas_Mask.png");
            MakeMat("Takas_Body", body);
            MakeMat("Takas_PinkFrame", D(C(1f, 0.42f, 0.68f), 0.75f));
            MakeMat("Takas_PinkLens", new MatDef { color = C(1f, 0.55f, 0.75f, 0.3f), smooth = 0.97f, transparent = true });
            MakeMat("Takas_Eye", new MatDef { color = C(0.85f, 0.8f, 0.62f), smooth = 0.95f, emission = C(0.9f, 0.75f, 0.45f) * 0.35f });
            MakeMat("Takas_Pupil", D(C(0.01f, 0.01f, 0.01f), 0.95f));
            MakeMat("Takas_Teeth", D(C(0.72f, 0.64f, 0.42f), 0.55f));
            MakeMat("Takas_Hair", D(C(0.05f, 0.035f, 0.025f), 0.35f));
            MakeMat("Takas_Metal", D(C(0.42f, 0.4f, 0.4f), 0.55f, 0.9f));
            MakeMat("Takas_Claw", D(C(0.2f, 0.17f, 0.13f), 0.45f));
            MakeMat("Takas_Stitch", D(C(0.55f, 0.55f, 0.58f), 0.7f, 1f));

            // ---- interior / outdoor surfaces (tiling handled by world-space UVs)
            MakeMat("Int_Wallpaper", D(C(0.85f, 0.8f, 0.75f), 0.25f, 0, "decrepit_wallpaper"));
            MakeMat("Int_Plaster", D(C(0.8f, 0.78f, 0.75f), 0.25f, 0, "damaged_plaster"));
            MakeMat("Int_Tiles", D(Color.white, 0.55f, 0, "dirty_tiles"));
            MakeMat("Int_WoodFloor", D(Color.white, 0.45f, 0, "wood_floor_worn"));
            MakeMat("Int_Planks", D(Color.white, 0.35f, 0, "dark_wooden_planks"));
            MakeMat("Int_Concrete", D(Color.white, 0.3f, 0, "concrete_floor_02"));
            MakeMat("Int_Ceiling", D(C(0.7f, 0.68f, 0.65f), 0.2f, 0, "painted_plaster_wall"));
            MakeMat("Int_Metal", D(Color.white, 0.5f, 0.8f, "metal_plate"));
            MakeMat("Int_Rust", D(Color.white, 0.4f, 0.7f, "rusty_metal_02"));
            MakeMat("Int_Stone", D(Color.white, 0.3f, 0, "rustic_stone_wall"));
            MakeMat("Int_Glass", new MatDef { color = C(0.08f, 0.1f, 0.14f, 0.35f), smooth = 0.95f, transparent = true });
            MakeMat("Ground_Snow", D(C(0.95f, 0.97f, 1f), 0.5f, 0, "snow_02"));
            MakeMat("Road_Snow", D(Color.white, 0.55f, 0, "asphalt_snow"));
            MakeMat("Bulb", new MatDef { color = C(1f, 0.9f, 0.7f), smooth = 0.9f, emission = Color.black });
            MakeMat("Candle", new MatDef { color = C(0.9f, 0.85f, 0.7f), smooth = 0.4f, emission = C(1f, 0.6f, 0.25f) * 4f });
            MakeMat("Battery", D(C(0.12f, 0.35f, 0.15f), 0.6f, 0.4f));
            MakeMat("Blood", D(C(0.18f, 0.005f, 0.005f), 0.85f));
            MakeMat("Lamp_Red", new MatDef { color = C(0.5f, 0.02f, 0.02f), smooth = 0.9f, emission = C(1f, 0.05f, 0.02f) * 8f });

            var paper = D(Color.white, 0.15f);
            paper.baseMap = Load<Texture2D>(Root + "/Resources/Newspaper.png");
            paper.doubleSided = true;
            MakeMat("Newspaper", paper);

            var flake = new MatDef { color = C(1, 1, 1, 0.9f), smooth = 0.3f, transparent = true, baseMap = SnowFlakeTexture() };
            MakeMat("SnowFlake", flake);

            // ---- one material per Poly Haven model
            foreach (var dir in AssetDatabase.GetSubFolders(Root + "/PolyHaven/Models"))
            {
                string id = Path.GetFileName(dir);
                var d = new MatDef { texSet = id, texFolder = "Models", smooth = 0.5f };
                if (File.Exists($"{dir}/{id}_diffa.png")) d.alphaClip = 0.4f;
                if (File.Exists($"{dir}/{id}_emit.jpg")) d.emission = id == "vintage_flashlight" ? Color.white * 3f : Color.black;
                MakeMat("PH_" + id, d);
            }
        }

        static Texture2D SnowFlakeTexture()
        {
            string path = Gen + "/SnowFlake.png";
            if (!File.Exists(path))
            {
                var tex = new Texture2D(64, 64, TextureFormat.RGBA32, false);
                for (int y = 0; y < 64; y++)
                    for (int x = 0; x < 64; x++)
                    {
                        float d = Vector2.Distance(new Vector2(x, y), new Vector2(31.5f, 31.5f)) / 32f;
                        float a = Mathf.Clamp01(1f - d);
                        tex.SetPixel(x, y, new Color(1, 1, 1, a * a));
                    }
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(path);
                if (AssetImporter.GetAtPath(path) is TextureImporter ti) { ti.alphaIsTransparency = true; ti.SaveAndReimport(); }
            }
            return Load<Texture2D>(path);
        }

        public static Material Mat(string n) => Mats.TryGetValue(n, out var m) ? m : null;
        public static Material PHMat(string id) => Mat("PH_" + id);

        public static GameObject PHSpawn(string id, Transform parent, Vector3 pos, float yaw, float size, bool byHeight = true) =>
            Spawn(PH + id + "/" + id + ".fbx", parent, pos, yaw, size, byHeight, PHMat(id), id);

        // ================================================================== shared rigs
        public static PlayerController MakePlayer(Transform parent, Vector3 pos, float yaw, bool outdoors, out Flashlight flashlight)
        {
            var go = Empty("Player", parent, pos, Quaternion.Euler(0, yaw, 0));
            go.tag = "Player";
            var cc = go.AddComponent<CharacterController>();
            cc.height = 1.75f; cc.radius = 0.3f; cc.center = new Vector3(0, 0.875f, 0);
            cc.stepOffset = 0.35f; cc.slopeLimit = 50f; cc.skinWidth = 0.04f;
            go.AddComponent<NavIgnore>();
            var head = Empty("Head", go.transform, pos + Vector3.up * 1.63f, go.transform.rotation);
            var camGO = Empty("PlayerCamera", head.transform, head.transform.position, head.transform.rotation);
            camGO.tag = "MainCamera";
            var cam = camGO.AddComponent<Camera>();
            cam.nearClipPlane = 0.04f; cam.farClipPlane = 500f; cam.fieldOfView = 68f;
            camGO.AddComponent<HDAdditionalCameraData>();
            camGO.AddComponent<AudioListener>();

            // flashlight: beam + soft bounce + a vintage flashlight in hand
            var flGO = Empty("Flashlight", camGO.transform, camGO.transform.TransformPoint(new Vector3(0.17f, -0.17f, 0.1f)), camGO.transform.rotation);
            flashlight = flGO.AddComponent<Flashlight>();
            flashlight.beam = MakeLight("Beam", flGO.transform, LightType.Spot, flGO.transform.position, flGO.transform.rotation,
                new Color(1f, 0.93f, 0.8f), 1400f, 28f, 58f, true);
            flashlight.bounce = MakeLight("Bounce", flGO.transform, LightType.Point, camGO.transform.position, Quaternion.identity,
                new Color(1f, 0.93f, 0.8f), 25f, 4f);
            var vm = PHSpawn("vintage_flashlight", flGO.transform, flGO.transform.position, 0f, 0.24f, false);
            // point the flashlight's long axis forward, whatever axis the model was authored along
            var lb = LocalBounds(vm.transform);
            Quaternion fix = Quaternion.identity;
            if (lb.size.x >= lb.size.y && lb.size.x >= lb.size.z) fix = Quaternion.Euler(0, 90, 0);
            else if (lb.size.y >= lb.size.x && lb.size.y >= lb.size.z) fix = Quaternion.Euler(90, 0, 0);
            vm.transform.rotation = camGO.transform.rotation * fix;
            Vector3 vmTarget = camGO.transform.TransformPoint(new Vector3(0.2f, -0.24f, 0.32f));
            if (WorldBounds(vm, out var vb)) vm.transform.position += vmTarget - vb.center;
            foreach (var r in vm.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
            var vmPivot = Empty("ViewModel", flGO.transform, vm.transform.position, vm.transform.rotation);
            vm.transform.SetParent(vmPivot.transform, true);
            flashlight.viewModel = vmPivot.transform;

            var pc = go.AddComponent<PlayerController>();
            pc.cameraPivot = head.transform;
            pc.cam = cam;
            pc.outdoors = outdoors;
            var pi = go.AddComponent<PlayerInteractor>();
            pi.cam = cam;
            return pc;
        }

        public static HUD MakeHUD(PlayerController player, Flashlight fl)
        {
            var go = new GameObject("HUD");
            var hud = go.AddComponent<HUD>();
            hud.player = player;
            hud.flashlight = fl;
            hud.newspaper = Load<Texture2D>(Root + "/Resources/Newspaper.png");
            return hud;
        }

        public static void MakeVolume(string name, bool outdoors)
        {
            var go = new GameObject("PostFX + Sky Volume");
            var vol = go.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = 10;
            var p = MakeProfile(name);
            vol.sharedProfile = p;
            var hdri = Load<Cubemap>(Root + "/PolyHaven/HDRI/narrow_moonlit_road_4k.hdr");

            Comp(p, "VisualEnvironment", ("skyType", (int)SkyType.HDRI), ("skyAmbientMode", "Dynamic"));
            Comp(p, "HDRISky", ("hdriSky", hdri), ("exposure", outdoors ? 0f : -2f));
            Comp(p, "Fog", ("enabled", true), ("meanFreePath", outdoors ? 35f : 22f), ("baseHeight", 0f),
                ("maximumHeight", outdoors ? 40f : 6f), ("albedo", outdoors ? new Color(0.8f, 0.85f, 0.95f) : new Color(0.6f, 0.6f, 0.62f)),
                ("enableVolumetricFog", true));
            Comp(p, "Exposure", ("mode", "Automatic"), ("limitMin", outdoors ? -1f : 0.5f), ("limitMax", outdoors ? 7f : 7.5f),
                ("compensation", outdoors ? 0.3f : 0f));
            Comp(p, "Tonemapping", ("mode", "ACES"));
            Comp(p, "Bloom", ("intensity", 0.25f), ("scatter", 0.75f));
            Comp(p, "FilmGrain", ("type", "Medium1"), ("intensity", 0.35f), ("response", 0.8f));
            Comp(p, "Vignette", ("intensity", 0.38f), ("smoothness", 0.5f));
            Comp(p, "ColorAdjustments", ("contrast", 14f), ("saturation", -28f), ("colorFilter", new Color(0.9f, 0.95f, 1.05f)));
            Comp(p, "ChromaticAberration", ("intensity", 0.08f));
            Comp(p, "MotionBlur", ("intensity", 0.25f));
            Comp(p, "ScreenSpaceAmbientOcclusion", ("intensity", 1.6f));
            Comp(p, "ContactShadows", ("enable", true));
            Comp(p, "IndirectLightingController", ("indirectDiffuseLightingMultiplier", outdoors ? 1f : 0.08f),
                ("reflectionLightingMultiplier", outdoors ? 1f : 0.25f));
            AssetDatabase.SaveAssets();
        }

        public static GameObject MakeSnow(Transform follow, float rate, float area)
        {
            var go = new GameObject("Snowfall");
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.startLifetime = 7f;
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.06f);
            main.maxParticles = 20000;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = 0f;
            var em = ps.emission; em.rateOverTime = rate;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(area, 1f, area);
            var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(1.2f, 3.2f);   // blizzard wind
            vel.y = new ParticleSystem.MinMaxCurve(-2.2f, -1.4f);
            vel.z = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);
            var noise = ps.noise; noise.enabled = true; noise.strength = 0.7f; noise.frequency = 0.4f;
            var col = ps.collision; col.enabled = false;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = Mat("SnowFlake");
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = ShadowCastingMode.Off;
            var sf = go.AddComponent<SnowFollow>();
            sf.target = follow;
            sf.offset = new Vector3(-6f, 7f, 0f);
            return go;
        }
    }
}
