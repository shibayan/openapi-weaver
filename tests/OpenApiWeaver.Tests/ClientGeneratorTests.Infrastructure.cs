using System.Collections.Immutable;
using System.Reflection;
using System.Runtime.Loader;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

using Xunit;

namespace OpenApiWeaver.Tests;

public sealed partial class ClientGeneratorTests
{
    private const string BuildMetadataAdditionalFilesClientName = "build_metadata.AdditionalFiles.ClientName";
    private const string BuildMetadataAdditionalFilesNamespace = "build_metadata.AdditionalFiles.Namespace";
    private const string BuildMetadataAdditionalFilesItemKind = "build_metadata.AdditionalFiles.OpenApiWeaverItemKind";
    private const string OpenApiWeaverDocumentItemKind = "Document";
    private const string DocumentEmptyDiagnosticId = "OAW001";
    private const string DocumentHasWarningsDiagnosticId = "OAW002";
    private const string DocumentInvalidDiagnosticId = "OAW003";
    private const string DocumentUnsupportedDiagnosticId = "OAW004";
    private const string RequestBodyUnsupportedDiagnosticId = "OAW005";
    private const string DiscriminatorUnsupportedDiagnosticId = "OAW006";
    private const string SchemaUnsupportedDiagnosticId = "OAW007";
    private const string ParameterUnsupportedDiagnosticId = "OAW008";

    private static string GenerateSource(string openApi, IReadOnlyDictionary<string, string>? additionalFileOptions = null)
    {
        var result = RunGenerator(openApi, additionalFileOptions);
        AssertNoErrorDiagnostics(result);
        return string.Join(Environment.NewLine, result.GeneratedSources);
    }

