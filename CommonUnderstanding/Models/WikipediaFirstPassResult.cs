using System.Text.Json;

namespace CommonUnderstanding.Models;

public sealed record WikipediaFirstPassResult(string Status, IReadOnlyList<WikipediaClaimLead> Claims)
{
    public string ToStorage() => JsonSerializer.Serialize(this);

    public static WikipediaFirstPassResult? FromStorage(string? value) => value is null
        ? null
        : JsonSerializer.Deserialize<WikipediaFirstPassResult>(value);

    public string Summary => Status switch
    {
        "no-public-claims" => "No public empirical claims identified for lookup.",
        "unavailable" => "The Wikipedia first pass was unavailable. No claims were verified.",
        _ => "Wikipedia is a starting point. The cited sources have not been independently checked."
    };
}

public sealed record WikipediaClaimLead(string Statement, string Status, WikipediaArticleLead? Article = null)
{
    public string? Comparison { get; init; }

    public string Summary => Status switch
    {
        "citation-leads" => "Potentially relevant references found; not verified.",
        "background-only" => "Wikipedia background only; no matching linked citation found.",
        "no-match" => "No relevant Wikipedia passage found; not a verdict on the claim.",
        _ => "Wikipedia lookup unavailable; not a verdict on the claim."
    };

    public string? ComparisonSummary => Comparison switch
    {
        "consistent" => "The Wikipedia passage is preliminarily consistent with the claim.",
        "qualifies" => "The Wikipedia passage appears to qualify the claim.",
        "inconsistent" => "The Wikipedia passage appears inconsistent with the claim.",
        "unclear" => "The Wikipedia passage does not establish whether the claim holds.",
        _ => null
    };
}

public sealed record WikipediaArticleLead(string Title, long RevisionId, IReadOnlyList<string> References)
{
    public string Url => $"https://en.wikipedia.org/w/index.php?oldid={RevisionId}";
    public string ReferenceUrl(string reference) => $"{Url}#{Uri.EscapeDataString(reference)}";
}
