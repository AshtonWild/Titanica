using System.Collections.Generic;
using System.IO;
using TMPro;
using Unity.AI.Navigation;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore.LowLevel;

namespace Titanica
{
    namespace EditorTools
    {
    /// <summary>Builds the Battlefield scene, the placeholder rigs, and the wave assets. Menu: Titanica/Build Battlefield.</summary>
    public static class BattlefieldSetup
    {
        const string ScenePath = "Assets/Scenes/Battlefield.unity";
        const string NavPath = "Assets/Scenes/Battlefield/NavMesh-Ground.asset";

        static readonly Color Parchment = new Color(0.953f, 0.902f, 0.816f);
        static readonly Color Gold = new Color(0.894f, 0.765f, 0.416f);
        static readonly Color Ink = new Color(0.078f, 0.055f, 0.039f);
        static readonly Color Blood = new Color(0.62f, 0.106f, 0.106f);

        [MenuItem("Titanica/Build Battlefield")]
        public static void Build()
        {
            EnsureFolder("Assets/Materials");
            EnsureFolder("Assets/Prefabs");
            EnsureFolder("Assets/Data");
            EnsureFolder("Assets/Data/Waves");
            EnsureFolder("Assets/UI");
            EnsureFolder("Assets/Fonts");
            EnsureFolder("Assets/Scenes");
            EnsureFolder("Assets/Scenes/Battlefield");

            // The castle, giant and mountain packs ship Built-in shaders. URP would draw them magenta.
            UrpMaterialFix.FixAll();

            EnsureTmp();
            TMP_FontAsset display = LoadOrCreateFont(true);
            TMP_FontAsset body = LoadOrCreateFont(false);
            if (display == null || body == null)
            {
                Debug.LogError("Battlefield setup stopped: could not build the TMP fonts in Assets/Fonts.");
                return;
            }

            StyleFont(display, 0.28f);
            StyleFont(body, 0.18f);
            Material shadowMat = ShadowMaterial(display);

            // White tint: the texture already carries the greens. Tinting it too made the field nearly black.
            Material grass = Lit("Assets/Materials/Grass.mat", Color.white, 0.06f);
            grass.SetTexture("_BaseMap", GrassTexture());
            grass.SetTextureScale("_BaseMap", new Vector2(160f, 160f));
            Material skin = Lit("Assets/Materials/Skin.mat", new Color(0.84f, 0.71f, 0.54f), 0.2f);
            Material cloth = Lit("Assets/Materials/Cloth.mat", new Color(0.24f, 0.29f, 0.38f), 0.15f);
            Material bone = Lit("Assets/Materials/Bone.mat", new Color(0.85f, 0.83f, 0.76f), 0.25f);
            Material boneDark = Lit("Assets/Materials/BoneDark.mat", new Color(0.62f, 0.58f, 0.5f), 0.2f);
            Material horse = Lit("Assets/Materials/Horse.mat", new Color(0.42f, 0.26f, 0.15f), 0.18f);
            Material horseDark = Lit("Assets/Materials/HorseDark.mat", new Color(0.24f, 0.15f, 0.09f), 0.12f);
            Material rider = Lit("Assets/Materials/Rider.mat", new Color(0.48f, 0.18f, 0.16f), 0.16f);
            Material titanBody = Lit("Assets/Materials/TitanBody.mat", new Color(0.43f, 0.36f, 0.29f), 0.22f);
            PhysicsMaterial bounce = BounceMaterial();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            const string Animals = "Assets/ithappy/Animals_FREE/Prefabs/";
            Enemy chicken = BuildAssetEnemy("Chicken", Animals + "Chicken_001.prefab", bounce, 1.6f, 16f, 0f, 3.4f, 1.0f, 0.28f, 0.7f);
            Enemy kitty = BuildAssetEnemy("Kitty", Animals + "Kitty_001.prefab", bounce, 1.7f, 14f, 0f, 3.3f, 0.95f, 0.26f, 0.6f);
            Enemy penguin = BuildAssetEnemy("Pinguin", Animals + "Pinguin_001.prefab", bounce, 1.5f, 16f, 0f, 3.4f, 1.0f, 0.28f, 0.75f);
            Enemy dog = BuildAssetEnemy("Dog", Animals + "Dog_001.prefab", bounce, 2.0f, 24f, 0f, 3.6f, 1.05f, 0.35f, 1.0f);
            Enemy deer = BuildAssetEnemy("Deer", Animals + "Deer_001.prefab", bounce, 2.1f, 34f, 0f, 4.0f, 1.15f, 0.4f, 1.4f);
            Enemy horseAnimal = BuildAssetEnemy("Horse", Animals + "Horse_001.prefab", bounce, 2.1f, 50f, 0f, 5.0f, 1.25f, 0.55f, 1.8f);
            Enemy tiger = BuildAssetEnemy("Tiger", Animals + "Tiger_001.prefab", bounce, 2.0f, 40f, 0f, 4.2f, 1.05f, 0.45f, 1.2f);

            Enemy warrior = BuildSkeleton("SkeletonWarrior", "Skeleton_Warrior", bounce, "Skeleton_Blade", "Skeleton_Shield_Large_A");
            Enemy rogue = BuildSkeleton("SkeletonRogue", "Skeleton_Rogue", bounce, "Skeleton_Axe", "Skeleton_Shield_Small_A");
            Enemy mage = BuildSkeleton("SkeletonMage", "Skeleton_Mage", bounce, "Skeleton_Staff", null);
            Enemy minion = BuildSkeleton("SkeletonMinion", "Skeleton_Minion", bounce, "Skeleton_Blade", "Skeleton_Shield_Small_B");
            Enemy werewolf = BuildMonster("Werewolf", "Monster26_FreeTrial/Prefab/Monster26_01", bounce, 6.6f, 26f, 0f, 3.2f, 1f, 0.35f, 1.8f, 1.1f, 0);
            Enemy golem = BuildMonster("Golem", "Monster35_FreeTrial/Prefab/Monster35_01", bounce, 2.3f, 60f, 14f, 4.6f, 1.6f, 0.6f, 2.4f, 1.5f, 3);

            WaveDefinition[] waves =
            {
                Wave("Wave01", "THE FIELD STIRS", 0.42f, Group(minion, 6, false)),
                Wave("Wave02", "MORE OF THEM", 0.36f, Group(minion, 5, false), Group(rogue, 4, false)),
                Wave("Wave03", "THE PACK HUNTS", 0.5f, Group(minion, 4, false), Group(werewolf, 2, false)),
                Wave("Wave04", "THEY BROUGHT STEEL", 0.34f, Group(warrior, 4, false), Group(rogue, 4, false)),
                Boss(Wave("Wave05", "THE EARTH GOLEM RISES", 0.6f, Group(minion, 6, false), Group(mage, 2, false))),
                Wave("Wave06", "THE CHARGE", 0.3f, Group(warrior, 5, false), Group(mage, 3, false), Group(werewolf, 2, false)),
                Wave("Wave07", "THE DEAD RISE", 0.16f, Group(warrior, 4, true), Group(minion, 4, true), Group(rogue, 3, true), Group(mage, 3, true)),
                Wave("Wave08", "FANG AND STONE", 0.35f, Group(werewolf, 4, false), Group(golem, 2, false), Group(rogue, 4, false)),
                Wave("Wave09", "THE MOUNTAIN WALKS", 0.4f, Group(golem, 2, false), Group(minion, 6, false), Group(werewolf, 2, false)),
                Boss(Wave("Wave10", "EVERYTHING AT ONCE", 0.24f, Group(minion, 4, false), Group(warrior, 4, false), Group(rogue, 3, false), Group(mage, 3, false), Group(werewolf, 3, false), Group(golem, 1, false)))
            };

            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.name = "Ground";
            ground.transform.position = new Vector3(0f, -0.5f, 0f);
            ground.transform.localScale = new Vector3(GroundSize, 1f, GroundSize);
            ground.GetComponent<Renderer>().sharedMaterial = grass;

            Transform gate = BuildCastle();
            int mountains = BuildMountains();
            int natureCount = ScatterTrees() + ScatterRocks();
            PlaceLooseWeapons();
            int herd = PlaceHerd(chicken, kitty, penguin, dog, deer, horseAnimal, tiger);

            // Bake only the playable field. The mountain slopes and the castle roof need no routes.
            var surface = ground.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.Volume;
            surface.center = new Vector3(0f, 10f, 0f);
            surface.size = new Vector3(FieldHalf * 2f + 30f, 40f, FieldHalf * 2f + 30f);
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;

            TitanController titan = BuildTitan(titanBody);
            var modifier = titan.gameObject.AddComponent<NavMeshModifier>();
            modifier.ignoreFromBuild = true;
            modifier.applyToChildren = true;
            BattleCamera camera = BuildCamera(titan.transform);
            BuildSun();
            BuildSky();
            BuildVolume();
            DustCloud dust = BuildDust();
            titan.dust = dust;
            titan.battleCamera = camera;

            var systems = new GameObject("Systems");
            var waveManager = systems.AddComponent<WaveManager>();
            waveManager.titan = titan.transform;
            waveManager.waves = new List<WaveDefinition>(waves);
            waveManager.spawnRadius = 60f;
            waveManager.breakSeconds = 5f;
            waveManager.firstDelay = 2f;
            waveManager.spawnPoints = gate != null ? new[] { gate } : new Transform[0];
            // Pip's tutorial opens the gates.
            waveManager.waitForBegin = true;
            waveManager.werewolfPrefab = werewolf;
            // The earth golem boss: the floating-rock golem from the monster pack, with its own idle and walk.
            // Its mesh must be readable: flicked-off parts are cut out of it at runtime.
            if (AssetImporter.GetAtPath("Assets/Stylized3DMonster/Monster36_FreeTrial/Monster36.fbx") is ModelImporter golemImporter && !golemImporter.isReadable)
            {
                golemImporter.isReadable = true;
                golemImporter.SaveAndReimport();
            }
            waveManager.earthGolemModel = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Stylized3DMonster/Monster36_FreeTrial/Prefab/Monster36_01.prefab");
            waveManager.earthGolemAnimator = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/Stylized3DMonster/Monster36_FreeTrial/Anim/Monster36_AC.controller");
            if (waveManager.earthGolemModel == null)
                Debug.LogWarning("Monster36 (earth golem) not found. Import the Stylized 3D Monster pack.");

            new GameObject("GoreFX").AddComponent<GoreFX>();
            BuildHud(display, body, shadowMat, titan, waveManager, minion);
            BuildOnline(display, body, minion, rogue, warrior, werewolf, golem, tiger);

            EditorSceneManager.SaveScene(scene, ScenePath);
            if (AssetDatabase.LoadAssetAtPath<Object>(NavPath) != null)
                AssetDatabase.DeleteAsset(NavPath);
            surface.BuildNavMesh();
            AssetDatabase.CreateAsset(surface.navMeshData, NavPath);
            EditorSceneManager.SaveScene(scene);

            PutSceneFirst();
            IncludeRuntimeShaders();
            AssetDatabase.SaveAssets();

            var path = new NavMeshPath();
            Vector3 from = gate != null ? gate.position : new Vector3(0f, 0f, 24f);
            NavMesh.SamplePosition(from, out var startHit, 4f, NavMesh.AllAreas);
            NavMesh.SamplePosition(Vector3.zero, out var endHit, 4f, NavMesh.AllAreas);
            bool routed = NavMesh.CalculatePath(startHit.position, endHit.position, NavMesh.AllAreas, path);
            if (!routed || path.status != NavMeshPathStatus.PathComplete || surface.navMeshData == null)
                Debug.LogError("NavMesh bake did not produce a complete path across the field. Status: " + path.status);
            else
                Debug.Log("Battlefield ready. NavMesh path from the castle gate is complete. Trees and rocks: " + natureCount + ". Mountains: " + mountains + ". Herd: " + herd + ". Press Play on Assets/Scenes/Battlefield.");
        }

