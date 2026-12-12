using Newtonsoft.Json;

namespace DevGame.Prototype.Gameplay
{
    public static class GameplayJson
    {
        private static readonly JsonSerializerSettings Settings = new JsonSerializerSettings {
            TypeNameHandling = TypeNameHandling.None,
            MetadataPropertyHandling = MetadataPropertyHandling.Ignore,
            DateParseHandling = DateParseHandling.None,
            MaxDepth = 32
        };

        public static bool TryRead<T>(string json, out T value) where T : class
        {
            // Unity JsonUtility материализует null-вложенные объекты; API требует различать null и координаты.
            try { value = JsonConvert.DeserializeObject<T>(json, Settings); }
            catch (JsonException) { value = null; }
            return value != null;
        }
    }
}
