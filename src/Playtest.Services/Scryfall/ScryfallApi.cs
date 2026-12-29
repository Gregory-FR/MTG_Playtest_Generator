using System.Net;
using System.Text.Json;
using Playtest.Core.Cards;
using Playtest.Services.Http;

namespace Playtest.Services.Scryfall;

/// <summary>
/// Every question the app asks Scryfall goes through here, one at a time and at the pace Scryfall
/// allows. When told to slow down, it asks nothing more until the wait is over.
/// </summary>
public sealed class ScryfallApi(AllowedHttp http, TimeProvider? time = null)
{
    public const string Host = "api.scryfall.com";

    private static readonly Uri Site = new($"https://{Host}");
    private const long MaxAnswerBytes = 30 * 1024 * 1024;
    private static readonly TimeSpan Gap = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan Lockout = TimeSpan.FromSeconds(30);

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly SemaphoreSlim _oneAtATime = new(1, 1);
    private long? _lastAsked;
    private long _lockedAt;
    private TimeSpan _lockedFor;

    /// <param name="address">Such as cards/search?q=forest, or a whole address.</param>
    /// <inheritdoc cref="AskAsync"/>
    public Task<T?> GetAsync<T>(string address, Func<JsonElement, T?> read, CancellationToken cancel) where T : class =>
        AskAsync(new HttpRequestMessage(HttpMethod.Get, AddressOf(address)), read, cancel);

    /// <summary>Asks one question. Returns null if Scryfall says there is no match.</summary>
    /// <exception cref="OutsideServiceException">Scryfall can't be reached, asked the app to wait, or sent something that can't be read.</exception>
    public async Task<T?> AskAsync<T>(HttpRequestMessage request, Func<JsonElement, T?> read, CancellationToken cancel) where T : class
    {
        if (await SendAsync(request, cancel) is not { } body) return null;
        try
        {
            using var answer = JsonDocument.Parse(body);
            return read(answer.RootElement);
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new OutsideServiceException("Scryfall sent an answer the app couldn't read. Try again later.", e);
        }
    }

    public static Uri AddressOf(string address) => new(Site, address);

    private async Task<byte[]?> SendAsync(HttpRequestMessage request, CancellationToken cancel)
    {
        await _oneAtATime.WaitAsync(cancel);
        try
        {
            if (_lockedFor > TimeSpan.Zero && _lockedFor - _time.GetElapsedTime(_lockedAt) is { Ticks: > 0 } left)
                throw SlowDown(left);
            if (_lastAsked is { } last && Gap - _time.GetElapsedTime(last) is { Ticks: > 0 } wait)
                await Task.Delay(wait, _time, cancel);

            try
            {
                using var response = await http.SendAsync(request, cancel);
                return await ReadAsync(response, cancel);
            }
            finally
            {
                _lastAsked = _time.GetTimestamp();
            }
        }
        finally
        {
            _oneAtATime.Release();
        }
    }

    private async Task<byte[]?> ReadAsync(HttpResponseMessage response, CancellationToken cancel)
    {
        switch (response.StatusCode)
        {
            case HttpStatusCode.NotFound:
                return null;
            case HttpStatusCode.TooManyRequests:
                var asked = response.Headers.RetryAfter?.Delta ?? TimeSpan.Zero;
                (_lockedAt, _lockedFor) = (_time.GetTimestamp(), asked > Lockout ? asked : Lockout);
                throw SlowDown(_lockedFor);
        }
        return await WebBody.ReadAsync(response, "Scryfall", MaxAnswerBytes, cancel)
            ?? throw new OutsideServiceException("Scryfall sent an answer that was far too long, so it was ignored.");
    }

    private static OutsideServiceException SlowDown(TimeSpan wait) =>
        new($"Scryfall asked the app to slow down. Wait {Math.Ceiling(wait.TotalSeconds):0} seconds, then try again.");
}
