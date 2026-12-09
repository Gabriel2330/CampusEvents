param([string]$PublishDirectory = 'artifacts/lesson09-publish')

$ErrorActionPreference = 'Stop'
$publish = (Resolve-Path -LiteralPath $PublishDirectory).Path
$catalog = 'CemsL09Release_' + [guid]::NewGuid().ToString('N')
$settings = @{
    ConnectionStrings__DefaultConnection = "Server=localhost\SQLEXPRESS;Database=$catalog;Integrated Security=True;Encrypt=True;TrustServerCertificate=True;Connect Timeout=2;Pooling=False"
    Scheduling__TimeZoneId = 'UTC'
    ASPNETCORE_ENVIRONMENT = 'Production'
    DOTNET_ENVIRONMENT = 'Production'
    Logging__LogLevel__Default = 'Warning'
}
$previous = @{}
$process = $null
$created = $false
Add-Type -AssemblyName System.Net.Http
$client = [Net.Http.HttpClient]::new()
$client.Timeout = [TimeSpan]::FromSeconds(15)

function Invoke-LabSql($database, $query) {
    & sqlcmd -S 'localhost\SQLEXPRESS' -d $database -E -C -b -I -h -1 -W -Q "SET NOCOUNT ON; $query"
    if ($LASTEXITCODE) { throw 'Isolated SQL command failed.' }
}

function Start-LabHost {
    $script:process = Start-Process dotnet -ArgumentList 'CampusEvents.dll' -WorkingDirectory $publish -PassThru -WindowStyle Hidden
    for ($attempt = 0; $attempt -lt 40; $attempt++) {
        if ($process.HasExited) { throw 'The local Release host exited before startup.' }
        curl.exe -s --fail --max-time 1 "$base/" -o NUL
        if (!$LASTEXITCODE) { return }
        Start-Sleep -Milliseconds 250
    }
    throw 'The local Release host did not respond.'
}

function Stop-LabHost {
    if ($process -and !$process.HasExited) {
        Stop-Process -Id $process.Id
        $process.WaitForExit()
    }
}

function Get-LabCatalog {
    $html = $client.GetStringAsync("$base/Events").GetAwaiter().GetResult()
    if (!$html.Contains('Lesson 09 synthetic Release Event')) { throw 'The persisted Event is missing.' }
    $html
}

function Send-LabForm($path, $tokenPath, $fields) {
    $html = $client.GetStringAsync("$base$tokenPath").GetAwaiter().GetResult()
    $token = [regex]::Match($html, 'name="__RequestVerificationToken"[^>]+value="([^"]+)"').Groups[1].Value
    if (!$token) { throw 'Expected antiforgery token missing.' }
    $body = [Collections.Generic.Dictionary[string,string]]::new()
    foreach ($key in $fields.Keys) { $body.Add($key, $fields[$key]) }
    $body.Add('__RequestVerificationToken', [Net.WebUtility]::HtmlDecode($token))
    $content = [Net.Http.FormUrlEncodedContent]::new($body)
    try {
        $response = $client.PostAsync("$base$path", $content).GetAwaiter().GetResult()
        try {
            if (!$response.IsSuccessStatusCode) { throw "Form action $path returned HTTP $([int]$response.StatusCode)." }
            $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()
        } finally { $response.Dispose() }
    } finally { $content.Dispose() }
}

