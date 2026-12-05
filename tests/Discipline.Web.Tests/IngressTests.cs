using System.Net;
using Microsoft.AspNetCore.Http;

namespace Discipline.Web.Tests;

/// <summary>[HA-05, HA-06] Ingress base path and the connection allowlist.</summary>
public class IngressTests : IClassFixture<AppFactory>
{
    private readonly AppFactory _app;
    public IngressTests(AppFactory app) => _app = app;

    [Fact]
    public async Task Ingress_path_becomes_the_base_href()
    {
        var c = _app.CreateClient();
        var req = new HttpRequestMessage(HttpMethod.Get, "/");
        req.Headers.Add("X-Ingress-Path", "/api/hassio_ingress/AbC_12-3");
        var html = await (await c.SendAsync(req)).Content.ReadAsStringAsync();
        Assert.Contains("<base href=\"/api/hassio_ingress/AbC_12-3/\"", html);
    }

    [Fact]
    public async Task Without_ingress_the_base_href_is_root()
    {
        var html = await _app.CreateClient().GetStringAsync("/");
        Assert.Contains("<base href=\"/\"", html);
    }

    [Theory]
    [InlineData("/somewhere/else")]
    [InlineData("//evil.example/api/hassio_ingress/x")]
    [InlineData("/api/hassio_ingress/x/../../y")]
    [InlineData("/api/hassio_ingress/\"><script>")]
    public async Task Unexpected_ingress_paths_are_ignored(string header)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, "/");
        req.Headers.TryAddWithoutValidation("X-Ingress-Path", header);
        var html = await (await _app.CreateClient().SendAsync(req)).Content.ReadAsStringAsync();
        Assert.Contains("<base href=\"/\"", html);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/programs")]
    [InlineData("/exercises")]
    [InlineData("/history")]
    [InlineData("/settings")]
    [InlineData("/healthz")]
    [InlineData("/favicon.png")]
    [InlineData("/fonts/inter.woff2")]
    public async Task Pages_and_assets_load(string path)
    {
        var res = await _app.CreateClient().GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
    }

    private static async Task<int> Call(bool restrict, string ip, string path)
    {
        var ctx = new DefaultHttpContext();
        ctx.Connection.RemoteIpAddress = IPAddress.Parse(ip);
        ctx.Request.Path = path;
        var reached = false;
        await new IngressMiddleware(_ => { reached = true; return Task.CompletedTask; }, restrict,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<IngressMiddleware>.Instance).InvokeAsync(ctx);
        return reached ? 200 : ctx.Response.StatusCode;
    }

    [Theory]
    [InlineData("172.30.32.2", "/", 200)]                 // the Supervisor's ingress proxy
    [InlineData("::ffff:172.30.32.2", "/", 200)]          // same, on a dual-stack socket
    [InlineData("172.30.32.1", "/", 403)]                 // anything else on the hassio network
    [InlineData("172.30.33.7", "/", 403)]                 // another app
    [InlineData("192.168.1.20", "/", 403)]                // the LAN
    [InlineData("127.0.0.1", "/internal/backup-prepare", 200)] // backup_pre hook
    [InlineData("127.0.0.1", "/healthz", 200)]
    [InlineData("127.0.0.1", "/", 403)]
    public async Task Restricted_mode_only_admits_ingress_and_local_hooks(string ip, string path, int expected)
        => Assert.Equal(expected, await Call(restrict: true, ip, path));

    [Theory]
    [InlineData("192.168.1.20", "/", 200)]
    [InlineData("192.168.1.20", "/internal/backup-prepare", 403)]
    [InlineData("127.0.0.1", "/internal/backup-prepare", 200)]
    public async Task Unrestricted_mode_still_keeps_internal_local(string ip, string path, int expected)
        => Assert.Equal(expected, await Call(restrict: false, ip, path));
}
