param(
  [string]$OutIco = (Join-Path $PSScriptRoot 'icon.ico'),
  [string]$PreviewDir = $PSScriptRoot
)

Add-Type -AssemblyName System.Drawing

function New-IconBitmap([int]$S) {
    $bmp = New-Object System.Drawing.Bitmap($S, $S, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    if ($S -le 24) {
        $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::None
        $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::SingleBitPerPixelGridFit
    } else {
        $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
    }
    $g.Clear([System.Drawing.Color]::Transparent)

    # background: rounded square (blue), leaves a small transparent margin
    $m = [Math]::Max(0, [int]($S * 0.04))
    $rect = New-Object System.Drawing.RectangleF($m, $m, ($S - 2*$m), ($S - 2*$m))
    $r = [Math]::Max(2, [int]($S * 0.22))
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $r * 2
    $path.AddArc($rect.X, $rect.Y, $d, $d, 180, 90)
    $path.AddArc(($rect.Right - $d), $rect.Y, $d, $d, 270, 90)
    $path.AddArc(($rect.Right - $d), ($rect.Bottom - $d), $d, $d, 0, 90)
    $path.AddArc($rect.X, ($rect.Bottom - $d), $d, $d, 90, 90)
    $path.CloseFigure()
    $bg = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 16, 82, 168))
    $g.FillPath($bg, $path)

    # "FN" text, auto-fit to width
    $txt = "FN"
    $sf = New-Object System.Drawing.StringFormat
    $sf.Alignment = [System.Drawing.StringAlignment]::Center
    $sf.LineAlignment = [System.Drawing.StringAlignment]::Center
    $rectF = New-Object System.Drawing.RectangleF(0, 0, $S, $S)

    $fp = if ($S -le 24) { 0.66 } else { 0.52 }
    $fontPx = [single]($S * $fp)
    $font = New-Object System.Drawing.Font('Arial', $fontPx, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
    # shrink if text wider than usable width
    for ($k = 0; $k -lt 12; $k++) {
        $sz = $g.MeasureString($txt, $font)
        if ($sz.Width -le ($S * 0.74)) { break }
        $fontPx = $fontPx * 0.88
        $font.Dispose()
        $font = New-Object System.Drawing.Font('Arial', $fontPx, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
    }
    $g.DrawString($txt, $font, [System.Drawing.Brushes]::White, $rectF, $sf)

    $font.Dispose(); $bg.Dispose(); $path.Dispose(); $g.Dispose()
    return $bmp
}

function Get-BmpEntryBytes($bmp) {
    $S = $bmp.Width
    $rect = New-Object System.Drawing.Rectangle(0, 0, $S, $S)
    $data = $bmp.LockBits($rect, [System.Drawing.Imaging.ImageLockMode]::ReadOnly, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $stride = $data.Stride
    $bytes = New-Object byte[] ($stride * $S)
    [System.Runtime.InteropServices.Marshal]::Copy($data.Scan0, $bytes, 0, $bytes.Length)
    $bmp.UnlockBits($data)

    $ms = New-Object System.IO.MemoryStream
    $bw = New-Object System.IO.BinaryWriter($ms)
    $bw.Write([uint32]40)
    $bw.Write([int32]$S)
    $bw.Write([int32]($S * 2))
    $bw.Write([int16]1)
    $bw.Write([int16]32)
    $bw.Write([uint32]0)
    $bw.Write([uint32]($S * $S * 4))
    $bw.Write([int32]0); $bw.Write([int32]0)
    $bw.Write([uint32]0); $bw.Write([uint32]0)
    for ($y = $S - 1; $y -ge 0; $y--) {
        $row = New-Object byte[] ($S * 4)
        [Array]::Copy($bytes, ($y * $stride), $row, 0, ($S * 4))
        $bw.Write($row)
    }
    $maskRow = [int][Math]::Ceiling($S / 8.0)
    $pad = (4 - ($maskRow % 4)) % 4
    $bw.Write((New-Object byte[] ($S * ($maskRow + $pad))))
    $bw.Flush()
    $out = $ms.ToArray()
    $bw.Dispose(); $ms.Dispose()
    return $out
}

$sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)
$images = @()
foreach ($S in $sizes) {
    $bmp = New-IconBitmap $S
    if ($S -in 16, 32, 48, 256) { $bmp.Save((Join-Path $PreviewDir ("preview_{0}.png" -f $S)), [System.Drawing.Imaging.ImageFormat]::Png) }
    $entry = Get-BmpEntryBytes $bmp
    $images += , @($S, $entry)
    $bmp.Dispose()
}

$outMs = New-Object System.IO.MemoryStream
$bw = New-Object System.IO.BinaryWriter($outMs)
$bw.Write([int16]0); $bw.Write([int16]1); $bw.Write([int16]$images.Count)
$offset = 6 + 16 * $images.Count
foreach ($img in $images) {
    $S = $img[0]; $data = $img[1]
    $wh = if ($S -ge 256) { 0 } else { $S }
    $bw.Write([byte]$wh); $bw.Write([byte]$wh); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([int16]1); $bw.Write([int16]32)
    $bw.Write([uint32]$data.Length); $bw.Write([uint32]$offset)
    $offset += $data.Length
}
foreach ($img in $images) { $bw.Write([byte[]]$img[1]) }
$bw.Flush()
[IO.File]::WriteAllBytes($OutIco, $outMs.ToArray())
$bw.Dispose(); $outMs.Dispose()

"ICO written: $OutIco ({0} bytes)" -f (Get-Item $OutIco).Length
"Previews: " + ((Get-ChildItem $PreviewDir -Filter 'preview_*.png' | ForEach-Object { $_.Name }) -join ', ')
