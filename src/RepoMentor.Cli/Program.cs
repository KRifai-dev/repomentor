using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Npgsql;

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

var connString = "Host=localhost;Port=5432;Database=repomentor;Username=repo;Password=mentor";
await using var conn = new NpgsqlConnection(connString);
await conn.OpenAsync();

await using (var clearCmd = new NpgsqlCommand("TRUNCATE TABLE chunks;", conn))
{
    await clearCmd.ExecuteNonQueryAsync();
}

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

        await using var insertCmd = new NpgsqlCommand(
            "INSERT INTO chunks (file_path, symbol_name, start_line, end_line, content) VALUES (@f, @s, @start, @end, @c)",
            conn);
        insertCmd.Parameters.AddWithValue("f", file);
        insertCmd.Parameters.AddWithValue("s", name);
        insertCmd.Parameters.AddWithValue("start", start);
        insertCmd.Parameters.AddWithValue("end", end);
        insertCmd.Parameters.AddWithValue("c", code);
        await insertCmd.ExecuteNonQueryAsync();
    }
}  

await using var countCmd = new NpgsqlCommand("SELECT COUNT(*) FROM chunks;", conn);
var total = (long)(await countCmd.ExecuteScalarAsync() ?? 0L);
Console.WriteLine($"Stored chunks: {total}");
 