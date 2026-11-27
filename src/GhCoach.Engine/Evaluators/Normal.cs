namespace GhCoach.Engine.Evaluators;

/// <summary>The standard normal distribution. .NET has no <c>erf</c>, so the CDF uses a rational approximation of <c>erfc</c> (error below 1.2e-7).</summary>
public static class Normal
{
    /// <summary>The chance that a standard normal variable is at most <paramref name="x"/>.</summary>
    public static double Cdf(double x) => 0.5 * Erfc(-x / Math.Sqrt(2));

    // Numerical Recipes, erfcc: a Chebyshev fit of erfc(z) = t · exp(−z² + P(t)) with t = 1 / (1 + z/2).
    private static double Erfc(double x)
    {
        var z = Math.Abs(x);
        var t = 1 / (1 + 0.5 * z);
        var polynomial = -1.26551223 + t * (1.00002368 + t * (0.37409196 + t * (0.09678418 + t * (-0.18628806 + t * (0.27886807 + t * (-1.13520398 + t * (1.48851587 + t * (-0.82215223 + t * 0.17087277))))))));
        var result = t * Math.Exp(-z * z + polynomial);
        return x >= 0 ? result : 2 - result;
    }
}
