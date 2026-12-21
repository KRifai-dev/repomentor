using System.Net.Http.Json;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Npgsql;
using Pgvector;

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
var dataSourceBuilder = new NpgsqlDataSourceBuilder(connString);
dataSourceBuilder.UseVector();
await using var dataSource = dataSourceBuilder.Build();

await using var conn = await dataSource.OpenConnectionAsync();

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

        var chunkVec = await GetEmbeddingAsync(code);

        await using var insertCmd = new NpgsqlCommand(
            "INSERT INTO chunks (file_path, symbol_name, start_line, end_line, content, embedding) VALUES (@f, @s, @start, @end, @c, @emb)",
            conn);
        insertCmd.Parameters.AddWithValue("f", file);
        insertCmd.Parameters.AddWithValue("s", name);
        insertCmd.Parameters.AddWithValue("start", start);
        insertCmd.Parameters.AddWithValue("end", end);
        insertCmd.Parameters.AddWithValue("c", code);
        insertCmd.Parameters.AddWithValue("emb", chunkVec);
        await insertCmd.ExecuteNonQueryAsync();
    }
}

await using var countCmd = new NpgsqlCommand("SELECT COUNT(*) FROM chunks;", conn);
var total = (long)(await countCmd.ExecuteScalarAsync() ?? 0L);
Console.WriteLine($"Stored chunks: {total}");

var queryText = args.Length > 1 ? string.Join(' ', args.Skip(1)) : "Where is Add defined?";
var queryVec = await GetEmbeddingAsync(queryText);

await using var cmd = new NpgsqlCommand(
    """
    SELECT id, file_path, symbol_name, start_line, end_line, content,
           (embedding <=> @queryVec) AS vec_dist,
           ts_rank_cd(search_tsv, plainto_tsquery('english', @queryText)) AS kw_rank
    FROM chunks
    WHERE embedding IS NOT NULL
    ORDER BY (embedding <=> @queryVec) ASC, kw_rank DESC
    LIMIT 5;
    """,
    conn);

cmd.Parameters.AddWithValue("queryVec", queryVec);
cmd.Parameters.AddWithValue("queryText", queryText);

await using var reader = await cmd.ExecuteReaderAsync();
while (await reader.ReadAsync())
{
    Console.WriteLine($"{reader.GetString(1)}:{reader.GetInt32(3)}-{reader.GetInt32(4)} {reader.GetString(2)}");
}

async Task<Vector> GetEmbeddingAsync(string text)
{
    using var http = new HttpClient { BaseAddress = new Uri("http://localhost:11434") };
    var response = await http.PostAsJsonAsync("/api/embed", new { model = "nomic-embed-text", input = text });
    response.EnsureSuccessStatusCode();
    var payload = await response.Content.ReadFromJsonAsync<OllamaEmbedResponse>();
    var values = payload?.Embeddings?.FirstOrDefault() ?? throw new InvalidOperationException("Empty embedding response.");
    return new Vector(values);
}

record OllamaEmbedResponse(float[][]? Embeddings);
