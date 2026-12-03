using System.Text;
using Xunit;

namespace WarbandDateTime.Tests;

public class FastForwardMathTests
{
    [Theory]
    [InlineData(84, 84, 15f, 4f)]       // vanilla year: untouched
    [InlineData(84, 168, 15f, 8f)]      // twice the year, twice the speed
    [InlineData(84, 364, 15f, 15f)]     // 17.3 limited to the cap
    [InlineData(84, 364, 32f, 17.333334f)]
    [InlineData(24, 96, 15f, 15f)]      // Fast mode: 16 limited to the cap
    [InlineData(84, 42, 15f, 4f)]       // a shorter year never slows fast-forward down
    [InlineData(0, 364, 15f, 4f)]
    public void Target_scales_with_the_year_and_respects_the_cap(int vanilla, int days, float cap, float expected)
        => Assert.Equal(expected, FastForwardMath.Target(vanilla, days, cap), 3);

    [Fact]
    public void A_call_to_the_setter_is_recognised()
    {
        byte[] image = Encoding.ASCII.GetBytes("....get_Current\0set_SpeedUpMultiplier\0get_TimeControlMode....");
        Assert.True(FastForwardMath.WritesSpeedUpMultiplier(image));
    }

    [Fact]
    public void A_string_literal_with_the_property_name_is_recognised()
    {
        byte[] image = Encoding.Unicode.GetBytes("xxSpeedUpMultiplierxx");
        Assert.True(FastForwardMath.WritesSpeedUpMultiplier(image));
    }

    [Fact]
    public void Reading_the_property_is_not_writing_it()
    {
        byte[] image = Encoding.ASCII.GetBytes("....get_Current\0get_SpeedUpMultiplier\0....");
        Assert.False(FastForwardMath.WritesSpeedUpMultiplier(image));
    }

    [Fact]
    public void This_mod_would_be_recognised_as_a_writer()
    {
        // The mod sets the property itself, so its own image is a real positive sample of the detection.
        byte[] image = File.ReadAllBytes(typeof(FastForwardMath).Assembly.Location);
        Assert.True(FastForwardMath.WritesSpeedUpMultiplier(image));
    }

    [Fact]
    public void Contains_handles_edges()
    {
        Assert.False(FastForwardMath.Contains(new byte[] { 1, 2 }, new byte[] { 1, 2, 3 }));
        Assert.False(FastForwardMath.Contains(new byte[] { 1, 2 }, Array.Empty<byte>()));
        Assert.True(FastForwardMath.Contains(new byte[] { 9, 1, 1, 2 }, new byte[] { 1, 2 }));
    }
}
