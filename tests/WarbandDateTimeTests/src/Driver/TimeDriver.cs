using TaleWorlds.CampaignSystem;
using WarbandDateTimeTests.Runner;

namespace WarbandDateTimeTests.Driver;

/// <summary>Campaign clock control for the tests.</summary>
internal static class TimeDriver
{
    public static void Stop(RunContext ctx)
    {
        CampaignTimeControlMode before = Campaign.Current.TimeControlMode;
        Campaign.Current.TimeControlMode = CampaignTimeControlMode.Stop;
        ctx.Info("time_control", Campaign.Current.TimeControlMode.ToString(), ("before", before.ToString()));
    }

    /// <summary>
    /// Runs the campaign until <paramref name="hours"/> game hours have passed, then stops it.
    /// UnstoppableFastForward keeps running without input; it is set again every frame because menus and
    /// notifications can change the mode. One game day takes about 20 real seconds (RESEARCH section 1.4).
    /// </summary>
    public static Step Advance(RunContext ctx, double hours, double timeoutSeconds)
    {
        double? target = null;
        return new Step("advance_time", () =>
        {
            double now = CampaignTime.Now.ToHours;
            target ??= now + hours;
            if (now >= target.Value)
            {
                Campaign.Current.TimeControlMode = CampaignTimeControlMode.Stop;
                ctx.Stage("time_advanced", ("hours", hours), ("now_hours", now));
                return StepResult.Done;
            }
            if (Campaign.Current.TimeControlMode != CampaignTimeControlMode.UnstoppableFastForward)
                Campaign.Current.TimeControlMode = CampaignTimeControlMode.UnstoppableFastForward;
            return StepResult.Continue;
        }, timeoutSeconds);
    }
}
