namespace JqSharp;

/// <summary>
/// Loads the modules referred to by <c>import</c> and <c>include</c> directives.
/// </summary>
public interface IJqModuleLoader
{
    /// <summary>
    /// Returns the modules whose definitions are available to every query, like <c>~/.jq</c>.
    /// </summary>
    IEnumerable<JqQuery> LoadInitModules();

    /// <summary>
    /// Loads a jq module.
    /// </summary>
    /// <remarks>
    /// Throw an exception when the module cannot be loaded; <see cref="JqQuery.Compile"/> lets it propagate.
    /// Returning <see langword="null"/> is reported as <c>module not found</c>.
    /// </remarks>
    /// <param name="name">The module path given in the directive.</param>
    /// <param name="meta">The metadata object of the directive, or <see langword="null"/>.</param>
    JqQuery LoadModule(string name, Dictionary<string, object?>? meta);

    /// <summary>
    /// Loads a JSON data module (<c>import "path" as $name</c>); gojq binds the array of the values in the file.
    /// </summary>
    /// <param name="name">The module path given in the directive.</param>
    /// <param name="meta">The metadata object of the directive, or <see langword="null"/>.</param>
    object? LoadJson(string name, Dictionary<string, object?>? meta);
}

/// <summary>
/// Loads modules from the file system, searching the given directories.
/// </summary>
/// <remarks>
/// A <c>"search"</c> path, or array of paths, in the metadata of an import directive replaces the directories for that
/// import. Relative paths are resolved from the directory of the importing module, or from the current directory in
/// the main query, and may lead outside the directories.
/// </remarks>
public sealed class JqModuleLoader : IJqModuleLoader
{
    private readonly List<string> _paths = new();

    /// <summary>
    /// Creates a loader searching the directories in order. Empty paths are ignored; use <c>"."</c> for the current directory.
    /// A path named <c>.jq</c> that is a file is loaded as an init module.
    /// </summary>
    /// <param name="paths">The directories; <c>~/</c> and <c>$ORIGIN/</c> prefixes are expanded.</param>
    public JqModuleLoader(IEnumerable<string> paths)
    {
        if (paths is null)
        {
            throw new ArgumentNullException(nameof(paths));
        }
        foreach (string path in paths)
        {
            string p = ResolvePath(path, "");
            if (p != "")
            {
                _paths.Add(p);
            }
        }
    }

    /// <inheritdoc/>
    public IEnumerable<JqQuery> LoadInitModules()
    {
        List<JqQuery> qs = new();
        foreach (string path in _paths)
        {
            if (Path.GetFileName(path) != ".jq" || !File.Exists(path))
            {
                continue;
            }
            string cnt = File.ReadAllText(path);
            qs.Add(ParseModule(path, cnt, Path.GetDirectoryName(path) ?? ""));
        }
        return qs;
    }

    /// <inheritdoc/>
    public JqQuery LoadModule(string name, Dictionary<string, object?>? meta)
    {
        string path = LookupModule(name, ".jq", meta);
        string cnt = File.ReadAllText(path);
        return ParseModule(path, cnt, Path.GetDirectoryName(path) ?? "");
    }

    /// <inheritdoc/>
    public object? LoadJson(string name, Dictionary<string, object?>? meta)
    {
        string path = LookupModule(name, ".json", meta);
        try
        {
            return Decoder.DecodeAll(File.ReadAllText(path));
        }
        catch (JqException err)
        {
            throw new JsonParseError(path, err);
        }
    }

    private string LookupModule(string name, string extension, Dictionary<string, object?>? meta)
    {
        List<string> paths = _paths;
        if (meta != null && meta.TryGetValue("search", out object? search))
        {
            List<object?> searches = search as List<object?> ?? new List<object?> { search };
            paths = new List<string>();
            foreach (object? path in searches)
            {
                if (path is string s)
                {
                    string p = ResolvePath(s, "");
                    if (p != "")
                    {
                        paths.Add(p);
                    }
                }
            }
        }
        foreach (string dir in paths)
        {
            // Joined like Go's filepath.Join: a rooted name stays under dir instead of replacing it as in Path.Combine.
            string path = dir + Path.DirectorySeparatorChar + name + extension;
            if (File.Exists(path))
            {
                return path;
            }
            path = dir + Path.DirectorySeparatorChar + name + Path.DirectorySeparatorChar + name.Substring(name.LastIndexOfAny(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }) + 1) + extension;
            if (File.Exists(path))
            {
                return path;
            }
        }
        throw new SimpleError("module not found: " + Encoder.Marshal(name));
    }

    private static JqQuery ParseModule(string path, string cnt, string dir)
    {
        JqQuery q;
        try
        {
            q = JqQuery.Parse(cnt);
        }
        catch (JqParseException err)
        {
            throw new QueryParseError(path, err);
        }
        if (q.Imports != null)
        {
            foreach (Import i in q.Imports)
            {
                if (i.Meta?.KeyVals == null)
                {
                    continue;
                }
                foreach (ConstObjectKeyVal e in i.Meta.KeyVals)
                {
                    if (e.Key == "search" || e.KeyString == "search")
                    {
                        List<ConstTerm> vs = e.Val.Array != null ? e.Val.Array.Elems ?? new List<ConstTerm>() : new List<ConstTerm> { e.Val };
                        foreach (ConstTerm v in vs)
                        {
                            if (v.TryToString(out string p))
                            {
                                p = ResolvePath(p, dir);
                                if (p != "")
                                {
                                    v.Str = p;
                                }
                                else
                                {
                                    v.Null = true;
                                }
                            }
                        }
                    }
                }
            }
        }
        return q;
    }

    private static string ResolvePath(string path, string dir)
    {
        if (string.IsNullOrEmpty(path))
        {
            return "";
        }
        if (path.StartsWith("~/", StringComparison.Ordinal))
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return home == "" ? "" : Clean(Path.Combine(home, path.Substring(2)));
        }
        if (path.StartsWith("$ORIGIN/", StringComparison.Ordinal))
        {
            return Clean(Path.Combine(AppContext.BaseDirectory, path.Substring(8)));
        }
        if (Path.IsPathRooted(path))
        {
            return path;
        }
        return dir == "" ? path : Clean(Path.Combine(dir, path));
    }

    // Like Go's filepath.Clean: drops "." and "name/.." elements, so a directory always gets the same name.
    private static string Clean(string path)
    {
        string root = Path.GetPathRoot(path) ?? "";
        List<string> parts = new();
        foreach (string part in path.Substring(root.Length).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
        {
            if (part == "" || part == ".")
            {
                continue;
            }
            if (part == ".." && parts.Count > 0 && parts[parts.Count - 1] != "..")
            {
                parts.RemoveAt(parts.Count - 1);
            }
            else if (part != ".." || root == "")
            {
                parts.Add(part);
            }
        }
        string s = root + string.Join(Path.DirectorySeparatorChar.ToString(), parts);
        return s == "" ? "." : s;
    }
}
