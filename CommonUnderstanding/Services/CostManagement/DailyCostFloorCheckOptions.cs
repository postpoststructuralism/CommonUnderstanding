namespace CommonUnderstanding.Services.CostManagement;

public sealed class DailyCostFloorCheckOptions
{
    public string SubscriptionId { get; set; } = string.Empty;
    public string ResourceGroupName { get; set; } = string.Empty;
    public string? AdditionalResourceGroupName { get; set; }
    public decimal FloorUsd { get; set; } = 1.05m;
    public string BillingCurrency { get; set; } = "CAD";
    public decimal UsdToBillingCurrency { get; set; } = 1.431493m;
    public int RunHourUtc { get; set; } = 12;
}
