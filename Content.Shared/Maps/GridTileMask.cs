namespace Content.Shared.Maps;

/// <summary>Stores a tile flag in eight-by-eight grid chunks.</summary>
internal static class GridTileMask
{
    public const int ChunkSize = 8;

    public static bool Contains(Dictionary<Vector2i, ulong> data, Vector2i tile)
    {
        var chunk = SharedMapSystem.GetChunkIndices(tile, ChunkSize);
        return data.TryGetValue(chunk, out var flags) && (flags & Bit(tile)) != 0;
    }

    public static bool Set(Dictionary<Vector2i, ulong> data, Vector2i tile, bool enabled)
    {
        var chunk = SharedMapSystem.GetChunkIndices(tile, ChunkSize);
        data.TryGetValue(chunk, out var previous);
        var bit = Bit(tile);
        var flags = enabled ? previous | bit : previous & ~bit;
        if (flags == previous)
            return false;

        if (flags == 0)
            data.Remove(chunk);
        else
            data[chunk] = flags;
        return true;
    }

    private static ulong Bit(Vector2i tile)
    {
        var offset = SharedMapSystem.GetChunkRelative(tile, ChunkSize);
        return 1UL << (offset.X + offset.Y * ChunkSize);
    }
}