        static Enemy BuildHumanoid(string name, System.Type kind, Material skin, Material cloth, Material trim, float width, float height, float agentRadius, float agentHeight, bool skull, PhysicsMaterial bounce)
        {
            var root = new GameObject(name);
            var placeholders = new GameObject("Placeholders").transform;
            placeholders.SetParent(root.transform, false);

            Built hips = Bone(placeholders, "Hips", new Vector3(0f, 0.9f * height, 0f), new Vector3(0f, 0f, 0f), new Vector3(0.32f * width, 0.2f * height, 0.2f * width), false, cloth, null, 1.4f, bounce);
            Built spine = Bone(hips.Transform, "Spine", new Vector3(0f, 0.16f * height, 0f), new Vector3(0f, 0.11f * height, 0f), new Vector3(0.26f * width, 0.2f * height, 0.18f * width), false, skin, hips.Body, 0.7f, bounce);
            Built chest = Bone(spine.Transform, "Chest", new Vector3(0f, 0.22f * height, 0f), new Vector3(0f, 0.12f * height, 0f), new Vector3(0.4f * width, 0.24f * height, 0.2f * width), false, cloth, spine.Body, 1f, bounce);
            Built head = Bone(chest.Transform, "Head", new Vector3(0f, 0.24f * height, 0f), new Vector3(0f, 0.15f * height, 0f), Vector3.one * (skull ? 0.16f : 0.13f) * Mathf.Max(width, 0.85f), true, skull ? trim : skin, chest.Body, 0.55f, bounce);
            Limb(chest.Transform, "L", -1f, width, height, skin, chest.Body, bounce);
            Limb(chest.Transform, "R", 1f, width, height, skin, chest.Body, bounce);
            Leg(hips.Transform, "L", -1f, width, height, skin, hips.Body, bounce);
            Leg(hips.Transform, "R", 1f, width, height, skin, hips.Body, bounce);

            if (skull)
                Eyes(head.Transform, 0.16f * Mathf.Max(width, 0.85f));

            var agent = root.AddComponent<NavMeshAgent>();
            agent.radius = agentRadius;
            agent.height = agentHeight;
            agent.baseOffset = 0f;
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.HighQualityObstacleAvoidance;
            var animator = root.AddComponent<Animator>();
            animator.applyRootMotion = false;

            var enemy = (Enemy)root.AddComponent(kind);
            enemy.placeholders = placeholders;
            string path = "Assets/Prefabs/" + name + ".prefab";
            ReplaceAsset(path);
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return prefab.GetComponent<Enemy>();
        }

        static void Limb(Transform chest, string side, float sign, float width, float height, Material mat, Rigidbody connected, PhysicsMaterial bounce)
        {
            Built upper = Bone(chest, "UpperArm." + side, new Vector3(sign * 0.22f * width, 0.08f * height, 0f), new Vector3(0f, -0.14f * height, 0f), new Vector3(0.1f * width, 0.26f * height, 0.1f * width), false, mat, connected, 0.35f, bounce);
            Bone(upper.Transform, "LowerArm." + side, new Vector3(0f, -0.28f * height, 0f), new Vector3(0f, -0.13f * height, 0f), new Vector3(0.08f * width, 0.24f * height, 0.08f * width), false, mat, upper.Body, 0.22f, bounce);
        }

        static void Leg(Transform hips, string side, float sign, float width, float height, Material mat, Rigidbody connected, PhysicsMaterial bounce)
        {
            Built upper = Bone(hips, "UpperLeg." + side, new Vector3(sign * 0.1f * width, -0.08f * height, 0f), new Vector3(0f, -0.18f * height, 0f), new Vector3(0.12f * width, 0.34f * height, 0.12f * width), false, mat, connected, 0.45f, bounce);
            Bone(upper.Transform, "LowerLeg." + side, new Vector3(0f, -0.36f * height, 0f), new Vector3(0f, -0.2f * height, 0f), new Vector3(0.1f * width, 0.38f * height, 0.1f * width), false, mat, upper.Body, 0.28f, bounce);
        }

        static Enemy BuildHorse(PhysicsMaterial bounce, Material hide, Material dark, Material skin, Material cloth)
        {
            var root = new GameObject("HorseRider");
            var placeholders = new GameObject("Placeholders").transform;
            placeholders.SetParent(root.transform, false);

            Built body = Bone(placeholders, "Body", new Vector3(0f, 1.05f, 0f), new Vector3(0f, 0.02f, 0f), new Vector3(0.42f, 0.46f, 1.2f), false, hide, null, 2.4f, bounce);
            Built neck = Bone(body.Transform, "Neck", new Vector3(0f, 0.24f, 0.5f), new Vector3(0f, 0.1f, 0.12f), new Vector3(0.16f, 0.28f, 0.28f), false, hide, body.Body, 0.5f, bounce);
            Bone(neck.Transform, "Head", new Vector3(0f, 0.16f, 0.22f), new Vector3(0f, 0.06f, 0.1f), new Vector3(0.16f, 0.16f, 0.28f), false, dark, neck.Body, 0.4f, bounce);
            HorseLeg(body.Transform, "FL", new Vector3(-0.14f, -0.2f, 0.4f), dark, body.Body, bounce);
            HorseLeg(body.Transform, "FR", new Vector3(0.14f, -0.2f, 0.4f), dark, body.Body, bounce);
            HorseLeg(body.Transform, "BL", new Vector3(-0.14f, -0.2f, -0.38f), dark, body.Body, bounce);
            HorseLeg(body.Transform, "BR", new Vector3(0.14f, -0.2f, -0.38f), dark, body.Body, bounce);

            Built hips = Bone(body.Transform, "RiderHips", new Vector3(0f, 0.32f, -0.08f), Vector3.zero, new Vector3(0.22f, 0.16f, 0.16f), false, cloth, body.Body, 0.5f, bounce);
            Built chest = Bone(hips.Transform, "Chest", new Vector3(0f, 0.2f, 0f), new Vector3(0f, 0.08f, 0f), new Vector3(0.26f, 0.18f, 0.14f), false, cloth, hips.Body, 0.4f, bounce);
            Bone(chest.Transform, "Head", new Vector3(0f, 0.2f, 0f), new Vector3(0f, 0.1f, 0f), Vector3.one * 0.1f, true, skin, chest.Body, 0.3f, bounce);
            Built armL = Bone(chest.Transform, "UpperArm.L", new Vector3(-0.16f, 0.04f, 0f), new Vector3(0f, -0.1f, 0f), new Vector3(0.07f, 0.18f, 0.07f), false, skin, chest.Body, 0.2f, bounce);
            Bone(armL.Transform, "LowerArm.L", new Vector3(0f, -0.2f, 0f), new Vector3(0f, -0.09f, 0f), new Vector3(0.06f, 0.16f, 0.06f), false, skin, armL.Body, 0.12f, bounce);
            Built armR = Bone(chest.Transform, "UpperArm.R", new Vector3(0.16f, 0.04f, 0f), new Vector3(0f, -0.1f, 0f), new Vector3(0.07f, 0.18f, 0.07f), false, skin, chest.Body, 0.2f, bounce);
            Bone(armR.Transform, "LowerArm.R", new Vector3(0f, -0.2f, 0f), new Vector3(0f, -0.09f, 0f), new Vector3(0.06f, 0.16f, 0.06f), false, skin, armR.Body, 0.12f, bounce);

            var agent = root.AddComponent<NavMeshAgent>();
            agent.radius = 0.6f;
            agent.height = 1.8f;
            agent.baseOffset = 0f;
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.HighQualityObstacleAvoidance;
            root.AddComponent<Animator>().applyRootMotion = false;
            var enemy = root.AddComponent<HorseRider>();
            enemy.placeholders = placeholders;

            const string path = "Assets/Prefabs/HorseRider.prefab";
            ReplaceAsset(path);
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return prefab.GetComponent<HorseRider>();
        }

        static void HorseLeg(Transform body, string name, Vector3 socket, Material mat, Rigidbody connected, PhysicsMaterial bounce)
        {
            Built upper = Bone(body, "UpperLeg." + name, socket, new Vector3(0f, -0.18f, 0f), new Vector3(0.1f, 0.34f, 0.1f), false, mat, connected, 0.3f, bounce);
            Bone(upper.Transform, "LowerLeg." + name, new Vector3(0f, -0.36f, 0f), new Vector3(0f, -0.18f, 0f), new Vector3(0.08f, 0.34f, 0.08f), false, mat, upper.Body, 0.18f, bounce);
        }

