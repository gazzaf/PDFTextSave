[CmdletBinding()]
param(
    [string]$OutputPath,
    [string]$PdfRuntime
)

$ErrorActionPreference = 'Stop'
if (-not $OutputPath) { $OutputPath = Join-Path $PSScriptRoot 'Windows-x64\PDFTextSave.exe' }
if (-not $PdfRuntime) { $PdfRuntime = Join-Path $PSScriptRoot 'Windows-x64\PdfRuntime' }
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) {
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}

$app = [IO.Path]::GetFullPath($OutputPath)
$worker = Join-Path $PSScriptRoot 'Recognize.ps1'
$icon = Join-Path $PSScriptRoot 'PDFTextSave.ico'
$openHand = Join-Path $PSScriptRoot 'OpenHand.cur'
$closedHand = Join-Path $PSScriptRoot 'ClosedHand.cur'
$sources = @('Program.cs', 'Converter.cs', 'OcrDocument.cs', 'PdfRasterSource.cs',
    'TesseractOcr.cs', 'WindowsOcr.cs', 'SentenceLines.cs', 'ExportFile.cs', 'WordDocument.cs',
    'GoToPageDialog.cs', 'JpegPageDialog.cs', 'RasterOutput.cs') | ForEach-Object {
    Join-Path $PSScriptRoot $_
}
$managed = Get-ChildItem -LiteralPath $PdfRuntime -Filter '*.dll'
$references = $managed | ForEach-Object { "/reference:$($_.FullName)" }
# Runtime redirects below resolve the framework-version warning for pinned dependencies.
& $csc /nologo /target:winexe /platform:x64 /optimize+ /warnaserror+ /nowarn:1702 "/out:$app" `
    "/resource:$worker,Recognize.ps1" "/win32icon:$icon" "/resource:$icon,PDFTextSave.ico" `
    "/resource:$openHand,OpenHand.cur" "/resource:$closedHand,ClosedHand.cur" /reference:System.Windows.Forms.dll `
    /reference:System.Drawing.dll /reference:System.IO.Compression.dll /reference:System.Numerics.dll $references $sources
if ($LASTEXITCODE -ne 0) {
    throw "C# compilation failed (exit code $LASTEXITCODE)."
}
$redirects = foreach ($library in $managed) {
    $identity = [Reflection.AssemblyName]::GetAssemblyName($library.FullName)
    $token = $identity.GetPublicKeyToken()
    if ($token.Length -gt 0) {
        $token = [BitConverter]::ToString($token).Replace('-', '').ToLowerInvariant()
        "      <dependentAssembly><assemblyIdentity name=""$($identity.Name)"" publicKeyToken=""$token"" culture=""neutral"" />" +
        "<bindingRedirect oldVersion=""0.0.0.0-$($identity.Version)"" newVersion=""$($identity.Version)"" /></dependentAssembly>"
    }
}
@"
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <runtime>
    <assemblyBinding xmlns="urn:schemas-microsoft-com:asm.v1">
      <probing privatePath="PdfRuntime" />
$($redirects -join [Environment]::NewLine)
    </assemblyBinding>
  </runtime>
</configuration>
"@ | Set-Content -LiteralPath "$app.config" -Encoding utf8
$license = Join-Path $PSScriptRoot 'LICENSE.txt'
$outputLicense = Join-Path ([IO.Path]::GetDirectoryName($app)) 'LICENSE.txt'
if ($license -ne $outputLicense) {
    Copy-Item -LiteralPath $license -Destination $outputLicense
}
Write-Output $app
