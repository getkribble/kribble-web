namespace Server.Shared;

public static class StreamExtensions
{
    /// <summary>
    /// Returns null as soon as the stream is longer than <paramref name="maxLength"/>, so
    /// that an upload can't fill the memory.
    /// </summary>
    public static async Task<byte[]?> ReadAtMostAsync(this Stream stream, int maxLength, CancellationToken cancellationToken)
    {
        using var content = new MemoryStream();
        var buffer = new byte[81920];

        while (true)
        {
            var readCount = await stream.ReadAsync(buffer, cancellationToken);
            if (readCount == 0)
            {
                return content.ToArray();
            }

            if (content.Length + readCount > maxLength)
            {
                return null;
            }

            content.Write(buffer, 0, readCount);
        }
    }
}
