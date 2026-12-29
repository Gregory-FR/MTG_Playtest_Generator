using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Playtest.Services.Scryfall;
using Playtest.Services.Tests.Http;
using Playtest.Services.Http;

namespace Playtest.Services.Tests.Scryfall;

/// <summary>Made-up answers in the shape Scryfall documents.</summary>
internal static class FakeScryfall
{
    public static HttpResponseMessage Json(object body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json") };

    public static JsonObject Card(string name) => new()
    {
        ["name"] = name, ["layout"] = "normal", ["mana_cost"] = "{G}", ["type_line"] = "Test", ["oracle_text"] = "Made up.",
        ["colors"] = new JsonArray("G"),
    };

    public static ScryfallApi Api(FakeWeb web, TimeProvider? time = null) => new(new AllowedHttp([ScryfallApi.Host], web), time ?? new FastClock());

    /// <summary>Answers a lookup with every card it asks for, except the ones named as missing.</summary>
    public static HttpResponseMessage Collection(HttpRequestMessage request, params string[] missing)
    {
        var names = NamesIn(request);
        return Json(new
        {
            data = names.Except(missing).Select(Card),
            not_found = names.Intersect(missing).Select(n => new { name = n }),
        });
    }

    public static string[] NamesIn(HttpRequestMessage request)
    {
        var body = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult(); // already in memory
        return [.. JsonNode.Parse(body)!["identifiers"]!.AsArray().Select(i => (string)i!["name"]!)];
    }
}

/// <summary>A clock on which every wait is over at once, but still counts.</summary>
internal sealed class FastClock : TimeProvider
{
    private long _ticks = 1;

    public List<TimeSpan> Waits { get; } = [];

    public void Advance(TimeSpan by) => _ticks += by.Ticks;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;
    public override long GetTimestamp() => _ticks;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        Waits.Add(dueTime);
        Advance(dueTime);
        ThreadPool.QueueUserWorkItem(_ => callback(state));
        return new Timer();
    }

    private sealed class Timer : ITimer
    {
        public bool Change(TimeSpan dueTime, TimeSpan period) => true;
        public void Dispose() { }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