try {
    $listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
    $listener.Start()
    try { $base = "http://127.0.0.1:$($listener.LocalEndpoint.Port)" } finally { $listener.Stop() }
    $settings.ASPNETCORE_URLS = $base
    foreach ($key in $settings.Keys) {
        $previous[$key] = [Environment]::GetEnvironmentVariable($key, 'Process')
        [Environment]::SetEnvironmentVariable($key, $settings[$key], 'Process')
    }
    Invoke-LabSql master "CREATE DATABASE [$catalog];"
    $created = $true
    dotnet ef database update --project src/CampusEvents/CampusEvents.csproj --no-build --configuration Release -- --environment Testing
    if ($LASTEXITCODE) { throw 'Migration of the isolated Release catalog failed.' }
    Invoke-LabSql $catalog @"
IF DB_NAME() <> N'$catalog' THROW 50000, 'Unexpected fixture database.', 1;
INSERT dbo.AspNetUsers (Id, DisplayName, EmailConfirmed, PhoneNumberConfirmed, TwoFactorEnabled, LockoutEnabled, AccessFailedCount)
VALUES (N'lesson09-release-owner', N'Fictional Organizer', 0, 0, 0, 0, 0),
       (N'lesson09-release-participant', N'Fictional Participant', 0, 0, 0, 0, 0);
INSERT dbo.Categories (Name) VALUES (N'Laboratory');
INSERT dbo.Events (Title, Description, Location, StartDateTime, EndDateTime, Capacity, Status, CreatedAt, CategoryId, OrganizerId)
VALUES (N'Lesson 09 synthetic Release Event', N'Fictional Event', N'Laboratory',
    DATEADD(day, 1, SYSUTCDATETIME()), DATEADD(day, 2, SYSUTCDATETIME()), 5, 1, SYSUTCDATETIME(), 1, N'lesson09-release-owner');
INSERT dbo.Registrations (UserId, EventId, CreatedAt)
VALUES (N'lesson09-release-participant', 1, SYSUTCDATETIME());
"@
    Start-LabHost
    $html = Get-LabCatalog
    foreach ($pattern in 'href="([^"]+site[^"]*\.css[^"]*)"', 'src="([^"]+site[^"]*\.js[^"]*)"') {
        $asset = [regex]::Match($html, $pattern).Groups[1].Value
        if (!$asset) { throw 'Expected asset reference missing.' }
        $request = [Net.Http.HttpRequestMessage]::new([Net.Http.HttpMethod]::Get, [Uri]::new([Uri]$base, $asset))
        $request.Headers.AcceptEncoding.ParseAdd('br, gzip')
        $response = $client.SendAsync($request).GetAwaiter().GetResult()
        try {
            if (!$response.IsSuccessStatusCode) { throw 'Asset delivery failed.' }
            Write-Output "Asset $asset status=$([int]$response.StatusCode) encoding=$($response.Content.Headers.ContentEncoding) cache=$($response.Headers.CacheControl) etag=$($response.Headers.ETag)"
            if ($response.Headers.ETag) {
                $conditional = [Net.Http.HttpRequestMessage]::new([Net.Http.HttpMethod]::Get, $request.RequestUri)
                $conditional.Headers.AcceptEncoding.ParseAdd('br, gzip')
                $conditional.Headers.IfNoneMatch.Add($response.Headers.ETag)
                $validation = $client.SendAsync($conditional).GetAwaiter().GetResult()
                try {
                    Write-Output "Conditional asset request returned HTTP $([int]$validation.StatusCode)."
                } finally {
                    $validation.Dispose()
                    $conditional.Dispose()
                }
            }
        } finally {
            $response.Dispose()
            $request.Dispose()
        }
    }
    Stop-LabHost
    # Mutate through the published binary on loopback without Production-only secure cookies.
    $env:ASPNETCORE_ENVIRONMENT = 'Testing'
    $env:DOTNET_ENVIRONMENT = 'Testing'
    Start-LabHost
    $email = 'release-probe@example.test'
    $password = 'Az8!' + [guid]::NewGuid().ToString('N')
    $signup = Send-LabForm '/Account/Register' '/Account/Register' @{
        DisplayName = 'Synthetic Release participant'; Email = $email; Password = $password; ConfirmPassword = $password
    }
    $null = Send-LabForm '/Account/Login' '/Account/Login' @{ Email = $email; Password = $password }
    $registered = Send-LabForm '/Registrations/Register/1' '/Events/Details/1' @{}
    if (!$registered.Contains('Registration confirmed.')) { throw 'Application registration failed.' }
    $registrationId = Invoke-LabSql $catalog "SELECT r.Id FROM dbo.Registrations r JOIN dbo.AspNetUsers u ON u.Id=r.UserId WHERE r.EventId=1 AND u.Email=N'$email';"
    if ("$registrationId" -notmatch '^\d+$') { throw 'SQL did not find the new registration.' }
    Stop-LabHost
    Start-LabHost
    $null = Send-LabForm '/Account/Login' '/Account/Login' @{ Email = $email; Password = $password }
    $mine = $client.GetStringAsync("$base/Registrations/Mine").GetAwaiter().GetResult()
    if (!$mine.Contains('Lesson 09 synthetic Release Event')) { throw 'Registration missing after restart.' }
    $cancelled = Send-LabForm "/Registrations/Cancel/$registrationId" '/Registrations/Mine' @{}
    if (!$cancelled.Contains('Your Registration was cancelled')) { throw 'Application cancellation failed.' }
    Stop-LabHost
    $env:ASPNETCORE_ENVIRONMENT = 'Production'
    $env:DOTNET_ENVIRONMENT = 'Production'
    Start-LabHost
    $remaining = Invoke-LabSql $catalog "SELECT COUNT(*) FROM dbo.Registrations WHERE EventId=1; SELECT COUNT(*) FROM dbo.Registrations WHERE Id=$registrationId;"
    if (($remaining -join ',') -ne '1,0') { throw 'Unexpected registration state after restart.' }
    Write-Output 'Application registration and cancellation survived separate Release restarts (SQL final total=1, cancelled row=0).'
    $null = Get-LabCatalog
    $details = $client.GetStringAsync("$base/Events/Details/1").GetAwaiter().GetResult()
    if ($details -notmatch 'Current registrations</dt>\s*<dd>1</dd>') {
        throw 'The persisted Registration count is missing from Details.'
    }
    Write-Output "Catalog $catalog rendered the persisted Event across restart and showed one persisted Registration."
    Invoke-LabSql master "ALTER DATABASE [$catalog] SET OFFLINE WITH ROLLBACK IMMEDIATE;"
    try {
        $failure = $client.GetAsync("$base/Events").GetAwaiter().GetResult()
        try {
            $body = $failure.Content.ReadAsStringAsync().GetAwaiter().GetResult()
            if ([int]$failure.StatusCode -ne 500 -or !$body.Contains('Return to Events') -or $body.Contains($catalog)) {
                throw 'The isolated SQL outage did not produce the expected generic response.'
            }
            Write-Output 'Isolated SQL outage produced generic HTTP 500 without the catalog name.'
        } finally { $failure.Dispose() }
    } finally {
        Invoke-LabSql master "ALTER DATABASE [$catalog] SET ONLINE;"
    }
    $null = Get-LabCatalog
    Write-Output 'Catalog recovered after bringing the isolated database online.'
} finally {
    try {
        Stop-LabHost
        $client.Dispose()
        if ($created) {
            Invoke-LabSql master "ALTER DATABASE [$catalog] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [$catalog]; SELECT COUNT(*) FROM sys.databases WHERE name=N'$catalog';"
        }
    } finally {
        foreach ($key in $previous.Keys) {
            [Environment]::SetEnvironmentVariable($key, $previous[$key], 'Process')
        }
    }
}