        struct Built
        {
            public Transform Transform;
            public Rigidbody Body;
        }

        static Built Bone(Transform parent, string name, Vector3 localPos, Vector3 center, Vector3 size, bool sphere, Material mat, Rigidbody connected, float mass, PhysicsMaterial bounce)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;

            if (sphere)
            {
                var col = go.AddComponent<SphereCollider>();
                col.center = center;
                col.radius = size.x;
                col.sharedMaterial = bounce;
            }
            else
            {
                var col = go.AddComponent<BoxCollider>();
                col.center = center;
                col.size = size;
                col.sharedMaterial = bounce;
            }

            var body = go.AddComponent<Rigidbody>();
            body.mass = mass;
            body.isKinematic = true;
            body.useGravity = true;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            body.maxDepenetrationVelocity = 2.5f;

            if (connected != null)
            {
                var joint = go.AddComponent<CharacterJoint>();
                joint.connectedBody = connected;
                joint.anchor = Vector3.zero;
                joint.axis = Vector3.up;
                joint.swingAxis = Vector3.right;
                joint.enableCollision = false;
                joint.enableProjection = true;
                joint.projectionDistance = 0.08f;
                joint.projectionAngle = 15f;
                SoftJointLimit low = joint.lowTwistLimit;
                low.limit = -40f;
                joint.lowTwistLimit = low;
                SoftJointLimit high = joint.highTwistLimit;
                high.limit = 40f;
                joint.highTwistLimit = high;
                SoftJointLimit swing = joint.swing1Limit;
                swing.limit = 75f;
                joint.swing1Limit = swing;
                SoftJointLimit swing2 = joint.swing2Limit;
                swing2.limit = 45f;
                joint.swing2Limit = swing2;
            }

            PrimitiveType shape = sphere ? PrimitiveType.Sphere : PrimitiveType.Cube;
            var visual = GameObject.CreatePrimitive(shape);
            Object.DestroyImmediate(visual.GetComponent<Collider>());
            visual.name = "Mesh";
            visual.transform.SetParent(go.transform, false);
            visual.transform.localPosition = center;
            visual.transform.localScale = sphere ? Vector3.one * (size.x * 2f) : size;
            visual.GetComponent<Renderer>().sharedMaterial = mat;
            return new Built { Transform = go.transform, Body = body };
        }

        static void Eyes(Transform head, float radius)
        {
            var ink = Lit("Assets/Materials/Ink.mat", new Color(0.09f, 0.07f, 0.06f), 0.4f);
            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1f : 1f;
                var eye = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Object.DestroyImmediate(eye.GetComponent<Collider>());
                eye.name = i == 0 ? "Eye.L" : "Eye.R";
                eye.transform.SetParent(head, false);
                eye.transform.localPosition = new Vector3(side * radius * 0.42f, radius * 0.35f, radius * 0.75f);
                eye.transform.localScale = Vector3.one * (radius * 0.28f);
                eye.GetComponent<Renderer>().sharedMaterial = ink;
            }
        }

        const string GiantPrefab = "Assets/Rallba/Realistic 3D Giant Character/Prefabs/Giant.prefab";
        const string HandPrefab = "Assets/SimpleHands/Prefabs/WhiteHand.prefab";
        const float GiantHeight = 7.6f;

        static TitanController BuildTitan(Material fallbackBody)
        {
            var root = new GameObject("Titan");
            root.transform.position = new Vector3(0f, 0f, -10f);

            // Two copies of the giant. The player sees one with the head folded away; the real arms carry the hands.
            // The other draws only a shadow, so the ground still shows the whole giant.
            GameObject visible = Giant(root.transform, "GiantModel", ShadowCastingMode.Off);
            GameObject shadow = Giant(root.transform, "GiantShadow", ShadowCastingMode.ShadowsOnly);
            Renderer bodyRenderer = null;
            if (visible != null)
            {
                var body = root.AddComponent<GiantBody>();
                body.rigs = shadow != null ? new[] { visible.transform, shadow.transform } : new[] { visible.transform };
                bodyRenderer = visible.GetComponentInChildren<SkinnedMeshRenderer>();
            }
            else
            {
                var capsule = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                capsule.name = "Body";
                capsule.transform.SetParent(root.transform, false);
                capsule.transform.localScale = new Vector3(2.8f, 3.2f, 2.8f);
                capsule.transform.localPosition = new Vector3(0f, 3.2f, 0f);
                capsule.GetComponent<Renderer>().sharedMaterial = fallbackBody;
                Object.DestroyImmediate(capsule.GetComponent<Collider>());
                bodyRenderer = capsule.GetComponent<Renderer>();
            }

            Material skin = HandSkin();
            Transform leftRest = Anchor(root.transform, "LeftRest", new Vector3(-1.9f, 3.3f, 1.3f));
            Transform rightRest = Anchor(root.transform, "RightRest", new Vector3(1.9f, 3.3f, 1.3f));
            TitanHand left = Hand(root.transform, "LeftHand", leftRest, skin, false);
            TitanHand right = Hand(root.transform, "RightHand", rightRest, skin, true);

            var controller = root.AddComponent<CharacterController>();
            controller.height = 7.2f;
            controller.radius = 1.3f;
            controller.center = new Vector3(0f, 3.6f, 0f);
            controller.skinWidth = 0.08f;
            controller.stepOffset = 0.6f;
            controller.slopeLimit = 50f;

            var titan = root.AddComponent<TitanController>();
            titan.leftHand = left;
            titan.rightHand = right;
            // The giant's real arms reach about four metres, with a bow and a squat for the ground.
            titan.handReach = 4.1f;
            if (visible != null)
                root.AddComponent<GiantArms>();
            titan.bodyRenderer = bodyRenderer;
            titan.maxHealth = 100f;
            titan.moveSpeed = 9f;
            titan.fieldHalfExtent = FieldHalf;

            const string path = "Assets/Prefabs/Titan.prefab";
            ReplaceAsset(path);
            PrefabUtility.SaveAsPrefabAssetAndConnect(root, path, InteractionMode.AutomatedAction);
            return root.GetComponent<TitanController>();
        }

        // ---------- Online ----------

        /// <summary>The menu, the NetGame hub and the mage player. The NetworkManager itself is made at runtime by NetBoot.</summary>
        static void BuildOnline(TMP_FontAsset display, TMP_FontAsset body, Enemy minion, Enemy rogue, Enemy warrior, Enemy werewolf, Enemy golem, Enemy tiger)
        {
            GameObject mage = BuildMagePrefab();

            var hub = new GameObject("NetGame");
            hub.AddComponent<NetworkObject>();
            var game = hub.AddComponent<NetGame>();
            game.unitPrefabs = new[] { minion, rogue, warrior, warrior, werewolf, golem };
            game.magePrefab = mage;
            const string hubPath = "Assets/Prefabs/NetGame.prefab";
            ReplaceAsset(hubPath);
            GameObject hubPrefab = PrefabUtility.SaveAsPrefabAsset(hub, hubPath);
            Object.DestroyImmediate(hub);

            var boot = new GameObject("NetBoot").AddComponent<NetBoot>();
            boot.netGamePrefab = hubPrefab;
            boot.magePrefab = mage;
            boot.displayFont = display;
            boot.bodyFont = body;

            // The living title screen: the giant against a tiger and five minions, behind the menu.
            var title = boot.gameObject.AddComponent<TitleScene>();
            title.tigerPrefab = tiger;
            title.minionPrefab = minion;
        }

        static GameObject BuildMagePrefab()
        {
            var root = new GameObject("Mage");
            var controller = root.AddComponent<CharacterController>();
            controller.height = 2f;
            controller.radius = 0.42f;
            controller.center = new Vector3(0f, 1.02f, 0f);
            controller.stepOffset = 0.45f;
            controller.slopeLimit = 50f;
            controller.skinWidth = 0.05f;

            var modelRoot = new GameObject("Model").transform;
            modelRoot.SetParent(root.transform, false);
            Transform tip = null;
            GameObject model = LoadModel(KayKitCharacters + "Skeleton_Mage.fbx");
            if (model != null)
            {
                model.transform.SetParent(modelRoot, false);
                model.transform.localScale = Vector3.one * 1.15f;
                StripDemoDrivers(model);
                foreach (Animator anim in model.GetComponentsInChildren<Animator>(true))
                    Object.DestroyImmediate(anim);
                LiftFeet(model);

                Transform slot = FindNamed(model.transform, "handslot.r");
                AttachWeapon(model.transform, "handslot.r", KayKitWeapons + "Skeleton_Staff.fbx");
                if (slot != null && slot.childCount > 0)
                {
                    // The glowing end of the staff: the top of its bounds in the rest pose.
                    Bounds staff = RendererBounds(slot.GetChild(slot.childCount - 1).gameObject);
                    tip = new GameObject("StaffTip").transform;
                    tip.position = staff.center + Vector3.up * staff.extents.y;
                    tip.SetParent(slot, true);

                    var orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    orb.name = "Orb";
                    Object.DestroyImmediate(orb.GetComponent<Collider>());
                    orb.transform.SetParent(tip, false);
                    orb.transform.localScale = Vector3.one * 0.22f;
                    orb.GetComponent<Renderer>().sharedMaterial = Emissive("Assets/Materials/MageOrb.mat", new Color(0.7f, 0.45f, 1f), 3f);
                }
            }

            root.AddComponent<NetworkObject>();
            var sync = root.AddComponent<NetworkTransform>();
            sync.AuthorityMode = NetworkTransform.AuthorityModes.Owner;
            sync.SyncRotAngleX = false;
            sync.SyncRotAngleZ = false;
            sync.SyncScaleX = false;
            sync.SyncScaleY = false;
            sync.SyncScaleZ = false;
            sync.Interpolate = true;

            var player = root.AddComponent<MagePlayer>();
            player.model = modelRoot;
            player.staffTip = tip;

            const string path = "Assets/Prefabs/Mage.prefab";
            ReplaceAsset(path);
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return prefab;
        }

