$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

Add-Type -AssemblyName System.Runtime.WindowsRuntime
$null = [Windows.Graphics.Imaging.BitmapDecoder, Windows.Graphics.Imaging, ContentType=WindowsRuntime]
$null = [Windows.Graphics.Imaging.SoftwareBitmap, Windows.Graphics.Imaging, ContentType=WindowsRuntime]
$null = [Windows.Media.Ocr.OcrEngine, Windows.Foundation, ContentType=WindowsRuntime]
$null = [Windows.Media.Ocr.OcrResult, Windows.Foundation, ContentType=WindowsRuntime]

$taskMethods = [System.WindowsRuntimeSystemExtensions].GetMethods()
$asTask = $taskMethods | Where-Object {
    $_.Name -eq 'AsTask' -and $_.IsGenericMethod -and
    $_.GetParameters().Count -eq 1 -and
    $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1'
} | Select-Object -First 1

function Wait-Result($operation, [Type]$resultType) {
    $task = $asTask.MakeGenericMethod($resultType).Invoke($null, @($operation))
    return $task.GetAwaiter().GetResult()
}

function Read-PageText($decoder) {
    $transform = [Windows.Graphics.Imaging.BitmapTransform]::new()
    $width = $decoder.OrientedPixelWidth
    $height = $decoder.OrientedPixelHeight
    $scale = [Math]::Min(1, $ocrLimit / [double][Math]::Max($width, $height))
    if ($scale -lt 1) {
        $transform.ScaledWidth = [uint32][Math]::Max(1, [Math]::Floor($decoder.PixelWidth * $scale))
        $transform.ScaledHeight = [uint32][Math]::Max(1, [Math]::Floor($decoder.PixelHeight * $scale))
    }
    $operation = $decoder.GetSoftwareBitmapAsync(
        [Windows.Graphics.Imaging.BitmapPixelFormat]::Bgra8,
        [Windows.Graphics.Imaging.BitmapAlphaMode]::Ignore,
        $transform,
        [Windows.Graphics.Imaging.ExifOrientationMode]::RespectExifOrientation,
        [Windows.Graphics.Imaging.ColorManagementMode]::DoNotColorManage)
    $bitmap = Wait-Result $operation ([Windows.Graphics.Imaging.SoftwareBitmap])
    try {
        $result = Wait-Result ($engine.RecognizeAsync($bitmap)) ([Windows.Media.Ocr.OcrResult])
        $text = [System.Text.StringBuilder]::new()
        $previousBottom = $null
        foreach ($line in $result.Lines) {
            if ($line.Words.Count -eq 0) { continue }
            $top = [double]::PositiveInfinity
            $bottom = 0
            foreach ($word in $line.Words) {
                $top = [Math]::Min($top, $word.BoundingRect.Y)
                $bottom = [Math]::Max($bottom, $word.BoundingRect.Y + $word.BoundingRect.Height)
            }
            if ($null -ne $previousBottom -and ($top - $previousBottom) -gt 1.05 * ($bottom - $top)) {
                $null = $text.AppendLine()
            }
            $null = $text.AppendLine($line.Text)
            $previousBottom = $bottom
        }
        return $text.ToString().TrimEnd([char[]]"`r`n")
    }
    finally {
        $bitmap.Dispose()
    }
}


try {
    $engine = [Windows.Media.Ocr.OcrEngine]::TryCreateFromUserProfileLanguages()
    if ($null -eq $engine) {
        throw 'Windows did not find an OCR language for your profile. Add the document language in Windows Settings under Time & language > Language & region.'
    }
    $ocrLimit = [Windows.Media.Ocr.OcrEngine]::MaxImageDimension
    while ($null -ne ($line = [Console]::ReadLine())) {
        $stream = [IO.MemoryStream]::new([Convert]::FromBase64String($line))
        try {
            $random = [IO.WindowsRuntimeStreamExtensions]::AsRandomAccessStream($stream)
            try {
                $decoder = Wait-Result ([Windows.Graphics.Imaging.BitmapDecoder]::CreateAsync($random)) ([Windows.Graphics.Imaging.BitmapDecoder])
                $text = Read-PageText $decoder
                $encoded = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($text))
                [Console]::WriteLine("TEXT $encoded")
            }
            finally {
                $random.Dispose()
            }
        }
        finally {
            $stream.Dispose()
        }
    }
}
catch {
    [Console]::Error.WriteLine($_.Exception.GetBaseException().Message)
    exit 1
}