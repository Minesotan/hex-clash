# Builds the Windows and Linux release packages into dist/.
#   dist/HexClash-win64.zip          (Windows 10/11 x64)
#   dist/HexClash-linux-x64.tar.gz   (Linux x64; built with tar via WSL when available so the executable bit is kept)
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
$common = @("-c", "Release", "--self-contained", "true", "-p:PublishSingleFile=true",
            "-p:EnableCompressionInSingleFile=true", "-p:DebugType=none", "-nologo", "-v", "q")
$docs = @("LICENSE", "NOTICE", "THIRD-PARTY-NOTICES.txt", "src/HexClash/Assets/Fonts/OFL.txt")

foreach ($rid in "win-x64", "linux-x64") {
    $out = "dist/$rid/HexClash"
    if (Test-Path "dist/$rid") { Remove-Item -Recurse -Force "dist/$rid" }
    dotnet publish src/HexClash/HexClash.csproj -r $rid -o $out @common
    if ($LASTEXITCODE -ne 0) { throw "publish failed for $rid" }
    Copy-Item $docs $out
    Copy-Item PLAYER-README.txt "$out/README.txt"
}

Compress-Archive -Path dist/win-x64/HexClash -DestinationPath dist/HexClash-win64.zip -Force

$tar = "dist/HexClash-linux-x64.tar.gz"
if (Test-Path $tar) { Remove-Item $tar }
$wsl = Get-Command wsl.exe -ErrorAction SilentlyContinue
if ($wsl -and (wsl.exe -l -q 2>$null)) {
    $linuxDist = (wsl.exe wslpath -a ((Resolve-Path dist/linux-x64).Path -replace '\\', '/')).Trim()
    wsl.exe bash -c "cd '$linuxDist' && chmod +x HexClash/HexClash && tar -czf ../HexClash-linux-x64.tar.gz HexClash"
} else {
    # Fallback: Git's tar. Players may need "chmod +x HexClash" after extracting.
    tar -czf $tar -C dist/linux-x64 HexClash
}
Get-Item dist/HexClash-win64.zip, $tar | Select-Object Name, @{n = 'MB'; e = { [math]::Round($_.Length / 1MB, 1) } }
