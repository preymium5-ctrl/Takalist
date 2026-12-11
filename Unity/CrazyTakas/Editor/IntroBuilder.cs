using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using static CrazyTakas.EditorTools.BuilderUtil;

namespace CrazyTakas.EditorTools
{
    public static partial class CrazyTakasBuilder
    {
        // The road winds through the woods (toward +Z) and straightens out at the mansion gate.
        static float RoadX(float z) => 9f * Mathf.Sin(z * 0.022f) * Mathf.Clamp01((-z - 45f) / 70f);

        static bool NearRoadOrYard(float x, float z)
        {
            if (z < -28f && Mathf.Abs(x - RoadX(z)) < 8.5f) return true;                 // road corridor
            if (new Vector2(x, z + 4f).magnitude < 27f) return true;                     // mansion + yard
            if (Mathf.Abs(x) < 9f && z > -42f && z < -8f) return true;                    // walk from gate to porch
            return false;
        }

        static void BuildIntroScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            MakeVolume("Intro_Profile", true);
            MakeLight("Moonlight", null, LightType.Directional, new Vector3(0, 60, 0), Quaternion.Euler(30f, 150f, 0f),
                new Color(0.6f, 0.68f, 1f), 1.6f, 0f, 0f, true);

            var world = new GameObject("World").transform;

            // ---------------- ground + road
            var g = new MB(3f);
            g.Box(new Vector3(-280, -1f, -330), new Vector3(280, 0f, 220), true, false);
            var ground = MeshObject("Ground", world, g, Mat("Ground_Snow"), "Intro", false);
            ground.AddComponent<BoxCollider>();

            var road = new MB(5f);
            var center = new List<Vector3>();
            for (float z = -260f; z <= -30f; z += 4f) center.Add(new Vector3(RoadX(z), 0.03f, z));
            for (int i = 0; i < center.Count - 1; i++)
            {
                Vector3 r0 = Vector3.Cross(Vector3.up, Dir(center, i)) * 3.6f;
                Vector3 r1 = Vector3.Cross(Vector3.up, Dir(center, i + 1)) * 3.6f;
                road.QuadUp(center[i] - r0, center[i + 1] - r1, center[i + 1] + r1, center[i] + r0);
            }
            MeshObject("Road", world, road, Mat("Road_Snow"), "Intro", false);

            // ---------------- mansion (front door faces the road)
            var mansion = Spawn(M + "MansionExterior.fbx", world, Vector3.zero, 180f, -1f, true, Mat("Man_Wall"), "MansionExterior", false);
            AddMeshColliders(mansion);
            var steps = new MB(2f);
            float[] tops = { 0.55f, 0.37f, 0.18f };
            for (int i = 0; i < 3; i++)
                steps.Box(new Vector3(-2.6f, 0f, -9.0f - 0.4f * (i + 1)), new Vector3(2.6f, tops[i], -9.0f - 0.4f * i));
            MeshObject("PorchSteps", world, steps, Mat("Man_Stone"), "Intro");

            // porch lamp (flickering) + newspaper board next to the door
            var lampBulb = Prim(PrimitiveType.Sphere, "PorchBulb", world, new Vector3(0f, 4.45f, -7.6f), Vector3.one * 0.12f, Mat("Candle"));
            var porchLamp = MakeLight("PorchLamp", lampBulb.transform, LightType.Point, new Vector3(0f, 4.3f, -7.6f), Quaternion.identity,
                new Color(1f, 0.7f, 0.4f), 260f, 8f, 0f, true);
            porchLamp.gameObject.AddComponent<FlickerLight>().amount = 0.5f;

