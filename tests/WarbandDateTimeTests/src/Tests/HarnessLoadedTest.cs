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

        // Modules the profile adds (StoryMode, NavalDLC): really loaded, not just named on the command line.
        foreach (string name in ctx.Job.Get("expect_assemblies", "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
        {
            bool loaded = AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == name.Trim());
            ctx.True("assembly_loaded_" + name.Trim(), loaded);
        }
        ctx.Info("profile", ctx.Job.Get("profile", "default"), ("acceleration", ctx.Job.Get("acceleration", "default")));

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
        string wantMode = ctx.Job.Get("expect_mode", "fun");
        ctx.Result("mode", wantMode, status.TryGetValue("mode", out string? gotMode) ? gotMode : null, gotMode == wantMode);
        ctx.Result("long_year_enabled", "True", status.TryGetValue("long_year", out string? on) ? on : null, on == "True");
        ctx.Result("config_warnings", "0", status.TryGetValue("config_warnings", out string? w) ? w : null, w == "0");
        ctx.Result("tostring_patched", "True", status.TryGetValue("tostring_patched", out string? ts) ? ts : null, ts == "True");
        ctx.Result("day_text_patched", "True", status.TryGetValue("day_text_patched", out string? dt) ? dt : null, dt == "True");
        // 27 scene notification builders, the obituary and the kingdom creation text (RESEARCH section 11.2).
        int sites = ModAccess.StatusInt("year_sites");
        ctx.Result("year_sites_patched", ">= 29", sites, sites >= 29);
        ctx.Result("date_problems", "0", status.TryGetValue("date_problems", out string? dp) ? dp : null, dp == "0");
        // The backstory behaviour always; the NavalDLC quest too when that module is loaded.
        int absolute = ModAccess.StatusInt("absolute_year_methods");
        int wanted = ctx.Job.Get("expect_assemblies", "").Contains("NavalDLC") ? 2 : 1;
        ctx.Result("absolute_year_methods_patched", wanted, absolute, absolute == wanted);
        ctx.Result("absolute_year_problems", 0, ModAccess.StatusInt("absolute_year_problems"), ModAccess.StatusInt("absolute_year_problems") == 0);

        // Informational: whether the console sees the command (the collection time is not checked in the code).
        string viaConsole = CommandLineFunctionality.CallFunction("warbanddatetime.status", "", out bool found);
        ctx.Info("console_command_registered", found, ("output", found ? viaConsole : null));
    }
}
