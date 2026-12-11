param([Parameter(Mandatory=$true)][string]$HostDirectory, [string]$Destination='artifacts/OasisChess-Local-Connector-v0.1.0-win-x64')
$ErrorActionPreference='Stop'
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$repo=Split-Path $PSScriptRoot -Parent
$hostRoot=[IO.Path]::GetFullPath($HostDirectory)
$output=[IO.Path]::GetFullPath($Destination,$repo)
if(Test-Path -LiteralPath $output){throw 'Choose a fresh output directory'}
if(-not(Test-Path -LiteralPath (Join-Path $hostRoot 'GameOasis.Shared.Gui.dll'))){throw 'HostDirectory must be a Game Oasis 4.6.1+ distribution'}
dotnet publish (Join-Path $repo 'connectors/Local/Host/OasisChess.Connectors.Local.Host.csproj') -c Release -r win-x64 --self-contained true --disable-build-servers -p:NuGetAudit=false -p:DebugType=None -p:DebugSymbols=false --ignore-failed-sources -o $output
if($LASTEXITCODE -ne 0){throw 'Host publish failed'}
dotnet build (Join-Path $repo 'connectors/Local/Gui/OasisChess.Connectors.Local.Gui.csproj') -c Release --disable-build-servers -p:NuGetAudit=false -p:DebugType=None -p:DebugSymbols=false "-p:HostDirectory=$hostRoot"
if($LASTEXITCODE -ne 0){throw 'GUI module build failed'}
Copy-Item -LiteralPath (Join-Path $repo 'connectors/Local/Gui/bin/Release/net8.0/OasisChess.Connectors.Local.Gui.dll') -Destination $output
Copy-Item -LiteralPath (Join-Path $repo 'connectors/Local/settings.example.json'),(Join-Path $repo 'connectors/Local/README.md'),(Join-Path $repo 'LICENSE') -Destination $output
# Package the runtime's notices from the exact resolved runtime pack.
$assets=Get-Content -LiteralPath (Join-Path $repo 'connectors/Local/Host/obj/project.assets.json') -Raw | ConvertFrom-Json
$notices=Join-Path $output 'licenses';New-Item -ItemType Directory -Path $notices -Force|Out-Null
$runtimeConfig=Get-Content -LiteralPath (Join-Path $output 'OasisChess.Connectors.Local.Host.runtimeconfig.json') -Raw | ConvertFrom-Json
$runtimeVersion=($runtimeConfig.runtimeOptions.includedFrameworks | Where-Object name -eq 'Microsoft.NETCore.App').version
if(-not $runtimeVersion){throw 'Resolved .NET runtime version not found'}
$pack=$null
foreach($folder in $assets.packageFolders.PSObject.Properties.Name){$candidate=Join-Path $folder "microsoft.netcore.app.runtime.win-x64/$runtimeVersion";if(Test-Path -LiteralPath $candidate){$pack=$candidate;break}}
if(-not $pack){throw 'Runtime package folder not found'}
Copy-Item -LiteralPath (Join-Path $pack 'LICENSE.TXT'),(Join-Path $pack 'THIRD-PARTY-NOTICES.TXT') -Destination $notices
$components=foreach($name in @('OasisChess.Connectors.Local.Host.dll','OasisChess.Connectors.Local.Core.dll','OasisChess.Connectors.Local.Gui.dll')){ @{file=$name;sha256=(Get-FileHash -LiteralPath (Join-Path $output $name) -Algorithm SHA256).Hash.ToLowerInvariant()} }
$contracts=foreach($name in @('GameOasis.Shared.dll','GameOasis.Shared.Gui.dll')){ @{file=$name;sha256=(Get-FileHash -LiteralPath (Join-Path $hostRoot $name) -Algorithm SHA256).Hash.ToLowerInvariant()} }
$commit=git -C $repo rev-parse HEAD
@{schemaVersion=1;version='0.1.0';sourceCommit=$commit;hostContracts=$contracts;components=$components;selfContained=$true} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $output 'BUILD-INFO.json') -Encoding utf8
if(Get-ChildItem -LiteralPath $output -Recurse -File | Where-Object {$_.Name -like '*.local.json' -or $_.Extension -in @('.pdb','.log','.bak','.dmp')}){throw 'Private/debug files must not be packaged'}
if(Test-Path -LiteralPath ($output+'.zip')){throw 'ZIP already exists'}
Compress-Archive -Path (Join-Path $output '*') -DestinationPath ($output+'.zip')
$hash=(Get-FileHash -LiteralPath ($output+'.zip') -Algorithm SHA256).Hash.ToLowerInvariant()
[IO.File]::WriteAllText($output+'.zip.sha256',"$hash  $([IO.Path]::GetFileName($output)).zip`n")
Write-Output "CONNECTOR_OUTPUT=$output"
