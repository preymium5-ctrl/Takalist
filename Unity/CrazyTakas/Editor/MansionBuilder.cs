using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using static CrazyTakas.EditorTools.BuilderUtil;

namespace CrazyTakas.EditorTools
{
    public static partial class CrazyTakasBuilder
    {
        // 16 x 12 grid of 3 m cells. Top line = north (z = 11). South wall of the foyer (F) is the main exit.
        // K kitchen  P pantry  L lab  B bedroom  R bathroom  C corridor  D dining  Y library
        // S study    W lounge  G grand hall  A parlor  H hallway  F foyer
        static readonly string[] Layout =
        {
            "KKKKKPPLLLLLLBBB",
            "KKKKKPPLLLLLLBBB",
            "KKKKKPPLLLLLLBRR",
            "CCCCCCCCCCCCCCRR",
            "DDDDDCYYYYYCSSSS",
            "DDDDDCYYYYYCSSSS",
            "DDDDDCYYYYYCSSSS",
            "CCCCCCCCCCCCCCCC",
            "WWWWWGGGGGGAAAAA",
            "WWWWWGGGGGGAAAAA",
            "WWWWWGGGGGGAAAAA",
            "HHHHHHHFFHHHHHHH",
        };
        const int GW = 16, GH = 12;
        const float CS = 3f, WH = 3.2f, WT = 0.16f, DoorW = 1.2f, DoorH = 2.2f;

        // doorway edges: (x, z, 'N') = between cell (x,z) and (x,z+1); (x, z, 'E') = between (x,z) and (x+1,z)
        static readonly (int x, int z, char d)[] Doors =
        {
            (7,0,'N'),(8,0,'N'),(6,0,'E'),(8,0,'E'),(2,0,'N'),(13,0,'N'),(7,3,'N'),(9,3,'N'),(4,2,'E'),(10,2,'E'),
            (1,3,'N'),(14,3,'N'),(2,4,'N'),(4,6,'E'),(5,6,'E'),(10,5,'E'),(11,6,'E'),(13,4,'N'),(13,8,'E'),(14,9,'N'),
            (13,8,'N'),(9,8,'N'),(12,10,'E'),(5,8,'N'),(6,10,'E'),(2,8,'N'),(4,10,'E'),
        };

        static char Cell(int x, int z) => (x < 0 || z < 0 || x >= GW || z >= GH) ? '#' : Layout[GH - 1 - z][x];

        static readonly Dictionary<char, string> RoomNames = new Dictionary<char, string>
        {
            {'K',"kitchen"},{'P',"pantry"},{'L',"laboratory"},{'B',"bedroom"},{'R',"bathroom"},{'C',"corridor"},{'D',"dining room"},
            {'Y',"library"},{'S',"study"},{'W',"lounge"},{'G',"grand hall"},{'A',"parlor"},{'H',"hallway"},{'F',"foyer"},
        };

        static string FloorMat(char c) => c switch
        {
            'K' => "Int_Tiles", 'R' => "Int_Tiles", 'P' => "Int_Concrete", 'L' => "Int_Concrete",
            'C' => "Int_Planks", 'H' => "Int_Planks", 'G' => "Int_Planks", 'F' => "Int_Stone",
            _ => "Int_WoodFloor",
        };

        static string WallMat(char c) => c switch
        {
            'K' => "Int_Tiles", 'R' => "Int_Tiles", 'L' => "Int_Tiles", 'P' => "Int_Plaster",
            'C' => "Int_Plaster", 'H' => "Int_Plaster", 'G' => "Int_Stone", 'F' => "Int_Stone",
            '#' => "Man_Wall", _ => "Int_Wallpaper",
        };

        static int Zone(char c, float x, float z)
        {
            switch (c)
            {
                case 'K': case 'P': case 'D': case 'W': return 0;
                case 'L': case 'B': case 'R': case 'Y': case 'S': return 1;
                case 'H': return x < 21f ? 0 : 2;
                case 'C':
                    if (z > 24f) return x < 21f ? 0 : 1;
                    if (z < 15f) return x < 15f ? 0 : 2;
                    return x < 24f ? 0 : 1;
                default: return 2;
            }
        }

        // ---------------------------------------------------------------- state while building
        static Dictionary<string, MB> mbs;
        static Dictionary<char, Transform> rooms;
        static List<Generator> gens;
        static Transform props, lightsRoot;
        static int windowCount;

        static MB Get(string mat)
        {
            if (!mbs.TryGetValue(mat, out var mb))
                mbs[mat] = mb = new MB(mat == "Int_Tiles" ? 1.2f : mat == "Int_Stone" || mat == "Man_Wall" ? 2.5f : 2f);
            return mb;
        }

