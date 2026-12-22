using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Discipline.Core;
using Discipline.Web.Services;
using Microsoft.AspNetCore.Hosting;

namespace Discipline.Web.Tests;

/// <summary>[NUT-15, HA-18] The real Claude client against a local stand-in for the Anthropic API: what it sends and how it reads replies.</summary>
public sealed class ClaudeFoodAiTests : IDisposable
{
    private readonly HttpListener _http = new();
    private readonly string _url;
    private readonly Queue<(int Status, string Body)> _replies = new();
    public List<(string Auth, string? Beta, JsonDocument Body)> Requests { get; } = [];

    public ClaudeFoodAiTests()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        _url = $"http://127.0.0.1:{port}/";
        _http.Prefixes.Add(_url);
        _http.Start();
        _ = Task.Run(async () =>
        {
            while (_http.IsListening)
            {
                HttpListenerContext ctx;
                try { ctx = await _http.GetContextAsync(); } catch { return; }
                using var reader = new StreamReader(ctx.Request.InputStream);
                var body = await reader.ReadToEndAsync();
                lock (Requests) Requests.Add((ctx.Request.Headers["Authorization"] ?? "", ctx.Request.Headers["anthropic-beta"], JsonDocument.Parse(body)));
                var (status, reply) = _replies.Count > 0 ? _replies.Dequeue() : (500, "{}");
                ctx.Response.StatusCode = status;
                ctx.Response.ContentType = "application/json";
                var bytes = Encoding.UTF8.GetBytes(reply);
                await ctx.Response.OutputStream.WriteAsync(bytes);
                ctx.Response.Close();
            }
        });
    }

    private static string Message(string stop, params object[] content) => JsonSerializer.Serialize(new
    {
        id = "msg_test", type = "message", role = "assistant", model = "claude-opus-5-6", content,
        stop_reason = stop, stop_sequence = (string?)null, usage = new { input_tokens = 900, output_tokens = 300 },
    });

    private const string RibEye = """{"kind":"food","note":"USDA data for a 10 oz rib eye.","name":"Rib eye steak","serving":"1 steak (10 oz, cooked)","kcal":830,"protein_g":68,"carbs_g":0,"fat_g":61,"labels":["Dinner"],"recipe_servings":null,"ingredients":[],"source_url":null}""";

    private AppFactory App(string model = "claude-opus-5-6") => new()
    {
        Configure = b =>
        {
            b.UseSetting(ClaudeFoodAi.KeyOption, "sk-ant-test-key");
            b.UseSetting(ClaudeFoodAi.ModelOption, model);
            b.UseSetting("Discipline:AnthropicBaseUrl", _url.TrimEnd('/'));
        },
    };

    [Fact] // NUT-15: the request, a paused search carried on, and the JSON read into a draft
    public async Task Asks_claude_with_search_fetch_a_schema_and_fallbacks()
    {
        _replies.Enqueue((200, Message("pause_turn", new { type = "text", text = "Searching for rib eye nutrition." })));
        _replies.Enqueue((200, Message("end_turn", new { type = "text", text = RibEye })));
        using var app = App();
        _ = app.Server;
        await app.Get<FoodLibraryService>().SaveFoodAsync(new(null, "Milk", "1 cup", 100, 8, 12, 2.5m, ["Breakfast"]));

        var draft = await app.Get<IFoodAi>().AskAsync("nutrition in a rib eye", await app.Get<FoodLibraryService>().RowsAsync());

        Assert.Equal(("Rib eye steak", 830, 68m, "USDA data for a 10 oz rib eye."), (draft.Food.Name, draft.Food.Kcal, draft.Food.ProteinG, draft.Note));
        Assert.Equal(2, Requests.Count);
        var (key, beta, body) = Requests[0];
        Assert.Equal("Bearer sk-ant-test-key", key); // the SDK sends the key as a Bearer token
        Assert.Contains("server-side-fallback-2026-07-01", beta);
        var b = body.RootElement;
        Assert.Equal("claude-opus-5-6", b.GetProperty("model").GetString());
        Assert.Equal("default", b.GetProperty("fallbacks").GetString());
        Assert.Equal("medium", b.GetProperty("output_config").GetProperty("effort").GetString());
        Assert.Equal("json_schema", b.GetProperty("output_config").GetProperty("format").GetProperty("type").GetString());
        var item = b.GetProperty("output_config").GetProperty("format").GetProperty("schema").GetProperty("properties").GetProperty("ingredients").GetProperty("items");
        Assert.Contains("labels", item.GetProperty("required").EnumerateArray().Select(x => x.GetString())); // each recipe food's own labels
        Assert.Equal(["web_search_20260318", "web_fetch_20260318"], b.GetProperty("tools").EnumerateArray().Select(t => t.GetProperty("type").GetString()));
        var user = b.GetProperty("messages")[0].GetProperty("content").ToString();
        Assert.Contains("Request: nutrition in a rib eye", user);
        Assert.Contains("| Milk | 1 cup | 100 | 8 | 12 | 2.5", user); // My foods, for matching
        Assert.DoesNotContain("sk-ant", body.RootElement.ToString());
        // The paused turn went back with the request
        Assert.Equal(2, Requests[1].Body.RootElement.GetProperty("messages").GetArrayLength());
    }

    [Fact] // HA-18: Haiku has no fallback; the model option is used
    public async Task Haiku_is_asked_without_fallbacks()
    {
        _replies.Enqueue((200, Message("end_turn", new { type = "text", text = RibEye })));
        using var app = App("claude-haiku-5-5");
        _ = app.Server;
        await app.Get<IFoodAi>().AskAsync("rib eye", []);
        var b = Requests.Single().Body.RootElement;
        Assert.Equal("claude-haiku-5-5", b.GetProperty("model").GetString());
        Assert.False(b.TryGetProperty("fallbacks", out _));
    }

    [Theory] // NUT-15: failures say why
    [InlineData(401, "authentication_error", "The Anthropic API key was refused.")]
    [InlineData(404, "not_found_error", "The model claude-opus-5-6 wasn't found.")]
    [InlineData(400, "invalid_request_error", "Anthropic refused the request:")]
    public async Task Errors_are_worded_for_the_user(int status, string type, string start)
    {
        _replies.Enqueue((status, JsonSerializer.Serialize(new { type = "error", error = new { type, message = "nope" } })));
        using var app = App();
        _ = app.Server;
        var ex = await Assert.ThrowsAsync<FoodAiException>(() => app.Get<IFoodAi>().AskAsync("rib eye", []));
        Assert.StartsWith(start, ex.Message);
    }

    [Fact] // NUT-15: a refusal saves nothing and says so
    public async Task A_refusal_is_explained()
    {
        _replies.Enqueue((200, Message("refusal")));
        using var app = App();
        _ = app.Server;
        var ex = await Assert.ThrowsAsync<FoodAiException>(() => app.Get<IFoodAi>().AskAsync("something odd", []));
        Assert.StartsWith("Claude declined", ex.Message);
    }

    public void Dispose()
    {
        _http.Stop();
        _http.Close();
    }
}
