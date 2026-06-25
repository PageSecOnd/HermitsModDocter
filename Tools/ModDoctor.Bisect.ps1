param(
    [ValidateSet('start', 'good', 'bad', 'status', 'restore', 'launch')]
    [string]$Action = 'status',
    [string]$GameDir = '__DEFAULT_GAME_DIR__',
    [int]$WaitForPid = 0
)

$ErrorActionPreference = 'Stop'
if ($WaitForPid -gt 0) {
    Wait-Process -Id $WaitForPid -ErrorAction SilentlyContinue
}
$ModsDir = Join-Path $GameDir 'mods'
$DisabledDir = Join-Path $GameDir 'mods.__moddoctor_disabled'
$StatePath = Join-Path $PSScriptRoot 'bisect-state.json'
$GameExe = Join-Path $GameDir 'SlayTheSpire2.exe'
$DoctorId = 'HermitsModDoctor'

function Assert-GameClosed {
    $running = Get-Process -Name 'SlayTheSpire2' -ErrorAction SilentlyContinue
    if ($running) {
        throw 'Close Slay the Spire 2 before changing the bisection set.'
    }
}

function Get-ModInfo([string]$DirectoryPath) {
    $folder = Split-Path $DirectoryPath -Leaf
    $id = $folder
    $dependencies = @()
    foreach ($file in @(Get-ChildItem -LiteralPath $DirectoryPath -Filter '*.json' -File -ErrorAction SilentlyContinue)) {
        try {
            $json = Get-Content -LiteralPath $file.FullName -Raw -Encoding UTF8 | ConvertFrom-Json
            if ($json.id) {
                $id = [string]$json.id
                foreach ($dependency in @($json.dependencies)) {
                    if ($dependency -is [string]) {
                        $dependencies += [string]$dependency
                    } elseif ($dependency.id) {
                        $dependencies += [string]$dependency.id
                    }
                }
                break
            }
        } catch {
            # Invalid JSON is intentionally ignored here; Mod Doctor reports it in-game.
        }
    }
    [pscustomobject]@{
        folder = $folder
        id = $id
        dependencies = @($dependencies | Select-Object -Unique)
    }
}

function Get-AllModInfo {
    $items = @()
    foreach ($root in @($ModsDir, $DisabledDir)) {
        if (-not (Test-Path -LiteralPath $root)) { continue }
        foreach ($directory in @(Get-ChildItem -LiteralPath $root -Directory -ErrorAction SilentlyContinue)) {
            $items += Get-ModInfo $directory.FullName
        }
    }
    @($items | Group-Object folder | ForEach-Object { $_.Group[0] })
}

function Set-FolderEnabled([string]$Folder, [bool]$Enabled) {
    $active = Join-Path $ModsDir $Folder
    $disabled = Join-Path $DisabledDir $Folder
    if ($Enabled) {
        if ((Test-Path -LiteralPath $disabled) -and -not (Test-Path -LiteralPath $active)) {
            Move-Item -LiteralPath $disabled -Destination $active
        }
    } else {
        if ((Test-Path -LiteralPath $active) -and -not (Test-Path -LiteralPath $disabled)) {
            Move-Item -LiteralPath $active -Destination $disabled
        }
    }
}

function Resolve-DependencyClosure([object[]]$SeedFolders, [object[]]$Info) {
    $enabled = @($SeedFolders | ForEach-Object { [string]$_ } | Select-Object -Unique)
    $changed = $true
    $guard = 0
    while ($changed -and $guard -lt 100) {
        $guard++
        $changed = $false
        foreach ($folder in @($enabled)) {
            $entry = $Info | Where-Object { $_.folder -eq $folder } | Select-Object -First 1
            if (-not $entry) { continue }
            foreach ($dependencyId in @($entry.dependencies)) {
                $dependency = $Info | Where-Object { $_.id -eq $dependencyId } | Select-Object -First 1
                if ($dependency -and ($enabled -notcontains $dependency.folder)) {
                    $enabled += [string]$dependency.folder
                    $changed = $true
                }
            }
        }
    }
    @($enabled | Select-Object -Unique)
}

function Save-State($State) {
    $State | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $StatePath -Encoding UTF8
}

function Load-State {
    if (-not (Test-Path -LiteralPath $StatePath)) {
        throw "No bisection state exists. Run: .\ModDoctor.Bisect.ps1 start"
    }
    Get-Content -LiteralPath $StatePath -Raw -Encoding UTF8 | ConvertFrom-Json
}

function Launch-Game {
    if (-not (Test-Path -LiteralPath $GameExe)) {
        throw "Game executable not found: $GameExe"
    }
    Start-Process -FilePath $GameExe
}

