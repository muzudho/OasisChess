param([switch]$Register, [string]$DataDirectory, [string]$Destination, [string]$BuildOutput)
$ErrorActionPreference = 'Stop'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$repo = Split-Path $PSScriptRoot -Parent
$version = [string]([xml](Get-Content -LiteralPath (Join-Path $repo 'OasisChess.csproj') -Raw)).Project.PropertyGroup.Version
$output = if ($Destination) { [IO.Path]::GetFullPath($Destination) } else { Join-Path $repo "artifacts/OasisChess-v$version-win-x64" }
if (Test-Path -LiteralPath $output) { throw "Output already exists: $output" }
[string[]]$extra = if ($BuildOutput) { @("-p:OutputPath=$([IO.Path]::GetFullPath($BuildOutput))") } else { @() }
dotnet publish (Join-Path $repo 'OasisChess.csproj') -c Release -r win-x64 --self-contained true --disable-build-servers -p:DebugType=None -p:DebugSymbols=false -p:NuGetAudit=false --ignore-failed-sources -o $output @extra
if ($LASTEXITCODE -ne 0) { throw 'OasisChess publish failed' }
Copy-Item -LiteralPath (Join-Path $repo 'README.md') -Destination $output
Copy-Item -LiteralPath (Join-Path $repo 'LICENSE') -Destination $output
[IO.File]::WriteAllText((Join-Path $output 'Start-LocalMatch.cmd'), "@echo off`r`nstart `"`" `"%~dp0OasisChess.exe`" --local-match`r`n")
[IO.File]::WriteAllText((Join-Path $output 'Register-GameOasis.cmd'), "@echo off`r`nstart `"`" /wait `"%~dp0OasisChess.exe`" --register-with-game-oasis`r`nif errorlevel 1 (echo Registration failed. Check README.) else (echo Registered. Reopen Game Oasis lobby.)`r`npause`r`n")
Compress-Archive -Path (Join-Path $output '*') -DestinationPath ($output + '.zip')
$hash = (Get-FileHash -LiteralPath ($output + '.zip') -Algorithm SHA256).Hash.ToLowerInvariant()
[IO.File]::WriteAllText($output + '.zip.sha256', "$hash  $([IO.Path]::GetFileName($output)).zip`n")
if ($Register) {
    $arguments = @((Join-Path $output 'OasisChess.dll'), '--register-with-game-oasis')
    if ($DataDirectory) { $arguments += @('--data-directory', $DataDirectory) }
    & dotnet @arguments
    if ($LASTEXITCODE -ne 0) { throw 'Playroom registration failed' }
}
Write-Output "LOCAL_MATCH_OUTPUT=$output"
