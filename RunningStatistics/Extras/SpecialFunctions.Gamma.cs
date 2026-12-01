// <copyright file="SpecialFunctions.Gamma.cs" company="Math.NET">
// Math.NET Numerics, part of the Math.NET Project
// http://numerics.mathdotnet.com
// http://github.com/mathnet/mathnet-numerics
//
// Copyright (c) 2009-2010 Math.NET
//
// Permission is hereby granted, free of charge, to any person
// obtaining a copy of this software and associated documentation
// files (the "Software"), to deal in the Software without
// restriction, including without limitation the rights to use,
// copy, modify, merge, publish, distribute, sublicense, and/or sell
// copies of the Software, and to permit persons to whom the
// Software is furnished to do so, subject to the following
// conditions:
//
// The above copyright notice and this permission notice shall be
// included in all copies or substantial portions of the Software.
//
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND,
// EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES
// OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND
// NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT
// HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY,
// WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING
// FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR
// OTHER DEALINGS IN THE SOFTWARE.
// </copyright>

using System;

namespace RunningStatistics;

internal static partial class SpecialFunctions
{
    /// <summary>
    /// The order of the <see cref="GammaLn"/> approximation.
    /// </summary>
    private const int GammaN = 10;

    /// <summary>
    /// Auxiliary variable that the <see cref="GammaLn"/> function uses in its evaluation.
    /// </summary>
    private const double GammaR = 10.900511;

    /// <summary>
    /// Polynomial coefficients for the <see cref="GammaLn"/> approximation.
    /// </summary>
    private static readonly double[] GammaDk =
    [
        2.48574089138753565546e-5,
        1.05142378581721974210,
        -3.45687097222016235469,
        4.51227709466894823700,
        -2.98285225323576655721,
        1.05639711577126713077,
        -1.95428773191645869583e-1,
        1.70970543404441224307e-2,
        -5.71926117404305781283e-4,
        4.63399473359905636708e-6,
        -2.71994908488607703910e-9
    ];

    /// <summary>
    /// Computes the logarithm of the Gamma function.
    /// </summary>
    /// <param name="z">The argument of the gamma function.</param>
    /// <returns>The logarithm of the gamma function.</returns>
    /// <remarks>
    /// <para>This implementation of the computation of the gamma and logarithm of the gamma function follows the derivation in
    ///     "An Analysis Of The Lanczos Gamma Approximation", Glendon Ralph Pugh, 2004.
    /// We use the implementation listed on p. 116 which achieves an accuracy of 16 floating point digits. Although 16 digit accuracy
    /// should be sufficient for double values, and more accuracy is possible (see p. 126 in Pugh).</para>
    /// <para>Our unit tests suggest that the accuracy of the Gamma function is correct up to 14 floating point digits.</para>
    /// </remarks>
    public static double GammaLn(double z)
    {
        if (z < 0.5)
        {
            var s = GammaDk[0];
            for (var i = 1; i <= GammaN; i++)
            {
                s += GammaDk[i] / (i - z);
            }

            return Constants.LnPi
                   - Math.Log(Math.Sin(Math.PI * z))
                   - Math.Log(s)
                   - Constants.LogTwoSqrtEOverPi
                   - (0.5 - z) * Math.Log((0.5 - z + GammaR) / Math.E);
        }
        else
        {
            var s = GammaDk[0];
            for (var i = 1; i <= GammaN; i++)
            {
                s += GammaDk[i] / (z + i - 1.0);
            }

            return Math.Log(s)
                   + Constants.LogTwoSqrtEOverPi
                   + (z - 0.5) * Math.Log((z - 0.5 + GammaR) / Math.E);
        }
    }

    /// <summary>
    /// Computes the Gamma function at the point, the Lanczos form of <see cref="GammaLn"/>
    /// exponentiated.
    /// </summary>
    /// <param name="z">Where to evaluate.</param>
    /// <returns>The Gamma value at the point.</returns>
    public static double Gamma(double z)
    {
        if (z < 0.5)
        {
            var s = GammaDk[0];
            for (var i = 1; i <= GammaN; i++)
            {
                s += GammaDk[i] / (i - z);
            }

            return Math.PI / (Math.Sin(Math.PI * z)
                              * s
                              * Constants.TwoSqrtEOverPi
                              * Math.Pow((0.5 - z + GammaR) / Math.E, 0.5 - z));
        }
        else
        {
            var s = GammaDk[0];
            for (var i = 1; i <= GammaN; i++)
            {
                s += GammaDk[i] / (z + i - 1.0);
            }

            return s * Constants.TwoSqrtEOverPi * Math.Pow((z - 0.5 + GammaR) / Math.E, z - 0.5);
        }
    }

