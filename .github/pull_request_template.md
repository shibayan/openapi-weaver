## Summary

<!-- Briefly describe the problem and the approach used. -->

## Related issue

<!-- Link the related issue when one exists. Use "Fixes #123" when applicable. -->

## Type of change

<!-- Check all that apply. -->

- [ ] Bug fix
- [ ] New feature
- [ ] Breaking change
- [ ] Documentation
- [ ] Refactoring or maintenance

## Validation

<!-- List the SDK versions, commands or manual checks you ran, and any checks you skipped. -->

- [ ] `dotnet build OpenApiWeaver.slnx --configuration Release`
- [ ] `dotnet format OpenApiWeaver.slnx --verify-no-changes --verbosity detailed --no-restore`
- [ ] `dotnet test --solution OpenApiWeaver.slnx --configuration Release --no-build`
- [ ] `./tests/PackageCompatibility/verify.ps1`
- [ ] Not applicable

## Impact checklist

- [ ] Added or updated tests for generator output, diagnostics, or supported OpenAPI shapes when behavior changed
- [ ] Updated `README.md` or documentation when user-facing behavior, configuration, or limitations changed
- [ ] Updated `AnalyzerReleases.Unshipped.md` when diagnostics were introduced or changed
- [ ] Called out breaking changes or notable generated output changes in the summary

## Notes for reviewers

<!-- Include any review focus areas, trade-offs, screenshots, generated output snippets, or follow-up work. -->
