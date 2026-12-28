namespace CommonUnderstanding.Services.Social;

public static class SchwartzVectorCalculator
{
    public static readonly string[] Dimensions =
    [
        "SelfDirection", "Stimulation", "Hedonism", "Achievement", "Power",
        "Security", "Conformity", "Tradition", "Benevolence", "Universalism"
    ];

    public static double[] Compute(IEnumerable<IEnumerable<string>?> argumentValues)
    {
        ArgumentNullException.ThrowIfNull(argumentValues);

        var valuesByArgument = argumentValues
            .Select(values => new HashSet<string>(values ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase))
            .ToArray();
        var vector = new double[Dimensions.Length];

        if (valuesByArgument.Length == 0)
            return vector;

        for (var index = 0; index < Dimensions.Length; index++)
        {
            var count = valuesByArgument.Count(values => values.Contains(Dimensions[index]));
            vector[index] = (double)count / valuesByArgument.Length;
        }

        return vector;
    }
}
