using System.Diagnostics;
using TaleWorlds.MountAndBlade;
using WarbandDateTimeTests.Runner;
using WarbandDateTimeTests.Tests;
using Debug = TaleWorlds.Library.Debug;

namespace WarbandDateTimeTests;

/// <summary>
/// In-game test harness (docs/TESTING.md), ported from Ironflesh. Does nothing unless WARBANDDATETIME_TEST_JOB names
/// a job.txt, so a stray deploy is harmless. With a job it runs the selected tests from OnApplicationTick, writes
/// JSON lines and a done marker, ends the game and quits.
/// </summary>
public sealed class WarbandDateTimeTestsSubModule : MBSubModuleBase
{
    private readonly Stopwatch _clock = new();
    private RunContext? _ctx;
    private TestRunner? _runner;
    private bool _menuSeenOnce;
    private bool _tickFaulted;

    /// <summary>Every in-game test, in run order within its setup group.</summary>
    private static IReadOnlyList<ITest> Registry() => new ITest[]
    {
        new HarnessLoadedTest(),
        // First in the campaign group: it compares with the previous phase, so no game time may pass before it.
        new AgesMatchTest(),
        new YearUnitsTest(),
        // Kills one wanderer for the obituary and opens the encyclopedia; before any game time passes.
        new DateTextTest(),
        // Makes one woman pregnant and runs the game's delivery check on her; clock stopped.
        new RulesTest(),
        // Runs one game day.
        new AgeingRateTest(),
        // Last: it ends the game and loads its own save, so a later test would run in the loaded game.
        new SaveRoundtripTest(),
    };

    protected override void OnSubModuleLoad()
    {
        base.OnSubModuleLoad();
        try
        {
            Job? job = Job.FromEnvironment();
            if (job == null)
            {
                Debug.Print($"{ResultWriter.LogPrefix} loaded, {Job.EnvVar} not set: idle");
                return;
            }

            _clock.Start();
            var writer = new ResultWriter(job.ResultFile, _clock);
            _ctx = new RunContext(job, writer);
            writer.Write("loaded", ("job", job.Path), ("phase", job.Phase),
                ("assembly", typeof(WarbandDateTimeTestsSubModule).Assembly.Location));
            _runner = new TestRunner(_ctx, _clock, Registry());
        }
        catch (Exception ex)
        {
            // Without a usable job there is nowhere to write results: stay idle, the runner script times out.
            Debug.Print($"{ResultWriter.LogPrefix} job load failed: {ex}");
            _ctx = null;
            _runner = null;
        }
    }

    /// <summary>
    /// Fires every time the main menu becomes root, including after EndGame (Module.cs:452-462, 689-717). Never
    /// starts a game here. The focus setting is changed in memory only; a successful save writes BannerlordConfig
    /// (SandBoxSaveManager.cs:18-24), and the runner script restores that file.
    /// </summary>
    public override void OnInitialState()
    {
        base.OnInitialState();
        if (_ctx == null)
            return;

        try
        {
            if (!_menuSeenOnce)
            {
                _menuSeenOnce = true;
                BannerlordConfig.StopGameOnFocusLost = false;   // never BannerlordConfig.Save()
            }
            _ctx.AtMenu = true;
            _ctx.Stage("main_menu");
        }
        catch (Exception ex)
        {
            Debug.Print($"{ResultWriter.LogPrefix} OnInitialState failed: {ex}");
        }
    }

    protected override void OnApplicationTick(float dt)
    {
        base.OnApplicationTick(dt);
        if (_runner == null || _runner.Finished || _tickFaulted)
            return;

        // The runner catches step exceptions itself; this guard only covers a bug in the runner, because an
        // exception leaving OnApplicationTick reaches native code.
        try
        {
            _runner.Tick();
        }
        catch (Exception ex)
        {
            _tickFaulted = true;
            Debug.Print($"{ResultWriter.LogPrefix} runner fault: {ex}");
            try
            {
                _ctx!.Writer.Write("fail", ("test", "(runner)"), ("step", "(tick)"), ("msg", ex.Message),
                    ("exception", ex.ToString()));
                ResultWriter.WriteDone(_ctx.Job.DoneFile, false);
            }
            catch
            {
                // nothing else to do; the runner script's timeout is the backstop
            }
        }
    }
}
