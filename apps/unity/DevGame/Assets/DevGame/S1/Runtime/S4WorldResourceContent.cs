using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
namespace DevGame.S1
{
    public sealed class S4WorldResourceDefinition
    {
        public string Anchor,Place,Name,Kind;
        public Guid Id;
        public Vector3 Position,Forward;
        public bool Water=>Kind=="water-service";
        public int Capacity=>Water?5:6;
    }
    public sealed class S4WorldResourceContent
    {
        [Serializable] sealed class Anchor { public string Id,PlaceId,Kind;public Vector3 Position,Forward;public bool GeometricallyMeasured; }
        [Serializable] sealed class Place {public string Id,Name;}
        [Serializable] sealed class View {public string Schema;public Anchor[] Anchors;public Place[] Places;}
        readonly S4WorldResourceDefinition[] sources;
        public readonly Guid World;
        public readonly string Signature;
        public IReadOnlyList<S4WorldResourceDefinition> Sources=>Array.AsReadOnly(sources);
        public S4WorldResourceContent(S4WorldBootstrap bootstrap):this(BoundWorld(bootstrap),bootstrap.OriginalManifest.text){}
        static Guid BoundWorld(S4WorldBootstrap bootstrap)
        {if(bootstrap==null||!bootstrap.Initialized||bootstrap.WorldId==Guid.Empty||bootstrap.OriginalManifest==null)throw new InvalidDataException("S4_RESOURCE_BOOTSTRAP_REQUIRED");return bootstrap.WorldId;}
        // Editor authoring читает тот же DTO, не включает runtime/bootstrap и не создаёт stock.
        public S4WorldResourceContent(Guid world,string manifestText)
        {
            if(world==Guid.Empty||string.IsNullOrEmpty(manifestText))throw new InvalidDataException("S4_RESOURCE_MANIFEST");
            var v=JsonUtility.FromJson<View>(manifestText);
            if(v?.Schema!="devgame-original-world-v1"||v.Anchors==null||v.Places==null)throw new InvalidDataException("S4_RESOURCE_MANIFEST");
            var all=v.Anchors.Where(a=>a!=null&&(a.Kind=="water-service"||a.Kind=="search-source-candidate")).OrderBy(a=>a.Id,StringComparer.Ordinal).ToArray();
            if(all.Length!=51||all.Count(a=>a.Kind=="water-service")!=3||all.Select(a=>a.Id).Distinct(StringComparer.Ordinal).Count()!=51||
                all.Any(a=>!a.GeometricallyMeasured||string.IsNullOrWhiteSpace(a.Id)||!Finite(a.Position)||!Finite(a.Forward)||!v.Places.Any(p=>p.Id==a.PlaceId))||
                all.Where(a=>a.Kind=="search-source-candidate").GroupBy(a=>a.PlaceId).Count()!=24||all.Where(a=>a.Kind=="search-source-candidate").GroupBy(a=>a.PlaceId).Any(g=>g.Count()!=2))throw new InvalidDataException("S4_RESOURCE_51_MEASURED_ANCHORS");
            World=world;
            sources=all.Select(a=>new S4WorldResourceDefinition{Anchor=a.Id,Place=a.PlaceId,Name=v.Places.Single(p=>p.Id==a.PlaceId).Name+(a.Kind=="water-service"?" · насос":" · ящик для обыска"),Kind=a.Kind,
                Id=S1InventoryCatalog.DeterministicId(World,"s4-world-source:"+a.Id),Position=a.Position,Forward=a.Forward}).ToArray();
            string basis="S4_RESOURCE_CONTENT_1\n"+string.Join("\n",sources.Select(s=>s.Anchor+"|"+s.Kind+"|"+s.Place+"|"+string.Join(",",new[]{s.Position.x,s.Position.y,s.Position.z,s.Forward.x,s.Forward.y,s.Forward.z}.Select(n=>n.ToString("R",CultureInfo.InvariantCulture)))));
            using(var h=SHA256.Create())Signature=BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(basis))).Replace("-","").ToLowerInvariant();
        }
        public S4WorldResourceDefinition Find(Guid id)=>sources.SingleOrDefault(s=>s.Id==id)??throw new InvalidOperationException("Источник недоступен");
        static bool Finite(Vector3 p)=>float.IsFinite(p.x)&&float.IsFinite(p.y)&&float.IsFinite(p.z);
    }
}
