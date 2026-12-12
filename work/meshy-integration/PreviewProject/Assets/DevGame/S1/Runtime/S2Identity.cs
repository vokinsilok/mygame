using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
namespace DevGame.S1
{
    public sealed class S2Identity
    {
        public string Callsign,Biography="",ServerCode="DG";
        public byte Appearance,SkinTone,Hair;
        public long LastCallsignChangeUnixSeconds,LastAppearanceChangeUnixSeconds;
        public string PublicCharacterId(Guid internalCharacterId)=>ServerCode+"-"+Hash(internalCharacterId).Substring(0,32).ToLowerInvariant();
        public S2Identity Copy()=>(S2Identity)MemberwiseClone();
        public static S2Identity Create(Guid characterId)=>new S2Identity{Callsign="Игрок-"+Hash(characterId).Substring(0,16)};
        private static string Hash(Guid id){using(var sha=SHA256.Create()){return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes("devgame-public-identity-v1:"+id.ToString("D")))).Replace("-","").ToLowerInvariant();}}
        public void Validate()
        {
            if(Callsign==null||Callsign.Length<3||Callsign.Length>24||Callsign!=Callsign.Trim()||Callsign.Any(c=>!Allowed(c)))throw new InvalidDataException("S2_CALLSIGN");
            string name=Callsign.ToLowerInvariant();if(new[]{"admin","system","server","console","админ","система","сервер","консоль","модератор","moderator"}.Any(p=>name.StartsWith(p,StringComparison.Ordinal)))throw new InvalidDataException("S2_CALLSIGN_RESERVED");
            if(Biography==null||Biography.Length>256||Biography.Any(c=>char.IsControl(c)||char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format)||Appearance>7||SkinTone>7||Hair>15||ServerCode==null||ServerCode.Length<1||ServerCode.Length>12||ServerCode.Any(c=>!(c>='A'&&c<='Z'||c>='0'&&c<='9'))||LastCallsignChangeUnixSeconds<0||LastAppearanceChangeUnixSeconds<0)throw new InvalidDataException("S2_IDENTITY");
            try{var utf=new UTF8Encoding(false,true);if(utf.GetByteCount(Callsign)>96||utf.GetByteCount(Biography)>1024)throw new InvalidDataException("S2_IDENTITY_UTF8");}catch(EncoderFallbackException e){throw new InvalidDataException("S2_IDENTITY_UTF8",e);}
        }
        private static bool Allowed(char c)=>c>='a'&&c<='z'||c>='A'&&c<='Z'||c>='0'&&c<='9'||c>='А'&&c<='я'||c=='Ё'||c=='ё'||c==' '||c=='-'||c=='_';
        internal void Write(BinaryWriter w){Validate();Text(w,Callsign);Text(w,Biography);Text(w,ServerCode);w.Write(Appearance);w.Write(SkinTone);w.Write(Hair);w.Write(LastCallsignChangeUnixSeconds);w.Write(LastAppearanceChangeUnixSeconds);}
        internal static S2Identity Read(BinaryReader r){var p=new S2Identity{Callsign=Text(r,96),Biography=Text(r,1024),ServerCode=Text(r,12),Appearance=r.ReadByte(),SkinTone=r.ReadByte(),Hair=r.ReadByte(),LastCallsignChangeUnixSeconds=r.ReadInt64(),LastAppearanceChangeUnixSeconds=r.ReadInt64()};p.Validate();return p;}
        private static void Text(BinaryWriter w,string value){var b=new UTF8Encoding(false,true).GetBytes(value);w.Write((ushort)b.Length);w.Write(b);}
        private static string Text(BinaryReader r,int limit){int count=r.ReadUInt16();if(count>limit)throw new InvalidDataException("S2_IDENTITY_LENGTH");var b=r.ReadBytes(count);if(b.Length!=count)throw new EndOfStreamException();return new UTF8Encoding(false,true).GetString(b);}
    }
    public sealed partial class ExpeditionState
    {
        public S2Identity Identity;
        public string PublicCharacterId=>Identity.PublicCharacterId(CharacterId);
    }
    public static partial class S2Rules
    {
        public static ExpeditionState ProposeIdentityChange(ExpeditionState current,S2Identity profile,DateTimeOffset utc)
        {
            if(profile==null)throw new ArgumentNullException(nameof(profile));profile.Validate();long now=S2LifeRules.Utc(utc);var n=Edit(current);var old=n.Identity;
            if(profile.ServerCode!=old.ServerCode)throw new InvalidOperationException("Код сервера неизменен");
            bool call=profile.Callsign!=old.Callsign,appearance=profile.Appearance!=old.Appearance||profile.SkinTone!=old.SkinTone||profile.Hair!=old.Hair;
            const long week=7*24*60*60;if(call&&old.LastCallsignChangeUnixSeconds>0&&now<old.LastCallsignChangeUnixSeconds+week||appearance&&old.LastAppearanceChangeUnixSeconds>0&&now<old.LastAppearanceChangeUnixSeconds+week)throw new InvalidOperationException("Изменение доступно раз в7дней");
            bool initial = old.LastCallsignChangeUnixSeconds == 0 && old.LastAppearanceChangeUnixSeconds == 0;
            int cost=initial?0:(call?500:0)+(appearance?1000:0);if(n.Money<cost)throw new InvalidOperationException("Недостаточно денег");
            n.Identity=profile.Copy();n.Identity.LastCallsignChangeUnixSeconds=initial||call?now:old.LastCallsignChangeUnixSeconds;n.Identity.LastAppearanceChangeUnixSeconds=initial||appearance?now:old.LastAppearanceChangeUnixSeconds;n.Money-=cost;return Done(n);
        }
    }
}
