using System.Globalization;
using System.Text;
using System.Text.Json;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Beta.Messages;
using Discipline.Core;

namespace Discipline.Web.Services;

/// <summary>A reason Ask AI couldn't answer, worded for the user [NUT-15].</summary>
public sealed class FoodAiException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Drafts a food or recipe from a question or a link [NUT-15, NUT-16].</summary>
public interface IFoodAi
{
    /// <summary>An API key is set [HA-18].</summary>
    bool Configured { get; }

    Task<AiDraft> AskAsync(string request, IReadOnlyList<LibraryRow> myFoods, CancellationToken ct = default);
}

/// <summary>
/// Ask AI with Anthropic's Claude [NUT-15, NUT-16, HA-18]: one request, with web search and web fetch, returning the
/// draft as structured JSON. The key and model come from the app's options (/data/options.json).
/// </summary>
public sealed class ClaudeFoodAi(IConfiguration config, ILogger<ClaudeFoodAi> log) : IFoodAi
{
    public const string KeyOption = "anthropic_api_key", ModelOption = "anthropic_model", DefaultModel = "claude-opus-5-6";

    private string? Key => config[KeyOption] is { Length: > 0 } k ? k.Trim() : null;
    private string Model => config[ModelOption] is { Length: > 0 } m ? m.Trim() : DefaultModel;

    public bool Configured => Key is not null;

    private const string Instructions = """
        You fill in nutrition for a fitness app's food library. The user is in the US: use US servings (oz, cups,
        tbsp, pieces), and kcal and grams of protein, carbs and fat per serving.

        Decide whether the request is one food or a recipe. A dish made of several foods, or a link to a recipe page or a
        cooking video, is a recipe; a product, a restaurant item or a single ingredient is a food.
        - Food: one typical serving unless the user names an amount. Give the brand or restaurant in the name when there
          is one.
        - Recipe: list each ingredient as a food with its own serving and nutrition per serving, and how many of those
          servings the whole recipe uses. Set how many servings the recipe makes, from the source if it says, otherwise
          your best estimate.
        - The user's own foods are listed with ids. When an ingredient is the same food as one of them, set its
          existing_food_id and use that food's serving and numbers.

        Prefer published numbers (a brand's label, a restaurant's nutrition guide, USDA data); search the web when that
        would help. Read any link the user gives. TikTok and Instagram pages often can't be read: then work from what you
        can see (a caption, the same recipe elsewhere) or estimate, and say so. Otherwise estimate from similar foods.

        In note, write one or two short, plain sentences to the user: where the numbers came from and anything you
        assumed (size, cut, cooking method, a stand-in). For example: "I couldn't find Walmart's own cheeseburger
        nutrition, so I used a typical fast-food single cheeseburger." No markdown.

        Give up to three short labels (such as Breakfast, Dinner, Snack, High protein), reusing the user's labels where
        they fit. In a recipe, give each ingredient up to two labels of its own too (such as Grain, Fruit, Dairy, High
        protein), again reusing the user's labels where they fit.
        """;

