using UnityEngine;

namespace DevGame.S1.Server
{
    // Аннотация реального здания, а не объём защиты. Крыша/стены всё равно проверяются raycast.
    public sealed class S4ShelterStructure : MonoBehaviour
    {
        public string StructureId;
    }
}