            var boardGO = Prim(PrimitiveType.Cube, "NewsBoard", world, new Vector3(2.45f, 2.05f, -6.07f), new Vector3(1.1f, 1.4f, 0.06f), Mat("Man_Trim"), null, true);
            var board = boardGO.AddComponent<NewsBoard>();
            Prim(PrimitiveType.Quad, "Newspaper", world, new Vector3(2.45f, 2.1f, -6.11f), new Vector3(0.66f, 0.88f, 1f), Mat("Newspaper"));
            var boardLight = MakeLight("BoardLight", world, LightType.Spot, new Vector3(2.45f, 3.3f, -6.8f), Quaternion.LookRotation(new Vector3(0, -1.2f, 0.75f)),
                new Color(1f, 0.75f, 0.5f), 140f, 5f, 50f, false);
            boardLight.gameObject.AddComponent<FlickerLight>().amount = 0.25f;
            // a smear of blood under the paper
            Prim(PrimitiveType.Cube, "BloodSmear", world, new Vector3(2.6f, 1.45f, -6.105f), new Vector3(0.18f, 0.45f, 0.005f), Mat("Blood"),
                Quaternion.Euler(0, 0, 12f));

            var doorGO = Empty("EntranceDoor", world, new Vector3(0f, 2.3f, -6.3f));
            var bc = doorGO.AddComponent<BoxCollider>(); bc.size = new Vector3(2.6f, 3.4f, 0.35f);
            var entrance = doorGO.AddComponent<EntranceDoor>();
            entrance.board = board;

            // gate: stone pillars and a broken iron gate leaning open
            foreach (float x in new[] { -4.6f, 4.6f })
            {
                var pillar = new MB(2f);
                pillar.Box(new Vector3(x - 0.45f, 0f, -33.45f), new Vector3(x + 0.45f, 2.8f, -32.55f));
                MeshObject("GatePillar" + (x < 0 ? "L" : "R"), world, pillar, Mat("Man_Stone"), "Intro");
                Prim(PrimitiveType.Cube, "PillarSnow", world, new Vector3(x, 2.85f, -33f), new Vector3(1.0f, 0.12f, 1.0f), Mat("Man_Snow"));
            }
            var gate = PHSpawn("large_iron_gate", world, new Vector3(-6.8f, 0f, -30.5f), 70f, 2.7f);
            AddBox(gate);
            var cov = PHSpawn("covered_car", world, new Vector3(13f, 0f, -15f), 28f, 4.6f, false);
            AddBox(cov);

            // ---------------- woods
            var woods = new GameObject("Woods").transform;
            int trees = 0;
            for (int i = 0; i < 1600 && trees < 430; i++)
            {
                float x = Random.Range(-140f, 140f), z = Random.Range(-270f, 100f);
                if (NearRoadOrYard(x, z)) continue;
                bool dead = Random.value < 0.22f;
                var t = Spawn(M + (dead ? "DeadTree.fbx" : "PineTree.fbx"), woods, new Vector3(x, 0, z), Random.Range(0f, 360f),
                    dead ? Random.Range(6f, 11f) : Random.Range(9f, 17f), true, Mat("Tree_Bark"));
                trees++;
                if (Mathf.Abs(x) < 45f && z > -85f && z < 35f) TreeCollider(t);
            }
            Scatter(woods, "boulder_01", 14, 0.7f, 2.0f, true);
            Scatter(woods, "rock_moss_set_01", 10, 0.6f, 1.2f, true);
            Scatter(woods, "dead_tree_trunk", 12, 3f, 5f, false);
            Scatter(woods, "tree_stump_01", 14, 0.4f, 0.8f, true);

            // invisible fence around the walkable area (the blizzard + fog hide it)
            var fence = new GameObject("Bounds").transform;
            Wall(fence, new Vector3(-36, 2, -25), new Vector3(1, 6, 110));
            Wall(fence, new Vector3(36, 2, -25), new Vector3(1, 6, 110));
            Wall(fence, new Vector3(0, 2, -80), new Vector3(74, 6, 1));
            Wall(fence, new Vector3(0, 2, 30), new Vector3(74, 6, 1));

            // ---------------- car + drive path
            var pathRoot = new GameObject("DrivePath").transform;
            var path = new List<Transform>();
            for (float z = -250f; z <= -38f; z += 12f)
            {
                Vector3 p = new Vector3(RoadX(z), 0f, z);
                Vector3 d = new Vector3(RoadX(z + 1f) - RoadX(z), 0f, 1f).normalized;
                p += Vector3.Cross(Vector3.up, d) * 1.7f; // right-hand lane
                path.Add(Empty("P" + path.Count, pathRoot, p).transform);
            }