        static void BuildMansionScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            mbs = new Dictionary<string, MB>();
            rooms = new Dictionary<char, Transform>();
            gens = new List<Generator>();
            windowCount = 0;

            MakeVolume("Mansion_Profile", false);
            MakeLight("Moonlight", null, LightType.Directional, new Vector3(24, 40, 18), Quaternion.Euler(35f, 150f, 0f),
                new Color(0.6f, 0.68f, 1f), 0.8f, 0f, 0f, true);

            var building = new GameObject("Mansion").transform;
            props = new GameObject("Props").transform;
            lightsRoot = new GameObject("Lights").transform;
            foreach (var kv in RoomNames)
            {
                var r = new GameObject("Room_" + kv.Value).transform;
                r.SetParent(building, false);
                r.gameObject.AddComponent<RoomTag>().roomName = kv.Value;
                rooms[kv.Key] = r;
            }

            // ---------------- floors + ceilings
            for (int z = 0; z < GH; z++)
                for (int x = 0; x < GW; x++)
                {
                    char c = Cell(x, z);
                    Get(FloorMat(c)).Box(new Vector3(x * CS, -0.2f, z * CS), new Vector3((x + 1) * CS, 0f, (z + 1) * CS), true, false);
                    Get("Int_Ceiling").Box(new Vector3(x * CS, WH, z * CS), new Vector3((x + 1) * CS, WH + 0.25f, (z + 1) * CS), false, true);
                }

            // ---------------- walls
            var doorSet = new HashSet<(int, int, char)>(Doors);
            for (int z = 0; z <= GH; z++)
                for (int x = 0; x < GW; x++)
                {
                    char s = Cell(x, z - 1), n = Cell(x, z);
                    if (s == n) continue;
                    if (z == 0 && (x == 7 || x == 8)) continue; // main exit, built below
                    bool door = doorSet.Contains((x, z - 1, 'N'));
                    bool ext = s == '#' || n == '#';
                    bool window = ext && !door && (x + z) % 3 == 1 && n != 'F' && s != 'F';
                    EdgeWall(true, z * CS, x * CS, (x + 1) * CS, s, n, door ? 1 : window ? 2 : 0, ext ? (n == '#' ? 1 : -1) : 0);
                }
            for (int x = 0; x <= GW; x++)
                for (int z = 0; z < GH; z++)
                {
                    char w = Cell(x - 1, z), e = Cell(x, z);
                    if (w == e) continue;
                    bool door = doorSet.Contains((x - 1, z, 'E'));
                    bool ext = w == '#' || e == '#';
                    bool window = ext && !door && (x + z) % 3 == 1;
                    EdgeWall(false, x * CS, z * CS, (z + 1) * CS, w, e, door ? 1 : window ? 2 : 0, ext ? (e == '#' ? 1 : -1) : 0);
                }
            // main exit wall: 3 m opening in the foyer's south wall (x 22.5 .. 25.5)
            WallRects(true, 0f, '#', 'F', 21f, 27f, new List<Vector4>
            {
                new Vector4(21f, 22.5f, 0f, WH), new Vector4(25.5f, 27f, 0f, WH), new Vector4(22.5f, 25.5f, 2.9f, WH),
            });

            // outside: snowy ground + a ring of trees visible through the windows
            Get("Ground_Snow").Box(new Vector3(-60, -0.3f, -60), new Vector3(108, -0.05f, 96), true, false);
            foreach (var kv in mbs)
                MeshObject(kv.Key, building, kv.Value, Mat(kv.Key), "Mansion", kv.Key != "Int_Glass" && kv.Key != "Ground_Snow");
            var outside = new GameObject("OutsideTrees").transform;
            for (int i = 0, made = 0; i < 400 && made < 70; i++)
            {
                float x = Random.Range(-40f, 88f), z = Random.Range(-40f, 76f);
                if (x > -6f && x < 54f && z > -6f && z < 42f) continue;
                Spawn(M + (Random.value < 0.25f ? "DeadTree.fbx" : "PineTree.fbx"), outside, new Vector3(x, -0.05f, z), Random.Range(0f, 360f),
                    Random.Range(9f, 16f), true, Mat("Tree_Bark"));
                made++;
            }

            // ---------------- generators (one per power zone)
            MakeGenerator("Kitchen generator", new Vector3(18f, 0, 34.6f), 180f, 'P');
            MakeGenerator("Lab generator", new Vector3(37.6f, 0, 34.6f), 180f, 'L');
            MakeGenerator("Parlor generator", new Vector3(46.6f, 0, 10.6f), 270f, 'A');

