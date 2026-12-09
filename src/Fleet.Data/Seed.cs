namespace Fleet.Data;

public static class Seed
{
    // Adds the default categories only to an empty table. The names come from the dictionary,
    // which Fleet.Data does not know, so the caller passes them in.
    public static async Task<int> EnsureCategories(IFleetStore store, IReadOnlyList<string> names)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(names);
        if ((await store.ListCategories(true)).Count > 0)
        {
            return 0;
        }

        var created = 0;
        foreach (var name in names)
        {
            if ((await store.CreateCategory(name)).Status == StoreStatus.Ok)
            {
                created++;
            }
        }

        return created;
    }
}
