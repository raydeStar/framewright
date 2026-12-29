<#
.SYNOPSIS
  A controlled stand-in for the Reference Asset Compiler, for browser journeys.

.DESCRIPTION
  M07 is proved with controlled worker output rather than GPU work: the point is
  the application's own behaviour, not the compiler's. This answers the two
  commands the studio actually sends, in exactly the shape the real `rac`
  answers them, so the journey exercises the real gateway, the real process
  boundary, the real job queue and the real model import -- with a known GLB
  instead of an hour of hardware.

  It is deliberately not clever. A stub that drifts from the real contract is
  worse than no stub, so it speaks the same JSON and writes the same receipt.
#>
param(
    # Everything the studio passed, in order. A stand-in has to accept the same
    # shape of command line the real compiler does.
    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]] $Arguments = @()
)

$arguments = @($Arguments)
$repoRoot = Split-Path -Parent $PSScriptRoot

# Stop at the first failure, the way the real compiler does. A stand-in that
# carried on past one answered "ok" with a receipt it had only half written --
# no views, no hashes -- and the studio delivered that as a finished candidate,
# so the journey timed out a minute later, far from the cause. Every failure
# leaves the way the compiler refuses: RAC_ERROR on stderr, exit 2.
$ErrorActionPreference = 'Stop'
trap {
    $message = "$_"
    if (-not $message.StartsWith('RAC_ERROR')) { $message = "RAC_ERROR the e2e stand-in failed: $message" }
    [Console]::Error.WriteLine($message)
    exit 2
}

# SHA-256 by .NET rather than Get-FileHash. Get-FileHash is a script function
# Windows PowerShell loads from its module path on first use, and a journey
# launched from PowerShell 7 hands that path to every child process: Windows
# PowerShell then finds PowerShell 7's Microsoft.PowerShell.Utility first,
# cannot load it, and has no Get-FileHash at all.
function Get-Sha256([string] $Path) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($sha.ComputeHash([IO.File]::ReadAllBytes($Path))) -replace '-', '').ToLowerInvariant() }
    finally { $sha.Dispose() }
}

function Read-Option {
    param([string] $Name)
    for ($index = 0; $index -lt $arguments.Count; $index++) {
        if ($arguments[$index] -eq $Name -and ($index + 1) -lt $arguments.Count) {
            return $arguments[$index + 1]
        }
    }
    return $null
}

if ($arguments -contains '--version') {
    Write-Output 'reference-asset-compiler 0.1.2 (e2e stand-in)'
    exit 0
}

if ($arguments.Count -ge 3 -and $arguments[0] -eq 'export-animations') {
    # The browser journey needs a real downloadable GLB. Keep its BIN payload
    # untouched while selecting the fixture's named JSON animations.
    $source = $arguments[1]
    $output = $arguments[2]
    $requested = @()
    for ($index = 3; $index -lt $arguments.Count; $index++) {
        if ($arguments[$index] -ne '--clip' -or $index + 1 -ge $arguments.Count) {
            Write-Error 'RAC_ERROR expected --clip NAME'
            exit 2
        }
        $requested += $arguments[++$index]
    }
    if ($source -eq $output -or (Test-Path -LiteralPath $output)) {
        Write-Error 'RAC_ERROR choose a fresh output path'
        exit 2
    }
    $bytes = [IO.File]::ReadAllBytes($source)
    if ($bytes.Length -lt 20 -or [BitConverter]::ToUInt32($bytes, 0) -ne 0x46546c67 -or
        [BitConverter]::ToUInt32($bytes, 8) -ne $bytes.Length) {
        Write-Error 'RAC_ERROR expected a complete GLB'
        exit 2
    }
    $jsonLength = [int][BitConverter]::ToUInt32($bytes, 12)
    $document = [Text.Encoding]::UTF8.GetString($bytes, 20, $jsonLength) | ConvertFrom-Json
    $available = @($document.animations | ForEach-Object { $_.name })
    if (@($requested | Select-Object -Unique).Count -ne $requested.Count -or
        @($requested | Where-Object { $_ -notin $available }).Count -gt 0) {
        Write-Error 'RAC_ERROR clips must be unique and present'
        exit 2
    }
    if ($requested.Count -eq 0) { $document.PSObject.Properties.Remove('animations') }
    else { $document.animations = @($document.animations | Where-Object { $_.name -in $requested }) }
    $json = [Text.Encoding]::UTF8.GetBytes(($document | ConvertTo-Json -Depth 100 -Compress))
    $padding = (4 - ($json.Length % 4)) % 4
    $remainderStart = 20 + $jsonLength
    $result = New-Object byte[] (20 + $json.Length + $padding + $bytes.Length - $remainderStart)
    [BitConverter]::GetBytes([uint32]0x46546c67).CopyTo($result, 0)
    [BitConverter]::GetBytes([uint32]2).CopyTo($result, 4)
    [BitConverter]::GetBytes([uint32]$result.Length).CopyTo($result, 8)
    [BitConverter]::GetBytes([uint32]($json.Length + $padding)).CopyTo($result, 12)
    [BitConverter]::GetBytes([uint32]0x4e4f534a).CopyTo($result, 16)
    $json.CopyTo($result, 20)
    for ($index = 0; $index -lt $padding; $index++) { $result[20 + $json.Length + $index] = 32 }
    [Array]::Copy($bytes, $remainderStart, $result, 20 + $json.Length + $padding, $bytes.Length - $remainderStart)
    [IO.File]::WriteAllBytes($output, $result)
    Write-Output (@{ output = $output; clips = $requested; bytes = $result.Length } | ConvertTo-Json -Compress)
    exit 0
}

if ($arguments.Count -ge 1 -and $arguments[0] -eq 'budget') {
    # The shape `rac budget` answers in, for the name and size it was given.
    # The numbers are a fixed stand-in: deciding them is the compiler's job,
    # and a journey only proves that the studio asks with the model's own name
    # and measured size, and shows the answer it gets.
    $name = $arguments | Where-Object { $_ -like '--name=*' } | Select-Object -First 1
    $dimsAt = [Array]::IndexOf($arguments, '--dims')
    if (-not $name -or $dimsAt -lt 0 -or ($dimsAt + 3) -ge $arguments.Count) {
        Write-Error 'RAC_ERROR budget needs --name and --dims X Y Z'
        exit 2
    }
    $dims = @($arguments[($dimsAt + 1)..($dimsAt + 3)] |
        ForEach-Object { [double]::Parse($_, [Globalization.CultureInfo]::InvariantCulture) })
    $decision = [ordered]@{
        schema        = 'reference-asset-compiler.triangle-budget.v1'
        name          = $name.Substring('--name='.Length)
        role          = 'prop'
        role_reason   = 'nothing in its name or notes marks it as anything but a prop'
        size_class    = 'medium'
        longest_m     = ($dims | Measure-Object -Maximum).Maximum
        triangle_budget = 5000
        maximum_p99_m = 0.004
        maximum_max_m = 0.016
        ladder        = @(5000, 7500, 11300)
        summary       = 'A medium prop: about 5,000 triangles.'
    }
    Write-Output ($decision | ConvertTo-Json -Depth 4)
    exit 0
}

