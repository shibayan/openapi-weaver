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
        Assert.Contains("ListItemsAsync(", before["first_yaml.g.cs"].ToString());
        Assert.Contains("class SecondClient", before["second_yaml.g.cs"].ToString());

        var updatedContent = openApi.Replace("listItems", "findItems", StringComparison.Ordinal);
        var updated = new InMemoryAdditionalText(first.Path, updatedContent);
        driver = driver.ReplaceAdditionalText(first, updated);
        var changed = RunGenerator(ref driver);
        Assert.Empty(changed.Diagnostics);
        var after = GetSources(driver);
        Assert.Equal(3, after.Count);
        Assert.Contains("FindItemsAsync(", after["first_yaml.g.cs"].ToString());
        Assert.Same(before["second_yaml.g.cs"], after["second_yaml.g.cs"]);
        Assert.Same(before["GeneratorTests.Support.g.cs"], after["GeneratorTests.Support.g.cs"]);

        // Replacing the file with identical content should hit GeneratorInput's value equality.
        driver = driver.ReplaceAdditionalText(updated, new InMemoryAdditionalText(updated.Path, updatedContent));
        Assert.Empty(RunGenerator(ref driver).Diagnostics);
        var unchanged = GetSources(driver);
        Assert.Same(after["first_yaml.g.cs"], unchanged["first_yaml.g.cs"]);

        static Dictionary<string, SourceText> GetSources(GeneratorDriver driver)
            => Assert.Single(driver.GetRunResult().Results).GeneratedSources
                .ToDictionary(static source => source.HintName, static source => source.SourceText, StringComparer.Ordinal);
    }
}
