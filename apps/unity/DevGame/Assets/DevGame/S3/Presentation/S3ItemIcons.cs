using System.Collections.Generic;
using DevGame.S1;
using UnityEngine;

namespace DevGame.S3.Presentation
{
    static class S3ItemIcons
    {
        static readonly Dictionary<S1ItemTemplate, Sprite> Cache = new Dictionary<S1ItemTemplate, Sprite>();
        public static Sprite For(S1ItemTemplate template)
        {
            if (!Cache.TryGetValue(template, out var sprite))
            {
                sprite = Resources.Load<Sprite>("DevGameItems/" + template);
                Cache[template] = sprite;
            }
            return sprite;
        }
    }
}
