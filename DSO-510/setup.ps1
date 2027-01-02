# Takes the files of the original project that this folder does not keep. Run setup.cmd.
param([string]$Archive)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$work = Join-Path ([IO.Path]::GetTempPath()) ([IO.Path]::GetRandomFileName())
New-Item -ItemType Directory "$work\src" | Out-Null
try {
    if ($Archive) { $file = (Resolve-Path $Archive).Path }
    else {
        $url = (Get-Content "$root\base\archive.txt" | Where-Object { $_ -and !$_.StartsWith('#') } | Select-Object -First 1).Trim()
        $file = "$work\base.tar.gz"
        Write-Host "Download $url"
        & curl.exe -fL --retry 3 -o $file $url
        if ($LASTEXITCODE) { throw 'The download failed.' }
    }
    & "$env:SystemRoot\System32\tar.exe" -xzf $file -C "$work\src" --strip-components=1
    if ($LASTEXITCODE) { throw 'tar failed.' }
    foreach ($line in [IO.File]::ReadAllLines("$root\base\files.txt")) {
        if (!$line -or $line.StartsWith('#')) { continue }
        $to, $from = $line.Split('|')
        if (!$from) { $from = $to }
        $target = Join-Path $root $to
        if (Test-Path -LiteralPath $target) { continue }
        [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target)) | Out-Null
        [IO.File]::Copy((Join-Path "$work\src" $from), $target)
    }
} finally { Remove-Item -Recurse -Force $work }
