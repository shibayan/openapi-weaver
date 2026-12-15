using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

using Xunit;

namespace OpenApiWeaver.Tests;

public sealed partial class ClientGeneratorTests
{
    [Fact]
    public void DocumentPath_WithSpecialCharacters_GeneratesValidHintName()
    {
        const string openApi = """
            openapi: 3.0.3
            info: { title: Store, version: v1 }
            paths: {}
            """;
        var file = new InMemoryAdditionalText("temp/#!sandbox.{id}/store.yaml", openApi);
        var driver = CreateDriver([file]);
        var result = RunGenerator(ref driver);

        Assert.Empty(result.Diagnostics);
        Assert.Contains(result.GeneratedSources, static source => source.Contains("class StoreClient", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("api<id>.yaml", "api_003Cid_003E.yaml")]
    [InlineData("api.id.yaml", "api_id.yaml")]
    [InlineData("first/store.yaml", "second/store.yaml")]
    public void DocumentPaths_WithCollidingFileNames_GenerateDistinctHintNames(string firstPath, string secondPath)
    {
        const string openApi = """
            openapi: 3.0.3
            info: { title: Store, version: v1 }
            paths: {}
            """;
        var first = new InMemoryAdditionalText(firstPath, openApi);
        var second = new InMemoryAdditionalText(secondPath, openApi);
        // Keep the public client names distinct even when both documents have the same file name.
        var driver = CreateDriver([first, second], file => new Dictionary<string, string>
        {
            [BuildMetadataAdditionalFilesClientName] = file == first ? "First" : "Second"
        });
        var result = RunGenerator(ref driver);

        Assert.Empty(result.Diagnostics);
        Assert.Contains(result.GeneratedSources, static source => source.Contains("class FirstClient", StringComparison.Ordinal));
        Assert.Contains(result.GeneratedSources, static source => source.Contains("class SecondClient", StringComparison.Ordinal));
    }

    [Fact]
    public void UpdatingOneDocument_ReusesOtherClientAndSharedSupportTypes()
    {
        const string openApi = """
            openapi: 3.0.3
            info: { title: Store, version: v1 }
            paths:
              /items:
                get:
                  tags: [Inventory]
                  operationId: listItems
                  responses:
                    '204': { description: OK }
            """;
        var first = new InMemoryAdditionalText("first.yaml", openApi);
        // Tag clients share the namespace, so the two documents use distinct tags.
        var second = new InMemoryAdditionalText("second.yaml", openApi.Replace("Inventory", "Catalog", StringComparison.Ordinal));
        var driver = CreateDriver([first, second]);

        var initial = RunGenerator(ref driver);
        Assert.Empty(initial.Diagnostics);
        var before = GetSources(driver);
        Assert.Equal(3, before.Count);
        var firstHint = Assert.Single(before.Keys, static key => key.StartsWith("first_yaml.", StringComparison.Ordinal));
        var secondHint = Assert.Single(before.Keys, static key => key.StartsWith("second_yaml.", StringComparison.Ordinal));
        Assert.Contains("ListItemsAsync(", before[firstHint].ToString());
        Assert.Contains("class SecondClient", before[secondHint].ToString());

        var updatedContent = openApi.Replace("listItems", "findItems", StringComparison.Ordinal);
        var updated = new InMemoryAdditionalText(first.Path, updatedContent);
        driver = driver.ReplaceAdditionalText(first, updated);
        var changed = RunGenerator(ref driver);
        Assert.Empty(changed.Diagnostics);
        var after = GetSources(driver);
        Assert.Equal(3, after.Count);
        Assert.Contains("FindItemsAsync(", after[firstHint].ToString());
        Assert.Same(before[secondHint], after[secondHint]);
        Assert.Same(before["GeneratorTests.Support.g.cs"], after["GeneratorTests.Support.g.cs"]);

        // Replacing the file with identical content should hit GeneratorInput's value equality.
        driver = driver.ReplaceAdditionalText(updated, new InMemoryAdditionalText(updated.Path, updatedContent));
        Assert.Empty(RunGenerator(ref driver).Diagnostics);
        var unchanged = GetSources(driver);
        Assert.Same(after[firstHint], unchanged[firstHint]);

        static Dictionary<string, SourceText> GetSources(GeneratorDriver driver)
            => Assert.Single(driver.GetRunResult().Results).GeneratedSources
                .ToDictionary(static source => source.HintName, static source => source.SourceText, StringComparer.Ordinal);
    }
}
