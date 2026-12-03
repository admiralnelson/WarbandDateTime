using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Party;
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
    /// <summary>How often the last Advance had to put the clock back into fast-forward (diagnostic).</summary>
    public static int LastModeResets { get; private set; }

    public static Step Advance(RunContext ctx, double hours, double timeoutSeconds)
    {
        double? target = null;
        bool shielded = false;
        int resets = -1;   // the first assignment is the start, not a reset
        return new Step("advance_time", () =>
        {
            double now = CampaignTime.Now.ToHours;
            target ??= now + hours;
            if (!shielded)
            {
                // The main party stands still on the map while the clock runs. Without this a bandit party can engage
                // it, and the encounter menu then holds the clock until someone answers it (seen in run
                // 20261203-101614, where looters caught the player). Other parties ignore it until well after the wait.
                MobileParty.MainParty.IgnoreByOtherPartiesTill(CampaignTime.HoursFromNow((float)hours + 48f));
                shielded = true;
            }
            if (now >= target.Value)
            {
                Campaign.Current.TimeControlMode = CampaignTimeControlMode.Stop;
                LastModeResets = Math.Max(0, resets);
                ctx.Stage("time_advanced", ("hours", hours), ("now_hours", now), ("mode_resets", LastModeResets));
                return StepResult.Done;
            }
            if (Campaign.Current.TimeControlMode != CampaignTimeControlMode.UnstoppableFastForward)
            {
                Campaign.Current.TimeControlMode = CampaignTimeControlMode.UnstoppableFastForward;
                resets++;
            }
            return StepResult.Continue;
        }, timeoutSeconds);
    }
}
