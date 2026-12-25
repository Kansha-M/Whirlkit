using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Whirlkit.Core.Tests;

/// <summary>Answers like GitHub, without the network.</summary>
internal sealed class FakeGitHub : HttpMessageHandler
{
    private readonly Dictionary<string, byte[]> _answers = [];

    public GitHubReleases Releases => new(new HttpClient(this), "https://api.test");

    public List<string> Requests { get; } = [];

    public void Publish(string repository, string tag, params (string Name, byte[] Content)[] files) =>
        Publish(repository, tag, corrupt: false, files);

    public void Publish(string repository, string tag, bool corrupt, params (string Name, byte[] Content)[] files)
    {
        foreach (var (name, content) in files) _answers[$"https://files.test/{repository}/{name}"] = corrupt ? [.. content, 0] : content;
        _answers[$"https://api.test/repos/{repository}/releases/latest"] = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
        {
            tag_name = tag,
            html_url = $"https://files.test/{repository}",
            assets = files.Select(file => new
            {
                name = file.Name,
                browser_download_url = $"https://files.test/{repository}/{file.Name}",
                size = file.Content.Length,
                digest = "sha256:" + Convert.ToHexString(SHA256.HashData(file.Content)).ToLowerInvariant(),
            }),
        }));
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var url = request.RequestUri!.ToString();
        Requests.Add(url);
        return Task.FromResult(_answers.TryGetValue(url, out var content)
            ? new HttpResponseMessage { Content = new ByteArrayContent(content) { Headers = { ContentType = new("application/json") } } }
            : new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}
