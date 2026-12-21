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