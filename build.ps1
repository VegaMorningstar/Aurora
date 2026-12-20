# Builds AuroraVisualizer.exe from src\ with the C# compiler that ships with Windows.
# That compiler only knows C# 5, so newer syntax (such as $"" strings) will not build.
$app = "$PSScriptRoot\AuroraVisualizer.exe"
$new = "$PSScriptRoot\AuroraVisualizer.new.exe"
$net = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$wpf = "$net\WPF"       # for playing MP3s and for the playlist window

$resources = @("/resource:$PSScriptRoot\src\Library.xaml,Library.xaml")
$resources += Get-ChildItem "$PSScriptRoot\emoji\*.png" | ForEach-Object { "/resource:$($_.FullName),$($_.Name)" }
$resources += Get-ChildItem "$PSScriptRoot\globe\*" -Include *.jpg, *.ttf, stars.txt | ForEach-Object { "/resource:$($_.FullName),$($_.Name)" }
$sources = (Get-ChildItem "$PSScriptRoot\src\*.cs", "$PSScriptRoot\lib\*.cs").FullName

& "$net\csc.exe" /nologo /target:winexe /unsafe /optimize+ /platform:x64 "/out:$new" "/win32icon:$PSScriptRoot\icon.ico" `
    /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Management.dll /r:System.Xaml.dll `
    "/r:$wpf\PresentationCore.dll" "/r:$wpf\PresentationFramework.dll" "/r:$wpf\WindowsBase.dll" "/r:$wpf\WindowsFormsIntegration.dll" `
    $resources $sources
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }     # the app already there is left alone

# A running app cannot be overwritten, but it can be renamed. It keeps going until it is
# closed, and a later build clears the renamed copy away.
if (Test-Path $app) { Move-Item $app "$PSScriptRoot\AuroraVisualizer.old$(Get-Random).exe" }
Move-Item $new $app
Get-ChildItem "$PSScriptRoot\AuroraVisualizer.old*.exe" | Remove-Item -ErrorAction SilentlyContinue

if (-not (Test-Path "$PSScriptRoot\songs-folder.txt")) { Copy-Item "$PSScriptRoot\songs-folder.example.txt" "$PSScriptRoot\songs-folder.txt" }
if (-not (Test-Path "$PSScriptRoot\quotes.txt")) { Copy-Item "$PSScriptRoot\quotes.example.txt" "$PSScriptRoot\quotes.txt" }
exit 0
