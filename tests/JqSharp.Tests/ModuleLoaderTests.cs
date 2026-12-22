namespace JqSharp.Tests;

// The module cases of gojq's cli/test.yaml that need the command's library paths (-L), run through JqModuleLoader
// on a copy of cli/testdata (the files the cases use) written to a temporary directory.
public class ModuleLoaderTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "jqsharp-modules-" + Guid.NewGuid().ToString("N"));

    public ModuleLoaderTests()
    {
        Write("15.jq", "import \"15\" as x;\n\ndef f: 1;\n");
        Write("16.jq", "import \"17\" as x;\n\ndef f: 1;\n");
        Write("17.jq", "import \"16\" as x;\n\ndef g: 2;\n");
        Write("18.jq", "include \"18\";\n\ndef f: 1;\n");
        Write("19.jq", "import \"21\" as x;\n\ndef f: x::f;\n");
        Write("20.jq", "import \"21\" as x;\n\ndef g: x::f + 1;\n");
        Write("21.jq", "def f: 42;\n");
        Write("22.jq", "import \"m3\" as x { search: [\"./m2\", \"./m3\"] };\n\ndef f: x::g;\n");
        Write("m1/m1.jq", "import \"m2\" as x;\n\ndef f: 42 | x::g;\n");
        Write("m1/m1.json", "42\n{\n  \"m1\": 42\n}\n");
        Write("m2/m2.jq", "import \"m3\" as x { \"search\": \"./\" };\nimport \"m3\" as $x { search: \"./\" };\n\ndef g: ., x::g, $x[];\n");
        Write("m2/m3.jq", "def g: 43;\n");
        Write("m2/m3.json", "44\n");
        Write("m3/m3.jq", "def g: 45;\n");
        Write("m4/m4.jq", "import \"m4\" as x { search: \"./lib\" };\n\ndef f: x::f + 1;\n");
        Write("m4/lib/m4.jq", "import \"m4\" as x { search: \"./lib\" };\n\ndef f: x::f * 10;\n");
        Write("m4/lib/lib/m4.jq", "def f: 4;\n");
    }

    public void Dispose()
    {
        Directory.Delete(_root, true);
    }

    private void Write(string name, string text)
    {
        string path = Path.Combine(_root, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    // An absolute path under the temporary directory, as a jq string literal body.
    private string Dir(string name)
    {
        return Path.Combine(_root, name).Replace('\\', '/');
    }

    private JqCode Compile(string src, params string[] paths)
    {
        return JqQuery.Parse(src).Compile(new JqCompilerOptions { ModuleLoader = new JqModuleLoader(paths) });
    }

    private string[] Run(string src, params string[] paths)
    {
        return Compile(src, paths).Run(0L).Select(static v => JqValue.ToJson(v)).ToArray();
    }

    [Theory]
    [InlineData("import \"15\" as x; x::f", "circular import of \"15\"")]
    [InlineData("import \"16\" as x; x::f", "circular import of \"16\"")]
    [InlineData("include \"18\"; f", "circular import of \"18\"")]
    public void Should_ReportCircularImport_When_ModulesImportThemselves(string src, string message)
    {
        JqException err = Assert.ThrowsAny<JqException>(() => Compile(src, _root));

        Assert.Equal(message, err.Message);
    }

    [Fact]
    public void Should_LoadModuleForEachImporter_When_ModulesImportSameModule()
    {
        Assert.Equal(new[] { "[42,43]" }, Run("import \"19\" as x; import \"20\" as y; [x::f, y::g]", _root));
    }

    [Fact]
    public void Should_SearchEachPath_When_ModuleSearchIsArray()
    {
        // 22.jq searches ./m2 before ./m3, so m2/m3.jq (43) wins over m3/m3.jq (45)
        Assert.Equal(new[] { "43" }, Run("import \"22\" as x; x::f", _root));
    }

    [Fact]
    public void Should_ResolveSearchFromModuleDirectory_When_ModulesHaveSameName()
    {
        // m4/m4.jq imports m4/lib/m4.jq, which imports m4/lib/lib/m4.jq: (4 * 10) + 1
        Assert.Equal(new[] { "41" }, Run("import \"m4\" as x; x::f", _root));
    }

    [Fact]
    public void Should_SearchDirectory_When_QueryGivesSearchPath()
    {
        Assert.Equal(new[] { "0", "43", "44" }, Run($"include \"m2\" {{ search: \"{Dir("m2")}\" }}; g"));
    }

    [Fact]
    public void Should_SearchDirectories_When_QueryGivesSearchPaths()
    {
        string search = $"[\"{Dir("m1")}\", \"{Dir("m2")}\"]";

        Assert.Equal(new[] { "0", "43", "44", "[44]" },
            Run($"include \"m2\" {{ search: {search} }}; import \"m3\" as $x {{ search: {search} }}; g, $x"));
    }

    [Theory]
    [InlineData("import \"m3\" as x { search: \"{m1}\" }; x::g")]
    [InlineData("import \"m3\" as $x { search: [null, \"{m1}\"] }; $x")]
    public void Should_NotFallBackToLibraryPaths_When_SearchPathIsGiven(string src)
    {
        // m3 is in the library path m2, but a search path replaces the library paths
        JqException err = Assert.ThrowsAny<JqException>(() => Compile(src.Replace("{m1}", Dir("m1")), Path.Combine(_root, "m2")));

        Assert.Equal("module not found: \"m3\"", err.Message);
    }

    [Fact]
    public void Should_UseLibraryPaths_When_SearchPathIsNotGiven()
    {
        Assert.Equal(new[] { "43" }, Run("import \"m3\" as x; x::g", Path.Combine(_root, "m2")));
    }

    [Fact]
    public void Should_ReportCircularImport_When_ModuleImportsItselfThroughSearchPath()
    {
        Write("self/s.jq", "import \"s\" as x { search: \"./\" };\n\ndef f: 1;\n");

        JqException err = Assert.ThrowsAny<JqException>(() => Compile("import \"s\" as x; x::f", Path.Combine(_root, "self")));

        Assert.Equal("circular import of \"s\"", err.Message);
    }
}
