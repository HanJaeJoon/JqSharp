namespace JqSharp.Tests;

// Regressions at the .NET boundary found in the 0.1.1 audit: null and odd values from options and loaders.
public class ApiBoundaryTests
{
    [Fact]
    public void Should_GiveMessage_When_ErrorValueIsTooDeepToEncode()
    {
        Exception? caught = null;
        string? message = null;
        // The depth guard trips relative to the stack size; pin 1 MB so Linux (8 MB default) behaves like Windows.
        var thread = new Thread(() =>
        {
            try
            {
                JqQuery.Parse("reduce range(20000) as $i (0; [.]) | error").Run(null).ToList();
            }
            catch (Exception e)
            {
                caught = e;
                try { message = e.Message; }
                catch (Exception inner) { caught = inner; }
            }
        }, 1024 * 1024);
        thread.Start();
        thread.Join();

        Assert.IsType<JqValueException>(caught);
        Assert.StartsWith("error: [", message);
    }

    [Fact]
    public void Should_ConvertNumber_When_CustomLoaderReturnsInt()
    {
        JqCode code = JqQuery.Parse("import \"x\" as $x; $x + 1").Compile(new JqCompilerOptions { ModuleLoader = new StubLoader(5) });

        Assert.Equal(new object?[] { 6L }, code.Run(null));
    }

    [Fact]
    public void Should_ThrowArgumentException_When_CustomLoaderReturnsUnsupportedType()
    {
        JqQuery query = JqQuery.Parse("import \"x\" as $x; $x");

        Assert.Throws<ArgumentException>(() => query.Compile(new JqCompilerOptions { ModuleLoader = new StubLoader(new[] { 1, 2 }) }));
    }

    [Fact]
    public void Should_TreatAsEmpty_When_LoadInitModulesReturnsNull()
    {
        JqCode code = JqQuery.Parse(".").Compile(new JqCompilerOptions { ModuleLoader = new StubLoader(null) });

        Assert.Equal(new object?[] { 1L }, code.Run(1L));
    }

    [Fact]
    public void Should_GiveEmptyEnvironment_When_EnvironLoaderReturnsNull()
    {
        JqCode code = JqQuery.Parse("$ENV, env").Compile(new JqCompilerOptions { EnvironLoader = static () => null! });

        Assert.Equal(new[] { "{}", "{}" }, code.Run(null).Select(JqValue.ToJson));
    }

    [Fact]
    public void Should_SkipEntry_When_EnvironLoaderReturnsNullEntry()
    {
        JqCode code = JqQuery.Parse("$ENV").Compile(new JqCompilerOptions { EnvironLoader = static () => new[] { null!, "A=1" } });

        Assert.Equal(new[] { "{\"A\":\"1\"}" }, code.Run(null).Select(JqValue.ToJson));
    }

    [Fact]
    public void Should_ThrowJqException_When_VariableNameIsNull()
    {
        JqQuery query = JqQuery.Parse(".");

        Assert.ThrowsAny<JqException>(() => query.Compile(new JqCompilerOptions { Variables = new string[] { null! } }));
    }

    [Fact]
    public void Should_IgnorePath_When_SearchDirectoryIsNull()
    {
        JqQuery query = JqQuery.Parse("import \"none\" as x; .");

        JqException err = Assert.ThrowsAny<JqException>(() => query.Compile(new JqCompilerOptions { ModuleLoader = new JqModuleLoader(new string[] { null! }) }));
        Assert.Equal("module not found: \"none\"", err.Message);
    }

    [Fact]
    public void Should_ReportModuleNotFound_When_ModuleNameHasInvalidPathCharacters()
    {
        JqQuery query = JqQuery.Parse("import \"a|b<\" as x; .");

        JqException err = Assert.ThrowsAny<JqException>(() => query.Compile(new JqCompilerOptions { ModuleLoader = new JqModuleLoader(new[] { Path.GetTempPath() }) }));
        Assert.Equal("module not found: \"a|b<\"", err.Message);
    }

    private sealed class StubLoader(object? json) : IJqModuleLoader
    {
        public IEnumerable<JqQuery> LoadInitModules() => null!;

        public JqQuery LoadModule(string name, Dictionary<string, object?>? meta) => null!;

        public object? LoadJson(string name, Dictionary<string, object?>? meta) => json;
    }
}
