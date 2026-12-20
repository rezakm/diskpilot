# One-off / repeatable helper: routes every Persian UI string through the translation layer and
# reports which strings have no English translation yet.
#   XAML:  Text="متن"      ->  Text="{l:T 'متن'}"
#   C#:    "متن"           ->  L.T("متن")
param([string]$Root = "$PSScriptRoot\..", [string]$MissingOut = "")
$fa = '[؀-ۿ]'
$skip = 'Loc.cs', 'Strings.cs'
$keys = New-Object System.Collections.Generic.List[string]
$utf8 = New-Object Text.UTF8Encoding $false

# ---------- XAML ----------
foreach ($f in Get-ChildItem $Root -Recurse -Filter *.xaml | Where-Object { $_.FullName -notmatch '\\(obj|bin|dist|linux)\\' }) {
    $t = [IO.File]::ReadAllText($f.FullName, [Text.Encoding]::UTF8); $orig = $t
    $t = [regex]::Replace($t, '([\w.:]+)="([^"{]*' + $fa + '[^"]*)"', { param($m) $m.Groups[1].Value + '="{l:T ''' + $m.Groups[2].Value + '''}"' })
    if ($t -match '\{l:T ' -and $t -notmatch 'xmlns:l=') {
        $t = [regex]::Replace($t, '(xmlns:x="[^"]+")', '$1' + "`r`n" + '             xmlns:l="clr-namespace:DiskPilot"', 1)
    }
    foreach ($m in [regex]::Matches($t, "\{l:T '([^']*)'\}")) { $keys.Add([System.Net.WebUtility]::HtmlDecode($m.Groups[1].Value)) }
    if ($t -ne $orig) { [IO.File]::WriteAllText($f.FullName, $t, $utf8); "xaml  $($f.Name)" }
}

# ---------- C# ----------
# one alternation that tokenises every kind of string literal, so quotes never get mis-paired
$lit = '(?<pre>L\.T\()?(?<s>\$@"(?:[^"]|"")*"|@\$"(?:[^"]|"")*"|@"(?:[^"]|"")*"|\$"(?:[^"\\]|\\.)*"|"(?:[^"\\]|\\.)*")'
foreach ($f in Get-ChildItem $Root -Recurse -Filter *.cs | Where-Object { $_.FullName -notmatch '\\(obj|bin|dist|linux)\\' -and $skip -notcontains $_.Name }) {
    $t = [IO.File]::ReadAllText($f.FullName, [Text.Encoding]::UTF8); $orig = $t
    $t = [regex]::Replace($t, $lit, {
        param($m)
        $s = $m.Groups['s'].Value
        if ($s -notmatch $fa) { return $m.Value }
        if ($s.StartsWith('$') -or $s.StartsWith('@$')) { Write-Warning "interpolated Persian string left alone in $($f.Name): $s"; return $m.Value }
        if ($s.StartsWith('@')) { $keys.Add($s.Substring(2, $s.Length - 3).Replace('""', '"')) }
        else { $keys.Add([regex]::Unescape($s.Substring(1, $s.Length - 2))) }
        if ($m.Groups['pre'].Success) { return $m.Value }
        return 'L.T(' + $s + ')'
    })
    if ($t -ne $orig) {
        if ($t -notmatch 'using DiskPilot\.Core;' -and $t -notmatch 'namespace DiskPilot\.Core') { $t = "using DiskPilot.Core;`r`n" + $t }
        [IO.File]::WriteAllText($f.FullName, $t, $utf8); "cs    $($f.Name)"
    }
}

# ---------- coverage ----------
$have = @{}
$sf = Join-Path $Root 'Core\Strings.cs'
if (Test-Path $sf) {
    foreach ($m in [regex]::Matches([IO.File]::ReadAllText($sf, [Text.Encoding]::UTF8), '\{\s*(@?"(?:[^"\\]|\\.)*")\s*,')) {
        $s = $m.Groups[1].Value
        if ($s.StartsWith('@')) { $have[$s.Substring(2, $s.Length - 3)] = 1 } else { $have[[regex]::Unescape($s.Substring(1, $s.Length - 2))] = 1 }
    }
}
$uniq = $keys | Select-Object -Unique
$missing = $uniq | Where-Object { -not $have.ContainsKey($_) }
"strings: $($uniq.Count)   translated: $($uniq.Count - @($missing).Count)   missing: $(@($missing).Count)"
if ($MissingOut) { [IO.File]::WriteAllLines($MissingOut, [string[]]@($missing | ForEach-Object { $_.Replace("`n", '\n') }), (New-Object Text.UTF8Encoding $true)) }
