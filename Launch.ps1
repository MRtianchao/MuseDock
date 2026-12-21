$ErrorActionPreference = 'Stop'
$family='Facebook.Muse_8xx8rvfyw5nnt'
$pkg=Get-AppxPackage -Name Facebook.Muse | Where-Object PackageFamilyName -eq $family | Select-Object -First 1
if (!$pkg) { throw 'Muse package not installed' }
$exe=Join-Path $pkg.InstallLocation 'Muse.Root.exe'
if (!(Test-Path -LiteralPath $exe)) {throw 'Muse.Root.exe missing'}
if ($env:MUSED_MODE -eq 'check') { Write-Output $pkg.Version; exit 0 }
$proxy=$env:MUSED_PROXY
if ($proxy -and $proxy -notmatch '^http://[a-zA-Z0-9.-]+:[0-9]{1,5}$') {throw 'Invalid proxy'}
$command=@"
    `$si=New-Object Diagnostics.ProcessStartInfo
    `$si.FileName='$($exe.Replace("'","''"))'
    `$si.WorkingDirectory='$($pkg.InstallLocation.Replace("'","''"))'
    `$si.UseShellExecute=`$false
    if ('$proxy') {
        `$si.EnvironmentVariables.Remove('NO_PROXY')
        `$si.EnvironmentVariables.Remove('ALL_PROXY')
        `$si.EnvironmentVariables['HTTP_PROXY']='$proxy'
        `$si.EnvironmentVariables['HTTPS_PROXY']='$proxy'
        `$si.EnvironmentVariables['WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS']='--proxy-server=$proxy'
    } else {
        foreach (`$k in 'HTTP_PROXY','HTTPS_PROXY','ALL_PROXY','WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS'){ `$si.EnvironmentVariables.Remove(`$k) }
    }
    [Diagnostics.Process]::Start(`$si) | Out-Null
"@
$arg='-NoProfile -NonInteractive -WindowStyle Hidden -Command "'+$command+'"'
Invoke-CommandInDesktopPackage -PackageFamilyName $family -AppId App -Command "$env:WINDIR\System32\WindowsPowerShell\v1.0\powershell.exe" -Args $arg
