using DevGame.S1;
public static class ReceiptFixtures
{
 public sealed class Actor {public Guid Character;}
 public sealed class CombatHit
 {
  public Guid Operation,SourceOperation,Shooter,VictimBody,Knife,ActorBody,PopulationAgent;
  public Actor Victim;
  public S2BodyPart Part;
  public float Damage,Penetration,Cos;
  public bool Mutant,BareHands;
 }
        public static byte[] Before(CombatHit h)
        {
            using(var stream=new MemoryStream())using(var w=new BinaryWriter(stream)){w.Write("S2_COMBAT_V1");w.Write(h.SourceOperation.ToByteArray());w.Write(h.Shooter.ToByteArray());w.Write((h.Victim?.Character??Guid.Empty).ToByteArray());w.Write(h.VictimBody.ToByteArray());w.Write(h.ActorBody.ToByteArray());w.Write(h.Knife.ToByteArray());w.Write((byte)h.Part);w.Write(h.Damage);w.Write(h.Penetration);w.Write(h.Cos);w.Write(h.Mutant);if(h.PopulationAgent!=Guid.Empty){w.Write("S4_POPULATION_TARGET_1");w.Write(h.PopulationAgent.ToByteArray());}w.Flush();return stream.ToArray();}
        }
        public static byte[] After(CombatHit h)
        {
            using(var stream=new MemoryStream())using(var w=new BinaryWriter(stream)){w.Write("S2_COMBAT_V1");w.Write(h.SourceOperation.ToByteArray());w.Write(h.Shooter.ToByteArray());w.Write((h.Victim?.Character??Guid.Empty).ToByteArray());w.Write(h.VictimBody.ToByteArray());w.Write(h.ActorBody.ToByteArray());w.Write(h.Knife.ToByteArray());w.Write((byte)h.Part);w.Write(h.Damage);w.Write(h.Penetration);w.Write(h.Cos);w.Write(h.Mutant);if(h.PopulationAgent!=Guid.Empty){w.Write("S4_POPULATION_TARGET_1");w.Write(h.PopulationAgent.ToByteArray());}if(h.BareHands)w.Write("S5_FISTS_V1");w.Flush();return stream.ToArray();}
        }
}
