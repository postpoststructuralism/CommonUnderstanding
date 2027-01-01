using CommonUnderstanding.Controllers;
using CommonUnderstanding.Models.CommunityAction;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace CommonUnderstanding.Tests.Controllers;

public sealed class PaidWorkSimulationTests
{
    [Theory]
    [InlineData(4, 4, 0, 0)]
    [InlineData(5, 0, 5, 4)]
    public void DeliveryCannotReserveHoursAlreadyHeldByRides(int requested, int reserved, int unmet, int free)
    {
        var result = PaidWorkSimulation.Run(requested, RideOutcome.Fulfilled);

        Assert.Equal(reserved, result.OtherWork[0].ReservedHours);
        Assert.Equal(unmet, result.OtherWork[0].UnmetHours);
        Assert.Equal(free, result.FreeHours);
    }

    [Theory]
    [InlineData(RideOutcome.Fulfilled, 55, true)]
    [InlineData(RideOutcome.Cancelled, 0, false)]
    public void SettlementProtectsPayAndRejectsUnfundedTraining(RideOutcome outcome, int available, bool accepted)
    {
        var controller = new PaidWorkSimulationController();
        var input = new PaidWorkSimulationController.DemoInput { Outcome = outcome, FundTraining = true, DeliveryHours = 0 };

        Assert.IsType<ViewResult>(controller.Index(input));

        var result = Assert.IsType<PaidWorkSimulation>(input.Result);
        Assert.Equal(120m, result.WorkerPay);
        Assert.Equal((decimal)available, result.Available);
        Assert.Equal(accepted, controller.ModelState.IsValid);
        Assert.Equal(accepted ? 50m : 0m, result.TrainingAllocation);
        Assert.Equal(accepted ? 5m : 0m, result.UnallocatedSurplus);
        if (accepted)
            Assert.Equal(240m, result.RideRevenue);
        else
            Assert.Equal(0m, result.RideRevenue);
    }

    [Theory]
    [InlineData(false, 75, 50)]
    [InlineData(true, -5, 0)]
    public void FuelShockPreservesBookingsAndPayButCanRemoveReinvestment(bool shock, int close, int training)
    {
        var result = PaidWorkSimulation.Run(2, RideOutcome.Fulfilled, true, 1, 1, shock);

        Assert.Equal(new[] { 2, 1, 1 }, result.OtherWork.Select(block => block.ReservedHours));
        Assert.Equal(233m, result.TotalWorkerPay);
        Assert.Equal((decimal)close, result.Close);
        Assert.Equal((decimal)training, result.TrainingAllocation);
    }

    [Fact]
    public void AnOversizedBlockLeavesCapacityForLaterRequests()
    {
        var result = PaidWorkSimulation.Run(3, RideOutcome.Fulfilled, cleaningHours: 2, reuseHours: 1);

        Assert.Equal(new[] { 3, 0, 1 }, result.OtherWork.Select(block => block.ReservedHours));
        Assert.Equal(2, result.UnmetHours);
        Assert.Equal(0, result.FreeHours);
    }
}