    // <contribution>
    //    Numerical Recipes in C, Section 6.2, gammp/gser/gcf (continued fraction and
    //    series for the regularized incomplete gamma)
    //    "The Digamma Function" (Wikipedia): the Bernoulli asymptotic expansion,
    //    also used by Boost's digamma.
    // </contribution>

    /// <summary>
    /// The shift point of the <see cref="Digamma"/> and <see cref="Trigamma"/> expansions:
    /// below it the recurrence carries the argument up, and the asymptotic series applies
    /// above it with an error below one ulp of the result.
    /// </summary>
    private const double PsiShift = 10.0;

    /// <summary>
    /// Bernoulli numbers B(2k) for k = 1..8, used by the <see cref="Trigamma"/>
    /// series.
    /// </summary>
    private static readonly double[] TrigammaBk =
    [
        1.0 / 6.0,
        -1.0 / 30.0,
        1.0 / 42.0,
        -1.0 / 30.0,
        5.0 / 66.0,
        -691.0 / 2730.0,
        1.0 / 6.0,
        -7.0 / 6.0
    ];

    /// <summary>
    /// The coefficients B(2k)/(2k) for k = 1..8, used by the <see cref="Digamma"/>
    /// series: psi(x) ~ log(x) - 1/(2x) - sum(B(2k)/(2k x^(2k))).
    /// </summary>
    private static readonly double[] DigammaCk =
    [
        1.0 / 12.0,
        -1.0 / 120.0,
        1.0 / 252.0,
        -1.0 / 240.0,
        1.0 / 132.0,
        -691.0 / 32760.0,
        1.0 / 84.0,
        -7.0 / 96.0
    ];

    /// <summary>
    /// A stand-in for a vanished continued-fraction denominator, the Numerical Recipes
    /// guard for the modified Lentz method.
    /// </summary>
    private const double TinyDenominator = 1e-300;

    /// <summary>
    /// Computes the digamma function: the derivative of the logarithm of the Gamma
    /// function.
    /// </summary>
    /// <param name="x">Where to evaluate.</param>
    /// <returns>The digamma value at the point.</returns>
    /// <remarks>
    ///     <list type="bullet">
    ///         <item>Positive points: the recurrence psi(x) = psi(x + 1) - 1/x carries x up
    ///         to <see cref="PsiShift"/>, where the asymptotic series
    ///         psi(x) ~ log(x) - 1/(2x) - sum(B(2k)/(2k x^(2k))) is accurate to a couple of
    ///         ulps of the result.</item>
    ///         <item>Negative non-integer points: reflection
    ///         psi(x) = psi(1 - x) - pi/tan(pi x).</item>
    ///         <item>Returns NaN at zero and at negative integers: the poles.</item>
    ///     </list>
    /// </remarks>
    public static double Digamma(double x)
    {
        if (double.IsNaN(x) || x == 0.0 || (x < 0.0 && x == Math.Floor(x)))
        {
            return double.NaN;
        }

        if (x < 0.0)
        {
            return Digamma(1.0 - x) - Math.PI / Math.Tan(Math.PI * x);
        }

        var correction = 0.0;
        while (x < PsiShift)
        {
            correction -= 1.0 / x;
            x += 1.0;
        }

        var y = 1.0 / (x * x);
        return Math.Log(x) - 0.5 / x - y * Polynomial.Evaluate(y, DigammaCk) + correction;
    }

