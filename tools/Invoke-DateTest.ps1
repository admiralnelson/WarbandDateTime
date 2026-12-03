<#
.SYNOPSIS
  WarbandDateTime in-game test runner (docs/TESTING.md). Builds, runs the offline unit tests, deploys
  WarbandDateTime and the WarbandDateTimeTests module, then launches Bannerlord three times without the
  launcher: with the mod (new campaign, save), without the mod (load that save, save again), and with the
  mod again (load the vanilla save). Each launch is unattended; the test module writes its results and quits.

.DESCRIPTION
  Writes only to:
    - <game>\Modules\WarbandDateTime           (replaced by the freshly built Module/ folder)
    - <game>\Modules\WarbandDateTimeTests      (created, removed afterwards unless -KeepTestModule)
    - Documents\Mount and Blade II Bannerlord\Configs\BannerlordConfig.txt   AutoSaveInterval=-1
    - Documents\Mount and Blade II Bannerlord\Configs\engine_config.txt      display_mode = 1,
      safely_exited = 1 (so the engine's "enable safe mode?" dialog cannot block a launch)
      (both backed up into the run folder first and ALWAYS restored in a finally block, also after a
      timeout kill, an error or Ctrl+C)
    - Documents\Mount and Blade II Bannerlord\Game Saves\wdt_test_<run>_*.sav
      (the saves the phases hand to each other; deleted afterwards unless -KeepSaves. Only files whose name
      starts with this run's own prefix are ever deleted.)
    - out\test-runs\<yyyyMMdd-HHmmss>\         (per phase: job.txt, results.jsonl, done.txt, logs)
  Never touches LauncherData.xml, the workshop folder, other saves or any other game file.

  Exit codes:
    0  every phase: summary line present, failed == 0 and a done marker
    1  test failures in a phase that ran to completion
    2  timeout, crash dump, no result file, no summary/done marker, or a preflight/deploy/harness error
    3  build or unit-test failure

  The game's own exit code is never used.

.EXAMPLE
  powershell -NoProfile -ExecutionPolicy Bypass -File tools\Invoke-DateTest.ps1
  powershell -NoProfile -ExecutionPolicy Bypass -File tools\Invoke-DateTest.ps1 -Phases long1
  powershell -NoProfile -ExecutionPolicy Bypass -File tools\Invoke-DateTest.ps1 -DryRun -SkipBuild -SkipUnitTests
#>
[CmdletBinding()]
param(
    # Module set and campaign options (docs/TESTING.md section 3):
    #   default  Native, SandBoxCore, Sandbox; normal acceleration
    #   fast     the same modules; Fast acceleration mode (96-day year with the mod, 24 without)
    #   story    default + StoryMode loaded (the campaign is still a sandbox campaign)
    #   naval    story + NavalDLC loaded
    [ValidateSet('default', 'fast', 'story', 'naval')]
    [string]$Profile = 'default',
    # Year preset of the mod (docs/RESEARCH.md section 26.1). It is written into the deployed copy of
    # warbanddatetime.json only; the file in the repository keeps its default.
    [ValidateSet('fun', 'canonical')]
    [string]$Mode = 'fun',
    # Rule values (docs/RESEARCH.md section 28): 'default' is the shipped file; 'calendar' switches every policy to
    # "calendar" and turns the two pregnancy rules off, to test that the settings reach the rules.
    [ValidateSet('default', 'calendar')]
    [string]$Rules = 'default',
    # Phases to run, in order. A later phase loads the save of the one before it, so a subset must be a prefix.
    [string[]]$Phases = @('long1', 'vanilla', 'long2'),
    # Test names, or 'all'. Applied to every phase.
    [string[]]$Tests = @('all'),
    [ValidateRange(1, 240)]
    # Per phase. A phase is one launch: load or create a campaign, one game day, a save and a reload.
    [int]$TimeoutMinutes = 20,
    # Game folder. Defaults to BANNERLORD_DIR, then the Steam path used by deploy.ps1 and the csproj.
    [string]$GameDir,
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Debug',
    [switch]$SkipBuild,
    [switch]$SkipUnitTests,
    [switch]$KeepTestModule,
    # Keep the wdt_test_<run>_*.sav files of this run in the Game Saves folder.
    [switch]$KeepSaves,
    # Restore the configs left modified by a runner that died without its finally block, then exit.
    [switch]$RestorePending,
    [switch]$DryRun
)

$ErrorActionPreference = 'Stop'

# --- constants ------------------------------------------------------------------------------------
$HarmonyWorkshopId = '2859188632'
$GraceAfterDoneSeconds = 120      # time the game gets to quit by itself after writing the done marker
$DeployRetrySeconds = 60          # DLLs can stay locked for a moment after a previous game exit
$Fast = $Profile -eq 'fast'
$VanillaDaysInYear = $(if ($Fast) { 24 } else { 84 })   # DefaultCampaignTimeModel: 7 x 3 x 4, or 3 x 2 x 4 in Fast mode
# Load order is the command-line order. Harmony first, as its own SubModule.xml asks; WarbandDateTime after Sandbox
# so its time model is added last (docs/RESEARCH.md section 1.2). The vanilla phase lists neither.
$ExtraModules = @{ 'default' = @(); 'fast' = @(); 'story' = @('StoryMode'); 'naval' = @('StoryMode', 'NavalDLC') }[$Profile]
$BaseModules = @('Native', 'SandBoxCore', 'Sandbox') + $ExtraModules
$ModdedModules = @('Bannerlord.Harmony') + $BaseModules + @('WarbandDateTime', 'WarbandDateTimeTests')
$VanillaModules = $BaseModules + @('WarbandDateTimeTests')
# Assemblies the profile must have loaded; the test module checks them by name.
$ExpectAssemblies = @{ 'default' = ''; 'fast' = ''; 'story' = 'StoryMode'; 'naval' = 'StoryMode,NavalDLC' }[$Profile]

# --- paths ----------------------------------------------------------------------------------------
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
if ([string]::IsNullOrWhiteSpace($GameDir)) { $GameDir = $env:BANNERLORD_DIR }
if ([string]::IsNullOrWhiteSpace($GameDir)) { $GameDir = 'D:\steam\steamapps\common\Mount & Blade II Bannerlord' }
$GameDir = [IO.Path]::GetFullPath($GameDir).TrimEnd('\')
$gameBin = Join-Path $GameDir 'bin\Win64_Shipping_Client'
$gameExe = Join-Path $gameBin 'Bannerlord.exe'
$modulesDir = Join-Path $GameDir 'Modules'
# <steamapps>\common\<game>  ->  <steamapps>\workshop\content\261550
$workshopDir = [IO.Path]::GetFullPath((Join-Path $GameDir '..\..\workshop\content\261550'))

$unitTestProject = Join-Path $repo 'tests\WarbandDateTime.Tests\WarbandDateTime.Tests.csproj'
$modProject = Join-Path $repo 'src\WarbandDateTime\WarbandDateTime.csproj'
$testModProject = Join-Path $repo 'tests\WarbandDateTimeTests\WarbandDateTimeTests.csproj'
$modSource = Join-Path $repo 'Module'
$testModSource = Join-Path $repo 'tests\WarbandDateTimeTests\Module'
$modDll = Join-Path $modSource 'bin\Win64_Shipping_Client\WarbandDateTime.dll'
$testModDll = Join-Path $testModSource 'bin\Win64_Shipping_Client\WarbandDateTimeTests.dll'
$modConfig = Join-Path $modSource 'warbanddatetime.json'
$modTarget = Join-Path $modulesDir 'WarbandDateTime'
$testModTarget = Join-Path $modulesDir 'WarbandDateTimeTests'

$configDir = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'Mount and Blade II Bannerlord\Configs'
$bannerlordConfig = Join-Path $configDir 'BannerlordConfig.txt'
$engineConfig = Join-Path $configDir 'engine_config.txt'
$logDir = Join-Path ([Environment]::GetFolderPath('CommonApplicationData')) 'Mount and Blade II Bannerlord\logs'
$crashDir = Join-Path ([Environment]::GetFolderPath('CommonApplicationData')) 'Mount and Blade II Bannerlord\crashes'
$saveDir = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'Mount and Blade II Bannerlord\Game Saves'

$runsRoot = Join-Path $repo 'out\test-runs'
$pendingMarker = Join-Path $runsRoot 'pending-restore.txt'
$runId = Get-Date -Format 'yyyyMMdd-HHmmss'
$runDir = Join-Path $runsRoot $runId
$savePrefix = 'wdt_test_' + ($runId -replace '-', '_') + '_'
$bannerlordBackup = Join-Path $runDir 'BannerlordConfig.backup.txt'
$engineBackup = Join-Path $runDir 'engine_config.backup.txt'

# --- helpers --------------------------------------------------------------------------------------
$script:harnessLog = $null
function Write-Step([string]$Text, [string]$Color = 'Gray') {
    $line = '[{0}] {1}' -f (Get-Date -Format 'HH:mm:ss'), $Text
    Write-Host $line -ForegroundColor $Color
    # Never let logging throw: Write-Step runs inside the finally block that restores the configs.
    if ($script:harnessLog) { try { Add-Content -LiteralPath $script:harnessLog -Value $line -ErrorAction Stop } catch { } }
}
function Write-Plan([string]$Text) { Write-Step "DRY RUN: $Text" 'Yellow' }
function Write-Warn([string]$Text) { Write-Step "WARNING: $Text" 'Yellow' }

function Stop-Harness([int]$Code, [string]$Message) {
    # Carries the runner exit code to the catch block; code 0 ends a dry run normally.
    $ex = New-Object System.Exception($Message)
    $ex.Data['DateTestExit'] = $Code
    throw $ex
}

function Split-List([string[]]$Values) {
    @($Values | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
}

function Test-UnderPath([string]$Path, [string]$Root) {
    if ([string]::IsNullOrEmpty($Path)) { return $false }
    $full = [IO.Path]::GetFullPath($Path)
    $rootFull = [IO.Path]::GetFullPath($Root).TrimEnd('\') + '\'
    return $full.StartsWith($rootFull, [StringComparison]::OrdinalIgnoreCase)
}

function Assert-OwnModuleTarget([string]$Target) {
    # Only <game>\Modules\WarbandDateTime and <game>\Modules\WarbandDateTimeTests may ever be written or removed.
    $full = [IO.Path]::GetFullPath($Target).TrimEnd('\')
    $allowed = @($modTarget, $testModTarget) | ForEach-Object { [IO.Path]::GetFullPath($_).TrimEnd('\') }
    if (-not ($allowed -contains $full)) { Stop-Harness 2 "Refusing to write outside our own module folders: $full" }
    if (-not ([IO.Path]::GetDirectoryName($full) -ieq [IO.Path]::GetFullPath($modulesDir).TrimEnd('\'))) {
        Stop-Harness 2 "Refusing unexpected module path: $full"
    }
    # A junction or symlink here would make Remove-Item -Recurse (PowerShell 5.1) delete the link target's files.
    if (Test-Path -LiteralPath $full) {
        $attrs = (Get-Item -LiteralPath $full -Force).Attributes
        if ($attrs -band [IO.FileAttributes]::ReparsePoint) {
            Stop-Harness 2 "Refusing to touch $full : it is a junction or symlink. Remove the link by hand (rmdir, not del /s)."
        }
    }
}

function Get-GameProcesses {
    # Bannerlord, its native host and the crash watchdog, filtered on Path under the game folder so an
    # unrelated process with the same name is never touched. Path can be null without access: skipped.
    @(Get-Process -Name 'Bannerlord', 'Bannerlord.Native', 'Watchdog' -ErrorAction SilentlyContinue |
        Where-Object { Test-UnderPath $_.Path $GameDir })
}

function Test-StartedByThisRun($p) {
    # Only processes born after our launch are ours (the launched pid, its native host, its watchdog). A game the
    # user started before the run is refused by the preflight; one started during the run is left alone.
    if (-not $launchedAt) { return $false }
    try { return $p.StartTime -ge $launchedAt.AddSeconds(-2) } catch { return $false }
}

function Test-OwnGameAlive {
    if ($process) { try { if (-not $process.HasExited) { return $true } } catch { } }
    return [bool](@(Get-GameProcesses | Where-Object { Test-StartedByThisRun $_ }).Count)
}

function Stop-GameProcesses([string]$Why) {
    # The launched process first, through the handle we own (no Path filter needed, works without Path access),
    # then Bannerlord / Bannerlord.Native, then the watchdog, all born during this run.
    # Never throws; returns $true when nothing of this run is still alive.
    try {
        if ($process -and -not $process.HasExited) {
            Write-Step "stopping launched Bannerlord pid $($process.Id) ($Why)" 'Yellow'
            try { $process.Kill() } catch { Write-Warn "could not kill pid $($process.Id): $($_.Exception.Message)" }
            try { $process.WaitForExit(15000) | Out-Null } catch { }
        }
        foreach ($names in @(@('Bannerlord', 'Bannerlord.Native'), @('Watchdog'))) {
            foreach ($p in @(Get-GameProcesses | Where-Object { ($names -contains $_.ProcessName) -and (Test-StartedByThisRun $_) })) {
                Write-Step "stopping $($p.ProcessName) pid $($p.Id) ($Why)" 'Yellow'
                try { Stop-Process -Id $p.Id -Force -ErrorAction Stop } catch { Write-Warn "could not stop pid $($p.Id): $($_.Exception.Message)" }
                try { $p.WaitForExit(15000) | Out-Null } catch { }
            }
        }
    }
    catch { Write-Host "WARNING: stopping the game failed: $($_.Exception.Message)" -ForegroundColor Yellow }
    try { return -not (Test-OwnGameAlive) } catch { return $false }
}

function Get-SubModuleVersion([string]$SubModuleXml) {
    if (-not (Test-Path -LiteralPath $SubModuleXml)) { return $null }
    [xml]$xml = Get-Content -LiteralPath $SubModuleXml -Raw
    $raw = $xml.Module.Version.value
    if (-not $raw) { return $null }
    $digits = ($raw -replace '^[vVeEdDaAbB]', '') -replace '[^0-9.].*$', ''
    $v = $null
    if ([version]::TryParse($digits, [ref]$v)) { return $v }
    return $null
}

function Set-ConfigValue([string]$Path, [string]$Key, [string]$Separator, [string]$Value) {
    # Line edit that keeps the file's encoding, BOM and line endings (BannerlordConfig.txt is UTF-8 with
    # BOM and LF, engine_config.txt is ASCII with CRLF on this machine).
    $bytes = [IO.File]::ReadAllBytes($Path)
    $hasBom = $bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF
    $encoding = New-Object System.Text.UTF8Encoding($hasBom)
    $text = $encoding.GetString($bytes, $(if ($hasBom) { 3 } else { 0 }), $bytes.Length - $(if ($hasBom) { 3 } else { 0 }))
    # Case-insensitive like Get-ConfigValue (Select-String), so a key read there is also replaced here.
    $pattern = '(?im)^' + [regex]::Escape($Key) + '\s*=[^\r\n]*'
    if ([regex]::IsMatch($text, $pattern)) {
        $text = [regex]::Replace($text, $pattern, "$Key$Separator$Value")
    }
    else {
        $newline = if ($text.Contains("`r`n")) { "`r`n" } else { "`n" }
        if ($text.Length -gt 0 -and -not $text.EndsWith("`n")) { $text += $newline }
        $text += "$Key$Separator$Value$newline"
    }
    [IO.File]::WriteAllText($Path, $text, $encoding)
}

function Get-ConfigValue([string]$Path, [string]$Key) {
    if (-not (Test-Path -LiteralPath $Path)) { return $null }
    $m = Select-String -LiteralPath $Path -Pattern ('^' + [regex]::Escape($Key) + '\s*=\s*(.*)$') | Select-Object -First 1
    if ($m) { return $m.Matches[0].Groups[1].Value.Trim() }
    return $null
}

function Copy-ModuleFolder([string]$Source, [string]$Target) {
    Assert-OwnModuleTarget $Target
    if (-not (Test-Path -LiteralPath (Join-Path $Source 'SubModule.xml'))) { Stop-Harness 2 "No SubModule.xml in $Source" }
    $deadline = (Get-Date).AddSeconds($DeployRetrySeconds)
    while ($true) {
        try {
            if (Test-Path -LiteralPath $Target) { Remove-Item -LiteralPath $Target -Recurse -Force -ErrorAction Stop }
            New-Item -ItemType Directory -Path $Target -Force | Out-Null
            Get-ChildItem -LiteralPath $Source -Force | ForEach-Object {
                Copy-Item -LiteralPath $_.FullName -Destination $Target -Recurse -Force -ErrorAction Stop
            }
            return
        }
        catch {
            if ((Get-Date) -ge $deadline) { Stop-Harness 2 "Deploy to $Target failed after $DeployRetrySeconds s: $($_.Exception.Message)" }
            Write-Step "deploy to $Target failed (file locked?), retrying: $($_.Exception.Message)" 'Yellow'
            Start-Sleep -Seconds 2
        }
    }
}

function Remove-TestModule {
    Assert-OwnModuleTarget $testModTarget
    if (-not (Test-Path -LiteralPath $testModTarget)) { return }
    $live = @(Get-GameProcesses | Where-Object { $_.ProcessName -ne 'Watchdog' })
    if ($live) {
        Write-Warn "not removing $testModTarget while a game is running (pid $(($live | ForEach-Object { $_.Id }) -join ', ')); delete it after the game exits. It is inert without WARBANDDATETIME_TEST_JOB."
        return
    }
    # The DLL stays locked for a moment after the game exits: retry for 60 s.
    for ($i = 0; $i -lt 30; $i++) {
        try { Remove-Item -LiteralPath $testModTarget -Recurse -Force -ErrorAction Stop; Write-Step "removed $testModTarget"; return }
        catch { Start-Sleep -Seconds 2 }
    }
    Write-Warn "could not remove $testModTarget (still locked); delete it by hand. It is inert without WARBANDDATETIME_TEST_JOB."
}

function Restore-Configs([switch]$KeepMarker) {
    # -KeepMarker: restore anyway, but leave pending-restore.txt so the next run re-checks (game maybe still alive).
    $ok = $true
    foreach ($pair in @(@($bannerlordBackup, $bannerlordConfig), @($engineBackup, $engineConfig))) {
        if (-not (Test-Path -LiteralPath $pair[0])) {
            $ok = $false
            Write-Step "ERROR: backup $($pair[0]) is missing; $($pair[1]) was NOT restored. Check AutoSaveInterval / display_mode by hand." 'Red'
            continue
        }
        try {
            Copy-Item -LiteralPath $pair[0] -Destination $pair[1] -Force -ErrorAction Stop
            Write-Step "restored $($pair[1])"
        }
        catch {
            $ok = $false
            Write-Step "ERROR: restore of $($pair[1]) failed. Copy $($pair[0]) back by hand: $_" 'Red'
        }
    }
    # safely_exited (engine_config.txt:57): the restored backup holds the pre-run value, so a killed run does
    # not leave the safe-mode prompt behind (whether that prompt appears is unverified).
    try {
        $safe = Get-ConfigValue $engineConfig 'safely_exited'
        if ($null -ne $safe -and $safe -ne '1') {
            Write-Warn "engine_config.txt has safely_exited = $safe (it was already so before the run); the next launch may offer safe mode."
        }
    }
    catch { Write-Warn "could not read safely_exited: $($_.Exception.Message)" }
    if ($KeepMarker) {
        Write-Warn "kept $pendingMarker because a game process of this run may still be alive and could rewrite the configs on exit. Once it is gone, run again with -RestorePending."
    }
    elseif ($ok -and (Test-Path -LiteralPath $pendingMarker)) {
        try { Remove-Item -LiteralPath $pendingMarker -Force -ErrorAction Stop }
        catch { Write-Warn "could not remove $pendingMarker; delete it by hand: $($_.Exception.Message)" }
    }
    return $ok
}

function Read-Results([string]$Path) {
    $rows = @()
    if (-not (Test-Path -LiteralPath $Path)) { return , $rows }
    $n = 0
    foreach ($line in Get-Content -LiteralPath $Path -Encoding UTF8) {
        $n++
        if ([string]::IsNullOrWhiteSpace($line)) { continue }
        try { $rows += , ($line | ConvertFrom-Json) }
        catch { $rows += , [pscustomobject]@{ event = 'unparsed'; line = $n; text = $line } }
    }
    return , $rows
}

function Format-Value($v) {
    if ($null -eq $v) { return '-' }
    if ($v -is [string]) { return $v }
    return ($v | ConvertTo-Json -Compress -Depth 5)
}

function Get-PhasePlan([string]$Name, [int]$LongDaysInYear) {
    # What each launch runs with and hands to the next one.
    switch ($Name) {
        'long1' {
            return @{ Name = $Name; Modules = $ModdedModules; ExpectMod = $true; Days = $LongDaysInYear
                LoadSave = ''; AgesIn = ''; SaveAs = $savePrefix + 'long1'; AgesOut = (Join-Path $runDir 'ages_long1.json')
                About = 'with the mod: new campaign, one game day, save, reload' }
        }
        'vanilla' {
            return @{ Name = $Name; Modules = $VanillaModules; ExpectMod = $false; Days = $VanillaDaysInYear
                LoadSave = $savePrefix + 'long1'; AgesIn = (Join-Path $runDir 'ages_long1.json')
                SaveAs = $savePrefix + 'vanilla'; AgesOut = (Join-Path $runDir 'ages_vanilla.json')
                About = 'without the mod: load the save of long1, one game day, save, reload' }
        }
        'long2' {
            return @{ Name = $Name; Modules = $ModdedModules; ExpectMod = $true; Days = $LongDaysInYear
                LoadSave = $savePrefix + 'vanilla'; AgesIn = (Join-Path $runDir 'ages_vanilla.json')
                SaveAs = $savePrefix + 'long2'; AgesOut = (Join-Path $runDir 'ages_long2.json')
                About = 'with the mod again: load the vanilla save, one game day, save, reload' }
        }
    }
    Stop-Harness 2 "Unknown phase '$Name' (use long1, vanilla, long2)"
}

function Invoke-Phase($Plan) {
    # One launch. Returns @{ Exit = 0|1|2; Verdict = text }.
    $phaseDir = Join-Path $runDir $Plan.Name
    $jobFile = Join-Path $phaseDir 'job.txt'
    $resultFile = Join-Path $phaseDir 'results.jsonl'
    $doneFile = Join-Path $phaseDir 'done.txt'
    $argsLine = '/singleplayer _MODULES_*' + ($Plan.Modules -join '*') + '*_MODULES_'
    $jobLines = @(
        "run_id=$runId"
        "phase=$($Plan.Name)"
        "result_file=$resultFile"
        "done_file=$doneFile"
        "tests=$($testList -join ',')"
        "timeout_s=$gameTimeoutSeconds"
        "expect_mod=$(if ($Plan.ExpectMod) { 'true' } else { 'false' })"
        "expect_days_in_year=$($Plan.Days)"
        "load_save=$($Plan.LoadSave)"
        "ages_in=$($Plan.AgesIn)"
        "save_as=$($Plan.SaveAs)"
        "ages_out=$($Plan.AgesOut)"
        "profile=$Profile"
        "expect_mode=$Mode"
        "rules_variant=$Rules"
        "vanilla_days_in_year=$VanillaDaysInYear"
        "vanilla_days_in_week=$(if ($Fast) { 3 } else { 7 })"
        "acceleration=$(if ($Fast) { 'fast' } else { 'default' })"
        "expect_assemblies=$ExpectAssemblies"
        "expect_start_date=$startDate"
        "expect_fast_forward=$(if ($Plan.ExpectMod) { $fastForward } else { 4 })"
        "days_to_new_year=$daysToNewYear"
    )

    Write-Host ''
    Write-Step "=== phase $($Plan.Name): $($Plan.About) ===" 'Cyan'
    if ($DryRun) {
        Write-Plan "write $jobFile`:"
        $jobLines | ForEach-Object { Write-Host "    $_" }
        Write-Plan "launch $gameExe (working dir $gameBin)"
        Write-Plan "  args $argsLine"
        Write-Plan "  env  WARBANDDATETIME_TEST_JOB=$jobFile"
        Write-Plan "wait for $doneFile, process exit, or $timeoutSeconds s (in-game global timeout $gameTimeoutSeconds s); then $GraceAfterDoneSeconds s grace to quit"
        Write-Plan "collect results and the launch's rgl_log, rgl_log_errors, watchdog_log and new crash dumps into $phaseDir"
        return @{ Exit = 0; Verdict = 'DRY RUN' }
    }

    New-Item -ItemType Directory -Path $phaseDir -Force | Out-Null
    [IO.File]::WriteAllLines($jobFile, [string[]]$jobLines, (New-Object System.Text.UTF8Encoding($false)))
    if ($Plan.LoadSave -and -not (Test-Path -LiteralPath (Join-Path $saveDir ($Plan.LoadSave + '.sav')))) {
        return @{ Exit = 2; Verdict = "INCOMPLETE (save $($Plan.LoadSave).sav of the previous phase is missing)" }
    }

    $logsBefore = @{}
    Get-ChildItem -LiteralPath $logDir -File -ErrorAction SilentlyContinue | ForEach-Object { $logsBefore[$_.Name] = $_.LastWriteTimeUtc }
    $crashesBefore = @(Get-ChildItem -LiteralPath $crashDir -ErrorAction SilentlyContinue | ForEach-Object { $_.Name })

    # The engine asks "enable safe mode?" in a modal dialog when the previous session did not exit cleanly
    # (engine_config.txt safely_exited = 0), which would block an unattended launch. The file is already backed up and
    # is restored after the run.
    Set-ConfigValue $engineConfig 'safely_exited' ' = ' '1'

    $psi = New-Object System.Diagnostics.ProcessStartInfo($gameExe, $argsLine)
    $psi.WorkingDirectory = $gameBin       # the starter loads TaleWorlds.DotNet.dll by relative path
    $psi.UseShellExecute = $false
    $psi.EnvironmentVariables['WARBANDDATETIME_TEST_JOB'] = $jobFile
    $script:launchedAt = Get-Date
    $script:process = [System.Diagnostics.Process]::Start($psi)
    Write-Step "launched Bannerlord.exe pid $($process.Id): $argsLine" 'Cyan'

    # --- wait ---
    $timedOut = $false
    $killedAfterDone = $false
    $deadline = $launchedAt.AddSeconds($timeoutSeconds)
    $lastNote = Get-Date
    while (-not $process.HasExited -and -not (Test-Path -LiteralPath $doneFile) -and (Get-Date) -lt $deadline) {
        Start-Sleep -Seconds 2
        if (((Get-Date) - $lastNote).TotalSeconds -ge 60) {
            $lines = if (Test-Path -LiteralPath $resultFile) { @(Get-Content -LiteralPath $resultFile).Count } else { 0 }
            Write-Step ("running {0:N0} s, {1} result line(s)" -f ((Get-Date) - $launchedAt).TotalSeconds, $lines)
            $lastNote = Get-Date
        }
    }
    if (Test-Path -LiteralPath $doneFile) {
        Write-Step "done marker: $((Get-Content -LiteralPath $doneFile -Raw).Trim())"
        if (-not $process.WaitForExit($GraceAfterDoneSeconds * 1000)) {
            $killedAfterDone = $true
            Stop-GameProcesses "no exit $GraceAfterDoneSeconds s after the done marker" | Out-Null
        }
    }
    elseif (-not $process.HasExited) {
        $timedOut = $true
        Write-Step "timeout after $timeoutSeconds s" 'Red'
        Stop-GameProcesses 'timeout' | Out-Null
    }
    $process.WaitForExit(15000) | Out-Null
    # The watchdog outlives the game for a moment; give it time, then stop it if it lingers.
    $wdDeadline = (Get-Date).AddSeconds(20)
    while (@(Get-GameProcesses | Where-Object { Test-StartedByThisRun $_ }) -and (Get-Date) -lt $wdDeadline) { Start-Sleep -Seconds 1 }
    if (@(Get-GameProcesses | Where-Object { Test-StartedByThisRun $_ })) { Stop-GameProcesses 'still running after the game exited' | Out-Null }
    Write-Step ("game ended after {0:N0} s" -f ((Get-Date) - $launchedAt).TotalSeconds)

    # --- collect ---
    $pidNames = @("rgl_log_$($process.Id).txt", "rgl_log_errors_$($process.Id).txt", "watchdog_log_$($process.Id).txt")
    $newLogs = @(Get-ChildItem -LiteralPath $logDir -File -ErrorAction SilentlyContinue | Where-Object {
            ($pidNames -contains $_.Name) -or (
                $_.Name -match '^(rgl_log_|rgl_log_errors_|watchdog_log_|starter_log)' -and
                (-not $logsBefore.ContainsKey($_.Name) -or $_.LastWriteTimeUtc -gt $logsBefore[$_.Name]))
        })
    foreach ($log in $newLogs) { Copy-Item -LiteralPath $log.FullName -Destination $phaseDir -Force }
    Write-Step "copied logs: $(if ($newLogs) { ($newLogs.Name -join ' ') } else { 'none' })"
    $newCrashes = @(Get-ChildItem -LiteralPath $crashDir -ErrorAction SilentlyContinue | Where-Object { $crashesBefore -notcontains $_.Name })
    if ($newCrashes) {
        $crashOut = Join-Path $phaseDir 'crashes'
        New-Item -ItemType Directory -Path $crashOut -Force | Out-Null
        foreach ($c in $newCrashes) { Copy-Item -LiteralPath $c.FullName -Destination $crashOut -Recurse -Force }
        Write-Step "new crash entries: $($newCrashes.Name -join ' ')" 'Red'
    }

    # --- summary and verdict ---
    $rows = Read-Results $resultFile
    Write-Host ''
    Write-Host "=== Results (phase $($Plan.Name), run $runId) ===" -ForegroundColor Cyan
    $summaryRow = $null
    foreach ($r in $rows) {
        switch ($r.event) {
            'result' {
                $tag = if ($r.pass) { 'PASS' } else { 'FAIL' }
                $color = if ($r.pass) { 'Green' } else { 'Red' }
                $case = if ($r.case) { " / $($r.case)" } else { '' }
                Write-Host ("  {0}  {1}{2}: expected {3}, actual {4}" -f $tag, $r.test, $case, (Format-Value $r.expected), (Format-Value $r.actual)) -ForegroundColor $color
            }
            'fail' {
                Write-Host ("  FAIL  {0} step {1}: {2}" -f $r.test, $r.step, $r.msg) -ForegroundColor Red
                if ($r.exception) { Write-Host ("        {0}" -f (($r.exception -split "`n")[0])) -ForegroundColor DarkRed }
            }
            'summary' { $summaryRow = $r }
            'unparsed' { Write-Host ("  ????  line {0} is not JSON: {1}" -f $r.line, $r.text) -ForegroundColor Yellow }
            'info' { Write-Host ("  info  {0} / {1}: {2}" -f $r.test, $r.case, (Format-Value $r.value)) -ForegroundColor DarkGray }
            default { }
        }
    }
    $doneText = if (Test-Path -LiteralPath $doneFile) { (Get-Content -LiteralPath $doneFile -Raw).Trim() } else { $null }
    $failLines = @($rows | Where-Object { $_.event -eq 'fail' -or ($_.event -eq 'result' -and -not $_.pass) }).Count

    $reasons = @()
    if ($timedOut) { $reasons += 'timeout' }
    if ($newCrashes) { $reasons += 'crash dump' }
    if (-not (Test-Path -LiteralPath $resultFile)) { $reasons += 'no result file' }
    if (-not $doneText) { $reasons += 'no done marker' }
    if (-not $summaryRow) { $reasons += 'no summary line' }
    if ($reasons) { $code = 2; $verdict = 'INCOMPLETE (' + ($reasons -join ', ') + ')' }
    elseif ([int]$summaryRow.failed -gt 0 -or $doneText -ne 'PASS' -or $failLines -gt 0) { $code = 1; $verdict = 'FAIL' }
    else { $code = 0; $verdict = 'PASS' }
    if ($killedAfterDone) { Write-Warn 'the game did not quit by itself after the done marker and was stopped' }
    $passed = if ($summaryRow) { $summaryRow.passed } else { '?' }
    $failed = if ($summaryRow) { $summaryRow.failed } else { '?' }
    Write-Step ("phase {0}: {1}, tests passed {2}, failed {3}" -f $Plan.Name, $verdict, $passed, $failed) $(if ($code -eq 0) { 'Green' } else { 'Red' })
    @(
        "run_id=$runId", "phase=$($Plan.Name)", "tests=$($testList -join ',')", "pid=$($process.Id)", "args=$argsLine",
        "timed_out=$timedOut", "killed_after_done=$killedAfterDone", "crashes=$($newCrashes.Name -join ' ')",
        "passed=$passed", "failed=$failed", "done=$doneText", "verdict=$verdict", "exit_code=$code"
    ) | Set-Content -LiteralPath (Join-Path $phaseDir 'summary.txt') -Encoding ascii
    return @{ Exit = $code; Verdict = $verdict }
}

function Remove-RunSaves {
    # Only files of this run: the name must start with the run's own prefix and sit directly in the save folder.
    $own = @(Get-ChildItem -LiteralPath $saveDir -File -ErrorAction SilentlyContinue |
        Where-Object { $_.Name.StartsWith($savePrefix, [StringComparison]::Ordinal) -and $_.Extension -eq '.sav' })
    if (-not $own) { return }
    if ($KeepSaves) { Write-Step "kept test saves (-KeepSaves): $($own.Name -join ' ')"; return }
    foreach ($f in $own) {
        if (-not (Test-UnderPath $f.FullName $saveDir)) { continue }
        try { Remove-Item -LiteralPath $f.FullName -Force -ErrorAction Stop; Write-Step "removed test save $($f.Name)" }
        catch { Write-Warn "could not remove test save $($f.FullName): $($_.Exception.Message)" }
    }
}

# --- main -----------------------------------------------------------------------------------------
$exitCode = 2
$process = $null
$configsTouched = $false
$launchedAt = $null
$testList = Split-List $Tests
if ($testList.Count -eq 0) { $testList = @('all') }
$phaseList = Split-List $Phases
$timeoutSeconds = $TimeoutMinutes * 60
# The in-game global timeout must fire before this script kills the game, so a hung run still writes its summary and
# done marker: reserve 240 s for the teardown, but never less than half of the budget.
$TeardownReserveSeconds = 240
$gameTimeoutSeconds = [Math]::Max([int][Math]::Floor($timeoutSeconds / 2), $timeoutSeconds - $TeardownReserveSeconds)
$testModDeployed = $false
$phaseResults = @()

try {
    # --- leftover from a runner that died without its finally block ------------------------------
    if (Test-Path -LiteralPath $pendingMarker) {
        $pendingRun = (Get-Content -LiteralPath $pendingMarker -Raw).Trim()
        if ($RestorePending -and -not $DryRun) {
            $bannerlordBackup = Join-Path $pendingRun 'BannerlordConfig.backup.txt'
            $engineBackup = Join-Path $pendingRun 'engine_config.backup.txt'
            if (Get-GameProcesses) { Stop-Harness 2 'Bannerlord is running; close it before restoring the configs.' }
            if (Restore-Configs) { Write-Step "restored configs from $pendingRun" 'Green'; exit 0 }
            exit 2
        }
        Stop-Harness 2 ("A previous run did not restore the configs (backups in $pendingRun). " +
            'Run again with -RestorePending, or copy the two *.backup.txt files back by hand and delete ' + $pendingMarker)
    }
    elseif ($RestorePending) { Write-Step 'nothing to restore'; exit 0 }

    if ($DryRun) { Write-Step 'DRY RUN: no file is written, nothing is built, deployed or launched.' 'Yellow' }
    Write-Step "mode $Mode, profile $Profile, phases [$($phaseList -join ',')], tests [$($testList -join ',')], timeout $TimeoutMinutes min per phase, game $GameDir"

    # The year length the mod phases must show, from the config that gets deployed.
    $cfg = Get-Content -LiteralPath $modConfig -Raw | ConvertFrom-Json
    # Days in a year per mode: normal acceleration, Fast acceleration (DateTimeConfig.ShapeFor).
    $modeDays = @{ 'fun' = @(168, 48); 'canonical' = @(364, 96) }[$Mode]
    $longDays = $(if ($Fast) { $modeDays[1] } else { $modeDays[0] })
    # Where a new campaign starts (docs/RESEARCH.md sections 20.4, 21.2). Known for the shipped year lengths only.
    $known = @{
        364 = @('17 May 1084 AD', 228)      # canonical
        96  = @('7 March 1084 AD', 74)      # canonical, Fast acceleration
        168 = @('8 April 1084 AD', 119)     # fun
        48  = @('3 April 1084 AD', 34)      # fun, Fast acceleration
    }
    if (-not $known.ContainsKey($longDays)) { Stop-Harness 2 "No expected start date for a $longDays-day year; add it to the runner script." }
    $startDate = $known[$longDays][0]
    $daysToNewYear = $known[$longDays][1]
    # Fast-forward multiplier the mod must set: vanilla 4 scaled with the year, limited by maxFastForward.
    $fastForward = 4
    if ($cfg.scaleFastForward) { $fastForward = [Math]::Max(4, [Math]::Min([double]$cfg.maxFastForward, 4.0 * $longDays / $VanillaDaysInYear)) }
    if (-not $cfg.longYear -or $longDays -eq $VanillaDaysInYear) {
        Stop-Harness 2 "Module\warbanddatetime.json does not enable a long year ($longDays days); the phases would have nothing to compare."
    }
    $plans = @($phaseList | ForEach-Object { Get-PhasePlan $_ $longDays })

    # --- 1. unit tests and build ------------------------------------------------------------------
    $dotnetSteps = @()
    if (-not $SkipUnitTests) {
        $dotnetSteps += , @('unit tests', @('test', $unitTestProject, '-c', $Configuration, '--nologo', "-p:GameDir=$GameDir"))
    }
    if (-not $SkipBuild) {
        $dotnetSteps += , @('build WarbandDateTime', @('build', $modProject, '-c', $Configuration, '--nologo', "-p:GameDir=$GameDir"))
        $dotnetSteps += , @('build WarbandDateTimeTests', @('build', $testModProject, '-c', $Configuration, '--nologo', "-p:GameDir=$GameDir"))
    }
    foreach ($s in $dotnetSteps) {
        $label = $s[0]; $dotnetArgs = $s[1]
        if ($DryRun) { Write-Plan "$label`: dotnet $($dotnetArgs -join ' ')"; continue }
        if (-not (Test-Path -LiteralPath $dotnetArgs[1])) { Stop-Harness 3 "$label`: project not found: $($dotnetArgs[1])" }
        Write-Step "$label`: dotnet $($dotnetArgs -join ' ')" 'Cyan'
        & dotnet @dotnetArgs
        if ($LASTEXITCODE -ne 0) { Stop-Harness 3 "$label failed (dotnet exit code $LASTEXITCODE)" }
    }
    if ($SkipUnitTests) { Write-Step 'unit tests skipped (-SkipUnitTests)' }
    if ($SkipBuild) { Write-Step 'build skipped (-SkipBuild)' }
    foreach ($dll in $modDll, $testModDll) {
        if (Test-Path -LiteralPath $dll) { Write-Step "built: $dll ($((Get-Item -LiteralPath $dll).LastWriteTime.ToString('s')))" }
        elseif ($DryRun) { Write-Warn "not built yet: $dll" }
        else { Stop-Harness 3 "Built DLL not found: $dll" }
    }

    # --- 2. preflight (before the deploy, so nothing is copied while the game holds the DLLs) ------
    if (-not (Test-Path -LiteralPath $gameExe)) { Stop-Harness 2 "Bannerlord.exe not found: $gameExe (pass -GameDir)" }
    $running = @(Get-Process -Name 'Bannerlord*', 'TaleWorlds.MountAndBlade.Launcher*' -ErrorAction SilentlyContinue)
    if ($running) {
        $msg = 'Bannerlord is running (' + (($running | ForEach-Object { "$($_.ProcessName) pid $($_.Id)" }) -join ', ') + '); close it first. Never run while the user is playing.'
        if ($DryRun) { Write-Warn $msg } else { Stop-Harness 2 $msg }
    }
    else { Write-Step 'preflight: no Bannerlord process running' }
    if (-not (Get-Process -Name 'steam' -ErrorAction SilentlyContinue)) {
        # Workshop modules are found only through the Steam platform services.
        $msg = 'Steam is not running; start it (offline mode is fine). Workshop modules such as Harmony are not found without it.'
        if ($DryRun) { Write-Warn $msg } else { Stop-Harness 2 $msg }
    }
    else { Write-Step 'preflight: Steam is running' }
    $harmonyVersion = Get-SubModuleVersion (Join-Path $workshopDir "$HarmonyWorkshopId\SubModule.xml")
    if (-not $harmonyVersion) { Stop-Harness 2 "Bannerlord.Harmony not found in the workshop folder ($workshopDir\$HarmonyWorkshopId). Subscribe to it." }
    Write-Step "preflight: Bannerlord.Harmony v$harmonyVersion (workshop $HarmonyWorkshopId)"
    foreach ($f in $bannerlordConfig, $engineConfig) {
        if (-not (Test-Path -LiteralPath $f)) { Stop-Harness 2 "Config file not found: $f" }
    }
    if (-not (Test-Path -LiteralPath $saveDir -PathType Container)) { Stop-Harness 2 "Save folder not found: $saveDir" }

    # --- 3. run folder ------------------------------------------------------------------------------
    if ($DryRun) { Write-Plan "create run folder $runDir" }
    else {
        New-Item -ItemType Directory -Path $runDir -Force | Out-Null
        $script:harnessLog = Join-Path $runDir 'harness.log'
        Write-Step "run folder $runDir"
    }

    # --- 4. deploy ----------------------------------------------------------------------------------
    Assert-OwnModuleTarget $modTarget
    Assert-OwnModuleTarget $testModTarget
    if ($DryRun) {
        Write-Plan "deploy $modSource -> $modTarget (replace, retry up to $DeployRetrySeconds s)"
        Write-Plan "deploy $testModSource -> $testModTarget (replace, retry up to $DeployRetrySeconds s)"
    }
    else {
        Copy-ModuleFolder $modSource $modTarget
        $deployedConfig = Join-Path $modTarget 'warbanddatetime.json'
        $cfg.mode = $Mode
        if ($Rules -eq 'calendar') {
            $cfg.rules.scalePregnancyChance = $false
            $cfg.rules.pregnancyMonths = 0
            foreach ($policy in 'tournaments', 'persuasionRetry', 'tradeAgreement', 'storyTimeLimit') { $cfg.rules.$policy = 'calendar' }
        }
        [IO.File]::WriteAllText($deployedConfig, ($cfg | ConvertTo-Json -Depth 5), (New-Object System.Text.UTF8Encoding($false)))
        Write-Step "deployed $modTarget"
        $testModDeployed = $true       # set before the copy: a half-finished copy must be cleaned up too
        Copy-ModuleFolder $testModSource $testModTarget
        Write-Step "deployed $testModTarget"
    }

    # --- 5. config (always restored in finally) ----------------------------------------------------
    $oldAutosave = Get-ConfigValue $bannerlordConfig 'AutoSaveInterval'
    $oldDisplay = Get-ConfigValue $engineConfig 'display_mode'
    $oldSafe = Get-ConfigValue $engineConfig 'safely_exited'
    if ($DryRun) {
        Write-Plan "back up $bannerlordConfig -> $bannerlordBackup"
        Write-Plan "back up $engineConfig -> $engineBackup"
        Write-Plan "set AutoSaveInterval=-1 (now $oldAutosave) and display_mode = 1 (now $oldDisplay); safely_exited is $oldSafe"
        Write-Plan 'restore both files from the backups in finally (after any kill), then remove pending-restore marker'
    }
    else {
        Copy-Item -LiteralPath $bannerlordConfig -Destination $bannerlordBackup -Force
        Copy-Item -LiteralPath $engineConfig -Destination $engineBackup -Force
        Set-Content -LiteralPath $pendingMarker -Value $runDir -Encoding ascii
        $configsTouched = $true
        if ($oldSafe -ne '1') { Write-Warn "safely_exited is '$oldSafe' before the run; the backup keeps that value." }
        # Mandatory: an autosave would overwrite the user's autosave slots; -1 disables it.
        Set-ConfigValue $bannerlordConfig 'AutoSaveInterval' '=' '-1'
        Set-ConfigValue $engineConfig 'display_mode' ' = ' '1'
        $newAutosave = Get-ConfigValue $bannerlordConfig 'AutoSaveInterval'
        if ($newAutosave -ne '-1') { Stop-Harness 2 "AutoSaveInterval reads '$newAutosave' after the edit, not -1; refusing to launch (autosave would overwrite the user's slots)." }
        Write-Step "config: AutoSaveInterval=-1 (was $oldAutosave), display_mode = 1 (was $oldDisplay); backups in run folder"
    }

    # --- 6. phases ----------------------------------------------------------------------------------
    $exitCode = 0
    foreach ($plan in $plans) {
        if ($exitCode -ne 0) {
            # A later phase loads the save of the one before it; without a clean pass there is nothing sound to load.
            $phaseResults += "$($plan.Name)=NOT RUN"
            Write-Step "phase $($plan.Name): not run, an earlier phase did not pass" 'Yellow'
            continue
        }
        $r = @(Invoke-Phase $plan)[-1]     # the last output is the result; anything else is stray pipeline output
        $phaseResults += "$($plan.Name)=$($r.Verdict)"
        if ($r.Exit -gt $exitCode) { $exitCode = $r.Exit }
    }
    if ($DryRun) {
        Write-Plan "delete $saveDir\$savePrefix*.sav (unless -KeepSaves)"
        if ($KeepTestModule) { Write-Plan "keep $testModTarget (-KeepTestModule)" } else { Write-Plan "remove $testModTarget" }
        Stop-Harness 0 'dry run complete'
    }

    Write-Host ''
    Write-Step ("verdict: {0}; exit code {1}; run folder {2}" -f ($phaseResults -join ', '), $exitCode, $runDir) $(if ($exitCode -eq 0) { 'Green' } else { 'Red' })
    @("run_id=$runId", "phases=$($phaseResults -join '; ')", "exit_code=$exitCode") |
        Set-Content -LiteralPath (Join-Path $runDir 'summary.txt') -Encoding ascii
}
catch {
    $code = $_.Exception.Data['DateTestExit']
    if ($null -ne $code) { $exitCode = [int]$code } else { $exitCode = 2 }
    if ($exitCode -eq 0) { Write-Step $_.Exception.Message 'Green' }
    else { Write-Step "ERROR: $($_.Exception.Message) (exit code $exitCode)" 'Red' }
}
finally {
    if (-not $DryRun) {
        # Each part has its own try/catch so one failure never skips the config restore or the cleanup.
        # Ctrl+C or an error while the game runs: stop it first, otherwise it could rewrite the configs on exit.
        $gameGone = $true
        try {
            if ($launchedAt -and (Test-OwnGameAlive)) { $gameGone = Stop-GameProcesses 'runner interrupted' }
            if (-not $gameGone) {
                Write-Host 'ERROR: a game process of this run is still alive after the kill attempt.' -ForegroundColor Red
                $exitCode = 2
            }
        }
        catch { $gameGone = $false; $exitCode = 2; Write-Host "ERROR: stopping the game failed: $($_.Exception.Message)" -ForegroundColor Red }
        try {
            if ($configsTouched) {
                if (-not (Restore-Configs -KeepMarker:(-not $gameGone))) { $exitCode = 2 }
            }
        }
        catch {
            $exitCode = 2
            Write-Host "ERROR: config restore failed: $($_.Exception.Message). Backups: $bannerlordBackup, $engineBackup; marker $pendingMarker kept." -ForegroundColor Red
        }
        try {
            # The run may have written a test mode or test rule values into the deployed settings file. The module
            # stays installed, so put the repository's file back: the game must not be left with test settings.
            $deployed = Join-Path $modTarget 'warbanddatetime.json'
            if ($testModDeployed -and (Test-Path -LiteralPath $deployed)) {
                Copy-Item -LiteralPath $modConfig -Destination $deployed -Force -ErrorAction Stop
                Write-Step "restored the default settings file in $modTarget"
            }
        }
        catch { Write-Host "WARNING: could not restore $modTarget\warbanddatetime.json; run deploy.ps1 -Force. $($_.Exception.Message)" -ForegroundColor Yellow }
        try { if ($launchedAt) { Remove-RunSaves } }
        catch { Write-Host "WARNING: test save cleanup failed: $($_.Exception.Message)" -ForegroundColor Yellow }
        try {
            if ($testModDeployed) {
                if ($KeepTestModule) { Write-Step "kept $testModTarget (-KeepTestModule)" }
                else { Remove-TestModule }
            }
        }
        catch { Write-Host "WARNING: test module cleanup failed: $($_.Exception.Message)" -ForegroundColor Yellow }
    }
}
exit $exitCode
