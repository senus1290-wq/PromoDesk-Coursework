[CmdletBinding()]
param(
    [switch] $Build,
    [switch] $PrepareDemo,
    [string] $OutputDirectory = (Join-Path $PSScriptRoot '..\artifacts\Screenshots')
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
if ($Build) {
    $msbuild = Get-Command MSBuild.exe -ErrorAction SilentlyContinue
    if ($msbuild) { $builder = $msbuild.Source }
    else {
        $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
        if (!(Test-Path -LiteralPath $vswhere)) { throw 'Install Visual Studio with .NET desktop development.' }
        $builder = & $vswhere -latest -products '*' -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
        if (!$builder) { throw 'MSBuild not found. Install .NET desktop development and the .NET 4.7.2 targeting pack.' }
    }
    & $builder (Join-Path $root 'PromoDesk.sln') /m /t:Build /p:Configuration=Release '/p:Platform=Any CPU' /verbosity:minimal
    if ($LASTEXITCODE -ne 0) { throw 'Release build failed.' }
    & (Join-Path $root 'Checks\bin\Release\PromoDesk.Checks.exe')
    if ($LASTEXITCODE -ne 0) { throw 'PromoDesk.Checks failed.' }
}

$exe = Join-Path $root 'PromoDesk.Start\bin\Release\PromoDesk.Start.exe'
if (!(Test-Path -LiteralPath $exe) -or !(Test-Path -LiteralPath "$exe.config")) {
    throw 'Release files not found. Use -Build or build PromoDesk.Start in Release first.'
}

$localdb = Get-Command SqlLocalDB.exe -ErrorAction SilentlyContinue
if ($localdb) { $tool = $localdb.Source }
else {
    $tool = Get-ChildItem -Path "$env:ProgramFiles\Microsoft SQL Server\*\Tools\Binn\SqlLocalDB.exe" -ErrorAction SilentlyContinue |
        Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
    if (!$tool) { throw 'Install SQL Server Express LocalDB from Visual Studio Installer (Individual components).' }
}
$instance = 'PromoDeskDemo'
$names = @(& $tool info)
if ($LASTEXITCODE -ne 0) { throw 'SqlLocalDB info failed.' }
if ($names -notcontains $instance) {
    if (!$PrepareDemo) { throw 'LocalDB demo not found. Run Tools\Capture.ps1 -PrepareDemo once.' }
    & $tool create $instance
    if ($LASTEXITCODE -ne 0) { throw 'Could not create PromoDeskDemo LocalDB instance.' }
}
& $tool start $instance
if ($LASTEXITCODE -ne 0) { throw 'Could not start PromoDeskDemo LocalDB instance.' }

Add-Type -AssemblyName System.Data
$connection = 'Data Source=(localdb)\PromoDeskDemo;Initial Catalog=PromoDeskDemo;Integrated Security=True;Connect Timeout=30;Application Name=PromoDesk Capture'
$db = New-Object System.Data.SqlClient.SqlConnection ($connection.Replace('Initial Catalog=PromoDeskDemo;', 'Initial Catalog=master;'))
try {
    $db.Open()
    $cmd = $db.CreateCommand()
    $cmd.CommandTimeout = 90
    $cmd.CommandText = "SELECT CASE WHEN DB_ID(N'PromoDeskDemo') IS NULL THEN 0 ELSE 1 END;"
    if ($cmd.ExecuteScalar() -eq 0) {
        if (!$PrepareDemo) { throw 'Demo database missing. Use -PrepareDemo.' }
        $sql = [IO.File]::ReadAllText((Join-Path $root 'Database\Setup.sql'), [Text.Encoding]::UTF8)
        $sql = $sql.Replace('PromoDeskCourse', 'PromoDeskDemo')
        foreach ($batch in [regex]::Split($sql, '(?im)^[ \t]*GO[ \t]*\r?$')) {
            if (![string]::IsNullOrWhiteSpace($batch)) {
                $cmd.CommandText = $batch
                [void] $cmd.ExecuteNonQuery()
            }
        }
    }
    $db.ChangeDatabase('PromoDeskDemo')
    $cmd.CommandText = "SELECT COUNT(*) FROM sys.extended_properties WHERE class = 0 AND name = N'PromoDeskDemoVersion' AND CONVERT(nvarchar(10),value) = N'1';"
    if ($cmd.ExecuteScalar() -ne 1) { throw 'Unknown database in PromoDeskDemo. No changes have been made to existing tables.' }
    $cmd.Dispose()
}
finally { $db.Dispose() }

$folder = [IO.Directory]::CreateDirectory([IO.Path]::GetFullPath($OutputDirectory)).FullName
$old = $env:PROMODESK_DEMO_CONNECTION
try {
    $env:PROMODESK_DEMO_CONNECTION = $connection
    $parameters = '--capture "' + $folder.TrimEnd('\') + '"'
    $start = New-Object System.Diagnostics.ProcessStartInfo
    $start.FileName = $exe
    $start.Arguments = $parameters
    $start.UseShellExecute = $false
    $process = [Diagnostics.Process]::Start($start)
    if (!$process.WaitForExit(120000)) {
        $process.Kill()
        throw 'WPF application did not finish within 120 seconds.'
    }
    if ($process.ExitCode -ne 0) {
        $log = Join-Path $folder 'capture-error.txt'
        if (Test-Path -LiteralPath $log) { Get-Content -LiteralPath $log -Encoding UTF8 }
        throw "Capture exited with code $($process.ExitCode)."
    }
}
finally { $env:PROMODESK_DEMO_CONNECTION = $old }

foreach ($file in '01.png', '02.png', '03.png', '04.png', 'Daily.xlsx') {
    $item = Get-Item -LiteralPath (Join-Path $folder $file)
    if ($item.Length -lt 1024) { throw "Unexpected size: $file" }
    Write-Host $item.FullName
}
