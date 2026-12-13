param([ValidateSet("Sideband","Test")][string]$name="Sideband",[ValidateSet("winexe","exe")][string]$target="winexe")
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
$fx = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$csc = (Get-ChildItem "$env:ProgramFiles\dotnet\sdk\*\Roslyn\bincore\csc.dll" | Sort-Object LastWriteTime -Descending | Select-Object -First 1).FullName
$libs = ('mscorlib','System','System.Core','System.Xml','System.Xaml','System.Windows.Forms','System.Drawing','System.Runtime','System.Security','System.Web.Extensions','WPF\WindowsBase','WPF\PresentationCore','WPF\PresentationFramework','WPF\UIAutomationClient','WPF\UIAutomationTypes','System.ObjectModel','System.Collections','System.Threading.Tasks') | ForEach-Object {"/r:$fx\$_.dll"}
$args2 = @()
if(Test-Path "$name.ico"){$args2+="/win32icon:$name.ico"}
if(Test-Path "$name.manifest"){$args2+="/win32manifest:$name.manifest"}
# Only ship production sources, even if extra local .cs files are present.
$sources = @(
    'App.cs', 'BackgroundReply.cs', 'BridgeSettings.cs', 'CloseMotion.cs', 'Floating.cs',
    'LocalBridge.cs', 'Motion.cs', 'Placement.cs', 'QQ.cs', 'SignalMotion.cs'
)
if($name -eq 'Test'){
    $sources += @('tests\Tests.cs', 'tests\TestRunner.cs')
    $args2 += '/main:Sideband.TestRunner'
    $target = 'exe'
}
dotnet $csc /noconfig /nostdlib /nologo /deterministic+ /optimize+ /utf8output /codepage:65001 /target:$target /out:$name.exe /resource:Panel.xaml,Panel.xaml @libs @args2 @sources
} finally { Pop-Location }
if($LASTEXITCODE -ne 0){throw "Compilation failed"}
