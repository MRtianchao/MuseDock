param([switch]$Test)

$ErrorActionPreference = 'Stop'
$fx = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$flags = @(
    '/nologo', '/optimize+', '/platform:x64',
    '/win32icon:Muse.ico', '/resource:Muse.ico,Muse.ico',
    '/resource:Launch.ps1,Launch.ps1', '/resource:Main.xaml,Main.xaml',
    "/r:$fx\WPF\PresentationCore.dll", "/r:$fx\WPF\PresentationFramework.dll",
    "/r:$fx\WPF\WindowsBase.dll", '/r:System.Security.dll', '/r:System.Xaml.dll',
    '/r:System.Web.Extensions.dll', '/r:System.Management.dll'
)
if ($Test) {
    $flags += @('/define:TEST', '/target:exe', '/out:Check.exe', 'Check.cs', 'ProxyTests.cs')
} else {
    $flags += @('/target:winexe', '/out:MuseDock.exe')
}

Push-Location -LiteralPath $PSScriptRoot
try {
    & "$fx\csc.exe" @flags App.cs Profiles.cs Host.cs Socks.cs ProxyRuntime.cs ProxyPanel.cs Tray.cs
    if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
} finally {
    Pop-Location
}
