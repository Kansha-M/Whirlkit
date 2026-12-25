using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json.Serialization;

namespace Whirlkit.Core;

public sealed record ReleaseFile(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("browser_download_url")] Uri Url,
    [property: JsonPropertyName("size")] long Size,
    [property: JsonPropertyName("digest")] string? Digest);

public sealed record Release(
    [property: JsonPropertyName("tag_name")] string Tag,
    [property: JsonPropertyName("html_url")] Uri Page,
    [property: JsonPropertyName("assets")] IReadOnlyList<ReleaseFile> Files)
{
    /// <summary>Reads "v1.2.3" or "1.2.3". Null for tags such as "nightly".</summary>
    public Version? Version => System.Version.TryParse(Tag.TrimStart('v', 'V'), out var version) ? version : null;

    public ReleaseFile File(string name) => Files.FirstOrDefault(file => file.Name == name)
        ?? throw new InvalidDataException($"{name} is missing from release {Tag}");
}

/// <summary>Finds and downloads files from GitHub releases, and checks them before anyone uses them.</summary>
/// <param name="api">Only tests change this.</param>
public sealed class GitHubReleases(HttpClient http, string api = "https://api.github.com")
{
    public static HttpClient NewClient()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Whirlkit");
        return http;
    }

    /// <param name="repository">For example "yt-dlp/yt-dlp".</param>
    public async Task<Release> LatestAsync(string repository, CancellationToken cancel = default) =>
        await http.GetFromJsonAsync<Release>($"{api}/repos/{repository}/releases/latest", cancel)
        ?? throw new InvalidDataException("GitHub sent an empty answer");

    /// <summary>
    /// Downloads to <paramref name="destination"/>. Throws, and leaves nothing behind, if the content does not
    /// match the SHA-256 GitHub lists for it.
    /// </summary>
    public async Task DownloadAsync(ReleaseFile file, string destination, IProgress<long>? progress = null, CancellationToken cancel = default)
    {
        const string prefix = "sha256:";
        if (file.Digest?.StartsWith(prefix, StringComparison.Ordinal) != true)
            throw new InvalidDataException($"GitHub lists no checksum for {file.Name}");

        try
        {
            using var response = await http.GetAsync(file.Url, HttpCompletionOption.ResponseHeadersRead, cancel);
            response.EnsureSuccessStatusCode();
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

            await using (var target = new FileStream(destination, FileMode.Create, FileAccess.Write))
            await using (var source = await response.Content.ReadAsStreamAsync(cancel))
            {
                var buffer = new byte[128 * 1024];
                long done = 0;
                for (int read; (read = await source.ReadAsync(buffer, cancel)) > 0;)
                {
                    hash.AppendData(buffer, 0, read);
                    await target.WriteAsync(buffer.AsMemory(0, read), cancel);
                    progress?.Report(done += read);
                }
            }

            if (!Convert.ToHexString(hash.GetHashAndReset()).Equals(file.Digest[prefix.Length..], StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"{file.Name} arrived damaged. Try again.");
        }
        catch
        {
            SafeFile.TryDelete(destination);
            throw;
        }
    }
}
