using System.ComponentModel.DataAnnotations;

namespace CommonUnderstanding.Models.CommunityAction;

public sealed class ActionRequest
{
    public int Id { get; set; }
    [MaxLength(128)] public string OwnerId { get; set; } = "";
    [MaxLength(120)] public string Title { get; set; } = "";
    [MaxLength(2000)] public string Description { get; set; } = "";
    [MaxLength(120)] public string? Location { get; set; }
    [MaxLength(128)] public string? AcceptedAccountId { get; set; }
    public bool Closed { get; set; }
    public bool IsOffer { get; set; }
    public bool HelpDelivered { get; set; }
    [ConcurrencyCheck] public int Revision { get; set; }
    public List<ActionResponse> Responses { get; set; } = [];
    public string Status => HelpDelivered ? "Help delivered" : Closed ? "Closed" : AcceptedAccountId is null ? "Open" : "Accepted";
}

public sealed class ActionResponse
{
    public int RequestId { get; set; }
    [MaxLength(128)] public string AccountId { get; set; } = "";
    [MaxLength(120)] public string DisplayName { get; set; } = "";
}

public sealed class ActionRequestInput
{
    [Required, StringLength(120)] public string Title { get; set; } = "";
    [Required, StringLength(2000)] public string Description { get; set; } = "";
    [StringLength(120)] public string? Location { get; set; }
}
