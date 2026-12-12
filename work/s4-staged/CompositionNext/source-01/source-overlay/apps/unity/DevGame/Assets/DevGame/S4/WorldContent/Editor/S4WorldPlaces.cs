using System;
using System.Collections.Generic;
using UnityEngine;

namespace DevGame.S4.WorldContent.Editor
{
    // Редактируемые собственные планы: размеры в метрах, открытые проезды, настоящие проёмы и лестницы.
    // Высокодетальный visual prefab впоследствии заменяет внешний вид по StructureId, сохраняя collision/anchors.
    internal sealed class S4WorldPlaces
    {
        public readonly List<WorldPart> Parts = new List<WorldPart>();
        public readonly List<AnchorRequest> Anchors = new List<AnchorRequest>();
        readonly S4WorldLandform field;
        HorizontalPlace place;
        int sequence;
        public S4WorldPlaces(S4WorldLandform landform)
        {
            field = landform;
            foreach (var p in field.Layout.pois) { place = p; sequence = 0; Compose(); }
        }
        void Compose()
        {
            Anchor("ground", "place-ground", 0, 0);
            Anchor("approach", "pedestrian-approach", 0, -45);
            switch (place.kind)
            {
                case "hub": Hub(); break;
                case "farm":
                    House("farmhouse", -24, 6, 12, 9, 2, 90); Shed("barn", 22, 15, 16, 24, 5);
                    Fence("paddock", -7, -28, 44, 20); Tank("silo-a", 29, -20, 3, 12); Tank("silo-b", 37, -20, 3, 10);
                    Cover("hay-stacks", -16, -20, 4, 2, 3); break;
                case "sawmill":
                    Shed("saw-hall", -18, 4, 18, 40, 5); Canopy("log-loading", 23, 8, 18, 34, 4);
                    House("foreman", -23, -32, 9, 7, 1, 0); LogYard(23, -25); break;
                case "quarry":
                    House("weigh-office", -45, -40, 12, 8, 1, 35); Tower("crusher", 34, 12, 6, 14);
                    Canopy("loading-bay", 39, -25, 12, 22, 5); Cover("stone-blocks", -12, 15, 5, 2.5f, 4);
                    Ramp("service-ramp", -32, 8, 6, 36, 7, 0); break;
                case "rail":
                    House("signal-box", -17, 10, 8, 7, 2, 0); Track(-42, 0, 95, 90);
                    Cover("buffer", 28, 14, 12, 1.4f, 2); Fence("crossing-fence", -20, -22, 32, 16); break;
                case "bridge":
                    Bridge(); House("bridge-watch", -285, -28, 9, 7, 1, 90); break;
                case "pump":
                    House("pump-hall", -16, 2, 18, 12, 1, 0); Tank("reservoir", 19, 16, 9, 4);
                    Tank("standpipe", 28, -15, 1.2f, 8); Pipe("intake", 0, 25, 38, 90); break;
                case "warehouse":
                    Shed("warehouse-west", -28, 8, 18, 46, 6); Shed("warehouse-east", 25, 8, 20, 38, 5);
                    House("gate-office", 0, -32, 10, 7, 1, 0); Cover("loading-platform", -9, 21, 14, 1, 18); break;
                case "power":
                    House("control-house", -29, -17, 14, 10, 1, 0); Fence("switchyard", 12, 12, 56, 58);
                    for (int i = 0; i < 4; i++) { Tower("gantry-" + i, -4 + i * 11, 20, 2, 8); Tank("transformer-" + i, -4 + i * 11, 2, 2.3f, 3.5f); }
                    break;
                case "tower":
                    Tower("water-tower", 0, 5, 3, 16); Tank("elevated-tank", 0, 5, 5, 5, 16);
                    House("valve-house", -20, -14, 8, 7, 1, 0); Stair("access-stair", 6, -5, 3.2f, 4.8f, 0); break;
                case "military":
                    House("guardhouse-west", -15, -5, 9, 7, 1, 90); House("guardhouse-east", 16, 12, 9, 7, 1, -90);
                    Canopy("vehicle-check", 0, 7, 8, 18, 4); Cover("barricade-west", -12, -25, 12, 1.2f, 2);
                    Cover("barricade-east", 12, 28, 12, 1.2f, 2); break;
                case "radio":
                    Tower("relay-mast", 0, 5, 2.5f, 32); House("radio-room", -20, -15, 12, 8, 1, 0);
                    Fence("mast-compound", 0, 8, 44, 54); Tank("generator-fuel", 19, -12, 2, 4); break;
                case "laboratory":
                    House("research-east", 15, 6, 22, 14, 2, 90); House("research-west", -25, 7, 18, 12, 2, -90);
                    Canopy("sample-reception", -4, -27, 16, 9, 4); Fence("laboratory-fence", 0, 8, 80, 72); break;
                case "camp":
                    for (int i = 0; i < 4; i++) House("cabin-" + i, i % 2 == 0 ? -18 : 18, -12 + i / 2 * 28, 9, 6, 1, i % 2 == 0 ? 90 : -90);
                    Canopy("common-kitchen", 0, 34, 12, 9, 3); Cover("fire-ring", 0, 0, 3, .3f, 3); break;
                case "chapel":
                    House("nave", 0, 7, 11, 24, 1, 0); Tower("bell-tower", 0, -14, 4, 13);
                    Fence("burial-garden", 23, 10, 22, 34); for (int i = 0; i < 6; i++) Cover("grave-" + i, 18 + i % 2 * 8, i / 2 * 10, 1, .8f, 2.2f); break;
                case "gas":
                    House("shop", -18, 8, 14, 9, 1, 90); Canopy("pump-canopy", 10, -3, 24, 14, 4.5f);
                    for (int i = 0; i < 3; i++) Cover("fuel-pump-" + i, 0 + i * 9, -3, 1.2f, 1.8f, .8f);
                    Tank("fuel-tank", 24, 25, 3, 5); break;
                case "factory":
                    Shed("machine-hall", -24, 8, 28, 62, 8); House("administration", 28, -20, 20, 12, 2, 0);
                    Tower("chimney", 29, 28, 3, 28); Canopy("dispatch", 9, 27, 16, 25, 6); break;
                case "village":
                    for (int i = 0; i < 6; i++) House("dwelling-" + i, i % 2 == 0 ? -28 : 28, -38 + i / 2 * 35, 10 + i % 3, 8, i == 3 ? 2 : 1, i % 2 == 0 ? 90 : -90);
                    Canopy("well", 0, 5, 4, 4, 2.7f); break;
                case "canal":
                    House("lock-house", -24, -12, 10, 8, 1, 90); Cover("lock-wall-west", -8, 12, 2, 4, 65);
                    Cover("lock-wall-east", 8, 12, 2, 4, 65); Bridge("lock-footbridge", 0, 12, 24, 4); break;
                case "ravine":
                    House("ranger-hut", -52, -18, 8, 7, 1, 30); Bridge("ravine-footbridge", 0, 5, 100, 3);
                    for (int i = 0; i < 5; i++) Cover("rock-cover-" + i, -20 + i * 10, 22 + i % 2 * 12, 5, 2 + i % 3, 4); break;
                case "earthworks":
                    for (int i = 0; i < 4; i++) { Cover("revetment-" + i, -30 + i * 20, 12, 13, 1.7f, 2); Cover("traverse-" + i, -25 + i * 20, 4, 2, 1.7f, 12); }
                    House("dugout", -12, -20, 12, 8, 1, 0); break;
                case "helipad":
                    Cover("landing-slab", 0, 8, 40, .18f, 40); House("flight-office", -34, -23, 12, 9, 1, 90);
                    Canopy("rescue-shelter", 29, -18, 14, 12, 4); Tank("aviation-fuel", 32, 26, 3.5f, 6); break;
                default: throw new InvalidOperationException("S4_PLACE_RECIPE_MISSING " + place.id + ":" + place.kind);
            }
            if (place.kind == "bridge")
            {
                Anchors.Find(a => a.Id == place.id + "/ground").Expected.y = field.PlaceY(place.id);
                Anchors.Find(a => a.Id == place.id + "/approach").Expected = new Vector3(place.x - 275, field.PlaceY(place.id), place.z);
                Anchor("search-a", "search-source-candidate", -40, 0); Anchor("search-b", "search-source-candidate", 40, 0);
                Anchors[Anchors.Count - 1].Expected.y = Anchors[Anchors.Count - 2].Expected.y = field.PlaceY(place.id);
            }
            else
            {
                if (place.kind == "canal") Anchors.Find(a => a.Id == place.id + "/ground").Expected = Ground(-24, 0);
                if (place.kind == "ravine") Anchors.Find(a => a.Id == place.id + "/ground").Expected = new Vector3(place.x, field.PlaceY(place.id), place.z + 5);
                Anchor("search-a", "search-source-candidate", -8, -30); Anchor("search-b", "search-source-candidate", 14, 28);
            }
        }
        void Hub()
        {
            if (place.id == "zastava")
            {
                // Исходные сервисы и весь S3 коридор входят в LegacyGroundPatch в неизменных XYZ.
                House("outer-workshop", -51, 20, 18, 12, 1, 90); Canopy("vehicle-yard", 52, 8, 20, 25, 4.5f);
                Service("trader", 0, 6); Service("registrar", 6, 10); Service("storage", 4, 6);
                Service("guide", 8, 6); Service("auction", 10, 10); Service("workshop", -6, 6);
                Anchor("garage", "garage-entry", 51, -12); Anchor("water", "water-service", -12, 33);
            }
            else if (place.id == "depot")
            {
                Shed("engine-shed", -35, 12, 24, 58, 7); House("dispatch", 28, 23, 18, 12, 2, 180);
                Canopy("market-platform", 25, -23, 24, 16, 4); Track(-34, 3, 108, 0);
                Cover("loading-ramp", 0, 29, 16, .8f, 30); HubServices(9, -13);
                Anchor("garage", "garage-entry", -10, -38); Anchor("water", "water-service", 40, -12);
            }
            else if (place.id == "station")
            {
                House("passenger-hall", -24, 4, 24, 16, 2, 90); Cover("platform", 16, 8, 10, .45f, 86);
                Canopy("platform-canopy", 17, 10, 8, 58, 4); Track(31, 10, 115, 0);
                House("signal-workshop", -26, 38, 12, 10, 1, 0); HubServices(-7, -25);
                Anchor("garage", "garage-entry", -38, -30); Anchor("water", "water-service", -4, 30);
            }
            else throw new InvalidOperationException("S4_HUB_RECIPE " + place.id);
            Anchor("npc-arrival", "npc-spawn-candidate", -9, -37);
            Anchor("spawn", "player-arrival-candidate", 2, -25);
        }
        void HubServices(float x, float z)
        {
            string[] kinds = { "trader", "registrar", "storage", "guide", "auction", "workshop" };
            for (int i = 0; i < kinds.Length; i++) Service(kinds[i], x + i % 3 * 3, z + i / 3 * 4);
        }
        void Service(string id, float x, float z) => Anchor(id, "service-" + id, x, z);
        void Anchor(string id, string kind, float x, float z)
        {
            float wx = place.x + x, wz = place.z + z;
            Anchors.Add(new AnchorRequest { Id = place.id + "/" + id, PlaceId = place.id, Kind = kind,
                Expected = new Vector3(wx, field.Height(wx, wz), wz) });
        }
        WorldPart Part(string structure, string label, Vector3 point, Vector3 size, string material = "concrete", float yaw = 0, bool detail = false, string shape = "box")
        {
            var part = new WorldPart { Id = place.id + "/" + structure + "/" + label + "-" + sequence++, StructureId = place.id + "/" + structure,
                MaterialRole = material, Position = point, Size = size, Rotation = Quaternion.Euler(0, yaw, 0), Detail = detail, Shape = shape };
            Parts.Add(part); return part;
        }
        Vector3 Ground(float x, float z)
        {
            x += place.x; z += place.z; return new Vector3(x, field.Height(x, z), z);
        }
        void House(string id, float x, float z, float width, float depth, int floors, float yaw)
        {
            Vector3 origin = Ground(x, z); Quaternion q = Quaternion.Euler(0, yaw, 0);
            Action<string, Vector3, Vector3, string, bool> box = (label, p, size, mat, detail) => Part(id, label, origin + q * p, size, mat, yaw, detail);
            box("foundation", new Vector3(0, -.4f, 0), new Vector3(width + .5f, .9f, depth + .5f), "concrete", false);
            box("ground-floor", new Vector3(0, .1f, 0), new Vector3(width, .2f, depth), "concrete", false);
            float storey = 3.2f, total = floors * storey;
            for (int floor = 0; floor < floors; floor++)
            {
                float bottom = .2f + floor * storey;
                Wall(id, origin, q, width, depth * .5f, bottom, storey, floor == 0, yaw);
                Wall(id, origin, q * Quaternion.Euler(0, 180, 0), width, depth * .5f, bottom, storey, false, yaw + 180);
                Wall(id, origin, q * Quaternion.Euler(0, 90, 0), depth, width * .5f, bottom, storey, false, yaw + 90);
                Wall(id, origin, q * Quaternion.Euler(0, -90, 0), depth, width * .5f, bottom, storey, false, yaw - 90);
                if (floor > 0)
                {
                    box("upper-floor-left", new Vector3(-1.2f, bottom - .1f, 0), new Vector3(width - 2.4f, .2f, depth), "timber", false);
                    box("upper-floor-front", new Vector3(width * .5f - 1.2f, bottom - .1f, depth * .5f - (depth - 5) * .5f), new Vector3(2.4f, .2f, depth - 5), "timber", false);
                }
            }
            float rise = 1.4f, halfRun = depth * .5f + .4f, angle = Mathf.Atan2(rise, halfRun) * Mathf.Rad2Deg;
            for (int side = -1; side <= 1; side += 2)
            {
                var roof = Part(id, "roof-" + side, origin + q * new Vector3(0, total + .2f + rise * .5f, side * halfRun * .5f),
                    new Vector3(width + .8f, .2f, Mathf.Sqrt(halfRun * halfRun + rise * rise)), "roof", yaw);
                roof.Rotation = q * Quaternion.Euler(side * angle, 0, 0);
                Part(id, "gable-" + side, origin + q * new Vector3(side * width * .5f, total + .2f, 0), new Vector3(depth, rise, .25f), "plaster", yaw + 90, false, "gable");
            }
            // Открытая дверь — видимая створка с реальной боковой коллизией, проём не залит кубом.
            box("open-door-leaf", new Vector3(-.8f, 1.3f, depth * .5f + .75f), new Vector3(.12f, 2.2f, 1.4f), "timber", false);
            box("entry-step", new Vector3(0, .08f, depth * .5f + .45f), new Vector3(2.2f, .16f, .9f), "concrete", false);
            if (floors > 1) StairAt(id, origin + q * new Vector3(width * .5f - 1.2f, .2f, -depth * .5f + .3f), q, storey, 4.8f);
            var approach = origin + q * new Vector3(0, .2f, depth * .5f + 1.6f);
            Anchors.Add(new AnchorRequest { Id = place.id + "/" + id + "/entrance", PlaceId = place.id, Kind = "building-entrance", Expected = approach, Forward = -(q * Vector3.forward) });
            Anchors.Add(new AnchorRequest { Id = place.id + "/" + id + "/shelter", PlaceId = place.id, Kind = "shelter-query-candidate", Expected = origin + new Vector3(0, .2f, 0) });
        }
        void Wall(string id, Vector3 origin, Quaternion q, float width, float offset, float bottom, float height, bool door, float yaw)
        {
            // Два открытых окна либо дверь и окно: low/high beams и простенки создают настоящий проём.
            float windowWidth = Mathf.Min(1.8f, width * .18f);
            float[] centers = door ? new[] { 0f, width * .31f } : new[] { -width * .27f, width * .27f };
            float cursor = -width * .5f;
            for (int i = 0; i <= centers.Length; i++)
            {
                float openingWidth = door && i == 0 ? 1.5f : windowWidth;
                float left = i == centers.Length ? width * .5f : centers[i] - openingWidth * .5f;
                if (left > cursor) WallBox(id, origin, q, (left + cursor) * .5f, bottom + height * .5f, offset, left - cursor, height, yaw);
                if (i == centers.Length) break;
                float sill = door && i == 0 ? 0 : 1.05f, top = door && i == 0 ? 2.35f : 2.2f;
                if (sill > 0) WallBox(id, origin, q, centers[i], bottom + sill * .5f, offset, openingWidth, sill, yaw);
                WallBox(id, origin, q, centers[i], bottom + top + (height - top) * .5f, offset, openingWidth, height - top, yaw);
                cursor = centers[i] + openingWidth * .5f;
            }
        }
        void WallBox(string id, Vector3 o, Quaternion q, float x, float y, float z, float w, float h, float yaw) =>
            Part(id, "wall", o + q * new Vector3(x, y, z), new Vector3(w, h, .28f), "plaster", yaw);
        void Shed(string id, float x, float z, float w, float d, float h)
        {
            Vector3 p = Ground(x, z);
            Part(id, "floor", p, new Vector3(w, .3f, d));
            Part(id, "back", p + new Vector3(0, h * .5f, d * .5f), new Vector3(w, h, .3f), "roof");
            foreach (int side in new[] { -1, 1 })
            {
                Part(id, "side", p + new Vector3(side * w * .5f, h * .5f, 0), new Vector3(.3f, h, d), "roof");
                Part(id, "front-pier", p + new Vector3(side * (w * .5f - 1.2f), h * .5f, -d * .5f), new Vector3(2.4f, h, .3f), "concrete");
            }
            Part(id, "roof", p + new Vector3(0, h, 0), new Vector3(w + 1, .25f, d + 1), "roof");
            Anchor(id + "/loading", "vehicle-loading", x, z - d * .5f - 3);
        }
        void Canopy(string id, float x, float z, float w, float d, float h)
        {
            var p = Ground(x, z);
            foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 })
                Part(id, "column", p + new Vector3(sx * (w * .5f - .3f), h * .5f, sz * (d * .5f - .3f)), new Vector3(.35f, h, .35f), "steel");
            Part(id, "roof", p + new Vector3(0, h, 0), new Vector3(w, .25f, d), "roof");
        }
        void Tank(string id, float x, float z, float r, float h, float bottom = 0)
        {
            Part(id, "tank", Ground(x, z) + Vector3.up * (bottom + h * .5f), new Vector3(r * 2, h, r * 2), "steel", 0, false, "cylinder");
        }
        void Tower(string id, float x, float z, float r, float h)
        {
            var p = Ground(x, z);
            foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 })
                Part(id, "leg", p + new Vector3(sx * r, h * .5f, sz * r), new Vector3(.45f, h, .45f), "steel");
            for (int i = 1; i <= Mathf.CeilToInt(h / 4); i++)
                Part(id, "landing", p + Vector3.up * Mathf.Min(i * 4, h), new Vector3(r * 2 + .6f, .2f, r * 2 + .6f), "steel");
        }
        void Cover(string id, float x, float z, float w, float h, float d) => Part(id, "mass", Ground(x, z) + Vector3.up * h * .5f, new Vector3(w, h, d), "concrete");
        void Fence(string id, float x, float z, float w, float d)
        {
            var p = Ground(x, z);
            // Южный проезд 8 м и боковой пешеходный проход 2 м остаются свободными.
            Part(id, "north", p + new Vector3(0, 1, d * .5f), new Vector3(w, 2, .18f), "steel");
            foreach (int side in new[] { -1, 1 })
            {
                Part(id, "south-wing", p + new Vector3(side * (w + 8) * .25f, 1, -d * .5f), new Vector3((w - 8) * .5f, 2, .18f), "steel");
                Part(id, "side", p + new Vector3(side * w * .5f, 1, 1), new Vector3(.18f, 2, d - 2), "steel");
            }
        }
        void Stair(string id, float x, float z, float rise, float run, float yaw) => StairAt(id, Ground(x, z), Quaternion.Euler(0, yaw, 0), rise, run);
        void StairAt(string id, Vector3 p, Quaternion q, float rise, float run)
        {
            int steps = Mathf.CeilToInt(rise / .2f); float tread = run / steps;
            for (int i = 0; i < steps; i++)
                Part(id, "stair-" + i, p + q * new Vector3(0, rise / steps * (i + 1) * .5f, tread * (i + .5f)),
                    new Vector3(2.1f, rise / steps * (i + 1), tread), "concrete", q.eulerAngles.y);
        }
        void Ramp(string id, float x, float z, float w, float d, float rise, float yaw)
        {
            var part = Part(id, "ramp", Ground(x, z) + Vector3.up * rise * .5f, new Vector3(w, .35f, Mathf.Sqrt(d * d + rise * rise)), "concrete", yaw);
            part.Rotation = Quaternion.Euler(0, yaw, 0) * Quaternion.Euler(-Mathf.Atan2(rise, d) * Mathf.Rad2Deg, 0, 0);
        }
        void Track(float x, float z, float length, float yaw)
        {
            var p = Ground(x, z); var q = Quaternion.Euler(0, yaw, 0);
            foreach (int side in new[] { -1, 1 }) Part("railway", "rail", p + q * new Vector3(side * .76f, .12f, 0), new Vector3(.09f, .15f, length), "steel", yaw);
            for (int i = 0; i < length / .8f; i++) Part("railway", "sleeper", p + q * new Vector3(0, .03f, -length * .5f + i * .8f), new Vector3(2.5f, .12f, .22f), "timber", yaw, true);
        }
        void Pipe(string id, float x, float z, float length, float yaw)
        {
            var part = Part(id, "pipe", Ground(x, z) + Vector3.up * 1.2f, new Vector3(1.2f, length, 1.2f), "steel", yaw, false, "cylinder");
            part.Rotation = Quaternion.Euler(0, yaw, 90);
        }
        void LogYard(float x, float z)
        {
            var p = Ground(x, z);
            for (int i = 0; i < 12; i++)
            {
                var part = Part("log-yard", "log-" + i, p + new Vector3(i % 4 * 1.2f, .6f + i / 4 * .9f, 0), new Vector3(1, 12, 1), "timber", 0, i > 5, "cylinder");
                part.Rotation = Quaternion.Euler(90, 0, 0);
            }
        }
        void Bridge() => Bridge("river-bridge", 0, 0, 520, 8);
        void Bridge(string id, float x, float z, float length, float width)
        {
            var p = Ground(x, z); p.y = field.PlaceY(place.id) - .3f;
            Part(id, "deck", p, new Vector3(length, .6f, width));
            foreach (int side in new[] { -1, 1 }) Part(id, "parapet", p + new Vector3(0, .8f, side * width * .5f), new Vector3(length, .9f, .3f), "steel");
            for (int i = 1; i < length / 24; i++)
            {
                float dx = -length * .5f + i * 24; float baseY = field.Height(p.x + dx, p.z);
                Part(id, "pier-" + i, new Vector3(p.x + dx, (baseY + p.y) * .5f, p.z), new Vector3(2, Mathf.Max(.5f, p.y - baseY), width * .7f));
            }
            foreach (int side in new[] { -1, 1 })
            {
                float endX = p.x + side * length * .5f, outsideX = endX + side * 24;
                float outsideY = field.Height(outsideX, p.z), deckY = p.y + .3f;
                float angle = Mathf.Atan2(deckY - outsideY, endX - outsideX) * Mathf.Rad2Deg;
                var ramp = Part(id, "bank-approach-" + side, new Vector3((endX + outsideX) * .5f, (deckY + outsideY) * .5f - .15f, p.z),
                    new Vector3(Mathf.Sqrt(24 * 24 + (deckY - outsideY) * (deckY - outsideY)), .3f, width));
                ramp.Rotation = Quaternion.Euler(0, 0, angle);
            }
        }
    }
}