    /// <summary>
    /// Computes the trigamma function: the second derivative of the logarithm of the Gamma
    /// function.
    /// </summary>
    /// <param name="x">Where to evaluate.</param>
    /// <returns>The trigamma value at the point.</returns>
    /// <remarks>
    ///     <list type="bullet">
    ///         <item>Positive points: the recurrence psi1(x) = psi1(x + 1) + 1/x^2 carries x
    ///         up to <see cref="PsiShift"/>, where the asymptotic series
    ///         psi1(x) ~ 1/x + 1/(2x^2) + sum(B(2k)/x^(2k+1)) applies.</item>
    ///         <item>Negative non-integer points: reflection
    ///         psi1(x) = pi^2/sin^2(pi x) - psi1(1 - x).</item>
    ///         <item>Returns NaN at zero and at negative integers: the poles.</item>
    ///     </list>
    /// </remarks>
    public static double Trigamma(double x)
    {
        if (double.IsNaN(x) || x == 0.0 || (x < 0.0 && x == Math.Floor(x)))
        {
            return double.NaN;
        }

        if (x < 0.0)
        {
            var s = Math.Sin(Math.PI * x);
            return Math.PI * Math.PI / (s * s) - Trigamma(1.0 - x);
        }

        var correction = 0.0;
        while (x < PsiShift)
        {
            correction += 1.0 / (x * x);
            x += 1.0;
        }

        var y = 1.0 / (x * x);
        return 1.0 / x + 0.5 * y + y / x * Polynomial.Evaluate(y, TrigammaBk) + correction;
    }

    /// <summary>
    /// Computes the regularized lower incomplete gamma function
    /// P(a, x) = gamma(a, x)/Gamma(a): the probability that a Gamma(shape a, scale 1)
    /// draw falls at or below x.
    /// </summary>
    /// <param name="a">The shape parameter of the gamma function. Must be positive.</param>
    /// <param name="x">Where to evaluate.</param>
    /// <returns>The regularized lower incomplete gamma value.</returns>
    /// <remarks>
    ///     <list type="bullet">
    ///         <item>Returns NaN when a is not positive, or when x is NaN or negative.</item>
    ///         <item>Returns 0 at x of 0 and 1 at positive infinity: the support's edges.</item>
    ///         <item>Below x of a + 1 the series gamma(a, x) = x^a e^-x sum(x^n/((a+1)...(a+n)))
    ///         applies, and elsewhere 1 minus the continued fraction for the upper part.
    ///         Numerical Recipes 6.2; the factor x^a e^-x/Gamma(a) is folded in the
    ///         logarithm so the value never leaves double range by way of its factors.</item>
    ///     </list>
    /// </remarks>
    public static double UnsafeGammaRegularized(double a, double x)
    {
        if (double.IsNaN(a) || double.IsNaN(x) || a <= 0.0 || x < 0.0)
        {
            return double.NaN;
        }

        if (x == 0.0)
        {
            return 0.0;
        }

        if (double.IsPositiveInfinity(x))
        {
            return 1.0;
        }

        if (x < a + 1.0)
        {
            return GammaSeries(a, x);
        }

        return 1.0 - GammaComplement(a, x);
    }

    /// <summary>
    /// The regularized lower incomplete gamma by its series representation, the
    /// Numerical Recipes gser.
    /// </summary>
    private static double GammaSeries(double a, double x)
    {
        var ap = a;
        var del = 1.0 / a;
        var sum = del;
        for (var n = 0; n < 10_000; n++)
        {
            ap += 1.0;
            del *= x / ap;
            sum += del;
            if (Math.Abs(del) < Math.Abs(sum) * Precision.DoublePrecision)
            {
                break;
            }
        }

        return Math.Exp(Math.Log(sum) - x + a * Math.Log(x) - GammaLn(a));
    }

    /// <summary>
    /// The regularized upper incomplete gamma Q(a, x) = 1 - P(a, x) by its continued
    /// fraction, the Numerical Recipes gcf with the modified Lentz method.
    /// </summary>
    private static double GammaComplement(double a, double x)
    {
        var b = x + 1.0 - a;
        var c = 1.0 / TinyDenominator;
        var d = 1.0 / b;
        var h = d;
        for (var i = 1; i <= 10_000; i++)
        {
            var an = -(double)i * ((double)i - a);
            b += 2.0;
            d = an * d + b;
            if (Math.Abs(d) < TinyDenominator)
            {
                d = TinyDenominator;
            }

            c = b + an / c;
            if (Math.Abs(c) < TinyDenominator)
            {
                c = TinyDenominator;
            }

            d = 1.0 / d;
            var del = d * c;
            h *= del;
            if (Math.Abs(del - 1.0) <= Precision.DoublePrecision)
            {
                break;
            }
        }

        return Math.Exp(Math.Log(h) - x + a * Math.Log(x) - GammaLn(a));
    }
}