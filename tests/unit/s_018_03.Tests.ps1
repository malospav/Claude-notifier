BeforeAll {
    $repoRoot = Resolve-Path (Join-Path $PSScriptRoot '..\..')
    . (Join-Path $repoRoot 'src\ClaudeNotifier.Tray.ps1')
    Add-Type -AssemblyName System.Windows.Forms, System.Drawing
    [void](Import-NotifierUi)
    # Анимации проверяются при включённых эффектах — и на машинах, где они в Windows выключены (GitHub Actions).
    [ClaudeNotifier.Ui.Motion]::Force($true)

    function New-It([string]$Id, [string]$State) { $it = New-Object ClaudeNotifier.Ui.NotchItem; $it.Id = $Id; $it.Title = $Id; $it.State = $State; return $it }
    function Invoke-Draw($Form) {
        $sz = $Form.SizeFor(); $Form.ClientSize = $sz
        $bmp = New-Object System.Drawing.Bitmap $sz.Width, $sz.Height
        try { $Form.View.DrawToBitmap($bmp, (New-Object System.Drawing.Rectangle(0, 0, $sz.Width, $sz.Height))) } finally { $bmp.Dispose() }
    }
    function Get-Frame($Mood) {
        $b = New-Object System.Drawing.Bitmap 120, 100
        $g = [System.Drawing.Graphics]::FromImage($b); $g.Clear([System.Drawing.Color]::Black)
        [ClaudeNotifier.Ui.Mascot]::Paint($g, (New-Object System.Drawing.RectangleF(20, 20, 80, 64)), 'waiting', 0, 1, $false, $Mood)
        $g.Dispose(); return $b
    }
}

AfterAll { [ClaudeNotifier.Ui.Motion]::Force($null) }

Describe 's_018_03 · пружины, сжатие, запаздывание' {
    It 'пружина: перелетает цель и успокаивается; по реальному времени одинаково при 10 и 60 кадрах' {
        $a = New-Object ClaudeNotifier.Ui.Spring 1; $a.Kick(-3)
        $min = 1.0
        for ($i = 0; $i -lt 60; $i++) { $a.Step(1 / 60, 1, 220, 0.3); $min = [Math]::Min($min, $a.X) }
        ($min -lt 0.95) | Should -Be $true            # присел
        $b = New-Object ClaudeNotifier.Ui.Spring 1; $b.Kick(-3)
        for ($i = 0; $i -lt 10; $i++) { $b.Step(1 / 10, 1, 220, 0.3) }
        [Math]::Abs($a.X - $b.X) | Should -BeLessThan 0.01
        for ($i = 0; $i -lt 120; $i++) { $a.Step(1 / 60, 1, 220, 0.3) }
        $a.Settled(1) | Should -Be $true
        [ClaudeNotifier.Ui.MascotMotion]::EaseOutBack(1) | Should -Be 1
        ([ClaudeNotifier.Ui.MascotMotion]::EaseOutBack(0.7) -gt 1) | Should -Be $true   # перелёт
    }

    It 'сжатие, запаздывание верха, наклон и подъём меняют кадр; без них — как без настроения' {
        $plain = Get-Frame (New-Object ClaudeNotifier.Ui.CatMood)
        try {
            $none = Get-Frame $null
            try { (Compare-NotifierBitmap -A $plain -B $none) | Should -Be 0 } finally { $none.Dispose() }
            foreach ($set in @({ param($m) $m.SquashY = 0.8 }, { param($m) $m.Shear = 0.2 }, { param($m) $m.Lean = 12 }, { param($m) $m.Lift = 0.15 })) {
                $m = New-Object ClaudeNotifier.Ui.CatMood; & $set $m
                $f = Get-Frame $m
                try { (Compare-NotifierBitmap -A $f -B $plain -Threshold 20) | Should -BeGreaterThan 0 } finally { $f.Dispose() }
            }
        }
        finally { $plain.Dispose() }
    }
}