            var rig = Empty("CarRig", null, path[0].position).transform;
            var car = Spawn(M + "Car.fbx", rig, rig.position, 0f, 4.6f, false, Mat("Car_Paint"), "Car");
            var carCol = rig.gameObject.AddComponent<BoxCollider>();
            carCol.center = new Vector3(0, 0.75f, 0); carCol.size = new Vector3(1.9f, 1.5f, 4.6f);
            rig.gameObject.AddComponent<NavIgnore>();

            var camGO = Empty("DriveCamera", rig, rig.TransformPoint(new Vector3(0.4f, 1.36f, -0.25f)));
            camGO.tag = "MainCamera";
            var cam = camGO.AddComponent<Camera>();
            cam.nearClipPlane = 0.03f; cam.farClipPlane = 600f; cam.fieldOfView = 66f;
            camGO.AddComponent<HDAdditionalCameraData>();
            camGO.AddComponent<AudioListener>();

            var heads = new List<Light>();
            foreach (float x in new[] { -0.62f, 0.62f })
                heads.Add(MakeLight("Headlight", rig, LightType.Spot, rig.TransformPoint(new Vector3(x, 0.72f, 2.3f)), Quaternion.Euler(6f, 0, 0),
                    new Color(1f, 0.93f, 0.82f), 2600f, 75f, 55f, x > 0));
            foreach (float x in new[] { -0.65f, 0.65f })
                MakeLight("Taillight", rig, LightType.Point, rig.TransformPoint(new Vector3(x, 0.8f, -2.4f)), Quaternion.identity,
                    new Color(1f, 0.05f, 0.03f), 25f, 3f);
            MakeLight("DashGlow", rig, LightType.Point, rig.TransformPoint(new Vector3(0.4f, 1.05f, 0.4f)), Quaternion.identity,
                new Color(0.3f, 0.9f, 0.85f), 4f, 1.4f);
            rig.rotation = Quaternion.LookRotation(path[1].position - path[0].position);

            // ---------------- player, HUD, game flow
            var player = MakePlayer(null, new Vector3(2f, 0.05f, -50f), 0f, true, out var fl);
            MakeHUD(player, fl);
            player.gameObject.SetActive(false); // switched on when the car breaks down
            var amb = new GameObject("AmbientDirector").AddComponent<AmbientDirector>();
            amb.outdoors = true;
            MakeSnow(null, 3000f, 55f);

            var intro = new GameObject("IntroSequence").AddComponent<IntroSequence>();
            intro.car = rig;
            intro.path = path;
            intro.driveCam = cam;
            intro.headlights = heads;
            intro.player = player;
            intro.mansionLook = doorGO.transform;
            intro.howlSource = Empty("HowlSource", null, new Vector3(-170f, 12f, 40f)).transform;
            intro.board = board;

            EditorSceneManager.SaveScene(scene, IntroPath);
        }

        static Vector3 Dir(List<Vector3> pts, int i)
        {
            int a = Mathf.Max(0, i - 1), b = Mathf.Min(pts.Count - 1, i + 1);
            Vector3 d = pts[b] - pts[a]; d.y = 0;
            return d.normalized;
        }

        static void TreeCollider(GameObject t)
        {
            float s = Mathf.Max(0.0001f, t.transform.lossyScale.y);
            var cap = t.AddComponent<CapsuleCollider>();
            Vector3 local = t.transform.InverseTransformPoint(t.transform.position + Vector3.up * 3f);
            cap.center = local;
            cap.radius = 0.45f / s;
            cap.height = 6f / s;
        }

        static void Scatter(Transform parent, string id, int count, float minSize, float maxSize, bool byHeight)
        {
            for (int i = 0, made = 0; i < count * 6 && made < count; i++)
            {
                float x = Random.Range(-60f, 60f), z = Random.Range(-120f, 60f);
                if (NearRoadOrYard(x, z)) continue;
                var go = PHSpawn(id, parent, new Vector3(x, 0, z), Random.Range(0f, 360f), Random.Range(minSize, maxSize), byHeight);
                AddBox(go);
                made++;
            }
        }

        static void Wall(Transform parent, Vector3 c, Vector3 size)
        {
            var go = Empty("InvisibleWall", parent, c);
            go.AddComponent<BoxCollider>().size = size;
        }
    }
}
