using Mags.Protocol;

namespace Mags.Tests.Protocol;

public sealed class ReadingsTests
{
    [Theory]
    [InlineData(0.1, 0.0, TripVerdict.Enough)]
    [InlineData(0.1, -0.01, TripVerdict.Tight)]
    [InlineData(-0.01, -0.2, TripVerdict.NotEnough)]
    public void VerdictOf_WhatIsLeft_IsTheCalloutsRule(double afterUsual, double afterMost, TripVerdict verdict)
    {
        Assert.Equal(verdict, TripFuelKind.VerdictOf(afterUsual, afterMost));
    }
}