if ($arguments.Count -ge 1 -and $arguments[0] -eq 'run-stage') {
    if ($arguments -contains '--list') {
        $report = [ordered]@{
            ok       = $true
            checkout = $repoRoot
            blender  = 'e2e-stand-in'
            legacy_root = 'e2e-stand-in'
            stages   = @(
                # Both steps of the route a reference image takes, because a
                # studio that can only do half of it cannot do any of it.
                [ordered]@{
                    stage     = 'geometry'
                    runner    = 'powershell'
                    summary   = 'Turn one reference image into a candidate mesh with Hunyuan3D. Needs a GPU.'
                    produces  = 'reference-asset-compiler.geometry-candidate.v1'
                    arguments = @('source', 'output', 'report')
                    options   = @('asset_name', 'seed', 'steps', 'octree_resolution', 'chunks')
                    available = $true
                    missing   = @()
                },
                [ordered]@{
                    stage     = 'stage-mesh'
                    runner    = 'blender'
                    summary   = 'Give a generated mesh its real size, as a .blend a reviewed stage can open.'
                    produces  = 'reference-asset-compiler.staged-mesh.v1'
                    arguments = @('source', 'output', 'report')
                    options   = @('size', 'size_adjust')
                    # A staged mesh is a .blend where everything else is glTF,
                    # and a stand-in that says otherwise is worse than none.
                    output_suffix = '.blend'
                    available = $true
                    missing   = @()
                    # The vocabulary belongs to the compiler, so the studio
                    # offers what it is told rather than keeping its own list.
                    sizes     = @(
                        [ordered]@{ size = 'ankle'; description = 'about ankle height'; metres = 0.068 },
                        [ordered]@{ size = 'knee'; description = 'about knee height'; metres = 0.499 },
                        [ordered]@{ size = 'waist'; description = 'about waist height'; metres = 1.05 },
                        [ordered]@{ size = 'head'; description = 'about as tall as a person'; metres = 1.75 }
                    )
                },
                [ordered]@{
                    stage     = 'remesh'
                    runner    = 'powershell'
                    summary   = 'Rebuild a generated surface on a uniform grid, then collapse it to a runtime budget.'
                    produces  = 'reference-asset-compiler.production-retopology-candidate.v1'
                    arguments = @('source', 'output', 'report')
                    options   = @('triangle_budget')
                    available = $true
                    missing   = @()
                },
                [ordered]@{
                    stage     = 'uv-unwrap'
                    runner    = 'powershell'
                    summary   = 'Unfold a mesh onto a map, moving no vertex, so it can be painted.'
                    produces  = 'reference-asset-compiler.texture-uv-transport.v1'
                    arguments = @('source', 'output', 'report')
                    options   = @('allow_triangulated_glb')
                    output_suffix = '.obj'
                    available = $true
                    missing   = @()
                },
                [ordered]@{
                    stage     = 'texture'
                    runner    = 'powershell'
                    summary   = 'Paint a UV-mapped mesh from its reference image.'
                    produces  = 'reference-asset-compiler.paint-validation.v1'
                    arguments = @('source', 'output', 'report')
                    options   = @('reference', 'views', 'resolution')
                    available = $true
                    missing   = @()
                },
                [ordered]@{
                    stage     = 'glass'
                    runner    = 'blender'
                    summary   = 'Give the faces painted a named colour a material that transmits.'
                    produces  = 'reference-asset-compiler.transparent-material.v1'
                    arguments = @('source', 'output', 'report')
                    options   = @('colour', 'transmission')
                    available = $true
                    missing   = @()
                    # Offered from the compiler's own table; the studio
                    # keeps no list of its own.
                    colours   = @(
                        [ordered]@{ colour = 'teal'; description = 'teal or cyan' },
                        [ordered]@{ colour = 'amber'; description = 'amber or orange' },
                        [ordered]@{ colour = 'blue'; description = 'blue' }
                    )
                },
                [ordered]@{
                    stage     = 'browser-payload'
                    runner    = 'blender'
                    summary   = 'Export the staged asset as a self-contained browser GLB, +Y up and metric.'
                    produces  = 'reference-asset-compiler.browser-payload.v1'
                    arguments = @('source', 'output', 'report')
                    options   = @('textures')
                    available = $true
                    missing   = @()
                },
                # The two stages a hero needs beyond the ordinary route, so the
                # studio offers the choice and the journey can exercise it.
                [ordered]@{
                    stage     = 'paint-head'
                    runner    = 'python'
                    summary   = 'Paint the head again on its own, at head scale, and lay it over the body paint.'
                    produces  = 'reference-asset-compiler.head-detail-paint.v1'
                    arguments = @('source', 'output', 'report')
                    options   = @('reference', 'views', 'resolution', 'atlas', 'head_from', 'feather')
                    available = $true
                    missing   = @()
                },
                # A hero prop's second paint, and the derivative route that
                # repaints a large library prop from its linked picture.
                [ordered]@{
                    stage     = 'paint-sections'
                    runner    = 'python'
                    summary   = 'Paint a large model again in sections of about half a metre and lay them over its first paint.'
                    produces  = 'reference-asset-compiler.section-detail-paint.v1'
                    arguments = @('source', 'output', 'report')
                    options   = @('reference', 'views', 'resolution', 'atlas', 'section', 'overlap', 'keep_tone', 'min_length', 'max_sections', 'min_free_vram')
                    available = $true
                    missing   = @()
                },
                # Fixed views and the humanoid rig, so the rig journey runs
                # the studio's real route with pictures a browser can show.
                [ordered]@{
                    stage     = 'review-views'
                    runner    = 'powershell'
                    summary   = 'Render the fixed views a person judges a model by.'
                    produces  = 'reference-asset-compiler.review-views.v1'
                    arguments = @('source', 'output', 'report')
                    options   = @('resolution')
                    # A directory, not a file: the compiler names no suffix.
                    output_suffix = ''
                    available = $true
                    missing   = @()
                },
                [ordered]@{
                    stage     = 'rig'
                    runner    = 'powershell'
                    summary   = 'Rig a prepared humanoid to the UE5 Manny browser skeleton, gate it, and render its pose suite.'
                    produces  = 'reference-asset-compiler.rig-candidate.v1'
                    arguments = @('source', 'output', 'report')
                    options   = @('joints')
                    accepts   = @('reference-asset-compiler.placed-joints.v1')
                    available = $true
                    missing   = @()
                },
                [ordered]@{
                    stage     = 'compress-textures'
                    runner    = 'python'
                    summary   = 'Re-encode a model textures, without touching anything else about it.'
                    produces  = 'reference-asset-compiler.compressed-textures.v1'
                    arguments = @('source', 'output', 'report')
                    options   = @('colour_size', 'data_size', 'quality', 'texture_format')
                    available = $true
                    missing   = @()
                },
                # P04: the two stages a motion candidate runs, named with the
                # request versions they read, as the real --list names them.
                [ordered]@{
                    stage     = 'animation-recipe'
                    runner    = 'python'
                    summary   = 'Bind one licensed animation library into the recipe interaction-candidate reads.'
                    produces  = 'reference-asset-compiler.animation-recipe-receipt.v1'
                    accepts   = @('reference-asset-compiler.animation-recipe-request.v1')
                    arguments = @('source', 'output', 'report')
                    options   = @()
                    available = $true
                    missing   = @()
                },
                [ordered]@{
                    stage     = 'interaction-candidate'
                    runner    = 'python'
                    summary   = 'Hold one effector on one anchor over a contact window, and measure it against the library clip.'
                    produces  = 'reference-asset-compiler.interaction-receipt.v1'
                    accepts   = @('reference-asset-compiler.interaction-request.v1')
                    arguments = @('source', 'output', 'report')
                    options   = @()
                    available = $true
                    missing   = @()
                },
                # G02: the stage that packages one approved candidate for a game engine.
                [ordered]@{
                    stage     = 'motion-package'
                    runner    = 'python'
                    summary   = 'Package one interaction candidate for a game engine: a rest-pose rig FBX, the clip as FBX and GLB, exact events, the contact and its weight curve, path-free receipts.'
                    produces  = 'reference-asset-compiler.motion-package-receipt.v1'
                    accepts   = @('reference-asset-compiler.motion-package-request.v1')
                    arguments = @('source', 'output', 'report')
                    options   = @()
                    available = $true
                    missing   = @()
                }
            )
        }
        # P04 · continuous performance: the stage that assembles a whole plan
        # into one clip. FRAMEWRIGHT_E2E_RAC_NO_SEQUENCE leaves it out, to prove
        # the studio falls back to the span that holds the contact and says so.
        if (-not $env:FRAMEWRIGHT_E2E_RAC_NO_SEQUENCE) {
            $sequence = [ordered]@{
                stage     = 'animation-sequence'
                runner    = 'python'
                summary   = 'Assemble a planned performance into one clip on the recipe grid, measuring every hand-over.'
                produces  = 'reference-asset-compiler.animation-sequence-receipt.v1'
                accepts   = @('reference-asset-compiler.animation-sequence-request.v1')
                arguments = @('source', 'output', 'report')
                options   = @()
                available = $true
                missing   = @()
            }
            $report.stages = @($report.stages[0..($report.stages.Count - 2)]) + @($sequence) + @($report.stages[-1])
        }
        Write-Output ($report | ConvertTo-Json -Depth 6)
        exit 0
    }

    $stage = $arguments[1]
    if ($stage -notin @('geometry', 'stage-mesh', 'remesh', 'uv-unwrap', 'texture', 'glass', 'browser-payload', 'paint-head', 'paint-sections', 'compress-textures', 'review-views', 'rig', 'animation-recipe', 'animation-sequence', 'interaction-candidate', 'motion-package')) {
        Write-Error "RAC_ERROR unknown stage: $stage"
        exit 2
    }
    $source = Read-Option '--source'
    $output = Read-Option '--output'
    $receipt = Read-Option '--report'
    # Opt-in host integration: the real reservation around a CPU-only worker.
    if ($stage -eq 'geometry' -and $env:FRAMEWRIGHT_TEST_RAC_GUARD -and $env:FRAMEWRIGHT_TEST_PYTHON) {
        $env:RAC_GPU_WAIT_FILE = "$receipt.gpu-wait"
        & $env:FRAMEWRIGHT_TEST_PYTHON $env:FRAMEWRIGHT_TEST_RAC_GUARD 0 $env:FRAMEWRIGHT_TEST_PYTHON --version | Out-Null
        if ($LASTEXITCODE -ne 0) { throw 'The controlled worker failed to acquire the GPU reservation.' }
    }
    if (-not $source -or -not $output -or -not $receipt) {
        Write-Error 'RAC_ERROR run-stage needs --source, --output and --report'
        exit 2
    }

    if ($stage -eq 'animation-sequence' -and $env:FRAMEWRIGHT_E2E_RAC_NO_SEQUENCE) {
        Write-Error "RAC_ERROR unknown stage: $stage"
        exit 2
    }
    if ($stage -in @('animation-recipe', 'animation-sequence', 'interaction-candidate', 'motion-package')) {
        # P04 and G02 · a motion candidate's stages and its package, in the shapes the real ones
        # answer: a refusal is ok=false with the compiler's own reason and exit
        # 1; a run writes its receipt beside its output and answers with it.
        # The numbers are fixed (P03's HALL-010 baseline and candidate), not a
        # solve: the journey proves what the studio does with them.
        $report = $receipt
        $utf8 = New-Object Text.UTF8Encoding $false
        $invariant = [Globalization.CultureInfo]::InvariantCulture
        function Write-JsonFile([string] $Path, $Value) {
            New-Item -ItemType Directory -Force -Path (Split-Path -Parent $Path) | Out-Null
            [IO.File]::WriteAllText($Path, ($Value | ConvertTo-Json -Depth 14), $utf8)
        }
        function Read-GlbDocument([string] $Path) {
            $bytes = [IO.File]::ReadAllBytes($Path)
            $jsonLength = [int][BitConverter]::ToUInt32($bytes, 12)
            return @{ Bytes = $bytes; Length = $jsonLength; Document = ([Text.Encoding]::UTF8.GetString($bytes, 20, $jsonLength) | ConvertFrom-Json) }
        }
        function Write-GlbDocument([string] $Path, $Glb, $Document) {
            # The same binary chunk under a rewritten JSON chunk.
            $json = [Text.Encoding]::UTF8.GetBytes(($Document | ConvertTo-Json -Depth 100 -Compress))
            $padding = (4 - ($json.Length % 4)) % 4
            $remainderStart = 20 + $Glb.Length
            $bytes = $Glb.Bytes
            $result = New-Object byte[] (20 + $json.Length + $padding + $bytes.Length - $remainderStart)
            [BitConverter]::GetBytes([uint32]0x46546c67).CopyTo($result, 0)
            [BitConverter]::GetBytes([uint32]2).CopyTo($result, 4)
            [BitConverter]::GetBytes([uint32]$result.Length).CopyTo($result, 8)
            [BitConverter]::GetBytes([uint32]($json.Length + $padding)).CopyTo($result, 12)
            [BitConverter]::GetBytes([uint32]0x4e4f534a).CopyTo($result, 16)
            $json.CopyTo($result, 20)
            for ($index = 0; $index -lt $padding; $index++) { $result[20 + $json.Length + $index] = 32 }
            [Array]::Copy($bytes, $remainderStart, $result, 20 + $json.Length + $padding, $bytes.Length - $remainderStart)
            New-Item -ItemType Directory -Force -Path (Split-Path -Parent $Path) | Out-Null
            [IO.File]::WriteAllBytes($Path, $result)
        }
        function Stop-Refused([string] $Reason) {
            Write-Output ([ordered]@{ ok = $false; schema = 'reference-asset-compiler.stage-run.v1'; stage = $stage; runner = 'python'
                blender = 'e2e-stand-in'; exit_code = 1; seconds = 0.1; error = $Reason } | ConvertTo-Json -Depth 4)
            exit 1
        }
        $request = [IO.File]::ReadAllText($source) | ConvertFrom-Json

        if ($stage -eq 'animation-recipe') {
            if ($request.schema -ne 'reference-asset-compiler.animation-recipe-request.v1') { Stop-Refused "expected an animation-recipe-request.v1, not $($request.schema)" }
            $libraryPath = [string]$request.library.path
            if (-not (Test-Path -LiteralPath $libraryPath)) { Stop-Refused "library $libraryPath was not found" }
            if ((Get-Sha256 $libraryPath) -ne ([string]$request.library.sha256).ToLowerInvariant()) { Stop-Refused 'library hash does not match the request' }
            $evidencePath = [string]$request.license.evidence.path
            if (-not (Test-Path -LiteralPath $evidencePath) -or (Get-Sha256 $evidencePath) -ne ([string]$request.license.evidence.sha256).ToLowerInvariant()) {
                Stop-Refused 'license evidence does not match the request'
            }
            $document = (Read-GlbDocument $libraryPath).Document
            $held = @($document.animations | ForEach-Object { [string]$_.name })
            $numerator = [int]$request.rate.numerator
            $denominator = [int]$request.rate.denominator
            $clips = [ordered]@{}
            foreach ($clip in @($request.clips)) {
                $animation = @($document.animations | Where-Object { $_.name -eq $clip }) | Select-Object -First 1
                if (-not $animation) { Stop-Refused "clip $clip is not in $(Split-Path -Leaf $libraryPath); it holds $($held -join ', ')" }
                $duration = 0.0
                foreach ($sampler in @($animation.samplers)) {
                    $last = [double]$document.accessors[[int]$sampler.input].max[0]
                    if ($last -gt $duration) { $duration = $last }
                }
                $declared = @()
                if ($request.events -and $request.events.PSObject.Properties[$clip]) { $declared = @($request.events.$clip) }
                $clips[$clip] = [ordered]@{
                    duration_s = [Math]::Round($duration, 6)
                    frame_count = [int][Math]::Round($duration * $numerator / $denominator) + 1
                    rate = [ordered]@{ numerator = $numerator; denominator = $denominator }
                    root_motion = $false; in_place = $true; loop = $false; events = $declared
                }
            }
            $joints = @($document.skins[0].joints | ForEach-Object { [int]$_ })
            $parentOf = @{}
            for ($node = 0; $node -lt $document.nodes.Count; $node++) {
                foreach ($child in @($document.nodes[$node].children)) { if ($null -ne $child) { $parentOf[[int]$child] = $node } }
            }
            $bones = @($joints | ForEach-Object { [string]$document.nodes[$_].name })
            $parents = @($joints | ForEach-Object { if ($parentOf.ContainsKey($_) -and ($joints -contains $parentOf[$_])) { [Array]::IndexOf($joints, $parentOf[$_]) } else { -1 } })
            Write-JsonFile $output ([ordered]@{
                schema = 'reference-asset-compiler.animation-recipe.v1'; stand_in = 'e2e'
                library = [ordered]@{ path = $libraryPath; sha256 = (Get-Sha256 $libraryPath) }; clips = $clips; bones = $bones
            })
            $answer = [ordered]@{
                schema = 'reference-asset-compiler.animation-recipe-receipt.v1'; operation = 'animation-recipe'; contract_version = 1
                request_id = [string]$request.request_id
                request = [ordered]@{ path = $source; sha256 = (Get-Sha256 $source) }
                inputs = [ordered]@{
                    library = [ordered]@{ path = $libraryPath; sha256 = (Get-Sha256 $libraryPath) }
                    license = [ordered]@{ id = [string]$request.license.id; evidence = [ordered]@{ path = $evidencePath; sha256 = (Get-Sha256 $evidencePath) } }
                }
                recipe = [ordered]@{ path = 'recipe.json'; sha256 = (Get-Sha256 $output) }
                skeleton = [ordered]@{
                    bone_count = $bones.Count; bones = $bones; parents = $parents; units = 'cm'; up_axis = 'Z'; rotation = 'xyzw'
                    coordinates = [ordered]@{ units = 'cm'; up = 'Z'; rotation = 'xyzw'; space = 'UE-local' }
                }
                clips = $clips; asset = [string]$request.asset
                human_approved = $false; production_ready = $false
            }
        }
        elseif ($stage -eq 'animation-sequence') {
            # The plan as one clip: the spans placed from frame 0, every beat on
            # its output frame, the library skeleton kept, and each hand-over
            # measured. The clip is the contact span's library clip under the
            # assembled name (not a blend), and the measurements are fixed
            # plausible numbers from the UAL1 chain proof, not a measurement.
            if ($request.schema -ne 'reference-asset-compiler.animation-sequence-request.v1') { Stop-Refused "expected an animation-sequence-request.v1, not $($request.schema)" }
            $recipePath = [string]$request.recipe.path
            if (-not (Test-Path -LiteralPath $recipePath) -or (Get-Sha256 $recipePath) -ne ([string]$request.recipe.sha256).ToLowerInvariant()) {
                Stop-Refused 'the recipe does not match the hash the request names'
            }
            $recipe = [IO.File]::ReadAllText($recipePath) | ConvertFrom-Json
            $fps = [int]$request.rate.numerator
            $spans = @($request.spans)
            foreach ($span in $spans) {
                $held = $recipe.clips.PSObject.Properties[[string]$span.clip]
                if (-not $held) { Stop-Refused "span $($span.id) plays $($span.clip), which the recipe does not bind" }
                if ([int]$held.Value.rate.numerator -ne $fps) { Stop-Refused "the recipe samples $($span.clip) at $($held.Value.rate.numerator) fps but the sequence is $fps fps; ask animation-recipe for $fps/1. Version 1 does not retime." }
            }
            $total = 0
            foreach ($span in $spans) { $end = [int]$span.start_frame + [int]$span.source_out_frame - [int]$span.source_in_frame; if ($end + 1 -gt $total) { $total = $end + 1 } }
            if ($env:FRAMEWRIGHT_E2E_RAC_REFUSE_SEQUENCE -and $spans.Count -gt 1) {
                Stop-Refused ([string]::Format($invariant, 'transition 1->2 ({0} -> {1}, {2} -> {3}): worst joint velocity jump 1666.8 cm/s (LeftHand, frame {4}) exceeds the 150 cm/s limit and the 150.7 cm/s the clips reach themselves',
                    [string]$spans[0].id, [string]$spans[1].id, [string]$spans[0].action, [string]$spans[1].action, [int]$spans[1].start_frame + 2))
            }
            $beatSpans = @($request.events.PSObject.Properties | ForEach-Object { $_.Name })
            $shown = if ($beatSpans.Count -gt 0) { @($spans | Where-Object { $_.id -eq $beatSpans[0] })[0] } else { $spans[-1] }
            $glb = Read-GlbDocument ([string]$recipe.library.path)
            $document = $glb.Document
            $document.animations = @($document.animations | Where-Object { $_.name -eq [string]$shown.clip })
            $document.animations[0].name = [string]$request.clip
            $directory = Split-Path -Parent $output
            $assembled = Join-Path $directory 'assembled.glb'
            Write-GlbDocument $assembled $glb $document
            $clipName = [string]$request.clip
            $clips = [ordered]@{}
            $clips[$clipName] = [ordered]@{
                duration_s = [Math]::Round(($total - 1) / [double]$fps, 6); frame_count = $total
                rate = [ordered]@{ numerator = $fps; denominator = 1 }; root_motion = $false; in_place = $true; loop = $false; events = @()
            }
            Write-JsonFile $output ([ordered]@{
                schema = 'reference-asset-compiler.animation-recipe.v1'; stand_in = 'e2e'
                library = [ordered]@{ path = $assembled; sha256 = (Get-Sha256 $assembled) }; clips = $clips; bones = @($recipe.bones)
            })
            $events = @()
            foreach ($property in @($request.events.PSObject.Properties)) {
                $span = @($spans | Where-Object { $_.id -eq $property.Name })[0]
                foreach ($beat in @($property.Value)) {
                    $frame = [int]$span.start_frame + [double]$beat.source_s * $fps - [int]$span.source_in_frame
                    $events += [ordered]@{ name = [string]$beat.name; span = [string]$span.id; source_s = [double]$beat.source_s
                        output_frame = [Math]::Round($frame, 9); output_s = $frame / $fps; on_frame = ([Math]::Abs($frame - [Math]::Round($frame)) -lt 1e-9) }
                }
            }
            $transitions = @()
            for ($index = 1; $index -lt $spans.Count; $index++) {
                $before = $spans[$index - 1]; $after = $spans[$index]
                $feet = @($request.feet | ForEach-Object { [ordered]@{ foot = [string]$_.name; bone = [string]$_.bone; planted_in_both = $true
                    slide_cm = 0.00017; source_slide_cm = 0.00019; measured = $true; note = $null } })
                $transitions += [ordered]@{
                    from = [string]$before.id; to = [string]$after.id; from_action = [string]$before.action; to_action = [string]$after.action
                    pair = @($index, ($index + 1)); blend_frames = [int]$after.blend_in_frames
                    window = @([int]$after.start_frame, ([int]$before.start_frame + [int]$before.source_out_frame - [int]$before.source_in_frame))
                    seam_cm = [ordered]@{ start_cm = 0.0; end_cm = 0.0 }
                    pose_gap_cm = [ordered]@{ start = 6.467; start_joint = 'LeftHand'; end = 9.964; end_joint = 'LeftHand' }
                    velocity_jump_cm_s = [ordered]@{ worst = 61.5; joint = 'LeftHand'; frame = [int]$after.start_frame + 1; sources_worst = 37.5; allowed = 150.0 }
                    foot_slide = $feet
                    root = [ordered]@{ bone = 'Hips'; position_gap_cm = [ordered]@{ start = 0.0; end = 0.0 }; heading_gap_deg = [ordered]@{ start = 0.0; end = 0.0 }; velocity_jump_cm_s = 0.0 }
                    passed = $true; problems = @()
                }
            }
            $placed = @($spans | ForEach-Object { [ordered]@{ id = [string]$_.id; action = [string]$_.action; clip = [string]$_.clip
                source_in_frame = [int]$_.source_in_frame; source_out_frame = [int]$_.source_out_frame; start_frame = [int]$_.start_frame
                end_frame = [int]$_.start_frame + [int]$_.source_out_frame - [int]$_.source_in_frame } })
            $answer = [ordered]@{
                schema = 'reference-asset-compiler.animation-sequence-receipt.v1'; operation = 'animation-sequence'; contract_version = 1
                request_id = [string]$request.request_id
                request = [ordered]@{ path = $source; sha256 = (Get-Sha256 $source) }
                inputs = [ordered]@{ recipe = [ordered]@{ path = $recipePath; sha256 = (Get-Sha256 $recipePath) } }
                recipe = [ordered]@{ path = 'recipe.json'; sha256 = (Get-Sha256 $output) }
                outputs = [ordered]@{ recipe = [ordered]@{ path = $output; sha256 = (Get-Sha256 $output) }; glb = [ordered]@{ path = $assembled; sha256 = (Get-Sha256 $assembled) } }
                clip = $clipName; rate = [ordered]@{ numerator = $fps; denominator = 1 }; total_frames = $total; duration_s = ($total - 1) / [double]$fps
                start_frame = 0; root = [string]$request.root; root_motion = $false; retimed = $false
                spans = $placed; events = $events; transitions = $transitions; passed = $true
                export = [ordered]@{ glb_roundtrip = [ordered]@{ position_error_cm = 0.0002; passed = $true }; fbx_roundtrip = [ordered]@{ position_error_cm = 0.0002; passed = $true } }
                skeleton_identity = [ordered]@{ equal = $true; joints = @($recipe.bones).Count; animated_non_joints = @() }
                human_approved = $false; production_ready = $false; gameplay_tested = $false; stand_in = 'e2e: fixed numbers, not a blend'
            }
        }
        elseif ($stage -eq 'interaction-candidate') {
            if ($request.schema -ne 'reference-asset-compiler.interaction-request.v1') { Stop-Refused "expected an interaction-request.v1, not $($request.schema)" }
            $recipePath = [string]$request.recipe.path
            if (-not (Test-Path -LiteralPath $recipePath) -or (Get-Sha256 $recipePath) -ne ([string]$request.recipe.sha256).ToLowerInvariant()) {
                Stop-Refused 'the recipe does not match the hash the request names'
            }
            $recipe = [IO.File]::ReadAllText($recipePath) | ConvertFrom-Json
            $clip = [string]$request.clip
            if (-not $recipe.clips.PSObject.Properties[$clip]) { Stop-Refused "clip $clip is not in the recipe" }
            $position = @($request.anchor.calibration.position_cm | ForEach-Object { [double]$_ })
            # The stand-in's reach: a shoulder 110 cm up at the actor's origin
            # and a 75 cm limb. The real compiler measures the posed chain.
            $shoulder = [Math]::Sqrt($position[0] * $position[0] + $position[1] * $position[1] + ($position[2] - 110) * ($position[2] - 110))
            if ($shoulder -gt 75) {
                Stop-Refused ([string]::Format($invariant, 'anchor {0} is out of reach of {1}: unreachable contact; the shoulder end of the chain is {2:0.0} cm from the anchor during the contact; the limb reaches 75.0 cm. Move the anchor, the actor or the pose first.',
                    [string]$request.anchor.id, [string]$request.effector.name, $shoulder))
            }
            $opens = @($request.events | Where-Object { $_.name -eq $request.contact.opens }) | Select-Object -First 1
            $closes = @($request.events | Where-Object { $_.name -eq $request.contact.closes }) | Select-Object -First 1
            if (-not $opens -or -not $closes) { Stop-Refused 'the contact opens or closes on an event the request does not name' }
            $placementRate = [double]$request.placement.rate.numerator / [double]$request.placement.rate.denominator
            $start = [int]$request.placement.clip_start_frame
            $events = @()
            foreach ($beat in @($request.events)) {
                $frame = $start + [double]$beat.source_s * $placementRate
                $events += [ordered]@{ name = [string]$beat.name; source_s = [double]$beat.source_s; output_s = $frame / $placementRate
                    output_frame = $frame; on_frame = ([Math]::Abs($frame - [Math]::Round($frame)) -lt 1e-9) }
            }
            $driftLimit = [double]$request.tolerances.drift_mm
            $depthLimit = [double]$request.tolerances.penetration_mm
            $interval = @([double]$opens.source_s, [double]$closes.source_s)
            function Measure-StandInContact([double] $Drift, [double] $Depth, [double] $Separation) {
                return [ordered]@{ interval_s = $interval; samples = 46; tangential_drift_mm = $Drift; worst_drift_at_s = $interval[1]
                    penetration_mm = $Depth; separation_mm = $Separation; tolerances = [ordered]@{ drift_mm = $driftLimit; penetration_mm = $depthLimit }
                    passed = ($Drift -le $driftLimit -and $Depth -le $depthLimit); scope = 'e2e stand-in: fixed numbers, not a solve' }
            }

            # The candidate is the library with only this clip, named for this
            # request so every attempt is its own file.
            $glb = Read-GlbDocument ([string]$recipe.library.path)
            $document = $glb.Document
            $document.animations = @($document.animations | Where-Object { $_.name -eq $clip })
            $document.scenes[0].name = "$($document.scenes[0].name) $($request.request_id)"
            Write-GlbDocument $output $glb $document

            $answer = [ordered]@{
                schema = 'reference-asset-compiler.interaction-receipt.v1'; operation = 'interaction-candidate'; contract_version = 1
                request_id = [string]$request.request_id
                request = [ordered]@{ path = $source; sha256 = (Get-Sha256 $source) }
                recipe = [ordered]@{ path = $recipePath; sha256 = (Get-Sha256 $recipePath) }
                skeleton_bones = @($recipe.bones).Count
                units = [ordered]@{ packet = 'UE-local centimetres, Z up, quaternions xyzw'; glb = 'glTF: metres, +Y up; converted once by the export route' }
                motion = [ordered]@{ clip = $clip; source_fps = [int]$recipe.clips.$clip.rate.numerator; retimed = $false }
                clip = $clip
                anchor = [ordered]@{ id = [string]$request.anchor.id; position_cm = $position }
                effector = [ordered]@{ name = [string]$request.effector.name; chain = @($request.effector.chain) }
                contact = [ordered]@{ opens = [string]$opens.name; closes = [string]$closes.name; interval_s = $interval; blend_s = [double]$request.contact.blend_s }
                events = $events; events_not_covered = @()
                baseline_contact = (Measure-StandInContact 311.476 19.469 176.22)
                candidate_contact = (Measure-StandInContact 0.039 0.042 0.0)
                untouched_bones = [ordered]@{ only_chain_changed = $true; other_bones_changed = @() }
                retimed = $false
                model_comparison = [ordered]@{ model_preserved = $true }
                output = [ordered]@{ path = $output; sha256 = (Get-Sha256 $output) }
                human_approved = $false; production_ready = $false
            }
        }
        else {
            # G02 · the motion-package stage, in the shape the real one answers:
            # the request is checked against the candidate receipt it names by
            # hash, then a package folder and its receipt are written. The FBX
            # files are labelled stand-ins, not Unreal-target exports, and the
            # licence policy is the real compiler's to enforce, not this one's.
            if ($request.schema -ne 'reference-asset-compiler.motion-package-request.v1') { Stop-Refused "expected a motion-package-request.v1, not $($request.schema)" }
            $interactionPath = [string]$request.interaction.receipt.path
            if (-not (Test-Path -LiteralPath $interactionPath) -or (Get-Sha256 $interactionPath) -ne ([string]$request.interaction.receipt.sha256).ToLowerInvariant()) {
                Stop-Refused 'interaction.receipt does not match the sha256 the request names'
            }
            $interaction = [IO.File]::ReadAllText($interactionPath) | ConvertFrom-Json
            if ($interaction.human_approved -ne $false) { Stop-Refused 'the interaction receipt claims a human approval' }
            $candidatePath = [string]$interaction.output.path
            if (-not (Test-Path -LiteralPath $candidatePath) -or (Get-Sha256 $candidatePath) -ne [string]$interaction.output.sha256) {
                Stop-Refused 'the candidate glb no longer matches the interaction receipt'
            }
            $evidencePath = [string]$request.license.evidence.path
            if (-not (Test-Path -LiteralPath $evidencePath) -or (Get-Sha256 $evidencePath) -ne ([string]$request.license.evidence.sha256).ToLowerInvariant()) {
                Stop-Refused 'license.evidence does not match the sha256 the request names'
            }
            if (Test-Path -LiteralPath $output) { Stop-Refused 'choose a fresh package folder and report; a package is never rewritten' }
            $clip = $request.clip
            $covered = @{}
            foreach ($beat in @($interaction.events)) { $covered[[string]$beat.name] = [double]$beat.source_s }
            $asked = @($clip.events | ForEach-Object { [string]$_.name })
            if ($asked.Count -ne $covered.Count -or @($asked | Where-Object { -not $covered.ContainsKey($_) }).Count -gt 0) {
                Stop-Refused "the request must name exactly the events the candidate covers: $((@($covered.Keys) | Sort-Object) -join ', ')"
            }
            $fps = [int]$interaction.motion.source_fps
            $frames = 61
            $events = @()
            foreach ($beat in @($clip.events)) {
                $seconds = [double]$beat.time.numerator / [double]$beat.time.denominator
                if ([Math]::Abs($seconds - $covered[[string]$beat.name]) -gt 1e-6) {
                    Stop-Refused ([string]::Format($invariant, 'event {0} is at {1} s in the request but {2} s in the candidate', $beat.name, $seconds, $covered[[string]$beat.name]))
                }
                $edge = $null
                if ($beat.name -eq $interaction.contact.opens) { $edge = 'contact_open' } elseif ($beat.name -eq $interaction.contact.closes) { $edge = 'contact_close' }
                if ($edge -and $beat.kind -ne $edge) { Stop-Refused "event $($beat.name) is an edge of the contact, so its kind is $edge" }
                if (-not $edge -and $beat.kind -in @('contact_open', 'contact_close')) { Stop-Refused "event $($beat.name) is not an edge of the contact, so it cannot be $($beat.kind)" }
                $events += [ordered]@{ name = [string]$beat.name; kind = [string]$beat.kind
                    time = [ordered]@{ numerator = [int]$beat.time.numerator; denominator = [int]$beat.time.denominator }
                    frame = $seconds * $fps; time_s = $seconds }
            }
            $id = [string]$clip.id
            $curve = [string]$clip.weight_curve
            $work = "$output-work"
            New-Item -ItemType Directory -Force -Path (Join-Path $work 'rig'), (Join-Path $work 'clips'), (Join-Path $work 'curves'), (Join-Path $work 'receipts'), (Join-Path $work 'license') | Out-Null
            function Write-Text([string] $Relative, [string] $Text) { [IO.File]::WriteAllText((Join-Path $work $Relative), $Text, $utf8) }
            function Bind([string] $Relative) {
                $full = Join-Path $work $Relative
                return [ordered]@{ path = $Relative; sha256 = (Get-Sha256 $full); bytes = [long](Get-Item -LiteralPath $full).Length }
            }
            $bones = @('Root', 'Spine', 'LeftUpperArm', 'LeftLowerArm', 'LeftHand')
            Write-Text 'rig/skeleton.json' ([ordered]@{ schema = 'reference-asset-compiler.animation-skeleton.v1'; stand_in = 'e2e'; bones = $bones
                parents = @(-1, 0, 1, 2, 3); units = 'cm'; up_axis = 'Z'; rotation = 'xyzw' } | ConvertTo-Json -Depth 6)
            Write-Text 'rig/rest-pose.json' ([ordered]@{ schema = 'framewright.motion-rest-pose/1'; stand_in = 'e2e'; bones = $bones } | ConvertTo-Json -Depth 6)
            Write-Text 'rig/rig.fbx' 'e2e stand-in rig: not an Unreal-target export.'
            Write-Text "clips/$id.fbx" "e2e stand-in clip $id revision $($clip.revision): not an Unreal-target export."
            [IO.File]::Copy($candidatePath, (Join-Path $work "clips/$id.glb"))
            $open = [double]$covered[[string]$interaction.contact.opens]
            $close = [double]$covered[[string]$interaction.contact.closes]
            $values = @()
            for ($frame = 0; $frame -lt $frames; $frame++) {
                $t = $frame / [double]$fps
                if ($t -ge $open -and $t -le $close) { $values += 1.0 } else { $values += 0.0 }
            }
            Write-Text "curves/$id-$curve.json" ([ordered]@{ schema = 'framewright.motion-curve/1'; name = $curve; clip_id = $id
                fps = [ordered]@{ numerator = $fps; denominator = 1 }; values = $values; stand_in = 'e2e' } | ConvertTo-Json -Depth 6)
            Write-Text 'receipts/build.json' ([ordered]@{ schema = 'reference-asset-compiler.motion-package-build-receipt.v1'; stand_in = 'e2e'
                request_id = [string]$request.request_id } | ConvertTo-Json -Depth 6)
            Write-Text 'receipts/provenance.json' ($request.provenance | ConvertTo-Json -Depth 8)
            $licenseName = 'license/' + (Split-Path -Leaf $evidencePath)
            [IO.File]::Copy($evidencePath, (Join-Path $work $licenseName))
            $skeleton = Bind 'rig/skeleton.json'
            $rest = Bind 'rig/rest-pose.json'
            $manifest = [ordered]@{
                schema = 'framewright.motion-package/1'; package_id = [string]$request.package_id; created = [string]$request.created
                producer = [ordered]@{ name = 'reference-asset-compiler (e2e stand-in)'; version = '0' }
                formats = [ordered]@{ units = 'cm'; up_axis = 'Z'; forward_axis = 'X'; handedness = 'left'; rotation = 'xyzw'; time = 'seconds as numerator/denominator' }
                rig = [ordered]@{ skeleton_profile = [string]$request.skeleton_profile; bone_count = $bones.Count
                    hierarchy_sha256 = $skeleton.sha256; rest_pose_sha256 = $rest.sha256
                    files = [ordered]@{ skeleton = $skeleton; rest_pose = $rest; fbx = (Bind 'rig/rig.fbx') } }
                clips = @([ordered]@{
                    id = $id; name = [string]$clip.name; revision = [int]$clip.revision; frames = $frames
                    fps = [ordered]@{ numerator = $fps; denominator = 1 }; duration_s = ($frames - 1) / [double]$fps
                    root_motion = 'in_place'; root_travel_cm = @(0.0, 0.0, 0.0)
                    files = [ordered]@{ fbx = (Bind "clips/$id.fbx"); glb = (Bind "clips/$id.glb") }
                    events = $events
                    contacts = @([ordered]@{ effector = [string]$interaction.effector.name; anchor_id = [string]$interaction.anchor.id
                        opens_event = [string]$interaction.contact.opens; closes_event = [string]$interaction.contact.closes
                        opens_frame = $open * $fps; closes_frame = $close * $fps; chain = @($interaction.effector.chain)
                        effector_offset_cm = @(0.0, 0.0, 0.0); anchor_cm = @($interaction.anchor.position_cm); weight_curve = $curve })
                    curves = @([ordered]@{ name = $curve; path = "curves/$id-$curve.json"; sha256 = (Get-Sha256 (Join-Path $work "curves/$id-$curve.json"))
                        bytes = [long](Get-Item -LiteralPath (Join-Path $work "curves/$id-$curve.json")).Length })
                })
                receipts = @((Bind 'receipts/build.json'), (Bind 'receipts/provenance.json'))
                license = [ordered]@{ id = [string]$request.license.id; evidence = (Bind $licenseName) }
            }
            Write-Text 'motion-package.json' ($manifest | ConvertTo-Json -Depth 14)
            Move-Item -LiteralPath $work -Destination $output
            $manifestSha = Get-Sha256 (Join-Path $output 'motion-package.json')
            $answer = [ordered]@{
                schema = 'reference-asset-compiler.motion-package-receipt.v1'; operation = 'motion-package'; contract_version = 1
                request_id = [string]$request.request_id
                request = [ordered]@{ path = $source; sha256 = (Get-Sha256 $source) }
                interaction = [ordered]@{ path = $interactionPath; sha256 = (Get-Sha256 $interactionPath); request_id = [string]$interaction.request_id }
                package = [ordered]@{ path = $output; package_id = [string]$request.package_id; schema = 'framewright.motion-package/1'
                    manifest = 'motion-package.json'; manifest_sha256 = $manifestSha; verified = $true }
                clip = [ordered]@{ id = $id; name = [string]$clip.name; revision = [int]$clip.revision; frames = $frames; events = $events }
                stand_in = 'e2e: labelled FBX stand-ins, the candidate GLB, fixed rig'
                human_approved = $false; production_ready = $false; gameplay_tested = $false
            }
        }
        Write-JsonFile $report $answer
        Write-Output ([ordered]@{ ok = $true; schema = 'reference-asset-compiler.stage-run.v1'; stage = $stage; runner = 'python'
            blender = 'e2e-stand-in'; exit_code = 0; seconds = 0.2; report = $report; receipt = $answer } | ConvertTo-Json -Depth 16)
        exit 0
    }

    # A 1x1 PNG, so evidence images are real pictures a browser can decode.
    $pixel = [Convert]::FromBase64String('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=')
    function Write-Views([string] $Directory, [string[]] $Names, [string] $Of, [string] $Schema) {
        New-Item -ItemType Directory -Force -Path $Directory | Out-Null
        $views = @()
        foreach ($name in $Names) {
            [IO.File]::WriteAllBytes((Join-Path $Directory "$name.png"), $pixel)
            $parts = $name -split '-', 2
            $views += [ordered]@{ view = $parts[1]; pass = $parts[0]; file = "$name.png"
                sha256 = (Get-Sha256 (Join-Path $Directory "$name.png")) }
        }
        $manifest = [ordered]@{ schema = $Schema; source_sha256 = $Of; views = $views }
        Set-Content -LiteralPath (Join-Path $Directory 'views.json') -Value ($manifest | ConvertTo-Json -Depth 6) -Encoding utf8
        return $manifest
    }

    if ($stage -eq 'review-views') {
        $of = (Get-Sha256 $source)
        $manifest = Write-Views $output @('beauty-front', 'beauty-side', 'matcap-front', 'matcap-side') $of 'reference-asset-compiler.review-views.v1'
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $receipt) | Out-Null
        Set-Content -LiteralPath $receipt -Value ($manifest | ConvertTo-Json -Depth 6) -Encoding utf8
        Write-Output ([ordered]@{ ok = $true; schema = 'reference-asset-compiler.stage-run.v1'; stage = $stage; runner = 'powershell'
            blender = 'e2e-stand-in'; exit_code = 0; seconds = 0.2; report = $receipt; receipt = $manifest } | ConvertTo-Json -Depth 8)
        exit 0
    }

    if ($stage -eq 'rig') {
        # The same humanoid, now carrying the fixture's skeleton: the journey
        # uploads the rigged fixture with its skin stripped, so the triangles
        # match and only the skeleton is new, exactly as the real stage does.
        $rigged = Join-Path $repoRoot 'fixtures/glb/rigged-figure.glb'
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $output) | Out-Null
        $of = (Get-Sha256 $source)
        # Joints a person placed are bound to the mesh they were placed on, and
        # give a rig of their own, as the real stage does.
        $placed = 'as found'
        $jointsAt = [Array]::IndexOf($Arguments, '--joints')
        if ($jointsAt -ge 0) {
            $request = Get-Content -LiteralPath $Arguments[$jointsAt + 1] -Raw | ConvertFrom-Json
            if ($request.source_sha256 -ne $of) { [Console]::Error.WriteLine('The joints were placed on a different mesh.'); exit 1 }
            $placed = "with $(@($request.moved.PSObject.Properties.Name | Sort-Object) -join ' ') placed $((Get-Sha256 $Arguments[$jointsAt + 1]).Substring(0, 12))"
        }
        # A real rig of a different source is different bytes. Name the scene
        # after the source, so two journeys never deliver one content-addressed
        # file into two revision stacks.
        $bytes = [IO.File]::ReadAllBytes($rigged)
        $jsonLength = [int][BitConverter]::ToUInt32($bytes, 12)
        $document = [Text.Encoding]::UTF8.GetString($bytes, 20, $jsonLength) | ConvertFrom-Json
        $document.scenes[0].name = "$($document.scenes[0].name) rigged from $($of.Substring(0, 12)) $placed"
        if ($jointsAt -ge 0) {
            # Its bones under the compiler's names, each placed joint where it was
            # put: the studio reads them back. This figure's nodes only carry a
            # translation, so a joint moves by what its children give back.
            $known = @{ Hips = 'pelvis'; Spine = 'spine_01'; Chest = 'spine_05'; Neck = 'neck_01'; Head = 'head' }
            foreach ($side in 'Left', 'Right') {
                foreach ($part in @('UpperArm', 'upperarm'), @('LowerArm', 'lowerarm'), @('Hand', 'hand'), @('UpperLeg', 'thigh'), @('LowerLeg', 'calf'), @('Foot', 'foot')) {
                    $known["$side$($part[0])"] = "$($part[1])_$($side.Substring(0, 1).ToLowerInvariant())"
                }
            }
            $nodes = $document.nodes
            foreach ($node in $nodes) { if ($known[$node.name]) { $node.name = $known[$node.name] } }
            $skin = $document.skins[0]
            $bind = 28 + $jsonLength + [int]$document.bufferViews[$document.accessors[$skin.inverseBindMatrices].bufferView].byteOffset
            foreach ($joint in $request.moved.PSObject.Properties) {
                $at = 0..($nodes.Count - 1) | Where-Object { $nodes[$_].name -eq $joint.Name }
                $world = @(0.0, 0.0, 0.0)
                for ($up = $at; $null -ne $up; $up = 0..($nodes.Count - 1) | Where-Object { @($nodes[$_].children) -contains $up }) {
                    if ($nodes[$up].translation) { for ($axis = 0; $axis -lt 3; $axis++) { $world[$axis] += [double]$nodes[$up].translation[$axis] } }
                }
                $matrix = $bind + 64 * [Array]::IndexOf([int[]]$skin.joints, [int]$at)
                for ($axis = 0; $axis -lt 3; $axis++) {
                    $by = [double]$joint.Value[$axis] - $world[$axis]
                    $nodes[$at].translation[$axis] = [double]$nodes[$at].translation[$axis] + $by
                    foreach ($child in @($nodes[$at].children | Where-Object { $null -ne $_ })) { $nodes[$child].translation[$axis] = [double]$nodes[$child].translation[$axis] - $by }
                    $slot = $matrix + 48 + 4 * $axis
                    [BitConverter]::GetBytes([float]([BitConverter]::ToSingle($bytes, $slot) - $by)).CopyTo($bytes, $slot)
                }
            }
        }
        $json = [Text.Encoding]::UTF8.GetBytes(($document | ConvertTo-Json -Depth 100 -Compress))
        $padding = (4 - ($json.Length % 4)) % 4
        $remainderStart = 20 + $jsonLength
        $result = New-Object byte[] (20 + $json.Length + $padding + $bytes.Length - $remainderStart)
        [BitConverter]::GetBytes([uint32]0x46546c67).CopyTo($result, 0)
        [BitConverter]::GetBytes([uint32]2).CopyTo($result, 4)
        [BitConverter]::GetBytes([uint32]$result.Length).CopyTo($result, 8)
        [BitConverter]::GetBytes([uint32]($json.Length + $padding)).CopyTo($result, 12)
        [BitConverter]::GetBytes([uint32]0x4e4f534a).CopyTo($result, 16)
        $json.CopyTo($result, 20)
        for ($index = 0; $index -lt $padding; $index++) { $result[20 + $json.Length + $index] = 32 }
        [Array]::Copy($bytes, $remainderStart, $result, 20 + $json.Length + $padding, $bytes.Length - $remainderStart)
        [IO.File]::WriteAllBytes($output, $result)
        $attempt = Join-Path (Split-Path -Parent $output) (([IO.Path]::GetFileNameWithoutExtension($output)) + '-rig-attempt001')
        $evidence = Join-Path $attempt 'evidence'
        $null = Write-Views $evidence @('elbows_bent-front', 'elbows_bent-side', 'knees_bent-front', 'landmarks-front') $of 'reference-asset-compiler.rig-evidence.v1'
        $rigReceipt = [ordered]@{
            schema = 'reference-asset-compiler.rig-candidate.v1'
            source_sha256 = $of
            payload_sha256 = (Get-Sha256 $output)
            skeleton_profile = 'ue5_manny_browser'
            gate = [ordered]@{ passed = $true; warnings = @() }
            deformation = [ordered]@{ passed = $true }
            evidence_directory = $evidence
            production_grade = $false
            requires_deformation_review = $true
        }
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $receipt) | Out-Null
        Set-Content -LiteralPath $receipt -Value ($rigReceipt | ConvertTo-Json -Depth 6) -Encoding utf8
        Write-Output ([ordered]@{ ok = $true; schema = 'reference-asset-compiler.stage-run.v1'; stage = $stage; runner = 'powershell'
            blender = 'e2e-stand-in'; exit_code = 0; seconds = 0.2; report = $receipt; receipt = $rigReceipt } | ConvertTo-Json -Depth 8)
        exit 0
    }

    if ($stage -eq 'paint-sections') {
        # The same model with new paint, as the real stage delivers it: nothing
        # moves. The stand-in cannot paint, so it renames the scene after the
        # source instead -- a real repaint of a different model is different
        # bytes, and two journeys must never deliver one content-addressed file
        # into two revision stacks. It does not measure the model: the studio
        # refuses anything under the minimum length before it gets here.
        $reference = Read-Option '--reference'
        if (-not $reference -or -not (Test-Path -LiteralPath $reference)) {
            Write-Error 'RAC_ERROR Painting in sections needs the reference the model was painted from: pass --reference.'
            exit 2
        }
        $of = (Get-Sha256 $source)
        $bytes = [IO.File]::ReadAllBytes($source)
        $jsonLength = [int][BitConverter]::ToUInt32($bytes, 12)
        $document = [Text.Encoding]::UTF8.GetString($bytes, 20, $jsonLength) | ConvertFrom-Json
        $document.scenes[0].name = "$($document.scenes[0].name) painted in sections from $($of.Substring(0, 12))"
        $json = [Text.Encoding]::UTF8.GetBytes(($document | ConvertTo-Json -Depth 100 -Compress))
        $padding = (4 - ($json.Length % 4)) % 4
        $remainderStart = 20 + $jsonLength
        $result = New-Object byte[] (20 + $json.Length + $padding + $bytes.Length - $remainderStart)
        [BitConverter]::GetBytes([uint32]0x46546c67).CopyTo($result, 0)
        [BitConverter]::GetBytes([uint32]2).CopyTo($result, 4)
        [BitConverter]::GetBytes([uint32]$result.Length).CopyTo($result, 8)
        [BitConverter]::GetBytes([uint32]($json.Length + $padding)).CopyTo($result, 12)
        [BitConverter]::GetBytes([uint32]0x4e4f534a).CopyTo($result, 16)
        $json.CopyTo($result, 20)
        for ($index = 0; $index -lt $padding; $index++) { $result[20 + $json.Length + $index] = 32 }
        [Array]::Copy($bytes, $remainderStart, $result, 20 + $json.Length + $padding, $bytes.Length - $remainderStart)
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $output) | Out-Null
        [IO.File]::WriteAllBytes($output, $result)
        $sections = @(0.82, 0.86, 0.84, 0.79) | ForEach-Object -Begin { $number = 0 } -Process {
            [ordered]@{ number = $number++; painted_mm_per_pixel = $_ } }
        $sectionsReceipt = [ordered]@{
            schema = 'reference-asset-compiler.section-detail-paint.v1'
            source = $source
            source_sha256 = $of
            output = $output
            output_sha256 = (Get-Sha256 $output)
            reference = $reference
            reference_sha256 = (Get-Sha256 $reference)
            settings = [ordered]@{ section_m = [double](Read-Option '--section'); min_length_m = [double](Read-Option '--min-length')
                max_sections = [int](Read-Option '--max-sections') }
            geometry_unchanged = $true
            uvs_unchanged = $true
            requires_fixed_view_review = $true
            production_grade = $false
            plan = [ordered]@{ grid = @(4, 1, 1); section_m = 0.6; whole_model_mm_per_pixel = 3.14; sections = @($sections) }
            painted = $true
            note = 'laid 4 sections over the first paint: about 0.9 mm a painted pixel, down from 3.1'
        }
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $receipt) | Out-Null
        Set-Content -LiteralPath $receipt -Value ($sectionsReceipt | ConvertTo-Json -Depth 6) -Encoding utf8
        Write-Output ([ordered]@{ ok = $true; schema = 'reference-asset-compiler.stage-run.v1'; stage = $stage; runner = 'python'
            blender = 'e2e-stand-in'; exit_code = 0; seconds = 0.2; report = $receipt; receipt = $sectionsReceipt } | ConvertTo-Json -Depth 8)
        exit 0
    }

    # A real rigged model, so the studio's import validates a real GLB and the
    # delivered asset is genuinely inspectable in the browser.
    $fixture = Join-Path $repoRoot 'fixtures/glb/rigged-figure.glb'
    if (-not (Test-Path $fixture)) {
        Write-Error "RAC_ERROR the stand-in fixture is missing: $fixture"
        exit 2
    }

    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $output) | Out-Null
    # An export of a model is that model. Every other stage here hands back the
    # fixture, so on the generation route this is the same bytes it always was;
    # on a derivative route it is the derivative rather than a stranger.
    $exported = if ($stage -eq 'browser-payload' -and $source.EndsWith('.glb', [StringComparison]::OrdinalIgnoreCase)) { $source } else { $fixture }
    Copy-Item -LiteralPath $exported -Destination $output -Force
    $payloadHash = (Get-Sha256 $output)
    $sourceHash = (Get-Sha256 $source)

    # Each step answers with its own schema, so a journey reading a receipt
    # sees which step produced it rather than one shape for the whole route.
    $schema = switch ($stage) {
        'geometry'    { 'reference-asset-compiler.geometry-candidate.v1' }
        'stage-mesh'  { 'reference-asset-compiler.staged-mesh.v1' }
        'remesh'      { 'reference-asset-compiler.production-retopology-candidate.v1' }
        'uv-unwrap'   { 'reference-asset-compiler.texture-uv-transport.v1' }
        'glass'       { 'reference-asset-compiler.transparent-material.v1' }
        'texture'     { 'reference-asset-compiler.paint-validation.v1' }
        'paint-head'  { 'reference-asset-compiler.head-detail-paint.v1' }
        'compress-textures' { 'reference-asset-compiler.compressed-textures.v1' }
        default       { 'reference-asset-compiler.browser-payload.v1' }
    }
    $stageReceipt = [ordered]@{
        schema          = $schema
        blender_version = 'e2e stand-in'
        source          = $source
        source_sha256   = $sourceHash
        payload         = $output
        payload_sha256  = $payloadHash
        payload_bytes   = (Get-Item -LiteralPath $output).Length
        convention      = [ordered]@{ up = '+Y'; units = 'metres'; self_contained = $true }
    }
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $receipt) | Out-Null
    Set-Content -LiteralPath $receipt -Value ($stageReceipt | ConvertTo-Json -Depth 6) -Encoding utf8

    $payload = [ordered]@{
        ok        = $true
        schema    = 'reference-asset-compiler.stage-run.v1'
        stage     = $stage
        runner    = $(if ($stage -in @('geometry', 'remesh')) { 'powershell' } else { 'blender' })
        blender   = 'e2e-stand-in'
        exit_code = 0
        seconds   = 0.2
        report    = $receipt
        receipt   = $stageReceipt
    }
    Write-Output ($payload | ConvertTo-Json -Depth 8)
    exit 0
}

Write-Error "RAC_ERROR unknown command: $($arguments -join ' ')"
exit 2