            // ---------------- furniture
            Furnish();

            // ---------------- lights (dead until their generator runs)
            var lamps = new (char room, float x, float z, bool chandelier, bool shadow)[]
            {
                ('K',5,31.5f,false,true),('K',11,31.5f,false,false),('P',18,31.5f,false,true),
                ('L',25,31.5f,false,true),('L',31,31.5f,false,false),('L',36,31.5f,false,true),
                ('B',43.5f,33,false,true),('R',45,27,false,false),('D',7.5f,19.5f,true,true),
                ('Y',21,19.5f,false,true),('Y',28,19.5f,false,false),('S',42,19.5f,false,true),
                ('W',7.5f,7.5f,false,true),('G',21,7.5f,true,true),('G',27,7.5f,true,false),
                ('A',40.5f,7.5f,false,true),('A',45,7.5f,false,false),('F',24,1.5f,false,true),
                ('H',6,1.5f,false,false),('H',15,1.5f,false,false),('H',33,1.5f,false,false),('H',42,1.5f,false,false),
                ('C',4,13.5f,false,false),('C',16.5f,13.5f,false,false),('C',31,13.5f,false,false),('C',44,13.5f,false,false),
                ('C',5,25.5f,false,false),('C',18,25.5f,false,false),('C',31,25.5f,false,false),
                ('C',16.5f,19.5f,false,false),('C',34.5f,19.5f,false,false),
            };
            foreach (var l in lamps) CeilingLamp(l.room, l.x, l.z, l.chandelier, l.shadow);

            Physics.SyncTransforms();

            // always-on candles so the house is never 100% black
            foreach (var p in new[] { new Vector3(7.1f, 0, 19.5f), new Vector3(26.2f, 0, 18.5f), new Vector3(47.2f, 0, 30.6f), new Vector3(24.2f, 0, 35.1f), new Vector3(22f, 0, 2.6f) })
                Candle(p);
            BloodTrail();

            // ---------------- pickups
            var gm = new GameObject("GameManager").AddComponent<GameManager>();
            gm.generators = gens;
            var gasPts = new[]
            {
                (12f,29.5f),(2f,33f),(2.5f,16.5f),(12f,22.5f),(2f,4.5f),(13f,5f),(31.5f,4.5f),(16.5f,11f),(35f,4.5f),(44f,10.6f),
                (32f,23f),(37f,16.5f),(47f,35.2f),(46.5f,25f),(23f,29f),(1.5f,25.5f),(46f,1.8f),(47f,13.5f),
            };
            foreach (var (x, z) in gasPts)
            {
                var can = PHSpawn("metal_jerrycan", props, new Vector3(x, 0, z), Random.Range(0f, 360f), 0.48f);
                AddBox(can, true, 0.15f);
                can.AddComponent<NavIgnore>();
                gm.gasSpots.Add(can.AddComponent<GasCan>());
            }
            foreach (var (x, z) in new[] { (3f, 23f), (26.5f, 18.5f), (47f, 22f), (7.5f, 8.5f), (19f, 7.5f), (44.5f, 28f), (24f, 35.2f), (2f, 28f) })
                gm.batterySpots.Add(MakeBattery(Surface(x, z)));
            var keyPts = new (char room, float x, float z)[]
            {
                ('K',8f,35.3f),('D',7.5f,19f),('Y',26.8f,18.5f),('S',42f,22.4f),('B',47.3f,31.4f),
                ('W',7.5f,8.5f),('A',40f,11.3f),('R',46.5f,28.6f),('L',32.4f,35.2f),
            };
            foreach (var k in keyPts) gm.keySpots.Add(MakeKey(rooms[k.room], Surface(k.x, k.z)));

            // ---------------- exit door
            gm.exitDoor = MakeExitDoor();

            // ---------------- player, monster, systems
            var player = MakePlayer(null, new Vector3(24f, 0.02f, 1.7f), 0f, false, out var fl);
            gm.player = player;
            MakeHUD(player, fl);
            var amb = new GameObject("AmbientDirector").AddComponent<AmbientDirector>();
            amb.outdoors = false;
            var nav = new GameObject("RuntimeNavMesh").AddComponent<RuntimeNavMesh>();
            nav.bounds = new Bounds(new Vector3(24f, 1.25f, 18f), new Vector3(50f, 3.5f, 40f));
            MakeTakas(new Vector3(30f, 0f, 33.4f), 180f);

            EditorSceneManager.SaveScene(scene, MansionPath);
        }

