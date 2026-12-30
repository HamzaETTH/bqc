# From a clean checkout on Windows x64 with the .NET 10 SDK or later.
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $root = Join-Path $PSScriptRoot 'build_temp'
    $publish = Join-Path $root ("publish-" + [guid]::NewGuid().ToString("N"))
    $archive = Join-Path $root 'BQC-Plus-win-x64.zip'

    dotnet publish src/Flyout/Desktop -c Release -r win-x64 --self-contained false -p:DebugType=None -p:DebugSymbols=false -o $publish
    if ($LASTEXITCODE) { throw 'Flyout build failed' }

    # Keep the distribution list explicit. Microsoft delivers its Windows
    # components through NuGet on first use, after the user's approval.
    $files = @(
        'Bqc.Flyout.exe', 'Bqc.Flyout.dll', 'Bqc.Flyout.deps.json', 'Bqc.Flyout.runtimeconfig.json',
        'bqcctl.exe', 'bqcctl.dll', 'bqcctl.deps.json', 'bqcctl.runtimeconfig.json',
        'FLYOUT.md', 'LICENSE.txt', 'NOTICE.txt', 'BluetoothAudioSwitch.LICENSE.txt', 'DotNet.LICENSE.txt'
    )
    $inputs = foreach ($file in $files) {
        (Get-Item -LiteralPath (Join-Path $publish $file)).FullName
    }
    Compress-Archive -LiteralPath $inputs -DestinationPath $archive -Force
    Get-FileHash -LiteralPath $archive -Algorithm SHA256
}
finally { Pop-Location }
