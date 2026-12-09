param(
    [string]$SqlServer = 'localhost\SQLEXPRESS',
    [string]$EdgePath = (Join-Path ${env:ProgramFiles(x86)} 'Microsoft/Edge/Application/msedge.exe')
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
$project = Join-Path $root 'src/CampusEvents/CampusEvents.csproj'
$hook = Join-Path $PSScriptRoot 'EdgeClock.csproj'
$catalog = 'CemsL08Edge_' + [Guid]::NewGuid().ToString('N')
$scratch = Join-Path ([IO.Path]::GetTempPath()) $catalog
$server = $null
$created = $false
$processEnvironment = [Environment]::GetEnvironmentVariables('Process')
$changedEnvironment = @(
    'LESSON08_CATALOG', 'LESSON08_EDGE', 'LESSON08_BASE_URL', 'LESSON08_SQL_SERVER',
    'LESSON08_FIXED_CLOCK', 'LESSON08_PARTICIPANT_PASSWORD', 'DOTNET_STARTUP_HOOKS',
    'ConnectionStrings__DefaultConnection', 'ASPNETCORE_ENVIRONMENT', 'ASPNETCORE_URLS',
    'Logging__LogLevel__Default', 'Logging__LogLevel__Microsoft_EntityFrameworkCore',
    'SeedAccounts__Organizer__Email', 'SeedAccounts__Administrator__Email',
    'SeedAccounts__Organizer__Password', 'SeedAccounts__Administrator__Password'
)

Push-Location $root
try {
    $env:LESSON08_EDGE = (Resolve-Path -LiteralPath $EdgePath).Path
    $env:LESSON08_SQL_SERVER = $SqlServer
    $env:LESSON08_CATALOG = $catalog
    [IO.Directory]::CreateDirectory($scratch) | Out-Null

    dotnet build $hook --artifacts-path (Join-Path $scratch 'clock')
    if ($LASTEXITCODE) { throw 'Browser test clock failed to build.' }
    $clockAssembly = Get-ChildItem -LiteralPath (Join-Path $scratch 'clock/bin') -Recurse -Filter 'EdgeClock.dll' |
        Select-Object -First 1 -ExpandProperty FullName
    dotnet publish $project -c Debug -o (Join-Path $scratch 'app')
    if ($LASTEXITCODE) { throw 'Isolated browser app failed to publish.' }

    sqlcmd -S $SqlServer -E -C -b -d master -Q "CREATE DATABASE [$catalog];"
    if ($LASTEXITCODE) { throw 'Disposable catalog creation failed.' }
    $created = $true
    Write-Output "Isolated Edge catalog $catalog"

    $connection = [Data.SqlClient.SqlConnectionStringBuilder]::new()
    $connection['Data Source'] = $SqlServer
    $connection['Initial Catalog'] = $catalog
    $connection['Integrated Security'] = $true
    $connection['Encrypt'] = $true
    $connection['TrustServerCertificate'] = $true
    $env:ConnectionStrings__DefaultConnection = $connection.ConnectionString
    $migrationLog = dotnet ef database update --no-build -p $project -s $project -- --environment Testing 2>&1
    if ($LASTEXITCODE) { throw 'Migration failed on the disposable catalog.' }
    $migrationLog | Where-Object { $_ -match '^Applying migration' }
    sqlcmd -S $SqlServer -E -C -b -d $catalog -h -1 -W -Q @"
SET NOCOUNT ON;
SELECT CONCAT(DB_NAME(), ' bytes=', c.max_length, ' ', c.collation_name COLLATE DATABASE_DEFAULT,
    ' unique=', i.is_unique, ' delete=', f.delete_referential_action_desc COLLATE DATABASE_DEFAULT)
FROM sys.columns c
JOIN sys.indexes i ON c.object_id = i.object_id AND i.name = 'IX_Categories_Name'
CROSS JOIN sys.foreign_keys f
WHERE c.object_id = OBJECT_ID('dbo.Categories') AND c.name = 'Name'
    AND f.name = 'FK_Events_Categories_CategoryId';
"@
    if ($LASTEXITCODE) { throw 'Isolated schema check failed.' }

    $listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
    $listener.Start()
    try { $port = $listener.LocalEndpoint.Port } finally { $listener.Stop() }
    $env:LESSON08_BASE_URL = "http://127.0.0.1:$port"
    $env:ASPNETCORE_ENVIRONMENT = 'Development'
    $env:ASPNETCORE_URLS = $env:LESSON08_BASE_URL
    $env:Logging__LogLevel__Default = 'Warning'
    $env:Logging__LogLevel__Microsoft_EntityFrameworkCore = 'Warning'
    $env:SeedAccounts__Organizer__Email = 'organizer@campus.local'
    $env:SeedAccounts__Administrator__Email = 'admin@campus.local'
    $env:SeedAccounts__Organizer__Password = 'Az8!' + [Guid]::NewGuid().ToString('N')
    $env:SeedAccounts__Administrator__Password = 'Az8!' + [Guid]::NewGuid().ToString('N')
    $env:LESSON08_PARTICIPANT_PASSWORD = 'Az8!' + [Guid]::NewGuid().ToString('N')
    $env:LESSON08_FIXED_CLOCK = [DateTimeOffset]::UtcNow.ToOffset([TimeSpan]::FromHours(-4)).ToString('yyyy-MM-ddTHH:mm:sszzz')
    $env:DOTNET_STARTUP_HOOKS = $clockAssembly
    $server = Start-Process dotnet -ArgumentList 'CampusEvents.dll' -WorkingDirectory (Join-Path $scratch 'app') -PassThru -WindowStyle Hidden
    Write-Output "Browser host $env:LESSON08_BASE_URL, fixed clock $env:LESSON08_FIXED_CLOCK"

    $ready = $false
    for ($attempt = 0; $attempt -lt 50; $attempt++) {
        if ($server.HasExited) { throw 'Disposable web host exited before startup.' }
        curl.exe --silent --fail --max-time 2 "$env:LESSON08_BASE_URL/" --output NUL
        $ready = $LASTEXITCODE -eq 0
        if ($ready) { break }
        Start-Sleep -Milliseconds 300
    }
    if (!$ready) { throw 'Disposable web host failed to respond.' }

    node (Join-Path $PSScriptRoot 'verify.mjs')
    if ($LASTEXITCODE) { throw 'Edge walkthrough failed.' }
}
finally {
    try {
        if ($null -ne $server -and !$server.HasExited) {
            Stop-Process -Id $server.Id
            $server.WaitForExit()
        }
        if ($created) {
            sqlcmd -S $SqlServer -E -C -b -d master -h -1 -W -Q "SET NOCOUNT ON; ALTER DATABASE [$catalog] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [$catalog]; SELECT CONCAT('Matching disposable catalogs after cleanup: ',COUNT(*)) FROM sys.databases WHERE name=N'$catalog';"
            if ($LASTEXITCODE) { throw 'Disposable catalog cleanup failed.' }
        }
    }
    finally {
        foreach ($key in $changedEnvironment) {
            [Environment]::SetEnvironmentVariable($key, $processEnvironment[$key], 'Process')
        }
        Pop-Location
    }
}
