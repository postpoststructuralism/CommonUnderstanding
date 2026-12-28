namespace CommonUnderstanding.Services.Social;

public sealed record SchwartzClassifierRequest(IReadOnlyList<string[]> ArgumentValues);

public sealed record SchwartzClassifierResponse(double[] Vector);
