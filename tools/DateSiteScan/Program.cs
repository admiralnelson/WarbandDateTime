#:package Mono.Cecil@0.11.6
// Lists every IL site in the game's managed assemblies that turns a CampaignTime into text or reads a calendar part.
// The Bannerlord-RE call index cannot list CampaignTime.ToString() callers, because they are constrained callvirts
// on Object.ToString. This scan reads the IL directly.
//
// Usage: dotnet run Program.cs -- "<game install path>"
// Output: tab-separated  kind  assembly  method  detail

using Mono.Cecil;
using Mono.Cecil.Cil;

if (args.Length < 1)
{
    Console.Error.WriteLine("usage: dotnet run Program.cs -- <game install path>");
    return 1;
}

const string TimeType = "TaleWorlds.CampaignSystem.CampaignTime";
string root = args[0];
string[] officialModules = { "Native", "SandBox", "SandBoxCore", "StoryMode", "NavalDLC", "BirthAndDeath", "CustomBattle" };

var files = new List<string>();
files.AddRange(Directory.GetFiles(Path.Combine(root, "bin", "Win64_Shipping_Client"), "TaleWorlds.*.dll"));
foreach (string module in officialModules)
{
    string bin = Path.Combine(root, "Modules", module, "bin", "Win64_Shipping_Client");
    if (Directory.Exists(bin)) files.AddRange(Directory.GetFiles(bin, "*.dll"));
}

// Calendar getters whose callers decide how a date reads. Duration getters (ToDays, ElapsedDaysUntilNow) are left out.
var calendarGetters = new HashSet<string>
{
    "get_GetYear", "get_GetSeasonOfYear", "get_GetDayOfSeason", "get_GetDayOfYear", "get_GetWeekOfSeason",
    "get_GetDayOfWeek", "get_GetHourOfDay",
};

var seen = new HashSet<string>();
foreach (string file in files.Distinct().OrderBy(f => f))
{
    AssemblyDefinition assembly;
    try { assembly = AssemblyDefinition.ReadAssembly(file); }
    catch (BadImageFormatException) { continue; } // native DLL

    string assemblyName = assembly.Name.Name;
    if (!seen.Add(assemblyName)) continue; // the same assembly can sit in several bin folders

    foreach (TypeDefinition type in assembly.Modules.SelectMany(m => m.GetTypes()))
    {
        foreach (MethodDefinition method in type.Methods.Where(m => m.HasBody))
        {
            var instructions = method.Body.Instructions;
            for (int i = 0; i < instructions.Count; i++)
            {
                Instruction ins = instructions[i];

                if (ins.OpCode == OpCodes.Constrained && ins.Operand is TypeReference constrained &&
                    constrained.FullName == TimeType && instructions[i + 1].Operand is MethodReference target)
                {
                    Report(target.Name == "ToString" ? "tostring" : "constrained", assemblyName, method, target.Name);
                }
                else if (ins.OpCode == OpCodes.Box && ins.Operand is TypeReference boxed && boxed.FullName == TimeType)
                {
                    Report("box", assemblyName, method, NextCall(instructions, i));
                }
                else if ((ins.OpCode == OpCodes.Call || ins.OpCode == OpCodes.Callvirt) && ins.Operand is MethodReference called)
                {
                    if (called.DeclaringType.FullName == TimeType && called.Name == "ToString")
                        Report("tostring", assemblyName, method, "direct call");
                    else if (called.DeclaringType.FullName == TimeType && calendarGetters.Contains(called.Name))
                        Report("getter", assemblyName, method, called.Name);
                    else if (called is GenericInstanceMethod generic &&
                             generic.GenericArguments.Any(a => a.FullName == TimeType) &&
                             (called.Name.StartsWith("AppendFormatted") || called.Name == "Concat" || called.Name == "Format"))
                        Report("format", assemblyName, method, called.Name);
                }
            }
        }
    }
}
return 0;

static string NextCall(Mono.Collections.Generic.Collection<Instruction> instructions, int from)
{
    for (int i = from + 1; i < instructions.Count && i < from + 12; i++)
    {
        if (instructions[i].Operand is MethodReference m &&
            (instructions[i].OpCode == OpCodes.Call || instructions[i].OpCode == OpCodes.Callvirt ||
             instructions[i].OpCode == OpCodes.Newobj))
            return "then " + m.DeclaringType.Name + "." + m.Name;
    }
    return "no call nearby";
}

static void Report(string kind, string assembly, MethodDefinition method, string detail)
{
    Console.WriteLine($"{kind}\t{assembly}\t{method.DeclaringType.FullName}.{method.Name}\t{detail}");
}
