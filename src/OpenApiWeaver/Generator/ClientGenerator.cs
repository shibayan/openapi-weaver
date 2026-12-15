using System.Globalization;
using System.Security.Cryptography;
using System.Text;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using Microsoft.OpenApi.Reader;

namespace OpenApiWeaver;

[Generator]
public sealed partial class ClientGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var openApiFiles = context.AdditionalTextsProvider
            .Where(static file => IsOpenApiDocument(file.Path))
            .Combine(context.AnalyzerConfigOptionsProvider)
            .Select(static (pair, cancellationToken) => TryCreateInput(pair.Left, pair.Right, cancellationToken))
            .Where(static input => input is not null);

        context.RegisterSourceOutput(openApiFiles, static (productionContext, input) =>
        {
            EmitClientSource(productionContext, input!);
        });

        var namespaces = openApiFiles
            .Select(static (input, _) => input!.RootNamespace)
            .Collect()
            .SelectMany(static (items, _) => items.Distinct(StringComparer.Ordinal));

        context.RegisterSourceOutput(namespaces, static (productionContext, rootNamespace) =>
        {
            var source = SupportTypesEmitter.Emit(rootNamespace);
            var hintName = string.IsNullOrEmpty(rootNamespace)
                ? "OpenApiWeaver.Support.g.cs"
                : $"{SanitizeHintName(rootNamespace)}.Support.g.cs";
            productionContext.AddSource(hintName, SourceText.From(source, Encoding.UTF8));
        });
    }

    private static void EmitClientSource(SourceProductionContext productionContext, GeneratorInput input)
    {
        if (string.IsNullOrWhiteSpace(input.Content))
        {
            productionContext.ReportDiagnostic(OpenApiWeaverDiagnostics.CreateDocumentEmpty(input.Path));
            return;
        }

        ReadResult readResult;
        try
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(input.Content), writable: false);
            readResult = ReadOpenApiDocument(input.Path, stream);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            productionContext.ReportDiagnostic(OpenApiWeaverDiagnostics.CreateDocumentInvalid(input.Path, exception.Message));
            return;
        }

        var document = readResult.Document;
        var diagnostic = readResult.Diagnostic;
        if (document?.Paths is null)
        {
            productionContext.ReportDiagnostic(OpenApiWeaverDiagnostics.CreateDocumentInvalid(
                input.Path,
                "The document does not contain valid paths or could not be loaded."));
            return;
        }

        if (diagnostic?.Errors.Count > 0)
        {
            productionContext.ReportDiagnostic(OpenApiWeaverDiagnostics.CreateDocumentHasWarnings(
                input.Path,
                diagnostic.Errors.Select(static error => error.Message)));
        }

        try
        {
            var transformer = new Transformer(input.Path, input.RootNamespace, input.ClientName, document);
            var model = transformer.Transform();
            foreach (var skippedOperation in transformer.SkippedOperations)
            {
                productionContext.ReportDiagnostic(OpenApiWeaverDiagnostics.CreateOperationSkipped(
                    input.Path,
                    skippedOperation.Kind,
                    skippedOperation.Operation,
                    skippedOperation.Message));
            }

            var source = new Emitter(model).Emit();
            productionContext.AddSource(GetDocumentHintName(input.Path), SourceText.From(source, Encoding.UTF8));
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (UnsupportedGenerationException exception)
        {
            productionContext.ReportDiagnostic(OpenApiWeaverDiagnostics.CreateDocumentUnsupported(input.Path, exception.Kind, exception.Message));
        }
        catch (Exception exception)
        {
            productionContext.ReportDiagnostic(OpenApiWeaverDiagnostics.CreateDocumentInvalid(input.Path, exception.Message));
        }
    }

    private static string GetDocumentHintName(string path)
    {
        // Keep a readable file name, but distinguish paths even when sanitization makes them identical.
        using var sha256 = SHA256.Create();
        var hash = sha256.ComputeHash(Encoding.UTF8.GetBytes(path));
        var suffix = BitConverter.ToString(hash, 0, 16).Replace("-", string.Empty);
        var name = SanitizeHintName(Path.GetFileName(path));

        // Leave room for the suffix when the compiler writes generated files to disk.
        if (name.Length > 64)
        {
            name = name.Substring(0, 64);
        }

        return $"{name}.{suffix}.g.cs";
    }

    private static string SanitizeHintName(string value)
    {
        // Roslyn rejects some valid path characters (for example '#' in a temporary directory).
        var builder = new StringBuilder(value.Length);
        foreach (var ch in value)
        {
            if (char.IsLetterOrDigit(ch) || ch is '_' or '-' or ' ')
            {
                builder.Append(ch);
            }
            else if (ch is '.' or '\\' or '/' or ':')
            {
                builder.Append('_');
            }
            else
            {
                builder.Append('_').Append(((int)ch).ToString("X4", CultureInfo.InvariantCulture));
            }
        }

        return builder.ToString();
    }

    private sealed class UnsupportedGenerationException(string message, UnsupportedFeatureKind kind = UnsupportedFeatureKind.General) : Exception(message)
    {
        public UnsupportedFeatureKind Kind { get; } = kind;
    }
}
