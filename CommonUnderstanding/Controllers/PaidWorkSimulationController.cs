using CommonUnderstanding.Models.CommunityAction;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CommonUnderstanding.Controllers;

[Authorize]
[AutoValidateAntiforgeryToken]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("community-action/paid-work-demo")]
public sealed class PaidWorkSimulationController : Controller
{
    [HttpGet]
    public IActionResult Index() => View(new DemoInput());

    [HttpPost]
    public IActionResult Index(DemoInput input)
    {
        if (!ModelState.IsValid)
            return View(input);

        input.Result = PaidWorkSimulation.Run(input.DeliveryHours, input.Outcome, input.FundTraining,
            input.CleaningHours, input.ReuseHours, input.FuelShock);
        if (input.FundTraining && !input.Result.CanFundTraining)
            ModelState.AddModelError(nameof(input.FundTraining), "The simulated close cannot fund this training block.");
        return View(input);
    }

    public sealed class DemoInput
    {
        [System.ComponentModel.DataAnnotations.Range(0, PaidWorkSimulation.RosterHours)]
        public int DeliveryHours { get; set; } = 4;

        [System.ComponentModel.DataAnnotations.Range(0, PaidWorkSimulation.RosterHours)]
        public int CleaningHours { get; set; }

        [System.ComponentModel.DataAnnotations.Range(0, PaidWorkSimulation.RosterHours)]
        public int ReuseHours { get; set; }

        public bool FuelShock { get; set; }

        [System.ComponentModel.DataAnnotations.EnumDataType(typeof(RideOutcome))]
        public RideOutcome Outcome { get; set; }

        public bool FundTraining { get; set; }
        public PaidWorkSimulation? Result { get; internal set; }
    }
}
