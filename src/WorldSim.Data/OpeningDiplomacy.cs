using System.Text.Json;

namespace WorldSim.Data;

internal sealed class OpeningDiplomacy
{
    public sealed record Post(string From, string To, int Level);
    public sealed record Anchor(string From, string To, double TowardPartner, double FromPartner);
    public sealed record Catalog(Post[] Posts, Anchor[] Anchors);

    private readonly Dictionary<(string From, string To), int> _posts;
    private readonly Dictionary<(string From, string To), double> _anchors;

    private OpeningDiplomacy(Catalog catalog)
    {
        _posts = catalog.Posts.ToDictionary(item => (item.From, item.To), item => item.Level);
        _anchors = catalog.Anchors.SelectMany(item => new[]
        {
            (item.From, item.To, Score: item.TowardPartner), (From: item.To, To: item.From, Score: item.FromPartner)
        }).ToDictionary(item => (item.From, item.To), item => item.Score);
    }

    public int PostLevel(string from, string to) => _posts.GetValueOrDefault((from, to));

    public double? Score(string from, string to) => _anchors.TryGetValue((from, to), out var score) ? score : null;

    public static OpeningDiplomacy Load(string? file, string scenarioPath)
    {
        if (file is null) return new(new([], []));
        if (file != Path.GetFileName(file) || string.IsNullOrWhiteSpace(file)) throw new InvalidDataException("Invalid opening diplomacy catalog filename.");
        var path = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(scenarioPath))!, "..", "catalogs", file);
        using var stream = File.OpenRead(path);
        var catalog = JsonSerializer.Deserialize<Catalog>(stream, ScenarioLoader.JsonOptions);
        if (catalog is not { Posts: not null, Anchors: not null } ||
            catalog.Posts.Any(item => !ValidPair(item.From, item.To) || item.Level is < 1 or > 4) ||
            catalog.Anchors.Any(item => !ValidPair(item.From, item.To) || !InRange(item.TowardPartner) || !InRange(item.FromPartner)))
            throw new InvalidDataException("Invalid opening diplomacy data.");
        return new(catalog);

        static bool ValidPair(string from, string to) => !string.IsNullOrWhiteSpace(from) && !string.IsNullOrWhiteSpace(to) && from != to;
        static bool InRange(double value) => double.IsFinite(value) && value is >= -100 and <= 100;
    }
}