    public async Task<AiDraft> AskAsync(string request, IReadOnlyList<LibraryRow> myFoods, CancellationToken ct = default)
    {
        var key = Key ?? throw new FoodAiException("Add an Anthropic API key on Discipline's Configuration tab in Home Assistant to use Ask AI.");
        var model = Model;
        var client = config["Discipline:AnthropicBaseUrl"] is { Length: > 0 } baseUrl // tests only
            ? new AnthropicClient { ApiKey = key, BaseUrl = baseUrl }
            : new AnthropicClient { ApiKey = key };

        List<BetaMessageParam> messages = [new BetaUserMessageParam { Content = UserMessage(request, myFoods) }];
        try
        {
            for (var turn = 0; turn < 6; turn++)
            {
                var p = new MessageCreateParams
                {
                    Model = model,
                    MaxTokens = 16000,
                    System = Instructions,
                    Messages = messages,
                    // Effort: lookups don't need deep thought; medium is the default on these models, set explicitly
                    OutputConfig = new BetaOutputConfig
                    {
                        Effort = Effort.Medium,
                        Format = new BetaJsonOutputFormat { Schema = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(AiDraftJson.Schema)! },
                    },
                    Tools =
                    [
                        new BetaToolUnion(new BetaWebSearchTool20260318 { MaxUses = 4 }),
                        new BetaToolUnion(new BetaWebFetchTool20260318 { MaxUses = 3 }),
                    ],
                };
                // A declined request is answered by the recommended model instead, where there is one (not for Haiku).
                if (!model.Contains("haiku", StringComparison.OrdinalIgnoreCase))
                    p = p with { Betas = ["server-side-fallback-2026-07-01"], Fallbacks = new Default() };

                var started = DateTime.UtcNow;
                BetaMessage reply = await client.Beta.Messages.Create(p, ct);
                var stop = reply.StopReason?.Raw();
                log.LogInformation("Ask AI: {Model} replied ({Stop}) in {Seconds:0.0} s, {In} tokens in, {Out} out",
                    model, stop, (DateTime.UtcNow - started).TotalSeconds, reply.Usage.InputTokens, reply.Usage.OutputTokens);

                switch (stop)
                {
                    case "pause_turn": // a long search or fetch: send the turn back to let it carry on
                        messages.Add(new BetaAssistantMessageParam { Content = reply.Content.Select(b => new BetaContentBlockParam(b.Json)).ToList() });
                        continue;
                    case "end_turn":
                        var json = reply.Content.Select(b => b.TryPickText(out var t) ? t.Text : null).LastOrDefault(t => !string.IsNullOrWhiteSpace(t));
                        if (json is null) throw new FoodAiException("Claude didn't send an answer. Try again, or ask more specifically.");
                        try { return AiDraftJson.Parse(json); }
                        catch (JsonException ex) { throw new FoodAiException("Claude's answer couldn't be read. Try again.", ex); }
                    case "refusal":
                        throw new FoodAiException("Claude declined to answer that. Try asking about a food or a recipe.");
                    case "max_tokens":
                        throw new FoodAiException("The answer was too long. Try a smaller recipe, or ask for part of it.");
                    case "schema_enforcement_failed" when turn == 0:
                        messages = [messages[0]]; // discard it and ask once more
                        continue;
                    default:
                        throw new FoodAiException($"Claude stopped without an answer ({stop}). Try again.");
                }
            }
            throw new FoodAiException("Claude took too many steps. Try asking more specifically.");
        }
        catch (AnthropicUnauthorizedException ex)
        {
            throw new FoodAiException("The Anthropic API key was refused. Check it on Discipline's Configuration tab.", ex);
        }
        catch (AnthropicForbiddenException ex)
        {
            throw new FoodAiException($"The API key isn't allowed to use {model}. Check the key's workspace, or pick another model.", ex);
        }
        catch (AnthropicNotFoundException ex)
        {
            throw new FoodAiException($"The model {model} wasn't found. Pick another on the Configuration tab.", ex);
        }
        catch (AnthropicRateLimitException ex)
        {
            throw new FoodAiException("Anthropic's rate limit was reached. Wait a minute and try again.", ex);
        }
        catch (AnthropicBadRequestException ex)
        {
            log.LogWarning("Ask AI: request refused: {Message}", ex.Message);
            throw new FoodAiException("Anthropic refused the request: " + ex.Message, ex);
        }
        catch (AnthropicServiceException ex)
        {
            log.LogWarning("Ask AI: {Type}: {Message}", ex.GetType().Name, ex.Message);
            throw new FoodAiException("Anthropic's service didn't answer. Try again in a moment.", ex);
        }
        catch (AnthropicIOException ex)
        {
            throw new FoodAiException("Couldn't reach Anthropic. Check Home Assistant's internet connection.", ex);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new FoodAiException("Claude took too long. Try again, or ask more specifically.", ex);
        }
    }

