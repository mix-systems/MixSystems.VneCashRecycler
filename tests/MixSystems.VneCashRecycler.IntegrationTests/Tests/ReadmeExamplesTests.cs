using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace MixSystems.VneCashRecycler.IntegrationTests.Tests;

/// <summary>Compiles every C# block of the README, warnings included, so an example cannot drift from the API.</summary>
public class ReadmeExamplesTests
{
    private static readonly string ImplicitUsings = string.Concat(("System System.Collections.Generic System.IO System.Linq " +
        "System.Net.Http System.Threading System.Threading.Tasks Microsoft.AspNetCore.Builder Microsoft.AspNetCore.Http " +
        "Microsoft.Extensions.Configuration Microsoft.Extensions.DependencyInjection Microsoft.Extensions.Logging")
        .Split(' ').Select(name => $"global using {name};"));

    private static readonly MetadataReference[] References = [.. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
        .Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path))];

    // What the README calls "objects of your own application". Fields, so an example may declare the same name.
    private const string ApplicationObjects = """
        public WebApplicationBuilder builder = null!; public WebApplication app = null!; public CancellationToken ct;
        public MixSystems.VneCashRecycler.Clients.IVneCashRecyclerClient client = null!;
        """;

    [Fact]
    public void Every_example_compiles_without_warnings()
    {
        string readme = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "README.md")).ReplaceLineEndings("\n");
        string[] examples = [.. Regex.Matches(readme, "^```(?:csharp|cs)\n(.*?)^```", RegexOptions.Multiline | RegexOptions.Singleline)
            .Select(match => match.Groups[1].Value)
            .Where(example => !example.StartsWith("// Excerpt", StringComparison.Ordinal))];

        Assert.NotEmpty(examples);
        Assert.Empty(examples.SelectMany(Compile));
    }

    private static IEnumerable<string> Compile(string example)
    {
        const string usingLine = @"^using [\w.]+;\n";
        bool declaresTypes = Regex.IsMatch(example, "^(public|internal) ", RegexOptions.Multiline);
        string source = declaresTypes ? example : $$"""
            {{string.Concat(Regex.Matches(example, usingLine, RegexOptions.Multiline))}}
            public class Example
            {
                {{ApplicationObjects}}
                public async Task Run() { {{Regex.Replace(example, usingLine, "", RegexOptions.Multiline)}}
                    await Task.CompletedTask; }
            }
            """;

        return CSharpCompilation.Create(
                "ReadmeExample",
                [CSharpSyntaxTree.ParseText(ImplicitUsings), CSharpSyntaxTree.ParseText(source)],
                References,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable))
            .GetDiagnostics()
            .Where(diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning)
            .Select(diagnostic => $"{diagnostic.GetMessage()} in:\n{example}");
    }
}
