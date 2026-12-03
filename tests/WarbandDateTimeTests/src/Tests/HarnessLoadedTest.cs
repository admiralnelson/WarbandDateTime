using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using WarbandDateTimeTests.Runner;

namespace WarbandDateTimeTests.Tests;

/// <summary>
/// First assertion of every phase: the game runs with exactly the modules the phase is about. A missing module id is
/// dropped silently by the loader, so this checks loaded assemblies, not the command line.
/// </summary>
internal sealed class HarnessLoadedTest : SingleStepTest
{
    public override string Name => "harness_loaded";
    public override TestSetup Setup => TestSetup.None;

    protected override void Run(RunContext ctx)
    {
        bool expectMod = ctx.Job.ExpectMod;
        ctx.Info("phase", ctx.Job.Phase, ("expect_mod", expectMod));

        var modAssemblies = ModAccess.Assemblies();
        ctx.Result("mod_loaded", expectMod, modAssemblies.Length > 0, expectMod == modAssemblies.Length > 0,
            ("locations", modAssemblies.Select(a => a.Location).ToArray()));

        var harmony = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "0Harmony");
        // The vanilla phase must run without Harmony too: nothing may patch the game there.
        ctx.Result("harmony_loaded", expectMod, harmony != null, expectMod == (harmony != null),
            ("version", harmony?.GetName().Version?.ToString()), ("location", harmony?.Location));

        ctx.Info("submodules", Module.CurrentModule.CollectSubModules().Select(s => s.GetType().FullName).ToArray());
        if (!expectMod)
            return;

        string location = modAssemblies.Length > 0 ? modAssemblies[0].Location.Replace('/', '\\') : "";
        ctx.True("mod_single_copy", modAssemblies.Length == 1
                                    && location.IndexOf(@"\Modules\WarbandDateTime\", StringComparison.OrdinalIgnoreCase) >= 0,
            ("location", location));

        Dictionary<string, string> status = ModAccess.Status();
        ctx.Info("status", ModAccess.StatusText());
        ctx.Result("patches_ready", "True", status.TryGetValue("patches_ready", out string? ready) ? ready : null,
            ready == "True");
        ctx.Result("long_year_enabled", "True", status.TryGetValue("long_year", out string? on) ? on : null, on == "True");
        ctx.Result("config_warnings", "0", status.TryGetValue("config_warnings", out string? w) ? w : null, w == "0");

        // Informational: whether the console sees the command (the collection time is not checked in the code).
        string viaConsole = CommandLineFunctionality.CallFunction("warbanddatetime.status", "", out bool found);
        ctx.Info("console_command_registered", found, ("output", found ? viaConsole : null));
    }
}
