using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

// Это interop-проба, не полноценный installer/verifier контракта.
static byte[] Decode(string value) => Convert.FromBase64String(value.Replace('-', '+').Replace('_', '/') + new string('=', (4 - value.Length % 4) % 4));
static bool Signature(byte[] data, byte[] signature, RSA key) => key.VerifyData(data, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pss);
static bool Target(JsonElement payload, string os, string arch, string role) => payload.GetProperty("variants").EnumerateArray().Count(v => {
    var t = v.GetProperty("target");
    return t.GetProperty("os").GetString() == os && t.GetProperty("role").GetString() == role && (t.GetProperty("arch").GetString() == arch || t.GetProperty("arch").GetString() == "universal2" && (arch == "arm64" || arch == "x86_64"));
}) == 1;

var folder = Path.GetFullPath(args[0]);
using var manifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder, "releases/actor-bridge-r2-rsa-set-v1/manifest.json")));
var env = manifest.RootElement;
var payloadBytes = Decode(env.GetProperty("payload").GetString()!);
var keyId = env.GetProperty("key_id").GetString()!;
var data = Encoding.ASCII.GetBytes("devgame.release.v1\n" + keyId + "\n").Concat(payloadBytes).ToArray();
var signature = Decode(env.GetProperty("signature").GetString()!);
using var key = RSA.Create();
key.ImportFromPem(File.ReadAllText(Path.Combine(folder, "public.pem")));
if (key.KeySize != 3072 || !Signature(data, signature, key)) throw new Exception("SIGNATURE_FAILED");
var tampered = (byte[])data.Clone();
tampered[^1] ^= 1;
if (Signature(tampered, signature, key)) throw new Exception("TAMPER_ACCEPTED");
using var other = RSA.Create(3072);
if (Signature(data, signature, other)) throw new Exception("WRONG_KEY_ACCEPTED");
using var payload = JsonDocument.Parse(payloadBytes);
if (!Target(payload.RootElement, "macos", "arm64", "client") || !Target(payload.RootElement, "macos", "x86_64", "client") || !Target(payload.RootElement, "windows", "x86_64", "client") || !Target(payload.RootElement, "linux", "x86_64", "server")) throw new Exception("TARGET_MISSING");
if (Target(payload.RootElement, "linux", "x86_64", "client") || Target(payload.RootElement, "windows", "arm64", "client")) throw new Exception("WRONG_TARGET_ACCEPTED");
Console.WriteLine(JsonSerializer.Serialize(new { code = "INTEROP_PASSED", runtime = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription, os = System.Runtime.InteropServices.RuntimeInformation.OSDescription, signatureBytes = signature.Length, runtimeReleaseSha256 = Convert.ToHexStringLower(SHA256.HashData(payloadBytes)), checks = new[] { "PythonRSA3072_PSS_SHA256_salt32_to_DotNetVerifyData", "manifest_tamper_rejected", "wrong_key_rejected", "four_native_selections", "wrong_target_rejected" } }));
