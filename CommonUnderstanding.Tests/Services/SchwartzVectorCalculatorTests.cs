using CommonUnderstanding.Services.Social;

namespace CommonUnderstanding.Tests.Services;

public sealed class SchwartzVectorCalculatorTests
{
    [Fact]
    public void Compute_UsesPresencePerArgumentAndReturnsTenDimensions()
    {
        var vector = SchwartzVectorCalculator.Compute(
        [
            ["SelfDirection", "SelfDirection", "Power"],
            ["Power"],
            Array.Empty<string>()
        ]);

        Assert.Equal(10, vector.Length);
        Assert.Equal(1d / 3d, vector[0], precision: 6);
        Assert.Equal(2d / 3d, vector[4], precision: 6);
        Assert.All(vector.Skip(1).Take(3).Concat(vector.Skip(5)), value => Assert.Equal(0, value));
    }

    [Fact]
    public void Compute_EmptyInputReturnsZeroVector()
    {
        var vector = SchwartzVectorCalculator.Compute(Array.Empty<string[]>());

        Assert.Equal(10, vector.Length);
        Assert.All(vector, value => Assert.Equal(0, value));
    }
}
