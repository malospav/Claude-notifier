BeforeAll {
    $repoRoot = Resolve-Path (Join-Path $PSScriptRoot '..\..')
    . (Join-Path $repoRoot 'src\ClaudeNotifier.Tray.ps1')
    Add-Type -AssemblyName System.Windows.Forms, System.Drawing
    [void](Import-NotifierUi)

    function New-Item2([string]$Id, [string]$State, [string[]]$Actions = @()) {
        $it = New-Object ClaudeNotifier.Ui.NotchItem
        $it.Id = $Id; $it.Title = $Id; $it.State = $State; $it.Actions = [string[]]$Actions
        return $it
    }
    function Invoke-Draw($Form) {
        $sz = $Form.SizeFor()
        $Form.ClientSize = $sz
        $bmp = New-Object System.Drawing.Bitmap $sz.Width, $sz.Height
        try { $Form.View.DrawToBitmap($bmp, (New-Object System.Drawing.Rectangle(0, 0, $sz.Width, $sz.Height))) } finally { $bmp.Dispose() }
    }
}

Describe 's_018_01 · главный маскот шторки: подсказка и решение' {
    It 'подсказка: статус и сколько длится, последнее действие, контекст; у запроса — как ответить' {
        $now = [DateTimeOffset]::Parse('2026-11-19T10:00:00Z', [Globalization.CultureInfo]::InvariantCulture)
        $s = [pscustomobject]@{ since = '2026-11-19T09:48:00.000Z'; stats = [pscustomobject]@{ lastTool = 'Edit: Notch.cs'; window = 200000; percent = 41 } }
        $h = Get-NotifierNotchHint -Session $s -State 'working' -Title 'shop' -Now $now
        $h | Should -Be "shop: работает 12 мин`nСейчас: Edit: Notch.cs`nКонтекст: 41 %"
        $s.since = '2026-11-19T07:55:00.000Z'
        (Get-NotifierNotchHint -Session $s -State 'waiting' -Now $now) | Should -Be "готово 2 ч 5 мин`nКонтекст: 41 %"
        $p = Get-NotifierNotchHint -Session ([pscustomobject]@{ since = '2026-11-19T09:59:40.000Z' }) -State 'permission' -Now $now
        $p | Should -Be "ждёт разрешения меньше минуты`nЩёлкните по маскоту — кнопки ответа прямо здесь"
    }

    It 'решение у маскота: щелчок по запросу — кнопки ответа в свёрнутой шторке; ответ уходит его сеансу' {
        $f = New-Object ClaudeNotifier.Ui.NotchForm
        try {
            $v = $f.View
            $v.SetItems([ClaudeNotifier.Ui.NotchItem[]]@((New-Item2 'w' 'working'), (New-Item2 'p' 'permission' @('allow|Разрешить|primary', 'always|Всегда|secondary', 'deny|Запретить|destructive'))))
            $f.SetExpanded($false, $null)
            $w0 = $f.SizeFor().Width
            Invoke-Draw $f
            ($v.HitIds() -contains 'mascot') | Should -Be $true
            $script:got = @()
            $v.add_Command({ param($s, $e) $script:got += "$($e.Kind)|$($e.Id)|$($e.Action)" })
            $v.ClickArea('mascot', [System.Drawing.Point]::Empty)
            $v.QuickActive | Should -Be $true
            $v.Expanded | Should -Be $false   # шторка не раскрылась
            ($f.SizeFor().Width -ge $w0) | Should -Be $true
            Invoke-Draw $f
            ($v.HitIds() -contains 'qact:allow') | Should -Be $true
            ($v.HitIds() -contains 'qact:deny') | Should -Be $true
            $v.ClickArea('qact:always', [System.Drawing.Point]::Empty)
            $v.QuickActive | Should -Be $false
            $script:got -join ';' | Should -Be 'action|p|always'
        }
        finally { $f.Dispose() }
    }

    It 'щелчок по работающему или спящему маскоту ничего не делает: ни кнопок, ни событий' {
        foreach ($items in @(@((New-Item2 'w' 'working')), @())) {
            $f = New-Object ClaudeNotifier.Ui.NotchForm
            try {
                $v = $f.View
                $v.SetItems([ClaudeNotifier.Ui.NotchItem[]]$items)
                Invoke-Draw $f
                $script:got = @()
                $v.add_Command({ param($s, $e) $script:got += $e.Kind })
                $v.ClickArea('mascot', [System.Drawing.Point]::Empty)
                $v.QuickActive | Should -Be $false
                $script:got.Count | Should -Be 0
                Invoke-Draw $f
            }
            finally { $f.Dispose() }
        }
    }
}
