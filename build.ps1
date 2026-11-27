param([switch]$BuildOnly)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$version = '1.0.4191.47'
$expected = 'F492BBF547D0DA329553B6727435B677579B1E9F91CC9E4A1AD029366D5F23D0'
$vendor = Join-Path $root 'vendor'
$build = Join-Path $root 'build'
New-Item -ItemType Directory -Force -Path $vendor,$build | Out-Null
$package = Join-Path $vendor "Microsoft.Web.WebView2.$version.nupkg"
if (!(Test-Path -LiteralPath $package)) {
    $uri = "https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/$version/microsoft.web.webview2.$version.nupkg"
    Invoke-WebRequest -Uri $uri -OutFile $package -UseBasicParsing
}
if ((Get-FileHash -LiteralPath $package -Algorithm SHA256).Hash -ne $expected) {
    throw "WebView2 SDK SHA-256 mismatch: $package"
}

Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [System.IO.Compression.ZipFile]::OpenRead($package)
try {
    $files = @{
        'lib/net462/Microsoft.Web.WebView2.Core.dll' = (Join-Path $build 'Microsoft.Web.WebView2.Core.dll')
        'lib/net462/Microsoft.Web.WebView2.WinForms.dll' = (Join-Path $build 'Microsoft.Web.WebView2.WinForms.dll')
        'runtimes/win-x64/native/WebView2Loader.dll' = (Join-Path $build 'WebView2Loader.dll')
        'LICENSE.txt' = (Join-Path $vendor 'WebView2-LICENSE.txt')
        'NOTICE.txt' = (Join-Path $vendor 'WebView2-NOTICE.txt')
    }
    foreach ($file in $files.GetEnumerator()) {
        [System.IO.Compression.ZipFileExtensions]::ExtractToFile($zip.GetEntry($file.Key), $file.Value, $true)
    }
} finally { $zip.Dispose() }

$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw 'The Windows .NET Framework x64 C# compiler is required.' }
$core = Join-Path $build 'Microsoft.Web.WebView2.Core.dll'
$forms = Join-Path $build 'Microsoft.Web.WebView2.WinForms.dll'
$loader = Join-Path $build 'WebView2Loader.dll'
$source = Join-Path $root 'src\Program.cs'
$desktop = Join-Path $root 'src\DesktopCapture.cs'
$html = Join-Path $root 'src\recorder.html'
$manifest = Join-Path $root 'src\app.manifest'
$icon = Join-Path $root 'assets\ScreenRecoder.ico'
$output = Join-Path $build 'ScreenRecoder.exe'
$compilerArgs = @(
    '/nologo','/target:winexe','/platform:x64','/optimize+','/utf8output','/codepage:65001',
    '/reference:System.Windows.Forms.dll','/reference:System.Drawing.dll',
    "/reference:$core","/reference:$forms","/win32manifest:$manifest","/win32icon:$icon","/out:$output",
    "/resource:$core,Microsoft.Web.WebView2.Core.dll","/resource:$forms,Microsoft.Web.WebView2.WinForms.dll",
    "/resource:$loader,WebView2Loader.dll","/resource:$html,ScreenRecoder.html",
    "/resource:$(Join-Path $vendor 'WebView2-LICENSE.txt'),WebView2-LICENSE.txt",
    "/resource:$(Join-Path $vendor 'WebView2-NOTICE.txt'),WebView2-NOTICE.txt",
    $source,$desktop
)
& $compiler @compilerArgs
if ($LASTEXITCODE -ne 0) { throw "C# compilation failed ($LASTEXITCODE)." }
if (!$BuildOnly) {
    $release = Join-Path $root 'ScreenRecoder.exe'
    Copy-Item -LiteralPath $output -Destination $release -Force
    $output = $release
}
Get-Item -LiteralPath $output | Select-Object FullName,Length