        // ---------------------------------------------------------------- walls
        /// <param name="outward">+1 = exterior on the positive side, -1 = on the negative side, 0 = interior wall</param>
        static void EdgeWall(bool alongX, float edge, float a0, float a1, char neg, char pos, int kind, int outward)
        {
            float mid = (a0 + a1) * 0.5f;
            var rects = new List<Vector4>();
            if (kind == 1)
            {
                rects.Add(new Vector4(a0, mid - DoorW / 2, 0, WH));
                rects.Add(new Vector4(mid + DoorW / 2, a1, 0, WH));
                rects.Add(new Vector4(mid - DoorW / 2, mid + DoorW / 2, DoorH, WH));
                // wooden frame
                var fr = Get("Int_Planks");
                float d = WT / 2 + 0.03f;
                FrameBox(fr, alongX, edge, mid - DoorW / 2 - 0.08f, mid - DoorW / 2, 0, DoorH + 0.08f, d);
                FrameBox(fr, alongX, edge, mid + DoorW / 2, mid + DoorW / 2 + 0.08f, 0, DoorH + 0.08f, d);
                FrameBox(fr, alongX, edge, mid - DoorW / 2 - 0.08f, mid + DoorW / 2 + 0.08f, DoorH, DoorH + 0.1f, d);
            }
            else if (kind == 2)
            {
                rects.Add(new Vector4(a0, mid - 0.6f, 0, WH));
                rects.Add(new Vector4(mid + 0.6f, a1, 0, WH));
                rects.Add(new Vector4(mid - 0.6f, mid + 0.6f, 0, 1.0f));
                rects.Add(new Vector4(mid - 0.6f, mid + 0.6f, 2.3f, WH));
                MakeWindow(alongX, edge, mid, outward);
            }
            else rects.Add(new Vector4(a0, a1, 0, WH));
            WallRects(alongX, edge, neg, pos, a0, a1, rects);
        }

        static void WallRects(bool alongX, float edge, char neg, char pos, float a0, float a1, List<Vector4> rects)
        {
            foreach (var r in rects)
            {
                float s0 = r.x, s1 = r.y;
                if (alongX) { if (Mathf.Approximately(s0, a0)) s0 -= WT / 2; if (Mathf.Approximately(s1, a1)) s1 += WT / 2; } // close corners
                if (alongX)
                {
                    Get(WallMat(neg)).Box(new Vector3(s0, r.z, edge - WT / 2), new Vector3(s1, r.w, edge));
                    Get(WallMat(pos)).Box(new Vector3(s0, r.z, edge), new Vector3(s1, r.w, edge + WT / 2));
                }
                else
                {
                    Get(WallMat(neg)).Box(new Vector3(edge - WT / 2, r.z, s0), new Vector3(edge, r.w, s1));
                    Get(WallMat(pos)).Box(new Vector3(edge, r.z, s0), new Vector3(edge + WT / 2, r.w, s1));
                }
            }
        }

        static void FrameBox(MB mb, bool alongX, float edge, float s0, float s1, float y0, float y1, float halfDepth)
        {
            if (alongX) mb.Box(new Vector3(s0, y0, edge - halfDepth), new Vector3(s1, y1, edge + halfDepth));
            else mb.Box(new Vector3(edge - halfDepth, y0, s0), new Vector3(edge + halfDepth, y1, s1));
        }

        static void MakeWindow(bool alongX, float edge, float mid, int outward)
        {
            // dark glass, boards nailed across, cold moonlight pouring in
            FrameBox(Get("Int_Glass"), alongX, edge, mid - 0.6f, mid + 0.6f, 1.0f, 2.3f, 0.01f);
            var planks = Get("Int_Planks");
            float inner = -outward * (WT / 2 + 0.03f);
            foreach (float y in new[] { 1.25f, 1.65f, 2.05f })
            {
                if (alongX) planks.Box(new Vector3(mid - 0.75f, y, edge + inner - 0.015f), new Vector3(mid + 0.75f, y + 0.16f, edge + inner + 0.015f));
                else planks.Box(new Vector3(edge + inner - 0.015f, y, mid - 0.75f), new Vector3(edge + inner + 0.015f, y + 0.16f, mid + 0.75f));
            }
            Vector3 n = alongX ? new Vector3(0, 0, outward) : new Vector3(outward, 0, 0);
            Vector3 c = alongX ? new Vector3(mid, 1.65f, edge) : new Vector3(edge, 1.65f, mid);
            Vector3 from = c + n * 2.2f + Vector3.up * 1.4f;
            MakeLight("MoonWindow", lightsRoot, LightType.Spot, from, Quaternion.LookRotation(-n * 1.0f + Vector3.down * 0.55f),
                new Color(0.55f, 0.65f, 1f), 700f, 11f, 48f, windowCount++ % 3 == 0);
        }

