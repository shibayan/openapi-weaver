# Working on OpenApiWeaver

Start with `CONTRIBUTING.md` and the relevant section of `README.md`. Reproduce bugs with the smallest OpenAPI document that shows the failure. Run the regression test before and after the fix.

## Find the right layer

- Follow `OpenApiWeaverDocument` from `src/OpenApiWeaver/buildTransitive/` to `Generator/ClientGenerator.Input.cs` and `Generator/ClientGenerator.DocumentReader.cs`. Plain `AdditionalFiles` are intentionally ignored.
- Look in `OpenApi/` for schema analysis, `Generator/Transforming/` for model construction, and `CodeGeneration/` or `Generator/SupportTypes/` for emitted C#. Keep inline name registration consistent with model construction.
- Preserve the generator's `netstandard2.0` target and the .NET 10 consumer baseline. The compiler loading the analyzer can be older than the Roslyn packages used by tests. Check analyzer dependencies against that host.
- Include new generation inputs in incremental equality and hashing. Reuse the same driver to test edits, unchanged files and shared support types.

## Choose the regression test

Use the partial `ClientGeneratorTests.*.cs` files in `tests/OpenApiWeaver.Tests/`. Shared helpers live in `ClientGeneratorTests.Infrastructure.cs`.

- For naming and API shape, use `GenerateSource`. The shared compilation checks C# 14, nullable and XML diagnostics. It allows missing XML comments (CS1591) and checks the comments that are present.
- For HTTP or JSON behavior, use `LoadGeneratedAssembly`. Capture the actual URL, headers or body with the existing handlers. Check both request and response serialization.
- For schemas, cover relevant inline and referenced forms. Required values may be nullable. For inheritance, vary declaration order and check both directions of property and nested type collisions. Preserve CLR and JSON names where possible.
- For unsupported inputs, use `RunGenerator` to check the OAW ID, severity and affected operations. Distinguish a skipped operation from document failure. Update `src/OpenApiWeaver/AnalyzerReleases.Unshipped.md` for diagnostic changes.

## Validate and report

Run the relevant commands from [Contributing](CONTRIBUTING.md#build-and-test). CI lives in `.github/workflows/ci.yml`. For generator, dependency or MSBuild changes, run the package consumer check. SampleApp references the analyzer directly and cannot check the shipped package layout.

Keep C# files UTF-8 with BOM per `.editorconfig`. For user-facing changes, check `README.md`, `docs/en/` and `docs/ja/`. Run `npm ci` and `npm run docs:build` from `docs/` for site changes.

Use `.github/pull_request_template.md` for the handoff. Report the SDK used, checks run or skipped and changes to generated APIs, diagnostics and HTTP behavior. Target `master` for PRs.
