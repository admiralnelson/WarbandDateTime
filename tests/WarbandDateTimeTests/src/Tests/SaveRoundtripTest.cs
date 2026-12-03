using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Encounters;
using TaleWorlds.CampaignSystem.GameState;
using TaleWorlds.Core;
using WarbandDateTimeTests.Driver;
using WarbandDateTimeTests.Runner;

namespace WarbandDateTimeTests.Tests;

/// <summary>
/// Save, end the game, load the save again in the same process, and compare every age (RESEARCH section 20.6,
/// risk 3). The ages at the moment of the save are also written to the run folder (job key ages_out) for the next
/// phase, which loads this save with a different year length.
/// <para>
/// Campaign.SaveHandler.SaveAs only queues the save; MapState.OnTick runs it (SaveHandler.cs:61-121) and
/// OnSaveOverEvent reports the result (CampaignEvents.cs:1033). The save is not deleted here: the next phase needs
/// it. The runner script deletes the saves of its own run.
/// </para>
/// </summary>
internal sealed class SaveRoundtripTest : ITest
{
    public const double SaveTimeoutSeconds = 120;

    public string Name => "save_roundtrip";
    public TestSetup Setup => TestSetup.Campaign;
    /// <summary>Save 120 + EndGame 180 + load 600, plus slack.</summary>
    public double TimeoutSeconds => 1000;

    private sealed class State
    {
        public object ListenerOwner = new();
        public bool SaveOver, SaveOk;
        public string? SavedAs;
        public AgeSnapshot? Before;
    }

    public IEnumerable<Step> CreateSteps(RunContext ctx)
    {
        var s = new State();
        string saveName = ctx.Job.SaveAs;

        yield return Step.Once("snapshot_and_save", () =>
        {
            if (saveName.Length == 0)
                throw new InvalidOperationException("the job has no save_as");
            if (!(GameStateManager.Current?.ActiveState is MapState))
                throw new InvalidOperationException("MapState is not active (the save runs from MapState.OnTick)");
            if (PlayerEncounter.Current != null)
                throw new InvalidOperationException("a player encounter is open");
            if (Campaign.Current.SaveHandler.IsSaving)
                throw new InvalidOperationException("a save is already running");
            TimeDriver.Stop(ctx);
            ctx.Equal("autosave_disabled", -1, Campaign.Current.SaveHandler.AutoSaveInterval);

            s.Before = AgeSnapshot.Capture(ctx.Job.Phase);
            if (ctx.Job.AgesOut.Length > 0)
            {
                s.Before.Save(ctx.Job.AgesOut);
                ctx.Info("ages_written", ctx.Job.AgesOut, ("heroes", s.Before.Heroes.Count),
                    ("now_hours", s.Before.NowHours));
            }

            CampaignEvents.OnSaveOverEvent.AddNonSerializedListener(s.ListenerOwner, (ok, name) =>
            {
                s.SaveOver = true;
                s.SaveOk = ok;
                s.SavedAs = name;
            });
            Campaign.Current.SaveHandler.SaveAs(saveName);
            ctx.Stage("save_requested", ("save", saveName));
        });

        yield return new Step("wait_save_over", () =>
        {
            if (!s.SaveOver)
                return StepResult.Continue;
            ClearListener(s);
            ctx.Result("save_ok", true, s.SaveOk, s.SaveOk, ("name", s.SavedAs));
            ctx.True("save_file_exists", MBSaveLoad.IsSaveGameFileExists(saveName), ("save", saveName));
            if (ctx.Job.ExpectMod)
            {
                // Risk 1 at run time: the save system really went through the patched getters, twice per hero.
                int calls = ModAccess.StatusInt("save_getter_calls");
                ctx.True("save_used_patched_getters", calls >= s.Before!.Heroes.Count,
                    ("getter_calls", calls), ("heroes", s.Before.Heroes.Count));
                ctx.Result("mod_errors_after_save", 0, ModAccess.StatusInt("errors"), ModAccess.StatusInt("errors") == 0);
            }
            return s.SaveOk ? StepResult.Done : StepResult.Fail("save failed (SaveLimitReached or write error)");
        }, SaveTimeoutSeconds);

        foreach (Step step in MenuDriver.EndGameAndWaitForMenu(ctx))
            yield return step;
        foreach (Step step in MenuDriver.LoadSavedGame(ctx, saveName))
            yield return step;

        yield return Step.Once("assert", () =>
        {
            ctx.Result("loaded_slot", saveName, MBSaveLoad.ActiveSaveSlotName, MBSaveLoad.ActiveSaveSlotName == saveName);
            ctx.Equal("days_in_year_after_load", ctx.Job.ExpectDaysInYear, CampaignTime.DaysInYear);
            AgeSnapshot.Compare(ctx, s.Before!, AgeSnapshot.Capture(ctx.Job.Phase));
            if (ctx.Job.ExpectMod)
            {
                ctx.Info("status", ModAccess.StatusText());
                ctx.True("heroes_converted_on_load", ModAccess.StatusInt("converted_on_load") > 100,
                    ("converted", ModAccess.StatusInt("converted_on_load")));
                ctx.Result("mod_errors_after_load", 0, ModAccess.StatusInt("errors"), ModAccess.StatusInt("errors") == 0);
            }
        });
    }

    private static void ClearListener(State s)
    {
        try
        {
            if (Campaign.Current != null)
                CampaignEvents.OnSaveOverEvent.ClearListeners(s.ListenerOwner);
        }
        catch (Exception)
        {
            // CampaignEvents belongs to the ended campaign; nothing left to clear.
        }
    }
}