        // ---------------------------------------------------------------- props
        static GameObject Furn(char room, string id, float x, float z, float yaw, float size, bool collide = true, bool byHeight = true, float y = 0f)
        {
            var go = PHSpawn(id, rooms.TryGetValue(room, out var r) ? r : props, new Vector3(x, y, z), yaw, size, byHeight);
            if (collide) AddBox(go);
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
            return go;
        }

        static GameObject FurnOn(char room, string id, float x, float z, float yaw, float size, bool byHeight = true)
        {
            Physics.SyncTransforms();
            float y = Surface(x, z).y;
            return Furn(room, id, x, z, yaw, size, false, byHeight, y);
        }

        static void Hide(char room, float x, float z, float yaw)
        {
            var go = Furn(room, "GothicCabinet_01", x, z, yaw, 1.95f);
            GameObjectUtility.SetStaticEditorFlags(go, 0);
            var spot = go.AddComponent<HidingSpot>();
            Vector3 f = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
            spot.viewPoint = Empty("ViewPoint", go.transform, new Vector3(x, 1.58f, z) + f * 0.05f, Quaternion.LookRotation(f)).transform;
            spot.exitPoint = Empty("ExitPoint", go.transform, new Vector3(x, 0.05f, z) + f * 0.95f, Quaternion.LookRotation(f)).transform;
        }

