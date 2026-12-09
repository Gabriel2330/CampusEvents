$ErrorActionPreference = 'Stop'
$lab = Join-Path (Resolve-Path artifacts).Path ('asset-version-' + [guid]::NewGuid().ToString('N'))
$copy = Join-Path $lab 'source'
robocopy src/CampusEvents $copy /E /XD bin obj /NFL /NDL /NJH /NJS /NC /NS | Out-Null
if ($LASTEXITCODE -ge 8) { throw 'Disposable source copy failed.' }
$previous = @{}
$settings = @{ ASPNETCORE_ENVIRONMENT = 'Testing'; DOTNET_ENVIRONMENT = 'Testing' }
try {
    foreach ($key in $settings.Keys) {
        $previous[$key] = [Environment]::GetEnvironmentVariable($key, 'Process')
        [Environment]::SetEnvironmentVariable($key, $settings[$key], 'Process')
    }

    function Get-AssetReference($label) {
        $output = Join-Path $lab $label
        dotnet publish (Join-Path $copy 'CampusEvents.csproj') -c Release -o $output | Out-Host
        if ($LASTEXITCODE) { throw 'Asset probe publish failed.' }
        $listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
        $listener.Start()
        try { $url = "http://127.0.0.1:$($listener.LocalEndpoint.Port)" } finally { $listener.Stop() }
        $priorUrl = $env:ASPNETCORE_URLS
        $env:ASPNETCORE_URLS = $url
        $process = $null
        try {
            $process = Start-Process dotnet -ArgumentList 'CampusEvents.dll' -WorkingDirectory $output -PassThru -WindowStyle Hidden
            for ($i = 0; $i -lt 40; $i++) {
                $html = (curl.exe -fs --max-time 1 "$url/" 2>$null) -join ""
                if (!$LASTEXITCODE) {
                    $css = [regex]::Match($html, 'href="([^"]+site\.css\?v=[^"]+)"').Groups[1].Value
                    $js = [regex]::Match($html, 'src="([^"]+site\.js\?v=[^"]+)"').Groups[1].Value
                    if (!$css -or !$js) { throw 'Expected versioned URLs missing.' }
                    return [pscustomobject]@{ Css = $css; Js = $js }
                }
                if ($process.HasExited) { throw 'Asset probe host exited.' }
                Start-Sleep -Milliseconds 250
            }
            throw 'Asset probe did not respond.'
        } finally {
            if ($process -and !$process.HasExited) { Stop-Process -Id $process.Id; $process.WaitForExit() }
            $env:ASPNETCORE_URLS = $priorUrl
        }
    }

    $css = Join-Path $copy 'wwwroot/css/site.css'
    $before = Get-AssetReference 'before'
    Add-Content -LiteralPath $css -Value ':root { --version-probe: 1; }' -Encoding UTF8
    $after = Get-AssetReference 'after'
    if ($before.Css -eq $after.Css -or $before.Js -ne $after.Js) { throw 'Unexpected asset version behavior.' }
    Write-Output "CSS before: $($before.Css)"
    Write-Output "CSS after:  $($after.Css)"
    Write-Output "Unchanged JS: $($after.Js)"
} finally {
    foreach ($key in $previous.Keys) {
        [Environment]::SetEnvironmentVariable($key, $previous[$key], 'Process')
    }
}