    private static readonly ImmutableArray<MetadataReference> s_metadataReferences = [..
        ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))!
            .Split(Path.PathSeparator)
            .Distinct()
            .Select(static path => (MetadataReference)MetadataReference.CreateFromFile(path))];

    // Compile generated code as a .NET 10 consumer, even when the test runner uses a newer compiler.
    private static readonly CSharpParseOptions s_parseOptions = new(
        LanguageVersion.CSharp14,
        DocumentationMode.Diagnose,
        preprocessorSymbols: ["NET", "NET10_0", "NETCOREAPP", "NET8_0_OR_GREATER", "NET9_0_OR_GREATER", "NET10_0_OR_GREATER"]);

    private static readonly CSharpCompilation s_compilation = CSharpCompilation.Create(
        "GeneratorTests",
        [CSharpSyntaxTree.ParseText("internal sealed class Marker {}", s_parseOptions)],
        s_metadataReferences,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

    private static GeneratorTestResult RunGenerator(
        string openApi,
        IReadOnlyDictionary<string, string>? additionalFileOptions = null,
        bool isOpenApiWeaverDocument = true)
    {
        var additionalText = new InMemoryAdditionalText("test.yaml", openApi);
        var driver = CreateDriver([additionalText], _ => additionalFileOptions, isOpenApiWeaverDocument);
        return RunGenerator(ref driver);
    }

    private static GeneratorDriver CreateDriver(
        IReadOnlyList<AdditionalText> documents,
        Func<AdditionalText, IReadOnlyDictionary<string, string>?>? getFileOptions = null,
        bool isOpenApiWeaverDocument = true)
    {
        var optionsProvider = new TestAnalyzerConfigOptionsProvider(
            globalOptions: new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["build_property.RootNamespace"] = "GeneratorTests"
            },
            documents.ToDictionary(
                static file => file.Path,
                file => CreateAdditionalFileOptions(getFileOptions?.Invoke(file), isOpenApiWeaverDocument),
                StringComparer.Ordinal));

        return CSharpGeneratorDriver.Create(
            generators: [new ClientGenerator().AsSourceGenerator()],
            additionalTexts: documents,
            parseOptions: s_parseOptions,
            optionsProvider: optionsProvider);
    }

    private static GeneratorTestResult RunGenerator(ref GeneratorDriver driver)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        driver = driver.RunGeneratorsAndUpdateCompilation(s_compilation, out var output, out var diagnostics, cancellationToken);
        var result = Assert.Single(driver.GetRunResult().Results);
        Assert.Null(result.Exception);

        // OAW diagnostics are asserted by each test. Allow missing XML comments, but check existing ones.
        Assert.Empty(output.GetDiagnostics(cancellationToken).Where(static diagnostic =>
            diagnostic.Severity == DiagnosticSeverity.Error
            || (diagnostic.Severity == DiagnosticSeverity.Warning && diagnostic.Id != "CS1591")));

        var sources = result.GeneratedSources.Select(static source => source.SourceText.ToString()).ToArray();
        return new GeneratorTestResult(diagnostics, sources, output);
    }

    private static IReadOnlyDictionary<string, string> CreateAdditionalFileOptions(
        IReadOnlyDictionary<string, string>? additionalFileOptions,
        bool isOpenApiWeaverDocument)
    {
        var options = new Dictionary<string, string>(StringComparer.Ordinal);

        if (isOpenApiWeaverDocument)
        {
            options[BuildMetadataAdditionalFilesItemKind] = OpenApiWeaverDocumentItemKind;
        }

        if (additionalFileOptions is not null)
        {
            foreach (var pair in additionalFileOptions)
            {
                options[pair.Key] = pair.Value;
            }
        }

        return options;
    }

    private static Diagnostic AssertSingleErrorDiagnostic(GeneratorTestResult result, string diagnosticId)
    {
        var diagnostic = Assert.Single(
            result.Diagnostics,
            diagnostic => string.Equals(diagnostic.Id, diagnosticId, StringComparison.Ordinal));

        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        return diagnostic;
    }

    private static Diagnostic AssertOnlyErrorDiagnostic(GeneratorTestResult result, string diagnosticId)
    {
        var diagnostic = Assert.Single(result.Diagnostics);

        Assert.Equal(diagnosticId, diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        return diagnostic;
    }

    private static Diagnostic AssertOnlyOperationSkippedDiagnostic(GeneratorTestResult result, string diagnosticId, string skippedMethodName)
    {
        var diagnostic = Assert.Single(result.Diagnostics);

        Assert.Equal(diagnosticId, diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.Contains("was skipped", diagnostic.GetMessage());
        Assert.Contains(result.GeneratedSources, static source => source.Contains(": IDisposable", StringComparison.Ordinal));
        Assert.DoesNotContain(result.GeneratedSources, source => source.Contains($" {skippedMethodName}Async(", StringComparison.Ordinal));
        return diagnostic;
    }

    private static void AssertNoErrorDiagnostics(GeneratorTestResult result)
    {
        Assert.DoesNotContain(result.Diagnostics, static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
    }

    private static void AssertNoClientSource(GeneratorTestResult result)
    {
        Assert.DoesNotContain(result.GeneratedSources, static source => source.Contains(": IDisposable", StringComparison.Ordinal));
    }

    private static LoadedGeneratorAssembly LoadGeneratedAssembly(string openApi)
    {
        var result = RunGenerator(openApi);
        AssertNoErrorDiagnostics(result);

        using var assemblyStream = new MemoryStream();
        var emitResult = result.Compilation.Emit(assemblyStream);
        Assert.True(
            emitResult.Success,
            string.Join(Environment.NewLine, emitResult.Diagnostics.Select(static diagnostic => diagnostic.ToString())));

        assemblyStream.Position = 0;

        var loadContext = new AssemblyLoadContext($"OpenApiWeaver.Tests.{Guid.NewGuid():N}", isCollectible: true);
        var assembly = loadContext.LoadFromStream(assemblyStream);
        return new LoadedGeneratorAssembly(loadContext, assembly);
    }

    private sealed class InMemoryAdditionalText(string path, string content) : AdditionalText
    {
        public override string Path { get; } = path;

        public override SourceText GetText(CancellationToken cancellationToken = default)
            => SourceText.From(content);
    }

    private sealed class TestAnalyzerConfigOptionsProvider(
        IReadOnlyDictionary<string, string> globalOptions,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? additionalFileOptions) : AnalyzerConfigOptionsProvider
    {
        private readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> _additionalFileOptions =
            additionalFileOptions ?? new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal);

        public override AnalyzerConfigOptions GlobalOptions { get; } = new DictionaryAnalyzerConfigOptions(globalOptions);

        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree)
            => DictionaryAnalyzerConfigOptions.Empty;

        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile)
            => _additionalFileOptions.TryGetValue(textFile.Path, out var options)
                ? new DictionaryAnalyzerConfigOptions(options)
                : DictionaryAnalyzerConfigOptions.Empty;
    }

    private sealed class DictionaryAnalyzerConfigOptions(IReadOnlyDictionary<string, string> options) : AnalyzerConfigOptions
    {
        public static DictionaryAnalyzerConfigOptions Empty { get; } = new(new Dictionary<string, string>(StringComparer.Ordinal));

        public override bool TryGetValue(string key, out string value)
        {
            if (options.TryGetValue(key, out var configuredValue))
            {
                value = configuredValue;
                return true;
            }

            value = string.Empty;
            return false;
        }
    }

    private sealed class GeneratorTestResult(
        IReadOnlyList<Diagnostic> diagnostics,
        IReadOnlyList<string> generatedSources,
        Compilation compilation)
    {
        public IReadOnlyList<Diagnostic> Diagnostics { get; } = diagnostics;

        public IReadOnlyList<string> GeneratedSources { get; } = generatedSources;

        public Compilation Compilation { get; } = compilation;
    }

    private sealed class LoadedGeneratorAssembly(AssemblyLoadContext loadContext, Assembly assembly) : IDisposable
    {
        public Assembly Assembly { get; } = assembly;

        public void Dispose()
        {
            loadContext.Unload();
        }
    }
}
