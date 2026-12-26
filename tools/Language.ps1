#requires -Version 7
$xhLanguage = (($env:XIVHEADLESS_LANGUAGE ?? [Globalization.CultureInfo]::CurrentUICulture.TwoLetterISOLanguageName) -split '[-_]')[0]
function Get-XhText([string]$Ja, [string]$En, [string]$Zh) {
    switch ($xhLanguage) {
        'ja' { return $Ja }
        'zh' { return $Zh }
        default { return $En }
    }
}
