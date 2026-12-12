using UnityEngine;

namespace DevGame.Prototype.Core
{
    // Только разрешённые visible clothing bits; ни inventory, ни владельцев/UID.
    public static class EquippedClothingVisibility
    {
        public const int TorsoFlag = 4, PantsFlag = 8, BootsFlag = 16;

        // Caller передаёт renderer только своего 3P model или isolated preview.
        // Camera/FP и неизвестные renderer не перечисляются и не изменяются.
        public static void Apply(Renderer[] renderers, int flags)
        {
            if (renderers == null) return;
            bool jacket = Has(renderers, "MeshyJacket"), trousers = Has(renderers, "MeshyTrousers"), boots = Has(renderers, "MeshyBoots");
            foreach (var renderer in renderers)
            {
                if (renderer == null) continue;
                switch (renderer.name)
                {
                    case "MeshyJacket": renderer.enabled = (flags & TorsoFlag) != 0; break;
                    case "MeshyTrousers": renderer.enabled = (flags & PantsFlag) != 0; break;
                    case "MeshyBoots": renderer.enabled = (flags & BootsFlag) != 0; break;
                    // Неполный артпакет оставляет старую одежду, не раздевает тело.
                    case "BaseTorso": renderer.enabled = !jacket || (flags & TorsoFlag) == 0; break;
                    case "BasePants": renderer.enabled = !trousers || (flags & PantsFlag) == 0; break;
                    case "BaseBoots": renderer.enabled = !boots || (flags & BootsFlag) == 0; break;
                }
            }
        }

        static bool Has(Renderer[] renderers, string name)
        {
            foreach (var renderer in renderers) if (renderer != null && renderer.name == name) return true;
            return false;
        }
    }
}
