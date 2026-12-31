using CommonUnderstanding.Models.CommunityAction;
using CommonUnderstanding.Services;

namespace CommonUnderstanding.Tests.Services;

public class TransitionAdviserTests
{
    private static readonly TransitionJob Job = new("Inventory coordinator", "Example", "Toronto", false,
        DateTimeOffset.UnixEpoch, null, "Example", new Uri("https://example.org/listing"), null);
    private static readonly EconomyCatalog.ProfessionModel Role = new("Logistics coordinator", "Distribution", "Scheduling", 1, "Essential");

    [Fact]
    public void AdviceUsesOnlySuppliedListingsAndCatalogRoles()
    {
        var advice = TransitionAdviser.Parse("""
            {"profileSummary":"Needs paid work and has inventory experience.","nextStep":"Check the job requirements.",
             "jobs":[{"id":1,"why":"Inventory experience is relevant.","check":"Confirm working hours."}],
             "economy":[{"id":1,"why":"Help coordinate food distribution.","firstStep":"Map the inventory handoffs."}]}
            """, [Job], [Role], []);

        Assert.Same(Job, Assert.Single(Assert.IsType<TransitionAdvice>(advice).Jobs).Job);
        Assert.Same(Role, Assert.Single(advice!.Economy).Role);
    }

    [Theory]
    [InlineData("[{\"id\":2,\"why\":\"Relevant\",\"check\":\"Hours\"}]")]
    [InlineData("[{\"id\":1,\"why\":\"Relevant\",\"check\":\"Hours\"},{\"id\":1,\"why\":\"Again\",\"check\":\"Hours\"}]")]
    [InlineData("[null]")]
    public void AdviceRejectsUnknownDuplicateOrMissingCandidates(string jobs)
    {
        var json = $$"""{"profileSummary":"Profile","nextStep":"Next","jobs":{{jobs}},"economy":[]}""";
        Assert.Null(TransitionAdviser.Parse(json, [Job], [Role], []));
    }

    [Fact]
    public void AdviceRejectsTruncatedJsonWithoutReturningPartialLeads()
    {
        Assert.Null(TransitionAdviser.Parse("""
            {"profileSummary":"Profile","nextStep":"Next","jobs":[{"id":1,"why":"Relevant","check":"Hours"}],"economy":[
            """, [Job], [Role], []));
    }
}