        static Material Emissive(string path, Color color, float intensity)
        {
            Material mat = Lit(path, color, 0.4f);
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", color * intensity);
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static GameObject Giant(Transform parent, string name, ShadowCastingMode shadows)
        {
            GameObject model = LoadModel(GiantPrefab);
            if (model == null)
                return null;
            model.name = name;
            model.transform.SetParent(parent, false);
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;

            Bounds bounds = RendererBounds(model);
            float scale = GiantHeight / Mathf.Max(0.1f, bounds.size.y);
            model.transform.localScale = Vector3.one * scale;
            bounds = RendererBounds(model);
            model.transform.localPosition = Vector3.up * -(bounds.min.y - parent.position.y);

            foreach (Animator anim in model.GetComponentsInChildren<Animator>(true))
                Object.DestroyImmediate(anim);
            foreach (SkinnedMeshRenderer skinned in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                skinned.shadowCastingMode = shadows;
                skinned.updateWhenOffscreen = true;
            }

            return model;
        }

        static Bounds RendererBounds(GameObject go)
        {
            Renderer[] renderers = go.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0)
                return new Bounds(go.transform.position, Vector3.zero);
            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
                bounds.Encapsulate(renderers[i].bounds);
            return bounds;
        }

        static Material HandSkin()
        {
            var source = AssetDatabase.LoadAssetAtPath<Material>("Assets/SimpleHands/Materials/White-Hand.mat");
            const string path = "Assets/Materials/TitanHandSkin.mat";
            ReplaceAsset(path);
            if (source == null)
                return Lit(path, new Color(0.86f, 0.68f, 0.58f), 0.2f);

            // The pack's hand is cartoon orange. Pull it toward the giant's ruddy skin.
            var mat = new Material(source);
            mat.SetColor("_BaseColor", new Color(0.86f, 0.74f, 0.7f));
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        static Transform Anchor(Transform parent, string name, Vector3 local)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            return go.transform;
        }

        static TitanHand Hand(Transform parent, string name, Transform rest, Material skin, bool rightHand)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = rest.position;

            // The pack's hand points its fingers down -Z with the back of the hand up, and it is a left hand.
            // Turn it to point forward, and mirror it for the right.
            GameObject model = LoadModel(HandPrefab);
            Transform visual = null;
            if (model != null)
            {
                model.name = "Visual";
                model.transform.SetParent(go.transform, false);
                model.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                const float size = 2.7f;
                model.transform.localScale = new Vector3(rightHand ? -size : size, size, size);
                Bounds local = RendererBounds(model);
                model.transform.localPosition = -(local.center - go.transform.position);
                foreach (Renderer r in model.GetComponentsInChildren<Renderer>())
                    r.sharedMaterial = skin;
                visual = model.transform;

                // A solid palm so a dropping hand shoves bodies about.
                Bounds bounds = RendererBounds(model);
                var box = go.AddComponent<BoxCollider>();
                box.center = go.transform.InverseTransformPoint(bounds.center);
                box.size = new Vector3(bounds.size.x * 0.8f, Mathf.Max(0.5f, bounds.size.y), bounds.size.z * 0.85f);
                var body = go.AddComponent<Rigidbody>();
                body.isKinematic = true;
                body.interpolation = RigidbodyInterpolation.Interpolate;
            }

