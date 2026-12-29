using System.Buffers;
using System.Net.Http;
using System.Security.Cryptography;

namespace SeeMe;

// A corrupt or interrupted download must never become a detector input.
internal sealed class ModelStore(string directory, HttpClient client)
{
    public static readonly ModelStore Default = new(AppPaths.Data, new HttpClient { Timeout = TimeSpan.FromMinutes(3) });

    public static async Task<bool> IsVerifiedAsync(string path, Model model, CancellationToken token)
    {
        if (!File.Exists(path) || new FileInfo(path).Length != model.Bytes) return false;
        await using var existing = File.OpenRead(path);
        var hash = await SHA256.HashDataAsync(existing, token).ConfigureAwait(false);
        return Convert.ToHexString(hash) == model.Sha256;
    }

    public async Task<string> EnsureAsync(Model model, CancellationToken token)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, model.File);
        if (await IsVerifiedAsync(path, model, token).ConfigureAwait(false)) return path;

        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromMinutes(3));
            using var response = await client.GetAsync(model.Url, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            await using var input = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
            await using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true))
            {
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var buffer = ArrayPool<byte>.Shared.Rent(81920);
                try
                {
                    long remaining = model.Bytes;
                    int count;
                    while ((count = await input.ReadAsync(buffer.AsMemory(), timeout.Token).ConfigureAwait(false)) > 0)
                    {
                        remaining -= count;
                        if (remaining < 0) throw new InvalidDataException($"Unexpected size for {model.File}.");
                        hash.AppendData(buffer, 0, count);
                        await output.WriteAsync(buffer.AsMemory(0, count), timeout.Token).ConfigureAwait(false);
                    }
                    if (remaining != 0 || Convert.ToHexString(hash.GetHashAndReset()) != model.Sha256)
                        throw new InvalidDataException($"Could not verify {model.File}. Check the connection or update See Me.");
                }
                finally { ArrayPool<byte>.Shared.Return(buffer); }
            }
            token.ThrowIfCancellationRequested();
            File.Move(temp, path, overwrite: true);
            return path;
        }
        finally { File.Delete(temp); }
    }
}