function Apply-NextTest($State) {
    $candidates = @($State.candidates | ForEach-Object { [string]$_ })
    if ($candidates.Count -eq 0) {
        Write-Host 'No single candidate remains. The failure may require a mod interaction, a Workshop mod, or a non-mod cause.' -ForegroundColor Yellow
        Save-State $State
        return
    }
    if ($candidates.Count -eq 1) {
        $info = @(Get-AllModInfo)
        $doctorFolder = @($info | Where-Object { $_.id -eq $DoctorId } | Select-Object -ExpandProperty folder -First 1)
        $enabled = Resolve-DependencyClosure @($candidates + $doctorFolder) $info
        foreach ($folder in @($State.originallyEnabled)) {
            Set-FolderEnabled ([string]$folder) ($enabled -contains [string]$folder)
        }

        $State.currentTest = @($candidates)
        $State.finalCandidate = [string]$candidates[0]
        $State.testNumber = [int]$State.testNumber + 1
        $State.history += [pscustomobject]@{
            test = $State.testNumber
            candidatesBefore = @($candidates)
            enabledCandidates = @($candidates)
            finalConfirmation = $true
            timestamp = (Get-Date).ToString('o')
        }
        Save-State $State

        Write-Host "Final confirmation test: $($candidates[0])" -ForegroundColor Cyan
        Write-Host 'Only this candidate, Mod Doctor, and required dependencies are enabled.'
        Write-Host 'After closing the game, run bad if the failure occurs, or good if it does not.'
        Launch-Game
        return
    }

    $half = [Math]::Ceiling($candidates.Count / 2.0)
    $seed = @($candidates | Select-Object -First $half)
    $info = @(Get-AllModInfo)
    $doctorFolder = @($info | Where-Object { $_.id -eq $DoctorId } | Select-Object -ExpandProperty folder -First 1)
    $enabled = Resolve-DependencyClosure @($seed + $doctorFolder) $info
    $currentTest = @($candidates | Where-Object { $enabled -contains $_ })

    if ($currentTest.Count -eq $candidates.Count) {
        Write-Host 'Dependency closure keeps every candidate enabled; automatic binary splitting is ineffective for this set.' -ForegroundColor Yellow
        Write-Host 'The script will still test the selected half, but dependency mods may remain enabled.'
    }

    foreach ($folder in @($State.originallyEnabled)) {
        Set-FolderEnabled ([string]$folder) ($enabled -contains [string]$folder)
    }

    $State.currentTest = @($currentTest)
    $State.testNumber = [int]$State.testNumber + 1
    $State.history += [pscustomobject]@{
        test = $State.testNumber
        candidatesBefore = @($candidates)
        enabledCandidates = @($currentTest)
        timestamp = (Get-Date).ToString('o')
    }
    Save-State $State

    Write-Host "Test $($State.testNumber): enabled $($currentTest.Count) of $($candidates.Count) current candidates." -ForegroundColor Cyan
    Write-Host 'Play until the original failure either occurs or clearly does not occur.'
    Write-Host 'After closing the game, run one of:'
    Write-Host '  .\ModDoctor.Bisect.ps1 bad   # failure still occurs'
    Write-Host '  .\ModDoctor.Bisect.ps1 good  # failure does not occur'
    Launch-Game
}

Assert-GameClosed
New-Item -ItemType Directory -Force -Path $ModsDir | Out-Null
New-Item -ItemType Directory -Force -Path $DisabledDir | Out-Null

switch ($Action) {
    'start' {
        if (Test-Path -LiteralPath $StatePath) {
            throw 'A bisection is already in progress. Run restore first, or delete bisect-state.json deliberately.'
        }
        $info = @(Get-AllModInfo)
        $activeFolders = @((Get-ChildItem -LiteralPath $ModsDir -Directory -ErrorAction SilentlyContinue).Name)
        $doctorFolders = @($info | Where-Object { $_.id -eq $DoctorId } | Select-Object -ExpandProperty folder)
        $candidates = @($activeFolders | Where-Object { $doctorFolders -notcontains $_ })
        if ($candidates.Count -lt 2) {
            throw 'At least two active local mod folders are required for bisection.'
        }
        $state = [pscustomobject]@{
            schema = 1
            gameDir = $GameDir
            originallyEnabled = @($activeFolders)
            candidates = @($candidates)
            currentTest = @()
            testNumber = 0
            history = @()
        }
        Apply-NextTest $state
    }
    'good' {
        $state = Load-State
        $tested = @($state.currentTest | ForEach-Object { [string]$_ })
        if (@($state.candidates).Count -eq 1 -and $tested.Count -eq 1) {
            $state.result = "Final candidate '$($tested[0])' did not reproduce the failure alone. Suspect a mod interaction, Workshop mod, save state, or non-mod cause."
            Save-State $state
            Write-Host $state.result -ForegroundColor Yellow
            Write-Host 'Run restore to restore the original local mod set.'
            break
        }
        $state.candidates = @($state.candidates | ForEach-Object { [string]$_ } | Where-Object { $tested -notcontains $_ })
        Apply-NextTest $state
    }
    'bad' {
        $state = Load-State
        $tested = @($state.currentTest | ForEach-Object { [string]$_ })
        if (@($state.candidates).Count -eq 1 -and $tested.Count -eq 1) {
            $state.result = "Confirmed likely culprit: $($tested[0])"
            Save-State $state
            Write-Host $state.result -ForegroundColor Red
            Write-Host 'Run restore after recording the result.'
            break
        }
        $state.candidates = @($tested)
        Apply-NextTest $state
    }
    'status' {
        if (-not (Test-Path -LiteralPath $StatePath)) {
            Write-Host 'No bisection is active.'
            break
        }
        $state = Load-State
        Write-Host "Test number: $($state.testNumber)"
        Write-Host "Candidates remaining: $(@($state.candidates).Count)"
        @($state.candidates) | ForEach-Object { Write-Host "  $_" }
        Write-Host 'Currently enabled candidate set:'
        @($state.currentTest) | ForEach-Object { Write-Host "  $_" }
        if ($state.result) {
            Write-Host "Result: $($state.result)" -ForegroundColor Yellow
        }
    }
    'restore' {
        $state = Load-State
        foreach ($folder in @($state.originallyEnabled)) {
            Set-FolderEnabled ([string]$folder) $true
        }
        Remove-Item -LiteralPath $StatePath -Force
        Write-Host 'Original local mod set restored.' -ForegroundColor Green
    }
    'launch' {
        Launch-Game
    }
}
