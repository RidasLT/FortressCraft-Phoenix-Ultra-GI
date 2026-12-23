$ErrorActionPreference='Stop'
Push-Location $PSScriptRoot
try {
    $release=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../releases/testing/v0.3.3'))
    if((Test-Path -LiteralPath $release) -or (Test-Path ../../releases/stable/v0.3.3)){throw "Version already exists: $release"}
    foreach($test in 'Test','FoundationTests','HighlightTests','SoftnessTests','IntensityTests','AdvancedTests','GraphicsTests','SpotRegressionTests','SpotPageMatrix','SpotIntegrationTests'){
        dotnet build tests -c Release --no-incremental "-p:StartupObject=$test" | Select-Object -Last 5
        if($LASTEXITCODE){throw 'tests build'}
        dotnet tests/bin/Release/net10.0/Foundation.dll | Tee-Object -FilePath "$test.txt" | Select-Object -Last 1
        if($LASTEXITCODE){throw $test}
    }
    python tests/layout.py | Tee-Object -FilePath layout.txt
    if($LASTEXITCODE){throw 'layout'}
    dotnet build src -c Release --no-incremental | Tee-Object -FilePath build.txt
    if($LASTEXITCODE){throw 'build'}
    & ./Compare022.ps1 | Tee-Object Compare022.txt
    $id='InferSSD.PhoenixReflections'
    $dest="stage/$id/1"
    $dll="src/bin/Release/netstandard2.1/$id.dll"
    $plugin="$dest/plugin_$id.dll"
    New-Item -ItemType Directory -Force -Path $dest | Out-Null
    Copy-Item -LiteralPath $dll -Destination $plugin
    Copy-Item -LiteralPath src/mod.config -Destination $dest
    if ((Get-FileHash $plugin).Hash -ne (Get-FileHash $dll).Hash) { throw 'DLL mismatch' }
    if (([xml](Get-Content "$dest/mod.config" -Raw)).ModConfiguration.Id -cne $id) {throw 'Manifest mismatch'}
    $files=@(Get-ChildItem stage -Recurse -File -Force)
    if ($files.Count -ne 2) {throw 'Unexpected files'}
    & ./verify-metadata.ps1 | Tee-Object metadata.txt
    New-Item -ItemType Directory -Path $release | Out-Null
    $zip=Join-Path $release 'Phoenix-Graphics-0.3.3.zip'
    Compress-Archive -LiteralPath "stage/$id" -DestinationPath $zip
    $archive=[IO.Compression.ZipFile]::OpenRead((Resolve-Path $zip))
    try {
        if ($archive.Entries.Count -ne 2) {throw 'Invalid archive'}
        foreach ($file in $files) {
            $entry=$archive.GetEntry("$id/1/"+$file.Name)
            $stream=$entry.Open()
            try {if ((Get-FileHash -InputStream $stream).Hash -ne (Get-FileHash $file.FullName).Hash){throw 'ZIP mismatch'}}
            finally {$stream.Dispose()}
        }
    } finally {$archive.Dispose()}
    Get-FileHash $zip,$plugin,"$dest/mod.config" | ForEach-Object {
        $name=if($_.Path -eq $zip){[IO.Path]::GetFileName($zip)}else{[IO.Path]::GetRelativePath((Resolve-Path stage).Path,$_.Path).Replace('\','/')}
        $_.Hash+'  '+$name
    } | Set-Content "$release/SHA256SUMS.txt" -Encoding ascii
    Copy-Item -LiteralPath ReleaseNotes.md -Destination "$release/CHANGELOG.md"
    Copy-Item -LiteralPath STATUS.md -Destination "$release/STATUS.md"
    Get-Content "$release/SHA256SUMS.txt"
    $zip
} finally {Pop-Location}