Describe 's_018_03 · маскоты в шторке: переход, появление, уход, перелёт' {
    It 'смена статуса — плавный переход; новый — выпрыгивает; ушедший машет и уходит вниз' {
        $f = New-Object ClaudeNotifier.Ui.NotchForm
        try {
            $v = $f.View
            $v.SetItems([ClaudeNotifier.Ui.NotchItem[]]@((New-It 'a' 'working'), (New-It 'b' 'waiting')))
            Invoke-Draw $f
            $v.MotionCount | Should -Be 2
            $v.SetItems([ClaudeNotifier.Ui.NotchItem[]]@((New-It 'a' 'waiting'), (New-It 'b' 'waiting'), (New-It 'c' 'working')))
            $v.MotionCount | Should -Be 3
            Invoke-Draw $f   # во время перехода (два кадра смешиваются) и выпрыгивания — рисуется
            $v.SetItems([ClaudeNotifier.Ui.NotchItem[]]@((New-It 'a' 'waiting'), (New-It 'c' 'working')))
            $v.LeavingCount | Should -Be 1
            Invoke-Draw $f
            [ClaudeNotifier.Ui.NotchView]::LeaveSeconds = 0
            Start-Sleep -Milliseconds 30
            [void]$v.GetType().GetMethod('StepMotions', [Reflection.BindingFlags]'NonPublic,Instance').Invoke($v, @())
            $v.LeavingCount | Should -Be 0
        }
        finally { [ClaudeNotifier.Ui.NotchView]::LeaveSeconds = 0.6; $f.Dispose() }
    }

    It 'раскрытие: главный маскот сразу на своём месте (без перелёта); потом — без кадров' {
        $f = New-Object ClaudeNotifier.Ui.NotchForm
        try {
            $v = $f.View
            $v.SetItems([ClaudeNotifier.Ui.NotchItem[]]@((New-It 'a' 'waiting')))
            $f.SetExpanded($false, $null); Invoke-Draw $f
            $f.SetExpanded($true, 'home'); $v.Page = 'home'; Invoke-Draw $f
            $v.FlyActive | Should -Be $false      # не летит по диагонали через шторку
            $step = $v.GetType().GetMethod('StepMotions', [Reflection.BindingFlags]'NonPublic,Instance')
            $busy = $true
            for ($i = 0; $i -lt 200 -and $busy; $i++) { Start-Sleep -Milliseconds 20; $busy = [bool]$step.Invoke($v, @()) }
            $busy | Should -Be $false             # пружины успокоились — 60 кадров/с больше не нужны
        }
        finally { $f.Dispose() }
    }

    It 'сценки в простое: долго ждёт — потягивается, чешет ухо, дремлет или прыгает к соседу (кадры рисуются)' {
        $f = New-Object ClaudeNotifier.Ui.NotchForm
        try {
            [ClaudeNotifier.Ui.NotchView]::IdleSceneAfter = 0
            $v = $f.View
            $v.SetItems([ClaudeNotifier.Ui.NotchItem[]]@((New-It 'a' 'waiting'), (New-It 'b' 'waiting')))
            for ($i = 0; $i -lt 5; $i++) { Invoke-Draw $f; Start-Sleep -Milliseconds 40 }
        }
        finally { [ClaudeNotifier.Ui.NotchView]::IdleSceneAfter = 40; $f.Dispose() }
    }
}

