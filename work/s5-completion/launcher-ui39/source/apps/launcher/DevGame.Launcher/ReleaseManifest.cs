using System.Collections.Frozen;
using System.Collections.ObjectModel;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DevGame.Launcher;

internal sealed class InstallException(string code, string description, Exception? inner = null) : Exception(description, inner)
{
    internal string Code { get; } = code;
}
internal static class InstallCheck
{
    internal static void Require(bool ok, string code) { if (!ok) throw new InstallException(code, "Установка остановлена: " + code); }
    internal static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    internal static bool Hex(string s) => Regex.IsMatch(s, "\\A[0-9a-f]{64}\\z");
    internal static bool Id(string s) => Regex.IsMatch(s, "\\A[A-Za-z0-9][A-Za-z0-9._-]{0,79}\\z");
}
internal sealed record ReleaseCompatibility(string Protocol, string ProfileId, string ProfileRevision, string ProfileSha256, string ContentSha256);
internal sealed record ReleaseTarget(string Os, string Arch, string Role = "client");
internal sealed class ReleaseContext
{
    internal string ReleaseId { get; }
    internal string Environment { get; }
    internal string? ServerId { get; }
    internal string PayloadSha256 { get; }
    internal ReleaseCompatibility Compatibility { get; }
    internal ReleaseTarget Target { get; }
    internal FrozenDictionary<string, string> Pins { get; }
    internal FrozenSet<string> Revoked { get; }
    internal long TrustUntil { get; }
    internal long TrustRevision { get; }
    internal long MinimumSequence { get; }
    internal Uri Origin { get; }
    internal string? TestCaPem { get; }
    private readonly long startTimestamp;
    private readonly long initialNow;
    private readonly TimeProvider clock;
    internal ReleaseContext(string releaseId, string payloadSha256, ReleaseCompatibility compatibility, ReleaseTarget target,
        IReadOnlyDictionary<string,string> pins, IEnumerable<string> revoked, long trustUntil, long trustedNow, long minimumSequence,
        Uri origin, string? testCaPem = null, TimeProvider? clock = null, long trustRevision = 1, string environment = "test", string? serverId = null, bool allowDevelopmentLoopback = false)
    {
        InstallCheck.Require(InstallCheck.Id(releaseId) && InstallCheck.Hex(payloadSha256) && minimumSequence is >= 0 and <= 9007199254740991, "EXPECTED_INVALID");
        InstallCheck.Require(trustedNow is >=0 and <=9007199254740991 && trustUntil>trustedNow && trustUntil<=9007199254740991,"TRUST_STALE_OR_CLOCK");
        InstallCheck.Require(InstallCheck.Id(compatibility.Protocol)&&InstallCheck.Id(compatibility.ProfileId)&&InstallCheck.Id(compatibility.ProfileRevision)&&InstallCheck.Hex(compatibility.ProfileSha256)&&InstallCheck.Hex(compatibility.ContentSha256),"EXPECTED_COMPATIBILITY_INVALID");
        InstallCheck.Require(target.Role == "client" && target.Os is "macos" or "windows" or "linux" && target.Arch is "arm64" or "x86_64", "CLIENT_TARGET_REQUIRED");
        InstallCheck.Require(origin.IsAbsoluteUri && (origin.Scheme == "https" || allowDevelopmentLoopback && environment == "test" && origin.Scheme == "http" && origin.IsLoopback) && origin.AbsolutePath == "/" && origin.Query == "" && origin.Fragment == "" && origin.UserInfo == "", "ORIGIN_INVALID");
        InstallCheck.Require(testCaPem is null || origin.Host == "127.0.0.1" && environment=="test", "TEST_CA_LOOPBACK_ONLY");
        InstallCheck.Require(environment is "test" or "production" && (serverId is null || Regex.IsMatch(serverId,"\\A[a-z0-9][a-z0-9-]{0,62}\\z")),"EXPECTED_SCOPE_INVALID");Environment=environment;ServerId=serverId;
        ReleaseId=releaseId;PayloadSha256=payloadSha256;Compatibility=compatibility;Target=target;Pins=pins.ToFrozenDictionary(StringComparer.Ordinal);Revoked=revoked.ToFrozenSet(StringComparer.Ordinal);
        InstallCheck.Require(trustRevision is >0 and <=9007199254740991,"TRUST_REVISION_INVALID");TrustRevision=trustRevision;
        TrustUntil=trustUntil;MinimumSequence=minimumSequence;Origin=origin;TestCaPem=testCaPem;this.clock=clock??TimeProvider.System;initialNow=trustedNow;startTimestamp=this.clock.GetTimestamp();
        _=Now;
    }
    internal long Now
    {
        get
        {
            var elapsed=clock.GetElapsedTime(startTimestamp).TotalSeconds;
            var now=initialNow+(long)elapsed;
            InstallCheck.Require(elapsed>=0 && Math.Abs(clock.GetUtcNow().ToUnixTimeSeconds()-now)<=30 && now<TrustUntil, "TRUST_STALE_OR_CLOCK");
            return now;
        }
    }
}
internal sealed record ReleaseFile(string Path, long Size, string Sha256, int Mode);
internal sealed record ReleaseArtifact(string Name, long Size, string Sha256);
internal sealed record ReleaseVariant(ReleaseTarget Target, string Entrypoint, ReleaseArtifact Artifact, ReadOnlyCollection<ReleaseFile> Files);
internal sealed class VerifiedRelease(string id,long sequence,long expires,string payloadHash,string keyId,byte[] envelope,ReleaseVariant variant)
{
    internal string Id {get;}=id;
    internal long Sequence {get;}=sequence;
    internal long ExpiresAt {get;}=expires;
    internal string PayloadSha256 {get;}=payloadHash;
    internal string KeyId {get;}=keyId;
    private readonly byte[] envelope=envelope.ToArray();
    internal byte[] EnvelopeCopy()=>envelope.ToArray();
    internal ReleaseVariant Variant {get;}=variant;
}
internal static class ReleasePath
{
    internal static void Validate(string path, bool client)
    {
        InstallCheck.Require(path.Length is >0 and <=240 && path.All(c=>c is >= ' ' and <= '~') && !path.Any(c=>"\\:?*\"<>|".Contains(c)),"INVALID_PATH");
        var parts=path.Split('/');
        foreach(var part in parts)
        {
            var stem=part.Split('.')[0].ToUpperInvariant();
            InstallCheck.Require(part is not ("" or "." or "..") && !part.EndsWith('.') && !part.EndsWith(' ') &&
                stem is not ("CON" or "PRN" or "AUX" or "NUL") && !Regex.IsMatch(stem,"\\A(COM|LPT)[1-9]\\z"),"INVALID_PATH");
            if(client) InstallCheck.Require(part.ToLowerInvariant() is not ("private" or "pki" or "secrets" or "server" or "dedicated") &&
                !part.Contains(".server.",StringComparison.OrdinalIgnoreCase) && !part.Contains(".dedicated.",StringComparison.OrdinalIgnoreCase),"CLIENT_PRIVATE_FILE");
        }
        if(client) InstallCheck.Require(!new[]{".key",".pem",".pfx",".p12"}.Any(x=>path.EndsWith(x,StringComparison.OrdinalIgnoreCase)),"CLIENT_PRIVATE_FILE");
    }
}
internal static class ReleaseVerifier
{
    internal const int MaxManifest=16*1024*1024;
    internal const long MaxData=32L*1024*1024*1024;
    internal const string Format="devgame.release.v1";
    internal static JsonDocument Parse(byte[] data)
    {
        InstallCheck.Require(data.Length<=MaxManifest,"MANIFEST_LIMIT");
        try
        {
            _=new UTF8Encoding(false,true).GetString(data);
            var doc=JsonDocument.Parse(data,new JsonDocumentOptions{MaxDepth=16});
            try { CheckJson(doc.RootElement);return doc; } catch {doc.Dispose();throw;}
        }
        catch(Exception e) when(e is JsonException or DecoderFallbackException) {throw new InstallException("INVALID_JSON","Некорректный JSON выпуска",e);}
    }
    private static void CheckJson(JsonElement value)
    {
        if(value.ValueKind==JsonValueKind.Object)
        {
            var seen=new HashSet<string>(StringComparer.Ordinal);
            foreach(var p in value.EnumerateObject()){InstallCheck.Require(seen.Add(p.Name),"DUPLICATE_FIELD");CheckJson(p.Value);}
        }
        else if(value.ValueKind==JsonValueKind.Array) foreach(var v in value.EnumerateArray())CheckJson(v);
        else if(value.ValueKind==JsonValueKind.Number) InstallCheck.Require(Regex.IsMatch(value.GetRawText(),"\\A(0|[1-9][0-9]*)\\z") && value.TryGetInt64(out var n) && n<=9007199254740991,"INVALID_INTEGER");
    }
    internal static void Fields(JsonElement o, params string[] names) => InstallCheck.Require(o.ValueKind==JsonValueKind.Object && o.EnumerateObject().Select(x=>x.Name).ToHashSet(StringComparer.Ordinal).SetEquals(names),"INVALID_FIELDS");
    internal static string Text(JsonElement o,string key) {var p=o.GetProperty(key);InstallCheck.Require(p.ValueKind==JsonValueKind.String,"INVALID_STRING");return p.GetString()!;}
    private static long Number(JsonElement o,string key,long max=9007199254740991) {var p=o.GetProperty(key);InstallCheck.Require(p.ValueKind==JsonValueKind.Number && p.TryGetInt64(out _),"INVALID_INTEGER");var n=p.GetInt64();InstallCheck.Require(n>=0&&n<=max,"SIZE_LIMIT");return n;}
    private static void Identifier(string s)=>InstallCheck.Require(InstallCheck.Id(s),"INVALID_ID");
    private static void Digest(string s)=>InstallCheck.Require(InstallCheck.Hex(s),"INVALID_DIGEST");
    private static byte[] Decode(string s)
    {
        InstallCheck.Require(Regex.IsMatch(s,"\\A[A-Za-z0-9_-]+\\z"),"INVALID_BASE64");
        try {var b=Convert.FromBase64String(s.Replace('-','+').Replace('_','/')+new string('=',(4-s.Length%4)%4));InstallCheck.Require(Convert.ToBase64String(b).TrimEnd('=').Replace('+','-').Replace('/','_')==s,"NONCANONICAL_BASE64");return b;}
        catch(FormatException e){throw new InstallException("INVALID_BASE64","Некорректный base64url",e);}
    }
    internal static byte[] Canonical(JsonElement root)
    {
        var b=new StringBuilder();Write(root,b);return Encoding.ASCII.GetBytes(b.ToString());
        static void String(string s,StringBuilder b)
        {
            b.Append('"');foreach(var c in s)
            {
                b.Append(c switch {'"'=>"\\\"",'\\'=>"\\\\",'\b'=>"\\b",'\f'=>"\\f",'\n'=>"\\n",'\r'=>"\\r",'\t'=>"\\t",_=>c<' '||c>'~'?"\\u"+((int)c).ToString("x4"):c.ToString()});
            }b.Append('"');
        }
        static void Write(JsonElement v,StringBuilder b)
        {
            switch(v.ValueKind)
            {
                case JsonValueKind.Object:
                    b.Append('{');bool first=true;foreach(var p in v.EnumerateObject().OrderBy(p=>p.Name,StringComparer.Ordinal)){if(!first)b.Append(',');first=false;String(p.Name,b);b.Append(':');Write(p.Value,b);}b.Append('}');break;
                case JsonValueKind.Array:
                    b.Append('[');bool a=true;foreach(var x in v.EnumerateArray()){if(!a)b.Append(',');a=false;Write(x,b);}b.Append(']');break;
                case JsonValueKind.String:String(v.GetString()!,b);break;
                default:b.Append(v.GetRawText());break;
            }
        }
    }
    internal static VerifiedRelease Verify(byte[] envelope,ReleaseContext expected)
    {
        try{return VerifyCore(envelope,expected);}
        catch(Exception e) when(e is InvalidOperationException or KeyNotFoundException or FormatException or CryptographicException or ArgumentException)
        {throw new InstallException("MANIFEST_INVALID","Выпуск не прошёл проверку",e);}
    }
    private static VerifiedRelease VerifyCore(byte[] envelope,ReleaseContext expected)
    {
        var now=expected.Now;
        using var doc=Parse(envelope);var e=doc.RootElement;Fields(e,"format","key_id","payload","signature");
        InstallCheck.Require(Text(e,"format")==Format,"INVALID_FORMAT");var key=Text(e,"key_id");Identifier(key);
        InstallCheck.Require(expected.Pins.ContainsKey(key)&&!expected.Revoked.Contains(key),"UNTRUSTED_KEY");
        var raw=Decode(Text(e,"payload"));var sig=Decode(Text(e,"signature"));InstallCheck.Require(sig.Length==384,"INVALID_SIGNATURE");
        using(var rsa=RSA.Create())
        {
            InstallCheck.Require(expected.Pins[key].StartsWith("-----BEGIN PUBLIC KEY-----",StringComparison.Ordinal) && expected.Pins[key].TrimEnd().EndsWith("-----END PUBLIC KEY-----",StringComparison.Ordinal),"KEY_FORMAT");
            rsa.ImportFromPem(expected.Pins[key]);var pub=rsa.ExportParameters(false);
            InstallCheck.Require(rsa.KeySize==3072&&pub.Exponent!.SequenceEqual(new byte[]{1,0,1}),"KEY_SIZE");
            var prefix=Encoding.ASCII.GetBytes(Format+"\n"+key+"\n");var signed=new byte[prefix.Length+raw.Length];prefix.CopyTo(signed,0);raw.CopyTo(signed,prefix.Length);
            InstallCheck.Require(rsa.VerifyData(signed,sig,HashAlgorithmName.SHA256,RSASignaturePadding.Pss),"INVALID_SIGNATURE");
        }
        using var payload=Parse(raw);var p=payload.RootElement;
        InstallCheck.Require(Canonical(p).SequenceEqual(raw),"NONCANONICAL_PAYLOAD");
        Fields(p,"release_id","sequence","issued_at","expires_at","channel","compatibility","provenance","variants");
        var id=Text(p,"release_id");Identifier(id);InstallCheck.Require(Text(p,"channel")=="TEST_ONLY","INVALID_CHANNEL");
        var sequence=Number(p,"sequence");var issued=Number(p,"issued_at");var expires=Number(p,"expires_at");
        InstallCheck.Require(issued<expires&&expires-issued<=7*86400&&issued<=now&&now<expires,"EXPIRED_OR_FUTURE");
        InstallCheck.Require(sequence>=expected.MinimumSequence,"REPLAY");
        var c=p.GetProperty("compatibility");Fields(c,"protocol","profile_id","profile_revision","profile_sha256","content_sha256");
        var compat=new ReleaseCompatibility(Text(c,"protocol"),Text(c,"profile_id"),Text(c,"profile_revision"),Text(c,"profile_sha256"),Text(c,"content_sha256"));
        Identifier(compat.Protocol);Identifier(compat.ProfileId);Identifier(compat.ProfileRevision);Digest(compat.ProfileSha256);Digest(compat.ContentSha256);
        var prov=p.GetProperty("provenance");Fields(prov,"source_sha256","deps_sha256","evidence_sha256");foreach(var x in prov.EnumerateObject())Digest(x.Value.GetString()!);
        var hash=InstallCheck.Hash(raw);InstallCheck.Require(id==expected.ReleaseId&&hash==expected.PayloadSha256&&compat==expected.Compatibility,"EXPECTED_MISMATCH");
        var variants=p.GetProperty("variants");InstallCheck.Require(variants.ValueKind==JsonValueKind.Array&&variants.GetArrayLength() is >0 and <=12,"VARIANT_COUNT");
        var all=new List<ReleaseVariant>();long total=0;int count=0;
        foreach(var v in variants.EnumerateArray())
        {
            Fields(v,"target","entrypoint","artifact","files");var t=v.GetProperty("target");Fields(t,"os","arch","role");
            var target=new ReleaseTarget(Text(t,"os"),Text(t,"arch"),Text(t,"role"));
            InstallCheck.Require(target.Os is "macos" or "windows" or "linux" && target.Arch is "arm64" or "x86_64" or "universal2" && target.Role is "client" or "server" && (target.Arch!="universal2"||target.Os=="macos"),"INVALID_TARGET");
            var a=v.GetProperty("artifact");Fields(a,"name","sha256","size");var artifact=new ReleaseArtifact(Text(a,"name"),Number(a,"size",MaxData+100000L*1024),Text(a,"sha256"));
            InstallCheck.Require(artifact.Name==$"{target.Os}-{target.Arch}-{target.Role}.tar"&&artifact.Size>0,"INVALID_ARTIFACT");Digest(artifact.Sha256);
            var f=v.GetProperty("files");InstallCheck.Require(f.ValueKind==JsonValueKind.Array&&f.GetArrayLength() is >0 and <=100000,"FILE_COUNT");
            var files=new List<ReleaseFile>();long variantTotal=0;
            foreach(var row in f.EnumerateArray())
            {
                Fields(row,"path","size","sha256","mode");var file=new ReleaseFile(Text(row,"path"),Number(row,"size",8L*1024*1024*1024),Text(row,"sha256"),(int)Number(row,"mode",493));
                ReleasePath.Validate(file.Path,target.Role=="client");Digest(file.Sha256);InstallCheck.Require(file.Mode is 420 or 493,"INVALID_MODE");
                variantTotal+=file.Size;files.Add(file);
            }
            count+=files.Count;total+=variantTotal;InstallCheck.Require(count<=100000&&total<=MaxData,"SIZE_LIMIT");
            var names=files.Select(f=>f.Path).ToArray();var folded=names.ToHashSet(StringComparer.OrdinalIgnoreCase);
            InstallCheck.Require(names.SequenceEqual(names.Order(StringComparer.Ordinal))&&folded.Count==names.Length,"INVENTORY_CONFLICT");
            foreach(var name in names){var parts=name.Split('/');for(int i=1;i<parts.Length;i++)InstallCheck.Require(!folded.Contains(string.Join('/',parts.Take(i))),"PATH_PREFIX_CONFLICT");}
            var entry=Text(v,"entrypoint");var match=files.SingleOrDefault(x=>x.Path==entry);InstallCheck.Require(match is not null,"ENTRYPOINT_MISSING");
            InstallCheck.Require(target.Os=="windows"||match!.Mode==493,"ENTRYPOINT_MODE");
            all.Add(new(target,entry,artifact,files.AsReadOnly()));
        }
        var targets=all.Select(v=>v.Artifact.Name).ToArray();InstallCheck.Require(targets.SequenceEqual(targets.Order(StringComparer.Ordinal))&&targets.Distinct().Count()==targets.Length,"TARGET_CONFLICT");
        foreach(var v in all.Where(v=>v.Target.Arch=="universal2"))InstallCheck.Require(!all.Any(x=>x.Target.Os==v.Target.Os&&x.Target.Role==v.Target.Role&&x.Target.Arch!="universal2"),"TARGET_AMBIGUOUS");
        var selected=all.Where(v=>v.Target.Role=="client"&&v.Target.Os==expected.Target.Os&&(v.Target.Arch==expected.Target.Arch||v.Target.Arch=="universal2")).ToArray();
        InstallCheck.Require(selected.Length==1,"TARGET_MISMATCH");return new(id,sequence,expires,hash,key,envelope,selected[0]);
    }
}