        static void Furnish()
        {
            // kitchen
            Furn('K', "dining_table", 5f, 31.5f, 0f, 0.78f);
            FurnOn('K', "russian_food_cans_01", 5f, 31.5f, 30f, 0.15f);
            Furn('K', "steel_frame_shelves_01", 2f, 35.3f, 180f, 1.9f);
            Furn('K', "drawer_cabinet", 8f, 35.4f, 180f, 0.9f);
            Furn('K', "wooden_crate_01", 13.5f, 34.6f, 15f, 0.6f);
            Furn('K', "trashbag", 1f, 28f, 0f, 0.6f, false);
            Furn('K', "cardboard_box_01", 12.5f, 28.2f, 40f, 0.45f);
            Hide('K', 10.5f, 35.3f, 180f);
            // pantry
            Furn('P', "steel_frame_shelves_01", 20.4f, 28.6f, 270f, 1.9f);
            Furn('P', "russian_food_cans_01", 15.8f, 35.1f, 0f, 0.15f, false);
            Furn('P', "old_military_crate", 19.8f, 35.2f, 0f, 0.5f);
            // lab (Crazy Takas sleeps here)
            Furn('L', "metal_office_desk", 24f, 35.2f, 180f, 0.78f);
            FurnOn('L', "chemistry_set", 24f, 35.2f, 180f, 0.3f);
            Furn('L', "metal_office_desk", 33f, 35.2f, 180f, 0.78f);
            FurnOn('L', "industrial_microscope", 33.6f, 35.2f, 180f, 0.45f);
            FurnOn('L', "old_gas_mask", 32.6f, 35.0f, 160f, 0.18f, false);
            Furn('L', "wheelchair_01", 27f, 29f, 45f, 1.0f);
            Furn('L', "old_bed_frame", 30f, 30.6f, 90f, 0.6f);
            Furn('L', "medical_box", 22f, 28f, 30f, 0.3f);
            Furn('L', "steel_frame_shelves_01", 38.4f, 29.4f, 270f, 1.9f);
            Furn('L', "metal_tool_chest", 22.2f, 33f, 90f, 1.0f);
            // bedroom
            Furn('B', "GothicBed_01", 45.4f, 33.5f, 270f, 1.3f);
            Furn('B', "GothicCommode_01", 47.3f, 31f, 270f, 0.9f);
            Furn('B', "ornate_mirror_01", 39.15f, 34f, 90f, 1.1f, false, true, 0.9f);
            Hide('B', 41.2f, 35.3f, 180f);
            // bathroom
            Furn('R', "ornate_mirror_01", 47.85f, 27f, 270f, 0.9f, false, true, 1.0f);
            Furn('R', "medical_box", 47.2f, 24.6f, 300f, 0.3f);
            Furn('R', "trashbag", 43f, 29.2f, 0f, 0.55f, false);
            // dining
            Furn('D', "dining_table", 7.5f, 19.5f, 90f, 0.78f);
            foreach (var (x, z, yaw) in new[] { (6.3f, 18.6f, 0f), (8.7f, 18.6f, 0f), (6.3f, 20.4f, 180f), (8.7f, 20.4f, 180f), (4.6f, 19.5f, 90f) })
                Furn('D', "dining_chair_02", x, z, yaw, 0.95f);
            Furn('D', "vintage_grandfather_clock_01", 14.5f, 16f, 270f, 2.1f);
            Furn('D', "GothicCommode_01", 3f, 23.4f, 180f, 0.9f);
            Hide('D', 0.6f, 21f, 90f);
            // library
            foreach (float x in new[] { 20f, 22.5f, 25f, 27.5f, 30f })
                Furn('Y', "wooden_bookshelf_worn", x, 23.5f, 180f, 2.2f);
            foreach (float x in new[] { 21f, 24f })
                Furn('Y', "wooden_bookshelf_worn", x, 15.5f, 0f, 2.2f);
            Furn('Y', "ArmChair_01", 28.2f, 17.6f, 200f, 1.0f);
            Furn('Y', "gothic_coffee_table", 26.6f, 18.5f, 0f, 0.47f);
            Furn('Y', "Rockingchair_01", 31f, 21f, 250f, 1.05f);
            Hide('Y', 32.4f, 21.6f, 270f);
            // study
            Furn('S', "metal_office_desk", 42f, 22.6f, 180f, 0.78f);
            Furn('S', "drawer_cabinet", 47.4f, 19f, 270f, 0.9f);
            FurnOn('S', "Television_01", 47.4f, 19f, 270f, 0.5f);
            Furn('S', "ArmChair_01", 44f, 18f, 90f, 1.0f);
            Furn('S', "wooden_bookshelf_worn", 38f, 23.5f, 180f, 2.2f);
            Furn('S', "old_military_crate", 46f, 16f, 10f, 0.5f);
            Hide('S', 47.4f, 23f, 270f);
            // lounge
            Furn('W', "Sofa_01", 7.5f, 10.9f, 180f, 0.9f);
            Furn('W', "gothic_coffee_table", 7.5f, 8.5f, 0f, 0.47f);
            Furn('W', "ArmChair_01", 4f, 7.5f, 60f, 1.0f);
            Furn('W', "drawer_cabinet", 0.6f, 7.5f, 90f, 0.9f);
            FurnOn('W', "Television_01", 0.6f, 7.5f, 90f, 0.5f);
            Furn('W', "Rockingchair_01", 12f, 4.6f, 300f, 1.05f);
            Hide('W', 14.4f, 11f, 270f);
            // grand hall
            Furn('G', "vintage_grandfather_clock_01", 25.6f, 11.6f, 180f, 2.1f);
            Furn('G', "Sofa_01", 16.6f, 9f, 90f, 0.9f);
            Furn('G', "ArmChair_01", 16.8f, 5.4f, 90f, 1.0f);
            Furn('G', "gothic_coffee_table", 19f, 7.5f, 0f, 0.47f);
            Furn('G', "ornate_mirror_01", 32.85f, 10.5f, 270f, 1.2f, false, true, 0.9f);
            // parlor
            Furn('A', "GothicCommode_01", 40f, 11.5f, 180f, 0.9f);
            Furn('A', "Sofa_01", 36.4f, 10f, 90f, 0.9f);
            Furn('A', "ArmChair_01", 44f, 6f, 300f, 1.0f);
            Furn('A', "Rockingchair_01", 38f, 4.4f, 20f, 1.05f);
            Hide('A', 47.4f, 6.5f, 270f);
            // hallway / corridors: junk
            Furn('H', "wooden_crate_01", 3f, 0.6f, 10f, 0.6f);
            Furn('H', "cardboard_box_01", 12f, 0.6f, 70f, 0.45f);
            Furn('H', "trashbag", 35f, 0.6f, 0f, 0.6f, false);
            Furn('H', "old_military_crate", 45f, 0.6f, 0f, 0.5f);
            Hide('H', 18f, 0.55f, 0f);
            Furn('C', "wheelchair_01", 11f, 12.7f, 90f, 1.0f);
            Furn('C', "metal_tool_chest", 20f, 26.5f, 180f, 1.0f);
            Furn('C', "cardboard_box_01", 38f, 24.5f, 20f, 0.45f);
            Furn('C', "wooden_crate_01", 47.3f, 14.4f, 0f, 0.6f);
        }

