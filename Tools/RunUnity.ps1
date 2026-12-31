param(
    [Parameter(Mandatory=$true)][string]$Method,
    [Parameter(Mandatory=$true)][string]$LogFile,
    [string]$Unity = 'H:\Tools\Unity\6000.3.29f1\Editor\Unity.exe'
)
$ErrorActionPreference = 'Stop'
$project = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$log = [IO.Path]::GetFullPath($LogFile)
New-Item -ItemType Directory -Force (Split-Path $log) | Out-Null
$cache = Join-Path $project '.utmp'
New-Item -ItemType Directory -Force $cache | Out-Null
$env:TEMP = $cache
$env:TMP = $cache
$env:UPM_CACHE_ROOT = Join-Path $cache 'upm'
$env:GRADLE_USER_HOME = Join-Path $project 'Library\GradleUserHome'
$arguments = @('-batchmode','-nographics','-quit','-buildTarget','Android',
    '-refreshImportMode','OutOfProcess','-desiredWorkerCount','3',
    '-projectPath',('"' + $project + '"'),'-logFile',('"' + $log + '"'),
    '-upmLogFile',('"' + $log + '.upm"'),'-giCustomCacheLocation',('"' + $cache + '\gi"'),
    '-executeMethod',$Method)
$editor = Start-Process -FilePath $Unity -ArgumentList $arguments -WindowStyle Hidden -PassThru
$lastLength = -1L
$lastReads = -1L
$quietSince = [DateTime]::UtcNow
$helperLoaded = $false
while (-not $editor.HasExited) {
    Start-Sleep -Seconds 5
    $length = if (Test-Path $log) { (Get-Item $log).Length } else { 0L }
    $info = Get-CimInstance Win32_Process -Filter "ProcessId=$($editor.Id)" -ErrorAction SilentlyContinue
    if (-not $info) { break }
    $reads = [long]$info.ReadTransferCount
    if ($length -ne $lastLength) {
        $quietSince = [DateTime]::UtcNow
        $lastLength = $length
        $lastReads = $reads
        continue
    }
    # NTFS timestamps can remain unchanged while Unity holds its probe open.
    # Refresh only that editor's temporary probe after a stalled startup.
    if ([IntPtr]::Size -eq 8 -and ([DateTime]::UtcNow - $quietSince).TotalSeconds -gt 30) {
        $probe = Get-ChildItem (Join-Path $project 'Temp') -Filter 'FSTimeGet-*' -File -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($probe) {
            if (-not $helperLoaded) {
                Add-Type -Path (Join-Path $PSScriptRoot 'UnityProbeTime.cs')
                $helperLoaded = $true
            }
            [UnityProbeTime]::Refresh($editor.Id, $probe.FullName, $log) | Out-Null
        }
        $quietSince = [DateTime]::UtcNow
    }
}
$editor.WaitForExit()
exit $editor.ExitCode
