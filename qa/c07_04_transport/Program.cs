using System.Text.Json;
using Crecisol.Api.Security;
using static Crecisol.Api.Security.C07SecurityTransport;

if (args.Length != 1) throw new ArgumentException("Corpus path required");
using var corpus = JsonDocument.Parse(File.ReadAllBytes(args[0]));
int vectors = 0, positive = 0, checks = 0, envelopeChecks = 0, envelopeAllowed = 0;
var names = new HashSet<string>(StringComparer.Ordinal);
void Need(bool ok, string label)
{
    if (!ok) throw new InvalidOperationException("C07-04 FAIL: " + label);
    checks++;
}
bool Matches(C07IncidentWireIntent? actual, JsonElement expected)
{
    if (expected.ValueKind == JsonValueKind.Null) return actual is null;
    return actual is not null &&
        actual.IncidentId == expected.GetProperty("incidentId").GetGuid() &&
        actual.ExpectedVersion == expected.GetProperty("expectedVersion").GetInt64() &&
        actual.RequestId == expected.GetProperty("requestId").GetGuid() &&
        actual.Target == expected.GetProperty("target").GetInt32() &&
        actual.EvidenceSha256 == expected.GetProperty("evidenceSha256").GetString();
}
foreach (var row in corpus.RootElement.EnumerateArray())
{
    var name = row.GetProperty("name").GetString()!;
    Need(names.Add(name), "unique vector name");
    var bytes = Convert.FromBase64String(row.GetProperty("body").GetString()!);
    var expected = row.GetProperty("expected");
    vectors++;
    Need(Matches(Parse(bytes), expected), name + " direct parse");
    using var stream = new MemoryStream(bytes);
    Need(Matches(await ReadAsync(stream, bytes.Length, CancellationToken.None), expected), name + " exact stream");
    if (expected.ValueKind == JsonValueKind.Null)
    {
        if (bytes.Length is < 2 or > MaxBodyBytes)
            Need(stream.Position == 0, name + " length rejected before read");
        continue;
    }
    positive++;
    using var fragmented = new FragmentedStream(bytes);
    Need(Matches(await ReadAsync(fragmented, bytes.Length, CancellationToken.None), expected), name + " fragmented stream");
    using var shortDeclaration = new MemoryStream(bytes);
    Need(await ReadAsync(shortDeclaration, bytes.Length - 1, CancellationToken.None) is null, name + " extra byte");
    using var longDeclaration = new MemoryStream(bytes);
    Need(await ReadAsync(longDeclaration, bytes.Length + 1, CancellationToken.None) is null, name + " premature EOF");
    using var cancelled = new CancellationTokenSource();
    using var interrupted = new FragmentedStream(bytes, cancelled);
    Need(await ReadAsync(interrupted, bytes.Length, cancelled.Token) is null, name + " interrupted stream");
    Need(cancelled.IsCancellationRequested && interrupted.Position > 0 && interrupted.Position < bytes.Length, name + " actual mid-read cancellation");
}
Need(vectors == 687 && positive == 142, "exact independently generated corpus");

const string origin = "https://tenant-a.example.test";
string[][] origins = [[], [origin], ["https://tenant-b.example.test"], [origin, origin], [origin + ":443"], [origin + "/"], [origin + ".evil.example.test"]];
// Truth table based on permitted flag sets, independent of the implementation's
// branch order: only 0,2,8,10 are non-browser/no-cookie, and 7 is browser+CSRF+cookie.
int[] noAmbientCookie = [0, 2, 8, 10];
for (int mask = 0; mask < 256; mask++)
for (int source = 0; source < origins.Length; source++)
{
    bool Bit(int n) => (mask & (1 << n)) != 0;
    bool expected = (source is 0 or 1 && noAmbientCookie.Contains(mask)) || (source == 1 && mask == 7);
    bool actual = AcceptEnvelope("POST", "application/json", 500,
        Bit(4), Bit(5), Bit(6), Bit(7), origins[source], origin, Bit(0), Bit(1), Bit(2), Bit(3));
    Need(actual == expected, "envelope flags " + mask + " origin set " + source);
    envelopeChecks++;
    if (actual) envelopeAllowed++;
}
Need(envelopeChecks == 1792 && envelopeAllowed == 9, "exact transport flag matrix");
foreach (long? length in new long?[] { null, -1, 0, 1, 2, MaxBodyBytes-1, MaxBodyBytes, MaxBodyBytes+1, long.MaxValue })
    Need(AcceptEnvelope("POST", "application/json", length, false, false, false, false, [origin], origin, true, true, true, false) == (length is >= 2 and <= MaxBodyBytes), "body length boundary");
foreach (string? method in new string?[] { null, "GET", "post", "POST", "OPTIONS", "DELETE" })
    Need(AcceptEnvelope(method, "application/json", 500, false, false, false, false, [origin], origin, true, true, true, false) == (method == "POST"), "method boundary");
foreach (string? type in new string?[] { null, "application/json", "Application/JSON", "application/json; charset=utf-8", "text/plain", "application/json " })
    Need(AcceptEnvelope("POST", type, 500, false, false, false, false, [origin], origin, true, true, true, false) == (type is "application/json" or "Application/JSON"), "media type boundary");
foreach (string bad in new[] { "http://tenant-a.example.test", origin + ".", origin + ":443", origin + "/", origin + "?x=1", origin + "#x", "https://user@tenant-a.example.test", "https://127.0.0.1", "https://*.example.test", "HTTPS://tenant-a.example.test" })
    Need(!AcceptEnvelope("POST", "application/json", 500, false, false, false, false, [bad], bad, true, true, true, false), "noncanonical verified origin");
Console.WriteLine($"PASS C07-04 transport: {vectors} corpus vectors, {positive} positive, {envelopeChecks} flag cells, {checks} real .NET assertions; isolated contract, no live route or authorization.");

sealed class FragmentedStream(byte[] bytes, CancellationTokenSource? interrupt = null) : MemoryStream(bytes)
{
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (Position > 0) interrupt?.Cancel();
        return base.ReadAsync(buffer[..Math.Min(7, buffer.Length)], cancellationToken);
    }
}
