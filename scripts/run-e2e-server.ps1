$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$webRoot = Join-Path $repoRoot 'src\storyboard-studio-web'
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$testData = Join-Path $tempRoot ("storyboard-studio-e2e-{0}" -f [Guid]::NewGuid().ToString('N'))
$resolvedTestData = [IO.Path]::GetFullPath($testData)

if (-not $resolvedTestData.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase) -or
    -not (Split-Path -Leaf $resolvedTestData).StartsWith('storyboard-studio-e2e-', [StringComparison]::OrdinalIgnoreCase)) {
    throw "Refusing to use an unexpected E2E data path: $resolvedTestData"
}

New-Item -ItemType Directory -Path $resolvedTestData | Out-Null

# wwwroot is intentionally ignored and absent from a clean checkout. Build the
# exact browser bundle this server will host so Playwright can never pass
# against a stale artifact left by a developer's earlier run.
Push-Location $webRoot
try {
    npm run build
    if ($LASTEXITCODE -ne 0) { throw "E2E frontend build failed with exit code $LASTEXITCODE." }
}
finally { Pop-Location }

$testPort = 5180
if ($env:STUDIO_E2E_PORT -and (-not [int]::TryParse($env:STUDIO_E2E_PORT, [ref]$testPort) -or $testPort -lt 1024 -or $testPort -gt 65535)) {
    throw 'STUDIO_E2E_PORT must be an integer between 1024 and 65535.'
}
$env:Urls = "http://127.0.0.1:$testPort"
$env:Studio__DataRoot = $resolvedTestData
$env:Integrations__ComfyUi__Endpoint = 'http://127.0.0.1:1'
$env:Integrations__ComfyUi__SubmissionEnabled = 'false'
$env:Integrations__ComfyUi__VideoSubmissionEnabled = 'false'
$env:YuE2__Enabled = 'false'
$env:Integrations__OpenAI__SubmissionEnabled = 'false'
# Meta Muse Video 2 is a hosted, paid route. Journeys point it at a loopback
# stand-in that the V01b journey starts on 5185 itself, so no journey can reach
# Meta. It stays off until a journey switches it on and saves a test key.
$env:Integrations__Meta__Endpoint = 'http://127.0.0.1:5185/'
$env:Integrations__Meta__AllowCustomEndpoint = 'true'
$env:Integrations__Meta__PollIntervalMilliseconds = '250'
# Browser journeys mock every Codex request. Point the service at an absent
# executable so no journey can reach a developer's signed-in Codex CLI, even
# one that switches on one-click Codex images in Production setup.
$env:Integrations__Codex__Executable = (Join-Path $resolvedTestData 'codex-disabled-for-e2e.exe')
# Model generation is proved against a controlled worker rather than a GPU: the
# real gateway, the real process boundary and the real import, with a known GLB.
$compilerStub = if ($env:OS -eq 'Windows_NT') { 'e2e-compiler-stub.cmd' } else { 'e2e-compiler-stub.sh' }
$env:Integrations__ReferenceAssetCompiler__Executable = (Join-Path $PSScriptRoot $compilerStub)
$env:Integrations__ReferenceAssetCompiler__SubmissionEnabled = 'true'
# The old humanoid-a skeleton is explicitly a deterministic fixture. Product
# runtime reads the compiler checkout's profiles instead of carrying this copy.
$env:Integrations__ReferenceAssetCompiler__SkeletonProfilePath = (Join-Path $repoRoot 'tests\fixtures\rig-profiles')
# A journey never looks for, or starts, a developer's real Blender: the stand-in
# compiler needs none. Naming an absent one also exercises how a Blender that
# was set but does not answer is reported, exactly as a mistyped path would be.
$env:Integrations__ReferenceAssetCompiler__BlenderPath = (Join-Path $resolvedTestData 'blender-absent-for-e2e')
# One shipping destination, inside this run's own throwaway data root, so the
# ship-to-game journey writes a real bundle and reads it back from disk.
$gameImport = Join-Path $resolvedTestData 'game-import'
New-Item -ItemType Directory -Path $gameImport | Out-Null
$env:Integrations__Shipping__Targets__0__Name = 'E2E game'
$env:Integrations__Shipping__Targets__0__Path = $gameImport

$stopFile = $env:STUDIO_E2E_STOP_FILE
if ([string]::IsNullOrWhiteSpace($stopFile)) {
    throw 'STUDIO_E2E_STOP_FILE is required so the test server can shut down cleanly.'
}

$resolvedStopFile = [IO.Path]::GetFullPath($stopFile)
if (-not $resolvedStopFile.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase) -or
    -not (Split-Path -Leaf $resolvedStopFile).StartsWith('storyboard-studio-e2e-', [StringComparison]::OrdinalIgnoreCase)) {
    throw "Refusing to use an unexpected E2E stop path: $resolvedStopFile"
}

if (Test-Path -LiteralPath $resolvedStopFile) {
    Remove-Item -LiteralPath $resolvedStopFile -Force
}

$apiProject = Join-Path $repoRoot 'src\StoryboardStudio.Api\StoryboardStudio.Api.csproj'
$apiRoot = Split-Path -Parent $apiProject

# Build in this process, then launch the resulting DLL as an owned child. On
# Windows, Playwright cannot reliably terminate a PowerShell/dotnet process
# tree in restricted environments; the sentinel lets this script stop its own
# child and return before Playwright performs its fallback teardown.
# A running artist-facing app may own the ordinary Debug DLLs. Tests get their
# own binaries as well as their own data; no need to evict the butler upstairs.
$testAppRoot = Join-Path $resolvedTestData 'app'
dotnet build $apiProject --no-restore --verbosity minimal -t:Rebuild --output $testAppRoot
if ($LASTEXITCODE -ne 0) { throw "E2E API build failed with exit code $LASTEXITCODE." }

$apiDll = Join-Path $testAppRoot 'Framewright.dll'
if (-not (Test-Path -LiteralPath $apiDll)) {
    throw "E2E API output was not found: $apiDll"
}

$startParameters = @{
    FilePath = 'dotnet'
    ArgumentList = @("`"$apiDll`"")
    WorkingDirectory = $apiRoot
    PassThru = $true
}
if ($env:OS -eq 'Windows_NT') {
    $startParameters['WindowStyle'] = 'Hidden'
}

$apiProcess = $null
$stopRequested = $false
try {
    $apiProcess = Start-Process @startParameters
    while (-not $apiProcess.HasExited) {
        if (Test-Path -LiteralPath $resolvedStopFile) {
            $stopRequested = $true
            Stop-Process -Id $apiProcess.Id -Force
            $apiProcess.WaitForExit()
            break
        }

        Start-Sleep -Milliseconds 100
    }

    if (-not $stopRequested -and $apiProcess.ExitCode -ne 0) {
        throw "E2E API exited early with code $($apiProcess.ExitCode)."
    }
}
finally {
    if ($null -ne $apiProcess -and -not $apiProcess.HasExited) {
        Stop-Process -Id $apiProcess.Id -Force
        $apiProcess.WaitForExit()
    }

    if (Test-Path -LiteralPath $resolvedTestData) {
        Remove-Item -LiteralPath $resolvedTestData -Recurse -Force
    }

    if (Test-Path -LiteralPath $resolvedStopFile) {
        Remove-Item -LiteralPath $resolvedStopFile -Force
    }
}
