namespace CommonUnderstanding.Models.CommunityAction;

public enum RideOutcome { Fulfilled, Cancelled }

public sealed record SimulatedWorkBlock(string Service, int RequestedHours, int ReservedHours,
    decimal HourlyQuote, decimal HourlyPay, decimal HourlyCost)
{
    public int UnmetHours => RequestedHours - ReservedHours;
    public decimal Revenue => ReservedHours * HourlyQuote;
    public decimal Pay => ReservedHours * HourlyPay;
    public decimal Cost => ReservedHours * HourlyCost;
    public decimal Contribution => Revenue - Pay - Cost;
}

public sealed record PaidWorkSimulation(
    int RideHours, IReadOnlyList<SimulatedWorkBlock> OtherWork,
    decimal RideRevenue, decimal WorkerPay, decimal OperatingCosts, decimal Reserves, bool TrainingRequested)
{
    public const int RosterHours = 8;
    public const int DeliveryTrainingHours = 2;
    public const decimal DeliveryTrainingRate = 25m;
    public const decimal RideQuote = 240m;
    public int FreeHours => RosterHours - RideHours - OtherWork.Sum(block => block.ReservedHours);
    public int UnmetHours => OtherWork.Sum(block => block.UnmetHours);
    public decimal TotalWorkerPay => WorkerPay + OtherWork.Sum(block => block.Pay);
    public decimal RideClose => RideRevenue - WorkerPay - OperatingCosts - Reserves;
    public decimal Close => RideClose + OtherWork.Sum(block => block.Contribution);
    public decimal Available => Math.Max(0, Close);
    public decimal TrainingCost => DeliveryTrainingHours * DeliveryTrainingRate;
    public bool CanFundTraining => Available >= TrainingCost;
    public decimal TrainingAllocation => TrainingRequested && CanFundTraining ? TrainingCost : 0m;
    public decimal UnallocatedSurplus => Available - TrainingAllocation;

    public static PaidWorkSimulation Run(int requestedDeliveryHours, RideOutcome outcome, bool trainingRequested = false,
        int cleaningHours = 0, int reuseHours = 0, bool fuelShock = false)
    {
        const int rideHours = 4;
        var remaining = RosterHours - rideHours;
        SimulatedWorkBlock Book(string name, int hours, decimal quote, decimal pay, decimal cost)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(hours);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(hours, RosterHours);
            var reserved = hours <= remaining ? hours : 0;
            remaining -= reserved;
            return new(name, hours, reserved, quote, pay, cost);
        }

        SimulatedWorkBlock[] portfolio =
        [
            Book("Merchant delivery", requestedDeliveryHours, 45m, 30m, fuelShock ? 20m : 10m),
            Book("Commercial cleaning", cleaningHours, 38m, 27m, 5m),
            Book("Reuse intake", reuseHours, 36m, 26m, 6m)
        ];
        return outcome switch
        {
            RideOutcome.Fulfilled => new(rideHours, portfolio, RideQuote, 120m, fuelShock ? 105m : 45m, 20m, trainingRequested),
            RideOutcome.Cancelled => new(rideHours, portfolio, 0m, 120m, 10m, 20m, trainingRequested),
            _ => throw new ArgumentOutOfRangeException(nameof(outcome))
        };
    }
}
