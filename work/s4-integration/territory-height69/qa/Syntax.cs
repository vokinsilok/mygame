using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
var errors = args.SelectMany(path => CSharpSyntaxTree.ParseText(File.ReadAllText(path), new CSharpParseOptions(LanguageVersion.CSharp9), path).GetDiagnostics()).Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
foreach(var error in errors) Console.WriteLine(error);
Console.WriteLine("C#9 parse only: " + args.Length + " files / " + errors.Length + " syntax errors. Unity APIs/types are NOT compiled or executed.");
return errors.Length == 0 ? 0 : 1;
