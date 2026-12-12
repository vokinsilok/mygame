using System;
using System.IO;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DevGame.S1.Editor
{
    // Новые авторские модели DevGame в метрах; принятая сцена S2 копируется без правок.
    public static class S3Builder
    {
        public const string ScenePath = "Assets/DevGame/S3/Scenes/ZastavaRoleplay.unity";
        public const string PresentationScenePath = "Assets/DevGame/S3/Scenes/S3_Meshy_S3B.unity";
        const string MaterialRoot = "Assets/DevGame/S3/Content/Generated/Materials/";
        const string Version = "3.0.0";
        sealed class Palette
        {
            public Material Concrete, Steel, Timber, Olive, Ochre, Paper, Skin, Dark;
            public Font Font;
        }

        [Serializable]
        sealed class BuildIdentity
        {
            public string schema = "devgame-build-v1", profile_id = "s3", profile_revision = S1Game.Version;
            public string protocol = "s1-v1", product = "DevGameS3", product_version = Version;
            public int network_protocol = 204;
            public string target, role, entrypoint, entrypoint_sha256;
        }

        [MenuItem("DevGame/S3/Prepare roleplay scene once")]
        public static void Prepare()
        {
            // Существующая авторская S3 не вызывает генерацию, импорт и обновление материалов.
            if (File.Exists(ScenePath)) { Debug.Log("S3_AUTHOR_SCENE_PRESERVED " + ScenePath); return; }
            RequireCleanScenes();
            if (!File.Exists(S2Builder.ScenePath)) throw new FileNotFoundException("S3_ACCEPTED_S2_SCENE_MISSING", S2Builder.ScenePath);
            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            AssetDatabase.Refresh();
            if (!AssetDatabase.CopyAsset(S2Builder.ScenePath, ScenePath)) throw new InvalidOperationException("S3_SCENE_COPY_FAILED");
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            if (UnityEngine.Object.FindFirstObjectByType<S1Game>() == null) throw new InvalidOperationException("S3_GAME_MISSING");
            if (GameObject.Find("S3 — хозяйственный маршрут") != null) throw new InvalidOperationException("S3_ADDITIONS_ALREADY_EXIST");
            var palette = CreatePalette();
            var root = Root("S3 — хозяйственный маршрут", null).transform;

            // GroundLOD0 заканчивается при z=22, верх около +1 м; дорога S2 имеет верх -.05 м.
            // Лагерные модели опираются на эту поверхность над доменным y=0.
            const float campY = 1.025f;
            Storage(root, new Vector3(4, campY, 6), "ЛИЧНОЕ ХРАНИЛИЩЕ", "Застава", palette);
            Entrance(root, new Vector3(-6, campY, 6), false, palette);
            Entrance(root, new Vector3(-10, campY, 6), true, palette);
            Guide(root, new Vector3(8, campY, 6), "ПРОВОДНИК", palette);
            Booth(root, new Vector3(10, campY, 10), "АУКЦИОНИСТ", true, palette);
            Booth(root, new Vector3(6, campY, 10), "ЗАДАНИЯ / РЕГИСТРАТОР", false, palette);
            // Торговец около (0,0,6) уже есть в S2; его объект сохраняется на месте.
            SeamRamp(root, palette);
            RoadPlatform(root, new Vector3(4, 0, 180), "Дорожный пункт · 180 м", palette);
            Storage(root, new Vector3(4, .08f, 180), "ЛИЧНОЕ ХРАНИЛИЩЕ", "Дорожный пункт", palette);
            RoadPlatform(root, new Vector3(6, .04f, 380), "Запасной лагерь · 380 м", palette, 9);
            Storage(root, new Vector3(4, .12f, 380), "ЛИЧНОЕ ХРАНИЛИЩЕ", "Запасной лагерь", palette);
            Guide(root, new Vector3(8, .12f, 380), "ПРОВОДНИК", palette);
            Wayfinding(root, palette);

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new IOException("S3_SCENE_SAVE_FAILED");
            AssetDatabase.SaveAssets();
            Debug.Log("S3_SCENE_CREATED " + ScenePath + " version=" + Version);
        }

        static void SeamRamp(Transform parent, Palette p)
        {
            var root = Root("Доступный переход лагеря на дорогу / z22", parent).transform;
            Box(root, "Верхний подход", new Vector3(0, .99f, 21), new Vector3(6.4f, .12f, 2), p.Concrete);
            float run = 6.5f, rise = 1.07f, angle = Mathf.Atan2(rise, run) * Mathf.Rad2Deg;
            var ramp = Box(root, "Пандус / уклон 9.4°", new Vector3(0, .435f, 25.25f), new Vector3(6.4f, .16f, Mathf.Sqrt(run * run + rise * rise)), p.Concrete);
            ramp.transform.localRotation = Quaternion.Euler(angle, 0, 0);
            // Декоративные полосы следуют уклону и не создают невидимых препятствий.
            foreach (int side in new[] { -1, 1 })
            {
                var stripe = Box(root, "Кромка пандуса", new Vector3(side * 3.02f, .53f, 25.25f), new Vector3(.14f, .025f, 6.55f), p.Ochre, false);
                stripe.transform.localRotation = ramp.transform.localRotation;
            }
            Box(root, "Нижний подход", new Vector3(0, -.085f, 29.1f), new Vector3(6.4f, .12f, 1.4f), p.Concrete);
        }

        static void RoadPlatform(Transform parent, Vector3 point, string title, Palette p, float width = 4.6f)
        {
            var root = Root(title, parent).transform; root.localPosition = point;
            Box(root, "Низкий твёрдый настил", new Vector3(0, -.015f, 0), new Vector3(width, .19f, 4), p.Concrete);
            // Ступени ниже допустимой для CharacterController высоты .35 м.
            Box(root, "Ступень с юга", new Vector3(0, -.015f, -2.35f), new Vector3(width, .09f, .7f), p.Timber);
            Box(root, "Ступень с севера", new Vector3(0, -.015f, 2.35f), new Vector3(width, .09f, .7f), p.Timber);
        }

        static void Storage(Transform parent, Vector3 point, string title, string subtitle, Palette p)
        {
            var root = Station(parent, title + " / " + subtitle, point);
            Box(root, "Стальной корпус", new Vector3(0, .95f, .8f), new Vector3(1.55f, 1.9f, .65f), p.Steel);
            foreach (int side in new[] { -1, 1 })
            {
                Box(root, "Дверца секции", new Vector3(side * .38f, .95f, .458f), new Vector3(.7f, 1.75f, .025f), p.Olive, false);
                Box(root, "Ручка секции", new Vector3(side * .13f, 1, .42f), new Vector3(.045f, .22f, .06f), p.Ochre, false);
            }
            Canopy(root, 3.3f, p);
            Sign(root, title + "\n" + subtitle, new Vector3(0, 2.35f, .24f), 3.2f, .75f, p);
        }

        static void Entrance(Transform parent, Vector3 point, bool faction, Palette p)
        {
            var root = Station(parent, faction ? "ОТДЕЛЬНЫЙ ВХОД ГРУППИРОВКИ" : "ОБЩИЙ СПУСК", point);
            // Вход группировки смещён к западу от сохранённой перегородки S2 при x=-9.5.
            float shift = faction ? -1.1f : 0;
            var portal = Root("Открытый проём / подход свободен", root).transform;
            portal.localPosition = new Vector3(shift, 0, .7f);
            foreach (int side in new[] { -1, 1 })
            {
                Box(portal, "Железобетонный откос", new Vector3(side * 1.15f, 1.1f, .3f), new Vector3(.35f, 2.2f, .8f), p.Concrete);
                Box(portal, "Сигнальная полоса", new Vector3(side * 1.15f, 1.1f, -.115f), new Vector3(.2f, 1.9f, .025f), faction ? p.Ochre : p.Olive, false);
            }
            Box(portal, "Перемычка", new Vector3(0, 2.2f, .3f), new Vector3(2.65f, .3f, 1.1f), p.Concrete);
            // Проём свободен; переход в интерьер фиксирует игровой сервер.
            Box(portal, "Теневой фон входа", new Vector3(0, 1.1f, .77f), new Vector3(1.9f, 2, .02f), p.Dark, false);
            for (int i = 0; i < 3; i++)
                Box(portal, "Реальная ступень входа " + (i + 1), new Vector3(0, .035f * (i + 1), -.7f + i * .35f), new Vector3(1.85f, .07f * (i + 1), .36f), p.Steel);
            Sign(portal, faction ? "ВХОД ГРУППИРОВКИ\nСобственный бункер" : "ОБЩИЙ СПУСК\nЛичные комнаты · отряды", new Vector3(0, 2.7f, -.15f), 3.25f, .8f, p);
        }

        static void Guide(Transform parent, Vector3 point, string title, Palette p)
        {
            var root = Station(parent, title, point);
            Person(root, new Vector3(.45f, 0, .85f), p);
            Box(root, "Походный рюкзак", new Vector3(.45f, 1.05f, 1.13f), new Vector3(.5f, .65f, .24f), p.Timber, false);
            Box(root, "Ножка карты", new Vector3(-.65f, .8f, .95f), new Vector3(.12f, 1.6f, .15f), p.Steel);
            Box(root, "Карта маршрутов", new Vector3(-.65f, 1.6f, .8f), new Vector3(1, .8f, .12f), p.Paper, false);
            for (int i = 0; i < 3; i++)
            {
                var line = Box(root, "Линия маршрута", new Vector3(-.65f + i * .2f, 1.6f, .731f), new Vector3(.035f, .56f, .01f), p.Olive, false);
                line.transform.localRotation = Quaternion.Euler(0, 0, -25 + i * 25);
            }
            Sign(root, title + "\nЗастава ↔ запасной лагерь", new Vector3(0, 2.45f, .35f), 3.4f, .75f, p);
        }

        static void Booth(Transform parent, Vector3 point, string title, bool auction, Palette p)
        {
            var root = Station(parent, title, point);
            Canopy(root, 3.4f, p);
            Box(root, "Прилавок", new Vector3(0, .94f, .8f), new Vector3(1.8f, .12f, .9f), p.Timber);
            foreach (int side in new[] { -1, 1 }) Box(root, "Тумба прилавка", new Vector3(side * .63f, .44f, .8f), new Vector3(.35f, .88f, .75f), p.Steel);
            Person(root, new Vector3(0, 0, 1.5f), p);
            Box(root, "Папка заявлений", new Vector3(-.4f, 1.015f, .65f), new Vector3(.42f, .025f, .34f), p.Paper, false);
            if (auction)
            {
                Box(root, "Молоток торгов / ручка", new Vector3(.45f, 1.055f, .64f), new Vector3(.3f, .045f, .045f), p.Timber, false);
                Box(root, "Молоток торгов / голова", new Vector3(.57f, 1.08f, .64f), new Vector3(.1f, .12f, .22f), p.Ochre, false);
            }
            Sign(root, title + (auction ? "\nТорги · выдача покупок" : "\nЗадания · группы · документы"), new Vector3(0, 2.35f, .24f), 3.7f, .75f, p);
        }

        static void Canopy(Transform root, float width, Palette p)
        {
            Box(root, "Козырёк", new Vector3(0, 2.84f, 1.05f), new Vector3(width, .12f, 2), p.Olive);
            foreach (int side in new[] { -1, 1 }) Box(root, "Задняя стойка", new Vector3(side * (width / 2 - .12f), 1.4f, 1.8f), new Vector3(.1f, 2.8f, .1f), p.Steel);
        }
        static void Person(Transform root, Vector3 point, Palette p)
        {
            var person = Root("Служащий / оригинальная стилизованная модель", root).transform; person.localPosition = point;
            Box(person, "Габарит тела / коллизия", new Vector3(0, .88f, 0), new Vector3(.5f, 1.76f, .42f), p.Olive);
            foreach (int side in new[] { -1, 1 })
            {
                Box(person, "Штанина", new Vector3(side * .15f, .4f, -.025f), new Vector3(.21f, .8f, .43f), p.Steel, false);
                Box(person, "Рука", new Vector3(side * .34f, 1.15f, -.06f), new Vector3(.16f, .62f, .23f), p.Olive, false);
            }
            Box(person, "Лицо", new Vector3(0, 1.67f, -.2f), new Vector3(.3f, .32f, .15f), p.Skin, false);
            Box(person, "Кепка", new Vector3(0, 1.87f, -.04f), new Vector3(.38f, .12f, .46f), p.Timber, false);
        }
        static void Wayfinding(Transform root, Palette p)
        {
            var post = Station(root, "Указатель услуг заставы", new Vector3(1.5f, 1.025f, 13.8f));
            Box(post, "Столб", new Vector3(0, 1.25f, 0), new Vector3(.14f, 2.5f, .14f), p.Timber);
            Sign(post, "← БУНКЕРЫ    ХРАНИЛИЩЕ →\nЗАДАНИЯ · АУКЦИОН · ПРОВОДНИК →", new Vector3(0, 2.2f, -.08f), 5, .8f, p);
        }

        static Palette CreatePalette()
        {
            Directory.CreateDirectory(MaterialRoot); AssetDatabase.Refresh();
            return new Palette
            {
                Concrete = Material("S3 Concrete", new Color(.32f, .34f, .31f)),
                Steel = Material("S3 Steel", new Color(.18f, .24f, .24f)),
                Timber = Material("S3 Timber", new Color(.3f, .21f, .12f)),
                Olive = Material("S3 Olive", new Color(.31f, .38f, .24f)),
                Ochre = Material("S3 Ochre", new Color(.91f, .59f, .14f)),
                Paper = Material("S3 Paper", new Color(.88f, .82f, .63f)),
                Skin = Material("S3 Skin", new Color(.65f, .44f, .31f)),
                Dark = Material("S3 Shadow", new Color(.055f, .065f, .06f)),
                Font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf")
            };
        }
        static Material Material(string name, Color color)
        {
            string path = MaterialRoot + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (shader == null) throw new InvalidOperationException("S3_MATERIAL_SHADER_MISSING");
            material = new Material(shader) { name = name, color = color };
            AssetDatabase.CreateAsset(material, path); return material;
        }
        static void Sign(Transform parent, string text, Vector3 point, float width, float height, Palette p)
        {
            Box(parent, "Основа таблички", point + new Vector3(0, 0, .045f), new Vector3(width, height, .07f), p.Steel, false);
            Text(parent, text, point, .06f, 0, p);
            Text(parent, text, point + new Vector3(0, 0, .09f), .06f, 180, p);
        }
        static void Text(Transform parent, string value, Vector3 point, float size, float yaw, Palette p)
        {
            var go = Root("Надпись / " + value.Replace('\n', ' '), parent);
            go.transform.localPosition = point; go.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            var text = go.AddComponent<TextMesh>(); text.text = value; text.font = p.Font;
            text.fontSize = 48; text.characterSize = size; text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center; text.color = new Color(1, .94f, .75f); text.richText = false;
            go.GetComponent<MeshRenderer>().sharedMaterial = p.Font.material;
        }
        static Transform Station(Transform parent, string title, Vector3 point)
        {
            var root = Root(title, parent).transform; root.localPosition = point; return root;
        }
        static GameObject Root(string name, Transform parent)
        {
            var root = new GameObject(name); root.transform.SetParent(parent, false); return root;
        }
        static GameObject Box(Transform parent, string name, Vector3 point, Vector3 size, Material material, bool collision = true)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube); box.name = name; box.transform.SetParent(parent, false);
            box.transform.localPosition = point; box.transform.localScale = size; box.GetComponent<Renderer>().sharedMaterial = material;
            if (!collision) UnityEngine.Object.DestroyImmediate(box.GetComponent<Collider>());
            return box;
        }
        static void RequireCleanScenes()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("S3_UNSAVED_SCENE");
        }

        // Прежние пути упаковки лаунчера сохраняются; продукт и версия сборки принадлежат S3.
        public static void BuildMacClient() => Build(BuildTarget.StandaloneOSX, false, "Builds/S1/macOS/DevGameS1.app");
        public static void BuildWindowsClient() => Build(BuildTarget.StandaloneWindows64, false, "Builds/S1/windows/DevGameS1.exe");
        public static void BuildLinuxArm64Server()
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.StandaloneLinux64 || EditorUserBuildSettings.standaloneBuildSubtarget != StandaloneBuildSubtarget.Server)
                throw new InvalidOperationException("S3_ARM64_REQUIRES_CLI_Linux64_AND_standaloneBuildSubtarget_Server");
            var previous = PlayerSettings.GetScriptingBackend(NamedBuildTarget.Server);
            var architecture = UnityEditor.LinuxStandalone.UserBuildSettings.architecture;
            try
            {
                UnityEditor.LinuxStandalone.UserBuildSettings.architecture = UnityEditor.Build.OSArchitecture.ARM64;
                PlayerSettings.SetScriptingBackend(NamedBuildTarget.Server, ScriptingImplementation.IL2CPP);
                Build(BuildTarget.StandaloneLinux64, true, "Builds/S1/linux-arm64/DevGameS1Server");
                byte[] elf = File.ReadAllBytes("Builds/S1/linux-arm64/DevGameS1Server");
                if (elf.Length < 20 || elf[18] != 183 || elf[19] != 0) throw new InvalidOperationException("S3_ARM64_OUTPUT_ARCH_MISMATCH");
                Debug.Log("S3_ARM64_OUTPUT_VERIFIED");
            }
            finally
            {
                PlayerSettings.SetScriptingBackend(NamedBuildTarget.Server, previous);
                UnityEditor.LinuxStandalone.UserBuildSettings.architecture = architecture;
            }
        }
        // ImportPackage завершает импорт после возврата метода; batch invocation без -quit.
        public static void ImportPresentationResources()
        {
            if(AssetDatabase.FindAssets("t:TMP_Settings",new[]{"Assets"}).Length>0){EnsurePresentationSupport();EditorApplication.Exit(0);return;}
            var package=UnityEditor.PackageManager.PackageInfo.FindForAssetPath("Packages/com.unity.ugui");
            string archive=package==null?"":Path.Combine(package.resolvedPath,"Package Resources","TMP Essential Resources.unitypackage");
            if(!File.Exists(archive))throw new FileNotFoundException("S3_TMP_ESSENTIALS_MISSING");
            double deadline=EditorApplication.timeSinceStartup+90;
            EditorApplication.update+=()=>{if(EditorApplication.timeSinceStartup>deadline){Debug.LogError("S3_TMP_IMPORT_TIMEOUT");EditorApplication.Exit(1);}};
            AssetDatabase.importPackageFailed+=(name,error)=>{Debug.LogError("S3_TMP_IMPORT_FAILED");EditorApplication.Exit(1);};
            AssetDatabase.importPackageCompleted+=name=>{EditorApplication.delayCall+=()=>{try{AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);EnsurePresentationSupport();EditorApplication.Exit(0);}catch(Exception e){Debug.LogError("S3_TMP_IMPORT_FINALIZE "+e.GetType().Name);EditorApplication.Exit(1);}};};
            AssetDatabase.ImportPackage(archive,false);Debug.Log("S3_TMP_IMPORT_SCHEDULED");
        }
        [MenuItem("DevGame/S3/Prepare bundled TMP support")]
        public static void EnsurePresentationSupport()
        {
            if(AssetDatabase.FindAssets("t:TMP_Settings",new[]{"Assets"}).Length==0)throw new InvalidOperationException("S3_TMP_SETTINGS_MISSING");
            var graphics=AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset");
            if(graphics.Length==0)throw new InvalidOperationException("S3_GRAPHICS_SETTINGS_MISSING");
            var serialized=new SerializedObject(graphics[0]);var shaders=serialized.FindProperty("m_AlwaysIncludedShaders");
            foreach(string name in new[]{"TextMeshPro/Mobile/Distance Field","TextMeshPro/Distance Field","TextMeshPro/Sprite"}){
                var shader=Shader.Find(name);if(shader==null)throw new InvalidOperationException("S3_TMP_SHADER_MISSING");
                bool found=false;for(int i=0;i<shaders.arraySize;i++)if(shaders.GetArrayElementAtIndex(i).objectReferenceValue==shader)found=true;
                if(!found){int i=shaders.arraySize;shaders.InsertArrayElementAtIndex(i);shaders.GetArrayElementAtIndex(i).objectReferenceValue=shader;}
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();AssetDatabase.SaveAssets();Debug.Log("S3_TMP_SUPPORT_READY");
        }
        static void Build(BuildTarget target, bool server, string path)
        {
            RequireCleanScenes();
            if(!server)EnsurePresentationSupport();
            if (!File.Exists(PresentationScenePath)) throw new FileNotFoundException("S3_PRESENTATION_SCENE_MISSING", PresentationScenePath);
            string activeScene = PresentationScenePath;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            S1Builder.ActiveScenePath = activeScene;
            PlayerSettings.productName = "DevGameS3";
            PlayerSettings.bundleVersion = Version;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Standalone, "com.devgame.s3");
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { activeScene }, target = target,
                subtarget = (int)(server ? StandaloneBuildSubtarget.Server : StandaloneBuildSubtarget.Player),
                locationPathName = path, options = BuildOptions.Development
            });
            if (report.summary.result != BuildResult.Succeeded) throw new InvalidOperationException("S3_BUILD_FAILED " + report.summary.result);
            string root = Path.GetDirectoryName(path);
            string entrypoint = target == BuildTarget.StandaloneOSX ? Path.GetFileName(path) + "/Contents/MacOS/DevGameS3" : Path.GetFileName(path);
            string executable = Path.Combine(root, entrypoint);
            using (var stream = File.OpenRead(executable))
            using (var sha = SHA256.Create())
                File.WriteAllText(Path.Combine(root, "s3-build.json"), JsonUtility.ToJson(new BuildIdentity
                {
                    target = target.ToString(), role = server ? "server" : "client", entrypoint = entrypoint,
                    entrypoint_sha256 = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant()
                }, true));
            Debug.Log("S3_BUILD_SUCCEEDED " + Version + " " + target + " server=" + server);
        }
    }
}
