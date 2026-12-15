using System.Threading.Tasks;

using Contoso.Generated;

internal static class Consumer
{
    public static async Task UseClientAsync(StoreClient client)
    {
        await client.Default.ListItemsAsync();
        await client.Default.CreateItemAsync(new Item { Name = "sample" });
    }
}
