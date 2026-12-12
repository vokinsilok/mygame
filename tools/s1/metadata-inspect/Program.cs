using System;
using System.IO;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
foreach (var path in args)
{
 using var stream=File.OpenRead(path); using var pe=new PEReader(stream); var md=pe.GetMetadataReader();
 Console.WriteLine(Path.GetFileName(path));
 foreach (var handle in md.TypeDefinitions)
 {
  var type=md.GetTypeDefinition(handle); var name=md.GetString(type.Namespace)+"."+md.GetString(type.Name);
  if (!name.Contains("Sysroot") && !name.Contains("Toolchain")) continue;
  string parent="<none>";
  if(type.BaseType.Kind==HandleKind.TypeReference) { var b=md.GetTypeReference((TypeReferenceHandle)type.BaseType);parent=md.GetString(b.Namespace)+"."+md.GetString(b.Name); }
  if(type.BaseType.Kind==HandleKind.TypeDefinition) { var b=md.GetTypeDefinition((TypeDefinitionHandle)type.BaseType);parent=md.GetString(b.Namespace)+"."+md.GetString(b.Name); }
  Console.WriteLine(name+" : "+parent);
 }
}
