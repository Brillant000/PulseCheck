<#
  Merges site\patch-<lang>.json into site\lang\<lang>.json: existing keys are replaced in place, new keys are appended.
  Usage: powershell -File site\apply-patch.ps1
#>
$ErrorActionPreference = 'Stop'
$site = $PSScriptRoot
$utf8 = New-Object Text.UTF8Encoding($false)
foreach ($l in 'en', 'fr', 'es', 'de') {
    $target = "$site\lang\$l.json"
    $text = [IO.File]::ReadAllText($target, $utf8)
    $patch = [IO.File]::ReadAllText("$site\patch-$l.json", $utf8) | ConvertFrom-Json
    $added = 0; $replaced = 0
    foreach ($p in $patch.PSObject.Properties) {
        $esc = ([string]$p.Value).Replace('\', '\\').Replace('"', '\"')
        $pattern = '"' + [regex]::Escape($p.Name) + '"\s*:\s*"(?:[^"\\]|\\.)*"'
        $new = '"' + $p.Name + '": "' + $esc + '"'
        if ([regex]::IsMatch($text, $pattern)) {
            $text = [regex]::Replace($text, $pattern, [System.Text.RegularExpressions.MatchEvaluator] { param($m) $new }, 1); $replaced++
        } else {
            $idx = $text.LastIndexOf('}')
            $head = $text.Substring(0, $idx).TrimEnd()
            $text = $head + ",`n  " + $new + "`n}`n"; $added++
        }
    }
    [IO.File]::WriteAllText($target, $text, $utf8)
    "$l : $replaced replaced, $added added"
}
