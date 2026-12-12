using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace DevGame.S1
{
    // Авторская геометрия DevGame. Владение, инвентарь, аренда и права остаются в домене.
    // Сервер и клиент используют одинаковые сохранённые позиции и физическую геометрию.
    public sealed class S3WorldPresentation : MonoBehaviour
    {
        sealed class RoomView
        {
            public Transform Root, EndWall;
            public Vector3 Origin;
            public int Level;
            public Guid Id;
            public Collider[] RequiredColliders=Array.Empty<Collider>();
        }
        sealed class EquipmentView
        {
            public GameObject Root;
            public S3StorageEquipmentKind Kind;
        }

        readonly Dictionary<Guid, RoomView> rooms = new Dictionary<Guid, RoomView>();
        readonly Dictionary<Guid, EquipmentView> equipmentViews = new Dictionary<Guid, EquipmentView>();
        readonly List<Material> ownedMaterials = new List<Material>();
        Material concrete, steel, timber, cloth, paper, amber, skin;
        Font font;

        Guid s4RoomWorld;
        string s4RoomGeneration;
        public void ConfigureS4RoomScope(Guid worldId,string generation)
        {
            if(worldId==Guid.Empty||string.IsNullOrWhiteSpace(generation))throw new ArgumentException("S4_ROOM_SCOPE");
            if(s4RoomWorld!=Guid.Empty&&(s4RoomWorld!=worldId||s4RoomGeneration!=generation))throw new InvalidOperationException("S4_ROOM_SCOPE_CHANGED");
            s4RoomWorld=worldId;s4RoomGeneration=generation;
            foreach(var view in rooms.Values){BindS4RoomStructure(view);OwnS4Room(view);}
        }
        void BindS4RoomStructure(RoomView room)
        {
            if(s4RoomWorld==Guid.Empty||room.Root==null)return;
            var marker=room.Root.GetComponent<S4ShelterStructure>()??room.Root.gameObject.AddComponent<S4ShelterStructure>();
            marker.StructureId=room.Id.ToString("N");marker.BindScope(s4RoomWorld,"bunker:"+room.Id.ToString("N"),s4RoomGeneration);
        }
        S4PhysicsSpaces Spaces => GetComponent<S4WorldBootstrap>()?.PhysicsSpaces;
        void OwnS4Room(RoomView view)
        {
            if(s4RoomWorld==Guid.Empty)return;
            var spaces=Spaces??throw new InvalidOperationException("S4_ROOM_PHYSICS_OWNER_REQUIRED");
            spaces.OwnRoom(view.Id,view.Root.gameObject,view.RequiredColliders,s4RoomWorld,s4RoomGeneration);
        }
        public bool IsRoomGeometryReady(Vector3 position)=>TryRoomGeometryReady(position,out bool ready)&&ready;
        public bool TryRoomGeometryReady(Vector3 position,out bool ready)
        {
            ready=false;
            if(s4RoomWorld!=Guid.Empty)return false; // S4 требует явный room UID, XYZ не являются identity.
            if(!Finite(position.x)||!Finite(position.y)||!Finite(position.z))return false;
            foreach(var room in rooms.Values)
            {
                Vector3 local=position-room.Origin;
                if(room.Level<1||Mathf.Abs(local.x)>=9||local.z<=-2||local.z>=8+3*(room.Level-1)||local.y<-.1f||local.y>=3.4f)continue;
                ready=s4RoomWorld!=Guid.Empty&&room.Root!=null&&room.Root.gameObject.activeInHierarchy&&room.RequiredColliders.Length>=2+4*room.Level&&
                    room.RequiredColliders.All(c=>c!=null&&c.enabled&&!c.isTrigger&&c.gameObject.activeInHierarchy);
                return true;
            }
            return false;
        }
        public bool IsRoomGeometryReady(Guid roomId)
        {
            if(s4RoomWorld!=Guid.Empty&&!(Spaces?.RoomReady(roomId)??false))return false;
            return roomId!=Guid.Empty&&s4RoomWorld!=Guid.Empty&&rooms.TryGetValue(roomId,out var room)&&room.Level>=1&&
                room.Root!=null&&room.Root.gameObject.activeInHierarchy&&room.RequiredColliders.Length>=2+4*room.Level&&
                room.RequiredColliders.All(c=>c!=null&&c.enabled&&!c.isTrigger&&c.gameObject.activeInHierarchy);
        }
        public bool IsRoomCollisionReady(Guid roomId,Vector3 position,float radius)
        {
            if(s4RoomWorld!=Guid.Empty&&!(Spaces?.RoomReady(roomId)??false))return false;
            if(roomId==Guid.Empty||s4RoomWorld==Guid.Empty||!rooms.TryGetValue(roomId,out var room)||
                !Finite(position.x)||!Finite(position.y)||!Finite(position.z)||!Finite(radius)||radius<0||
                room.Root==null||!room.Root.gameObject.activeInHierarchy||room.Level<1||
                room.RequiredColliders.Length<2+4*room.Level||!room.RequiredColliders.All(c=>c!=null&&c.enabled&&!c.isTrigger&&c.gameObject.activeInHierarchy))return false;
            Vector3 local=position-room.Origin;
            return Mathf.Abs(local.x)+radius<9&&local.z-radius>-2&&local.z+radius<8+3*(room.Level-1)&&local.y>=-.1f&&local.y<3.4f;
        }
        public bool IsRoomCollisionReady(Vector3 position,float radius)
        {
            if(s4RoomWorld!=Guid.Empty)return false; // Не разрешать scope-less readiness внутри S4.
            if(!Finite(position.x)||!Finite(position.y)||!Finite(position.z)||!Finite(radius)||radius<0)return false;
            foreach(var room in rooms.Values){
                if(room.Level<1||room.Root==null||!room.Root.gameObject.activeInHierarchy)continue;
                Vector3 local=position-room.Origin;float end=8+3*(room.Level-1);
                if(Mathf.Abs(local.x)+radius<9&&local.z-radius> -2&&local.z+radius<end&&local.y>=-.1f&&local.y<3.4f)return true;
            }
            return false;
        }

        public void ApplyRooms(IEnumerable<S3StorageBunker> bunkers)
        {
            if (bunkers == null) throw new ArgumentNullException(nameof(bunkers));
            EnsureMaterials();
            var seen = new HashSet<Guid>();
            foreach (var bunker in bunkers)
            {
                if (bunker == null || bunker.Id == Guid.Empty || !seen.Add(bunker.Id) || bunker.Level < 1 || bunker.Level > 3)
                    throw new InvalidOperationException("S3_PRESENTATION_INVALID_ROOM");
                var origin = Point(bunker.InteriorOrigin);
                if (!rooms.TryGetValue(bunker.Id, out var view))
                {
                    foreach (var existing in rooms.Values)
                        if (Mathf.Abs(existing.Origin.x - origin.x) < 20 && Mathf.Abs(existing.Origin.z - origin.z) < 20 && Mathf.Abs(existing.Origin.y - origin.y) < 5)
                            throw new InvalidOperationException("S3_PRESENTATION_OVERLAPPING_ROOMS");
                    view = CreateRoom(bunker, origin);
                    rooms.Add(bunker.Id, view);
                }
                else if ((view.Origin - origin).sqrMagnitude > .0001f)
                    throw new InvalidOperationException("S3_PRESENTATION_ROOM_ORIGIN_CHANGED");

                // Добавляем секции; понижение, отсутствие и закрытие не удаляют занятое пространство.
                while (view.Level < bunker.Level)
                {
                    int next = view.Level + 1;
                    float from = next == 1 ? -2 : 8 + 3 * (next - 2);
                    float to = next == 1 ? 8 : 8 + 3 * (next - 1);
                    AddSection(view.Root, next, from, to);
                    view.Level = next;
                    // Торцевая граница перемещается только после появления нового пола.
                    view.EndWall.localPosition = new Vector3(0, 1.7f, to + .1f);
                    view.RequiredColliders=view.Root.GetComponentsInChildren<Collider>(true).Where(c=>c.enabled&&!c.isTrigger&&!equipmentViews.Values.Any(e=>e.Root!=null&&c.transform.IsChildOf(e.Root.transform))).ToArray();
                }
                BindS4RoomStructure(view);OwnS4Room(view);
            }
        }

        public void ApplyEquipment(IEnumerable<S3StorageEquipment> equipment)
        {
            if (equipment == null) throw new ArgumentNullException(nameof(equipment));
            EnsureMaterials();
            var retained = new HashSet<Guid>();
            foreach (var item in equipment)
            {
                if (item == null || item.Id == Guid.Empty || !retained.Add(item.Id))
                    throw new InvalidOperationException("S3_PRESENTATION_INVALID_EQUIPMENT");
                // Снятая покупка остаётся в состоянии; в мире ей не нужна собственная модель.
                if (item.BunkerId == Guid.Empty || item.Slot < 0) { retained.Remove(item.Id); continue; }
                Vector3 position = Point(item.Position);
                if (!equipmentViews.TryGetValue(item.Id, out var view))
                {
                    view = new EquipmentView { Root = Root("Оснащение / " + item.Id.ToString("N"), transform), Kind = item.Kind };
                    CreateEquipment(view.Root.transform, item.Kind);
                    equipmentViews.Add(item.Id, view);
                }
                else if (view.Kind != item.Kind)
                    throw new InvalidOperationException("S3_PRESENTATION_EQUIPMENT_KIND_CHANGED");
                view.Root.transform.position = position;
                if(s4RoomWorld!=Guid.Empty)
                {
                    if(!rooms.TryGetValue(item.BunkerId,out var room)||!IsRoomGeometryReady(item.BunkerId))throw new InvalidOperationException("S4_EQUIPMENT_ROOM_UNKNOWN");
                    view.Root.transform.SetParent(null,true);
                    Spaces.OwnRoomObject(item.BunkerId,view.Root);
                    view.Root.transform.SetParent(room.Root,true);
                }
            }
            var removed = new List<Guid>();
            foreach (var pair in equipmentViews)
                if (!retained.Contains(pair.Key)) removed.Add(pair.Key);
            foreach (var id in removed)
            {
                var prop = equipmentViews[id].Root;
                prop.SetActive(false);
                Destroy(prop); // Здесь только свои модели, без предметов или персонажей игроков.
                equipmentViews.Remove(id);
            }
        }

        RoomView CreateRoom(S3StorageBunker bunker, Vector3 origin)
        {
            var root = Root("Бункер / " + bunker.Id.ToString("N"), s4RoomWorld==Guid.Empty?transform:null).transform;
            root.position = origin;
            Box(root, "Передняя стена", new Vector3(0, 1.7f, -2.1f), new Vector3(18.4f, 3.4f, .2f), concrete);
            var end = Box(root, "Переносной торец расширения", new Vector3(0, 1.7f, 8.1f), new Vector3(18.4f, 3.4f, .2f), concrete).transform;
            string name = bunker.Kind == S3StorageBunkerKind.Personal ? "ЛИЧНАЯ КОМНАТА" : bunker.Kind == S3StorageBunkerKind.Squad ? "БУНКЕР ОТРЯДА" : "БУНКЕР ГРУППИРОВКИ";
            Label(root, name + "\nВыход — через управление бункером", new Vector3(0, 2.4f, -1.97f), .065f, 180);
            // Прибытие (0,0,0) и центральный подход свободны от оснащения.
            Box(root, "Метка выхода", new Vector3(0, .006f, .7f), new Vector3(1.7f, .01f, .35f), amber, false);
            if (bunker.Kind == S3StorageBunkerKind.Faction)
            {
                var warehouse = Root("Физическая точка общего склада", root).transform;
                warehouse.localPosition = new Vector3(-6, 0, 3);
                Cabinet(warehouse, "ОБЩИЙ СКЛАД", true);
            }
            return new RoomView { Id=bunker.Id, Root = root, EndWall = end, Origin = origin };
        }

        void AddSection(Transform parent, int level, float from, float to)
        {
            var section = Root("Секция уровня " + level, parent).transform;
            float centre = (from + to) * .5f, depth = to - from;
            Box(section, "Пол / отметка 0 м", new Vector3(0, -.15f, centre), new Vector3(18, .3f, depth), concrete);
            Box(section, "Потолок", new Vector3(0, 3.5f, centre), new Vector3(18.4f, .2f, depth), concrete);
            foreach (int side in new[] { -1, 1 })
            {
                Box(section, "Боковая стена", new Vector3(side * 9.1f, 1.7f, centre), new Vector3(.2f, 3.4f, depth), concrete);
                Box(section, "Кабельный короб", new Vector3(side * 8.95f, 2.9f, centre), new Vector3(.07f, .12f, depth), steel, false);
            }
            int row = level - 1;
            for (int column = 0; column < 4; column++)
            {
                float x = -4 + 3 * column, z = 6 + 3 * row;
                Box(section, "Разметка места оснащения " + (row * 4 + column + 1), new Vector3(x, .009f, z + .7f), new Vector3(1.6f, .012f, 1.4f), steel, false);
            }
            // Плафон и локальный свет освещают удалённый интерьер независимо от лагерных источников.
            Box(section, "Плафон секции", new Vector3(0, 3.31f, centre), new Vector3(2, .12f, .5f), paper, false);
#if !UNITY_SERVER
            var lamp = Root("Свет секции", section).AddComponent<Light>();
            lamp.type = LightType.Point; lamp.range = 13; lamp.intensity = 2.1f;
            lamp.color = new Color(1, .86f, .64f); lamp.transform.localPosition = new Vector3(0, 2.85f, centre);
            lamp.shadows = LightShadows.None;
#endif
        }

        void CreateEquipment(Transform root, S3StorageEquipmentKind kind)
        {
            switch (kind)
            {
                case S3StorageEquipmentKind.Cupboard: Cabinet(root, "ШКАФ ХРАНЕНИЯ", false); break;
                case S3StorageEquipmentKind.RepairTable:
                    Desk(root, "РЕМОНТНЫЙ СТОЛ");
                    Box(root, "Тиски", new Vector3(-.35f, 1.06f, .65f), new Vector3(.3f, .2f, .25f), steel);
                    Box(root, "Ящик инструмента", new Vector3(.35f, 1.07f, .65f), new Vector3(.45f, .22f, .3f), amber);
                    break;
                case S3StorageEquipmentKind.Trader: Operator(root, "ТОРГОВЕЦ", false); break;
                case S3StorageEquipmentKind.QuestOperator: Operator(root, "ОПЕРАТОР ЗАДАНИЙ", true); break;
                case S3StorageEquipmentKind.Auction: Operator(root, "АУКЦИОНИСТ", true); break;
                case S3StorageEquipmentKind.Guide:
                    Person(root, new Vector3(.42f, 0, .8f));
                    Box(root, "Походный рюкзак", new Vector3(.42f, 1.05f, 1.02f), new Vector3(.42f, .62f, .24f), timber, false);
                    Box(root, "Стойка маршрутов", new Vector3(-.45f, 1.35f, .85f), new Vector3(.8f, .7f, .15f), steel);
                    Label(root, "ПРОВОДНИК", new Vector3(0, 2.35f, .5f), .07f);
                    break;
                default: throw new InvalidOperationException("S3_PRESENTATION_UNKNOWN_EQUIPMENT");
            }
        }

        void Cabinet(Transform root, string title, bool doubleDoor)
        {
            Box(root, "Корпус шкафа", new Vector3(0, 1, .75f), new Vector3(1.3f, 2, .6f), steel);
            Box(root, "Дверца", new Vector3(0, 1.02f, .438f), new Vector3(1.16f, 1.82f, .025f), cloth, false);
            if (doubleDoor) Box(root, "Шов дверей", new Vector3(0, 1.02f, .418f), new Vector3(.02f, 1.8f, .025f), steel, false);
            Box(root, "Ручка", new Vector3(.18f, 1.05f, .4f), new Vector3(.05f, .25f, .05f), amber, false);
            for (int i = 0; i < 3; i++) Box(root, "Вентиляционная щель", new Vector3(0, 1.55f + i * .08f, .417f), new Vector3(.65f, .025f, .02f), steel, false);
            Label(root, title, new Vector3(0, 2.24f, .4f), .065f);
        }

        void Operator(Transform root, string title, bool paperwork)
        {
            Desk(root, title);
            Person(root, new Vector3(0, 0, 1.35f));
            if (paperwork) Box(root, "Папка документов", new Vector3(-.25f, .976f, .6f), new Vector3(.42f, .025f, .32f), paper, false);
        }
        void Desk(Transform root, string title)
        {
            Box(root, "Столешница", new Vector3(0, .92f, .75f), new Vector3(1.5f, .1f, .8f), timber);
            foreach (float x in new[] { -.62f, .62f })
                Box(root, "Опора стола", new Vector3(x, .44f, .75f), new Vector3(.12f, .88f, .65f), steel);
            Label(root, title, new Vector3(0, 2.3f, .45f), .06f);
        }
        void Person(Transform parent, Vector3 point)
        {
            var human = Root("Служащий / авторская стилизованная модель", parent).transform;
            human.localPosition = point;
            Box(human, "Корпус / коллизия", new Vector3(0, .87f, 0), new Vector3(.5f, 1.74f, .44f), cloth);
            Box(human, "Левая штанина", new Vector3(-.15f, .39f, -.025f), new Vector3(.21f, .78f, .44f), steel, false);
            Box(human, "Правая штанина", new Vector3(.15f, .39f, -.025f), new Vector3(.21f, .78f, .44f), steel, false);
            Box(human, "Лицо", new Vector3(0, 1.66f, -.2f), new Vector3(.3f, .32f, .15f), skin, false);
            Box(human, "Кепка", new Vector3(0, 1.86f, -.04f), new Vector3(.38f, .12f, .46f), timber, false);
            foreach (int side in new[] { -1, 1 }) Box(human, "Рука", new Vector3(side * .34f, 1.15f, -.06f), new Vector3(.16f, .62f, .23f), cloth, false);
        }

        void EnsureMaterials()
        {
#if UNITY_SERVER
            return;
#else
            if (concrete != null) return;
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            concrete = Material("Бункер / бетон", new Color(.29f, .31f, .28f));
            steel = Material("Бункер / металл", new Color(.21f, .26f, .25f));
            timber = Material("Бункер / дерево", new Color(.29f, .21f, .13f));
            cloth = Material("Бункер / служебный зелёный", new Color(.32f, .39f, .25f));
            paper = Material("Бункер / бумага и свет", new Color(.9f, .85f, .67f));
            amber = Material("Бункер / охра", new Color(.91f, .6f, .17f));
            skin = Material("Бункер / лицо", new Color(.64f, .43f, .3f));
#endif
        }
        Material Material(string name, Color color)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (shader == null) throw new InvalidOperationException("S3_PRESENTATION_SHADER_MISSING");
            var material = new Material(shader) { name = name, color = color };
            ownedMaterials.Add(material); return material;
        }
        void Label(Transform parent, string text, Vector3 localPosition, float size, float yaw = 0)
        {
#if UNITY_SERVER
            return;
#else
            var go = Root(text.Replace('\n', ' '), parent);
            go.transform.localPosition = localPosition; go.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            var label = go.AddComponent<TextMesh>(); label.text = text; label.font = font;
            label.fontSize = 64; label.characterSize = size; label.anchor = TextAnchor.MiddleCenter;
            label.alignment = TextAlignment.Center; label.color = new Color(1, .93f, .72f); label.richText = false;
            go.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            var shader = GetComponent<S3ApprovedCameraStyle>()?.WorldTextShader;
            if (shader != null)
            {
                var physicalText = go.AddComponent<S3WorldText3D>();
                physicalText.Width = 4; physicalText.Height = .8f;
                physicalText.Configure(label, shader);
            }
#endif
        }
        static GameObject Root(string name, Transform parent)
        {
            var result = new GameObject(name); result.transform.SetParent(parent, false); return result;
        }
        static GameObject Box(Transform parent, string name, Vector3 point, Vector3 size, Material material, bool collision = true)
        {
#if UNITY_SERVER
            var box = new GameObject(name);if(collision)box.AddComponent<BoxCollider>();
#else
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube); box.name = name;
            box.GetComponent<Renderer>().sharedMaterial = material;
            if (!collision) { var collider = box.GetComponent<Collider>(); collider.enabled = false; Destroy(collider); }
#endif
            box.transform.SetParent(parent, false); box.transform.localPosition = point; box.transform.localScale = size;
            return box;
        }
        static Vector3 Point(S3StoragePoint point)
        {
            if (point == null || !Finite(point.X) || !Finite(point.Y) || !Finite(point.Z))
                throw new InvalidOperationException("S3_PRESENTATION_INVALID_POSITION");
            return new Vector3(point.X, point.Y, point.Z);
        }
        static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        void OnDestroy()
        {
            foreach (var material in ownedMaterials) if (material != null) Destroy(material);
        }
    }
}