            var hand = go.AddComponent<TitanHand>();
            hand.restAnchor = rest;
            hand.visual = visual;
            hand.hoverHeight = 3.3f;
            hand.followSmoothTime = 0.2f;
            hand.smashRadius = 4.8f;
            hand.smashForce = 22f;
            hand.smashCooldown = 0.45f;
            return hand;
        }

        static BattleCamera BuildCamera(Transform target)
        {
            var go = new GameObject("BattleCamera");
            go.transform.SetParent(target, false);
            var camera = go.AddComponent<Camera>();
            camera.tag = "MainCamera";
            camera.fieldOfView = 74f;
            camera.nearClipPlane = 0.15f;
            camera.farClipPlane = 900f;
            go.AddComponent<AudioListener>();
            go.AddComponent<UniversalAdditionalCameraData>();
            var rig = go.AddComponent<BattleCamera>();
            rig.titan = target.GetComponent<TitanController>();
            rig.eyeHeight = 7.05f;
            rig.eyeForward = 0.55f;
            go.transform.localPosition = new Vector3(0f, rig.eyeHeight, rig.eyeForward);
            go.transform.localRotation = Quaternion.Euler(18f, 0f, 0f);
            return rig;
        }

        static void BuildSun()
        {
            var go = new GameObject("Sun");
            var light = go.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(1f, 0.9f, 0.75f);
            light.intensity = 1.15f;
            light.shadows = LightShadows.Soft;
            go.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.7f, 0.74f);
            RenderSettings.ambientEquatorColor = new Color(0.48f, 0.42f, 0.32f);
            RenderSettings.ambientGroundColor = new Color(0.2f, 0.16f, 0.11f);
        }

        static void BuildVolume()
        {
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/Settings/SampleSceneProfile.asset");
            if (profile == null)
                return;
            var go = new GameObject("Global Volume");
            var volume = go.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = profile;
        }

        static DustCloud BuildDust()
        {
            var go = new GameObject("Dust");
            go.AddComponent<ParticleSystem>();
            return go.AddComponent<DustCloud>();
        }

        static void BuildHud(TMP_FontAsset display, TMP_FontAsset body, Material shadowMat, TitanController titan, WaveManager waves, Enemy practice)
        {
            Sprite frame = FrameSprite();
            Sprite fill = FillSprite();

            var canvasGo = new GameObject("Canvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.AddComponent<UnityEngine.UI.CanvasScaler>();
            scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<UnityEngine.UI.GraphicRaycaster>();

            var events = new GameObject("EventSystem");
            events.AddComponent<EventSystem>();
            var module = events.AddComponent<InputSystemUIInputModule>();
            module.AssignDefaultActions();

            RectTransform health = Panel(canvasGo.transform, "Health", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(52f, -40f), new Vector2(480f, 118f), -3.5f);
            Text(health, "Might", "MIGHT", body, shadowMat, 22f, Parchment, TextAlignmentOptions.Left, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(8f, -4f), new Vector2(-16f, 28f));
            var frameImage = Image(health, "Frame", frame, Color.white, false);
            Stretch(frameImage.rectTransform, 0f, 30f, 0f, 0f);
            frameImage.type = UnityEngine.UI.Image.Type.Sliced;
            var track = Image(health, "Track", fill, new Color(0.1f, 0.07f, 0.05f), false);
            Stretch(track.rectTransform, 16f, 44f, 16f, 14f);
            var fillImage = Image(track.transform, "Fill", fill, Blood, false);
            Stretch(fillImage.rectTransform, 0f, 0f, 0f, 0f);
            fillImage.type = UnityEngine.UI.Image.Type.Filled;
            fillImage.fillMethod = UnityEngine.UI.Image.FillMethod.Horizontal;
            fillImage.fillAmount = 1f;
            RectTransform healthNumber = Panel(health, "HealthNumber", new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-52f, 24f), new Vector2(150f, 52f), 0f);
            TMP_Text healthValue = Text(healthNumber, "Value", "100", display, shadowMat, 40f, Parchment, TextAlignmentOptions.Right, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);

            RectTransform waveRoot = Panel(canvasGo.transform, "Wave", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-48f, -36f), new Vector2(420f, 210f), 2.8f);
            Text(waveRoot, "WaveLabel", "WAVE", body, shadowMat, 22f, Parchment, TextAlignmentOptions.Right, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-8f, -2f), new Vector2(-16f, 26f));
            RectTransform waveNumber = Panel(waveRoot, "WaveNumber", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-8f, -30f), new Vector2(180f, 70f), 0f);
            TMP_Text waveValue = Text(waveNumber, "Value", "—", display, shadowMat, 64f, Parchment, TextAlignmentOptions.Right, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            Text(waveRoot, "FoesLabel", "STILL STANDING", body, shadowMat, 18f, Gold, TextAlignmentOptions.Right, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-8f, -108f), new Vector2(-16f, 24f));
            RectTransform foesNumber = Panel(waveRoot, "FoesNumber", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-8f, -136f), new Vector2(160f, 56f), 0f);
            TMP_Text foesValue = Text(foesNumber, "Value", "0", display, shadowMat, 48f, Parchment, TextAlignmentOptions.Right, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);

            RectTransform bannerRoot = Panel(canvasGo.transform, "Banner", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 90f), new Vector2(1500f, 140f), -2f);
            var bannerGroup = bannerRoot.gameObject.AddComponent<CanvasGroup>();
            bannerGroup.alpha = 0f;
            bannerGroup.blocksRaycasts = false;
            TMP_Text banner = Text(bannerRoot, "Line", "", display, shadowMat, 68f, Gold, TextAlignmentOptions.Center, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            banner.characterSpacing = 8f;

            var over = new GameObject("GameOver");
            over.transform.SetParent(canvasGo.transform, false);
            var overRect = over.AddComponent<RectTransform>();
            overRect.anchorMin = Vector2.zero;
            overRect.anchorMax = Vector2.one;
            overRect.offsetMin = Vector2.zero;
            overRect.offsetMax = Vector2.zero;
            var dim = Image(over.transform, "Dim", fill, new Color(0.07f, 0.045f, 0.03f, 0.78f), true);
            Stretch(dim.rectTransform, 0f, 0f, 0f, 0f);
            RectTransform title = Panel(over.transform, "Title", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-10f, 78f), new Vector2(1200f, 140f), 1.6f);
            TMP_Text fallen = Text(title, "Line", "YOU HAVE FALLEN", display, shadowMat, 88f, Parchment, TextAlignmentOptions.Center, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            fallen.characterSpacing = 10f;

            var buttonGo = new GameObject("RiseAgain");
            buttonGo.transform.SetParent(over.transform, false);
            var buttonRect = buttonGo.AddComponent<RectTransform>();
            buttonRect.anchorMin = new Vector2(0.5f, 0.5f);
            buttonRect.anchorMax = new Vector2(0.5f, 0.5f);
            buttonRect.pivot = new Vector2(0.5f, 0.5f);
            buttonRect.anchoredPosition = new Vector2(22f, -78f);
            buttonRect.sizeDelta = new Vector2(460f, 104f);
            buttonRect.localEulerAngles = new Vector3(0f, 0f, -2.5f);
            var buttonImage = buttonGo.AddComponent<UnityEngine.UI.Image>();
            buttonImage.sprite = frame;
            buttonImage.type = UnityEngine.UI.Image.Type.Sliced;
            buttonImage.color = new Color(0.29f, 0.2f, 0.14f);
            var button = buttonGo.AddComponent<UnityEngine.UI.Button>();
            button.targetGraphic = buttonImage;
            buttonGo.AddComponent<ButtonSquash>();
            TMP_Text rise = Text(buttonRect, "Label", "RISE AGAIN", display, shadowMat, 42f, Parchment, TextAlignmentOptions.Center, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            rise.raycastTarget = false;

            over.SetActive(false);

            var hud = canvasGo.AddComponent<BattleHud>();
            hud.titan = titan;
            hud.waves = waves;
            hud.healthRoot = health;
            hud.healthFill = fillImage;
            hud.healthValue = healthValue;
            hud.healthValueRoot = healthNumber;
            hud.waveValue = waveValue;
            hud.waveValueRoot = waveNumber;
            hud.foesValue = foesValue;
            hud.foesValueRoot = foesNumber;
            hud.bannerText = banner;
            hud.bannerGroup = bannerGroup;
            hud.bannerRoot = bannerRoot;
            hud.gameOverRoot = over;
            hud.gameOverTitle = title;
            hud.restartButton = button;

            BuildDragon(canvasGo.transform, frame, body, display, shadowMat, titan, waves, practice);
            // The game-over screen must still cover the dragon.
            over.transform.SetAsLastSibling();
        }

        /// <summary>Pip sits under the health bar, top left, with a speech bubble to the right.</summary>
        static void BuildDragon(Transform canvas, Sprite frame, TMP_FontAsset body, TMP_FontAsset display, Material shadowMat, TitanController titan, WaveManager waves, Enemy practice)
        {
            Sprite[] frames = DragonArt.Build();

            RectTransform dragon = Panel(canvas, "Pip", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0.5f, 0.5f), new Vector2(150f, -290f), new Vector2(220f, 220f), 0f);
            var image = dragon.gameObject.AddComponent<UnityEngine.UI.Image>();
            image.sprite = frames[0];
            image.preserveAspect = true;
            image.raycastTarget = false;

            RectTransform bubble = Panel(canvas, "PipBubble", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(262f, -262f), new Vector2(660f, 150f), 0f);
            var group = bubble.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = false;
            group.interactable = false;
            var back = Image(bubble, "Back", frame, Color.white, false);
            back.type = UnityEngine.UI.Image.Type.Sliced;
            Stretch(back.rectTransform, 0f, 0f, 0f, 0f);
            var paper = Image(bubble, "Paper", FillSprite(), Parchment, false);
            Stretch(paper.rectTransform, 12f, 12f, 12f, 12f);

            // The little tail of the bubble, pointing back at Pip.
            var tail = Image(bubble, "Tail", FillSprite(), Parchment, false);
            tail.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            tail.rectTransform.anchorMax = new Vector2(0f, 0.5f);
            tail.rectTransform.sizeDelta = new Vector2(26f, 26f);
            tail.rectTransform.anchoredPosition = new Vector2(2f, -8f);
            tail.rectTransform.localEulerAngles = new Vector3(0f, 0f, 45f);

            Text(bubble, "Name", "PIP", display, shadowMat, 26f, Gold, TextAlignmentOptions.Left, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 0f), new Vector2(18f, 2f), new Vector2(-30f, 34f));

            var lineGo = new GameObject("Line");
            lineGo.transform.SetParent(bubble, false);
            var line = lineGo.AddComponent<TextMeshProUGUI>();
            Stretch(line.rectTransform, 30f, 34f, 26f, 20f);
            line.font = body;
            line.fontSharedMaterial = body.material;
            line.fontSize = 28f;
            line.color = Ink;
            line.alignment = TextAlignmentOptions.TopLeft;
            line.textWrappingMode = TextWrappingModes.Normal;
            line.raycastTarget = false;
            line.text = "";

            var hintGo = new GameObject("Hint");
            hintGo.transform.SetParent(bubble, false);
            var hint = hintGo.AddComponent<TextMeshProUGUI>();
            hint.rectTransform.anchorMin = new Vector2(1f, 0f);
            hint.rectTransform.anchorMax = new Vector2(1f, 0f);
            hint.rectTransform.pivot = new Vector2(1f, 0f);
            hint.rectTransform.anchoredPosition = new Vector2(-22f, 12f);
            hint.rectTransform.sizeDelta = new Vector2(300f, 26f);
            hint.font = body;
            hint.fontSharedMaterial = body.material;
            hint.fontSize = 18f;
            hint.color = new Color(Ink.r, Ink.g, Ink.b, 0.6f);
            hint.alignment = TextAlignmentOptions.BottomRight;
            hint.textWrappingMode = TextWrappingModes.NoWrap;
            hint.raycastTarget = false;
            hint.text = "P  skip tutorial";

            var guide = canvas.gameObject.AddComponent<DragonGuide>();
            guide.titan = titan;
            guide.waves = waves;
            guide.practicePrefab = practice;
            guide.dragonRoot = dragon;
            guide.dragonImage = image;
            guide.frames = frames;
            guide.bubbleRoot = bubble;
            guide.bubbleGroup = group;
            guide.lineText = line;
            guide.hintText = hint;
        }

        static RectTransform Panel(Transform parent, string name, Vector2 min, Vector2 max, Vector2 pivot, Vector2 pos, Vector2 size, float roll)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.pivot = pivot;
            rect.anchoredPosition = pos;
            rect.sizeDelta = size;
            rect.localEulerAngles = new Vector3(0f, 0f, roll);
            return rect;
        }

        static void Stretch(RectTransform rect, float left, float bottom, float right, float top)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
        }

        static UnityEngine.UI.Image Image(Transform parent, string name, Sprite sprite, Color color, bool raycast)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<RectTransform>();
            var image = go.AddComponent<UnityEngine.UI.Image>();
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = raycast;
            return image;
        }

        static TMP_Text Text(Transform parent, string name, string content, TMP_FontAsset font, Material shadowMat, float size, Color color, TextAlignmentOptions align, Vector2 min, Vector2 max, Vector2 pivot, Vector2 pos, Vector2 sizeDelta)
        {
            var shadowGo = new GameObject(name + "Shadow");
            shadowGo.transform.SetParent(parent, false);
            var shadowRect = shadowGo.AddComponent<RectTransform>();
            shadowRect.anchorMin = min;
            shadowRect.anchorMax = max;
            shadowRect.pivot = pivot;
            shadowRect.anchoredPosition = pos + new Vector2(5f, -6f);
            shadowRect.sizeDelta = sizeDelta;
            var shadow = shadowGo.AddComponent<TextMeshProUGUI>();
            shadow.text = content;
            shadow.font = font;
            shadow.fontSharedMaterial = shadowMat;
            shadow.fontSize = size;
            shadow.color = Ink;
            shadow.alignment = align;
            shadow.raycastTarget = false;
            shadow.textWrappingMode = TextWrappingModes.NoWrap;
            var mirror = shadowGo.AddComponent<ShadowLabel>();

            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.pivot = pivot;
            rect.anchoredPosition = pos;
            rect.sizeDelta = sizeDelta;
            var text = go.AddComponent<TextMeshProUGUI>();
            text.text = content;
            text.font = font;
            text.fontSharedMaterial = font.material;
            text.fontSize = size;
            text.color = color;
            text.alignment = align;
            text.raycastTarget = false;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            mirror.source = text;
            return text;
        }

        /// <summary>Marks a wave as an earth golem boss wave. Saved by the Wave asset already in the list.</summary>
        static WaveDefinition Boss(WaveDefinition wave)
        {
            wave.earthGolem = true;
            EditorUtility.SetDirty(wave);
            return wave;
        }

        static WaveDefinition Wave(string file, string banner, float interval, params WaveDefinition.SpawnGroup[] groups)
        {
            var wave = ScriptableObject.CreateInstance<WaveDefinition>();
            wave.banner = banner;
            wave.spawnInterval = interval;
            wave.groups = new List<WaveDefinition.SpawnGroup>(groups);
            string path = "Assets/Data/Waves/" + file + ".asset";
            ReplaceAsset(path);
            AssetDatabase.CreateAsset(wave, path);
            return wave;
        }

        static WaveDefinition.SpawnGroup Group(Enemy prefab, int count, bool cluster)
        {
            return new WaveDefinition.SpawnGroup { prefab = prefab, count = count, cluster = cluster };
        }

        static Material Lit(string path, Color color, float smoothness)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            var mat = new Material(shader);
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", smoothness);
            ReplaceAsset(path);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        static PhysicsMaterial BounceMaterial()
        {
            const string path = "Assets/Materials/Ragdoll.physicMaterial";
            var existing = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(path);
            if (existing != null)
                return existing;

            var mat = new PhysicsMaterial("Ragdoll")
            {
                dynamicFriction = 0.35f,
                staticFriction = 0.35f,
                bounciness = 0.18f,
                bounceCombine = PhysicsMaterialCombine.Maximum,
                frictionCombine = PhysicsMaterialCombine.Average
            };
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        static Texture2D GrassTexture()
        {
            const string path = "Assets/Materials/Grass.png";
            var tex = new Texture2D(128, 128, TextureFormat.RGBA32, false);
            var rng = new System.Random(3);
            for (int y = 0; y < 128; y++)
            {
                for (int x = 0; x < 128; x++)
                {
                    float n = (float)rng.NextDouble();
                    // Soft patches plus speckle, so a big field does not read as one flat sheet.
                    float patch = Mathf.PerlinNoise(x * 0.05f, y * 0.05f);
                    Color c = Color.Lerp(new Color(0.36f, 0.5f, 0.22f), new Color(0.47f, 0.58f, 0.27f), patch);
                    if (n > 0.92f)
                        c = new Color(0.55f, 0.64f, 0.32f);
                    else if (n < 0.08f)
                        c = new Color(0.27f, 0.39f, 0.17f);
                    tex.SetPixel(x, y, c);
                }
            }

            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.mipmapEnabled = true;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Sprite FrameSprite()
        {
            const string path = "Assets/UI/Frame.png";
            const int size = 96;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var rng = new System.Random(11);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int edge = Mathf.Min(Mathf.Min(x, y), Mathf.Min(size - 1 - x, size - 1 - y));
                    Color c = Color.clear;
                    if (edge < 18)
                    {
                        float grit = 0.9f + (float)rng.NextDouble() * 0.15f;
                        c = edge < 3
                            ? new Color(0.55f, 0.42f, 0.28f) * grit
                            : new Color(0.29f, 0.2f, 0.13f) * grit;
                        c.a = 1f;
                    }

                    tex.SetPixel(x, y, c);
                }
            }

            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.spriteBorder = new Vector4(20f, 20f, 20f, 20f);
            importer.SaveAndReimport();
            return LoadSprite(path);
        }

        static Sprite FillSprite()
        {
            const string path = "Assets/UI/Fill.png";
            var tex = new Texture2D(8, 8, TextureFormat.RGBA32, false);
            var pixels = new Color[64];
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = Color.white;
            tex.SetPixels(pixels);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.SaveAndReimport();
            return LoadSprite(path);
        }

        static Sprite LoadSprite(string path)
        {
            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                if (asset is Sprite sprite)
                    return sprite;
            }

            return null;
        }

        const string TmpSettingsPath = "Assets/TextMesh Pro/Resources/TMP Settings.asset";

        /// <summary>
        /// TMP font creation reads TMP Settings. The shader can already be in the project
        /// while that Resources asset is still missing, and touching TMP_Settings.instance
        /// while it is null opens the importer window. Load the asset directly instead.
        /// </summary>
        static bool TmpReady()
        {
            if (File.Exists(TmpSettingsPath))
                AssetDatabase.ImportAsset(TmpSettingsPath, ImportAssetOptions.ForceSynchronousImport);
            bool settings = Resources.Load<TMP_Settings>("TMP Settings") != null;
            bool shader = Shader.Find("TextMeshPro/Mobile/Distance Field") != null;
            return settings && shader;
        }

        static void EnsureTmp()
        {
            if (TmpReady())
                return;

            // Silent import. interactive:true opens a modal and blocks the Editor.
            TMP_PackageResourceImporter.ImportResources(true, false, false);
            AssetDatabase.Refresh();
            if (!TmpReady())
                Debug.LogError("TextMesh Pro essentials did not import. Battlefield text needs Assets/TextMesh Pro/Resources/TMP Settings.asset.");
        }

        static TMP_FontAsset LoadOrCreateFont(bool display)
        {
            string stamp = display ? "Display" : "Body";
            string assetPath = "Assets/Fonts/" + stamp + " SDF.asset";
            var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(assetPath);
            if (existing != null)
                return existing;

            string source = PickFontFile(display);
            if (source == null)
                return null;

            var importer = (TrueTypeFontImporter)AssetImporter.GetAtPath(source);
            if (importer != null)
            {
                importer.includeFontData = true;
                importer.SaveAndReimport();
            }

            var font = AssetDatabase.LoadAssetAtPath<Font>(source);
            if (font == null)
                return null;

            TMP_FontAsset asset = TMP_FontAsset.CreateFontAsset(font, 90, 9, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
            if (asset == null)
                return null;

            asset.TryAddCharacters("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789 —'-.!");
            AssetDatabase.CreateAsset(asset, assetPath);
            if (asset.material != null)
                AssetDatabase.AddObjectToAsset(asset.material, asset);
            if (asset.atlasTextures != null)
            {
                for (int i = 0; i < asset.atlasTextures.Length; i++)
                {
                    if (asset.atlasTextures[i] != null)
                        AssetDatabase.AddObjectToAsset(asset.atlasTextures[i], asset);
                }
            }

            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();
            return asset;
        }

        static string PickFontFile(bool display)
        {
            string[] files = Directory.GetFiles("Assets/Fonts", "*.*");
            string fallback = null;
            string other = null;
            for (int i = 0; i < files.Length; i++)
            {
                string ext = Path.GetExtension(files[i]).ToLowerInvariant();
                if (ext != ".ttf" && ext != ".otf")
                    continue;
                string name = Path.GetFileName(files[i]).ToLowerInvariant();
                bool looksDisplay = name.Contains("lilita") || name.Contains("display") || name.Contains("title") || name.Contains("black") || name.Contains("chunk");
                if (fallback == null)
                    fallback = files[i];
                if (looksDisplay && display)
                    return files[i].Replace('\\', '/');
                if (!looksDisplay)
                    other = files[i];
            }

            string chosen = display ? fallback : (other ?? fallback);
            return chosen == null ? null : chosen.Replace('\\', '/');
        }

        static void StyleFont(TMP_FontAsset font, float outline)
        {
            Material mat = font.material;
            if (mat == null)
                return;
            mat.SetFloat("_OutlineWidth", outline);
            mat.SetColor("_OutlineColor", Ink);
            EditorUtility.SetDirty(mat);
        }

        static Material ShadowMaterial(TMP_FontAsset font)
        {
            const string path = "Assets/Fonts/Shadow.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
                return existing;
            var mat = new Material(font.material);
            mat.SetFloat("_OutlineWidth", 0f);
            mat.name = "Shadow";
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        const string KayKitCharacters = "Assets/ThirdParty/KayKit_Skeletons_1.1_FREE/characters/fbx/";
        const string KayKitWeapons = "Assets/ThirdParty/KayKit_Skeletons_1.1_FREE/assets/fbx/";
        const string KenneyFbx = "Assets/ThirdParty/kenney_nature-kit/Models/FBX format";

        static Enemy BuildAssetEnemy(string name, string modelPath, PhysicsMaterial bounce, float speed, float health, float damage, float range, float interval, float agentRadius, float agentHeight)
        {
            GameObject model = LoadModel(modelPath);
            if (model == null)
                return null;

            var root = new GameObject(name);
            model.name = "Placeholders";
            model.transform.SetParent(root.transform, false);
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            model.transform.localScale = Vector3.one;
            StripDemoDrivers(model);
            LiftFeet(model);
            AddRagdoll(model, bounce);

            var agent = root.AddComponent<NavMeshAgent>();
            agent.radius = agentRadius;
            agent.height = agentHeight;
            agent.baseOffset = 0f;
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.HighQualityObstacleAvoidance;

            var enemy = root.AddComponent<Enemy>();
            enemy.placeholders = model.transform;
            enemy.speed = speed;
            enemy.maxHealth = health;
            enemy.damage = damage;
            enemy.attackRange = range;
            enemy.attackInterval = interval;

            string path = "Assets/Prefabs/" + name + ".prefab";
            ReplaceAsset(path);
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return prefab.GetComponent<Enemy>();
        }

        /// <summary>
        /// A monster from the Stylized 3D Monster pack, made into a wobbly ragdoll like the animals.
        /// The werewolf also gets the latch-on behaviour.
        /// </summary>
        static Enemy BuildMonster(string name, string prefab, PhysicsMaterial bounce, float speed, float health, float damage, float range, float interval, float agentRadius, float agentHeight, float scale, int armor)
        {
            Enemy enemy = BuildAssetEnemy(name, "Assets/Stylized3DMonster/" + prefab + ".prefab", bounce, speed, health, damage, range, interval, agentRadius, agentHeight);
            if (enemy == null)
                return null;

            string path = AssetDatabase.GetAssetPath(enemy);
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            root.transform.localScale = Vector3.one * scale;
            root.GetComponent<Enemy>().armor = armor;
            if (name == "Werewolf")
                root.AddComponent<Werewolf>();
            PrefabUtility.SaveAsPrefabAsset(root, path);
            PrefabUtility.UnloadPrefabContents(root);
            return AssetDatabase.LoadAssetAtPath<Enemy>(path);
        }

        static Enemy BuildSkeleton(string name, string characterFile, PhysicsMaterial bounce, string rightWeapon, string leftWeapon)
        {
            Enemy enemy = BuildAssetEnemy(name, KayKitCharacters + characterFile + ".fbx", bounce, 3.4f, 22f, 7f, 3.6f, 1.05f, 0.32f, 1.7f);
            if (enemy == null)
                return null;

            // Weapons are parented on the saved prefab contents. Reopen the instance the scene does not hold yet.
            GameObject prefabRoot = PrefabUtility.LoadPrefabContents(AssetDatabase.GetAssetPath(enemy));
            Transform slots = prefabRoot.transform.Find("Placeholders");
            AttachWeapon(slots, "handslot.r", KayKitWeapons + rightWeapon + ".fbx");
            if (!string.IsNullOrEmpty(leftWeapon))
                AttachWeapon(slots, "handslot.l", KayKitWeapons + leftWeapon + ".fbx");
            PrefabUtility.SaveAsPrefabAsset(prefabRoot, AssetDatabase.GetAssetPath(enemy));
            PrefabUtility.UnloadPrefabContents(prefabRoot);
            return AssetDatabase.LoadAssetAtPath<Enemy>(AssetDatabase.GetAssetPath(enemy));
        }

        static void AttachWeapon(Transform model, string slotName, string weaponPath)
        {
            if (model == null)
                return;
            Transform slot = FindNamed(model, slotName);
            GameObject weapon = LoadModel(weaponPath);
            if (slot == null || weapon == null)
            {
                if (weapon != null)
                    Object.DestroyImmediate(weapon);
                Debug.LogWarning("Could not attach " + weaponPath + " at " + slotName);
                return;
            }

            weapon.transform.SetParent(slot, false);
            weapon.transform.localPosition = Vector3.zero;
            weapon.transform.localRotation = Quaternion.identity;
            weapon.transform.localScale = Vector3.one;
        }

        static GameObject LoadModel(string path)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (asset == null)
            {
                Debug.LogError("Missing model: " + path);
                return null;
            }

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            if (PrefabUtility.IsPartOfPrefabInstance(instance))
                PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            return instance;
        }

        static void StripDemoDrivers(GameObject model)
        {
            MonoBehaviour[] behaviours = model.GetComponentsInChildren<MonoBehaviour>(true);
            for (int i = behaviours.Length - 1; i >= 0; i--)
            {
                MonoBehaviour behaviour = behaviours[i];
                if (behaviour == null)
                    continue;
                string typeName = behaviour.GetType().Name;
                if (typeName == "CreatureMover" || typeName == "MovePlayerInput" || typeName == "PlayerCamera" || typeName == "ThirdPersonCamera")
                    Object.DestroyImmediate(behaviour);
            }

            CharacterController[] controllers = model.GetComponentsInChildren<CharacterController>(true);
            for (int i = controllers.Length - 1; i >= 0; i--)
                Object.DestroyImmediate(controllers[i]);

            NavMeshAgent[] agents = model.GetComponentsInChildren<NavMeshAgent>(true);
            for (int i = agents.Length - 1; i >= 0; i--)
                Object.DestroyImmediate(agents[i]);

            Collider[] colliders = model.GetComponentsInChildren<Collider>(true);
            for (int i = colliders.Length - 1; i >= 0; i--)
                Object.DestroyImmediate(colliders[i]);

            Rigidbody[] bodies = model.GetComponentsInChildren<Rigidbody>(true);
            for (int i = bodies.Length - 1; i >= 0; i--)
                Object.DestroyImmediate(bodies[i]);
        }

        static void LiftFeet(GameObject model)
        {
            Renderer[] renderers = model.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0)
                return;

            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
                bounds.Encapsulate(renderers[i].bounds);
            model.transform.position += Vector3.up * -bounds.min.y;
        }

        static void AddRagdoll(GameObject model, PhysicsMaterial bounce)
        {
            Transform[] transforms = model.GetComponentsInChildren<Transform>(true);
            var bodies = new Dictionary<Transform, Rigidbody>();
            var axes = new Dictionary<Transform, int>();
            var centers = new Dictionary<Transform, Vector3>();

            for (int i = 0; i < transforms.Length; i++)
            {
                Transform bone = transforms[i];
                if (!TryBone(bone, model.transform, out float length, out int axis, out Vector3 center))
                    continue;

                var body = bone.gameObject.AddComponent<Rigidbody>();
                body.mass = Mathf.Clamp(length * 1.5f, 0.18f, 0.65f);
                body.isKinematic = true;
                body.useGravity = true;
                body.linearDamping = 0.4f;
                body.angularDamping = 0.9f;
                body.interpolation = RigidbodyInterpolation.Interpolate;

                var capsule = bone.gameObject.AddComponent<CapsuleCollider>();
                capsule.direction = axis;
                float radius = Mathf.Clamp(length * 0.2f, 0.035f, 0.12f);
                capsule.radius = radius;
                capsule.height = Mathf.Max(Mathf.Abs(length), radius * 2.1f);
                capsule.center = center;
                capsule.sharedMaterial = bounce;

                bodies[bone] = body;
                axes[bone] = axis;
                centers[bone] = center;
            }

            foreach (var pair in bodies)
            {
                Transform bone = pair.Key;
                Rigidbody parent = ParentBody(bone.parent, bodies);
                if (parent == null)
                    continue;

                var joint = bone.gameObject.AddComponent<CharacterJoint>();
                joint.connectedBody = parent;
                joint.anchor = Vector3.zero;
                joint.connectedAnchor = parent.transform.InverseTransformPoint(bone.position);
                int axis = axes[bone];
                joint.axis = axis == 0 ? Vector3.right : axis == 2 ? Vector3.forward : Vector3.up;
                joint.swingAxis = axis == 0 ? Vector3.forward : Vector3.right;
                SoftJoint(joint);
                joint.enableProjection = true;
                joint.projectionDistance = 0.06f;
                joint.enableCollision = false;
            }
        }

        static bool TryBone(Transform bone, Transform model, out float length, out int axis, out Vector3 center)
        {
            length = 0f;
            axis = 1;
            center = Vector3.zero;
            if (bone == null || bone == model || bone.GetComponent<Renderer>() != null)
                return false;

            string name = bone.name.ToLowerInvariant();
            if (name.EndsWith("_end") || name.Contains("handslot") || name.Contains("_end_"))
                return false;

            Transform child = null;
            float best = 0f;
            for (int i = 0; i < bone.childCount; i++)
            {
                Transform candidate = bone.GetChild(i);
                if (candidate.GetComponent<Renderer>() != null)
                    continue;
                string childName = candidate.name.ToLowerInvariant();
                if (childName.EndsWith("_end") || childName.Contains("handslot"))
                    continue;
                float mag = candidate.localPosition.magnitude;
                if (mag > best)
                {
                    best = mag;
                    child = candidate;
                }
            }

            if (child == null || best < 0.04f)
                return false;

            Vector3 local = child.localPosition;
            float ax = Mathf.Abs(local.x);
            float ay = Mathf.Abs(local.y);
            float az = Mathf.Abs(local.z);
            if (ax >= ay && ax >= az)
                axis = 0;
            else if (az >= ay && az >= ax)
                axis = 2;
            else
                axis = 1;

            length = axis == 0 ? local.x : axis == 2 ? local.z : local.y;
            if (Mathf.Abs(length) < 0.03f)
                return false;

            center = Vector3.zero;
            center[axis] = length * 0.5f;
            length = Mathf.Abs(length);
            return true;
        }

        static Rigidbody ParentBody(Transform bone, Dictionary<Transform, Rigidbody> bodies)
        {
            while (bone != null)
            {
                if (bodies.TryGetValue(bone, out Rigidbody body))
                    return body;
                bone = bone.parent;
            }

            return null;
        }

        static void SoftJoint(CharacterJoint joint)
        {
            SoftJointLimit swing = joint.swing1Limit;
            swing.limit = 50f;
            joint.swing1Limit = swing;
            swing = joint.swing2Limit;
            swing.limit = 35f;
            joint.swing2Limit = swing;
            SoftJointLimit twist = joint.lowTwistLimit;
            twist.limit = -30f;
            joint.lowTwistLimit = twist;
            twist = joint.highTwistLimit;
            twist.limit = 30f;
            joint.highTwistLimit = twist;
        }

        const float GroundSize = 640f;
        const float FieldHalf = 112f;
        const string MountainPack = "Assets/Mountain Terrain rocks and tree/Prefab/";
        const string CastlePrefab = "Assets/Advance Studios/Medieval Castle/Prefabs/Castle.prefab";
        static readonly Vector3 CastleSpot = new Vector3(0f, 0f, 78f);
        const float CastleScale = 8f;

        /// <summary>The keep sits at the far end of the field. Returns the gate the waves march out of.</summary>
        static Transform BuildCastle()
        {
            GameObject castle = LoadModel(CastlePrefab);
            if (castle == null)
                return null;

            castle.name = "Castle";
            castle.transform.position = CastleSpot;
            castle.transform.rotation = Quaternion.identity;
            castle.transform.localScale = Vector3.one * CastleScale;
            SnapToGround(castle);

            // The door leaves and the frame carry box colliders that seal the doorway. Foes need to step through.
            Transform frame = null;
            foreach (Transform t in castle.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "Double Door Frame")
                    frame = t;
                if (t.name == "Double Door" || t.name == "Double Door Frame")
                {
                    foreach (Collider c in t.GetComponents<Collider>())
                        Object.DestroyImmediate(c);
                }
            }

            // The pack's door faces -Z, which is toward the field. The gate marker stands just outside it.
            Vector3 door = frame != null ? frame.position : castle.transform.position + Vector3.back * 10f;
            var gate = new GameObject("CastleGate").transform;
            gate.SetParent(castle.transform.parent, true);
            gate.position = new Vector3(door.x, 0f, door.z - 2.5f);
            gate.rotation = Quaternion.LookRotation(Vector3.back);

            // A worn dirt road from the gate toward the middle of the field.
            Material dirt = Lit("Assets/Materials/Road.mat", new Color(0.42f, 0.34f, 0.24f), 0.05f);
            var road = GameObject.CreatePrimitive(PrimitiveType.Cube);
            road.name = "Road";
            Object.DestroyImmediate(road.GetComponent<Collider>());
            float length = gate.position.z + 20f;
            road.transform.position = new Vector3(gate.position.x, 0.01f, gate.position.z - length * 0.5f);
            road.transform.localScale = new Vector3(9f, 0.02f, length);
            road.GetComponent<Renderer>().sharedMaterial = dirt;
            return gate;
        }

        /// <summary>Two rings of the mountain tile around the field. The inner ring is solid, the outer one is scenery.</summary>
        static int BuildMountains()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(MountainPack + "mountain_terrain_01.prefab");
            if (prefab == null)
            {
                Debug.LogError("Mountain tile missing at " + MountainPack);
                return 0;
            }

            var root = new GameObject("Mountains");
            var rng = new System.Random(21);
            int placed = 0;
            placed += MountainRing(root.transform, prefab, rng, 150f, 75f, 3.1f, new Vector2(4f, 6.5f), true);
            placed += MountainRing(root.transform, prefab, rng, 228f, 76f, 3.6f, new Vector2(6.5f, 10f), false);
            return placed;
        }

        static int MountainRing(Transform root, GameObject prefab, System.Random rng, float distance, float step, float spread, Vector2 height, bool solid)
        {
            int placed = 0;
            int steps = Mathf.RoundToInt(distance / step);
            for (int ix = -steps; ix <= steps; ix++)
            {
                for (int iz = -steps; iz <= steps; iz++)
                {
                    if (Mathf.Max(Mathf.Abs(ix), Mathf.Abs(iz)) != steps)
                        continue;

                    // The tile's pivot is a corner. A holder at the tile's middle lets it spin and scale in place.
                    var holder = new GameObject("Mountain");
                    holder.transform.SetParent(root, false);
                    float jx = (float)(rng.NextDouble() - 0.5) * 14f;
                    float jz = (float)(rng.NextDouble() - 0.5) * 14f;
                    holder.transform.position = new Vector3(ix * step + jx, 0f, iz * step + jz);
                    holder.transform.rotation = Quaternion.Euler(0f, rng.Next(4) * 90f, 0f);
                    float tall = Mathf.Lerp(height.x, height.y, (float)rng.NextDouble());
                    holder.transform.localScale = new Vector3(spread, tall, spread);

                    var tile = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                    tile.transform.SetParent(holder.transform, false);
                    tile.transform.localPosition = new Vector3(15f, -0.05f, 15f);
                    tile.transform.localRotation = Quaternion.identity;
                    tile.transform.localScale = Vector3.one;
                    if (!solid)
                    {
                        foreach (Collider c in tile.GetComponentsInChildren<Collider>())
                            Object.DestroyImmediate(c);
                    }

                    placed++;
                }
            }

            return placed;
        }

        /// <summary>True where scenery would block the start, the castle, or the road between them.</summary>
        static bool KeepClear(Vector3 p, float margin)
        {
            if (new Vector2(p.x, p.z + 10f).magnitude < 24f + margin)
                return true;
            if (Mathf.Abs(p.x - CastleSpot.x) < 34f + margin && p.z > CastleSpot.z - 30f - margin)
                return true;
            if (Mathf.Abs(p.x) < 9f + margin && p.z > -10f && p.z < CastleSpot.z)
                return true;
            return false;
        }

        static int ScatterTrees()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(MountainPack + "tree_01.prefab");
            if (prefab == null)
                return 0;

            var root = new GameObject("Trees");
            var rng = new System.Random(7);
            int placed = 0;
            int tries = 0;
            // Forests come in clumps. Perlin noise decides where the clumps are.
            while (placed < 260 && tries < 6000)
            {
                tries++;
                float x = (float)(rng.NextDouble() * 2.0 - 1.0) * (FieldHalf + 25f);
                float z = (float)(rng.NextDouble() * 2.0 - 1.0) * (FieldHalf + 25f);
                var p = new Vector3(x, 0f, z);
                if (KeepClear(p, 3f))
                    continue;

                float edge = Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)) / (FieldHalf + 25f);
                float clump = Mathf.PerlinNoise(x * 0.025f + 3.1f, z * 0.025f + 7.7f);
                // Thick near the mountains, patchy groves in the open field.
                float chance = Mathf.Lerp(clump > 0.55f ? 0.7f : 0.04f, 0.9f, Mathf.SmoothStep(0.75f, 1f, edge));
                if (rng.NextDouble() > chance)
                    continue;

                var tree = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                tree.transform.SetParent(root.transform, false);
                tree.transform.position = p;
                tree.transform.rotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
                tree.transform.localScale = Vector3.one * Mathf.Lerp(1.9f, 3.2f, (float)rng.NextDouble());
                placed++;
            }

            return placed;
        }

        static int ScatterRocks()
        {
            var prefabs = new List<GameObject>();
            for (int i = 1; i <= 4; i++)
            {
                var rock = AssetDatabase.LoadAssetAtPath<GameObject>(MountainPack + "rock_set_0" + i + ".prefab");
                if (rock != null)
                    prefabs.Add(rock);
            }

            if (prefabs.Count == 0)
                return 0;

            var root = new GameObject("Rocks");
            var rng = new System.Random(13);
            int placed = 0;
            int tries = 0;
            while (placed < 110 && tries < 4000)
            {
                tries++;
                float x = (float)(rng.NextDouble() * 2.0 - 1.0) * (FieldHalf + 20f);
                float z = (float)(rng.NextDouble() * 2.0 - 1.0) * (FieldHalf + 20f);
                var p = new Vector3(x, 0f, z);
                if (KeepClear(p, 1f))
                    continue;

                var rock = (GameObject)PrefabUtility.InstantiatePrefab(prefabs[rng.Next(prefabs.Count)]);
                rock.transform.SetParent(root.transform, false);
                rock.transform.position = p;
                rock.transform.rotation = Quaternion.Euler((float)(rng.NextDouble() - 0.5) * 10f, (float)rng.NextDouble() * 360f, (float)(rng.NextDouble() - 0.5) * 10f);
                // Mostly boulders, the odd giant slab.
                float big = rng.NextDouble() < 0.15 ? 2f : 1f;
                rock.transform.localScale = Vector3.one * Mathf.Lerp(1.4f, 3.2f, (float)rng.NextDouble()) * big;
                rock.transform.position += Vector3.down * 0.15f * big;
                placed++;
            }

            return placed;
        }

        static void BuildSky()
        {
            var shader = Shader.Find("Skybox/Procedural");
            if (shader != null)
            {
                const string path = "Assets/Materials/Sky.mat";
                ReplaceAsset(path);
                var sky = new Material(shader);
                sky.SetFloat("_SunSize", 0.03f);
                sky.SetFloat("_AtmosphereThickness", 0.9f);
                sky.SetColor("_SkyTint", new Color(0.55f, 0.62f, 0.72f));
                sky.SetColor("_GroundColor", new Color(0.42f, 0.44f, 0.4f));
                sky.SetFloat("_Exposure", 1.15f);
                AssetDatabase.CreateAsset(sky, path);
                RenderSettings.skybox = sky;
            }

            // Haze swallows the far mountain ring and the edge of the ground plane.
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.68f, 0.74f, 0.8f);
            RenderSettings.fogStartDistance = 90f;
            RenderSettings.fogEndDistance = 420f;
        }

        static void SnapToGround(GameObject go)
        {
            Renderer[] renderers = go.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0)
                return;

            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
                bounds.Encapsulate(renderers[i].bounds);
            go.transform.position += Vector3.up * -bounds.min.y;
        }

        static void AddMeshColliders(GameObject go)
        {
            MeshFilter[] filters = go.GetComponentsInChildren<MeshFilter>();
            for (int i = 0; i < filters.Length; i++)
            {
                MeshFilter filter = filters[i];
                if (filter.sharedMesh == null || filter.GetComponent<Collider>() != null)
                    continue;
                var collider = filter.gameObject.AddComponent<MeshCollider>();
                collider.sharedMesh = filter.sharedMesh;
                collider.convex = false;
            }
        }

        static void PlaceLooseWeapons()
        {
            string[] leftovers =
            {
                "Skeleton_Arrow",
                "Skeleton_Arrow_Broken",
                "Skeleton_Arrow_Broken_Half",
                "Skeleton_Arrow_Half",
                "Skeleton_Crossbow",
                "Skeleton_Quiver",
                "Skeleton_Shield_Large_B",
                "Skeleton_Shield_Small_B"
            };

            var root = new GameObject("DroppedArms");
            const float Golden = 2.39996323f;
            for (int i = 0; i < leftovers.Length; i++)
            {
                GameObject weapon = LoadModel(KayKitWeapons + leftovers[i] + ".fbx");
                if (weapon == null)
                    continue;
                weapon.transform.SetParent(root.transform, true);
                float radius = 12f + (i % 4) * 1.2f;
                float angle = i * Golden;
                weapon.transform.position = new Vector3(Mathf.Cos(angle) * radius, 0.05f, Mathf.Sin(angle) * radius);
                weapon.transform.rotation = Quaternion.Euler(0f, i * 40f, 80f);
                weapon.transform.localScale = Vector3.one * 1.8f;
                SnapToGround(weapon);
                AddMeshColliders(weapon);
            }
        }

        static Transform FindNamed(Transform root, string boneName)
        {
            Transform[] all = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                if (string.Equals(all[i].name, boneName, System.StringComparison.OrdinalIgnoreCase))
                    return all[i];
            }

            return null;
        }

        /// <summary>
        /// Gore, dust and spells build their materials in code with Shader.Find. A build strips shaders nothing references,
        /// so these are listed as always included.
        /// </summary>
        public static void IncludeRuntimeShaders()
        {
            string[] names =
            {
                "Universal Render Pipeline/Lit",
                "Universal Render Pipeline/Unlit",
                "Universal Render Pipeline/Particles/Unlit",
                "Universal Render Pipeline/Particles/Lit"
            };
            var settings = new SerializedObject(UnityEngine.Rendering.GraphicsSettings.GetGraphicsSettings());
            SerializedProperty list = settings.FindProperty("m_AlwaysIncludedShaders");
            foreach (string name in names)
            {
                Shader shader = Shader.Find(name);
                if (shader == null)
                    continue;
                bool present = false;
                for (int i = 0; i < list.arraySize; i++)
                {
                    if (list.GetArrayElementAtIndex(i).objectReferenceValue == shader)
                        present = true;
                }

                if (present)
                    continue;
                list.InsertArrayElementAtIndex(list.arraySize);
                list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = shader;
            }

            settings.ApplyModifiedProperties();
            AssetDatabase.SaveAssets();
        }

        static void PutSceneFirst()
        {
            var list = new List<EditorBuildSettingsScene>();
            list.Add(new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettingsScene[] current = EditorBuildSettings.scenes;
            for (int i = 0; i < current.Length; i++)
            {
                if (current[i].path != ScenePath)
                    list.Add(current[i]);
            }

            EditorBuildSettings.scenes = list.ToArray();
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
                return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            string leaf = Path.GetFileName(path);
            if (!AssetDatabase.IsValidFolder(parent))
                EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }

        static int PlaceHerd(params Enemy[] species)
        {
            var root = new GameObject("Herd");
            int placed = 0;
            const float Golden = 2.39996323f;
            for (int s = 0; s < species.Length; s++)
            {
                Enemy prefab = species[s];
                if (prefab == null)
                    continue;

                for (int i = 0; i < 2; i++)
                {
                    var animal = (Enemy)PrefabUtility.InstantiatePrefab(prefab);
                    animal.peaceful = true;
                    animal.damage = 0f;
                    float n = placed;
                    float radius = 5f + (placed % 7) * 1.15f;
                    float angle = n * Golden;
                    animal.transform.position = new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                    animal.transform.rotation = Quaternion.Euler(0f, (placed * 40) % 360, 0f);
                    animal.transform.SetParent(root.transform, true);
                    var modifier = animal.gameObject.AddComponent<NavMeshModifier>();
                    modifier.ignoreFromBuild = true;
                    modifier.applyToChildren = true;
                    placed++;
                }
            }

            return placed;
        }

        static void ReplaceAsset(string path)
        {
            if (AssetDatabase.LoadAssetAtPath<Object>(path) != null)
                AssetDatabase.DeleteAsset(path);
        }
    }
    }
}
