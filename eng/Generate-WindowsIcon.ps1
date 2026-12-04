[CmdletBinding()]
param(
    [string] $OutputPath = (Join-Path $PSScriptRoot '..\Design\Branding\Kora.Mark.ico'),
    [string] $PngOutputPath = (Join-Path $PSScriptRoot '..\Design\Branding\Kora.Mark.png'),
    [ValidateRange(16, 1024)]
    [int] $PngSize = 512,
    [string] $BrandingDirectory = (Join-Path $PSScriptRoot '..\Design\Branding')
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

Add-Type -AssemblyName System.Drawing.Common

$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$invariant = [System.Globalization.CultureInfo]::InvariantCulture

function ConvertTo-Number([string] $Value) {
    [double]::Parse($Value, [System.Globalization.NumberStyles]::Float, $invariant)
}

function Read-Svg([string] $Name) {
    $document = [System.Xml.XmlDocument]::new()
    $document.Load([System.IO.Path]::GetFullPath((Join-Path $BrandingDirectory $Name)))
    $namespaces = [System.Xml.XmlNamespaceManager]::new($document.NameTable)
    $namespaces.AddNamespace('svg', 'http://www.w3.org/2000/svg')
    [PSCustomObject] @{
        Document = $document
        Namespaces = $namespaces
    }
}

# The mark is one absolute moveto followed by absolute cubic segments.
function ConvertFrom-PathData([string] $Data) {
    if (($Data -replace '[MC0-9.\s-]', '') -ne '') {
        throw 'The brand mark path uses an unsupported command.'
    }

    $tokens = @([regex]::Matches($Data, '[MC]|-?[0-9]+(?:\.[0-9]+)?') | ForEach-Object Value)
    if ($tokens.Count -lt 3 -or $tokens[0] -ne 'M') {
        throw 'The brand mark path must start with an absolute moveto.'
    }

    $current = [double[]] @((ConvertTo-Number $tokens[1]), (ConvertTo-Number $tokens[2]))
    $curves = [System.Collections.Generic.List[double[]]]::new()
    $index = 3
    while ($index -lt $tokens.Count) {
        if ($tokens[$index] -ne 'C' -or ($index + 6) -ge $tokens.Count) {
            throw 'The brand mark path must contain only absolute cubic segments.'
        }

        $values = [double[]] @($tokens[($index + 1)..($index + 6)] | ForEach-Object { ConvertTo-Number $_ })
        $curves.Add([double[]] (@($current) + @($values)))
        $current = [double[]] @($values[4], $values[5])
        $index += 7
    }

    , $curves.ToArray()
}

$primary = Read-Svg 'Kora.Mark.Primary.svg'
$viewBox = [double[]] @($primary.Document.DocumentElement.GetAttribute('viewBox') -split '\s+' |
    ForEach-Object { ConvertTo-Number $_ })
if ($viewBox.Count -ne 4) {
    throw 'The primary mark viewBox is malformed.'
}

$spectrum = $primary.Document.SelectSingleNode('//svg:linearGradient[@id="state-spectrum"]', $primary.Namespaces)
if ($null -eq $spectrum -or
    $spectrum.GetAttribute('x1') -ne '0' -or $spectrum.GetAttribute('y1') -ne '0' -or
    $spectrum.GetAttribute('x2') -ne '0' -or $spectrum.GetAttribute('y2') -ne '1') {
    throw 'The primary mark must use the vertical state-spectrum gradient.'
}

$stops = @($spectrum.SelectNodes('svg:stop', $primary.Namespaces))
if ($stops.Count -lt 2) {
    throw 'The primary mark gradient needs at least two stops.'
}

$palette = [System.Drawing.Color[]] @($stops | ForEach-Object {
    [System.Drawing.ColorTranslator]::FromHtml($_.GetAttribute('stop-color'))
})
$offsets = [double[]] @($stops | ForEach-Object { ConvertTo-Number $_.GetAttribute('offset') })

$markPaths = @($primary.Document.SelectNodes('/svg:svg/svg:path', $primary.Namespaces))
if ($markPaths.Count -ne 2 -or
    $markPaths[0].GetAttribute('stroke') -ne 'url(#state-spectrum)' -or
    $markPaths[1].GetAttribute('d') -ne $markPaths[0].GetAttribute('d')) {
    throw 'The primary mark must contain the gradient ribbon followed by its highlight.'
}

$pathData = $markPaths[0].GetAttribute('d')
$curves = ConvertFrom-PathData $pathData
$ribbonWidth = ConvertTo-Number $markPaths[0].GetAttribute('stroke-width')
$highlightWidth = ConvertTo-Number $markPaths[1].GetAttribute('stroke-width')
$highlightColor = [System.Drawing.Color]::FromArgb(
    [int] [Math]::Round(255 * (ConvertTo-Number $markPaths[1].GetAttribute('opacity'))),
    [System.Drawing.ColorTranslator]::FromHtml($markPaths[1].GetAttribute('stroke')))

# Tray sizes use the heavier, highlight-free strokes reviewed in the small-size study.
$study = Read-Svg 'Kora.Mark.SmallSizes.svg'
if ($study.Document.SelectSingleNode('//svg:path[@id="loop"]', $study.Namespaces).GetAttribute('d') -ne $pathData) {
    throw 'The small-size study must use the primary mark path.'
}

$smallStrokeWidths = @{}
foreach ($group in $study.Document.SelectNodes('/svg:svg/svg:g', $study.Namespaces)) {
    $match = [regex]::Match($group.GetAttribute('transform'), '^translate\([^)]*\) scale\(([0-9.]+)\)$')
    if (-not $match.Success) {
        throw 'A small-size study sample has an unsupported transform.'
    }

    $pixels = (ConvertTo-Number $match.Groups[1].Value) * $viewBox[3]
    $studySize = [int] [Math]::Round($pixels)
    if ([Math]::Abs($pixels - $studySize) -gt 0.000001) {
        throw 'A small-size study sample is not drawn at a whole pixel size.'
    }

    $smallStrokeWidths[$studySize] = ConvertTo-Number $group.SelectSingleNode('svg:use', $study.Namespaces).GetAttribute('stroke-width')
}

function New-MarkPng {
    param([int] $Size)

    $bitmap = [System.Drawing.Bitmap]::new(
        $Size,
        $Size,
        [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $path = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $gradient = $null
    $pen = $null
    $highlightPen = $null
    $stream = [System.IO.MemoryStream]::new()

    try {
        $graphics.Clear([System.Drawing.Color]::Transparent)
        $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
        $graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $graphics.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality

        $isStudySize = $smallStrokeWidths.ContainsKey($Size)
        $strokeUnits = if ($isStudySize) { $smallStrokeWidths[$Size] } else { $ribbonWidth }

        # Fit the SVG viewBox into the square frame, as an <img> with preserveAspectRatio meet would.
        $scale = [Math]::Min($Size / $viewBox[2], $Size / $viewBox[3])
        $offsetX = (($Size - ($viewBox[2] * $scale)) / 2) - ($viewBox[0] * $scale)
        $offsetY = (($Size - ($viewBox[3] * $scale)) / 2) - ($viewBox[1] * $scale)

        $path.StartFigure()
        foreach ($curve in $curves) {
            $points = [System.Drawing.PointF[]] @(for ($point = 0; $point -lt 8; $point += 2) {
                [System.Drawing.PointF]::new(
                    [single] ($offsetX + ($curve[$point] * $scale)),
                    [single] ($offsetY + ($curve[$point + 1] * $scale)))
            })
            $path.AddBezier($points[0], $points[1], $points[2], $points[3])
        }

        # SVG maps the gradient to the path bounding box and pads beyond it. GDI+ tiles instead, so
        # extend the brush past the stroke and hold the end colours across the extension.
        $bounds = $path.GetBounds()
        $extension = (($strokeUnits * $scale) / 2) + 2
        $span = $bounds.Height + (2 * $extension)
        $blend = [System.Drawing.Drawing2D.ColorBlend]::new($palette.Length + 2)
        $blend.Colors = [System.Drawing.Color[]] (@($palette[0]) + @($palette) + @($palette[-1]))
        $blend.Positions = [single[]] (@(0) + @($offsets | ForEach-Object {
            ($extension + ($_ * $bounds.Height)) / $span
        }) + @(1))

        $gradient = [System.Drawing.Drawing2D.LinearGradientBrush]::new(
            [System.Drawing.PointF]::new(0, [single] ($bounds.Top - $extension)),
            [System.Drawing.PointF]::new(0, [single] ($bounds.Top - $extension + $span)),
            $palette[0],
            $palette[-1])
        $gradient.InterpolationColors = $blend

        $pen = [System.Drawing.Pen]::new($gradient, [single] ($strokeUnits * $scale))
        $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
        $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
        $pen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
        $graphics.DrawPath($pen, $path)

        if (-not $isStudySize) {
            $highlightPen = [System.Drawing.Pen]::new($highlightColor, [single] ($highlightWidth * $scale))
            $highlightPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
            $highlightPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
            $highlightPen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
            $graphics.DrawPath($highlightPen, $path)
        }

        $bitmap.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
        return $stream.ToArray()
    }
    finally {
        $stream.Dispose()
        if ($null -ne $highlightPen) {
            $highlightPen.Dispose()
        }

        if ($null -ne $pen) {
            $pen.Dispose()
        }

        if ($null -ne $gradient) {
            $gradient.Dispose()
        }
        $path.Dispose()
        $graphics.Dispose()
        $bitmap.Dispose()
    }
}

$frames = @($sizes | ForEach-Object {
    [PSCustomObject] @{
        Size = $_
        Data = New-MarkPng -Size $_
    }
})

$resolvedOutputPath = [System.IO.Path]::GetFullPath($OutputPath)
[System.IO.Directory]::CreateDirectory([System.IO.Path]::GetDirectoryName($resolvedOutputPath)) | Out-Null

$file = [System.IO.File]::Create($resolvedOutputPath)
$writer = [System.IO.BinaryWriter]::new($file)
try {
    $writer.Write([uint16] 0)
    $writer.Write([uint16] 1)
    $writer.Write([uint16] $frames.Count)

    $offset = 6 + (16 * $frames.Count)
    foreach ($frame in $frames) {
        $dimension = if ($frame.Size -eq 256) { 0 } else { $frame.Size }
        $writer.Write([byte] $dimension)
        $writer.Write([byte] $dimension)
        $writer.Write([byte] 0)
        $writer.Write([byte] 0)
        $writer.Write([uint16] 1)
        $writer.Write([uint16] 32)
        $writer.Write([uint32] $frame.Data.Length)
        $writer.Write([uint32] $offset)
        $offset += $frame.Data.Length
    }

    foreach ($frame in $frames) {
        $data = [byte[]] $frame.Data
        $writer.Write($data, 0, $data.Length)
    }
}
finally {
    $writer.Dispose()
    $file.Dispose()
}

Write-Output "Generated $resolvedOutputPath with $($frames.Count) PNG frames."

if (-not [string]::IsNullOrWhiteSpace($PngOutputPath)) {
    $resolvedPngOutputPath = [System.IO.Path]::GetFullPath($PngOutputPath)
    [System.IO.Directory]::CreateDirectory([System.IO.Path]::GetDirectoryName($resolvedPngOutputPath)) | Out-Null
    [System.IO.File]::WriteAllBytes($resolvedPngOutputPath, (New-MarkPng -Size $PngSize))
    Write-Output "Generated $resolvedPngOutputPath at $PngSize x $PngSize pixels."
}
