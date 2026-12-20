$ErrorActionPreference = "Stop"

Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Drawing.Drawing2D

$assetsDirectory = Join-Path $PSScriptRoot "Assets"
New-Item -ItemType Directory -Path $assetsDirectory -Force | Out-Null

function New-CopyTextIcon {
    param(
        [Parameter(Mandatory = $true)][int]$Size,
        [Parameter(Mandatory = $true)][string]$FileName
    )

    $bitmap = [System.Drawing.Bitmap]::new($Size, $Size)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $tilePath = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $backgroundBrush = [System.Drawing.SolidBrush]::new(
        [System.Drawing.Color]::FromArgb(0, 103, 192)
    )
    $cropPen = [System.Drawing.Pen]::new(
        [System.Drawing.Color]::White,
        [Math]::Max(1.4, $Size * 0.065)
    )
    $textPen = [System.Drawing.Pen]::new(
        [System.Drawing.Color]::White,
        [Math]::Max(1.2, $Size * 0.045)
    )

    try {
        $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $graphics.Clear([System.Drawing.Color]::Transparent)

        $radius = [int][Math]::Round($Size * 0.22)
        $diameter = $radius * 2
        $edge = $Size - 1
        $tilePath.AddArc(0, 0, $diameter, $diameter, 180, 90)
        $tilePath.AddArc($edge - $diameter, 0, $diameter, $diameter, 270, 90)
        $tilePath.AddArc($edge - $diameter, $edge - $diameter, $diameter, $diameter, 0, 90)
        $tilePath.AddArc(0, $edge - $diameter, $diameter, $diameter, 90, 90)
        $tilePath.CloseFigure()
        $graphics.FillPath($backgroundBrush, $tilePath)

        $cropPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
        $cropPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
        $cropPen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
        $textPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
        $textPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round

        $left = $Size * 0.22
        $top = $Size * 0.22
        $right = $Size * 0.78
        $bottom = $Size * 0.78
        $arm = $Size * 0.15

        # Four open crop corners frame the lines of recognized text.
        $graphics.DrawLine($cropPen, [single]($left + $arm), [single]$top, [single]$left, [single]$top)
        $graphics.DrawLine($cropPen, [single]$left, [single]$top, [single]$left, [single]($top + $arm))
        $graphics.DrawLine($cropPen, [single]($right - $arm), [single]$top, [single]$right, [single]$top)
        $graphics.DrawLine($cropPen, [single]$right, [single]$top, [single]$right, [single]($top + $arm))
        $graphics.DrawLine($cropPen, [single]($left + $arm), [single]$bottom, [single]$left, [single]$bottom)
        $graphics.DrawLine($cropPen, [single]$left, [single]$bottom, [single]$left, [single]($bottom - $arm))
        $graphics.DrawLine($cropPen, [single]($right - $arm), [single]$bottom, [single]$right, [single]$bottom)
        $graphics.DrawLine($cropPen, [single]$right, [single]$bottom, [single]$right, [single]($bottom - $arm))

        $center = $Size * 0.5
        $graphics.DrawLine($textPen, [single]($center - $Size * 0.13), [single]($Size * 0.42), [single]($center + $Size * 0.13), [single]($Size * 0.42))
        $graphics.DrawLine($textPen, [single]($center - $Size * 0.10), [single]($Size * 0.50), [single]($center + $Size * 0.10), [single]($Size * 0.50))
        $graphics.DrawLine($textPen, [single]($center - $Size * 0.13), [single]($Size * 0.58), [single]($center + $Size * 0.13), [single]($Size * 0.58))

        $outputPath = Join-Path $assetsDirectory $FileName
        $bitmap.Save($outputPath, [System.Drawing.Imaging.ImageFormat]::Png)
    }
    finally {
        $textPen.Dispose()
        $cropPen.Dispose()
        $backgroundBrush.Dispose()
        $tilePath.Dispose()
        $graphics.Dispose()
        $bitmap.Dispose()
    }
}

New-CopyTextIcon -Size 256 -FileName "BrandIcon.png"
New-CopyTextIcon -Size 50 -FileName "StoreLogo.png"
New-CopyTextIcon -Size 44 -FileName "Square44x44Logo.png"
New-CopyTextIcon -Size 150 -FileName "Square150x150Logo.png"

Write-Host "Generated Copy Text from Pictures application icons in $assetsDirectory"