        static void MakeGenerator(string label, Vector3 pos, float yaw, char room)
        {
            var go = PHSpawn("portable_generator", rooms[room], pos, yaw, 0.7f);
            go.name = label;
            AddBox(go);
            var g = go.AddComponent<Generator>();
            g.label = label;
            WorldBounds(go, out var b);
            g.statusLight = MakeLight("StatusLight", go.transform, LightType.Point, new Vector3(b.center.x, b.max.y + 0.08f, b.center.z),
                Quaternion.identity, new Color(1f, 0.15f, 0.05f), 3f, 1.6f);
            Prim(PrimitiveType.Sphere, "StatusLamp", go.transform, new Vector3(b.center.x, b.max.y + 0.03f, b.center.z), Vector3.one * 0.04f, Mat("Lamp_Red"));
            gens.Add(g);
        }

        static void CeilingLamp(char room, float x, float z, bool chandelier, bool shadow)
        {
            float h = chandelier ? 1.1f : 0.55f;
            var model = PHSpawn(chandelier ? "Chandelier_02" : "caged_hanging_light", lightsRoot, new Vector3(x, WH - h, z), Random.Range(0f, 90f), h);
            foreach (var r in model.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            float ly = WH - h + (chandelier ? 0.35f : 0.12f);
            var bulb = Prim(PrimitiveType.Sphere, "Bulb", model.transform, new Vector3(x, ly, z), Vector3.one * 0.09f, Mat("Bulb"));
            var l = MakeLight("Lamp", model.transform, LightType.Point, new Vector3(x, ly - 0.08f, z), Quaternion.identity,
                new Color(1f, 0.72f, 0.42f), chandelier ? 1300f : 650f, chandelier ? 12f : 9f, 0f, shadow);
            var pl = model.AddComponent<PoweredLight>();
            pl.lamp = l;
            pl.bulb = bulb.GetComponent<Renderer>();
            pl.intensity = l.intensity;
            int zone = Zone(room, x, z);
            if (zone < gens.Count) gens[zone].poweredLights.Add(pl);
        }

        static void Candle(Vector3 xz)
        {
            Vector3 p = Surface(xz.x, xz.z);
            var c = Prim(PrimitiveType.Cylinder, "Candle", props, p + Vector3.up * 0.06f, new Vector3(0.045f, 0.06f, 0.045f), Mat("Candle"));
            var l = MakeLight("CandleLight", c.transform, LightType.Point, p + Vector3.up * 0.2f, Quaternion.identity,
                new Color(1f, 0.6f, 0.28f), 40f, 4f);
            l.gameObject.AddComponent<FlickerLight>().amount = 0.3f;
        }

        static void BloodTrail()
        {
            var pts = new[] { (29f, 30f), (28.6f, 28.2f), (28.4f, 26.2f), (27f, 25.4f), (24.5f, 25.6f), (21f, 25.4f), (16.8f, 24.6f), (16.4f, 22f), (45.5f, 33.6f), (8f, 20.5f) };
            foreach (var (x, z) in pts)
                Prim(PrimitiveType.Cube, "Blood", props, new Vector3(x, 0.004f, z), new Vector3(Random.Range(0.3f, 0.9f), 0.006f, Random.Range(0.2f, 0.6f)),
                    Mat("Blood"), Quaternion.Euler(0, Random.Range(0f, 180f), 0));
            // smears on the lab wall
            Prim(PrimitiveType.Cube, "BloodSmear", props, new Vector3(30f, 1.3f, 35.91f), new Vector3(0.9f, 0.7f, 0.01f), Mat("Blood"), Quaternion.Euler(0, 0, 20f));
            Prim(PrimitiveType.Cube, "BloodSmear", props, new Vector3(21.09f, 1.1f, 34f), new Vector3(0.01f, 0.5f, 1.2f), Mat("Blood"), Quaternion.Euler(15f, 0, 0));
        }

        /// <summary>Top of whatever stands at (x, z) (table, commode...) or the floor.</summary>
        static Vector3 Surface(float x, float z)
        {
            if (Physics.Raycast(new Vector3(x, 2.6f, z), Vector3.down, out var hit, 3f, ~0, QueryTriggerInteraction.Ignore))
                return hit.point + Vector3.up * 0.005f;
            return new Vector3(x, 0.005f, z);
        }

        static BatteryPickup MakeBattery(Vector3 p)
        {
            var go = Empty("Battery", props, p, Quaternion.Euler(0, Random.Range(0f, 360f), 0));
            Prim(PrimitiveType.Cylinder, "Cell", go.transform, p + Vector3.up * 0.017f, new Vector3(0.034f, 0.03f, 0.034f), Mat("Battery"),
                go.transform.rotation * Quaternion.Euler(0, 0, 90f));
            var bc = go.AddComponent<BoxCollider>();
            bc.center = new Vector3(0, 0.08f, 0); bc.size = new Vector3(0.3f, 0.2f, 0.3f); bc.isTrigger = true;
            go.AddComponent<NavIgnore>();
            return go.AddComponent<BatteryPickup>();
        }

        static MainKey MakeKey(Transform room, Vector3 p)
        {
            var go = Spawn(M + "MainKey.fbx", room, p + Vector3.up * 0.02f, Random.Range(0f, 360f), 0.12f, false, Mat("Key_Brass"), "MainKey");
            AddBox(go, true, 0.2f);
            go.AddComponent<NavIgnore>();
            MakeLight("KeyGlint", go.transform, LightType.Point, p + Vector3.up * 0.25f, Quaternion.identity, new Color(1f, 0.8f, 0.45f), 12f, 1.3f);
            return go.AddComponent<MainKey>();
        }

        static ExitDoor MakeExitDoor()
        {
            var root = Empty("MainExitDoor", null, new Vector3(24f, 0f, 0f));
            var bc = root.AddComponent<BoxCollider>();
            bc.center = new Vector3(0, 1.45f, 0); bc.size = new Vector3(3f, 2.9f, 0.3f);
            var door = root.AddComponent<ExitDoor>();
            var left = Empty("LeftLeaf", root.transform, new Vector3(22.5f, 0f, 0f)).transform;
            var right = Empty("RightLeaf", root.transform, new Vector3(25.5f, 0f, 0f)).transform;
            Prim(PrimitiveType.Cube, "Leaf", left, new Vector3(23.25f, 1.45f, 0f), new Vector3(1.48f, 2.88f, 0.1f), Mat("Man_Door"));
            Prim(PrimitiveType.Cube, "Leaf", right, new Vector3(24.75f, 1.45f, 0f), new Vector3(1.48f, 2.88f, 0.1f), Mat("Man_Door"));
            foreach (float y in new[] { 0.5f, 1.45f, 2.4f })
            {
                Prim(PrimitiveType.Cube, "Band", left, new Vector3(23.25f, y, 0.06f), new Vector3(1.4f, 0.08f, 0.02f), Mat("Man_Iron"));
                Prim(PrimitiveType.Cube, "Band", right, new Vector3(24.75f, y, 0.06f), new Vector3(1.4f, 0.08f, 0.02f), Mat("Man_Iron"));
            }
            // electronic lock panel above the door
            Prim(PrimitiveType.Cube, "LockPanel", root.transform, new Vector3(24f, 3.02f, 0.12f), new Vector3(0.5f, 0.2f, 0.08f), Mat("Int_Metal"));
            Prim(PrimitiveType.Sphere, "LockLamp", root.transform, new Vector3(24f, 3.02f, 0.17f), Vector3.one * 0.06f, Mat("Lamp_Red"));
            door.indicator = MakeLight("LockLight", root.transform, LightType.Point, new Vector3(24f, 3.0f, 0.35f), Quaternion.identity,
                new Color(0.25f, 0.02f, 0.02f), 4f, 3f);
            door.leftLeaf = left;
            door.rightLeaf = right;
            return door;
        }

        static void MakeTakas(Vector3 pos, float yaw)
        {
            var root = Empty("CrazyTakas", null, pos, Quaternion.Euler(0, yaw, 0));
            var agent = root.AddComponent<NavMeshAgent>();
            agent.radius = 0.35f; agent.height = 1.95f; agent.speed = 1.5f; agent.baseOffset = 0f;
            agent.enabled = false; // TakasAI turns it on once the runtime NavMesh exists
            var cap = root.AddComponent<CapsuleCollider>();
            cap.radius = 0.4f; cap.height = 1.95f; cap.center = new Vector3(0, 0.975f, 0);
            root.AddComponent<NavIgnore>();
            var model = Spawn(M + "CrazyTakas.fbx", root.transform, pos, yaw, 1.98f, true, Mat("Takas_Body"), "TakasModel");
            Vector3 f = root.transform.forward;
            var ai = root.AddComponent<TakasAI>();
            ai.eyes = Empty("Eyes", root.transform, pos + Vector3.up * 1.66f + f * 0.12f, root.transform.rotation).transform;
            ai.faceTarget = Empty("Face", root.transform, pos + Vector3.up * 1.6f + f * 0.1f, root.transform.rotation).transform;
            ai.roamArea = new Bounds(new Vector3(24f, 0.5f, 18f), new Vector3(46f, 2f, 34f));
            var anim = root.AddComponent<TakasAnimator>();
            anim.model = model.transform;
        }
    }
}