Describe 's_018_03 · отклик интерфейса шторки' {
    It 'ответ кнопкой — сразу «✓»; смена страницы — переход 0 → 1; тумблер едет, а не перескакивает' {
        $f = New-Object ClaudeNotifier.Ui.NotchForm
        try {
            $v = $f.View
            $it = New-Object ClaudeNotifier.Ui.NotchItem; $it.Id = 'a'; $it.State = 'permission'; $it.Actions = [string[]]@('allow|Разрешить|primary')
            $v.SetItems([ClaudeNotifier.Ui.NotchItem[]]@($it))
            $v.ClickArea('act:allow', [System.Drawing.Point]::Empty)
            $v.Sent('allow') | Should -Be $true
            $v.Sent('deny') | Should -Be $false
            $tick = $v.GetType().GetMethod('UiTick', [Reflection.BindingFlags]'NonPublic,Instance')
            $f.SetExpanded($true, 'home'); $v.Page = 'home'; Invoke-Draw $f
            $v.SetPage('settings')
            $v.SetRows('settings', [ClaudeNotifier.Ui.NotchRow[]]@((New-NotifierNotchRow header -Title 'Шторка'), (New-NotifierNotchRow switch 'notch.stats' 'Загрузка ПК' 'x' -On $false)))
            Invoke-Draw $f
            if ([ClaudeNotifier.Ui.Motion]::Enabled) {
                ($v.PageProgress -lt 0.5) | Should -Be $true -Because 'переход только начался'
                for ($i = 0; $i -lt 30; $i++) { Start-Sleep -Milliseconds 15; [void]$tick.Invoke($v, @()) }
                Invoke-Draw $f
                ($v.PageProgress -gt 0.95) | Should -Be $true
                $v.SwitchPos('notch.stats') | Should -Be 0
                $v.ClickArea('set:notch.stats', [System.Drawing.Point]::Empty)   # тумблер переключается сразу
                Invoke-Draw $f
                Start-Sleep -Milliseconds 30; [void]$tick.Invoke($v, @())
                $mid = $v.SwitchPos('notch.stats')
                ($mid -gt 0 -and $mid -lt 1) | Should -Be $true -Because "ползунок в пути: $mid"
            }
        }
        finally { $f.Dispose() }
    }
}

Describe 's_018_03 · кнопки не выходят за шторку' {
    It 'пока шторка растягивается под новую страницу, кнопки и строки — внутри её формы (<Page>)' -TestCases @(@{ Page = 'settings' }, @{ Page = 'home' }, @{ Page = 'answer' }) {
        param($Page)
        $script:TrayDataRoot = Join-Path $TestDrive ('w-' + $Page)
        New-Item -ItemType Directory $script:TrayDataRoot -Force | Out-Null
        $f = New-Object ClaudeNotifier.Ui.NotchForm
        try {
            $v = $f.View
            $it = New-Object ClaudeNotifier.Ui.NotchItem; $it.Id = 'a'; $it.Title = 'shop'; $it.State = 'permission'
            $it.Actions = [string[]]@('allow|Разрешить|primary', 'always|Всегда|secondary', 'deny|Запретить|destructive')
            $v.SetItems([ClaudeNotifier.Ui.NotchItem[]]@($it))
            $v.SetRows('settings', [ClaudeNotifier.Ui.NotchRow[]]@(Get-NotifierNotchSettingsRows))
            $f.SetExpanded($true, $Page); $v.Page = $Page
            $f.ClientSize = $f.ClientSize
            # Шторка ещё узкая (760), а раскладка новой страницы — шире: середина пружины.
            $full = $v.LayoutExpanded
            $w = [Math]::Min($full.Width, 700)
            $v.Shape = New-Object System.Drawing.RectangleF((($f.ClientSize.Width - $w) / 2), 0, $w, [Math]::Min($full.Height, 300))
            $v.Morphing = $false
            $bmp = New-Object System.Drawing.Bitmap $f.ClientSize.Width, $f.ClientSize.Height
            try { $v.DrawToBitmap($bmp, (New-Object System.Drawing.Rectangle(0, 0, $bmp.Width, $bmp.Height))) } finally { $bmp.Dispose() }
            $shape = [System.Drawing.Rectangle]::Round($v.Shape); $shape.Inflate(1, 1)
            $out = @($v.HitList() | Where-Object { $_.Value -match '^(act|row|set|page|open|close|sound|section):' -or $_.Value -in @('open', 'close', 'sound') } |
                Where-Object { $r = $_.Key; $r.Width -gt 0 -and ($r.Right -gt $shape.Right -or $r.X -lt $shape.X) })
            ($out | ForEach-Object { $_.Value }) -join ', ' | Should -Be '' -Because 'кнопки по ширине — внутри шторки'
        }
        finally { $f.Dispose() }
    }
}


