using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace DevGame.S1
{
    [Serializable] public sealed class S4VehicleBallisticPartBinding
    {
        public string SlotId="";
        public Collider[] QueryShapes=Array.Empty<Collider>();
        // Игровой профиль энергии и порога узла; не выводить из PurchasePrice.
        public float JoulesPerHp,MinimumPenetration;
    }
    [Serializable] public sealed class S4VehicleBallisticBodyShape
    {
        public Collider Shape;
        public S2BodyPart Part;
    }
    [Serializable] public sealed class S4VehicleBallisticSeatBinding
    {
        public int SeatIndex;
        public Transform SeatAnchor,EyeAnchor;
        public S4VehicleBallisticBodyShape[] BodyShapes=Array.Empty<S4VehicleBallisticBodyShape>();
    }
    // Данные exact query binding. Эти trigger shapes никогда не включаются в motor hull/solver.
    [DisallowMultipleComponent] public sealed class S4VehicleBallisticRig : MonoBehaviour
    {
        public const int QueryLayer=2,MaximumShapes=512;
        public Bounds LocalQueryBounds;
        public S4VehicleBallisticPartBinding[] Parts=Array.Empty<S4VehicleBallisticPartBinding>();
        public S4VehicleBallisticSeatBinding[] Seats=Array.Empty<S4VehicleBallisticSeatBinding>();
        public void Validate(S4VehicleModel model)
        {
            if(model==null||Parts==null||Parts.Length!=model.Slots.Count||Seats==null||Seats.Length!=model.Seats||
                Parts.Any(p=>p==null||string.IsNullOrWhiteSpace(p.SlotId)||p.QueryShapes==null||p.QueryShapes.Length<1||p.QueryShapes.Length>64||
                    !float.IsFinite(p.JoulesPerHp)||p.JoulesPerHp<=0||p.JoulesPerHp>1000000||!float.IsFinite(p.MinimumPenetration)||p.MinimumPenetration<0||p.MinimumPenetration>1000)||
                Parts.Select(p=>p.SlotId).Distinct(StringComparer.Ordinal).Count()!=Parts.Length||model.Slots.Any(s=>!Parts.Any(p=>p.SlotId==s.Id)))Fail("PARTS");
            if(Seats.Any(s=>s==null||s.SeatIndex<0||s.SeatIndex>=model.Seats||s.SeatAnchor==null||s.EyeAnchor==null||
                !s.SeatAnchor.IsChildOf(transform)||!s.EyeAnchor.IsChildOf(s.SeatAnchor)||s.BodyShapes==null||s.BodyShapes.Length<7||s.BodyShapes.Length>16||
                s.BodyShapes.Any(p=>p==null||p.Shape==null||!Enum.IsDefined(typeof(S2BodyPart),p.Part)||!p.Shape.transform.IsChildOf(s.SeatAnchor))||
                Enum.GetValues(typeof(S2BodyPart)).Cast<S2BodyPart>().Any(part=>!s.BodyShapes.Any(p=>p.Part==part)))||Seats.Select(s=>s.SeatIndex).Distinct().Count()!=Seats.Length)Fail("SEATS");
            var shapes=Parts.SelectMany(p=>p.QueryShapes).Concat(Seats.SelectMany(s=>s.BodyShapes).Select(p=>p.Shape)).ToArray();
            if(shapes.Length>MaximumShapes||shapes.Distinct().Count()!=shapes.Length||shapes.Any(c=>!ValidShape(c)))Fail("QUERY_SHAPES");
            foreach(var part in Parts)foreach(var shape in part.QueryShapes)
            {
                var surface=shape.GetComponent<S2BallisticSurface>();
                if(surface==null||!Enum.IsDefined(typeof(S2SurfaceKind),surface.Kind)||!float.IsFinite(surface.ThicknessMetres)||surface.ThicknessMetres<.001f||surface.ThicknessMetres>2)Fail("MATERIAL:"+part.SlotId);
            }
            foreach(var seat in Seats)
                if(!seat.BodyShapes.Where(p=>p.Part==S2BodyPart.Head).Any(p=>PrimitiveBounds(p.Shape).Contains(p.Shape.transform.InverseTransformPoint(seat.EyeAnchor.position))))Fail("HEAD_EYE:"+seat.SeatIndex);
            var actual=MeasureLocalBounds(transform,shapes);
            if(!Finite(LocalQueryBounds.center)||!Finite(LocalQueryBounds.size)||LocalQueryBounds.size.x<=0||LocalQueryBounds.size.y<=0||LocalQueryBounds.size.z<=0||
                LocalQueryBounds.size.magnitude>200||!Contains(LocalQueryBounds,actual.min)||!Contains(LocalQueryBounds,actual.max))Fail("QUERY_BOUNDS");
        }
        bool ValidShape(Collider c)=>c!=null&&c.enabled&&c.isTrigger&&c.gameObject.layer==QueryLayer&&c.transform.IsChildOf(transform)&&
            c.GetComponentInParent<Rigidbody>(true)==GetComponent<Rigidbody>()&&(c is BoxCollider||c is SphereCollider||c is CapsuleCollider)&&
            Finite(c.transform.localToWorldMatrix.GetColumn(0))&&Finite(c.transform.localToWorldMatrix.GetColumn(1))&&Finite(c.transform.localToWorldMatrix.GetColumn(2))&&
            Finite(PrimitiveBounds(c).center)&&Finite(PrimitiveBounds(c).size)&&PrimitiveBounds(c).size.x>0&&PrimitiveBounds(c).size.y>0&&PrimitiveBounds(c).size.z>0;
        static bool Finite(Vector4 p)=>float.IsFinite(p.x)&&float.IsFinite(p.y)&&float.IsFinite(p.z)&&float.IsFinite(p.w);
        static bool Finite(Vector3 p)=>float.IsFinite(p.x)&&float.IsFinite(p.y)&&float.IsFinite(p.z);
        static bool Contains(Bounds b,Vector3 p)=>p.x>=b.min.x-.002f&&p.y>=b.min.y-.002f&&p.z>=b.min.z-.002f&&p.x<=b.max.x+.002f&&p.y<=b.max.y+.002f&&p.z<=b.max.z+.002f;
        static void Fail(string code)=>throw new InvalidOperationException("S4_VEHICLE_BALLISTIC_RIG_"+code);
        public static Bounds PrimitiveBounds(Collider c)
        {
            if(c is BoxCollider box)return new Bounds(box.center,box.size);
            if(c is SphereCollider sphere)return new Bounds(sphere.center,Vector3.one*(sphere.radius*2));
            if(c is CapsuleCollider capsule)
            {var size=Vector3.one*(capsule.radius*2);size[capsule.direction]=Mathf.Max(capsule.height,capsule.radius*2);return new Bounds(capsule.center,size);}
            throw new InvalidOperationException("S4_VEHICLE_BALLISTIC_PRIMITIVE_REQUIRED");
        }
        public static Bounds MeasureLocalBounds(Transform root,IEnumerable<Collider> shapes)
        {
            bool any=false;var result=new Bounds();
            foreach(var shape in shapes)
            {
                var local=PrimitiveBounds(shape);
                for(int x=0;x<2;x++)for(int y=0;y<2;y++)for(int z=0;z<2;z++)
                {var p=new Vector3(x==0?local.min.x:local.max.x,y==0?local.min.y:local.max.y,z==0?local.min.z:local.max.z);p=root.InverseTransformPoint(shape.transform.TransformPoint(p));if(!any){result=new Bounds(p,Vector3.zero);any=true;}else result.Encapsulate(p);}
            }
            if(!any)Fail("EMPTY_BOUNDS");return result;
        }
        public Bounds WorldQueryBounds()
        {
            var m=transform.localToWorldMatrix;var e=LocalQueryBounds.extents;
            return new Bounds(m.MultiplyPoint3x4(LocalQueryBounds.center),new Vector3(
                Mathf.Abs(m.m00)*e.x+Mathf.Abs(m.m01)*e.y+Mathf.Abs(m.m02)*e.z,
                Mathf.Abs(m.m10)*e.x+Mathf.Abs(m.m11)*e.y+Mathf.Abs(m.m12)*e.z,
                Mathf.Abs(m.m20)*e.x+Mathf.Abs(m.m21)*e.y+Mathf.Abs(m.m22)*e.z)*2);
        }
    }
}
