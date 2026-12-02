<#
  Measures Arial's advance widths with GDI's text renderer at 1000 px and prints the entries of
  src/WebApi.Modules.Seo.Core/Checks/GlyphWidths.cs (thousandths of an em). Windows only (System.Windows.Forms).
  Latin: each character between two "H"s, less "HH". Arabic: each letter between two tatweels (its joined, medial
  form) less two tatweels, and between two "H"s (its isolated form). See docs/checks.md, "Glyph widths".

  powershell -File tools/glyph-widths.ps1 > glyphs.txt
#>
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$font = New-Object System.Drawing.Font('Arial', 1000, [System.Drawing.GraphicsUnit]::Pixel)
$flags = [System.Windows.Forms.TextFormatFlags]::NoPadding -bor [System.Windows.Forms.TextFormatFlags]::NoPrefix
$big = New-Object System.Drawing.Size([int]::MaxValue, [int]::MaxValue)
function Measure-Width([string] $text) { [System.Windows.Forms.TextRenderer]::MeasureText($text, $font, $big, $flags).Width }

$hh = Measure-Width 'HH'
$tt = Measure-Width ([string][char]0x0640 * 2)

$latin = @(0x20..0x7E) + @(0xA0..0xFF) + @(0x2013, 0x2014, 0x2018, 0x2019, 0x201C, 0x201D, 0x2026, 0x2022, 0x20AC)
'    // Latin'
foreach ($c in $latin) {
    '        [(char)0x{0:X4}] = {1},' -f $c, ((Measure-Width ('H' + [char]$c + 'H')) - $hh)
}

$arabic = @(0x0621..0x064A) + @(0x0660..0x0669) + @(0x060C, 0x061B, 0x061F, 0x066A)
'    // Arabic (joined, isolated)'
foreach ($c in $arabic) {
    $t = [string][char]0x0640
    $joined = (Measure-Width ($t + [char]$c + $t)) - $tt
    $isolated = (Measure-Width ('H' + [char]$c + 'H')) - $hh
    '        [(char)0x{0:X4}] = ({1}, {2}),' -f $c, $joined, $isolated
}
