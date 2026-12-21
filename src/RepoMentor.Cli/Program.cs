using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

var root = args.Length > 0 ? args[0] : ".";
string[] skip = ["bin", "obj", ".git"];

var files = Directory
    .EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
    .Select(f => Path.GetRelativePath(root, f))
    .Where(f => !f.Split(Path.DirectorySeparatorChar).Any(skip.Contains))
    .Where(f => !f.Contains("secret", StringComparison.OrdinalIgnoreCase))
    .ToList();

files.ForEach(Console.WriteLine);
Console.WriteLine($"{files.Count} files");

foreach (var file in files)
{
    var code = File.ReadAllText(Path.Combine(root, file));
    var tree = CSharpSyntaxTree.ParseText(code);

    foreach (var node in tree.GetRoot().DescendantNodes())
    {
        var name = node switch
        {
            ClassDeclarationSyntax c => c.Identifier.Text,
            MethodDeclarationSyntax m => m.Identifier.Text,
            _ => null
        };
        if (name is null) continue;

        var span = node.GetLocation().GetLineSpan();
        var start = span.StartLinePosition.Line + 1;
        var end = span.EndLinePosition.Line + 1;
        Console.WriteLine($"{file}:{start}-{end} {name}");
    }
}