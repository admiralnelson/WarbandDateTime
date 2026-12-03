using WarbandDateTimeTests.Driver;
using WarbandDateTimeTests.Runner;

namespace WarbandDateTimeTests.Tests;

/// <summary>
/// The heart of the run (RESEARCH section 20.6, risks 3 and 4): right after this phase loaded the save of the
/// previous phase, every hero has the age the previous phase wrote down, although the year length is different.
/// A phase that starts a new campaign has nothing to compare and passes with an info line.
/// </summary>
internal sealed class AgesMatchTest : SingleStepTest
{
    public override string Name => "ages_match_previous_phase";
    public override TestSetup Setup => TestSetup.Campaign;

    protected override void Run(RunContext ctx)
    {
        TimeDriver.Stop(ctx);
        string path = ctx.Job.AgesIn;
        if (path.Length == 0)
        {
            ctx.Info("skipped", "no ages_in in the job: this phase starts a new campaign");
            return;
        }
        if (!ctx.True("ages_file_exists", File.Exists(path), ("path", path)))
            return;

        AgeSnapshot expected = AgeSnapshot.Load(path);
        AgeSnapshot actual = AgeSnapshot.Capture(ctx.Job.Phase);
        ctx.True("year_length_differs", expected.DaysInYear != actual.DaysInYear,
            ("previous", expected.DaysInYear), ("now", actual.DaysInYear));
        AgeSnapshot.Compare(ctx, expected, actual);
    }
}
