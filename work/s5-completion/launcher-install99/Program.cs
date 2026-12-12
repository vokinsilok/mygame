using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text.Json;

const string root = "/Users/vokinsilok/DevGame";
var proofPath = Path.Combine(root, "work/s5-completion/launcher-ui40/BUNDLE.json");
using var proof = JsonDocument.Parse(File.ReadAllBytes(proofPath));
var bundle = proof.RootElement.GetProperty("path").GetString()!;
foreach (var file in proof.RootElement.GetProperty("files").EnumerateObject())
{
    using var stream = File.OpenRead(Path.Combine(bundle, file.Name));
    if (Convert.ToHexStringLower(SHA256.HashData(stream)) != file.Value.GetString())
        throw new IOException("LAUNCHER_BUNDLE_DRIFT");
}
var here = Path.Combine(root, "work/s5-completion/launcher-install99");
var resultPath = Path.Combine(here, "INSTALL.json");
if (File.Exists(resultPath)) throw new IOException("CREATE_ONLY_PROOF");
Environment.SetEnvironmentVariable("DEVGAME_RELEASE_TRUST", Path.Combine(root, "work/s4-integration/local-release40/dev-trust.json"));
Environment.SetEnvironmentVariable("DEVGAME_LAUNCHER_DATA_ROOT", Path.Combine(here, "data"));
var assemblyDirectory = Path.Combine(bundle, "Contents/MacOS");
AssemblyLoadContext.Default.Resolving += (_, name) =>
{
    var path = Path.Combine(assemblyDirectory, name.Name + ".dll");
    return File.Exists(path) ? AssemblyLoadContext.Default.LoadFromAssemblyPath(path) : null;
};
var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(assemblyDirectory, "DevGame.Launcher.dll"));
var type = assembly.GetType("DevGame.Launcher.S1ReleaseInstaller", throwOnError: true)!;
var installer = Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new object[] { new Uri("http://127.0.0.1:5380/") }, null)!;
var method = type.GetMethod("Install", BindingFlags.Instance | BindingFlags.NonPublic)!;
using var cancellation = new CancellationTokenSource(TimeSpan.FromMinutes(10));
var stages = new List<string>();
var task = (Task)method.Invoke(installer, new object[] { cancellation.Token, (Action<string>)(text => { stages.Add(text); Console.WriteLine(text); }) })!;
await task;
using var handle = (IDisposable)task.GetType().GetProperty("Result")!.GetValue(task)!;
var handleType = handle.GetType();
const BindingFlags members = BindingFlags.Instance | BindingFlags.NonPublic;
var release = (string)handleType.GetProperty("ReleaseId", members)!.GetValue(handle)!;
var tree = (string)handleType.GetProperty("Tree", members)!.GetValue(handle)!;
var entrypoint = (string)handleType.GetProperty("Entrypoint", members)!.GetValue(handle)!;
if (release != "s5.0.0-dev-qa-r40" || !Path.GetFullPath(tree).StartsWith(Path.Combine(here, "data") + Path.DirectorySeparatorChar, StringComparison.Ordinal))
    throw new IOException("WRONG_RELEASE_OR_INSTALL_SCOPE");
await (Task)handleType.GetMethod("RevalidateAsync", members)!.Invoke(handle, new object[] { cancellation.Token })!;
var result = new { status = "REAL_PACKAGED_LAUNCHER40_INSTALLER_RETURNED_REVALIDATED_HANDLE", release, tree, entrypoint, ui_tested = false, original_install_changed = false, bundle_proof_sha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(proofPath))), stages };
using var output = new FileStream(resultPath, FileMode.CreateNew, FileAccess.Write);
JsonSerializer.Serialize(output, result, new JsonSerializerOptions { WriteIndented = true });
Console.WriteLine("SIGNED_INSTALL_COMPLETE_GUI_NOT_TESTED");