    /// <summary>The request and the user's foods (id, name, serving, per-serving numbers), for matching [NUT-16].</summary>
    private static string UserMessage(string request, IReadOnlyList<LibraryRow> myFoods)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Request: " + request.Trim());
        var foods = myFoods.Where(f => f.Kind == FoodKind.Food).OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase).Take(400).ToList();
        if (foods.Count > 0)
        {
            sb.AppendLine().AppendLine("My foods (id | name | serving | kcal | protein g | carbs g | fat g):");
            foreach (var f in foods)
                sb.AppendLine(string.Join(" | ", f.Id.ToString(CultureInfo.InvariantCulture), f.Name, f.Serving, f.Kcal.ToString(CultureInfo.InvariantCulture),
                    G(f.ProteinG), G(f.CarbsG), G(f.FatG)));
        }
        var labels = FoodRows.AllLabels(myFoods);
        if (labels.Count > 0) sb.AppendLine().AppendLine("My labels: " + string.Join(", ", labels));
        return sb.ToString();
        static string G(decimal? g) => g?.ToString("0.#", CultureInfo.InvariantCulture) ?? "-";
    }
}

/// <summary>Canned answers for local demos without a key (Development with --demo only), to try the screens.</summary>
public sealed class DemoFoodAi : IFoodAi
{
    public bool Configured => true;

    public async Task<AiDraft> AskAsync(string request, IReadOnlyList<LibraryRow> myFoods, CancellationToken ct = default)
    {
        await Task.Delay(1200, ct);
        if (request.Contains("http", StringComparison.OrdinalIgnoreCase) || request.Contains("oats", StringComparison.OrdinalIgnoreCase))
        {
            var milk = myFoods.FirstOrDefault(f => f.Kind == FoodKind.Food && f.Name.Equals("Milk", StringComparison.OrdinalIgnoreCase));
            return AiDraftJson.Parse($$"""
                {"kind":"recipe","note":"From the recipe page: 4 ingredients, makes 2 jars. I used 2% milk and estimated the honey at 1 tbsp.","name":"Berry overnight oats","serving":"","kcal":0,"protein_g":null,"carbs_g":null,"fat_g":null,
                 "labels":["Breakfast"],"recipe_servings":2,"source_url":"https://example.com/berry-overnight-oats",
                 "ingredients":[
                  {"name":"Old-fashioned oats","serving":"1/2 cup","servings":2,"kcal":150,"protein_g":5,"carbs_g":27,"fat_g":3,"labels":["Breakfast","Grain"],"existing_food_id":null},
                  {"name":"2% milk","serving":"1 cup","servings":1.5,"kcal":122,"protein_g":8,"carbs_g":12,"fat_g":4.8,"labels":["Dairy"],"existing_food_id":{{(milk is null ? "null" : milk.Id.ToString())}}},
                  {"name":"Blueberries","serving":"1/2 cup","servings":1,"kcal":42,"protein_g":0.5,"carbs_g":11,"fat_g":0.2,"labels":["Fruit"],"existing_food_id":null},
                  {"name":"Honey","serving":"1 tbsp","servings":1,"kcal":64,"protein_g":0,"carbs_g":17,"fat_g":0,"labels":["Sweetener"],"existing_food_id":null}]}
                """);
        }
        return AiDraftJson.Parse("""
            {"kind":"food","note":"USDA data for a 10 oz boneless rib eye, grilled, lean and fat. A larger cut scales up from here.","name":"Rib eye steak","serving":"1 steak (10 oz, cooked)","kcal":830,"protein_g":68,"carbs_g":0,"fat_g":61,
             "labels":["Dinner","High protein"],"recipe_servings":null,"ingredients":[],"source_url":null}
            """);
    }
}
