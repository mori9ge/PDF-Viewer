using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using PdfViewer.App.Setup;
using PdfViewer.Core.Setup;
using Velopack.Locators;
using Velopack.Sources;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// Decision 151: what Velopack's standard query really sends, recorded by a server on this computer (no internet): the
/// address of the repository, Accept and the name and version of Velopack; no identifier, no token, no version of the app.
/// </summary>
[Collection(TimingTestGroup.Name)]
public sealed class UpdateRequestTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("PdfViewerUpdate-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public async Task The_query_carries_nothing_about_the_user()
    {
        await using var server = new LocalServer();
        var package = RandomNumberGenerator.GetBytes(5000);
        server.AddRelease("1.1.1", package, prerelease: false);
        server.AddRelease("9.0.0", package, prerelease: true);
        var client = Client(server);

        var update = await client.CheckAsync(CancellationToken.None);

        Assert.Equal("1.1.1", update?.Version); // the prerelease is ignored
        Assert.Equal(new[] { "GET /api/v3/repos/mori9ge/PDF-Viewer/releases?per_page=10&page=1", "GET /download/1.1.1/releases.win.json" }, server.Requests.Select(r => r.Line));

        await client.DownloadAsync(update!, CancellationToken.None);
        Assert.Equal("GET /download/1.1.1/PDF-Viewer-1.1.1-full.nupkg", server.Requests.Last().Line);
        Assert.Equal(package, File.ReadAllBytes(Path.Combine(_dir, "packages", "PDF-Viewer-1.1.1-full.nupkg")));

        Assert.All(server.Requests, request =>
        {
            Assert.Equal(new[] { "Accept", "Accept-Encoding", "Host", "User-Agent" }, request.Headers.Keys.Except(new[] { "Connection" }, StringComparer.OrdinalIgnoreCase).Order(StringComparer.Ordinal));
            Assert.Equal("Velopack/1.2.161", request.Headers["User-Agent"]);
            Assert.Contains(request.Headers["Accept"], new[] { "application/vnd.github.v3+json", "application/octet-stream" });
        });

        // Velopack keeps a random id for staged releases in its package folder. It never leaves the computer.
        var id = File.ReadAllText(Path.Combine(_dir, "packages", ".betaId")).Trim('\uFEFF', '\r', '\n');
        Assert.True(Guid.TryParse(id, out _));
        Assert.DoesNotContain(server.Requests, r => r.Line.Contains(id, StringComparison.OrdinalIgnoreCase) || r.Headers.Values.Any(v => v.Contains(id, StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public async Task The_same_version_is_no_update_and_a_private_repository_an_error()
    {
        await using var server = new LocalServer();
        server.AddRelease("1.1.0", new byte[10], prerelease: false);
        Assert.Null(await Client(server).CheckAsync(CancellationToken.None));

        await using var hidden = new LocalServer(); // GitHub answers 404 for a repository that is not public
        var error = await Assert.ThrowsAsync<System.Net.Http.HttpRequestException>(() => Client(hidden).CheckAsync(CancellationToken.None));
        Assert.Equal(HttpStatusCode.NotFound, error.StatusCode);
    }

    [Fact]
    public async Task A_damaged_package_is_refused()
    {
        await using var server = new LocalServer();
        server.AddRelease("1.1.1", RandomNumberGenerator.GetBytes(5000), prerelease: false, damaged: true);
        var client = Client(server);
        var update = await client.CheckAsync(CancellationToken.None);

        await Assert.ThrowsAnyAsync<Exception>(() => client.DownloadAsync(update!, CancellationToken.None));
        Assert.Empty(Directory.GetFiles(Path.Combine(_dir, "packages"), "*.nupkg"));
    }

    [Fact]
    public void The_program_asks_its_own_repository() =>
        Assert.Equal("https://github.com/mori9ge/PDF-Viewer", InstallLayout.RepositoryUrl);

    private VelopackUpdateClient Client(LocalServer server)
    {
        var packages = Directory.CreateDirectory(Path.Combine(_dir, "packages")).FullName;
        var locator = new TestVelopackLocator(InstallLayout.PackageId, "1.1.0", packages);
        return new VelopackUpdateClient(new LocalSource(server.Address), locator);
    }

    /// <summary>The real GitHub source, only with the address of the local server (Velopack drops the port of other hosts).</summary>
    private sealed class LocalSource(string address) : GithubSource(address + "/mori9ge/PDF-Viewer", null, false)
    {
        protected override Uri GetApiBaseUrl(Uri repoUrl) => new(address + "/api/v3/");
    }

    private sealed record Request(string Line, Dictionary<string, string> Headers);

    /// <summary>A small HTTP server on the loopback address that answers like a GitHub server of its own ("/api/v3").</summary>
    private sealed class LocalServer : IAsyncDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _stop = new();
        private readonly Dictionary<string, byte[]> _files = new(StringComparer.Ordinal);
        private readonly List<string> _releases = new();
        private readonly Task _serving;

        public LocalServer()
        {
            _listener.Start();
            _serving = ServeAsync();
        }

        public ConcurrentQueue<Request> Requests { get; } = new();

        public string Address => $"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}";

        public void AddRelease(string version, byte[] package, bool prerelease, bool damaged = false)
        {
            var name = $"PDF-Viewer-{version}-full.nupkg";
#pragma warning disable CA5350 // the checksum Velopack expects in its index next to SHA-256
            var sha1 = Convert.ToHexString(SHA1.HashData(package));
#pragma warning restore CA5350
            var sha256 = Convert.ToHexString(SHA256.HashData(package));
            _files[$"/download/{version}/{name}"] = damaged ? package.Reverse().ToArray() : package;
            _files[$"/download/{version}/releases.win.json"] = Encoding.UTF8.GetBytes(
                $$"""{"Assets":[{"PackageId":"PDF-Viewer","Version":"{{version}}","Type":"Full","FileName":"{{name}}","SHA1":"{{sha1}}","SHA256":"{{sha256}}","Size":{{package.Length}}}]}""");
            var assets = string.Join(",", new[] { name, "releases.win.json" }.Select(f => $$"""{"name":"{{f}}","browser_download_url":"{{Address}}/download/{{version}}/{{f}}"}"""));
            _releases.Add($$"""{"name":"{{version}}","prerelease":{{(prerelease ? "true" : "false")}},"published_at":"2026-12-18T08:00:00Z","assets":[{{assets}}]}""");
            _files["/api/v3/repos/mori9ge/PDF-Viewer/releases?per_page=10&page=1"] = Encoding.UTF8.GetBytes("[" + string.Join(",", _releases) + "]");
        }

        public async ValueTask DisposeAsync()
        {
            await _stop.CancelAsync();
            _listener.Stop();
            await _serving;
            _stop.Dispose();
        }

        private async Task ServeAsync()
        {
            try
            {
                while (true)
                {
                    using var connection = await _listener.AcceptTcpClientAsync(_stop.Token);
                    await AnswerAsync(connection.GetStream());
                }
            }
            catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException)
            {
                // the test is over
            }
        }

        private async Task AnswerAsync(NetworkStream stream)
        {
            using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
            if (await reader.ReadLineAsync(_stop.Token) is not { } first)
            {
                return;
            }

            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            while (await reader.ReadLineAsync(_stop.Token) is { Length: > 0 } line)
            {
                var colon = line.IndexOf(':', StringComparison.Ordinal);
                headers[line[..colon]] = line[(colon + 1)..].Trim();
            }

            var target = first.Split(' ')[1];
            Requests.Enqueue(new Request(first[..first.LastIndexOf(' ')], headers));
            var found = _files.TryGetValue(target, out var body);
            body ??= Array.Empty<byte>();
            await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {(found ? "200 OK" : "404 Not Found")}\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n"), _stop.Token);
            await stream.WriteAsync(body, _stop.Token);
        }
    }
}
